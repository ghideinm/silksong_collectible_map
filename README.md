# SilksongCollectibleMap (v2.2.0)

Hollow Knight: Silksong 真实地形全收集地图 BepInEx 插件（纯 C# 跨平台，零外部脚本依赖，兼容 Windows / Linux Proton / Linux 原生）。

## 核心特性

- **无缝融合原版大地图（方案 3A）**：缩小状态完整保留原版 `Wide Map` 区域方块总览与翻页滑动；放大零闪屏平滑进入 `1x / 2x / 3x` 高清拼接真实地形，按 `Esc / B` 平滑淡出回 `Wide Map`。
- **原版原生图标全覆盖**：动态提取游戏原版 `tk2dSprite` 大黄蜂罗盘图标、死亡丝茧（`Shade_Pin`，悬停显示房间与内含念珠数）、全部激活的主/支线任务图钉（`QuestMapMarker`）、钟道车站 / 传运站 / 商人 / 温泉（`MapPin`）、玩家自插图钉（`placedMarkers`）、697 项全收集物与长椅，**零硬编码表**，自动兼容后续 DLC。
- **视野外边缘指向箭头**：大地图上当死亡丝茧、激活任务或自定义信标位于当前视野外时，自动在视口边缘贴附带方向的原生图标箭头。
- **角落实时小地图 & 快捷预览图**：支持 4 角落停靠（`TopLeft` 自动避让血量与灵丝 HUD）、3 种边框风格（经典细框 / 丝绸四角标 / 无边框漂浮）、3 档 GPU `SoftMask` 迷雾画质、实时房间剩余数与丝绸探索足迹。
- **16:9 实景悬停预览卡 & 一键传送**：进房后台无感离屏抓拍实景缩略图，支持仅长椅 / 全图标 / 任意空降 3 档传送模式，附带落地无敌保护与柔和金色丝绸边缘光晕。
- **独立语言控制（地图 UI / F1 面板解耦）**：`Map UI Language` 与 `F1 Menu Language` 均支持 `Auto / English / Chinese` 实时热切，支持地图中文 + 原版英文 F1 并行无方块。
- **纯 C# 后台自动建包与热重载**：检测到游戏更新或切换清晰度档位时，自动在后台解析场景资源并带进度条热重载，无需任何 Python 或静态 JSON 依赖。

## 快捷键与手柄操作（大地图放大态）

| 操作 | 键盘 / 鼠标 | 手柄 |
| :--- | :--- | :--- |
| 平移地图 | 鼠标左键拖拽 / `WASD` / 方向键 | 左摇杆 / 十字键 |
| 缩放地图 | 鼠标滚轮 / `+` `-` | 右摇杆上下 |
| 居中大黄蜂 | `Space` / 点击右下角 `定位` | `MenuSuper` |
| 传送到悬停目标 / 空降 | 左键点击 / `Enter` / `T` | `A`（确认 / 跳跃） |
| 切换原版手绘 / 真实地形 | `M` / 点击右下角 `原版` | `Y`（`MenuExtra`） |
| 切换迷雾 / 透视模式 | `G` / 点击右下角 `原版雾` | `X`（攻击） |
| 切换传送权限档位 | `V` / 点击右下角 `长椅传` | `RT`（冲刺） |
| 插 / 清除自定义信标 | 鼠标右键 / `B` | `R3`（右摇杆按下 / 挑衅） |
| 缩回原版区域总览（Wide Map） | `Esc` | `B`（取消） |
| 开关角落小地图（全局） | `F9` | — |
| 打开配置面板（全局） | `F1` | — |

## 目录结构

```text
SilksongCollectibleMap/
├── .editorconfig                             # C# 编程风格与 Roslyn 分析器规范
├── .husky/                                   # Git hooks (pre-commit + commit-msg)
├── commitlint.config.cjs                     # Conventional Commits 校验规则
├── Directory.Build.props                     # 统一编译配置（零警告即错误、跨平台游戏路径自动探测）
├── SilksongCollectibleMap.sln                # .NET 解决方案
└── src/
    └── SilksongCollectibleMap/
        ├── SilksongCollectibleMap.csproj
        ├── Plugin.cs                         # 插件生命周期、独立双语配置项、平滑缩放与后台重建调度
        ├── Localization.cs                   # 中英纯单语动态热切与 ConfigurationManager 实时刷新
        ├── Plugin.Hooks.cs                   # Harmony 钩子（零闪屏 ZoomIn / 平滑 ZoomOut / 翻页同步）
        ├── Plugin.GuiStyles.cs               # 中文字体探测、原生 HUD 度量与冷启动回退提示
        ├── Plugin.FullMap.cs                 # 真实地形大地图键鼠与全手柄交互调度
        ├── NativeMapCanvas.cs                # 原生 HudCamera WorldSpace Canvas、SoftMask 合成与边缘箭头
        ├── NativeMapCanvas.FullMap.cs        # 大地图渲染、实景悬停预览卡、丝茧悬停与极简底部按钮
        ├── NativeMapCanvas.MiniAndQuick.cs   # 快捷预览图、角落小地图、重建进度条与落地光晕
        ├── PreviewCaptureService.cs          # 进房无感离屏实景抓拍与 O(1) LRU 缩略图缓存
        ├── TerrainCacheBuilder.cs            # 纯 C# 跨平台底包重建流水线（<=4096px 分块）与安全落点计算
        ├── TerrainCacheBuilder.Models.cs     # 区域配色表、过滤列表与内部数据结构
        ├── TerrainCacheBuilder.Extractor.cs  # AssetsTools.NET 场景资源包并行解析
        ├── TerrainCacheBuilder.Collectibles.cs # 纯 C# 收集物与迷途跳蚤提取（零静态 JSON 依赖）
        ├── TerrainCacheBuilder.LayoutAndRender.cs # 图拉普拉斯 CG 拼接、1x/2x/3x 分块地形渲染与迷雾 RLE
        ├── PngWriter.cs                      # 零依赖纯 C# 后台线程 PNG 编码器
        ├── MapData.cs                        # 地图索引数据结构与 Alpha8 迷雾掩码管理
        ├── GameStateTracker.cs               # 探索进度、收集物/任务/原生 POI/自插图钉/丝茧/大黄蜂提取
        └── TeleportService.cs                # 安全传送、落地无敌保护与提示条
```

## 构建与格式检查

可通过环境变量 `SILKSONG_GAME_DIR` 指定游戏目录（默认自动探测 Linux/Windows Steam 默认路径）：

```bash
# 编译 Release（零警告零错误）
dotnet build SilksongCollectibleMap.sln -c Release

# 检查代码格式
dotnet format SilksongCollectibleMap.sln --verify-no-changes

# 自动格式化代码
dotnet format SilksongCollectibleMap.sln
```

## Git Hooks & 提交规范

本项目使用 `husky` + `commitlint`（Conventional Commits）：

- `pre-commit`：自动执行 `dotnet format --verify-no-changes` 与 `dotnet build -c Release`，不通过则拦截提交；
- `commit-msg`：强制遵循 Conventional Commits。
