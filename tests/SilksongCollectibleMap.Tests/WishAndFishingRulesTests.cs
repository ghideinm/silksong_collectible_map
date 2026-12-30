using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class WishAndFishingRulesTests
    {
        private static readonly string[] ExpectedRockRollerRooms = { "bone_01", "bone_04", "bone_06", "bone_07" };
        [Fact]
        public void AggregateRoomWishSources_GroupsByKindAndKeyAndComputesCentroid()
        {
            var raw = new List<TerrainCacheBuilder.RawWishSourceData>
            {
                new TerrainCacheBuilder.RawWishSourceData { Kind = "journal", Key = "MossGrub", X = 10f, Y = 20f },
                new TerrainCacheBuilder.RawWishSourceData { Kind = "journal", Key = "mossgrub", X = 30f, Y = 40f },
                new TerrainCacheBuilder.RawWishSourceData { Kind = "quest_drop", Key = "Wish_Pilgrim", X = 15f, Y = 25f },
                // Out of room bounds -> ignored
                new TerrainCacheBuilder.RawWishSourceData { Kind = "journal", Key = "MossGrub", X = 999f, Y = 999f },
            };

            var aggregated = WishAndFishingRules.AggregateRoomWishSources(raw, roomWidth: 100, roomHeight: 100);
            Assert.Equal(2, aggregated.Count);

            Assert.Equal("journal", aggregated[0].Kind);
            Assert.Equal(2, aggregated[0].Count);
            Assert.InRange(aggregated[0].X, 19.9f, 20.1f);
            Assert.InRange(aggregated[0].Y, 29.9f, 30.1f);

            Assert.Equal("quest_drop", aggregated[1].Kind);
            Assert.Equal("Wish_Pilgrim", aggregated[1].Key);
            Assert.Equal(1, aggregated[1].Count);
        }

        [Theory]
        [InlineData(-1, true, "任意鱼饵")]
        [InlineData(-1, false, "Any Lure")]
        [InlineData(0, true, "基础鱼饵")]
        [InlineData(0, false, "Basic Lure")]
        [InlineData(1, true, "熔岩鱼饵")]
        [InlineData(1, false, "Lava Lure")]
        [InlineData(2, true, "生命血鱼饵")]
        [InlineData(2, false, "Lifeblood Lure")]
        public void FormatLureLabel_ReturnsLocalizedName(int lure, bool zh, string expected)
        {
            Assert.Equal(expected, WishAndFishingRules.FormatLureLabel(lure, zh));
        }

        [Fact]
        public void FormatFishingSpotSubtitle_IncludesLureCheckmarksAndOverflowCount()
        {
            var catches = new List<FishingCatchDisplay>
            {
                new FishingCatchDisplay { Name = "蓝鳍虫", Caught = true },
                new FishingCatchDisplay { Name = "骨壳鱼", Caught = false },
                new FishingCatchDisplay { Name = "沉底念珠", Caught = false, IsPersistent = true },
            };

            string zhSub = WishAndFishingRules.FormatFishingSpotSubtitle("悲伤之海", 1, catches, isChinese: true, maxListedCatches: 2);
            Assert.Contains("悲伤之海", zhSub);
            Assert.Contains("熔岩鱼饵", zhSub);
            Assert.Contains("蓝鳍虫 ✓", zhSub);
            Assert.Contains("骨壳鱼", zhSub);
            Assert.Contains("+1种", zhSub);

            string enSub = WishAndFishingRules.FormatFishingSpotSubtitle("Sea of Sorrow", 2, catches, isChinese: false, maxListedCatches: 2);
            Assert.Contains("Lifeblood Lure", enSub);
            Assert.Contains("+1 more", enSub);

            string anyLureSub = WishAndFishingRules.FormatFishingSpotSubtitle("悲伤之海", -1, catches, isChinese: true, maxListedCatches: 2);
            Assert.Contains("任意鱼饵", anyLureSub);

            string basicLureSub = WishAndFishingRules.FormatFishingSpotSubtitle("悲伤之海", 0, catches, isChinese: true, maxListedCatches: 2);
            Assert.Contains("基础鱼饵", basicLureSub);
        }

        [Fact]
        public void FormatWishTarget_IncludesCountAndLocalizedRole()
        {
            Assert.Equal("苔藓虫 ×3", WishAndFishingRules.FormatWishTargetTitle("狩猎祈愿", "苔藓虫", 3, isChinese: true));
            Assert.Equal("Moss Grub", WishAndFishingRules.FormatWishTargetTitle("Hunt Wish", "Moss Grub", 1, isChinese: false));

            string subZh = WishAndFishingRules.FormatWishTargetSubtitle("狩猎祈愿", "苔藓石窟", isDropTarget: true, isChinese: true);
            Assert.Contains("祈愿掉落: 狩猎祈愿", subZh);
            Assert.Contains("苔藓石窟", subZh);
        }

        [Theory]
        [InlineData(0, 3, false, false)]
        [InlineData(2, 3, false, false)]
        [InlineData(3, 3, false, true)]
        [InlineData(5, 3, false, true)]
        [InlineData(0, 0, false, false)]
        [InlineData(0, 3, true, true)]
        public void IsQuestSubTargetComplete_EvaluatesCountAndAltTest(
            int currentCount,
            int requiredCount,
            bool altFulfilled,
            bool expected)
        {
            Assert.Equal(expected, WishAndFishingRules.IsQuestSubTargetComplete(currentCount, requiredCount, altFulfilled));
        }

        [Fact]
        public void AggregateRoomWishSources_PreservesIndividualTrackedAndConditionalSources()
        {
            var cond = new List<ConditionRecord>
            {
                new ConditionRecord
                {
                    Negate = false,
                    Groups = new List<List<PdTestRecord>>
                    {
                        new List<PdTestRecord> { new PdTestRecord { Field = "bone03_openedTrapdoorForRockRoller", Type = 0, BoolVal = false } },
                    },
                },
            };

            var raw = new List<TerrainCacheBuilder.RawWishSourceData>
            {
                new TerrainCacheBuilder.RawWishSourceData
                {
                    Kind = "quest_drop",
                    Key = "Rock Rollers",
                    X = 22f,
                    Y = 14f,
                    Track = new TrackRecord { Kind = "pBool", Scene = "Bone_04", Id = "Rock Roller" },
                    Conds = cond,
                },
                // Exact duplicate tracked entry is deduplicated
                new TerrainCacheBuilder.RawWishSourceData
                {
                    Kind = "quest_drop",
                    Key = "Rock Rollers",
                    X = 22f,
                    Y = 14f,
                    Track = new TrackRecord { Kind = "pBool", Scene = "Bone_04", Id = "Rock Roller" },
                    Conds = cond,
                },
            };

            var aggregated = WishAndFishingRules.AggregateRoomWishSources(raw, roomWidth: 100, roomHeight: 100);
            Assert.Single(aggregated);
            Assert.NotNull(aggregated[0].Track);
            Assert.Equal("Rock Roller", aggregated[0].Track.Id);
            Assert.NotNull(aggregated[0].Conds);
            Assert.Single(aggregated[0].Conds);
        }

        [Fact]
        public void AreTracksEquivalent_ComparesIdsSequenceCaseInsensitivelyAndTreatsNullOrEmptyAsEqual()
        {
            var nullIds = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = null };
            var emptyIds = new TrackRecord { Kind = "pBoolAll", Scene = "bone_04", Ids = new List<string>() };
            var idsUpper = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "Bead_A", "Bead_B" } };
            var idsLower = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "bead_a", "bead_b" } };
            var idsDiffItem = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "Bead_A", "Bead_C" } };
            var idsDiffOrder = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "Bead_B", "Bead_A" } };
            var idsDiffLen = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "Bead_A" } };

            Assert.True(WishAndFishingRules.AreTracksEquivalent(nullIds, emptyIds));
            Assert.True(WishAndFishingRules.AreTracksEquivalent(emptyIds, nullIds));
            Assert.True(WishAndFishingRules.AreTracksEquivalent(idsUpper, idsLower));

            Assert.False(WishAndFishingRules.AreTracksEquivalent(idsUpper, idsDiffItem));
            Assert.False(WishAndFishingRules.AreTracksEquivalent(idsUpper, idsDiffOrder));
            Assert.False(WishAndFishingRules.AreTracksEquivalent(idsUpper, idsDiffLen));
            Assert.False(WishAndFishingRules.AreTracksEquivalent(idsUpper, nullIds));
            Assert.False(WishAndFishingRules.AreTracksEquivalent(idsUpper, emptyIds));
        }

        [Fact]
        public void AggregateRoomWishSources_PreservesDistinctPBoolAllIdsAndDeduplicatesCaseInsensitiveMatch()
        {
            var raw = new List<TerrainCacheBuilder.RawWishSourceData>
            {
                new TerrainCacheBuilder.RawWishSourceData
                {
                    Kind = "item_drop",
                    Key = "Mossberry",
                    X = 12f,
                    Y = 20f,
                    Track = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "Berry_1", "Berry_2" } },
                },
                // Same Ids ignoring case -> deduplicated
                new TerrainCacheBuilder.RawWishSourceData
                {
                    Kind = "item_drop",
                    Key = "Mossberry",
                    X = 12f,
                    Y = 20f,
                    Track = new TrackRecord { Kind = "pBoolAll", Scene = "bone_04", Ids = new List<string> { "berry_1", "BERRY_2" } },
                },
                // Different Ids -> kept as distinct tracked source
                new TerrainCacheBuilder.RawWishSourceData
                {
                    Kind = "item_drop",
                    Key = "Mossberry",
                    X = 48f,
                    Y = 22f,
                    Track = new TrackRecord { Kind = "pBoolAll", Scene = "Bone_04", Ids = new List<string> { "Berry_3", "Berry_4" } },
                },
            };

            var aggregated = WishAndFishingRules.AggregateRoomWishSources(raw, roomWidth: 100, roomHeight: 100);
            Assert.Equal(2, aggregated.Count);
            Assert.Equal(new List<string> { "Berry_1", "Berry_2" }, aggregated[0].Track.Ids);
            Assert.Equal(new List<string> { "Berry_3", "Berry_4" }, aggregated[1].Track.Ids);
        }

        [Fact]
        public void StripBossDefeatGateConds_RemovesOnlyDefeatedTrueGate()
        {
            var conds = new List<ConditionRecord>
            {
                new ConditionRecord
                {
                    Negate = false,
                    Groups = new List<List<PdTestRecord>>
                    {
                        new List<PdTestRecord> { new PdTestRecord { Field = "skullKingDefeated", Type = 0, BoolVal = true } },
                    },
                },
                new ConditionRecord
                {
                    Negate = false,
                    Groups = new List<List<PdTestRecord>>
                    {
                        new List<PdTestRecord> { new PdTestRecord { Field = "blackThreadWorld", Type = 0, BoolVal = false } },
                    },
                },
            };

            var stripped = TerrainCacheBuilder.StripBossDefeatGateConds(conds, out bool hadGate);
            Assert.True(hadGate);
            Assert.NotNull(stripped);
            Assert.Single(stripped!);
            Assert.Equal("blackThreadWorld", stripped[0].Groups[0][0].Field);

            // Also handles DeactivatePlayerDataTest negated form: !(defeated == false)
            var negConds = new List<ConditionRecord>
            {
                new ConditionRecord
                {
                    Negate = true,
                    Groups = new List<List<PdTestRecord>>
                    {
                        new List<PdTestRecord> { new PdTestRecord { Field = "defeatedBoneFlyerGiantGolemScene", Type = 0, BoolVal = false } },
                    },
                },
            };
            var negStripped = TerrainCacheBuilder.StripBossDefeatGateConds(negConds, out bool hadNegGate);
            Assert.True(hadNegGate);
            Assert.Null(negStripped);
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_FishingAndWishAudit_ValidLuresNoJunkNoSentinels()
        {
            string? gameDir = VanillaBenchAuditTests.FindLocalGameDir();
            Assert.NotNull(gameDir);

            string indexPath = Path.Combine(gameDir!, "BepInEx", "plugins", "SilksongCollectibleMap", "data", "terrain_index.json");
            var index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(indexPath));
            Assert.NotNull(index);
            Assert.True(index!.SchemaVersion >= 16, $"Expected schema >= 16, got {index.SchemaVersion}");

            var allSpots = index.Rooms
                .Where(r => r.FishingSpots != null)
                .SelectMany(r => r.FishingSpots)
                .ToList();

            Assert.True(allSpots.Count >= 200, $"Expected >= 200 fishing spots, got {allSpots.Count}");

            int lavaCount = 0;
            int lifebloodCount = 0;
            foreach (var spot in allSpots)
            {
                Assert.InRange(spot.RequiredLureType, -1, 2);
                if (spot.RequiredLureType == 1) lavaCount++;
                if (spot.RequiredLureType == 2) lifebloodCount++;

                bool hasData = (spot.Catches != null && spot.Catches.Count > 0) || spot.PersistentTrack != null;
                Assert.True(hasData, "Fishing spot must have non-empty catches or persistent track.");

                if (spot.Catches != null)
                {
                    foreach (var c in spot.Catches)
                    {
                        Assert.False(string.IsNullOrWhiteSpace(c.ItemName));
                        Assert.DoesNotContain("No Reelbugs", c.ItemName, StringComparison.OrdinalIgnoreCase);
                        Assert.False(
                            c.ItemName.StartsWith("Junk", StringComparison.OrdinalIgnoreCase),
                            $"Junk entry leaked into fishing catches: {c.ItemName}");
                    }
                }
            }

            // Guard against Reelbug.LureTypes off-by-one regressions (1=Lava, 2=Lifeblood)
            Assert.True(lavaCount >= 20, $"Expected >= 20 Lava lure spots, got {lavaCount}");
            Assert.True(lifebloodCount >= 20, $"Expected >= 20 Lifeblood lure spots, got {lifebloodCount}");

            int wishRoomCount = index.Rooms.Count(r => r.WishSources != null && r.WishSources.Count > 0);
            int wishSourceCount = index.Rooms
                .Where(r => r.WishSources != null)
                .Sum(r => r.WishSources.Count);
            Assert.True(wishRoomCount >= 300, $"Expected >= 300 wish rooms, got {wishRoomCount}");
            Assert.True(wishSourceCount >= 1000, $"Expected >= 1000 wish sources, got {wishSourceCount}");

            // #28 authoritative vanilla MapZone coloring regression checks
            var byScene = index.Rooms.ToDictionary(r => r.SceneLower, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Deep Docks", byScene["bellway_02"].En);
            Assert.Equal("Deep Docks", byScene["bone_east_01"].En);
            Assert.Equal("Far Fields", byScene["dock_03b"].En);
            Assert.Equal("Underworks", byScene["library_11"].En);
            Assert.Equal("Bilewater", byScene["dust_09"].En);
            Assert.Equal("Grand Gate", byScene["shellwood_11b"].En);

            // #29 full wish-target extraction regression checks
            int shellFlowerRooms = index.Rooms.Count(r =>
                r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Shell Flower", StringComparison.OrdinalIgnoreCase)));
            Assert.Equal(6, shellFlowerRooms);

            var rockRollerRooms = index.Rooms
                .Where(r => r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Rock Rollers", StringComparison.OrdinalIgnoreCase)))
                .Select(r => r.SceneLower)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Assert.Equal(ExpectedRockRollerRooms, rockRollerRooms);
            Assert.Contains(byScene["bone_04"].WishSources!, w => w.Key == "Rock Rollers" && w.Track != null && w.Conds != null && w.Conds.Count > 0);

            Assert.Contains(byScene["bone_15"].WishSources!, w => string.Equals(w.Key, "Skull King Fragment", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(byScene["bone_east_08"].WishSources!, w => string.Equals(w.Key, "Beastfly Remains", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(index.Rooms, r => r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Pilgrim Rags", StringComparison.OrdinalIgnoreCase)));
            Assert.Contains(index.Rooms, r => r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Crow Feathers", StringComparison.OrdinalIgnoreCase)));
            Assert.Contains(index.Rooms, r => r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Fine Pins", StringComparison.OrdinalIgnoreCase)));
            Assert.Contains(index.Rooms, r => r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Roach Killing", StringComparison.OrdinalIgnoreCase)));
            Assert.Contains(index.Rooms, r => r.WishSources != null && r.WishSources.Any(w => string.Equals(w.Key, "Song Pilgrim Cloaks", StringComparison.OrdinalIgnoreCase)));
        }
    }
}
