using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public enum TeleportMode
    {
        Off = 0,         // 关闭传送
        BenchesOnly = 1, // 默认：仅允许传送到长椅
        AllIcons = 2     // 允许传送到所有图标（长椅 + 收集物）
    }

    public class TerrainIndex
    {
        [JsonProperty("catalogHash")] public string CatalogHash;
        [JsonProperty("imgW")] public int ImgW;
        [JsonProperty("imgH")] public int ImgH;
        [JsonProperty("ox")] public int Ox;
        [JsonProperty("oy")] public int Oy;
        [JsonProperty("rooms")] public List<RoomRecord> Rooms = new List<RoomRecord>();
        [JsonProperty("zones")] public List<ZoneLabelRecord> Zones = new List<ZoneLabelRecord>();
        [JsonProperty("panels")] public List<PanelRecord> Panels = new List<PanelRecord>();
        [JsonProperty("items")] public List<ItemRecord> Items = new List<ItemRecord>();
    }

    public class RoomRecord
    {
        [JsonProperty("id")] public int Id;
        [JsonProperty("s")] public string SceneLower;
        [JsonProperty("rawScene")] public string RawScene;
        [JsonProperty("zh")] public string Zh;
        [JsonProperty("en")] public string En;
        [JsonProperty("rx")] public int Rx;
        [JsonProperty("ry")] public int Ry;
        [JsonProperty("x")] public int X;
        [JsonProperty("y")] public int Y;
        [JsonProperty("w")] public int W;
        [JsonProperty("h")] public int H;
        [JsonProperty("tw")] public int Tw;
        [JsonProperty("th")] public int Th;
        [JsonProperty("entryGate")] public string EntryGate;
        [JsonProperty("isMain")] public bool IsMain;
        [JsonProperty("benches")] public List<BenchRecord> Benches = new List<BenchRecord>();
    }

    public class BenchRecord
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("lx")] public float Lx;
        [JsonProperty("ly")] public float Ly;
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("safeX")] public float SafeX;
        [JsonProperty("safeY")] public float SafeY;
    }

    public class ZoneLabelRecord
    {
        [JsonProperty("zh")] public string Zh;
        [JsonProperty("en")] public string En;
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("r")] public byte R;
        [JsonProperty("g")] public byte G;
        [JsonProperty("b")] public byte B;
    }

    public class PanelRecord
    {
        [JsonProperty("zh")] public string Zh;
        [JsonProperty("en")] public string En;
        [JsonProperty("x")] public int X;
        [JsonProperty("y")] public int Y;
        [JsonProperty("w")] public int W;
        [JsonProperty("h")] public int H;
    }

    public class ItemRecord
    {
        [JsonProperty("rid")] public int Rid;
        [JsonProperty("s")] public string SceneLower;
        [JsonProperty("rawScene")] public string RawScene;
        [JsonProperty("cat")] public string Cat;
        [JsonProperty("name")] public string Name;
        [JsonProperty("go")] public string Go;
        [JsonProperty("act")] public string Act;
        [JsonProperty("lx")] public float Lx;
        [JsonProperty("ly")] public float Ly;
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("safeX")] public float SafeX;
        [JsonProperty("safeY")] public float SafeY;
        [JsonProperty("track")] public TrackRecord Track;
        [JsonProperty("conds")] public List<ConditionRecord> Conds;
    }

    public class TrackRecord
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("scene")] public string Scene;
        [JsonProperty("id")] public string Id;
        [JsonProperty("ids")] public List<string> Ids;
        [JsonProperty("field")] public string Field;
        [JsonProperty("itemName")] public string ItemName;
        [JsonProperty("mode")] public string Mode;
        [JsonProperty("doneVal")] public int DoneVal;
    }

    public class ConditionRecord
    {
        [JsonProperty("negate")] public bool Negate;
        [JsonProperty("groups")] public List<List<PdTestRecord>> Groups;
    }

    public class PdTestRecord
    {
        [JsonProperty("field")] public string Field;
        [JsonProperty("type")] public int Type;
        [JsonProperty("numType")] public int NumType;
        [JsonProperty("boolVal")] public bool BoolVal;
        [JsonProperty("intVal")] public int IntVal;
        [JsonProperty("strVal")] public string StrVal;
    }

    public struct MapPinTarget
    {
        public bool IsBench;
        public string RawScene;
        public string SceneLower;
        public string EntryGate;
        public string Title;
        public string Subtitle;
        public string Cat;
        public float Mx;
        public float My;
        public float SafeX;
        public float SafeY;
        public Sprite Sprite;
        public Color Tint;
        public float ScreenX;
        public float ScreenY;
    }

    /// <summary>
    /// Manages loading terrain_full.png + room_owner.rle + terrain_index.json
    /// and pixel-accurate L-shaped per-room Fog of War texture rebaking.
    /// </summary>
    public class TerrainAssetStore : IDisposable
    {
        public TerrainIndex Index { get; private set; }
        public Dictionary<string, RoomRecord> RoomByScene { get; } = new Dictionary<string, RoomRecord>(StringComparer.OrdinalIgnoreCase);
        public Texture2D DisplayTexture { get; private set; }
        public bool IsLoaded { get; private set; }
        public bool CatalogHashMismatch { get; private set; }

        private Color32[] _fullPixels;
        private Color32[] _workPixels;
        private ushort[] _roomOwner; // Unity bottom-to-top pixel order, 0=void, 1..N = roomId+1
        private int _texW;
        private int _texH;
        private ulong _lastFogSignature;
        private float _lastDimFactor = -1f;

        public bool Load(string dataDir, ManualLogSource log)
        {
            try
            {
                CatalogHashMismatch = false;
                string idxPath = Path.Combine(dataDir, "terrain_index.json");
                string pngPath = Path.Combine(dataDir, "terrain_full.png");
                string rlePath = Path.Combine(dataDir, "room_owner.rle");

                if (!File.Exists(idxPath) || !File.Exists(pngPath) || !File.Exists(rlePath))
                {
                    log.LogError($"[真实地形地图] 缺少运行底包文件，请检查目录: {dataDir}");
                    return false;
                }

                Index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(idxPath));
                RoomByScene.Clear();
                if (Index?.Rooms != null)
                {
                    foreach (var r in Index.Rooms)
                    {
                        if (!string.IsNullOrEmpty(r.SceneLower)) RoomByScene[r.SceneLower] = r;
                        if (!string.IsNullOrEmpty(r.RawScene)) RoomByScene[r.RawScene] = r;
                    }
                }

                // Check game catalog.hash fingerprint
                try
                {
                    string catHashPath = Path.Combine(Application.streamingAssetsPath, "aa", "catalog.hash");
                    if (File.Exists(catHashPath) && !string.IsNullOrEmpty(Index.CatalogHash))
                    {
                        string liveHash = File.ReadAllText(catHashPath).Trim();
                        if (!string.Equals(liveHash, Index.CatalogHash, StringComparison.OrdinalIgnoreCase))
                        {
                            CatalogHashMismatch = true;
                            log.LogWarning($"[真实地形地图] 检测到游戏资源版本变化 (缓存={Index.CatalogHash}, 当前={liveHash})，建议重建底包缓存。");
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.LogDebug($"[真实地形地图] 读取 catalog.hash 跳过: {ex.Message}");
                }

                // Decode PNG
                byte[] pngBytes = File.ReadAllBytes(pngPath);
                var rawTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(rawTex, pngBytes, false))
                {
                    log.LogError("[真实地形地图] 解析 terrain_full.png 失败！");
                    UnityEngine.Object.Destroy(rawTex);
                    return false;
                }

                _texW = rawTex.width;
                _texH = rawTex.height;
                _fullPixels = rawTex.GetPixels32();
                _workPixels = new Color32[_fullPixels.Length];
                Array.Copy(_fullPixels, _workPixels, _fullPixels.Length);

                if (DisplayTexture != null)
                {
                    UnityEngine.Object.Destroy(DisplayTexture);
                }
                DisplayTexture = rawTex;
                DisplayTexture.filterMode = FilterMode.Point;
                DisplayTexture.wrapMode = TextureWrapMode.Clamp;

                // Decode room_owner.rle
                using (var fs = File.OpenRead(rlePath))
                using (var br = new BinaryReader(fs))
                {
                    int rw = (int)br.ReadUInt32();
                    int rh = (int)br.ReadUInt32();
                    int total = rw * rh;
                    if (rw != _texW || rh != _texH)
                    {
                        log.LogWarning($"[真实地形地图] RLE 尺寸 ({rw}x{rh}) 与 PNG ({_texW}x{_texH}) 不一致，跳过迷雾掩码。");
                        _roomOwner = null;
                    }
                    else
                    {
                        _roomOwner = new ushort[total];
                        int pos = 0;
                        while (pos < total && fs.Position < fs.Length)
                        {
                            int cnt = br.ReadUInt16();
                            ushort val = br.ReadUInt16();
                            int end = Math.Min(total, pos + cnt);
                            for (int i = pos; i < end; i++) _roomOwner[i] = val;
                            pos = end;
                        }
                    }
                }

                _lastFogSignature = ulong.MaxValue;
                IsLoaded = true;
                log.LogInfo($"[真实地形地图] 底包加载成功: {_texW}x{_texH}, {Index.Rooms.Count} 房间, {Index.Items.Count} 收集物。");
                return true;
            }
            catch (Exception ex)
            {
                log.LogError($"[真实地形地图] 加载底包异常: {ex}");
                return false;
            }
        }

        /// <summary>
        /// Rebakes DisplayTexture with TRUE ALPHA TRANSPARENCY so empty void/rock is fully transparent (alpha=0),
        /// explored rooms are vivid & slightly translucent, and unvisited/unowned rooms are sleek semi-transparent outlines.
        /// This lets both Quick Map and Full Inventory Map blend seamlessly over Silksong's native backdrops!
        /// </summary>
        public void UpdateFogTexture(bool[] roomBright, float dimFactor, bool force = false)
        {
            if (!IsLoaded || _roomOwner == null || _fullPixels == null || roomBright == null) return;

            // Fast FNV-1a signature over roomBright
            ulong sig = 14695981039346656037UL;
            for (int i = 0; i < roomBright.Length; i++)
            {
                sig ^= roomBright[i] ? 1UL : 0UL;
                sig *= 1099511628211UL;
            }

            if (!force && sig == _lastFogSignature && Mathf.Abs(dimFactor - _lastDimFactor) < 0.005f)
                return;

            _lastFogSignature = sig;
            _lastDimFactor = dimFactor;

            byte dimAlpha = (byte)Mathf.Clamp(Mathf.RoundToInt(dimFactor * 235f), 0, 235);
            const byte brightAlpha = 238;
            int n = _fullPixels.Length;
            int rCount = roomBright.Length;
            var full = _fullPixels;
            var work = _workPixels;
            var owner = _roomOwner;

            for (int i = 0; i < n; i++)
            {
                int oid = owner[i];
                if (oid == 0)
                {
                    // Transparent void outside rooms (keep subtle panel frame lines if visibly brighter than background)
                    Color32 c = full[i];
                    if (c.r > 45 || c.g > 55 || c.b > 75)
                        work[i] = new Color32(c.r, c.g, c.b, 110);
                    else
                        work[i] = new Color32(0, 0, 0, 0);
                    continue;
                }

                int rid = oid - 1;
                Color32 fc = full[i];
                if (rid < rCount && roomBright[rid])
                {
                    work[i] = new Color32(fc.r, fc.g, fc.b, brightAlpha);
                }
                else
                {
                    // True semi-transparent terrain outline for unvisited / unowned rooms
                    work[i] = new Color32(fc.r, fc.g, fc.b, dimAlpha);
                }
            }

            DisplayTexture.SetPixels32(work);
            DisplayTexture.Apply(false, false);
        }

        public void Dispose()
        {
            if (DisplayTexture != null)
            {
                UnityEngine.Object.Destroy(DisplayTexture);
                DisplayTexture = null;
            }
            _fullPixels = null;
            _workPixels = null;
            _roomOwner = null;
            IsLoaded = false;
            GC.SuppressFinalize(this);
        }
    }
}
