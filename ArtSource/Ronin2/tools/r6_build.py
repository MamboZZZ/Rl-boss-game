# Round 6 (art loop extension, 2026-12-15): three fixes on Ronin2_r6.blend (saved from Ronin2_r5.blend).
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r6_build.py").read(), ns)
# Executes r5_build.py first (which executes r4/r3/r2); later definitions override earlier ones.
# Same conventions: rest-pose WORLD coordinates in metres, the ronin faces +Y, his right hand is on +X, floor z = 0.
# Every value marked (proposed) has no published source; the student decides.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r5_build.py").read())
R6_FILE = r"D:\Unity\Rl boss game\ArtSource\Ronin2\Ronin2_r6.blend"
WORK6 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r6_work"
SCRATCH = WORK6
os.makedirs(WORK6, exist_ok=True)


def save6():
    bpy.ops.wm.save_as_mainfile(filepath=R6_FILE, copy=False)
    return R6_FILE


# ---------------------------------------------------------------- fix 1: brow strands (r5 critic R5-1, R5-2)
# r5: 6 strands of 8-17 mm crossed the band, two passed its lower edge by 5-8 mm onto the brow (a "brow scar" in 05/06),
# and the side locks lay on the temple skin in front of the ears. r6 rule: no strand touches the forehead, brow or any
# skin. Front: 3 broad locks (18-26 mm), rooted 4.5 cm up inside the hair mass, that fall over the band's TOP edge and
# end in its upper half (10-16 mm below the top edge, band 34 mm high), tapering in width AND thickness to a soft
# end (no blunt cut). Side: one lock each side from under the band BEHIND the ear (126-134 deg from the front), falling
# to z 1.715, 5 mm off the hair/skin surface. All (proposed), by eye from ref 3.
FRONT_LOCKS6 = [   # (angle deg from the front, +x = his right; drop below the band top; width; sweep deg)
    (-30, 0.016, 0.026, -14), (-11, 0.011, 0.020, -8), (23, 0.013, 0.022, 12)]
BACK_LOCKS6 = [(126, 134, 1.715), (-126, -134, 1.715)]   # (root angle, end angle, lowest z)
LOCK_OFF_BAND = 0.0055      # off the band mesh (the band is solidified 4 mm outward)


def build_strands6():
    bvh = bvh_of(['KN_03_Hachimaki', 'KN_01_Hair', 'KN_14_Head'])
    bm = bmesh.new(); made = 0; ends = []
    up = lambda p, i: (p - Vector((0, -0.012, p.z))).normalized()
    for deg, drop, w, sw in FRONT_LOCKS6:
        th0 = math.radians(deg)
        zt = band_low(Vector((math.sin(th0), math.cos(th0), 0))) + HB_W
        ctrl = []
        keys = ((0.045, 0.0008), (0.028, 0.0018), (0.012, 0.0035), (0.002, LOCK_OFF_BAND + 0.001),
                (-drop * 0.55, LOCK_OFF_BAND), (-drop, LOCK_OFF_BAND))
        for k, (dz, off) in enumerate(keys):
            p = _surf(bvh, th0 + math.radians(sw) * (k / 5) ** 1.5, zt + dz, off)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 16); n = len(pts)
        ws, ths = [], []
        for i in range(n):
            u = i / (n - 1)
            taper = 1.0 if u < 0.5 else math.cos(0.5 * math.pi * (u - 0.5) / 0.5) ** 0.8   # soft rounded end
            ws.append(w * (0.85 + 0.15 * math.sin(math.pi * min(1, 0.4 + u))) * max(0.12, taper))
            ths.append(0.0032 * (1 - 0.6 * u) * max(0.3, taper))
        lens_tube(bm, pts, ws, ths, up, sides=8, tip=True, root_cap=True)
        ends.append(round(float(pts[-1].z), 4))
        made += 1
    for d0, d1, zlow in BACK_LOCKS6:
        th0 = math.radians(d0)
        zb = band_low(Vector((math.sin(th0), math.cos(th0), 0)))
        ctrl = []
        for k, z in enumerate(np.linspace(zb + 0.012, zlow, 6)):
            th = math.radians(d0 + (d1 - d0) * k / 5)
            p = _surf(bvh, th, float(z), 0.0015 if k == 0 else 0.005)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 14); n = len(pts)
        ws = [0.018 * (1 - 0.75 * (i / (n - 1)) ** 1.3) for i in range(n)]
        ths = [0.003 * (1 - 0.5 * i / (n - 1)) for i in range(n)]
        lens_tube(bm, pts, ws, ths, up, sides=8, tip=True, root_cap=True)
        made += 1
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, made, ends


def add_strands6():
    ob = bpy.data.objects['KN_01_HairClumps']
    me = ob.data
    n0 = me['r5_n0']
    bm = bmesh.new(); bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    extra = [v for v in bm.verts if v.index >= n0]
    if extra:
        bmesh.ops.delete(bm, geom=extra, context='VERTS')
    sb, made, ends = build_strands6()
    inv = RIG.matrix_world.inverted()
    defl = bm.verts.layers.deform.verify()
    gi = ob.vertex_groups['Head'].index
    vmap = {}
    for v in sb.verts:
        nv = bm.verts.new(inv @ v.co); nv[defl][gi] = 1.0; vmap[v] = nv
    for f in sb.faces:
        nf_ = bm.faces.new([vmap[v] for v in f.verts]); nf_.smooth = True; nf_.material_index = 0
    sb.free()
    bm.to_mesh(me); bm.free(); me.update()
    set_rest_keep_wear(ob)
    return {'locks': made, 'front_end_z': ends, 'tris_total': sum(len(p.vertices) - 2 for p in me.polygons)}


def strand_skin_check(min_gap=0.002):
    """every strand vertex (index >= r5_n0): distance to the head skin (rest), and whether any lies below the band's
    lower edge in front of the ears (|angle| < 100 deg)"""
    from mathutils.bvhtree import BVHTree
    ob = bpy.data.objects['KN_01_HairClumps']; mw = RIG.matrix_world
    head = bvh_of(['KN_14_Head'])
    n0 = ob.data['r5_n0']
    dmin = 9.0; below = 0
    for v in ob.data.vertices[n0:]:
        p = mw @ v.co
        hit = head.find_nearest(p)
        dmin = min(dmin, (hit[0] - p).length)
        th = abs(math.degrees(math.atan2(p.x, p.y)))
        if th < 100 and p.z < band_low(p) - 0.0005:
            below += 1
    return {'min_dist_to_skin_mm': round(dmin * 1000, 2), 'front_verts_below_band_low_edge': below}


