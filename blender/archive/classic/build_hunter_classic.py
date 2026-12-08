"""
build_hunter.py — Dựng toàn bộ nhân vật Thợ Săn (mesh + material + armature + skin weights).

Chạy:
    blender --background --python blender/scripts/build_hunter.py
hoặc mở trong tab Scripting của Blender rồi Run Script.

Script idempotent: xoá object / mesh / material / armature cũ cùng tên rồi dựng lại.
Khi chạy --background, kết quả được lưu vào blender/hunter.blend.

Quy ước (theo CLAUDE.md): mét, Z lên, nhân vật nhìn về −Y, T-pose, đáy chân ở Z = 0.
Lưu ý tên xương: theo chuẩn Blender/Unity, phía X dương là bên TRÁI của nhân vật (.L)
vì nhân vật nhìn về −Y. Bộ phận đối xứng được dựng ở X dương rồi lật qua X = 0.
"""

import bpy
import bmesh
import math
import random
import sys
from pathlib import Path
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

# ---------------------------------------------------------------------------
# Thiết lập
# ---------------------------------------------------------------------------
WITH_GLASSES = True          # đặt False để bỏ kính
TRIM_HIDDEN = True           # xoá mặt đỉnh đầu nằm hẳn dưới mũ tóc (tiết kiệm ~170 tris)
TUNIC_SMOOTH = True          # áo: False = mặt phẳng low-poly (kiểu da thú), True = mượt
RNG = random.Random(7)       # seed cố định → mỗi lần chạy ra cùng một kết quả

OBJ_NAME = "Hunter"
RIG_NAME = "Hunter_Rig"
ARM_DATA_NAME = "Hunter_Armature"

MATERIALS = [  # tên, hex sRGB
    ("M_Skin", "A57856"),        # sáng hơn màu áo (M_Fur) một chút
    ("M_Hair", "1F1A17"),
    ("M_Fur", "7A6248"),
    ("M_FurDark", "4A3A2A"),
    ("M_Leather", "3B2A1C"),
    ("M_Bone", "EFE6D2"),
    ("M_Lens", "262C33"),        # tròng kính râm (bóng)
]
ROUGHNESS = {"M_Lens": 0.15}     # mặc định 0.6
MAT_INDEX = {name: i for i, (name, _) in enumerate(MATERIALS)}
PALETTE_CELLS = 8            # ảnh bảng màu 8×1 px (UV mỗi bộ phận trỏ vào ô màu của nó)


def project_root() -> Path:
    try:
        p = Path(__file__).resolve()
        if p.parent.name == "scripts":
            return p.parents[2]
    except NameError:
        pass
    if bpy.data.filepath:
        return Path(bpy.data.filepath).resolve().parents[1]
    return Path.cwd()


ROOT = project_root()

# ---------------------------------------------------------------------------
# Tiện ích toán học / bmesh
# ---------------------------------------------------------------------------
def T(loc):
    return Matrix.Translation(Vector(loc))


def S(dims):
    return Matrix.Diagonal((dims[0], dims[1], dims[2], 1.0))


def R(deg, axis):
    return Matrix.Rotation(math.radians(deg), 4, axis)


def ramp(v, a, b):
    """0 khi v<=a, 1 khi v>=b, tuyến tính ở giữa."""
    return min(1.0, max(0.0, (v - a) / (b - a)))


def uv_sphere(u, v, matrix):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=0.5, matrix=matrix)
    return bm


def cube(matrix, bevel=0.0, segments=1):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0, matrix=matrix)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.verts[:] + bm.edges[:], offset=bevel,
                        segments=segments, profile=0.5, affect='EDGES', clamp_overlap=True)
    return bm


def tube(bm, sections, segments, matrix=Matrix(), cap_start=False, cap_end=False, phase=0.0):
    """Ống dọc trục Z cục bộ. sections = [(z, rx, ry), ...]. Trả về danh sách các vòng đỉnh.
    Có thể đặt nhiều vòng sát nhau để tạo edge loop (vd. 3 loop ở khuỷu tay / đầu gối)."""
    rings = []
    for z, rx, ry in sections:
        ring = []
        for i in range(segments):
            a = 2 * math.pi * i / segments + phase
            ring.append(bm.verts.new(matrix @ Vector((rx * math.cos(a), ry * math.sin(a), z))))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
    if cap_start:
        bm.faces.new(list(reversed(rings[0])))
    if cap_end:
        bm.faces.new(rings[-1])
    return rings


def pyramid(bm, segments, radius, height, matrix, base=True):
    """Hình nón (Cone) đáy tại z=0, đỉnh tại z=height theo trục Z cục bộ. base=False: bỏ mặt đáy (bị che)."""
    ring = [bm.verts.new(matrix @ Vector((radius * math.cos(2 * math.pi * i / segments),
                                          radius * math.sin(2 * math.pi * i / segments), 0.0)))
            for i in range(segments)]
    apex = bm.verts.new(matrix @ Vector((0.0, 0.0, height)))
    for i in range(segments):
        bm.faces.new((ring[i], ring[(i + 1) % segments], apex))
    if base:
        bm.faces.new(list(reversed(ring)))


def bridge_rings(bm, rings, closed=True):
    """Nối các vòng đỉnh liên tiếp (cùng số đỉnh, xếp ngược chiều kim đồng hồ nhìn từ +Z) thành dải quad."""
    faces = []
    for r0, r1 in zip(rings, rings[1:]):
        n = len(r0)
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            faces.append(bm.faces.new((r0[i], r0[j], r1[j], r1[i])))
    return faces


def oval_ring(bm, cx, cy, z, rx, ry_front, ry_back, segments, phase=0.0):
    """Vòng đỉnh quanh (cx, cy) ở độ cao z; nửa trước (−Y) và nửa sau (+Y) có độ sâu khác nhau."""
    ring = []
    for i in range(segments):
        a = 2 * math.pi * i / segments + phase
        s = math.sin(a)
        ring.append(bm.verts.new((cx + rx * math.cos(a), cy + (ry_back if s > 0 else ry_front) * s, z)))
    return ring


def torus(bm, major_r, minor_r, major_segs, minor_segs, matrix):
    grid = []
    for i in range(major_segs):
        u = 2 * math.pi * i / major_segs
        row = []
        for j in range(minor_segs):
            v = 2 * math.pi * j / minor_segs
            p = Vector(((major_r + minor_r * math.cos(v)) * math.cos(u),
                        (major_r + minor_r * math.cos(v)) * math.sin(u),
                        minor_r * math.sin(v)))
            row.append(bm.verts.new(matrix @ p))
        grid.append(row)
    for i in range(major_segs):
        i2 = (i + 1) % major_segs
        for j in range(minor_segs):
            j2 = (j + 1) % minor_segs
            bm.faces.new((grid[i][j], grid[i2][j], grid[i2][j2], grid[i][j2]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])


def mirror_x(bm):
    """Lật qua X = 0 (tương đương scale X −1 + apply) rồi đảo pháp tuyến cho đúng hướng."""
    for v in bm.verts:
        v.co.x = -v.co.x
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])


