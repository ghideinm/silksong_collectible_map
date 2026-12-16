# `Silksong Real-Terrain Collectible Map` 全功能主测试套件（Master E2E Test Catalog）

> **设计基线**：基于当前源码全面盘点（6 大配置分组、40+ 配置项、键鼠与 Xbox 手柄绑定、`TerrainCacheBuilder` / `GameStateTracker` / `TeleportService` / `PreviewCaptureService` / `NativeMapCanvas` / `Localization` / `Plugin.Hooks`）。
> **通用录制与日志门禁（适用于所有 `MTC-01` ~ `MTC-27`）**：
> - 全部用例遵循 `linux-game-e2e` 规范，跳过启动/选语言/标题/读档，仅对核心验证步骤执行 `record_start` → `record_stop`（单段 8–20 秒）。
> - **全局日志门禁**：`BepInEx/LogOutput.log` 中 `0` 条 `NullReferenceException` / `MissingMethodException` / `TargetInvocationException` / `[Error` / `Harmony Hook 挂载异常`。

---

## 一、套件总览（9 大模块 · 27 条核心用例）

| 套件 ID | 模块归属 | 用例范围 | P0 数量 | 核心目标 |
| :--- | :--- | :--- | :---: | :--- |
| **`S01`** | 启动、底包加载与版本重建 | `MTC-01` ~ `MTC-02` | 1 | 反射健康、纹理/索引加载、后台重建与中文字体 |
| **`S02`** | 大地图基础导航与视图切换 | `MTC-03` ~ `MTC-05` | 2 | WideMap↔FullMap 零闪屏、键鼠操控、相机记忆与外观 |
| **`S03`** | 迷雾规则、收集追踪与多维筛选 | `MTC-06` ~ `MTC-09` | 3 | 3 迷雾模式、5 分类、织者/纹章 `✓`、幕数与动态门控 |
| **`S04`** | 原版 `MapMarkerMenu` 图钉系统 | `MTC-10` ~ `MTC-14` | 3 | 完整复用、跨视图同步、虚空/DLC/9 颗耗尽/无图钉 |
| **`S05`** | 传送系统全矩阵与安全落地 | `MTC-15` ~ `MTC-17` | 2 | 4 传送模式×目标×触发仲裁、同/跨房传送、菜单防误传 |
| **`S06`** | 实景预览、信标与探索辅助 | `MTC-18` ~ `MTC-20` | 0 | 离屏抓拍预览、信标罗盘抵达自清、足迹/未探出口/连线 |
| **`S07`** | 角落小地图与快捷地图 | `MTC-21` ~ `MTC-23` | 2 | `F9` 开关、自动隐藏、4 角/风格/画质、站立/坐椅 `Tab` |
| **`S08`** | F1 配置隔离与双语本地化 | `MTC-24` ~ `MTC-25` | 1 | F1 键鼠防穿透、`UiLanguage`/`F1ConfigLanguage`、技术 ID |
| **`S09`** | 手柄（Xbox / Steam Deck）专项 | `MTC-26` ~ `MTC-27` | 2 | `uinput` 摇杆/按键全流程及 `MapMarkerMenu` 防串扰 |

---

## 二、改动模块 → 精准回归套件映射表（Change-to-Regression Matrix）

