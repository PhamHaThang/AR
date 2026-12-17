using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private static readonly string[] StickerLayerIds =
            { "3418:8606", "3418:8624", "3418:8642", "3418:8660", "3418:8772", "3418:8788" };
        private readonly Image[] stickerCards = new Image[4];
        private readonly GameObject[] lockedCaptions = new GameObject[4];
        private readonly GameObject[] recentIcons = new GameObject[4];
        private Color LockInk => new Color32(151, 126, 79, 255);
        private bool HasSticker(int index) => (chapterStickerMask & (1 << index)) != 0;
        private int StickerCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < StickerNames.Length; i++)
                    if (HasSticker(i)) count++;
                return count;
            }
        }

        private bool AwardChapterSticker(BookPageScanner.Chapter chapter)
        {
            int index = (int)chapter;
            if (HasSticker(index)) return false;
            chapterStickerMask |= 1 << index;
            SaveAccount();
            return true;
        }

        private void OnChapterMissionCompleted(BookPageScanner.Chapter chapter)
        {
            ShowChapterPrize(chapter, AwardChapterSticker(chapter), $"Bé đã hoàn thành nhiệm vụ chương {(int)chapter + 1}!");
        }

        private void ShowChapterPrize(BookPageScanner.Chapter chapter, bool earned, string message)
        {
            const ScreenId screen = ScreenId.StickerPrize;
            int index = (int)chapter;
            var icon = GetGraphic<Image>(screen, "3342:11356");
            // C1 has a dedicated prize illustration. Other chapters use their collection card.
            icon.sprite = index == 0 ? tollPrizeArt : defaults.chapterStickerCards[index];
            icon.preserveAspect = true;
            GetGraphic<Text>(screen, "3342:11359").text = earned ? "STICKER MỚI" : "ĐÃ SƯU TẬP";
            GetGraphic<Text>(screen, "3342:11360").text = StickerNames[index];
            GetGraphic<Text>(screen, "3342:11361").text = message;
            if (earned)
                ArAudioManager.Instance?.PlayStickerUnlock();
            Replace(screen);
        }

        private Sprite tollPrizeArt;

        // Used by the scene builder for the signed-out preview as well as the runtime UI.
        private void BuildStickerLayout()
        {
            var recent = GetGraphic<RawImage>(ScreenId.Profile, "3575:7006");
            recent.enabled = false;
            foreach (string id in StickerLayerIds)
            {
                var card = GetGraphic<Image>(ScreenId.Stickers, id);
                var caption = Shape(card.rectTransform, "Nhãn khóa", new Rect(16, 106, 81, 26), Color.white);
                Label(caption.rectTransform, "Tên ẩn", new Rect(0, 0, 81, 26), "??", 15, LockInk, heading: true);
            }
            for (int i = 0; i < StickerNames.Length; i++)
            {
                var slot = Shape(recent.rectTransform, $"Chương {i + 1}", new Rect(i * 97, 1, 78, 78),
                    new Color32(243, 234, 215, 255), 39, CardBorder, 2);
                Label(slot.rectTransform, "Tên ẩn", new Rect(0, 0, 78, 78), "??", 20, LockInk, heading: true);
                var icon = Place(slot.rectTransform, "Sticker", new Rect(0, -1, 79, 84)).gameObject.AddComponent<RawImage>();
                icon.texture = recent.texture;
                icon.uvRect = new Rect(i * 97f / 370, 0, 79f / 370, recent.uvRect.height);
                icon.raycastTarget = false;
                icon.gameObject.SetActive(false);
            }
        }

        private void BindChapterStickers()
        {
            var recent = LayerAt(ScreenId.Profile, "3575:7006");
            tollPrizeArt = GetGraphic<Image>(ScreenId.StickerPrize, "3342:11356").sprite;
            for (int i = 0; i < StickerLayerIds.Length; i++)
            {
                int index = i;
                var card = GetGraphic<Image>(ScreenId.Stickers, StickerLayerIds[i]);
                if (i < StickerNames.Length)
                {
                    stickerCards[i] = card;
                    lockedCaptions[i] = card.transform.Find("Nhãn khóa").gameObject;
                    recentIcons[i] = recent.Find($"Chương {i + 1}/Sticker").gameObject;
                }
                var tile = ButtonOn(card.rectTransform, $"Sticker chương {i + 1}",
                    new Rect(Vector2.zero, card.rectTransform.sizeDelta), () => ShowNotice(index), ScreenId.Stickers);
                tile.GetComponent<ControlFeedback>().UseStickerStyle();
            }
        }

        private void PaintStickerCards()
        {
            for (int i = 0; i < stickerCards.Length; i++)
            {
                bool unlocked = HasSticker(i);
                stickerCards[i].sprite = unlocked ? defaults.chapterStickerCards[i] : defaults.lockedStickerCard;
                lockedCaptions[i].SetActive(!unlocked);
            }
        }

        private void RefreshRecentStickers()
        {
            for (int i = 0; i < recentIcons.Length; i++)
                recentIcons[i].SetActive(HasSticker(i));
        }
    }
}
