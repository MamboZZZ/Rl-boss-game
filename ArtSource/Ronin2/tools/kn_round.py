import bpy, math, bmesh
from mathutils import Vector, Matrix
D = r'D:\Unity\Rl boss game\ArtSource\Ronin2\tools'
exec(open(D + r'\kn_sculpt.py').read())
exec(open(D + r'\kn_face_ops.py').read())
exec(open(D + r'\kn_lib.py').read())
exec(open(D + r'\kn_weights.py').read())
RIG = bpy.data.objects['SamuraiRig']


def islands(bm, mi):
    fs = [f for f in bm.faces if f.material_index == mi]
    fset = set(fs); seen = set(); out = []
    for f in fs:
        if f in seen:
            continue
        st = [f]; seen.add(f); comp = []
        while st:
            g_ = st.pop(); comp.append(g_)
            for e in g_.edges:
                for h in e.link_faces:
                    if h in fset and h not in seen:
                        seen.add(h); st.append(h)
        out.append({v for g_ in comp for v in g_.verts})
    return out


def post():
    me = BASE.data
    M = {m.name: i for i, m in enumerate(me.materials)}
    bm = bmesh.new(); bm.from_mesh(me)
    mouth = set(); brows = set(); eye = {1: set(), -1: set()}
    for vs in islands(bm, M['Eyes']):
        zs = [v.co.z for v in vs]; xs = [abs(v.co.x) for v in vs]
        if max(zs) < 1.72:
            mouth |= vs
        elif min(xs) < 0.016 and max(xs) > 0.05:
            brows |= vs
        else:
            s = 1 if sum(v.co.x for v in vs) > 0 else -1; eye[s] |= vs
    for mat in ('EyeWhite', 'Iris'):
        for vs in islands(bm, M[mat]):
            s = 1 if sum(v.co.x for v in vs) > 0 else -1; eye[s] |= vs
    mc = sum((v.co for v in mouth), Vector()) / max(1, len(mouth))
    for v in mouth:
        v.co.y -= MOUTH_FWD
        v.co.x = mc.x + (v.co.x - mc.x) * MOUTH_W
    for s, vs in eye.items():
        wh = [v.co for v in vs]
        c = sum(wh, Vector()) / len(wh)
        for v in vs:
            d = (v.co - c) * EYE_S
            d.z *= EYE_Z
            v.co = c + d + Vector((-s * EYE_IN, -0.002, EYE_UP))
    for side in (1, -1):
        bv = [v for v in brows if (v.co.x > 0) == (side > 0)]
        if not bv:
            continue
        # fit the brow's centre line z = a + b*|x|, then set a gentle slope and thicken across the line
        n = len(bv); ax = [abs(v.co.x) for v in bv]; zs = [v.co.z for v in bv]
        mx = sum(ax) / n; mz = sum(zs) / n
        b = sum((a - mx) * (z - mz) for a, z in zip(ax, zs)) / max(1e-9, sum((a - mx) ** 2 for a in ax))
        for v, a, z in zip(bv, ax, zs):
            off = z - (mz + b * (a - mx))
            v.co.z = mz + BROW_SLOPE * (a - mx) + off * BROW_THICK - BROW_DOWN
            v.co.x -= side * 0.002; v.co.y -= 0.003
    bm.to_mesh(me); bm.free(); me.update()
    # flat-shade the nose so its side planes read from the front
    for p in me.polygons:
        c = p.center
        if p.material_index == M['Skin'] and abs(c.x) < 0.022 and 1.725 < c.z < 1.81 and c.y < -0.116:
            p.use_smooth = False


HAIR_TIE = Vector((0, 0.11, 1.80))
ERI_EXT = 0.0
HL_Y = 0.02
HL_FRONT = 1.85
HL_SIDE = 1.765
HL_RUN = 0.06
HAIR_X = (-0.054, -0.018, 0.018, 0.054)
HAIR_R = 0.032
HAIR_BUMP = 0.005
TEMPLE = False


