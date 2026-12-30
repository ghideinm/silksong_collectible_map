using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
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
        private readonly Dictionary<string, int> _pendingDiskWrites = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly object _diskWriteLock = new object();
        private int _clearGeneration;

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
            int purged = PreviewCaptureHelpers.MigrateLegacyDarkPreviews(_previewRootDir);
            if (purged > 0)
            {
                _log?.LogInfo($"[实景预览] 已清理 {purged} 张旧版黑幕遮挡缩略图，进入对应房间后将自动补拍。");
            }
        }

        public int ClearAllSnapshots()
        {
            StopActiveCapture();
            lock (_diskWriteLock)
            {
                Interlocked.Increment(ref _clearGeneration);
            }
            foreach (var kv in _texCache)
            {
                if (kv.Value.Texture != null) UnityEngine.Object.Destroy(kv.Value.Texture);
            }
            _texCache.Clear();
            _lruOrder.Clear();
            _knownMissing.Clear();
            _darkRetryPending.Clear();

            return PreviewCaptureHelpers.ClearSnapshotFiles(
                _previewRootDir,
                msg => _log?.LogDebug(msg));
        }

        public static void TransitionToLocal(TerrainIndex index, RoomRecord room, TransitionRecord tr, out float lx, out float ly)
        {
            if (index == null || room == null || tr == null)
            {
                lx = 0f;
                ly = 0f;
                return;
            }
            lx = Mathf.Clamp((tr.Mx + index.Ox) - room.Rx, 0f, room.Tw);
            ly = Mathf.Clamp(((index.ImgH - tr.My) + index.Oy) - room.Ry, 0f, room.Th);
        }

        public static string MakeExitKey(string rawScene, string targetLower, float lx, float ly)
        {
            string raw = $"{rawScene}|e|{targetLower}|{(int)Math.Round(lx * 10f, MidpointRounding.ToEven)}|{(int)Math.Round(ly * 10f, MidpointRounding.ToEven)}";
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < raw.Length; i++)
            {
                h ^= raw[i];
                h *= 1099511628211UL;
            }
            return $"e_{h:x16}";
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
                return _pendingDiskWrites.TryGetValue(filePath, out int count) && count > 0;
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

        private static readonly FieldInfo HeroVignetteField =
            typeof(HeroController).GetField("vignette", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly Type MaskerBaseType =
            typeof(HeroController).Assembly.GetType("MaskerBase");

        private static readonly FieldInfo MaskerListField =
            MaskerBaseType?.GetField("_maskerList", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly FieldInfo MaskerTypeField =
            MaskerBaseType?.GetField("type", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly Type RemaskerType =
            typeof(HeroController).Assembly.GetType("Remasker");

        private static readonly FieldInfo RemaskerInverseField =
            RemaskerType?.GetField("inverse", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly Type MaskerBlackoutType =
            typeof(HeroController).Assembly.GetType("MaskerBlackout");

        private static readonly FieldInfo ActiveBlackoutsField =
            MaskerBlackoutType?.GetField("_activeBlackouts", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly FieldInfo BlackoutSpriteField =
            MaskerBlackoutType?.GetField("spriteRenderer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly byte[] DimGammaLut = BuildGammaLut(0.72f);

        private static byte[] BuildGammaLut(float gamma)
        {
            var lut = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                lut[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(i / 255f, gamma) * 255f), 0, 255);
            }
            return lut;
        }

        private static bool IsFrameTooDark(float meanLuma, float litFrac)
        {
            // Silksong's solid terrain/walls are pure black, so corner items/exits naturally have
            // meanLuma ~3-14 and litFrac ~4-30%. Only reject genuinely occluded/blackout frames.
            return meanLuma < 1.5f || litFrac < 0.012f;
        }

        /// <summary>
        /// Collects all currently-enabled Hero renderers (Hornet sprite, effects, Vignette + black_solid skirts)
        /// and any Camera Vignette renderers. Hiding them strictly around the synchronous off-screen Render()
        /// causes zero main-screen flicker, keeps the player character out of preview thumbnails, and lets
        /// faraway items and exits capture cleanly on room entry.
        /// </summary>
        private static void CollectHiddenRenderers(Camera mainCam, List<Renderer> output, HashSet<Renderer> seen)
        {
            output.Clear();
            seen.Clear();

            void AddTreeRenderers(Transform root)
            {
                if (root == null) return;
                var renderers = root.GetComponentsInChildren<Renderer>(false);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r != null && r.enabled && seen.Add(r))
                        output.Add(r);
                }
            }

            void ScanVignetteByName(Transform root)
            {
                if (root == null) return;
                var all = root.GetComponentsInChildren<Transform>(false);
                for (int i = 0; i < all.Length; i++)
                {
                    var t = all[i];
                    if (t != null && t.name.Contains("vignette", StringComparison.OrdinalIgnoreCase))
                        AddTreeRenderers(t);
                }
            }

            var hc = HeroController.instance;
            if (hc != null)
            {
                if (HeroVignetteField != null)
                {
                    try
                    {
                        object v = HeroVignetteField.GetValue(hc);
                        if (v is Renderer vr && vr != null && vr.enabled && seen.Add(vr))
                            output.Add(vr);
                        else if (v is Component vc && vc != null)
                            AddTreeRenderers(vc.transform);
                        else if (v is GameObject vgo && vgo != null)
                            AddTreeRenderers(vgo.transform);
                    }
                    catch (Exception) { }
                }
                // Hide the entire Hero hierarchy (character, needle, particles, Vignette + black_solid) during off-screen render.
                // Cast to Component so Silksong.GameLibs' publicized private HeroController.transform field is never bound.
                AddTreeRenderers(((Component)hc).transform);
            }

            if (mainCam != null)
            {
                ScanVignetteByName(mainCam.transform);
                if (mainCam.transform.parent != null)
                    ScanVignetteByName(mainCam.transform.parent);
            }

            // Temporarily hide foreground secret-room blackout masks during off-screen capture ("spoiler" mode)
            // so concealed alcoves render cleanly on initial room entry without mutating fade state.
            try
            {
                if (MaskerListField?.GetValue(null) is IEnumerable maskers)
                {
                    foreach (object m in maskers)
                    {
                        if (!(m is Component mc) || mc == null || !mc.gameObject.activeInHierarchy)
                            continue;

                        int mType = MaskerTypeField != null
                            ? Convert.ToInt32(MaskerTypeField.GetValue(m), CultureInfo.InvariantCulture)
                            : 0;
                        bool isRemasker = RemaskerType != null && RemaskerType.IsInstanceOfType(m);
                        bool isInverse = isRemasker && RemaskerInverseField != null
                            && RemaskerInverseField.GetValue(m) is bool inv && inv;

                        if (PreviewCaptureHelpers.ShouldHideMasker(mType, isRemasker, isInverse))
                            AddTreeRenderers(mc.transform);
                    }
                }
            }
            catch (Exception) { }

            try
            {
                if (ActiveBlackoutsField?.GetValue(null) is IEnumerable blackouts)
                {
                    foreach (object b in blackouts)
                    {
                        if (!(b is Component bc) || bc == null || !bc.gameObject.activeInHierarchy)
                            continue;

                        if (BlackoutSpriteField?.GetValue(b) is Renderer sr && sr != null && sr.enabled && seen.Add(sr))
                            output.Add(sr);

                        AddTreeRenderers(bc.transform);
                    }
                }
            }
            catch (Exception) { }
        }

        private void RenderAndMeasure(Camera mainCam, List<Renderer> hiddenRenderers, HashSet<Renderer> hiddenSeen, out float meanLuma, out float litFrac)
        {
            CollectHiddenRenderers(mainCam, hiddenRenderers, hiddenSeen);
            for (int i = 0; i < hiddenRenderers.Count; i++)
            {
                if (hiddenRenderers[i] != null) hiddenRenderers[i].enabled = false;
            }
            try
            {
                _activeOffCam.Render();
            }
            finally
            {
                for (int i = 0; i < hiddenRenderers.Count; i++)
                {
                    if (hiddenRenderers[i] != null) hiddenRenderers[i].enabled = true;
                }
            }

            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = _activeRt;
            _activeReadTex.ReadPixels(new Rect(0, 0, PreviewW, PreviewH), 0, 0, false);
            _activeReadTex.Apply(false, false);
            RenderTexture.active = prevActive;

            Color32[] px = _activeReadTex.GetPixels32();
            long lumaSum = 0;
            int litCnt = 0;
            for (int pi = 0; pi < px.Length; pi += 4)
            {
                int luma = (px[pi].r * 77 + px[pi].g * 150 + px[pi].b * 29) >> 8;
                lumaSum += luma;
                if (luma >= 18) litCnt++;
            }
            int samples = (px.Length + 3) / 4;
            meanLuma = samples > 0 ? (float)lumaSum / samples : 0f;
            litFrac = samples > 0 ? (float)litCnt / samples : 0f;
        }

        private void ApplyDimGammaLift()
        {
            Color32[] px = _activeReadTex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                px[i].r = DimGammaLut[px[i].r];
                px[i].g = DimGammaLut[px[i].g];
                px[i].b = DimGammaLut[px[i].b];
            }
            _activeReadTex.SetPixels32(px);
            _activeReadTex.Apply(false, false);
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

            if (room.Transitions != null && assets.Index != null)
            {
                var seenExitMap = new List<Vector2>(room.Transitions.Count);
                for (int i = 0; i < room.Transitions.Count; i++)
                {
                    var tr = room.Transitions[i];
                    if (string.IsNullOrEmpty(tr.TargetLower)) continue;
                    bool tooClose = false;
                    for (int e = 0; e < seenExitMap.Count; e++)
                    {
                        float dx = seenExitMap[e].x - tr.Mx;
                        float dy = seenExitMap[e].y - tr.My;
                        if (dx * dx + dy * dy < 12f * 12f) { tooClose = true; break; }
                    }
                    if (tooClose) continue;
                    seenExitMap.Add(new Vector2(tr.Mx, tr.My));

                    TransitionToLocal(assets.Index, room, tr, out float lx, out float ly);
                    string key = MakeExitKey(room.RawScene, tr.TargetLower, lx, ly);
                    string cacheId = room.RawScene + "/" + key;
                    if (proximityOnly && (!_darkRetryPending.Contains(cacheId) || (new Vector2(lx, ly) - heroPos).sqrMagnitude > nearSq))
                        continue;
                    string path = GetFilePath(room.RawScene, key);
                    if (!string.IsNullOrEmpty(path) && !IsWriteInFlight(path) && !File.Exists(path))
                    {
                        // Nudge camera slightly inward from room edges so 16:9 snapshot frames the gate/wall/ledge clearly
                        float cx = room.Tw > 12f ? Mathf.Clamp(lx, 6f, room.Tw - 6f) : lx;
                        float cy = room.Th > 8f ? Mathf.Clamp(ly, 4f, room.Th - 4f) : ly;
                        jobs.Add(new CaptureJob
                        {
                            FilePath = path,
                            CacheId = cacheId,
                            X = cx,
                            Y = cy,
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
            int liftedCount = 0;
            int darkSkipped = 0;
            var hiddenRenderers = new List<Renderer>(32);
            var hiddenSeen = new HashSet<Renderer>();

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

                    try
                    {
                        RenderAndMeasure(mainCam, hiddenRenderers, hiddenSeen, out float meanLuma, out float litFrac);

                        if (IsFrameTooDark(meanLuma, litFrac))
                        {
                            _darkRetryPending.Add(job.CacheId);
                            darkSkipped++;
                            continue;
                        }

                        // Gently lift midtones on dim corner/cave captures while preserving pure-black terrain silhouettes
                        if (meanLuma < 12f)
                        {
                            ApplyDimGammaLift();
                            liftedCount++;
                        }

                        byte[] jpg = ImageConversion.EncodeToJPG(_activeReadTex, 84);
                        string targetPath = job.FilePath;
                        string cacheId = job.CacheId;
                        _darkRetryPending.Remove(cacheId);
                        _knownMissing.Remove(cacheId);
                        RemoveCacheEntry(cacheId);

                        int writeGen;
                        lock (_diskWriteLock)
                        {
                            writeGen = Volatile.Read(ref _clearGeneration);
                            _pendingDiskWrites.TryGetValue(targetPath, out int activeCount);
                            _pendingDiskWrites[targetPath] = activeCount + 1;
                        }
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try
                            {
                                PreviewCaptureHelpers.WriteSnapshotIfGenerationCurrent(
                                    targetPath,
                                    jpg,
                                    writeGen,
                                    () => Volatile.Read(ref _clearGeneration),
                                    commitLock: _diskWriteLock,
                                    onError: ex => _log?.LogDebug($"[实景预览] 后台写入缩略图失败 {targetPath}: {ex.Message}"));
                            }
                            finally
                            {
                                lock (_diskWriteLock)
                                {
                                    if (_pendingDiskWrites.TryGetValue(targetPath, out int activeCount))
                                    {
                                        if (activeCount <= 1)
                                            _pendingDiskWrites.Remove(targetPath);
                                        else
                                            _pendingDiskWrites[targetPath] = activeCount - 1;
                                    }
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

            if (captured > 0 || darkSkipped > 0)
            {
                _log.LogInfo(string.Format(
                    CultureInfo.InvariantCulture,
                    "[实景预览] 房间 {0} 抓拍完成: 成功 {1} 张 (其中暗部提亮 {2} 张), 仍被黑幕遮挡待靠近补拍 {3} 张。",
                    liveScene, captured, liftedCount, darkSkipped));
            }
        }

        public void Dispose()
        {
            StopActiveCapture();
            lock (_diskWriteLock)
            {
                Interlocked.Increment(ref _clearGeneration);
            }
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

    internal static class PreviewCaptureHelpers
    {
        internal const string PreviewSchemaVersion = "2";
        internal const long LegacyDarkThresholdBytes = 3000;

        /// <summary>
        /// Writes a captured JPG snapshot to a temporary file outside <paramref name="commitLock"/>,
        /// then validates that the clear generation has not advanced before atomically committing it
        /// into <paramref name="targetPath"/>. Cleans up any temporary file if the generation is stale
        /// or an I/O error occurs.
        /// </summary>
        internal static bool WriteSnapshotIfGenerationCurrent(
            string targetPath,
            byte[] jpg,
            int expectedGen,
            Func<int> readCurrentGen,
            object commitLock = null,
            Action<Exception> onError = null,
            Action afterTempWrite = null)
        {
            if (string.IsNullOrEmpty(targetPath) || jpg == null || readCurrentGen == null)
                return false;

            if (readCurrentGen() != expectedGen)
                return false;

            string tmpPath = $"{targetPath}.{Guid.NewGuid().ToString("N").Substring(0, 8)}.tmp";
            try
            {
                File.WriteAllBytes(tmpPath, jpg);
                afterTempWrite?.Invoke();

                bool committed = false;
                if (commitLock != null)
                {
                    lock (commitLock)
                    {
                        if (readCurrentGen() == expectedGen)
                        {
                            CommitTempFile(tmpPath, targetPath);
                            committed = true;
                        }
                    }
                }
                else if (readCurrentGen() == expectedGen)
                {
                    CommitTempFile(tmpPath, targetPath);
                    committed = true;
                }

                if (!committed)
                {
                    TryDeleteFile(tmpPath);
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                onError?.Invoke(ex);
                TryDeleteFile(tmpPath);
                return false;
            }
        }

        private static void CommitTempFile(string tmpPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tmpPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                    return;
                }
                catch (PlatformNotSupportedException)
                {
                }
                catch (FileNotFoundException)
                {
                    if (!File.Exists(tmpPath))
                        throw;
                }
                catch (IOException)
                {
                    if (!File.Exists(tmpPath))
                        throw;
                }

                if (File.Exists(targetPath))
                    File.Delete(targetPath);
            }

            File.Move(tmpPath, targetPath);
        }

        private static void TryDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        /// <summary>
        /// Deletes cached <c>*.jpg</c> previews, residual <c>*.tmp</c> staging files, and empty scene
        /// directories under <paramref name="previewRootDir"/>, returning the number of deleted JPGs.
        /// </summary>
        internal static int ClearSnapshotFiles(string previewRootDir, Action<string> onDebugLog = null)
        {
            int deleted = 0;
            if (string.IsNullOrEmpty(previewRootDir) || !Directory.Exists(previewRootDir))
                return 0;

            try
            {
                foreach (string file in Directory.GetFiles(previewRootDir, "*.jpg", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.Delete(file);
                        deleted++;
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                foreach (string tmpFile in Directory.GetFiles(previewRootDir, "*.tmp", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.Delete(tmpFile);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                foreach (string dir in Directory.GetDirectories(previewRootDir))
                {
                    try
                    {
                        if (Directory.GetFiles(dir).Length == 0 && Directory.GetDirectories(dir).Length == 0)
                            Directory.Delete(dir, false);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
            catch (IOException ex)
            {
                onDebugLog?.Invoke($"[实景预览] 清理缩略图目录跳过: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                onDebugLog?.Invoke($"[实景预览] 清理缩略图目录跳过: {ex.Message}");
            }

            return deleted;
        }

        /// <summary>
        /// Returns true when a MaskerBase instance should be hidden during off-screen preview capture
        /// (<c>MaskerBase.Types.Mask == 0</c>, excluding inverse <c>Remasker</c> lighting effects).
        /// </summary>
        internal static bool ShouldHideMasker(int maskerType, bool isRemasker, bool isInverse)
        {
            return maskerType == 0 && !(isRemasker && isInverse);
        }

        /// <summary>
        /// One-time cleanup of legacy tiny (&lt; 3000 B) JPG previews that were captured behind
        /// secret-room blackout masks before mask hiding was introduced, gated by <c>.preview_schema</c>.
        /// </summary>
        internal static int MigrateLegacyDarkPreviews(string previewRootDir)
        {
            if (string.IsNullOrEmpty(previewRootDir) || !Directory.Exists(previewRootDir))
                return 0;

            string markerPath = Path.Combine(previewRootDir, ".preview_schema");
            try
            {
                if (File.Exists(markerPath) &&
                    string.Equals(File.ReadAllText(markerPath).Trim(), PreviewSchemaVersion, StringComparison.Ordinal))
                {
                    return 0;
                }
            }
            catch (IOException) { }

            int deleted = 0;
            try
            {
                foreach (string file in Directory.GetFiles(previewRootDir, "*.jpg", SearchOption.AllDirectories))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if (fi.Exists && fi.Length < LegacyDarkThresholdBytes)
                        {
                            fi.Delete();
                            deleted++;
                        }
                    }
                    catch (IOException) { }
                }
                File.WriteAllText(markerPath, PreviewSchemaVersion);
            }
            catch (IOException) { }

            return deleted;
        }
    }
}
