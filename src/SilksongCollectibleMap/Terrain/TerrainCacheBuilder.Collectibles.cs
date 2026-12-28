using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace SilksongCollectibleMap
{
    internal static partial class TerrainCacheBuilder
    {
        private static readonly HashSet<string> AbilityPdFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "hasNeedleThrow",
            "hasDash",
            "hasThreadSphere",
            "hasWalljump",
            "hasSilkCharge",
            "hasDoubleJump",
            "hasSuperJump",
            "hasBrolly",
            "hasHarpoonDash",
            "hasNeedolin",
            "hasChargeSlash",
            "hasSilkBomb",
            "hasParry",
            "HasMelodyArchitect",
            "HasMelodyConductor",
            "HasMelodyLibrarian",
            "UnlockedFastTravelTeleport",
            "uncagedGiantFlea",
        };

        /// <summary>
        /// Maps GlobalEnums.WeaverSpireAbility enum integer values stored on Shrine Weaver Ability FSMs
        /// to their corresponding PlayerData boolean unlock fields.
        /// </summary>
        internal static bool TryMapWeaverSpireAbility(int enumValue, out string pdField)
        {
            pdField = enumValue switch
            {
                0 => "hasNeedleThrow",
                1 => "hasDash",
                2 => "hasThreadSphere",
                3 => "hasWalljump",
                4 => "hasSilkCharge",
                5 => "hasHarpoonDash",
                6 => "hasNeedolin",
                7 => "hasSuperJump",
                8 => "hasSilkBomb",
                _ => null,
            };
            return pdField != null;
        }

        /// <summary>
        /// Maps GlobalEnums.CrestType enum integer values stored on Crest Get Shrine FSMs
        /// to their ToolCrest ScriptableObject asset names (used by ToolItemManager.GetCrestByName).
        /// </summary>
        internal static bool TryMapCrestType(int enumValue, out string crestName)
        {
            crestName = enumValue switch
            {
                0 => "Hunter",
                1 => "Reaper",
                2 => "Wanderer",
                3 => "Warrior",
                4 => "Witch",
                5 => "Toolmaster",
                6 => "Spell",
                7 => "Cloakless",
                8 => "Seafarer",
                _ => null,
            };
            return crestName != null;
        }

        private static readonly HashSet<string> CollectibleMonoClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "PersistentBoolItem",
            "PersistentIntItem",
            "TestGameObjectActivator",
            "DeactivatePlayerDataTest",
            "PlayerDataTestResponse",
            "DeactivateIfPlayerdataTrue",
            "DeactivateIfPlayerdataFalse",
            "ActivateIfPlayerdataTrue",
            "ActivateIfPlayerdataFalse",
            "CollectableItemPickup",
            "SavedItemTrackerMarker",
            "TreasureTrackerItemProxy",
            "PersistentEnemyItemDrop",
            "BreakableHolder",
            "GeoRock",
            "GeoControl",
            "ShopOwner",
            "ShopOwnerBase",
            "SimpleShopMenuOwner",
            "SimpleQuestsShopOwner",
            "BayBoatbugShop",
            "SurfaceWaterRegion",
            "LavaBox",
            "ReelbugSource",
            "EnemyDeathEffects",
            "SpecialQuestItemVariant",
            "HealthManager",
        };

        private struct AssetMeta
        {
            public string Name;
            public string ClassName;
            public string PdBool;
            public int LureType;
            public string LinkedItemName;
            public List<(string ItemName, int LureType)> ReelbugEntries;
            public List<(string Kind, string Key)> CorpseWishDrops;
        }

        private struct PersistentInfo
        {
            public bool IsBool;
            public string Id;
            public string Scene;
        }

        private struct CachedMono
        {
            public long PathId;
            public string ClassName;
            public long GoPid;
            public AssetTypeValueField BaseField;
        }

        private static bool IsCollectibleClass(string cls)
        {
            return CollectibleMonoClasses.Contains(cls)
                || cls.StartsWith("RosaryCache", StringComparison.Ordinal)
                || cls.StartsWith("EnemyDeathEffects", StringComparison.Ordinal);
        }

        private static List<string> GetKnownFleaFields()
        {
            var result = new List<string>();
            try
            {
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                foreach (var f in typeof(PlayerData).GetFields(BF))
                {
                    if (f.Name.StartsWith("SavedFlea_", StringComparison.Ordinal))
                        result.Add(f.Name);
                }
            }
            catch (Exception)
            {
                // Fallback handled cleanly if PlayerData metadata is unavailable
            }
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        private static Dictionary<(string cabLower, long pathId), AssetMeta> LoadDataAssetIndex(
            string platformDir,
            Dictionary<long, string> msMap,
            Action<string> logInfo)
        {
            var index = new Dictionary<(string, long), AssetMeta>();
            var bundlePaths = new List<string>();

            void AddGlob(string subDir, string pattern, SearchOption opt)
            {
                string full = Path.Combine(platformDir, subDir);
                if (Directory.Exists(full))
                    bundlePaths.AddRange(Directory.GetFiles(full, pattern, opt));
            }

            AddGlob(Path.Combine("dataassets_assets_assets", "dataassets", "collectables"), "*.bundle", SearchOption.AllDirectories);
            AddGlob(Path.Combine("dataassets_assets_assets", "dataassets", "tools"), "*.bundle", SearchOption.AllDirectories);
            AddGlob(Path.Combine("dataassets_assets_assets", "dataassets", "enemyjournal"), "*.bundle", SearchOption.AllDirectories);
            AddGlob(Path.Combine("dataassets_assets_assets", "dataassets", "questsystem"), "*.bundle", SearchOption.AllDirectories);
            AddGlob(Path.Combine("dataassets_assets_assets", "dataassets"), "reelbug*.bundle", SearchOption.TopDirectoryOnly);

            string gpp1 = Path.Combine(platformDir, "globalpoolprefabs_assets_all.bundle");
            string gpp2 = Path.Combine(platformDir, "globalpoolprefabspatch_assets_all.bundle");
            if (File.Exists(gpp1)) bundlePaths.Add(gpp1);
            if (File.Exists(gpp2)) bundlePaths.Add(gpp2);

            // Include enemy corpse prefab bundles so EnemyDeathEffects.corpsePrefab resolves quest/item drops (#29)
            if (Directory.Exists(platformDir))
                bundlePaths.AddRange(Directory.GetFiles(platformDir, "enemycorpses*.bundle", SearchOption.TopDirectoryOnly));

            // Ensure collectables, quests, and reelbugreferences are indexed before reelbuggroups & enemycorpses so PPtr links resolve in one pass.
            bundlePaths.Sort((a, b) =>
            {
                int Rank(string p)
                {
                    string fn = Path.GetFileName(p);
                    if (fn.StartsWith("enemycorpses", StringComparison.OrdinalIgnoreCase)) return 3;
                    if (fn.Contains("reelbuggroup", StringComparison.OrdinalIgnoreCase)) return 2;
                    if (fn.Contains("reelbugref", StringComparison.OrdinalIgnoreCase)) return 1;
                    return 0;
                }
                int cmp = Rank(a).CompareTo(Rank(b));
                return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a, b);
            });

            bool IsQuestClassName(string className) =>
                !string.IsNullOrEmpty(className) && className.Contains("Quest", StringComparison.OrdinalIgnoreCase);

            bool IsDropCollectableClassName(string className) =>
                !string.IsNullOrEmpty(className)
                && className.StartsWith("CollectableItem", StringComparison.Ordinal)
                && !string.Equals(className, "CurrencyCollectable", StringComparison.Ordinal);

            var am = new AssetsManager();
            try
            {
                foreach (string bpath in bundlePaths)
                {
                    bool isCorpseBundle = Path.GetFileName(bpath).StartsWith("enemycorpses", StringComparison.OrdinalIgnoreCase);
                    try
                    {
                        var bun = am.LoadBundleFile(bpath, true);
                        var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
                        for (int di = 0; di < dirs.Count; di++)
                        {
                            if ((dirs[di].Flags & 4) == 0) continue;
                            var af = am.LoadAssetsFileFromBundle(bun, di, false);
                            string cab = Path.GetFileName(af.name).ToLowerInvariant();
                            var scriptTypes = af.file.Metadata.ScriptTypes;

                            if (isCorpseBundle)
                            {
                                var trFather = new Dictionary<long, (long GoPid, long FatherPid)>();
                                var goToTr = new Dictionary<long, long>();
                                foreach (var ti in af.file.GetAssetsOfType(AssetClassID.Transform))
                                {
                                    var tbf = SafeGetBaseField(am, af, ti);
                                    if (tbf == null) continue;
                                    long tgp = tbf["m_GameObject"]["m_PathID"].AsLong;
                                    trFather[ti.PathId] = (tgp, tbf["m_Father"]["m_PathID"].AsLong);
                                    goToTr[tgp] = ti.PathId;
                                }

                                long FindRootGoPid(long goPid)
                                {
                                    if (goPid == 0 || !goToTr.TryGetValue(goPid, out long curTr)) return goPid;
                                    long rootGo = goPid;
                                    var seen = new HashSet<long>();
                                    while (curTr != 0 && seen.Add(curTr) && trFather.TryGetValue(curTr, out var t))
                                    {
                                        rootGo = t.GoPid;
                                        curTr = t.FatherPid;
                                    }
                                    return rootGo;
                                }

                                var extMeta = af.file.Metadata.Externals;
                                int extCount = extMeta != null ? extMeta.Count : 0;
                                string[] corpseExternals = new string[extCount];
                                for (int ei = 0; ei < extCount; ei++)
                                    corpseExternals[ei] = Path.GetFileName(extMeta[ei].PathName ?? "").ToLowerInvariant();

                                var corpseDropsByRoot = new Dictionary<long, List<(string Kind, string Key)>>();
                                void AddCorpseDrop(long goPid, string kind, string key)
                                {
                                    if (goPid == 0 || string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(key)) return;
                                    long rootGo = FindRootGoPid(goPid);
                                    if (!corpseDropsByRoot.TryGetValue(rootGo, out var list))
                                    {
                                        list = new List<(string Kind, string Key)>(2);
                                        corpseDropsByRoot[rootGo] = list;
                                    }
                                    for (int li = 0; li < list.Count; li++)
                                    {
                                        if (StringComparer.OrdinalIgnoreCase.Equals(list[li].Kind, kind)
                                            && StringComparer.OrdinalIgnoreCase.Equals(list[li].Key, key))
                                            return;
                                    }
                                    list.Add((kind, key));
                                }

                                void TryAddDropFromPPtr(long goPid, AssetTypeValueField pptr)
                                {
                                    if (!TryResolveAssetPPtr(pptr, corpseExternals, index, out var targetMeta)
                                        || string.IsNullOrEmpty(targetMeta.Name))
                                        return;
                                    if (IsQuestClassName(targetMeta.ClassName))
                                        AddCorpseDrop(goPid, "quest_drop", targetMeta.Name);
                                    else if (IsDropCollectableClassName(targetMeta.ClassName))
                                        AddCorpseDrop(goPid, "item_drop", targetMeta.Name);
                                }

                                int stCount = scriptTypes != null ? scriptTypes.Count : 0;
                                foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                                {
                                    string cls = null;
                                    ushort sidx = info.GetScriptIndex(af.file);
                                    if (sidx != ushort.MaxValue && sidx < stCount)
                                        msMap.TryGetValue(scriptTypes[sidx].PathId, out cls);
                                    bool isCorpseItemsLike = !string.IsNullOrEmpty(cls)
                                        && (cls == "CorpseItems" || cls == "ActiveCorpse" || cls.Contains("Corpse", StringComparison.Ordinal));
                                    if (!isCorpseItemsLike && cls != "SpecialQuestItemVariant" && cls != "CollectableItemPickup")
                                        continue;

                                    var bf = SafeGetBaseField(am, af, info);
                                    if (bf == null) continue;
                                    long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                                    if (gp == 0) continue;

                                    if (isCorpseItemsLike)
                                    {
                                        var grpFld = bf["itemPickupGroups"];
                                        if (!grpFld.IsDummy)
                                        {
                                            var groups = grpFld["Array"];
                                            if (!groups.IsDummy)
                                            {
                                                for (int gi = 0; gi < groups.Children.Count; gi++)
                                                {
                                                    var dropsFld = groups[gi]["Drops"];
                                                    if (dropsFld.IsDummy) continue;
                                                    var drops = dropsFld["Array"];
                                                    if (drops.IsDummy) continue;
                                                    for (int pi = 0; pi < drops.Children.Count; pi++)
                                                        TryAddDropFromPPtr(gp, drops[pi]["item"]);
                                                }
                                            }
                                        }
                                        var singlesFld = bf["pickupItems"];
                                        if (!singlesFld.IsDummy)
                                        {
                                            var singles = singlesFld["Array"];
                                            if (!singles.IsDummy)
                                            {
                                                for (int si = 0; si < singles.Children.Count; si++)
                                                    TryAddDropFromPPtr(gp, singles[si]["Item"]);
                                            }
                                        }
                                    }
                                    else if (cls == "SpecialQuestItemVariant")
                                    {
                                        bool inactive = !bf["isInactive"].IsDummy && bf["isInactive"].AsBool;
                                        if (!inactive && !bf["activeQuest"].IsDummy)
                                            TryAddDropFromPPtr(gp, bf["activeQuest"]);
                                    }
                                    else if (cls == "CollectableItemPickup")
                                    {
                                        if (!bf["item"].IsDummy)
                                            TryAddDropFromPPtr(gp, bf["item"]);
                                    }
                                }

                                foreach (var kv in corpseDropsByRoot)
                                {
                                    index[(cab, kv.Key)] = new AssetMeta
                                    {
                                        Name = "",
                                        ClassName = "GameObject",
                                        CorpseWishDrops = kv.Value,
                                    };
                                }
                                continue;
                            }

                            foreach (var info in af.file.GetAssetsOfType(AssetClassID.GameObject))
                            {
                                var bf = SafeGetBaseField(am, af, info);
                                if (bf == null) continue;
                                string nm = bf["m_Name"].AsString;
                                if (!string.IsNullOrEmpty(nm))
                                    index[(cab, info.PathId)] = new AssetMeta { Name = nm, ClassName = "GameObject" };
                            }

                            foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                            {
                                var bf = SafeGetBaseField(am, af, info);
                                if (bf == null) continue;
                                string nm = bf["m_Name"].AsString;
                                if (string.IsNullOrEmpty(nm)) continue;

                                string cls = null;
                                ushort sidx = info.GetScriptIndex(af.file);
                                if (sidx != ushort.MaxValue && sidx < scriptTypes.Count)
                                    msMap.TryGetValue(scriptTypes[sidx].PathId, out cls);
                                if (cls == null)
                                    msMap.TryGetValue(bf["m_Script"]["m_PathID"].AsLong, out cls);

                                string pdBool = null;
                                if (cls == "PlayerDataBoolCollectable" && !bf["boolName"].IsDummy)
                                {
                                    pdBool = bf["boolName"].AsString;
                                }
                                else if (cls == "PlayerDataCollectable")
                                {
                                    if (!bf["linkedPDBool"].IsDummy)
                                        pdBool = bf["linkedPDBool"].AsString;
                                    if (string.IsNullOrEmpty(pdBool))
                                    {
                                        var ops = bf["setPlayerDataBools"]["Array"];
                                        if (!ops.IsDummy)
                                        {
                                            for (int oi = 0; oi < ops.Children.Count; oi++)
                                            {
                                                var op = ops[oi];
                                                if (!op["value"].IsDummy && op["value"].AsBool && !op["variableName"].IsDummy)
                                                {
                                                    string vn = op["variableName"].AsString;
                                                    if (!string.IsNullOrEmpty(vn))
                                                    {
                                                        pdBool = vn;
                                                        break;
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }

                                int lureType = -1;
                                string linkedItemName = null;
                                List<(string ItemName, int LureType)> reelbugEntries = null;

                                if (cls == "Reelbug")
                                {
                                    int behaviour = !bf["behaviour"].IsDummy ? bf["behaviour"].AsInt : 0;
                                    // Skip NoReelbugs (9) sentinel, Junk (7) debris, and Junk-prefixed Currency debris (e.g. Junk Lava Rock, behaviour=6)
                                    if (behaviour == 9
                                        || behaviour == 7
                                        || (behaviour == 6 && nm.StartsWith("Junk", StringComparison.OrdinalIgnoreCase)))
                                    {
                                        continue;
                                    }

                                    if (!bf["requiredLureType"].IsDummy)
                                        lureType = bf["requiredLureType"].AsInt;

                                    linkedItemName = nm;
                                    if (!bf["collectibleItem"].IsDummy)
                                    {
                                        int cFid = bf["collectibleItem"]["m_FileID"].AsInt;
                                        long cPid = bf["collectibleItem"]["m_PathID"].AsLong;
                                        if (cFid > 0 && cPid != 0 && cFid - 1 < af.file.Metadata.Externals.Count)
                                        {
                                            string extCab = Path.GetFileName(af.file.Metadata.Externals[cFid - 1].PathName).ToLowerInvariant();
                                            if (index.TryGetValue((extCab, cPid), out var itemMeta) && !string.IsNullOrEmpty(itemMeta.Name))
                                                linkedItemName = itemMeta.Name;
                                        }
                                    }
                                }
                                else if (cls == "ReelbugGroup")
                                {
                                    var parsed = new List<(string ItemName, int LureType)>();
                                    void ReadProbField(string fieldName)
                                    {
                                        var fld = bf[fieldName];
                                        if (fld == null || fld.IsDummy) return;
                                        var arr = fld["Array"];
                                        if (arr == null || arr.IsDummy) return;
                                        for (int pi = 0; pi < arr.Children.Count; pi++)
                                        {
                                            var entry = arr[pi];
                                            if (entry == null || entry.IsDummy) continue;
                                            var rbPtr = entry["Reelbug"];
                                            if (rbPtr == null || rbPtr.IsDummy) rbPtr = entry["item"];
                                            if (rbPtr == null || rbPtr.IsDummy) continue;
                                            int rFid = rbPtr["m_FileID"].AsInt;
                                            long rPid = rbPtr["m_PathID"].AsLong;
                                            if (rPid == 0) continue;
                                            string targetCab = rFid == 0
                                                ? cab
                                                : (rFid - 1 < af.file.Metadata.Externals.Count
                                                    ? Path.GetFileName(af.file.Metadata.Externals[rFid - 1].PathName).ToLowerInvariant()
                                                    : null);
                                            if (targetCab != null && index.TryGetValue((targetCab, rPid), out var rbMeta))
                                            {
                                                string rName = !string.IsNullOrEmpty(rbMeta.LinkedItemName) ? rbMeta.LinkedItemName : rbMeta.Name;
                                                if (!string.IsNullOrEmpty(rName))
                                                    parsed.Add((rName, rbMeta.LureType));
                                            }
                                        }
                                    }
                                    ReadProbField("reelbugGroup");
                                    ReadProbField("baseProbabilities");
                                    ReadProbField("probabilities");
                                    reelbugEntries = parsed;
                                }

                                index[(cab, info.PathId)] = new AssetMeta
                                {
                                    Name = nm,
                                    ClassName = cls ?? "MonoBehaviour",
                                    PdBool = pdBool,
                                    LureType = lureType,
                                    LinkedItemName = linkedItemName,
                                    ReelbugEntries = reelbugEntries,
                                };
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        logInfo?.Invoke($"[真实地形重建] 索引数据资产包跳过 {Path.GetFileName(bpath)}: {ex.Message}");
                    }
                    finally
                    {
                        SafeUnload(am);
                    }
                }
            }
            finally
            {
                SafeUnload(am);
            }

            return index;
        }

        private static bool TryResolveAssetPPtr(
            AssetTypeValueField pptr,
            string[] externals,
            Dictionary<(string cabLower, long pathId), AssetMeta> assetIndex,
            out AssetMeta meta)
        {
            meta = default;
            if (pptr == null || pptr.IsDummy || externals == null) return false;
            int fid = pptr["m_FileID"].AsInt;
            long pid = pptr["m_PathID"].AsLong;
            if (fid <= 0 || pid == 0 || fid - 1 >= externals.Length) return false;
            string cab = externals[fid - 1];
            return assetIndex.TryGetValue((cab, pid), out meta);
        }

        private static ConditionRecord SimplifyPdTest(AssetTypeValueField pdTest, bool negate)
        {
            if (pdTest == null || pdTest.IsDummy) return null;
            var groupsArr = pdTest["TestGroups"]["Array"];
            if (groupsArr.IsDummy || groupsArr.Children.Count == 0) return null;

            var cleanGroups = new List<List<PdTestRecord>>();
            for (int gi = 0; gi < groupsArr.Children.Count; gi++)
            {
                var testsArr = groupsArr[gi]["Tests"]["Array"];
                if (testsArr.IsDummy || testsArr.Children.Count == 0) continue;
                var tests = new List<PdTestRecord>();
                for (int ti = 0; ti < testsArr.Children.Count; ti++)
                {
                    var t = testsArr[ti];
                    string fn = t["FieldName"].AsString;
                    if (string.IsNullOrEmpty(fn)) continue;
                    tests.Add(new PdTestRecord
                    {
                        Field = fn,
                        Type = t["Type"].AsInt,
                        BoolVal = t["BoolValue"].AsBool,
                        NumType = t["NumType"].AsInt,
                        IntVal = t["IntValue"].AsInt,
                        StrVal = t["StringValue"].AsString ?? "",
                    });
                }
                if (tests.Count > 0) cleanGroups.Add(tests);
            }

            if (cleanGroups.Count == 0) return null;
            return new ConditionRecord { Negate = negate, Groups = cleanGroups };
        }

        private static ConditionRecord MakeSingleBoolCond(string boolName, bool expectedVal)
        {
            if (string.IsNullOrEmpty(boolName)) return null;
            return new ConditionRecord
            {
                Negate = false,
                Groups = new List<List<PdTestRecord>>
                {
                    new List<PdTestRecord>
                    {
                        new PdTestRecord { Field = boolName, Type = 0, BoolVal = expectedVal },
                    },
                },
            };
        }

        private static void ExtractPlayerDataTestResponseConds(
            AssetTypeValueField bf,
            Dictionary<long, GoInfo> gos,
            Action<long, ConditionRecord> addGoCond)
        {
            var pd = bf["test"];
            void ProcessUnityEvent(string eventFieldName, bool isFulfilled)
            {
                var calls = bf[eventFieldName]["m_PersistentCalls"]["m_Calls"]["Array"];
                if (calls.IsDummy) return;
                for (int i = 0; i < calls.Children.Count; i++)
                {
                    var call = calls[i];
                    if (call["m_CallState"].AsInt == 0) continue;
                    if (!string.Equals(call["m_MethodName"].AsString, "SetActive", StringComparison.Ordinal))
                        continue;

                    long targetGo = call["m_Target"]["m_PathID"].AsLong;
                    if (targetGo == 0) continue;

                    bool setActiveVal = call["m_Arguments"]["m_BoolArgument"].AsBool;
                    if (!setActiveVal)
                    {
                        // Deactivating on IsFullfilled means active only when !test; deactivating on IsNotFulfilled means active only when test.
                        addGoCond(targetGo, SimplifyPdTest(pd, negate: isFulfilled));
                    }
                    else if (gos.TryGetValue(targetGo, out var tgo) && !tgo.Active)
                    {
                        // Activating an initially inactive GO gates it on the event's condition.
                        addGoCond(targetGo, SimplifyPdTest(pd, negate: !isFulfilled));
                    }
                }
            }

            ProcessUnityEvent("IsFullfilled", isFulfilled: true);
            ProcessUnityEvent("IsNotFulfilled", isFulfilled: false);
        }

        internal static string ClassifyCollectible(string itemName, string itemCls, string goName, string sourceKind)
        {
            string n = (itemName ?? "").ToLowerInvariant();
            string g = (goName ?? "").ToLowerInvariant();
            string c = (itemCls ?? "").ToLowerInvariant();
            string combined = $"{n} {g} {c}";

            if (sourceKind == "flea") return "flea";
            if (sourceKind == "georock" || sourceKind == "rosary_cache" || sourceKind == "geo_cluster") return "rosary";
            if (sourceKind == "shrine") return "core";

            if (sourceKind == "breakable_holder")
            {
                if (combined.Contains("rosary") || combined.Contains("geo") || combined.Contains("coin"))
                    return "rosary";
                if (combined.Contains("shard") || combined.Contains("fossil") || combined.Contains("shell"))
                    return "shards";
                return null;
            }

            // 1. Authoritative ScriptableObject class-hierarchy classification (future-proof for DLCs)
            if (c.StartsWith("toolitem", StringComparison.Ordinal) || c == "toolcrest" || c.Contains("crest")
                || c == "playerdataboolcollectable" || c == "playerdatacollectable" || c.Contains("skill"))
                return "core";
            if (c == "collectablerelic" || c == "collectableitemmemento" || c == "collectableitemreelbug"
                || c == "collectableitemrelictype" || c.Contains("relic"))
                return "relic";
            if (c == "currencycollectable")
                return (n.Contains("shard") || g.Contains("shard")) ? "shards" : "rosary";

            // 2. Generic CollectableItemBasic / CollectableItemStack keyword fallback
            if ((n.Contains("mask") && n.Contains("shard")) || combined.Contains("heart piece") || c.Contains("heartpiece"))
                return "core";
            if (combined.Contains("spool") || combined.Contains("silkheart") || combined.Contains("silk heart")
                || combined.Contains("craftmetal") || n.Contains("pale oil") || n.Contains("pale_oil")
                || n.Contains("locket") || n.Contains("ability"))
                return "core";
            if (n.Contains("rosary") || c.Contains("rosary") || n.Contains("geo"))
                return "rosary";
            if (n.Contains("shard") || combined.Contains("shell shard"))
                return "shards";
            if (combined.Contains("memento") || n.Contains("key")
                || combined.Contains("silkeater") || n.Contains("egg") || n.Contains("scroll")
                || n.Contains("harp") || n.Contains("cylinder") || n.Contains("effigy")
                || n.Contains("commandment") || combined.Contains("reelbug") || n.Contains("berry")
                || combined.Contains("mossberry"))
                return "relic";

            if (!string.IsNullOrEmpty(itemName))
            {
                if (n.Contains("map") || n.Contains("bell") || n.Contains("nail") || n.Contains("needle")
                    || n.Contains("oil") || n.Contains("metal") || n.Contains("heart") || n.Contains("crest")
                    || n.Contains("mask") || n.Contains("spool") || n.Contains("locket"))
                    return "core";
                return "relic";
            }
            return null;
        }

        private static readonly byte[][] BranchJFsmNeedles =
        {
            Encoding.ASCII.GetBytes("Chest Control"),
            Encoding.ASCII.GetBytes("SavedItemGet"),
            Encoding.ASCII.GetBytes("CollectableItemCollect"),
            Encoding.ASCII.GetBytes("SpawnAndFlingShellShards"),
            Encoding.ASCII.GetBytes("FlingObjectsFromGlobalPool"),
        };

        internal static bool RawBytesContainAnyBranchJNeedle(byte[] buf, int length)
        {
            if (buf == null || length <= 0) return false;
            var span = new ReadOnlySpan<byte>(buf, 0, Math.Min(length, buf.Length));
            for (int i = 0; i < BranchJFsmNeedles.Length; i++)
            {
                if (span.IndexOf(BranchJFsmNeedles[i]) >= 0)
                    return true;
            }
            return false;
        }

        internal static string ClassifyChestCurrency(int geoTotal, int shardTotal)
        {
            if (geoTotal > 0) return "rosary";
            if (shardTotal > 0) return "shards";
            return null;
        }

        internal static bool IsExcludedNpcOrMechanismFsm(string goName, string fsmName)
        {
            if (!string.IsNullOrEmpty(fsmName))
            {
                if (fsmName == "Dialogue" || fsmName == "Conversation" || fsmName == "Hand In Sequence"
                    || fsmName == "Attack Enemies" || fsmName == "NPC Control" || fsmName == "Corpse Splash"
                    || fsmName == "breakable_wall_v2" || fsmName == "Call Out" || fsmName == "Behaviour")
                    return true;
            }

            if (!string.IsNullOrEmpty(goName))
            {
                string low = goName.ToLowerInvariant();
                if (low.Contains("npc") || low.Contains("quest_board") || low.Contains("caretaker")
                    || low.Contains("runner") || low.Contains("keeper") || low.Contains("leader")
                    || low.Contains("host") || low.Contains("sentinel") || low.Contains("farmer")
                    || low.Contains("lech") || low.Contains("flea rescue") || low.Contains("splash")
                    || low.Contains("breakable wall") || low.Contains("remasker") || low.Contains("secret")
                    || low.Contains("toll machine") || low.Contains("door_wake"))
                    return true;
            }

            return false;
        }

        private static string DetectActHint(List<ConditionRecord> conditions)
        {
            if (conditions == null || conditions.Count == 0) return "All";
            var acts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cond in conditions)
            {
                if (cond?.Groups == null) continue;
                bool neg = cond.Negate;
                foreach (var grp in cond.Groups)
                {
                    foreach (var t in grp)
                    {
                        if (t.Field == "blackThreadWorld")
                        {
                            bool want = neg ? !t.BoolVal : t.BoolVal;
                            acts.Add(want ? "Act3" : "Act1-2");
                        }
                        else if (t.Field == "act2Started")
                        {
                            bool want = neg ? !t.BoolVal : t.BoolVal;
                            acts.Add(want ? "Act2+" : "Act1");
                        }
                    }
                }
            }
            if (acts.Count == 0) return "All";
            var sorted = acts.OrderBy(a => a, StringComparer.Ordinal).ToList();
            return string.Join(",", sorted);
        }

        private static void ExtractFsmStrings(AssetTypeValueField fsmTree, HashSet<string> outStrings)
        {
            if (fsmTree == null || fsmTree.IsDummy) return;
            var fsm = fsmTree["fsm"];
            if (fsm.IsDummy) return;

            var strVars = fsm["variables"]["stringVariables"]["Array"];
            if (!strVars.IsDummy)
            {
                for (int i = 0; i < strVars.Children.Count; i++)
                {
                    string v = strVars[i]["value"].AsString;
                    if (!string.IsNullOrEmpty(v)) outStrings.Add(v);
                }
            }

            var states = fsm["states"]["Array"];
            if (!states.IsDummy)
            {
                for (int si = 0; si < states.Children.Count; si++)
                {
                    var ad = states[si]["actionData"];
                    if (ad.IsDummy) continue;

                    var sp = ad["stringParams"]["Array"];
                    if (!sp.IsDummy)
                    {
                        for (int k = 0; k < sp.Children.Count; k++)
                        {
                            string s = sp[k].AsString;
                            if (!string.IsNullOrEmpty(s)) outStrings.Add(s);
                        }
                    }

                    var bd = ad["byteData"]["Array"];
                    if (!bd.IsDummy)
                    {
                        byte[] bytes = bd.AsByteArray;
                        if (bytes != null && bytes.Length > 0)
                            ScanAsciiIdentifiers(bytes, outStrings);
                    }
                }
            }
        }

        private static void ScanAsciiIdentifiers(byte[] bytes, HashSet<string> outStrings)
        {
            int n = bytes.Length;
            int i = 0;
            while (i < n)
            {
                byte b = bytes[i];
                if ((b >= 'A' && b <= 'Z') || (b >= 'a' && b <= 'z'))
                {
                    int start = i;
                    i++;
                    while (i < n && (i - start) < 46)
                    {
                        byte c = bytes[i];
                        if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == ' ')
                            i++;
                        else
                            break;
                    }
                    int len = i - start;
                    if (len >= 4)
                        outStrings.Add(Encoding.ASCII.GetString(bytes, start, len));
                }
                else
                {
                    i++;
                }
            }
        }

        internal static int ComputeRosaryCacheDoneVal(string className, int serializedHitStateCount, int maxHits)
        {
            // RosaryCacheString.Awake inserts (maxHits - 1) duplicates and binds the final bead drop
            // (FlingRosaries(isLast: true)) to hitStates[maxHits - 1]. Reaching State == maxHits - 1
            // empties the entire string; requiring maxHits forces a phantom swing at empty air!
            if (string.Equals(className, "RosaryCacheString", StringComparison.Ordinal) && maxHits > 0)
                return Math.Max(0, maxHits - 1);
            return Math.Max(0, serializedHitStateCount - 1);
        }

        internal static bool ShouldSkipDisabledCollectible(string className, bool selfActive, int conditionCount)
        {
            if (selfActive || conditionCount > 0)
                return false;

            if (string.IsNullOrEmpty(className))
                return false;

            // Only filter passive world currency/caches/FSM chests when editor-disabled with zero activation conditions.
            // Spawned rewards (CollectableItemPickup, SavedItemTrackerMarker, TreasureTrackerItemProxy,
            // PersistentEnemyItemDrop) are legitimately editor-disabled until a boss/arena/deposit spawns them.
            return className == "GeoControl"
                || className == "GeoRock"
                || className == "BreakableHolder"
                || className == "PlayMakerFSM"
                || className.StartsWith("RosaryCache", StringComparison.Ordinal);
        }

        private static void ExtractSceneCollectibles(
            AssetsManager am,
            AssetsFileInstance af,
            ExtractedRoom room,
            string sceneKey,
            string[] externals,
            Dictionary<long, GoInfo> gos,
            Dictionary<long, TrInfo> trs,
            Dictionary<long, long> goToTr,
            Func<long, WorldTransform> getWorld,
            List<CachedMono> colMbs,
            Dictionary<long, List<AssetFileInfo>> fsmInfosByGo,
            HashSet<long> healthManagerGoPids,
            Dictionary<(string cabLower, long pathId), AssetMeta> assetIndex,
            int benchStartIdx = 0,
            int barrierStartIdx = 0)
        {
            // Determine best scene display name from Persistent*/GeoRock metadata (matches scan_world.py)
            string sceneName = !string.IsNullOrEmpty(room.RawSceneFromContainer) ? room.RawSceneFromContainer : sceneKey;
            var explicitScenes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var rec in colMbs)
            {
                string sn = null;
                if (rec.ClassName == "PersistentBoolItem" || rec.ClassName == "PersistentIntItem")
                    sn = rec.BaseField["itemData"]["SceneName"].AsString;
                else if (rec.ClassName == "GeoRock")
                    sn = rec.BaseField["geoRockData"]["sceneName"].AsString;

                if (!string.IsNullOrEmpty(sn) && string.Equals(sn, sceneKey, StringComparison.OrdinalIgnoreCase))
                    explicitScenes[sn] = explicitScenes.TryGetValue(sn, out int c) ? c + 1 : 1;
            }
            if (explicitScenes.Count > 0)
            {
                sceneName = explicitScenes.OrderByDescending(kv => kv.Value).First().Key;
                room.RawSceneFromCollectibles = sceneName;
            }

            // Track best Flea anchor GameObject in this scene (for SavedFlea_* matching)
            int bestFleaScore = 0;
            foreach (var kv in gos)
            {
                string gn = kv.Value.Name;
                if (string.IsNullOrEmpty(gn)) continue;
                string gl = gn.ToLowerInvariant();
                if (!gl.Contains("flea")) continue;
                if (!goToTr.TryGetValue(kv.Key, out long fTr)) continue;
                var wt = getWorld(fTr);
                if (Math.Abs(wt.Wx) < 1e-4f && Math.Abs(wt.Wy) < 1e-4f) continue;

                int score = (gl.Contains("rescue") || gl.Contains("giant")) ? 3
                    : (gl.Contains("distressed") || gl.Contains("cage")) ? 2 : 1;
                if (score > bestFleaScore)
                {
                    bestFleaScore = score;
                    room.HasFleaAnchor = true;
                    room.FleaAnchorGo = gn;
                    room.FleaAnchorX = Round2(wt.Wx);
                    room.FleaAnchorY = Round2(wt.Wy);
                }
            }

            if (colMbs.Count == 0) return;

            var mbByPid = new Dictionary<long, CachedMono>(colMbs.Count);
            var mbsByGo = new Dictionary<long, List<CachedMono>>();
            foreach (var rec in colMbs)
            {
                mbByPid[rec.PathId] = rec;
                if (!mbsByGo.TryGetValue(rec.GoPid, out var list))
                {
                    list = new List<CachedMono>(4);
                    mbsByGo[rec.GoPid] = list;
                }
                list.Add(rec);
            }

            // Build ancestor conditions from TestGameObjectActivator / DeactivatePlayerDataTest / PlayerDataTestResponse / *IfPlayerdata*
            var goConds = new Dictionary<long, List<ConditionRecord>>();
            void AddGoCond(long targetGo, ConditionRecord c)
            {
                if (targetGo == 0 || c == null) return;
                if (!goConds.TryGetValue(targetGo, out var list))
                {
                    list = new List<ConditionRecord>();
                    goConds[targetGo] = list;
                }
                list.Add(c);
            }

            foreach (var rec in colMbs)
            {
                if (rec.ClassName == "TestGameObjectActivator")
                {
                    var pd = rec.BaseField["playerDataTest"];
                    long actGo = rec.BaseField["activateGameObject"]["m_PathID"].AsLong;
                    long deactGo = rec.BaseField["deactivateGameObject"]["m_PathID"].AsLong;
                    if (actGo != 0) AddGoCond(actGo, SimplifyPdTest(pd, negate: false));
                    if (deactGo != 0) AddGoCond(deactGo, SimplifyPdTest(pd, negate: true));
                }
                else if (rec.ClassName == "DeactivatePlayerDataTest")
                {
                    AddGoCond(rec.GoPid, SimplifyPdTest(rec.BaseField["test"], negate: true));
                }
                else if (rec.ClassName == "PlayerDataTestResponse")
                {
                    ExtractPlayerDataTestResponseConds(rec.BaseField, gos, AddGoCond);
                }
                else if (rec.ClassName == "DeactivateIfPlayerdataTrue" || rec.ClassName == "DeactivateIfPlayerdataFalse")
                {
                    long targetGo = rec.BaseField["objectToDeactivate"]["m_PathID"].AsLong;
                    if (targetGo == 0) targetGo = rec.GoPid;
                    bool expectedVal = rec.ClassName == "DeactivateIfPlayerdataFalse";
                    AddGoCond(targetGo, MakeSingleBoolCond(rec.BaseField["boolName"].AsString, expectedVal));
                }
                else if (rec.ClassName == "ActivateIfPlayerdataTrue" || rec.ClassName == "ActivateIfPlayerdataFalse")
                {
                    long targetGo = rec.BaseField["objectToActivate"]["m_PathID"].AsLong;
                    if (targetGo == 0) targetGo = rec.GoPid;
                    if (gos.TryGetValue(targetGo, out var tgo) && !tgo.Active)
                    {
                        bool expectedVal = rec.ClassName == "ActivateIfPlayerdataTrue";
                        AddGoCond(targetGo, MakeSingleBoolCond(rec.BaseField["boolName"].AsString, expectedVal));
                    }
                }
            }

            List<ConditionRecord> CollectConditions(long goPid)
            {
                var conds = new List<ConditionRecord>();
                if (!goToTr.TryGetValue(goPid, out long cur)) return conds;
                var seen = new HashSet<long>();
                while (cur != 0 && trs.TryGetValue(cur, out var t) && seen.Add(cur))
                {
                    if (goConds.TryGetValue(t.GoPid, out var lc))
                        conds.AddRange(lc);
                    cur = t.FatherPid;
                }
                return conds;
            }

            bool TryGetPersistentInfo(AssetTypeValueField pptr, long goPid, out PersistentInfo info)
            {
                info = default;
                CachedMono found = default;
                bool hasFound = false;

                if (pptr != null && !pptr.IsDummy)
                {
                    long pid = pptr["m_PathID"].AsLong;
                    if (pid != 0 && mbByPid.TryGetValue(pid, out found))
                        hasFound = true;
                }
                if (!hasFound && mbsByGo.TryGetValue(goPid, out var goList))
                {
                    for (int i = 0; i < goList.Count; i++)
                    {
                        if (goList[i].ClassName == "PersistentBoolItem" || goList[i].ClassName == "PersistentIntItem")
                        {
                            found = goList[i];
                            hasFound = true;
                            break;
                        }
                    }
                }
                if (!hasFound) return false;

                var pbf = found.BaseField;
                if (pbf["dontSave"].AsBool) return false;
                var idata = pbf["itemData"];
                if (idata.IsDummy || idata["IsSemiPersistent"].AsBool) return false;

                string objId = idata["ID"].AsString;
                if (string.IsNullOrEmpty(objId) && gos.TryGetValue(found.GoPid, out var pgo))
                    objId = pgo.Name;
                string sc = idata["SceneName"].AsString;
                if (string.IsNullOrEmpty(sc)) sc = sceneName;

                info = new PersistentInfo
                {
                    IsBool = found.ClassName == "PersistentBoolItem",
                    Id = objId ?? "",
                    Scene = sc,
                };
                return true;
            }

            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var coveredGoPids = healthManagerGoPids != null ? new HashSet<long>(healthManagerGoPids) : new HashSet<long>();
            foreach (var rec in colMbs)
            {
                if (rec.ClassName == "CollectableItemPickup" || rec.ClassName == "SavedItemTrackerMarker"
                    || rec.ClassName == "BreakableHolder" || rec.ClassName == "GeoRock"
                    || rec.ClassName.StartsWith("RosaryCache", StringComparison.Ordinal))
                {
                    coveredGoPids.Add(rec.GoPid);
                }
            }
            var looseGeoBeads = new List<(float x, float y, string sc, string id, List<ConditionRecord> conds)>();

            foreach (var rec in colMbs)
            {
                string cls = rec.ClassName;
                long gp = rec.GoPid;
                var bf = rec.BaseField;
                string goName = gos.TryGetValue(gp, out var gi) ? gi.Name : "";
                float wx = 0f, wy = 0f;
                if (goToTr.TryGetValue(gp, out long trPid))
                {
                    var wt = getWorld(trPid);
                    wx = wt.Wx;
                    wy = wt.Wy;
                }
                var conds = CollectConditions(gp);
                bool selfActive = !gos.TryGetValue(gp, out var selfGo) || selfGo.Active;
                if (ShouldSkipDisabledCollectible(cls, selfActive, conds.Count))
                    continue;

                // A. CollectableItemPickup
                if (cls == "CollectableItemPickup")
                {
                    bool hasP = TryGetPersistentInfo(bf["persistent"], gp, out var pinfo);
                    string pdBool = bf["playerDataBool"].AsString ?? "";
                    bool hasAsset = TryResolveAssetPPtr(bf["item"], externals, assetIndex, out var itemMeta);
                    if (string.IsNullOrEmpty(pdBool) && hasAsset && !string.IsNullOrEmpty(itemMeta.PdBool))
                        pdBool = itemMeta.PdBool;
                    string itemName = hasAsset ? itemMeta.Name : "";
                    string itemCls = hasAsset ? itemMeta.ClassName : "";
                    string cat = ClassifyCollectible(itemName, itemCls, goName, "pickup");
                    if (cat == null) continue;

                    TrackRecord track;
                    if (!hasP && string.IsNullOrEmpty(pdBool))
                    {
                        if (string.IsNullOrEmpty(itemName)) continue;
                        track = new TrackRecord { Kind = "savedItem", ItemName = itemName };
                    }
                    else if (!string.IsNullOrEmpty(pdBool))
                    {
                        track = new TrackRecord { Kind = "pdBool", Field = pdBool };
                    }
                    else
                    {
                        track = new TrackRecord { Kind = pinfo.IsBool ? "pBool" : "pInt", Scene = pinfo.Scene, Id = pinfo.Id };
                    }

                    string label = !string.IsNullOrEmpty(itemName) ? itemName : goName;
                    string dedup = $"pickup|{Math.Round(wx, 1)}|{Math.Round(wy, 1)}|{cat}|{label}";
                    if (!seenKeys.Add(dedup)) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = cat,
                        Name = label,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = track,
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });

                    // Boss-defeat-gated quest drop pickups (e.g. Skull King Fragment in Bone_15) should also highlight
                    // the boss room while the boss is still alive when the corresponding Wish is active (#29).
                    if (!string.IsNullOrEmpty(itemName))
                    {
                        var preDefeatConds = StripBossDefeatGateConds(conds, out bool hadDefeatGate);
                        if (hadDefeatGate)
                        {
                            room.WishSources.Add(new RawWishSourceData
                            {
                                Kind = "item_drop",
                                Key = itemName,
                                X = Round2(wx),
                                Y = Round2(wy),
                                Track = new TrackRecord { Kind = "savedItem", ItemName = itemName },
                                Conds = preDefeatConds,
                            });
                        }
                    }
                }
                // B. SavedItemTrackerMarker (Heart Piece / Mask Shard, Silk Spool, etc.)
                else if (cls == "SavedItemTrackerMarker")
                {
                    if (mbsByGo.TryGetValue(gp, out var gl) && gl.Any(r => r.ClassName == "CollectableItemPickup"))
                        continue;
                    if (!TryGetPersistentInfo(null, gp, out var pinfo)) continue;

                    string itemName = "";
                    string itemCls = "";
                    var itemsArr = bf["items"]["Array"];
                    if (!itemsArr.IsDummy)
                    {
                        for (int k = 0; k < itemsArr.Children.Count; k++)
                        {
                            if (TryResolveAssetPPtr(itemsArr[k], externals, assetIndex, out var ri))
                            {
                                itemName = ri.Name;
                                itemCls = ri.ClassName;
                                break;
                            }
                        }
                    }

                    string label = !string.IsNullOrEmpty(itemName) ? itemName : goName;
                    string cat = ClassifyCollectible(label, itemCls, goName, "pickup") ?? "core";
                    string dedup = $"tracker|{pinfo.Id}";
                    if (!seenKeys.Add(dedup)) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = cat,
                        Name = label,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = new TrackRecord { Kind = pinfo.IsBool ? "pBool" : "pInt", Scene = pinfo.Scene, Id = pinfo.Id },
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });
                }
                // C. TreasureTrackerItemProxy on Crest / Weaver Ability Shrines
                else if (cls == "TreasureTrackerItemProxy")
                {
                    if (mbsByGo.TryGetValue(gp, out var gl) && gl.Any(r =>
                        r.ClassName == "CollectableItemPickup" || r.ClassName == "SavedItemTrackerMarker"
                        || r.ClassName == "BreakableHolder" || r.ClassName.StartsWith("RosaryCache", StringComparison.Ordinal)))
                        continue;

                    string lowGo = goName.ToLowerInvariant();
                    if (!lowGo.Contains("shrine") && !lowGo.Contains("crest") && !lowGo.Contains("heart piece")
                        && !lowGo.Contains("silk spool") && !lowGo.Contains("ability") && !lowGo.Contains("weaver"))
                        continue;

                    TrackRecord track = null;
                    string label = goName;
                    if (TryGetPersistentInfo(null, gp, out var pinfo))
                    {
                        track = new TrackRecord { Kind = pinfo.IsBool ? "pBool" : "pInt", Scene = pinfo.Scene, Id = pinfo.Id };
                    }
                    else if (fsmInfosByGo.TryGetValue(gp, out var fsmInfos))
                    {
                        var fsmStrs = new HashSet<string>(StringComparer.Ordinal);
                        string crestName = null;
                        string enumPdField = null;
                        foreach (var finfo in fsmInfos)
                        {
                            var fbf = SafeGetBaseField(am, af, finfo);
                            if (fbf == null) continue;
                            ExtractFsmStrings(fbf, fsmStrs);

                            var vars = fbf["fsm"]["variables"];
                            var enumVars = vars["enumVariables"]["Array"];
                            if (!enumVars.IsDummy)
                            {
                                for (int k = 0; k < enumVars.Children.Count; k++)
                                {
                                    string enumType = enumVars[k]["enumName"].AsString ?? "";
                                    int intVal = enumVars[k]["intValue"].AsInt;
                                    if (enumType.Contains("WeaverSpireAbility", StringComparison.OrdinalIgnoreCase)
                                        && TryMapWeaverSpireAbility(intVal, out var mappedPd))
                                    {
                                        enumPdField = mappedPd;
                                    }
                                    else if (enumType.Contains("CrestType", StringComparison.OrdinalIgnoreCase)
                                        && TryMapCrestType(intVal, out var mappedCrest))
                                    {
                                        crestName = mappedCrest;
                                    }
                                }
                            }

                            var objVars = vars["objectVariables"]["Array"];
                            if (!objVars.IsDummy)
                            {
                                for (int k = 0; k < objVars.Children.Count; k++)
                                {
                                    if (TryResolveAssetPPtr(objVars[k]["value"], externals, assetIndex, out var ri)
                                        && ri.ClassName.Contains("crest", StringComparison.OrdinalIgnoreCase))
                                    {
                                        crestName = ri.Name;
                                    }
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(crestName))
                        {
                            label = crestName;
                            track = new TrackRecord { Kind = "savedItem", ItemName = crestName };
                        }
                        else if (!string.IsNullOrEmpty(enumPdField))
                        {
                            label = enumPdField;
                            track = new TrackRecord { Kind = "pdBool", Field = enumPdField };
                        }
                        else
                        {
                            string matchedPd = AbilityPdFields.FirstOrDefault(f => fsmStrs.Contains(f));
                            if (!string.IsNullOrEmpty(matchedPd))
                            {
                                label = matchedPd;
                                track = new TrackRecord { Kind = "pdBool", Field = matchedPd };
                            }
                        }
                    }

                    if (track == null) continue;
                    string dedup = $"shrine|{label}";
                    if (!seenKeys.Add(dedup)) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = "core",
                        Name = label,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = track,
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });
                }
                // D. PersistentEnemyItemDrop
                else if (cls == "PersistentEnemyItemDrop")
                {
                    if (!TryResolveAssetPPtr(bf["item"], externals, assetIndex, out var itemMeta)) continue;
                    string itemName = itemMeta.Name;
                    if (string.IsNullOrEmpty(itemName)) continue;

                    bool hasP = TryGetPersistentInfo(null, gp, out var pinfo);
                    var track = new TrackRecord
                    {
                        Kind = (hasP && pinfo.IsBool) ? "pBool" : "savedItem",
                        Scene = hasP ? pinfo.Scene : sceneName,
                        Id = hasP ? pinfo.Id : goName,
                        ItemName = itemName,
                    };

                    // Quest-asset drops (e.g. Rock Rollers Flintbeetles) belong strictly to the Wish target layer
                    // with their per-enemy persistence track and stage conditions (#29).
                    if (!string.IsNullOrEmpty(itemMeta.ClassName)
                        && itemMeta.ClassName.Contains("Quest", StringComparison.OrdinalIgnoreCase))
                    {
                        room.WishSources.Add(new RawWishSourceData
                        {
                            Kind = "quest_drop",
                            Key = itemName,
                            X = Round2(wx),
                            Y = Round2(wy),
                            Track = track,
                            Conds = conds.Count > 0 ? conds : null,
                        });
                        continue;
                    }

                    string cat = ClassifyCollectible(itemName, itemMeta.ClassName, goName, "pickup");
                    if (cat == null) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = cat,
                        Name = itemName,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = track,
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });
                }
                // E. BreakableHolder
                else if (cls == "BreakableHolder")
                {
                    if (!TryGetPersistentInfo(bf["persistent"], gp, out var pinfo)) continue;
                    if (bf["isHoldingSilk"].AsBool) continue;

                    var dropNames = new List<string>();
                    var holdArr = bf["holdingGameObjects"]["Array"];
                    if (!holdArr.IsDummy)
                    {
                        for (int k = 0; k < holdArr.Children.Count; k++)
                        {
                            if (TryResolveAssetPPtr(holdArr[k]["Prefab"], externals, assetIndex, out var ri))
                                dropNames.Add(ri.Name);
                        }
                    }

                    string cat = ClassifyCollectible(string.Join(" ", dropNames), "", goName, "breakable_holder");
                    if (cat == null) continue;
                    string dedup = $"bh|{pinfo.Id}|{cat}";
                    if (!seenKeys.Add(dedup)) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = cat,
                        Name = goName,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = new TrackRecord
                        {
                            Kind = pinfo.IsBool ? "pBool" : "pInt",
                            Scene = pinfo.Scene,
                            Id = pinfo.Id,
                            Mode = "le",
                            DoneVal = 0,
                        },
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });
                }
                // F. GeoRock (Rosary deposits — in Silksong, GeoRock FSM drops Geo/Rosaries, not Shell Shards)
                else if (cls == "GeoRock")
                {
                    var gd = bf["geoRockData"];
                    string rid = gd.IsDummy ? "" : (gd["id"].AsString ?? "");
                    if (string.IsNullOrEmpty(rid)) rid = goName;
                    string rsc = gd.IsDummy ? "" : (gd["sceneName"].AsString ?? "");
                    if (string.IsNullOrEmpty(rsc)) rsc = sceneName;

                    string dedup = $"georock|{rid}";
                    if (!seenKeys.Add(dedup)) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = "rosary",
                        Name = goName,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = new TrackRecord { Kind = "geoRock", Scene = rsc, Id = rid },
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });
                }
                // G. RosaryCache* (including RosaryCacheString which expands hitStates by maxHits-1 in Awake)
                else if (cls.StartsWith("RosaryCache", StringComparison.Ordinal))
                {
                    if (!TryGetPersistentInfo(bf["persistent"], gp, out var pinfo)) continue;

                    // Skip stripped/empty developer-leftover stubs (e.g. Ant_05b rosary_shrine_small) that drop 0 currency
                    // and have neither a Breakable nor a regularDish visual reference (RosaryCacheString uses bead physics instead).
                    if (cls != "RosaryCacheString")
                    {
                        var flingArr = bf["flingOnStateChange"]["Array"];
                        int flingCount = flingArr.IsDummy ? 0 : flingArr.Children.Count;
                        long breakerPid = bf["breaker"].IsDummy ? 0 : bf["breaker"]["m_PathID"].AsLong;
                        bool missingShrineDish = cls == "RosaryCacheShrine" &&
                            !bf["regularDish"].IsDummy &&
                            bf["regularDish"]["m_PathID"].AsLong == 0;
                        if ((flingCount == 0 && breakerPid == 0) || missingShrineDish)
                            continue;
                    }

                    var hsArr = bf["hitStates"]["Array"];
                    int stateCount = hsArr.IsDummy ? 0 : hsArr.Children.Count;
                    int maxHits = (cls == "RosaryCacheString" && !bf["maxHits"].IsDummy) ? bf["maxHits"].AsInt : -1;
                    int doneVal = ComputeRosaryCacheDoneVal(cls, stateCount, maxHits);
                    string dedup = $"rc|{pinfo.Id}";
                    if (!seenKeys.Add(dedup)) continue;

                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = "rosary",
                        Name = goName,
                        Go = goName,
                        X = Round2(wx),
                        Y = Round2(wy),
                        Track = new TrackRecord
                        {
                            Kind = pinfo.IsBool ? "pBool" : "pInt",
                            Scene = pinfo.Scene,
                            Id = pinfo.Id,
                            Mode = "ge",
                            DoneVal = doneVal,
                        },
                        Conds = conds,
                        Act = DetectActHint(conds),
                    });
                }
                // H. Permanent loose GeoControl Rosaries (clustered below)
                else if (cls == "GeoControl")
                {
                    if (TryGetPersistentInfo(null, gp, out var pinfo) && pinfo.IsBool)
                        looseGeoBeads.Add((wx, wy, pinfo.Scene, pinfo.Id, conds));
                }
                // I. Physical functional facilities (ShopOwner / SimpleShopMenuOwner / SimpleQuestsShopOwner / BayBoatbugShop / Spa water)
                //    Used to snap native MapPin POIs to their true physical world coordinates & safe landing spots.
                else if (cls == "ShopOwner" || cls == "ShopOwnerBase" || cls == "SimpleShopMenuOwner"
                    || cls == "SimpleQuestsShopOwner" || cls == "BayBoatbugShop")
                {
                    string titleKey = (!bf["shopTitle"].IsDummy && !bf["shopTitle"]["Key"].IsDummy)
                        ? (bf["shopTitle"]["Key"].AsString ?? "")
                        : "";
                    bool isMapper = titleKey.Contains("mapper", StringComparison.OrdinalIgnoreCase)
                        || titleKey.Contains("shakra", StringComparison.OrdinalIgnoreCase)
                        || goName.StartsWith("Mapper", StringComparison.OrdinalIgnoreCase);
                    string fKind = cls == "BayBoatbugShop"
                        ? "shop"
                        : (isMapper ? "mapper" : "shop");
                    string dedup = $"fac|{fKind}|{Math.Round(wx, 1)}|{Math.Round(wy, 1)}";
                    if (seenKeys.Add(dedup))
                    {
                        room.Facilities.Add(new RawFacilityData
                        {
                            Kind = fKind,
                            Name = goName,
                            X = Round2(wx),
                            Y = Round2(wy),
                            Conds = conds,
                        });
                    }
                }
                else if (cls == "SurfaceWaterRegion" && !bf["useSpaAnims"].IsDummy && bf["useSpaAnims"].AsBool)
                {
                    string dedup = $"fac|spa|{Math.Round(wx, 1)}|{Math.Round(wy, 1)}";
                    if (seenKeys.Add(dedup))
                    {
                        room.Facilities.Add(new RawFacilityData
                        {
                            Kind = "spa",
                            Name = goName,
                            X = Round2(wx),
                            Y = Round2(wy),
                            Conds = conds,
                        });
                    }
                }
                else if (cls.StartsWith("EnemyDeathEffects", StringComparison.Ordinal))
                {
                    var wishConds = conds.Count > 0 ? conds : null;
                    if (TryResolveAssetPPtr(bf["journalRecord"], externals, assetIndex, out var jrMeta)
                        && !string.IsNullOrEmpty(jrMeta.Name))
                    {
                        room.WishSources.Add(new RawWishSourceData
                        {
                            Kind = "journal",
                            Key = jrMeta.Name,
                            X = Round2(wx),
                            Y = Round2(wy),
                            Conds = wishConds,
                        });
                    }

                    bool disabledQuestDrops = !bf["disabledSpecialQuestDrops"].IsDummy && bf["disabledSpecialQuestDrops"].AsBool;
                    if (!disabledQuestDrops)
                    {
                        void AppendCorpseDrops(AssetTypeValueField prefabPtr)
                        {
                            if (!TryResolveAssetPPtr(prefabPtr, externals, assetIndex, out var corpseMeta)
                                || corpseMeta.CorpseWishDrops == null)
                                return;
                            for (int ci = 0; ci < corpseMeta.CorpseWishDrops.Count; ci++)
                            {
                                var drop = corpseMeta.CorpseWishDrops[ci];
                                room.WishSources.Add(new RawWishSourceData
                                {
                                    Kind = drop.Kind,
                                    Key = drop.Key,
                                    X = Round2(wx),
                                    Y = Round2(wy),
                                    Conds = wishConds,
                                });
                            }
                        }

                        AppendCorpseDrops(bf["corpsePrefab"]);
                        var altCorpses = bf["altCorpses"]["Array"];
                        if (!altCorpses.IsDummy)
                        {
                            for (int ai = 0; ai < altCorpses.Children.Count; ai++)
                                AppendCorpseDrops(altCorpses[ai]["CorpsePrefab"]);
                        }
                    }
                }
                else if (cls == "HealthManager")
                {
                    var wishConds = conds.Count > 0 ? conds : null;
                    void AppendHealthDropPPtr(AssetTypeValueField itemPtr)
                    {
                        if (!TryResolveAssetPPtr(itemPtr, externals, assetIndex, out var dropMeta)
                            || string.IsNullOrEmpty(dropMeta.Name))
                            return;
                        string dmCls = dropMeta.ClassName ?? "";
                        if (dmCls.Contains("Quest", StringComparison.OrdinalIgnoreCase))
                        {
                            room.WishSources.Add(new RawWishSourceData
                            {
                                Kind = "quest_drop",
                                Key = dropMeta.Name,
                                X = Round2(wx),
                                Y = Round2(wy),
                                Conds = wishConds,
                            });
                        }
                        else if (dmCls.StartsWith("CollectableItem", StringComparison.Ordinal)
                            && !string.Equals(dmCls, "CurrencyCollectable", StringComparison.Ordinal))
                        {
                            room.WishSources.Add(new RawWishSourceData
                            {
                                Kind = "item_drop",
                                Key = dropMeta.Name,
                                X = Round2(wx),
                                Y = Round2(wy),
                                Conds = wishConds,
                            });
                        }
                    }

                    var dropGroups = bf["itemDropGroups"]["Array"];
                    if (!dropGroups.IsDummy)
                    {
                        for (int gi2 = 0; gi2 < dropGroups.Children.Count; gi2++)
                        {
                            var drops = dropGroups[gi2]["Drops"]["Array"];
                            if (drops.IsDummy) continue;
                            for (int di2 = 0; di2 < drops.Children.Count; di2++)
                                AppendHealthDropPPtr(drops[di2]["item"]);
                        }
                    }
                    var flatDrops = bf["_itemDrops"]["Array"];
                    if (!flatDrops.IsDummy)
                    {
                        for (int di2 = 0; di2 < flatDrops.Children.Count; di2++)
                            AppendHealthDropPPtr(flatDrops[di2]["item"]);
                    }
                }
                else if (cls == "SpecialQuestItemVariant")
                {
                    bool inactive = !bf["isInactive"].IsDummy && bf["isInactive"].AsBool;
                    if (!inactive
                        && TryResolveAssetPPtr(bf["activeQuest"], externals, assetIndex, out var qMeta)
                        && !string.IsNullOrEmpty(qMeta.Name))
                    {
                        room.WishSources.Add(new RawWishSourceData
                        {
                            Kind = "quest_drop",
                            Key = qMeta.Name,
                            X = Round2(wx),
                            Y = Round2(wy),
                            Conds = conds.Count > 0 ? conds : null,
                        });
                    }
                }

                // ReelbugSource & its subclasses (SurfaceWaterRegion / LavaBox) — run independently so spa water can also be checked if fishable
                if (cls == "ReelbugSource" || cls == "SurfaceWaterRegion" || cls == "LavaBox")
                {
                    bool hasReelbugSchema = !bf["rejectReelbugLure"].IsDummy || !bf["reelbugGroup"].IsDummy || !bf["reelbugGroupPersistent"].IsDummy;
                    bool rejected = !bf["rejectReelbugLure"].IsDummy && bf["rejectReelbugLure"].AsBool;
                    if (hasReelbugSchema && !rejected)
                    {
                        var catches = new List<FishingCatchEntry>();
                        var seenCatch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        // Native Reelbug.LureTypes: -1 = Any, 0 = Basic, 1 = Lava, 2 = Lifeblood
                        int spotLure = cls == "LavaBox" ? 1 : -1;

                        void AppendGroup(AssetTypeValueField grpPtr, bool isPersistent)
                        {
                            if (!TryResolveAssetPPtr(grpPtr, externals, assetIndex, out var grpMeta))
                                return;
                            if (grpMeta.ReelbugEntries != null)
                            {
                                for (int ei = 0; ei < grpMeta.ReelbugEntries.Count; ei++)
                                {
                                    var e = grpMeta.ReelbugEntries[ei];
                                    if (string.IsNullOrEmpty(e.ItemName) || !seenCatch.Add(e.ItemName))
                                        continue;
                                    if (e.LureType > spotLure)
                                        spotLure = e.LureType;
                                    catches.Add(new FishingCatchEntry
                                    {
                                        ItemName = e.ItemName,
                                        RequiredLureType = e.LureType,
                                        IsPersistent = isPersistent,
                                    });
                                }
                            }
                            else if (!string.Equals(grpMeta.ClassName, "ReelbugGroup", StringComparison.Ordinal)
                                && !string.IsNullOrEmpty(grpMeta.LinkedItemName)
                                && seenCatch.Add(grpMeta.LinkedItemName))
                            {
                                if (grpMeta.LureType > spotLure)
                                    spotLure = grpMeta.LureType;
                                catches.Add(new FishingCatchEntry
                                {
                                    ItemName = grpMeta.LinkedItemName,
                                    RequiredLureType = grpMeta.LureType,
                                    IsPersistent = isPersistent,
                                });
                            }
                        }

                        AppendGroup(bf["reelbugGroup"], isPersistent: false);
                        AppendGroup(bf["reelbugGroupPersistent"], isPersistent: true);

                        TrackRecord pTrack = null;
                        if (TryGetPersistentInfo(bf["caughtReelbugPersistent"], gp, out var fpInfo) && !string.IsNullOrEmpty(fpInfo.Id))
                        {
                            pTrack = new TrackRecord
                            {
                                Kind = "pBool",
                                Scene = fpInfo.Scene,
                                Id = fpInfo.Id,
                            };
                        }

                        // Only emit spots that actually yield real fish/items or track a persistent catch
                        // (filters out No Reelbugs / Junk-only pools such as belltown_room_spare & mosstown_02c).
                        if (catches.Count > 0 || pTrack != null)
                        {
                            room.FishingSpots.Add(new RawFishingSpotData
                            {
                                Name = goName,
                                X = Round2(wx),
                                Y = Round2(wy),
                                RequiredLureType = spotLure,
                                Catches = catches,
                                PersistentTrack = pTrack,
                            });
                        }
                    }
                }
            }

            // J. Behavior-primitive FSM collectibles (e.g. Chest Control with currency/shard FSM ints,
            //    SpawnAndFlingShellShards shard deposits, and SavedItemGet* craft pickups / map machines)
            bool HasNearbyCollectible(float tx, float ty, float radiusSq)
            {
                for (int ci = 0; ci < room.Collectibles.Count; ci++)
                {
                    var existing = room.Collectibles[ci];
                    float dx = existing.X - tx;
                    float dy = existing.Y - ty;
                    if (dx * dx + dy * dy <= radiusSq)
                        return true;
                }
                return false;
            }

            byte[] fsmScratchBuf = null;
            foreach (var kv in fsmInfosByGo)
            {
                long gp = kv.Key;
                if (coveredGoPids.Contains(gp)) continue;

                bool goExists = gos.TryGetValue(gp, out var gi);
                string goName = goExists ? gi.Name : "";
                if (IsExcludedNpcOrMechanismFsm(goName, "")) continue;

                bool hasP = TryGetPersistentInfo(null, gp, out var pinfo);
                string lowGo = (goName ?? "").ToLowerInvariant();
                if (!hasP && !lowGo.Contains("craft") && !lowGo.Contains("map machine") && !lowGo.Contains("pickup")
                    && !lowGo.Contains("chest") && !lowGo.Contains("fossil") && !lowGo.Contains("shrine"))
                    continue;

                float wx = 0f, wy = 0f;
                if (goToTr.TryGetValue(gp, out long trPid))
                {
                    var wt = getWorld(trPid);
                    wx = wt.Wx;
                    wy = wt.Wy;
                }
                var conds = CollectConditions(gp);
                bool skipDisabledNonWishFsm = goExists && ShouldSkipDisabledCollectible("PlayMakerFSM", gi.Active, conds.Count);
                var finfos = kv.Value;

                for (int fi = 0; fi < finfos.Count; fi++)
                {
                    var finfo = finfos[fi];
                    if (finfo.ByteSize > 0 && finfo.ByteSize <= 2 * 1024 * 1024)
                    {
                        int byteSize = (int)finfo.ByteSize;
                        if (fsmScratchBuf == null || fsmScratchBuf.Length < byteSize)
                            fsmScratchBuf = new byte[byteSize];
                        af.file.Reader.Position = finfo.GetAbsoluteByteOffset(af.file);
                        int totalRead = 0;
                        while (totalRead < byteSize)
                        {
                            int n = af.file.Reader.BaseStream.Read(fsmScratchBuf, totalRead, byteSize - totalRead);
                            if (n <= 0) break;
                            totalRead += n;
                        }
                        if (totalRead > 0 && !RawBytesContainAnyBranchJNeedle(fsmScratchBuf, totalRead))
                            continue;
                    }

                    var fbf = SafeGetBaseField(am, af, finfo);
                    if (fbf == null) continue;
                    string fsmName = fbf["fsm"]["name"].AsString ?? "";
                    if (IsExcludedNpcOrMechanismFsm(goName, fsmName)) continue;

                    bool hasSavedItemGet = false;
                    bool hasCollectableItemCollect = false;
                    bool hasFlingCurrency = false;
                    bool hasSpawnShards = false;
                    var statesArr = fbf["fsm"]["states"]["Array"];
                    if (!statesArr.IsDummy)
                    {
                        for (int si = 0; si < statesArr.Children.Count; si++)
                        {
                            var anArr = statesArr[si]["actionData"]["actionNames"]["Array"];
                            if (anArr.IsDummy) continue;
                            for (int ai = 0; ai < anArr.Children.Count; ai++)
                            {
                                string an = anArr[ai].AsString;
                                if (string.IsNullOrEmpty(an)) continue;
                                if (an.Contains("SavedItemGet", StringComparison.Ordinal))
                                    hasSavedItemGet = true;
                                else if (an.Contains("CollectableItemCollect", StringComparison.Ordinal))
                                    hasCollectableItemCollect = true;
                                if (an.Contains("SpawnAndFlingShellShards", StringComparison.Ordinal))
                                {
                                    hasSpawnShards = true;
                                    hasFlingCurrency = true;
                                }
                                else if (an.Contains("FlingObjectsFromGlobalPool", StringComparison.Ordinal))
                                {
                                    hasFlingCurrency = true;
                                }
                            }
                        }
                    }

                    // J1. Persistent Currency Chest / Shell Shard Fossil (skip editor-disabled stubs without conditions)
                    if (!skipDisabledNonWishFsm && hasP && fsmName == "Chest Control")
                    {
                        int geoTotal = 0;
                        int shardTotal = 0;
                        var intVars = fbf["fsm"]["variables"]["intVariables"]["Array"];
                        if (!intVars.IsDummy)
                        {
                            for (int vi = 0; vi < intVars.Children.Count; vi++)
                            {
                                string vName = intVars[vi]["name"].AsString ?? "";
                                int vVal = intVars[vi]["value"].AsInt;
                                if (vVal <= 0) continue;
                                if (vName.Contains("Geo", StringComparison.OrdinalIgnoreCase))
                                    geoTotal += vVal;
                                else if (vName.Contains("Shard", StringComparison.OrdinalIgnoreCase))
                                    shardTotal += vVal;
                            }
                        }

                        string cat = ClassifyChestCurrency(geoTotal, shardTotal);
                        if (cat != null && !HasNearbyCollectible(wx, wy, 0.6f * 0.6f) && seenKeys.Add($"fsm_chest|{pinfo.Id}"))
                        {
                            room.Collectibles.Add(new RawCollectibleItem
                            {
                                Scene = sceneName,
                                Cat = cat,
                                Name = goName,
                                Go = goName,
                                X = Round2(wx),
                                Y = Round2(wy),
                                Track = new TrackRecord { Kind = pinfo.IsBool ? "pBool" : "pInt", Scene = pinfo.Scene, Id = pinfo.Id },
                                Conds = conds,
                                Act = DetectActHint(conds),
                            });
                        }
                    }
                    else if (!skipDisabledNonWishFsm && hasP && (hasSpawnShards || (hasFlingCurrency && (lowGo.Contains("shard") || lowGo.Contains("fossil")))))
                    {
                        if (!HasNearbyCollectible(wx, wy, 0.6f * 0.6f) && seenKeys.Add($"fsm_shard|{pinfo.Id}"))
                        {
                            room.Collectibles.Add(new RawCollectibleItem
                            {
                                Scene = sceneName,
                                Cat = "shards",
                                Name = goName,
                                Go = goName,
                                X = Round2(wx),
                                Y = Round2(wy),
                                Track = new TrackRecord { Kind = pinfo.IsBool ? "pBool" : "pInt", Scene = pinfo.Scene, Id = pinfo.Id },
                                Conds = conds,
                                Act = DetectActHint(conds),
                            });
                        }
                    }

                    // J2. Static Interactive SavedItemGet* Pickup / Map Machine & CollectableItemCollect Wish Pickups (e.g. Shell Flower)
                    if (hasSavedItemGet || hasCollectableItemCollect)
                    {
                        AssetMeta itemMeta = default;
                        bool foundItem = false;

                        bool IsCollectibleAssetClass(string mc)
                        {
                            if (string.IsNullOrEmpty(mc)) return false;
                            return mc.StartsWith("ToolItem", StringComparison.Ordinal)
                                || mc.StartsWith("ToolCrest", StringComparison.Ordinal)
                                || mc.StartsWith("CollectableRelic", StringComparison.Ordinal)
                                || mc.StartsWith("CollectableItem", StringComparison.Ordinal)
                                || mc == "PlayerDataBoolCollectable"
                                || mc == "PlayerDataCollectable";
                        }

                        var objVars = fbf["fsm"]["variables"]["objectVariables"]["Array"];
                        if (!objVars.IsDummy)
                        {
                            for (int vi = 0; vi < objVars.Children.Count && !foundItem; vi++)
                            {
                                if (TryResolveAssetPPtr(objVars[vi]["value"], externals, assetIndex, out var cand) && IsCollectibleAssetClass(cand.ClassName))
                                {
                                    itemMeta = cand;
                                    foundItem = true;
                                }
                            }
                        }

                        if (!foundItem && !statesArr.IsDummy)
                        {
                            for (int si = 0; si < statesArr.Children.Count && !foundItem; si++)
                            {
                                var ad = statesArr[si]["actionData"];
                                var uoArr = ad["unityObjectParams"]["Array"];
                                if (!uoArr.IsDummy)
                                {
                                    for (int ui = 0; ui < uoArr.Children.Count && !foundItem; ui++)
                                    {
                                        if (TryResolveAssetPPtr(uoArr[ui], externals, assetIndex, out var cand) && IsCollectibleAssetClass(cand.ClassName))
                                        {
                                            itemMeta = cand;
                                            foundItem = true;
                                        }
                                    }
                                }

                                var foArr = ad["fsmObjectParams"]["Array"];
                                if (!foundItem && !foArr.IsDummy)
                                {
                                    for (int fui = 0; fui < foArr.Children.Count && !foundItem; fui++)
                                    {
                                        if (TryResolveAssetPPtr(foArr[fui]["value"], externals, assetIndex, out var cand) && IsCollectibleAssetClass(cand.ClassName))
                                        {
                                            itemMeta = cand;
                                            foundItem = true;
                                        }
                                    }
                                }
                            }
                        }

                        if (foundItem)
                        {
                            bool effHasP = hasP;
                            PersistentInfo effPinfo = pinfo;
                            if (!effHasP && hasCollectableItemCollect
                                && goToTr.TryGetValue(gp, out long selfTrPid)
                                && trs.TryGetValue(selfTrPid, out var selfTr)
                                && selfTr.FatherPid != 0
                                && trs.TryGetValue(selfTr.FatherPid, out var parentTr))
                            {
                                effHasP = TryGetPersistentInfo(null, parentTr.GoPid, out effPinfo);
                            }

                            TrackRecord track;
                            if (!string.IsNullOrEmpty(itemMeta.PdBool))
                                track = new TrackRecord { Kind = "pdBool", Field = itemMeta.PdBool };
                            else if (effHasP)
                                track = new TrackRecord { Kind = effPinfo.IsBool ? "pBool" : "pInt", Scene = effPinfo.Scene, Id = effPinfo.Id, ItemName = itemMeta.Name };
                            else
                                track = new TrackRecord { Kind = "savedItem", ItemName = itemMeta.Name };

                            if (hasCollectableItemCollect && !hasSavedItemGet)
                            {
                                string wishDedup = $"fsm_wish_item|{itemMeta.Name}|{Math.Round(wx, 1)}|{Math.Round(wy, 1)}";
                                if (seenKeys.Add(wishDedup))
                                {
                                    room.WishSources.Add(new RawWishSourceData
                                    {
                                        Kind = "item_drop",
                                        Key = itemMeta.Name,
                                        X = Round2(wx),
                                        Y = Round2(wy),
                                        Track = track,
                                        Conds = conds.Count > 0 ? conds : null,
                                    });
                                }
                            }
                            else if (!skipDisabledNonWishFsm)
                            {
                                string cat = ClassifyCollectible(itemMeta.Name, itemMeta.ClassName, goName, "pickup");
                                if (cat != null && !HasNearbyCollectible(wx, wy, 2.0f * 2.0f))
                                {
                                    string dedup = $"fsm_item|{itemMeta.Name}|{Math.Round(wx, 1)}|{Math.Round(wy, 1)}";
                                    if (seenKeys.Add(dedup))
                                    {
                                        room.Collectibles.Add(new RawCollectibleItem
                                        {
                                            Scene = sceneName,
                                            Cat = cat,
                                            Name = itemMeta.Name,
                                            Go = goName,
                                            X = Round2(wx),
                                            Y = Round2(wy),
                                            Track = track,
                                            Conds = conds,
                                            Act = DetectActHint(conds),
                                        });
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // Cluster nearby loose permanent GeoControl beads within 7.5 world units
            if (looseGeoBeads.Count > 0)
            {
                bool[] used = new bool[looseGeoBeads.Count];
                var q = new Stack<int>();
                for (int i = 0; i < looseGeoBeads.Count; i++)
                {
                    if (used[i]) continue;
                    used[i] = true;
                    var cluster = new List<int> { i };
                    q.Push(i);
                    while (q.Count > 0)
                    {
                        int cur = q.Pop();
                        float cx = looseGeoBeads[cur].x, cy = looseGeoBeads[cur].y;
                        for (int j = 0; j < looseGeoBeads.Count; j++)
                        {
                            if (used[j]) continue;
                            float dx = looseGeoBeads[j].x - cx;
                            float dy = looseGeoBeads[j].y - cy;
                            if (dx * dx + dy * dy <= 7.5f * 7.5f)
                            {
                                used[j] = true;
                                cluster.Add(j);
                                q.Push(j);
                            }
                        }
                    }

                    double sumX = 0, sumY = 0;
                    var idSet = new HashSet<string>(StringComparer.Ordinal);
                    foreach (int idx in cluster)
                    {
                        sumX += looseGeoBeads[idx].x;
                        sumY += looseGeoBeads[idx].y;
                        idSet.Add(looseGeoBeads[idx].id);
                    }
                    var ids = idSet.OrderBy(s => s, StringComparer.Ordinal).ToList();
                    var first = looseGeoBeads[cluster[0]];
                    room.Collectibles.Add(new RawCollectibleItem
                    {
                        Scene = sceneName,
                        Cat = "rosary",
                        Name = $"念珠堆 ({ids.Count}颗)",
                        Go = ids[0],
                        X = Round2(sumX / cluster.Count),
                        Y = Round2(sumY / cluster.Count),
                        Track = new TrackRecord { Kind = "pBoolAll", Scene = first.sc, Ids = ids },
                        Conds = first.conds,
                        Act = DetectActHint(first.conds),
                    });
                }
            }

            // Populate stage/progression conditions on extracted RestBenches from the current AssetsFile only
            if (room.Benches != null && benchStartIdx < room.Benches.Count)
            {
                for (int bi = Math.Max(0, benchStartIdx); bi < room.Benches.Count; bi++)
                {
                    var b = room.Benches[bi];
                    if (b.GoPid == 0) continue;
                    var bConds = CollectConditions(b.GoPid);
                    if (bConds.Count > 0)
                    {
                        b.Conds = bConds;
                        room.Benches[bi] = b;
                    }
                }
            }

            // Populate dynamic persistence tracking on breakable walls & gates (self -> ancestors -> parent's children)
            if (room.Barriers != null && barrierStartIdx < room.Barriers.Count)
            {
                var childrenByTr = new Dictionary<long, List<long>>();
                foreach (var tkv in trs)
                {
                    long f = tkv.Value.FatherPid;
                    if (f == 0) continue;
                    if (!childrenByTr.TryGetValue(f, out var cl))
                    {
                        cl = new List<long>(4);
                        childrenByTr[f] = cl;
                    }
                    cl.Add(tkv.Key);
                }

                for (int bi = Math.Max(0, barrierStartIdx); bi < room.Barriers.Count; bi++)
                {
                    var br = room.Barriers[bi];
                    if (br.GoPid == 0) continue;

                    TrackRecord foundTrack = null;
                    if (TryGetPersistentInfo(null, br.GoPid, out var selfPi))
                    {
                        foundTrack = new TrackRecord
                        {
                            Kind = selfPi.IsBool ? "pBool" : "pInt",
                            Scene = selfPi.Scene,
                            Id = selfPi.Id,
                            Mode = "ge",
                            DoneVal = 1,
                        };
                    }

                    var bConds = CollectConditions(br.GoPid);
                    if (foundTrack == null && goToTr.TryGetValue(br.GoPid, out long startTr))
                    {
                        long cur = trs.TryGetValue(startTr, out var stInfo) ? stInfo.FatherPid : 0;
                        int depth = 0;
                        var seenTr = new HashSet<long>();
                        while (cur != 0 && seenTr.Add(cur) && trs.TryGetValue(cur, out var ancTr) && depth < 6)
                        {
                            if (TryGetPersistentInfo(null, ancTr.GoPid, out var ancPi))
                            {
                                foundTrack = new TrackRecord
                                {
                                    Kind = ancPi.IsBool ? "pBool" : "pInt",
                                    Scene = ancPi.Scene,
                                    Id = ancPi.Id,
                                    Mode = "ge",
                                    DoneVal = 1,
                                };
                                break;
                            }
                            if (childrenByTr.TryGetValue(cur, out var sibs))
                            {
                                for (int si = 0; si < sibs.Count; si++)
                                {
                                    if (!trs.TryGetValue(sibs[si], out var sibTr)) continue;
                                    if (TryGetPersistentInfo(null, sibTr.GoPid, out var sibPi))
                                    {
                                        foundTrack = new TrackRecord
                                        {
                                            Kind = sibPi.IsBool ? "pBool" : "pInt",
                                            Scene = sibPi.Scene,
                                            Id = sibPi.Id,
                                            Mode = "ge",
                                            DoneVal = 1,
                                        };
                                        break;
                                    }
                                }
                                if (foundTrack != null) break;
                            }
                            cur = ancTr.FatherPid;
                            depth++;
                        }
                    }

                    br.Track = foundTrack;
                    br.Conds = bConds.Count > 0 ? bConds : null;
                    br.Tracked = foundTrack != null || bConds.Count > 0;
                }
            }
        }

        private static void AppendLostFleas(
            Dictionary<string, ExtractedRoom> rooms,
            Dictionary<string, (int x, int y)> worldPos,
            Dictionary<string, int> sceneToRid,
            Dictionary<string, string> rawSceneNames,
            int OX, int OY, int TH,
            List<ItemRecord> itemsOut)
        {
            var fleaSpecs = new List<(string field, string sceneGuess)>();
            foreach (string ff in GetKnownFleaFields())
                fleaSpecs.Add((ff, ff.Substring("SavedFlea_".Length).ToLowerInvariant()));
            fleaSpecs.Add(("uncagedGiantFlea", "arborium_08"));

            foreach (var spec in fleaSpecs)
            {
                string sc = spec.sceneGuess;
                if (!rooms.ContainsKey(sc))
                {
                    int lastUs = sc.LastIndexOf('_');
                    if (lastUs > 0)
                    {
                        string alt = sc.Substring(0, lastUs);
                        if (rooms.ContainsKey(alt)) sc = alt;
                        else continue;
                    }
                    else
                    {
                        continue;
                    }
                }

                if (!worldPos.TryGetValue(sc, out var pos)) continue;
                var r = rooms[sc];
                float fx, fy;
                string fgo;
                if (r.HasFleaAnchor)
                {
                    fx = r.FleaAnchorX;
                    fy = r.FleaAnchorY;
                    fgo = r.FleaAnchorGo;
                }
                else
                {
                    fx = Round2(r.TmOx + r.TmW * 0.5);
                    fy = Round2(r.TmOy + r.TmH * 0.5);
                    fgo = "Flea";
                }

                ComputeSafeLanding(r, fx, fy, out float sx, out float sy);
                itemsOut.Add(new ItemRecord
                {
                    Rid = sceneToRid[sc],
                    SceneLower = sc,
                    RawScene = rawSceneNames.TryGetValue(sc, out var rawSc) ? rawSc : sc,
                    Cat = "flea",
                    Name = spec.field,
                    Go = fgo,
                    Act = "All",
                    Lx = fx,
                    Ly = fy,
                    Mx = Round2(pos.x + fx - OX),
                    My = Round2(TH - (pos.y + fy - OY)),
                    SafeX = sx,
                    SafeY = sy,
                    Track = new TrackRecord { Kind = "pdBool", Field = spec.field },
                    Conds = new List<ConditionRecord>(),
                });
            }
        }
    }
}
