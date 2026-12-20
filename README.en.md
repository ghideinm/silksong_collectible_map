# Silksong Collectible Map

[![CI](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml/badge.svg)](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/ghideinm/silksong_collectible_map?display_name=tag)](https://github.com/ghideinm/silksong_collectible_map/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![BepInEx 5](https://img.shields.io/badge/BepInEx-5.x-orange.svg)](https://github.com/BepInEx/BepInEx)
[![Nexus Mods](https://img.shields.io/badge/Nexus_Mods-1529-DA8E35?logo=nexusmods&logoColor=white)](https://www.nexusmods.com/hollowknightsilksong/mods/1529)
[![Thunderstore](https://img.shields.io/badge/Thunderstore-GHideInM-23A8E0?logo=thunderstore&logoColor=white)](https://thunderstore.io/c/hollow-knight-silksong/p/GHideInM/SilksongRealTerrainMap/)
[![Bilibili](https://img.shields.io/badge/Bilibili-Creator_Space-FB7299?logo=bilibili&logoColor=white)](https://space.bilibili.com/398692528)

[简体中文](README.md) | **English**

A pure-C#, cross-platform **real-terrain collectible map** BepInEx 5 plugin for *Hollow Knight: Silksong*. Zero external scripts, zero pre-baked texture packs, and zero hardcoded collectible tables—fully compatible with Windows, native Linux, and Steam Deck / Proton, with automatic background cache rebuilds whenever the game or DLC updates.

---

## Features

- **Seamless Vanilla Map Integration**: Preserves the vanilla `Wide Map` zone overview and paging when zoomed out; zooms smoothly with zero vanilla-map flash into tiled `1x / 2x / 3x` stitched physical terrain, and cross-fades back to `Wide Map` on `Esc / B`.
- **Full Native Icon Parity (Zero Hardcoded Tables)**: Dynamically extracts vanilla `tk2dSprite` Hornet compass icon, death cocoon (`Shade_Pin`, with hover card showing room & rosaries), all active main/side quest markers (`QuestMapMarker`), Bellway / Ventrica / Vendor / Hot Spring pins (`MapPin`), player-placed custom markers (`placedMarkers`), collectibles, and benches—automatically future-proof for DLCs.
- **Off-Screen Directional Edge Arrows**: Automatically clamps directional indicator arrows along the full-map viewport border for off-screen active quests, death cocoon, and custom waypoints.
- **Live Corner Minimap & Quick Map Replacement**: Supports 4 corner anchors (`TopLeft` auto-avoids health/silk HUD), 3 frame styles (Classic Border / Corner Brackets / Frameless), 3 GPU `SoftMask` fog quality tiers, live room remaining counter, and silk breadcrumb trail.
- **Independent Vanilla Map Switches**: F1 `01. General & Language` provides independent `UseVanillaFullMap` and `UseVanillaQuickMap` toggles to hand either view completely back to vanilla Silksong without affecting the other view or the minimap (legacy `ReplaceQuickMap = false` migrates automatically).
- **16:9 In-Game Hover Snapshots & 3-Tier Safe Teleport**: Captures subtle off-screen room previews upon exploration and supports Bench-Only, All-Icon, and Free-Drop teleport modes with collision-safe landing calculation, brief invulnerability, and a soft golden arrival vignette.
- **Decoupled Map UI & F1 Menu Languages**: Configure `Map UI Language` and `F1 Menu Language` independently (`Auto / English / Chinese`) with instant live switching.
- **Pure-C# Background Cache Builder**: Automatically parses game Addressables scenes on a background thread with live progress indicator whenever the game updates or resolution tier changes.

---

## Installation

### Prerequisites

1. **BepInEx 5.x** installed for *Hollow Knight: Silksong*
2. *(Optional, recommended)* **[BepInEx ConfigurationManager](https://github.com/BepInEx/BepInEx.ConfigurationManager)** to tweak all settings in-game via `F1`.

### Steps

1. Download the latest `SilksongCollectibleMap-v*.zip` from [GitHub Releases](https://github.com/ghideinm/silksong_collectible_map/releases).
2. Extract it into your *Hollow Knight: Silksong* game directory so the layout matches:
   ```text
   Hollow Knight Silksong/
   └── BepInEx/
       └── plugins/
           └── SilksongCollectibleMap/
               ├── SilksongCollectibleMap.dll
               └── AssetsTools.NET.dll
   ```
3. Launch the game. On first run, the plugin automatically builds the terrain cache in the background with a progress indicator.

> **Config Migration**: Legacy config files (`local.silksong.collectiblemap.cfg`) are automatically copied to `BepInEx/config/io.github.ghideinm.silksong.collectiblemap.cfg` on first startup.

---

## Controls (Zoomed Full Map)

| Action | Keyboard / Mouse | Controller |
| :--- | :--- | :--- |
| Pan map | Left-drag / `WASD` / Arrow keys | Left Stick / D-Pad |
| Zoom map | Mouse wheel / `+` `-` | Right Stick Up/Down |
| Center on Hornet | `Space` | `MenuSuper` |
| Teleport to hovered target / drop | Left-click / `Enter` / `T` | `A` (Confirm / Jump) |
| Toggle fog / reveal-all mode | `G` | `X` (Attack) |
| Cycle teleport permission tier | `V` | `RT` (Dash) |
| Place / clear custom waypoint | Right-click / `B` | `R3` (Right Stick Press) |
| Zoom back out to `Wide Map` | `Esc` | `B` (Cancel) |
| Toggle corner minimap (global) | `F9` | — |
| Open config panel (global) | `F1` | — |

---

## FAQ

- **Why do Chinese labels in the `F1` menu appear as tofu boxes (`口口口`) on Linux / Steam Deck?**
  - Steam's `pressure-vessel` container isolates system fonts scanned by Unity's legacy IMGUI renderer. Set `Map UI Language = Chinese` and `F1 Menu Language = English` to keep full Chinese text inside the map while keeping the `F1` panel clean and readable.
- **How do I rebuild the map after a game update or DLC?**
  - `Auto Rebuild On Update` is enabled by default and detects `catalog.hash` changes automatically. You can also trigger a manual rebuild under `Cache & Performance` in `F1`.

---

## Building, Testing & Packaging

No local game installation is required—the solution builds and tests out of the box using public NuGet packages (`Silksong.GameLibs`, `BepInEx.Core`, `UnityEngine.Modules`):

```bash
# Build Release (warnings treated as errors)
dotnet build SilksongCollectibleMap.sln -c Release

# Run xUnit test suite
dotnet test SilksongCollectibleMap.sln -c Release

# Verify / apply C# formatting
dotnet format SilksongCollectibleMap.sln --verify-no-changes
dotnet format SilksongCollectibleMap.sln

# Build a ready-to-extract BepInEx release zip (output in dist/)
dotnet build src/SilksongCollectibleMap/SilksongCollectibleMap.csproj -c Release -t:PackageRelease
```

To build against a local Steam installation instead, pass `-p:UseLocalGameLibs=true` (optionally setting `SILKSONG_GAME_DIR`). See [CONTRIBUTING.md](CONTRIBUTING.md) and [CHANGELOG.md](CHANGELOG.md) for contributor guidelines and release history.

---

## Troubleshooting & Bug Reports

For a 30-second setup checklist and common fixes, see [SUPPORT.md](SUPPORT.md). If you use a local AI coding agent (Claude Code, Codex, Cursor, Antigravity, etc.), you can also copy the **AI Agent Auto-Report Prompt** in `SUPPORT.md` to automatically gather redacted BepInEx/Unity logs and submit a GitHub Issue.

---

## License

Released under the [MIT License](LICENSE).
