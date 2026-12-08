"""Ảnh mẫu gam màu cho bãi Meadow (cảnh giản lược, màn dọc) — so sánh trước khi áp vào Unity.
python Tools/palette_preview.py  →  Screenshots/palettes/palettes.png (+ từng ảnh palette_<key>.png)
Sửa bảng PALETTES để thử gam khác. Hình chỉ là phác (không phải render thật), dùng để chọn tông màu."""
import os, random
from PIL import Image, ImageDraw, ImageFont

S = 2                      # vẽ ×2 rồi thu nhỏ → khử răng cưa
W, H = 540, 960
HORIZON = 330

PALETTES = [
    dict(key="A_hien_tai", name="A · Hiện tại (vừa giảm)",
         sky_top="#3F92E8", sky_hor="#B4DEF7", grass_a="#82BC52", grass_b="#72AD47", forest="#4E8538",
         tree="#5E9E45", bush="#4F8F3C", dirt="#D6AA68", rock="#9A9A92", mountain="#7FA0B8",
         sun="#FFF1D6", shadow="#3A4A35", shadow_k=0.42, fog=0.10),
    dict(key="B_pastel", name="B · Pastel nắng ấm",
         sky_top="#7CC6F2", sky_hor="#DDF3FF", grass_a="#A6D873", grass_b="#93CB63", forest="#5FA563",
         tree="#78BE5E", bush="#66AE57", dirt="#F0CD8E", rock="#B9B4C8", mountain="#A9C3E0",
         sun="#FFF6DC", shadow="#6D78A8", shadow_k=0.30, fog=0.16),
    dict(key="C_cartoon", name="C · Tươi, rõ khối (cartoon)",
         sky_top="#3FA4F4", sky_hor="#C9ECFF", grass_a="#8DD24F", grass_b="#79C443", forest="#2F8F5B",
         tree="#5DB848", bush="#3FA352", dirt="#F2B867", rock="#A7A3B5", mountain="#86A9D0",
         sun="#FFF3CF", shadow="#3E5A8A", shadow_k=0.40, fog=0.12),
    dict(key="D_chieu_vang", name="D · Chiều vàng ấm",
         sky_top="#6FB2E6", sky_hor="#FFE2B3", grass_a="#AFC95A", grass_b="#9DBC50", forest="#4E8A4A",
         tree="#86B04C", bush="#6E9E45", dirt="#E8A968", rock="#B59E92", mountain="#B7A6C2",
         sun="#FFD9A0", shadow="#6E5C96", shadow_k=0.38, fog=0.18),
]

# màu nhân vật / thú / UI giữ nguyên ở mọi gam (để xem có nổi trên nền không)
FUR, HAIR, BONE, HIDE, SKIN = "#E0862C", "#241A14", "#EFE6D2", "#D8BF94", "#B9805A"
DEER, HORSE = "#B9794A", "#7A4E2E"
UI_RIM, UI_IVORY = "#5A3B26", "#EFE6D2"


def rgb(h):
    h = h.lstrip("#"); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def mix(a, b, t):
    a, b = (rgb(a) if isinstance(a, str) else a), (rgb(b) if isinstance(b, str) else b)
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def lighten(c, t): return mix(c, (255, 255, 255), t)


