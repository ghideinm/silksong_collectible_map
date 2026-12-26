using System;
using Coffee.UISoftMask;
using UnityEngine;
using UnityEngine.UI;

namespace SilksongCollectibleMap
{
    public sealed partial class NativeMapCanvas
    {
        private void BuildProceduralSprites()
        {
            // 1. Smooth 32x32 ring for category halos & waypoint pulse
            const int S = 32;
            var ringTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float r = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    float dist = Mathf.Abs(r - 13.0f);
                    float a = Mathf.Clamp01(1.85f - dist * 0.85f);
                    ringTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            ringTex.Apply();
            _ringSprite = RegisterSprite(ringTex, "SCM_Ring");

            // 2. Soft 32x32 radial glow disc for silk breadcrumbs & high-value pulse halo
            var discTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float r = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / 14.5f;
                    float a = Mathf.Clamp01(1f - r);
                    discTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            discTex.Apply();
            _glowDiscSprite = RegisterSprite(discTex, "SCM_GlowDisc");

            // 3. Crisp 24x24 emerald checkmark badge for collected items
            const int C = 24;
            var chkTex = new Texture2D(C, C, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float ch = (C - 1) * 0.5f;
            Color greenBg = new Color(0.11f, 0.68f, 0.42f, 0.96f);
            Color greenEdge = new Color(0.03f, 0.22f, 0.12f, 1f);
            for (int y = 0; y < C; y++)
            {
                for (int x = 0; x < C; x++)
                {
                    float r = Mathf.Sqrt((x - ch) * (x - ch) + (y - ch) * (y - ch));
                    if (r > 11.2f) { chkTex.SetPixel(x, y, Color.clear); continue; }
                    // Checkmark segments in normalized [-1,1] space
                    float nx = (x - ch) / 9f;
                    float ny = (y - ch) / 9f;
                    float d1 = DistToSegment(nx, ny, -0.52f, 0.02f, -0.14f, -0.38f);
                    float d2 = DistToSegment(nx, ny, -0.14f, -0.38f, 0.56f, 0.42f);
                    if (Mathf.Min(d1, d2) < 0.19f) chkTex.SetPixel(x, y, Color.white);
                    else if (r > 9.4f) chkTex.SetPixel(x, y, greenEdge);
                    else chkTex.SetPixel(x, y, greenBg);
                }
            }
            chkTex.Apply();
            _checkBadgeSprite = RegisterSprite(chkTex, "SCM_CheckBadge");

            // 4. Crisp 24x24 diamond for unexplored exits & waypoint beacon
            var diaTex = new Texture2D(C, C, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < C; y++)
            {
                for (int x = 0; x < C; x++)
                {
                    float d = Mathf.Abs(x - ch) + Mathf.Abs(y - ch);
                    if (d <= 7.2f) diaTex.SetPixel(x, y, Color.white);
                    else if (d <= 10.2f) diaTex.SetPixel(x, y, new Color(0.08f, 0.09f, 0.14f, 0.92f));
                    else diaTex.SetPixel(x, y, Color.clear);
                }
            }
            diaTex.Apply();
            _diamondSprite = RegisterSprite(diaTex, "SCM_Diamond");

            // 5. Crisp 24x24 upward-pointing compass arrow (rotated at runtime toward waypoint)
            var arrTex = new Texture2D(C, C, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < C; y++)
            {
                for (int x = 0; x < C; x++)
                {
                    float nx = (x - ch) / 10f;
                    float ny = (y - ch) / 10f; // +1 is tip (up)
                    bool inside = ny <= 0.88f && ny >= -0.72f && Mathf.Abs(nx) <= (0.88f - ny) * 0.52f
                        && !(ny < -0.25f && Mathf.Abs(nx) < (-0.25f - ny) * 0.85f);
                    arrTex.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }
            arrTex.Apply();
            _arrowSprite = RegisterSprite(arrTex, "SCM_Arrow");

            // 6. Soft 64x64 radial screen-edge vignette for gentle silk teleport arrival flash
            const int V = 64;
            var vigTex = new Texture2D(V, V, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float vh = (V - 1) * 0.5f;
            for (int y = 0; y < V; y++)
            {
                for (int x = 0; x < V; x++)
                {
                    float nx = (x - vh) / vh;
                    float ny = (y - vh) / vh;
                    float edge = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
                    float rad = Mathf.Sqrt(nx * nx + ny * ny) * 0.72f;
                    float d = Mathf.Clamp01(Mathf.Lerp(rad, edge, 0.45f));
                    float a = Mathf.Clamp01((d - 0.52f) / 0.48f);
                    a = a * a * 0.65f;
                    vigTex.SetPixel(x, y, new Color(1f, 0.96f, 0.80f, a));
                }
            }
            vigTex.Apply();
            _vignetteFlashSprite = RegisterSprite(vigTex, "SCM_VignetteFlash");
        }

        private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            float t = lenSq > 1e-6f ? Mathf.Clamp01((wx * vx + wy * vy) / lenSq) : 0f;
            float dx = px - (ax + t * vx);
            float dy = py - (ay + t * vy);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static Color GetCategoryRingColor(string cat, bool isBench)
        {
            if (isBench) return new Color(1.00f, 0.84f, 0.34f, 0.95f);
            return cat switch
            {
                "core" => new Color(1.00f, 0.30f, 0.48f, 0.96f),
                "relic" => new Color(0.76f, 0.48f, 1.00f, 0.95f),
                "flea" => new Color(0.24f, 0.94f, 0.58f, 0.96f),
                "rosary" => new Color(1.00f, 0.62f, 0.22f, 0.90f),
                "shards" => new Color(0.32f, 0.80f, 1.00f, 0.90f),
                "quest" => new Color(1.00f, 0.90f, 0.44f, 0.96f),
                "wish" => new Color(1.00f, 0.72f, 0.24f, 0.96f),
                "fishing" => new Color(0.24f, 0.86f, 0.96f, 0.94f),
                "poi" => new Color(0.76f, 0.90f, 1.00f, 0.92f),
                "marker" => new Color(0.95f, 0.80f, 0.46f, 0.92f),
                "cocoon" => new Color(0.92f, 0.96f, 1.00f, 0.96f),
                _ => new Color(0.90f, 0.88f, 0.82f, 0.85f),
            };
        }

        // =========================================================================
        // CANVAS & VIEWPORT CONSTRUCTION
        // =========================================================================

        private Canvas CreateWorldCanvas(string name, string sortingLayer, int sortingOrder, out CanvasGroup group)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_rootGo.transform, false);
            go.layer = UiLayer;

            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            c.overrideSorting = true;
            c.sortingLayerName = sortingLayer;
            c.sortingOrder = sortingOrder;

            group = go.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            return c;
        }

        private TerrainViewportWidget CreateViewportWidget(
            Transform parent,
            string name,
            bool withLabelsAndCrosshair,
            bool withConnectors,
            bool withWaypointArrow,
            SoftMask.DownSamplingRate maskDownSampling)
        {
            var w = new TerrainViewportWidget();

            var vpGo = CreateUiChild(parent, name);
            w.ViewportRect = vpGo.GetComponent<RectTransform>();
            vpGo.AddComponent<RectMask2D>();

            if (withLabelsAndCrosshair)
            {
                w.CrossFadeBackdrop = CreateSolidImage(vpGo.transform, "CrossFadeBackdrop", new Color(0.02f, 0.024f, 0.035f, 1f));
                StretchFull(w.CrossFadeBackdrop.rectTransform);
                w.CrossFadeBackdrop.gameObject.SetActive(false);
            }

            var fogGo = CreateUiChild(vpGo.transform, "FogMask");
            w.FogMaskRect = fogGo.GetComponent<RectTransform>();
            w.FogMaskImage = fogGo.AddComponent<RawImage>();
            w.FogMaskImage.color = Color.white;
            w.FogMaskImage.raycastTarget = false;

            try
            {
                w.FogSoftMask = fogGo.AddComponent<SoftMask>();
                w.FogSoftMask.showMaskGraphic = false;
                w.FogSoftMask.downSamplingRate = maskDownSampling;
                w.FogSoftMask.alpha = 1f;
                // Keep softness = 1f so Coffee.UISoftMask preserves the full linear 0..1 Alpha8 fog gradient
                // (softness = 0f clamps every non-zero alpha pixel to 1.0, causing binary clipping!).
                w.FogSoftMask.softness = 1f;
                w.SoftMaskAvailable = true;
                w.SoftMaskEnabled = true;
            }
            catch
            {
                w.FogMaskImage.enabled = false;
                w.FogSoftMask = null;
                w.SoftMaskAvailable = false;
                w.SoftMaskEnabled = false;
            }

            if (withConnectors)
            {
                var conGo = CreateUiChild(vpGo.transform, "ConnectorsLayer");
                w.ConnectorsLayer = conGo.GetComponent<RectTransform>();
                StretchFull(w.ConnectorsLayer);
            }

            var barGo = CreateUiChild(vpGo.transform, "BarriersLayer");
            w.BarriersLayer = barGo.GetComponent<RectTransform>();
            StretchFull(w.BarriersLayer);

            var trailGo = CreateUiChild(vpGo.transform, "TrailLayer");
            w.TrailLayer = trailGo.GetComponent<RectTransform>();
            StretchFull(w.TrailLayer);

            var exitsGo = CreateUiChild(vpGo.transform, "ExitsLayer");
            w.ExitsLayer = exitsGo.GetComponent<RectTransform>();
            StretchFull(w.ExitsLayer);

            if (withLabelsAndCrosshair)
            {
                var lblGo = CreateUiChild(vpGo.transform, "LabelsLayer");
                w.LabelsLayer = lblGo.GetComponent<RectTransform>();
                StretchFull(w.LabelsLayer);
            }

            var pinGo = CreateUiChild(vpGo.transform, "PinsLayer");
            w.PinsLayer = pinGo.GetComponent<RectTransform>();
            StretchFull(w.PinsLayer);

            w.HoverRing = CreateOutlineBox(w.PinsLayer, "HoverRing");
            w.HoverRing.Rect.anchorMin = new Vector2(0.5f, 0.5f);
            w.HoverRing.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            w.HoverRing.Rect.pivot = new Vector2(0.5f, 0.5f);
            w.HoverRing.Root.SetActive(false);

            w.WaypointRing = CreateSpriteImage(w.PinsLayer, "WaypointRing");
            SafeSetSprite(w.WaypointRing, _ringSprite, "WaypointRing");
            w.WaypointRing.gameObject.SetActive(false);

            w.WaypointImage = CreateSpriteImage(w.PinsLayer, "WaypointBeacon");
            SafeSetSprite(w.WaypointImage, _diamondSprite, "WaypointBeacon");
            w.WaypointImage.gameObject.SetActive(false);

            if (withWaypointArrow)
            {
                w.WaypointArrow = CreateSpriteImage(w.PinsLayer, "WaypointArrow");
                SafeSetSprite(w.WaypointArrow, _arrowSprite, "WaypointArrow");
                w.WaypointArrow.gameObject.SetActive(false);
            }

            w.CocoonImage = CreateSpriteImage(w.PinsLayer, "Cocoon");
            w.CocoonImage.gameObject.SetActive(false);

            w.HornetImage = CreateSpriteImage(w.PinsLayer, "Hornet");
            w.HornetImage.gameObject.SetActive(false);

            if (withLabelsAndCrosshair)
            {
                w.CrosshairH = CreateSolidImage(w.PinsLayer, "CrossH", Color.white);
                w.CrosshairV = CreateSolidImage(w.PinsLayer, "CrossV", Color.white);
                w.CrosshairH.gameObject.SetActive(false);
                w.CrosshairV.gameObject.SetActive(false);
            }

            return w;
        }

        // =========================================================================
        // PER-FRAME SYNC HELPERS & SHARED OVERLAY LAYER RENDERERS
        // =========================================================================

        private static bool ColorApproxEqual(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.004f
                && Mathf.Abs(a.g - b.g) < 0.004f
                && Mathf.Abs(a.b - b.b) < 0.004f
                && Mathf.Abs(a.a - b.a) < 0.004f;
        }

        private static void SetColorIfChanged(Graphic g, Color c)
        {
            if (!ColorApproxEqual(g.color, c)) g.color = c;
        }

        private static void SetTextIfChanged(Text t, string value)
        {
            if (!string.Equals(t.text, value, StringComparison.Ordinal)) t.text = value;
        }

        private static void SetFontSizeIfChanged(Text t, int size)
        {
            if (t.fontSize != size) t.fontSize = size;
        }

        private static void SetRectIfChanged(RectTransform rt, Vector2 pos, Vector2 size)
        {
            if ((rt.anchoredPosition - pos).sqrMagnitude > 0.01f) rt.anchoredPosition = pos;
            if ((rt.sizeDelta - size).sqrMagnitude > 0.01f) rt.sizeDelta = size;
        }

        private static GameObject CreateUiChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = UiLayer;
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            return go;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Image CreateSolidImage(Transform parent, string name, Color color)
        {
            var go = CreateUiChild(parent, name);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Image CreateSpriteImage(Transform parent, string name)
        {
            var go = CreateUiChild(parent, name);
            var img = go.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private Text CreateText(GameObject go, int fontSize, FontStyle style, TextAnchor align, Color color, bool richText)
        {
            var t = go.AddComponent<Text>();
            t.font = _font != null ? _font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.supportRichText = richText;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private static void AddShadow(GameObject go)
        {
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0.02f, 0.03f, 0.05f, 0.92f);
            sh.effectDistance = new Vector2(1.4f, -1.4f);
        }

        private static OutlineBox CreateOutlineBox(Transform parent, string name)
        {
            var root = CreateUiChild(parent, name);
            var rt = root.GetComponent<RectTransform>();
            StretchFull(rt);

            Image MakeBar(string bn, Vector2 min, Vector2 max, Vector2 pivot)
            {
                var bgo = CreateUiChild(root.transform, bn);
                var brt = bgo.GetComponent<RectTransform>();
                brt.anchorMin = min;
                brt.anchorMax = max;
                brt.pivot = pivot;
                brt.anchoredPosition = Vector2.zero;
                brt.sizeDelta = Vector2.zero;
                var img = bgo.AddComponent<Image>();
                img.raycastTarget = false;
                return img;
            }

            return new OutlineBox
            {
                Root = root,
                Rect = rt,
                Top = MakeBar("T", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f)),
                Bottom = MakeBar("B", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f)),
                Left = MakeBar("L", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f)),
                Right = MakeBar("R", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f)),
            };
        }

        private static CornerBracketBox CreateCornerBracketBox(Transform parent, string name)
        {
            var root = CreateUiChild(parent, name);
            var rt = root.GetComponent<RectTransform>();
            StretchFull(rt);

            var box = new CornerBracketBox { Root = root };
            Vector2[] corners =
            {
                new Vector2(0f, 1f), // TL
                new Vector2(1f, 1f), // TR
                new Vector2(0f, 0f), // BL
                new Vector2(1f, 0f), // BR
            };
            for (int c = 0; c < 4; c++)
            {
                for (int hv = 0; hv < 2; hv++)
                {
                    var ago = CreateUiChild(root.transform, $"Corner_{c}_{hv}");
                    var art = ago.GetComponent<RectTransform>();
                    art.anchorMin = corners[c];
                    art.anchorMax = corners[c];
                    art.pivot = corners[c];
                    art.anchoredPosition = Vector2.zero;
                    var img = ago.AddComponent<Image>();
                    img.raycastTarget = false;
                    box.Arms[c * 2 + hv] = img;
                }
            }
            return box;
        }

    }
}
