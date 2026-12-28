using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private static bool IsKeyBound(InControl.PlayerAction action, InControl.Key key)
        {
            if (action == null)
                return false;
            var bindings = action.Bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                if (bindings[i] is InControl.KeyBindingSource kbs)
                {
                    var combo = kbs.Control;
                    for (int j = 0; j < combo.IncludeCount; j++)
                    {
                        if (combo.GetInclude(j) == key)
                            return true;
                    }
                }
            }
            return false;
        }

        private static float ReadRightStickY(HeroActions actions)
        {
            float ry = 0f;
            if (actions != null)
            {
                float stickY = actions.RightStick.Y;
                float splitY = actions.RsUp.Value - actions.RsDown.Value;
                ry = Mathf.Abs(splitY) > Mathf.Abs(stickY) ? splitY : stickY;
            }
            if (Mathf.Abs(ry) < 0.05f && InControl.InputManager.ActiveDevice != null)
            {
                float devY = InControl.InputManager.ActiveDevice.RightStickY.Value;
                if (Mathf.Abs(devY) > Mathf.Abs(ry))
                    ry = devY;
            }
            return ry;
        }

        private static void ReadDualSticks(out Vector2 leftStick, out Vector2 rightStick)
        {
            leftStick = Vector2.zero;
            rightStick = Vector2.zero;
            var active = InControl.InputManager.ActiveDevice;
            if (active != null && active.IsAttached)
            {
                leftStick = active.LeftStick.Vector;
                rightStick = active.RightStick.Vector;
                if (leftStick.sqrMagnitude > 0.01f || rightStick.sqrMagnitude > 0.01f)
                    return;
            }

            var devices = InControl.InputManager.Devices;
            if (devices != null)
            {
                for (int i = 0; i < devices.Count; i++)
                {
                    var dev = devices[i];
                    if (dev == null || !dev.IsAttached) continue;
                    Vector2 l = dev.LeftStick.Vector;
                    Vector2 r = dev.RightStick.Vector;
                    if (l.sqrMagnitude > 0.01f || r.sqrMagnitude > 0.01f)
                    {
                        leftStick = l;
                        rightStick = r;
                        return;
                    }
                }
            }
        }

        private void HandleFullMapControls()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            var actions = InputHandler.Instance?.inputActions;

            // Read pure gamepad analog sticks for symmetric Dual-Stick Pinch (Real Terrain -> Vanilla Map, #27)
            ReadDualSticks(out Vector2 dualLs, out Vector2 dualRs);
            bool dualPinchIntent = MapOverrideRules.IsDualStickPinchIntent(dualLs.x, dualRs.x);
            bool dualPinch = MapOverrideRules.IsDualStickPinch(dualLs.x, dualLs.y, dualRs.x, dualRs.y);
            bool dualReleased = MapOverrideRules.IsDualStickReleased(dualLs.x, dualRs.x);

            // Pan with Left Stick / D-Pad / player-bound movement keys (MoveVector) + Arrow Keys fallback.
            // Note: do NOT hardcode KeyCode.A/S/D/W here because default Silksong binds A=Cast/Cancel (Zoom Out) and S/D to skills.
            Vector2 move = Vector2.zero;
            bool usedNonMouseInput = false;
            if (!dualPinchIntent && actions != null)
            {
                Vector2 sv = actions.MoveVector.Vector;
                if (sv.sqrMagnitude > 0.04f)
                {
                    move = sv;
                    usedNonMouseInput = true;
                }
            }
            if (!dualPinchIntent && move.sqrMagnitude <= 0.04f)
            {
                if (Input.GetKey(KeyCode.LeftArrow)) { move.x -= 1f; usedNonMouseInput = true; }
                if (Input.GetKey(KeyCode.RightArrow)) { move.x += 1f; usedNonMouseInput = true; }
                if (Input.GetKey(KeyCode.UpArrow)) { move.y += 1f; usedNonMouseInput = true; }
                if (Input.GetKey(KeyCode.DownArrow)) { move.y -= 1f; usedNonMouseInput = true; }
            }

            if (move.sqrMagnitude > 0.01f)
            {
                float panSpeed = (620f * _panSpeedMult.Value) / Mathf.Max(0.18f, _zoom);
                _camX += move.x * panSpeed * dt;
                _camY -= move.y * panSpeed * dt;
                _hasSavedCamera = true;
            }

            // Zoom with Right Stick Y (suppressed during dual-stick pinch) or +/- keys
            float ry = dualPinchIntent ? 0f : ReadRightStickY(actions);
            float zoomInput = 0f;
            if (Mathf.Abs(ry) > 0.12f)
            {
                zoomInput += ry * 1.8f;
                usedNonMouseInput = true;
            }
            bool keyPlus = Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus);
            bool keyMinus = Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus);
            if (keyPlus) { zoomInput += 1.6f; usedNonMouseInput = true; }
            if (keyMinus) { zoomInput -= 1.6f; usedNonMouseInput = true; }
            if (dualPinchIntent) usedNonMouseInput = true;

            bool wasAtMinZoom = _zoom <= MapOverrideRules.MinRealMapZoom + 0.002f;
            if (Mathf.Abs(zoomInput) > 0.01f)
            {
                _zoom = Mathf.Clamp(
                    _zoom * Mathf.Pow(2.0f, zoomInput * _zoomSpeedMult.Value * dt),
                    MapOverrideRules.MinRealMapZoom,
                    MapOverrideRules.MaxRealMapZoom);
                _hasSavedCamera = true;
                if (zoomInput > 0.01f)
                {
                    _zoomOutHoldAccum = 0f;
                    _zoomOutWheelTicks = 0;
                }
            }

            // Center on Hornet (Space or MenuSuper — skip Space if remapped to MenuSubmit or firing Submit on same frame)
            bool submitDownNow = actions != null && actions.MenuSubmit.WasPressed;
            bool submitHeldNow = actions != null && actions.MenuSubmit.IsPressed;
            bool spaceBoundToSubmit = actions != null && IsKeyBound(actions.MenuSubmit, InControl.Key.Space);
            if (FullMapGestureRules.ShouldTriggerCenterOnHero(
                Input.GetKeyDown(KeyCode.Space),
                actions != null && actions.MenuSuper.WasPressed,
                submitDownNow || submitHeldNow,
                spaceBoundToSubmit))
            {
                usedNonMouseInput = true;
                CenterCameraOnHero(keepZoom: true);
            }

            bool markerMenuActive = IsVanillaMarkerMenuActive();
            bool menuCancelPressed = actions != null && actions.MenuCancel.WasPressed;
            bool gesturesBlocked = FullMapGestureRules.ShouldBlockFullMapGestures(
                markerMenuActive,
                menuCancelPressed,
                Time.unscaledTime - _mapOpenedTime);

            // Layer switch Real Terrain -> Vanilla Hand-Drawn Map:
            // - Controller: symmetric Dual-Stick Pinch (Left Stick right + Right Stick left for 0.35s, any zoom level, #27)
            // - Keyboard: sustained '-' key overscroll at MinRealMapZoom (0.52s); Mouse: 4-notch wheel-down overscroll
            if (gesturesBlocked || IsCrossFadingInFullRealMap() || Time.unscaledTime < _layerSwitchCooldownUntil)
            {
                if (!keyMinus)
                    _requireZoomOutRelease = false;
                if (dualReleased)
                    _requireDualStickRelease = false;
                _zoomOutHoldAccum = 0f;
                _dualStickPinchAccum = 0f;
            }
            else if (MapOverrideRules.AdvanceDualStickGesture(
                dualPinch,
                dualReleased,
                dt,
                ref _dualStickPinchAccum,
                ref _requireDualStickRelease))
            {
                SetFullMapEffectiveVanilla(useVanilla: true, fromVanillaZoomIn: false);
                return;
            }
            else if (MapOverrideRules.AdvanceZoomOutHoldOverscroll(
                wasAtMinZoom ? _zoom : 1f,
                keyMinus,
                dt,
                ref _zoomOutHoldAccum,
                ref _requireZoomOutRelease))
            {
                SetFullMapEffectiveVanilla(useVanilla: true, fromVanillaZoomIn: false);
                return;
            }

            // Same-frame MenuCancel (B / Esc) or active vanilla MapMarkerMenu immediately aborts any in-progress gesture (#21)
            if (menuCancelPressed || markerMenuActive)
            {
                ResetFullMapGestureState();
            }

            // Custom Waypoint Beacon at crosshair: B or Controller Taunt (R3 / Right Stick Click)
            if (FullMapGestureRules.ShouldTriggerWaypoint(
                _enableRightClickWaypoint.Value,
                Input.GetKeyDown(KeyCode.B),
                actions != null && actions.Taunt.WasPressed,
                gesturesBlocked))
            {
                usedNonMouseInput = true;
                _pendingControlWaypoint = true;
            }

            _camX = Mathf.Clamp(_camX, 0f, _assets.Index.ImgW);
            _camY = Mathf.Clamp(_camY, 0f, _assets.Index.ImgH);

            // Unified Confirm Gesture for Keyboard Enter & MenuSubmit (Controller A / bound Submit, plus Z fallback only when Z is bound to Submit/Jump):
            // - Short press & release -> Teleport / Progressive Multi-Tap Unlock / Vanilla MapMarkerMenu on empty space
            // - Hold (>= 0.65s) -> Radial mist-parting charge to cycle fog mode (#21)
            if (!gesturesBlocked && !_confirmHeldByMouse)
            {
                bool allowFallbackZ = FullMapGestureRules.ShouldAllowFallbackConfirmKeyZ(
                    actions != null,
                    actions != null && (IsKeyBound(actions.MenuSubmit, InControl.Key.Z) || IsKeyBound(actions.Jump, InControl.Key.Z)),
                    menuCancelPressed || (actions != null && actions.MenuCancel.IsPressed));
                bool enterDown = Input.GetKeyDown(KeyCode.Return);
                bool zDown = allowFallbackZ && Input.GetKeyDown(KeyCode.Z);
                bool submitDown = submitDownNow;
                bool enterHeld = Input.GetKey(KeyCode.Return);
                bool zHeld = allowFallbackZ && Input.GetKey(KeyCode.Z);
                bool submitHeld = submitHeldNow;

                if (enterDown || zDown || submitDown)
                    usedNonMouseInput = true;

                if (!_confirmHeld && (enterDown || zDown || submitDown))
                {
                    _confirmHeld = true;
                    _confirmHeldByMouse = false;
                    _confirmHeldByEnter = enterDown;
                    _confirmHeldByZ = !enterDown && zDown;
                    _confirmHoldStartTime = Time.unscaledTime;
                    _confirmHoldConsumed = false;
                }
                else if (_confirmHeld)
                {
                    bool stillDown = _confirmHeldByEnter
                        ? enterHeld
                        : (_confirmHeldByZ ? (zHeld || submitHeld) : submitHeld);
                    if (stillDown)
                    {
                        if (!_confirmHoldConsumed && FullMapGestureRules.IsFogHoldComplete(Time.unscaledTime - _confirmHoldStartTime))
                        {
                            CompleteFogHoldCycle();
                        }
                    }
                    else
                    {
                        if (!_confirmHoldConsumed)
                        {
                            _pendingShortConfirm = true;
                            _pendingShortConfirmFromEnter = _confirmHeldByEnter;
                        }
                        _confirmHeld = false;
                        _confirmHeldByEnter = false;
                        _confirmHeldByZ = false;
                        _confirmHoldConsumed = false;
                    }
                }
            }

            if (usedNonMouseInput)
            {
                SwitchToControllerCursorMode();
            }
        }

        private void HandleFullMapMousePanAndZoom(
            Rect borderRectGui,
            out Vector2 cursorLocalGui,
            out bool clickedOnMap,
            out bool rightClickedOnMap)
        {
            clickedOnMap = false;
            rightClickedOnMap = false;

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

            if (!_mouseInit || Time.unscaledTime < _cursorUnlockSettleUntil)
            {
                _lastMousePos = mp;
                _prevDragMouse = mp;
                _mouseInit = true;
            }
            else if (Vector2.Distance(mp, _lastMousePos) > 4.0f * s)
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
            bool markerMenuActive = IsVanillaMarkerMenuActive();

            // Mouse wheel zoom centered on cursor (+ 4-notch overscroll at min zoom -> Vanilla Hand-Drawn Map, #18)
            float scrollY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scrollY) > 0.01f && viewRect.Contains(mp))
            {
                _usingMouseCursor = true;
                _lastMousePos = mp;
                bool wasAtMinZoom = _zoom <= MapOverrideRules.MinRealMapZoom + 0.002f;
                float step = Mathf.Pow(1.18f, _zoomSpeedMult.Value);
                float factor = scrollY > 0f ? step : 1f / step;
                float lx = cursorLocalGui.x;
                float ly = cursorLocalGui.y;
                float wx = (lx - viewRect.width * 0.5f) / effZoom + _camX;
                float wy = (ly - viewRect.height * 0.5f) / effZoom + _camY;
                _zoom = Mathf.Clamp(_zoom * factor, MapOverrideRules.MinRealMapZoom, MapOverrideRules.MaxRealMapZoom);
                float newEffZoom = _zoom * s;
                _camX = Mathf.Clamp(wx - (lx - viewRect.width * 0.5f) / newEffZoom, 0f, _assets.Index.ImgW);
                _camY = Mathf.Clamp(wy - (ly - viewRect.height * 0.5f) / newEffZoom, 0f, _assets.Index.ImgH);
                _hasSavedCamera = true;

                if (scrollY > 0.01f)
                {
                    _zoomOutWheelTicks = 0;
                    _zoomOutHoldAccum = 0f;
                }
                else if (wasAtMinZoom
                    && !markerMenuActive
                    && !IsCrossFadingInFullRealMap()
                    && Time.unscaledTime >= _layerSwitchCooldownUntil
                    && MapOverrideRules.RegisterZoomOutWheelOverscroll(_zoom, Time.unscaledTime, ref _zoomOutWheelTicks, ref _lastZoomOutWheelTime))
                {
                    SetFullMapEffectiveVanilla(useVanilla: true, fromVanillaZoomIn: false);
                    return;
                }
            }

            if (Input.GetMouseButtonDown(1) && viewRect.Contains(mp))
            {
                _usingMouseCursor = true;
                _lastMousePos = mp;
                rightClickedOnMap = true;
            }

            if (Input.GetMouseButtonDown(0) && viewRect.Contains(mp))
            {
                _usingMouseCursor = true;
                _lastMousePos = mp;
                _dragging = true;
                _dragStartMouse = mp;
                _prevDragMouse = mp;
                _dragMoved = false;

                if (!markerMenuActive && (Time.unscaledTime - _mapOpenedTime > FullMapGestureRules.MapOpenInputCooldownSeconds))
                {
                    _confirmHeld = true;
                    _confirmHeldByMouse = true;
                    _confirmHeldByEnter = false;
                    _confirmHoldStartTime = Time.unscaledTime;
                    _confirmHoldConsumed = false;
                }
            }
            else if (Input.GetMouseButton(0) && _dragging)
            {
                Vector2 delta = mp - _prevDragMouse;
                _prevDragMouse = mp;
                if (Vector2.Distance(mp, _dragStartMouse) > 5f * s)
                {
                    _dragMoved = true;
                    // Moving into drag immediately cancels any fog-hold charge so panning never triggers fog cycling
                    if (_confirmHeldByMouse)
                    {
                        _confirmHeld = false;
                        _confirmHeldByMouse = false;
                        _confirmHoldConsumed = false;
                    }
                }
                if (delta.sqrMagnitude > 0.001f)
                {
                    _camX = Mathf.Clamp(_camX - delta.x / effZoom, 0f, _assets.Index.ImgW);
                    _camY = Mathf.Clamp(_camY - delta.y / effZoom, 0f, _assets.Index.ImgH);
                    _hasSavedCamera = true;
                }

                // Stationary Left-Click hold -> Radial mist-parting fog cycle
                if (!_dragMoved && _confirmHeld && _confirmHeldByMouse && !_confirmHoldConsumed && !markerMenuActive)
                {
                    if (FullMapGestureRules.IsFogHoldComplete(Time.unscaledTime - _confirmHoldStartTime))
                    {
                        CompleteFogHoldCycle();
                    }
                }
            }
            else if (Input.GetMouseButtonUp(0) && _dragging)
            {
                _dragging = false;
                bool consumed = _confirmHoldConsumed;
                if (_confirmHeldByMouse)
                {
                    _confirmHeld = false;
                    _confirmHeldByMouse = false;
                    _confirmHoldConsumed = false;
                }
                if (!_dragMoved && !consumed)
                    clickedOnMap = true;
            }
        }

        private Color GetNextFogModeAccentColor()
        {
            if (!_revealAllTerrain.Value && !_showUnvisitedCollectibles.Value)
                return new Color(0.36f, 0.90f, 1.00f, 1f); // Cyan: Reveal collectibles in owned zones
            if (!_revealAllTerrain.Value && _showUnvisitedCollectibles.Value)
                return new Color(1.00f, 0.88f, 0.44f, 1f); // Gold: Full map reveal
            return new Color(0.76f, 0.80f, 0.92f, 1f);     // Mist silver-blue: Back to vanilla rules
        }

        private void CompleteFogHoldCycle()
        {
            _fogPulseColor = GetNextFogModeAccentColor();
            _fogPulseEndTime = Time.unscaledTime + 0.35f;
            _confirmHoldConsumed = true;
            CycleRevealMode();
        }

        private void CycleRevealMode()
        {
            bool zh = IsChineseUi;
            if (!_revealAllTerrain.Value && !_showUnvisitedCollectibles.Value)
            {
                _showUnvisitedCollectibles.Value = true;
                _teleport.ShowToast(MapLocale.T(zh, "Fog Mode: Show Collectibles in Owned Zones", "显示模式：获得区域地图即全区显示收集物"), 1.8f);
            }
            else if (!_revealAllTerrain.Value && _showUnvisitedCollectibles.Value)
            {
                _revealAllTerrain.Value = true;
                _ignoreZoneMapForCollectibles.Value = true;
                _ignoreVanillaBenchPin.Value = true;
                _teleport.ShowToast(MapLocale.T(zh, "Fog Mode: Full Map Reveal", "显示模式：全图上帝透视"), 1.8f);
            }
            else
            {
                _revealAllTerrain.Value = false;
                _showUnvisitedCollectibles.Value = false;
                _ignoreZoneMapForCollectibles.Value = false;
                _ignoreVanillaBenchPin.Value = false;
                _teleport.ShowToast(MapLocale.T(zh, "Fog Mode: Vanilla Rules (Visited Rooms)", "显示模式：默认原版规则（进房才显收集物）"), 1.8f);
            }
            RefreshGameStateNow();
        }

        private void HandleFullMapShortConfirm(bool fromMouseOrEnter)
        {
            if (_hasHoveredPin)
            {
                bool canTp = _hoveredPin.IsBench ? IsBenchTeleportEffective() : IsIconTeleportEffective();
                if (canTp)
                {
                    _unlockTapState = default;
                    ExecuteHoveredPinTeleport();
                    return;
                }

                TeleportUnlockTier tier = _hoveredPin.IsBench ? TeleportUnlockTier.Bench : TeleportUnlockTier.Icon;
                HandleLockedTeleportMultiTap(tier);
                return;
            }

            if (_hoveredRoom != null)
            {
                if (IsFreeTeleportEffective())
                {
                    _unlockTapState = default;
                    ExecuteFreeDropTeleport();
                    return;
                }

                if (fromMouseOrEnter)
                {
                    HandleLockedTeleportMultiTap(TeleportUnlockTier.FreeDrop);
                    return;
                }
            }

            // Short MenuSubmit (Controller A / Keyboard Z) on empty space when Free-Drop is locked -> open native 5-color MapMarkerMenu!
            if (!fromMouseOrEnter)
            {
                TryOpenVanillaMarkerMenuFromShortConfirm();
            }
        }

        private void HandleLockedTeleportMultiTap(TeleportUnlockTier tier)
        {
            bool zh = IsChineseUi;
            MultiTapUnlockResult res = FullMapGestureRules.RegisterLockedTeleportTap(ref _unlockTapState, tier, Time.unscaledTime);
            string tierNameZh = tier switch
            {
                TeleportUnlockTier.Bench => "长椅传送",
                TeleportUnlockTier.Icon => "收集物传送",
                TeleportUnlockTier.FreeDrop => "任意空降",
                _ => "传送",
            };
            string tierNameEn = tier switch
            {
                TeleportUnlockTier.Bench => "Bench Teleport",
                TeleportUnlockTier.Icon => "Icon Teleport",
                TeleportUnlockTier.FreeDrop => "Free Drop",
                _ => "Teleport",
            };

            if (res.Outcome == MultiTapUnlockOutcome.Unlocked)
            {
                switch (tier)
                {
                    case TeleportUnlockTier.Bench:
                        _sessionUnlockBenchTeleport = true;
                        break;
                    case TeleportUnlockTier.Icon:
                        _sessionUnlockIconTeleport = true;
                        break;
                    case TeleportUnlockTier.FreeDrop:
                        _sessionUnlockFreeTeleport = true;
                        break;
                }

                _teleport.ShowToast(MapLocale.T(zh,
                    $"{tierNameEn} unlocked for this session (permanent toggle in F1)",
                    $"已临时解锁{tierNameZh}（本次游戏有效，永久开启请见 F1）"), 2.6f);
            }
            else if (res.Outcome == MultiTapUnlockOutcome.Hint)
            {
                _teleport.ShowToast(MapLocale.T(zh,
                    $"{tierNameEn} locked — tap Confirm {res.RemainingTaps} more time{(res.RemainingTaps > 1 ? "s" : "")} to unlock",
                    $"{tierNameZh}未开启 — 再连按 {res.RemainingTaps} 次确认临时解锁"), 1.8f);
            }
        }

        private void TryOpenVanillaMarkerMenuFromShortConfirm()
        {
            if (_activeInvMgr == null) return;
            if (GameReflection.InvMapMarkerMenu?.GetValue(_activeInvMgr) is MapMarkerMenu mm && mm != null)
            {
                try
                {
                    _allowVanillaMarkerMenuOpenBypass = true;
                    GameReflection.MapMarkerMenuOpen?.Invoke(mm, null);
                }
                catch
                {
                    // Ignore if vanilla marker menu cannot open in current state
                }
                finally
                {
                    _allowVanillaMarkerMenuOpenBypass = false;
                }
            }
        }

        private void ExecuteHoveredPinTeleport()
        {
            _teleport.RequestTeleport(_hoveredPin, _teleportInvulnSec.Value, () =>
            {
                _anyInventoryOpen = false;
                _fullMapOpen = false;
                _quickMapOpen = false;
                _zoomOutFadeEndTime = 0f;
                _fullLayerFadeInStartTime = -10f;
                _fullLayerFadeOutStartTime = -10f;
                _dragging = false;
                ResetFullMapGestureState();
                RestoreFullMapCursorState();
                _nativeCanvas?.HideAll();
                RestoreVanillaVisuals();
            });
        }

        private void ExecuteFreeDropTeleport()
        {
            bool zh = IsChineseUi;
            float lx = Mathf.Clamp((_hoveredWorldMx + _assets.Index.Ox) - _hoveredRoom.Rx, 2f, _hoveredRoom.Tw - 2f);
            float ly = Mathf.Clamp(((_assets.Index.ImgH - _hoveredWorldMy) + _assets.Index.Oy) - _hoveredRoom.Ry, 2f, _hoveredRoom.Th - 2f);
            string roomTitle = MapLocale.RoomDisplayName(zh, _hoveredRoom, false);
            var freeTarget = new MapPinTarget
            {
                IsBench = false,
                RawScene = _hoveredRoom.RawScene,
                SceneLower = _hoveredRoom.SceneLower,
                EntryGate = _hoveredRoom.EntryGate,
                Title = MapLocale.T(zh, $"Free Drop · {roomTitle}", $"自由空降 · {roomTitle}"),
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
                _zoomOutFadeEndTime = 0f;
                _fullLayerFadeInStartTime = -10f;
                _fullLayerFadeOutStartTime = -10f;
                _dragging = false;
                ResetFullMapGestureState();
                RestoreFullMapCursorState();
                _nativeCanvas?.HideAll();
                RestoreVanillaVisuals();
            });
        }
    }
}
