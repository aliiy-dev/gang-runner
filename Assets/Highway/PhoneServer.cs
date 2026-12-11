using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace HighwayHeat
{
    // A tiny local web server inside the game. Phones on the same Wi-Fi open it (from the lobby's QR code), get the
    // controller page, join one of four player slots and send their moves. No internet or app install is needed.
    sealed class PhoneServer : IDisposable
    {
        public const int MaxPlayers = 4;
        public static readonly Color32[] Colors =
        {
            new(235, 64, 64, 255), new(52, 132, 255, 255), new(52, 199, 89, 255), new(255, 204, 38, 255)
        };
        // A phone that has not polled for this long counts as gone (its slot frees up while the lobby is open).
        const double TimeoutSeconds = 6d;

        readonly object gate = new();
        readonly string[] tokens = new string[MaxPlayers];
        readonly long[] lastSeen = new long[MaxPlayers];
        readonly string[] status = new string[MaxPlayers];
        readonly int[] inputCount = new int[MaxPlayers];
        readonly ConcurrentQueue<(int slot, string action)> inputs = new();
        readonly HashSet<string> seenDevices = new();
        readonly string page;
        TcpListener listener;
        Thread thread;
        volatile bool running;
        public volatile bool LobbyOpen = true;

        public int Port { get; private set; }
        public IReadOnlyList<string> Addresses { get; private set; } = Array.Empty<string>();
        public int AddressIndex { get; private set; }
        public string Url => $"http://{(Addresses.Count > 0 ? Addresses[AddressIndex] : "127.0.0.1")}:{Port}/";
        public string Error { get; private set; }

        public PhoneServer(string controllerPage) => page = controllerPage;

        // loopback: listen on 127.0.0.1 only (automated tests; avoids the Windows Firewall prompt).
        public bool Start(bool loopback)
        {
            loopbackOnly = loopback;
            Addresses = loopback ? new[] { "127.0.0.1" } : LanAddresses();
            for (int port = 8080; port <= 8090 && listener == null; port++)
            {
                try
                {
                    var candidate = new TcpListener(loopback ? IPAddress.Loopback : IPAddress.Any, port);
                    candidate.Start();
                    listener = candidate;
                    Port = port;
                }
                catch (SocketException) { }
            }
            if (listener == null)
            {
                Error = "No free port between 8080 and 8090.";
                return false;
            }
            Debug.Log($"[Highway phones] listening on port {Port}, join address {Url}  (candidates: {string.Join(", ", Addresses)})");
            running = true;
            thread = new Thread(Accept) { IsBackground = true, Name = "Phone server" };
            thread.Start();
            return true;
        }

        // Wi-Fi addresses change (a phone hotspot hands out a new one each time it restarts): re-read them and keep
        // the chosen one if it still exists. Returns true when the join link changed.
        public bool RefreshAddresses()
        {
            if (Addresses.Count == 1 && Addresses[0] == "127.0.0.1" && loopbackOnly) return false;
            string before = Url;
            string current = Addresses.Count > 0 ? Addresses[AddressIndex] : null;
            string[] fresh = LanAddresses();
            // Automatic choice always follows the best (Wi-Fi) address, so a VPN/virtual address picked while Wi-Fi was
            // down is dropped once Wi-Fi connects. Only an address chosen by hand with "Other address" is kept.
            int keep = manualChoice && current != null ? Array.IndexOf(fresh, current) : -1;
            Addresses = fresh;
            AddressIndex = keep >= 0 ? keep : 0;
            if (keep < 0) manualChoice = false;
            if (Url != before) Debug.Log($"[Highway phones] join address {Url}  (candidates: {string.Join(", ", Addresses)})");
            return Url != before;
        }

        bool loopbackOnly, manualChoice;

        public void NextAddress()
        {
            if (Addresses.Count == 0) return;
            AddressIndex = (AddressIndex + 1) % Addresses.Count;
            manualChoice = AddressIndex != 0;
        }

        public bool Connected(int slot)
        {
            lock (gate) return tokens[slot] != null && Fresh(slot);
        }

        public int InputCount(int slot)
        {
            lock (gate) return inputCount[slot];
        }

        public void SetStatus(int slot, string json)
        {
            lock (gate) status[slot] = json;
        }

        public bool TryNextInput(out int slot, out string action)
        {
            bool found = inputs.TryDequeue(out var input);
            slot = input.slot;
            action = input.action;
            return found;
        }

        public void ClearInputs()
        {
            while (inputs.TryDequeue(out _)) { }
        }

        bool Fresh(int slot) => (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastSeen[slot])) / (double)TimeSpan.TicksPerSecond < TimeoutSeconds;

        // Wi-Fi/Ethernet IPv4 addresses with a gateway, skipping VPN and virtual adapters.
        static string[] LanAddresses()
        {
            string[] skip = { "virtual", "vpn", "hyper-v", "vmware", "virtualbox", "vethernet", "tap", "wsl", "loopback", "bluetooth", "tunnel", "radmin", "hamachi", "zerotier", "tailscale" };
            var found = new List<(string address, int rank)>();
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                    string label = (adapter.Name + " " + adapter.Description).ToLowerInvariant();
                    bool virtualAdapter = skip.Any(label.Contains);
                    IPInterfaceProperties properties = adapter.GetIPProperties();
                    bool gateway = properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                        && !g.Address.Equals(IPAddress.Any));
                    foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(unicast.Address)) continue;
                        string text = unicast.Address.ToString();
                        if (text.StartsWith("169.254.")) continue;
                        int rank = (adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1)
                            + (gateway ? 0 : 4) + (virtualAdapter ? 8 : 0);
                        found.Add((text, rank));
                    }
                }
            }
            catch (NetworkInformationException) { }
            return found.OrderBy(f => f.rank).Select(f => f.address).Distinct().DefaultIfEmpty("127.0.0.1").ToArray();
        }

        void Accept()
        {
            while (running)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }
                ThreadPool.QueueUserWorkItem(_ => Serve(client));
            }
        }

        void Serve(TcpClient client)
        {
            using (client)
            {
                try
                {
                    // First request from each device is logged, so it is easy to see whether phones reach the game.
                    string remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
                    lock (gate)
                        if (seenDevices.Add(remote)) Debug.Log($"[Highway phones] first request from {remote}");
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 3000;
                    NetworkStream stream = client.GetStream();
                    var buffer = new byte[8192];
                    int length = 0;
                    while (length < buffer.Length)
                    {
                        int read = stream.Read(buffer, length, buffer.Length - length);
                        if (read <= 0) break;
                        length += read;
                        if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n")) break;
                    }
                    string request = Encoding.ASCII.GetString(buffer, 0, length);
                    string[] line = request.Split('\n')[0].Trim().Split(' ');
                    if (line.Length < 2) return;
                    string target = line[1];
                    int question = target.IndexOf('?');
                    string path = question >= 0 ? target.Substring(0, question) : target;
                    Dictionary<string, string> query = Query(question >= 0 ? target.Substring(question + 1) : "");
                    (string type, string body) = Route(path, query);
                    byte[] payload = Encoding.UTF8.GetBytes(body);
                    string head = $"HTTP/1.1 200 OK\r\nContent-Type: {type}\r\nContent-Length: {payload.Length}\r\n"
                        + "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
                    byte[] header = Encoding.ASCII.GetBytes(head);
                    stream.Write(header, 0, header.Length);
                    stream.Write(payload, 0, payload.Length);
                }
                catch (Exception) { }
            }
        }

        (string type, string body) Route(string path, Dictionary<string, string> query)
        {
            query.TryGetValue("t", out string token);
            switch (path)
            {
                case "/":
                case "/index.html":
                    return ("text/html; charset=utf-8", page);
                case "/join":
                    return ("application/json", $"{{\"slot\":{Join(token)}}}");
                case "/input":
                {
                    int slot = Find(token);
                    if (slot >= 0 && query.TryGetValue("a", out string action) && action.Length <= 8)
                    {
                        Touch(slot);
                        lock (gate) inputCount[slot]++;
                        inputs.Enqueue((slot, action));
                    }
                    return ("application/json", "{\"ok\":true}");
                }
                case "/state":
                {
                    int slot = Find(token);
                    if (slot < 0) return ("application/json", "{\"slot\":-1}");
                    Touch(slot);
                    lock (gate) return ("application/json", status[slot] ?? $"{{\"slot\":{slot},\"phase\":\"lobby\"}}");
                }
                default:
                    return ("text/plain", "Gang Runner");
            }
        }

        int Join(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length > 64) return -1;
            lock (gate)
            {
                int slot = Array.IndexOf(tokens, token);
                if (slot < 0 && LobbyOpen)
                    for (int i = 0; i < MaxPlayers && slot < 0; i++)
                        if (tokens[i] == null || !Fresh(i))
                        {
                            tokens[i] = token;
                            status[i] = null;
                            inputCount[i] = 0;
                            slot = i;
                        }
                if (slot >= 0) Touch(slot);
                return slot;
            }
        }

        int Find(string token)
        {
            if (string.IsNullOrEmpty(token)) return -1;
            lock (gate) return Array.IndexOf(tokens, token);
        }

        void Touch(int slot) => Interlocked.Exchange(ref lastSeen[slot], DateTime.UtcNow.Ticks);

        static Dictionary<string, string> Query(string text)
        {
            var result = new Dictionary<string, string>();
            foreach (string pair in text.Split('&'))
            {
                int equals = pair.IndexOf('=');
                if (equals > 0) result[Uri.UnescapeDataString(pair.Substring(0, equals))] = Uri.UnescapeDataString(pair.Substring(equals + 1));
            }
            return result;
        }

        public void Dispose()
        {
            running = false;
            try { listener?.Stop(); } catch (Exception) { }
            listener = null;
        }
    }
}
