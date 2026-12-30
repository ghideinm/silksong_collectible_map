using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public sealed partial class GameStateTracker
    {
        private void RefreshSceneSets(PlayerData pd)
        {
            _visitedSet.Clear();
            _mappedSet.Clear();
            _benchEncSet.Clear();
            if (pd == null) return;

            if (pd.scenesVisited != null)
                foreach (var s in pd.scenesVisited) if (!string.IsNullOrEmpty(s)) _visitedSet.Add(s);
            if (pd.scenesMapped != null)
                foreach (var s in pd.scenesMapped) if (!string.IsNullOrEmpty(s)) _mappedSet.Add(s);
            if (pd.scenesEncounteredBench != null)
                foreach (var s in pd.scenesEncounteredBench) if (!string.IsNullOrEmpty(s)) _benchEncSet.Add(s);
        }

        private void UpdateActLabel(PlayerData pd, bool isChineseUi)
        {
            if (GetPdBool(pd, "blackThreadWorld"))
                CurrentActNumber = 3;
            else if (GetPdBool(pd, "act2Started"))
                CurrentActNumber = 2;
            else
                CurrentActNumber = 1;
            CurrentActLabel = MapLocale.ActLabel(isChineseUi, CurrentActNumber);
        }

        private void RefreshSceneDataSnapshots()
        {
            _pBoolSnap.Clear();
            _pIntSnap.Clear();
            _geoRockSnap.Clear();

            var sd = SceneData.instance;
            if (sd != null)
            {
                if (!_sdFieldsResolved)
                {
                    var t = typeof(SceneData);
                    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    _sdBoolsField = t.GetField("persistentBools", BF);
                    _sdIntsField = t.GetField("persistentInts", BF);
                    _sdGeoRocksField = t.GetField("geoRocks", BF);
                    _sdFieldsResolved = true;
                }

                FillPersistentSnapshot(sd.PersistentBools ?? _sdBoolsField?.GetValue(sd), (sc, id, val) =>
                {
                    if (val is bool b) _pBoolSnap[(sc, id.ToLowerInvariant())] = b;
                });

                FillPersistentSnapshot(sd.PersistentInts ?? _sdIntsField?.GetValue(sd), (sc, id, val) =>
                {
                    if (val is int iv) _pIntSnap[(sc, id.ToLowerInvariant())] = iv;
                });

                // Silksong stores SceneData.geoRocks as a PersistentIntCollection (not a legacy HK1 List<GeoRockData>)
                object geoRocksObj = _sdGeoRocksField?.GetValue(sd);
                FillPersistentSnapshot(geoRocksObj, (sc, id, val) =>
                {
                    if (val is int h) _geoRockSnap[(sc, id.ToLowerInvariant())] = h;
                });

                if (_geoRockSnap.Count == 0 && geoRocksObj is IEnumerable geoList)
                {
                    foreach (var entry in geoList)
                    {
                        if (entry == null) continue;
                        var et = entry.GetType();
                        if (!_geoRockEntryFields.TryGetValue(et, out var gf))
                        {
                            gf = (et.GetField("sceneName"), et.GetField("id"), et.GetField("hitsLeft"));
                            _geoRockEntryFields[et] = gf;
                        }
                        string sc = (gf.SceneName?.GetValue(entry) as string ?? "").ToLowerInvariant();
                        string id = (gf.Id?.GetValue(entry) as string ?? "").ToLowerInvariant();
                        object hl = gf.HitsLeft?.GetValue(entry);
                        if (!string.IsNullOrEmpty(sc) && !string.IsNullOrEmpty(id) && hl is int h)
                            _geoRockSnap[(sc, id)] = h;
                    }
                }
            }

            // Overlay live in-room state so smashing rocks/caches or picking up items updates immediately before leaving the room
            OverlayLiveActiveSceneState();
        }

        internal void InvalidateLiveSceneCache()
        {
            _liveCacheScene = "";
            _liveCacheRecheckAt = 0f;
            _liveGeoRocks = Array.Empty<GeoRock>();
            _liveRosaryCaches = Array.Empty<RosaryCache>();
            _liveBreakableHolders = Array.Empty<BreakableHolder>();
            _liveBreakables = Array.Empty<Breakable>();
            _liveItemPickups = Array.Empty<CollectableItemPickup>();
            _liveCurrencyObjs = Array.Empty<CurrencyObjectBase>();
            _livePersistentBools = Array.Empty<PersistentBoolItem>();
            _liveChestBools.Clear();
        }

        private void EnsureLiveActiveSceneCache(string activeScene)
        {
            float now = Time.unscaledTime;
            bool sceneChanged = !string.Equals(_liveCacheScene, activeScene, StringComparison.Ordinal);
            bool dueRecheck = _liveCacheRecheckAt > 0f && now >= _liveCacheRecheckAt;
            if (!sceneChanged && !dueRecheck)
                return;

            _liveCacheScene = activeScene;
            // Perform one follow-up scan 1.5s after entering a scene so late-spawned pickups are captured, then stay O(N) cached
            _liveCacheRecheckAt = sceneChanged ? now + 1.5f : 0f;

            try { _liveGeoRocks = UnityEngine.Object.FindObjectsByType<GeoRock>(FindObjectsInactive.Include, FindObjectsSortMode.None); }
            catch (Exception ex) { _liveGeoRocks = Array.Empty<GeoRock>(); LogProbeDebug("缓存当前房间 GeoRock", ex); }

            try { _liveRosaryCaches = UnityEngine.Object.FindObjectsByType<RosaryCache>(FindObjectsInactive.Include, FindObjectsSortMode.None); }
            catch (Exception ex) { _liveRosaryCaches = Array.Empty<RosaryCache>(); LogProbeDebug("缓存当前房间 RosaryCache", ex); }

            try { _liveBreakableHolders = UnityEngine.Object.FindObjectsByType<BreakableHolder>(FindObjectsInactive.Include, FindObjectsSortMode.None); }
            catch (Exception ex) { _liveBreakableHolders = Array.Empty<BreakableHolder>(); LogProbeDebug("缓存当前房间 BreakableHolder", ex); }

            try { _liveBreakables = UnityEngine.Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None); }
            catch (Exception ex) { _liveBreakables = Array.Empty<Breakable>(); LogProbeDebug("缓存当前房间 Breakable", ex); }

            try { _liveItemPickups = UnityEngine.Object.FindObjectsByType<CollectableItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None); }
            catch (Exception ex) { _liveItemPickups = Array.Empty<CollectableItemPickup>(); LogProbeDebug("缓存当前房间 CollectableItemPickup", ex); }

            try { _liveCurrencyObjs = UnityEngine.Object.FindObjectsByType<CurrencyObjectBase>(FindObjectsInactive.Include, FindObjectsSortMode.None); }
            catch (Exception ex) { _liveCurrencyObjs = Array.Empty<CurrencyObjectBase>(); LogProbeDebug("缓存当前房间 CurrencyObjectBase", ex); }

            _liveChestBools.Clear();
            try
            {
                _livePersistentBools = UnityEngine.Object.FindObjectsByType<PersistentBoolItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < _livePersistentBools.Length; i++)
                {
                    var pi = _livePersistentBools[i];
                    if (pi == null) continue;
                    var fsms = pi.GetComponents<PlayMakerFSM>();
                    for (int fi = 0; fi < fsms.Length; fi++)
                    {
                        var fsm = fsms[fi];
                        if (fsm != null && fsm.FsmName == "Chest Control")
                        {
                            var actBool = fsm.FsmVariables?.GetFsmBool("Activated");
                            if (actBool != null)
                                _liveChestBools.Add((pi, actBool));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _livePersistentBools = Array.Empty<PersistentBoolItem>();
                _liveChestBools.Clear();
                LogProbeDebug("缓存当前房间 PersistentBoolItem", ex);
            }
        }

        private void OverlayLiveActiveSceneState()
        {
            var gm = GameManager.instance;
            if (gm == null || string.IsNullOrEmpty(gm.sceneName)) return;
            string activeScene = gm.sceneName.ToLowerInvariant();
            EnsureLiveActiveSceneCache(activeScene);

            static void ResolvePersistentKey<T>(PersistentItem<T> pi, string fallbackScene, string fallbackId, out string sc, out string id)
                where T : IEquatable<T>
            {
                var data = pi != null ? pi.ItemData : null;
                string rawSc = data != null && !string.IsNullOrEmpty(data.SceneName) ? data.SceneName : fallbackScene;
                string rawId = data != null && !string.IsNullOrEmpty(data.ID) ? data.ID : (pi != null ? pi.name : fallbackId);
                sc = (rawSc ?? fallbackScene).ToLowerInvariant();
                id = (rawId ?? "").ToLowerInvariant();
            }

            // 1. Live GeoRock (Rosary deposits)
            // Note: geoRockData.hitsLeft defaults to 0 until GeoRock.SaveState() copies hitsInt.Value on scene exit,
            // so the authoritative live counter in-room is hitsInt.Value!
            try
            {
                var rocks = _liveGeoRocks;
                for (int i = 0; i < rocks.Length; i++)
                {
                    var gr = rocks[i];
                    if (gr == null) continue;
                    string sc = (gr.geoRockData != null && !string.IsNullOrEmpty(gr.geoRockData.sceneName) ? gr.geoRockData.sceneName : activeScene).ToLowerInvariant();
                    string id = (gr.geoRockData != null && !string.IsNullOrEmpty(gr.geoRockData.id) ? gr.geoRockData.id : gr.name).ToLowerInvariant();
                    if (string.IsNullOrEmpty(id)) continue;

                    if (GameReflection.GeoRockHitsInt?.GetValue(gr) is HutongGames.PlayMaker.FsmInt fsmHits)
                    {
                        if (fsmHits.Value <= 0 && (gr.gameObject.activeInHierarchy || (gr.geoRockData != null && gr.geoRockData.hitsLeft <= 0)))
                            _geoRockSnap[(sc, id)] = 0;
                    }
                    else if (!gr.gameObject.activeInHierarchy && gr.geoRockData != null && gr.geoRockData.hitsLeft <= 0)
                    {
                        _geoRockSnap[(sc, id)] = 0;
                    }
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 GeoRock", ex); }

            // 2. Live RosaryCache (incl. RosaryCacheString / Hanging / Shrine)
            try
            {
                var caches = _liveRosaryCaches;
                for (int i = 0; i < caches.Length; i++)
                {
                    var rc = caches[i];
                    if (rc == null) continue;
                    var pi = (GameReflection.RosaryCachePersistent?.GetValue(rc) as PersistentIntItem) ?? rc.GetComponent<PersistentIntItem>();
                    if (pi == null) continue;
                    ResolvePersistentKey(pi, activeScene, rc.name, out string sc, out string id);
                    if (string.IsNullOrEmpty(id)) continue;

                    bool completed = GameReflection.RosaryCacheIsCompleted?.GetValue(rc) is bool c && c;
                    int? liveState = GameReflection.RosaryCacheState?.GetValue(rc) is int sVal ? sVal : (int?)null;
                    if (!completed && rc is RosaryCacheString && liveState.HasValue &&
                        GameReflection.RosaryCacheHitCount?.GetValue(rc) is int hitCnt && hitCnt > 0 &&
                        liveState.Value >= hitCnt - 1)
                    {
                        // RosaryCacheString drops its final beads at State == maxHits - 1; avoid forcing an extra air swing!
                        completed = true;
                    }
                    if (completed)
                    {
                        _pIntSnap[(sc, id)] = int.MaxValue;
                    }
                    else if (liveState.HasValue)
                    {
                        int st = liveState.Value;
                        if (!_pIntSnap.TryGetValue((sc, id), out int prev) || st > prev)
                            _pIntSnap[(sc, id)] = st;
                    }
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 RosaryCache", ex); }

            // 3. Live BreakableHolder (Shell Shard / Rosary breakable containers)
            try
            {
                var holders = _liveBreakableHolders;
                for (int i = 0; i < holders.Length; i++)
                {
                    var bh = holders[i];
                    if (bh == null) continue;
                    var pi = (GameReflection.BreakableHolderPersistent?.GetValue(bh) as PersistentIntItem) ?? bh.GetComponent<PersistentIntItem>();
                    if (pi == null) continue;
                    ResolvePersistentKey(pi, activeScene, bh.name, out string sc, out string id);
                    if (string.IsNullOrEmpty(id)) continue;

                    bool broken = GameReflection.BreakableHolderIsBroken?.GetValue(bh) is bool b && b;
                    int hitsLeft = GameReflection.BreakableHolderHitsLeft?.GetValue(bh) is int hl ? hl : 1;
                    // OnEnable() initializes hitsLeft from totalHits; inactive holders have hitsLeft == 0 before activation.
                    if (broken || (bh.gameObject.activeInHierarchy && hitsLeft <= 0))
                        _pIntSnap[(sc, id)] = 0;
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 BreakableHolder", ex); }

            // 3b. Live Breakable walls (dynamic barrier hiding immediately on break before leaving the room)
            try
            {
                var brks = _liveBreakables;
                for (int i = 0; i < brks.Length; i++)
                {
                    var brk = brks[i];
                    if (brk == null) continue;
                    bool broken = (GameReflection.BreakableIsBroken?.GetValue(brk) is bool b1 && b1)
                               || (GameReflection.BreakableWasAlreadyBroken?.GetValue(brk) is bool b2 && b2);
                    if (!broken) continue;
                    var pi = (GameReflection.BreakablePersistent?.GetValue(brk) as PersistentBoolItem) ?? brk.GetComponent<PersistentBoolItem>();
                    if (pi == null) continue;
                    ResolvePersistentKey(pi, activeScene, brk.name, out string sc, out string id);
                    if (!string.IsNullOrEmpty(id))
                        _pBoolSnap[(sc, id)] = true;
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 Breakable", ex); }

            // 4. Live CollectableItemPickup (ground pickups)
            try
            {
                var pickups = _liveItemPickups;
                for (int i = 0; i < pickups.Length; i++)
                {
                    var cip = pickups[i];
                    if (cip == null) continue;
                    bool actSave = GameReflection.CollectablePickupActivatedSave?.GetValue(cip) is bool s && s;
                    bool actRead = GameReflection.CollectablePickupActivatedRead?.GetValue(cip) is bool r && r;
                    if (!actSave && !actRead) continue;

                    var pi = (GameReflection.CollectablePickupPersistent?.GetValue(cip) as PersistentBoolItem) ?? cip.GetComponent<PersistentBoolItem>();
                    ResolvePersistentKey(pi, activeScene, cip.name, out string sc, out string id);
                    if (!string.IsNullOrEmpty(id))
                        _pBoolSnap[(sc, id)] = true;
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 CollectableItemPickup", ex); }

            // 5. Live CurrencyObjectBase (permanent loose GeoControl rosaries)
            try
            {
                var beads = _liveCurrencyObjs;
                for (int i = 0; i < beads.Length; i++)
                {
                    var co = beads[i];
                    if (co == null) continue;
                    var pi = (GameReflection.CurrencyObjPersistent?.GetValue(co) as PersistentBoolItem) ?? co.GetComponent<PersistentBoolItem>();
                    if (pi == null) continue;

                    bool act = GameReflection.CurrencyObjActivated?.GetValue(co) is bool a && a;
                    bool brk = GameReflection.CurrencyObjIsBroken?.GetValue(co) is bool b && b;
                    if (!act && !brk) continue;

                    ResolvePersistentKey(pi, activeScene, co.name, out string sc, out string id);
                    if (!string.IsNullOrEmpty(id))
                        _pBoolSnap[(sc, id)] = true;
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 CurrencyObjectBase", ex); }

            // 6. Live PersistentBoolItem & Chest Control FSM ("Activated")
            try
            {
                var pbs = _livePersistentBools;
                for (int i = 0; i < pbs.Length; i++)
                {
                    var pi = pbs[i];
                    if (pi == null || pi.ItemData == null || !pi.ItemData.Value) continue;
                    ResolvePersistentKey(pi, activeScene, pi.name, out string sc, out string id);
                    if (!string.IsNullOrEmpty(id))
                        _pBoolSnap[(sc, id)] = true;
                }

                for (int i = 0; i < _liveChestBools.Count; i++)
                {
                    var (pi, actBool) = _liveChestBools[i];
                    if (pi == null || actBool == null || !actBool.Value) continue;
                    ResolvePersistentKey(pi, activeScene, pi.name, out string sc, out string id);
                    if (!string.IsNullOrEmpty(id))
                        _pBoolSnap[(sc, id)] = true;
                }
            }
            catch (Exception ex) { LogProbeDebug("实时同步当前房间 PersistentBoolItem / Chest", ex); }
        }

        private void FillPersistentSnapshot(object collection, Action<string, string, object> onItem)
        {
            if (collection == null) return;
            var ct = collection.GetType();
            const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            if (!_persistContainerFields.TryGetValue(ct, out var cf))
            {
                FieldInfo scenesField = null;
                FieldInfo listField = null;
                for (var cur = ct; cur != null; cur = cur.BaseType)
                {
                    scenesField ??= cur.GetField("scenes", BF);
                    listField ??= cur.GetField("serializedList", BF);
                }
                cf = (scenesField, listField);
                _persistContainerFields[ct] = cf;
            }

            (FieldInfo SceneName, FieldInfo Id, FieldInfo Value) GetItemFields(Type it)
            {
                if (!_persistItemFields.TryGetValue(it, out var f))
                {
                    f = (it.GetField("SceneName", BF), it.GetField("ID", BF), it.GetField("Value", BF));
                    _persistItemFields[it] = f;
                }
                return f;
            }

            bool populated = false;
            if (cf.Scenes?.GetValue(collection) is IDictionary sceneDict && sceneDict.Count > 0)
            {
                foreach (DictionaryEntry scEntry in sceneDict)
                {
                    string sc = (scEntry.Key as string ?? "").ToLowerInvariant();
                    if (scEntry.Value is IDictionary idDict)
                    {
                        foreach (DictionaryEntry idEntry in idDict)
                        {
                            string id = idEntry.Key as string ?? "";
                            var itemObj = idEntry.Value;
                            if (itemObj == null) continue;
                            var val = GetItemFields(itemObj.GetType()).Value?.GetValue(itemObj);
                            onItem(sc, id, val);
                            populated = true;
                        }
                    }
                }
            }

            if (!populated && cf.List?.GetValue(collection) is IEnumerable serList)
            {
                foreach (var itemObj in serList)
                {
                    if (itemObj == null) continue;
                    var f = GetItemFields(itemObj.GetType());
                    string sc = (f.SceneName?.GetValue(itemObj) as string ?? "").ToLowerInvariant();
                    string id = f.Id?.GetValue(itemObj) as string ?? "";
                    var val = f.Value?.GetValue(itemObj);
                    if (!string.IsNullOrEmpty(sc) && !string.IsNullOrEmpty(id))
                        onItem(sc, id, val);
                }
            }
        }

        internal static void CountMultiBoolProgress(
            IReadOnlyList<string> ids,
            string sceneLower,
            IReadOnlyDictionary<(string, string), bool> snap,
            out int collectedCount,
            out int totalCount)
        {
            collectedCount = 0;
            totalCount = ids?.Count ?? 0;
            if (ids == null || snap == null || totalCount == 0) return;
            string sc = (sceneLower ?? "").ToLowerInvariant();
            for (int k = 0; k < totalCount; k++)
            {
                if (snap.TryGetValue((sc, (ids[k] ?? "").ToLowerInvariant()), out bool each) && each)
                    collectedCount++;
            }
        }

        internal static bool IsBarrierCleared(
            DynamicBarrierRecord barrier,
            Func<TrackRecord, bool> evalTrack,
            Func<List<ConditionRecord>, bool> evalConds)
        {
            if (barrier == null) return true;
            if (barrier.Track != null && evalTrack != null && evalTrack(barrier.Track))
                return true;
            if (barrier.Conds != null && barrier.Conds.Count > 0 && evalConds != null && !evalConds(barrier.Conds))
                return true;
            return false;
        }

        private bool IsTrackSatisfied(TrackRecord tr, PlayerData pd)
        {
            if (tr == null) return false;
            string scLower = (tr.Scene ?? "").ToLowerInvariant();
            string idLower = (tr.Id ?? "").ToLowerInvariant();
            return tr.Kind switch
            {
                "pBool" => _pBoolSnap.TryGetValue((scLower, idLower), out bool bv) && bv,
                "pInt" => _pIntSnap.TryGetValue((scLower, idLower), out int iv) && (tr.Mode == "ge" ? iv >= tr.DoneVal : iv <= tr.DoneVal),
                "geoRock" => _geoRockSnap.TryGetValue((scLower, idLower), out int hl) && hl <= 0,
                "pdBool" => !string.IsNullOrEmpty(tr.Field) && GetPdBool(pd, tr.Field),
                _ => false,
            };
        }

        private bool IsCollected(ItemRecord item, PlayerData pd)
        {
            var tr = item.Track;
            if (tr == null) return false;

            string scLower = (tr.Scene ?? item.SceneLower ?? "").ToLowerInvariant();
            string idLower = (tr.Id ?? item.Go ?? "").ToLowerInvariant();

            switch (tr.Kind)
            {
                case "pBoolAll":
                    if (tr.Ids == null || tr.Ids.Count == 0) return false;
                    for (int k = 0; k < tr.Ids.Count; k++)
                        if (!_pBoolSnap.TryGetValue((scLower, (tr.Ids[k] ?? "").ToLowerInvariant()), out bool each) || !each) return false;
                    return true;
                case "pBool":
                    if (_pBoolSnap.TryGetValue((scLower, idLower), out bool bv) && bv)
                        return true;
                    // CollectableItemPickup.Awake destroys its PersistentBoolItem when item.IsUnique is true
                    // (all Relics, unique Tools, Crests, unique key items), storing state only in SavedItem managers!
                    return CheckUniqueSavedItemCollected(tr.ItemName ?? item.Name);
                case "pInt":
                    if (!_pIntSnap.TryGetValue((scLower, idLower), out int iv)) return false;
                    return tr.Mode == "ge" ? iv >= tr.DoneVal : iv <= tr.DoneVal;
                case "geoRock":
                    return _geoRockSnap.TryGetValue((scLower, idLower), out int hl) && hl <= 0;
                case "pdBool":
                    return !string.IsNullOrEmpty(tr.Field) && GetPdBool(pd, tr.Field);
                case "savedItem":
                    if (!string.IsNullOrEmpty(tr.Scene) && !string.IsNullOrEmpty(tr.Id) &&
                        _pBoolSnap.TryGetValue((scLower, idLower), out bool sbv) && sbv)
                        return true;
                    return CheckSavedItemCollected(tr.ItemName ?? item.Name);
                default:
                    return false;
            }
        }

        private bool CheckUniqueSavedItemCollected(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return false;
            try
            {
                var relic = CollectableRelicManager.GetRelic(itemName);
                if (relic != null && relic.SavedData.IsCollected) return true;
            }
            catch (Exception ex) { LogProbeDebug($"检查唯一遗物({itemName})", ex); }
            try
            {
                var tool = ToolItemManager.GetToolByName(itemName);
                if (tool != null && tool.IsUnlocked) return true;
            }
            catch (Exception ex) { LogProbeDebug($"检查唯一工具({itemName})", ex); }
            try
            {
                var crest = ToolItemManager.GetCrestByName(itemName);
                if (crest != null && crest.IsUnlocked) return true;
            }
            catch (Exception ex) { LogProbeDebug($"检查唯一纹章({itemName})", ex); }
            try
            {
                var item = CollectableItemManager.GetItemByName(itemName);
                if (item != null && item.IsUnique && (!item.CanGetMore() || item.GetSavedAmount() > 0)) return true;
            }
            catch (Exception ex) { LogProbeDebug($"检查唯一收集物({itemName})", ex); }
            return false;
        }

        private bool CheckSavedItemCollected(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return false;
            if (CheckUniqueSavedItemCollected(itemName)) return true;
            try { var item = CollectableItemManager.GetItemByName(itemName); if (item != null && item.GetSavedAmount() > 0) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包收集物({itemName})", ex); }
            return false;
        }

        private bool EvaluateConditions(List<ConditionRecord> conds, PlayerData pd)
        {
            if (conds == null || conds.Count == 0 || pd == null) return true;
            return EvaluateConditionRecords(conds, field => GetPdValue(pd, field));
        }

        internal static bool EvaluateConditionRecords(List<ConditionRecord> conds, Func<string, object> readField)
        {
            if (conds == null || conds.Count == 0 || readField == null) return true;
            for (int i = 0; i < conds.Count; i++)
            {
                var c = conds[i];
                if (c.Groups == null || c.Groups.Count == 0) continue;
                bool matched = false;
                for (int g = 0; g < c.Groups.Count; g++)
                {
                    var grp = c.Groups[g];
                    bool grpOk = true;
                    for (int t = 0; t < grp.Count; t++)
                    {
                        if (!EvalSingleTestRecord(grp[t], readField)) { grpOk = false; break; }
                    }
                    if (grpOk) { matched = true; break; }
                }
                if (c.Negate) matched = !matched;
                if (!matched) return false;
            }
            return true;
        }

        private static bool EvalSingleTestRecord(PdTestRecord t, Func<string, object> readField)
        {
            if (string.IsNullOrEmpty(t.Field)) return true;
            object val = readField(t.Field);
            if (val == null) return true;
            switch (t.Type)
            {
                case 0: return val is bool b && b == t.BoolVal;
                case 1:
                case 3:
                    int iv = Convert.ToInt32(val, CultureInfo.InvariantCulture);
                    return t.NumType switch
                    {
                        0 => iv == t.IntVal,
                        1 => iv != t.IntVal,
                        2 => iv < t.IntVal,
                        3 => iv > t.IntVal,
                        _ => iv == t.IntVal
                    };
                case 4: return string.Equals(val.ToString(), t.StrVal ?? "", StringComparison.Ordinal);
                default: return true;
            }
        }

        private bool GetPdBool(PlayerData pd, string field)
        {
            object v = GetPdValue(pd, field);
            return v is bool b && b;
        }

        private object GetPdValue(PlayerData pd, string name)
        {
            if (pd == null || string.IsNullOrEmpty(name)) return null;
            if (!_pdMemberCache.TryGetValue(name, out var mem))
            {
                var t = typeof(PlayerData);
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                mem = (MemberInfo)t.GetField(name, BF) ?? t.GetProperty(name, BF);
                _pdMemberCache[name] = mem;
            }
            if (mem is FieldInfo fi) return fi.GetValue(fi.IsStatic ? null : pd);
            if (mem is PropertyInfo pi) return pi.GetValue(pi.GetGetMethod(true)?.IsStatic == true ? null : pd);
            return null;
        }

    }
}
