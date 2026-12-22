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
            new ZoneRule("bay_",        "bay",         "悲伤之海 (DLC)", "Sea of Sorrow",    24, 54, 72,   86, 178, 214),
            new ZoneRule("tut_",        "moss_grotto", "苔藓石窟",       "Moss Grotto",      30, 58, 40,   104, 184, 124),
            new ZoneRule("moss",        "mosshome",    "苔栖乡",         "Mosshome",         30, 58, 40,   104, 184, 124),
            new ZoneRule("bonetown",    "bone",        "骸底镇",         "Bone Bottom",      54, 46, 38,   174, 152, 124),
            new ZoneRule("bonegrave",   "bone",        "骸底镇",         "Bone Bottom",      54, 46, 38,   174, 152, 124),
            new ZoneRule("aspid_",      "worm",        "虫道",           "Wormways",         44, 52, 42,   140, 168, 128),
            new ZoneRule("crawl_",      "worm",        "虫道",           "Wormways",         44, 52, 42,   140, 168, 128),
            new ZoneRule("bone_east_",  "farfields",   "远野",           "Far Fields",       62, 40, 32,   196, 126, 94),
            new ZoneRule("bone_",       "marrow",      "髓骨洞窟",       "The Marrow",       56, 44, 36,   182, 146, 114),
            new ZoneRule("ant_",        "ant",         "猎手小径",       "Hunter's March",   66, 32, 36,   204, 102, 106),
            new ZoneRule("dock_",       "dock",        "深坞",           "Deep Docks",       68, 34, 28,   218, 114, 78),
            new ZoneRule("greymoor",    "greymoor",    "灰沼",           "Greymoor",         36, 46, 58,   126, 154, 184),
            new ZoneRule("halfway",     "greymoor",    "灰沼",           "Greymoor",         36, 46, 58,   126, 154, 184),
            new ZoneRule("shellwood",   "shellwood",   "甲木林",         "Shellwood",        30, 54, 50,   102, 178, 162),
            new ZoneRule("belltown",    "bellhart",    "钟心镇",         "Bellhart",         60, 48, 30,   196, 160, 96),
            new ZoneRule("bellway",     "bellhart",    "钟道车站",       "Bellway",          60, 48, 30,   196, 160, 96),
            new ZoneRule("bellshrine",  "bellhart",    "钟心神龛",       "Bellshrine",       60, 48, 30,   196, 160, 96),
            new ZoneRule("coral_",      "coral",       "蚀阶 / 卡拉克沙", "Blasted Steps",   66, 50, 34,   204, 158, 102),
            new ZoneRule("dust_maze",   "mist",        "迷雾迷宫",       "The Mist",         42, 48, 56,   144, 164, 188),
            new ZoneRule("dust",        "dust",        "罪途",           "Sinner's Road",    46, 50, 34,   150, 164, 106),
            new ZoneRule("organ_",      "dust",        "排气管风琴",     "Exhaust Organ",    50, 46, 42,   168, 156, 138),
            new ZoneRule("swamp",       "bilewater",   "腐汁泽",         "Bilewater",        38, 52, 30,   132, 174, 96),
            new ZoneRule("shadow",      "bilewater",   "腐汁泽",         "Bilewater",        38, 52, 30,   132, 174, 96),
            new ZoneRule("aqueduct",    "aqueduct",    "腐臭水渠",       "Putrified Ducts",  32, 54, 46,   106, 176, 150),
            new ZoneRule("slab",        "slab",        "罪石牢狱",       "The Slab",         40, 46, 62,   136, 152, 196),
            new ZoneRule("peak",        "peak",        "费伊山",         "Mount Fay",        30, 50, 74,   112, 174, 230),
            new ZoneRule("under",       "under",       "圣堡工厂",       "Underworks",       50, 42, 38,   166, 138, 122),
            new ZoneRule("cog_",        "cog",         "机枢核心",       "Cogwork Core",     62, 52, 32,   208, 174, 104),
            new ZoneRule("library",     "library",     "低语书库",       "Whispering Vaults",44, 38, 66,   154, 134, 212),
            new ZoneRule("arborium",    "arborium",    "忆廊",           "Memorium",         34, 58, 46,   118, 190, 152),
            new ZoneRule("hang_",       "hang",        "高庭",           "High Halls",       62, 54, 36,   204, 182, 122),
            new ZoneRule("ward",        "ward",        "白愈厅",         "Whiteward",        50, 54, 60,   174, 184, 198),
            new ZoneRule("song_",       "citadel",     "圣堡 · 圣咏殿",  "Choral Chambers",  60, 52, 34,   204, 180, 114),
            new ZoneRule("enclave",     "citadel",     "圣堡 · 圣歌盟地","Songclave",        60, 52, 34,   204, 180, 114),
            new ZoneRule("tube_",       "citadel",     "圣堡管道",       "Ventrica",         60, 52, 34,   204, 180, 114),
            new ZoneRule("wisp",        "wisp",        "火灵竹林",       "Wisp Thicket",     54, 34, 60,   182, 116, 198),
            new ZoneRule("weave",       "weave",       "织巢",           "Weavenest",        46, 36, 62,   158, 128, 206),
            new ZoneRule("clover",      "clover",      "翠绿地 (记忆)",  "Lost Verdania",    28, 64, 50,   104, 208, 160),
            new ZoneRule("cradle",      "cradle",      "摇篮",           "The Cradle",       64, 58, 44,   216, 200, 152),
            new ZoneRule("abandoned_",  "cradle",      "无名镇 · 地表",  "Nameless Town",    64, 58, 44,   216, 200, 152),
            new ZoneRule("surface",     "cradle",      "地表",           "The Surface",      64, 58, 44,   216, 200, 152),
            new ZoneRule("abyss",       "abyss",       "深渊",           "The Abyss",        22, 26, 38,   96, 118, 168),
            new ZoneRule("last_dive",   "abyss",       "深渊终潜",       "Last Dive",        22, 26, 38,   96, 118, 168),
            new ZoneRule("memory_",     "memory",      "梦境记忆",       "Dream Memory",     52, 32, 58,   194, 134, 224),
            new ZoneRule("chapel_",     "chapel",      "礼拜堂",         "Chapel",           46, 52, 42,   154, 178, 134),
            new ZoneRule("room_",       "interior",    "室内房间",       "Interior Room",    52, 46, 40,   174, 158, 134),
            new ZoneRule("sprintmaster","interior",    "疾行者洞窟",     "Sprintmaster Cave",56, 44, 36,   184, 146, 112),
            new ZoneRule("wilds",       "wilds",       "荒野",           "Wilds",            46, 48, 38,   152, 158, 124),
        };

        private static readonly ZoneRule OtherZone =
            new ZoneRule("", "other", "其他区域", "Other", 44, 46, 54, 146, 152, 174);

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
