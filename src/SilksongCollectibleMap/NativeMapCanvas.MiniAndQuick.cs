using System;
using System.Collections.Generic;
using Coffee.UISoftMask;
using UnityEngine;
using UnityEngine.UI;

namespace SilksongCollectibleMap
{
    public sealed partial class NativeMapCanvas
    {
        private void BuildQuickMapCanvas()
        {
            _quickCanvas = CreateWorldCanvas("QuickMapCanvas", "HUD", 15, out _quickGroup);
            _quickViewport = CreateViewportWidget(
                _quickCanvas.transform,
                "QuickViewport",
                withLabelsAndCrosshair: false,
                withConnectors: false,
                withWaypointArrow: true,
                SoftMask.DownSamplingRate.x2);
        }

        private void BuildMinimapCanvas()
        {
            _miniCanvas = CreateWorldCanvas("MinimapCanvas", "HUD", 25, out _miniGroup);

            var frameGo = CreateUiChild(_miniCanvas.transform, "MiniFrame");
            _miniFrameRect = frameGo.GetComponent<RectTransform>();
            _miniBg = frameGo.AddComponent<Image>();
            _miniBg.color = new Color(0.03f, 0.04f, 0.06f, 0.48f);
            _miniBg.raycastTarget = false;

            _miniViewport = CreateViewportWidget(
                frameGo.transform,
                "MiniViewport",
                withLabelsAndCrosshair: false,
                withConnectors: false,
                withWaypointArrow: true,
                SoftMask.DownSamplingRate.x2);
            _miniViewport.ViewportRect.anchoredPosition = Vector2.zero;

            var capGo = CreateUiChild(frameGo.transform, "CaptionBg");
            _miniCaptionBgRect = capGo.GetComponent<RectTransform>();
            _miniCaptionBg = capGo.AddComponent<Image>();
            _miniCaptionBg.color = new Color(0.03f, 0.04f, 0.06f, 0.64f);
            _miniCaptionBg.raycastTarget = false;

            var capTxtGo = CreateUiChild(capGo.transform, "CaptionText");
            StretchFull(capTxtGo.GetComponent<RectTransform>());
            _miniCaptionText = CreateText(capTxtGo, 11, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.92f, 0.90f, 0.86f, 0.95f), richText: false);

            _miniBorder = CreateOutlineBox(_miniFrameRect, "MiniBorder");
            _miniCornerBrackets = CreateCornerBracketBox(_miniFrameRect, "MiniCornerBrackets");
            _miniCornerBrackets.Root.SetActive(false);
        }

