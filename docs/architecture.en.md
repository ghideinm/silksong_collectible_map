# Architecture & Design

[简体中文](architecture.md) | **English**

This document is for developers and contributors, outlining the architecture, module boundaries, data flow, and interaction design principles of `Silksong Collectible Map`. For player installation and usage, see [README.en.md](../README.en.md).

---

## 1. Core Principles

- **Pure-C#, Cross-Platform, Zero External Assets**: No Python/shell scripts, no pre-baked texture packs, and no hardcoded collectible/coordinate tables. Works on Windows, native Linux, and Steam Deck / Proton.
- **Dynamic Asset Parsing & Background Hot-Reload**: On first launch, game asset updates (`catalog.hash` changes), `SchemaVersion` bumps, or resolution-tier changes, a background thread parses local Addressables scenes and data assets via `AssetsTools.NET`, builds the terrain cache, and hot-reloads it with a progress bar.
- **`SchemaVersion` Discipline**: Bump manually by +1 only when cache schema fields or rendered palettes genuinely change—at most once per release, never decremented.
- **Zero-Warning Strict Builds**: `TreatWarningsAsErrors=true` and `IDE0051`/`IDE0052` are enforced solution-wide. The solution builds and runs unit tests via public NuGet packages with no local game installation required.

---

## 2. Data Flow & Module Topology

```mermaid
flowchart LR
    Assets["Local Game Addressables"] --> Terrain["TerrainCacheBuilder<br/>(Background parse / stitch / RLE)"]
    Terrain --> Cache["Terrain Cache & Index<br/>(MapData / PNG / Fog Masks)"]
    Runtime["Live Game State<br/>(SceneData / PlayerData / tk2d)"] --> Tracker["GameStateTracker<br/>(Progress / Native Pins / Wishes / Fishing)"]
    Cache --> Tracker
    Interop["Interop/GameReflection<br/>(Reflection registry & self-check)"] --> Tracker
    Interop --> Services["Services<br/>(Teleport / PreviewCapture)"]
    Tracker --> UI["UI/NativeMapCanvas<br/>(HudCamera Canvas / SoftMask)"]
    Services --> UI
    Core["Core<br/>(Pure rules & codecs)"] --> Terrain
    Core --> Tracker
    Core --> UI
    Core --> Services
```

---

## 3. Repository Layout