| 改动涉及的代码 / 模块 | 必跑回归套件（Targeted Regression） | 重点覆盖用例 |
| :--- | :--- | :--- |
| **`Plugin.Hooks.cs`**（Harmony 补丁、菜单生命周期、原版抑制） | **`S02` + `S04` + `S07(MTC-23)` + `S09(MTC-27)`** | `MTC-03`, `MTC-10`, `MTC-14`, `MTC-23`, `MTC-27` |
| **`Plugin.FullMap.cs`**（大地图键鼠/手柄输入、传送仲裁） | **`S02` + `S04` + `S05` + `S09`** | `MTC-04`, `MTC-10`, `MTC-15`, `MTC-26`, `MTC-27` |
| **`Services/TeleportService.cs`**（传送协程、安全落点、无敌、柔光） | **`S05` + `S02(MTC-03)` + `S07(MTC-21)`** | `MTC-15`, `MTC-16`, `MTC-17`, `MTC-21` |
| **`Tracking/GameStateTracker*.cs`**（收集判定、条件门控、原生图钉/POI/丝茧） | **`S03` + `S04(MTC-11~13)`** | `MTC-06` ~ `MTC-09`, `MTC-11`, `MTC-12`, `MTC-13` |
| **`Terrain/TerrainCacheBuilder*.cs` / `MapData.cs`**（底包构建、schema 升级、收集物提取） | **`S01` + `S03(MTC-08~09)` + `S04(MTC-12)`** | `MTC-01`, `MTC-02`, `MTC-08`, `MTC-09`, `MTC-12` |
| **`UI/NativeMapCanvas*.cs`**（全图/小地图/快捷图渲染、卡片、光环、轨迹） | **`S02` + `S06` + `S07` + `S04(MTC-10)`** | `MTC-03`, `MTC-10`, `MTC-18`, `MTC-20`, `MTC-21`~`MTC-23` |
| **`Services/PreviewCaptureService.cs`**（离屏实景抓拍、LRU 缓存） | **`S06(MTC-18)` + `S05(MTC-16)`** | `MTC-18`, `MTC-16` |
| **`Plugin.Config.cs` / `Core/Localization.cs`**（配置项、F1 面板、双语） | **`S08` + `S01(MTC-01)` + `S07(MTC-22)`** | `MTC-01`, `MTC-22`, `MTC-24`, `MTC-25` |
| **`Plugin.Rebuild.cs`**（后台重建、热重载） | **`S01`** | `MTC-01`, `MTC-02` |
| **发版前全量基线 / 大版本合并** | **全量 `S01` ~ `S09`（优先全部 16 条 P0，再补 P1/P2）** | `MTC-01` ~ `MTC-27` |

---

## 三、详细测试用例清单（`MTC-01` ~ `MTC-27`）

### S01：启动、底包加载与版本重建
- **`MTC-01`（P0）冷启动反射健康检查、底包加载与中文字体选取**
  - **前置**：标准配置（`MapResolutionScale=Scale2x`），已有完整 v8 底包。
  - **步骤**：启动进入标题/读档 → 进入大地图 3 秒截 `mtc01_loaded_map.png`。
  - **PASS 标准**：日志必现 `Reflection health check OK (83/83 bindings verified)`、`底包加载成功: 8055x3067 (2x, 8 块纹理), 606 房间, 700 收集物`、`选用可用中文字体: LXGW WenKai`；大地图中文无方块乱码。
- **`MTC-02`（P1）缺失底包 / 手动重建（`ManualRebuildNow`）与清晰度切换后台热重载**
  - **前置**：沙盒删除 `data/terrain_index.json` 或配置 `ManualRebuildNow=true` / 切换 `MapResolutionScale=Scale1x`。
  - **步骤**：进游戏后 `record_start` → 观察顶部后台重建进度条（`mtc02_01_rebuilding.png`）→ 等待重建完成热重载 → 打开大地图截 `mtc02_02_reloaded.png` → `record_stop`。
  - **PASS 标准**：重建过程主线程不卡死、进度条正常推进，完成后自动热重载新底包，`ManualRebuildNow` 自动复位为 `false`。

### S02：大地图基础导航与视图切换
- **`MTC-03`（P0）WideMap ↔ Real-Terrain FullMap 零闪屏往返**
  - **前置**：Hornet 在 `Dock_01`。
  - **步骤**：`record_start` → `M` 开 WideMap（`mtc03_01_widemap.png`）→ `Z` 放大进真实大地图（`mtc03_02_real_fullmap.png`）→ `A` 退回 WideMap（`mtc03_03_widemap_back.png`）→ 重复 `Z -> A -> A` 退回游戏 → `record_stop`。
  - **PASS 标准**：缩放往返全程 **0 帧原版矢量地图闪现**，WideMap 比例与居中正常，无顶部页签栏残留。
