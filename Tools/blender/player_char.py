# Builds the third-person player robot (models/characters/survivor), exported as a skinned bind-pose FBX.
# Animation is done in game by posing the bones from code (godot/Code/Player/PlayerRig.cs). Keep the bone names,
# joint positions and material slots (frame, body, accent, metal, glow): rigs, ragdoll, picker dances and skins rely on them.
#   blender -b --factory-startup --python player_char.py
import bpy, math, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(globals().get("__file__") or r"C:/Users/smitt/Documents/zombie_survival/Tools/blender/player_char.py"))
HELPERS = open(os.path.join(HERE, "fps_rifle.py"), encoding="utf-8").read().split("# ---------------------------------------------------------------- rig layout")[0]
exec(HELPERS)

# The Godot game's copy (the s&box one in Assets/ is left alone).
OUT = os.environ.get("CHAR_OUT", os.path.join(HERE, "..", "..", "godot", "assets", "models", "characters", "survivor"))
NAME = "survivor"
MATSET = "materials/characters/survivor"

PALETTE = {
    "body": (0.74, 0.78, 0.82), "frame": (0.17, 0.18, 0.21), "metal": (0.88, 0.90, 0.93),
    "accent": (0.95, 0.52, 0.14), "glow": (0.35, 0.95, 0.9),
}

def build_materials():
    for k, c in PALETTE.items():
        MATS[k] = mat(k, (*c, 1), 0.6)

S = (1, -1)   # +Y is the character's left
SIDE = {"L": 1, "R": -1}

SHOULDER = {s: Vector((0, SIDE[s] * 9.5, 56.0)) for s in SIDE}
ELBOW = {s: SHOULDER[s] + Vector((0, SIDE[s] * 1.8, -12.4)) for s in SIDE}
WRIST = {s: ELBOW[s] + Vector((0, SIDE[s] * 1.6, -11.4)) for s in SIDE}
HIP = {s: Vector((0, SIDE[s] * 4.8, 34.5)) for s in SIDE}
KNEE = {s: Vector((0.6, SIDE[s] * 4.8, 18.8)) for s in SIDE}
ANKLE = {s: Vector((0, SIDE[s] * 4.8, 5.2)) for s in SIDE}

def cyl_y(center, r, length, bone, material, verts=20):
    c = Vector(center)
    return tube(c - Vector((0, length / 2, 0)), c + Vector((0, length / 2, 0)), r, r, bone, material, verts)

X, Z = Vector((1, 0, 0)), Vector((0, 0, 1))

def head_top(x):
    """Height of the helmet's crown at x (on the centre line)."""
    u = min(abs((x - 0.3) / 6.5), 1.0)
    return 65.4 + 6.1 * (1 - u ** 2.6) ** (1 / 2.6)

