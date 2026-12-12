using System;
using System.Collections.Generic;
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
        public bool ShowZoneLabels;
        public bool UsingMouseCursor;
        public Vector2 CursorLocalGui;
        public bool AllowBenchTp;
        public bool AllowIconTp;
        public bool AllowFreeTp;
        public bool RevealAllTerrain;
        public bool ShowUnvisitedCollectibles;
        public bool ShowScenePreviews;
        public Action OnCenterHero;
        public Action OnCycleReveal;
        public Action OnCycleTeleport;
        public Action OnSwitchVanilla;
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
    /// and the Real-Render Hover Preview Card + Bottom HUD.
    /// Places the Full Map behind Silksong's native Inv_Border_* (sortingOrder 50 vs 101)
    /// so white silk filigree, Map title, and Zoom Out prompts naturally float ON TOP of the map,
    /// while synchronizing alpha with Silksong's NestedFadeGroup for smooth open/close fades.
    /// </summary>
    public sealed partial class NativeMapCanvas : IDisposable
    {
        private const int UiLayer = 5;

        private sealed class PinSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Halo;
            public Image Icon;
        }

        private sealed class LabelSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Text Label;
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

        private sealed class TerrainViewportWidget
        {
            public RectTransform ViewportRect;
            public RectTransform FogMaskRect;
            public RawImage FogMaskImage;
            public SoftMask FogSoftMask;
            public bool SoftMaskAvailable;
            public readonly List<RawImage> TileImages = new List<RawImage>();
            public RectTransform LabelsLayer;
            public RectTransform PinsLayer;
            public readonly List<PinSlot> PinPool = new List<PinSlot>();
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

        // 4 native WorldSpace Canvases anchored to HudCamera
        private Canvas _fullCanvas;
        private CanvasGroup _fullGroup;
        private TerrainViewportWidget _fullViewport;
        private readonly List<LabelSlot> _zoneZhPool = new List<LabelSlot>();
        private readonly List<LabelSlot> _zoneEnPool = new List<LabelSlot>();
        private readonly List<LabelSlot> _panelLabelPool = new List<LabelSlot>();

        private Canvas _overlayCanvas;
        private CanvasGroup _overlayGroup;
        private Text _hoveredRoomText;
        private RectTransform _hoveredRoomRect;

        // Hover Preview Card (Real Room Snapshot OR HD Object Artwork)
        private GameObject _hoverCardGo;
        private RectTransform _hoverCardRect;
        private Image _hoverCardBg;
        private OutlineBox _hoverCardBorder;
        private RectTransform _hoverMediaBox;
        private RawImage _hoverSnapshotImg;
        private Image _hoverArtworkImg;
        private Image _hoverMediaBadgeBg;
        private Text _hoverMediaBadgeText;
        private OutlineBox _hoverMediaBorder;
        private Image _hoverSmallIcon;
        private Text _hoverTitleText;
        private Text _hoverSceneText;
        private Text _hoverSubText;
        private Text _hoverHintText;

        // Bottom HUD strip (directly under native Inv_Border_*)
        private GameObject _bottomHudGo;
        private RectTransform _bottomHudRect;
        private Text _bottomStatsText;
        private readonly RectTransform[] _bottomBtnRects = new RectTransform[4];
        private readonly Image[] _bottomBtnBgs = new Image[4];
        private readonly Text[] _bottomBtnTexts = new Text[4];
        private readonly string[] _bottomBtnCachedLabels = new string[4];
        private readonly float[] _bottomBtnCachedWidths = new float[4];
        private int _bottomBtnCachedFontSize = -1;
        private float _bottomBtnCachedScale = -1f;

        // Vanilla toggle return button
        private GameObject _backBtnGo;
        private RectTransform _backBtnRect;
        private Text _backBtnText;

        // Toast banner
        private GameObject _toastGo;
        private RectTransform _toastRect;
        private OutlineBox _toastBorder;
        private Text _toastText;

        // Quick Map & Corner Minimap
        private Canvas _quickCanvas;
        private CanvasGroup _quickGroup;
        private TerrainViewportWidget _quickViewport;

        private Canvas _miniCanvas;
        private CanvasGroup _miniGroup;
        private RectTransform _miniFrameRect;
        private Image _miniBg;
        private OutlineBox _miniBorder;
        private TerrainViewportWidget _miniViewport;
        private RectTransform _miniCaptionBgRect;
        private Image _miniCaptionBg;
        private Text _miniCaptionText;
        private string _lastMiniCaptionScene;
        private int _lastMiniCaptionFontSize = -1;

        private Font _font;
        private int _assetTileVersion;
        private NestedFadeGroupBase _cachedMapFade;
        private NestedFadeGroupBase _cachedBorderFade;
        private bool _fadeGroupsScanned;

        public RectTransform FullViewportRect => _fullViewport?.ViewportRect;

        public NativeMapCanvas(Font initialFont)
        {
            _font = initialFont;
            _rootGo = new GameObject("SCM_NativeMapRoot");
            UnityEngine.Object.DontDestroyOnLoad(_rootGo);
            _rootGo.layer = UiLayer;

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
        }

        public void HideAll()
        {
            HideFullOverlayElements();
            if (_backBtnGo != null && _backBtnGo.activeSelf) _backBtnGo.SetActive(false);
            if (_toastGo != null && _toastGo.activeSelf) _toastGo.SetActive(false);
            if (_fullCanvas != null && _fullCanvas.gameObject.activeSelf) _fullCanvas.gameObject.SetActive(false);
            if (_overlayCanvas != null && _overlayCanvas.gameObject.activeSelf) _overlayCanvas.gameObject.SetActive(false);
            if (_quickCanvas != null && _quickCanvas.gameObject.activeSelf) _quickCanvas.gameObject.SetActive(false);
            if (_miniCanvas != null && _miniCanvas.gameObject.activeSelf) _miniCanvas.gameObject.SetActive(false);
        }

        // =========================================================================
        // CANVAS CONSTRUCTION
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

        private TerrainViewportWidget CreateViewportWidget(Transform parent, string name, bool withLabelsAndCrosshair, SoftMask.DownSamplingRate maskDownSampling)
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
            }
            catch
            {
                // Graceful fallback if SoftMask shader/component is unavailable in a future patch
                w.FogMaskImage.enabled = false;
                w.FogSoftMask = null;
                w.SoftMaskAvailable = false;
            }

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
            w.HoverRing.Root.SetActive(false);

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
        // PER-FRAME SYNC HELPERS (DIRTY-CHECKED TO AVOID UNNECESSARY CANVAS REBUILDS)
        // =========================================================================

        private static void SyncCanvasToHudCamera(Canvas canvas, Camera hudCam, float zPos, float hudPpu)
        {
            if (canvas == null || hudCam == null || hudPpu <= 1f) return;
            if (canvas.worldCamera != hudCam) canvas.worldCamera = hudCam;

            float invPpu = 1f / hudPpu;
            var rt = (RectTransform)canvas.transform;
            Vector3 cp = hudCam.transform.position;
            Vector3 targetPos = new Vector3(cp.x, cp.y, zPos);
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

            w.FogMaskImage.texture = assets.FogMaskTexture;

            for (int i = 0; i < assets.Tiles.Count; i++)
            {
                var tile = assets.Tiles[i];
                var go = CreateUiChild(w.FogMaskRect, $"Tile_{tile.Row}_{tile.Col}");
                var ri = go.AddComponent<RawImage>();
                ri.texture = tile.Texture;
                ri.color = Color.white;
                ri.raycastTarget = false;
                if (w.SoftMaskAvailable)
                {
                    var sm = go.AddComponent<SoftMaskable>();
                    sm.useStencil = false;
                }
                w.TileImages.Add(ri);
            }

            w.BoundTileVersion = _assetTileVersion;
            w.LastCamX = float.NaN;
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
            if (w.SoftMaskAvailable && w.FogSoftMask != null)
            {
                w.FogSoftMask.alpha = clampedAlpha;
            }

            Color tileTint = w.SoftMaskAvailable ? Color.white : new Color(1f, 1f, 1f, clampedAlpha);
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

        private PinSlot AcquirePinSlot(TerrainViewportWidget w, int index)
        {
            while (w.PinPool.Count <= index)
            {
                var root = CreateUiChild(w.PinsLayer, $"Pin_{w.PinPool.Count}");
                var rt = root.GetComponent<RectTransform>();
                var haloGo = CreateUiChild(root.transform, "Halo");
                var halo = haloGo.AddComponent<Image>();
                halo.color = new Color(0.02f, 0.02f, 0.03f, 0.45f);
                halo.raycastTarget = false;
                StretchFull(halo.rectTransform);

                var icon = CreateSpriteImage(root.transform, "Icon");
                StretchFull(icon.rectTransform);
                w.PinPool.Add(new PinSlot { Root = root, Rect = rt, Halo = halo, Icon = icon });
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
                    float cs = heroSize * 0.9f;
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
            }

            float a = 1f;
            if (_cachedMapFade != null) a *= Mathf.Clamp01(_cachedMapFade.AlphaSelf);
            if (_cachedBorderFade != null) a *= Mathf.Clamp01(_cachedBorderFade.AlphaSelf);
            return a;
        }

        private void HideFullOverlayElements()
        {
            if (_hoverCardGo.activeSelf) _hoverCardGo.SetActive(false);
            if (_bottomHudGo.activeSelf) _bottomHudGo.SetActive(false);
            if (_hoveredRoomText.gameObject.activeSelf) _hoveredRoomText.gameObject.SetActive(false);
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

        public void Dispose()
        {
            if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
            GC.SuppressFinalize(this);
        }
    }
}
