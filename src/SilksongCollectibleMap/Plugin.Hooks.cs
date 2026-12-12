using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private readonly List<Component> _cachedVanillaMapRoots = new List<Component>(8);
        private bool _vanillaRootsCollected;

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

                // Prevent Left/Right stick panning on Full Map from accidentally switching to adjacent Inventory tabs!
                var moveSel = typeof(InventoryMapManager).GetMethod("MoveSelection", BF);
                if (moveSel != null)
                    _harmony.Patch(moveSel, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                var movePage = typeof(InventoryMapManager).GetMethod("MoveSelectionPage", BF);
                if (movePage != null)
                    _harmony.Patch(movePage, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                var superBtn = typeof(InventoryMapManager).GetMethod("SuperButtonSelected", BF);
                if (superBtn != null)
                    _harmony.Patch(superBtn, prefix: new HarmonyMethod(typeof(CollectibleMapPlugin), nameof(Prefix_BlockInvMapNav)));

                // Track overall Inventory open/close so Top-Right Minimap hides cleanly on ALL tabs (Tools/Quests/Journal/Map)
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

        private void OnFullMapOpened(InventoryMapManager mgr)
        {
            _activeInvMgr = mgr;
            _fullMapOpen = true;
            _quickMapOpen = false;
            _viewVanillaTemp = false;
            _mapOpenedTime = Time.unscaledTime;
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

        private void OnFullMapClosed(InventoryMapManager mgr)
        {
            if (_activeInvMgr == mgr || mgr == null)
            {
                _fullMapOpen = false;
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

            void TryAddGo(object obj)
            {
                if (obj is GameObject go && go != null) TryAdd(go.transform);
                else if (obj is Component comp) TryAdd(comp);
            }

            if (_activeInvMgr != null)
            {
                TryAdd(InvGameMapField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvWideMapField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvSceneMapField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvSceneMapFadeField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvGameMapParentField?.GetValue(_activeInvMgr) as Component);
                TryAdd(InvWideMapParentField?.GetValue(_activeInvMgr) as Component);
                TryAddGo(InvKeyParentField?.GetValue(_activeInvMgr));
                TryAddGo(InvKeyPromptField?.GetValue(_activeInvMgr));
                TryAddGo(InvPanArrowUpField?.GetValue(_activeInvMgr));
                TryAddGo(InvPanArrowDownField?.GetValue(_activeInvMgr));
                TryAddGo(InvPanArrowLeftField?.GetValue(_activeInvMgr));
                TryAddGo(InvPanArrowRightField?.GetValue(_activeInvMgr));
            }
            var gmanMap = GameManager.instance != null && GameManager.instance.gameMap != null
                ? GameManager.instance.gameMap.GetComponent<GameMap>()
                : null;
            TryAdd(gmanMap);
            foreach (var gm in UnityEngine.Object.FindObjectsByType<GameMap>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                TryAdd(gm);
            foreach (var wm in UnityEngine.Object.FindObjectsByType<InventoryWideMap>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                TryAdd(wm);
        }

        private static void ClearCameraRenderTexture(Camera cam)
        {
            if (cam == null || cam.targetTexture == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = cam.targetTexture;
            GL.Clear(true, true, Color.clear);
            RenderTexture.active = prev;
        }

        private void HideActiveSubtree(Component root)
        {
            if (root == null) return;
            // Use forceRenderingOff on all child Renderers (including inactive/NestedFadeGroup-managed ones)
            // so NestedFadeGroup / GameMapScene updates in LateUpdate can never bleed vanilla map lines through!
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && !r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    _hiddenFullMapRenderers.Add(r);
                }
            }
            if (!root.gameObject.activeInHierarchy) return;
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
            bool wantFullReal = _fullMapOpen && _enableRealTerrain.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded;
            if (wantFullReal && _activeInvMgr != null)
            {
                var cam = InvMapCameraField?.GetValue(_activeInvMgr) as Camera;
                if (cam != null)
                {
                    if (cam.enabled)
                    {
                        _hiddenMapCamera = cam;
                        cam.enabled = false;
                        ClearCameraRenderTexture(cam);
                    }
                    // Also hide any display quad/RawImage referencing mapCamera.targetTexture
                    if (cam.targetTexture != null && (!_vanillaRootsCollected || _hiddenFullMapRenderers.Count == 0))
                    {
                        var rt = cam.targetTexture;
                        foreach (var r in _activeInvMgr.GetComponentsInChildren<Renderer>(true))
                        {
                            if (r != null && !r.forceRenderingOff && r.sharedMaterial != null && r.sharedMaterial.mainTexture == rt)
                            {
                                r.forceRenderingOff = true;
                                _hiddenFullMapRenderers.Add(r);
                            }
                        }
                        foreach (var ri in _activeInvMgr.GetComponentsInChildren<UnityEngine.UI.RawImage>(true))
                        {
                            if (ri != null && ri.enabled && ri.texture == rt)
                            {
                                ri.enabled = false;
                                _hiddenFullMapBehaviours.Add(ri);
                            }
                        }
                    }
                }

                // Re-assert suppression on already-tracked components in O(N)
                foreach (var r in _hiddenFullMapRenderers)
                    if (r != null && !r.forceRenderingOff) r.forceRenderingOff = true;
                foreach (var b in _hiddenFullMapBehaviours)
                    if (b != null && b.enabled) b.enabled = false;

                // Scan only cached vanilla map roots once on open and every 30 frames to catch newly shown GameMapScenes
                if (!_vanillaRootsCollected || _hiddenFullMapRenderers.Count == 0 || Time.frameCount % 30 == 0)
                {
                    CollectVanillaMapRootsOnce();
                    for (int i = 0; i < _cachedVanillaMapRoots.Count; i++)
                        HideActiveSubtree(_cachedVanillaMapRoots[i]);
                }
            }
            else
            {
                RestoreVanillaInvCamera();
            }

            bool wantQuickReal = _quickMapOpen && _enableRealTerrain.Value && _replaceQuickMap.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded;
            if (wantQuickReal && _activeQuickGameMap != null)
            {
                if (_hiddenQuickRenderers.Count == 0)
                {
                    foreach (var sr in _activeQuickGameMap.GetComponentsInChildren<SpriteRenderer>(false))
                    {
                        if (sr == null || !sr.enabled || !sr.gameObject.activeInHierarchy) continue;
                        if (sr.GetComponentInParent<GameMapScene>() != null ||
                            sr.gameObject.name.Contains("Map", StringComparison.OrdinalIgnoreCase) ||
                            sr.gameObject.name.Contains("Compass", StringComparison.OrdinalIgnoreCase) ||
                            sr.gameObject.name.Contains("Pin", StringComparison.OrdinalIgnoreCase))
                        {
                            sr.enabled = false;
                            _hiddenQuickRenderers.Add(sr);
                        }
                    }
                    if (_hiddenQuickRenderers.Count == 0)
                    {
                        foreach (var sr in _activeQuickGameMap.GetComponentsInChildren<SpriteRenderer>(false))
                        {
                            if (sr != null && sr.enabled && sr.gameObject.activeInHierarchy)
                            {
                                sr.enabled = false;
                                _hiddenQuickRenderers.Add(sr);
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
                if (r != null) r.forceRenderingOff = false;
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
            foreach (var sr in _hiddenQuickRenderers)
            {
                if (sr != null) sr.enabled = true;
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
