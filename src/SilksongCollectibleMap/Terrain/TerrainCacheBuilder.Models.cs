using System;
using System.Collections.Generic;

namespace SilksongCollectibleMap
{
    internal static partial class TerrainCacheBuilder
    {
        // NOTE: "bay_island_test" is intentionally NOT listed here — Team Cherry reused that name
        // for the real released Sea of Sorrow DLC Reef island (Fast Travel:BAY_LOCATION_REEF).
        internal static readonly HashSet<string> SkipScenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bellshrine_lore_additive",
            "cog_09_destroyed",
            "cog_10_destroyed",
            "cradle_01_destroyed",
            "cradle_03_destroyed",
            "demoend",
            "dust_maze_08_completed",
            "last_dive_return",
            "room_caravan_interior_travel",
            "room_diving_bell_abyss_fixed",
            "song_tower_destroyed",
        };

        private static readonly HashSet<string> TargetMonoClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "tk2dTileMap",
            "TransitionPoint",
            "RestBench",
            "SurfaceWaterRegion",
            "SwampWaterRegion",
            "DamageHero",
            "SpikeSlashReaction",
            "SceneAdditiveLoadConditional",
        };

        private struct ZoneRule
        {
            public string Prefix;
            public string Zid;
            public string Zh;
            public string En;
            public byte FillR, FillG, FillB;
            public byte EdgeR, EdgeG, EdgeB;

            public ZoneRule(string prefix, string zid, string zh, string en,
                byte fr, byte fg, byte fb, byte er, byte eg, byte eb)
            {
                Prefix = prefix; Zid = zid; Zh = zh; En = en;
                FillR = fr; FillG = fg; FillB = fb;
                EdgeR = er; EdgeG = eg; EdgeB = eb;
            }
        }

        private static readonly ZoneRule[] ZoneRules =
        {
            new ZoneRule("bay_",        "bay",         "悲伤之海 (DLC)", "Sea of Sorrow",    18, 56, 80,   72, 188, 232),
            new ZoneRule("tut_",        "moss_grotto", "苔藓石窟",       "Moss Grotto",      22, 66, 36,   82, 206, 118),
            new ZoneRule("moss",        "mosshome",    "苔栖乡",         "Mosshome",         22, 66, 36,   82, 206, 118),
            new ZoneRule("bonetown",    "bone",        "骸底镇",         "Bone Bottom",      52, 48, 46,   168, 158, 152),
            new ZoneRule("bonegrave",   "bone",        "骸底镇",         "Bone Bottom",      52, 48, 46,   168, 158, 152),
            new ZoneRule("aspid_",      "worm",        "虫道",           "Wormways",         54, 62, 28,   174, 198, 92),
            new ZoneRule("crawl_",      "worm",        "虫道",           "Wormways",         54, 62, 28,   174, 198, 92),
            new ZoneRule("bone_east_",  "farfields",   "远野",           "Far Fields",       78, 46, 20,   236, 148, 72),
            new ZoneRule("bone_",       "marrow",      "髓骨洞窟",       "The Marrow",       68, 46, 32,   212, 148, 102),
            new ZoneRule("ant_",        "ant",         "猎手小径",       "Hunter's March",   78, 24, 34,   232, 86, 108),
            new ZoneRule("dock_",       "dock",        "深坞",           "Deep Docks",       82, 30, 18,   244, 110, 62),
            new ZoneRule("greymoor",    "greymoor",    "灰沼",           "Greymoor",         30, 44, 66,   106, 152, 212),
            new ZoneRule("halfway",     "greymoor",    "灰沼",           "Greymoor",         30, 44, 66,   106, 152, 212),
            new ZoneRule("shellwood",   "shellwood",   "甲木林",         "Shellwood",        18, 62, 58,   72, 202, 190),
            new ZoneRule("belltown",    "bellhart",    "钟心镇",         "Bellhart",         74, 56, 24,   228, 182, 84),
            new ZoneRule("bellway",     "bellhart",    "钟道车站",       "Bellway",          74, 56, 24,   228, 182, 84),
            new ZoneRule("bellshrine",  "bellhart",    "钟心神龛",       "Bellshrine",       74, 56, 24,   228, 182, 84),
            new ZoneRule("coral_",      "coral",       "蚀阶 / 卡拉克沙", "Blasted Steps",   80, 44, 42,   238, 142, 128),
            new ZoneRule("dust_maze",   "mist",        "迷雾迷宫",       "The Mist",         46, 46, 68,   154, 158, 216),
            new ZoneRule("dust",        "dust",        "罪途",           "Sinner's Road",    62, 60, 24,   196, 188, 86),
            new ZoneRule("organ_",      "dust",        "排气管风琴",     "Exhaust Organ",    56, 50, 44,   184, 166, 146),
            new ZoneRule("swamp",       "bilewater",   "腐汁泽",         "Bilewater",        34, 66, 22,   128, 214, 78),
            new ZoneRule("shadow",      "bilewater",   "腐汁泽",         "Bilewater",        34, 66, 22,   128, 214, 78),
            new ZoneRule("aqueduct",    "aqueduct",    "腐臭水渠",       "Putrified Ducts",  20, 56, 56,   78, 186, 182),
            new ZoneRule("slab",        "slab",        "罪石牢狱",       "The Slab",         36, 38, 72,   128, 136, 222),
            new ZoneRule("peak",        "peak",        "费伊山",         "Mount Fay",        24, 58, 88,   96, 196, 248),
            new ZoneRule("under",       "under",       "圣堡工厂",       "Underworks",       54, 38, 36,   174, 126, 118),
            new ZoneRule("cog_",        "cog",         "机枢核心",       "Cogwork Core",     78, 48, 22,   238, 158, 78),
            new ZoneRule("library",     "library",     "低语书库",       "Whispering Vaults",50, 32, 78,   174, 122, 236),
            new ZoneRule("arborium",    "arborium",    "忆廊",           "Memorium",         24, 68, 48,   92, 216, 162),
            new ZoneRule("hang_",       "hang",        "高庭",           "High Halls",       68, 64, 52,   218, 208, 174),
            new ZoneRule("ward",        "ward",        "白愈厅",         "Whiteward",        52, 62, 74,   180, 206, 232),
            new ZoneRule("song_",       "citadel",     "圣堡 · 圣咏殿",  "Choral Chambers",  74, 60, 26,   236, 198, 96),
            new ZoneRule("enclave",     "citadel",     "圣堡 · 圣歌盟地","Songclave",        74, 60, 26,   236, 198, 96),
            new ZoneRule("tube_",       "citadel",     "圣堡管道",       "Ventrica",         74, 60, 26,   236, 198, 96),
            new ZoneRule("wisp",        "wisp",        "火灵竹林",       "Wisp Thicket",     68, 26, 66,   218, 102, 212),
            new ZoneRule("weave",       "weave",       "织巢",           "Weavenest",        48, 30, 74,   168, 118, 228),
            new ZoneRule("clover",      "clover",      "翠绿地 (记忆)",  "Lost Verdania",    22, 74, 52,   90, 232, 170),
            new ZoneRule("cradle",      "cradle",      "摇篮",           "The Cradle",       74, 66, 46,   236, 218, 162),
            new ZoneRule("abandoned_",  "cradle",      "无名镇 · 地表",  "Nameless Town",    74, 66, 46,   236, 218, 162),
            new ZoneRule("surface",     "cradle",      "地表",           "The Surface",      74, 66, 46,   236, 218, 162),
            new ZoneRule("abyss",       "abyss",       "深渊",           "The Abyss",        18, 22, 36,   86, 110, 168),
            new ZoneRule("last_dive",   "abyss",       "深渊终潜",       "Last Dive",        18, 22, 36,   86, 110, 168),
            new ZoneRule("memory_",     "memory",      "梦境记忆",       "Dream Memory",     60, 28, 72,   204, 122, 238),
            new ZoneRule("chapel_",     "chapel",      "礼拜堂",         "Chapel",           48, 56, 42,   160, 186, 138),
            new ZoneRule("room_",       "interior",    "室内房间",       "Interior Room",    54, 48, 42,   178, 162, 138),
            new ZoneRule("sprintmaster","interior",    "疾行者洞窟",     "Sprintmaster Cave",62, 46, 36,   196, 152, 116),
            new ZoneRule("wilds",       "wilds",       "荒野",           "Wilds",            48, 52, 38,   158, 168, 126),
        };

        /// <summary>
        /// Authoritative mapping from vanilla <c>Game_Map_Hornet</c> direct child zone containers in
        /// <c>maps_assets_all.bundle</c> to palette and bilingual labels (#28).
        /// Takes priority over filename-prefix <see cref="ZoneRules"/> so cross-prefix rooms
        /// (e.g. Bellway_*, Bone_East_01..05 in Dock, Dock_03b in Wilds, Library_11/12 in Under)
        /// match their exact vanilla MapZone coloring.
        /// </summary>
        private static readonly Dictionary<string, ZoneRule> VanillaZoneRules =
            new Dictionary<string, ZoneRule>(StringComparer.OrdinalIgnoreCase)
            {
                ["Tut"] = new ZoneRule("tut_", "moss_grotto", "苔藓石窟", "Moss Grotto", 22, 66, 36, 82, 206, 118),
                ["Bonetown"] = new ZoneRule("bonetown", "bone", "骸底镇", "Bone Bottom", 52, 48, 46, 168, 158, 152),
                ["Bone"] = new ZoneRule("bone_", "marrow", "髓骨洞窟", "The Marrow", 68, 46, 32, 212, 148, 102),
                ["Wilds"] = new ZoneRule("bone_east_", "farfields", "远野", "Far Fields", 78, 46, 20, 236, 148, 72),
                ["Dock"] = new ZoneRule("dock_", "dock", "深坞", "Deep Docks", 82, 30, 18, 244, 110, 62),
                ["Ant"] = new ZoneRule("ant_", "ant", "猎手小径", "Hunter's March", 78, 24, 34, 232, 86, 108),
                ["Greymoor"] = new ZoneRule("greymoor", "greymoor", "灰沼", "Greymoor", 30, 44, 66, 106, 152, 212),
                ["Shellwood"] = new ZoneRule("shellwood", "shellwood", "甲木林", "Shellwood", 18, 62, 58, 72, 202, 190),
                ["Belltown"] = new ZoneRule("belltown", "bellhart", "钟心镇", "Bellhart", 74, 56, 24, 228, 182, 84),
                ["Blasted_Steps"] = new ZoneRule("coral_", "blasted_steps", "蚀阶", "Blasted Steps", 80, 44, 42, 238, 142, 128),
                ["Coral_Caves"] = new ZoneRule("coral_caves", "coral_caves", "卡拉克沙", "Sands of Karak", 72, 32, 60, 226, 112, 192),
                ["Song_Gate"] = new ZoneRule("song_gate", "song_gate", "圣堡大门", "Grand Gate", 64, 54, 42, 208, 178, 138),
                ["Crawl"] = new ZoneRule("crawl_", "worm", "虫道", "Wormways", 54, 62, 28, 174, 198, 92),
                ["Dust"] = new ZoneRule("dust", "dust", "罪途", "Sinner's Road", 62, 60, 24, 196, 188, 86),
                ["Dust Maze"] = new ZoneRule("dust_maze", "mist", "迷雾迷宫", "The Mist", 46, 46, 68, 154, 158, 216),
                ["Swamp"] = new ZoneRule("swamp", "bilewater", "腐汁泽", "Bilewater", 34, 66, 22, 128, 214, 78),
                ["Aqueduct"] = new ZoneRule("aqueduct", "aqueduct", "腐臭水渠", "Putrified Ducts", 20, 56, 56, 78, 186, 182),
                ["Slab"] = new ZoneRule("slab", "slab", "罪石牢狱", "The Slab", 36, 38, 72, 128, 136, 222),
                ["Peak"] = new ZoneRule("peak", "peak", "费伊山", "Mount Fay", 24, 58, 88, 96, 196, 248),
                ["Under"] = new ZoneRule("under", "under", "圣堡工厂", "Underworks", 54, 38, 36, 174, 126, 118),
                ["Cog"] = new ZoneRule("cog_", "cog", "机枢核心", "Cogwork Core", 78, 48, 22, 238, 158, 78),
                ["Library"] = new ZoneRule("library", "library", "低语书库", "Whispering Vaults", 50, 32, 78, 174, 122, 236),
                ["Arborium"] = new ZoneRule("arborium", "arborium", "忆廊", "Memorium", 24, 68, 48, 92, 216, 162),
                ["Hang"] = new ZoneRule("hang_", "hang", "高庭", "High Halls", 68, 64, 52, 218, 208, 174),
                ["Ward"] = new ZoneRule("ward", "ward", "白愈厅", "Whiteward", 52, 62, 74, 180, 206, 232),
                ["Song"] = new ZoneRule("song_", "citadel", "圣堡 · 圣咏殿", "Choral Chambers", 74, 60, 26, 236, 198, 96),
                ["Wisp"] = new ZoneRule("wisp", "wisp", "火灵竹林", "Wisp Thicket", 68, 26, 66, 218, 102, 212),
                ["Weavehome"] = new ZoneRule("weave", "weave", "织巢", "Weavenest", 48, 30, 74, 168, 118, 228),
                ["Clover"] = new ZoneRule("clover", "clover", "翠绿地 (记忆)", "Lost Verdania", 22, 74, 52, 90, 232, 170),
                ["Cradle"] = new ZoneRule("cradle", "cradle", "摇篮", "The Cradle", 74, 66, 46, 236, 218, 162),
                ["Surface"] = new ZoneRule("surface", "surface", "地表", "The Surface", 58, 62, 76, 192, 204, 238),
                ["Abyss"] = new ZoneRule("abyss", "abyss", "深渊", "The Abyss", 18, 22, 36, 86, 110, 168),
                ["Pharloom_Bay"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Fort"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Island"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Mansion"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Galleon"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Island_Tavern"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Island_Test"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Island_Twins"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Island_Clam"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Bay_Island_Pillars"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Undersea"] = new ZoneRule("bay_", "bay", "悲伤之海 (DLC)", "Sea of Sorrow", 18, 56, 80, 72, 188, 232),
                ["Kelp_Forest"] = new ZoneRule("kelp_", "kelp_forest", "海藻林 (DLC)", "Kelp Forest", 18, 66, 66, 74, 206, 206),
            };

        private static readonly ZoneRule OtherZone =
            new ZoneRule("", "other", "其他区域", "Other", 44, 46, 54, 146, 152, 174);

        internal static bool TryGetZonePalette(
            string sceneName,
            out byte fillR,
            out byte fillG,
            out byte fillB,
            out byte edgeR,
            out byte edgeG,
            out byte edgeB)
        {
            return TryGetZonePalette(sceneName, vanillaZoneContainer: null, out fillR, out fillG, out fillB, out edgeR, out edgeG, out edgeB);
        }

        internal static bool TryGetZonePalette(
            string sceneName,
            string vanillaZoneContainer,
            out byte fillR,
            out byte fillG,
            out byte fillB,
            out byte edgeR,
            out byte edgeG,
            out byte edgeB)
        {
            var z = (!string.IsNullOrEmpty(vanillaZoneContainer) && VanillaZoneRules.TryGetValue(vanillaZoneContainer, out var vz))
                ? vz
                : GetZone(sceneName ?? "");
            fillR = z.FillR;
            fillG = z.FillG;
            fillB = z.FillB;
            edgeR = z.EdgeR;
            edgeG = z.EdgeG;
            edgeB = z.EdgeB;
            return !string.Equals(z.Zid, "other", StringComparison.Ordinal);
        }

        internal static bool TryResolveVanillaZoneRule(string vanillaZoneContainer, out string zid, out string zh, out string en)
        {
            if (!string.IsNullOrEmpty(vanillaZoneContainer) && VanillaZoneRules.TryGetValue(vanillaZoneContainer, out var vz))
            {
                zid = vz.Zid;
                zh = vz.Zh;
                en = vz.En;
                return true;
            }
            zid = null;
            zh = null;
            en = null;
            return false;
        }

        private static ZoneRule ResolveZoneForScene(string scene, IReadOnlyDictionary<string, string> vanillaSceneZones)
        {
            string s = (scene ?? "").ToLowerInvariant();
            if (vanillaSceneZones != null
                && vanillaSceneZones.TryGetValue(s, out string vanillaZone)
                && !string.IsNullOrEmpty(vanillaZone)
                && VanillaZoneRules.TryGetValue(vanillaZone, out var vz))
            {
                return vz;
            }
            return GetZone(s);
        }

        private static ZoneRule GetZone(string scene)
        {
            string s = scene.ToLowerInvariant();
            for (int i = 0; i < ZoneRules.Length; i++)
            {
                if (s.StartsWith(ZoneRules[i].Prefix, StringComparison.Ordinal))
                    return ZoneRules[i];
            }
            return OtherZone;
        }

        private static bool IsEdgeGate(string name)
        {
            string l = name.ToLowerInvariant();
            return l.StartsWith("left", StringComparison.Ordinal)
                || l.StartsWith("right", StringComparison.Ordinal)
                || l.StartsWith("top", StringComparison.Ordinal)
                || l.StartsWith("bot", StringComparison.Ordinal);
        }

        internal struct Aabb
        {
            public float X0, Y0, X1, Y1;
            public Aabb(float x0, float y0, float x1, float y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        }

        private struct IntCrop
        {
            public int X0, Y0, X1, Y1;
            public IntCrop(int x0, int y0, int x1, int y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        }

        internal struct TransitionData
        {
            public string Name;
            public float X, Y;
            public string TargetLower;
            public string TargetRaw;
            public string Entry;
            public bool IsDoor;
            public bool Active;
        }

        internal struct BenchData
        {
            public string Name;
            public float X, Y;
            public bool WorldActive;
            public long GoPid;
            public List<ConditionRecord> Conds;
        }

        internal sealed class AdditiveSubSceneLink
        {
            public string TargetSceneLower;
            public List<ConditionRecord> Conds;
        }

        /// <summary>
        /// A vanilla <c>Bench Pin</c> MapPin from maps_assets_all.bundle and the progression conditions
        /// (derived from its DeactivatePlayerDataTest) under which the vanilla map shows it.
        /// </summary>
        internal sealed class VanillaBenchPinCond
        {
            public string ParentLower;
            public string PinNameLower;
            public List<ConditionRecord> Conds;
        }

        internal sealed class RawFacilityData
        {
            public string Kind;
            public string Name;
            public float X, Y;
            public List<ConditionRecord> Conds;
        }

        internal sealed class RawBarrierData
        {
            public string Kind; // "breakable" | "gate"
            public Aabb Box;
            public long GoPid;
            public TrackRecord Track;
            public List<ConditionRecord> Conds;
            public bool Tracked;
        }

        internal sealed class RawFishingSpotData
        {
            public string Name;
            public float X, Y;
            public int RequiredLureType;
            public List<FishingCatchEntry> Catches;
            public TrackRecord PersistentTrack;
        }

        internal sealed class RawWishSourceData
        {
            public string Kind; // "journal" | "quest_drop" | "item_drop"
            public string Key;
            public float X, Y;
            public TrackRecord Track;
            public List<ConditionRecord> Conds;
        }

        internal sealed class ExtractedRoom
        {
            public string SceneKey;
            public string RawSceneFromContainer;
            public string RawSceneFromCollectibles;
            public bool HasTilemap;
            public int TmW, TmH;
            public float TmOx, TmOy;
            public byte[] AirGrid; // length TmH * TmW, Y-up (row 0 = y=0), 1 = air, 0 = solid
            public int AirCount;
            public List<TransitionData> Transitions = new List<TransitionData>();
            public List<BenchData> Benches = new List<BenchData>();
            public List<AdditiveSubSceneLink> AdditiveLinks = new List<AdditiveSubSceneLink>();
            public List<RawFacilityData> Facilities = new List<RawFacilityData>();
            public List<RawFishingSpotData> FishingSpots = new List<RawFishingSpotData>();
            public List<RawWishSourceData> WishSources = new List<RawWishSourceData>();
            public List<Aabb> Platforms = new List<Aabb>();
            public List<RawBarrierData> Barriers = new List<RawBarrierData>();
            public List<Aabb> Hazards = new List<Aabb>();
            public List<Aabb> Water = new List<Aabb>();
            public int RemovedWallPatches;
            public List<RawCollectibleItem> Collectibles = new List<RawCollectibleItem>();
            public bool HasFleaAnchor;
            public string FleaAnchorGo;
            public float FleaAnchorX;
            public float FleaAnchorY;
        }

        private struct GoInfo
        {
            public string Name;
            public int Layer;
            public bool Active;
        }

        private struct TrInfo
        {
            public long GoPid;
            public long FatherPid;
            public float Lx, Ly, Sx, Sy, Rz;
        }

        private struct WorldTransform
        {
            public float Wx, Wy, Wsx, Wsy, Wrz;
            public bool Active;
        }

        internal struct PanelBox
        {
            public string Zh;
            public string En;
            public int X0, Y0, X1, Y1;
        }

        internal sealed class RawCollectibleItem
        {
            public string Scene { get; set; }
            public string Cat { get; set; }
            public string Name { get; set; }
            public string Go { get; set; }
            public string Act { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public TrackRecord Track { get; set; }
            public List<ConditionRecord> Conds { get; set; }
        }

        public struct BuildResult
        {
            public bool Success;
            public string Error;
            public int RoomCount;
            public int ItemCount;
            public int BenchCount;
            public int ImgW;
            public int ImgH;
            public double ElapsedSeconds;
        }

    }
}
