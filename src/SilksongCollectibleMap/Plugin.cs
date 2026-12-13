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

        private static void TryMigrateLegacyConfig()
        {
            try
            {
                string configDir = Paths.ConfigPath;
                if (string.IsNullOrEmpty(configDir) || !Directory.Exists(configDir))
                    return;

                string legacyPath = Path.Combine(configDir, LegacyPluginGuid + ".cfg");
                string currentPath = Path.Combine(configDir, MyPluginInfo.PLUGIN_GUID + ".cfg");
                if (File.Exists(legacyPath) && !File.Exists(currentPath))
                {
                    File.Copy(legacyPath, currentPath, overwrite: false);
                }
            }
            catch
            {
                // Best-effort migration only; never block plugin startup.
            }
        }

        public static CollectibleMapPlugin Instance { get; private set; }

        // --- 01. General & Language ---
        private ConfigEntry<UiLanguageMode> _uiLanguage;
        private ConfigEntry<UiLanguageMode> _f1ConfigLanguage;
        private ConfigEntry<bool> _enableRealTerrain;
        private ConfigEntry<bool> _replaceQuickMap;
        private ConfigEntry<bool> _showMinimap;
        private ConfigEntry<KeyboardShortcut> _toggleVanillaKey;
        private ConfigEntry<KeyboardShortcut> _toggleMinimapKey;
        private ConfigEntry<bool> _rememberMapCamera;
        private ConfigEntry<bool> _showBottomHud;

        // --- 02. Fog, Reveal & Discovery ---
        private ConfigEntry<bool> _revealAllTerrain;
        private ConfigEntry<bool> _showUnvisitedCollectibles;
        private ConfigEntry<bool> _ignoreZoneMapForCollectibles;
        private ConfigEntry<bool> _ignoreVanillaBenchPin;
        private ConfigEntry<bool> _showAllActs;
        private ConfigEntry<bool> _showCollectedItems;
        private ConfigEntry<bool> _highlightUnexploredExits;
        private ConfigEntry<bool> _showRoomConnectors;
        private ConfigEntry<bool> _showTechnicalSceneIds;
        private ConfigEntry<float> _unvisitedOutlineBrightness;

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

        // --- Map open state & vanilla suppression ---
        private bool _anyInventoryOpen;
        private bool _fullMapOpen;
        private bool _quickMapOpen;
        private bool _viewVanillaTemp;
        private float _mapOpenedTime;
        private float _zoomInSuppressUntil;
        private float _zoomOutFadeEndTime;
        private const float ZoomOutFadeDuration = 0.22f;
        private bool _hasSavedCamera;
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
        private bool _pendingControlTeleport;
        private bool _pendingControlWaypoint;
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

        private ConfigEntry<T> BindOpt<T>(
            string section,
            string catZh,
            string key,
            T defaultValue,
            int order,
            string nameEn,
            string nameZh,
            string descEn,
            string descZh,
            AcceptableValueBase range = null,
            bool isAdvanced = false)
        {
            var attrs = new ConfigurationManagerAttributes
            {
                Order = order,
                Category = section,
                DispName = nameEn,
                Description = descEn,
                IsAdvanced = isAdvanced ? (bool?)true : null,
            };
            var desc = new ConfigDescription(descEn, range, attrs);
            var entry = Config.Bind(section, key, defaultValue, desc);
            _configMetas.Add(new LocalizedConfigMeta
            {
                Entry = entry,
                Attrs = attrs,
                CatEn = section,
                CatZh = catZh,
                NameEn = nameEn,
                NameZh = nameZh,
                DescEn = descEn,
                DescZh = descZh,
            });
            return entry;
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void Awake()
        {
            Instance = this;
            GameReflection.ValidateAndLog(Logger);

            // =========================================================================
            // 01. General & Language
            // =========================================================================
            const string S1 = "01. General & Language";
            const string S1Z = "01. 常规与语言";
            _uiLanguage = BindOpt(S1, S1Z, "UiLanguage", UiLanguageMode.Auto, 100,
                "Map UI Language", "地图界面语言",
                "Language for in-game map labels, hover cards, buttons, and toasts (Auto follows game/system language).",
                "游戏内地图区域名、悬停卡片、按钮与提示条语言（Auto 自动跟随游戏/系统语言；使用游戏内置中文字体）。");
            _f1ConfigLanguage = BindOpt(S1, S1Z, "F1ConfigLanguage", UiLanguageMode.Auto, 95,
                "F1 Menu Language", "F1 配置面板语言",
                "Independent language for this F1 config window (set English when using English ConfigurationManager in Linux Steam containers).",
                "独立控制本 F1 配置面板的显示语言（Linux/Steam 容器下若使用原版英文 F1 面板，可单独设为 English 避免方块，不影响地图中文）。");
            _enableRealTerrain = BindOpt(S1, S1Z, "EnableRealTerrainMap", true, 90,
                "Enable Real-Terrain Full Map", "启用真实地形大地图",
                "Use stitched real terrain when zoomed into the Full Map (keeps vanilla Wide Map overview when zoomed out).",
                "放大进入详细地图时使用拼接真实地形（缩小时保留原版区域方块总览）。");
            _replaceQuickMap = BindOpt(S1, S1Z, "ReplaceQuickMap", true, 80,
                "Replace Quick Map", "替换快捷预览地图",
                "Replace the hold-to-view Quick Map overlay with the real-terrain view.",
                "按住地图预览键时同样显示真实地形局部预览。");
            _showMinimap = BindOpt(S1, S1Z, "ShowCornerMinimap", true, 70,
                "Enable Corner Minimap", "启用角落实时小地图",
                "Display a live real-terrain minimap following Hornet during exploration.",
                "探索时在屏幕角落常驻显示跟随大黄蜂的真实地形小地图。");
            _toggleVanillaKey = BindOpt(S1, S1Z, "ToggleVanillaMapKey", new KeyboardShortcut(KeyCode.M), 60,
                "Toggle Vanilla / Real Map Key", "切换原版/真实地图热键",
                "Hotkey to swap between real-terrain and vanilla hand-drawn map while zoomed in (or MenuExtra / Y).",
                "详细地图界面一键切换真实地形与原版手绘地图（手柄也可按 Y / MenuExtra）。");
            _toggleMinimapKey = BindOpt(S1, S1Z, "ToggleMinimapKey", new KeyboardShortcut(KeyCode.F9), 50,
                "Toggle Minimap Key", "开关小地图热键",
                "Hotkey to quickly show or hide the corner minimap during gameplay.",
                "游戏内一键显示或隐藏角落小地图。");
            _rememberMapCamera = BindOpt(S1, S1Z, "RememberMapCamera", false, 40,
                "Remember Map Camera Position", "记忆大地图视角与缩放",
                "Keep your previous pan & zoom when reopening the Full Map instead of recentering on Hornet.",
                "重开大地图时保留上次拖拽与缩放位置；关闭则每次居中大黄蜂。");
            _showBottomHud = BindOpt(S1, S1Z, "ShowBottomHud", true, 30,
                "Show Bottom HUD Bar", "显示底部状态与快捷栏",
                "Display compact remaining counts and quick toggle buttons beneath the Full Map frame.",
                "在大地图下方显示图标化未拾取计数与快捷切换按钮。");

            // =========================================================================
            // 02. Fog, Reveal & Discovery
            // =========================================================================
            const string S2 = "02. Fog, Reveal & Discovery";
            const string S2Z = "02. 迷雾与探索显示";
            _revealAllTerrain = BindOpt(S2, S2Z, "RevealAllTerrain", false, 100,
                "Reveal All Terrain (Ignore Fog)", "全图亮显透视（无视迷雾）",
                "Light up all rooms 100% regardless of map ownership or exploration progress.",
                "全图所有房间 100% 亮显（同时无视区域地图与图钉限制）。");
            _showUnvisitedCollectibles = BindOpt(S2, S2Z, "ShowUnvisitedCollectibles", false, 90,
                "Show Unvisited Room Collectibles", "未进房间也显示收集物",
                "Reveal collectible pins for every room inside zones whose map you own, even before entering the room.",
                "只要拥有该区域地图，未走进的房间也提前显示收集物；关闭则需踏入过房间才显示。");
            _ignoreZoneMapForCollectibles = BindOpt(S2, S2Z, "IgnoreZoneMapForCollectibles", false, 80,
                "Ignore Zone Map Requirement", "无视区域地图显示收集物",
                "Allow collectible pins to appear before purchasing that zone's map (still follows visited-room rule).",
                "即使未购买该区域地图也按进房规则显示收集物。");
            _ignoreVanillaBenchPin = BindOpt(S2, S2Z, "IgnoreVanillaBenchPin", false, 70,
                "Ignore Vanilla Bench Pin", "无视原版图钉显示全部长椅",
                "Show every Rest Bench on the map without needing the vanilla Bench Pin or visiting the room.",
                "无需购买原版长椅图钉、无需进房，直接显示全图所有长椅。");
            _showAllActs = BindOpt(S2, S2Z, "ShowAllActs", false, 60,
                "Show All Acts Collectibles", "无视幕数显示全阶段收集物",
                "Display collectibles from Act 1, 2, and 3 simultaneously instead of filtering by current story progression.",
                "提前显示第 1/2/3 幕全部收集物；关闭则按当前剧情阶段自动过滤。");
            _showCollectedItems = BindOpt(S2, S2Z, "ShowCollectedItems", false, 50,
                "Show Collected Items (Checkmark)", "显示已拾取收集物（打勾）",
                "Keep already-collected items visible as dimmed icons with an emerald checkmark badge.",
                "已拾取的收集物以半透明+绿色勾选标记留在图上，方便查漏补缺。");
            _highlightUnexploredExits = BindOpt(S2, S2Z, "HighlightUnexploredExits", false, 40,
                "Highlight Unexplored Exits", "高亮未探索出入口",
                "Pulse glowing cyan/gold diamonds on exits in visited rooms that lead into unvisited rooms.",
                "在已探索房间的「未走过的门洞/通路出口」显示脉冲菱形高亮提示。");
            _showRoomConnectors = BindOpt(S2, S2Z, "ShowRoomConnectors", false, 30,
                "Show Room Transition Connectors", "显示房间连通连线",
                "Draw subtle silk connector lines linking doors and separated room transitions across the Full Map.",
                "在大地图上绘制门洞与跨区房间的丝绸连接线。");
            _showTechnicalSceneIds = BindOpt(S2, S2Z, "ShowTechnicalSceneIds", false, 20,
                "Show Technical Scene IDs", "显示内部场景代码",
                "Show top room banner and internal Unity scene names/coordinates (e.g. Bone_04) on hover cards and minimap.",
                "开启后显示顶部房间栏并在悬停卡、小地图附带内部场景代码与坐标（如 Bone_04）。");
            _unvisitedOutlineBrightness = BindOpt(S2, S2Z, "UnvisitedOutlineBrightness", 0.28f, 10,
                "Unvisited Outline Brightness", "未探索轮廓亮度",
                "Alpha brightness of unvisited room outlines beneath the fog mask (0 = black, 0.28 = soft, 1 = full).",
                "未进入或未购图房间保留的半透明地形轮廓亮度（0=全黑，0.28=柔和，1=全亮）。",
                new AcceptableValueRange<float>(0f, 1f));

            // =========================================================================
            // 03. Teleport & Controls
            // =========================================================================
            const string S3 = "03. Teleport & Controls";
            const string S3Z = "03. 传送与操控";
            _allowBenchTeleport = BindOpt(S3, S3Z, "AllowBenchTeleport", true, 100,
                "Allow Bench Teleport", "允许传送到长椅",
                "Click or press Confirm on any Rest Bench pin to warp straight to it.",
                "光标移到长椅图标上点击或按确认即可直接传送。");
            _allowIconTeleport = BindOpt(S3, S3Z, "AllowIconTeleport", false, 90,
                "Allow Collectible Pin Teleport", "允许传送到所有收集物图标",
                "Click or press Confirm on any collectible pin to warp to its safe landing spot.",
                "光标移到任意收集物图标上也可直接传送到其安全落脚点。");
            _allowFreeTeleport = BindOpt(S3, S3Z, "AllowFreeTeleport", false, 80,
                "Allow Free Drop Anywhere", "允许传送到地图任意位置",
                "Click or press Confirm anywhere on any room to drop straight to that coordinate.",
                "即使光标不在图标上，点击或按确认也可直接空降到地图任意房间坐标。");
            _teleportInvulnSec = BindOpt(S3, S3Z, "TeleportInvulnSeconds", 2.5f, 70,
                "Post-Teleport Invulnerability (s)", "传送落地无敌保护（秒）",
                "Temporary invulnerability duration granted after landing so you never take instant damage.",
                "传送落地后给予大黄蜂的临时无敌保护时长，防止落地撞刺。",
                new AcceptableValueRange<float>(0f, 5f));
            _teleportArrivalFlash = BindOpt(S3, S3Z, "TeleportArrivalFlash", true, 60,
                "Teleport Arrival Silk Flash", "传送落地丝绸柔光",
                "Display a brief golden silk radial vignette glow upon completing a teleport.",
                "传送落地瞬间在屏幕四周触发柔和的金色丝绸光晕提示。");
            _panSpeedMult = BindOpt(S3, S3Z, "PanSpeedMultiplier", 1.0f, 50,
                "Pan Speed Multiplier", "地图平移速度倍率",
                "Adjust keyboard and controller stick panning speed on the Full Map.",
                "调节大地图上键盘与手柄摇杆的平移速度倍率。",
                new AcceptableValueRange<float>(0.3f, 3.0f));
            _zoomSpeedMult = BindOpt(S3, S3Z, "ZoomSpeedMultiplier", 1.0f, 40,
                "Zoom Speed Multiplier", "地图缩放速度倍率",
                "Adjust mouse wheel, keyboard, and right-stick zoom responsiveness on the Full Map.",
                "调节大地图上鼠标滚轮、键盘与手柄右摇杆的缩放灵敏度。",
                new AcceptableValueRange<float>(0.4f, 2.5f));

            // =========================================================================
            // 04. Collectibles & Visual Flair
            // =========================================================================
            const string S4 = "04. Collectibles & Visual Flair";
            const string S4Z = "04. 收集物与视觉特效";
            _showCore = BindOpt(S4, S4Z, "ShowCoreUpgrades", true, 140,
                "Show Core Upgrades", "显示核心成长",
                "Mask Shards, Spool Fragments, Tools, Crests, Skills, Craftmetal, Pale Oil, etc.",
                "面具碎片、灵丝轴碎片、工具、纹章、能力、苍白之油等。");
            _showRelic = BindOpt(S4, S4Z, "ShowRelicsAndKeys", true, 130,
                "Show Relics & Keys", "显示遗物与钥匙",
                "Bone Scrolls, Psalm Cylinders, Rune Harps, Keys, Mementos, Mossberries, etc.",
                "骨卷、圣咏滚筒、徽记、钥匙、纪念品等。");
            _showFlea = BindOpt(S4, S4Z, "ShowLostFleas", true, 120,
                "Show Lost Fleas", "显示走失的跳蚤",
                "Unrescued Lost Fleas across Pharloom.",
                "尚未解救的走失跳蚤。");
            _showRosary = BindOpt(S4, S4Z, "ShowRosaries", true, 110,
                "Show One-Time Rosaries", "显示一次性念珠",
                "Hanging rosary strings, rosary caches, shrines, and one-time loose beads.",
                "悬挂念珠串、念珠堆与一次性地面念珠。");
            _showShards = BindOpt(S4, S4Z, "ShowShellShards", true, 100,
                "Show Shell Shards", "显示一次性甲壳碎片",
                "Shell shard fossils, ore deposits, and one-time shard bundles.",
                "甲壳碎片化石、矿石及地面碎片包。");
            _showQuestPins = BindOpt(S4, S4Z, "ShowQuestPins", true, 95,
                "Show Native Quest Pins", "显示原版任务图标",
                "Dynamically display Silksong's active main & side quest markers on the real-terrain map using native icons.",
                "动态读取并显示游戏当前激活的主线与支线原版任务图标（自动兼容后续更新）。");
            _showPoiAndMarkers = BindOpt(S4, S4Z, "ShowNativePoiAndMarkers", true, 92,
                "Show Stations, Vendors & Custom Pins", "显示车站、商人及自插图钉",
                "Dynamically display Bellway/Ventrica stations, merchants, hot springs, and your vanilla placed map markers.",
                "动态显示钟道车站、传运站、商人、温泉及你在原版地图上自己插的自定义图钉。");
            _useNativeIcons = BindOpt(S4, S4Z, "UseNativeGameIcons", true, 90,
                "Use Native Game Icons", "使用游戏原生图标",
                "Extract official in-game item, rosary, shard, flea, Hornet, and bench sprites directly from memory.",
                "从游戏内存实时提取原版物品、念珠、碎片、跳蚤、大黄蜂与长椅图标。");
            _showPinColorRings = BindOpt(S4, S4Z, "ShowPinColorRings", false, 80,
                "Category Color Rings", "收集物分类彩色光环",
                "Draw crisp color-coded rings around every pin (Rose=Core, Violet=Relic, Mint=Flea, Amber=Rosary, Cyan=Shards, Gold=Bench).",
                "按分类给图标套上彩色描边光环，缩小全图时也能一眼区分类型。");
            _highValuePinPulse = BindOpt(S4, S4Z, "HighValuePinPulse", false, 70,
                "High-Value Pin Pulse Glow", "核心与跳蚤呼吸发光动效",
                "Animate Core Upgrades and Lost Fleas with a gentle breathing scale and colored aura glow.",
                "核心成长与走失跳蚤带呼吸脉冲柔光特效。");
            _showBreadcrumbTrail = BindOpt(S4, S4Z, "ShowBreadcrumbTrail", false, 60,
                "Hornet Silk Breadcrumb Trail", "大黄蜂丝绸探索足迹",
                "Draw a fading luminous silk trail showing Hornet's recent exploration path across rooms.",
                "在大地图与小地图上绘制大黄蜂最近走过的发光丝绸足迹。");
            _enableRightClickWaypoint = BindOpt(S4, S4Z, "EnableRightClickWaypoint", true, 50,
                "Right-Click Waypoint & Compass", "右键目标信标与罗盘箭头",
                "Right-click anywhere on the Full Map to place or clear a golden Waypoint beacon with a directional compass arrow on the Minimap.",
                "在大地图右键任意位置插/取消金色信标，小地图边缘自动显示指向箭头与距离。");
            _hoverPreviewMode = BindOpt(S4, S4Z, "HoverPreviewStyle", HoverPreviewMode.FullCard, 40,
                "Hover Preview Card Style", "悬停预览卡样式",
                "FullCard = 16:9 live room snapshot / HD artwork card; CompactTooltip = text-only compact card; Off = hide card.",
                "FullCard=16:9实景抓拍大卡；CompactTooltip=紧凑纯文字卡；Off=关闭悬停卡。");
            _showScenePreviews = BindOpt(S4, S4Z, "CaptureRoomSceneSnapshots", true, 30,
                "Capture Live Room Snapshots", "进房无感抓拍实景缩略图",
                "Silently capture off-screen 16:9 room thumbnails for benches & collectibles on room entry.",
                "进入房间时在后台无感离屏抓拍长椅与收集物的真实画面。");
            _iconSizePx = BindOpt(S4, S4Z, "FullMapIconSizePx", 22f, 20,
                "Full Map Icon Size (px)", "大地图图标尺寸",
                "Base icon size in reference pixels on the Full Map.",
                "大地图上图标的基础显示尺寸（参考像素）。",
                new AcceptableValueRange<float>(12f, 44f));
            _showZoneLabels = BindOpt(S4, S4Z, "ShowZoneLabels", true, 10,
                "Show Zone Labels", "显示区域名称",
                "Overlay clean zone titles on top of the stitched real-terrain Full Map.",
                "在真实地形大地图上叠加显示简洁的区域名称。");

            // =========================================================================
            // 05. Minimap & Quick Map
            // =========================================================================
            const string S5 = "05. Minimap & Quick Map";
            const string S5Z = "05. 小地图与快捷预览";
            _minimapAnchor = BindOpt(S5, S5Z, "MinimapAnchorCorner", MinimapAnchor.TopRight, 120,
                "Minimap Anchor Corner", "小地图停靠角落",
                "Choose which screen corner the minimap anchors to (TopLeft automatically avoids Health/Silk HUD).",
                "自由选择小地图停靠角落（TopLeft 会自动避让左上角血量与灵丝 HUD）。");
            _minimapFrameStyle = BindOpt(S5, S5Z, "MinimapFrameStyle", MinimapFrameStyle.ClassicBorder, 110,
                "Minimap Frame Style", "小地图边框风格",
                "ClassicBorder = full thin border; CornerBrackets = sleek silk corner brackets; Frameless = transparent floating map.",
                "ClassicBorder=经典细边框；CornerBrackets=精致丝绸四角标；Frameless=无边框透明漂浮。");
            _minimapWidth = BindOpt(S5, S5Z, "MinimapWidth", 280, 100,
                "Minimap Width (px)", "小地图宽度",
                "Reference pixel width of the corner minimap.",
                "角落小地图像素宽度。",
                new AcceptableValueRange<int>(140, 560));
            _minimapHeight = BindOpt(S5, S5Z, "MinimapHeight", 196, 90,
                "Minimap Height (px)", "小地图高度",
                "Reference pixel height of the corner minimap.",
                "角落小地图像素高度。",
                new AcceptableValueRange<int>(100, 420));
            _minimapMarginX = BindOpt(S5, S5Z, "MinimapMarginX", 22, 80,
                "Minimap Horizontal Margin", "小地图水平边距",
                "Horizontal distance from the anchored screen edge.",
                "距停靠侧屏幕边缘的水平边距（像素）。",
                new AcceptableValueRange<int>(0, 300));
            _minimapMarginY = BindOpt(S5, S5Z, "MinimapMarginY", 22, 70,
                "Minimap Vertical Margin", "小地图垂直边距",
                "Vertical distance from the anchored screen edge.",
                "距停靠侧屏幕边缘的垂直边距（像素）。",
                new AcceptableValueRange<int>(0, 300));
            _minimapZoom = BindOpt(S5, S5Z, "MinimapZoom", 2.1f, 60,
                "Minimap Zoom", "小地图缩放倍率",
                "Pixels per terrain tile on the corner minimap.",
                "小地图每个地形格对应的屏幕像素倍率。",
                new AcceptableValueRange<float>(0.8f, 5.0f));
            _minimapOpacity = BindOpt(S5, S5Z, "MinimapOpacity", 0.88f, 50,
                "Minimap Opacity", "小地图透明度",
                "Overall opacity of the corner minimap.",
                "小地图整体不透明度。",
                new AcceptableValueRange<float>(0.25f, 1.0f));
            _minimapShowRoomProgress = BindOpt(S5, S5Z, "MinimapShowRoomProgress", true, 40,
                "Minimap Show Room Progress", "小地图显示本房剩余数",
                "Show how many uncollected items remain in the current room on the minimap caption bar.",
                "在小地图底栏显示当前房间剩余未拾取数量（全拿完显示 ✓）。");
            _minimapShowPins = BindOpt(S5, S5Z, "MinimapShowPins", true, 30,
                "Minimap Show Pins", "小地图显示图标",
                "Render benches and collectible icons inside the corner minimap.",
                "在角落小地图内显示长椅与收集物图标。");
            _minimapShowTrail = BindOpt(S5, S5Z, "MinimapShowTrail", true, 20,
                "Minimap Show Breadcrumb Trail", "小地图显示探索足迹",
                "When Breadcrumb Trail is enabled, also render the luminous path inside the minimap.",
                "开启探索足迹时同步在角落小地图内绘制丝绸路径。");
            _quickMapZoom = BindOpt(S5, S5Z, "QuickMapZoom", 3.0f, 15,
                "Quick Map Zoom", "快捷预览图缩放倍率",
                "Zoom scale used when holding the Quick Map button.",
                "按住地图预览键时的真实地形缩放倍率。",
                new AcceptableValueRange<float>(1.0f, 6.0f));
            _quickMapOpacity = BindOpt(S5, S5Z, "QuickMapOpacity", 0.74f, 10,
                "Quick Map Opacity", "快捷预览图透明度",
                "Terrain overlay opacity when holding the Quick Map button.",
                "按住地图预览键时的地形不透明度。",
                new AcceptableValueRange<float>(0.25f, 1.0f));

            // =========================================================================
            // 06. Cache & Performance
            // =========================================================================
            const string S6 = "06. Cache & Performance";
            const string S6Z = "06. 缓存与性能";
            _mapResolutionScale = BindOpt(S6, S6Z, "MapResolutionScale", MapResolutionScale.Scale2x, 100,
                "Terrain Tile Resolution", "地形清晰度档位（分块纹理）",
                "1x = lightweight; 2x = crisp HD with 1px wall outlines & spikes (recommended); 3x = ultra HD.",
                "1x=轻量分块；2x=高清分块（带1px墙边描边与尖刺，推荐）；3x=超清分块。切换后后台重建。");
            _minimapMaskQuality = BindOpt(S6, S6Z, "MinimapMaskQuality", MinimapMaskQuality.Balanced, 90,
                "Minimap Fog Mask Quality", "小地图迷雾画质",
                "Balanced = 2x downsampled SoftMask (recommended); Crisp = full-res SoftMask; Fast = 4x downsampled SoftMask.",
                "Balanced=2x 降采样均衡（推荐）；Crisp=全分辨率锐利；Fast=4x 降采样极限帧率。");
            _autoRebuildOnUpdate = BindOpt(S6, S6Z, "AutoRebuildOnGameUpdate", true, 80,
                "Auto Rebuild on Game Update", "游戏更新时自动重建底包",
                "Automatically run the built-in pure C# extractor in the background when catalog.hash changes.",
                "检测到游戏 catalog.hash 变化时，自动在后台用内置纯 C# 引擎重建地形缓存与收集物索引。");
            _manualRebuildNow = BindOpt(S6, S6Z, "ManualRebuildNow", false, 70,
                "Rebuild Terrain Cache Now", "立即重建地形底包（触发）",
                "Toggle ON to immediately rescan all game scenes in the background and hot-reload when complete.",
                "勾选后立即在后台重新扫描全部游戏场景并热重载，触发后自动复位。");
            _clearPreviewCacheNow = BindOpt(S6, S6Z, "ClearPreviewCacheNow", false, 60,
                "Clear Room Snapshot Cache", "清空实景抓拍缓存（触发）",
                "Toggle ON to delete all cached 16:9 room preview JPGs so they will be re-captured fresh.",
                "勾选后一键清空本地 previews 实景缩略图缓存，触发后自动复位。");

            // Apply initial single-language F1 metadata immediately
            _lastAppliedF1Zh = IsChineseF1;
            MapLocale.ApplyF1Language(_configMetas, _lastAppliedF1Zh, refreshOpenWindow: false);

            Config.SettingChanged += (_, __) => { _nextRefreshTime = 0f; };
            _f1ConfigLanguage.SettingChanged += (_, __) =>
            {
                _lastAppliedF1Zh = IsChineseF1;
                MapLocale.ApplyF1Language(_configMetas, _lastAppliedF1Zh, refreshOpenWindow: true);
            };
            _uiLanguage.SettingChanged += (_, __) => { _nextRefreshTime = 0f; };
            _manualRebuildNow.SettingChanged += (_, __) =>
            {
                if (_manualRebuildNow.Value)
                {
                    _manualRebuildNow.Value = false;
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi, "Manual trigger", "手动触发"));
                }
            };
            _clearPreviewCacheNow.SettingChanged += (_, __) =>
            {
                if (_clearPreviewCacheNow.Value)
                {
                    _clearPreviewCacheNow.Value = false;
                    int removed = _previews != null ? _previews.ClearAllSnapshots() : 0;
                    _teleport?.ShowToast(MapLocale.T(IsChineseUi,
                        $"Cleared {removed} cached room preview snapshots",
                        $"已清空 {removed} 张实景抓拍缓存"), 2.4f);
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
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                        $"Resolution changed to {(int)_mapResolutionScale.Value}x",
                        $"清晰度切换为 {(int)_mapResolutionScale.Value}x"));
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
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi, "Game version updated", "检测到游戏资源版本变化"));
                }
                else if (_assets.SchemaMismatch)
                {
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                        $"Upgrading terrain pack to v{TerrainCacheBuilder.CurrentSchemaVersion}",
                        $"升级地形底包格式至 v{TerrainCacheBuilder.CurrentSchemaVersion}"));
                }
                else if (_assets.LoadedScale != (int)_mapResolutionScale.Value)
                {
                    StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                        $"Upgrading terrain resolution to {(int)_mapResolutionScale.Value}x",
                        $"升级地形清晰度至 {(int)_mapResolutionScale.Value}x"));
                }
            }
            else
            {
                StartBackgroundRebuild(MapLocale.T(IsChineseUi,
                    "Initial terrain cache build",
                    "未找到地形底包，自动首次生成"));
            }

            _teleport = new TeleportService(this, Logger);

            _harmony = new Harmony("local.silksong.collectiblemap.realterrain");
            PatchGameMapHooks();

            SceneManager.sceneLoaded += OnSceneLoaded;

            Logger.LogInfo($"[SilksongCollectibleMap v{MyPluginInfo.PLUGIN_VERSION}] Initialized. Press M/Y in map to toggle vanilla, F9 for minimap, F1 for config.");
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _nextRefreshTime = 0f;
            _miniCamInit = false;
            _previews?.OnRoomEntered(scene.name, _assets, _showScenePreviews.Value);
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
            _hasSavedCamera = true;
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
                _unvisitedOutlineBrightness.Value);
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
            if (_toggleMinimapKey.Value.IsDown())
            {
                _showMinimap.Value = !_showMinimap.Value;
                _teleport.ShowToast(_showMinimap.Value
                    ? MapLocale.T(IsChineseUi, "Corner Minimap: ON", "角落真实地形小地图：已开启")
                    : MapLocale.T(IsChineseUi, "Corner Minimap: Hidden", "角落真实地形小地图：已隐藏"), 1.8f);
            }

            // Toggle vanilla vs real terrain when zoomed into Full Map or viewing Quick Map
            if ((_fullMapOpen && IsVanillaMapZoomedIn()) || _quickMapOpen)
            {
                bool togglePressed = _toggleVanillaKey.Value.IsDown();
                var actions = InputHandler.Instance?.inputActions;
                if (!togglePressed && actions != null && actions.MenuExtra.WasPressed && (Time.unscaledTime - _mapOpenedTime > 0.25f))
                    togglePressed = true;

                if (togglePressed)
                {
                    _viewVanillaTemp = !_viewVanillaTemp;
                    SyncVanillaSuppression();
                    _teleport.ShowToast(_viewVanillaTemp
                        ? MapLocale.T(IsChineseUi, "Switched to: Vanilla Hand-Drawn Map", "已切换为：原版手绘地图")
                        : MapLocale.T(IsChineseUi, "Switched to: Real-Terrain Map", "已切换为：真实地形全图"), 1.6f);
                }
            }

            // Periodic live state refresh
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
                _pendingControlWaypoint = false;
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

        private bool IsShowingFullRealMap() =>
            _fullMapOpen && IsVanillaMapZoomedIn() && _enableRealTerrain.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded;

        private bool IsFadingOutFullRealMap() =>
            _fullMapOpen && !IsVanillaMapZoomedIn() && _enableRealTerrain.Value && !_viewVanillaTemp
            && _assets != null && _assets.IsLoaded && Time.unscaledTime < _zoomOutFadeEndTime;

        private static float ParseRebuildProgress01(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0.05f;
            int pctIdx = text.IndexOf('%');
            if (pctIdx > 0)
            {
                int start = pctIdx - 1;
                while (start >= 0 && (char.IsDigit(text[start]) || text[start] == '.')) start--;
                if (float.TryParse(text.AsSpan(start + 1, pctIdx - start - 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pct))
                    return Mathf.Clamp01(pct / 100f);
            }
            int slashIdx = text.IndexOf('/');
            if (slashIdx > 0)
            {
                int a0 = slashIdx - 1;
                while (a0 >= 0 && char.IsDigit(text[a0])) a0--;
                int b1 = slashIdx + 1;
                while (b1 < text.Length && char.IsDigit(text[b1])) b1++;
                if (int.TryParse(text.AsSpan(a0 + 1, slashIdx - a0 - 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int cur) &&
                    int.TryParse(text.AsSpan(slashIdx + 1, b1 - slashIdx - 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int tot) && tot > 0)
                {
                    return Mathf.Clamp01((float)cur / tot);
                }
            }
            return 0.08f;
        }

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

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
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
                    _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, zh, false, null, toastMsg, arrivalFlashAlpha, rebuildProg01);
                return;
            }

            if (IsShowingFullRealMap())
            {
                // Suppress AFTER ZoomInRoutine coroutines run (Update -> Coroutines -> LateUpdate -> Render) for 0-frame vanilla flash!
                SyncVanillaSuppression();
                Rect borderRect = GetNativeInventoryBorderRect();
                HandleFullMapMousePanAndZoom(borderRect, out Vector2 cursorLocalGui, out bool clickedOnMap, out bool rightClickedOnMap);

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
                    IsChineseUi = zh,
                    ShowZoneLabels = _showZoneLabels.Value,
                    ShowBottomHud = _showBottomHud.Value,
                    ShowTechnicalSceneIds = _showTechnicalSceneIds.Value,
                    UsingMouseCursor = _usingMouseCursor,
                    CursorLocalGui = cursorLocalGui,
                    AllowBenchTp = _allowBenchTeleport.Value,
                    AllowIconTp = _allowIconTeleport.Value,
                    AllowFreeTp = _allowFreeTeleport.Value,
                    RevealAllTerrain = _revealAllTerrain.Value,
                    ShowUnvisitedCollectibles = _showUnvisitedCollectibles.Value,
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
                    FadeMultiplier = 1f,
                    Interactive = true,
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

                // Right-click OR Controller R3 (Taunt) / B custom waypoint placement / toggle
                bool wantWaypoint = (rightClickedOnMap && !frameRes.BottomHudConsumedClick) || _pendingControlWaypoint;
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

                // Evaluate teleport on the EXACT same frame after hover hit-testing
                bool wantTp = _pendingControlTeleport || (clickedOnMap && !frameRes.BottomHudConsumedClick);
                _pendingControlTeleport = false;
                if (wantTp && (_hasHoveredPin || (_allowFreeTeleport.Value && _hoveredRoom != null)) && (Time.unscaledTime - _mapOpenedTime > 0.25f))
                {
                    TryTriggerHoveredTeleport();
                }

                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, zh, false, null, toastMsg, arrivalFlashAlpha, rebuildProg01);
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
                    ShowBottomHud = false,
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
                };
                _nativeCanvas.RenderFullMap(in fadeParams, out _);
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, zh, false, null, toastMsg, arrivalFlashAlpha, rebuildProg01);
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
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, zh, false, null, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else if (((_fullMapOpen && IsVanillaMapZoomedIn()) || _quickMapOpen) && _enableRealTerrain.Value && _viewVanillaTemp)
            {
                _nativeCanvas.HideAll();
                _nativeCanvas.RenderVanillaReturnAndToast(
                    hudCam,
                    _hudPpu,
                    _uiScale,
                    zh,
                    showReturnBtn: true,
                    onReturnReal: () =>
                    {
                        _viewVanillaTemp = false;
                        SyncVanillaSuppression();
                    },
                    toastMsg: toastMsg,
                    arrivalFlashAlpha: arrivalFlashAlpha,
                    rebuildProgress01: rebuildProg01);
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
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, zh, false, null, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
            else
            {
                if (_zoomOutFadeEndTime > 0f && Time.unscaledTime >= _zoomOutFadeEndTime)
                {
                    _zoomOutFadeEndTime = 0f;
                    RestoreVanillaInvCamera();
                }
                _nativeCanvas.HideAll();
                _nativeCanvas.RenderVanillaReturnAndToast(hudCam, _hudPpu, _uiScale, zh, false, null, toastMsg, arrivalFlashAlpha, rebuildProg01);
            }
        }

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Invoked by Unity lifecycle.")]
        private void OnGUI()
        {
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
            bool zh = IsChineseUi;
            _rebuildQueuedAgain = false;
            _rebuildRunning = true;
            _rebuildProgressText = zh
                ? $"[真实地形地图] {reason}，正在后台生成 {targetScale}x 地形底包..."
                : $"[Collectible Map] {reason}: building {targetScale}x terrain cache...";
            Logger.LogInfo($"[真实地形地图] {reason}，启动内置纯 C# 后台重建线程 (scale={targetScale}x)...");

            _rebuildCts?.Dispose();
            _rebuildCts = new CancellationTokenSource();
            var ct = _rebuildCts.Token;

            var thread = new Thread(() =>
            {
                var res = TerrainCacheBuilder.Build(
                    saPath,
                    dDir,
                    prog => _rebuildProgressText = zh ? $"[真实地形地图] 后台重建：{prog}" : $"[Collectible Map] Rebuilding: {prog}",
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
            bool zh = IsChineseUi;
            var res = _lastRebuildResult;
            if (!res.Success)
            {
                Logger.LogError($"[真实地形地图] 后台底包重建失败: {res.Error}");
                _teleport?.ShowToast(MapLocale.T(zh, "Terrain rebuild failed (check BepInEx log)", "地形底包重建失败，请查看 BepInEx 日志"), 4.0f);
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

                    string msg = zh
                        ? $"地形底包已重建并热重载 ({_assets.LoadedScale}x)：{res.RoomCount} 房 / {res.ItemCount} 收集物 ({res.ElapsedSeconds:F1}s)"
                        : $"Terrain cache rebuilt ({_assets.LoadedScale}x): {res.RoomCount} rooms / {res.ItemCount} items ({res.ElapsedSeconds:F1}s)";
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
                StartBackgroundRebuild(MapLocale.T(zh,
                    $"Applying queued {(int)_mapResolutionScale.Value}x resolution",
                    $"应用排队的新清晰度 {(int)_mapResolutionScale.Value}x"));
            }
        }
    }
}
