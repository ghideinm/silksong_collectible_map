using System;
using Coffee.UISoftMask;
using UnityEngine;
using UnityEngine.UI;

namespace SilksongCollectibleMap
{
    internal readonly struct HoverCardLayout
    {
        public float Pad { get; }
        public float MediaHeight { get; }
        public float HeaderHeight { get; }
        public float CardHeight { get; }
        public float TopY { get; }
        public float BottomY { get; }
        public float SubtitleCenterY { get; }
        public float SubtitleHeight { get; }
        public float SubtitleTopY => SubtitleCenterY + SubtitleHeight * 0.5f;
        public float SubtitleBottomY => SubtitleCenterY - SubtitleHeight * 0.5f;
        public float HintGap { get; }
        public float HintCenterY { get; }
        public float HintHeight { get; }
        public float HintTopY => HintCenterY + HintHeight * 0.5f;
        public bool TruncateSubtitle { get; }

        public HoverCardLayout(
            float pad,
            float mediaHeight,
            float headerHeight,
            float cardHeight,
            float topY,
            float bottomY,
            float subtitleCenterY,
            float subtitleHeight,
            float hintGap,
            float hintCenterY,
            float hintHeight,
            bool truncateSubtitle)
        {
            Pad = pad;
            MediaHeight = mediaHeight;
            HeaderHeight = headerHeight;
            CardHeight = cardHeight;
            TopY = topY;
            BottomY = bottomY;
            SubtitleCenterY = subtitleCenterY;
            SubtitleHeight = subtitleHeight;
            HintGap = hintGap;
            HintCenterY = hintCenterY;
            HintHeight = hintHeight;
            TruncateSubtitle = truncateSubtitle;
        }
    }

    public sealed partial class NativeMapCanvas
    {
        private string _cachedHoverSubText;
        private int _cachedHoverSubFontSize = -1;
        private float _cachedHoverSubWidth = -1f;
        private Font _cachedHoverSubFont;
        private float _cachedHoverSubHeight;

        internal static HoverCardLayout ComputeHoverCardVerticalLayout(
            bool fullCard,
            bool showSceneLine,
            bool showHint,
            float uiScale,
            float viewportHeight,
            float measuredSubtitleHeight)
        {
            float s = (!float.IsNaN(uiScale) && !float.IsInfinity(uiScale) && uiScale > 0f) ? uiScale : 1f;
            float vpH = (!float.IsNaN(viewportHeight) && !float.IsInfinity(viewportHeight) && viewportHeight > 0f) ? viewportHeight : 0f;
            float measuredSub = (!float.IsNaN(measuredSubtitleHeight) && !float.IsInfinity(measuredSubtitleHeight) && measuredSubtitleHeight > 0f)
                ? measuredSubtitleHeight
                : 0f;

            float pad = MathF.Round(10f * s);
            float mediaH = fullCard ? MathF.Round(99f * s) : 0f;
            float headerH = showSceneLine ? (40f * s) : (32f * s);
            float minSubH = 28f * s;
            float desiredSubH = MathF.Max(minSubH, measuredSub);
            float hintGap = 6f * s;
            float hintH = 22f * s;
            float hintReservedH = showHint ? (hintGap + hintH) : 0f;

            float unclampedContentH = MathF.Max(mediaH, headerH + desiredSubH + hintReservedH);
            float unclampedCardH = unclampedContentH + pad * 2f;

            float minStructuralCardH = headerH + hintReservedH + pad * 2f;
            float maxCardH = MathF.Max(minStructuralCardH, vpH - pad * 2f);
            float cardH = MathF.Min(unclampedCardH, maxCardH);

            float topY = cardH * 0.5f - pad;
            float botY = -cardH * 0.5f + pad;
            float hintCenterY = botY + hintH * 0.5f;
            float hintTop = hintCenterY + hintH * 0.5f;
            float subTop = topY - headerH;
            float maxSubBottom = showHint ? (hintTop + hintGap) : botY;
            float availableSubH = MathF.Max(0f, subTop - maxSubBottom);

            // Guard against 1-ULP IEEE-754 drift so SubtitleBottomY >= maxSubBottom holds strictly
            for (int i = 0; i < 8 && availableSubH > 0f && (subTop - availableSubH * 0.5f) - availableSubH * 0.5f < maxSubBottom; i++)
            {
                availableSubH = MathF.Max(0f, availableSubH - MathF.Max(1e-4f, availableSubH * 1e-6f));
            }

            bool truncateSub = desiredSubH > availableSubH + 0.01f;
            float subH = MathF.Min(desiredSubH, availableSubH);
            float subCenterY = subTop - subH * 0.5f;

            return new HoverCardLayout(
                pad,
                mediaH,
                headerH,
                cardH,
                topY,
                botY,
                subCenterY,
                subH,
                hintGap,
                hintCenterY,
                hintH,
                truncateSub);
        }