class Scene:
    def __init__(s, p):
        s.p = p
        s.img = Image.new("RGB", (W * S, H * S))
        s.d = ImageDraw.Draw(s.img)

    def fog(s, c, depth):   # depth 0 (gần) .. 1 (chân trời)
        return mix(c, s.p["sky_hor"], min(1.0, s.p["fog"] + depth * 0.55) * depth)

    def shade(s, c, k):     # k < 0: phía khuất, k > 0: phía nắng
        p = s.p
        return mix(c, p["shadow"], -k * p["shadow_k"] * 2) if k < 0 else mix(c, p["sun"], k)

    def ell(s, cx, cy, rx, ry, c):
        s.d.ellipse([(cx - rx) * S, (cy - ry) * S, (cx + rx) * S, (cy + ry) * S], fill=c)

    def poly(s, pts, c):
        s.d.polygon([(x * S, y * S) for x, y in pts], fill=c)

    def rect(s, x0, y0, x1, y1, c):
        s.d.rectangle([x0 * S, y0 * S, x1 * S, y1 * S], fill=c)

    def ball(s, cx, cy, r, base, depth, flat=1.0):
        """khối tròn low-poly: nền khuất, mặt nắng lệch phải-trên, đốm sáng."""
        b = s.fog(base, depth)
        s.ell(cx, cy, r, r * flat, s.fog(s.shade(base, -1), depth))
        s.ell(cx + r * 0.12, cy - r * 0.12 * flat, r * 0.86, r * 0.86 * flat, b)
        s.ell(cx + r * 0.32, cy - r * 0.34 * flat, r * 0.42, r * 0.42 * flat, s.fog(s.shade(base, 0.22), depth))

    def ground_shadow(s, cx, cy, rx, depth):
        s.ell(cx - rx * 0.25, cy, rx, rx * 0.22, s.fog(mix(s.p["grass_a"], s.p["shadow"], s.p["shadow_k"] * 1.3), depth))

    def tree(s, x, y, h, depth):
        p = s.p
        s.ground_shadow(x, y, h * 0.32, depth)
        tw = max(1.5, h * 0.06)
        s.rect(x - tw, y - h * 0.45, x + tw, y, s.fog(mix("#7A5232", p["shadow"], 0.2), depth))
        r = h * 0.3
        s.ball(x - r * 0.55, y - h * 0.58, r * 0.8, p["tree"], depth)
        s.ball(x + r * 0.55, y - h * 0.6, r * 0.78, p["tree"], depth)
        s.ball(x, y - h * 0.8, r, p["tree"], depth)

    def bush(s, x, y, r, depth):
        s.ground_shadow(x, y, r * 1.3, depth)
        s.ball(x - r * 0.6, y - r * 0.5, r * 0.75, s.p["bush"], depth, 0.85)
        s.ball(x + r * 0.5, y - r * 0.55, r * 0.8, s.p["bush"], depth, 0.85)
        s.ball(x, y - r * 0.8, r * 0.85, s.p["bush"], depth, 0.85)

    def rock(s, x, y, r, depth):
        p = s.p
        s.ground_shadow(x, y, r * 1.2, depth)
        s.poly([(x - r, y), (x - r * 0.7, y - r * 0.9), (x + r * 0.1, y - r * 1.15), (x + r, y - r * 0.5), (x + r * 0.9, y)],
               s.fog(s.shade(p["rock"], -1), depth))
        s.poly([(x - r * 0.4, y - r * 0.95), (x + r * 0.1, y - r * 1.15), (x + r, y - r * 0.5), (x + r * 0.3, y - r * 0.35)],
               s.fog(s.shade(p["rock"], 0.25), depth))

    def animal(s, x, y, k, color, depth, tiger=False):
        c = s.fog(color, depth * 0.6)
        dark = s.fog(mix(color, s.p["shadow"], 0.45), depth * 0.6)
        s.ground_shadow(x, y, 9 * k, depth)
        for lx in (-6, -3, 4, 7):
            s.rect(x + lx * k, y - 7 * k, x + (lx + 1.4) * k, y, dark)
        s.ell(x, y - 10 * k, 9 * k, 4.5 * k, c)
        s.poly([(x + 6 * k, y - 12 * k), (x + 9 * k, y - 20 * k), (x + 12 * k, y - 19 * k), (x + 9 * k, y - 10 * k)], c)
        s.ell(x + 12 * k, y - 20 * k, 3.2 * k, 2.4 * k, c)
        if tiger:
            for sx in (-5, -1.5, 2):
                s.rect(x + sx * k, y - 14 * k, x + (sx + 1.2) * k, y - 7 * k, s.fog(HAIR, depth * 0.6))
        else:
            s.ell(x - 1 * k, y - 11.5 * k, 4.5 * k, 1.5 * k, lighten(c, 0.18))

    def hunter(s, x, y):
        p = s.p
        s.ell(x - 10, y + 2, 60, 12, mix(p["grass_a"], p["shadow"], p["shadow_k"] * 1.3))
        for lx in (-22, 10):   # chân
            s.rect(x + lx, y - 70, x + lx + 12, y, mix(SKIN, p["shadow"], 0.15))
        s.poly([(x - 48, y - 60), (x + 48, y - 60), (x + 36, y - 150), (x - 36, y - 150)], HIDE)       # áo
        s.poly([(x - 48, y - 60), (x - 30, y - 60), (x - 30, y - 150), (x - 36, y - 150)], mix(HIDE, p["shadow"], 0.3))
        s.ell(x, y - 160, 52, 22, FUR)                                                                  # áo choàng vai
        s.rect(x - 70, y - 150, x - 56, y - 105, SKIN); s.rect(x + 56, y - 150, x + 70, y - 105, SKIN)  # tay
        r = 78                                                                                          # đầu (mũ da hổ)
        s.ell(x, y - 235, r, r * 1.08, mix(FUR, p["shadow"], 0.35))
        s.ell(x + 6, y - 241, r * 0.92, r, FUR)
        s.ell(x + 26, y - 268, r * 0.38, r * 0.3, mix(FUR, p["sun"], 0.3))
        for (sx, w) in ((-30, 9), (-6, 10), (20, 9)):
            s.poly([(x + sx, y - 310), (x + sx + w, y - 310), (x + sx + w * 0.6, y - 220), (x + sx + w * 0.3, y - 220)], HAIR)
        for ex in (-58, 58):                                                                            # tai
            s.poly([(x + ex - 18, y - 290), (x + ex + 18, y - 290), (x + ex * 1.05, y - 330)], HAIR)

    def ui(s):
        cx, cy, r = W / 2, H - 82, 62
        s.ell(cx, cy, r + 6, r + 6, rgb(UI_IVORY))
        s.ell(cx, cy, r, r, rgb(UI_RIM))
        s.ell(cx, cy, r * 0.8, r * 0.8, rgb(FUR))
        for sx in (-18, 8):
            s.rect(cx + sx, cy - r * 0.6, cx + sx + 8, cy - r * 0.2, rgb(HAIR))
        s.ell(cx, cy, 10, 10, rgb(UI_IVORY))
        # thẻ đếm thú trên cùng
        s.d.rounded_rectangle([(W / 2 - 90) * S, 26 * S, (W / 2 + 90) * S, 78 * S], 26 * S, fill=rgb(UI_RIM))
        s.d.rounded_rectangle([(W / 2 - 84) * S, 32 * S, (W / 2 + 84) * S, 72 * S], 20 * S, fill=mix(UI_RIM, (255, 255, 255), 0.12))

    def render(s):
        p, rnd = s.p, random.Random(7)
        # trời
        for y in range(HORIZON + 1):
            t = (y / HORIZON) ** 1.6
            s.rect(0, y, W, y + 1, mix(p["sky_top"], p["sky_hor"], t))
        # mây nhẹ
        for (cx, cy, k) in ((110, 120, 1.0), (400, 80, 0.8), (300, 190, 0.6)):
            for dx, dy, r in ((-30, 6, 22), (0, 0, 30), (32, 6, 22)):
                s.ell(cx + dx * k, cy + dy * k, r * k * 1.4, r * k * 0.8, mix(p["sky_hor"], (255, 255, 255), 0.65))
        # núi
        mc = mix(p["mountain"], p["sky_hor"], 0.35)
        s.poly([(-20, HORIZON), (90, 230), (200, HORIZON)], mc)
        s.poly([(150, HORIZON), (300, 205), (450, HORIZON)], mix(p["mountain"], p["sky_hor"], 0.25))
        s.poly([(380, HORIZON), (500, 245), (600, HORIZON)], mc)
        # mặt đất (đồng cỏ) + đồi sau rừng
        for y in range(HORIZON - 30, H):
            t = (y - HORIZON + 30) / (H - HORIZON + 30)
            s.rect(0, y, W, y + 1, s.fog(mix(p["forest"], p["grass_a"], min(1, t * 3)), max(0, 0.35 - t)))
        # mảng cỏ đậm
        for _ in range(26):
            y = rnd.uniform(HORIZON + 40, H - 120); t = (y - HORIZON) / (H - HORIZON)
            s.ell(rnd.uniform(0, W), y, 30 + 80 * t, (6 + 22 * t), s.fog(p["grass_b"], 0.3 - t * 0.3))
        # đường mòn
        dc = p["dirt"]
        s.poly([(258, HORIZON + 62), (270, HORIZON + 62), (330, H), (230, H)], s.fog(dc, 0.1))
        s.poly([(250, H - 160), (262, H - 160), (40, HORIZON + 150), (20, HORIZON + 155)], s.fog(dc, 0.15))
        s.poly([(276, H - 170), (290, H - 165), (530, HORIZON + 140), (520, HORIZON + 130)], s.fog(dc, 0.15))
        # rừng viền: 4 hàng, hàng sau tối + mờ hơn
        for row in range(4):
            yb = HORIZON + 6 - row * 12
            depth = 0.55 + row * 0.12
            base = mix(p["forest"], p["shadow"], 0.12 * row)
            x = -20 + (row % 2) * 14
            while x < W + 30:
                r = 20 - row * 1.5 + rnd.uniform(-3, 3)
                s.ball(x, yb - r * 0.9, r, base, depth)
                x += r * 1.35
        for x in range(-10, W + 20, 34):     # hàng bụi bìa rừng
            s.bush(x + rnd.uniform(-4, 4), HORIZON + 18, 9, 0.45)
        # cụm giữa bãi (xa → gần)
        items = [("tree", 70, HORIZON + 70, 70, 0.35), ("tree", 270, HORIZON + 52, 82, 0.4), ("tree", 460, HORIZON + 72, 66, 0.35),
                 ("bush", 255, HORIZON + 58, 12, 0.38), ("bush", 290, HORIZON + 60, 11, 0.38),
                 ("tree", 165, HORIZON + 120, 95, 0.25), ("tree", 380, HORIZON + 118, 92, 0.25),
                 ("bush", 150, HORIZON + 125, 17, 0.22), ("bush", 395, HORIZON + 124, 16, 0.22),
                 ("rock", 30, HORIZON + 205, 34, 0.12), ("rock", 505, HORIZON + 210, 30, 0.12),
                 ("tree", 95, HORIZON + 260, 150, 0.08), ("tree", 455, HORIZON + 265, 145, 0.08),
                 ("bush", 125, HORIZON + 268, 28, 0.07), ("bush", 420, HORIZON + 272, 26, 0.07)]
        animals = [(300, HORIZON + 92, 1.6, DEER, 0.3, False), (215, HORIZON + 165, 2.3, HORSE, 0.2, False),
                   (350, HORIZON + 200, 2.6, FUR, 0.15, True)]
        objs = [(it[2], "i", it) for it in items] + [(a[1], "a", a) for a in animals]
        for _, kind, it in sorted(objs, key=lambda o: o[0]):
            if kind == "a":
                x, y, k, c, dp, tg = it; s.animal(x, y, k, c, dp, tg); continue
            t, x, y, size, dp = it
            {"tree": s.tree, "bush": s.bush, "rock": s.rock}[t](x, y, size, dp)
        s.hunter(W / 2, H - 120)
        s.ui()
        return s.img.resize((W, H), Image.LANCZOS)


