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
