using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public enum MapResolutionScale
    {
        Scale1x = 1, // 1x 轻量分块（<=4096px/块）
        Scale2x = 2, // 2x 高清分块（<=4096px/块，默认推荐）
        Scale3x = 3  // 3x 超清分块（<=4096px/块，最高细节）
    }

    public class TerrainTileRecord
    {
        [JsonProperty("row")] public int Row;
        [JsonProperty("col")] public int Col;
        [JsonProperty("x")] public int X;
        [JsonProperty("y")] public int Y;
        [JsonProperty("w")] public int W;
        [JsonProperty("h")] public int H;
        [JsonProperty("file")] public string File;
    }

    public class LoadedTerrainTile
    {
        public int Row;
        public int Col;
        public int X; // 1x logical X (top-down)
        public int Y; // 1x logical Y (top-down)
        public int W; // 1x logical width
        public int H; // 1x logical height
        public Texture2D Texture;
    }

    public class TerrainIndex
    {
        [JsonProperty("schemaVersion")] public int SchemaVersion = 1;
        [JsonProperty("catalogHash")] public string CatalogHash;
        [JsonProperty("tileScale")] public int TileScale = 1;
        [JsonProperty("imgW")] public int ImgW;
        [JsonProperty("imgH")] public int ImgH;
        [JsonProperty("ox")] public int Ox;
        [JsonProperty("oy")] public int Oy;
        [JsonProperty("tiles")] public List<TerrainTileRecord> Tiles = new List<TerrainTileRecord>();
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
        [JsonProperty("transitions")] public List<TransitionRecord> Transitions = new List<TransitionRecord>();
        [JsonProperty("facilities")] public List<FacilityRecord> Facilities = new List<FacilityRecord>();
        [JsonProperty("barriers", NullValueHandling = NullValueHandling.Ignore)] public List<DynamicBarrierRecord> Barriers;
        [JsonProperty("fishingSpots", NullValueHandling = NullValueHandling.Ignore)] public List<FishingSpotRecord> FishingSpots;
        [JsonProperty("wishSources", NullValueHandling = NullValueHandling.Ignore)] public List<WishTargetSourceRecord> WishSources;
    }

    public class FishingCatchEntry
    {
        [JsonProperty("id")] public string ItemName;
        [JsonProperty("lure")] public int RequiredLureType;
        [JsonProperty("persist")] public bool IsPersistent;
    }

    public class FishingSpotRecord
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("lx")] public float Lx;
        [JsonProperty("ly")] public float Ly;
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("safeX")] public float SafeX;
        [JsonProperty("safeY")] public float SafeY;
        [JsonProperty("lure")] public int RequiredLureType;
        [JsonProperty("catches", NullValueHandling = NullValueHandling.Ignore)] public List<FishingCatchEntry> Catches;
        [JsonProperty("pTrack", NullValueHandling = NullValueHandling.Ignore)] public TrackRecord PersistentTrack;
    }

    public class WishTargetSourceRecord
    {
        [JsonProperty("kind")] public string Kind; // "journal" | "quest_drop" | "item_drop"
        [JsonProperty("key")] public string Key;   // EnemyJournalRecord, FullQuestBase, or CollectableItem asset name
        [JsonProperty("count")] public int Count;
        [JsonProperty("lx")] public float Lx;
        [JsonProperty("ly")] public float Ly;
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("safeX")] public float SafeX;
        [JsonProperty("safeY")] public float SafeY;
        [JsonProperty("track", NullValueHandling = NullValueHandling.Ignore)] public TrackRecord Track;
        [JsonProperty("conds", NullValueHandling = NullValueHandling.Ignore)] public List<ConditionRecord> Conds;
    }

    public class DynamicBarrierRecord
    {
        [JsonProperty("kind")] public string Kind; // "breakable" | "gate"
        [JsonProperty("mx0")] public float Mx0;
        [JsonProperty("my0")] public float My0;
        [JsonProperty("mx1")] public float Mx1;
        [JsonProperty("my1")] public float My1;
        [JsonProperty("tracked")] public bool Tracked;
        [JsonProperty("track", NullValueHandling = NullValueHandling.Ignore)] public TrackRecord Track;
        [JsonProperty("conds", NullValueHandling = NullValueHandling.Ignore)] public List<ConditionRecord> Conds;
    }

    public struct DynamicBarrierMarker
    {
        public float Mx0;
        public float My0;
        public float Mx1;
        public float My1;
        public bool IsBreakable;
        public bool IsTracked;
        public float FogAlpha;
    }

    public class FacilityRecord
    {
        [JsonProperty("kind")] public string Kind; // "shop" | "spa" | "boat"
        [JsonProperty("name")] public string Name;
        [JsonProperty("lx")] public float Lx;
        [JsonProperty("ly")] public float Ly;
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("safeX")] public float SafeX;
        [JsonProperty("safeY")] public float SafeY;
        [JsonProperty("conds")] public List<ConditionRecord> Conds = new List<ConditionRecord>();
    }

    public class TransitionRecord
    {
        [JsonProperty("mx")] public float Mx;
        [JsonProperty("my")] public float My;
        [JsonProperty("target")] public string TargetLower;
        [JsonProperty("targetRaw")] public string TargetRaw;
        [JsonProperty("isDoor")] public bool IsDoor;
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
        [JsonProperty("conds", NullValueHandling = NullValueHandling.Ignore)] public List<ConditionRecord> Conds;
        [JsonIgnore] public string PreviewKey;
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
        [JsonIgnore] public string PreviewKey;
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
        public bool IsQuest;
        public bool IsPoi;
        public bool IsPlayerMarker;
        public int MarkerColorIndex;
        public int MarkerListIndex;
        public bool IsCocoon;
        public bool IsExit;
        public bool IsCollected;
        public int CollectedSubCount;
        public int TotalSubCount;
        public bool HasPrecomputedSafeSpot;
        public string Key; // Unique stable key for preview snapshot caching (e.g. "bench_0" or item Go/Id)
        public string RawScene;
        public string SceneLower;
        public string EntryGate;
        public string Title;
        public string Subtitle;
        public string Cat;
        public float Lx;
        public float Ly;
        public float Mx;
        public float My;
        public float SafeX;
        public float SafeY;
        public Sprite Sprite;
        public Color Tint;
        public float ScreenX;
        public float ScreenY;
    }

    public struct UnexploredExitMarker
    {
        public float Mx;
        public float My;
        public float Lx;
        public float Ly;
        public float SafeX;
        public float SafeY;
        public bool IsDoor;
        public string RawScene;
        public string SceneLower;
        public string EntryGate;
        public string PreviewKey;
        public string TargetScene;
        public string TargetLabel;
    }

    public struct RoomConnectorEdge
    {
        public float Ax;
        public float Ay;
        public float Bx;
        public float By;
    }

    public struct TrailPoint
    {
        public float Mx;
        public float My;
        public bool BreakSegment;
    }

    /// <summary>
    /// Manages loading 1x/2x/3x static tiled terrain PNGs + 1x room_owner.rle + terrain_index.json,
    /// plus a lightweight 1x Alpha8 GPU FogMaskTexture (~24 MB, &lt; 3 ms updates) for SoftMask rendering.
    /// </summary>
    public class TerrainAssetStore : IDisposable
    {
        public TerrainIndex Index { get; private set; }
        public Dictionary<string, RoomRecord> RoomByScene { get; } = new Dictionary<string, RoomRecord>(StringComparer.OrdinalIgnoreCase);
        public List<LoadedTerrainTile> Tiles { get; } = new List<LoadedTerrainTile>();
        public Texture2D FogMaskTexture { get; private set; }
        public int FogVersion { get; private set; }
        public Texture2D DisplayTexture { get; private set; } // Legacy 1x fallback when single tile
        public int LoadedScale { get; private set; } = 1;
        public bool IsLoaded { get; private set; }
        public bool CatalogHashMismatch { get; private set; }
        public bool SchemaMismatch { get; private set; }

        private byte[] _fogAlpha;
        private byte[] _panelMask; // 1 for subtle inset panel border lines in void (owner == 0)
        private ushort[] _roomOwner; // Unity bottom-to-top 1x pixel order, 0=void, 1..N = roomId+1
        private int _texW;
        private int _texH;
        private ulong _lastFogSignature;
        private float _lastUnvisitedOpacity = -1f;
        private float _lastUnmappedOpacity = -1f;

        public bool Load(string dataDir, ManualLogSource log)
        {
            try
            {
                DisposeTextures();
                CatalogHashMismatch = false;
                SchemaMismatch = false;
                string idxPath = Path.Combine(dataDir, "terrain_index.json");
                string rlePath = Path.Combine(dataDir, "room_owner.rle");

                if (!File.Exists(idxPath) || !File.Exists(rlePath))
                {
                    log.LogError($"[真实地形地图] 缺少运行底包文件，请检查目录: {dataDir}");
                    return false;
                }

                Index = JsonConvert.DeserializeObject<TerrainIndex>(File.ReadAllText(idxPath));
                if (Index == null || Index.ImgW <= 0 || Index.ImgH <= 0)
                {
                    log.LogError("[真实地形地图] terrain_index.json 格式无效！");
                    return false;
                }

                RoomByScene.Clear();
                if (Index.Rooms != null)
                {
                    foreach (var r in Index.Rooms)
                    {
                        if (!string.IsNullOrEmpty(r.SceneLower)) RoomByScene[r.SceneLower] = r;
                        if (!string.IsNullOrEmpty(r.RawScene)) RoomByScene[r.RawScene] = r;
                        if (r.Benches != null)
                        {
                            for (int b = 0; b < r.Benches.Count; b++)
                            {
                                var bench = r.Benches[b];
                                bench.PreviewKey = PreviewCaptureService.MakeKey(r.RawScene, true, bench.Name, bench.Lx, bench.Ly);
                            }
                        }
                    }
                }
                if (Index.Items != null)
                {
                    for (int i = 0; i < Index.Items.Count; i++)
                    {
                        var it = Index.Items[i];
                        it.PreviewKey = PreviewCaptureService.MakeKey(it.RawScene, false, string.IsNullOrEmpty(it.Go) ? it.Name : it.Go, it.Lx, it.Ly);
                    }
                }
                SchemaMismatch = Index.SchemaVersion < TerrainCacheBuilder.CurrentSchemaVersion;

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

                _texW = Index.ImgW;
                _texH = Index.ImgH;
                LoadedScale = Math.Max(1, Index.TileScale);

                // Load tile list (new tiled 1x/2x/3x format, or legacy single terrain_full.png)
                var tileSpecs = (Index.Tiles != null && Index.Tiles.Count > 0)
                    ? Index.Tiles
                    : new List<TerrainTileRecord>
                    {
                        new TerrainTileRecord { Row = 0, Col = 0, X = 0, Y = 0, W = _texW, H = _texH, File = "terrain_full.png" }
                    };

                foreach (var ts in tileSpecs)
                {
                    string tPath = Path.Combine(dataDir, ts.File);
                    if (!File.Exists(tPath))
                    {
                        log.LogError($"[真实地形地图] 缺少分块纹理文件: {tPath}");
                        DisposeTextures();
                        return false;
                    }
                    byte[] pngBytes = File.ReadAllBytes(tPath);
                    var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (!ImageConversion.LoadImage(tex, pngBytes, true)) // markNonReadable=true -> frees CPU shadow RAM!
                    {
                        log.LogError($"[真实地形地图] 解析分块纹理失败: {tPath}");
                        UnityEngine.Object.Destroy(tex);
                        DisposeTextures();
                        return false;
                    }
                    tex.filterMode = FilterMode.Point;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    Tiles.Add(new LoadedTerrainTile
                    {
                        Row = ts.Row,
                        Col = ts.Col,
                        X = ts.X,
                        Y = ts.Y,
                        W = ts.W,
                        H = ts.H,
                        Texture = tex
                    });
                }

                DisplayTexture = Tiles.Count > 0 ? Tiles[0].Texture : null;

                // Decode 1x room_owner.rle (bottom-to-top Unity texture order)
                int total = _texW * _texH;
                using (var fs = File.OpenRead(rlePath))
                {
                    _roomOwner = FogMaskCodec.DecodeRoomOwnerRle(fs, _texW, _texH, out int rw, out int rh);
                    if (_roomOwner == null)
                    {
                        log.LogWarning($"[真实地形地图] RLE 尺寸 ({rw}x{rh}) 与索引 ({_texW}x{_texH}) 不一致，跳过迷雾掩码。");
                    }
                }

                // Pre-mark inset panel border lines so they stay softly visible in transparent void
                _panelMask = new byte[total];
                if (Index.Panels != null)
                {
                    foreach (var pb in Index.Panels)
                    {
                        FogMaskCodec.MarkPanelOutline(_panelMask, _texW, _texH, pb.X, pb.Y, pb.X + pb.W, pb.Y + pb.H, 2);
                    }
                }

                // Create lightweight 1x Alpha8 FogMaskTexture (24 MB total, < 3 ms CPU->GPU upload!)
                int gpuMaxTex = SystemInfo.maxTextureSize;
                if (gpuMaxTex > 0 && (_texW > gpuMaxTex || _texH > gpuMaxTex))
                {
                    log.LogWarning($"[真实地形地图] 迷雾纹理 {_texW}x{_texH} 超出当前 GPU 上限 ({gpuMaxTex})，跳过迷雾遮罩以防渲染异常。");
                    FogMaskTexture = null;
                }
                else
                {
                    _fogAlpha = new byte[total];
                    FogMaskTexture = new Texture2D(_texW, _texH, TextureFormat.Alpha8, false);
                    FogMaskTexture.filterMode = FilterMode.Point;
                    FogMaskTexture.wrapMode = TextureWrapMode.Clamp;
                }

                _lastFogSignature = ulong.MaxValue;
                IsLoaded = true;
                log.LogInfo($"[真实地形地图] 底包加载成功: {_texW}x{_texH} ({LoadedScale}x, {Tiles.Count} 块纹理), {Index.Rooms.Count} 房间, {Index.Items.Count} 收集物。");
                return true;
            }
            catch (Exception ex)
            {
                log.LogError($"[真实地形地图] 加载底包异常: {ex}");
                DisposeTextures();
                return false;
            }
        }

        /// <summary>
        /// Updates the 1x Alpha8 FogMaskTexture in &lt; 3 ms for GPU SoftMask compositing across 1x/2x/3x tiles.
        /// Void = alpha 0 (true transparency), bright rooms = 238, unvisited rooms &amp; unmapped zones scale linearly.
        /// </summary>
        public void UpdateFogTexture(byte[] roomTier, float unvisitedRoomOpacity, float unmappedZoneOpacity, bool force = false)
        {
            if (!IsLoaded || _fogAlpha == null || FogMaskTexture == null || roomTier == null) return;

            ulong sig = FogMaskCodec.ComputeRoomTierSignature(roomTier);
            if (!force &&
                sig == _lastFogSignature &&
                Mathf.Abs(unvisitedRoomOpacity - _lastUnvisitedOpacity) < 0.002f &&
                Mathf.Abs(unmappedZoneOpacity - _lastUnmappedOpacity) < 0.002f)
            {
                return;
            }

            _lastFogSignature = sig;
            _lastUnvisitedOpacity = unvisitedRoomOpacity;
            _lastUnmappedOpacity = unmappedZoneOpacity;

            FogMaskCodec.FillFogAlpha(_fogAlpha, _roomOwner, _panelMask, roomTier, unvisitedRoomOpacity, unmappedZoneOpacity);
            FogMaskTexture.LoadRawTextureData(_fogAlpha);
            FogMaskTexture.Apply(false, false);
            FogVersion++;
        }

        private void DisposeTextures()
        {
            for (int i = 0; i < Tiles.Count; i++)
            {
                if (Tiles[i].Texture != null)
                    UnityEngine.Object.Destroy(Tiles[i].Texture);
            }
            Tiles.Clear();
            DisplayTexture = null;
            if (FogMaskTexture != null)
            {
                UnityEngine.Object.Destroy(FogMaskTexture);
                FogMaskTexture = null;
            }
            _fogAlpha = null;
            _panelMask = null;
            _roomOwner = null;
            IsLoaded = false;
        }

        public void Dispose()
        {
            DisposeTextures();
            GC.SuppressFinalize(this);
        }
    }
}
