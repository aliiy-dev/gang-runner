using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HighwayHeat
{
    // Minimal QR Code encoder (byte mode, error correction level M, versions 1-10) for the multiplayer join link.
    // Follows the structure of Project Nayuki's QR Code generator (MIT License, https://www.nayuki.io/page/qr-code-generator-library).
    static class QrCode
    {
        static readonly int[] EccPerBlock = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        static readonly int[] Blocks = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
        const int FormatBitsM = 0;

        // Returns modules[y, x] = true for dark modules.
        public static bool[,] Encode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            int version = 1;
            for (; version <= 10; version++)
            {
                int capacity = DataCodewords(version) * 8;
                int used = 4 + (version < 10 ? 8 : 16) + data.Length * 8;
                if (used <= capacity) break;
            }
            if (version > 10) throw new ArgumentException("Text too long for the QR encoder.");

            var bits = new List<bool>();
            void Append(int value, int length)
            {
                for (int i = length - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
            }
            Append(0x4, 4);
            Append(data.Length, version < 10 ? 8 : 16);
            foreach (byte b in data) Append(b, 8);
            int capacityBits = DataCodewords(version) * 8;
            Append(0, Math.Min(4, capacityBits - bits.Count));
            Append(0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < capacityBits; pad ^= 0xEC ^ 0x11) Append(pad, 8);
            var codewords = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++)
                if (bits[i]) codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));

            var code = new Builder(version);
            code.DrawFunctionPatterns();
            code.DrawCodewords(AddEccAndInterleave(codewords, version));
            int best = 0, minPenalty = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                code.ApplyMask(mask);
                code.DrawFormatBits(mask);
                int penalty = code.Penalty();
                if (penalty < minPenalty)
                {
                    minPenalty = penalty;
                    best = mask;
                }
                code.ApplyMask(mask);
            }
            code.ApplyMask(best);
            code.DrawFormatBits(best);
            return code.Modules;
        }

        // A crisp texture with a 4-module quiet zone, scaled up so it stays sharp on screen.
        public static Texture2D Texture(string text, int pixelsPerModule = 8)
        {
            bool[,] modules = Encode(text);
            int size = modules.GetLength(0), border = 4, total = (size + border * 2) * pixelsPerModule;
            var texture = new Texture2D(total, total, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Join QR"
            };
            var pixels = new Color32[total * total];
            for (int y = 0; y < total; y++)
                for (int x = 0; x < total; x++)
                {
                    int mx = x / pixelsPerModule - border, my = size - 1 - (y / pixelsPerModule - border);
                    bool dark = mx >= 0 && my >= 0 && mx < size && my < size && modules[my, mx];
                    pixels[y * total + x] = dark ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        static int RawDataModules(int version)
        {
            int result = (16 * version + 128) * version + 64;
            if (version >= 2)
            {
                int align = version / 7 + 2;
                result -= (25 * align - 10) * align - 55;
                if (version >= 7) result -= 36;
            }
            return result;
        }

        static int DataCodewords(int version) => RawDataModules(version) / 8 - EccPerBlock[version] * Blocks[version];

        static byte[] AddEccAndInterleave(byte[] data, int version)
        {
            int numBlocks = Blocks[version], eccLength = EccPerBlock[version];
            int raw = RawDataModules(version) / 8;
            int shortBlocks = numBlocks - raw % numBlocks, shortLength = raw / numBlocks;
            byte[] divisor = Divisor(eccLength);
            var blocks = new List<byte[]>();
            for (int i = 0, k = 0; i < numBlocks; i++)
            {
                int length = shortLength - eccLength + (i < shortBlocks ? 0 : 1);
                var dat = new byte[length];
                Array.Copy(data, k, dat, 0, length);
                k += length;
                byte[] ecc = Remainder(dat, divisor);
                var block = new byte[shortLength + 1];
                Array.Copy(dat, block, length);
                // Short blocks get a placeholder byte so every block has the same layout.
                Array.Copy(ecc, 0, block, shortLength + 1 - eccLength, eccLength);
                blocks.Add(block);
            }
            var result = new List<byte>(raw);
            for (int i = 0; i < blocks[0].Length; i++)
                for (int j = 0; j < blocks.Count; j++)
                    if (i != shortLength - eccLength || j >= shortBlocks) result.Add(blocks[j][i]);
            return result.ToArray();
        }

        static byte[] Divisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = Multiply(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = Multiply(root, 0x02);
            }
            return result;
        }

        static byte[] Remainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                int factor = b ^ result[0];
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++) result[i] ^= Multiply(divisor[i], factor);
            }
            return result;
        }

        static byte Multiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        sealed class Builder
        {
            readonly int version, size;
            public readonly bool[,] Modules;
            readonly bool[,] function;

            public Builder(int version)
            {
                this.version = version;
                size = version * 4 + 17;
                Modules = new bool[size, size];
                function = new bool[size, size];
            }

            void Set(int x, int y, bool dark)
            {
                Modules[y, x] = dark;
                function[y, x] = true;
            }

            public void DrawFunctionPatterns()
            {
                for (int i = 0; i < size; i++)
                {
                    Set(6, i, i % 2 == 0);
                    Set(i, 6, i % 2 == 0);
                }
                Finder(3, 3);
                Finder(size - 4, 3);
                Finder(3, size - 4);
                int[] positions = AlignmentPositions();
                int count = positions.Length;
                for (int i = 0; i < count; i++)
                    for (int j = 0; j < count; j++)
                        if (!(i == 0 && j == 0 || i == 0 && j == count - 1 || i == count - 1 && j == 0))
                            Alignment(positions[i], positions[j]);
                DrawFormatBits(0);
                DrawVersion();
            }

            int[] AlignmentPositions()
            {
                if (version == 1) return Array.Empty<int>();
                int count = version / 7 + 2;
                int step = (version * 8 + count * 3 + 5) / (count * 4 - 4) * 2;
                var result = new int[count];
                result[0] = 6;
                for (int i = count - 1, pos = size - 7; i >= 1; i--, pos -= step) result[i] = pos;
                return result;
            }

            void Finder(int x, int y)
            {
                for (int dy = -4; dy <= 4; dy++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int distance = Math.Max(Math.Abs(dx), Math.Abs(dy)), xx = x + dx, yy = y + dy;
                        if (xx >= 0 && xx < size && yy >= 0 && yy < size) Set(xx, yy, distance != 2 && distance != 4);
                    }
            }

            void Alignment(int x, int y)
            {
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        Set(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

            public void DrawFormatBits(int mask)
            {
                int data = FormatBitsM << 3 | mask;
                int rem = data;
                for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
                int bits = (data << 10 | rem) ^ 0x5412;
                bool Bit(int i) => ((bits >> i) & 1) != 0;
                for (int i = 0; i <= 5; i++) Set(8, i, Bit(i));
                Set(8, 7, Bit(6));
                Set(8, 8, Bit(7));
                Set(7, 8, Bit(8));
                for (int i = 9; i < 15; i++) Set(14 - i, 8, Bit(i));
                for (int i = 0; i < 8; i++) Set(size - 1 - i, 8, Bit(i));
                for (int i = 8; i < 15; i++) Set(8, size - 15 + i, Bit(i));
                Set(8, size - 8, true);
            }

            void DrawVersion()
            {
                if (version < 7) return;
                int rem = version;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = version << 12 | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((bits >> i) & 1) != 0;
                    int a = size - 11 + i % 3, b = i / 3;
                    Set(a, b, bit);
                    Set(b, a, bit);
                }
            }

            public void DrawCodewords(byte[] data)
            {
                int i = 0;
                for (int right = size - 1; right >= 1; right -= 2)
                {
                    if (right == 6) right = 5;
                    for (int vert = 0; vert < size; vert++)
                        for (int j = 0; j < 2; j++)
                        {
                            int x = right - j;
                            bool upward = ((right + 1) & 2) == 0;
                            int y = upward ? size - 1 - vert : vert;
                            if (function[y, x] || i >= data.Length * 8) continue;
                            Modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                }
            }

            public void ApplyMask(int mask)
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        bool invert = mask switch
                        {
                            0 => (x + y) % 2 == 0,
                            1 => y % 2 == 0,
                            2 => x % 3 == 0,
                            3 => (x + y) % 3 == 0,
                            4 => (x / 3 + y / 2) % 2 == 0,
                            5 => x * y % 2 + x * y % 3 == 0,
                            6 => (x * y % 2 + x * y % 3) % 2 == 0,
                            _ => ((x + y) % 2 + x * y % 3) % 2 == 0
                        };
                        if (!function[y, x] && invert) Modules[y, x] = !Modules[y, x];
                    }
            }

            // Simplified penalty (runs, 2x2 blocks, dark balance) to choose a readable mask.
            public int Penalty()
            {
                int penalty = 0, dark = 0;
                for (int a = 0; a < size; a++)
                {
                    int rowRun = 1, colRun = 1;
                    for (int b = 1; b < size; b++)
                    {
                        if (Modules[a, b] == Modules[a, b - 1]) { if (++rowRun == 5) penalty += 3; else if (rowRun > 5) penalty++; }
                        else rowRun = 1;
                        if (Modules[b, a] == Modules[b - 1, a]) { if (++colRun == 5) penalty += 3; else if (colRun > 5) penalty++; }
                        else colRun = 1;
                    }
                }
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        if (Modules[y, x]) dark++;
                        if (x < size - 1 && y < size - 1 && Modules[y, x] == Modules[y, x + 1]
                            && Modules[y, x] == Modules[y + 1, x] && Modules[y, x] == Modules[y + 1, x + 1]) penalty += 3;
                    }
                int total = size * size;
                int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
                return penalty + Math.Max(0, k) * 10;
            }
        }
    }
}
