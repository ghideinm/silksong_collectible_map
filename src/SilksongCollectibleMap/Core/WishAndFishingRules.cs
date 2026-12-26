using System;
using System.Collections.Generic;
using System.Text;

namespace SilksongCollectibleMap
{
    internal struct AggregatedWishSource
    {
        public string Kind;
        public string Key;
        public int Count;
        public float X;
        public float Y;
    }

    internal struct FishingCatchDisplay
    {
        public string Name;
        public bool Caught;
        public bool IsPersistent;
    }

    /// <summary>
    /// Pure helper rules for #20 (Active Wish / Quest target aggregation &amp; labels)
    /// and #22 (Fishing spot lure labels &amp; catch-pool hover summaries).
    /// </summary>
    internal static class WishAndFishingRules
    {
        internal static List<AggregatedWishSource> AggregateRoomWishSources(
            IReadOnlyList<TerrainCacheBuilder.RawWishSourceData> rawSources,
            int roomWidth,
            int roomHeight)
        {
            var result = new List<AggregatedWishSource>();
            if (rawSources == null || rawSources.Count == 0)
                return result;

            var byKey = new Dictionary<(string Kind, string Key), (int Count, double SumX, double SumY)>(
                new KindKeyComparer());

            for (int i = 0; i < rawSources.Count; i++)
            {
                var src = rawSources[i];
                if (string.IsNullOrEmpty(src.Kind) || string.IsNullOrEmpty(src.Key))
                    continue;
                if (src.X < -4f || src.X > roomWidth + 4f || src.Y < -4f || src.Y > roomHeight + 4f)
                    continue;

                var k = (src.Kind, src.Key);
                if (byKey.TryGetValue(k, out var acc))
                    byKey[k] = (acc.Count + 1, acc.SumX + src.X, acc.SumY + src.Y);
                else
                    byKey[k] = (1, src.X, src.Y);
            }

            foreach (var kv in byKey)
            {
                int cnt = kv.Value.Count;
                result.Add(new AggregatedWishSource
                {
                    Kind = kv.Key.Kind,
                    Key = kv.Key.Key,
                    Count = cnt,
                    X = (float)(kv.Value.SumX / cnt),
                    Y = (float)(kv.Value.SumY / cnt),
                });
            }

            result.Sort((a, b) =>
            {
                int c = StringComparer.OrdinalIgnoreCase.Compare(a.Kind, b.Kind);
                return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);
            });
            return result;
        }

        internal static string FormatLureLabel(int lureType, bool isChinese)
        {
            return lureType switch
            {
                0 => isChinese ? "基础鱼饵" : "Basic Lure",
                1 => isChinese ? "熔岩鱼饵" : "Lava Lure",
                2 => isChinese ? "生命血鱼饵" : "Lifeblood Lure",
                _ => isChinese ? "任意鱼饵" : "Any Lure",
            };
        }

        internal static string FormatFishingSpotSubtitle(
            string roomLabel,
            int requiredLureType,
            IReadOnlyList<FishingCatchDisplay> catches,
            bool isChinese,
            int maxListedCatches = 4)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(roomLabel))
                sb.Append(roomLabel);

            if (requiredLureType >= -1)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(FormatLureLabel(requiredLureType, isChinese));
            }

            if (catches != null && catches.Count > 0)
            {
                if (sb.Length > 0) sb.Append('\n');
                int limit = Math.Min(catches.Count, Math.Max(1, maxListedCatches));
                for (int i = 0; i < limit; i++)
                {
                    if (i > 0) sb.Append(" / ");
                    var c = catches[i];
                    sb.Append(c.Name);
                    if (c.Caught) sb.Append(" ✓");
                }
                if (catches.Count > limit)
                {
                    int more = catches.Count - limit;
                    sb.Append(isChinese ? $" +{more}种" : $" +{more} more");
                }
            }

            return sb.ToString();
        }

        internal static string FormatWishTargetTitle(string questTitle, string targetLabel, int roomCount, bool isChinese)
        {
            string baseLabel = !string.IsNullOrEmpty(targetLabel)
                ? targetLabel
                : (!string.IsNullOrEmpty(questTitle) ? questTitle : (isChinese ? "祈愿目标" : "Wish Target"));
            return roomCount > 1 ? $"{baseLabel} ×{roomCount}" : baseLabel;
        }

        internal static string FormatWishTargetSubtitle(string questTitle, string roomLabel, bool isDropTarget, bool isChinese)
        {
            string prefix = isDropTarget
                ? (isChinese ? "祈愿掉落" : "Wish Drop")
                : (isChinese ? "祈愿目标" : "Wish Target");

            if (!string.IsNullOrEmpty(questTitle) && !string.IsNullOrEmpty(roomLabel))
                return $"{prefix}: {questTitle}\n{roomLabel}";
            if (!string.IsNullOrEmpty(questTitle))
                return $"{prefix}: {questTitle}";
            return !string.IsNullOrEmpty(roomLabel) ? $"{prefix} · {roomLabel}" : prefix;
        }

        private sealed class KindKeyComparer : IEqualityComparer<(string Kind, string Key)>
        {
            public bool Equals((string Kind, string Key) x, (string Kind, string Key) y) =>
                StringComparer.OrdinalIgnoreCase.Equals(x.Kind, y.Kind)
                && StringComparer.OrdinalIgnoreCase.Equals(x.Key, y.Key);

            public int GetHashCode((string Kind, string Key) obj) =>
                (StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Kind ?? "") * 397)
                ^ StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key ?? "");
        }
    }
}
