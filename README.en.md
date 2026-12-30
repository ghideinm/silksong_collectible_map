# Silksong Collectible Map

[![CI](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml/badge.svg)](https://github.com/ghideinm/silksong_collectible_map/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/ghideinm/silksong_collectible_map?display_name=tag)](https://github.com/ghideinm/silksong_collectible_map/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![BepInEx 5](https://img.shields.io/badge/BepInEx-5.x-orange.svg)](https://github.com/BepInEx/BepInEx)
[![Nexus Mods](https://img.shields.io/badge/Nexus_Mods-1529-DA8E35?logo=nexusmods&logoColor=white)](https://www.nexusmods.com/hollowknightsilksong/mods/1529)
[![Thunderstore](https://img.shields.io/badge/Thunderstore-GHideInM-23A8E0?logo=thunderstore&logoColor=white)](https://thunderstore.io/c/hollow-knight-silksong/p/GHideInM/SilksongRealTerrainMap/)
[![Bilibili](https://img.shields.io/badge/Bilibili-Creator_Space-FB7299?logo=bilibili&logoColor=white)](https://space.bilibili.com/398692528)

[简体中文](README.md) | **English**

A pure-C#, cross-platform **real-terrain collectible map** BepInEx 5 plugin for *Hollow Knight: Silksong*. Zero external scripts, zero pre-baked texture packs, and zero hardcoded collectible tables—compatible with Windows, native Linux, and Steam Deck / Proton, with automatic background cache rebuilds whenever the game or DLC updates.

---

## Features

- **Seamless Vanilla Map & 5-Color Marker Menu**: Preserves the vanilla zone overview and paging while zooming smoothly into tiled stitched physical terrain (colored from vanilla zone ownership). Directly reuses Silksong's 5-color marker menu and stock counters, elevating the cursor and temporarily hiding distracting icons while placing pins.
- **Full Native Icon & Collectible Parity**: Dynamically displays Hornet's compass icon, death cocoon (hover for room & rosaries), active main/side quest markers, travel/vendor/hot-spring pins, collectibles, and benches (with indoor benches projected onto main-map entrances)—plus **active uncompleted Wish targets** and **fishing spots with lures & catch lists**.
- **Dynamic Breakable Walls / Gates & Dual Fog Sliders**: Tracks breakable walls and gates live and hides them once cleared; independently tune opacity for unvisited rooms and unmapped zones, with directional edge arrows for off-screen quests, death cocoon, and custom waypoints.
- **Live Corner Minimap & Quick Map**: Synchronized with the native Health/Silk HUD so healing, dashing, skills, tools, and benches stay rock-steady with zero flicker. Supports 4 corner anchors, 3 frame styles, 3 fog quality tiers, live room remaining counts, and an exploration trail.
- **Silk Radial-Wave Layer Switch**: No extra overlay buttons or redundant hotkeys—pinch/spread both controller sticks horizontally or push past the zoom bounds with mouse wheel / `+-` to smoothly transition between Vanilla Hand-Drawn Map and Real Terrain. Quick Map follows automatically, with strict single-cursor exclusivity.
- **16:9 Hover Snapshots & Safe Teleport**: Silently captures 16:9 previews for benches, collectibles, and unexplored exits. Supports 3-tier safe teleport (Bench / All Icons / Free Drop) with indoor bench warps, bench stand-up protection, and collision-safe landing; multi-tap Confirm to temporarily unlock a tier, or hold Confirm to cycle fog modes.
- **Decoupled Languages & Auto Cache Build**: Configure Map UI and `F1` menu languages independently (`Auto / English / Chinese`). First launch and game updates rebuild the terrain cache automatically in the background with third-party mod compatibility guards.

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
3. Launch the game. On first run, the plugin automatically builds the terrain cache in the background with a progress bar.

---

## Controls (Zoomed Full Map)

| Action | Keyboard / Mouse | Controller |
| :--- | :--- | :--- |
| Pan map | Left-drag / Bound movement keys / Arrow keys | Left Stick / D-Pad |
| Zoom map | Mouse wheel / `+` `-` | Right Stick Up/Down |
| Center on Hornet | `Space` | `MenuSuper` |
| Teleport / Multi-tap unlock / Marker menu | Short Left-click / `Enter` / `Z` (empty-space 4-tap unlock is Left-click/`Enter` only; empty-space `Z` opens markers) | Short `A` (3-tap unlock on icons, empty-space opens markers) |
| Cycle fog / reveal-all mode | Hold Left-click (stationary) or `Enter` / `Z` (charge ring) | Hold `A` (charge ring) |
| Switch Vanilla Map ↔ Real Terrain | At min zoom, scroll down 4 notches or hold `-` → Vanilla; scroll up 3 notches or hold `+` → Real Terrain | Dual-Stick horizontal Pinch → Vanilla; Spread → Real Terrain |
| Place / clear custom waypoint | Right-click / `B` | `R3` (Right Stick Press) |
| Zoom back out to zone overview | `Esc` | `B` (Cancel) |
| Toggle corner minimap (global) | `F9` | — |
| Open config panel (global) | `F1` | — |

---

## FAQ

- **Why do Chinese labels in the `F1` menu appear as tofu boxes (`口口口`) on Linux / Steam Deck?**
  - Steam's `pressure-vessel` container isolates system fonts scanned by Unity's legacy IMGUI renderer. Set `Map UI Language = Chinese` and `F1 Menu Language = English` to keep Chinese inside the map while keeping `F1` readable.
- **How do I rebuild the map after a game update or DLC?**
  - Auto-rebuild is enabled by default and triggers whenever game assets change. You can also trigger a manual rebuild under `06. Cache & Performance` in `F1`.

---

## Building & Architecture Docs

No local game installation is required—the solution builds and tests via public NuGet packages:

```bash
dotnet build SilksongCollectibleMap.sln -c Release          # Build (warnings as errors)
dotnet test SilksongCollectibleMap.sln -c Release           # Run xUnit unit tests
dotnet format SilksongCollectibleMap.sln --verify-no-changes # Verify code formatting
dotnet build src/SilksongCollectibleMap/SilksongCollectibleMap.csproj -c Release -t:PackageRelease # Package to dist/
```

- Architecture, repository layout, module boundaries & design principles: [docs/architecture.en.md](docs/architecture.en.md) ([简体中文](docs/architecture.md))
- Contributor guide & release workflow: [CONTRIBUTING.md](CONTRIBUTING.md)
- Release history: [CHANGELOG.md](CHANGELOG.md)

---

## Troubleshooting & Bug Reports

For a 30-second setup checklist and an AI Agent auto-diagnostic prompt, see [SUPPORT.md](SUPPORT.md).

---

## License

Released under the [MIT License](LICENSE).
