using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BeastHunter.Audio;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Âm thanh:
///  - Menu Beast Hunter ▸ Setup Audio: tạo / cập nhật Assets/Resources/SoundLibrary.asset — mỗi SoundId lấy các file
///    Assets/Audio/SFX/&lt;Tên&gt;.(wav|mp3|ogg) và biến thể &lt;Tên&gt;_2, _3… Mục mới lấy số mặc định trong <see cref="Defaults"/>;
///    mục đã có chỉ cập nhật danh sách clip (âm lượng / pitch chỉnh tay trong Inspector được giữ).
///  - Import setting cho mobile (AudioPostprocessor bên dưới): mono, Decompress On Load (âm ngắn, không giật khi phát),
///    Vorbis chất lượng 70%, nạp sẵn.
/// Thêm âm: Tools/prepare_sfx.py "&lt;file&gt;" &lt;Tên&gt; → thêm tên vào enum SoundId → Setup Audio → Sfx.Play(SoundId.&lt;Tên&gt;).
/// </summary>
public static class BeastHunterAudioSetup
{
    public const string SfxDir = "Assets/Audio/SFX";
    public const string MusicDir = "Assets/Audio/Music";
    const string LibraryPath = "Assets/Resources/SoundLibrary.asset";

    /// <summary>Số mặc định cho mục mới (âm lượng, pitch ngẫu nhiên, khoảng tối thiểu giữa 2 lần, mốc canh thời gian).</summary>
    static readonly Dictionary<SoundId, (float volume, Vector2 pitch, float minInterval, float syncTime)> Defaults =
        new Dictionary<SoundId, (float, Vector2, float, float)>
        {
            { SoundId.GunShot, (0.9f, new Vector2(0.96f, 1.04f), 0.05f, -1f) },
            { SoundId.BowShot, (1f, new Vector2(0.95f, 1.05f), 0.05f, -1f) },
            { SoundId.ScopeZoomIn, (0.6f, Vector2.one, 0.15f, -1f) },
            // Reload.wav: tiếng "cạch" lên đạn ở ~2.08 s → canh rơi đúng lúc nạp xong (súng nạp 1.6 s: nhanh 1.15×, bỏ 0.24 s đầu)
            { SoundId.Reload, (0.8f, Vector2.one, 0.2f, 2.08f) },
            { SoundId.AnimalHit, (0.85f, new Vector2(0.93f, 1.07f), 0.05f, -1f) },
            { SoundId.Music1, (0.45f, Vector2.one, 0f, -1f) },   // nhạc nền: nhỏ hơn tiếng hiệu ứng
        };

    [MenuItem("Beast Hunter/Setup Audio", priority = 40)]
    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        AssetDatabase.Refresh();
        var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
        if (lib == null)
        {
            lib = ScriptableObject.CreateInstance<SoundLibrary>();
            AssetDatabase.CreateAsset(lib, LibraryPath);
        }
        var files = new[] { SfxDir, MusicDir }.Where(Directory.Exists)
            .SelectMany(Directory.GetFiles).Where(f => Regex.IsMatch(f, @"\.(wav|mp3|ogg|aif|aiff)$", RegexOptions.IgnoreCase))
            .Select(f => f.Replace('\\', '/')).OrderBy(f => f).ToArray();
        var entries = (lib.entries ?? new SoundLibrary.Entry[0]).Where(e => e != null).ToList();
        var log = new List<string>();
        foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
        {
            if (id == SoundId.None) continue;
            var name = id.ToString();
            var clips = files.Where(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f), $"^{name}(_\\d+)?$"))
                             .Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(c => c != null).ToArray();
            var e = entries.FirstOrDefault(x => x.id == id);
            if (e == null)
            {
                e = new SoundLibrary.Entry { id = id };
                if (Defaults.TryGetValue(id, out var d))
                {
                    e.volume = d.volume;
                    e.pitch = d.pitch;
                    e.minInterval = d.minInterval;
                    e.syncTime = d.syncTime;
                }
                entries.Add(e);
            }
            e.clips = clips;
            log.Add(clips.Length > 0 ? $"{name} ×{clips.Length} ({clips.Sum(c => c.length):F2} s)" : $"{name}: THIẾU FILE");
        }
        lib.entries = entries.OrderBy(x => (int)x.id).ToArray();
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Audio] SoundLibrary: {string.Join(" · ", log)}");
    }
}

/// <summary>Import setting cho âm trong Assets/Audio (mobile). Hiệu ứng: mono, giải nén lúc nạp, Vorbis 70%.
/// Nhạc nền (Assets/Audio/Music): stereo, phát dạng stream (không chiếm RAM cả bài), Vorbis 50%.</summary>
public class BeastHunterAudioPostprocessor : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/Audio/")) return;
        var imp = (AudioImporter)assetImporter;
        if (assetPath.StartsWith(BeastHunterAudioSetup.MusicDir + "/"))
        {
            imp.forceToMono = false;
            imp.loadInBackground = true;
            var m = imp.defaultSampleSettings;
            m.loadType = AudioClipLoadType.Streaming;
            m.compressionFormat = AudioCompressionFormat.Vorbis;
            m.quality = 0.5f;
            m.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            m.preloadAudioData = false;
            imp.defaultSampleSettings = m;
            return;
        }
        imp.forceToMono = true;
        imp.loadInBackground = false;
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = 0.7f;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        s.preloadAudioData = true;
        imp.defaultSampleSettings = s;
    }
}
