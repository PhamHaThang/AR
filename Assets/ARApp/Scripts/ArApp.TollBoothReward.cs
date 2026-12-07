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

            // Official Figma golden ribbon banner (reused directly from ScreenId.StickerPrize [3342:11363])
            Image ribbonSource = GetGraphic<Image>(ScreenId.StickerPrize, "3342:11363");
            var ribbonRect = new GameObject("Ruy băng hoàn thành", typeof(RectTransform)).GetComponent<RectTransform>();
            ribbonRect.SetParent(rewardBannerRoot, false);
            ribbonRect.anchorMin = new Vector2(0.5f, 1f);
            ribbonRect.anchorMax = new Vector2(0.5f, 1f);
            ribbonRect.pivot = new Vector2(0.5f, 0.5f);
            ribbonRect.sizeDelta = new Vector2(224f, 55f);
            ribbonRect.anchoredPosition = new Vector2(0f, 3f);

            if (ribbonSource != null && ribbonSource.sprite != null)
            {
                var ribbonImg = ribbonRect.gameObject.AddComponent<Image>();
                ribbonImg.sprite = ribbonSource.sprite;
                ribbonImg.preserveAspect = true;
                ribbonImg.raycastTarget = false;
            }
            else
            {
                var fallback = ribbonRect.gameObject.AddComponent<UiShape>();
                fallback.color = Gold;
                fallback.radius = 18f;
                fallback.raycastTarget = false;
            }

            // Official Ribbon typography: Baloo 2 ExtraBold, 19px, RibbonInk (#775B10)
            var ribbonLabel = new GameObject("Nhãn ruy băng", typeof(RectTransform)).AddComponent<Text>();
            ribbonLabel.transform.SetParent(ribbonRect, false);
            AppScreenLayout.Stretch(ribbonLabel.rectTransform, new Vector2(18f, 8f), new Vector2(-18f, -2f));
            ribbonLabel.font = heavyTitleFont ? heavyTitleFont : titleFont;
            ribbonLabel.fontSize = 19;
            ribbonLabel.color = RibbonInk;
            ribbonLabel.alignment = TextAnchor.MiddleCenter;
            ribbonLabel.text = "HOÀN THÀNH!";
            ribbonLabel.raycastTarget = false;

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
