using Xunit;

namespace SilksongCollectibleMap.Tests;

public class MinimapVisibilityRulesTests
{
    [Theory]
    [InlineData(false, false, false, false)] // idle / generic control relinquishment (e.g. dialogue) -> hidden
    [InlineData(true, false, false, true)]   // sitting at bench -> visible
    [InlineData(false, false, true, true)]   // dashing / sprinting / active movement ability -> visible
    [InlineData(true, false, true, true)]    // bench + movement flag -> visible
    [InlineData(false, true, false, false)]  // cutscene / transition / dead -> hidden
    [InlineData(false, true, true, false)]   // cutscene + dashing override -> hidden
    [InlineData(true, true, false, false)]   // bench + cutscene/transition/dead -> hidden
    [InlineData(true, true, true, false)]    // all true -> hidden (cutscene/transition/dead wins)
    public void ShouldAllowMinimapWhenControlRelinquished_EvaluatesExpectedPriority(
        bool sittingAtBench,
        bool isCutsceneOrTransitionOrDead,
        bool isActiveMovementAbility,
        bool expected)
    {
        Assert.Equal(
            expected,
            MinimapVisibilityRules.ShouldAllowMinimapWhenControlRelinquished(
                sittingAtBench,
                isCutsceneOrTransitionOrDead,
                isActiveMovementAbility));
    }

    [Theory]
    [InlineData(false, false, false, false, false, false, false, false, false, false, false)] // idle
    [InlineData(true, false, false, false, false, false, false, false, false, false, true)]   // dashing
    [InlineData(false, true, false, false, false, false, false, false, false, false, true)]   // backDashing
    [InlineData(false, false, true, false, false, false, false, false, false, false, true)]   // airDashing
    [InlineData(false, false, false, true, false, false, false, false, false, false, true)]   // superDashing
    [InlineData(false, false, false, false, true, false, false, false, false, false, true)]   // shadowDashing
    [InlineData(false, false, false, false, false, true, false, false, false, false, true)]   // isSprinting
    [InlineData(false, false, false, false, false, false, true, false, false, false, true)]   // isBackSprinting
    [InlineData(false, false, false, false, false, false, false, true, false, false, true)]   // isBackScuttling
    [InlineData(false, false, false, false, false, false, false, false, true, false, true)]   // isHarpoonDashing
    [InlineData(false, false, false, false, false, false, false, false, false, true, true)]   // isInCancelableFsmMove
    public void IsActiveMovementAbility_DetectsAllMovementStates(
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
        bool expected)
    {
        Assert.Equal(
            expected,
            MinimapVisibilityRules.IsActiveMovementAbility(
                dashing,
                backDashing,
                airDashing,
                superDashing,
                shadowDashing,
                isSprinting,
                isBackSprinting,
                isBackScuttling,
                isHarpoonDashing,
                isInCancelableFsmMove));
    }

    [Theory]
    [InlineData(false, false, false, false, false, false, false, false, false)] // none
    [InlineData(true, false, false, false, false, false, false, false, true)]   // cutscene
    [InlineData(false, true, false, false, false, false, false, false, true)]   // transition
    [InlineData(false, false, true, false, false, false, false, false, true)]   // dead
    [InlineData(false, false, false, true, false, false, false, false, true)]   // hazardDeath
    [InlineData(false, false, false, false, true, false, false, false, true)]   // hazardRespawning
    [InlineData(false, false, false, false, false, true, false, false, true)]   // isFrostDeath
    [InlineData(false, false, false, false, false, false, true, false, true)]   // isCaptured
    [InlineData(false, false, false, false, false, false, false, true, true)]   // isPaused
    public void IsCutsceneOrTransitionOrDead_DetectsAllBlockingStates(
        bool isInCutsceneMovement,
        bool transitioning,
        bool dead,
        bool hazardDeath,
        bool hazardRespawning,
        bool isFrostDeath,
        bool isCaptured,
        bool isPaused,
        bool expected)
    {
        Assert.Equal(
            expected,
            MinimapVisibilityRules.IsCutsceneOrTransitionOrDead(
                isInCutsceneMovement,
                transitioning,
                dead,
                hazardDeath,
                hazardRespawning,
                isFrostDeath,
                isCaptured,
                isPaused));
    }