        private float MeasureHoverSubtitleHeight(string subText, int fontSize, float rightW)
        {
            if (string.IsNullOrEmpty(subText) || _hoverSubText == null || rightW <= 0f)
                return 0f;

            Font currentFont = _hoverSubText.font;
            if (_cachedHoverSubFontSize == fontSize
                && Mathf.Abs(_cachedHoverSubWidth - rightW) < 0.05f
                && ReferenceEquals(_cachedHoverSubFont, currentFont)
                && string.Equals(_cachedHoverSubText, subText, StringComparison.Ordinal))
            {
                return _cachedHoverSubHeight;
            }

            TextGenerationSettings settings = _hoverSubText.GetGenerationSettings(new Vector2(rightW, 0f));
            settings.horizontalOverflow = HorizontalWrapMode.Wrap;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            float ppu = Mathf.Max(1f, _hoverSubText.pixelsPerUnit);
            float measured = _hoverSubText.cachedTextGeneratorForLayout != null
                ? _hoverSubText.cachedTextGeneratorForLayout.GetPreferredHeight(subText, settings) / ppu
                : 0f;
            if (float.IsNaN(measured) || float.IsInfinity(measured) || measured < 0f)
                measured = 0f;

            _cachedHoverSubText = subText;
            _cachedHoverSubFontSize = fontSize;
            _cachedHoverSubWidth = rightW;
            _cachedHoverSubFont = currentFont;
            _cachedHoverSubHeight = measured;
            return measured;
        }

        private void BuildFullMapCanvases()
        {
            _fullCanvas = CreateWorldCanvas("FullMapCanvas", "Inventory", 50, out _fullGroup);
            _fullViewport = CreateViewportWidget(
                _fullCanvas.transform,
                "FullViewport",
                withLabelsAndCrosshair: true,
                withConnectors: true,
                withWaypointArrow: true,
                SoftMask.DownSamplingRate.None);

            _overlayCanvas = CreateWorldCanvas("OverlayCanvas", "Inventory", 150, out _overlayGroup);

            var roomGo = CreateUiChild(_overlayCanvas.transform, "HoveredRoomTag");
            _hoveredRoomRect = roomGo.GetComponent<RectTransform>();
            _hoveredRoomText = CreateText(roomGo, 13, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.90f, 0.88f, 0.84f, 0.94f), richText: false);
            AddShadow(roomGo);

            BuildHoverCard(_overlayCanvas.transform);

            // Radial mist-parting charge ring around cursor / reticle (Hold Confirm to cycle fog mode)
            _fogChargeGo = CreateUiChild(_overlayCanvas.transform, "FogHoldCharge");
            _fogChargeRect = _fogChargeGo.GetComponent<RectTransform>();
            _fogChargeBackdrop = CreateSpriteImage(_fogChargeGo.transform, "Backdrop");
            SafeSetSprite(_fogChargeBackdrop, _glowDiscSprite, "FogChargeBackdrop");
            _fogChargeRing = CreateSpriteImage(_fogChargeGo.transform, "RadialRing");
            SafeSetSprite(_fogChargeRing, _ringSprite, "FogChargeRing");
            _fogChargeRing.type = Image.Type.Filled;
            _fogChargeRing.fillMethod = Image.FillMethod.Radial360;
            _fogChargeRing.fillOrigin = (int)Image.Origin360.Top;
            _fogChargeRing.fillClockwise = true;
            _fogChargeRing.fillAmount = 0f;
            _fogChargeGo.SetActive(false);

