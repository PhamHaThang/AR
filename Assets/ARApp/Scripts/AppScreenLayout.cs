using UnityEngine;

namespace RungChuongVang
{
    [DisallowMultipleComponent]
    internal sealed class AppScreenLayout : MonoBehaviour
    {
        [SerializeField] internal ArApp.ScreenId screen;

        internal const float Width = 402;
        internal const float Height = 874;
        internal const float MinimumHeight = 790;

        internal float VerticalWeight(Rect bounds)
        {
            float y = bounds.center.y;
            if (y >= 745)
                return 1;

            switch (screen)
            {
                case ArApp.ScreenId.Intro:
                    if (y < 110 && bounds.width > 250)
                        return 0;
                    return 0.5f;
                case ArApp.ScreenId.OnboardingScan:
                case ArApp.ScreenId.OnboardingStory:
                case ArApp.ScreenId.OnboardingStickers:
                    return Mathf.InverseLerp(503, 745, y);
                case ArApp.ScreenId.Home:
                case ArApp.ScreenId.Profile:
                case ArApp.ScreenId.Inbox:
                case ArApp.ScreenId.Settings:
                    return 0;
                case ArApp.ScreenId.Register:
                case ArApp.ScreenId.Login:
                    return y < 140 ? 0 : 0.38f;
                case ArApp.ScreenId.Scan:
                case ArApp.ScreenId.StickerPrize:
                case ArApp.ScreenId.GrandPrize:
                    return y < 130 ? 0 : 0.5f;
                default:
                    return Mathf.InverseLerp(130, 745, y);
            }
        }

        internal static void Position(RectTransform item, RectTransform parent, Rect bounds)
        {
            float weight = parent.TryGetComponent(out AppScreenLayout layout) ? layout.VerticalWeight(bounds) : 0;
            item.anchorMin = item.anchorMax = new Vector2(0, 1 - weight);
            item.pivot = new Vector2(0.5f, 0.5f);
            item.sizeDelta = bounds.size;
            item.anchoredPosition = new Vector2(bounds.center.x, Height * weight - bounds.center.y);
        }

        internal static void Stretch(RectTransform item, Vector2 min = default, Vector2 max = default)
        {
            item.anchorMin = Vector2.zero;
            item.anchorMax = Vector2.one;
            item.offsetMin = min;
            item.offsetMax = max;
        }
    }
}
