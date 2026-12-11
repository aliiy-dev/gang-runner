using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HighwayHeat
{
    // Local multiplayer race: up to four phones join from the lobby's QR code and act as controllers. Every player
    // runs the same road but at their own pace: a clean run builds up a speed boost, a crash sits the runner on the
    // ground for three seconds while the others run on, and the first across the finish line wins.
    public sealed partial class HighwayGame
    {
        internal sealed class Racer
        {
            public int Slot;
            public RunnerMotion Motion = new();
            public RunnerAvatar Avatar;
            public Camera View;
            public Transform Marker, Bike;
            public Transform[] Wheels;
            public Material BikePaint;
            public float Distance, Speed, Streak, Down, Shield, Stumble, Cooldown, PowerLeft, BikeLeft, BikeLean, Tilt;
            public float FinishTime;
            public int Cash, Inputs, Crashes, Place;
            public bool Finished, BikeUsed;
            public RunPower Power;
            public Color Color => PhoneServer.Colors[Slot];
            public float Boost => 1f + BoostMax * Mathf.Clamp01(Streak / BoostRampSeconds);
        }

        internal const float RaceLengthDefault = 1200f, DownSeconds = 3f;
        const float ShieldSeconds = 1.5f, VersusCountdown = 3f, VersusBikeSeconds = 15f;
        // Running without a crash speeds a runner up by up to 35% over 15 seconds; any hit resets it.
        internal const float BoostMax = 0.35f, BoostRampSeconds = 15f;
        // After the first runner finishes, the others get this long to cross the line.
        const float FinishGrace = 25f;
        static readonly int[] StartLanes = { -1, 1, 0, 0 };
        static readonly float[] StartOffsets = { 0f, 0f, 0f, -1.2f };
        PhoneServer phones;
        readonly List<Racer> racers = new();
        Texture2D joinQr;
        string joinQrUrl;
        float versusCountdown, statusTimer, addressTimer, raceClock, finishDeadline;
        int lobbyMask = -1, finishedCount;
        bool versusSmoke, holdFirstForTest;
        Transform finishLine;

        internal float RaceLength { get; private set; } = RaceLengthDefault;
        internal IReadOnlyList<Racer> Racers => racers;
        public string JoinUrl => phones?.Url ?? "";
        public string ServerError => phones == null ? "" : phones.Error ?? "";
        public bool MultipleAddresses => phones != null && phones.Addresses.Count > 1;
        public Texture2D JoinQr => joinQr;
        public float VersusCountdownLeft => versusCountdown;
        internal float RaceClock => raceClock;
        internal float FinishCountdown => finishedCount > 0 && finishedCount < racers.Count ? Mathf.Max(0f, finishDeadline - raceClock) : 0f;
        public bool PlayerConnected(int slot) => phones != null && phones.Connected(slot);
        public int ConnectedPlayers
        {
            get
            {
                int count = 0;
                for (int i = 0; i < PhoneServer.MaxPlayers; i++) if (PlayerConnected(i)) count++;
                return count;
            }
        }

        // Current race order: finishers by finishing time, then the rest by distance covered.
        internal List<Racer> Standings()
        {
            var order = new List<Racer>(racers);
            order.Sort((a, b) =>
            {
                if (a.Finished != b.Finished) return a.Finished ? -1 : 1;
                if (a.Finished) return a.FinishTime.CompareTo(b.FinishTime);
                return b.Distance.CompareTo(a.Distance);
            });
            return order;
        }

        internal int Position(Racer racer) => Standings().IndexOf(racer) + 1;

        public void OpenLobby()
        {
            if (phones == null)
            {
                TextAsset page = Resources.Load<TextAsset>("Web/controller");
                phones = new PhoneServer(page != null ? page.text : "<h1>Gang Runner</h1>");
                phones.Start(loopback: versusSmoke);
            }
            phones.LobbyOpen = true;
            ClearRacers();
            RefreshJoinQr();
            lobbyMask = -1;
            Show(Page.Lobby);
        }

        public void NextJoinAddress()
        {
            phones?.NextAddress();
            RefreshJoinQr();
            Show(Page.Lobby);
        }

        void RefreshJoinQr()
        {
            if (phones == null || joinQrUrl == phones.Url) return;
            if (joinQr != null) Destroy(joinQr);
            joinQrUrl = phones.Url;
            joinQr = QrCode.Texture(joinQrUrl);
        }

        public void CloseLobby()
        {
            ClearRacers();
            Show(Page.Home);
        }

        public void StartVersus()
        {
            if (phones == null) return;
            var slots = new List<int>();
            for (int i = 0; i < PhoneServer.MaxPlayers; i++) if (PlayerConnected(i)) slots.Add(i);
            if (slots.Count == 0) return;
            phones.LobbyOpen = false;
            ClearRacers();
            ResetRun();
            SkipIntro();
            distance = IntroStop;
            speed = 0f;
            raceClock = finishDeadline = 0f;
            finishedCount = 0;
            foreach (int slot in slots) racers.Add(MakeRacer(slot));
            avatar.Root.gameObject.SetActive(false);
            versusCountdown = VersusCountdown;
            phones.ClearInputs();
            // Split the screen first: the HUD is laid out over each player's part of it.
            LayoutViews();
            Show(Page.Versus);
            VersusViews(0f, true);
            Sound(start, 0.27f);
        }

        Racer MakeRacer(int slot)
        {
            var racer = new Racer { Slot = slot, Distance = IntroStop + StartOffsets[slot] };
            racer.Avatar = new RunnerAvatar(transform, litShader);
            racer.Avatar.Outfit(slot % 2);
            racer.Avatar.Holding(false);
            racer.Motion.SwitchLane(StartLanes[slot]);
            for (int i = 0; i < 60; i++) racer.Motion.Tick(1f / 60f);
            racer.View = new GameObject($"P{slot + 1} camera").AddComponent<Camera>();
            racer.View.clearFlags = cameraView.clearFlags;
            racer.View.backgroundColor = cameraView.backgroundColor;
            racer.View.nearClipPlane = cameraView.nearClipPlane;
            racer.View.farClipPlane = cameraView.farClipPlane;
            UniversalAdditionalCameraData data = racer.View.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            // Marker over the head in the player's colour, matching the phone's badge.
            Material marker = HighwayWorld.Paint(litShader, racer.Color, null, 0.6f, true);
            racer.Marker = new GameObject($"P{slot + 1} marker").transform;
            racer.Marker.SetParent(transform, false);
            HighwayWorld.Shape(racer.Marker, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.34f, 0.05f, 0.34f), marker);
            HighwayWorld.Shape(racer.Marker, PrimitiveType.Cube, new Vector3(0f, -0.18f, 0f), new Vector3(0.2f, 0.2f, 0.2f), marker)
                .localRotation = Quaternion.Euler(45f, 0f, 45f);
            racer.BikePaint = HighwayStyle.Outline(HighwayWorld.Paint(litShader, racer.Color, null, 0.6f), 0.3f);
            racer.Bike = BuildBikeModel(racer.Avatar.Root, racer.BikePaint, boardWheel, out racer.Wheels);
            return racer;
        }

        void ClearRacers()
        {
            foreach (Racer racer in racers)
            {
                racer.Avatar.Dispose();
                Destroy(racer.Avatar.Root.gameObject);
                Destroy(racer.View.gameObject);
                Destroy(racer.Marker.gameObject);
                Destroy(racer.BikePaint);
            }
            racers.Clear();
            if (finishLine != null) Destroy(finishLine.gameObject);
            finishLine = null;
            avatar.Root.gameObject.SetActive(true);
            cameraView.enabled = true;
            cameraView.rect = new Rect(0f, 0f, 1f, 1f);
        }

        // 1 player: full screen; 2: side by side; 3-4: quarters (with 3, the spare quarter follows the leader).
        void LayoutViews()
        {
            int count = racers.Count;
            Rect[] rects = count switch
            {
                1 => new[] { new Rect(0f, 0f, 1f, 1f) },
                2 => new[] { new Rect(0f, 0f, 0.5f, 1f), new Rect(0.5f, 0f, 0.5f, 1f) },
                _ => new[] { new Rect(0f, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Rect(0f, 0f, 0.5f, 0.5f), new Rect(0.5f, 0f, 0.5f, 0.5f) }
            };
            for (int i = 0; i < count; i++) racers[i].View.rect = rects[i];
            cameraView.enabled = count == 3;
            if (count == 3) cameraView.rect = rects[3];
        }

        internal Rect ViewRect(int index) => racers[index].View.rect;

        public void EndVersus()
        {
            if (CurrentPage != Page.Versus) return;
            List<Racer> order = Standings();
            for (int i = 0; i < order.Count; i++) order[i].Place = i + 1;
            int total = 0;
            foreach (Racer racer in racers) total += racer.Cash;
            Wallet += total;
            Save();
            Show(Page.VersusResult);
            PushStatuses();
        }

        // Called from Update before the single-player logic; true when a multiplayer page handled the frame.
        bool VersusUpdate()
        {
            if (CurrentPage == Page.Lobby)
            {
                int mask = 0;
                for (int i = 0; i < PhoneServer.MaxPlayers; i++)
                {
                    if (!PlayerConnected(i)) continue;
                    mask |= 1 << i;
                    phones.SetStatus(i, $"{{\"slot\":{i},\"phase\":\"lobby\"}}");
                }
                // Follow Wi-Fi address changes so the QR code always points at this computer.
                addressTimer -= Time.unscaledDeltaTime;
                bool moved = false;
                if (addressTimer <= 0f)
                {
                    addressTimer = 2f;
                    if (phones.RefreshAddresses())
                    {
                        RefreshJoinQr();
                        moved = true;
                    }
                }
                if (mask != lobbyMask || moved)
                {
                    lobbyMask = mask;
                    Show(Page.Lobby);
                }
                avatar.Pose(0f, Time.deltaTime, false, false);
                if (Input.GetKeyDown(KeyCode.Escape)) CloseLobby();
                else if (Input.GetKeyDown(KeyCode.Return)) StartVersus();
                return true;
            }
            if (CurrentPage == Page.Versus)
            {
                ReadPhoneInputs();
                float dt = Mathf.Min(Time.deltaTime, 0.1f);
                if (versusCountdown > 0f) versusCountdown -= dt;
                else
                {
                    accumulator += dt;
                    const float tick = 1f / 90f;
                    while (accumulator >= tick && CurrentPage == Page.Versus)
                    {
                        accumulator -= tick;
                        VersusSimulate(tick);
                    }
                }
                pickupBurst.Tick(Time.deltaTime);
                if (CurrentPage == Page.Versus)
                {
                    PlaceFinishLine();
                    VersusViews(Time.deltaTime, false);
                    menus.UpdateVersusHud();
                }
                statusTimer -= Time.deltaTime;
                if (statusTimer <= 0f)
                {
                    statusTimer = 0.2f;
                    PushStatuses();
                }
                if (Input.GetKeyDown(KeyCode.Escape)) EndVersus();
                return true;
            }
            if (CurrentPage == Page.VersusResult)
            {
                foreach (Racer racer in racers) racer.Avatar.Pose(0f, Time.deltaTime, false, false);
                if (Input.GetKeyDown(KeyCode.Escape)) CloseLobby();
                else if (Input.GetKeyDown(KeyCode.Return)) PlayAgain();
                return true;
            }
            return false;
        }

        public void PlayAgain()
        {
            if (phones == null) return;
            phones.LobbyOpen = true;
            StartVersus();
        }

        public void BackToLobby() => OpenLobby();

        void ReadPhoneInputs()
        {
            while (phones.TryNextInput(out int slot, out string action))
            {
                Racer racer = racers.Find(r => r.Slot == slot);
                if (racer == null || racer.Finished || racer.Down > 0f || versusCountdown > 0f) continue;
                if (holdFirstForTest && racer == racers[0]) continue;
                racer.Inputs++;
                switch (action)
                {
                    case "left": racer.Motion.SwitchLane(-1); break;
                    case "right": racer.Motion.SwitchLane(1); break;
                    case "up":
                        float apex = racer.Power == RunPower.Sneakers ? 2.70f : racer.BikeLeft > 0f ? BikeJump : 1.58f;
                        if (racer.Motion.Jump(apex)) Sound(jump, 0.35f);
                        break;
                    case "down": racer.Motion.Slide(); Sound(skid, 0.25f); break;
                    case "bike":
                        if (racer.BikeUsed) break;
                        racer.BikeUsed = true;
                        racer.BikeLeft = VersusBikeSeconds;
                        Sound(powerCue, 0.4f);
                        break;
                }
            }
        }

        void VersusSimulate(float dt)
        {
            raceClock += dt;
            float leader = float.MinValue, tail = float.MaxValue;
            foreach (Racer racer in racers)
            {
                leader = Mathf.Max(leader, racer.Distance);
                tail = Mathf.Min(tail, racer.Distance);
            }
            // The shared world (scenery, traffic, pickups) is generated ahead of the leader and kept behind the tail.
            distance = leader;
            speed = SpeedAt(leader);
            world.Stream(leader, keepFrom: tail);
            world.TickIntersections(leader, dt, SfxVolume);
            if (JunctionDistance <= 11f) route.Choose(0);
            float rowLimit = Mathf.Min(leader + 110f, route.NextJunction - 10f, RaceLength + 20f);
            while (nextRow < rowLimit)
            {
                if (route.NearJunction(nextRow, 10f, 35f)) nextRow += 5f;
                else SpawnRow();
            }
            for (int i = world.Items.Count - 1; i >= 0; i--)
            {
                HighwayWorld.Item item = world.Items[i];
                // Nothing beyond the finish line.
                if (item.Distance > RaceLength - 4f && !item.Used)
                {
                    world.Release(item);
                    world.Items.RemoveAt(i);
                    continue;
                }
                float remaining = Mathf.Max(0f, item.StartDistance + 3.5f - item.Distance);
                if (item.CruiseSpeed > 0f && item.Distance - leader < 50f)
                {
                    item.Speed = Mathf.MoveTowards(item.Speed, Mathf.Min(item.CruiseSpeed, Mathf.Sqrt(5.6f * remaining)), 2.8f * dt);
                    float travel = Mathf.Min(remaining, item.Speed * dt);
                    item.Distance += travel;
                    item.Vehicle?.Roll(travel);
                }
                if (item.Drop > 0f) item.Drop = Mathf.Max(0f, item.Drop - dt * 4.5f);
                if (item.Distance - tail < -18f || item.Used)
                {
                    world.Release(item);
                    world.Items.RemoveAt(i);
                }
            }

            foreach (Racer racer in racers)
            {
                if (racer.Finished) continue;
                racer.Motion.Tick(dt);
                racer.Stumble = Mathf.Max(0f, racer.Stumble - dt);
                racer.Cooldown = Mathf.Max(0f, racer.Cooldown - dt);
                racer.Shield = Mathf.Max(0f, racer.Shield - dt);
                racer.BikeLeft = Mathf.Max(0f, racer.BikeLeft - dt);
                if (racer.PowerLeft > 0f)
                {
                    racer.PowerLeft -= dt;
                    if (racer.PowerLeft <= 0f) ClearRacerPower(racer);
                }
                if (racer.Down > 0f)
                {
                    // Sitting on the road: no progress at all while the others run on.
                    racer.Speed = 0f;
                    racer.Down -= dt;
                    if (racer.Down <= 0f)
                    {
                        // Back on the feet: step into the clearest lane while the short shield lasts.
                        racer.Down = 0f;
                        racer.Shield = ShieldSeconds;
                        int lane = Mathf.RoundToInt(racer.Motion.LaneOffset / HighwayRoute.LaneWidth);
                        int target = ClearestLane(racer);
                        for (int step = 0; step < Mathf.Abs(target - lane); step++) racer.Motion.SwitchLane(Math.Sign(target - lane));
                    }
                    continue;
                }
                racer.Streak += dt;
                racer.Speed = SpeedAt(racer.Distance) * racer.Boost * (racer.Stumble > 0f ? 0.8f : 1f)
                    * (racer.BikeLeft > 0f ? BikeBoost : 1f);
                racer.Distance += racer.Speed * dt;
                CollectFor(racer);
                if (racer.Shield <= 0f && racer.Cooldown <= 0f) CollideFor(racer);
                if (racer.Distance >= RaceLength)
                {
                    racer.Distance = RaceLength;
                    racer.Finished = true;
                    racer.FinishTime = raceClock;
                    racer.Speed = 0f;
                    racer.Place = ++finishedCount;
                    ClearRacerPower(racer);
                    racer.BikeLeft = 0f;
                    Sound(rewardCue, 0.6f);
                    if (finishedCount == 1) finishDeadline = raceClock + FinishGrace;
                }
            }
            if (finishedCount == racers.Count || (finishedCount > 0 && raceClock >= finishDeadline)) EndVersus();
        }

        // Called when the road up to the finish is known (no junction choice left before it).
        void PlaceFinishLine()
        {
            if (finishLine != null || route.NextJunction <= RaceLength) return;
            finishLine = new GameObject("Finish line").transform;
            finishLine.SetParent(transform, false);
            finishLine.SetPositionAndRotation(route.Point(RaceLength), route.Rotation(RaceLength));
            Material white = HighwayWorld.Paint(litShader, Color.white, null, 0.3f);
            Material black = HighwayWorld.Paint(litShader, new Color32(24, 24, 30, 255), null, 0.3f);
            Material post = HighwayStyle.Outline(HighwayWorld.Paint(litShader, new Color32(220, 40, 60, 255), null, 0.5f), 0.3f);
            float half = HighwayRoute.RoadWidth * 0.5f + 0.4f;
            for (int side = -1; side <= 1; side += 2)
                HighwayWorld.Shape(finishLine, PrimitiveType.Cube, new Vector3(side * half, 2.6f, 0f), new Vector3(0.35f, 5.2f, 0.35f), post);
            // Chequered banner overhead and on the road.
            const int columns = 14;
            float cell = half * 2f / columns;
            for (int row = 0; row < 2; row++)
                for (int c = 0; c < columns; c++)
                {
                    Material paint = (c + row) % 2 == 0 ? white : black;
                    float x = -half + cell * (c + 0.5f);
                    HighwayWorld.Shape(finishLine, PrimitiveType.Cube, new Vector3(x, 4.6f + row * cell, 0f), new Vector3(cell, cell, 0.12f), paint);
                    HighwayWorld.Shape(finishLine, PrimitiveType.Cube, new Vector3(x, 0.012f, (row - 0.5f) * cell), new Vector3(cell, 0.02f, cell), paint);
                }
            var sign = new GameObject("Finish lettering", typeof(TextMesh)).GetComponent<TextMesh>();
            sign.transform.SetParent(finishLine, false);
            sign.transform.localPosition = new Vector3(0f, 5.85f, -0.08f);
            sign.text = "FINISH";
            sign.anchor = TextAnchor.MiddleCenter;
            sign.font = Resources.Load<Font>("Fonts/BarlowSemiCondensed-BoldItalic") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            sign.GetComponent<MeshRenderer>().sharedMaterial = sign.font.material;
            sign.fontSize = 80;
            sign.characterSize = 0.06f;
            sign.color = new Color32(255, 204, 38, 255);
        }

        void ClearRacerPower(Racer racer)
        {
            racer.Power = RunPower.None;
            racer.PowerLeft = 0f;
            racer.Motion.SetFlight(false);
        }

        void CollectFor(Racer racer)
        {
            foreach (HighwayWorld.Item item in world.Items)
            {
                if (!item.Collectible || item.Used) continue;
                float ahead = item.Distance - racer.Distance;
                float lateral = Mathf.Abs(item.Lane - racer.Motion.LaneOffset);
                bool magnet = racer.Power == RunPower.Magnet && item.Kind == HighwayWorld.Hazard.Cash;
                bool reach = magnet ? Mathf.Abs(ahead) < 4f && lateral < 6.2f
                    : Mathf.Abs(ahead) < 0.9f && lateral < 1.05f && (racer.Motion.Flying || racer.Motion.Height < 2.3f);
                if (!reach) continue;
                item.Used = true;
                item.View.gameObject.SetActive(false);
                pickupBurst.Emit(route.Point(item.Distance, item.Lane, 1f), item.Kind == HighwayWorld.Hazard.Cash ? 3 : 10,
                    route.Rotation(racer.Distance) * Vector3.forward);
                switch (item.Kind)
                {
                    case HighwayWorld.Hazard.Cash:
                        racer.Cash++;
                        CashFlick(0.3f);
                        break;
                    case HighwayWorld.Hazard.Star:
                        racer.Cash += 5;
                        Sound(rewardCue, 0.4f);
                        break;
                    case HighwayWorld.Hazard.Gift:
                        racer.Cash += 20;
                        Sound(rewardCue, 0.5f);
                        break;
                    case HighwayWorld.Hazard.Magnet:
                    case HighwayWorld.Hazard.Jetpack:
                    case HighwayWorld.Hazard.Sneakers:
                        ClearRacerPower(racer);
                        racer.Power = item.Kind == HighwayWorld.Hazard.Magnet ? RunPower.Magnet
                            : item.Kind == HighwayWorld.Hazard.Jetpack ? RunPower.Jetpack : RunPower.Sneakers;
                        // Shorter power-ups in a race so a jetpack doesn't decide it on its own.
                        racer.PowerLeft = Mathf.Min(PowerSeconds((int)racer.Power - 1), 8f);
                        racer.Motion.SetFlight(racer.Power == RunPower.Jetpack);
                        Sound(powerCue, 0.4f);
                        break;
                }
            }
        }

        void CollideFor(Racer racer)
        {
            foreach (HighwayWorld.Item item in world.Items)
            {
                if (item.Collectible) continue;
                float ahead = item.Distance - racer.Distance;
                float lateral = Mathf.Abs(item.Lane - racer.Motion.LaneOffset);
                bool vehicle = item.Kind == HighwayWorld.Hazard.Vehicle;
                float halfWidth = vehicle ? item.CollisionSize.x * 0.5f + 0.22f : 1.24f;
                if (lateral > halfWidth || !IntersectsHazard(item, ahead, racer.Motion)) continue;
                racer.Streak = 0f;
                if (racer.BikeLeft > 0f)
                {
                    // The motorcycle takes the hit.
                    racer.BikeLeft = 0f;
                    racer.Cooldown = 1.4f;
                    if (vehicle) racer.Motion.Bounce();
                    Sound(vehicle ? vehicleImpact : hurt, 0.5f);
                    return;
                }
                bool frontal = ahead > HazardReach(item) - 0.45f;
                bool solid = item.Kind != HighwayWorld.Hazard.Cones && item.Kind != HighwayWorld.Hazard.Pothole;
                if (frontal && solid)
                {
                    // Knocked down: stopped in front of the obstacle, sits on the road for three seconds.
                    racer.Distance = Mathf.Min(racer.Distance, item.Distance - HazardReach(item) + 0.08f);
                    racer.Crashes++;
                    racer.Down = DownSeconds;
                    racer.Cooldown = DownSeconds + ShieldSeconds;
                    racer.Speed = 0f;
                    ClearRacerPower(racer);
                    racer.BikeLeft = 0f;
                    Sound(vehicle ? vehicleImpact : hurt, 0.6f);
                    pickupBurst.Emit(route.Point(racer.Distance, racer.Motion.LaneOffset, 1.2f), 10, Vector3.up);
                    return;
                }
                if (!frontal) racer.Motion.Bounce();
                racer.Stumble = StumbleSeconds;
                racer.Cooldown = 1f;
                Sound(vehicle ? vehicleImpact : hurt, 0.4f);
                return;
            }
        }

        // The lane (-1, 0, 1) with the most open road ahead of a runner, preferring the nearest one on a tie.
        int ClearestLane(Racer racer)
        {
            int current = Mathf.RoundToInt(racer.Motion.LaneOffset / HighwayRoute.LaneWidth);
            int best = current;
            float bestRoom = -1f;
            foreach (int lane in new[] { current, current - 1, current + 1, current - 2, current + 2 })
            {
                if (lane < -1 || lane > 1) continue;
                float room = 40f;
                foreach (HighwayWorld.Item item in world.Items)
                {
                    if (item.Collectible) continue;
                    float ahead = item.Distance - racer.Distance;
                    if (ahead < -3f || ahead > 40f) continue;
                    float halfWidth = item.Kind == HighwayWorld.Hazard.Vehicle ? item.CollisionSize.x * 0.5f + 0.22f : 1.24f;
                    if (Mathf.Abs(item.Lane - lane * HighwayRoute.LaneWidth) <= halfWidth) room = Mathf.Min(room, Mathf.Max(0f, ahead));
                }
                if (room > bestRoom + 0.5f)
                {
                    bestRoom = room;
                    best = lane;
                }
            }
            return best;
        }

        void VersusViews(float dt, bool snap)
        {
            float damping = snap ? 1f : 1f - Mathf.Exp(-dt * 18f);
            float tail = float.MaxValue, leader = float.MinValue;
            foreach (Racer racer in racers)
            {
                tail = Mathf.Min(tail, racer.Distance);
                leader = Mathf.Max(leader, racer.Distance);
                RunnerMotion m = racer.Motion;
                float at = racer.Distance;
                Quaternion rotation = route.Rotation(at);
                Vector3 point = route.Point(at, m.LaneOffset, m.Height);
                Transform root = racer.Avatar.Root;
                root.SetPositionAndRotation(point, rotation);
                bool downed = racer.Down > 0f;
                if (downed)
                {
                    // Knocked onto the back, then sitting up for the last second before getting back to running.
                    float sit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, 0.3f, racer.Down));
                    root.position = point - rotation * Vector3.forward * 0.6f;
                    root.rotation = rotation * Quaternion.Euler(Mathf.Lerp(-82f, -35f, sit), 0f, 0f);
                }
                else if (racer.Stumble > 0f)
                {
                    float wobble = Mathf.Sin((1f - racer.Stumble / StumbleSeconds) * Mathf.PI);
                    root.rotation = rotation * Quaternion.Euler(-14f * wobble, 0f, 9f * wobble * Mathf.Sign(m.LateralVelocity + 0.01f));
                }
                bool bike = racer.BikeLeft > 0f && !m.Flying && !downed && !racer.Finished;
                if (bike && !m.Grounded)
                {
                    Quaternion turned = rotation * Quaternion.Euler(-360f * Mathf.SmoothStep(0f, 1f, m.AirProgress), 0f, 0f);
                    root.SetPositionAndRotation(point + Vector3.up * 0.8f - turned * Vector3.up * 0.8f, turned);
                }
                racer.Tilt = snap ? (m.Flying && m.Height > 0.5f ? 1f : 0f)
                    : Mathf.MoveTowards(racer.Tilt, m.Flying && m.Height > 0.5f ? 1f : 0f, dt * 2.5f);
                if (!downed && racer.Tilt > 0f)
                {
                    Quaternion level = rotation * Quaternion.Euler(80f * Mathf.SmoothStep(0f, 1f, racer.Tilt), 0f, 0f);
                    root.SetPositionAndRotation(point + Vector3.up - level * Vector3.up, level);
                }
                float turnLean = Vector3.SignedAngle(rotation * Vector3.forward, route.Rotation(at + 1.5f) * Vector3.forward, Vector3.up);
                float maxLean = bike ? 30f : 16f;
                float lean = -Mathf.Clamp(turnLean * (bike ? 3.6f : 2f) + m.LateralVelocity * (bike ? 2.2f : 0.8f), -maxLean, maxLean);
                bool running = !downed && !racer.Finished && versusCountdown <= 0f;
                racer.Avatar.Pose(running ? racer.Speed : 0f, dt, !m.Grounded, m.Sliding, m.Flying, falling: downed, lean: lean, riding: bike);
                racer.Avatar.Gear(racer.Power == RunPower.Magnet, m.Flying, racer.Power == RunPower.Sneakers);

                racer.Bike.gameObject.SetActive(bike);
                if (bike)
                {
                    racer.BikeLean = Mathf.Lerp(racer.BikeLean, lean, damping);
                    racer.Bike.localRotation = Quaternion.Euler(0f, 0f, racer.BikeLean);
                    float spin = racer.Speed * dt / 0.32f * Mathf.Rad2Deg;
                    foreach (Transform wheel in racer.Wheels) wheel.Rotate(Vector3.up, spin, Space.Self);
                }
                bool blink = racer.Shield > 0f && ((int)(Time.time * 10f) & 1) == 0;
                racer.Marker.gameObject.SetActive(!blink);
                racer.Marker.SetPositionAndRotation(route.Point(at, m.LaneOffset, m.Height + 2.35f + 0.06f * Mathf.Sin(Time.time * 4f)),
                    Quaternion.Euler(0f, Time.time * 90f, 0f));

                // Chase camera for this player's view; a finished runner is shown from the front, celebrating.
                Camera view = racer.View;
                bool portrait = view.aspect < 1f;
                float lift = m.Flying ? m.Height : 0f;
                Vector3 cameraPoint = route.Point(at - (portrait ? 7.4f : 5.7f) - lift * 0.3f, m.LaneOffset * 0.38f,
                    (portrait ? 4.65f : 4.1f) + m.Height * 0.36f + lift * 0.75f);
                Vector3 look = route.Point(at + Mathf.Clamp(racer.Speed * 0.75f, 8.5f, 15f), m.LaneOffset * 0.41f, 1.02f + lift * 0.55f);
                if (racer.Finished)
                {
                    cameraPoint = route.Point(at + 5f, m.LaneOffset + 1.2f, 2.2f);
                    look = root.position + Vector3.up * 1.1f;
                }
                else if (downed)
                {
                    cameraPoint = route.Point(at - 4f, m.LaneOffset + (m.LaneOffset > 0.1f ? -2.2f : 2.2f), 3.2f);
                    look = root.position + Vector3.up * 0.4f;
                }
                view.transform.position = Vector3.Lerp(view.transform.position, cameraPoint, damping);
                view.transform.rotation = Quaternion.Slerp(view.transform.rotation, Quaternion.LookRotation(look - view.transform.position), damping);
                view.fieldOfView = (portrait ? 75f : 62f) + Mathf.InverseLerp(8f, 26f, racer.Speed) * 10f;
            }

            // The police car chases the last runner.
            float policeAt = tail - 9f;
            police.gameObject.SetActive(true);
            police.SetPositionAndRotation(route.Point(policeAt), route.Rotation(policeAt));
            bool flash = ((int)(Time.time * 6f) & 1) == 0;
            redBeacon.gameObject.SetActive(flash);
            blueBeacon.gameObject.SetActive(!flash);
            bank.gameObject.SetActive(tail < 40f);
            foreach (HighwayWorld.Item item in world.Items) world.UpdateView(item);
            if (cameraView.enabled)
            {
                cameraView.transform.position = route.Point(leader - 14f, 0f, 9f);
                cameraView.transform.rotation = Quaternion.LookRotation(route.Point(leader + 10f) - cameraView.transform.position);
                cameraView.fieldOfView = 55f;
            }
            else if (racers.Count > 0)
                cameraView.transform.SetPositionAndRotation(racers[0].View.transform.position, racers[0].View.transform.rotation);
        }

        // What each phone shows: phase, race position, metres to the finish, cash, boost and whether the bike is left.
        void PushStatuses()
        {
            if (phones == null) return;
            List<Racer> order = Standings();
            foreach (Racer racer in racers)
            {
                string phase = CurrentPage == Page.VersusResult ? "over" : versusCountdown > 0f ? "countdown"
                    : racer.Finished ? "finished" : racer.Down > 0f ? "down" : "run";
                int place = CurrentPage == Page.VersusResult ? racer.Place : order.IndexOf(racer) + 1;
                var json = new StringBuilder();
                json.Append("{\"slot\":").Append(racer.Slot).Append(",\"phase\":\"").Append(phase)
                    .Append("\",\"place\":").Append(place).Append(",\"players\":").Append(racers.Count)
                    .Append(",\"left\":").Append(Mathf.CeilToInt(Mathf.Max(0f, RaceLength - racer.Distance)))
                    .Append(",\"cash\":").Append(racer.Cash)
                    .Append(",\"boost\":").Append(Mathf.RoundToInt((racer.Boost - 1f) * 100f))
                    .Append(",\"down\":").Append(Mathf.CeilToInt(racer.Down))
                    .Append(",\"bike\":").Append(!racer.BikeUsed && !racer.Finished ? "true" : "false")
                    .Append(",\"count\":").Append(Mathf.CeilToInt(versusCountdown)).Append('}');
                phones.SetStatus(racer.Slot, json.ToString());
            }
        }

        // Automated race check (-highway-versus-smoke <folder> [-players N] [-race-length M]): the server listens
        // on 127.0.0.1, a script plays the phones, and this run checks the knock-down, the boost and the finish.
        System.Collections.IEnumerator VersusSmokeTest()
        {
            string[] args = Environment.GetCommandLineArgs();
            int folderIndex = Array.IndexOf(args, "-highway-versus-smoke") + 1;
            string folder = folderIndex < args.Length ? args[folderIndex] : Application.persistentDataPath;
            int playersIndex = Array.IndexOf(args, "-players") + 1;
            int expected = playersIndex > 0 && playersIndex < args.Length && int.TryParse(args[playersIndex], out int n) ? Mathf.Clamp(n, 1, 4) : 3;
            int lengthIndex = Array.IndexOf(args, "-race-length") + 1;
            if (lengthIndex > 0 && lengthIndex < args.Length && float.TryParse(args[lengthIndex], out float length)) RaceLength = length;
            System.IO.Directory.CreateDirectory(folder);
            OpenLobby();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "qr.png"), joinQr.EncodeToPNG());
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "server.txt"), JoinUrl);
            float deadline = Time.realtimeSinceStartup + 60f;
            yield return new WaitUntil(() => ConnectedPlayers >= expected || Time.realtimeSinceStartup > deadline);
            yield return new WaitForSeconds(0.3f);
            yield return Capture(folder, "Lobby");
            bool lobbyVerified = ConnectedPlayers == expected;
            StartVersus();
            bool started = CurrentPage == Page.Versus && racers.Count == expected;
            yield return new WaitForSeconds(1f);
            yield return Capture(folder, "Countdown");
            yield return new WaitUntil(() => versusCountdown <= 0f);
            int framesBefore = Time.frameCount;
            float timeBefore = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(4f);
            float fps = (Time.frameCount - framesBefore) / (Time.realtimeSinceStartup - timeBefore);
            yield return Capture(folder, "Race");

            // Knock-down: a car straight ahead of P1 stops them for three seconds (P1's phone is ignored meanwhile).
            Racer first = racers[0];
            holdFirstForTest = true;
            first.Shield = first.Cooldown = first.Down = 0f;
            first.BikeLeft = 0f;
            ClearRacerPower(first);
            first.Motion = new RunnerMotion();
            world.Spawn(HighwayWorld.Hazard.Vehicle, first.Distance + 9f, 0);
            float hitDeadline = Time.time + 4f;
            yield return new WaitUntil(() => first.Down > 0f || Time.time > hitDeadline);
            float downAt = first.Distance, downStarted = raceClock;
            bool knocked = first.Down > 0f && first.Streak == 0f;
            yield return new WaitForSeconds(0.6f);
            yield return CaptureViews(folder, "Down");
            // While sitting on the road the runner must not move at all.
            bool frozen = true;
            while (first.Down > 0f && Time.time < hitDeadline + 5f)
            {
                frozen &= Mathf.Abs(first.Distance - downAt) < 0.01f;
                yield return null;
            }
            float sat = raceClock - downStarted;
            bool stayedDown = knocked && frozen && Mathf.Abs(sat - DownSeconds) < 0.25f;
            holdFirstForTest = false;

            // A clean run builds speed: check the boost formula and that a runner actually reached a boost.
            float maxBoost = 1f;
            float boostDeadline = Time.time + 20f;
            while (Time.time < boostDeadline && CurrentPage == Page.Versus)
            {
                foreach (Racer racer in racers) maxBoost = Mathf.Max(maxBoost, racer.Down > 0f ? 1f : racer.Boost);
                if (maxBoost > 1.15f) break;
                yield return null;
            }
            var probe = new Racer { Streak = BoostRampSeconds };
            bool boostVerified = Mathf.Approximately(probe.Boost, 1f + BoostMax) && maxBoost > 1.15f;
            yield return CaptureViews(folder, "Boost");

            // Finish: wait for the race to end on its own.
            float raceDeadline = Time.time + 150f;
            yield return new WaitUntil(() => CurrentPage != Page.Versus || Time.time > raceDeadline);
            yield return new WaitForSeconds(1.2f);
            yield return Capture(folder, "Results");
            var places = new HashSet<int>();
            foreach (Racer racer in racers) places.Add(racer.Place);
            bool finished = CurrentPage == Page.VersusResult && finishedCount >= 1 && places.Count == racers.Count;
            bool ordered = true;
            List<Racer> order = Standings();
            for (int i = 0; i < order.Count; i++) ordered &= order[i].Place == i + 1;
            bool inputsVerified = true;
            foreach (Racer racer in racers) inputsVerified &= phones.InputCount(racer.Slot) > 0;
            bool pass = lobbyVerified && started && stayedDown && boostVerified && finished && ordered && inputsVerified;
            var summary = new StringBuilder();
            foreach (Racer racer in order)
                summary.Append($" P{racer.Slot + 1}:place={racer.Place},finished={racer.Finished},time={racer.FinishTime:F1},dist={racer.Distance:F0},crashes={racer.Crashes},cash={racer.Cash}");
            Debug.Log($"[Highway race] players={racers.Count} length={RaceLength} fps={fps:F1} lobby={lobbyVerified} started={started} "
                + $"knocked={knocked} sat={sat:F2}s stayedDown={stayedDown} maxBoost={maxBoost:F2} boost={boostVerified} "
                + $"finished={finished} ordered={ordered} inputs={inputsVerified} pass={pass}");
            Debug.Log($"[Highway race standings]{summary}");
            // Let the phones see the final "over" state before the server stops.
            yield return new WaitForSecondsRealtime(2.5f);
            Application.Quit(pass ? 0 : 1);
        }

        // Each player's view rendered full size for review (the HUD is drawn over P1's).
        System.Collections.IEnumerator CaptureViews(string folder, string name)
        {
            for (int i = 0; i < racers.Count; i++)
            {
                Rect rect = racers[i].View.rect;
                racers[i].View.rect = new Rect(0f, 0f, 1f, 1f);
                yield return Capture(folder, $"{name}-P{racers[i].Slot + 1}", racers[i].View, withUi: i == 0);
                racers[i].View.rect = rect;
            }
        }

        void DisposeVersus()
        {
            phones?.Dispose();
            phones = null;
            if (joinQr != null) Destroy(joinQr);
        }
    }
}