            _fogPulseRing = CreateSpriteImage(_overlayCanvas.transform, "FogCyclePulse");
            SafeSetSprite(_fogPulseRing, _ringSprite, "FogCyclePulse");
            _fogPulseRing.gameObject.SetActive(false);

            // Clipped silver-silk radial wave & mist vignette overlay for bidirectional layer-switch transitions (#25 Tier A)
            _layerTransitionGo = CreateUiChild(_overlayCanvas.transform, "LayerSilkTransition");
            _layerTransitionRect = _layerTransitionGo.GetComponent<RectTransform>();
            _layerTransitionGo.AddComponent<RectMask2D>();
            var veilGo = CreateUiChild(_layerTransitionGo.transform, "MistVeil");
            StretchFull(veilGo.GetComponent<RectTransform>());
            _layerMistVeil = veilGo.AddComponent<Image>();
            SafeSetSprite(_layerMistVeil, _vignetteFlashSprite, "LayerMistVeil");
            _layerMistVeil.raycastTarget = false;
            _layerWaveGlow = CreateSpriteImage(_layerTransitionGo.transform, "SilkWaveGlow");
            SafeSetSprite(_layerWaveGlow, _glowDiscSprite, "LayerWaveGlow");
            _layerWaveRing = CreateSpriteImage(_layerTransitionGo.transform, "SilkWaveRing");
            SafeSetSprite(_layerWaveRing, _ringSprite, "LayerWaveRing");
            _layerTransitionGo.SetActive(false);

            // Toast notification banner (with bottom golden progress fill bar for cold-start cache rebuild)
            _toastGo = CreateUiChild(_overlayCanvas.transform, "Toast");
            _toastRect = _toastGo.GetComponent<RectTransform>();
            var toastBg = _toastGo.AddComponent<Image>();
            toastBg.color = new Color(0.05f, 0.07f, 0.12f, 0.94f);
            toastBg.raycastTarget = false;
            var progGo = CreateUiChild(_toastGo.transform, "ProgressFill");
            var progRt = progGo.GetComponent<RectTransform>();
            progRt.anchorMin = new Vector2(0f, 0f);
            progRt.anchorMax = new Vector2(0f, 0f);
            progRt.pivot = new Vector2(0f, 0f);
            progRt.anchoredPosition = Vector2.zero;
            _toastProgressFill = progGo.AddComponent<Image>();
            _toastProgressFill.color = new Color(1.00f, 0.84f, 0.34f, 0.88f);
            _toastProgressFill.raycastTarget = false;
            progGo.SetActive(false);
            _toastBorder = CreateOutlineBox(_toastRect, "Border");
            var toastTxtGo = CreateUiChild(_toastGo.transform, "Text");
            StretchFull(toastTxtGo.GetComponent<RectTransform>());
            _toastText = CreateText(toastTxtGo, 14, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.98f, 0.95f, 0.88f, 1f), richText: false);
            _toastGo.SetActive(false);

            // Soft golden-silk radial vignette flash on teleport arrival
            var flashGo = CreateUiChild(_overlayCanvas.transform, "ArrivalFlash");
            StretchFull(flashGo.GetComponent<RectTransform>());
            _arrivalFlashImg = flashGo.AddComponent<Image>();
            SafeSetSprite(_arrivalFlashImg, _vignetteFlashSprite, "ArrivalFlash");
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
            if (_fullViewport.CrossFadeBackdrop != null && _fullViewport.CrossFadeBackdrop.gameObject.activeSelf != p.ShowCrossFadeBackdrop)
                _fullViewport.CrossFadeBackdrop.gameObject.SetActive(p.ShowCrossFadeBackdrop);

            float fadeMult = Mathf.Clamp01(p.FadeMultiplier);
            float invFade = p.Interactive ? ReadNativeInventoryFadeAlpha(p.ActiveInvMgr) : 1f;
            float fadeAlpha = invFade * fadeMult;
            bool inSilkTransition = p.LayerTransitionProgress01 >= 0f && p.LayerTransitionProgress01 <= 1f;
            float overlayAlpha = inSilkTransition ? invFade : fadeAlpha;
            if (Mathf.Abs(_fullGroup.alpha - fadeAlpha) > 0.004f) _fullGroup.alpha = fadeAlpha;
            if (Mathf.Abs(_overlayGroup.alpha - overlayAlpha) > 0.004f) _overlayGroup.alpha = overlayAlpha;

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

