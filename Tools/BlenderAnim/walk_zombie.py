# Headless Blender: key a procedural clip onto a VARCO-rigged character and export <Name>@<Clip>.fbx.
# usage: blender -b --python anim.py -- <char.fbx> <clip> <out.fbx> [preview_dir]
import bpy, sys, math, os
from mathutils import Matrix, Quaternion, Vector

args = sys.argv[sys.argv.index('--') + 1:]
src, clip, out = args[0], args[1], args[2]
prev = args[3] if len(args) > 3 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
mesh = [o for o in bpy.data.objects if o.type == 'MESH'][0]
pb = arm.pose.bones
D = math.radians

# Rig axes (from rest dump): up +Z, forward -Y, character's left +X.
def rot(bone, x=0, y=0, z=0):
    """Rotate bone about world-aligned axes (degrees) relative to its parent; returns local quaternion."""
    B = arm.data.bones[bone].matrix_local.to_3x3()
    Rw = (Matrix.Rotation(D(z), 3, 'Z') @ Matrix.Rotation(D(y), 3, 'Y') @ Matrix.Rotation(D(x), 3, 'X'))
    return (B.inverted() @ Rw @ B).to_quaternion()

def loc(bone, v):
    B = arm.data.bones[bone].matrix_local.to_3x3()
    return B.inverted() @ Vector(v)

def key(frame, pose):
    for name, val in pose.items():
        p = pb[name]
        if isinstance(val, Vector):
            p.location = val; p.keyframe_insert('location', frame=frame)
        else:
            p.rotation_mode = 'QUATERNION'; p.rotation_quaternion = val
            p.keyframe_insert('rotation_quaternion', frame=frame)

S = lambda p, ph=0: math.sin(2 * math.pi * (p + ph))
C = lambda p, ph=0: math.cos(2 * math.pi * (p + ph))
Hh = arm.data.bones['Hips'].head_local.z  # hip height scales translations

def zombie_walk(p):
    # Limping shamble: left leg steps, right leg drags stiffly. Arms reach forward, torso hunched.
    lstep = S(p)                       # +: left leg forward half
    return {
        'Hips': loc('Hips', (0.03 * Hh * S(p), 0, -0.04 * Hh * abs(S(p)) - 0.03 * Hh)),
        'Hips_r': rot('Hips', x=0, y=6 * S(p), z=8 * S(p)),
        'Spine': rot('Spine', x=16, y=-4 * S(p)),
        'Spine1': rot('Spine1', x=8, z=-5 * S(p)),
        'Spine2': rot('Spine2', x=6),
        'Neck': rot('Neck', x=-10, y=14),
        'Head': rot('Head', x=-6, y=10 + 5 * S(p, 0.25)),
        'LeftArm': rot('LeftArm', z=-75, y=18 + 6 * S(p, 0.3)),
        'LeftForeArm': rot('LeftForeArm', z=-12, y=-8),
        'LeftHand': rot('LeftHand', y=25 + 8 * S(p, 0.5)),
        'RightArm': rot('RightArm', z=68, y=-30 - 6 * S(p, 0.8)),
        'RightForeArm': rot('RightForeArm', z=20, y=6),
        'RightHand': rot('RightHand', y=-30),
        'LeftUpLeg': rot('LeftUpLeg', x=-26 * lstep - 12),
        'LeftLeg': rot('LeftLeg', x=40 * max(0.0, C(p, -0.05)) + 6),
        'LeftFoot': rot('LeftFoot', x=-12 * max(0.0, C(p)) + 8 * lstep),
        'RightUpLeg': rot('RightUpLeg', x=16 * lstep - 6, z=-10),
        'RightLeg': rot('RightLeg', x=8 + 6 * max(0.0, -C(p))),
        'RightFoot': rot('RightFoot', x=14, z=-12),
    }

CLIPS = {'Walk': (zombie_walk, 48)}
fn, length = CLIPS[clip]
for f in range(0, length + 1, 4):
    pose = fn((f % length) / length)
    hr = pose.pop('Hips_r', None)
    key(f, pose)
    if hr is not None:
        p = pb['Hips']; p.rotation_mode = 'QUATERNION'; p.rotation_quaternion = hr
        p.keyframe_insert('rotation_quaternion', frame=f)

sc = bpy.context.scene
sc.render.fps = 30
sc.frame_start, sc.frame_end = 0, length
act = arm.animation_data.action
act.name = clip
for fc in act.fcurves:
    for k in fc.keyframe_points: k.interpolation = 'BEZIER'

if prev:
    os.makedirs(prev, exist_ok=True)
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.light = 'STUDIO'
    sc.render.resolution_x, sc.render.resolution_y = 320, 400
    sc.render.film_transparent = False
    h = mesh.dimensions.z
    for ang, tag in [(35, 'q'), (90, 's')]:  # 0 = front (-Y), 90 = character's left side (+X)
        cam = bpy.data.objects.new('cam' + tag, bpy.data.cameras.new('c'))
        sc.collection.objects.link(cam)
        r = h * 3.2; a = math.radians(ang)
        cam.location = (r * math.sin(a), -r * math.cos(a), h * 0.6)
        d = Vector((0, 0, h * 0.5)) - cam.location
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = 50
        sc.camera = cam
        for f in range(0, length, 6):
            sc.frame_set(f)
            sc.render.filepath = os.path.join(prev, f'{tag}_{f:03d}.png')
            bpy.ops.render.render(write_still=True)

bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True); mesh.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0)
print('EXPORTED', out, length)
