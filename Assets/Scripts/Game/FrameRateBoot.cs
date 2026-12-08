using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Đặt khung hình mục tiêu 120 fps cho mọi scene, cả Editor lẫn bản build (Android): tắt VSync của Quality Settings
    /// (Medium / High… đang bật VSync = khoá theo tần số màn hình, trong Editor thường 60) rồi đặt
    /// <see cref="Application.targetFrameRate"/>. Android: Unity (Optimized Frame Pacing) tự chọn tần số quét gần nhất mà
    /// màn hình hỗ trợ — máy 120 Hz chạy 120, máy 90 Hz chạy 90, máy 60 Hz vẫn 60. Kiểm tra tự động (captureFramerate) không
    /// bị ảnh hưởng: thời gian game vẫn tiến theo bước cố định.
    /// </summary>
    public static class FrameRateBoot
    {
        public const int Target = 120;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Target;
        }
    }
}
