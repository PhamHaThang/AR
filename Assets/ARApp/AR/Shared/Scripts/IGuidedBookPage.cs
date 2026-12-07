using System;

namespace RungChuongVang
{
    internal interface IGuidedBookPage
    {
        string Hint { get; }
        bool IsRewardReady { get; }
        string RewardCaption { get; }
        event Action<string> HintChanged;
        event Action<bool> RewardReadyChanged;
        void ClaimReward();
        void OnTrackingLost();
    }

    internal interface IThinkingMeterPage : IGuidedBookPage
    {
        int ThinkingLevel { get; }
        int MaxThinkingLevel { get; }
        bool ShowDragGuide { get; }
        /// <summary>delta > 0 when letter eaten (+1), delta < 0 when obstacle hit (-1), 0 on reset.</summary>
        event Action<int, int> ThinkingChanged;
        event Action<bool> DragGuideChanged;
    }
}
