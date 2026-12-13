using System;
using Coffee.UISoftMask;
using UnityEngine;
using UnityEngine.UI;

namespace SilksongCollectibleMap
{
    public sealed partial class NativeMapCanvas
    {
        private void BuildFullMapCanvases()
        {
            _fullCanvas = CreateWorldCanvas("FullMapCanvas", "Inventory", 50, out _fullGroup);
            _fullViewport = CreateViewportWidget(
                _fullCanvas.transform,
                "FullViewport",
                withLabelsAndCrosshair: true,
                withConnectors: true,
                withWaypointArrow: false,
                SoftMask.DownSamplingRate.None);

            _overlayCanvas = CreateWorldCanvas("OverlayCanvas", "Inventory", 150, out _overlayGroup);

            var roomGo = CreateUiChild(_overlayCanvas.transform, "HoveredRoomTag");
            _hoveredRoomRect = roomGo.GetComponent<RectTransform>();
            _hoveredRoomText = CreateText(roomGo, 13, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.90f, 0.88f, 0.84f, 0.94f), richText: false);
            AddShadow(roomGo);

            BuildHoverCard(_overlayCanvas.transform);

            // Bottom inline HUD strip (Act tag + 5 native category icon counters + 4 concise buttons)
            _bottomHudGo = CreateUiChild(_overlayCanvas.transform, "BottomHud");
            _bottomHudRect = _bottomHudGo.GetComponent<RectTransform>();

            var actGo = CreateUiChild(_bottomHudGo.transform, "ActTag");
            _bottomActText = CreateText(actGo, 12, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.84f, 0.80f, 0.70f, 0.92f), richText: false);
            AddShadow(actGo);

