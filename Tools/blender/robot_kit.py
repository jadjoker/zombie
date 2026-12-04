# Shared modelling kit for the player robot (third person, player_char.py) and its first person arms (fps_rifle.py).
# Exec'd after the scene helpers in fps_rifle.py (needs bpy, Vector, finish and PARTS from there).
#
# The robot is hard-surface: armour shells are rigid on their bone, and every joint is a ball centred on the pivot
# with the shells either side domed round it, so a bend never opens a gap or shows a hard seam. Bellows (the waist
# and neck) are the only soft parts and blend between their two bones (BLEND weights, used by skin_parts).
import bmesh, math
from mathutils import Vector, Matrix

BLEND = {}   # object name -> per-vertex {bone: weight}, for parts that bend between two bones


def _frame(axis, up):
    a = Vector(axis).normalized()
    u = Vector(up) - a * Vector(up).dot(a)
    if u.length < 1e-4:
        u = a.orthogonal()
    u.normalize()
    return u, a.cross(u)


def _se(t, p):
    """A superellipse point (p = 2 is a circle, higher is boxier with round corners)."""
    c, s = math.cos(t), math.sin(t)
    return math.copysign(abs(c) ** (2.0 / p), c), math.copysign(abs(s) ** (2.0 / p), s)


def _mesh_object(bm, name):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def _blend_weights(o, bone_a, bone_b, axis_from, axis_to, t0, t1):
    a, b = Vector(axis_from), Vector(axis_to)
    d = b - a
    ln = d.length_squared
    out = []
    for v in o.data.vertices:
        t = (v.co - a).dot(d) / ln
        x = min(max((t - t0) / max(t1 - t0, 1e-4), 0.0), 1.0)
        w = x * x * (3 - 2 * x)
        out.append({bone_a: 1.0 - w, bone_b: w})
    BLEND[o.name] = out


def loft(rings, bone, material, up=(0, 0, 1), segs=24, caps=(True, True), floor=None, blend=None, sharp=None, name="loft"):
    """Rings swept through space: each is (centre, ru, rv, p), ru along `up` (as near as the path allows), rv across.
    Ends are closed with a fan. `floor` flattens everything below that height (soles). `blend` is
    (bone_a, bone_b, t0, t1): weights slide from bone_a to bone_b between t0 and t1 along the path."""
    bm = bmesh.new()
    pts = [Vector(r[0]) for r in rings]
    n = len(pts)
    loops = []
    for i, (c, ru, rv, p) in enumerate(rings):
        d = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
        u, v = _frame(d, up)
        ring = []
        for k in range(segs):
            a, b = _se(2 * math.pi * k / segs, p)
            q = Vector(c) + u * (a * ru) + v * (b * rv)
            if floor is not None and q.z < floor:
                q.z = floor
            ring.append(bm.verts.new(q))
        loops.append(ring)
    for r0, r1 in zip(loops, loops[1:]):
        for k in range(segs):
            bm.faces.new((r0[k], r0[(k + 1) % segs], r1[(k + 1) % segs], r1[k]))
    for end, ring in ((0, loops[0]), (1, loops[-1])):
        if not caps[end]:
            continue
        c = sum((v.co for v in ring), Vector()) / len(ring)
        cv = bm.verts.new(c)
        for k in range(segs):
            bm.faces.new((ring[k], ring[(k + 1) % segs], cv))
    o = _mesh_object(bm, name)
    if sharp:
        o.data.set_sharp_from_angle(angle=math.radians(sharp))
    if blend:
        _blend_weights(o, blend[0], blend[1], pts[0], pts[-1], blend[2], blend[3])
    return finish(o, bone, material)


def _knots(knots, t):
    """Smoothly interpolated (ru, rv) at t from [(t, ru, rv), ...]."""
    if t <= knots[0][0]:
        return knots[0][1:]
    for (t0, a0, b0), (t1, a1, b1) in zip(knots, knots[1:]):
        if t <= t1:
            x = (t - t0) / max(t1 - t0, 1e-6)
            x = x * x * (3 - 2 * x)
            return a0 + (a1 - a0) * x, b0 + (b1 - b0) * x
    return knots[-1][1:]


