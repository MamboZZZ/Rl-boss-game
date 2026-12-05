# Builds the "Samurai" skin (D-027) on the knight rig in KnightAnims.blend, so every knight and katana clip plays on it.
# Run inside Blender with that file open:  exec(open(r"D:\Unity\Rl boss game\ArtSource\tools\samurai.py").read())
# Original design (no copied character): unarmoured samurai, dark haori with team-colour lapels and a white crest, white
# kimono with crossed collar, pleated hakama, black messy hair with a low ponytail, forearm wraps, tabi and sandals.
# Version 2 (D-027 addendum): smooth shading with hard edges kept above 45 degrees, anime eyes, strand hair, fingers,
# cloth folds. Shapes and colours are (proposed), picked by eye. Skinning: each part is weighted to its own bones by
# distance to the bone segments.
# Blender space: rest pose is a T-pose, the character faces -Y, its left is +X, up is +Z, height 5.6 units.
import bpy, bmesh, math
from mathutils import Vector, Matrix

arm = bpy.data.objects["HumanArmature"]
RB = {b.name: (arm.matrix_world @ b.head_local, arm.matrix_world @ b.tail_local) for b in arm.data.bones}

# ---------- materials: "Armor*" names are tinted with the team colour in Unity (FighterView.Knight.cs);
# "ArmorDark*" gets a dark team colour, so the haori stays dark but still shows the team ----------
COLORS = {
    "Skin": (0.95, 0.78, 0.66), "Hair": (0.03, 0.03, 0.045), "Eyes": (0.06, 0.04, 0.05),
    "EyeWhite": (0.97, 0.97, 0.97), "Iris": (0.32, 0.17, 0.09),
    "Kimono": (0.93, 0.91, 0.86), "Hakama": (0.13, 0.13, 0.16), "Wraps": (0.8, 0.74, 0.62),
    "WrapBand": (0.24, 0.19, 0.16), "Sandals": (0.42, 0.28, 0.17),
    "ArmorDark_Haori": (0.08, 0.1, 0.18), "Armor_Obi": (0.2, 0.3, 0.8),
}
def mat(n):
    m = bpy.data.materials.get(n) or bpy.data.materials.new(n)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    c = COLORS[n]; bsdf.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1.0)
    bsdf.inputs["Roughness"].default_value = 0.8
    bsdf.inputs["Alpha"].default_value = 1.0          # materials imported from the pack came with alpha 0
    m.diffuse_color = (c[0], c[1], c[2], 1.0)
    return m

PARTS = []   # (bmesh, material name, bone list)
def add(bm, m, bones): PARTS.append((bm, m, bones))

# ---------- geometry helpers ----------
def frame(a, b):
    """x, y across and z along a->b. Near-vertical: x = world X, y = world Y (or -Y going down)."""
    z = (b - a).normalized()
    if abs(z.z) > 0.9: return Vector((1, 0, 0)), (Vector((0, 1, 0)) if z.z > 0 else Vector((0, -1, 0))), z
    x = Vector((0, 0, 1)).cross(z).normalized(); return x, z.cross(x), z

def rings_mesh(centers, radii, xs, ys, n, caps=True, rot=0.0, squash=1.0, radial=None):
    bm = bmesh.new(); loops = []
    for i, (c, r) in enumerate(zip(centers, radii)):
        loop = []
        for k in range(n):
            ang = 2 * math.pi * k / n + rot
            rr = r * (1.0 + (radial(i, ang) if radial else 0.0))
            loop.append(bm.verts.new(c + xs[i] * (math.cos(ang) * rr) + ys[i] * (math.sin(ang) * rr * squash)))
        loops.append(loop)
    for l0, l1 in zip(loops, loops[1:]):
        for k in range(n): bm.faces.new((l0[k], l0[(k + 1) % n], l1[(k + 1) % n], l1[k]))
    if caps: bm.faces.new(list(reversed(loops[0]))); bm.faces.new(loops[-1])
    return bm

