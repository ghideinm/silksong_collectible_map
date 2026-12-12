using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public partial class CollectibleMapPlugin
    {
        private bool _hasVerifiedCnFont;
        private int _fontRetryAttempts;
        private float _nextFontRetryTime;
        private Font _ownedOsFont;
        private const int MaxFontRetryAttempts = 10;

        private Font ResolveWorkingChineseFont()
        {
            static bool IsDynamicValid(Font f)
            {
                if (f == null || !f.dynamic) return false;
                try
                {
                    f.RequestCharactersInTexture("乡遗传感进显图击长椅", 16, FontStyle.Normal);
                    return f.GetCharacterInfo('椅', out _, 16, FontStyle.Normal);
                }
                catch
                {
                    return false;
                }
            }

            static int ScoreFontName(string name)
            {
                if (string.IsNullOrEmpty(name)) return -1;
                string u = name.ToUpperInvariant();
                if (u.Contains("LEGACY") || u.Contains("ARIAL") || u.Contains("DEJAVU")) return -100;
                if (u.Contains("LXGW") || u.Contains("WENKAI")) return 100;
                if (u.Contains("PINGFANG") || u.Contains("SOURCEHAN") || u.Contains("SOURCE HAN") ||
                    ((u.Contains("NOTOSANS") || u.Contains("NOTO SANS")) && (u.Contains("CJK") || u.Contains("SC") || u.Contains("CN") || u.Contains("HANS"))))
                    return 95;
                if (u.Contains("YAHEI") || u.Contains("MSYH") || name.Contains("雅黑")) return 92;
                if (u.Contains("DENGXIAN") || name.Contains("等线") || u.Contains("SIMHEI") || name.Contains("黑体")) return 86;
                if (u.Contains("SIMSUN") || u.Contains("FANGSONG") || u.Contains("KAITI") || name.Contains("宋体")) return 50;
                if (u.Contains("SC") || u.Contains("HANS") || u.Contains("CHS") || u.Contains("GB") || u.Contains("SIM")) return 85;
                if (u.Contains("CN") || u.Contains("ZH")) return 80;
                if (u.Contains("CJK") && !u.Contains("TC") && !u.Contains("JP") && !u.Contains("KR")) return 65;
                if (u.Contains("JHENGHEI") || u.Contains("TC") || u.Contains("HANT") || u.Contains("NOTOSERIF")) return 25;
                return 0;
            }

            var candidates = new List<Font>();
            try
            {
                foreach (var tmp in Resources.FindObjectsOfTypeAll<TMPro.TMP_FontAsset>())
                {
                    if (tmp == null) continue;
                    if (tmp.sourceFontFile != null) candidates.Add(tmp.sourceFontFile);
                    if (tmp.fallbackFontAssetTable != null)
                        foreach (var fb in tmp.fallbackFontAssetTable)
                            if (fb != null && fb.sourceFontFile != null) candidates.Add(fb.sourceFontFile);
                }
                foreach (var f in Resources.FindObjectsOfTypeAll<Font>())
                    if (f != null) candidates.Add(f);
            }
            catch (Exception ex)
            {
                Logger.LogDebug($"[真实地形地图] 扫描内存字体跳过: {ex.Message}");
            }

            Font best = null;
            int bestScore = 0;
            bool bestIsOwnedOs = false;
            foreach (var f in candidates)
            {
                int sc = ScoreFontName(f.name);
                if (sc > bestScore && IsDynamicValid(f))
                {
                    best = f;
                    bestScore = sc;
                }
            }

            if (best != null && bestScore >= 60)
            {
                Logger.LogInfo($"[真实地形地图] 命中最佳简体中文字体: {best.name} (score={bestScore})");
                return best;
            }

            // Probe OS-installed SC / LXGW fonts; deterministically destroy any rejected/superseded dynamic Font!
            try
            {
                string[] osFonts = Font.GetOSInstalledFontNames();
                if (osFonts != null)
                {
                    // Sort candidate names descending by score so we test highest-priority fonts first (fewer allocations)
                    var scored = new List<(string Name, int Score)>();
                    foreach (string name in osFonts)
                    {
                        int sc = ScoreFontName(name);
                        if (sc > bestScore) scored.Add((name, sc));
                    }
                    scored.Sort((a, b) => b.Score.CompareTo(a.Score));

                    for (int i = 0; i < scored.Count; i++)
                    {
                        if (scored[i].Score <= bestScore) break;
                        var f = Font.CreateDynamicFontFromOSFont(scored[i].Name, 16);
                        if (IsDynamicValid(f))
                        {
                            if (bestIsOwnedOs && best != null)
                                UnityEngine.Object.Destroy(best);
                            best = f;
                            bestScore = scored[i].Score;
                            bestIsOwnedOs = true;
                            break; // Sorted descending -> first valid hit is optimal!
                        }
                        if (f != null) UnityEngine.Object.Destroy(f);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogDebug($"[真实地形地图] 扫描系统字体跳过: {ex.Message}");
            }

            if (best != null)
            {
                if (bestIsOwnedOs)
                {
                    if (_ownedOsFont != null && _ownedOsFont != best)
                        UnityEngine.Object.Destroy(_ownedOsFont);
                    _ownedOsFont = best;
                }
                Logger.LogInfo($"[真实地形地图] 选用可用中文字体: {best.name} (score={bestScore})");
                return best;
            }

            return null;
        }

        private void EnsureFallbackToastGui()
        {
            if (_guiReady) return;

            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();

            Font f = _cnFont != null ? _cnFont : GUI.skin.font;
            _toastStyle = new GUIStyle(GUI.skin.label)
            {
                font = f,
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
            };
            _toastStyle.normal.textColor = new Color(0.98f, 0.96f, 0.91f, 1f);
            _guiReady = true;
        }

        private void UpdateNativeHudMetrics()
        {
            Camera hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            if (hudCam != null && hudCam.orthographic && hudCam.orthographicSize > 0.1f && hudCam.pixelRect.height > 10f)
            {
                Rect pr = hudCam.pixelRect;
                _hudPixelRectGui = new Rect(pr.x, Screen.height - pr.yMax, pr.width, pr.height);
                _hudPpu = pr.height / (2f * hudCam.orthographicSize);
                _uiScale = Mathf.Clamp(_hudPpu / RefHudPpu720p, 0.55f, 4.5f);
            }
            else
            {
                _hudPixelRectGui = new Rect(0f, 0f, Screen.width, Screen.height);
                _uiScale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.55f, 4.5f);
                _hudPpu = RefHudPpu720p * _uiScale;
            }

            float refW = 1280f * _uiScale;
            float refH = 720f * _uiScale;
            float rx = _hudPixelRectGui.x + (_hudPixelRectGui.width - refW) * 0.5f;
            float ry = _hudPixelRectGui.y + (_hudPixelRectGui.height - refH) * 0.5f;
            _hud16x9RectGui = new Rect(rx, ry, refW, refH);

            if (_guiReady && _toastStyle != null && Mathf.Abs(_uiScale - _appliedFontScale) > 0.015f)
            {
                _toastStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(15f * _uiScale));
                _appliedFontScale = _uiScale;
            }
        }

        private Rect GetNativeInventoryBorderRect()
        {
            Camera hudCam = GameCameras.instance != null ? GameCameras.instance.hudCamera : null;
            if (hudCam != null)
            {
                if (!_invBordersScanned)
                {
                    _invBordersScanned = true;
                    _cachedInvBorders.Clear();
                    Transform root = null;
                    if (_activeInvMgr != null)
                    {
                        root = _activeInvMgr.transform;
                        while (root.parent != null && !string.Equals(root.name, "Inventory", StringComparison.OrdinalIgnoreCase))
                            root = root.parent;
                    }
                    if (root == null)
                    {
                        var invGo = GameObject.Find("Inventory");
                        if (invGo != null) root = invGo.transform;
                    }
                    if (root != null)
                    {
                        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        {
                            if (r == null) continue;
                            string n = r.gameObject.name;
                            if (n == "Inv_Border_TopLeft" || n == "Inv_Border_TopRight" ||
                                n == "Inv_Border_BottomLeft" || n == "Inv_Border_BottomRight")
                            {
                                _cachedInvBorders.Add(r);
                            }
                        }
                    }
                }

                if (_cachedInvBorders.Count >= 2)
                {
                    float minX = float.MaxValue, minY = float.MaxValue;
                    float maxX = float.MinValue, maxY = float.MinValue;
                    int valid = 0;
                    for (int i = 0; i < _cachedInvBorders.Count; i++)
                    {
                        var r = _cachedInvBorders[i];
                        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                        var b = r.bounds;
                        if (b.size.sqrMagnitude < 0.001f) continue;
                        Vector3 sMin = hudCam.WorldToScreenPoint(b.min);
                        Vector3 sMax = hudCam.WorldToScreenPoint(b.max);
                        float x0 = Mathf.Min(sMin.x, sMax.x);
                        float x1 = Mathf.Max(sMin.x, sMax.x);
                        float y0 = Screen.height - Mathf.Max(sMin.y, sMax.y);
                        float y1 = Screen.height - Mathf.Min(sMin.y, sMax.y);
                        if (x0 < minX) minX = x0;
                        if (y0 < minY) minY = y0;
                        if (x1 > maxX) maxX = x1;
                        if (y1 > maxY) maxY = y1;
                        valid++;
                    }
                    float bw = maxX - minX;
                    float bh = maxY - minY;
                    if (valid >= 2 && bw > 200f * _uiScale && bh > 150f * _uiScale)
                    {
                        return new Rect(minX, minY, bw, bh);
                    }
                }
            }

            return new Rect(
                _hud16x9RectGui.x + _hud16x9RectGui.width * 0.064f,
                _hud16x9RectGui.y + _hud16x9RectGui.height * 0.090f,
                _hud16x9RectGui.width * 0.877f,
                _hud16x9RectGui.height * 0.808f
            );
        }

        private void DrawFallbackToast(string msg)
        {
            float s = _uiScale;
            float w = Mathf.Min(560f * s, _hudPixelRectGui.width - 40f * s);
            float h = Mathf.Round(34f * s);
            float border = Mathf.Max(1f, 1.2f * s);
            Rect r = new Rect(_hudPixelRectGui.x + (_hudPixelRectGui.width - w) * 0.5f, _hudPixelRectGui.y + 16f * s, w, h);
            DrawSolidRect(new Rect(r.x - border, r.y - border, r.width + border * 2f, r.height + border * 2f), new Color(1f, 0.82f, 0.30f, 0.80f));
            DrawSolidRect(r, new Color(0.06f, 0.09f, 0.15f, 0.94f));
            GUI.Label(r, msg, _toastStyle);
        }

        private void DrawSolidRect(Rect r, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(r, _whiteTex);
            GUI.color = prev;
        }
    }
}
