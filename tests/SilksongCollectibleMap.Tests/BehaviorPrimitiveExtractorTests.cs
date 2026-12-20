using System.Text;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class BehaviorPrimitiveExtractorTests
    {
        [Theory]
        [InlineData("Chest Control")]
        [InlineData("SavedItemGet")]
        [InlineData("SpawnAndFlingShellShards")]
        [InlineData("FlingObjectsFromGlobalPool")]
        public void RawBytesContainAnyBranchJNeedle_MatchesEmbeddedNeedles(string needle)
        {
            byte[] payload = Encoding.ASCII.GetBytes($"\x00\x01\x02prefix_{needle}_suffix\x00");
            Assert.True(TerrainCacheBuilder.RawBytesContainAnyBranchJNeedle(payload, payload.Length));
        }

        [Fact]
        public void RawBytesContainAnyBranchJNeedle_RejectsUnrelatedOrEmptyBytes()
        {
            byte[] unrelated = Encoding.ASCII.GetBytes("\x00\x04Dialogue\x00Hand In Sequence\x00Door Control\x00");
            Assert.False(TerrainCacheBuilder.RawBytesContainAnyBranchJNeedle(unrelated, unrelated.Length));
            Assert.False(TerrainCacheBuilder.RawBytesContainAnyBranchJNeedle(unrelated, 0));
            Assert.False(TerrainCacheBuilder.RawBytesContainAnyBranchJNeedle(null!, 10));
        }

        [Theory]
        [InlineData(30, 0, "rosary")]
        [InlineData(15, 10, "rosary")]
        [InlineData(0, 35, "shards")]
        [InlineData(0, 0, null)]
        [InlineData(-5, 0, null)]
        public void ClassifyChestCurrency_ReturnsExpectedCategory(int geoTotal, int shardTotal, string? expected)
        {
            Assert.Equal(expected, TerrainCacheBuilder.ClassifyChestCurrency(geoTotal, shardTotal));
        }

        [Theory]
        [InlineData("Mapper NPC", "Attack Enemies", true)]
        [InlineData("Quest_Board", "Hand In Sequence", true)]
        [InlineData("Flea Rescue Activation", "Control", true)]
        [InlineData("Breakable Wall", "breakable_wall_v2", true)]
        [InlineData("Bellway Toll Machine", "Unlock Behaviour", true)]
        [InlineData("City Shard Chest", "Chest Control", false)]
        [InlineData("Bay Chest Variant", "Chest Control", false)]
        [InlineData("Shell Shard Fossil Shellwood", "Control", false)]
        [InlineData("Craft Pickup", "FSM", false)]
        [InlineData("Map Machine", "Unlock Behaviour", false)]
        public void IsExcludedNpcOrMechanismFsm_FiltersNoiseCleanly(string goName, string fsmName, bool expectedExcluded)
        {
            Assert.Equal(expectedExcluded, TerrainCacheBuilder.IsExcludedNpcOrMechanismFsm(goName, fsmName));
        }

        [Theory]
        [InlineData("Room_Forge_right", "Room_Forge")]
        [InlineData("Tube_Hub_Destroyed", "Tube_Hub")]
        [InlineData("Bay_Island_Clam_Bot", "Bay_Island_Clam")]
        [InlineData("Bay_01_Main", "Bay_01")]
        [InlineData("Bone_05_right", "Bone_05")]
        [InlineData("Bellway_03", "Bellway_03")]
        public void NormalizeVanillaMapSceneName_StripsSplitPieceSuffixes(string raw, string expected)
        {
            Assert.Equal(expected, NativePinHelpers.NormalizeVanillaMapSceneName(raw));
        }

        [Theory]
        [InlineData("bellway pin_fast_travel", "bellway")]
        [InlineData("tube pin (1)_ventrica", "ventrica")]
        [InlineData("boat pin_dock", "boat")]
        [InlineData("shop pin grindle_vendor", "shop")]
        [InlineData("mapper pin_shakra", "mapper")]
        [InlineData("spa pin_hot_spring", "spa")]
        public void ResolveFacilityKindForPin_MapsStationAndServicePins(string pinNameLower, string expectedKind)
        {
            Assert.Equal(expectedKind, NativePinHelpers.ResolveFacilityKindForPin(pinNameLower));
        }

        [Theory]
        [InlineData("flea caravan pin_pin_flea_caravan", false, false)]
        [InlineData("flea caravan pin (1)_pin_flea_caravan", false, false)]
        [InlineData("shop pin grindle_pin_shop", false, false)]
        [InlineData("bellway pin_pin_bellway", false, false)]
        [InlineData("savedflea_bone_06_pin_flea", true, true)]
        [InlineData("caravanlechsaved_pin_flea", true, true)]
        [InlineData("tamedgiantflea_pin_flea", true, true)]
        [InlineData("savedflea_coral_24_pin_flea", false, true)]
        [InlineData("caravanlechsaved_pin_flea", false, true)]
        [InlineData("tamedgiantflea_pin_flea", false, true)]
        [InlineData("flea tracker markers_", false, true)]
        [InlineData("flea caravan pin_pin_flea_caravan", true, true)]
        [InlineData("shade pos_shade", false, true)]
        [InlineData("cocoon pin_", false, true)]
        public void ShouldSkipNativePoiPin_KeepsCaravanAndSkipsFleaTrackersAndShade(
            string pinNameLower, bool isInFleaPinHierarchy, bool expectedSkip)
        {
            Assert.Equal(expectedSkip, NativePinHelpers.ShouldSkipNativePoiPin(pinNameLower, isInFleaPinHierarchy));
        }

        [Theory]
        [InlineData(0, 0, 0, true)]
        [InlineData(1, 0, 0, false)]
        [InlineData(0, 0, 1, false)]
        [InlineData(1, 0, 1, true)]
        [InlineData(0, 2, 2, true)]
        [InlineData(3, 2, 2, false)]
        [InlineData(3, 2, 3, true)]
        [InlineData(1, 2, 3, false)]
        [InlineData(0, 0, 99, false)]
        public void EvaluateNumTest_MatchesPlayerDataNumTestTypeSemantics(
            int actual, int expected, int numTestType, bool expectedResult)
        {
            Assert.Equal(expectedResult, NativePinHelpers.EvaluateNumTest(actual, expected, numTestType));
        }
    }
}
