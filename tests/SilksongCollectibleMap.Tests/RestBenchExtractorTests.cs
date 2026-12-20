using System.Collections.Generic;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class RestBenchExtractorTests
    {
        [Theory]
        // dust_11 (Silkeater servant)
        [InlineData("RestBench", "NPC Control", "Regular", "Steel Soul States")]
        [InlineData("RestBench (1)", "Steel Soul", "Steel Soul States")]
        // bay_01 (Pharloom Bay shop bench)
        [InlineData("RestBench", "square regular", "pre", "pirate states")]
        [InlineData("RestBench", "square regular after", "post", "pirate states")]
        // Other multi-state real benches (self active under state-controller parent)
        [InlineData("RestBench", "Shrine Active", "States")]
        [InlineData("RestBench", "Act 2", "World States")]
        public void ShouldIncludeRestBench_IncludesStateControlledActiveSelfBenches(params string[] hierarchy)
        {
            Assert.True(TerrainCacheBuilder.ShouldIncludeRestBench(
                worldActive: false,
                selfActive: true,
                ancestorAndSelfNames: hierarchy));
        }

        private static readonly string[] TravelBoatHierarchy = { "RestBench_Boat", "travel", "states" };
        private static readonly string[] TrapBenchHierarchy = { "TrapBench" };

        [Fact]
        public void ShouldIncludeRestBench_AlwaysIncludesWorldActiveBench()
        {
            Assert.True(TerrainCacheBuilder.ShouldIncludeRestBench(
                worldActive: true,
                selfActive: true,
                ancestorAndSelfNames: TravelBoatHierarchy));

            Assert.True(TerrainCacheBuilder.ShouldIncludeRestBench(
                worldActive: true,
                selfActive: false,
                ancestorAndSelfNames: TrapBenchHierarchy));
        }

        [Theory]
        // bone_east_18b / bone_east_26
        [InlineData(false, "TrapBench")]
        [InlineData(true, "TrapBench")]
        // bonetown_boss
        [InlineData(false, "Fake Bench", "Skull King Encounter - deprecated?")]
        [InlineData(true, "Fake Bench", "Skull King Encounter - deprecated?")]
        [InlineData(true, "RestBench", "Skull King Encounter - DEPRECATED?")]
        // bay_01 / bay_island_pillars / bay_open_sea / bay_treasure_island
        [InlineData(true, "RestBench_Boat", "travel", "states")]
        [InlineData(true, "RestBench_Boat", "Sink", "states")]
        [InlineData(false, "RestBench_Boat", "Sink", "states")]
        // dust_maze_09_entrance / song_01b (m_IsActive == false on bench itself)
        [InlineData(false, "RestBench")]
        [InlineData(false, "RestBench", "GameObject (3)")]
        // Case-insensitive keyword checks
        [InlineData(true, "RestBench", "TRAP_PARENT")]
        [InlineData(true, "RestBench", "FaKe_Parent")]
        [InlineData(true, "RestBench", "TrAvEl_Mode")]
        [InlineData(true, "RestBench", "SINK_State")]
        public void ShouldIncludeRestBench_ExcludesFalseOrInactiveSelfBenches(bool selfActive, params string[] hierarchy)
        {
            Assert.False(TerrainCacheBuilder.ShouldIncludeRestBench(
                worldActive: false,
                selfActive: selfActive,
                ancestorAndSelfNames: hierarchy));
        }

        [Fact]
        public void DeduplicateBenches_CollapsesReportedMultiStatePairs()
        {
            // bay_01: exact duplicate at (103.2, 9.8)
            var bay = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 103.2f, Y = 9.8f, WorldActive = false },
                new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 103.2f, Y = 9.8f, WorldActive = false },
            };
            Assert.Single(TerrainCacheBuilder.DeduplicateBenches(bay));

            // dust_11: (111.0, 2.8) vs (110.0, 2.8) -> dist = 1.0 (< 4.0)
            var dust = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 111.0f, Y = 2.8f, WorldActive = false },
                new TerrainCacheBuilder.BenchData { Name = "RestBench (1)", X = 110.0f, Y = 2.8f, WorldActive = false },
            };
            var dustResult = TerrainCacheBuilder.DeduplicateBenches(dust);
            Assert.Single(dustResult);
            Assert.Equal("RestBench", dustResult[0].Name);

            // bone_12: (18.6, 3.5) vs (15.8, 3.5) -> dist = 2.8 (< 4.0)
            var bone = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 18.6f, Y = 3.5f, WorldActive = false },
                new TerrainCacheBuilder.BenchData { Name = "RestBench (1)", X = 15.8f, Y = 3.5f, WorldActive = false },
            };
            Assert.Single(TerrainCacheBuilder.DeduplicateBenches(bone));
        }

        [Fact]
        public void DeduplicateBenches_PrefersWorldActiveRegardlessOfOrder()
        {
            var inactiveFirst = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData { Name = "InactiveBench", X = 50.0f, Y = 10.0f, WorldActive = false },
                new TerrainCacheBuilder.BenchData { Name = "ActiveBench", X = 51.0f, Y = 10.0f, WorldActive = true },
            };
            var resultInactiveFirst = TerrainCacheBuilder.DeduplicateBenches(inactiveFirst);
            Assert.Single(resultInactiveFirst);
            Assert.Equal("ActiveBench", resultInactiveFirst[0].Name);
            Assert.True(resultInactiveFirst[0].WorldActive);

            var activeFirst = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData { Name = "ActiveBench", X = 51.0f, Y = 10.0f, WorldActive = true },
                new TerrainCacheBuilder.BenchData { Name = "InactiveBench", X = 50.0f, Y = 10.0f, WorldActive = false },
            };
            var resultActiveFirst = TerrainCacheBuilder.DeduplicateBenches(activeFirst);
            Assert.Single(resultActiveFirst);
            Assert.Equal("ActiveBench", resultActiveFirst[0].Name);
            Assert.True(resultActiveFirst[0].WorldActive);
        }

        [Fact]
        public void DeduplicateBenches_KeepsDistinctBenchesAtOrBeyondThreshold()
        {
            var benches = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData { Name = "BenchA", X = 10.0f, Y = 2.0f, WorldActive = true },
                new TerrainCacheBuilder.BenchData { Name = "BenchB", X = 14.0f, Y = 2.0f, WorldActive = false },
                new TerrainCacheBuilder.BenchData { Name = "BenchC", X = 30.0f, Y = 2.0f, WorldActive = false },
            };
            var result = TerrainCacheBuilder.DeduplicateBenches(benches);
            Assert.Equal(3, result.Count);
        }

        [Fact]
        public void DeduplicateBenches_HandlesEmptyInput()
        {
            Assert.Empty(TerrainCacheBuilder.DeduplicateBenches(new List<TerrainCacheBuilder.BenchData>()));
        }

        [Fact]
        public void CurrentSchemaVersion_IsBumpedTo11()
        {
            Assert.Equal(11, TerrainCacheBuilder.CurrentSchemaVersion);
        }

        private static ConditionRecord MakeCaravanLocCond(int numType, int loc) => new ConditionRecord
        {
            Negate = false,
            Groups = new List<List<PdTestRecord>>
            {
                new List<PdTestRecord>
                {
                    new PdTestRecord { Field = "CaravanTroupeLocation", Type = 3, NumType = numType, IntVal = loc },
                },
            },
        };

        [Fact]
        public void DeduplicateBenches_PreservesSamePositionBenchesWithDifferentConditions()
        {
            var benches = new List<TerrainCacheBuilder.BenchData>
            {
                new TerrainCacheBuilder.BenchData
                {
                    Name = "RestBench_Normal",
                    X = 25.0f,
                    Y = 15.0f,
                    WorldActive = false,
                    Conds = new List<ConditionRecord> { MakeCaravanLocCond(0, 0) },
                },
                new TerrainCacheBuilder.BenchData
                {
                    Name = "RestBench_BlackThread",
                    X = 25.5f,
                    Y = 15.1f,
                    WorldActive = false,
                    Conds = new List<ConditionRecord> { MakeCaravanLocCond(0, 1) },
                },
            };

            var result = TerrainCacheBuilder.DeduplicateBenches(benches);
            Assert.Equal(2, result.Count);
        }

        [Fact]
        public void MergeAdditiveSubSceneBenches_MergesGreymoorAndAqueductWithStageConditions()
        {
            var rooms = new Dictionary<string, TerrainCacheBuilder.ExtractedRoom>(System.StringComparer.Ordinal)
            {
                ["greymoor_08"] = new TerrainCacheBuilder.ExtractedRoom
                {
                    SceneKey = "greymoor_08",
                    HasTilemap = true,
                    AdditiveLinks = new List<TerrainCacheBuilder.AdditiveSubSceneLink>
                    {
                        new TerrainCacheBuilder.AdditiveSubSceneLink
                        {
                            TargetSceneLower = "greymoor_08_caravan",
                            Conds = new List<ConditionRecord> { MakeCaravanLocCond(0, 1) },
                        },
                    },
                },
                ["greymoor_08_caravan"] = new TerrainCacheBuilder.ExtractedRoom
                {
                    SceneKey = "greymoor_08_caravan",
                    HasTilemap = false,
                    Benches = new List<TerrainCacheBuilder.BenchData>
                    {
                        new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 43.94f, Y = 4.21f, WorldActive = true },
                    },
                },
                ["aqueduct_05"] = new TerrainCacheBuilder.ExtractedRoom
                {
                    SceneKey = "aqueduct_05",
                    HasTilemap = true,
                    // Aqueduct_05 loaders are FSM-driven: SceneAdditiveLoadConditional.tests is empty.
                    AdditiveLinks = new List<TerrainCacheBuilder.AdditiveSubSceneLink>
                    {
                        new TerrainCacheBuilder.AdditiveSubSceneLink { TargetSceneLower = "aqueduct_05_pre", Conds = new List<ConditionRecord>() },
                        new TerrainCacheBuilder.AdditiveSubSceneLink { TargetSceneLower = "aqueduct_05_caravan", Conds = new List<ConditionRecord>() },
                    },
                },
                ["aqueduct_05_pre"] = new TerrainCacheBuilder.ExtractedRoom
                {
                    SceneKey = "aqueduct_05_pre",
                    HasTilemap = false,
                    Benches = new List<TerrainCacheBuilder.BenchData>
                    {
                        new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 106.60f, Y = 8.34f, WorldActive = true },
                    },
                },
                ["aqueduct_05_caravan"] = new TerrainCacheBuilder.ExtractedRoom
                {
                    SceneKey = "aqueduct_05_caravan",
                    HasTilemap = false,
                    Benches = new List<TerrainCacheBuilder.BenchData>
                    {
                        new TerrainCacheBuilder.BenchData { Name = "RestBench", X = 115.29f, Y = 9.13f, WorldActive = true },
                    },
                },
            };

            var validScenes = new HashSet<string>(System.StringComparer.Ordinal) { "greymoor_08", "aqueduct_05" };
            var vanillaPins = new List<TerrainCacheBuilder.VanillaBenchPinCond>
            {
                MakeVanillaPin("aqueduct_05", "bench pin pre", DeactivateGroups(("CaravanTroupeLocation", 0, 3))),
                MakeVanillaPin("aqueduct_05", "bench pin caravan (1)", DeactivateGroups(("CaravanTroupeLocation", 1, 3))),
            };
            TerrainCacheBuilder.MergeAdditiveSubSceneBenches(rooms, validScenes, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), vanillaPins);

            Assert.Single(rooms["greymoor_08"].Benches);
            var gmBench = rooms["greymoor_08"].Benches[0];
            Assert.False(GameStateTracker.EvaluateConditionRecords(gmBench.Conds, _ => 0));
            Assert.True(GameStateTracker.EvaluateConditionRecords(gmBench.Conds, _ => 1));
            Assert.False(GameStateTracker.EvaluateConditionRecords(gmBench.Conds, _ => 2));

            Assert.Equal(2, rooms["aqueduct_05"].Benches.Count);
            var preBench = rooms["aqueduct_05"].Benches.Find(b => b.X < 110f);
            var carBench = rooms["aqueduct_05"].Benches.Find(b => b.X >= 110f);
            Assert.True(GameStateTracker.EvaluateConditionRecords(preBench.Conds, _ => 0));
            Assert.True(GameStateTracker.EvaluateConditionRecords(preBench.Conds, _ => 2));
            Assert.False(GameStateTracker.EvaluateConditionRecords(preBench.Conds, _ => 3));
            Assert.False(GameStateTracker.EvaluateConditionRecords(carBench.Conds, _ => 2));
            Assert.True(GameStateTracker.EvaluateConditionRecords(carBench.Conds, _ => 3));
        }

        private static List<List<PdTestRecord>> DeactivateGroups(params (string Field, int NumType, int IntVal)[] intTests)
        {
            var groups = new List<List<PdTestRecord>>();
            foreach (var t in intTests)
                groups.Add(new List<PdTestRecord> { new PdTestRecord { Field = t.Field, Type = 3, NumType = t.NumType, IntVal = t.IntVal } });
            // Vanilla Bench Pins always add a "hasPinBench == false" ownership group; it must be ignored.
            groups.Add(new List<PdTestRecord> { new PdTestRecord { Field = "hasPinBench", Type = 0, NumType = 1, BoolVal = false } });
            return groups;
        }

        private static TerrainCacheBuilder.VanillaBenchPinCond MakeVanillaPin(string parent, string pinName, List<List<PdTestRecord>> deactivateGroups) =>
            new TerrainCacheBuilder.VanillaBenchPinCond
            {
                ParentLower = parent,
                PinNameLower = pinName,
                Conds = TerrainCacheBuilder.ConvertDeactivateTestToActiveConds(deactivateGroups),
            };

        [Fact]
        public void ConvertDeactivateTestToActiveConds_DropsOwnershipGroupAndInvertsStageTest()
        {
            var conds = TerrainCacheBuilder.ConvertDeactivateTestToActiveConds(DeactivateGroups(("CaravanTroupeLocation", 1, 2)));
            Assert.NotNull(conds);
            Assert.Single(conds!);
            Assert.True(conds![0].Negate);
            Assert.Single(conds[0].Groups);
            // Pin is deactivated while CaravanTroupeLocation != 2 -> visible only at stage 2.
            for (int stage = 0; stage <= 3; stage++)
                Assert.Equal(stage == 2, GameStateTracker.EvaluateConditionRecords(conds, f => f == "CaravanTroupeLocation" ? stage : (object)true));
        }

        [Fact]
        public void ConvertDeactivateTestToActiveConds_ReturnsNullWhenOnlyOwnershipGroupsRemain()
        {
            var onlyOwnership = new List<List<PdTestRecord>>
            {
                new List<PdTestRecord> { new PdTestRecord { Field = "hasPinBench", Type = 0, BoolVal = false } },
            };
            Assert.Null(TerrainCacheBuilder.ConvertDeactivateTestToActiveConds(onlyOwnership));
            Assert.Null(TerrainCacheBuilder.ConvertDeactivateTestToActiveConds(null!));
        }

        [Fact]
        public void ResolveVanillaPinCondsForAdditiveScene_MatchesSuffixTokenUnambiguouslyWithinHostRoom()
        {
            var pins = new List<TerrainCacheBuilder.VanillaBenchPinCond>
            {
                MakeVanillaPin("aqueduct_05", "bench pin pre", DeactivateGroups(("CaravanTroupeLocation", 0, 3))),
                MakeVanillaPin("aqueduct_05", "bench pin caravan (1)", DeactivateGroups(("CaravanTroupeLocation", 1, 3))),
                MakeVanillaPin("greymoor_08", "bench pin caravan", DeactivateGroups(("CaravanTroupeLocation", 1, 1))),
            };

            var pre = TerrainCacheBuilder.ResolveVanillaPinCondsForAdditiveScene("aqueduct_05", "aqueduct_05_pre", pins);
            var car = TerrainCacheBuilder.ResolveVanillaPinCondsForAdditiveScene("aqueduct_05", "aqueduct_05_caravan", pins);
            Assert.NotNull(pre);
            Assert.NotNull(car);
            Assert.True(GameStateTracker.EvaluateConditionRecords(pre, _ => 1));
            Assert.False(GameStateTracker.EvaluateConditionRecords(pre, _ => 3));
            Assert.False(GameStateTracker.EvaluateConditionRecords(car, _ => 1));
            Assert.True(GameStateTracker.EvaluateConditionRecords(car, _ => 3));

            // No matching pin for festival, wrong host prefix, or missing data -> null (no guessing).
            Assert.Null(TerrainCacheBuilder.ResolveVanillaPinCondsForAdditiveScene("aqueduct_05", "aqueduct_05_festival", pins));
            Assert.Null(TerrainCacheBuilder.ResolveVanillaPinCondsForAdditiveScene("aqueduct_05", "greymoor_08_caravan", pins));
            Assert.Null(TerrainCacheBuilder.ResolveVanillaPinCondsForAdditiveScene("aqueduct_05", "aqueduct_05_pre", null!));

            // Ambiguous: two caravan pins in the same host -> null.
            pins.Add(MakeVanillaPin("aqueduct_05", "bench pin caravan (2)", DeactivateGroups(("CaravanTroupeLocation", 1, 2))));
            Assert.Null(TerrainCacheBuilder.ResolveVanillaPinCondsForAdditiveScene("aqueduct_05", "aqueduct_05_caravan", pins));
        }

        [Theory]
        [InlineData(0, true, false, false, true, false)]
        [InlineData(1, false, true, false, true, false)]
        [InlineData(2, false, false, true, true, false)]
        [InlineData(3, false, false, false, false, true)]
        public void EvaluateConditionRecords_CaravanBenchStagesSwitchAccurately(
            int stage,
            bool expectBone10,
            bool expectGreymoor08,
            bool expectCoralJudge,
            bool expectAqueductPre,
            bool expectAqueductCaravan)
        {
            object ReadField(string field) => field == "CaravanTroupeLocation" ? stage : 0;

            Assert.Equal(expectBone10, GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { MakeCaravanLocCond(0, 0) }, ReadField));
            Assert.Equal(expectGreymoor08, GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { MakeCaravanLocCond(0, 1) }, ReadField));
            Assert.Equal(expectCoralJudge, GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { MakeCaravanLocCond(0, 2) }, ReadField));
            Assert.Equal(expectAqueductPre, GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { MakeCaravanLocCond(1, 3) }, ReadField));
            Assert.Equal(expectAqueductCaravan, GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { MakeCaravanLocCond(0, 3) }, ReadField));
        }
    }
}
