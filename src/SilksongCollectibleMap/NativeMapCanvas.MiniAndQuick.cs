using System;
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
            _quickViewport = CreateViewportWidget(_quickCanvas.transform, "QuickViewport", withLabelsAndCrosshair: false, SoftMask.DownSamplingRate.x2);
        }

        private void BuildMinimapCanvas()
        {
            _miniCanvas = CreateWorldCanvas("MinimapCanvas", "HUD", 25, out _miniGroup);

            var frameGo = CreateUiChild(_miniCanvas.transform, "MiniFrame");
            _miniFrameRect = frameGo.GetComponent<RectTransform>();
            _miniBg = frameGo.AddComponent<Image>();
            _miniBg.color = new Color(0.03f, 0.04f, 0.06f, 0.48f);
            _miniBg.raycastTarget = false;

            _miniViewport = CreateViewportWidget(frameGo.transform, "MiniViewport", withLabelsAndCrosshair: false, SoftMask.DownSamplingRate.x2);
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
        }

        public void RenderQuickMap(
            Camera hudCam,
            float hudPpu,
            float uiScale,
            Rect hud16x9RectGui,
            TerrainAssetStore assets,
            GameStateTracker tracker,
            float fallbackCamX,
            float fallbackCamY)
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
            float qZoom = 3.0f * s;

            bool moved = UpdateTerrainTiles(_quickViewport, assets, cx, cy, qZoom, 0.74f);
            if (moved || _quickViewport.LastPinsVersion != tracker.PinsVersion)
            {
                _quickViewport.LastPinsVersion = tracker.PinsVersion;
                float sz = 22f * s;
                float cullX = vpW * 0.5f + 24f * s;
                float cullY = vpH * 0.5f + 24f * s;
                Color pinTint = new Color(1f, 1f, 1f, 0.90f);
                var pins = tracker.VisiblePins;
                int used = 0;
                for (int i = 0; i < pins.Count; i++)
                {
                    var p = pins[i];
                    float vx = (p.Mx - cx) * qZoom;
                    float vy = (cy - p.My) * qZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;
                    var slot = AcquirePinSlot(_quickViewport, used++);
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(sz, sz));
                    if (slot.Halo.gameObject.activeSelf) slot.Halo.gameObject.SetActive(false);
                    if (slot.Icon.sprite != p.Sprite) slot.Icon.sprite = p.Sprite;
                    SetColorIfChanged(slot.Icon, pinTint);
                }
                HideUnusedPins(_quickViewport, used);
            }

            UpdateHeroAndCocoon(_quickViewport, tracker, cx, cy, qZoom, 26f * s, 0.95f, pulseHornet: true);
        }

        public void RenderMinimap(
            Camera hudCam,
            float hudPpu,
            float uiScale,
            TerrainAssetStore assets,
            GameStateTracker tracker,
            float miniCamX,
            float miniCamY,
            int cfgWidth,
            int cfgHeight,
            int cfgMarginX,
            int cfgMarginY,
            float cfgZoom,
            float cfgOpacity)
        {
            if (hudCam == null || assets == null || !assets.IsLoaded || tracker == null)
            {
                if (_miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(false);
                return;
            }

            if (_fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(false);
            if (_quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(false);
            if (!_miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(true);
            HideFullOverlayElements();

            SyncCanvasToHudCamera(_miniCanvas, hudCam, -1.0f, hudPpu);
            if (Mathf.Abs(_miniGroup.alpha - 1f) > 0.004f) _miniGroup.alpha = 1f;

            float s = uiScale;
            float w = Mathf.Round(cfgWidth * s);
            float h = Mathf.Round(cfgHeight * s);
            float mx = Mathf.Round(cfgMarginX * s);
            float my = Mathf.Round(cfgMarginY * s);
            Rect pr = hudCam.pixelRect;

            SetRectIfChanged(_miniFrameRect, new Vector2(pr.width * 0.5f - mx - w * 0.5f, pr.height * 0.5f - my - h * 0.5f), new Vector2(w, h));
            SetRectIfChanged(_miniViewport.ViewportRect, Vector2.zero, new Vector2(w, h));

            SetColorIfChanged(_miniBg, new Color(0.03f, 0.04f, 0.06f, 0.48f * cfgOpacity));
            _miniBorder.SetStyle(1f * s, new Color(0.88f, 0.85f, 0.78f, 0.45f * cfgOpacity));

            float mZoom = cfgZoom * s;
            bool moved = UpdateTerrainTiles(_miniViewport, assets, miniCamX, miniCamY, mZoom, cfgOpacity);
            if (moved || _miniViewport.LastPinsVersion != tracker.PinsVersion)
            {
                _miniViewport.LastPinsVersion = tracker.PinsVersion;
                float pinSz = Mathf.Clamp(13f + cfgZoom * 1.5f, 12f, 20f) * s;
                float cullX = w * 0.5f + 14f * s;
                float cullY = h * 0.5f + 14f * s;
                Color tint = new Color(1f, 1f, 1f, cfgOpacity);
                var pins = tracker.VisiblePins;
                int used = 0;
                for (int i = 0; i < pins.Count; i++)
                {
                    var p = pins[i];
                    float vx = (p.Mx - miniCamX) * mZoom;
                    float vy = (miniCamY - p.My) * mZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;
                    var slot = AcquirePinSlot(_miniViewport, used++);
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(pinSz, pinSz));
                    if (slot.Halo.gameObject.activeSelf) slot.Halo.gameObject.SetActive(false);
                    if (slot.Icon.sprite != p.Sprite) slot.Icon.sprite = p.Sprite;
                    SetColorIfChanged(slot.Icon, tint);
                }
                HideUnusedPins(_miniViewport, used);
            }

            // Skip pulsing animation on corner minimap so stationary gameplay causes zero UGUI canvas rebuilds!
            UpdateHeroAndCocoon(_miniViewport, tracker, miniCamX, miniCamY, mZoom, 18f * s, cfgOpacity, pulseHornet: false);

            if (tracker.TryGetHeroMapPos(out _, out _, out var curRoom) && curRoom != null)
            {
                float capH = Mathf.Round(20f * s);
                if (!_miniCaptionBgRect.gameObject.activeSelf) _miniCaptionBgRect.gameObject.SetActive(true);
                SetRectIfChanged(_miniCaptionBgRect, new Vector2(0f, -h * 0.5f + capH * 0.5f), new Vector2(w, capH));
                SetColorIfChanged(_miniCaptionBg, new Color(0.03f, 0.04f, 0.06f, 0.64f * cfgOpacity));

                int capFont = Mathf.Max(9, Mathf.RoundToInt(11f * s));
                if (_lastMiniCaptionFontSize != capFont)
                {
                    _lastMiniCaptionFontSize = capFont;
                    _miniCaptionText.fontSize = capFont;
                }
                if (!string.Equals(_lastMiniCaptionScene, curRoom.RawScene, StringComparison.Ordinal))
                {
                    _lastMiniCaptionScene = curRoom.RawScene;
                    _miniCaptionText.text = $"{curRoom.Zh} · {curRoom.RawScene}";
                }
            }
            else if (_miniCaptionBgRect.gameObject.activeSelf)
            {
                _miniCaptionBgRect.gameObject.SetActive(false);
                _lastMiniCaptionScene = null;
            }
        }

        public void RenderVanillaReturnAndToast(
            Camera hudCam,
            float hudPpu,
            float uiScale,
            bool showReturnBtn,
            Action onReturnReal,
            string toastMsg)
        {
            bool needOverlay = showReturnBtn || !string.IsNullOrEmpty(toastMsg);
            if (!needOverlay)
            {
                if (_backBtnGo.activeSelf) _backBtnGo.SetActive(false);
                if (_toastGo.activeSelf) _toastGo.SetActive(false);
                if (!_fullCanvas.gameObject.activeSelf && _overlayCanvas.gameObject.activeSelf)
                    _overlayCanvas.gameObject.SetActive(false);
                return;
            }

            if (hudCam == null) return;
            if (!_overlayCanvas.gameObject.activeSelf) _overlayCanvas.gameObject.SetActive(true);
            SyncCanvasToHudCamera(_overlayCanvas, hudCam, -28.5f, hudPpu);
            if (!_fullCanvas.gameObject.activeSelf && Mathf.Abs(_overlayGroup.alpha - 1f) > 0.004f)
                _overlayGroup.alpha = 1f;

            float s = uiScale;
            Rect pr = hudCam.pixelRect;

            if (showReturnBtn)
            {
                if (!_backBtnGo.activeSelf) _backBtnGo.SetActive(true);
                float bw = Mathf.Round(160f * s), bh = Mathf.Round(32f * s);
                SetRectIfChanged(_backBtnRect, new Vector2(pr.width * 0.5f - bw * 0.5f - 18f * s, -pr.height * 0.5f + bh * 0.5f + 12f * s), new Vector2(bw, bh));
                SetFontSizeIfChanged(_backBtnText, Mathf.Max(10, Mathf.RoundToInt(13f * s)));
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
                float tw = Mathf.Min(560f * s, pr.width - 40f * s);
                float th = Mathf.Round(34f * s);
                SetRectIfChanged(_toastRect, new Vector2(0f, pr.height * 0.5f - th * 0.5f - 16f * s), new Vector2(tw, th));
                _toastBorder.SetStyle(1.2f * s, new Color(1f, 0.82f, 0.30f, 0.82f));
                SetFontSizeIfChanged(_toastText, Mathf.Max(11, Mathf.RoundToInt(14f * s)));
                SetTextIfChanged(_toastText, toastMsg);
            }
            else if (_toastGo.activeSelf)
            {
                _toastGo.SetActive(false);
            }
        }
    }
}
