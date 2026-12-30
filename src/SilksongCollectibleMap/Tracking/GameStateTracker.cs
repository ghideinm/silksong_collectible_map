using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using GlobalEnums;
using UnityEngine;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Tracks all live game state (visited/mapped scenes, zone map ownership via GameMap.HasMapForScene,
    /// vanilla bench/cocoon pins, Act 1/2/3 stage, collectible picked-up status, native Sprite atlas,
    /// and real-time Hornet &amp; Silk Cocoon map coordinates).
    /// </summary>
    public sealed partial class GameStateTracker : IDisposable
    {
        private readonly TerrainAssetStore _assets;
        private readonly ManualLogSource _log;
        private readonly HashSet<string> _loggedProbeErrSigs = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();

        // Per-room live flags (length = Index.Rooms.Count)
        public bool[] RoomHasZoneMap { get; private set; }
        public bool[] RoomVisited { get; private set; }
        public bool[] RoomBright { get; private set; }
        public byte[] RoomFogTier { get; private set; }
        public int[] RoomRemainingCount { get; private set; }

        // Live scene sets (case-insensitive)
        private readonly HashSet<string> _visitedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _mappedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _benchEncSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // SceneData snapshots
        private readonly Dictionary<(string, string), bool> _pBoolSnap = new Dictionary<(string, string), bool>();
        private readonly Dictionary<(string, string), int> _pIntSnap = new Dictionary<(string, string), int>();
        private readonly Dictionary<(string, string), int> _geoRockSnap = new Dictionary<(string, string), int>();

        // Active-scene cached collectible components (rebuilt only on scene change instead of scanning every refresh)
        private string _liveCacheScene = "";
        private float _liveCacheRecheckAt;
        private GeoRock[] _liveGeoRocks = Array.Empty<GeoRock>();
        private RosaryCache[] _liveRosaryCaches = Array.Empty<RosaryCache>();
        private BreakableHolder[] _liveBreakableHolders = Array.Empty<BreakableHolder>();
        private Breakable[] _liveBreakables = Array.Empty<Breakable>();
        private CollectableItemPickup[] _liveItemPickups = Array.Empty<CollectableItemPickup>();
        private CurrencyObjectBase[] _liveCurrencyObjs = Array.Empty<CurrencyObjectBase>();
        private PersistentBoolItem[] _livePersistentBools = Array.Empty<PersistentBoolItem>();
        private readonly List<(PersistentBoolItem Pi, HutongGames.PlayMaker.FsmBool Activated)> _liveChestBools = new List<(PersistentBoolItem, HutongGames.PlayMaker.FsmBool)>();

        // Reflection caches
        private readonly Dictionary<string, MemberInfo> _pdMemberCache = new Dictionary<string, MemberInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Type, (FieldInfo Scenes, FieldInfo List)> _persistContainerFields = new Dictionary<Type, (FieldInfo, FieldInfo)>();
        private readonly Dictionary<Type, (FieldInfo SceneName, FieldInfo Id, FieldInfo Value)> _persistItemFields = new Dictionary<Type, (FieldInfo, FieldInfo, FieldInfo)>();
        private readonly Dictionary<Type, (FieldInfo SceneName, FieldInfo Id, FieldInfo HitsLeft)> _geoRockEntryFields = new Dictionary<Type, (FieldInfo, FieldInfo, FieldInfo)>();
        private FieldInfo _sdBoolsField;
        private FieldInfo _sdIntsField;
        private FieldInfo _sdGeoRocksField;
        private bool _sdFieldsResolved;

        // Native & procedural sprites + localized official Chinese names
        private readonly Dictionary<string, Sprite> _fallbackSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Sprite> _nativeByName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _localizedNameByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Sprite> _nativeByCat = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        public Sprite BenchSprite { get; private set; }
        public Sprite HornetSprite { get; private set; }
        public Sprite CocoonSprite { get; private set; }
        private Sprite _fallbackHornetSprite;
        private bool _nativeHornetLoaded;
        private bool _nativeBenchLoaded;
        private bool _nativeCocoonLoaded;
        private bool _nativeSpritesLoaded;
        private readonly HashSet<string> _attemptedNativeIconKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _attemptedNativeNameKeys = new HashSet<string>(StringComparer.Ordinal);

        // Cached GameMap spatial projection & QuestMapMarker handles (zero hardcoding)
        private struct VanillaSceneBounds
        {
            public RoomRecord Room;
            public MapZone Zone;
            public float MinX;
            public float MaxX;
            public float MinY;
            public float MaxY;
            public float Cx;
            public float Cy;
        }

        private GameMap _cachedSpatialGameMap;
        private readonly List<VanillaSceneBounds> _vanillaSceneBounds = new List<VanillaSceneBounds>(256);
        private readonly List<QuestMapMarker> _cachedQuestMarkers = new List<QuestMapMarker>(64);
        private readonly List<MapPin> _cachedPoiPins = new List<MapPin>(64);
        private readonly List<MapPin> _cachedBenchPins = new List<MapPin>(64);
        private TerrainIndex _indoorBenchLinksFor;
        private List<IndoorBenchLink> _indoorBenchLinks = new List<IndoorBenchLink>();
        private static readonly MethodInfo QuestMarkerIsActiveMethod = GameReflection.QuestMarkerIsActive;
        private static readonly FieldInfo QuestMarkerQuestField = GameReflection.QuestMarkerQuest;
        private static readonly FieldInfo QuestMarkerTargetSceneField = GameReflection.QuestMarkerTargetScene;
        private static readonly FieldInfo QuestMarkerQuickZoneField = GameReflection.QuestMarkerQuickZone;
        private static readonly FieldInfo MapMarkerInitialPosField = GameReflection.MapMarkerInitialPos;
        private static readonly FieldInfo DeactPdTestField = GameReflection.DeactPdTest;
        private static readonly FieldInfo GameMapSceneExcludeBoundsField = GameReflection.GameMapSceneExcludeBounds;
        private static readonly FieldInfo MapPinParentSceneField = GameReflection.MapPinParentScene;
        private static readonly FieldInfo GameMapMarkerTemplatesField = GameReflection.GameMapMarkerTemplates;
        private static readonly MethodInfo GameMapSceneTryBoundsMethod = GameReflection.GameMapSceneTryBounds;

        // HUD stats
        public int CurrentActNumber { get; private set; } = 1;
        public string CurrentActLabel { get; private set; } = "Act 1";
        public int RemCore { get; private set; }
        public int RemRelic { get; private set; }
        public int RemFlea { get; private set; }
        public int RemRosary { get; private set; }
        public int RemShards { get; private set; }
        public int VisibleBenchCount { get; private set; }

        // Cached visible pins, unexplored exits, and room transition connectors
        public List<MapPinTarget> VisiblePins { get; } = new List<MapPinTarget>(256);
        public List<UnexploredExitMarker> UnexploredExits { get; } = new List<UnexploredExitMarker>(64);
        public List<DynamicBarrierMarker> VisibleBarriers { get; } = new List<DynamicBarrierMarker>(256);
        public List<RoomConnectorEdge> RoomConnectors { get; } = new List<RoomConnectorEdge>(128);
        public int PinsVersion { get; private set; }

        public GameStateTracker(TerrainAssetStore assets, ManualLogSource log = null)
        {
            _assets = assets;
            _log = log;
            int n = assets.Index?.Rooms?.Count ?? 0;
            RoomHasZoneMap = new bool[n];
            RoomVisited = new bool[n];
            RoomBright = new bool[n];
            RoomFogTier = new byte[n];
            RoomRemainingCount = new int[n];
            BuildFallbackSprites();
        }

        public void Dispose()
        {
            for (int i = 0; i < _ownedSprites.Count; i++)
            {
                if (_ownedSprites[i] != null) UnityEngine.Object.Destroy(_ownedSprites[i]);
            }
            _ownedSprites.Clear();

            for (int i = 0; i < _ownedTextures.Count; i++)
            {
                if (_ownedTextures[i] != null) UnityEngine.Object.Destroy(_ownedTextures[i]);
            }
            _ownedTextures.Clear();

            _fallbackSprites.Clear();
            GC.SuppressFinalize(this);
        }

        private void LogProbeDebug(string context, Exception ex)
        {
            _log?.LogDebug($"[真实地形地图] {context} 跳过: {ex.GetType().Name}: {ex.Message}");
        }

        private void LogProbeOnce(string context, Exception ex, string detail = null)
        {
            if (_log == null)
                return;

            string sig = $"{context}|{SpriteAssignGuard.FormatExceptionSignature(ex, context)}";
            if (SpriteAssignGuard.ShouldLogSignature(_loggedProbeErrSigs, sig))
            {
                string suffix = string.IsNullOrEmpty(detail) ? "" : $" [{detail}]";
                _log.LogWarning($"[真实地形地图] {context}{suffix} 异常（已回退，同类异常仅记录一次）: {ex}");
            }
        }


        public void Refresh(
            GameMap gameMap,
            bool revealAllTerrain,
            bool showUnvisitedCollectibles,
            bool ignoreZoneMapForCollectibles,
            bool ignoreVanillaBenchPin,
            bool showIndoorBenchesOnMainMap,
            bool showAllActs,
            bool showCollectedItems,
            bool highlightUnexploredExits,
            bool showRoomConnectors,
            bool isChineseUi,
            bool showTechnicalSceneIds,
            bool useNativeIcons,
            bool showCore,
            bool showRelic,
            bool showFlea,
            bool showRosary,
            bool showShards,
            bool showQuestPins,
            bool showPoiAndMarkers,
            bool showWishTargets,
            bool showFishingSpots,
            float unvisitedRoomOpacity,
            float unmappedZoneOpacity)
        {
            if (!_assets.IsLoaded || _assets.Index == null) return;

            TryLoadNativeSprites(gameMap);

            var pd = PlayerData.instance;
            UpdateActLabel(pd, isChineseUi);
            RefreshSceneSets(pd);
            RefreshSceneDataSnapshots();

            string currentScene = GameManager.instance != null ? (GameManager.instance.sceneName ?? "") : "";
            string currentBaseScene = NativePinHelpers.StripStateVariantSuffix(currentScene);
            var rooms = _assets.Index.Rooms;
            int rCount = rooms.Count;
            if (RoomHasZoneMap.Length != rCount)
            {
                RoomHasZoneMap = new bool[rCount];
                RoomVisited = new bool[rCount];
                RoomBright = new bool[rCount];
                RoomFogTier = new byte[rCount];
                RoomRemainingCount = new int[rCount];
            }
            else
            {
                Array.Clear(RoomRemainingCount, 0, rCount);
            }

            bool mapAll = pd != null && GetPdBool(pd, "mapAllRooms");

            for (int i = 0; i < rCount; i++)
            {
                var r = rooms[i];
                bool visited = _visitedSet.Contains(r.RawScene)
                            || _visitedSet.Contains(r.SceneLower)
                            || _mappedSet.Contains(r.RawScene)
                            || _mappedSet.Contains(r.SceneLower)
                            || string.Equals(currentScene, r.RawScene, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(currentBaseScene, r.RawScene, StringComparison.OrdinalIgnoreCase);

                bool hasMap = mapAll;
                if (!hasMap && gameMap != null)
                {
                    try
                    {
                        hasMap = gameMap.HasMapForScene(r.RawScene, out _);
                    }
                    catch (Exception ex)
                    {
                        hasMap = false;
                        LogProbeOnce("查询区域地图持有状态 HasMapForScene", ex, r.RawScene);
                    }
                }

                RoomVisited[i] = visited;
                RoomHasZoneMap[i] = hasMap;
                // Room lights up brightly when player owns zone map & visited it, or when full-map reveal cheat is ON
                bool bright = revealAllTerrain || (hasMap && visited);
                RoomBright[i] = bright;
                RoomFogTier[i] = bright
                    ? FogMaskCodec.TierBright
                    : (hasMap ? FogMaskCodec.TierUnvisitedRoom : FogMaskCodec.TierUnmappedZone);
            }

            _assets.UpdateFogTexture(RoomFogTier, unvisitedRoomOpacity, unmappedZoneOpacity);

            // Rebuild visible pins (Benches + Collectibles)
            VisiblePins.Clear();
            int benchesShown = 0;
            bool hasBenchPin = pd != null && pd.hasPinBench;

            for (int i = 0; i < rCount; i++)
            {
                var r = rooms[i];
                if (r.Benches == null || r.Benches.Count == 0) continue;

                bool showRoomBench;
                if (ignoreVanillaBenchPin || revealAllTerrain)
                {
                    showRoomBench = true;
                }
                else
                {
                    // Vanilla rule: must have zone map + bought Bench Pin + encountered/visited room
                    bool enc = _benchEncSet.Contains(r.RawScene) || _benchEncSet.Contains(r.SceneLower) || RoomVisited[i];
                    showRoomBench = RoomHasZoneMap[i] && hasBenchPin && enc;
                }

                if (!showRoomBench) continue;

                for (int b = 0; b < r.Benches.Count; b++)
                {
                    var bench = r.Benches[b];
                    if (bench.Conds != null && bench.Conds.Count > 0 && pd != null && !EvaluateConditions(bench.Conds, pd))
                        continue;
                    VisiblePins.Add(new MapPinTarget
                    {
                        IsBench = true,
                        IsCollected = false,
                        HasPrecomputedSafeSpot = true,
                        Key = bench.PreviewKey ?? PreviewCaptureService.MakeKey(r.RawScene, true, bench.Name, bench.Lx, bench.Ly),
                        RawScene = r.RawScene,
                        SceneLower = r.SceneLower,
                        EntryGate = r.EntryGate,
                        Title = MapLocale.T(isChineseUi, "Rest Bench", "长椅 (RestBench)"),
                        Subtitle = MapLocale.RoomDisplayName(isChineseUi, r, showTechnicalSceneIds),
                        Cat = "bench",
                        Lx = bench.Lx,
                        Ly = bench.Ly,
                        Mx = bench.Mx,
                        My = bench.My,
                        SafeX = bench.SafeX,
                        SafeY = bench.SafeY,
                        Sprite = BenchSprite,
                        Tint = Color.white
                    });
                    benchesShown++;
                }
            }

            if (showIndoorBenchesOnMainMap)
            {
                if (!ReferenceEquals(_indoorBenchLinksFor, _assets.Index))
                {
                    _indoorBenchLinksFor = _assets.Index;
                    _indoorBenchLinks = IndoorBenchResolver.BuildLinks(_assets.Index);
                }

                if (_indoorBenchLinks.Count > 0)
                {
                    var hostBenchPts = new Dictionary<int, List<(float Mx, float My)>>();
                    for (int li = 0; li < _indoorBenchLinks.Count; li++)
                    {
                        var link = _indoorBenchLinks[li];
                        var sub = link.SubRoom;
                        var host = link.HostRoom;
                        if (sub == null || host == null || sub.Benches == null || sub.Benches.Count == 0) continue;

                        bool showProxy;
                        if (ignoreVanillaBenchPin || revealAllTerrain)
                        {
                            showProxy = true;
                        }
                        else
                        {
                            // Scheme A (vanilla-aligned): inherit host room's zone map + Bench Pin + visited/encountered indoor room
                            bool enc = _benchEncSet.Contains(sub.RawScene) || _benchEncSet.Contains(sub.SceneLower) || RoomVisited[link.SubRoomIndex];
                            showProxy = RoomHasZoneMap[link.HostRoomIndex] && hasBenchPin && enc;
                        }
                        if (!showProxy) continue;

                        float baseMx, baseMy;
                        if (link.HasExactDoorPos)
                        {
                            baseMx = link.DoorMx;
                            baseMy = link.DoorMy;
                        }
                        else if (!TryFindVanillaBenchPosInRoom(gameMap, host, out baseMx, out baseMy))
                        {
                            GetHostFallbackBenchPos(host, out baseMx, out baseMy);
                        }

                        if (!hostBenchPts.TryGetValue(link.HostRoomIndex, out var pts))
                        {
                            pts = new List<(float Mx, float My)>();
                            if (host.Benches != null)
                            {
                                for (int hb = 0; hb < host.Benches.Count; hb++)
                                    pts.Add((host.Benches[hb].Mx, host.Benches[hb].My));
                            }
                            hostBenchPts[link.HostRoomIndex] = pts;
                        }

                        // Keep title concise (1 line) without repeating rawScene ID already shown on the coordinate line
                        string subShortName = MapLocale.RoomDisplayName(isChineseUi, sub, false);
                        string hostName = MapLocale.RoomDisplayName(isChineseUi, host, showTechnicalSceneIds);

                        for (int b = 0; b < sub.Benches.Count; b++)
                        {
                            var bench = sub.Benches[b];
                            if (bench.Conds != null && bench.Conds.Count > 0 && pd != null && !EvaluateConditions(bench.Conds, pd))
                                continue;
                            var pos = IndoorBenchResolver.ResolveAntiOverlap(baseMx, baseMy, host, pts, 14f);
                            pts.Add(pos);

                            VisiblePins.Add(new MapPinTarget
                            {
                                IsBench = true,
                                IsCollected = false,
                                HasPrecomputedSafeSpot = true,
                                Key = bench.PreviewKey ?? PreviewCaptureService.MakeKey(sub.RawScene, true, bench.Name, bench.Lx, bench.Ly),
                                RawScene = sub.RawScene,
                                SceneLower = sub.SceneLower,
                                EntryGate = sub.EntryGate,
                                Title = MapLocale.T(isChineseUi, $"Indoor Bench · {subShortName}", $"室内长椅 · {subShortName}"),
                                Subtitle = MapLocale.T(isChineseUi, $"Entrance: {hostName}", $"入口：{hostName}"),
                                Cat = "bench",
                                Lx = bench.Lx,
                                Ly = bench.Ly,
                                Mx = pos.Mx,
                                My = pos.My,
                                SafeX = bench.SafeX,
                                SafeY = bench.SafeY,
                                Sprite = BenchSprite,
                                Tint = Color.white
                            });
                            benchesShown++;
                        }
                    }
                }
            }
            VisibleBenchCount = benchesShown;

            int cCore = 0, cRelic = 0, cFlea = 0, cRosary = 0, cShards = 0;
            var items = _assets.Index.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                bool stageOk = showAllActs || EvaluateConditions(it.Conds, pd);
                if (!stageOk) continue;

                bool collected = IsCollected(it, pd);
                int rid = it.Rid;
                if (!collected)
                {
                    if (rid >= 0 && rid < rCount) RoomRemainingCount[rid]++;
                    switch (it.Cat)
                    {
                        case "core": cCore++; break;
                        case "relic": cRelic++; break;
                        case "flea": cFlea++; break;
                        case "rosary": cRosary++; break;
                        case "shards": cShards++; break;
                    }
                }
                else if (!showCollectedItems)
                {
                    continue;
                }

                bool catOn = it.Cat switch
                {
                    "core" => showCore,
                    "relic" => showRelic,
                    "flea" => showFlea,
                    "rosary" => showRosary,
                    "shards" => showShards,
                    _ => true
                };
                if (!catOn) continue;

                bool hasZoneMap = rid >= 0 && rid < rCount && RoomHasZoneMap[rid];
                bool isVisited = rid >= 0 && rid < rCount && RoomVisited[rid];

                bool visOk;
                if (revealAllTerrain)
                {
                    // Full-map reveal cheat ON
                    visOk = true;
                }
                else if (ignoreZoneMapForCollectibles)
                {
                    // Ignore zone map ownership, while still honoring showUnvisitedCollectibles vs visited room
                    visOk = showUnvisitedCollectibles || isVisited;
                }
                else if (showUnvisitedCollectibles)
                {
                    // Show all rooms inside owned zone maps
                    visOk = hasZoneMap;
                }
                else
                {
                    // Strict default: must own zone map AND have entered the room
                    visOk = hasZoneMap && isVisited;
                }
                if (!visOk) continue;

                RoomRecord room = (rid >= 0 && rid < rCount) ? rooms[rid] : null;
                string roomLabel = room != null
                    ? MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds)
                    : it.RawScene;
                string gate = room != null ? room.EntryGate : "left1";
                string catLabel = MapLocale.CategoryName(isChineseUi, it.Cat);
                string displayName = ResolveLocalizedItemName(it, isChineseUi);

                int subCollected = 0, subTotal = 0;
                if (it.Track != null && string.Equals(it.Track.Kind, "pBoolAll", StringComparison.Ordinal) && it.Track.Ids != null)
                {
                    CountMultiBoolProgress(it.Track.Ids, it.Track.Scene ?? it.SceneLower, _pBoolSnap, out subCollected, out subTotal);
                }

                VisiblePins.Add(new MapPinTarget
                {
                    IsBench = false,
                    IsCollected = collected,
                    CollectedSubCount = subCollected,
                    TotalSubCount = subTotal,
                    HasPrecomputedSafeSpot = true,
                    Key = it.PreviewKey ?? PreviewCaptureService.MakeKey(it.RawScene, false, string.IsNullOrEmpty(it.Go) ? it.Name : it.Go, it.Lx, it.Ly),
                    RawScene = it.RawScene,
                    SceneLower = it.SceneLower,
                    EntryGate = gate,
                    Title = displayName,
                    Subtitle = $"{catLabel} · {roomLabel}",
                    Cat = it.Cat,
                    Lx = it.Lx,
                    Ly = it.Ly,
                    Mx = it.Mx,
                    My = it.My,
                    SafeX = it.SafeX,
                    SafeY = it.SafeY,
                    Sprite = ResolveCollectibleSprite(it, useNativeIcons),
                    Tint = Color.white
                });
            }

            // Dynamic native Quest Pins directly from Silksong's GameMap (always visible above fog, zero hardcoding!)
            if (showQuestPins && gameMap != null)
            {
                AppendNativeQuestPins(gameMap, isChineseUi, showTechnicalSceneIds);
            }

            // Dynamic native POI pins (Bellway / Ventrica / Vendors / Spas / NPCs) + player-placed vanilla markers
            if (showPoiAndMarkers && gameMap != null)
            {
                AppendNativePoiPins(gameMap, pd, revealAllTerrain, isChineseUi, showTechnicalSceneIds);
                AppendPlayerCustomMarkers(gameMap, pd, revealAllTerrain, isChineseUi, showTechnicalSceneIds);
            }

            // Dynamic Active Wish target monsters & drop spots (#20, only accepted & uncompleted wishes)
            if (showWishTargets)
            {
                AppendActiveWishTargetPins(pd, revealAllTerrain, isChineseUi, showTechnicalSceneIds, useNativeIcons);
            }

            // Dynamic Fishing Spots & catch pool hover info (#22)
            if (showFishingSpots)
            {
                AppendFishingSpotPins(pd, revealAllTerrain, showUnvisitedCollectibles, ignoreZoneMapForCollectibles, isChineseUi, showTechnicalSceneIds, useNativeIcons);
            }

            // Build dynamic breakable wall & gate indicators (hide broken/opened barriers in real time)
            VisibleBarriers.Clear();
            for (int i = 0; i < rCount; i++)
            {
                var r = rooms[i];
                if (r.Barriers == null || r.Barriers.Count == 0) continue;
                bool showRoom = revealAllTerrain || RoomHasZoneMap[i] || RoomVisited[i];
                if (!showRoom) continue;

                float fogAlpha = RoomFogTier[i] switch
                {
                    FogMaskCodec.TierBright => 1f,
                    FogMaskCodec.TierUnvisitedRoom => Mathf.Clamp01(unvisitedRoomOpacity),
                    _ => Mathf.Clamp01(unmappedZoneOpacity),
                };
                if (fogAlpha <= 0.02f) continue;

                for (int bi = 0; bi < r.Barriers.Count; bi++)
                {
                    var br = r.Barriers[bi];
                    if (IsBarrierCleared(br, tr => IsTrackSatisfied(tr, pd), cs => EvaluateConditions(cs, pd)))
                        continue;

                    VisibleBarriers.Add(new DynamicBarrierMarker
                    {
                        Mx0 = br.Mx0,
                        My0 = br.My0,
                        Mx1 = br.Mx1,
                        My1 = br.My1,
                        IsBreakable = string.Equals(br.Kind, "breakable", StringComparison.Ordinal),
                        IsTracked = br.Tracked,
                        FogAlpha = fogAlpha,
                    });
                }
            }

            // Build Unexplored Exits (strictly frontier doors of ACTUALLY VISITED rooms!) & Room Connectors
            UnexploredExits.Clear();
            RoomConnectors.Clear();
            if (highlightUnexploredExits || showRoomConnectors)
            {
                var seenEdges = showRoomConnectors ? new HashSet<long>() : null;
                for (int i = 0; i < rCount; i++)
                {
                    var r = rooms[i];
                    if (r.Transitions == null || r.Transitions.Count == 0) continue;
                    bool srcVisited = RoomVisited[i];
                    bool srcVisible = revealAllTerrain || RoomBright[i] || srcVisited;
                    if (!srcVisible) continue;

                    for (int t = 0; t < r.Transitions.Count; t++)
                    {
                        var tr = r.Transitions[t];
                        if (string.IsNullOrEmpty(tr.TargetLower)) continue;
                        if (!_assets.RoomByScene.TryGetValue(tr.TargetLower, out var targetRoom) || targetRoom == null) continue;
                        int targetRid = targetRoom.Id;
                        if (targetRid < 0 || targetRid >= rCount || targetRid == i) continue;

                        // Strictly visited rooms only — never spam 1300+ unvisited rooms when RevealAllTerrain is ON!
                        if (highlightUnexploredExits && srcVisited && !RoomVisited[targetRid])
                        {
                            bool tooClose = false;
                            for (int e = 0; e < UnexploredExits.Count; e++)
                            {
                                var prev = UnexploredExits[e];
                                float dx = prev.Mx - tr.Mx;
                                float dy = prev.My - tr.My;
                                if (dx * dx + dy * dy < 12f * 12f) { tooClose = true; break; }
                            }
                            if (!tooClose)
                            {
                                PreviewCaptureService.TransitionToLocal(_assets.Index, r, tr, out float lx, out float ly);
                                float safeX = r.Tw > 8f ? Mathf.Clamp(lx, 4f, r.Tw - 4f) : lx;
                                float safeY = r.Th > 6f ? Mathf.Clamp(ly, 3f, r.Th - 3f) : ly;
                                UnexploredExits.Add(new UnexploredExitMarker
                                {
                                    Mx = tr.Mx,
                                    My = tr.My,
                                    Lx = lx,
                                    Ly = ly,
                                    SafeX = safeX,
                                    SafeY = safeY,
                                    IsDoor = tr.IsDoor,
                                    RawScene = r.RawScene,
                                    SceneLower = r.SceneLower,
                                    EntryGate = r.EntryGate,
                                    PreviewKey = PreviewCaptureService.MakeExitKey(r.RawScene, tr.TargetLower, lx, ly),
                                    TargetScene = targetRoom.RawScene,
                                    TargetLabel = MapLocale.RoomDisplayName(isChineseUi, targetRoom, showTechnicalSceneIds),
                                });
                            }
                        }

                        if (showRoomConnectors && seenEdges != null)
                        {
                            long pairKey = i < targetRid
                                ? (((long)i << 32) | (uint)targetRid)
                                : (((long)targetRid << 32) | (uint)i);
                            if (seenEdges.Add(pairKey))
                            {
                                float bx = targetRoom.X + targetRoom.W * 0.5f;
                                float by = targetRoom.Y + targetRoom.H * 0.5f;
                                if (targetRoom.Transitions != null)
                                {
                                    float bestSq = float.MaxValue;
                                    for (int k = 0; k < targetRoom.Transitions.Count; k++)
                                    {
                                        var back = targetRoom.Transitions[k];
                                        if (!string.Equals(back.TargetLower, r.SceneLower, StringComparison.OrdinalIgnoreCase)) continue;
                                        float dx = back.Mx - tr.Mx;
                                        float dy = back.My - tr.My;
                                        float sq = dx * dx + dy * dy;
                                        if (sq < bestSq) { bestSq = sq; bx = back.Mx; by = back.My; }
                                    }
                                }
                                float dSq = (bx - tr.Mx) * (bx - tr.Mx) + (by - tr.My) * (by - tr.My);
                                // Draw connectors for visible room gaps/offsets (> 4 and < 256 map units)
                                if (dSq > 4f * 4f && dSq < 256f * 256f)
                                {
                                    RoomConnectors.Add(new RoomConnectorEdge { Ax = tr.Mx, Ay = tr.My, Bx = bx, By = by });
                                }
                            }
                        }
                    }
                }
            }

            RemCore = cCore;
            RemRelic = cRelic;
            RemFlea = cFlea;
            RemRosary = cRosary;
            RemShards = cShards;
            PinsVersion++;
        }

        private string ResolveLocalizedItemName(ItemRecord it, bool isChineseUi)
        {
            if (isChineseUi && !string.IsNullOrEmpty(it.Name) && _localizedNameByKey.TryGetValue(it.Name, out var loc) && !string.IsNullOrEmpty(loc))
                return loc;
            string knownAbilityOrCrest = TryFormatKnownAbilityOrCrest(it.Name, isChineseUi);
            if (knownAbilityOrCrest != null) return knownAbilityOrCrest;
            if (it.Cat == "flea") return MapLocale.T(isChineseUi, "Lost Flea", "走失的跳蚤");
            if (it.Cat == "rosary")
            {
                string n = (it.Name ?? "").ToLowerInvariant();
                if (n.Contains("string") || n.Contains("hang")) return MapLocale.T(isChineseUi, "Rosary String", "悬挂念珠串");
                if (n.Contains("chest")) return MapLocale.T(isChineseUi, "Rosary Chest", "念珠宝箱");
                if (n.Contains("cache") || n.Contains("shrine")) return MapLocale.T(isChineseUi, "Rosary Cache / Shrine", "念珠堆 / 祭坛");
                if (n.Contains("rock") || n.Contains("deposit")) return MapLocale.T(isChineseUi, "Rosary Deposit", "念珠矿堆");
                return MapLocale.T(isChineseUi, "Rosary Beads", "一次性念珠");
            }
            if (it.Cat == "shards")
            {
                string n = (it.Name ?? "").ToLowerInvariant();
                if (n.Contains("chest")) return MapLocale.T(isChineseUi, "Shell Shard Chest", "甲壳碎片宝箱");
                if (n.Contains("fossil") || n.Contains("deposit") || n.Contains("rock")) return MapLocale.T(isChineseUi, "Shell Shard Deposit", "甲壳碎片矿");
                return MapLocale.T(isChineseUi, "Shell Shard Bundle", "甲壳碎片包");
            }
            if (!isChineseUi && !string.IsNullOrEmpty(it.Name))
                return it.Name.Replace('_', ' ');
            if (!string.IsNullOrEmpty(it.Name) && _localizedNameByKey.TryGetValue(it.Name, out var anyLoc) && !string.IsNullOrEmpty(anyLoc))
                return anyLoc;
            return string.IsNullOrEmpty(it.Name) ? MapLocale.T(isChineseUi, "Collectible", "未知收集物") : it.Name;
        }

        private static string TryFormatKnownAbilityOrCrest(string key, bool zh)
        {
            if (string.IsNullOrEmpty(key)) return null;
            return key switch
            {
                "hasNeedleThrow" => MapLocale.T(zh, "Silkspear", "丝之矛"),
                "hasDash" => MapLocale.T(zh, "Swift Step", "迅捷步"),
                "hasThreadSphere" => MapLocale.T(zh, "Thread Storm", "灵丝风暴"),
                "hasWalljump" => MapLocale.T(zh, "Cling Grip", "蛛攀术"),
                "hasSilkCharge" => MapLocale.T(zh, "Sharpdart", "丝之冲锋"),
                "hasHarpoonDash" => MapLocale.T(zh, "Clawline", "飞针冲刺"),
                "hasNeedolin" => MapLocale.T(zh, "Needolin", "织忆弦针"),
                "hasSuperJump" => MapLocale.T(zh, "Silk Soar", "灵丝升腾"),
                "hasSilkBomb" => MapLocale.T(zh, "Rune Rage", "符文之怒"),
                "hasDoubleJump" => MapLocale.T(zh, "Faydown Cloak", "二段跳"),
                "hasBrolly" => MapLocale.T(zh, "Drifter's Cloak", "滑翔披风"),
                "hasChargeSlash" => MapLocale.T(zh, "Needle Strike", "蓄力斩"),
                "hasParry" => MapLocale.T(zh, "Cross Stitch", "十字绣"),
                "Hunter" => MapLocale.T(zh, "Hunter Crest", "猎手纹章"),
                "Reaper" => MapLocale.T(zh, "Reaper Crest", "收割者纹章"),
                "Wanderer" => MapLocale.T(zh, "Wanderer Crest", "漫游者纹章"),
                "Warrior" => MapLocale.T(zh, "Beast Crest", "野兽纹章"),
                "Witch" => MapLocale.T(zh, "Witch Crest", "巫师纹章"),
                "Toolmaster" => MapLocale.T(zh, "Architect Crest", "建筑师纹章"),
                "Spell" => MapLocale.T(zh, "Shaman Crest", "萨满纹章"),
                "Seafarer" => MapLocale.T(zh, "Seafarer Crest", "航海者纹章"),
                _ => null,
            };
        }

        public bool TryGetHeroMapPos(out float mx, out float my, out RoomRecord curRoom)
        {
            mx = 0f; my = 0f; curRoom = null;
            if (!_assets.IsLoaded || _assets.Index == null) return false;
            var gm = GameManager.instance;
            var hc = HeroController.instance;
            if (gm == null || hc == null) return false;
            string sc = gm.sceneName;
            if (string.IsNullOrEmpty(sc)) return false;
            if (!_assets.RoomByScene.TryGetValue(sc, out curRoom))
            {
                string baseSc = NativePinHelpers.StripStateVariantSuffix(sc);
                if (string.Equals(baseSc, sc, StringComparison.OrdinalIgnoreCase) || !_assets.RoomByScene.TryGetValue(baseSc, out curRoom))
                    return false;
            }

            // Cast to Component so Silksong.GameLibs' publicized private HeroController.transform field is never bound.
            Vector3 p = ((Component)hc).transform.position;
            float clampedX = Mathf.Clamp(p.x, 0f, curRoom.Tw);
            float clampedY = Mathf.Clamp(p.y, 0f, curRoom.Th);
            mx = (curRoom.Rx + clampedX) - _assets.Index.Ox;
            my = _assets.Index.ImgH - ((curRoom.Ry + clampedY) - _assets.Index.Oy);
            return true;
        }

    }
}
