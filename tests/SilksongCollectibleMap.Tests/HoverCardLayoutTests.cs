using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class HoverCardLayoutTests
    {
        [Theory]
        [InlineData(false, false, false, 1.0f, 600f, 16f)]
        [InlineData(false, false, true, 1.0f, 600f, 16f)]
        [InlineData(false, true, true, 1.0f, 600f, 16f)]
        [InlineData(false, true, true, 1.0f, 600f, 56f)]
        [InlineData(false, true, true, 1.25f, 750f, 92f)]
        [InlineData(true, false, true, 1.0f, 600f, 16f)]
        [InlineData(true, true, true, 1.0f, 600f, 64f)]
        [InlineData(true, true, false, 1.5f, 900f, 120f)]
        public void ComputeHoverCardVerticalLayout_NeverOverlapsHintOrOverflowsViewport(
            bool fullCard,
            bool showSceneLine,
            bool showHint,
            float uiScale,
            float vpH,
            float measuredSubH)
        {
            HoverCardLayout layout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard,
                showSceneLine,
                showHint,
                uiScale,
                vpH,
                measuredSubH);

            Assert.False(layout.TruncateSubtitle);
            Assert.True(layout.CardHeight <= vpH - layout.Pad * 2f);
            Assert.True(layout.SubtitleHeight >= 28f * uiScale);
            Assert.True(layout.SubtitleHeight >= measuredSubH - 0.01f);
            Assert.True(layout.SubtitleTopY <= layout.TopY - layout.HeaderHeight + 0.01f);
            Assert.True(layout.SubtitleBottomY >= layout.BottomY);

            if (showHint)
            {
                Assert.True(
                    layout.SubtitleBottomY >= layout.HintTopY + layout.HintGap,
                    $"Expected subBottom ({layout.SubtitleBottomY}) >= hintTop ({layout.HintTopY}) + hintGap ({layout.HintGap})");
            }
        }

        [Theory]
        [InlineData(false, true, true)]
        [InlineData(true, true, true)]
        [InlineData(false, false, true)]
        [InlineData(true, false, false)]
        public void ComputeHoverCardVerticalLayout_MultiLineSubtitleExpandsCardAboveMinimum(
            bool fullCard,
            bool showSceneLine,
            bool showHint)
        {
            HoverCardLayout shortLayout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard,
                showSceneLine,
                showHint,
                uiScale: 1f,
                viewportHeight: 720f,
                measuredSubtitleHeight: 14f);

            HoverCardLayout tallLayout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard,
                showSceneLine,
                showHint,
                uiScale: 1f,
                viewportHeight: 720f,
                measuredSubtitleHeight: 96f);

            Assert.True(tallLayout.CardHeight > shortLayout.CardHeight);
            Assert.Equal(96f, tallLayout.SubtitleHeight, precision: 3);
            Assert.False(tallLayout.TruncateSubtitle);
            if (showHint)
            {
                Assert.True(tallLayout.SubtitleBottomY >= tallLayout.HintTopY + tallLayout.HintGap);
            }
        }

        [Theory]
        [InlineData(false, true, true, 1.0f, 180f, 260f)]
        [InlineData(true, true, true, 1.0f, 200f, 320f)]
        [InlineData(false, false, false, 1.0f, 160f, 300f)]
        [InlineData(true, true, true, 1.5f, 300f, 450f)]
        public void ComputeHoverCardVerticalLayout_ClampsToViewportAndTruncatesWithoutOverlap(
            bool fullCard,
            bool showSceneLine,
            bool showHint,
            float uiScale,
            float vpH,
            float measuredSubH)
        {
            HoverCardLayout layout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard,
                showSceneLine,
                showHint,
                uiScale,
                vpH,
                measuredSubH);

            float maxAllowedH = vpH - layout.Pad * 2f;
            Assert.True(layout.TruncateSubtitle);
            Assert.True(
                layout.CardHeight <= maxAllowedH + 0.01f,
                $"Expected CardHeight ({layout.CardHeight}) <= vpH - 2*pad ({maxAllowedH})");
            Assert.True(layout.SubtitleHeight < measuredSubH);
            Assert.True(layout.SubtitleBottomY >= layout.BottomY);

            if (showHint)
            {
                Assert.True(
                    layout.SubtitleBottomY >= layout.HintTopY + layout.HintGap,
                    $"Expected subBottom ({layout.SubtitleBottomY}) >= hintTop ({layout.HintTopY}) + hintGap ({layout.HintGap})");
            }
        }

        [Fact]
        public void ComputeHoverCardVerticalLayout_CompactTooltipWithSceneAndHint_PreservesHeaderAndMinSubHeight()
        {
            HoverCardLayout layout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard: false,
                showSceneLine: true,
                showHint: true,
                uiScale: 1f,
                viewportHeight: 600f,
                measuredSubtitleHeight: 0f);

            Assert.Equal(10f, layout.Pad, precision: 3);
            Assert.Equal(0f, layout.MediaHeight, precision: 3);
            Assert.Equal(40f, layout.HeaderHeight, precision: 3);
            Assert.Equal(28f, layout.SubtitleHeight, precision: 3);
            Assert.Equal(6f, layout.HintGap, precision: 3);
            Assert.Equal(22f, layout.HintHeight, precision: 3);
            Assert.Equal(116f, layout.CardHeight, precision: 3);
            Assert.False(layout.TruncateSubtitle);
            Assert.True(layout.SubtitleBottomY >= layout.HintTopY + layout.HintGap);
        }

        [Fact]
        public void ComputeHoverCardVerticalLayout_HandlesInvalidInputsGracefully()
        {
            HoverCardLayout layout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard: true,
                showSceneLine: false,
                showHint: true,
                uiScale: float.NaN,
                viewportHeight: 500f,
                measuredSubtitleHeight: float.NegativeInfinity);

            Assert.Equal(28f, layout.SubtitleHeight, precision: 3);
            Assert.False(layout.TruncateSubtitle);
            Assert.True(layout.SubtitleBottomY >= layout.HintTopY + layout.HintGap);
        }

        [Theory]
        [InlineData(false, true, true, 1.0499099f, 2500f, 2500f)]
        [InlineData(true, true, true, 2.0f, 4096f, 5000f)]
        public void ComputeHoverCardVerticalLayout_LargeViewportFloatUlp_TerminatesAndMaintainsInvariants(
            bool fullCard,
            bool showSceneLine,
            bool showHint,
            float uiScale,
            float vpH,
            float measuredSubH)
        {
            HoverCardLayout layout = NativeMapCanvas.ComputeHoverCardVerticalLayout(
                fullCard,
                showSceneLine,
                showHint,
                uiScale,
                vpH,
                measuredSubH);

            Assert.True(layout.TruncateSubtitle);
            Assert.True(layout.CardHeight <= vpH - layout.Pad * 2f + 0.01f);
            Assert.True(layout.SubtitleBottomY >= layout.BottomY);
            if (showHint)
            {
                Assert.True(
                    layout.SubtitleBottomY >= layout.HintTopY + layout.HintGap,
                    $"Expected subBottom ({layout.SubtitleBottomY}) >= hintTop ({layout.HintTopY}) + hintGap ({layout.HintGap})");
            }
        }
    }
}
