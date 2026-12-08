"""
export_weapons.py — Xuất từng vũ khí trong weapons.blend ra Assets/Art/Weapons/<Tên>.fbx

    blender --background blender/weapons.blend --python blender/scripts/export_weapons.py
    blender --background blender/weapons.blend --python blender/scripts/export_weapons.py -- Bow   # chỉ 1 món

Vũ khí đã được dựng sẵn hướng +Y (Blender) = +Z (Unity) nên KHÔNG cần xoay 180° như nhân vật.
Thiết lập trục giống nhân vật: −Z Forward, Y Up, không Apply Transform; Unity bật Bake Axis Conversion.
Empty "Rifle.Grip_Main" được đổi tên thành "Grip_Main" lúc xuất (Blender bắt tên object phải duy nhất).
"""

import bpy
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets" / "Art" / "Weapons"
ALL = ("Rifle", "Bow", "Arrow")

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
targets = [a for a in argv if a in ALL] or list(ALL)

if "Rifle_Mesh" not in bpy.data.objects:
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / "blender" / "weapons.blend"))

if bpy.context.object and bpy.context.object.mode != 'OBJECT':
    bpy.ops.object.mode_set(mode='OBJECT')
OUT_DIR.mkdir(parents=True, exist_ok=True)

for name in targets:
    objs = list(bpy.data.collections[name].objects)
    for ob in bpy.context.view_layer.objects:
        ob.select_set(False)
    renamed = []
    for ob in objs:
        ob.select_set(True)
        prefix = name + "."
        if ob.type == 'EMPTY' and ob.name.startswith(prefix):
            old = ob.name
            ob.name = old[len(prefix):]
            renamed.append((ob, old))
        if ob.type == 'ARMATURE':
            ob.data.pose_position = 'REST'
    bpy.context.view_layer.objects.active = next(o for o in objs if o.type == 'MESH')

    out = OUT_DIR / f"{name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(out),
        use_selection=True,
        object_types={'MESH', 'EMPTY', 'ARMATURE'},
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        bake_space_transform=False,
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        add_leaf_bones=False,
        primary_bone_axis='Y',
        secondary_bone_axis='X',
        use_armature_deform_only=True,
        armature_nodetype='NULL',
        bake_anim=False,
    )
    for ob, old in renamed:
        ob.name = old
    print(f"=== EXPORTED {out}  ({len(objs)} objects: {', '.join(sorted(o.name for o in objs))})")
