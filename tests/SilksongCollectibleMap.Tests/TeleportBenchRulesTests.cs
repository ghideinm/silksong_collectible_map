using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class TeleportBenchRulesTests
    {
        [Theory]
        [InlineData(false, false, true, true, true)]
        [InlineData(true, false, true, true, false)]
        [InlineData(false, true, true, true, false)]
        [InlineData(false, false, false, true, false)]
        [InlineData(false, false, true, false, false)]
        [InlineData(true, true, false, false, false)]
        public void IsHeroReadyAfterBenchExit_RequiresAllFourConditions(
            bool atBench,
            bool controlRelinquished,
            bool acceptingInput,
            bool isDynamicBody,
            bool expected)
        {
            Assert.Equal(expected, TeleportBenchRules.IsHeroReadyAfterBenchExit(
                atBench,
                controlRelinquished,
                acceptingInput,
                isDynamicBody));
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("Idle", true)]
        [InlineData("Inactive", true)]
        [InlineData("Init Idle", true)]
        [InlineData("Canceled", true)]
        [InlineData("Resting", false)]
        [InlineData("Get Off", false)]
        [InlineData("Startle Death", false)]
        public void IsBenchFsmInactiveState_ClassifiesCorrectly(string stateName, bool expected)
        {
            Assert.Equal(expected, TeleportBenchRules.IsBenchFsmInactiveState(stateName));
        }

        [Theory]
        [InlineData("Resting", true)]
        [InlineData("Idle Anim", true)]
        [InlineData("Sit Idle", true)]
        [InlineData("Idle", false)]
        [InlineData("Open Map", false)]
        public void IsBenchFsmRestingState_ClassifiesCorrectly(string stateName, bool expected)
        {
            Assert.Equal(expected, TeleportBenchRules.IsBenchFsmRestingState(stateName));
        }

        [Theory]
        [InlineData("Open Map", true)]
        [InlineData("Map Idle", true)]
        [InlineData("Close Map", false)]
        [InlineData("Resting", false)]
        public void IsBenchFsmMapState_ClassifiesCorrectly(string stateName, bool expected)
        {
            Assert.Equal(expected, TeleportBenchRules.IsBenchFsmMapState(stateName));
        }

        [Theory]
        [InlineData("Close Map", true)]
        [InlineData("Close Anim", true)]
        [InlineData("Try Craft Tools", true)]
        [InlineData("Startle Death", true)]
        [InlineData("Replenish Tools Non Silent?", true)]
        [InlineData("Regen Silk", true)]
        [InlineData("Get Off", true)]
        [InlineData("Resting", false)]
        [InlineData("Idle", false)]
        public void IsBenchFsmTransientState_ClassifiesCorrectly(string stateName, bool expected)
        {
            Assert.Equal(expected, TeleportBenchRules.IsBenchFsmTransientState(stateName));
        }
    }
}
