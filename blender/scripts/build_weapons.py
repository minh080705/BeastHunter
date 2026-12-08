"""
build_weapons.py — Dựng vũ khí low-poly: súng trường (Rifle), cung (Bow, có xương kéo dây), mũi tên (Arrow).

    blender --background --python blender/scripts/build_weapons.py
    blender --background --python blender/scripts/build_weapons.py -- --render   # + ảnh kiểm tra

Kết quả: blender/weapons.blend. Xuất FBX bằng export_weapons.py.

Quy ước vũ khí (khác nhân vật!):
  - Hướng bắn = +Y của Blender  → +Z trong Unity (Bake Axis Conversion), Z lên, +X = bên phải vũ khí.
  - Gốc toạ độ (0,0,0) = điểm cầm của TAY CHÍNH (Grip_Main):
      Rifle: tay phải ở cổ báng;  Bow: tay trái ở chuôi cung;  Arrow: đuôi tên (khấc dây).
  - Các điểm mốc là Empty → sang Unity thành Transform con: Grip_Main, Grip_Support, Muzzle, ArrowRest, Tip.
  - Bow có armature Bow_Rig: xương Bow_Root + Nock (điểm giữa dây). Kéo Nock về −Y (Unity −Z) → dây cong chữ V,
    đầu cánh cung cong theo nhẹ.
"""

import bpy
import bmesh
import math
import sys
from pathlib import Path
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_hunter as bh  # dùng lại helper hình học (T, S, R, tube, pyramid, ...)  # noqa: E402

T, S, R = bh.T, bh.S, bh.R
ROOT = Path(__file__).resolve().parents[2]

MATERIALS = [  # tên, hex sRGB  (M_Leather, M_Bone trùng với nhân vật → Unity remap về material của nhân vật)
    ("M_Wood", "A9693A"),   # sáng hơn bản đầu (8A5A2B) để nổi trên nền cỏ
    ("M_Metal", "3A3F44"),
    ("M_Leather", "3B2A1C"),
    ("M_Bone", "EFE6D2"),
    ("M_Stone", "9A968E"),
    ("M_Feather", "C8402E"),
    ("M_String", "E8DCC0"),
]

WEAPONS = ("Rifle", "Bow", "Arrow")


# ---------------------------------------------------------------------------
# Helper dựng hình vào một bmesh chung, gán material theo từng khối
# ---------------------------------------------------------------------------
class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.mats = []            # danh sách tên material theo thứ tự slot

    def part(self, mat, fn, *args, **kw):
        if mat not in self.mats:
            self.mats.append(mat)
        before = set(self.bm.faces)
        fn(self.bm, *args, **kw)
        idx = self.mats.index(mat)
        for f in self.bm.faces:
            if f not in before:
                f.material_index = idx

    def mat_of(self, v):
        return self.mats[v.link_faces[0].material_index] if v.link_faces else None


def box(bm, center, size, rot=None):
    m = T(center) @ (rot if rot is not None else T((0, 0, 0))) @ S(size)
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def prism(bm, pts_yz, x0, x1):
    """Lăng trụ từ profile lồi trong mặt phẳng YZ (nhìn ngang), đùn theo X từ x0 đến x1."""
    a = [bm.verts.new((x0, y, z)) for y, z in pts_yz]
    b = [bm.verts.new((x1, y, z)) for y, z in pts_yz]
    n = len(pts_yz)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(a)
    bm.faces.new(list(reversed(b)))


def tube_along_y(bm, y0, y1, radius, segments, x=0.0, z=0.0, caps=True):
    # trục Z cục bộ xoay −90° quanh X → chạy dọc +Y
    bh.tube(bm, [(y0, radius, radius), (y1, radius, radius)], segments,
            T((x, 0, z)) @ R(-90, 'X'), cap_start=caps, cap_end=caps)


def sweep(bm, path, widths, thicks, segments=6, caps=True):
    """Ống tiết diện elip chạy theo đường cong nằm trong mặt phẳng YZ.
    widths: bán kính theo X; thicks: bán kính theo pháp tuyến trong mặt phẳng YZ. Trả về danh sách vòng."""
    rings = []
    n = len(path)
    for i, p in enumerate(path):
        t = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        side = Vector((1, 0, 0))
        nrm = t.cross(side).normalized()
        ring = []
        for k in range(segments):
            a = 2 * math.pi * k / segments
            ring.append(bm.verts.new(p + side * (widths[i] * math.cos(a)) + nrm * (thicks[i] * math.sin(a))))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(segments):
            k2 = (k + 1) % segments
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
    if caps:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    return rings