def with_live(obj_kinds, fn):
    """run fn() with the listed objects on their live procedural bake sources (r4_bake.make_source4), e.g.
    {'KN_01_HairClumps': 'Ronin_Hair'}; the final materials are put back after"""
    bk = {}
    exec(open(TOOLS + r"\r5_bake.py").read(), bk)
    made = {}; old = {}
    try:
        for on, kind in obj_kinds.items():
            ob = bpy.data.objects[on]
            old[on] = [m for m in ob.data.materials]
            if kind not in made:
                made[kind] = bk['make_source4'](kind)
            ob.data.materials[0] = made[kind]
        return fn()
    finally:
        for on, ms in old.items():
            for i, m in enumerate(ms):
                bpy.data.objects[on].data.materials[i] = m
        for c in made.values():
            bpy.data.materials.remove(c)


# fix-1 iteration 2 (r6_work\hair6a_05/06): three 20-26 mm locks still read as separate black slabs stuck on the band
# (a step at their root and sides). The front locks are now a soft fringe that is part of the hair mass: 4 broad
# (38-46 mm), overlapping locks that leave the cap flush (root inside the cap), lap over the band's top edge by
# 5-11 mm and thin to a 0.6 mm edge, so the hair edge over the band is irregular instead of a straight helmet rim.
FRONT_LOCKS6 = [(-36, 0.011, 0.046, -10), (-14, 0.007, 0.040, -5), (8, 0.009, 0.042, 4), (30, 0.005, 0.038, 9)]


def build_strands6():
    bvh = bvh_of(['KN_03_Hachimaki', 'KN_01_Hair', 'KN_14_Head'])
    bm = bmesh.new(); made = 0; ends = []
    up = lambda p, i: (p - Vector((0, -0.012, p.z))).normalized()
    for deg, drop, w, sw in FRONT_LOCKS6:
        th0 = math.radians(deg)
        zt = band_low(Vector((math.sin(th0), math.cos(th0), 0))) + HB_W
        ctrl = []
        keys = ((0.040, -0.0005), (0.022, 0.0008), (0.008, 0.0028), (0.0, LOCK_OFF_BAND),
                (-drop * 0.5, LOCK_OFF_BAND - 0.0005), (-drop, LOCK_OFF_BAND - 0.001))
        for k, (dz, off) in enumerate(keys):
            p = _surf(bvh, th0 + math.radians(sw) * (k / 5) ** 1.5, zt + dz, off)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 16); n = len(pts)
        ws, ths = [], []
        for i in range(n):
            u = i / (n - 1)
            taper = 1.0 if u < 0.55 else math.cos(0.5 * math.pi * (u - 0.55) / 0.45) ** 0.7
            ws.append(w * max(0.18, taper))
            ths.append(max(0.0006, 0.0034 * (1 - u) ** 1.2))
        lens_tube(bm, pts, ws, ths, up, sides=8, tip=True, root_cap=True)
        ends.append(round(float(pts[-1].z), 4))
        made += 1
    for d0, d1, zlow in BACK_LOCKS6:
        th0 = math.radians(d0)
        zb = band_low(Vector((math.sin(th0), math.cos(th0), 0)))
        ctrl = []
        for k, z in enumerate(np.linspace(zb + 0.012, zlow, 6)):
            th = math.radians(d0 + (d1 - d0) * k / 5)
            p = _surf(bvh, th, float(z), 0.0015 if k == 0 else 0.005)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 14); n = len(pts)
        ws = [0.018 * (1 - 0.75 * (i / (n - 1)) ** 1.3) for i in range(n)]
        ths = [0.003 * (1 - 0.5 * i / (n - 1)) for i in range(n)]
        lens_tube(bm, pts, ws, ths, up, sides=8, tip=True, root_cap=True)
        made += 1
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, made, ends


# fix-1 iteration 3 (hair6b_05/06): broad round-ended flaps 3.4 mm thick read as shingles on the band (dark undersides,
# chopped ends). Now 3 locks, 28-34 mm wide, at most 1.6 mm thick, lying 0.3 mm above the band's solidified surface
# (4 mm), lapping 6-9 mm over the top edge, and ending in a soft wedge (width to 0 over the last 60 %), like the tips
# of combed hair falling over the band in ref 3.
FRONT_LOCKS6 = [(-30, 0.009, 0.034, -9), (-8, 0.006, 0.028, -4), (21, 0.008, 0.030, 7)]
LOCK_OFF_BAND = 0.0043


def _front_lock_profile(n, w):
    ws, ths = [], []
    for i in range(n):
        u = i / (n - 1)
        taper = 1.0 if u < 0.4 else (1 - (u - 0.4) / 0.6) ** 1.3
        ws.append(w * max(0.0, taper))
        ths.append(max(0.0005, 0.0016 * (1 - u) ** 0.8))
    return ws, ths


def build_strands6():
    bvh = bvh_of(['KN_03_Hachimaki', 'KN_01_Hair', 'KN_14_Head'])
    bm = bmesh.new(); made = 0; ends = []
    up = lambda p, i: (p - Vector((0, -0.012, p.z))).normalized()
    for deg, drop, w, sw in FRONT_LOCKS6:
        th0 = math.radians(deg)
        zt = band_low(Vector((math.sin(th0), math.cos(th0), 0))) + HB_W
        ctrl = []
        keys = ((0.040, -0.0008), (0.022, 0.0004), (0.008, 0.0022), (0.0, LOCK_OFF_BAND),
                (-drop * 0.5, LOCK_OFF_BAND), (-drop, LOCK_OFF_BAND))
        for k, (dz, off) in enumerate(keys):
            p = _surf(bvh, th0 + math.radians(sw) * (k / 5) ** 1.5, zt + dz, off)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 16); n = len(pts)
        ws, ths = _front_lock_profile(n, w)
        ws[-1] = 0.0
        lens_tube(bm, pts, ws, ths, up, sides=8, tip=True, root_cap=True)
        ends.append(round(float(pts[-1].z), 4))
        made += 1
    for d0, d1, zlow in BACK_LOCKS6:
        th0 = math.radians(d0)
        zb = band_low(Vector((math.sin(th0), math.cos(th0), 0)))
        ctrl = []
        for k, z in enumerate(np.linspace(zb + 0.012, zlow, 6)):
            th = math.radians(d0 + (d1 - d0) * k / 5)
            p = _surf(bvh, th, float(z), 0.0015 if k == 0 else 0.005)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 14); n = len(pts)
        ws = [0.018 * (1 - 0.75 * (i / (n - 1)) ** 1.3) for i in range(n)]
        ths = [0.003 * (1 - 0.5 * i / (n - 1)) for i in range(n)]
        lens_tube(bm, pts, ws, ths, up, sides=8, tip=True, root_cap=True)
        made += 1
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, made, ends


# fix-1 decision (hair6c_05/06): even thin 28-34 mm wedges lying 0.3 mm above the band read as paper tabs from the
# 05/06 cameras, which look down on the band (idle head pitch 25 deg), because their root edge on the cap and their
# outline on the white band are both visible. The front locks are removed (the brief allows "or remove them"); the hair
# mass ends at the band's top edge. Kept: one lock each side from under the band, behind the ear.
FRONT_LOCKS6 = []