def shell(a, b, knots, bone, material, up=(0, 0, 1), p=2.0, segs=24, steps=8, dome=(1.0, 1.0), blend=None, floor=None, name="shell"):
    """A smooth armour shell from a to b with its radii eased through `knots` [(t, ru, rv)], each end domed
    (dome is the depth of each end cap as a share of its radius; 0 is flat)."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    rings = []
    r0, r1 = _knots(knots, 0.0), _knots(knots, 1.0)
    cap_steps = 4
    if dome[0] > 0:
        for i in range(cap_steps, 0, -1):
            ang = math.pi / 2 * i / (cap_steps + 0.35)
            rings.append((a - d * (math.sin(ang) * dome[0] * min(r0)), r0[0] * math.cos(ang), r0[1] * math.cos(ang), p))
    for i in range(steps + 1):
        t = i / steps
        ru, rv = _knots(knots, t)
        rings.append((a.lerp(b, t), ru, rv, p))
    if dome[1] > 0:
        for i in range(1, cap_steps + 1):
            ang = math.pi / 2 * i / (cap_steps + 0.35)
            rings.append((b + d * (math.sin(ang) * dome[1] * min(r1)), r1[0] * math.cos(ang), r1[1] * math.cos(ang), p))
    return loft(rings, bone, material, up, segs, blend=blend, floor=floor, name=name)


def band(a, b, t, width, r, bone, material, up=(0, 0, 1), p=2.0, segs=24):
    """A thin ring round the a-b axis at t (panel lines, cuffs, lights)."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    c = a.lerp(b, t)
    ru, rv = (r, r) if not isinstance(r, tuple) else r
    k = 0.18
    rings = [(c - d * width / 2, ru - k, rv - k, p), (c - d * (width / 2 - k * 0.6), ru, rv, p),
             (c + d * (width / 2 - k * 0.6), ru, rv, p), (c + d * width / 2, ru - k, rv - k, p)]
    return loft(rings, bone, material, up, segs, name="band")


def puck(centre, axis, r, length, bone, material, up=(0, 0, 1), segs=24, edge=0.3):
    """A short disc with rounded edges (hinge caps, ear pods)."""
    c, d = Vector(centre), Vector(axis).normalized()
    h = length / 2
    e = min(edge, h * 0.9, r * 0.4)
    rings = [(c - d * h, r - e, r - e, 2.0), (c - d * (h - e * 0.3), r - e * 0.3, r - e * 0.3, 2.0),
             (c - d * (h - e), r, r, 2.0), (c + d * (h - e), r, r, 2.0),
             (c + d * (h - e * 0.3), r - e * 0.3, r - e * 0.3, 2.0), (c + d * h, r - e, r - e, 2.0)]
    return loft(rings, bone, material, up, segs, name="puck")


def blob(centre, radii, bone, material, p=2.0, pz=2.0, segs=24, rings=12, cut=None, rot=None, name="blob"):
    """A superellipsoid (p across, pz from top to bottom; 2 and 2 is an ellipsoid). `cut` flattens it below that
    share of its height (-1 is the bottom, 0 the middle). `rot` (Euler degrees) turns it about its centre."""
    bm = bmesh.new()
    c = Vector(centre)
    rx, ry, rz = radii
    m = Matrix.Identity(3)
    if rot:
        from mathutils import Euler
        m = Euler(tuple(math.radians(x) for x in rot), 'XYZ').to_matrix()
    grid = []
    for i in range(1, rings):
        phi = -math.pi / 2 + math.pi * i / rings
        cz, sz = _se(phi, pz)
        row = []
        for k in range(segs):
            cx, sy = _se(2 * math.pi * k / segs, p)
            z = sz
            if cut is not None and z < cut:
                z = cut
            q = Vector((rx * cz * cx, ry * cz * sy, rz * z))
            row.append(bm.verts.new(c + m @ q))
        grid.append(row)
    bot = bm.verts.new(c + m @ Vector((0, 0, -rz if cut is None else rz * cut)))
    top = bm.verts.new(c + m @ Vector((0, 0, rz)))
    for r0, r1 in zip(grid, grid[1:]):
        for k in range(segs):
            bm.faces.new((r0[k], r0[(k + 1) % segs], r1[(k + 1) % segs], r1[k]))
    for k in range(segs):
        bm.faces.new((grid[0][(k + 1) % segs], grid[0][k], bot))
        bm.faces.new((grid[-1][k], grid[-1][(k + 1) % segs], top))
    o = _mesh_object(bm, name)
    return finish(o, bone, material)


def capsule(a, b, r, bone, material, r_end=None, segs=14, name="capsule"):
    """A rounded rod from a to b (finger links, struts), optionally tapering to r_end."""
    r_end = r if r_end is None else r_end
    return shell(a, b, [(0, r, r), (1, r_end, r_end)], bone, material, segs=segs, steps=3, dome=(1.0, 1.0), name=name)


def joint_ball(centre, r, bone, material, segs=24):
    return blob(centre, (r, r, r), bone, material, segs=segs, rings=segs // 2, name="joint")


def skin_parts():
    """One vertex group per bone: rigid parts fully on their bone, bellows blended (BLEND)."""
    for o, bone, _ in PARTS:
        weights = BLEND.get(o.name)
        if weights is None:
            vg = o.vertex_groups.get(bone) or o.vertex_groups.new(name=bone)
            vg.add([v.index for v in o.data.vertices], 1.0, 'REPLACE')
            continue
        for i, wts in enumerate(weights):
            for bn, w in wts.items():
                if w <= 1e-4:
                    continue
                vg = o.vertex_groups.get(bn) or o.vertex_groups.new(name=bn)
                vg.add([i], w, 'REPLACE')
