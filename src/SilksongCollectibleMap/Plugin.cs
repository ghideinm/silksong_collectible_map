using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilksongCollectibleMap
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Unity MonoBehaviour disposes owned resources in OnDestroy().")]
    public partial class CollectibleMapPlugin : BaseUnityPlugin
    {
        private const string LegacyPluginGuid = "local.silksong.collectiblemap";

        static CollectibleMapPlugin()
        {
            TryMigrateLegacyConfig();
        }

        public static CollectibleMapPlugin Instance { get; private set; }

        // --- 01. General & Language ---
        private ConfigEntry<UiLanguageMode> _uiLanguage;
        private ConfigEntry<UiLanguageMode> _f1ConfigLanguage;
        private ConfigEntry<bool> _useVanillaFullMap;
        private ConfigEntry<bool> _useVanillaQuickMap;
        private ConfigEntry<bool> _showMinimap;
        private ConfigEntry<KeyboardShortcut> _toggleMinimapKey;
        private ConfigEntry<bool> _rememberMapCamera;

        // --- 02. Fog, Reveal & Discovery ---
        private ConfigEntry<bool> _revealAllTerrain;
        private ConfigEntry<bool> _showUnvisitedCollectibles;
        private ConfigEntry<bool> _ignoreZoneMapForCollectibles;
        private ConfigEntry<bool> _ignoreVanillaBenchPin;
        private ConfigEntry<bool> _showIndoorBenchesOnMainMap;
        private ConfigEntry<bool> _showAllActs;
        private ConfigEntry<bool> _showCollectedItems;
        private ConfigEntry<bool> _highlightUnexploredExits;
        private ConfigEntry<bool> _showRoomConnectors;
        private ConfigEntry<bool> _showTechnicalSceneIds;
        private ConfigEntry<float> _unvisitedRoomOpacity;
        private ConfigEntry<float> _unmappedZoneOpacity;

        // --- 03. Teleport & Controls ---
        private ConfigEntry<bool> _allowBenchTeleport;
        private ConfigEntry<bool> _allowIconTeleport;
        private ConfigEntry<bool> _allowFreeTeleport;
        private ConfigEntry<float> _teleportInvulnSec;
        private ConfigEntry<bool> _teleportArrivalFlash;
        private ConfigEntry<float> _panSpeedMult;
        private ConfigEntry<float> _zoomSpeedMult;

        // --- 04. Collectibles & Visual Flair ---
        private ConfigEntry<bool> _showCore;
        private ConfigEntry<bool> _showRelic;
        private ConfigEntry<bool> _showFlea;
        private ConfigEntry<bool> _showRosary;
        private ConfigEntry<bool> _showShards;
        private ConfigEntry<bool> _showQuestPins;
        private ConfigEntry<bool> _showPoiAndMarkers;
        private ConfigEntry<bool> _showWishTargets;
        private ConfigEntry<bool> _showFishingSpots;
        private ConfigEntry<bool> _useNativeIcons;
        private ConfigEntry<bool> _showPinColorRings;
        private ConfigEntry<bool> _highValuePinPulse;
        private ConfigEntry<bool> _showBreadcrumbTrail;
        private ConfigEntry<bool> _enableRightClickWaypoint;
        private ConfigEntry<HoverPreviewMode> _hoverPreviewMode;
        private ConfigEntry<bool> _showScenePreviews;
        private ConfigEntry<float> _iconSizePx;
        private ConfigEntry<bool> _showZoneLabels;

        // --- 05. Minimap & Quick Map ---
        private ConfigEntry<MinimapAnchor> _minimapAnchor;
        private ConfigEntry<MinimapFrameStyle> _minimapFrameStyle;
        private ConfigEntry<int> _minimapWidth;
        private ConfigEntry<int> _minimapHeight;
        private ConfigEntry<int> _minimapMarginX;
        private ConfigEntry<int> _minimapMarginY;
        private ConfigEntry<float> _minimapZoom;
        private ConfigEntry<float> _minimapOpacity;
        private ConfigEntry<bool> _minimapShowRoomProgress;
        private ConfigEntry<bool> _minimapShowPins;
        private ConfigEntry<bool> _minimapShowTrail;
        private ConfigEntry<float> _quickMapZoom;
        private ConfigEntry<float> _quickMapOpacity;

        // --- 06. Cache & Performance ---
        private ConfigEntry<MapResolutionScale> _mapResolutionScale;
        private ConfigEntry<MinimapMaskQuality> _minimapMaskQuality;
        private ConfigEntry<bool> _autoRebuildOnUpdate;
        private ConfigEntry<bool> _manualRebuildNow;
        private ConfigEntry<bool> _clearPreviewCacheNow;

        // --- Pure-C# background terrain rebuild state ---
        private string _pluginDir;
        private string _dataDir;
        private string _streamingAssetsPath;
        private volatile bool _rebuildRunning;
        private volatile bool _rebuildCompletedPending;
        private volatile bool _rebuildQueuedAgain;
        private volatile string _rebuildProgressText;
        private TerrainCacheBuilder.BuildResult _lastRebuildResult;
        private CancellationTokenSource _rebuildCts;

        // --- Core subsystems ---
        private Harmony _harmony;
        private TerrainAssetStore _assets;
        private GameStateTracker _tracker;
        private TeleportService _teleport;
        private PreviewCaptureService _previews;
        private NativeMapCanvas _nativeCanvas;
        private int _canvasInitAttempts;
        private float _nextCanvasRetryTime;
        private const int MaxCanvasInitAttempts = 3;

        // --- Map open state & vanilla suppression ---
        private bool _anyInventoryOpen;
        private bool _fullMapOpen;
        private bool _quickMapOpen;
        private float _mapOpenedTime;
        private float _zoomInSuppressUntil;
        private float _quickMapSuppressUntil;
        private float _zoomOutFadeEndTime;
        private const float ZoomOutFadeDuration = 0.22f;
        private float _fullLayerFadeInStartTime = -10f;
        private float _fullLayerFadeOutStartTime = -10f;
        private float _layerSwitchCooldownUntil = -10f;
        private float _zoomOutHoldAccum;
        private int _zoomOutWheelTicks;
        private float _lastZoomOutWheelTime = -10f;
        private bool _requireZoomOutRelease;
        private float _zoomInHoldAccum;
        private int _zoomInWheelTicks;
        private float _lastZoomInWheelTime = -10f;
        private bool _requireZoomInRelease;
        private float _dualStickPinchAccum;
        private float _dualStickSpreadAccum;
        private bool _requireDualStickRelease;
        private bool _fullMapTempFlipVanilla;
        private bool _hasSavedCamera;
        private string _savedCameraContextKey;
        private InventoryMapManager _activeInvMgr;
        private Camera _hiddenMapCamera;
        private readonly HashSet<Behaviour> _hiddenFullMapBehaviours = new HashSet<Behaviour>();
        private readonly HashSet<Renderer> _hiddenFullMapRenderers = new HashSet<Renderer>();
        private GameMap _activeQuickGameMap;
        private readonly HashSet<Renderer> _hiddenQuickRenderers = new HashSet<Renderer>();

        private static readonly FieldInfo InvMapCameraField = GameReflection.InvMapCamera;
        private static readonly FieldInfo InvGameMapField = GameReflection.InvGameMap;
        private static readonly FieldInfo InvWideMapField = GameReflection.InvWideMap;
        private static readonly FieldInfo InvSceneMapField = GameReflection.InvSceneMap;
        private static readonly FieldInfo InvGameMapParentField = GameReflection.InvGameMapParent;
        private static readonly FieldInfo InvWideMapParentField = GameReflection.InvWideMapParent;

        // --- Interactive full map camera ---
        private float _camX;
        private float _camY;
        private float _zoom = 1.6f;
        private bool _dragging;
        private Vector2 _dragStartMouse;
        private Vector2 _lastMousePos;
        private bool _dragMoved;
        private bool _usingMouseCursor;
        private bool _pendingShortConfirm;
        private bool _pendingShortConfirmFromEnter;
        private bool _pendingControlWaypoint;
        private bool _confirmHeld;
        private bool _confirmHeldByMouse;
        private bool _confirmHeldByEnter;
        private bool _confirmHeldByZ;
        private float _confirmHoldStartTime;
        private bool _confirmHoldConsumed;
        private bool _cursorUnlockedByMap;
        private bool _restoringCursorState;
        private float _cursorUnlockSettleUntil;
        private CursorLockMode _savedCursorLockState = CursorLockMode.Locked;
        private bool _savedCursorVisible;
        private float _fogPulseEndTime;
        private Color _fogPulseColor = new Color(1f, 0.90f, 0.52f, 1f);
        private bool _allowVanillaMarkerMenuOpenBypass;
        private MultiTapUnlockState _unlockTapState;
        private bool _sessionUnlockBenchTeleport;
        private bool _sessionUnlockIconTeleport;
        private bool _sessionUnlockFreeTeleport;
        private bool _hasHoveredPin;
        private MapPinTarget _hoveredPin;
        private RoomRecord _hoveredRoom;
        private float _hoveredWorldMx;
        private float _hoveredWorldMy;

        // --- Breadcrumb trail & custom right-click waypoint ---
        private const int MaxBreadcrumbPoints = 240;
        private readonly List<TrailPoint> _breadcrumbTrail = new List<TrailPoint>(MaxBreadcrumbPoints);
        private bool _hasWaypoint;
        private float _waypointMx;
        private float _waypointMy;

        // --- Dynamic single-language F1 config localization ---
        private readonly List<LocalizedConfigMeta> _configMetas = new List<LocalizedConfigMeta>();
        private bool _lastAppliedF1Zh;
        private float _nextLangCheckTime;

        // --- Minimap smooth follow ---
        private float _miniCamX;
        private float _miniCamY;
        private bool _miniCamInit;

        // --- Periodic state refresh ---
        private float _nextRefreshTime;
        private readonly HashSet<string> _loggedWarningSigs = new HashSet<string>(StringComparer.Ordinal);

        // --- Minimal fallback toast GUI resources (cold-start only, before HudCamera exists) ---
        private Texture2D _whiteTex;
        private Font _cnFont;
        private GUIStyle _toastStyle;
        private bool _guiReady;

        // --- Native Silksong HudCamera & Inventory/Border projection metrics ---
        private const float RefHudPpu720p = 41.327f;
        private float _uiScale = 1f;
        private float _hudPpu = RefHudPpu720p;
        private float _appliedFontScale = -1f;
        private Vector2 _prevDragMouse;
        private bool _mouseInit;
        private Rect _hudPixelRectGui = new Rect(0f, 0f, 1280f, 720f);
        private Rect _hud16x9RectGui = new Rect(0f, 0f, 1280f, 720f);
        private readonly List<Renderer> _cachedInvBorders = new List<Renderer>(4);
        private bool _invBordersScanned;

        private bool IsChineseUi => MapLocale.IsChinese(_uiLanguage != null ? _uiLanguage.Value : UiLanguageMode.Auto);
        private bool IsChineseF1 => MapLocale.IsChinese(_f1ConfigLanguage != null ? _f1ConfigLanguage.Value : UiLanguageMode.Auto);

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void Awake()
        {
            Instance = this;
            GameReflection.ValidateAndLog(Logger);

            InitializeConfigBindings();

            // Load runtime terrain pack
            _pluginDir = Path.GetDirectoryName(Info.Location) ?? "";
            _dataDir = Path.Combine(_pluginDir, "data");
            _streamingAssetsPath = Application.streamingAssetsPath;
            _assets = new TerrainAssetStore();
            _previews = new PreviewCaptureService(this, _dataDir, Logger);
            _cnFont = ResolveWorkingChineseFont();
            _hasVerifiedCnFont = (_cnFont != null);

            string bootStatus;
            if (_assets.Load(_dataDir, Logger))
            {
                _tracker = new GameStateTracker(_assets, Logger);
                _camX = _assets.Index.ImgW * 0.35f;
                _camY = _assets.Index.ImgH * 0.5f;
                bootStatus = $"loaded {_assets.Index.Rooms?.Count ?? 0} rooms ({_assets.LoadedScale}x, schema v{_assets.Index.SchemaVersion})";

                if (_assets.CatalogHashMismatch && _autoRebuildOnUpdate.Value)
                {
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi, "Game version updated", "检测到游戏资源版本变化"));
                    bootStatus += ", rebuild triggered (catalog hash)";
                }
                else if (_assets.SchemaMismatch)
                {
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                        $"Upgrading terrain pack to v{TerrainCacheBuilder.CurrentSchemaVersion}",
                        $"升级地形底包格式至 v{TerrainCacheBuilder.CurrentSchemaVersion}"));
                    bootStatus += $", rebuild triggered (schema -> v{TerrainCacheBuilder.CurrentSchemaVersion})";
                }
                else if (_assets.LoadedScale != (int)_mapResolutionScale.Value)
                {
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                        $"Upgrading terrain resolution to {(int)_mapResolutionScale.Value}x",
                        $"升级地形清晰度至 {(int)_mapResolutionScale.Value}x"));
                    bootStatus += $", rebuild triggered (scale -> {(int)_mapResolutionScale.Value}x)";
                }
            }
            else
            {
                StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                    "Initial terrain cache build",
                    "未找到地形底包，自动首次生成"));
                bootStatus = "no terrain pack yet, initial rebuild started";
            }

            _teleport = new TeleportService(this, Logger, () => _anyInventoryOpen || _fullMapOpen || _quickMapOpen);

            _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            PatchGameMapHooks();

            SceneManager.sceneLoaded += OnSceneLoaded;

            Logger.LogInfo($"[SilksongCollectibleMap v{MyPluginInfo.PLUGIN_VERSION}] Awake 完成 ({bootStatus})；UI 将在 Start() 延迟初始化。Press F9 for minimap, F1 for config.");
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void Start()
        {
            EnsureNativeCanvas();
        }

        private bool EnsureNativeCanvas()
        {
            if (_nativeCanvas != null)
                return true;

            if (_canvasInitAttempts >= MaxCanvasInitAttempts || Time.unscaledTime < _nextCanvasRetryTime)
                return false;

            _canvasInitAttempts++;
            try
            {
                var canvas = new NativeMapCanvas(_cnFont, Logger);
                if (_cnFont != null)
                    canvas.SetFont(_cnFont);
                if (_assets != null && _assets.IsLoaded)
                    canvas.NotifyAssetsReloaded();
                _nativeCanvas = canvas;
                Logger.LogInfo($"[真实地形地图] NativeMapCanvas 初始化完成 (attempt={_canvasInitAttempts}, assetsLoaded={_assets != null && _assets.IsLoaded}).");
                return true;
            }
            catch (Exception ex)
            {
                _nextCanvasRetryTime = Time.unscaledTime + 2.0f;
                Logger.LogError($"[真实地形地图] NativeMapCanvas 初始化失败 (attempt={_canvasInitAttempts}/{MaxCanvasInitAttempts}): {ex}");
                return false;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _tracker?.InvalidateLiveSceneCache();
            _nextRefreshTime = 0f;
            _miniCamInit = false;
            _previews?.OnRoomEntered(scene.name, _assets, _showScenePreviews.Value);
        }

        private void LogWarningOnce(string context, Exception ex)
        {
            if (Logger == null)
                return;

            string sig = $"{context}|{SpriteAssignGuard.FormatExceptionSignature(ex, context)}";
            if (SpriteAssignGuard.ShouldLogSignature(_loggedWarningSigs, sig))
            {
                Logger.LogWarning($"[真实地形地图] {context} 异常（已回退，同类异常仅记录一次）: {ex}");
            }
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_rebuildCts != null)
            {
                try { _rebuildCts.Cancel(); }
                catch (ObjectDisposedException) { }
                _rebuildCts.Dispose();
                _rebuildCts = null;
            }
            _zoomOutFadeEndTime = 0f;
            _fullLayerFadeInStartTime = -10f;
            _fullLayerFadeOutStartTime = -10f;
            RestoreVanillaMarkerCursorState();
            RestoreFullMapCursorState();
            RestoreVanillaVisuals();
            _harmony?.UnpatchSelf();
            _nativeCanvas?.Dispose();
            _nativeCanvas = null;
            _previews?.Dispose();
            _previews = null;
            _tracker?.Dispose();
            _tracker = null;
            _assets?.Dispose();
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_ownedOsFont != null) Destroy(_ownedOsFont);
        }

        private GameMap ResolveCurrentGameMap()
        {
            if (_activeInvMgr != null)
            {
                var gm = InvGameMapField?.GetValue(_activeInvMgr) as GameMap;
                if (gm != null) return gm;
            }
            if (_activeQuickGameMap != null) return _activeQuickGameMap;
            var gman = GameManager.instance;
            if (gman != null && gman.gameMap != null)
                return gman.gameMap.GetComponent<GameMap>();
            return null;
        }

        private string ResolveCurrentCameraContextKey(GameMap gm, out bool isOnIslandMap)
        {
            isOnIslandMap = false;
            if (gm != null && GameReflection.GameMapIsOnIslandMap != null)
            {
                try
                {
                    object[] args = { null };
                    if (GameReflection.GameMapIsOnIslandMap.Invoke(gm, args) is bool onIsland
                        && onIsland
                        && args[0] is UnityEngine.Object groupObj
                        && groupObj != null
                        && !string.IsNullOrEmpty(groupObj.name))
                    {
                        isOnIslandMap = true;
                        return "island:" + groupObj.name;
                    }
                }
                catch
                {
                    // Fall through to room-based context detection on older game builds
                }
            }

            if (_tracker != null && _tracker.TryGetHeroMapPos(out _, out _, out var curRoom) && curRoom != null && !curRoom.IsMain)
            {
                string sc = curRoom.SceneLower ?? "";
                isOnIslandMap = sc.StartsWith("bay_", StringComparison.OrdinalIgnoreCase);
                return "sub:" + sc;
            }

            return "main";
        }

        private void CenterCameraOnHero(bool keepZoom, float defaultZoom = 1.6f)
        {
            if (_tracker != null && _tracker.TryGetHeroMapPos(out float hx, out float hy, out _))
            {
                _camX = hx;
                _camY = hy;
            }
            if (!keepZoom) _zoom = defaultZoom;
            _hasSavedCamera = true;
            _savedCameraContextKey = ResolveCurrentCameraContextKey(ResolveCurrentGameMap(), out _);
        }

        internal void RequestImmediateStateRefresh()
        {
            _nextRefreshTime = 0f;
        }

        private void RefreshGameStateNow()
        {
            if (_tracker == null || _assets == null || !_assets.IsLoaded) return;
            _tracker.Refresh(
                ResolveCurrentGameMap(),
                _revealAllTerrain.Value,
                _showUnvisitedCollectibles.Value,
                _ignoreZoneMapForCollectibles.Value,
                _ignoreVanillaBenchPin.Value,
                _showIndoorBenchesOnMainMap.Value,
                _showAllActs.Value,
                _showCollectedItems.Value,
                _highlightUnexploredExits.Value,
                _showRoomConnectors.Value,
                IsChineseUi,
                _showTechnicalSceneIds.Value,
                _useNativeIcons.Value,
                _showCore.Value,
                _showRelic.Value,
                _showFlea.Value,
                _showRosary.Value,
                _showShards.Value,
                _showQuestPins.Value,
                _showPoiAndMarkers.Value,
                _showWishTargets.Value,
                _showFishingSpots.Value,
                _unvisitedRoomOpacity.Value,
                _unmappedZoneOpacity.Value);
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void Update()
        {
            if (Time.unscaledTime >= _nextLangCheckTime)
            {
                _nextLangCheckTime = Time.unscaledTime + 0.5f;
                bool curF1Zh = IsChineseF1;
                if (curF1Zh != _lastAppliedF1Zh)
                {
                    _lastAppliedF1Zh = curF1Zh;
                    MapLocale.ApplyF1Language(_configMetas, curF1Zh, refreshOpenWindow: true);
                }
            }

            if (_teleport != null)
            {
                _teleport.IsChineseUi = IsChineseUi;
                _teleport.EnableArrivalFlash = _teleportArrivalFlash.Value;
            }

            if (_rebuildCompletedPending)
            {
                _rebuildCompletedPending = false;
                HandleBackgroundRebuildCompleted();
            }

            if (_assets == null || !_assets.IsLoaded || _tracker == null) return;

            // Self-heal map & inventory open flags if game closed menu via non-hooked path
            if (_fullMapOpen && (_activeInvMgr == null || !_activeInvMgr.isActiveAndEnabled || !_activeInvMgr.gameObject.activeInHierarchy))
            {
                OnFullMapClosed(_activeInvMgr);
            }
            if (_quickMapOpen && (_activeQuickGameMap == null || !_activeQuickGameMap.gameObject.activeInHierarchy || (GameManager.instance != null && GameManager.instance.IsGamePaused())))
            {
                OnQuickMapClosed();
            }
            if (_anyInventoryOpen && !_fullMapOpen)
            {
                var gm = GameManager.instance;
                var hc = HeroController.instance;
                if (gm != null && hc != null && !gm.IsGamePaused() && gm.IsGameplayScene() && !hc.controlReqlinquished)
                {
                    _anyInventoryOpen = false;
                }
            }

            // Global minimap toggle hotkey
            bool f1OpenNow = MapLocale.IsConfigManagerOpen();
            if (!f1OpenNow && _toggleMinimapKey.Value.MainKey != KeyCode.None && _toggleMinimapKey.Value.IsDown())
            {
                _showMinimap.Value = !_showMinimap.Value;
                _teleport.ShowToast(_showMinimap.Value
                    ? MapLocale.T(IsChineseUi, "Corner Minimap: ON", "角落真实地形小地图：已开启")
                    : MapLocale.T(IsChineseUi, "Corner Minimap: Hidden", "角落真实地形小地图：已隐藏"), 1.8f);
            }

            // Periodic live state refresh
            bool needRefresh = IsShowingFullRealMap() || IsShowingQuickRealMap() || (_showMinimap.Value && IsGameplayForMinimap());
            if (needRefresh && Time.unscaledTime >= _nextRefreshTime)
            {
                RefreshGameStateNow();
                _nextRefreshTime = Time.unscaledTime + (IsShowingFullRealMap() ? 0.35f : 0.65f);
            }

            // Full Map controller + keyboard navigation (paused while F1 ConfigurationManager is open!)
            if (IsShowingFullRealMap())
            {
                SyncVanillaSuppression();
                if (!f1OpenNow)
                {
                    HandleFullMapControls();
                    EnsureFullMapCursorState();
                }
                else
                {
                    ResetFullMapGestureState();
                }
            }
            else
            {
                RestoreFullMapCursorState();
                ResetFullMapGestureState();

                // When viewing Vanilla Hand-Drawn Full Map (zoomed in), sustained zoom-in (mouse wheel / '+' key)
                // or controller Dual-Stick Spread (Left Stick Left + Right Stick Right) smoothly transitions back to Real Terrain (#18/#27)
                bool inVanillaFullView = !f1OpenNow
                    && _fullMapOpen
                    && IsVanillaMapZoomedIn()
                    && IsEffectiveUseVanillaFullMap()
                    && !IsCrossFadingOutFullRealToVanilla()
                    && !IsVanillaMarkerMenuActive();
                if (inVanillaFullView)
                {
                    ReadDualSticks(out Vector2 ls, out Vector2 rs);
                    bool dualSpread = MapOverrideRules.IsDualStickSpread(ls.x, ls.y, rs.x, rs.y);
                    bool dualReleased = MapOverrideRules.IsDualStickReleased(ls.x, rs.x);
                    bool keyZoomIn = Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus);
                    float scrollY = Input.mouseScrollDelta.y;
                    if (scrollY < -0.05f)
                        _zoomInWheelTicks = 0;

                    if (Time.unscaledTime < _layerSwitchCooldownUntil || (Time.unscaledTime - _mapOpenedTime <= 0.28f))
                    {
                        if (!keyZoomIn)
                            _requireZoomInRelease = false;
                        if (dualReleased)
                            _requireDualStickRelease = false;
                        _zoomInHoldAccum = 0f;
                        _zoomInWheelTicks = 0;
                        _dualStickSpreadAccum = 0f;
                    }
                    else
                    {
                        float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
                        if (scrollY > 0.05f && MapOverrideRules.RegisterZoomInWheelOverscroll(
                                Time.unscaledTime, ref _zoomInWheelTicks, ref _lastZoomInWheelTime))
                        {
                            SetFullMapEffectiveVanilla(useVanilla: false, fromVanillaZoomIn: true, fromMouseWheel: true);
                        }
                        else if (MapOverrideRules.AdvanceDualStickGesture(
                                dualSpread, dualReleased, dt, ref _dualStickSpreadAccum, ref _requireDualStickRelease))
                        {
                            SetFullMapEffectiveVanilla(useVanilla: false, fromVanillaZoomIn: true, fromMouseWheel: false);
                        }
                        else if (MapOverrideRules.AdvanceZoomInHoldOverscroll(
                                keyZoomIn, dt, ref _zoomInHoldAccum, ref _requireZoomInRelease))
                        {
                            SetFullMapEffectiveVanilla(useVanilla: false, fromVanillaZoomIn: true, fromMouseWheel: false);
                        }
                    }
                }
                else
                {
                    _zoomInHoldAccum = 0f;
                    _zoomInWheelTicks = 0;
                    _dualStickSpreadAccum = 0f;
                }
            }

            // Gameplay tracking: proximity snapshots, breadcrumb trail, waypoint arrival & smooth minimap follow
            bool inGameplay = IsGameplayForMinimap();
            if (inGameplay && HeroController.instance != null)
            {
                // Cast to Component so Silksong.GameLibs' publicized private HeroController.transform field is never bound.
                var hp = ((Component)HeroController.instance).transform.position;
                _previews?.PollNearbyCaptures(SceneManager.GetActiveScene().name, new Vector2(hp.x, hp.y), _assets, _showScenePreviews.Value);

                if (_tracker.TryGetHeroMapPos(out float hx, out float hy, out _))
                {
                    RecordBreadcrumbPoint(hx, hy);

                    if (_hasWaypoint)
                    {
                        float dx = hx - _waypointMx;
                        float dy = hy - _waypointMy;
                        if (dx * dx + dy * dy <= 14f * 14f)
                        {
                            _hasWaypoint = false;
                            _teleport.ShowToast(MapLocale.T(IsChineseUi, "Arrived at Waypoint!", "已抵达目标信标！"), 2.0f);
                        }
                    }

                    if (_showMinimap.Value)
                    {
                        if (!_miniCamInit || Mathf.Abs(hx - _miniCamX) > 250f || Mathf.Abs(hy - _miniCamY) > 250f)
                        {
                            _miniCamX = hx;
                            _miniCamY = hy;
                            _miniCamInit = true;
                        }
                        else
                        {
                            float t = Mathf.Clamp01(Time.deltaTime * 12f);
                            _miniCamX = Mathf.Lerp(_miniCamX, hx, t);
                            _miniCamY = Mathf.Lerp(_miniCamY, hy, t);
                        }
                    }
                }
            }
        }

        private void RecordBreadcrumbPoint(float hx, float hy)
        {
            if (!_showBreadcrumbTrail.Value) return;
            if (_breadcrumbTrail.Count == 0)
            {
                _breadcrumbTrail.Add(new TrailPoint { Mx = hx, My = hy, BreakSegment = true });
                return;
            }
            var last = _breadcrumbTrail[_breadcrumbTrail.Count - 1];
            float dx = hx - last.Mx;
            float dy = hy - last.My;
            float distSq = dx * dx + dy * dy;
            if (distSq < 6.25f) return; // >= 2.5 map units between dots

            bool brk = distSq > 180f * 180f;
            if (_breadcrumbTrail.Count >= MaxBreadcrumbPoints)
                _breadcrumbTrail.RemoveAt(0);
            _breadcrumbTrail.Add(new TrailPoint { Mx = hx, My = hy, BreakSegment = brk });
        }

        private bool IsEffectiveUseVanillaFullMap() =>
            MapOverrideRules.ResolveEffectiveUseVanillaFullMap(_useVanillaFullMap != null && _useVanillaFullMap.Value, _fullMapTempFlipVanilla);

        private bool IsEffectiveUseVanillaQuickMap() =>
            MapOverrideRules.ResolveEffectiveUseVanillaQuickMap(
                _useVanillaQuickMap != null && _useVanillaQuickMap.Value,
                _useVanillaFullMap != null && _useVanillaFullMap.Value,
                _fullMapTempFlipVanilla);

        internal bool IsCrossFadingInFullRealMap() =>
            IsShowingFullRealMap()
            && (Time.unscaledTime - _fullLayerFadeInStartTime) < MapOverrideRules.FullLayerCrossFadeDuration;

        private bool IsCrossFadingOutFullRealToVanilla() =>
            _fullMapOpen
            && IsVanillaMapZoomedIn()
            && IsEffectiveUseVanillaFullMap()
            && _assets != null
            && _assets.IsLoaded
            && (Time.unscaledTime - _fullLayerFadeOutStartTime) < MapOverrideRules.FullLayerCrossFadeDuration;

        private bool IsBenchTeleportEffective() =>
            (_allowBenchTeleport != null && _allowBenchTeleport.Value) || _sessionUnlockBenchTeleport;

        private bool IsIconTeleportEffective() =>
            (_allowIconTeleport != null && _allowIconTeleport.Value) || _sessionUnlockIconTeleport;

        private bool IsFreeTeleportEffective() =>
            (_allowFreeTeleport != null && _allowFreeTeleport.Value) || _sessionUnlockFreeTeleport;

        private void EnsureFullMapCursorState()
        {
            if (IsVanillaMarkerMenuActive() || MapLocale.IsConfigManagerOpen())
                return;
            if (!_cursorUnlockedByMap)
            {
                _savedCursorLockState = Cursor.lockState;
                _savedCursorVisible = Cursor.visible;
                _cursorUnlockedByMap = true;
                _cursorUnlockSettleUntil = Time.unscaledTime + 0.16f;
                _mouseInit = false;
            }
            if (Cursor.lockState != CursorLockMode.None)
                Cursor.lockState = CursorLockMode.None;
            bool wantVisible = _usingMouseCursor;
            if (Cursor.visible != wantVisible)
                Cursor.visible = wantVisible;
        }

        private void SwitchToControllerCursorMode()
        {
            _usingMouseCursor = false;
            Vector3 rawMouse = Input.mousePosition;
            _lastMousePos = new Vector2(rawMouse.x, Screen.height - rawMouse.y);
            _prevDragMouse = _lastMousePos;
            EnsureFullMapCursorState();
        }

        private void RestoreFullMapCursorState()
        {
            if (!_cursorUnlockedByMap || MapLocale.IsConfigManagerOpen())
                return;
            _cursorUnlockedByMap = false;
            try
            {
                _restoringCursorState = true;
                Cursor.lockState = _savedCursorLockState;
                Cursor.visible = _savedCursorVisible;
            }
            finally
            {
                _restoringCursorState = false;
            }
        }

        private void ResetFullMapGestureState()
        {
            _pendingShortConfirm = false;
            _pendingShortConfirmFromEnter = false;
            _pendingControlWaypoint = false;
            _confirmHeld = false;
            _confirmHeldByMouse = false;
            _confirmHeldByEnter = false;
            _confirmHeldByZ = false;
            _confirmHoldConsumed = false;
            _zoomOutHoldAccum = 0f;
            _zoomOutWheelTicks = 0;
            _dualStickPinchAccum = 0f;
        }

        internal void SetFullMapEffectiveVanilla(bool useVanilla, bool fromVanillaZoomIn, bool fromMouseWheel = false)
        {
            bool cfgVanilla = _useVanillaFullMap != null && _useVanillaFullMap.Value;
            _fullMapTempFlipVanilla = useVanilla != cfgVanilla;
            _layerSwitchCooldownUntil = Time.unscaledTime + MapOverrideRules.LayerSwitchCooldownSeconds;
            _zoomOutHoldAccum = 0f;
            _zoomOutWheelTicks = 0;
            _zoomInHoldAccum = 0f;
            _zoomInWheelTicks = 0;
            _dualStickPinchAccum = 0f;
            _dualStickSpreadAccum = 0f;
            _requireDualStickRelease = true;
            if (useVanilla)
                _requireZoomOutRelease = true;
            else
                _requireZoomInRelease = true;
            if (!useVanilla && fromVanillaZoomIn)
            {
                _usingMouseCursor = fromMouseWheel;
                _mouseInit = false;
            }
            ApplyFullMapLayerVisualState(fromVanillaZoomIn);
        }

        private void ApplyFullMapLayerVisualState(bool fromVanillaZoomIn)
        {
            ResetFullMapGestureState();
            _dragging = false;
            bool nowVanilla = IsEffectiveUseVanillaFullMap();
            if (nowVanilla)
            {
                _zoomOutFadeEndTime = 0f;
                _fullLayerFadeInStartTime = -10f;
                if (_fullMapOpen && IsVanillaMapZoomedIn() && _assets != null && _assets.IsLoaded)
                {
                    _fullLayerFadeOutStartTime = Time.unscaledTime;
                }
                else
                {
                    _fullLayerFadeOutStartTime = -10f;
                    _nativeCanvas?.HideAll();
                }
                RestoreVanillaMarkerCursorState();
                RestoreVanillaInvCamera();
                RestoreFullMapCursorState();
                EnsureGameMapMarkersRenderersEnabled(ResolveActiveGameMap());
                _teleport?.ShowToast(MapLocale.T(
                    IsChineseUi,
                    "Vanilla Hand-Drawn Map (Spread sticks / Zoom in to return)",
                    "原版手绘地图（双摇杆外拉 / 放大返回真实地形）"), 2.0f);
            }
            else if (_fullMapOpen && IsVanillaMapZoomedIn())
            {
                _fullLayerFadeOutStartTime = -10f;
                _fullLayerFadeInStartTime = Time.unscaledTime;
                string ctx = ResolveCurrentCameraContextKey(ResolveActiveGameMap(), out bool onIsland);
                if (fromVanillaZoomIn)
                {
                    _teleport?.ShowToast(null, 0f);
                    if (MapOverrideRules.ShouldCenterCameraOnMapOpen(_rememberMapCamera.Value, _hasSavedCamera, onIsland, ctx, _savedCameraContextKey))
                        CenterCameraOnHero(keepZoom: false, defaultZoom: 1.25f);
                    else if (_zoom < 0.85f)
                        _zoom = 1.25f;
                }
                else if (MapOverrideRules.ShouldCenterCameraOnMapOpen(_rememberMapCamera.Value, _hasSavedCamera, onIsland, ctx, _savedCameraContextKey))
                {
                    CenterCameraOnHero(keepZoom: false, defaultZoom: 1.55f);
                }

                _vanillaRootsCollected = false;
                _cachedVanillaMapRoots.Clear();
                RefreshGameStateNow();
            }
        }

        private bool IsShowingFullRealMap() =>
            MapOverrideRules.ShouldShowFullRealMap(
                _fullMapOpen,
                IsVanillaMapZoomedIn(),
                IsEffectiveUseVanillaFullMap(),
                _assets != null && _assets.IsLoaded);

        private bool IsFadingOutFullRealMap() =>
            MapOverrideRules.ShouldFadeOutFullRealMap(
                _fullMapOpen,
                IsVanillaMapZoomedIn(),
                IsEffectiveUseVanillaFullMap(),
                _assets != null && _assets.IsLoaded,
                Time.unscaledTime,
                _zoomOutFadeEndTime);

        private bool IsShowingQuickRealMap() =>
            MapOverrideRules.ShouldShowQuickRealMap(
                _quickMapOpen,
                _fullMapOpen,
                IsEffectiveUseVanillaQuickMap(),
                _assets != null && _assets.IsLoaded);

        private void ReadNativeHudVisibility(out bool isInCinematic, out bool isVanillaHudVisible)
        {
            isInCinematic = false;
            isVanillaHudVisible = true;
            try
            {
                var cams = GameCameras.instance;
                if (cams != null)
                {
                    if (GameReflection.GameCamerasIsInCinematicProp?.GetValue(cams) is bool cin && cin)
                        isInCinematic = true;
                    if (GameReflection.GameCamerasIsHudVisibleProp?.GetValue(cams) is bool camHud && !camHud)
                        isVanillaHudVisible = false;
                }
                if (GameReflection.HudGlobalHideIsHiddenProp?.GetValue(null) is bool globalHide && globalHide)
                    isVanillaHudVisible = false;
                if (GameReflection.HudCanvasIsVisibleProp?.GetValue(null) is bool hudVis && !hudVis)
                    isVanillaHudVisible = false;
            }
            catch (Exception ex)
            {
                // Default to visible if a future game build changes HUD reflection properties
                LogWarningOnce("读取原版 HUD 可见性", ex);
            }
        }

        private bool IsGameplayForMinimap()
        {
            bool hasUiOverlay = _anyInventoryOpen || _fullMapOpen || _quickMapOpen || _teleport.IsTeleporting;
            var gm = GameManager.instance;
            var hc = HeroController.instance;
            if (hasUiOverlay || gm == null || hc == null)
                return false;

            bool isPausedOrNonGameplay = gm.IsGamePaused() || gm.IsInSceneTransition || !gm.IsGameplayScene();
            var cs = hc.cState;
            bool isCharacterRestricted = cs != null && MinimapVisibilityRules.IsCutsceneOrTransitionOrDead(
                isInCutsceneMovement: cs.isInCutsceneMovement,
                transitioning: cs.transitioning,
                dead: cs.dead,
                hazardDeath: cs.hazardDeath,
                hazardRespawning: cs.hazardRespawning,
                isFrostDeath: cs.isFrostDeath,
                isCaptured: GameReflection.ReadBool(GameReflection.HeroStateIsCaptured, cs),
                isPaused: cs.isPaused);
            ReadNativeHudVisibility(out bool isInCinematic, out bool isVanillaHudVisible);

            return MinimapVisibilityRules.ShouldShowMinimap(
                hasUiOverlay,
                isPausedOrNonGameplay,
                isCharacterRestricted,
                isInCinematic,
                isVanillaHudVisible);
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void LateUpdate()
        {
            if (_nativeCanvas == null && !EnsureNativeCanvas())
                return;

            UpdateNativeHudMetrics();
            if (!_hasVerifiedCnFont && _fontRetryAttempts < MaxFontRetryAttempts && Time.unscaledTime >= _nextFontRetryTime)
            {
                _nextFontRetryTime = Time.unscaledTime + 3f;
                _fontRetryAttempts++;
                var found = ResolveWorkingChineseFont();
                if (found != null)
                {
                    _cnFont = found;
                    _hasVerifiedCnFont = true;
                    _nativeCanvas.SetFont(found);
                    if (_guiReady && _toastStyle != null) _toastStyle.font = found;
                }
            }

            Camera hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            bool zh = IsChineseUi;
            bool f1Open = MapLocale.IsConfigManagerOpen();
            string toastMsg = f1Open
                ? null
                : ((_rebuildRunning && !string.IsNullOrEmpty(_rebuildProgressText))
                    ? _rebuildProgressText
                    : (!string.IsNullOrEmpty(_teleport?.LastToastMessage) && Time.unscaledTime < _teleport.ToastExpireTime
                        ? _teleport.LastToastMessage
                        : null));
            float rebuildProg01 = _rebuildRunning ? ParseRebuildProgress01(_rebuildProgressText) : -1f;
            float arrivalFlashAlpha = (_teleport != null && Time.unscaledTime < _teleport.ArrivalFlashUntil)
                ? Mathf.Clamp01((_teleport.ArrivalFlashUntil - Time.unscaledTime) / 0.55f)
                : 0f;

            if (_assets == null || !_assets.IsLoaded || _tracker == null || hudCam == null)
            {
                _nativeCanvas.HideAll();
                if (hudCam != null && (!string.IsNullOrEmpty(toastMsg) || arrivalFlashAlpha > 0.01f))
                    _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
                return;
            }

            if (IsShowingFullRealMap())
            {
                // Suppress AFTER ZoomInRoutine coroutines run (Update -> Coroutines -> LateUpdate -> Render) for 0-frame vanilla flash!
                SyncVanillaSuppression();
                Rect borderRect = GetNativeInventoryBorderRect();
                Vector2 cursorLocalGui;
                bool clickedOnMap = false;
                bool rightClickedOnMap = false;
                bool markerMenuActive = IsVanillaMarkerMenuActive();
                if (markerMenuActive)
                {
                    _usingMouseCursor = false;
                    RestoreFullMapCursorState();
                }

                if (f1Open || markerMenuActive)
                {
                    _dragging = false;
                    if (f1Open)
                    {
                        _mouseInit = false;
                        ResetFullMapGestureState();
                    }
                    cursorLocalGui = new Vector2(-9999f, -9999f);
                }
                else
                {
                    EnsureFullMapCursorState();
                    HandleFullMapMousePanAndZoom(borderRect, out cursorLocalGui, out clickedOnMap, out rightClickedOnMap);
                    EnsureFullMapCursorState();
                }

                bool fadingIn = IsCrossFadingInFullRealMap();
                float fadeInElapsed = Time.unscaledTime - _fullLayerFadeInStartTime;
                float layerFadeIn = fadingIn
                    ? MapOverrideRules.EvaluateCrossFadeAlpha(fadeInElapsed, MapOverrideRules.FullLayerCrossFadeDuration, fadingIn: true)
                    : 1f;
                float fadeInProgress01 = fadingIn
                    ? Mathf.Clamp01(fadeInElapsed / MapOverrideRules.FullLayerCrossFadeDuration)
                    : -1f;
                float effectiveZoom = fadingIn
                    ? _zoom * MapOverrideRules.EvaluateFadeInZoomScale(layerFadeIn)
                    : _zoom;
                float fogHoldProg = (_confirmHeld && !_confirmHoldConsumed && !markerMenuActive)
                    ? FullMapGestureRules.ComputeFogHoldProgress01(Time.unscaledTime - _confirmHoldStartTime)
                    : 0f;
                float fogPulseAlpha = Time.unscaledTime < _fogPulseEndTime
                    ? Mathf.Clamp01((_fogPulseEndTime - Time.unscaledTime) / 0.35f)
                    : 0f;

                var renderParams = new FullMapRenderParams
                {
                    HudCam = hudCam,
                    HudPpu = _hudPpu,
                    UiScale = _uiScale,
                    BorderRectGui = borderRect,
                    ActiveInvMgr = _activeInvMgr,
                    Assets = _assets,
                    Tracker = _tracker,
                    Previews = _previews,
                    CamX = _camX,
                    CamY = _camY,
                    Zoom = effectiveZoom,
                    IconSizePx = _iconSizePx.Value,
                    IsChineseUi = zh,
                    ShowZoneLabels = _showZoneLabels.Value,
                    ShowTechnicalSceneIds = _showTechnicalSceneIds.Value,
                    UsingMouseCursor = _usingMouseCursor,
                    CursorLocalGui = cursorLocalGui,
                    AllowBenchTp = IsBenchTeleportEffective(),
                    AllowIconTp = IsIconTeleportEffective(),
                    ShowScenePreviews = _showScenePreviews.Value,
                    HoverMode = _hoverPreviewMode.Value,
                    ShowPinColorRings = _showPinColorRings.Value,
                    HighValuePinPulse = _highValuePinPulse.Value,
                    HighlightUnexploredExits = _highlightUnexploredExits.Value,
                    ShowRoomConnectors = _showRoomConnectors.Value,
                    ShowBreadcrumbTrail = _showBreadcrumbTrail.Value,
                    BreadcrumbTrail = _breadcrumbTrail,
                    EnableWaypoint = _enableRightClickWaypoint.Value,
                    HasWaypoint = _hasWaypoint,
                    WaypointMx = _waypointMx,
                    WaypointMy = _waypointMy,
                    FadeMultiplier = layerFadeIn,
                    Interactive = true,
                    MarkerMenuActive = markerMenuActive,
                    FogHoldProgress01 = fogHoldProg,
                    FogHoldColor = fogHoldProg > 0.001f ? GetNextFogModeAccentColor() : _fogPulseColor,
                    FogPulseAlpha = fogPulseAlpha,
                    ShowCrossFadeBackdrop = fadingIn,
                    LayerTransitionProgress01 = fadeInProgress01,
                    LayerTransitionToReal = true,
                };

                _nativeCanvas.RenderFullMap(in renderParams, out FullMapFrameResult frameRes);
                _hasHoveredPin = frameRes.HasHoveredPin;
                _hoveredPin = frameRes.HoveredPin;
                _hoveredRoom = frameRes.HoveredRoom;
                _hoveredWorldMx = frameRes.HoveredWorldMx;
                _hoveredWorldMy = frameRes.HoveredWorldMy;

                // While vanilla MapMarkerMenu is open on top of our real-terrain map:
                // elevate & center placementCursor above real terrain (#24), sync hover state for 放置/移除, and pause mod teleport/waypoint!
                if (markerMenuActive)
                {
                    if (GameReflection.InvMapMarkerMenu?.GetValue(_activeInvMgr) is MapMarkerMenu activeMm && activeMm != null)
                    {
                        AlignAndElevateVanillaMarkerCursor(activeMm);
                        SyncVanillaMarkerHoverState(activeMm);
                    }
                    ResetFullMapGestureState();
                    clickedOnMap = false;
                    rightClickedOnMap = false;
                }
                else
                {
                    RestoreVanillaMarkerCursorState();
                }

                // Right-click OR Controller R3 (Taunt) / B custom waypoint placement / toggle
                bool wantWaypoint = rightClickedOnMap || _pendingControlWaypoint;
                _pendingControlWaypoint = false;
                if (wantWaypoint && _enableRightClickWaypoint.Value)
                {
                    float effZoom = _zoom * _uiScale;
                    float clearRadiusWorld = (24f * _uiScale) / Mathf.Max(0.15f, effZoom);
                    if (_hasWaypoint &&
                        Mathf.Abs(_hoveredWorldMx - _waypointMx) <= clearRadiusWorld &&
                        Mathf.Abs(_hoveredWorldMy - _waypointMy) <= clearRadiusWorld)
                    {
                        _hasWaypoint = false;
                        _teleport.ShowToast(MapLocale.T(zh, "Waypoint cleared", "已清除目标信标"), 1.6f);
                    }
                    else
                    {
                        _hasWaypoint = true;
                        _waypointMx = Mathf.Clamp(_hoveredWorldMx, 0f, _assets.Index.ImgW);
                        _waypointMy = Mathf.Clamp(_hoveredWorldMy, 0f, _assets.Index.ImgH);
                        string roomTag = _hoveredRoom != null ? $" ({MapLocale.RoomDisplayName(zh, _hoveredRoom, false)})" : "";
                        _teleport.ShowToast(MapLocale.T(zh, $"Waypoint set{roomTag}", $"已设置目标信标{roomTag}"), 1.8f);
                    }
                }

                // Evaluate unified short-confirm (Teleport / Progressive Multi-Tap Unlock / Vanilla MapMarkerMenu)
                bool wantShortConfirm = _pendingShortConfirm || clickedOnMap;
                bool confirmFromMouseOrEnter = clickedOnMap || _pendingShortConfirmFromEnter;
                _pendingShortConfirm = false;
                _pendingShortConfirmFromEnter = false;
                if (wantShortConfirm && (Time.unscaledTime - _mapOpenedTime > FullMapGestureRules.MapOpenInputCooldownSeconds))
                {
                    HandleFullMapShortConfirm(confirmFromMouseOrEnter);
                }

                _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else if (IsCrossFadingOutFullRealToVanilla())
            {
                // Vanilla Hand-Drawn Map is already visible underneath; smoothly dissolve Real Terrain 1 -> 0 with silk wave (#18/#25)
                float fadeOutElapsed = Time.unscaledTime - _fullLayerFadeOutStartTime;
                float fadeOutProgress01 = Mathf.Clamp01(fadeOutElapsed / MapOverrideRules.FullLayerCrossFadeDuration);
                float fadeOutAlpha = MapOverrideRules.EvaluateCrossFadeAlpha(
                    fadeOutElapsed,
                    MapOverrideRules.FullLayerCrossFadeDuration,
                    fadingIn: false);
                float fadeOutZoom = _zoom * MapOverrideRules.EvaluateFadeOutZoomScale(1f - fadeOutAlpha);
                Rect borderRect = GetNativeInventoryBorderRect();
                var fadeParams = new FullMapRenderParams
                {
                    HudCam = hudCam,
                    HudPpu = _hudPpu,
                    UiScale = _uiScale,
                    BorderRectGui = borderRect,
                    ActiveInvMgr = _activeInvMgr,
                    Assets = _assets,
                    Tracker = _tracker,
                    Previews = _previews,
                    CamX = _camX,
                    CamY = _camY,
                    Zoom = fadeOutZoom,
                    IconSizePx = _iconSizePx.Value,
                    IsChineseUi = zh,
                    ShowZoneLabels = _showZoneLabels.Value,
                    ShowTechnicalSceneIds = false,
                    UsingMouseCursor = false,
                    HoverMode = HoverPreviewMode.Off,
                    ShowPinColorRings = _showPinColorRings.Value,
                    HighValuePinPulse = false,
                    HighlightUnexploredExits = _highlightUnexploredExits.Value,
                    ShowRoomConnectors = _showRoomConnectors.Value,
                    ShowBreadcrumbTrail = _showBreadcrumbTrail.Value,
                    BreadcrumbTrail = _breadcrumbTrail,
                    HasWaypoint = _hasWaypoint,
                    WaypointMx = _waypointMx,
                    WaypointMy = _waypointMy,
                    FadeMultiplier = fadeOutAlpha,
                    Interactive = false,
                    ShowCrossFadeBackdrop = true,
                    LayerTransitionProgress01 = fadeOutProgress01,
                    LayerTransitionToReal = false,
                };
                _nativeCanvas.RenderFullMap(in fadeParams, out _);
                _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else if (IsFadingOutFullRealMap())
            {
                SyncVanillaSuppression();
                float rem = Mathf.Clamp01((_zoomOutFadeEndTime - Time.unscaledTime) / ZoomOutFadeDuration);
                Rect borderRect = GetNativeInventoryBorderRect();
                var fadeParams = new FullMapRenderParams
                {
                    HudCam = hudCam,
                    HudPpu = _hudPpu,
                    UiScale = _uiScale,
                    BorderRectGui = borderRect,
                    ActiveInvMgr = _activeInvMgr,
                    Assets = _assets,
                    Tracker = _tracker,
                    Previews = _previews,
                    CamX = _camX,
                    CamY = _camY,
                    Zoom = _zoom,
                    IconSizePx = _iconSizePx.Value,
                    IsChineseUi = zh,
                    ShowZoneLabels = _showZoneLabels.Value,
                    ShowTechnicalSceneIds = false,
                    UsingMouseCursor = false,
                    HoverMode = HoverPreviewMode.Off,
                    ShowPinColorRings = _showPinColorRings.Value,
                    HighValuePinPulse = false,
                    HighlightUnexploredExits = _highlightUnexploredExits.Value,
                    ShowRoomConnectors = _showRoomConnectors.Value,
                    ShowBreadcrumbTrail = _showBreadcrumbTrail.Value,
                    BreadcrumbTrail = _breadcrumbTrail,
                    HasWaypoint = _hasWaypoint,
                    WaypointMx = _waypointMx,
                    WaypointMy = _waypointMy,
                    FadeMultiplier = rem * rem,
                    Interactive = false,
                    LayerTransitionProgress01 = -1f,
                };
                _nativeCanvas.RenderFullMap(in fadeParams, out _);
                _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else if (IsShowingQuickRealMap())
            {
                SyncVanillaSuppression();
                _nativeCanvas.RenderQuickMap(
                    hudCam,
                    _hudPpu,
                    _uiScale,
                    _hud16x9RectGui,
                    _assets,
                    _tracker,
                    _camX,
                    _camY,
                    _quickMapZoom.Value,
                    _quickMapOpacity.Value,
                    _showPinColorRings.Value,
                    _highlightUnexploredExits.Value,
                    _showBreadcrumbTrail.Value,
                    _breadcrumbTrail,
                    _hasWaypoint,
                    _waypointMx,
                    _waypointMy);
                _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else if (_showMinimap.Value && IsGameplayForMinimap() && _miniCamInit)
            {
                var miniParams = new MinimapRenderParams
                {
                    HudCam = hudCam,
                    HudPpu = _hudPpu,
                    UiScale = _uiScale,
                    Assets = _assets,
                    Tracker = _tracker,
                    MiniCamX = _miniCamX,
                    MiniCamY = _miniCamY,
                    CfgWidth = _minimapWidth.Value,
                    CfgHeight = _minimapHeight.Value,
                    CfgMarginX = _minimapMarginX.Value,
                    CfgMarginY = _minimapMarginY.Value,
                    CfgZoom = _minimapZoom.Value,
                    CfgOpacity = _minimapOpacity.Value,
                    Anchor = _minimapAnchor.Value,
                    FrameStyle = _minimapFrameStyle.Value,
                    MaskQuality = _minimapMaskQuality.Value,
                    IsChineseUi = zh,
                    ShowTechnicalSceneIds = _showTechnicalSceneIds.Value,
                    ShowRoomProgress = _minimapShowRoomProgress.Value,
                    ShowPins = _minimapShowPins.Value,
                    ShowPinColorRings = _showPinColorRings.Value,
                    HighlightUnexploredExits = _highlightUnexploredExits.Value,
                    ShowBreadcrumbTrail = _showBreadcrumbTrail.Value && _minimapShowTrail.Value,
                    BreadcrumbTrail = _breadcrumbTrail,
                    HasWaypoint = _hasWaypoint,
                    WaypointMx = _waypointMx,
                    WaypointMy = _waypointMy,
                };
                _nativeCanvas.RenderMinimap(in miniParams);
                _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else
            {
                if (_zoomOutFadeEndTime > 0f && Time.unscaledTime >= _zoomOutFadeEndTime)
                {
                    _zoomOutFadeEndTime = 0f;
                    RestoreVanillaInvCamera();
                }
                _nativeCanvas.HideAll();
                _nativeCanvas.RenderToastAndArrivalFlash(hudCam, _hudPpu, _uiScale, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void OnGUI()
        {
            bool noNativeUi = _nativeCanvas == null || GameCameras.instance == null || GameCameras.instance.hudCamera == null;
            if (!noNativeUi) return;

            string fallbackMsg = null;
            if (_rebuildRunning && !string.IsNullOrEmpty(_rebuildProgressText))
                fallbackMsg = _rebuildProgressText;
            else if (_nativeCanvas == null && !string.IsNullOrEmpty(_teleport?.LastToastMessage) && Time.unscaledTime < _teleport.ToastExpireTime)
                fallbackMsg = _teleport.LastToastMessage;

            if (!string.IsNullOrEmpty(fallbackMsg))
            {
                EnsureFallbackToastGui();
                UpdateNativeHudMetrics();
                GUI.depth = -20;
                DrawFallbackToast(fallbackMsg);
            }
        }

    }
}
