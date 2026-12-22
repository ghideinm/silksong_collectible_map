using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Newtonsoft.Json;
using Xunit;
using Xunit.Abstractions;

namespace SilksongCollectibleMap.Tests
{
    internal sealed class LocalGameBenchAuditFactAttribute : FactAttribute
    {
        public LocalGameBenchAuditFactAttribute()
        {
            string? skipReason = VanillaBenchAuditTests.GetLocalAuditSkipReason();
            if (skipReason != null)
                Skip = skipReason;
        }
    }

    public sealed class VanillaBenchAuditTests
    {
        private readonly ITestOutputHelper _output;

        public VanillaBenchAuditTests(ITestOutputHelper output)
        {
            _output = output;
        }

        internal sealed class VanillaBenchPinRecord
        {
            public string ParentName = "";
            public string PinName = "";
            public List<(int NumType, int IntVal)> CaravanDeactivateRules = new List<(int, int)>();
        }

        internal static string? GetLocalAuditSkipReason()
        {
            string? gameDir = FindLocalGameDir();
            if (gameDir == null)
                return "Local Silksong installation not found (set SILKSONG_GAME_DIR to run).";

            string indexPath = Path.Combine(gameDir, "BepInEx", "plugins", "SilksongCollectibleMap", "data", "terrain_index.json");
            if (!File.Exists(indexPath))
                return $"Missing rebuilt terrain index: {indexPath}";

            try
            {
                var index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(indexPath));
                if (index == null)
                    return $"Unable to deserialize terrain index: {indexPath}";
                if (index.SchemaVersion < TerrainCacheBuilder.CurrentSchemaVersion)
                    return $"Terrain index schemaVersion={index.SchemaVersion} is older than required {TerrainCacheBuilder.CurrentSchemaVersion}.";
            }
            catch (Exception ex)
            {
                return $"Failed to inspect terrain index: {ex.Message}";
            }

            return null;
        }

        internal static string? ResolveVanillaBenchRoomKey(
            string parentSceneName,
            IReadOnlyDictionary<string, RoomRecord> roomsByScene)
        {
            if (string.IsNullOrWhiteSpace(parentSceneName) || roomsByScene == null)
                return null;

            string candidate = parentSceneName.Trim().ToLowerInvariant();
            while (candidate.Length > 0)
            {
                if (roomsByScene.ContainsKey(candidate))
                    return candidate;

                int idx = candidate.LastIndexOf('_');
                if (idx <= 0)
                    break;
                candidate = candidate.Substring(0, idx);
            }
            return null;
        }

        internal static bool IsRoomCoveredByBenchOrIndoorLink(
            string roomKey,
            IReadOnlyDictionary<string, RoomRecord> roomsByScene,
            ISet<string> indoorHostScenes)
        {
            if (roomsByScene.TryGetValue(roomKey, out var room) && room.Benches != null && room.Benches.Count > 0)
                return true;

            return indoorHostScenes.Contains(roomKey);
        }

        [Theory]
        [InlineData("Bone_10_left", "bone_10")]
        [InlineData("Abyss_03_bell_broken", "abyss_03")]
        [InlineData("Abyss_03_bell_fixed", "abyss_03")]
        [InlineData("Bay_Mansion_Interior_top", "bay_mansion_interior_top")]
        [InlineData("Dust_11_right", "dust_11")]
        [InlineData("Aqueduct_05", "aqueduct_05")]
        public void ResolveVanillaBenchRoomKey_PreservesExactRoomBeforeStrippingSuffix(string parentName, string expected)
        {
            var rooms = new Dictionary<string, RoomRecord>(StringComparer.OrdinalIgnoreCase)
            {
                ["bone_10"] = new RoomRecord { SceneLower = "bone_10" },
                ["abyss_03"] = new RoomRecord { SceneLower = "abyss_03" },
                ["bay_mansion_interior"] = new RoomRecord { SceneLower = "bay_mansion_interior" },
                ["bay_mansion_interior_top"] = new RoomRecord { SceneLower = "bay_mansion_interior_top" },
                ["dust_11"] = new RoomRecord { SceneLower = "dust_11" },
                ["aqueduct_05"] = new RoomRecord { SceneLower = "aqueduct_05" },
            };

            Assert.Equal(expected, ResolveVanillaBenchRoomKey(parentName, rooms));
        }

