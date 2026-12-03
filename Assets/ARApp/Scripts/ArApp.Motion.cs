using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private readonly Dictionary<ScreenId, List<EntranceLayer>> entrances = new();
        private List<EntranceLayer> playingEntrance;
        private double entranceStarted;
        private int guideDirection;
        private readonly Dictionary<ScreenId, Image> tabArtwork = new();
        private Image outgoingTabs, incomingTabs;
        private double tabChangeStarted;

        private sealed class EntranceLayer
        {
            private readonly RectTransform target;
            private readonly CanvasGroup group;
            private readonly Vector2 restPosition, offset;
            private readonly Vector3 restScale;
            private readonly float restAlpha, startScale, delay, duration;
            private float previous = -1;

            public EntranceLayer(RectTransform target, float delay, float duration, Vector2 offset, float startScale)
            {
                this.target = target;
                this.delay = delay;
                this.duration = duration;
                this.offset = offset;
                this.startScale = startScale;
                restPosition = target.anchoredPosition;
                restScale = target.localScale;
                if (!target.TryGetComponent(out CanvasGroup existing))
                    existing = target.gameObject.AddComponent<CanvasGroup>();
                group = existing;
                restAlpha = group.alpha;
            }

            public bool Apply(float elapsed, int direction = 1)
            {
                float t = Mathf.Clamp01((elapsed - delay) / duration);
                if (t != previous)
                {
                    previous = t;
                    float remaining = 1 - t;
                    float ease = remaining * remaining * remaining;
                    target.anchoredPosition = restPosition + new Vector2(offset.x * direction, offset.y) * ease;
                    // Smaller illustrations settle with a slight overshoot. Full-bleed art only zooms out.
                    float scaleEase = startScale < 1 ? ease - 1.4f * t * remaining * remaining : ease;
                    target.localScale = restScale * (1 + (startScale - 1) * scaleEase);
                    group.alpha = restAlpha * (1 - ease);
                }
                return t == 1;
            }
        }

        private void BindEntranceMotion()
        {
            const ScreenId intro = ScreenId.Intro;
            Add(intro, "3635:8340", 0, .35f, y: -20);
            Add(intro, "3635:8341", .05f, .35f, y: -20);
            Add(intro, "3635:8342", .1f, .3f, y: 12);
            Add(intro, "3635:8343", .07f, .3f, y: 10);
            Add(intro, "3635:8344", .14f, .48f, y: -14, scale: .85f);
            Add(intro, "3635:8359", .33f, .42f, y: -12, scale: .94f);
            Add(intro, "3635:8345", .24f, .36f, scale: .3f);
            Add(intro, "3635:8347", .39f, .36f, scale: .3f);
            Add(intro, "3635:8349", .48f, .36f, scale: .3f);
            Add(intro, "3635:8351", .56f, .36f, scale: .3f);

            Onboarding(ScreenId.OnboardingScan, "3655:11983", "3635:8387", "3635:8388", "3635:8389");
            Onboarding(ScreenId.OnboardingStory, "3686:12380", "3635:8413", "3635:8414", "3635:8416");
            Onboarding(ScreenId.OnboardingStickers, "3691:12706", "3635:8445", "3635:8446", "3635:8449");
            Add(ScreenId.Welcome, "3298:10078", 0, .42f, y: -12, scale: .96f);
            Add(ScreenId.Welcome, "3324:10461", .12f, .28f);
            Add(ScreenId.Welcome, "3295:7976", .11f, .32f, y: -10);
            Add(ScreenId.Welcome, "3298:9739", .17f, .32f, y: -8);
            Add(ScreenId.StickerPrize, "3342:11356", .06f, .5f, y: -12, scale: .72f);
            Add(ScreenId.GrandPrize, "3345:11905", .06f, .5f, y: -12, scale: .72f);

            foreach (var screen in new[] { ScreenId.Guide, ScreenId.GuideNext })
            {
                var root = Root(screen);
                Register(screen, root.Find("Minh họa hướng dẫn") as RectTransform, 0, .28f, new Vector2(24, 0), 1);
                Register(screen, root.Find("Bước hướng dẫn") as RectTransform, .03f, .24f, new Vector2(16, 0), 1);
                Register(screen, root.Find("Nội dung hướng dẫn") as RectTransform, .06f, .24f, new Vector2(12, 0), 1);
            }
            tabArtwork[ScreenId.Home] = GetGraphic<Image>(ScreenId.Home, "3174:3817");
            tabArtwork[ScreenId.Guide] = GetGraphic<Image>(ScreenId.Guide, "3418:9192");
            tabArtwork[ScreenId.GuideNext] = GetGraphic<Image>(ScreenId.GuideNext, "3418:9591");
            tabArtwork[ScreenId.Books] = GetGraphic<Image>(ScreenId.Books, "3389:8026");
            tabArtwork[ScreenId.Stickers] = GetGraphic<Image>(ScreenId.Stickers, "3410:8333");
            tabArtwork[ScreenId.Profile] = GetGraphic<Image>(ScreenId.Profile, "3476:9107");

            void Onboarding(ScreenId screen, string hero, string title, string caption, string indicator)
            {
                Add(screen, hero, 0, .4f, scale: 1.035f);
                Add(screen, title, .06f, .3f, y: -12);
                Add(screen, caption, .12f, .3f, y: -8);
                Add(screen, indicator, .08f, .27f, scale: .65f);
            }

            void Add(ScreenId screen, string id, float delay, float duration, float y = 0, float scale = 1)
            {
                Register(screen, LayerAt(screen, id), delay, duration, new Vector2(0, y), scale);
            }

            void Register(ScreenId screen, RectTransform target, float delay, float duration, Vector2 offset, float scale)
            {
                if (target == null)
                    return;
                if (!entrances.TryGetValue(screen, out var layers))
                    entrances.Add(screen, layers = new List<EntranceLayer>());
                layers.Add(new EntranceLayer(target, delay, duration, offset, scale));
            }
        }

        private void PlayEntrance(ScreenId screen, int direction)
        {
            guideDirection = direction;
            entrances.TryGetValue(screen, out playingEntrance);
            entranceStarted = Time.unscaledTimeAsDouble;
            UpdateEntrance();
        }

        private void UpdateEntrance()
        {
            if (playingEntrance == null)
                return;
            float elapsed = (float)(Time.unscaledTimeAsDouble - entranceStarted);
            bool finished = true;
            foreach (var layer in playingEntrance)
                finished &= layer.Apply(elapsed, guideDirection);
            if (finished)
                playingEntrance = null;
        }

        private void FinishEntrance()
        {
            if (playingEntrance == null)
                return;
            foreach (var layer in playingEntrance)
                layer.Apply(float.MaxValue);
            playingEntrance = null;
        }

        private void StartTabChange(ScreenId from, ScreenId to)
        {
            FinishTabChange();
            if (!tabArtwork.TryGetValue(from, out var previous) || !tabArtwork.TryGetValue(to, out var next)
                || previous.sprite == next.sprite)
                return;

            // Both sprite variants share identical bounds. Keep the rail, labels, scan button
            // and hit areas stationary while the two selection states crossfade.
            var target = next.rectTransform;
            if (outgoingTabs == null)
            {
                outgoingTabs = Place((RectTransform)target.parent, "Chuyển tab", default).gameObject.AddComponent<Image>();
                outgoingTabs.raycastTarget = false;
            }
            var overlay = outgoingTabs.rectTransform;
            overlay.SetParent(target.parent, false);
            overlay.SetAsLastSibling();
            overlay.SetSiblingIndex(target.GetSiblingIndex() + 1);
            overlay.anchorMin = target.anchorMin;
            overlay.anchorMax = target.anchorMax;
            overlay.pivot = target.pivot;
            overlay.sizeDelta = target.sizeDelta;
            overlay.anchoredPosition = target.anchoredPosition;
            outgoingTabs.sprite = previous.sprite;
            outgoingTabs.enabled = true;
            outgoingTabs.canvasRenderer.SetAlpha(1);
            incomingTabs = next;
            incomingTabs.canvasRenderer.SetAlpha(0);
            tabChangeStarted = Time.unscaledTimeAsDouble;
        }

        private void UpdateTabChange()
        {
            if (incomingTabs == null)
                return;
            float t = Mathf.SmoothStep(0, 1, (float)(Time.unscaledTimeAsDouble - tabChangeStarted) / .18f);
            incomingTabs.canvasRenderer.SetAlpha(t);
            outgoingTabs.canvasRenderer.SetAlpha(1 - t);
            if (t >= 1)
                FinishTabChange();
        }

        private void FinishTabChange()
        {
            if (incomingTabs == null)
                return;
            incomingTabs.canvasRenderer.SetAlpha(1);
            incomingTabs = null;
            outgoingTabs.enabled = false;
        }
    }
}