```text
silksong_collectible_map/
├── .editorconfig                             # C# code style & Roslyn analyzer rules
├── .gitattributes                            # Cross-platform LF line endings
├── .github/                                  # CI/CD workflows & Issue/PR templates
├── .husky/                                   # Git hooks (pre-commit + commit-msg)
├── Directory.Build.props                     # Single version source, metadata & strict build config
├── global.json                               # Pinned .NET SDK version
├── nuget.config                              # NuGet + BepInEx feeds
├── SilksongCollectibleMap.sln                # .NET solution (plugin + unit tests)
├── docs/
│   ├── architecture.md                       # Architecture & design (Chinese)
│   ├── architecture.en.md                    # Architecture & design (English)
│   ├── e2e-test-plan.md                      # Real-game E2E test suite (MTC-01 ~ MTC-42)
│   └── nexusmods.bbcode                      # Nexus Mods bilingual description
├── src/
│   └── SilksongCollectibleMap/
│       ├── SilksongCollectibleMap.csproj
│       ├── Plugin.cs                         # Lifecycle, deferred UI init, smooth zoom & main loop
│       ├── Plugin.Config.cs                  # 6 bilingual F1 config groups & live-reload callbacks
│       ├── Plugin.FullMap.cs                 # Full-map keyboard/mouse & controller input controller
│       ├── Plugin.GuiStyles.cs               # Font probing, HUD metrics & cold-start fallback prompt
│       ├── Plugin.Hooks.cs                   # Harmony patches (flash-free ZoomIn / ZoomOut / marker menu)
│       ├── Plugin.Rebuild.cs                 # Background cache rebuild scheduling, progress & hot-reload
│       ├── Core/                             # Business rules & core data (mostly unit-testable; Localization/MapData reference UnityEngine, and TerrainAssetStore manages GPU texture lifecycles)
│       │   ├── FogMaskCodec.cs               # Pure-C# RLE codec, gamma fog & panel stroke algorithms
│       │   ├── FullMapGestureRules.cs        # Intent-driven confirm gestures (multi-tap unlock, hold-to-cycle fog)
│       │   ├── IndoorBenchResolver.cs        # Indoor sub-room bench projection onto main-map entrances
│       │   ├── Localization.cs               # Live EN/ZH switching & ConfigurationManager refresh
│       │   ├── MapData.cs                    # Map index data structures & Alpha8 fog texture handling
│       │   ├── MapOverrideRules.cs           # Vanilla map/quick-map overrides, island recentering & migration
│       │   ├── MinimapVisibilityRules.cs     # Minimal blacklist & native HUD-synced minimap visibility
│       │   ├── PngWriter.cs                  # Zero-dependency pure-C# background PNG encoder
│       │   ├── SpriteAssignGuard.cs          # Third-party Image.sprite hook isolation & log dedup
│       │   ├── TeleportBenchRules.cs         # Seated-bench stand-up detection & pre-teleport guards
│       │   └── WishAndFishingRules.cs        # Per-room Wish aggregation & fishing catch formatting
│       ├── Interop/
│       │   └── GameReflection.cs             # Centralized reflection registry & startup health self-check
│       ├── Tracking/
│       │   ├── GameStateTracker.cs           # Exploration progress, collectibles & refresh orchestration
│       │   ├── GameStateTracker.Sprites.cs   # Native tk2d/UI sprite extraction & procedural fallbacks
│       │   ├── GameStateTracker.NativePins.cs # Spatial projection, quest markers, POIs, custom pins & cocoon
│       │   ├── GameStateTracker.Persistence.cs # SceneData snapshot & PlayerData condition evaluation
│       │   └── GameStateTracker.WishAndFishing.cs # Live tracking for active Wish targets & fishing spots
│       ├── Terrain/
│       │   ├── TerrainCacheBuilder.cs        # Pure-C# cache rebuild pipeline & safe landing computation
│       │   ├── TerrainCacheBuilder.Models.cs # Zone palette rules, filters & internal models
│       │   ├── TerrainCacheBuilder.Extractor.cs # Parallel AssetsTools.NET scene bundle parsing
│       │   ├── TerrainCacheBuilder.Collectibles.cs # Pure-C# collectible, fishing, Wish & flea extraction
│       │   └── TerrainCacheBuilder.LayoutAndRender.cs # Graph-Laplacian CG stitching, FFD layout, tiling & RLE
│       ├── Services/
│       │   ├── PreviewCaptureService.cs      # Off-screen 16:9 snapshot capture (incl. exits) & O(1) LRU cache
│       │   └── TeleportService.cs            # Safe cross-room teleport, bench stand-up, invulnerability & glow
│       └── UI/
│           ├── NativeMapCanvas.cs            # Native HudCamera Canvas, SoftMask fog, dynamic barriers & edge arrows
│           ├── NativeMapCanvas.FullMap.cs    # Full-map rendering & 16:9 hover preview cards
│           ├── NativeMapCanvas.MiniAndQuick.cs # Quick Map, corner Minimap & rebuild progress bar
│           └── NativeMapCanvas.Widgets.cs    # Reusable UGUI panels, strokes, rings & primitive helpers
└── tests/
    └── SilksongCollectibleMap.Tests/         # xUnit unit tests & LocalInstall_* real-install audits
```

---

## 4. Key Engineering Mechanisms

### 4.1 Terrain Cache & Authoritative Zone Coloring
- `TerrainCacheBuilder` parses scene bundles in parallel via `AssetsTools.NET`, coloring rooms from the game's authoritative `MapZone` hierarchy to eliminate cross-zone border miscoloring.
- Graph-Laplacian (CG) stitching and FFD layout produce `1x / 2x / 3x` tiled terrain, encoded off the main thread by `PngWriter` and `FogMaskCodec` (RLE).
- Dynamically extracts benches, collectibles, fishing spots (native `Reelbug.LureTypes`), and Wish sources (hunting, corpse drops, world pickups, and additive sub-scene Wishes), staying future-proof for updates and DLCs.

