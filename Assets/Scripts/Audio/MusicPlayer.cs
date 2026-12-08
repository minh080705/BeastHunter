using UnityEngine;

namespace BeastHunter.Audio
{
    /// <summary>
    /// Nhạc nền: 2 AudioSource, lặp bằng cách chồng mờ (bài có đoạn vào nhỏ dần + đoạn kết tắt dần → lặp thẳng thì có khoảng lặng
    /// ~10 s): còn <see cref="crossfade"/> giây là bắt đầu vòng mới, vòng cũ nhỏ dần. Đổi bài cũng chồng mờ. Tự tạo lần đầu dùng
    /// (DontDestroyOnLoad — tải lại scene / qua màn nhạc chạy tiếp, không phát lại từ đầu). Tạm dừng game vẫn nghe nhạc
    /// (ignoreListenerPause). Gọi qua <see cref="Music"/>.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        [Tooltip("Giây chồng mờ giữa 2 vòng lặp / 2 bài.")]
        public float crossfade = 6f;

        static MusicPlayer instance;
        static bool quitting;

        readonly AudioSource[] src = new AudioSource[2];
        int cur;
        SoundId playing = SoundId.None;
        float entryVolume = 1f;
        float fade, fadeTarget, fadeSpeed = 1f;   // mức mở chung (bật / tắt nhạc dần)
        float cross = -1f;                         // tiến độ chồng mờ 0 → 1 (−1 = không chồng)
        float crossTime = 6f;

        public static MusicPlayer Instance
        {
            get
            {
                if (instance == null && !quitting && Application.isPlaying)
                {
                    var go = new GameObject("MusicPlayer");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<MusicPlayer>();
                }
                return instance;
            }
        }

        public SoundId Playing => playing;

        void Awake()
        {
            for (int i = 0; i < 2; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.loop = false;   // tự lặp bằng chồng mờ
                s.spatialBlend = 0f;
                s.ignoreListenerPause = true;
                s.priority = 0;
                src[i] = s;
            }
        }

        void OnApplicationQuit() => quitting = true;

        /// <summary>Phát bài <paramref name="id"/> (đang phát rồi thì thôi), hiện dần trong <paramref name="fadeIn"/> giây.</summary>
        public void Play(SoundId id, float fadeIn)
        {
            fadeTarget = 1f;
            fadeSpeed = 1f / Mathf.Max(fadeIn, 0.01f);
            if (id == playing && src[cur].isPlaying) return;
            var lib = SoundLibrary.Instance;
            var e = lib != null ? lib.Find(id) : null;
            if (e == null || e.clips == null || e.clips.Length == 0 || e.clips[0] == null) return;
            entryVolume = e.volume;
            bool wasPlaying = src[cur].isPlaying;
            playing = id;
            if (wasPlaying)   // đổi bài: chồng mờ sang bài mới
            {
                StartNext(e.clips[0], Mathf.Max(fadeIn, 0.5f));
                return;
            }
            fade = 0f;
            src[cur].clip = e.clips[0];
            src[cur].time = 0f;
            src[cur].Play();
        }

        /// <summary>Tắt nhạc dần trong <paramref name="fadeOut"/> giây.</summary>
        public void Stop(float fadeOut)
        {
            fadeTarget = 0f;
            fadeSpeed = 1f / Mathf.Max(fadeOut, 0.01f);
        }

        void StartNext(AudioClip clip, float time)
        {
            if (cross >= 0f) src[1 - cur].Stop();   // đang chồng dở: bỏ vòng cũ nhất
            cur = 1 - cur;
            src[cur].clip = clip;
            src[cur].time = 0f;
            src[cur].Play();
            cross = 0f;
            crossTime = time;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            fade = Mathf.MoveTowards(fade, fadeTarget, dt * fadeSpeed);
            if (fade <= 0f && fadeTarget <= 0f)
            {
                foreach (var s in src) s.Stop();
                playing = SoundId.None;
                cross = -1f;
                return;
            }
            var a = src[cur];
            // gần hết bài: bắt đầu vòng mới, vòng cũ nhỏ dần
            if (cross < 0f && a.isPlaying && a.clip != null && a.clip.length - a.time <= crossfade)
                StartNext(a.clip, Mathf.Min(crossfade, a.clip.length * 0.5f));
            float vol = entryVolume * Music.Volume * fade;
            if (cross >= 0f)
            {
                cross = Mathf.Min(1f, cross + dt / Mathf.Max(crossTime, 0.01f));
                src[cur].volume = vol * Mathf.Sqrt(cross);              // equal-power: không hụt giữa chừng
                src[1 - cur].volume = vol * Mathf.Sqrt(1f - cross);
                if (cross >= 1f)
                {
                    src[1 - cur].Stop();
                    cross = -1f;
                }
            }
            else
            {
                src[cur].volume = vol;
                if (!a.isPlaying && a.clip != null && fadeTarget > 0f) { a.time = 0f; a.Play(); }   // dự phòng (app bị treo lâu)
            }
        }
    }

    /// <summary>Cửa gọi nhạc nền: <c>Music.Play(SoundId.Music1)</c>. Bật / tắt + âm lượng nhạc riêng với tiếng hiệu ứng
    /// (PlayerPrefs bh_music, bh_music_volume).</summary>
    public static class Music
    {
        const string MuteKey = "bh_music", VolumeKey = "bh_music_volume";

        public static bool Muted
        {
            get => PlayerPrefs.GetInt(MuteKey, 1) == 0;
            set => PlayerPrefs.SetInt(MuteKey, value ? 0 : 1);
        }

        /// <summary>Âm lượng nhạc 0 → 1 (đã tính tắt nhạc).</summary>
        public static float Volume => Muted ? 0f : PlayerPrefs.GetFloat(VolumeKey, 1f);

        public static void SetVolume(float v) => PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(v));

        public static void Play(SoundId id, float fadeIn = 1.5f)
        {
            if (MusicPlayer.Instance != null) MusicPlayer.Instance.Play(id, fadeIn);
        }

        public static void Stop(float fadeOut = 1f)
        {
            if (MusicPlayer.Instance != null) MusicPlayer.Instance.Stop(fadeOut);
        }
    }
}
