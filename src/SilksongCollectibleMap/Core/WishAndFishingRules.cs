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
        public TrackRecord Track;
        public List<ConditionRecord> Conds;
    }

    internal struct FishingCatchDisplay
    {
        public string Name;
        public bool Caught;
        public bool IsPersistent;
    }

    /// <summary>
    /// Pure helper rules for #20/#29 (Active Wish / Quest target aggregation, completion filtering &amp; labels)
    /// and #22 (Fishing spot lure labels &amp; catch-pool hover summaries).
    /// </summary>
    internal static class WishAndFishingRules
    {
        internal static bool IsQuestSubTargetComplete(int currentCount, int requiredCount, bool altTestFulfilled)
        {
            if (altTestFulfilled)
                return true;
            return requiredCount > 0 && currentCount >= requiredCount;
        }

        internal static List<AggregatedWishSource> AggregateRoomWishSources(
            IReadOnlyList<TerrainCacheBuilder.RawWishSourceData> rawSources,
            int roomWidth,
            int roomHeight)
        {
            var result = new List<AggregatedWishSource>();
            if (rawSources == null || rawSources.Count == 0)
                return result;

            var grouped = new List<(string Kind, string Key, List<ConditionRecord> Conds, int Count, double SumX, double SumY)>();
            var individual = new List<AggregatedWishSource>();

            for (int i = 0; i < rawSources.Count; i++)
            {
                var src = rawSources[i];
                if (string.IsNullOrEmpty(src.Kind) || string.IsNullOrEmpty(src.Key))
                    continue;
                if (src.X < -4f || src.X > roomWidth + 4f || src.Y < -4f || src.Y > roomHeight + 4f)
                    continue;

                // Keep individually persistent-tracked sources (e.g. Rock Rollers Flintbeetles, Shell Flowers) separate
                // so each target disappears as soon as it is individually killed or picked up.
                if (src.Track != null)
                {
                    bool dup = false;
                    for (int j = 0; j < individual.Count; j++)
                    {
                        var ex = individual[j];
                        if (!StringComparer.OrdinalIgnoreCase.Equals(ex.Kind, src.Kind)
                            || !StringComparer.OrdinalIgnoreCase.Equals(ex.Key, src.Key))
                            continue;

                        if (AreTracksEquivalent(ex.Track, src.Track)
                            && TerrainCacheBuilder.AreConditionsEquivalent(ex.Conds, src.Conds))
                        {
                            dup = true;
                            break;
                        }
                    }

                    if (!dup)
                    {
                        individual.Add(new AggregatedWishSource
                        {
                            Kind = src.Kind,
                            Key = src.Key,
                            Count = 1,
                            X = src.X,
                            Y = src.Y,
                            Track = src.Track,
                            Conds = (src.Conds != null && src.Conds.Count > 0) ? src.Conds : null,
                        });
                    }
                    continue;
                }

                // Aggregate respawning/untracked sources sharing the same (Kind, Key, Conds) into a single room centroid + count
                int matchIdx = -1;
                for (int g = 0; g < grouped.Count; g++)
                {
                    var cur = grouped[g];
                    if (StringComparer.OrdinalIgnoreCase.Equals(cur.Kind, src.Kind)
                        && StringComparer.OrdinalIgnoreCase.Equals(cur.Key, src.Key)
                        && TerrainCacheBuilder.AreConditionsEquivalent(cur.Conds, src.Conds))
                    {
                        matchIdx = g;
                        break;
                    }
                }

                if (matchIdx >= 0)
                {
                    var acc = grouped[matchIdx];
                    grouped[matchIdx] = (acc.Kind, acc.Key, acc.Conds, acc.Count + 1, acc.SumX + src.X, acc.SumY + src.Y);
                }
                else
                {
                    var srcConds = (src.Conds != null && src.Conds.Count > 0) ? src.Conds : null;
                    grouped.Add((src.Kind, src.Key, srcConds, 1, src.X, src.Y));
                }
            }

            for (int g = 0; g < grouped.Count; g++)
            {
                var acc = grouped[g];
                result.Add(new AggregatedWishSource
                {
                    Kind = acc.Kind,
                    Key = acc.Key,
                    Count = acc.Count,
                    X = (float)(acc.SumX / acc.Count),
                    Y = (float)(acc.SumY / acc.Count),
                    Conds = acc.Conds,
                });
            }

            for (int i = 0; i < individual.Count; i++)
                result.Add(individual[i]);

            result.Sort((a, b) =>
            {
                int c = StringComparer.OrdinalIgnoreCase.Compare(a.Kind, b.Kind);
                if (c != 0) return c;
                c = StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);
                if (c != 0) return c;
                c = a.X.CompareTo(b.X);
                return c != 0 ? c : a.Y.CompareTo(b.Y);
            });
            return result;
        }

        internal static bool AreTracksEquivalent(TrackRecord a, TrackRecord b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            return StringComparer.OrdinalIgnoreCase.Equals(a.Kind ?? "", b.Kind ?? "")
                && StringComparer.OrdinalIgnoreCase.Equals(a.Scene ?? "", b.Scene ?? "")
                && StringComparer.OrdinalIgnoreCase.Equals(a.Id ?? "", b.Id ?? "")
                && StringComparer.OrdinalIgnoreCase.Equals(a.Field ?? "", b.Field ?? "")
                && StringComparer.OrdinalIgnoreCase.Equals(a.ItemName ?? "", b.ItemName ?? "")
                && StringComparer.OrdinalIgnoreCase.Equals(a.Mode ?? "", b.Mode ?? "")
                && a.DoneVal == b.DoneVal
                && AreIdsEquivalent(a.Ids, b.Ids);
        }

        private static bool AreIdsEquivalent(List<string> a, List<string> b)
        {
            int countA = a?.Count ?? 0;
            int countB = b?.Count ?? 0;
            if (countA != countB)
                return false;
            for (int i = 0; i < countA; i++)
            {
                if (!StringComparer.OrdinalIgnoreCase.Equals(a[i] ?? "", b[i] ?? ""))
                    return false;
            }
            return true;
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
    }
}
