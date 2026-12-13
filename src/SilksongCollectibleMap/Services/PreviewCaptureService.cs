using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Captures real in-game rendered scene thumbnails (320x180 JPG) for benches and collectibles
    /// whenever the player enters a room, using a temporary hidden off-screen Camera (zero flicker,
    /// zero HUD, zero movement of MainCamera). Provides a true O(1) LRU texture cache for hover cards
    /// and deterministic resource cleanup even when room transitions interrupt an active coroutine.
    /// </summary>
    public sealed class PreviewCaptureService : IDisposable
    {
        private const int PreviewW = 320;
        private const int PreviewH = 180;
        private const int MaxCachedTextures = 32;

        private sealed class CacheEntry
        {
            public Texture2D Texture;
            public LinkedListNode<string> LruNode;
        }

        private readonly MonoBehaviour _host;
        private readonly ManualLogSource _log;
        private string _previewRootDir;
        private Coroutine _activeRoutine;

        // Active off-screen capture GPU resources tracked on the instance so StopCoroutine()
        // can never leak RenderTexture / Texture2D / Camera GameObject (Unity skips finally on StopCoroutine).
        private GameObject _activeCamGo;
        private Camera _activeOffCam;
        private RenderTexture _activeRt;
        private Texture2D _activeReadTex;

        private readonly Dictionary<string, CacheEntry> _texCache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private readonly LinkedList<string> _lruOrder = new LinkedList<string>();
        private readonly HashSet<string> _knownMissing = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _darkRetryPending = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _pendingDiskWrites = new HashSet<string>(StringComparer.Ordinal);
        private readonly object _diskWriteLock = new object();

        // Cached per-scene item list for O(1) lookup during PollNearbyCaptures
        private TerrainIndex _indexedFor;
        private readonly Dictionary<string, List<ItemRecord>> _itemsByScene = new Dictionary<string, List<ItemRecord>>(StringComparer.OrdinalIgnoreCase);

        private float _nextNearbyPollTime;

        public PreviewCaptureService(MonoBehaviour host, string dataDir, ManualLogSource log)
        {
            _host = host;
            _log = log;
            SetDataDir(dataDir);
        }

        public void SetDataDir(string dataDir)
        {
            _previewRootDir = string.IsNullOrEmpty(dataDir) ? "" : Path.Combine(dataDir, "previews");
            _knownMissing.Clear();
        }

        public int ClearAllSnapshots()
        {
            StopActiveCapture();
            foreach (var kv in _texCache)
            {
                if (kv.Value.Texture != null) UnityEngine.Object.Destroy(kv.Value.Texture);
            }
            _texCache.Clear();
            _lruOrder.Clear();
            _knownMissing.Clear();
            _darkRetryPending.Clear();

            int deleted = 0;
            if (!string.IsNullOrEmpty(_previewRootDir) && Directory.Exists(_previewRootDir))
            {
                try
                {
                    foreach (string file in Directory.GetFiles(_previewRootDir, "*.jpg", SearchOption.AllDirectories))
                    {
                        try { File.Delete(file); deleted++; }
                        catch (IOException) { }
                    }
                    foreach (string dir in Directory.GetDirectories(_previewRootDir))
                    {
                        try { if (Directory.GetFiles(dir).Length == 0) Directory.Delete(dir, true); }
                        catch (IOException) { }
                    }
                }
                catch (IOException ex)
                {
                    _log.LogDebug($"[实景预览] 清理缩略图目录跳过: {ex.Message}");
                }
            }
            return deleted;
        }

        public static string MakeKey(string rawScene, bool isBench, string nameOrGo, float lx, float ly)
        {
            string tag = isBench ? "b" : "i";
            string raw = $"{rawScene}|{tag}|{nameOrGo}|{(int)Math.Round(lx * 10f, MidpointRounding.ToEven)}|{(int)Math.Round(ly * 10f, MidpointRounding.ToEven)}";
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < raw.Length; i++)
            {
                h ^= raw[i];
                h *= 1099511628211UL;
            }
            return $"{tag}_{h:x16}";
        }

        private string GetFilePath(string rawScene, string key)
        {
            if (string.IsNullOrEmpty(_previewRootDir) || string.IsNullOrEmpty(rawScene) || string.IsNullOrEmpty(key))
                return null;
            string safeScene = SanitizeDir(rawScene);
            return Path.Combine(_previewRootDir, safeScene, key + ".jpg");
        }

        private static string SanitizeDir(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            return sb.ToString();
        }

        private void EnsureSceneItemIndex(TerrainIndex index)
        {
            if (ReferenceEquals(_indexedFor, index)) return;
            _indexedFor = index;
            _itemsByScene.Clear();
            if (index?.Items == null) return;
            for (int i = 0; i < index.Items.Count; i++)
            {
                var it = index.Items[i];
                if (string.IsNullOrEmpty(it.RawScene)) continue;
                if (!_itemsByScene.TryGetValue(it.RawScene, out var list))
                {
                    list = new List<ItemRecord>(4);
                    _itemsByScene[it.RawScene] = list;
                }
                list.Add(it);
            }
        }

        private void RemoveCacheEntry(string cacheId)
        {
            if (_texCache.TryGetValue(cacheId, out var entry))
            {
                if (entry.LruNode != null && entry.LruNode.List == _lruOrder)
                    _lruOrder.Remove(entry.LruNode);
                if (entry.Texture != null)
                    UnityEngine.Object.Destroy(entry.Texture);
                _texCache.Remove(cacheId);
            }
        }

        private bool IsWriteInFlight(string filePath)
        {
            lock (_diskWriteLock)
            {
                return _pendingDiskWrites.Contains(filePath);
            }
        }

        /// <summary>
        /// Returns a cached real-scene snapshot Texture2D for the given pin if available on disk;
        /// returns null if the player has not yet visited/captured this spot.
        /// Never evicts <paramref name="pinnedTexture"/> if it is currently bound to a UI RawImage.
        /// </summary>
        public Texture2D TryGetSnapshot(string rawScene, string key, Texture2D pinnedTexture = null)
        {
            if (string.IsNullOrEmpty(rawScene) || string.IsNullOrEmpty(key)) return null;
            string cacheId = rawScene + "/" + key;

            if (_texCache.TryGetValue(cacheId, out CacheEntry cached))
            {
                if (cached.Texture != null)
                {
                    // Refresh LRU position in O(1)
                    if (cached.LruNode != null && cached.LruNode.List == _lruOrder && cached.LruNode != _lruOrder.Last)
                    {
                        _lruOrder.Remove(cached.LruNode);
                        _lruOrder.AddLast(cached.LruNode);
                    }
                    return cached.Texture;
                }
                RemoveCacheEntry(cacheId);
            }

            if (_knownMissing.Contains(cacheId)) return null;

            string path = GetFilePath(rawScene, key);
            if (string.IsNullOrEmpty(path) || IsWriteInFlight(path) || !File.Exists(path))
            {
                if (!string.IsNullOrEmpty(path) && !IsWriteInFlight(path))
                    _knownMissing.Add(cacheId);
                return null;
            }

            try
            {
                byte[] jpg = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!ImageConversion.LoadImage(tex, jpg, true))
                {
                    UnityEngine.Object.Destroy(tex);
                    _knownMissing.Add(cacheId);
                    return null;
                }
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;

                var node = _lruOrder.AddLast(cacheId);
                _texCache[cacheId] = new CacheEntry { Texture = tex, LruNode = node };

                // Evict least-recently-used entries, skipping any texture currently bound on screen
                var cursor = _lruOrder.First;
                while (_lruOrder.Count > MaxCachedTextures && cursor != null)
                {
                    var next = cursor.Next;
                    string candidateId = cursor.Value;
                    if (_texCache.TryGetValue(candidateId, out var candEntry))
                    {
                        if (candEntry.Texture == pinnedTexture || candEntry.Texture == tex)
                        {
                            cursor = next;
                            continue;
                        }
                        RemoveCacheEntry(candidateId);
                    }
                    else
                    {
                        _lruOrder.Remove(cursor);
                    }
                    cursor = next;
                }
                return tex;
            }
            catch (Exception ex)
            {
                _log.LogDebug($"[实景预览] 加载缩略图失败 {path}: {ex.Message}");
                _knownMissing.Add(cacheId);
                return null;
            }
        }

        public void OnRoomEntered(string sceneName, TerrainAssetStore assets, bool enabled)
        {
            _darkRetryPending.Clear();
            StopActiveCapture();

            if (!enabled || _host == null || assets == null || !assets.IsLoaded || string.IsNullOrEmpty(sceneName))
                return;

            _activeRoutine = _host.StartCoroutine(CaptureRoomSnapshotsRoutine(sceneName, assets, proximityOnly: false, Vector2.zero));
        }

        /// <summary>
        /// Periodically checks whether Hornet walked near any still-uncaptured (previously dark/unlit)
        /// bench or collectible in the current room and silently captures it once natively illuminated.
        /// </summary>
        public void PollNearbyCaptures(string sceneName, Vector2 heroPos, TerrainAssetStore assets, bool enabled)
        {
            if (!enabled || _activeRoutine != null || _host == null || assets == null || !assets.IsLoaded || string.IsNullOrEmpty(sceneName))
                return;
            if (_darkRetryPending.Count == 0) return;
            if (Time.unscaledTime < _nextNearbyPollTime) return;
            _nextNearbyPollTime = Time.unscaledTime + 1.5f;

            _activeRoutine = _host.StartCoroutine(CaptureRoomSnapshotsRoutine(sceneName, assets, proximityOnly: true, heroPos));
        }

        private void StopActiveCapture()
        {
            if (_activeRoutine != null && _host != null)
            {
                _host.StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }
            CleanupActiveCaptureResources();
        }

        private void CleanupActiveCaptureResources()
        {
            if (_activeOffCam != null)
            {
                _activeOffCam.targetTexture = null;
                _activeOffCam = null;
            }
            if (_activeRt != null)
            {
                if (RenderTexture.active == _activeRt) RenderTexture.active = null;
                _activeRt.Release();
                UnityEngine.Object.Destroy(_activeRt);
                _activeRt = null;
            }
            if (_activeReadTex != null)
            {
                UnityEngine.Object.Destroy(_activeReadTex);
                _activeReadTex = null;
            }
            if (_activeCamGo != null)
            {
                UnityEngine.Object.Destroy(_activeCamGo);
                _activeCamGo = null;
            }
        }

        private struct CaptureJob
        {
            public string FilePath;
            public string CacheId;
            public float X;
            public float Y;
        }

        private IEnumerator CaptureRoomSnapshotsRoutine(string expectedScene, TerrainAssetStore assets, bool proximityOnly, Vector2 heroPos)
        {
            if (!proximityOnly)
                yield return new WaitForSecondsRealtime(0.75f);

            var gm = GameManager.instance;
            if (gm == null || !gm.IsGameplayScene() || gm.IsInSceneTransition)
            {
                _activeRoutine = null;
                yield break;
            }

            string liveScene = SceneManager.GetActiveScene().name ?? "";
            if (!string.Equals(liveScene, expectedScene, StringComparison.OrdinalIgnoreCase))
            {
                _activeRoutine = null;
                yield break;
            }

            if (!assets.RoomByScene.TryGetValue(liveScene, out RoomRecord room) || room == null)
            {
                _activeRoutine = null;
                yield break;
            }

            EnsureSceneItemIndex(assets.Index);

            const float nearSq = 20f * 20f;
            var jobs = new List<CaptureJob>();
            if (room.Benches != null)
            {
                for (int i = 0; i < room.Benches.Count; i++)
                {
                    var b = room.Benches[i];
                    string key = MakeKey(room.RawScene, true, b.Name, b.Lx, b.Ly);
                    string cacheId = room.RawScene + "/" + key;
                    if (proximityOnly && (!_darkRetryPending.Contains(cacheId) || (new Vector2(b.Lx, b.Ly) - heroPos).sqrMagnitude > nearSq))
                        continue;
                    string path = GetFilePath(room.RawScene, key);
                    if (!string.IsNullOrEmpty(path) && !IsWriteInFlight(path) && !File.Exists(path))
                    {
                        jobs.Add(new CaptureJob
                        {
                            FilePath = path,
                            CacheId = cacheId,
                            X = b.Lx,
                            Y = b.Ly + 0.5f,
                        });
                    }
                }
            }

            if (_itemsByScene.TryGetValue(room.RawScene, out var sceneItems))
            {
                for (int i = 0; i < sceneItems.Count; i++)
                {
                    var it = sceneItems[i];
                    string key = MakeKey(it.RawScene, false, string.IsNullOrEmpty(it.Go) ? it.Name : it.Go, it.Lx, it.Ly);
                    string cacheId = it.RawScene + "/" + key;
                    if (proximityOnly && (!_darkRetryPending.Contains(cacheId) || (new Vector2(it.Lx, it.Ly) - heroPos).sqrMagnitude > nearSq))
                        continue;
                    string path = GetFilePath(it.RawScene, key);
                    if (!string.IsNullOrEmpty(path) && !IsWriteInFlight(path) && !File.Exists(path))
                    {
                        jobs.Add(new CaptureJob
                        {
                            FilePath = path,
                            CacheId = cacheId,
                            X = it.Lx,
                            Y = it.Ly + 0.2f,
                        });
                    }
                }
            }

            if (jobs.Count == 0)
            {
                _activeRoutine = null;
                yield break;
            }

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                _activeRoutine = null;
                yield break;
            }

            string dir = Path.GetDirectoryName(jobs[0].FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // Track off-screen GPU resources on instance fields so abrupt StopCoroutine() always cleans them up!
            CleanupActiveCaptureResources();
            _activeCamGo = new GameObject("SCM_OffscreenPreviewCam");
            _activeOffCam = _activeCamGo.AddComponent<Camera>();
            _activeOffCam.enabled = false;
            _activeOffCam.orthographic = mainCam.orthographic;
            _activeOffCam.orthographicSize = mainCam.orthographicSize * 0.65f;
            _activeOffCam.fieldOfView = Mathf.Clamp(mainCam.fieldOfView * 0.72f, 12f, 26f);
            _activeOffCam.nearClipPlane = mainCam.nearClipPlane;
            _activeOffCam.farClipPlane = Mathf.Max(mainCam.farClipPlane, 65f);
            _activeOffCam.clearFlags = mainCam.clearFlags;
            _activeOffCam.backgroundColor = mainCam.backgroundColor;
            _activeOffCam.cullingMask = mainCam.cullingMask & ~(1 << 5);

            _activeRt = new RenderTexture(PreviewW, PreviewH, 24, RenderTextureFormat.ARGB32);
            _activeRt.Create();
            _activeOffCam.targetTexture = _activeRt;
            _activeReadTex = new Texture2D(PreviewW, PreviewH, TextureFormat.RGB24, false);

            float camZ = mainCam.transform.position.z;
            int captured = 0;

            try
            {
                for (int i = 0; i < jobs.Count; i++)
                {
                    if (GameManager.instance == null || GameManager.instance.IsInSceneTransition ||
                        !string.Equals(SceneManager.GetActiveScene().name, liveScene, StringComparison.OrdinalIgnoreCase))
                        break;

                    // Spread shots across 2 frames to keep room-entry frame pacing smooth
                    yield return null;
                    yield return new WaitForEndOfFrame();

                    if (_activeCamGo == null || _activeOffCam == null || _activeRt == null || _activeReadTex == null)
                        break;

                    var job = jobs[i];
                    _activeCamGo.transform.position = new Vector3(job.X, job.Y, camZ);
                    _activeCamGo.transform.rotation = Quaternion.identity;

                    _activeOffCam.Render();
                    RenderTexture prevActive = RenderTexture.active;
                    RenderTexture.active = _activeRt;
                    _activeReadTex.ReadPixels(new Rect(0, 0, PreviewW, PreviewH), 0, 0, false);
                    _activeReadTex.Apply(false, false);
                    RenderTexture.active = prevActive;

                    try
                    {
                        Color32[] px = _activeReadTex.GetPixels32();
                        long lumaSum = 0;
                        int litCnt = 0;
                        for (int pi = 0; pi < px.Length; pi += 4)
                        {
                            int luma = (px[pi].r * 77 + px[pi].g * 150 + px[pi].b * 29) >> 8;
                            lumaSum += luma;
                            if (luma >= 22) litCnt++;
                        }
                        int samples = (px.Length + 3) / 4;
                        float meanLuma = samples > 0 ? (float)lumaSum / samples : 0f;
                        float litFrac = samples > 0 ? (float)litCnt / samples : 0f;

                        if (meanLuma < 14f || litFrac < 0.08f)
                        {
                            _darkRetryPending.Add(job.CacheId);
                            continue;
                        }

                        byte[] jpg = ImageConversion.EncodeToJPG(_activeReadTex, 84);
                        string targetPath = job.FilePath;
                        string cacheId = job.CacheId;
                        _darkRetryPending.Remove(cacheId);
                        _knownMissing.Remove(cacheId);
                        RemoveCacheEntry(cacheId);

                        lock (_diskWriteLock)
                        {
                            _pendingDiskWrites.Add(targetPath);
                        }
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            string tmpPath = targetPath + ".tmp";
                            try
                            {
                                File.WriteAllBytes(tmpPath, jpg);
                                if (File.Exists(targetPath)) File.Delete(targetPath);
                                File.Move(tmpPath, targetPath);
                            }
                            catch (Exception ex)
                            {
                                _log.LogDebug($"[实景预览] 后台写入缩略图失败 {targetPath}: {ex.Message}");
                                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch (IOException) { }
                            }
                            finally
                            {
                                lock (_diskWriteLock)
                                {
                                    _pendingDiskWrites.Remove(targetPath);
                                }
                            }
                        });
                        captured++;
                    }
                    catch (Exception ex)
                    {
                        _log.LogDebug($"[实景预览] 编码缩略图失败 {job.FilePath}: {ex.Message}");
                    }
                }
            }
            finally
            {
                CleanupActiveCaptureResources();
                _activeRoutine = null;
            }

            if (captured > 0)
            {
                _log.LogInfo(string.Format(CultureInfo.InvariantCulture, "[实景预览] 已无感抓拍房间 {0} 的 {1} 张实景缩略图。", liveScene, captured));
            }
        }

        public void Dispose()
        {
            StopActiveCapture();
            foreach (var kv in _texCache)
            {
                if (kv.Value.Texture != null) UnityEngine.Object.Destroy(kv.Value.Texture);
            }
            _texCache.Clear();
            _lruOrder.Clear();
            _knownMissing.Clear();
            _darkRetryPending.Clear();
            _itemsByScene.Clear();
            GC.SuppressFinalize(this);
        }
    }
}