def build_hair():
    for n in ('KN_01_Hair', 'KN_02_Ponytail', 'KN_02_Tie'):
        o = bpy.data.objects.get(n)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    HS = HEAD_S
    C = Vector((0, 0.008 * HS, 1.66 + (1.795 - 1.66) * HS))
    RX, RY, RZ = .097 * HS * HEAD_SX, .111 * HS, .106 * HS

    def surf(d, off=0.0):
        d = Vector((d.x / RX, d.y / RY, d.z / RZ)).normalized()
        p = Vector((d.x * RX, d.y * RY, d.z * RZ))
        return C + p + p.normalized() * off

    def strand(bm, pts, r0, r1, flat=0.45, seg=6):
        rings = []
        for i, p in enumerate(pts):
            t = i / (len(pts) - 1); r = r0 + (r1 - r0) * t
            tg = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            out = (p - C).normalized(); side = tg.cross(out).normalized(); up = side.cross(tg).normalized()
            rings.append([p + side * r * math.cos(2 * math.pi * k / seg) + up * r * flat * math.sin(2 * math.pi * k / seg) for k in range(seg)])
        vs = loft(bm, rings)
        tip = bm.verts.new(pts[-1] + (pts[-1] - pts[-2]).normalized() * max(r1, 0.004) * 2)
        for k in range(seg):
            bm.faces.new((vs[-1][k], vs[-1][(k + 1) % seg], tip))

    tie = Vector((0, HAIR_TIE.y * HS, 1.66 + (HAIR_TIE.z - 1.66) * HS))
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=16, radius=1,
                              matrix=Matrix.Translation(C) @ Matrix.Diagonal((RX, RY, RZ, 1)))
    hl_front = 1.66 + (HL_FRONT - 1.66) * HS
    hl_side = 1.66 + (HL_SIDE - 1.66) * HS
    hl_back = 1.66 + (1.70 - 1.66) * HS

    def thr(y):
        t = min(1, max(0, (y + 0.04) / 0.06))
        return hl_front + (hl_side - hl_front) * t if y < HL_Y else hl_side + (hl_back - hl_side) * min(1, (y - HL_Y) / HL_RUN)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < thr(v.co.y)], context='VERTS')
    # smooth hairline: snap the open edge onto the hairline curve
    for e in bm.edges:
        if e.is_boundary:
            for v in e.verts:
                z = thr(v.co.y); d = v.co - C
                ang = math.atan2(d.y / RY, d.x / RX)
                s_ = math.sqrt(max(0, 1 - ((z - C.z) / RZ) ** 2))
                v.co = Vector((C.x + RX * s_ * math.cos(ang), C.y + RY * s_ * math.sin(ang), z))
    # five wide swept clumps over the top, flowing into the tie
    for x in HAIR_X:
        a = surf(Vector((x * HS, -0.11, hl_front + 0.004 - C.z)), 0.002)
        pts = [surf((a - C).lerp(tie - C, i / 7), 0.004 + HAIR_BUMP * math.sin(math.pi * i / 7)) for i in range(8)]
        strand(bm, pts, HAIR_R * HS, 0.010, flat=0.22, seg=10)
    # side clumps from the temples back to the tie, covering the side edge
    # side-swept fringe and face-framing strands
    for x0, x1, z1, r in ((0.035, -0.055, 1.812, 0.017), (0.025, -0.072, 1.797, 0.018), (0.048, -0.035, 1.83, 0.015), (0.012, -0.085, 1.787, 0.015)):
        a = surf(Vector((x0 * HS, -0.06, 1.66 + (1.89 - 1.66) * HS - C.z)), 0.006)
        b = surf(Vector((x1 * HS, -0.1, 1.66 + (z1 - 1.66) * HS - C.z)), 0.012)
        pts = [surf(a.lerp(b, k / 5) - C, 0.008 + 0.01 * math.sin(math.pi * k / 5)) for k in range(6)]
        strand(bm, pts, r * HS, 0.004)
    for s in ():   # framing strands removed in round 5 (read as horns)
        pts = [Vector((s * 0.062, -0.094, 1.85)), Vector((s * 0.076, -0.1, 1.81)), Vector((s * 0.08, -0.096, 1.775))]
        pts = [Vector((p.x * HS, p.y * HS, 1.66 + (p.z - 1.66) * HS)) for p in pts]
        strand(bm, pts, 0.005, 0.002, flat=0.5)
    if TEMPLE:   # short pointed sideburns from the temple toward the cheekbone
        for s in (-1, 1):
            a = surf(Vector((s * 0.09 * HS, -0.045 * HS, (1.79 - 1.66) * HS + 1.66 - C.z)), 0.002)
            pts = [a + Vector((s * 0.001 * i, -0.003 * i, -0.009 * i)) for i in range(5)]
            pts = [surf(p - C, 0.003) for p in pts]
            strand(bm, pts, 0.011 * HS, 0.002, flat=0.4)
    h = make('KN_01_Hair', bm, 'hair', smooth=True)
    solidify(h, 0.004, inner=False)
    # ponytail: tied low at the back of the crown, curving down
    pts = [tie + Vector(d) for d in ((0, -0.01, 0), (0, 0.035, 0.008), (0, 0.072, -0.02), (0, 0.092, -0.10), (0, 0.1, -0.22), (0, 0.1, -0.34), (0, 0.093, -0.46), (0, 0.083, -0.57))]
    rad = [.026, .042, .046, .044, .038, .031, .022, .012]
    bm = bmesh.new(); rings = []
    for i, (p, r) in enumerate(zip(pts, rad)):
        tg = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        q = tg.to_track_quat('Z', 'Y').to_matrix()
        rings.append([p + q @ Vector((r * 1.15 * math.cos(2 * math.pi * k / 10), r * math.sin(2 * math.pi * k / 10), 0)) for k in range(10)])
    loft(bm, rings, cap_bot=True)
    end = pts[-1]
    for dx, dy, L in ((-0.012, 0, 0.10), (0.012, 0.006, 0.085), (0, -0.008, 0.07)):
        cone(bm, end + Vector((dx, dy, 0.02)), end + Vector((dx * 2, dy + 0.012, -L)), 0.012)
    make('KN_02_Ponytail', bm, 'hair', smooth=True)
    bm = bmesh.new(); tg = (pts[2] - pts[0]).normalized()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=.032, radius2=.032, depth=.03,
                          matrix=Matrix.Translation(pts[0].lerp(pts[1], 0.5)) @ tg.to_track_quat('Z', 'Y').to_matrix().to_4x4())
    make('KN_02_Tie', bm, 'gi')
    setw(bpy.data.objects['KN_01_Hair'], lambda co: {'Head': 1.0})
    for n in ('KN_02_Ponytail', 'KN_02_Tie'):
        setw(bpy.data.objects[n], lambda co: {'Head': 1.0} if co.z > 1.78 else seg_w(co, ['hair_tail_01', 'hair_tail_02', 'hair_tail_03']))


