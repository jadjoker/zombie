# First-person fire axe held in both of the robot's hands, same cartoon style and rig as the guns.
# Reuses fps_rifle.py's rig, IK, export and vmdl writer. The "gun" bone is the axe.
#   blender -b --factory-startup --python fps_axe.py
#
# Animations: swing_r (from over the right shoulder down to the lower left) and swing_l (its mirror), 0.55 s each,
# the blade landing at 0.24 s to match PlayerMelee.WindUp.
import math

import os
_SCRIPT = os.path.abspath(globals().get("__file__") or r"C:/Users/smitt/Documents/zombie_survival/Tools/blender/fps_rifle.py")
src = open(os.path.join(os.path.dirname(_SCRIPT), "fps_rifle.py"), encoding="utf-8").read()
src = src.replace("\nmain()\n", "\n")
exec(src)

OUT = os.environ.get("AXE_OUT", r"C:/Users/smitt/Documents/zombie_survival/Assets/models/weapons/axe")
NAME = "axe"


def aim(loc, haft, edge):
    """Axe pose in camera space: grip at loc, haft (local +X) along `haft`, the blade's edge (local -Z) toward `edge`."""
    x = Vector(haft).normalized()
    e = Vector(edge)
    e = (e - x * e.dot(x)).normalized()
    z = -e
    y = z.cross(x).normalized()
    m = Matrix.Identity(4)
    for i in range(3):
        m[i][0], m[i][1], m[i][2] = x[i], y[i], z[i]
    m.translation = Vector(loc)
    return m


# Key poses for the right-hand swing (camera space: +X ahead, +Y left, +Z up).
LOW = aim((24, -12, -32), (0.55, 0.1, 0.55), (1.0, 0.0, 0.2))          # below the screen
READY = aim((30, -13, -10), (0.5, 0.12, 0.85), (1.0, 0.25, -0.1))      # held up at the right
RAISED = aim((24, -10, 0), (-0.4, -0.25, 0.88), (0.6, 0.35, 0.5))     # hauled back over the shoulder
STRIKE = aim((34, -2, -6), (0.85, 0.3, 0.25), (0.05, 0.55, -0.85))     # blade lands, ahead and a touch left
FOLLOW = aim((30, 11, -14), (0.5, 0.65, -0.55), (0.0, 0.7, -0.7))      # carried through, low left
GONE = aim((20, 8, -34), (0.5, 0.3, -0.6), (0.0, 0.5, -0.8))           # dropped away

G_REST = READY
GUN = READY.translation.copy()

# Two hands on the haft: right at the end, left a hand's width up.
HAND_LOCAL = {"R": Vector((0.8, 0.0, -1.4)), "L": Vector((9.5, 0.0, -1.4))}
POLE = {"R": Vector((0.0, -0.7, -1.0)).normalized(), "L": Vector((0.0, 0.7, -1.0)).normalized()}


def build_materials_axe():
    build_materials()
    MATS["wood"] = mat("wood", (0.55, 0.34, 0.18, 1))
    MATS["axered"] = mat("axered", (0.82, 0.12, 0.1, 1))