# ---------------------------------------------------------------- fix 2: hakama hips and crotch (critic N7, ref 4)
# r5 moved the REST outline in (up to 4.2 cm at z 0.80), but in the posed views the outer hip still ballooned: the
# leg rows z 0.49-0.74 carry 0.58-0.76 thigh weight, and in the idle-based stances the thighs are abducted (knees
# 0.16-0.17 m outside the ankles), so the upper outer panel swings out with the thigh, and the inner walls follow the
# thighs apart from the crotch in a round arch.
# r6 corrective (no new bones, same groups): the leg weights are blended towards a LINEAR-IN-HEIGHT ramp from the
# waist to the hem of the same column: w_lin = lerp(pelvis 1.0 at Z_TOP, the column's own hem weights at the hem row,
# t). With linear weights each vertical line of the hakama becomes (nearly) a straight line from the posed waist to
# the posed hem, as cloth falls in ref 4: the outer side cannot bow out past the waist-to-hem line, and the inner
# edges run as straight diagonals from the crotch apex to the inner hem (an inverted V). The hem rows keep their r5
# weights, so the hem still follows the feet. HK6_K is the blend (0 = r5, 1 = fully linear) (proposed).
HK6_ZTOP = 0.92
HK6_ZHEM = 0.075
HK6_K = 1.0
HK_N_OLD = 1634


def review_ns():
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    return g


def _weights(ob, i, names):
    return {names[g.group]: g.weight for g in ob.data.vertices[i].groups if g.weight > 0}


def hakama_reweight6(k=None, ztop=None):
    """blend the leg (590-1633) and lower top-ring (z < ztop) weights towards the linear ramp; returns stats.
    Works from the r5 weights stored on first call in the mesh attribute-free dict HK6_W5 (in the object as a
    custom property), so it can be re-run with other k."""
    import json
    k = HK6_K if k is None else k
    ztop = HK6_ZTOP if ztop is None else ztop
    ob = bpy.data.objects['KN_10_Hakama']; me = ob.data
    names = {g.index: g.name for g in ob.vertex_groups}
    gid = {g.name: g.index for g in ob.vertex_groups}
    if 'hk6_w5' not in ob:
        ob['hk6_w5'] = json.dumps([_weights(ob, i, names) for i in range(HK_N_OLD)])
    W5 = json.loads(ob['hk6_w5'])
    P = head_world_co(ob)[:HK_N_OLD]
    # hem reference per leg: the z = 0.075 row (35 verts) + trim rows below; angle about the leg tube centre
    changed = 0
    for side, rng, sg in (('r', range(590, 1112), 1), ('l', range(1112, 1634), -1)):
        idx = np.array(list(rng))
        hem = idx[(P[idx, 2] <= HK6_ZHEM + 0.001)]
        cx = sg * HK_LEG_C
        ang = lambda q: np.arctan2(q[..., 1] + 0.0, q[..., 0] - cx)
        a_hem = ang(P[hem])
        for i in idx:
            z = P[i, 2]
            if z <= HK6_ZHEM + 0.001:
                continue
            a = ang(P[i])
            j = hem[np.argmin(np.abs(np.angle(np.exp(1j * (a_hem - a)))))]
            t = min(1.0, max(0.0, (ztop - z) / (ztop - HK6_ZHEM)))
            wh = W5[j]
            lin = {n: t * wh.get(n, 0.0) for n in wh}
            lin['pelvis'] = lin.get('pelvis', 0.0) + (1 - t)
            w5 = W5[i]
            new = {n: (1 - k) * w5.get(n, 0.0) + k * lin.get(n, 0.0) for n in set(w5) | set(lin)}
            tot = sum(new.values())
            for n in gid:
                ob.vertex_groups[n].remove([int(i)])
            for n, w in new.items():
                if w / tot > 1e-4:
                    ob.vertex_groups[n].add([int(i)], w / tot, 'REPLACE')
            changed += 1
    # top-part rows below ztop (z 0.80, 0.86): same ramp, hem weights from the nearest leg's hem by x side
    idx = np.array(range(0, 590))
    for i in idx:
        z = P[i, 2]
        if z >= ztop:
            continue
        sg = 1 if P[i, 0] >= 0 else -1
        leg = np.array(list(range(590, 1112) if sg > 0 else range(1112, 1634)))
        hem = leg[(P[leg, 2] <= HK6_ZHEM + 0.001)]
        cx = sg * HK_LEG_C
        a = math.atan2(P[i, 1], P[i, 0] - cx)
        a_hem = np.arctan2(P[hem, 1], P[hem, 0] - cx)
        j = hem[np.argmin(np.abs(np.angle(np.exp(1j * (a_hem - a)))))]
        t = min(1.0, max(0.0, (ztop - z) / (ztop - HK6_ZHEM)))
        wh = W5[j]
        lin = {n: t * wh.get(n, 0.0) for n in wh}
        lin['pelvis'] = lin.get('pelvis', 0.0) + (1 - t)
        if abs(P[i, 0]) < 0.004:                     # centre-line verts: keep symmetric (both thighs)
            lin = {'pelvis': 1 - t * 0.5, 'thigh_r': t * 0.25, 'thigh_l': t * 0.25}
        w5 = W5[i]
        new = {n: (1 - k) * w5.get(n, 0.0) + k * lin.get(n, 0.0) for n in set(w5) | set(lin)}
        tot = sum(new.values())
        for n in gid:
            ob.vertex_groups[n].remove([int(i)])
        for n, w in new.items():
            if w / tot > 1e-4:
                ob.vertex_groups[n].add([int(i)], w / tot, 'REPLACE')
        changed += 1
    me.update()
    return {'changed': changed, 'k': k, 'ztop': ztop}