def neck_collar():
    gi = bpy.data.objects['KN_05_Gi']
    for v in gi.data.vertices:
        if v.co.z > 1.615:
            d = Vector((v.co.x, v.co.y - 0.005, 0))
            if d.length < 0.074:
                d = d.normalized() * 0.074
            v.co.x, v.co.y = d.x, d.y + 0.005
        if v.co.z > 1.60:   # clean top edge, hidden under the collar band
            v.co.z = 1.60 if v.co.y < -0.03 else min(v.co.z, 1.632)
    gi.data.update()
    o = bpy.data.objects.get('KN_04_Juban')
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
    bm = bmesh.new(); n = 32; lo = []; hi = []
    for i in range(n + 1):
        t = math.pi / 2 + 2 * math.pi * i / n
        p = Vector((0.07 * math.cos(t), 0.005 + 0.07 * math.sin(t), 1.638))
        dip = 0.035 * max(0, min(1, (-p.y - 0.02) / 0.04))
        lo.append(bm.verts.new(p - Vector((0, 0, dip))))
        hi.append(bm.verts.new(p + Vector((0, 0, 0.03 - dip))))
    for i in range(n):
        bm.faces.new((lo[i], lo[i + 1], hi[i + 1], hi[i]))
    jb = make('KN_04_Juban', bm, 'white'); solidify(jb, .005, inner=False)
    setw(jb, transfer)