- **`MTC-04`（P0）键盘与鼠标全景操控（方向键平移 / `+-` 缩放 / `Space` 居中 / 鼠标拖拽与滚轮缩放）**
  - **前置**：已打开真实地形大地图，`record_start`。
  - **步骤**：方向键平移 → `=` 放大（`mtc04_01_zoom_in.png`）→ `-` 缩小 → `Space` 居中大黄蜂（`mtc04_02_centered_hero.png`）→ 鼠标左键拖拽平移 + 滚轮缩放（`mtc04_03_mouse_drag_zoom.png`）→ `record_stop`。
  - **PASS 标准**：方向键/鼠标拖拽顺畅无越界；滚轮以鼠标指针为中心缩放；`Space` 准确回中大黄蜂；拖拽松手绝不误触发点击传送。
- **`MTC-05`（P1）相机记忆（`RememberMapCamera`）、区域标签与室内附图浏览**
  - **前置**：分别测 `RememberMapCamera=true` 与 `false`、`ShowZoneLabels=false`。
  - **步骤**：`record_start` → 拖到远离大黄蜂区域后关闭再重开大地图（`mtc05_01_camera_remembered.png` vs `mtc05_02_camera_recentered.png`）→ 浏览右上角室内附图带并验证 `ShowZoneLabels=false`（`mtc05_03_labels_off.png`）→ `record_stop`。
  - **PASS 标准**：`RememberMapCamera=true` 保留上次视口，`false` 重开必居中大黄蜂；`ShowZoneLabels=false` 隐藏区域名叠加。

### S03：迷雾规则、收集追踪与多维筛选
- **`MTC-06`（P0）`G` 循环 3 种迷雾模式 & 未探索透明度配置**
  - **前置**：`user4.dat` 含已探/未探区域；进大地图 `record_start`。
  - **步骤**：按 `G` 循环 3 态：`mtc06_01_fog_vanilla.png` → `mtc06_02_fog_owned_zone.png` → `mtc06_03_fog_reveal_all.png`；另测 `UnvisitedRoomOpacity=0.0` / `UnmappedZoneOpacity=0.0` 截 `mtc06_04_fog_opaque_black.png` → `record_stop`。
  - **PASS 标准**：顶部提示条与地图亮显严格同步；透明度为 `0` 时未探区块全黑隐藏、绝不泄露地形与图标。
- **`MTC-07`（P0）5 大收集物分类开关、原生任务/POI/丝茧与视觉光环开关**
  - **前置**：`RevealAllTerrain=true`；存档含激活任务、钟道/商人 POI、死亡丝茧。
  - **步骤**：`record_start` → 全开截 `mtc07_01_all_pins.png` → 关 `ShowRosaries` + `ShowShellShards`（`mtc07_02_filtered_minor.png`）→ 关 `ShowQuestPins` + `ShowNativePoiAndMarkers`（`mtc07_03_native_off.png`）→ 关 `ShowPinColorRings` / `UseNativeGameIcons`（`mtc07_04_style_fallback.png`）→ `record_stop`。
  - **PASS 标准**：各分类开关精准显隐对应图标不串扰；关闭原生图标时安全回退内置图标零白块。
- **`MTC-08`（P0）织者技能（`#2`）与纹章祭坛（`#5`）未获取 vs 已获取 `✓` 同屏对照 + `ShowCollectedItems`**
  - **前置**：Variant A（全未获取）vs Variant B（`hasDash=true, hasNeedleThrow=false, Reaper.IsUnlocked=true, Wanderer=false`）+ Variant C（B + `ShowCollectedItems=false`）。
  - **步骤**：全图透视下分别 `record_start`，定位 `Bone_East_05`（迅捷步）、`Mosstown_02`（丝之矛）、室内附图（`Reaper` + `Wanderer` 同屏）截 `mtc08_a1..c2*.png` → `record_stop`。
  - **PASS 标准**：未获取项高亮粉色光环无 `✓`；已获取项变为暗淡 + 右下角绿色 `✓`；`ShowCollectedItems=false` 时已获取项隐藏、未获取项保留。
- **`MTC-09`（P1）幕数过滤（`ShowAllActs`）、动态条件门控（`Bone_02`）与购图/长椅图钉忽略开关**
  - **前置**：第 1 幕存档；对比默认关闭态与开启 `ShowAllActs=true`、`IgnoreZoneMapForCollectibles=true`、`IgnoreVanillaBenchPin=true`。
  - **步骤**：`record_start` → 默认关闭态截 `mtc09_01_act1_gated.png` → 开启后截 `mtc09_02_all_acts_benches.png` → `record_stop`。
  - **PASS 标准**：Act 1 默认隐藏后续幕数与未满足条件门控的节点；开启后立即可见。

