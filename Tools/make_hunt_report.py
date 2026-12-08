"""Báo cáo AI thú từ một lần quay HuntRecorder (scene Hunt, tham số -bhHunt).

    python Tools/make_hunt_report.py Screenshots/motion_hunt_rifle [Screenshots/motion_hunt_bow ...]

Đọc animals.csv, covers.csv, events.txt, map.png + map.txt trong thư mục, ghi:
  report.png  bản đồ nhìn từ trên: vật che (xanh = giấu được thú, xám = không), đường đi từng con tô màu theo trạng thái
              (trắng đi dạo, vàng đứng gặm cỏ, xanh dương rời bãi, đỏ chạy trốn), ★ chỗ xuất hiện, ✕ chỗ chết, ○ chỗ biến mất;
              tam giác vàng = thợ săn + hướng nhìn, quạt vùng săn + vòng khoảng cách (đọc từ map.txt).
In ra: mỗi con — chỗ xuất hiện (tỉ lệ nhìn thấy lúc xuất hiện phải = 0), bao lâu thì lộ diện, chuỗi trạng thái,
và độ khớp tốc độ chân: tốc độ thân so với tốc độ "đi" của clip (animv) khi đang đi / chạy (≈ 1.0 là chân không trượt).
"""
import csv
import math
import os
import statistics as st
import sys
from collections import defaultdict

from PIL import Image, ImageDraw, ImageFont

STATE_COLORS = {"Walk": (255, 255, 255), "Graze": (255, 220, 60), "Leave": (80, 160, 255),
                "Flee": (255, 60, 50), "Dead": (30, 30, 30)}
FPS = 30


