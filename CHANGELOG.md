# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- MIT `LICENSE`, `.gitattributes`, `global.json`, `nuget.config`, `CONTRIBUTING.md`, and bilingual `README.md` / `README.en.md`.
- Public NuGet compile references (`Silksong.GameLibs`, `BepInEx.Core`, `BepInEx.PluginInfoProps`, `UnityEngine.Modules`) enabling zero-game-install builds and cloud CI.
- `PackageRelease` MSBuild target producing ready-to-extract `dist/SilksongCollectibleMap-v<Version>.zip` archives.
- GitHub Actions workflows for CI (`format`, `build`, `test`, `package`, `commitlint`) and tag-driven GitHub Releases (`v*` with version-match validation and `SHA256SUMS.txt`).
- xUnit test project (`tests/SilksongCollectibleMap.Tests`) covering `PngWriter`, `FogMaskCodec`, `MapLocale`, and preview key generation (35 tests).
- Centralized `Interop/GameReflection.cs` registry with startup binding health diagnostics.
- Automatic one-time migration from legacy `local.silksong.collectiblemap.cfg` to `io.github.ghideinm.silksong.collectiblemap.cfg`.

### Changed
- Unified plugin version and metadata into `Directory.Build.props` (`MyPluginInfo` single source of truth) and standardized plugin GUID to `io.github.ghideinm.silksong.collectiblemap`.
- Organized source tree into domain subdirectories (`Core/`, `Interop/`, `Tracking/`, `Terrain/`, `Services/`, `UI/`) and decomposed `GameStateTracker` into 4 focused files.
- Tightened static analysis: reduced `NoWarn` from 31 rules to 2 (`CA1051;CA1707`), enabled dead-code rules (`IDE0051`, `IDE0052`), and enabled `#nullable enable` on core/interop modules and tests.

## [2.2.0] - 2026-12-13

### Added
- Native `tk2dSprite` Hornet compass icon, death cocoon (`Shade_Pin`) with hover info card, active `QuestMapMarker` pins, native `MapPin` POIs, and player-placed custom markers (`placedMarkers`).
- Off-screen directional edge arrows on the full map for active quests, death cocoon, and custom waypoints.
- Smooth `0.22s` cross-fade transition when zooming back out to vanilla `Wide Map`.
- Full controller hotkey parity across full-map navigation, toggles, teleportation, and waypoints.
- Decoupled `Map UI Language` and `F1 Menu Language` settings (`Auto / English / Chinese`) plus live background rebuild progress bar.

### Changed
- Preserved vanilla `Wide Map` overview when zoomed out and eliminated the 1-frame vanilla map flash on `ZoomIn` / `AutoZoomIn`.
- Decluttered full-map HUD and removed the redundant bottom-left 5-icon counter strip.

## [2.1.0] - 2026-12-12

### Added
- 6-section bilingual F1 configuration menu with color rings, high-value pulse glow, silk breadcrumb trail, unexplored frontier exit markers, room connectors, and right-click waypoint compass.
- Schema v3 terrain cache persisting room transitions and one-click preview cache clearing.

### Fixed
- Fixed hover ring anchor, vanilla map bleed-through, and fog gamma-perceptual curve (`dimFactor^2`).
- Prioritized Windows and macOS sans-serif Chinese fonts.

## [2.0.0] - 2026-12-12

### Added
- Pure-C# cross-platform Addressables scene extractor, collectible & Lost Flea extractor, Graph-Laplacian CG layout solver, tiled (`<=4096px`) `1x/2x/3x` PNG terrain renderer, and RLE fog mask builder (zero Python/static JSON dependencies).
- Native `HudCamera` WorldSpace UGUI Canvas with GPU `SoftMask` fog compositing across Full Map, Quick Map, and Corner Minimap.
- Off-screen room snapshot capture service with leak-safe `O(1)` LRU cache and safe cross-room teleportation with arrival invulnerability.
