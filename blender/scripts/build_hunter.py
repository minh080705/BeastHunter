"""
build_hunter.py — Dựng toàn bộ nhân vật Thợ Săn (mesh + material + armature + skin weights).

Thiết kế hiện tại: "thợ săn đội da hổ" — mũ trùm đầu hổ răng kiếm (tai, nanh, vằn), áo choàng vai da hổ,
đuôi hổ thòng sau đai, áo da sáng màu, băng cẳng tay và sơn chiến đỏ đất. Bản cũ (kính râm, tóc gai, râu)
lưu ở blender/archive/classic/.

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

# ---------------------------------------------------------------------------
# Thiết lập
# ---------------------------------------------------------------------------
TRIM_HIDDEN = True           # xoá mặt của đầu nằm hẳn dưới mũ da hổ (tiết kiệm tris)
TUNIC_SMOOTH = True          # áo: False = mặt phẳng low-poly (kiểu da thú), True = mượt
RNG = random.Random(7)       # seed cố định → mỗi lần chạy ra cùng một kết quả

OBJ_NAME = "Hunter"
RIG_NAME = "Hunter_Rig"
ARM_DATA_NAME = "Hunter_Armature"

MATERIALS = [  # tên, hex sRGB
    ("M_Skin", "C99674"),        # da (bản trước #B9805A — sáng hơn một chút)
    ("M_Hair", "241A14"),        # mắt, lông mày, miệng, vằn hổ, mũi / mắt trên mũ, khoang đuôi
    ("M_Fur", "E0862C"),         # da hổ: mũ, tai, áo choàng, đuôi
    ("M_FurDark", "5A3B26"),     # mảnh da thòng, xà cạp, gờ trong mũ
    ("M_Leather", "3B2A1C"),     # đai lưng, dây vòng cổ (dùng chung với vũ khí)
    ("M_Bone", "EFE6D2"),        # nanh, răng, viền mõm, lòng tai, đốm sáng mắt (dùng chung với vũ khí)
    ("M_Hide", "D8BF94"),        # áo da sáng màu + dải vắt vai
    ("M_Ochre", "B8432F"),       # băng cẳng tay, sơn chiến trên má
]
ROUGHNESS = {}                   # mặc định 0.6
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


# ---------------------------------------------------------------------------
# Các bộ phận
# ---------------------------------------------------------------------------
PARTS = []  # (tên, bmesh, material (None = theo material_index từng mặt), smooth: True / False / "auto" (giữ cạnh gãy), weight_rule, check_normals)


def add(name, bm, mat, smooth, rule, check=True):
    PARTS.append((name, bm, mat, smooth, rule, check))


def add_mirrored(name, builder, mat, smooth, rule, check=True):
    add(name + ".L", builder(), mat, smooth, rule, check)
    bm = builder()
    mirror_x(bm)
    add(name + ".R", bm, mat, smooth, rule, check)


# --- Cơ thể ------------------------------------------------------------------
# Đầu: gần tròn (bán kính ngang 0.306, cao 0.636; bản trước 0.30 × 0.69 — bị chê dài) — mũ, mắt, lông mày bám theo các hàm dưới đây
HEAD_CENTER = Vector((0, 0, 1.30))
HEAD_R, HEAD_RZ = 0.306, 0.318
_OLD_HEAD_Z, _OLD_HEAD_RZ = 1.32, 0.345


def hz(z_old):
    """Đổi độ cao z thiết kế trên đầu cũ (tâm 1.32, cao 0.69) sang đầu hiện tại → mắt, mày, miệng giữ đúng tỉ lệ."""
    return HEAD_CENTER.z + (z_old - _OLD_HEAD_Z) * HEAD_RZ / _OLD_HEAD_RZ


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
    if TRIM_HIDDEN:   # phần đầu nằm hẳn dưới mũ da hổ + gờ trong
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(head_hidden_by_hood(v.co) for v in f.verts)],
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
    # dưới z 0.64 luôn bị váy + đai che kín → bỏ (tiết kiệm 48 tris cho chi tiết mũ / áo)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(v.co.z < 0.64 for v in f.verts)], context='FACES')
    return bm                                         # đỉnh để hở: nằm trong ống cổ + đầu


# --- Chân: đùi to, gối nhô, bắp chân (dưới xà cạp), cổ chân nhỏ ---------------------
LEG_X = 0.08
LIMB_THICK = 1.1                         # tay chân dày hơn bản trước 10%
LEG_RINGS = [  # (z, bán kính ngang, sâu trước, sâu sau); 3 loop gối 0.25 / 0.28 / 0.31
    (z, rx * LIMB_THICK, rf * LIMB_THICK, rb * LIMB_THICK) for z, rx, rf, rb in (
        (0.05, 0.038, 0.038, 0.040),
        (0.25, 0.048, 0.047, 0.050),
        (0.28, 0.051, 0.055, 0.050),             # xương bánh chè nhô ra trước
        (0.31, 0.050, 0.051, 0.051),
        (0.44, 0.060, 0.061, 0.062),
        (0.56, 0.064, 0.064, 0.068),
    )
]
# tay: (x, bán kính đứng, bán kính sâu) — bắp tay → khuỷu (3 loop) → cẳng tay → cổ tay (nằm trong găng)
ARM_RINGS = [(x, ry * LIMB_THICK, rz * LIMB_THICK) for x, ry, rz in
             ((0.16, 0.047, 0.045), (0.36, 0.043, 0.042), (0.39, 0.041, 0.041), (0.42, 0.042, 0.041),
              (0.63, 0.033, 0.033))]


def build_leg():
    bm = bmesh.new()
    bridge_rings(bm, [oval_ring(bm, LEG_X, 0, z, rx, rf, rb, 12) for z, rx, rf, rb in LEG_RINGS])
    return bm


def build_arm():
    bm = bmesh.new()
    # trục Z cục bộ xoay 90° quanh Y → chạy dọc +X; z cục bộ = X thế giới; (x, bán kính đứng, bán kính sâu)
    tube(bm, ARM_RINGS, 12, T((0, 0, 0.92)) @ R(90, 'Y'))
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


# --- Mặt: mắt chibi, lông mày rậm, miệng, sơn chiến trên má (mọi điểm bám mặt elip của đầu) ----------
EYE_PHI, EYE_Z = 0.33, hz(1.282)         # tâm mắt: lệch khỏi trục giữa 0.33 rad (~19°)
EYE_RX, EYE_RY = 0.026, 0.036         # nửa rộng / nửa cao của mắt (elip đứng)
BROW = [(0.13, hz(1.338)), (0.27, hz(1.356)), (0.42, hz(1.358)), (0.53, hz(1.344))]   # (phi, z) từ trong ra ngoài
BROW_W = [0.024, 0.027, 0.021, 0.0]


def head_frame(phi, z):
    """(điểm trên mặt đầu, pháp tuyến, hướng ngang sang +phi, hướng lên dọc mặt) tại (phi, z)."""
    theta = math.asin(max(-1.0, min(1.0, (z - HEAD_CENTER.z) / HEAD_RZ)))
    p, n = head_surface(phi, theta)
    side = Vector((math.cos(phi), math.sin(phi), 0.0))
    up = n.cross(side).normalized()
    if up.z < 0:
        up = -up
    return p, n, side, up


def surface_ribbon(bm, pts, widths, offset):
    """Dải mỏng bám mặt đầu: pts = [(phi, z)], widths cùng độ dài (0 → mút nhọn)."""
    frames = [head_frame(ph, z) for ph, z in pts]
    left, right = [], []
    for i, (p, n, _, _) in enumerate(frames):
        a = frames[min(i + 1, len(frames) - 1)][0] - frames[max(i - 1, 0)][0]
        across = n.cross(a).normalized()
        if widths[i] <= 1e-5:
            v = bm.verts.new(head_project(p, offset))
            left.append(v)
            right.append(v)
        else:
            left.append(bm.verts.new(head_project(p + across * widths[i] / 2, offset)))
            right.append(bm.verts.new(head_project(p - across * widths[i] / 2, offset)))
    for i in range(len(pts) - 1):
        uniq = list(dict.fromkeys([left[i], right[i], right[i + 1], left[i + 1]]))
        if len(uniq) >= 3:
            bm.faces.new(uniq)


def build_eye():
    """Mắt đen hình elip đứng, hơi phồng (đỉnh giữa nhô 6.5 mm)."""
    bm = bmesh.new()
    p, n, side, up = head_frame(EYE_PHI, EYE_Z)
    center = bm.verts.new(head_project(p, 0.0065))
    rim = [bm.verts.new(head_project(p + side * EYE_RX * math.cos(a) + up * EYE_RY * math.sin(a), 0.0015))
           for a in (2 * math.pi * k / 8 for k in range(8))]
    for k in range(8):
        bm.faces.new((rim[k], rim[(k + 1) % 8], center))
    face_away_from(bm, HEAD_CENTER)
    return bm


def build_eye_glint():
    """Đốm sáng trong mắt (lệch lên trên, về phía mũi)."""
    bm = bmesh.new()
    p, n, side, up = head_frame(EYE_PHI, EYE_Z)
    c = p - side * 0.008 + up * 0.013
    r = 0.008
    bm.faces.new([bm.verts.new(head_project(c + side * r * math.cos(a) + up * r * math.sin(a), 0.0078))
                  for a in (math.pi / 4 + k * math.pi / 2 for k in range(4))])
    face_away_from(bm, HEAD_CENTER)
    return bm


def build_brow():
    """Lông mày rậm, đầu trong thấp hơn đầu ngoài → nét mặt quả quyết."""
    bm = bmesh.new()
    surface_ribbon(bm, BROW, BROW_W, 0.0025)
    face_away_from(bm, HEAD_CENTER)
    return bm


def build_mouth():
    """Miệng: nét ngắn, khoé hơi nhếch lên."""
    bm = bmesh.new()
    surface_ribbon(bm, [(-0.10, hz(1.172)), (-0.04, hz(1.163)), (0.04, hz(1.163)), (0.10, hz(1.172))],
                   [0.0, 0.010, 0.010, 0.0], 0.002)
    face_away_from(bm, HEAD_CENTER)
    return bm


def build_war_paint():
    """Hai vạch sơn đỏ đất trên má, dưới-ngoài mắt, đầu ngoài vuốt nhọn."""
    bm = bmesh.new()
    for dz in (0.0, -0.032):
        surface_ribbon(bm, [(0.30, hz(1.224 + dz)), (0.42, hz(1.229 + dz)), (0.54, hz(1.232 + dz))], [0.016, 0.014, 0.0], 0.002)
    face_away_from(bm, HEAD_CENTER)
    return bm


# --- Mũ trùm đầu hổ răng kiếm: ôm đầu, mép trước ngang trán, ôm hai bên má, sau phủ xuống gáy --------
HOOD_OFF = 0.026                   # mũ cách da đầu 2.6 cm
HOOD_COLS, HOOD_ROWS = 16, 6
HOOD_FRONT, HOOD_BACK = 0.40, -0.95   # vĩ độ mép mũ: giữa trán (z ≈ 1.45) → sau gáy (z ≈ 1.04)
MUZZLE_PHI = 0.55                  # hàng mặt dưới cùng trong |phi| < MUZZLE_PHI = viền mõm hổ màu kem (ngoài đó viền lông xù che)
HOOD_POLE = HEAD_CENTER + Vector((0, 0, HEAD_RZ + HOOD_OFF))


def hood_edge(phi):
    """Vĩ độ mép mũ ở kinh độ phi (trước cao, hai bên ngang tai, sau thấp)."""
    s = ((1 - math.cos(phi)) / 2) ** 1.4
    return HOOD_FRONT + (HOOD_BACK - HOOD_FRONT) * s


def hood_theta(phi, t):
    """Vĩ độ hàng t (0 = mép, 1 = đỉnh) ở kinh độ phi."""
    e = hood_edge(phi)
    return e + (math.pi / 2 - e) * t ** 0.85


def hood_point(phi, theta, extra=0.0):
    return head_surface(phi, theta, HOOD_OFF + extra)


def orient_shell(bm, faces, ref, inward=False):
    """Pháp tuyến các mặt quay ra khỏi điểm ref (inward=True: quay về phía ref)."""
    bm.normal_update()
    for f in faces:
        d = f.normal.dot(f.calc_center_median() - ref)
        if (d < 0) != inward:
            f.normal_flip()


def build_hood():
    bm = bmesh.new()
    phis = [2 * math.pi * k / HOOD_COLS for k in range(HOOD_COLS)]
    rows = [[bm.verts.new(hood_point(ph, hood_theta(ph, j / HOOD_ROWS))[0]) for ph in phis]
            for j in range(HOOD_ROWS)]
    pole = bm.verts.new(hood_point(0.0, math.pi / 2)[0])
    shell = []
    for j in range(HOOD_ROWS - 1):
        for k in range(HOOD_COLS):
            k2 = (k + 1) % HOOD_COLS
            f = bm.faces.new((rows[j][k], rows[j][k2], rows[j + 1][k2], rows[j + 1][k]))
            phi_mid = math.atan2(math.sin(phis[k]) + math.sin(phis[k2]), math.cos(phis[k]) + math.cos(phis[k2]))
            f.material_index = MAT_INDEX["M_Bone" if j == 0 and abs(phi_mid) < MUZZLE_PHI else "M_Fur"]
            shell.append(f)
    for k in range(HOOD_COLS):
        f = bm.faces.new((rows[-1][k], rows[-1][(k + 1) % HOOD_COLS], pole))
        f.material_index = MAT_INDEX["M_Fur"]
        shell.append(f)
    orient_shell(bm, shell, HEAD_CENTER)
    # gờ trong: mép mũ gập vào tới dưới da đầu → không nhìn xuyên khe giữa mũ và đầu
    lip = [bm.verts.new(hood_point(ph, hood_theta(ph, 0.0), -HOOD_OFF - 0.006)[0]) for ph in phis]
    lip_faces = []
    for k in range(HOOD_COLS):
        k2 = (k + 1) % HOOD_COLS
        f = bm.faces.new((rows[0][k2], rows[0][k], lip[k], lip[k2]))
        f.material_index = MAT_INDEX["M_FurDark"]
        lip_faces.append(f)
    orient_shell(bm, lip_faces, HOOD_POLE)      # mặt gờ quay xuống (ra xa đỉnh mũ)
    return bm


EAR_PHI, EAR_THETA, EAR_TILT = 0.95, 0.80, 30     # vị trí tai trên mũ, nghiêng ra ngoài 30°
EAR_SINK = 0.030                                  # chân tai cắm sâu dưới mặt mũ
EAR_SECTIONS = [(0.0, 0.062, 0.034), (0.075, 0.056, 0.030), (0.118, 0.028, 0.018),
                (0.134, 0.009, 0.007)]          # (dọc trục, nửa rộng, nửa dày) — dày gần gấp rưỡi bản trước
EAR_SEGS = 6


def ear_frame():
    """Ma trận tai: X = bề ngang, Y = hướng mặt trước tai (chếch ra ngoài), Z = trục dựng lên."""
    base, _ = hood_point(EAR_PHI, EAR_THETA, -EAR_SINK)
    t = math.radians(EAR_TILT)
    axis = Vector((math.sin(t), 0.12, math.cos(t))).normalized()
    facing = Vector((0.4, -1.0, 0.0))
    facing = (facing - axis * facing.dot(axis)).normalized()
    tangent = facing.cross(axis).normalized()
    m = Matrix((tangent, facing, axis)).transposed().to_4x4()
    m.translation = base
    return m, facing


def ear_section(z):
    for (z0, rx0, ry0), (z1, rx1, ry1) in zip(EAR_SECTIONS, EAR_SECTIONS[1:]):
        if z <= z1:
            t = (z - z0) / (z1 - z0)
            return rx0 + (rx1 - rx0) * t, ry0 + (ry1 - ry0) * t
    return EAR_SECTIONS[-1][1:]


def build_ear():
    """Tai hổ tròn trên mũ (bên +X): mặt trước màu da hổ + lòng tai kem, mặt sau đen (nhìn từ sau lưng rất rõ)."""
    bm = bmesh.new()
    m, facing = ear_frame()
    tube(bm, EAR_SECTIONS, EAR_SEGS, m, cap_end=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    for f in bm.faces:
        f.material_index = MAT_INDEX["M_Hair" if f.normal.dot(facing) < -0.35 else "M_Fur"]
    # lòng tai: miếng kem dẹt áp lên mặt trước, 3 đỉnh mỗi hàng (giữa phồng theo mặt tai)
    rows = []
    for z, w in ((0.045, 0.036), (0.08, 0.028), (0.105, 0.013)):
        rx, ry = ear_section(z)
        rows.append([bm.verts.new(m @ Vector((x, ry * math.sqrt(max(0.0, 1 - (x / rx) ** 2)) + 0.0025, z)))
                     for x in (-w, 0.0, w)])
    rx, ry = ear_section(0.122)
    tip = bm.verts.new(m @ Vector((0.0, ry + 0.002, 0.122)))
    inner = []
    for r0, r1 in zip(rows, rows[1:]):
        inner += [bm.faces.new((r0[0], r0[1], r1[1], r1[0])), bm.faces.new((r0[1], r0[2], r1[2], r1[1]))]
    inner += [bm.faces.new((rows[-1][0], rows[-1][1], tip)), bm.faces.new((rows[-1][1], rows[-1][2], tip))]
    bm.normal_update()
    for f in inner:
        f.material_index = MAT_INDEX["M_Bone"]
        if f.normal.dot(facing) < 0:
            f.normal_flip()
    return bm


def build_fang():
    """Nanh kiếm thò xuống từ viền mõm trên trán (bên +X)."""
    bm = bmesh.new()
    phi = 0.21
    p, _ = hood_point(phi, hood_edge(phi) + 0.03, -0.004)
    axis = Vector((0.0, -0.18, -1.0)).normalized()
    m = axis.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    m.translation = p
    tube(bm, [(0.0, 0.016, 0.012), (0.035, 0.013, 0.010)], 5, m, cap_start=True)
    pyramid(bm, 5, 0.013, 0.038, m @ T((0, 0, 0.035)) @ S((1.0, 0.77, 1.0)), base=False)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.003)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


# Vằn hổ trên mũ: (phi đầu, vĩ độ đầu, phi cuối, vĩ độ cuối, bề rộng lớn nhất)
HOOD_STRIPES = [
    (0.0, 0.72, 0.0, 1.12, 0.034),                  # trán: 3 vằn giữa hai tai
    (0.26, 0.70, 0.31, 0.98, 0.026), (-0.26, 0.70, -0.31, 0.98, 0.026),   # ngay trên mắt hổ → như lông mày
    (math.pi, 1.30, math.pi, 0.25, 0.042),          # gáy
    (math.pi - 0.48, 1.12, math.pi - 0.42, -0.05, 0.038), (-(math.pi - 0.48), 1.12, -(math.pi - 0.42), -0.05, 0.038),
    (math.pi - 1.00, 0.95, math.pi - 0.92, -0.45, 0.036), (-(math.pi - 1.00), 0.95, -(math.pi - 0.92), -0.45, 0.036),
    (1.62, 0.62, 1.55, -0.02, 0.030), (-1.62, 0.62, -1.55, -0.02, 0.030),   # hai bên, sau tai
]
STRIPE_PROFILE = [0.0, 0.9, 1.0, 0.65, 0.0]          # bề rộng dọc vằn: hai mút nhọn


def hood_ribbon(bm, phi0, th0, phi1, th1, width, extra=0.005):
    steps = len(STRIPE_PROFILE) - 1
    pts = [hood_point(phi0 + (phi1 - phi0) * i / steps, th0 + (th1 - th0) * i / steps, extra) for i in range(steps + 1)]
    left, right = [], []
    for i, (p, n) in enumerate(pts):
        a = pts[min(i + 1, steps)][0] - pts[max(i - 1, 0)][0]
        across = n.cross(a).normalized()
        w = width * STRIPE_PROFILE[i] / 2
        if w <= 1e-5:
            v = bm.verts.new(p)
            left.append(v)
            right.append(v)
        else:
            left.append(bm.verts.new(p + across * w))
            right.append(bm.verts.new(p - across * w))
    for i in range(steps):
        uniq = list(dict.fromkeys([left[i], right[i], right[i + 1], left[i + 1]]))
        if len(uniq) >= 3:
            bm.faces.new(uniq)


def build_hood_stripes():
    bm = bmesh.new()
    for s in HOOD_STRIPES:
        hood_ribbon(bm, *s)
    orient_shell(bm, bm.faces, HEAD_CENTER)
    return bm


def hood_frame(phi, theta, extra=0.0):
    """(điểm trên mũ, pháp tuyến, hướng ngang sang +phi, hướng lên dọc mũ)."""
    p, n = hood_point(phi, theta, extra)
    side = Vector((math.cos(phi), math.sin(phi), 0.0))
    side = (side - n * side.dot(n)).normalized()
    up = n.cross(side).normalized()
    if up.z < 0:
        up = -up
    return p, n, side, up


def hood_project(q, extra=0.0):
    return head_project(q, HOOD_OFF + extra)


def build_hood_face():
    """Mũi hổ: khối tam giác đen nổi trên hai đệm mõm, giữa hai mắt hổ."""
    bm = bmesh.new()
    e = hood_edge(0.0)
    left = bm.verts.new(hood_point(-0.075, e + 0.175, 0.012)[0])
    right = bm.verts.new(hood_point(0.075, e + 0.175, 0.012)[0])
    tip = bm.verts.new(hood_point(0.0, e + 0.085, 0.026)[0])
    mid = bm.verts.new(hood_point(0.0, e + 0.145, 0.026)[0])
    for f in ((left, right, mid), (right, tip, mid), (tip, left, mid)):
        bm.faces.new(f)
    orient_shell(bm, bm.faces, HEAD_CENTER)
    return bm


MUZZLE_PAD = (0.115, 0.075, 0.046, 0.034, 0.021)   # (phi, vĩ độ trên mép mũ, nửa rộng, nửa cao, độ phồng)


def build_muzzle_pad():
    """Đệm mõm hổ (bên +X): vòm kem phồng hai bên mũi, nanh kiếm thò ra từ dưới."""
    phi, dth, rx, ry, h = MUZZLE_PAD
    bm = bmesh.new()
    p, n, side, up = hood_frame(phi, hood_edge(phi) + dth)
    segs = 6
    rings = []
    for k, (s, off) in enumerate(((1.0, -0.004), (0.74, h * 0.68))):
        rings.append([bm.verts.new(hood_project(p + side * rx * s * math.cos(a) + up * ry * s * math.sin(a), off))
                      for a in (2 * math.pi * i / segs + math.pi / segs for i in range(segs))])
    apex = bm.verts.new(hood_project(p, h))
    bridge_rings(bm, rings)
    for i in range(segs):
        bm.faces.new((rings[1][i], rings[1][(i + 1) % segs], apex))
    orient_shell(bm, bm.faces, HEAD_CENTER)
    return bm


HOOD_EYE = (0.30, 0.19, 0.048, 0.018, 12)          # (phi, vĩ độ trên mép mũ, nửa rộng, nửa cao, nghiêng ° — đuôi mắt xếch lên)


def build_hood_eye():
    """Mắt hổ trên trán mũ (bên +X): viền đen hình hạnh nhân, lòng kem, đồng tử dọc."""
    phi, dth, w, hgt, tilt = HOOD_EYE
    bm = bmesh.new()
    p, n, side, up = hood_frame(phi, hood_edge(phi) + dth)
    t = math.radians(tilt)
    ax, ay = side * math.cos(t) + up * math.sin(t), up * math.cos(t) - side * math.sin(t)
    almond = [(-1.0, 0.0), (-0.35, 1.0), (0.35, 0.9), (1.0, 0.05), (0.35, -0.8), (-0.35, -0.9)]

    def fan(scale, off, mat, pts=almond, sx=w, sy=hgt):
        c = bm.verts.new(hood_project(p, off + 0.001))
        rim = [bm.verts.new(hood_project(p + ax * (u * sx * scale) + ay * (v * sy * scale), off)) for u, v in pts]
        for i in range(len(rim)):
            bm.faces.new((rim[i], rim[(i + 1) % len(rim)], c)).material_index = MAT_INDEX[mat]

    fan(1.0, 0.003, "M_Hair")                           # viền đen
    fan(0.62, 0.0055, "M_Bone")                         # lòng mắt
    fan(1.0, 0.008, "M_Hair", [(0.0, 1.0), (-1.0, 0.0), (0.0, -1.0), (1.0, 0.0)], 0.006, hgt * 0.5)   # đồng tử dọc
    orient_shell(bm, bm.faces, HEAD_CENTER)
    return bm


RUFF_PHI = (0.46, 2.3)             # viền lông xù: từ cạnh mõm vòng qua má tới sau tai
RUFF_TEETH = 5


def build_hood_ruff():
    """Viền lông xù quanh mặt (bên +X): gờ lông cam phồng ra ở mép mũ, dưới là chòm lông kem nhọn rủ xuống má."""
    bm = bmesh.new()
    n_cols = 2 * RUFF_TEETH + 1
    cols = []
    for i in range(n_cols):
        u = i / (n_cols - 1)
        phi = RUFF_PHI[0] + (RUFF_PHI[1] - RUFF_PHI[0]) * u
        e = hood_edge(phi)
        k = 0.35 + 0.65 * math.sin(math.pi * u)         # hai đầu thon lại, chìm vào mũ
        drop = (0.105 if i % 2 == 1 else 0.03) * k     # chòm nhọn xen chỗ lõm
        cols.append([bm.verts.new(hood_point(phi, e + 0.10, -0.003)[0]),
                     bm.verts.new(hood_point(phi, e + 0.025, 0.022 * k)[0]),
                     bm.verts.new(hood_point(phi, e - drop, 0.014 * k)[0]),
                     bm.verts.new(hood_point(phi, e + 0.005, -0.014)[0])])
    for c0, c1 in zip(cols, cols[1:]):
        for j, mat in enumerate(("M_Fur", "M_Bone", "M_Bone")):
            bm.faces.new((c0[j], c1[j], c1[j + 1], c0[j + 1])).material_index = MAT_INDEX[mat]
    orient_shell(bm, bm.faces, HEAD_CENTER)
    return bm


def head_hidden_by_hood(co):
    """Đỉnh của đầu nằm hẳn dưới mũ (chừa 0.12 rad quanh mép)."""
    d = Vector((co.x / HEAD_R, co.y / HEAD_R, (co.z - HEAD_CENTER.z) / HEAD_RZ))
    if d.length < 1e-6:
        return False
    d.normalize()
    return math.asin(max(-1.0, min(1.0, d.z))) > hood_edge(math.atan2(d.x, -d.y)) + 0.12


# --- Áo choàng vai da hổ: ôm cổ, phủ vai, rủ xuống giữa lưng; mép răng cưa, có vằn ----------------
CAPE_GROW = 0.035                  # cách da 3.5 cm (phủ qua áo + dải vắt vai)
CAPE_COLS = 16
CAPE_T = [0.0, 0.14, 0.55, 1.0]    # hàng: cổ áo → vai → giữa → mép dưới


def cape_edge(theta):
    """Mép dưới: giữa lưng thấp nhất (0.74), trên vai 0.955 (không đè lên chỗ tay mọc ra), trước ngực 0.95."""
    s = math.sin(theta)
    return 0.955 - 0.215 * max(0.0, s) ** 1.6 - 0.005 * max(0.0, -s)


def cape_point(theta, t):
    if t <= 0.0:
        return Vector((0.10 * math.cos(theta), 0.095 * math.sin(theta), 1.0))   # cổ áo nằm trong đầu
    z = 1.0 + (cape_edge(theta) - 1.0) * t
    x, y = body_point(theta, z, CAPE_GROW)
    return Vector((x, y, z))


def cape_surface(theta, z, out=0.0):
    """Mặt áo choàng đúng như lưới (nội suy thẳng giữa các hàng), đẩy ra ngoài `out` — để vằn bám vào."""
    pts = [cape_point(theta, t) for t in CAPE_T]
    p = pts[-1]
    for p0, p1 in zip(pts, pts[1:]):
        if z >= p1.z:
            p = p0.lerp(p1, min(1.0, max(0.0, (p0.z - z) / max(1e-6, p0.z - p1.z))))
            break
    return p + Vector((p.x, p.y, 0)).normalized() * out


def build_capelet():
    bm = bmesh.new()
    thetas = [2 * math.pi * k / CAPE_COLS for k in range(CAPE_COLS)]
    rows = []
    for j, t in enumerate(CAPE_T):
        row = []
        for k, th in enumerate(thetas):
            p = cape_point(th, t)
            if j == len(CAPE_T) - 1:
                if k % 2 == 1:
                    p.z -= 0.012 + 0.03 * max(0.0, math.sin(th))     # răng cưa, sâu hơn ở lưng
                p += Vector((RNG.uniform(-1, 1), RNG.uniform(-1, 1), RNG.uniform(-1, 1))) * 0.004
            row.append(bm.verts.new(p))
        rows.append(row)
    bridge_rings(bm, rows)
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.dot(Vector((c.x, c.y, 0))) < 0:
            f.normal_flip()
    return bm


# vằn trên lưng áo choàng: (theta, z trên, z dưới, bề rộng)
CAPE_STRIPES = [(math.pi / 2 + 0.28, 0.975, 0.79, 0.036), (math.pi / 2 - 0.28, 0.975, 0.79, 0.036),
                (math.pi / 2 + 0.78, 0.975, 0.86, 0.030), (math.pi / 2 - 0.78, 0.975, 0.86, 0.030),
                (math.pi / 2, 0.93, 0.80, 0.030)]


def build_cape_stripes():
    bm = bmesh.new()
    steps = len(STRIPE_PROFILE) - 1
    for th, z0, z1, w in CAPE_STRIPES:
        bend = 1 if th > math.pi / 2 else -1
        pts = [cape_surface(th + 0.05 * bend * math.sin(math.pi * i / steps), z0 + (z1 - z0) * i / steps, 0.006)
               for i in range(steps + 1)]
        left, right = [], []
        for i, p in enumerate(pts):
            a = pts[min(i + 1, steps)] - pts[max(i - 1, 0)]
            across = Vector((p.x, p.y, 0)).normalized().cross(a).normalized()
            hw = w * STRIPE_PROFILE[i] / 2
            if hw <= 1e-5:
                v = bm.verts.new(p)
                left.append(v)
                right.append(v)
            else:
                left.append(bm.verts.new(p + across * hw))
                right.append(bm.verts.new(p - across * hw))
        for i in range(steps):
            uniq = list(dict.fromkeys([left[i], right[i], right[i + 1], left[i + 1]]))
            if len(uniq) >= 3:
                bm.faces.new(uniq)
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.dot(Vector((c.x, c.y, 0))) < 0:
            f.normal_flip()
    return bm


# --- Hai chân trước của tấm da hổ: từ vai áo choàng vắt ra trước, buộc nút dưới cằm, bàn chân thòng chéo ----
CAPE_KNOT = Vector((0.0, -0.168, 0.925))
CAPE_LEG_SEGS = 6


def cape_leg_path(s):
    """Đường đi chân hổ bắt đầu từ vai bên s (+1 = +X): (điểm, nửa rộng, nửa dày) — sau nút thì sang phía bên kia.
    Bàn chân nằm trên +X đẩy ra trước hơn (dải vắt vai + mép áo cao bên đó)."""
    y = -0.182 if s < 0 else -0.172
    return [((0.13 * s, -0.095, 0.975), 0.026, 0.013),
            ((0.085 * s, -0.150, 0.950), 0.026, 0.014),
            (tuple(CAPE_KNOT), 0.022, 0.012),
            ((-0.05 * s, y, 0.895), 0.022, 0.012),
            ((-0.085 * s, y, 0.866), 0.032, 0.017)], Vector((-0.10 * s, y + 0.004, 0.838))


def build_cape_leg(s):
    bm = bmesh.new()
    path, tip_co = cape_leg_path(s)
    pts = [Vector(c) for c, _, _ in path]
    rings = []
    for i, (c, w, h) in enumerate(path):
        tg = ((pts[i + 1] if i + 1 < len(pts) else tip_co) - pts[max(i - 1, 0)]).normalized()
        out = Vector((0, -1, 0))
        out = (out - tg * out.dot(tg)).normalized()
        across = tg.cross(out).normalized()
        rings.append([bm.verts.new(pts[i] + across * w * math.cos(a) + out * h * math.sin(a))
                      for a in (2 * math.pi * k / CAPE_LEG_SEGS for k in range(CAPE_LEG_SEGS))])
    tip = bm.verts.new(tip_co)
    faces = []
    for b, (r0, r1) in enumerate(zip(rings, rings[1:])):
        for k in range(CAPE_LEG_SEGS):
            k2 = (k + 1) % CAPE_LEG_SEGS
            f = bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
            f.material_index = MAT_INDEX["M_Hair" if b == 2 else "M_Fur"]   # 1 khoang vằn ngay sau nút
            faces.append((f, (pts[b] + pts[b + 1]) / 2))
    for k in range(CAPE_LEG_SEGS):
        f = bm.faces.new((rings[-1][k], rings[-1][(k + 1) % CAPE_LEG_SEGS], tip))
        f.material_index = MAT_INDEX["M_Bone"]                           # đệm bàn chân kem
        faces.append((f, pts[-1]))
    bm.normal_update()
    for f, axis_pt in faces:
        if f.normal.dot(f.calc_center_median() - axis_pt) < 0:
            f.normal_flip()
    return bm


def build_cape_knot():
    return uv_sphere(6, 4, T(CAPE_KNOT) @ S((0.054, 0.036, 0.042)))


# --- Đuôi hổ thòng sau đai, khoanh nhẹ sang trái (bên +X) — khoang đen xen cam ---------------------
TAIL_PATH = [(0.0, 0.105, 0.605), (0.018, 0.19, 0.565), (0.045, 0.245, 0.47), (0.08, 0.255, 0.36),
             (0.125, 0.225, 0.265), (0.17, 0.175, 0.21)]
TAIL_RADII = [0.034, 0.033, 0.030, 0.026, 0.022, 0.018]
TAIL_SEGS = 6


def build_tail():
    bm = bmesh.new()
    pts = [Vector(p) for p in TAIL_PATH]
    rings = []
    for i, p in enumerate(pts):
        tg = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = tg.cross(Vector((1, 0, 0)))
        if a.length < 1e-3:
            a = tg.cross(Vector((0, 1, 0)))
        a.normalize()
        b = tg.cross(a).normalized()
        r = TAIL_RADII[i]
        rings.append([bm.verts.new(p + (a * math.cos(2 * math.pi * k / TAIL_SEGS)
                                        + b * math.sin(2 * math.pi * k / TAIL_SEGS)) * r)
                      for k in range(TAIL_SEGS)])
    for i in range(len(rings) - 1):
        for k in range(TAIL_SEGS):
            k2 = (k + 1) % TAIL_SEGS
            f = bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]))
            f.material_index = MAT_INDEX["M_Hair" if i in (1, 3) else "M_Fur"]
    tip = bm.verts.new(pts[-1] + (pts[-1] - pts[-2]).normalized() * 0.06)
    for k in range(TAIL_SEGS):
        f = bm.faces.new((rings[-1][k], rings[-1][(k + 1) % TAIL_SEGS], tip))
        f.material_index = MAT_INDEX["M_Hair"]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


# --- Băng cẳng tay đỏ đất (bên +X, lật sang −X) ------------------------------------------------------
def arm_radius(x):
    """Bán kính lớn nhất của ống tay ở toạ độ x (khớp các vòng trong build_arm)."""
    pts = [(x, max(ry, rz)) for x, ry, rz in ARM_RINGS]
    for (x0, r0), (x1, r1) in zip(pts, pts[1:]):
        if x <= x1:
            return r0 + (r1 - r0) * (x - x0) / (x1 - x0)
    return pts[-1][1]


def build_bracer():
    bm = bmesh.new()
    sections = [(x, arm_radius(x) + g, arm_radius(x) + g) for x, g in ((0.47, 0.004), (0.525, 0.011), (0.58, 0.004))]
    tube(bm, sections, 8, T((0, 0, 0.92)) @ R(90, 'Y'))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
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
                    z -= 0.07                # mép rách răng cưa (bản trước 0.05)
                if j == n_rows - 1 and g % 2 == 1:
                    z -= 0.016               # mép trên cũng răng cưa nhẹ: da thú cắt thô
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


# miếng vá trên váy: (theta giữa, nửa bề ngang theo theta, z dưới, z trên, số mũi chỉ mỗi cạnh ngang / dọc)
TUNIC_PATCHES = [(math.pi / 2 + 0.55, 0.24, 0.40, 0.53, 2, 1),     # sau lưng, phía −X (đuôi khoanh sang +X)
                 (math.pi + 1.05, 0.20, 0.38, 0.48, 1, 1)]          # trước, phía −X (mảnh da thòng ở +X)


def tunic_at(theta, z, out):
    return Vector((*tunic_surface(theta, z, out), z))


def stitch(bm, a, b, width, mat):
    """Mũi chỉ: dải mỏng từ a tới b (đã nằm ngoài mặt áo), bề ngang theo hướng vuông góc trên mặt áo."""
    d = (b - a)
    n = Vector((a.x + b.x, a.y + b.y, 0)).normalized()
    across = d.cross(n).normalized() * width / 2
    f = bm.faces.new([bm.verts.new(v) for v in (a - across, b - across, b + across, a + across)])
    f.material_index = MAT_INDEX[mat]
    return f


def build_tunic_details():
    """Miếng vá da tối có mũi chỉ kem + đường chỉ dọc mép trên áo phía ngực."""
    bm = bmesh.new()
    corner_jit = [(0.02, 0.006), (-0.01, -0.004), (0.015, 0.0), (-0.02, 0.005), (0.0, -0.006), (0.01, 0.004)]
    for th0, dth, z0, z1, n_h, n_v in TUNIC_PATCHES:
        grid = []
        for r, z in enumerate((z0, z1)):
            row = []
            for c, th in enumerate((th0 - dth, th0, th0 + dth)):
                jt, jz = corner_jit[r * 3 + c]
                row.append(bm.verts.new(tunic_at(th + jt, z + jz, 0.007)))
            grid.append(row)
        for c in range(2):
            bm.faces.new((grid[0][c], grid[0][c + 1], grid[1][c + 1], grid[1][c])).material_index = MAT_INDEX["M_FurDark"]
        L = 0.009                                    # nửa chiều dài mũi chỉ (vắt ngang mép miếng vá)
        for z in (z0, z1):
            for i in range(n_h):
                th = th0 + dth * (2 * (i + 0.5) / n_h - 1) * 0.8
                stitch(bm, tunic_at(th, z - L, 0.009), tunic_at(th, z + L, 0.009), 0.0035, "M_Hide")
        for th in (th0 - dth, th0 + dth):
            for i in range(n_v):
                z = z0 + (z1 - z0) * (i + 0.5) / n_v
                r = (tunic_at(th, z, 0.0).xy.length or 0.2)
                stitch(bm, tunic_at(th - L / r, z, 0.009), tunic_at(th + L / r, z, 0.009), 0.0035, "M_Hide")
    # đường chỉ chạy dọc mép trên áo (ngực, từ nách −X tới gần dải vắt vai)
    n = 7
    for i in range(n):
        th_a = math.pi + 0.35 + (math.pi - 1.6) * i / n
        th_b = th_a + (math.pi - 1.6) / n * 0.55
        za, zb = (tunic_rows(t)[-1] - 0.03 for t in (th_a, th_b))
        stitch(bm, tunic_at(th_a, za, 0.006), tunic_at(th_b, zb, 0.006), 0.003, "M_Leather")
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.dot(Vector((c.x, c.y, 0))) < 0:
            f.normal_flip()
    return bm


def build_belt_clasp():
    """Khoá đai bằng xương: ống ngang giữa bụng, hai đầu phình như đầu xương."""
    zc = sum(BELT_Z) / 2
    y = tunic_surface(3 * math.pi / 2, zc, 0.018)[1] - 0.008
    bm = bmesh.new()
    tube(bm, [(-0.05, 0.015, 0.015), (-0.03, 0.009, 0.009), (0.03, 0.009, 0.009), (0.05, 0.015, 0.015)], 6,
         T((0, y, zc)) @ R(90, 'Y'), cap_start=True, cap_end=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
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
             ((0.035, 0.052, 0.054, 0.054), (0.14, 0.071, 0.065, 0.092), (0.25, 0.066, 0.067, 0.070))]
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
NECK_SEGS = 8
NECK_ARC = 2.1                     # chỉ dựng cung trước ±2.1 rad: nửa sau nằm trong đầu / dưới áo choàng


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
    path = [necklace_point(-NECK_ARC + 2 * NECK_ARC * i / NECK_SEGS) for i in range(NECK_SEGS + 1)]
    rings = []
    for i, p in enumerate(path):
        tangent = (path[min(i + 1, NECK_SEGS)] - path[max(i - 1, 0)]).normalized()
        n1 = tangent.cross(Vector((0, 0, 1))).normalized()
        n2 = tangent.cross(n1).normalized()
        rings.append([bm.verts.new(p + (n1 * math.cos(a) + n2 * math.sin(a)) * NECK_TUBE)
                      for a in (2 * math.pi * k / 3 for k in range(3))])
    for i in range(NECK_SEGS):
        r0, r1 = rings[i], rings[i + 1]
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
    # mặt
    add_mirrored("Eye", build_eye, "M_Hair", True, w_const("Head"))
    add_mirrored("EyeGlint", build_eye_glint, "M_Bone", False, w_const("Head"), check=False)
    add_mirrored("Brow", build_brow, "M_Hair", False, w_const("Head"), check=False)
    add("Mouth", build_mouth(), "M_Hair", False, w_const("Head"), check=False)
    add_mirrored("WarPaint", build_war_paint, "M_Ochre", False, w_const("Head"), check=False)
    # mũ da hổ (material None = theo từng mặt: da hổ / viền mõm kem / gờ trong / tai đen sau)
    add("Hood", build_hood(), None, True, w_const("Head"), check=False)
    add_mirrored("Ear", build_ear, None, True, w_const("Head"), check=False)
    add_mirrored("Fang", build_fang, "M_Bone", True, w_const("Head"))
    add("HoodStripes", build_hood_stripes(), "M_Hair", False, w_const("Head"), check=False)
    add("HoodFace", build_hood_face(), "M_Hair", False, w_const("Head"), check=False)
    add_mirrored("MuzzlePad", build_muzzle_pad, "M_Bone", True, w_const("Head"), check=False)
    add_mirrored("HoodEye", build_hood_eye, None, False, w_const("Head"), check=False)
    add_mirrored("HoodRuff", build_hood_ruff, None, "auto", w_const("Head"), check=False)
    # trang phục
    add("Capelet", build_capelet(), "M_Fur", True, w_torso, check=False)
    add("CapeStripes", build_cape_stripes(), "M_Hair", False, w_torso, check=False)
    add("CapeLeg.L", build_cape_leg(1), None, True, w_const("Chest"), check=False)
    add("CapeLeg.R", build_cape_leg(-1), None, True, w_const("Chest"), check=False)
    add("CapeKnot", build_cape_knot(), "M_Fur", True, w_const("Chest"))
    add("Tail", build_tail(), None, True, w_const("Hips"))
    add("Tunic", build_tunic(), "M_Hide", TUNIC_SMOOTH, w_clothing, check=False)
    add("TunicStrap", build_strap(), "M_Hide", False, w_torso, check=False)
    add("Belt", build_belt(), "M_Leather", False, w_clothing, check=False)
    add("BeltFlap", build_belt_flap(), "M_FurDark", False, w_clothing)
    add("BeltClasp", build_belt_clasp(), "M_Bone", True, w_clothing)
    add("TunicDetail", build_tunic_details(), None, False, w_clothing, check=False)
    add_mirrored("Legging", build_legging, "M_FurDark", True, w_side("LowerLeg"), check=False)
    add("Necklace", build_necklace(), "M_Leather", True, w_const("Chest"), check=False)
    add("Teeth", build_teeth(), "M_Bone", False, w_const("Chest"), check=False)
    add_mirrored("Bracer", build_bracer, "M_Ochre", True, w_arm)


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
        tris = 0
        for f in pbm.faces:
            nf = bm.faces.new([vmap[v] for v in f.verts])
            mi = MAT_INDEX[mat] if mat else f.material_index     # mat None: material theo từng mặt
            nf.material_index = mi
            nf.smooth = bool(smooth)
            for loop in nf.loops:
                loop[uv].uv = ((mi + 0.5) / PALETTE_CELLS, 0.5)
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
    print(f"  TOTAL TRIS    {total}   (mục tiêu ≤ 3300)")
    print(f"  Verts {len(me.vertices)}, materials {len(me.materials)}, bones {len(rig.data.bones)}, "
          f"đỉnh chưa có weight: {unweighted}")
    print("  Kích thước:", tuple(round(d, 3) for d in ob.dimensions))

    if bpy.app.background:
        out = ROOT / "blender" / "hunter.blend"
        bpy.ops.wm.save_as_mainfile(filepath=str(out))
        print("  Đã lưu", out)


if __name__ == "__main__":
    main()
