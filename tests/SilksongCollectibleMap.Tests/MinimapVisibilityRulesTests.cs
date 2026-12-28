using Xunit;

namespace SilksongCollectibleMap.Tests;

public class MinimapVisibilityRulesTests
{
    [Theory]
    [InlineData(false, false, false, false, true, true)]   // normal gameplay, Bind/healing, dash, skills, bench -> visible
    [InlineData(true, false, false, false, true, false)]   // inventory / full map / quick map / teleporting -> hidden
    [InlineData(false, true, false, false, true, false)]   // paused / scene transition / non-gameplay -> hidden
    [InlineData(false, false, true, false, true, false)]   // dead / cutscene movement / captured -> hidden
    [InlineData(false, false, false, true, true, false)]   // GameCameras.IsInCinematic -> hidden
    [InlineData(false, false, false, false, false, false)] // native Health/Silk HUD hidden (shop / fullscreen cutscene) -> hidden
    [InlineData(true, true, true, true, false, false)]     // all blocking conditions -> hidden
    public void ShouldShowMinimap_UsesMinimalBlacklistAndNativeHudSync(
        bool hasUiOverlayOpen,
        bool isPausedOrTransitionOrNonGameplay,
        bool isCharacterRestrictedOrCutscene,
        bool isInCinematic,
        bool isVanillaHudVisible,
        bool expectedVisible)
    {
        Assert.Equal(
            expectedVisible,
            MinimapVisibilityRules.ShouldShowMinimap(
                hasUiOverlayOpen,
                isPausedOrTransitionOrNonGameplay,
                isCharacterRestrictedOrCutscene,
                isInCinematic,
                isVanillaHudVisible));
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
    public void CombinedRule_CutsceneMovementOverridesVisibleHud()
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

        Assert.False(MinimapVisibilityRules.ShouldShowMinimap(
            hasUiOverlayOpen: false,
            isPausedOrTransitionOrNonGameplay: false,
            isCharacterRestrictedOrCutscene: blocked,
            isInCinematic: false,
            isVanillaHudVisible: true));
    }
}
