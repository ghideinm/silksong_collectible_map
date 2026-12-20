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

- **无缝融合原版大地图**：1x 概览完整保留游戏原版 `Wide Map` 区域方块总览与翻页滑动；放大零闪屏平滑进入 `1x / 2x / 3x` 高清拼接真实物理地形，按 `Esc / B` 平滑淡出回 `Wide Map`。
- **原版原生图标全覆盖（零硬编码表）**：动态提取游戏原版 `tk2dSprite` 大黄蜂罗盘图标、死亡丝茧（`Shade_Pin`，悬停显示房间与内含念珠数）、全部激活的主/支线任务图钉（`QuestMapMarker`）、钟道车站 / 传运站 / 商人 / 温泉（`MapPin`）、玩家自插图钉（`placedMarkers`）、全收集物与长椅，自动兼容后续 DLC。
- **视野外边缘指向箭头**：大地图上当死亡丝茧、激活任务或自定义信标位于当前视野外时，自动在视口边缘贴附带方向的原生图标箭头。
- **角落实时小地图 & 快捷预览图**：支持 4 角落停靠（`TopLeft` 自动避让血量与灵丝 HUD）、3 种边框风格（经典细框 / 丝绸四角标 / 无边框漂浮）、3 档 GPU `SoftMask` 迷雾画质、实时房间剩余数与丝绸探索足迹。
- **原版地图独立切换开关**：F1 `01. 常规与语言` 提供相互独立的 `UseVanillaFullMap`（切换为原版大地图）与 `UseVanillaQuickMap`（切换为原版快捷预览地图），开启任一项即完全交还该视图给原版逻辑（不影响另一视图与小地图；旧版 `ReplaceQuickMap = false` 会自动无感迁移）。
- **16:9 实景悬停预览卡 & 三档安全传送**：进房后台无感离屏抓拍实景缩略图，支持「仅长椅 / 全图标 / 任意空降」3 档传送模式，附带安全落点防卡墙计算、落地无敌保护与柔和金色丝绸边缘光晕。
- **地图语言与 F1 面板语言独立解耦**：`Map UI Language` 与 `F1 Menu Language` 均支持 `Auto / English / Chinese` 实时热切。
- **纯 C# 后台建包与热重载**：首次运行、检测到游戏资源版本变化或切换清晰度档位时，自动在后台线程解析场景资源并带进度条热重载。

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

> **配置文件迁移说明**：若你曾使用早期本地开发版（`local.silksong.collectiblemap.cfg`），插件会在首次启动时自动复制并迁移到新配置文件 `BepInEx/config/io.github.ghideinm.silksong.collectiblemap.cfg`。

---

## 快捷键与手柄操作（大地图放大态）

| 操作 | 键盘 / 鼠标 | 手柄 |
| :--- | :--- | :--- |
| 平移地图 | 鼠标左键拖拽 / `WASD` / 方向键 | 左摇杆 / 十字键 |
| 缩放地图 | 鼠标滚轮 / `+` `-` | 右摇杆上下 |
| 居中大黄蜂 | `Space` | `MenuSuper` |
| 传送到悬停目标 / 空降 | 左键点击 / `Enter` / `T` | `A`（确认 / 跳跃） |
| 切换迷雾 / 透视模式 | `G` | `X`（攻击） |
| 切换传送权限档位 | `V` | `RT`（冲刺） |
| 插 / 清除自定义信标 | 鼠标右键 / `B` | `R3`（右摇杆按下 / 挑衅） |
| 缩回原版区域总览（Wide Map） | `Esc` | `B`（取消） |
| 开关角落小地图（全局） | `F9` | — |
| 打开配置面板（全局） | `F1` | — |

---

## 常见问题（FAQ）

- **Linux / Steam Deck 下按 `F1` 中文配置名显示为方块（`口口口`）？**
  - 这是 Steam Linux `pressure-vessel` 容器隔离系统字体导致的 Unity IMGUI 已知限制。只需在 `F1` 中将 `Map UI Language` 设为 `Chinese`、将 `F1 Menu Language` 设为 `English`，即可让游戏内地图全部显示高清中文，同时 F1 面板清爽无乱码。
- **更新游戏或安装 DLC 后地图缺失新房间？**
  - 插件默认开启 `Auto Rebuild On Update`，检测到 `catalog.hash` 变动时会自动后台重建；也可在 F1 的 `Cache & Performance` 分组里一键手动触发重建。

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
│       ├── Plugin.cs                         # 插件生命周期、配置项绑定、平滑缩放与重建调度
│       ├── Plugin.FullMap.cs                 # 大地图键鼠与全手柄交互调度
│       ├── Plugin.GuiStyles.cs               # 字体探测、HUD 度量与冷启动兜底提示
│       ├── Plugin.Hooks.cs                   # Harmony 钩子（零闪屏 ZoomIn / 平滑 ZoomOut）
│       ├── Core/
│       │   ├── FogMaskCodec.cs               # 纯 C# RLE 编解码、Gamma 迷雾与面板描边算法
│       │   ├── Localization.cs               # 中英单语动态热切与 ConfigurationManager 刷新
│       │   ├── MapData.cs                    # 地图索引数据结构与 Alpha8 迷雾纹理管理
│       │   ├── MapOverrideRules.cs           # 原版大地图/快捷预览独立开关与旧配置迁移规则
│       │   ├── MinimapVisibilityRules.cs     # 角落小地图冲刺/过场显隐规则
│       │   └── PngWriter.cs                  # 零依赖纯 C# 后台线程 PNG 编码器
│       ├── Interop/
│       │   └── GameReflection.cs             # 游戏反射成员集中注册表与启动健康自检
│       ├── Tracking/
│       │   ├── GameStateTracker.cs           # 探索进度、收集物状态与刷新主流程
│       │   ├── GameStateTracker.Sprites.cs   # 原生 tk2d/UI 图标提取与程序化兜底图标
│       │   ├── GameStateTracker.NativePins.cs # 空间投影、任务图钉、原生 POI、自插图钉与丝茧
│       │   └── GameStateTracker.Persistence.cs # SceneData 快照与 PlayerData 条件求值
│       ├── Terrain/
│       │   ├── TerrainCacheBuilder.cs        # 纯 C# 跨平台底包重建流水线与安全落点计算
│       │   ├── TerrainCacheBuilder.Models.cs # 区域配色表、过滤规则与内部数据结构
│       │   ├── TerrainCacheBuilder.Extractor.cs # AssetsTools.NET 场景资源包并行解析
│       │   ├── TerrainCacheBuilder.Collectibles.cs # 纯 C# 收集物与迷途跳蚤提取
│       │   └── TerrainCacheBuilder.LayoutAndRender.cs # 图拉普拉斯 CG 拼接、分块渲染与 RLE
│       ├── Services/
│       │   ├── PreviewCaptureService.cs      # 进房无感离屏实景抓拍与 O(1) LRU 缓存
│       │   └── TeleportService.cs            # 安全跨房传送、落地无敌保护与边缘光晕
│       └── UI/
│           ├── NativeMapCanvas.cs            # 原生 HudCamera Canvas、SoftMask 合成与边缘箭头
│           ├── NativeMapCanvas.FullMap.cs    # 大地图渲染、实景悬停预览卡与极简底栏
│           └── NativeMapCanvas.MiniAndQuick.cs # 快捷预览图、角落小地图与重建进度条
└── tests/
    └── SilksongCollectibleMap.Tests/         # xUnit 单元测试（PNG 编码、RLE/迷雾算法、本地化等）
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
