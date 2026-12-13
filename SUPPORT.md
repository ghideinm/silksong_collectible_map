# 支持与排错指南 / Support & Troubleshooting

感谢使用 **Silksong Collectible Map**！在提交 Issue 之前，可以先用 30 秒对照下面的自助排查清单，绝大多数安装与环境问题都能立刻解决。

---

## 1. 求助渠道分流 / Where to Get Help

- **使用咨询 / 建议交流**：欢迎前往 [B 站个人主页](https://space.bilibili.com/398692528) 评论或私信交流，或提交 [Feature Request](https://github.com/ghideinm/silksong_collectible_map/issues/new?template=feature_request.yml)。
- **确认是 Bug / 崩溃 / 画面异常**：请通过 [Bug Report 模板](https://github.com/ghideinm/silksong_collectible_map/issues/new?template=bug_report.yml) 提交，并附上日志片段以便快速定位。

---

## 2. 30 秒自助排查清单 / Quick Checklist

### ① 确认插件目录与依赖完整
请确认已正确安装 **BepInEx 5.x**，且游戏目录下存在以下两个核心文件（缺一不可）：

```text
Hollow Knight Silksong/
└── BepInEx/
    └── plugins/
        └── SilksongCollectibleMap/
            ├── SilksongCollectibleMap.dll
            └── AssetsTools.NET.dll
```

### ② 检查 `BepInEx/LogOutput.log` 启动状态
正常启动后，日志中应依次看到以下三条关键信息：

```text
[SilksongCollectibleMap] Reflection health check OK (39/39 bindings verified).
[真实地形地图] 底包加载成功: ...
[SilksongCollectibleMap v...] Initialized. Press M/Y in map to toggle vanilla, F9 for minimap, F1 for config.
```

- 如果出现 `Missing ... required game reflection binding(s)` 警告，通常表示游戏刚刚推送了较大版本更新，请附上完整日志提交 Bug Report。
- 首次启动会自动在后台解析游戏资源生成地形缓存（带实时进度条），请耐心等待建包完成。

### ③ 高频问题速查 / Common Issues

| 现象 | 原因与解决方法 |
| :--- | :--- |
| **Linux / Steam Deck 下按 `F1` 中文显示方块（`口口口`）** | Steam `pressure-vessel` 容器隔离系统字体导致 Unity IMGUI 缺字。建议安装原版英文 `ConfigurationManager`，并在 `F1` 中将 `Map UI Language` 设为 `Chinese`、`F1 Menu Language` 设为 `English`。 |
| **游戏更新或装了 DLC 后缺少新房间/收集物** | 插件默认开启 `Auto Rebuild On Update` 会自动检测 `catalog.hash` 重建；也可在 `F1` → `Cache & Performance` 手动勾选 `Manual Rebuild Now` 强制重建。 |
| **出现双小地图、大地图重叠或按键冲突** | 请检查是否同时安装了其他接管原版大地图或常驻小地图的 Mod；地图内可随时按 `M`（手柄 `Y`）临时切回原版手绘地图辅助排查。 |
| **旧版配置去哪了？** | 早期 `BepInEx/config/local.silksong.collectiblemap.cfg` 会在首次启动时自动复制迁移为 `io.github.ghideinm.silksong.collectiblemap.cfg`。 |

---

## 3. 提交高质量 Bug 报告 / Reporting a Bug

为了能最快复现并修复问题，提交 [Bug Report](https://github.com/ghideinm/silksong_collectible_map/issues/new?template=bug_report.yml) 时请尽量提供：

1. **Mod 版本号**（如 `2.2.0`）与 **游戏版本 / 平台**（Windows / Linux Proton / Linux 原生 / Steam Deck）
2. **复现步骤**（具体操作、所在房间名、键鼠还是手柄）
3. **`BepInEx/LogOutput.log` 中相关日志片段**（重点包含 `SilksongCollectibleMap`、`Warning`、`Error`、`Exception` 行）
4. 若为画面/图标错位问题，附上一张游戏内截图会极大加快排查速度。