# ---------------------------------------------------------------------------
# Súng trường — dài ~0.9 m, báng ngắn kiểu chibi (tay nhân vật chỉ với tới ~0.49 m), gốc ở gần cổ báng
# ---------------------------------------------------------------------------
RIFLE_EMPTIES = {
    "Grip_Main": (0.0, -0.01, -0.005),     # tay phải nắm cổ báng
    "Grip_Support": (0.0, 0.12, -0.01),    # tay trái đỡ ở đoạn quấn da (sát cò để tay ngắn với tới)
    "Muzzle": (0.0, 0.675, 0.052),         # đầu nòng (spawn đạn / hiệu ứng)
}


def build_rifle():
    # Phóng to / làm dày so với bản đầu (0.72 m) để nhìn từ camera sau lưng (~4 m) vẫn thấy rõ;
    # khoảng cách hai chỗ nắm giữ nguyên (tay chibi ngắn).
    b = Builder()
    # báng sau
    b.part("M_Wood", prism, [(-0.21, -0.085), (-0.21, 0.04), (-0.03, 0.026), (-0.03, -0.04)], -0.036, 0.036)
    b.part("M_Leather", prism, [(-0.226, -0.088), (-0.226, 0.043), (-0.21, 0.041), (-0.21, -0.086)], -0.038, 0.038)
    # thân gỗ trước (cổ báng + ốp nòng)
    b.part("M_Wood", prism, [(-0.035, -0.04), (-0.035, 0.026), (0.43, 0.026), (0.43, -0.006), (0.39, -0.034)],
           -0.03, 0.03)
    b.part("M_Leather", prism, [(0.09, -0.037), (0.09, 0.03), (0.15, 0.03), (0.15, -0.037)], -0.033, 0.033)
    # phần kim loại
    b.part("M_Metal", box, (0, 0.06, 0.05), (0.054, 0.18, 0.05))                      # hộp khoá nòng
    b.part("M_Metal", tube_along_y, 0.13, 0.66, 0.019, 8, z=0.052)                    # nòng
    b.part("M_Metal", tube_along_y, 0.635, 0.675, 0.025, 8, z=0.052)                  # vành đầu nòng
    b.part("M_Metal", box, (0, 0.645, 0.083), (0.01, 0.014, 0.03))                    # đầu ngắm
    b.part("M_Metal", box, (0, 0.12, 0.08), (0.026, 0.012, 0.014))                    # thước ngắm
    b.part("M_Metal", lambda bm: bh.tube(bm, [(0.026, 0.008, 0.008), (0.068, 0.008, 0.008)], 6,
                                         T((0, 0.03, 0.052)) @ R(90, 'Y'), cap_end=True))  # tay kéo khoá nòng (+X)
    b.part("M_Metal", lambda bm: bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=4, radius=0.015,
                                                           matrix=T((0.076, 0.03, 0.052))))
    b.part("M_Metal", box, (0, 0.03, -0.066), (0.01, 0.07, 0.007))                    # vòng cò
    b.part("M_Metal", box, (0, 0.062, -0.052), (0.01, 0.006, 0.03))
    b.part("M_Metal", box, (0, 0.035, -0.05), (0.006, 0.006, 0.024))                  # cò
    # bùa răng thú treo dưới ốp nòng
    b.part("M_Bone", lambda bm: bh.pyramid(bm, 4, 0.016, 0.05, T((0.0, 0.29, -0.036)) @ R(180, 'X')))
    bmesh.ops.recalc_face_normals(b.bm, faces=b.bm.faces[:])
    return b


# ---------------------------------------------------------------------------
# Cung — cao ~1.1 m, cầm tay trái ở chuôi (gốc toạ độ), dây ở phía −Y (phía người bắn)
# ---------------------------------------------------------------------------
BOW_HALF = 0.55        # cao 1.1 m (bản đầu 0.9 m): to, dày để nhìn từ camera sau lưng vẫn thấy rõ
NOCK_Z = 0.03          # điểm khấc dây / tên nằm cao hơn nắm tay một chút


def bow_curve(z):
    a = abs(z) / BOW_HALF   # cong về phía người bắn, mũi hơi cong ngược (dáng giữ nguyên khi đổi cỡ)
    return BOW_HALF * (-0.289 * a ** 2 + 1.125 * max(0.0, a - 0.8) ** 2)


TIP_Y = bow_curve(BOW_HALF * 0.985)
BOW_EMPTIES = {
    "Grip_Main": (0.0, 0.0, 0.0),                 # tay trái nắm chuôi
    "ArrowRest": (-0.033, 0.0, NOCK_Z),           # tên tựa bên trái thân cung
}


