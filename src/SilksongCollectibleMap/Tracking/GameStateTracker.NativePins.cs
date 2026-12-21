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

        private static Transform GetGameMapMarkerSpace(GameMap gameMap)
        {
            if (gameMap == null) return null;
            return (GameReflection.GameMapMarkerParent?.GetValue(gameMap) as Transform) ?? ((Component)gameMap).transform;
        }

        private void EnsureGameMapSpatialCache(GameMap gameMap)
        {
            if (gameMap == null || ReferenceEquals(_cachedSpatialGameMap, gameMap)) return;
            _cachedSpatialGameMap = gameMap;
            _vanillaSceneBounds.Clear();
            _cachedQuestMarkers.Clear();
            _cachedPoiPins.Clear();
            _cachedBenchPins.Clear();

            Transform targetSpace = GetGameMapMarkerSpace(gameMap);
            var boundsIndexByRoomId = new Dictionary<int, int>(256);
            foreach (var gms in gameMap.GetComponentsInChildren<GameMapScene>(true))
            {
                if (gms == null) continue;
                if (GameMapSceneExcludeBoundsField?.GetValue(gms) is bool ex && ex) continue;

                Transform gmsTf = ((Component)gms).transform;
                string sName = !string.IsNullOrEmpty(gms.Name) ? gms.Name : ((Component)gms).gameObject.name;
                if (string.IsNullOrEmpty(sName) || !TryResolveRoomByHintScene(sName, out var room) || room == null)
                    continue;

                // Never snap overworld quest/cocoon projections onto detached interior inset-panel rooms!
                if (IsRoomInInsetPanel(room)) continue;

                float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
                bool gotBounds = false;

                // Use 2-arg TryGetSpriteBounds(targetSpace, out lb) only when gms is a child of targetSpace
                // (avoids a vanilla non-child branch bug where TransformVector is used instead of InverseTransformVector).
                if (GameReflection.GameMapSceneTryBoundsInSpace != null && gmsTf.IsChildOf(targetSpace))
                {
                    try
                    {
                        object[] args = { targetSpace, default(Bounds) };
                        if (GameReflection.GameMapSceneTryBoundsInSpace.Invoke(gms, args) is bool ok && ok && args[1] is Bounds lb && lb.size.sqrMagnitude > 1e-4f)
                        {
                            minX = Mathf.Min(lb.min.x, lb.max.x);
                            maxX = Mathf.Max(lb.min.x, lb.max.x);
                            minY = Mathf.Min(lb.min.y, lb.max.y);
                            maxY = Mathf.Max(lb.min.y, lb.max.y);
                            gotBounds = true;
                        }
                    }
                    catch
                    {
                        // Fall through to 1-arg world-space TryGetSpriteBounds
                    }
                }

                // 1-arg TryGetSpriteBounds(out wb) already returns WORLD-SPACE bounds — do NOT TransformPoint again!
                if (!gotBounds && GameMapSceneTryBoundsMethod != null)
                {
                    try
                    {
                        object[] args = { default(Bounds) };
                        if (GameMapSceneTryBoundsMethod.Invoke(gms, args) is bool ok && ok && args[0] is Bounds wb && wb.size.sqrMagnitude > 1e-4f)
                        {
                            Vector3 lMin = targetSpace.InverseTransformPoint(wb.min);
                            Vector3 lMax = targetSpace.InverseTransformPoint(wb.max);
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
                        Vector3 lMin = targetSpace.InverseTransformPoint(wMin);
                        Vector3 lMax = targetSpace.InverseTransformPoint(wMax);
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
                try { sceneZone = gameMap.GetMapZoneForScene(gmsTf); }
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

                if (boundsIndexByRoomId.TryGetValue(room.Id, out int existingIdx))
                {
                    var existing = _vanillaSceneBounds[existingIdx];
                    NativePinHelpers.MergeBounds(
                        existing.MinX, existing.MaxX, existing.MinY, existing.MaxY,
                        minX, maxX, minY, maxY,
                        out float mMinX, out float mMaxX, out float mMinY, out float mMaxY);
                    existing.MinX = mMinX;
                    existing.MaxX = mMaxX;
                    existing.MinY = mMinY;
                    existing.MaxY = mMaxY;
                    existing.Cx = (mMinX + mMaxX) * 0.5f;
                    existing.Cy = (mMinY + mMaxY) * 0.5f;
                    if (existing.Zone == MapZone.NONE && sceneZone != MapZone.NONE)
                        existing.Zone = sceneZone;
                    _vanillaSceneBounds[existingIdx] = existing;
                }
                else
                {
                    boundsIndexByRoomId[room.Id] = _vanillaSceneBounds.Count;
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
            }

            foreach (var qm in gameMap.GetComponentsInChildren<QuestMapMarker>(true))
            {
                if (qm != null) _cachedQuestMarkers.Add(qm);
            }

            var fleaPinParents = new List<Transform>(8);
            try
            {
                if (GameReflection.GameMapFleaPinParents?.GetValue(gameMap) is System.Collections.IEnumerable parents)
                {
                    foreach (var p in parents)
                    {
                        Transform tf = (p as Component)?.transform ?? (p as GameObject)?.transform;
                        if (tf != null) fleaPinParents.Add(tf);
                    }
                }
            }
            catch (Exception ex)
            {
                LogProbeDebug("读取跳蚤追踪父节点", ex);
            }

            foreach (var mp in gameMap.GetComponentsInChildren<MapPin>(true))
            {
                if (mp == null) continue;
                var mpComp = (Component)mp;
                var mpTf = mpComp.transform;
                var mpGo = mpComp.gameObject;
                var sr = mp.GetComponent<SpriteRenderer>() ?? mp.GetComponentInChildren<SpriteRenderer>(true);
                string nm = (mpGo.name + "_" + (sr?.sprite?.name ?? "")).ToLowerInvariant();
                // Cache bench pins separately for indoor bench entrance projection; skip flea tracker & shade/cocoon
                if (nm.Contains("bench"))
                {
                    _cachedBenchPins.Add(mp);
                    continue;
                }
                bool isFleaTrackerPin = IsInFleaPinHierarchy(mpTf, fleaPinParents);
                if (NativePinHelpers.ShouldSkipNativePoiPin(nm, isFleaTrackerPin))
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

            Transform targetSpace = GetGameMapMarkerSpace(gameMap);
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
                            parentSceneName = !string.IsNullOrEmpty(gms.Name) ? gms.Name : ((Component)gms).gameObject.name;
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(parentSceneName))
                {
                    var anc = mp.GetComponentInParent<GameMapScene>(true);
                    if (anc != null)
                        parentSceneName = !string.IsNullOrEmpty(anc.Name) ? anc.Name : ((Component)anc).gameObject.name;
                }
                if (string.IsNullOrEmpty(parentSceneName)) continue;

                if (!string.Equals(parentSceneName, hostRoom.RawScene, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(parentSceneName, hostRoom.SceneLower, StringComparison.OrdinalIgnoreCase))
                    continue;

                Vector3 gmLocal = targetSpace.InverseTransformPoint(((Component)mp).transform.position);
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
            float maxBoxDistSq = float.MaxValue,
            float minUv = 0.15f,
            float maxUv = 0.85f)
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

            NativePinHelpers.ProjectLocalToReal(
                gmLocalPos.x, gmLocalPos.y,
                best.MinX, best.MaxX, best.MinY, best.MaxY,
                _assets.Index.Ox, _assets.Index.Oy, _assets.Index.ImgH,
                mappedRoom.Rx, mappedRoom.Ry, mappedRoom.Tw, mappedRoom.Th,
                minUv, maxUv,
                out mx, out my);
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

                NativePinHelpers.ProjectLocalToReal(
                    gmLocalPos.x, gmLocalPos.y,
                    sb.MinX, sb.MaxX, sb.MinY, sb.MaxY,
                    _assets.Index.Ox, _assets.Index.Oy, _assets.Index.ImgH,
                    room.Rx, room.Ry, room.Tw, room.Th,
                    0.12f, 0.88f,
                    out mx, out my);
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

            Transform targetSpace = GetGameMapMarkerSpace(gameMap);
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
                if (!string.IsNullOrEmpty(targetScene) && TryResolveRoomByHintScene(targetScene, out var resolvedQuestRoom) && resolvedQuestRoom != null)
                    targetScene = resolvedQuestRoom.RawScene;
                MapZone qZone = QuestMarkerQuickZoneField?.GetValue(qm) is MapZone mz ? mz : MapZone.NONE;

                // Use MapMarkerArrow.initialPos (unclamped true map location!) instead of viewport-clamped transform.position
                Vector3 pinWorld = qm.transform.position;
                if (MapMarkerInitialPosField?.GetValue(qm) is Vector2 initPos && initPos.sqrMagnitude > 1e-4f)
                {
                    pinWorld = qm.transform.parent != null
                        ? qm.transform.parent.TransformPoint(new Vector3(initPos.x, initPos.y, 0f))
                        : new Vector3(initPos.x, initPos.y, 0f);
                }
                Vector3 pinLocal = targetSpace.InverseTransformPoint(pinWorld);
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
            if (s.Contains("flea") && s.Contains("caravan"))
                return MapLocale.T(zh, "Flea Caravan", "跳蚤商队");
            if (s.Contains("caravan") || s.Contains("camp"))
                return MapLocale.T(zh, "Caravan", "商队营地");
            return MapLocale.T(zh, "Landmark", "原生设施");
        }

        private static bool IsInFleaPinHierarchy(Transform pinTf, List<Transform> fleaPinParents)
        {
            if (pinTf == null || fleaPinParents == null || fleaPinParents.Count == 0) return false;
            for (int i = 0; i < fleaPinParents.Count; i++)
            {
                var fp = fleaPinParents[i];
                if (fp == null) continue;
                // Skip both pins under each region folder and the parent "Flea Tracker Markers" container itself.
                if (pinTf.IsChildOf(fp) || fp.parent == pinTf)
                    return true;
            }
            return false;
        }

        private static bool IsDeactivatedByPlayerDataTest(Component comp)
        {
            if (comp == null || DeactPdTestField == null) return false;
            var deact = comp.GetComponent<DeactivatePlayerDataTest>();
            if (deact == null) return false;
            try
            {
                if (DeactPdTestField.GetValue(deact) is PlayerDataTest pdt && pdt.IsFulfilled)
                    return true;
            }
            catch
            {
                // Ignore malformed test
            }
            return false;
        }

        private static bool IsDeactivatedByCaravanLocation(Component comp, PlayerData pd)
        {
            if (comp == null || pd == null || DeactPdTestField == null) return false;
            var deact = comp.GetComponent<DeactivatePlayerDataTest>();
            if (deact == null) return false;
            try
            {
                if (DeactPdTestField.GetValue(deact) is PlayerDataTest pdt && pdt.TestGroups != null)
                {
                    int currentLoc = (int)pd.CaravanTroupeLocation;
                    for (int g = 0; g < pdt.TestGroups.Length; g++)
                    {
                        var tests = pdt.TestGroups[g].Tests;
                        if (tests == null || tests.Length != 1) continue;
                        var t = tests[0];
                        if (string.Equals(t.FieldName, "CaravanTroupeLocation", StringComparison.Ordinal) &&
                            NativePinHelpers.EvaluateNumTest(currentLoc, t.IntValue, (int)t.NumType))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Ignore malformed test
            }
            return false;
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

            Transform gmTf = ((Component)gameMap).transform;
            Transform targetSpace = GetGameMapMarkerSpace(gameMap);
            var usedRoomPositions = new List<(int RoomId, float Mx, float My)>(16);
            var claimedFacilities = new HashSet<(int RoomId, int FacIdx)>();

            for (int i = 0; i < _cachedPoiPins.Count; i++)
            {
                var mp = _cachedPoiPins[i];
                if (mp == null) continue;

                // Strictly honor Silksong's own activation hierarchy below GameMap unless full-map reveal cheat is ON.
                // Also evaluate DeactivatePlayerDataTest live so mutually exclusive pins (e.g. Flea Caravan stops)
                // stay accurate before GameMap.OnEnable runs and never spam all 4 caravan stops in revealAllTerrain.
                var mpComp = (Component)mp;
                if (!revealAllTerrain)
                {
                    if (!mp.IsActive || !IsActiveUnderGameMap(mpComp.transform, gmTf))
                        continue;
                    if (IsDeactivatedByPlayerDataTest(mpComp))
                        continue;
                }
                else if (IsDeactivatedByCaravanLocation(mpComp, pd))
                {
                    continue;
                }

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

                Vector3 pinLocal = targetSpace.InverseTransformPoint(((Component)mp).transform.position);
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

        private static string GetIslandSceneGroupName(GameMap gameMap)
        {
            if (gameMap == null || GameReflection.GameMapIsOnIslandMap == null)
                return null;
            try
            {
                object[] args = { null };
                if (GameReflection.GameMapIsOnIslandMap.Invoke(gameMap, args) is bool onIsland && onIsland && args[0] is UnityEngine.Object groupObj && groupObj != null)
                    return groupObj.name;
            }
            catch
            {
                // Older game version or unexpected signature — fall back to main overworld markers
            }
            return null;
        }

        private static WrappedVector2List[] GetPlacedMarkersArray(GameMap gameMap, PlayerData pd, out string islandGroupName)
        {
            islandGroupName = GetIslandSceneGroupName(gameMap);
            if (pd == null) return null;

            if (!string.IsNullOrEmpty(islandGroupName) && GameReflection.PdGetPlacedMarkers != null)
            {
                try
                {
                    return GameReflection.PdGetPlacedMarkers.Invoke(pd, new object[] { islandGroupName }) as WrappedVector2List[];
                }
                catch
                {
                    islandGroupName = null;
                }
            }
            return pd.placedMarkers;
        }

        private static void SetPlacedMarkersArray(PlayerData pd, string islandGroupName, WrappedVector2List[] markers)
        {
            if (pd == null) return;
            if (!string.IsNullOrEmpty(islandGroupName) && GameReflection.PdSetPlacedMarkers != null)
            {
                try
                {
                    GameReflection.PdSetPlacedMarkers.Invoke(pd, new object[] { islandGroupName, markers });
                    return;
                }
                catch
                {
                    // Fall through to default placedMarkers
                }
            }
            pd.placedMarkers = markers;
        }

        private void AppendPlayerCustomMarkers(GameMap gameMap, PlayerData pd, bool revealAllTerrain, bool isChineseUi, bool showTechnicalSceneIds)
        {
            var markers = GetPlacedMarkersArray(gameMap, pd, out _);
            if (markers == null || markers.Length == 0) return;
            EnsureGameMapSpatialCache(gameMap);
            var templates = GameMapMarkerTemplatesField?.GetValue(gameMap) as GameObject[];
            int rCount = _assets?.Index?.Rooms?.Count ?? 0;

            for (int c = 0; c < markers.Length; c++)
            {
                var wrapped = markers[c];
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
                    if (!TryProjectGameMapLocalPos(gameMap, new Vector3(mpPos.x, mpPos.y, 0f), null, MapZone.NONE, out float mx, out float my, out var room, maxBoxDistSq: 4.0f, minUv: 0f, maxUv: 1f) || room == null)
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

                NativePinHelpers.ProjectRealToLocal(
                    mx, my,
                    _assets.Index.Ox, _assets.Index.Oy, _assets.Index.ImgH,
                    room.Rx, room.Ry, room.Tw, room.Th,
                    sb.MinX, sb.MaxX, sb.MinY, sb.MaxY,
                    out float lx, out float ly);
                gmLocalPos = new Vector2(lx, ly);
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
                NativePinHelpers.ProjectRealToLocal(
                    mx, my,
                    _assets.Index.Ox, _assets.Index.Oy, _assets.Index.ImgH,
                    r.Rx, r.Ry, r.Tw, r.Th,
                    sb.MinX, sb.MaxX, sb.MinY, sb.MaxY,
                    out float lx, out float ly);
                gmLocalPos = new Vector2(lx, ly);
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

            var markers = GetPlacedMarkersArray(gameMap, pd, out string islandGroupName);
            bool replacedArray = false;
            if (markers == null)
            {
                markers = new WrappedVector2List[5];
                replacedArray = true;
            }
            else if (markers.Length <= colorIdx)
            {
                Array.Resize(ref markers, Math.Max(5, colorIdx + 1));
                replacedArray = true;
            }

            var wrapped = markers[colorIdx];
            if (wrapped == null)
            {
                wrapped = new WrappedVector2List();
                markers[colorIdx] = wrapped;
                replacedArray = true;
            }
            var list = wrapped.List;
            if (list == null) return false;
            if (list.Count >= MaxNativeMarkersPerColor) return false;

            if (!TryProjectRealMapToGameMapLocalPos(gameMap, room, mx, my, out Vector2 gmPos))
                return false;

            if (replacedArray)
                SetPlacedMarkersArray(pd, islandGroupName, markers);

            list.Add(gmPos);
            remainingSpare = Math.Max(0, MaxNativeMarkersPerColor - list.Count);
            TrySyncVanillaMapMarkers(gameMap);
            return true;
        }

        public bool TryRemoveNativeMarker(GameMap gameMap, PlayerData pd, int colorIdx, int listIdx)
        {
            var markers = GetPlacedMarkersArray(gameMap, pd, out _);
            if (markers == null || colorIdx < 0 || colorIdx >= markers.Length)
                return false;
            var list = markers[colorIdx]?.List;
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
                Transform shadeT = ((Component)gm).transform.Find("Shade Pos");
                if (shadeT != null)
                {
                    Vector3 localPos = GetGameMapMarkerSpace(gm).InverseTransformPoint(shadeT.position);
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

        internal static void MergeBounds(
            float aMinX, float aMaxX, float aMinY, float aMaxY,
            float bMinX, float bMaxX, float bMinY, float bMaxY,
            out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = Math.Min(Math.Min(aMinX, aMaxX), Math.Min(bMinX, bMaxX));
            maxX = Math.Max(Math.Max(aMinX, aMaxX), Math.Max(bMinX, bMaxX));
            minY = Math.Min(Math.Min(aMinY, aMaxY), Math.Min(bMinY, bMaxY));
            maxY = Math.Max(Math.Max(aMinY, aMaxY), Math.Max(bMinY, bMaxY));
        }

        internal static void ProjectRealToLocal(
            float mx, float my,
            float ox, float oy, float imgH,
            float roomRx, float roomRy, float roomTw, float roomTh,
            float sbMinX, float sbMaxX, float sbMinY, float sbMaxY,
            out float localX, out float localY)
        {
            float u = roomTw > 0.05f ? Clamp01(((mx + ox) - roomRx) / roomTw) : 0.5f;
            float v = roomTh > 0.05f ? Clamp01((((imgH - my) + oy) - roomRy) / roomTh) : 0.5f;
            localX = sbMinX + (sbMaxX - sbMinX) * u;
            localY = sbMinY + (sbMaxY - sbMinY) * v;
        }

        internal static void ProjectLocalToReal(
            float localX, float localY,
            float sbMinX, float sbMaxX, float sbMinY, float sbMaxY,
            float ox, float oy, float imgH,
            float roomRx, float roomRy, float roomTw, float roomTh,
            float minUv, float maxUv,
            out float mx, out float my)
        {
            float bw = sbMaxX - sbMinX;
            float bh = sbMaxY - sbMinY;
            float u = bw > 0.05f ? Clamp((localX - sbMinX) / bw, minUv, maxUv) : 0.5f;
            float v = bh > 0.05f ? Clamp((localY - sbMinY) / bh, minUv, maxUv) : 0.5f;
            mx = (roomRx + u * roomTw) - ox;
            my = imgH - ((roomRy + v * roomTh) - oy);
        }

        private static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);

        private static float Clamp01(float value) => Clamp(value, 0f, 1f);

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

        private static readonly string[] StateVariantSuffixes =
        {
            "_destroyed",
            "_completed",
            "_fixed",
        };

        /// <summary>
        /// Strips late-game state variant suffixes (<c>_destroyed</c>, <c>_completed</c>, <c>_fixed</c>)
        /// so Hornet still maps cleanly onto the base room when inside a skipped variant scene.
        /// </summary>
        internal static string StripStateVariantSuffix(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return sceneName ?? "";
            for (int i = 0; i < StateVariantSuffixes.Length; i++)
            {
                string sfx = StateVariantSuffixes[i];
                if (sceneName.Length > sfx.Length && sceneName.EndsWith(sfx, StringComparison.OrdinalIgnoreCase))
                    return sceneName.Substring(0, sceneName.Length - sfx.Length);
            }
            return sceneName;
        }

        internal static bool ShouldSkipNativePoiPin(string pinNameLower, bool isInFleaPinHierarchy)
        {
            if (isInFleaPinHierarchy) return true;
            if (string.IsNullOrEmpty(pinNameLower)) return false;
            if (pinNameLower.Contains("shade") || pinNameLower.Contains("cocoon"))
                return true;
            if (pinNameLower.Contains("flea tracker")
                || pinNameLower.Contains("savedflea_")
                || pinNameLower.Contains("caravanlechsaved")
                || pinNameLower.Contains("tamedgiantflea"))
                return true;
            return false;
        }

        internal static bool EvaluateNumTest(int actual, int expected, int numTestType)
        {
            return numTestType switch
            {
                0 => actual == expected, // PlayerDataTest.NumTestType.Equal
                1 => actual != expected, // PlayerDataTest.NumTestType.NotEqual
                2 => actual < expected,  // PlayerDataTest.NumTestType.LessThan
                3 => actual > expected,  // PlayerDataTest.NumTestType.MoreThan
                _ => false,
            };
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