def build_meshes():
    """Smooth hard-surface robot. Every armour shell is rigid on its bone; every joint is a ball centred on the
    pivot that the shells either side dome round, so bends never open a gap; the waist and neck are ribbed
    bellows that blend between their bones."""
    # ---- pelvis, belt, waist
    blob((0.3, 0, 36.2), (4.9, 6.7, 3.5), "pelvis", "body", p=3.0, pz=2.6, segs=32, rings=16)
    blob((0.3, 0, 38.7), (5.15, 7.0, 1.05), "pelvis", "frame", p=3.2, pz=5.0, segs=32, rings=10)        # belt
    blob((5.35, 0, 38.5), (0.6, 1.9, 1.25), "pelvis", "accent", p=4, pz=4, segs=20, rings=10)           # buckle
    blob((4.15, 0, 34.6), (1.15, 3.1, 2.3), "pelvis", "body", p=3.6, pz=3.0, segs=24, rings=12)        # front plate
    bellows = []
    for i in range(8):
        z = 38.4 + i * 0.85
        k = 0.0 if i % 2 == 0 else -0.55
        bellows.append(((0.3, 0, z), 4.4 + k, 5.0 + k, 2.6))
    loft(bellows, "pelvis", "frame", up=X, segs=32, blend=("pelvis", "spine", 0.25, 0.8), name="waist")
    # ---- chest
    chest = [((0.2, 0, 43.4), 4.1, 5.2, 3.0), ((0.3, 0, 44.6), 4.6, 6.0, 3.0), ((0.5, 0, 47.0), 5.2, 6.9, 3.2),
             ((0.7, 0, 50.0), 5.7, 7.8, 3.4), ((0.6, 0, 53.0), 5.75, 8.4, 3.5), ((0.4, 0, 55.4), 5.3, 8.3, 3.4),
             ((0.3, 0, 56.8), 4.4, 7.2, 3.0), ((0.2, 0, 57.7), 3.1, 5.3, 2.8), ((0.2, 0, 58.0), 1.6, 2.8, 2.6)]
    loft(chest, "spine", "body", up=X, segs=36, name="chest")
    blob((3.55, 0, 51.6), (2.55, 6.6, 4.3), "spine", "body", p=3.6, pz=3.0, segs=32, rings=14)          # chest plate
    loft([((0.5, -6.55, 47.2), 0.16, 0.14, 2), ((5.2, -5.1, 47.55), 0.16, 0.14, 2), ((5.9, 0, 47.4), 0.16, 0.14, 2),
          ((5.2, 5.1, 47.55), 0.16, 0.14, 2), ((0.5, 6.55, 47.2), 0.16, 0.14, 2)], "spine", "frame", up=Z, segs=8, name="seam")
    blob((5.85, 0, 49.6), (0.75, 6.0, 1.45), "spine", "accent", p=4.5, pz=4, segs=28, rings=10)        # chest stripe
    blob((6.15, 0, 52.7), (0.6, 2.4, 0.95), "spine", "glow", p=4.5, pz=4, segs=24, rings=10)           # chest light
    for z, w in ((45.2, 3.2), (46.3, 3.7)):
        blob((5.05, 0, z), (0.55, w, 0.32), "spine", "frame", p=4, pz=3, segs=20, rings=8)            # grille slats
    for y in (-1, 1):                                                                                     # side panel lines
        loft([((0.6, y * 7.95, 46.6), 0.18, 0.12, 2), ((0.7, y * 8.45, 50.0), 0.18, 0.12, 2), ((0.6, y * 8.4, 53.6), 0.18, 0.12, 2)],
             "spine", "frame", up=Vector((0, y, 0)), segs=8, name="seam")
    loft([((0.2, 0, 57.4), 3.9, 5.6, 2.8), ((0.2, 0, 57.9), 4.1, 5.8, 2.8), ((0.2, 0, 58.4), 3.6, 5.2, 2.8)],
         "spine", "frame", up=X, segs=32, name="collar")
    # power pack and exhausts
    blob((-7.3, 0, 50.0), (2.7, 5.6, 5.8), "spine", "frame", p=3.6, pz=3.6, segs=32, rings=16)
    blob((-9.7, 0, 50.0), (0.5, 3.6, 3.8), "spine", "accent", p=4, pz=4, segs=24, rings=10)            # pack lid
    for y in (-3.2, 3.2):
        shell((-8.6, y, 54.6), (-8.6, y, 60.4), [(0, 1.35, 1.35), (1, 1.2, 1.2)], "spine", "metal", up=X, segs=20, steps=4, dome=(0.0, 0.25))
        blob((-8.6, y, 60.6), (1.05, 1.05, 0.55), "spine", "glow", segs=16, rings=8)
    # ---- neck and head
    neck = []
    for i in range(7):
        z = 56.6 + i * 0.6
        r = 2.55 if i % 2 == 0 else 2.15
        neck.append(((0.1, 0, z), r, r, 2.0))
    loft(neck, "spine", "frame", up=X, segs=24, blend=("spine", "head", 0.2, 0.75), name="neck")
    blob((0.3, 0, 65.4), (6.5, 6.75, 6.1), "head", "body", p=2.9, pz=2.6, segs=36, rings=18)           # helmet
    blob((3.75, 0, 65.6), (3.3, 5.9, 2.95), "head", "frame", p=3.6, pz=3.4, segs=32, rings=14)        # visor housing
    blob((6.75, 0, 65.75), (0.5, 4.5, 1.2), "head", "glow", p=4.5, pz=4.5, segs=28, rings=10)          # eye strip
    blob((4.0, 0, 61.0), (1.9, 3.0, 0.9), "head", "frame", p=3.2, pz=2.6, segs=24, rings=10)           # chin vent
    for y in (-1, 1):
        puck((0.2, y * 6.55, 65.2), (0, 1, 0), 2.6, 1.7, "head", "metal", up=X, segs=28, edge=0.45)     # ear pods
        puck((0.2, y * 7.45, 65.2), (0, 1, 0), 1.2, 0.5, "head", "accent", up=X, segs=20, edge=0.2)
    crest = [((x, 0, head_top(x) + 0.2), 0.9 if abs(x - 0.2) < 3.0 else 0.6, 2.4 - abs(x - 0.2) * 0.25, 3.5)
             for x in (-3.6, -2.4, -1.2, 0.0, 1.2, 2.4, 3.6)]
    loft(crest, "head", "accent", up=Z, segs=20, name="crest")
    shell((-1.0, 3.6, 71.0), (-1.0, 3.6, 77.4), [(0, 0.55, 0.55), (1, 0.42, 0.42)], "head", "metal", up=X, segs=12, steps=3, dome=(0.0, 0.5))
    puck((-1.0, 3.6, 70.6), (0, 0, 1), 1.1, 1.0, "head", "frame", up=X, segs=16)
    joint_ball((-1.0, 3.6, 78.0), 1.3, "head", "glow", segs=16)
    # ---- arms
    for s in SIDE:
        y = SIDE[s]
        sh, el, wr = SHOULDER[s], ELBOW[s], WRIST[s]
        d1, d2 = (el - sh).normalized(), (wr - el).normalized()
        out = Vector((0, y, 0))
        joint_ball(sh, 3.35, f"upper_{s}", "frame")
        blob(sh + Vector((0, y * 0.9, 1.3)), (4.4, 4.0, 3.5), f"upper_{s}", "accent", p=2.5, pz=2.2, cut=-0.4, segs=32, rings=16)   # pauldron
        band(sh + Vector((0, y * 0.9, 1.3)) - Z * 1.1, sh + Vector((0, y * 0.9, 1.3)) - Z * 1.6, 0.5, 0.55, (4.25, 3.85), f"upper_{s}", "frame", up=X, p=2.5, segs=32)
        shell(sh + d1 * 2.4, el - d1 * 1.3, [(0, 2.9, 2.9), (0.35, 3.15, 3.05), (1, 2.6, 2.55)], f"upper_{s}", "body", up=X, p=2.4, segs=28, dome=(0.5, 0.75))
        band(sh + d1 * 2.4, el - d1 * 1.3, 0.7, 0.45, (2.95, 2.85), f"upper_{s}", "frame", up=X, p=2.4, segs=28)
        joint_ball(el, 2.45, f"lower_{s}", "frame")
        hinge = d2.cross(X).normalized()
        for k in (-1, 1):
            puck(el + hinge * k * 2.25, hinge, 1.45, 0.7, f"lower_{s}", "metal", up=X, segs=20, edge=0.25)
        a, b = el + d2 * 1.4, wr - d2 * 1.2
        shell(a, b, [(0, 2.55, 2.5), (0.4, 3.0, 2.9), (0.85, 2.95, 2.85), (1, 2.7, 2.65)], f"lower_{s}", "body", up=X, p=2.5, segs=28, dome=(0.7, 0.5))
        shell(a.lerp(b, 0.2) - out * 2.4, a.lerp(b, 0.7) - out * 2.55, [(0, 0.5, 1.3), (1, 0.5, 1.5)], f"lower_{s}", "frame", up=-out, p=3.2, segs=16, dome=(0.6, 0.6))   # forearm strut
        band(a, b, 0.88, 0.75, (3.1, 3.0), f"lower_{s}", "glow", up=X, p=2.5, segs=28)                # wrist light
        joint_ball(wr, 1.85, f"hand_{s}", "frame")
        build_hand(s, wr)
    # ---- legs
    for s in SIDE:
        y = SIDE[s]
        hp, kn, an = HIP[s], KNEE[s], ANKLE[s]
        d1, d2 = (kn - hp).normalized(), (an - kn).normalized()
        joint_ball(hp, 3.5, f"thigh_{s}", "frame")
        puck(hp + Vector((0, y * 3.5, 0)), (0, 1, 0), 2.4, 1.0, f"thigh_{s}", "metal", up=X, segs=24, edge=0.3)   # hip cap
        shell(hp + d1 * 2.0, kn - d1 * 1.4, [(0, 3.75, 3.6), (0.3, 3.95, 3.75), (0.75, 3.35, 3.2), (1, 2.85, 2.8)], f"thigh_{s}", "body", up=X, p=2.5, segs=32, dome=(0.6, 0.7))
        band(hp + d1 * 2.0, kn - d1 * 1.4, 0.55, 0.45, (3.82, 3.67), f"thigh_{s}", "frame", up=X, p=2.5, segs=32)
        joint_ball(kn, 2.85, f"shin_{s}", "frame")
        hinge = Vector((0, 1, 0))
        for k in (-1, 1):
            puck(kn + hinge * k * 2.6, hinge, 1.55, 0.7, f"shin_{s}", "metal", up=X, segs=20, edge=0.25)
        blob(kn + Vector((2.35, 0, 0.2)), (1.35, 2.7, 2.9), f"shin_{s}", "accent", p=2.8, pz=2.6, segs=24, rings=12)   # knee cap
        a, b = kn + d2 * 1.6, an + Vector((0, 0, 1.4))
        shell(a, b, [(0, 2.85, 2.8), (0.3, 3.35, 3.15), (0.75, 2.9, 2.75), (1, 2.5, 2.45)], f"shin_{s}", "body", up=X, p=2.5, segs=32, dome=(0.6, 0.6))
        shell(a.lerp(b, 0.12) - X * 2.6, a.lerp(b, 0.72) - X * 2.3, [(0, 0.8, 1.3), (1, 0.6, 1.0)], f"shin_{s}", "frame", up=-X, p=3, segs=16, dome=(0.6, 0.6))   # calf piston
        band(a, b, 0.86, 0.5, (2.75, 2.62), f"shin_{s}", "frame", up=X, p=2.5, segs=28)
        joint_ball(an + Vector((0, 0, 0.6)), 2.2, f"foot_{s}", "frame")
        foot = [((-3.7, y * 4.8, 3.1), 2.3, 2.6, 2.8), ((-3.2, y * 4.8, 3.3), 2.9, 3.0, 2.8), ((-1.0, y * 4.8, 3.6), 3.3, 3.35, 2.9),
                ((2.4, y * 4.8, 3.0), 2.8, 3.45, 3.0), ((5.8, y * 4.8, 2.3), 2.1, 3.35, 3.0), ((7.9, y * 4.8, 1.95), 1.65, 3.05, 2.8),
                ((8.7, y * 4.8, 1.9), 1.1, 2.4, 2.6), ((9.0, y * 4.8, 1.9), 0.4, 1.0, 2.4)]
        loft(foot, f"foot_{s}", "body", up=Z, segs=32, floor=1.25, name="foot")
        blob((2.5, y * 4.8, 0.75), (6.75, 3.65, 0.8), f"foot_{s}", "frame", p=4.5, pz=3.5, segs=32, rings=10)   # sole
        blob((7.3, y * 4.8, 2.05), (1.7, 3.25, 1.45), f"foot_{s}", "frame", p=3.2, pz=2.8, segs=24, rings=12, cut=-0.5)   # toe cap
        blob((-3.3, y * 4.8, 2.6), (1.0, 2.9, 1.5), f"foot_{s}", "accent", p=3.2, pz=3, segs=20, rings=10)     # heel


