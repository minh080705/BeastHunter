"""Ảnh minh hoạ bảng tổng kết trận (mockup PIL, không phải ảnh chụp game).

python Tools/result_panel_preview.py → Screenshots/result_panels/*.png
A: ahmed1921 mobile-game-ui (thẻ kết quả + ribbon, sao đóng dấu, dòng số đếm, thưởng, NEXT)
B: maitrithanh game-ui (huy chương reveal + chân dung thú đã hạ, CTA xanh lá)
C: game-feel tối giản (không bảng, chữ + sao bay trên cảnh, 1 nút)
D: thua theo ahmed1921 (lạnh, chậm, mẹo, TRY AGAIN to)
"""
import math, os, random
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageEnhance

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Screenshots", "result_panels")
BG = os.path.join(ROOT, "Screenshots", "maps", "meadow_left40.png")
W, H = 1080, 1920
F = "C:/Windows/Fonts/"


def font(name, size):
    return ImageFont.truetype(F + name, size)


def hx(s, a=255):
    s = s.lstrip("#")
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), a)


INK = hx("3B2414")
YEL, YEL_L = hx("FFC93C"), hx("D9931A")
BLU, BLU_L = hx("3D8BFF"), hx("2563C9")
GRN, GRN_L = hx("57C84D"), hx("3A9A35")
RED, RED_L = hx("F2554A"), hx("C2352C")
BONE, BONE_L = hx("FAF2E0"), hx("DECDAA")
DARK, DARK_L = hx("6B4A33"), hx("4E3424")
GOLD = hx("FFC93C")
WHITE = (255, 255, 255, 255)
EMPTY = hx("C9B998")

TITLE = "COOPBL.TTF"      # Cooper Black — chữ to, tròn, vui
BODY = "ARLRDBD.TTF"      # Arial Rounded MT Bold


def background(lose=False, blur=7, dim=0.0):
    im = Image.open(BG).convert("RGB").resize((W, H), Image.LANCZOS).filter(ImageFilter.GaussianBlur(blur))
    if lose:
        im = ImageEnhance.Color(im).enhance(0.25)
        im = Image.blend(im, Image.new("RGB", (W, H), (40, 60, 90)), 0.35)
    im = im.convert("RGBA")
    if dim:
        im = Image.alpha_composite(im, Image.new("RGBA", (W, H), (30, 18, 10, int(255 * dim))))
    return im


def layer():
    return Image.new("RGBA", (W, H), (0, 0, 0, 0))


def comp(base, lay):
    base.alpha_composite(lay)


