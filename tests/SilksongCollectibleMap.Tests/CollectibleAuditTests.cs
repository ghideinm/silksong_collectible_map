using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Xunit;
using Xunit.Abstractions;

namespace SilksongCollectibleMap.Tests
{
    public sealed class CollectibleAuditTests
    {
        private readonly ITestOutputHelper _output;

        public CollectibleAuditTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Theory]
        // RosaryCacheString: final drop occurs at State == maxHits - 1 (no phantom air swing!)
        [InlineData("RosaryCacheString", 2, 2, 1)]
        [InlineData("RosaryCacheString", 2, 3, 2)]
        [InlineData("RosaryCacheString", 2, 1, 0)]
        // Non-string caches keep serialized hitStates.Count - 1
        [InlineData("RosaryCacheHanging", 1, -1, 0)]
        [InlineData("RosaryCacheHanging", 3, -1, 2)]
        [InlineData("RosaryCache", 3, -1, 2)]
        [InlineData("RosaryCacheShrine", 3, -1, 2)]
        [InlineData("RosaryCacheHanging", 0, -1, 0)]
        public void ComputeRosaryCacheDoneVal_FixesStringOffByOne(string cls, int serializedStates, int maxHits, int expected)
        {
            Assert.Equal(expected, TerrainCacheBuilder.ComputeRosaryCacheDoneVal(cls, serializedStates, maxHits));
        }

        [Theory]
        // Passive world currency/caches/FSM chests disabled with zero conditions MUST be skipped
        [InlineData("GeoControl", false, 0, true)]
        [InlineData("GeoRock", false, 0, true)]
        [InlineData("BreakableHolder", false, 0, true)]
        [InlineData("RosaryCacheString", false, 0, true)]
        [InlineData("RosaryCacheHanging", false, 0, true)]
        [InlineData("PlayMakerFSM", false, 0, true)]
        // Active or conditional passive objects MUST be kept
        [InlineData("GeoControl", true, 0, false)]
        [InlineData("GeoControl", false, 1, false)]
        [InlineData("PlayMakerFSM", false, 1, false)]
        // Spawned reward classes (boss/arena/deposit/shrine) MUST be kept even when editor-disabled
        [InlineData("CollectableItemPickup", false, 0, false)]
        [InlineData("SavedItemTrackerMarker", false, 0, false)]
        [InlineData("TreasureTrackerItemProxy", false, 0, false)]
        [InlineData("PersistentEnemyItemDrop", false, 0, false)]
        public void ShouldSkipDisabledCollectible_MatchesAuditPolicy(string cls, bool selfActive, int condCount, bool expectedSkip)
        {
            Assert.Equal(expectedSkip, TerrainCacheBuilder.ShouldSkipDisabledCollectible(cls, selfActive, condCount));
        }

        [Fact]
        public void CountMultiBoolProgress_ReportsPartialAndCompleteCounts()
        {
            var ids = new[] { "Geo Small Persistent", "Geo Small Persistent (1)", "Geo Small Persistent (2)" };
            var snap = new Dictionary<(string, string), bool>
            {
                [("chapel_wanderer", "geo small persistent")] = true,
                [("chapel_wanderer", "geo small persistent (2)")] = true,
            };

            GameStateTracker.CountMultiBoolProgress(ids, "Chapel_Wanderer", snap, out int got, out int tot);
            Assert.Equal(2, got);
            Assert.Equal(3, tot);
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_CollectibleAudit_NoDeadGhostBeads_AndStringThresholdsValid()
        {
            string? gameDir = VanillaBenchAuditTests.FindLocalGameDir();
            Assert.NotNull(gameDir);

            string indexPath = Path.Combine(gameDir!, "BepInEx", "plugins", "SilksongCollectibleMap", "data", "terrain_index.json");
            var index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(indexPath));
            Assert.NotNull(index);
            Assert.True(index!.SchemaVersion >= 13, $"Expected schema >= 13, got {index.SchemaVersion}");

            // 1. Chapel_Wanderer dead ghost bead "Geo Small Persistent (1)" MUST be excluded!
            var wandererCluster = index.Items
                .Where(it => string.Equals(it.RawScene, "Chapel_Wanderer", StringComparison.OrdinalIgnoreCase)
                    && it.Track?.Kind == "pBoolAll"
                    && it.Track.Ids != null
                    && it.Track.Ids.Contains("Geo Small Persistent"))
                .ToList();
            Assert.Single(wandererCluster);
            var ids = wandererCluster[0].Track.Ids;
            Assert.DoesNotContain("Geo Small Persistent (1)", ids);
            Assert.Equal(2, ids.Count);

            // 2. All RosaryCacheString items MUST have doneVal in [0, 2] (maxHits is 2 or 3 => doneVal is 1 or 2, never 3!)
            var stringItems = index.Items
                .Where(it => it.Cat == "rosary"
                    && it.Track?.Kind == "pInt"
                    && it.Track.Mode == "ge"
                    && (it.Go?.StartsWith("rosary_string_", StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
            Assert.True(stringItems.Count >= 100, $"Expected >= 100 rosary_string_* items, found {stringItems.Count}");
            foreach (var it in stringItems)
            {
                Assert.InRange(it.Track.DoneVal, 1, 2);
            }

            // Chapel_Wanderer specific regression check: small_half => doneVal 1, medium => doneVal 2
            var cwStrings = stringItems
                .Where(it => string.Equals(it.RawScene, "Chapel_Wanderer", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(it => it.Go, it => it.Track.DoneVal, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(1, cwStrings["rosary_string_small_half (1)"]);
            Assert.Equal(1, cwStrings["rosary_string_small_half (4)"]);
            Assert.Equal(1, cwStrings["rosary_string_small_half (5)"]);
            Assert.Equal(2, cwStrings["rosary_string_medium"]);

            // 3. Regression guard: legitimate editor-disabled boss/arena/deposit rewards remain extracted!
            Assert.Contains(index.Items, it => string.Equals(it.RawScene, "Coral_32", StringComparison.OrdinalIgnoreCase) && it.Name.Contains("Tool Metal", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(index.Items, it => string.Equals(it.RawScene, "Library_05", StringComparison.OrdinalIgnoreCase) && it.Name.Contains("Heart Piece", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(index.Items, it => string.Equals(it.RawScene, "Slab_17", StringComparison.OrdinalIgnoreCase) && it.Name.Contains("Heart Piece", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(index.Items, it => string.Equals(it.RawScene, "Under_18", StringComparison.OrdinalIgnoreCase) && it.Name.Contains("hasHarpoonDash", StringComparison.OrdinalIgnoreCase));

            _output.WriteLine($"Collectible audit OK: schema={index.SchemaVersion}, items={index.Items.Count}, rosaryStrings={stringItems.Count}, chapelWandererCluster={ids.Count} beads.");
        }
    }
}
