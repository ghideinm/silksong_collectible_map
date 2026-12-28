# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [2.4.1] - 2026-12-28

### Added
- **Clean Marker-Only View While Placing Custom Pins (#23)**: Opening the native 5-color `MapMarkerMenu` on the Real-Terrain Full Map now temporarily hides all other map pins (collectibles, benches, landmarks, quests, wish targets, fishing spots), unexplored exits, trails, edge arrows, waypoints, and death cocoon so previously placed custom pins stand out immediately, restoring everything automatically on exit.
- **Silk-Mist Radial Wave Layer Transition (#25)**: Upgraded Full Map layer switching (`Real Terrain ↔ Vanilla Hand-Drawn`) to a `0.42s` SmoothStep cross-fade with subtle depth zoom (`0.91 → 1.00` fade-in, `1.00 → 0.94` fade-out) and an expanding/contracting silver-white silk wave ring + soft mist veil on `_overlayCanvas` (zero custom shaders).

### Fixed
- **Controller Dual-Stick Pinch/Spread Switching (#27)**: Removed single right-stick zoom-in switching on the Vanilla Full Map (which conflicted with vanilla right-stick fast panning) and replaced controller layer switching with symmetric horizontal dual-stick gestures (`L← + R→` spread to Real Terrain, `L→ + R←` pinch to Vanilla Hand-Drawn; `0.55` independent deadzone, `1.15` horizontal dominance, `0.35s` hold, release latch). Keyboard/mouse wheel and `+/-` switching remain unchanged.
- **Minimap Flicker Permanently Eliminated via Blacklist + Native HUD Sync (#26)**: Replaced the `controlReqlinquished` 21-ability movement whitelist and debounce with an explicit non-gameplay blacklist plus native HUD/cinematic visibility sync (`GameCameras.IsHudVisible`, `GameCameras.IsInCinematic`, `HudCanvas.IsVisible`, `HudGlobalHide.IsHidden`; `123/123` verified reflection bindings), eliminating flicker during Bind healing, Silk Skills, and all other gameplay actions while cleanly hiding during cutscenes, menus, and deaths.
- **Marker-Mode Diamond Reticle Z-Order & Center Alignment (#24)**: Elevated `MapMarkerMenu.placementCursor` renderers (`Inventory`, `sortingOrder = 120`) above `_fullCanvas` and aligned its geometric bounds center directly to the viewport placement center (0px offset), cleanly restoring original sorting and local position on exit.
- **Authoritative Vanilla `MapZone` Room Coloring (#28, Schema v16)**: Reads room-to-zone assignments directly from `maps_assets_all.bundle` (`964` `GameMapScene` entries, with dedicated `Blasted_Steps`, `Coral_Caves`, `Grand Gate`, and adjacent indoor-room inheritance) before falling back to scene-name prefixes, eliminating cross-zone miscoloring on `Bellway_*`, `Bone_East_*`, `Dock_03b`, `Library_11/12`, `Dust_09`, and more.
- **Wish Target Completion Filtering & Full Drop/Corpse/Sub-Scene Extraction (#29, Schema v16)**: Automatically hides wishes when `FullQuestBase.CanComplete == true` or when individual sub-targets meet their required count / `AltTest.IsFulfilled`, filters conditional/tracked sources in real time, deduplicates same-room Boss drops (`Bone_15` `Skull King Fragment`), and adds extraction for `enemycorpses*.bundle` corpse drops (`Pilgrim Rags`, `Song Pilgrim Cloaks`, `Roach Killing`, `Fine Pins`, `Broodmother`, `Giant Gull`), `HealthManager` drops (`Crow Feathers`), `PersistentEnemyItemDrop` quest drops (`Rock Rollers` 3/3 with mutual-exclusion conditions), PlayMakerFSM `CollectableItemCollect` (`Shell Flowers` 6/6), and quest-gated additive sub-scenes (`Beastfly Hunt`). **Note:** First launch after updating automatically triggers a one-time background terrain pack rebuild to Schema v16 (`538/538` unit tests passing locally).

## [2.4.0] - 2026-12-26

### Added
- **Intent-Driven Full-Map Gestures & Zero Combat-Key Borrowing (#21)**: Replaced hardcoded `V`/`RT` (warp mode) and `G`/`X` (fog mode) shortcuts with a unified Confirm-button (`Left-Click` / `Enter` / `Z` / Controller `A`) gesture state machine (`Core/FullMapGestureRules.cs`): short press to warp or open the native 5-color `MapMarkerMenu` on empty space; rapid multi-tap (`3x` on locked benches/collectibles, `4x` on empty space for mouse/`Enter`) to temporarily unlock that warp tier for the current session without modifying `.cfg`; hold `0.65s` (showing a `Radial360` charge ring after `0.18s`, auto-cancelled on mouse drag) to cycle fog modes. Removed all combat-action bindings (`Dash`, `Attack`, `Jump`) and added same-frame `MenuCancel` protection so exiting with controller `B` never misfires toggles.
- **Pure Zoom-Only Vanilla ↔ Real-Terrain Layer Switching (#18)**: Switch between Real-Terrain and Vanilla Hand-Drawn Full Map purely via zooming with symmetric hold/wheel thresholds and `0.32s` SmoothStep bidirectional cross-fade (no extra UI buttons or hotkeys): zoom out to `0.16x` and keep holding zoom-out (`0.52s` on right-stick/`-`, or `4` downward wheel notches) to cross-fade to the Vanilla Map; hold zoom-in (`0.48s` on right-stick/`+`, or `3` upward wheel notches) on the Vanilla Map to cross-fade back into Real Terrain with anti-bounce release latching. Quick Map automatically follows the current Full Map layer mode.
- **Fishing Spots & Catch Lists (#22, Schema v15)**: Dynamically scans all `231` fishing water regions (`ReelbugSource`, `SurfaceWaterRegion`, `LavaBox`) across the world (filtering out `No Reelbugs` sentinels and `Junk` entries) with accurate native `Reelbug.LureTypes` labels (`Any / Basic / Lava / Lifeblood`), hover catch lists, live completion checkmarks, and an independent `ShowFishingSpots` F1 toggle.
- **Active Wish Target Highlighting (#20, Schema v15)**: Dynamically extracts `1,094` room-aggregated wish target sources (`EnemyDeathEffects*`, `SpecialQuestItemVariant`, and world `CollectableItem` quest objectives) and highlights only currently accepted, uncompleted wishes via `QuestManager.GetActiveQuests()` / `GetAcceptedQuests()` with an independent `ShowActiveWishTargets` F1 toggle. **Note:** First launch after updating automatically triggers a one-time background terrain pack rebuild to Schema v15.
- **Enhanced Adjacent Zone Color Contrast (#19)**: Tuned zone fill and outline palettes in `TerrainCacheBuilder.Models.cs` to improve visual separation between adjacent regions while keeping dark-theme icon readability, backed by `ZonePaletteContrastTests`.
- **Expanded Unit Test Suite (`537/537` passing locally; `530` passing / `7` skipped in CI)**: Added `FullMapGestureRulesTests`, `WishAndFishingRulesTests` (including full-world Schema v15 fishing lure / no-junk / wish-source audit), `ZonePaletteContrastTests`, and expanded `MapOverrideRulesTests` and `MinimapVisibilityRulesTests`.

### Fixed
- **Corner Minimap Flicker During Movement Abilities (#17)**: Expanded `MinimapVisibilityRules.IsActiveMovementAbility` with wall-clinging, wall-sliding, wall-jumping, wall-scrambling, mantling, floating, umbrella-floating, silk skills, and whip-lashing (`116/116` verified reflection bindings), plus a `0.20s` debounce for non-cutscene/non-death transient `controlReqlinquished` states while keeping cutscenes and deaths instant-hide.
- **Linux Full-Map Cursor Unlock & Single-Cursor Parity**: Added guarded `Cursor.set_lockState` / `Cursor.set_visible` Harmony Prefixes (with clean F1 ConfigurationManager and exit/teleport restoration) so Linux/Wayland mouse dragging works smoothly and only one cursor (either center crosshair or mouse pointer) is visible at any time.
- **Docs & Hygiene Cleanup**: Synced bilingual `README.md` / `README.en.md`, `docs/nexusmods.bbcode`, `SUPPORT.md`, `CONTRIBUTING.md`, and `docs/e2e-test-plan.md`, unified Harmony ID to `MyPluginInfo.PLUGIN_GUID`, and removed obsolete legacy migration notices from READMEs.

## [2.3.7] - 2026-12-22

### Fixed
- **Third-Party `Image.set_sprite` Compatibility & Deferred UI Init (#12)**: Deferred `NativeMapCanvas` creation from `Awake()` to `Start()` (with up to 3 lazy retries in `LateUpdate()`), assigned explicit non-empty names to all procedural `Texture2D`/`Sprite` instances, wrapped every `Image.sprite` assignment in `SafeSetSprite` (`Core/SpriteAssignGuard.cs`) to isolate third-party Harmony Postfix exceptions (e.g., `CustomizerT2DOnly.TrySwap`) with per-signature deduplicated warnings, extended `OnGUI` fallback progress/toast rendering when `_nativeCanvas == null`, and added `Awake`/`Start` + `25%/50%/75%/100%` terrain rebuild milestone logs.
- **Safe Bench Exit Before Teleport & Same-Scene Pullback Fix (#13)**: Added `Core/TeleportBenchRules.cs` and automatic bench stand-up flow in `TeleportService` before same-scene and cross-scene warps (wait transient state -> native `GET UP` -> `CANCEL BENCH` fallback with `!atBench && !controlReqlinquished && acceptingInput && Dynamic` verification -> safe abort with Toast if still locked), plus same-scene menu flag cleanup and `0.15s` landing hold so Hornet never gets pulled back or softlocked after sitting or respawning on a bench.
- **Hanging Rosary String Threshold, Instant Refresh & Dead-Object Cleanup (#14, Schema v13)**: Fixed `RosaryCacheString` completion threshold (`doneVal = maxHits - 1` instead of `maxHits`, eliminating the need for a phantom swing at empty air; synced both in `TerrainCacheBuilder` and live runtime tracking), filtered editor-disabled zero-condition passive world currency/caches/FSM chests (removing the uncollectible ghost bead `Geo Small Persistent (1)` in `Chapel_Wanderer`, turning `念珠堆 (3颗)` into `念珠堆 (2颗)` while keeping all legitimate boss/arena/deposit rewards), added 6 optional instant-refresh Harmony Postfixes plus live `Breakable` caching, and added partial `pBoolAll` progress readouts (`已拾取 X/Y` / `Collected X/Y`) on the hover card. **Note:** First launch after updating automatically triggers a one-time background terrain pack rebuild (~80s).
- **Room-Junction White Blocks & Dynamic Breakable Walls / Gates (#15)**: Added `ClassifyLayer8BoxCollider` to filter `9,337` wall-patch / non-slider / battle-gate colliders (reducing bright white-block main-map junctions from `920` to `0`) while retaining `3,292` real platforms rendered with air-clipped soft translucent tints; split breakable walls (`234/240` = `97.5%` dynamically tracked) and gates/doors (`95/223` = `42.6%` dynamically tracked) onto a new runtime `BarriersLayer` across Full Map, Quick Map, and Minimap that hides cleared barriers in real time and softly degrades untracked gates.

### Added
- **Expanded Unit Tests & Full-World Audits (`415/415` passing locally; `409` passing / `6` skipped in CI)**: Added `SpriteAssignGuardTests`, `TeleportBenchRulesTests`, `CollectibleAuditTests` (including full-world dead-bead & `RosaryCacheString` threshold audit), and `TerrainClassifierTests` (including dynamic barrier tracking coverage audit).

## [2.3.6] - 2026-12-21

### Fixed
- **Missing Sea of Sorrow Reef Island (`Bay_Island_Test` / 尖滩礁, Schema v12)**: Removed `bay_island_test` from `TerrainCacheBuilder.SkipScenes` (Team Cherry reused that scene name for the released DLC Reef island in `GameMapIsolatedSceneGroup`). Terrain pack expands cleanly to `607` rooms (`606 -> 607`), `115` benches (`114 -> 115`, adding `RestBench_Boat`), and `731` collectibles (`728 -> 731`, adding `Fishing Hook`, `Shard Pouch`, and `Fort Cell Key`) within the `7840x3177` (`8` tiles) atlas. **Note:** First launch after updating automatically triggers a one-time background terrain pack rebuild.
- **Island / Main-Map Auto-Recenter**: Added camera context tracking (`MapOverrideRules.ShouldCenterCameraOnMapOpen`) so crossing between the main map and any detached island/sub-area (or between two different islands) automatically centers the Full Map on Hornet even when `RememberMapCamera = true`.
- **Late-Game State-Variant Scene Lookup Fallback**: Added `NativePinHelpers.StripStateVariantSuffix` (`_destroyed`, `_completed`, `_fixed`) as a fallback in `GameStateTracker.TryGetHeroMapPos` and `Refresh` so Hornet's position resolves accurately inside skipped state-variant rooms.

### Added
- **Vanilla Island Map Group Audit & Unit Tests (`341/341` passing locally)**: Added `10/10` vanilla `GameMapIsolatedSceneGroup` coverage checks (explicitly skipped in CI when local game files are absent) plus unit tests for `ShouldCenterCameraOnMapOpen`, `StripStateVariantSuffix`, and `SkipScenes` exclusions (`337` passing, `4` skipped in CI).

## [2.3.5] - 2026-12-20

### Added
- **Independent Vanilla Map Switches (`UseVanillaFullMap` & `UseVanillaQuickMap`)**: Split the legacy `ReplaceQuickMap` toggle into two independent options in `01. General & Language` (both default `false`), allowing players to revert either the Full Map or the Quick Map completely back to vanilla Silksong visuals and input logic without affecting the other view or the corner minimap. Existing configs with `ReplaceQuickMap = false` are migrated automatically to `UseVanillaQuickMap = true`, and live toggling `UseVanillaFullMap` off recenters the camera cleanly when needed.
- **Additive Sub-Scene Bench Merging & Stage-Gated Benches (Schema v11, `92 -> 114` benches)**: Extended `TerrainCacheBuilder` to extract `SceneAdditiveLoadConditional` links, attach `ConditionRecord` progression rules to `BenchRecord` (scoped per `AssetsFile`), and merge additive sub-scene benches (`aqueduct_05_pre`, `aqueduct_05_caravan`, `greymoor_08_caravan`) into their host rooms (FSM-loaded sub-scenes without a loader test inherit the matching vanilla `Bench Pin` `DeactivatePlayerDataTest` from `maps_assets_all.bundle` — no hardcoded scene rules) while keeping distinct same-location stage benches (`bone_10`, `dust_11`, `coral_judge_arena`, `aqueduct_05`). **Note:** First launch after updating automatically triggers a one-time background terrain pack rebuild (~1.5 minutes).
- **Vanilla Bench Pin Cross-Audit & Unit Test Suite (`323/323` passing locally)**: Added `VanillaBenchAuditTests` (explicitly skipped in CI via `LocalGameBenchAuditFactAttribute` when local game files are unavailable) verifying `97/97` vanilla `Bench Pin` coverage, per-room multi-pin counts, Caravan stage `0..3` parity against `maps_assets_all.bundle`, and all `27` conditional bench invariants against real `PlayerData` members, plus `ConditionEvaluationTests`, `MapOverrideRulesTests`, `MinimapVisibilityRulesTests`, `NativePinHelpersTests`, and expanded `RestBenchExtractorTests`.

### Fixed
- **Off-Screen Preview Capture Dark Room Masking**: Temporarily hid non-inverse secret-room black masks during off-screen preview capture and performed a one-time cleanup of legacy tiny dark preview JPGs (`PreviewSchemaVersion`).
- **Minimap Hiding During Dash / Sprint / Harpoon Dash (#8)**: Added `Core/MinimapVisibilityRules.cs` and optional post-1.0.30000 `GameReflection` bindings (`isHarpoonDashing`, `isCaptured`) so active movement abilities no longer hide the corner minimap while cutscenes, transitions, and deaths still do.
- **Missing Edit-Time Inactive Rest Benches (#9)**: Replaced the strict `wt.Active` filter in `TerrainCacheBuilder.Extractor.cs` with `ShouldIncludeRestBench` (excluding `trap`/`fake`/`deprecated`/`travel`/`sink` containers) and condition-aware `DeduplicateBenches`, restoring missing benches such as `Bay_01` and `Dust_11`.
- **Custom Marker Offset & Vanilla QuickMap Visibility (#10)**: Fixed double `TransformPoint` in `EnsureGameMapSpatialCache` (`TryGetSpriteBounds` world-space vs local-space branch), merged split `GameMapScene` bounds, added DLC island `GetPlacedMarkers`/`SetPlacedMarkers` reflection bindings, aligned UV clamping for round-trip marker projection, and restored `spawnedMapMarkers` renderers when opening the vanilla QuickMap.
- **Native Flea Caravan & Quest Pin Filtering / Stage Tracking (#11)**: Filtered out Flea Tracker sub-pins using `GameMap.fleaPinParents` and `ShouldSkipNativePoiPin`, evaluated `DeactivatePlayerDataTest` live (plus `CaravanTroupeLocation` gating under `RevealAllTerrain`), normalized split quest scene names, and added `"Flea Caravan"` / `"跳蚤商队"` display labels.
- **Build & Log Hygiene**: Added missing `UnityEngine.AudioModule` reference under `UseLocalGameLibs=true` and negative-cached `SavedItem` subclasses whose `GetPopupIcon()` / `GetPopupName()` throw `NotImplementedException` in `GameStateTracker.Sprites.cs`, so the same item is never probed twice (null results are still retried).

## [2.3.4] - 2026-12-18

### Added
- **FSM Behavior-Primitive Collectible Extraction (Schema v9, `700 -> 728` items)**: Added Branch J in `TerrainCacheBuilder.Collectibles.cs` to extract persistent currency/shard chests (`Chest Control` + `Geo*`/`Shard*` vars, such as `Dock_06_Church` `City Shard Chest` / `甲壳碎片宝箱`), shard deposits (`SpawnAndFlingShellShards`), and interactive `SavedItemGet*` pickups / Citadel Map Machines; added real-time in-room chest & shard fossil completion tracking (`PersistentBoolItem` + `Chest Control` `Activated`) so opening a chest marks `✓` before leaving the room.
- **Complete Physical Entity Anchoring for All Native Station & Shop POIs**: Added scene scanning for `door_fastTravelExit` (`bellway`), `door_tubeEnter` (`ventrica`), `door_arriveByBoat` (`boat`), `SimpleQuestsShopOwner`, `BayBoatbugShop`, and `Librarian`, plus split sub-scene suffix normalization (`NativePinHelpers.NormalizeVanillaMapSceneName`, stripping `_right`/`_left`/`_top`/`_bot`/`_main`/`_destroyed`), anchoring all `39/39` active vanilla POIs (including `Bellway_03`, previously skewed to the right cliff) to their true world coordinates and safe landing spots.

### Fixed
- **Legacy Build NRE Isolation, Compact FFD Layout & Old-GPU Memory Guards (#7)**:
  - Added `SafeGetBaseField` fault isolation across all bundle/FSM/collectible reads plus `scriptTypes` fast-skip for unmapped Unity/third-party scripts, preventing single bad components in older Silksong builds from discarding room terrain & doorway topology; logged full stack traces for the first 3 scene/collectible errors and prevented Mono background rebuild threads from starving Unity startup.
  - Unified sub-area & atlas panel packing into a height-descending First-Fit (FFD) layout with an old-GPU-safe width cap (`<= 8192px`, packing official Silksong cleanly into `7621x3186` / `8` tiles — smaller area and zero bottom void), added empty terrain tile culling, enforced scale-aware `MaxScaledTilePixels` & `SystemInfo.maxTextureSize` guards during rebuild and `FogMaskTexture` creation.
- **Teleport Floor Clearance & Enemy Alert Range Fix**: Measured live `BoxCollider2D` hero feet offset, filtered out `isTrigger` colliders and roaming enemy `Alert Range` triggers (`HealthManager`) from static hazard checks, and enforced terrain line-of-sight during spiral pocket search so landings next to guarded chests never clip through thin floors.

## [2.3.3] - 2026-12-17

### Added
- **Main-Map Indoor Bench Proxy Pins (`ShowIndoorBenchesOnMainMap`, #6)**: Projects all 11 directly connected indoor sub-room benches (`Bellshrine_Enclave -> Song_Enclave`, `Belltown_Room_Spare -> Belltown`, `Room_Diving_Bell -> Dock_12`, etc.) onto their main-map host entrances via forward doors or reverse match + vanilla `Bench` `MapPin` projection, keeping vanilla bench visuals, anti-overlap nudging, Scheme A visibility (inheriting host `RoomHasZoneMap`), indoor 16:9 preview snapshots, and direct Benches-Only teleportation; added pure-logic `IndoorBenchResolver` and 5 unit tests (`81/81` passing).

### Fixed
- **Live `Physics2D` Bench & Safe-Spot Landing Calibration**: Validated bench landings (probing from `(Lx, Ly + 0.6)`) and precomputed safe spots against live `Physics2D` colliders in `TeleportService.ResolveRuntimeSafeLanding` so teleporting onto non-tilemap `BoxCollider2D`/`PolygonCollider2D` floors (e.g. `Room_Diving_Bell`, `Bellshrine_Enclave`) never clips into the floor.

## [2.3.2] - 2026-12-16

### Added
- **Unexplored Exit Preview Snapshots & Hover Cards**: Automatically captures 16:9 real-scene thumbnails for room exits/doorways (`UnexploredExits`) upon entering a room (with inward edge framing so locked gates, breakable walls, and high ledges are clearly visible), and displays a cyan-bordered hover preview card (`未探索出口 / 未探索门洞` + `→ Target Room`) when hovering cyan exit diamonds on the full map.

### Fixed
- **Gamepad `A` / Keyboard `Z` Direct Warp to Placed Custom Markers**: Pressing `A` (gamepad) or `Z` (keyboard) while hovering a placed custom marker now teleports directly to that marker when icon teleportation is enabled, instead of reopening `MapMarkerMenu` to remove it.
- **Faraway Preview Capture & Character-Free Snapshots**: Temporarily hides the `HeroController` renderer hierarchy (character, needle, particles, `Vignette` + `black_solid` skirts) and camera vignette strictly around synchronous off-screen `Camera.Render()` (zero main-screen flicker), calibrates dark-frame filtering for Silksong's pure-black terrain silhouettes (`meanLuma < 1.5 || litFrac < 0.012`), and applies gentle midtone gamma lift (`0.72`) on dim corner captures so faraway items and exits capture cleanly on room entry without the player character blocking the shot.

### Changed
- Removed redundant `vX.Y.Z` suffix from the Nexus Mods `Main files` display name in `.github/workflows/release.yml` (the version is already shown in the Version column).

## [2.3.1] - 2026-12-16

### Fixed
- **Native `MapMarkerMenu` Reuse on Real-Terrain Full Map (#1)**: Directly integrated Silksong's native 5-color `MapMarkerMenu` UI, diamond reticle, color switching, stock counters, and bidirectional `PlayerData.placedMarkers` / `GameMap.SetupMapMarkers()` sync on top of the 1:1 real-terrain map; automatically hides mod crosshair and hover cards while placing markers, preserves `InventoryPaneList` state for clean layer-by-layer `A`/`B` exit (`MapMarkerMenu -> FullMap -> WideMap`), and adds sub-room nearest-neighbor projection fallback.
- **Weaver Ability & Crest Get Shrines (#2, #5)**: Added FSM enum parsing for all 7 Weaver Ability Shrines (e.g. Silkspear, Swift Step, Cling Grip) and 9 Crest Get Shrines (e.g. Reaper, Wanderer, Beast) with bilingual localization, live collected/unlocked (`✓`) tracking, and `ShowCollectedItems` filtering; added `PlayerDataTestResponse` and `Activate/DeactivateIfPlayerdata` conditional gate parsing (fixing `Bone_02` false positives) and bumped `CurrentSchemaVersion` to `8` (automatic one-time background cache rebuild on upgrade: `684 -> 700` collectibles).
- **Phantom DLC Corner Custom Markers (#3)**: Filtered `(0, 0)` sentinel coordinates, far out-of-bounds projections (`maxBoxDistSq`), and unvisited-room custom markers so invalid markers no longer snap into unexplored DLC corners.
- **Input, Fade & Flash Fixes**: Paused full-map controls while F1 ConfigurationManager is open, removed hardcoded `W/A/S/D` conflict with Silksong's default `A` (Cancel/Zoom Out), restored `WideMap` fade after same-room teleports, and suppressed 1-frame vanilla map flashes on open and QuickMap.

### Added
- **Refined Room Connectors for Slightly Offset Rooms (#4)**: Adjusted room connector display range to `(4, 256)` map units so slightly offset adjacent rooms (such as Bonetown ↔ Marrow and Marrow shafts) show clean connecting lines without cluttering touching borders.
- Expanded `Interop/GameReflection.cs` health check to `83/83` verified bindings, expanded xUnit tests to `76` passing tests, and added the comprehensive 9-suite E2E master test plan (`docs/e2e-test-plan.md`).

### Changed
- Removed the obsolete `EnableRealTerrainMap` full-map toggle and temporary `P`/`1-5` custom marker shortcuts now that native `MapMarkerMenu` is seamlessly reused.

## [2.3.0] - 2026-12-14

### Fixed
- **Teleport-Landing Instant Map-Open Softlock**: Resolved Wide Map / Inventory UI lockups when opening the map immediately upon landing from a teleport by resetting `InventoryMapManager.zoomRoutine`, restoring `InventoryPaneList.CanSwitchPanes` / `CloseBlocked` / `InSubMenu`, transitioning `Map UI Control` back to `WIDE MAP`, waiting for `Inventory Control` FSM to reach `Closed` before warping, and guarding `RegainControl()` against active or opening inventory FSM states.
- **SoftMask Binary Fog Clipping**: Fixed `SoftMask.softness = 0f` hard-threshold binarization (`softness = 1f`), added `FogVersion` + `FogMaskRect.hasChanged` live redraws when dragging F1 opacity sliders, and applied perceptual pre-gamma compensation (`opacity^0.54`) for smooth 0%–100% linear opacity control.
- **Direct Asset Zone-Map Tracking & Physical Facility Snapping**: Extracted exact `pdBool` flags directly from `PlayerDataBoolCollectable` / `PlayerDataCollectable` assets for all 14 zone maps, scanned 35 physical facilities (`ShopOwner` / `SimpleShopMenuOwner` / `BayBoatbugShop` / `SurfaceWaterRegion` hot springs) with activation conditions and tilemap-verified `SafeX/SafeY` landing spots (`CurrentSchemaVersion` bumped to `5`), and snapped native POI `MapPin` icons directly onto their exact physical facility coordinates.

### Added
- **Independent Dual Fog Opacity Sliders**: Split fog opacity into `UnvisitedRoomOpacity` (default `50%`, unvisited rooms in owned zone maps) and `UnmappedZoneOpacity` (default `25%`, unexplored zones without a map).
- **Runtime Physics2D Safe Landing Calibration**: Added live `Physics2D` terrain & `DamageHero` obstacle avoidance plus downward ground snapping for dynamic targets (quest markers, custom waypoints, cocoons, and free drops).
- **Native MapZone DLC Fallback & Boat/Dock Localization**: Added dynamic `Language.Get(..., "Map Zones")` fallback naming for future DLC zones and added `Boat / Dock` (`渡船 / 船坞`) POI localization.
- Expanded `Interop/GameReflection.cs` health check to `61/61` verified bindings and expanded the xUnit test suite to `58` tests.

### Changed
- **Per-Scene Live Component Caching**: Cached active-scene `GeoRock`, `RosaryCache`, `BreakableHolder`, `CollectableItemPickup`, and `CurrencyObjectBase` components once per scene change instead of rescanning every 0.5 seconds.
- **ScriptableObject Class-Hierarchy Classification & Shop Key Detection**: Prioritized ScriptableObject inheritance in `ClassifyCollectible` and checked `ShopOwnerBase.shopTitle` before name heuristics.
- **Cleaner Full-Map UI & Out-of-the-Box Defaults**: Removed the bottom-right HUD button strip (`ShowBottomHud`) and the temporary vanilla/real-terrain toggle (`ToggleVanillaMapKey`), updated default F1 presets (`RememberMapCamera`, `ShowUnvisitedCollectibles`, `ShowCollectedItems`, `HighlightUnexploredExits`, `ShowRoomConnectors`, `ShowPinColorRings`, `HighValuePinPulse`, `ShowBreadcrumbTrail`, `CornerBrackets` minimap at `50%` opacity), and split `Plugin.cs` / `NativeMapCanvas.cs` into modular partial files.

## [2.2.3] - 2026-12-14

### Fixed
- **Unique Pickup Collection Tracking**: Resolved missed collected badges on unique `CollectableItemPickup` items (Relics such as `Seal Chit Aspid_01`, unique Tools, Crests, and unique key items) whose `Awake()` destroys `PersistentBoolItem` and stores progress exclusively in `CollectableRelicManager` / `ToolItemManager` / `CollectableItemManager`.
- **Zone Map Pickup Tracking**: Marked `savedItem` zone map pickups (e.g. `Abyss Map`, `Slab Map`, `Cog Map`, DLC maps) as collected via Silksong's native `GameMap.HasMapForScene` (`RoomHasZoneMap`).
- **SceneData.geoRocks & Live In-Room Sync**: Parsed Silksong's `PersistentIntCollection` format for `SceneData.geoRocks` (with case-insensitive key normalization across all persistent snapshots) and added live active-scene state overlay for `GeoRock`, `RosaryCache`, `BreakableHolder`, `CollectableItemPickup`, and `CurrencyObjectBase` (with inactive-object guards) so collected badges update immediately before leaving the room.
- **GeoRock Classification & RosaryCacheString Thresholds**: Reclassified all 33 `GeoRock` deposits from Shell Shards to Rosaries (`Rosary Deposit` / `念珠矿堆`, matching actual in-game rosary drops) and corrected `RosaryCacheString` `DoneVal` expansion (`maxHits - 1`) in `TerrainCacheBuilder` (bumping `CurrentSchemaVersion` to `4` for automatic background cache upgrade).
- **Grounded Native POI Positioning**: Snapped Bellway and Ventrica `MapPin` icons directly to their room's physical transition doors, projected remaining POIs into their known parent room's `VanillaSceneBounds`, and clamped sky-floating schematic pins in tall outdoor rooms (e.g. `Bonetown`) onto the room's walkable floor band.

### Added
- Expanded `Interop/GameReflection.cs` startup health check to `52/52` verified bindings covering all live-room collectible components.

## [2.2.2] - 2026-12-13

### Fixed
- Fixed critical runtime `FieldAccessException` on `HeroController::transform` caused by NuGet `Silksong.GameLibs` publicizing a private `HeroController.transform` field that shadows `UnityEngine.Component.transform`; explicitly cast `HeroController` to `Component` in `Plugin.Update`, `GameStateTracker.TryGetHeroMapPos`, and `TeleportService.PlaceHeroSafely`.
- Migrated Thunderstore package dependency from deprecated `BepInEx-BepInExPack_Silksong` to the official community-maintained `silksong_modding-BepInExPack_Silksong-1.0.3`, and published under the clean package name `SilksongRealTerrainMap`.

### Added
- Added `PublicizedMemberGuardTests` PE metadata unit test to prevent future accidental IL bindings to shadowed private `transform` / `gameObject` fields on `Assembly-CSharp` types.

### Changed
- Upgraded all GitHub Actions in `.github/workflows/ci.yml` and `.github/workflows/release.yml` to native Node.js 24 major versions (`checkout@v7`, `setup-dotnet@v6`, `upload-artifact@v7`, `download-artifact@v8`, `action-gh-release@v3`, `pnpm/action-setup@v6`, `setup-node@v7`).

## [2.2.1] - 2026-12-13

### Added
- Added `SUPPORT.md` self-service troubleshooting and issue routing guide.
- Added automated multi-platform publishing workflow (GitHub Release + approval-gated Nexus Mods & Thunderstore sync), Thunderstore `256x256` icon and `thunderstore/thunderstore.toml`, plus bilingual Nexus Mods BBCode template (`docs/nexusmods.bbcode`).
- Added Nexus Mods and Thunderstore badges to bilingual README headers.

### Fixed
- Fixed Thunderstore package layout to place plugin DLLs at the archive root (matching `r2modman` / `Cogfly` Silksong conventions) and added the community `ai-generated` category tag.

## [2.2.0] - 2026-12-13

### Added
- Native `tk2dSprite` Hornet compass icon, death cocoon (`Shade_Pin`) with hover info card, active `QuestMapMarker` pins, native `MapPin` POIs, and player-placed custom markers (`placedMarkers`).
- Off-screen directional edge arrows on the full map for active quests, death cocoon, and custom waypoints.
- Smooth `0.22s` cross-fade transition when zooming back out to vanilla `Wide Map`.
- Full controller hotkey parity across full-map navigation, toggles, teleportation, and waypoints.
- Decoupled `Map UI Language` and `F1 Menu Language` settings (`Auto / English / Chinese`) plus live background rebuild progress bar.
- Centralized `Interop/GameReflection.cs` registry with startup binding health diagnostics (`39/39` bindings verified).
- Automatic one-time migration from legacy `local.silksong.collectiblemap.cfg` to `io.github.ghideinm.silksong.collectiblemap.cfg`.
- Public NuGet compile references (`Silksong.GameLibs`, `BepInEx.Core`, `BepInEx.PluginInfoProps`, `UnityEngine.Modules`), `PackageRelease` ZIP target, xUnit test suite (35 tests), GitHub Actions CI/CD workflows, MIT `LICENSE`, and bilingual `README.md` / `README.en.md`.

### Changed
- Preserved vanilla `Wide Map` overview when zoomed out and eliminated the 1-frame vanilla map flash on `ZoomIn` / `AutoZoomIn`.
- Decluttered full-map HUD and removed the redundant bottom-left 5-icon counter strip.
- Unified plugin version and metadata into `Directory.Build.props` (`MyPluginInfo` single source of truth), standardized plugin GUID to `io.github.ghideinm.silksong.collectiblemap`, organized source tree into domain subdirectories, and tightened static analysis (`NoWarn` reduced from 31 rules to 2; dead-code rules `IDE0051`/`IDE0052` enforced).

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
