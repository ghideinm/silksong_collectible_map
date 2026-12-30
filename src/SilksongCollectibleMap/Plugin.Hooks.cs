using System;
using System.Collections.Generic;
using System.Reflection;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private readonly List<Component> _cachedVanillaMapRoots = new List<Component>(12);
        private bool _vanillaRootsCollected;
        private GameObject _elevatedMarkerCursorGo;
        private Vector3 _savedMarkerCursorLocalPos;
        private readonly List<(Renderer Renderer, string SortingLayerName, int SortingOrder)> _savedMarkerCursorRenderers =
            new List<(Renderer, string, int)>(4);

        private static readonly FieldInfo InvIsZoomedField = GameReflection.InvIsZoomed;
        private static readonly FieldInfo InvKeyParentField = GameReflection.InvKeyParent;
        private static readonly FieldInfo InvKeyPromptField = GameReflection.InvKeyPrompt;
        private static readonly FieldInfo InvPanArrowUpField = GameReflection.InvPanArrowUp;
        private static readonly FieldInfo InvPanArrowDownField = GameReflection.InvPanArrowDown;
        private static readonly FieldInfo InvPanArrowLeftField = GameReflection.InvPanArrowLeft;
        private static readonly FieldInfo InvPanArrowRightField = GameReflection.InvPanArrowRight;

        private void PatchGameMapHooks()
        {
            try
            {
                if (GameReflection.GameMapTryOpenQuick != null)
                {
                    _harmony.Patch(
                        GameReflection.GameMapTryOpenQuick,
                        prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_PrepareQuickMap)),
                        postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_TryOpenQuickMap)));
                }

                if (GameReflection.GameMapCloseQuick != null)
                    _harmony.Patch(GameReflection.GameMapCloseQuick, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_CloseQuickMap)));

                if (GameReflection.InvOnPaneStart != null)
                    _harmony.Patch(GameReflection.InvOnPaneStart, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_InvMapStart)));

                if (GameReflection.InvOnDisable != null)
                    _harmony.Patch(GameReflection.InvOnDisable, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_InvMapDisable)));

                // Hook vanilla ZoomIn / AutoZoomIn / ZoomOut (Prefix pre-arms suppression to prevent 1-frame vanilla flash!)
                if (GameReflection.InvZoomIn != null)
                {
                    _harmony.Patch(
                        GameReflection.InvZoomIn,
                        prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_PrepareZoomIn)),
                        postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_ZoomIn)));
                }

                if (GameReflection.InvAutoZoomIn != null)
                {
                    _harmony.Patch(
                        GameReflection.InvAutoZoomIn,
                        prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_PrepareZoomIn)),
                        postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_AutoZoomIn)));
                }

                if (GameReflection.InvZoomOut != null)
                    _harmony.Patch(GameReflection.InvZoomOut, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_ZoomOut)));

                if (GameReflection.InvSetMarkerZoom != null)
                    _harmony.Patch(GameReflection.InvSetMarkerZoom, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_SkipVanillaMarkerZoom)));

                // Block directional nav ONLY when zoomed into our real-terrain map (WideMap overview keeps full vanilla navigation!)
                if (GameReflection.InvMoveSelection != null)
                    _harmony.Patch(GameReflection.InvMoveSelection, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                if (GameReflection.InvMoveSelectionPage != null)
                    _harmony.Patch(GameReflection.InvMoveSelectionPage, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                if (GameReflection.InvSuperButtonSelected != null)
                    _harmony.Patch(GameReflection.InvSuperButtonSelected, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                if (GameReflection.InvItemSubmitButtonSelected != null)
                    _harmony.Patch(GameReflection.InvItemSubmitButtonSelected, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapSubmit)));

                if (GameReflection.InvItemExtraButtonSelected != null)
                    _harmony.Patch(GameReflection.InvItemExtraButtonSelected, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapButton)));

                // Reuse vanilla MapMarkerMenu UI natively on top of our real-terrain map!
                if (GameReflection.MapMarkerMenuOpen != null)
                {
                    _harmony.Patch(
                        GameReflection.MapMarkerMenuOpen,
                        prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_MapMarkerMenuOpen)),
                        postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_MapMarkerMenuOpen)));
                }

                if (GameReflection.MapMarkerMenuClose != null)
                    _harmony.Patch(GameReflection.MapMarkerMenuClose, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_MapMarkerMenuClose)));

                if (GameReflection.MapMarkerMenuPanMap != null)
                    _harmony.Patch(GameReflection.MapMarkerMenuPanMap, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_MapMarkerMenuPanMap)));

                if (GameReflection.MapMarkerMenuPlaceMarker != null)
                    _harmony.Patch(GameReflection.MapMarkerMenuPlaceMarker, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_MapMarkerMenuPlaceMarker)));

                if (GameReflection.MapMarkerMenuRemoveMarker != null)
                    _harmony.Patch(GameReflection.MapMarkerMenuRemoveMarker, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_MapMarkerMenuRemoveMarker)));

                if (GameReflection.PaneListOnOpening != null)
                    _harmony.Patch(GameReflection.PaneListOnOpening, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_OpeningInventory)));

                if (GameReflection.PaneListOnClosing != null)
                    _harmony.Patch(GameReflection.PaneListOnClosing, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_ClosingInventory)));

                // Lightweight instant-refresh hooks for instant collectible checkmark & dynamic barrier updates (#14/#15)
                var instantRefreshPostfix = new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_InstantStateRefresh));
                if (GameReflection.RosaryCacheHit != null)
                    _harmony.Patch(GameReflection.RosaryCacheHit, postfix: instantRefreshPostfix);
                if (GameReflection.CurrencyObjDoCollect != null)
                    _harmony.Patch(GameReflection.CurrencyObjDoCollect, postfix: instantRefreshPostfix);
                if (GameReflection.CollectablePickupDoAction != null)
                    _harmony.Patch(GameReflection.CollectablePickupDoAction, postfix: instantRefreshPostfix);
                if (GameReflection.BreakableHolderHit != null)
                    _harmony.Patch(GameReflection.BreakableHolderHit, postfix: instantRefreshPostfix);
                if (GameReflection.BreakableBreak != null)
                    _harmony.Patch(GameReflection.BreakableBreak, postfix: instantRefreshPostfix);
                if (GameReflection.BreakableBreakSelf != null)
                    _harmony.Patch(GameReflection.BreakableBreakSelf, postfix: instantRefreshPostfix);

                // Prevent vanilla InputHandler from re-locking/hiding the OS cursor every frame while Real-Terrain Full Map is active (#18/#21)
                var setLockState = typeof(Cursor).GetProperty(nameof(Cursor.lockState), BindingFlags.Static | BindingFlags.Public)?.GetSetMethod();
                if (setLockState != null)
                    _harmony.Patch(setLockState, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_CursorSetLockState)));

                var setVisible = typeof(Cursor).GetProperty(nameof(Cursor.visible), BindingFlags.Static | BindingFlags.Public)?.GetSetMethod();
                if (setVisible != null)
                    _harmony.Patch(setVisible, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_CursorSetVisible)));

                // Isolate vanilla map/inventory/marker UI input while BepInEx ConfigurationManager (F1) is open
                // so typing in F1 search/fields (e.g. 'a' -> Cancel/ZoomOut, 'q'/'e' -> Pane switch, 'm'/'i'/'Esc') never leaks underneath
                var blockWhenF1Prefix = new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockWhenF1Open));
                if (GameReflection.PaneInputUpdate != null)
                    _harmony.Patch(GameReflection.PaneInputUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.MapMarkerMenuUpdate != null)
                    _harmony.Patch(GameReflection.MapMarkerMenuUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.PlatformGetMenuAction != null)
                    _harmony.Patch(GameReflection.PlatformGetMenuAction, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockMenuActionWhenF1Open)));
                if (GameReflection.InputHandlerGetSticksInput != null)
                    _harmony.Patch(GameReflection.InputHandlerGetSticksInput, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockSticksInputWhenF1Open)));
                if (GameReflection.ListenForInventoryShortcutOnUpdate != null)
                    _harmony.Patch(GameReflection.ListenForInventoryShortcutOnUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.ListenForInventoryOnUpdate != null)
                    _harmony.Patch(GameReflection.ListenForInventoryOnUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.ListenForPaneLeftOnUpdate != null)
                    _harmony.Patch(GameReflection.ListenForPaneLeftOnUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.ListenForPaneRightOnUpdate != null)
                    _harmony.Patch(GameReflection.ListenForPaneRightOnUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.ListenForQuickMapOnUpdate != null)
                    _harmony.Patch(GameReflection.ListenForQuickMapOnUpdate, prefix: blockWhenF1Prefix);
                if (GameReflection.ListenForQuickMapV2OnUpdate != null)
                    _harmony.Patch(GameReflection.ListenForQuickMapV2OnUpdate, prefix: blockWhenF1Prefix);
            }
            catch (Exception ex)
            {
                Logger.LogError($"[真实地形地图] Harmony Hook 挂载异常: {ex}");
            }
        }

        private static void Postfix_InstantStateRefresh()
        {
            Instance?.RequestImmediateStateRefresh();
        }

        private static void Prefix_CursorSetLockState(ref CursorLockMode value)
        {
            if (Instance != null
                && !Instance._restoringCursorState
                && value != CursorLockMode.None
                && Instance.IsShowingFullRealMap()
                && !Instance.IsVanillaMarkerMenuActive()
                && !MapLocale.IsConfigManagerOpen())
            {
                value = CursorLockMode.None;
            }
        }

        private static void Prefix_CursorSetVisible(ref bool value)
        {
            if (Instance != null
                && !Instance._restoringCursorState
                && Instance.IsShowingFullRealMap()
                && !Instance.IsVanillaMarkerMenuActive()
                && !MapLocale.IsConfigManagerOpen())
            {
                value = Instance._usingMouseCursor;
            }
        }

        private bool IsVanillaMapZoomedIn()
        {
            if (_activeInvMgr == null) return false;
            if (InvIsZoomedField != null && InvIsZoomedField.GetValue(_activeInvMgr) is bool z)
                return z;
            return true;
        }

        private static bool IsF1ConfigOpen() =>
            Instance != null && MapLocale.IsConfigManagerOpen();

        private static bool Prefix_BlockWhenF1Open() => !IsF1ConfigOpen();

        private static bool Prefix_BlockMenuActionWhenF1Open(ref Platform.MenuActions __result)
        {
            if (IsF1ConfigOpen())
            {
                __result = Platform.MenuActions.None;
                return false;
            }
            return true;
        }

        private static bool Prefix_BlockSticksInputWhenF1Open(ref bool isRightStick, ref Vector2 __result)
        {
            if (IsF1ConfigOpen())
            {
                isRightStick = false;
                __result = Vector2.zero;
                return false;
            }
            return true;
        }

        private static bool Prefix_BlockInvMapNav(ref bool __result)
        {
            if (Instance != null && (Instance.IsShowingFullRealMap() || IsF1ConfigOpen()))
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static bool Prefix_BlockInvMapSubmit(InventoryItemManager __instance, ref bool __result)
        {
            if (IsF1ConfigOpen())
            {
                __result = true;
                return false;
            }
            if (Instance != null
                && __instance is InventoryMapManager
                && Instance.IsShowingFullRealMap()
                && !Instance.IsVanillaMarkerMenuActive()
                && !Instance._allowVanillaMarkerMenuOpenBypass)
            {
                // Defer Submit handling to Plugin.FullMap's unified Confirm state machine
                // (Short press on pin = Teleport / Unlock; Short press on empty = MapMarkerMenu; Hold = Radial Fog Cycle)
                __result = true;
                return false;
            }
            return true;
        }

        private static bool Prefix_BlockInvMapButton(InventoryItemManager __instance, ref bool __result)
        {
            if (IsF1ConfigOpen() || (Instance != null && __instance is InventoryMapManager && Instance.IsShowingFullRealMap()))
            {
                __result = true;
                return false;
            }
            return true;
        }

        internal bool IsVanillaMarkerMenuActive()
        {
            if (_activeInvMgr == null) return false;
            if (GameReflection.InvMapMarkerMenu?.GetValue(_activeInvMgr) is MapMarkerMenu mm && mm != null)
            {
                if (GameReflection.MapMarkerMenuInPlacement?.GetValue(mm) is bool inPlace && inPlace)
                    return true;
            }
            return false;
        }

        private static bool Prefix_SkipVanillaMarkerZoom()
        {
            return Instance == null || !Instance.IsShowingFullRealMap();
        }

        private static bool Prefix_MapMarkerMenuOpen(MapMarkerMenu __instance)
        {
            if (IsF1ConfigOpen())
                return false;
            if (Instance != null && Instance.IsShowingFullRealMap())
            {
                if (Instance._allowVanillaMarkerMenuOpenBypass)
                    return true;

                // While in Real-Terrain Full Map, short Confirm on empty space opens MapMarkerMenu via TryOpenVanillaMarkerMenuFromShortConfirm;
                // block raw press-down openings so holding Confirm (A/Z) can cleanly charge radial Fog Cycle and tapping pins can teleport/unlock.
                Instance.ForceExitVanillaMarkerSubmenu(__instance);
                return false;
            }
            return true;
        }

        private static void Postfix_MapMarkerMenuOpen(MapMarkerMenu __instance)
        {
            if (IsF1ConfigOpen() || Instance == null || !Instance.IsShowingFullRealMap() || !Instance.IsVanillaMarkerMenuActive() || __instance == null) return;
            // Elevate vanilla's white diamond placementCursor above _fullCanvas and center it on _fullViewport (#24)
            Instance._usingMouseCursor = false;
            Instance.AlignAndElevateVanillaMarkerCursor(__instance);
            Instance.SyncVanillaMarkerHoverState(__instance);
        }

        private static void Postfix_MapMarkerMenuClose()
        {
            Instance?.RestoreVanillaMarkerCursorState();
        }

        private void AlignAndElevateVanillaMarkerCursor(MapMarkerMenu menu)
        {
            if (menu == null) return;
            if (GameReflection.MapMarkerMenuPlacementCursor?.GetValue(menu) is not GameObject pc || pc == null)
                return;

            if (_elevatedMarkerCursorGo != pc)
            {
                RestoreVanillaMarkerCursorState();
                _elevatedMarkerCursorGo = pc;
                _savedMarkerCursorLocalPos = (GameReflection.MapMarkerMenuPlacementCursorOrigin?.GetValue(menu) is Vector3 orig)
                    ? orig
                    : pc.transform.localPosition;
                _savedMarkerCursorRenderers.Clear();
                foreach (var r in pc.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    _savedMarkerCursorRenderers.Add((r, r.sortingLayerName, r.sortingOrder));
                }
            }

            // Strictly above _fullCanvas (Inventory / 50) and strictly below _overlayCanvas (Inventory / 150)
            for (int i = 0; i < _savedMarkerCursorRenderers.Count; i++)
            {
                var r = _savedMarkerCursorRenderers[i].Renderer;
                if (r == null) continue;
                r.sortingLayerName = "Inventory";
                r.sortingOrder = 120;
            }

            RectTransform vpRect = _nativeCanvas?.FullViewportRect;
            if (vpRect == null) return;

            // Align visual center of the diamond cursor to the exact world center of FullViewportRect (where (_camX, _camY) drops markers)
            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < _savedMarkerCursorRenderers.Count; i++)
            {
                var r = _savedMarkerCursorRenderers[i].Renderer;
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r.bounds.size.sqrMagnitude < 1e-6f) continue;
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            Vector3 target = vpRect.position;
            Vector3 curPos = pc.transform.position;
            float offsetX = hasBounds ? (combined.center.x - curPos.x) : 0f;
            float offsetY = hasBounds ? (combined.center.y - curPos.y) : 0f;
            pc.transform.position = new Vector3(target.x - offsetX, target.y - offsetY, target.z - 1.5f);
        }

        private void RestoreVanillaMarkerCursorState()
        {
            if (_elevatedMarkerCursorGo == null && _savedMarkerCursorRenderers.Count == 0)
                return;

            for (int i = 0; i < _savedMarkerCursorRenderers.Count; i++)
            {
                var entry = _savedMarkerCursorRenderers[i];
                if (entry.Renderer == null) continue;
                entry.Renderer.sortingLayerName = entry.SortingLayerName;
                entry.Renderer.sortingOrder = entry.SortingOrder;
            }
            _savedMarkerCursorRenderers.Clear();

            if (_elevatedMarkerCursorGo != null)
            {
                _elevatedMarkerCursorGo.transform.localPosition = _savedMarkerCursorLocalPos;
                _elevatedMarkerCursorGo = null;
            }
        }

        private static bool Prefix_MapMarkerMenuPanMap(ref bool __result)
        {
            if (IsF1ConfigOpen() || (Instance != null && Instance.IsShowingFullRealMap()))
            {
                // Pause panning while F1 is open, or let our real-terrain camera handle smooth panning while keeping vanilla's diamond reticle centered
                __result = false;
                return false;
            }
            return true;
        }

        private static bool Prefix_MapMarkerMenuPlaceMarker(MapMarkerMenu __instance)
        {
            if (IsF1ConfigOpen())
                return false;
            if (Instance != null && Instance.IsShowingFullRealMap())
            {
                Instance.HandleVanillaMarkerPlaceOrRemove(__instance, forceRemove: false);
                return false;
            }
            return true;
        }

        private static bool Prefix_MapMarkerMenuRemoveMarker(MapMarkerMenu __instance)
        {
            if (IsF1ConfigOpen())
                return false;
            if (Instance != null && Instance.IsShowingFullRealMap())
            {
                Instance.HandleVanillaMarkerPlaceOrRemove(__instance, forceRemove: true);
                return false;
            }
            return true;
        }

        internal void SyncVanillaMarkerHoverState(MapMarkerMenu menu)
        {
            if (menu == null) return;
            try
            {
                bool hoveringMarker = _hasHoveredPin && _hoveredPin.IsPlayerMarker;
                if (hoveringMarker)
                    GameReflection.MapMarkerMenuIsColliding?.Invoke(menu, null);
                else
                    GameReflection.MapMarkerMenuIsNotColliding?.Invoke(menu, null);
            }
            catch (Exception ex)
            {
                Logger?.LogDebug($"[真实地形地图] 同步原版图钉悬停状态异常: {ex.Message}");
            }
        }

        private void HandleVanillaMarkerPlaceOrRemove(MapMarkerMenu menu, bool forceRemove)
        {
            if (menu == null) return;
            var pd = PlayerData.instance;
            GameMap gm = (_activeInvMgr != null ? InvGameMapField?.GetValue(_activeInvMgr) as GameMap : null)
                ?? (GameManager.instance != null && GameManager.instance.gameMap != null
                    ? GameManager.instance.gameMap.GetComponent<GameMap>()
                    : null);
            if (pd == null || gm == null) return;

            var audio = GameReflection.MapMarkerMenuAudioSource?.GetValue(menu) as AudioSource;

            if (forceRemove || (_hasHoveredPin && _hoveredPin.IsPlayerMarker))
            {
                if (_hasHoveredPin && _hoveredPin.IsPlayerMarker
                    && _tracker.TryRemoveNativeMarker(gm, pd, _hoveredPin.MarkerColorIndex, _hoveredPin.MarkerListIndex))
                {
                    Logger?.LogInfo($"[真实地形地图] 原版图钉移除成功: color={_hoveredPin.MarkerColorIndex}, idx={_hoveredPin.MarkerListIndex}");
                    if (audio != null && GameReflection.MapMarkerMenuRemoveClip?.GetValue(menu) is AudioClip rc && rc != null)
                        audio.PlayOneShot(rc);
                    GameReflection.MapMarkerMenuUpdateAmounts?.Invoke(menu, null);
                    RefreshGameStateNow();
                    GameReflection.MapMarkerMenuIsNotColliding?.Invoke(menu, null);
                }
                else
                {
                    Logger?.LogInfo($"[真实地形地图] 原版图钉移除未命中: forceRemove={forceRemove}, hasHoveredPin={_hasHoveredPin}, isPlayerMarker={_hoveredPin.IsPlayerMarker}");
                }
                return;
            }

            int colorIdx = GameReflection.MapMarkerMenuSelectedIndex?.GetValue(menu) is int idx ? idx : 0;
            if (_hoveredRoom != null && _tracker.TryPlaceNativeMarker(gm, pd, colorIdx, _hoveredRoom, _hoveredWorldMx, _hoveredWorldMy, out int spareLeft))
            {
                Logger?.LogInfo($"[真实地形地图] 原版图钉放置成功: color={colorIdx}, room={_hoveredRoom.RawScene}, spare={spareLeft}");
                if (audio != null && GameReflection.MapMarkerMenuPlaceClip?.GetValue(menu) is AudioClip pc && pc != null)
                    audio.PlayOneShot(pc);
                GameReflection.MapMarkerMenuUpdateAmounts?.Invoke(menu, null);
                RefreshGameStateNow();
                GameReflection.MapMarkerMenuIsColliding?.Invoke(menu, null);
            }
            else
            {
                Logger?.LogInfo($"[真实地形地图] 原版图钉放置跳过: color={colorIdx}, hoveredRoom={_hoveredRoom?.RawScene ?? "null"}");
            }
        }

        private void ForceExitVanillaMarkerSubmenu(MapMarkerMenu menu)
        {
            try
            {
                if (menu != null && GameReflection.MapMarkerMenuInPlacement?.GetValue(menu) is bool inPlace && inPlace)
                    GameReflection.MapMarkerMenuClose?.Invoke(menu, null);

                if (_activeInvMgr != null && GameReflection.InvControlFsm?.GetValue(_activeInvMgr) is PlayMakerFSM fsm && fsm != null)
                {
                    string state = fsm.ActiveStateName ?? "";
                    if (state.Contains("Marker", StringComparison.OrdinalIgnoreCase))
                        fsm.SendEvent("MARKER MENU CLOSED");
                }
            }
            catch (Exception ex)
            {
                Logger?.LogDebug($"[真实地形地图] 退出原版图钉子菜单异常: {ex.Message}");
            }
        }

        private static void Postfix_OpeningInventory()
        {
            if (Instance != null) Instance._anyInventoryOpen = true;
        }

        private static void Postfix_ClosingInventory()
        {
            if (Instance != null) Instance._anyInventoryOpen = false;
        }

        private static bool Prefix_PrepareQuickMap(GameMap __instance, ref string displayName, ref bool __result)
        {
            if (IsF1ConfigOpen())
            {
                displayName = null;
                __result = false;
                return false;
            }
            Instance?.OnBeforeQuickMapOpen(__instance);
            return true;
        }

        private static void Postfix_TryOpenQuickMap(GameMap __instance, bool __result)
        {
            if (__result && Instance != null)
                Instance.OnQuickMapOpened(__instance);
            else if (!__result && Instance != null && !Instance._quickMapOpen)
                Instance.RestoreVanillaQuickRenderers();
        }

        private static void Postfix_CloseQuickMap()
        {
            Instance?.OnQuickMapClosed();
        }

        private static void Postfix_InvMapStart(InventoryMapManager __instance)
        {
            Instance?.OnFullMapOpened(__instance);
        }

        private static void Postfix_InvMapDisable(InventoryMapManager __instance)
        {
            Instance?.OnFullMapClosed(__instance);
        }

        private static void Prefix_PrepareZoomIn(InventoryMapManager __instance)
        {
            Instance?.OnBeforeVanillaMapZoomIn(__instance);
        }

        private static void Postfix_ZoomIn(InventoryMapManager __instance, MapZone mapZone)
        {
            Instance?.OnVanillaMapZoomedIn(__instance, mapZone);
        }

        private static void Postfix_AutoZoomIn(InventoryMapManager __instance)
        {
            if (Instance != null)
            {
                MapZone z = MapZone.NONE;
                try { z = __instance.GetCurrentMapZone(); }
                catch { }
                Instance.OnVanillaMapZoomedIn(__instance, z);
            }
        }

        private static void Postfix_ZoomOut(InventoryMapManager __instance)
        {
            Instance?.OnVanillaMapZoomedOut(__instance);
        }

        private void OnFullMapOpened(InventoryMapManager mgr)
        {
            _activeInvMgr = mgr;
            _fullMapOpen = true;
            _quickMapOpen = false;
            _mapOpenedTime = Time.unscaledTime;

            if (IsEffectiveUseVanillaFullMap())
            {
                _zoomOutFadeEndTime = 0f;
                _fullLayerFadeInStartTime = -10f;
                _fullLayerFadeOutStartTime = -10f;
                _dragging = false;
                _usingMouseCursor = false;
                _mouseInit = false;
                RestoreFullMapCursorState();
                _nativeCanvas?.HideAll();
                if (_hiddenMapCamera != null || _hiddenFullMapRenderers.Count > 0 || _hiddenFullMapBehaviours.Count > 0)
                    RestoreVanillaInvCamera();
                EnsureGameMapMarkersRenderersEnabled(ResolveActiveGameMap());
                return;
            }

            _zoomInSuppressUntil = Time.unscaledTime + 0.65f;
            _zoomOutFadeEndTime = 0f;
            _fullLayerFadeInStartTime = -10f;
            _fullLayerFadeOutStartTime = -10f;
            _dragging = false;
            _usingMouseCursor = false;
            _mouseInit = false;
            _nextRefreshTime = 0f;
            _invBordersScanned = false;
            _cachedInvBorders.Clear();
            _vanillaRootsCollected = false;
            _cachedVanillaMapRoots.Clear();
            _nativeCanvas?.ResetFadeGroupCache();

            string openCtx = ResolveCurrentCameraContextKey(ResolveActiveGameMap(), out bool openOnIsland);
            if (MapOverrideRules.ShouldCenterCameraOnMapOpen(_rememberMapCamera.Value, _hasSavedCamera, openOnIsland, openCtx, _savedCameraContextKey))
                CenterCameraOnHero(keepZoom: false, defaultZoom: 1.5f);
            // Close vanilla MapMarkerMenu ONLY if it was genuinely left open in placement mode
            if (GameReflection.InvMapMarkerMenu?.GetValue(mgr) is MapMarkerMenu mm && mm != null
                && GameReflection.MapMarkerMenuInPlacement?.GetValue(mm) is bool inPlace && inPlace)
            {
                ForceExitVanillaMarkerSubmenu(mm);
            }

            // Safety net: if opening onto WideMap after a teleport interrupted ZoomOutRoutine, ensure WideMap fadeGroup is visible.
            if (!IsVanillaMapZoomedIn() && InvWideMapField?.GetValue(mgr) is InventoryWideMap wm && wm != null)
            {
                if (!wm.gameObject.activeSelf) wm.gameObject.SetActive(true);
                if (GameReflection.WideMapFadeGroup?.GetValue(wm) is TeamCherry.NestedFadeGroup.NestedFadeGroupBase wfg && wfg != null && wfg.AlphaSelf < 0.05f)
                    wfg.AlphaSelf = 1f;
            }
            else if (IsShowingFullRealMap() && InvGameMapField?.GetValue(mgr) is Component gmComp && gmComp != null)
            {
                HideActiveSubtree(gmComp);
            }

            RefreshGameStateNow();
            SyncVanillaSuppression();
        }

        private void OnBeforeVanillaMapZoomIn(InventoryMapManager mgr)
        {
            _fullLayerFadeInStartTime = -10f;
            _fullLayerFadeOutStartTime = -10f;
            if (!MapOverrideRules.ShouldInterceptFullMapLifecycle(IsEffectiveUseVanillaFullMap(), _assets != null && _assets.IsLoaded))
                return;
            _activeInvMgr = mgr;
            _fullMapOpen = true;
            _zoomInSuppressUntil = Time.unscaledTime + 0.65f;
            _zoomOutFadeEndTime = 0f;
            _vanillaRootsCollected = false;
            _cachedVanillaMapRoots.Clear();

            // Immediately silence mapCamera, GameMap & Game Map Quads BEFORE ZoomIn / ZoomInRoutine renders frame 0!
            // NOTE: Do NOT zero sceneMapFade.AlphaSelf here because NativeMapCanvas reads sceneMapFade.AlphaSelf to drive its own smooth fade-in!
            var cam = InvMapCameraField?.GetValue(mgr) as Camera;
            if (cam != null && cam.enabled)
            {
                _hiddenMapCamera = cam;
                cam.enabled = false;
            }
            if (InvGameMapField?.GetValue(mgr) is Component gmComp && gmComp != null)
                HideActiveSubtree(gmComp);
            var hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            var quads = hudCam != null ? hudCam.transform.Find("In-game/Game Map Quads") : null;
            if (quads != null) HideActiveSubtree(quads);
        }

        private void OnVanillaMapZoomedIn(InventoryMapManager mgr, MapZone selectedZone)
        {
            _activeInvMgr = mgr;
            _fullMapOpen = true;
            _mapOpenedTime = Time.unscaledTime;
            _fullLayerFadeInStartTime = -10f;
            ResetFullMapGestureState();

            _zoomOutHoldAccum = 0f;
            _zoomOutWheelTicks = 0;
            _requireZoomOutRelease = false;
            _zoomInHoldAccum = 0f;
            _zoomInWheelTicks = 0;
            _requireZoomInRelease = false;
            _dualStickPinchAccum = 0f;
            _dualStickSpreadAccum = 0f;
            _requireDualStickRelease = false;

            if (IsEffectiveUseVanillaFullMap())
            {
                if (_hiddenMapCamera != null || _hiddenFullMapRenderers.Count > 0 || _hiddenFullMapBehaviours.Count > 0)
                    RestoreVanillaInvCamera();
                EnsureGameMapMarkersRenderersEnabled(ResolveActiveGameMap());
                return;
            }

            _zoomInSuppressUntil = Time.unscaledTime + 0.65f;
            _zoomOutFadeEndTime = 0f;
            _dragging = false;
            _usingMouseCursor = false;
            _mouseInit = false;
            _vanillaRootsCollected = false;
            _cachedVanillaMapRoots.Clear();
            _nativeCanvas?.ResetFadeGroupCache();

            // Focus camera on the selected zone from WideMap (or Hornet if zooming into Hornet's current zone or any island map!)
            MapZone heroZone = MapZone.NONE;
            try { heroZone = mgr.GetCurrentMapZone(); }
            catch { }

            string zoomCtx = ResolveCurrentCameraContextKey(ResolveActiveGameMap(), out bool zoomOnIsland);
            if (zoomOnIsland || selectedZone == MapZone.NONE || selectedZone == heroZone)
            {
                if (MapOverrideRules.ShouldCenterCameraOnMapOpen(_rememberMapCamera.Value, _hasSavedCamera, zoomOnIsland, zoomCtx, _savedCameraContextKey))
                    CenterCameraOnHero(keepZoom: false, defaultZoom: 1.55f);
            }
            else if (!FocusCameraOnMapZone(selectedZone))
            {
                CenterCameraOnHero(keepZoom: false, defaultZoom: 1.55f);
            }

            // Close vanilla MapMarkerMenu ONLY if it was genuinely left open in placement mode
            if (GameReflection.InvMapMarkerMenu?.GetValue(mgr) is MapMarkerMenu mm && mm != null
                && GameReflection.MapMarkerMenuInPlacement?.GetValue(mm) is bool inPlace && inPlace)
            {
                ForceExitVanillaMarkerSubmenu(mm);
            }

            RefreshGameStateNow();
            SyncVanillaSuppression();
        }

        private void OnVanillaMapZoomedOut(InventoryMapManager mgr)
        {
            bool wasVanilla = IsEffectiveUseVanillaFullMap();
            _fullLayerFadeInStartTime = -10f;
            _fullLayerFadeOutStartTime = -10f;
            RestoreVanillaMarkerCursorState();
            ResetFullMapGestureState();
            if (wasVanilla)
                return;
            if (_activeInvMgr == mgr || mgr == null)
            {
                _dragging = false;
                if (_assets != null && _assets.IsLoaded)
                {
                    // Restore vanilla WideMap immediately so it fades in cleanly beneath our smooth 0.22s real-terrain fade-out!
                    RestoreWideMapVisualsOnly();
                    _zoomOutFadeEndTime = Time.unscaledTime + ZoomOutFadeDuration;
                }
                else
                {
                    _zoomOutFadeEndTime = 0f;
                    RestoreVanillaInvCamera();
                    _nativeCanvas?.HideAll();
                }
            }
        }

        private void RestoreWideMapVisualsOnly()
        {
            if (_activeInvMgr == null) return;
            var wideRoots = new List<Transform>(4);
            if (InvWideMapField?.GetValue(_activeInvMgr) is Component wm && wm != null) wideRoots.Add(wm.transform);
            if (InvWideMapParentField?.GetValue(_activeInvMgr) is Component wmp && wmp != null) wideRoots.Add(wmp.transform);
            foreach (var iwm in UnityEngine.Object.FindObjectsByType<InventoryWideMap>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (iwm != null) wideRoots.Add(iwm.transform);

            bool IsUnderWideMap(Transform t)
            {
                if (t == null) return false;
                for (int i = 0; i < wideRoots.Count; i++)
                    if (t == wideRoots[i] || t.IsChildOf(wideRoots[i])) return true;
                return false;
            }

            var toRemoveR = new List<Renderer>();
            foreach (var r in _hiddenFullMapRenderers)
            {
                if (r == null || IsUnderWideMap(r.transform))
                {
                    if (r != null) r.enabled = true;
                    toRemoveR.Add(r);
                }
            }
            for (int i = 0; i < toRemoveR.Count; i++) _hiddenFullMapRenderers.Remove(toRemoveR[i]);

            var toRemoveB = new List<Behaviour>();
            foreach (var b in _hiddenFullMapBehaviours)
            {
                if (b == null || IsUnderWideMap(b.transform))
                {
                    if (b != null) b.enabled = true;
                    toRemoveB.Add(b);
                }
            }
            for (int i = 0; i < toRemoveB.Count; i++) _hiddenFullMapBehaviours.Remove(toRemoveB[i]);
        }

        private bool FocusCameraOnMapZone(MapZone zone)
        {
            if (_assets == null || !_assets.IsLoaded || _assets.Index?.Zones == null) return false;
            string zStr = zone.ToString().Replace("_", " ");
            var zones = _assets.Index.Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                string en = (zones[i].En ?? "").Replace("'", "").Replace("The ", "").Trim();
                if (!string.IsNullOrEmpty(en) &&
                    (zStr.Contains(en, StringComparison.OrdinalIgnoreCase) || en.Contains(zStr, StringComparison.OrdinalIgnoreCase)))
                {
                    _camX = zones[i].Mx;
                    _camY = zones[i].My;
                    _zoom = 1.15f;
                    _hasSavedCamera = true;
                    _savedCameraContextKey = "main";
                    return true;
                }
            }
            return false;
        }

        private GameMap ResolveActiveGameMap() =>
            (_activeInvMgr != null ? InvGameMapField?.GetValue(_activeInvMgr) as GameMap : null)
            ?? (GameManager.instance != null && GameManager.instance.gameMap != null
                ? GameManager.instance.gameMap.GetComponent<GameMap>()
                : null);

        private void OnFullMapClosed(InventoryMapManager mgr)
        {
            if (_activeInvMgr == mgr || mgr == null)
            {
                bool wasVanilla = IsEffectiveUseVanillaFullMap();
                _fullMapOpen = false;
                _zoomOutFadeEndTime = 0f;
                _fullLayerFadeInStartTime = -10f;
                _fullLayerFadeOutStartTime = -10f;
                _dragging = false;
                RestoreVanillaMarkerCursorState();
                ResetFullMapGestureState();
                RestoreFullMapCursorState();
                _vanillaRootsCollected = false;
                _cachedVanillaMapRoots.Clear();
                if (!wasVanilla)
                    _nativeCanvas?.HideAll();
                if (_hiddenMapCamera != null || _hiddenFullMapRenderers.Count > 0 || _hiddenFullMapBehaviours.Count > 0)
                    RestoreVanillaInvCamera();
            }
        }

        private void OnBeforeQuickMapOpen(GameMap gm)
        {
            if (!MapOverrideRules.ShouldInterceptQuickMapLifecycle(IsEffectiveUseVanillaQuickMap(), _assets != null && _assets.IsLoaded) || gm == null)
                return;
            SuppressQuickMapRenderers(gm);
        }

        private void OnQuickMapOpened(GameMap gm)
        {
            _activeQuickGameMap = gm;
            _quickMapOpen = true;
            _mapOpenedTime = Time.unscaledTime;

            if (IsEffectiveUseVanillaQuickMap())
            {
                if (_hiddenQuickRenderers.Count > 0)
                    RestoreVanillaQuickRenderers();
                EnsureGameMapMarkersRenderersEnabled(gm);
                return;
            }

            _quickMapSuppressUntil = Time.unscaledTime + 0.55f;
            _nextRefreshTime = 0f;

            RefreshGameStateNow();
            SyncVanillaSuppression();
        }

        private void EnsureGameMapMarkersRenderersEnabled(GameMap gm)
        {
            if (gm == null || GameReflection.GameMapSpawnedMarkers == null) return;
            try
            {
                if (GameReflection.GameMapSpawnedMarkers.GetValue(gm) is Array spawned)
                {
                    foreach (object item in spawned)
                    {
                        if (item is GameObject go && go != null)
                        {
                            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                            {
                                if (r != null && !r.enabled)
                                    r.enabled = true;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Ignore if spawnedMapMarkers is unavailable or unexpected shape on future game builds
                LogWarningOnce("恢复原版地图图钉渲染器", ex);
            }
        }

        private void SuppressQuickMapRenderers(GameMap gm)
        {
            if (gm == null) return;
            foreach (var r in gm.GetComponentsInChildren<Renderer>(false))
            {
                if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                {
                    r.enabled = false;
                    _hiddenQuickRenderers.Add(r);
                }
            }
            var hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            var quads = hudCam != null ? hudCam.transform.Find("In-game/Game Map Quads") : null;
            if (quads != null)
            {
                foreach (var r in quads.GetComponentsInChildren<Renderer>(false))
                {
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                    {
                        r.enabled = false;
                        _hiddenQuickRenderers.Add(r);
                    }
                }
            }
        }

        private void OnQuickMapClosed()
        {
            bool wasVanilla = IsEffectiveUseVanillaQuickMap();
            _quickMapOpen = false;
            if (!wasVanilla)
                _nativeCanvas?.HideAll();
            if (_hiddenQuickRenderers.Count > 0)
                RestoreVanillaQuickRenderers();
        }

        private void CollectVanillaMapRootsOnce()
        {
            if (_vanillaRootsCollected) return;
            _vanillaRootsCollected = true;
            _cachedVanillaMapRoots.Clear();

            var seen = new HashSet<Transform>();
            void TryAdd(Component c)
            {
                if (c != null && seen.Add(c.transform))
                    _cachedVanillaMapRoots.Add(c);
            }
            void TryAddGo(GameObject go)
            {
                if (go != null && seen.Add(go.transform))
                    _cachedVanillaMapRoots.Add(go.transform);
            }

            if (_activeInvMgr != null)
            {
                TryAdd(InvGameMapField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvWideMapField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvSceneMapField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvGameMapParentField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvWideMapParentField?.GetValue(_activeInvMgr) as Component);

                // Also hide leaking vanilla legend ("长椅"), Key Action ("隐藏图例 None"), and Pan Arrows!
                // Note: keep Confirm Action ("缩小 Esc") visible so the player sees the Zoom Out to WideMap prompt!
                TryAddGo(InvKeyParentField?.GetValue(_activeInvMgr) as GameObject);
                TryAddGo(InvKeyPromptField?.GetValue(_activeInvMgr) as GameObject);
                TryAddGo(InvPanArrowUpField?.GetValue(_activeInvMgr) as GameObject);
                TryAddGo(InvPanArrowDownField?.GetValue(_activeInvMgr) as GameObject);
                TryAddGo(InvPanArrowLeftField?.GetValue(_activeInvMgr) as GameObject);
                TryAddGo(InvPanArrowRightField?.GetValue(_activeInvMgr) as GameObject);
            }

            var gmanMap = GameManager.instance != null && GameManager.instance.gameMap != null
                ? GameManager.instance.gameMap.GetComponent<GameMap>()
                : null;
            TryAdd(gmanMap);

            // Hide Silksong's Game Map Quads (renders the mapCamera RenderTexture onto HudCamera!)
            var hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            if (hudCam != null)
            {
                var quads = hudCam.transform.Find("In-game/Game Map Quads");
                if (quads != null) TryAdd(quads);
            }

            foreach (var wm in UnityEngine.Object.FindObjectsByType<InventoryWideMap>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                TryAdd(wm);
        }

        private void HideActiveSubtree(Component root)
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                {
                    r.enabled = false;
                    _hiddenFullMapRenderers.Add(r);
                }
            }
            foreach (var g in root.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
            {
                if (g != null && g.enabled && g.gameObject.activeInHierarchy)
                {
                    g.enabled = false;
                    _hiddenFullMapBehaviours.Add(g);
                }
            }
            foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(false))
            {
                if (tmp != null && tmp.enabled && tmp.gameObject.activeInHierarchy)
                {
                    tmp.enabled = false;
                    _hiddenFullMapBehaviours.Add(tmp);
                }
            }
        }

        private void SyncVanillaSuppression()
        {
            bool wantFullReal = IsShowingFullRealMap() && !IsCrossFadingInFullRealMap();
            if (wantFullReal && _activeInvMgr != null)
            {
                var cam = InvMapCameraField?.GetValue(_activeInvMgr) as Camera;
                if (cam != null && cam.enabled)
                {
                    _hiddenMapCamera = cam;
                    cam.enabled = false;
                }

                foreach (var r in _hiddenFullMapRenderers)
                    if (r != null && r.enabled) r.enabled = false;
                foreach (var b in _hiddenFullMapBehaviours)
                    if (b != null && b.enabled) b.enabled = false;

                bool inZoomTransition = Time.unscaledTime < _zoomInSuppressUntil;
                if (!_vanillaRootsCollected || _hiddenFullMapRenderers.Count == 0 || inZoomTransition || Time.frameCount % 20 == 0)
                {
                    CollectVanillaMapRootsOnce();
                    for (int i = 0; i < _cachedVanillaMapRoots.Count; i++)
                        HideActiveSubtree(_cachedVanillaMapRoots[i]);
                }
            }
            else if (IsFadingOutFullRealMap())
            {
                // Keep vanilla gameMap & Game Map Quads suppressed during the brief 0.22s ZoomOut cross-fade
                foreach (var r in _hiddenFullMapRenderers)
                    if (r != null && r.enabled) r.enabled = false;
                foreach (var b in _hiddenFullMapBehaviours)
                    if (b != null && b.enabled) b.enabled = false;
            }
            else
            {
                RestoreVanillaInvCamera();
            }

            bool wantQuickReal = IsShowingQuickRealMap();
            if (wantQuickReal && _activeQuickGameMap != null)
            {
                // Hide ALL Renderers (including MeshRenderer for tk2dSprite Compass Icon & TMP Area Names!)
                foreach (var r in _hiddenQuickRenderers)
                    if (r != null && r.enabled) r.enabled = false;

                bool inQuickTransition = Time.unscaledTime < _quickMapSuppressUntil;
                if (_hiddenQuickRenderers.Count == 0 || inQuickTransition || Time.frameCount % 20 == 0)
                {
                    SuppressQuickMapRenderers(_activeQuickGameMap);
                }
            }
            else
            {
                RestoreVanillaQuickRenderers();
            }
        }

        private void RestoreVanillaInvCamera()
        {
            if (_hiddenMapCamera != null)
            {
                _hiddenMapCamera.enabled = true;
                _hiddenMapCamera = null;
            }
            foreach (var r in _hiddenFullMapRenderers)
            {
                if (r != null) r.enabled = true;
            }
            _hiddenFullMapRenderers.Clear();
            foreach (var b in _hiddenFullMapBehaviours)
            {
                if (b != null) b.enabled = true;
            }
            _hiddenFullMapBehaviours.Clear();
        }

        private void RestoreVanillaQuickRenderers()
        {
            foreach (var r in _hiddenQuickRenderers)
            {
                if (r != null) r.enabled = true;
            }
            _hiddenQuickRenderers.Clear();
        }

        private void RestoreVanillaVisuals()
        {
            RestoreVanillaInvCamera();
            RestoreVanillaQuickRenderers();
        }
    }
}
