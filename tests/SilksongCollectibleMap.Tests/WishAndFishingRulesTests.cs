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

        [LocalGameBenchAuditFact]
        public void LocalInstall_FishingAndWishAudit_ValidLuresNoJunkNoSentinels()
        {
            string? gameDir = VanillaBenchAuditTests.FindLocalGameDir();
            Assert.NotNull(gameDir);

            string indexPath = Path.Combine(gameDir!, "BepInEx", "plugins", "SilksongCollectibleMap", "data", "terrain_index.json");
            var index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(indexPath));
            Assert.NotNull(index);
            Assert.True(index!.SchemaVersion >= 15, $"Expected schema >= 15, got {index.SchemaVersion}");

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
            Assert.True(wishSourceCount >= 900, $"Expected >= 900 wish sources, got {wishSourceCount}");
        }
    }
}
