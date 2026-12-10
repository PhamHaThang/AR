using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private RectTransform thinkingHudRoot;
        private RectTransform thinkingBarBox;
        private UiShape thinkingTrack;
        private UiShape thinkingFill;
        private UiShape thinkingFillGloss;
        private UiShape thinkingGlow;
        private RectTransform thinkingCarThumb;
        private Image thinkingCarImage;
        private UiShape thinkingCarFallback;
        private RectTransform thinkingGoalStar;
        private Image thinkingGoalStarImage;
        private Text thinkingCountLabel;

        private readonly int[] milestoneThresholds = { 3, 6, 9 };
        private Image[] milestoneGemImages;
        private UiShape[] milestoneIdleDots;
        private float[] milestonePopTimers;
        private bool[] milestoneReached;

        private RectTransform dragGuideRoot;
        private RectTransform dragHandKnob;
        private RectTransform dragArrowLeft;
        private RectTransform dragArrowRight;
        private UiShape dragTrailFill;
        private CanvasGroup dragGuideGroup;

        private bool thinkingHudVisible;
        private bool dragGuideActive;
        private int thinkingShownLevel;
        private int thinkingMaxLevel = 10;
        private float thinkingFillRatio;
        private float thinkingTargetRatio;
        private float thinkingGlowTimer;
        private float thinkingRedFlashTimer;
        private float thinkingShakeTimer;
        private float thinkingHudTime;
        private float dragGuideAnimTime;
        private float dragGuideVis;
        private float dragGuideDelay;

        private static readonly Color ThinkingTrackGroove = new Color32(224, 241, 250, 255);
        private static readonly Color ThinkingTrackBorder = new Color32(194, 223, 240, 255);
        private static readonly Color ThinkingRedFlash = new Color32(226, 72, 66, 255);
        private static readonly Color ThinkingAmbientShadow = new Color32(31, 26, 20, 68);

        private void EnsureChapterTwoHud()
        {
            if (thinkingHudRoot != null) return;

            RectTransform scanRoot = Root(ScreenId.Scan);

            // 1) Compact, Razor-Clean Storybook Progress Bar matched 1:1 with the Back (<) button!
            // Back button on Scan: x = 16..59.5, top = -62, face height = 44 (+4px bevel down to -110).
            // Progress bar: x = 72..-16 (symmetrical 16px outer margins!), top = -62, face height = 44 (+4px bevel = -110)!
            var hudGo = new GameObject("Thanh tiến trình C2", typeof(RectTransform));
            thinkingHudRoot = hudGo.GetComponent<RectTransform>();
            thinkingHudRoot.SetParent(scanRoot, false);
            thinkingHudRoot.anchorMin = new Vector2(0f, 1f);
            thinkingHudRoot.anchorMax = new Vector2(1f, 1f);
            thinkingHudRoot.pivot = new Vector2(0.5f, 1f);
            thinkingHudRoot.offsetMin = new Vector2(72f, -106f);
            thinkingHudRoot.offsetMax = new Vector2(-16f, -62f);

            thinkingBarBox = new GameObject("Khung thanh tiến trình", typeof(RectTransform)).GetComponent<RectTransform>();
            thinkingBarBox.SetParent(thinkingHudRoot, false);
            AppScreenLayout.Stretch(thinkingBarBox);

            // Warm golden halo pulse behind the pill when +1 letter is collected
            thinkingGlow = new GameObject("Phát sáng tiến trình", typeof(RectTransform)).AddComponent<UiShape>();
            thinkingGlow.transform.SetParent(thinkingBarBox, false);
            AppScreenLayout.Stretch(thinkingGlow.rectTransform, new Vector2(-5f, -5f), new Vector2(5f, 5f));
            thinkingGlow.color = new Color(1f, 0.88f, 0.40f, 0f);
            thinkingGlow.radius = 25f;
            thinkingGlow.raycastTarget = false;

            // Soft cocoa ambient drop shadow over live AR camera feed
            var ambient = new GameObject("Bóng mềm", typeof(RectTransform)).AddComponent<UiShape>();
            ambient.transform.SetParent(thinkingBarBox, false);
            AppScreenLayout.Stretch(ambient.rectTransform, new Vector2(2f, -7f), new Vector2(-2f, -2f));
            ambient.color = ThinkingAmbientShadow;
            ambient.radius = 22f;
            ambient.raycastTarget = false;

            // Exact 4px Figma 3D bevel shadow (aligns bottom flush with Back button at y = -110!)
            var bevel = new GameObject("Bóng nổi 3D", typeof(RectTransform)).AddComponent<UiShape>();
            bevel.transform.SetParent(thinkingBarBox, false);
            AppScreenLayout.Stretch(bevel.rectTransform, new Vector2(0f, -4f), new Vector2(0f, -4f));
            bevel.color = SettingsShadow;
            bevel.radius = 22f;
            bevel.raycastTarget = false;

            // Warm Cream storybook capsule
            var card = new GameObject("Nền thanh", typeof(RectTransform)).AddComponent<UiShape>();
            card.transform.SetParent(thinkingBarBox, false);
            AppScreenLayout.Stretch(card.rectTransform);
            card.color = Cream;
            card.border = CardBorder;
            card.borderWidth = 1.5f;
            card.radius = 22f;
            card.raycastTarget = false;

            // Slim recessed glossy progress track
            var trackArea = new GameObject("Vùng thanh tiến độ", typeof(RectTransform)).GetComponent<RectTransform>();
            trackArea.SetParent(thinkingBarBox, false);
            trackArea.anchorMin = new Vector2(0f, 0.5f);
            trackArea.anchorMax = new Vector2(1f, 0.5f);
            trackArea.pivot = new Vector2(0.5f, 0.5f);
            trackArea.offsetMin = new Vector2(18f, -7f);
            trackArea.offsetMax = new Vector2(-88f, 7f);

            thinkingTrack = new GameObject("Rãnh tiến độ", typeof(RectTransform)).AddComponent<UiShape>();
            thinkingTrack.transform.SetParent(trackArea, false);
            AppScreenLayout.Stretch(thinkingTrack.rectTransform);
            thinkingTrack.color = ThinkingTrackGroove;
            thinkingTrack.border = ThinkingTrackBorder;
            thinkingTrack.borderWidth = 1.5f;
            thinkingTrack.radius = 7f;
            thinkingTrack.raycastTarget = false;

            // Glossy filled bar
            thinkingFill = new GameObject("Thanh đầy", typeof(RectTransform)).AddComponent<UiShape>();
            thinkingFill.transform.SetParent(trackArea, false);
            thinkingFill.rectTransform.anchorMin = new Vector2(0f, 0f);
            thinkingFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            thinkingFill.rectTransform.offsetMin = new Vector2(1.25f, 1.25f);
            thinkingFill.rectTransform.offsetMax = new Vector2(-1.25f, -1.25f);
            thinkingFill.color = Green;
            thinkingFill.radius = 6f;
            thinkingFill.raycastTarget = false;

            // Juicy glossy highlight strip along top half of the fill bar
            thinkingFillGloss = new GameObject("Ánh bóng thanh", typeof(RectTransform)).AddComponent<UiShape>();
            thinkingFillGloss.transform.SetParent(thinkingFill.rectTransform, false);
            thinkingFillGloss.rectTransform.anchorMin = new Vector2(0f, 0.54f);
            thinkingFillGloss.rectTransform.anchorMax = new Vector2(1f, 0.88f);
            thinkingFillGloss.rectTransform.offsetMin = new Vector2(4f, 0f);
            thinkingFillGloss.rectTransform.offsetMax = new Vector2(-4f, 0f);
            thinkingFillGloss.color = new Color(1f, 1f, 1f, 0.42f);
            thinkingFillGloss.radius = 3f;
            thinkingFillGloss.raycastTarget = false;

            // Milestone gems at 3 - 6 - 9 (sprout into glowing green-gold star gems when reached!)
            milestoneIdleDots = new UiShape[milestoneThresholds.Length];
            milestoneGemImages = new Image[milestoneThresholds.Length];
            milestonePopTimers = new float[milestoneThresholds.Length];
            milestoneReached = new bool[milestoneThresholds.Length];
            Sprite gemSprite = defaults ? defaults.c2ProgressMilestoneGem : null;

            for (int i = 0; i < milestoneThresholds.Length; i++)
            {
                int m = milestoneThresholds[i];
                float u = m / 10f;
                var holder = new GameObject($"Mốc {m}", typeof(RectTransform)).GetComponent<RectTransform>();
                holder.SetParent(trackArea, false);
                holder.anchorMin = new Vector2(u, 0.5f);
                holder.anchorMax = new Vector2(u, 0.5f);
                holder.pivot = new Vector2(0.5f, 0.5f);
                holder.sizeDelta = new Vector2(15f, 15f);
                holder.anchoredPosition = Vector2.zero;

                var idle = new GameObject("Chấm chờ", typeof(RectTransform)).AddComponent<UiShape>();
                idle.transform.SetParent(holder, false);
                idle.rectTransform.anchorMin = idle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                idle.rectTransform.sizeDelta = new Vector2(7.5f, 7.5f);
                idle.color = Color.white;
                idle.border = ThinkingTrackBorder;
                idle.borderWidth = 1.25f;
                idle.ellipse = true;
                idle.raycastTarget = false;
                milestoneIdleDots[i] = idle;

                var gemGo = new GameObject("Ngọc mốc", typeof(RectTransform));
                gemGo.transform.SetParent(holder, false);
                var gemRt = gemGo.GetComponent<RectTransform>();
                gemRt.anchorMin = gemRt.anchorMax = new Vector2(0.5f, 0.5f);
                gemRt.sizeDelta = new Vector2(15f, 15f);
                if (gemSprite)
                {
                    var img = gemGo.AddComponent<Image>();
                    img.sprite = gemSprite;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    milestoneGemImages[i] = img;
                }
                else
                {
                    var dot = gemGo.AddComponent<UiShape>();
                    dot.color = Gold;
                    dot.border = Color.white;
                    dot.borderWidth = 1.5f;
                    dot.ellipse = true;
                    dot.raycastTarget = false;
                }
                gemGo.SetActive(false);
            }

            // Compact Milo & Chó Đồng Hồ illustrated red convertible riding crisply along the track!
            thinkingCarThumb = new GameObject("Xe Milo tiến độ", typeof(RectTransform)).GetComponent<RectTransform>();
            thinkingCarThumb.SetParent(trackArea, false);
            thinkingCarThumb.anchorMin = new Vector2(0f, 0.5f);
            thinkingCarThumb.anchorMax = new Vector2(0f, 0.5f);
            thinkingCarThumb.pivot = new Vector2(0.5f, 0.45f);
            thinkingCarThumb.sizeDelta = new Vector2(40f, 27f);
            thinkingCarThumb.anchoredPosition = new Vector2(0f, 4f);

            Sprite carSprite = defaults ? defaults.c2ProgressCarIcon : null;
            if (carSprite)
            {
                thinkingCarImage = new GameObject("Ảnh xe Milo", typeof(RectTransform)).AddComponent<Image>();
                thinkingCarImage.transform.SetParent(thinkingCarThumb, false);
                AppScreenLayout.Stretch(thinkingCarImage.rectTransform);
                thinkingCarImage.sprite = carSprite;
                thinkingCarImage.preserveAspect = true;
                thinkingCarImage.raycastTarget = false;
            }
            else
            {
                thinkingCarFallback = new GameObject("Thân xe dự phòng", typeof(RectTransform)).AddComponent<UiShape>();
                thinkingCarFallback.transform.SetParent(thinkingCarThumb, false);
                AppScreenLayout.Stretch(thinkingCarFallback.rectTransform, new Vector2(6f, 4f), new Vector2(-6f, -4f));
                thinkingCarFallback.color = new Color32(214, 62, 46, 255);
                thinkingCarFallback.border = Color.white;
                thinkingCarFallback.borderWidth = 1.5f;
                thinkingCarFallback.radius = 7f;
                thinkingCarFallback.raycastTarget = false;
            }

            // Clean, crisp counter label ("0/10") + Golden Star badge with zero overlap!
            thinkingCountLabel = new GameObject("Số tiến độ", typeof(RectTransform)).AddComponent<Text>();
            thinkingCountLabel.transform.SetParent(thinkingBarBox, false);
            thinkingCountLabel.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            thinkingCountLabel.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            thinkingCountLabel.rectTransform.pivot = new Vector2(1f, 0.5f);
            thinkingCountLabel.rectTransform.sizeDelta = new Vector2(44f, 26f);
            thinkingCountLabel.rectTransform.anchoredPosition = new Vector2(-42f, 0f);
            thinkingCountLabel.font = heavyTitleFont ? heavyTitleFont : titleFont;
            thinkingCountLabel.fontSize = 15;
            thinkingCountLabel.color = DeepGreen;
            thinkingCountLabel.alignment = TextAnchor.MiddleRight;
            thinkingCountLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            thinkingCountLabel.verticalOverflow = VerticalWrapMode.Overflow;
            thinkingCountLabel.text = "0/10";
            thinkingCountLabel.raycastTarget = false;

            // Crisp Golden Star + Forest Leaves Goal Emblem tucked cleanly on the right end
            thinkingGoalStar = new GameObject("Ngôi sao đích", typeof(RectTransform)).GetComponent<RectTransform>();
            thinkingGoalStar.SetParent(thinkingBarBox, false);
            thinkingGoalStar.anchorMin = new Vector2(1f, 0.5f);
            thinkingGoalStar.anchorMax = new Vector2(1f, 0.5f);
            thinkingGoalStar.pivot = new Vector2(0.5f, 0.5f);
            thinkingGoalStar.sizeDelta = new Vector2(30f, 30f);
            thinkingGoalStar.anchoredPosition = new Vector2(-21f, 0.5f);

            Sprite starSprite = defaults ? defaults.c2ProgressGoalStar : null;
            if (starSprite)
            {
                thinkingGoalStarImage = thinkingGoalStar.gameObject.AddComponent<Image>();
                thinkingGoalStarImage.sprite = starSprite;
                thinkingGoalStarImage.preserveAspect = true;
                thinkingGoalStarImage.raycastTarget = false;
            }
            else
            {
                var fallbackStar = thinkingGoalStar.gameObject.AddComponent<UiShape>();
                fallbackStar.color = Gold;
                fallbackStar.border = Color.white;
                fallbackStar.borderWidth = 2f;
                fallbackStar.ellipse = true;
                fallbackStar.raycastTarget = false;
            }

            thinkingHudRoot.gameObject.SetActive(false);

            // 2) Bottom Illustrated Storybook Drag-Left/Right Guide (only shown at level 0!)
            dragGuideRoot = new GameObject("Chỉ dẫn kéo xe C2", typeof(RectTransform)).GetComponent<RectTransform>();
            dragGuideRoot.SetParent(scanRoot, false);
            dragGuideRoot.anchorMin = new Vector2(0.5f, 0f);
            dragGuideRoot.anchorMax = new Vector2(0.5f, 0f);
            dragGuideRoot.pivot = new Vector2(0.5f, 0f);
            dragGuideRoot.sizeDelta = new Vector2(284f, 94f);
            dragGuideRoot.anchoredPosition = new Vector2(0f, 24f);
            dragGuideGroup = dragGuideRoot.gameObject.AddComponent<CanvasGroup>();
            dragGuideGroup.blocksRaycasts = false;
            dragGuideGroup.interactable = false;

            // Matching 3D Cream Storybook Capsule (ambient shadow + 3D bevel + warm cream surface)
            var guideAmbient = new GameObject("Bóng mềm chỉ dẫn", typeof(RectTransform)).AddComponent<UiShape>();
            guideAmbient.transform.SetParent(dragGuideRoot, false);
            AppScreenLayout.Stretch(guideAmbient.rectTransform, new Vector2(3f, -9f), new Vector2(-3f, -3f));
            guideAmbient.color = ThinkingAmbientShadow;
            guideAmbient.radius = 28f;
            guideAmbient.raycastTarget = false;

            var guideBevel = new GameObject("Bóng nổi chỉ dẫn", typeof(RectTransform)).AddComponent<UiShape>();
            guideBevel.transform.SetParent(dragGuideRoot, false);
            AppScreenLayout.Stretch(guideBevel.rectTransform, new Vector2(0f, -4f), new Vector2(0f, -4f));
            guideBevel.color = SettingsShadow;
            guideBevel.radius = 28f;
            guideBevel.raycastTarget = false;

            var guideBg = new GameObject("Nền chỉ dẫn", typeof(RectTransform)).AddComponent<UiShape>();
            guideBg.transform.SetParent(dragGuideRoot, false);
            AppScreenLayout.Stretch(guideBg.rectTransform);
            guideBg.color = Cream;
            guideBg.border = CardBorder;
            guideBg.borderWidth = 2f;
            guideBg.radius = 28f;
            guideBg.raycastTarget = false;

            // Recessed sky-cream swipe groove
            var swipeGroove = new GameObject("Rãnh kéo", typeof(RectTransform)).AddComponent<UiShape>();
            swipeGroove.transform.SetParent(dragGuideRoot, false);
            swipeGroove.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            swipeGroove.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            swipeGroove.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            swipeGroove.rectTransform.sizeDelta = new Vector2(150f, 12f);
            swipeGroove.rectTransform.anchoredPosition = new Vector2(0f, -24f);
            swipeGroove.color = ThinkingTrackGroove;
            swipeGroove.border = ThinkingTrackBorder;
            swipeGroove.borderWidth = 1.5f;
            swipeGroove.radius = 6f;
            swipeGroove.raycastTarget = false;

            // Glowing soft golden-green swipe motion trail inside the groove
            dragTrailFill = new GameObject("Vệt kéo sáng", typeof(RectTransform)).AddComponent<UiShape>();
            dragTrailFill.transform.SetParent(swipeGroove.rectTransform, false);
            dragTrailFill.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            dragTrailFill.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            dragTrailFill.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            dragTrailFill.rectTransform.offsetMin = new Vector2(0f, 1.5f);
            dragTrailFill.rectTransform.offsetMax = new Vector2(0f, -1.5f);
            dragTrailFill.color = new Color32(172, 209, 88, 220);
            dragTrailFill.radius = 5f;
            dragTrailFill.raycastTarget = false;

            // Chunky golden storybook left & right swipe arrows flanking the groove
            Sprite arrowSprite = defaults ? defaults.c2SwipeArrowIcon : null;
            dragArrowLeft = CreateSwipeArrow(dragGuideRoot, "Mũi tên trái", arrowSprite, -96f, flipX: true);
            dragArrowRight = CreateSwipeArrow(dragGuideRoot, "Mũi tên phải", arrowSprite, 96f, flipX: false);

            // Cute illustrated storybook pointing hand gliding along the groove (clear breathing room above caption!)
            dragHandKnob = new GameObject("Bàn tay kéo", typeof(RectTransform)).GetComponent<RectTransform>();
            dragHandKnob.SetParent(dragGuideRoot, false);
            dragHandKnob.anchorMin = new Vector2(0.5f, 1f);
            dragHandKnob.anchorMax = new Vector2(0.5f, 1f);
            dragHandKnob.pivot = new Vector2(0.37f, 0.88f); // Pivot right at index fingertip!
            dragHandKnob.sizeDelta = new Vector2(48f, 48f);
            dragHandKnob.anchoredPosition = new Vector2(0f, -20f);

            Sprite handSprite = defaults ? defaults.c2DragHandIcon : null;
            if (handSprite)
            {
                var handImg = new GameObject("Ảnh bàn tay", typeof(RectTransform)).AddComponent<Image>();
                handImg.transform.SetParent(dragHandKnob, false);
                AppScreenLayout.Stretch(handImg.rectTransform);
                handImg.sprite = handSprite;
                handImg.preserveAspect = true;
                handImg.raycastTarget = false;
            }
            else
            {
                var knobCircle = new GameObject("Vòng chạm", typeof(RectTransform)).AddComponent<UiShape>();
                knobCircle.transform.SetParent(dragHandKnob, false);
                AppScreenLayout.Stretch(knobCircle.rectTransform, new Vector2(10f, 10f), new Vector2(-10f, -10f));
                knobCircle.color = Gold;
                knobCircle.border = Color.white;
                knobCircle.borderWidth = 3f;
                knobCircle.ellipse = true;
                knobCircle.raycastTarget = false;
            }

            var guideText = new GameObject("Nhãn chỉ dẫn", typeof(RectTransform)).AddComponent<Text>();
            guideText.transform.SetParent(dragGuideRoot, false);
            guideText.rectTransform.anchorMin = new Vector2(0f, 0f);
            guideText.rectTransform.anchorMax = new Vector2(1f, 0f);
            guideText.rectTransform.pivot = new Vector2(0.5f, 0f);
            guideText.rectTransform.sizeDelta = new Vector2(-18f, 26f);
            guideText.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            guideText.font = titleFont ? titleFont : boldFont;
            guideText.fontSize = 14;
            guideText.color = Ink;
            guideText.alignment = TextAnchor.MiddleCenter;
            guideText.horizontalOverflow = HorizontalWrapMode.Overflow;
            guideText.verticalOverflow = VerticalWrapMode.Overflow;
            guideText.text = "Kéo trái / phải lái xe ăn chữ J và số!";
            guideText.raycastTarget = false;

            dragGuideRoot.gameObject.SetActive(false);
        }

        private RectTransform CreateSwipeArrow(RectTransform parent, string name, Sprite sprite, float xPos, bool flipX)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(22f, 22f);
            rt.anchoredPosition = new Vector2(xPos, -24f);
            if (sprite)
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = sprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                if (flipX) rt.localScale = new Vector3(-1f, 1f, 1f);
            }
            else
            {
                var txt = rt.gameObject.AddComponent<Text>();
                txt.font = heavyTitleFont ? heavyTitleFont : titleFont;
                txt.fontSize = 18;
                txt.color = Gold;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.text = flipX ? "◀" : "▶";
                txt.raycastTarget = false;
            }
            return rt;
        }

        private void ShowChapterTwoHud(bool show, int level = 0, int maxLevel = 10, bool showGuide = false)
        {
            thinkingHudVisible = show;
            if (!show)
            {
                dragGuideActive = false;
                dragGuideVis = 0f;
                dragGuideDelay = 0f;
                if (thinkingHudRoot != null) thinkingHudRoot.gameObject.SetActive(false);
                if (dragGuideRoot != null) dragGuideRoot.gameObject.SetActive(false);
                return;
            }

            EnsureChapterTwoHud();
            thinkingMaxLevel = Mathf.Max(1, maxLevel);
            thinkingShownLevel = Mathf.Clamp(level, 0, thinkingMaxLevel);
            thinkingTargetRatio = thinkingShownLevel / (float)thinkingMaxLevel;
            thinkingFillRatio = thinkingTargetRatio;
            thinkingGlowTimer = 0f;
            thinkingRedFlashTimer = 0f;
            thinkingShakeTimer = 0f;
            thinkingHudTime = 0f;
            thinkingHudRoot.gameObject.SetActive(true);
            RefreshMilestones(animateNew: false);
            ApplyThinkingBarVisuals();
            SetChapterTwoDragGuide(showGuide);
        }

        private void OnThinkingChanged(int level, int delta)
        {
            if (!thinkingHudVisible) return;
            EnsureChapterTwoHud();
            thinkingShownLevel = Mathf.Clamp(level, 0, thinkingMaxLevel);
            thinkingTargetRatio = thinkingShownLevel / (float)thinkingMaxLevel;

            if (delta > 0)
            {
                thinkingGlowTimer = 0.55f;
                thinkingRedFlashTimer = 0f;
            }
            else if (delta < 0)
            {
                thinkingRedFlashTimer = 0.55f;
                thinkingShakeTimer = 0.34f;
                thinkingGlowTimer = 0f;
            }
            RefreshMilestones(animateNew: true);
            ApplyThinkingBarVisuals();
        }

        private void RefreshMilestones(bool animateNew)
        {
            if (milestoneReached == null) return;
            for (int i = 0; i < milestoneThresholds.Length; i++)
            {
                bool hit = thinkingShownLevel >= milestoneThresholds[i];
                if (hit && !milestoneReached[i] && animateNew)
                    milestonePopTimers[i] = 0.45f;
                milestoneReached[i] = hit;

                if (milestoneIdleDots != null && milestoneIdleDots[i])
                    milestoneIdleDots[i].gameObject.SetActive(!hit);
                if (milestoneGemImages != null && milestoneGemImages[i])
                    milestoneGemImages[i].gameObject.SetActive(hit);
            }
        }

        private void SetChapterTwoDragGuide(bool show)
        {
            dragGuideActive = show && thinkingHudVisible;
            if (!dragGuideRoot) return;
            if (dragGuideActive)
            {
                if (!dragGuideRoot.gameObject.activeSelf)
                {
                    dragGuideAnimTime = 0f;
                    dragGuideVis = 0f;
                    dragGuideDelay = 0.35f;
                    if (dragGuideGroup) dragGuideGroup.alpha = 0f;
                    dragGuideRoot.anchoredPosition = new Vector2(0f, 10f);
                    dragGuideRoot.gameObject.SetActive(true);
                }
            }
            else
            {
                dragGuideDelay = 0f;
            }
        }

        private void ApplyThinkingBarVisuals()
        {
            if (thinkingCountLabel)
                thinkingCountLabel.text = $"{thinkingShownLevel}/{thinkingMaxLevel}";
            float r = Mathf.Clamp01(thinkingFillRatio);
            if (thinkingFill)
            {
                thinkingFill.rectTransform.anchorMax = new Vector2(r, 1f);
                thinkingFill.gameObject.SetActive(r > 0.008f);
            }
            if (thinkingCarThumb)
            {
                // Keep Milo's car neatly tucked inside the pill edges even at 0/10 and 10/10!
                float carU = Mathf.Lerp(0.05f, 0.96f, r);
                thinkingCarThumb.anchorMin = new Vector2(carU, 0.5f);
                thinkingCarThumb.anchorMax = new Vector2(carU, 0.5f);
                float bob = Mathf.Sin(thinkingHudTime * 7.5f) * 0.9f;
                thinkingCarThumb.anchoredPosition = new Vector2(0f, 3.5f + bob);
            }
        }

        private void UpdateChapterTwoHud()
        {
            if (!thinkingHudVisible || !thinkingHudRoot || !thinkingHudRoot.gameObject.activeSelf)
                return;

            float dt = Time.unscaledDeltaTime;
            thinkingHudTime += dt;

            if (!Mathf.Approximately(thinkingFillRatio, thinkingTargetRatio))
                thinkingFillRatio = Mathf.MoveTowards(thinkingFillRatio, thinkingTargetRatio, dt * 1.9f);
            ApplyThinkingBarVisuals();

            // Milestone gem spring pop animation
            if (milestonePopTimers != null && milestoneGemImages != null)
            {
                for (int i = 0; i < milestonePopTimers.Length; i++)
                {
                    if (milestonePopTimers[i] <= 0f || !milestoneGemImages[i]) continue;
                    milestonePopTimers[i] = Mathf.Max(0f, milestonePopTimers[i] - dt);
                    float u = 1f - milestonePopTimers[i] / 0.45f;
                    float scale = 1f + Mathf.Sin(u * Mathf.PI) * 0.45f;
                    milestoneGemImages[i].rectTransform.localScale = Vector3.one * scale;
                }
            }

            // Positive golden glow pulse (+1 letter)
            if (thinkingGlowTimer > 0f)
            {
                thinkingGlowTimer = Mathf.Max(0f, thinkingGlowTimer - dt);
                float u = thinkingGlowTimer / 0.55f;
                float pulse = Mathf.Sin(u * Mathf.PI);
                if (thinkingGlow)
                    thinkingGlow.color = new Color(1f, 0.88f, 0.40f, pulse * 0.72f);
                if (thinkingFill)
                    thinkingFill.color = Color.Lerp(Green, Gold, pulse * 0.65f);
                if (thinkingCarThumb)
                {
                    thinkingCarThumb.localScale = Vector3.one * (1f + pulse * 0.24f);
                    thinkingCarThumb.localRotation = Quaternion.Euler(0f, 0f, pulse * 8f);
                }
                if (thinkingGoalStar)
                    thinkingGoalStar.localScale = Vector3.one * (1f + pulse * 0.16f);
            }
            else if (thinkingRedFlashTimer > 0f)
            {
                // Negative coral-red flash (-1 obstacle)
                thinkingRedFlashTimer = Mathf.Max(0f, thinkingRedFlashTimer - dt);
                float u = thinkingRedFlashTimer / 0.55f;
                float flash = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2.5f));
                if (thinkingTrack)
                    thinkingTrack.color = Color.Lerp(ThinkingTrackGroove, ThinkingRedFlash, flash * 0.82f);
                if (thinkingFill)
                    thinkingFill.color = Color.Lerp(Green, ThinkingRedFlash, flash);
                if (thinkingCarImage)
                    thinkingCarImage.color = Color.Lerp(Color.white, new Color(1f, 0.45f, 0.42f, 1f), flash);
                if (thinkingCarFallback)
                    thinkingCarFallback.color = Color.Lerp(new Color32(214, 62, 46, 255), ThinkingRedFlash, flash);
                if (thinkingGlow)
                    thinkingGlow.color = new Color(0.92f, 0.25f, 0.22f, flash * 0.45f);
                if (thinkingCarThumb)
                    thinkingCarThumb.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 5f) * 10f);
            }
            else
            {
                bool full = thinkingShownLevel >= thinkingMaxLevel;
                if (thinkingGlow && thinkingGlow.color.a > 0f)
                    thinkingGlow.color = new Color(1f, 0.88f, 0.40f, 0f);
                if (thinkingTrack)
                    thinkingTrack.color = ThinkingTrackGroove;
                if (thinkingFill)
                    thinkingFill.color = full ? Gold : Green;
                if (thinkingCarImage)
                    thinkingCarImage.color = Color.white;
                if (thinkingCarThumb)
                {
                    thinkingCarThumb.localScale = Vector3.one;
                    thinkingCarThumb.localRotation = Quaternion.identity;
                }
                if (thinkingGoalStar)
                {
                    float idlePulse = full ? (1.12f + Mathf.Sin(thinkingHudTime * 8f) * 0.08f) : (1f + Mathf.Sin(thinkingHudTime * 2.6f) * 0.04f);
                    thinkingGoalStar.localScale = Vector3.one * idlePulse;
                    thinkingGoalStar.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(thinkingHudTime * (full ? 6f : 1.8f)) * (full ? 9f : 4f));
                }
            }

            // Gentle horizontal shake when hitting obstacle
            if (thinkingShakeTimer > 0f)
            {
                thinkingShakeTimer = Mathf.Max(0f, thinkingShakeTimer - dt);
                float u = thinkingShakeTimer / 0.34f;
                float dx = Mathf.Sin(u * Mathf.PI * 5f) * 8f * u;
                if (thinkingBarBox) thinkingBarBox.anchoredPosition = new Vector2(dx, 0f);
            }
            else if (thinkingBarBox && thinkingBarBox.anchoredPosition.sqrMagnitude > 0.01f)
            {
                thinkingBarBox.anchoredPosition = Vector2.zero;
            }

            // Smooth UX fade-in/out & gentle upward glide for the C2 drag guide card
            if (dragGuideRoot && (dragGuideActive || dragGuideVis > 0.001f))
            {
                if (dragGuideActive)
                {
                    if (dragGuideDelay > 0f)
                    {
                        dragGuideDelay = Mathf.Max(0f, dragGuideDelay - dt);
                    }
                    else
                    {
                        dragGuideVis = Mathf.MoveTowards(dragGuideVis, 1f, dt / 0.50f);
                    }
                }
                else
                {
                    dragGuideVis = Mathf.MoveTowards(dragGuideVis, 0f, dt / 0.25f);
                }

                float ease = 1f - Mathf.Pow(1f - Mathf.Clamp01(dragGuideVis), 3f);
                if (dragGuideGroup) dragGuideGroup.alpha = dragGuideVis * dragGuideVis * (3f - 2f * dragGuideVis);
                dragGuideRoot.anchoredPosition = new Vector2(0f, Mathf.Lerp(10f, 24f, ease));

                if (!dragGuideActive && dragGuideVis <= 0.002f)
                {
                    dragGuideVis = 0f;
                    dragGuideRoot.gameObject.SetActive(false);
                }
            }

            // Animate illustrated storybook drag hand, dynamic trail ribbon & responsive side arrows (level 0)
            if (dragGuideRoot && dragGuideRoot.gameObject.activeSelf && dragGuideVis > 0.01f && dragHandKnob)
            {
                dragGuideAnimTime += dt;
                float sway = Mathf.Sin(dragGuideAnimTime * 1.45f);
                float xOff = sway * 58f;
                float dip = Mathf.Cos(dragGuideAnimTime * 2.90f) * 1.5f;
                dragHandKnob.anchoredPosition = new Vector2(xOff, -20f + dip);
                dragHandKnob.localRotation = Quaternion.Euler(0f, 0f, -sway * 10f);
                float press = 1f + (1f - Mathf.Abs(sway)) * 0.06f;
                dragHandKnob.localScale = Vector3.one * press;

                if (dragTrailFill)
                {
                    float trailW = Mathf.Abs(xOff) + 12f;
                    dragTrailFill.rectTransform.sizeDelta = new Vector2(trailW, 0f);
                    dragTrailFill.rectTransform.anchoredPosition = new Vector2(xOff * 0.5f, 0f);
                }

                float leftPulse = Mathf.Clamp01(-sway);
                float rightPulse = Mathf.Clamp01(sway);
                if (dragArrowLeft)
                {
                    dragArrowLeft.anchoredPosition = new Vector2(-96f - leftPulse * 5f, -24f);
                    float sL = 1f + leftPulse * 0.18f;
                    dragArrowLeft.localScale = new Vector3(-sL, sL, 1f);
                }
                if (dragArrowRight)
                {
                    dragArrowRight.anchoredPosition = new Vector2(96f + rightPulse * 5f, -24f);
                    float sR = 1f + rightPulse * 0.18f;
                    dragArrowRight.localScale = new Vector3(sR, sR, 1f);
                }
            }
        }
    }
}
