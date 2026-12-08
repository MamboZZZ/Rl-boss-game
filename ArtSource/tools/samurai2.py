# Samurai skin v3 on the new rig (D-028 draft): same design as samurai.py v2 (D-027 addendum), rebuilt for the stylized
# UAL-based rig in SamuraiRig.blend (samurai_rig.py), in metres, in the rig's own space (faces -Y, left = +X, up = +Z).
# Head and hair keep the v2 shapes (face v4, D-037): they are built in the v2 head's coordinates and mapped onto the new head with
# one scale (HEAD_MAP). Hands are the reference body's hands (BodyProxy), with their finger weights, so the UAL finger
# animation closes them around the sword. Haori skirt panels and sleeves have their own bones; Copy Rotation constraints
# make the panels follow the thighs (baked into the clips on export). Every shape number is (proposed), picked by eye.
# Run in Blender with SamuraiRig.blend open:  exec(open(r"D:\Unity\Rl boss game\ArtSource\tools\samurai2.py").read())
import bpy, bmesh, math
from mathutils import Vector, Matrix

rig = bpy.data.objects["SamuraiRig"]
proxy = bpy.data.objects["BodyProxy"]
RB = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in rig.data.bones}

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
    bsdf.inputs["Roughness"].default_value = 0.8; bsdf.inputs["Alpha"].default_value = 1.0
    m.diffuse_color = (c[0], c[1], c[2], 1.0)
    return m

PARTS = []   # (bmesh, material, bone list or None, fixed weights or None)
def add(bm, m, bones): PARTS.append((bm, m, bones, None))

# ---------- geometry helpers (as in samurai.py) ----------
def frame(a, b):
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
    a, b = Vector(a), Vector(b); x, y, z = frame(a, b)
    prof = rings or [(0.0, ra), (1.0, rb)]
    cs = [a.lerp(b, t) + (Vector(offsets[i]) if offsets else Vector()) for i, (t, _) in enumerate(prof)]
    return rings_mesh(cs, [r for _, r in prof], [x] * len(prof), [y] * len(prof), n, caps, rot, squash, radial)

def erings(rings, n, caps=False, radial=None):
    """Body-hugging shell: rings of (z, half-width, half-depth, centre y), bottom to top."""
    bm = bmesh.new(); loops = []
    for i, (z, rx, ry, cy) in enumerate(rings):
        loop = []
        for k in range(n):
            a = 2 * math.pi * k / n; f = 1.0 + (radial(i, a) if radial else 0.0)
            loop.append(bm.verts.new((math.cos(a) * rx * f, cy + math.sin(a) * ry * f, z)))
        loops.append(loop)
    for l0, l1 in zip(loops, loops[1:]):
        for k in range(n): bm.faces.new((l0[k], l0[(k + 1) % n], l1[(k + 1) % n], l1[k]))
    if caps: bm.faces.new(list(reversed(loops[0]))); bm.faces.new(loops[-1])
    return bm

def ring_at(rings, z):
    for r0, r1 in zip(rings, rings[1:]):
        if z <= r1[0]:
            t = max(0.0, (z - r0[0]) / (r1[0] - r0[0]))
            return tuple(r0[i] + (r1[i] - r0[i]) * t for i in range(4))
    return rings[-1]

def front(rings, x, z, out=0.0):
    _, rx, ry, cy = ring_at(rings, z)
    return Vector((x, cy - ry * math.sqrt(max(0.0, 1 - (x / rx) ** 2)) - out, z))

def strand(points, radii, thin_dir, flat=0.45, n=6):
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
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(c)) @ Matrix.Rotation(rotz, 4, 'Z') @ Matrix.Diagonal((r[0], r[1], r[2], 1)), verts=bm.verts)
    return bm

def box(c, size, rot=(0, 0, 0)):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    R = (Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 4, 'X'))
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(c)) @ R @ Matrix.Diagonal((size[0], size[1], size[2], 1)), verts=bm.verts)
    return bm

def jitter(i, s=1.0): return math.sin(i * 12.9898 + 78.233) * s

