namespace SilksongCollectibleMap
{
    /// <summary>
    /// Pure visibility rules for the corner minimap (#26):
    /// default-show during gameplay with a minimal explicit blacklist plus native Health/Silk HUD sync,
    /// eliminating flicker during Bind/healing, skills, tools, bench sitting, and future DLC actions.
    /// </summary>
    internal static class MinimapVisibilityRules
    {
        internal static bool ShouldShowMinimap(
            bool hasUiOverlayOpen,
            bool isPausedOrTransitionOrNonGameplay,
            bool isCharacterRestrictedOrCutscene,
            bool isInCinematic,
            bool isVanillaHudVisible)
        {
            return !hasUiOverlayOpen
                && !isPausedOrTransitionOrNonGameplay
                && !isCharacterRestrictedOrCutscene
                && !isInCinematic
                && isVanillaHudVisible;
        }

        internal static bool IsCutsceneOrTransitionOrDead(
            bool isInCutsceneMovement,
            bool transitioning,
            bool dead,
            bool hazardDeath,
            bool hazardRespawning,
            bool isFrostDeath,
            bool isCaptured,
            bool isPaused)
        {
            return isInCutsceneMovement
                || transitioning
                || dead
                || hazardDeath
                || hazardRespawning
                || isFrostDeath
                || isCaptured
                || isPaused;
        }
    }
}