def double_sided(bm, faces):
    """Nhân bản mặt và đảo pháp tuyến → nhìn được cả mặt trong (Unity cull backface)."""
    ret = bmesh.ops.duplicate(bm, geom=list(faces))
    new_faces = [g for g in ret["geom"] if isinstance(g, bmesh.types.BMFace)]
    bmesh.ops.reverse_faces(bm, faces=new_faces)


def face_away_from(bm, center):
    """Lật các mặt đang quay vào `center` (mảnh mỏng ốp lên đầu: tròng kính, râu)."""
    bm.normal_update()
    for f in bm.faces:
        if f.normal.dot(f.calc_center_median() - center) < 0:
            f.normal_flip()


# ---------------------------------------------------------------------------
# Skin weights (gán theo bộ phận + vị trí → kết quả ổn định, không phụ thuộc bone heat)
# ---------------------------------------------------------------------------
def side(co):
    return ".L" if co.x >= 0 else ".R"


def _scale_add(w, k, extra):
    w = {n: x * (1 - k) for n, x in w.items()}
    for n, x in extra.items():
        w[n] = w.get(n, 0.0) + x
    return w


def w_const(bone):
    return lambda co: {bone: 1.0}


def w_side(bone):
    return lambda co: {bone + side(co): 1.0}


def w_torso(co):
    z = co.z
    hips = 1 - ramp(z, 0.56, 0.68)
    chest = ramp(z, 0.72, 0.84)
    w = {"Hips": hips, "Spine": max(0.0, 1 - hips - chest), "Chest": chest}
    sh = ramp(abs(co.x), 0.12, 0.20) * ramp(z, 0.86, 0.95) * 0.5
    if sh > 0:
        w = _scale_add(w, sh, {"Shoulder" + side(co): sh})
    return w


def w_clothing(co):
    """Áo / đai: theo thân; vạt dưới eo chia dần cho đùi trái/phải để bước chân không xé áo."""
    w = w_torso(co)
    t = ramp(0.52 - co.z, 0.0, 0.16) * (0.65 if co.y <= 0 else 0.35)
    if t > 0:
        left = ramp(co.x, -0.08, 0.08)
        w = _scale_add(w, t, {"UpperLeg.L": t * left, "UpperLeg.R": t * (1 - left)})
    return w


def w_neck(co):
    c = 1 - ramp(co.z, 0.93, 0.98)
    return {"Chest": c, "Neck": 1 - c}


def w_leg(co):
    s = side(co)
    u = ramp(co.z, 0.25, 0.31)              # 3 loop đầu gối: 0.25 / 0.28 / 0.31
    w = {"UpperLeg" + s: u, "LowerLeg" + s: 1 - u}
    hp = ramp(co.z, 0.47, 0.56) * 0.5
    if hp > 0:
        w = _scale_add(w, hp, {"Hips": hp})
    ft = ramp(0.08 - co.z, 0.0, 0.05) * 0.5
    if ft > 0:
        w = _scale_add(w, ft, {"Foot" + s: ft})
    return w


def w_arm(co):
    s, x = side(co), abs(co.x)
    u = ramp(x, 0.36, 0.42)                 # 3 loop khuỷu tay: 0.36 / 0.39 / 0.42
    w = {"UpperArm" + s: 1 - u, "LowerArm" + s: u}
    sh = (1 - ramp(x, 0.17, 0.25)) * 0.5
    if sh > 0:
        w = _scale_add(w, sh, {"Shoulder" + s: sh})
    hd = ramp(x, 0.57, 0.62) * 0.5
    if hd > 0:
        w = _scale_add(w, hd, {"Hand" + s: hd})
    return w


def w_glove(co):
    s = side(co)
    f = ramp(abs(co.x), 0.64, 0.70)
    return {"Hand" + s: 1 - f, "Fingers" + s: f}


def w_bracelet(co):
    s = side(co)
    return {"LowerArm" + s: 0.7, "Hand" + s: 0.3}


# ---------------------------------------------------------------------------
# Các bộ phận
# ---------------------------------------------------------------------------
PARTS = []  # (tên, bmesh, material, smooth: True / False / "auto" (giữ cạnh gãy), weight_rule, check_normals)


def add(name, bm, mat, smooth, rule, check=True):
    PARTS.append((name, bm, mat, smooth, rule, check))


def add_mirrored(name, builder, mat, smooth, rule, check=True):
    add(name + ".L", builder(), mat, smooth, rule, check)
    bm = builder()
    mirror_x(bm)
    add(name + ".R", bm, mat, smooth, rule, check)


# --- Cơ thể ------------------------------------------------------------------
# Đầu: elip tròn theo phương ngang (bán kính 0.30), cao 0.69 — kính và râu bám theo đúng các hàm dưới đây
HEAD_CENTER = Vector((0, 0, 1.32))
HEAD_R, HEAD_RZ = 0.30, 0.345


def head_rho(z):
    """Bán kính mặt cắt ngang của đầu ở độ cao z."""
    t = (z - HEAD_CENTER.z) / HEAD_RZ
    return HEAD_R * math.sqrt(max(0.0, 1.0 - t * t))


def face_point(phi, z, off):
    """Điểm cách mặt đầu `off` theo phương ngang ở độ cao z; phi = 0 chính diện (−Y), phi > 0 vòng sang +X."""
    r = head_rho(z) + off
    return Vector((r * math.sin(phi), -r * math.cos(phi), z))


def head_surface(phi, theta, off=0.0):
    """(điểm, pháp tuyến) trên đầu theo kinh độ phi, vĩ độ theta (0 = ngang tâm đầu, âm = xuống cằm)."""
    c = math.cos(theta)
    p = Vector((HEAD_R * c * math.sin(phi), -HEAD_R * c * math.cos(phi), HEAD_RZ * math.sin(theta)))
    n = Vector((p.x / HEAD_R ** 2, p.y / HEAD_R ** 2, p.z / HEAD_RZ ** 2)).normalized()
    return HEAD_CENTER + p + n * off, n


def head_project(q, off=0.0):
    """Chiếu điểm q (sát mặt đầu) lên mặt elip rồi đẩy ra `off` theo pháp tuyến."""
    d = Vector((q.x / HEAD_R, q.y / HEAD_R, (q.z - HEAD_CENTER.z) / HEAD_RZ)).normalized()
    return head_surface(math.atan2(d.x, -d.y), math.asin(max(-1.0, min(1.0, d.z))), off)[0]


def build_head():
    bm = uv_sphere(24, 12, T(HEAD_CENTER) @ S((2 * HEAD_R, 2 * HEAD_R, 2 * HEAD_RZ)))
    if TRIM_HIDDEN:   # đỉnh đầu (z > 1.48) bị mũ tóc + gờ trong che kín
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(v.co.z > 1.48 for v in f.verts)],
                         context='FACES')
    return bm


def build_neck():
    bm = bmesh.new()
    tube(bm, [(0.0, 0.06, 0.06), (0.1, 0.06, 0.06)], 12, T((0, 0, 0.93)))
    return bm