def build_meshes():
    """A fire axe: a shaped haft with tape bands and a swelled foot, a red head with a flared blade and a bright
    ground edge, a pick at the back. Axe space: grip at origin, haft along +X, edge toward -Z."""
    tube((-0.6, 0, 0), (27.5, 0, 0), 1.25, 1.0, "gun", "wood", 16)                     # haft, tapering to the head
    tube((-1.8, 0, 0), (-0.4, 0, 0), 1.75, 1.45, "gun", "wood", 16)                    # swelled foot
    x_cyl((-2.0, 0, 0), 1.5, 0.5, "gun", "metal", 16)                                  # end cap
    for x in (1.0, 2.6, 4.2, 9.0, 10.6):
        x_cyl((x, 0, 0), 1.36, 1.1, "gun", "dark", 16)                                 # tape bands under each hand
    x_cyl((26.4, 0, 0), 1.3, 1.4, "gun", "metal", 16)                                  # collar under the head
    # Head.
    bevel_box((30.0, 0, 0.0), (5.0, 2.7, 4.4), 0.5, "gun", "axered")                   # eye block
    bevel_box((30.0, 0, -4.4), (5.6, 1.7, 5.0), 0.4, "gun", "axered")                  # cheeks
    bevel_box((28.6, 0, -7.4), (4.6, 1.1, 3.4), 0.3, "gun", "axered", rot=(0, 16, 0))  # the blade flares toward the heel
    bevel_box((31.8, 0, -7.4), (4.6, 1.1, 3.4), 0.3, "gun", "axered", rot=(0, -16, 0)) # and toward the toe
    bevel_box((28.4, 0, -9.3), (4.4, 0.55, 1.3), 0.15, "gun", "metal2", rot=(0, 16, 0))   # ground edge
    bevel_box((32.0, 0, -9.3), (4.4, 0.55, 1.3), 0.15, "gun", "metal2", rot=(0, -16, 0))
    tube((30.0, 0, 2.0), (30.6, 0, 7.4), 1.5, 0.3, "gun", "metal", 12)                 # pick
    x_cyl((32.9, 0, 0.0), 1.15, 0.8, "gun", "metal2", 12)                              # wedge cap
    for sy in (-1, 1):
        y_cyl((30.0, sy * 1.36, -0.4), 0.42, 0.25, "gun", "metal2", 14)                # head rivets
        # Weapon pass detail: a raised panel on each cheek, a dark band where the eye meets the cheeks, and grip
        # ridges on the tape under each hand.
        bevel_box((30.0, sy * 0.86, -4.4), (4.2, 0.12, 3.4), 0.1, "gun", "axered")
    bevel_box((30.0, 0, -2.1), (5.3, 2.0, 0.35), 0.1, "gun", "dark")
    z_cyl((30.12, 0, 2.6), 1.4, 0.4, "gun", "dark", 16)                                # collar at the pick root
    for x in (1.0, 2.6, 4.2, 9.0, 10.6):
        for dx in (-0.35, 0.35):
            x_cyl((x + dx, 0, 0), 1.42, 0.16, "gun", "dark", 16)

    for obj, _, _ in PARTS:
        obj.matrix_world = G_REST @ obj.matrix_world
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=False)

    # The robot's arms, and a hand closed round the haft at each grip.
    for s in ("R", "L"):
        sh = SHOULDER[s]
        el, wr = solve_elbow(sh, G_REST @ HAND_LOCAL[s], POLE[s])
        robot_arm(s, sh, el, wr)
        x0 = HAND_LOCAL[s].x + 0.4
        side = -1.0 if s == "R" else 1.0                                              # fingers go round the outer side
        fingers = [[(fx, side * 1.5, -1.2), (fx, side * 2.0, 1.1), (fx, side * -0.2, 2.2)] for fx in (x0 - 1.8, x0 - 0.6, x0 + 0.6, x0 + 1.8)]
        robot_hand(s, (x0, 0, -1.9), (2.6, 2.0, 1.7), fingers, [(x0 - 0.6, -side * 1.5, -1.0), (x0, -side * 2.0, 0.9), (x0 + 0.7, -side * 0.6, 2.0)])


def ease(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def blend(a, b, t):
    k = ease(t)
    loc = a.translation.lerp(b.translation, k)
    q = a.to_quaternion().slerp(b.to_quaternion(), k)
    m = q.to_matrix().to_4x4()
    m.translation = loc
    return m


# (seconds, pose): blade lands at 0.24
KEYS = [(0.0, LOW), (0.07, READY), (0.15, RAISED), (0.24, STRIKE), (0.31, FOLLOW), (0.55, GONE)]


def catmull(p0, p1, p2, p3, t):
    t2, t3 = t * t, t * t * t
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)


def swing_pose(seconds, mirror):
    """The axe's pose at a time, on a smooth curve through the keys (so it never stops dead at one)."""
    n = len(KEYS)
    i = 0
    while i < n - 2 and seconds > KEYS[i + 1][0]:
        i += 1
    k0, k1, k2, k3 = KEYS[max(i - 1, 0)], KEYS[i], KEYS[i + 1], KEYS[min(i + 2, n - 1)]
    u = max(0.0, min(1.0, (seconds - k1[0]) / max(1e-4, k2[0] - k1[0])))
    def parts(m):
        r = m.to_3x3()
        return m.translation.copy(), Vector((r[0][0], r[1][0], r[2][0])), -Vector((r[0][2], r[1][2], r[2][2]))
    P = [parts(k[1]) for k in (k0, k1, k2, k3)]
    loc = catmull(*[p[0] for p in P], u)
    haft = catmull(*[p[1] for p in P], u)
    edge = catmull(*[p[2] for p in P], u)
    m = aim(loc, haft, edge)
    if mirror:
        f = Matrix.Diagonal((1, -1, 1, 1))
        m = f @ m @ f
    return m


def make_swing(mirror):
    def fn(i, n):
        seconds = i / FPS
        pose = swing_pose(seconds, mirror)
        return dict(gun_off=G_REST.inverted() @ pose)
    return fn


ANIMS = {
    "swing_r": (17, False, make_swing(False)),
    "swing_l": (17, False, make_swing(True)),
}


def main():
    import os
    os.makedirs(OUT, exist_ok=True)
    clear()
    build_materials_axe()
    build_meshes()
    arm = build_armature()
    mesh = join_and_skin(arm)
    rotate_rig(arm, mesh)
    for b in arm.pose.bones:
        b.matrix_basis = Matrix.Identity(4)
    export_fbx(f"{OUT}/{NAME}.fbx", [arm, mesh], anim=False)
    for name in ANIMS:
        build_action(arm, name)
        export_fbx(f"{OUT}/{NAME}@{name}.fbx", [arm, mesh], anim=True)
        arm.animation_data.action = None
        for b in arm.pose.bones:
            b.matrix_basis = Matrix.Identity(4)
    write_vmdl(f"{OUT}/{NAME}.vmdl")
    print("built", len(mesh.data.polygons), "polys")


if __name__ == "__main__":
    main()
