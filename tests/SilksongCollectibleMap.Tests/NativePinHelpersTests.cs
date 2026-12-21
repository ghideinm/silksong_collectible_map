using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class NativePinHelpersTests
    {
        [Fact]
        public void MergeBoundsUnionsDisjointSplitSubScenes()
        {
            NativePinHelpers.MergeBounds(
                -10f, 2f, -3f, 5f,
                1f, 14f, -6f, 4f,
                out float minX, out float maxX, out float minY, out float maxY);

            Assert.Equal(-10f, minX, 4);
            Assert.Equal(14f, maxX, 4);
            Assert.Equal(-6f, minY, 4);
            Assert.Equal(5f, maxY, 4);
        }

        [Fact]
        public void MergeBoundsHandlesInvertedMinMaxInputs()
        {
            NativePinHelpers.MergeBounds(
                5f, -2f, 8f, 1f,
                10f, 3f, -4f, 6f,
                out float minX, out float maxX, out float minY, out float maxY);

            Assert.Equal(-2f, minX, 4);
            Assert.Equal(10f, maxX, 4);
            Assert.Equal(-4f, minY, 4);
            Assert.Equal(8f, maxY, 4);
        }

        [Theory]
        [InlineData(0.0f, 0.0f)]
        [InlineData(0.5f, 0.5f)]
        [InlineData(0.05f, 0.95f)]
        [InlineData(0.25f, 0.72f)]
        [InlineData(1.0f, 1.0f)]
        public void ProjectRealToLocalAndBackRoundTripsExactly(float u, float v)
        {
            const float ox = 120f;
            const float oy = 45f;
            const float imgH = 2000f;
            const float roomRx = 400f;
            const float roomRy = 600f;
            const float roomTw = 80f;
            const float roomTh = 40f;
            const float sbMinX = -12.5f;
            const float sbMaxX = 3.5f;
            const float sbMinY = -6.0f;
            const float sbMaxY = 2.0f;

            float mx = (roomRx + u * roomTw) - ox;
            float my = imgH - ((roomRy + v * roomTh) - oy);

            NativePinHelpers.ProjectRealToLocal(
                mx, my, ox, oy, imgH, roomRx, roomRy, roomTw, roomTh,
                sbMinX, sbMaxX, sbMinY, sbMaxY,
                out float localX, out float localY);

            Assert.Equal(sbMinX + (sbMaxX - sbMinX) * u, localX, 4);
            Assert.Equal(sbMinY + (sbMaxY - sbMinY) * v, localY, 4);

            NativePinHelpers.ProjectLocalToReal(
                localX, localY, sbMinX, sbMaxX, sbMinY, sbMaxY,
                ox, oy, imgH, roomRx, roomRy, roomTw, roomTh,
                0f, 1f,
                out float roundTripMx, out float roundTripMy);

            Assert.Equal(mx, roundTripMx, 3);
            Assert.Equal(my, roundTripMy, 3);
        }

        [Fact]
        public void ProjectRealToLocalStaysWithinMarkerBoundsNotShiftedByWorldOffset()
        {
            // Simulated room at GameMap-local (-10..10, -4..4) — would be ~400 units off if double-transformed
            const float sbMinX = -10f;
            const float sbMaxX = 10f;
            const float sbMinY = -4f;
            const float sbMaxY = 4f;

            NativePinHelpers.ProjectRealToLocal(
                mx: 50f, my: 950f,
                ox: 0f, oy: 0f, imgH: 1000f,
                roomRx: 0f, roomRy: 0f, roomTw: 100f, roomTh: 100f,
                sbMinX, sbMaxX, sbMinY, sbMaxY,
                out float localX, out float localY);

            Assert.Equal(0f, localX, 4);
            Assert.Equal(0f, localY, 4);
        }

        [Fact]
        public void ProjectLocalToRealRespectsUvClampingForNonPlayerPins()
        {
            NativePinHelpers.ProjectLocalToReal(
                localX: -10f, localY: 10f,
                sbMinX: -10f, sbMaxX: 10f, sbMinY: -10f, sbMaxY: 10f,
                ox: 0f, oy: 0f, imgH: 100f,
                roomRx: 0f, roomRy: 0f, roomTw: 100f, roomTh: 100f,
                minUv: 0.15f, maxUv: 0.85f,
                out float mx, out float my);

            Assert.Equal(15f, mx, 3);
            Assert.Equal(15f, my, 3);
        }

        [Theory]
        [InlineData("Bay_01_Main", "Bay_01")]
        [InlineData("Bone_10_left", "Bone_10")]
        [InlineData("Dust_11_right", "Dust_11")]
        [InlineData("Room_Forge_right", "Room_Forge")]
        [InlineData("Coral_42_top", "Coral_42")]
        [InlineData("Ant_21", "Ant_21")]
        public void NormalizeVanillaMapSceneNameStripsSplitSuffixes(string raw, string expected)
        {
            Assert.Equal(expected, NativePinHelpers.NormalizeVanillaMapSceneName(raw));
        }

        [Theory]
        [InlineData("flea caravan pin_pin_caravan", false, false)]
        [InlineData("flea caravan pin_pin_caravan", true, true)]
        [InlineData("flea tracker bone_01", false, true)]
        [InlineData("savedflea_01_pin", false, true)]
        [InlineData("caravanlechsaved", false, true)]
        [InlineData("tamedgiantflea", false, true)]
        [InlineData("shade_pin", false, true)]
        [InlineData("cocoon_pin", false, true)]
        [InlineData("bellway_pin", false, false)]
        [InlineData("", false, false)]
        public void ShouldSkipNativePoiPinFiltersTrackerAndShadeWithoutSkippingCaravan(
            string pinNameLower,
            bool isInFleaHierarchy,
            bool expectedSkip)
        {
            Assert.Equal(expectedSkip, NativePinHelpers.ShouldSkipNativePoiPin(pinNameLower, isInFleaHierarchy));
        }

        [Theory]
        [InlineData(2, 2, 0, true)]
        [InlineData(1, 2, 0, false)]
        [InlineData(1, 2, 1, true)]
        [InlineData(2, 2, 1, false)]
        [InlineData(1, 2, 2, true)]
        [InlineData(2, 2, 2, false)]
        [InlineData(3, 2, 3, true)]
        [InlineData(2, 2, 3, false)]
        [InlineData(2, 2, 99, false)]
        public void EvaluateNumTestHandlesAllOperatorsAndUnknown(int actual, int expected, int op, bool result)
        {
            Assert.Equal(result, NativePinHelpers.EvaluateNumTest(actual, expected, op));
        }

        [Theory]
        [InlineData("Cog_09_Destroyed", "Cog_09")]
        [InlineData("Dust_Maze_08_completed", "Dust_Maze_08")]
        [InlineData("Room_Diving_Bell_Abyss_Fixed", "Room_Diving_Bell_Abyss")]
        [InlineData("Bay_Island_Test", "Bay_Island_Test")]
        [InlineData("Bone_10", "Bone_10")]
        [InlineData("", "")]
        public void StripStateVariantSuffixMapsVariantScenesToBaseRoom(string raw, string expected)
        {
            Assert.Equal(expected, NativePinHelpers.StripStateVariantSuffix(raw));
        }
    }
}