# --- Thân: mặt cắt ngang đổi dần theo chiều cao → ngực, lưng, eo, hông ----------------
# Mọi thứ khoác lên thân (áo, dải vắt vai, đai, vòng cổ) đều tính từ cùng hàm này nên luôn ôm khít.
# (z, nửa rộng X, độ sâu phía trước −Y, độ sâu phía sau +Y, số mũ superellipse: 2 = elip, lớn hơn = vuông hơn)
BODY_ROWS = [
    (0.500, 0.150, 0.090, 0.118, 2.6),   # hông, mông nhô ra sau
    (0.630, 0.135, 0.088, 0.078, 2.5),   # eo thắt (đai lưng nằm đây): lưng dưới võng vào
    (0.730, 0.160, 0.114, 0.096, 2.8),   # sườn, chân ngực
    (0.810, 0.186, 0.146, 0.122, 3.0),   # ngực ưỡn, bả vai
    (0.870, 0.196, 0.140, 0.128, 3.0),   # ngực trên, nách
    (0.930, 0.200, 0.112, 0.112, 3.2),   # vai (tay mọc ra ở z 0.885–0.955)
    (0.970, 0.168, 0.078, 0.084, 3.0),   # đỉnh vai
    (1.000, 0.050, 0.044, 0.048, 2.2),   # chân cổ (nằm trong ống cổ)
]
BODY_BOTTOM = 0.47


def body_params(z):
    rows = BODY_ROWS
    if z <= rows[0][0]:
        return rows[0][1:]
    for r0, r1 in zip(rows, rows[1:]):
        if z <= r1[0]:
            t = (z - r0[0]) / (r1[0] - r0[0])
            return tuple(p + (q - p) * t for p, q in zip(r0[1:], r1[1:]))
    return rows[-1][1:]


def bump(v, center, half):
    t = max(0.0, 1.0 - abs(v - center) / half)
    return t * t * (3 - 2 * t)


def body_point(theta, z, grow=0.0):
    """Điểm trên mặt thân ở độ cao z, góc theta (0 = +X, π/2 = lưng +Y, 3π/2 = ngực −Y), nở ra thêm grow."""
    a, f, b, n = body_params(z)
    c, s = math.cos(theta), math.sin(theta)
    x = (a + grow) * math.copysign(abs(c) ** (2 / n), c)
    y = ((b if s > 0 else f) + grow) * math.copysign(abs(s) ** (2 / n), s)
    # rãnh xương ức giữa hai bầu ngực / rãnh sống lưng giữa hai bả vai (chỉ trên da, áo phủ qua)
    k = max(0.0, 1.0 - grow / 0.01) * math.exp(-(x / 0.05) ** 2)
    if s < 0:
        y *= 1 - 0.09 * bump(z, 0.82, 0.07) * k
    else:
        y *= 1 - 0.07 * bump(z, 0.81, 0.12) * k
    return x, y


def body_inside(p, grow=0.0):
    x, y, z = p
    if not (BODY_BOTTOM <= z <= BODY_ROWS[-1][0]):
        return False
    a, f, b, n = body_params(z)
    return (abs(x) / (a + grow)) ** n + (abs(y) / ((b if y > 0 else f) + grow)) ** n <= 1.0


def body_surface(origin, direction, grow=0.0, reach=0.6):
    """Điểm ra khỏi thân (+grow) theo tia từ origin (nằm trong thân)."""
    lo, hi = 0.0, reach
    for _ in range(40):
        mid = (lo + hi) / 2
        if body_inside(origin + direction * mid, grow):
            lo = mid
        else:
            hi = mid
    return origin + direction * lo


TORSO_SEGS = 16


def build_torso():
    bm = bmesh.new()
    rings = [[bm.verts.new((*body_point(2 * math.pi * k / TORSO_SEGS, z), z)) for k in range(TORSO_SEGS)]
             for z, *_ in BODY_ROWS]
    bridge_rings(bm, rings)
    tip = bm.verts.new((0, 0.01, BODY_BOTTOM))          # đáy chụm (váy che)
    for i in range(TORSO_SEGS):
        bm.faces.new((rings[0][(i + 1) % TORSO_SEGS], rings[0][i], tip))
    return bm                                         # đỉnh để hở: nằm trong ống cổ + đầu


# --- Chân: đùi to, gối nhô, bắp chân (dưới xà cạp), cổ chân nhỏ ---------------------
LEG_X = 0.08
LEG_RINGS = [  # (z, bán kính ngang, sâu trước, sâu sau); 3 loop gối 0.25 / 0.28 / 0.31
    (0.05, 0.038, 0.038, 0.040),
    (0.25, 0.048, 0.047, 0.050),
    (0.28, 0.051, 0.055, 0.050),             # xương bánh chè nhô ra trước
    (0.31, 0.050, 0.051, 0.051),
    (0.44, 0.060, 0.061, 0.062),
    (0.56, 0.064, 0.064, 0.068),
]


def build_leg():
    bm = bmesh.new()
    bridge_rings(bm, [oval_ring(bm, LEG_X, 0, z, rx, rf, rb, 12) for z, rx, rf, rb in LEG_RINGS])
    return bm


def build_arm():
    bm = bmesh.new()
    # trục Z cục bộ xoay 90° quanh Y → chạy dọc +X; z cục bộ = X thế giới; (x, bán kính đứng, bán kính sâu)
    # bắp tay Ø ~0.09 → khuỷu (3 loop) → cẳng tay → cổ tay Ø 0.066 (nằm trong găng)
    tube(bm, [(0.16, 0.047, 0.045), (0.36, 0.043, 0.042), (0.39, 0.041, 0.041), (0.42, 0.042, 0.041),
              (0.63, 0.033, 0.033)], 12, T((0, 0, 0.92)) @ R(90, 'Y'))
    return bm


def build_glove():
    return uv_sphere(14, 8, T((0.67, 0, 0.92)) @ S((0.16, 0.13, 0.09)))


THUMB_MATRIX = T((0.63, -0.07, 0.92)) @ R(-30, 'Z') @ S((0.05, 0.09, 0.05))


def build_thumb():
    return uv_sphere(10, 5, THUMB_MATRIX)


def build_foot():
    bm = uv_sphere(12, 5, T((0.08, -0.03, 0.036)) @ S((0.13, 0.19, 0.072)))
    for v in bm.verts:                       # mũi chân bè ra, gót gọn lại
        t = ramp(-0.03 - v.co.y, -0.06, 0.09)
        v.co.x = LEG_X + (v.co.x - LEG_X) * (0.88 + 0.26 * t)
    return bm


# --- Kính râm ôm mặt (kiểu 😎): gọng trên dày, tròng cong bọc sang hai bên, càng kính luồn dưới tóc ---
# Dựng nửa +X rồi lật. Mọi điểm tính theo mặt đầu (face_point) nên kính luôn cách mặt đều.
GLASS_TOP = 1.392                  # mép trên gọng: thẳng ngang quanh đầu, ngay dưới mái tóc
GLASS_BAR = 0.034                  # gọng trên dày
LENS_PHI = (0.075, 1.22)           # tròng: từ sát sống mũi (~4°) vòng tới ~70°
LENS_COLS = 6
LENS_DEPTH = 0.100                 # tròng sâu nhất dưới gọng
LENS_OFF = 0.017                   # tròng cách mặt
BAR_OFF = (0.006, 0.024)           # gọng: mép sau / mặt trước cách mặt → gọng nhô trước tròng 7 mm
TEMPLE = [(1.50, 1.382, 0.014, 0.004, 0.016),   # càng kính (phi, z giữa, dày, mép sau, mặt trước)
          (1.85, 1.386, 0.011, 0.002, 0.013)]   # → khuất dưới mép tóc
