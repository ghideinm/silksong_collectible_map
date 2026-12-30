#nullable enable

using System;
using System.IO;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Pure-C# codecs and math for 1x room-ownership RLE maps and Alpha8 fog masks.
    /// Zero Unity runtime dependency so it can be unit-tested directly on .NET.
    /// </summary>
    internal static class FogMaskCodec
    {
        internal const byte BrightAlpha = 238;
        internal const byte PanelOutlineAlpha = 115;

        internal const byte TierUnmappedZone = 0;
        internal const byte TierUnvisitedRoom = 1;
        internal const byte TierBright = 2;

        private static int ValidateRoomOwnerEncodeArgs(Stream output, int width, int height, ushort[] owners)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (owners == null) throw new ArgumentNullException(nameof(owners));
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Dimensions must be positive.");
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), "Dimensions must be positive.");
            int total = checked(width * height);
            if (owners.Length != total) throw new ArgumentException("Owner buffer length does not match width * height.", nameof(owners));
            return total;
        }

        public static void EncodeRoomOwnerRle(Stream output, int width, int height, ushort[] owners)
        {
            int total = ValidateRoomOwnerEncodeArgs(output, width, height, owners);

            using (var bw = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                bw.Write((uint)width);
                bw.Write((uint)height);

                int i = 0;
                while (i < total)
                {
                    ushort val = owners[i];
                    int run = 1;
                    while (i + run < total && run < ushort.MaxValue && owners[i + run] == val)
                    {
                        run++;
                    }
                    bw.Write((ushort)run);
                    bw.Write(val);
                    i += run;
                }
            }
        }

        /// <summary>
        /// Encodes a top-down room-owner grid (<c>row = 0</c> at top, <c>row = height - 1</c> at bottom)
        /// directly into Unity bottom-to-top RLE order (<c>row = height - 1</c> down to <c>0</c>)
        /// without allocating an intermediate flipped buffer.
        /// </summary>
        public static void EncodeRoomOwnerRleBottomToTop(Stream output, int width, int height, ushort[] owners)
        {
            ValidateRoomOwnerEncodeArgs(output, width, height, owners);

            using (var bw = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                bw.Write((uint)width);
                bw.Write((uint)height);

                ushort curVal = owners[(height - 1) * width];
                int runLen = 0;
                for (int row = height - 1; row >= 0; row--)
                {
                    int rowOff = row * width;
                    for (int col = 0; col < width; col++)
                    {
                        ushort v = owners[rowOff + col];
                        if (v == curVal && runLen < ushort.MaxValue)
                        {
                            runLen++;
                        }
                        else
                        {
                            bw.Write((ushort)runLen);
                            bw.Write(curVal);
                            curVal = v;
                            runLen = 1;
                        }
                    }
                }
                if (runLen > 0)
                {
                    bw.Write((ushort)runLen);
                    bw.Write(curVal);
                }
            }
        }

        public static ushort[]? DecodeRoomOwnerRle(Stream input, int expectedWidth, int expectedHeight, out int actualWidth, out int actualHeight)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (expectedWidth <= 0) throw new ArgumentOutOfRangeException(nameof(expectedWidth), "Expected dimensions must be positive.");
            if (expectedHeight <= 0) throw new ArgumentOutOfRangeException(nameof(expectedHeight), "Expected dimensions must be positive.");

            actualWidth = 0;
            actualHeight = 0;
            if (input.Length - input.Position < 8)
            {
                return null;
            }

            using (var br = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                uint rawWidth = br.ReadUInt32();
                uint rawHeight = br.ReadUInt32();
                actualWidth = rawWidth <= int.MaxValue ? (int)rawWidth : -1;
                actualHeight = rawHeight <= int.MaxValue ? (int)rawHeight : -1;
                if (rawWidth != (uint)expectedWidth || rawHeight != (uint)expectedHeight)
                {
                    return null;
                }

                int total = checked(expectedWidth * expectedHeight);
                var owners = new ushort[total];
                int pos = 0;
                while (pos < total && input.Length - input.Position >= 4)
                {
                    int cnt = br.ReadUInt16();
                    ushort val = br.ReadUInt16();
                    if (cnt == 0)
                    {
                        continue;
                    }
                    int run = Math.Min(total - pos, cnt);
                    int end = pos + run;
                    for (int i = pos; i < end; i++)
                    {
                        owners[i] = val;
                    }
                    pos = end;
                }

                return owners;
            }
        }

        public static ulong ComputeRoomTierSignature(byte[] roomTier)
        {
            if (roomTier == null) throw new ArgumentNullException(nameof(roomTier));

            ulong sig = 14695981039346656037UL;
            for (int i = 0; i < roomTier.Length; i++)
            {
                sig ^= roomTier[i];
                sig *= 1099511628211UL;
            }
            return sig;
        }

        // Unity's linear-space SoftMask RenderTexture applies ~1.85x gamma attenuation to Alpha8 mask samples.
        // Pre-compensating with opacity^0.54 makes the F1 0%~100% slider perceptually linear on screen.
        private const double PerceptualPreGamma = 0.54;

        public static byte ComputeOpacityAlpha(float opacity)
        {
            float clamped = Math.Clamp(opacity, 0f, 1f);
            if (clamped <= 0f) return 0;
            if (clamped >= 1f) return BrightAlpha;
            int scaled = (int)Math.Round(Math.Pow(clamped, PerceptualPreGamma) * BrightAlpha, MidpointRounding.ToEven);
            return (byte)Math.Clamp(scaled, 1, BrightAlpha);
        }

        public static void FillFogAlpha(
            byte[] destination,
            ushort[]? roomOwner,
            byte[]? panelMask,
            byte[] roomTier,
            float unvisitedRoomOpacity,
            float unmappedZoneOpacity)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            if (roomTier == null) throw new ArgumentNullException(nameof(roomTier));

            byte unvisitedAlpha = ComputeOpacityAlpha(unvisitedRoomOpacity);
            byte unmappedAlpha = ComputeOpacityAlpha(unmappedZoneOpacity);
            int n = destination.Length;
            int rCount = roomTier.Length;

            if (roomOwner == null)
            {
                for (int i = 0; i < n; i++)
                    destination[i] = BrightAlpha;
                return;
            }

            for (int i = 0; i < n; i++)
            {
                int oid = roomOwner[i];
                if (oid == 0)
                {
                    destination[i] = (panelMask != null && panelMask[i] != 0) ? PanelOutlineAlpha : (byte)0;
                    continue;
                }
                int rid = oid - 1;
                byte tier = rid < rCount ? roomTier[rid] : TierUnmappedZone;
                destination[i] = tier switch
                {
                    TierBright => BrightAlpha,
                    TierUnvisitedRoom => unvisitedAlpha,
                    _ => unmappedAlpha,
                };
            }
        }

        public static void MarkPanelOutline(byte[] mask, int tw, int th, int x0, int y0, int x1, int y1, int width)
        {
            if (mask == null) throw new ArgumentNullException(nameof(mask));

            void Fill(int ax0, int ay0, int ax1, int ay1)
            {
                int cx0 = Math.Max(0, Math.Min(ax0, ax1));
                int cx1 = Math.Min(tw - 1, Math.Max(ax0, ax1));
                int cy0 = Math.Max(0, Math.Min(ay0, ay1));
                int cy1 = Math.Min(th - 1, Math.Max(ay0, ay1));
                for (int y = cy0; y <= cy1; y++)
                {
                    int uy = th - 1 - y;
                    int rowOff = uy * tw;
                    for (int x = cx0; x <= cx1; x++)
                        mask[rowOff + x] = 1;
                }
            }

            Fill(x0, y0, x1, y0 + width - 1);
            Fill(x0, y1 - width + 1, x1, y1);
            Fill(x0, y0, x0 + width - 1, y1);
            Fill(x1 - width + 1, y0, x1, y1);
        }
    }
}
