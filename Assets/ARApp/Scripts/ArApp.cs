using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp : MonoBehaviour
    {
        public enum ScreenId
        {
            Intro, OnboardingScan, OnboardingStory, OnboardingStickers, Inbox, Settings,
            Wardrobe, EditProfile, GrandPrize, Scan, StickerPrize, Home, Name, Age, Avatar,
            Welcome, Register, Login, Quiz, Books, Guide, GuideNext, Stickers, Profile
        }

        [Serializable]
        public sealed class Layer
        {
            public string i, n, asset, t, f, style, h, button;
            public float[] r, v, c, s, uv;
            public float cr, w, fs, rot, line, track, clipHeight, dash;
            public float o = 1;
            public bool el, sc, previewOnly;
        }

        [Serializable]
        public sealed class Page
        {
            public string id;
            public float[] fill;
            public Layer[] rows;
        }

        [Serializable]
        public sealed class Design
        {
            public Page[] pages;
            public string[] bookCovers;
            public string[] avatarPoses;
            public string openEye, backPressed, backDisabled, scanPressed;
        }

        [Serializable]
        private sealed class View
        {
            public RectTransform root;
            public RectTransform content;
            public ScrollRect scroll;
            public RectTransform[] bleed;
            public RectTransform footerBleed;
            public RectTransform bottomArt;
            public Color pageColor;
        }

        [SerializeField] private RectTransform safeArea;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private UiShape deviceBackground;
        [SerializeField] private Font bodyFont;
        [SerializeField] private Font boldFont;
        [SerializeField] private Font mediumFont;
        [SerializeField] private Font titleFont;
        [SerializeField] private Font heavyTitleFont;
        [SerializeField] private View[] views;
        [SerializeField] private RectTransform[] staticPreviews;
        [SerializeField] private Sprite openEye, backPressed, backDisabled, scanPressed;
        [SerializeField] private Sprite[] avatarPoses;
        [SerializeField] private RectTransform avatarGrid;
        [SerializeField] private UiShape[] avatarBorders, avatarShadows;

        [SerializeField] private AppDefaults defaults;
        public AppDefaults Defaults => defaults;

        private const int Width = (int)AppScreenLayout.Width;
        private const int Height = (int)AppScreenLayout.Height;
        private const string Prefs = "RungChuongVang.";
        private static readonly Color Green = new Color32(172, 209, 88, 255);
        private static readonly Color DeepGreen = new Color32(96, 122, 38, 255);
        private static readonly Color Ink = new Color32(59, 48, 36, 255);
        private static readonly Color Muted = new Color32(122, 106, 85, 255);
        private static readonly Color Cream = new Color32(255, 248, 234, 255);

        private readonly Stack<ScreenId> history = new();
        private readonly Dictionary<ScreenId, Selectable> firstControl = new();
        private ScreenId current = ScreenId.Intro;
        private Rect lastSafeArea;
        private Vector2Int lastResolution;
        private float lastSafeRectHeight = -1f;
        private CanvasScaler canvasScaler;
        private int currentFrame;

        public ScreenId CurrentScreen => current;

        public void BuildLayout(Design design, RectTransform safe, RectTransform area, Font body,
            Font bold, Font medium, Font title, Font heavyTitle, Func<string, Sprite> findSprite, AppDefaults appDefaults)
        {
            if (design.pages.Length != Enum.GetValues(typeof(ScreenId)).Length)
                throw new ArgumentException("The Unity screen IDs must match the Figma layout.");

            defaults = appDefaults ? appDefaults : throw new ArgumentNullException(nameof(appDefaults));
            safeArea = safe;
            viewport = area;
            deviceBackground = Shape(safe.parent as RectTransform, "Device background", new Rect(0, 0, Width, Height), Color.clear);
            AppScreenLayout.Stretch(deviceBackground.rectTransform);
            deviceBackground.transform.SetAsFirstSibling();
            bodyFont = body;
            boldFont = bold;
            mediumFont = medium;
            titleFont = title;
            heavyTitleFont = heavyTitle;
            views = new View[design.pages.Length];
            var previews = new List<RectTransform>();

            for (int index = 0; index < design.pages.Length; index++)
            {
                Page page = design.pages[index];
                var screen = (ScreenId)index;
                var view = new View { root = Place(viewport, screen.ToString(), new Rect(0, 0, Width, Height)) };
                views[index] = view;
                view.pageColor = screen == ScreenId.Home ? new Color32(240, 249, 255, 255) : Paint(page.fill);
                AppScreenLayout.Stretch(view.root);
                view.root.gameObject.AddComponent<AppScreenLayout>().screen = screen;
                RectTransform backdrop = Shape(view.root, "Background", new Rect(0, 0, Width, Height), Paint(page.fill)).rectTransform;
                AppScreenLayout.Stretch(backdrop);
                var bleed = new List<RectTransform> { backdrop };

                foreach (Layer layer in page.rows)
                {
                    if (layer.sc && view.content == null)
                        CreateScroll(view, screen, page.rows);
                    RectTransform parent = layer.sc ? view.content : view.root;
                    Rect box = Bounds(layer.r);
                    if (layer.sc)
                        box.y -= ContentTop(view);
                    string name = LayerName(layer);
                    RectTransform item;
                    if (!string.IsNullOrEmpty(layer.button))
                    {
                        item = BuildTextButton(parent, name, box, layer.button, layer.t, layer.fs);
                    }
                    else if (!string.IsNullOrEmpty(layer.asset))
                    {
                        Sprite sprite = findSprite(layer.asset);
                        if (sprite == null)
                            throw new InvalidOperationException($"Missing Figma artwork for {name} ({layer.asset}).");
                        RectTransform artParent = parent;
                        Rect artBox = box;
                        if (layer.i == "3585:7199")
                        {
                            artParent = Shape(parent, name, box, Color.white, 29.27f).rectTransform;
                            artParent.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                            artBox = new Rect(Vector2.zero, box.size);
                        }
                        else if (layer.clipHeight > 0)
                        {
                            artParent = Place(parent, name, new Rect(box.x, box.y, box.width, layer.clipHeight));
                            artParent.gameObject.AddComponent<RectMask2D>();
                            artBox = new Rect(0, 0, box.width, box.height);
                        }
                        RectTransform art = Place(artParent, artParent == parent ? name : "Minh họa", artBox);
                        if (layer.uv?.Length == 4)
                        {
                            var image = art.gameObject.AddComponent<RawImage>();
                            image.texture = sprite.texture;
                            image.uvRect = Bounds(layer.uv);
                            image.raycastTarget = false;
                        }
                        else
                        {
                            var image = art.gameObject.AddComponent<Image>();
                            image.sprite = sprite;
                            if (layer.c?.Length >= 3)
                                image.color = Paint(layer.c, layer.o);
                            image.raycastTarget = false;
                        }
                        item = artParent == parent ? art : artParent;
                    }
                    else if (layer.t != null)
                    {
                        Rect visual = Bounds(layer.v);
                        if (layer.sc)
                            visual.y -= ContentTop(view);
                        // Figma trims the line box. Center on the original glyph bounds to keep its baseline.
                        box.y = visual.center.y - Mathf.Max(box.height, visual.height + 5) / 2;
                        box.height = Mathf.Max(box.height, visual.height + 5);
                        box.xMin = Mathf.Min(box.xMin, visual.xMin) - 1;
                        box.xMax = Mathf.Max(box.xMax, visual.xMax) + 1;
                        var text = Label(parent, name, box, layer.t, Mathf.RoundToInt(layer.fs),
                            Paint(layer.c, layer.o), Alignment(layer.h), layer.f == "Baloo 2",
                            !string.IsNullOrEmpty(layer.style) && layer.style != "Regular" && layer.style != "Medium");
                        if (layer.style == "Medium")
                            text.font = mediumFont;
                        if (layer.f == "Baloo 2" && layer.style == "ExtraBold")
                            text.font = heavyTitleFont;
                        bool isHeadingFont = layer.f == "Baloo 2";
                        bool isMultiLine = visual.height > layer.fs * 1.35f || layer.t.IndexOf('\n') >= 0;
                        if (text.font.fontSize > 0 && text.font.lineHeight > 0)
                        {
                            float fontRatio = (float)text.font.fontSize / text.font.lineHeight;
                            float minLineHeightRatio = isHeadingFont ? 1.32f : 1.35f;
                            if (layer.line > 0)
                            {
                                float desiredRatio = Mathf.Max(layer.line / text.fontSize, minLineHeightRatio);
                                text.lineSpacing = desiredRatio * fontRatio;
                            }
                            else if (isMultiLine)
                            {
                                text.lineSpacing = minLineHeightRatio * fontRatio;
                            }
                        }
                        if (layer.track != 0)
                            text.gameObject.AddComponent<FigmaTextTracking>().spacing = layer.track;
                        text.horizontalOverflow = HorizontalWrapMode.Overflow;
                        if (visual.height > layer.fs * 1.35f)
                            text.horizontalOverflow = HorizontalWrapMode.Wrap;
                        item = text.rectTransform;
                    }
                    else
                    {
                        UiShape shape = Shape(parent, name, box, Paint(layer.c, layer.o), layer.cr,
                            Paint(layer.s, layer.o), layer.w, layer.el);
                        shape.dash = layer.dash;
                        if (layer.rot != 0)
                            shape.rectTransform.localRotation = Quaternion.Euler(0, 0, layer.rot);
                        item = shape.rectTransform;
                    }

                    if (!layer.sc && box.xMin <= 1 && box.xMax >= Width - 1 && box.yMin <= 1 && box.yMax >= Height - 1)
                    {
                        AppScreenLayout.Stretch(item);
                        bleed.Add(item);
                    }
                    if (layer.previewOnly)
                        previews.Add(item);
                    if (layer.i == "auth-footer-art")
                        view.bottomArt = item;
                }
                view.bleed = bleed.ToArray();
                view.root.gameObject.SetActive(index == 0);
            }
            staticPreviews = previews.ToArray();
            openEye = findSprite(design.openEye);
            backPressed = findSprite(design.backPressed);
            backDisabled = findSprite(design.backDisabled);
            scanPressed = findSprite(design.scanPressed);
            avatarPoses = Array.ConvertAll(design.avatarPoses, key => findSprite(key));
            var stage = LayerAt(ScreenId.Wardrobe, "3585:7199");
            Shape(stage, "Bóng nhân vật", new Rect(129.6f, 212.18f, 110.79f, 41.81f),
                new Color(0, 0, 0, 0.202f), ellipse: true);
            var character = Place(stage, "Nhân vật", new Rect(79, 13.9f, 216.9f, 248)).gameObject.AddComponent<Image>();
            character.sprite = avatarPoses[1];
            character.preserveAspect = true;
            character.raycastTarget = false;
            BuildAvatarCards();
            BuildQuizChoices();
            BuildStickerLayout();
            BuildSettingsControls();
            BuildBookShelves(Array.ConvertAll(design.bookCovers, key => findSprite(key)));
            PlaceGuide(ScreenId.Guide, true);
            PlaceGuide(ScreenId.GuideNext, false);
        }

        private void Awake()
        {
            if (views == null || views.Length == 0)
                return;
            canvasScaler = GetComponent<CanvasScaler>();
            foreach (RectTransform preview in staticPreviews ?? Array.Empty<RectTransform>())
                preview.gameObject.SetActive(false);
            for (int i = 0; i < views.Length; i++)
                views[i].root.gameObject.SetActive(i == (int)current);
            ArAudioManager.Ensure(defaults);
            BindControls();
            UpdateSafeArea();
            BindEntranceMotion();
            bool resumeSession = !Application.isEditor && activeAccount != null;
            Open(resumeSession ? ScreenId.Home : ScreenId.Intro, true);
        }

        private void Update()
        {
            if (viewport == null || canvasScaler == null)
                return;
            UpdateSafeArea();
            HandleInput();
            if (current == ScreenId.Scan && scanOverlay.gameObject.activeSelf)
            {
                float y = Mathf.Lerp(255, 595, Mathf.PingPong(Time.unscaledTime * .42f, 1f));
                scanBeam.anchoredPosition = new Vector2(scanBeam.anchoredPosition.x, Height * .5f - y);
            }
            UpdateEntrance();
            UpdateStarGlows();
            UpdatePrizeIdle();
            UpdateTabChange();
            UpdateMicroAnims();
            UpdateAuthMascot();
            UpdateTollBoothRewardMotion();
            UpdateChapterOneHud();
            UpdateChapterTwoHud();
            if (current == ScreenId.Scan)
            {
                float hudDelta = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                scanHeader?.Tick(hudDelta);
                TickQuestRibbon(hudDelta);
                UpdateSpatialHud();
            }
        }

        private void UpdateSafeArea()
        {
            Rect safe = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            float safeRectH = safeArea != null ? safeArea.rect.height : 0f;
            if (size.x == 0 || size.y == 0 || safe.width <= 0 ||
                (safe == lastSafeArea && size == lastResolution && Mathf.Abs(safeRectH - lastSafeRectHeight) < 0.25f))
                return;
            lastSafeArea = safe;
            lastResolution = size;
            lastSafeRectHeight = safeRectH;
            ApplyViewport(size, safe);
        }

        private void ApplyViewport(Vector2Int size, Rect safe)
        {
            safeArea.anchorMin = new Vector2(safe.xMin / size.x, 0);
            safeArea.anchorMax = new Vector2(safe.xMax / size.x, 1);
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;
            float pixelsPerUnit = Mathf.Min(safe.width / Width, size.y / AppScreenLayout.MinimumHeight);
            if (pixelsPerUnit <= 0)
                return;

            // Stretch viewport vertically to 100% of safeArea so notched/Simulator screens NEVER leave
            // top or bottom cream strips around full-bleed backgrounds (even if CanvasScaler lags 1 frame!).
            if (size.x <= size.y)
            {
                viewport.anchorMin = Vector2.zero;
                viewport.anchorMax = Vector2.one;
                viewport.offsetMin = Vector2.zero;
                viewport.offsetMax = Vector2.zero;
            }
            else
            {
                viewport.anchorMin = new Vector2(0.5f, 0f);
                viewport.anchorMax = new Vector2(0.5f, 1f);
                viewport.anchoredPosition = Vector2.zero;
                viewport.sizeDelta = new Vector2(Width, 0f);
            }
            // uGUI rasterizes dynamic glyphs at the root Canvas scale. Let Expand use
            // the same safe width and minimum height as the responsive layout.
            canvasScaler.referenceResolution = new Vector2(Width * size.x / safe.width, AppScreenLayout.MinimumHeight);
            viewport.localScale = Vector3.one;
            deviceBackground.enabled = size.x <= size.y;
            if (EventSystem.current != null)
            {
                int dragPx = Screen.dpi > 0f
                    ? Mathf.RoundToInt(Screen.dpi * 0.12f)
                    : Mathf.RoundToInt(size.x * 0.025f);
                EventSystem.current.pixelDragThreshold = Mathf.Clamp(dragPx, 14, 36);
            }

            // The design already reserves room for the status bar and the home gesture.
            float top = Mathf.Max(0, (size.y - safe.yMax) / pixelsPerUnit - 46);
            float bottom = Mathf.Max(0, safe.yMin / pixelsPerUnit - 24);
            // Extra 4px outer bleed ensures full-screen artwork (e.g. forest.png) fills curved screen corners completely
            const float edgeBleed = 4f;
            foreach (View view in views)
            {
                AppScreenLayout.Stretch(view.root, new Vector2(0, bottom), new Vector2(0, -top));
                foreach (RectTransform backdrop in view.bleed)
                    AppScreenLayout.Stretch(backdrop, new Vector2(-edgeBleed, -bottom - edgeBleed), new Vector2(edgeBleed, top + edgeBleed));
                if (view.footerBleed != null)
                {
                    view.footerBleed.offsetMin = new Vector2(-edgeBleed, -bottom - edgeBleed);
                    view.footerBleed.offsetMax = new Vector2(edgeBleed, view.footerBleed.offsetMax.y);
                }
                if (view.bottomArt != null)
                {
                    bool pinnedToCard = false;
                    foreach (var kv in authMascots)
                        if (kv.Value != null && kv.Value.container == view.bottomArt && kv.Value.IsAtTopDock)
                        {
                            pinnedToCard = true;
                            break;
                        }
                    if (!pinnedToCard)
                        view.bottomArt.anchoredPosition = new Vector2(view.bottomArt.anchoredPosition.x,
                            view.bottomArt.sizeDelta.y / 2 - bottom - (bottom > 0.5f ? edgeBleed : 0f));
                }
            }
            if (notice != null)
                AppScreenLayout.Stretch(notice, new Vector2(-edgeBleed, -bottom - edgeBleed), new Vector2(edgeBleed, top + edgeBleed));
            LayoutWardrobeMessage();
            scanTop.offsetMax = new Vector2(0, top + edgeBleed);
            scanBottom.offsetMin = new Vector2(0, -bottom - edgeBleed);
        }

        private View ViewFor(ScreenId screen) => views[(int)screen];
        private RectTransform Root(ScreenId screen) => ViewFor(screen).root;
        private static string LayerName(Layer layer) => $"{layer.n} [{layer.i}]";

        private void AddFooterBleed(ScreenId screen, Color color)
        {
            View view = ViewFor(screen);
            RectTransform strip = Shape(view.root, "Footer safe area", new Rect(0, Height, Width, 0), color).rectTransform;
            strip.anchorMin = Vector2.zero;
            strip.anchorMax = Vector2.right;
            strip.offsetMin = strip.offsetMax = Vector2.zero;
            view.footerBleed = strip;
        }

        private RectTransform LayerAt(ScreenId screen, string id)
        {
            string ending = $"[{id}]";
            foreach (RectTransform item in Root(screen).GetComponentsInChildren<RectTransform>(true))
                if (item.name.EndsWith(ending, StringComparison.Ordinal))
                    return item;
            return null;
        }

        private static void CreateScroll(View view, ScreenId screen, Layer[] layers)
        {
            float top = screen == ScreenId.Home ? 135 : screen == ScreenId.Settings ? 136 : 130;
            float end = top;
            foreach (Layer layer in layers)
                if (layer.sc)
                    end = Mathf.Max(end, layer.r[1] + layer.r[3]);
            // The rail is transparent through the central cutout. Render the scroll content
            // behind it while keeping the last item reachable above the tab labels.
            bool hasNavigation = screen == ScreenId.Home || screen == ScreenId.Profile;
            float bottom = hasNavigation ? 48 : 42;
            float padding = hasNavigation ? 106 : 14;
            RectTransform area = Place(view.root, "Scroll area", new Rect(0, top, Width, Height - top - bottom));
            AppScreenLayout.Stretch(area, new Vector2(0, bottom), new Vector2(0, -top));
            Image raycast = area.gameObject.AddComponent<Image>();
            raycast.color = Color.clear;
            area.gameObject.AddComponent<RectMask2D>();
            view.content = Place(area, "Content", new Rect(0, 0, Width, end - top + padding));
            view.content.pivot = new Vector2(0.5f, 1);
            view.content.anchoredPosition = new Vector2(Width * 0.5f, 0);
            view.scroll = area.gameObject.AddComponent<ScrollRect>();
            view.scroll.viewport = area;
            view.scroll.content = view.content;
            view.scroll.horizontal = false;
            view.scroll.movementType = ScrollRect.MovementType.Clamped;
            view.scroll.scrollSensitivity = 36;
        }

        private static float ContentTop(View view) => -view.scroll.viewport.offsetMax.y;

        private static Rect Bounds(float[] r) => new(r[0], r[1], r[2], r[3]);
        private static Color Paint(float[] c, float opacity = 1) => c?.Length == 4
            ? new Color(c[0], c[1], c[2], c[3] * opacity) : Color.clear;

        private static TextAnchor Alignment(string align) => align switch
        {
            "LEFT" => TextAnchor.MiddleLeft,
            "RIGHT" => TextAnchor.MiddleRight,
            _ => TextAnchor.MiddleCenter
        };

        private static RectTransform Place(RectTransform parent, string name, Rect bounds)
        {
            var item = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            item.SetParent(parent, false);
            AppScreenLayout.Position(item, parent, bounds);
            return item;
        }

        private static UiShape Shape(RectTransform parent, string name, Rect bounds, Color color,
            float radius = 0, Color border = default, float borderWidth = 0, bool ellipse = false)
        {
            var shape = Place(parent, name, bounds).gameObject.AddComponent<UiShape>();
            shape.canvasRenderer.cullTransparentMesh = false;
            shape.color = color;
            shape.radius = radius;
            shape.border = border;
            shape.borderWidth = borderWidth;
            shape.ellipse = ellipse;
            shape.raycastTarget = false;
            return shape;
        }

        private Text Label(RectTransform parent, string name, Rect bounds, string value, int size,
            Color color, TextAnchor align = TextAnchor.MiddleCenter, bool heading = false, bool bold = false)
        {
            var label = Place(parent, name, bounds).gameObject.AddComponent<Text>();
            label.font = heading ? titleFont : bold ? boldFont : bodyFont;
            label.fontSize = Mathf.Max(size, 1);
            label.text = value;
            label.color = color;
            label.alignment = align;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = false;
            label.raycastTarget = false;
            return label;
        }

        private Button Hit(ScreenId screen, string name, Rect bounds, Action activate, bool inScroll = false)
        {
            View view = ViewFor(screen);
            RectTransform parent = inScroll ? view.content : view.root;
            if (inScroll)
                bounds.y -= ContentTop(view);
            return ButtonOn(parent, name, bounds, activate, screen);
        }

        private Button ButtonOn(RectTransform parent, string name, Rect bounds, Action activate, ScreenId? screen = null)
        {
            UiShape target = Shape(parent, name, bounds, Color.clear, 15);
            target.raycastTarget = true;
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            var feedback = target.gameObject.AddComponent<ControlFeedback>();
            feedback.Initialize(target);
            BindButtonAction(button, activate);
            if (screen.HasValue)
                firstControl.TryAdd(screen.Value, button);
            return button;
        }

        private static void BindButtonAction(Button button, Action activate)
        {
            button.onClick.AddListener(() =>
            {
                activate();
                ArAudioManager.Instance?.PlayButtonTap();
            });
        }

        private Button Hit(ScreenId screen, string name, float x, float y, float w, float h, Action activate,
            bool inScroll = false) => Hit(screen, name, new Rect(x, y, w, h), activate, inScroll);
    }

    internal sealed class ControlFeedback : MonoBehaviour, ISelectHandler, IDeselectHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        private UiShape target;
        private RectTransform scaleTarget;
        private Color tint = Color.white;
        private float pressedAlpha = 0.22f, releasedAlpha = 0.08f;
        private float targetScale = 1f, currentScale = 1f;
        private bool useScale;
        public void Initialize(UiShape graphic) => target = graphic;

        public void UseStickerStyle()
        {
            tint = Color.black;
            target.radius = 24;
            target.SetVerticesDirty();
            pressedAlpha = 0.106f;
            releasedAlpha = 0;
            scaleTarget = target.rectTransform.parent as RectTransform;
            useScale = scaleTarget != null;
        }

        public void OnSelect(BaseEventData eventData) => SetOpacity(0.12f);
        public void OnDeselect(BaseEventData eventData) => SetOpacity(0);
        public void OnPointerDown(PointerEventData eventData)
        {
            SetOpacity(pressedAlpha);
            if (useScale) targetScale = 0.94f;
        }
        public void OnPointerUp(PointerEventData eventData)
        {
            SetOpacity(releasedAlpha);
            if (useScale) targetScale = 1f;
        }
        private void Update()
        {
            if (!useScale || scaleTarget == null || Mathf.Approximately(currentScale, targetScale))
                return;
            float speed = targetScale < currentScale ? 24f : 16f;
            currentScale = Mathf.Lerp(currentScale, targetScale, Mathf.Clamp01(Time.unscaledDeltaTime * speed));
            if (Mathf.Abs(currentScale - targetScale) < 0.002f)
                currentScale = targetScale;
            scaleTarget.localScale = Vector3.one * currentScale;
        }
        private void OnDisable()
        {
            if (target != null)
                SetOpacity(0);
            if (useScale && scaleTarget != null)
            {
                currentScale = targetScale = 1f;
                scaleTarget.localScale = Vector3.one;
            }
        }

        private void SetOpacity(float opacity)
        {
            Color color = tint;
            color.a = opacity;
            target.color = color;
        }
    }
}
