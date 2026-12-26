namespace SilksongCollectibleMap
{
    internal static class MinimapVisibilityRules
    {
        internal const float DefaultRelinquishHideDebounceSeconds = 0.20f;

        internal static bool ShouldAllowMinimapWhenControlRelinquished(
            bool sittingAtBench,
            bool isCutsceneOrTransitionOrDead,
            bool isActiveMovementAbility)
        {
            if (isCutsceneOrTransitionOrDead)
                return false;
            return sittingAtBench || isActiveMovementAbility;
        }

        internal static bool ShouldHideMinimapWithDebounce(
            bool shouldAllowImmediately,
            bool isCutsceneOrTransitionOrDead,
            float relinquishedElapsedSeconds,
            float debounceSeconds = DefaultRelinquishHideDebounceSeconds)
        {
            if (isCutsceneOrTransitionOrDead)
                return true;
            if (shouldAllowImmediately)
                return false;
            return relinquishedElapsedSeconds >= debounceSeconds;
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
            bool isInCancelableFsmMove,
            bool wallClinging = false,
            bool wallSliding = false,
            bool wallJumping = false,
            bool wallScrambling = false,
            bool mantling = false,
            bool mantleRecovery = false,
            bool floating = false,
            bool umbrellaFloating = false,
            bool superDashOnWall = false,
            bool whipLashing = false,
            bool isUsingSilkSkill = false)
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
                || isInCancelableFsmMove
                || wallClinging
                || wallSliding
                || wallJumping
                || wallScrambling
                || mantling
                || mantleRecovery
                || floating
                || umbrellaFloating
                || superDashOnWall
                || whipLashing
                || isUsingSilkSkill;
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