# ---------- head, face and hair: v2 shapes in v2 head coordinates, then mapped onto the new head ----------
HEAD = []
def hadd(bm, m): HEAD.append((bm, m))
HC, HR = Vector((0, 0.0, 4.72)), Vector((0.62, 0.6, 0.68))
NEW_HC = Vector((0, -0.006, 1.795))
HEAD_MAP = Matrix.Translation(NEW_HC) @ Matrix.Diagonal((0.14, 0.16, 0.18, 1)) @ Matrix.Translation(-HC)   # head 0.17 × 0.19 × 0.245 m

# Face v4 (D-037, student asked for a more handsome face): the male anime face rules of [151] and [152] (drawing
# tutorials, web): narrower, more horizontal eyes with a lifted outer corner and minimal lashes; thicker, straighter brows
# close above the eyes; a longer face with straight cheek-to-chin lines, a visible jaw corner and a squared chin; a nose
# with a bridge, its bottom just above 1/4 of the head height from the chin; a wider, straighter mouth a third of the way
# from the nose to the chin. Every number is (proposed), picked by eye against those rules.
CHIN_Z, JAW_Z, JAW_W, CHIN_W = 3.9, 4.3, 0.45, 0.14      # v2 head units
def ell_w(z): return HR.x * math.sqrt(max(0.0, 1 - ((z - HC.z) / HR.z) ** 2))
def face_w(z):                                              # half-width of the lower face: ellipse → jaw corner → chin
    if z >= 4.55: return ell_w(z)
    if z >= JAW_Z: return ell_w(4.55) + (JAW_W - ell_w(4.55)) * (4.55 - z) / (4.55 - JAW_Z)
    return JAW_W + (CHIN_W - JAW_W) * (JAW_Z - z) / (JAW_Z - CHIN_Z)
head = ellipsoid(HC, HR, 24, 16)
for v in head.verts:
    if v.co.z < 4.55:
        e = ell_w(v.co.z)
        z2 = 4.55 - (4.55 - v.co.z) * (4.55 - CHIN_Z) / (4.55 - (HC.z - HR.z))
        v.co.x = v.co.x * face_w(z2) / e if e > 1e-6 else 0.0
        t = min(1.0, (4.55 - z2) / 0.6)
        if v.co.y < 0: v.co.y *= 1 - 0.12 * t
        v.co.z = z2
head.normal_update()
hadd(head, "Skin")
from mathutils.bvhtree import BVHTree
HEAD_BVH = BVHTree.FromBMesh(head)
def surf(x, z, out=0.0):
    """Front surface of the shaped head at (x, z), plus its normal."""
    hit = HEAD_BVH.ray_cast(Vector((x, -3.0, z)), Vector((0, 1, 0)))
    p, n = hit[0], hit[1]
    if n.y > 0: n = -n
    return p + n * out, n
def tilt(bm, c, n, ang):                                    # turn a flat face part about its own normal
    bmesh.ops.rotate(bm, cent=c, matrix=Matrix.Rotation(ang, 3, n), verts=bm.verts)
