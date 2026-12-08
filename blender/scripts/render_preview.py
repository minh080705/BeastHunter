"""
render_preview.py — Render ảnh kiểm tra (T-pose + tư thế thử để xem skin weights).

    blender --background blender/hunter.blend --python blender/scripts/render_preview.py

Ảnh lưu vào blender/previews/. Không ghi đè hunter.blend.
"""

import bpy
import math
from pathlib import Path
from mathutils import Quaternion, Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "blender" / "previews"
OUT.mkdir(exist_ok=True)

if "Hunter" not in bpy.data.objects:
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / "blender" / "hunter.blend"))

scene = bpy.context.scene
scene.render.engine = 'BLENDER_WORKBENCH'
scene.render.resolution_x = 800
scene.render.resolution_y = 900
scene.render.film_transparent = False
sh = scene.display.shading
sh.light = 'STUDIO'
sh.color_type = 'MATERIAL'
sh.show_object_outline = True
sh.show_cavity = True
sh.cavity_type = 'WORLD'
if scene.world is None:
    scene.world = bpy.data.worlds.new("World")
scene.world.color = (0.75, 0.78, 0.82)

rig = bpy.data.objects["Hunter_Rig"]
rig.hide_render = True

cam_data = bpy.data.cameras.new("PreviewCam")
cam_data.type = 'ORTHO'
cam_data.ortho_scale = 2.0
cam = bpy.data.objects.new("PreviewCam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam

TARGET = Vector((0, 0, 0.86))
VIEWS = {
    "front": Vector((0, -6, 0.86)),
    "three_quarter": Vector((4.2, -4.2, 2.2)),
    "side": Vector((6, 0, 0.86)),
    "back": Vector((-3.5, 5, 1.6)),
    "below": Vector((2.5, -4.5, -1.2)),
}


def shoot(tag, views):
    for name in views:
        cam.location = VIEWS[name]
        cam.rotation_euler = (TARGET - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = str(OUT / f"{tag}_{name}.png")
        bpy.ops.render.render(write_still=True)


shoot("tpose", ["front", "three_quarter", "side", "back", "below"])


# --- Cận mặt: mắt, lông mày, mũ da hổ (nanh, tai, viền mõm) -----------------------------
FACE_TARGET = Vector((0, 0, 1.24))
FACE_VIEWS = {
    "front": Vector((0, -6, 1.30)),
    "three_quarter": Vector((4.0, -4.6, 1.75)),
    "side": Vector((6, 0, 1.30)),
    "low": Vector((2.2, -5.0, 0.3)),
}


def shoot_face():
    sh.show_specular_highlight = True
    cam_data.ortho_scale = 0.95
    for name, loc in FACE_VIEWS.items():
        cam.location = loc
        cam.rotation_euler = (FACE_TARGET - loc).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = str(OUT / f"face_{name}.png")
        bpy.ops.render.render(write_still=True)
    cam_data.ortho_scale = 2.0


shoot_face()


# --- Tư thế thử: kiểm tra khuỷu tay, đầu gối, găng tay, vạt áo -------------------
def rot(bone, world_axis, deg):
    pb = rig.pose.bones[bone]
    axis = pb.bone.matrix_local.to_3x3().inverted() @ Vector(world_axis)
    pb.rotation_mode = 'QUATERNION'
    pb.rotation_quaternion = Quaternion(axis.normalized(), math.radians(deg))


# --- Thế đứng (gần giống clip Idle trong Unity): hạ hông, chân dạng, gối chùng, chân trái bước lên -------
def set_bone(name, head, tail):
    """Đặt xương theo hướng head→tail (toạ độ armature), xoay tối thiểu so với rest để giữ roll."""
    pb = rig.pose.bones[name]
    rest = pb.bone.matrix_local
    q = (rest.to_3x3() @ Vector((0, 1, 0))).normalized().rotation_difference((tail - head).normalized())
    m = (q.to_matrix() @ rest.to_3x3()).to_4x4()
    m.translation = head
    pb.matrix = m
    bpy.context.view_layer.update()


def two_bone(upper, lower, target, pole):
    pu, pl = rig.pose.bones[upper], rig.pose.bones[lower]
    a = pu.head.copy()
    l1, l2 = pu.bone.length, pl.bone.length
    to = target - a
    d = min(to.length, l1 + l2 - 1e-4)
    dv = to.normalized()
    x = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
    h = math.sqrt(max(0.0, l1 * l1 - x * x))
    pv = pole - a
    pv = (pv - dv * pv.dot(dv)).normalized()
    mid = a + dv * x + pv * h
    set_bone(upper, a, mid)
    set_bone(lower, mid, a + dv * d)
    return math.degrees((mid - a).angle(a + dv * d - mid))     # 0° = thẳng


def stance():
    hips = rig.pose.bones["Hips"]
    m = hips.bone.matrix_local.copy()
    m.translation.z -= STANCE_DROP
    hips.matrix = m
    bpy.context.view_layer.update()
    for side, (ankle, toe_out, pole) in STANCE_FEET.items():
        bend = two_bone("UpperLeg" + side, "LowerLeg" + side, Vector(ankle), Vector(pole))
        foot = rig.pose.bones["Foot" + side]
        rest_vec = foot.bone.tail_local - foot.bone.head_local
        rest_vec.rotate(Quaternion((0, 0, 1), math.radians(toe_out)))
        set_bone("Foot" + side, foot.head.copy(), foot.head + rest_vec)
        print(f"  {side}: gối gập {bend:.1f}°, cổ chân z={foot.head.z:.3f}")
    for side, s in ((".L", 1), (".R", -1)):           # tay buông (giống Idle)
        two_bone("UpperArm" + side, "LowerArm" + side, Vector((0.25 * s, -0.02, 0.56)), Vector((0.22 * s, 0.25, 0.70)))


# Toạ độ Blender (nhìn −Y, +X = bên trái nhân vật). Unity (x, y, z) = Blender (−x, z, −y).
STANCE_DROP = 0.02
STANCE_FEET = {  # cổ chân, góc xoay mũi chân ra ngoài, hướng đầu gối
    ".L": ((0.15, -0.08, 0.07), 12, (0.20, -0.40, 0.30)),    # chân trái bước lên trước
    ".R": ((-0.16, 0.06, 0.07), -28, (-0.25, -0.35, 0.30)),  # chân phải lùi sau, mũi chân xoay ngoài
}
stance()
shoot("stance", ["front", "three_quarter", "side", "back"])
for pb in rig.pose.bones:
    pb.matrix_basis.identity()
bpy.context.view_layer.update()

rot("UpperArm.L", (0, 1, 0), 60)
rot("UpperArm.R", (0, 1, 0), -60)
rot("LowerArm.L", (0, 0, 1), -70)
rot("LowerArm.R", (0, 0, 1), 70)
rot("Fingers.L", (0, 1, 0), 80)
rot("Fingers.R", (0, 1, 0), -80)
rot("Thumb.R", (0, 0, 1), 40)
rot("UpperLeg.L", (1, 0, 0), -50)
rot("LowerLeg.L", (1, 0, 0), 75)
rot("UpperLeg.R", (1, 0, 0), 20)
rot("Head", (0, 1, 0), 12)
rot("Spine", (0, 0, 1), 10)
bpy.context.view_layer.update()
shoot("pose", ["front", "three_quarter", "side"])
print("Previews ->", OUT)