def swatches(p, w):
    keys = ["sky_top", "sky_hor", "grass_a", "grass_b", "forest", "tree", "dirt", "shadow"]
    img = Image.new("RGB", (w, 46), (32, 28, 24)); d = ImageDraw.Draw(img)
    cw = w / len(keys)
    for i, k in enumerate(keys):
        d.rectangle([i * cw + 3, 6, (i + 1) * cw - 3, 40], fill=rgb(p[k]))
    return img


def main():
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out = os.path.join(root, "Screenshots", "palettes"); os.makedirs(out, exist_ok=True)
    font = ImageFont.truetype("C:/Windows/Fonts/segoeuib.ttf", 26)
    small = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 15)
    gap, top, bottom = 16, 50, 70
    sheet = Image.new("RGB", (len(PALETTES) * (W + gap) + gap, H + top + bottom), (32, 28, 24))
    d = ImageDraw.Draw(sheet)
    labels = ["trời", "chân trời", "cỏ", "cỏ đốm", "rừng", "cây", "đất", "bóng"]
    for i, p in enumerate(PALETTES):
        img = Scene(p).render()
        img.save(os.path.join(out, f"palette_{p['key']}.png"))
        x = gap + i * (W + gap)
        d.text((x + 4, 10), p["name"], font=font, fill=(239, 230, 210))
        sheet.paste(img, (x, top))
        sheet.paste(swatches(p, W), (x, top + H + 4))
        cw = W / len(labels)
        for j, lb in enumerate(labels):
            d.text((x + j * cw + 6, top + H + 50), lb, font=small, fill=(200, 190, 170))
    sheet.save(os.path.join(out, "palettes.png"))
    print(os.path.join(out, "palettes.png"))


if __name__ == "__main__":
    main()