EYE_Z = 4.655
for sx in (1, -1):
    c, n = surf(0.22 * sx, EYE_Z)
    yaw = math.atan2(n.x, -n.y); lift = math.radians(7) * sx       # outer corner up
    parts = [
        (ellipsoid(c + n * 0.004, (0.135, 0.022, 0.078), 12, 8, yaw), "EyeWhite"),
        (ellipsoid(c + n * 0.018 + Vector((-0.012 * sx, 0, 0.004)), (0.064, 0.02, 0.07), 12, 8, yaw), "Iris"),
        (ellipsoid(c + n * 0.03 + Vector((-0.012 * sx, 0, 0.0)), (0.03, 0.012, 0.042), 8, 6, yaw), "Eyes"),
        (ellipsoid(c + n * 0.042 + Vector((0.016 * sx, 0, 0.026)), (0.017, 0.01, 0.017), 6, 4, yaw), "EyeWhite"),
    ]
    for bm, m in parts: tilt(bm, c, n, lift); hadd(bm, m)
    rot = Matrix.Rotation(lift, 3, n)
    def onface(dx, dz, out):
        q = c + rot @ Vector((dx * sx * math.cos(yaw), 0, dz))
        return surf(q.x, q.z, out)[0]
    lid = [onface(dx, dz, 0.022) for dx, dz in ((-0.14, 0.03), (-0.07, 0.07), (0.02, 0.083), (0.1, 0.07), (0.16, 0.035), (0.19, 0.012))]
    hadd(strand(lid, [0.014, 0.02, 0.022, 0.022, 0.016, 0.006], lambda p: (p - HC), 0.4, 6), "Eyes")      # upper lid line
    low = [onface(dx, dz, 0.018) for dx, dz in ((0.02, -0.074), (0.08, -0.06), (0.12, -0.038))]
    hadd(strand(low, [0.004, 0.007, 0.003], lambda p: (p - HC), 0.4, 6), "Eyes")                           # short lower lid
    brow = [surf(0.22 * sx + dx * sx, z, 0.022)[0] for dx, z in ((-0.15, 4.775), (-0.05, 4.8), (0.06, 4.81), (0.15, 4.8), (0.19, 4.78))]
    hadd(strand(brow, [0.03, 0.034, 0.032, 0.022, 0.008], lambda p: (p - HC), 0.4, 6), "Hair")
    hadd(ellipsoid((0.6 * sx, 0.02, 4.6), (0.05, 0.12, 0.16), 8, 6), "Skin")
bridge = [surf(0.0, z, -0.012 + 0.012 * (4.5 - z) / 0.15)[0] for z in (4.5, 4.44, 4.38, 4.35)]
hadd(strand(bridge, [0.007, 0.011, 0.014, 0.013], (1, 0, 0), 0.8, 6), "Skin")                               # nose bridge
tip, tn = surf(0.0, 4.34, -0.004)
hadd(ellipsoid(tip, (0.024, 0.018, 0.022), 8, 6), "Skin")                                                   # nose tip
mouth = [surf(x, z, 0.008)[0] for x, z in ((-0.085, 4.2), (-0.03, 4.194), (0.03, 4.194), (0.085, 4.2))]
hadd(strand(mouth, [0.008, 0.012, 0.012, 0.008], (0, -1, 0), 0.5, 6), "Eyes")
CAP_C, CAP_R = Vector((0, 0.1, 4.9)), Vector((0.67, 0.64, 0.63))
hadd(ellipsoid(CAP_C, CAP_R, 24, 14), "Hair")
out_of_head = lambda p: (p - CAP_C)
for i, (x, tipz) in enumerate(((-0.44, 4.6), (-0.3, 4.8), (-0.15, 4.88), (0.0, 4.76), (0.15, 4.88), (0.3, 4.8), (0.44, 4.6))):
    dx = 0.05 * (1 if i % 2 else -1) + (0.06 * math.copysign(1, x) if abs(x) > 0.35 else 0.0)
    pts = bezier((x * 0.8, -0.35, 5.3), (x, -0.72, 5.12), (x + dx, -0.64, tipz), 6)
    hadd(strand(pts, [0.17, 0.17, 0.15, 0.11, 0.06, 0.008], out_of_head, 0.42), "Hair")
for sx in (1, -1):
    pts = bezier((0.55 * sx, -0.18, 5.05), (0.74 * sx, -0.32, 4.7), (0.6 * sx, -0.38, 4.18), 6)
    hadd(strand(pts, [0.15, 0.15, 0.13, 0.1, 0.05, 0.008], out_of_head, 0.42), "Hair")
    pts = bezier((0.6 * sx, 0.15, 5.0), (0.75 * sx, 0.2, 4.7), (0.66 * sx, 0.3, 4.35), 6)
    hadd(strand(pts, [0.16, 0.16, 0.14, 0.1, 0.05, 0.008], out_of_head, 0.45), "Hair")
