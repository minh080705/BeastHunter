using System;
using UnityEngine;

namespace BeastHunter.Audio
{
    /// <summary>
    /// Bảng âm thanh: mỗi <see cref="SoundId"/> một (hoặc vài biến thể) clip + âm lượng, độ cao ngẫu nhiên, khoảng cách tối thiểu
    /// giữa 2 lần phát. Nằm ở Resources/SoundLibrary.asset — menu Beast Hunter ▸ Setup Audio tạo / cập nhật danh sách clip (giữ
    /// nguyên số đã chỉnh tay trong Inspector).
    /// </summary>
    [CreateAssetMenu(menuName = "Beast Hunter/Sound Library", fileName = "SoundLibrary")]
    public class SoundLibrary : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public SoundId id;
            [Tooltip("Nhiều clip = biến thể, mỗi lần phát bốc ngẫu nhiên 1 cái (không lặp lại cái vừa phát).")]
            public AudioClip[] clips = new AudioClip[0];
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("Độ cao (pitch) ngẫu nhiên trong khoảng này — bắn liên tục nghe đỡ đều đều.")]
            public Vector2 pitch = Vector2.one;
            [Tooltip("Không phát lại âm này trong chừng này giây (gọi dồn trong 1 frame chỉ nghe 1 lần).")]
            public float minInterval = 0.03f;
            [Tooltip("Âm canh theo mốc (vd. nạp đạn: tiếng \"cạch\" lên đạn ở giây này của clip). Sfx.PlayFitted(id, thời gian) cho " +
                     "mốc này rơi đúng lúc xong việc: tăng tốc tối đa maxFitPitch, còn thiếu thì bỏ bớt đầu clip. < 0 = không canh.")]
            public float syncTime = -1f;
            public float maxFitPitch = 1.15f;
        }

        public Entry[] entries = new Entry[0];

        static SoundLibrary cached;
        public static SoundLibrary Instance => cached != null ? cached : cached = Resources.Load<SoundLibrary>("SoundLibrary");

        public Entry Find(SoundId id)
        {
            if (entries == null) return null;
            foreach (var e in entries)
                if (e != null && e.id == id) return e;
            return null;
        }
    }
}
