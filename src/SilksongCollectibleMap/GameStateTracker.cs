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
    public sealed class GameStateTracker : IDisposable
    {
        private readonly TerrainAssetStore _assets;
        private readonly ManualLogSource _log;
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();

        // Per-room live flags (length = Index.Rooms.Count)
        public bool[] RoomHasZoneMap { get; private set; }
        public bool[] RoomVisited { get; private set; }
        public bool[] RoomBright { get; private set; }
        public int[] RoomRemainingCount { get; private set; }

        // Live scene sets (case-insensitive)
        private readonly HashSet<string> _visitedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _mappedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _benchEncSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // SceneData snapshots
        private readonly Dictionary<(string, string), bool> _pBoolSnap = new Dictionary<(string, string), bool>();
        private readonly Dictionary<(string, string), int> _pIntSnap = new Dictionary<(string, string), int>();
        private readonly Dictionary<(string, string), int> _geoRockSnap = new Dictionary<(string, string), int>();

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
        private static readonly MethodInfo QuestMarkerIsActiveMethod = typeof(QuestMapMarker).GetMethod(
            "IsActive",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { typeof(bool), typeof(MapZone) },
            null);
        private static readonly FieldInfo QuestMarkerQuestField = typeof(QuestMapMarker).GetField("quest", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo QuestMarkerTargetSceneField = typeof(QuestMapMarker).GetField("targetSceneName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo QuestMarkerQuickZoneField = typeof(QuestMapMarker).GetField("quickMapZone", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo MapMarkerInitialPosField = typeof(MapMarkerArrow).GetField("initialPos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo DeactPdTestField = typeof(DeactivatePlayerDataTest).GetField("test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo GameMapSceneExcludeBoundsField = typeof(GameMapScene).GetField("excludeBounds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo MapPinParentSceneField = typeof(MapPin).GetField("parentScene", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo GameMapMarkerTemplatesField = typeof(GameMap).GetField("mapMarkerTemplates", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo GameMapSceneTryBoundsMethod = typeof(GameMapScene).GetMethod(
            "TryGetSpriteBounds",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { typeof(Bounds).MakeByRefType() },
            null);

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

        private Sprite RegisterOwnedSprite(Texture2D tex, Sprite sprite)
        {
            _ownedTextures.Add(tex);
            _ownedSprites.Add(sprite);
            return sprite;
        }

        private void LogProbeDebug(string context, Exception ex)
        {
            _log?.LogDebug($"[真实地形地图] {context} 跳过: {ex.GetType().Name}: {ex.Message}");
        }

        private void BuildFallbackSprites()
        {
            _fallbackSprites["core"] = CreateDiamondSprite(new Color(1.00f, 0.37f, 0.49f, 1f), new Color(0.22f, 0.04f, 0.08f, 1f));
            _fallbackSprites["relic"] = CreateHexSprite(new Color(0.73f, 0.51f, 1.00f, 1f), new Color(0.16f, 0.06f, 0.30f, 1f));
            _fallbackSprites["flea"] = CreateRingCircleSprite(new Color(0.29f, 0.91f, 0.60f, 1f), new Color(0.92f, 1.00f, 0.96f, 1f), new Color(0.04f, 0.24f, 0.14f, 1f));
            _fallbackSprites["rosary"] = CreateRingCircleSprite(new Color(1.00f, 0.58f, 0.26f, 1f), new Color(1.00f, 0.86f, 0.72f, 1f), new Color(0.28f, 0.10f, 0.02f, 1f));
            _fallbackSprites["shards"] = CreateDiamondSprite(new Color(0.37f, 0.77f, 1.00f, 1f), new Color(0.06f, 0.18f, 0.28f, 1f));
            _fallbackSprites["quest"] = CreateDiamondSprite(new Color(1.00f, 0.88f, 0.44f, 1f), new Color(0.28f, 0.16f, 0.04f, 1f));
            _fallbackSprites["poi"] = CreateRingCircleSprite(new Color(0.76f, 0.88f, 1.00f, 1f), new Color(0.96f, 0.98f, 1.00f, 1f), new Color(0.10f, 0.18f, 0.28f, 1f));
            _fallbackSprites["marker"] = CreateDiamondSprite(new Color(0.95f, 0.78f, 0.42f, 1f), new Color(0.24f, 0.14f, 0.04f, 1f));

            BenchSprite = CreateRingCircleSprite(new Color(1.00f, 0.82f, 0.28f, 1f), new Color(1.00f, 0.96f, 0.82f, 1f), new Color(0.22f, 0.14f, 0.03f, 1f));
            _fallbackHornetSprite = CreateHornetMaskSprite();
            HornetSprite = _fallbackHornetSprite;
            CocoonSprite = CreateRingCircleSprite(new Color(0.95f, 0.96f, 1.00f, 1f), new Color(0.75f, 0.88f, 1.00f, 1f), new Color(0.10f, 0.14f, 0.24f, 1f));
        }

        public void TryLoadNativeSprites(GameMap gameMap)
        {
            if (gameMap != null && (!_nativeHornetLoaded || !_nativeBenchLoaded || !_nativeCocoonLoaded))
            {
                // Native Hornet compass icon (tk2dSprite / MeshRenderer OR SpriteRenderer fallback!)
                if (!_nativeHornetLoaded)
                {
                    try
                    {
                        var compField = typeof(GameMap).GetField("compassIcon", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (compField?.GetValue(gameMap) is GameObject compGo && compGo != null)
                        {
                            Sprite extracted = null;
                            var tk2d = compGo.GetComponentInChildren<tk2dBaseSprite>(true);
                            if (tk2d != null)
                                extracted = ExtractTk2dSprite(tk2d);
                            if (extracted == null)
                            {
                                var sr = compGo.GetComponentInChildren<SpriteRenderer>(true);
                                if (sr != null && sr.sprite != null) extracted = sr.sprite;
                            }
                            if (extracted != null)
                            {
                                HornetSprite = extracted;
                                _nativeHornetLoaded = true;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug("读取大黄蜂罗盘图标", ex);
                    }
                }

                // Native Bench pin sprite
                if (!_nativeBenchLoaded)
                {
                    try
                    {
                        foreach (var sr in gameMap.GetComponentsInChildren<SpriteRenderer>(true))
                        {
                            if (sr == null || sr.sprite == null) continue;
                            string n = (sr.gameObject.name + "_" + sr.sprite.name).ToLowerInvariant();
                            if (n.Contains("bench") && (n.Contains("pin") || n.Contains("icon") || n.Contains("map")))
                            {
                                BenchSprite = sr.sprite;
                                _nativeBenchLoaded = true;
                                break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug("读取原版长椅图钉", ex);
                    }
                }

                // Native Death Cocoon (Shade_Pin) sprite from GameMap/Shade Pos/Map_shade_head
                if (!_nativeCocoonLoaded)
                {
                    try
                    {
                        Transform shadeHead = gameMap.transform.Find("Shade Pos/Map_shade_head");
                        SpriteRenderer sr = shadeHead != null ? shadeHead.GetComponent<SpriteRenderer>() : null;
                        if (sr == null || sr.sprite == null)
                        {
                            Transform shadeRoot = gameMap.transform.Find("Shade Pos");
                            if (shadeRoot != null)
                            {
                                foreach (var cand in shadeRoot.GetComponentsInChildren<SpriteRenderer>(true))
                                {
                                    if (cand != null && cand.sprite != null &&
                                        cand.sprite.name.Contains("Shade", StringComparison.OrdinalIgnoreCase))
                                    {
                                        sr = cand;
                                        break;
                                    }
                                }
                            }
                        }
                        if (sr != null && sr.sprite != null)
                        {
                            CocoonSprite = sr.sprite;
                            _nativeCocoonLoaded = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug("读取原版丝茧图标", ex);
                    }
                }
            }

            if (_nativeSpritesLoaded) return;

            void RegisterSavedItem(SavedItem si)
            {
                if (si == null || string.IsNullOrEmpty(si.name)) return;
                if (!_nativeByName.ContainsKey(si.name))
                {
                    try
                    {
                        Sprite sp = si.GetPopupIcon();
                        if (sp != null) _nativeByName[si.name] = sp;
                    }
                    catch (NotImplementedException)
                    {
                        // Some non-popup SavedItem subclasses do not implement GetPopupIcon()
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug($"提取物品图标({si.name})", ex);
                    }
                }
                if (!_localizedNameByKey.ContainsKey(si.name))
                {
                    try
                    {
                        string loc = si.GetPopupName();
                        if (!string.IsNullOrEmpty(loc)) _localizedNameByKey[si.name] = loc.Trim();
                    }
                    catch (NotImplementedException)
                    {
                        // Some SavedItem subclasses do not implement GetPopupName()
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug($"提取物品名称({si.name})", ex);
                    }
                }
            }

            try
            {
                var inst = CollectableItemManager.Instance;
                var all = inst != null ? inst.GetAllCollectables() : null;
                if (all != null) foreach (var it in all) RegisterSavedItem(it);
            }
            catch (Exception ex)
            {
                LogProbeDebug("枚举 CollectableItemManager", ex);
            }

            if (_assets.Index?.Items != null)
            {
                foreach (var it in _assets.Index.Items)
                {
                    if (string.IsNullOrEmpty(it.Name) || _nativeByName.ContainsKey(it.Name)) continue;
                    TryRegisterByLookup(() => CollectableItemManager.GetItemByName(it.Name), RegisterSavedItem);
                    TryRegisterByLookup(() => ToolItemManager.GetToolByName(it.Name), RegisterSavedItem);
                    TryRegisterByLookup(() => CollectableRelicManager.GetRelic(it.Name), RegisterSavedItem);
                }
            }

            try
            {
                var allRelics = CollectableRelicManager.GetAllRelics();
                if (allRelics != null) foreach (var r in allRelics) RegisterSavedItem(r);
            }
            catch (Exception ex)
            {
                LogProbeDebug("枚举 CollectableRelicManager", ex);
            }

            try
            {
                var allCrests = ToolItemManager.GetAllCrests();
                if (allCrests != null)
                {
                    foreach (var c in allCrests)
                    {
                        if (c == null || string.IsNullOrEmpty(c.name)) continue;
                        Sprite sp = TryGetSprite(() => c.GetPopupIcon()) ?? TryGetSprite(() => c.CrestSprite);
                        if (sp != null && !_nativeByName.ContainsKey(c.name)) _nativeByName[c.name] = sp;
                    }
                }
            }
            catch (Exception ex)
            {
                LogProbeDebug("枚举 ToolItemManager.GetAllCrests", ex);
            }

            try
            {
                foreach (var si in Resources.FindObjectsOfTypeAll<SavedItem>())
                    RegisterSavedItem(si);
            }
            catch (Exception ex)
            {
                LogProbeDebug("扫描已加载 SavedItem", ex);
            }

            foreach (var rn in new[] { "Rosary_Set_Small", "Rosary_Set_Medium", "Rosary_Set_Frayed", "Rosary_Set_Large" })
                if (_nativeByName.TryGetValue(rn, out var sp)) { _nativeByCat["rosary"] = sp; break; }

            foreach (var sn in new[] { "Great Shard", "Shard Pouch" })
                if (_nativeByName.TryGetValue(sn, out var sp)) { _nativeByCat["shards"] = sp; break; }

            foreach (var cn in new[] { "Mask Shard", "Spool Fragment", "Pale Oil", "Craftmetal" })
                if (_nativeByName.TryGetValue(cn, out var sp)) { _nativeByCat["core"] = sp; break; }

            foreach (var rel in new[] { "Bone Scroll", "Psalm Cylinder", "Rune Harp", "Mossberry" })
                if (_nativeByName.TryGetValue(rel, out var sp)) { _nativeByCat["relic"] = sp; break; }

            if (gameMap != null && !_nativeByCat.ContainsKey("flea"))
            {
                try
                {
                    var fleaField = typeof(GameMap).GetField("fleaPinParents", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (fleaField?.GetValue(gameMap) is IEnumerable parents)
                    {
                        foreach (var p in parents)
                        {
                            GameObject pgo = p as GameObject ?? (p as Component)?.gameObject;
                            if (pgo == null) continue;
                            foreach (var sr in pgo.GetComponentsInChildren<SpriteRenderer>(true))
                            {
                                if (sr != null && sr.sprite != null)
                                {
                                    _nativeByCat["flea"] = sr.sprite;
                                    break;
                                }
                            }
                            if (_nativeByCat.ContainsKey("flea")) break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogProbeDebug("读取跳蚤图钉图标", ex);
                }
            }

            if (_nativeByName.Count > 0)
                _nativeSpritesLoaded = true;
        }

        private void TryRegisterByLookup(Func<SavedItem> lookup, Action<SavedItem> register)
        {
            try
            {
                register(lookup());
            }
            catch (Exception ex)
            {
                LogProbeDebug("按名称查找 SavedItem", ex);
            }
        }

        private Sprite TryGetSprite(Func<Sprite> getter)
        {
            try
            {
                return getter();
            }
            catch (Exception ex)
            {
                LogProbeDebug("读取纹章图标", ex);
                return null;
            }
        }

        private Sprite ExtractTk2dSprite(tk2dBaseSprite tk)
        {
            var def = tk?.GetCurrentSpriteDef();
            if (def == null || def.uvs == null || def.uvs.Length < 4) return null;
            var mat = def.materialInst != null ? def.materialInst : def.material;
            if (mat == null || !(mat.mainTexture is Texture2D atlas) || atlas == null) return null;

            // Determine UV bounding box and output pixel dimensions from tk2dSpriteDefinition
            float minU = 1f, maxU = 0f, minV = 1f, maxV = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 uv = def.uvs[i];
                if (uv.x < minU) minU = uv.x;
                if (uv.x > maxU) maxU = uv.x;
                if (uv.y < minV) minV = uv.y;
                if (uv.y > maxV) maxV = uv.y;
            }
            int srcW = Mathf.Clamp(Mathf.RoundToInt((maxU - minU) * atlas.width), 4, 256);
            int srcH = Mathf.Clamp(Mathf.RoundToInt((maxV - minV) * atlas.height), 4, 256);

            // Blit ONLY the sprite's UV sub-rectangle into a tiny readable Texture2D (works on non-readable GPU atlases!)
            var rt = RenderTexture.GetTemporary(srcW, srcH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var prev = RenderTexture.active;
            Texture2D rawTex = null;
            try
            {
                Graphics.Blit(atlas, rt, new Vector2(maxU - minU, maxV - minV), new Vector2(minU, minV));
                RenderTexture.active = rt;
                rawTex = new Texture2D(srcW, srcH, TextureFormat.RGBA32, false);
                rawTex.ReadPixels(new Rect(0, 0, srcW, srcH), 0, 0, false);
                rawTex.Apply(false, false);
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }

            // Remap pixels using the exact 4-corner (positions -> uvs) mapping so 90-degree rotated tk2d atlases come out perfectly upright!
            Vector3[] pos = def.positions;
            Vector2[] uvs = def.uvs;
            bool rotated = def.flipped != tk2dSpriteDefinition.FlipMode.None;
            int outW = rotated ? srcH : srcW;
            int outH = rotated ? srcW : srcH;

            // Identify BL(0), BR(1), TL(2), TR(3) in local sprite space
            int iBL = 0, iBR = 1, iTL = 2, iTR = 3;
            if (pos != null && pos.Length >= 4)
            {
                float cx = (pos[0].x + pos[1].x + pos[2].x + pos[3].x) * 0.25f;
                float cy = (pos[0].y + pos[1].y + pos[2].y + pos[3].y) * 0.25f;
                for (int i = 0; i < 4; i++)
                {
                    bool right = pos[i].x >= cx;
                    bool top = pos[i].y >= cy;
                    if (!right && !top) iBL = i;
                    else if (right && !top) iBR = i;
                    else if (!right && top) iTL = i;
                    else iTR = i;
                }
            }

            float uSpan = Mathf.Max(1e-5f, maxU - minU);
            float vSpan = Mathf.Max(1e-5f, maxV - minV);
            Vector2 NormUv(Vector2 uv) => new Vector2((uv.x - minU) / uSpan, (uv.y - minV) / vSpan);
            Vector2 nBL = NormUv(uvs[iBL]);
            Vector2 nBR = NormUv(uvs[iBR]);
            Vector2 nTL = NormUv(uvs[iTL]);
            Vector2 nTR = NormUv(uvs[iTR]);

            var outTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color32[] srcPx = rawTex.GetPixels32();
            Color32[] dstPx = new Color32[outW * outH];
            for (int y = 0; y < outH; y++)
            {
                float ty = outH > 1 ? (float)y / (outH - 1) : 0.5f;
                for (int x = 0; x < outW; x++)
                {
                    float tx = outW > 1 ? (float)x / (outW - 1) : 0.5f;
                    Vector2 bot = Vector2.Lerp(nBL, nBR, tx);
                    Vector2 top = Vector2.Lerp(nTL, nTR, tx);
                    Vector2 nuv = Vector2.Lerp(bot, top, ty);
                    int sx = Mathf.Clamp(Mathf.RoundToInt(nuv.x * (srcW - 1)), 0, srcW - 1);
                    int sy = Mathf.Clamp(Mathf.RoundToInt(nuv.y * (srcH - 1)), 0, srcH - 1);
                    dstPx[y * outW + x] = srcPx[sy * srcW + sx];
                }
            }
            outTex.SetPixels32(dstPx);
            outTex.Apply(false, true);
            UnityEngine.Object.Destroy(rawTex);

            return RegisterOwnedSprite(outTex, Sprite.Create(outTex, new Rect(0, 0, outW, outH), new Vector2(0.5f, 0.5f), 100f));
        }

        public Sprite GetCategoryIconSprite(string cat)
        {
            if (!string.IsNullOrEmpty(cat) && _nativeByCat.TryGetValue(cat, out var sp) && sp != null)
                return sp;
            if (!string.IsNullOrEmpty(cat) && _fallbackSprites.TryGetValue(cat, out var fb))
                return fb;
            return _fallbackSprites["core"];
        }

        public Sprite ResolveCollectibleSprite(ItemRecord item, bool useNative)
        {
            if (useNative)
            {
                if (!string.IsNullOrEmpty(item.Name) && _nativeByName.TryGetValue(item.Name, out var exact))
                    return exact;
                if (!string.IsNullOrEmpty(item.Cat) && _nativeByCat.TryGetValue(item.Cat, out var catSp))
                    return catSp;
            }
            if (_fallbackSprites.TryGetValue(item.Cat ?? "", out var fb)) return fb;
            return _fallbackSprites["core"];
        }

        public void Refresh(
            GameMap gameMap,
            bool revealAllTerrain,
            bool showUnvisitedCollectibles,
            bool ignoreZoneMapForCollectibles,
            bool ignoreVanillaBenchPin,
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
            float unvisitedDimFactor)
        {
            if (!_assets.IsLoaded || _assets.Index == null) return;

            TryLoadNativeSprites(gameMap);

            var pd = PlayerData.instance;
            UpdateActLabel(pd, isChineseUi);
            RefreshSceneSets(pd);
            RefreshSceneDataSnapshots();

            string currentScene = GameManager.instance != null ? (GameManager.instance.sceneName ?? "") : "";
            var rooms = _assets.Index.Rooms;
            int rCount = rooms.Count;
            if (RoomHasZoneMap.Length != rCount)
            {
                RoomHasZoneMap = new bool[rCount];
                RoomVisited = new bool[rCount];
                RoomBright = new bool[rCount];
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
                            || string.Equals(currentScene, r.RawScene, StringComparison.OrdinalIgnoreCase);

                bool hasMap = mapAll;
                if (!hasMap && gameMap != null)
                {
                    try
                    {
                        hasMap = gameMap.HasMapForScene(r.RawScene, out _);
                    }
                    catch
                    {
                        hasMap = false;
                    }
                }

                RoomVisited[i] = visited;
                RoomHasZoneMap[i] = hasMap;
                // Room lights up brightly when player owns zone map & visited it, or when full-map reveal cheat is ON
                RoomBright[i] = revealAllTerrain || (hasMap && visited);
            }

            _assets.UpdateFogTexture(RoomBright, unvisitedDimFactor);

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
                    VisiblePins.Add(new MapPinTarget
                    {
                        IsBench = true,
                        IsCollected = false,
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

                VisiblePins.Add(new MapPinTarget
                {
                    IsBench = false,
                    IsCollected = collected,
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
                AppendNativePoiPins(gameMap, revealAllTerrain, isChineseUi, showTechnicalSceneIds);
                AppendPlayerCustomMarkers(gameMap, pd, isChineseUi, showTechnicalSceneIds);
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
                                UnexploredExits.Add(new UnexploredExitMarker
                                {
                                    Mx = tr.Mx,
                                    My = tr.My,
                                    IsDoor = tr.IsDoor,
                                    TargetScene = targetRoom.RawScene,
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
                                // Only draw connectors for actual doorways or non-touching room gaps (avoid cluttering touching borders)
                                if ((tr.IsDoor && dSq >= 36f && dSq <= 550f * 550f) || (dSq >= 256f && dSq <= 550f * 550f))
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
            if (it.Cat == "flea") return MapLocale.T(isChineseUi, "Lost Flea", "走失的跳蚤");
            if (it.Cat == "rosary")
            {
                string n = (it.Name ?? "").ToLowerInvariant();
                if (n.Contains("string") || n.Contains("hang")) return MapLocale.T(isChineseUi, "Rosary String", "悬挂念珠串");
                if (n.Contains("chest") || n.Contains("cache") || n.Contains("shrine")) return MapLocale.T(isChineseUi, "Rosary Cache / Shrine", "念珠堆 / 祭坛");
                return MapLocale.T(isChineseUi, "Rosary Beads", "一次性念珠");
            }
            if (it.Cat == "shards")
            {
                string n = (it.Name ?? "").ToLowerInvariant();
                if (n.Contains("fossil") || n.Contains("deposit") || n.Contains("rock")) return MapLocale.T(isChineseUi, "Shell Shard Deposit", "甲壳碎片矿");
                return MapLocale.T(isChineseUi, "Shell Shard Bundle", "甲壳碎片包");
            }
            if (!isChineseUi && !string.IsNullOrEmpty(it.Name))
                return it.Name.Replace('_', ' ');
            if (!string.IsNullOrEmpty(it.Name) && _localizedNameByKey.TryGetValue(it.Name, out var anyLoc) && !string.IsNullOrEmpty(anyLoc))
                return anyLoc;
            return string.IsNullOrEmpty(it.Name) ? MapLocale.T(isChineseUi, "Collectible", "未知收集物") : it.Name;
        }

        public bool TryGetHeroMapPos(out float mx, out float my, out RoomRecord curRoom)
        {
            mx = 0f; my = 0f; curRoom = null;
            if (!_assets.IsLoaded || _assets.Index == null) return false;
            var gm = GameManager.instance;
            var hc = HeroController.instance;
            if (gm == null || hc == null) return false;
            string sc = gm.sceneName;
            if (string.IsNullOrEmpty(sc) || !_assets.RoomByScene.TryGetValue(sc, out curRoom)) return false;

            Vector3 p = hc.transform.position;
            float clampedX = Mathf.Clamp(p.x, 0f, curRoom.Tw);
            float clampedY = Mathf.Clamp(p.y, 0f, curRoom.Th);
            mx = (curRoom.Rx + clampedX) - _assets.Index.Ox;
            my = _assets.Index.ImgH - ((curRoom.Ry + clampedY) - _assets.Index.Oy);
            return true;
        }

        private bool IsRoomInInsetPanel(RoomRecord room)
        {
            var panels = _assets?.Index?.Panels;
            if (room == null || panels == null || panels.Count == 0) return false;
            float cx = room.X + room.W * 0.5f;
            float cy = room.Y + room.H * 0.5f;
            for (int i = 0; i < panels.Count; i++)
            {
                var p = panels[i];
                if (cx >= p.X && cx <= p.X + p.W && cy >= p.Y && cy <= p.Y + p.H)
                    return true;
            }
            return false;
        }

        private void EnsureGameMapSpatialCache(GameMap gameMap)
        {
            if (gameMap == null || ReferenceEquals(_cachedSpatialGameMap, gameMap)) return;
            _cachedSpatialGameMap = gameMap;
            _vanillaSceneBounds.Clear();
            _cachedQuestMarkers.Clear();
            _cachedPoiPins.Clear();

            Transform gmTf = gameMap.transform;
            foreach (var gms in gameMap.GetComponentsInChildren<GameMapScene>(true))
            {
                if (gms == null) continue;
                if (GameMapSceneExcludeBoundsField?.GetValue(gms) is bool ex && ex) continue;

                string sName = !string.IsNullOrEmpty(gms.Name) ? gms.Name : gms.gameObject.name;
                if (string.IsNullOrEmpty(sName) || !_assets.RoomByScene.TryGetValue(sName, out var room) || room == null)
                    continue;

                // Never snap overworld quest/cocoon projections onto detached interior inset-panel rooms!
                if (IsRoomInInsetPanel(room)) continue;

                float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
                bool gotBounds = false;
                if (GameMapSceneTryBoundsMethod != null)
                {
                    try
                    {
                        object[] args = { default(Bounds) };
                        if (GameMapSceneTryBoundsMethod.Invoke(gms, args) is bool ok && ok && args[0] is Bounds lb && lb.size.sqrMagnitude > 1e-4f)
                        {
                            Vector3 wMin = gms.transform.TransformPoint(lb.min);
                            Vector3 wMax = gms.transform.TransformPoint(lb.max);
                            Vector3 lMin = gmTf.InverseTransformPoint(wMin);
                            Vector3 lMax = gmTf.InverseTransformPoint(wMax);
                            minX = Mathf.Min(lMin.x, lMax.x);
                            maxX = Mathf.Max(lMin.x, lMax.x);
                            minY = Mathf.Min(lMin.y, lMax.y);
                            maxY = Mathf.Max(lMin.y, lMax.y);
                            gotBounds = true;
                        }
                    }
                    catch
                    {
                        // Fall through to SpriteRenderer bounds
                    }
                }

                if (!gotBounds)
                {
                    var sr = gms.GetComponent<SpriteRenderer>();
                    if (sr != null && sr.sprite != null)
                    {
                        Bounds sb = sr.sprite.bounds;
                        Vector3 wMin = gms.transform.TransformPoint(sb.min);
                        Vector3 wMax = gms.transform.TransformPoint(sb.max);
                        Vector3 lMin = gmTf.InverseTransformPoint(wMin);
                        Vector3 lMax = gmTf.InverseTransformPoint(wMax);
                        minX = Mathf.Min(lMin.x, lMax.x);
                        maxX = Mathf.Max(lMin.x, lMax.x);
                        minY = Mathf.Min(lMin.y, lMax.y);
                        maxY = Mathf.Max(lMin.y, lMax.y);
                        gotBounds = true;
                    }
                }

                // Skip invisible/marker-only sub-scenes that have no actual map sprite bounds
                if (!gotBounds) continue;

                MapZone sceneZone = MapZone.NONE;
                try { sceneZone = gameMap.GetMapZoneForScene(gms.transform); }
                catch { }

                _vanillaSceneBounds.Add(new VanillaSceneBounds
                {
                    Room = room,
                    Zone = sceneZone,
                    MinX = minX,
                    MaxX = maxX,
                    MinY = minY,
                    MaxY = maxY,
                    Cx = (minX + maxX) * 0.5f,
                    Cy = (minY + maxY) * 0.5f,
                });
            }

            foreach (var qm in gameMap.GetComponentsInChildren<QuestMapMarker>(true))
            {
                if (qm != null) _cachedQuestMarkers.Add(qm);
            }

            foreach (var mp in gameMap.GetComponentsInChildren<MapPin>(true))
            {
                if (mp == null) continue;
                var sr = mp.GetComponent<SpriteRenderer>() ?? mp.GetComponentInChildren<SpriteRenderer>(true);
                string nm = (mp.gameObject.name + "_" + (sr?.sprite?.name ?? "")).ToLowerInvariant();
                // Skip benches (tracked directly with safe coords), flea tracker pins (we show all Lost Fleas), and shade/cocoon
                if (nm.Contains("bench") || nm.Contains("flea") || nm.Contains("shade") || nm.Contains("cocoon"))
                    continue;
                _cachedPoiPins.Add(mp);
            }
        }

        private bool TryProjectGameMapLocalPos(
            GameMap gameMap,
            Vector3 gmLocalPos,
            string targetSceneHint,
            MapZone preferredZone,
            out float mx,
            out float my,
            out RoomRecord mappedRoom)
        {
            mx = 0f; my = 0f; mappedRoom = null;
            if (_assets == null || !_assets.IsLoaded || _assets.Index == null) return false;

            if (!string.IsNullOrEmpty(targetSceneHint) &&
                _assets.RoomByScene.TryGetValue(targetSceneHint, out var directRoom) &&
                directRoom != null)
            {
                mappedRoom = directRoom;
                mx = (directRoom.Rx + directRoom.Tw * 0.5f) - _assets.Index.Ox;
                my = _assets.Index.ImgH - ((directRoom.Ry + directRoom.Th * 0.5f) - _assets.Index.Oy);
                return true;
            }

            EnsureGameMapSpatialCache(gameMap);
            if (_vanillaSceneBounds.Count == 0) return false;

            int FindBest(bool requireZone)
            {
                int bestIdx = -1;
                float bestBoxDistSq = float.MaxValue;
                float bestCenterDistSq = float.MaxValue;
                float px = gmLocalPos.x;
                float py = gmLocalPos.y;

                for (int i = 0; i < _vanillaSceneBounds.Count; i++)
                {
                    var sb = _vanillaSceneBounds[i];
                    if (requireZone && sb.Zone != preferredZone) continue;

                    float cx = Mathf.Clamp(px, sb.MinX, sb.MaxX);
                    float cy = Mathf.Clamp(py, sb.MinY, sb.MaxY);
                    float dx = px - cx;
                    float dy = py - cy;
                    float boxSq = dx * dx + dy * dy;
                    float cdx = px - sb.Cx;
                    float cdy = py - sb.Cy;
                    float cenSq = cdx * cdx + cdy * cdy;

                    if (boxSq < bestBoxDistSq - 1e-4f || (Mathf.Abs(boxSq - bestBoxDistSq) <= 1e-4f && cenSq < bestCenterDistSq))
                    {
                        bestBoxDistSq = boxSq;
                        bestCenterDistSq = cenSq;
                        bestIdx = i;
                    }
                }
                return bestIdx;
            }

            int idx = preferredZone != MapZone.NONE ? FindBest(requireZone: true) : -1;
            if (idx < 0) idx = FindBest(requireZone: false);
            if (idx < 0) return false;

            var best = _vanillaSceneBounds[idx];
            mappedRoom = best.Room;

            float bw = best.MaxX - best.MinX;
            float bh = best.MaxY - best.MinY;
            float u = bw > 0.05f ? Mathf.Clamp((gmLocalPos.x - best.MinX) / bw, 0.15f, 0.85f) : 0.5f;
            float v = bh > 0.05f ? Mathf.Clamp((gmLocalPos.y - best.MinY) / bh, 0.15f, 0.85f) : 0.5f;

            mx = (mappedRoom.Rx + u * mappedRoom.Tw) - _assets.Index.Ox;
            my = _assets.Index.ImgH - ((mappedRoom.Ry + v * mappedRoom.Th) - _assets.Index.Oy);
            return true;
        }

        private void AppendNativeQuestPins(GameMap gameMap, bool isChineseUi, bool showTechnicalSceneIds)
        {
            EnsureGameMapSpatialCache(gameMap);
            if (_cachedQuestMarkers.Count == 0) return;

            Transform gmTf = gameMap.transform;
            for (int i = 0; i < _cachedQuestMarkers.Count; i++)
            {
                var qm = _cachedQuestMarkers[i];
                if (qm == null) continue;

                bool active = false;
                if (QuestMarkerIsActiveMethod != null)
                {
                    try
                    {
                        if (QuestMarkerIsActiveMethod.Invoke(qm, new object[] { false, MapZone.NONE }) is bool ok)
                            active = ok;
                    }
                    catch
                    {
                        active = qm.gameObject.activeSelf;
                    }
                }
                else
                {
                    active = qm.gameObject.activeSelf;
                }
                if (!active) continue;

                // Respect DeactivatePlayerDataTest (e.g. already completed shrine/bellbeast sub-targets!)
                var deact = qm.GetComponent<DeactivatePlayerDataTest>();
                if (deact != null && DeactPdTestField != null)
                {
                    try
                    {
                        if (DeactPdTestField.GetValue(deact) is PlayerDataTest pdt && pdt.IsFulfilled)
                            continue;
                    }
                    catch
                    {
                        // Ignore malformed test
                    }
                }

                string targetScene = QuestMarkerTargetSceneField?.GetValue(qm) as string;
                MapZone qZone = QuestMarkerQuickZoneField?.GetValue(qm) is MapZone mz ? mz : MapZone.NONE;

                // Use MapMarkerArrow.initialPos (unclamped true map location!) instead of viewport-clamped transform.position
                Vector3 pinWorld = qm.transform.position;
                if (MapMarkerInitialPosField?.GetValue(qm) is Vector2 initPos && initPos.sqrMagnitude > 1e-4f)
                {
                    pinWorld = qm.transform.parent != null
                        ? qm.transform.parent.TransformPoint(new Vector3(initPos.x, initPos.y, 0f))
                        : new Vector3(initPos.x, initPos.y, 0f);
                }
                Vector3 pinLocal = gmTf.InverseTransformPoint(pinWorld);
                if (!TryProjectGameMapLocalPos(gameMap, pinLocal, targetScene, qZone, out float mx, out float my, out var room) || room == null)
                    continue;

                // Resolve native Sprite & official localized quest display name
                Sprite sp = null;
                var sr = qm.GetComponent<SpriteRenderer>() ?? qm.GetComponentInChildren<SpriteRenderer>(true);
                if (sr != null && sr.sprite != null) sp = sr.sprite;

                string title = MapLocale.T(isChineseUi, "Quest", "任务目标");
                var quest = QuestMarkerQuestField?.GetValue(qm) as BasicQuestBase;
                if (quest != null)
                {
                    try
                    {
                        string disp = quest.DisplayName;
                        if (!string.IsNullOrEmpty(disp)) title = disp.Trim();
                        else if (!string.IsNullOrEmpty(quest.name)) title = quest.name;
                    }
                    catch
                    {
                        if (!string.IsNullOrEmpty(quest.name)) title = quest.name;
                    }
                    if (sp == null)
                    {
                        try { sp = quest.GetPopupIcon(); }
                        catch { }
                    }
                }
                if (sp == null) sp = _fallbackSprites["quest"];

                string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                float lx = Mathf.Clamp((mx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f);
                float ly = Mathf.Clamp(((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f);

                VisiblePins.Add(new MapPinTarget
                {
                    IsBench = false,
                    IsQuest = true,
                    IsCollected = false,
                    Key = $"quest_{qm.gameObject.name}_{room.SceneLower}",
                    RawScene = room.RawScene,
                    SceneLower = room.SceneLower,
                    EntryGate = room.EntryGate,
                    Title = title,
                    Subtitle = $"{MapLocale.CategoryName(isChineseUi, "quest")} · {roomLabel}",
                    Cat = "quest",
                    Lx = lx,
                    Ly = ly,
                    Mx = mx,
                    My = my,
                    SafeX = lx,
                    SafeY = ly,
                    Sprite = sp,
                    Tint = Color.white,
                });
            }
        }

        private static string ResolvePoiDisplayTitle(string rawName, string spriteName, bool zh)
        {
            string s = (rawName + "_" + spriteName).ToLowerInvariant();
            if (s.Contains("stag") || s.Contains("bellway") || s.Contains("bellbeast"))
                return MapLocale.T(zh, "Bellway Station", "钟道车站");
            if (s.Contains("tube") || s.Contains("ventrica"))
                return MapLocale.T(zh, "Ventrica Station", "传运站");
            if (s.Contains("shop") || s.Contains("vendor") || s.Contains("merchant") || s.Contains("shakra") || s.Contains("mapper"))
                return MapLocale.T(zh, "Merchant / Shop", "商人 / 商店");
            if (s.Contains("spa") || s.Contains("spring") || s.Contains("bath"))
                return MapLocale.T(zh, "Hot Spring", "温泉");
            if (s.Contains("smith") || s.Contains("forge") || s.Contains("craft"))
                return MapLocale.T(zh, "Forge / Smith", "铁匠 / 锻造");
            if (s.Contains("shrine") || s.Contains("bell"))
                return MapLocale.T(zh, "Bellshrine", "钟之圣坛");
            if (s.Contains("caravan") || s.Contains("camp"))
                return MapLocale.T(zh, "Caravan", "商队营地");
            return MapLocale.T(zh, "Landmark", "原生设施");
        }

        private static bool IsActiveUnderGameMap(Transform t, Transform gameMapRoot)
        {
            for (var cur = t; cur != null && cur != gameMapRoot; cur = cur.parent)
            {
                if (!cur.gameObject.activeSelf) return false;
            }
            return true;
        }

        private void AppendNativePoiPins(GameMap gameMap, bool revealAllTerrain, bool isChineseUi, bool showTechnicalSceneIds)
        {
            EnsureGameMapSpatialCache(gameMap);
            if (_cachedPoiPins.Count == 0) return;

            Transform gmTf = gameMap.transform;
            var usedRoomPositions = new List<(int RoomId, float Mx, float My)>(16);

            for (int i = 0; i < _cachedPoiPins.Count; i++)
            {
                var mp = _cachedPoiPins[i];
                if (mp == null) continue;

                // Strictly honor Silksong's own activation hierarchy below GameMap unless full-map reveal cheat is ON
                if (!revealAllTerrain && (!mp.IsActive || !IsActiveUnderGameMap(mp.transform, gmTf)))
                    continue;

                var sr = mp.GetComponent<SpriteRenderer>() ?? mp.GetComponentInChildren<SpriteRenderer>(true);
                Sprite sp = sr != null && sr.sprite != null ? sr.sprite : _fallbackSprites["poi"];

                var parentScene = (MapPinParentSceneField?.GetValue(mp) as GameMapScene)
                    ?? mp.GetComponentInParent<GameMapScene>(true);
                if (parentScene == null) continue;

                string hintScene = !string.IsNullOrEmpty(parentScene.Name) ? parentScene.Name : parentScene.gameObject.name;
                if (string.IsNullOrEmpty(hintScene) || !_assets.RoomByScene.TryGetValue(hintScene, out var room) || room == null)
                    continue;

                // Honor fog/discovery rule on the parent room unless RevealAllTerrain is ON
                if (!revealAllTerrain && room.Id >= 0 && room.Id < RoomVisited.Length && !(RoomVisited[room.Id] && RoomHasZoneMap[room.Id]))
                    continue;

                Vector3 pinLocal = gmTf.InverseTransformPoint(mp.transform.position);
                float mx, my;
                if (!TryProjectGameMapLocalPos(gameMap, pinLocal, null, gameMap.GetMapZoneForScene(parentScene.transform), out mx, out my, out var projRoom)
                    || projRoom == null || projRoom.Id != room.Id)
                {
                    mx = (room.Rx + room.Tw * 0.5f) - _assets.Index.Ox;
                    my = _assets.Index.ImgH - ((room.Ry + room.Th * 0.5f) - _assets.Index.Oy);
                }

                // Gently separate stacked Pin Layout icons (e.g. Bellway + Merchant in Bonetown/Belltown) so both are clearly clickable
                int overlapCount = 0;
                for (int u = 0; u < usedRoomPositions.Count; u++)
                {
                    var prev = usedRoomPositions[u];
                    if (prev.RoomId == room.Id && Mathf.Abs(prev.Mx - mx) < 12f && Mathf.Abs(prev.My - my) < 12f)
                        overlapCount++;
                }
                if (overlapCount > 0)
                {
                    float sign = (overlapCount % 2 == 1) ? 1f : -1f;
                    int ring = (overlapCount + 1) / 2;
                    mx += sign * ring * 16f;
                }
                usedRoomPositions.Add((room.Id, mx, my));

                string title = ResolvePoiDisplayTitle(mp.gameObject.name, sp != null ? sp.name : "", isChineseUi);
                string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                float lx = Mathf.Clamp((mx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f);
                float ly = Mathf.Clamp(((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f);

                VisiblePins.Add(new MapPinTarget
                {
                    IsBench = false,
                    IsPoi = true,
                    IsCollected = false,
                    Key = $"poi_{mp.gameObject.name}_{room.SceneLower}",
                    RawScene = room.RawScene,
                    SceneLower = room.SceneLower,
                    EntryGate = room.EntryGate,
                    Title = title,
                    Subtitle = roomLabel,
                    Cat = "poi",
                    Lx = lx,
                    Ly = ly,
                    Mx = mx,
                    My = my,
                    SafeX = lx,
                    SafeY = ly,
                    Sprite = sp,
                    Tint = Color.white,
                });
            }
        }

        private void AppendPlayerCustomMarkers(GameMap gameMap, PlayerData pd, bool isChineseUi, bool showTechnicalSceneIds)
        {
            if (pd == null || pd.placedMarkers == null || pd.placedMarkers.Length == 0) return;
            EnsureGameMapSpatialCache(gameMap);
            var templates = GameMapMarkerTemplatesField?.GetValue(gameMap) as GameObject[];

            for (int c = 0; c < pd.placedMarkers.Length; c++)
            {
                var wrapped = pd.placedMarkers[c];
                var list = wrapped?.List;
                if (list == null || list.Count == 0) continue;

                Sprite sp = _fallbackSprites["marker"];
                if (templates != null && c < templates.Length && templates[c] != null)
                {
                    var sr = templates[c].GetComponent<SpriteRenderer>() ?? templates[c].GetComponentInChildren<SpriteRenderer>(true);
                    if (sr != null && sr.sprite != null) sp = sr.sprite;
                }

                for (int k = 0; k < list.Count; k++)
                {
                    Vector2 mpPos = list[k];
                    if (!TryProjectGameMapLocalPos(gameMap, new Vector3(mpPos.x, mpPos.y, 0f), null, MapZone.NONE, out float mx, out float my, out var room) || room == null)
                        continue;

                    string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                    float lx = Mathf.Clamp((mx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f);
                    float ly = Mathf.Clamp(((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f);

                    VisiblePins.Add(new MapPinTarget
                    {
                        IsBench = false,
                        IsPlayerMarker = true,
                        IsCollected = false,
                        Key = $"marker_{c}_{k}_{room.SceneLower}",
                        RawScene = room.RawScene,
                        SceneLower = room.SceneLower,
                        EntryGate = room.EntryGate,
                        Title = MapLocale.T(isChineseUi, "Custom Map Marker", "原版自插图钉"),
                        Subtitle = roomLabel,
                        Cat = "marker",
                        Lx = lx,
                        Ly = ly,
                        Mx = mx,
                        My = my,
                        SafeX = lx,
                        SafeY = ly,
                        Sprite = sp,
                        Tint = Color.white,
                    });
                }
            }
        }

        public bool TryGetCocoonTarget(bool isChineseUi, bool showTechnicalSceneIds, out MapPinTarget target)
        {
            target = default;
            if (!TryGetCocoonMapPos(out float cmx, out float cmy, out var room)) return false;

            var pd = PlayerData.instance;
            int rosaries = pd != null ? pd.HeroCorpseMoneyPool : 0;
            string roomLabel = room != null
                ? MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds)
                : (pd?.HeroCorpseScene ?? "");
            string sub = rosaries > 0
                ? MapLocale.T(isChineseUi, $"{roomLabel} · {rosaries} Rosaries", $"{roomLabel} · 内含 {rosaries} 念珠")
                : roomLabel;

            float lx = room != null ? Mathf.Clamp((cmx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f) : 0f;
            float ly = room != null ? Mathf.Clamp(((_assets.Index.ImgH - cmy) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f) : 0f;

            target = new MapPinTarget
            {
                IsBench = false,
                IsCocoon = true,
                IsCollected = false,
                Key = $"cocoon_{(room != null ? room.SceneLower : "unknown")}",
                RawScene = room != null ? room.RawScene : (pd?.HeroCorpseScene ?? ""),
                SceneLower = room != null ? room.SceneLower : "",
                EntryGate = room != null ? room.EntryGate : "left1",
                Title = MapLocale.T(isChineseUi, "Silk Cocoon", "死亡丝茧"),
                Subtitle = sub,
                Cat = "cocoon",
                Lx = lx,
                Ly = ly,
                Mx = cmx,
                My = cmy,
                SafeX = lx,
                SafeY = ly,
                Sprite = CocoonSprite,
                Tint = Color.white,
            };
            return true;
        }

        public bool TryGetCocoonMapPos(out float mx, out float my) => TryGetCocoonMapPos(out mx, out my, out _);

        public bool TryGetCocoonMapPos(out float mx, out float my, out RoomRecord mappedRoom)
        {
            mx = 0f; my = 0f; mappedRoom = null;
            if (!_assets.IsLoaded || _assets.Index == null) return false;
            var pd = PlayerData.instance;
            if (pd == null || string.IsNullOrEmpty(pd.HeroCorpseScene)) return false;

            if (_assets.RoomByScene.TryGetValue(pd.HeroCorpseScene, out var room) && room != null)
            {
                mappedRoom = room;
                Vector2 p = pd.HeroDeathScenePos;
                float lx = p.x;
                float ly = p.y;
                if ((lx < 0f || lx > room.Tw + 4f || ly < 0f || ly > room.Th + 4f) &&
                    pd.HeroDeathSceneSize.x > 1f && pd.HeroDeathSceneSize.y > 1f)
                {
                    lx = Mathf.Clamp01(p.x / pd.HeroDeathSceneSize.x) * room.Tw;
                    ly = Mathf.Clamp01(p.y / pd.HeroDeathSceneSize.y) * room.Th;
                }
                mx = (room.Rx + Mathf.Clamp(lx, 0f, room.Tw)) - _assets.Index.Ox;
                my = _assets.Index.ImgH - ((room.Ry + Mathf.Clamp(ly, 0f, room.Th)) - _assets.Index.Oy);
                return true;
            }

            // Fallback for sub-scenes not directly in RoomByScene: project via GameMap's Shade Pos!
            var gm = _cachedSpatialGameMap ?? GameManager.instance?.gameMap?.GetComponent<GameMap>();
            if (gm != null)
            {
                Transform shadeT = gm.transform.Find("Shade Pos");
                if (shadeT != null)
                {
                    Vector3 localPos = gm.transform.InverseTransformPoint(shadeT.position);
                    return TryProjectGameMapLocalPos(gm, localPos, null, MapZone.NONE, out mx, out my, out mappedRoom);
                }
            }

            return false;
        }

        private void RefreshSceneSets(PlayerData pd)
        {
            _visitedSet.Clear();
            _mappedSet.Clear();
            _benchEncSet.Clear();
            if (pd == null) return;

            if (pd.scenesVisited != null)
                foreach (var s in pd.scenesVisited) if (!string.IsNullOrEmpty(s)) _visitedSet.Add(s);
            if (pd.scenesMapped != null)
                foreach (var s in pd.scenesMapped) if (!string.IsNullOrEmpty(s)) _mappedSet.Add(s);
            if (pd.scenesEncounteredBench != null)
                foreach (var s in pd.scenesEncounteredBench) if (!string.IsNullOrEmpty(s)) _benchEncSet.Add(s);
        }

        private void UpdateActLabel(PlayerData pd, bool isChineseUi)
        {
            if (GetPdBool(pd, "blackThreadWorld"))
                CurrentActNumber = 3;
            else if (GetPdBool(pd, "act2Started"))
                CurrentActNumber = 2;
            else
                CurrentActNumber = 1;
            CurrentActLabel = MapLocale.ActLabel(isChineseUi, CurrentActNumber);
        }

        private void RefreshSceneDataSnapshots()
        {
            _pBoolSnap.Clear();
            _pIntSnap.Clear();
            _geoRockSnap.Clear();

            var sd = SceneData.instance;
            if (sd == null) return;

            if (!_sdFieldsResolved)
            {
                var t = typeof(SceneData);
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                _sdBoolsField = t.GetField("persistentBools", BF);
                _sdIntsField = t.GetField("persistentInts", BF);
                _sdGeoRocksField = t.GetField("geoRocks", BF);
                _sdFieldsResolved = true;
            }

            FillPersistentSnapshot(sd.PersistentBools ?? _sdBoolsField?.GetValue(sd), (sc, id, val) =>
            {
                if (val is bool b) _pBoolSnap[(sc, id)] = b;
            });

            FillPersistentSnapshot(sd.PersistentInts ?? _sdIntsField?.GetValue(sd), (sc, id, val) =>
            {
                if (val is int iv) _pIntSnap[(sc, id)] = iv;
            });

            if (_sdGeoRocksField?.GetValue(sd) is IEnumerable geoList)
            {
                foreach (var entry in geoList)
                {
                    if (entry == null) continue;
                    var et = entry.GetType();
                    if (!_geoRockEntryFields.TryGetValue(et, out var gf))
                    {
                        gf = (et.GetField("sceneName"), et.GetField("id"), et.GetField("hitsLeft"));
                        _geoRockEntryFields[et] = gf;
                    }
                    string sc = (gf.SceneName?.GetValue(entry) as string ?? "").ToLowerInvariant();
                    string id = gf.Id?.GetValue(entry) as string ?? "";
                    object hl = gf.HitsLeft?.GetValue(entry);
                    if (!string.IsNullOrEmpty(sc) && !string.IsNullOrEmpty(id) && hl is int h)
                        _geoRockSnap[(sc, id)] = h;
                }
            }
        }

        private void FillPersistentSnapshot(object collection, Action<string, string, object> onItem)
        {
            if (collection == null) return;
            var ct = collection.GetType();
            const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            if (!_persistContainerFields.TryGetValue(ct, out var cf))
            {
                FieldInfo scenesField = null;
                FieldInfo listField = null;
                for (var cur = ct; cur != null; cur = cur.BaseType)
                {
                    scenesField ??= cur.GetField("scenes", BF);
                    listField ??= cur.GetField("serializedList", BF);
                }
                cf = (scenesField, listField);
                _persistContainerFields[ct] = cf;
            }

            (FieldInfo SceneName, FieldInfo Id, FieldInfo Value) GetItemFields(Type it)
            {
                if (!_persistItemFields.TryGetValue(it, out var f))
                {
                    f = (it.GetField("SceneName", BF), it.GetField("ID", BF), it.GetField("Value", BF));
                    _persistItemFields[it] = f;
                }
                return f;
            }

            bool populated = false;
            if (cf.Scenes?.GetValue(collection) is IDictionary sceneDict && sceneDict.Count > 0)
            {
                foreach (DictionaryEntry scEntry in sceneDict)
                {
                    string sc = (scEntry.Key as string ?? "").ToLowerInvariant();
                    if (scEntry.Value is IDictionary idDict)
                    {
                        foreach (DictionaryEntry idEntry in idDict)
                        {
                            string id = idEntry.Key as string ?? "";
                            var itemObj = idEntry.Value;
                            if (itemObj == null) continue;
                            var val = GetItemFields(itemObj.GetType()).Value?.GetValue(itemObj);
                            onItem(sc, id, val);
                            populated = true;
                        }
                    }
                }
            }

            if (!populated && cf.List?.GetValue(collection) is IEnumerable serList)
            {
                foreach (var itemObj in serList)
                {
                    if (itemObj == null) continue;
                    var f = GetItemFields(itemObj.GetType());
                    string sc = (f.SceneName?.GetValue(itemObj) as string ?? "").ToLowerInvariant();
                    string id = f.Id?.GetValue(itemObj) as string ?? "";
                    var val = f.Value?.GetValue(itemObj);
                    if (!string.IsNullOrEmpty(sc) && !string.IsNullOrEmpty(id))
                        onItem(sc, id, val);
                }
            }
        }

        private bool IsCollected(ItemRecord item, PlayerData pd)
        {
            var tr = item.Track;
            if (tr == null) return false;

            string scLower = (tr.Scene ?? item.SceneLower ?? "").ToLowerInvariant();
            string id = tr.Id ?? item.Go ?? "";

            switch (tr.Kind)
            {
                case "pBoolAll":
                    if (tr.Ids == null || tr.Ids.Count == 0) return false;
                    for (int k = 0; k < tr.Ids.Count; k++)
                        if (!_pBoolSnap.TryGetValue((scLower, tr.Ids[k]), out bool each) || !each) return false;
                    return true;
                case "pBool":
                    return _pBoolSnap.TryGetValue((scLower, id), out bool bv) && bv;
                case "pInt":
                    if (!_pIntSnap.TryGetValue((scLower, id), out int iv)) return false;
                    return tr.Mode == "ge" ? iv >= tr.DoneVal : iv <= tr.DoneVal;
                case "geoRock":
                    return _geoRockSnap.TryGetValue((scLower, id), out int hl) && hl <= 0;
                case "pdBool":
                    return !string.IsNullOrEmpty(tr.Field) && GetPdBool(pd, tr.Field);
                case "savedItem":
                    if (!string.IsNullOrEmpty(tr.Scene) && !string.IsNullOrEmpty(tr.Id) &&
                        _pBoolSnap.TryGetValue((scLower, id), out bool sbv) && sbv)
                        return true;
                    return CheckSavedItemCollected(tr.ItemName ?? item.Name);
                default:
                    return false;
            }
        }

        private bool CheckSavedItemCollected(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return false;
            try { var item = CollectableItemManager.GetItemByName(itemName); if (item != null && item.GetSavedAmount() > 0) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包收集物({itemName})", ex); }
            try { var tool = ToolItemManager.GetToolByName(itemName); if (tool != null && tool.IsUnlocked) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包工具({itemName})", ex); }
            try { var relic = CollectableRelicManager.GetRelic(itemName); if (relic != null && relic.SavedData.IsCollected) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包遗物({itemName})", ex); }
            return false;
        }

        private bool EvaluateConditions(List<ConditionRecord> conds, PlayerData pd)
        {
            if (conds == null || conds.Count == 0 || pd == null) return true;
            for (int i = 0; i < conds.Count; i++)
            {
                var c = conds[i];
                if (c.Groups == null || c.Groups.Count == 0) continue;
                bool matched = false;
                for (int g = 0; g < c.Groups.Count; g++)
                {
                    var grp = c.Groups[g];
                    bool grpOk = true;
                    for (int t = 0; t < grp.Count; t++)
                    {
                        if (!EvalSingleTest(grp[t], pd)) { grpOk = false; break; }
                    }
                    if (grpOk) { matched = true; break; }
                }
                if (c.Negate) matched = !matched;
                if (!matched) return false;
            }
            return true;
        }

        private bool EvalSingleTest(PdTestRecord t, PlayerData pd)
        {
            if (string.IsNullOrEmpty(t.Field)) return true;
            object val = GetPdValue(pd, t.Field);
            if (val == null) return true;
            switch (t.Type)
            {
                case 0: return val is bool b && b == t.BoolVal;
                case 1:
                case 3:
                    int iv = Convert.ToInt32(val);
                    return t.NumType switch
                    {
                        0 => iv == t.IntVal,
                        1 => iv != t.IntVal,
                        2 => iv < t.IntVal,
                        3 => iv > t.IntVal,
                        _ => iv == t.IntVal
                    };
                case 4: return string.Equals(val.ToString(), t.StrVal ?? "", StringComparison.Ordinal);
                default: return true;
            }
        }

        private bool GetPdBool(PlayerData pd, string field)
        {
            object v = GetPdValue(pd, field);
            return v is bool b && b;
        }

        private object GetPdValue(PlayerData pd, string name)
        {
            if (pd == null || string.IsNullOrEmpty(name)) return null;
            if (!_pdMemberCache.TryGetValue(name, out var mem))
            {
                var t = typeof(PlayerData);
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                mem = (MemberInfo)t.GetField(name, BF) ?? t.GetProperty(name, BF);
                _pdMemberCache[name] = mem;
            }
            if (mem is FieldInfo fi) return fi.GetValue(pd);
            if (mem is PropertyInfo pi) return pi.GetValue(pd);
            return null;
        }

        // --- Procedural 32x32 fallback sprites ---
        private Sprite CreateHornetMaskSprite()
        {
            // Crisp 32x32 Silksong-style white horned Hornet mask with dark ink outline & eyes
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            Color white = new Color(0.98f, 0.97f, 0.95f, 1f);
            Color ink = new Color(0.06f, 0.06f, 0.08f, 1f);
            Color crimson = new Color(0.82f, 0.14f, 0.20f, 1f);

            bool InsideMask(float x, float y)
            {
                // Normalized coords: x in [-1,1], y in [-1,1] (y=+1 top horns, y=-1 chin)
                float ax = Mathf.Abs(x);
                // Lower head oval (chin to cheeks)
                if (y <= 0.15f)
                {
                    float rx = 0.62f * Mathf.Clamp01((y + 0.88f) / 0.95f);
                    rx = Mathf.Pow(Mathf.Max(0f, rx), 0.65f) * 0.66f;
                    return y >= -0.84f && ax <= rx;
                }
                // Upper curved twin horns sweeping up & slightly inward at tips
                float t = (y - 0.15f) / 0.80f; // 0..1
                if (t > 1f) return false;
                float outerX = Mathf.Lerp(0.66f, 0.30f, Mathf.Pow(t, 1.15f));
                float innerX = Mathf.Lerp(0.00f, 0.14f, Mathf.Pow(t, 0.55f));
                if (t < 0.18f) innerX = 0f;
                return ax <= outerX && ax >= innerX;
            }

            bool InsideEye(float x, float y)
            {
                float ex = Mathf.Abs(x) - 0.25f;
                float ey = y + 0.22f;
                // Slanted oval eyes
                float rx = ex * 0.90f - ey * 0.35f;
                float ry = ex * 0.35f + ey * 0.90f;
                return (rx * rx) / (0.11f * 0.11f) + (ry * ry) / (0.20f * 0.20f) <= 1f;
            }

            bool InsideCloak(float x, float y)
            {
                return y >= -0.96f && y <= -0.68f && Mathf.Abs(x) <= 0.38f;
            }

            for (int py = 0; py < S; py++)
                for (int px = 0; px < S; px++)
                {
                    float x = (px - 15.5f) / 14.0f;
                    float y = (py - 15.5f) / 14.0f;
                    bool m = InsideMask(x, y);
                    if (m)
                    {
                        tex.SetPixel(px, py, InsideEye(x, y) ? ink : white);
                    }
                    else
                    {
                        // 1.5px dark ink outline around mask
                        bool near = false;
                        for (int dy = -2; dy <= 2 && !near; dy++)
                            for (int dx = -2; dx <= 2 && !near; dx++)
                            {
                                if (dx * dx + dy * dy > 5) continue;
                                if (InsideMask(x + dx / 14.0f, y + dy / 14.0f)) near = true;
                            }
                        if (near) tex.SetPixel(px, py, ink);
                        else if (InsideCloak(x, y)) tex.SetPixel(px, py, crimson);
                        else tex.SetPixel(px, py, Color.clear);
                    }
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f));
        }

        private Sprite CreateDiamondSprite(Color fill, Color border)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Abs(x - half) + Mathf.Abs(y - half);
                    if (d <= 10.5f) tex.SetPixel(x, y, fill);
                    else if (d <= 14.0f) tex.SetPixel(x, y, border);
                    else tex.SetPixel(x, y, Color.clear);
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f));
        }

        private Sprite CreateHexSprite(Color fill, Color border)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float ax = Mathf.Abs(x - half), ay = Mathf.Abs(y - half);
                    float d = Mathf.Max(ay, ax * 0.866f + ay * 0.5f);
                    if (d <= 10.0f) tex.SetPixel(x, y, fill);
                    else if (d <= 13.0f) tex.SetPixel(x, y, border);
                    else tex.SetPixel(x, y, Color.clear);
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f));
        }

        private Sprite CreateRingCircleSprite(Color fill, Color center, Color border)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x - half, dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r <= 4.5f) tex.SetPixel(x, y, center);
                    else if (r <= 10.2f) tex.SetPixel(x, y, fill);
                    else if (r <= 13.5f) tex.SetPixel(x, y, border);
                    else tex.SetPixel(x, y, Color.clear);
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f));
        }
    }
}
