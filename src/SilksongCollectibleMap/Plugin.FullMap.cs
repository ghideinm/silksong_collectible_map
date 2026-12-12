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
                _camY -= move.y * panSpeed * dt;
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

            _camX = Mathf.Clamp(_camX, 0f, _assets.Index.ImgW);
            _camY = Mathf.Clamp(_camY, 0f, _assets.Index.ImgH);

            // Defer teleport trigger to LateUpdate right after same-frame hover hit-testing
            if (Time.unscaledTime - _mapOpenedTime > 0.28f)
            {
                bool wantTp = Input.GetKeyDown(KeyCode.T) || Input.GetKeyDown(KeyCode.Return);
                if (!wantTp && actions != null && (actions.MenuSubmit.WasPressed || actions.Jump.WasPressed))
                    wantTp = true;

                if (wantTp) _pendingControlTeleport = true;
            }
        }

        private void HandleFullMapMousePanAndZoom(Rect borderRectGui, out Vector2 cursorLocalGui, out bool clickedOnMap)
        {
            clickedOnMap = false;

            float s = _uiScale;
            float padX = Mathf.Round(10f * s);
            float padTop = Mathf.Round(16f * s);
            float padBot = Mathf.Round(14f * s);
            Rect viewRect = new Rect(
                borderRectGui.x + padX,
                borderRectGui.y + padTop,
                Mathf.Max(64f, borderRectGui.width - padX * 2f),
                Mathf.Max(64f, borderRectGui.height - padTop - padBot));

            Vector3 rawMouse = Input.mousePosition;
            Vector2 mp = new Vector2(rawMouse.x, Screen.height - rawMouse.y);
            cursorLocalGui = new Vector2(mp.x - viewRect.x, mp.y - viewRect.y);

            if (!_mouseInit)
            {
                _lastMousePos = mp;
                _prevDragMouse = mp;
                _mouseInit = true;
            }
            else if (Vector2.Distance(mp, _lastMousePos) > 1.5f * s)
            {
                _lastMousePos = mp;
                _usingMouseCursor = true;
            }

            if (!viewRect.Contains(mp) && !_dragging)
            {
                _prevDragMouse = mp;
                return;
            }

            float effZoom = _zoom * s;

            // Mouse wheel zoom centered on cursor
            float scrollY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scrollY) > 0.01f && viewRect.Contains(mp))
            {
                float factor = scrollY > 0f ? 1.18f : 1f / 1.18f;
                float lx = cursorLocalGui.x;
                float ly = cursorLocalGui.y;
                float wx = (lx - viewRect.width * 0.5f) / effZoom + _camX;
                float wy = (ly - viewRect.height * 0.5f) / effZoom + _camY;
                _zoom = Mathf.Clamp(_zoom * factor, 0.16f, 8.0f);
                float newEffZoom = _zoom * s;
                _camX = Mathf.Clamp(wx - (lx - viewRect.width * 0.5f) / newEffZoom, 0f, _assets.Index.ImgW);
                _camY = Mathf.Clamp(wy - (ly - viewRect.height * 0.5f) / newEffZoom, 0f, _assets.Index.ImgH);
            }

            if (Input.GetMouseButtonDown(0) && viewRect.Contains(mp))
            {
                _dragging = true;
                _dragStartMouse = mp;
                _prevDragMouse = mp;
                _dragMoved = false;
            }
            else if (Input.GetMouseButton(0) && _dragging)
            {
                Vector2 delta = mp - _prevDragMouse;
                _prevDragMouse = mp;
                if (Vector2.Distance(mp, _dragStartMouse) > 5f * s) _dragMoved = true;
                if (delta.sqrMagnitude > 0.001f)
                {
                    _camX = Mathf.Clamp(_camX - delta.x / effZoom, 0f, _assets.Index.ImgW);
                    _camY = Mathf.Clamp(_camY - delta.y / effZoom, 0f, _assets.Index.ImgH);
                }
            }
            else if (Input.GetMouseButtonUp(0) && _dragging)
            {
                _dragging = false;
                if (!_dragMoved)
                    clickedOnMap = true;
            }
        }

        private void CycleTeleportMode()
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

        private void CycleRevealMode()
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

        private void TryTriggerHoveredTeleport()
        {
            if (_hasHoveredPin)
            {
                bool canTp = _hoveredPin.IsBench ? _allowBenchTeleport.Value : _allowIconTeleport.Value;
                if (!canTp)
                {
                    string reason = (!_allowBenchTeleport.Value && !_allowIconTeleport.Value)
                        ? "当前已关闭传送（可在右下角或 F1 开启）"
                        : "当前为「仅限长椅」模式，请在右下角切换为「所有图标」或 F1 开启收集物传送";
                    _teleport.ShowToast(reason, 2.4f);
                    return;
                }

                _teleport.RequestTeleport(_hoveredPin, _teleportInvulnSec.Value, () =>
                {
                    _anyInventoryOpen = false;
                    _fullMapOpen = false;
                    _quickMapOpen = false;
                    _nativeCanvas?.HideAll();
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
                    _anyInventoryOpen = false;
                    _fullMapOpen = false;
                    _quickMapOpen = false;
                    _nativeCanvas?.HideAll();
                    RestoreVanillaVisuals();
                });
            }
        }
    }
}
