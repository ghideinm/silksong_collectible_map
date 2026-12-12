# SilksongCollectibleMap

Hollow Knight: Silksong 真实地形全收集地图 BepInEx 插件（纯 C# 跨平台，兼容 Windows / Linux Proton / Linux 原生）。

## 目录结构

```text
SilksongCollectibleMap/
├── .editorconfig                         # C# 编程风格与 Roslyn 分析器规范
├── .husky/                               # Git hooks (pre-commit + commit-msg)
├── commitlint.config.cjs                 # Conventional Commits 校验规则
├── Directory.Build.props                 # 统一编译配置（零警告即错误、跨平台游戏路径自动探测）
├── SilksongCollectibleMap.sln            # .NET 解决方案
├── data/
│   └── world_collectibles.json           # 收集物点位数据源
└── src/
    └── SilksongCollectibleMap/
        ├── SilksongCollectibleMap.csproj
        ├── Plugin.cs                             # 插件生命周期、配置项与后台底包热重载调度
        ├── Plugin.Hooks.cs                       # Harmony 钩子与原版地图隐藏/恢复
        ├── Plugin.GuiStyles.cs                   # 中文字体探测、GUIStyle 缓存与 HiDPI 缩放
        ├── Plugin.FullMap.cs                     # 真实地形大地图渲染、交互控制、悬浮预览与底部 HUD
        ├── Plugin.MiniAndQuickMap.cs             # 地图预览（Quick Map）与右上角小地图渲染
        ├── TerrainCacheBuilder.cs                # 纯 C# 跨平台底包重建流水线与安全传送落点计算
        ├── TerrainCacheBuilder.Models.cs         # 区域配色表、过滤列表与内部数据结构
        ├── TerrainCacheBuilder.Extractor.cs      # AssetsTools.NET 场景资源包并行解析
        ├── TerrainCacheBuilder.LayoutAndRender.cs # 图拉普拉斯 CG 拼接、1x 地形渲染与迷雾 RLE
        ├── PngWriter.cs                          # 零依赖纯 C# 后台线程 PNG 编码器
        ├── MapData.cs                            # 地图索引数据结构与迷雾纹理管理
        ├── GameStateTracker.cs                   # 探索进度、收集物状态、原生物品图标提取与资源释放
        └── TeleportService.cs                    # 地图传送与提示条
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
- `commit-msg`：强制遵循 Conventional Commits，例如：
  - `feat: add pure C# terrain cache builder`
  - `fix(map): clamp camera bounds on reload`
  - `chore: configure husky and commitlint`
