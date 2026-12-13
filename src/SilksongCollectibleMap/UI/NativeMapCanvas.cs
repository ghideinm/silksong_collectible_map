using System;
using System.Collections.Generic;
using System.Reflection;
using Coffee.UISoftMask;
using TeamCherry.NestedFadeGroup;
using UnityEngine;
using UnityEngine.UI;

namespace SilksongCollectibleMap
{
    public struct FullMapRenderParams
    {
        public Camera HudCam;
        public float HudPpu;
        public float UiScale;
        public Rect BorderRectGui;
        public InventoryMapManager ActiveInvMgr;
        public TerrainAssetStore Assets;
        public GameStateTracker Tracker;
        public PreviewCaptureService Previews;
        public float CamX;
        public float CamY;
        public float Zoom;
        public float IconSizePx;
        public bool IsChineseUi;
        public bool ShowZoneLabels;
        public bool ShowBottomHud;
        public bool ShowTechnicalSceneIds;
        public bool UsingMouseCursor;
        public Vector2 CursorLocalGui;
        public bool AllowBenchTp;
        public bool AllowIconTp;
        public bool AllowFreeTp;
        public bool RevealAllTerrain;
        public bool ShowUnvisitedCollectibles;
        public bool ShowScenePreviews;
        public HoverPreviewMode HoverMode;
        public bool ShowPinColorRings;
        public bool HighValuePinPulse;
        public bool HighlightUnexploredExits;
        public bool ShowRoomConnectors;
        public bool ShowBreadcrumbTrail;
        public List<TrailPoint> BreadcrumbTrail;
        public bool EnableWaypoint;
        public bool HasWaypoint;
        public float WaypointMx;
        public float WaypointMy;
        public float FadeMultiplier; // 1.0 normally; 1..0 during smooth ZoomOut cross-fade
        public bool Interactive;     // false during ZoomOut fade-out (hides hover card & bottom HUD)
        public Action OnCenterHero;
        public Action OnCycleReveal;
        public Action OnCycleTeleport;
        public Action OnSwitchVanilla;
    }

    public struct MinimapRenderParams
    {
        public Camera HudCam;
        public float HudPpu;
        public float UiScale;
        public TerrainAssetStore Assets;
        public GameStateTracker Tracker;
        public float MiniCamX;
        public float MiniCamY;
        public int CfgWidth;
        public int CfgHeight;
        public int CfgMarginX;
        public int CfgMarginY;
        public float CfgZoom;
        public float CfgOpacity;
        public MinimapAnchor Anchor;
        public MinimapFrameStyle FrameStyle;
        public MinimapMaskQuality MaskQuality;
        public bool IsChineseUi;
        public bool ShowTechnicalSceneIds;
        public bool ShowRoomProgress;
        public bool ShowPins;
        public bool ShowPinColorRings;
        public bool HighlightUnexploredExits;
        public bool ShowBreadcrumbTrail;
        public List<TrailPoint> BreadcrumbTrail;
        public bool HasWaypoint;
        public float WaypointMx;
        public float WaypointMy;
    }

    public struct FullMapFrameResult
    {
        public bool HasHoveredPin;
        public MapPinTarget HoveredPin;
        public RoomRecord HoveredRoom;
        public float HoveredWorldMx;
        public float HoveredWorldMy;
        public bool BottomHudConsumedClick;
    }

    /// <summary>
    /// Native HudCamera WorldSpace Canvas renderer for Full Map, Quick Map, Corner Minimap,
    /// Real-Render Hover Preview Card, Bottom HUD, Breadcrumb Trail, Unexplored Exits,
    /// Room Connectors, Category Color Rings, and Waypoint Compass.
    /// </summary>
    public sealed partial class NativeMapCanvas : IDisposable
    {
        private const int UiLayer = 5;

        private sealed class PinSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Halo;
            public Image Ring;
            public Image Icon;
            public Image CheckBadge;
        }