RIM_W, RIM_BACK = 0.007, 0.006     # viền quanh đáy tròng: rộng, lùi về sát mặt


def lens_phis():
    a, b = LENS_PHI
    return [a + (b - a) * k / LENS_COLS for k in range(LENS_COLS + 1)]


def bar_bottom(phi):
    """Mép dưới gọng trên, cong lên một chút ở sống mũi."""
    return GLASS_TOP - GLASS_BAR + 0.008 * (1 - ramp(phi, 0.0, LENS_PHI[0]))


def lens_depth(u):
    """Độ sâu tròng (tỉ lệ LENS_DEPTH) theo u: 0 = sát mũi, 1 = thái dương — đáy tròn kiểu chữ D, sâu nhất lệch về mũi."""
    w = u / 0.8 if u < 0.4 else 0.5 + (u - 0.4) / 1.2
    return 0.22 + 0.78 * max(0.0, math.sin(math.pi * w)) ** 0.75


def lens_point(u, v, off):
    """Điểm trên tròng: u 0..1 từ mũi ra thái dương, v 0..1 từ mép trên (khuất trong gọng) xuống đáy tròng."""
    phi = LENS_PHI[0] + (LENS_PHI[1] - LENS_PHI[0]) * u
    top = bar_bottom(phi) + 0.006
    bottom = GLASS_TOP - GLASS_BAR - LENS_DEPTH * lens_depth(u)
    return face_point(phi, top + (bottom - top) * v, off)


def surface_coords(p):
    """(phi, z) của một điểm quanh đầu."""
    return math.atan2(p.x, -p.y), p.z


def build_glasses_bar():
    """Gọng trên + càng kính: dải 3 mặt (trên, trước, dưới; mặt sau áp vào trán) từ sống mũi vòng ra sau thái dương."""
    bm = bmesh.new()
    stations = [(phi, bar_bottom(phi), GLASS_TOP, *BAR_OFF) for phi in [0.0] + lens_phis()]
    stations += [(phi, zc - th / 2, zc + th / 2, ob, of) for phi, zc, th, ob, of in TEMPLE]
    profs = [[bm.verts.new(face_point(phi, z, o)) for z, o in ((zt, ob), (zt, of), (zb, of), (zb, ob))]
             for phi, zb, zt, ob, of in stations]       # [sau-trên, trước-trên, trước-dưới, sau-dưới]
    for a, b in zip(profs, profs[1:]):
        bm.faces.new((a[1], b[1], b[0], a[0]))          # mặt trên
        bm.faces.new((a[2], b[2], b[1], a[1]))          # mặt trước
        bm.faces.new((a[3], b[3], b[2], a[2]))          # mặt dưới
    return bm


def build_lens():
    bm = bmesh.new()
    rows = [[bm.verts.new(lens_point(k / LENS_COLS, v, LENS_OFF)) for k in range(LENS_COLS + 1)]
            for v in (0.0, 0.55, 1.0)]
    for r0, r1 in zip(rows, rows[1:]):
        for k in range(LENS_COLS):
            bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
    face_away_from(bm, HEAD_CENTER)
    return bm


def build_lens_rim():
    """Viền gọng quanh đáy tròng: dải vát từ mép tròng (nhô trước 1.5 mm) ra ngoài 7 mm và lùi về sát mặt."""
    bm = bmesh.new()
    n = LENS_COLS
    # đường biên (u, v): mép trong từ trên xuống, đáy từ mũi ra thái dương, mép ngoài từ dưới lên
    border = [(0.0, 0.0)] + [(k / n, 1.0) for k in range(n + 1)] + [(1.0, 0.0)]
    pts = [surface_coords(lens_point(u, v, LENS_OFF)) for u, v in border]
    flat = [Vector((phi * 0.31, z)) for phi, z in pts]      # trải phẳng: (cung ngang, z)
    front, back = [], []
    for i, (phi, z) in enumerate(pts):
        out = Vector((0.0, 0.0))
        for a, b in ((i - 1, i), (i, i + 1)):                # pháp tuyến bên phải chiều đi = hướng ra ngoài tròng
            if a >= 0 and b < len(flat):
                d = (flat[b] - flat[a]).normalized()
                out += Vector((d.y, -d.x))
        out.normalize()
        front.append(bm.verts.new(face_point(phi, z, LENS_OFF + 0.0015)))
        back.append(bm.verts.new(face_point(phi + out.x * RIM_W / 0.31, z + out.y * RIM_W, RIM_BACK)))
    for i in range(len(border) - 1):
        bm.faces.new((front[i], back[i], back[i + 1], front[i + 1]))
    return bm


def build_lens_glint():
    """Vệt sáng phản chiếu trên tròng: một vệt chéo dài + một vệt ngắn ở góc trên phía mũi, hai đầu vuốt nhọn."""
    bm = bmesh.new()
    for (u0, v0), (u1, v1), width, segs in (((0.14, 0.20), (0.36, 0.80), 0.022, 2),
                                            ((0.44, 0.16), (0.52, 0.44), 0.013, 1)):
        p0 = Vector(surface_coords(lens_point(u0, v0, LENS_OFF)))
        p1 = Vector(surface_coords(lens_point(u1, v1, LENS_OFF)))
        d = Vector(((p1.x - p0.x) * 0.31, p1.y - p0.y)).normalized()
        side = Vector((-d.y, d.x))                           # vuông góc vệt (cung, z)
        rows = []
        for i in range(segs + 1):
            t = i / segs
            phi, z = surface_coords(lens_point(u0 + (u1 - u0) * t, v0 + (v1 - v0) * t, LENS_OFF))
            h = width / 2 * math.sin(math.pi * (0.15 + 0.7 * t))
            rows.append([bm.verts.new(face_point(phi + k * side.x * h / 0.31, z + k * side.y * h, LENS_OFF + 0.0025))
                         for k in (-1, 1)])
        for r0, r1 in zip(rows, rows[1:]):
            bm.faces.new((r0[0], r0[1], r1[1], r1[0]))
    face_away_from(bm, HEAD_CENTER)
    return bm


# --- Râu quai nón lún phún: từng sợi mảnh mọc rải rác trong vùng quai hàm (tóc mai → dưới cằm) ---------
# Vùng râu theo (phi, theta), từ cằm (giữa) lên tóc mai: mép trong = phía má, mép ngoài = sau quai hàm / dưới cằm.
BEARD_IN = [(0.00, -0.76), (0.42, -0.72), (0.82, -0.60), (1.10, -0.45), (1.26, -0.28), (1.35, -0.10), (1.41, 0.10)]
BEARD_OUT = [(0.00, -1.20), (0.60, -1.12), (1.10, -0.98), (1.45, -0.78), (1.62, -0.52), (1.68, -0.22), (1.64, 0.10)]
STUBBLE_PER_SIDE = 20                  # số sợi mỗi bên (3 tris / sợi)
STUBBLE_EMBED = 0.007                  # chân sợi cắm sâu dưới da (mặt đầu low-poly lõm vào trong elip tới ~5 mm)