### S04：原版 `MapMarkerMenu` 图钉系统
- **`MTC-10`（P0）原版 `MapMarkerMenu` 完整生命周期（打开/切色/平移/落钉/悬停移除/逐层退出）**
  - **步骤**：空地 `Z` 开菜单（`mtc10_01_open.png`）→ `C` 切色 x2 → 平移 → `Z` 落钉（`mtc10_02_placed.png`）→ 移开再悬停回图钉（`mtc10_03_hover_remove.png`）→ `Z` 移除（`mtc10_04_removed.png`）→ `A` 退回放大真图（`mtc10_05_back_fullmap.png`）→ `A` 退回 WideMap（`mtc10_06_widemap.png`）。
  - **PASS 标准**：菜单内隐藏 Mod `+` 准星与悬停卡片；计数准确 `-1/+1`；左下提示动态切换 `放置↔移除`；逐层退出无页签栏露头、无原版闪屏。
- **`MTC-11`（P0）跨视图同步（Zoom / WideMap / Minimap / 站立态 `Tab QuickMap`）**
  - **步骤**：真图 `MapMarkerMenu` 在 `Dock_01` 与 `Bone_East_05` 各放 1 颗异色图钉 → `+-` 缩放（`mtc11_01_zoom_lock.png`）→ `A -> Z` WideMap 往返 → 退回站立态游戏画面截 `mtc11_02_minimap.png` → 长按 `Tab` 截 `mtc11_03_quickmap.png`。
  - **PASS 标准**：全部视图中 2 颗图钉颜色、位置与数量 100% 一致。
- **`MTC-12`（P0）空间边界与 Issue `#3` 回归（虚空拒放 + `(0,0)` / `(999,-999)` 幽灵图钉过滤）**
  - **步骤**：缩小平移至右下角未探索 DLC 区域（迷雾态 + 全图透视态截 `mtc12_01_no_dlc_ghost.png`）→ 开 `MapMarkerMenu` 移入纯黑虚空连按 `Z` x2（`mtc12_02_void_rejected.png`）。
  - **PASS 标准**：DLC 区域 0 幽灵图钉；虚空按 `Z` 计数不变、日志记跳过。
- **`MTC-13`（P1）单色图钉 9/9 插满耗尽守卫**
  - **前置**：color 0 预置 8 颗有效图钉（剩余 `1`）。
  - **步骤**：插第 9 颗（`1 -> 0`，`mtc13_01_zero.png`）→ 移到空地再按 `Z` x2（`mtc13_02_rejected.png`）→ `C` 切 color 1 正常落 1 颗 → 移回移除第 9 颗（`0 -> 1`，`mtc13_03_restored.png`）。
  - **PASS 标准**：计数绝不跌破 `0`（无 `-1`），切色可用，移除恢复 `1`。
- **`MTC-14`（P1）快速开关压力、`Esc` 退出、鼠标光标交接 & 未购图钉存档（`hasMarker_a..e=false`）**
  - **步骤**：(A) 鼠标拖拽后直接 `Z` 开菜单验证光标回中（`mtc14_01_mouse_handoff.png`）→ 快速循环 `Z/A` x5 + `Esc` 退出 → 验证鼠标拖拽与大黄蜂行动恢复（`mtc14_02_no_softlock.png`）；(B) 无图钉存档空地按 `Z`（`mtc14_03_no_marker_safe.png`）。
  - **PASS 标准**：无软锁、无残留状态、无图钉存档零报错。

