"""Ghép ảnh từ MotionRecorder thành GIF + biểu đồ quãng đường tay mỗi frame + dải ảnh quanh từng lần đổi vũ khí.

    python Tools/make_motion_gif.py Screenshots/motion_before [Screenshots/motion_after]

Đầu ra (trong thư mục motion_*): motion.gif, speed.png, strips.png; in ra các frame bị "giật"
(quãng đường tay mỗi frame đổi hơn POP_CM so với frame trước = vận tốc nhảy bậc).
Với 2 thư mục: thêm compare.gif (trên: thứ nhất, dưới: thứ hai) ở thư mục thứ hai.
"""
import csv
import glob
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFont

POP_CM = 6.0      # vận tốc tay đổi > 6 cm/frame chỉ trong 1 frame (≈ 54 m/s²) = giật thấy rõ
SCALE = 0.75
FPS = 30


def font(size):
    for f in ("arial.ttf", "segoeui.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


def load_rows(d):
    with open(os.path.join(d, "motion.csv"), newline="") as fh:
        rows = list(csv.DictReader(fh))
    for r in rows:
        for k in list(r):
            if k not in ("action",):
                r[k] = float(r[k])
    return rows


def step_cm(rows, key):
    out = [0.0]
    for a, b in zip(rows, rows[1:]):
        pa = (a[key + "x"], a[key + "y"], a[key + "z"])
        pb = (b[key + "x"], b[key + "y"], b[key + "z"])
        if key == "n" and (pa == (0, 0, 0) or pb == (0, 0, 0)):
            out.append(0.0)   # không cầm cung
            continue
        out.append(math.dist(pa, pb) * 100)
    return out


def events(rows):
    ev, prev = [], None
    for r in rows:
        if r["action"] != prev:
            if prev is not None:
                ev.append((int(r["frame"]), r["action"]))
            prev = r["action"]
    return ev


def cameras(d):
    """Tên các camera (tiền tố ảnh *_0000.png); camera game ("Game") đứng đầu nếu có."""
    cams = sorted({os.path.basename(p).rsplit("_", 1)[0] for p in glob.glob(os.path.join(d, "*_0000.png"))})
    return sorted(cams, key=lambda c: c != "Game")


def frame_image(d, i, label, action, f_big, f_small):
    imgs = [Image.open(os.path.join(d, f"{c}_{i:04d}.png")).convert("RGB") for c in cameras(d)]
    h = max(im.height for im in imgs)   # camera khác cỡ (game dọc + camera bám thú ngang): ghép theo chiều cao lớn nhất
    canvas = Image.new("RGB", (sum(im.width for im in imgs), h), (20, 20, 20))
    x = 0
    for im in imgs:
        canvas.paste(im, (x, (h - im.height) // 2))
        x += im.width
    canvas = canvas.resize((int(canvas.width * SCALE), int(canvas.height * SCALE)), Image.LANCZOS)
    dr = ImageDraw.Draw(canvas)
    txt = f"{label}   t={i / FPS:4.2f}s   frame {i:3d}   {action}"
    dr.rectangle((0, 0, canvas.width, 30), fill=(20, 20, 20))
    dr.text((10, 5), txt, fill=(255, 255, 255), font=f_big)
    return canvas


def build(d):
    label = os.path.basename(os.path.normpath(d)).replace("motion_", "")
    rows = load_rows(d)
    n = len(rows)
    f_big, f_small = font(18), font(13)
    frames = [frame_image(d, i, label, rows[i]["action"], f_big, f_small) for i in range(n)]
    gif = os.path.join(d, "motion.gif")
    pal = [f.quantize(colors=128, method=Image.Quantize.MEDIANCUT) for f in frames]
    pal[0].save(gif, save_all=True, append_images=pal[1:], duration=int(1000 / FPS), loop=0, optimize=True)

    # ---- phân tích
    hunt = "err" in rows[0]
    series = {"Tay trai": step_cm(rows, "l"), "Tay phai": step_cm(rows, "r"),
              ("Diem ban" if hunt else "Day cung"): step_cm(rows, "n")}
    ev = events(rows)
    # Giật = vận tốc đổi đột ngột: |Δ(cm/frame)| giữa hai frame liền nhau > POP_CM.
    # (Chuyển động nhanh nhưng có ease-in/out thì tăng tốc dần, không vượt ngưỡng.)
    pops = []
    for name, s in series.items():
        for i in range(1, n):
            if abs(s[i] - s[i - 1]) > POP_CM:
                pops.append((i, name, s[i], s[i - 1]))
    print(f"== {label}: {n} frame, sự kiện: {ev}")
    for name, s in series.items():
        print(f"   {name}: max {max(s):5.1f} cm/frame tại frame {s.index(max(s))}")
    if pops:
        print("   Frame giật (frame, bộ phận, cm/frame, frame trước):")
        for p in pops:
            print(f"     {p[0]:3d}  {p[1]:9s} {p[2]:5.1f}  (trước {p[3]:4.1f})")
    else:
        print("   Không có frame giật.")
    if hunt:
        # bỏ 5 frame đầu (vũ khí vừa cầm, hướng nghỉ chưa đo)
        # lúc chưa ngắm vũ khí cố ý chĩa lệch (aimw < 1) → chỉ tính frame đã ngắm hẳn
        errs = [(int(r["frame"]), r["err"], r["action"]) for r in rows[5:] if r.get("aimw", 1.0) > 0.98]
        if not errs:
            errs = [(0, 0.0, "-")]
        worst = max(errs, key=lambda e: e[1])
        aim_errs = [e[1] for e in errs if e[2].startswith(("aim", "fire"))] or [0.0]
        print(f"   Lệch nòng so với tâm ngắm: max {worst[1]:.2f}° (frame {worst[0]}, {worst[2]}), "
              f"lúc ngắm/bắn max {max(aim_errs):.2f}°, TB {sum(aim_errs) / len(aim_errs):.2f}°")
        print(f"   Yaw {min(r['yaw'] for r in rows):.0f}..{max(r['yaw'] for r in rows):.0f}°, "
              f"pitch {min(r['pitch'] for r in rows):.0f}..{max(r['pitch'] for r in rows):.0f}°, "
              f"FOV {min(r['fov'] for r in rows):.0f}..{max(r['fov'] for r in rows):.0f}, hạ {int(rows[-1]['kills'])} thú")

    # ---- biểu đồ
    W, H, pad = 1100, 380, 50
    img = Image.new("RGB", (W, H), "white")
    dr = ImageDraw.Draw(img)
    ymax = max(10.0, max(max(s) for s in series.values()) * 1.1)
    def X(i): return pad + (W - 2 * pad) * i / (n - 1)
    def Y(v): return H - pad - (H - 2 * pad) * v / ymax
    for e, name in ev:
        dr.line((X(e), pad, X(e), H - pad), fill=(200, 200, 200))
        dr.text((X(e) + 3, pad - 18), name, fill=(90, 90, 90), font=f_small)
    colors = {"Tay trai": (40, 110, 200), "Tay phai": (220, 120, 30), "Day cung": (60, 160, 80), "Diem ban": (60, 160, 80)}
    for k, (name, s) in enumerate(series.items()):
        dr.line([(X(i), Y(v)) for i, v in enumerate(s)], fill=colors[name], width=2)
        dr.text((pad + 10 + k * 110, H - pad + 18), name, fill=colors[name], font=f_small)
    dr.line((pad, H - pad, W - pad, H - pad), fill="black")
    dr.line((pad, pad, pad, H - pad), fill="black")
    for v in range(0, int(ymax) + 1, max(1, int(ymax // 6))):
        dr.text((8, Y(v) - 7), f"{v}", fill="black", font=f_small)
    dr.text((pad, 8), f"{label}: quang duong tay di trong 1 frame (cm, 30 fps) - dinh nhon = giat", fill="black", font=f_big)
    img.save(os.path.join(d, "speed.png"))

    # ---- dải ảnh quanh mỗi sự kiện (camera đầu tiên)
    cam = os.path.join(d, cameras(d)[0])
    span = list(range(-1, 9))
    w0, h0 = Image.open(f"{cam}_0000.png").size
    th = 144 if w0 >= h0 else 200
    tw = int(th * w0 / h0)
    strip = Image.new("RGB", (tw * len(span), (th + 18) * len(ev)), "white")
    ds = ImageDraw.Draw(strip)
    for r, (e, name) in enumerate(ev):
        for c, off in enumerate(span):
            i = min(max(e + off, 0), n - 1)
            im = Image.open(f"{cam}_{i:04d}.png").convert("RGB").resize((tw, th), Image.LANCZOS)
            strip.paste(im, (c * tw, r * (th + 18) + 18))
            ds.text((c * tw + 4, r * (th + 18) + 2), f"{name} {off:+d}", fill="black", font=f_small)
    strip.save(os.path.join(d, "strips.png"))
    return frames


def main():
    dirs = sys.argv[1:]
    all_frames = [build(d) for d in dirs]
    if len(all_frames) == 2:
        a, b = all_frames
        out = []
        for fa, fb in zip(a, b):
            c = Image.new("RGB", (fa.width, fa.height + fb.height))
            c.paste(fa, (0, 0))
            c.paste(fb, (0, fa.height))
            out.append(c.resize((int(c.width * 0.8), int(c.height * 0.8)), Image.LANCZOS)
                       .quantize(colors=128, method=Image.Quantize.MEDIANCUT))
        path = os.path.join(dirs[1], "compare.gif")
        out[0].save(path, save_all=True, append_images=out[1:], duration=int(1000 / FPS), loop=0, optimize=True)
        print("compare:", path)


if __name__ == "__main__":
    main()
