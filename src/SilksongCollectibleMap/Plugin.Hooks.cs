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

        private static readonly FieldInfo InvIsZoomedField = typeof(InventoryMapManager).GetField("isZoomed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvKeyParentField = typeof(InventoryMapManager).GetField("keyParent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvKeyPromptField = typeof(InventoryMapManager).GetField("keyPrompt", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvPanArrowUpField = typeof(InventoryMapManager).GetField("panArrowUp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvPanArrowDownField = typeof(InventoryMapManager).GetField("panArrowDown", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvPanArrowLeftField = typeof(InventoryMapManager).GetField("panArrowLeft", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvPanArrowRightField = typeof(InventoryMapManager).GetField("panArrowRight", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo InvSceneMapFadeField = typeof(InventoryMapManager).GetField("sceneMapFade", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private void PatchGameMapHooks()
        {
            const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                var tryOpenQuick = typeof(GameMap).GetMethod("TryOpenQuickMap", BF);
                if (tryOpenQuick != null)
                    _harmony.Patch(tryOpenQuick, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_TryOpenQuickMap)));

                var closeQuick = typeof(GameMap).GetMethod("CloseQuickMap", BF);
                if (closeQuick != null)
                    _harmony.Patch(closeQuick, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_CloseQuickMap)));

                var paneStart = typeof(InventoryMapManager).GetMethod("OnPaneStart", BF);
                if (paneStart != null)
                    _harmony.Patch(paneStart, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_InvMapStart)));

                var paneDisable = typeof(InventoryMapManager).GetMethod("OnDisable", BF);
                if (paneDisable != null)
                    _harmony.Patch(paneDisable, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_InvMapDisable)));

                // Hook vanilla ZoomIn / AutoZoomIn / ZoomOut for 3A (Prefix pre-arms suppression to prevent 1-frame vanilla flash!)
                var zoomIn = typeof(InventoryMapManager).GetMethod("ZoomIn", BF, null, new[] { typeof(MapZone), typeof(bool) }, null);
                if (zoomIn != null)
                {
                    _harmony.Patch(
                        zoomIn,
                        prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_PrepareZoomIn)),
                        postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_ZoomIn)));
                }

                var autoZoomIn = typeof(InventoryMapManager).GetMethod("AutoZoomIn", BF);
                if (autoZoomIn != null)
                {
                    _harmony.Patch(
                        autoZoomIn,
                        prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_PrepareZoomIn)),
                        postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_AutoZoomIn)));
                }

                var zoomOut = typeof(InventoryMapManager).GetMethod("ZoomOut", BF);
                if (zoomOut != null)
                    _harmony.Patch(zoomOut, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_ZoomOut)));

                // Block directional nav ONLY when zoomed into our real-terrain map (WideMap overview keeps full vanilla navigation!)
                var moveSel = typeof(InventoryMapManager).GetMethod("MoveSelection", BF);
                if (moveSel != null)
                    _harmony.Patch(moveSel, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                var movePage = typeof(InventoryMapManager).GetMethod("MoveSelectionPage", BF);
                if (movePage != null)
                    _harmony.Patch(movePage, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                var superBtn = typeof(InventoryMapManager).GetMethod("SuperButtonSelected", BF);
                if (superBtn != null)
                    _harmony.Patch(superBtn, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                var openInv = typeof(InventoryPaneList).GetMethod("OnOpeningInventory", BF);
                if (openInv != null)
                    _harmony.Patch(openInv, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_OpeningInventory)));

                var closeInv = typeof(InventoryPaneList).GetMethod("OnClosingInventory", BF);
                if (closeInv != null)
                    _harmony.Patch(closeInv, postfix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Postfix_ClosingInventory)));
            }
            catch (Exception ex)
            {
                Logger.LogError($"[真实地形地图] Harmony Hook 挂载异常: {ex}");
            }
        }

        private bool IsVanillaMapZoomedIn()
        {
            if (_activeInvMgr == null) return false;
            if (InvIsZoomedField != null && InvIsZoomedField.GetValue(_activeInvMgr) is bool z)
                return z;
            return true;
        }

        private static bool Prefix_BlockInvMapNav(ref bool __result)
        {
            if (Instance != null && Instance.IsShowingFullRealMap())
            {
                __result = true;
                return false;
            }
            return true;
        }

        private static void Postfix_OpeningInventory()
        {
            if (Instance != null) Instance._anyInventoryOpen = true;
        }

        private static void Postfix_ClosingInventory()
        {
            if (Instance != null) Instance._anyInventoryOpen = false;
        }

        private static void Postfix_TryOpenQuickMap(GameMap __instance, bool __result)
        {
            if (__result && Instance != null)
                Instance.OnQuickMapOpened(__instance);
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
            _viewVanillaTemp = false;
            _mapOpenedTime = Time.unscaledTime;
            _zoomInSuppressUntil = Time.unscaledTime + 0.65f;
            _zoomOutFadeEndTime = 0f;
            _dragging = false;
            _mouseInit = false;
            _nextRefreshTime = 0f;
            _invBordersScanned = false;
            _cachedInvBorders.Clear();
            _vanillaRootsCollected = false;
            _cachedVanillaMapRoots.Clear();
            _nativeCanvas?.ResetFadeGroupCache();

            if (!_rememberMapCamera.Value || !_hasSavedCamera)
                CenterCameraOnHero(keepZoom: false, defaultZoom: 1.5f);
            RefreshGameStateNow();
            SyncVanillaSuppression();
        }

        private void OnBeforeVanillaMapZoomIn(InventoryMapManager mgr)
        {
            if (!_enableRealTerrain.Value || _viewVanillaTemp || _assets == null || !_assets.IsLoaded) return;
            _activeInvMgr = mgr;
            _fullMapOpen = true;
            _zoomInSuppressUntil = Time.unscaledTime + 0.65f;
            _zoomOutFadeEndTime = 0f;
            _vanillaRootsCollected = false;
            _cachedVanillaMapRoots.Clear();

            // Immediately silence mapCamera & Game Map Quads BEFORE ZoomIn / ZoomInRoutine renders frame 0!
            var cam = InvMapCameraField?.GetValue(mgr) as Camera;
            if (cam != null && cam.enabled)
            {
                _hiddenMapCamera = cam;
                cam.enabled = false;
            }
            var hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            var quads = hudCam != null ? hudCam.transform.Find("In-game/Game Map Quads") : null;
            if (quads != null) HideActiveSubtree(quads);
        }

        private void OnVanillaMapZoomedIn(InventoryMapManager mgr, MapZone selectedZone)
        {
            _activeInvMgr = mgr;
            _fullMapOpen = true;
            _mapOpenedTime = Time.unscaledTime;
            _zoomInSuppressUntil = Time.unscaledTime + 0.65f;
            _zoomOutFadeEndTime = 0f;
            _dragging = false;
            _mouseInit = false;
            _vanillaRootsCollected = false;
            _cachedVanillaMapRoots.Clear();
            _nativeCanvas?.ResetFadeGroupCache();

            // Focus camera on the selected zone from WideMap (or Hornet if zooming into Hornet's current zone!)
            MapZone heroZone = MapZone.NONE;
            try { heroZone = mgr.GetCurrentMapZone(); }
            catch { }

            if (selectedZone == MapZone.NONE || selectedZone == heroZone)
            {
                if (!_rememberMapCamera.Value || !_hasSavedCamera)
                    CenterCameraOnHero(keepZoom: false, defaultZoom: 1.55f);
            }
            else if (!FocusCameraOnMapZone(selectedZone))
            {
                CenterCameraOnHero(keepZoom: false, defaultZoom: 1.55f);
            }

            RefreshGameStateNow();
            SyncVanillaSuppression();
        }

        private void OnVanillaMapZoomedOut(InventoryMapManager mgr)
        {
            if (_activeInvMgr == mgr || mgr == null)
            {
                _dragging = false;
                if (_enableRealTerrain.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded)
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
                    return true;
                }
            }
            return false;
        }

        private void OnFullMapClosed(InventoryMapManager mgr)
        {
            if (_activeInvMgr == mgr || mgr == null)
            {
                _fullMapOpen = false;
                _zoomOutFadeEndTime = 0f;
                _dragging = false;
                _vanillaRootsCollected = false;
                _cachedVanillaMapRoots.Clear();
                _nativeCanvas?.HideAll();
                RestoreVanillaInvCamera();
            }
        }

        private void OnQuickMapOpened(GameMap gm)
        {
            _activeQuickGameMap = gm;
            _quickMapOpen = true;
            _viewVanillaTemp = false;
            _mapOpenedTime = Time.unscaledTime;
            _nextRefreshTime = 0f;

            RefreshGameStateNow();
            SyncVanillaSuppression();
        }

        private void OnQuickMapClosed()
        {
            _quickMapOpen = false;
            _nativeCanvas?.HideAll();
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
            bool wantFullReal = IsShowingFullRealMap();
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

                if (_hiddenQuickRenderers.Count == 0 || Time.frameCount % 20 == 0)
                {
                    foreach (var r in _activeQuickGameMap.GetComponentsInChildren<Renderer>(false))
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
