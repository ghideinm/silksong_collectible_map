using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class ClassificationAndPoiTests
    {
        [Theory]
        [InlineData("Future DLC Pin", "ToolItemBasic", "Pickup", "pickup", "core")]
        [InlineData("Future DLC Crest", "ToolCrest", "Pickup", "pickup", "core")]
        [InlineData("Volcano Zone", "PlayerDataBoolCollectable", "Inspect", "pickup", "core")]
        [InlineData("Volcano Zone", "PlayerDataCollectable", "Inspect", "pickup", "core")]
        [InlineData("Unknown Ancient Token", "CollectableRelic", "Pickup", "pickup", "relic")]
        [InlineData("Unknown Keepsake", "CollectableItemMemento", "Pickup", "pickup", "relic")]
        [InlineData("Unknown Bug", "CollectableItemReelbug", "Pickup", "pickup", "relic")]
        [InlineData("Red Beads", "CurrencyCollectable", "Pickup", "pickup", "rosary")]
        [InlineData("Shell Shard Bundle", "CurrencyCollectable", "Pickup", "pickup", "shards")]
        [InlineData("Geo Rock 2", "GeoRock", "Geo Rock 2", "georock", "rosary")]
        [InlineData("Lost Flea", "", "Flea Cage", "flea", "flea")]
        public void ClassifyCollectiblePrioritizesNativeAssetHierarchy(
            string itemName, string itemCls, string goName, string sourceKind, string expected)
        {
            Assert.Equal(expected, TerrainCacheBuilder.ClassifyCollectible(itemName, itemCls, goName, sourceKind));
        }

        [Theory]
        [InlineData("Bellway Pin", "pin_bellway", "Bellway Station", "钟道车站")]
        [InlineData("Tube Pin", "pin_tube", "Ventrica Station", "传运站")]
        [InlineData("Boat Pin", "pin_boat", "Boat / Dock", "渡船 / 船坞")]
        [InlineData("Shop Pin", "pin_shop", "Merchant / Shop", "商人 / 商店")]
        [InlineData("Spa Pin", "pin_spa", "Hot Spring", "温泉")]
        [InlineData("Forge Pin", "pin_forge", "Forge / Smith", "铁匠 / 锻造")]
        [InlineData("Bellshrine Pin", "pin_shrine", "Bellshrine", "钟之圣坛")]
        [InlineData("Flea Caravan Pin", "pin_flea_caravan", "Flea Caravan", "跳蚤商队")]
        [InlineData("Flea Caravan Pin (1)", "pin_flea_caravan", "Flea Caravan", "跳蚤商队")]
        [InlineData("Caravan Pin", "pin_camp", "Caravan", "商队营地")]
        [InlineData("Mystery Pin", "pin_other", "Landmark", "原生设施")]
        public void ResolvePoiDisplayTitleCoversAllLandmarkTypes(
            string rawName, string spriteName, string expectedEn, string expectedZh)
        {
            Assert.Equal(expectedEn, GameStateTracker.ResolvePoiDisplayTitle(rawName, spriteName, false));
            Assert.Equal(expectedZh, GameStateTracker.ResolvePoiDisplayTitle(rawName, spriteName, true));
        }

        [Fact]
        public void NativeZoneFallbackOverridesOtherZoneWithoutTouchingKnownZones()
        {
            var dlcRoom = new RoomRecord { SceneLower = "volcano_01", RawScene = "Volcano_01", En = "Other", Zh = "其他区域" };
            MapLocale.RegisterNativeZoneFallback("volcano_01", "Volcano Peaks");
            Assert.Equal("Volcano Peaks", MapLocale.RoomDisplayName(true, dlcRoom, false));
            Assert.Equal("Volcano Peaks · Volcano_01", MapLocale.RoomDisplayName(false, dlcRoom, true));

            var knownRoom = new RoomRecord { SceneLower = "bonetown", RawScene = "Bonetown", En = "Bone Bottom", Zh = "骸底镇" };
            MapLocale.RegisterNativeZoneFallback("bonetown", "ShouldNotOverride");
            Assert.Equal("骸底镇", MapLocale.RoomDisplayName(true, knownRoom, false));
            Assert.Equal("Bone Bottom", MapLocale.RoomDisplayName(false, knownRoom, false));
        }

        [Theory]
        [InlineData(0, "hasNeedleThrow")]
        [InlineData(1, "hasDash")]
        [InlineData(2, "hasThreadSphere")]
        [InlineData(3, "hasWalljump")]
        [InlineData(4, "hasSilkCharge")]
        [InlineData(5, "hasHarpoonDash")]
        [InlineData(6, "hasNeedolin")]
        [InlineData(7, "hasSuperJump")]
        [InlineData(8, "hasSilkBomb")]
        public void TryMapWeaverSpireAbilityMapsAllKnownEnumValues(int enumVal, string expectedPdField)
        {
            Assert.True(TerrainCacheBuilder.TryMapWeaverSpireAbility(enumVal, out string pdField));
            Assert.Equal(expectedPdField, pdField);
        }

        [Theory]
        [InlineData(0, "Hunter")]
        [InlineData(1, "Reaper")]
        [InlineData(2, "Wanderer")]
        [InlineData(3, "Warrior")]
        [InlineData(4, "Witch")]
        [InlineData(5, "Toolmaster")]
        [InlineData(6, "Spell")]
        [InlineData(7, "Cloakless")]
        [InlineData(8, "Seafarer")]
        public void TryMapCrestTypeMapsAllKnownEnumValues(int enumVal, string expectedCrest)
        {
            Assert.True(TerrainCacheBuilder.TryMapCrestType(enumVal, out string crest));
            Assert.Equal(expectedCrest, crest);
        }
    }
}