def beard_curve(pts, s):
    """Nội suy Catmull-Rom qua các điểm (phi, theta) cách đều theo s ∈ [0, 1].
    Điểm ảo trước cằm là ảnh đối xứng qua giữa mặt → đường biên hai bên nối nhau trơn."""
    n = len(pts) - 1
    x = s * n
    i = min(int(x), n - 1)
    t = x - i

    def at(k):
        if k < 0:
            return Vector((-pts[-k][0], pts[-k][1]))
        return Vector(pts[min(k, n)])
    p0, p1, p2, p3 = at(i - 1), at(i), at(i + 1), at(i + 2)
    return 0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                  + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3)


def build_stubble():
    """Râu lún phún: mỗi sợi là chóp nhọn 3 mặt rất mảnh, mọc xiên xuôi xuống theo mặt da (dưới cằm chĩa thẳng xuống),
    dài ngắn, hướng lệch ngẫu nhiên. Hai bên rải độc lập (không lật đối xứng); RNG riêng để không làm đổi tóc / áo."""
    rng = random.Random(11)
    bm = bmesh.new()
    down = Vector((0, 0, -1))
    for sign in (1, -1):
        for k in range(STUBBLE_PER_SIDE):
            s = min(0.97, ((k + rng.random()) / STUBBLE_PER_SIDE) ** 1.2)   # rải dọc quai hàm, dày hơn ở cằm
            t = 1.0 - 0.85 * rng.random() ** 1.7                    # dày hơn về phía mép quai hàm
            pi, ti = beard_curve(BEARD_IN, s)
            po, to = beard_curve(BEARD_OUT, s)
            p, n = head_surface(sign * (pi + (po - pi) * t), ti + (to - ti) * t)
            g = down - n * n.dot(down)                               # hướng xuôi xuống dọc mặt da
            g = g.normalized() if g.length > 1e-4 else Vector((0, -1, 0))
            tilt = math.radians(rng.uniform(40, 65))                 # sợi nằm xiên so với da
            d = n * math.cos(tilt) + g * math.sin(tilt) + n.cross(g) * rng.uniform(-0.3, 0.3)
            d.normalize()
            inside = STUBBLE_EMBED / max(0.3, d.dot(n))              # đoạn chìm dưới da (dọc theo sợi)
            visible = (0.030 - 0.012 * s) * rng.uniform(0.7, 1.2)   # cằm dài hơn tóc mai
            rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
            pyramid(bm, 3, rng.uniform(0.0028, 0.0036), visible + inside,
                    T(p - d * inside) @ rot @ R(rng.uniform(0, 120), 'Z'), base=False)
    return bm


# --- Tóc --------------------------------------------------------------------
HAIR_CENTER = Vector((0, 0.02, 1.40))
HAIR_RADII = (0.33, 0.33, 0.30)


def build_hair_cap():
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=8, radius=0.5)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -1e-4], context='VERTS')
    # gờ trong: gập mép vào phía đầu để không nhìn xuyên khe giữa tóc và đầu
    boundary = [e for e in bm.edges if e.is_boundary]
    ret = bmesh.ops.extrude_edge_only(bm, edges=boundary)
    for v in (g for g in ret["geom"] if isinstance(g, bmesh.types.BMVert)):
        v.co.x *= 0.84
        v.co.y *= 0.84
        v.co.z += 0.02
    # mép sau (+Y) thấp hơn mép trước
    for v in bm.verts:
        t = max(0.0, v.co.z / 0.5)
        back = (v.co.y / 0.5 + 1) / 2
        v.co.z -= 0.26 * back * back * (1 - t) ** 2
    bmesh.ops.transform(bm, matrix=T(HAIR_CENTER) @ S((0.66, 0.66, 0.6)), verts=bm.verts[:])
    for v in bm.verts:                       # Randomize ~0.02
        v.co += Vector((RNG.uniform(-1, 1), RNG.uniform(-1, 1), RNG.uniform(-1, 1))) * 0.011
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def build_spikes(hair_bm):
    """Gai cắm lên bề mặt THẬT của mũ tóc (raycast) để không bị chìm ở phần tóc sau đã hạ thấp."""
    bvh = BVHTree.FromBMesh(hair_bm)
    bm = bmesh.new()
    specs = []
    n = 10
    for i in range(n):                       # vòng gai quanh viền chỏm
        a = 2 * math.pi * (i + 0.5) / n + RNG.uniform(-0.12, 0.12)   # a = 0 → phía trước (−Y); lệch nửa bước để không có gai chĩa thẳng vào mặt
        back = (1 - math.cos(a)) / 2
        specs.append((a, math.radians(16 - 20 * back), 0.15 - 0.55 * back))
    specs += [(math.radians(155), math.radians(58), 0.5),    # 2 gai trên đỉnh, chĩa ra sau
              (math.radians(205), math.radians(58), 0.5)]
    for a, elev, tilt in specs:
        d = Vector((math.sin(a) * math.cos(elev), -math.cos(a) * math.cos(elev), math.sin(elev)))
        hit = bvh.ray_cast(HAIR_CENTER, d)[0]
        p = hit if hit is not None else HAIR_CENTER + Vector((d.x * HAIR_RADII[0], d.y * HAIR_RADII[1], d.z * HAIR_RADII[2]))
        axis = (d + Vector((0, 0, tilt))).normalized()
        axis = (axis + Vector((RNG.uniform(-1, 1), RNG.uniform(-1, 1), RNG.uniform(-1, 1))) * 0.12).normalized()
        base = p - axis * 0.045
        rot = axis.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        pyramid(bm, 6, 0.05, 0.18, T(base) @ rot @ R(RNG.uniform(0, 60), 'Z'), base=False)   # đáy chìm trong mũ
    return bm


# --- Áo da thú lệch vai -------------------------------------------------------
TUNIC_GROW = 0.013                           # áo dày hơn da 1.3 cm
HEM_Z, WAIST_Z = 0.34, 0.62                  # mép váy, eo (dưới đai)
TUNIC_LOW_ROWS = [HEM_Z, 0.46, WAIST_Z]      # váy: mép, giữa, eo
BELT_Z = (0.585, 0.65)                       # đai thắt ngang eo → ngực phồng trên đai, váy loe dưới đai
TUNIC_UPPER_T = [0.4, 0.75, 1.0]             # hàng trên đai: z = đỉnh đai + (mép trên − đỉnh đai) × t
SKIRT_FLARE = 0.24                           # vạt loe chữ A: mép dưới rộng hơn hông 24%