for i in range(16):
    th = -0.9 + 1.8 * (i % 6) / 5 + jitter(i, 0.12)
    ph = 0.35 + 0.9 * (i // 6) / 2 + jitter(i + 7, 0.1)
    d = Vector((math.sin(th) * math.cos(ph * 0.6), math.sin(ph), math.cos(th) * math.cos(ph))).normalized()
    base = CAP_C + Vector((d.x * CAP_R.x, d.y * CAP_R.y, d.z * CAP_R.z)) * 0.9
    L = 0.42 + jitter(i + 3, 0.1)
    tip = base + d * L + Vector((0, 0.18, -0.05 * (i // 6)))
    mid = base.lerp(tip, 0.5) + d * 0.08
    hadd(strand(bezier(base, mid, tip, 5), [0.2, 0.18, 0.13, 0.07, 0.008], out_of_head, 0.5), "Hair")
for x in (-0.38, -0.13, 0.13, 0.38):
    pts = bezier((x, 0.5, 4.75), (x * 1.15, 0.7, 4.5), (x * 1.2, 0.64, 4.2), 5)
    hadd(strand(pts, [0.16, 0.15, 0.11, 0.06, 0.008], out_of_head, 0.5), "Hair")
hadd(tube((0, 0.55, 4.44), (0, 0.66, 4.3), 0.11, 0.105, n=12), "Armor_Obi")          # hair tie
for bm, m in HEAD:
    bmesh.ops.transform(bm, matrix=HEAD_MAP, verts=bm.verts)
    add(bm, m, ["Head"])

# ponytail in metres along the hair_tail bones, so it can swing
tie = HEAD_MAP @ Vector((0, 0.62, 4.36))
pts = bezier(tie, tie + Vector((0.012, 0.11, -0.12)), tie + Vector((0.01, 0.07, -0.37)), 9)
add(strand(pts, [0.02, 0.028, 0.031, 0.03, 0.027, 0.022, 0.016, 0.009, 0.002], (1, 0, 0), 0.7, 10), "Hair",
    ["Head", "hair_tail_01", "hair_tail_02", "hair_tail_03"])
for sx in (1, -1):
    pts = bezier(tie + Vector((0.006 * sx, 0.005, -0.005)), tie + Vector((0.03 * sx, 0.09, -0.08)), tie + Vector((0.028 * sx, 0.07, -0.22)), 6)
    add(strand(pts, [0.012, 0.014, 0.012, 0.009, 0.005, 0.001], (1, 0, 0), 0.6, 6), "Hair", ["Head", "hair_tail_01", "hair_tail_02"])
add(tube((0, 0.0, 1.585), (0, -0.006, 1.72), 0.048, 0.042, n=12), "Skin", ["neck_01", "Head"])   # D-037: about the pupil distance [151]

# ---------- torso: kimono with crossed collar, open-front haori with lapels, hem band and back crest, obi ----------
TORSO = ["pelvis", "spine_01", "spine_02", "spine_03"]
K = [(0.97, 0.15, 0.125, 0.0), (1.12, 0.142, 0.117, -0.01), (1.27, 0.172, 0.135, 0.0), (1.40, 0.186, 0.152, 0.02),
     (1.53, 0.176, 0.14, 0.03), (1.61, 0.12, 0.1, 0.025), (1.655, 0.062, 0.058, 0.012)]
add(erings(K, 24, caps=True), "Kimono", TORSO)
for sx, depth in ((1, 0.007), (-1, 0.004)):            # crossed collar, the wearer's left side on top
    pts = [front(K, sx * (0.047 - 0.087 * t), 1.645 - 0.44 * t, depth) for t in (i / 7 for i in range(8))]
    add(strand(pts, [0.02] * 8, (0, -1, 0), 0.25, 8), "Kimono", TORSO)

HZ0, HZ1 = 0.62, 1.62
H = [(0.62, 0.285, 0.225, 0.0), (0.72, 0.27, 0.212, 0.0), (0.86, 0.24, 0.192, 0.0), (1.0, 0.205, 0.168, 0.0),
     (1.14, 0.185, 0.155, -0.005), (1.30, 0.2, 0.163, 0.005), (1.45, 0.212, 0.168, 0.02), (1.56, 0.205, 0.155, 0.03), (1.65, 0.13, 0.11, 0.02)]
def gap(z): return 0.03 + 0.085 * min(1.0, max(0.0, (z - 1.12) / 0.48))
def open_front(bm, cy=0.0):
    dead = [f for f in bm.faces if f.calc_center_median().y < cy - 0.05 and abs(f.calc_center_median().x) < gap(f.calc_center_median().z)]
    bmesh.ops.delete(bm, geom=dead, context='FACES')
folds = lambda i, a: 0.05 * math.sin(10 * a) * max(0.0, (0.95 - H[i][0]) / 0.33)
haori = erings(H, 48, radial=folds)
open_front(haori)
bmesh.ops.solidify(haori, geom=haori.faces[:], thickness=0.008)
HAORI_SKIRT = ["haori_back_01", "haori_back_02", "haori_front_l_01", "haori_front_l_02", "haori_front_r_01", "haori_front_r_02",
               "haori_side_l_01", "haori_side_l_02", "haori_side_r_01", "haori_side_r_02"]
def haori_bones(p):                                     # skirt panels below the waist, chest bones above it
    return ["pelvis"] + HAORI_SKIRT if p.z < 0.97 else TORSO + ["clavicle_l", "clavicle_r"]
add(haori, "ArmorDark_Haori", haori_bones)
for sx in (1, -1):                                     # team-colour lapels along the opening
    pts = []
    for i in range(12):
        z = HZ0 + 0.01 + (HZ1 - 0.03 - HZ0) * i / 11; x = sx * (gap(z) + 0.012)
        pts.append(front(H, x, z, 0.01))
    add(strand(pts, [0.024] * 12, (0, -1, 0), 0.3, 8), "Armor_Obi", haori_bones)
band = erings([(HZ0 + 0.005, 0.29, 0.229, 0.0), (HZ0 + 0.045, 0.283, 0.223, 0.0)], 48, radial=lambda i, a: 0.05 * math.sin(10 * a))
open_front(band); add(band, "Armor_Obi", HAORI_SKIRT)
add(tube((0, 0.17, 1.44), (0, 0.19, 1.44), 0.048, 0.048, n=20), "Kimono", ["spine_03"])            # back crest
add(tube((0, 0.188, 1.44), (0, 0.194, 1.44), 0.026, 0.026, n=20), "ArmorDark_Haori", ["spine_03"])
add(erings([(1.05, 0.158, 0.13, -0.008), (1.18, 0.158, 0.13, -0.008)], 24, caps=False), "Armor_Obi", ["pelvis", "spine_01"])  # obi
for sx in (1, -1):                                     # haori cord
    p0 = front(H, 0.06 * sx, 1.34, 0.004); p2 = front(H, 0.0, 1.32, 0.02)
    add(strand([p0, p0.lerp(p2, 0.5) + Vector((0, -0.01, 0)), p2], [0.008] * 3, (0, -1, 0), 1.0, 6), "Kimono", ["spine_02", "spine_03"])
add(ellipsoid(front(H, 0.0, 1.32, 0.03), (0.018, 0.015, 0.018), 8, 6), "Kimono", ["spine_02", "spine_03"])

# ---------- hakama: waist, back plate, wide pleated legs ----------
add(erings([(0.9, 0.2, 0.165, 0.0), (1.06, 0.176, 0.146, -0.005), (1.075, 0.17, 0.142, -0.005)], 32,
           radial=lambda i, a: 0.035 * math.sin(8 * a)), "Hakama", ["pelvis", "thigh_l", "thigh_r"])
add(erings([(1.055, 0.17, 0.145, -0.006), (1.075, 0.17, 0.145, -0.006)], 24), "WrapBand", ["pelvis"])

SIDES = (("l", 1.0), ("r", -1.0))
for s, sx in SIDES:
    hip, knee = RB["thigh_" + s]; ankle = RB["calf_" + s][1]
    add(tube(hip + Vector((0.0, 0, 0.04)), ankle + Vector((0, 0, 0.05)), 0, 0, n=24,
             rings=[(0, 0.1), (0.3, 0.12), (0.65, 0.145), (1.0, 0.165)], radial=lambda i, a: (0.0, 0.03, 0.045, 0.05)[i] * math.sin(8 * a)),
        "Hakama", ["pelvis", "thigh_" + s, "calf_" + s])
    x = ankle.x
    add(tube(ankle + Vector((0, 0, -0.04)), ankle + Vector((0, 0, 0.11)), 0.046, 0.05, n=12), "Kimono", ["calf_" + s, "foot_" + s])   # tabi
    add(tube((x, 0.1, 0.04), (x, -0.205, 0.032), 0, 0, n=12, squash=0.62,
             rings=[(0, 0.042), (0.3, 0.054), (0.8, 0.048), (1.0, 0.022)]), "Kimono", ["foot_" + s, "ball_" + s])
    add(box((x, -0.05, 0.007), (0.115, 0.31, 0.014)), "Sandals", ["foot_" + s, "ball_" + s])
    for k in (1, -1):
        add(strand([(x + 0.05 * k, 0.0, 0.017), (x + 0.027 * k, -0.075, 0.068), (x + 0.004 * k, -0.125, 0.027)], [0.007] * 3, (0, 0, 1), 1.0, 6), "WrapBand", ["foot_" + s])

    # ---------- arms: haori shoulder and wide sleeve with team-colour cuff, kimono under-sleeve, forearm wraps ----------
    ua0, ua1 = RB["upperarm_" + s]; la0, la1 = RB["lowerarm_" + s]
    add(ellipsoid(ua0 + Vector((-0.025 * sx, 0.0, 0.0)), (0.085, 0.085, 0.078), 16, 10), "ArmorDark_Haori", ["spine_03", "clavicle_" + s, "upperarm_" + s])
    a, b = ua0 + (ua1 - ua0) * 0.05, ua1 + (la1 - la0) * 0.12
    sl = tube(a, b, 0, 0, n=20, squash=1.2, caps=False, rings=[(0, 0.1), (0.45, 0.125), (0.85, 0.145), (1.0, 0.152)],
              offsets=[(0, 0, 0), (0, 0, -0.014), (0, 0, -0.035), (0, 0, -0.042)])
    bmesh.ops.solidify(sl, geom=sl.faces[:], thickness=0.008)
    add(sl, "ArmorDark_Haori", ["clavicle_" + s, "upperarm_" + s, "lowerarm_" + s])
    add(tube(a.lerp(b, 0.93) + Vector((0, 0, -0.038)), a.lerp(b, 1.0) + Vector((0, 0, -0.042)), 0.155, 0.157, n=20, squash=1.2, caps=False),
        "Armor_Obi", ["upperarm_" + s, "lowerarm_" + s])
    add(tube(ua0, ua1, 0.072, 0.064, n=12), "Kimono", ["upperarm_" + s, "lowerarm_" + s])
    w0, w1 = la0 + (la1 - la0) * 0.08, la1 + (la1 - la0) * 0.02
    add(tube(w0, w1, 0.056, 0.045, n=12), "Wraps", ["lowerarm_" + s])
    ax = (w1 - w0).normalized(); side = Vector((0, 1, 0))
    for i in range(7):
        c = w0.lerp(w1, 0.06 + 0.88 * i / 6); r = 0.06 - 0.01 * i / 6
        add(tube(c - ax * 0.009 - side * 0.011, c + ax * 0.009 + side * 0.011, r, r, n=12), "WrapBand", ["lowerarm_" + s])

# ---------- hands: the reference body's hands with their own finger weights ----------
gi = {g.index: g.name for g in proxy.vertex_groups}
def hand_bone(n): return n is not None and (n.startswith("hand_") or any(n.startswith(k) for k in ("index", "middle", "ring", "pinky", "thumb")))
pm = proxy.data
keep = set()
for v in pm.vertices:
    if v.groups:
        g = max(v.groups, key=lambda g: g.weight)
        if hand_bone(gi.get(g.group)) and abs(v.co.x) > 0.74: keep.add(v.index)
bm = bmesh.new(); idx = {}
for i in sorted(keep): idx[i] = bm.verts.new(pm.vertices[i].co)
for p in pm.polygons:
    if all(i in keep for i in p.vertices): bm.faces.new([idx[i] for i in p.vertices])
loose = [v for v in bm.verts if not v.link_faces]
order = [i for i in sorted(keep)]
weights = [{gi[g.group]: g.weight for g in pm.vertices[i].groups if g.weight > 0.01} for i in order]
for v in loose: v.tag = True
keepw = [w for v, w in zip(bm.verts, weights) if not v.tag]
if loose: bmesh.ops.delete(bm, geom=loose, context='VERTS')
PARTS.append((bm, "Skin", None, keepw))

# ---------- shading and join ----------
def finish(bm):
    sharp = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0.0) > math.radians(45)]
    if sharp: bmesh.ops.split_edges(bm, edges=sharp)
    for f in bm.faces: f.smooth = True

def seg_dist(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
    return (p - (a + ab * t)).length

old = bpy.data.objects.get("Samurai")
if old: bpy.data.objects.remove(old, do_unlink=True)
for m in [m for m in bpy.data.meshes if m.name.startswith("Samurai") and m.users == 0]: bpy.data.meshes.remove(m)
me = bpy.data.meshes.new("Samurai"); ob = bpy.data.objects.new("Samurai", me)
rig.users_collection[0].objects.link(ob)
mats = list(dict.fromkeys(m for _, m, _, _ in PARTS))
for m in mats: me.materials.append(mat(m))
allbm = bmesh.new(); vw = []
for bm, m, bones, fixed in PARTS:
    if fixed is None: finish(bm)
    else:
        for f in bm.faces: f.smooth = True
    mi = mats.index(m); start = len(allbm.verts)
    tmp = bpy.data.meshes.new("tmp"); bm.to_mesh(tmp); bm.free()
    for p in tmp.polygons: p.material_index = mi
    allbm.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    allbm.verts.ensure_lookup_table()
    if fixed is not None:
        vw += fixed[:len(allbm.verts) - start]; continue
    for v in allbm.verts[start:]:
        bl = bones(v.co) if callable(bones) else bones
        d = {b: seg_dist(v.co, *RB[b]) for b in bl}
        w = {b: 1.0 / (x + 0.015) ** 4 for b, x in d.items()}; tot = sum(w.values())
        vw.append({b: x / tot for b, x in w.items() if x / tot > 0.05})
allbm.to_mesh(me); allbm.free()
groups = {}
for i, ws in enumerate(vw):
    tot = sum(ws.values())
    for b, x in ws.items():
        g = groups.get(b) or ob.vertex_groups.new(name=b); groups[b] = g
        g.add([i], x / tot, 'REPLACE')
ob.parent = rig; ob.matrix_parent_inverse = Matrix.Identity(4)
mod = ob.modifiers.new("Armature", 'ARMATURE'); mod.object = rig
proxy.hide_render = True; proxy.hide_set(True)

# haori panels follow the thighs (baked into the clips on export); influence (proposed)
for s in ("l", "r"):
    for bn, tgt, inf in ((f"haori_front_{s}_01", f"thigh_{s}", 0.6), (f"haori_side_{s}_01", f"thigh_{s}", 0.35), ("haori_back_01", f"thigh_{s}", 0.25)):
        pb = rig.pose.bones[bn]
        name = f"follow_{tgt}"
        if name in pb.constraints: pb.constraints.remove(pb.constraints[name])
        c = pb.constraints.new('COPY_ROTATION'); c.name = name; c.target = rig; c.subtarget = tgt
        c.owner_space = c.target_space = 'LOCAL'; c.mix_mode = 'ADD'; c.influence = inf
result = {"verts": len(me.vertices), "faces": len(me.polygons), "materials": mats, "groups": len(groups), "nvw": len(vw)}