def font(size):
    for f in ("arial.ttf", "segoeui.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


def read_csv(path):
    with open(path, newline="", encoding="utf-8") as fh:
        return list(csv.DictReader(fh))


def read_map_info(d):
    info = {}
    with open(os.path.join(d, "map.txt"), encoding="utf-8") as fh:
        for line in fh:
            if "=" in line:
                k, v = line.strip().split("=", 1)
                info[k] = float(v)
    return info


def analyse(d):
    label = os.path.basename(os.path.normpath(d)).replace("motion_", "")
    rows = read_csv(os.path.join(d, "animals.csv"))
    covers = read_csv(os.path.join(d, "covers.csv"))
    info = read_map_info(d)
    species = [k for k in covers[0].keys() if k not in ("name", "x", "z", "radius", "height", "dist")] if covers else []

    by = defaultdict(list)
    for r in rows:
        for k in ("frame", "x", "y", "z", "yaw", "speed", "anim", "vis", "dist", "slide", "animv", "planted", "target"):
            r[k] = float(r[k])
        by[r["name"]].append(r)
    last_frame = max(int(r["frame"]) for r in rows) if rows else 0

    print(f"== {label}: {len(by)} con thú, {len(covers)} vật che "
          f"({sum(1 for c in covers if any(c.get(s) == '1' for s in species))} giấu được ít nhất 1 loài)")
    for name, rs in by.items():
        first = rs[0]
        states = [rs[0]["state"]] + [b["state"] for a, b in zip(rs, rs[1:]) if b["state"] != a["state"]]
        seen = next((r for r in rs if r["vis"] >= 0.5), None)
        peek = next((r for r in rs if r["vis"] > 0), None)
        end = "biến mất" if int(rs[-1]["frame"]) < last_frame and rs[-1]["state"] != "Dead" else rs[-1]["state"]
        print(f"   {name:9s} xuất hiện frame {int(first['frame']):3d} cách {first['dist']:5.1f} m, nhìn thấy {first['vis']:4.0%}"
              f" → ló ra sau {((peek['frame'] - first['frame']) / FPS if peek else float('nan')):4.1f} s,"
              f" lộ ≥50% sau {((seen['frame'] - first['frame']) / FPS if seen else float('nan')):4.1f} s;"
              f" {' → '.join(states)} ({end})")
        # khớp tốc độ chân: bỏ 15 frame đầu mỗi con (độ cao chạm đất chưa đo xong)
        for state, lo, hi in (("Walk", 0.3, 2.0), ("Leave", 0.3, 2.0), ("Flee", 2.5, 12.0)):
            sel = [r for r in rs[15:] if r["state"] == state and lo < r["speed"] < hi and r["planted"] > 0 and r["animv"] > 0.05]
            if state == "Flee" and sel:
                # chỉ đoạn chạy đều: lúc tăng tốc blend tree đang trộn walk + run, tốc độ chân không còn tỉ lệ với tốc độ thân
                top = sorted(r["speed"] for r in sel)[int(len(sel) * 0.9)]
                sel = [r for r in sel if r["speed"] > 0.95 * top]
            if len(sel) < 15:
                continue
            v = st.median(r["speed"] for r in sel)
            av = st.median(r["animv"] for r in sel)
            sl = st.median(r["slide"] for r in sel)
            print(f"        {state:5s}: thân {v:4.2f} m/s, chân (clip) {av:4.2f} m/s → tỉ lệ {v / av:4.2f}, "
                  f"trượt dọc {sl:+5.2f} m/s (n={len(sel)})")

    # ---------------------------------------------------------------- bản đồ
    img = Image.open(os.path.join(d, "map.png")).convert("RGB")
    img = Image.blend(img, Image.new("RGB", img.size, (0, 0, 0)), 0.35)   # tối bớt cho đường vẽ nổi
    N, cx, cz, half = img.width, info["center_x"], info["center_z"], info["half_size"]
    k = N / (2 * half)

    def P(x, z):
        return ((x - cx) * k + N / 2, N / 2 - (z - cz) * k)

    dr = ImageDraw.Draw(img)
    f_small, f_big = font(14), font(20)
    # vùng săn quanh thợ săn (map.txt; bản cũ không ghi thì: gốc toạ độ, 28/40/90/120 m, ±70°): vòng khoảng cách + quạt
    wx, wz, yaw = info.get("hunter_x", 0.0), info.get("hunter_z", 0.0), info.get("hunter_yaw", 0.0)
    rings = [info.get("min_dist", 28), info.get("pref_min", 40), info.get("pref_max", 90), info.get("max_dist", 120)]
    max_yaw = info.get("max_yaw", 70)
    hx, hz = P(wx, wz)
    for r_m, col in zip(rings, ((120, 120, 120), (200, 200, 120), (200, 200, 120), (120, 120, 120))):
        dr.ellipse((hx - r_m * k, hz - r_m * k, hx + r_m * k, hz + r_m * k), outline=col)
        dr.text((hx + 3, hz - r_m * k - 15), f"{r_m:g} m", fill=col, font=f_small)
    for a in (yaw - max_yaw, yaw + max_yaw):
        ex, ez = P(wx + rings[-1] * 1.25 * math.sin(math.radians(a)), wz + rings[-1] * 1.25 * math.cos(math.radians(a)))
        dr.line((hx, hz, ex, ez), fill=(150, 150, 150))
    fx, fz = math.sin(math.radians(yaw)), math.cos(math.radians(yaw))   # tam giác chỉ hướng nhìn
    tri = [(0, 12), (-7, -6), (7, -6)]
    dr.polygon([(hx + fz * x + fx * y, hz - (fx * -x + fz * y)) for x, y in tri], fill=(255, 200, 0))

    for c in covers:
        x, z, rad = float(c["x"]), float(c["z"]), float(c["radius"])
        hides = [s for s in species if c.get(s) == "1"]
        px, pz = P(x, z)
        rr = max(3.0, rad * k)
        col = (60, 230, 90) if hides else (150, 150, 150)
        dr.ellipse((px - rr, pz - rr, px + rr, pz + rr), outline=col, width=2)
        if hides and len(hides) < len(species):
            dr.text((px + rr + 2, pz - 7), "".join(s[0] for s in hides), fill=col, font=f_small)

    for name, rs in by.items():
        pts = [(P(r["x"], r["z"]), r["state"]) for r in rs]
        for (a, sa), (b, _) in zip(pts, pts[1:]):
            dr.line((a, b), fill=STATE_COLORS.get(sa, (255, 0, 255)), width=3)
        (sx, sz), _ = pts[0]
        star = [(sx + (9 if i % 2 == 0 else 4) * math.cos(math.radians(90 + 36 * i)),
                 sz - (9 if i % 2 == 0 else 4) * math.sin(math.radians(90 + 36 * i))) for i in range(10)]
        dr.polygon(star, fill=(255, 140, 0), outline=(0, 0, 0))
        dr.text((sx + 10, sz + 2), name, fill=(255, 255, 255), font=f_small)
        (ex, ez), es = pts[-1]
        if es == "Dead":
            dr.line((ex - 7, ez - 7, ex + 7, ez + 7), fill=(255, 40, 40), width=4)
            dr.line((ex - 7, ez + 7, ex + 7, ez - 7), fill=(255, 40, 40), width=4)
        elif int(rs[-1]["frame"]) < last_frame:
            dr.ellipse((ex - 6, ez - 6, ex + 6, ez + 6), outline=(80, 160, 255), width=3)

    y = 8
    dr.rectangle((0, 0, 330, 30 + 22 * len(STATE_COLORS)), fill=(0, 0, 0))
    dr.text((8, y), f"{label}: AI thu (tu tren nhin xuong)", fill=(255, 255, 255), font=f_big)
    for s, col in STATE_COLORS.items():
        y += 22
        dr.line((12, y + 9, 40, y + 9), fill=col, width=4)
        dr.text((48, y), {"Walk": "di dao", "Graze": "dung gam co", "Leave": "roi bai",
                          "Flee": "chay tron", "Dead": "chet"}[s], fill=(255, 255, 255), font=f_small)
    out = os.path.join(d, "report.png")
    img.save(out)
    print("   →", out)


def main():
    for d in sys.argv[1:]:
        analyse(d)


if __name__ == "__main__":
    main()
