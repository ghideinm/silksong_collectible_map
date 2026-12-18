using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public class CanvasLayoutTests
    {
        [Fact]
        public void PackInsetPanels_SmallSet_StaysOnRightWithoutOverlap()
        {
            var sizes = new List<(int W, int H)>
            {
                (800, 600),
                (700, 500),
                (900, 700),
            };

            var rects = TerrainCacheBuilder.PackInsetPanels(
                mainMinX: 0,
                mainMinY: 0,
                mainMaxX: 4000,
                mainMaxY: 2600,
                panelSizes: sizes);

            Assert.Equal(sizes.Count, rects.Count);
            AssertNoOverlap(0, 0, 4000, 2600, rects);
            Assert.All(rects, r => Assert.True(r.X0 >= 4140));
        }

        [Fact]
        public void PackInsetPanels_ManyPanels_WrapsBelowMainMapAndStaysWithinBudget()
        {
            // Simulate a heavily fragmented graph (30 large inset panels) that previously exploded width past 12000px
            var sizes = new List<(int W, int H)>();
            for (int i = 0; i < 30; i++)
                sizes.Add((900 + (i % 3) * 150, 520 + (i % 4) * 110));

            var rects = TerrainCacheBuilder.PackInsetPanels(
                mainMinX: 0,
                mainMinY: 0,
                mainMaxX: 4200,
                mainMaxY: 2600,
                panelSizes: sizes);

            Assert.Equal(sizes.Count, rects.Count);
            AssertNoOverlap(0, 0, 4200, 2600, rects);

            // Must have overflowed into bottom band instead of stretching horizontally forever
            Assert.Contains(rects, r => r.Y1 <= 0);

            int minX = System.Math.Min(0, rects.Min(r => r.X0));
            int minY = System.Math.Min(0, rects.Min(r => r.Y0));
            int maxX = System.Math.Max(4200, rects.Max(r => r.X1));
            int maxY = System.Math.Max(2600, rects.Max(r => r.Y1));
            int tw = (maxX - minX) + 120;
            int th = (maxY - minY) + 120;

            Assert.True(tw <= 8192, $"Expected compact width <= 8192, got {tw}x{th}");
            Assert.True(TerrainCacheBuilder.ValidateCanvasBudget(tw, th, out string err), err);
        }

        [Fact]
        public void PackInsetPanels_MixedHeightsBackfillRightColumnsWithoutOverlap()
        {
            var sizes = new List<(int W, int H)>
            {
                (1100, 2500),
                (1150, 1550),
                (450, 850),
                (1100, 780),
                (720, 560),
                (1070, 520),
                (1120, 500),
                (1080, 350),
                (885, 324),
                (686, 319),
                (656, 315),
                (339, 414),
            };

            var rects = TerrainCacheBuilder.PackInsetPanels(
                mainMinX: 60,
                mainMinY: 60,
                mainMaxX: 3197,
                mainMaxY: 3007,
                panelSizes: sizes,
                maxAxis: 8192);

            Assert.Equal(sizes.Count, rects.Count);
            AssertNoOverlap(60, 60, 3197, 3007, rects);

            int maxX = System.Math.Max(3197, rects.Max(r => r.X1));
            int tw = (maxX - 60) + 120;
            Assert.True(tw <= 8192, $"Expected 12 Silksong panels to stay <= 8192px wide, got {tw}");
        }

        [Theory]
        [InlineData(0, 1000, 16384, false)]
        [InlineData(1000, -5, 16384, false)]
        [InlineData(8055, 3067, 8192, true)]
        [InlineData(12475, 2707, 8192, false)]
        [InlineData(12475, 2707, 16384, true)]
        [InlineData(16385, 1000, 16384, false)]
        [InlineData(12000, 8000, 16384, false)] // 96M > 64M area budget
        public void ValidateCanvasBudget_EnforcesAxisAndAreaLimits(int w, int h, int maxTex, bool expected)
        {
            bool ok = TerrainCacheBuilder.ValidateCanvasBudget(w, h, out string reason, maxTex);
            Assert.Equal(expected, ok);
            if (!expected)
                Assert.False(string.IsNullOrEmpty(reason));
        }

        [Fact]
        public void TileHasVisibleContent_SkipsPureEmptyTilesAndKeepsTerrainOrPanelTiles()
        {
            int tw = 16, th = 16;
            byte[] zoneGrid = new byte[tw * th];
            byte[] wallZone = new byte[tw * th];
            byte[] crust = new byte[tw * th];

            Assert.False(TerrainCacheBuilder.TileHasVisibleContent(zoneGrid, wallZone, crust, tw, th, 8, 8, 8, 8, null, 0, 0));

            wallZone[10 * tw + 10] = 1;
            Assert.True(TerrainCacheBuilder.TileHasVisibleContent(zoneGrid, wallZone, crust, tw, th, 8, 8, 8, 8, null, 0, 0));
            Assert.False(TerrainCacheBuilder.TileHasVisibleContent(zoneGrid, wallZone, crust, tw, th, 0, 0, 8, 8, null, 0, 0));

            var panels = new List<TerrainCacheBuilder.PanelBox>
            {
                new TerrainCacheBuilder.PanelBox { Zh = "P", En = "P", X0 = 1, Y0 = 10, X1 = 6, Y1 = 15 }
            };
            // Y0=10..Y1=15 maps to image Y [16-15, 16-10] = [1, 6]
            Assert.True(TerrainCacheBuilder.TileHasVisibleContent(zoneGrid, wallZone, crust, tw, th, 0, 0, 8, 8, panels, 0, 0));
        }

        private static void AssertNoOverlap(int mX0, int mY0, int mX1, int mY1, List<(int X0, int Y0, int X1, int Y1)> rects)
        {
            static bool Overlaps((int X0, int Y0, int X1, int Y1) a, (int X0, int Y0, int X1, int Y1) b) =>
                a.X0 < b.X1 && a.X1 > b.X0 && a.Y0 < b.Y1 && a.Y1 > b.Y0;

            var mainBox = (mX0, mY0, mX1, mY1);
            for (int i = 0; i < rects.Count; i++)
            {
                Assert.False(Overlaps(mainBox, rects[i]), $"Panel {i} overlaps main map");
                for (int j = i + 1; j < rects.Count; j++)
                    Assert.False(Overlaps(rects[i], rects[j]), $"Panel {i} overlaps panel {j}");
            }
        }
    }
}
