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
        private UiShape thinkingGlow;
        private RectTransform thinkingCarThumb;
        private Image thinkingCarImage;
        private UiShape thinkingCarFallback;
        private RectTransform thinkingGoalStar;
        private float thinkingStarTimer;

        private readonly int[] milestoneThresholds = { 3, 6, 9 };
        private RectTransform[] milestoneGems;
        private UiShape[] milestoneIdleDots;
        private float[] milestonePopTimers;
        private bool[] milestoneReached;

        private RectTransform dragGuideRoot;
        private RectTransform dragHandKnob;
        private RawImage dragGuideHand;
        private RectTransform dragArrowLeft;
        private RectTransform dragArrowRight;
        private const float SwipeArrowX = 98f;
        private const float SwipeY = -18f;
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

            var header = scanHeader;
            thinkingHudRoot = new GameObject("Mốc và xe C2", typeof(RectTransform)).GetComponent<RectTransform>();
            thinkingHudRoot.SetParent(header.TrackArea, false);
            AppScreenLayout.Stretch(thinkingHudRoot);
            thinkingBarBox = header.Box;
            thinkingTrack = header.Track;
            thinkingFill = header.Fill;
            thinkingGlow = header.Glow;
            thinkingGoalStar = header.Star;
            var trackArea = thinkingHudRoot;

            // Milestone gems at 3 - 6 - 9 (sprout into glowing green-gold star gems when reached!)
            milestoneIdleDots = new UiShape[milestoneThresholds.Length];
            milestoneGems = new RectTransform[milestoneThresholds.Length];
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
                milestoneGems[i] = gemRt;
                if (gemSprite)
                {
                    var img = gemGo.AddComponent<Image>();
                    img.sprite = gemSprite;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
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

            thinkingCarThumb = new GameObject("Xe Milo tiến độ", typeof(RectTransform)).GetComponent<RectTransform>();
            thinkingCarThumb.SetParent(trackArea, false);
            thinkingCarThumb.anchorMin = new Vector2(0f, 0.5f);
            thinkingCarThumb.anchorMax = new Vector2(0f, 0.5f);
            thinkingCarThumb.pivot = new Vector2(0.5f, 0.45f);
            thinkingCarThumb.sizeDelta = new Vector2(42f, 28.35f);
            thinkingCarThumb.anchoredPosition = Vector2.zero;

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

            dragGuideRoot = new GameObject("Chỉ dẫn kéo xe C2", typeof(RectTransform)).GetComponent<RectTransform>();
            dragGuideRoot.SetParent(scanRoot, false);
            dragGuideRoot.anchorMin = new Vector2(0.5f, 0f);
            dragGuideRoot.anchorMax = new Vector2(0.5f, 0f);
            dragGuideRoot.pivot = new Vector2(0.5f, 0f);
            dragGuideRoot.sizeDelta = new Vector2(238f, 96f);
            dragGuideRoot.anchoredPosition = new Vector2(0f, 24f);
            dragGuideGroup = dragGuideRoot.gameObject.AddComponent<CanvasGroup>();
            dragGuideGroup.blocksRaycasts = false;
            dragGuideGroup.interactable = false;

            Sprite arrowSprite = defaults ? defaults.c2SwipeArrowIcon : null;
            dragArrowLeft = CreateSwipeArrow(dragGuideRoot, "Mũi tên trái", arrowSprite, -SwipeArrowX, flipX: true);
            dragArrowRight = CreateSwipeArrow(dragGuideRoot, "Mũi tên phải", arrowSprite, SwipeArrowX, flipX: false);

            var contact = new GameObject("Điểm chạm", typeof(RectTransform)).AddComponent<UiShape>();
            dragHandKnob = contact.rectTransform;
            dragHandKnob.SetParent(dragGuideRoot, false);
            dragHandKnob.anchorMin = dragHandKnob.anchorMax = new Vector2(0.5f, 1f);
            dragHandKnob.sizeDelta = new Vector2(23f, 23f);
            contact.color = Gold;
            contact.border = Color.white;
            contact.borderWidth = 2f;
            contact.ellipse = true;
            contact.raycastTarget = false;

            if (defaults && defaults.c2SwipeHandFrames)
            {
                // ARGuideHand3D / Swipe_Wave, rendered with Index_Tip aligned in every tile.
                dragGuideHand = new GameObject("Bàn tay kéo", typeof(RectTransform)).AddComponent<RawImage>();
                dragGuideHand.rectTransform.SetParent(dragHandKnob, false);
                dragGuideHand.rectTransform.pivot = new Vector2(0.30f, 0.88f);
                dragGuideHand.rectTransform.sizeDelta = new Vector2(84f, 84f);
                dragGuideHand.rectTransform.anchoredPosition = new Vector2(0f, 4f);
                dragGuideHand.texture = defaults.c2SwipeHandFrames;
                dragGuideHand.raycastTarget = false;
                var outline = dragGuideHand.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color32(42, 29, 17, 138);
                outline.effectDistance = new Vector2(0.85f, -1.1f);
            }
            UpdateSwipeGesture(0f);

            dragGuideRoot.gameObject.SetActive(false);
        }

        private RectTransform CreateSwipeArrow(RectTransform parent, string name, Sprite sprite, float xPos, bool flipX)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(28f, 28f);
            rt.anchoredPosition = new Vector2(xPos, SwipeY);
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
                txt.text = "▶";
                txt.raycastTarget = false;
            }
            return rt;
        }

        private void UpdateChapterTwoQuest()
        {
            scanHeader.Count.text = $"{thinkingShownLevel}/{thinkingMaxLevel}";
            SetQuestRibbon(thinkingShownLevel >= thinkingMaxLevel ? "HOÀN THÀNH!" : "Giúp Milo thoát vùng Đờ Đẫn");
        }

        private void ShowChapterTwoHud(bool show, int level = 0, int maxLevel = 10, bool showGuide = false)
        {
            thinkingHudVisible = show;
            if (!show)
            {
                dragGuideActive = false;
                dragGuideVis = 0f;
                dragGuideDelay = 0f;
                if (thinkingHudRoot != null && thinkingHudRoot.gameObject.activeSelf)
                {
                    thinkingHudRoot.gameObject.SetActive(false);
                    thinkingBarBox.anchoredPosition = Vector2.zero;
                    thinkingGlow.color = Color.clear;
                    thinkingTrack.color = ThinkingTrackGroove;
                    thinkingFill.gameObject.SetActive(true);
                    thinkingFill.color = Green;
                    thinkingGoalStar.localScale = Vector3.one;
                    thinkingGoalStar.localRotation = Quaternion.identity;
                }
                if (dragGuideRoot != null) dragGuideRoot.gameObject.SetActive(false);
                return;
            }

            EnsureChapterTwoHud();
            thinkingMaxLevel = Mathf.Max(1, maxLevel);
            thinkingShownLevel = Mathf.Clamp(level, 0, thinkingMaxLevel);
            thinkingTargetRatio = thinkingShownLevel / (float)thinkingMaxLevel;
            thinkingFillRatio = thinkingTargetRatio;
            UpdateChapterTwoQuest();
            scanHeader.SetHint(thinkingPage?.Hint ?? "Kéo xe nhặt chữ J và các số!");
            scanHeader.SetProgressVisible(true);
            thinkingGlowTimer = 0f;
            thinkingStarTimer = 0f;
            thinkingGoalStar.localScale = Vector3.one;
            thinkingGoalStar.localRotation = Quaternion.identity;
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
            UpdateChapterTwoQuest();

            if (delta > 0)
            {
                if (thinkingShownLevel >= thinkingMaxLevel) PulseQuestRibbon(complete: true);
                thinkingGlowTimer = 0.55f;
                thinkingStarTimer = 0.42f;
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
                if (!animateNew)
                {
                    milestonePopTimers[i] = 0f;
                    milestoneGems[i].localScale = Vector3.one;
                }
                if (hit && !milestoneReached[i] && animateNew)
                {
                    milestonePopTimers[i] = 0.45f;
                    if (thinkingShownLevel < thinkingMaxLevel) PulseQuestRibbon();
                }
                milestoneReached[i] = hit;

                if (milestoneIdleDots != null && milestoneIdleDots[i])
                    milestoneIdleDots[i].gameObject.SetActive(!hit);
                milestoneGems[i].gameObject.SetActive(hit);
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
            float r = Mathf.Clamp01(thinkingFillRatio);
            if (thinkingFill)
            {
                thinkingFill.rectTransform.anchorMax = new Vector2(r, 1f);
                thinkingFill.gameObject.SetActive(r > 0.008f);
            }
            if (thinkingCarThumb)
            {
                // Leave room for the car at both ends, including its score pulse.
                float trackWidth = ((RectTransform)thinkingCarThumb.parent).rect.width;
                float inset = Mathf.Min(0.5f, thinkingCarThumb.sizeDelta.x * 0.5f / Mathf.Max(1f, trackWidth));
                float carU = Mathf.Clamp(r, inset, 1f - inset);
                thinkingCarThumb.anchorMin = new Vector2(carU, 0.5f);
                thinkingCarThumb.anchorMax = new Vector2(carU, 0.5f);
                float bob = Mathf.Sin(thinkingHudTime * 7.5f) * 0.6f;
                thinkingCarThumb.anchoredPosition = new Vector2(0f, bob);

                // Keep earned gems visible behind the car. Pending dots stay at the exact target.
                float rear = carU * trackWidth - thinkingCarThumb.sizeDelta.x * 0.5f;
                for (int i = 0; i < milestoneGems.Length; i++)
                {
                    if (!milestoneReached[i]) continue;
                    RectTransform gem = milestoneGems[i];
                    float mark = ((RectTransform)gem.parent).anchorMin.x * trackWidth;
                    float clearance = gem.sizeDelta.x * 0.5f + 5f;
                    gem.anchoredPosition = new Vector2(Mathf.Min(0f, rear - clearance - mark), 0f);
                }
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
            if (milestonePopTimers != null && milestoneGems != null)
            {
                for (int i = 0; i < milestonePopTimers.Length; i++)
                {
                    if (milestonePopTimers[i] <= 0f || !milestoneGems[i]) continue;
                    milestonePopTimers[i] = Mathf.Max(0f, milestonePopTimers[i] - dt);
                    float u = 1f - milestonePopTimers[i] / 0.45f;
                    float scale = 1f + Mathf.Sin(u * Mathf.PI) * 0.45f;
                    milestoneGems[i].localScale = Vector3.one * scale;
                }
            }

            if (thinkingStarTimer > 0f)
                AnimateChapterStar(thinkingGoalStar, ref thinkingStarTimer, dt);

            if (thinkingGlowTimer > 0f)
            {
                thinkingGlowTimer = Mathf.Max(0f, thinkingGlowTimer - dt);
                float u = thinkingGlowTimer / 0.55f;
                float pulse = Mathf.Sin(u * Mathf.PI);
                if (thinkingGlow)
                    thinkingGlow.color = new Color(1f, 0.88f, 0.36f, pulse * 0.52f);
                if (thinkingFill)
                    thinkingFill.color = Color.Lerp(Green, Gold, pulse * 0.65f);
                if (thinkingCarThumb)
                {
                    thinkingCarThumb.localScale = Vector3.one * (1f + pulse * 0.08f);
                    thinkingCarThumb.localRotation = Quaternion.Euler(0f, 0f, pulse * 5f);
                }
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
                {
                    thinkingCarThumb.localScale = Vector3.one;
                    thinkingCarThumb.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 5f) * 6f);
                }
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
            if (dragGuideRoot && dragGuideRoot.gameObject.activeSelf)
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

            if (dragGuideRoot && dragGuideVis > 0.01f && dragHandKnob)
            {
                const float duration = 2.2f;
                dragGuideAnimTime = Mathf.Repeat(dragGuideAnimTime + dt, duration);
                UpdateSwipeGesture(dragGuideAnimTime / duration);
            }
        }

        private void UpdateSwipeGesture(float phase)
        {
            // Keep contact through the entire loop, including the centre crossing.
            float sway = -Mathf.Sin(phase * (2f * Mathf.PI));
            float xOff = sway * 60f;
            dragHandKnob.anchoredPosition = new Vector2(xOff, SwipeY);
            if (dragGuideHand)
            {
                const int columns = 8, rows = 4;
                int frame = Mathf.FloorToInt(phase * columns * rows);
                dragGuideHand.uvRect = new Rect((frame % columns) / (float)columns,
                    (rows - 1 - frame / columns) / (float)rows, 1f / columns, 1f / rows);
            }

            float leftPulse = Mathf.Clamp01(-sway);
            float rightPulse = Mathf.Clamp01(sway);
            dragArrowLeft.anchoredPosition = new Vector2(-SwipeArrowX - leftPulse * 5f, SwipeY);
            dragArrowRight.anchoredPosition = new Vector2(SwipeArrowX + rightPulse * 5f, SwipeY);
            float sL = 1f + leftPulse * 0.18f;
            float sR = 1f + rightPulse * 0.18f;
            dragArrowLeft.localScale = new Vector3(-sL, sL, 1f);
            dragArrowRight.localScale = new Vector3(sR, sR, 1f);
        }
    }
}