def build_hand(s, wr):
    """A loose robot fist: rounded palm, an armoured back, a dark knuckle bar, four two-link fingers curled forward
    and down (where the old mitten's finger block was) and a thumb on the inside."""
    y = SIDE[s]
    bone = f"hand_{s}"
    W = lambda x, yy, z: wr + Vector((x, yy, z))
    blob(W(0.55, 0, -2.9), (1.85, 2.35, 2.35), bone, "metal", p=2.8, pz=2.6, segs=24, rings=12)          # palm
    blob(W(-0.55, 0, -2.9), (1.0, 2.2, 2.0), bone, "body", p=3.2, pz=3, segs=24, rings=12)               # back plate
    capsule(W(1.55, -1.75, -3.6), W(1.55, 1.75, -3.6), 0.75, bone, "frame", segs=14)                     # knuckle bar
    for i, yo in enumerate((-1.35, -0.45, 0.45, 1.35)):
        dx = 0.25 if abs(yo) < 1 else 0.0
        pts = [W(1.55, yo, -3.6), W(3.2 + dx, yo, -4.0), W(3.55 + dx, yo, -5.5), W(2.55 + dx, yo, -6.15)]
        for j, (p0, p1) in enumerate(zip(pts, pts[1:])):
            r = 0.6 - 0.05 * j
            capsule(p0, p1, r, bone, "metal", r_end=r * 0.95, segs=12)
        for q in pts[1:-1]:
            joint_ball(q, 0.64, bone, "frame", segs=14)
    tpts = [W(0.9, -y * 2.15, -2.3), W(2.3, -y * 2.25, -3.35), W(3.35, -y * 1.55, -4.0)]
    joint_ball(tpts[0], 0.95, bone, "frame", segs=14)
    for p0, p1 in zip(tpts, tpts[1:]):
        capsule(p0, p1, 0.68, bone, "metal", r_end=0.62, segs=12)
    joint_ball(tpts[1], 0.74, bone, "frame", segs=14)