def build_bow():
    b = Builder()
    zs = [BOW_HALF * (2 * i / 14 - 1) for i in range(15)]
    path = [Vector((0, bow_curve(z), z)) for z in zs]
    taper = [1 - 0.55 * abs(z) / BOW_HALF for z in zs]
    b.part("M_Wood", sweep, path, [0.03 * t for t in taper], [0.02 * t for t in taper], 6)
    b.part("M_Leather", lambda bm: bh.tube(bm, [(-0.075, 0.033, 0.027), (0.075, 0.033, 0.027)], 8, T((0, 0.0, 0)),
                                           cap_start=True, cap_end=True))                   # quấn da ở chuôi
    for sgn in (1, -1):                                                                     # mũi cung bằng xương
        tip = Vector((0, bow_curve(BOW_HALF), sgn * BOW_HALF))
        b.part("M_Bone", lambda bm, tip=tip, sgn=sgn: bh.pyramid(
            bm, 4, 0.017, 0.065, T(tip) @ (R(0, 'X') if sgn > 0 else R(180, 'X'))))
    # dây cung: đỉnh → khấc (giữa) → đáy; vòng giữa sẽ gán cho xương Nock
    sp = [Vector((0, TIP_Y, BOW_HALF * 0.985)), Vector((0, TIP_Y, NOCK_Z)), Vector((0, TIP_Y, -BOW_HALF * 0.985))]
    b.part("M_String", sweep, sp, [0.005] * 3, [0.005] * 3, 4)
    bmesh.ops.recalc_face_normals(b.bm, faces=b.bm.faces[:])
    return b


def bow_weights(b, v):
    """{bone: weight}. Dây: vòng giữa 100% Nock. Cánh cung: cong nhẹ theo Nock ở hai đầu."""
    mat = b.mat_of(v)
    if mat == "M_String":
        return {"Nock": 1.0} if abs(v.co.z - NOCK_Z) < 0.01 else {"Bow_Root": 1.0}
    if mat in ("M_Wood", "M_Bone"):
        w = 0.12 * min(1.0, abs(v.co.z) / BOW_HALF) ** 2
        return {"Bow_Root": 1 - w, "Nock": w}
    return {"Bow_Root": 1.0}


# ---------------------------------------------------------------------------
# Mũi tên — dài 0.64 m, gốc ở khấc đuôi
# ---------------------------------------------------------------------------
ARROW_EMPTIES = {"Nock": (0.0, 0.0, 0.0), "Tip": (0.0, 0.64, 0.0)}


def fletch(bm, angle):
    """Một cặp lông đuôi (2 phía đối xứng) quay quanh trục Y, mặt đôi."""
    rot = R(angle, 'Y')
    for sgn in (1, -1):
        pts = [(0.03, 0.006), (0.03, 0.028), (0.075, 0.022), (0.13, 0.006)]   # (y, khoảng cách từ trục)
        vs = [bm.verts.new(rot @ Vector((sgn * r, y, 0))) for y, r in pts]
        f = bm.faces.new(vs)
        bm.faces.new([bm.verts.new(v.co) for v in reversed(vs)])            # mặt sau
        _ = f


def build_arrow():
    b = Builder()
    b.part("M_Wood", tube_along_y, 0.0, 0.57, 0.008, 6)
    b.part("M_Leather", tube_along_y, 0.535, 0.575, 0.011, 6)                       # buộc đầu tên
    b.part("M_Stone", lambda bm: bh.pyramid(bm, 4, 0.025, 0.085,
                                            T((0, 0.565, 0)) @ R(-90, 'X') @ S((1.0, 0.35, 1.0))))  # mũi đá dẹt
    b.part("M_Feather", fletch, 0)
    b.part("M_Feather", fletch, 90)
    return b


# ---------------------------------------------------------------------------
# Tạo object / armature / empty
# ---------------------------------------------------------------------------
def cleanup():
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        return
    names = set()
    for w in WEAPONS:
        names |= {w + "_Mesh", w + "_Rig", *(f"{w}.{e}" for e in ("Grip_Main", "Grip_Support", "Muzzle",
                                                                   "ArrowRest", "Nock", "Tip"))}
    for n in names:
        ob = bpy.data.objects.get(n)
        if ob:
            bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures):
        for d in list(coll):
            if d.users == 0:
                coll.remove(d)


def make_materials():
    for name, hx in MATERIALS:
        old = bpy.data.materials.get(name)
        if old:
            bpy.data.materials.remove(old)
        rgba = (*[bh.srgb_to_linear(c) for c in bh.hex_to_srgb(hx)], 1.0)
        m = bpy.data.materials.new(name)
        if m.node_tree is None:
            m.use_nodes = True
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = 0.6
        m.diffuse_color = rgba