        [Fact]
        public void IsRoomCoveredByBenchOrIndoorLink_AcceptsDirectBenchOrIndoorProxyHost()
        {
            var rooms = new Dictionary<string, RoomRecord>(StringComparer.OrdinalIgnoreCase)
            {
                ["abyss_03"] = new RoomRecord { SceneLower = "abyss_03", Benches = new List<BenchRecord>() },
                ["aqueduct_05"] = new RoomRecord
                {
                    SceneLower = "aqueduct_05",
                    Benches = new List<BenchRecord> { new BenchRecord { Name = "RestBench" } },
                },
                ["empty_room"] = new RoomRecord { SceneLower = "empty_room", Benches = new List<BenchRecord>() },
            };
            var indoorHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "abyss_03" };

            Assert.True(IsRoomCoveredByBenchOrIndoorLink("abyss_03", rooms, indoorHosts));
            Assert.True(IsRoomCoveredByBenchOrIndoorLink("aqueduct_05", rooms, indoorHosts));
            Assert.False(IsRoomCoveredByBenchOrIndoorLink("empty_room", rooms, indoorHosts));
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_AllVanillaBenchPinsAreCoveredBySchemaV11Index()
        {
            var (index, roomsByScene, indoorHosts, vanillaPins) = LoadLocalAuditContext();
            Assert.True(vanillaPins.Count >= 90, $"Expected >= 90 vanilla Bench Pins, got {vanillaPins.Count}");

            var unmatched = new List<string>();
            var pinsByRoom = new Dictionary<string, List<VanillaBenchPinRecord>>(StringComparer.OrdinalIgnoreCase);
            int matched = 0;

            foreach (var pin in vanillaPins)
            {
                string? roomKey = ResolveVanillaBenchRoomKey(pin.ParentName, roomsByScene);
                if (roomKey != null && IsRoomCoveredByBenchOrIndoorLink(roomKey, roomsByScene, indoorHosts))
                {
                    matched++;
                    if (!pinsByRoom.TryGetValue(roomKey, out var list))
                    {
                        list = new List<VanillaBenchPinRecord>();
                        pinsByRoom[roomKey] = list;
                    }
                    list.Add(pin);
                }
                else
                {
                    unmatched.Add($"{pin.ParentName} ({pin.PinName}) -> resolved={roomKey ?? "<none>"}");
                }
            }

            _output.WriteLine($"Vanilla Bench Pin cross-audit: {matched}/{vanillaPins.Count} matched (schemaVersion={index.SchemaVersion}).");
            Assert.True(unmatched.Count == 0,
                $"Found {unmatched.Count} unmatched vanilla Bench Pins:\n  - " + string.Join("\n  - ", unmatched));

            // Multi-pin direct rooms must keep all distinct benches (e.g. aqueduct_05 Pre + Caravan).
            var aqueductPins = pinsByRoom["aqueduct_05"];
            Assert.True(aqueductPins.Count >= 2, $"Expected >= 2 vanilla Bench Pins in aqueduct_05, got {aqueductPins.Count}");
            Assert.True(roomsByScene["aqueduct_05"].Benches.Count >= aqueductPins.Count,
                $"Expected aqueduct_05 to have >= {aqueductPins.Count} extracted benches, got {roomsByScene["aqueduct_05"].Benches.Count}");

            // Every non-indoor room with multiple Caravan/Pre pins must satisfy per-room count parity.
            var countMismatches = new List<string>();
            foreach (var kv in pinsByRoom)
            {
                if (indoorHosts.Contains(kv.Key))
                    continue;

                int distinctCaravanStates = kv.Value.Count(p => p.CaravanDeactivateRules.Count > 0);
                if (distinctCaravanStates >= 2)
                {
                    int actual = roomsByScene[kv.Key].Benches.Count;
                    if (actual < distinctCaravanStates)
                        countMismatches.Add($"{kv.Key}: expected >= {distinctCaravanStates} benches, got {actual}");
                }
            }
            Assert.True(countMismatches.Count == 0, "Per-room Caravan bench count mismatches:\n  - " + string.Join("\n  - ", countMismatches));
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_CaravanBenchConditionsMatchVanillaMapPinsAcrossAllStages()
        {
            var (_, roomsByScene, _, vanillaPins) = LoadLocalAuditContext();
            var caravanPins = vanillaPins.Where(p => p.CaravanDeactivateRules.Count > 0).ToList();
            Assert.True(caravanPins.Count >= 5, $"Expected >= 5 Caravan/Pre Bench Pins, got {caravanPins.Count}");

            foreach (var pin in caravanPins)
            {
                string? roomKey = ResolveVanillaBenchRoomKey(pin.ParentName, roomsByScene);
                Assert.NotNull(roomKey);
                var benches = roomsByScene[roomKey!].Benches;
                Assert.NotEmpty(benches);

                // Vanilla visibility of this pin across caravan stages 0..3.
                var vanillaVector = new bool[4];
                for (int stage = 0; stage <= 3; stage++)
                    vanillaVector[stage] = !pin.CaravanDeactivateRules.Any(r => NativePinHelpers.EvaluateNumTest(stage, r.IntVal, r.NumType));

                // At least one extracted bench in that room must show/hide at exactly the same stages.
                bool anyBenchMatches = benches.Any(b =>
                {
                    for (int stage = 0; stage <= 3; stage++)
                    {
                        int s = stage;
                        object ReadField(string field) => field switch
                        {
                            "CaravanTroupeLocation" => s,
                            "blackThreadWorld" => false,
                            "defeatedLastJudge" => true,
                            "permadeathMode" => 0,
                            _ => 0,
                        };
                        if (GameStateTracker.EvaluateConditionRecords(b.Conds, ReadField) != vanillaVector[stage])
                            return false;
                    }
                    return true;
                });

                Assert.True(anyBenchMatches,
                    $"{pin.ParentName} ({pin.PinName}): no bench in {roomKey} matches vanilla stage visibility [{string.Join(",", vanillaVector)}]");
            }

            _output.WriteLine($"Caravan bench stage parity verified across stages 0..3 for {caravanPins.Count} vanilla Bench Pins.");
        }

        /// <summary>
        /// Enumerates every combination of values for the PlayerData fields referenced by the given conditions:
        /// bools take {false, true}; ints take every referenced value plus 0 and (max + 1).
        /// </summary>
        internal static List<Dictionary<string, object>> EnumerateFieldAssignments(IEnumerable<List<ConditionRecord>?> condSets)
        {
            var domains = new SortedDictionary<string, List<object>>(StringComparer.Ordinal);
            foreach (var conds in condSets)
            {
                if (conds == null) continue;
                foreach (var c in conds)
                {
                    if (c?.Groups == null) continue;
                    foreach (var g in c.Groups)
                    {
                        if (g == null) continue;
                        foreach (var t in g)
                        {
                            if (t == null || string.IsNullOrEmpty(t.Field)) continue;
                            if (!domains.TryGetValue(t.Field, out var dom))
                            {
                                dom = new List<object>();
                                domains[t.Field] = dom;
                            }
                            if (t.Type == 0)
                            {
                                if (!dom.Contains(false)) dom.Add(false);
                                if (!dom.Contains(true)) dom.Add(true);
                            }
                            else if (!dom.Contains(t.IntVal))
                            {
                                dom.Add(t.IntVal);
                            }
                        }
                    }
                }
            }

            foreach (var kv in domains)
            {
                var ints = kv.Value.OfType<int>().ToList();
                if (ints.Count == 0) continue;
                if (!kv.Value.Contains(0)) kv.Value.Add(0);
                int beyond = ints.Max() + 1;
                if (!kv.Value.Contains(beyond)) kv.Value.Add(beyond);
            }

            var result = new List<Dictionary<string, object>> { new Dictionary<string, object>(StringComparer.Ordinal) };
            foreach (var kv in domains)
            {
                var next = new List<Dictionary<string, object>>(result.Count * kv.Value.Count);
                foreach (var partial in result)
                {
                    foreach (var v in kv.Value)
                    {
                        var copy = new Dictionary<string, object>(partial, StringComparer.Ordinal) { [kv.Key] = v };
                        next.Add(copy);
                    }
                }
                result = next;
            }
            return result;
        }

        /// <summary>
        /// Checks invariants every conditional bench set must satisfy, returning human-readable violations:
        /// (1) each conditional bench is visible in at least one game state (no unsatisfiable / dead conditions);
        /// (2) benches at the same spot (&lt; 4 units apart) are never visible at the same time;
        /// (3) a same-spot group whose conditions depend on a single field always shows exactly one bench (complementary variants).
        /// </summary>
        internal static List<string> CheckConditionalBenchInvariants(string roomKey, IReadOnlyList<BenchRecord> benches)
        {
            var violations = new List<string>();
            if (benches == null || benches.Count == 0) return violations;

            object Read(Dictionary<string, object> a, string f) => a.TryGetValue(f, out var v) ? v : 0;

            foreach (var b in benches)
            {
                if (b.Conds == null || b.Conds.Count == 0) continue;
                var states = EnumerateFieldAssignments(new[] { b.Conds });
                if (!states.Any(s => GameStateTracker.EvaluateConditionRecords(b.Conds, f => Read(s, f))))
                    violations.Add($"{roomKey}: bench {b.Name} ({b.Lx},{b.Ly}) is never visible in any game state");
            }

            var visited = new bool[benches.Count];
            for (int i = 0; i < benches.Count; i++)
            {
                if (visited[i]) continue;
                var group = new List<BenchRecord> { benches[i] };
                visited[i] = true;
                for (int j = i + 1; j < benches.Count; j++)
                {
                    if (visited[j]) continue;
                    float dx = benches[j].Lx - benches[i].Lx;
                    float dy = benches[j].Ly - benches[i].Ly;
                    if (dx * dx + dy * dy < 16f)
                    {
                        group.Add(benches[j]);
                        visited[j] = true;
                    }
                }
                if (group.Count < 2) continue;

                var states = EnumerateFieldAssignments(group.Select(b => b.Conds));
                int distinctFields = states.Count > 0 ? states[0].Count : 0;
                foreach (var s in states)
                {
                    int visible = group.Count(b => GameStateTracker.EvaluateConditionRecords(b.Conds, f => Read(s, f)));
                    string stateText = string.Join(", ", s.Select(kv => $"{kv.Key}={kv.Value}"));
                    if (visible > 1)
                        violations.Add($"{roomKey}: {visible} overlapping benches near ({group[0].Lx},{group[0].Ly}) visible at once when {stateText}");
                    else if (visible == 0 && distinctFields == 1)
                        violations.Add($"{roomKey}: complementary benches near ({group[0].Lx},{group[0].Ly}) all hidden when {stateText}");
                }
            }
            return violations;
        }

        /// <summary>Reads all instance field and property names declared on PlayerData from the game's Assembly-CSharp.dll.</summary>
        internal static HashSet<string> ReadPlayerDataMemberNames(string assemblyCSharpPath)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            using var fs = File.OpenRead(assemblyCSharpPath);
            using var pe = new System.Reflection.PortableExecutable.PEReader(fs);
            var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            foreach (var th in md.TypeDefinitions)
            {
                var td = md.GetTypeDefinition(th);
                if (md.GetString(td.Name) != "PlayerData" || md.GetString(td.Namespace).Length != 0) continue;
                foreach (var fh in td.GetFields()) names.Add(md.GetString(md.GetFieldDefinition(fh).Name));
                foreach (var ph in td.GetProperties()) names.Add(md.GetString(md.GetPropertyDefinition(ph).Name));
            }
            return names;
        }