def tube(a, b, ra, rb, n=12, squash=1.0, caps=True, rings=None, rot=0.0, offsets=None, radial=None):
    """Frustum from a to b. rings: (t, radius) loops; offsets: per-loop shift of the centre; radial(i, angle) -> factor."""
    a, b = Vector(a), Vector(b); x, y, z = frame(a, b)
    prof = rings or [(0.0, ra), (1.0, rb)]
    cs = [a.lerp(b, t) + (Vector(offsets[i]) if offsets else Vector()) for i, (t, _) in enumerate(prof)]
    return rings_mesh(cs, [r for _, r in prof], [x] * len(prof), [y] * len(prof), n, caps, rot, squash, radial)

def strand(points, radii, thin_dir, flat=0.45, n=6):
    """Tapered ribbon-like tube through points, thinner along thin_dir (for hair locks and cloth strips)."""
    P = [Vector(p) for p in points]; xs, ys = [], []
    for i in range(len(P)):
        t = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
        td = Vector(thin_dir) if not callable(thin_dir) else thin_dir(P[i])
        x = (td - td.dot(t) * t)
        if x.length < 1e-4: x = t.orthogonal()
        x.normalize(); xs.append(x * flat); ys.append(t.cross(x))
    return rings_mesh(P, radii, xs, ys, n, caps=True)

def bezier(p0, p1, p2, k=6):
    p0, p1, p2 = Vector(p0), Vector(p1), Vector(p2)
    return [(1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t * t * p2 for t in (i / (k - 1) for i in range(k))]

def ellipsoid(c, r, seg=16, rings=10, rotz=0.0):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    M = Matrix.Translation(Vector(c)) @ Matrix.Rotation(rotz, 4, 'Z') @ Matrix.Diagonal((r[0], r[1], r[2], 1))
    bmesh.ops.transform(bm, matrix=M, verts=bm.verts)
    return bm

def box(c, size, rot=(0, 0, 0)):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    R = (Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 4, 'X'))
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(c)) @ R @ Matrix.Diagonal((size[0], size[1], size[2], 1)), verts=bm.verts)
    return bm

def jitter(i, s=1.0): return math.sin(i * 12.9898 + 78.233) * s     # fixed pseudo-random, so the script is repeatable

# ---------- head and face ----------
HC, HR = Vector((0, 0.0, 4.72)), Vector((0.62, 0.6, 0.68))
head = ellipsoid(HC, HR, 24, 16)
for v in head.verts:                       # anime face: narrower jaw and a small chin below the eyes
    if v.co.z < 4.55:
        t = min(1.0, (4.55 - v.co.z) / 0.6)
        v.co.x *= 1 - 0.28 * t
        if v.co.y < 0: v.co.y *= 1 - 0.12 * t
add(head, "Skin", ["Head"])
add(tube((0, 0.03, 3.65), (0, 0.02, 4.3), 0.17, 0.155, n=12), "Skin", ["Neck"])

def face_point(x, z, out=0.0):
    """Point on the (untapered) face ellipsoid in front, plus its outward normal."""
    u = (x / HR.x) ** 2 + ((z - HC.z) / HR.z) ** 2
    y = -HR.y * math.sqrt(max(0.0, 1 - u))
    p = Vector((x, y, z)); n = Vector((x / HR.x ** 2, y / HR.y ** 2, (z - HC.z) / HR.z ** 2)).normalized()
    return p + n * out, n