def get_collection(name):
    coll = bpy.data.collections.get(name)
    if coll is None:
        coll = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(coll)
    return coll


def finish_mesh(name, b, coll, weight_fn=None, bones=()):
    me = bpy.data.meshes.new(name)
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    if weight_fn:
        for bn in bones:
            ob.vertex_groups.new(name=bn)
        gidx = {vg.name: vg.index for vg in ob.vertex_groups}
        deform = b.bm.verts.layers.deform.verify()
        for v in b.bm.verts:
            for bn, w in weight_fn(b, v).items():
                if w > 1e-3:
                    v[deform][gidx[bn]] = w
    for f in b.bm.faces:
        f.smooth = False
    b.bm.to_mesh(me)
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    b.bm.free()
    for m in b.mats:
        me.materials.append(bpy.data.materials[m])
    return ob, tris


def add_empties(weapon, empties, coll):
    # Tên object trong Blender phải duy nhất → "Rifle.Grip_Main"; export_weapons.py đổi về "Grip_Main" lúc xuất
    for n, loc in empties.items():
        e = bpy.data.objects.new(f"{weapon}.{n}", None)
        e.empty_display_type = 'ARROWS'
        e.empty_display_size = 0.05
        e.location = loc
        coll.objects.link(e)


def build_bow_rig(coll, mesh_ob):
    arm = bpy.data.armatures.new("Bow_Armature")
    rig = bpy.data.objects.new("Bow_Rig", arm)
    coll.objects.link(rig)
    rig.show_in_front = True
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    root = arm.edit_bones.new("Bow_Root")
    root.head, root.tail = Vector((0, 0, 0)), Vector((0, 0, 0.1))
    nock = arm.edit_bones.new("Nock")
    nock.head, nock.tail = Vector((0, TIP_Y, NOCK_Z)), Vector((0, TIP_Y - 0.08, NOCK_Z))
    nock.parent = root
    nock.align_roll(Vector((0, 0, 1)))
    bpy.ops.object.mode_set(mode='OBJECT')
    mesh_ob.parent = rig
    mesh_ob.modifiers.new("Armature", 'ARMATURE').object = rig
    return rig


def main():
    cleanup()
    make_materials()
    report = []

    coll = get_collection("Rifle")
    _, tris = finish_mesh("Rifle_Mesh", build_rifle(), coll)
    add_empties("Rifle", RIFLE_EMPTIES, coll)
    report.append(("Rifle", tris))

    coll = get_collection("Bow")
    ob, tris = finish_mesh("Bow_Mesh", build_bow(), coll, bow_weights, ("Bow_Root", "Nock"))
    build_bow_rig(coll, ob)
    add_empties("Bow", BOW_EMPTIES, coll)
    report.append(("Bow", tris))

    coll = get_collection("Arrow")
    _, tris = finish_mesh("Arrow_Mesh", build_arrow(), coll)
    add_empties("Arrow", ARROW_EMPTIES, coll)
    report.append(("Arrow", tris))

    print("\n=== WEAPONS BUILD REPORT ===")
    for name, tris in report:
        ob = bpy.data.objects[name + "_Mesh"]
        print(f"  {name:<6}{tris:>5} tris   dims {tuple(round(d, 3) for d in ob.dimensions)}  "
              f"materials {[m.name for m in ob.data.materials]}")

    if bpy.app.background:
        out = ROOT / "blender" / "weapons.blend"
        bpy.ops.wm.save_as_mainfile(filepath=str(out))
        print("  Đã lưu", out)
    if "--render" in sys.argv:
        render_previews()


def render_previews():
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.render.resolution_x, scene.render.resolution_y = 1000, 700
    sh = scene.display.shading
    sh.light, sh.color_type = 'STUDIO', 'MATERIAL'
    sh.show_object_outline = True
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.75, 0.78, 0.82)
    # dàn hàng để chụp: dời tạm các collection (không lưu)
    offsets = {"Rifle": Vector((0, 0, 0.35)), "Bow": Vector((0, 0.15, -0.25)), "Arrow": Vector((0, -0.2, -0.05))}
    for name, off in offsets.items():
        for ob in bpy.data.collections[name].objects:
            if ob.parent is None:
                ob.location += off
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type, cam_data.ortho_scale = 'ORTHO', 1.25
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    target = Vector((0, 0.1, 0.05))
    out_dir = ROOT / "blender" / "previews"
    out_dir.mkdir(parents=True, exist_ok=True)
    for tag, loc in (("side", Vector((4, 0.1, 0.05))), ("three_quarter", Vector((3, -2.2, 1.6)))):
        cam.location = loc
        cam.rotation_euler = (target - loc).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = str(out_dir / f"weapons_{tag}.png")
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
