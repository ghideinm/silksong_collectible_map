using System;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private void HandleFullMapControls()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            var actions = InputHandler.Instance?.inputActions;

            // Pan with Left Stick / D-Pad / WASD / Arrow Keys
            Vector2 move = Vector2.zero;
            if (actions != null)
            {
                Vector2 sv = actions.MoveVector.Vector;
                if (sv.sqrMagnitude > 0.04f)
                {
                    move = sv;
                    _usingMouseCursor = false;
                }
            }
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.y -= 1f;

            if (move.sqrMagnitude > 0.01f)
            {
                float panSpeed = 620f / Mathf.Max(0.18f, _zoom);
                _camX += move.x * panSpeed * dt;
                _camY -= move.y * panSpeed * dt; // map Y increases downward
            }

            // Zoom with Right Stick Y or +/- keys
            float zoomInput = 0f;
            if (actions != null)
            {
                float ry = actions.RightStick.Y;
                if (Mathf.Abs(ry) > 0.12f) zoomInput += ry * 1.8f;
            }
            if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus)) zoomInput += 1.6f;
            if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus)) zoomInput -= 1.6f;

            if (Mathf.Abs(zoomInput) > 0.01f)
            {
                _zoom = Mathf.Clamp(_zoom * Mathf.Pow(2.0f, zoomInput * dt), 0.16f, 8.0f);
            }

            // Center on Hornet (Space or MenuSuper)
            if (Input.GetKeyDown(KeyCode.Space) || (actions != null && actions.MenuSuper.WasPressed))
            {
                CenterCameraOnHero(keepZoom: true);
            }

            // Clamp camera within canvas bounds
            _camX = Mathf.Clamp(_camX, 0f, _assets.Index.ImgW);
            _camY = Mathf.Clamp(_camY, 0f, _assets.Index.ImgH);

            // Teleport trigger via Controller (MenuSubmit / Jump) or Keyboard (T / Return)
            if ((_hasHoveredPin || (_allowFreeTeleport.Value && _hoveredRoom != null)) && (Time.unscaledTime - _mapOpenedTime > 0.28f))
            {
                bool wantTp = Input.GetKeyDown(KeyCode.T) || Input.GetKeyDown(KeyCode.Return);
                if (!wantTp && actions != null && (actions.MenuSubmit.WasPressed || actions.Jump.WasPressed))
                    wantTp = true;

                if (wantTp)
                    TryTriggerHoveredTeleport();
            }
        }

        private void TryTriggerHoveredTeleport()
        {
            if (_hasHoveredPin)
            {
                bool canTp = _hoveredPin.IsBench ? _allowBenchTeleport.Value : _allowIconTeleport.Value;
                if (!canTp)
                {
                    string reason = (!_allowBenchTeleport.Value && !_allowIconTeleport.Value)
                        ? "当前已关闭传送（可在左下角或 F1 开启）"
                        : "当前为「仅限长椅」模式，请在左下角切换为「所有图标」或 F1 开启收集物传送";
                    _teleport.ShowToast(reason, 2.4f);
                    return;
                }

                _teleport.RequestTeleport(_hoveredPin, _teleportInvulnSec.Value, () =>
                {
                    _anyInventoryOpen = false;
                    _fullMapOpen = false;
                    _quickMapOpen = false;
                    RestoreVanillaVisuals();
                });
                return;
            }

            if (_allowFreeTeleport.Value && _hoveredRoom != null)
            {
                float lx = Mathf.Clamp((_hoveredWorldMx + _assets.Index.Ox) - _hoveredRoom.Rx, 2f, _hoveredRoom.Tw - 2f);
                float ly = Mathf.Clamp(((_assets.Index.ImgH - _hoveredWorldMy) + _assets.Index.Oy) - _hoveredRoom.Ry, 2f, _hoveredRoom.Th - 2f);
                var freeTarget = new MapPinTarget
                {
                    IsBench = false,
                    RawScene = _hoveredRoom.RawScene,
                    SceneLower = _hoveredRoom.SceneLower,
                    EntryGate = _hoveredRoom.EntryGate,
                    Title = $"自由空降 · {_hoveredRoom.Zh}",
                    Subtitle = $"{_hoveredRoom.RawScene} ({lx:F0}, {ly:F0})",
                    Cat = "free",
                    SafeX = lx,
                    SafeY = ly
                };
                _teleport.RequestTeleport(freeTarget, _teleportInvulnSec.Value, () =>
                {
                    _fullMapOpen = false;
                    _quickMapOpen = false;
                    RestoreVanillaVisuals();
                });
            }
        }

        // =====================================================================
        // GUI Rendering (Full Map, Quick Map Preview, Top-Right Minimap, Toast)
        // =====================================================================

        private void DrawFullRealMap()
        {
            float s = _uiScale;
            float effZoom = _zoom * s;

            // Project directly inside Silksong's live native white silk filigree Inventory frame!
            // Automatically stays centered & pixel-accurate on 16:9 (720p/1080p/2K/4K), 21:9 ultrawide, 16:10, and 4:3!
            Rect borderRect = GetNativeInventoryBorderRect();
            float padX = Mathf.Round(16f * s);
            float padTop = Mathf.Round(44f * s);
            float padBot = Mathf.Round(24f * s);
            Rect viewRect = new Rect(
                Mathf.Round(borderRect.x + padX),
                Mathf.Round(borderRect.y + padTop),
                Mathf.Max(64f, Mathf.Round(borderRect.width - padX * 2f)),
                Mathf.Max(64f, Mathf.Round(borderRect.height - padTop - padBot))
            );

            // Handle Mouse wheel & drag inside viewRect
            HandleFullMapMouseEvents(viewRect, effZoom);

            GUI.BeginGroup(viewRect);
            Rect localRect = new Rect(0f, 0f, viewRect.width, viewRect.height);

            // 1. Draw transparent-background pixel-sharp terrain seamlessly over Silksong's native blur backdrop
            DrawTerrainViewport(localRect, _camX, _camY, effZoom, 0.96f);

            // 2. Draw inset panel headers (Cradle, Sea of Sorrow Dungeons, Interiors Atlas)
            DrawPanelHeaders(localRect, _camX, _camY, effZoom);

            // 3. Draw Zone bilingual labels
            if (_showZoneLabels.Value)
                DrawZoneLabels(localRect, _camX, _camY, effZoom);

            // 4. Draw Visible Pins (Benches + Collectibles) & find hovered/snapped pin
            float iconBase = _iconSizePx.Value * s * Mathf.Clamp(0.62f + Mathf.Pow(_zoom, 0.35f) * 0.36f, 0.65f, 1.55f);
            Vector2 cursorLocal = _usingMouseCursor
                ? new Vector2(Event.current.mousePosition.x, Event.current.mousePosition.y)
                : new Vector2(localRect.width * 0.5f, localRect.height * 0.5f);
            float snapRadius = (_usingMouseCursor ? 24f : 32f) * s;

            _hasHoveredPin = false;
            float bestDist = snapRadius;
            MapPinTarget bestPin = default;

            var pins = _tracker.VisiblePins;
            float cullPad = 32f * s;
            for (int i = 0; i < pins.Count; i++)
            {
                var p = pins[i];
                float sx = (p.Mx - _camX) * effZoom + localRect.width * 0.5f;
                float sy = (p.My - _camY) * effZoom + localRect.height * 0.5f;
                if (sx < -cullPad || sy < -cullPad || sx > localRect.width + cullPad || sy > localRect.height + cullPad)
                    continue;

                float sz = p.IsBench ? iconBase * 1.12f
                         : (p.Cat == "core" || p.Cat == "flea") ? iconBase * 1.08f
                         : (p.Cat == "rosary" || p.Cat == "shards") ? iconBase * 0.85f
                         : iconBase;

                float dist = Vector2.Distance(cursorLocal, new Vector2(sx, sy));
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestPin = p;
                    bestPin.ScreenX = sx;
                    bestPin.ScreenY = sy;
                    _hasHoveredPin = true;
                }

                DrawSolidRect(new Rect(sx - sz * 0.48f, sy - sz * 0.48f, sz * 0.96f, sz * 0.96f), new Color(0.02f, 0.02f, 0.03f, 0.45f));
                GameStateTracker.DrawSpriteGUI(new Rect(sx - sz * 0.5f, sy - sz * 0.5f, sz, sz), p.Sprite, Color.white);
            }

            if (_hasHoveredPin)
            {
                _hoveredPin = bestPin;
                float hs = iconBase * 1.50f;
                bool canTp = _hoveredPin.IsBench ? _allowBenchTeleport.Value : _allowIconTeleport.Value;
                Color ringCol = canTp ? new Color(1f, 0.86f, 0.38f, 0.95f) : new Color(0.92f, 0.90f, 0.85f, 0.85f);
                DrawOutlineRect(new Rect(_hoveredPin.ScreenX - hs * 0.5f, _hoveredPin.ScreenY - hs * 0.5f, hs, hs), Mathf.Max(1.5f, 2f * s), ringCol);
            }

            // 5. Draw Silk Cocoon & Live Hornet Position
            DrawHeroAndCocoon(localRect, _camX, _camY, effZoom, 26f * s);

            // 6. Subtle ivory center crosshair in Controller mode
            if (!_usingMouseCursor)
            {
                float cx = localRect.width * 0.5f, cy = localRect.height * 0.5f;
                float arm = 10f * s;
                float thick = Mathf.Max(1.2f, 1.5f * s);
                Color crossCol = _hasHoveredPin ? new Color(1f, 0.86f, 0.38f, 0.95f) : new Color(0.94f, 0.92f, 0.88f, 0.55f);
                DrawSolidRect(new Rect(cx - arm, cy - thick * 0.5f, arm * 2f, thick), crossCol);
                DrawSolidRect(new Rect(cx - thick * 0.5f, cy - arm, thick, arm * 2f), crossCol);
            }

            // 7. Sleek Zoomed-In Real-Terrain Hover Preview Card!
            if (_hasHoveredPin)
            {
                DrawPinTooltip(localRect, _hoveredPin);
            }

            // 8. Subtle hovered room readout (top-center inside frame)
            DrawHoveredRoomTag(localRect, cursorLocal, effZoom);

            GUI.EndGroup();

            // 9. Minimalist Silksong-styled bottom inline prompts tucked neatly directly BELOW the native silk border
            float hudH = Mathf.Round(28f * s);
            float hudY = Mathf.Min(Screen.height - hudH - Mathf.Round(6f * s), Mathf.Round(borderRect.yMax + 10f * s));
            Rect hudRect = new Rect(Mathf.Round(borderRect.x + 6f * s), hudY, Mathf.Round(borderRect.width - 12f * s), hudH);
            DrawFullMapBottomHud(hudRect);
        }

        private void HandleFullMapMouseEvents(Rect viewRect, float effZoom)
        {
            Event ev = Event.current;
            if (ev == null) return;

            Vector2 mp = ev.mousePosition;
            if (Vector2.Distance(mp, _lastMousePos) > 1.5f * _uiScale)
            {
                _lastMousePos = mp;
                _usingMouseCursor = true;
                _lastMouseMoveTime = Time.unscaledTime;
            }

            if (!viewRect.Contains(mp) && !_dragging) return;

            if (ev.type == EventType.ScrollWheel)
            {
                float factor = ev.delta.y < 0f ? 1.18f : 1f / 1.18f;
                float lx = mp.x - viewRect.x;
                float ly = mp.y - viewRect.y;
                float wx = (lx - viewRect.width * 0.5f) / effZoom + _camX;
                float wy = (ly - viewRect.height * 0.5f) / effZoom + _camY;
                _zoom = Mathf.Clamp(_zoom * factor, 0.16f, 8.0f);
                float newEffZoom = _zoom * _uiScale;
                _camX = Mathf.Clamp(wx - (lx - viewRect.width * 0.5f) / newEffZoom, 0f, _assets.Index.ImgW);
                _camY = Mathf.Clamp(wy - (ly - viewRect.height * 0.5f) / newEffZoom, 0f, _assets.Index.ImgH);
                ev.Use();
            }
            else if (ev.type == EventType.MouseDown && ev.button == 0)
            {
                _dragging = true;
                _dragStartMouse = mp;
                _dragMoved = false;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && _dragging)
            {
                if (Vector2.Distance(mp, _dragStartMouse) > 5f * _uiScale) _dragMoved = true;
                _camX = Mathf.Clamp(_camX - ev.delta.x / effZoom, 0f, _assets.Index.ImgW);
                _camY = Mathf.Clamp(_camY - ev.delta.y / effZoom, 0f, _assets.Index.ImgH);
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && ev.button == 0 && _dragging)
            {
                _dragging = false;
                if (!_dragMoved && (_hasHoveredPin || (_allowFreeTeleport.Value && _hoveredRoom != null)) && (Time.unscaledTime - _mapOpenedTime > 0.25f))
                {
                    TryTriggerHoveredTeleport();
                }
                ev.Use();
            }
        }


        private void DrawTerrainViewport(Rect localRect, float camX, float camY, float zoom, float alpha)
        {
            var tex = _assets.DisplayTexture;
            if (tex == null) return;
            float imgW = tex.width;
            float imgH = tex.height;

            // Compute visible world pixel rectangle (Y-down in map space)
            float halfW = (localRect.width * 0.5f) / zoom;
            float halfH = (localRect.height * 0.5f) / zoom;
            float wx0 = camX - halfW;
            float wy0 = camY - halfH;
            float wx1 = camX + halfW;
            float wy1 = camY + halfH;

            // Clamp to [0, imgW] x [0, imgH]
            float cx0 = Mathf.Clamp(wx0, 0f, imgW);
            float cy0 = Mathf.Clamp(wy0, 0f, imgH);
            float cx1 = Mathf.Clamp(wx1, 0f, imgW);
            float cy1 = Mathf.Clamp(wy1, 0f, imgH);
            if (cx1 <= cx0 || cy1 <= cy0) return;

            float dstX = (cx0 - wx0) * zoom;
            float dstY = (cy0 - wy0) * zoom;
            float dstW = (cx1 - cx0) * zoom;
            float dstH = (cy1 - cy0) * zoom;

            // Unity UV origin is bottom-left (v=0 bottom, v=1 top), while map Y is top-down
            float u0 = cx0 / imgW;
            float uw = (cx1 - cx0) / imgW;
            float v0 = 1f - (cy1 / imgH);
            float vh = (cy1 - cy0) / imgH;

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            // alphaBlend = true -> transparent void (alpha=0) lets live game / Silksong UI backdrop shine right through!
            GUI.DrawTextureWithTexCoords(new Rect(dstX, dstY, dstW, dstH), tex, new Rect(u0, v0, uw, vh), true);
            GUI.color = prev;
        }

        private void DrawPanelHeaders(Rect localRect, float camX, float camY, float zoom)
        {
            float s = _uiScale;
            if (_zoom < 0.22f || _assets.Index?.Panels == null) return;
            foreach (var p in _assets.Index.Panels)
            {
                float sx = (p.X - camX) * zoom + localRect.width * 0.5f;
                float sy = (p.Y - camY) * zoom + localRect.height * 0.5f;
                float sw = p.W * zoom;
                if (sx + sw < 0f || sx > localRect.width || sy < -30f * s || sy > localRect.height + 20f * s) continue;

                _panelTagStyle.normal.textColor = new Color(0.84f, 0.91f, 0.98f, 0.90f);
                GUI.Label(new Rect(sx + 6f * s, sy + 4f * s, Mathf.Max(180f * s, sw - 12f * s), 22f * s), p.Zh, _panelTagStyle);
            }
        }

        private void DrawZoneLabels(Rect localRect, float camX, float camY, float zoom)
        {
            if (_assets.Index?.Zones == null) return;
            float s = _uiScale;
            int zhSize = Mathf.Max(11, Mathf.RoundToInt(Mathf.Clamp(11f + Mathf.Pow(_zoom, 0.55f) * 10f, 11f, 24f) * s));
            int enSize = Mathf.Max(9, Mathf.RoundToInt(zhSize * 0.58f));
            _zoneZhStyle.fontSize = zhSize;
            _zoneEnStyle.fontSize = enSize;

            float halfW = 130f * s;
            float cullX = 150f * s;
            float cullY = 44f * s;
            float shadow = Mathf.Max(1f, 1.5f * s);
            foreach (var z in _assets.Index.Zones)
            {
                float sx = (z.Mx - camX) * zoom + localRect.width * 0.5f;
                float sy = (z.My - camY) * zoom + localRect.height * 0.5f;
                if (sx < -cullX || sy < -cullY || sx > localRect.width + cullX || sy > localRect.height + cullY) continue;

                Rect zhRect = new Rect(sx - halfW, sy - zhSize * 0.85f, halfW * 2f, zhSize + 6f * s);
                Rect enRect = new Rect(sx - halfW, sy + zhSize * 0.15f, halfW * 2f, enSize + 6f * s);

                // Dark shadow for crisp legibility
                _zoneZhStyle.normal.textColor = new Color(0.03f, 0.04f, 0.07f, 0.92f);
                GUI.Label(new Rect(zhRect.x + shadow, zhRect.y + shadow, zhRect.width, zhRect.height), z.Zh, _zoneZhStyle);
                _zoneZhStyle.normal.textColor = new Color(0.98f, 0.98f, 0.99f, 0.90f);
                GUI.Label(zhRect, z.Zh, _zoneZhStyle);

                _zoneEnStyle.normal.textColor = new Color(z.R / 255f, z.G / 255f, z.B / 255f, 0.88f);
                GUI.Label(enRect, z.En, _zoneEnStyle);
            }
        }

        private void DrawHeroAndCocoon(Rect localRect, float camX, float camY, float zoom, float heroSize, float alpha = 1f)
        {
            float cullPad = heroSize + 8f;
            // Silk Cocoon
            if (_tracker.TryGetCocoonMapPos(out float cmx, out float cmy))
            {
                float sx = (cmx - camX) * zoom + localRect.width * 0.5f;
                float sy = (cmy - camY) * zoom + localRect.height * 0.5f;
                if (sx >= -cullPad && sy >= -cullPad && sx <= localRect.width + cullPad && sy <= localRect.height + cullPad)
                {
                    float cs = heroSize * 0.9f;
                    GameStateTracker.DrawSpriteGUI(new Rect(sx - cs * 0.5f, sy - cs * 0.5f, cs, cs), _tracker.CocoonSprite, new Color(1f, 1f, 1f, alpha));
                }
            }

            // Live Hornet position with gentle pulse
            if (_tracker.TryGetHeroMapPos(out float hmx, out float hmy, out _))
            {
                float sx = (hmx - camX) * zoom + localRect.width * 0.5f;
                float sy = (hmy - camY) * zoom + localRect.height * 0.5f;
                if (sx >= -cullPad && sy >= -cullPad && sx <= localRect.width + cullPad && sy <= localRect.height + cullPad)
                {
                    float pulse = 1f + Mathf.Sin(Time.unscaledTime * 4.5f) * 0.06f;
                    float hs = heroSize * pulse;
                    GameStateTracker.DrawSpriteGUI(new Rect(sx - hs * 0.5f, sy - hs * 0.5f, hs, hs), _tracker.HornetSprite, new Color(1f, 1f, 1f, alpha));
                }
            }
        }

        private void DrawPinTooltip(Rect localRect, MapPinTarget pin)
        {
            // Sleek Silksong-styled floating preview card with 4.8x zoomed-in real-terrain local preview + large native icon!
            float s = _uiScale;
            bool canTp = pin.IsBench ? _allowBenchTeleport.Value : _allowIconTeleport.Value;
            string tpHint = canTp
                ? "<color=#ffd56a>[点击 / A / T] 传送至此</color>"
                : ((!_allowBenchTeleport.Value && !_allowIconTeleport.Value)
                    ? "<color=#9a968c>传送已关闭（右下角可开启）</color>"
                    : "<color=#9a968c>当前「仅长椅」· 切「所有图标」可传</color>");

            float previewSz = Mathf.Round(136f * s);
            float pad = Mathf.Round(10f * s);
            float rightW = Mathf.Round(204f * s);
            float tw = pad + previewSz + pad + rightW + pad;
            float th = previewSz + pad * 2f;

            float offset = 24f * s;
            float tx = pin.ScreenX + offset;
            if (tx + tw > localRect.width - pad) tx = pin.ScreenX - tw - offset;
            tx = Mathf.Clamp(tx, pad, Mathf.Max(pad, localRect.width - tw - pad));
            float ty = Mathf.Clamp(pin.ScreenY - th * 0.5f, pad, Mathf.Max(pad, localRect.height - th - pad));

            Color borderCol = canTp ? new Color(0.95f, 0.82f, 0.45f, 0.85f) : new Color(0.88f, 0.85f, 0.78f, 0.60f);
            DrawSolidRect(new Rect(tx, ty, tw, th), new Color(0.03f, 0.04f, 0.06f, 0.94f));
            DrawOutlineRect(new Rect(tx, ty, tw, th), Mathf.Max(1.2f, 1.4f * s), borderCol);

            // Left: 4.8x Zoomed-In Real-Terrain Local Map Preview centered on this exact item/bench!
            Rect prevRect = new Rect(tx + pad, ty + pad, previewSz, previewSz);
            DrawSolidRect(prevRect, new Color(0.02f, 0.025f, 0.04f, 0.96f));
            GUI.BeginGroup(prevRect);
            Rect prevLocal = new Rect(0f, 0f, previewSz, previewSz);
            float pZoom = 4.8f * s;
            DrawTerrainViewport(prevLocal, pin.Mx, pin.My, pZoom, 1f);

            // Draw nearby visible pins inside preview box
            float subPinSz = 18f * s;
            float subCull = 12f * s;
            var pins = _tracker.VisiblePins;
            for (int i = 0; i < pins.Count; i++)
            {
                var o = pins[i];
                float ox = (o.Mx - pin.Mx) * pZoom + previewSz * 0.5f;
                float oy = (o.My - pin.My) * pZoom + previewSz * 0.5f;
                if (ox < -subCull || oy < -subCull || ox > previewSz + subCull || oy > previewSz + subCull) continue;
                GameStateTracker.DrawSpriteGUI(new Rect(ox - subPinSz * 0.5f, oy - subPinSz * 0.5f, subPinSz, subPinSz), o.Sprite, new Color(1f, 1f, 1f, 0.85f));
            }

            // Target reticle & icon dead-center in preview
            float pc = previewSz * 0.5f;
            float retArm = 14f * s;
            float retThick = Mathf.Max(1.2f, 1.5f * s);
            Color retCol = new Color(1f, 0.85f, 0.35f, 0.92f);
            DrawSolidRect(new Rect(pc - retArm, pc - retThick * 0.5f, retArm * 2f, retThick), retCol);
            DrawSolidRect(new Rect(pc - retThick * 0.5f, pc - retArm, retThick, retArm * 2f), retCol);
            float ctrIcon = 22f * s;
            GameStateTracker.DrawSpriteGUI(new Rect(pc - ctrIcon * 0.5f, pc - ctrIcon * 0.5f, ctrIcon, ctrIcon), pin.Sprite, Color.white);
            GUI.EndGroup();
            DrawOutlineRect(prevRect, Mathf.Max(1f, 1f * s), new Color(0.72f, 0.70f, 0.64f, 0.55f));

            // Right: Large Native Icon + Official Chinese Name + Zone/Room + Teleport Hint
            float rx = prevRect.xMax + pad;
            float ry = ty + pad;
            float bigIcon = 40f * s;
            GameStateTracker.DrawSpriteGUI(new Rect(rx, ry, bigIcon, bigIcon), pin.Sprite, Color.white);

            float txtX = rx + bigIcon + 6f * s;
            float txtW = rightW - bigIcon - 6f * s;
            GUI.Label(new Rect(txtX, ry + 2f * s, txtW, 24f * s), pin.Title, _lblBoldStyle);
            GUI.Label(new Rect(txtX, ry + 26f * s, txtW, 20f * s), $"<color=#b6b0a2>{pin.RawScene}</color>", _lblStyle);

            GUI.Label(new Rect(rx, ry + 52f * s, rightW, 42f * s), $"<color=#d4cfc2>{pin.Subtitle}</color>", _lblStyle);
            GUI.Label(new Rect(rx, ry + 100f * s, rightW, 38f * s), tpHint, _lblStyle);
        }

        private void DrawHoveredRoomTag(Rect localRect, Vector2 cursorLocal, float effZoom)
        {
            float s = _uiScale;
            float wx = (cursorLocal.x - localRect.width * 0.5f) / effZoom + _camX;
            float wy = (cursorLocal.y - localRect.height * 0.5f) / effZoom + _camY;
            _hoveredWorldMx = wx;
            _hoveredWorldMy = wy;
            RoomRecord found = null;
            var rooms = _assets.Index.Rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                if (wx >= r.X && wx <= r.X + r.W && wy >= r.Y && wy <= r.Y + r.H)
                {
                    found = r;
                    break;
                }
            }
            _hoveredRoom = found;
            if (found == null) return;

            string freeHint = _allowFreeTeleport.Value ? "  ·  点击空降" : "";
            string txt = $"{found.Zh} ({found.En}) · {found.RawScene}{freeHint}";
            float bw = Mathf.Min(460f * s, localRect.width - 20f * s);
            Rect box = new Rect((localRect.width - bw) * 0.5f, 4f * s, bw, 24f * s);
            GUI.Label(box, txt, _hudTextCenterStyle);
        }

        private void DrawFullMapBottomHud(Rect barRect)
        {
            // Minimalist Silksong-native inline bottom strip aligned directly below the native silk border!
            float s = _uiScale;
            float rx = barRect.xMax;
            float bh = Mathf.Round(24f * s);
            float by = barRect.y + Mathf.Round(2f * s);
            float gap = Mathf.Round(6f * s);

            float BtnW(string text, float minLogicalW)
            {
                float measured = _hudBtnStyle.CalcSize(new GUIContent(text)).x + 12f * s;
                return Mathf.Max(minLogicalW * s, measured);
            }

            // Inline ghost action 1: Toggle Vanilla
            string vanillaLbl = "[M/Y] 原版地图";
            float w1 = BtnW(vanillaLbl, 108f); rx -= w1;
            if (GUI.Button(new Rect(rx, by, w1, bh), vanillaLbl, _hudBtnStyle))
            {
                _viewVanillaTemp = true;
                SyncVanillaSuppression();
            }

            // Inline ghost action 2: Teleport preset
            rx -= gap;
            string tpLbl = _allowFreeTeleport.Value ? "传送: 任意空降"
                         : _allowIconTeleport.Value ? "传送: 所有图标"
                         : _allowBenchTeleport.Value ? "传送: 仅长椅"
                         : "传送: 关闭";
            float w2 = BtnW(tpLbl, 108f); rx -= w2;
            if (GUI.Button(new Rect(rx, by, w2, bh), tpLbl, _hudBtnStyle))
            {
                if (!_allowBenchTeleport.Value && !_allowIconTeleport.Value && !_allowFreeTeleport.Value)
                {
                    _allowBenchTeleport.Value = true;
                    _teleport.ShowToast("传送模式：仅长椅", 1.8f);
                }
                else if (_allowBenchTeleport.Value && !_allowIconTeleport.Value && !_allowFreeTeleport.Value)
                {
                    _allowIconTeleport.Value = true;
                    _teleport.ShowToast("传送模式：所有图标（长椅 + 收集物）", 1.8f);
                }
                else if (_allowIconTeleport.Value && !_allowFreeTeleport.Value)
                {
                    _allowFreeTeleport.Value = true;
                    _teleport.ShowToast("传送模式：任意位置自由空降", 1.8f);
                }
                else
                {
                    _allowBenchTeleport.Value = false;
                    _allowIconTeleport.Value = false;
                    _allowFreeTeleport.Value = false;
                    _teleport.ShowToast("传送模式：已关闭", 1.8f);
                }
            }

            // Inline ghost action 3: Reveal preset
            rx -= gap;
            string visLbl = _revealAllTerrain.Value ? "透视: 全图全显"
                          : _showUnvisitedCollectibles.Value ? "透视: 获图全显"
                          : "透视: 进房才显";
            float w3 = BtnW(visLbl, 110f); rx -= w3;
            if (GUI.Button(new Rect(rx, by, w3, bh), visLbl, _hudBtnStyle))
            {
                if (!_revealAllTerrain.Value && !_showUnvisitedCollectibles.Value)
                {
                    _showUnvisitedCollectibles.Value = true;
                    _teleport.ShowToast("显示模式：获得区域地图即全区显示收集物", 1.8f);
                }
                else if (!_revealAllTerrain.Value && _showUnvisitedCollectibles.Value)
                {
                    _revealAllTerrain.Value = true;
                    _ignoreZoneMapForCollectibles.Value = true;
                    _ignoreVanillaBenchPin.Value = true;
                    _teleport.ShowToast("显示模式：全图上帝透视", 1.8f);
                }
                else
                {
                    _revealAllTerrain.Value = false;
                    _showUnvisitedCollectibles.Value = false;
                    _ignoreZoneMapForCollectibles.Value = false;
                    _ignoreVanillaBenchPin.Value = false;
                    _teleport.ShowToast("显示模式：默认原版规则（进房才显收集物）", 1.8f);
                }
                RefreshGameStateNow();
            }

            // Inline ghost action 4: Center on Hornet
            rx -= gap;
            string ctrLbl = "[Space] 定位";
            float w4 = BtnW(ctrLbl, 96f); rx -= w4;
            if (GUI.Button(new Rect(rx, by, w4, bh), ctrLbl, _hudBtnStyle))
            {
                CenterCameraOnHero(keepZoom: true);
            }

            // Subtle compact stats text on the left side of the bottom strip
            float statsX = barRect.x;
            float statsW = rx - statsX - 16f * s;
            if (statsW > 180f * s)
            {
                string stats = $"<color=#b8b2a4>[{_tracker.CurrentActLabel}] 未拾取：核心 {_tracker.RemCore} · 遗物 {_tracker.RemRelic} · 跳蚤 {_tracker.RemFlea} · 念珠 {_tracker.RemRosary} · 碎片 {_tracker.RemShards}</color>";
                GUI.Label(new Rect(statsX, by, statsW, bh), stats, _hudTextStyle);
            }
        }

    }
}
