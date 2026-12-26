using System;

namespace SilksongCollectibleMap
{
    internal enum TeleportUnlockTier
    {
        None = 0,
        Bench = 1,
        Icon = 2,
        FreeDrop = 3,
    }

    internal enum MultiTapUnlockOutcome
    {
        None = 0,
        Hint = 1,
        Unlocked = 2,
    }

    internal struct MultiTapUnlockState
    {
        public TeleportUnlockTier Tier;
        public int TapCount;
        public float LastTapTime;
    }

    internal struct MultiTapUnlockResult
    {
        public MultiTapUnlockOutcome Outcome;
        public TeleportUnlockTier Tier;
        public int RemainingTaps;
    }

    /// <summary>
    /// Pure decision rules for intent-driven Full Map gestures (#21):
    /// - Short Confirm on pin: teleport (or progressive multi-tap temporary unlock when locked)
    /// - Hold Confirm without dragging: radial mist-parting charge to cycle fog mode
    /// - Same-frame MenuCancel &amp; vanilla MapMarkerMenu guards
    /// </summary>
    internal static class FullMapGestureRules
    {
        internal const float MapOpenInputCooldownSeconds = 0.25f;
        internal const float FogHoldShowVisualSeconds = 0.18f;
        internal const float FogHoldCompleteSeconds = 0.65f;
        internal const float MultiTapWindowSeconds = 1.25f;
        internal const int BenchUnlockTapThreshold = 3;
        internal const int IconUnlockTapThreshold = 3;
        internal const int FreeDropUnlockTapThreshold = 4;

        internal static bool ShouldBlockFullMapGestures(
            bool markerMenuActive,
            bool menuCancelPressed,
            float secondsSinceMapOpened)
        {
            return markerMenuActive
                || menuCancelPressed
                || secondsSinceMapOpened <= MapOpenInputCooldownSeconds;
        }

        internal static bool ShouldTriggerWaypoint(
            bool waypointEnabled,
            bool keyBPressed,
            bool tauntPressed,
            bool gesturesBlocked)
        {
            return waypointEnabled && !gesturesBlocked && (keyBPressed || tauntPressed);
        }

        internal static bool ShouldTriggerCenterOnHero(
            bool spacePressed,
            bool menuSuperPressed,
            bool menuSubmitActive,
            bool spaceBoundToSubmit)
        {
            return menuSuperPressed || (spacePressed && !menuSubmitActive && !spaceBoundToSubmit);
        }

        internal static bool ShouldAllowFallbackConfirmKeyZ(
            bool hasHeroActions,
            bool zBoundToSubmitOrJump,
            bool menuCancelActive)
        {
            if (menuCancelActive)
                return false;
            return !hasHeroActions || zBoundToSubmitOrJump;
        }

        internal static int GetTapThreshold(TeleportUnlockTier tier)
        {
            switch (tier)
            {
                case TeleportUnlockTier.Bench:
                    return BenchUnlockTapThreshold;
                case TeleportUnlockTier.Icon:
                    return IconUnlockTapThreshold;
                case TeleportUnlockTier.FreeDrop:
                    return FreeDropUnlockTapThreshold;
                default:
                    return int.MaxValue;
            }
        }

        /// <summary>
        /// Advances the progressive multi-tap session unlock state for a locked teleport tier.
        /// Returns <see cref="MultiTapUnlockOutcome.Hint"/> on early taps and
        /// <see cref="MultiTapUnlockOutcome.Unlocked"/> when the tier threshold is reached.
        /// </summary>
        internal static MultiTapUnlockResult RegisterLockedTeleportTap(
            ref MultiTapUnlockState state,
            TeleportUnlockTier tier,
            float now)
        {
            if (tier == TeleportUnlockTier.None)
            {
                state = default;
                return default;
            }

            bool sameChain = state.Tier == tier && (now - state.LastTapTime) <= MultiTapWindowSeconds;
            int nextCount = sameChain ? state.TapCount + 1 : 1;
            int threshold = GetTapThreshold(tier);

            if (nextCount >= threshold)
            {
                state = default;
                return new MultiTapUnlockResult
                {
                    Outcome = MultiTapUnlockOutcome.Unlocked,
                    Tier = tier,
                    RemainingTaps = 0,
                };
            }

            state = new MultiTapUnlockState
            {
                Tier = tier,
                TapCount = nextCount,
                LastTapTime = now,
            };

            return new MultiTapUnlockResult
            {
                Outcome = MultiTapUnlockOutcome.Hint,
                Tier = tier,
                RemainingTaps = threshold - nextCount,
            };
        }

        /// <summary>
        /// Computes the normalized radial charge progress in [0, 1] for Hold-Confirm fog cycling.
        /// Returns 0 during the initial deadzone (<see cref="FogHoldShowVisualSeconds"/>) so short clicks
        /// never flash the charge ring.
        /// </summary>
        internal static float ComputeFogHoldProgress01(float heldSeconds)
        {
            if (heldSeconds < FogHoldShowVisualSeconds)
                return 0f;

            float span = FogHoldCompleteSeconds - FogHoldShowVisualSeconds;
            if (span <= 0.0001f)
                return 1f;

            float t = (heldSeconds - FogHoldShowVisualSeconds) / span;
            return t < 0f ? 0f : (t > 1f ? 1f : t);
        }

        internal static bool IsFogHoldComplete(float heldSeconds)
        {
            return heldSeconds >= FogHoldCompleteSeconds;
        }
    }
}
