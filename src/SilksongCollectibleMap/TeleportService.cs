using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Executes safe same-scene and cross-scene teleports to any bench or collectible pin,
    /// using precomputed tilemap-safe landing positions, hazard respawn sync, and brief invulnerability.
    /// </summary>
    public class TeleportService
    {
        private readonly MonoBehaviour _host;
        private readonly ManualLogSource _log;
        private readonly MethodInfo _startInvulnMethod;
        private readonly MethodInfo _pressCancelMethod;

        public bool IsTeleporting { get; private set; }
        public string LastToastMessage { get; private set; }
        public float ToastExpireTime { get; private set; }
        public float ArrivalFlashUntil { get; private set; }
        public bool IsChineseUi { get; set; }
        public bool EnableArrivalFlash { get; set; } = true;

        public TeleportService(MonoBehaviour host, ManualLogSource log)
        {
            _host = host;
            _log = log;
            _startInvulnMethod = typeof(HeroController).GetMethod(
                "StartInvulnerable",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(float) },
                null);
            _pressCancelMethod = typeof(InventoryPaneInput).GetMethod(
                "PressCancel",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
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

        private IEnumerator TeleportRoutine(MapPinTarget target, float invulnSeconds, Action onBeforeTransition)
        {
            IsTeleporting = true;
            try
            {
                onBeforeTransition?.Invoke();
                CloseMenusCleanly();

                // Wait a couple of unscaled frames for inventory/map close transition & unpause
                yield return null;
                yield return null;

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
                    PlaceHeroSafely(hc, target.SafeX, target.SafeY, invulnSeconds);
                    if (EnableArrivalFlash) ArrivalFlashUntil = Time.unscaledTime + 0.55f;
                    ShowToast(MapLocale.T(IsChineseUi, $"Teleported to: {target.Title}", $"已传送至：{target.Title}"));
                    _log.LogInfo($"[真实地形地图] 同房间传送 -> {target.RawScene} ({target.SafeX:F1}, {target.SafeY:F1}) [{target.Title}]");
                    yield break;
                }

                // Ensure any previous SceneLoad (e.g. background asset/boss unload in Greymoor_15b) finishes cleanly before starting a new transition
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
                    // Hold safe landing across 0.30s so any delayed gate walk-in coroutine cannot overwrite position
                    float holdUntil = Time.unscaledTime + 0.30f;
                    while (Time.unscaledTime < holdUntil)
                    {
                        hc = HeroController.instance;
                        if (hc != null)
                            PlaceHeroSafely(hc, target.SafeX, target.SafeY, invulnSeconds);
                        yield return null;
                    }

                    // Wait briefly for SceneLoad.IsFinished so back-to-back teleports never race the unloader
                    float postEnd = Time.unscaledTime + 2.5f;
                    while (Time.unscaledTime < postEnd && GameManager.instance?.LastSceneLoad != null && !GameManager.instance.LastSceneLoad.IsFinished)
                        yield return null;

                    if (HeroController.instance != null)
                    {
                        try
                        {
                            HeroController.instance.RegainControl();
                        }
                        catch (Exception ex)
                        {
                            _log.LogWarning($"[真实地形地图] 传送后恢复控制异常: {ex.Message}");
                        }
                    }
                    if (EnableArrivalFlash) ArrivalFlashUntil = Time.unscaledTime + 0.55f;
                    ShowToast(MapLocale.T(IsChineseUi, $"Teleported to: {target.Title}", $"已传送至：{target.Title}"));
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

        private void CloseMenusCleanly()
        {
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

            try
            {
                EventRegister.SendEvent("INVENTORY CANCEL", null);
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[真实地形地图] 发送 INVENTORY CANCEL 跳过: {ex.Message}");
            }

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
                _log.LogDebug($"[真实地形地图] 调用 InventoryPaneInput.PressCancel 跳过: {ex.Message}");
            }
        }

        private void PlaceHeroSafely(HeroController hc, float x, float y, float invulnSeconds)
        {
            Vector3 dest = new Vector3(x, y, hc.transform.position.z);
            hc.transform.position = dest;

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
