using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        [SerializeField] private RectTransform firstHomeBook;

        private void BuildBookShelves(Sprite[] covers)
        {
            View home = ViewFor(ScreenId.Home);
            RectTransform shelf = Place(home.content, "Kệ sách", new Rect(22, 807 - ContentTop(home), 358, 165));
            shelf.gameObject.AddComponent<RectMask2D>();
            var wheelTarget = shelf.gameObject.AddComponent<Image>();
            wheelTarget.color = Color.clear;
            RectTransform items = Place(shelf, "Sách", new Rect(0, 0, 562, 165));
            var list = shelf.gameObject.AddComponent<BookShelfScroll>();
            list.viewport = shelf;
            list.content = items;
            list.vertical = false;
            list.movementType = ScrollRect.MovementType.Clamped;

            string[] titles = { "Trạm thu phí quái lạ", "Phù thủy xứ Oz", "Hansel và Gretel", "Alice" };
            Color[] spines =
            {
                new Color32(197, 97, 97, 255), new Color32(52, 173, 144, 255),
                new Color32(179, 78, 136, 255), new Color32(121, 151, 52, 255)
            };
            for (int i = 0; i < titles.Length; i++)
            {
                RectTransform book = Place(items, titles[i], new Rect(14 + i * 136, 1, 120, 160));
                AddBookCover(book, covers[i], 120, 160, 12, i == 0 ? 11 : 8, spines[i]);
                if (i == 0)
                    firstHomeBook = book;
            }

            View profile = ViewFor(ScreenId.Profile);
            RectTransform owned = Place(profile.content, "Bìa sách của bé",
                new Rect(16, 675 - ContentTop(profile), 112, 149.3f));
            AddBookCover(owned, covers[0], 112, 149.3f, 11, 10, spines[0]);
        }

        private static void AddBookCover(RectTransform book, Sprite sprite, float width, float height,
            float radius, float spine, Color spineColor)
        {
            Shape(book, "Bóng bìa", new Rect(0, 4, width, height), SettingsShadow, radius);
            UiShape cutout = Shape(book, "Viền bìa", new Rect(0, 0, width, height), spineColor, radius);
            cutout.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var image = Place(cutout.rectTransform, "Ảnh bìa", new Rect(spine, 0, width - spine, height))
                .gameObject.AddComponent<RawImage>();
            image.texture = sprite.texture;
            image.uvRect = CoverCrop(sprite.texture, (width - spine) / height);
            image.raycastTarget = false;
            Shape(cutout.rectTransform, "Vệt sáng gáy sách", new Rect(8 * width / 120, 0, 3 * width / 120, height),
                new Color(1, 1, 1, 0.35f));
        }

        private static Rect CoverCrop(Texture texture, float targetAspect)
        {
            float aspect = (float)texture.width / texture.height;
            float width = Mathf.Min(1, targetAspect / aspect);
            float height = Mathf.Min(1, aspect / targetAspect);
            return new Rect((1 - width) / 2, (1 - height) / 2, width, height);
        }
    }
}
