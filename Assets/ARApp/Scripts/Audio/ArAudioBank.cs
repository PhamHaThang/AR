using UnityEngine;

namespace RungChuongVang
{
    /// <summary>
    /// Kho lưu trữ toàn bộ nhạc nền (BGM), hiệu ứng âm thanh (UI &amp; AR SFX)
    /// và các slot giọng đọc tiếng Việt (Voice-Over) cho ứng dụng.
    /// </summary>
    [CreateAssetMenu(menuName = "Rung Chuông Vàng/Kho Âm Thanh", fileName = "ArAudioBank")]
    public sealed class ArAudioBank : ScriptableObject
    {
        [Header("Nhạc nền (BGM)")]
        [InspectorName("Menu & Trang chủ nhẹ nhàng")] public AudioClip bgmMenuCalm;
        [InspectorName("Chờ quét AR")] public AudioClip bgmScanAmbient;
        [InspectorName("Chương 1 - Xưởng lắp ghép")] public AudioClip bgmC1Workshop;
        [InspectorName("Chương 2 - Rừng tăm tối")] public AudioClip bgmC2Mysterious;
        [InspectorName("Chương 2 - Rừng rực sáng")] public AudioClip bgmC2Sunny;
        [InspectorName("Trắc nghiệm & Giải đố")] public AudioClip bgmQuiz;

        [Header("Hiệu ứng Giao diện (UI SFX)")]
        [InspectorName("Chạm nút chung")] public AudioClip sfxButtonTap;
        [InspectorName("Nút quay lại")] public AudioClip sfxBack;
        [InspectorName("Chuyển tab điều hướng")] public AudioClip sfxTabSwitch;
        [InspectorName("Mở màn chào (Intro)")] public AudioClip sfxIntroSparkle;
        [InspectorName("Cảnh báo / Lỗi nhẹ")] public AudioClip sfxErrorShake;
        [InspectorName("Mặc trang phục mới")] public AudioClip sfxWardrobeEquip;
        [InspectorName("Mở khóa Sticker mới")] public AudioClip sfxStickerUnlock;
        [InspectorName("Chuông Vàng thắng giải lớn")] public AudioClip sfxGrandPrizeBell;
        [InspectorName("Trả lời đúng (Quiz)")] public AudioClip sfxQuizCorrect;
        [InspectorName("Trả lời chưa đúng (Quiz)")] public AudioClip sfxQuizWrong;

        [Header("Hiệu ứng Quét AR & Chương 1 (Lắp ghép)")]
        [InspectorName("Nhận diện trang sách thành công")] public AudioClip sfxScanFound;
        [InspectorName("C1 - Chạm bạn Milo")] public AudioClip sfxC1MiloTap;
        [InspectorName("C1 - Quét giấy mở trạm")] public AudioClip sfxC1PaperWhoosh;
        [InspectorName("C1 - Bật hộp đồ chơi")] public AudioClip sfxC1BoxPop;
        [InspectorName("C1 - Nhấc mảnh ghép")] public AudioClip sfxC1PieceGrab;
        [InspectorName("C1 - Vào vùng nam châm khớp")] public AudioClip sfxC1SnapZone;
        [InspectorName("C1 - Lắp khớp mảnh thành công")] public AudioClip sfxC1PieceSnap;
        [InspectorName("C1 - Gỡ mảnh ra")] public AudioClip sfxC1PieceDetach;
        [InspectorName("C1 - Hoàn thành trạm thu phí")] public AudioClip sfxC1Complete;

        [Header("Hiệu ứng Chương 2 (Lái xe & Chữ J/Số)")]
        [InspectorName("C2 - Tiếng động cơ xe (Loop)")] public AudioClip sfxC2EngineLoop;
        [InspectorName("C2 - Ăn chữ J / Số")] public AudioClip sfxC2LetterCollect;
        [InspectorName("C2 - Va chướng ngại vật")] public AudioClip sfxC2ObstacleHit;
        [InspectorName("C2 - Chạm mốc biến đổi rừng")] public AudioClip sfxC2Milestone;
        [InspectorName("C2 - Chuông Vàng về đích")] public AudioClip sfxC2WinBell;

        [Header("Giọng đọc tiếng Việt (Voice-Over - Tuỳ chọn)")]
        [InspectorName("Nhắc bé hướng camera vào sách")] public AudioClip voiceScanPrompt;
        [InspectorName("C1 - Chạm bạn Milo để bắt đầu")] public AudioClip voiceC1TapMilo;
        [InspectorName("C1 - Chạm hộp lấy mảnh ghép")] public AudioClip voiceC1TapBox;
        [InspectorName("C1 - Kéo mảnh vào vị trí phát sáng")] public AudioClip voiceC1DragPiece;
        [InspectorName("C1 - Khen bé lắp xong trạm")] public AudioClip voiceC1Complete;
        [InspectorName("C2 - Hướng dẫn vuốt lái xe")] public AudioClip voiceC2Guide;
        [InspectorName("C2 - Khen khu rừng bừng sáng")] public AudioClip voiceC2Milestone;
        [InspectorName("C2 - Khen bé Rung Chuông Vàng")] public AudioClip voiceC2Complete;
        [InspectorName("Quiz - Khen trả lời đúng")] public AudioClip voiceQuizCorrect;
        [InspectorName("Quiz - Khích lệ thử lại")] public AudioClip voiceQuizRetry;
        [InspectorName("Câu khen ngẫu nhiên")] public AudioClip[] voicePraise;
        [InspectorName("Câu khích lệ ngẫu nhiên")] public AudioClip[] voiceEncourage;

        public AudioClip GetRandomPraise()
        {
            if (voicePraise == null || voicePraise.Length == 0)
                return null;
            return voicePraise[Random.Range(0, voicePraise.Length)];
        }

        public AudioClip GetRandomEncourage()
        {
            if (voiceEncourage == null || voiceEncourage.Length == 0)
                return null;
            return voiceEncourage[Random.Range(0, voiceEncourage.Length)];
        }
    }
}