def tunic_point(theta, z, extra=0.0):
    """Mặt áo: trên eo bám theo thân (ngực, lưng); dưới eo là váy loe ra từ mặt cắt hông."""
    g = TUNIC_GROW + extra
    if z >= WAIST_Z:
        return body_point(theta, z, g)
    x, y = body_point(theta, max(z, BODY_ROWS[0][0]), g)
    f = 1.0 + SKIRT_FLARE * ((WAIST_Z - z) / (WAIST_Z - HEM_Z)) ** 1.3
    return x * f, y * f


def tunic_top_z(x):
    """Mép trên chéo: thấp dưới nách phải (−X → hở ngực phải), lên dần tới vai trái (+X) có dải vắt vai."""
    t = min(1.0, max(0.0, (x + 0.20) / 0.36))
    return 0.74 + 0.13 * t * t * (3 - 2 * t)


def tunic_rows(theta):
    """Độ cao các hàng đỉnh của áo ở cột theta (trước khi làm răng cưa / lệch ngẫu nhiên)."""
    top = tunic_top_z(body_point(theta, 0.80, TUNIC_GROW)[0])
    return TUNIC_LOW_ROWS + [BELT_Z[1] + (top - BELT_Z[1]) * t for t in TUNIC_UPPER_T]


def tunic_surface(theta, z, out=0.0):
    """Mặt áo đúng như lưới (nội suy thẳng giữa các hàng), đẩy ra ngoài thêm `out` — để đai, mảnh da bám vào."""
    rows = tunic_rows(theta)
    j = max(0, min(len(rows) - 2, next((i for i in range(len(rows) - 1) if z <= rows[i + 1]), len(rows) - 2)))
    t = (z - rows[j]) / (rows[j + 1] - rows[j])
    p0, p1 = Vector(tunic_point(theta, rows[j])), Vector(tunic_point(theta, rows[j + 1]))
    p = p0.lerp(p1, t)
    return p + p.normalized() * out


def build_tunic():
    bm = bmesh.new()
    N = 8                                    # 8 cột mỗi nửa → 16 quanh thân, 8 răng cưa
    # hàng: mép váy, giữa váy, eo (dưới đai), rồi 3 hàng chia theo mép trên chéo (mỗi cột cao thấp khác nhau)
    n_rows = len(TUNIC_LOW_ROWS) + len(TUNIC_UPPER_T)
    SLIT_ROWS = 2                            # 2 hàng dưới cùng tách trước/sau (xẻ hông)
    halves = {"back": [k * math.pi / N for k in range(N + 1)],
              "front": [math.pi + k * math.pi / N for k in range(N + 1)]}
    grids = {}
    for name, thetas in halves.items():
        grid = [[] for _ in range(n_rows)]
        for k, th in enumerate(thetas):
            for j, z in enumerate(tunic_rows(th)):
                row = grid[j]
                g = k if name == "back" else N + k
                x, y = tunic_point(th, z)
                if j == 0 and g % 2 == 1:
                    z -= 0.05                # mép rách răng cưa
                if j < SLIT_ROWS and k in (0, N):
                    y += (0.012 if name == "back" else -0.012) * (1.0 if j == 0 else 0.5)
                # da thú không phẳng: lệch ngẫu nhiên vài mm (mép váy lệch nhiều hơn)
                jz = 0.012 if j == 0 else 0.004
                x += RNG.uniform(-0.004, 0.004)
                y += RNG.uniform(-0.004, 0.004)
                z += RNG.uniform(-jz, jz)
                row.append(bm.verts.new((x, y, z)))
        for j in range(n_rows - 1):
            for k in range(N):
                bm.faces.new((grid[j][k], grid[j][k + 1], grid[j + 1][k + 1], grid[j + 1][k]))
        grids[name] = grid
    # hàn hai bên hông từ hàng SLIT_ROWS trở lên (bên dưới để hở = đường xẻ)
    targetmap = {}
    for j in range(SLIT_ROWS, n_rows):
        targetmap[grids["front"][j][N]] = grids["back"][j][0]   # cạnh +X
        targetmap[grids["front"][j][0]] = grids["back"][j][N]   # cạnh −X
    bmesh.ops.weld_verts(bm, targetmap=targetmap)
    # vạt dưới 2 mặt (nhìn từ dưới lên không bị thủng)
    double_sided(bm, [f for f in bm.faces if all(v.co.z < WAIST_Z + 0.01 for v in f.verts)])
    return bm


def build_strap():
    """Dải áo vắt qua vai +X: ôm theo mặt vai thật (tia từ trong thân ra), nối vạt trước với vạt sau."""
    bm = bmesh.new()
    segs, thick = 8, 0.014
    xs = (0.075, 0.165)
    rings = []
    for i in range(segs + 1):
        phi = -0.55 + (math.pi + 1.1) * i / segs          # trước-dưới → đỉnh vai → sau-dưới
        d = Vector((0, -math.cos(phi), math.sin(phi)))
        (i0, i1) = (body_surface(Vector((x, 0, 0.88)), d, 0.005) for x in xs)
        rings.append([bm.verts.new(i0), bm.verts.new(i1), bm.verts.new(i1 + d * thick), bm.verts.new(i0 + d * thick)])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(4):
            k2 = (k + 1) % 4
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


# --- Đai lưng -----------------------------------------------------------------
def build_belt():
    bm = bmesh.new()
    (z0, z1), segs = BELT_Z, 16
    # (z, độ nhô so với mặt áo); mép dưới bị áo che nên bỏ; mép trên lẹm vào trong áo để không hở khe
    profile = [(z0, 0.018), (z1, 0.018), (z1, -0.006)]
    rings = [[bm.verts.new((*tunic_surface(2 * math.pi * i / segs, z, out).xy, z)) for i in range(segs)]
             for z, out in profile]
    bridge_rings(bm, rings)
    return bm


def build_belt_flap():
    """Mảnh da thòng xuống từ đai ở hông trước bên +X, nằm ngoài vạt váy."""
    th, half_w, thick = -0.55, 0.035, 0.016
    corners = []
    for z in (BELT_Z[0] + 0.015, 0.44):
        x, y = tunic_surface(th, z, 0.010)
        p = Vector((x, y, z))
        out = Vector((x, y, 0)).normalized()
        side_dir = Vector((-out.y, out.x, 0))
        corners.append([p - side_dir * half_w, p + side_dir * half_w, out])
    bm = bmesh.new()
    vs = []
    for c0, c1, out in corners:
        for k in (0.0, 1.0):
            vs += [bm.verts.new(c0 + out * thick * k), bm.verts.new(c1 + out * thick * k)]
    # vs: [top: in0, in1, out0, out1, bottom: in0, in1, out0, out1]
    t, b = vs[:4], vs[4:]
    for quad in ((t[0], t[1], t[3], t[2]), (b[0], b[2], b[3], b[1]), (t[2], t[3], b[3], b[2]),
                 (t[1], t[0], b[0], b[1]), (t[0], t[2], b[2], b[0]), (t[3], t[1], b[1], b[3])):
        bm.faces.new(quad)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


