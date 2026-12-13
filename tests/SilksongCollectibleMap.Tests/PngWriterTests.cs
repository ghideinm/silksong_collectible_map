using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class PngWriterTests
    {
        private static readonly byte[] ExpectedSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        [Theory]
        [InlineData(1, 1)]
        [InlineData(17, 13)]
        [InlineData(64, 32)]
        public void WriteRgb24ProducesValidPngWithLosslessPixelRoundTrip(int width, int height)
        {
            byte[] source = new byte[width * height * 3];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int idx = (y * width + x) * 3;
                    source[idx] = (byte)((x * 13 + y * 7) & 0xFF);
                    source[idx + 1] = (byte)((x * 3 + y * 19 + 41) & 0xFF);
                    source[idx + 2] = (byte)((x * 29 ^ y * 11) & 0xFF);
                }
            }

            string tempPath = Path.Combine(Path.GetTempPath(), $"scm_png_test_{Guid.NewGuid():N}.png");
            try
            {
                PngWriter.WriteRgb24(tempPath, width, height, source);
                byte[] bytes = File.ReadAllBytes(tempPath);

                Assert.True(bytes.Length > 8);
                Assert.Equal(ExpectedSignature, bytes[..8]);

                int offset = 8;
                byte[]? idatPayload = null;
                bool sawIhdr = false;
                bool sawIend = false;

                while (offset < bytes.Length)
                {
                    uint chunkLen = ReadBigEndianUInt32(bytes, offset);
                    string chunkType = Encoding.ASCII.GetString(bytes, offset + 4, 4);
                    int dataStart = offset + 8;
                    int crcStart = dataStart + (int)chunkLen;
                    uint storedCrc = ReadBigEndianUInt32(bytes, crcStart);
                    uint computedCrc = ComputeCrc32(bytes, offset + 4, 4 + (int)chunkLen);

                    Assert.Equal(computedCrc, storedCrc);

                    if (chunkType == "IHDR")
                    {
                        sawIhdr = true;
                        Assert.Equal(13u, chunkLen);
                        Assert.Equal((uint)width, ReadBigEndianUInt32(bytes, dataStart));
                        Assert.Equal((uint)height, ReadBigEndianUInt32(bytes, dataStart + 4));
                        Assert.Equal(8, bytes[dataStart + 8]);
                        Assert.Equal(2, bytes[dataStart + 9]);
                    }
                    else if (chunkType == "IDAT")
                    {
                        idatPayload = bytes[dataStart..crcStart];
                    }
                    else if (chunkType == "IEND")
                    {
                        sawIend = true;
                        Assert.Equal(0u, chunkLen);
                    }

                    offset = crcStart + 4;
                }

                Assert.True(sawIhdr);
                Assert.True(sawIend);
                Assert.NotNull(idatPayload);
                Assert.True(idatPayload!.Length >= 6);
                Assert.Equal(0x78, idatPayload[0]);
                Assert.Equal(0x9C, idatPayload[1]);

                // Decompress zlib body (skip 2-byte header and 4-byte Adler-32 trailer)
                byte[] rawScanlines;
                using (var compressed = new MemoryStream(idatPayload, 2, idatPayload.Length - 6))
                using (var deflate = new DeflateStream(compressed, CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    deflate.CopyTo(output);
                    rawScanlines = output.ToArray();
                }

                // Verify Adler-32 trailer matches uncompressed filtered bytes
                uint storedAdler = ReadBigEndianUInt32(idatPayload, idatPayload.Length - 4);
                Assert.Equal(ComputeAdler32(rawScanlines), storedAdler);

                // Reconstruct RGB24 from PNG Sub filter (type 1)
                int stride = width * 3;
                Assert.Equal(height * (stride + 1), rawScanlines.Length);

                byte[] decoded = new byte[source.Length];
                for (int y = 0; y < height; y++)
                {
                    int srcRow = y * (stride + 1);
                    Assert.Equal(1, rawScanlines[srcRow]);
                    int dstRow = y * stride;
                    for (int i = 0; i < stride; i++)
                    {
                        byte left = i >= 3 ? decoded[dstRow + i - 3] : (byte)0;
                        decoded[dstRow + i] = (byte)(rawScanlines[srcRow + 1 + i] + left);
                    }
                }

                Assert.Equal(source, decoded);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static uint ReadBigEndianUInt32(byte[] buf, int offset)
        {
            return ((uint)buf[offset] << 24)
                | ((uint)buf[offset + 1] << 16)
                | ((uint)buf[offset + 2] << 8)
                | buf[offset + 3];
        }

        private static uint ComputeCrc32(byte[] buf, int offset, int length)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < length; i++)
            {
                crc ^= buf[offset + i];
                for (int k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? (0xEDB88320u ^ (crc >> 1)) : (crc >> 1);
                }
            }
            return crc ^ 0xFFFFFFFFu;
        }

        private static uint ComputeAdler32(byte[] data)
        {
            uint s1 = 1;
            uint s2 = 0;
            for (int i = 0; i < data.Length; i++)
            {
                s1 = (s1 + data[i]) % 65521u;
                s2 = (s2 + s1) % 65521u;
            }
            return (s2 << 16) | s1;
        }
    }
}
