# 架构与设计说明

**简体中文** | [English](architecture.en.md)

本文面向开发者与贡献者，说明 `Silksong Collectible Map` 的整体架构、模块边界、数据流与核心交互设计原则。玩家向安装与使用说明请参阅 [README.md](../README.md)。

---

## 1. 核心架构原则

- **纯 C# 跨平台，零外部资产依赖**：无 Python/Shell 脚本、无预制贴图包、无收集物或坐标硬编码表，兼容 Windows / Linux 原生 / Steam Deck & Proton。
- **动态资产解析与后台热重载**：首次启动、检测到游戏资源版本（`catalog.hash`）变化、`SchemaVersion` 升级或切换清晰度档位时，在后台线程使用 `AssetsTools.NET` 解析本地 Addressables 场景与数据资产，生成地形底包并带进度条热重载。
- **`SchemaVersion` 升级纪律**：仅在底包字段结构或渲染配色真正变化时手动 +1，单个正式发版最多递增 1 次，绝不回退。
- **零警告严格构建**：全解决方案启用 `TreatWarningsAsErrors=true` 与 `IDE0051`/`IDE0052` 检查，并通过公开 NuGet 包编译测试，无需本机安装游戏本体即可构建与跑通单元测试。

---

## 2. 数据流与模块协作

```mermaid
flowchart LR
    Assets["游戏本地 Addressables 资产"] --> Terrain["TerrainCacheBuilder<br/>(后台线程离线解析/拼接/RLE)"]
    Terrain --> Cache["地形底包与索引<br/>(MapData / PNG / 迷雾掩码)"]
    Runtime["游戏运行时状态<br/>(SceneData / PlayerData / tk2d)"] --> Tracker["GameStateTracker<br/>(进度/原生图标/祈愿/钓点)"]
    Cache --> Tracker
    Interop["Interop/GameReflection<br/>(反射注册表与健康自检)"] --> Tracker
    Interop --> Services["Services<br/>(Teleport / PreviewCapture)"]
    Tracker --> UI["UI/NativeMapCanvas<br/>(HudCamera Canvas / SoftMask)"]
    Services --> UI
    Core["Core<br/>(纯静态规则与编解码)"] --> Terrain
    Core --> Tracker
    Core --> UI
    Core --> Services
```

---

## 3. 项目目录结构

