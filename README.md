# Silksong Collectible Map

[![CI](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml/badge.svg)](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/ghideinm/silksong_collectible_map?display_name=tag)](https://github.com/ghideinm/silksong_collectible_map/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![BepInEx 5](https://img.shields.io/badge/BepInEx-5.x-orange.svg)](https://github.com/BepInEx/BepInEx)
[![Nexus Mods](https://img.shields.io/badge/Nexus_Mods-1529-DA8E35?logo=nexusmods&logoColor=white)](https://www.nexusmods.com/hollowknightsilksong/mods/1529)
[![Thunderstore](https://img.shields.io/badge/Thunderstore-GHideInM-23A8E0?logo=thunderstore&logoColor=white)](https://thunderstore.io/c/hollow-knight-silksong/p/GHideInM/SilksongRealTerrainMap/)
[![Bilibili](https://img.shields.io/badge/Bilibili-%E4%B8%AA%E4%BA%BA%E4%B8%BB%E9%A1%B5-FB7299?logo=bilibili&logoColor=white)](https://space.bilibili.com/398692528)

**简体中文** | [English](README.en.md)

《空洞骑士：丝之歌（Hollow Knight: Silksong）》真实物理地形全收集地图 BepInEx 5 插件——**纯 C# 跨平台**，零外部脚本、零外置贴图包、零收集物硬编码表，兼容 Windows / Linux 原生 / Steam Deck & Proton，并在游戏更新或推出 DLC 时自动在后台重建地形缓存。

---

## 核心特性

- **无缝融合原版大地图 & 5 色图钉**：保留原版区域总览与翻页操作，放大平滑进入高清拼接的真实物理地形（按原版区域权威配色），直接复用原版 5 色图钉菜单与库存计数，插钉时自动置顶游标并临时隐藏干扰图标。
- **全收集与原生图标覆盖**：动态显示大黄蜂罗盘、死亡丝茧（悬停显示房间与念珠数）、主/支线任务标记、车站/商人/温泉图标、全部收集物与长椅（含室内长椅门口投射），以及**已接取祈愿目标点**与**可钓鱼区域/鱼饵与渔获清单**。
- **动态暗墙/机关门 & 双迷雾滑块**：实时追踪并渲染可破坏墙与机关门，打通后同步隐藏；支持独立调节「未进入房间」与「未购图区域」不透明度，并为离屏任务、丝茧与自定义信标贴附边缘方向箭头。
- **角落实时小地图 & 快捷预览**：与原版血条/灵丝 HUD 同步显隐，回血、冲刺、技能、工具与坐长椅全程稳定零闪烁；支持 4 角落停靠、3 种边框风格、3 档迷雾画质、房间剩余计数与探索足迹。
- **丝绸光波双向切换图层**：无需额外按钮或冗余热键，手柄双摇杆水平捏合/拉扯、键鼠在缩放边界继续滚轮/按住 `+-` 即可在「原版手绘 ↔ 真实地形」间平滑切换，快捷预览自动跟随；保持单一光标互斥。
- **16:9 实景悬停预览 & 安全传送**：进房后台抓拍长椅、收集物与未探索出口实景缩略图；支持「仅长椅 / 全图标 / 任意空降」3 档安全传送（含室内长椅直传、坐姿自动起身与防卡墙落点校准），连按确认键可临时解锁传送，长按确认键可循环切换迷雾模式。
- **语言解耦 & 自动建包**：地图界面与 F1 配置面板语言可独立切换（自动 / 英文 / 中文）；首次启动或游戏更新后在后台自动重建缓存并热重载，兼顾第三方 Mod 兼容性。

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
3. 启动游戏即可。首次进入时插件会在后台自动解析本地游戏资源并生成地形缓存（带进度条），无需任何手工脚本。

---

## 快捷键与手柄操作（大地图放大态）

| 操作 | 键盘 / 鼠标 | 手柄 |
| :--- | :--- | :--- |
| 平移地图 | 鼠标左键拖拽 / 游戏内移动键 / 方向键 | 左摇杆 / 十字键 |
| 缩放地图 | 鼠标滚轮 / `+` `-` | 右摇杆上下 |
| 居中大黄蜂 | `Space` | `MenuSuper` |
| 传送 / 连点临时解锁 / 打开原版图钉菜单 | 短按左键 / `Enter` / `Z`（空地 4 连点解锁仅限左键/`Enter`，空地 `Z` 保留给图钉菜单） | 短按 `A`（图标 3 连点解锁，空地直接打开图钉菜单） |
| 循环切换迷雾 / 透视模式 | 长按左键（不拖拽）或 `Enter` / `Z`（蓄力环） | 长按 `A`（蓄力环） |
| 切换原版手绘 ↔ 真实地形 | 最低倍率继续向下连滚 4 格或按住 `-` 切原版；原版态向上连滚 3 格或按住 `+` 切回 | 双摇杆水平向内捏合切原版；向外拉扯切回真实地形 |
| 插 / 清除自定义信标 | 鼠标右键 / `B` | `R3`（右摇杆按下） |
| 缩回原版区域总览 | `Esc` | `B`（取消） |
| 开关角落小地图（全局） | `F9` | — |
| 打开配置面板（全局） | `F1` | — |

---

## 常见问题（FAQ）

- **Linux / Steam Deck 下按 `F1` 中文配置名显示为方块（`口口口`）？**
  - 这是 Steam Linux `pressure-vessel` 容器隔离系统字体导致的 Unity IMGUI 已知限制。在 `F1` 中将 `Map UI Language` 设为 `Chinese`、`F1 Menu Language` 设为 `English`，即可保留地图中文并让 F1 面板清晰无乱码。
- **更新游戏或安装 DLC 后地图缺失新房间？**
  - 插件默认开启自动重建，检测到游戏资源变更时会自动在后台重建缓存；也可在 `F1` 的 `06. 缓存与性能`（`06. Cache & Performance`）中勾选立即重建。

---

## 开发者与架构文档

默认通过公开 NuGet 包编译，**无需本机安装游戏本体即可构建与测试**：

```bash
dotnet build SilksongCollectibleMap.sln -c Release          # 编译（零警告即错误）
dotnet test SilksongCollectibleMap.sln -c Release           # 运行 xUnit 单元测试
dotnet format SilksongCollectibleMap.sln --verify-no-changes # 校验代码格式
dotnet build src/SilksongCollectibleMap/SilksongCollectibleMap.csproj -c Release -t:PackageRelease # 打包至 dist/
```

- 架构、目录树、模块边界与设计原则：[docs/architecture.md](docs/architecture.md)（[English](docs/architecture.en.md)）
- 贡献指南与发版流程：[CONTRIBUTING.md](CONTRIBUTING.md)
- 更新日志：[CHANGELOG.md](CHANGELOG.md)

---

## 排错与反馈

遇到建包失败、地图异常或 Mod 冲突时，请参阅 [SUPPORT.md](SUPPORT.md) 的 30 秒自助排查清单与 AI Agent 一键诊断提示词。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
