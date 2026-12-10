using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private RectTransform c1HudRoot;
        private RectTransform c1HeaderRoot;
        private RectTransform c1HeaderBox;
        private UiShape c1HeaderGlow;
        private RectTransform c1TrackArea;
        private UiShape c1ProgressFill;
        private RectTransform c1GoalStar;
        private Text c1CountLabel;
        private Text c1HintText;

        private RectTransform c1CoachOverlay;
        private Canvas c1CoachCanvas;
        private CanvasGroup c1CoachGroup;
        private UiShape c1TapRippleA;
        private UiShape c1TapRippleB;
        private UiShape c1TargetBeacon;
        private UiShape c1TargetHalo;
        private UiShape[] c1TrailDots;
        private RectTransform c1CoachHand;
        private CanvasGroup c1CoachHandGroup;

        private bool c1HudActive;
        private bool c1ShowingProgress;
        private bool c1SpatialCuesVisible;
        private int c1LastPlaced = -1;
        private float c1FillRatio;
        private float c1LastAppliedFill = -1f;
        private float c1GlowTimer;
        private float c1StarPopTimer;
        private float c1CoachAnimTime;
        private float c1HandAlpha;
        private AssemblyCueKind c1LastCueKind = AssemblyCueKind.None;

        private const int C1TrailDotCount = 8;

        private static readonly Color C1GoldRim = new Color32(255, 206, 72, 255);
        private static readonly Color C1SnapEmerald = new Color32(112, 214, 52, 255);

        private void EnsureChapterOneHud()
        {
            if (c1HudRoot != null) return;

            RectTransform scanRoot = Root(ScreenId.Scan);

            // Full-screen non-blocking root for Chapter 1 unified header & spatial tutorial cues
            c1HudRoot = new GameObject("HuongDan C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1HudRoot.SetParent(scanRoot, false);
            c1HudRoot.SetAsFirstSibling();
            AppScreenLayout.Stretch(c1HudRoot);

            // 1) Live 3D-Projected Spatial Tutorial Coach Overlay (zero raycast blocking!)
            c1CoachOverlay = new GameObject("Lop chi dan 3D C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1CoachOverlay.SetParent(c1HudRoot, false);
            AppScreenLayout.Stretch(c1CoachOverlay);
            c1CoachCanvas = c1CoachOverlay.GetComponentInParent<Canvas>();
            c1CoachGroup = c1CoachOverlay.gameObject.AddComponent<CanvasGroup>();
            c1CoachGroup.blocksRaycasts = false;
            c1CoachGroup.interactable = false;

            c1TapRippleA = CreateC1Ring(c1CoachOverlay, "Vong cham A", 58f, 3.2f, C1GoldRim);
            c1TapRippleB = CreateC1Ring(c1CoachOverlay, "Vong cham B", 58f, 2.4f, C1GoldRim);
            c1TargetHalo = CreateC1Ring(c1CoachOverlay, "Vong dich ngoai", 72f, 2.6f, C1GoldRim);
            c1TargetBeacon = CreateC1Ring(c1CoachOverlay, "Vong dich trong", 54f, 4.0f, C1GoldRim);

            c1TrailDots = new UiShape[C1TrailDotCount];
            for (int i = 0; i < C1TrailDotCount; i++)
            {
                var dot = new GameObject("Hat chi dan " + i, typeof(RectTransform)).AddComponent<UiShape>();
                dot.transform.SetParent(c1CoachOverlay, false);
                dot.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                dot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                dot.rectTransform.sizeDelta = new Vector2(11f, 11f);
                dot.ellipse = true;
                dot.color = new Color32(255, 224, 118, 255);
                dot.border = Color.white;
                dot.borderWidth = 1.6f;
                dot.raycastTarget = false;
                dot.gameObject.SetActive(false);
                c1TrailDots[i] = dot;
            }

            c1CoachHand = new GameObject("Ban tay chi dan C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1CoachHand.SetParent(c1CoachOverlay, false);
            c1CoachHand.anchorMin = new Vector2(0.5f, 0.5f);
            c1CoachHand.anchorMax = new Vector2(0.5f, 0.5f);
            c1CoachHand.pivot = new Vector2(0.37f, 0.88f);
            c1CoachHand.sizeDelta = new Vector2(54f, 54f);
            c1CoachHandGroup = c1CoachHand.gameObject.AddComponent<CanvasGroup>();
            c1CoachHandGroup.blocksRaycasts = false;
            c1CoachHandGroup.interactable = false;

            Sprite handSprite = defaults ? defaults.c2DragHandIcon : null;
            if (handSprite)
            {
                var img = c1CoachHand.gameObject.AddComponent<Image>();
                img.sprite = handSprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            else
            {
                var fallback = c1CoachHand.gameObject.AddComponent<UiShape>();
                fallback.color = Cream;
                fallback.border = DeepGreen;
                fallback.borderWidth = 2.5f;
                fallback.ellipse = true;
                fallback.raycastTarget = false;
            }

            // 2) Single Unified Storybook Header Card (merges guidance text + 0/7 progress bar + golden star cleanly!)
            // Aligned flush with the Back (<) button at top = -62, right margin = -16, left = 72!
            c1HeaderRoot = new GameObject("The tien trinh C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1HeaderRoot.SetParent(c1HudRoot, false);
            c1HeaderRoot.anchorMin = new Vector2(0f, 1f);
            c1HeaderRoot.anchorMax = new Vector2(1f, 1f);
            c1HeaderRoot.pivot = new Vector2(0.5f, 1f);
            c1HeaderRoot.offsetMin = new Vector2(68f, -108f);
            c1HeaderRoot.offsetMax = new Vector2(-12f, -58f);

            c1HeaderBox = new GameObject("Khung the C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1HeaderBox.SetParent(c1HeaderRoot, false);
            AppScreenLayout.Stretch(c1HeaderBox);

            c1HeaderGlow = new GameObject("Phat sang C1", typeof(RectTransform)).AddComponent<UiShape>();
            c1HeaderGlow.transform.SetParent(c1HeaderBox, false);
            AppScreenLayout.Stretch(c1HeaderGlow.rectTransform, new Vector2(-5f, -5f), new Vector2(5f, 5f));
            c1HeaderGlow.color = new Color(1f, 0.88f, 0.40f, 0f);
            c1HeaderGlow.radius = 26f;
            c1HeaderGlow.raycastTarget = false;

            var amb = new GameObject("Bong mem C1", typeof(RectTransform)).AddComponent<UiShape>();
            amb.transform.SetParent(c1HeaderBox, false);
            AppScreenLayout.Stretch(amb.rectTransform, new Vector2(2f, -7f), new Vector2(-2f, -2f));
            amb.color = ThinkingAmbientShadow;
            amb.radius = 22f;
            amb.raycastTarget = false;

            var bevel = new GameObject("Bong noi 3D C1", typeof(RectTransform)).AddComponent<UiShape>();
            bevel.transform.SetParent(c1HeaderBox, false);
            AppScreenLayout.Stretch(bevel.rectTransform, new Vector2(0f, -4f), new Vector2(0f, -4f));
            bevel.color = SettingsShadow;
            bevel.radius = 22f;
            bevel.raycastTarget = false;

            var card = new GameObject("Nen the C1", typeof(RectTransform)).AddComponent<UiShape>();
            card.transform.SetParent(c1HeaderBox, false);
            AppScreenLayout.Stretch(card.rectTransform);
            card.color = Cream;
            card.border = CardBorder;
            card.borderWidth = 1.5f;
            card.radius = 22f;
            card.raycastTarget = false;

            // Guidance caption inside the unified card (centered full-width during TapMilo; top-left during AssembleBooth!)
            c1HintText = new GameObject("Chu goi y C1", typeof(RectTransform)).AddComponent<Text>();
            c1HintText.transform.SetParent(c1HeaderBox, false);
            c1HintText.rectTransform.anchorMin = new Vector2(0f, 0f);
            c1HintText.rectTransform.anchorMax = new Vector2(1f, 1f);
            c1HintText.rectTransform.offsetMin = new Vector2(15f, 0f);
            c1HintText.rectTransform.offsetMax = new Vector2(-15f, 0f);
            c1HintText.font = boldFont ? boldFont : bodyFont;
            c1HintText.fontSize = 15;
            c1HintText.resizeTextForBestFit = true;
            c1HintText.resizeTextMinSize = 12;
            c1HintText.resizeTextMaxSize = 15;
            c1HintText.fontStyle = FontStyle.Bold;
            c1HintText.alignment = TextAnchor.MiddleCenter;
            c1HintText.color = Ink;
            c1HintText.raycastTarget = false;

            // Counter label ("0/7") tucked top-right beside the golden star
            c1CountLabel = new GameObject("So manh C1", typeof(RectTransform)).AddComponent<Text>();
            c1CountLabel.transform.SetParent(c1HeaderBox, false);
            c1CountLabel.rectTransform.anchorMin = new Vector2(1f, 1f);
            c1CountLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
            c1CountLabel.rectTransform.pivot = new Vector2(1f, 1f);
            c1CountLabel.rectTransform.sizeDelta = new Vector2(46f, 26f);
            c1CountLabel.rectTransform.anchoredPosition = new Vector2(-43f, -10f);
            c1CountLabel.font = heavyTitleFont ? heavyTitleFont : (boldFont ? boldFont : bodyFont);
            c1CountLabel.fontSize = 16;
            c1CountLabel.fontStyle = FontStyle.Bold;
            c1CountLabel.alignment = TextAnchor.MiddleRight;
            c1CountLabel.color = DeepGreen;
            c1CountLabel.text = "0/7";
            c1CountLabel.raycastTarget = false;

            // Golden Star emblem tucked cleanly on the right end
            c1GoalStar = new GameObject("Ngoi sao C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1GoalStar.SetParent(c1HeaderBox, false);
            c1GoalStar.anchorMin = new Vector2(1f, 1f);
            c1GoalStar.anchorMax = new Vector2(1f, 1f);
            c1GoalStar.pivot = new Vector2(0.5f, 0.5f);
            c1GoalStar.sizeDelta = new Vector2(28f, 28f);
            c1GoalStar.anchoredPosition = new Vector2(-22f, -23f);

            Sprite starSprite = defaults ? defaults.c2ProgressGoalStar : null;
            if (starSprite)
            {
                var starImg = c1GoalStar.gameObject.AddComponent<Image>();
                starImg.sprite = starSprite;
                starImg.preserveAspect = true;
                starImg.raycastTarget = false;
            }
            else
            {
                var starFallback = c1GoalStar.gameObject.AddComponent<UiShape>();
                starFallback.color = Gold;
                starFallback.border = Color.white;
                starFallback.borderWidth = 2f;
                starFallback.ellipse = true;
                starFallback.raycastTarget = false;
            }

            // Sleek integrated recessed progress bar along the bottom row of the exact same card!
            c1TrackArea = new GameObject("Vung ranh C1", typeof(RectTransform)).GetComponent<RectTransform>();
            c1TrackArea.SetParent(c1HeaderBox, false);
            c1TrackArea.anchorMin = new Vector2(0f, 0f);
            c1TrackArea.anchorMax = new Vector2(1f, 0f);
            c1TrackArea.pivot = new Vector2(0.5f, 0f);
            c1TrackArea.offsetMin = new Vector2(15f, 11f);
            c1TrackArea.offsetMax = new Vector2(-15f, 23f);

            var track = new GameObject("Ranh tien do C1", typeof(RectTransform)).AddComponent<UiShape>();
            track.transform.SetParent(c1TrackArea, false);
            AppScreenLayout.Stretch(track.rectTransform);
            track.color = ThinkingTrackGroove;
            track.border = ThinkingTrackBorder;
            track.borderWidth = 1.2f;
            track.radius = 6f;
            track.raycastTarget = false;

            var fillMask = new GameObject("Mat na thanh C1", typeof(RectTransform)).GetComponent<RectTransform>();
            fillMask.SetParent(c1TrackArea, false);
            AppScreenLayout.Stretch(fillMask, new Vector2(1.2f, 1.2f), new Vector2(-1.2f, -1.2f));
            fillMask.gameObject.AddComponent<RectMask2D>();

            c1ProgressFill = new GameObject("Thanh xanh C1", typeof(RectTransform)).AddComponent<UiShape>();
            c1ProgressFill.transform.SetParent(fillMask, false);
            c1ProgressFill.rectTransform.anchorMin = new Vector2(0f, 0f);
            c1ProgressFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            c1ProgressFill.rectTransform.offsetMin = Vector2.zero;
            c1ProgressFill.rectTransform.offsetMax = Vector2.zero;
            c1ProgressFill.color = Green;
            c1ProgressFill.radius = 5.5f;
            c1ProgressFill.raycastTarget = false;

            var gloss = new GameObject("Anh sang thanh C1", typeof(RectTransform)).AddComponent<UiShape>();
            gloss.transform.SetParent(c1ProgressFill.rectTransform, false);
            gloss.rectTransform.anchorMin = new Vector2(0f, 0.54f);
            gloss.rectTransform.anchorMax = new Vector2(1f, 1f);
            gloss.rectTransform.offsetMin = new Vector2(2f, 0f);
            gloss.rectTransform.offsetMax = new Vector2(-2f, -1f);
            gloss.color = new Color32(255, 255, 255, 118);
            gloss.radius = 3f;
            gloss.raycastTarget = false;

            ApplyC1HeaderLayout(showProgress: false);
            c1HudRoot.gameObject.SetActive(false);
        }

        private void ApplyC1HeaderLayout(bool showProgress)
        {
            c1ShowingProgress = showProgress;
            if (c1HeaderRoot == null) return;

            if (showProgress)
            {
                // Roomier 66px storybook card so hint text is large, crisp, and effortlessly legible for kids!
                c1HeaderRoot.offsetMin = new Vector2(68f, -124f);
                c1HeaderRoot.offsetMax = new Vector2(-12f, -58f);
                if (c1HintText != null)
                {
                    c1HintText.rectTransform.anchorMin = new Vector2(0f, 1f);
                    c1HintText.rectTransform.anchorMax = new Vector2(1f, 1f);
                    c1HintText.rectTransform.offsetMin = new Vector2(15f, -38f);
                    c1HintText.rectTransform.offsetMax = new Vector2(-86f, -8f);
                    c1HintText.alignment = TextAnchor.MiddleLeft;
                    c1HintText.fontSize = 15;
                    c1HintText.resizeTextMinSize = 12;
                    c1HintText.resizeTextMaxSize = 15;
                }
            }
            else
            {
                // Clean 50px capsule aligned with Back button height during TapMilo / PaperWipe
                c1HeaderRoot.offsetMin = new Vector2(68f, -108f);
                c1HeaderRoot.offsetMax = new Vector2(-12f, -58f);
                if (c1HintText != null)
                {
                    c1HintText.rectTransform.anchorMin = new Vector2(0f, 0f);
                    c1HintText.rectTransform.anchorMax = new Vector2(1f, 1f);
                    c1HintText.rectTransform.offsetMin = new Vector2(15f, 0f);
                    c1HintText.rectTransform.offsetMax = new Vector2(-15f, 0f);
                    c1HintText.alignment = TextAnchor.MiddleCenter;
                    c1HintText.fontSize = 15;
                    c1HintText.resizeTextMinSize = 12;
                    c1HintText.resizeTextMaxSize = 15;
                }
            }

            if (c1TrackArea != null) c1TrackArea.gameObject.SetActive(showProgress);
            if (c1CountLabel != null) c1CountLabel.gameObject.SetActive(showProgress);
            if (c1GoalStar != null) c1GoalStar.gameObject.SetActive(showProgress);
        }

        private static UiShape CreateC1Ring(RectTransform parent, string name, float size, float borderWidth, Color borderColor)
        {
            var ring = new GameObject(name, typeof(RectTransform)).AddComponent<UiShape>();
            ring.transform.SetParent(parent, false);
            ring.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            ring.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ring.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            ring.rectTransform.sizeDelta = new Vector2(size, size);
            ring.ellipse = true;
            ring.color = Color.clear;
            ring.border = borderColor;
            ring.borderWidth = borderWidth;
            ring.raycastTarget = false;
            ring.gameObject.SetActive(false);
            return ring;
        }

        private void ShowChapterOneHud(bool show, string initialHint = null)
        {
            c1HudActive = show;
            if (!show)
            {
                HideAllC1SpatialCues();
                if (c1HudRoot != null) c1HudRoot.gameObject.SetActive(false);
                c1LastPlaced = -1;
                c1LastCueKind = AssemblyCueKind.None;
                return;
            }

            EnsureChapterOneHud();
            c1HudRoot.gameObject.SetActive(true);
            c1LastPlaced = -1;
            c1FillRatio = 0f;
            c1LastAppliedFill = -1f;
            c1GlowTimer = 0f;
            c1StarPopTimer = 0f;
            c1CoachAnimTime = 0f;
            c1HandAlpha = 0f;
            c1LastCueKind = AssemblyCueKind.None;
            c1SpatialCuesVisible = true;
            HideAllC1SpatialCues();
            ApplyC1HeaderLayout(showProgress: false);
            SetChapterOneHint(initialHint);
        }

        private void SetChapterOneHint(string hint)
        {
            if (c1HintText != null && !string.IsNullOrEmpty(hint))
                c1HintText.text = hint;
        }

        private Vector2 ViewportToCoachLocal(Vector2 vp)
        {
            if (c1CoachOverlay == null) return Vector2.zero;
            Vector2 screenPt = new Vector2(vp.x * Screen.width, vp.y * Screen.height);
            Camera uiCam = c1CoachCanvas && c1CoachCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? c1CoachCanvas.worldCamera
                : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(c1CoachOverlay, screenPt, uiCam, out Vector2 local))
                return local;
            Rect r = c1CoachOverlay.rect;
            return new Vector2((vp.x - 0.5f) * r.width, (vp.y - 0.5f) * r.height);
        }

        private void UpdateChapterOneHud()
        {
            if (!c1HudActive || assemblyPage == null || c1HudRoot == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            AssemblyGuideState g = assemblyPage.GetGuideState();

            // 1) Unified Top Storybook Header Card (Hint + 0/7 Counter + Progress Bar + Golden Star)
            bool showBar = g.ShowProgressBar && g.TotalCount > 0;
            if (showBar != c1ShowingProgress)
                ApplyC1HeaderLayout(showBar);

            if (showBar)
            {
                if (g.PlacedCount != c1LastPlaced)
                {
                    if (c1LastPlaced >= 0 && g.PlacedCount > c1LastPlaced)
                    {
                        c1GlowTimer = 0.55f;
                        c1StarPopTimer = 0.42f;
                    }
                    c1LastPlaced = g.PlacedCount;
                    if (c1CountLabel != null)
                        c1CountLabel.text = $"{g.PlacedCount}/{g.TotalCount}";
                }

                float targetFill = Mathf.Clamp01((float)g.PlacedCount / Mathf.Max(1, g.TotalCount));
                c1FillRatio = Mathf.MoveTowards(c1FillRatio, targetFill, dt * 2.4f);
                if (c1ProgressFill != null)
                {
                    float visualFill = c1FillRatio > 0.001f ? Mathf.Max(0.06f, c1FillRatio) : 0f;
                    if (!Mathf.Approximately(visualFill, c1LastAppliedFill))
                    {
                        c1LastAppliedFill = visualFill;
                        c1ProgressFill.rectTransform.anchorMax = new Vector2(visualFill, 1f);
                    }
                    Color targetBarColor = g.PlacedCount >= g.TotalCount ? Gold : Green;
                    if (c1ProgressFill.color != targetBarColor)
                        c1ProgressFill.color = targetBarColor;
                }

                if (c1GlowTimer > 0f)
                {
                    c1GlowTimer = Mathf.Max(0f, c1GlowTimer - dt);
                    float u = c1GlowTimer / 0.55f;
                    if (c1HeaderGlow != null)
                        c1HeaderGlow.color = new Color(1f, 0.88f, 0.36f, Mathf.Sin(u * Mathf.PI) * 0.52f);
                }
                else if (c1HeaderGlow != null && c1HeaderGlow.color.a > 0.001f)
                {
                    c1HeaderGlow.color = new Color(1f, 0.88f, 0.36f, 0f);
                }

                if (c1StarPopTimer > 0f && c1GoalStar != null)
                {
                    c1StarPopTimer = Mathf.Max(0f, c1StarPopTimer - dt);
                    float u = 1f - (c1StarPopTimer / 0.42f);
                    float sc = 1f + Mathf.Sin(u * Mathf.PI) * 0.30f;
                    c1GoalStar.localScale = Vector3.one * sc;
                    c1GoalStar.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2f) * 14f);
                    if (c1StarPopTimer <= 0f)
                    {
                        c1GoalStar.localScale = Vector3.one;
                        c1GoalStar.localRotation = Quaternion.identity;
                    }
                }
            }

            // 2) Live 3D-Projected Spatial Tutorial Coach (instantly hides when CueKind == None — zero stuck rings!)
            if (g.CueKind != c1LastCueKind)
            {
                c1LastCueKind = g.CueKind;
                c1CoachAnimTime = 0f;
            }
            c1CoachAnimTime += dt;

            if (g.CueKind == AssemblyCueKind.None)
            {
                c1HandAlpha = 0f;
                if (c1SpatialCuesVisible)
                    HideAllC1SpatialCues();
                return;
            }
            c1SpatialCuesVisible = true;

            if (c1CoachGroup != null)
                c1CoachGroup.alpha = 1f;

            float targetHandAlpha = g.ShowHand ? 1f : 0f;
            c1HandAlpha = Mathf.MoveTowards(c1HandAlpha, targetHandAlpha, dt * 10f);

            if (g.CueKind == AssemblyCueKind.TapTarget)
            {
                RenderTapTargetCue(ViewportToCoachLocal(g.SourceViewport), g.TapPhase, g.GuideAlpha);
            }
            else if (g.CueKind == AssemblyCueKind.DragPieceToSlot)
            {
                RenderDragToSlotCue(
                    ViewportToCoachLocal(g.SourceViewport),
                    ViewportToCoachLocal(g.TargetViewport),
                    g.ShowHand,
                    g.InSnapZone);
            }
        }

        private void HideAllC1SpatialCues()
        {
            c1SpatialCuesVisible = false;
            if (c1TapRippleA) c1TapRippleA.gameObject.SetActive(false);
            if (c1TapRippleB) c1TapRippleB.gameObject.SetActive(false);
            if (c1TargetBeacon) c1TargetBeacon.gameObject.SetActive(false);
            if (c1TargetHalo) c1TargetHalo.gameObject.SetActive(false);
            if (c1CoachHand) c1CoachHand.gameObject.SetActive(false);
            if (c1TrailDots != null)
                for (int i = 0; i < c1TrailDots.Length; i++)
                    if (c1TrailDots[i]) c1TrailDots[i].gameObject.SetActive(false);
        }

        private void RenderTapTargetCue(Vector2 pos, float tapPhase, float guideAlpha)
        {
            if (c1TargetBeacon) c1TargetBeacon.gameObject.SetActive(false);
            if (c1TrailDots != null)
                for (int i = 0; i < c1TrailDots.Length; i++)
                    if (c1TrailDots[i]) c1TrailDots[i].gameObject.SetActive(false);

            float fade = Mathf.Clamp01(guideAlpha);
            if (fade <= 0.01f)
            {
                if (c1TapRippleA) c1TapRippleA.gameObject.SetActive(false);
                if (c1TapRippleB) c1TapRippleB.gameObject.SetActive(false);
                if (c1TargetHalo) c1TargetHalo.gameObject.SetActive(false);
                if (c1CoachHand) c1CoachHand.gameObject.SetActive(false);
                return;
            }

            if (tapPhase >= 0f)
            {
                // Synchronized 1:1 with the 3D hand's exact fingertip kiss at tapPhase == 0.50!
                // 1) Gentle breathing anchor halo right under the fingertip that softly tightens as finger presses down
                if (c1TargetHalo)
                {
                    c1TargetHalo.gameObject.SetActive(true);
                    float distToTouch = Mathf.Abs(Mathf.DeltaAngle(tapPhase * 360f, 180f)) / 180f;
                    float pressFocus = Mathf.Clamp01(1f - distToTouch / 0.25f);
                    float haloSize = Mathf.Lerp(32f, 22f, pressFocus * pressFocus);
                    c1TargetHalo.rectTransform.anchoredPosition = pos;
                    c1TargetHalo.rectTransform.sizeDelta = new Vector2(haloSize, haloSize);
                    float haloAlpha = (0.34f + pressFocus * 0.42f) * fade;
                    c1TargetHalo.border = new Color(C1GoldRim.r, C1GoldRim.g, C1GoldRim.b, haloAlpha);
                    c1TargetHalo.color = new Color(C1GoldRim.r, C1GoldRim.g, C1GoldRim.b, 0.14f * pressFocus * fade);
                }

                // 2) Silky double water-ripple blooming outward the EXACT millisecond fingertip touches at u = 0.50!
                float sinceTouch = Mathf.Repeat(tapPhase - 0.50f, 1f);
                if (sinceTouch < 0.42f)
                    UpdateExpandingRing(c1TapRippleA, pos, sinceTouch / 0.42f, 20f, 92f, C1GoldRim, 0.88f * fade);
                else if (c1TapRippleA)
                    c1TapRippleA.gameObject.SetActive(false);

                if (sinceTouch >= 0.09f && sinceTouch < 0.51f)
                    UpdateExpandingRing(c1TapRippleB, pos, (sinceTouch - 0.09f) / 0.42f, 18f, 76f, C1GoldRim, 0.62f * fade);
                else if (c1TapRippleB)
                    c1TapRippleB.gameObject.SetActive(false);
            }
            else
            {
                // Fallback when 3D hand is absent
                if (c1TargetHalo) c1TargetHalo.gameObject.SetActive(false);
                float tA = Mathf.Repeat(c1CoachAnimTime * 0.55f, 1f);
                float tB = Mathf.Repeat(c1CoachAnimTime * 0.55f + 0.50f, 1f);
                UpdateExpandingRing(c1TapRippleA, pos, tA, 28f, 84f, C1GoldRim, 0.82f * fade);
                UpdateExpandingRing(c1TapRippleB, pos, tB, 28f, 84f, C1GoldRim, 0.58f * fade);
            }

            if (c1CoachHand)
            {
                bool show = c1HandAlpha > 0.01f;
                c1CoachHand.gameObject.SetActive(show);
                if (show)
                {
                    float tapCycle = Mathf.Repeat(c1CoachAnimTime * 0.55f, 1f);
                    float press = tapCycle < 0.24f
                        ? Mathf.Sin((tapCycle / 0.24f) * Mathf.PI)
                        : 0f;
                    float hoverY = Mathf.Sin(c1CoachAnimTime * 2.6f) * 3.5f;
                    c1CoachHand.anchoredPosition = pos + new Vector2(10f - press * 5f, -6f + hoverY - press * 7f);
                    c1CoachHand.localScale = Vector3.one * (1.0f - press * 0.14f);
                    c1CoachHand.localRotation = Quaternion.Euler(0f, 0f, -12f + press * 14f);
                    c1CoachHandGroup.alpha = c1HandAlpha * fade;
                }
            }
        }

        private void RenderDragToSlotCue(Vector2 src, Vector2 dst, bool showHand, bool inSnapZone)
        {
            Vector2 mid = (src + dst) * 0.5f;
            float dist = Vector2.Distance(src, dst);
            float arcLift = Mathf.Clamp(dist * 0.28f, 24f, 72f);
            Vector2 ctrl = mid + new Vector2(0f, arcLift);

            // 1) Shimmering curved pearl path — automatically hides once piece enters snap zone or gets close (never stacks into a pile!)
            bool showDots = !inSnapZone && dist > 42f;
            float waveHead = Mathf.Repeat(c1CoachAnimTime * 1.15f, 1.35f);
            if (c1TrailDots != null)
            {
                for (int i = 0; i < c1TrailDots.Length; i++)
                {
                    var dot = c1TrailDots[i];
                    if (!dot) continue;
                    dot.gameObject.SetActive(showDots);
                    if (!showDots) continue;

                    float t = (i + 0.7f) / (C1TrailDotCount + 0.4f);
                    dot.rectTransform.anchoredPosition = EvalQuadraticBezier(src, ctrl, dst, t);

                    float waveDist = Mathf.Abs(t - waveHead);
                    float glow = Mathf.Exp(-waveDist * waveDist * 18f);
                    float size = Mathf.Lerp(8.5f, 14.5f, glow);
                    dot.rectTransform.sizeDelta = new Vector2(size, size);
                    Color c = Color.Lerp(C1GoldRim, Color.white, glow * 0.45f);
                    c.a = Mathf.Lerp(0.45f, 0.96f, glow);
                    dot.color = c;
                    dot.border = new Color(1f, 1f, 1f, c.a);
                }
            }

            // 2) Pulsing Target Slot Beacon (Gold while aiming -> crisp Emerald-Lime inside snap zone during 1st-piece tutorial)
            Color beaconColor = inSnapZone ? C1SnapEmerald : C1GoldRim;
            float beaconFreq = inSnapZone ? 7.5f : 3.6f;
            if (c1TargetBeacon)
            {
                c1TargetBeacon.gameObject.SetActive(true);
                c1TargetBeacon.rectTransform.anchoredPosition = dst;
                float pulse = 1f + Mathf.Sin(c1CoachAnimTime * beaconFreq) * (inSnapZone ? 0.14f : 0.09f);
                c1TargetBeacon.rectTransform.sizeDelta = new Vector2(54f * pulse, 54f * pulse);
                c1TargetBeacon.border = beaconColor;
                c1TargetBeacon.color = new Color(beaconColor.r, beaconColor.g, beaconColor.b, inSnapZone ? 0.20f : 0.08f);
            }
            float haloT = Mathf.Repeat(c1CoachAnimTime * (inSnapZone ? 1.45f : 0.90f), 1f);
            UpdateExpandingRing(c1TargetHalo, dst, haloT, 44f, inSnapZone ? 96f : 82f, beaconColor, inSnapZone ? 0.88f : 0.62f);

            // 3) 4-Beat Animated Drag Hand gliding along the Bezier arc (only when ShowHand == true)
            if (c1TapRippleB) c1TapRippleB.gameObject.SetActive(false);
            if (c1CoachHand)
            {
                bool activeHand = showHand && c1HandAlpha > 0.01f;
                c1CoachHand.gameObject.SetActive(activeHand);
                if (activeHand)
                {
                    const float cycleDuration = 2.05f;
                    float u = Mathf.Repeat(c1CoachAnimTime, cycleDuration) / cycleDuration;

                    Vector2 handPos;
                    float handScale = 1f;
                    float handTilt = -8f;
                    float cycleAlpha = 1f;

                    if (u < 0.18f)
                    {
                        float k = u / 0.18f;
                        handPos = src + new Vector2(0f, (1f - k) * 14f);
                        handScale = Mathf.Lerp(1.08f, 0.88f, k * k);
                        handTilt = Mathf.Lerp(-4f, -14f, k);
                        cycleAlpha = Mathf.Clamp01(k * 1.5f);
                        UpdateExpandingRing(c1TapRippleA, src, k, 24f, 64f, C1GoldRim, 0.80f);
                    }
                    else if (u < 0.74f)
                    {
                        float k = (u - 0.18f) / 0.56f;
                        float smooth = k * k * (3f - 2f * k);
                        handPos = EvalQuadraticBezier(src, ctrl, dst, smooth);
                        Vector2 nextPos = EvalQuadraticBezier(src, ctrl, dst, Mathf.Min(1f, smooth + 0.04f));
                        Vector2 dir = nextPos - handPos;
                        handScale = 0.88f;
                        handTilt = Mathf.Clamp(-dir.x * 0.45f, -16f, 16f);
                        if (c1TapRippleA) c1TapRippleA.gameObject.SetActive(false);
                    }
                    else if (u < 0.88f)
                    {
                        float k = (u - 0.74f) / 0.14f;
                        handPos = dst + new Vector2(0f, k * 8f);
                        handScale = Mathf.Lerp(0.88f, 1.06f, k);
                        handTilt = Mathf.Lerp(-8f, 4f, k);
                        UpdateExpandingRing(c1TapRippleA, dst, k, 32f, 84f, C1SnapEmerald, 0.90f);
                    }
                    else
                    {
                        float k = (u - 0.88f) / 0.12f;
                        handPos = dst + new Vector2(0f, 8f + k * 8f);
                        handScale = 1.06f;
                        cycleAlpha = 1f - k;
                        if (c1TapRippleA) c1TapRippleA.gameObject.SetActive(false);
                    }

                    c1CoachHand.anchoredPosition = handPos;
                    c1CoachHand.localScale = Vector3.one * handScale;
                    c1CoachHand.localRotation = Quaternion.Euler(0f, 0f, handTilt);
                    c1CoachHandGroup.alpha = c1HandAlpha * cycleAlpha;
                }
                else if (c1TapRippleA)
                {
                    c1TapRippleA.gameObject.SetActive(false);
                }
            }
        }

        private static Vector2 EvalQuadraticBezier(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            float inv = 1f - t;
            return inv * inv * a + 2f * inv * t * b + t * t * c;
        }

        private static void UpdateExpandingRing(UiShape ring, Vector2 pos, float t, float minSize, float maxSize, Color color, float maxAlpha)
        {
            if (!ring) return;
            ring.gameObject.SetActive(true);
            float inv = 1f - Mathf.Clamp01(t);
            float easeOut = 1f - inv * inv * inv; // Cubic ease-out for silky water-ripple bloom!
            float size = Mathf.Lerp(minSize, maxSize, easeOut);
            ring.rectTransform.anchoredPosition = pos;
            ring.rectTransform.sizeDelta = new Vector2(size, size);
            float fadeIn = Mathf.Clamp01(t / 0.12f);
            float fadeOut = inv * inv;
            float alpha = maxAlpha * fadeIn * fadeOut;
            ring.border = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
        }
    }
}