# --- Chân: xà cạp, bàn chân ---------------------------------------------------
def build_legging():
    """Xà cạp quấn bắp chân: phồng ở bắp (phía sau), thắt ở cổ chân, mép trên răng cưa."""
    bm = bmesh.new()
    segs = 10
    rings = [oval_ring(bm, LEG_X, 0, z, rx, rf, rb, segs) for z, rx, rf, rb in
             ((0.035, 0.048, 0.050, 0.050), (0.14, 0.066, 0.060, 0.087), (0.25, 0.061, 0.062, 0.065))]
    for i, v in enumerate(rings[-1]):
        if i % 2 == 0:
            v.co.z += 0.035                  # mép trên răng cưa
    for ring in rings:
        for v in ring:
            v.co += Vector((RNG.uniform(-1, 1), RNG.uniform(-1, 1), RNG.uniform(-1, 1))) * 0.003
    bridge_rings(bm, rings[:2])
    top = bridge_rings(bm, rings[1:])
    double_sided(bm, top)                    # nhìn xuống khe giữa xà cạp và ống chân không bị thủng
    return bm


# --- Phụ kiện ---------------------------------------------------------------
NECK_TUBE = 0.011
NECK_SEGS = 12


def necklace_point(phi):
    """Vòng cổ: elip nghiêng (trước thấp trên ngực, hai bên sát chân cổ), đẩy ra nằm trên mặt da."""
    c = Vector((0, -0.02, 0.99))
    tilt = math.radians(50)
    lx, ly = 0.10 * math.sin(phi), -0.12 * math.cos(phi)
    p = c + Vector((lx, ly * math.cos(tilt), ly * math.sin(tilt)))
    if body_inside(p, NECK_TUBE):
        out = Vector((p.x, p.y, 0)).normalized()
        p = body_surface(Vector((0, 0, p.z)), out, NECK_TUBE)
    return p


def build_necklace():
    bm = bmesh.new()
    path = [necklace_point(2 * math.pi * i / NECK_SEGS) for i in range(NECK_SEGS)]
    rings = []
    for i, p in enumerate(path):
        tangent = (path[(i + 1) % NECK_SEGS] - path[i - 1]).normalized()
        n1 = tangent.cross(Vector((0, 0, 1))).normalized()
        n2 = tangent.cross(n1).normalized()
        rings.append([bm.verts.new(p + (n1 * math.cos(a) + n2 * math.sin(a)) * NECK_TUBE)
                      for a in (2 * math.pi * k / 3 for k in range(3))])
    for i in range(NECK_SEGS):
        r0, r1 = rings[i], rings[(i + 1) % NECK_SEGS]
        for k in range(3):
            k2 = (k + 1) % 3
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def build_teeth():
    bm = bmesh.new()
    for phi in (-0.32, 0.0, 0.32):
        p = necklace_point(phi)
        splay = -15 * (1 if phi > 0 else -1 if phi < 0 else 0)     # hai răng ngoài xoè ra
        m = T((p.x, p.y - 0.012, p.z - 0.006)) @ R(splay, 'Y') @ R(180, 'X') @ S((1.0, 0.67, 1.0))
        pyramid(bm, 4, 0.015, 0.05, m)
    return bm


def build_bracelet():
    bm = bmesh.new()
    torus(bm, 0.045, 0.012, 10, 3, T((-0.575, 0, 0.92)) @ R(90, 'Y'))   # cổ tay phải (−X)
    return bm


# ---------------------------------------------------------------------------
# Lắp ráp
# ---------------------------------------------------------------------------
def define_parts():
    PARTS.clear()
    add("Head", build_head(), "M_Skin", True, w_const("Head"))
    add("Neck", build_neck(), "M_Skin", True, w_neck)
    add("Torso", build_torso(), "M_Skin", True, w_torso)
    add_mirrored("Leg", build_leg, "M_Skin", True, w_leg)
    add_mirrored("Arm", build_arm, "M_Skin", True, w_arm)
    add_mirrored("Glove", build_glove, "M_Skin", True, w_glove)
    add_mirrored("Thumb", build_thumb, "M_Skin", True, w_side("Thumb"))
    add_mirrored("Foot", build_foot, "M_Skin", True, w_side("Foot"))
    if WITH_GLASSES:
        add_mirrored("GlassFrame", build_glasses_bar, "M_Hair", "auto", w_const("Head"), check=False)
        add_mirrored("Lens", build_lens, "M_Lens", True, w_const("Head"))
        add_mirrored("LensRim", build_lens_rim, "M_Hair", True, w_const("Head"), check=False)
        add_mirrored("LensGlint", build_lens_glint, "M_Bone", False, w_const("Head"), check=False)
    add("Stubble", build_stubble(), "M_Hair", False, w_const("Head"), check=False)
    hair = build_hair_cap()
    add("HairCap", hair, "M_Hair", False, w_const("Head"))
    add("HairSpikes", build_spikes(hair), "M_Hair", False, w_const("Head"), check=False)
    add("Tunic", build_tunic(), "M_Fur", TUNIC_SMOOTH, w_clothing, check=False)
    add("TunicStrap", build_strap(), "M_Fur", False, w_torso, check=False)
    add("Belt", build_belt(), "M_FurDark", False, w_clothing, check=False)
    add("BeltFlap", build_belt_flap(), "M_FurDark", False, w_clothing)
    add_mirrored("Legging", build_legging, "M_FurDark", True, w_side("LowerLeg"), check=False)
    add("Necklace", build_necklace(), "M_Leather", True, w_const("Chest"), check=False)
    add("Teeth", build_teeth(), "M_Bone", False, w_const("Chest"), check=False)
    add("Bracelet", build_bracelet(), "M_Leather", True, w_bracelet, check=False)


# Xương: (tên, head, tail, parent, connect, hướng roll)
CENTER_BONES = [
    ("Hips", (0, 0, 0.50), (0, 0, 0.62), None, False, (0, -1, 0)),
    ("Spine", (0, 0, 0.62), (0, 0, 0.76), "Hips", True, (0, -1, 0)),
    ("Chest", (0, 0, 0.76), (0, 0, 0.95), "Spine", True, (0, -1, 0)),
    ("Neck", (0, 0, 0.95), (0, 0, 1.03), "Chest", True, (0, -1, 0)),
    ("Head", (0, 0, 1.03), (0, 0, 1.62), "Neck", True, (0, -1, 0)),
]
_thumb_base = THUMB_MATRIX @ Vector((0, 0.5, 0))
_thumb_tip = THUMB_MATRIX @ Vector((0, -0.5, 0))
SIDE_BONES = [  # dựng cho bên +X (.L), tự lật sang .R
    ("Shoulder", (0.05, 0, 0.92), (0.18, 0, 0.92), "Chest", False, (0, 0, 1)),
    ("UpperArm", (0.18, 0, 0.92), (0.39, 0, 0.92), "Shoulder", True, (0, 0, 1)),
    ("LowerArm", (0.39, 0, 0.92), (0.60, 0, 0.92), "UpperArm", True, (0, 0, 1)),
    ("Hand", (0.60, 0, 0.92), (0.66, 0, 0.92), "LowerArm", True, (0, 0, 1)),
    ("Fingers", (0.66, 0, 0.92), (0.75, 0, 0.92), "Hand", True, (0, 0, 1)),
    ("Thumb", tuple(_thumb_base), tuple(_thumb_tip), "Hand", False, (0, 0, 1)),
    ("UpperLeg", (0.08, 0, 0.50), (0.08, 0, 0.28), "Hips", False, (0, -1, 0)),
    ("LowerLeg", (0.08, 0, 0.28), (0.08, 0, 0.07), "UpperLeg", True, (0, -1, 0)),
    ("Foot", (0.08, 0, 0.07), (0.08, -0.12, 0.02), "LowerLeg", True, (0, 0, 1)),
]


