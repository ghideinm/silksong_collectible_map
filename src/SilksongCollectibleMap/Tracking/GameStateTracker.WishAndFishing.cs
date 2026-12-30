using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public sealed partial class GameStateTracker
    {
        private struct ActiveWishJournalTarget
        {
            public string QuestTitle;
            public string EnemyLabel;
            public Sprite Icon;
        }

        private struct ActiveWishItemTarget
        {
            public string QuestTitle;
            public string ItemLabel;
            public Sprite Icon;
        }

        private readonly Dictionary<string, ActiveWishJournalTarget> _wishJournalScratch =
            new Dictionary<string, ActiveWishJournalTarget>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _wishDropScratch =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ActiveWishItemTarget> _wishItemScratch =
            new Dictionary<string, ActiveWishItemTarget>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _emittedWishItemRoomsScratch =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<FishingCatchDisplay> _fishingDisplaysScratch = new List<FishingCatchDisplay>(8);
        private readonly Dictionary<string, CollectableItem> _fishingItemLookupScratch =
            new Dictionary<string, CollectableItem>(StringComparer.OrdinalIgnoreCase);

        private void AppendActiveWishTargetPins(
            PlayerData pd,
            bool revealAllTerrain,
            bool isChineseUi,
            bool showTechnicalSceneIds,
            bool useNativeIcons)
        {
            var rooms = _assets.Index?.Rooms;
            if (rooms == null || rooms.Count == 0)
                return;

            _wishJournalScratch.Clear();
            _wishDropScratch.Clear();
            _wishItemScratch.Clear();
            _emittedWishItemRoomsScratch.Clear();
            var activeJournalTargets = _wishJournalScratch;
            var activeQuestDrops = _wishDropScratch;
            var activeItemTargets = _wishItemScratch;
            CollectActiveWishTargets(activeJournalTargets, activeQuestDrops, activeItemTargets);

            if (activeJournalTargets.Count == 0 && activeQuestDrops.Count == 0 && activeItemTargets.Count == 0)
                return;

            Sprite fallbackWish = _fallbackSprites.TryGetValue("wish", out var fw) ? fw : _fallbackSprites["quest"];

            for (int ri = 0; ri < rooms.Count; ri++)
            {
                var room = rooms[ri];
                if (room.WishSources == null || room.WishSources.Count == 0)
                    continue;
                if (!revealAllTerrain && !RoomHasZoneMap[ri] && !RoomVisited[ri])
                    continue;

                string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                string gate = !string.IsNullOrEmpty(room.EntryGate) ? room.EntryGate : "left1";

                for (int si = 0; si < room.WishSources.Count; si++)
                {
                    var src = room.WishSources[si];
                    if (string.IsNullOrEmpty(src.Key))
                        continue;
                    if (src.Track != null && IsTrackSatisfied(src.Track, pd))
                        continue;
                    if (src.Conds != null && src.Conds.Count > 0 && !EvaluateConditions(src.Conds, pd))
                        continue;

                    if (string.Equals(src.Kind, "journal", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!activeJournalTargets.TryGetValue(src.Key, out var jt))
                            continue;

                        string title = WishAndFishingRules.FormatWishTargetTitle(jt.QuestTitle, jt.EnemyLabel, src.Count, isChineseUi);
                        string subtitle = WishAndFishingRules.FormatWishTargetSubtitle(jt.QuestTitle, roomLabel, isDropTarget: false, isChineseUi);
                        Sprite sp = (useNativeIcons && jt.Icon != null) ? jt.Icon : fallbackWish;

                        VisiblePins.Add(new MapPinTarget
                        {
                            Key = $"wish:j:{room.SceneLower}:{src.Key}:{si}",
                            RawScene = room.RawScene,
                            SceneLower = room.SceneLower,
                            EntryGate = gate,
                            Title = title,
                            Subtitle = subtitle,
                            Cat = "wish",
                            IsQuest = true,
                            Lx = src.Lx,
                            Ly = src.Ly,
                            Mx = src.Mx,
                            My = src.My,
                            SafeX = src.SafeX,
                            SafeY = src.SafeY,
                            Sprite = sp,
                            Tint = Color.white,
                        });
                    }
                    else if (string.Equals(src.Kind, "quest_drop", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!activeQuestDrops.TryGetValue(src.Key, out string questTitle))
                            continue;

                        string title = WishAndFishingRules.FormatWishTargetTitle(questTitle, null, src.Count, isChineseUi);
                        string subtitle = WishAndFishingRules.FormatWishTargetSubtitle(questTitle, roomLabel, isDropTarget: true, isChineseUi);

                        VisiblePins.Add(new MapPinTarget
                        {
                            Key = $"wish:d:{room.SceneLower}:{src.Key}:{si}",
                            RawScene = room.RawScene,
                            SceneLower = room.SceneLower,
                            EntryGate = gate,
                            Title = title,
                            Subtitle = subtitle,
                            Cat = "wish",
                            IsQuest = true,
                            Lx = src.Lx,
                            Ly = src.Ly,
                            Mx = src.Mx,
                            My = src.My,
                            SafeX = src.SafeX,
                            SafeY = src.SafeY,
                            Sprite = fallbackWish,
                            Tint = Color.white,
                        });
                    }
                    else if (string.Equals(src.Kind, "item_drop", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!activeItemTargets.TryGetValue(src.Key, out var wt))
                            continue;

                        string roomItemKey = $"{room.SceneLower}|{src.Key}";
                        // Deduplicate same-room savedItem boss/quest drops (e.g. Bone_15 Skull King Fragment Act1-2 + default)
                        if (src.Track != null
                            && string.Equals(src.Track.Kind, "savedItem", StringComparison.OrdinalIgnoreCase)
                            && _emittedWishItemRoomsScratch.Contains(roomItemKey))
                        {
                            continue;
                        }

                        _emittedWishItemRoomsScratch.Add(roomItemKey);
                        string itemDisp = !string.IsNullOrEmpty(wt.ItemLabel) ? wt.ItemLabel : src.Key;
                        string title = WishAndFishingRules.FormatWishTargetTitle(wt.QuestTitle, itemDisp, src.Count, isChineseUi);
                        string subtitle = WishAndFishingRules.FormatWishTargetSubtitle(wt.QuestTitle, roomLabel, isDropTarget: true, isChineseUi);
                        Sprite sp = (useNativeIcons && wt.Icon != null) ? wt.Icon : fallbackWish;

                        VisiblePins.Add(new MapPinTarget
                        {
                            Key = $"wish:id:{room.SceneLower}:{src.Key}:{si}",
                            RawScene = room.RawScene,
                            SceneLower = room.SceneLower,
                            EntryGate = gate,
                            Title = title,
                            Subtitle = subtitle,
                            Cat = "wish",
                            IsQuest = true,
                            Lx = src.Lx,
                            Ly = src.Ly,
                            Mx = src.Mx,
                            My = src.My,
                            SafeX = src.SafeX,
                            SafeY = src.SafeY,
                            Sprite = sp,
                            Tint = Color.white,
                        });
                    }
                }
            }

            // World-collectible Wish targets (e.g. Mossberry Collection, Fishing Hooks, etc.) matched dynamically against Index.Items
            if (activeItemTargets.Count > 0 && _assets.Index.Items != null)
            {
                var items = _assets.Index.Items;
                for (int ii = 0; ii < items.Count; ii++)
                {
                    var it = items[ii];
                    if (string.IsNullOrEmpty(it.Name) || !activeItemTargets.TryGetValue(it.Name, out var wt))
                        continue;
                    if (_emittedWishItemRoomsScratch.Contains($"{it.SceneLower}|{it.Name}"))
                        continue;
                    if (IsCollected(it, pd))
                        continue;
                    if (it.Conds != null && it.Conds.Count > 0 && !EvaluateConditions(it.Conds, pd))
                        continue;
                    int rid = it.Rid;
                    if (!revealAllTerrain && (rid < 0 || rid >= rooms.Count || (!RoomHasZoneMap[rid] && !RoomVisited[rid])))
                        continue;

                    RoomRecord room = (rid >= 0 && rid < rooms.Count) ? rooms[rid] : null;
                    string roomLabel = room != null
                        ? MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds)
                        : it.RawScene;
                    string gate = (room != null && !string.IsNullOrEmpty(room.EntryGate)) ? room.EntryGate : "left1";
                    string itemDisp = !string.IsNullOrEmpty(wt.ItemLabel) ? wt.ItemLabel : ResolveLocalizedItemName(it, isChineseUi);
                    string title = WishAndFishingRules.FormatWishTargetTitle(wt.QuestTitle, itemDisp, 1, isChineseUi);
                    string subtitle = WishAndFishingRules.FormatWishTargetSubtitle(wt.QuestTitle, roomLabel, isDropTarget: false, isChineseUi);
                    Sprite sp = (useNativeIcons && wt.Icon != null) ? wt.Icon : ResolveCollectibleSprite(it, useNativeIcons);

                    VisiblePins.Add(new MapPinTarget
                    {
                        Key = $"wish:i:{it.SceneLower}:{ii}",
                        RawScene = it.RawScene,
                        SceneLower = it.SceneLower,
                        EntryGate = gate,
                        Title = title,
                        Subtitle = subtitle,
                        Cat = "wish",
                        IsQuest = true,
                        Lx = it.Lx,
                        Ly = it.Ly,
                        Mx = it.Mx,
                        My = it.My,
                        SafeX = it.SafeX,
                        SafeY = it.SafeY,
                        Sprite = sp != null ? sp : fallbackWish,
                        Tint = Color.white,
                    });
                }
            }
        }

        private void CollectActiveWishTargets(
            Dictionary<string, ActiveWishJournalTarget> journalTargets,
            Dictionary<string, string> dropQuests,
            Dictionary<string, ActiveWishItemTarget> itemTargets)
        {
            try
            {
                IEnumerable questList = GameReflection.QuestManagerGetActiveQuests?.Invoke(null, null) as IEnumerable
                    ?? GameReflection.QuestManagerGetAcceptedQuests?.Invoke(null, null) as IEnumerable;
                if (questList == null)
                    return;

                foreach (object qObj in questList)
                {
                    if (qObj == null) continue;
                    bool accepted = GameReflection.FullQuestIsAcceptedProp?.GetValue(qObj) is bool a && a;
                    bool completed = GameReflection.FullQuestIsCompletedProp?.GetValue(qObj) is bool c && c;
                    bool canComplete = GameReflection.FullQuestCanCompleteProp?.GetValue(qObj) is bool cc && cc;
                    if (!accepted || completed || canComplete)
                        continue;

                    string questAssetName = (qObj as UnityEngine.Object)?.name ?? "";
                    string questTitle = ReadDisplayName(GameReflection.BasicQuestDisplayNameProp?.GetValue(qObj)) ?? questAssetName;

                    int totalTargets = 0;
                    int incompleteTargets = 0;

                    void ProcessQuestTarget(object tgt, int currentCount, bool hasLiveCount)
                    {
                        if (tgt == null) return;
                        totalTargets++;

                        int requiredCount = (GameReflection.FullQuestTargetCountField?.GetValue(tgt) is int rc) ? rc : 0;
                        bool altFulfilled = false;
                        object altTest = GameReflection.FullQuestTargetAltTestField?.GetValue(tgt);
                        if (altTest != null && GameReflection.PlayerDataTestIsFulfilledProp != null)
                        {
                            try
                            {
                                // Only treat non-empty AltTest as fulfilled
                                if (GameReflection.PlayerDataTestIsFulfilledProp.GetValue(altTest) is bool af && af)
                                {
                                    var testGroups = GameReflection.PlayerDataTestGroupsField?.GetValue(altTest) as Array;
                                    if (testGroups != null && testGroups.Length > 0)
                                        altFulfilled = true;
                                }
                            }
                            catch (Exception ex)
                            {
                                // Ignore AltTest inspection failure
                                LogProbeOnce("检查祈愿子目标 AltTest", ex, questAssetName);
                            }
                        }

                        if (hasLiveCount && WishAndFishingRules.IsQuestSubTargetComplete(currentCount, requiredCount, altFulfilled))
                            return;

                        incompleteTargets++;
                        object counter = GameReflection.FullQuestTargetCounterField?.GetValue(tgt);
                        if (counter == null) return;

                        void TryAddEnemyRecord(object enemyRec)
                        {
                            if (enemyRec == null) return;
                            string enemyKey = (enemyRec as UnityEngine.Object)?.name ?? "";
                            if (string.IsNullOrEmpty(enemyKey) || journalTargets.ContainsKey(enemyKey))
                                return;

                            string enemyName = ReadDisplayName(GameReflection.EnemyJournalDisplayNameProp?.GetValue(enemyRec)) ?? enemyKey;
                            Sprite enemyIcon = GameReflection.EnemyJournalIconSpriteProp?.GetValue(enemyRec) as Sprite;
                            journalTargets[enemyKey] = new ActiveWishJournalTarget
                            {
                                QuestTitle = questTitle,
                                EnemyLabel = enemyName,
                                Icon = enemyIcon,
                            };
                        }

                        if (GameReflection.EnemyJournalRecordType != null
                            && GameReflection.EnemyJournalRecordType.IsInstanceOfType(counter))
                        {
                            TryAddEnemyRecord(counter);
                        }
                        else if (GameReflection.QuestTargetJournalGroupType != null
                            && GameReflection.QuestTargetJournalGroupType.IsInstanceOfType(counter)
                            && GameReflection.QuestTargetJournalEnemies?.GetValue(counter) is IEnumerable enemies)
                        {
                            foreach (object enemyRec in enemies)
                                TryAddEnemyRecord(enemyRec);
                        }
                        else if (counter is UnityEngine.Object counterObj && counterObj != null && !string.IsNullOrEmpty(counterObj.name))
                        {
                            string itemKey = counterObj.name;
                            if (!itemTargets.ContainsKey(itemKey))
                            {
                                string itemLabel = TryResolveNativeItemDisplayName(itemKey) ?? itemKey;
                                _nativeByName.TryGetValue(itemKey, out Sprite itemIcon);
                                itemTargets[itemKey] = new ActiveWishItemTarget
                                {
                                    QuestTitle = questTitle,
                                    ItemLabel = itemLabel,
                                    Icon = itemIcon,
                                };
                            }
                        }
                    }

                    if (GameReflection.FullQuestTargetsAndCountersProp?.GetValue(qObj) is IEnumerable targetsAndCounters)
                    {
                        foreach (object entry in targetsAndCounters)
                        {
                            if (entry is ITuple tup && tup.Length >= 2)
                            {
                                int cnt = tup[1] is int v ? v : 0;
                                ProcessQuestTarget(tup[0], cnt, hasLiveCount: true);
                            }
                        }
                    }
                    else if (GameReflection.FullQuestTargetsProp?.GetValue(qObj) is IEnumerable targets)
                    {
                        foreach (object tgt in targets)
                            ProcessQuestTarget(tgt, 0, hasLiveCount: false);
                    }

                    if (!string.IsNullOrEmpty(questAssetName)
                        && (totalTargets == 0 || incompleteTargets > 0)
                        && !dropQuests.ContainsKey(questAssetName))
                    {
                        dropQuests[questAssetName] = questTitle;
                    }
                }
            }
            catch (Exception ex)
            {
                // Best-effort runtime wish inspection; never disrupt map refresh
                LogProbeOnce("采集活跃祈愿目标", ex);
            }
        }

        private static string ReadDisplayName(object val)
        {
            if (val == null) return null;
            if (val is string s) return string.IsNullOrEmpty(s) ? null : s;
            string str = val.ToString();
            return string.IsNullOrEmpty(str) ? null : str;
        }

        private void AppendFishingSpotPins(
            PlayerData pd,
            bool revealAllTerrain,
            bool showUnvisitedCollectibles,
            bool ignoreZoneMapForCollectibles,
            bool isChineseUi,
            bool showTechnicalSceneIds,
            bool useNativeIcons)
        {
            var rooms = _assets.Index?.Rooms;
            if (rooms == null || rooms.Count == 0)
                return;

            Sprite fallbackFish = _fallbackSprites.TryGetValue("fishing", out var ff) ? ff : _fallbackSprites["poi"];
            _fishingItemLookupScratch.Clear();

            for (int ri = 0; ri < rooms.Count; ri++)
            {
                var room = rooms[ri];
                if (room.FishingSpots == null || room.FishingSpots.Count == 0)
                    continue;

                bool visOk = revealAllTerrain
                    || (ignoreZoneMapForCollectibles && (showUnvisitedCollectibles || RoomVisited[ri]))
                    || (showUnvisitedCollectibles && RoomHasZoneMap[ri])
                    || (RoomHasZoneMap[ri] && RoomVisited[ri]);
                if (!visOk)
                    continue;

                string roomLabel = MapLocale.RoomDisplayName(isChineseUi, room, showTechnicalSceneIds);
                string gate = !string.IsNullOrEmpty(room.EntryGate) ? room.EntryGate : "left1";

                for (int fi = 0; fi < room.FishingSpots.Count; fi++)
                {
                    var spot = room.FishingSpots[fi];
                    bool persistentCaught = spot.PersistentTrack != null && IsTrackSatisfied(spot.PersistentTrack, pd);

                    _fishingDisplaysScratch.Clear();
                    Sprite spotSprite = fallbackFish;
                    int trackableCaught = 0;
                    int trackableTotal = 0;
                    if (spot.Catches != null)
                    {
                        for (int ci = 0; ci < spot.Catches.Count; ci++)
                        {
                            var ce = spot.Catches[ci];
                            if (string.IsNullOrEmpty(ce.ItemName)) continue;

                            CollectableItem item = GetCachedCollectableItem(ce.ItemName);
                            bool isTrackable = ce.IsPersistent || item != null;
                            bool caught = ce.IsPersistent && persistentCaught;
                            if (!caught && item != null)
                            {
                                try
                                {
                                    caught = item.CollectedAmount > 0;
                                }
                                catch (Exception ex)
                                {
                                    // Ignore if item does not expose CollectedAmount
                                    LogProbeOnce("读取钓点物品收集数量", ex, ce.ItemName);
                                }
                            }
                            if (isTrackable)
                            {
                                trackableTotal++;
                                if (caught) trackableCaught++;
                            }

                            string dispName = TryResolveNativeItemDisplayName(ce.ItemName, item) ?? ce.ItemName;
                            if (useNativeIcons && spotSprite == fallbackFish && _nativeByName.TryGetValue(ce.ItemName, out var natSp) && natSp != null)
                                spotSprite = natSp;

                            _fishingDisplaysScratch.Add(new FishingCatchDisplay
                            {
                                Name = dispName,
                                Caught = caught,
                                IsPersistent = ce.IsPersistent,
                            });
                        }
                    }

                    string title = MapLocale.T(isChineseUi, "Fishing Spot", "可钓鱼区域");
                    string subtitle = WishAndFishingRules.FormatFishingSpotSubtitle(
                        roomLabel,
                        spot.RequiredLureType,
                        _fishingDisplaysScratch,
                        isChineseUi);

                    bool spotCompleted = trackableTotal > 0 && trackableCaught == trackableTotal;

                    VisiblePins.Add(new MapPinTarget
                    {
                        Key = $"fish:{room.SceneLower}:{fi}",
                        RawScene = room.RawScene,
                        SceneLower = room.SceneLower,
                        EntryGate = gate,
                        Title = title,
                        Subtitle = subtitle,
                        Cat = "fishing",
                        IsCollected = spotCompleted,
                        CollectedSubCount = trackableCaught,
                        TotalSubCount = trackableTotal,
                        Lx = spot.Lx,
                        Ly = spot.Ly,
                        Mx = spot.Mx,
                        My = spot.My,
                        SafeX = spot.SafeX,
                        SafeY = spot.SafeY,
                        Sprite = spotSprite,
                        Tint = Color.white,
                    });
                }
            }
        }

        private CollectableItem GetCachedCollectableItem(string itemKey)
        {
            if (string.IsNullOrEmpty(itemKey))
                return null;
            if (_fishingItemLookupScratch.TryGetValue(itemKey, out var cached))
                return cached;

            CollectableItem resolved = null;
            try
            {
                resolved = CollectableItemManager.GetItemByName(itemKey);
            }
            catch
            {
                // Ignore if item is not a standard CollectableItem
            }

            _fishingItemLookupScratch[itemKey] = resolved;
            return resolved;
        }

        private string TryResolveNativeItemDisplayName(string itemKey, CollectableItem preResolved = null)
        {
            if (string.IsNullOrEmpty(itemKey))
                return null;

            if (_localizedNameByKey.TryGetValue(itemKey, out string cached) && !string.IsNullOrEmpty(cached))
                return cached;

            if (_attemptedNativeNameKeys.Contains(itemKey))
                return itemKey;

            try
            {
                var item = preResolved ?? GetCachedCollectableItem(itemKey);
                if (item != null)
                {
                    string popup = item.GetPopupName();
                    if (!string.IsNullOrEmpty(popup))
                    {
                        string trimmed = popup.Trim();
                        _localizedNameByKey[itemKey] = trimmed;
                        return trimmed;
                    }
                }
                else
                {
                    _attemptedNativeNameKeys.Add(itemKey);
                }
            }
            catch
            {
                _attemptedNativeNameKeys.Add(itemKey);
            }

            return itemKey;
        }
    }
}
