using System;
using System.Collections.Generic;
using GlobalEnums;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public sealed partial class GameStateTracker
    {
        private bool IsRoomInInsetPanel(RoomRecord room)
        {
            var panels = _assets?.Index?.Panels;
            if (room == null || panels == null || panels.Count == 0) return false;
            float cx = room.X + room.W * 0.5f;
            float cy = room.Y + room.H * 0.5f;
            for (int i = 0; i < panels.Count; i++)
            {
                var p = panels[i];
                if (cx >= p.X && cx <= p.X + p.W && cy >= p.Y && cy <= p.Y + p.H)
                    return true;
            }
            return false;
        }

        private void EnsureGameMapSpatialCache(GameMap gameMap)
        {
            if (gameMap == null || ReferenceEquals(_cachedSpatialGameMap, gameMap)) return;
            _cachedSpatialGameMap = gameMap;
            _vanillaSceneBounds.Clear();
            _cachedQuestMarkers.Clear();
            _cachedPoiPins.Clear();
            _cachedBenchPins.Clear();

            Transform gmTf = gameMap.transform;
            foreach (var gms in gameMap.GetComponentsInChildren<GameMapScene>(true))
            {
                if (gms == null) continue;
                if (GameMapSceneExcludeBoundsField?.GetValue(gms) is bool ex && ex) continue;

                string sName = !string.IsNullOrEmpty(gms.Name) ? gms.Name : gms.gameObject.name;
                if (string.IsNullOrEmpty(sName) || !_assets.RoomByScene.TryGetValue(sName, out var room) || room == null)
                    continue;

                // Never snap overworld quest/cocoon projections onto detached interior inset-panel rooms!
                if (IsRoomInInsetPanel(room)) continue;

                float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
                bool gotBounds = false;
                if (GameMapSceneTryBoundsMethod != null)
                {
                    try
                    {
                        object[] args = { default(Bounds) };
                        if (GameMapSceneTryBoundsMethod.Invoke(gms, args) is bool ok && ok && args[0] is Bounds lb && lb.size.sqrMagnitude > 1e-4f)
                        {
                            Vector3 wMin = gms.transform.TransformPoint(lb.min);
                            Vector3 wMax = gms.transform.TransformPoint(lb.max);
                            Vector3 lMin = gmTf.InverseTransformPoint(wMin);
                            Vector3 lMax = gmTf.InverseTransformPoint(wMax);
                            minX = Mathf.Min(lMin.x, lMax.x);
                            maxX = Mathf.Max(lMin.x, lMax.x);
                            minY = Mathf.Min(lMin.y, lMax.y);
                            maxY = Mathf.Max(lMin.y, lMax.y);
                            gotBounds = true;
                        }
                    }
                    catch
                    {
                        // Fall through to SpriteRenderer bounds
                    }
                }

                if (!gotBounds)
                {
                    var sr = gms.GetComponent<SpriteRenderer>() ?? gms.GetComponentInChildren<SpriteRenderer>(true);
                    if (sr != null && sr.sprite != null)
                    {
                        Bounds sb = sr.sprite.bounds;
                        Vector3 wMin = sr.transform.TransformPoint(sb.min);
                        Vector3 wMax = sr.transform.TransformPoint(sb.max);
                        Vector3 lMin = gmTf.InverseTransformPoint(wMin);
                        Vector3 lMax = gmTf.InverseTransformPoint(wMax);
                        minX = Mathf.Min(lMin.x, lMax.x);
                        maxX = Mathf.Max(lMin.x, lMax.x);
                        minY = Mathf.Min(lMin.y, lMax.y);
                        maxY = Mathf.Max(lMin.y, lMax.y);
                        gotBounds = true;
                    }
                }

                // Skip invisible/marker-only sub-scenes that have no actual map sprite bounds
                if (!gotBounds) continue;

                MapZone sceneZone = MapZone.NONE;
                try { sceneZone = gameMap.GetMapZoneForScene(gms.transform); }
                catch { }

                if (sceneZone != MapZone.NONE && (room.En == "Other" || room.Zh == "其他区域"))
                {
                    try
                    {
                        string officialZone = TeamCherry.Localization.Language.Get(sceneZone.ToString(), "Map Zones");
                        if (!string.IsNullOrEmpty(officialZone) && !officialZone.StartsWith("!!", StringComparison.Ordinal))
                            MapLocale.RegisterNativeZoneFallback(room.SceneLower, officialZone.Trim());
                    }
                    catch { }
                }

                _vanillaSceneBounds.Add(new VanillaSceneBounds
                {
                    Room = room,
                    Zone = sceneZone,
                    MinX = minX,
                    MaxX = maxX,
                    MinY = minY,
                    MaxY = maxY,
                    Cx = (minX + maxX) * 0.5f,
                    Cy = (minY + maxY) * 0.5f,
                });
            }

            foreach (var qm in gameMap.GetComponentsInChildren<QuestMapMarker>(true))
            {
                if (qm != null) _cachedQuestMarkers.Add(qm);
            }

            foreach (var mp in gameMap.GetComponentsInChildren<MapPin>(true))
            {
                if (mp == null) continue;
                var sr = mp.GetComponent<SpriteRenderer>() ?? mp.GetComponentInChildren<SpriteRenderer>(true);
                string nm = (mp.gameObject.name + "_" + (sr?.sprite?.name ?? "")).ToLowerInvariant();
                // Cache bench pins separately for indoor bench entrance projection; skip flea tracker & shade/cocoon
                if (nm.Contains("bench"))
                {
                    _cachedBenchPins.Add(mp);
                    continue;
                }
                if (nm.Contains("flea") || nm.Contains("shade") || nm.Contains("cocoon"))
                    continue;
                _cachedPoiPins.Add(mp);
            }
        }

        private bool TryFindVanillaBenchPosInRoom(GameMap gameMap, RoomRecord hostRoom, out float mx, out float my)
        {
            mx = 0f;
            my = 0f;
            if (gameMap == null || hostRoom == null) return false;
            EnsureGameMapSpatialCache(gameMap);
            if (_cachedBenchPins.Count == 0) return false;

            Transform gmTf = gameMap.transform;
            for (int i = 0; i < _cachedBenchPins.Count; i++)
            {
                var mp = _cachedBenchPins[i];
                if (mp == null) continue;

                string parentSceneName = null;
                if (MapPinParentSceneField != null)
                {
                    try
                    {
                        if (MapPinParentSceneField.GetValue(mp) is GameMapScene gms && gms != null)
                            parentSceneName = !string.IsNullOrEmpty(gms.Name) ? gms.Name : gms.gameObject.name;
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(parentSceneName))
                {
                    var anc = mp.GetComponentInParent<GameMapScene>(true);
                    if (anc != null)
                        parentSceneName = !string.IsNullOrEmpty(anc.Name) ? anc.Name : anc.gameObject.name;
                }
                if (string.IsNullOrEmpty(parentSceneName)) continue;

                if (!string.Equals(parentSceneName, hostRoom.RawScene, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(parentSceneName, hostRoom.SceneLower, StringComparison.OrdinalIgnoreCase))
                    continue;

                Vector3 gmLocal = gmTf.InverseTransformPoint(mp.transform.position);
                if (TryProjectIntoKnownRoom(gmLocal, hostRoom, out mx, out my))
                {
                    if (hostRoom.Th >= 35)
                    {
                        float curLy = ((_assets.Index.ImgH - my) + _assets.Index.Oy) - hostRoom.Ry;
                        if (TryEstimateRoomFloorBand(hostRoom, out float floorMinLy, out float floorMaxLy) && curLy > floorMaxLy + 8f)
                        {
                            float clampedLy = Mathf.Clamp(floorMinLy + (floorMaxLy - floorMinLy) * 0.5f, 3f, hostRoom.Th - 3f);
                            my = _assets.Index.ImgH - ((hostRoom.Ry + clampedLy) - _assets.Index.Oy);
                        }
                    }
                    return true;
                }
            }
            return false;
        }

        private void GetHostFallbackBenchPos(RoomRecord hostRoom, out float mx, out float my)
        {
            mx = hostRoom.X + hostRoom.W * 0.5f;
            if (TryEstimateRoomFloorBand(hostRoom, out float floorMinLy, out float floorMaxLy))
            {
                float midLy = Mathf.Clamp(floorMinLy + (floorMaxLy - floorMinLy) * 0.5f, 3f, hostRoom.Th - 3f);
                my = _assets.Index.ImgH - ((hostRoom.Ry + midLy) - _assets.Index.Oy);
            }
            else
            {
                my = hostRoom.Y + hostRoom.H * 0.72f;
            }

            if (hostRoom.Facilities != null && hostRoom.Facilities.Count > 0)
            {
                var facPts = new List<(float Mx, float My)>(hostRoom.Facilities.Count);
                for (int i = 0; i < hostRoom.Facilities.Count; i++)
                    facPts.Add((hostRoom.Facilities[i].Mx, hostRoom.Facilities[i].My));
                var resolved = IndoorBenchResolver.ResolveAntiOverlap(mx, my, hostRoom, facPts, 14f);
                mx = resolved.Mx;
                my = resolved.My;
            }
        }

        private bool TryProjectGameMapLocalPos(
            GameMap gameMap,
            Vector3 gmLocalPos,
            string targetSceneHint,
            MapZone preferredZone,
            out float mx,
            out float my,
            out RoomRecord mappedRoom,
            float maxBoxDistSq = float.MaxValue)
        {
            mx = 0f; my = 0f; mappedRoom = null;
            if (_assets == null || !_assets.IsLoaded || _assets.Index == null) return false;

            if (!string.IsNullOrEmpty(targetSceneHint) &&
                _assets.RoomByScene.TryGetValue(targetSceneHint, out var directRoom) &&
                directRoom != null)
            {
                EnsureGameMapSpatialCache(gameMap);
                mappedRoom = directRoom;
                if (!TryProjectIntoKnownRoom(gmLocalPos, directRoom, out mx, out my))
                {
                    mx = (directRoom.Rx + directRoom.Tw * 0.5f) - _assets.Index.Ox;
                    my = _assets.Index.ImgH - ((directRoom.Ry + directRoom.Th * 0.5f) - _assets.Index.Oy);
                }
                if (directRoom.Th >= 35)
                {
                    float curLy = ((_assets.Index.ImgH - my) + _assets.Index.Oy) - directRoom.Ry;
                    if (TryEstimateRoomFloorBand(directRoom, out float floorMinLy, out float floorMaxLy) && curLy > floorMaxLy + 8f)
                    {
                        float clampedLy = Mathf.Clamp(floorMinLy + (floorMaxLy - floorMinLy) * 0.5f, 3f, directRoom.Th - 3f);
                        my = _assets.Index.ImgH - ((directRoom.Ry + clampedLy) - _assets.Index.Oy);
                    }
                }
                return true;
            }

            EnsureGameMapSpatialCache(gameMap);
            if (_vanillaSceneBounds.Count == 0) return false;

            int FindBest(bool requireZone)
            {
                int bestIdx = -1;
                float bestBoxDistSq = float.MaxValue;
                float bestCenterDistSq = float.MaxValue;
                float px = gmLocalPos.x;
                float py = gmLocalPos.y;

                for (int i = 0; i < _vanillaSceneBounds.Count; i++)
                {
                    var sb = _vanillaSceneBounds[i];
                    if (requireZone && sb.Zone != preferredZone) continue;

                    float cx = Mathf.Clamp(px, sb.MinX, sb.MaxX);
                    float cy = Mathf.Clamp(py, sb.MinY, sb.MaxY);
                    float dx = px - cx;
                    float dy = py - cy;
                    float boxSq = dx * dx + dy * dy;
                    float cdx = px - sb.Cx;
                    float cdy = py - sb.Cy;
                    float cenSq = cdx * cdx + cdy * cdy;

                    if (boxSq < bestBoxDistSq - 1e-4f || (Mathf.Abs(boxSq - bestBoxDistSq) <= 1e-4f && cenSq < bestCenterDistSq))
                    {
                        bestBoxDistSq = boxSq;
                        bestCenterDistSq = cenSq;
                        bestIdx = i;
                    }
                }
                return bestBoxDistSq <= maxBoxDistSq ? bestIdx : -1;
            }

            int idx = preferredZone != MapZone.NONE ? FindBest(requireZone: true) : -1;
            if (idx < 0) idx = FindBest(requireZone: false);
            if (idx < 0) return false;

            var best = _vanillaSceneBounds[idx];
            mappedRoom = best.Room;

            float bw = best.MaxX - best.MinX;
            float bh = best.MaxY - best.MinY;
            float u = bw > 0.05f ? Mathf.Clamp((gmLocalPos.x - best.MinX) / bw, 0.15f, 0.85f) : 0.5f;
            float v = bh > 0.05f ? Mathf.Clamp((gmLocalPos.y - best.MinY) / bh, 0.15f, 0.85f) : 0.5f;

            mx = (mappedRoom.Rx + u * mappedRoom.Tw) - _assets.Index.Ox;
            my = _assets.Index.ImgH - ((mappedRoom.Ry + v * mappedRoom.Th) - _assets.Index.Oy);
            return true;
        }

        private bool TryProjectIntoKnownRoom(Vector3 gmLocalPos, RoomRecord room, out float mx, out float my)
        {
            mx = 0f;
            my = 0f;
            if (room == null || _assets == null || !_assets.IsLoaded || _assets.Index == null) return false;

            for (int i = 0; i < _vanillaSceneBounds.Count; i++)
            {
                var sb = _vanillaSceneBounds[i];
                if (sb.Room == null || sb.Room.Id != room.Id) continue;

                float bw = sb.MaxX - sb.MinX;
                float bh = sb.MaxY - sb.MinY;
                float u = bw > 0.05f ? Mathf.Clamp((gmLocalPos.x - sb.MinX) / bw, 0.12f, 0.88f) : 0.5f;
                float v = bh > 0.05f ? Mathf.Clamp((gmLocalPos.y - sb.MinY) / bh, 0.12f, 0.88f) : 0.5f;

                mx = (room.Rx + u * room.Tw) - _assets.Index.Ox;
                my = _assets.Index.ImgH - ((room.Ry + v * room.Th) - _assets.Index.Oy);
                return true;
            }
            return false;
        }

        private bool TryEstimateRoomFloorBand(RoomRecord room, out float minLy, out float maxLy)
        {
            minLy = float.MaxValue;
            maxLy = float.MinValue;
            if (room == null || _assets?.Index == null) return false;

            int count = 0;
            if (room.Benches != null)
            {
                for (int i = 0; i < room.Benches.Count; i++)
                {
                    float ly = room.Benches[i].Ly;
                    if (ly < minLy) minLy = ly;
                    if (ly > maxLy) maxLy = ly;
                    count++;
                }
            }

            if (room.Transitions != null)
            {
                for (int i = 0; i < room.Transitions.Count; i++)
                {
                    var tr = room.Transitions[i];
                    float ly = ((_assets.Index.ImgH - tr.My) + _assets.Index.Oy) - room.Ry;
                    if (!tr.IsDoor && ly > room.Th * 0.45f) continue;
                    if (ly < 1f || ly > room.Th - 1f) continue;
                    if (ly < minLy) minLy = ly;
                    if (ly > maxLy) maxLy = ly;
                    count++;
                }
            }

            return count > 0 && minLy <= maxLy;
        }

        private void AppendNativeQuestPins(GameMap gameMap, bool isChineseUi, bool showTechnicalSceneIds)
        {
            EnsureGameMapSpatialCache(gameMap);
            if (_cachedQuestMarkers.Count == 0) return;

            Transform gmTf = gameMap.transform;
            for (int i = 0; i < _cachedQuestMarkers.Count; i++)
            {
                var qm = _cachedQuestMarkers[i];
                if (qm == null) continue;

                bool active = false;
                if (QuestMarkerIsActiveMethod != null)
                {
                    try
                    {
                        if (QuestMarkerIsActiveMethod.Invoke(qm, new object[] { false, MapZone.NONE }) is bool ok)
                            active = ok;
                    }
                    catch
                    {
                        active = qm.gameObject.activeSelf;
                    }
                }
                else
                {
                    active = qm.gameObject.activeSelf;
                }
                if (!active) continue;

                // Respect DeactivatePlayerDataTest (e.g. already completed shrine/bellbeast sub-targets!)
                var deact = qm.GetComponent<DeactivatePlayerDataTest>();
                if (deact != null && DeactPdTestField != null)
                {
                    try
                    {
                        if (DeactPdTestField.GetValue(deact) is PlayerDataTest pdt && pdt.IsFulfilled)
                            continue;
                    }
                    catch
                    {
                        // Ignore malformed test
                    }
                }

                string targetScene = QuestMarkerTargetSceneField?.GetValue(qm) as string;
                MapZone qZone = QuestMarkerQuickZoneField?.GetValue(qm) is MapZone mz ? mz : MapZone.NONE;

                // Use MapMarkerArrow.initialPos (unclamped true map location!) instead of viewport-clamped transform.position
                Vector3 pinWorld = qm.transform.position;
                if (MapMarkerInitialPosField?.GetValue(qm) is Vector2 initPos && initPos.sqrMagnitude > 1e-4f)
                {
                    pinWorld = qm.transform.parent != null
                        ? qm.transform.parent.TransformPoint(new Vector3(initPos.x, initPos.y, 0f))
                        : new Vector3(initPos.x, initPos.y, 0f);
                }
                Vector3 pinLocal = gmTf.InverseTransformPoint(pinWorld);
                if (!TryProjectGameMapLocalPos(gameMap, pinLocal, targetScene, qZone, out float mx, out float my, out var room) || room == null)
                    continue;

                // Resolve native Sprite & official localized quest display name
                Sprite sp = null;
                var sr = qm.GetComponent<SpriteRenderer>() ?? qm.GetComponentInChildren<SpriteRenderer>(true);
                if (sr != null && sr.sprite != null) sp = sr.sprite;

                string title = MapLocale.T(isChineseUi, "Quest", "任务目标");
                var quest = QuestMarkerQuestField?.GetValue(qm) as BasicQuestBase;
                if (quest != null)
                {
                    try
                    {
                        string disp = quest.DisplayName;
                        if (!string.IsNullOrEmpty(disp)) title = disp.Trim();
                        else if (!string.IsNullOrEmpty(quest.name)) title = quest.name;
                    }
                    catch
                    {
                        if (!string.IsNullOrEmpty(quest.name)) title = quest.name;
                    }
                    if (sp == null)
                    {
                        try { sp = quest.GetPopupIcon(); }
                        catch { }
                    }
                }
                if (sp == null) sp = _fallbackSprites["quest"];

                string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                float lx = Mathf.Clamp((mx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f);
                float ly = Mathf.Clamp(((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f);

                VisiblePins.Add(new MapPinTarget
                {
                    IsBench = false,
                    IsQuest = true,
                    IsCollected = false,
                    Key = $"quest_{qm.gameObject.name}_{room.SceneLower}",
                    RawScene = room.RawScene,
                    SceneLower = room.SceneLower,
                    EntryGate = room.EntryGate,
                    Title = title,
                    Subtitle = $"{MapLocale.CategoryName(isChineseUi, "quest")} · {roomLabel}",
                    Cat = "quest",
                    Lx = lx,
                    Ly = ly,
                    Mx = mx,
                    My = my,
                    SafeX = lx,
                    SafeY = ly,
                    Sprite = sp,
                    Tint = Color.white,
                });
            }
        }

        internal static string ResolvePoiDisplayTitle(string rawName, string spriteName, bool zh)
        {
            string s = (rawName + "_" + spriteName).ToLowerInvariant();
            if (s.Contains("stag") || s.Contains("bellway") || s.Contains("bellbeast"))
                return MapLocale.T(zh, "Bellway Station", "钟道车站");
            if (s.Contains("tube") || s.Contains("ventrica"))
                return MapLocale.T(zh, "Ventrica Station", "传运站");
            if (s.Contains("boat") || s.Contains("ferry") || s.Contains("dock"))
                return MapLocale.T(zh, "Boat / Dock", "渡船 / 船坞");
            if (s.Contains("shop") || s.Contains("vendor") || s.Contains("merchant") || s.Contains("shakra") || s.Contains("mapper"))
                return MapLocale.T(zh, "Merchant / Shop", "商人 / 商店");
            if (s.Contains("spa") || s.Contains("spring") || s.Contains("bath"))
                return MapLocale.T(zh, "Hot Spring", "温泉");
            if (s.Contains("smith") || s.Contains("forge") || s.Contains("craft"))
                return MapLocale.T(zh, "Forge / Smith", "铁匠 / 锻造");
            if (s.Contains("shrine") || s.Contains("bell"))
                return MapLocale.T(zh, "Bellshrine", "钟之圣坛");
            if (s.Contains("caravan") || s.Contains("camp"))
                return MapLocale.T(zh, "Caravan", "商队营地");
            return MapLocale.T(zh, "Landmark", "原生设施");
        }

        private static bool IsActiveUnderGameMap(Transform t, Transform gameMapRoot)
        {
            for (var cur = t; cur != null && cur != gameMapRoot; cur = cur.parent)
            {
                if (!cur.gameObject.activeSelf) return false;
            }
            return true;
        }

        private void AppendNativePoiPins(GameMap gameMap, PlayerData pd, bool revealAllTerrain, bool isChineseUi, bool showTechnicalSceneIds)
        {
            EnsureGameMapSpatialCache(gameMap);
            if (_cachedPoiPins.Count == 0) return;

            Transform gmTf = gameMap.transform;
            var usedRoomPositions = new List<(int RoomId, float Mx, float My)>(16);
            var claimedFacilities = new HashSet<(int RoomId, int FacIdx)>();

            for (int i = 0; i < _cachedPoiPins.Count; i++)
            {
                var mp = _cachedPoiPins[i];
                if (mp == null) continue;

                // Strictly honor Silksong's own activation hierarchy below GameMap unless full-map reveal cheat is ON
                if (!revealAllTerrain && (!mp.IsActive || !IsActiveUnderGameMap(mp.transform, gmTf)))
                    continue;

                var sr = mp.GetComponent<SpriteRenderer>() ?? mp.GetComponentInChildren<SpriteRenderer>(true);
                Sprite sp = sr != null && sr.sprite != null ? sr.sprite : _fallbackSprites["poi"];

                var parentScene = (MapPinParentSceneField?.GetValue(mp) as GameMapScene)
                    ?? mp.GetComponentInParent<GameMapScene>(true);
                if (parentScene == null) continue;

                string hintScene = !string.IsNullOrEmpty(parentScene.Name) ? parentScene.Name : parentScene.gameObject.name;
                if (string.IsNullOrEmpty(hintScene) || !TryResolveRoomByHintScene(hintScene, out var room) || room == null)
                    continue;

                // Honor fog/discovery rule on the parent room unless RevealAllTerrain is ON
                if (!revealAllTerrain && room.Id >= 0 && room.Id < RoomVisited.Length && !(RoomVisited[room.Id] && RoomHasZoneMap[room.Id]))
                    continue;

                Vector3 pinLocal = gmTf.InverseTransformPoint(mp.transform.position);
                string pinNameLower = ((mp.gameObject.name ?? "") + "_" + (sp != null ? sp.name : "")).ToLowerInvariant();
                string wantedKind = NativePinHelpers.ResolveFacilityKindForPin(pinNameLower);
                float mx = 0f, my = 0f;
                bool positioned = false;
                bool hasExactPhysicalAnchor = false;
                bool hasCustomSafeSpot = false;
                float safeX = 0f, safeY = 0f;

                // 1. Scanned physical functional facilities (Bellway / Ventrica / Boat / ShopOwner* / Mapper / Spa water / Librarian):
                //    Combines vanilla MapPin visibility & icon with exact scanned world coordinates & tilemap-verified SafeX/SafeY.
                if (!string.IsNullOrEmpty(wantedKind) && room.Facilities != null && room.Facilities.Count > 0)
                {
                    bool hasProj = TryProjectIntoKnownRoom(pinLocal, room, out float projMx, out float projMy);
                    int bestIdx = -1;
                    bool bestCondOk = false;
                    float bestDistSq = float.MaxValue;

                    for (int f = 0; f < room.Facilities.Count; f++)
                    {
                        var fac = room.Facilities[f];
                        if (!string.Equals(fac.Kind, wantedKind, StringComparison.Ordinal)) continue;
                        if (claimedFacilities.Contains((room.Id, f))) continue;

                        bool condOk = EvaluateConditions(fac.Conds, pd);
                        float distSq = hasProj
                            ? ((fac.Mx - projMx) * (fac.Mx - projMx) + (fac.My - projMy) * (fac.My - projMy))
                            : fac.Ly * fac.Ly;

                        if (bestIdx < 0 || (condOk && !bestCondOk) || (condOk == bestCondOk && distSq < bestDistSq))
                        {
                            bestIdx = f;
                            bestCondOk = condOk;
                            bestDistSq = distSq;
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        var chosen = room.Facilities[bestIdx];
                        claimedFacilities.Add((room.Id, bestIdx));
                        mx = chosen.Mx;
                        my = chosen.My;
                        safeX = chosen.SafeX;
                        safeY = chosen.SafeY;
                        positioned = true;
                        hasExactPhysicalAnchor = true;
                        hasCustomSafeSpot = true;
                    }
                }

                // 2. Adjacent-room fast-travel/dock transition door fallback (e.g. Bonetown -> bellway_01, Bay_Cave_01 -> bay_submersible)
                if (!positioned && (wantedKind == "bellway" || wantedKind == "ventrica" || wantedKind == "boat")
                    && room.Transitions != null && room.Transitions.Count > 0)
                {
                    TransitionRecord bestDoor = null;
                    for (int t = 0; t < room.Transitions.Count; t++)
                    {
                        var tr = room.Transitions[t];
                        string tgt = (tr.TargetLower ?? "").ToLowerInvariant();
                        bool match = wantedKind == "bellway"
                            ? tgt.Contains("bellway")
                            : (wantedKind == "ventrica"
                                ? (tgt.Contains("tube") || tgt.Contains("ventrica"))
                                : (tgt.Contains("boat") || tgt.Contains("submersible")));
                        if (!match && !string.IsNullOrEmpty(tr.TargetLower)
                            && _assets.RoomByScene.TryGetValue(tr.TargetLower, out var dstRoom)
                            && dstRoom?.Facilities != null)
                        {
                            for (int f = 0; f < dstRoom.Facilities.Count; f++)
                            {
                                if (string.Equals(dstRoom.Facilities[f].Kind, wantedKind, StringComparison.Ordinal))
                                {
                                    match = true;
                                    break;
                                }
                            }
                        }
                        if (!match) continue;
                        if (bestDoor == null || (tr.IsDoor && !bestDoor.IsDoor))
                            bestDoor = tr;
                    }
                    if (bestDoor != null)
                    {
                        mx = bestDoor.Mx;
                        my = bestDoor.My;
                        positioned = true;
                        hasExactPhysicalAnchor = true;
                    }
                }

                // 3. Fallback: project directly into the known parent room's vanilla bounds (never mis-match neighbor rooms!)
                if (!positioned && TryProjectIntoKnownRoom(pinLocal, room, out mx, out my))
                {
                    positioned = true;
                }

                if (!positioned)
                {
                    mx = (room.Rx + room.Tw * 0.5f) - _assets.Index.Ox;
                    my = _assets.Index.ImgH - ((room.Ry + room.Th * 0.5f) - _assets.Index.Oy);
                }

                // 4. Tall outdoor rooms fallback (only when no exact physical door/facility anchor was found):
                //    prevent vanilla schematic MapPins from floating high in empty sky by clamping Y to the room's walkable floor band.
                if (!hasExactPhysicalAnchor && room.Th >= 35)
                {
                    float curLy = ((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry;
                    if (TryEstimateRoomFloorBand(room, out float floorMinLy, out float floorMaxLy) && curLy > floorMaxLy + 8f)
                    {
                        float clampedLy = Mathf.Clamp(floorMinLy + (floorMaxLy - floorMinLy) * 0.5f, 3f, room.Th - 3f);
                        my = _assets.Index.ImgH - ((room.Ry + clampedLy) - _assets.Index.Oy);
                    }
                }

                // Gently separate genuinely overlapping pins without drifting distinct physical anchors (e.g. Bellway & nearby Shop)
                float overlapThreshold = hasExactPhysicalAnchor ? 5f : 12f;
                int overlapCount = 0;
                for (int u = 0; u < usedRoomPositions.Count; u++)
                {
                    var prev = usedRoomPositions[u];
                    if (prev.RoomId == room.Id && Mathf.Abs(prev.Mx - mx) < overlapThreshold && Mathf.Abs(prev.My - my) < overlapThreshold)
                        overlapCount++;
                }
                if (overlapCount > 0)
                {
                    float sign = (overlapCount % 2 == 1) ? 1f : -1f;
                    int ring = (overlapCount + 1) / 2;
                    mx += sign * ring * (hasExactPhysicalAnchor ? 8f : 16f);
                }
                usedRoomPositions.Add((room.Id, mx, my));

                string title = ResolvePoiDisplayTitle(mp.gameObject.name, sp != null ? sp.name : "", isChineseUi);
                string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                float lx = Mathf.Clamp((mx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f);
                float ly = Mathf.Clamp(((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f);

                VisiblePins.Add(new MapPinTarget
                {
                    IsBench = false,
                    IsPoi = true,
                    IsCollected = false,
                    HasPrecomputedSafeSpot = hasCustomSafeSpot,
                    Key = $"poi_{mp.gameObject.name}_{room.SceneLower}",
                    RawScene = room.RawScene,
                    SceneLower = room.SceneLower,
                    EntryGate = room.EntryGate,
                    Title = title,
                    Subtitle = roomLabel,
                    Cat = "poi",
                    Lx = lx,
                    Ly = ly,
                    Mx = mx,
                    My = my,
                    SafeX = hasCustomSafeSpot ? safeX : lx,
                    SafeY = hasCustomSafeSpot ? safeY : ly,
                    Sprite = sp,
                    Tint = Color.white,
                });
            }
        }

        private bool TryResolveRoomByHintScene(string hintScene, out RoomRecord room)
        {
            room = null;
            if (string.IsNullOrEmpty(hintScene) || _assets?.RoomByScene == null) return false;
            if (_assets.RoomByScene.TryGetValue(hintScene, out room) && room != null)
                return true;

            string cur = hintScene;
            for (int pass = 0; pass < 2; pass++)
            {
                string stripped = NativePinHelpers.StripOneVanillaSubSceneSuffix(cur);
                if (stripped == null) break;
                cur = stripped;
                if (_assets.RoomByScene.TryGetValue(cur, out room) && room != null)
                    return true;
            }

            room = null;
            return false;
        }

        private void AppendPlayerCustomMarkers(GameMap gameMap, PlayerData pd, bool revealAllTerrain, bool isChineseUi, bool showTechnicalSceneIds)
        {
            if (pd == null || pd.placedMarkers == null || pd.placedMarkers.Length == 0) return;
            EnsureGameMapSpatialCache(gameMap);
            var templates = GameMapMarkerTemplatesField?.GetValue(gameMap) as GameObject[];
            int rCount = _assets?.Index?.Rooms?.Count ?? 0;

            for (int c = 0; c < pd.placedMarkers.Length; c++)
            {
                var wrapped = pd.placedMarkers[c];
                var list = wrapped?.List;
                if (list == null || list.Count == 0) continue;

                Sprite sp = _fallbackSprites["marker"];
                if (templates != null && c < templates.Length && templates[c] != null)
                {
                    var sr = templates[c].GetComponent<SpriteRenderer>() ?? templates[c].GetComponentInChildren<SpriteRenderer>(true);
                    if (sr != null && sr.sprite != null) sp = sr.sprite;
                }

                for (int k = 0; k < list.Count; k++)
                {
                    Vector2 mpPos = list[k];
                    // Reject uninitialized (0, 0) sentinel coordinates and far out-of-bounds coordinates
                    // so invalid markers never snap into an unrelated room (e.g. unexplored DLC corner).
                    if (mpPos.sqrMagnitude < 1e-4f) continue;
                    if (!TryProjectGameMapLocalPos(gameMap, new Vector3(mpPos.x, mpPos.y, 0f), null, MapZone.NONE, out float mx, out float my, out var room, maxBoxDistSq: 4.0f) || room == null)
                        continue;

                    if (!revealAllTerrain && room.Id >= 0 && room.Id < rCount && !RoomHasZoneMap[room.Id] && !RoomVisited[room.Id])
                        continue;

                    string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                    float lx = Mathf.Clamp((mx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f);
                    float ly = Mathf.Clamp(((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f);

                    VisiblePins.Add(new MapPinTarget
                    {
                        IsBench = false,
                        IsPlayerMarker = true,
                        MarkerColorIndex = c,
                        MarkerListIndex = k,
                        IsCollected = false,
                        Key = $"marker_{c}_{k}_{room.SceneLower}",
                        RawScene = room.RawScene,
                        SceneLower = room.SceneLower,
                        EntryGate = room.EntryGate,
                        Title = MapLocale.T(isChineseUi, $"Custom Marker #{c + 1}", $"原版自插图钉 #{c + 1}"),
                        Subtitle = roomLabel,
                        Cat = "marker",
                        Lx = lx,
                        Ly = ly,
                        Mx = mx,
                        My = my,
                        SafeX = lx,
                        SafeY = ly,
                        Sprite = sp,
                        Tint = Color.white,
                    });
                }
            }
        }

        private const int MaxNativeMarkersPerColor = 9;

        public bool TryProjectRealMapToGameMapLocalPos(GameMap gameMap, RoomRecord room, float mx, float my, out Vector2 gmLocalPos)
        {
            gmLocalPos = Vector2.zero;
            if (gameMap == null || room == null || _assets == null || !_assets.IsLoaded || _assets.Index == null)
                return false;

            EnsureGameMapSpatialCache(gameMap);
            for (int i = 0; i < _vanillaSceneBounds.Count; i++)
            {
                var sb = _vanillaSceneBounds[i];
                if (sb.Room == null || sb.Room.Id != room.Id) continue;

                float u = room.Tw > 0.05f ? Mathf.Clamp01(((mx + _assets.Index.Ox) - room.Rx) / room.Tw) : 0.5f;
                float v = room.Th > 0.05f ? Mathf.Clamp01((((_assets.Index.ImgH - my) + _assets.Index.Oy) - room.Ry) / room.Th) : 0.5f;
                gmLocalPos = new Vector2(Mathf.Lerp(sb.MinX, sb.MaxX, u), Mathf.Lerp(sb.MinY, sb.MaxY, v));
                return true;
            }

            // Fallback for sub-rooms without a dedicated vanilla GameMapScene sprite:
            // anchor to the nearest vanilla room in the same zone (within 150 map units).
            int bestIdx = -1;
            float bestDistSq = 150f * 150f;
            for (int i = 0; i < _vanillaSceneBounds.Count; i++)
            {
                var sb = _vanillaSceneBounds[i];
                var r = sb.Room;
                if (r == null) continue;
                if (!string.IsNullOrEmpty(room.En) && !string.Equals(r.En, room.En, StringComparison.Ordinal))
                    continue;
                float rcx = (r.Rx + r.Tw * 0.5f) - _assets.Index.Ox;
                float rcy = _assets.Index.ImgH - ((r.Ry + r.Th * 0.5f) - _assets.Index.Oy);
                float dx = mx - rcx;
                float dy = my - rcy;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                var sb = _vanillaSceneBounds[bestIdx];
                var r = sb.Room;
                float u = r.Tw > 0.05f ? Mathf.Clamp01(((mx + _assets.Index.Ox) - r.Rx) / r.Tw) : 0.5f;
                float v = r.Th > 0.05f ? Mathf.Clamp01((((_assets.Index.ImgH - my) + _assets.Index.Oy) - r.Ry) / r.Th) : 0.5f;
                gmLocalPos = new Vector2(Mathf.Lerp(sb.MinX, sb.MaxX, u), Mathf.Lerp(sb.MinY, sb.MaxY, v));
                return true;
            }
            return false;
        }

        public bool TryPlaceNativeMarker(
            GameMap gameMap,
            PlayerData pd,
            int colorIdx,
            RoomRecord room,
            float mx,
            float my,
            out int remainingSpare)
        {
            remainingSpare = 0;
            if (gameMap == null || pd == null || room == null) return false;
            if (colorIdx < 0 || colorIdx >= 5) return false;

            if (pd.placedMarkers == null)
                pd.placedMarkers = new WrappedVector2List[5];
            else if (pd.placedMarkers.Length <= colorIdx)
                Array.Resize(ref pd.placedMarkers, Math.Max(5, colorIdx + 1));

            var wrapped = pd.placedMarkers[colorIdx];
            if (wrapped == null)
            {
                wrapped = new WrappedVector2List();
                pd.placedMarkers[colorIdx] = wrapped;
            }
            var list = wrapped.List;
            if (list == null) return false;
            if (list.Count >= MaxNativeMarkersPerColor) return false;

            if (!TryProjectRealMapToGameMapLocalPos(gameMap, room, mx, my, out Vector2 gmPos))
                return false;

            list.Add(gmPos);
            remainingSpare = Math.Max(0, MaxNativeMarkersPerColor - list.Count);
            TrySyncVanillaMapMarkers(gameMap);
            return true;
        }

        public bool TryRemoveNativeMarker(GameMap gameMap, PlayerData pd, int colorIdx, int listIdx)
        {
            if (pd?.placedMarkers == null || colorIdx < 0 || colorIdx >= pd.placedMarkers.Length)
                return false;
            var list = pd.placedMarkers[colorIdx]?.List;
            if (list == null || listIdx < 0 || listIdx >= list.Count)
                return false;

            list.RemoveAt(listIdx);
            TrySyncVanillaMapMarkers(gameMap);
            return true;
        }

        private void TrySyncVanillaMapMarkers(GameMap gameMap)
        {
            if (gameMap == null) return;
            try
            {
                GameReflection.GameMapSetupMapMarkers?.Invoke(gameMap, null);
            }
            catch (Exception ex)
            {
                LogProbeDebug("同步原版地图图钉", ex);
            }
        }

        public bool TryGetCocoonTarget(bool isChineseUi, bool showTechnicalSceneIds, out MapPinTarget target)
        {
            target = default;
            if (!TryGetCocoonMapPos(out float cmx, out float cmy, out var room)) return false;

            var pd = PlayerData.instance;
            int rosaries = pd != null ? pd.HeroCorpseMoneyPool : 0;
            string roomLabel = room != null
                ? MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds)
                : (pd?.HeroCorpseScene ?? "");
            string sub = rosaries > 0
                ? MapLocale.T(isChineseUi, $"{roomLabel} · {rosaries} Rosaries", $"{roomLabel} · 内含 {rosaries} 念珠")
                : roomLabel;

            float lx = room != null ? Mathf.Clamp((cmx + _assets.Index.Ox) - room.Rx, 2f, room.Tw - 2f) : 0f;
            float ly = room != null ? Mathf.Clamp(((_assets.Index.ImgH - cmy) + _assets.Index.Oy) - room.Ry, 2f, room.Th - 2f) : 0f;

            target = new MapPinTarget
            {
                IsBench = false,
                IsCocoon = true,
                IsCollected = false,
                Key = $"cocoon_{(room != null ? room.SceneLower : "unknown")}",
                RawScene = room != null ? room.RawScene : (pd?.HeroCorpseScene ?? ""),
                SceneLower = room != null ? room.SceneLower : "",
                EntryGate = room != null ? room.EntryGate : "left1",
                Title = MapLocale.T(isChineseUi, "Silk Cocoon", "死亡丝茧"),
                Subtitle = sub,
                Cat = "cocoon",
                Lx = lx,
                Ly = ly,
                Mx = cmx,
                My = cmy,
                SafeX = lx,
                SafeY = ly,
                Sprite = CocoonSprite,
                Tint = Color.white,
            };
            return true;
        }

        public bool TryGetCocoonMapPos(out float mx, out float my) => TryGetCocoonMapPos(out mx, out my, out _);

        public bool TryGetCocoonMapPos(out float mx, out float my, out RoomRecord mappedRoom)
        {
            mx = 0f; my = 0f; mappedRoom = null;
            if (!_assets.IsLoaded || _assets.Index == null) return false;
            var pd = PlayerData.instance;
            if (pd == null || string.IsNullOrEmpty(pd.HeroCorpseScene)) return false;

            if (_assets.RoomByScene.TryGetValue(pd.HeroCorpseScene, out var room) && room != null)
            {
                mappedRoom = room;
                Vector2 p = pd.HeroDeathScenePos;
                float lx = p.x;
                float ly = p.y;
                if ((lx < 0f || lx > room.Tw + 4f || ly < 0f || ly > room.Th + 4f) &&
                    pd.HeroDeathSceneSize.x > 1f && pd.HeroDeathSceneSize.y > 1f)
                {
                    lx = Mathf.Clamp01(p.x / pd.HeroDeathSceneSize.x) * room.Tw;
                    ly = Mathf.Clamp01(p.y / pd.HeroDeathSceneSize.y) * room.Th;
                }
                mx = (room.Rx + Mathf.Clamp(lx, 0f, room.Tw)) - _assets.Index.Ox;
                my = _assets.Index.ImgH - ((room.Ry + Mathf.Clamp(ly, 0f, room.Th)) - _assets.Index.Oy);
                return true;
            }

            // Fallback for sub-scenes not directly in RoomByScene: project via GameMap's Shade Pos!
            var gm = _cachedSpatialGameMap ?? GameManager.instance?.gameMap?.GetComponent<GameMap>();
            if (gm != null)
            {
                Transform shadeT = gm.transform.Find("Shade Pos");
                if (shadeT != null)
                {
                    Vector3 localPos = gm.transform.InverseTransformPoint(shadeT.position);
                    return TryProjectGameMapLocalPos(gm, localPos, null, MapZone.NONE, out mx, out my, out mappedRoom);
                }
            }

            return false;
        }
    }

    internal static class NativePinHelpers
    {
        private static readonly string[] VanillaSubSceneSuffixes =
        {
            "_right",
            "_left",
            "_top",
            "_bot",
            "_bottom",
            "_main",
            "_destroyed",
        };

        internal static string NormalizeVanillaMapSceneName(string hintScene)
        {
            if (string.IsNullOrEmpty(hintScene)) return hintScene ?? "";
            string cur = hintScene;
            for (int pass = 0; pass < 2; pass++)
            {
                string stripped = StripOneVanillaSubSceneSuffix(cur);
                if (stripped == null) break;
                cur = stripped;
            }
            return cur;
        }

        internal static string StripOneVanillaSubSceneSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < VanillaSubSceneSuffixes.Length; i++)
            {
                string sfx = VanillaSubSceneSuffixes[i];
                if (name.Length > sfx.Length && name.EndsWith(sfx, StringComparison.OrdinalIgnoreCase))
                    return name.Substring(0, name.Length - sfx.Length);
            }
            return null;
        }

        internal static string ResolveFacilityKindForPin(string pinNameLower)
        {
            if (string.IsNullOrEmpty(pinNameLower)) return null;
            if (pinNameLower.Contains("bellway") || pinNameLower.Contains("stag") || pinNameLower.Contains("bellbeast"))
                return "bellway";
            if (pinNameLower.Contains("tube") || pinNameLower.Contains("ventrica"))
                return "ventrica";
            if (pinNameLower.Contains("mapper") || pinNameLower.Contains("shakra") || pinNameLower.Contains("cartographer"))
                return "mapper";
            if (pinNameLower.Contains("shop") || pinNameLower.Contains("merchant") || pinNameLower.Contains("vendor")
                || pinNameLower.Contains("forge") || pinNameLower.Contains("craft") || pinNameLower.Contains("smith"))
                return "shop";
            if (pinNameLower.Contains("spa") || pinNameLower.Contains("spring") || pinNameLower.Contains("bath"))
                return "spa";
            if (pinNameLower.Contains("boat") || pinNameLower.Contains("ferry") || pinNameLower.Contains("dock"))
                return "boat";
            return null;
        }
    }
}
