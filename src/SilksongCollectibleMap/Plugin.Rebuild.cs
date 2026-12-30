using System;
using System.Globalization;
using System.Threading;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private static float ParseRebuildProgress01(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0.05f;
            int pctIdx = text.IndexOf('%');
            if (pctIdx > 0)
            {
                int start = pctIdx - 1;
                while (start >= 0 && (char.IsDigit(text[start]) || text[start] == '.')) start--;
                if (float.TryParse(text.AsSpan(start + 1, pctIdx - start - 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pct))
                    return Mathf.Clamp01(pct / 100f);
            }
            int slashIdx = text.IndexOf('/');
            if (slashIdx > 0)
            {
                int a0 = slashIdx - 1;
                while (a0 >= 0 && char.IsDigit(text[a0])) a0--;
                int b1 = slashIdx + 1;
                while (b1 < text.Length && char.IsDigit(text[b1])) b1++;
                if (int.TryParse(text.AsSpan(a0 + 1, slashIdx - a0 - 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int cur) &&
                    int.TryParse(text.AsSpan(slashIdx + 1, b1 - slashIdx - 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int tot) && tot > 0)
                {
                    return Mathf.Clamp01((float)cur / tot);
                }
            }
            return 0.08f;
        }

        private void StartBackgroundRebuild(string reason)
        {
            if (_rebuildRunning)
            {
                _rebuildQueuedAgain = true;
                Logger.LogInfo("[真实地形地图] 后台底包重建已在运行中，已排队将在完成后重跑。");
                return;
            }

            string saPath = _streamingAssetsPath;
            string dDir = _dataDir;
            if (string.IsNullOrEmpty(saPath) || string.IsNullOrEmpty(dDir))
            {
                Logger.LogWarning("[真实地形地图] 无法启动后台重建：路径未初始化。");
                return;
            }

            int targetScale = _mapResolutionScale != null ? (int)_mapResolutionScale.Value : 2;
            int gpuMaxTex = Math.Max(4096, SystemInfo.maxTextureSize);
            bool zh = IsChineseUi;
            _rebuildQueuedAgain = false;
            _rebuildRunning = true;
            _rebuildProgressText = zh
                ? $"[真实地形地图] {reason}，正在后台生成 {targetScale}x 地形底包..."
                : $"[Collectible Map] {reason}: building {targetScale}x terrain cache...";
            Logger.LogInfo($"[真实地形地图] {reason}，启动内置纯 C# 后台重建线程 (scale={targetScale}x, gpuMaxTex={gpuMaxTex})...");

            _rebuildCts?.Dispose();
            _rebuildCts = new CancellationTokenSource();
            var ct = _rebuildCts.Token;

            var thread = new Thread(() =>
            {
                var res = new TerrainCacheBuilder.BuildResult
                {
                    Success = false,
                    Error = zh ? "后台底包重建异常中断" : "Background terrain rebuild aborted unexpectedly"
                };
                try
                {
                    res = TerrainCacheBuilder.Build(
                        saPath,
                        dDir,
                        prog => _rebuildProgressText = zh ? $"[真实地形地图] 后台重建：{prog}" : $"[Collectible Map] Rebuilding: {prog}",
                        msg => Logger.LogInfo(msg),
                        tileScale: targetScale,
                        maxTextureSize: gpuMaxTex,
                        cancellationToken: ct);
                }
                catch (Exception ex)
                {
                    res = new TerrainCacheBuilder.BuildResult
                    {
                        Success = false,
                        Error = ex.ToString()
                    };
                }
                finally
                {
                    _lastRebuildResult = res;
                    _rebuildRunning = false;
                    _rebuildCompletedPending = true;
                }
            })
            {
                IsBackground = true,
                Name = "SilksongTerrainRebuild",
                Priority = System.Threading.ThreadPriority.BelowNormal
            };
            thread.Start();
        }

        private void HandleBackgroundRebuildCompleted()
        {
            _rebuildProgressText = null;
            bool zh = IsChineseUi;
            var res = _lastRebuildResult;
            if (!res.Success)
            {
                Logger.LogError($"[真实地形地图] 后台底包重建失败: {res.Error}");
                _teleport?.ShowToast(MapLocale.T(zh, "Terrain rebuild failed (check BepInEx log)", "地形底包重建失败，请查看 BepInEx 日志"), 4.0f);
            }
            else
            {
                bool wasLoaded = _assets != null && _assets.IsLoaded;
                if (_assets != null && _assets.Load(_dataDir, Logger))
                {
                    _tracker?.Dispose();
                    _tracker = new GameStateTracker(_assets, Logger);
                    _nativeCanvas?.NotifyAssetsReloaded();
                    if (!wasLoaded)
                    {
                        _camX = _assets.Index.ImgW * 0.35f;
                        _camY = _assets.Index.ImgH * 0.5f;
                    }
                    _nextRefreshTime = 0f;
                    _miniCamInit = false;
                    if (_fullMapOpen || _quickMapOpen)
                        RefreshGameStateNow();

                    string msg = zh
                        ? $"地形底包已重建并热重载 ({_assets.LoadedScale}x)：{res.RoomCount} 房 / {res.ItemCount} 收集物 ({res.ElapsedSeconds:F1}s)"
                        : $"Terrain cache rebuilt ({_assets.LoadedScale}x): {res.RoomCount} rooms / {res.ItemCount} items ({res.ElapsedSeconds:F1}s)";
                    Logger.LogInfo("[真实地形地图] " + msg);
                    _teleport?.ShowToast(msg, 4.5f);
                }
                else
                {
                    Logger.LogError("[真实地形地图] 底包已写入但热重载失败！");
                }
            }

            if (_rebuildQueuedAgain)
            {
                _rebuildQueuedAgain = false;
                StartBackgroundRebuild(MapLocale.T(zh,
                    $"Applying queued {(int)_mapResolutionScale.Value}x resolution",
                    $"应用排队的新清晰度 {(int)_mapResolutionScale.Value}x"));
            }
        }
    }
}