        private static BenchRecord MakeBench(string name, float lx, params ConditionRecord[] conds) =>
            new BenchRecord { Name = name, Lx = lx, Ly = 5f, Conds = conds.Length > 0 ? conds.ToList() : null };

        private static ConditionRecord BoolCond(string field, bool expected, bool negate = false) => new ConditionRecord
        {
            Negate = negate,
            Groups = new List<List<PdTestRecord>> { new List<PdTestRecord> { new PdTestRecord { Field = field, Type = 0, BoolVal = expected } } },
        };

        [Fact]
        public void CheckConditionalBenchInvariants_AcceptsComplementaryPairAndFlagsOverlapDeadAndGaps()
        {
            // Complementary pair (song_enclave style): exactly one visible in every state.
            var ok = new List<BenchRecord>
            {
                MakeBench("Normal", 38.8f, BoolCond("blackThreadWorld", true, negate: true)),
                MakeBench("BlackThread", 38.8f, BoolCond("blackThreadWorld", true)),
            };
            Assert.Empty(CheckConditionalBenchInvariants("ok_room", ok));

            // Overlap: both visible when the flag is true.
            var overlap = new List<BenchRecord>
            {
                MakeBench("A", 10f),
                MakeBench("B", 10.5f, BoolCond("someFlag", true)),
            };
            Assert.Contains(CheckConditionalBenchInvariants("overlap_room", overlap), v => v.Contains("overlapping"));

            // Gap: single-field pair where neither bench shows when flag is false.
            var gap = new List<BenchRecord>
            {
                MakeBench("A", 10f, BoolCond("someFlag", true)),
                MakeBench("B", 10.5f, BoolCond("someFlag", true)),
            };
            Assert.Contains(CheckConditionalBenchInvariants("gap_room", gap), v => v.Contains("all hidden") || v.Contains("overlapping"));

            // Dead: contradictory conditions on one bench.
            var dead = new List<BenchRecord>
            {
                MakeBench("Dead", 50f, BoolCond("x", true), BoolCond("x", false)),
            };
            Assert.Contains(CheckConditionalBenchInvariants("dead_room", dead), v => v.Contains("never visible"));
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_AllConditionalBenchesAreConsistentAndReferenceRealPlayerDataFields()
        {
            var (index, roomsByScene, _, _) = LoadLocalAuditContext();
            string asmPath = Path.Combine(FindLocalGameDir()!, "Hollow Knight Silksong_Data", "Managed", "Assembly-CSharp.dll");
            Assert.True(File.Exists(asmPath), $"Missing {asmPath}");
            var pdMembers = ReadPlayerDataMemberNames(asmPath);
            Assert.True(pdMembers.Count > 100, $"Expected PlayerData to expose > 100 members, got {pdMembers.Count}");

            var violations = new List<string>();
            int conditionalBenches = 0;
            foreach (var kv in roomsByScene)
            {
                var benches = kv.Value.Benches;
                if (benches == null || benches.Count == 0) continue;

                foreach (var b in benches)
                {
                    if (b.Conds == null || b.Conds.Count == 0) continue;
                    conditionalBenches++;
                    foreach (var t in b.Conds.Where(c => c.Groups != null).SelectMany(c => c.Groups).SelectMany(g => g))
                    {
                        // Unknown fields evaluate as "always true" at runtime, silently disabling the condition.
                        if (!pdMembers.Contains(t.Field))
                            violations.Add($"{kv.Key}: bench {b.Name} references unknown PlayerData member '{t.Field}'");
                    }
                }

                violations.AddRange(CheckConditionalBenchInvariants(kv.Key, benches));
            }

            _output.WriteLine($"Checked {conditionalBenches} conditional benches across {roomsByScene.Count} rooms (schemaVersion={index.SchemaVersion}).");
            Assert.True(conditionalBenches >= 20, $"Expected >= 20 conditional benches, got {conditionalBenches}");
            Assert.True(violations.Count == 0, "Conditional bench violations:\n  - " + string.Join("\n  - ", violations.Distinct()));
        }

        [Fact]
        public void SkipScenes_DoesNotExcludeBayIslandTest()
        {
            Assert.DoesNotContain("bay_island_test", TerrainCacheBuilder.SkipScenes);
        }

        [LocalGameBenchAuditFact]
        public void LocalInstall_AllVanillaIslandMapGroupsArePresentAndNotSkipped()
        {
            var (index, roomsByScene, _, _) = LoadLocalAuditContext();
            string aaRoot = Path.Combine(FindLocalGameDir()!, "Hollow Knight Silksong_Data", "StreamingAssets", "aa");
            string platformDir = Directory.GetDirectories(aaRoot)
                .First(d => Directory.Exists(Path.Combine(d, "scenes_scenes_scenes")));
            string msBundle = Directory.GetFiles(platformDir, "*_monoscripts.bundle").First();
            string mapsBundle = Path.Combine(platformDir, "maps_assets_all.bundle");

            var islandGroups = ReadVanillaIslandGroupNames(msBundle, mapsBundle);
            Assert.True(islandGroups.Count >= 10, $"Expected >= 10 GameMapIsolatedSceneGroup entries, got {islandGroups.Count}");

            var skipped = islandGroups.Where(g => TerrainCacheBuilder.SkipScenes.Contains(g)).ToList();
            Assert.True(skipped.Count == 0, "SkipScenes mistakenly excludes real vanilla island groups: " + string.Join(", ", skipped));

            var missing = new List<string>();
            foreach (string g in islandGroups)
            {
                string gl = g.ToLowerInvariant();
                bool covered = roomsByScene.ContainsKey(gl)
                    || roomsByScene.Keys.Any(k => k.StartsWith(gl + "_", StringComparison.OrdinalIgnoreCase))
                    || (string.Equals(gl, "kelp_forest", StringComparison.OrdinalIgnoreCase) && roomsByScene.Keys.Any(k => k.StartsWith("bay_cave_", StringComparison.OrdinalIgnoreCase)))
                    || (string.Equals(gl, "galleon", StringComparison.OrdinalIgnoreCase) && roomsByScene.Keys.Any(k => k.StartsWith("bay_ship_", StringComparison.OrdinalIgnoreCase)));
                if (!covered) missing.Add(g);
            }
            Assert.True(missing.Count == 0, "Vanilla island groups missing from terrain index: " + string.Join(", ", missing));

            Assert.True(roomsByScene.TryGetValue("bay_island_test", out var reefRoom), "bay_island_test (Reef / 尖滩礁) missing from terrain index");
            Assert.True(reefRoom!.Benches.Count >= 1, "Expected bay_island_test to include its RestBench_Boat bench");
            Assert.True(index.Items.Any(it => string.Equals(it.SceneLower, "bay_island_test", StringComparison.OrdinalIgnoreCase)),
                "Expected bay_island_test to include its collectible pickups");

            _output.WriteLine($"Island map group audit: {islandGroups.Count}/{islandGroups.Count} covered; bay_island_test has {reefRoom.Benches.Count} bench(es) and {index.Items.Count(it => string.Equals(it.SceneLower, "bay_island_test", StringComparison.OrdinalIgnoreCase))} item(s).");
        }

        private static List<string> ReadVanillaIslandGroupNames(string msBundlePath, string mapsBundlePath)
        {
            var am = new AssetsManager();
            var msMap = new Dictionary<long, string>();
            try
            {
                var msBun = am.LoadBundleFile(msBundlePath, true);
                for (int i = 0; i < msBun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
                {
                    if ((msBun.file.BlockAndDirInfo.DirectoryInfos[i].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(msBun, i, false);
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoScript))
                    {
                        var bf = am.GetBaseField(af, info);
                        if (!bf["m_ClassName"].IsDummy)
                            msMap[info.PathId] = bf["m_ClassName"].AsString;
                    }
                }
            }
            finally
            {
                am.UnloadAll(true);
            }

            var groups = new List<string>();
            try
            {
                var mbun = am.LoadBundleFile(mapsBundlePath, true);
                for (int di = 0; di < mbun.file.BlockAndDirInfo.DirectoryInfos.Count; di++)
                {
                    if ((mbun.file.BlockAndDirInfo.DirectoryInfos[di].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(mbun, di, false);
                    var st = af.file.Metadata.ScriptTypes;
                    var goNames = new Dictionary<long, string>();
                    foreach (var gi in af.file.GetAssetsOfType(AssetClassID.GameObject))
                        goNames[gi.PathId] = am.GetBaseField(af, gi)["m_Name"].AsString;

                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                    {
                        ushort sidx = info.GetScriptIndex(af.file);
                        if (sidx == ushort.MaxValue || sidx >= st.Count) continue;
                        if (!msMap.TryGetValue(st[sidx].PathId, out var cls) || cls != "GameMapIsolatedSceneGroup") continue;
                        var bf = am.GetBaseField(af, info);
                        long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                        if (goNames.TryGetValue(gp, out var name) && !string.IsNullOrEmpty(name))
                            groups.Add(name);
                    }
                }
            }
            finally
            {
                am.UnloadAll(true);
            }
            return groups.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static (
            TerrainIndex Index,
            Dictionary<string, RoomRecord> RoomsByScene,
            HashSet<string> IndoorHosts,
            List<VanillaBenchPinRecord> VanillaPins) LoadLocalAuditContext()
        {
            string gameDir = FindLocalGameDir()!;
            string indexPath = Path.Combine(gameDir, "BepInEx", "plugins", "SilksongCollectibleMap", "data", "terrain_index.json");
            var index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(indexPath))!;

            string aaRoot = Path.Combine(gameDir, "Hollow Knight Silksong_Data", "StreamingAssets", "aa");
            string platformDir = Directory.GetDirectories(aaRoot)
                .First(d => Directory.Exists(Path.Combine(d, "scenes_scenes_scenes")));
            string msBundle = Directory.GetFiles(platformDir, "*_monoscripts.bundle").First();
            string mapsBundle = Path.Combine(platformDir, "maps_assets_all.bundle");

            var roomsByScene = new Dictionary<string, RoomRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in index.Rooms)
            {
                if (!string.IsNullOrEmpty(r.SceneLower))
                    roomsByScene[r.SceneLower] = r;
            }

            var indoorHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var link in IndoorBenchResolver.BuildLinks(index))
            {
                if (link.HostRoom != null && !string.IsNullOrEmpty(link.HostRoom.SceneLower))
                    indoorHosts.Add(link.HostRoom.SceneLower);
            }

            var vanillaPins = ReadVanillaBenchPins(msBundle, mapsBundle);
            return (index, roomsByScene, indoorHosts, vanillaPins);
        }

        internal static string? FindLocalGameDir()
        {
            var candidates = new[]
            {
                Environment.GetEnvironmentVariable("SILKSONG_GAME_DIR"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "Steam", "steamapps", "common", "Hollow Knight Silksong"),
            };

            return candidates.FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(p));
        }

        private static List<VanillaBenchPinRecord> ReadVanillaBenchPins(string msBundlePath, string mapsBundlePath)
        {
            var am = new AssetsManager();
            var msMap = new Dictionary<long, string>();
            try
            {
                var msBun = am.LoadBundleFile(msBundlePath, true);
                for (int i = 0; i < msBun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
                {
                    if ((msBun.file.BlockAndDirInfo.DirectoryInfos[i].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(msBun, i, false);
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoScript))
                    {
                        var bf = am.GetBaseField(af, info);
                        if (!bf["m_ClassName"].IsDummy)
                            msMap[info.PathId] = bf["m_ClassName"].AsString;
                    }
                }
            }
            finally
            {
                am.UnloadAll(true);
            }

            var pins = new List<VanillaBenchPinRecord>();
            try
            {
                var mbun = am.LoadBundleFile(mapsBundlePath, true);
                for (int di = 0; di < mbun.file.BlockAndDirInfo.DirectoryInfos.Count; di++)
                {
                    if ((mbun.file.BlockAndDirInfo.DirectoryInfos[di].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(mbun, di, false);
                    var st = af.file.Metadata.ScriptTypes;

                    var goNames = new Dictionary<long, string>();
                    foreach (var gi in af.file.GetAssetsOfType(AssetClassID.GameObject))
                        goNames[gi.PathId] = am.GetBaseField(af, gi)["m_Name"].AsString;

                    var trs = new Dictionary<long, (long GoPid, long FatherPid)>();
                    var goToTr = new Dictionary<long, long>();
                    foreach (var ti in af.file.GetAssetsOfType(AssetClassID.Transform))
                    {
                        var bf = am.GetBaseField(af, ti);
                        long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                        long fp = bf["m_Father"]["m_PathID"].AsLong;
                        trs[ti.PathId] = (gp, fp);
                        goToTr[gp] = ti.PathId;
                    }

                    var caravanRulesByGo = new Dictionary<long, List<(int NumType, int IntVal)>>();
                    var mapPinInfos = new List<AssetFileInfo>();
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                    {
                        ushort sidx = info.GetScriptIndex(af.file);
                        if (sidx == ushort.MaxValue || sidx >= st.Count) continue;
                        if (!msMap.TryGetValue(st[sidx].PathId, out var cls)) continue;

                        if (cls == "MapPin")
                        {
                            mapPinInfos.Add(info);
                        }
                        else if (cls == "DeactivatePlayerDataTest")
                        {
                            var bf = am.GetBaseField(af, info);
                            long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                            var groups = bf["test"]["TestGroups"]["Array"];
                            if (groups.IsDummy) continue;
                            foreach (var g in groups.Children)
                            {
                                var tests = g["Tests"]["Array"];
                                if (tests.IsDummy || tests.Children.Count != 1) continue;
                                var t = tests.Children[0];
                                if (string.Equals(t["FieldName"].AsString, "CaravanTroupeLocation", StringComparison.Ordinal))
                                {
                                    if (!caravanRulesByGo.TryGetValue(gp, out var rules))
                                    {
                                        rules = new List<(int, int)>();
                                        caravanRulesByGo[gp] = rules;
                                    }
                                    rules.Add((t["NumType"].AsInt, t["IntValue"].AsInt));
                                }
                            }
                        }
                    }

                    foreach (var info in mapPinInfos)
                    {
                        var bf = am.GetBaseField(af, info);
                        long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                        if (!goNames.TryGetValue(gp, out var pinName) || !pinName.StartsWith("Bench Pin", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string parentName = "";
                        if (goToTr.TryGetValue(gp, out long trPid)
                            && trs.TryGetValue(trPid, out var tr))
                        {
                            long curTr = tr.FatherPid;
                            while (curTr != 0 && trs.TryGetValue(curTr, out var pTr))
                            {
                                if (goNames.TryGetValue(pTr.GoPid, out var pName))
                                {
                                    if (!string.Equals(pName, "Pin Layout", StringComparison.OrdinalIgnoreCase))
                                    {
                                        parentName = pName;
                                        break;
                                    }
                                }
                                curTr = pTr.FatherPid;
                            }
                        }

                        pins.Add(new VanillaBenchPinRecord
                        {
                            ParentName = parentName,
                            PinName = pinName,
                            CaravanDeactivateRules = caravanRulesByGo.TryGetValue(gp, out var rules)
                                ? rules
                                : new List<(int, int)>(),
                        });
                    }
                }
            }
            finally
            {
                am.UnloadAll(true);
            }

            return pins;
        }
    }
}
