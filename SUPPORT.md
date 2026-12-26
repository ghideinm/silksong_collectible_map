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
[SilksongCollectibleMap] Reflection health check OK (116/116 bindings verified).
[真实地形地图] 底包加载成功: ...
[SilksongCollectibleMap v...] Awake 完成 (...); UI 将在 Start() 延迟初始化。Press F9 for minimap, F1 for config.
```

- 如果出现 `Missing ... required game reflection binding(s)` 警告，通常表示游戏刚刚推送了较大版本更新，请附上完整日志提交 Bug Report。
- 首次启动会自动在后台解析游戏资源生成地形缓存（带实时进度条），请耐心等待建包完成。

### ③ 高频问题速查 / Common Issues

| 现象 | 原因与解决方法 |
| :--- | :--- |
| **Linux / Steam Deck 下按 `F1` 中文显示方块（`口口口`）** | Steam `pressure-vessel` 容器隔离系统字体导致 Unity IMGUI 缺字。建议安装原版英文 `ConfigurationManager`，并在 `F1` 中将 `Map UI Language` 设为 `Chinese`、`F1 Menu Language` 设为 `English`。 |
| **游戏更新或装了 DLC 后缺少新房间/收集物** | 插件默认开启 `Auto Rebuild on Game Update`（`AutoRebuildOnGameUpdate`）会自动检测 `catalog.hash` 重建；也可在 `F1` → `06. Cache & Performance`（`06. 缓存与性能`）手动勾选 `Rebuild Terrain Cache Now`（`ManualRebuildNow`）强制重建。 |
| **出现双小地图、大地图重叠或按键冲突** | 请检查是否同时安装了其他接管原版大地图或常驻小地图的 Mod；可按 `F9` 临时隐藏小地图或在 `F1` 面板中排查冲突项。 |
| **旧版配置去哪了？** | 早期 `BepInEx/config/local.silksong.collectiblemap.cfg` 会在首次启动时自动复制迁移为 `io.github.ghideinm.silksong.collectiblemap.cfg`。 |

---

## 3. 提交高质量 Bug 报告 / Reporting a Bug

为了能最快复现并修复问题，提交 [Bug Report](https://github.com/ghideinm/silksong_collectible_map/issues/new?template=bug_report.yml) 时请尽量提供：

1. **Mod 版本号**（如 `2.4.0`）与 **游戏版本 / 平台**（Windows / Linux Proton / Linux 原生 / Steam Deck）
2. **复现步骤**（具体操作、所在房间名、键鼠还是手柄）
3. **`BepInEx/LogOutput.log` 中相关日志片段**（重点包含 `SilksongCollectibleMap`、`Warning`、`Error`、`Exception` 行）
4. 若为画面/图标错位问题，附上一张游戏内截图会极大加快排查速度。

---

## 4. 用 AI Agent 一键采集日志并自动提 Issue / Auto-Report via AI Agent

如果你本机正在使用支持终端/文件读取的 AI 编程助手（如 **Claude Code、Codex、Cursor、Antigravity、Gemini CLI** 等），直接把下面对应的提示词整段复制发给它，并补上一句你遇到的问题现象即可。Agent 会自动在本机提取脱敏后的 BepInEx / Unity 诊断日志，并帮你直接提交到本仓库的 GitHub Issues。

> **隐私与安全说明**：提示词已明确约束 Agent **只读取纯文本日志与元数据**，严禁上传任何游戏资源包（`.bundle` / `.assets`）、游戏本体 DLL、存档文件（`.dat`）或个人路径隐私，且提交前会先给你预览确认。

### 中文提示词（直接复制发给你的 Agent）

````markdown
请帮我排查《空洞骑士：丝之歌》Mod「Silksong Real-Terrain Collectible Map」的问题，并整理成规范的 GitHub Bug Issue 提交到 `ghideinm/silksong_collectible_map`。

我遇到的问题现象是：<在这里用一句话描述你的问题，例如：首次建包失败 / 打开地图卡死 / 某房间物品标记异常>

请按以下步骤只做**只读诊断采集**（不要修改游戏或 Mod 文件）：
1. **定位游戏目录**：自动查找 `Hollow Knight Silksong` 安装目录（Windows 默认 `C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong`，Linux 默认 `~/.local/share/Steam/steamapps/common/Hollow Knight Silksong`，也可检查 Steam `libraryfolders.vdf`；如未找到请先向我确认路径）。
2. **采集轻量级 Unity / BepInEx 诊断信息（仅纯文本/元数据）**：
   - 系统平台（Windows / Linux 原生 / Proton / Steam Deck）、游戏版本（如有）与场景包数量（仅统计 `Hollow Knight Silksong_Data/StreamingAssets/aa/*/scenes_scenes_scenes/*.bundle` 的文件个数与 `catalog.hash`，不要读取或上传任何 `.bundle` 文件）。
   - 已安装的 BepInEx 插件清单（仅列出 `BepInEx/plugins/` 下的目录名和 `.dll` 文件名，用于排查 Mod 冲突）。
   - `BepInEx/LogOutput.log` 关键片段：包含 BepInEx 版本、插件初始化、`Reflection health check`、`真实地形地图` / `真实地形重建` 进度与所有 `[Warning]` / `[Error]` / `Exception` 堆栈（重复行去重，控制在 ~150 行内）。
   - Unity `Player.log`（Windows 在 `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong\Player.log`，Linux 在 `~/.config/unity3d/Team Cherry/Hollow Knight Silksong/Player.log`）中与本 Mod 或崩溃/着色器/空引用相关的报错片段（如无报错可略过，最多 ~40 行）。
   - Mod 配置文件 `BepInEx/config/io.github.ghideinm.silksong.collectiblemap.cfg`（纯文本）。
   - 仅当 `BepInEx/plugins/SilksongCollectibleMap/data/terrain_index.json` 存在时，只读取顶层摘要字段（`schemaVersion`、`catalogHash`、`imgW`、`imgH`、`rooms.length`、`items.length`），**切勿**贴出完整 JSON。
3. **严格脱敏与安全红线**：
   - 将路径中的本机用户名（如 `C:\Users\<USER>`、`/home/<USER>`）和 Steam ID 替换为 `<REDACTED>`。
   - **严禁**上传或附带任何游戏资产文件（`.bundle` / `.assets`）、游戏/插件 `.dll` 或玩家存档（`.dat`）。
4. **先给我预览，确认后提交 GitHub Issue**：
   - 按 `ghideinm/silksong_collectible_map` 的 Bug Report 格式整理好标题（`[Bug]: ...`）和正文，先给我看一遍确认。
   - 我确认后，如果本机 `gh` CLI 已登录，请直接运行 `gh issue create --repo ghideinm/silksong_collectible_map --label bug --title "..." --body "..."` 提交并把 Issue 链接发给我；若未安装或未登录 `gh`，请输出可直接复制的 Markdown 正文和新建 Issue 链接 `https://github.com/ghideinm/silksong_collectible_map/issues/new?template=bug_report.yml`。
````

### English Prompt (Copy & Paste to Your AI Agent)

````markdown
Please help me diagnose an issue with the *Hollow Knight: Silksong* mod **Silksong Real-Terrain Collectible Map** and file a clean GitHub Bug Report to `ghideinm/silksong_collectible_map`.

Here is what happened: <Describe your issue in 1–2 sentences, e.g., cache rebuild failed / map softlocked / missing collectible pin in room X>

Please perform **read-only diagnostics** (do not modify any game or mod files):
1. **Locate the game folder**: Auto-detect `Hollow Knight Silksong` (Windows default `C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong`, Linux default `~/.local/share/Steam/steamapps/common/Hollow Knight Silksong`, or inspect Steam's `libraryfolders.vdf`; ask me if it is in a custom path).
2. **Collect lightweight Unity / BepInEx diagnostics (text & metadata ONLY)**:
   - OS/platform (Windows / Linux native / Proton / Steam Deck), game version (if visible), `catalog.hash`, and count of `Hollow Knight Silksong_Data/StreamingAssets/aa/*/scenes_scenes_scenes/*.bundle` files (count only — never read or upload `.bundle` files).
   - Installed BepInEx plugins list (folder and `.dll` names under `BepInEx/plugins/` to check for mod conflicts).
   - Relevant excerpts from `BepInEx/LogOutput.log`: BepInEx version, plugin init, `Reflection health check`, terrain rebuild lines, and all `[Warning]` / `[Error]` / `Exception` stack traces (deduplicated, capped at ~150 lines).
   - Relevant crash / exception / shader error lines (if any, max ~40 lines) from Unity `Player.log` (`%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong\Player.log` on Windows; `~/.config/unity3d/Team Cherry/Hollow Knight Silksong/Player.log` on Linux).
   - Mod config file `BepInEx/config/io.github.ghideinm.silksong.collectiblemap.cfg`.
   - If `BepInEx/plugins/SilksongCollectibleMap/data/terrain_index.json` exists, read ONLY top-level summary fields (`schemaVersion`, `catalogHash`, `imgW`, `imgH`, `rooms.length`, `items.length`) — never paste the full JSON.
3. **Strict redaction & privacy rules**:
   - Redact local OS usernames (`C:\Users\<USER>`, `/home/<USER>`) and Steam IDs to `<REDACTED>`.
   - **NEVER** upload or attach game assets (`.bundle` / `.assets`), `.dll` binaries, or save files (`.dat`).
4. **Preview first, then submit to GitHub**:
   - Show me the drafted `[Bug]: ...` title and body for confirmation.
   - Once confirmed, if `gh` CLI is authenticated, run `gh issue create --repo ghideinm/silksong_collectible_map --label bug --title "..." --body "..."` and return the issue URL; otherwise provide the ready-to-paste Markdown and direct link `https://github.com/ghideinm/silksong_collectible_map/issues/new?template=bug_report.yml`.
````
