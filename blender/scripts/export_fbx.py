"""
export_fbx.py — Xuất Hunter (mesh + armature) thẳng vào Assets/Art/Characters/Hunter/Hunter.fbx theo thiết lập chuẩn cho Unity.

    blender --background blender/hunter.blend --python blender/scripts/export_fbx.py
    blender --background blender/hunter.blend --python blender/scripts/export_fbx.py -- --mesh-only

Tuỳ chọn (sau dấu --):
    --mesh-only        chỉ xuất mesh, không armature (ví dụ để upload Mixamo auto-rig).
                       Ở chế độ này "Apply Transform" được bật như CLAUDE.md.
    --apply-transform  ép bật Apply Transform cả khi có armature (KHÔNG khuyến nghị, xem dưới).
    --out PATH         đường dẫn file FBX đầu ra.
    --keep-blender-facing  không xoay 180° (mặc định có xoay để nhân vật nhìn +Z trong Unity).

Về "Apply Transform" (bake_space_transform): chính Blender ghi chú tuỳ chọn này
"known to be broken with armatures/animations". Vì vậy với bản có rig, script KHÔNG bật nó;
thay vào đó trong Unity tích "Bake Axis Conversion" (tab Model) để bỏ góc xoay −90°.
"""

import bpy
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MESH_ONLY = "--mesh-only" in argv
FORCE_APPLY = "--apply-transform" in argv
UNITY_DIR = ROOT / "Assets" / "Art" / "Characters" / "Hunter"
if "--out" in argv:
    out = Path(argv[argv.index("--out") + 1])
elif MESH_ONLY:
    out = ROOT / "blender" / "Hunter_MeshOnly.fbx"            # để upload Mixamo, không đưa vào Unity
else:
    out = (UNITY_DIR if (ROOT / "Assets").exists() else ROOT / "exports") / "Hunter.fbx"

if "Hunter" not in bpy.data.objects:
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / "blender" / "hunter.blend"))

mesh_ob = bpy.data.objects["Hunter"]
rig = bpy.data.objects.get("Hunter_Rig")

if bpy.context.object and bpy.context.object.mode != 'OBJECT':
    bpy.ops.object.mode_set(mode='OBJECT')
for ob in bpy.context.view_layer.objects:
    ob.select_set(False)
mesh_ob.select_set(True)
types = {'MESH'}
if rig and not MESH_ONLY:
    rig.select_set(True)
    types.add('ARMATURE')
    rig.data.pose_position = 'REST'      # đảm bảo xuất đúng T-pose
bpy.context.view_layer.objects.active = mesh_ob

# kiểm tra trước khi xuất: transform đã apply, origin tại gốc toạ độ
for ob in (mesh_ob, rig):
    if ob is None:
        continue
    assert ob.location.length < 1e-6, f"{ob.name}: location khác 0"
    assert all(abs(r) < 1e-6 for r in ob.rotation_euler), f"{ob.name}: rotation chưa apply"
    assert all(abs(s - 1) < 1e-6 for s in ob.scale), f"{ob.name}: scale chưa apply"


def turn_to_face_unity_forward():
    """Unity (Bake Axis Conversion) luôn đặt hướng Front của Blender (−Y) thành −Z, nên nhân vật
    sẽ quay lưng (đã kiểm chứng bằng ảnh chụp trong Unity). Xoay 180° quanh Z ngay trên DỮ LIỆU
    mesh + xương (không đổi transform object) → trong Unity nhân vật nhìn +Z.
    Chỉ làm trong phiên xuất này; hunter.blend không bị lưu lại."""
    from math import pi
    from mathutils import Matrix
    rot = Matrix.Rotation(pi, 4, 'Z')
    mesh_ob.data.transform(rot)
    mesh_ob.data.update()
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    # Lưu toàn bộ trước rồi mới gán (xương connect dùng chung head/tail với cha → tránh xoay 2 lần)
    r3 = rot.to_3x3()
    snap = {eb.name: (rot @ eb.head, rot @ eb.tail, r3 @ eb.z_axis) for eb in rig.data.edit_bones}
    for eb in rig.data.edit_bones:
        head, tail, z_axis = snap[eb.name]
        eb.head, eb.tail = head, tail
    for eb in rig.data.edit_bones:
        eb.align_roll(snap[eb.name][2])
    bpy.ops.object.mode_set(mode='OBJECT')
    hl = rig.data.bones["Hand.L"].head_local
    assert hl.x < 0 and abs(hl.y) < 1e-4, f"Xoay xương thất bại: Hand.L = {tuple(hl)}"
    bpy.context.view_layer.objects.active = mesh_ob


FACE_PLUS_Z = rig is not None and not MESH_ONLY and "--keep-blender-facing" not in argv
if FACE_PLUS_Z:
    turn_to_face_unity_forward()

apply_transform = MESH_ONLY or FORCE_APPLY or rig is None
out.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=str(out),
    use_selection=True,                       # Limit to Selected
    object_types=types,                       # Mesh (+ Armature)
    apply_unit_scale=True,
    apply_scale_options='FBX_SCALE_ALL',      # Apply Scalings: FBX All
    axis_forward='-Z',                        # Forward: -Z Forward (Unity Bake Axis Conversion bù trục; hướng nhìn do turn_to_face_unity_forward)
    axis_up='Y',                              # Up: Y Up
    bake_space_transform=apply_transform,     # Apply Transform (xem ghi chú đầu file)
    use_mesh_modifiers=True,
    mesh_smooth_type='FACE',
    use_tspace=False,
    add_leaf_bones=False,                     # không thêm xương "_end" thừa vào Unity
    primary_bone_axis='Y',
    secondary_bone_axis='X',
    use_armature_deform_only=True,
    armature_nodetype='NULL',
    bake_anim=False,
    path_mode='AUTO',
)
print(f"\n=== EXPORTED {out}  (armature={'ARMATURE' in types}, apply_transform={apply_transform}, face_plus_z={FACE_PLUS_Z}) ===")
