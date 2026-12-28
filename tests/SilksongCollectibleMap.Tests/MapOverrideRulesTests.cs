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

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, true)]
        [InlineData(true, false, true)]
        [InlineData(true, true, false)]
        public void ResolveEffectiveUseVanillaFullMap_TogglesWithSessionFlip(bool configVal, bool tempFlip, bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ResolveEffectiveUseVanillaFullMap(configVal, tempFlip));
        }

        [Theory]
        [InlineData(false, false, false, false)] // default: Real Terrain
        [InlineData(false, false, true, true)]   // Full Map flipped to Vanilla -> Quick Map follows Vanilla
        [InlineData(true, true, true, false)]    // Both F1 Vanilla, Full Map flipped to Real -> Quick Map follows Real
        [InlineData(true, false, false, true)]   // No Full Map flip -> Quick Map honors its own F1 setting
        [InlineData(true, false, true, true)]    // Full Map flipped to Vanilla -> Quick Map follows Vanilla
        public void ResolveEffectiveUseVanillaQuickMap_FollowsFullMapSessionSwitch(
            bool cfgQuick,
            bool cfgFull,
            bool fullFlip,
            bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.ResolveEffectiveUseVanillaQuickMap(cfgQuick, cfgFull, fullFlip));
        }

        [Theory]
        [InlineData(0.00f, 0.42f, true, 0.0f)]
        [InlineData(0.21f, 0.42f, true, 0.5f)]
        [InlineData(0.42f, 0.42f, true, 1.0f)]
        [InlineData(0.00f, 0.42f, false, 1.0f)]
        [InlineData(0.21f, 0.42f, false, 0.5f)]
        [InlineData(0.42f, 0.42f, false, 0.0f)]
        public void EvaluateCrossFadeAlpha_ProducesSmoothMonotonicCurve(
            float elapsed,
            float duration,
            bool fadingIn,
            float expected)
        {
            float alpha = MapOverrideRules.EvaluateCrossFadeAlpha(elapsed, duration, fadingIn);
            Assert.InRange(alpha, expected - 0.01f, expected + 0.01f);
        }

        [Fact]
        public void EvaluateFadeInAndFadeOutZoomScales_FollowCinematicSilkCurves()
        {
            Assert.InRange(MapOverrideRules.EvaluateFadeInZoomScale(0f), 0.909f, 0.911f);
            Assert.InRange(MapOverrideRules.EvaluateFadeInZoomScale(0.5f), 0.954f, 0.956f);
            Assert.InRange(MapOverrideRules.EvaluateFadeInZoomScale(1f), 0.999f, 1.001f);

            Assert.InRange(MapOverrideRules.EvaluateFadeOutZoomScale(0f), 0.999f, 1.001f);
            Assert.InRange(MapOverrideRules.EvaluateFadeOutZoomScale(0.5f), 0.969f, 0.971f);
            Assert.InRange(MapOverrideRules.EvaluateFadeOutZoomScale(1f), 0.939f, 0.941f);
        }

        [Theory]
        [InlineData(0.80f, 0.00f, -0.80f, 0.00f, true)]   // clean inward pinch
        [InlineData(0.55f, 0.20f, -0.55f, -0.20f, true)]  // boundary horizontal dominance
        [InlineData(0.50f, 0.00f, -0.80f, 0.00f, false)]  // left stick below deadzone
        [InlineData(0.80f, 0.00f, -0.50f, 0.00f, false)]  // right stick below deadzone
        [InlineData(0.70f, 0.70f, -0.70f, 0.00f, false)]  // diagonal left stick fails horizontal dominance
        [InlineData(0.80f, 0.00f, 0.80f, 0.00f, false)]   // same direction (pan right)
        [InlineData(0.00f, 0.00f, 0.00f, 1.00f, false)]   // single right stick up (vanilla fast pan!)
        public void IsDualStickPinch_EnforcesDeadzoneAndHorizontalDominance(
            float lx, float ly, float rx, float ry, bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.IsDualStickPinch(lx, ly, rx, ry));
        }

        [Theory]
        [InlineData(-0.80f, 0.00f, 0.80f, 0.00f, true)]   // clean outward spread
        [InlineData(-0.55f, -0.20f, 0.55f, 0.20f, true)]  // boundary horizontal dominance
        [InlineData(-0.40f, 0.00f, 0.80f, 0.00f, false)]  // left stick below deadzone
        [InlineData(-0.80f, 0.00f, 0.40f, 0.00f, false)]  // right stick below deadzone
        [InlineData(-0.70f, 0.70f, 0.70f, 0.00f, false)]  // diagonal fails dominance
        [InlineData(0.00f, 0.00f, 0.00f, 1.00f, false)]   // single right stick up never triggers
        [InlineData(0.80f, 0.00f, -0.80f, 0.00f, false)]  // inward pinch != outward spread
        public void IsDualStickSpread_EnforcesDeadzoneAndHorizontalDominance(
            float lx, float ly, float rx, float ry, bool expected)
        {
            Assert.Equal(expected, MapOverrideRules.IsDualStickSpread(lx, ly, rx, ry));
        }

        [Fact]
        public void AdvanceDualStickGesture_Requires035sHoldAndReleaseLatch()
        {
            float accum = 0f;
            bool requireRelease = false;

            // Brief 0.20s opposing push -> accumulates without firing
            Assert.False(MapOverrideRules.AdvanceDualStickGesture(gestureActive: true, released: false, dt: 0.20f, ref accum, ref requireRelease));
            Assert.InRange(accum, 0.199f, 0.201f);

            // Releasing one stick resets accumulator
            Assert.False(MapOverrideRules.AdvanceDualStickGesture(gestureActive: false, released: true, dt: 0.02f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);

            // Sustained 0.35s hold -> fires once and latches requireRelease
            Assert.False(MapOverrideRules.AdvanceDualStickGesture(gestureActive: true, released: false, dt: 0.20f, ref accum, ref requireRelease));
            Assert.True(MapOverrideRules.AdvanceDualStickGesture(gestureActive: true, released: false, dt: 0.16f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);
            Assert.True(requireRelease);

            // Holding sticks deflected cannot bounce back
            Assert.False(MapOverrideRules.AdvanceDualStickGesture(gestureActive: true, released: false, dt: 0.60f, ref accum, ref requireRelease));
            Assert.True(requireRelease);

            // Returning at least one stick near center (< 0.25) clears release latch
            Assert.True(MapOverrideRules.IsDualStickReleased(0.10f, -0.80f));
            Assert.False(MapOverrideRules.IsDualStickReleased(0.60f, -0.60f));
            Assert.False(MapOverrideRules.AdvanceDualStickGesture(gestureActive: false, released: true, dt: 0.02f, ref accum, ref requireRelease));
            Assert.False(requireRelease);
        }

        [Fact]
        public void AdvanceZoomOutHoldOverscroll_RequiresSustainedHoldAtMinZoomAndReleaseLatch()
        {
            float accum = 0f;
            bool requireRelease = false;

            // Above minimum zoom -> never accumulates
            Assert.False(MapOverrideRules.AdvanceZoomOutHoldOverscroll(0.25f, holdingZoomOut: true, dt: 0.30f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);

            // At minimum zoom -> brief push (< 0.52s) accumulates without switching so full-world overview stays steady
            Assert.False(MapOverrideRules.AdvanceZoomOutHoldOverscroll(MapOverrideRules.MinRealMapZoom, holdingZoomOut: true, dt: 0.30f, ref accum, ref requireRelease));
            Assert.InRange(accum, 0.299f, 0.301f);

            // Releasing early resets accumulator cleanly
            Assert.False(MapOverrideRules.AdvanceZoomOutHoldOverscroll(MapOverrideRules.MinRealMapZoom, holdingZoomOut: false, dt: 0.02f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);

            // Sustained hold reaches 0.52s threshold -> triggers once and engages release latch
            Assert.False(MapOverrideRules.AdvanceZoomOutHoldOverscroll(MapOverrideRules.MinRealMapZoom, holdingZoomOut: true, dt: 0.30f, ref accum, ref requireRelease));
            Assert.True(MapOverrideRules.AdvanceZoomOutHoldOverscroll(MapOverrideRules.MinRealMapZoom, holdingZoomOut: true, dt: 0.23f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);
            Assert.True(requireRelease);

            // Continuing to hold without releasing cannot re-trigger
            Assert.False(MapOverrideRules.AdvanceZoomOutHoldOverscroll(MapOverrideRules.MinRealMapZoom, holdingZoomOut: true, dt: 0.80f, ref accum, ref requireRelease));
            Assert.True(requireRelease);

            // Releasing clears latch so next sustained hold works again
            Assert.False(MapOverrideRules.AdvanceZoomOutHoldOverscroll(MapOverrideRules.MinRealMapZoom, holdingZoomOut: false, dt: 0.02f, ref accum, ref requireRelease));
            Assert.False(requireRelease);
        }

        [Fact]
        public void AdvanceZoomInHoldOverscroll_RequiresSustainedHoldAndReleaseLatch()
        {
            float accum = 0f;
            bool requireRelease = false;

            // Brief nudge (< 0.48s) does not abruptly bounce back to Real Terrain
            Assert.False(MapOverrideRules.AdvanceZoomInHoldOverscroll(holdingZoomIn: true, dt: 0.25f, ref accum, ref requireRelease));
            Assert.InRange(accum, 0.249f, 0.251f);

            // Releasing early clears accumulator
            Assert.False(MapOverrideRules.AdvanceZoomInHoldOverscroll(holdingZoomIn: false, dt: 0.02f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);

            // Sustained hold reaches 0.48s threshold -> triggers once and latches release
            Assert.False(MapOverrideRules.AdvanceZoomInHoldOverscroll(holdingZoomIn: true, dt: 0.25f, ref accum, ref requireRelease));
            Assert.True(MapOverrideRules.AdvanceZoomInHoldOverscroll(holdingZoomIn: true, dt: 0.24f, ref accum, ref requireRelease));
            Assert.Equal(0f, accum);
            Assert.True(requireRelease);

            // Still held -> blocked by release latch
            Assert.False(MapOverrideRules.AdvanceZoomInHoldOverscroll(holdingZoomIn: true, dt: 0.80f, ref accum, ref requireRelease));
            Assert.True(requireRelease);

            // Release disarms latch
            Assert.False(MapOverrideRules.AdvanceZoomInHoldOverscroll(holdingZoomIn: false, dt: 0.02f, ref accum, ref requireRelease));
            Assert.False(requireRelease);
        }

        [Fact]
        public void RegisterZoomOutWheelOverscroll_RequiresFourNotchesWithinWindowAtMinZoom()
        {
            int ticks = 0;
            float lastTime = -10f;

            // Above minimum zoom -> ignored and reset
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(0.30f, 1.0f, ref ticks, ref lastTime));
            Assert.Equal(0, ticks);

            // First 3 notches at minimum zoom -> accumulate without firing
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 1.0f, ref ticks, ref lastTime));
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 1.2f, ref ticks, ref lastTime));
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 1.4f, ref ticks, ref lastTime));
            Assert.Equal(3, ticks);

            // Next notch outside 1.20s window -> resets chain to 1 instead of firing
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 3.0f, ref ticks, ref lastTime));
            Assert.Equal(1, ticks);

            // 3 more notches inside 1.20s window -> 4th notch fires and resets counter
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 3.2f, ref ticks, ref lastTime));
            Assert.False(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 3.4f, ref ticks, ref lastTime));
            Assert.True(MapOverrideRules.RegisterZoomOutWheelOverscroll(MapOverrideRules.MinRealMapZoom, 3.6f, ref ticks, ref lastTime));
            Assert.Equal(0, ticks);
        }

        [Fact]
        public void RegisterZoomInWheelOverscroll_RequiresThreeNotchesWithinWindow()
        {
            int ticks = 0;
            float lastTime = -10f;

            // 1st & 2nd notches arm without firing
            Assert.False(MapOverrideRules.RegisterZoomInWheelOverscroll(1.0f, ref ticks, ref lastTime));
            Assert.False(MapOverrideRules.RegisterZoomInWheelOverscroll(1.2f, ref ticks, ref lastTime));
            Assert.Equal(2, ticks);

            // Timeout resets chain to 1
            Assert.False(MapOverrideRules.RegisterZoomInWheelOverscroll(2.8f, ref ticks, ref lastTime));
            Assert.Equal(1, ticks);

            // 2nd & 3rd notches within 1.20s window -> fires on 3rd notch and resets
            Assert.False(MapOverrideRules.RegisterZoomInWheelOverscroll(3.0f, ref ticks, ref lastTime));
            Assert.True(MapOverrideRules.RegisterZoomInWheelOverscroll(3.2f, ref ticks, ref lastTime));
            Assert.Equal(0, ticks);
        }
    }
}
