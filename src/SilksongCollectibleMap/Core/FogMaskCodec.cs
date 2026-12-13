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
        internal const byte MaxDimAlpha = 235;
        internal const byte PanelOutlineAlpha = 115;

        public static void EncodeRoomOwnerRle(Stream output, int width, int height, ushort[] owners)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (owners == null) throw new ArgumentNullException(nameof(owners));
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Dimensions must be positive.");
            if (owners.Length != width * height) throw new ArgumentException("Owner buffer length does not match width * height.", nameof(owners));

            using (var bw = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                bw.Write((uint)width);
                bw.Write((uint)height);

                int total = owners.Length;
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

        public static ushort[]? DecodeRoomOwnerRle(Stream input, int expectedWidth, int expectedHeight, out int actualWidth, out int actualHeight)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            using (var br = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                actualWidth = (int)br.ReadUInt32();
                actualHeight = (int)br.ReadUInt32();
                if (actualWidth != expectedWidth || actualHeight != expectedHeight)
                {
                    return null;
                }

                int total = expectedWidth * expectedHeight;
                var owners = new ushort[total];
                int pos = 0;
                while (pos < total && input.Position < input.Length)
                {
                    int cnt = br.ReadUInt16();
                    ushort val = br.ReadUInt16();
                    int end = Math.Min(total, pos + cnt);
                    for (int i = pos; i < end; i++)
                    {
                        owners[i] = val;
                    }
                    pos = end;
                }

                return owners;
            }
        }

        public static ulong ComputeRoomBrightSignature(bool[] roomBright)
        {
            if (roomBright == null) throw new ArgumentNullException(nameof(roomBright));

            ulong sig = 14695981039346656037UL;
            for (int i = 0; i < roomBright.Length; i++)
            {
                sig ^= roomBright[i] ? 1UL : 0UL;
                sig *= 1099511628211UL;
            }
            return sig;
        }

        public static byte ComputeGammaDimAlpha(float dimFactor)
        {
            float clamped = Math.Clamp(dimFactor, 0f, 1f);
            int scaled = (int)Math.Round(clamped * clamped * MaxDimAlpha, MidpointRounding.ToEven);
            return (byte)Math.Clamp(scaled, 0, MaxDimAlpha);
        }

        public static void FillFogAlpha(byte[] destination, ushort[]? roomOwner, byte[]? panelMask, bool[] roomBright, float dimFactor)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            if (roomBright == null) throw new ArgumentNullException(nameof(roomBright));

            byte dimAlpha = ComputeGammaDimAlpha(dimFactor);
            int n = destination.Length;
            int rCount = roomBright.Length;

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
                destination[i] = (rid < rCount && roomBright[rid]) ? BrightAlpha : dimAlpha;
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
