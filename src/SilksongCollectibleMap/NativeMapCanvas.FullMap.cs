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
            // Behind Inv_Border_* (sortingOrder 101, z=-2.2) & Menu_Border_Black (100, z=-2.14)
            // Above backboard (sortingOrder 0, z=7.3)
            _fullCanvas = CreateWorldCanvas("FullMapCanvas", "Inventory", 50, out _fullGroup);
            _fullViewport = CreateViewportWidget(_fullCanvas.transform, "FullViewport", withLabelsAndCrosshair: true, SoftMask.DownSamplingRate.None);

            // Overlay Canvas above Inv_Border_* (sortingOrder 150, z=-28.5) for Hover Card, Bottom HUD & Toast
            _overlayCanvas = CreateWorldCanvas("OverlayCanvas", "Inventory", 150, out _overlayGroup);

            var roomGo = CreateUiChild(_overlayCanvas.transform, "HoveredRoomTag");
            _hoveredRoomRect = roomGo.GetComponent<RectTransform>();
            _hoveredRoomText = CreateText(roomGo, 13, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.90f, 0.88f, 0.84f, 0.94f), richText: false);
            AddShadow(roomGo);

            BuildHoverCard(_overlayCanvas.transform);

            // Bottom inline HUD strip
            _bottomHudGo = CreateUiChild(_overlayCanvas.transform, "BottomHud");
            _bottomHudRect = _bottomHudGo.GetComponent<RectTransform>();

            var statsGo = CreateUiChild(_bottomHudGo.transform, "StatsText");
            _bottomStatsText = CreateText(statsGo, 13, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.76f, 0.74f, 0.68f, 0.95f), richText: true);
            AddShadow(statsGo);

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
            _backBtnText.text = "切回真实地形 [M/Y]";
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

            var badgeGo = CreateUiChild(mediaGo.transform, "MediaBadge");
            _hoverMediaBadgeBg = badgeGo.AddComponent<Image>();
            _hoverMediaBadgeBg.color = new Color(0.02f, 0.03f, 0.05f, 0.76f);
            _hoverMediaBadgeBg.raycastTarget = false;
            var badgeTxtGo = CreateUiChild(badgeGo.transform, "Text");
            StretchFull(badgeTxtGo.GetComponent<RectTransform>());
            _hoverMediaBadgeText = CreateText(badgeTxtGo, 10, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.86f, 0.84f, 0.78f, 0.95f), richText: false);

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

            SyncCanvasToHudCamera(_fullCanvas, p.HudCam, 2.0f, p.HudPpu);
            SyncCanvasToHudCamera(_overlayCanvas, p.HudCam, -28.5f, p.HudPpu);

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
                    SetTextIfChanged(slot.Label, pb.Zh);
                    float lw = Mathf.Max(180f * s, sw - 12f * s);
                    float lh = 22f * s;
                    SetRectIfChanged(slot.Rect, new Vector2(vx + 6f * s + lw * 0.5f, vy - 4f * s - lh * 0.5f), new Vector2(lw, lh));
                }
            }
            HideUnusedLabels(_panelLabelPool, pUsed);

            int zUsed = 0;
            if (p.ShowZoneLabels && p.Assets.Index?.Zones != null)
            {
                int zhSize = Mathf.Max(11, Mathf.RoundToInt(Mathf.Clamp(11f + Mathf.Pow(p.Zoom, 0.55f) * 10f, 11f, 24f) * s));
                int enSize = Mathf.Max(9, Mathf.RoundToInt(zhSize * 0.58f));
                float lblW = 260f * s;
                float cullX = vpW * 0.5f + 150f * s;
                float cullY = vpH * 0.5f + 44f * s;
                Color zhCol = new Color(0.98f, 0.98f, 0.99f, 0.90f);
                foreach (var z in p.Assets.Index.Zones)
                {
                    float vx = (z.Mx - p.CamX) * effZoom;
                    float vy = (p.CamY - z.My) * effZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;

                    var zhSlot = AcquireLabelSlot(_zoneZhPool, _fullViewport.LabelsLayer, "ZoneZh", zUsed, FontStyle.Bold, TextAnchor.MiddleCenter, withShadow: true);
                    SetFontSizeIfChanged(zhSlot.Label, zhSize);
                    SetColorIfChanged(zhSlot.Label, zhCol);
                    SetTextIfChanged(zhSlot.Label, z.Zh);
                    SetRectIfChanged(zhSlot.Rect, new Vector2(vx, vy + zhSize * 0.35f), new Vector2(lblW, zhSize + 8f * s));

                    var enSlot = AcquireLabelSlot(_zoneEnPool, _fullViewport.LabelsLayer, "ZoneEn", zUsed, FontStyle.Normal, TextAnchor.MiddleCenter, withShadow: true);
                    SetFontSizeIfChanged(enSlot.Label, enSize);
                    SetColorIfChanged(enSlot.Label, new Color(z.R / 255f, z.G / 255f, z.B / 255f, 0.88f));
                    SetTextIfChanged(enSlot.Label, z.En);
                    SetRectIfChanged(enSlot.Rect, new Vector2(vx, vy - zhSize * 0.42f), new Vector2(lblW, enSize + 6f * s));
                    zUsed++;
                }
            }
            HideUnusedLabels(_zoneZhPool, zUsed);
            HideUnusedLabels(_zoneEnPool, zUsed);

            // 3. Visible Pins & Cursor Snapping
            Vector2 cursorVp = p.UsingMouseCursor
                ? new Vector2(p.CursorLocalGui.x - vpW * 0.5f, vpH * 0.5f - p.CursorLocalGui.y)
                : Vector2.zero;

            float iconBase = p.IconSizePx * s * Mathf.Clamp(0.62f + Mathf.Pow(p.Zoom, 0.35f) * 0.36f, 0.65f, 1.55f);
            float snapRadius = (p.UsingMouseCursor ? 24f : 32f) * s;
            float bestDist = snapRadius;
            float cullXPin = vpW * 0.5f + 36f * s;
            float cullYPin = vpH * 0.5f + 36f * s;

            var pins = p.Tracker.VisiblePins;
            int pinUsed = 0;
            for (int i = 0; i < pins.Count; i++)
            {
                var pin = pins[i];
                float vx = (pin.Mx - p.CamX) * effZoom;
                float vy = (p.CamY - pin.My) * effZoom;
                if (Mathf.Abs(vx) > cullXPin || Mathf.Abs(vy) > cullYPin) continue;

                float sz = pin.IsBench ? iconBase * 1.12f
                         : (pin.Cat == "core" || pin.Cat == "flea") ? iconBase * 1.08f
                         : (pin.Cat == "rosary" || pin.Cat == "shards") ? iconBase * 0.85f
                         : iconBase;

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
                if (!slot.Halo.gameObject.activeSelf) slot.Halo.gameObject.SetActive(true);
                if (slot.Icon.sprite != pin.Sprite) slot.Icon.sprite = pin.Sprite;
                SetColorIfChanged(slot.Icon, Color.white);
            }
            HideUnusedPins(_fullViewport, pinUsed);

            // Hover ring
            if (result.HasHoveredPin)
            {
                float hs = iconBase * 1.50f;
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

            // 4. Hornet & Cocoon + Controller Crosshair
            UpdateHeroAndCocoon(_fullViewport, p.Tracker, p.CamX, p.CamY, effZoom, 26f * s, 1f, pulseHornet: true);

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

            // 5. Hovered room readout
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
            if (result.HoveredRoom != null)
            {
                string freeHint = p.AllowFreeTp ? "  ·  点击空降" : "";
                if (!_hoveredRoomText.gameObject.activeSelf) _hoveredRoomText.gameObject.SetActive(true);
                SetFontSizeIfChanged(_hoveredRoomText, Mathf.Max(10, Mathf.RoundToInt(13f * s)));
                SetTextIfChanged(_hoveredRoomText, $"{result.HoveredRoom.Zh} ({result.HoveredRoom.En}) · {result.HoveredRoom.RawScene}{freeHint}");
                SetRectIfChanged(_hoveredRoomRect, new Vector2(vpCanvasPos.x, vpCanvasPos.y + vpH * 0.5f - 48f * s), new Vector2(Mathf.Min(480f * s, vpW - 20f * s), 24f * s));
            }
            else if (_hoveredRoomText.gameObject.activeSelf)
            {
                _hoveredRoomText.gameObject.SetActive(false);
            }

            // 6. Real-Render Hover Preview Card
            if (result.HasHoveredPin)
            {
                UpdateHoverCard(vpCanvasPos, vpW, vpH, s, result.HoveredPin, p.Previews, p.AllowBenchTp, p.AllowIconTp, p.ShowScenePreviews);
            }
            else if (_hoverCardGo.activeSelf)
            {
                _hoverCardGo.SetActive(false);
            }

            // 7. Bottom Inline HUD Strip aligned cleanly inside hudCam.pixelRect
            result.BottomHudConsumedClick = UpdateBottomHud(in p, hudPr, hudCenterGuiX, hudCenterGuiY, s);

            if (_backBtnGo.activeSelf) _backBtnGo.SetActive(false);
        }

        private void UpdateHoverCard(
            Vector2 vpCanvasPos,
            float vpW,
            float vpH,
            float s,
            MapPinTarget pin,
            PreviewCaptureService previews,
            bool allowBenchTp,
            bool allowIconTp,
            bool showScenePreviews)
        {
            if (!_hoverCardGo.activeSelf) _hoverCardGo.SetActive(true);

            bool canTp = pin.IsBench ? allowBenchTp : allowIconTp;
            string tpHint = canTp
                ? "<color=#ffd56a>[点击 / A / T] 传送至此</color>"
                : ((!allowBenchTp && !allowIconTp)
                    ? "<color=#9a968c>传送已关闭（右下角可开启）</color>"
                    : "<color=#9a968c>当前「仅长椅」· 切「所有图标」可传</color>");

            float pad = Mathf.Round(10f * s);
            float mediaW = Mathf.Round(184f * s);
            float mediaH = Mathf.Round(104f * s);
            float rightW = Mathf.Round(206f * s);
            float cardW = pad + mediaW + pad + rightW + pad;
            float cardH = Mathf.Max(mediaH, Mathf.Round(116f * s)) + pad * 2f;

            float pinCx = vpCanvasPos.x + pin.ScreenX;
            float pinCy = vpCanvasPos.y + pin.ScreenY;
            float offset = 26f * s;
            float cx = pinCx + offset + cardW * 0.5f;
            float rightLim = vpCanvasPos.x + vpW * 0.5f - pad;
            float leftLim = vpCanvasPos.x - vpW * 0.5f + pad;
            if (cx + cardW * 0.5f > rightLim) cx = pinCx - offset - cardW * 0.5f;
            cx = Mathf.Clamp(cx, leftLim + cardW * 0.5f, Mathf.Max(leftLim + cardW * 0.5f, rightLim - cardW * 0.5f));

            float topLim = vpCanvasPos.y + vpH * 0.5f - pad;
            float botLim = vpCanvasPos.y - vpH * 0.5f + pad;
            float cy = Mathf.Clamp(pinCy, botLim + cardH * 0.5f, Mathf.Max(botLim + cardH * 0.5f, topLim - cardH * 0.5f));

            SetRectIfChanged(_hoverCardRect, new Vector2(cx, cy), new Vector2(cardW, cardH));

            Color borderCol = canTp ? new Color(0.95f, 0.82f, 0.45f, 0.88f) : new Color(0.88f, 0.85f, 0.78f, 0.62f);
            _hoverCardBorder.SetStyle(1.4f * s, borderCol);

            SetRectIfChanged(_hoverMediaBox, new Vector2(-cardW * 0.5f + pad + mediaW * 0.5f, 0f), new Vector2(mediaW, mediaH));
            _hoverMediaBorder.SetStyle(1f * s, new Color(0.72f, 0.70f, 0.64f, 0.55f));

            Texture2D curSnapTex = _hoverSnapshotImg.texture as Texture2D;
            Texture2D snapTex = (showScenePreviews && previews != null)
                ? previews.TryGetSnapshot(pin.RawScene, pin.Key, curSnapTex)
                : null;

            float badgeH = Mathf.Round(18f * s);
            SetRectIfChanged(_hoverMediaBadgeBg.rectTransform, new Vector2(0f, -mediaH * 0.5f + badgeH * 0.5f), new Vector2(mediaW, badgeH));
            SetFontSizeIfChanged(_hoverMediaBadgeText, Mathf.Max(9, Mathf.RoundToInt(10f * s)));

            if (snapTex != null)
            {
                if (!_hoverSnapshotImg.gameObject.activeSelf) _hoverSnapshotImg.gameObject.SetActive(true);
                if (_hoverSnapshotImg.texture != snapTex) _hoverSnapshotImg.texture = snapTex;
                if (_hoverArtworkImg.gameObject.activeSelf) _hoverArtworkImg.gameObject.SetActive(false);
                SetTextIfChanged(_hoverMediaBadgeText, "实景抓拍 · 游戏内真实画面");
            }
            else
            {
                if (_hoverSnapshotImg.gameObject.activeSelf) _hoverSnapshotImg.gameObject.SetActive(false);
                if (!_hoverArtworkImg.gameObject.activeSelf) _hoverArtworkImg.gameObject.SetActive(true);
                if (_hoverArtworkImg.sprite != pin.Sprite) _hoverArtworkImg.sprite = pin.Sprite;
                SetColorIfChanged(_hoverArtworkImg, Color.white);
                float artSz = Mathf.Round(66f * s);
                SetRectIfChanged(_hoverArtworkImg.rectTransform, new Vector2(0f, badgeH * 0.38f), new Vector2(artSz, artSz));
                SetTextIfChanged(_hoverMediaBadgeText, showScenePreviews ? "高清图标 · 进房后自动抓拍实景" : "游戏原生高清外观");
            }

            float rightLeft = -cardW * 0.5f + pad + mediaW + pad;
            float topY = cardH * 0.5f - pad;
            float iconSz = Mathf.Round(36f * s);

            if (_hoverSmallIcon.sprite != pin.Sprite) _hoverSmallIcon.sprite = pin.Sprite;
            SetColorIfChanged(_hoverSmallIcon, Color.white);
            SetRectIfChanged(_hoverSmallIcon.rectTransform, new Vector2(rightLeft + iconSz * 0.5f, topY - iconSz * 0.5f), new Vector2(iconSz, iconSz));

            float txtX = rightLeft + iconSz + 6f * s;
            float txtW = rightW - iconSz - 6f * s;

            SetFontSizeIfChanged(_hoverTitleText, Mathf.Max(11, Mathf.RoundToInt(15f * s)));
            SetTextIfChanged(_hoverTitleText, pin.Title);
            SetRectIfChanged(_hoverTitleText.rectTransform, new Vector2(txtX + txtW * 0.5f, topY - 11f * s), new Vector2(txtW, 22f * s));

            SetFontSizeIfChanged(_hoverSceneText, Mathf.Max(9, Mathf.RoundToInt(12f * s)));
            SetTextIfChanged(_hoverSceneText, pin.RawScene);
            SetRectIfChanged(_hoverSceneText.rectTransform, new Vector2(txtX + txtW * 0.5f, topY - 31f * s), new Vector2(txtW, 18f * s));

            SetFontSizeIfChanged(_hoverSubText, Mathf.Max(9, Mathf.RoundToInt(12f * s)));
            SetTextIfChanged(_hoverSubText, pin.Subtitle);
            SetRectIfChanged(_hoverSubText.rectTransform, new Vector2(rightLeft + rightW * 0.5f, topY - 64f * s), new Vector2(rightW, 38f * s));

            SetFontSizeIfChanged(_hoverHintText, Mathf.Max(9, Mathf.RoundToInt(12f * s)));
            SetTextIfChanged(_hoverHintText, tpHint);
            SetRectIfChanged(_hoverHintText.rectTransform, new Vector2(rightLeft + rightW * 0.5f, -cardH * 0.5f + pad + 16f * s), new Vector2(rightW, 32f * s));
        }

        private bool UpdateBottomHud(
            in FullMapRenderParams p,
            Rect hudPr,
            float hudCenterGuiX,
            float hudCenterGuiY,
            float s)
        {
            if (!_bottomHudGo.activeSelf) _bottomHudGo.SetActive(true);

            float barW = Mathf.Max(200f * s, p.BorderRectGui.width - 12f * s);
            float barH = Mathf.Round(28f * s);
            // Clamp inside HudCamera's actual viewport bottom (safe on 16:10 / letterboxed Steam Deck!)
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

            string lbl0 = "[M/Y] 原版地图";
            string lbl1 = p.AllowFreeTp ? "传送: 任意空降" : (p.AllowIconTp ? "传送: 所有图标" : (p.AllowBenchTp ? "传送: 仅长椅" : "传送: 关闭"));
            string lbl2 = p.RevealAllTerrain ? "透视: 全图全显" : (p.ShowUnvisitedCollectibles ? "透视: 获图全显" : "透视: 进房才显");
            string lbl3 = "[Space] 定位";

            float rx = barW * 0.5f;
            float gap = Mathf.Round(8f * s);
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
                    _bottomBtnCachedWidths[i] = Mathf.Max(98f * s, _bottomBtnTexts[i].preferredWidth + 16f * s);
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

            float leftEdge = -barW * 0.5f;
            float statsW = rx - leftEdge - 10f * s;
            if (statsW > 180f * s)
            {
                if (!_bottomStatsText.gameObject.activeSelf) _bottomStatsText.gameObject.SetActive(true);
                SetFontSizeIfChanged(_bottomStatsText, btnFont);
                SetTextIfChanged(_bottomStatsText, $"<color=#b8b2a4>[{p.Tracker.CurrentActLabel}] 未拾取：核心 {p.Tracker.RemCore} · 遗物 {p.Tracker.RemRelic} · 跳蚤 {p.Tracker.RemFlea} · 念珠 {p.Tracker.RemRosary} · 碎片 {p.Tracker.RemShards}</color>");
                SetRectIfChanged(_bottomStatsText.rectTransform, new Vector2(leftEdge + statsW * 0.5f, 0f), new Vector2(statsW, bh));
            }
            else if (_bottomStatsText.gameObject.activeSelf)
            {
                _bottomStatsText.gameObject.SetActive(false);
            }

            return consumedClick;
        }
    }
}
