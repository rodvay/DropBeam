using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace DropBeam
{
    internal enum QrEccLevel
    {
        Low = 0,      // ~7%
        Medium = 1,   // ~15%
        Quartile = 2, // ~25%
        High = 3      // ~30%
    }

    /// <summary>
    /// Zero-dependency, 100% ISO/IEC 18004 compliant QR Code encoder (Byte mode, Versions 1..14,
    /// GF(256) Reed-Solomon 0x11D, multi-block interleaving, BCH format &amp; Golay version codes,
    /// and full 4-rule 8-mask penalty evaluation on cloned matrices).
    /// </summary>
    internal sealed class QrCodeMatrix
    {
        public readonly int Version;
        public readonly int Size;
        private readonly bool[,] _modules;

        // ISO/IEC 18004 Table 25 Format Info ECC bits: L=01(1), M=00(0), Q=11(3), H=10(2)
        private static readonly int[] EccFormatBits = new int[] { 1, 0, 3, 2 };

        // Versions 1..14 ECC codewords per block for L, M, Q, H (index 0 unused)
        private static readonly int[,] EccCodewordsPerBlock = new int[4, 15]
        {
            { -1,  7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30 }, // Low
            { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24 }, // Medium
            { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20 }, // Quartile
            { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24 }  // High
        };

        // Versions 1..14 number of error correction blocks for L, M, Q, H (index 0 unused)
        private static readonly int[,] NumErrorCorrectionBlocks = new int[4, 15]
        {
            { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4,  4,  4,  4,  4 }, // Low
            { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5,  5,  8,  9,  9 }, // Medium
            { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8,  8, 10, 12, 16 }, // Quartile
            { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16 }  // High
        };

        private QrCodeMatrix(int version, bool[,] modules)
        {
            Version = version;
            Size = modules.GetLength(0);
            _modules = modules;
        }

        public bool GetModule(int x, int y)
        {
            if (x < 0 || x >= Size || y < 0 || y >= Size) return false;
            return _modules[y, x];
        }

        public static QrCodeMatrix EncodeText(string text, QrEccLevel ecl)
        {
            if (text == null) text = "";
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            return EncodeBytes(utf8, ecl);
        }

        public static QrCodeMatrix EncodeBytes(byte[] data, QrEccLevel ecl)
        {
            if (data == null) data = new byte[0];
            int ecIdx = (int)ecl;

            int chosenVer = -1;
            int dataCapacityBits = 0;

            for (int ver = 1; ver <= 14; ver++)
            {
                int capCodewords = GetNumDataCodewords(ver, ecIdx);
                int capBits = capCodewords * 8;
                int cciBits = (ver <= 9) ? 8 : 16;
                int neededBits = 4 + cciBits + (data.Length * 8);
                if (neededBits <= capBits)
                {
                    chosenVer = ver;
                    dataCapacityBits = capBits;
                    break;
                }
            }

            if (chosenVer < 0)
                throw new ArgumentException("QR payload exceeds Version 14 capacity.");

            // Pack Byte Mode (0100) bitstream
            List<bool> bits = new List<bool>(dataCapacityBits);
            AppendBits(0x4, 4, bits);
            AppendBits(data.Length, (chosenVer <= 9) ? 8 : 16, bits);
            for (int i = 0; i < data.Length; i++)
                AppendBits(data[i], 8, bits);

            // Up to 4 terminator zero bits
            int termLen = Math.Min(4, dataCapacityBits - bits.Count);
            AppendBits(0, termLen, bits);

            // Pad to 8-bit codeword boundary
            int padZeroBits = (8 - (bits.Count % 8)) % 8;
            AppendBits(0, padZeroBits, bits);

            // Pad alternating 0xEC (236) and 0x11 (17) codewords
            for (int padByte = 0xEC; bits.Count < dataCapacityBits; padByte ^= (0xEC ^ 0x11))
                AppendBits(padByte, 8, bits);

            byte[] dataCodewords = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++)
            {
                if (bits[i])
                    dataCodewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));
            }

            byte[] allCodewords = AddEccAndInterleave(chosenVer, ecIdx, dataCodewords);

            int size = chosenVer * 4 + 17;
            bool[,] baseModules = new bool[size, size];
            bool[,] isFunction = new bool[size, size];

            DrawFunctionPatterns(chosenVer, size, baseModules, isFunction);
            DrawCodewords(allCodewords, size, baseModules, isFunction);

            // Evaluate all 8 masks on fresh clones to find lowest ISO penalty
            int bestMask = 0;
            int minPenalty = int.MaxValue;
            bool[,] bestModules = null;

            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] candidate = (bool[,])baseModules.Clone();
                ApplyMask(mask, size, candidate, isFunction);
                DrawFormatBits(ecIdx, mask, size, candidate, isFunction);
                int penalty = ComputePenaltyScore(size, candidate);
                if (penalty < minPenalty)
                {
                    minPenalty = penalty;
                    bestMask = mask;
                    bestModules = candidate;
                }
            }

            return new QrCodeMatrix(chosenVer, bestModules);
        }

        public Bitmap RenderBitmap(int targetPixelSize, int quietZoneModules, Color darkColor, Color lightColor)
        {
            if (quietZoneModules < 4) quietZoneModules = 4;
            int totalModules = Size + quietZoneModules * 2;
            int scale = Math.Max(4, targetPixelSize / totalModules);
            int imgSize = totalModules * scale;

            Bitmap bmp = new Bitmap(imgSize, imgSize, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.Clear(lightColor);

                using (SolidBrush darkBrush = new SolidBrush(darkColor))
                {
                    for (int y = 0; y < Size; y++)
                    {
                        for (int x = 0; x < Size; x++)
                        {
                            if (_modules[y, x])
                            {
                                g.FillRectangle(
                                    darkBrush,
                                    (x + quietZoneModules) * scale,
                                    (y + quietZoneModules) * scale,
                                    scale,
                                    scale);
                            }
                        }
                    }
                }
            }
            return bmp;
        }

        private static void AppendBits(int val, int numBits, List<bool> bitList)
        {
            for (int i = numBits - 1; i >= 0; i--)
                bitList.Add(((val >> i) & 1) != 0);
        }

        private static int GetNumRawDataModules(int ver)
        {
            int size = ver * 4 + 17;
            int result = size * size;
            result -= 8 * 8 * 3; // Three 8x8 finder+separator corners
            result -= 15 * 2 + 1; // Two 15-bit format strips + 1 dark module
            result -= (size - 16) * 2; // Two timing lines (excluding separators)

            if (ver >= 2)
            {
                int numAlign = ver / 7 + 2;
                result -= (numAlign * numAlign - 3) * 25; // 5x5 alignment patterns
                result += (numAlign - 2) * 2 * 5; // Overlap between alignment patterns and timing lines
            }
            if (ver >= 7)
                result -= 6 * 3 * 2; // Two 18-bit version info blocks

            return result;
        }

        private static int GetNumDataCodewords(int ver, int ecIdx)
        {
            int rawCodewords = GetNumRawDataModules(ver) / 8;
            int eccTotal = EccCodewordsPerBlock[ecIdx, ver] * NumErrorCorrectionBlocks[ecIdx, ver];
            return rawCodewords - eccTotal;
        }

        private static byte[] AddEccAndInterleave(int ver, int ecIdx, byte[] data)
        {
            int numBlocks = NumErrorCorrectionBlocks[ecIdx, ver];
            int blockEccLen = EccCodewordsPerBlock[ecIdx, ver];
            int rawCodewords = GetNumRawDataModules(ver) / 8;
            int numShortBlocks = numBlocks - (rawCodewords % numBlocks);
            int shortBlockLen = rawCodewords / numBlocks;

            byte[][] blocksData = new byte[numBlocks][];
            byte[][] blocksEcc = new byte[numBlocks][];
            byte[] rsDiv = ReedSolomonComputeDivisor(blockEccLen);

            int k = 0;
            for (int i = 0; i < numBlocks; i++)
            {
                int datLen = shortBlockLen - blockEccLen + (i < numShortBlocks ? 0 : 1);
                byte[] dat = new byte[datLen];
                Array.Copy(data, k, dat, 0, datLen);
                k += datLen;

                blocksData[i] = dat;
                blocksEcc[i] = ReedSolomonComputeRemainder(dat, rsDiv);
            }

            byte[] result = new byte[rawCodewords];
            int pos = 0;
            int maxDatLen = shortBlockLen - blockEccLen + 1;
            for (int i = 0; i < maxDatLen; i++)
            {
                for (int j = 0; j < numBlocks; j++)
                {
                    if (i < blocksData[j].Length)
                        result[pos++] = blocksData[j][i];
                }
            }
            for (int i = 0; i < blockEccLen; i++)
            {
                for (int j = 0; j < numBlocks; j++)
                    result[pos++] = blocksEcc[j][i];
            }
            return result;
        }

        private static byte[] ReedSolomonComputeDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;

            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = GfMultiply(result[j], (byte)root);
                    if (j + 1 < degree)
                        result[j] ^= result[j + 1];
                }
                root = GfMultiply((byte)root, 0x02);
            }
            return result;
        }

        private static byte[] ReedSolomonComputeRemainder(byte[] data, byte[] divisor)
        {
            byte[] result = new byte[divisor.Length];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int j = 0; j < result.Length; j++)
                    result[j] ^= GfMultiply(divisor[j], factor);
            }
            return result;
        }

        private static byte GfMultiply(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private static int[] GetAlignmentPatternPositions(int ver)
        {
            if (ver == 1) return new int[0];
            int numAlign = ver / 7 + 2;
            int step = (ver == 32) ? 26 : (((ver * 4 + numAlign * 2 + 1) / (numAlign * 2 - 2)) * 2);
            int[] result = new int[numAlign];
            result[0] = 6;
            for (int i = numAlign - 1, pos = ver * 4 + 10; i >= 1; i--, pos -= step)
                result[i] = pos;
            return result;
        }

        private static void SetFunctionModule(int x, int y, bool isDark, bool[,] modules, bool[,] isFunction)
        {
            modules[y, x] = isDark;
            isFunction[y, x] = true;
        }

        private static void DrawFunctionPatterns(int ver, int size, bool[,] modules, bool[,] isFunction)
        {
            // Timing lines
            for (int i = 0; i < size; i++)
            {
                SetFunctionModule(6, i, (i % 2) == 0, modules, isFunction);
                SetFunctionModule(i, 6, (i % 2) == 0, modules, isFunction);
            }

            // 3 Finder patterns (centers at (3,3), (size-4,3), (3,size-4))
            DrawFinderPattern(3, 3, size, modules, isFunction);
            DrawFinderPattern(size - 4, 3, size, modules, isFunction);
            DrawFinderPattern(3, size - 4, size, modules, isFunction);

            // Alignment patterns
            int[] alignPos = GetAlignmentPatternPositions(ver);
            for (int i = 0; i < alignPos.Length; i++)
            {
                for (int j = 0; j < alignPos.Length; j++)
                {
                    if ((i == 0 && j == 0) ||
                        (i == 0 && j == alignPos.Length - 1) ||
                        (i == alignPos.Length - 1 && j == 0))
                        continue;

                    DrawAlignmentPattern(alignPos[i], alignPos[j], modules, isFunction);
                }
            }

            // Reserve Format Info modules (drawn per mask candidate later)
            DrawFormatBits(0, 0, size, modules, isFunction);

            // Version Info (ver >= 7)
            if (ver >= 7)
            {
                int rem = ver;
                for (int i = 0; i < 12; i++)
                    rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = (ver << 12) | rem;

                for (int i = 0; i < 18; i++)
                {
                    bool dark = ((bits >> i) & 1) != 0;
                    int a = size - 11 + (i % 3);
                    int b = i / 3;
                    SetFunctionModule(a, b, dark, modules, isFunction);
                    SetFunctionModule(b, a, dark, modules, isFunction);
                }
            }
        }

        private static void DrawFinderPattern(int cx, int cy, int size, bool[,] modules, bool[,] isFunction)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int xx = cx + dx;
                    int yy = cy + dy;
                    if (xx >= 0 && xx < size && yy >= 0 && yy < size)
                    {
                        int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                        SetFunctionModule(xx, yy, dist != 2 && dist != 4, modules, isFunction);
                    }
                }
            }
        }

        private static void DrawAlignmentPattern(int cx, int cy, bool[,] modules, bool[,] isFunction)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunctionModule(cx + dx, cy + dy, dist != 1, modules, isFunction);
                }
            }
        }

        private static void DrawFormatBits(int ecIdx, int mask, int size, bool[,] modules, bool[,] isFunction)
        {
            int data = (EccFormatBits[ecIdx] << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++)
                rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            // First copy around top-left finder
            for (int i = 0; i <= 5; i++) SetFunctionModule(8, i, GetBit(bits, i), modules, isFunction);
            SetFunctionModule(8, 7, GetBit(bits, 6), modules, isFunction);
            SetFunctionModule(8, 8, GetBit(bits, 7), modules, isFunction);
            SetFunctionModule(7, 8, GetBit(bits, 8), modules, isFunction);
            for (int i = 9; i < 15; i++) SetFunctionModule(14 - i, 8, GetBit(bits, i), modules, isFunction);

            // Second copy split across top-right & bottom-left
            for (int i = 0; i < 8; i++) SetFunctionModule(size - 1 - i, 8, GetBit(bits, i), modules, isFunction);
            for (int i = 8; i < 15; i++) SetFunctionModule(8, size - 15 + i, GetBit(bits, i), modules, isFunction);

            // Fixed dark module
            SetFunctionModule(8, size - 8, true, modules, isFunction);
        }

        private static bool GetBit(int x, int i)
        {
            return ((x >> i) & 1) != 0;
        }

        private static void DrawCodewords(byte[] data, int size, bool[,] modules, bool[,] isFunction)
        {
            int bitIdx = 0;
            int totalBits = data.Length * 8;

            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5; // Skip vertical timing column
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? (size - 1 - vert) : vert;
                        if (!isFunction[y, x] && bitIdx < totalBits)
                        {
                            modules[y, x] = GetBit(data[bitIdx >> 3], 7 - (bitIdx & 7));
                            bitIdx++;
                        }
                    }
                }
            }
        }

        private static void ApplyMask(int mask, int size, bool[,] modules, bool[,] isFunction)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (isFunction[y, x]) continue;
                    bool invert = false;
                    switch (mask)
                    {
                        case 0: invert = ((x + y) % 2) == 0; break;
                        case 1: invert = (y % 2) == 0; break;
                        case 2: invert = (x % 3) == 0; break;
                        case 3: invert = ((x + y) % 3) == 0; break;
                        case 4: invert = ((x / 3 + y / 2) % 2) == 0; break;
                        case 5: invert = (x * y % 2 + x * y % 3) == 0; break;
                        case 6: invert = ((x * y % 2 + x * y % 3) % 2) == 0; break;
                        case 7: invert = (((x + y) % 2 + x * y % 3) % 2) == 0; break;
                    }
                    if (invert) modules[y, x] = !modules[y, x];
                }
            }
        }

        private static int ComputePenaltyScore(int size, bool[,] m)
        {
            int penalty = 0;

            // Rule 1: >=5 consecutive same-color modules horizontally & vertically
            for (int y = 0; y < size; y++)
            {
                bool runColor = m[y, 0];
                int runLen = 1;
                for (int x = 1; x < size; x++)
                {
                    if (m[y, x] == runColor)
                    {
                        runLen++;
                        if (runLen == 5) penalty += 3;
                        else if (runLen > 5) penalty += 1;
                    }
                    else
                    {
                        runColor = m[y, x];
                        runLen = 1;
                    }
                }
            }
            for (int x = 0; x < size; x++)
            {
                bool runColor = m[0, x];
                int runLen = 1;
                for (int y = 1; y < size; y++)
                {
                    if (m[y, x] == runColor)
                    {
                        runLen++;
                        if (runLen == 5) penalty += 3;
                        else if (runLen > 5) penalty += 1;
                    }
                    else
                    {
                        runColor = m[y, x];
                        runLen = 1;
                    }
                }
            }

            // Rule 2: 2x2 same-color blocks
            for (int y = 0; y < size - 1; y++)
            {
                for (int x = 0; x < size - 1; x++)
                {
                    bool c = m[y, x];
                    if (c == m[y, x + 1] && c == m[y + 1, x] && c == m[y + 1, x + 1])
                        penalty += 3;
                }
            }

            // Rule 3: 11-module finder-like patterns (10111010000 or 00001011101) horizontally & vertically
            for (int y = 0; y < size; y++)
            {
                int bits = 0;
                for (int x = 0; x < size; x++)
                {
                    bits = ((bits << 1) & 0x7FF) | (m[y, x] ? 1 : 0);
                    if (x >= 10 && (bits == 0x5D0 || bits == 0x05D))
                        penalty += 40;
                }
            }
            for (int x = 0; x < size; x++)
            {
                int bits = 0;
                for (int y = 0; y < size; y++)
                {
                    bits = ((bits << 1) & 0x7FF) | (m[y, x] ? 1 : 0);
                    if (y >= 10 && (bits == 0x5D0 || bits == 0x05D))
                        penalty += 40;
                }
            }

            // Rule 4: Dark/light ratio balance
            int darkCount = 0;
            int total = size * size;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (m[y, x]) darkCount++;
                }
            }
            int k = (Math.Abs(darkCount * 20 - total * 10) + total - 1) / total - 1;
            if (k > 0) penalty += k * 10;

            return penalty;
        }
    }
}
