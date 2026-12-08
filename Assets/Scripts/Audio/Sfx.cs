using UnityEngine;

namespace BeastHunter.Audio
{
    /// <summary>
    /// Cửa gọi âm thanh hiệu ứng: <c>Sfx.Play(SoundId.GunShot)</c>. Tắt tiếng hiệu ứng (bh_sound — nhạc nền tắt riêng bằng
    /// <see cref="Music.Muted"/>) và âm lượng tổng (bh_volume, áp vào AudioListener.volume: cả hiệu ứng lẫn nhạc) lưu PlayerPrefs.
    /// </summary>
    public static class Sfx
    {
        const string MuteKey = "bh_sound", VolumeKey = "bh_volume";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            AudioListener.pause = false;
            Apply();
        }

        /// <summary>Tắt tiếng hiệu ứng (nút loa ở menu sau này) — không ảnh hưởng nhạc nền.</summary>
        public static bool Muted
        {
            get => PlayerPrefs.GetInt(MuteKey, 1) == 0;
            set
            {
                PlayerPrefs.SetInt(MuteKey, value ? 0 : 1);
                Apply();
            }
        }

        /// <summary>Âm lượng tổng 0 → 1.</summary>
        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 1f);
            set
            {
                PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value));
                Apply();
            }
        }

        static void Apply() => AudioListener.volume = MasterVolume;

        /// <summary>Phát âm 2D.</summary>
        public static SfxHandle Play(SoundId id, float volume = 1f) =>
            SoundManager.Instance != null ? SoundManager.Instance.Play(id, volume, null, 0f) : default;

        /// <summary>Phát âm 3D ở vị trí <paramref name="position"/> (nhỏ dần theo khoảng cách tới camera).</summary>
        public static SfxHandle PlayAt(SoundId id, Vector3 position, float volume = 1f) =>
            SoundManager.Instance != null ? SoundManager.Instance.Play(id, volume, position, 0f) : default;

        /// <summary>
        /// Phát âm có mốc (SoundLibrary.Entry.syncTime) sao cho mốc rơi đúng sau <paramref name="duration"/> giây — vd. tiếng
        /// "cạch" lên đạn đúng lúc nạp xong. Clip dài hơn thì tăng tốc nhẹ (≤ maxFitPitch) rồi bỏ bớt đầu.
        /// </summary>
        public static SfxHandle PlayFitted(SoundId id, float duration, float volume = 1f) =>
            SoundManager.Instance != null ? SoundManager.Instance.Play(id, volume, null, Mathf.Max(0.01f, duration)) : default;

        /// <summary>Dừng / tiếp tục mọi tiếng (tạm dừng game).</summary>
        public static void Pause(bool paused) => AudioListener.pause = paused;
    }
}