### S05：传送系统全矩阵与安全落地
- **`MTC-15`（P0）4 种传送模式 `V` × 4 类目标 × 3 种触发（`Z`/`T`/左键）仲裁矩阵**
  - **步骤**：`V` 切「已关闭」：悬停长椅 `T`（提示已关闭、`mtc15_01_off_t.png`）+ `Z`（开菜单）→ `V` 切「仅长椅」：悬停收集物/自插图钉 `T`（提示仅限长椅）+ `Z`（开菜单）→ `V` 切「自由空降」：空地 `Z`（只开菜单不误空降、`mtc15_02_free_empty_z.png`）、自插图钉 `Z`/`A`（全图标传送开启时直接传送到自插图钉，空地开菜单后再移至图钉可移除）。
  - **PASS 标准**：空地按 `Z`/`A` 永不误触发自由空降；开启全图标传送时悬停自插图钉按 `Z`/`A` 可直接传送（适配手柄玩家）。
- **`MTC-16`（P0）同房间传送 vs 跨房间自由空降/长椅/收集物传送 + 落地柔光与地图状态机恢复**
  - **步骤**：(1) 同房间传送至 `Dock_01` 目标（`mtc16_01_same_room_tp.png`）→ (2) 重开大地图，空地按 `T`/左键跨房间自由空降至 `Bone_East_04`（`mtc16_02_cross_room_tp.png`）→ 落地后验证 `M -> Z -> A` 重开 FullMap/WideMap 与 Minimap 更新（`mtc16_03_post_tp_map.png`）。
  - **PASS 标准**：日志分别确认 `同房间传送` 与 `跨房间传送 -> [自由空降]`；落地柔光正常、大黄蜂可操控；重开大地图与 WideMap 无黑屏。
- **`MTC-17`（P1）`MapMarkerMenu` 期间长椅防误传**
  - **步骤**：打开 `MapMarkerMenu` → `Space` 居中压在 `Dock_01` 长椅上按 `Z` 落钉再按 `Z` 删钉（`mtc17_01_bench_no_tp.png`）。
  - **PASS 标准**：全程 0 传送日志、地图不关闭、仅正常落/删图钉。

### S06：悬停实景预览、探索辅助与信标系统
- **`MTC-18`（P1）悬停预览卡片 3 档样式（`FullCard`/`Compact`/`Hidden`）& 离屏抓拍与清空缓存**
  - **步骤**：进房等待 1.5s 触发无感抓拍 → 悬停长椅截 `mtc18_01_fullcard_snapshot.png` → 切换 `Compact`（`mtc18_02_compact.png`）与 `Hidden`（`mtc18_03_hidden.png`）→ 触发 `ClearPreviewCacheNow=true`。
  - **PASS 标准**：抓拍零闪烁、`FullCard` 显示 16:9 实景缩略图、清空缓存后配置自动复位。
- **`MTC-19`（P1）目标信标（Waypoint）放置、小地图罗盘箭头、抵达自动清除与手动清除**
  - **步骤**：大地图右键（或按 `B`）在同房间右侧插金色信标（`mtc19_01_waypoint_set.png`）→ 关闭地图观察小地图边缘金色箭头（`mtc19_02_minimap_arrow.png`）→ 跑到信标处触发自动清除（`mtc19_03_waypoint_arrived.png`）→ 重开地图再插并右键清除。
  - **PASS 标准**：边缘箭头动态指向目标；抵达 14 单位内自动弹出 `已抵达目标信标！` 并消除信标。
- **`MTC-20`（P2）探索辅助视觉层（丝绸足迹 / 未探索出口菱形 / `(4, 256)` 房间连通连线）**
  - **步骤**：跑动 3 秒产生足迹 → 打开大地图截 `mtc20_01_aux_all_on.png` → 关闭三项开关截 `mtc20_02_aux_all_off.png`。
  - **PASS 标准**：三项视觉辅助均可独立开关，关闭后彻底消失无残留。

### S07：角落小地图（Corner Minimap）与快捷地图（QuickMap）
- **`MTC-21`（P0）`F9` 热键开关、实时跟随、本房进度底栏 & 暂停/背包自动隐藏**
  - **步骤**：游戏内跑动验证小地图跟随与底栏 `深坞 · Dock_01 · ✓`（`mtc21_01_minimap_live.png`）→ 按 `Esc` 暂停验证自动隐藏（`mtc21_02_hidden_on_pause.png`）→ `Esc` 恢复 → `F9` 隐藏（`mtc21_03_f9_hidden.png`）→ 再按 `F9` 开启。
  - **PASS 标准**：平滑跟随无抖动；暂停/开背包/传送时 100% 自动隐藏；`F9` 实时开关与提示准确。