            // 1b. Room Transition Connectors + Dynamic Barriers + Hornet Breadcrumb Trail + Unexplored Exits
            // While vanilla MapMarkerMenu is open (#23), temporarily hide trail & unexplored exits so only terrain + custom markers remain visible.
            UpdateRoomConnectors(_fullViewport, p.Tracker, p.ShowRoomConnectors, p.CamX, p.CamY, effZoom, s);
            UpdateDynamicBarriers(_fullViewport, p.Tracker, p.CamX, p.CamY, effZoom, s, 1f);
            UpdateBreadcrumbTrail(_fullViewport, p.BreadcrumbTrail, p.ShowBreadcrumbTrail && !p.MarkerMenuActive, p.CamX, p.CamY, effZoom, 7.5f * s, 1f);
            UpdateUnexploredExits(_fullViewport, p.Tracker, p.HighlightUnexploredExits && !p.MarkerMenuActive, p.CamX, p.CamY, effZoom, 12f * s, 1f, animatePulse: true);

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
                if (p.MarkerMenuActive && !pin.IsPlayerMarker) continue;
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
                bool eligibleForHover = !p.MarkerMenuActive || pin.IsPlayerMarker;
                if (eligibleForHover && dist < bestDist)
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
                SafeSetSprite(slot.Icon, pin.Sprite, "FullMapPin");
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

            // Check hover hit-testing against Death Cocoon (so player can inspect rosaries inside cocoon & warp if enabled!)
            bool hasCocoon = p.Tracker.TryGetCocoonTarget(p.IsChineseUi, p.ShowTechnicalSceneIds, out var cocoonPin);
            if (p.Interactive && !p.MarkerMenuActive && hasCocoon)
            {
                float cvx = (cocoonPin.Mx - p.CamX) * effZoom;
                float cvy = (p.CamY - cocoonPin.My) * effZoom;
                if (Mathf.Abs(cvx) <= cullXPin && Mathf.Abs(cvy) <= cullYPin)
                {
                    float cdist = Vector2.Distance(cursorVp, new Vector2(cvx, cvy));
                    if (cdist < bestDist)
                    {
                        bestDist = cdist;
                        cocoonPin.ScreenX = cvx;
                        cocoonPin.ScreenY = cvy;
                        result.HoveredPin = cocoonPin;
                        result.HasHoveredPin = true;
                    }
                }
            }

            // Check hover hit-testing against Unexplored Exit diamonds (cyan diamonds -> shows real-game exit preview!)
            if (p.Interactive && !p.MarkerMenuActive && p.HighlightUnexploredExits && p.Tracker.UnexploredExits.Count > 0)
            {
                var exits = p.Tracker.UnexploredExits;
                for (int i = 0; i < exits.Count; i++)
                {
                    var ex = exits[i];
                    float evx = (ex.Mx - p.CamX) * effZoom;
                    float evy = (p.CamY - ex.My) * effZoom;
                    if (Mathf.Abs(evx) > cullXPin || Mathf.Abs(evy) > cullYPin) continue;

                    float edist = Vector2.Distance(cursorVp, new Vector2(evx, evy));
                    if (edist < bestDist)
                    {
                        bestDist = edist;
                        result.HoveredPin = new MapPinTarget
                        {
                            IsExit = true,
                            Key = ex.PreviewKey,
                            RawScene = ex.RawScene,
                            SceneLower = ex.SceneLower,
                            EntryGate = ex.EntryGate,
                            Title = ex.IsDoor
                                ? MapLocale.T(p.IsChineseUi, "Unexplored Doorway", "未探索门洞")
                                : MapLocale.T(p.IsChineseUi, "Unexplored Exit", "未探索出口"),
                            Subtitle = $"→ {ex.TargetLabel}",
                            Cat = "exit",
                            Lx = ex.Lx,
                            Ly = ex.Ly,
                            Mx = ex.Mx,
                            My = ex.My,
                            SafeX = ex.SafeX,
                            SafeY = ex.SafeY,
                            Sprite = _diamondSprite,
                            Tint = new Color(0.32f, 0.90f, 1.0f, 1.0f),
                            ScreenX = evx,
                            ScreenY = evy,
                        };
                        result.HasHoveredPin = true;
                    }
                }
            }