for sx in (1, -1):
    c, n = face_point(0.22 * sx, 4.62)
    yaw = math.atan2(n.x, -n.y)            # turn the flat eye parts to lie on the face
    add(ellipsoid(c + n * 0.004, (0.125, 0.022, 0.15), 12, 8, yaw), "EyeWhite", ["Head"])
    add(ellipsoid(c + n * 0.018 + Vector((-0.012 * sx, 0, -0.01)), (0.08, 0.02, 0.112), 12, 8, yaw), "Iris", ["Head"])
    add(ellipsoid(c + n * 0.03 + Vector((-0.012 * sx, 0, -0.02)), (0.042, 0.012, 0.06), 8, 6, yaw), "Eyes", ["Head"])        # pupil
    add(ellipsoid(c + n * 0.042 + Vector((0.03 * sx, 0, 0.045)), (0.026, 0.01, 0.028), 6, 4, yaw), "EyeWhite", ["Head"])    # highlight
    lash = [face_point(0.22 * sx + dx * sx, 4.62 + dz, 0.02)[0] for dx, dz in ((-0.13, 0.08), (-0.05, 0.15), (0.05, 0.155), (0.14, 0.1), (0.17, 0.06))]
    add(strand(lash, [0.03, 0.035, 0.035, 0.03, 0.012], lambda p: (p - HC), 0.4, 6), "Eyes", ["Head"])                       # upper lash line
    brow = [face_point(0.22 * sx + dx * sx, z, 0.02)[0] for dx, z in ((-0.12, 4.84), (0.0, 4.9), (0.12, 4.88))]
    add(strand(brow, [0.022, 0.026, 0.012], lambda p: (p - HC), 0.4, 6), "Hair", ["Head"])
    add(ellipsoid((0.6 * sx, 0.02, 4.6), (0.05, 0.12, 0.16), 8, 6), "Skin", ["Head"])                                         # ears
nose, nn = face_point(0.0, 4.47, -0.005)
add(ellipsoid(nose + nn * 0.02, (0.03, 0.03, 0.04), 8, 6), "Skin", ["Head"])
mouth = [Vector((x, -0.468 - 0.02 * (1 - abs(x) / 0.06), z)) for x, z in ((-0.06, 4.335), (0.0, 4.325), (0.06, 4.335))]
add(strand(mouth, [0.012, 0.014, 0.012], (0, -1, 0), 0.5, 6), "Eyes", ["Head"])

# ---------- hair: cap, bangs, side locks, messy spikes, nape, low ponytail with a team-colour tie ----------
CAP_C, CAP_R = Vector((0, 0.1, 4.9)), Vector((0.67, 0.64, 0.63))
add(ellipsoid(CAP_C, CAP_R, 24, 14), "Hair", ["Head"])
out_of_head = lambda p: (p - CAP_C)
for i, (x, tipz) in enumerate(((-0.44, 4.6), (-0.3, 4.8), (-0.15, 4.88), (0.0, 4.76), (0.15, 4.88), (0.3, 4.8), (0.44, 4.6))):
    dx = 0.05 * (1 if i % 2 else -1) + (0.06 * math.copysign(1, x) if abs(x) > 0.35 else 0.0)
    pts = bezier((x * 0.8, -0.35, 5.3), (x, -0.72, 5.12), (x + dx, -0.64, tipz), 6)
    add(strand(pts, [0.17, 0.17, 0.15, 0.11, 0.06, 0.008], out_of_head, 0.42), "Hair", ["Head"])
for sx in (1, -1):
    pts = bezier((0.55 * sx, -0.18, 5.05), (0.74 * sx, -0.32, 4.7), (0.6 * sx, -0.38, 4.18), 6)
    add(strand(pts, [0.15, 0.15, 0.13, 0.1, 0.05, 0.008], out_of_head, 0.42), "Hair", ["Head"])
    pts = bezier((0.6 * sx, 0.15, 5.0), (0.75 * sx, 0.2, 4.7), (0.66 * sx, 0.3, 4.35), 6)
    add(strand(pts, [0.16, 0.16, 0.14, 0.1, 0.05, 0.008], out_of_head, 0.45), "Hair", ["Head"])