BONES = ["root", "pelvis", "spine", "head",
         "upper_L", "lower_L", "hand_L", "upper_R", "lower_R", "hand_R",
         "thigh_L", "shin_L", "foot_L", "thigh_R", "shin_R", "foot_R"]
REST = {}

def build_armature():
    arm_data = bpy.data.armatures.new("rig")
    arm = bpy.data.objects.new("rig", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones

    def add(name, head, tail, parent=None, up=Vector((1, 0, 0))):
        b = eb.new(name)
        b.head, b.tail = Vector(head), Vector(tail)
        if parent:
            b.parent = eb[parent]
        b.align_roll(up)
        return b

    add("root", (0, 0, 0), (0, 0, 3))
    add("pelvis", (0, 0, 36.5), (0, 0, 41), "root")
    add("spine", (0, 0, 41), (0, 0, 56), "pelvis")
    add("head", (0, 0, 56), (0, 0, 73), "spine")
    for s in SIDE:
        add(f"upper_{s}", SHOULDER[s], ELBOW[s], "spine")
        add(f"lower_{s}", ELBOW[s], WRIST[s], f"upper_{s}")
        add(f"hand_{s}", WRIST[s], WRIST[s] + Vector((0, 0, -6.0)), f"lower_{s}")
        add(f"thigh_{s}", HIP[s], KNEE[s], "pelvis")
        add(f"shin_{s}", KNEE[s], ANKLE[s], f"thigh_{s}")
        add(f"foot_{s}", ANKLE[s], ANKLE[s] + Vector((9.0, 0, 0)), f"shin_{s}")
    bpy.ops.object.mode_set(mode='OBJECT')
    for n in BONES:
        REST[n] = arm.data.bones[n].matrix_local.copy()
    return arm

def join_and_skin(arm):
    skin_parts()
    bpy.ops.object.select_all(action='DESELECT')
    for o, _, _ in PARTS:
        o.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0][0]
    bpy.ops.object.join()
    mesh = bpy.context.active_object
    mesh.name = "mesh"
    mod = mesh.modifiers.new("Armature", 'ARMATURE')
    mod.object = arm
    mesh.parent = arm
    bpy.ops.object.shade_smooth()
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')
    return mesh