def hk_measure(pose_keys=('idle', 'n2_hit', 'heavy_windup', 'heavy_hit', 'block', 'stagger', 'stepL'), extra=()):
    """posed hakama in the pelvis frame (rest-aligned): per leg, outer half-width at rest rows (waist 0.97, 0.86,
    0.74, 0.66, 0.575, 0.49, 0.31, hem 0.075) and the outer BULGE at 0.74/0.66 = distance past the straight
    waist(0.97)->hem line; inner edge: deviation of the inner wall from the straight crotch(0.80)->inner hem line"""
    g = review_ns()
    ob = bpy.data.objects['KN_10_Hakama']
    sol = ob.modifiers.get('Solidify'); sv = sol.show_viewport; sol.show_viewport = False
    rest = head_world_co(ob)[:HK_N_OLD]
    pt = g['pose_table']()
    out = {}
    ad = RIG.animation_data
    saved = (ad.action if ad else None)
    try:
        poses = [(k, pt[k]) for k in pose_keys] + list(extra)
        for key, spec in poses:
            g['set_pose'](*spec)
            dg = bpy.context.evaluated_depsgraph_get()
            ev = ob.evaluated_get(dg); m = ev.to_mesh()
            Q = np.array([(ob.matrix_world @ v.co)[:] for v in m.vertices[:HK_N_OLD]])
            ev.to_mesh_clear()
            pb = RIG.pose.bones['pelvis']
            M = (RIG.matrix_world @ pb.matrix) @ (RIG.matrix_world @ pb.bone.matrix_local).inverted()
            Mi = np.array(M.inverted())
            Ql = Q @ Mi[:3, :3].T + Mi[:3, 3]
            res = {}
            for side, rng, sg in (('R', range(590, 1112), 1), ('L', range(1112, 1634), -1)):
                idx = np.array(list(rng))
                ow = {}
                for z in (0.97, 0.86, 0.80, 0.74, 0.66, 0.575, 0.49, 0.31, 0.075):
                    if z >= 0.8:
                        row = np.array([i for i in range(590) if abs(rest[i, 2] - z) < 0.002 and sg * rest[i, 0] > 0.10])
                    else:
                        row = idx[np.abs(rest[idx, 2] - z) < 0.002]
                    j = row[np.argmax(sg * Ql[row, 0])]
                    ow[z] = (sg * Ql[j, 0], Ql[j, 2])
                (x0, z0), (x1, z1) = ow[0.97], ow[0.075]
                bulge = {}
                for z in (0.80, 0.74, 0.66):
                    x, zz = ow[z]
                    bulge[z] = round((x - (x0 + (x1 - x0) * (zz - z0) / (z1 - z0))) * 100, 1)
                inner = {}
                for z in (0.74, 0.66, 0.575, 0.49, 0.31, 0.075):
                    row = idx[np.abs(rest[idx, 2] - z) < 0.002]
                    j = row[np.argmin(sg * Ql[row, 0])]
                    inner[z] = (sg * Ql[j, 0], Ql[j, 2])
                # straight line apex (x 0, z 0.80 rest -> posed ~) to inner hem
                (xa, za), (xh, zh) = (0.0, 0.80), inner[0.075]
                dev = max(abs(inner[z][0] - (xa + (xh - xa) * (inner[z][1] - za) / (zh - za))) for z in (0.66, 0.49, 0.31))
                res[side] = {'outer_cm': {str(z): round(v[0] * 100, 1) for z, v in ow.items()},
                             'bulge_cm': {str(z): v for z, v in bulge.items()},
                             'inner_cm': {str(z): round(v[0] * 100, 1) for z, v in inner.items()},
                             'inner_dev_cm': round(dev * 100, 1)}
            out[key] = res
    finally:
        sol.show_viewport = sv
        rest_pose()
    return out


def rest_pose():
    """the saved file's state: no action, every bone at rest"""
    from mathutils import Matrix
    ad = RIG.animation_data
    if ad:
        ad.action = None
    for pb in RIG.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.scene.frame_set(1)
    bpy.context.view_layer.update()


FEET_POSES6 = [('StepL_f5', ('Katana_StepL', 5, 'Katana_Hold', 1)), ('StepL_f10', ('Katana_StepL', 10, 'Katana_Hold', 1)),
               ('StepR_f5', ('Katana_StepR', 5, 'Katana_Hold', 1)), ('StepR_f10', ('Katana_StepR', 10, 'Katana_Hold', 1)),
               ('StepF_f4', ('Katana_StepF', 4, 'Katana_Hold', 1)), ('StepF_f8', ('Katana_StepF', 8, 'Katana_Hold', 1)),
               ('StepB_f4', ('Katana_StepB', 4, 'Katana_Hold', 1)), ('StepB_f8', ('Katana_StepB', 8, 'Katana_Hold', 1)),
               ('Walk_f6', ('Walking', 6, 'Katana_Hold', 1)), ('Walk_f18', ('Walking', 18, 'Katana_Hold', 1)),
               ('Run_f5', ('Run_swordRight', 5, 'Katana_Hold', 1)), ('Run_f13', ('Run_swordRight', 13, 'Katana_Hold', 1)),
               ('Idle', ('Idle_swordRight', 1, 'Katana_Hold', 1))]


def feet_check6(poses=None):
    """per pose: tabi/waraji vertices more than 1 cm above the lowest posed hem point of their own leg that lie
    OUTSIDE the posed hakama (nearest-surface normal test, solidify off). 0 = no foot comes through the cloth."""
    from mathutils.bvhtree import BVHTree
    g = review_ns()
    poses = poses or FEET_POSES6
    hk = bpy.data.objects['KN_10_Hakama']
    sol = hk.modifiers.get('Solidify'); sv = sol.show_viewport; sol.show_viewport = False
    feet = ['KN_12_TabiR', 'KN_12_TabiL', 'KN_12_WarajiR', 'KN_12_WarajiL']
    out = {}
    try:
        for name, spec in poses:
            g['set_pose'](*spec)
            dg = bpy.context.evaluated_depsgraph_get()
            ev = hk.evaluated_get(dg); m = ev.to_mesh()
            V = [hk.matrix_world @ v.co for v in m.vertices]
            F = [list(p.vertices) for p in m.polygons]
            ev.to_mesh_clear()
            bvh = BVHTree.FromPolygons(V, F)
            hem_z = {'R': min(V[i].z for i in range(590, 1112)), 'L': min(V[i].z for i in range(1112, 1634))}
            bad = 0; tot = 0
            for fn in feet:
                fo = bpy.data.objects[fn]
                e = fo.evaluated_get(dg); fm = e.to_mesh()
                side = 'R' if fn.endswith('R') else 'L'
                for v in fm.vertices:
                    p = fo.matrix_world @ v.co
                    if p.z < hem_z[side] + 0.01:
                        continue
                    tot += 1
                    loc, nrm, idx, d = bvh.find_nearest(p)
                    if loc is not None and (p - loc).dot(nrm) > 0.003:
                        bad += 1
                e.to_mesh_clear()
            out[name] = (bad, tot)
    finally:
        sol.show_viewport = sv
        rest_pose()
    return out


def _inside_rays(bvh, p, n=8, need=7, dist=0.6):
    hits = 0
    for k in range(n):
        a = 2 * math.pi * k / n
        d = Vector((math.cos(a), math.sin(a), 0.0))
        if bvh.ray_cast(p, d, dist)[0] is not None:
            hits += 1
    return hits >= need


FEET_ZMIN6 = 0.12   # ankle height and above (the toes may show at the hem, as in ref 4)