for i in range(16):                                       # messy spikes over the top and back
    th = -0.9 + 1.8 * (i % 6) / 5 + jitter(i, 0.12)       # left-right
    ph = 0.35 + 0.9 * (i // 6) / 2 + jitter(i + 7, 0.1)    # from the top (0) toward the back
    d = Vector((math.sin(th) * math.cos(ph * 0.6), math.sin(ph), math.cos(th) * math.cos(ph))).normalized()
    base = CAP_C + Vector((d.x * CAP_R.x, d.y * CAP_R.y, d.z * CAP_R.z)) * 0.9
    L = 0.42 + jitter(i + 3, 0.1)
    tip = base + d * L + Vector((0, 0.18, -0.05 * (i // 6)))
    mid = base.lerp(tip, 0.5) + d * 0.08
    add(strand(bezier(base, mid, tip, 5), [0.2, 0.18, 0.13, 0.07, 0.008], out_of_head, 0.5), "Hair", ["Head"])
for x in (-0.38, -0.13, 0.13, 0.38):                      # nape locks under the cap at the back
    pts = bezier((x, 0.5, 4.75), (x * 1.15, 0.7, 4.5), (x * 1.2, 0.64, 4.2), 5)
    add(strand(pts, [0.16, 0.15, 0.11, 0.06, 0.008], out_of_head, 0.5), "Hair", ["Head"])
add(tube((0, 0.55, 4.44), (0, 0.66, 4.3), 0.11, 0.105, n=12), "Armor_Obi", ["Head"])                                      # hair tie
pts = bezier((0, 0.64, 4.33), (0.08, 1.02, 3.95), (0.07, 0.86, 3.25), 8)
add(strand(pts, [0.13, 0.17, 0.18, 0.16, 0.13, 0.09, 0.05, 0.01], (1, 0, 0), 0.7, 10), "Hair", ["Head"])
for sx in (1, -1):
    pts = bezier((0.04 * sx, 0.66, 4.3), (0.16 * sx, 0.95, 3.95), (0.15 * sx, 0.85, 3.55), 6)
    add(strand(pts, [0.07, 0.08, 0.07, 0.05, 0.03, 0.006], (1, 0, 0), 0.6, 6), "Hair", ["Head"])

# ---------- torso: white kimono with crossed collar, open-front dark haori with lapels and back crest, obi ----------
TORSO = ["Hips", "Abdomen", "Torso"]
K_RINGS = [(2.0, 0.5), (2.9, 0.5), (3.53, 0.55), (3.8, 0.42)]
add(tube((0, 0.05, 2.0), (0, 0.05, 3.8), 0, 0, n=24, squash=0.75, rings=[((z - 2.0) / 1.8, r) for z, r in K_RINGS]), "Kimono", TORSO)
def k_radius(z):
    for (z0, r0), (z1, r1) in zip(K_RINGS, K_RINGS[1:]):
        if z <= z1: return r0 + (r1 - r0) * max(0.0, (z - z0) / (z1 - z0))
    return K_RINGS[-1][1]
def k_front(x, z, out=0.02): return Vector((x, 0.05 - 0.75 * math.sqrt(max(0.0, k_radius(z) ** 2 - x * x)) - out, z))
for sx, depth in ((1, 0.03), (-1, 0.02)):       # crossed collar: the wearer's left side lies on top (left over right)
    pts = [k_front(sx * (0.2 - 0.3 * t), 3.82 - 1.3 * t, depth) for t in (i / 7 for i in range(8))]
    add(strand(pts, [0.075] * 8, (0, -1, 0), 0.25, 8), "Kimono", ["Abdomen", "Torso"])

H_Z0, H_Z1 = 1.25, 3.84
H_RINGS = [(0.0, 0.74), (0.12, 0.72), (0.3, 0.63), (0.55, 0.6), (0.85, 0.62), (1.0, 0.48)]
def gap(z): return 0.13 + 0.3 * max(0.0, (z - 2.4) / 1.4)          # half-width of the open front
def open_front(bm):
    dead = [f for f in bm.faces if f.calc_center_median().y < -0.2 and abs(f.calc_center_median().x) < gap(f.calc_center_median().z)]
    bmesh.ops.delete(bm, geom=dead, context='FACES')
def hem_folds(i, ang):                                              # soft folds below the waist
    t = H_RINGS[i][0]
    return 0.05 * math.sin(10 * ang) * max(0.0, (0.3 - t) / 0.3)
haori = tube((0, 0.05, H_Z0), (0, 0.05, H_Z1), 0, 0, n=40, squash=0.78, caps=False, rings=H_RINGS, radial=hem_folds)
open_front(haori)
bmesh.ops.solidify(haori, geom=haori.faces[:], thickness=0.03)
add(haori, "ArmorDark_Haori", TORSO)
def h_radius(z):
    t = (z - H_Z0) / (H_Z1 - H_Z0)
    for (t0, r0), (t1, r1) in zip(H_RINGS, H_RINGS[1:]):
        if t <= t1: return r0 + (r1 - r0) * max(0.0, (t - t0) / (t1 - t0))
    return H_RINGS[-1][1]
for sx in (1, -1):                              # team-colour lapels along the opening
    pts = []
    for i in range(10):
        z = H_Z0 + 0.02 + (H_Z1 - 0.08 - H_Z0) * i / 9; x = sx * (gap(z) + 0.035)
        pts.append(Vector((x, 0.05 - 0.78 * math.sqrt(max(0.0, h_radius(z) ** 2 - x * x)) - 0.035, z)))
    add(strand(pts, [0.075] * 10, (0, -1, 0), 0.3, 8), "Armor_Obi", TORSO)
band = tube((0, 0.05, H_Z0 + 0.02), (0, 0.05, H_Z0 + 0.14), 0, 0, n=40, squash=0.78, caps=False,
            rings=[(0.0, 0.755), (1.0, 0.745)], radial=lambda i, a: 0.05 * math.sin(10 * a) / 0.75)
open_front(band); add(band, "Armor_Obi", ["Hips"])                     # hem band
add(tube((0, 0.52, 3.35), (0, 0.575, 3.35), 0.14, 0.14, n=20), "Kimono", ["Torso"])                    # back crest: white ring
add(tube((0, 0.57, 3.35), (0, 0.585, 3.35), 0.075, 0.075, n=20), "ArmorDark_Haori", ["Torso"])
add(tube((0, 0.05, 2.02), (0, 0.05, 2.42), 0.575, 0.575, n=24, squash=0.8), "Armor_Obi", ["Hips"])      # obi
add(box((0, 0.52, 2.22), (0.36, 0.14, 0.22)), "Armor_Obi", ["Hips"])                                   # obi knot at the back
for sx in (1, -1):                                                                                       # haori cord and knot
    add(strand([(0.17 * sx, -0.47, 3.05), (0.08 * sx, -0.51, 3.0), (0.0, -0.52, 2.98)], [0.025, 0.025, 0.025], (0, -1, 0), 1.0, 6), "Kimono", ["Torso"])
add(ellipsoid((0, -0.53, 2.98), (0.055, 0.045, 0.055), 8, 6), "Kimono", ["Torso"])

# ---------- hakama: waist, back plate, pleated legs ----------
pleats = lambda i, a: 0.035 * math.sin(8 * a)
add(tube((0, 0.06, 1.55), (0, 0.06, 2.1), 0.63, 0.585, n=32, squash=0.8, radial=pleats), "Hakama", ["Hips"])
add(box((0, 0.55, 2.0), (0.48, 0.07, 0.3)), "Hakama", ["Hips"])
add(tube((0, 0.06, 2.07), (0, 0.06, 2.13), 0.6, 0.6, n=24, squash=0.81), "WrapBand", ["Hips"])         # hakama ties
def fist(s):
    """Closed hand around the katana grip. The fingers and thumb are always on the grip, so the fist is shaped in the
    hold pose (Katana_Hold frame 0: palm, curled finger bones and thumb), moved back into the rest pose through the palm
    bone, and bound to the palm alone. Shape = convex hull of spheres swept along those bones."""
    o = "R" if s == "L" else "L"                        # the thumb bones next to Palm.L are named "*.R" in this rig
    keep = arm.animation_data.action
    arm.animation_data.action = bpy.data.actions["Katana_Hold"]; bpy.context.scene.frame_set(0); bpy.context.view_layer.update()
    PB = arm.pose.bones
    to_rest = arm.data.bones["Palm." + s].matrix_local @ PB["Palm." + s].matrix.inverted()
    segs = [(PB["Palm." + s].head, PB["Palm." + s].tail, 0.085), (PB["MiddleHand." + s].head, PB["MiddleHand." + s].tail, 0.07),
            (PB["Fingers." + s].head, PB["Fingers." + s].tail, 0.06), (PB["Thumb2." + o].head, PB["Thumb2." + o].tail, 0.045)]
    arm.animation_data.action = keep
    bm = bmesh.new()
    dirs = [Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
            for e in (-1.2, -0.6, 0.0, 0.6, 1.2) for a in (i * math.pi / 4 for i in range(8))] + [Vector((0, 0, 1)), Vector((0, 0, -1))]
    for a, b, r in segs:
        for t in (0.0, 0.25, 0.5, 0.75, 1.0):
            c = to_rest @ a.lerp(b, t)
            for d in dirs: bm.verts.new(c + d * r)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    loose = [v for v in bm.verts if not v.link_faces]
    if loose: bmesh.ops.delete(bm, geom=loose, context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(4), verts=bm.verts[:], edges=bm.edges[:])
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    return bm

SIDES = (("L", 1.0), ("R", -1.0))
for s, sx in SIDES:
    hip, knee = RB["UpperLeg." + s]; ankle = RB["LowerLeg." + s][1]
    leg_pleats = lambda i, a: (0.0, 0.03, 0.045, 0.05)[i] * math.sin(8 * a)
    add(tube(hip + Vector((0, 0, 0.25)), ankle + Vector((0, 0, 0.2)), 0, 0, n=24,
             rings=[(0, 0.36), (0.3, 0.41), (0.65, 0.47), (1.0, 0.53)], radial=leg_pleats), "Hakama", ["UpperLeg." + s, "LowerLeg." + s])
    # tabi, sandal, straps
    add(tube(ankle + Vector((0, 0, 0.05)), ankle + Vector((0, 0, 0.45)), 0.15, 0.165, n=12), "Kimono", ["LowerLeg." + s])
    x = ankle.x
    add(tube((x, 0.32, 0.11), (x, -0.5, 0.09), 0, 0, n=12, squash=0.62, rings=[(0, 0.13), (0.3, 0.16), (0.8, 0.14), (1.0, 0.07)]), "Kimono", ["Foot." + s])
    add(box((x, -0.07, 0.02), (0.36, 0.92, 0.04)), "Sandals", ["Foot." + s])
    for k in (1, -1):
        add(strand([(x + 0.15 * k, 0.0, 0.05), (x + 0.08 * k, -0.22, 0.2), (x + 0.01 * k, -0.36, 0.08)], [0.022, 0.022, 0.022], (0, 0, 1), 1.0, 6), "WrapBand", ["Foot." + s])

    # ---------- arms: shoulder, wide haori sleeve with team-colour cuff, kimono under-sleeve, forearm wraps, hands ----------
    sh0, sh1 = RB["Shoulder." + s]; ua0, ua1 = RB["UpperArm." + s]; la0, la1 = RB["LowerArm." + s]
    add(ellipsoid(sh1 + Vector((-0.05 * sx, 0, 0.02)), (0.3, 0.3, 0.28), 16, 10), "ArmorDark_Haori", ["Shoulder." + s, "UpperArm." + s])
    a, b = ua0 + (ua1 - ua0) * 0.05, ua1 + (la1 - la0) * 0.12
    prof = [(0, 0.3), (0.45, 0.36), (0.85, 0.42), (1.0, 0.44)]
    drop = [(0, 0, 0), (0, 0, -0.04), (0, 0, -0.1), (0, 0, -0.12)]     # the sleeve hangs below the arm
    sl = tube(a, b, 0, 0, n=20, squash=1.2, caps=False, rings=prof, offsets=drop)
    bmesh.ops.solidify(sl, geom=sl.faces[:], thickness=0.025)
    add(sl, "ArmorDark_Haori", ["UpperArm." + s, "LowerArm." + s])
    add(tube(a.lerp(b, 0.93) + Vector((0, 0, -0.11)), a.lerp(b, 1.0) + Vector((0, 0, -0.12)), 0.45, 0.455, n=20, squash=1.2, caps=False), "Armor_Obi", ["UpperArm." + s, "LowerArm." + s])
    add(tube(ua0, ua1, 0.2, 0.18, n=12), "Kimono", ["UpperArm." + s, "LowerArm." + s])
    w0, w1 = la0 + (la1 - la0) * 0.08, la1 + (la1 - la0) * 0.02
    add(tube(w0, w1, 0.158, 0.132, n=12), "Wraps", ["LowerArm." + s])
    ax = (w1 - w0).normalized(); side = Vector((0, 1, 0))
    for i in range(7):                                   # wrap bands, tilted like a spiral bandage
        c = w0.lerp(w1, 0.06 + 0.88 * i / 6); r = 0.17 - 0.026 * i / 6
        add(tube(c - ax * 0.025 - side * 0.03, c + ax * 0.025 + side * 0.03, r, r, n=12), "WrapBand", ["LowerArm." + s])
    add(fist(s), "Skin", ["Palm." + s])

# ---------- shading: smooth, but keep edges sharper than 45 degrees hard ----------
def finish(bm):
    sharp = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0.0) > math.radians(45)]
    if sharp: bmesh.ops.split_edges(bm, edges=sharp)
    for f in bm.faces: f.smooth = True

# ---------- join into one skinned mesh ----------
def seg_dist(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
    return (p - (a + ab * t)).length

old = bpy.data.objects.get("Samurai")
if old: bpy.data.objects.remove(old, do_unlink=True)
for m in [m for m in bpy.data.meshes if m.name.startswith("Samurai") and m.users == 0]: bpy.data.meshes.remove(m)
me = bpy.data.meshes.new("Samurai"); ob = bpy.data.objects.new("Samurai", me)
arm.users_collection[0].objects.link(ob)
mats = list(dict.fromkeys(m for _, m, _ in PARTS))
for m in mats: me.materials.append(mat(m))
allbm = bmesh.new(); vw = []
for bm, m, bones in PARTS:
    finish(bm)
    mi = mats.index(m); start = len(allbm.verts)
    tmp = bpy.data.meshes.new("tmp"); bm.to_mesh(tmp); bm.free()
    for p in tmp.polygons: p.material_index = mi
    allbm.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    allbm.verts.ensure_lookup_table()
    for v in allbm.verts[start:]:
        d = {b: seg_dist(v.co, *RB[b]) for b in bones}
        w = {b: 1.0 / (x + 0.05) ** 4 for b, x in d.items()}; tot = sum(w.values())
        vw.append({b: x / tot for b, x in w.items() if x / tot > 0.05})
allbm.to_mesh(me); allbm.free()
groups = {}
for i, ws in enumerate(vw):
    tot = sum(ws.values())
    for b, x in ws.items():
        g = groups.get(b) or ob.vertex_groups.new(name=b); groups[b] = g
        g.add([i], x / tot, 'REPLACE')
ob.parent = arm
mod = ob.modifiers.new("Armature", 'ARMATURE'); mod.object = arm
kn = bpy.data.objects.get("Knight")
if kn: kn.hide_render = True; kn.hide_set(True)
result = {"verts": len(me.vertices), "faces": len(me.polygons), "materials": mats, "groups": len(groups)}