            // Off-screen Edge Directional Arrows for Death Cocoon & Active Quest Pins (hidden during MapMarkerMenu, #23)
            int edgeUsed = 0;
            if (!p.MarkerMenuActive)
            {
                if (hasCocoon && p.Tracker.CocoonSprite != null)
                {
                    TryAddOffscreenEdgeIndicator(
                        _fullViewport,
                        ref edgeUsed,
                        cocoonPin.Mx,
                        cocoonPin.My,
                        p.Tracker.CocoonSprite,
                        new Color(0.95f, 0.97f, 1.00f, 0.95f),
                        p.CamX,
                        p.CamY,
                        effZoom,
                        s);
                }
                for (int i = 0; i < pins.Count; i++)
                {
                    if (!pins[i].IsQuest) continue;
                    TryAddOffscreenEdgeIndicator(
                        _fullViewport,
                        ref edgeUsed,
                        pins[i].Mx,
                        pins[i].My,
                        pins[i].Sprite,
                        new Color(1.00f, 0.88f, 0.42f, 0.95f),
                        p.CamX,
                        p.CamY,
                        effZoom,
                        s);
                }
            }
            HideUnusedEdgeIndicators(_fullViewport, edgeUsed);

            // Hover ring (hidden while vanilla MapMarkerMenu is active so only native diamond reticle shows)
            if (p.Interactive && !p.MarkerMenuActive && result.HasHoveredPin)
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
            UpdateWaypointMarker(_fullViewport, p.HasWaypoint && !p.MarkerMenuActive, p.WaypointMx, p.WaypointMy, p.CamX, p.CamY, effZoom, 18f * s, 1f, clampEdgeArrow: true, animatePulse: true);
            UpdateHeroAndCocoon(_fullViewport, p.Tracker, p.CamX, p.CamY, effZoom, 18f * s, 1f, pulseHornet: false, hideCocoon: p.MarkerMenuActive);

            bool showCross = p.Interactive && !p.UsingMouseCursor && !p.MarkerMenuActive;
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
            if (p.Interactive && p.ShowTechnicalSceneIds && result.HoveredRoom != null)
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

            // 6. Real-Render Hover Preview Card (Full / Compact / Off; hidden while vanilla MapMarkerMenu is open)
            if (p.Interactive && !p.MarkerMenuActive && result.HasHoveredPin && p.HoverMode != HoverPreviewMode.Off)
            {
                UpdateHoverCard(vpCanvasPos, vpW, vpH, s, result.HoveredPin, in p);
            }
            else if (_hoverCardGo.activeSelf)
            {
                _hoverCardGo.SetActive(false);
            }

            // 7. Radial circular mist-parting charge indicator (Hold Confirm to cycle fog mode, #21)
            Vector2 reticleCanvasPos = vpCanvasPos + cursorVp;
            bool showCharge = p.Interactive && !p.MarkerMenuActive && p.FogHoldProgress01 > 0.001f;
            if (_fogChargeGo.activeSelf != showCharge) _fogChargeGo.SetActive(showCharge);
            if (showCharge)
            {
                float t = Mathf.Clamp01(p.FogHoldProgress01);
                float ringSize = Mathf.Lerp(34f, 50f, t) * s;
                float bgSize = ringSize * 1.32f;
                SetRectIfChanged(_fogChargeRect, reticleCanvasPos, new Vector2(bgSize, bgSize));
                SetRectIfChanged(_fogChargeBackdrop.rectTransform, Vector2.zero, new Vector2(bgSize, bgSize));
                SetColorIfChanged(_fogChargeBackdrop, new Color(0.03f, 0.04f, 0.07f, Mathf.Lerp(0.32f, 0.68f, t)));
                SetRectIfChanged(_fogChargeRing.rectTransform, Vector2.zero, new Vector2(ringSize, ringSize));
                Color c = p.FogHoldColor;
                c.a = Mathf.Lerp(0.55f, 0.98f, t);
                SetColorIfChanged(_fogChargeRing, c);
                _fogChargeRing.fillAmount = t;
            }

