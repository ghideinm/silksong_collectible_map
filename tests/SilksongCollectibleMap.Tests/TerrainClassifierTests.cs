using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Xunit;
using Xunit.Abstractions;

namespace SilksongCollectibleMap.Tests
{
    public sealed class TerrainClassifierTests
    {
        private readonly ITestOutputHelper _output;

        public TerrainClassifierTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Theory]
        // Wall patches, non-sliders, battle gates, fast-travel props -> Ignore
        [InlineData("terrain collider non slider (13)", "terrain collider non slider (13)", false, 9.1f, 4.0f, 0.8f, "Ignore")]
        [InlineData("Terrain Saver (3)", "Terrain Saver (3)", false, 21.8f, 8.0f, 0.6f, "Ignore")]
        [InlineData("Battle Gate Ant", "Battle Scene/Gates/Battle Gate Ant", false, 1.5f, 8.0f, 0.9f, "Ignore")]
        [InlineData("terrain collider (3)", "terrain collider (3)", false, 1.7f, 8.8f, 0.5f, "Ignore")]
        [InlineData("terrain collider (4)", "terrain collider (4)", false, 6.7f, 4.2f, 0.1f, "Ignore")]
        // Breakable walls & one-way walls -> BreakableWall
        [InlineData("Breakable Wall_Silhouette", "Breakable Wall_Silhouette", false, 2.9f, 4.8f, 0.7f, "BreakableWall")]
        [InlineData("Wall", "One Way Wall/Wall", false, 2.0f, 6.0f, 0.8f, "BreakableWall")]
        [InlineData("Secret", "Secret/Collapser", true, 2.0f, 5.0f, 0.6f, "BreakableWall")]
        // Gates & doors -> Gate
        [InlineData("Terrain Collider", "Shellwood_large_gates (1)/Gate Parent/Gate/Terrain Collider", false, 2.0f, 8.2f, 0.8f, "Gate")]
        [InlineData("tinker lite (2)", "Grey Door/tinker lite (2)", false, 1.0f, 4.8f, 0.9f, "Gate")]
        // Real platforms & metal grates -> Platform
        [InlineData("terrain collider", "dock_metal_grate_floor_set (4)/terrain collider", false, 12.8f, 1.2f, 0.9f, "Platform")]
        [InlineData("plat_lift_01 (3)", "plat_lift_01 (3)", false, 2.4f, 0.8f, 0.9f, "Platform")]
        [InlineData("Platform", "dock_pipe_trapdoor (2)/Platform", false, 4.1f, 0.7f, 0.9f, "Platform")]
        public void ClassifyLayer8BoxCollider_SeparatesWallsBarriersAndPlatforms(
            string goName,
            string fullPath,
            bool hasBreakable,
            float width,
            float height,
            float airFraction,
            string expected)
        {
            Assert.Equal(expected, TerrainCacheBuilder.ClassifyLayer8BoxCollider(goName, fullPath, hasBreakable, width, height, airFraction).ToString());
        }

        [Fact]
        public void IsBarrierCleared_HidesBrokenOrDeactivatedBarriers()
        {
            var brokenBarrier = new DynamicBarrierRecord
            {
                Kind = "breakable",
                Tracked = true,
                Track = new TrackRecord { Kind = "pBool", Scene = "Dock_03", Id = "Breakable Wall_Silhouette" },
            };
            Assert.True(GameStateTracker.IsBarrierCleared(brokenBarrier, _ => true, _ => true));
            Assert.False(GameStateTracker.IsBarrierCleared(brokenBarrier, _ => false, _ => true));

            var condGate = new DynamicBarrierRecord
            {
                Kind = "gate",
                Tracked = true,
                Conds = new List<ConditionRecord> { new ConditionRecord { Negate = true } },
            };
            Assert.True(GameStateTracker.IsBarrierCleared(condGate, _ => false, _ => false));
            Assert.False(GameStateTracker.IsBarrierCleared(condGate, _ => false, _ => true));

            var untrackedGate = new DynamicBarrierRecord { Kind = "gate", Tracked = false };
            Assert.False(GameStateTracker.IsBarrierCleared(untrackedGate, _ => false, _ => true));
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_DynamicBarriersAudit_HasHighBreakableCoverage()
        {
            string? gameDir = VanillaBenchAuditTests.FindLocalGameDir();
            Assert.NotNull(gameDir);

            string indexPath = Path.Combine(gameDir!, "BepInEx", "plugins", "SilksongCollectibleMap", "data", "terrain_index.json");
            var index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(indexPath));
            Assert.NotNull(index);

            var allBarriers = index!.Rooms
                .Where(r => r.Barriers != null)
                .SelectMany(r => r.Barriers!)
                .ToList();
            var breakables = allBarriers.Where(b => b.Kind == "breakable").ToList();
            var gates = allBarriers.Where(b => b.Kind == "gate").ToList();

            int bwTracked = breakables.Count(b => b.Tracked);
            int gateTracked = gates.Count(b => b.Tracked);

            Assert.True(breakables.Count >= 150, $"Expected >= 150 breakable walls, found {breakables.Count}");
            Assert.True(bwTracked >= breakables.Count * 0.85, $"Expected >= 85% breakable wall tracking, got {bwTracked}/{breakables.Count}");
            Assert.True(gates.Count >= 100, $"Expected >= 100 gates, found {gates.Count}");

            _output.WriteLine($"Barrier audit OK: breakable={bwTracked}/{breakables.Count} ({100.0 * bwTracked / Math.Max(1, breakables.Count):F1}%), gate={gateTracked}/{gates.Count} ({100.0 * gateTracked / Math.Max(1, gates.Count):F1}%).");
        }
    }
}
