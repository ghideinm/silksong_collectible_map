using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private void DrawQuickRealMap()
        {
            float s = _uiScale;
            // Faithful vanilla Quick Map style: LARGE, BORDERLESS, TRANSPARENT background floating over live gameplay
            // Anchored to Silksong's native HUD canvas so it stays centered on 21:9 & leaves top-left masks completely clear!
            float sidePad = Mathf.Round(90f * s);
            float topPad = Mathf.Round(94f * s);
            float botPad = Mathf.Round(56f * s);
            Rect r = new Rect(
                Mathf.Round(_hud16x9RectGui.x + sidePad),
                Mathf.Round(_hud16x9RectGui.y + topPad),
                Mathf.Max(64f, Mathf.Round(_hud16x9RectGui.width - sidePad * 2f)),
                Mathf.Max(64f, Mathf.Round(_hud16x9RectGui.height - topPad - botPad))
            );

            float cx = _camX, cy = _camY;
            if (_tracker.TryGetHeroMapPos(out float hx, out float hy, out _))
            {
                cx = hx; cy = hy;
            }
            float qZoom = 3.0f * s;

            GUI.BeginGroup(r);
            Rect local = new Rect(0f, 0f, r.width, r.height);
            DrawTerrainViewport(local, cx, cy, qZoom, 0.74f);

            // Nearby visible pins (semi-transparent matching Quick Map aesthetic)
            float sz = 22f * s;
            float cullPad = 24f * s;
            Color pinTint = new Color(1f, 1f, 1f, 0.90f);
            var pins = _tracker.VisiblePins;
            for (int i = 0; i < pins.Count; i++)
            {
                var p = pins[i];
                float sx = (p.Mx - cx) * qZoom + local.width * 0.5f;
                float sy = (p.My - cy) * qZoom + local.height * 0.5f;
                if (sx < -cullPad || sy < -cullPad || sx > local.width + cullPad || sy > local.height + cullPad) continue;
                GameStateTracker.DrawSpriteGUI(new Rect(sx - sz * 0.5f, sy - sz * 0.5f, sz, sz), p.Sprite, pinTint);
            }

            DrawHeroAndCocoon(local, cx, cy, qZoom, 26f * s, 0.95f);
            GUI.EndGroup();
        }

        private void DrawCornerMinimap()
        {
            if (!_miniCamInit) return;

            float s = _uiScale;
            float w = Mathf.Round(_minimapWidth.Value * s);
            float h = Mathf.Round(_minimapHeight.Value * s);
            float x = Mathf.Round(_hudPixelRectGui.xMax - _minimapMarginX.Value * s - w);
            float y = Mathf.Round(_hudPixelRectGui.y + _minimapMarginY.Value * s);
            float alpha = _minimapOpacity.Value;
            float mZoom = _minimapZoom.Value * s;

            Rect r = new Rect(x, y, w, h);

            // Subtle dark-ink translucent backing + delicate ivory silk border
            DrawSolidRect(r, new Color(0.03f, 0.04f, 0.06f, 0.48f * alpha));
            DrawOutlineRect(r, Mathf.Max(1f, 1f * s), new Color(0.88f, 0.85f, 0.78f, 0.45f * alpha));

            GUI.BeginGroup(r);
            Rect local = new Rect(0f, 0f, r.width, r.height);

            DrawTerrainViewport(local, _miniCamX, _miniCamY, mZoom, alpha);

            // Nearby visible pins (Benches & unlocked Collectibles)
            float pinSz = Mathf.Clamp(13f + _minimapZoom.Value * 1.5f, 12f, 20f) * s;
            float cullPad = 14f * s;
            Color tint = new Color(1f, 1f, 1f, alpha);
            var pins = _tracker.VisiblePins;
            for (int i = 0; i < pins.Count; i++)
            {
                var p = pins[i];
                float sx = (p.Mx - _miniCamX) * mZoom + local.width * 0.5f;
                float sy = (p.My - _miniCamY) * mZoom + local.height * 0.5f;
                if (sx < -cullPad || sy < -cullPad || sx > local.width + cullPad || sy > local.height + cullPad) continue;
                GameStateTracker.DrawSpriteGUI(new Rect(sx - pinSz * 0.5f, sy - pinSz * 0.5f, pinSz, pinSz), p.Sprite, tint);
            }

            // Cocoon & Hornet
            DrawHeroAndCocoon(local, _miniCamX, _miniCamY, mZoom, 18f * s, alpha);

            // Subtle bottom room caption
            if (_tracker.TryGetHeroMapPos(out _, out _, out var curRoom) && curRoom != null)
            {
                float capH = Mathf.Round(20f * s);
                DrawSolidRect(new Rect(0f, local.height - capH, local.width, capH), new Color(0.03f, 0.04f, 0.06f, 0.62f * alpha));
                GUI.Label(new Rect(4f * s, local.height - capH, local.width - 8f * s, capH), $"{curRoom.Zh} · {curRoom.RawScene}", _miniCaptionStyle);
            }

            GUI.EndGroup();
        }

    }
}
