using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private RectTransform rewardBannerRoot;
        private RectTransform rewardButtonVisual;
        private Text rewardCaptionLabel;
        private bool rewardBannerShown;
        private float rewardBannerSlide;
        private float rewardBannerDelay;
        private float rewardPulseTime;

        // Exact RungChuongVang Figma Design System tokens (from UiLayout.json StickerPrize & Cards)
        private static readonly Color RibbonInk = new Color32(119, 91, 16, 255);
        private static readonly Color AmbientCocoa = new Color32(31, 26, 20, 72);
        private static readonly Color ConfettiCoral = new Color32(255, 139, 139, 235);
        private static readonly Color ConfettiGold = new Color32(255, 208, 80, 235);
        private static readonly Color ConfettiSky = new Color32(99, 193, 255, 235);
        private static readonly Color ConfettiMint = new Color32(72, 207, 175, 235);

        private const float RewardBannerMargin = 32f; // 16px left + 16px right (standard 370px Figma card width)
        private const float RewardBannerHeight = 154f;
        private const float RewardBannerBottom = 16f;

        private void EnsureRewardBanner()
        {
            if (rewardBannerRoot != null) return;

            RectTransform scanRoot = Root(ScreenId.Scan);
            var go = new GameObject("Khung nhận thưởng trạm thu phí", typeof(RectTransform));
            rewardBannerRoot = go.GetComponent<RectTransform>();
            rewardBannerRoot.SetParent(scanRoot, false);
            rewardBannerRoot.anchorMin = new Vector2(0f, 0f);
            rewardBannerRoot.anchorMax = new Vector2(1f, 0f);
            rewardBannerRoot.pivot = new Vector2(0.5f, 0f);
            rewardBannerRoot.sizeDelta = new Vector2(-RewardBannerMargin, RewardBannerHeight);
            rewardBannerRoot.anchoredPosition = new Vector2(0f, -RewardBannerHeight - 56f);

            // Soft warm cocoa ambient shadow over live AR camera feed
            var ambientShadow = new GameObject("Bóng mềm", typeof(RectTransform)).AddComponent<UiShape>();
            ambientShadow.transform.SetParent(rewardBannerRoot, false);
            AppScreenLayout.Stretch(ambientShadow.rectTransform, new Vector2(4f, -11f), new Vector2(-4f, -6f));
            ambientShadow.color = AmbientCocoa;
            ambientShadow.radius = 30f;
            ambientShadow.raycastTarget = false;

            // Official Figma 3D card bottom shadow (SettingsShadow, y offset -7, radius 30)
            var baseShadow = new GameObject("Bóng thẻ", typeof(RectTransform)).AddComponent<UiShape>();
            baseShadow.transform.SetParent(rewardBannerRoot, false);
            AppScreenLayout.Stretch(baseShadow.rectTransform, new Vector2(0f, -7f), new Vector2(0f, -7f));
            baseShadow.color = SettingsShadow;
            baseShadow.radius = 30f;
            baseShadow.raycastTarget = false;

            // Official Figma Cream card surface with CardBorder (exact match to StickerPrize / Home / Quiz cards)
            var card = new GameObject("Mặt khung", typeof(RectTransform)).AddComponent<UiShape>();
            card.transform.SetParent(rewardBannerRoot, false);
            AppScreenLayout.Stretch(card.rectTransform);
            card.color = Cream;
            card.border = CardBorder;
            card.borderWidth = 2f;
            card.radius = 30f;
            card.raycastTarget = true;

            // Subtle official Figma confetti pieces flanking the ribbon
            AddConfettiPiece(rewardBannerRoot, new Vector2(26f, -20f), new Vector2(9f, 13f), 22f, ConfettiCoral);
            AddConfettiPiece(rewardBannerRoot, new Vector2(44f, -34f), new Vector2(8f, 11f), -28f, ConfettiSky);
            AddConfettiPiece(rewardBannerRoot, new Vector2(-26f, -20f), new Vector2(9f, 13f), -24f, ConfettiGold, rightSide: true);
            AddConfettiPiece(rewardBannerRoot, new Vector2(-44f, -34f), new Vector2(8f, 11f), 26f, ConfettiMint, rightSide: true);

            CreateQuestRibbon(rewardBannerRoot, "Ruy băng hoàn thành", "HOÀN THÀNH!", 55f, 3f, 19);

            // Clear, large kid-friendly instruction line (Baloo 2 Bold, 19px, Ink #3B3024)
            var caption = new GameObject("Gợi ý chiêm ngưỡng", typeof(RectTransform)).AddComponent<Text>();
            caption.transform.SetParent(rewardBannerRoot, false);
            caption.rectTransform.anchorMin = new Vector2(0f, 1f);
            caption.rectTransform.anchorMax = new Vector2(1f, 1f);
            caption.rectTransform.pivot = new Vector2(0.5f, 1f);
            caption.rectTransform.sizeDelta = new Vector2(-24f, 34f);
            caption.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            caption.font = titleFont ? titleFont : boldFont;
            caption.fontSize = 19;
            caption.color = Ink;
            caption.alignment = TextAnchor.MiddleCenter;
            caption.horizontalOverflow = HorizontalWrapMode.Overflow;
            caption.text = "Xoay ngắm trạm rồi nhận quà nhé!";
            caption.raycastTarget = false;
            rewardCaptionLabel = caption;

            // Official Figma primary green 3D button (exact BuildTextButton style: height 56, radius 20, Baloo 2 24px)
            rewardButtonVisual = BuildTextButton(
                rewardBannerRoot,
                "Nút Nhận thưởng",
                new Rect(0f, 0f, 292f, 56f),
                "primary",
                "Nhận sticker",
                24f);
            rewardButtonVisual.anchorMin = new Vector2(0.5f, 0f);
            rewardButtonVisual.anchorMax = new Vector2(0.5f, 0f);
            rewardButtonVisual.pivot = new Vector2(0.5f, 0f);
            rewardButtonVisual.sizeDelta = new Vector2(292f, 56f);
            rewardButtonVisual.anchoredPosition = new Vector2(0f, 16f);
            var btnLabel = rewardButtonVisual.Find("Nhãn")?.GetComponent<Text>();
            if (btnLabel && heavyTitleFont) btnLabel.font = heavyTitleFont;
            TextButton(rewardButtonVisual, "Nhận sticker", OnClaimTollBoothReward);

            rewardBannerRoot.gameObject.SetActive(false);
        }

        private RectTransform CreateQuestRibbon(RectTransform parent, string name, string title,
            float height, float offset, int fontSize)
        {
            var ribbon = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            ribbon.SetParent(parent, false);
            ribbon.anchorMin = ribbon.anchorMax = new Vector2(.5f, 1f);
            ribbon.sizeDelta = new Vector2(224f, height);
            ribbon.anchoredPosition = new Vector2(0f, offset);
            var source = GetGraphic<Image>(ScreenId.StickerPrize, "3342:11363");
            if (source && source.sprite)
            {
                var image = ribbon.gameObject.AddComponent<Image>();
                image.sprite = source.sprite;
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            else
            {
                var fallback = ribbon.gameObject.AddComponent<UiShape>();
                fallback.color = Gold;
                fallback.radius = 18f;
                fallback.raycastTarget = false;
            }
            var label = new GameObject("Nhãn ruy băng", typeof(RectTransform)).AddComponent<Text>();
            label.transform.SetParent(ribbon, false);
            AppScreenLayout.Stretch(label.rectTransform, new Vector2(18f, 8f), new Vector2(-18f, -2f));
            label.font = heavyTitleFont ? heavyTitleFont : titleFont;
            label.fontSize = fontSize;
            label.color = RibbonInk;
            label.alignment = TextAnchor.MiddleCenter;
            label.text = title;
            label.raycastTarget = false;
            return ribbon;
        }

        private static void AddConfettiPiece(RectTransform parent, Vector2 offset, Vector2 size,
            float rotation, Color color, bool rightSide = false)
        {
            var piece = new GameObject("Confetti", typeof(RectTransform)).AddComponent<UiShape>();
            piece.transform.SetParent(parent, false);
            float xAnchor = rightSide ? 1f : 0f;
            piece.rectTransform.anchorMin = new Vector2(xAnchor, 1f);
            piece.rectTransform.anchorMax = new Vector2(xAnchor, 1f);
            piece.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            piece.rectTransform.sizeDelta = size;
            piece.rectTransform.anchoredPosition = offset;
            piece.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rotation);
            piece.color = color;
            piece.radius = 2f;
            piece.raycastTarget = false;
        }

        private void ShowRewardBanner(bool show, string customCaption = null)
        {
            if (!show)
            {
                rewardBannerShown = false;
                rewardBannerDelay = 0f;
                rewardBannerSlide = 0f;
                rewardPulseTime = 0f;
                if (rewardButtonVisual) rewardButtonVisual.localScale = Vector3.one;
                if (rewardBannerRoot != null)
                    rewardBannerRoot.gameObject.SetActive(false);
                return;
            }

            EnsureRewardBanner();
            if (rewardCaptionLabel && !string.IsNullOrEmpty(customCaption))
                rewardCaptionLabel.text = customCaption;
            rewardBannerShown = true;
            rewardBannerDelay = 0.45f;
            rewardBannerSlide = 0f;
            rewardPulseTime = 0f;
            rewardBannerRoot.anchoredPosition = new Vector2(0f, -RewardBannerHeight - 56f);
            rewardBannerRoot.gameObject.SetActive(true);
        }

        private void OnClaimTollBoothReward()
        {
            guidedPage?.ClaimReward();
        }

        private void UpdateTollBoothRewardMotion()
        {
            if (!rewardBannerRoot || !rewardBannerRoot.gameObject.activeSelf) return;

            float dt = Time.unscaledDeltaTime;
            if (rewardBannerDelay > 0f)
            {
                rewardBannerDelay -= dt;
                return;
            }
            float target = rewardBannerShown ? 1f : 0f;
            rewardBannerSlide = Mathf.MoveTowards(rewardBannerSlide, target, dt * 3.4f);
            float ease = 1f - Mathf.Pow(1f - rewardBannerSlide, 3f);
            float y = Mathf.Lerp(-RewardBannerHeight - 56f, RewardBannerBottom, ease);
            rewardBannerRoot.anchoredPosition = new Vector2(0f, y);

            // Subtle cheerful breathing pulse on the primary button once settled.
            if (rewardBannerSlide >= 1f && rewardButtonVisual)
            {
                rewardPulseTime += dt;
                float pulse = 1f + Mathf.Sin(rewardPulseTime * 3.2f) * 0.022f;
                rewardButtonVisual.localScale = Vector3.one * pulse;
            }
        }
    }
}
