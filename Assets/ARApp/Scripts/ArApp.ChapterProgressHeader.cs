using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private ChapterProgressHeader scanHeader;
        private ChapterSpatialHud activeSpatialHud;
        private RectTransform questRibbon;
        private Text questTitle;
        private CanvasGroup questGroup;
        private Image questShine;
        private Image[] questStars;
        private float questAge, questPulseAge;
        private bool questCelebrating, questClosing;
        private const float RibbonHeight = 44f;
        private const float RibbonOffset = 12f;
        private const float RibbonEnterDuration = .36f;
        private const float RibbonPulseDuration = .52f;

        private void SetQuestRibbon(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                if (questRibbon) questRibbon.gameObject.SetActive(false);
                return;
            }
            if (!questRibbon)
            {
                questRibbon = CreateQuestRibbon(scanHeader.Box, "Nhiệm vụ AR", title, RibbonHeight, RibbonOffset, 15);
                questRibbon.sizeDelta = new Vector2(282f, RibbonHeight);
                if (questRibbon.TryGetComponent<Image>(out var banner)) banner.preserveAspect = false;
                questGroup = questRibbon.gameObject.AddComponent<CanvasGroup>();
                questGroup.blocksRaycasts = false;
                questGroup.interactable = false;
                questTitle = questRibbon.GetComponentInChildren<Text>(true);
                AppScreenLayout.Stretch(questTitle.rectTransform, new Vector2(28f, 7f), new Vector2(-28f, -1f));
                questTitle.resizeTextForBestFit = true;
                questTitle.resizeTextMinSize = 13;
                questTitle.resizeTextMaxSize = 16;
                questShine = CreateRibbonEffect("Ánh sáng", GetSoftGlowSprite(), new Vector2(90f, 42f));
                questShine.transform.SetAsFirstSibling();
                questStars = new Image[4];
                for (int i = 0; i < questStars.Length; i++)
                    questStars[i] = CreateRibbonEffect("Sao thưởng", defaults.c2ProgressGoalStar, Vector2.one * 18f);
                questRibbon.gameObject.SetActive(false);
            }
            // Score events also refresh the title. Only unfold on a new recognition.
            if (questRibbon.gameObject.activeSelf && questTitle.text == title) return;
            questTitle.text = title;
            if (questRibbon.gameObject.activeSelf) return;
            questAge = 0f;
            questPulseAge = 1f;
            questCelebrating = questClosing = false;
            questRibbon.gameObject.SetActive(true);
            TickQuestRibbon(0f);
        }

        private Image CreateRibbonEffect(string name, Sprite sprite, Vector2 size)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(questRibbon, false);
            image.rectTransform.sizeDelta = size;
            image.sprite = sprite;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private void PulseQuestRibbon(bool complete = false, bool close = false)
        {
            if (!questRibbon || !questRibbon.gameObject.activeSelf || questClosing) return;
            questPulseAge = 0f;
            questCelebrating = complete;
            questClosing = close;
        }

        private void TickQuestRibbon(float dt)
        {
            if (!questRibbon || !questRibbon.gameObject.activeSelf) return;
            bool idle = questAge >= RibbonEnterDuration && questPulseAge >= RibbonPulseDuration;
            questAge += dt;
            questPulseAge += dt;
            float y = RibbonOffset + 1.2f * Mathf.Sin(questAge * 2f);
            if (idle)
            {
                questRibbon.anchoredPosition = Vector2.up * y;
                return;
            }
            // Fold away before C1's reward banner slides in. Tracking loss hides instantly.
            float exit = questClosing ? Mathf.InverseLerp(.26f, .45f, questPulseAge) : 0f;
            if (exit >= 1f)
            {
                SetQuestRibbon(null);
                return;
            }
            float enter = Mathf.Clamp01(questAge / RibbonEnterDuration);
            float tail = 1f - enter;
            float unfold = 1f - tail * tail * (2.45f * tail - 1.45f);
            float pulse = Mathf.Clamp01(questPulseAge / (questClosing ? .32f : RibbonPulseDuration));
            float wave = Mathf.Sin(pulse * Mathf.PI);
            float scale = 1f + wave * (questCelebrating ? .065f : .035f);
            float width = Mathf.LerpUnclamped(.3f, 1f, unfold) * (1f - .5f * exit * exit);
            questRibbon.localScale = new Vector3(width * scale, scale, 1f);
            questRibbon.anchoredPosition = Vector2.up * (y + 3f * wave - 5f * tail * tail);
            questGroup.alpha = Mathf.SmoothStep(0f, 1f, enter * 2f) * (1f - exit);
            questTitle.canvasRenderer.SetAlpha(Mathf.SmoothStep(0f, 1f, (enter - .3f) * 2f) *
                (1f - Mathf.Clamp01(exit * 2f)));

            questShine.enabled = pulse < 1f;
            if (questShine.enabled)
            {
                questShine.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-90f, 90f, pulse), 2f);
                questShine.color = new Color(1f, 1f, .88f, .8f * wave);
            }
            for (int i = 0; i < questStars.Length; i++)
            {
                var star = questStars[i];
                star.enabled = questCelebrating && pulse < 1f && star.sprite;
                if (!star.enabled) continue;
                float side = i % 2 == 0 ? -1f : 1f;
                float x = i < 2 ? 115f : 86f;
                star.rectTransform.anchoredPosition = new Vector2(side * (x + 28f * pulse),
                    10f + (i < 2 ? 33f : 48f) * pulse);
                star.rectTransform.localRotation = Quaternion.Euler(0f, 0f, side * (pulse * 85f - 40f));
                star.rectTransform.localScale = Vector3.one * wave * (i < 2 ? 1f : .72f);
            }
        }

        private void UpdateSpatialHud()
        {
            bool spatial = defaults && ((assemblyPage != null && defaults.c1SpatialHud) ||
                                        (thinkingPage != null && defaults.c2SpatialHud));
            var panel = spatial && bookScanner ? bookScanner.ActiveHud : null;
            // A fixed envelope keeps bobbing and score pulses from toggling screen fallback.
            float topInset = questRibbon && questRibbon.gameObject.activeSelf
                ? RibbonOffset + RibbonHeight * .5f + 5f : 0f;
            SetSpatialHud(panel != null && panel.Fit(scanHeader.Root.rect.size, assemblyPage != null, topInset) ? panel : null);
        }

        private void SetSpatialHud(ChapterSpatialHud panel)
        {
            if (activeSpatialHud == panel) return;
            // Return the shared card to the screen before hiding or destroying a chapter.
            scanHeader.Box.SetParent(panel != null ? panel.Face : scanHeader.Root, false);
            AppScreenLayout.Stretch(scanHeader.Box);
            if (activeSpatialHud?.Face) activeSpatialHud.Face.gameObject.SetActive(false);
            activeSpatialHud = panel;
            if (panel != null) panel.Face.gameObject.SetActive(true);
        }

        private sealed class ChapterProgressHeader
        {
            public RectTransform Root, Box, Star, TrackArea;
            public UiShape Glow, Track, Fill;
            public Text Hint, Count;

            public CanvasGroup Progress;
            private float expanded;
            private bool showProgress;
            private bool expandedLayout;
            private float hintOpacity = 1f;
            private string pendingHint;

            public void SetProgressVisible(bool visible) => showProgress = visible;

            public void SetHint(string text)
            {
                pendingHint = text ?? string.Empty;
                if (string.IsNullOrEmpty(Hint.text)) Hint.text = pendingHint;
            }

            public void Reset()
            {
                Box.anchoredPosition = Vector2.zero;
                Glow.color = Color.clear;
                Track.color = ThinkingTrackGroove;
                Fill.color = Green;
                Fill.gameObject.SetActive(true);
                Fill.rectTransform.anchorMax = Vector2.up;
                Star.localScale = Vector3.one;
                Star.localRotation = Quaternion.identity;
                showProgress = false;
                expanded = 0f;
                Progress.alpha = 0f;
                Progress.gameObject.SetActive(false);
                pendingHint = Hint.text = string.Empty;
                hintOpacity = 1f;
                Hint.canvasRenderer.SetAlpha(1f);
                SetLayout(false);
                Root.offsetMin = new Vector2(68f, -108f);
            }

            private void SetLayout(bool visible)
            {
                expandedLayout = visible;
                Hint.rectTransform.anchorMin = visible ? Vector2.up : Vector2.zero;
                Hint.rectTransform.offsetMin = visible ? new Vector2(15f, -38f) : new Vector2(15f, 0f);
                Hint.rectTransform.offsetMax = visible ? new Vector2(-86f, -8f) : new Vector2(-15f, 0f);
                Hint.alignment = visible ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            }

            public void Tick(float dt)
            {
                // No simultaneous labels. Retarget a pending transition if tracking changes again.
                bool replace = Hint.text != pendingHint || expandedLayout != showProgress;
                if (replace || hintOpacity < 1f)
                {
                    hintOpacity = Mathf.MoveTowards(hintOpacity, replace ? 0f : 1f, dt / (replace ? 0.08f : 0.15f));
                    if (hintOpacity <= 0f)
                    {
                        Hint.text = pendingHint;
                        SetLayout(showProgress);
                    }
                    Hint.canvasRenderer.SetAlpha(Mathf.SmoothStep(0f, 1f, hintOpacity));
                }

                float target = showProgress ? 1f : 0f;
                if (expanded == target) return;
                expanded = Mathf.MoveTowards(expanded, target, dt / 0.24f);
                Root.offsetMin = new Vector2(68f, -108f - Mathf.SmoothStep(0f, 16f, expanded));
                Progress.gameObject.SetActive(expanded > 0f);
                Progress.alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, expanded));
            }
        }

        private ChapterProgressHeader CreateChapterHeader(RectTransform parent)
        {
            var h = new ChapterProgressHeader();
            h.Root = new GameObject("Hướng dẫn nhận diện", typeof(RectTransform)).GetComponent<RectTransform>();
            h.Root.SetParent(parent, false);
            h.Root.anchorMin = new Vector2(0f, 1f);
            h.Root.anchorMax = new Vector2(1f, 1f);
            h.Root.pivot = new Vector2(0.5f, 1f);
            h.Root.offsetMax = new Vector2(-12f, -58f);

            h.Box = new GameObject("Khung the", typeof(RectTransform)).GetComponent<RectTransform>();
            h.Box.SetParent(h.Root, false);
            AppScreenLayout.Stretch(h.Box);

            h.Glow = new GameObject("Phat sang", typeof(RectTransform)).AddComponent<UiShape>();
            h.Glow.transform.SetParent(h.Box, false);
            AppScreenLayout.Stretch(h.Glow.rectTransform, new Vector2(-5f, -5f), new Vector2(5f, 5f));
            h.Glow.color = new Color(1f, 0.88f, 0.40f, 0f);
            h.Glow.radius = 26f;
            h.Glow.raycastTarget = false;

            var amb = new GameObject("Bong mem", typeof(RectTransform)).AddComponent<UiShape>();
            amb.transform.SetParent(h.Box, false);
            AppScreenLayout.Stretch(amb.rectTransform, new Vector2(2f, -7f), new Vector2(-2f, -2f));
            amb.color = ThinkingAmbientShadow;
            amb.radius = 22f;
            amb.raycastTarget = false;

            var bevel = new GameObject("Bong noi 3D", typeof(RectTransform)).AddComponent<UiShape>();
            bevel.transform.SetParent(h.Box, false);
            AppScreenLayout.Stretch(bevel.rectTransform, new Vector2(0f, -4f), new Vector2(0f, -4f));
            bevel.color = SettingsShadow;
            bevel.radius = 22f;
            bevel.raycastTarget = false;

            var card = new GameObject("Nen the", typeof(RectTransform)).AddComponent<UiShape>();
            card.transform.SetParent(h.Box, false);
            AppScreenLayout.Stretch(card.rectTransform);
            card.color = Cream;
            card.border = CardBorder;
            card.borderWidth = 1.5f;
            card.radius = 22f;
            card.raycastTarget = false;

            h.Hint = new GameObject("Chu goi y", typeof(RectTransform)).AddComponent<Text>();
            h.Hint.transform.SetParent(h.Box, false);
            h.Hint.rectTransform.anchorMax = new Vector2(1f, 1f);
            h.Hint.font = boldFont ? boldFont : bodyFont;
            h.Hint.fontSize = 15;
            h.Hint.resizeTextForBestFit = true;
            h.Hint.resizeTextMinSize = 12;
            h.Hint.resizeTextMaxSize = 15;
            h.Hint.fontStyle = FontStyle.Bold;
            h.Hint.color = Ink;
            h.Hint.raycastTarget = false;

            var progress = new GameObject("Tiến trình", typeof(RectTransform)).GetComponent<RectTransform>();
            progress.SetParent(h.Box, false);
            AppScreenLayout.Stretch(progress);
            h.Progress = progress.gameObject.AddComponent<CanvasGroup>();
            h.Progress.blocksRaycasts = false;
            h.Progress.interactable = false;
            h.Count = new GameObject("Điểm tiến trình", typeof(RectTransform)).AddComponent<Text>();
            h.Count.transform.SetParent(progress, false);
            h.Count.rectTransform.anchorMin = new Vector2(1f, 1f);
            h.Count.rectTransform.anchorMax = new Vector2(1f, 1f);
            h.Count.rectTransform.pivot = new Vector2(1f, 1f);
            h.Count.rectTransform.sizeDelta = new Vector2(46f, 26f);
            h.Count.rectTransform.anchoredPosition = new Vector2(-43f, -10f);
            h.Count.font = heavyTitleFont ? heavyTitleFont : (boldFont ? boldFont : bodyFont);
            h.Count.fontSize = 16;
            h.Count.fontStyle = FontStyle.Bold;
            h.Count.alignment = TextAnchor.MiddleRight;
            h.Count.color = DeepGreen;
            h.Count.raycastTarget = false;

            h.Star = new GameObject("Ngoi sao", typeof(RectTransform)).GetComponent<RectTransform>();
            h.Star.SetParent(progress, false);
            h.Star.anchorMin = new Vector2(1f, 1f);
            h.Star.anchorMax = new Vector2(1f, 1f);
            h.Star.pivot = new Vector2(0.5f, 0.5f);
            h.Star.sizeDelta = new Vector2(28f, 28f);
            h.Star.anchoredPosition = new Vector2(-22f, -23f);

            Sprite starSprite = defaults ? defaults.c2ProgressGoalStar : null;
            if (starSprite)
            {
                var starImg = h.Star.gameObject.AddComponent<Image>();
                starImg.sprite = starSprite;
                starImg.preserveAspect = true;
                starImg.raycastTarget = false;
            }
            else
            {
                var starFallback = h.Star.gameObject.AddComponent<UiShape>();
                starFallback.color = Gold;
                starFallback.border = Color.white;
                starFallback.borderWidth = 2f;
                starFallback.ellipse = true;
                starFallback.raycastTarget = false;
            }

            h.TrackArea = new GameObject("Vung ranh", typeof(RectTransform)).GetComponent<RectTransform>();
            h.TrackArea.SetParent(progress, false);
            h.TrackArea.anchorMin = new Vector2(0f, 0f);
            h.TrackArea.anchorMax = new Vector2(1f, 0f);
            h.TrackArea.pivot = new Vector2(0.5f, 0f);
            h.TrackArea.offsetMin = new Vector2(15f, 11f);
            h.TrackArea.offsetMax = new Vector2(-15f, 23f);

            h.Track = new GameObject("Ranh tien do", typeof(RectTransform)).AddComponent<UiShape>();
            h.Track.transform.SetParent(h.TrackArea, false);
            AppScreenLayout.Stretch(h.Track.rectTransform);
            h.Track.color = ThinkingTrackGroove;
            h.Track.border = ThinkingTrackBorder;
            h.Track.borderWidth = 1.2f;
            h.Track.radius = 6f;
            h.Track.raycastTarget = false;

            var fillMask = new GameObject("Mat na thanh", typeof(RectTransform)).GetComponent<RectTransform>();
            fillMask.SetParent(h.TrackArea, false);
            AppScreenLayout.Stretch(fillMask, new Vector2(1.2f, 1.2f), new Vector2(-1.2f, -1.2f));
            fillMask.gameObject.AddComponent<RectMask2D>();

            h.Fill = new GameObject("Thanh xanh", typeof(RectTransform)).AddComponent<UiShape>();
            h.Fill.transform.SetParent(fillMask, false);
            h.Fill.rectTransform.anchorMin = new Vector2(0f, 0f);
            h.Fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            h.Fill.rectTransform.offsetMin = Vector2.zero;
            h.Fill.rectTransform.offsetMax = Vector2.zero;
            h.Fill.color = Green;
            h.Fill.radius = 5.5f;
            h.Fill.raycastTarget = false;

            var gloss = new GameObject("Anh sang thanh", typeof(RectTransform)).AddComponent<UiShape>();
            gloss.transform.SetParent(h.Fill.rectTransform, false);
            gloss.rectTransform.anchorMin = new Vector2(0f, 0.54f);
            gloss.rectTransform.anchorMax = new Vector2(1f, 1f);
            gloss.rectTransform.offsetMin = new Vector2(2f, 0f);
            gloss.rectTransform.offsetMax = new Vector2(-2f, -1f);
            gloss.color = new Color32(255, 255, 255, 118);
            gloss.radius = 3f;
            gloss.raycastTarget = false;
            h.Reset();
            return h;
        }

        private static void AnimateChapterStar(RectTransform star, ref float remaining, float dt)
        {
            remaining = Mathf.Max(0f, remaining - dt);
            float u = 1f - remaining / 0.42f;
            star.localScale = Vector3.one * (1f + Mathf.Sin(u * Mathf.PI) * 0.30f);
            star.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2f) * 14f);
        }
    }
}
