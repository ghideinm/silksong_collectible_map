using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Executes safe same-scene and cross-scene teleports to any bench, collectible, quest, or landmark pin,
    /// cleanly tearing down zoomed inventory menus before warping, calibrating dynamic Physics2D landing spots,
    /// syncing hazard respawn, and applying brief invulnerability without ever hijacking newly opened menus.
    /// </summary>
    public class TeleportService
    {
        private readonly MonoBehaviour _host;
        private readonly ManualLogSource _log;
        private readonly Func<bool> _isUiOpen;
        private readonly MethodInfo _startInvulnMethod;
        private readonly MethodInfo _pressCancelMethod;

        public bool IsTeleporting { get; private set; }
        public string LastToastMessage { get; private set; }
        public float ToastExpireTime { get; private set; }
        public float ArrivalFlashUntil { get; private set; }
        public bool IsChineseUi { get; set; }
        public bool EnableArrivalFlash { get; set; } = true;

        public TeleportService(MonoBehaviour host, ManualLogSource log, Func<bool> isUiOpen = null)
        {
            _host = host;
            _log = log;
            _isUiOpen = isUiOpen;
            _startInvulnMethod = GameReflection.HeroStartInvulnerable;
            _pressCancelMethod = GameReflection.PaneInputPressCancel;
        }

        public void ShowToast(string msg, float seconds = 2.8f)
        {
            LastToastMessage = msg;
            ToastExpireTime = Time.unscaledTime + seconds;
        }

        public void RequestTeleport(MapPinTarget target, float invulnSeconds, Action onBeforeTransition)
        {
            if (IsTeleporting) return;
            var gm = GameManager.instance;
            var hc = HeroController.instance;
            if (gm == null || hc == null)
            {
                ShowToast(MapLocale.T(IsChineseUi, "Cannot teleport: not in an active gameplay scene", "无法传送：当前不在可操控游戏场景中"));
                return;
            }
            if (gm.IsInSceneTransition)
            {
                ShowToast(MapLocale.T(IsChineseUi, "Scene transition in progress, please wait...", "正在切换场景，请稍候..."));
                return;
            }

            _host.StartCoroutine(TeleportRoutine(target, invulnSeconds, onBeforeTransition));
        }

        private static PlayMakerFSM FindInventoryControlFsm()
        {
            var paneLists = UnityEngine.Object.FindObjectsByType<InventoryPaneList>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < paneLists.Length; i++)
            {
                var pl = paneLists[i];
                if (pl == null) continue;
                var fsms = pl.GetComponents<PlayMakerFSM>();
                for (int j = 0; j < fsms.Length; j++)
                {
                    if (fsms[j] != null && string.Equals(fsms[j].FsmName, "Inventory Control", StringComparison.Ordinal))
                        return fsms[j];
                }
            }
            return null;
        }

        private static bool IsInventoryFsmOpen(PlayMakerFSM invControlFsm)
        {
            if (invControlFsm == null || !invControlFsm.gameObject.activeInHierarchy)
                return false;
            string st = invControlFsm.ActiveStateName ?? "";
            return st.Length > 0 &&
                   !string.Equals(st, "Closed", StringComparison.Ordinal) &&
                   !string.Equals(st, "No Inv", StringComparison.Ordinal) &&
                   !string.Equals(st, "Init", StringComparison.Ordinal);
        }

        private bool IsAnyMenuOrPauseOpen(GameManager gm)
        {
            if (gm != null && gm.IsGamePaused()) return true;
            if (_isUiOpen != null && _isUiOpen()) return true;
            if (IsInventoryFsmOpen(FindInventoryControlFsm())) return true;
            var invMaps = UnityEngine.Object.FindObjectsByType<InventoryMapManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < invMaps.Length; i++)
            {
                if (invMaps[i] != null && invMaps[i].isActiveAndEnabled && invMaps[i].gameObject.activeInHierarchy)
                    return true;
            }
            return false;
        }

        private IEnumerator TeleportRoutine(MapPinTarget target, float invulnSeconds, Action onBeforeTransition)
        {
            IsTeleporting = true;
            try
            {
                onBeforeTransition?.Invoke();
                yield return CloseMenusAndWaitCleanly();

                var gm = GameManager.instance;
                var hc = HeroController.instance;
                if (gm == null || hc == null)
                {
                    yield break;
                }

                if (gm.IsGamePaused())
                {
                    gm.StartCoroutine(gm.PauseGameToggle(false));
                    yield return null;
                }

                string curScene = gm.sceneName ?? "";
                bool sameScene = string.Equals(curScene, target.RawScene, StringComparison.OrdinalIgnoreCase);

                if (sameScene)
                {
                    Vector2 landPos = ResolveRuntimeSafeLanding(target);
                    _log.LogInfo($"[真实地形地图] 落地校准 -> {target.RawScene} ({landPos.x:F2}, {landPos.y:F2}) (rawSafe={target.SafeX:F1},{target.SafeY:F1}, item={target.Lx:F1},{target.Ly:F1})");
                    PlaceHeroSafely(hc, landPos.x, landPos.y, invulnSeconds);
                    if (EnableArrivalFlash) ArrivalFlashUntil = Time.unscaledTime + 0.55f;
                    ShowToast(MapLocale.T(IsChineseUi, $"Teleported to: {target.Title}", $"已传送至：{target.Title}"));
                    _log.LogInfo($"[真实地形地图] 同房间传送 -> {target.RawScene} ({landPos.x:F1}, {landPos.y:F1}) [{target.Title}]");
                    yield break;
                }

                // Ensure any previous SceneLoad (e.g. background asset/boss unload) finishes cleanly before starting a new transition
                float preWaitEnd = Time.unscaledTime + 4f;
                while (Time.unscaledTime < preWaitEnd)
                {
                    gm = GameManager.instance;
                    if (gm == null) yield break;
                    if (!gm.IsInSceneTransition && (gm.LastSceneLoad == null || gm.LastSceneLoad.IsFinished))
                        break;
                    yield return null;
                }

                // Cross-scene transition via native GameManager.BeginSceneTransition
                _log.LogInfo($"[真实地形地图] 跨房间传送 -> {target.RawScene} (gate={target.EntryGate}) -> ({target.SafeX:F1}, {target.SafeY:F1}) [{target.Title}]");
                ShowToast(MapLocale.T(IsChineseUi, $"Teleporting to {target.Subtitle}...", $"正在传送至 {target.Subtitle}..."));

                var info = new GameManager.SceneLoadInfo
                {
                    SceneName = target.RawScene,
                    EntryGateName = string.IsNullOrEmpty(target.EntryGate) ? "left1" : target.EntryGate,
                    EntryDelay = 0f,
                    EntrySkip = true,
                    PreventCameraFadeOut = true,
                    WaitForSceneTransitionCameraFade = false,
                    Visualization = GameManager.SceneLoadVisualizations.Default,
                    AlwaysUnloadUnusedAssets = true
                };

                gm.BeginSceneTransition(info);

                // Wait for target scene load & scene entry completion (max 12s safety timeout)
                float deadline = Time.unscaledTime + 12f;
                bool arrived = false;
                while (Time.unscaledTime < deadline)
                {
                    gm = GameManager.instance;
                    if (gm != null &&
                        string.Equals(gm.sceneName, target.RawScene, StringComparison.OrdinalIgnoreCase) &&
                        !gm.IsInSceneTransition &&
                        gm.HasFinishedEnteringScene &&
                        HeroController.instance != null)
                    {
                        arrived = true;
                        break;
                    }
                    yield return null;
                }

                if (arrived)
                {
                    // Always validate landing against live Physics2D terrain (catches non-tilemap platforms/floors like Diving Bell)
                    Vector2 landPos = ResolveRuntimeSafeLanding(target);
                    _log.LogInfo($"[真实地形地图] 落地校准 -> {target.RawScene} ({landPos.x:F2}, {landPos.y:F2}) (rawSafe={target.SafeX:F1},{target.SafeY:F1}, item={target.Lx:F1},{target.Ly:F1})");

                    // Always place Hornet at landPos on frame 0 so she never lands at the room entry gate,
                    // then hold across 0.25s while aborting immediately if the player opens a menu/map on arrival!
                    hc = HeroController.instance;
                    if (hc != null)
                        PlaceHeroSafely(hc, landPos.x, landPos.y, invulnSeconds);

                    float holdUntil = Time.unscaledTime + 0.25f;
                    while (Time.unscaledTime < holdUntil)
                    {
                        yield return null;
                        gm = GameManager.instance;
                        hc = HeroController.instance;
                        if (hc == null || IsAnyMenuOrPauseOpen(gm))
                            break;
                        PlaceHeroSafely(hc, landPos.x, landPos.y, invulnSeconds);
                    }

                    // Restore hero control ONLY when still in normal gameplay, control is actually relinquished,
                    // and the player has NOT already started opening the map/inventory or paused!
                    // Calling RegainControl() while Inventory Control FSM is opening/open steals UI focus and softlocks the map pane.
                    gm = GameManager.instance;
                    hc = HeroController.instance;
                    bool heroNeedsControl = hc != null &&
                        (!(GameReflection.HeroAcceptingInput?.GetValue(hc) is bool acc) || !acc);
                    if (heroNeedsControl && gm != null && gm.GameState == GlobalEnums.GameState.PLAYING &&
                        !gm.IsInSceneTransition && !IsAnyMenuOrPauseOpen(gm))
                    {
                        try
                        {
                            hc.RegainControl();
                        }
                        catch (Exception ex)
                        {
                            _log.LogWarning($"[真实地形地图] 传送后恢复控制异常: {ex.Message}");
                        }
                    }

                    if (EnableArrivalFlash) ArrivalFlashUntil = Time.unscaledTime + 0.55f;
                    ShowToast(MapLocale.T(IsChineseUi, $"Teleported to: {target.Title}", $"已传送至：{target.Title}"));

                    // Keep IsTeleporting locked briefly until LastSceneLoad finishes unloading, WITHOUT touching hero/UI control again
                    float postEnd = Time.unscaledTime + 2.5f;
                    while (Time.unscaledTime < postEnd && GameManager.instance?.LastSceneLoad != null && !GameManager.instance.LastSceneLoad.IsFinished)
                        yield return null;
                }
                else
                {
                    var sl = GameManager.instance?.LastSceneLoad;
                    _log.LogWarning($"[真实地形地图] 传送超时: 目标={target.RawScene}, 当前={GameManager.instance?.sceneName}, inTrans={GameManager.instance?.IsInSceneTransition}, sl={(sl != null ? $"{sl.TargetSceneName}(fin={sl.IsFinished},waitFade={sl.WaitForFade},fetch={sl.IsFetchAllowed},act={sl.IsActivationAllowed})" : "null")}");
                    ShowToast(MapLocale.T(IsChineseUi, $"Teleport timed out: {target.RawScene}", $"传送超时：{target.RawScene}"));
                }
            }
            finally
            {
                IsTeleporting = false;
            }
        }

        private void ResetInventoryMapAndPaneFlags(bool sendWideMapEvent)
        {
            try
            {
                var invMaps = UnityEngine.Object.FindObjectsByType<InventoryMapManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < invMaps.Length; i++)
                {
                    var mgr = invMaps[i];
                    if (mgr == null) continue;

                    if (GameReflection.InvZoomRoutine?.GetValue(mgr) is Coroutine cr && cr != null)
                    {
                        mgr.StopCoroutine(cr);
                        GameReflection.InvZoomRoutine.SetValue(mgr, null);
                    }

                    bool wasZoomed = GameReflection.InvIsZoomed?.GetValue(mgr) is bool z && z;
                    if (wasZoomed || mgr.gameObject.activeInHierarchy)
                    {
                        GameReflection.InvIsZoomed?.SetValue(mgr, false);
                        if (GameReflection.InvGameMap?.GetValue(mgr) is GameMap gmap && gmap != null)
                            GameReflection.GameMapSetIsZoomed?.Invoke(gmap, new object[] { false });
                        if (GameReflection.InvWideMap?.GetValue(mgr) is InventoryWideMap wm && wm != null)
                        {
                            if (!wm.gameObject.activeSelf) wm.gameObject.SetActive(true);
                            if (GameReflection.WideMapFadeGroup?.GetValue(wm) is TeamCherry.NestedFadeGroup.NestedFadeGroupBase wfg && wfg != null)
                                wfg.AlphaSelf = 1f;
                        }
                        if (GameReflection.InvSceneMapFade?.GetValue(mgr) is TeamCherry.NestedFadeGroup.NestedFadeGroupBase sfg && sfg != null)
                            sfg.AlphaSelf = 0f;
                        if (mgr.gameObject.activeInHierarchy)
                            GameReflection.InvLockedZoomUndo?.Invoke(mgr, null);
                        GameReflection.InvItemMgrActionsBlocked?.SetValue(mgr, false);

                        if (sendWideMapEvent && mgr.gameObject.activeInHierarchy &&
                            GameReflection.InvControlFsm?.GetValue(mgr) is PlayMakerFSM ctrl && ctrl != null)
                        {
                            // Transition Map's UI Control out of "Zoomed In" -> "Wide Map" BEFORE closing inventory,
                            // preventing R Lock Close from spawning an orphaned ZoomOutRoutine mid-teardown.
                            ctrl.SendEvent("WIDE MAP");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 清理地图缩放锁跳过: {ex.Message}");
            }

            try
            {
                var paneLists = UnityEngine.Object.FindObjectsByType<InventoryPaneList>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < paneLists.Length; i++)
                {
                    var pl = paneLists[i];
                    if (pl == null) continue;
                    GameReflection.PaneListCloseBlocked?.SetValue(pl, false);
                    GameReflection.PaneListCanSwitchPanes?.SetValue(pl, true);
                    GameReflection.PaneListInSubMenu?.SetValue(pl, false);
                }
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 解除背包关闭锁跳过: {ex.Message}");
            }
        }

        private IEnumerator CloseMenusAndWaitCleanly()
        {
            // 1. Close Quick Map if open
            try
            {
                var gm = GameManager.instance;
                if (gm != null && gm.gameMap != null)
                {
                    var gameMap = gm.gameMap.GetComponent<GameMap>();
                    if (gameMap != null) gameMap.CloseQuickMap();
                }
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 关闭预览地图跳过: {ex.Message}");
            }

            // 2. Only tear down Inventory if Inventory Control FSM or InventoryMapManager is actually open!
            //    (InventoryPaneList.gameObject stays activeInHierarchy even while Inventory Control is "Closed".)
            var invControlFsm = FindInventoryControlFsm();
            bool hadActiveInventory = IsInventoryFsmOpen(invControlFsm);
            if (!hadActiveInventory)
            {
                var activeMaps = UnityEngine.Object.FindObjectsByType<InventoryMapManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < activeMaps.Length; i++)
                {
                    if (activeMaps[i] != null && activeMaps[i].gameObject.activeInHierarchy)
                    {
                        hadActiveInventory = true;
                        break;
                    }
                }
            }

            if (!hadActiveInventory)
            {
                yield return null;
                yield break;
            }

            // 3. Exit Zoomed-In state cleanly (reset zoomRoutine, LockedZoomUndo, UI Control -> WIDE MAP,
            //    CloseBlocked=false, CanSwitchPanes=true, InSubMenu=false) BEFORE sending INVENTORY CANCEL.
            ResetInventoryMapAndPaneFlags(sendWideMapEvent: true);

            // 4. Send a single clean INVENTORY CANCEL event (transitions Inventory Control -> R Lock Close -> Regain Control 2 -> Closed)
            try
            {
                EventRegister.SendEvent("INVENTORY CANCEL", null);
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 发送 INVENTORY CANCEL 跳过: {ex.Message}");
            }

            // 5. Wait until Inventory Control FSM actually reaches "Closed" AND InventoryMapManager is inactive (max 0.85s)
            float waitStart = Time.unscaledTime;
            bool sentFallbackCancel = false;
            while (Time.unscaledTime - waitStart < 0.85f)
            {
                yield return null;
                invControlFsm = FindInventoryControlFsm();
                bool fsmStillOpen = IsInventoryFsmOpen(invControlFsm);
                bool mapStillActive = false;
                var invMaps = UnityEngine.Object.FindObjectsByType<InventoryMapManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < invMaps.Length; i++)
                {
                    if (invMaps[i] != null && invMaps[i].isActiveAndEnabled && invMaps[i].gameObject.activeInHierarchy)
                    {
                        mapStillActive = true;
                        break;
                    }
                }

                if (!fsmStillOpen && !mapStillActive)
                    break;

                if (!sentFallbackCancel && Time.unscaledTime - waitStart >= 0.35f)
                {
                    sentFallbackCancel = true;
                    TrySendFallbackPaneCancel();
                }
            }

            // 6. Post-close sweep: guarantee zero orphaned zoomRoutine & CanSwitchPanes=true before warping or landing
            ResetInventoryMapAndPaneFlags(sendWideMapEvent: false);
            yield return null;
        }

        private void TrySendFallbackPaneCancel()
        {
            try
            {
                if (_pressCancelMethod != null)
                {
                    foreach (var inp in UnityEngine.Object.FindObjectsByType<InventoryPaneInput>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (inp != null && inp.isActiveAndEnabled)
                        {
                            _pressCancelMethod.Invoke(inp, null);
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 兜底调用 InventoryPaneInput.PressCancel 跳过: {ex.Message}");
            }
        }

        private static Vector2 ResolveRuntimeSafeLanding(MapPinTarget target)
        {
            int terrainMask = LayerMask.GetMask("Terrain");
            if (terrainMask == 0) terrainMask = 1 << 8;

            Vector2 colOffset = Vector2.zero;
            Vector2 colSize = new Vector2(0.75f, 1.65f);
            var heroCol = HeroController.instance != null ? HeroController.instance.GetComponent<BoxCollider2D>() : null;
            if (heroCol != null)
            {
                colOffset = heroCol.offset;
                colSize = new Vector2(Mathf.Max(0.6f, heroCol.size.x + 0.1f), Mathf.Max(1.4f, heroCol.size.y + 0.1f));
            }
            float feetDist = Mathf.Max(1.05f, -colOffset.y + colSize.y * 0.5f + 0.12f);

            // Probe above grounded benches and grounded collectibles/chests instead of trusting raw tilemap SafeY,
            // which can fall below thin EdgeCollider2D or non-tilemap floor colliders.
            Vector2 probe;
            if (target.IsBench)
                probe = new Vector2(target.Lx, target.Ly + 0.6f);
            else if (target.HasPrecomputedSafeSpot && target.Ly > target.SafeY && (target.Ly - target.SafeY) <= 2.5f)
                probe = new Vector2(target.Lx, target.Ly + 0.4f);
            else if (target.HasPrecomputedSafeSpot)
                probe = new Vector2(target.SafeX, target.SafeY + 0.55f);
            else
                probe = new Vector2(target.SafeX, target.SafeY);

            bool IsSpotClear(Vector2 pt)
            {
                Vector2 boxCenter = pt + colOffset;
                var terrainCols = Physics2D.OverlapBoxAll(boxCenter, colSize, 0f, terrainMask);
                for (int i = 0; i < terrainCols.Length; i++)
                {
                    if (terrainCols[i] != null && !terrainCols[i].isTrigger)
                        return false;
                }
                var cols = Physics2D.OverlapBoxAll(boxCenter, colSize, 0f);
                for (int i = 0; i < cols.Length; i++)
                {
                    // Reject direct environmental hazards (spikes/acid/lava), not enemy Alert Range triggers or roaming enemies.
                    if (cols[i] != null && cols[i].GetComponent<DamageHero>() != null && cols[i].GetComponentInParent<HealthManager>() == null)
                        return false;
                }
                return true;
            }

            bool HasSolidLineOfSight(Vector2 from, Vector2 to)
            {
                var hits = Physics2D.LinecastAll(from, to, terrainMask);
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].collider != null && !hits[i].collider.isTrigger)
                        return false;
                }
                return true;
            }

            // 1. If target overlaps solid terrain or a hazard, spiral outward (preferring unblocked LOS to stay in the same chamber)
            if (!IsSpotClear(probe))
            {
                float[] radii = { 1.0f, 2.0f, 3.0f, 4.5f, 6.5f, 9.0f };
                float[] dx = { 0f, 1f, -1f, 0f, 0.71f, -0.71f, 0.71f, -0.71f };
                float[] dy = { 1f, 0f, 0f, -1f, 0.71f, 0.71f, -0.71f, -0.71f };
                bool found = false;
                Vector2? fallbackCand = null;
                for (int ri = 0; ri < radii.Length && !found; ri++)
                {
                    float r = radii[ri];
                    for (int d = 0; d < 8; d++)
                    {
                        Vector2 cand = new Vector2(probe.x + dx[d] * r, probe.y + dy[d] * r);
                        if (!IsSpotClear(cand)) continue;
                        if (HasSolidLineOfSight(probe, cand))
                        {
                            probe = cand;
                            found = true;
                            break;
                        }
                        if (!fallbackCand.HasValue)
                            fallbackCand = cand;
                    }
                }
                if (!found && fallbackCand.HasValue)
                    probe = fallbackCand.Value;
            }

            // 2. Gently snap to nearby non-trigger solid ground (within 14 tiles) using true hero feet clearance
            var downHits = Physics2D.RaycastAll(probe, Vector2.down, 14f, terrainMask);
            RaycastHit2D bestHit = default;
            float bestDist = float.MaxValue;
            for (int i = 0; i < downHits.Length; i++)
            {
                var h = downHits[i];
                if (h.collider != null && !h.collider.isTrigger && h.distance > 0.01f && h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                }
            }
            if (bestHit.collider != null)
            {
                Vector2 grounded = new Vector2(probe.x, bestHit.point.y + feetDist);
                if (IsSpotClear(grounded))
                    return grounded;
            }

            return probe;
        }

        private void PlaceHeroSafely(HeroController hc, float x, float y, float invulnSeconds)
        {
            // Cast to Component so Silksong.GameLibs' publicized private HeroController.transform field is never bound.
            Transform heroTransform = ((Component)hc).transform;
            Vector3 dest = new Vector3(x, y, heroTransform.position.z);
            heroTransform.position = dest;

            var rb = hc.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            try
            {
                hc.SetHazardRespawn(dest, true);
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 更新安全复活点跳过: {ex.Message}");
            }

            if (invulnSeconds > 0.05f && _startInvulnMethod != null)
            {
                try
                {
                    _startInvulnMethod.Invoke(hc, new object[] { invulnSeconds });
                }
                catch (Exception ex)
                {
                    _log.LogDebug($"[真实地形地图] 启动落地无敌保护跳过: {ex.Message}");
                }
            }
        }
    }
}
