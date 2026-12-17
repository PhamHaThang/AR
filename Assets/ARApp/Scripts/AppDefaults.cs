using System;
using UnityEngine;

namespace RungChuongVang
{
    public sealed class AppDefaults : ScriptableObject
    {
        public enum Animal { Sóc, ThỏHồng, Mèo, Chó, GấuNâu, GấuTrúc }
        public enum Shirt { KhôngMặc, Xanh, Hồng, NgôiSao, TráiTim }
        [Flags] public enum Shirts { Xanh = 2, Hồng = 4, NgôiSao = 8, TráiTim = 16 }
        [Flags] public enum Mail { Thư1 = 1, Thư2 = 2, Thư3 = 4, Thư4 = 8 }

        [Header("Tài khoản mẫu")]
        [InspectorName("Số điện thoại")] public string demoPhone = "0912345678";
        [InspectorName("Tên hiển thị")] public string demoName = "Bảo Ngọc";
        [InspectorName("Tuổi"), Range(3, 17)] public int demoAge = 7;
        [InspectorName("Nhân vật")] public Animal demoAvatar = Animal.ThỏHồng;
        [SerializeField, HideInInspector] internal string demoSalt = "GrjUneEY7VEQt4pRwcl0NA==";
        [SerializeField, HideInInspector] internal string demoVerifier = "bTDT5IudtxTJCRwStdhgxTKUxPQ2c2mEQ4xocF/wJkA=";

        [Header("Hồ sơ mới")]
        [InspectorName("Tuổi gợi ý"), Range(3, 17)] public int startingAge = 6;
        [InspectorName("Nhân vật gợi ý")] public Animal startingAvatar;
        [InspectorName("Xu ban đầu"), Min(0)] public int startingCoins = 10;

        [InspectorName("Áo đang mặc")] public Shirt startingShirt;
        [InspectorName("Áo đã sở hữu")] public Shirts startingShirts = Shirts.Xanh;
        [InspectorName("Thư đã đọc")] public Mail readMail = Mail.Thư3 | Mail.Thư4;
        internal int OwnedMask => 1 | (int)startingShirts | (1 << (int)startingShirt);

        [Header("Giá áo và phần thưởng (xu)")]
        [InspectorName("Áo xanh"), Min(0)] public int bluePrice;
        [InspectorName("Áo hồng"), Min(0)] public int pinkPrice = 10;
        [InspectorName("Áo ngôi sao"), Min(0)] public int starPrice = 15;
        [InspectorName("Áo trái tim"), Min(0)] public int heartPrice = 15;
        [InspectorName("Thưởng bài kiểm tra lần đầu"), Min(0)] public int quizReward = 10;

        internal int Price(int index) => (Shirt)index switch
        {
            Shirt.KhôngMặc => 0, Shirt.Xanh => bluePrice, Shirt.Hồng => pinkPrice,
            Shirt.NgôiSao => starPrice, Shirt.TráiTim => heartPrice,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        [Header("Cài đặt khi dùng lần đầu")]
        [InspectorName("Nhạc nền"), Range(0, 1)] public float music = .7f;
        [InspectorName("Âm thanh AR"), Range(0, 1)] public float arVolume = .6f;
        [InspectorName("Hiệu ứng âm thanh"), Range(0, 1)] public float effects = .5f;
        [InspectorName("Cỡ chữ"), Range(0, 1)] public float textSize = .5f;
        [InspectorName("Rung")] public bool vibration = true;
        [InspectorName("Phản hồi chạm")] public bool touchFeedback = true;

        [Header("Bộ sưu tập theo chương")]
        public Sprite lockedStickerCard;
        public Sprite[] chapterStickerCards;

        [Header("Quét ảnh AR")]
        [InspectorName("Bộ quét bốn chương")] public BookPageScanner bookScanner;
        [InspectorName("Chương xem thử trong Editor")] public BookPageScanner.Chapter previewChapter;
        [InspectorName("Nhiệm vụ C1 trong không gian AR")] public bool c1SpatialHud = true;

        [Header("Giao diện tiến trình Chương 2")]
        [InspectorName("Bảng điểm trong không gian AR")] public bool c2SpatialHud = true;
        public Sprite c2ProgressCarIcon;
        public Sprite c2ProgressGoalStar;
        public Sprite c2ProgressMilestoneGem;
        public Sprite c2DragHandIcon;
        public Texture2D c2SwipeHandFrames;
        public Sprite c2SwipeArrowIcon;

        [Header("Âm thanh & Giọng đọc")]
        [InspectorName("Kho âm thanh (BGM / SFX / Voice)")] public ArAudioBank audioBank;

#if UNITY_EDITOR
        public bool HasValidDemoPhone => ArApp.NormalizePhone(demoPhone) != null;

        public void SetDemoPassword(string password)
        {
            if (password == null || password.Length < 6 || password.Length > 64)
                throw new ArgumentException("Mật khẩu cần từ 6 đến 64 ký tự.");
            string salt = ArApp.NewSalt();
            demoVerifier = Convert.ToBase64String(ArApp.HashPassword(password, salt));
            demoSalt = salt;
        }
#endif
    }
}
