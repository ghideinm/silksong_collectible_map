# Silksong Collectible Map

[![CI](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml/badge.svg)](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/ghideinm/silksong_collectible_map?display_name=tag)](https://github.com/ghideinm/silksong_collectible_map/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![BepInEx 5](https://img.shields.io/badge/BepInEx-5.x-orange.svg)](https://github.com/BepInEx/BepInEx)
[![Nexus Mods](https://img.shields.io/badge/Nexus_Mods-1529-DA8E35?logo=nexusmods&logoColor=white)](https://www.nexusmods.com/hollowknightsilksong/mods/1529)
[![Thunderstore](https://img.shields.io/badge/Thunderstore-GHideInM-23A8E0?logo=thunderstore&logoColor=white)](https://thunderstore.io/c/hollow-knight-silksong/p/GHideInM/SilksongRealTerrainMap/)
[![Bilibili](https://img.shields.io/badge/Bilibili-%E4%B8%AA%E4%BA%BA%E4%B8%BB%E9%A1%B5-FB7299?logo=bilibili&logoColor=white)](https://space.bilibili.com/398692528)

**简体中文** | [English](README.en.md)

《空洞骑士：丝之歌（Hollow Knight: Silksong）》真实物理地形全收集地图 BepInEx 插件——**纯 C# 跨平台**，零外部脚本、零外置贴图包、零静态收集物硬编码表，兼容 Windows / Linux 原生 / Steam Deck & Proton，并在游戏更新或推出 DLC 时自动在后台重建地形缓存。

---

## 核心特性

- **无缝融合原版大地图 & 5 色图钉菜单**：1x 概览完整保留游戏原版 `Wide Map` 区域方块总览与翻页滑动；放大零闪屏平滑进入 `1x / 2x / 3x` 高清拼接真实物理地形（优先按游戏原版 `MapZone` 归属权威配色，消除跨区边缘房错色），直接复用原版 5 色 `MapMarkerMenu`（选色、库存计数与 `placedMarkers` 双向同步，进入图钉模式时自动置顶居中白菱形游标并临时隐藏其他干扰图标、退出即恢复），按 `Esc / B` 平滑淡出回 `Wide Map`。
- **原版原生图标全覆盖（零硬编码表）**：动态提取游戏原版 `tk2dSprite` 大黄蜂罗盘图标、死亡丝茧（`Shade_Pin`，悬停显示房间与内含念珠数）、全部激活的主/支线任务图钉（`QuestMapMarker`）、钟道车站 / 传运站 / 商人 / 温泉（`MapPin`）、玩家自插图钉、全收集物与长椅，并在主地图门口自动投射室内子房间长椅（`ShowIndoorBenchesOnMainMap`）；支持按房聚合高亮**已接取且未完成祈愿的目标怪物、尸体掉落与任务拾取点**（`ShowActiveWishTargets`，单子目标达标或可交付即自动隐藏）以及**可钓鱼区域与所需鱼饵/渔获清单**（`ShowFishingSpots`，已钓获自动打勾），自动兼容后续 DLC。
- **动态暗墙/机关门图层 & 双迷雾滑块**：实时追踪并渲染可破坏墙与机关门，打通后在大地图、快捷预览与小地图中同步隐藏；支持独立调节「未进入房间不透明度」与「未购图区域不透明度」，并在大地图视口边缘为离屏任务、死亡丝茧与自定义信标贴附方向箭头。
- **角落实时小地图 & 快捷预览图**：采用「极简黑名单 + 原版血条/灵丝 HUD 同步」显隐机制，回血（绑定灵丝）、冲刺、技能、工具与坐长椅全程稳显零闪烁，过场/商店/菜单随血条自动隐藏；支持 4 角落停靠（`TopLeft` 自动避让血量与灵丝 HUD）、3 种边框风格（经典细框 / 丝绸四角标 / 无边框漂浮）、3 档 GPU `SoftMask` 迷雾画质、实时房间剩余数与丝绸探索足迹。
- **丝绸光波双向平滑切换原版手绘 ↔ 真实地形**：零额外界面按钮与冗余热键——手柄采用**对称双摇杆水平捏合/拉扯**（向内捏合 `0.35s` 切至原版手绘、向外拉扯 `0.35s` 切回真实地形，任意缩放随时可切且彻底不干扰原版右摇杆快速平移）；键鼠在最低倍率继续拉远（滚轮向下连滚 4 格 / 按住 `-` `0.52s`）切至原版手绘、原版态向上放大（滚轮向上连滚 3 格 / 按住 `+` `0.48s`）切回真实地形，搭配 `0.42s` SmoothStep 交叉淡入淡出与银白丝绸光波扩散/收束动画，附带冷却防抖与松手防弹跳保护，且快捷预览地图自动跟随大地图当前图层模式（F1 `01. 常规与语言` 仍保留独立的 `UseVanillaFullMap` / `UseVanillaQuickMap` 永久开关）；大地图严格保持单光标互斥（手柄/键盘态仅显示中心十字准星、鼠标态仅显示系统指针）。
- **16:9 实景悬停预览卡 & 意图驱动交互**：进房后台无感离屏抓拍长椅、收集物与**未探索出口**的 16:9 实景缩略图（悬停青色出口菱形可查看目标房间与实景）；支持「仅长椅 / 全图标 / 任意空降」3 档安全传送（含室内长椅一步直传、坐姿长椅自动起身防回弹、离岛自动居中与防卡墙落点校准），对着未解锁长椅/收集物连按 3 次确认、或在房间空地用**鼠标左键 / `Enter`** 连按 4 次即可**本次游戏临时解锁**（空地短按 `Z` / 手柄 `A` 保留给原版 5 色图钉菜单，互不冲突），长按确认键（`0.65s` 圆形蓄力环）可自然循环切换迷雾模式。
- **地图语言与 F1 面板语言独立解耦**：`Map UI Language` 与 `F1 Menu Language` 均支持 `Auto / English / Chinese` 实时热切。
- **纯 C# 后台建包与第三方 Mod 兼容**：首次运行、检测到游戏资源版本变化或切换清晰度档位时，自动在后台线程解析场景资源并带进度条热重载；内置 `Image.sprite` 赋值异常隔离与延迟 UI 初始化，兼容修改原生贴图的第三方 Mod。

---

## 玩家安装指南

### 前置要求

1. **BepInEx 5.x**（适用于 Hollow Knight: Silksong）
2. *（可选，强烈推荐）* **[BepInEx ConfigurationManager](https://github.com/BepInEx/BepInEx.ConfigurationManager)**：用于在游戏中按 `F1` 可视化调整全部配置项。

### 安装步骤

1. 从 [GitHub Releases](https://github.com/ghideinm/silksong_collectible_map/releases) 下载最新 `SilksongCollectibleMap-v*.zip`。
2. 直接解压到《空洞骑士：丝之歌》游戏根目录，确保目录结构如下：
   ```text
   Hollow Knight Silksong/
   └── BepInEx/
       └── plugins/
           └── SilksongCollectibleMap/
               ├── SilksongCollectibleMap.dll
               └── AssetsTools.NET.dll
   ```
3. 启动游戏即可。首次进入时插件会在后台自动解析本地游戏资源并生成地形缓存（右上角/屏幕提示带进度条），无需任何手工脚本。

---

## 快捷键与手柄操作（大地图放大态）

| 操作 | 键盘 / 鼠标 | 手柄 |
| :--- | :--- | :--- |
| 平移地图 | 鼠标左键拖拽 / 游戏内移动键 / 方向键 | 左摇杆 / 十字键 |
| 缩放地图 | 鼠标滚轮 / `+` `-` | 右摇杆上下 |
| 居中大黄蜂 | `Space` | `MenuSuper` |
| 传送 / 连点临时解锁 / 打开原版图钉菜单 | 短按左键 / `Enter` / 确认键（默认 `Z`；空地 4 连点解锁任意空降仅限鼠标左键 / `Enter`，空地按 `Z` 始终打开原版图钉菜单） | 短按 `A`（`MenuSubmit`；图标 3 连点临时解锁，空地直接打开原版图钉菜单） |
| 循环切换迷雾 / 透视模式 | **长按左键（不拖拽）或 `Enter` / `Z`（`0.65s` 圆形蓄力环）** | **长按 `A`（`0.65s` 圆形蓄力环）** |
| 原版手绘大地图 ↔ 真实地形切换 | 缩至最低倍率后向下连滚 4 格或按住 `-` `0.52s` 淡出至原版手绘；原版态向上连滚 3 格或按住 `+` `0.48s` 淡入真实地形（`0.42s` 丝绸光波交叉淡入淡出，快捷预览自动跟随） | **双摇杆水平向内捏合**（左摇杆向右 + 右摇杆向左 `0.35s`）切至原版手绘；**双摇杆水平向外拉扯**（左摇杆向左 + 右摇杆向右 `0.35s`）切回真实地形 |
| 插 / 清除自定义信标 | 鼠标右键 / `B` | `R3`（右摇杆按下 / 挑衅） |
| 缩回原版区域总览（Wide Map） | `Esc` | `B`（取消） |
| 开关角落小地图（全局） | `F9` | — |
| 打开配置面板（全局） | `F1` | — |

---

## 常见问题（FAQ）

- **Linux / Steam Deck 下按 `F1` 中文配置名显示为方块（`口口口`）？**
  - 这是 Steam Linux `pressure-vessel` 容器隔离系统字体导致的 Unity IMGUI 已知限制。只需在 `F1` 中将 `Map UI Language` 设为 `Chinese`、将 `F1 Menu Language` 设为 `English`，即可让游戏内地图全部显示高清中文，同时 F1 面板清爽无乱码。
- **更新游戏或安装 DLC 后地图缺失新房间？**
  - 插件默认开启 `Auto Rebuild on Game Update`（`AutoRebuildOnGameUpdate` / `游戏更新时自动重建底包`），检测到 `catalog.hash` 变动时会自动后台重建；也可在 F1 的 `06. Cache & Performance`（`06. 缓存与性能`）分组里勾选 `Rebuild Terrain Cache Now`（`ManualRebuildNow` / `立即重建地形底包（触发）`）手动重建。

---

## 项目结构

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
├── src/
│   └── SilksongCollectibleMap/
│       ├── SilksongCollectibleMap.csproj
│       ├── Plugin.cs                         # 插件生命周期、延迟 UI 初始化、平滑缩放与主循环调度
│       ├── Plugin.Config.cs                  # 6 大分组中英双语 F1 配置项绑定与热切回调
│       ├── Plugin.FullMap.cs                 # 大地图键鼠与全手柄交互调度
│       ├── Plugin.GuiStyles.cs               # 字体探测、HUD 度量与冷启动兜底提示
│       ├── Plugin.Hooks.cs                   # Harmony 钩子（零闪屏 ZoomIn / 平滑 ZoomOut / 图钉菜单复用）
│       ├── Plugin.Rebuild.cs                 # 后台地形缓存重建调度、进度上报与热重载
│       ├── Core/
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
│       │   ├── TerrainCacheBuilder.Collectibles.cs # 纯 C# 收集物与迷途跳蚤提取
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
    └── SilksongCollectibleMap.Tests/         # xUnit 单元测试与全图审计（地形分类、长椅/收集物、传送规则、本地化等）
```

---

## 开发者构建、测试与打包

默认直接通过公开 NuGet（`Silksong.GameLibs` + `BepInEx.Core` + `UnityEngine.Modules`）编译，**无需本机安装游戏本体即可完整编译、测试与打包**：

```bash
# 编译 Release（零警告即错误）
dotnet build SilksongCollectibleMap.sln -c Release

# 运行 xUnit 单元测试
dotnet test SilksongCollectibleMap.sln -c Release

# 检查 / 自动修复 C# 代码格式
dotnet format SilksongCollectibleMap.sln --verify-no-changes
dotnet format SilksongCollectibleMap.sln

# 一键打包可直接分发的 BepInEx Release ZIP（输出至 dist/）
dotnet build src/SilksongCollectibleMap/SilksongCollectibleMap.csproj -c Release -t:PackageRelease
```

如需针对本机 Steam 游戏目录中的本地 DLL 编译，传入 `-p:UseLocalGameLibs=true`（可选配合环境变量 `SILKSONG_GAME_DIR`）即可。更多开发与提交流程请参阅 [CONTRIBUTING.md](CONTRIBUTING.md) 与 [CHANGELOG.md](CHANGELOG.md)。

---

## 排错与反馈

遇到启动建包失败、地图异常或 Mod 冲突时，请参阅 [SUPPORT.md](SUPPORT.md) 的 30 秒自助排查清单；如果你本机装有 AI 编程助手（Claude Code / Codex / Cursor / Antigravity 等），也可以直接复制其中的 **AI Agent 一键诊断提示词**，让 Agent 自动脱敏采集 BepInEx / Unity 日志并提交 GitHub Issue。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
