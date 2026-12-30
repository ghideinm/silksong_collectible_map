using System;
using System.IO;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class FogMaskCodecTests
    {
        [Fact]
        public void EncodeAndDecodeRoomOwnerRleRoundTripsAcrossMultiRunBoundaries()
        {
            const int width = 300;
            const int height = 250; // 75,000 pixels (> ushort.MaxValue = 65,535)
            var owners = new ushort[width * height];

            // Long single-value run exceeding 65,535 followed by mixed room IDs
            for (int i = 0; i < 70000; i++)
                owners[i] = 42;
            for (int i = 70000; i < 72000; i++)
                owners[i] = 0;
            for (int i = 72000; i < owners.Length; i++)
                owners[i] = (ushort)(1 + (i % 7));

            using var ms = new MemoryStream();
            FogMaskCodec.EncodeRoomOwnerRle(ms, width, height, owners);

            ms.Position = 0;
            ushort[]? decoded = FogMaskCodec.DecodeRoomOwnerRle(ms, width, height, out int actualW, out int actualH);

            Assert.Equal(width, actualW);
            Assert.Equal(height, actualH);
            Assert.NotNull(decoded);
            Assert.Equal(owners, decoded);
        }

        [Fact]
        public void EncodeRoomOwnerRleBottomToTopFlipsRowsAndRoundTripsWithDecode()
        {
            const int width = 5;
            const int height = 4;
            var topDown = new ushort[width * height];
            for (int row = 0; row < height; row++)
            {
                for (int col = 0; col < width; col++)
                {
                    topDown[row * width + col] = (ushort)((row + 1) * 10 + col);
                }
            }

            using var ms = new MemoryStream();
            FogMaskCodec.EncodeRoomOwnerRleBottomToTop(ms, width, height, topDown);

            ms.Position = 0;
            ushort[]? decoded = FogMaskCodec.DecodeRoomOwnerRle(ms, width, height, out int actualW, out int actualH);

            Assert.Equal(width, actualW);
            Assert.Equal(height, actualH);
            Assert.NotNull(decoded);
            for (int row = 0; row < height; row++)
            {
                int flippedRow = height - 1 - row;
                for (int col = 0; col < width; col++)
                {
                    Assert.Equal(topDown[row * width + col], decoded![flippedRow * width + col]);
                }
            }
        }

        [Fact]
        public void EncodeRoomOwnerRleBottomToTopHandlesLongRunsAcrossRowsAndUInt16Boundaries()
        {
            const int width = 300;
            const int height = 250; // 75,000 pixels (> ushort.MaxValue = 65,535)
            var topDown = new ushort[width * height];

            // Fill bottom rows with a constant value exceeding 65,535 pixels, then distinct values near top rows
            for (int row = 0; row < height; row++)
            {
                for (int col = 0; col < width; col++)
                {
                    int idx = row * width + col;
                    topDown[idx] = row >= 20 ? (ushort)42 : (ushort)(1 + ((row * 3 + col) % 11));
                }
            }

            using var ms = new MemoryStream();
            FogMaskCodec.EncodeRoomOwnerRleBottomToTop(ms, width, height, topDown);

            ms.Position = 0;
            ushort[]? decoded = FogMaskCodec.DecodeRoomOwnerRle(ms, width, height, out int actualW, out int actualH);

            Assert.Equal(width, actualW);
            Assert.Equal(height, actualH);
            Assert.NotNull(decoded);
            for (int row = 0; row < height; row++)
            {
                int flippedRow = height - 1 - row;
                for (int col = 0; col < width; col++)
                {
                    Assert.Equal(topDown[row * width + col], decoded![flippedRow * width + col]);
                }
            }
        }

        [Fact]
        public void DecodeRoomOwnerRleReturnsNullOnDimensionMismatch()
        {
            var owners = new ushort[16];
            using var ms = new MemoryStream();
            FogMaskCodec.EncodeRoomOwnerRle(ms, 4, 4, owners);

            ms.Position = 0;
            ushort[]? decoded = FogMaskCodec.DecodeRoomOwnerRle(ms, 8, 2, out int actualW, out int actualH);

            Assert.Null(decoded);
            Assert.Equal(4, actualW);
            Assert.Equal(4, actualH);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void DecodeRoomOwnerRleSafelyStopsOnTruncatedTrailingBytes(int trailingBytes)
        {
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(4u);
                bw.Write(4u);
                bw.Write((ushort)6);
                bw.Write((ushort)9);
                for (int i = 0; i < trailingBytes; i++)
                {
                    bw.Write((byte)(0xA0 + i));
                }
            }

            ms.Position = 0;
            ushort[]? decoded = FogMaskCodec.DecodeRoomOwnerRle(ms, 4, 4, out int actualW, out int actualH);

            Assert.Equal(4, actualW);
            Assert.Equal(4, actualH);
            Assert.NotNull(decoded);
            Assert.Equal(16, decoded!.Length);
            for (int i = 0; i < 6; i++)
                Assert.Equal((ushort)9, decoded[i]);
            for (int i = 6; i < 16; i++)
                Assert.Equal((ushort)0, decoded[i]);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        [InlineData(7)]
        public void DecodeRoomOwnerRleReturnsNullOnTruncatedHeader(int headerBytes)
        {
            using var ms = new MemoryStream(new byte[headerBytes]);

            ushort[]? decoded = FogMaskCodec.DecodeRoomOwnerRle(ms, 4, 4, out int actualW, out int actualH);

            Assert.Null(decoded);
            Assert.Equal(0, actualW);
            Assert.Equal(0, actualH);
        }

        [Theory]
        [InlineData(50000, 50000)]
        [InlineData(65536, 65537)]
        public void DecodeRoomOwnerRleThrowsOverflowExceptionWhenDimensionProductOverflows(int width, int height)
        {
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                bw.Write((uint)width);
                bw.Write((uint)height);
            }

            ms.Position = 0;
            Assert.Throws<OverflowException>(() => FogMaskCodec.DecodeRoomOwnerRle(ms, width, height, out _, out _));
        }

        [Theory]
        [InlineData(50000, 50000)]
        [InlineData(65536, 65537)]
        public void EncodeRoomOwnerRleBottomToTopThrowsOverflowExceptionWhenDimensionProductOverflows(int width, int height)
        {
            using var ms = new MemoryStream();
            var dummy = new ushort[1];
            Assert.Throws<OverflowException>(() => FogMaskCodec.EncodeRoomOwnerRleBottomToTop(ms, width, height, dummy));
        }

        [Theory]
        [InlineData(-0.5f, 0)]
        [InlineData(0f, 0)]
        [InlineData(0.10f, 69)]
        [InlineData(0.25f, 113)]
        [InlineData(0.50f, 164)]
        [InlineData(1f, 238)]
        [InlineData(2f, 238)]
        public void ComputeOpacityAlphaAppliesPerceptualSoftMaskCompensation(float opacity, byte expectedAlpha)
        {
            Assert.Equal(expectedAlpha, FogMaskCodec.ComputeOpacityAlpha(opacity));
        }

        [Fact]
        public void FillFogAlphaDistinguishesVoidPanelOutlineBrightUnvisitedAndUnmappedRooms()
        {
            ushort[] owners = { 0, 0, 1, 2, 3, 4 };
            byte[] panelMask = { 0, 1, 0, 0, 0, 0 };
            byte[] roomTier =
            {
                FogMaskCodec.TierBright,
                FogMaskCodec.TierUnvisitedRoom,
                FogMaskCodec.TierUnmappedZone,
            };
            byte[] dst = new byte[6];

            FogMaskCodec.FillFogAlpha(dst, owners, panelMask, roomTier, 0.50f, 0.25f);

            Assert.Equal((byte)0, dst[0]);
            Assert.Equal(FogMaskCodec.PanelOutlineAlpha, dst[1]);
            Assert.Equal(FogMaskCodec.BrightAlpha, dst[2]);
            Assert.Equal(FogMaskCodec.ComputeOpacityAlpha(0.50f), dst[3]);
            Assert.Equal(FogMaskCodec.ComputeOpacityAlpha(0.25f), dst[4]);
            Assert.Equal(FogMaskCodec.ComputeOpacityAlpha(0.25f), dst[5]);
        }

        private static readonly byte[] SingleUnmappedRoom = { FogMaskCodec.TierUnmappedZone };

        [Fact]
        public void FillFogAlphaFillsAllBrightWhenRoomOwnerIsNull()
        {
            byte[] dst = new byte[4];
            FogMaskCodec.FillFogAlpha(dst, null, null, SingleUnmappedRoom, 0f, 0f);

            Assert.All(dst, b => Assert.Equal(FogMaskCodec.BrightAlpha, b));
        }

        [Fact]
        public void ComputeRoomTierSignatureChangesWhenAnyRoomTierChanges()
        {
            byte[] a = { FogMaskCodec.TierBright, FogMaskCodec.TierUnvisitedRoom, FogMaskCodec.TierUnmappedZone };
            byte[] b = { FogMaskCodec.TierBright, FogMaskCodec.TierUnvisitedRoom, FogMaskCodec.TierUnmappedZone };
            byte[] c = { FogMaskCodec.TierBright, FogMaskCodec.TierBright, FogMaskCodec.TierUnmappedZone };

            Assert.Equal(FogMaskCodec.ComputeRoomTierSignature(a), FogMaskCodec.ComputeRoomTierSignature(b));
            Assert.NotEqual(FogMaskCodec.ComputeRoomTierSignature(a), FogMaskCodec.ComputeRoomTierSignature(c));
        }

        [Fact]
        public void MarkPanelOutlineFlipsTopDownCoordinatesToUnityBottomUpOrder()
        {
            byte[] mask = new byte[10 * 10];
            FogMaskCodec.MarkPanelOutline(mask, 10, 10, 2, 1, 5, 4, 1);

            // Top edge y=1 in top-down maps to uy = 10 - 1 - 1 = 8
            Assert.Equal((byte)1, mask[8 * 10 + 2]);
            Assert.Equal((byte)1, mask[8 * 10 + 5]);
            // Interior point (3, 2) -> uy=7 should remain 0
            Assert.Equal((byte)0, mask[7 * 10 + 3]);
            // Bottom edge y=4 -> uy=5
            Assert.Equal((byte)1, mask[5 * 10 + 3]);
        }
    }
}
