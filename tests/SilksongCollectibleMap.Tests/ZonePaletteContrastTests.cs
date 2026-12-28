using System;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class ZonePaletteContrastTests
    {
        private static double RgbDistance(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
        {
            double dr = r1 - r2;
            double dg = g1 - g2;
            double db = b1 - b2;
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        [Theory]
        [InlineData("tut_01", "aspid_01", 26.0, 70.0)]       // Moss Grotto vs Wormways
        [InlineData("bonetown", "bone_01", 20.0, 50.0)]      // Bone Bottom vs The Marrow
        [InlineData("bone_01", "ant_01", 22.0, 60.0)]        // The Marrow vs Hunter's March
        [InlineData("bone_01", "bone_east_01", 15.0, 35.0)]  // The Marrow vs Far Fields
        [InlineData("ant_01", "dock_01", 16.0, 45.0)]        // Hunter's March vs Deep Docks
        [InlineData("bone_east_01", "greymoor_01", 55.0, 140.0)] // Far Fields vs Greymoor
        [InlineData("greymoor_01", "shellwood_01", 20.0, 60.0)]  // Greymoor vs Shellwood
        [InlineData("shellwood_01", "belltown", 55.0, 150.0)]    // Shellwood vs Bellhart
        [InlineData("greymoor_01", "dust_01", 45.0, 120.0)]      // Greymoor vs Sinner's Road
        [InlineData("dust_01", "swamp_01", 24.0, 65.0)]          // Sinner's Road vs Bilewater
        [InlineData("swamp_01", "aqueduct_01", 32.0, 95.0)]      // Bilewater vs Putrified Ducts
        [InlineData("slab_01", "peak_01", 24.0, 65.0)]           // The Slab vs Mount Fay
        [InlineData("song_01", "ward_01", 45.0, 115.0)]          // Choral Chambers vs Whiteward
        [InlineData("song_01", "under_01", 28.0, 80.0)]          // Choral Chambers vs Underworks
        [InlineData("song_01", "library_01", 55.0, 145.0)]       // Choral Chambers vs Whispering Vaults
        [InlineData("song_01", "arborium_01", 45.0, 130.0)]      // Choral Chambers vs Memorium
        [InlineData("song_01", "hang_01", 24.0, 65.0)]           // Choral Chambers vs High Halls
        [InlineData("song_01", "cog_01", 12.0, 38.0)]            // Choral Chambers vs Cogwork Core
        public void AdjacentZones_MaintainClearFillAndEdgeSeparation(
            string sceneA,
            string sceneB,
            double minFillDistance,
            double minEdgeDistance)
        {
            Assert.True(TerrainCacheBuilder.TryGetZonePalette(sceneA, out byte fr1, out byte fg1, out byte fb1, out byte er1, out byte eg1, out byte eb1));
            Assert.True(TerrainCacheBuilder.TryGetZonePalette(sceneB, out byte fr2, out byte fg2, out byte fb2, out byte er2, out byte eg2, out byte eb2));

            double fillDist = RgbDistance(fr1, fg1, fb1, fr2, fg2, fb2);
            double edgeDist = RgbDistance(er1, eg1, eb1, er2, eg2, eb2);

            Assert.True(fillDist >= minFillDistance, $"{sceneA} vs {sceneB} fill distance {fillDist:F1} < {minFillDistance:F1}");
            Assert.True(edgeDist >= minEdgeDistance, $"{sceneA} vs {sceneB} edge distance {edgeDist:F1} < {minEdgeDistance:F1}");
        }

        [Theory]
        [InlineData("bay_01")]
        [InlineData("tut_01")]
        [InlineData("bonetown")]
        [InlineData("bone_01")]
        [InlineData("bone_east_01")]
        [InlineData("ant_01")]
        [InlineData("dock_01")]
        [InlineData("greymoor_01")]
        [InlineData("shellwood_01")]
        [InlineData("belltown")]
        [InlineData("coral_01")]
        [InlineData("dust_01")]
        [InlineData("swamp_01")]
        [InlineData("aqueduct_01")]
        [InlineData("slab_01")]
        [InlineData("peak_01")]
        [InlineData("under_01")]
        [InlineData("cog_01")]
        [InlineData("library_01")]
        [InlineData("arborium_01")]
        [InlineData("hang_01")]
        [InlineData("ward_01")]
        [InlineData("song_01")]
        [InlineData("wisp_01")]
        [InlineData("cradle_01")]
        [InlineData("abyss_01")]
        public void AllZoneFills_StayWithinDarkThemeReadabilityBudget(string sampleScene)
        {
            Assert.True(TerrainCacheBuilder.TryGetZonePalette(sampleScene, out byte fr, out byte fg, out byte fb, out byte er, out byte eg, out byte eb));
            double avgFill = (fr + fg + fb) / 3.0;
            double avgEdge = (er + eg + eb) / 3.0;

            Assert.InRange(avgFill, 20.0, 68.0);
            Assert.True(avgEdge - avgFill >= 85.0, $"{sampleScene} edge-to-fill contrast too low ({avgEdge:F1} vs {avgFill:F1})");
        }

        [Theory]
        [InlineData("Blasted_Steps", "blasted_steps", "蚀阶", "Blasted Steps")]
        [InlineData("Coral_Caves", "coral_caves", "卡拉克沙", "Sands of Karak")]
        [InlineData("Song_Gate", "song_gate", "圣堡大门", "Grand Gate")]
        [InlineData("Surface", "surface", "地表", "The Surface")]
        [InlineData("Kelp_Forest", "kelp_forest", "海藻林 (DLC)", "Kelp Forest")]
        [InlineData("Dock", "dock", "深坞", "Deep Docks")]
        [InlineData("Wilds", "farfields", "远野", "Far Fields")]
        [InlineData("Under", "under", "圣堡工厂", "Underworks")]
        public void VanillaZoneRules_ResolveAuthoritativeContainersAndStayWithinReadabilityBudget(
            string vanillaContainer,
            string expectedZid,
            string expectedZh,
            string expectedEn)
        {
            Assert.True(TerrainCacheBuilder.TryResolveVanillaZoneRule(vanillaContainer, out string zid, out string zh, out string en));
            Assert.Equal(expectedZid, zid);
            Assert.Equal(expectedZh, zh);
            Assert.Equal(expectedEn, en);

            Assert.True(TerrainCacheBuilder.TryGetZonePalette("bellway_02", vanillaContainer, out byte fr, out byte fg, out byte fb, out byte er, out byte eg, out byte eb));
            double avgFill = (fr + fg + fb) / 3.0;
            double avgEdge = (er + eg + eb) / 3.0;
            Assert.InRange(avgFill, 20.0, 68.0);
            Assert.True(avgEdge - avgFill >= 85.0, $"{vanillaContainer} edge-to-fill contrast too low ({avgEdge:F1} vs {avgFill:F1})");
        }

        [Fact]
        public void VanillaZoneOverride_FixesCrossPrefixMiscoloringAndSeparatesCoralCavesFromBlastedSteps()
        {
            // Bellway_02 under Dock must use Dock's palette instead of Bellhart's prefix palette
            Assert.True(TerrainCacheBuilder.TryGetZonePalette("bellway_02", "Dock", out byte dfr, out byte dfg, out byte dfb, out _, out _, out _));
            Assert.True(TerrainCacheBuilder.TryGetZonePalette("dock_01", out byte refR, out byte refG, out byte refB, out _, out _, out _));
            Assert.Equal((refR, refG, refB), (dfr, dfg, dfb));

            // Blasted_Steps and Coral_Caves must have distinct fill and edge separation
            Assert.True(TerrainCacheBuilder.TryGetZonePalette("coral_01", "Blasted_Steps", out byte bfr, out byte bfg, out byte bfb, out byte ber, out byte beg, out byte beb));
            Assert.True(TerrainCacheBuilder.TryGetZonePalette("coral_20", "Coral_Caves", out byte cfr, out byte cfg, out byte cfb, out byte cer, out byte ceg, out byte ceb));
            Assert.True(RgbDistance(bfr, bfg, bfb, cfr, cfg, cfb) >= 20.0);
            Assert.True(RgbDistance(ber, beg, beb, cer, ceg, ceb) >= 60.0);
        }
    }
}
