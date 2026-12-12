using System;
using System.Collections.Generic;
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
    [BepInPlugin("local.silksong.collectiblemap", "丝之歌真实地形全收集地图", "2.0.0")]
    public partial class CollectibleMapPlugin : BaseUnityPlugin
    {
        public static CollectibleMapPlugin Instance { get; private set; }

        // --- Config: 01 总开关 ---
        private ConfigEntry<bool> _enableRealTerrain;
        private ConfigEntry<bool> _replaceQuickMap;
        private ConfigEntry<KeyboardShortcut> _toggleVanillaKey;
        private ConfigEntry<bool> _showMinimap;
        private ConfigEntry<KeyboardShortcut> _toggleMinimapKey;
        private ConfigEntry<bool> _autoRebuildOnUpdate;
        private ConfigEntry<bool> _manualRebuildNow;
        private ConfigEntry<MapResolutionScale> _mapResolutionScale;
        private ConfigEntry<bool> _showScenePreviews;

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

        // --- Config: 02 迷雾与透视（全开 = 上帝透视模式）---
        private ConfigEntry<bool> _revealAllTerrain;
        private ConfigEntry<bool> _showUnvisitedCollectibles;
        private ConfigEntry<bool> _ignoreZoneMapForCollectibles;
        private ConfigEntry<bool> _ignoreVanillaBenchPin;
        private ConfigEntry<bool> _showAllActs;
        private ConfigEntry<float> _unvisitedOutlineBrightness;

        // --- Config: 03 传送设置（全开 = 指哪传哪）---
        private ConfigEntry<bool> _allowBenchTeleport;
        private ConfigEntry<bool> _allowIconTeleport;
        private ConfigEntry<bool> _allowFreeTeleport;
        private ConfigEntry<float> _teleportInvulnSec;

        // --- Config: 04 收集物分类与图标 ---
        private ConfigEntry<bool> _showCore;
        private ConfigEntry<bool> _showRelic;
        private ConfigEntry<bool> _showFlea;
        private ConfigEntry<bool> _showRosary;
        private ConfigEntry<bool> _showShards;
        private ConfigEntry<bool> _useNativeIcons;
        private ConfigEntry<float> _iconSizePx;
        private ConfigEntry<bool> _showZoneLabels;

        // --- Config: 05 右上角小地图 ---
        private ConfigEntry<int> _minimapWidth;
        private ConfigEntry<int> _minimapHeight;
        private ConfigEntry<int> _minimapMarginX;
        private ConfigEntry<int> _minimapMarginY;
        private ConfigEntry<float> _minimapZoom;
        private ConfigEntry<float> _minimapOpacity;

        // --- Core subsystems ---
        private Harmony _harmony;
        private TerrainAssetStore _assets;
        private GameStateTracker _tracker;
        private TeleportService _teleport;
        private PreviewCaptureService _previews;
        private NativeMapCanvas _nativeCanvas;

        // --- Map open state & vanilla suppression ---
        private bool _anyInventoryOpen;
        private bool _fullMapOpen;
        private bool _quickMapOpen;
        private bool _viewVanillaTemp;
        private float _mapOpenedTime;
        private InventoryMapManager _activeInvMgr;
        private Camera _hiddenMapCamera;
        private readonly HashSet<Behaviour> _hiddenFullMapBehaviours = new HashSet<Behaviour>();
        private readonly HashSet<Renderer> _hiddenFullMapRenderers = new HashSet<Renderer>();
        private GameMap _activeQuickGameMap;
        private readonly HashSet<SpriteRenderer> _hiddenQuickRenderers = new HashSet<SpriteRenderer>();

        private static readonly FieldInfo InvMapCameraField = typeof(InventoryMapManager).GetField("mapCamera", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvGameMapField = typeof(InventoryMapManager).GetField("gameMap", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvWideMapField = typeof(InventoryMapManager).GetField("wideMap", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvSceneMapField = typeof(InventoryMapManager).GetField("sceneMap", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvGameMapParentField = typeof(InventoryMapManager).GetField("gameMapParent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvWideMapParentField = typeof(InventoryMapManager).GetField("wideMapParent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        // --- Interactive full map camera ---
        private float _camX;
        private float _camY;
        private float _zoom = 1.6f;
        private bool _dragging;
        private Vector2 _dragStartMouse;
        private Vector2 _lastMousePos;
        private bool _dragMoved;
        private bool _usingMouseCursor;
        private bool _pendingControlTeleport;
        private bool _hasHoveredPin;
        private MapPinTarget _hoveredPin;
        private RoomRecord _hoveredRoom;
        private float _hoveredWorldMx;
        private float _hoveredWorldMy;

        // --- Minimap smooth follow ---
        private float _miniCamX;
        private float _miniCamY;
        private bool _miniCamInit;

        // --- Periodic state refresh ---
        private float _nextRefreshTime;

        // --- Minimal fallback toast GUI resources (cold-start only, before HudCamera exists) ---
        private Texture2D _whiteTex;
        private Font _cnFont;
        private GUIStyle _toastStyle;
        private bool _guiReady;

        // --- Native Silksong HudCamera & Inventory/Border projection metrics ---
        private const float RefHudPpu720p = 41.327f; // 720 / (2 * 8.711) = Silksong's native 720p HudCamera PPU
        private float _uiScale = 1f;
        private float _hudPpu = RefHudPpu720p;
        private float _appliedFontScale = -1f;
        private Vector2 _prevDragMouse;
        private bool _mouseInit;
        private Rect _hudPixelRectGui = new Rect(0f, 0f, 1280f, 720f);
        private Rect _hud16x9RectGui = new Rect(0f, 0f, 1280f, 720f);
        private readonly List<Renderer> _cachedInvBorders = new List<Renderer>(4);
        private bool _invBordersScanned;

        private void Awake()
        {
            Instance = this;

            // 01 总开关
            _enableRealTerrain = Config.Bind("01 总开关", "启用真实地形地图替换", true, "开启后替换背包大地图为全拼接真实地形图，游戏内可随时按快捷键切回原版手绘地图。");
            _replaceQuickMap = Config.Bind("01 总开关", "同时替换地图预览（Quick Map）", true, "开启后按住地图预览键时也显示真实地形局部预览。");
            _toggleVanillaKey = Config.Bind("01 总开关", "切换原版/真实地图快捷键", new KeyboardShortcut(KeyCode.M), "打开地图时一键在真实地形图与原版手绘地图之间切换（手柄也可按 Y/MenuExtra）。");
            _showMinimap = Config.Bind("01 总开关", "启用右上角真实地形小地图", true, "探索时在屏幕右上角常驻显示跟随大黄蜂的真实地形小地图。");
            _toggleMinimapKey = Config.Bind("01 总开关", "开关右上角小地图快捷键", new KeyboardShortcut(KeyCode.F9), "游戏内一键显示/隐藏右上角小地图。");
            _autoRebuildOnUpdate = Config.Bind("01 总开关", "游戏更新时后台自动重建底包", true, "检测到游戏 catalog.hash 变化或底包缺失时，自动在后台使用内置纯 C# 引擎重新解包生成地形缓存并热重载（Windows / Proton / Linux 通用，无需外部脚本）。");
            _manualRebuildNow = Config.Bind("01 总开关", "立即重建地形底包（勾选触发）", false, "勾选后立即在后台重新扫描全部游戏场景生成地形底包并在完成后热重载，触发后会自动复位为关闭。");
            _mapResolutionScale = Config.Bind("01 总开关", "地图清晰度档位（分块纹理）", MapResolutionScale.Scale2x,
                "1x=轻量分块(单块<=4096px)；2x=高清分块(带1px墙边描边与尖刺，推荐)；3x=超清分块(最高细节)。切换后自动在后台重新生成并热重载。");

            // 02 迷雾与透视（宗旨：关闭=遵循原版探索，全开=全图上帝透视）
            _revealAllTerrain = Config.Bind("02 迷雾与透视", "全图亮显透视（无视迷雾）", false,
                "开启后全图房间全部 100% 亮显（同时无视地图与图钉限制）；关闭则仅已获图且去过的房间亮显，其余保留半透明轮廓。");
            _showUnvisitedCollectibles = Config.Bind("02 迷雾与透视", "未进房间也显示收集物", false,
                "开启后只要获得该区域地图，未走进的房间也提前显示收集物；关闭则必须实际进入过房间才显示（默认）。");
            _ignoreZoneMapForCollectibles = Config.Bind("02 迷雾与透视", "无视区域地图显示收集物", false,
                "开启后即使还没买该区域的地图，也会按房间探索设置显示收集物图标；关闭则未获得区域地图时不显示任何收集物（默认）。");
            _ignoreVanillaBenchPin = Config.Bind("02 迷雾与透视", "无视原版图钉显示全部长椅", false,
                "开启后无需购买原版长椅图钉、无需去过房间，直接显示全图全部长椅；关闭则严格遵循原版长椅图钉规则（默认）。");
            _showAllActs = Config.Bind("02 迷雾与透视", "无视幕数显示全阶段收集物", false,
                "开启后提前显示第 1/2/3 幕全部收集物；关闭则按当前剧情阶段自动过滤（默认）。");
            _unvisitedOutlineBrightness = Config.Bind("02 迷雾与透视", "未探索区域半透明轮廓亮度", 0.28f,
                new ConfigDescription("未进入或未获取地图的房间保留的半透明地形轮廓亮度（0=全黑，0.28=柔和轮廓，1=全亮）。", new AcceptableValueRange<float>(0f, 1f)));

            // 03 传送设置（宗旨：全开=长椅/收集物/任意空白处指哪传哪）
            _allowBenchTeleport = Config.Bind("03 传送设置", "允许传送到长椅", true,
                "开启后光标移到地图长椅图标上点击/按确认即可直接传送（默认开启）。");
            _allowIconTeleport = Config.Bind("03 传送设置", "允许传送到所有收集物图标", false,
                "开启后光标移到任意收集物图标（面具/丝轴/跳蚤/遗物/念珠等）上也可直接传送到其安全落脚点。");
            _allowFreeTeleport = Config.Bind("03 传送设置", "允许传送到地图任意位置", false,
                "终极作弊开关：开启后即使光标不在图标上，点击或按确认也可直接空降到地图任意房间坐标！");
            _teleportInvulnSec = Config.Bind("03 传送设置", "传送落地无敌保护（秒）", 2.5f,
                new ConfigDescription("传送落地后给予大黄蜂的临时无敌保护时长，防止落地撞刺。", new AcceptableValueRange<float>(0f, 5f)));

            // 04 收集物分类与图标
            _showCore = Config.Bind("04 收集物分类与外观", "显示核心成长", true, "面具碎片、灵丝轴碎片、工具、纹章、能力、苍白之油等。");
            _showRelic = Config.Bind("04 收集物分类与外观", "显示遗物与钥匙", true, "骨卷、圣咏滚筒、徽记、钥匙、纪念品等。");
            _showFlea = Config.Bind("04 收集物分类与外观", "显示走失的跳蚤", true, "尚未解救的走失跳蚤。");
            _showRosary = Config.Bind("04 收集物分类与外观", "显示一次性念珠", true, "悬挂念珠串、念珠堆与一次性地面念珠。");
            _showShards = Config.Bind("04 收集物分类与外观", "显示一次性甲壳碎片", true, "甲壳碎片化石、矿石及地面碎片包。");
            _useNativeIcons = Config.Bind("04 收集物分类与外观", "使用游戏原生图标", true, "从游戏内存实时提取原版物品/念珠/碎片/跳蚤/长椅图标。");
            _showScenePreviews = Config.Bind("04 收集物分类与外观", "悬停显示进房实景抓拍", true, "进入房间时在后台无感离屏抓拍长椅与收集物的真实游戏画面，悬停时展示实景；未踏入的房间自动显示高清道具外观。");
            _iconSizePx = Config.Bind("04 收集物分类与外观", "大地图图标尺寸（像素）", 22f, new ConfigDescription("大地图上图标的基础显示尺寸。", new AcceptableValueRange<float>(12f, 44f)));
            _showZoneLabels = Config.Bind("04 收集物分类与外观", "显示区域中英名称", true, "在真实地形大地图上叠加显示区域中英文名称。");

            // 05 右上角小地图
            _minimapWidth = Config.Bind("05 右上角小地图", "小地图宽度", 280, new ConfigDescription("右上角小地图像素宽度。", new AcceptableValueRange<int>(140, 560)));
            _minimapHeight = Config.Bind("05 右上角小地图", "小地图高度", 196, new ConfigDescription("右上角小地图像素高度。", new AcceptableValueRange<int>(100, 420)));
            _minimapMarginX = Config.Bind("05 右上角小地图", "右边距", 22, new ConfigDescription("距屏幕右侧边距（像素）。", new AcceptableValueRange<int>(0, 300)));
            _minimapMarginY = Config.Bind("05 右上角小地图", "上边距", 22, new ConfigDescription("距屏幕顶部边距（像素）。", new AcceptableValueRange<int>(0, 300)));
            _minimapZoom = Config.Bind("05 右上角小地图", "小地图缩放倍率", 2.1f, new ConfigDescription("小地图每个地形格对应的屏幕像素倍率。", new AcceptableValueRange<float>(0.8f, 5.0f)));
            _minimapOpacity = Config.Bind("05 右上角小地图", "小地图透明度", 0.88f, new ConfigDescription("小地图整体不透明度。", new AcceptableValueRange<float>(0.25f, 1.0f)));

            Config.SettingChanged += (_, __) => { _nextRefreshTime = 0f; };
            _manualRebuildNow.SettingChanged += (_, __) =>
            {
                if (_manualRebuildNow.Value)
                {
                    _manualRebuildNow.Value = false;
                    StartBackgroundRebuild("手动触发");
                }
            };
            _mapResolutionScale.SettingChanged += (_, __) =>
            {
                if (_rebuildRunning)
                {
                    _rebuildQueuedAgain = true;
                    Logger.LogInfo($"[真实地形地图] 清晰度已切换为 {(int)_mapResolutionScale.Value}x，将在当前重建完成后自动重新生成。");
                }
                else if (_assets != null && _assets.IsLoaded && _assets.LoadedScale != (int)_mapResolutionScale.Value)
                {
                    StartBackgroundRebuild($"清晰度切换为 {(int)_mapResolutionScale.Value}x");
                }
            };

            // Load runtime terrain pack
            _pluginDir = Path.GetDirectoryName(Info.Location) ?? "";
            _dataDir = Path.Combine(_pluginDir, "data");
            _streamingAssetsPath = Application.streamingAssetsPath;
            _assets = new TerrainAssetStore();
            _previews = new PreviewCaptureService(this, _dataDir, Logger);
            _cnFont = ResolveWorkingChineseFont();
            _hasVerifiedCnFont = (_cnFont != null);
            _nativeCanvas = new NativeMapCanvas(_cnFont);

            if (_assets.Load(_dataDir, Logger))
            {
                _tracker = new GameStateTracker(_assets, Logger);
                _nativeCanvas.NotifyAssetsReloaded();
                _camX = _assets.Index.ImgW * 0.35f;
                _camY = _assets.Index.ImgH * 0.5f;

                if (_assets.CatalogHashMismatch && _autoRebuildOnUpdate.Value)
                {
                    StartBackgroundRebuild("检测到游戏资源版本变化");
                }
                else if (_assets.SchemaMismatch)
                {
                    StartBackgroundRebuild($"升级地形底包格式至 v{TerrainCacheBuilder.CurrentSchemaVersion}");
                }
                else if (_assets.LoadedScale != (int)_mapResolutionScale.Value)
                {
                    StartBackgroundRebuild($"升级地形清晰度至 {(int)_mapResolutionScale.Value}x");
                }
            }
            else
            {
                StartBackgroundRebuild("未找到地形底包，自动首次生成");
            }

            _teleport = new TeleportService(this, Logger);

            _harmony = new Harmony("local.silksong.collectiblemap.realterrain");
            PatchGameMapHooks();

            SceneManager.sceneLoaded += OnSceneLoaded;

            Logger.LogInfo("[丝之歌真实地形全收集地图 v2.0] 初始化完成。大地图按 M/Y 切换原版，小地图按 F9 开关，F1 打开中文配置。");
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _nextRefreshTime = 0f;
            _miniCamInit = false;
            _previews?.OnRoomEntered(scene.name, _assets, _showScenePreviews.Value);
        }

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

        private void CenterCameraOnHero(bool keepZoom, float defaultZoom = 1.6f)
        {
            if (_tracker != null && _tracker.TryGetHeroMapPos(out float hx, out float hy, out _))
            {
                _camX = hx;
                _camY = hy;
            }
            if (!keepZoom) _zoom = defaultZoom;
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
                _showAllActs.Value,
                _useNativeIcons.Value,
                _showCore.Value,
                _showRelic.Value,
                _showFlea.Value,
                _showRosary.Value,
                _showShards.Value,
                _unvisitedOutlineBrightness.Value);
        }

        private void Update()
        {
            if (_rebuildCompletedPending)
            {
                _rebuildCompletedPending = false;
                HandleBackgroundRebuildCompleted();
            }

            if (_assets == null || !_assets.IsLoaded || _tracker == null) return;

            // Self-heal map & inventory open flags if game closed menu via non-hooked path (teleport/cutscene/death)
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
            if (_toggleMinimapKey.Value.IsDown())
            {
                _showMinimap.Value = !_showMinimap.Value;
                _teleport.ShowToast(_showMinimap.Value ? "右上角真实地形小地图：已开启" : "右上角真实地形小地图：已隐藏", 1.8f);
            }

            // Toggle vanilla vs real terrain when any map is open
            if (_fullMapOpen || _quickMapOpen)
            {
                bool togglePressed = _toggleVanillaKey.Value.IsDown();
                var actions = InputHandler.Instance?.inputActions;
                if (!togglePressed && actions != null && actions.MenuExtra.WasPressed && (Time.unscaledTime - _mapOpenedTime > 0.25f))
                    togglePressed = true;

                if (togglePressed)
                {
                    _viewVanillaTemp = !_viewVanillaTemp;
                    SyncVanillaSuppression();
                    _teleport.ShowToast(_viewVanillaTemp ? "已切换为：原版手绘地图" : "已切换为：真实地形全图", 1.6f);
                }
            }

            // Periodic live state refresh (fast when map/minimap active)
            bool needRefresh = _fullMapOpen || _quickMapOpen || (_showMinimap.Value && IsGameplayForMinimap());
            if (needRefresh && Time.unscaledTime >= _nextRefreshTime)
            {
                RefreshGameStateNow();
                _nextRefreshTime = Time.unscaledTime + (_fullMapOpen ? 0.35f : 0.65f);
            }

            // Full Map controller + keyboard navigation
            if (IsShowingFullRealMap())
            {
                SyncVanillaSuppression();
                HandleFullMapControls();
            }
            else
            {
                _pendingControlTeleport = false;
            }

            // Proximity real-scene snapshot capture & smooth minimap follow
            if (IsGameplayForMinimap() && HeroController.instance != null)
            {
                var hp = HeroController.instance.transform.position;
                _previews?.PollNearbyCaptures(SceneManager.GetActiveScene().name, new Vector2(hp.x, hp.y), _assets, _showScenePreviews.Value);
            }

            if (_showMinimap.Value && IsGameplayForMinimap() && _tracker.TryGetHeroMapPos(out float hx, out float hy, out _))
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

        private bool IsShowingFullRealMap() =>
            _fullMapOpen && _enableRealTerrain.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded;

        private bool IsShowingQuickRealMap() =>
            _quickMapOpen && !_fullMapOpen && _enableRealTerrain.Value && _replaceQuickMap.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded;

        private bool IsGameplayForMinimap()
        {
            if (_anyInventoryOpen || _fullMapOpen || _quickMapOpen || _teleport.IsTeleporting) return false;
            var gm = GameManager.instance;
            var hc = HeroController.instance;
            if (gm == null || hc == null) return false;
            if (gm.IsGamePaused() || gm.IsInSceneTransition || !gm.IsGameplayScene()) return false;
            bool sittingAtBench = PlayerData.instance != null && PlayerData.instance.atBench;
            if (hc.controlReqlinquished && !sittingAtBench) return false;
            return true;
        }

        private void LateUpdate()
        {
            if (_nativeCanvas == null) return;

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
            string toastMsg = (_rebuildRunning && !string.IsNullOrEmpty(_rebuildProgressText))
                ? _rebuildProgressText
                : (!string.IsNullOrEmpty(_teleport?.LastToastMessage) && Time.unscaledTime < _teleport.ToastExpireTime
                    ? _teleport.LastToastMessage
                    : null);

            if (_assets == null || !_assets.IsLoaded || _tracker == null || hudCam == null)
            {
                _nativeCanvas.HideAll();
                if (hudCam != null && !string.IsNullOrEmpty(toastMsg))
                    _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, false, null, toastMsg);
                return;
            }

            if (IsShowingFullRealMap())
            {
                Rect borderRect = GetNativeInventoryBorderRect();
                HandleFullMapMousePanAndZoom(borderRect, out Vector2 cursorLocalGui, out bool clickedOnMap);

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
                    Zoom = _zoom,
                    IconSizePx = _iconSizePx.Value,
                    ShowZoneLabels = _showZoneLabels.Value,
                    UsingMouseCursor = _usingMouseCursor,
                    CursorLocalGui = cursorLocalGui,
                    AllowBenchTp = _allowBenchTeleport.Value,
                    AllowIconTp = _allowIconTeleport.Value,
                    AllowFreeTp = _allowFreeTeleport.Value,
                    RevealAllTerrain = _revealAllTerrain.Value,
                    ShowUnvisitedCollectibles = _showUnvisitedCollectibles.Value,
                    ShowScenePreviews = _showScenePreviews.Value,
                    OnCenterHero = () => CenterCameraOnHero(keepZoom: true),
                    OnCycleReveal = CycleRevealMode,
                    OnCycleTeleport = CycleTeleportMode,
                    OnSwitchVanilla = () =>
                    {
                        _viewVanillaTemp = true;
                        SyncVanillaSuppression();
                    },
                };

                _nativeCanvas.RenderFullMap(in renderParams, out FullMapFrameResult frameRes);
                _hasHoveredPin = frameRes.HasHoveredPin;
                _hoveredPin = frameRes.HoveredPin;
                _hoveredRoom = frameRes.HoveredRoom;
                _hoveredWorldMx = frameRes.HoveredWorldMx;
                _hoveredWorldMy = frameRes.HoveredWorldMy;

                // Evaluate teleport on the EXACT same frame after hover hit-testing (zero 1-frame staleness!)
                bool wantTp = _pendingControlTeleport || (clickedOnMap && !frameRes.BottomHudConsumedClick);
                _pendingControlTeleport = false;
                if (wantTp && (_hasHoveredPin || (_allowFreeTeleport.Value && _hoveredRoom != null)) && (Time.unscaledTime - _mapOpenedTime > 0.25f))
                {
                    TryTriggerHoveredTeleport();
                }

                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, false, null, toastMsg);
            }
            else if (IsShowingQuickRealMap())
            {
                _nativeCanvas.RenderQuickMap(
                    hudCam,
                    _hudPpu,
                    _uiScale,
                    _hud16x9RectGui,
                    _assets,
                    _tracker,
                    _camX,
                    _camY);
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, false, null, toastMsg);
            }
            else if ((_fullMapOpen || _quickMapOpen) && _enableRealTerrain.Value && _viewVanillaTemp)
            {
                _nativeCanvas.HideAll();
                _nativeCanvas.RenderVanillaReturnAndToast(
                    hudCam,
                    _hudPpu,
                    _uiScale,
                    showReturnBtn: true,
                    onReturnReal: () =>
                    {
                        _viewVanillaTemp = false;
                        SyncVanillaSuppression();
                    },
                    toastMsg: toastMsg);
            }
            else if (_showMinimap.Value && IsGameplayForMinimap() && _miniCamInit)
            {
                _nativeCanvas.RenderMinimap(
                    hudCam,
                    _hudPpu,
                    _uiScale,
                    _assets,
                    _tracker,
                    _miniCamX,
                    _miniCamY,
                    _minimapWidth.Value,
                    _minimapHeight.Value,
                    _minimapMarginX.Value,
                    _minimapMarginY.Value,
                    _minimapZoom.Value,
                    _minimapOpacity.Value);
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, false, null, toastMsg);
            }
            else
            {
                _nativeCanvas.HideAll();
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, false, null, toastMsg);
            }
        }

        private void OnGUI()
        {
            // Minimal fallback toast ONLY during cold-start rebuild before HudCamera is alive
            if (_rebuildRunning && !string.IsNullOrEmpty(_rebuildProgressText) &&
                (GameCameras.instance == null || GameCameras.instance.hudCamera == null))
            {
                EnsureFallbackToastGui();
                UpdateNativeHudMetrics();
                GUI.depth = -20;
                DrawFallbackToast(_rebuildProgressText);
            }
        }

        private void StartBackgroundRebuild(string reason)
        {
            if (_rebuildRunning)
            {
                _rebuildQueuedAgain = true;
                Logger.LogInfo("[真实地形地图] 后台底包重建已在运行中，已排队将在完成后重跑。");
                return;
            }

            string saPath = _streamingAssetsPath;
            string dDir = _dataDir;
            if (string.IsNullOrEmpty(saPath) || string.IsNullOrEmpty(dDir))
            {
                Logger.LogWarning("[真实地形地图] 无法启动后台重建：路径未初始化。");
                return;
            }

            int targetScale = _mapResolutionScale != null ? (int)_mapResolutionScale.Value : 2;
            _rebuildQueuedAgain = false;
            _rebuildRunning = true;
            _rebuildProgressText = $"[真实地形地图] {reason}，正在后台生成 {targetScale}x 地形底包...";
            Logger.LogInfo($"[真实地形地图] {reason}，启动内置纯 C# 后台重建线程 (scale={targetScale}x)...");

            _rebuildCts?.Dispose();
            _rebuildCts = new CancellationTokenSource();
            var ct = _rebuildCts.Token;

            var thread = new Thread(() =>
            {
                var res = TerrainCacheBuilder.Build(
                    saPath,
                    dDir,
                    prog => _rebuildProgressText = $"[真实地形地图] 后台重建底包：{prog}",
                    msg => Logger.LogInfo(msg),
                    tileScale: targetScale,
                    cancellationToken: ct);
                _lastRebuildResult = res;
                _rebuildRunning = false;
                _rebuildCompletedPending = true;
            })
            {
                IsBackground = true,
                Name = "SilksongTerrainRebuild"
            };
            thread.Start();
        }

        private void HandleBackgroundRebuildCompleted()
        {
            _rebuildProgressText = null;
            var res = _lastRebuildResult;
            if (!res.Success)
            {
                Logger.LogError($"[真实地形地图] 后台底包重建失败: {res.Error}");
                _teleport?.ShowToast("地形底包重建失败，请查看 BepInEx 日志", 4.0f);
            }
            else
            {
                bool wasLoaded = _assets != null && _assets.IsLoaded;
                if (_assets != null && _assets.Load(_dataDir, Logger))
                {
                    _tracker?.Dispose();
                    _tracker = new GameStateTracker(_assets, Logger);
                    _nativeCanvas?.NotifyAssetsReloaded();
                    if (!wasLoaded)
                    {
                        _camX = _assets.Index.ImgW * 0.35f;
                        _camY = _assets.Index.ImgH * 0.5f;
                    }
                    _nextRefreshTime = 0f;
                    _miniCamInit = false;
                    if (_fullMapOpen || _quickMapOpen)
                        RefreshGameStateNow();

                    string msg = $"地形底包已重建并热重载 ({_assets.LoadedScale}x)：{res.RoomCount} 房 / {res.ItemCount} 收集物 ({res.ElapsedSeconds:F1}s)";
                    Logger.LogInfo("[真实地形地图] " + msg);
                    _teleport?.ShowToast(msg, 4.5f);
                }
                else
                {
                    Logger.LogError("[真实地形地图] 底包已写入但热重载失败！");
                }
            }

            if (_rebuildQueuedAgain)
            {
                _rebuildQueuedAgain = false;
                StartBackgroundRebuild($"应用排队的新清晰度 {(int)_mapResolutionScale.Value}x");
            }
        }
    }
}
