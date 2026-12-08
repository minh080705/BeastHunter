"""Chuẩn bị âm thanh cho game.

Âm hiệu ứng (mặc định): chuẩn hoá âm lượng (đỉnh -1 dBFS), cắt khoảng lặng đầu, mono 44.1 kHz,
ghi WAV 16-bit vào Assets/Audio/SFX/<Id>.wav (Unity tự nén khi import — xem BeastHunterAudioSetup).
Nhạc nền (--music): giữ stereo, cắt khoảng lặng đầu + cuối (lặp liền), độ to -16 LUFS, ghi OGG Vorbis
vào Assets/Audio/Music/<Id>.ogg.

Dùng:
    python Tools/prepare_sfx.py "<file gốc>" <Id> [--peak -1] [--keep-lead]
    python Tools/prepare_sfx.py "C:/Users/.../gun shot.MP3" GunShot
    python Tools/prepare_sfx.py "C:/Users/.../nhac nen 1.mp3" Music1 --music

Id phải trùng tên trong enum SoundId (Assets/Scripts/Audio/SoundId.cs). Nhiều biến thể cho 1 âm: GunShot_2, GunShot_3…
Cần ffmpeg: lấy từ package imageio_ffmpeg (pip install imageio-ffmpeg) hoặc ffmpeg trên PATH.
Sau đó mở Unity: menu Beast Hunter > Setup Audio (gắn file vào Resources/SoundLibrary.asset).
"""
import argparse
import os
import re
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SFX_DIR = os.path.join(ROOT, "Assets", "Audio", "SFX")
MUSIC_DIR = os.path.join(ROOT, "Assets", "Audio", "Music")


def ffmpeg_exe():
    try:
        import imageio_ffmpeg
        return imageio_ffmpeg.get_ffmpeg_exe()
    except ImportError:
        exe = shutil.which("ffmpeg")
        if not exe:
            sys.exit("Không tìm thấy ffmpeg: pip install imageio-ffmpeg")
        return exe


def analyze(ff, path, af):
    r = subprocess.run([ff, "-hide_banner", "-i", path, "-af", af, "-f", "null", "-"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    return r.stderr


def max_volume(ff, path, filters=""):
    err = analyze(ff, path, (filters + "," if filters else "") + "volumedetect")
    m = re.search(r"max_volume:\s*(-?[\d.]+) dB", err)
    if not m:
        sys.exit("Không đọc được âm lượng:\n" + err[-800:])
    return float(m.group(1))


def loudness(ff, path):
    err = analyze(ff, path, "ebur128")
    m = re.findall(r"I:\s*(-?[\d.]+) LUFS", err)
    if not m:
        sys.exit("Không đọc được độ to:\n" + err[-800:])
    return float(m[-1])


def duration(ff, path):
    err = subprocess.run([ff, "-hide_banner", "-i", path], capture_output=True, text=True, errors="replace").stderr
    d = re.search(r"Duration: ([\d:.]+)", err)
    return d.group(1) if d else "?"


# cắt khoảng lặng đầu (sau khi đã chỉnh âm lượng) → bấm là nghe ngay
TRIM_LEAD = "silenceremove=start_periods=1:start_threshold=-50dB:start_silence=0.01"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("id")
    ap.add_argument("--peak", type=float, default=-1.0, help="âm hiệu ứng: đỉnh sau chuẩn hoá (dBFS)")
    ap.add_argument("--keep-lead", action="store_true", help="không cắt khoảng lặng đầu")
    ap.add_argument("--music", action="store_true", help="nhạc nền: stereo, cắt lặng đầu + cuối, -16 LUFS, OGG")
    ap.add_argument("--lufs", type=float, default=-16.0, help="nhạc nền: độ to đích")
    a = ap.parse_args()
    ff = ffmpeg_exe()
    if a.music:
        os.makedirs(MUSIC_DIR, exist_ok=True)
        gain = a.lufs - loudness(ff, a.src)
        # cắt lặng cuối = đảo ngược, cắt lặng đầu, đảo lại (bài có đoạn lặng cuối thì vòng lặp bị khựng)
        filters = [f"volume={gain:.2f}dB", TRIM_LEAD, "areverse", TRIM_LEAD, "areverse"]
        out = os.path.join(MUSIC_DIR, a.id + ".ogg")
        subprocess.run([ff, "-v", "error", "-y", "-i", a.src, "-ar", "44100", "-af", ",".join(filters),
                        "-c:a", "libvorbis", "-q:a", "5", out], check=True)
    else:
        os.makedirs(SFX_DIR, exist_ok=True)
        gain = a.peak - max_volume(ff, a.src, "aformat=channel_layouts=mono")
        filters = [f"volume={gain:.2f}dB"]
        if not a.keep_lead:
            filters.append(TRIM_LEAD)
        out = os.path.join(SFX_DIR, a.id + ".wav")
        subprocess.run([ff, "-v", "error", "-y", "-i", a.src, "-ac", "1", "-ar", "44100", "-af", ",".join(filters),
                        "-c:a", "pcm_s16le", out], check=True)
    print(f"{a.id}: {gain:+.1f} dB -> {os.path.relpath(out, ROOT)} ({duration(ff, out)})")


if __name__ == "__main__":
    main()
