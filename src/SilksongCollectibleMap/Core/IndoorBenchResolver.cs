using System;
using System.Collections.Generic;

namespace SilksongCollectibleMap
{
    public sealed class IndoorBenchLink
    {
        public int SubRoomIndex;
        public RoomRecord SubRoom;
        public int HostRoomIndex;
        public RoomRecord HostRoom;
        public bool HasExactDoorPos;
        public float DoorMx;
        public float DoorMy;
    }

    /// <summary>
    /// Pure-logic resolver that maps benches located inside detached indoor sub-rooms (<see cref="RoomRecord.IsMain"/> == false)
    /// onto their directly connected main-map host room entrance (<see cref="RoomRecord.IsMain"/> == true),
    /// while excluding independent multi-room sub-areas (e.g. DLC sub-maps or multi-hop hubs).
    /// </summary>
    public static class IndoorBenchResolver
    {
        private struct ForwardDoorCandidate
        {
            public int HostRoomIndex;
            public RoomRecord HostRoom;
            public float Mx;
            public float My;
            public bool IsDoor;
        }

        public static List<IndoorBenchLink> BuildLinks(TerrainIndex index)
        {
            var result = new List<IndoorBenchLink>();
            if (index == null || index.Rooms == null || index.Rooms.Count == 0)
                return result;

            var rooms = index.Rooms;
            var roomIdxByScene = new Dictionary<string, int>(rooms.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                if (r == null) continue;
                if (!string.IsNullOrEmpty(r.SceneLower) && !roomIdxByScene.ContainsKey(r.SceneLower))
                    roomIdxByScene[r.SceneLower] = i;
                if (!string.IsNullOrEmpty(r.RawScene) && !roomIdxByScene.ContainsKey(r.RawScene))
                    roomIdxByScene[r.RawScene] = i;
            }

            // Priority 1: pre-index forward transitions from isMain rooms targeting sub-rooms (preferring isDoor == true)
            var forwardByTarget = new Dictionary<string, ForwardDoorCandidate>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rooms.Count; i++)
            {
                var host = rooms[i];
                if (host == null || !host.IsMain || host.Transitions == null) continue;
                for (int t = 0; t < host.Transitions.Count; t++)
                {
                    var tr = host.Transitions[t];
                    if (tr == null || string.IsNullOrEmpty(tr.TargetLower)) continue;
                    if (!roomIdxByScene.TryGetValue(tr.TargetLower, out int targetIdx)) continue;
                    var target = rooms[targetIdx];
                    if (target == null || target.IsMain) continue;

                    if (!forwardByTarget.TryGetValue(tr.TargetLower, out var existing) || (tr.IsDoor && !existing.IsDoor))
                    {
                        forwardByTarget[tr.TargetLower] = new ForwardDoorCandidate
                        {
                            HostRoomIndex = i,
                            HostRoom = host,
                            Mx = tr.Mx,
                            My = tr.My,
                            IsDoor = tr.IsDoor
                        };
                    }
                }
            }

            for (int i = 0; i < rooms.Count; i++)
            {
                var sub = rooms[i];
                if (sub == null || sub.IsMain || sub.Benches == null || sub.Benches.Count == 0)
                    continue;

                // Priority 1: exact forward door on a main-map host room
                if (!string.IsNullOrEmpty(sub.SceneLower) && forwardByTarget.TryGetValue(sub.SceneLower, out var fwd))
                {
                    result.Add(new IndoorBenchLink
                    {
                        SubRoomIndex = i,
                        SubRoom = sub,
                        HostRoomIndex = fwd.HostRoomIndex,
                        HostRoom = fwd.HostRoom,
                        HasExactDoorPos = true,
                        DoorMx = fwd.Mx,
                        DoorMy = fwd.My
                    });
                    continue;
                }

                // Priority 2: 1-hop reverse transition from sub-room directly into a main-map host room
                // (covers FSM/interactive doors like Bellshrine_Enclave -> Song_Enclave, Room_Diving_Bell -> Dock_12)
                if (sub.Transitions != null && sub.Transitions.Count > 0)
                {
                    int bestHostIdx = -1;
                    bool bestIsDoor = false;
                    for (int t = 0; t < sub.Transitions.Count; t++)
                    {
                        var tr = sub.Transitions[t];
                        if (tr == null || string.IsNullOrEmpty(tr.TargetLower)) continue;
                        if (!roomIdxByScene.TryGetValue(tr.TargetLower, out int candIdx)) continue;
                        var cand = rooms[candIdx];
                        if (cand == null || !cand.IsMain) continue;

                        if (bestHostIdx < 0 || (tr.IsDoor && !bestIsDoor))
                        {
                            bestHostIdx = candIdx;
                            bestIsDoor = tr.IsDoor;
                        }
                    }

                    if (bestHostIdx >= 0)
                    {
                        result.Add(new IndoorBenchLink
                        {
                            SubRoomIndex = i,
                            SubRoom = sub,
                            HostRoomIndex = bestHostIdx,
                            HostRoom = rooms[bestHostIdx],
                            HasExactDoorPos = false,
                            DoorMx = 0f,
                            DoorMy = 0f
                        });
                    }
                }
            }

            return result;
        }

        private static readonly (float Dx, float Dy)[] OverlapOffsets =
        {
            (14f, 0f), (-14f, 0f), (20f, 0f), (-20f, 0f),
            (0f, -14f), (0f, 14f), (14f, -12f), (-14f, -12f)
        };

        /// <summary>
        /// Nudges <paramref name="mx"/>/<paramref name="my"/> slightly inside <paramref name="hostRoom"/>
        /// when it would overlap an existing outdoor bench or facility icon.
        /// </summary>
        public static (float Mx, float My) ResolveAntiOverlap(
            float mx,
            float my,
            RoomRecord hostRoom,
            IReadOnlyList<(float Mx, float My)> existingPoints,
            float minDist = 14f)
        {
            if (existingPoints == null || existingPoints.Count == 0)
                return (mx, my);

            float minDistSq = minDist * minDist;
            float baseNearestSq = NearestDistSq(mx, my, existingPoints);
            if (baseNearestSq >= minDistSq)
                return (mx, my);

            float minX = hostRoom != null && hostRoom.W > 8 ? hostRoom.X + 4f : float.NegativeInfinity;
            float maxX = hostRoom != null && hostRoom.W > 8 ? hostRoom.X + hostRoom.W - 4f : float.PositiveInfinity;
            float minY = hostRoom != null && hostRoom.H > 8 ? hostRoom.Y + 4f : float.NegativeInfinity;
            float maxY = hostRoom != null && hostRoom.H > 8 ? hostRoom.Y + hostRoom.H - 4f : float.PositiveInfinity;

            float bestX = mx;
            float bestY = my;
            float bestSq = baseNearestSq;

            for (int i = 0; i < OverlapOffsets.Length; i++)
            {
                float cx = Clamp(mx + OverlapOffsets[i].Dx, minX, maxX);
                float cy = Clamp(my + OverlapOffsets[i].Dy, minY, maxY);
                float dSq = NearestDistSq(cx, cy, existingPoints);
                if (dSq >= minDistSq)
                    return (cx, cy);
                if (dSq > bestSq)
                {
                    bestSq = dSq;
                    bestX = cx;
                    bestY = cy;
                }
            }

            return (bestX, bestY);
        }

        private static float NearestDistSq(float x, float y, IReadOnlyList<(float Mx, float My)> pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = x - pts[i].Mx;
                float dy = y - pts[i].My;
                float dSq = dx * dx + dy * dy;
                if (dSq < best) best = dSq;
            }
            return best;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
