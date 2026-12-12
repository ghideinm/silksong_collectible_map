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

        // --- Pure-C# background terrain rebuild state ---
        private string _pluginDir;
        private string _dataDir;
        private string _streamingAssetsPath;
        private volatile bool _rebuildRunning;
        private volatile bool _rebuildCompletedPending;
        private volatile string _rebuildProgressText;
        private TerrainCacheBuilder.BuildResult _lastRebuildResult;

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

        // --- Map open state & vanilla suppression ---
        private bool _anyInventoryOpen;
        private bool _fullMapOpen;
        private bool _quickMapOpen;
        private bool _viewVanillaTemp;
        private float _mapOpenedTime;
        private InventoryMapManager _activeInvMgr;
        private Camera _hiddenMapCamera;
        private readonly List<Behaviour> _hiddenFullMapBehaviours = new List<Behaviour>();
        private readonly List<Renderer> _hiddenFullMapRenderers = new List<Renderer>();
        private GameMap _activeQuickGameMap;
        private readonly List<SpriteRenderer> _hiddenQuickRenderers = new List<SpriteRenderer>();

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
        private float _lastMouseMoveTime;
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

        // --- GUI Resources ---
        private Texture2D _whiteTex;
        private Font _cnFont;
        private GUIStyle _lblStyle;
        private GUIStyle _lblBoldStyle;
        private GUIStyle _zoneZhStyle;
        private GUIStyle _zoneEnStyle;
        private GUIStyle _panelTagStyle;
        private GUIStyle _hudBtnStyle;
        private GUIStyle _hudTextStyle;
        private GUIStyle _hudTextCenterStyle;
        private GUIStyle _toastStyle;
        private GUIStyle _miniCaptionStyle;
        private bool _guiReady;

        // --- Native Silksong HudCamera & Inventory/Border projection metrics ---
        private const float RefHudPpu720p = 41.327f; // 720 / (2 * 8.711) = Silksong's native 720p HudCamera PPU
        private float _uiScale = 1f;
        private float _appliedFontScale = -1f;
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

            // 02 迷雾与透视（宗旨：关闭=遵循原版探索，全开=全图上帝透视）
            _revealAllTerrain = Config.Bind("02 迷雾与透视", "全图亮显透视（无视迷雾）", false,
                "开启后全图 606 个房间全部 100% 亮显（同时无视地图与图钉限制）；关闭则仅已获图且去过的房间亮显，其余保留半透明轮廓。");
            _showUnvisitedCollectibles = Config.Bind("02 迷雾与透视", "未进房间也显示收集物", false,
                "开启后只要获得该区域地图，未走进的房间也提前显示收集物；关闭则必须实际进入过房间才显示（默认）。");
            _ignoreZoneMapForCollectibles = Config.Bind("02 迷雾与透视", "无视区域地图显示收集物", false,
                "开启后即使还没买该区域的地图，也会直接显示其收集物图标；关闭则未获得区域地图时不显示任何收集物（默认）。");
            _ignoreVanillaBenchPin = Config.Bind("02 迷雾与透视", "无视原版图钉显示全部长椅", false,
                "开启后无需购买原版长椅图钉、无需去过房间，直接显示全图全部 92 张长椅；关闭则严格遵循原版长椅图钉规则（默认）。");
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
            _iconSizePx = Config.Bind("04 收集物分类与外观", "大地图图标尺寸（像素）", 22f, new ConfigDescription("大地图上图标的基础显示尺寸。", new AcceptableValueRange<float>(12f, 44f)));
            _showZoneLabels = Config.Bind("04 收集物分类与外观", "显示区域中英名称", true, "在真实地形大地图上叠加显示区域中英文名称。");

            // 05 右上角小地图
            _minimapWidth = Config.Bind("05 右上角小地图", "小地图宽度", 280, new ConfigDescription("右上角小地图像素宽度。", new AcceptableValueRange<int>(140, 560)));
            _minimapHeight = Config.Bind("05 右上角小地图", "小地图高度", 196, new ConfigDescription("右上角小地图像素高度。", new AcceptableValueRange<int>(100, 420)));
            _minimapMarginX = Config.Bind("05 右上角小地图", "右边距", 22, new ConfigDescription("距屏幕右侧边距（像素）。", new AcceptableValueRange<int>(0, 300)));
            _minimapMarginY = Config.Bind("05 右上角小地图", "上边距", 22, new ConfigDescription("距屏幕顶部边距（像素）。", new AcceptableValueRange<int>(0, 300)));
            _minimapZoom = Config.Bind("05 右上角小地图", "小地图缩放倍率", 2.1f, new ConfigDescription("小地图每个地形格对应的屏幕像素倍率。", new AcceptableValueRange<float>(0.8f, 5.0f)));
            _minimapOpacity = Config.Bind("05 右上角小地图", "小地图透明度", 0.88f, new ConfigDescription("小地图整体不透明度。", new AcceptableValueRange<float>(0.25f, 1.0f)));

            Config.SettingChanged += (_, __) =>
            {
                _nextRefreshTime = 0f;
                if (_manualRebuildNow != null && _manualRebuildNow.Value)
                {
                    _manualRebuildNow.Value = false;
                    StartBackgroundRebuild("手动触发");
                }
            };

            // Load runtime terrain pack
            _pluginDir = Path.GetDirectoryName(Info.Location) ?? "";
            _dataDir = Path.Combine(_pluginDir, "data");
            _streamingAssetsPath = Application.streamingAssetsPath;
            _assets = new TerrainAssetStore();
            if (_assets.Load(_dataDir, Logger))
            {
                _tracker = new GameStateTracker(_assets, Logger);
                _camX = _assets.Index.ImgW * 0.35f;
                _camY = _assets.Index.ImgH * 0.5f;

                if (_assets.CatalogHashMismatch && _autoRebuildOnUpdate.Value)
                {
                    StartBackgroundRebuild("检测到游戏资源版本变化");
                }
            }
            else
            {
                // Missing data pack: automatically build in-place via pure C# AssetsTools.NET!
                StartBackgroundRebuild("未找到地形底包，自动首次生成");
            }

            _teleport = new TeleportService(this, Logger);

            // Install Harmony patches for Full Map & Quick Map hooks
            _harmony = new Harmony("local.silksong.collectiblemap.realterrain");
            PatchGameMapHooks();

            SceneManager.sceneLoaded += (_, __) =>
            {
                _nextRefreshTime = 0f;
                _miniCamInit = false;
            };

            Logger.LogInfo("[丝之歌真实地形全收集地图 v2.0] 初始化完成。大地图按 M/Y 切换原版，小地图按 F9 开关，F1 打开中文配置。");
        }

        private void OnDestroy()
        {
            RestoreVanillaVisuals();
            _harmony?.UnpatchSelf();
            _tracker?.Dispose();
            _tracker = null;
            _assets?.Dispose();
            if (_whiteTex != null) Destroy(_whiteTex);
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

            // Self-heal map open flags if game closed menu via non-hooked path
            if (_fullMapOpen && (_activeInvMgr == null || !_activeInvMgr.isActiveAndEnabled || !_activeInvMgr.gameObject.activeInHierarchy))
            {
                OnFullMapClosed(_activeInvMgr);
            }
            if (_quickMapOpen && (_activeQuickGameMap == null || !_activeQuickGameMap.gameObject.activeInHierarchy || (GameManager.instance != null && GameManager.instance.IsGamePaused())))
            {
                OnQuickMapClosed();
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

            // Smooth minimap follow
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

        private void OnGUI()
        {
            if (_assets == null || !_assets.IsLoaded || _tracker == null)
            {
                if (_rebuildRunning && !string.IsNullOrEmpty(_rebuildProgressText))
                {
                    EnsureGuiStyles();
                    UpdateNativeHudMetrics();
                    GUI.depth = -20;
                    DrawToast(_rebuildProgressText);
                }
                return;
            }
            EnsureGuiStyles();
            UpdateNativeHudMetrics();

            GUI.depth = -20;

            if (IsShowingFullRealMap())
            {
                DrawFullRealMap();
            }
            else if (IsShowingQuickRealMap())
            {
                DrawQuickRealMap();
            }
            else if ((_fullMapOpen || _quickMapOpen) && _enableRealTerrain.Value && _viewVanillaTemp)
            {
                float s = _uiScale;
                float bw = 160f * s, bh = 32f * s;
                Rect backBtn = new Rect(_hudPixelRectGui.xMax - bw - 18f * s, _hudPixelRectGui.yMax - bh - 12f * s, bw, bh);
                if (GUI.Button(backBtn, "切回真实地形 [M/Y]", _hudBtnStyle))
                {
                    _viewVanillaTemp = false;
                    SyncVanillaSuppression();
                }
            }
            else if (_showMinimap.Value && IsGameplayForMinimap())
            {
                DrawCornerMinimap();
            }

            // Toast notification banner (top-center)
            if (_rebuildRunning && !string.IsNullOrEmpty(_rebuildProgressText))
            {
                DrawToast(_rebuildProgressText);
            }
            else if (!string.IsNullOrEmpty(_teleport.LastToastMessage) && Time.unscaledTime < _teleport.ToastExpireTime)
            {
                DrawToast(_teleport.LastToastMessage);
            }
        }

        private void StartBackgroundRebuild(string reason)
        {
            if (_rebuildRunning)
            {
                Logger.LogInfo("[真实地形地图] 后台底包重建已在运行中，跳过重复启动。");
                return;
            }

            string saPath = _streamingAssetsPath;
            string pDir = _pluginDir;
            string dDir = _dataDir;
            if (string.IsNullOrEmpty(saPath) || string.IsNullOrEmpty(dDir))
            {
                Logger.LogWarning("[真实地形地图] 无法启动后台重建：路径未初始化。");
                return;
            }

            _rebuildRunning = true;
            _rebuildProgressText = $"[真实地形地图] {reason}，正在后台重建底包...";
            Logger.LogInfo($"[真实地形地图] {reason}，启动内置纯 C# 后台重建线程...");

            var thread = new Thread(() =>
            {
                var res = TerrainCacheBuilder.Build(
                    saPath,
                    pDir,
                    dDir,
                    prog => _rebuildProgressText = $"[真实地形地图] 后台重建底包：{prog}",
                    msg => Logger.LogInfo(msg));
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
                return;
            }

            bool wasLoaded = _assets != null && _assets.IsLoaded;
            if (_assets != null && _assets.Load(_dataDir, Logger))
            {
                _tracker?.Dispose();
                _tracker = new GameStateTracker(_assets, Logger);
                if (!wasLoaded)
                {
                    _camX = _assets.Index.ImgW * 0.35f;
                    _camY = _assets.Index.ImgH * 0.5f;
                }
                _nextRefreshTime = 0f;
                _miniCamInit = false;
                if (_fullMapOpen || _quickMapOpen)
                    RefreshGameStateNow();

                string msg = $"地形底包已重建并热重载：{res.RoomCount} 房 / {res.ItemCount} 收集物 ({res.ElapsedSeconds:F1}s)";
                Logger.LogInfo("[真实地形地图] " + msg);
                _teleport?.ShowToast(msg, 4.5f);
            }
            else
            {
                Logger.LogError("[真实地形地图] 底包已写入但热重载失败！");
            }
        }
    }
}