### 4.2 Reflection Registry & Third-Party Mod Compatibility
- All reflection lookups for private or version-optional game members live in `Interop/GameReflection.cs` with an automated startup health self-check.
- `Core/SpriteAssignGuard.cs` isolates exceptions from third-party `Image.sprite` hooks with deduplicated logging, paired with deferred UI initialization.

### 4.3 Native UI & Marker Menu Reuse
- `UI/NativeMapCanvas*` mounts onto the vanilla `HudCamera` Canvas, compositing fog with GPU `SoftMask` and overlaying live breakable walls/gates.
- Reuses the vanilla 5-color `MapMarkerMenu` directly (color selection, stock counters, bidirectional `placedMarkers` sync), elevating the centered diamond cursor and temporarily decluttering non-marker icons while placing pins.

### 4.4 Teleportation & 16:9 Preview Snapshots
- `Services/TeleportService.cs` handles 1-step indoor bench warps, safe bench stand-up before teleporting, `Physics2D` collision-safe landing, island recentering, and arrival invulnerability.
- `Services/PreviewCaptureService.cs` silently captures 16:9 room thumbnails for benches, collectibles, and unexplored exits into an O(1) LRU cache.

---

## 5. Interaction Design Philosophy

1. **Intent-Driven, Hotkey-Minimal**: The full map never hijacks rebindable combat actions (`Dash` / `Attack` / `Jump`) or clutters the screen with extra overlay buttons.
2. **Three-State Confirm Gesture** (`Core/FullMapGestureRules.cs`):
   - Short press: teleport or open the vanilla 5-color marker menu;
   - Multi-tap (3× on locked icons, 4× Left-click/`Enter` on empty space): temporarily unlock that teleport tier for the current session (empty-space `Z` / Controller `A` stays dedicated to markers);
   - Hold (`0.65s` `Radial360` charge ring): cycle fog / reveal-all modes.
3. **Bidirectional Layer Switch** (Real Terrain ↔ Vanilla Hand-Drawn Map):
   - Keyboard/mouse uses zoom overshoot (scroll down 4 notches / hold `-` for `0.52s` at min zoom; scroll up 3 notches / hold `+` for `0.48s` from vanilla map);
   - Controller uses symmetric Dual-Stick horizontal Pinch/Spread (`0.35s` + release latch) without interfering with Right Stick fast-panning;
   - Driven by a `0.42s` SmoothStep cross-fade and silver-silk radial wave ring; Quick Map follows the Full Map's active layer mode automatically.
4. **Strict Single-Cursor Exclusivity**: Controller/keyboard mode shows only the centered crosshair while hiding the OS pointer; actual mouse movement restores the OS pointer and hides the crosshair.
5. **Minimal Blacklist + Native HUD Sync for Minimap** (`Core/MinimapVisibilityRules.cs`): Follows `GameCameras.IsHudVisible` / `IsInCinematic` / `HudCanvas.IsVisible` / `HudGlobalHide.IsHidden` so healing, dashing, skills, tools, and benches never flicker.

---

## 6. Testing & Verification Layers

- **Pure Unit Tests**: Cover `Core/` rules, terrain classification, zone palette contrast, reflection member guards, etc., running fully self-contained in CI without a local game install.
- **Real-Install Audits (`LocalInstall_*`)**: Validate room, bench, collectible, fishing spot, and Wish source extraction against an actual Silksong install; automatically skipped in CI when no game is present.
- **Real-Game E2E & Visual Review**: For changes touching UI, animations, input, cursors, coroutines, or rendering, run sandboxed 60fps capture and frame-by-frame visual inspection per [e2e-test-plan.md](e2e-test-plan.md).
