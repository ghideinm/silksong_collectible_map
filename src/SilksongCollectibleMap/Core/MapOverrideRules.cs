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
