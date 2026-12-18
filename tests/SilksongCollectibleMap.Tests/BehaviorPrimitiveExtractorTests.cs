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
    }
}