def build_eri():
    # clean kimono collar: a gi-coloured band plus a white under-collar edge, from the nape to a V on the chest
    gi = bpy.data.objects['KN_05_Gi']
    for n in ('KN_05_Eri', 'KN_05_EriW'):
        o = bpy.data.objects.get(n)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    bmg = bmesh.new(); bmw = bmesh.new()
    NC = Vector((0, 0.005, 1.70))
    for s in (1, -1):
        ctrl = [(0, 0.074, 1.645), (s * 0.05, 0.058, 1.643), (s * 0.075, 0.0, 1.636), (s * 0.064, -0.052, 1.612),
                (s * 0.038, -0.086, 1.57), (s * 0.012, -0.1, 1.53), (-s * 0.012, -0.106, 1.49)]
        ctrl = [(a, b, c + ERI_EXT) for a, b, c in ctrl]
        path = []
        for i in range(len(ctrl) - 1):
            a, b = Vector(ctrl[i]), Vector(ctrl[i + 1])
            for t in range(4):
                path.append(a.lerp(b, t / 4))
        path.append(Vector(ctrl[-1]))
        if s < 0:
            path = [p + Vector((0, 0.004, 0)) for p in path]   # right lapel sits under the left
        rg = []; rw = []
        for i, p in enumerate(path):
            tg = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
            if p.z < 1.62:
                ok, cp, cn, _ = gi.closest_point_on_mesh(p)
                if ok and cn.dot(p - NC) < 0:
                    cn = -cn
                p = cp + cn * 0.005 if ok else p
                nrm = cn if ok else (p - NC).normalized()
            else:
                nrm = Vector((p.x, p.y - 0.005, 0)).normalized()
            u = tg.cross(nrm).normalized()
            if u.dot(NC - p) < 0:
                u = -u
            w = 0.03 if p.z > 1.6 else 0.026
            rg.append([p - u * ERI_EXT, p + u * w]); rw.append([p + u * w, p + u * (w + 0.014)])
        for rings, bmx in ((rg, bmg), (rw, bmw)):
            vs = [[bmx.verts.new(c) for c in r] for r in rings]
            for a, b in zip(vs, vs[1:]):
                bmx.faces.new((a[0], b[0], b[1], a[1]))
    e = make('KN_05_Eri', bmg, 'gi'); solidify(e, 0.006, inner=True, offset=0)
    w_ = make('KN_05_EriW', bmw, 'white'); solidify(w_, 0.004, inner=False, offset=0)
    for o in (e, w_):
        for p in o.data.polygons:
            p.use_smooth = True
        setw(o, transfer)


def place_scar():
    return None   # r1 (2026-12-14): the brief says no scar, so this is disabled
    RIG.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    hit, loc, nor, idx = BASE.ray_cast(Vector((-0.045, -0.4, 1.795)), Vector((0, 1, 0)))
    bm = bmesh.new()
    if hit:
        q = nor.to_track_quat('Z', 'Y').to_matrix()
        rot = q @ Matrix.Rotation(math.radians(-20), 3, 'Z')
        ax = rot @ Vector((0, 1, 0)); sd = rot @ Vector((1, 0, 0))
        rows = []
        for i in range(11):
            t = i / 10 - 0.5; w = 0.002 * (1 - (2 * t) ** 2) + 0.0005
            row = []
            for k in (-1, 0, 1):
                p = loc + ax * (t * 0.068) + sd * (k * w)
                ok, cp, cn, _ = BASE.closest_point_on_mesh(p)
                row.append(bm.verts.new(cp + cn * (0.0003 if k else 0.0001)))
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for k in range(2):
                bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    ob = make('KN_03_Scar', bm, 'scar', smooth=False)
    setw(ob, lambda co: {'Head': 1.0})
    RIG.data.pose_position = 'POSE'


def shots(tag):
    sc = bpy.context.scene
    sc.frame_set(11)
    for cam_, f in (('KN_CamHead', 'front'), ('KN_CamHead34', '34'), ('KN_CamHeadSide', 'side'), ('KN_Cam34', 'body')):
        RIG.data.pose_position = 'POSE' if f == 'body' else 'REST'
        bpy.context.view_layer.update()
        sc.camera = bpy.data.objects[cam_]
        sc.render.filepath = D + r'\renders\%s_%s.png' % (tag, f)
        bpy.ops.render.render(write_still=True)


def run(tag, hair=True, collar=True):
    rebuild(OPS, NECK)
    post()
    place_scar()
    if hair:
        build_hair()
    if collar:
        neck_collar()
        build_eri()
        j = bpy.data.objects.get('KN_04_Juban')
        if j:
            j.hide_render = True; j.hide_viewport = True
    shots(tag)
    bpy.ops.wm.save_mainfile()
