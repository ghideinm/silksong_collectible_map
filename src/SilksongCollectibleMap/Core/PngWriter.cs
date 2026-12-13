#nullable enable

using System;
using System.IO;
using System.IO.Compression;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Minimal zero-dependency pure-C# 8-bit RGB PNG writer (uses System.IO.Compression.DeflateStream).
    /// Safe to run on any background thread without touching Unity APIs.
    /// </summary>
    internal static class PngWriter
    {
        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                }
                table[n] = c;
            }
            return table;
        }

        private static uint UpdateCrc(uint crc, byte[] buf, int offset, int length)
        {
            uint c = crc;
            for (int i = 0; i < length; i++)
                c = CrcTable[(c ^ buf[offset + i]) & 0xFF] ^ (c >> 8);
            return c;
        }

        private static void WriteBigEndianUInt32(Stream s, uint v)
        {
            s.WriteByte((byte)(v >> 24));
            s.WriteByte((byte)(v >> 16));
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)v);
        }

        private static void WriteChunk(FileStream s, string type, byte[] data, int length)
        {
            WriteBigEndianUInt32(s, (uint)length);
            byte[] typeBytes = new byte[4]
            {
                (byte)type[0], (byte)type[1], (byte)type[2], (byte)type[3]
            };
            s.Write(typeBytes, 0, 4);
            if (length > 0)
                s.Write(data, 0, length);

            uint crc = 0xFFFFFFFFu;
            crc = UpdateCrc(crc, typeBytes, 0, 4);
            if (length > 0)
                crc = UpdateCrc(crc, data, 0, length);
            crc ^= 0xFFFFFFFFu;
            WriteBigEndianUInt32(s, crc);
        }

        /// <summary>
        /// Writes a top-to-bottom RGB24 byte array (length = width * height * 3) as a standard PNG file.
        /// Uses PNG Sub filter per scanline for compact size (~0.8-1.2 MB for 5000x3000 terrain maps).
        /// </summary>
        public static void WriteRgb24(string path, int width, int height, byte[] rgb)
        {
            int stride = width * 3;
            byte[] scanline = new byte[stride + 1];

            byte[] zlibPayload;
            using (var ms = new MemoryStream(Math.Max(65536, width * height / 6)))
            {
                // Zlib header: CMF=0x78 (deflate, 32K window), FLG=0x9C (default/optimal, FCHECK valid)
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);

                uint s1 = 1;
                uint s2 = 0;

                using (var deflate = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    for (int y = 0; y < height; y++)
                    {
                        int rowOff = y * stride;
                        // Filter type 1 (Sub): encodes horizontal deltas; super effective on flat terrain fills!
                        scanline[0] = 1;
                        if (width > 0)
                        {
                            scanline[1] = rgb[rowOff];
                            scanline[2] = rgb[rowOff + 1];
                            scanline[3] = rgb[rowOff + 2];
                            for (int i = 3; i < stride; i++)
                            {
                                scanline[i + 1] = (byte)(rgb[rowOff + i] - rgb[rowOff + i - 3]);
                            }
                        }

                        // Update Adler-32 over uncompressed filtered bytes
                        for (int i = 0; i < scanline.Length; i++)
                        {
                            s1 += scanline[i];
                            if (s1 >= 65521u) s1 -= 65521u;
                            s2 += s1;
                            if (s2 >= 65521u) s2 -= 65521u;
                        }

                        deflate.Write(scanline, 0, scanline.Length);
                    }
                }

                uint adler = (s2 << 16) | s1;
                WriteBigEndianUInt32(ms, adler);
                zlibPayload = ms.ToArray();
            }

            using (var fs = File.Create(path))
            {
                // PNG signature
                fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);

                // IHDR (13 bytes)
                byte[] ihdr = new byte[13];
                ihdr[0] = (byte)(width >> 24);
                ihdr[1] = (byte)(width >> 16);
                ihdr[2] = (byte)(width >> 8);
                ihdr[3] = (byte)width;
                ihdr[4] = (byte)(height >> 24);
                ihdr[5] = (byte)(height >> 16);
                ihdr[6] = (byte)(height >> 8);
                ihdr[7] = (byte)height;
                ihdr[8] = 8; // bit depth
                ihdr[9] = 2; // color type: Truecolor RGB
                ihdr[10] = 0; // compression
                ihdr[11] = 0; // filter
                ihdr[12] = 0; // interlace
                WriteChunk(fs, "IHDR", ihdr, 13);

                // IDAT
                WriteChunk(fs, "IDAT", zlibPayload, zlibPayload.Length);

                // IEND
                WriteChunk(fs, "IEND", Array.Empty<byte>(), 0);
            }
        }
    }
}