            for (int i = 0; i < 5; i++)
            {
                var itemGo = CreateUiChild(_bottomHudGo.transform, $"Stat_{i}");
                _bottomStatItemRects[i] = itemGo.GetComponent<RectTransform>();
                _bottomStatIcons[i] = CreateSpriteImage(itemGo.transform, "Icon");
                var cntGo = CreateUiChild(itemGo.transform, "Count");
                _bottomStatCounts[i] = CreateText(cntGo, 13, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.88f, 0.86f, 0.80f, 0.95f), richText: false);
                AddShadow(cntGo);
            }

            for (int i = 0; i < 4; i++)
            {
                var btnGo = CreateUiChild(_bottomHudGo.transform, $"HudBtn_{i}");
                _bottomBtnRects[i] = btnGo.GetComponent<RectTransform>();
                _bottomBtnBgs[i] = btnGo.AddComponent<Image>();
                _bottomBtnBgs[i].color = new Color(0.06f, 0.08f, 0.12f, 0.0f);
                _bottomBtnBgs[i].raycastTarget = false;

                var tGo = CreateUiChild(btnGo.transform, "Label");
                StretchFull(tGo.GetComponent<RectTransform>());
                _bottomBtnTexts[i] = CreateText(tGo, 13, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.88f, 0.86f, 0.80f, 0.94f), richText: false);
                AddShadow(tGo);
            }

            // Return-to-real-terrain button (when viewing vanilla temp)
            _backBtnGo = CreateUiChild(_overlayCanvas.transform, "BackToRealBtn");
            _backBtnRect = _backBtnGo.GetComponent<RectTransform>();
            var backBg = _backBtnGo.AddComponent<Image>();
            backBg.color = new Color(0.05f, 0.07f, 0.11f, 0.85f);
            backBg.raycastTarget = false;
            var backBorder = CreateOutlineBox(_backBtnRect, "Border");
            backBorder.SetStyle(1.2f, new Color(0.90f, 0.84f, 0.62f, 0.70f));
            var backLblGo = CreateUiChild(_backBtnGo.transform, "Label");
            StretchFull(backLblGo.GetComponent<RectTransform>());
            _backBtnText = CreateText(backLblGo, 13, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.96f, 0.92f, 0.80f, 1f), richText: false);
            _backBtnText.text = "Real Terrain [M/Y]";
            _backBtnGo.SetActive(false);

            // Toast notification banner
            _toastGo = CreateUiChild(_overlayCanvas.transform, "Toast");
            _toastRect = _toastGo.GetComponent<RectTransform>();
            var toastBg = _toastGo.AddComponent<Image>();
            toastBg.color = new Color(0.05f, 0.07f, 0.12f, 0.94f);
            toastBg.raycastTarget = false;
            _toastBorder = CreateOutlineBox(_toastRect, "Border");
            var toastTxtGo = CreateUiChild(_toastGo.transform, "Text");
            StretchFull(toastTxtGo.GetComponent<RectTransform>());
            _toastText = CreateText(toastTxtGo, 14, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.98f, 0.95f, 0.88f, 1f), richText: false);
            _toastGo.SetActive(false);

            // Soft golden-silk radial vignette flash on teleport arrival
            var flashGo = CreateUiChild(_overlayCanvas.transform, "ArrivalFlash");
            StretchFull(flashGo.GetComponent<RectTransform>());
            _arrivalFlashImg = flashGo.AddComponent<Image>();
            _arrivalFlashImg.sprite = _vignetteFlashSprite;
            _arrivalFlashImg.raycastTarget = false;
            flashGo.SetActive(false);
        }

        private void BuildHoverCard(Transform parent)
        {
            _hoverCardGo = CreateUiChild(parent, "HoverCard");
            _hoverCardRect = _hoverCardGo.GetComponent<RectTransform>();
            _hoverCardBg = _hoverCardGo.AddComponent<Image>();
            _hoverCardBg.color = new Color(0.03f, 0.04f, 0.06f, 0.95f);
            _hoverCardBg.raycastTarget = false;

            _hoverCardBorder = CreateOutlineBox(_hoverCardRect, "CardBorder");

            var mediaGo = CreateUiChild(_hoverCardGo.transform, "MediaBox");
            _hoverMediaBox = mediaGo.GetComponent<RectTransform>();
            var mediaBg = mediaGo.AddComponent<Image>();
            mediaBg.color = new Color(0.015f, 0.02f, 0.035f, 0.98f);
            mediaBg.raycastTarget = false;
            mediaGo.AddComponent<RectMask2D>();

            var snapGo = CreateUiChild(mediaGo.transform, "RoomSnapshot");
            StretchFull(snapGo.GetComponent<RectTransform>());
            _hoverSnapshotImg = snapGo.AddComponent<RawImage>();
            _hoverSnapshotImg.color = Color.white;
            _hoverSnapshotImg.raycastTarget = false;

            var artGo = CreateUiChild(mediaGo.transform, "HdArtwork");
            _hoverArtworkImg = artGo.AddComponent<Image>();
            _hoverArtworkImg.preserveAspect = true;
            _hoverArtworkImg.raycastTarget = false;

            _hoverMediaBorder = CreateOutlineBox(_hoverMediaBox, "MediaBorder");

            _hoverSmallIcon = CreateSpriteImage(_hoverCardGo.transform, "SmallIcon");

            var titleGo = CreateUiChild(_hoverCardGo.transform, "Title");
            _hoverTitleText = CreateText(titleGo, 15, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.98f, 0.96f, 0.91f, 1f), richText: false);
            _hoverTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _hoverTitleText.verticalOverflow = VerticalWrapMode.Overflow;

            var sceneGo = CreateUiChild(_hoverCardGo.transform, "Scene");
            _hoverSceneText = CreateText(sceneGo, 12, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.72f, 0.70f, 0.64f, 1f), richText: false);

            var subGo = CreateUiChild(_hoverCardGo.transform, "Subtitle");
            _hoverSubText = CreateText(subGo, 12, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.84f, 0.81f, 0.76f, 1f), richText: false);
            _hoverSubText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var hintGo = CreateUiChild(_hoverCardGo.transform, "Hint");
            _hoverHintText = CreateText(hintGo, 12, FontStyle.Normal, TextAnchor.LowerLeft, new Color(1.00f, 0.84f, 0.42f, 1f), richText: true);
            _hoverHintText.horizontalOverflow = HorizontalWrapMode.Wrap;

            _hoverCardGo.SetActive(false);
        }

        public void RenderFullMap(in FullMapRenderParams p, out FullMapFrameResult result)
        {
            result = new FullMapFrameResult
            {
                HoveredWorldMx = p.CamX,
                HoveredWorldMy = p.CamY,
            };

            if (p.HudCam == null || p.Assets == null || !p.Assets.IsLoaded || p.Tracker == null)
            {
                if (_fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(false);
                return;
            }

            if (!_fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(true);
            if (!_overlayCanvas.gameObject.activeSelf) _overlayCanvas.gameObject.SetActive(true);
            if (_quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(false);
            if (_miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(false);

            float s = p.UiScale;
            float effZoom = p.Zoom * s;
            float fadeAlpha = ReadNativeInventoryFadeAlpha(p.ActiveInvMgr);
            if (Mathf.Abs(_fullGroup.alpha - fadeAlpha) > 0.004f) _fullGroup.alpha = fadeAlpha;
            if (Mathf.Abs(_overlayGroup.alpha - fadeAlpha) > 0.004f) _overlayGroup.alpha = fadeAlpha;

            // Follow Silksong's live Inventory/Map tab-switch slide offset seamlessly
            Vector2 paneWorldOffset = Vector2.zero;
            if (p.ActiveInvMgr != null)
            {
                Transform pt = p.ActiveInvMgr.transform;
                Vector3 lp = pt.localPosition;
                if (lp.sqrMagnitude > 1e-6f)
                {
                    Vector3 wd = pt.parent != null ? pt.parent.TransformVector(lp) : lp;
                    paneWorldOffset = new Vector2(wd.x, wd.y);
                }
            }

            SyncCanvasToHudCamera(_fullCanvas, p.HudCam, 2.0f, p.HudPpu, paneWorldOffset);
            SyncCanvasToHudCamera(_overlayCanvas, p.HudCam, -28.5f, p.HudPpu, paneWorldOffset);

            Rect hudPr = p.HudCam.pixelRect;
            float hudGuiX = hudPr.x;
            float hudGuiY = Screen.height - hudPr.yMax;
            float hudCenterGuiX = hudGuiX + hudPr.width * 0.5f;
            float hudCenterGuiY = hudGuiY + hudPr.height * 0.5f;

            float padX = Mathf.Round(10f * s);
            float padTop = Mathf.Round(16f * s);
            float padBot = Mathf.Round(14f * s);
            float vpW = Mathf.Max(64f, p.BorderRectGui.width - padX * 2f);
            float vpH = Mathf.Max(64f, p.BorderRectGui.height - padTop - padBot);
            float vpGuiCx = p.BorderRectGui.x + p.BorderRectGui.width * 0.5f;
            float vpGuiCy = p.BorderRectGui.y + padTop + vpH * 0.5f;
            Vector2 vpCanvasPos = new Vector2(vpGuiCx - hudCenterGuiX, hudCenterGuiY - vpGuiCy);

            SetRectIfChanged(_fullViewport.ViewportRect, vpCanvasPos, new Vector2(vpW, vpH));

            // 1. Seamless 1x/2x/3x Terrain Tiles + GPU SoftMask Fog of War
            UpdateTerrainTiles(_fullViewport, p.Assets, p.CamX, p.CamY, effZoom, 0.96f);

            // 1b. Room Transition Connectors + Hornet Breadcrumb Trail + Unexplored Exits
            UpdateRoomConnectors(_fullViewport, p.Tracker, p.ShowRoomConnectors, p.CamX, p.CamY, effZoom, s);
            UpdateBreadcrumbTrail(_fullViewport, p.BreadcrumbTrail, p.ShowBreadcrumbTrail, p.CamX, p.CamY, effZoom, 7.5f * s, 1f);
            UpdateUnexploredExits(_fullViewport, p.Tracker, p.HighlightUnexploredExits, p.CamX, p.CamY, effZoom, 12f * s, 1f, animatePulse: true);

            // 2. Inset Panel Headers + Bilingual Zone Labels
            int pUsed = 0;
            if (p.Zoom >= 0.22f && p.Assets.Index?.Panels != null)
            {
                int pFont = Mathf.Max(10, Mathf.RoundToInt(13f * s));
                Color panelCol = new Color(0.84f, 0.91f, 0.98f, 0.90f);
                foreach (var pb in p.Assets.Index.Panels)
                {
                    float vx = (pb.X - p.CamX) * effZoom;
                    float vy = (p.CamY - pb.Y) * effZoom;
                    float sw = pb.W * effZoom;
                    if (vx + sw < -vpW * 0.5f || vx > vpW * 0.5f || vy < -vpH * 0.5f - 24f * s || vy > vpH * 0.5f + 30f * s) continue;
                    var slot = AcquireLabelSlot(_panelLabelPool, _fullViewport.LabelsLayer, "Panel", pUsed++, FontStyle.Bold, TextAnchor.UpperLeft, withShadow: true);
                    SetFontSizeIfChanged(slot.Label, pFont);
                    SetColorIfChanged(slot.Label, panelCol);
                    SetTextIfChanged(slot.Label, p.IsChineseUi ? pb.Zh : (!string.IsNullOrEmpty(pb.En) ? pb.En : pb.Zh));
                    float lw = Mathf.Max(180f * s, sw - 12f * s);
                    float lh = 22f * s;
                    SetRectIfChanged(slot.Rect, new Vector2(vx + 6f * s + lw * 0.5f, vy - 4f * s - lh * 0.5f), new Vector2(lw, lh));
                }
            }
            HideUnusedLabels(_panelLabelPool, pUsed);

            int zUsed = 0;
            if (p.ShowZoneLabels && p.Assets.Index?.Zones != null)
            {
                int mainSize = Mathf.Max(11, Mathf.RoundToInt(Mathf.Clamp(11f + Mathf.Pow(p.Zoom, 0.55f) * 9.5f, 11f, 22f) * s));
                float lblW = 280f * s;
                float cullX = vpW * 0.5f + 160f * s;
                float cullY = vpH * 0.5f + 44f * s;
                foreach (var z in p.Assets.Index.Zones)
                {
                    float vx = (z.Mx - p.CamX) * effZoom;
                    float vy = (p.CamY - z.My) * effZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;

                    string zoneName = p.IsChineseUi ? z.Zh : z.En;
                    Color zoneCol = new Color(
                        Mathf.Lerp(0.96f, z.R / 255f, 0.28f),
                        Mathf.Lerp(0.96f, z.G / 255f, 0.28f),
                        Mathf.Lerp(0.98f, z.B / 255f, 0.28f),
                        0.90f);

                    var slot = AcquireLabelSlot(_zoneLabelPool, _fullViewport.LabelsLayer, "Zone", zUsed++, FontStyle.Bold, TextAnchor.MiddleCenter, withShadow: true);
                    SetFontSizeIfChanged(slot.Label, mainSize);
                    SetColorIfChanged(slot.Label, zoneCol);
                    SetTextIfChanged(slot.Label, zoneName);
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(lblW, mainSize + 8f * s));
                }
            }
            HideUnusedLabels(_zoneLabelPool, zUsed);

            // 3. Visible Pins, Category Color Rings, High-Value Pulse Glow & Cursor Snapping
            Vector2 cursorVp = p.UsingMouseCursor
                ? new Vector2(p.CursorLocalGui.x - vpW * 0.5f, vpH * 0.5f - p.CursorLocalGui.y)
                : Vector2.zero;

            float iconBase = p.IconSizePx * s * Mathf.Clamp(0.62f + Mathf.Pow(p.Zoom, 0.35f) * 0.36f, 0.65f, 1.55f);
            float snapRadius = (p.UsingMouseCursor ? 24f : 32f) * s;
            float bestDist = snapRadius;
            float cullXPin = vpW * 0.5f + 42f * s;
            float cullYPin = vpH * 0.5f + 42f * s;
            float pulseWave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.8f);

            var pins = p.Tracker.VisiblePins;
            int pinUsed = 0;
            for (int i = 0; i < pins.Count; i++)
            {
                var pin = pins[i];
                float vx = (pin.Mx - p.CamX) * effZoom;
                float vy = (p.CamY - pin.My) * effZoom;
                if (Mathf.Abs(vx) > cullXPin || Mathf.Abs(vy) > cullYPin) continue;

                bool isHighValue = !pin.IsCollected && (pin.Cat == "core" || pin.Cat == "flea");
                float sz = pin.IsQuest ? iconBase * 1.32f
                         : pin.IsPoi ? iconBase * 1.15f
                         : pin.IsPlayerMarker ? iconBase * 1.05f
                         : pin.IsBench ? iconBase * 1.12f
                         : isHighValue ? iconBase * 1.08f
                         : (pin.Cat == "rosary" || pin.Cat == "shards") ? iconBase * 0.85f
                         : iconBase;
                if (pin.IsCollected) sz *= 0.86f;
                if (isHighValue && p.HighValuePinPulse)
                    sz *= (1f + pulseWave * 0.14f);

                float dist = Vector2.Distance(cursorVp, new Vector2(vx, vy));
                if (dist < bestDist)
                {
                    bestDist = dist;
                    result.HoveredPin = pin;
                    result.HoveredPin.ScreenX = vx;
                    result.HoveredPin.ScreenY = vy;
                    result.HasHoveredPin = true;
                }

                var slot = AcquirePinSlot(_fullViewport, pinUsed++);
                SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(sz, sz));

                // Soft glow halo (radiant aura on quest pins & pulsing glow on high-value items)
                if (!slot.Halo.gameObject.activeSelf) slot.Halo.gameObject.SetActive(true);
                Color ringCol = GetCategoryRingColor(pin.Cat, pin.IsBench);
                if (pin.IsQuest)
                {
                    float glowSz = sz * 1.48f;
                    SetRectIfChanged(slot.Halo.rectTransform, Vector2.zero, new Vector2(glowSz, glowSz));
                    SetColorIfChanged(slot.Halo, new Color(1.00f, 0.90f, 0.52f, 0.34f));
                }
                else if (isHighValue && p.HighValuePinPulse)
                {
                    float glowSz = sz * (1.55f + pulseWave * 0.35f);
                    SetRectIfChanged(slot.Halo.rectTransform, Vector2.zero, new Vector2(glowSz, glowSz));
                    SetColorIfChanged(slot.Halo, new Color(ringCol.r, ringCol.g, ringCol.b, 0.32f + pulseWave * 0.34f));
                }
                else
                {
                    SetRectIfChanged(slot.Halo.rectTransform, Vector2.zero, new Vector2(sz * 1.15f, sz * 1.15f));
                    SetColorIfChanged(slot.Halo, new Color(0.02f, 0.02f, 0.03f, pin.IsCollected ? 0.28f : 0.55f));
                }

                // Category Color Ring (collectibles & benches only; native quests/POIs/markers stay clean)
                bool showRing = p.ShowPinColorRings && !pin.IsCollected && !pin.IsQuest && !pin.IsPoi && !pin.IsPlayerMarker;
                if (slot.Ring.gameObject.activeSelf != showRing) slot.Ring.gameObject.SetActive(showRing);
                if (showRing)
                {
                    float rsz = sz * 1.32f;
                    SetRectIfChanged(slot.Ring.rectTransform, Vector2.zero, new Vector2(rsz, rsz));
                    SetColorIfChanged(slot.Ring, ringCol);
                }

                // Main icon (dimmed if already collected)
                if (slot.Icon.sprite != pin.Sprite) slot.Icon.sprite = pin.Sprite;
                SetColorIfChanged(slot.Icon, pin.IsCollected ? new Color(0.85f, 0.88f, 0.86f, 0.46f) : Color.white);

                // Emerald checkmark badge for collected items
                if (slot.CheckBadge.gameObject.activeSelf != pin.IsCollected) slot.CheckBadge.gameObject.SetActive(pin.IsCollected);
                if (pin.IsCollected)
                {
                    float bsz = Mathf.Max(10f * s, sz * 0.48f);
                    SetRectIfChanged(slot.CheckBadge.rectTransform, new Vector2(sz * 0.32f, -sz * 0.32f), new Vector2(bsz, bsz));
                }
            }
            HideUnusedPins(_fullViewport, pinUsed);

            // Hover ring
            if (result.HasHoveredPin)
            {
                float hs = iconBase * 1.54f;
                bool canTp = result.HoveredPin.IsBench ? p.AllowBenchTp : p.AllowIconTp;
                Color ringCol = canTp ? new Color(1f, 0.86f, 0.38f, 0.95f) : new Color(0.92f, 0.90f, 0.85f, 0.85f);
                if (!_fullViewport.HoverRing.Root.activeSelf) _fullViewport.HoverRing.Root.SetActive(true);
                SetRectIfChanged(_fullViewport.HoverRing.Rect, new Vector2(result.HoveredPin.ScreenX, result.HoveredPin.ScreenY), new Vector2(hs, hs));
                _fullViewport.HoverRing.SetStyle(2f * s, ringCol);
            }
            else if (_fullViewport.HoverRing.Root.activeSelf)
            {
                _fullViewport.HoverRing.Root.SetActive(false);
            }

            // 4. Waypoint Beacon + Native Hornet (compact, no pulse) & Cocoon + Controller Crosshair
            UpdateWaypointMarker(_fullViewport, p.HasWaypoint, p.WaypointMx, p.WaypointMy, p.CamX, p.CamY, effZoom, 18f * s, 1f, clampEdgeArrow: false, animatePulse: true);
            UpdateHeroAndCocoon(_fullViewport, p.Tracker, p.CamX, p.CamY, effZoom, 18f * s, 1f, pulseHornet: false);

            bool showCross = !p.UsingMouseCursor;
            if (_fullViewport.CrosshairH.gameObject.activeSelf != showCross) _fullViewport.CrosshairH.gameObject.SetActive(showCross);
            if (_fullViewport.CrosshairV.gameObject.activeSelf != showCross) _fullViewport.CrosshairV.gameObject.SetActive(showCross);
            if (showCross)
            {
                Color crossCol = result.HasHoveredPin ? new Color(1f, 0.86f, 0.38f, 0.95f) : new Color(0.94f, 0.92f, 0.88f, 0.55f);
                float arm = 20f * s;
                float thick = Mathf.Max(1.2f, 1.5f * s);
                SetColorIfChanged(_fullViewport.CrosshairH, crossCol);
                SetColorIfChanged(_fullViewport.CrosshairV, crossCol);
                SetRectIfChanged(_fullViewport.CrosshairH.rectTransform, Vector2.zero, new Vector2(arm, thick));
                SetRectIfChanged(_fullViewport.CrosshairV.rectTransform, Vector2.zero, new Vector2(thick, arm));
            }

            // 5. Hovered room hit-test (top debug readout hidden unless ShowTechnicalSceneIds is enabled)
            result.HoveredWorldMx = cursorVp.x / effZoom + p.CamX;
            result.HoveredWorldMy = p.CamY - cursorVp.y / effZoom;
            var rooms = p.Assets.Index.Rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                if (result.HoveredWorldMx >= r.X && result.HoveredWorldMx <= r.X + r.W &&
                    result.HoveredWorldMy >= r.Y && result.HoveredWorldMy <= r.Y + r.H)
                {
                    result.HoveredRoom = r;
                    break;
                }
            }
            if (p.ShowTechnicalSceneIds && result.HoveredRoom != null)
            {
                if (!_hoveredRoomText.gameObject.activeSelf) _hoveredRoomText.gameObject.SetActive(true);
                SetFontSizeIfChanged(_hoveredRoomText, Mathf.Max(10, Mathf.RoundToInt(12f * s)));
                string hdr = MapLocale.RoomDisplayName(p.IsChineseUi, result.HoveredRoom, showTechId: true);
                SetTextIfChanged(_hoveredRoomText, hdr);
                SetRectIfChanged(_hoveredRoomRect, new Vector2(vpCanvasPos.x, vpCanvasPos.y + vpH * 0.5f - 28f * s), new Vector2(Mathf.Min(480f * s, vpW - 20f * s), 20f * s));
            }
            else if (_hoveredRoomText.gameObject.activeSelf)
            {
                _hoveredRoomText.gameObject.SetActive(false);
            }

            // 6. Real-Render Hover Preview Card (Full / Compact / Off)
            if (result.HasHoveredPin && p.HoverMode != HoverPreviewMode.Off)
            {
                UpdateHoverCard(vpCanvasPos, vpW, vpH, s, result.HoveredPin, in p);
            }
            else if (_hoverCardGo.activeSelf)
            {
                _hoverCardGo.SetActive(false);
            }

            // 7. Bottom Inline HUD Strip
            if (p.ShowBottomHud)
            {
                result.BottomHudConsumedClick = UpdateBottomHud(in p, hudPr, hudCenterGuiX, hudCenterGuiY, s);
            }
            else if (_bottomHudGo.activeSelf)
            {
                _bottomHudGo.SetActive(false);
            }

            if (_backBtnGo.activeSelf) _backBtnGo.SetActive(false);
        }

        private void UpdateHoverCard(
            Vector2 vpCanvasPos,
            float vpW,
            float vpH,
            float s,
            MapPinTarget pin,
            in FullMapRenderParams p)
        {
            if (!_hoverCardGo.activeSelf) _hoverCardGo.SetActive(true);

            bool zh = p.IsChineseUi;
            bool fullCard = p.HoverMode == HoverPreviewMode.FullCard;
            bool canTp = pin.IsBench ? p.AllowBenchTp : p.AllowIconTp;
            string tpHint = "";
            if (canTp)
            {
                tpHint = pin.IsCollected
                    ? MapLocale.T(zh, "<color=#55e6a5>✓</color> <color=#ffd56a>Click / T · Warp</color>", "<color=#55e6a5>✓</color> <color=#ffd56a>点击 / T 传送</color>")
                    : MapLocale.T(zh, "<color=#ffd56a>Click / T · Warp</color>", "<color=#ffd56a>点击 / T 传送</color>");
            }
            else if (pin.IsCollected)
            {
                tpHint = MapLocale.T(zh, "<color=#55e6a5>✓ Collected</color>", "<color=#55e6a5>✓ 已拾取</color>");
            }

            float pad = Mathf.Round(10f * s);
            float mediaW = fullCard ? Mathf.Round(176f * s) : 0f;
            float mediaH = fullCard ? Mathf.Round(99f * s) : 0f;
            float rightW = Mathf.Round(fullCard ? 196f * s : 220f * s);
            float cardW = fullCard ? (pad + mediaW + pad + rightW + pad) : (pad + rightW + pad);
            float cardH = Mathf.Max(mediaH, Mathf.Round(fullCard ? 102f * s : 78f * s)) + pad * 2f;

            float pinCx = vpCanvasPos.x + pin.ScreenX;
            float pinCy = vpCanvasPos.y + pin.ScreenY;
            float offset = 24f * s;
            float cx = pinCx + offset + cardW * 0.5f;
            float rightLim = vpCanvasPos.x + vpW * 0.5f - pad;
            float leftLim = vpCanvasPos.x - vpW * 0.5f + pad;
            if (cx + cardW * 0.5f > rightLim) cx = pinCx - offset - cardW * 0.5f;
            cx = Mathf.Clamp(cx, leftLim + cardW * 0.5f, Mathf.Max(leftLim + cardW * 0.5f, rightLim - cardW * 0.5f));

            float topLim = vpCanvasPos.y + vpH * 0.5f - pad;
            float botLim = vpCanvasPos.y - vpH * 0.5f + pad;
            float cy = Mathf.Clamp(pinCy, botLim + cardH * 0.5f, Mathf.Max(botLim + cardH * 0.5f, topLim - cardH * 0.5f));

            SetRectIfChanged(_hoverCardRect, new Vector2(cx, cy), new Vector2(cardW, cardH));

            Color borderCol = pin.IsCollected
                ? new Color(0.32f, 0.88f, 0.62f, 0.82f)
                : (canTp ? new Color(0.95f, 0.82f, 0.45f, 0.88f) : new Color(0.88f, 0.85f, 0.78f, 0.55f));
            _hoverCardBorder.SetStyle(1.4f * s, borderCol);

            if (_hoverMediaBox.gameObject.activeSelf != fullCard)
                _hoverMediaBox.gameObject.SetActive(fullCard);

            if (fullCard)
            {
                SetRectIfChanged(_hoverMediaBox, new Vector2(-cardW * 0.5f + pad + mediaW * 0.5f, 0f), new Vector2(mediaW, mediaH));
                _hoverMediaBorder.SetStyle(1f * s, new Color(0.72f, 0.70f, 0.64f, 0.48f));

                Texture2D curSnapTex = _hoverSnapshotImg.texture as Texture2D;
                Texture2D snapTex = (p.ShowScenePreviews && p.Previews != null)
                    ? p.Previews.TryGetSnapshot(pin.RawScene, pin.Key, curSnapTex)
                    : null;

                if (snapTex != null)
                {
                    if (!_hoverSnapshotImg.gameObject.activeSelf) _hoverSnapshotImg.gameObject.SetActive(true);
                    if (_hoverSnapshotImg.texture != snapTex) _hoverSnapshotImg.texture = snapTex;
                    if (_hoverArtworkImg.gameObject.activeSelf) _hoverArtworkImg.gameObject.SetActive(false);
                }
                else
                {
                    if (_hoverSnapshotImg.gameObject.activeSelf) _hoverSnapshotImg.gameObject.SetActive(false);
                    if (!_hoverArtworkImg.gameObject.activeSelf) _hoverArtworkImg.gameObject.SetActive(true);
                    if (_hoverArtworkImg.sprite != pin.Sprite) _hoverArtworkImg.sprite = pin.Sprite;
                    SetColorIfChanged(_hoverArtworkImg, Color.white);
                    float artSz = Mathf.Round(68f * s);
                    SetRectIfChanged(_hoverArtworkImg.rectTransform, Vector2.zero, new Vector2(artSz, artSz));
                }
            }

            float rightLeft = fullCard ? (-cardW * 0.5f + pad + mediaW + pad) : (-cardW * 0.5f + pad);
            float topY = cardH * 0.5f - pad;
            float iconSz = Mathf.Round(30f * s);

            if (_hoverSmallIcon.sprite != pin.Sprite) _hoverSmallIcon.sprite = pin.Sprite;
            SetColorIfChanged(_hoverSmallIcon, Color.white);
            SetRectIfChanged(_hoverSmallIcon.rectTransform, new Vector2(rightLeft + iconSz * 0.5f, topY - iconSz * 0.5f), new Vector2(iconSz, iconSz));

            float txtX = rightLeft + iconSz + 6f * s;
            float txtW = rightW - iconSz - 6f * s;

            SetFontSizeIfChanged(_hoverTitleText, Mathf.Max(11, Mathf.RoundToInt(14f * s)));
            SetTextIfChanged(_hoverTitleText, pin.Title);
            SetRectIfChanged(_hoverTitleText.rectTransform, new Vector2(txtX + txtW * 0.5f, topY - 12f * s), new Vector2(txtW, 24f * s));

            bool showSceneLine = p.ShowTechnicalSceneIds;
            if (_hoverSceneText.gameObject.activeSelf != showSceneLine) _hoverSceneText.gameObject.SetActive(showSceneLine);
            if (showSceneLine)
            {
                SetFontSizeIfChanged(_hoverSceneText, Mathf.Max(9, Mathf.RoundToInt(10f * s)));
                SetTextIfChanged(_hoverSceneText, $"{pin.RawScene} ({pin.Lx:F0}, {pin.Ly:F0})");
                SetRectIfChanged(_hoverSceneText.rectTransform, new Vector2(txtX + txtW * 0.5f, topY - 28f * s), new Vector2(txtW, 15f * s));
            }

            SetFontSizeIfChanged(_hoverSubText, Mathf.Max(9, Mathf.RoundToInt(12f * s)));
            SetTextIfChanged(_hoverSubText, pin.Subtitle);
            float subTop = showSceneLine ? (topY - 54f * s) : (topY - 46f * s);
            SetRectIfChanged(_hoverSubText.rectTransform, new Vector2(rightLeft + rightW * 0.5f, subTop), new Vector2(rightW, 28f * s));

            bool showHint = !string.IsNullOrEmpty(tpHint);
            if (_hoverHintText.gameObject.activeSelf != showHint) _hoverHintText.gameObject.SetActive(showHint);
            if (showHint)
            {
                SetFontSizeIfChanged(_hoverHintText, Mathf.Max(9, Mathf.RoundToInt(12f * s)));
                SetTextIfChanged(_hoverHintText, tpHint);
                SetRectIfChanged(_hoverHintText.rectTransform, new Vector2(rightLeft + rightW * 0.5f, -cardH * 0.5f + pad + 11f * s), new Vector2(rightW, 22f * s));
            }
        }

        private bool UpdateBottomHud(
            in FullMapRenderParams p,
            Rect hudPr,
            float hudCenterGuiX,
            float hudCenterGuiY,
            float s)
        {
            if (!_bottomHudGo.activeSelf) _bottomHudGo.SetActive(true);

            bool zh = p.IsChineseUi;
            float barW = Mathf.Max(200f * s, p.BorderRectGui.width - 12f * s);
            float barH = Mathf.Round(28f * s);
            float hudBottomGui = (Screen.height - hudPr.yMax) + hudPr.height;
            float barGuiY = Mathf.Min(hudBottomGui - barH - Mathf.Round(6f * s), Mathf.Round(p.BorderRectGui.yMax + 10f * s));
            float barGuiCx = p.BorderRectGui.x + p.BorderRectGui.width * 0.5f;
            float barGuiCy = barGuiY + barH * 0.5f;

            SetRectIfChanged(_bottomHudRect, new Vector2(barGuiCx - hudCenterGuiX, hudCenterGuiY - barGuiCy), new Vector2(barW, barH));

            int btnFont = Mathf.Max(10, Mathf.RoundToInt(13f * s));
            bool scaleChanged = _bottomBtnCachedFontSize != btnFont || Mathf.Abs(_bottomBtnCachedScale - s) > 0.01f;
            if (scaleChanged)
            {
                _bottomBtnCachedFontSize = btnFont;
                _bottomBtnCachedScale = s;
            }

            string lbl0 = MapLocale.T(zh, "Vanilla [M]", "原版 [M]");
            string lbl1 = p.AllowFreeTp
                ? MapLocale.T(zh, "Warp: Any", "任意传")
                : (p.AllowIconTp
                    ? MapLocale.T(zh, "Warp: All", "全图标传")
                    : (p.AllowBenchTp
                        ? MapLocale.T(zh, "Warp: Bench", "长椅传")
                        : MapLocale.T(zh, "Warp: Off", "传送关")));
            string lbl2 = p.RevealAllTerrain
                ? MapLocale.T(zh, "Fog: All", "全亮")
                : (p.ShowUnvisitedCollectibles
                    ? MapLocale.T(zh, "Fog: Zone", "获图显")
                    : MapLocale.T(zh, "Fog: Std", "原版雾"));
            string lbl3 = MapLocale.T(zh, "Center", "定位");

            float rx = barW * 0.5f;
            float gap = Mathf.Round(6f * s);
            float bh = Mathf.Round(24f * s);
            bool clicked = Input.GetMouseButtonDown(0);
            Vector2 mouseScreen = Input.mousePosition;
            bool consumedClick = false;

            for (int i = 0; i < 4; i++)
            {
                string lbl = i == 0 ? lbl0 : (i == 1 ? lbl1 : (i == 2 ? lbl2 : lbl3));
                SetFontSizeIfChanged(_bottomBtnTexts[i], btnFont);
                bool labelChanged = !string.Equals(_bottomBtnCachedLabels[i], lbl, StringComparison.Ordinal);
                if (labelChanged || scaleChanged)
                {
                    _bottomBtnTexts[i].text = lbl;
                    _bottomBtnCachedLabels[i] = lbl;
                    _bottomBtnCachedWidths[i] = Mathf.Max(56f * s, _bottomBtnTexts[i].preferredWidth + 14f * s);
                }

                float bw = _bottomBtnCachedWidths[i];
                rx -= bw;
                SetRectIfChanged(_bottomBtnRects[i], new Vector2(rx + bw * 0.5f, 0f), new Vector2(bw, bh));

                bool hover = RectTransformUtility.RectangleContainsScreenPoint(_bottomBtnRects[i], mouseScreen, p.HudCam);
                SetColorIfChanged(_bottomBtnTexts[i], hover
                    ? new Color(1.00f, 0.90f, 0.55f, 1f)
                    : new Color(0.88f, 0.86f, 0.80f, 0.94f));
                SetColorIfChanged(_bottomBtnBgs[i], hover
                    ? new Color(0.14f, 0.14f, 0.18f, 0.45f)
                    : new Color(0.06f, 0.08f, 0.12f, 0.0f));

                if (clicked && hover)
                {
                    consumedClick = true;
                    Action act = i == 0 ? p.OnSwitchVanilla : (i == 1 ? p.OnCycleTeleport : (i == 2 ? p.OnCycleReveal : p.OnCenterHero));
                    act?.Invoke();
                }

                rx -= gap;
            }

            // Left side: compact Act tag + 5 native category icons with pure numbers
            float lx = -barW * 0.5f;
            float availW = rx - lx - 10f * s;
            bool showStats = availW > 220f * s;
            if (_bottomActText.gameObject.activeSelf != showStats) _bottomActText.gameObject.SetActive(showStats);
            if (showStats)
            {
                int actFont = Mathf.Max(10, Mathf.RoundToInt(12f * s));
                SetFontSizeIfChanged(_bottomActText, actFont);
                SetTextIfChanged(_bottomActText, p.Tracker.CurrentActLabel);
                float actW = Mathf.Max(46f * s, _bottomActText.preferredWidth + 10f * s);
                SetRectIfChanged(_bottomActText.rectTransform, new Vector2(lx + actW * 0.5f, 0f), new Vector2(actW, bh));
                lx += actW + 6f * s;

                float iconSz = Mathf.Round(16f * s);
                float itemGap = Mathf.Round(10f * s);
                string[] cats = { "core", "relic", "flea", "rosary", "shards" };
                int[] counts =
                {
                    p.Tracker.RemCore,
                    p.Tracker.RemRelic,
                    p.Tracker.RemFlea,
                    p.Tracker.RemRosary,
                    p.Tracker.RemShards
                };

                for (int i = 0; i < 5; i++)
                {
                    var itemRt = _bottomStatItemRects[i];
                    var ic = _bottomStatIcons[i];
                    var ct = _bottomStatCounts[i];

                    float itemW = iconSz + 36f * s;
                    bool fits = (lx + itemW) <= (rx - 6f * s);
                    if (itemRt.gameObject.activeSelf != fits) itemRt.gameObject.SetActive(fits);
                    if (!fits) continue;

                    Sprite sp = p.Tracker.GetCategoryIconSprite(cats[i]);
                    if (sp != null && ic.sprite != sp) ic.sprite = sp;
                    SetColorIfChanged(ic, Color.white);
                    SetFontSizeIfChanged(ct, btnFont);
                    SetTextIfChanged(ct, counts[i].ToString());
                    float cntW = Mathf.Max(22f * s, ct.preferredWidth + 4f * s);
                    float totalW = iconSz + 4f * s + cntW;

                    SetRectIfChanged(itemRt, new Vector2(lx + totalW * 0.5f, 0f), new Vector2(totalW, bh));
                    SetRectIfChanged(ic.rectTransform, new Vector2(-totalW * 0.5f + iconSz * 0.5f, 0f), new Vector2(iconSz, iconSz));
                    SetRectIfChanged(ct.rectTransform, new Vector2(-totalW * 0.5f + iconSz + 4f * s + cntW * 0.5f, 0f), new Vector2(cntW, bh));
                    lx += totalW + itemGap;
                }
            }
            else
            {
                for (int i = 0; i < 5; i++)
                {
                    if (_bottomStatItemRects[i].gameObject.activeSelf) _bottomStatItemRects[i].gameObject.SetActive(false);
                }
            }

            return consumedClick;
        }
    }
}