```text
silksong_collectible_map/
├── .editorconfig                             # C# 编程风格与 Roslyn 分析器规范
├── .gitattributes                            # 跨平台 LF 换行规范
├── .github/                                  # CI/CD 工作流与 Issue/PR 模板
├── .husky/                                   # Git hooks（pre-commit + commit-msg）
├── Directory.Build.props                     # 单一版本源、插件元数据与零警告严格构建配置
├── global.json                               # .NET SDK 版本锁定
├── nuget.config                              # NuGet + BepInEx 源配置
├── SilksongCollectibleMap.sln                # .NET 解决方案（插件 + 单元测试）
├── docs/
│   ├── architecture.md                       # 架构与设计说明（中文）
│   ├── architecture.en.md                    # 架构与设计说明（英文）
│   ├── e2e-test-plan.md                      # 真机 E2E 主测试套件（MTC-01 ~ MTC-42）
│   └── nexusmods.bbcode                      # Nexus Mods 双语介绍页
├── src/
│   └── SilksongCollectibleMap/
│       ├── SilksongCollectibleMap.csproj
│       ├── Plugin.cs                         # 插件生命周期、延迟 UI 初始化、平滑缩放与主循环调度
│       ├── Plugin.Config.cs                  # 6 大分组中英双语 F1 配置项绑定与热切回调
│       ├── Plugin.FullMap.cs                 # 大地图键鼠与全手柄交互调度
│       ├── Plugin.GuiStyles.cs               # 字体探测、HUD 度量与冷启动兜底提示
│       ├── Plugin.Hooks.cs                   # Harmony 钩子（零闪屏 ZoomIn / 平滑 ZoomOut / 图钉菜单复用）
│       ├── Plugin.Rebuild.cs                 # 后台地形缓存重建调度、进度上报与热重载
│       ├── Core/                             # 业务规则与核心数据结构（大多可直接单测；Localization/MapData 含 UnityEngine 依赖，TerrainAssetStore 管理 GPU 纹理生命周期）
│       │   ├── FogMaskCodec.cs               # 纯 C# RLE 编解码、Gamma 迷雾与面板描边算法
│       │   ├── FullMapGestureRules.cs        # 意图驱动确认键手势（连点解锁、长按迷雾蓄力与防误触规则）
│       │   ├── IndoorBenchResolver.cs        # 室内子房间长椅到主地图门口的投射匹配规则
│       │   ├── Localization.cs               # 中英单语动态热切与 ConfigurationManager 刷新
│       │   ├── MapData.cs                    # 地图索引数据结构与 Alpha8 迷雾纹理管理
│       │   ├── MapOverrideRules.cs           # 原版大地图/快捷预览开关、离岛自动居中与旧配置迁移规则
│       │   ├── MinimapVisibilityRules.cs     # 角落小地图极简黑名单与原版 HUD 同步显隐规则
│       │   ├── PngWriter.cs                  # 零依赖纯 C# 后台线程 PNG 编码器
│       │   ├── SpriteAssignGuard.cs          # 第三方 Image.sprite Hook 异常隔离与日志去重
│       │   ├── TeleportBenchRules.cs         # 坐姿长椅起身判定与传送前状态校验规则
│       │   └── WishAndFishingRules.cs        # 祈愿目标按房聚合与可钓鱼区域渔获格式化规则
│       ├── Interop/
│       │   └── GameReflection.cs             # 游戏反射成员集中注册表与启动健康自检
│       ├── Tracking/
│       │   ├── GameStateTracker.cs           # 探索进度、收集物状态与刷新主流程
│       │   ├── GameStateTracker.Sprites.cs   # 原生 tk2d/UI 图标提取与程序化兜底图标
│       │   ├── GameStateTracker.NativePins.cs # 空间投影、任务图钉、原生 POI、自插图钉与丝茧
│       │   ├── GameStateTracker.Persistence.cs # SceneData 快照与 PlayerData 条件求值
│       │   └── GameStateTracker.WishAndFishing.cs # 已接取祈愿目标点与可钓鱼区域实时追踪
│       ├── Terrain/
│       │   ├── TerrainCacheBuilder.cs        # 纯 C# 跨平台底包重建流水线与安全落点计算
│       │   ├── TerrainCacheBuilder.Models.cs # 区域配色表、过滤规则与内部数据结构
│       │   ├── TerrainCacheBuilder.Extractor.cs # AssetsTools.NET 场景资源包并行解析
│       │   ├── TerrainCacheBuilder.Collectibles.cs # 纯 C# 收集物、钓点、祈愿源与迷途跳蚤提取
│       │   └── TerrainCacheBuilder.LayoutAndRender.cs # 图拉普拉斯 CG 拼接、FFD 排版、分块渲染与 RLE
│       ├── Services/
│       │   ├── PreviewCaptureService.cs      # 进房无感离屏实景抓拍（含未探索出口）与 O(1) LRU 缓存
│       │   └── TeleportService.cs            # 安全跨房传送、坐姿长椅起身、落地无敌保护与边缘光晕
│       └── UI/
│           ├── NativeMapCanvas.cs            # 原生 HudCamera Canvas、SoftMask 合成、动态障碍图层与边缘箭头
│           ├── NativeMapCanvas.FullMap.cs    # 大地图渲染与 16:9 实景悬停预览卡
│           ├── NativeMapCanvas.MiniAndQuick.cs # 快捷预览图、角落小地图与重建进度条
│           └── NativeMapCanvas.Widgets.cs    # 通用 UGUI 面板、描边、圆环与图元辅助组件
└── tests/
    └── SilksongCollectibleMap.Tests/         # xUnit 单元测试与 LocalInstall_* 全图实机底包审计
```

---

## 4. 关键工程机制

