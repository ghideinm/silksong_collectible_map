using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class MapOverrideRulesTests
    {
        [Theory]
        [InlineData(true, true, false, true, true)]
        [InlineData(true, true, true, true, false)]
        [InlineData(true, false, false, true, false)]
        [InlineData(false, true, false, true, false)]
        [InlineData(true, true, false, false, false)]
        public void ShouldShowFullRealMap_RespectsAllFlags(
            bool fullMapOpen,
            bool zoomedIn,
            bool useVanillaFullMap,
            bool assetsLoaded,
            bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ShouldShowFullRealMap(fullMapOpen, zoomedIn, useVanillaFullMap, assetsLoaded));
        }

        [Theory]
        [InlineData(true, false, false, true, 1.0f, 1.2f, true)]
        [InlineData(true, false, true, true, 1.0f, 1.2f, false)]
        [InlineData(true, true, false, true, 1.0f, 1.2f, false)]
        [InlineData(true, false, false, true, 1.2f, 1.2f, false)]
        [InlineData(true, false, false, false, 1.0f, 1.2f, false)]
        [InlineData(false, false, false, true, 1.0f, 1.2f, false)]
        public void ShouldFadeOutFullRealMap_RespectsVanillaSwitchAndTimer(
            bool fullMapOpen,
            bool zoomedIn,
            bool useVanillaFullMap,
            bool assetsLoaded,
            float now,
            float fadeEndTime,
            bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ShouldFadeOutFullRealMap(fullMapOpen, zoomedIn, useVanillaFullMap, assetsLoaded, now, fadeEndTime));
        }

        [Theory]
        [InlineData(true, false, false, true, true)]
        [InlineData(true, false, true, true, false)]
        [InlineData(true, true, false, true, false)]
        [InlineData(false, false, false, true, false)]
        [InlineData(true, false, false, false, false)]
        public void ShouldShowQuickRealMap_RespectsAllFlags(
            bool quickMapOpen,
            bool fullMapOpen,
            bool useVanillaQuickMap,
            bool assetsLoaded,
            bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ShouldShowQuickRealMap(quickMapOpen, fullMapOpen, useVanillaQuickMap, assetsLoaded));
        }

        [Fact]
        public void FullAndQuickSwitches_AreCompletelyIndependent()
        {
            // Only Full Map reverted to vanilla -> Quick Map stays mod-rendered.
            Assert.False(MapOverrideRules.ShouldShowFullRealMap(fullMapOpen: true, isVanillaZoomedIn: true, useVanillaFullMap: true, assetsLoaded: true));
            Assert.False(MapOverrideRules.ShouldInterceptFullMapLifecycle(useVanillaFullMap: true, assetsLoaded: true));
            Assert.True(MapOverrideRules.ShouldShowQuickRealMap(quickMapOpen: true, fullMapOpen: false, useVanillaQuickMap: false, assetsLoaded: true));
            Assert.True(MapOverrideRules.ShouldInterceptQuickMapLifecycle(useVanillaQuickMap: false, assetsLoaded: true));

            // Only Quick Map reverted to vanilla -> Full Map stays mod-rendered.
            Assert.True(MapOverrideRules.ShouldShowFullRealMap(fullMapOpen: true, isVanillaZoomedIn: true, useVanillaFullMap: false, assetsLoaded: true));
            Assert.True(MapOverrideRules.ShouldInterceptFullMapLifecycle(useVanillaFullMap: false, assetsLoaded: true));
            Assert.False(MapOverrideRules.ShouldShowQuickRealMap(quickMapOpen: true, fullMapOpen: false, useVanillaQuickMap: true, assetsLoaded: true));
            Assert.False(MapOverrideRules.ShouldInterceptQuickMapLifecycle(useVanillaQuickMap: true, assetsLoaded: true));
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("[01. General & Language]\nReplaceQuickMap = true\n", false)]
        [InlineData("[01. General & Language]\nReplaceQuickMap = false\n", true)]
        [InlineData("[01. General & Language]\r\nReplaceQuickMap = false\r\n", true)]
        [InlineData("[01. General & Language]\n  replacequickmap   =   FALSE  \n", true)]
        [InlineData("# ReplaceQuickMap = false\n; ReplaceQuickMap = false\n", false)]
        [InlineData("ReplaceQuickMap = false\nUseVanillaQuickMap = false\n", false)]
        [InlineData("UseVanillaQuickMap = false\r\nReplaceQuickMap = false\r\n", false)]
        [InlineData("ReplaceQuickMap = false\nUseVanillaQuickMap = true\n", false)]
        public void ShouldMigrateLegacyReplaceQuickMapFalse_ParsesLegacyConfigsCorrectly(string? cfg, bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ShouldMigrateLegacyReplaceQuickMapFalse(cfg));
        }

        [Theory]
        [InlineData(false, true, true)]
        [InlineData(true, true, false)]
        [InlineData(false, false, false)]
        [InlineData(true, false, false)]
        public void ShouldInterceptLifecycles_RespectVanillaSwitchAndAssetsLoaded(
            bool useVanilla,
            bool assetsLoaded,
            bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ShouldInterceptFullMapLifecycle(useVanilla, assetsLoaded));
            Assert.Equal(expected, MapOverrideRules.ShouldInterceptQuickMapLifecycle(useVanilla, assetsLoaded));
        }

        [Theory]
        [InlineData(false, true, false, "main", "main", true)]
        [InlineData(true, false, false, "main", "main", true)]
        [InlineData(true, true, false, "main", "main", false)]
        [InlineData(true, true, true, "island:Bay_Island_Test", "main", true)]
        [InlineData(true, true, true, "island:Bay_Island_Test", "island:Bay_Island_Clam", true)]
        [InlineData(true, true, true, "island:Bay_Island_Test", "island:Bay_Island_Test", false)]
        [InlineData(true, true, false, "main", "island:Bay_Island_Test", true)]
        [InlineData(true, true, true, "island:Bay_Island_Test", null, true)]
        [InlineData(true, true, true, "sub:bay_island_test", "main", true)]
        [InlineData(true, true, true, "sub:bay_island_test", "sub:bay_island_test", false)]
        public void ShouldCenterCameraOnMapOpen_RecentersWhenCrossingIslandBoundary(
            bool rememberCamera,
            bool hasSavedCamera,
            bool isOnIslandMap,
            string? currentCtx,
            string? savedCtx,
            bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ShouldCenterCameraOnMapOpen(rememberCamera, hasSavedCamera, isOnIslandMap, currentCtx, savedCtx));
        }
    }
}