def bone_defs():
    out = list(CENTER_BONES)
    for sfx, sx in ((".L", 1), (".R", -1)):
        for name, h, t, parent, conn, roll in SIDE_BONES:
            p = parent if parent in ("Chest", "Hips") else parent + sfx
            out.append((name + sfx, (h[0] * sx, h[1], h[2]), (t[0] * sx, t[1], t[2]), p, conn, roll))
    return out


def cleanup():
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        return
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    for name in (OBJ_NAME, RIG_NAME):
        ob = bpy.data.objects.get(name)
        if ob:
            bpy.data.objects.remove(ob, do_unlink=True)
    for coll, name in ((bpy.data.meshes, OBJ_NAME), (bpy.data.armatures, ARM_DATA_NAME),
                       (bpy.data.images, "Hunter_Palette")):
        d = coll.get(name)
        if d:
            coll.remove(d)
    for name, _ in MATERIALS:
        m = bpy.data.materials.get(name)
        if m:
            bpy.data.materials.remove(m)


def hex_to_srgb(h):
    return [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def make_materials():
    for name, hx in MATERIALS:
        rgba = (*[srgb_to_linear(c) for c in hex_to_srgb(hx)], 1.0)
        m = bpy.data.materials.new(name)
        if m.node_tree is None:
            m.use_nodes = True
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        rough = ROUGHNESS.get(name, 0.6)
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = rough
        m.diffuse_color = rgba               # màu hiển thị Solid view
        m.roughness = rough


def make_palette_png():
    """Ảnh 8×1 px chứa màu các material — để gộp về 1 material trên mobile nếu muốn."""
    img = bpy.data.images.new("Hunter_Palette", PALETTE_CELLS, 1, alpha=False)
    px = []
    for i in range(PALETTE_CELLS):
        rgb = hex_to_srgb(MATERIALS[i][1]) if i < len(MATERIALS) else [0.5, 0.5, 0.5]
        px += [*rgb, 1.0]
    img.pixels = px
    unity_dir = ROOT / "Assets" / "Art" / "Characters" / "Hunter"
    out = (unity_dir if (ROOT / "Assets").exists() else ROOT / "exports") / "Hunter_Palette.png"
    out.parent.mkdir(parents=True, exist_ok=True)
    img.filepath_raw = str(out)
    img.file_format = 'PNG'
    img.save()


def assemble(bone_names):
    me = bpy.data.meshes.new(OBJ_NAME)
    ob = bpy.data.objects.new(OBJ_NAME, me)
    bpy.context.scene.collection.objects.link(ob)
    for b in bone_names:
        ob.vertex_groups.new(name=b)
    gidx = {vg.name: vg.index for vg in ob.vertex_groups}

    bm = bmesh.new()
    deform = bm.verts.layers.deform.verify()
    uv = bm.loops.layers.uv.new("UVMap")
    report = []
    for name, pbm, mat, smooth, rule, check in PARTS:
        pbm.normal_update()
        centroid = sum((v.co for v in pbm.verts), Vector()) / max(1, len(pbm.verts))
        outward = sum(1 for f in pbm.faces if f.normal.dot(f.calc_center_median() - centroid) > 0)
        vmap = {}
        for v in pbm.verts:
            nv = bm.verts.new(v.co)
            w = {k: x for k, x in rule(v.co).items() if x > 1e-3}
            tot = sum(w.values())
            for bn, x in w.items():
                nv[deform][gidx[bn]] = x / tot
            vmap[v] = nv
        mi = MAT_INDEX[mat]
        cell = ((mi + 0.5) / PALETTE_CELLS, 0.5)
        tris = 0
        for f in pbm.faces:
            nf = bm.faces.new([vmap[v] for v in f.verts])
            nf.material_index = mi
            nf.smooth = bool(smooth)
            for loop in nf.loops:
                loop[uv].uv = cell
            tris += len(f.verts) - 2
        if smooth == "auto":                  # mượt nhưng giữ cạnh gãy > 40° (gọng kính)
            for e in pbm.edges:
                if len(e.link_faces) == 2 and e.calc_face_angle() > math.radians(40):
                    bm.edges.get((vmap[e.verts[0]], vmap[e.verts[1]])).smooth = False
        ratio = outward / max(1, len(pbm.faces))
        report.append((name, tris, ratio, check))
        pbm.free()
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    for name, _ in MATERIALS:
        me.materials.append(bpy.data.materials[name])
    return ob, report


def build_rig(mesh_ob):
    arm = bpy.data.armatures.new(ARM_DATA_NAME)
    rig = bpy.data.objects.new(RIG_NAME, arm)
    bpy.context.scene.collection.objects.link(rig)
    rig.show_in_front = True
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    ebs = arm.edit_bones
    for name, head, tail, parent, connect, roll in bone_defs():
        eb = ebs.new(name)
        eb.head, eb.tail = Vector(head), Vector(tail)
        if parent:
            eb.parent = ebs[parent]
            eb.use_connect = connect
        eb.align_roll(Vector(roll))
        eb.use_deform = True
    bpy.ops.object.mode_set(mode='OBJECT')

    mesh_ob.parent = rig
    mod = mesh_ob.modifiers.new("Armature", 'ARMATURE')
    mod.object = rig
    return rig


def main():
    cleanup()
    make_materials()
    make_palette_png()
    define_parts()
    names = [b[0] for b in bone_defs()]
    ob, report = assemble(names)
    rig = build_rig(ob)

    # kiểm tra: mỗi đỉnh đều có weight, tổng tris
    me = ob.data
    unweighted = sum(1 for v in me.vertices if not v.groups)
    total = sum(len(p.vertices) - 2 for p in me.polygons)
    print("\n=== HUNTER BUILD REPORT ===")
    for name, tris, ratio, check in report:
        flag = "" if (not check or ratio > 0.9) else "   <-- kiểm tra normals"
        print(f"  {name:<14}{tris:>6} tris   outward {ratio:5.0%}{flag}")
    print(f"  TOTAL TRIS    {total}   (mục tiêu < 3000)")
    print(f"  Verts {len(me.vertices)}, materials {len(me.materials)}, bones {len(rig.data.bones)}, "
          f"đỉnh chưa có weight: {unweighted}")
    print("  Kích thước:", tuple(round(d, 3) for d in ob.dimensions))

    if bpy.app.background:
        out = ROOT / "blender" / "hunter.blend"
        bpy.ops.wm.save_as_mainfile(filepath=str(out))
        print("  Đã lưu", out)


if __name__ == "__main__":
    main()
