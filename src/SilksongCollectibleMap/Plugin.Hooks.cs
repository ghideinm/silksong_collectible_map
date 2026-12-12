using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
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

                // Prevent Left/Right stick panning on Full Map from accidentally switching to adjacent Inventory tabs (e.g. Quests)!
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
                return false; // Consume directional nav inside our real-terrain map; LB/RB still switches tabs cleanly!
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
            _nextRefreshTime = 0f;
            _invBordersScanned = false;
            _cachedInvBorders.Clear();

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
            RestoreVanillaQuickRenderers();
        }

        private void SyncVanillaSuppression()
        {
            bool wantFullReal = _fullMapOpen && _enableRealTerrain.Value && !_viewVanillaTemp && _assets != null && _assets.IsLoaded;
            if (wantFullReal && _activeInvMgr != null)
            {
                var cam = InvMapCameraField?.GetValue(_activeInvMgr) as Camera;
                if (cam != null && cam.enabled)
                {
                    _hiddenMapCamera = cam;
                    cam.enabled = false;
                }

                // ALSO hide vanilla GameMap + WideMap renderers & TMP labels (which render on HudCamera!)
                // Re-enforce every call because GameMap.SetupMap / ZoomIn can re-enable GameMapScene SpriteRenderers on later frames!
                void HideSubtree(Component root)
                {
                    if (root == null) return;
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null && r.enabled)
                        {
                            r.enabled = false;
                            _hiddenFullMapRenderers.Add(r);
                        }
                    }
                    foreach (var g in root.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    {
                        if (g != null && g.enabled)
                        {
                            g.enabled = false;
                            _hiddenFullMapBehaviours.Add(g);
                        }
                    }
                    foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                    {
                        if (tmp != null && tmp.enabled)
                        {
                            tmp.enabled = false;
                            _hiddenFullMapBehaviours.Add(tmp);
                        }
                    }
                }

                for (int i = 0; i < _hiddenFullMapRenderers.Count; i++)
                    if (_hiddenFullMapRenderers[i] != null && _hiddenFullMapRenderers[i].enabled)
                        _hiddenFullMapRenderers[i].enabled = false;
                for (int i = 0; i < _hiddenFullMapBehaviours.Count; i++)
                    if (_hiddenFullMapBehaviours[i] != null && _hiddenFullMapBehaviours[i].enabled)
                        _hiddenFullMapBehaviours[i].enabled = false;

                if (_hiddenFullMapRenderers.Count == 0 || Time.frameCount % 15 == 0)
                {
                    HideSubtree(InvGameMapField?.GetValue(_activeInvMgr) as Component);
                    HideSubtree(InvWideMapField?.GetValue(_activeInvMgr) as Component);
                    HideSubtree(InvSceneMapField?.GetValue(_activeInvMgr) as Component);
                    HideSubtree(InvGameMapParentField?.GetValue(_activeInvMgr) as Component);
                    HideSubtree(InvWideMapParentField?.GetValue(_activeInvMgr) as Component);
                    var gmanMap = GameManager.instance != null && GameManager.instance.gameMap != null
                        ? GameManager.instance.gameMap.GetComponent<GameMap>()
                        : null;
                    if (gmanMap != null) HideSubtree(gmanMap);
                    foreach (var gmap in UnityEngine.Object.FindObjectsByType<GameMap>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        HideSubtree(gmap);
                    foreach (var gms in UnityEngine.Object.FindObjectsByType<GameMapScene>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        HideSubtree(gms);
                    foreach (var wm in UnityEngine.Object.FindObjectsByType<InventoryWideMap>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        HideSubtree(wm);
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
                    foreach (var sr in _activeQuickGameMap.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        if (sr == null || !sr.enabled) continue;
                        // Hide vanilla hand-drawn map room sprites & pins, while keeping vanilla's floating zone arrows/labels if separate
                        if (sr.GetComponentInParent<GameMapScene>() != null || sr.gameObject.name.Contains("Map", StringComparison.OrdinalIgnoreCase) || sr.gameObject.name.Contains("Compass", StringComparison.OrdinalIgnoreCase) || sr.gameObject.name.Contains("Pin", StringComparison.OrdinalIgnoreCase))
                        {
                            sr.enabled = false;
                            _hiddenQuickRenderers.Add(sr);
                        }
                    }
                    // Fallback: if nothing matched specifically, hide all GameMap renderers cleanly
                    if (_hiddenQuickRenderers.Count == 0)
                    {
                        foreach (var sr in _activeQuickGameMap.GetComponentsInChildren<SpriteRenderer>(true))
                        {
                            if (sr != null && sr.enabled)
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
            for (int i = 0; i < _hiddenFullMapRenderers.Count; i++)
            {
                if (_hiddenFullMapRenderers[i] != null)
                    _hiddenFullMapRenderers[i].enabled = true;
            }
            _hiddenFullMapRenderers.Clear();
            for (int i = 0; i < _hiddenFullMapBehaviours.Count; i++)
            {
                if (_hiddenFullMapBehaviours[i] != null)
                    _hiddenFullMapBehaviours[i].enabled = true;
            }
            _hiddenFullMapBehaviours.Clear();
        }

        private void RestoreVanillaQuickRenderers()
        {
            for (int i = 0; i < _hiddenQuickRenderers.Count; i++)
            {
                if (_hiddenQuickRenderers[i] != null)
                    _hiddenQuickRenderers[i].enabled = true;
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