def feet_check6(poses=None):
    """per pose: tabi/waraji vertices above FEET_ZMIN6 (was: at least 1 cm above the lowest posed hem point of their leg that are NOT
    enclosed by the posed hakama (fewer than 7 of 8 horizontal rays hit the cloth within 0.6 m), solidify off.
    Returns (outside, counted)."""
    from mathutils.bvhtree import BVHTree
    g = review_ns()
    poses = poses or FEET_POSES6
    hk = bpy.data.objects['KN_10_Hakama']
    sol = hk.modifiers.get('Solidify'); sv = sol.show_viewport; sol.show_viewport = False
    feet = ['KN_12_TabiR', 'KN_12_TabiL', 'KN_12_WarajiR', 'KN_12_WarajiL']
    out = {}
    try:
        for name, spec in poses:
            g['set_pose'](*spec)
            dg = bpy.context.evaluated_depsgraph_get()
            ev = hk.evaluated_get(dg); m = ev.to_mesh()
            V = [hk.matrix_world @ v.co for v in m.vertices]
            F = [list(p.vertices) for p in m.polygons]
            ev.to_mesh_clear()
            bvh = BVHTree.FromPolygons(V, F)
            hem_z = {'R': min(V[i].z for i in range(590, 1112)), 'L': min(V[i].z for i in range(1112, 1634))}
            bad = 0; tot = 0
            for fn in feet:
                fo = bpy.data.objects[fn]
                e = fo.evaluated_get(dg); fm = e.to_mesh()
                side = 'R' if fn.endswith('R') else 'L'
                for v in list(fm.vertices)[::3]:
                    p = fo.matrix_world @ v.co
                    if p.z < FEET_ZMIN6:
                        continue
                    tot += 1
                    if not _inside_rays(bvh, p):
                        bad += 1
                e.to_mesh_clear()
            out[name] = (bad, tot)
    finally:
        sol.show_viewport = sv
        rest_pose()
    return out


# ---------------------------------------------------------------- fix 3: face shape to ref 3 (r2-4, N9)
# Ref 3 (front view, right half of the image, measured in source pixels on review\r6_work\ref3_front_grid.png):
# brow line 95, pupils 158 (IPD 228 px), ear top 118, nose base 330, ear lobe 320, mouth 405, chin 550; face width at
# the cheekbones about 490 px, at the jaw angle about 400 px (ratio 0.82). Expressed as fractions of eye-to-chin (392):
REF3 = dict(brow=-0.161, ear_top=-0.102, lobe=0.413, nose_base=0.439, mouth=0.630, chin=1.0, ipd=0.582,
            cheek_w=1.25, jaw_w=1.02)


def face_metrics(P=None):
    """measured on the rest mesh (world m): midline profile points, nose length, jaw/cheek widths, ear span; and the
    same landmarks as fractions of eye-to-chin (eye line z 1.787) for comparison with REF3"""
    P = head_world_co() if P is None else P
    EYE_Z = 1.787
    mid = P[np.abs(P[:, 0]) < 0.0035]
    front = mid[mid[:, 1] > 0.03]
    o = {}
    nz = front[(front[:, 2] > 1.770) & (front[:, 2] < 1.800)]
    nas = nz[np.argmin(nz[:, 1])]; o['nasion'] = nas.round(4).tolist()
    tz = front[(front[:, 2] > 1.725) & (front[:, 2] < 1.780)]
    tip = tz[np.argmax(tz[:, 1])]; o['nose_tip'] = tip.round(4).tolist()
    o['nose_len_mm'] = round(float(np.linalg.norm(tip - nas)) * 1000, 1)
    sz = front[(front[:, 2] > 1.70) & (front[:, 2] < tip[2])]
    sub = sz[np.argmin(sz[:, 1] + 0.0 * sz[:, 2])] if len(sz) else None
    # subnasale: deepest midline point between the tip and the upper lip
    lz = front[(front[:, 2] > MOUTH_Z + 0.004) & (front[:, 2] < tip[2] - 0.002)]
    sub = lz[np.argmin(lz[:, 1])]; o['subnasale'] = sub.round(4).tolist()
    cz = mid[(mid[:, 1] > 0.02) & (mid[:, 2] < 1.70) & (mid[:, 2] > 1.60)]
    chin = cz[np.argmin(cz[:, 2])]
    # menton: lowest midline point still in front of the neck (y > 0.035)
    cz2 = cz[cz[:, 1] > 0.055]; men = cz2[np.argmin(cz2[:, 2])]; o['menton'] = men.round(4).tolist()
    def hw(z, y0=-0.03, y1=0.06):
        s = P[(np.abs(P[:, 2] - z) < 0.004) & (P[:, 1] > y0) & (P[:, 1] < y1)
              & ~((np.abs(P[:, 0]) > 0.072) & (P[:, 1] < 0.008) & (P[:, 2] > 1.705))]     # ears out
        return round(float(np.abs(s[:, 0]).max()), 4)
    o['half_width'] = {str(z): hw(z) for z in (1.76, 1.74, 1.72, 1.70, 1.69, 1.68)}
    ear = P[np.abs(P[:, 0]) > 0.0835]
    ear = ear[(ear[:, 2] > 1.66) & (ear[:, 2] < 1.84)]
    o['ear_z'] = [round(float(ear[:, 2].min()), 4), round(float(ear[:, 2].max()), 4)] if len(ear) else None
    L = EYE_Z - men[2]
    o['eye_to_chin_mm'] = round(L * 1000, 1)
    f = lambda z: round((EYE_Z - z) / L, 3)
    o['frac'] = {'brow': f(1.8065), 'nose_base': f(sub[2]), 'mouth': f(MOUTH_Z), 'ipd': round(0.063 / L, 3)}
    if o['ear_z']:
        o['frac']['ear_top'] = f(o['ear_z'][1]); o['frac']['lobe'] = f(o['ear_z'][0])
    o['frac']['cheek_w'] = round(2 * max(hw(1.76), hw(1.75)) / L, 3)
    o['frac']['jaw_w'] = round(2 * hw(1.70) / L, 3)
    return o


REF3_SRC = r"D:\Code\senior_project\docs\art-review\refs\ai\game ref 3.jpeg"
REF3_CROP = (1680, 2365, 443, 1048)      # x0, x1, y0 (from top), y1: the front face (ref3_front_grid.png)
REF3_PX = dict(brow=95, eye=158, ear_top=118, lobe=320, nose_base=330, mouth=405, chin=550, mid_x=336, ipd=228)
ORTHO_CAM = dict(cam=(0.0, 3.0, 1.745), target=(0.0, 0.0, 1.745), lens=270)
ORTHO_CAM_34 = dict(cam=(2.121, 2.121, 1.745), target=(0.0, 0.0, 1.745), lens=270)
ORTHO_CAM_SIDE = dict(cam=(3.0, 0.0, 1.745), target=(0.0, 0.0, 1.745), lens=270)


def _img_arr(path):
    im = bpy.data.images.load(path, check_existing=False)
    a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], im.channels)[..., :3]
    bpy.data.images.remove(im)
    return a[::-1]          # row 0 = top


def _save_arr(a, path):
    a = np.ascontiguousarray(a[::-1], dtype=np.float32)
    rgba = np.concatenate([np.clip(a, 0, 1), np.ones(a.shape[:2] + (1,), np.float32)], 2).astype(np.float32)
    out = bpy.data.images.new('_sv', a.shape[1], a.shape[0])
    out.pixels.foreach_set(rgba.ravel()); out.filepath_raw = path; out.file_format = 'PNG'; out.save()
    bpy.data.images.remove(out)
    return path


