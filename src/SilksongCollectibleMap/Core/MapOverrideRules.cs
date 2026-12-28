using System;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Pure decision rules for the two independent vanilla map switches:
    /// <c>UseVanillaFullMap</c> and <c>UseVanillaQuickMap</c>.
    /// </summary>
    internal static class MapOverrideRules
    {
        private static readonly char[] LineSeparators = { '\r', '\n' };

        internal const float FullLayerCrossFadeDuration = 0.42f;
        internal const float MinRealMapZoom = 0.16f;
        internal const float MaxRealMapZoom = 8.0f;
        internal const float ZoomOutOverscrollHoldSeconds = 0.52f;
        internal const int ZoomOutOverscrollWheelTicks = 4;
        internal const float ZoomInOverscrollHoldSeconds = 0.48f;
        internal const int ZoomInOverscrollWheelTicks = 3;
        internal const float OverscrollWheelWindowSeconds = 1.20f;
        internal const float LayerSwitchCooldownSeconds = 0.50f;
        internal const float DualStickSwitchHoldSeconds = 0.35f;
        internal const float DualStickHorizontalDeadzone = 0.55f;
        internal const float DualStickOpposingSuppressDeadzone = 0.45f;
        internal const float DualStickReleaseThreshold = 0.25f;
        internal const float DualStickHorizontalDominance = 1.15f;

        /// <summary>
        /// Resolves whether the Quick Map should display vanilla Quick Map.
        /// Quick Map has no separate temporary gesture: when the player switches Full Map's layer
        /// in-session (<paramref name="fullMapTempFlipVanilla"/>), Quick Map follows Full Map's active mode;
        /// otherwise it honors its own F1 <c>UseVanillaQuickMap</c> setting (#18).
        /// </summary>
        public static bool ResolveEffectiveUseVanillaQuickMap(
            bool configUseVanillaQuickMap,
            bool configUseVanillaFullMap,
            bool fullMapTempFlipVanilla) =>
            fullMapTempFlipVanilla ? !configUseVanillaFullMap : configUseVanillaQuickMap;

        /// <summary>
        /// Resolves whether the current Full Map view should display vanilla hand-drawn map,
        /// honoring both the permanent F1 switch and the session layer toggle (#18).
        /// </summary>
        public static bool ResolveEffectiveUseVanillaFullMap(bool configUseVanillaFullMap, bool fullMapTempFlipVanilla) =>
            fullMapTempFlipVanilla ? !configUseVanillaFullMap : configUseVanillaFullMap;

        /// <summary>
        /// Advances continuous zoom-out overscroll damping at minimum Real-Terrain zoom (e.g. Right Stick Down / '-' key).
        /// Returns <c>true</c> once the player keeps pushing zoom-out past <see cref="MinRealMapZoom"/>
        /// for <see cref="ZoomOutOverscrollHoldSeconds"/>, and latches <paramref name="requireRelease"/> so
        /// holding the stick after switching cannot immediately bounce (#18).
        /// </summary>
        public static bool AdvanceZoomOutHoldOverscroll(
            float currentZoom,
            bool holdingZoomOut,
            float dt,
            ref float holdAccumSeconds,
            ref bool requireRelease,
            float thresholdSeconds = ZoomOutOverscrollHoldSeconds)
        {
            if (!holdingZoomOut)
            {
                requireRelease = false;
                holdAccumSeconds = 0f;
                return false;
            }

            if (requireRelease || currentZoom > MinRealMapZoom + 0.002f)
            {
                holdAccumSeconds = 0f;
                return false;
            }

            if (dt > 0f)
                holdAccumSeconds += dt;

            if (holdAccumSeconds >= thresholdSeconds)
            {
                holdAccumSeconds = 0f;
                requireRelease = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Advances continuous zoom-in hold threshold while viewing the Vanilla Hand-Drawn Full Map
        /// (Right Stick Up / '+' key). Requires sustained intent for <see cref="ZoomInOverscrollHoldSeconds"/>
        /// and latches <paramref name="requireRelease"/> to prevent accidental bounce (#18).
        /// </summary>
        public static bool AdvanceZoomInHoldOverscroll(
            bool holdingZoomIn,
            float dt,
            ref float holdAccumSeconds,
            ref bool requireRelease,
            float thresholdSeconds = ZoomInOverscrollHoldSeconds)
        {
            if (!holdingZoomIn)
            {
                requireRelease = false;
                holdAccumSeconds = 0f;
                return false;
            }

            if (requireRelease)
            {
                holdAccumSeconds = 0f;
                return false;
            }

            if (dt > 0f)
                holdAccumSeconds += dt;

            if (holdAccumSeconds >= thresholdSeconds)
            {
                holdAccumSeconds = 0f;
                requireRelease = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Tracks discrete mouse-wheel zoom-out overscroll ticks while already at <see cref="MinRealMapZoom"/>.
        /// Returns <c>true</c> after <see cref="ZoomOutOverscrollWheelTicks"/> notches within
        /// <see cref="OverscrollWheelWindowSeconds"/>, triggering cross-fade into Vanilla Hand-Drawn Map (#18).
        /// </summary>
        public static bool RegisterZoomOutWheelOverscroll(
            float currentZoom,
            float now,
            ref int tickCount,
            ref float lastTickTime,
            int requiredTicks = ZoomOutOverscrollWheelTicks,
            float windowSeconds = OverscrollWheelWindowSeconds)
        {
            if (currentZoom > MinRealMapZoom + 0.002f)
            {
                tickCount = 0;
                return false;
            }

            return RegisterWheelOverscrollTick(now, ref tickCount, ref lastTickTime, requiredTicks, windowSeconds);
        }

        /// <summary>
        /// Tracks discrete mouse-wheel zoom-in ticks while viewing the Vanilla Hand-Drawn Full Map.
        /// Returns <c>true</c> after <see cref="ZoomInOverscrollWheelTicks"/> notches within
        /// <see cref="OverscrollWheelWindowSeconds"/>, triggering cross-fade back into Real Terrain (#18).
        /// </summary>
        public static bool RegisterZoomInWheelOverscroll(
            float now,
            ref int tickCount,
            ref float lastTickTime,
            int requiredTicks = ZoomInOverscrollWheelTicks,
            float windowSeconds = OverscrollWheelWindowSeconds) =>
            RegisterWheelOverscrollTick(now, ref tickCount, ref lastTickTime, requiredTicks, windowSeconds);

        private static bool RegisterWheelOverscrollTick(
            float now,
            ref int tickCount,
            ref float lastTickTime,
            int requiredTicks,
            float windowSeconds)
        {
            bool inWindow = tickCount > 0 && (now - lastTickTime) >= 0f && (now - lastTickTime) <= windowSeconds;
            tickCount = inWindow ? tickCount + 1 : 1;
            lastTickTime = now;

            if (tickCount >= requiredTicks)
            {
                tickCount = 0;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Returns <c>true</c> when both analog sticks are pushed horizontally inward (Left Stick right + Right Stick left)
        /// beyond deadzone and with clear horizontal dominance, requesting Real Terrain -&gt; Vanilla Hand-Drawn Map (#27).
        /// </summary>
        public static bool IsDualStickPinch(float lx, float ly, float rx, float ry) =>
            lx >= DualStickHorizontalDeadzone
            && rx <= -DualStickHorizontalDeadzone
            && Math.Abs(lx) > Math.Abs(ly) * DualStickHorizontalDominance
            && Math.Abs(rx) > Math.Abs(ry) * DualStickHorizontalDominance;

        /// <summary>
        /// Returns <c>true</c> when both analog sticks are pulled horizontally outward (Left Stick left + Right Stick right)
        /// beyond deadzone and with clear horizontal dominance, requesting Vanilla Hand-Drawn Map -&gt; Real Terrain (#27).
        /// </summary>
        public static bool IsDualStickSpread(float lx, float ly, float rx, float ry) =>
            lx <= -DualStickHorizontalDeadzone
            && rx >= DualStickHorizontalDeadzone
            && Math.Abs(lx) > Math.Abs(ly) * DualStickHorizontalDominance
            && Math.Abs(rx) > Math.Abs(ry) * DualStickHorizontalDominance;

        /// <summary>
        /// Early opposing-horizontal intent detector used while in Real Terrain to suppress pan/zoom jitter
        /// during a controller pinch gesture (#27).
        /// </summary>
        public static bool IsDualStickPinchIntent(float lx, float rx) =>
            lx >= DualStickOpposingSuppressDeadzone && rx <= -DualStickOpposingSuppressDeadzone;

        /// <summary>
        /// Returns <c>true</c> once at least one analog stick has returned near neutral horizontal center,
        /// clearing the dual-stick release latch (#27).
        /// </summary>
        public static bool IsDualStickReleased(float lx, float rx) =>
            Math.Abs(lx) < DualStickReleaseThreshold || Math.Abs(rx) < DualStickReleaseThreshold;

        /// <summary>
        /// Advances the sustained dual-stick pinch/spread hold timer and latches <paramref name="requireRelease"/>
        /// upon triggering so keeping the sticks deflected cannot bounce back after switching layers (#27).
        /// </summary>
        public static bool AdvanceDualStickGesture(
            bool gestureActive,
            bool released,
            float dt,
            ref float holdAccumSeconds,
            ref bool requireRelease,
            float thresholdSeconds = DualStickSwitchHoldSeconds)
        {
            if (released)
                requireRelease = false;

            if (!gestureActive || requireRelease)
            {
                holdAccumSeconds = 0f;
                return false;
            }

            if (dt > 0f)
                holdAccumSeconds += dt;

            if (holdAccumSeconds >= thresholdSeconds)
            {
                holdAccumSeconds = 0f;
                requireRelease = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// SmoothStep easing curve for bidirectional Real Terrain &lt;-&gt; Vanilla Hand-Drawn Full Map cross-fade (#18/#25).
        /// </summary>
        public static float EvaluateCrossFadeAlpha(float elapsedSeconds, float durationSeconds, bool fadingIn)
        {
            if (durationSeconds <= 0.0001f)
                return fadingIn ? 1f : 0f;
            float t = elapsedSeconds / durationSeconds;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            float eased = t * t * (3f - 2f * t);
            return fadingIn ? eased : (1f - eased);
        }

        /// <summary>
        /// Subtle cinematic zoom-in multiplier (<c>0.91 -&gt; 1.00</c>) layered onto Vanilla -&gt; Real Terrain fade-in (#25).
        /// </summary>
        public static float EvaluateFadeInZoomScale(float easedProgress01)
        {
            float t = easedProgress01 < 0f ? 0f : (easedProgress01 > 1f ? 1f : easedProgress01);
            return 0.91f + 0.09f * t;
        }

        /// <summary>
        /// Subtle cinematic zoom-out multiplier (<c>1.00 -&gt; 0.94</c>) layered onto Real Terrain -&gt; Vanilla fade-out (#25).
        /// </summary>
        public static float EvaluateFadeOutZoomScale(float easedProgress01)
        {
            float t = easedProgress01 < 0f ? 0f : (easedProgress01 > 1f ? 1f : easedProgress01);
            return 1.00f - 0.06f * t;
        }

        public static bool ShouldShowFullRealMap(
            bool fullMapOpen,
            bool isVanillaZoomedIn,
            bool useVanillaFullMap,
            bool assetsLoaded) =>
            fullMapOpen && isVanillaZoomedIn && !useVanillaFullMap && assetsLoaded;

        public static bool ShouldFadeOutFullRealMap(
            bool fullMapOpen,
            bool isVanillaZoomedIn,
            bool useVanillaFullMap,
            bool assetsLoaded,
            float now,
            float fadeEndTime) =>
            fullMapOpen && !isVanillaZoomedIn && !useVanillaFullMap && assetsLoaded && now < fadeEndTime;

        public static bool ShouldShowQuickRealMap(
            bool quickMapOpen,
            bool fullMapOpen,
            bool useVanillaQuickMap,
            bool assetsLoaded) =>
            quickMapOpen && !fullMapOpen && !useVanillaQuickMap && assetsLoaded;

        public static bool ShouldInterceptFullMapLifecycle(bool useVanillaFullMap, bool assetsLoaded) =>
            !useVanillaFullMap && assetsLoaded;

        public static bool ShouldInterceptQuickMapLifecycle(bool useVanillaQuickMap, bool assetsLoaded) =>
            !useVanillaQuickMap && assetsLoaded;

        /// <summary>
        /// Decides whether opening or zooming into the Full Map should recenter on Hornet.
        /// Crossing between the main map and any detached island/sub-area (or between two different islands)
        /// always recenters even when <c>RememberMapCamera</c> is enabled.
        /// </summary>
        public static bool ShouldCenterCameraOnMapOpen(
            bool rememberMapCamera,
            bool hasSavedCamera,
            bool isOnIslandMap,
            string currentCameraContextKey,
            string savedCameraContextKey)
        {
            if (!rememberMapCamera || !hasSavedCamera)
                return true;

            if (!string.IsNullOrEmpty(currentCameraContextKey)
                && !string.Equals(currentCameraContextKey, savedCameraContextKey, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (isOnIslandMap && string.IsNullOrEmpty(savedCameraContextKey))
                return true;

            return false;
        }

        /// <summary>
        /// Returns <c>true</c> iff a legacy config file explicitly sets <c>ReplaceQuickMap = false</c>
        /// and does not already declare <c>UseVanillaQuickMap</c>.
        /// </summary>
        public static bool ShouldMigrateLegacyReplaceQuickMapFalse(string cfgContent)
        {
            if (string.IsNullOrEmpty(cfgContent))
                return false;

            bool hasNewKey = false;
            bool legacyFalse = false;
            string[] lines = cfgContent.Split(LineSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed[0] == '#' || trimmed[0] == ';' || trimmed[0] == '[')
                    continue;

                int eq = trimmed.IndexOf('=');
                if (eq <= 0)
                    continue;

                string key = trimmed.Substring(0, eq).Trim();
                string val = trimmed.Substring(eq + 1).Trim();

                if (string.Equals(key, "UseVanillaQuickMap", StringComparison.OrdinalIgnoreCase))
                {
                    hasNewKey = true;
                }
                else if (string.Equals(key, "ReplaceQuickMap", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(val, "false", StringComparison.OrdinalIgnoreCase))
                {
                    legacyFalse = true;
                }
            }

            return !hasNewKey && legacyFalse;
        }
    }
}