def sticker(img, box, face, lip, r=None, ink=10, lift=12, band=True, shadow=True):
    x0, y0, x1, y1 = box
    r = r if r is not None else (y1 - y0) // 2
    d = ImageDraw.Draw(img)
    if shadow:
        d.rounded_rectangle((x0, y0 + lift, x1, y1 + lift), r, fill=INK)
    d.rounded_rectangle(box, r, fill=INK)
    ri = max(1, r - ink)
    d.rounded_rectangle((x0 + ink, y0 + ink, x1 - ink, y1 - ink), ri, fill=lip)
    lipH = max(8, (y1 - y0) // 9)
    d.rounded_rectangle((x0 + ink, y0 + ink, x1 - ink, y1 - ink - lipH), ri, fill=face)
    if band:
        lay = layer()
        ImageDraw.Draw(lay).rounded_rectangle(
            (x0 + ink + 14, y0 + ink + 8, x1 - ink - 14, y0 + ink + 8 + max(10, (y1 - y0) // 7)),
            max(4, ri // 2), fill=(255, 255, 255, 80))
        comp(img, lay)


def sticker_circle(img, c, rad, face, lip, ink=10, lift=12):
    sticker(img, (c[0] - rad, c[1] - rad, c[0] + rad, c[1] + rad), face, lip, rad, ink, lift)


def text(img, xy, s, f, fill=WHITE, stroke=8, shadow=8, anchor="mm", ink=INK):
    d = ImageDraw.Draw(img)
    if shadow:
        d.text((xy[0], xy[1] + shadow), s, font=f, fill=ink, stroke_width=stroke, stroke_fill=ink, anchor=anchor)
    d.text(xy, s, font=f, fill=fill, stroke_width=stroke, stroke_fill=ink, anchor=anchor)


def rotated_text(img, xy, s, f, angle, fill=WHITE, stroke=10, shadow=10):
    pad = 60
    bb = f.getbbox(s, stroke_width=stroke)
    tw, th = bb[2] - bb[0] + pad * 2, bb[3] - bb[1] + pad * 2 + shadow
    t = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    text(t, (tw / 2, th / 2 - shadow / 2), s, f, fill, stroke, shadow)
    t = t.rotate(angle, resample=Image.BICUBIC, expand=True)
    img.alpha_composite(t, (int(xy[0] - t.width / 2), int(xy[1] - t.height / 2)))


def star_pts(cx, cy, r, inner=0.48, rot=0):
    pts = []
    for i in range(10):
        a = math.radians(-90 + i * 36 + rot)
        rr = r if i % 2 == 0 else r * inner
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    return pts


def star(img, cx, cy, r, filled=True, rot=0, ink=None):
    ink = ink or max(6, int(r * 0.11))
    d = ImageDraw.Draw(img)
    d.polygon(star_pts(cx, cy + ink * 1.2, r + ink * 0.9, rot=rot), fill=INK)
    d.polygon(star_pts(cx, cy, r + ink * 0.9, rot=rot), fill=INK)
    d.polygon(star_pts(cx, cy, r, rot=rot), fill=GOLD if filled else EMPTY)
    if filled:
        d.polygon(star_pts(cx, cy + r * 0.12, r * 0.62, rot=rot), fill=hx("FFB21E"))
        lay = layer()
        ImageDraw.Draw(lay).ellipse((cx - r * 0.42, cy - r * 0.55, cx - r * 0.08, cy - r * 0.22), fill=(255, 255, 255, 170))
        comp(img, lay)


def rays(img, c, n=16, r=1400, alpha=46, rot=0, col=(255, 236, 170)):
    lay = layer()
    d = ImageDraw.Draw(lay)
    for i in range(n):
        a0 = math.radians(rot + i * 360 / n)
        a1 = a0 + math.radians(360 / n / 2)
        d.polygon([c, (c[0] + r * math.cos(a0), c[1] + r * math.sin(a0)),
                   (c[0] + r * math.cos(a1), c[1] + r * math.sin(a1))], fill=col + (alpha,))
    glow = layer()
    ImageDraw.Draw(glow).ellipse((c[0] - 330, c[1] - 330, c[0] + 330, c[1] + 330), fill=col + (120,))
    glow = glow.filter(ImageFilter.GaussianBlur(90))
    comp(img, lay)
    comp(img, glow)


def confetti(img, seed, n=70, area=(0, 0, W, 900)):
    rnd = random.Random(seed)
    lay = layer()
    d = ImageDraw.Draw(lay)
    cols = [YEL, BLU, RED, GRN, hx("FF8FB1"), WHITE]
    for _ in range(n):
        x, y = rnd.uniform(area[0], area[2]), rnd.uniform(area[1], area[3])
        w, h = rnd.uniform(14, 26), rnd.uniform(26, 44)
        a = rnd.uniform(0, math.pi)
        ca, sa = math.cos(a), math.sin(a)
        pts = [(x + px * ca - py * sa, y + px * sa + py * ca) for px, py in
               [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]]
        d.polygon(pts, fill=rnd.choice(cols), outline=INK, width=3)
    comp(img, lay)


def sparkle(img, cx, cy, r, col=WHITE):
    d = ImageDraw.Draw(img)
    pts = []
    for i in range(8):
        a = math.radians(i * 45)
        rr = r if i % 2 == 0 else r * 0.22
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    d.polygon(pts, fill=col)


# ---------- icons ----------
def paw(img, cx, cy, s, col=WHITE):
    d = ImageDraw.Draw(img)
    for k, (dx, dy, rx, ry) in enumerate([(0, 0.22, 0.42, 0.34), (-0.42, -0.2, 0.15, 0.2), (-0.15, -0.42, 0.15, 0.2),
                                          (0.15, -0.42, 0.15, 0.2), (0.42, -0.2, 0.15, 0.2)]):
        e = (cx + (dx - rx) * s, cy + (dy - ry) * s, cx + (dx + rx) * s, cy + (dy + ry) * s)
        d.ellipse((e[0] - 6, e[1] - 6, e[2] + 6, e[3] + 6), fill=INK)
    for dx, dy, rx, ry in [(0, 0.22, 0.42, 0.34), (-0.42, -0.2, 0.15, 0.2), (-0.15, -0.42, 0.15, 0.2),
                           (0.15, -0.42, 0.15, 0.2), (0.42, -0.2, 0.15, 0.2)]:
        d.ellipse((cx + (dx - rx) * s, cy + (dy - ry) * s, cx + (dx + rx) * s, cy + (dy + ry) * s), fill=col)


def coin(img, cx, cy, r):
    d = ImageDraw.Draw(img)
    d.ellipse((cx - r, cy - r + 6, cx + r, cy + r + 6), fill=INK)
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=INK)
    d.ellipse((cx - r + 6, cy - r + 6, cx + r - 6, cy + r - 6), fill=hx("F2A922"))
    d.ellipse((cx - r + 6, cy - r + 6, cx + r - 6, cy + r - 12), fill=hx("FFD54A"))
    d.ellipse((cx - r * 0.55, cy - r * 0.6, cx + r * 0.55, cy + r * 0.5), outline=hx("F2A922"), width=max(3, r // 9))
    paw(img, cx, cy - r * 0.05, r * 0.62, hx("F2A922"))


def bullet(img, cx, cy, s):
    d = ImageDraw.Draw(img)
    w, h = 0.36 * s, 1.0 * s
    d.rounded_rectangle((cx - w / 2 - 5, cy - h / 2 - 5, cx + w / 2 + 5, cy + h / 2 + 5), int(w / 2), fill=INK)
    d.rounded_rectangle((cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2), int(w / 2), fill=hx("F2B33D"))
    d.rectangle((cx - w / 2, cy + h * 0.1, cx + w / 2, cy + h / 2 - 2), fill=hx("C98A2B"))


def target(img, cx, cy, r):
    d = ImageDraw.Draw(img)
    for k, col in enumerate([INK, RED, WHITE, RED, WHITE]):
        rr = r + 6 - k * (r / 4.2) if k else r + 6
        d.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), fill=col)
    d.ellipse((cx - r * 0.18, cy - r * 0.18, cx + r * 0.18, cy + r * 0.18), fill=RED)


def retry_icon(img, cx, cy, r, col=WHITE):
    d = ImageDraw.Draw(img)
    for w, c in [(r * 0.42, INK), (r * 0.24, col)]:
        d.arc((cx - r, cy - r, cx + r, cy + r), 40, 330, fill=c, width=int(w))
    a = math.radians(40)
    tip = (cx + r * math.cos(a), cy + r * math.sin(a))
    pts = [(tip[0] - r * 0.55, tip[1] - r * 0.1), (tip[0] + r * 0.38, tip[1] - r * 0.25), (tip[0] + r * 0.05, tip[1] + r * 0.6)]
    d.polygon(pts, fill=col, outline=INK, width=8)


def home_icon(img, cx, cy, r, col=WHITE):
    d = ImageDraw.Draw(img)
    roof = [(cx, cy - r), (cx + r, cy - 0.05 * r), (cx - r, cy - 0.05 * r)]
    body = (cx - 0.68 * r, cy - 0.2 * r, cx + 0.68 * r, cy + 0.85 * r)
    d.polygon(roof, fill=col, outline=INK, width=9)
    d.rounded_rectangle(body, 8, fill=col, outline=INK, width=9)
    d.polygon([(p[0], p[1] + 2) for p in roof], fill=col)
    d.rounded_rectangle((cx - 0.2 * r, cy + 0.25 * r, cx + 0.2 * r, cy + 0.85 * r), 6, fill=INK)


def check(img, cx, cy, r):
    sticker_circle(img, (cx, cy), r, GRN, GRN_L, ink=6, lift=5)
    d = ImageDraw.Draw(img)
    pts = [(cx - r * 0.45, cy), (cx - r * 0.1, cy + r * 0.35), (cx + r * 0.5, cy - r * 0.35)]
    d.line(pts, fill=INK, width=int(r * 0.42), joint="curve")
    d.line(pts, fill=WHITE, width=int(r * 0.24), joint="curve")


def animal(img, cx, cy, s, kind):
    """Chân dung thú cách điệu (đầu tròn, không theo asset nào)."""
    d = ImageDraw.Draw(img)
    o = 7
    if kind == "deer":
        body, dark, muz = hx("B8783F"), hx("8A5528"), hx("F3E1C2")
        for sx in (-1, 1):  # gạc
            main = [(cx + sx * 0.16 * s, cy - 0.4 * s), (cx + sx * 0.3 * s, cy - 0.75 * s), (cx + sx * 0.24 * s, cy - 1.08 * s)]
            br1 = (cx + sx * 0.27 * s, cy - 0.68 * s, cx + sx * 0.6 * s, cy - 0.9 * s)
            br2 = (cx + sx * 0.28 * s, cy - 0.88 * s, cx + sx * 0.5 * s, cy - 1.12 * s)
            for w, col in ((0.15, INK), (0.08, hx("F0DDB5"))):
                d.line(main, fill=col, width=int(w * s), joint="curve")
                d.line(br1, fill=col, width=int(w * 0.9 * s))
                d.line(br2, fill=col, width=int(w * 0.85 * s))
        ears = [(-0.6, -0.2), (0.6, -0.2)]
    elif kind == "horse":
        body, dark, muz = hx("7A4A2A"), hx("4E2E19"), hx("C79A6E")
        ears = [(-0.3, -0.55), (0.3, -0.55)]
    else:
        body, dark, muz = hx("F08A24"), hx("2A1A10"), hx("FFF4E2")
        ears = [(-0.48, -0.45), (0.48, -0.45)]
    erx, ery = (0.26, 0.12) if kind == "deer" else (0.2, 0.22)
    for ex, ey in ears:
        if kind == "deer":
            d.ellipse((cx + (ex - erx) * s - o, cy + (ey - ery) * s - o, cx + (ex + erx) * s + o, cy + (ey + ery) * s + o), fill=INK)
            d.ellipse((cx + (ex - erx) * s, cy + (ey - ery) * s, cx + (ex + erx) * s, cy + (ey + ery) * s), fill=body)
            d.ellipse((cx + (ex - erx * 0.6) * s, cy + (ey - ery * 0.5) * s, cx + (ex + erx * 0.6) * s, cy + (ey + ery * 0.5) * s), fill=hx("F3D9B8"))
            continue
        d.ellipse((cx + (ex - 0.2) * s - o, cy + (ey - 0.22) * s - o, cx + (ex + 0.2) * s + o, cy + (ey + 0.22) * s + o), fill=INK)
        d.ellipse((cx + (ex - 0.2) * s, cy + (ey - 0.22) * s, cx + (ex + 0.2) * s, cy + (ey + 0.22) * s), fill=body)
        d.ellipse((cx + (ex - 0.1) * s, cy + (ey - 0.12) * s, cx + (ex + 0.1) * s, cy + (ey + 0.12) * s), fill=dark if kind != "tiger" else hx("FFE7C8"))
    hw, hh = (0.5, 0.55) if kind != "horse" else (0.42, 0.62)
    d.ellipse((cx - hw * s - o, cy - hh * s - o, cx + hw * s + o, cy + hh * s + o), fill=INK)
    d.ellipse((cx - hw * s, cy - hh * s, cx + hw * s, cy + hh * s), fill=body)
    if kind == "horse":  # bờm
        d.polygon([(cx - 0.12 * s, cy - 0.66 * s), (cx + 0.16 * s, cy - 0.6 * s), (cx + 0.05 * s, cy - 0.2 * s)], fill=dark)
    if kind == "tiger":
        for dx in (-0.14, 0, 0.14):
            d.line((cx + dx * s, cy - 0.52 * s, cx + dx * 0.6 * s, cy - 0.3 * s), fill=dark, width=int(0.07 * s))
        for sx in (-1, 1):
            d.line((cx + sx * 0.5 * s, cy - 0.05 * s, cx + sx * 0.3 * s, cy), fill=dark, width=int(0.06 * s))
            d.line((cx + sx * 0.5 * s, cy + 0.12 * s, cx + sx * 0.32 * s, cy + 0.12 * s), fill=dark, width=int(0.06 * s))
    my = 0.25 if kind != "horse" else 0.3
    d.ellipse((cx - 0.3 * s, cy + (my - 0.2) * s, cx + 0.3 * s, cy + (my + 0.22) * s), fill=muz)
    d.ellipse((cx - 0.1 * s, cy + (my - 0.14) * s, cx + 0.1 * s, cy + (my - 0.02) * s), fill=INK)
    for sx in (-1, 1):
        ex, ey = cx + sx * 0.2 * s, cy - 0.08 * s
        d.ellipse((ex - 0.075 * s, ey - 0.09 * s, ex + 0.075 * s, ey + 0.09 * s), fill=INK)
        d.ellipse((ex - 0.02 * s, ey - 0.06 * s, ex + 0.03 * s, ey - 0.01 * s), fill=WHITE)


def ribbon(img, cy, w, h, face, lip, label, f):
    cx = W / 2
    d = ImageDraw.Draw(img)
    tail = h * 0.75
    for sx in (-1, 1):
        x_in, x_out = cx + sx * (w / 2 - 40), cx + sx * (w / 2 + 110)
        y0, y1 = cy - tail / 2 + 34, cy + tail / 2 + 34
        pts = [(x_in, y0), (x_out, y0), (x_out - sx * 50, (y0 + y1) / 2), (x_out, y1), (x_in, y1)]
        d.polygon([(p[0], p[1] + 10) for p in pts], fill=INK)
        d.polygon(pts, fill=lip, outline=INK, width=10)
    sticker(img, (cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2), face, lip, r=26, ink=11, lift=12)
    text(img, (cx, cy - 6), label, f, WHITE, 9, 9)


def button(img, box, face, lip, label, f, glow=False):
    if glow:
        g = layer()
        x0, y0, x1, y1 = box
        ImageDraw.Draw(g).rounded_rectangle((x0 - 26, y0 - 26, x1 + 26, y1 + 40), 120, fill=(255, 220, 120, 150))
        comp(img, g.filter(ImageFilter.GaussianBlur(24)))
    sticker(img, box, face, lip)
    x0, y0, x1, y1 = box
    text(img, ((x0 + x1) / 2, (y0 + y1) / 2 - 6), label, f, WHITE, 7, 7)


def phone_frame(img):
    m = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, W - 1, H - 1), 70, fill=255)
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    out.paste(img, (0, 0), m)
    return out


# ---------- A: ahmed1921 · thẻ kết quả ----------
def mock_a(stage=4):
    img = background(dim=0.45)
    if stage >= 1:
        rays(img, (W / 2, 470), rot=4)
        confetti(img, 3)
    # sao (đóng dấu lần lượt)
    stars = [(W / 2 - 230, 330, 105, -14), (W / 2, 270, 135, 0), (W / 2 + 230, 330, 105, 14)]
    for k, (x, y, r, rot) in enumerate(stars):
        if stage >= 2 or (stage == 1 and False):
            star(img, x, y, r, filled=True, rot=rot)
        elif stage >= 1:
            star(img, x, y, r, filled=False, rot=rot)
    if stage >= 1:
        ribbon(img, 500, 700, 150, YEL, YEL_L, "YOU WIN!", font(TITLE, 104))
    if stage >= 3:
        sticker(img, (130, 640, W - 130, 1230), BONE, BONE_L, r=44, ink=11, lift=14)
        rows = [("paw", "ANIMALS", "3/3"), ("target", "HEADSHOTS", "2"), ("bullet", "SHOTS", "3")]
        fb, fv = font(BODY, 52), font(BODY, 62)
        for i, (ic, lab, val) in enumerate(rows):
            y = 735 + i * 118
            if ic == "paw":
                sticker_circle(img, (225, y), 44, DARK, DARK_L, ink=6, lift=5)
                paw(img, 225, y, 52)
            elif ic == "target":
                target(img, 225, y, 40)
            else:
                bullet(img, 225, y, 74)
            ImageDraw.Draw(img).text((292, y), lab, font=fb, fill=hx("6B4A33"), anchor="lm")
            text(img, (W - 210, y), val, fv, WHITE, 6, 5, anchor="rm")
            if i < 2:
                ImageDraw.Draw(img).line((200, y + 59, W - 200, y + 59), fill=hx("E6D7B8"), width=4)
        # thưởng
        sticker(img, (240, 1060, W - 240, 1180), DARK, DARK_L, r=60, ink=8, lift=8)
        coin(img, 360, 1115, 52)
        text(img, (W / 2 + 60, 1112), "+150", font(TITLE, 84), YEL, 7, 6)
        sparkle(img, 300, 1065, 26)
        sparkle(img, W - 280, 1150, 18)
    if stage >= 4:
        sticker_circle(img, (250, 1450), 95, BLU, BLU_L)
        retry_icon(img, 250, 1444, 44)
        button(img, (390, 1370, 930, 1530), YEL, YEL_L, "NEXT", font(TITLE, 92), glow=True)
        ImageDraw.Draw(img).text((W / 2, 1640), "TAP TO SKIP", font=font(BODY, 34), fill=(255, 255, 255, 150), anchor="mm")
    return phone_frame(img)


# ---------- B: maitrithanh · huy chương reveal ----------
def mock_b():
    img = background(dim=0.3)
    rays(img, (W / 2, 820), n=20, alpha=60, rot=9, col=(255, 248, 210))
    confetti(img, 7, 90, (0, 150, W, 1250))
    # thanh trên: nút home
    sticker_circle(img, (110, 120), 62, BLU, BLU_L, ink=8, lift=8)
    home_icon(img, 110, 118, 32)
    rotated_text(img, (W / 2, 330), "GREAT HUNT!", font(TITLE, 120), -4, YEL, 11, 11)
    # huy chương
    c = (W / 2, 800)
    sticker_circle(img, c, 250, hx("FFB21E"), hx("D9931A"), ink=12, lift=16)
    sticker_circle(img, c, 195, BONE, BONE_L, ink=10, lift=0)
    animal(img, c[0], c[1] + 70, 230, "deer")
    for k, (x, y, r, rot) in enumerate([(c[0] - 210, 560, 78, -20), (c[0], 520, 96, 0), (c[0] + 210, 560, 78, 20)]):
        star(img, x, y, r, rot=rot)
    # các con đã hạ
    for i, kind in enumerate(["deer", "horse", "deer"]):
        x = W / 2 + (i - 1) * 230
        sticker_circle(img, (x, 1190), 92, BONE, BONE_L, ink=9, lift=10)
        animal(img, x, 1205, 110, kind)
        check(img, x + 68, 1125, 34)
    button(img, (240, 1400, 840, 1570), GRN, GRN_L, "NEXT", font(TITLE, 96), glow=True)
    button(img, (330, 1630, 750, 1750), YEL, YEL_L, "REPLAY", font(TITLE, 62))
    return phone_frame(img)


# ---------- C: game-feel · tối giản trên cảnh ----------
def mock_c():
    img = background(blur=2, dim=0.0)
    vig = layer()
    dv = ImageDraw.Draw(vig)
    for i in range(40):
        a = int(150 * (i / 40) ** 1.6)
        dv.rectangle((0, H - 900 + i * 22, W, H), fill=(30, 18, 10, 6))
    comp(img, vig)
    # thẻ đếm thú trên cùng (đã có trong HUD) — đầy, nảy
    sticker(img, (W / 2 - 170, 70, W / 2 + 170, 190), DARK, DARK_L, r=60, ink=8, lift=8)
    paw(img, W / 2 - 80, 128, 64)
    text(img, (W / 2 + 50, 126), "3/3", font(BODY, 66), WHITE, 6, 5)
    # tiền bay về góc
    sticker(img, (W - 300, 70, W - 40, 170), DARK, DARK_L, r=50, ink=8, lift=8)
    coin(img, W - 245, 120, 38)
    text(img, (W - 130, 118), "650", font(BODY, 54), YEL, 5, 4)
    rnd = random.Random(2)
    for k in range(7):
        t = k / 7
        x = W / 2 + 230 + (W - 245 - W / 2 - 230) * t + rnd.uniform(-60, 60) * (1 - t)
        y = 900 - (900 - 140) * (t ** 0.8) + rnd.uniform(-30, 30) * (1 - t)
        coin(img, x, y, int(34 - 10 * t))
    rotated_text(img, (W / 2, 520), "YOU WIN!", font(TITLE, 150), -6, YEL, 12, 12)
    for k, (x, y, r, rot) in enumerate([(W / 2 - 200, 760, 92, -16), (W / 2, 720, 118, 0), (W / 2 + 200, 760, 92, 16)]):
        star(img, x, y, r, rot=rot)
    for (x, y, r) in [(250, 640, 30), (840, 650, 24), (330, 860, 20), (770, 870, 28)]:
        sparkle(img, x, y, r)
    sticker(img, (W / 2 - 170, 900, W / 2 + 170, 990), RED, RED_L, r=45, ink=8, lift=8)
    text(img, (W / 2, 942), "PERFECT!", font(BODY, 50), WHITE, 5, 4)
    button(img, (290, 1560, 790, 1720), YEL, YEL_L, "NEXT", font(TITLE, 92), glow=True)
    sticker_circle(img, (150, 1640), 70, BLU, BLU_L, ink=8, lift=9)
    retry_icon(img, 150, 1635, 32)
    return phone_frame(img)


# ---------- D: thua (ahmed1921: lạnh hơn, chậm hơn) ----------
def mock_d():
    img = background(lose=True, dim=0.4)
    sticker(img, (130, 420, W - 130, 1230), hx("E9EEF5"), hx("C3CCDA"), r=44, ink=11, lift=14)
    sticker(img, (W / 2 - 300, 340, W / 2 + 300, 490), hx("6E86A8"), hx("51678A"), r=30, ink=11, lift=12)
    text(img, (W / 2, 410), "OH NO!", font(TITLE, 100), WHITE, 9, 8)
    # ống đạn rỗng
    for i in range(3):
        x = W / 2 + (i - 1) * 90
        bullet(img, x, 640, 120)
        lay = layer()
        ImageDraw.Draw(lay).rounded_rectangle((x - 30, 575, x + 30, 705), 25, fill=(233, 238, 245, 170))
        comp(img, lay)
    d = ImageDraw.Draw(img)
    d.line((W / 2 - 170, 560, W / 2 + 170, 720), fill=RED, width=22)
    text(img, (W / 2, 800), "NO BULLETS LEFT!", font(BODY, 62), hx("51678A"), 0, 0)
    # tiến độ gần xong
    x0, x1, y = 230, W - 230, 920
    paw(img, 180, y, 56, hx("6E86A8"))
    d.rounded_rectangle((x0, y - 34, x1, y + 34), 34, fill=INK)
    d.rounded_rectangle((x0 + 8, y - 26, x1 - 8, y + 26), 28, fill=hx("C3CCDA"))
    d.rounded_rectangle((x0 + 8, y - 26, x0 + 8 + (x1 - x0 - 16) * 2 / 3, y + 26), 28, fill=YEL)
    text(img, (x1 + 70, y), "2/3", font(BODY, 52), WHITE, 6, 4)
    sticker(img, (190, 1020, W - 190, 1150), WHITE, hx("DDE3EC"), r=36, ink=7, lift=6, band=False)
    target(img, 270, 1085, 36)
    d.text((330, 1085), "TIP: AIM FOR THE HEAD", font=font(BODY, 42), fill=hx("51678A"), anchor="lm")
    button(img, (210, 1360, 870, 1530), YEL, YEL_L, "TRY AGAIN", font(TITLE, 86))
    sticker_circle(img, (W / 2, 1680), 66, BLU, BLU_L, ink=8, lift=8)
    home_icon(img, W / 2, 1678, 32)
    return phone_frame(img)


def sheet(items, title, path, cell=(540, 960)):
    pad, top, cap = 40, 120, 130
    cw, ch = cell
    out = Image.new("RGB", (pad + len(items) * (cw + pad), top + ch + cap + pad), hx("F5EEDF")[:3])
    d = ImageDraw.Draw(out)
    d.text((pad, 60), title, font=font("seguibl.ttf", 54), fill=INK[:3], anchor="lm")
    for i, (im, head, sub) in enumerate(items):
        x = pad + i * (cw + pad)
        sm = im.resize(cell, Image.LANCZOS)
        sh = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        ImageDraw.Draw(sh).rounded_rectangle((0, 0, cw - 1, ch - 1), 36, fill=(59, 36, 20, 90))
        out.paste(sh.filter(ImageFilter.GaussianBlur(10)), (x + 6, top + 12), sh.filter(ImageFilter.GaussianBlur(10)))
        out.paste(sm, (x, top), sm)
        d.text((x + 4, top + ch + 40), head, font=font("segoeuib.ttf", 34), fill=INK[:3], anchor="lm")
        d.text((x + 4, top + ch + 88), sub, font=font("segoeuib.ttf", 26), fill=hx("7A6048")[:3], anchor="lm")
    out.save(path)
    print(path, out.size)


def main():
    os.makedirs(OUT, exist_ok=True)
    a, b, c, dd = mock_a(), mock_b(), mock_c(), mock_d()
    for name, im in [("A_ahmed1921_card", a), ("B_maitrithanh_medal", b), ("C_gamefeel_minimal", c), ("D_lose_ahmed1921", dd)]:
        im.save(os.path.join(OUT, name + ".png"))
    sheet([(a, "A · ahmed1921 mobile-game-ui", "ribbon + sao + bảng số + thưởng"),
           (b, "B · maitrithanh game-ui", "huy chương reveal + thú đã hạ"),
           (c, "C · game-feel (tối giản)", "không bảng, chữ + sao trên cảnh"),
           (dd, "D · thua (ahmed1921)", "lạnh, chậm, mẹo + TRY AGAIN")],
          "Result screen — 3 kiểu thắng + 1 kiểu thua", os.path.join(OUT, "result_styles.png"))
    seq = [(mock_a(s), f"{k}", sub) for s, k, sub in
           [(1, "0.0 s  ribbon rơi xuống", "đóng băng game, tia sáng + confetti"),
            (2, "0.3–0.9 s  sao đóng dấu", "từng sao, scale 2.4 → 1, cách 250 ms"),
            (3, "1.0 s  số đếm lên", "dòng số 400–800 ms, thưởng bật ra"),
            (4, "1.6 s  nút tới cuối", "NEXT thở nhẹ; chạm = bỏ qua")]]
    sheet(seq, "Kiểu A — thứ tự xuất hiện (theo ahmed1921 motion-and-vfx)", os.path.join(OUT, "A_sequence.png"))


if __name__ == "__main__":
    main()