def _resize(a, h, w):
    yi = (np.arange(h) * a.shape[0] / h).astype(int); xi = (np.arange(w) * a.shape[1] / w).astype(int)
    return a[yi][:, xi]


def ref_compare(render_path, out_path, res=600):
    """the A-pose front render (ORTHO_CAM, res px) beside ref 3's front face scaled to the same inter-pupil distance
    and eye line; ref landmark lines (brow, ear top, lobe, nose base, mouth, chin) drawn across both"""
    ref = _img_arr(REF3_SRC)
    x0, x1, y0, y1 = REF3_CROP
    ref = ref[y0:y1, x0:x1]
    D = 3.0 - 0.075
    ppm = res * ORTHO_CAM['lens'] / (36.0 * D)
    ipd_px = 0.063 * ppm
    s = ipd_px / REF3_PX['ipd']
    r2 = _resize(ref, int(ref.shape[0] * s), int(ref.shape[1] * s))
    ren = _img_arr(render_path)
    H, W = ren.shape[:2]
    eye_y = H / 2 - (1.787 - ORTHO_CAM['target'][2]) * ppm
    canvas = np.full((H, 2 * W, 3), 0.25, np.float32)
    canvas[:, :W] = ren
    oy = int(eye_y - REF3_PX['eye'] * s); ox = int(W + W / 2 - REF3_PX['mid_x'] * s)
    ys0, xs0 = max(0, oy), max(W, ox)
    ys1, xs1 = min(H, oy + r2.shape[0]), min(2 * W, ox + r2.shape[1])
    canvas[ys0:ys1, xs0:xs1] = r2[ys0 - oy:ys1 - oy, xs0 - ox:xs1 - ox]
    cols = dict(brow=(1, 1, 0), ear_top=(0, 1, 1), lobe=(0, 0.6, 1), nose_base=(1, 0.3, 0.3), mouth=(1, 0.5, 0),
                chin=(0.3, 1, 0.3), eye=(1, 1, 1))
    for k, c in cols.items():
        y = int(round(oy + REF3_PX[k] * s))
        if 0 <= y < H:
            canvas[y, ::2] = c
    return _save_arr(canvas, out_path), {'ppm': round(ppm, 1), 'ref_scale': round(s, 4)}


def ortho_preview(path, cams=(ORTHO_CAM,), clay=True, res=600):
    vl = bpy.context.view_layer
    old = vl.material_override
    if clay:
        m = bpy.data.materials.get('_clay') or bpy.data.materials.new('_clay')
        m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        b.inputs['Base Color'].default_value = (0.45, 0.33, 0.27, 1); b.inputs['Roughness'].default_value = 0.6
        vl.material_override = m
    try:
        return grid(path, ['apose'], list(cams), res=res)
    finally:
        vl.material_override = old


# Measured on r5 against REF3 (review\r6_work\r5_vs_ref3_front.png: ref 3 scaled to the same inter-pupil distance and
# eye line; face_metrics_r5.json), rest pose, z in m:
#   nose base: r5 1.733, ref 1.740 (r5 7 mm low; eye line to nose base 5.4 cm vs ref 4.8 cm, i.e. 13 % long)
#   mouth:     r5 1.711, ref 1.719 (8 mm low);   chin (menton): r5 1.667, ref 1.679 (12 mm low)
#   ear:       r5 1.730-1.768, ref 1.742-1.798 (top 3.0 cm LOWER than ref, lobe 1.2 cm lower) -> not lowered (see notes)
#   width at the cheekbones (z 1.76): r5 15.4 cm, ref 13.5 cm; at the jaw angle (z 1.70): r5 15.7 cm, ref about 11 cm
# r6 shape (proposed, from these measurements and the round-5 critic list):
#   * nose: bridge root (nasion, z 1.789) to tip 31.4 -> about 26.5 mm (-15 %), tip 7 mm higher and 3 mm more
#     forward (a defined, lifted tip instead of a long soft bump), alae and nostrils 8 mm higher (nose base -> ref 1.740)
#   * mouth 7 mm higher (MOUTH_Z 1.711 -> 1.718), fuller lower lip (half-depth 11.5 -> 13 mm, half-height 9.2 ->
#     10.5 mm), upper lip a little fuller
#   * chin 8 mm higher and squarer (half-width 39 -> 43 mm, flatter front); jaw underside raised with it
#   * jaw angle: width kept (NOT +10 %: r5 is already 15.7 cm at the angle, wider than its cheekbones, against ref 3's
#     ~0.82 jaw/cheek ratio); the corner is made squarer (a smaller, lower angle mass, mandible line straighter to the
#     chin), and the lower-cheek pass keeps the cheek-to-jaw turn round
MOUTH_Z = 1.718
HEAD_SHAPE.update(
    nose_a=(0.0, 0.095, 1.789), nose_b=(0.0, 0.1045, 1.7705), nose_r=(0.0058, 0.0084),
    nose_tip=((0.0, 0.1030, 1.7655), 0.0106), ala=((0.0146, 0.0930, 1.7615), 0.0088),
    lip_u=((0.0, 0.0945, MOUTH_Z + 0.0058), (0.0225, 0.0100, 0.0070)),
    lip_l=((0.0, 0.0925, MOUTH_Z - 0.0082), (0.0220, 0.0130, 0.0105)),
    mouth=((0.0, 0.1060, MOUTH_Z), (0.024, 0.0045, 0.0013)),
    chin=((0.0, 0.0745, 1.6885), (0.043, 0.0185, 0.019)),
    jaw=((0.0, 0.02, 1.721), (0.067, 0.064, 0.039)),
    jaw_angle=((0.065, -0.008, 1.697), (0.0115, 0.015, 0.012)),
    mandible=((0.065, -0.004, 1.696), (0.034, 0.064, 1.681), 0.0115),
)
NOSE_BASE = 1.752
NOSTRIL_Z = NOSE_BASE + 0.0015


def set_head_world(P):
    ob = bpy.data.objects['KN_14_Head']
    inv = RIG.matrix_world.inverted()
    for v, p in zip(ob.data.vertices, P):
        v.co = inv @ Vector(p)
    ob.data.update()


def wb_preview(path, cams=(ORTHO_CAM, ORTHO_CAM_34, ORTHO_CAM_SIDE), res=500, verts=None):
    """Workbench studio-light form preview (single skin colour, cavity), A-pose; verts = head world coords to show
    instead of the current head (put back after)"""
    S_ = bpy.context.scene; sh = S_.display.shading
    saved = (sh.light, sh.color_type, tuple(sh.single_color), sh.show_cavity, sh.studio_light)
    cur = head_world_co() if verts is not None else None
    try:
        sh.light = 'STUDIO'; sh.color_type = 'SINGLE'; sh.single_color = (0.62, 0.48, 0.40); sh.show_cavity = True
        if verts is not None:
            set_head_world(verts)
        return grid(path, ['apose'], [dict(c, engine='WB') for c in cams], res=res)
    finally:
        sh.light, sh.color_type, sh.single_color, sh.show_cavity, sh.studio_light = saved
        if cur is not None:
            set_head_world(cur)