- **`MTC-22`（P1）小地图 4 角停靠（`TopLeft` 避让 HUD）、3 种边框风格、画质与图标开关**
  - **步骤**：截 `mtc22_01_topleft_hud_avoid.png`（`TopLeft` + `ClassicBorder`）→ `mtc22_02_bottomright_frameless.png`（`BottomRight` + `Frameless` + `MinimapShowPins=false`）→ `mtc22_03_crisp_mask.png`（`Crisp` 遮罩）。
  - **PASS 标准**：`TopLeft` 自动避让血量与灵丝 HUD；边框与画质正常渲染。
- **`MTC-23`（P0）`Tab` 快捷地图（站立态完整视图 + `ReplaceQuickMap=false` 回退）**
  - **步骤**：站立态长按 `Tab` 0.9s 截 `mtc23_01_standing_quickmap.png` → 松开验证关闭无残留 → 设 `ReplaceQuickMap=false` 长按 `Tab` 截 `mtc23_02_vanilla_quickmap.png`。
  - **PASS 标准**：替换态显示清晰半透明真实地形 + 图钉/收集物；关闭替换后完整还原原版 QuickMap。

### S08：F1 配置面板隔离与中英文双语本地化
- **`MTC-24`（P0）F1 配置面板打开期间键鼠隔离（大地图 & `MapMarkerMenu` 防穿透）**
  - **步骤**：打开大地图/图钉菜单 → 按 `F1`（`mtc24_01_f1_over_map.png`）→ 在 F1 内移动鼠标、滚轮、按方向键 → 关闭 F1 验证下方地图未被穿透拖拽或误传送（`mtc24_02_after_f1_close.png`）。
  - **PASS 标准**：F1 开启期间地图键鼠交互暂停，关闭后恢复正常操控。
- **`MTC-25`（P1）中英文双语热切换（`UiLanguage` / `F1ConfigLanguage`）与 `ShowTechnicalSceneIds` 开关**
  - **步骤**：`UiLanguage=English` + `ShowTechnicalSceneIds=true` 截 `mtc25_01_en_tech_on.png` → `UiLanguage=Chinese` + `ShowTechnicalSceneIds=false` 截 `mtc25_02_zh_tech_off.png` → F1 分别测 `F1ConfigLanguage=English/Chinese` 截 `mtc25_03_f1_lang.png`。
  - **PASS 标准**：中英文区域名、卡片与提示条即时切换无乱码；`ShowTechnicalSceneIds=false` 隐藏房间 ID 与坐标。

### S09：手柄玩家（Xbox 360 / Steam Deck `uinput`）全流程专项回归
- **`MTC-26`（P0）手柄大地图全功能操作（摇杆平移缩放 + 快捷键 + 长椅传送）**
  - **前置**：`linux-game-e2e` 启用 `uinput` Xbox 360 虚拟手柄（`gamepad: true`）。
  - **步骤**：左摇杆平移 → 右摇杆 Y 轴缩放 → `X`(Attack) 切迷雾 → `RT`(Dash) 切传送模式 → `R3`(Taunt) 插/清信标（`mtc26_01_gamepad_controls.png`）→ 移到长椅按 `A`(Submit) 传送（`mtc26_02_gamepad_tp.png`）。
  - **PASS 标准**：全部手柄轴与按键响应灵敏、传送与信标工作与键鼠一致。
- **`MTC-27`（P0）手柄操作 `MapMarkerMenu` 防串扰专项**
  - **步骤**：空地按 `A`(Submit) 打开 `MapMarkerMenu` → 按手柄切色键 → 左摇杆平移 → `A` 落钉（`mtc27_01_gp_marker_placed.png`）→ `A` 移除 → `B`(Cancel) 退回放大真图 → `B` 退回 WideMap（`mtc27_02_gp_marker_exit.png`）。
  - **PASS 标准**：在 `MapMarkerMenu` 内绝不串扰触发 Mod 的切传送模式（Dash）或切迷雾（Attack）或误传送；逐层退出顺畅。
