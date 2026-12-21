using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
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

        private void InitializeConfigBindings()
        {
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
            bool migrateVanillaQuickMap = false;
            try
            {
                string cfgPath = Config?.ConfigFilePath;
                if (!string.IsNullOrEmpty(cfgPath) && File.Exists(cfgPath))
                    migrateVanillaQuickMap = MapOverrideRules.ShouldMigrateLegacyReplaceQuickMapFalse(File.ReadAllText(cfgPath));
            }
            catch
            {
                // Best-effort migration only; never block config binding.
            }

            _useVanillaFullMap = BindOpt(S1, S1Z, "UseVanillaFullMap", false, 82,
                "Use Vanilla Full Map", "切换为原版大地图",
                "Switch Full Map completely back to vanilla Silksong (disables all mod full-map visuals, input hooks, and marker overrides).",
                "开启后完全停用本 Mod 的大地图接管，恢复原版大地图的全部画面与操作逻辑（相当于未安装本 Mod 的大地图）。");
            _useVanillaQuickMap = BindOpt(S1, S1Z, "UseVanillaQuickMap", false, 80,
                "Use Vanilla Quick Map", "切换为原版快捷预览地图",
                "Switch Quick Map completely back to vanilla Silksong (disables all mod quick-map visuals and hooks).",
                "开启后完全停用本 Mod 的快捷预览地图接管，恢复原版快捷预览地图的全部画面与操作逻辑（相当于未安装本 Mod 的快捷预览）。");
            if (migrateVanillaQuickMap)
                _useVanillaQuickMap.Value = true;

            _useVanillaFullMap.SettingChanged += (_, _) =>
            {
                if (_useVanillaFullMap.Value)
                {
                    _zoomOutFadeEndTime = 0f;
                    _dragging = false;
                    _pendingControlTeleport = false;
                    _pendingControlWaypoint = false;
                    _nativeCanvas?.HideAll();
                    RestoreVanillaInvCamera();
                    EnsureGameMapMarkersRenderersEnabled(ResolveActiveGameMap());
                }
                else if (_fullMapOpen && IsVanillaMapZoomedIn())
                {
                    string ctx = ResolveCurrentCameraContextKey(ResolveActiveGameMap(), out bool onIsland);
                    if (MapOverrideRules.ShouldCenterCameraOnMapOpen(_rememberMapCamera.Value, _hasSavedCamera, onIsland, ctx, _savedCameraContextKey))
                        CenterCameraOnHero(keepZoom: false, defaultZoom: 1.55f);
                    _vanillaRootsCollected = false;
                    _cachedVanillaMapRoots.Clear();
                    RefreshGameStateNow();
                    SyncVanillaSuppression();
                }
            };
            _useVanillaQuickMap.SettingChanged += (_, _) =>
            {
                if (_useVanillaQuickMap.Value)
                {
                    _nativeCanvas?.HideAll();
                    RestoreVanillaQuickRenderers();
                    EnsureGameMapMarkersRenderersEnabled(_activeQuickGameMap);
                }
                else if (_quickMapOpen && !_fullMapOpen)
                {
                    RefreshGameStateNow();
                    SyncVanillaSuppression();
                }
            };
            _showMinimap = BindOpt(S1, S1Z, "ShowCornerMinimap", true, 70,
                "Enable Corner Minimap", "启用角落实时小地图",
                "Display a live real-terrain minimap following Hornet during exploration.",
                "探索时在屏幕角落常驻显示跟随大黄蜂的真实地形小地图。");
            _toggleMinimapKey = BindOpt(S1, S1Z, "ToggleMinimapKey", new KeyboardShortcut(KeyCode.F9), 50,
                "Toggle Minimap Key", "开关小地图热键",
                "Hotkey to quickly show or hide the corner minimap during gameplay.",
                "游戏内一键显示或隐藏角落小地图。");
            _rememberMapCamera = BindOpt(S1, S1Z, "RememberMapCamera", true, 40,
                "Remember Map Camera Position", "记忆大地图视角与缩放",
                "Keep your previous pan & zoom when reopening the Full Map instead of recentering on Hornet.",
                "重开大地图时保留上次拖拽与缩放位置；关闭则每次居中大黄蜂。");

            // =========================================================================
            // 02. Fog, Reveal & Discovery
            // =========================================================================
            const string S2 = "02. Fog, Reveal & Discovery";
            const string S2Z = "02. 迷雾与探索显示";
            _revealAllTerrain = BindOpt(S2, S2Z, "RevealAllTerrain", false, 100,
                "Reveal All Terrain (Ignore Fog)", "全图亮显透视（无视迷雾）",
                "Light up all rooms 100% regardless of map ownership or exploration progress.",
                "全图所有房间 100% 亮显（同时无视区域地图与图钉限制）。");
            _showUnvisitedCollectibles = BindOpt(S2, S2Z, "ShowUnvisitedCollectibles", true, 90,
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
            _showIndoorBenchesOnMainMap = BindOpt(S2, S2Z, "ShowIndoorBenchesOnMainMap", true, 65,
                "Show Indoor Benches on Main Map", "在主地图门口显示室内长椅",
                "Project indoor sub-room benches (e.g. Bellshrine Enclave, Belltown Spare Room) onto their main-map entrance for quick lookup and direct warp.",
                "在主地图对应门口投射室内子房间长椅（如圣歌盟地始源钟殿、钟心镇室内房等），支持直接定位与一步传送。");
            _showIndoorBenchesOnMainMap.SettingChanged += (_, _) => _nextRefreshTime = 0f;
            _showAllActs = BindOpt(S2, S2Z, "ShowAllActs", false, 60,
                "Show All Acts Collectibles", "无视幕数显示全阶段收集物",
                "Display collectibles from Act 1, 2, and 3 simultaneously instead of filtering by current story progression.",
                "提前显示第 1/2/3 幕全部收集物；关闭则按当前剧情阶段自动过滤。");
            _showCollectedItems = BindOpt(S2, S2Z, "ShowCollectedItems", true, 50,
                "Show Collected Items (Checkmark)", "显示已拾取收集物（打勾）",
                "Keep already-collected items visible as dimmed icons with an emerald checkmark badge.",
                "已拾取的收集物以半透明+绿色勾选标记留在图上，方便查漏补缺。");
            _highlightUnexploredExits = BindOpt(S2, S2Z, "HighlightUnexploredExits", true, 40,
                "Highlight Unexplored Exits", "高亮未探索出入口",
                "Pulse glowing cyan/gold diamonds on exits in visited rooms that lead into unvisited rooms.",
                "在已探索房间的「未走过的门洞/通路出口」显示脉冲菱形高亮提示。");
            _showRoomConnectors = BindOpt(S2, S2Z, "ShowRoomConnectors", true, 30,
                "Show Room Transition Connectors", "显示房间连通连线",
                "Draw subtle silk connector lines linking doors and separated room transitions across the Full Map.",
                "在大地图上绘制门洞与跨区房间的丝绸连接线。");
            _showTechnicalSceneIds = BindOpt(S2, S2Z, "ShowTechnicalSceneIds", false, 20,
                "Show Technical Scene IDs", "显示内部场景代码",
                "Show top room banner and internal Unity scene names/coordinates (e.g. Bone_04) on hover cards and minimap.",
                "开启后显示顶部房间栏并在悬停卡、小地图附带内部场景代码与坐标（如 Bone_04）。");
            _unvisitedRoomOpacity = BindOpt(S2, S2Z, "UnvisitedRoomOpacity", 0.50f, 12,
                "Unvisited Room Opacity", "未进入房间不透明度",
                "Opacity of unvisited rooms inside zones whose map you own (0 = hidden, 0.5 = 50%, 1 = full).",
                "已获得该区域地图、但尚未进入过的房间不透明度（0=隐藏，0.5=50%，1=全亮）。",
                new AcceptableValueRange<float>(0f, 1f));
            _unmappedZoneOpacity = BindOpt(S2, S2Z, "UnmappedZoneOpacity", 0.25f, 8,
                "Unmapped Zone Opacity", "未探索区块不透明度（未购图）",
                "Opacity of unexplored areas whose zone map has not been obtained yet (0 = hidden, 0.25 = 25%, 1 = full).",
                "尚未获得区域地图的未探索区块不透明度（0=全黑隐藏，0.25=25%，1=全亮）。",
                new AcceptableValueRange<float>(0f, 1f));
            _unvisitedRoomOpacity.SettingChanged += (_, _) => _nextRefreshTime = 0f;
            _unmappedZoneOpacity.SettingChanged += (_, _) => _nextRefreshTime = 0f;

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
            _teleportInvulnSec = BindOpt(S3, S3Z, "TeleportInvulnSeconds", 2.0f, 70,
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
            _showPinColorRings = BindOpt(S4, S4Z, "ShowPinColorRings", true, 80,
                "Category Color Rings", "收集物分类彩色光环",
                "Draw crisp color-coded rings around every pin (Rose=Core, Violet=Relic, Mint=Flea, Amber=Rosary, Cyan=Shards, Gold=Bench).",
                "按分类给图标套上彩色描边光环，缩小全图时也能一眼区分类型。");
            _highValuePinPulse = BindOpt(S4, S4Z, "HighValuePinPulse", true, 70,
                "High-Value Pin Pulse Glow", "核心与跳蚤呼吸发光动效",
                "Animate Core Upgrades and Lost Fleas with a gentle breathing scale and colored aura glow.",
                "核心成长与走失跳蚤带呼吸脉冲柔光特效。");
            _showBreadcrumbTrail = BindOpt(S4, S4Z, "ShowBreadcrumbTrail", true, 60,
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
            _iconSizePx = BindOpt(S4, S4Z, "FullMapIconSizePx", 20f, 20,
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
            _minimapFrameStyle = BindOpt(S5, S5Z, "MinimapFrameStyle", MinimapFrameStyle.CornerBrackets, 110,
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
            _minimapMarginX = BindOpt(S5, S5Z, "MinimapMarginX", 16, 80,
                "Minimap Horizontal Margin", "小地图水平边距",
                "Horizontal distance from the anchored screen edge.",
                "距停靠侧屏幕边缘的水平边距（像素）。",
                new AcceptableValueRange<int>(0, 300));
            _minimapMarginY = BindOpt(S5, S5Z, "MinimapMarginY", 16, 70,
                "Minimap Vertical Margin", "小地图垂直边距",
                "Vertical distance from the anchored screen edge.",
                "距停靠侧屏幕边缘的垂直边距（像素）。",
                new AcceptableValueRange<int>(0, 300));
            _minimapZoom = BindOpt(S5, S5Z, "MinimapZoom", 2.0f, 60,
                "Minimap Zoom", "小地图缩放倍率",
                "Pixels per terrain tile on the corner minimap.",
                "小地图每个地形格对应的屏幕像素倍率。",
                new AcceptableValueRange<float>(0.8f, 5.0f));
            _minimapOpacity = BindOpt(S5, S5Z, "MinimapOpacity", 0.50f, 50,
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
            _quickMapOpacity = BindOpt(S5, S5Z, "QuickMapOpacity", 0.50f, 10,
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

        }
    }
}