# face iteration 2 (wb_r5_r6a.png): raising the jaw ellipsoid and the chin in the SDF lost the jaw underside (the face
# ran straight into the neck) and the horizontal neck rays made vertical creases under the chin. The jaw, jaw angle,
# mandible and chin go back to the r5 values; the lower face is shortened AFTER the ray sampling instead: front
# vertices (y > 0.03, fading to none at y -0.01) at z 1.64-1.712 move up by up to CHIN_LIFT (full below z 1.682,
# fading to 0 at 1.712 and to 0 again at the neck, z 1.62), so the chin and the jaw underside move up as one piece.
HEAD_SHAPE.update(
    jaw=((0.0, 0.02, 1.714), (0.067, 0.064, 0.041)),
    jaw_angle=((0.064, -0.010, 1.701), (0.011, 0.017, 0.017)),
    mandible=((0.064, -0.002, 1.698), (0.031, 0.066, 1.672), 0.012),
    chin=((0.0, 0.074, 1.680), (0.039, 0.019, 0.021)),
)
CHIN_LIFT = 0.008
_build_head_mesh2_r5 = build_head_mesh2


def _chin_lift(v):
    z, y = v.co.z, v.co.y
    if z > 1.712 or z < 1.62:
        return 0.0
    up = smooth01((1.712 - z) / 0.030)
    low = smooth01((z - 1.62) / 0.030)
    wy = smooth01((y + 0.01) / 0.04)
    return CHIN_LIFT * up * low * wy


def build_head_mesh2(n_lon=64):
    bm = _build_head_mesh2_r5(n_lon)
    for v in bm.verts:
        d = _chin_lift(v)
        if d:
            v.co.z += d
    return bm


# face iteration 3: squarer jaw corner. After the chin lift, vertices at the jaw angle (gonion, about x 0.07, y -0.004,
# z 1.697) are pushed outward by up to JAW_CORNER (gaussian, sigma 8 mm in z and 15 mm in y), so the side of the jaw
# turns into its underside at a defined corner instead of a round blob. Width at the angle +3 mm a side (about +4 %),
# not +10 %: see the measurement above (proposed).
JAW_CORNER = 0.003
_build_head_mesh2_r6a = build_head_mesh2


def build_head_mesh2(n_lon=64):
    bm = _build_head_mesh2_r6a(n_lon)
    for v in bm.verts:
        ax = abs(v.co.x)
        if ax < 0.045:
            continue
        g = math.exp(-((v.co.z - 1.697) / 0.008) ** 2 - ((v.co.y + 0.004) / 0.015) ** 2) * smooth01((ax - 0.05) / 0.015)
        v.co.x += math.copysign(JAW_CORNER * g, v.co.x)
    return bm


# face iteration 4 (f6c_05_06_vs_r5.png): iterations 1-3 were measurable but did not read in 05/06 (the critic's
# "unchanged"): from the 05/06 cameras, which look down on a head pitched 25 deg, the round lower-cheek mass hides the
# jaw, the neck blends into the jaw underside, and a nose that stands only 1 cm off the face shows no tip shadow.
# Changes towards ref 3 (proposed):
#   * nose tip and lower bridge 4 mm further forward (tip stands about 1.6 cm off the upper lip instead of 1.0), so it
#     casts a tip shadow at the new, higher nose base
#   * chin 4 mm further forward and 2 mm wider a side (the strong chin of ref 3)
#   * jaw line: the neck joins the head with a tighter blend (k 0.022 -> 0.010) so the jaw underside reads as a line
#     from the ear lobe to the chin (ref 3, left view)
#   * cheek plane: a soft hollow (up to 3 mm, gaussian sigma 12 mm) under the cheekbone, in front of the jaw angle, so
#     the cheekbone and the jaw corner read and the lower cheek is no longer one round mass
HEAD_SHAPE.update(
    nose_b=(0.0, 0.1085, 1.7705), nose_r=(0.0058, 0.0084),
    nose_tip=((0.0, 0.1070, 1.7655), 0.0108), ala=((0.0148, 0.0955, 1.7615), 0.0090),
    chin=((0.0, 0.078, 1.680), (0.041, 0.019, 0.021)),
)
NECK_K6 = 0.010
CHEEK_HOLLOW = 0.003


def head_sdf2(p):
    d = head_sdf(p)
    a, b, r = NECK_CAP
    return _smin(d, _cap(p, a, b, r), NECK_K6)


_build_head_mesh2_r6c = build_head_mesh2


def build_head_mesh2(n_lon=64):
    bm = _build_head_mesh2_r6c(n_lon)
    for v in bm.verts:
        ax = abs(v.co.x)
        if ax < 0.035 or v.co.y < -0.01:
            continue
        g = math.exp(-((ax - 0.060) / 0.012) ** 2 - ((v.co.y - 0.040) / 0.016) ** 2 - ((v.co.z - 1.726) / 0.012) ** 2)
        if g > 1e-3:
            n = Vector((v.co.x, v.co.y - 0.0, 0.0)).normalized()
            v.co -= n * (CHEEK_HOLLOW * g)
    return bm


# face iteration 5: the critics' "narrow chin" (r2-r4, judged in 05/06) -> chin pad 10 % wider (half-width 41 -> 45 mm)
# and flatter in front (half-depth 19 -> 17 mm), so the lower face ends in a broad, square chin as in ref 3 (proposed).
HEAD_SHAPE.update(chin=((0.0, 0.077, 1.680), (0.045, 0.017, 0.021)))