            bool showPulse = p.Interactive && p.FogPulseAlpha > 0.005f;
            if (_fogPulseRing.gameObject.activeSelf != showPulse) _fogPulseRing.gameObject.SetActive(showPulse);
            if (showPulse)
            {
                float a = Mathf.Clamp01(p.FogPulseAlpha);
                float expand = Mathf.Lerp(96f, 44f, a) * s;
                SetRectIfChanged(_fogPulseRing.rectTransform, reticleCanvasPos, new Vector2(expand, expand));
                Color pc = p.FogHoldColor;
                pc.a = a * 0.85f;
                SetColorIfChanged(_fogPulseRing, pc);
            }

            // 8. Lightweight silver-silk radial wave & mist vignette during bidirectional layer transition (#25 Tier A)
            if (_layerTransitionGo != null)
            {
                if (_layerTransitionGo.activeSelf != inSilkTransition)
                    _layerTransitionGo.SetActive(inSilkTransition);
                if (inSilkTransition)
                {
                    float t = Mathf.Clamp01(p.LayerTransitionProgress01);
                    float eased = t * t * (3f - 2f * t);
                    float bell = Mathf.Sin(t * Mathf.PI);
                    float diag = Mathf.Sqrt(vpW * vpW + vpH * vpH);
                    float ringDiameter = p.LayerTransitionToReal
                        ? Mathf.Lerp(diag * 0.14f, diag * 1.48f, eased)
                        : Mathf.Lerp(diag * 1.38f, diag * 0.12f, eased);
                    float glowDiameter = ringDiameter * 1.18f;

                    SetRectIfChanged(_layerTransitionRect, vpCanvasPos, new Vector2(vpW, vpH));
                    SetColorIfChanged(_layerMistVeil, new Color(0.84f, 0.90f, 0.98f, 0.34f * bell));
                    SetRectIfChanged(_layerWaveGlow.rectTransform, Vector2.zero, new Vector2(glowDiameter, glowDiameter));
                    SetColorIfChanged(_layerWaveGlow, new Color(0.92f, 0.96f, 1.00f, 0.16f * bell));
                    SetRectIfChanged(_layerWaveRing.rectTransform, Vector2.zero, new Vector2(ringDiameter, ringDiameter));
                    SetColorIfChanged(_layerWaveRing, new Color(0.96f, 0.97f, 1.00f, 0.56f * bell));
                }
            }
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
            bool showSceneLine = p.ShowTechnicalSceneIds;
            bool canTp = pin.IsBench ? p.AllowBenchTp : p.AllowIconTp;
            string tpHint = "";
            if (canTp)
            {
                tpHint = pin.IsCollected
                    ? MapLocale.T(zh, "<color=#55e6a5>✓</color> <color=#ffd56a>Click / Confirm · Warp</color>", "<color=#55e6a5>✓</color> <color=#ffd56a>点击 / 确认 传送</color>")
                    : MapLocale.T(zh, "<color=#ffd56a>Click / Confirm · Warp</color>", "<color=#ffd56a>点击 / 确认 传送</color>");
            }
            else if (pin.IsCollected)
            {
                tpHint = MapLocale.T(zh, "<color=#55e6a5>✓ Collected</color>", "<color=#55e6a5>✓ 已拾取</color>");
            }
            bool showHint = !string.IsNullOrEmpty(tpHint);

            float rightW = Mathf.Round(fullCard ? 196f * s : 220f * s);
            int subFontSize = Mathf.Max(9, Mathf.RoundToInt(12f * s));
            string subText = (!pin.IsCollected && pin.TotalSubCount > 1)
                ? $"{pin.Subtitle} · {MapLocale.T(zh, $"Collected {pin.CollectedSubCount}/{pin.TotalSubCount}", $"已拾取 {pin.CollectedSubCount}/{pin.TotalSubCount}")}"
                : (pin.Subtitle ?? "");
            SetFontSizeIfChanged(_hoverSubText, subFontSize);
            SetTextIfChanged(_hoverSubText, subText);
            float measuredSubH = MeasureHoverSubtitleHeight(subText, subFontSize, rightW);

            HoverCardLayout layout = ComputeHoverCardVerticalLayout(
                fullCard,
                showSceneLine,
                showHint,
                s,
                vpH,
                measuredSubH);