        public void RenderQuickMap(
            Camera hudCam,
            float hudPpu,
            float uiScale,
            Rect hud16x9RectGui,
            TerrainAssetStore assets,
            GameStateTracker tracker,
            float fallbackCamX,
            float fallbackCamY,
            float quickZoom,
            float quickOpacity,
            bool showPinColorRings,
            bool highlightUnexploredExits,
            bool showBreadcrumbTrail,
            List<TrailPoint> trail,
            bool hasWaypoint,
            float wpMx,
            float wpMy)
        {
            if (hudCam == null || assets == null || !assets.IsLoaded || tracker == null)
            {
                if (_quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(false);
                return;
            }

            if (_fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(false);
            if (_miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(false);
            if (!_quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(true);
            HideFullOverlayElements();

            SyncCanvasToHudCamera(_quickCanvas, hudCam, 4.0f, hudPpu);
            if (Mathf.Abs(_quickGroup.alpha - 1f) > 0.004f) _quickGroup.alpha = 1f;

            float s = uiScale;
            float sidePad = Mathf.Round(90f * s);
            float topPad = Mathf.Round(94f * s);
            float botPad = Mathf.Round(56f * s);
            float vpW = Mathf.Max(64f, hud16x9RectGui.width - sidePad * 2f);
            float vpH = Mathf.Max(64f, hud16x9RectGui.height - topPad - botPad);

            Rect hudPr = hudCam.pixelRect;
            float hudCenterGuiX = hudPr.x + hudPr.width * 0.5f;
            float hudCenterGuiY = (Screen.height - hudPr.yMax) + hudPr.height * 0.5f;
            float vpGuiCx = hud16x9RectGui.x + hud16x9RectGui.width * 0.5f;
            float vpGuiCy = hud16x9RectGui.y + topPad + vpH * 0.5f;

            SetRectIfChanged(_quickViewport.ViewportRect, new Vector2(vpGuiCx - hudCenterGuiX, hudCenterGuiY - vpGuiCy), new Vector2(vpW, vpH));

            float cx = fallbackCamX, cy = fallbackCamY;
            if (tracker.TryGetHeroMapPos(out float hx, out float hy, out _))
            {
                cx = hx;
                cy = hy;
            }
            float qZoom = quickZoom * s;

            bool moved = UpdateTerrainTiles(_quickViewport, assets, cx, cy, qZoom, quickOpacity);
            UpdateBreadcrumbTrail(_quickViewport, trail, showBreadcrumbTrail, cx, cy, qZoom, 6.5f * s, quickOpacity);
            UpdateUnexploredExits(_quickViewport, tracker, highlightUnexploredExits, cx, cy, qZoom, 11f * s, quickOpacity, animatePulse: true);

            if (moved || _quickViewport.LastPinsVersion != tracker.PinsVersion)
            {
                _quickViewport.LastPinsVersion = tracker.PinsVersion;
                float sz = 22f * s;
                float cullX = vpW * 0.5f + 24f * s;
                float cullY = vpH * 0.5f + 24f * s;
                Color pinTint = new Color(1f, 1f, 1f, 0.90f);
                Color colTint = new Color(0.85f, 0.88f, 0.86f, 0.45f);
                var pins = tracker.VisiblePins;
                int used = 0;
                for (int i = 0; i < pins.Count; i++)
                {
                    var p = pins[i];
                    float vx = (p.Mx - cx) * qZoom;
                    float vy = (cy - p.My) * qZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;
                    var slot = AcquirePinSlot(_quickViewport, used++);
                    float itemSz = p.IsQuest ? sz * 1.28f : sz;
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(itemSz, itemSz));
                    if (slot.Halo.gameObject.activeSelf) slot.Halo.gameObject.SetActive(false);

                    bool showRing = showPinColorRings && !p.IsCollected && !p.IsQuest && !p.IsPoi && !p.IsPlayerMarker;
                    if (slot.Ring.gameObject.activeSelf != showRing) slot.Ring.gameObject.SetActive(showRing);
                    if (showRing)
                    {
                        SetRectIfChanged(slot.Ring.rectTransform, Vector2.zero, new Vector2(sz * 1.28f, sz * 1.28f));
                        SetColorIfChanged(slot.Ring, GetCategoryRingColor(p.Cat, p.IsBench));
                    }

                    if (slot.Icon.sprite != p.Sprite) slot.Icon.sprite = p.Sprite;
                    SetColorIfChanged(slot.Icon, p.IsCollected ? colTint : pinTint);

                    if (slot.CheckBadge.gameObject.activeSelf != p.IsCollected) slot.CheckBadge.gameObject.SetActive(p.IsCollected);
                    if (p.IsCollected)
                    {
                        float bsz = sz * 0.48f;
                        SetRectIfChanged(slot.CheckBadge.rectTransform, new Vector2(sz * 0.30f, -sz * 0.30f), new Vector2(bsz, bsz));
                    }
                }
                HideUnusedPins(_quickViewport, used);
            }

            UpdateWaypointMarker(_quickViewport, hasWaypoint, wpMx, wpMy, cx, cy, qZoom, 16f * s, 0.95f, clampEdgeArrow: true, animatePulse: true);
            UpdateHeroAndCocoon(_quickViewport, tracker, cx, cy, qZoom, 18f * s, 0.95f, pulseHornet: false);
        }

        public void RenderMinimap(in MinimapRenderParams p)
        {
            if (p.HudCam == null || p.Assets == null || !p.Assets.IsLoaded || p.Tracker == null)
            {
                if (_miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(false);
                return;
            }

            if (_fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(false);
            if (_quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(false);
            if (!_miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(true);
            HideFullOverlayElements();

            SyncCanvasToHudCamera(_miniCanvas, p.HudCam, -1.0f, p.HudPpu);
            if (Mathf.Abs(_miniGroup.alpha - 1f) > 0.004f) _miniGroup.alpha = 1f;

            // Apply SoftMask quality mode on change (always keep SoftMask active so void stays transparent & fog stays accurate!)
            if (_lastMiniMaskQuality != p.MaskQuality)
            {
                _lastMiniMaskQuality = p.MaskQuality;
                if (p.MaskQuality == MinimapMaskQuality.Fast)
                    ApplySoftMaskMode(_miniViewport, enableSoftMask: true, SoftMask.DownSamplingRate.x4);
                else if (p.MaskQuality == MinimapMaskQuality.Crisp)
                    ApplySoftMaskMode(_miniViewport, enableSoftMask: true, SoftMask.DownSamplingRate.None);
                else
                    ApplySoftMaskMode(_miniViewport, enableSoftMask: true, SoftMask.DownSamplingRate.x2);
            }

            float s = p.UiScale;
            float w = Mathf.Round(p.CfgWidth * s);
            float h = Mathf.Round(p.CfgHeight * s);
            float mx = Mathf.Round(p.CfgMarginX * s);
            float my = Mathf.Round(p.CfgMarginY * s);
            if (p.Anchor == MinimapAnchor.TopLeft)
            {
                // Automatically clear Silksong's top-left Health & Silk Spool HUD
                my += Mathf.Round(96f * s);
            }
            Rect pr = p.HudCam.pixelRect;

            float posX = (p.Anchor == MinimapAnchor.TopLeft || p.Anchor == MinimapAnchor.BottomLeft)
                ? (-pr.width * 0.5f + mx + w * 0.5f)
                : (pr.width * 0.5f - mx - w * 0.5f);
            float posY = (p.Anchor == MinimapAnchor.BottomLeft || p.Anchor == MinimapAnchor.BottomRight)
                ? (-pr.height * 0.5f + my + h * 0.5f)
                : (pr.height * 0.5f - my - h * 0.5f);

            SetRectIfChanged(_miniFrameRect, new Vector2(posX, posY), new Vector2(w, h));
            SetRectIfChanged(_miniViewport.ViewportRect, Vector2.zero, new Vector2(w, h));

            // Frame style: ClassicBorder / CornerBrackets / Frameless
            bool isFrameless = p.FrameStyle == MinimapFrameStyle.Frameless;
            bool isBrackets = p.FrameStyle == MinimapFrameStyle.CornerBrackets;
            bool isClassic = p.FrameStyle == MinimapFrameStyle.ClassicBorder;

            SetColorIfChanged(_miniBg, new Color(0.03f, 0.04f, 0.06f, (isFrameless ? 0.16f : 0.48f) * p.CfgOpacity));

            if (_miniBorder.Root.activeSelf != isClassic) _miniBorder.Root.SetActive(isClassic);
            if (isClassic)
                _miniBorder.SetStyle(1f * s, new Color(0.88f, 0.85f, 0.78f, 0.45f * p.CfgOpacity));

            if (_miniCornerBrackets.Root.activeSelf != isBrackets) _miniCornerBrackets.Root.SetActive(isBrackets);
            if (isBrackets)
                _miniCornerBrackets.SetStyle(18f * s, 2f * s, new Color(0.95f, 0.90f, 0.74f, 0.82f * p.CfgOpacity));

            float mZoom = p.CfgZoom * s;
            bool moved = UpdateTerrainTiles(_miniViewport, p.Assets, p.MiniCamX, p.MiniCamY, mZoom, p.CfgOpacity);

            UpdateBreadcrumbTrail(_miniViewport, p.BreadcrumbTrail, p.ShowBreadcrumbTrail, p.MiniCamX, p.MiniCamY, mZoom, 4.8f * s, p.CfgOpacity);
            UpdateUnexploredExits(_miniViewport, p.Tracker, p.HighlightUnexploredExits, p.MiniCamX, p.MiniCamY, mZoom, 8.5f * s, p.CfgOpacity, animatePulse: false);

            if (!p.ShowPins)
            {
                HideUnusedPins(_miniViewport, 0);
            }
            else if (moved || _miniViewport.LastPinsVersion != p.Tracker.PinsVersion)
            {
                _miniViewport.LastPinsVersion = p.Tracker.PinsVersion;
                float pinSz = Mathf.Clamp(13f + p.CfgZoom * 1.5f, 12f, 20f) * s;
                float cullX = w * 0.5f + 14f * s;
                float cullY = h * 0.5f + 14f * s;
                Color tint = new Color(1f, 1f, 1f, p.CfgOpacity);
                Color colTint = new Color(0.82f, 0.85f, 0.84f, 0.40f * p.CfgOpacity);
                var pins = p.Tracker.VisiblePins;
                int used = 0;
                for (int i = 0; i < pins.Count; i++)
                {
                    var pin = pins[i];
                    float vx = (pin.Mx - p.MiniCamX) * mZoom;
                    float vy = (p.MiniCamY - pin.My) * mZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;
                    var slot = AcquirePinSlot(_miniViewport, used++);
                    float itemSz = pin.IsQuest ? pinSz * 1.28f : pinSz;
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(itemSz, itemSz));
                    if (slot.Halo.gameObject.activeSelf) slot.Halo.gameObject.SetActive(false);

                    bool showRing = p.ShowPinColorRings && !pin.IsCollected && !pin.IsQuest && !pin.IsPoi && !pin.IsPlayerMarker;
                    if (slot.Ring.gameObject.activeSelf != showRing) slot.Ring.gameObject.SetActive(showRing);
                    if (showRing)
                    {
                        SetRectIfChanged(slot.Ring.rectTransform, Vector2.zero, new Vector2(pinSz * 1.28f, pinSz * 1.28f));
                        Color rc = GetCategoryRingColor(pin.Cat, pin.IsBench);
                        SetColorIfChanged(slot.Ring, new Color(rc.r, rc.g, rc.b, rc.a * p.CfgOpacity));
                    }

                    if (slot.Icon.sprite != pin.Sprite) slot.Icon.sprite = pin.Sprite;
                    SetColorIfChanged(slot.Icon, pin.IsCollected ? colTint : tint);

                    if (slot.CheckBadge.gameObject.activeSelf != pin.IsCollected) slot.CheckBadge.gameObject.SetActive(pin.IsCollected);
                    if (pin.IsCollected)
                    {
                        float bsz = pinSz * 0.48f;
                        SetRectIfChanged(slot.CheckBadge.rectTransform, new Vector2(pinSz * 0.30f, -pinSz * 0.30f), new Vector2(bsz, bsz));
                    }
                }
                HideUnusedPins(_miniViewport, used);
            }

            UpdateWaypointMarker(_miniViewport, p.HasWaypoint, p.WaypointMx, p.WaypointMy, p.MiniCamX, p.MiniCamY, mZoom, 13f * s, p.CfgOpacity, clampEdgeArrow: true, animatePulse: false);
            UpdateHeroAndCocoon(_miniViewport, p.Tracker, p.MiniCamX, p.MiniCamY, mZoom, 14f * s, p.CfgOpacity, pulseHornet: false);

            if (p.Tracker.TryGetHeroMapPos(out _, out _, out var curRoom) && curRoom != null)
            {
                float capH = Mathf.Round(20f * s);
                if (!_miniCaptionBgRect.gameObject.activeSelf) _miniCaptionBgRect.gameObject.SetActive(true);
                SetRectIfChanged(_miniCaptionBgRect, new Vector2(0f, -h * 0.5f + capH * 0.5f), new Vector2(w, capH));
                SetColorIfChanged(_miniCaptionBg, new Color(0.03f, 0.04f, 0.06f, (isFrameless ? 0.46f : 0.64f) * p.CfgOpacity));

                int capFont = Mathf.Max(9, Mathf.RoundToInt(11f * s));
                if (_lastMiniCaptionFontSize != capFont)
                {
                    _lastMiniCaptionFontSize = capFont;
                    _miniCaptionText.fontSize = capFont;
                }

                string caption = MapLocale.RoomDisplayName(p.IsChineseUi, curRoom, p.ShowTechnicalSceneIds);
                if (p.ShowRoomProgress && curRoom.Id >= 0 && curRoom.Id < p.Tracker.RoomRemainingCount.Length)
                {
                    int rem = p.Tracker.RoomRemainingCount[curRoom.Id];
                    caption += rem > 0 ? $" · {rem}" : " · ✓";
                }
                if (p.HasWaypoint)
                {
                    float dist = Mathf.Sqrt((p.WaypointMx - p.MiniCamX) * (p.WaypointMx - p.MiniCamX) + (p.WaypointMy - p.MiniCamY) * (p.WaypointMy - p.MiniCamY));
                    caption += $" · ★{dist:F0}";
                }

                if (!string.Equals(_lastMiniCaptionText, caption, StringComparison.Ordinal))
                {
                    _lastMiniCaptionText = caption;
                    _miniCaptionText.text = caption;
                }
            }
            else if (_miniCaptionBgRect.gameObject.activeSelf)
            {
                _miniCaptionBgRect.gameObject.SetActive(false);
                _lastMiniCaptionText = null;
            }
        }

        public void RenderVanillaReturnAndToast(
            Camera hudCam,
            float hudPpu,
            float uiScale,
            bool isChineseUi,
            bool showReturnBtn,
            Action onReturnReal,
            string toastMsg,
            float arrivalFlashAlpha = 0f,
            float rebuildProgress01 = -1f)
        {
            bool showFlash = arrivalFlashAlpha > 0.01f;
            bool needOverlay = showReturnBtn || !string.IsNullOrEmpty(toastMsg) || showFlash;
            if (!needOverlay)
            {
                if (_backBtnGo.activeSelf) _backBtnGo.SetActive(false);
                if (_toastGo.activeSelf) _toastGo.SetActive(false);
                if (_arrivalFlashImg.gameObject.activeSelf) _arrivalFlashImg.gameObject.SetActive(false);
                if (!_fullCanvas.gameObject.activeSelf && _overlayCanvas.gameObject.activeSelf)
                    _overlayCanvas.gameObject.SetActive(false);
                return;
            }

            if (hudCam == null) return;
            if (!_overlayCanvas.gameObject.activeSelf) _overlayCanvas.gameObject.SetActive(true);
            if (!_fullCanvas.gameObject.activeSelf)
            {
                SyncCanvasToHudCamera(_overlayCanvas, hudCam, -28.5f, hudPpu);
                if (Mathf.Abs(_overlayGroup.alpha - 1f) > 0.004f)
                    _overlayGroup.alpha = 1f;
            }

            float s = uiScale;
            Rect pr = hudCam.pixelRect;

            if (showReturnBtn)
            {
                if (!_backBtnGo.activeSelf) _backBtnGo.SetActive(true);
                float bw = Mathf.Round(168f * s), bh = Mathf.Round(32f * s);
                SetRectIfChanged(_backBtnRect, new Vector2(pr.width * 0.5f - bw * 0.5f - 18f * s, -pr.height * 0.5f + bh * 0.5f + 12f * s), new Vector2(bw, bh));
                SetFontSizeIfChanged(_backBtnText, Mathf.Max(10, Mathf.RoundToInt(13f * s)));
                SetTextIfChanged(_backBtnText, MapLocale.T(isChineseUi, "Real Terrain [M/Y]", "切回真实地形 [M/Y]"));
                bool hover = RectTransformUtility.RectangleContainsScreenPoint(_backBtnRect, Input.mousePosition, hudCam);
                SetColorIfChanged(_backBtnText, hover ? new Color(1f, 0.92f, 0.55f, 1f) : new Color(0.95f, 0.92f, 0.84f, 1f));
                if (hover && Input.GetMouseButtonDown(0)) onReturnReal?.Invoke();
            }
            else if (_backBtnGo.activeSelf)
            {
                _backBtnGo.SetActive(false);
            }

            if (!string.IsNullOrEmpty(toastMsg))
            {
                if (!_toastGo.activeSelf) _toastGo.SetActive(true);
                bool hasProgress = rebuildProgress01 >= 0f;
                float tw = Mathf.Min((hasProgress ? 620f : 580f) * s, pr.width - 40f * s);
                float th = Mathf.Round((hasProgress ? 40f : 34f) * s);
                SetRectIfChanged(_toastRect, new Vector2(0f, pr.height * 0.5f - th * 0.5f - 16f * s), new Vector2(tw, th));
                _toastBorder.SetStyle(1.2f * s, new Color(1f, 0.82f, 0.30f, 0.82f));
                SetFontSizeIfChanged(_toastText, Mathf.Max(11, Mathf.RoundToInt(14f * s)));
                SetTextIfChanged(_toastText, toastMsg);

                if (_toastProgressFill != null)
                {
                    if (_toastProgressFill.gameObject.activeSelf != hasProgress) _toastProgressFill.gameObject.SetActive(hasProgress);
                    if (hasProgress)
                    {
                        float frac = Mathf.Clamp01(rebuildProgress01);
                        float barH = Mathf.Max(3f, Mathf.Round(4f * s));
                        _toastProgressFill.rectTransform.sizeDelta = new Vector2(tw * frac, barH);
                    }
                }
            }
            else if (_toastGo.activeSelf)
            {
                _toastGo.SetActive(false);
            }

            if (showFlash)
            {
                if (!_arrivalFlashImg.gameObject.activeSelf) _arrivalFlashImg.gameObject.SetActive(true);
                float eased = arrivalFlashAlpha * arrivalFlashAlpha;
                SetColorIfChanged(_arrivalFlashImg, new Color(1.00f, 0.94f, 0.72f, eased));
            }
            else if (_arrivalFlashImg.gameObject.activeSelf)
            {
                _arrivalFlashImg.gameObject.SetActive(false);
            }
        }
    }
}
