using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Newtonsoft.Json;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Pure-C# cross-platform (Windows / Proton / Linux) offline Addressables bundle extractor
    /// and runtime terrain pack builder.
    /// Produces tiled terrain_{scale}x_*.png, room_owner.rle, and terrain_index.json directly on a background thread.
    /// </summary>
    internal static partial class TerrainCacheBuilder
    {
        private static readonly int[] ProgressMilestones = { 25, 50, 75, 100 };

        public const int CurrentSchemaVersion = 16;
        private const int MaxTilePixelSize = 4096;

        /// <summary>
        /// Runs the complete cross-platform terrain pack rebuild.
        /// Safe to execute entirely on a background thread (no Unity API calls inside).
        /// </summary>
        public static BuildResult Build(
            string streamingAssetsPath,
            string outDataDir,
            Action<string> reportProgress = null,
            Action<string> logInfo = null,
            int tileScale = 2,
            int maxTextureSize = MaxCanvasAxis,
            CancellationToken cancellationToken = default)
        {
            int scale = Math.Max(1, Math.Min(3, tileScale));
            var sw = Stopwatch.StartNew();
            var createdTmpPaths = new List<string>();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string aaRoot = Path.Combine(streamingAssetsPath, "aa");
                if (!Directory.Exists(aaRoot))
                    return Fail($"Addressables 目录不存在: {aaRoot}");

                string platformDir = FindAddressablesPlatformDir(aaRoot);
                if (platformDir == null)
                    return Fail($"未在 {aaRoot} 中找到包含 scenes_scenes_scenes 的平台资源目录。");

                string scenesDir = Path.Combine(platformDir, "scenes_scenes_scenes");
                string msBundle = Directory.GetFiles(platformDir, "*_monoscripts.bundle").FirstOrDefault();
                string mapsBundle = Path.Combine(platformDir, "maps_assets_all.bundle");

                if (string.IsNullOrEmpty(msBundle) || !File.Exists(msBundle))
                    return Fail($"缺少 *_monoscripts.bundle: {platformDir}");

                string catHash = "";
                string catHashPath = Path.Combine(aaRoot, "catalog.hash");
                if (File.Exists(catHashPath))
                    catHash = File.ReadAllText(catHashPath).Trim();

                logInfo?.Invoke($"[真实地形重建] 平台目录: {Path.GetFileName(platformDir)}, catalogHash={catHash}");

                // 1. Load MonoScripts map & collectible/tool/prefab data-asset index
                reportProgress?.Invoke("读取脚本与收集物资产索引...");
                Dictionary<long, string> msMap = LoadMonoScriptMap(msBundle);
                var assetIndex = LoadDataAssetIndex(platformDir, msMap, logInfo);
                logInfo?.Invoke($"[真实地形重建] 已加载 {msMap.Count} 个 MonoScript、{assetIndex.Count} 个数据资产 ({sw.Elapsed.TotalSeconds:F1}s)");

                // 2. Load GameObject names & authoritative vanilla zone containers from maps_assets_all.bundle
                var mapsGoNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var vanillaSceneZones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var vanillaBenchPins = new List<VanillaBenchPinCond>();
                if (File.Exists(mapsBundle))
                {
                    reportProgress?.Invoke("扫描大地图元数据...");
                    vanillaSceneZones = LoadMapsMetadata(mapsBundle, msMap, mapsGoNames, logInfo);
                    vanillaBenchPins = LoadVanillaBenchPinConditions(mapsBundle, msMap, logInfo);
                    logInfo?.Invoke($"[真实地形重建] 已读取原版大地图分区归属 {vanillaSceneZones.Count} 房。");
                }

                // 3. Parallel extract all scene bundles
                string[] bundleFiles = Directory.GetFiles(scenesDir, "*.bundle");
                Array.Sort(bundleFiles, StringComparer.Ordinal);
                int totalBundles = bundleFiles.Length;
                int doneCount = 0;

                var extractedBag = new ConcurrentDictionary<string, ExtractedRoom>(StringComparer.Ordinal);
                int sceneErrTraceCount = 0;
                int collectibleErrTraceCount = 0;
                int maxPar = Math.Max(1, Math.Min(Math.Max(1, Environment.ProcessorCount - 1), 4));
                logInfo?.Invoke($"[真实地形重建] 开始并行解析 {totalBundles} 个场景资源包 (线程数={maxPar})...");

                Parallel.ForEach(
                    bundleFiles,
                    new ParallelOptions { MaxDegreeOfParallelism = maxPar, CancellationToken = cancellationToken },
                    () => new AssetsManager(),
                    (bpath, _, localAm) =>
                    {
                        string sceneKey = Path.GetFileNameWithoutExtension(bpath).ToLowerInvariant();
                        try
                        {
                            var room = ExtractSceneBundle(
                                localAm,
                                bpath,
                                sceneKey,
                                msMap,
                                assetIndex,
                                logInfo,
                                () => Interlocked.Increment(ref collectibleErrTraceCount) <= 3);
                            if (room != null)
                                extractedBag[sceneKey] = room;
                        }
                        catch (Exception ex)
                        {
                            if (Interlocked.Increment(ref sceneErrTraceCount) <= 3)
                                logInfo?.Invoke($"[真实地形重建] 跳过异常场景包 {sceneKey}: {ex}");
                            else
                                logInfo?.Invoke($"[真实地形重建] 跳过异常场景包 {sceneKey}: {ex.Message}");
                        }
                        finally
                        {
                            SafeUnload(localAm);
                        }

                        int done = Interlocked.Increment(ref doneCount);
                        if (done % 25 == 0 || done == totalBundles)
                            reportProgress?.Invoke($"解析场景资源 ({done}/{totalBundles})...");
                        if (totalBundles > 0)
                        {
                            int prevPct = ((done - 1) * 100) / totalBundles;
                            int curPct = (done * 100) / totalBundles;
                            foreach (int mark in ProgressMilestones)
                            {
                                if (prevPct < mark && curPct >= mark)
                                    logInfo?.Invoke($"[真实地形重建] 场景解析里程碑: {mark}% ({done}/{totalBundles}, {sw.Elapsed.TotalSeconds:F1}s)");
                            }
                        }
                        return localAm;
                    },
                    localAm => SafeUnload(localAm));

                var rooms = new Dictionary<string, ExtractedRoom>(extractedBag, StringComparer.Ordinal);
                logInfo?.Invoke($"[真实地形重建] 场景解析完毕: {rooms.Count}/{totalBundles} 房 ({sw.Elapsed.TotalSeconds:F1}s)");

                // 4. Resolve exact rawScene names (TransitionPoint target_raw > maps_assets_all > AssetBundle container)
                var rawSceneNames = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in rooms)
                {
                    foreach (var tp in kv.Value.Transitions)
                    {
                        if (!string.IsNullOrEmpty(tp.TargetRaw))
                            rawSceneNames[tp.TargetLower] = tp.TargetRaw;
                    }
                }
                foreach (var kv in mapsGoNames)
                {
                    string nl = kv.Key.ToLowerInvariant();
                    if (rooms.ContainsKey(nl) && !rawSceneNames.ContainsKey(nl))
                        rawSceneNames[nl] = kv.Value;
                }
                foreach (var kv in rooms)
                {
                    if (kv.Value.HasTilemap && !rawSceneNames.ContainsKey(kv.Key) && !string.IsNullOrEmpty(kv.Value.RawSceneFromContainer))
                        rawSceneNames[kv.Key] = kv.Value.RawSceneFromContainer;
                }

                // 5. Stitch world graph from bidirectional room gate transitions
                reportProgress?.Invoke("拼接全图房间拓扑...");
                var validScenes = new HashSet<string>(StringComparer.Ordinal);
                foreach (var kv in rooms)
                {
                    if (kv.Value.HasTilemap && !SkipScenes.Contains(kv.Key))
                        validScenes.Add(kv.Key);
                }

                if (validScenes.Count == 0)
                    return Fail("未提取到任何包含有效 tk2dTileMap 的房间场景！");

                // Inherit authoritative vanilla zone for unmapped generic indoor rooms (room_*)
                InheritIndoorVanillaZones(rooms, validScenes, vanillaSceneZones);

                // Merge RestBenches & Wish target sources from additive sub-scenes (e.g. caravan benches, beastfly boss) into their host room
                MergeAdditiveSubSceneBenches(rooms, validScenes, SkipScenes, vanillaBenchPins, logInfo);
                MergeAdditiveSubSceneWishSources(rooms, validScenes, SkipScenes, logInfo);

                var tpIdx = new Dictionary<(string, string), TransitionData>();
                foreach (string sc in validScenes)
                {
                    foreach (var tp in rooms[sc].Transitions)
                    {
                        tpIdx[(sc, tp.Name.ToLowerInvariant())] = tp;
                    }
                }

                var pairEdges = new Dictionary<(string, string), List<(double dx, double dy)>>();
                foreach (string sc in validScenes)
                {
                    foreach (var tp in rooms[sc].Transitions)
                    {
                        if (tp.IsDoor || !IsEdgeGate(tp.Name)) continue;
                        string tgt = tp.TargetLower;
                        string ent = tp.Entry.ToLowerInvariant();
                        if (!validScenes.Contains(tgt) || !IsEdgeGate(ent)) continue;
                        if (!tpIdx.TryGetValue((tgt, ent), out var other)) continue;
                        if (!string.Equals(other.TargetLower, sc, StringComparison.Ordinal) ||
                            !string.Equals(other.Entry.ToLowerInvariant(), tp.Name.ToLowerInvariant(), StringComparison.Ordinal))
                            continue;

                        double dx = tp.X - other.X;
                        double dy = tp.Y - other.Y;
                        string n1 = tp.Name.ToLowerInvariant();
                        string n2 = other.Name.ToLowerInvariant();
                        if (n1.StartsWith("right", StringComparison.Ordinal) && n2.StartsWith("left", StringComparison.Ordinal)) dx -= 1.0;
                        else if (n1.StartsWith("left", StringComparison.Ordinal) && n2.StartsWith("right", StringComparison.Ordinal)) dx += 1.0;
                        else if (n1.StartsWith("top", StringComparison.Ordinal) && n2.StartsWith("bot", StringComparison.Ordinal)) dy -= 1.0;
                        else if (n1.StartsWith("bot", StringComparison.Ordinal) && n2.StartsWith("top", StringComparison.Ordinal)) dy += 1.0;

                        if (string.CompareOrdinal(sc, tgt) < 0)
                        {
                            var key = (sc, tgt);
                            if (!pairEdges.TryGetValue(key, out var list))
                            {
                                list = new List<(double, double)>();
                                pairEdges[key] = list;
                            }
                            list.Add((dx, dy));
                        }
                    }
                }

                var adj = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                foreach (var edgeKey in pairEdges.Keys)
                {
                    if (!adj.TryGetValue(edgeKey.Item1, out var s1)) { s1 = new HashSet<string>(StringComparer.Ordinal); adj[edgeKey.Item1] = s1; }
                    if (!adj.TryGetValue(edgeKey.Item2, out var s2)) { s2 = new HashSet<string>(StringComparer.Ordinal); adj[edgeKey.Item2] = s2; }
                    s1.Add(edgeKey.Item2);
                    s2.Add(edgeKey.Item1);
                }

                var vis = new HashSet<string>(StringComparer.Ordinal);
                var comps = new List<List<string>>();
                var sortedValid = validScenes.OrderBy(s => s, StringComparer.Ordinal).ToList();
                foreach (string sc in sortedValid)
                {
                    if (vis.Contains(sc)) continue;
                    var q = new Queue<string>();
                    q.Enqueue(sc);
                    vis.Add(sc);
                    var comp = new List<string>();
                    while (q.Count > 0)
                    {
                        string u = q.Dequeue();
                        comp.Add(u);
                        if (adj.TryGetValue(u, out var nbrs))
                        {
                            foreach (string v in nbrs)
                            {
                                if (vis.Add(v)) q.Enqueue(v);
                            }
                        }
                    }
                    comps.Add(comp);
                }
                comps.Sort((a, b) => b.Count.CompareTo(a.Count));

                var mainComp = comps[0];
                var mainSet = new HashSet<string>(mainComp, StringComparer.Ordinal);
                var mainPos = SolveComponent(mainComp, pairEdges);
                CompBbox(rooms, mainPos, out double mMinX, out double mMinY, out double mMaxX, out double mMaxY);

                // Multi-room sub-area panels
                var panelSpecs = new List<(string zh, string en, Dictionary<string, (double x, double y)> pos)>();
                var placedInMulti = new HashSet<string>(mainComp, StringComparer.Ordinal);
                for (int ci = 1; ci < comps.Count; ci++)
                {
                    var c = comps[ci];
                    if (c.Count < 3) continue;
                    foreach (string s in c) placedInMulti.Add(s);
                    string first = c.OrderBy(s => s, StringComparer.Ordinal).First();
                    var cPos = SolveComponent(c, pairEdges);
                    if (first.StartsWith("bay_fort", StringComparison.Ordinal))
                        panelSpecs.Add(("悲伤之海 · 要塞", "Sea of Sorrow · Fort", cPos));
                    else if (first.StartsWith("bay_cave", StringComparison.Ordinal))
                        panelSpecs.Add(("悲伤之海 · 海蚀洞", "Sea of Sorrow · Caves", cPos));
                    else if (first.StartsWith("bay_armada", StringComparison.Ordinal) || first.StartsWith("bay_ship", StringComparison.Ordinal))
                        panelSpecs.Add(("悲伤之海 · 舰队", "Sea of Sorrow · Armada", cPos));
                    else if (first.StartsWith("bay_mansion", StringComparison.Ordinal))
                        panelSpecs.Add(("悲伤之海 · 宅邸", "Sea of Sorrow · Mansion", cPos));
                    else if (first.StartsWith("bay_island", StringComparison.Ordinal))
                        panelSpecs.Add(("悲伤之海 · 孤岛地下", "Sea of Sorrow · Island", cPos));
                    else if (first.StartsWith("clover", StringComparison.Ordinal))
                        panelSpecs.Add(("遗失的翠绿地", "Lost Verdania", cPos));
                    else if (c.Any(s => s.StartsWith("cradle_0", StringComparison.Ordinal)))
                        panelSpecs.Add(("摇篮 · 圣堡之巅", "The Cradle", cPos));
                    else if (c.Contains("abandoned_town"))
                        panelSpecs.Add(("无名镇 · 通往地表", "Nameless Town & Climb", cPos));
                    else
                        panelSpecs.Add(($"子区域 ({first})", first, cPos));
                }

                string[] orderKeys = { "摇篮", "无名镇", "遗失的翠绿地", "悲伤之海 · 要塞", "悲伤之海 · 海蚀洞", "悲伤之海 · 舰队", "悲伤之海 · 宅邸", "悲伤之海 · 孤岛" };
                panelSpecs = panelSpecs
                    .OrderBy(sp =>
                    {
                        for (int i = 0; i < orderKeys.Length; i++)
                            if (sp.zh.StartsWith(orderKeys[i], StringComparison.Ordinal)) return i;
                        return 99;
                    })
                    .ToList();

                // Single-room atlas groups
                var remainingScenes = sortedValid.Where(s => !placedInMulti.Contains(s)).ToList();
                var atlasGroups = new (string zh, string en, List<string> list)[]
                {
                    ("单房室内 · 商店 · 神社 · 车站", "Interiors, Shops, Shrines & Stations", new List<string>()),
                    ("迷雾迷宫", "The Mist (dust_maze)", new List<string>()),
                    ("悲伤之海 · 孤岛与海面", "Sea of Sorrow · Islands & Sea", new List<string>()),
                    ("梦境记忆与终局场景", "Dream Memories & Special Scenes", new List<string>()),
                };

                var roomCrops = new Dictionary<string, IntCrop>(StringComparer.Ordinal);
                foreach (string sc in remainingScenes)
                {
                    var r = rooms[sc];
                    if (r.AirCount < 20) continue;
                    roomCrops[sc] = AirTightBbox(r, pad: 3);
                    if (sc.StartsWith("dust_maze", StringComparison.Ordinal))
                        atlasGroups[1].list.Add(sc);
                    else if (sc.StartsWith("bay_", StringComparison.Ordinal))
                        atlasGroups[2].list.Add(sc);
                    else if (sc.StartsWith("memory_", StringComparison.Ordinal) || sc == "abyss_cocoon" || sc == "last_dive" || sc == "shellwood_11b_memory")
                        atlasGroups[3].list.Add(sc);
                    else
                        atlasGroups[0].list.Add(sc);
                }

                int[] maxShelfW = { 1050, 860, 1150, 1150 };
                var atlasPanelSpecs = new List<(string zh, string en, Dictionary<string, (int lx, int ly)> lpos, int pw, int ph)>();
                for (int gi = 0; gi < atlasGroups.Length; gi++)
                {
                    var scList = atlasGroups[gi].list;
                    if (scList.Count == 0) continue;
                    var packIn = scList.Select(sc => (sc, roomCrops[sc].X1 - roomCrops[sc].X0, roomCrops[sc].Y1 - roomCrops[sc].Y0)).ToList();
                    var plc = PackShelf(packIn, maxShelfW[gi], gapX: 26, gapY: 40, out int twP, out int thP);
                    var localPos = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
                    foreach (var kv in plc)
                    {
                        var cr = roomCrops[kv.Key];
                        localPos[kv.Key] = (kv.Value.lx - cr.X0, kv.Value.ly - cr.Y0);
                    }
                    atlasPanelSpecs.Add(($"{atlasGroups[gi].zh} ({scList.Count}房)", atlasGroups[gi].en, localPos, twP, thP));
                }

                var worldPos = new Dictionary<string, (int x, int y)>(StringComparer.Ordinal);
                foreach (var kv in mainPos)
                    worldPos[kv.Key] = ((int)Math.Round(kv.Value.x, MidpointRounding.ToEven), (int)Math.Round(kv.Value.y, MidpointRounding.ToEven));

                var panelBoxes = new List<PanelBox>();
                const int PAD_IN = 28, PAD_GAP = 56, HEADER_H = 48;

                // Unify multi-room sub-area panels and single-room atlas panels into one 2D layout pass
                var unifiedSizes = new List<(int W, int H)>(panelSpecs.Count + atlasPanelSpecs.Count);
                var multiOrigins = new List<(double MinX, double MinY)>(panelSpecs.Count);
                foreach (var sp in panelSpecs)
                {
                    CompBbox(rooms, sp.pos, out double cMinX, out double cMinY, out double cMaxX, out double cMaxY);
                    int boxW = Math.Max((int)Math.Ceiling(cMaxX - cMinX) + PAD_IN * 2, 260);
                    int boxH = (int)Math.Ceiling(cMaxY - cMinY) + PAD_IN * 2 + HEADER_H;
                    unifiedSizes.Add((boxW, boxH));
                    multiOrigins.Add((cMinX, cMinY));
                }
                foreach (var ap in atlasPanelSpecs)
                {
                    int boxW = ap.pw + PAD_IN * 2;
                    int boxH = ap.ph + PAD_IN * 2 + HEADER_H;
                    unifiedSizes.Add((boxW, boxH));
                }

                var placedRects = PackInsetPanels(
                    (int)Math.Floor(mMinX),
                    (int)Math.Floor(mMinY),
                    (int)Math.Ceiling(mMaxX),
                    (int)Math.Ceiling(mMaxY),
                    unifiedSizes,
                    rightGap: 140,
                    padGap: PAD_GAP,
                    maxAxis: maxTextureSize);

                for (int pi = 0; pi < panelSpecs.Count; pi++)
                {
                    var sp = panelSpecs[pi];
                    var rect = placedRects[pi];
                    double sx = rect.X0 + PAD_IN - multiOrigins[pi].MinX;
                    double sy = rect.Y0 + PAD_IN - multiOrigins[pi].MinY;
                    foreach (var kv in sp.pos)
                    {
                        worldPos[kv.Key] = (
                            (int)Math.Round(kv.Value.x + sx, MidpointRounding.ToEven),
                            (int)Math.Round(kv.Value.y + sy, MidpointRounding.ToEven));
                    }
                    panelBoxes.Add(new PanelBox { Zh = sp.zh, En = sp.en, X0 = rect.X0, Y0 = rect.Y0, X1 = rect.X1, Y1 = rect.Y1 });
                }

                for (int ai = 0; ai < atlasPanelSpecs.Count; ai++)
                {
                    var ap = atlasPanelSpecs[ai];
                    var rect = placedRects[panelSpecs.Count + ai];
                    int sx = rect.X0 + PAD_IN;
                    int sy = rect.Y0 + PAD_IN;
                    foreach (var kv in ap.lpos)
                        worldPos[kv.Key] = (kv.Value.lx + sx, kv.Value.ly + sy);
                    panelBoxes.Add(new PanelBox { Zh = ap.zh, En = ap.en, X0 = rect.X0, Y0 = rect.Y0, X1 = rect.X1, Y1 = rect.Y1 });
                }

                const int MARGIN = 60;
                int allMinX = int.MaxValue, allMinY = int.MaxValue, allMaxX = int.MinValue, allMaxY = int.MinValue;
                foreach (var kv in worldPos)
                {
                    bool hasCrop = roomCrops.TryGetValue(kv.Key, out var cr);
                    int x0 = kv.Value.x + (hasCrop ? cr.X0 : 0);
                    int y0 = kv.Value.y + (hasCrop ? cr.Y0 : 0);
                    int x1 = kv.Value.x + (hasCrop ? cr.X1 : rooms[kv.Key].TmW);
                    int y1 = kv.Value.y + (hasCrop ? cr.Y1 : rooms[kv.Key].TmH);
                    if (x0 < allMinX) allMinX = x0;
                    if (y0 < allMinY) allMinY = y0;
                    if (x1 > allMaxX) allMaxX = x1;
                    if (y1 > allMaxY) allMaxY = y1;
                }
                foreach (var pb in panelBoxes)
                {
                    if (pb.X0 < allMinX) allMinX = pb.X0;
                    if (pb.Y0 < allMinY) allMinY = pb.Y0;
                    if (pb.X1 > allMaxX) allMaxX = pb.X1;
                    if (pb.Y1 > allMaxY) allMaxY = pb.Y1;
                }

                int OX = allMinX - MARGIN;
                int OY = allMinY - MARGIN;
                int TW = allMaxX - allMinX + MARGIN * 2;
                int TH = allMaxY - allMinY + MARGIN * 2;
                if (!ValidateCanvasBudget(TW, TH, out string budgetErr, maxTextureSize))
                    return Fail(budgetErr);

                while (scale > 1 && (long)TW * TH * scale * scale > MaxScaledTilePixels)
                {
                    logInfo?.Invoke($"[真实地形重建] 画布 {TW}x{TH} 在 {scale}x 档位下超出显存像素预算，自动降档至 {scale - 1}x。");
                    scale--;
                }

                // 6. Zone LUT & ordered rooms (register both authoritative VanillaZoneRules and prefix fallback ZoneRules)
                var zoneList = new List<ZoneRule>();
                var zoneToIdx = new Dictionary<string, byte>(StringComparer.Ordinal);
                var zidInfo = new Dictionary<string, ZoneRule>(StringComparer.Ordinal);
                void RegisterZoneRule(ZoneRule zr)
                {
                    if (!zoneToIdx.ContainsKey(zr.Zid))
                    {
                        if (zoneList.Count >= byte.MaxValue)
                        {
                            throw new InvalidOperationException(
                                $"Zone LUT capacity exceeded: cannot register '{zr.Zid}' beyond {byte.MaxValue} unique zones.");
                        }
                        zoneList.Add(zr);
                        zoneToIdx[zr.Zid] = (byte)zoneList.Count;
                        zidInfo[zr.Zid] = zr;
                    }
                }
                foreach (var zr in VanillaZoneRules.Values)
                    RegisterZoneRule(zr);
                foreach (var zr in ZoneRules)
                    RegisterZoneRule(zr);
                RegisterZoneRule(OtherZone);

                var orderedRooms = worldPos.Keys.OrderBy(s => s, StringComparer.Ordinal).ToList();
                var sceneToRid = new Dictionary<string, int>(orderedRooms.Count, StringComparer.Ordinal);
                for (int i = 0; i < orderedRooms.Count; i++) sceneToRid[orderedRooms[i]] = i;

                // 7. Render 1x/2x/3x tiled RGB terrain + features + panel borders (one tile at a time for low peak RAM!)
                reportProgress?.Invoke($"构建 {scale}x 真实地形网格...");
                BuildTerrainGrids(rooms, worldPos, roomCrops, OX, OY, TW, TH, zoneToIdx, vanillaSceneZones,
                    out byte[] zoneGrid, out byte[] wallZone, out byte[] crust);

                Directory.CreateDirectory(outDataDir);
                string tmpRle = Path.Combine(outDataDir, "room_owner.rle.tmp");
                string tmpIdx = Path.Combine(outDataDir, "terrain_index.json.tmp");
                createdTmpPaths.Add(tmpRle);
                createdTmpPaths.Add(tmpIdx);

                int tileCols = Math.Max(1, (TW * scale + MaxTilePixelSize - 1) / MaxTilePixelSize);
                int tileRows = Math.Max(1, (TH * scale + MaxTilePixelSize - 1) / MaxTilePixelSize);
                int totalTiles = tileCols * tileRows;
                var tileRecords = new List<TerrainTileRecord>(totalTiles);
                var tileSwapList = new List<(string TmpPath, string FinalPath)>(totalTiles);

                int tileIdx = 0;
                int skippedEmptyTiles = 0;
                for (int tr = 0; tr < tileRows; tr++)
                {
                    int ty0 = (tr * TH) / tileRows;
                    int ty1 = ((tr + 1) * TH) / tileRows;
                    int th = ty1 - ty0;
                    for (int tc = 0; tc < tileCols; tc++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int tx0 = (tc * TW) / tileCols;
                        int tx1 = ((tc + 1) * TW) / tileCols;
                        int tw = tx1 - tx0;
                        tileIdx++;

                        if (!TileHasVisibleContent(zoneGrid, wallZone, crust, TW, TH, tx0, ty0, tw, th, panelBoxes, OX, OY))
                        {
                            skippedEmptyTiles++;
                            continue;
                        }

                        string fileName = $"terrain_{scale}x_{tr}_{tc}.png";
                        string tmpTile = Path.Combine(outDataDir, fileName + ".tmp");
                        string finalTile = Path.Combine(outDataDir, fileName);
                        createdTmpPaths.Add(tmpTile);

                        reportProgress?.Invoke($"渲染并编码 {scale}x 地形分块 ({tileIdx}/{totalTiles})...");
                        byte[] tileRgb = RenderTerrainTileRgb(
                            zoneGrid, wallZone, crust, TW, TH,
                            tx0, ty0, tw, th, scale,
                            zoneList, rooms, worldPos, roomCrops, panelBoxes, OX, OY);
                        PngWriter.WriteRgb24(tmpTile, tw * scale, th * scale, tileRgb);
                        tileRgb = null;

                        tileRecords.Add(new TerrainTileRecord
                        {
                            Row = tr,
                            Col = tc,
                            X = tx0,
                            Y = ty0,
                            W = tw,
                            H = th,
                            File = fileName,
                        });
                        tileSwapList.Add((tmpTile, finalTile));
                    }
                }
                zoneGrid = null;
                wallZone = null;
                crust = null;

                // 8. Build room_owner grid + 2px wall expansion + bottom-to-top RLE
                reportProgress?.Invoke("生成迷雾掩码 room_owner.rle...");
                ushort[] owner = new ushort[TW * TH];
                for (int ri = 0; ri < orderedRooms.Count; ri++)
                {
                    string sc = orderedRooms[ri];
                    var r = rooms[sc];
                    var pos = worldPos[sc];
                    ushort oid = (ushort)(ri + 1);
                    bool hasCrop = roomCrops.TryGetValue(sc, out var cr);
                    int cx0 = hasCrop ? cr.X0 : 0;
                    int cy0 = hasCrop ? cr.Y0 : 0;
                    int cx1 = hasCrop ? cr.X1 : r.TmW;
                    int cy1 = hasCrop ? cr.Y1 : r.TmH;
                    int drawX = pos.x + cx0;
                    int drawY = pos.y + cy0;
                    int h = cy1 - cy0;
                    int w = cx1 - cx0;
                    int c0 = drawX - OX;
                    int r0 = TH - (drawY - OY + h);
                    byte[] air = r.AirGrid;
                    int tmW = r.TmW;

                    for (int dy = 0; dy < h; dy++)
                    {
                        int dstRow = r0 + dy;
                        if (dstRow < 0 || dstRow >= TH) continue;
                        int srcY = cy1 - 1 - dy; // flipped vertically
                        int srcRowOff = srcY * tmW + cx0;
                        int dstRowOff = dstRow * TW + c0;
                        for (int dx = 0; dx < w; dx++)
                        {
                            int dstCol = c0 + dx;
                            if (dstCol < 0 || dstCol >= TW) continue;
                            if (air[srcRowOff + dx] != 0)
                                owner[dstRowOff + dx] = oid;
                        }
                    }
                }

                // Expand 2px into adjacent walls (8-connected)
                ushort[] prevOwner = new ushort[TW * TH];
                int[] drs = { -1, 1, 0, 0, -1, -1, 1, 1 };
                int[] dcs = { 0, 0, -1, 1, -1, 1, -1, 1 };
                for (int pass = 0; pass < 2; pass++)
                {
                    Array.Copy(owner, prevOwner, owner.Length);
                    for (int k = 0; k < 8; k++)
                    {
                        int dr = drs[k], dc = dcs[k];
                        int sr0 = Math.Max(0, -dr), sr1 = TH - Math.Max(0, dr);
                        int sc0 = Math.Max(0, -dc), sc1 = TW - Math.Max(0, dc);
                        int dr0 = Math.Max(0, dr), dc0 = Math.Max(0, dc);
                        int rowsCnt = sr1 - sr0;
                        int colsCnt = sc1 - sc0;
                        for (int ry = 0; ry < rowsCnt; ry++)
                        {
                            int sOff = (sr0 + ry) * TW + sc0;
                            int dOff = (dr0 + ry) * TW + dc0;
                            for (int rx = 0; rx < colsCnt; rx++)
                            {
                                if (owner[dOff + rx] == 0)
                                {
                                    ushort sv = prevOwner[sOff + rx];
                                    if (sv > 0) owner[dOff + rx] = sv;
                                }
                            }
                        }
                    }
                }
                prevOwner = null;

                // Write bottom-to-top RLE (Unity texture row order) via shared FogMaskCodec
                using (var fs = File.Create(tmpRle))
                {
                    FogMaskCodec.EncodeRoomOwnerRleBottomToTop(fs, TW, TH, owner);
                }
                owner = null;

                // 9. Build terrain_index.json (rooms + benches + zones + panels + collectibles w/ safe landing)
                reportProgress?.Invoke("计算安全传送落点与索引...");
                var indexObj = new TerrainIndex
                {
                    SchemaVersion = CurrentSchemaVersion,
                    CatalogHash = catHash,
                    TileScale = scale,
                    ImgW = TW,
                    ImgH = TH,
                    Ox = OX,
                    Oy = OY,
                    Tiles = tileRecords,
                };

                var zoneAirPts = new Dictionary<string, List<(double x, double y, int w)>>(StringComparer.Ordinal);
                int totalBenches = 0;
                int totalKeptPlatforms = 0, totalRemovedWallPatches = 0;
                int bwTotal = 0, bwTracked = 0, gateTotal = 0, gateTracked = 0;

                for (int rid = 0; rid < orderedRooms.Count; rid++)
                {
                    string sc = orderedRooms[rid];
                    var r = rooms[sc];
                    var pos = worldPos[sc];
                    var zr = ResolveZoneForScene(sc, vanillaSceneZones);

                    if (mainSet.Contains(sc) && r.AirCount > 20)
                    {
                        if (!zoneAirPts.TryGetValue(zr.Zid, out var list))
                        {
                            list = new List<(double, double, int)>();
                            zoneAirPts[zr.Zid] = list;
                        }
                        list.Add((pos.x + r.TmW * 0.5, pos.y + r.TmH * 0.5, r.AirCount));
                    }

                    int mx0, my0, mw, mh;
                    if (roomCrops.TryGetValue(sc, out var cr))
                    {
                        mx0 = pos.x + cr.X0 - OX;
                        my0 = TH - (pos.y + cr.Y1 - OY);
                        mw = cr.X1 - cr.X0;
                        mh = cr.Y1 - cr.Y0;
                    }
                    else
                    {
                        mx0 = pos.x - OX;
                        my0 = TH - (pos.y + r.TmH - OY);
                        mw = r.TmW;
                        mh = r.TmH;
                    }

                    var benchesOut = new List<BenchRecord>(r.Benches.Count);
                    foreach (var b in r.Benches)
                    {
                        ComputeSafeLanding(r, b.X, b.Y, out float sx, out float sy);
                        benchesOut.Add(new BenchRecord
                        {
                            Name = b.Name,
                            Lx = Round2(b.X),
                            Ly = Round2(b.Y),
                            Mx = Round2(pos.x + b.X - OX),
                            My = Round2(TH - (pos.y + b.Y - OY)),
                            SafeX = sx,
                            SafeY = sy,
                            Conds = (b.Conds != null && b.Conds.Count > 0) ? b.Conds : null,
                        });
                    }
                    totalBenches += benchesOut.Count;

                    var transOut = new List<TransitionRecord>();
                    if (r.Transitions != null)
                    {
                        foreach (var tr in r.Transitions)
                        {
                            if (!tr.Active || string.IsNullOrEmpty(tr.TargetLower)) continue;
                            if (!worldPos.ContainsKey(tr.TargetLower)) continue;
                            float tmx = Round2(pos.x + tr.X - OX);
                            float tmy = Round2(TH - (pos.y + tr.Y - OY));
                            bool dup = false;
                            for (int k = 0; k < transOut.Count; k++)
                            {
                                var ex = transOut[k];
                                if (string.Equals(ex.TargetLower, tr.TargetLower, StringComparison.Ordinal) &&
                                    Math.Abs(ex.Mx - tmx) < 4f && Math.Abs(ex.My - tmy) < 4f)
                                {
                                    dup = true;
                                    break;
                                }
                            }
                            if (!dup)
                            {
                                transOut.Add(new TransitionRecord
                                {
                                    Mx = tmx,
                                    My = tmy,
                                    TargetLower = tr.TargetLower,
                                    TargetRaw = !string.IsNullOrEmpty(tr.TargetRaw) ? tr.TargetRaw : tr.TargetLower,
                                    IsDoor = tr.IsDoor,
                                });
                            }
                        }
                    }

                    var facilitiesOut = new List<FacilityRecord>(r.Facilities != null ? r.Facilities.Count : 0);
                    if (r.Facilities != null)
                    {
                        var seenFac = new HashSet<(string kind, double x, double y)>();
                        foreach (var fac in r.Facilities)
                        {
                            if (fac.X < -4f || fac.X > r.TmW + 4f || fac.Y < -4f || fac.Y > r.TmH + 4f)
                                continue;
                            if (!seenFac.Add((fac.Kind ?? "", Math.Round(fac.X, 1), Math.Round(fac.Y, 1))))
                                continue;
                            ComputeSafeLanding(r, fac.X, fac.Y, out float fsx, out float fsy);
                            facilitiesOut.Add(new FacilityRecord
                            {
                                Kind = fac.Kind,
                                Name = fac.Name,
                                Lx = Round2(fac.X),
                                Ly = Round2(fac.Y),
                                Mx = Round2(pos.x + fac.X - OX),
                                My = Round2(TH - (pos.y + fac.Y - OY)),
                                SafeX = fsx,
                                SafeY = fsy,
                                Conds = fac.Conds ?? new List<ConditionRecord>(),
                            });
                        }
                    }

                    totalKeptPlatforms += r.Platforms?.Count ?? 0;
                    totalRemovedWallPatches += r.RemovedWallPatches;
                    var barriersOut = new List<DynamicBarrierRecord>();
                    if (r.Barriers != null && r.Barriers.Count > 0)
                    {
                        bool hasCropBar = roomCrops.TryGetValue(sc, out var bcr);
                        float bxMin = hasCropBar ? bcr.X0 : 0f;
                        float byMin = hasCropBar ? bcr.Y0 : 0f;
                        float bxMax = hasCropBar ? bcr.X1 : r.TmW;
                        float byMax = hasCropBar ? bcr.Y1 : r.TmH;
                        foreach (var br in r.Barriers)
                        {
                            float cx0 = Clamp(br.Box.X0, bxMin, bxMax);
                            float cy0 = Clamp(br.Box.Y0, byMin, byMax);
                            float cx1 = Clamp(br.Box.X1, bxMin, bxMax);
                            float cy1 = Clamp(br.Box.Y1, byMin, byMax);
                            if (cx1 - cx0 < 0.2f || cy1 - cy0 < 0.2f) continue;

                            float bmx0 = Round2(pos.x + cx0 - OX);
                            float bmx1 = Round2(pos.x + cx1 - OX);
                            float bmy0 = Round2(TH - (pos.y + cy1 - OY));
                            float bmy1 = Round2(TH - (pos.y + cy0 - OY));

                            bool isBw = string.Equals(br.Kind, "breakable", StringComparison.Ordinal);
                            if (isBw) { bwTotal++; if (br.Tracked) bwTracked++; }
                            else { gateTotal++; if (br.Tracked) gateTracked++; }

                            barriersOut.Add(new DynamicBarrierRecord
                            {
                                Kind = br.Kind,
                                Mx0 = bmx0,
                                My0 = bmy0,
                                Mx1 = bmx1,
                                My1 = bmy1,
                                Tracked = br.Tracked,
                                Track = br.Track,
                                Conds = (br.Conds != null && br.Conds.Count > 0) ? br.Conds : null,
                            });
                        }
                    }

                    var fishingOut = new List<FishingSpotRecord>();
                    if (r.FishingSpots != null && r.FishingSpots.Count > 0)
                    {
                        var seenFish = new HashSet<(int gx, int gy)>();
                        foreach (var fs in r.FishingSpots)
                        {
                            if (fs.X < -4f || fs.X > r.TmW + 4f || fs.Y < -4f || fs.Y > r.TmH + 4f)
                                continue;
                            if (!seenFish.Add(((int)Math.Round(fs.X * 0.5), (int)Math.Round(fs.Y * 0.5))))
                                continue;
                            ComputeSafeLanding(r, fs.X, fs.Y, out float fsx, out float fsy);
                            fishingOut.Add(new FishingSpotRecord
                            {
                                Name = fs.Name ?? "",
                                Lx = Round2(fs.X),
                                Ly = Round2(fs.Y),
                                Mx = Round2(pos.x + fs.X - OX),
                                My = Round2(TH - (pos.y + fs.Y - OY)),
                                SafeX = fsx,
                                SafeY = fsy,
                                RequiredLureType = fs.RequiredLureType,
                                Catches = (fs.Catches != null && fs.Catches.Count > 0) ? fs.Catches : null,
                                PersistentTrack = fs.PersistentTrack,
                            });
                        }
                    }

                    var wishSourcesOut = new List<WishTargetSourceRecord>();
                    if (r.WishSources != null && r.WishSources.Count > 0)
                    {
                        var aggregated = WishAndFishingRules.AggregateRoomWishSources(r.WishSources, r.TmW, r.TmH);
                        for (int wi = 0; wi < aggregated.Count; wi++)
                        {
                            var ag = aggregated[wi];
                            ComputeSafeLanding(r, ag.X, ag.Y, out float wsx, out float wsy);
                            wishSourcesOut.Add(new WishTargetSourceRecord
                            {
                                Kind = ag.Kind,
                                Key = ag.Key,
                                Count = ag.Count,
                                Lx = Round2(ag.X),
                                Ly = Round2(ag.Y),
                                Mx = Round2(pos.x + ag.X - OX),
                                My = Round2(TH - (pos.y + ag.Y - OY)),
                                SafeX = wsx,
                                SafeY = wsy,
                                Track = ag.Track,
                                Conds = (ag.Conds != null && ag.Conds.Count > 0) ? ag.Conds : null,
                            });
                        }
                    }

                    indexObj.Rooms.Add(new RoomRecord
                    {
                        Id = rid,
                        SceneLower = sc,
                        RawScene = rawSceneNames.TryGetValue(sc, out var rawSc) ? rawSc : sc,
                        Zh = zr.Zh,
                        En = zr.En,
                        Rx = pos.x,
                        Ry = pos.y,
                        X = mx0,
                        Y = my0,
                        W = mw,
                        H = mh,
                        Tw = r.TmW,
                        Th = r.TmH,
                        EntryGate = PickEntryGate(r),
                        IsMain = mainSet.Contains(sc),
                        Benches = benchesOut,
                        Transitions = transOut,
                        Facilities = facilitiesOut,
                        Barriers = barriersOut.Count > 0 ? barriersOut : null,
                        FishingSpots = fishingOut.Count > 0 ? fishingOut : null,
                        WishSources = wishSourcesOut.Count > 0 ? wishSourcesOut : null,
                    });
                }

                foreach (var kv in zoneAirPts)
                {
                    if (kv.Key == "other" || kv.Value.Count == 0) continue;
                    double twZ = 0;
                    foreach (var p in kv.Value) twZ += p.w;
                    if (twZ < 3000) continue;
                    double cx = 0, cy = 0;
                    foreach (var p in kv.Value) { cx += p.x * p.w; cy += p.y * p.w; }
                    cx /= twZ; cy /= twZ;
                    var zi = zidInfo[kv.Key];
                    indexObj.Zones.Add(new ZoneLabelRecord
                    {
                        Zh = zi.Zh,
                        En = zi.En,
                        Mx = (float)Math.Round(cx - OX, 1),
                        My = (float)Math.Round(TH - (cy - OY), 1),
                        R = zi.EdgeR,
                        G = zi.EdgeG,
                        B = zi.EdgeB,
                    });
                }

                foreach (var pb in panelBoxes)
                {
                    indexObj.Panels.Add(new PanelRecord
                    {
                        Zh = pb.Zh,
                        En = pb.En,
                        X = pb.X0 - OX,
                        Y = TH - (pb.Y1 - OY),
                        W = pb.X1 - pb.X0,
                        H = pb.Y1 - pb.Y0,
                    });
                }

                // Build collectibles directly from pure-C# extracted scene data + Lost Fleas (no static JSON needed!)
                foreach (string sc in orderedRooms)
                {
                    var r = rooms[sc];
                    var pos = worldPos[sc];
                    int rid = sceneToRid[sc];
                    string rawSc = rawSceneNames.TryGetValue(sc, out var resolvedSc) ? resolvedSc : sc;
                    foreach (var it in r.Collectibles)
                    {
                        ComputeSafeLanding(r, it.X, it.Y, out float sx, out float sy);
                        indexObj.Items.Add(new ItemRecord
                        {
                            Rid = rid,
                            SceneLower = sc,
                            RawScene = rawSc,
                            Cat = it.Cat,
                            Name = !string.IsNullOrEmpty(it.Name) ? it.Name : (!string.IsNullOrEmpty(it.Go) ? it.Go : it.Cat),
                            Go = it.Go ?? "",
                            Act = !string.IsNullOrEmpty(it.Act) ? it.Act : "All",
                            Lx = Round2(it.X),
                            Ly = Round2(it.Y),
                            Mx = Round2(pos.x + it.X - OX),
                            My = Round2(TH - (pos.y + it.Y - OY)),
                            SafeX = sx,
                            SafeY = sy,
                            Track = it.Track,
                            Conds = it.Conds ?? new List<ConditionRecord>(),
                        });
                    }
                }
                AppendLostFleas(rooms, worldPos, sceneToRid, rawSceneNames, OX, OY, TH, indexObj.Items);

                cancellationToken.ThrowIfCancellationRequested();
                string jsonText = JsonConvert.SerializeObject(indexObj, Formatting.None);
                File.WriteAllText(tmpIdx, jsonText);

                // Transactional swap into final data directory (tiles + RLE first, index JSON last)
                var allSwaps = new List<(string TmpPath, string FinalPath)>(tileSwapList.Count + 2);
                allSwaps.AddRange(tileSwapList);
                allSwaps.Add((tmpRle, Path.Combine(outDataDir, "room_owner.rle")));
                allSwaps.Add((tmpIdx, Path.Combine(outDataDir, "terrain_index.json")));
                CommitFileSwaps(allSwaps);

                // Clean up stale terrain PNG tiles from previous scale/schema builds
                var activeTiles = new HashSet<string>(tileRecords.Select(t => t.File), StringComparer.OrdinalIgnoreCase);
                CleanupStaleTileFiles(outDataDir, activeTiles);

                sw.Stop();
                string skippedNote = skippedEmptyTiles > 0 ? $", 剔除空块={skippedEmptyTiles}" : "";
                logInfo?.Invoke($"[真实地形重建] 完成！画布={TW}x{TH} ({scale}x, {tileRecords.Count}块, 单块<={MaxTilePixelSize}px{skippedNote}), 房间={indexObj.Rooms.Count}, 长椅={totalBenches}, 收集物={indexObj.Items.Count}, 耗时={sw.Elapsed.TotalSeconds:F1}s");
                logInfo?.Invoke($"[真实地形重建] 碰撞体分流：保留平台={totalKeptPlatforms}, 剔除补墙/防滑/战斗闸={totalRemovedWallPatches}; 可破坏墙动态追踪={bwTracked}/{bwTotal}, 机关门/铁闸动态追踪={gateTracked}/{gateTotal}");

                return new BuildResult
                {
                    Success = true,
                    RoomCount = indexObj.Rooms.Count,
                    ItemCount = indexObj.Items.Count,
                    BenchCount = totalBenches,
                    ImgW = TW,
                    ImgH = TH,
                    ElapsedSeconds = sw.Elapsed.TotalSeconds,
                };
            }
            catch (OperationCanceledException)
            {
                CleanupTempFiles(createdTmpPaths);
                return Fail("重建已取消");
            }
            catch (Exception ex)
            {
                CleanupTempFiles(createdTmpPaths);
                return Fail(ex.ToString());
            }
        }

        private readonly struct CommittedSwap
        {
            public readonly string FinalPath;
            public readonly string BackupPath;
            public readonly bool ExistedBefore;

            public CommittedSwap(string finalPath, string backupPath, bool existedBefore)
            {
                FinalPath = finalPath;
                BackupPath = backupPath;
                ExistedBefore = existedBefore;
            }
        }

        internal static void CommitFileSwaps(
            IReadOnlyList<(string TmpPath, string FinalPath)> swaps,
            Action<string> beforeReplace = null,
            Action<string, string, string> replaceExistingFile = null,
            Action<string> onRollback = null)
        {
            if (swaps == null)
                throw new ArgumentNullException(nameof(swaps));
            if (swaps.Count == 0)
                return;

            for (int i = 0; i < swaps.Count; i++)
            {
                if (string.IsNullOrEmpty(swaps[i].TmpPath))
                    throw new ArgumentException($"Swap entry {i} has an empty temporary path.", nameof(swaps));
                if (string.IsNullOrEmpty(swaps[i].FinalPath))
                    throw new ArgumentException($"Swap entry {i} has an empty final path.", nameof(swaps));
            }

            var committed = new List<CommittedSwap>(swaps.Count);
            try
            {
                for (int i = 0; i < swaps.Count; i++)
                {
                    var (tmpPath, finalPath) = swaps[i];
                    beforeReplace?.Invoke(finalPath);

                    if (File.Exists(finalPath))
                    {
                        string bakPath = finalPath + ".bak";
                        TryDeleteFileBestEffort(bakPath);
                        ReplaceExistingWithBackup(tmpPath, finalPath, bakPath, replaceExistingFile);
                        committed.Add(new CommittedSwap(finalPath, bakPath, existedBefore: true));
                    }
                    else
                    {
                        File.Move(tmpPath, finalPath);
                        committed.Add(new CommittedSwap(finalPath, backupPath: null, existedBefore: false));
                    }
                }
            }
            catch
            {
                for (int j = committed.Count - 1; j >= 0; j--)
                {
                    CommittedSwap entry = committed[j];
                    onRollback?.Invoke(entry.FinalPath);
                    if (entry.ExistedBefore)
                    {
                        if (TryRestoreFromBackup(entry.BackupPath, entry.FinalPath, replaceExistingFile))
                        {
                            TryDeleteFileBestEffort(entry.BackupPath);
                        }
                    }
                    else
                    {
                        TryDeleteFileBestEffort(entry.FinalPath);
                    }
                }

                for (int k = 0; k < swaps.Count; k++)
                {
                    TryDeleteFileBestEffort(swaps[k].TmpPath);
                }

                throw;
            }

            for (int j = 0; j < committed.Count; j++)
            {
                if (!string.IsNullOrEmpty(committed[j].BackupPath))
                {
                    TryDeleteFileBestEffort(committed[j].BackupPath);
                }
            }
        }

        private static void ReplaceExistingWithBackup(
            string tmpPath,
            string finalPath,
            string bakPath,
            Action<string, string, string> replaceExistingFile)
        {
            try
            {
                if (replaceExistingFile != null)
                {
                    replaceExistingFile(tmpPath, finalPath, bakPath);
                }
                else
                {
                    File.Replace(tmpPath, finalPath, bakPath, ignoreMetadataErrors: true);
                }
                return;
            }
            catch (Exception ex) when (ex is PlatformNotSupportedException or NotSupportedException or IOException)
            {
                bool bakExists = File.Exists(bakPath);
                bool tmpExists = File.Exists(tmpPath);
                bool finalExists = File.Exists(finalPath);

                if (bakExists)
                {
                    if (!finalExists || !tmpExists)
                    {
                        if (TryRestoreFromBackup(bakPath, finalPath, replaceExistingFile))
                        {
                            TryDeleteFileBestEffort(bakPath);
                        }
                    }
                    else
                    {
                        TryDeleteFileBestEffort(bakPath);
                    }
                    throw;
                }

                if (!tmpExists || !finalExists)
                {
                    throw;
                }
            }

            File.Move(finalPath, bakPath);
            try
            {
                File.Move(tmpPath, finalPath);
            }
            catch
            {
                if (!File.Exists(finalPath) && File.Exists(bakPath))
                {
                    if (TryRestoreFromBackup(bakPath, finalPath, replaceExistingFile))
                    {
                        TryDeleteFileBestEffort(bakPath);
                    }
                }
                else if (File.Exists(finalPath))
                {
                    TryDeleteFileBestEffort(bakPath);
                }
                throw;
            }
        }

        private static bool TryRestoreFromBackup(
            string bakPath,
            string finalPath,
            Action<string, string, string> replaceExistingFile)
        {
            if (string.IsNullOrEmpty(bakPath) || !File.Exists(bakPath))
                return false;

            try
            {
                if (File.Exists(finalPath))
                {
                    bool replaced = false;
                    try
                    {
                        if (replaceExistingFile != null)
                        {
                            replaceExistingFile(bakPath, finalPath, null);
                        }
                        else
                        {
                            File.Replace(bakPath, finalPath, null, ignoreMetadataErrors: true);
                        }
                        replaced = true;
                    }
                    catch (Exception ex) when (ex is PlatformNotSupportedException or NotSupportedException or IOException)
                    {
                    }

                    if (!replaced && File.Exists(bakPath))
                    {
                        if (File.Exists(finalPath))
                            File.Delete(finalPath);
                        File.Move(bakPath, finalPath);
                    }
                }
                else
                {
                    File.Move(bakPath, finalPath);
                }
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void TryDeleteFileBestEffort(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void CleanupTempFiles(List<string> paths)
        {
            for (int i = 0; i < paths.Count; i++)
            {
                TryDeleteFileBestEffort(paths[i]);
            }
        }

        private static void CleanupStaleTileFiles(string outDataDir, HashSet<string> activeTiles)
        {
            try
            {
                foreach (string file in Directory.GetFiles(outDataDir, "terrain_*.png"))
                {
                    string name = Path.GetFileName(file);
                    if (!activeTiles.Contains(name))
                    {
                        TryDeleteFileBestEffort(file);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static BuildResult Fail(string msg) => new BuildResult { Success = false, Error = msg };

        private static float Round2(double v) => (float)Math.Round(v, 2);

        private static void ComputeSafeLanding(ExtractedRoom r, float x, float y, out float safeX, out float safeY)
        {
            int w = r.TmW, h = r.TmH;
            byte[] air = r.AirGrid;
            int ix = Math.Max(1, Math.Min(w - 2, (int)Math.Round(x, MidpointRounding.ToEven)));
            int iy = Math.Max(1, Math.Min(h - 3, (int)Math.Round(y, MidpointRounding.ToEven)));

            bool InHazard(float px, float py)
            {
                foreach (var hz in r.Hazards)
                {
                    if ((hz.X0 - 0.6f) <= px && px <= (hz.X1 + 0.6f) && (hz.Y0 - 0.6f) <= py && py <= (hz.Y1 + 0.8f))
                        return true;
                }
                return false;
            }

            bool IsOpen2(int gx, int gy)
            {
                if (gx < 1 || gx >= w - 1 || gy < 1 || gy >= h - 2) return false;
                return air[gy * w + gx] != 0 && air[(gy + 1) * w + gx] != 0 && !InHazard(gx + 0.5f, gy + 0.5f);
            }

            if (IsOpen2(ix, iy))
            {
                for (int drop = 0; drop < 6; drop++)
                {
                    int gy = iy - drop;
                    if (gy <= 0) break;
                    if (air[(gy - 1) * w + ix] == 0 && IsOpen2(ix, gy))
                    {
                        safeX = Round2(ix + 0.5);
                        safeY = Round2(gy + 1.15);
                        return;
                    }
                }
                safeX = Round2(ix + 0.5);
                safeY = Round2(iy + 0.5);
                return;
            }

            int bestFloorD2 = int.MaxValue, bestFloorX = 0, bestFloorY = 0;
            int bestAirD2 = int.MaxValue, bestAirX = 0, bestAirY = 0;
            for (int rad = 1; rad <= 12; rad++)
            {
                for (int dy = -rad; dy <= rad; dy++)
                {
                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        if (Math.Abs(dx) != rad && Math.Abs(dy) != rad) continue;
                        int gx = ix + dx, gy = iy + dy;
                        if (!IsOpen2(gx, gy)) continue;
                        int d2 = dx * dx + dy * dy;
                        if (gy > 0 && air[(gy - 1) * w + gx] == 0)
                        {
                            if (d2 < bestFloorD2) { bestFloorD2 = d2; bestFloorX = gx; bestFloorY = gy; }
                        }
                        else
                        {
                            if (d2 < bestAirD2) { bestAirD2 = d2; bestAirX = gx; bestAirY = gy; }
                        }
                    }
                }
                if (bestFloorD2 != int.MaxValue)
                {
                    safeX = Round2(bestFloorX + 0.5);
                    safeY = Round2(bestFloorY + 1.15);
                    return;
                }
            }

            if (bestAirD2 != int.MaxValue)
            {
                safeX = Round2(bestAirX + 0.5);
                safeY = Round2(bestAirY + 0.5);
                return;
            }

            safeX = Round2(x);
            safeY = Round2(y + 0.5);
        }

        private static string PickEntryGate(ExtractedRoom r)
        {
            if (r.Transitions.Count == 0) return "left1";
            float w = r.TmW > 0 ? r.TmW : 9999f;
            float h = r.TmH > 0 ? r.TmH : 9999f;
            string bestName = r.Transitions[0].Name;
            int bestScore = int.MinValue;
            foreach (var tp in r.Transitions)
            {
                string name = (tp.Name ?? "").ToLowerInvariant();
                bool inBounds = tp.X >= -6f && tp.X <= w + 6f && tp.Y >= -6f && tp.Y <= h + 6f;
                int s = 0;
                if (tp.Active) s += 100;
                if (inBounds) s += 50;
                if (!tp.IsDoor) s += 20;
                if (name.StartsWith("left", StringComparison.Ordinal) || name.StartsWith("right", StringComparison.Ordinal)) s += 15;
                else if (name.StartsWith("door", StringComparison.Ordinal)) s += 10;
                else if (name.StartsWith("top", StringComparison.Ordinal)) s += 5;
                if (s > bestScore) { bestScore = s; bestName = tp.Name; }
            }
            return bestName;
        }
    }
}