def ear_in_review(cam_keys=('face_front', 'face_34'), res=768):
    """idle pose, review cameras 05/06: screen y (px from the top) of the brow line (painted brow centre, x +-0.03),
    the ear top and lobe (rest |x| > 0.0835 verts), the nose base (subnasale) and the eye line, per side"""
    from bpy_extras.object_utils import world_to_camera_view
    g = review_ns()
    ob = bpy.data.objects['KN_14_Head']
    rest = head_world_co(ob)
    ear = np.where(np.abs(rest[:, 0]) > 0.0835)[0]
    ear = ear[(rest[ear, 2] > 1.66) & (rest[ear, 2] < 1.84)]
    fm = face_metrics(rest)
    def near(pt):
        return int(np.argmin(np.linalg.norm(rest - np.array(pt), axis=1)))
    marks = {'brow_R': near((0.03, 0.095, 1.8065)), 'brow_L': near((-0.03, 0.095, 1.8065)),
             'eye_R': near((0.0315, 0.087, 1.787)), 'nose_base': near(fm['subnasale']), 'mouth': near((0.0, 0.105, MOUTH_Z))}
    for sg, s in ((1, 'R'), (-1, 'L')):
        e = ear[np.sign(rest[ear, 0]) == sg]
        marks['ear_top_' + s] = int(e[np.argmax(rest[e, 2])]); marks['lobe_' + s] = int(e[np.argmin(rest[e, 2])])
    out = {}
    try:
        cams, floor, wg, ww = g['build_rig']()
        g['set_pose'](*g['pose_table']()['idle'])
        dg = bpy.context.evaluated_depsgraph_get()
        ev = ob.evaluated_get(dg); m = ev.to_mesh()
        S_ = bpy.context.scene
        for ck in cam_keys:
            cam = cams[ck]
            d = {}
            for k, i in marks.items():
                wpt = ob.matrix_world @ m.vertices[i].co
                c = world_to_camera_view(S_, cam, wpt)
                d[k] = round((1 - c.y) * res, 1)
            out[ck] = d
        ev.to_mesh_clear()
    finally:
        g['delete_rig']()
        rest_pose()
    return out


# ---------------------------------------------------------------- before/after sheets
def _bar(w, h, v):
    return np.full((h, w, 3), v, np.float32)


def pair_sheet(rows, out, gap=8, bar=14):
    """rows of (r5 image array, r6 image array) of equal size: r5 left under a DARK bar, r6 right under a LIGHT bar"""
    out_rows = []
    for a, b in rows:
        h, w = a.shape[:2]
        top = np.concatenate([_bar(w, bar, 0.08), _bar(gap, bar, 0.5), _bar(w, bar, 0.95)], 1)
        body = np.concatenate([a, _bar(gap, h, 0.5), b], 1)
        out_rows += [top, body, _bar(2 * w + gap, gap, 0.5)]
    return _save_arr(np.concatenate(out_rows, 0), out)


def face_sheet6(out=None):
    W = WORK6
    R5 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r5"
    R6 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r6"
    a5 = _img_arr(W + r"\r5_apose_face.png"); a6 = _img_arr(W + r"\r6_apose_face.png")
    rows = [(a5[:, :520], a6[:, :520]), (a5[:, 520:], a6[:, 520:])]
    for n in ('05_face_front', '06_face_34'):
        c5 = _img_arr(R5 + '\\' + n + '.png')[190:710, 150:670]
        c6 = _img_arr(R6 + '\\' + n + '.png')[190:710, 150:670]
        rows.append((c5, c6))
    return pair_sheet(rows, out or (W + r"\face_r5_r6.png"))


def hakama_sheet6(out=None):
    W = WORK6
    R5 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r5"
    R6 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r6"
    rows = []
    for n in ('02_full_34', '13_pose_heavy_hit', '15_pose_stagger'):
        c5 = _img_arr(R5 + '\\' + n + '.png')[220:860, 192:832]
        c6 = _img_arr(R6 + '\\' + n + '.png')[220:860, 192:832]
        rows.append((c5, c6))
    return pair_sheet(rows, out or (W + r"\hakama_r5_r6.png"))


# face iteration 6 (face_metrics_r5_r6.json): with the bridge 2.3 mm further forward, bridge root (midline, z 1.789)
# to tip measured 31.7 -> 27.9 mm (-12 %). Tip, lower bridge and alae 2 mm higher -> target -15 % or more.
HEAD_SHAPE.update(
    nose_b=(0.0, 0.1085, 1.7725),
    nose_tip=((0.0, 0.1070, 1.7675), 0.0108), ala=((0.0148, 0.0955, 1.7632), 0.0090),
)
NOSE_BASE = 1.754
NOSTRIL_Z = NOSE_BASE + 0.0015


# face iteration 7: the mesh metric above is quantised by the head's ray rows (about 6-7 mm apart on the midline), so
# the nose is now measured on the SDF itself (rays along +y every 0.5 mm on the midline, nose_profile6): r5 bridge root
# (z 1.789) to tip 31.8 mm; iteration 6 gave 23.7 mm (-25 %, too much). Search over the tip height: tip centre z 1.7635
# -> 27.4, 1.7645 -> 26.4, 1.7655 -> 25.5, 1.7665 -> 24.6 mm. Chosen 1.764 (about 26.9 mm, -15 %).
HEAD_SHAPE.update(
    nose_b=(0.0, 0.1085, 1.769),
    nose_tip=((0.0, 0.1070, 1.764), 0.0108), ala=((0.0148, 0.0955, 1.7597), 0.0090),
)
NOSE_BASE = 1.751
NOSTRIL_Z = NOSE_BASE + 0.0015


def nose_profile6(ns=None):
    ns = ns or globals()
    zs = np.arange(1.70, 1.80, 0.0005); ys = []
    for z in zs:
        ys.append(ns['ray_surface'](np.array([[0.0, 1.0, 0.0]]), ns['head_sdf2'], c0=np.array([0.0, 0.0, z]), tmax=0.2)[0][1])
    ys = np.array(ys)
    i = np.argmax(np.where((zs > 1.73) & (zs < 1.785), ys, -1)); n = np.argmin(np.abs(zs - 1.789))
    mz = ns['MOUTH_Z']
    s = (zs > mz + 0.004) & (zs < zs[i]); j = np.where(s)[0][np.argmin(ys[s])]
    return {'nasion': [round(float(zs[n]), 4), round(float(ys[n]), 4)], 'tip': [round(float(zs[i]), 4), round(float(ys[i]), 4)],
            'subnasale': [round(float(zs[j]), 4), round(float(ys[j]), 4)],
            'len_mm': round(float(np.hypot(zs[i] - zs[n], ys[i] - ys[n])) * 1000, 1),
            'tip_over_subnasale_mm': round(float(ys[i] - ys[j]) * 1000, 1)}


# export check: 154 gusset vertices (index >= 1634, interpolated between a right wall with pelvis/thigh_r/calf_r and a
# left wall with pelvis/thigh_l/calf_l) had 5 influences (r5's gusset was built the same way); Unity skins with 4 by
# default. The smallest weight (at most 0.092) is dropped and the rest normalised, in Blender, so the result is fixed.
def limit_influences6(obname='KN_10_Hakama', limit=4):
    ob = bpy.data.objects[obname]
    names = {g.index: g.name for g in ob.vertex_groups}
    n = 0
    for v in ob.data.vertices:
        gs = sorted(((g.weight, names[g.group]) for g in v.groups if g.weight > 1e-4), reverse=True)
        if len(gs) <= limit:
            continue
        keep = gs[:limit]; tot = sum(w for w, _ in keep)
        for _, nm in gs:
            ob.vertex_groups[nm].remove([v.index])
        for w, nm in keep:
            ob.vertex_groups[nm].add([v.index], w / tot, 'REPLACE')
        n += 1
    ob.data.update()
    return n
