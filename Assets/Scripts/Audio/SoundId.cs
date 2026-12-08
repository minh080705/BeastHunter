namespace BeastHunter.Audio
{
    /// <summary>
    /// Mọi âm thanh của game. Thêm âm mới: thêm tên ở đây (số mới, KHÔNG đổi số cũ — asset lưu theo số), đặt file
    /// Assets/Audio/SFX/&lt;Tên&gt;.wav (Tools/prepare_sfx.py chuẩn hoá giúp; nhiều biến thể: &lt;Tên&gt;_2, &lt;Tên&gt;_3…),
    /// chạy menu Beast Hunter ▸ Setup Audio, rồi gọi <see cref="Sfx.Play"/> ở chỗ cần.
    /// </summary>
    public enum SoundId
    {
        None = 0,
        GunShot = 1,
        BowShot = 2,
        ScopeZoomIn = 3,
        Reload = 4,
        AnimalHit = 5,

        // Nhạc nền (Assets/Audio/Music, phát bằng Music.Play — lặp, chồng mờ đầu / cuối)
        Music1 = 100,
    }
}
