#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using GlobalEnums;
using UnityEngine;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Centralized registry of all reflected Silksong game fields and methods, with startup health diagnostics.
    /// When a future game update renames or removes a private member, ValidateAndLog surfaces it immediately.
    /// </summary>
    internal static class GameReflection
    {
        internal const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // --- InventoryMapManager fields ---
        internal static readonly FieldInfo? InvMapCamera = typeof(InventoryMapManager).GetField("mapCamera", AnyInstance);
        internal static readonly FieldInfo? InvGameMap = typeof(InventoryMapManager).GetField("gameMap", AnyInstance);
        internal static readonly FieldInfo? InvWideMap = typeof(InventoryMapManager).GetField("wideMap", AnyInstance);
        internal static readonly FieldInfo? InvSceneMapFade = typeof(InventoryMapManager).GetField("sceneMapFade", AnyInstance);
        internal static readonly FieldInfo? WideMapFadeGroup = typeof(InventoryWideMap).GetField("fadeGroup", AnyInstance);
        internal static readonly FieldInfo? InvSceneMap = typeof(InventoryMapManager).GetField("sceneMap", AnyInstance);
        internal static readonly FieldInfo? InvGameMapParent = typeof(InventoryMapManager).GetField("gameMapParent", AnyInstance);
        internal static readonly FieldInfo? InvWideMapParent = typeof(InventoryMapManager).GetField("wideMapParent", AnyInstance);
        internal static readonly FieldInfo? InvIsZoomed = typeof(InventoryMapManager).GetField("isZoomed", AnyInstance);
        internal static readonly FieldInfo? InvKeyParent = typeof(InventoryMapManager).GetField("keyParent", AnyInstance);
        internal static readonly FieldInfo? InvKeyPrompt = typeof(InventoryMapManager).GetField("keyPrompt", AnyInstance);
        internal static readonly FieldInfo? InvPanArrowUp = typeof(InventoryMapManager).GetField("panArrowUp", AnyInstance);
        internal static readonly FieldInfo? InvPanArrowDown = typeof(InventoryMapManager).GetField("panArrowDown", AnyInstance);
        internal static readonly FieldInfo? InvPanArrowLeft = typeof(InventoryMapManager).GetField("panArrowLeft", AnyInstance);
        internal static readonly FieldInfo? InvPanArrowRight = typeof(InventoryMapManager).GetField("panArrowRight", AnyInstance);
        internal static readonly FieldInfo? InvMapMarkerMenu = typeof(InventoryMapManager).GetField("mapMarkerMenu", AnyInstance);

        // --- InventoryMapManager / InventoryPaneList / InventoryPaneInput / MapMarkerMenu methods ---
        internal static readonly MethodInfo? InvOnPaneStart = typeof(InventoryMapManager).GetMethod("OnPaneStart", AnyInstance);
        internal static readonly MethodInfo? InvOnDisable = typeof(InventoryMapManager).GetMethod("OnDisable", AnyInstance);
        internal static readonly MethodInfo? InvZoomIn = typeof(InventoryMapManager).GetMethod(
            "ZoomIn",
            AnyInstance,
            null,
            new[] { typeof(MapZone), typeof(bool) },
            null);
        internal static readonly MethodInfo? InvAutoZoomIn = typeof(InventoryMapManager).GetMethod("AutoZoomIn", AnyInstance);
        internal static readonly MethodInfo? InvZoomOut = typeof(InventoryMapManager).GetMethod("ZoomOut", AnyInstance);
        internal static readonly MethodInfo? InvSetMarkerZoom = typeof(InventoryMapManager).GetMethod("SetMarkerZoom", AnyInstance);
        internal static readonly MethodInfo? InvMoveSelection = typeof(InventoryMapManager).GetMethod("MoveSelection", AnyInstance);
        internal static readonly MethodInfo? InvMoveSelectionPage = typeof(InventoryMapManager).GetMethod("MoveSelectionPage", AnyInstance);
        internal static readonly MethodInfo? InvSuperButtonSelected = typeof(InventoryMapManager).GetMethod("SuperButtonSelected", AnyInstance);
        internal static readonly MethodInfo? InvItemSubmitButtonSelected = typeof(InventoryItemManager).GetMethod("SubmitButtonSelected", AnyInstance);
        internal static readonly MethodInfo? InvItemExtraButtonSelected = typeof(InventoryItemManager).GetMethod("ExtraButtonSelected", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuOpen = typeof(MapMarkerMenu).GetMethod("Open", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuClose = typeof(MapMarkerMenu).GetMethod("Close", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuPanMap = typeof(MapMarkerMenu).GetMethod("PanMap", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuPlaceMarker = typeof(MapMarkerMenu).GetMethod("PlaceMarker", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuRemoveMarker = typeof(MapMarkerMenu).GetMethod("RemoveMarker", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuUpdateAmounts = typeof(MapMarkerMenu).GetMethod("UpdateAmounts", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuIsColliding = typeof(MapMarkerMenu).GetMethod("IsColliding", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuIsNotColliding = typeof(MapMarkerMenu).GetMethod("IsNotColliding", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuInPlacement = typeof(MapMarkerMenu).GetField("inPlacementMode", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuSelectedIndex = typeof(MapMarkerMenu).GetField("selectedIndex", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuAudioSource = typeof(MapMarkerMenu).GetField("audioSource", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuPlaceClip = typeof(MapMarkerMenu).GetField("placeClip", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuRemoveClip = typeof(MapMarkerMenu).GetField("removeClip", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuPlacementCursor = typeof(MapMarkerMenu).GetField("placementCursor", AnyInstance);
        internal static readonly FieldInfo? MapMarkerMenuPlacementCursorOrigin = typeof(MapMarkerMenu).GetField("placementCursorOrigin", AnyInstance);
        internal static readonly MethodInfo? PaneListOnOpening = typeof(InventoryPaneList).GetMethod("OnOpeningInventory", AnyInstance);
        internal static readonly MethodInfo? PaneListOnClosing = typeof(InventoryPaneList).GetMethod("OnClosingInventory", AnyInstance);
        internal static readonly PropertyInfo? PaneListCloseBlocked = typeof(InventoryPaneList).GetProperty("CloseBlocked", AnyInstance);
        internal static readonly PropertyInfo? PaneListCanSwitchPanes = typeof(InventoryPaneList).GetProperty("CanSwitchPanes", AnyInstance);
        internal static readonly PropertyInfo? PaneListInSubMenu = typeof(InventoryPaneList).GetProperty("InSubMenu", AnyInstance);
        internal static readonly MethodInfo? PaneInputUpdate = typeof(InventoryPaneInput).GetMethod("Update", AnyInstance, null, Type.EmptyTypes, null);
        internal static readonly MethodInfo? PaneInputPressCancel = typeof(InventoryPaneInput).GetMethod("PressCancel", AnyInstance);
        internal static readonly MethodInfo? MapMarkerMenuUpdate = typeof(MapMarkerMenu).GetMethod("Update", AnyInstance, null, Type.EmptyTypes, null);
        internal static readonly MethodInfo? PlatformGetMenuAction = typeof(Platform).GetMethod(
            "GetMenuAction",
            AnyInstance,
            null,
            new[] { typeof(HeroActions), typeof(bool), typeof(bool) },
            null);
        internal static readonly MethodInfo? InputHandlerGetSticksInput = typeof(InputHandler).GetMethod(
            "GetSticksInput",
            AnyInstance,
            null,
            new[] { typeof(bool).MakeByRefType() },
            null);
        internal static readonly MethodInfo? ListenForInventoryShortcutOnUpdate = ResolvePlayMakerActionOnUpdate("HutongGames.PlayMaker.Actions.ListenForInventoryShortcut");
        internal static readonly MethodInfo? ListenForInventoryOnUpdate = ResolvePlayMakerActionOnUpdate("HutongGames.PlayMaker.Actions.ListenForInventory");
        internal static readonly MethodInfo? ListenForPaneLeftOnUpdate = ResolvePlayMakerActionOnUpdate("HutongGames.PlayMaker.Actions.ListenForPaneLeft");
        internal static readonly MethodInfo? ListenForPaneRightOnUpdate = ResolvePlayMakerActionOnUpdate("HutongGames.PlayMaker.Actions.ListenForPaneRight");
        internal static readonly MethodInfo? ListenForQuickMapOnUpdate = ResolvePlayMakerActionOnUpdate("HutongGames.PlayMaker.Actions.ListenForQuickMap");
        internal static readonly MethodInfo? ListenForQuickMapV2OnUpdate = ResolvePlayMakerActionOnUpdate("HutongGames.PlayMaker.Actions.ListenForQuickMapV2");
        internal static readonly FieldInfo? InvControlFsm = typeof(InventoryMapManager).GetField("controlFSM", AnyInstance);
        internal static readonly MethodInfo? InvLockedZoomUndo = typeof(InventoryMapManager).GetMethod("LockedZoomUndo", AnyInstance);
        internal static readonly FieldInfo? InvZoomRoutine = typeof(InventoryMapManager).GetField("zoomRoutine", AnyInstance);
        internal static readonly PropertyInfo? InvItemMgrActionsBlocked = typeof(InventoryItemManager).GetProperty("IsActionsBlocked", AnyInstance);

        // --- GameMap / GameMapScene ---
        internal static readonly MethodInfo? GameMapTryOpenQuick = typeof(GameMap).GetMethod("TryOpenQuickMap", AnyInstance);
        internal static readonly MethodInfo? GameMapCloseQuick = typeof(GameMap).GetMethod("CloseQuickMap", AnyInstance);
        internal static readonly MethodInfo? GameMapSetIsZoomed = typeof(GameMap).GetMethod("SetIsZoomed", AnyInstance, null, new[] { typeof(bool) }, null);
        internal static readonly MethodInfo? GameMapSetupMapMarkers = typeof(GameMap).GetMethod("SetupMapMarkers", AnyInstance);
        internal static readonly FieldInfo? GameMapCompassIcon = typeof(GameMap).GetField("compassIcon", AnyInstance);
        internal static readonly FieldInfo? GameMapFleaPinParents = typeof(GameMap).GetField("fleaPinParents", AnyInstance);
        internal static readonly FieldInfo? GameMapMarkerTemplates = typeof(GameMap).GetField("mapMarkerTemplates", AnyInstance);
        internal static readonly FieldInfo? GameMapMarkerParent = typeof(GameMap).GetField("markerParent", AnyInstance);
        internal static readonly FieldInfo? GameMapSpawnedMarkers = typeof(GameMap).GetField("spawnedMapMarkers", AnyInstance);
        internal static readonly MethodInfo? GameMapIsOnIslandMap = ResolveGameMapIsOnIslandMap();
        internal static readonly FieldInfo? GameMapSceneExcludeBounds = typeof(GameMapScene).GetField("excludeBounds", AnyInstance);
        internal static readonly MethodInfo? GameMapSceneTryBounds = typeof(GameMapScene).GetMethod(
            "TryGetSpriteBounds",
            AnyInstance,
            null,
            new[] { typeof(Bounds).MakeByRefType() },
            null);
        internal static readonly MethodInfo? GameMapSceneTryBoundsInSpace = typeof(GameMapScene).GetMethod(
            "TryGetSpriteBounds",
            AnyInstance,
            null,
            new[] { typeof(Transform), typeof(Bounds).MakeByRefType() },
            null);
        internal static readonly MethodInfo? PdGetPlacedMarkers = typeof(PlayerData).GetMethod(
            "GetPlacedMarkers",
            AnyInstance,
            null,
            new[] { typeof(string) },
            null);
        internal static readonly MethodInfo? PdSetPlacedMarkers = typeof(PlayerData).GetMethod(
            "SetPlacedMarkers",
            AnyInstance,
            null,
            new[] { typeof(string), typeof(WrappedVector2List[]) },
            null);

        private static MethodInfo? ResolvePlayMakerActionOnUpdate(string fullTypeName)
        {
            return typeof(GameManager).Assembly
                .GetType(fullTypeName)?
                .GetMethod("OnUpdate", AnyInstance, null, Type.EmptyTypes, null);
        }

        private static MethodInfo? ResolveGameMapIsOnIslandMap()
        {
            foreach (MethodInfo method in typeof(GameMap).GetMethods(AnyInstance))
            {
                if (method.Name != "IsOnIslandMap")
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length == 1 && parameters[0].IsOut)
                {
                    return method;
                }
            }

            return null;
        }

        // --- Native map markers / pins ---
        internal static readonly MethodInfo? QuestMarkerIsActive = typeof(QuestMapMarker).GetMethod(
            "IsActive",
            AnyInstance,
            null,
            new[] { typeof(bool), typeof(MapZone) },
            null);
        internal static readonly FieldInfo? QuestMarkerQuest = typeof(QuestMapMarker).GetField("quest", AnyInstance);
        internal static readonly FieldInfo? QuestMarkerTargetScene = typeof(QuestMapMarker).GetField("targetSceneName", AnyInstance);
        internal static readonly FieldInfo? QuestMarkerQuickZone = typeof(QuestMapMarker).GetField("quickMapZone", AnyInstance);
        internal static readonly FieldInfo? MapMarkerInitialPos = typeof(MapMarkerArrow).GetField("initialPos", AnyInstance);
        internal static readonly FieldInfo? DeactPdTest = typeof(DeactivatePlayerDataTest).GetField("test", AnyInstance);
        internal static readonly FieldInfo? MapPinParentScene = typeof(MapPin).GetField("parentScene", AnyInstance);

        // --- HeroController / HeroControllerStates ---
        internal static readonly FieldInfo? HeroAcceptingInput = typeof(HeroController).GetField("acceptingInput", AnyInstance);
        internal static readonly MethodInfo? HeroStartInvulnerable = typeof(HeroController).GetMethod(
            "StartInvulnerable",
            AnyInstance,
            null,
            new[] { typeof(float) },
            null);
        internal static readonly MethodInfo? HeroStartAnimationControl = typeof(HeroController).GetMethod(
            "StartAnimationControl",
            AnyInstance,
            null,
            Type.EmptyTypes,
            null);
        internal static readonly MethodInfo? HeroAffectedByGravity = typeof(HeroController).GetMethod(
            "AffectedByGravity",
            AnyInstance,
            null,
            new[] { typeof(bool) },
            null);
        internal static readonly MethodInfo? HeroRegainControl = typeof(HeroController).GetMethod(
            "RegainControl",
            AnyInstance,
            null,
            Type.EmptyTypes,
            null);
        // Optional post-1.0.30000 HeroControllerStates field (absent in Silksong.GameLibs 1.2.0-silksong1.0.30000).
        internal static readonly FieldInfo? HeroStateIsCaptured = typeof(HeroControllerStates).GetField("isCaptured", AnyInstance);

        internal static bool ReadBool(FieldInfo? field, object? instance)
        {
            return field != null && instance != null && field.GetValue(instance) is bool value && value;
        }

        // --- Live in-room collectible / breakable state (for instant pickup/break sync before room exit) ---
        internal static readonly FieldInfo? GeoRockHitsInt = typeof(GeoRock).GetField("hitsInt", AnyInstance);
        internal static readonly PropertyInfo? RosaryCacheIsCompleted = typeof(RosaryCache).GetProperty("IsCompleted", AnyInstance);
        internal static readonly PropertyInfo? RosaryCacheState = typeof(RosaryCache).GetProperty("State", AnyInstance);
        internal static readonly PropertyInfo? RosaryCacheHitCount = typeof(RosaryCache).GetProperty("HitCount", AnyInstance);
        internal static readonly FieldInfo? RosaryCachePersistent = typeof(RosaryCache).GetField("persistent", AnyInstance);
        internal static readonly FieldInfo? BreakableHolderHitsLeft = typeof(BreakableHolder).GetField("hitsLeft", AnyInstance);
        internal static readonly FieldInfo? BreakableHolderIsBroken = typeof(BreakableHolder).GetField("isBroken", AnyInstance);
        internal static readonly FieldInfo? BreakableHolderPersistent = typeof(BreakableHolder).GetField("persistent", AnyInstance);
        internal static readonly FieldInfo? BreakableIsBroken = typeof(Breakable).GetField("isBroken", AnyInstance);
        internal static readonly FieldInfo? BreakableWasAlreadyBroken = typeof(Breakable).GetField("wasAlreadyBroken", AnyInstance);
        internal static readonly FieldInfo? BreakablePersistent = typeof(Breakable).GetField("persistent", AnyInstance);
        internal static readonly FieldInfo? CollectablePickupActivatedSave = typeof(CollectableItemPickup).GetField("activatedSave", AnyInstance);
        internal static readonly FieldInfo? CollectablePickupActivatedRead = typeof(CollectableItemPickup).GetField("activatedRead", AnyInstance);
        internal static readonly FieldInfo? CollectablePickupPersistent = typeof(CollectableItemPickup).GetField("persistent", AnyInstance);
        internal static readonly FieldInfo? CurrencyObjActivated = typeof(CurrencyObjectBase).GetField("activated", AnyInstance);
        internal static readonly FieldInfo? CurrencyObjIsBroken = typeof(CurrencyObjectBase).GetField("isBroken", AnyInstance);
        internal static readonly FieldInfo? CurrencyObjPersistent = typeof(CurrencyObjectBase).GetField("persistent", AnyInstance);

        // --- Instant-refresh hook targets (#14) ---
        internal static readonly MethodInfo? RosaryCacheHit = typeof(RosaryCache).GetMethod("Hit", AnyInstance);
        internal static readonly MethodInfo? CurrencyObjDoCollect = typeof(CurrencyObjectBase).GetMethod("DoCollect", AnyInstance);
        internal static readonly MethodInfo? CollectablePickupDoAction = typeof(CollectableItemPickup).GetMethod("DoPickupAction", AnyInstance);
        internal static readonly MethodInfo? BreakableHolderHit = typeof(BreakableHolder).GetMethod("Hit", AnyInstance);
        internal static readonly MethodInfo? BreakableBreak = typeof(Breakable).GetMethod("Break", AnyInstance, null, new[] { typeof(float), typeof(float), typeof(float) }, null);
        internal static readonly MethodInfo? BreakableBreakSelf = typeof(Breakable).GetMethod("BreakSelf", AnyInstance, null, Type.EmptyTypes, null);

        // --- Native HUD & cinematic visibility bindings (#26, optional across builds) ---
        internal static readonly PropertyInfo? GameCamerasIsHudVisibleProp = typeof(GameCameras).GetProperty("IsHudVisible", AnyInstance);
        internal static readonly PropertyInfo? GameCamerasIsInCinematicProp = typeof(GameCameras).GetProperty("IsInCinematic", AnyInstance);
        internal static readonly Type? HudCanvasType = typeof(GameCameras).Assembly.GetType("HudCanvas");
        internal static readonly PropertyInfo? HudCanvasIsVisibleProp = HudCanvasType?.GetProperty("IsVisible", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        internal static readonly Type? HudGlobalHideType = typeof(GameCameras).Assembly.GetType("HudGlobalHide");
        internal static readonly PropertyInfo? HudGlobalHideIsHiddenProp = HudGlobalHideType?.GetProperty("IsHidden", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        // --- Wish / Quest & Fishing runtime bindings (#20 / #22 / #29, optional across builds) ---
        internal static readonly MethodInfo? QuestManagerGetActiveQuests = typeof(QuestManager).GetMethod(
            "GetActiveQuests",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            Type.EmptyTypes,
            null);
        internal static readonly MethodInfo? QuestManagerGetAcceptedQuests = typeof(QuestManager).GetMethod(
            "GetAcceptedQuests",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            Type.EmptyTypes,
            null);
        internal static readonly PropertyInfo? FullQuestTargetsProp = typeof(FullQuestBase).GetProperty("Targets", AnyInstance);
        internal static readonly PropertyInfo? FullQuestTargetsAndCountersProp = typeof(FullQuestBase).GetProperty("TargetsAndCounters", AnyInstance);
        internal static readonly Type? FullQuestTargetType = typeof(FullQuestBase).GetNestedType("QuestTarget", BindingFlags.Public | BindingFlags.NonPublic);
        internal static readonly FieldInfo? FullQuestTargetCounterField = FullQuestTargetType?.GetField("Counter", AnyInstance);
        internal static readonly FieldInfo? FullQuestTargetCountField = FullQuestTargetType?.GetField("Count", AnyInstance);
        internal static readonly FieldInfo? FullQuestTargetAltTestField = FullQuestTargetType?.GetField("AltTest", AnyInstance);
        internal static readonly PropertyInfo? PlayerDataTestIsFulfilledProp = typeof(PlayerDataTest).GetProperty("IsFulfilled", AnyInstance);
        internal static readonly FieldInfo? PlayerDataTestGroupsField = typeof(PlayerDataTest).GetField("TestGroups", AnyInstance);
        internal static readonly PropertyInfo? FullQuestIsAcceptedProp = typeof(FullQuestBase).GetProperty("IsAccepted", AnyInstance);
        internal static readonly PropertyInfo? FullQuestIsCompletedProp = typeof(FullQuestBase).GetProperty("IsCompleted", AnyInstance);
        internal static readonly PropertyInfo? FullQuestCanCompleteProp = typeof(FullQuestBase).GetProperty("CanComplete", AnyInstance);
        internal static readonly PropertyInfo? BasicQuestDisplayNameProp = typeof(BasicQuestBase).GetProperty("DisplayName", AnyInstance);
        internal static readonly Type? QuestTargetJournalGroupType = typeof(QuestManager).Assembly.GetType("QuestTargetJournalGroup");
        internal static readonly FieldInfo? QuestTargetJournalEnemies = QuestTargetJournalGroupType?.GetField("enemies", AnyInstance);
        internal static readonly Type? EnemyJournalRecordType = typeof(QuestManager).Assembly.GetType("EnemyJournalRecord");
        internal static readonly PropertyInfo? EnemyJournalDisplayNameProp = EnemyJournalRecordType?.GetProperty("DisplayName", AnyInstance);
        internal static readonly PropertyInfo? EnemyJournalIconSpriteProp = EnemyJournalRecordType?.GetProperty("IconSprite", AnyInstance);

        internal static void ValidateAndLog(ManualLogSource? log)
        {
            if (log == null)
                return;

            var bindings = new (string Name, MemberInfo? Member, bool Required)[]
            {
                ("InventoryMapManager.mapCamera", InvMapCamera, true),
                ("InventoryMapManager.gameMap", InvGameMap, true),
                ("InventoryMapManager.wideMap", InvWideMap, true),
                ("InventoryMapManager.sceneMapFade", InvSceneMapFade, false),
                ("InventoryWideMap.fadeGroup", WideMapFadeGroup, false),
                ("InventoryMapManager.sceneMap", InvSceneMap, false),
                ("InventoryMapManager.gameMapParent", InvGameMapParent, false),
                ("InventoryMapManager.wideMapParent", InvWideMapParent, false),
                ("InventoryMapManager.isZoomed", InvIsZoomed, true),
                ("InventoryMapManager.keyParent", InvKeyParent, false),
                ("InventoryMapManager.keyPrompt", InvKeyPrompt, false),
                ("InventoryMapManager.panArrowUp", InvPanArrowUp, false),
                ("InventoryMapManager.panArrowDown", InvPanArrowDown, false),
                ("InventoryMapManager.panArrowLeft", InvPanArrowLeft, false),
                ("InventoryMapManager.panArrowRight", InvPanArrowRight, false),
                ("InventoryMapManager.OnPaneStart", InvOnPaneStart, true),
                ("InventoryMapManager.OnDisable", InvOnDisable, true),
                ("InventoryMapManager.ZoomIn(MapZone,bool)", InvZoomIn, true),
                ("InventoryMapManager.AutoZoomIn", InvAutoZoomIn, true),
                ("InventoryMapManager.ZoomOut", InvZoomOut, true),
                ("InventoryMapManager.SetMarkerZoom", InvSetMarkerZoom, false),
                ("InventoryMapManager.MoveSelection", InvMoveSelection, false),
                ("InventoryMapManager.MoveSelectionPage", InvMoveSelectionPage, false),
                ("InventoryMapManager.SuperButtonSelected", InvSuperButtonSelected, false),
                ("InventoryMapManager.mapMarkerMenu", InvMapMarkerMenu, false),
                ("InventoryItemManager.SubmitButtonSelected", InvItemSubmitButtonSelected, false),
                ("InventoryItemManager.ExtraButtonSelected", InvItemExtraButtonSelected, false),
                ("MapMarkerMenu.Open", MapMarkerMenuOpen, false),
                ("MapMarkerMenu.Close", MapMarkerMenuClose, false),
                ("MapMarkerMenu.PanMap", MapMarkerMenuPanMap, false),
                ("MapMarkerMenu.PlaceMarker", MapMarkerMenuPlaceMarker, false),
                ("MapMarkerMenu.RemoveMarker", MapMarkerMenuRemoveMarker, false),
                ("MapMarkerMenu.UpdateAmounts", MapMarkerMenuUpdateAmounts, false),
                ("MapMarkerMenu.IsColliding", MapMarkerMenuIsColliding, false),
                ("MapMarkerMenu.IsNotColliding", MapMarkerMenuIsNotColliding, false),
                ("MapMarkerMenu.inPlacementMode", MapMarkerMenuInPlacement, false),
                ("MapMarkerMenu.selectedIndex", MapMarkerMenuSelectedIndex, false),
                ("MapMarkerMenu.audioSource", MapMarkerMenuAudioSource, false),
                ("MapMarkerMenu.placeClip", MapMarkerMenuPlaceClip, false),
                ("MapMarkerMenu.removeClip", MapMarkerMenuRemoveClip, false),
                ("MapMarkerMenu.placementCursor", MapMarkerMenuPlacementCursor, false),
                ("MapMarkerMenu.placementCursorOrigin", MapMarkerMenuPlacementCursorOrigin, false),
                ("InventoryPaneList.OnOpeningInventory", PaneListOnOpening, true),
                ("InventoryPaneList.OnClosingInventory", PaneListOnClosing, true),
                ("InventoryPaneList.CloseBlocked", PaneListCloseBlocked, false),
                ("InventoryPaneList.CanSwitchPanes", PaneListCanSwitchPanes, false),
                ("InventoryPaneList.InSubMenu", PaneListInSubMenu, false),
                ("InventoryPaneInput.Update", PaneInputUpdate, false),
                ("InventoryPaneInput.PressCancel", PaneInputPressCancel, false),
                ("MapMarkerMenu.Update", MapMarkerMenuUpdate, false),
                ("Platform.GetMenuAction(HeroActions,bool,bool)", PlatformGetMenuAction, false),
                ("InputHandler.GetSticksInput(out bool)", InputHandlerGetSticksInput, false),
                ("ListenForInventoryShortcut.OnUpdate", ListenForInventoryShortcutOnUpdate, false),
                ("ListenForInventory.OnUpdate", ListenForInventoryOnUpdate, false),
                ("ListenForPaneLeft.OnUpdate", ListenForPaneLeftOnUpdate, false),
                ("ListenForPaneRight.OnUpdate", ListenForPaneRightOnUpdate, false),
                ("ListenForQuickMap.OnUpdate", ListenForQuickMapOnUpdate, false),
                ("ListenForQuickMapV2.OnUpdate", ListenForQuickMapV2OnUpdate, false),
                ("InventoryMapManager.controlFSM", InvControlFsm, false),
                ("InventoryMapManager.LockedZoomUndo", InvLockedZoomUndo, false),
                ("InventoryMapManager.zoomRoutine", InvZoomRoutine, false),
                ("InventoryItemManager.IsActionsBlocked", InvItemMgrActionsBlocked, false),
                ("GameMap.TryOpenQuickMap", GameMapTryOpenQuick, true),
                ("GameMap.CloseQuickMap", GameMapCloseQuick, true),
                ("GameMap.SetIsZoomed(bool)", GameMapSetIsZoomed, false),
                ("GameMap.SetupMapMarkers", GameMapSetupMapMarkers, false),
                ("GameMap.compassIcon", GameMapCompassIcon, false),
                ("GameMap.fleaPinParents", GameMapFleaPinParents, false),
                ("GameMap.mapMarkerTemplates", GameMapMarkerTemplates, false),
                ("GameMap.markerParent", GameMapMarkerParent, false),
                ("GameMap.spawnedMapMarkers", GameMapSpawnedMarkers, false),
                ("GameMap.IsOnIslandMap(out)", GameMapIsOnIslandMap, false),
                ("GameMapScene.excludeBounds", GameMapSceneExcludeBounds, false),
                ("GameMapScene.TryGetSpriteBounds", GameMapSceneTryBounds, true),
                ("GameMapScene.TryGetSpriteBounds(Transform,out Bounds)", GameMapSceneTryBoundsInSpace, false),
                ("PlayerData.GetPlacedMarkers(string)", PdGetPlacedMarkers, false),
                ("PlayerData.SetPlacedMarkers(string,WrappedVector2List[])", PdSetPlacedMarkers, false),
                ("QuestMapMarker.IsActive(bool,MapZone)", QuestMarkerIsActive, true),
                ("QuestMapMarker.quest", QuestMarkerQuest, false),
                ("QuestMapMarker.targetSceneName", QuestMarkerTargetScene, false),
                ("QuestMapMarker.quickMapZone", QuestMarkerQuickZone, false),
                ("MapMarkerArrow.initialPos", MapMarkerInitialPos, true),
                ("DeactivatePlayerDataTest.test", DeactPdTest, false),
                ("MapPin.parentScene", MapPinParentScene, false),
                ("HeroController.acceptingInput", HeroAcceptingInput, false),
                ("HeroController.StartInvulnerable(float)", HeroStartInvulnerable, false),
                ("HeroController.StartAnimationControl()", HeroStartAnimationControl, false),
                ("HeroController.AffectedByGravity(bool)", HeroAffectedByGravity, false),
                ("HeroController.RegainControl()", HeroRegainControl, false),
                ("HeroControllerStates.isCaptured", HeroStateIsCaptured, false),
                ("GeoRock.hitsInt", GeoRockHitsInt, false),
                ("RosaryCache.IsCompleted", RosaryCacheIsCompleted, false),
                ("RosaryCache.State", RosaryCacheState, false),
                ("RosaryCache.HitCount", RosaryCacheHitCount, false),
                ("RosaryCache.persistent", RosaryCachePersistent, false),
                ("BreakableHolder.hitsLeft", BreakableHolderHitsLeft, false),
                ("BreakableHolder.isBroken", BreakableHolderIsBroken, false),
                ("BreakableHolder.persistent", BreakableHolderPersistent, false),
                ("Breakable.isBroken", BreakableIsBroken, false),
                ("Breakable.wasAlreadyBroken", BreakableWasAlreadyBroken, false),
                ("Breakable.persistent", BreakablePersistent, false),
                ("CollectableItemPickup.activatedSave", CollectablePickupActivatedSave, false),
                ("CollectableItemPickup.activatedRead", CollectablePickupActivatedRead, false),
                ("CollectableItemPickup.persistent", CollectablePickupPersistent, false),
                ("CurrencyObjectBase.activated", CurrencyObjActivated, false),
                ("CurrencyObjectBase.isBroken", CurrencyObjIsBroken, false),
                ("CurrencyObjectBase.persistent", CurrencyObjPersistent, false),
                ("RosaryCache.Hit", RosaryCacheHit, false),
                ("CurrencyObjectBase.DoCollect", CurrencyObjDoCollect, false),
                ("CollectableItemPickup.DoPickupAction", CollectablePickupDoAction, false),
                ("BreakableHolder.Hit", BreakableHolderHit, false),
                ("Breakable.Break", BreakableBreak, false),
                ("Breakable.BreakSelf", BreakableBreakSelf, false),
                ("GameCameras.IsHudVisible", GameCamerasIsHudVisibleProp, false),
                ("GameCameras.IsInCinematic", GameCamerasIsInCinematicProp, false),
                ("HudCanvas.IsVisible", HudCanvasIsVisibleProp, false),
                ("HudGlobalHide.IsHidden", HudGlobalHideIsHiddenProp, false),
                ("QuestManager.GetActiveQuests()", QuestManagerGetActiveQuests, false),
                ("QuestManager.GetAcceptedQuests()", QuestManagerGetAcceptedQuests, false),
                ("FullQuestBase.Targets", FullQuestTargetsProp, false),
                ("FullQuestBase.TargetsAndCounters", FullQuestTargetsAndCountersProp, false),
                ("FullQuestBase.QuestTarget.Counter", FullQuestTargetCounterField, false),
                ("FullQuestBase.QuestTarget.Count", FullQuestTargetCountField, false),
                ("FullQuestBase.QuestTarget.AltTest", FullQuestTargetAltTestField, false),
                ("PlayerDataTest.IsFulfilled", PlayerDataTestIsFulfilledProp, false),
                ("PlayerDataTest.TestGroups", PlayerDataTestGroupsField, false),
                ("FullQuestBase.IsAccepted", FullQuestIsAcceptedProp, false),
                ("FullQuestBase.IsCompleted", FullQuestIsCompletedProp, false),
                ("FullQuestBase.CanComplete", FullQuestCanCompleteProp, false),
                ("BasicQuestBase.DisplayName", BasicQuestDisplayNameProp, false),
                ("QuestTargetJournalGroup.enemies", QuestTargetJournalEnemies, false),
                ("EnemyJournalRecord.DisplayName", EnemyJournalDisplayNameProp, false),
                ("EnemyJournalRecord.IconSprite", EnemyJournalIconSpriteProp, false),
            };

            var missingRequired = new List<string>();
            var missingOptional = new List<string>();
            int resolved = 0;

            for (int i = 0; i < bindings.Length; i++)
            {
                if (bindings[i].Member != null)
                {
                    resolved++;
                }
                else if (bindings[i].Required)
                {
                    missingRequired.Add(bindings[i].Name);
                }
                else
                {
                    missingOptional.Add(bindings[i].Name);
                }
            }

            if (missingRequired.Count == 0 && missingOptional.Count == 0)
            {
                log.LogInfo($"[SilksongCollectibleMap] Reflection health check OK ({resolved}/{bindings.Length} bindings verified).");
                return;
            }

            if (missingRequired.Count > 0)
            {
                log.LogWarning(
                    $"[SilksongCollectibleMap] Missing {missingRequired.Count} required game reflection binding(s) (possible game update mismatch): {string.Join(", ", missingRequired)}");
            }

            if (missingOptional.Count > 0)
            {
                log.LogDebug(
                    $"[SilksongCollectibleMap] Missing {missingOptional.Count} optional reflection binding(s): {string.Join(", ", missingOptional)}");
            }
        }
    }
}
