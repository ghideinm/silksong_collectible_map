using System;
using System.Collections.Generic;
using System.IO;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace SilksongCollectibleMap
{
    internal static partial class TerrainCacheBuilder
    {
        private static string FindAddressablesPlatformDir(string aaRoot)
        {
            foreach (string sub in Directory.GetDirectories(aaRoot))
            {
                if (Directory.Exists(Path.Combine(sub, "scenes_scenes_scenes")))
                    return sub;
            }
            return null;
        }

        private static Dictionary<long, string> LoadMonoScriptMap(string msBundlePath)
        {
            var map = new Dictionary<long, string>();
            var am = new AssetsManager();
            try
            {
                var bun = am.LoadBundleFile(msBundlePath, true);
                var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
                for (int i = 0; i < dirs.Count; i++)
                {
                    if ((dirs[i].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(bun, i, false);
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoScript))
                    {
                        var bf = SafeGetBaseField(am, af, info);
                        if (bf != null)
                        {
                            var nameField = bf["m_ClassName"];
                            if (!nameField.IsDummy)
                                map[info.PathId] = nameField.AsString;
                        }
                    }
                }
            }
            finally
            {
                am.UnloadAll(true);
            }
            return map;
        }

        /// <summary>
        /// Reads every vanilla <c>Bench Pin*</c> MapPin in maps_assets_all.bundle together with its parent map scene
        /// and the visibility conditions derived from its DeactivatePlayerDataTest.
        /// </summary>
        internal static List<VanillaBenchPinCond> LoadVanillaBenchPinConditions(
            string mapsBundlePath,
            Dictionary<long, string> msMap,
            Action<string> logInfo)
        {
            var result = new List<VanillaBenchPinCond>();
            if (string.IsNullOrEmpty(mapsBundlePath) || !File.Exists(mapsBundlePath) || msMap == null) return result;

            var am = new AssetsManager();
            try
            {
                var bun = am.LoadBundleFile(mapsBundlePath, true);
                var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
                for (int di = 0; di < dirs.Count; di++)
                {
                    if ((dirs[di].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(bun, di, false);
                    var st = af.file.Metadata.ScriptTypes;
                    int stCount = st != null ? st.Count : 0;

                    var goNames = new Dictionary<long, string>();
                    foreach (var gi in af.file.GetAssetsOfType(AssetClassID.GameObject))
                    {
                        var bf = SafeGetBaseField(am, af, gi);
                        if (bf != null) goNames[gi.PathId] = bf["m_Name"].AsString ?? "";
                    }

                    var trFather = new Dictionary<long, (long GoPid, long FatherPid)>();
                    var goToTr = new Dictionary<long, long>();
                    foreach (var ti in af.file.GetAssetsOfType(AssetClassID.Transform))
                    {
                        var bf = SafeGetBaseField(am, af, ti);
                        if (bf == null) continue;
                        long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                        trFather[ti.PathId] = (gp, bf["m_Father"]["m_PathID"].AsLong);
                        goToTr[gp] = ti.PathId;
                    }

                    var pinGos = new List<long>();
                    var deactGroupsByGo = new Dictionary<long, List<List<PdTestRecord>>>();
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                    {
                        ushort sidx = info.GetScriptIndex(af.file);
                        if (sidx == ushort.MaxValue || sidx >= stCount) continue;
                        if (!msMap.TryGetValue(st[sidx].PathId, out var cls)) continue;
                        if (cls != "MapPin" && cls != "DeactivatePlayerDataTest") continue;

                        var bf = SafeGetBaseField(am, af, info);
                        if (bf == null) continue;
                        long gp = bf["m_GameObject"]["m_PathID"].AsLong;
                        if (!goNames.TryGetValue(gp, out var goName) || !goName.StartsWith("Bench Pin", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (cls == "MapPin")
                        {
                            pinGos.Add(gp);
                            continue;
                        }

                        var groupsArr = bf["test"]["TestGroups"]["Array"];
                        if (groupsArr.IsDummy) continue;
                        var groups = new List<List<PdTestRecord>>();
                        foreach (var g in groupsArr.Children)
                        {
                            var testsArr = g["Tests"]["Array"];
                            if (testsArr.IsDummy) continue;
                            var tests = new List<PdTestRecord>();
                            foreach (var t in testsArr.Children)
                            {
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
                            if (tests.Count > 0) groups.Add(tests);
                        }
                        deactGroupsByGo[gp] = groups;
                    }

                    foreach (long gp in pinGos)
                    {
                        string parent = "";
                        if (goToTr.TryGetValue(gp, out long trPid) && trFather.TryGetValue(trPid, out var tr))
                        {
                            long cur = tr.FatherPid;
                            var seen = new HashSet<long>();
                            while (cur != 0 && seen.Add(cur) && trFather.TryGetValue(cur, out var ptr))
                            {
                                if (goNames.TryGetValue(ptr.GoPid, out var pn)
                                    && !string.Equals(pn, "Pin Layout", StringComparison.OrdinalIgnoreCase))
                                {
                                    parent = pn;
                                    break;
                                }
                                cur = ptr.FatherPid;
                            }
                        }

                        result.Add(new VanillaBenchPinCond
                        {
                            ParentLower = parent.ToLowerInvariant(),
                            PinNameLower = goNames[gp].ToLowerInvariant(),
                            Conds = deactGroupsByGo.TryGetValue(gp, out var dg) ? ConvertDeactivateTestToActiveConds(dg) : null,
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                logInfo?.Invoke($"[真实地形重建] 读取原版 Bench Pin 条件跳过: {ex.Message}");
            }
            finally
            {
                SafeUnload(am);
            }
            return result;
        }

        private static void LoadMapsGameObjectNames(string mapsBundlePath, Dictionary<string, string> outNames, Action<string> logInfo)
        {
            var am = new AssetsManager();
            try
            {
                var bun = am.LoadBundleFile(mapsBundlePath, true);
                var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
                for (int i = 0; i < dirs.Count; i++)
                {
                    if ((dirs[i].Flags & 4) == 0) continue;
                    var af = am.LoadAssetsFileFromBundle(bun, i, false);
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.GameObject))
                    {
                        var bf = SafeGetBaseField(am, af, info);
                        if (bf == null) continue;
                        string n = bf["m_Name"].AsString;
                        if (!string.IsNullOrEmpty(n) && !outNames.ContainsKey(n))
                            outNames[n] = n;
                    }
                }
            }
            catch (Exception ex)
            {
                logInfo?.Invoke($"[真实地形重建] 读取 maps_assets_all.bundle 跳过: {ex.Message}");
            }
            finally
            {
                SafeUnload(am);
            }
        }

        private static AssetTypeValueField SafeGetBaseField(AssetsManager am, AssetsFileInstance af, AssetFileInfo info)
        {
            try
            {
                return am.GetBaseField(af, info);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void SafeUnload(AssetsManager am)
        {
            try
            {
                am.UnloadAll(true);
            }
            catch (Exception)
            {
                // Ignore stream cleanup errors on bundle teardown
            }
        }

        private static ExtractedRoom ExtractSceneBundle(
            AssetsManager am,
            string bpath,
            string sceneKey,
            Dictionary<long, string> msMap,
            Dictionary<(string cabLower, long pathId), AssetMeta> assetIndex,
            Action<string> logInfo = null,
            Func<bool> shouldLogCollectibleStack = null)
        {
            var bun = am.LoadBundleFile(bpath, true);
            var dirs = bun?.file?.BlockAndDirInfo?.DirectoryInfos;
            var room = new ExtractedRoom { SceneKey = sceneKey };
            if (dirs == null) return room;

            for (int di = 0; di < dirs.Count; di++)
            {
                if ((dirs[di].Flags & 4) == 0) continue;
                var af = am.LoadAssetsFileFromBundle(bun, di, false);
                if (af?.file?.Metadata == null) continue;
                int benchStartIdx = room.Benches.Count;
                int barrierStartIdx = room.Barriers.Count;

                // Extract exact scene name from AssetBundle container
                foreach (var info in af.file.GetAssetsOfType(AssetClassID.AssetBundle))
                {
                    var bf = SafeGetBaseField(am, af, info);
                    if (bf == null) continue;
                    var arr = bf["m_Container"]["Array"];
                    if (!arr.IsDummy)
                    {
                        foreach (var elem in arr.Children)
                        {
                            string p = elem["first"].AsString;
                            if (!string.IsNullOrEmpty(p) && p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                            {
                                room.RawSceneFromContainer = Path.GetFileNameWithoutExtension(p);
                                break;
                            }
                        }
                    }
                }

                var goInfos = af.file.GetAssetsOfType(AssetClassID.GameObject);
                if (goInfos.Count == 0) continue;

                // Build GameObject & Transform cache
                var gos = new Dictionary<long, GoInfo>(goInfos.Count);
                foreach (var info in goInfos)
                {
                    var bf = SafeGetBaseField(am, af, info);
                    if (bf == null) continue;
                    gos[info.PathId] = new GoInfo
                    {
                        Name = bf["m_Name"].AsString ?? "",
                        Layer = bf["m_Layer"].AsInt,
                        Active = bf["m_IsActive"].AsBool,
                    };
                }

                var trInfos = af.file.GetAssetsOfType(AssetClassID.Transform);
                var trs = new Dictionary<long, TrInfo>(trInfos.Count);
                var goToTr = new Dictionary<long, long>(trInfos.Count);
                foreach (var info in trInfos)
                {
                    var bf = SafeGetBaseField(am, af, info);
                    if (bf == null) continue;
                    long goPid = bf["m_GameObject"]["m_PathID"].AsLong;
                    long fatherPid = bf["m_Father"]["m_PathID"].AsLong;
                    var lp = bf["m_LocalPosition"];
                    var ls = bf["m_LocalScale"];
                    var lr = bf["m_LocalRotation"];
                    float qx = lr["x"].AsFloat, qy = lr["y"].AsFloat, qz = lr["z"].AsFloat, qw = lr["w"].AsFloat;
                    float rz = (float)Math.Atan2(2.0 * (qw * qz + qx * qy), 1.0 - 2.0 * (qy * qy + qz * qz));
                    trs[info.PathId] = new TrInfo
                    {
                        GoPid = goPid,
                        FatherPid = fatherPid,
                        Lx = lp["x"].AsFloat,
                        Ly = lp["y"].AsFloat,
                        Sx = ls["x"].AsFloat,
                        Sy = ls["y"].AsFloat,
                        Rz = rz,
                    };
                    goToTr[goPid] = info.PathId;
                }

                var worldCache = new Dictionary<long, WorldTransform>(trInfos.Count);
                WorldTransform GetWorld(long trPid)
                {
                    if (worldCache.TryGetValue(trPid, out var cached)) return cached;
                    var chain = new List<long>(8);
                    var seen = new HashSet<long>();
                    long cur = trPid;
                    while (cur != 0 && trs.ContainsKey(cur) && seen.Add(cur))
                    {
                        chain.Add(cur);
                        cur = trs[cur].FatherPid;
                    }
                    double wx = 0, wy = 0, wsx = 1, wsy = 1, wrz = 0;
                    bool active = true;
                    for (int idx = chain.Count - 1; idx >= 0; idx--)
                    {
                        var t = trs[chain[idx]];
                        if (gos.TryGetValue(t.GoPid, out var gi) && !gi.Active) active = false;
                        double px = t.Lx * wsx;
                        double py = t.Ly * wsy;
                        if (Math.Abs(wrz) > 1e-4)
                        {
                            double c = Math.Cos(wrz), s = Math.Sin(wrz);
                            wx += px * c - py * s;
                            wy += px * s + py * c;
                        }
                        else
                        {
                            wx += px;
                            wy += py;
                        }
                        wsx *= t.Sx;
                        wsy *= t.Sy;
                        wrz += t.Rz;
                    }
                    var wt = new WorldTransform { Wx = (float)wx, Wy = (float)wy, Wsx = (float)wsx, Wsy = (float)wsy, Wrz = (float)wrz, Active = active };
                    worldCache[trPid] = wt;
                    return wt;
                }

                List<string> GetAncestorAndSelfNames(long trPid)
                {
                    var names = new List<string>(8);
                    var seen = new HashSet<long>();
                    long cur = trPid;
                    while (cur != 0 && trs.TryGetValue(cur, out var t) && seen.Add(cur))
                    {
                        if (gos.TryGetValue(t.GoPid, out var gi) && !string.IsNullOrEmpty(gi.Name))
                            names.Add(gi.Name);
                        cur = t.FatherPid;
                    }
                    return names;
                }

                // Pass 1: MonoBehaviours (fast pre-filter via ScriptTypes when available)
                var waterGoPids = new HashSet<long>();
                var hazardGoPids = new HashSet<long>();
                var colMbs = new List<CachedMono>();
                var fsmInfosByGo = new Dictionary<long, List<AssetFileInfo>>();
                var healthManagerGoPids = new HashSet<long>();
                var breakableGoPids = new HashSet<long>();
                var scriptTypes = af.file.Metadata.ScriptTypes;
                int scriptTypeCount = scriptTypes != null ? scriptTypes.Count : 0;

                var extMeta = af.file.Metadata.Externals;
                int extCount = extMeta != null ? extMeta.Count : 0;
                string[] externals = new string[extCount];
                for (int ei = 0; ei < extCount; ei++)
                    externals[ei] = Path.GetFileName(extMeta[ei].PathName ?? "").ToLowerInvariant();

                foreach (var info in af.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                {
                    // Fast class check via ScriptTypes (avoids decoding ~98% of MonoBehaviours!)
                    string cls = null;
                    ushort scriptIdx = info.GetScriptIndex(af.file);
                    if (scriptIdx != ushort.MaxValue && scriptIdx < scriptTypeCount)
                    {
                        var st = scriptTypes[scriptIdx];
                        long fastPid = st != null ? st.PathId : 0;
                        if (fastPid != 0)
                        {
                            if (!msMap.TryGetValue(fastPid, out cls))
                                continue;
                        }
                    }

                    AssetTypeValueField bf = null;
                    if (cls == null)
                    {
                        bf = SafeGetBaseField(am, af, info);
                        if (bf == null) continue;
                        long scrPid = bf["m_Script"]["m_PathID"].AsLong;
                        if (!msMap.TryGetValue(scrPid, out cls)) continue;
                    }

                    // For PlayMakerFSM: read only the 12-byte m_GameObject PPtr header without deserializing FSM TypeTree!
                    if (cls == "PlayMakerFSM")
                    {
                        long fsmGoPid;
                        if (bf != null)
                        {
                            fsmGoPid = bf["m_GameObject"]["m_PathID"].AsLong;
                        }
                        else
                        {
                            af.file.Reader.Position = info.GetAbsoluteByteOffset(af.file) + 4;
                            fsmGoPid = af.file.Reader.ReadInt64();
                        }
                        if (fsmGoPid != 0)
                        {
                            if (!fsmInfosByGo.TryGetValue(fsmGoPid, out var flist))
                            {
                                flist = new List<AssetFileInfo>(2);
                                fsmInfosByGo[fsmGoPid] = flist;
                            }
                            flist.Add(info);
                        }
                        continue;
                    }

                    if (cls == "HealthManager" || cls == "Breakable")
                    {
                        long targetGoPid;
                        if (bf != null)
                        {
                            targetGoPid = bf["m_GameObject"]["m_PathID"].AsLong;
                        }
                        else
                        {
                            af.file.Reader.Position = info.GetAbsoluteByteOffset(af.file) + 4;
                            targetGoPid = af.file.Reader.ReadInt64();
                        }
                        if (targetGoPid != 0)
                        {
                            if (cls == "HealthManager") healthManagerGoPids.Add(targetGoPid);
                            else breakableGoPids.Add(targetGoPid);
                        }
                        continue;
                    }

                    if (cls == "PlayMakerNPC")
                    {
                        long npcGoPid;
                        if (bf != null)
                        {
                            npcGoPid = bf["m_GameObject"]["m_PathID"].AsLong;
                        }
                        else
                        {
                            af.file.Reader.Position = info.GetAbsoluteByteOffset(af.file) + 4;
                            npcGoPid = af.file.Reader.ReadInt64();
                        }
                        if (npcGoPid != 0 && gos.TryGetValue(npcGoPid, out var npcGo)
                            && string.Equals(npcGo.Name, "Librarian", StringComparison.Ordinal)
                            && goToTr.TryGetValue(npcGoPid, out long npcTr))
                        {
                            var npcWt = GetWorld(npcTr);
                            if (npcWt.Active)
                            {
                                room.Facilities.Add(new RawFacilityData
                                {
                                    Kind = "shop",
                                    Name = "Librarian",
                                    X = Round2(npcWt.Wx),
                                    Y = Round2(npcWt.Wy),
                                });
                            }
                        }
                        continue;
                    }

                    bool isTerrain = TargetMonoClasses.Contains(cls);
                    bool isCollectible = IsCollectibleClass(cls);
                    if (!isTerrain && !isCollectible) continue;

                    if (bf == null)
                    {
                        bf = SafeGetBaseField(am, af, info);
                        if (bf == null) continue;
                    }

                    long goPid = bf["m_GameObject"]["m_PathID"].AsLong;
                    if (isCollectible)
                    {
                        colMbs.Add(new CachedMono
                        {
                            PathId = info.PathId,
                            ClassName = cls,
                            GoPid = goPid,
                            BaseField = bf,
                        });
                    }

                    if (!isTerrain) continue;
                    if (!goToTr.TryGetValue(goPid, out long trPid)) continue;
                    var wt = GetWorld(trPid);
                    gos.TryGetValue(goPid, out var goi);

                    if (cls == "tk2dTileMap")
                    {
                        int W = bf["width"].AsInt;
                        int H = bf["height"].AsInt;
                        var layersArr = bf["layers"]["Array"];
                        if (W <= 0 || H <= 0 || layersArr.IsDummy || layersArr.Children.Count == 0) continue;

                        if (!room.HasTilemap || (long)W * H > (long)room.TmW * room.TmH)
                        {
                            byte[] air = new byte[W * H];
                            for (int i = 0; i < air.Length; i++) air[i] = 1; // 1 = air, 0 = solid
                            int solidCount = 0;

                            var lay0 = layersArr[0];
                            int cols = lay0["numColumns"].AsInt;
                            int dx = lay0["divX"].AsInt;
                            int dy = lay0["divY"].AsInt;
                            var chunksArr = lay0["spriteChannel"]["chunks"]["Array"];
                            if (!chunksArr.IsDummy && cols > 0 && dx > 0 && dy > 0)
                            {
                                for (int ci = 0; ci < chunksArr.Children.Count; ci++)
                                {
                                    var sidsArr = chunksArr[ci]["spriteIds"]["Array"];
                                    if (sidsArr.IsDummy || sidsArr.Children.Count == 0) continue;
                                    int cx = ci % cols;
                                    int cy = ci / cols;
                                    int count = sidsArr.Children.Count;
                                    for (int k = 0; k < count; k++)
                                    {
                                        if (sidsArr[k].AsInt != -1)
                                        {
                                            int gx = cx * dx + (k % dx);
                                            int gy = cy * dy + (k / dx);
                                            if (gx >= 0 && gx < W && gy >= 0 && gy < H)
                                            {
                                                int idx = gy * W + gx;
                                                if (air[idx] != 0)
                                                {
                                                    air[idx] = 0;
                                                    solidCount++;
                                                }
                                            }
                                        }
                                    }
                                }
                            }

                            room.HasTilemap = true;
                            room.TmW = W;
                            room.TmH = H;
                            room.TmOx = Round2(wt.Wx);
                            room.TmOy = Round2(wt.Wy);
                            room.AirGrid = air;
                            room.AirCount = W * H - solidCount;
                        }
                    }
                    else if (cls == "TransitionPoint")
                    {
                        string target = (bf["targetScene"].AsString ?? "").Trim();
                        string entry = (bf["entryPoint"].AsString ?? "").Trim();
                        bool isDoor = bf["isADoor"].AsBool;
                        string tpName = (goi.Name ?? "").Trim();
                        if (!string.IsNullOrEmpty(target))
                        {
                            room.Transitions.Add(new TransitionData
                            {
                                Name = tpName,
                                X = Round2(wt.Wx),
                                Y = Round2(wt.Wy),
                                TargetLower = target.ToLowerInvariant(),
                                TargetRaw = target,
                                Entry = entry,
                                IsDoor = isDoor,
                                Active = wt.Active,
                            });
                        }

                        if (string.Equals(tpName, "door_fastTravelExit", StringComparison.OrdinalIgnoreCase))
                        {
                            room.Facilities.Add(new RawFacilityData
                            {
                                Kind = "bellway",
                                Name = tpName,
                                X = Round2(wt.Wx),
                                Y = Round2(wt.Wy),
                            });
                        }
                        else if (string.Equals(tpName, "door_tubeEnter", StringComparison.OrdinalIgnoreCase))
                        {
                            room.Facilities.Add(new RawFacilityData
                            {
                                Kind = "ventrica",
                                Name = tpName,
                                X = Round2(wt.Wx),
                                Y = Round2(wt.Wy),
                            });
                        }
                        else if (string.Equals(tpName, "door_arriveByBoat", StringComparison.OrdinalIgnoreCase))
                        {
                            room.Facilities.Add(new RawFacilityData
                            {
                                Kind = "boat",
                                Name = tpName,
                                X = Round2(wt.Wx),
                                Y = Round2(wt.Wy),
                            });
                        }
                    }
                    else if (cls == "RestBench")
                    {
                        IReadOnlyList<string> hierarchyNames = (wt.Active || !goi.Active)
                            ? Array.Empty<string>()
                            : GetAncestorAndSelfNames(trPid);
                        if (ShouldIncludeRestBench(wt.Active, goi.Active, hierarchyNames))
                        {
                            room.Benches.Add(new BenchData
                            {
                                Name = goi.Name ?? "RestBench",
                                X = Round2(wt.Wx),
                                Y = Round2(wt.Wy),
                                WorldActive = wt.Active,
                                GoPid = goPid,
                            });
                        }
                    }
                    else if (cls == "SceneAdditiveLoadConditional")
                    {
                        var sceneField = bf["sceneNameToLoad"];
                        string targetScene = sceneField.IsDummy ? "" : (sceneField.AsString ?? "").Trim();
                        var reposField = bf["repositionScene"];
                        bool reposition = !reposField.IsDummy && reposField.AsBool;
                        if (!string.IsNullOrEmpty(targetScene) && !reposition)
                        {
                            var condList = new List<ConditionRecord>();
                            var cond = SimplifyPdTest(bf["tests"], negate: false);
                            if (cond != null)
                                condList.Add(cond);
                            room.AdditiveLinks.Add(new AdditiveSubSceneLink
                            {
                                TargetSceneLower = targetScene.ToLowerInvariant(),
                                Conds = condList,
                            });
                        }
                    }
                    else if (cls == "SurfaceWaterRegion" || cls == "SwampWaterRegion")
                    {
                        if (wt.Active) waterGoPids.Add(goPid);
                    }
                    else if (cls == "DamageHero" || cls == "SpikeSlashReaction")
                    {
                        if (wt.Active && goi.Layer == 18) hazardGoPids.Add(goPid);
                    }
                }

                // Pass 2: BoxCollider2D
                if (room.HasTilemap)
                {
                    int W = room.TmW, H = room.TmH;
                    foreach (var info in af.file.GetAssetsOfType(AssetClassID.BoxCollider2D))
                    {
                        var bf = SafeGetBaseField(am, af, info);
                        if (bf == null || !bf["m_Enabled"].AsBool) continue;
                        long goPid = bf["m_GameObject"]["m_PathID"].AsLong;
                        if (!goToTr.TryGetValue(goPid, out long trPid)) continue;
                        var wt = GetWorld(trPid);
                        if (!wt.Active) continue;
                        gos.TryGetValue(goPid, out var goi);

                        float bw = Math.Abs(bf["m_Size"]["x"].AsFloat);
                        float bh = Math.Abs(bf["m_Size"]["y"].AsFloat);
                        if (bw < 0.2f || bh < 0.1f) continue;
                        float ox = bf["m_Offset"]["x"].AsFloat;
                        float oy = bf["m_Offset"]["y"].AsFloat;
                        bool isTrig = bf["m_IsTrigger"].AsBool;

                        if (waterGoPids.Contains(goPid))
                        {
                            room.Water.Add(BoxWorldAabb(wt, ox, oy, bw, bh));
                        }
                        else if (hazardGoPids.Contains(goPid) || (goi.Layer == 18 && !isTrig))
                        {
                            var aabb = BoxWorldAabb(wt, ox, oy, bw, bh);
                            if ((aabb.X1 - aabb.X0) < W * 0.9f && (aabb.Y1 - aabb.Y0) < H * 0.9f)
                                room.Hazards.Add(aabb);
                        }
                        else if (goi.Layer == 8 && !isTrig)
                        {
                            var aabb = BoxWorldAabb(wt, ox, oy, bw, bh);
                            float aw = aabb.X1 - aabb.X0, ah = aabb.Y1 - aabb.Y0;
                            if (aw < 0.4f || aw > W * 0.95f || ah < 0.1f || ah > H * 0.95f) continue;

                            var ancNames = GetAncestorAndSelfNames(trPid);
                            ancNames.Reverse();
                            string fullPath = string.Join("/", ancNames);

                            int ix0 = Math.Max(0, (int)Math.Floor(aabb.X0));
                            int ix1 = Math.Min(W, (int)Math.Ceiling(aabb.X1));
                            int iy0 = Math.Max(0, (int)Math.Floor(aabb.Y0));
                            int iy1 = Math.Min(H, (int)Math.Ceiling(aabb.Y1));
                            int totalCells = 0, airCells = 0;
                            for (int cy = iy0; cy < iy1; cy++)
                            {
                                int rowOff = cy * W;
                                for (int cx = ix0; cx < ix1; cx++)
                                {
                                    totalCells++;
                                    if (room.AirGrid[rowOff + cx] != 0) airCells++;
                                }
                            }
                            float airFrac = totalCells > 0 ? (float)airCells / totalCells : 0f;

                            var kind = ClassifyLayer8BoxCollider(goi.Name, fullPath, breakableGoPids.Contains(goPid), aw, ah, airFrac);
                            switch (kind)
                            {
                                case Layer8BoxKind.Platform:
                                    room.Platforms.Add(aabb);
                                    break;
                                case Layer8BoxKind.BreakableWall:
                                    room.Barriers.Add(new RawBarrierData { Kind = "breakable", Box = aabb, GoPid = goPid });
                                    break;
                                case Layer8BoxKind.Gate:
                                    room.Barriers.Add(new RawBarrierData { Kind = "gate", Box = aabb, GoPid = goPid });
                                    break;
                                default:
                                    room.RemovedWallPatches++;
                                    break;
                            }
                        }
                    }
                }

                // Pass 3: Extract collectibles & Lost Flea anchors in the same scene pass
                // Isolate collectible/FSM parsing faults so older/modified game builds never discard room terrain & doorway topology.
                try
                {
                    ExtractSceneCollectibles(am, af, room, sceneKey, externals, gos, trs, goToTr, GetWorld, colMbs, fsmInfosByGo, healthManagerGoPids, assetIndex, benchStartIdx, barrierStartIdx);
                }
                catch (Exception ex)
                {
                    bool withStack = shouldLogCollectibleStack != null && shouldLogCollectibleStack();
                    logInfo?.Invoke(withStack
                        ? $"[真实地形重建] 场景 {sceneKey} 收集物解析异常（已保留地形与门连接）: {ex}"
                        : $"[真实地形重建] 场景 {sceneKey} 收集物解析异常（已保留地形与门连接）: {ex.Message}");
                }
            }

            if (room.Benches.Count > 1)
                room.Benches = DeduplicateBenches(room.Benches);

            return room;
        }

        internal enum Layer8BoxKind
        {
            Ignore,
            Platform,
            BreakableWall,
            Gate,
        }

        private static readonly string[] IgnoredLayer8Keywords =
        {
            "chunk",
            "bound",
            "cam",
            "non slider",
            "nonslider",
            "terrain saver",
            "battle gate",
            "boss gate",
            "arena gate",
            "demo gate",
            "demo pieces",
            "submersible",
            "door_fasttravel",
            "door_arrivebyboat",
            "door_tubeenter",
            "pirate_cannon",
        };

        private static readonly string[] NamedPlatformKeywords =
        {
            "plat",
            "lift",
            "floor",
            "bridge",
            "grate",
            "shelf",
            "step",
            "beam",
        };

        internal static Layer8BoxKind ClassifyLayer8BoxCollider(
            string goName,
            string fullPath,
            bool hasBreakableComp,
            float width,
            float height,
            float airFraction)
        {
            string pl = (fullPath ?? goName ?? "").ToLowerInvariant();
            for (int i = 0; i < IgnoredLayer8Keywords.Length; i++)
            {
                if (pl.Contains(IgnoredLayer8Keywords[i]))
                    return Layer8BoxKind.Ignore;
            }

            bool isCrumblePlat = pl.Contains("crumble") && (pl.Contains("plat") || width > height * 1.5f);
            bool isTrapdoorPlat = pl.Contains("trapdoor") && height <= 1.2f && width >= height * 2.5f;
            if (isCrumblePlat || isTrapdoorPlat)
                return airFraction >= 0.30f ? Layer8BoxKind.Platform : Layer8BoxKind.Ignore;

            bool isBreakable = hasBreakableComp
                || pl.Contains("breakable")
                || pl.Contains("one way")
                || pl.Contains("one_way")
                || pl.Contains("collapser")
                || pl.Contains("secret wall");
            if (isBreakable)
                return airFraction > 0.05f ? Layer8BoxKind.BreakableWall : Layer8BoxKind.Ignore;

            bool isGate = !pl.Contains("battle scene") && (pl.Contains("gate") || pl.Contains("door") || pl.Contains("shutter"));
            if (isGate)
                return airFraction > 0.05f ? Layer8BoxKind.Gate : Layer8BoxKind.Ignore;

            if (airFraction < 0.30f)
                return Layer8BoxKind.Ignore;

            for (int i = 0; i < NamedPlatformKeywords.Length; i++)
            {
                if (pl.Contains(NamedPlatformKeywords[i]))
                    return Layer8BoxKind.Platform;
            }

            bool isHorizontalThin = height <= 2.4f && width >= height * 1.4f;
            return isHorizontalThin ? Layer8BoxKind.Platform : Layer8BoxKind.Ignore;
        }

        private static readonly string[] ExcludedInactiveBenchKeywords =
        {
            "trap",
            "fake",
            "deprecated",
            "travel",
            "sink",
        };

        internal static bool ShouldIncludeRestBench(bool worldActive, bool selfActive, IReadOnlyList<string> ancestorAndSelfNames)
        {
            if (worldActive)
                return true;

            if (!selfActive)
                return false;

            if (ancestorAndSelfNames != null)
            {
                for (int i = 0; i < ancestorAndSelfNames.Count; i++)
                {
                    string name = ancestorAndSelfNames[i];
                    if (string.IsNullOrEmpty(name)) continue;
                    for (int k = 0; k < ExcludedInactiveBenchKeywords.Length; k++)
                    {
                        if (name.Contains(ExcludedInactiveBenchKeywords[k], StringComparison.OrdinalIgnoreCase))
                            return false;
                    }
                }
            }

            return true;
        }

        private static readonly string[] PinOwnershipOnlyFields = { "hasPinBench" };

        /// <summary>
        /// Converts a vanilla DeactivatePlayerDataTest (pin hidden when ANY group is fulfilled) into an
        /// "active when" condition, dropping groups that only test Bench Pin ownership (handled separately at runtime).
        /// Returns null when no progression condition remains.
        /// </summary>
        internal static List<ConditionRecord> ConvertDeactivateTestToActiveConds(List<List<PdTestRecord>> deactivateGroups)
        {
            if (deactivateGroups == null || deactivateGroups.Count == 0) return null;
            var kept = new List<List<PdTestRecord>>();
            foreach (var grp in deactivateGroups)
            {
                if (grp == null || grp.Count == 0) continue;
                bool ownershipOnly = grp.TrueForAll(t => t != null && Array.IndexOf(PinOwnershipOnlyFields, t.Field) >= 0);
                if (!ownershipOnly) kept.Add(grp);
            }
            if (kept.Count == 0) return null;
            return new List<ConditionRecord> { new ConditionRecord { Negate = true, Groups = kept } };
        }

        private static bool PinParentMatchesHost(string parentLower, string hostKey)
        {
            if (string.IsNullOrEmpty(parentLower) || string.IsNullOrEmpty(hostKey)) return false;
            return string.Equals(parentLower, hostKey, StringComparison.OrdinalIgnoreCase)
                || parentLower.StartsWith(hostKey + "_", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// For an additive sub-scene whose loader carries no PlayerData test (e.g. Aqueduct_05 loads _pre / _caravan via FSM),
        /// picks the single vanilla Bench Pin of the host room whose name contains the sub-scene suffix token
        /// ("Bench Pin Pre" for _pre, "Bench Pin Caravan" for _caravan) and returns its visibility conditions.
        /// Returns null when there is no unambiguous match.
        /// </summary>
        internal static List<ConditionRecord> ResolveVanillaPinCondsForAdditiveScene(
            string hostKey,
            string subKey,
            IReadOnlyList<VanillaBenchPinCond> vanillaPins)
        {
            if (vanillaPins == null || string.IsNullOrEmpty(hostKey) || string.IsNullOrEmpty(subKey)) return null;
            if (!subKey.StartsWith(hostKey + "_", StringComparison.OrdinalIgnoreCase)) return null;
            string token = subKey.Substring(hostKey.Length + 1).ToLowerInvariant();
            if (token.Length == 0) return null;

            VanillaBenchPinCond match = null;
            int matches = 0;
            for (int i = 0; i < vanillaPins.Count; i++)
            {
                var p = vanillaPins[i];
                if (p == null || p.Conds == null || p.Conds.Count == 0) continue;
                if (!PinParentMatchesHost(p.ParentLower, hostKey)) continue;
                if (string.IsNullOrEmpty(p.PinNameLower) || !p.PinNameLower.Contains(token)) continue;
                match = p;
                matches++;
            }
            return matches == 1 ? match.Conds : null;
        }

        internal static void MergeAdditiveSubSceneBenches(
            Dictionary<string, ExtractedRoom> rooms,
            HashSet<string> validScenes,
            HashSet<string> skipScenes,
            IReadOnlyList<VanillaBenchPinCond> vanillaPins = null,
            Action<string> logInfo = null)
        {
            if (rooms == null || validScenes == null) return;

            foreach (string hostKey in validScenes)
            {
                if (!rooms.TryGetValue(hostKey, out var host) || host == null)
                    continue;

                var mergedAny = false;
                var linkedTargets = new Dictionary<string, List<ConditionRecord>>(StringComparer.OrdinalIgnoreCase);

                if (host.AdditiveLinks != null)
                {
                    for (int i = 0; i < host.AdditiveLinks.Count; i++)
                    {
                        var link = host.AdditiveLinks[i];
                        if (link == null || string.IsNullOrEmpty(link.TargetSceneLower)) continue;
                        string subKey = link.TargetSceneLower;
                        if (validScenes.Contains(subKey) || (skipScenes != null && skipScenes.Contains(subKey)))
                            continue;
                        if (!rooms.TryGetValue(subKey, out var subRoom) || subRoom == null || subRoom.Benches == null || subRoom.Benches.Count == 0)
                            continue;

                        // Skip festival feast layout unless explicitly configured (vanilla map has no separate festival Bench Pin).
                        if (subKey.EndsWith("_festival", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (!linkedTargets.ContainsKey(subKey))
                            linkedTargets[subKey] = link.Conds ?? new List<ConditionRecord>();
                    }
                }

                // Loaders without a PlayerData test (FSM-driven, e.g. Aqueduct_05): take conditions from the vanilla Bench Pin.
                foreach (var subKey in new List<string>(linkedTargets.Keys))
                {
                    var existingConds = linkedTargets[subKey];
                    if (existingConds != null && existingConds.Count > 0) continue;
                    var pinConds = ResolveVanillaPinCondsForAdditiveScene(hostKey, subKey, vanillaPins);
                    if (pinConds != null)
                        linkedTargets[subKey] = pinConds;
                    else
                        logInfo?.Invoke($"[真实地形重建] 叠加子场景 {subKey} 长椅无加载条件且未匹配到原版 Bench Pin，将始终显示。");
                }

                foreach (var kv in linkedTargets)
                {
                    var subRoom = rooms[kv.Key];
                    var linkConds = kv.Value;
                    for (int bi = 0; bi < subRoom.Benches.Count; bi++)
                    {
                        var sb = subRoom.Benches[bi];
                        var combined = new List<ConditionRecord>();
                        if (linkConds != null && linkConds.Count > 0)
                            combined.AddRange(linkConds);
                        if (sb.Conds != null && sb.Conds.Count > 0)
                            combined.AddRange(sb.Conds);

                        host.Benches.Add(new BenchData
                        {
                            Name = sb.Name,
                            X = sb.X,
                            Y = sb.Y,
                            WorldActive = sb.WorldActive,
                            GoPid = 0,
                            Conds = combined.Count > 0 ? combined : null,
                        });
                        mergedAny = true;
                    }
                }

                if (mergedAny && host.Benches.Count > 1)
                    host.Benches = DeduplicateBenches(host.Benches);
            }
        }

        internal static bool AreConditionsEquivalent(List<ConditionRecord> a, List<ConditionRecord> b)
        {
            int ca = a?.Count ?? 0;
            int cb = b?.Count ?? 0;
            if (ca != cb) return false;
            if (ca == 0) return true;
            for (int i = 0; i < ca; i++)
            {
                var ra = a[i];
                var rb = b[i];
                if (ra.Negate != rb.Negate) return false;
                int ga = ra.Groups?.Count ?? 0;
                int gb = rb.Groups?.Count ?? 0;
                if (ga != gb) return false;
                for (int g = 0; g < ga; g++)
                {
                    var tla = ra.Groups[g];
                    var tlb = rb.Groups[g];
                    int ta = tla?.Count ?? 0;
                    int tb = tlb?.Count ?? 0;
                    if (ta != tb) return false;
                    for (int t = 0; t < ta; t++)
                    {
                        var xa = tla[t];
                        var xb = tlb[t];
                        if (!string.Equals(xa.Field, xb.Field, StringComparison.Ordinal)
                            || xa.Type != xb.Type
                            || xa.BoolVal != xb.BoolVal
                            || xa.NumType != xb.NumType
                            || xa.IntVal != xb.IntVal
                            || !string.Equals(xa.StrVal ?? "", xb.StrVal ?? "", StringComparison.Ordinal))
                        {
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        internal static List<BenchData> DeduplicateBenches(List<BenchData> rawBenches, float minDistSq = 16f)
        {
            var result = new List<BenchData>();
            if (rawBenches == null || rawBenches.Count == 0)
                return result;

            for (int pass = 0; pass < 2; pass++)
            {
                bool wantActive = pass == 0;
                for (int i = 0; i < rawBenches.Count; i++)
                {
                    var candidate = rawBenches[i];
                    if (candidate.WorldActive != wantActive)
                        continue;

                    bool dup = false;
                    for (int j = 0; j < result.Count; j++)
                    {
                        float dx = candidate.X - result[j].X;
                        float dy = candidate.Y - result[j].Y;
                        if (dx * dx + dy * dy < minDistSq && AreConditionsEquivalent(candidate.Conds, result[j].Conds))
                        {
                            dup = true;
                            break;
                        }
                    }

                    if (!dup)
                        result.Add(candidate);
                }
            }

            return result;
        }

        private static Aabb BoxWorldAabb(WorldTransform wt, float ox, float oy, float bw, float bh)
        {
            double hw = bw * 0.5, hh = bh * 0.5;
            double c = Math.Abs(wt.Wrz) > 1e-4 ? Math.Cos(wt.Wrz) : 1.0;
            double s = Math.Abs(wt.Wrz) > 1e-4 ? Math.Sin(wt.Wrz) : 0.0;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i < 4; i++)
            {
                double lx = (i == 0 || i == 3) ? (ox - hw) : (ox + hw);
                double ly = (i == 0 || i == 1) ? (oy - hh) : (oy + hh);
                double px = lx * wt.Wsx;
                double py = ly * wt.Wsy;
                double x = wt.Wx + px * c - py * s;
                double y = wt.Wy + px * s + py * c;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
            return new Aabb(Round2(minX), Round2(minY), Round2(maxX), Round2(maxY));
        }

    }
}
