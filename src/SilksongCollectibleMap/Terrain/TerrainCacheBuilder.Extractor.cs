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

                // Pass 1: MonoBehaviours (fast pre-filter via ScriptTypes when available)
                var waterGoPids = new HashSet<long>();
                var hazardGoPids = new HashSet<long>();
                var colMbs = new List<CachedMono>();
                var fsmInfosByGo = new Dictionary<long, List<AssetFileInfo>>();
                var healthManagerGoPids = new HashSet<long>();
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

                    if (cls == "HealthManager")
                    {
                        long hmGoPid;
                        if (bf != null)
                        {
                            hmGoPid = bf["m_GameObject"]["m_PathID"].AsLong;
                        }
                        else
                        {
                            af.file.Reader.Position = info.GetAbsoluteByteOffset(af.file) + 4;
                            hmGoPid = af.file.Reader.ReadInt64();
                        }
                        if (hmGoPid != 0)
                            healthManagerGoPids.Add(hmGoPid);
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
                        if (wt.Active)
                        {
                            room.Benches.Add(new BenchData { Name = goi.Name ?? "RestBench", X = Round2(wt.Wx), Y = Round2(wt.Wy) });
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
                            string lname = (goi.Name ?? "").ToLowerInvariant();
                            if (lname.Contains("chunk") || lname.Contains("bound") || lname.Contains("cam")) continue;
                            var aabb = BoxWorldAabb(wt, ox, oy, bw, bh);
                            float aw = aabb.X1 - aabb.X0, ah = aabb.Y1 - aabb.Y0;
                            if (aw >= 0.4f && aw <= W * 0.95f && ah >= 0.1f && ah <= H * 0.95f)
                                room.Platforms.Add(aabb);
                        }
                    }
                }

                // Pass 3: Extract collectibles & Lost Flea anchors in the same scene pass
                // Isolate collectible/FSM parsing faults so older/modified game builds never discard room terrain & doorway topology.
                try
                {
                    ExtractSceneCollectibles(am, af, room, sceneKey, externals, gos, trs, goToTr, GetWorld, colMbs, fsmInfosByGo, healthManagerGoPids, assetIndex);
                }
                catch (Exception ex)
                {
                    bool withStack = shouldLogCollectibleStack != null && shouldLogCollectibleStack();
                    logInfo?.Invoke(withStack
                        ? $"[真实地形重建] 场景 {sceneKey} 收集物解析异常（已保留地形与门连接）: {ex}"
                        : $"[真实地形重建] 场景 {sceneKey} 收集物解析异常（已保留地形与门连接）: {ex.Message}");
                }
            }

            return room;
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