            float pad = layout.Pad;
            float mediaW = fullCard ? Mathf.Round(176f * s) : 0f;
            float mediaH = layout.MediaHeight;
            float cardW = fullCard ? (pad + mediaW + pad + rightW + pad) : (pad + rightW + pad);
            float cardH = layout.CardHeight;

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
                : (pin.IsExit
                    ? new Color(0.32f, 0.90f, 1.0f, 0.88f)
                    : (canTp ? new Color(0.95f, 0.82f, 0.45f, 0.88f) : new Color(0.88f, 0.85f, 0.78f, 0.55f)));
            _hoverCardBorder.SetStyle(1.4f * s, borderCol);

            if (_hoverMediaBox.gameObject.activeSelf != fullCard)
                _hoverMediaBox.gameObject.SetActive(fullCard);

            if (fullCard)
            {
                float visibleMediaH = Mathf.Min(mediaH, Mathf.Max(0f, cardH - pad * 2f));
                SetRectIfChanged(_hoverMediaBox, new Vector2(-cardW * 0.5f + pad + mediaW * 0.5f, 0f), new Vector2(mediaW, visibleMediaH));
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
                    SafeSetSprite(_hoverArtworkImg, pin.Sprite, "HoverArtwork");
                    SetColorIfChanged(_hoverArtworkImg, pin.IsExit ? pin.Tint : Color.white);
                    float artSz = Mathf.Round(68f * s);
                    SetRectIfChanged(_hoverArtworkImg.rectTransform, Vector2.zero, new Vector2(artSz, artSz));
                }
            }

            float rightLeft = fullCard ? (-cardW * 0.5f + pad + mediaW + pad) : (-cardW * 0.5f + pad);
            float topY = layout.TopY;
            float iconSz = Mathf.Round(30f * s);

            SafeSetSprite(_hoverSmallIcon, pin.Sprite, "HoverSmallIcon");
            SetColorIfChanged(_hoverSmallIcon, pin.IsExit ? pin.Tint : Color.white);
            SetRectIfChanged(_hoverSmallIcon.rectTransform, new Vector2(rightLeft + iconSz * 0.5f, topY - iconSz * 0.5f), new Vector2(iconSz, iconSz));

            float txtX = rightLeft + iconSz + 6f * s;
            float txtW = rightW - iconSz - 6f * s;

            SetFontSizeIfChanged(_hoverTitleText, Mathf.Max(11, Mathf.RoundToInt(14f * s)));
            SetTextIfChanged(_hoverTitleText, pin.Title);
            SetRectIfChanged(_hoverTitleText.rectTransform, new Vector2(txtX + txtW * 0.5f, topY - 12f * s), new Vector2(txtW, 24f * s));

            if (_hoverSceneText.gameObject.activeSelf != showSceneLine) _hoverSceneText.gameObject.SetActive(showSceneLine);
            if (showSceneLine)
            {
                SetFontSizeIfChanged(_hoverSceneText, Mathf.Max(9, Mathf.RoundToInt(10f * s)));
                SetTextIfChanged(_hoverSceneText, $"{pin.RawScene} ({pin.Lx:F0}, {pin.Ly:F0})");
                SetRectIfChanged(_hoverSceneText.rectTransform, new Vector2(txtX + txtW * 0.5f, topY - 28f * s), new Vector2(txtW, 15f * s));
            }

            VerticalWrapMode targetSubOverflow = layout.TruncateSubtitle ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            if (_hoverSubText.verticalOverflow != targetSubOverflow)
                _hoverSubText.verticalOverflow = targetSubOverflow;
            SetRectIfChanged(_hoverSubText.rectTransform, new Vector2(rightLeft + rightW * 0.5f, layout.SubtitleCenterY), new Vector2(rightW, layout.SubtitleHeight));

            if (_hoverHintText.gameObject.activeSelf != showHint) _hoverHintText.gameObject.SetActive(showHint);
            if (showHint)
            {
                SetFontSizeIfChanged(_hoverHintText, Mathf.Max(9, Mathf.RoundToInt(12f * s)));
                SetTextIfChanged(_hoverHintText, tpHint);
                SetRectIfChanged(_hoverHintText.rectTransform, new Vector2(rightLeft + rightW * 0.5f, layout.HintCenterY), new Vector2(rightW, layout.HintHeight));
            }
        }
    }
}
