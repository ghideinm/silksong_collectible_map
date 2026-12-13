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
        [InlineData(0.28f, 18)]
        [InlineData(0.5f, 59)]
        [InlineData(1f, 235)]
        [InlineData(2f, 235)]
        public void ComputeGammaDimAlphaFollowsQuadraticPerceptualCurve(float dimFactor, byte expectedAlpha)
        {
            Assert.Equal(expectedAlpha, FogMaskCodec.ComputeGammaDimAlpha(dimFactor));
        }

        [Fact]
        public void FillFogAlphaDistinguishesVoidPanelOutlineBrightAndDimRooms()
        {
            ushort[] owners = { 0, 0, 1, 2, 3 };
            byte[] panelMask = { 0, 1, 0, 0, 0 };
            bool[] roomBright = { true, false };
            byte[] dst = new byte[5];

            FogMaskCodec.FillFogAlpha(dst, owners, panelMask, roomBright, 0.5f);

            Assert.Equal((byte)0, dst[0]);
            Assert.Equal(FogMaskCodec.PanelOutlineAlpha, dst[1]);
            Assert.Equal(FogMaskCodec.BrightAlpha, dst[2]);
            Assert.Equal(FogMaskCodec.ComputeGammaDimAlpha(0.5f), dst[3]);
            Assert.Equal(FogMaskCodec.ComputeGammaDimAlpha(0.5f), dst[4]);
        }

        private static readonly bool[] SingleFalseRoom = { false };

        [Fact]
        public void FillFogAlphaFillsAllBrightWhenRoomOwnerIsNull()
        {
            byte[] dst = new byte[4];
            FogMaskCodec.FillFogAlpha(dst, null, null, SingleFalseRoom, 0f);

            Assert.All(dst, b => Assert.Equal(FogMaskCodec.BrightAlpha, b));
        }

        [Fact]
        public void ComputeRoomBrightSignatureChangesWhenAnyRoomToggles()
        {
            bool[] a = { true, false, true, false };
            bool[] b = { true, false, true, false };
            bool[] c = { true, true, true, false };

            Assert.Equal(FogMaskCodec.ComputeRoomBrightSignature(a), FogMaskCodec.ComputeRoomBrightSignature(b));
            Assert.NotEqual(FogMaskCodec.ComputeRoomBrightSignature(a), FogMaskCodec.ComputeRoomBrightSignature(c));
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