### 4.1 地形底包与区域配色
- `TerrainCacheBuilder` 通过 `AssetsTools.NET` 并行读取场景包，按游戏原版 `MapZone` 归属权威配色，消除跨区边缘房错色问题。
- 使用图拉普拉斯（CG）拼接与 FFD 排版生成 `1x / 2x / 3x` 分块地形，并通过纯 C# `PngWriter` 与 `FogMaskCodec` 输出图像和 RLE 迷雾掩码。
- 动态提取长椅、收集物、可钓鱼区域（原生 `Reelbug.LureTypes`）与祈愿源（狩猎/尸体掉落/地面采集/叠加子场景祈愿），兼容后续游戏更新与 DLC。

### 4.2 反射集中管理与第三方 Mod 兼容
- 所有对游戏私有成员及跨版本可选字段的反射访问均集中注册于 `Interop/GameReflection.cs`，启动时自动执行健康自检。
- `Core/SpriteAssignGuard.cs` 隔离第三方 Mod Hook `Image.sprite` 引发的异常并做日志去重；结合延迟 UI 初始化降低加载期冲突概率。

### 4.3 原生 UI 与图钉菜单复用
- `UI/NativeMapCanvas*` 挂载在原版 `HudCamera` Canvas 上，利用 GPU `SoftMask` 合成迷雾并同步渲染动态暗墙/机关门图层。
- 直接复用原版 5 色 `MapMarkerMenu`（选色、库存计数与 `placedMarkers` 双向同步）；进入图钉模式时置顶居中白菱形游标并临时隐藏非图钉干扰图标，退出即恢复。

### 4.4 传送与 16:9 实景抓拍
- `Services/TeleportService.cs` 负责室内长椅直传、坐姿长椅安全起身防回弹、`Physics2D` 防卡墙落点校准、离岛自动居中与落地无敌保护。
- `Services/PreviewCaptureService.cs` 在进房时后台无感离屏抓拍长椅、收集物与未探索出口的 16:9 实景缩略图，并通过 O(1) LRU 缓存控制内存占用。

---

## 5. 核心交互设计哲学

1. **意图驱动、去快捷键化**：大地图绝不借用玩家可改键的战斗动作键（`Dash` / `Attack` / `Jump`），也不堆砌冗余叠加按钮。
2. **确认键三态手势**（`Core/FullMapGestureRules.cs`）：
   - 短按：传送 / 打开原版 5 色图钉菜单；
   - 连按（图标 3 次、空地左键/`Enter` 4 次）：本次游戏临时解锁对应传送档位（空地 `Z` / 手柄 `A` 保留给图钉菜单）；
   - 长按（`0.65s` 圆形 `Radial360` 蓄力环）：循环切换迷雾/透视模式。
3. **图层双向平滑切换**（真实地形 ↔ 原版手绘）：
   - 键鼠采用缩放过冲阈值（最小倍率向下连滚 4 格或按住 `-` `0.52s`；原版态向上连滚 3 格或按住 `+` `0.48s`）；
   - 手柄采用对称双摇杆水平捏合/拉扯（`0.35s` + 松手锁存），不干扰右摇杆快速平移；
   - 配合 `0.42s` SmoothStep 交叉淡入淡出与银白丝绸光波转场，快捷预览自动跟随大地图当前图层。
4. **单光标严格互斥**：手柄/键盘态仅显示中心十字准星并隐藏系统指针；真正移动鼠标时才显示系统指针并隐藏十字准星。
5. **小地图极简黑名单 + 原生 HUD 同步**（`Core/MinimapVisibilityRules.cs`）：跟随 `GameCameras.IsHudVisible` / `IsInCinematic` / `HudCanvas.IsVisible` / `HudGlobalHide.IsHidden`，避免在回血、冲刺、技能、工具和坐长椅时产生闪烁。

---

## 6. 测试与验证分层

- **纯逻辑单元测试**：覆盖 `Core/` 下的所有纯规则、地形分类、区域对比度、反射成员守卫等，可在无本地游戏环境的 CI 中完整通过。
- **全图实机底包审计（`LocalInstall_*`）**：在装有本地游戏的开发机上审计房间、长椅、收集物、钓点与祈愿源提取完整性；CI 无本地游戏时自动跳过。
- **真机 E2E 与视觉复核**：涉及 UI、动画、输入、光标、协程或渲染的改动，按 [e2e-test-plan.md](e2e-test-plan.md) 使用沙盒 60fps 录屏并抽帧目视核验。