        private sealed class LabelSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Text Label;
        }

        private sealed class ImageSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Img;
        }

        private sealed class EdgeIndicatorSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Icon;
            public Image Arrow;
        }

        private sealed class OutlineBox
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Top;
            public Image Bottom;
            public Image Left;
            public Image Right;
            private float _lastThickness = -1f;
            private Color _lastColor = new Color(-1f, -1f, -1f, -1f);

            public void SetStyle(float thickness, Color color)
            {
                float t = Mathf.Max(1f, thickness);
                if (Mathf.Abs(t - _lastThickness) > 0.05f)
                {
                    _lastThickness = t;
                    Top.rectTransform.sizeDelta = new Vector2(0f, t);
                    Bottom.rectTransform.sizeDelta = new Vector2(0f, t);
                    Left.rectTransform.sizeDelta = new Vector2(t, 0f);
                    Right.rectTransform.sizeDelta = new Vector2(t, 0f);
                }
                if (!ColorApproxEqual(_lastColor, color))
                {
                    _lastColor = color;
                    Top.color = color;
                    Bottom.color = color;
                    Left.color = color;
                    Right.color = color;
                }
            }
        }

        private sealed class CornerBracketBox
        {
            public GameObject Root;
            public readonly Image[] Arms = new Image[8]; // 4 corners x 2 bars (H & V)
            private float _lastLen = -1f;
            private float _lastThick = -1f;
            private Color _lastColor = new Color(-1f, -1f, -1f, -1f);

            public void SetStyle(float length, float thickness, Color color)
            {
                float l = Mathf.Max(6f, length);
                float t = Mathf.Max(1.2f, thickness);
                if (Mathf.Abs(l - _lastLen) > 0.1f || Mathf.Abs(t - _lastThick) > 0.05f)
                {
                    _lastLen = l;
                    _lastThick = t;
                    for (int i = 0; i < 8; i++)
                    {
                        Arms[i].rectTransform.sizeDelta = (i % 2 == 0) ? new Vector2(l, t) : new Vector2(t, l);
                    }
                }
                if (!ColorApproxEqual(_lastColor, color))
                {
                    _lastColor = color;
                    for (int i = 0; i < 8; i++) Arms[i].color = color;
                }
            }
        }

        private sealed class TerrainViewportWidget
        {
            public RectTransform ViewportRect;
            public RectTransform FogMaskRect;
            public RawImage FogMaskImage;
            public SoftMask FogSoftMask;
            public bool SoftMaskAvailable;
            public bool SoftMaskEnabled = true;
            public readonly List<RawImage> TileImages = new List<RawImage>();
            public readonly List<SoftMaskable> TileMaskables = new List<SoftMaskable>();
            public RectTransform ConnectorsLayer;
            public readonly List<ImageSlot> ConnectorPool = new List<ImageSlot>();
            public RectTransform TrailLayer;
            public readonly List<ImageSlot> TrailPool = new List<ImageSlot>();
            public RectTransform ExitsLayer;
            public readonly List<ImageSlot> ExitPool = new List<ImageSlot>();
            public RectTransform LabelsLayer;
            public RectTransform PinsLayer;
            public readonly List<PinSlot> PinPool = new List<PinSlot>();
            public Image WaypointImage;
            public Image WaypointRing;
            public Image WaypointArrow;
            public readonly List<EdgeIndicatorSlot> EdgeIndicatorPool = new List<EdgeIndicatorSlot>();
            public OutlineBox HoverRing;
            public Image CocoonImage;
            public Image HornetImage;
            public Image CrosshairH;
            public Image CrosshairV;
            public int BoundTileVersion = -1;
            public float LastCamX = float.NaN;
            public float LastCamY = float.NaN;
            public float LastZoom = float.NaN;
            public float LastAlpha = float.NaN;
            public Vector2 LastVpSize = new Vector2(-1f, -1f);
            public int LastPinsVersion = -1;
        }

        private readonly GameObject _rootGo;
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private Sprite _ringSprite;
        private Sprite _glowDiscSprite;
        private Sprite _checkBadgeSprite;
        private Sprite _diamondSprite;
        private Sprite _arrowSprite;
        private Sprite _vignetteFlashSprite;

        // 4 native WorldSpace Canvases anchored to HudCamera
        private Canvas _fullCanvas;
        private CanvasGroup _fullGroup;
        private TerrainViewportWidget _fullViewport;
        private readonly List<LabelSlot> _zoneLabelPool = new List<LabelSlot>();
        private readonly List<LabelSlot> _panelLabelPool = new List<LabelSlot>();

        private Canvas _overlayCanvas;
        private CanvasGroup _overlayGroup;
        private Text _hoveredRoomText;
        private RectTransform _hoveredRoomRect;

        // Hover Preview Card (Full Snapshot Card OR Compact Tooltip)
        private GameObject _hoverCardGo;
        private RectTransform _hoverCardRect;
        private Image _hoverCardBg;
        private OutlineBox _hoverCardBorder;
        private RectTransform _hoverMediaBox;
        private RawImage _hoverSnapshotImg;
        private Image _hoverArtworkImg;
        private OutlineBox _hoverMediaBorder;
        private Image _hoverSmallIcon;
        private Text _hoverTitleText;
        private Text _hoverSceneText;
        private Text _hoverSubText;
        private Text _hoverHintText;

        // Bottom HUD strip (clean right-aligned concise buttons only)
        private GameObject _bottomHudGo;
        private RectTransform _bottomHudRect;
        private readonly RectTransform[] _bottomBtnRects = new RectTransform[4];
        private readonly Image[] _bottomBtnBgs = new Image[4];
        private readonly Text[] _bottomBtnTexts = new Text[4];
        private readonly string[] _bottomBtnCachedLabels = new string[4];
        private readonly float[] _bottomBtnCachedWidths = new float[4];
        private int _bottomBtnCachedFontSize = -1;
        private float _bottomBtnCachedScale = -1f;

        // Vanilla toggle return button, Toast banner (with optional progress bar) & soft radial Teleport arrival flash
        private GameObject _backBtnGo;
        private RectTransform _backBtnRect;
        private Text _backBtnText;

        private GameObject _toastGo;
        private RectTransform _toastRect;
        private OutlineBox _toastBorder;
        private Text _toastText;
        private Image _toastProgressFill;

        private Image _arrivalFlashImg;

        // Quick Map & Corner Minimap
        private Canvas _quickCanvas;
        private CanvasGroup _quickGroup;
        private TerrainViewportWidget _quickViewport;

        private Canvas _miniCanvas;
        private CanvasGroup _miniGroup;
        private RectTransform _miniFrameRect;
        private Image _miniBg;
        private OutlineBox _miniBorder;
        private CornerBracketBox _miniCornerBrackets;
        private TerrainViewportWidget _miniViewport;
        private RectTransform _miniCaptionBgRect;
        private Image _miniCaptionBg;
        private Text _miniCaptionText;
        private string _lastMiniCaptionText;
        private int _lastMiniCaptionFontSize = -1;
        private MinimapMaskQuality _lastMiniMaskQuality = MinimapMaskQuality.Balanced;

        private Font _font;
        private int _assetTileVersion;
        private NestedFadeGroupBase _cachedMapFade;
        private NestedFadeGroupBase _cachedBorderFade;
        private NestedFadeGroupBase _cachedSceneMapFade;
        private bool _fadeGroupsScanned;
        private static readonly FieldInfo InvSceneMapFadeFieldInfo = typeof(InventoryMapManager).GetField(
            "sceneMapFade",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public RectTransform FullViewportRect => _fullViewport?.ViewportRect;

        public NativeMapCanvas(Font initialFont)
        {
            _font = initialFont;
            _rootGo = new GameObject("SCM_NativeMapRoot");
            UnityEngine.Object.DontDestroyOnLoad(_rootGo);
            _rootGo.layer = UiLayer;

            BuildProceduralSprites();
            BuildFullMapCanvases();
            BuildQuickMapCanvas();
            BuildMinimapCanvas();
            HideAll();
        }

        public void SetFont(Font font)
        {
            if (font == null || font == _font) return;
            _font = font;
            _bottomBtnCachedFontSize = -1;
            ApplyFontRecursive(_rootGo.transform, font);
        }

        private static void ApplyFontRecursive(Transform t, Font f)
        {
            if (t == null) return;
            var txt = t.GetComponent<Text>();
            if (txt != null) txt.font = f;
            for (int i = 0; i < t.childCount; i++)
                ApplyFontRecursive(t.GetChild(i), f);
        }

        public void NotifyAssetsReloaded()
        {
            _assetTileVersion++;
            InvalidateViewport(_fullViewport);
            InvalidateViewport(_quickViewport);
            InvalidateViewport(_miniViewport);
        }

        private static void InvalidateViewport(TerrainViewportWidget w)
        {
            if (w == null) return;
            w.BoundTileVersion = -1;
            w.LastCamX = float.NaN;
            w.LastPinsVersion = -1;
        }

        public void ResetFadeGroupCache()
        {
            _fadeGroupsScanned = false;
            _cachedMapFade = null;
            _cachedBorderFade = null;
            _cachedSceneMapFade = null;
        }

        public void HideAll()
        {
            HideFullOverlayElements();
            if (_backBtnGo != null && _backBtnGo.activeSelf) _backBtnGo.SetActive(false);
            if (_toastGo != null && _toastGo.activeSelf) _toastGo.SetActive(false);
            if (_arrivalFlashImg != null && _arrivalFlashImg.gameObject.activeSelf) _arrivalFlashImg.gameObject.SetActive(false);
            if (_fullCanvas != null && _fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(false);
            if (_overlayCanvas != null && _overlayCanvas.gameObject.activeSelf) _overlayCanvas.gameObject.SetActive(false);
            if (_quickCanvas != null && _quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(false);
            if (_miniCanvas != null && _miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(false);
        }

        // =========================================================================
        // PROCEDURAL CRISP UI SPRITES (RINGS, GLOW, CHECKMARK, DIAMOND, COMPASS ARROW)
        // =========================================================================

        private Sprite RegisterSprite(Texture2D tex)
        {
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            _ownedTextures.Add(tex);
            _ownedSprites.Add(sp);
            return sp;
        }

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
            _ringSprite = RegisterSprite(ringTex);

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
            _glowDiscSprite = RegisterSprite(discTex);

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
            _checkBadgeSprite = RegisterSprite(chkTex);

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
            _diamondSprite = RegisterSprite(diaTex);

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
            _arrowSprite = RegisterSprite(arrTex);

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
            _vignetteFlashSprite = RegisterSprite(vigTex);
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
                w.FogSoftMask.softness = 0f;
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
            w.WaypointRing.sprite = _ringSprite;
            w.WaypointRing.gameObject.SetActive(false);

            w.WaypointImage = CreateSpriteImage(w.PinsLayer, "WaypointBeacon");
            w.WaypointImage.sprite = _diamondSprite;
            w.WaypointImage.gameObject.SetActive(false);

            if (withWaypointArrow)
            {
                w.WaypointArrow = CreateSpriteImage(w.PinsLayer, "WaypointArrow");
                w.WaypointArrow.sprite = _arrowSprite;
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

        private static void SyncCanvasToHudCamera(Canvas canvas, Camera hudCam, float zPos, float hudPpu, Vector2 worldOffset = default)
        {
            if (canvas == null || hudCam == null || hudPpu <= 1f) return;
            if (canvas.worldCamera != hudCam) canvas.worldCamera = hudCam;

            float invPpu = 1f / hudPpu;
            var rt = (RectTransform)canvas.transform;
            Vector3 cp = hudCam.transform.position;
            Vector3 targetPos = new Vector3(cp.x + worldOffset.x, cp.y + worldOffset.y, zPos);
            if ((rt.position - targetPos).sqrMagnitude > 1e-6f)
                rt.position = targetPos;
            if (rt.rotation != Quaternion.identity)
                rt.rotation = Quaternion.identity;

            Vector3 targetScale = new Vector3(invPpu, invPpu, 1f);
            if ((rt.localScale - targetScale).sqrMagnitude > 1e-10f)
                rt.localScale = targetScale;

            Vector2 targetSize = new Vector2(hudCam.pixelRect.width, hudCam.pixelRect.height);
            if ((rt.sizeDelta - targetSize).sqrMagnitude > 0.01f)
                rt.sizeDelta = targetSize;
        }

        private void EnsureTileImagesBound(TerrainViewportWidget w, TerrainAssetStore assets)
        {
            if (assets == null || !assets.IsLoaded) return;
            if (w.BoundTileVersion == _assetTileVersion && w.TileImages.Count == assets.Tiles.Count) return;

            for (int i = 0; i < w.TileImages.Count; i++)
            {
                if (w.TileImages[i] != null) UnityEngine.Object.Destroy(w.TileImages[i].gameObject);
            }
            w.TileImages.Clear();
            w.TileMaskables.Clear();

            w.FogMaskImage.texture = assets.FogMaskTexture;

            for (int i = 0; i < assets.Tiles.Count; i++)
            {
                var tile = assets.Tiles[i];
                var go = CreateUiChild(w.FogMaskRect, $"Tile_{tile.Row}_{tile.Col}");
                var ri = go.AddComponent<RawImage>();
                ri.texture = tile.Texture;
                ri.color = Color.white;
                ri.raycastTarget = false;
                SoftMaskable sm = null;
                if (w.SoftMaskAvailable)
                {
                    sm = go.AddComponent<SoftMaskable>();
                    sm.useStencil = false;
                    sm.enabled = w.SoftMaskEnabled;
                }
                w.TileImages.Add(ri);
                w.TileMaskables.Add(sm);
            }

            w.BoundTileVersion = _assetTileVersion;
            w.LastCamX = float.NaN;
        }

        private static void ApplySoftMaskMode(TerrainViewportWidget w, bool enableSoftMask, SoftMask.DownSamplingRate rate)
        {
            if (!w.SoftMaskAvailable || w.FogSoftMask == null) return;
            if (w.SoftMaskEnabled != enableSoftMask)
            {
                w.SoftMaskEnabled = enableSoftMask;
                w.FogSoftMask.enabled = enableSoftMask;
                w.FogMaskImage.enabled = enableSoftMask;
                for (int i = 0; i < w.TileMaskables.Count; i++)
                {
                    if (w.TileMaskables[i] != null) w.TileMaskables[i].enabled = enableSoftMask;
                }
                w.LastCamX = float.NaN;
            }
            if (enableSoftMask && w.FogSoftMask.downSamplingRate != rate)
            {
                w.FogSoftMask.downSamplingRate = rate;
            }
        }

        private bool UpdateTerrainTiles(TerrainViewportWidget w, TerrainAssetStore assets, float camX, float camY, float effZoom, float alpha)
        {
            EnsureTileImagesBound(w, assets);
            if (assets == null || !assets.IsLoaded || assets.Index == null) return false;

            Vector2 vpSize = w.ViewportRect.sizeDelta;
            bool dirty = float.IsNaN(w.LastCamX)
                || Mathf.Abs(camX - w.LastCamX) > 0.02f
                || Mathf.Abs(camY - w.LastCamY) > 0.02f
                || Mathf.Abs(effZoom - w.LastZoom) > 0.001f
                || Mathf.Abs(alpha - w.LastAlpha) > 0.005f
                || (vpSize - w.LastVpSize).sqrMagnitude > 0.25f;

            if (!dirty) return false;

            w.LastCamX = camX;
            w.LastCamY = camY;
            w.LastZoom = effZoom;
            w.LastAlpha = alpha;
            w.LastVpSize = vpSize;

            float imgW = assets.Index.ImgW;
            float imgH = assets.Index.ImgH;
            float halfW = (vpSize.x * 0.5f) / effZoom;
            float halfH = (vpSize.y * 0.5f) / effZoom;

            float cx0 = Mathf.Clamp(camX - halfW, 0f, imgW);
            float cy0 = Mathf.Clamp(camY - halfH, 0f, imgH);
            float cx1 = Mathf.Clamp(camX + halfW, 0f, imgW);
            float cy1 = Mathf.Clamp(camY + halfH, 0f, imgH);

            if (cx1 <= cx0 || cy1 <= cy0)
            {
                if (w.FogMaskRect.gameObject.activeSelf) w.FogMaskRect.gameObject.SetActive(false);
                return true;
            }

            if (!w.FogMaskRect.gameObject.activeSelf) w.FogMaskRect.gameObject.SetActive(true);
            float fcx = ((cx0 + cx1) * 0.5f - camX) * effZoom;
            float fcy = (camY - (cy0 + cy1) * 0.5f) * effZoom;
            float fw = (cx1 - cx0) * effZoom;
            float fh = (cy1 - cy0) * effZoom;

            SetRectIfChanged(w.FogMaskRect, new Vector2(fcx, fcy), new Vector2(fw, fh));
            if (w.FogMaskImage.texture != assets.FogMaskTexture)
                w.FogMaskImage.texture = assets.FogMaskTexture;
            w.FogMaskImage.uvRect = new Rect(cx0 / imgW, 1f - (cy1 / imgH), (cx1 - cx0) / imgW, (cy1 - cy0) / imgH);

            float clampedAlpha = Mathf.Clamp01(alpha);
            bool usingSoftMask = w.SoftMaskAvailable && w.SoftMaskEnabled && w.FogSoftMask != null;
            if (usingSoftMask)
            {
                w.FogSoftMask.alpha = clampedAlpha;
            }

            Color tileTint = usingSoftMask ? Color.white : new Color(1f, 1f, 1f, clampedAlpha);
            for (int i = 0; i < assets.Tiles.Count && i < w.TileImages.Count; i++)
            {
                var tile = assets.Tiles[i];
                var ri = w.TileImages[i];
                float tx0 = tile.X;
                float ty0 = tile.Y;
                float tx1 = tile.X + tile.W;
                float ty1 = tile.Y + tile.H;

                bool visible = tx1 > cx0 && tx0 < cx1 && ty1 > cy0 && ty0 < cy1;
                if (ri.gameObject.activeSelf != visible) ri.gameObject.SetActive(visible);
                if (!visible) continue;

                float tcx = ((tx0 + tx1) * 0.5f - camX) * effZoom;
                float tcy = (camY - (ty0 + ty1) * 0.5f) * effZoom;
                SetRectIfChanged(ri.rectTransform, new Vector2(tcx - fcx, tcy - fcy), new Vector2(tile.W * effZoom, tile.H * effZoom));
                SetColorIfChanged(ri, tileTint);
            }
            return true;
        }

        private static void UpdateRoomConnectors(TerrainViewportWidget w, GameStateTracker tracker, bool show, float camX, float camY, float effZoom, float s)
        {
            if (w.ConnectorsLayer == null) return;
            int used = 0;
            if (show && tracker.RoomConnectors.Count > 0)
            {
                Vector2 vp = w.ViewportRect.sizeDelta;
                float cullX = vp.x * 0.5f + 80f * s;
                float cullY = vp.y * 0.5f + 80f * s;
                float thick = Mathf.Max(1.2f, 1.8f * s);
                Color lineCol = new Color(0.76f, 0.90f, 1.00f, 0.42f);
                var edges = tracker.RoomConnectors;
                for (int i = 0; i < edges.Count; i++)
                {
                    var e = edges[i];
                    float ax = (e.Ax - camX) * effZoom;
                    float ay = (camY - e.Ay) * effZoom;
                    float bx = (e.Bx - camX) * effZoom;
                    float by = (camY - e.By) * effZoom;
                    if ((ax < -cullX && bx < -cullX) || (ax > cullX && bx > cullX) ||
                        (ay < -cullY && by < -cullY) || (ay > cullY && by > cullY))
                        continue;

                    float dx = bx - ax, dy = by - ay;
                    float len = Mathf.Sqrt(dx * dx + dy * dy);
                    if (len < 3f * s) continue;

                    var slot = AcquireImageSlot(w.ConnectorPool, w.ConnectorsLayer, "Conn", used++, null);
                    SetRectIfChanged(slot.Rect, new Vector2((ax + bx) * 0.5f, (ay + by) * 0.5f), new Vector2(len, thick));
                    slot.Rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
                    SetColorIfChanged(slot.Img, lineCol);
                }
            }
            HideUnusedImages(w.ConnectorPool, used);
        }

        private void UpdateBreadcrumbTrail(TerrainViewportWidget w, List<TrailPoint> trail, bool show, float camX, float camY, float effZoom, float dotBasePx, float alpha)
        {
            int used = 0;
            if (show && trail != null && trail.Count > 0)
            {
                Vector2 vp = w.ViewportRect.sizeDelta;
                float cullX = vp.x * 0.5f + 16f;
                float cullY = vp.y * 0.5f + 16f;
                int cnt = trail.Count;
                for (int i = 0; i < cnt; i++)
                {
                    var pt = trail[i];
                    float vx = (pt.Mx - camX) * effZoom;
                    float vy = (camY - pt.My) * effZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;

                    float frac = (float)(i + 1) / cnt; // 0..1 oldest -> newest
                    float sz = dotBasePx * Mathf.Lerp(0.65f, 1.30f, frac);
                    Color col = Color.Lerp(
                        new Color(0.75f, 0.85f, 1.00f, 0.25f * alpha),
                        new Color(1.00f, 0.90f, 0.58f, 0.92f * alpha),
                        frac);

                    var slot = AcquireImageSlot(w.TrailPool, w.TrailLayer, "Trail", used++, _glowDiscSprite);
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(sz, sz));
                    SetColorIfChanged(slot.Img, col);
                }
            }
            HideUnusedImages(w.TrailPool, used);
        }

        private void UpdateUnexploredExits(TerrainViewportWidget w, GameStateTracker tracker, bool show, float camX, float camY, float effZoom, float markerPx, float alpha, bool animatePulse)
        {
            int used = 0;
            if (show && tracker.UnexploredExits.Count > 0)
            {
                Vector2 vp = w.ViewportRect.sizeDelta;
                float cullX = vp.x * 0.5f + markerPx;
                float cullY = vp.y * 0.5f + markerPx;
                float pulse = animatePulse ? (1f + Mathf.Sin(Time.unscaledTime * 5.2f) * 0.18f) : 1f;
                float sz = markerPx * pulse;
                Color exitCol = new Color(0.35f, 0.96f, 1.00f, (animatePulse ? (0.72f + Mathf.Sin(Time.unscaledTime * 5.2f) * 0.22f) : 0.86f) * alpha);
                Color doorCol = new Color(1.00f, 0.80f, 0.32f, exitCol.a);

                var exits = tracker.UnexploredExits;
                for (int i = 0; i < exits.Count; i++)
                {
                    var ex = exits[i];
                    float vx = (ex.Mx - camX) * effZoom;
                    float vy = (camY - ex.My) * effZoom;
                    if (Mathf.Abs(vx) > cullX || Mathf.Abs(vy) > cullY) continue;

                    var slot = AcquireImageSlot(w.ExitPool, w.ExitsLayer, "Exit", used++, _diamondSprite);
                    SetRectIfChanged(slot.Rect, new Vector2(vx, vy), new Vector2(sz, sz));
                    SetColorIfChanged(slot.Img, ex.IsDoor ? doorCol : exitCol);
                }
            }
            HideUnusedImages(w.ExitPool, used);
        }

        private static void UpdateWaypointMarker(TerrainViewportWidget w, bool hasWaypoint, float wpMx, float wpMy, float camX, float camY, float effZoom, float sizePx, float alpha, bool clampEdgeArrow, bool animatePulse)
        {
            if (!hasWaypoint)
            {
                if (w.WaypointImage.gameObject.activeSelf) w.WaypointImage.gameObject.SetActive(false);
                if (w.WaypointRing.gameObject.activeSelf) w.WaypointRing.gameObject.SetActive(false);
                if (w.WaypointArrow != null && w.WaypointArrow.gameObject.activeSelf) w.WaypointArrow.gameObject.SetActive(false);
                return;
            }

            Vector2 vp = w.ViewportRect.sizeDelta;
            float halfW = vp.x * 0.5f;
            float halfH = vp.y * 0.5f;
            float vx = (wpMx - camX) * effZoom;
            float vy = (camY - wpMy) * effZoom;
            bool inside = Mathf.Abs(vx) <= halfW - 6f && Mathf.Abs(vy) <= halfH - 6f;

            float pulse = animatePulse ? (1f + Mathf.Sin(Time.unscaledTime * 5.5f) * 0.15f) : 1f;
            Color gold = new Color(1.00f, 0.86f, 0.30f, alpha);
            Color ringCol = new Color(1.00f, 0.78f, 0.22f, 0.85f * alpha);

            if (inside || !clampEdgeArrow)
            {
                bool vis = Mathf.Abs(vx) <= halfW + sizePx && Mathf.Abs(vy) <= halfH + sizePx;
                if (w.WaypointImage.gameObject.activeSelf != vis) w.WaypointImage.gameObject.SetActive(vis);
                if (w.WaypointRing.gameObject.activeSelf != vis) w.WaypointRing.gameObject.SetActive(vis);
                if (w.WaypointArrow != null && w.WaypointArrow.gameObject.activeSelf) w.WaypointArrow.gameObject.SetActive(false);
                if (vis)
                {
                    SetRectIfChanged(w.WaypointImage.rectTransform, new Vector2(vx, vy), new Vector2(sizePx, sizePx));
                    SetColorIfChanged(w.WaypointImage, gold);
                    float rsz = sizePx * 1.65f * pulse;
                    SetRectIfChanged(w.WaypointRing.rectTransform, new Vector2(vx, vy), new Vector2(rsz, rsz));
                    SetColorIfChanged(w.WaypointRing, ringCol);
                }
            }
            else
            {
                if (w.WaypointImage.gameObject.activeSelf) w.WaypointImage.gameObject.SetActive(false);
                if (w.WaypointRing.gameObject.activeSelf) w.WaypointRing.gameObject.SetActive(false);
                if (w.WaypointArrow != null)
                {
                    if (!w.WaypointArrow.gameObject.activeSelf) w.WaypointArrow.gameObject.SetActive(true);
                    float pad = sizePx * 0.75f;
                    float limX = Mathf.Max(8f, halfW - pad);
                    float limY = Mathf.Max(8f, halfH - pad);
                    float sx = Mathf.Abs(vx) > 0.001f ? limX / Mathf.Abs(vx) : float.MaxValue;
                    float sy = Mathf.Abs(vy) > 0.001f ? limY / Mathf.Abs(vy) : float.MaxValue;
                    float k = Mathf.Min(sx, sy);
                    float ax = vx * k;
                    float ay = vy * k;
                    float angleDeg = Mathf.Atan2(vy, vx) * Mathf.Rad2Deg - 90f; // arrow sprite points +Y
                    SetRectIfChanged(w.WaypointArrow.rectTransform, new Vector2(ax, ay), new Vector2(sizePx * 1.05f, sizePx * 1.05f));
                    w.WaypointArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                    SetColorIfChanged(w.WaypointArrow, gold);
                }
            }
        }

        private PinSlot AcquirePinSlot(TerrainViewportWidget w, int index)
        {
            while (w.PinPool.Count <= index)
            {
                var root = CreateUiChild(w.PinsLayer, $"Pin_{w.PinPool.Count}");
                var rt = root.GetComponent<RectTransform>();

                var haloGo = CreateUiChild(root.transform, "Halo");
                var halo = haloGo.AddComponent<Image>();
                halo.sprite = _glowDiscSprite;
                halo.color = new Color(0.02f, 0.02f, 0.03f, 0.55f);
                halo.raycastTarget = false;
                StretchFull(halo.rectTransform);

                var ringGo = CreateUiChild(root.transform, "Ring");
                var ring = ringGo.AddComponent<Image>();
                ring.sprite = _ringSprite;
                ring.raycastTarget = false;
                ring.gameObject.SetActive(false);

                var icon = CreateSpriteImage(root.transform, "Icon");
                StretchFull(icon.rectTransform);

                var chkGo = CreateUiChild(root.transform, "CheckBadge");
                var chk = chkGo.AddComponent<Image>();
                chk.sprite = _checkBadgeSprite;
                chk.raycastTarget = false;
                chk.gameObject.SetActive(false);

                w.PinPool.Add(new PinSlot { Root = root, Rect = rt, Halo = halo, Ring = ring, Icon = icon, CheckBadge = chk });
            }
            var slot = w.PinPool[index];
            if (!slot.Root.activeSelf) slot.Root.SetActive(true);
            return slot;
        }

        private static void HideUnusedPins(TerrainViewportWidget w, int usedCount)
        {
            for (int i = usedCount; i < w.PinPool.Count; i++)
            {
                if (w.PinPool[i].Root.activeSelf) w.PinPool[i].Root.SetActive(false);
            }
        }

        private static ImageSlot AcquireImageSlot(List<ImageSlot> pool, Transform parent, string prefix, int index, Sprite sprite)
        {
            while (pool.Count <= index)
            {
                var go = CreateUiChild(parent, $"{prefix}_{pool.Count}");
                var img = go.AddComponent<Image>();
                img.raycastTarget = false;
                if (sprite != null) img.sprite = sprite;
                pool.Add(new ImageSlot { Root = go, Rect = go.GetComponent<RectTransform>(), Img = img });
            }
            var slot = pool[index];
            if (!slot.Root.activeSelf) slot.Root.SetActive(true);
            return slot;
        }

        private static void HideUnusedImages(List<ImageSlot> pool, int usedCount)
        {
            for (int i = usedCount; i < pool.Count; i++)
            {
                if (pool[i].Root.activeSelf) pool[i].Root.SetActive(false);
            }
        }

        private LabelSlot AcquireLabelSlot(List<LabelSlot> pool, Transform parent, string prefix, int index, FontStyle style, TextAnchor align, bool withShadow)
        {
            while (pool.Count <= index)
            {
                var go = CreateUiChild(parent, $"{prefix}_{pool.Count}");
                var txt = CreateText(go, 14, style, align, Color.white, richText: false);
                if (withShadow) AddShadow(go);
                pool.Add(new LabelSlot { Root = go, Rect = go.GetComponent<RectTransform>(), Label = txt });
            }
            var slot = pool[index];
            if (!slot.Root.activeSelf) slot.Root.SetActive(true);
            return slot;
        }

        private static void HideUnusedLabels(List<LabelSlot> pool, int usedCount)
        {
            for (int i = usedCount; i < pool.Count; i++)
            {
                if (pool[i].Root.activeSelf) pool[i].Root.SetActive(false);
            }
        }

        private EdgeIndicatorSlot AcquireEdgeIndicator(TerrainViewportWidget w, int index)
        {
            while (w.EdgeIndicatorPool.Count <= index)
            {
                var root = CreateUiChild(w.PinsLayer, $"EdgeInd_{w.EdgeIndicatorPool.Count}");
                var rt = root.GetComponent<RectTransform>();

                var bgGo = CreateUiChild(root.transform, "Bg");
                var bg = bgGo.AddComponent<Image>();
                bg.sprite = _glowDiscSprite;
                bg.color = new Color(0.02f, 0.03f, 0.05f, 0.82f);
                bg.raycastTarget = false;

                var icon = CreateSpriteImage(root.transform, "Icon");
                var arrow = CreateSpriteImage(root.transform, "Arrow");
                arrow.sprite = _arrowSprite;

                w.EdgeIndicatorPool.Add(new EdgeIndicatorSlot { Root = root, Rect = rt, Bg = bg, Icon = icon, Arrow = arrow });
            }
            var slot = w.EdgeIndicatorPool[index];
            if (!slot.Root.activeSelf) slot.Root.SetActive(true);
            return slot;
        }

        private static void HideUnusedEdgeIndicators(TerrainViewportWidget w, int usedCount)
        {
            for (int i = usedCount; i < w.EdgeIndicatorPool.Count; i++)
            {
                if (w.EdgeIndicatorPool[i].Root.activeSelf) w.EdgeIndicatorPool[i].Root.SetActive(false);
            }
        }

        private void TryAddOffscreenEdgeIndicator(
            TerrainViewportWidget w,
            ref int used,
            float targetMx,
            float targetMy,
            Sprite iconSprite,
            Color arrowTint,
            float camX,
            float camY,
            float effZoom,
            float s)
        {
            if (iconSprite == null) return;
            Vector2 vp = w.ViewportRect.sizeDelta;
            float halfW = vp.x * 0.5f;
            float halfH = vp.y * 0.5f;
            float vx = (targetMx - camX) * effZoom;
            float vy = (camY - targetMy) * effZoom;

            // Only show when target is outside the current viewport
            if (Mathf.Abs(vx) <= halfW - 10f * s && Mathf.Abs(vy) <= halfH - 10f * s) return;

            float pad = 26f * s;
            float limX = Mathf.Max(20f, halfW - pad);
            float limY = Mathf.Max(20f, halfH - pad);
            float sx = Mathf.Abs(vx) > 0.001f ? limX / Mathf.Abs(vx) : float.MaxValue;
            float sy = Mathf.Abs(vy) > 0.001f ? limY / Mathf.Abs(vy) : float.MaxValue;
            float k = Mathf.Min(sx, sy);
            float ex = vx * k;
            float ey = vy * k;

            float dirLen = Mathf.Sqrt(vx * vx + vy * vy);
            float nx = dirLen > 1e-4f ? vx / dirLen : 0f;
            float ny = dirLen > 1e-4f ? vy / dirLen : 1f;
            float angleDeg = Mathf.Atan2(ny, nx) * Mathf.Rad2Deg - 90f;

            float iconSz = 22f * s;
            float arrSz = 12f * s;
            float arrOff = iconSz * 0.66f;

            var slot = AcquireEdgeIndicator(w, used++);
            SetRectIfChanged(slot.Rect, new Vector2(ex, ey), new Vector2(iconSz * 1.6f, iconSz * 1.6f));
            SetRectIfChanged(slot.Bg.rectTransform, Vector2.zero, new Vector2(iconSz * 1.45f, iconSz * 1.45f));
            if (slot.Icon.sprite != iconSprite) slot.Icon.sprite = iconSprite;
            SetColorIfChanged(slot.Icon, new Color(1f, 1f, 1f, 0.96f));
            SetRectIfChanged(slot.Icon.rectTransform, Vector2.zero, new Vector2(iconSz, iconSz));

            SetRectIfChanged(slot.Arrow.rectTransform, new Vector2(nx * arrOff, ny * arrOff), new Vector2(arrSz, arrSz));
            slot.Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            SetColorIfChanged(slot.Arrow, arrowTint);
        }

        private static void UpdateHeroAndCocoon(TerrainViewportWidget w, GameStateTracker tracker, float camX, float camY, float effZoom, float heroSize, float alpha, bool pulseHornet)
        {
            Vector2 vp = w.ViewportRect.sizeDelta;
            float halfW = vp.x * 0.5f + heroSize;
            float halfH = vp.y * 0.5f + heroSize;

            if (tracker.TryGetCocoonMapPos(out float cmx, out float cmy) && tracker.CocoonSprite != null)
            {
                float vx = (cmx - camX) * effZoom;
                float vy = (camY - cmy) * effZoom;
                bool vis = Mathf.Abs(vx) <= halfW && Mathf.Abs(vy) <= halfH;
                if (w.CocoonImage.gameObject.activeSelf != vis) w.CocoonImage.gameObject.SetActive(vis);
                if (vis)
                {
                    float cs = heroSize * 1.35f;
                    if (w.CocoonImage.sprite != tracker.CocoonSprite) w.CocoonImage.sprite = tracker.CocoonSprite;
                    SetColorIfChanged(w.CocoonImage, new Color(1f, 1f, 1f, alpha));
                    SetRectIfChanged(w.CocoonImage.rectTransform, new Vector2(vx, vy), new Vector2(cs, cs));
                }
            }
            else if (w.CocoonImage.gameObject.activeSelf)
            {
                w.CocoonImage.gameObject.SetActive(false);
            }

            if (tracker.TryGetHeroMapPos(out float hmx, out float hmy, out _) && tracker.HornetSprite != null)
            {
                float vx = (hmx - camX) * effZoom;
                float vy = (camY - hmy) * effZoom;
                bool vis = Mathf.Abs(vx) <= halfW && Mathf.Abs(vy) <= halfH;
                if (w.HornetImage.gameObject.activeSelf != vis) w.HornetImage.gameObject.SetActive(vis);
                if (vis)
                {
                    float hs = pulseHornet ? heroSize * (1f + Mathf.Sin(Time.unscaledTime * 4.5f) * 0.06f) : heroSize;
                    if (w.HornetImage.sprite != tracker.HornetSprite) w.HornetImage.sprite = tracker.HornetSprite;
                    SetColorIfChanged(w.HornetImage, new Color(1f, 1f, 1f, alpha));
                    SetRectIfChanged(w.HornetImage.rectTransform, new Vector2(vx, vy), new Vector2(hs, hs));
                }
            }
            else if (w.HornetImage.gameObject.activeSelf)
            {
                w.HornetImage.gameObject.SetActive(false);
            }
        }

        private float ReadNativeInventoryFadeAlpha(InventoryMapManager activeInvMgr)
        {
            if (!_fadeGroupsScanned)
            {
                _fadeGroupsScanned = true;
                Transform root = null;
                if (activeInvMgr != null)
                {
                    root = activeInvMgr.transform;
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
                    foreach (var nfg in root.GetComponentsInChildren<NestedFadeGroupBase>(true))
                    {
                        if (nfg == null) continue;
                        if (nfg.gameObject.name == "Map" && _cachedMapFade == null) _cachedMapFade = nfg;
                        else if (nfg.gameObject.name == "Border" && _cachedBorderFade == null) _cachedBorderFade = nfg;
                    }
                }
                if (activeInvMgr != null && _cachedSceneMapFade == null)
                {
                    _cachedSceneMapFade = InvSceneMapFadeFieldInfo?.GetValue(activeInvMgr) as NestedFadeGroupBase;
                }
            }

            float a = 1f;
            if (_cachedMapFade != null) a *= Mathf.Clamp01(_cachedMapFade.AlphaSelf);
            if (_cachedBorderFade != null) a *= Mathf.Clamp01(_cachedBorderFade.AlphaSelf);
            if (_cachedSceneMapFade != null) a *= Mathf.Clamp01(_cachedSceneMapFade.AlphaSelf);
            return a;
        }

        private void HideFullOverlayElements()
        {
            if (_hoverCardGo != null && _hoverCardGo.activeSelf) _hoverCardGo.SetActive(false);
            if (_bottomHudGo != null && _bottomHudGo.activeSelf) _bottomHudGo.SetActive(false);
            if (_hoveredRoomText != null && _hoveredRoomText.gameObject.activeSelf) _hoveredRoomText.gameObject.SetActive(false);
        }

        // =========================================================================
        // DIRTY-CHECKED UI SETTERS & FACTORY PRIMITIVES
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

        public void Dispose()
        {
            if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
            for (int i = 0; i < _ownedSprites.Count; i++)
                if (_ownedSprites[i] != null) UnityEngine.Object.Destroy(_ownedSprites[i]);
            _ownedSprites.Clear();
            for (int i = 0; i < _ownedTextures.Count; i++)
                if (_ownedTextures[i] != null) UnityEngine.Object.Destroy(_ownedTextures[i]);
            _ownedTextures.Clear();
            GC.SuppressFinalize(this);
        }
    }
}
