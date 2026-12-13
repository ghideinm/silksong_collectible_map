using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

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
            if (sd == null) return;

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
                if (val is bool b) _pBoolSnap[(sc, id)] = b;
            });

            FillPersistentSnapshot(sd.PersistentInts ?? _sdIntsField?.GetValue(sd), (sc, id, val) =>
            {
                if (val is int iv) _pIntSnap[(sc, id)] = iv;
            });

            if (_sdGeoRocksField?.GetValue(sd) is IEnumerable geoList)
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
                    string id = gf.Id?.GetValue(entry) as string ?? "";
                    object hl = gf.HitsLeft?.GetValue(entry);
                    if (!string.IsNullOrEmpty(sc) && !string.IsNullOrEmpty(id) && hl is int h)
                        _geoRockSnap[(sc, id)] = h;
                }
            }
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

        private bool IsCollected(ItemRecord item, PlayerData pd)
        {
            var tr = item.Track;
            if (tr == null) return false;

            string scLower = (tr.Scene ?? item.SceneLower ?? "").ToLowerInvariant();
            string id = tr.Id ?? item.Go ?? "";

            switch (tr.Kind)
            {
                case "pBoolAll":
                    if (tr.Ids == null || tr.Ids.Count == 0) return false;
                    for (int k = 0; k < tr.Ids.Count; k++)
                        if (!_pBoolSnap.TryGetValue((scLower, tr.Ids[k]), out bool each) || !each) return false;
                    return true;
                case "pBool":
                    return _pBoolSnap.TryGetValue((scLower, id), out bool bv) && bv;
                case "pInt":
                    if (!_pIntSnap.TryGetValue((scLower, id), out int iv)) return false;
                    return tr.Mode == "ge" ? iv >= tr.DoneVal : iv <= tr.DoneVal;
                case "geoRock":
                    return _geoRockSnap.TryGetValue((scLower, id), out int hl) && hl <= 0;
                case "pdBool":
                    return !string.IsNullOrEmpty(tr.Field) && GetPdBool(pd, tr.Field);
                case "savedItem":
                    if (!string.IsNullOrEmpty(tr.Scene) && !string.IsNullOrEmpty(tr.Id) &&
                        _pBoolSnap.TryGetValue((scLower, id), out bool sbv) && sbv)
                        return true;
                    return CheckSavedItemCollected(tr.ItemName ?? item.Name);
                default:
                    return false;
            }
        }

        private bool CheckSavedItemCollected(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return false;
            try { var item = CollectableItemManager.GetItemByName(itemName); if (item != null && item.GetSavedAmount() > 0) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包收集物({itemName})", ex); }
            try { var tool = ToolItemManager.GetToolByName(itemName); if (tool != null && tool.IsUnlocked) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包工具({itemName})", ex); }
            try { var relic = CollectableRelicManager.GetRelic(itemName); if (relic != null && relic.SavedData.IsCollected) return true; }
            catch (Exception ex) { LogProbeDebug($"检查背包遗物({itemName})", ex); }
            return false;
        }

        private bool EvaluateConditions(List<ConditionRecord> conds, PlayerData pd)
        {
            if (conds == null || conds.Count == 0 || pd == null) return true;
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
                        if (!EvalSingleTest(grp[t], pd)) { grpOk = false; break; }
                    }
                    if (grpOk) { matched = true; break; }
                }
                if (c.Negate) matched = !matched;
                if (!matched) return false;
            }
            return true;
        }

        private bool EvalSingleTest(PdTestRecord t, PlayerData pd)
        {
            if (string.IsNullOrEmpty(t.Field)) return true;
            object val = GetPdValue(pd, t.Field);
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
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                mem = (MemberInfo)t.GetField(name, BF) ?? t.GetProperty(name, BF);
                _pdMemberCache[name] = mem;
            }
            if (mem is FieldInfo fi) return fi.GetValue(pd);
            if (mem is PropertyInfo pi) return pi.GetValue(pd);
            return null;
        }

    }
}
