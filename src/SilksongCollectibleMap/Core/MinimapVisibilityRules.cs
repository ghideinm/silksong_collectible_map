namespace SilksongCollectibleMap
{
    internal static class MinimapVisibilityRules
    {
        internal static bool ShouldAllowMinimapWhenControlRelinquished(
            bool sittingAtBench,
            bool isCutsceneOrTransitionOrDead,
            bool isActiveMovementAbility)
        {
            if (isCutsceneOrTransitionOrDead)
                return false;
            return sittingAtBench || isActiveMovementAbility;
        }

        internal static bool IsActiveMovementAbility(
            bool dashing,
            bool backDashing,
            bool airDashing,
            bool superDashing,
            bool shadowDashing,
            bool isSprinting,
            bool isBackSprinting,
            bool isBackScuttling,
            bool isHarpoonDashing,
            bool isInCancelableFsmMove)
        {
            return dashing
                || backDashing
                || airDashing
                || superDashing
                || shadowDashing
                || isSprinting
                || isBackSprinting
                || isBackScuttling
                || isHarpoonDashing
                || isInCancelableFsmMove;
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