W = Matrix.Rotation(-math.pi / 2, 4, 'Z')

def rotate_rig(arm, mesh):
    bpy.ops.object.select_all(action='DESELECT')
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    for o in (arm, mesh):
        o.matrix_world = W @ o.matrix_world
    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True)
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    mesh.parent = arm
    mesh.matrix_parent_inverse = Matrix.Identity(4)

def export_fbx(path, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, global_scale=0.01, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Y', axis_up='Z', bake_space_transform=True,
                             object_types={'ARMATURE', 'MESH'}, mesh_smooth_type='FACE', add_leaf_bones=False,
                             use_armature_deform_only=False, bake_anim=False)

def write_vmdl(path):
    remaps = ""
    for m in MATS:
        remaps += f'''							{{
								from = "{m}.vmat"
								to = "{MATSET}/{m}.vmat"
							}},
'''
    att = ""
    for name, bone, off in (("hand_r", "hand_R", (0, 0, -5.0)), ("hand_l", "hand_L", (0, 0, -5.0)), ("head", "head", (0, 0, 10.0))):
        att += f'''						{{
							_class = "Attachment"
							name = "{name}"
							parent_bone = "{bone}"
							relative_origin = [ {off[0]}, {off[1]}, {off[2]} ]
							relative_angles = [ 0.0, 0.0, 0.0 ]
							weight = 1.0
							ignore_rotation = false
						}},
'''
    open(path, "w", encoding="utf-8", newline="").write(f'''<!-- kv3 encoding:text:version{{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d}} format:modeldoc29:version{{3cec427c-1b0e-4d48-a90a-0436f33a6041}} -->
{{
	rootNode =
	{{
		_class = "RootNode"
		children =
		[
			{{
				_class = "MaterialGroupList"
				children =
				[
					{{
						_class = "DefaultMaterialGroup"
						remaps =
						[
{remaps}						]
						use_global_default = false
						global_default_material = ""
					}},
				]
			}},
			{{
				_class = "RenderMeshList"
				children =
				[
					{{
						_class = "RenderMeshFile"
						filename = "models/characters/{NAME}/{NAME}.fbx"
						import_translation = [ 0.0, 0.0, 0.0 ]
						import_rotation = [ 0.0, 0.0, 0.0 ]
						import_scale = 1.0
						align_origin_x_type = "None"
						align_origin_y_type = "None"
						align_origin_z_type = "None"
						parent_bone = ""
						import_filter =
						{{
							exclude_by_default = false
							exception_list = [  ]
						}}
					}},
				]
			}},
			{{
				_class = "AttachmentList"
				children =
				[
{att}				]
			}},
		]
		model_archetype = ""
		primary_associated_entity = ""
		anim_graph_name = ""
		base_model_name = ""
	}}
}}
''')

def main():
    os.makedirs(OUT, exist_ok=True)
    clear()
    build_materials()
    build_meshes()
    arm = build_armature()
    mesh = join_and_skin(arm)
    rotate_rig(arm, mesh)
    export_fbx(f"{OUT}/{NAME}.fbx", [arm, mesh])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "player_char.blend"))
    print("built", len(mesh.data.polygons), "polys")

if __name__ == "__main__":
    main()
