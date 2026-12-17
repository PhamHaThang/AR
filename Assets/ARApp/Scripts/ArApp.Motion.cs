using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private readonly Dictionary<ScreenId, List<EntranceLayer>> entrances = new();
        private List<EntranceLayer> playingEntrance;
        private float entranceElapsed;
        private int entranceWarmupFrames;
        private float introLogoDelay;
        private int guideDirection;
        private readonly Dictionary<ScreenId, Image> tabArtwork = new();
        private Image outgoingTabs, incomingTabs;
        private double tabChangeStarted;

        // Silky crossfade overlay when leaving the Intro splash screen (eliminates blank-frame flash/jerk)
        private RectTransform outgoingIntroRoot;
        private CanvasGroup outgoingIntroGroup;
        private float introFadeElapsed;
        private const float IntroFadeDuration = 0.36f;

        // Idle celebratory elements on reward screens (StickerPrize & GrandPrize)
        private readonly Dictionary<ScreenId, PrizeIdleMotion> prizeIdles = new();
        private double prizeIdleStarted;

        // Gentle twinkling glow halos for stars on Intro, Onboarding, and Guide screens
        private readonly Dictionary<ScreenId, List<StarGlow>> screenStars = new();
        private Sprite softGlowSprite;
        private float starGlowElapsed;

        // Intro hero alive idle motion after staggered entrance lands
        private readonly List<(RectTransform rect, Vector2 restPos, float phase, float bobAmp, float tiltAmp, float speed, float readyAt)> introIdleParts = new();
        private float introIdleElapsed;

        // Lightweight unscaled-time micro-interaction animations (scale pop, wiggle, slide, color, width)
        private readonly List<UiMicroAnim> microAnims = new();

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

            public void Reset() => previous = -1;

            public bool Apply(float elapsed, int direction = 1)
            {
                float t = Mathf.Clamp01((elapsed - delay) / duration);
                if (t != previous)
                {
                    previous = t;
                    float remaining = 1 - t;
                    float ease = remaining * remaining * remaining;
                    if (offset != Vector2.zero)
                        target.anchoredPosition = restPosition + new Vector2(offset.x * direction, offset.y) * ease;
                    // Smaller illustrations settle with a playful overshoot. Full-bleed art eases smoothly.
                    if (!Mathf.Approximately(startScale, 1f))
                    {
                        float scaleEase = startScale < 1 ? ease - 1.45f * t * remaining * remaining : ease;
                        target.localScale = restScale * (1 + (startScale - 1) * scaleEase);
                    }
                    group.alpha = restAlpha * (1 - ease);
                }
                return t == 1;
            }
        }

        private sealed class StarGlow
        {
            public RectTransform star; // optional (present on Intro, null for baked artwork stars)
            public RectTransform outerGlow;
            public Image outerImage;
            public RectTransform coreGlow;
            public Image coreImage;
            public RectTransform rayH;
            public RectTransform rayV;
            public Image rayHImage;
            public Image rayVImage;
            public Color baseGlowColor;
            public float delay;
            public float phase;
            public float speed;
            public float intensity;
        }

        private Sprite GetSoftGlowSprite()
        {
            if (softGlowSprite != null)
                return softGlowSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 2.35f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            softGlowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            softGlowSprite.hideFlags = HideFlags.HideAndDontSave;
            return softGlowSprite;
        }

        private void AddStarGlow(ScreenId screen, RectTransform parent, int siblingIndex,
            Vector2 anchor, Vector2 anchoredPos, float diameter, Color glowColor,
            float delay, float phase, float speed, float intensity, RectTransform starTransform = null)
        {
            Sprite glow = GetSoftGlowSprite();
            if (!screenStars.TryGetValue(screen, out var list))
                screenStars[screen] = list = new List<StarGlow>();

            RectTransform MakeLayer(string name, Vector2 size, Color color, out Image img)
            {
                var go = new GameObject(name, typeof(RectTransform));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(parent, false);
                if (siblingIndex >= 0)
                    rt.SetSiblingIndex(siblingIndex);
                rt.anchorMin = anchor;
                rt.anchorMax = anchor;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = anchoredPos;
                rt.sizeDelta = size;
                img = go.AddComponent<Image>();
                img.sprite = glow;
                img.color = new Color(color.r, color.g, color.b, 0f);
                img.raycastTarget = false;
                return rt;
            }

            var outerRt = MakeLayer("Hào quang sao", Vector2.one * (diameter * 3.4f), glowColor, out var outerImg);
            var rayHRt = MakeLayer("Tia sáng ngang", new Vector2(diameter * 3.0f, diameter * 0.38f), Color.white, out var rayHImg);
            var rayVRt = MakeLayer("Tia sáng dọc", new Vector2(diameter * 0.38f, diameter * 3.0f), Color.white, out var rayVImg);
            var coreRt = MakeLayer("Tâm sáng sao", Vector2.one * (diameter * 1.75f), Color.white, out var coreImg);

            list.Add(new StarGlow
            {
                star = starTransform,
                outerGlow = outerRt,
                outerImage = outerImg,
                coreGlow = coreRt,
                coreImage = coreImg,
                rayH = rayHRt,
                rayV = rayVRt,
                rayHImage = rayHImg,
                rayVImage = rayVImg,
                baseGlowColor = glowColor,
                delay = delay,
                phase = phase,
                speed = speed,
                intensity = intensity
            });
        }

        private void BindStarGlows()
        {
            screenStars.Clear();

            // 4 Sparkle stars on Intro (synced exactly with Beat 5 of Intro choreography)
            var introSpecs = new[]
            {
                (id: "3635:8345", delay: 0.78f, phase: 0.4f, speed: 4.0f, gold: false),
                (id: "3635:8347", delay: 0.88f, phase: 2.1f, speed: 4.5f, gold: false),
                (id: "3635:8349", delay: 0.98f, phase: 3.7f, speed: 4.2f, gold: true),
                (id: "3635:8351", delay: 1.08f, phase: 5.1f, speed: 4.8f, gold: true)
            };
            foreach (var s in introSpecs)
            {
                RectTransform star = LayerAt(ScreenId.Intro, s.id);
                if (star == null) continue;
                float diameter = Mathf.Max(star.sizeDelta.x, star.sizeDelta.y);
                Color glowColor = s.gold
                    ? new Color(1f, 0.90f, 0.38f, 1f)
                    : new Color(1f, 0.99f, 0.86f, 1f);
                AddStarGlow(ScreenId.Intro, (RectTransform)star.parent, star.GetSiblingIndex(),
                    star.anchorMin, star.anchoredPosition, diameter, glowColor,
                    s.delay, s.phase, s.speed, 1.0f, star);
            }

            RectTransform wordmarkRoot = LayerAt(ScreenId.Intro, "3635:8359");
            RectTransform cornerStar = wordmarkRoot != null ? wordmarkRoot.Find("Star_TileCorner") as RectTransform : null;
            if (cornerStar != null)
            {
                AddStarGlow(ScreenId.Intro, wordmarkRoot, cornerStar.GetSiblingIndex(),
                    cornerStar.anchorMin, cornerStar.anchoredPosition, Mathf.Max(cornerStar.sizeDelta.x, cornerStar.sizeDelta.y) * 0.72f,
                    new Color(1f, 0.90f, 0.38f, 1f), 0.94f, 1.3f, 4.4f, 0.9f, cornerStar);
            }

            // Soft starlight overlays on OnboardingScan & Guide (artwork 3655_11983)
            var ob1Stars = new[]
            {
                (ux: 0.6144f, uy: 0.3675f, ratio: 9.0f / 402f, phase: 0.3f, speed: 2.6f),
                (ux: 0.8694f, uy: 0.6487f, ratio: 14.0f / 402f, phase: 2.2f, speed: 3.0f),
                (ux: 0.1318f, uy: 0.7401f, ratio: 15.5f / 402f, phase: 4.1f, speed: 2.8f)
            };
            BindArtworkStars(ScreenId.OnboardingScan, LayerAt(ScreenId.OnboardingScan, "3655:11983"),
                new Color(1f, 1f, 0.92f, 1f), ob1Stars, 0.72f);
            BindArtworkStars(ScreenId.Guide, Root(ScreenId.Guide).Find("Minh họa hướng dẫn") as RectTransform,
                new Color(1f, 1f, 0.92f, 1f), ob1Stars, 0.68f);

            // Soft starlight overlays on OnboardingStory & GuideNext (artwork 3686_12380)
            var ob2Stars = new[]
            {
                (ux: 0.1642f, uy: 0.1937f, ratio: 9.5f / 402f, phase: 0.7f, speed: 2.5f),
                (ux: 0.7090f, uy: 0.3338f, ratio: 10.0f / 402f, phase: 2.4f, speed: 2.9f),
                (ux: 0.3470f, uy: 0.4510f, ratio: 15.0f / 402f, phase: 1.5f, speed: 2.8f),
                (ux: 0.8632f, uy: 0.5344f, ratio: 15.0f / 402f, phase: 4.0f, speed: 2.7f),
                (ux: 0.1580f, uy: 0.8007f, ratio: 9.5f / 402f, phase: 5.2f, speed: 3.1f)
            };
            BindArtworkStars(ScreenId.OnboardingStory, LayerAt(ScreenId.OnboardingStory, "3686:12380"),
                new Color(1f, 0.98f, 0.92f, 1f), ob2Stars, 0.72f);
            BindArtworkStars(ScreenId.GuideNext, Root(ScreenId.GuideNext).Find("Minh họa hướng dẫn") as RectTransform,
                new Color(1f, 0.98f, 0.92f, 1f), ob2Stars, 0.68f);

            void BindArtworkStars(ScreenId screen, RectTransform art, Color color,
                (float ux, float uy, float ratio, float phase, float speed)[] stars, float intensity)
            {
                if (art == null) return;
                float artWidth = art.sizeDelta.x > 0 ? art.sizeDelta.x : Width;
                for (int i = 0; i < stars.Length; i++)
                {
                    var st = stars[i];
                    float diameter = Mathf.Max(8f, artWidth * st.ratio);
                    AddStarGlow(screen, art, -1, new Vector2(st.ux, 1f - st.uy), Vector2.zero,
                        diameter, color, 0.08f + i * 0.05f, st.phase, st.speed, intensity);
                }
            }
        }

        private void ResetStarGlows(ScreenId screen)
        {
            if (!screenStars.TryGetValue(screen, out var list))
                return;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s.outerImage != null)
                    s.outerImage.color = new Color(s.baseGlowColor.r, s.baseGlowColor.g, s.baseGlowColor.b, 0f);
                if (s.coreImage != null)
                    s.coreImage.color = new Color(1f, 1f, 1f, 0f);
                if (s.rayHImage != null)
                    s.rayHImage.color = new Color(1f, 1f, 1f, 0f);
                if (s.rayVImage != null)
                    s.rayVImage.color = new Color(1f, 1f, 1f, 0f);
            }
        }

        private void UpdateStarGlows()
        {
            if (!screenStars.TryGetValue(current, out var list) || list.Count == 0)
                return;

            if (entranceWarmupFrames > 0)
                return;

            starGlowElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
            float elapsed = starGlowElapsed;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                float appear = Mathf.Clamp01((elapsed - s.delay) / 0.28f);
                float appearEase = 1f - Mathf.Pow(1f - appear, 3f);
                float gain = appearEase * s.intensity;

                // Pure gentle light pulse — no spinning or tilting
                float wave = 0.5f + 0.5f * Mathf.Sin(elapsed * s.speed + s.phase);
                float sparkle = wave * wave;

                if (s.outerGlow != null && s.outerImage != null)
                {
                    float outerScale = Mathf.Lerp(0.75f, 1.38f, wave) * Mathf.Lerp(0.45f, 1f, appearEase);
                    s.outerGlow.localScale = Vector3.one * outerScale;
                    float outerAlpha = Mathf.Lerp(0.18f, 0.88f, wave) * gain;
                    s.outerImage.color = new Color(s.baseGlowColor.r, s.baseGlowColor.g, s.baseGlowColor.b, outerAlpha);
                }

                if (s.rayH != null && s.rayV != null && s.rayHImage != null && s.rayVImage != null)
                {
                    float rayLen = Mathf.Lerp(0.45f, 1.32f, sparkle) * appearEase;
                    float rayThick = Mathf.Lerp(0.65f, 1.05f, sparkle);
                    s.rayH.localScale = new Vector3(rayLen, rayThick, 1f);
                    s.rayV.localScale = new Vector3(rayThick, rayLen, 1f);
                    float rayAlpha = Mathf.Lerp(0.06f, 0.78f, sparkle) * gain;
                    Color rayColor = Color.Lerp(s.baseGlowColor, Color.white, 0.65f);
                    rayColor.a = rayAlpha;
                    s.rayHImage.color = rayColor;
                    s.rayVImage.color = rayColor;
                }

                if (s.coreGlow != null && s.coreImage != null)
                {
                    float coreScale = Mathf.Lerp(0.68f, 1.24f, sparkle) * appearEase;
                    s.coreGlow.localScale = Vector3.one * coreScale;
                    float coreAlpha = Mathf.Lerp(0.10f, 0.82f, sparkle) * gain;
                    s.coreImage.color = new Color(1f, 1f, 1f, coreAlpha);
                }

                // Smoothly blend into gentle brightness-matching breath on standalone Intro star sprites (zero scale snap!)
                if (s.star != null && elapsed > s.delay + 0.30f)
                {
                    float breathBlend = Mathf.Clamp01((elapsed - (s.delay + 0.30f)) / 0.25f);
                    float starScale = Mathf.Lerp(1f, Mathf.Lerp(0.95f, 1.10f, sparkle), breathBlend);
                    s.star.localScale = Vector3.one * starScale;
                }
            }
        }

        private sealed class PrizeIdleMotion
        {
            public RectTransform rays;
            public RectTransform prize;
            public Vector2 prizeRestPos;
            public readonly List<(RectTransform rect, Vector2 restPos, float phase, float speed, float amp)> confetti = new();
        }

        private sealed class UiMicroAnim
        {
            public UnityEngine.Object key;
            public string tag;
            public float elapsed;
            public float duration;
            public Action<float> apply;
            public Action onComplete;
        }

        private void StartMicroAnim(UnityEngine.Object key, string tag, float duration,
            Action<float> apply, Action onComplete = null)
        {
            if (key == null)
                return;
            for (int i = microAnims.Count - 1; i >= 0; i--)
            {
                if (microAnims[i].key == key && microAnims[i].tag == tag)
                    microAnims.RemoveAt(i);
            }
            if (duration <= 0f)
            {
                apply?.Invoke(1f);
                onComplete?.Invoke();
                return;
            }
            apply?.Invoke(0f);
            microAnims.Add(new UiMicroAnim
            {
                key = key,
                tag = tag,
                elapsed = 0f,
                duration = duration,
                apply = apply,
                onComplete = onComplete
            });
        }

        private void CancelMicroAnims(UnityEngine.Object key)
        {
            if (key == null)
                return;
            for (int i = microAnims.Count - 1; i >= 0; i--)
                if (microAnims[i].key == key)
                    microAnims.RemoveAt(i);
        }

        private void UpdateMicroAnims()
        {
            if (microAnims.Count == 0)
                return;
            float dt = Time.unscaledDeltaTime;
            for (int i = microAnims.Count - 1; i >= 0; i--)
            {
                UiMicroAnim anim = microAnims[i];
                if (anim.key == null)
                {
                    microAnims.RemoveAt(i);
                    continue;
                }
                anim.elapsed += dt;
                float t = Mathf.Clamp01(anim.elapsed / anim.duration);
                anim.apply?.Invoke(t);
                if (t >= 1f)
                {
                    microAnims.RemoveAt(i);
                    anim.onComplete?.Invoke();
                }
            }
        }

        // Playful squash-and-stretch pop (used for outfit try-on, avatar pick, quiz selection)
        private void PlayPop(RectTransform target, float dipScale = 0.94f, float peakScale = 1.045f, float duration = 0.22f)
        {
            if (target == null)
                return;
            StartMicroAnim(target, "pop", duration, t =>
            {
                float s;
                if (t < 0.35f)
                    s = Mathf.Lerp(1f, dipScale, t / 0.35f);
                else if (t < 0.72f)
                    s = Mathf.Lerp(dipScale, peakScale, Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.37f));
                else
                    s = Mathf.Lerp(peakScale, 1f, Mathf.SmoothStep(0f, 1f, (t - 0.72f) / 0.28f));
                target.localScale = Vector3.one * s;
            }, () => { if (target != null) target.localScale = Vector3.one; });
        }

        // Gentle horizontal wiggle for wrong quiz answers or invalid auth input
        private void PlayWiggle(RectTransform target, float amplitude = 6f, float duration = 0.26f)
        {
            if (target == null)
                return;
            // Cancel any in-progress wiggle cleanly before capturing base X
            for (int i = microAnims.Count - 1; i >= 0; i--)
            {
                if (microAnims[i].key == target && microAnims[i].tag == "wiggle")
                {
                    microAnims[i].onComplete?.Invoke();
                    microAnims.RemoveAt(i);
                }
            }
            Vector2 rest = target.anchoredPosition;
            StartMicroAnim(target, "wiggle", duration, t =>
            {
                float damp = 1f - t;
                float x = Mathf.Sin(t * Mathf.PI * 5f) * amplitude * damp * damp;
                target.anchoredPosition = new Vector2(rest.x + x, rest.y);
            }, () => { if (target != null) target.anchoredPosition = rest; });
        }

        // Smooth anchoredPosition glide (used for toggles, wardrobe category pill, inbox filter reflow)
        private void AnimateAnchoredPosition(RectTransform target, Vector2 to, float duration = 0.18f, string tag = "move")
        {
            if (target == null)
                return;
            Vector2 from = target.anchoredPosition;
            if ((to - from).sqrMagnitude < 0.01f)
            {
                target.anchoredPosition = to;
                return;
            }
            StartMicroAnim(target, tag, duration, t =>
            {
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                target.anchoredPosition = Vector2.LerpUnclamped(from, to, ease);
            }, () => { if (target != null) target.anchoredPosition = to; });
        }

        // Smooth graphic color lerp (used for settings toggle track)
        private void AnimateGraphicColor(Graphic target, Color to, float duration = 0.16f)
        {
            if (target == null)
                return;
            Color from = target.color;
            StartMicroAnim(target, "color", duration, t =>
            {
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                target.color = Color.Lerp(from, to, ease);
            }, () => { if (target != null) target.color = to; });
        }

        // Smooth progress bar fill for Books & Stickers
        private void AnimateProgressBar(RectTransform progress, RectTransform track, float targetRatio, float duration = 0.36f)
        {
            if (progress == null || track == null)
                return;
            float targetWidth = track.sizeDelta.x * Mathf.Clamp01(targetRatio);
            float trackLeft = track.anchoredPosition.x - track.sizeDelta.x * 0.5f;
            float y = progress.anchoredPosition.y;
            float h = progress.sizeDelta.y;
            StartMicroAnim(progress, "progress", duration, t =>
            {
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float w = targetWidth * ease;
                progress.sizeDelta = new Vector2(w, h);
                progress.anchoredPosition = new Vector2(trackLeft + w * 0.5f, y);
            }, () =>
            {
                if (progress == null) return;
                progress.sizeDelta = new Vector2(targetWidth, h);
                progress.anchoredPosition = new Vector2(trackLeft + targetWidth * 0.5f, y);
            });
        }

        private void BindEntranceMotion()
        {
            // Intro choreography: clean green background + 2 ellipses appear first (0.00..0.16s),
            // then notebook pages -> Mascot Sóc -> paperclip & sticky note -> staggered R-I-D-I tiles + star -> 4 twinkling stars!
            const ScreenId intro = ScreenId.Intro;
            Add(intro, "3635:8340", .16f, .50f, y: -56, scale: .90f); // Trang giấy
            Add(intro, "3635:8341", .24f, .50f, y: -64, scale: .90f); // Trang giấy 2
            Add(intro, "3635:8344", .36f, .56f, y: -48, scale: .72f); // Mascot/Sóc
            Add(intro, "3635:8343", .48f, .40f, y: 26,  scale: .78f); // Kẹp giấy
            Add(intro, "3635:8342", .54f, .42f, y: -22, scale: .76f); // Giấy nhớ

            RectTransform ridiRoot = LayerAt(intro, "3635:8359");
            string[] tileNames = { "Tile_R", "Tile_I1", "Tile_D", "Tile_I2" };
            bool hasSplitTiles = ridiRoot != null && ridiRoot.Find("Tile_R") != null;
            introLogoDelay = hasSplitTiles ? .60f : .68f;
            if (hasSplitTiles)
            {
                for (int i = 0; i < tileNames.Length; i++)
                {
                    RectTransform tile = ridiRoot.Find(tileNames[i]) as RectTransform;
                    Register(intro, tile, introLogoDelay + i * .08f, .40f, new Vector2(0, -34), .42f);
                }
                RectTransform cornerStar = ridiRoot.Find("Star_TileCorner") as RectTransform;
                Register(intro, cornerStar, .94f, .36f, new Vector2(0, -14), .20f);
            }
            else
            {
                Add(intro, "3635:8359", introLogoDelay, .52f, y: -44, scale: .84f); // Ridi wordmark fallback
            }

            Add(intro, "3635:8345", .78f, .34f, scale: .25f);         // Sparkle 1
            Add(intro, "3635:8347", .88f, .34f, scale: .25f);         // Sparkle 2
            Add(intro, "3635:8349", .98f, .34f, scale: .25f);         // Sparkle 3
            Add(intro, "3635:8351", 1.08f, .34f, scale: .25f);        // Sparkle 4
            BindStarGlows();
            BindIntroIdle(hasSplitTiles ? ridiRoot : null);

            Onboarding(ScreenId.OnboardingScan, "3655:11983", "3635:8387", "3635:8388", "3635:8389");
            Onboarding(ScreenId.OnboardingStory, "3686:12380", "3635:8413", "3635:8414", "3635:8416");
            Onboarding(ScreenId.OnboardingStickers, "3691:12706", "3635:8445", "3635:8446", "3635:8449");

            Add(ScreenId.Welcome, "3298:10078", 0, .42f, y: -12, scale: .96f);
            Add(ScreenId.Welcome, "3324:10461", .12f, .28f);
            Add(ScreenId.Welcome, "3295:7976", .11f, .32f, y: -10);
            Add(ScreenId.Welcome, "3298:9739", .17f, .32f, y: -8);

            // Joyful reward screen choreography + idle sunburst/float setup
            RegisterPrizeScreen(ScreenId.StickerPrize, "3342:11353", "3342:11356",
                new[] { "3342:11363", "3342:11369" },
                new[] { "3342:11359", "3342:11360", "3342:11361" }, "sticker-ok");
            RegisterPrizeScreen(ScreenId.GrandPrize, "3345:11902", "3345:11905",
                new[] { "3345:12202", "3345:12206" },
                new[] { "3345:11911", "3345:11912", "3345:11913" }, "grand-ok");

            foreach (var screen in new[] { ScreenId.Guide, ScreenId.GuideNext })
            {
                var root = Root(screen);
                Register(screen, root.Find("Minh họa hướng dẫn") as RectTransform, 0, .28f, new Vector2(24, 0), 1);
                Register(screen, root.Find("Bước hướng dẫn") as RectTransform, .03f, .24f, new Vector2(16, 0), 1);
                Register(screen, root.Find("Nội dung hướng dẫn") as RectTransform, .06f, .24f, new Vector2(12, 0), 1);
            }

            // Scroll screens (Home, Profile, Settings) switch cleanly without CanvasGroup alpha
            // fade, preventing layered cards/stickers from bleeding through on frame 1.

            Add(ScreenId.Books, "collection-book-cover", 0, .26f, y: -12, scale: .96f);
            Add(ScreenId.Books, "3400:8229", .05f, .26f, y: -12, scale: .96f);
            Add(ScreenId.Books, "3410:8323", .08f, .26f, scale: .8f);
            Add(ScreenId.Books, "3410:8327", .08f, .24f, y: -8);

            Add(ScreenId.Stickers, "3410:8434", 0, .24f, y: -10, scale: .97f);
            Add(ScreenId.Stickers, "3418:9034", .02f, .24f, y: -10);
            for (int i = 0; i < StickerLayerIds.Length; i++)
                Add(ScreenId.Stickers, StickerLayerIds[i], .04f + i * .03f, .26f, y: -12, scale: .92f);

            // Quiz: card rises cleanly, then 4 answer choices wave in
            Add(ScreenId.Quiz, "quiz-card-shadow", 0, .24f, y: -12);
            Add(ScreenId.Quiz, "quiz-card-body", 0, .24f, y: -12);
            Add(ScreenId.Quiz, "3418:8967", .02f, .26f, y: -10, scale: .97f);
            Add(ScreenId.Quiz, "3418:8973", .02f, .24f, y: -12);
            Add(ScreenId.Quiz, "quiz-question-index", .04f, .24f, y: -8);
            Add(ScreenId.Quiz, "quiz-question", .06f, .24f, y: -8);
            if (quizChoices != null)
            {
                for (int i = 0; i < quizChoices.Length; i++)
                    Register(ScreenId.Quiz, (RectTransform)quizChoices[i].face.transform.parent,
                        .06f + i * .035f, .24f, new Vector2(0, -12), .95f);
            }
            Add(ScreenId.Quiz, "3418:9180", .16f, .24f, y: -8);

            // Setup flow: Name, Age, Avatar
            Add(ScreenId.Name, "3249:10841", 0, .24f, y: -10);
            Add(ScreenId.Name, "3249:10842", .04f, .24f, y: -8);
            Add(ScreenId.Name, "3249:10835", .07f, .24f, y: -10);
            Add(ScreenId.Name, "3249:10936", .10f, .34f, y: -12, scale: .92f);

            Add(ScreenId.Age, "3249:11118", 0, .24f, y: -10);
            Add(ScreenId.Age, "age-hero", .05f, .34f, y: -10, scale: .95f);

            Add(ScreenId.Avatar, "3279:4214", 0, .24f, y: -10);
            Add(ScreenId.Avatar, "I3286:7568;3286:5046", .04f, .34f, y: -10, scale: .90f);
            if (avatarGrid != null)
            {
                for (int i = 0; i < avatarGrid.childCount; i++)
                    Register(ScreenId.Avatar, avatarGrid.GetChild(i) as RectTransform,
                        .06f + i * .028f, .24f, new Vector2(0, -10), .93f);
            }

            // Wardrobe stage pop
            Add(ScreenId.Wardrobe, "3585:7199", 0, .26f, y: -10, scale: .97f);

            // Inbox staggered rows (pure fade so filter reflow owns anchoredPosition.y)
            for (int i = 0; i < mailRows.Count; i++)
                Register(ScreenId.Inbox, mailRows[i].root, i * .035f, .22f, Vector2.zero, 1);

            tabArtwork[ScreenId.Home] = GetGraphic<Image>(ScreenId.Home, "3174:3817");
            tabArtwork[ScreenId.Guide] = GetGraphic<Image>(ScreenId.Guide, "3418:9192");
            tabArtwork[ScreenId.GuideNext] = GetGraphic<Image>(ScreenId.GuideNext, "3418:9591");
            tabArtwork[ScreenId.Books] = GetGraphic<Image>(ScreenId.Books, "3389:8026");
            tabArtwork[ScreenId.Stickers] = GetGraphic<Image>(ScreenId.Stickers, "3410:8333");
            tabArtwork[ScreenId.Profile] = GetGraphic<Image>(ScreenId.Profile, "3476:9107");

            void RegisterPrizeScreen(ScreenId screen, string raysId, string prizeId,
                string[] ribbonIds, string[] textIds, string buttonId)
            {
                Add(screen, raysId, .02f, .44f, scale: .55f);
                Add(screen, prizeId, .08f, .48f, y: -14, scale: .65f);
                foreach (string id in ribbonIds)
                    Add(screen, id, .04f, .36f, y: 12, scale: .88f);
                for (int i = 0; i < textIds.Length; i++)
                    Add(screen, textIds[i], .14f + i * .04f, .28f, y: -10);
                Add(screen, buttonId, .22f, .30f, y: -8, scale: .92f);

                var idle = new PrizeIdleMotion
                {
                    rays = LayerAt(screen, raysId),
                    prize = LayerAt(screen, prizeId)
                };
                if (idle.prize != null)
                    idle.prizeRestPos = idle.prize.anchoredPosition;
                var root = Root(screen);
                int idx = 0;
                foreach (Transform child in root)
                {
                    if (child.name.StartsWith("Confetti", StringComparison.Ordinal))
                    {
                        var rt = child as RectTransform;
                        if (rt != null)
                        {
                            idle.confetti.Add((rt, rt.anchoredPosition,
                                idx * 0.73f, 1.5f + (idx % 4) * 0.35f, 3.5f + (idx % 3) * 1.5f));
                            idx++;
                        }
                    }
                }
                prizeIdles[screen] = idle;
            }

            void Onboarding(ScreenId screen, string hero, string title, string caption, string indicator)
            {
                Register(screen, LayerAt(screen, hero), 0, .34f, new Vector2(22, 0), 1.025f);
                Register(screen, LayerAt(screen, title), .04f, .28f, new Vector2(28, 0), 1);
                Register(screen, LayerAt(screen, caption), .08f, .28f, new Vector2(20, 0), 1);
                Add(screen, indicator, .06f, .25f, scale: .68f);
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
            if (playingEntrance != null)
                foreach (var layer in playingEntrance)
                    layer.Reset();
            entranceElapsed = 0f;
            introIdleElapsed = 0f;
            starGlowElapsed = 0f;
            // Wait 2 startup frames during cold boot (Awake/Frame 1) so the clean green background shows first
            // and the Intro reveal never skips or hitches on mobile/Editor startup!
            entranceWarmupFrames = Time.frameCount <= 1 ? 2 : 0;
            prizeIdleStarted = Time.unscaledTimeAsDouble;
            ResetPrizeIdle(screen);
            ResetIntroIdle();
            ResetStarGlows(screen);
            if (playingEntrance != null)
                foreach (var layer in playingEntrance)
                    layer.Apply(0f, guideDirection);
        }

        private void ResetPrizeIdle(ScreenId screen)
        {
            if (!prizeIdles.TryGetValue(screen, out var idle))
                return;
            if (idle.rays != null)
                idle.rays.localRotation = Quaternion.identity;
            if (idle.prize != null)
                idle.prize.anchoredPosition = idle.prizeRestPos;
            for (int i = 0; i < idle.confetti.Count; i++)
                idle.confetti[i].rect.anchoredPosition = idle.confetti[i].restPos;
        }

        private void UpdatePrizeIdle()
        {
            if (!prizeIdles.TryGetValue(current, out var idle))
                return;

            float dt = Time.unscaledDeltaTime;
            if (idle.rays != null)
                idle.rays.Rotate(0f, 0f, -15f * dt);

            float elapsed = (float)(Time.unscaledTimeAsDouble - prizeIdleStarted);
            // Gently float the prize icon after its entrance pop has finished
            if (idle.prize != null && playingEntrance == null)
            {
                float bob = Mathf.Sin((elapsed - 0.56f) * 2.4f) * 3.5f;
                idle.prize.anchoredPosition = new Vector2(idle.prizeRestPos.x, idle.prizeRestPos.y + bob);
            }

            for (int i = 0; i < idle.confetti.Count; i++)
            {
                var c = idle.confetti[i];
                float dy = Mathf.Sin(elapsed * c.speed + c.phase) * c.amp;
                float dx = Mathf.Cos(elapsed * c.speed * 0.7f + c.phase) * (c.amp * 0.45f);
                c.rect.anchoredPosition = new Vector2(c.restPos.x + dx, c.restPos.y + dy);
            }
        }

        private void UpdateEntrance()
        {
            UpdateIntroCrossfade();
            if (entranceWarmupFrames > 0)
            {
                entranceWarmupFrames--;
                return;
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.033f);
            if (current == ScreenId.Intro)
            {
                introIdleElapsed += dt;
                UpdateIntroIdle();
            }
            if (playingEntrance == null)
                return;
            // Clamp dt per frame so a single cold-start hitch can never make foreground layers snap or jump!
            float previousElapsed = entranceElapsed;
            entranceElapsed += dt;
            // Follow the animation clock through cold-start stalls and skip the cue if Intro was dismissed.
            if (current == ScreenId.Intro && previousElapsed <= introLogoDelay && entranceElapsed > introLogoDelay)
                ArAudioManager.Instance?.PlayIntroSparkle();
            bool finished = true;
            foreach (var layer in playingEntrance)
                finished &= layer.Apply(entranceElapsed, guideDirection);
            if (finished)
                playingEntrance = null;
        }

        private void BindIntroIdle(RectTransform ridiRoot)
        {
            introIdleParts.Clear();
            void AddIdle(RectTransform rt, float phase, float bobAmp, float tiltAmp, float speed, float readyAt)
            {
                if (rt != null)
                    introIdleParts.Add((rt, rt.anchoredPosition, phase, bobAmp, tiltAmp, speed, readyAt));
            }
            AddIdle(LayerAt(ScreenId.Intro, "3635:8344"), 0.0f, 2.4f, 1.4f, 2.4f, 0.94f); // Mascot/Sóc
            AddIdle(LayerAt(ScreenId.Intro, "3635:8342"), 1.2f, 1.6f, 2.0f, 2.1f, 0.98f); // Giấy nhớ
            AddIdle(LayerAt(ScreenId.Intro, "3635:8343"), 2.1f, 1.4f, 2.2f, 2.0f, 0.90f); // Kẹp giấy
            if (ridiRoot != null)
            {
                string[] tileNames = { "Tile_R", "Tile_I1", "Tile_D", "Tile_I2" };
                for (int i = 0; i < tileNames.Length; i++)
                {
                    var tile = ridiRoot.Find(tileNames[i]) as RectTransform;
                    AddIdle(tile, i * 0.72f, 2.2f, 1.8f, 3.3f, 1.02f + i * 0.08f);
                }
                var star = ridiRoot.Find("Star_TileCorner") as RectTransform;
                AddIdle(star, 0.8f, 1.8f, 6.5f, 3.0f, 1.32f);
            }
        }

        private void ResetIntroIdle()
        {
            for (int i = 0; i < introIdleParts.Count; i++)
            {
                var p = introIdleParts[i];
                if (p.rect == null) continue;
                p.rect.anchoredPosition = p.restPos;
                p.rect.localRotation = Quaternion.identity;
            }
        }

        private void UpdateIntroIdle()
        {
            for (int i = 0; i < introIdleParts.Count; i++)
            {
                var p = introIdleParts[i];
                if (p.rect == null || introIdleElapsed < p.readyAt) continue;
                float t = introIdleElapsed - p.readyAt;
                float blend = Mathf.Clamp01(t * 2.5f);
                float bob = Mathf.Sin(t * p.speed + p.phase) * p.bobAmp * blend;
                float tilt = Mathf.Cos(t * (p.speed * 0.82f) + p.phase) * p.tiltAmp * blend;
                p.rect.anchoredPosition = new Vector2(p.restPos.x, p.restPos.y + bob);
                p.rect.localRotation = Quaternion.Euler(0f, 0f, tilt);
            }
        }

        private void StartIntroCrossfade()
        {
            FinishIntroCrossfade();
            RectTransform introRoot = Root(ScreenId.Intro);
            if (introRoot == null) return;
            if (!introRoot.TryGetComponent(out CanvasGroup cg))
                cg = introRoot.gameObject.AddComponent<CanvasGroup>();
            outgoingIntroRoot = introRoot;
            outgoingIntroGroup = cg;
            outgoingIntroGroup.alpha = 1f;
            outgoingIntroGroup.blocksRaycasts = false;
            outgoingIntroGroup.interactable = false;
            outgoingIntroRoot.localScale = Vector3.one;
            outgoingIntroRoot.SetAsLastSibling();
            outgoingIntroRoot.gameObject.SetActive(true);
            introFadeElapsed = 0f;
        }

        private void UpdateIntroCrossfade()
        {
            if (outgoingIntroRoot == null || outgoingIntroGroup == null)
                return;
            introFadeElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
            float t = Mathf.Clamp01(introFadeElapsed / IntroFadeDuration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            outgoingIntroGroup.alpha = 1f - ease;
            outgoingIntroRoot.localScale = Vector3.one * (1f + ease * 0.035f);
            if (t >= 1f)
                FinishIntroCrossfade();
        }

        private void FinishIntroCrossfade()
        {
            if (outgoingIntroRoot == null) return;
            if (outgoingIntroGroup != null)
            {
                outgoingIntroGroup.alpha = 1f;
                outgoingIntroGroup.blocksRaycasts = true;
                outgoingIntroGroup.interactable = true;
            }
            outgoingIntroRoot.localScale = Vector3.one;
            if (current != ScreenId.Intro)
                outgoingIntroRoot.gameObject.SetActive(false);
            outgoingIntroRoot = null;
            outgoingIntroGroup = null;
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
            // Keep incomingTabs at full alpha=1 underneath while fading outgoingTabs 1->0 on top:
            // shared icon pixels stay mathematically at 100% opacity (zero flicker/dip) while the
            // active green pill crossfades smoothly.
            incomingTabs.canvasRenderer.SetAlpha(1);
            tabChangeStarted = Time.unscaledTimeAsDouble;
        }

        private void UpdateTabChange()
        {
            if (incomingTabs == null)
                return;
            float t = Mathf.SmoothStep(0, 1, (float)(Time.unscaledTimeAsDouble - tabChangeStarted) / .14f);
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
