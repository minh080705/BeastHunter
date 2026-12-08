using System.Collections.Generic;
using UnityEngine;

namespace BeastHunter.Audio
{
    /// <summary>
    /// Phát âm thanh: tự tạo lần đầu dùng (DontDestroyOnLoad — chuyển màn / tải lại scene tiếng vẫn ngân hết), giữ một bể
    /// AudioSource dùng lại (không Instantiate mỗi tiếng). Gọi qua <see cref="Sfx"/>, không gọi thẳng.
    /// Âm 2D mặc định (game màn dọc, camera luôn sau lưng thợ săn); <see cref="Sfx.PlayAt"/> cho âm 3D (tiếng thú… sau này).
    /// Thời gian dùng unscaledTime: slow-motion / tạm dừng không làm hỏng khoảng cách giữa 2 lần phát.
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        const int PoolSize = 16;
        static SoundManager instance;
        static bool quitting;

        AudioSource[] pool;
        int[] serial;
        int next, counter;
        readonly Dictionary<SoundId, float> lastPlayed = new Dictionary<SoundId, float>();
        readonly Dictionary<SoundId, int> lastClip = new Dictionary<SoundId, int>();

        public static SoundManager Instance
        {
            get
            {
                if (instance == null && !quitting && Application.isPlaying)
                {
                    var go = new GameObject("SoundManager");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<SoundManager>();
                }
                return instance;
            }
        }

        void Awake()
        {
            pool = new AudioSource[PoolSize];
            serial = new int[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                pool[i] = s;
            }
        }

        void OnApplicationQuit() => quitting = true;

        /// <summary>Phát <paramref name="id"/>; null khi không có clip / đang tắt tiếng / vừa phát (minInterval).</summary>
        public SfxHandle Play(SoundId id, float volume, Vector3? at, float fitDuration)
        {
            var lib = SoundLibrary.Instance;
            var e = lib != null ? lib.Find(id) : null;
            if (e == null || e.clips == null || e.clips.Length == 0 || Sfx.Muted) return default;
            float now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(id, out float t) && now - t < e.minInterval) return default;
            var clip = PickClip(id, e.clips);
            if (clip == null) return default;
            lastPlayed[id] = now;

            int i = FreeSource();
            var s = pool[i];
            s.Stop();
            s.clip = clip;
            s.volume = Mathf.Clamp01(e.volume * volume);
            s.time = 0f;
            float pitch = Random.Range(e.pitch.x, Mathf.Max(e.pitch.x, e.pitch.y));
            if (fitDuration > 0f && e.syncTime > 0f)   // canh mốc syncTime của clip rơi đúng sau fitDuration giây
            {
                pitch = Mathf.Clamp(e.syncTime / fitDuration, 1f, Mathf.Max(1f, e.maxFitPitch));
                float start = Mathf.Max(0f, e.syncTime - fitDuration * pitch);
                s.time = Mathf.Min(start, Mathf.Max(0f, clip.length - 0.01f));
            }
            s.pitch = pitch;
            if (at.HasValue)
            {
                s.transform.position = at.Value;   // (bể dùng chung 1 GameObject: âm 3D sau này nên có bể riêng nếu cần nhiều vị trí)
                s.spatialBlend = 1f;
            }
            else s.spatialBlend = 0f;
            s.Play();
            serial[i] = ++counter;
            return new SfxHandle(s, counter);
        }

        AudioClip PickClip(SoundId id, AudioClip[] clips)
        {
            int n = clips.Length, k = Random.Range(0, n);
            if (n > 1 && lastClip.TryGetValue(id, out int prev) && k == prev) k = (k + 1) % n;   // không lặp lại biến thể vừa phát
            lastClip[id] = k;
            return clips[k];
        }

        /// <summary>AudioSource rảnh; hết thì lấy cái phát lâu nhất (vòng tròn).</summary>
        int FreeSource()
        {
            for (int j = 0; j < PoolSize; j++)
            {
                int i = (next + j) % PoolSize;
                if (!pool[i].isPlaying) { next = (i + 1) % PoolSize; return i; }
            }
            int r = next;
            next = (next + 1) % PoolSize;
            return r;
        }

        /// <summary>Handle còn trỏ đúng lần phát đó (AudioSource chưa bị lấy cho tiếng khác).</summary>
        public bool Owns(SfxHandle h)
        {
            if (h.source == null) return false;
            int i = System.Array.IndexOf(pool, h.source);
            return i >= 0 && serial[i] == h.serial;
        }
    }

    /// <summary>Một lần phát (để dừng sớm, vd. tiếng nạp đạn khi hết ván). Mặc định = không phát gì.</summary>
    public readonly struct SfxHandle
    {
        public readonly AudioSource source;
        public readonly int serial;

        public SfxHandle(AudioSource source, int serial)
        {
            this.source = source;
            this.serial = serial;
        }

        public bool IsPlaying => SoundManager.Instance != null && SoundManager.Instance.Owns(this) && source.isPlaying;

        public void Stop()
        {
            if (SoundManager.Instance != null && SoundManager.Instance.Owns(this)) source.Stop();
        }
    }
}
