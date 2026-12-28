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

- **Seamless Vanilla Map & 5-Color Marker Menu Integration**: Preserves the vanilla `Wide Map` zone overview and paging when zoomed out; zooms smoothly with zero vanilla-map flash into tiled `1x / 2x / 3x` stitched physical terrain (colored authoritatively from vanilla `MapZone` hierarchy to eliminate cross-zone border miscoloring), natively reuses Silksong's 5-color `MapMarkerMenu` (color switching, stock counters, bidirectional `placedMarkers` sync, elevated 0px-aligned diamond cursor, and temporary decluttering of non-marker icons while placing pins), and cross-fades back to `Wide Map` on `Esc / B`.
- **Full Native Icon Parity (Zero Hardcoded Tables)**: Dynamically extracts vanilla `tk2dSprite` Hornet compass icon, death cocoon (`Shade_Pin`, with hover card showing room & rosaries), all active main/side quest markers (`QuestMapMarker`), Bellway / Ventrica / Vendor / Hot Spring pins (`MapPin`), player-placed custom markers, collectibles, and benches—plus projects indoor sub-room benches onto their main-map entrances (`ShowIndoorBenchesOnMainMap`), highlights per-room **active uncompleted Wish target enemies, corpse drops & quest pickups** (`ShowActiveWishTargets`, automatically hiding completed sub-targets and ready-to-turn-in Wishes), and marks **fishing spots with required lures & catch pools** (`ShowFishingSpots`, with caught `✓` checkmarks)—automatically future-proof for DLCs.
- **Dynamic Breakable Walls / Gates & Dual Fog Sliders**: Tracks breakable walls and gates on a live runtime layer across Full Map, Quick Map, and Minimap (hiding cleared barriers in real time); independently tune `UnvisitedRoomOpacity` and `UnmappedZoneOpacity`, with directional edge arrows clamped along the full-map border for off-screen active quests, death cocoon, and custom waypoints.
- **Live Corner Minimap & Quick Map Replacement**: Uses a minimal explicit blacklist synchronized with the native Health/Silk HUD—staying rock-steady with zero flicker during Bind/healing, dashes, skills, tools, and benches while hiding automatically during cutscenes, shops, and menus; supports 4 corner anchors (`TopLeft` auto-avoids health/silk HUD), 3 frame styles (Classic Border / Corner Brackets / Frameless), 3 GPU `SoftMask` fog quality tiers, live room remaining counter, and silk breadcrumb trail.
- **Silk Radial-Wave Vanilla / Real-Terrain Layer Switch**: Zero extra overlay buttons or redundant hotkeys—on controller, use **symmetric Dual-Stick horizontal Pinch/Spread** (push both sticks inward for `0.35s` to enter Vanilla Hand-Drawn Map, pull both sticks outward for `0.35s` to return to Real Terrain at any zoom level, keeping native Right Stick fast-panning 100% conflict-free); on keyboard/mouse, push past minimum Real-Terrain zoom (scroll wheel down 4 notches or hold `-` for `0.52s`) to switch to Vanilla Map and zoom in (scroll wheel up 3 notches or hold `+` for `0.48s`) to return, accompanied by a `0.42s` SmoothStep cross-fade and silver-silk radial wave ring with cooldown & release-latch protection. Quick Map automatically follows the Full Map's active layer mode (permanent `UseVanillaFullMap` / `UseVanillaQuickMap` defaults remain in F1 `01. General & Language`), and the Full Map strictly enforces single-cursor exclusivity (center crosshair for controller/keyboard XOR OS pointer for mouse).
- **16:9 In-Game Hover Snapshots & Intent-Driven Interactions**: Silently captures off-screen 16:9 room previews for benches, collectibles, and **unexplored exits** (hover cyan exit diamonds to preview the doorway and target room); supports 3-tier safe teleport (including 1-step indoor bench warps, safe bench stand-up before warping, automatic recentering across main map and DLC islands, collision-safe landing, and arrival invulnerability)—tap Confirm 3× on a locked bench/collectible or **Left-click / `Enter` 4×** on empty room space to **temporarily unlock** that tier for the current session (empty-space `Z` / Controller `A` stays dedicated to the vanilla 5-color marker menu), and **hold Confirm (`0.65s` radial charge ring)** to cycle fog modes naturally without hotkey clutter.
- **Decoupled Map UI & F1 Menu Languages**: Configure `Map UI Language` and `F1 Menu Language` independently (`Auto / English / Chinese`) with instant live switching.
- **Pure-C# Background Cache Builder & Mod Compatibility**: Automatically parses game Addressables scenes on a background thread with a live progress indicator whenever the game updates or resolution tier changes; uses deferred UI init and `Image.sprite` guard isolation for compatibility with third-party sprite-swapping mods.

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

---

## Controls (Zoomed Full Map)

| Action | Keyboard / Mouse | Controller |
| :--- | :--- | :--- |
| Pan map | Left-drag / Bound movement keys / Arrow keys | Left Stick / D-Pad |
| Zoom map | Mouse wheel / `+` `-` | Right Stick Up/Down |
| Center on Hornet | `Space` | `MenuSuper` |
| Teleport / Multi-tap temp unlock / Vanilla 5-color markers | Short Left-click / `Enter` / Confirm (`Z`; empty-space 4-tap Free Drop unlock is Left-click / `Enter` only; empty-space `Z` opens vanilla markers) | Short `A` (`MenuSubmit`; 3-tap pin unlock, empty-space opens vanilla markers) |
| Cycle fog / reveal-all mode | **Hold Left-click (stationary) or `Enter` / `Z` (`0.65s` radial ring)** | **Hold `A` (`0.65s` radial ring)** |
| Flip Vanilla Hand-Drawn Map ↔ Real Terrain | At min zoom, scroll down 4 notches or hold `-` (`0.52s`) to fade into Vanilla Map; in Vanilla Map, scroll up 3 notches or hold `+` (`0.48s`) to fade back (`0.42s` silk radial-wave cross-fade; Quick Map follows automatically) | **Dual-Stick horizontal Pinch** (Left Stick right + Right Stick left, `0.35s`) → Vanilla Map; **Dual-Stick horizontal Spread** (Left Stick left + Right Stick right, `0.35s`) → Real Terrain |
| Place / clear custom waypoint | Right-click / `B` | `R3` (Right Stick Press) |
| Zoom back out to `Wide Map` | `Esc` | `B` (Cancel) |
| Toggle corner minimap (global) | `F9` | — |
| Open config panel (global) | `F1` | — |

---

## FAQ

- **Why do Chinese labels in the `F1` menu appear as tofu boxes (`口口口`) on Linux / Steam Deck?**
  - Steam's `pressure-vessel` container isolates system fonts scanned by Unity's legacy IMGUI renderer. Set `Map UI Language = Chinese` and `F1 Menu Language = English` to keep full Chinese text inside the map while keeping the `F1` panel clean and readable.
- **How do I rebuild the map after a game update or DLC?**
  - `Auto Rebuild on Game Update` (`AutoRebuildOnGameUpdate`) is enabled by default and detects `catalog.hash` changes automatically. You can also trigger `Rebuild Terrain Cache Now` (`ManualRebuildNow`) under `06. Cache & Performance` in `F1`.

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