    [Fact]
    public void CombinedRule_CutsceneWithDashing_RemainsHidden()
    {
        bool blocked = MinimapVisibilityRules.IsCutsceneOrTransitionOrDead(
            isInCutsceneMovement: true,
            transitioning: false,
            dead: false,
            hazardDeath: false,
            hazardRespawning: false,
            isFrostDeath: false,
            isCaptured: false,
            isPaused: false);
        bool moving = MinimapVisibilityRules.IsActiveMovementAbility(
            dashing: true,
            backDashing: false,
            airDashing: false,
            superDashing: false,
            shadowDashing: false,
            isSprinting: false,
            isBackSprinting: false,
            isBackScuttling: false,
            isHarpoonDashing: false,
            isInCancelableFsmMove: false);

        Assert.False(MinimapVisibilityRules.ShouldAllowMinimapWhenControlRelinquished(
            sittingAtBench: false,
            isCutsceneOrTransitionOrDead: blocked,
            isActiveMovementAbility: moving));
    }

    [Theory]
    [InlineData("wallClinging")]
    [InlineData("wallSliding")]
    [InlineData("wallJumping")]
    [InlineData("wallScrambling")]
    [InlineData("mantling")]
    [InlineData("mantleRecovery")]
    [InlineData("floating")]
    [InlineData("umbrellaFloating")]
    [InlineData("superDashOnWall")]
    [InlineData("whipLashing")]
    [InlineData("isUsingSilkSkill")]
    public void IsActiveMovementAbility_AllowsClimbingGlidingAndSilkMovementStates(string stateName)
    {
        bool allowed = MinimapVisibilityRules.IsActiveMovementAbility(
            dashing: false,
            backDashing: false,
            airDashing: false,
            superDashing: false,
            shadowDashing: false,
            isSprinting: false,
            isBackSprinting: false,
            isBackScuttling: false,
            isHarpoonDashing: false,
            isInCancelableFsmMove: false,
            wallClinging: stateName == "wallClinging",
            wallSliding: stateName == "wallSliding",
            wallJumping: stateName == "wallJumping",
            wallScrambling: stateName == "wallScrambling",
            mantling: stateName == "mantling",
            mantleRecovery: stateName == "mantleRecovery",
            floating: stateName == "floating",
            umbrellaFloating: stateName == "umbrellaFloating",
            superDashOnWall: stateName == "superDashOnWall",
            whipLashing: stateName == "whipLashing",
            isUsingSilkSkill: stateName == "isUsingSilkSkill");

        Assert.True(allowed);
    }

    [Theory]
    [InlineData(false, false, 0.00f, false)] // brief transient relinquish -> keep visible
    [InlineData(false, false, 0.10f, false)] // mid-transition -> keep visible
    [InlineData(false, false, 0.19f, false)] // just under debounce -> keep visible
    [InlineData(false, false, 0.20f, true)]  // sustained relinquish (e.g. dialogue) -> hide
    [InlineData(false, false, 0.50f, true)]  // sustained relinquish -> hide
    [InlineData(true, false, 1.00f, false)]  // allowed immediately (bench/movement) -> stay visible
    [InlineData(false, true, 0.00f, true)]   // cutscene/transition/dead -> hide immediately (0ms)
    [InlineData(true, true, 0.00f, true)]    // cutscene overrides bench/movement immediately
    public void ShouldHideMinimapWithDebounce_PreventsTransientFlickerWithoutDelayingCutscenes(
        bool shouldAllowImmediately,
        bool isCutsceneOrTransitionOrDead,
        float elapsedSeconds,
        bool expectedHide)
    {
        Assert.Equal(
            expectedHide,
            MinimapVisibilityRules.ShouldHideMinimapWithDebounce(
                shouldAllowImmediately,
                isCutsceneOrTransitionOrDead,
                elapsedSeconds));
    }
}
