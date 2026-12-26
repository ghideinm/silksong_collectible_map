using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class FullMapGestureRulesTests
    {
        [Theory]
        [InlineData(false, false, 0.30f, false)] // open & ready -> allow
        [InlineData(true, false, 1.00f, true)]   // vanilla MapMarkerMenu active -> block
        [InlineData(false, true, 1.00f, true)]   // same-frame MenuCancel (B / Esc) -> block (#21)
        [InlineData(false, false, 0.25f, true)]  // within open cooldown -> block
        [InlineData(false, false, 0.10f, true)]  // right after open -> block
        public void ShouldBlockFullMapGestures_GuardsCancelMarkerMenuAndCooldown(
            bool markerMenuActive,
            bool menuCancelPressed,
            float secondsSinceOpen,
            bool expectedBlocked)
        {
            Assert.Equal(
                expectedBlocked,
                FullMapGestureRules.ShouldBlockFullMapGestures(markerMenuActive, menuCancelPressed, secondsSinceOpen));
        }

        [Theory]
        [InlineData(true, true, false, false, true)]
        [InlineData(true, false, true, false, true)]
        [InlineData(false, true, true, false, false)]
        [InlineData(true, true, true, true, false)]
        [InlineData(true, false, false, false, false)]
        public void ShouldTriggerWaypoint_RespectsEnabledAndBlockedGuards(
            bool enabled,
            bool keyB,
            bool taunt,
            bool blocked,
            bool expected)
        {
            Assert.Equal(expected, FullMapGestureRules.ShouldTriggerWaypoint(enabled, keyB, taunt, blocked));
        }

        [Fact]
        public void RegisterLockedTeleportTap_UnlocksBenchOrIconOnThirdTapWithinWindow()
        {
            var state = default(MultiTapUnlockState);

            var r1 = FullMapGestureRules.RegisterLockedTeleportTap(ref state, TeleportUnlockTier.Icon, now: 10.0f);
            Assert.Equal(MultiTapUnlockOutcome.Hint, r1.Outcome);
            Assert.Equal(2, r1.RemainingTaps);

            var r2 = FullMapGestureRules.RegisterLockedTeleportTap(ref state, TeleportUnlockTier.Icon, now: 10.4f);
            Assert.Equal(MultiTapUnlockOutcome.Hint, r2.Outcome);
            Assert.Equal(1, r2.RemainingTaps);

            var r3 = FullMapGestureRules.RegisterLockedTeleportTap(ref state, TeleportUnlockTier.Icon, now: 10.9f);
            Assert.Equal(MultiTapUnlockOutcome.Unlocked, r3.Outcome);
            Assert.Equal(0, r3.RemainingTaps);
            Assert.Equal(0, state.TapCount);
        }

        [Fact]
        public void RegisterLockedTeleportTap_RequiresFourTapsForFreeDropAndResetsOnTimeoutOrTierSwitch()
        {
            var state = default(MultiTapUnlockState);

            var r1 = FullMapGestureRules.RegisterLockedTeleportTap(ref state, TeleportUnlockTier.FreeDrop, now: 1.0f);
            Assert.Equal(3, r1.RemainingTaps);

            // Exceeds MultiTapWindowSeconds (1.25s) -> resets chain back to tap 1
            var rTimeout = FullMapGestureRules.RegisterLockedTeleportTap(ref state, TeleportUnlockTier.FreeDrop, now: 3.0f);
            Assert.Equal(MultiTapUnlockOutcome.Hint, rTimeout.Outcome);
            Assert.Equal(3, rTimeout.RemainingTaps);

            // Switching tier also resets chain
            var rSwitch = FullMapGestureRules.RegisterLockedTeleportTap(ref state, TeleportUnlockTier.Bench, now: 3.2f);
            Assert.Equal(MultiTapUnlockOutcome.Hint, rSwitch.Outcome);
            Assert.Equal(2, rSwitch.RemainingTaps);
            Assert.Equal(TeleportUnlockTier.Bench, rSwitch.Tier);
        }

        [Theory]
        [InlineData(true, false, false, false, true)]  // Space when not bound/firing MenuSubmit -> center
        [InlineData(true, false, true, false, false)]  // Space firing MenuSubmit on same frame -> no double-trigger
        [InlineData(true, false, false, true, false)]  // Space remapped to MenuSubmit -> never centers
        [InlineData(false, true, true, true, true)]    // MenuSuper always centers
        [InlineData(false, false, false, false, false)]
        public void ShouldTriggerCenterOnHero_AvoidsDoubleTriggerWhenSpaceIsSubmit(
            bool spacePressed,
            bool menuSuperPressed,
            bool menuSubmitActive,
            bool spaceBoundToSubmit,
            bool expected)
        {
            Assert.Equal(
                expected,
                FullMapGestureRules.ShouldTriggerCenterOnHero(spacePressed, menuSuperPressed, menuSubmitActive, spaceBoundToSubmit));
        }

        [Theory]
        [InlineData(false, false, false, true)]  // No HeroActions -> allow fallback Z
        [InlineData(true, true, false, true)]    // Z bound to MenuSubmit or Jump -> allow fallback Z
        [InlineData(true, false, false, false)]  // Player remapped Z away from Submit/Jump -> disallow hardcoded Z
        [InlineData(true, true, true, false)]    // MenuCancel active -> never fallback Z
        public void ShouldAllowFallbackConfirmKeyZ_HonorsRebindsAndCancel(
            bool hasHeroActions,
            bool zBoundToSubmitOrJump,
            bool menuCancelActive,
            bool expected)
        {
            Assert.Equal(
                expected,
                FullMapGestureRules.ShouldAllowFallbackConfirmKeyZ(hasHeroActions, zBoundToSubmitOrJump, menuCancelActive));
        }

        [Theory]
        [InlineData(0.00f, 0.0f, false)]
        [InlineData(0.17f, 0.0f, false)]
        [InlineData(0.18f, 0.0f, false)]
        [InlineData(0.415f, 0.5f, false)]
        [InlineData(0.65f, 1.0f, true)]
        [InlineData(0.90f, 1.0f, true)]
        public void FogHoldProgress_RespectsDeadzoneAndCompletionThreshold(
            float heldSeconds,
            float expectedProgress,
            bool expectedComplete)
        {
            float progress = FullMapGestureRules.ComputeFogHoldProgress01(heldSeconds);
            Assert.InRange(progress, expectedProgress - 0.02f, expectedProgress + 0.02f);
            Assert.Equal(expectedComplete, FullMapGestureRules.IsFogHoldComplete(heldSeconds));
        }
    }
}
