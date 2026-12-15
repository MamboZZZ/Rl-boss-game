# Round 2 (art loop, 2026-12-15): rebuilds parts of the ronin in Ronin2_r2.blend (saved from Ronin2_r1.blend).
#   exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r2_build.py").read())
#   build_hakama2(); ...   (each function replaces only its own objects)
# Same conventions as r1_build.py: rest-pose WORLD coordinates in metres, the ronin faces +Y, his right hand is on +X,
# the floor is z = 0. Parts are parented to SamuraiRig and deformed by an Armature modifier.
# r2 change of method: parts get their final materials directly (MAT below), not palette UVs, so the material count
# in Blender is the count Unity gets. Every value marked (proposed) has no published source; the student decides.
import bpy, bmesh, math
from mathutils import Vector, Matrix

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r1_build.py").read())          # helpers: new_part, catmull, lens_tube, ribbon, chain_weights, ...

# ---------------------------------------------------------------- materials (r1 critic defect 6, axis 8: 14 -> 7)
# name: (sRGB hex as Unity shows it, roughness, kind). Colours sampled by eye from refs ai/1 (red) and ai/2 (blue);
# all (proposed). 'cloth' kinds get a weave bump and slub noise from the rest position (Blender only, see notes).
MAT = {
    'Armor_Gi':     ('8a2a2b', 0.88, 'cloth'),     # team colour; Unity replaces it (FighterView: "Armor*")
    'Ronin_Hakama': ('2b3040', 0.9, 'cloth'),      # dark navy, ref 1/2; also obi, himo, bow, koshi-ita
    'Ronin_Cloth':  ('d8d2c2', 0.9, 'cloth'),      # off-white: tasuki, headband, wrist wraps, tabi, under-collar
    'Ronin_Hair':   ('16171b', 0.55, 'hair'),      # black hair (student brief)
    'Ronin_Straw':  ('9c8458', 0.95, 'straw'),     # waraji rope, ref 1/2
}
BLUE_GI = '2c4a7e'      # ref 2 gi, by eye (proposed); used by review_renders for 08_game_blue
REST_ATTR = 'rest_pos'
WEAR_ATTR = 'wear'


def hex_rgb(h):
    return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))


def srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def cloth_material(name):
    """Principled material: base colour (stored as the sRGB numbers Unity reads, like 'Skin' in r1; review_renders
    converts while rendering), matte roughness, and for cloth a weave bump + slub colour noise + wear darkening"""
    hx, rough, kind = MAT[name]
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear(); L = nt.links.new
    out = nt.nodes.new('ShaderNodeOutputMaterial'); out.location = (900, 0)
    b = nt.nodes.new('ShaderNodeBsdfPrincipled'); b.location = (600, 0)
    rgba = hex_rgb(hx) + (1.0,)
    m.diffuse_color = rgba
    b.inputs['Roughness'].default_value = rough
    L(b.outputs['BSDF'], out.inputs['Surface'])
    base = nt.nodes.new('ShaderNodeRGB'); base.name = 'BASE'; base.location = (-600, 200)
    base.outputs[0].default_value = rgba
    if kind == 'hair':
        b.inputs['Base Color'].default_value = rgba
        L(base.outputs[0], b.inputs['Base Color'])
        try:
            b.inputs['Specular IOR Level'].default_value = 0.35
        except KeyError:
            pass
        return m
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = REST_ATTR; att.location = (-900, -200)
    # slub noise: +-7 % value variation over ~5 cm (the hand-woven look of ref 2 at full-body distance)
    nz = nt.nodes.new('ShaderNodeTexNoise'); nz.location = (-600, -100)
    nz.inputs['Scale'].default_value = 18.0; nz.inputs['Detail'].default_value = 4.0
    L(att.outputs['Vector'], nz.inputs['Vector'])
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.location = (-400, -100)
    mr.inputs['To Min'].default_value = 0.86; mr.inputs['To Max'].default_value = 1.1
    L(nz.outputs['Fac'], mr.inputs['Value'])
    mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.location = (-200, 100)
    mul.inputs['Factor'].default_value = 1.0
    L(base.outputs[0], mul.inputs[6]); L(mr.outputs['Result'], mul.inputs[7])
    col_out = mul.outputs[2]
    if kind == 'cloth':
        # wear: dust/dirt towards the hem (attribute 'wear' 0..1, set per vertex by the builders)
        wa = nt.nodes.new('ShaderNodeAttribute'); wa.attribute_name = WEAR_ATTR; wa.attribute_type = 'GEOMETRY'
        wa.location = (-400, 300)
        wn = nt.nodes.new('ShaderNodeTexNoise'); wn.location = (-600, 400); wn.inputs['Scale'].default_value = 9.0
        L(att.outputs['Vector'], wn.inputs['Vector'])
        wm = nt.nodes.new('ShaderNodeMath'); wm.operation = 'MULTIPLY'; wm.location = (-200, 350)
        L(wa.outputs['Fac'], wm.inputs[0]); L(wn.outputs['Fac'], wm.inputs[1])
        wm2 = nt.nodes.new('ShaderNodeMath'); wm2.operation = 'MULTIPLY'; wm2.inputs[1].default_value = 0.7
        wm2.use_clamp = True; wm2.location = (0, 350)
        L(wm.outputs[0], wm2.inputs[0])
        dirt = nt.nodes.new('ShaderNodeMix'); dirt.data_type = 'RGBA'; dirt.blend_type = 'MIX'; dirt.location = (200, 150)
        dirt.inputs[7].default_value = tuple(srgb_to_lin(c) for c in hex_rgb('5a5248')) + (1.0,)   # dry dust (proposed), linear: Blender only
        L(wm2.outputs[0], dirt.inputs['Factor']); L(col_out, dirt.inputs[6])
        col_out = dirt.outputs[2]
        # weave: two crossed fine waves (about 1.2 mm threads) + the slub noise as bump
        wx = nt.nodes.new('ShaderNodeTexWave'); wx.location = (-600, -400)
        wx.wave_type = 'BANDS'; wx.bands_direction = 'X'; wx.inputs['Scale'].default_value = 160.0
        wz = nt.nodes.new('ShaderNodeTexWave'); wz.location = (-600, -600)
        wz.wave_type = 'BANDS'; wz.bands_direction = 'Z'; wz.inputs['Scale'].default_value = 160.0
        for w in (wx, wz):
            w.inputs['Distortion'].default_value = 1.5
            L(att.outputs['Vector'], w.inputs['Vector'])
        add = nt.nodes.new('ShaderNodeMath'); add.operation = 'ADD'; add.location = (-350, -500)
        L(wx.outputs['Fac'], add.inputs[0]); L(wz.outputs['Fac'], add.inputs[1])
        bump = nt.nodes.new('ShaderNodeBump'); bump.location = (300, -400)
        bump.inputs['Strength'].default_value = 0.25; bump.inputs['Distance'].default_value = 0.0006
        L(add.outputs[0], bump.inputs['Height'])
        L(bump.outputs['Normal'], b.inputs['Normal'])
        # sheen-free cotton: a little roughness noise
        rr = nt.nodes.new('ShaderNodeMapRange'); rr.location = (300, -150)
        rr.inputs['To Min'].default_value = rough - 0.06; rr.inputs['To Max'].default_value = min(1.0, rough + 0.06)
        L(nz.outputs['Fac'], rr.inputs['Value']); L(rr.outputs['Result'], b.inputs['Roughness'])
    else:    # straw: coarse twisted rope
        wv = nt.nodes.new('ShaderNodeTexWave'); wv.location = (-600, -400)
        wv.wave_type = 'RINGS'; wv.inputs['Scale'].default_value = 120.0; wv.inputs['Distortion'].default_value = 4
        L(att.outputs['Vector'], wv.inputs['Vector'])
        bump = nt.nodes.new('ShaderNodeBump'); bump.location = (300, -400)
        bump.inputs['Strength'].default_value = 0.5; bump.inputs['Distance'].default_value = 0.002
        L(wv.outputs['Fac'], bump.inputs['Height']); L(bump.outputs['Normal'], b.inputs['Normal'])
    L(col_out, b.inputs['Base Color'])
    return m


def build_materials():
    return {n: cloth_material(n) for n in MAT}


def set_rest_attr(ob, wear=None):
    """store the rest position per vertex (the procedural cloth textures read it, so they do not swim when the
    armature deforms the mesh) and an optional per-vertex wear value"""
    me = ob.data
    a = me.attributes.get(REST_ATTR) or me.attributes.new(REST_ATTR, 'FLOAT_VECTOR', 'POINT')
    mw = RIG.matrix_world
    a.data.foreach_set('vector', [c for v in me.vertices for c in (mw @ v.co)])
    w = me.attributes.get(WEAR_ATTR) or me.attributes.new(WEAR_ATTR, 'FLOAT', 'POINT')
    if wear is None:
        w.data.foreach_set('value', [0.0] * len(me.vertices))
    else:
        w.data.foreach_set('value', [wear(mw @ v.co) for v in me.vertices])


def finish2(name, bm, weights, mats, face_mat=None, smooth=True, solidify=None, wear=None):
    """bm in WORLD rest coords; mats: list of material names (slots); face_mat: per-face slot index (list) or None"""
    for v in bm.verts:
        v.co = to_local(v.co)
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    fm = None
    if face_mat is not None:
        fm = [face_mat[f.index] for f in bm.faces]
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me)
    col().objects.link(ob)
    ob.parent = RIG; ob.matrix_parent_inverse = Matrix.Identity(4)
    for n in mats:
        me.materials.append(bpy.data.materials[n] if n in bpy.data.materials else cloth_material(n))
    me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        p.use_smooth = smooth
        if fm:
            p.material_index = fm[p.index]
    groups = {}
    for i, wd in enumerate(weights):
        tot = sum(w for w in wd.values() if w > 0)
        for bn, w in wd.items():
            if w <= 0:
                continue
            g = groups.get(bn) or ob.vertex_groups.new(name=bn)
            groups[bn] = g
            g.add([i], w / tot, 'REPLACE')
    md = ob.modifiers.new('Armature', 'ARMATURE'); md.object = RIG
    if solidify:
        s = ob.modifiers.new('Solidify', 'SOLIDIFY')
        s.thickness = solidify; s.offset = 1.0; s.material_offset = 0; s.use_rim = True
    set_rest_attr(ob, wear)
    return ob


# ---------------------------------------------------------------- hakama (r1 critic defect 2)
# One mesh: a skirt from the waist to the split (HK_SPLIT), where the ring divides into two leg tubes with a shared
# crotch seam. The leg tubes' inner edges meet at the centre in rest, so from the front the split is hidden in the
# centre pleat (ref 2), but each tube follows only its own leg (no web between the knees).
# Measurements against ref 2 (blue turnaround; 1 px = about 2 mm at our 1.98 m height): total width at the knee
# ~0.56 m and at the hem ~0.62 m with the feet ~0.39 m apart; hem depth from the side ~0.42 m; hem just above the
# ankle. Our feet are 0.178 m apart, so the per-leg sizes below keep the critic's ratio (hem = 1.3 x knee width per
# leg) and stay a little narrower overall.
HK_TOP, HK_SPLIT, HK_HEM = 1.062, 0.80, 0.075          # waist, crotch seam, hem (hem: (proposed), ankle in ref 1/2)
HK_CY = -0.008
HK_SKIRT = [   # z, rx, ry : waist to the split
    (1.062, 0.158, 0.128), (1.02, 0.17, 0.134), (0.97, 0.186, 0.143), (0.92, 0.2, 0.151), (0.86, 0.212, 0.158),
    (0.80, 0.22, 0.163)]
HK_LEG = [     # z, centre x, half-width outer, half-width inner, half-depth
    (0.80, 0.110, 0.110, 0.110, 0.163), (0.74, 0.112, 0.112, 0.108, 0.166), (0.66, 0.114, 0.114, 0.107, 0.170),
    (0.575, 0.116, 0.116, 0.106, 0.174), (0.49, 0.12, 0.122, 0.107, 0.178), (0.40, 0.125, 0.130, 0.108, 0.183),
    (0.31, 0.13, 0.138, 0.11, 0.188), (0.22, 0.135, 0.145, 0.112, 0.193), (0.14, 0.139, 0.150, 0.113, 0.197),
    (0.075, 0.142, 0.153, 0.114, 0.2)]
HK_M = 72            # skirt ring verts (front centre = index 0, his right = +x side first)
HK_C = 9             # crotch seam verts between the front and back centre
PLEAT_X = (0.0, 0.062, 0.124, 0.186)   # front pleat lines |x| (centre + 2 per leg = 5 lines); back: +-0.05
PLEAT_D = 0.026                         # pleat depth 2.6 cm (critic: 2-3 cm)


def hk_pleat(p, front):
    """knife pleats: the offset rises across each panel and drops at the fold line, so every fold casts a crisp
    shadow line. Front: folds at x = 0, +-0.062, +-0.124 (5 lines with the centre); back: 2 folds at +-0.05"""
    z = p.z
    amp = PLEAT_D * smooth01((HK_TOP - 0.005 - z) / 0.11)
    ax = abs(p.x)
    if front:
        lines = PLEAT_X
    else:
        lines = (0.0, 0.05, 0.16)
        amp *= 0.8
    for a, b in zip(lines, lines[1:]):
        if a <= ax < b:
            f = (ax - a) / (b - a)
            return amp * (1 - f) ** 2.2 * (0.35 if not front and a == 0.0 else 1.0)
    return 0.0


def hk_weights(p, side=None):
    """skirt: pelvis at the waist -> 30 % pelvis + thighs at the split. Crotch seam: 50 % pelvis, 25 % each thigh
    (r1 critic: 50/50 to the thighs with 30 % pelvis; more pelvis here, so the seam stays high). Legs: pelvis fades
    out by z 0.66; below the knee the calf takes 45 % at the knee and 70 % at the hem"""
    z = p.z
    if side is None:
        s = smooth01((p.x + 0.08) / 0.16)
        pel = lerp(1.0, 0.3, smooth01((HK_TOP - 0.06 - z) / (HK_TOP - 0.06 - HK_SPLIT)))
        return {'pelvis': pel, 'thigh_l': (1 - pel) * (1 - s), 'thigh_r': (1 - pel) * s}
    th, cf = 'thigh_' + side, 'calf_' + side
    if z > 0.575:
        pel = 0.3 * smooth01((z - 0.66) / (HK_SPLIT - 0.66))
        return {'pelvis': pel, th: 1 - pel}
    k = smooth01((0.575 - z) / 0.1)
    calf = 0.45 * k + 0.25 * smooth01((0.475 - z) / (0.475 - HK_HEM))
    return {th: 1 - calf, cf: calf}


def build_hakama2():
    old = bpy.data.objects.get('KN_10_Hakama')
    if old:
        bpy.data.objects.remove(old, do_unlink=True)
    bm = bmesh.new()
    W = {}
    H = HK_M // 2
    # skirt rings
    skirt = []
    for z, rx, ry in HK_SKIRT:
        ring = []
        for k in range(HK_M):
            th = 2 * math.pi * k / HK_M
            p = Vector((rx * math.sin(th), HK_CY + ry * math.cos(th), z))
            nrm = Vector((math.sin(th) * ry, math.cos(th) * rx, 0)).normalized()
            p = p + nrm * hk_pleat(p, math.cos(th) > 0.25) * (1 if abs(math.cos(th)) > 0.25 else 0)
            v = bm.verts.new(p); W[v] = hk_weights(p); ring.append(v)
        skirt.append(ring)
    for r0, r1 in zip(skirt, skirt[1:]):
        for k in range(HK_M):
            bm.faces.new((r0[k], r0[(k + 1) % HK_M], r1[(k + 1) % HK_M], r1[k]))
    last = skirt[-1]
    fc, bc = last[0], last[H]
    # crotch seam at the split: back centre -> front centre along x = 0
    seam = []
    for j in range(1, HK_C + 1):
        t = j / (HK_C + 1)
        p = bc.co.lerp(fc.co, t)
        p.z = HK_SPLIT + 0.006 * math.sin(math.pi * t)
        v = bm.verts.new(p); W[v] = {'pelvis': 0.5, 'thigh_l': 0.25, 'thigh_r': 0.25}; seam.append(v)
    # leg rings: index order for the right leg: outer arc front-centre -> right side -> back-centre (H+1), then the
    # inner arc back -> front (HK_C); the left leg mirrors it
    rows = HK_LEG[1:]
    legs = {}
    for side, sg in (('r', 1), ('l', -1)):
        if sg > 0:
            top = [last[k] for k in range(0, H + 1)] + seam
        else:
            top = [last[(HK_M - k) % HK_M] for k in range(0, H + 1)] + seam
        n = len(top)
        rings = [top]
        for z, cx, rxo, rxi, ry in rows:
            ring = []
            for j in range(n):
                if j <= H:     # outer arc: leg angle from -60 deg (front-inner corner) to 240 deg (back-inner corner)
                    phi = math.radians(-60 + 300 * j / H)
                else:          # inner arc: 240 -> 300 deg (the flat inner side, hidden between the legs)
                    t = (j - H) / (HK_C + 1)
                    phi = math.radians(240 + 60 * t)
                s, c = math.sin(phi), math.cos(phi)
                rx = rxo if s > 0 else rxi
                # superellipse section (n = 6): flat front and back panels, so the front-inner corner of each tube
                # reaches the centre line and the split hides in the centre fold
                se = lambda u: math.copysign(abs(u) ** (1 / 3), u)
                p = Vector((sg * (cx + rx * se(s)), HK_CY + ry * se(c), z))
                nrm = Vector((sg * s * ry, c * rx, 0)).normalized()
                if c > 0.2:
                    p = p + nrm * hk_pleat(p, True)
                elif c < -0.2:
                    p = p + nrm * hk_pleat(p, False)
                # the hem dips 1.5 cm at the back (ref 2 side view)
                if z == HK_HEM:
                    p.z -= 0.015 * max(0.0, -c)
                v = bm.verts.new(p); W[v] = hk_weights(p, side); ring.append(v)
            rings.append(ring)
        for r0, r1 in zip(rings, rings[1:]):
            for j in range(n):
                bm.faces.new((r0[j], r0[(j + 1) % n], r1[(j + 1) % n], r1[j]))
        legs[side] = rings
    bm.verts.index_update(); bm.faces.index_update()
    # outward normals: away from the body axis (skirt) or the leg axis (legs)
    for f in bm.faces:
        c = f.calc_center_median()
        if c.z > HK_SPLIT + 0.001:
            ax = Vector((0, HK_CY, c.z))
        else:
            ax = Vector((0.125 if c.x > 0 else -0.125, HK_CY, c.z))
        if f.normal.dot(c - ax) < 0:
            f.normal_flip()
    wl = [W[v] for v in bm.verts]
    wear = lambda p: smooth01((0.30 - p.z) / 0.22)          # bottom ~20 cm darkened (critic: bottom 15 cm)
    return finish2('KN_10_Hakama', bm, wl, ['Ronin_Hakama'], solidify=0.006, wear=wear)


# ---------------------------------------------------------------- palette -> final materials (r1 critic axis 8)
KEY_MAT = {'gi': 'Armor_Gi', 'gi_in': 'Armor_Gi', 'hair': 'Ronin_Hair', 'black': 'Ronin_Hair',
           'hakama': 'Ronin_Hakama', 'hakama_dk': 'Ronin_Hakama', 'white': 'Ronin_Cloth', 'tabi': 'Ronin_Cloth',
           'tie': 'Ronin_Cloth', 'tasuki': 'Ronin_Cloth', 'wood': 'Ronin_Straw'}
OBJ_OVERRIDE = {   # per object: palette key -> material, where ref 1/2 differ from the r1 colours
    'KN_09_Himo': {'tie': 'Ronin_Hakama'},           # ref 1/2: the hakama ties and obi are dark navy, not white
    'KN_09_Bow': {'tie': 'Ronin_Hakama'},
    'KN_08_ForearmR': {'hakama_dk': 'Ronin_Cloth'},  # r1 critic minor 10: off-white wrist wraps
    'KN_08_ForearmL': {'hakama_dk': 'Ronin_Cloth'},
}
PAL_KEYS = ['gi', 'gi_in', 'hair', 'hakama', 'hakama_dk', 'white', 'tabi', 'wood', 'black', 'steel', 'gold', 'cord',
            'tasuki', 'tie']


def palette_to_final(ob, wear=None):
    """replace the palette slots of one part by the final materials (one per colour), inner (solidify) faces included"""
    me = ob.data
    names = [m.name if m else None for m in me.materials]
    if 'KN_Palette' not in names and 'KN_PaletteInner' not in names:
        set_rest_attr(ob, wear)
        return None
    uv = me.uv_layers.get('UVMap') or me.uv_layers.active
    ov = OBJ_OVERRIDE.get(ob.name, {})
    targets = []
    for p in me.polygons:
        n = names[p.material_index]
        if n in ('KN_Palette', 'KN_PaletteInner'):
            u = sum(uv.data[li].uv[0] for li in p.loop_indices) / len(p.loop_indices)
            k = PAL_KEYS[min(len(PAL_KEYS) - 1, max(0, int(u * len(PAL_KEYS))))]
            targets.append(ov.get(k, KEY_MAT[k]))
        else:
            targets.append(n)
    order = []
    for t in targets:
        if t not in order:
            order.append(t)
    me.materials.clear()
    for t in order:
        me.materials.append(bpy.data.materials.get(t) or cloth_material(t))
    for p, t in zip(me.polygons, targets):
        p.material_index = order.index(t)
    for md in ob.modifiers:
        if md.type == 'SOLIDIFY':
            md.material_offset = 0
    set_rest_attr(ob, wear)
    return order


def convert_all():
    out = {}
    for ob in bpy.data.collections['Kenshin'].objects:
        if ob.type == 'MESH' and not ob.hide_render and ob.name not in ('KN_13_FaceTex',):
            out[ob.name] = palette_to_final(ob)
    return out


# r2 iteration 2: wider, flared legs (ref 2 front: the hakama reads as a wide pleated skirt), per-leg hem width
# 0.285 m = 1.28 x the knee width 0.222 m; total hem width 0.60 m; deeper, sharper pleats
HK_LEG = [
    (0.80, 0.110, 0.110, 0.110, 0.163), (0.74, 0.112, 0.112, 0.108, 0.166), (0.66, 0.114, 0.114, 0.107, 0.171),
    (0.575, 0.116, 0.116, 0.106, 0.176), (0.49, 0.12, 0.124, 0.108, 0.182), (0.40, 0.125, 0.133, 0.111, 0.188),
    (0.31, 0.13, 0.142, 0.115, 0.195), (0.22, 0.134, 0.150, 0.119, 0.201), (0.14, 0.138, 0.156, 0.122, 0.206),
    (0.075, 0.14, 0.160, 0.125, 0.21)]
PLEAT_D = 0.03


def bvh_eval(names):
    """BVH of the evaluated meshes (modifiers on) in the rest pose, WORLD coords"""
    pp = RIG.data.pose_position
    RIG.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    verts = []; polys = []
    for n in names:
        o = bpy.data.objects[n]
        e = o.evaluated_get(dg); me = e.to_mesh()
        off = len(verts)
        verts += [o.matrix_world @ v.co for v in me.vertices]
        polys += [[off + i for i in p.vertices] for p in me.polygons]
        e.to_mesh_clear()
    RIG.data.pose_position = pp
    bpy.context.view_layer.update()
    return BVHTree.FromPolygons(verts, polys)


# ---------------------------------------------------------------- tasuki (r1 critic defect 3)
# A flat off-white cloth band 4 cm wide (ref 2), in a figure eight: over each shoulder, down the front of the shoulder,
# under the armpit, and diagonally across the back, so the back shows a full X from the shoulder blades to the lower
# ribs, crossing at mid-back. The knot sits on the front of his left shoulder with two hanging ends (ref 2 front).
TS_W, TS_T = 0.04, 0.005


def ts_pts(sg):
    return {'top': Vector((0.105 * sg, -0.05, 1.625)), 'front': Vector((0.15 * sg, 0.085, 1.56)),
            'afront': Vector((0.175 * sg, 0.07, 1.42)), 'under': Vector((0.19 * sg, -0.04, 1.37)),
            'aback': Vector((0.16 * sg, -0.15, 1.355))}


def band_on_surface(bm, pts, bvh, centre_fn, width, thick, gap):
    """a flat band along pts, lying on the surface (normal from the BVH), gap outside it"""
    n = len(pts)
    on = []
    for p in pts:
        q, nr, _, d = bvh.find_nearest(p)
        c = centre_fn(p)
        if q is None:
            on.append((p, (p - c).normalized())); continue
        if nr.dot(q - c) < 0:
            nr = -nr
        on.append((q + nr * gap, nr))
    # smooth positions and normals
    for _ in range(3):
        on = [on[0]] + [((on[i - 1][0] + 2 * on[i][0] + on[i + 1][0]) / 4,
                         (on[i - 1][1] + 2 * on[i][1] + on[i + 1][1]).normalized()) for i in range(1, n - 1)] + [on[-1]]
    rings = []
    for i, (p, nr) in enumerate(on):
        t = (on[min(n - 1, i + 1)][0] - on[max(0, i - 1)][0]).normalized()
        w = t.cross(nr).normalized()
        nr2 = w.cross(t).normalized()
        if nr2.dot(nr) < 0:
            nr2 = -nr2
        rings.append([bm.verts.new(p + w * (sw * width * 0.5) + nr2 * (st * thick * 0.5))
                      for sw, st in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(4):
            bm.faces.new((r0[k], r0[(k + 1) % 4], r1[(k + 1) % 4], r1[k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    return on


def build_tasuki2(n_per=48):
    for nme in ('KN_04_Tasuki',):
        o = bpy.data.objects.get(nme)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    bvh = bvh_eval(['KN_05_Gi', 'KN_06_SleeveR', 'KN_07_SleeveL', 'KN_05_Eri'])
    bm = bmesh.new()
    R, L = ts_pts(1), ts_pts(-1)
    mid = Vector((0.0, -0.17, 1.49))
    strands = [[L['front'], L['top'], mid, R['aback'], R['under'], R['afront'], R['front'], R['top'], mid + Vector((0, -0.006, 0)),
                L['aback'], L['under'], L['afront'], L['front'] + Vector((0, 0.004, -0.04))]]

    def centre_fn(p):
        if abs(p.x) < 0.13 or p.y < -0.07:
            return Vector((0, -0.02, p.z))
        return Vector((p.x, -0.06, 1.515))
    on = None
    for ctrl in strands:
        pts = catmull(ctrl, n_per * 2)
        on = band_on_surface(bm, pts, bvh, centre_fn, TS_W, TS_T, 0.008)
    # knot on the front of his left shoulder: two flattened lobes and two hanging ends (about 14 and 10 cm)
    k = L['front'] + Vector((0.0, 0.02, -0.03))
    for dx, dz, s in ((-0.022, 0.004, 1.0), (0.018, -0.002, 0.85)):
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.022 * s,
                                   matrix=Matrix.Translation(k + Vector((dx, 0.004, dz))) @ Matrix.Diagonal((1.1, 0.55, 0.75, 1)))
    for dx, Ln in ((-0.012, 0.14), (0.012, 0.10)):
        ctrl = [k + Vector((dx, 0.01, -0.01)), k + Vector((dx * 1.5, 0.016, -0.05)), k + Vector((dx * 2, 0.012, -Ln))]
        pts = catmull(ctrl, 7)
        ribbon(bm, pts, [0.036 - 0.004 * i / 6 for i in range(7)], [0.004] * 7, lambda p, i: Vector((1, 0, 0)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    wts = [tasuki_weights(v.co) for v in bm.verts]
    ob = finish2('KN_04_Tasuki', bm, wts, ['Ronin_Cloth'])
    mark_sharp(ob)
    return ob


def surf_point(bvh, p, c):
    """the OUTERMOST surface point in the direction of p from c (a ray from outside), so the inner solidify shell and
    the gi under the sleeves are never picked; returns (point, outward normal) or None"""
    d = (p - c)
    if d.length < 1e-6:
        return None
    d.normalize()
    o = c + d * 0.6
    hit = bvh.ray_cast(o, -d, 0.6)
    if hit[0] is None:
        return None
    nr = hit[1]
    if nr.dot(d) < 0:
        nr = -nr
    return hit[0], nr


def band_on_surface(bm, pts, bvh, centre_fn, width, thick, gap):
    n = len(pts)
    on = []
    for p in pts:
        c = centre_fn(p)
        h = surf_point(bvh, p, c)
        if h is None:
            on.append((p, (p - c).normalized()))
        else:
            on.append((h[0] + h[1] * gap, h[1]))
    for _ in range(3):
        on = [on[0]] + [((on[i - 1][0] + 2 * on[i][0] + on[i + 1][0]) / 4,
                         (on[i - 1][1] + 2 * on[i][1] + on[i + 1][1]).normalized()) for i in range(1, n - 1)] + [on[-1]]
    rings = []
    for i, (p, nr) in enumerate(on):
        t = (on[min(n - 1, i + 1)][0] - on[max(0, i - 1)][0]).normalized()
        w = t.cross(nr).normalized()
        nr2 = w.cross(t).normalized()
        if nr2.dot(nr) < 0:
            nr2 = -nr2
        rings.append([bm.verts.new(p + w * (sw * width * 0.5) + nr2 * (st * thick * 0.5))
                      for sw, st in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(4):
            bm.faces.new((r0[k], r0[(k + 1) % 4], r1[(k + 1) % 4], r1[k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    return on


def mark_sharp(ob, angle=50):
    """flat bands with 4-vertex sections look like round cords when smooth-shaded: mark their corner edges sharp"""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    a = math.radians(angle)
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0) > a)
    bm.to_mesh(ob.data); bm.free()


def ts_pts(sg):   # r2 iteration: lower, wider X on the back (bottom ends at the lower ribs, z 1.33)
    return {'top': Vector((0.10 * sg, -0.06, 1.628)), 'front': Vector((0.15 * sg, 0.085, 1.56)),
            'afront': Vector((0.175 * sg, 0.07, 1.42)), 'under': Vector((0.19 * sg, -0.04, 1.36)),
            'aback': Vector((0.165 * sg, -0.15, 1.33))}


# r2: colours re-sampled from the refs (mean of a lit patch, Blender numpy, 2026-12-15): ref 1 gi 864740,
# ref 1 hakama 28282d, ref 2 hakama 222731, ref 2 rope 9a725d, ref 3 headband cbc7bd, ref 3 hair 1e1e1a,
# ref 3 cheek b4846b..ae8a75. Values below are these, nudged for the lit side; all (proposed).
MAT.update({
    'Armor_Gi':     ('843a36', 0.88, 'cloth'),
    'Ronin_Hakama': ('262b38', 0.9, 'cloth'),
    'Ronin_Cloth':  ('cdc6b8', 0.9, 'cloth'),
    'Ronin_Hair':   ('18181a', 0.5, 'hair'),
    'Ronin_Straw':  ('9a7a58', 0.95, 'straw'),
})
SKIN_HEX = 'c69a80'     # (proposed) ref 3 lit cheek; r1 was d8aa8a (read orange and flat)


def skin_material():
    """Skin: base colour on an RGB node 'BASE' (sRGB numbers, as Unity reads them), a little large-scale tone
    variation, roughness 0.5 and a little subsurface (r1 critic defect 1, proposed values). Blender only except the
    base colour: ArenaToon draws one flat colour"""
    m = bpy.data.materials['Skin']
    nt = m.node_tree; nt.nodes.clear(); L = nt.links.new
    out = nt.nodes.new('ShaderNodeOutputMaterial'); out.location = (800, 0)
    b = nt.nodes.new('ShaderNodeBsdfPrincipled'); b.location = (500, 0)
    rgba = hex_rgb(SKIN_HEX) + (1.0,)
    m.diffuse_color = rgba
    base = nt.nodes.new('ShaderNodeRGB'); base.name = 'BASE'; base.outputs[0].default_value = rgba; base.location = (-500, 200)
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = REST_ATTR; att.location = (-800, -100)
    nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 30.0; nz.location = (-500, -100)
    L(att.outputs['Vector'], nz.inputs['Vector'])
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs['To Min'].default_value = 0.93; mr.inputs['To Max'].default_value = 1.05
    mr.location = (-300, -100)
    L(nz.outputs['Fac'], mr.inputs['Value'])
    mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.location = (0, 100)
    mul.inputs['Factor'].default_value = 1.0
    L(base.outputs[0], mul.inputs[6]); L(mr.outputs['Result'], mul.inputs[7])
    L(mul.outputs[2], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = 0.5
    try:
        b.inputs['Subsurface Weight'].default_value = 0.12
        b.inputs['Subsurface Radius'].default_value = (0.006, 0.0025, 0.0015)
        b.inputs['Subsurface Scale'].default_value = 1.0
    except KeyError:
        pass
    bmp = nt.nodes.new('ShaderNodeBump'); bmp.inputs['Strength'].default_value = 0.08; bmp.location = (200, -250)
    nz2 = nt.nodes.new('ShaderNodeTexNoise'); nz2.inputs['Scale'].default_value = 900.0; nz2.location = (-100, -300)
    L(att.outputs['Vector'], nz2.inputs['Vector']); L(nz2.outputs['Fac'], bmp.inputs['Height'])
    L(bmp.outputs['Normal'], b.inputs['Normal'])
    L(b.outputs['BSDF'], out.inputs['Surface'])
    return m


# ---------------------------------------------------------------- head (r1 critic defect 1, Face decision 2026-12-15)
# A new semi-realistic head. Its surface is a signed-distance field (smooth unions of ellipsoids and capsules: skull,
# face mass, jaw, chin, cheekbones, brow ridge, nose, lips, eyeballs in sockets, ears), sampled by casting a ray
# from a point inside the head for every vertex of a cube-sphere whose directions are packed towards the face.
# Proportions: head height (chin to vertex) 0.245 m = 1/8 of the 1.98 m figure (ref 2: about 7.8 heads; the r1 head was
# 0.33 m, 6 heads); eye line at half the head height; width 0.152 m, length 0.20 m (proposed, by eye from ref 2/3).
import numpy as np

HEAD_RAY_C = np.array([0.0, 0.0, 1.78])


def _ell(p, c, r):
    q = (p - np.array(c)) / np.array(r)
    k0 = np.linalg.norm(q, axis=-1)
    k1 = np.linalg.norm(q / np.array(r), axis=-1)
    return k0 * (k0 - 1.0) / np.maximum(k1, 1e-9)


def _cap(p, a, b, r):
    a = np.array(a); b = np.array(b)
    pa = p - a; ba = b - a
    h = np.clip((pa @ ba) / (ba @ ba), 0, 1)
    if np.ndim(r) == 0:
        rr = r
    else:
        rr = r[0] + (r[1] - r[0]) * h
    return np.linalg.norm(pa - np.outer(h, ba), axis=-1) - rr


def _smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def _smax(a, b, k):
    return -_smin(-a, -b, k)


HEAD_SHAPE = dict(
    cranium=((0.0, -0.012, 1.818), (0.076, 0.098, 0.092)),
    face=((0.0, 0.032, 1.752), (0.064, 0.07, 0.082)),
    jaw=((0.0, 0.018, 1.71), (0.061, 0.066, 0.04)),
    chin=((0.0, 0.074, 1.681), (0.024, 0.02, 0.019)),
    cheek=((0.05, 0.06, 1.762), (0.022, 0.022, 0.016)),
    brow=((0.047, 0.087, 1.806), 0.0115),
    eye=((0.0315, 0.0735, 1.787), 0.0122),
    socket=((0.031, 0.096, 1.789), (0.019, 0.016, 0.0125)),
    nose_a=(0.0, 0.1, 1.792), nose_b=(0.0, 0.121, 1.738), nose_r=(0.0075, 0.0095),
    nose_tip=((0.0, 0.117, 1.734), 0.0125), ala=((0.0135, 0.106, 1.73), 0.0095),
    lip_u=((0.0, 0.097, 1.709), (0.023, 0.0095, 0.0075)), lip_l=((0.0, 0.093, 1.696), (0.02, 0.0095, 0.0075)),
    mouth=((0.0, 0.104, 1.7025), (0.026, 0.006, 0.0018)),
    ear=((0.078, -0.012, 1.772), (0.011, 0.021, 0.03)),
)


def head_sdf(p):
    S = HEAD_SHAPE
    d = _ell(p, *S['cranium'])
    d = _smin(d, _ell(p, *S['face']), 0.03)
    d = _smin(d, _ell(p, *S['jaw']), 0.025)
    d = _smin(d, _ell(p, *S['chin']), 0.018)
    for sg in (1, -1):
        c, r = S['cheek']; d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), 0.03)
        c, r = S['ear']; d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), 0.008)
    (bx, by, bz), br = S['brow']
    d = _smin(d, _cap(p, (-bx, by, bz), (bx, by, bz), br), 0.02)
    # eye sockets carved under the brow, then the eyeballs (the painted iris sits on them)
    for sg in (1, -1):
        c, r = S['socket']; d = _smax(d, -_ell(p, (sg * c[0], c[1], c[2]), r), 0.008)
    for sg in (1, -1):
        c, r = S['eye']; d = _smin(d, np.linalg.norm(p - np.array((sg * c[0], c[1], c[2])), axis=-1) - r, 0.004)
    d = _smin(d, _cap(p, S['nose_a'], S['nose_b'], S['nose_r']), 0.012)
    c, r = S['nose_tip']; d = _smin(d, np.linalg.norm(p - np.array(c), axis=-1) - r, 0.008)
    for sg in (1, -1):
        c, r = S['ala']; d = _smin(d, np.linalg.norm(p - np.array((sg * c[0], c[1], c[2])), axis=-1) - r, 0.006)
    d = _smin(d, _ell(p, *S['lip_u']), 0.008)
    d = _smin(d, _ell(p, *S['lip_l']), 0.008)
    d = _smax(d, -_ell(p, *S['mouth']), 0.002)
    return d


def cube_sphere_dirs(N, pack=1.35):
    """unit directions of a cube-sphere (6 x N x N quads), remapped so the angle from +Y (the face) is compressed:
    more vertices on the face, fewer on the back of the head"""
    verts = {}; faces = []
    idx = []

    def vid(key, p):
        if key not in verts:
            verts[key] = (len(verts), p)
        return verts[key][0]
    axes = [((1, 0, 0), (0, 1, 0), (0, 0, 1)), ((-1, 0, 0), (0, 0, 1), (0, 1, 0)), ((0, 1, 0), (0, 0, 1), (1, 0, 0)),
            ((0, -1, 0), (1, 0, 0), (0, 0, 1)), ((0, 0, 1), (1, 0, 0), (0, 1, 0)), ((0, 0, -1), (0, 1, 0), (1, 0, 0))]
    for n, u, v in axes:
        n, u, v = np.array(n), np.array(u), np.array(v)
        grid = {}
        for i in range(N + 1):
            for j in range(N + 1):
                a = -1 + 2 * i / N; b = -1 + 2 * j / N
                p = n + u * a + v * b
                key = tuple(np.round(p, 6))
                grid[i, j] = vid(key, p)
        for i in range(N):
            for j in range(N):
                faces.append((grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1]))
    P = np.zeros((len(verts), 3))
    for k, (i, p) in verts.items():
        P[i] = p
    P /= np.linalg.norm(P, axis=1, keepdims=True)
    # pack towards +Y
    th = np.arccos(np.clip(P[:, 1], -1, 1))
    th2 = math.pi * (th / math.pi) ** pack
    s = np.sin(th) ; s[s < 1e-9] = 1e-9
    xz = P[:, [0, 2]] / s[:, None]
    P2 = np.column_stack([xz[:, 0] * np.sin(th2), np.cos(th2), xz[:, 1] * np.sin(th2)])
    # fix face winding so normals point outward
    out = []
    for f in faces:
        a, b, c = P2[f[0]], P2[f[1]], P2[f[2]]
        nrm = np.cross(b - a, c - a)
        out.append(f if nrm @ (a + b + c) > 0 else tuple(reversed(f)))
    return P2, out


def ray_surface(dirs, sdf, c0=HEAD_RAY_C, tmax=0.2, steps=500):
    """outermost zero of sdf along each ray c0 + t*d"""
    ts = np.linspace(0.002, tmax, steps)
    pts = c0[None, None, :] + dirs[:, None, :] * ts[None, :, None]
    d = sdf(pts.reshape(-1, 3)).reshape(len(dirs), steps)
    inside = d < 0
    last = steps - 1 - np.argmax(inside[:, ::-1], axis=1)       # last inside sample
    t0 = ts[last]; t1 = ts[np.minimum(last + 1, steps - 1)]
    for _ in range(25):
        tm = 0.5 * (t0 + t1)
        dm = sdf(c0[None, :] + dirs * tm[:, None])
        ins = dm < 0
        t0 = np.where(ins, tm, t0); t1 = np.where(ins, t1, tm)
    return c0[None, :] + dirs * (0.5 * (t0 + t1))[:, None]


def build_head_mesh(N=20, pack=1.35):
    dirs, faces = cube_sphere_dirs(N, pack)
    P = ray_surface(dirs, head_sdf)
    bm = bmesh.new()
    vs = [bm.verts.new(Vector(p)) for p in P]
    for f in faces:
        try:
            bm.faces.new([vs[i] for i in f])
        except ValueError:
            pass
    # drop the faces under the jaw and inside the neck (hidden; the neck tube closes it)
    kill = [f for f in bm.faces if all((v.co.z < 1.70 and v.co.y < 0.035 and math.hypot(v.co.x, v.co.y + 0.015) < 0.055)
                                       for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


NECK = [   # z, centre y, half-width, half-depth (r1 critic: neck about 15 % thicker than r1's 0.051 m half-width)
    (1.53, -0.012, 0.064, 0.064), (1.58, -0.014, 0.061, 0.062), (1.63, -0.016, 0.059, 0.059), (1.67, -0.017, 0.057, 0.058),
    (1.71, -0.02, 0.056, 0.057), (1.745, -0.024, 0.052, 0.054)]


def neck_weights(z):
    if z > 1.695:
        return {'Head': 1.0}
    if z > 1.64:
        a = smooth01((z - 1.64) / 0.055)
        return {'Head': a, 'neck_01': 1 - a}
    if z > 1.58:
        a = smooth01((z - 1.58) / 0.06)
        return {'neck_01': a, 'spine_03': 1 - a}
    return {'spine_03': 1.0}


def build_head2(N=20):
    """KN_14_Head (head + neck, Skin); deletes the r1 head and neck faces from KN_00_Base"""
    for nme in ('KN_14_Head',):
        o = bpy.data.objects.get(nme)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    bm = build_head_mesh(N)
    W = {v: ({'Head': 1.0}) for v in bm.verts}
    # neck: an open tube from inside the gi to inside the skull (the sternocleidomastoid V: front a little flatter)
    n = 24; rings = []
    for z, cy, rx, ry in NECK:
        ring = []
        for k in range(n):
            a = 2 * math.pi * k / n
            y = cy + ry * math.cos(a) * (0.92 if math.cos(a) > 0 else 1.0)
            v = bm.verts.new(Vector((rx * math.sin(a), y, z))); W[v] = neck_weights(z); ring.append(v)
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(n):
            f = bm.faces.new((r0[k], r0[(k + 1) % n], r1[(k + 1) % n], r1[k]))
            c = f.calc_center_median()
            if f.normal.dot(c - Vector((0, -0.016, c.z))) < 0:
                f.normal_flip()
    wl = [W[v] for v in bm.verts]
    ob = finish2('KN_14_Head', bm, wl, ['Skin'])
    return ob


def strip_base_head():
    """delete the r1 egg head and the thin neck from KN_00_Base (every face whose vertices are all in the head/neck
    region); the arms and hands stay"""
    o = bpy.data.objects['KN_00_Base']
    bm = bmesh.new(); bm.from_mesh(o.data)
    mw = o.matrix_world
    kill = [f for f in bm.faces if all(((mw @ v.co).z > 1.55 and abs((mw @ v.co).x) < 0.12) for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.to_mesh(o.data); bm.free(); o.data.update()
    set_rest_attr(o)
    return len(kill)


# r2 head iteration 2: shorter, lower nose (East Asian profile, ref 3); the neck is part of the field, so the jaw and
# the nape blend into it; vertices come from latitude rows (rays from inside the skull) above the jaw and from
# horizontal rays off the neck axis below it, so the rows run along the eyes and the mouth.
HEAD_SHAPE.update(
    nose_a=(0.0, 0.097, 1.792), nose_b=(0.0, 0.112, 1.74), nose_r=(0.0068, 0.0092),
    nose_tip=((0.0, 0.11, 1.736), 0.0122), ala=((0.0138, 0.1, 1.731), 0.0098),
)
NECK_CAP = ((0.0, -0.014, 1.50), (0.0, -0.024, 1.70), 0.058)


def head_sdf2(p):
    d = head_sdf(p)
    a, b, r = NECK_CAP
    return _smin(d, _cap(p, a, b, r), 0.022)


ELEV = [86, 80, 73, 66, 59, 52, 46, 40, 35, 30, 26, 22, 18, 14.5, 11, 8, 5, 2, -1, -4, -7.5, -11, -14.5, -18, -21.5,
        -25, -28.5, -32, -35.5, -39, -42.5, -46, -50]
CYL_Z = [1.668, 1.656, 1.642, 1.625, 1.60, 1.57, 1.54, 1.515]


def lon_angles(n, pack=1.45):
    u = np.linspace(-1, 1, n, endpoint=False) + 1.0 / n
    return np.pi * np.sign(u) * np.abs(u) ** pack


def build_head_mesh2(n_lon=64):
    phis = lon_angles(n_lon)
    rows = []
    for e in ELEV:
        er = math.radians(e)
        dirs = np.column_stack([np.sin(phis) * math.cos(er), np.cos(phis) * math.cos(er), np.full(n_lon, math.sin(er))])
        rows.append(ray_surface(dirs, head_sdf2, c0=HEAD_RAY_C, tmax=0.2))
    for z in CYL_Z:
        c = np.array([0.0, -0.018, z])
        dirs = np.column_stack([np.sin(phis), np.cos(phis), np.zeros(n_lon)])
        rows.append(ray_surface(dirs, head_sdf2, c0=c, tmax=0.2))
    bm = bmesh.new()
    vr = [[bm.verts.new(Vector(p)) for p in row] for row in rows]
    top = bm.verts.new(Vector(ray_surface(np.array([[0.0, 0.0, 1.0]]), head_sdf2)[0]))
    for k in range(n_lon):
        bm.faces.new((top, vr[0][(k + 1) % n_lon], vr[0][k]))
    for r0, r1 in zip(vr, vr[1:]):
        for k in range(n_lon):
            bm.faces.new((r0[k], r0[(k + 1) % n_lon], r1[(k + 1) % n_lon], r1[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    c = Vector((0, -0.01, 1.7))
    out = sum((f.normal.dot(f.calc_center_median() - c) > 0) for f in bm.faces)
    if out < len(bm.faces) / 2:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm


def head_weights(p):
    if p.z > 1.70 or (p.y > 0.03 and p.z > 1.645):
        return {'Head': 1.0}
    return neck_weights(p.z)


def build_head2(n_lon=64):
    o = bpy.data.objects.get('KN_14_Head')
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
    bm = build_head_mesh2(n_lon)
    wl = [head_weights(v.co) for v in bm.verts]
    return finish2('KN_14_Head', bm, wl, ['Skin'])
HEAD_SHAPE.update(
    socket=((0.031, 0.093, 1.79), (0.018, 0.013, 0.011)),
    eye=((0.0315, 0.0745, 1.787), 0.012),
    brow=((0.044, 0.085, 1.805), 0.0105),
    cheek=((0.05, 0.058, 1.758), (0.024, 0.02, 0.018)),
)


# ---------------------------------------------------------------- face overlay + painted face (r1 critic defect 1)
# KN_13_FaceTex is rebuilt on the new head: a copy of the head's front faces, lifted 1.2 mm, with a straight front
# projection into face.png (FACE_BOX). face.png is painted here with numpy (no AI image, no download): realistic-size
# almond eyes with lids and a brown iris, straight thick brows, a lip line and lip tint, and soft skin-tone variation
# (cheek warmth, under-eye shade, stubble shadow). The soft variation is painted at alpha <= 0.4 on purpose: Blender
# blends it, Unity's alpha cut-out drops it (no hard edges), and only the features at alpha 1 reach the toon shader.
FACE_BOX = dict(x0=-0.11, z0=1.64, size=0.22)
FACE_RES = 2048          # = the r1 face.png size (the image datablock keeps its size)
TEX = TOOLS + r"\face.png"


def build_facetex2(lift=0.0012):
    head = bpy.data.objects['KN_14_Head']
    old = bpy.data.objects.get('KN_13_FaceTex')
    if old:
        me_old = old.data
        bpy.data.objects.remove(old, do_unlink=True)
    bm = bmesh.new(); bm.from_mesh(head.data); bm.normal_update()
    mw = RIG.matrix_world
    keep = set()
    for f in bm.faces:
        c = mw @ f.calc_center_median()
        n = (mw.to_3x3() @ f.normal).normalized()
        if n.dot(c - Vector((0, -0.01, 1.77))) < 0:
            n = -n
        if c.y > 0.02 and n.y > 0.2 and 1.655 < c.z < 1.83 and abs(c.x) < 0.08:   # up to the band (r2: tris)
            keep.add(f)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.normal_update()
    hc = RIG.matrix_world.inverted() @ Vector((0, -0.01, 1.77))
    for v in bm.verts:
        nv = v.normal if v.normal.dot(v.co - hc) > 0 else -v.normal
        v.co = v.co + nv * lift
    me = bpy.data.meshes.new('KN_13_FaceTex'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('KN_13_FaceTex', me)
    col().objects.link(ob); ob.parent = RIG; ob.matrix_parent_inverse = Matrix.Identity(4)
    me.materials.append(bpy.data.materials["KN_FaceTex"])
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    uv = me.uv_layers.new(name="UVMap").data
    B = FACE_BOX
    for p in me.polygons:
        p.use_smooth = True
        for li in p.loop_indices:
            c = mw @ me.vertices[me.loops[li].vertex_index].co
            uv[li].uv = ((c.x - B['x0']) / B['size'], (c.z - B['z0']) / B['size'])
    g = ob.vertex_groups.new(name='Head'); g.add(list(range(len(me.vertices))), 1.0, 'REPLACE')
    md = ob.modifiers.new('Armature', 'ARMATURE'); md.object = RIG
    set_rest_attr(ob)
    return ob


def _grid():
    B = FACE_BOX; n = FACE_RES
    s = (np.arange(n) + 0.5) / n * B['size']
    X = B['x0'] + s[None, :]
    Z = B['z0'] + s[:, None]
    return np.broadcast_to(X, (n, n)), np.broadcast_to(Z, (n, n))


def _over(img, rgb, a):
    """alpha-over a colour with per-pixel alpha a onto img (straight alpha, RGBA float, linear)"""
    a = np.clip(a, 0, 1)[..., None]
    rgb = np.array(rgb, dtype=np.float32)
    out_a = a + img[..., 3:4] * (1 - a)
    num = rgb * a + img[..., :3] * img[..., 3:4] * (1 - a)
    img[..., :3] = np.where(out_a > 1e-6, num / np.maximum(out_a, 1e-6), img[..., :3])
    img[..., 3:4] = out_a


def _soft(d, w):
    """1 inside (d < 0), 0 outside, smooth over w metres"""
    return np.clip(0.5 - d / w, 0, 1)


def _lin3(h):
    return tuple(srgb_to_lin(c) for c in hex_rgb(h))


def paint_face(path=TEX):
    X, Z = _grid()
    n = FACE_RES
    img = np.zeros((n, n, 4), dtype=np.float32)
    rng = np.random.default_rng(7)
    skin = _lin3(SKIN_HEX)
    # --- soft skin variation (alpha <= 0.4: Blender only)
    def blob(cx, cz, rx, rz):
        return np.exp(-(((X - cx) / rx) ** 2 + ((Z - cz) / rz) ** 2))
    for sg in (1, -1):
        _over(img, _lin3('c4806c'), 0.28 * blob(sg * 0.045, 1.752, 0.022, 0.016))          # cheek warmth
        _over(img, _lin3('8c6a5c'), 0.30 * blob(sg * 0.031, 1.776, 0.016, 0.006))          # under-eye shade
        _over(img, _lin3('8a6656'), 0.22 * blob(sg * 0.012, 1.79, 0.006, 0.012))           # inner socket
    beard = (blob(0, 1.705, 0.032, 0.012) + blob(0, 1.678, 0.03, 0.016) + 0.7 * blob(0.05, 1.69, 0.018, 0.03)
             + 0.7 * blob(-0.05, 1.69, 0.018, 0.03))
    speck = rng.random((n, n)).astype(np.float32)
    _over(img, _lin3('6e5c52'), np.clip(0.3 * beard, 0, 0.32) * (0.6 + 0.4 * speck))     # stubble shadow
    _over(img, _lin3('d2a48a'), 0.18 * blob(0, 1.835, 0.05, 0.02))                       # forehead highlight tone
    # --- lips (tint soft, the line at full alpha)
    u = X / 0.0235
    lipline = 1.7025 - 0.0012 * u ** 2
    upper = (np.abs(u) < 1) & (Z > lipline) & (Z < 1.7025 + 0.0068 * np.sqrt(np.clip(1 - u ** 2, 0, 1)) + 0.0012 * np.exp(-(X / 0.004) ** 2))
    lower = (Z < lipline) & (Z > 1.7025 - 0.0085 * np.sqrt(np.clip(1 - (X / 0.021) ** 2, 0, 1)))
    _over(img, _lin3('9a5e52'), 0.38 * upper.astype(np.float32))
    _over(img, _lin3('a86a5c'), 0.32 * lower.astype(np.float32))
    dl = np.abs(Z - lipline) - 0.0006 * np.clip(1 - np.abs(u) ** 4, 0.25, 1)
    _over(img, _lin3('4a2c26'), _soft(dl, 0.0005) * (np.abs(u) < 1.08))
    # --- eyes: almond opening (outer corner a little higher), sclera, iris, pupil, lid lines, crease
    for sg in (1, -1):
        xc, zc, w = sg * 0.0315, 1.787, 0.0275
        t = (X - xc) * sg / (w / 2)                                   # -1 inner corner .. +1 outer corner
        tilt = 0.0011 * t                                              # outer corner up
        inside_t = np.clip(1 - t ** 2, 0, 1)
        z_up = zc + tilt + 0.0056 * inside_t ** 0.75 * (1 + 0.12 * t)
        z_lo = zc + tilt - 0.0036 * inside_t ** 0.95
        opening = (np.abs(t) < 1) & (Z < z_up) & (Z > z_lo)
        op = opening.astype(np.float32)
        # sclera: warm off-white, darker towards the corners and under the upper lid
        shade = 0.55 + 0.45 * np.clip(1 - np.abs(t) ** 2, 0, 1)
        sclera = np.stack([np.full_like(X, c) for c in _lin3('c8bcb0')], -1) * shade[..., None]
        a = op[..., None]
        img[..., :3] = img[..., :3] * (1 - a) + sclera * a
        img[..., 3] = np.maximum(img[..., 3], op)
        r = np.hypot(X - (xc - sg * 0.0006), Z - (zc + 0.0006))
        iris = op * _soft(r - 0.0054, 0.0004)
        ir = np.clip(r / 0.0054, 0, 1)
        icol = np.stack([np.full_like(X, c) for c in _lin3('4a2e1e')], -1) * (1.15 - 0.55 * ir[..., None])
        img[..., :3] = img[..., :3] * (1 - iris[..., None]) + icol * iris[..., None]
        _over(img, _lin3('0c0806'), op * _soft(r - 0.0021, 0.0003))                       # pupil
        _over(img, _lin3('2a1a12'), op * _soft(np.abs(r - 0.0052) - 0.0004, 0.0003) * 0.8)  # limbal ring
        hl = np.hypot(X - (xc - sg * 0.0018), Z - (zc + 0.0024))
        _over(img, _lin3('f4ece4'), op * _soft(hl - 0.0009, 0.0003) * 0.9)                # catch light
        # shadow of the upper lid on the eyeball
        _over(img, _lin3('3a2820'), op * np.clip(1 - (z_up - Z) / 0.0022, 0, 1) * 0.55)
        # upper lash line (thicker to the outer corner), lower lid line, lid crease
        th = 0.0007 + 0.0006 * np.clip(t, 0, 1)
        _over(img, _lin3('1a120e'), _soft(np.abs(Z - z_up) - th, 0.00035) * (np.abs(t) < 1.06))
        _over(img, _lin3('5e4034'), _soft(np.abs(Z - z_lo) - 0.00035, 0.0003) * (np.abs(t) < 0.95) * 0.85)
        z_cr = z_up + 0.0022 + 0.0006 * inside_t
        _over(img, _lin3('7a5a4c'), _soft(np.abs(Z - z_cr) - 0.0003, 0.0004) * (np.abs(t) < 0.8) * 0.45)
        # brow: straight, thick at the head, thinning to the tail, a little hair texture
        bx0, bx1 = 0.013, 0.053
        tb = np.clip((X * sg - bx0) / (bx1 - bx0), -0.2, 1.2)
        zb = 1.8045 + 0.0035 * np.sin(np.pi * np.clip(tb, 0, 1) * 0.8) - 0.003 * np.clip(tb - 0.75, 0, 1) * 4
        hb = 0.0036 * (1 - 0.6 * np.clip(tb, 0, 1)) + 0.0004
        db = np.abs(Z - zb) - hb
        inb = (tb > 0) & (tb < 1)
        hair = 0.75 + 0.25 * rng.random((n, n)).astype(np.float32)
        _over(img, _lin3('1c1714'), _soft(db, 0.0007) * inb * hair)
    # nostril shade under the nose tip (soft)
    for sg in (1, -1):
        _over(img, _lin3('5a3a30'), 0.5 * np.exp(-(((X - sg * 0.0085) / 0.0035) ** 2 + ((Z - 1.7255) / 0.0018) ** 2)))
    # to sRGB for the PNG (Blender saves float pixels of a byte image as sRGB-encoded bytes after conversion)
    im = bpy.data.images.get('face.png')
    if im is None:
        im = bpy.data.images.new('face.png', n, n, alpha=True)
    if im.size[0] != n:
        im.scale(n, n)
    im.colorspace_settings.name = 'sRGB'
    rgb = np.clip(img[..., :3], 0, 1)
    srgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * rgb ** (1 / 2.4) - 0.055)
    out = np.concatenate([srgb, img[..., 3:4]], -1).astype(np.float32)
    im.pixels.foreach_set(out.ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    im.filepath = path; im.reload()
    return path


_build_head2_raw = build_head2


def build_head2(n_lon=64):
    """build_head2 + outward winding (the lat-long rows come out inward; Unity culls back faces)"""
    ob = _build_head2_raw(n_lon)
    me = ob.data
    c = Vector((0, -0.01, 1.75))
    mw = RIG.matrix_world
    out = sum(1 for p in me.polygons if (mw.to_3x3() @ p.normal).dot((mw @ p.center) - c) > 0)
    if out < len(me.polygons) / 2:
        me.flip_normals(); me.update()
    return ob


# r2 head iteration 3: a broader face and a squarer jaw (ref 3; the iteration-2 face read long and narrow)
HEAD_SHAPE.update(
    face=((0.0, 0.03, 1.752), (0.069, 0.07, 0.082)),
    jaw=((0.0, 0.016, 1.712), (0.064, 0.066, 0.042)),
    jaw_angle=((0.054, -0.004, 1.708), (0.014, 0.022, 0.02)),
    cheek=((0.052, 0.056, 1.76), (0.026, 0.022, 0.018)),
    chin=((0.0, 0.074, 1.681), (0.027, 0.02, 0.019)),
)
_head_sdf_v2 = head_sdf


def head_sdf(p):
    d = _head_sdf_v2(p)
    c, r = HEAD_SHAPE['jaw_angle']
    for sg in (1, -1):
        d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), 0.025)
    return d


# ---------------------------------------------------------------- hair, bun, loose strands (r1 critic defects 5, 8)
# The r1 hair (cap, locks, low ponytail, tie) is replaced: the hair is combed back from a hairline into a loose bun at the
# crown (ref 3), so the long low ponytail (a Kenshin cue) is gone. Cap: the head's own faces inside the hairline,
# pushed out 8-14 mm with ridges that run to the bun (combed strands). Bun about 8 cm across (critic: about 10 cm;
# ref 3 by eye is smaller), a few loose ends, and 2-3 loose strands at each temple.
HEAD_C2 = Vector((0.0, -0.01, 1.80))
BUN_C = Vector((0.0, -0.058, 1.93))
HAIRLINE = [(0, 1.862), (30, 1.857), (45, 1.842), (60, 1.818), (70, 1.782), (80, 1.776), (88, 1.812), (110, 1.815),
            (125, 1.768), (150, 1.712), (180, 1.70)]


def hairline_z(p):
    th = abs(math.degrees(math.atan2(p.x, p.y)))
    for (a0, z0), (a1, z1) in zip(HAIRLINE, HAIRLINE[1:]):
        if a0 <= th <= a1:
            return lerp(z0, z1, smooth01((th - a0) / (a1 - a0)))
    return HAIRLINE[-1][1]


def hair_offset(p):
    """thickness of the hair above the scalp: 8 mm at the hairline, 14 mm on top; ridges converge on the bun"""
    above = p.z - hairline_z(p)
    base = 0.0015 + 0.0065 * smooth01(above / 0.012) + 0.006 * smooth01(above / 0.06)   # tucks to the scalp at the hairline
    A = (BUN_C - HEAD_C2).normalized()
    v = p - HEAD_C2
    v = v - A * v.dot(A)
    if v.length < 1e-6:
        return base
    ref = A.cross(Vector((1, 0, 0))).normalized()
    psi = math.atan2(v.normalized().dot(A.cross(ref)), v.normalized().dot(ref))
    ridge = 0.0022 * (0.5 + 0.5 * math.cos(psi * 34)) * smooth01(above / 0.01)
    return base + ridge


def build_hair_cap():
    head = bpy.data.objects['KN_14_Head']
    mw = RIG.matrix_world
    bm = bmesh.new(); bm.from_mesh(head.data)
    for v in bm.verts:
        v.co = mw @ v.co
    bm.normal_update()
    keep = [f for f in bm.faces if all(v.co.z > hairline_z(v.co) for v in f.verts) and
            all(v.co.y < 0.06 or v.co.z > 1.84 for v in f.verts)]
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in set(keep)], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.normal_update()
    for v in bm.verts:
        n = v.normal if v.normal.dot(v.co - HEAD_C2) > 0 else -v.normal
        v.co = v.co + n * hair_offset(v.co)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.dot(f.calc_center_median() - HEAD_C2) < 0:
            f.normal_flip()
    return bm


def build_bun(bm):
    """a loose bun: four twisted lobes coiled round the crown point, a short base, and loose ends that stick out"""
    lobes = [((0.0, 0.0, 0.012), (0.034, 0.03, 0.026), 0), ((0.016, -0.012, 0.026), (0.026, 0.024, 0.022), 40),
             ((-0.014, 0.008, 0.03), (0.024, 0.022, 0.02), -30), ((0.0, -0.004, 0.044), (0.018, 0.018, 0.016), 15)]
    for (dx, dy, dz), (rx, ry, rz), rot in lobes:
        m = (Matrix.Translation(BUN_C + Vector((dx, dy, dz))) @ Matrix.Rotation(math.radians(rot), 4, 'Z') @
             Matrix.Rotation(math.radians(-20), 4, 'X') @ Matrix.Diagonal((rx, ry, rz, 1)))
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0, matrix=m)
    # gathered base where the combed hair meets the bun
    base = Matrix.Translation(BUN_C + Vector((0, 0.008, -0.012))) @ Matrix.Rotation(math.radians(-25), 4, 'X') @ \
        Matrix.Diagonal((0.028, 0.026, 0.014, 1))
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0, matrix=base)
    # loose ends out of the top and back of the bun (ref 3: messy, a few pointed tufts)
    ends = [((0.0, -0.01, 0.055), (0.012, -0.03, 0.085), 0.016), ((0.01, -0.025, 0.045), (0.035, -0.06, 0.06), 0.013),
            ((-0.012, -0.022, 0.048), (-0.038, -0.052, 0.07), 0.012), ((0.0, -0.03, 0.03), (0.006, -0.07, 0.02), 0.014),
            ((0.015, 0.0, 0.05), (0.04, 0.012, 0.075), 0.01)]
    for a, b, w in ends:
        A = BUN_C + Vector(a); B = BUN_C + Vector(b)
        pts = catmull([A, A.lerp(B, 0.5) + Vector((0, 0, 0.006)), B], 6)
        lens_tube(bm, pts, [w * (1 - i / 5) ** 0.8 for i in range(6)], [w * 0.5 * (1 - i / 5) ** 0.8 for i in range(6)],
                  lambda p, i: (p - BUN_C).normalized(), sides=5, tip=True, root_cap=True)


STRANDS = {   # loose strands: control points, root width (m); his right = +x
    'temple_r1': ([(0.062, 0.062, 1.86), (0.074, 0.07, 1.82), (0.079, 0.062, 1.775), (0.077, 0.055, 1.735)], 0.011),
    'temple_r2': ([(0.068, 0.045, 1.855), (0.081, 0.05, 1.81), (0.085, 0.04, 1.765)], 0.009),
    'temple_l1': ([(-0.062, 0.062, 1.86), (-0.075, 0.068, 1.818), (-0.08, 0.06, 1.77), (-0.078, 0.052, 1.728)], 0.011),
    'temple_l2': ([(-0.068, 0.045, 1.855), (-0.082, 0.048, 1.806), (-0.086, 0.04, 1.77)], 0.008),
    'front_1': ([(0.018, 0.09, 1.885), (0.026, 0.104, 1.858), (0.03, 0.104, 1.826), (0.034, 0.1, 1.81)], 0.007),
    'front_2': ([(-0.03, 0.088, 1.882), (-0.036, 0.1, 1.852), (-0.044, 0.097, 1.826)], 0.006),
}


def build_strands(bm, bvh):
    for key, (ctrl, w0) in STRANDS.items():
        pts = catmull([Vector(c) for c in ctrl], 9)
        pts = [push_out(p, bvh, 0.0025, HEAD_C2) for p in pts]
        widths = [w0 * (1 - i / 8) ** 0.7 for i in range(9)]
        lens_tube(bm, pts, widths, [w * 0.35 for w in widths], lambda p, i: (p - HEAD_C2).normalized(), sides=5,
                  tip=True, root_cap=True)


def build_hair2():
    for nme in ('KN_01_Hair', 'KN_01_HairLocks', 'KN_02_Ponytail', 'KN_02_Tie', 'KN_01_Hair2'):
        o = bpy.data.objects.get(nme)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    bm = build_hair_cap()
    build_bun(bm)
    head = bpy.data.objects['KN_14_Head']
    mw = RIG.matrix_world
    verts = [mw @ v.co for v in head.data.vertices]
    bvh = BVHTree.FromPolygons(verts, [list(p.vertices) for p in head.data.polygons])
    build_strands(bm, bvh)
    for v in bm.verts:
        v.co = RIG.matrix_world.inverted() @ v.co if False else v.co
    wl = [{'Head': 1.0} for _ in bm.verts]
    ob = finish2("KN_01_Hair", bm, wl, ["Ronin_Hair"])
    return ob


# ---------------------------------------------------------------- headband (hachimaki), r1 critic defect 4
# A flat cloth band 4.5 cm wide on the hair: its lower edge 1.8-2 cm above the brows at the front (critic: about
# 1.5 cm), lower at the back; every edge point is ray-cast onto the outermost of hair and head and set 2.5 mm off it,
# so it sits on the hair instead of floating. Knot at the back, two tails of about 20 and 16 cm on the hair_tail chain.
HB_W, HB_GAP, HB_T = 0.045, 0.0025, 0.004
HB_Z_FRONT, HB_Z_BACK = 1.824, 1.792       # lower edge


def build_headband3(n=64):
    o = bpy.data.objects.get('KN_03_Hachimaki')
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
    bvh = bvh_eval(['KN_01_Hair', 'KN_14_Head'])
    bm = bmesh.new()
    rows = []
    for zf in (0.0, 0.5, 1.0):
        row = []
        for i in range(n):
            th = 2 * math.pi * i / n
            zb = lerp(HB_Z_BACK, HB_Z_FRONT, 0.5 + 0.5 * math.cos(th))
            z = zb + HB_W * zf
            d = Vector((math.sin(th), math.cos(th), 0.0))
            c = Vector((0, -0.01, z))
            h = surf_point(bvh, c + d * 0.1, c)
            p = (h[0] + h[1] * HB_GAP) if h else c + d * 0.1
            row.append(p)
        rows.append(row)
    # the band is a ruled strip: smooth the radius around the head, and keep the top edge no closer than the bottom
    for r in range(3):
        for _ in range(2):
            rows[r] = [(rows[r][i - 1] + 2 * rows[r][i] + rows[r][(i + 1) % n]) / 4 for i in range(n)]
    outer = []
    for i in range(n):
        ring = []
        for r in range(3):
            ring.append(rows[r][i])
        outer.append(ring)
    vs = [[bm.verts.new(p) for p in ring] for ring in outer]
    for i in range(n):
        a, b = vs[i], vs[(i + 1) % n]
        for r in range(2):
            bm.faces.new((a[r], b[r], b[r + 1], a[r + 1]))
    back = (outer[n // 2][0] + outer[n // 2][2]) / 2
    # knot: two flattened lobes
    for dx, s in ((-0.016, 1.0), (0.014, 0.85)):
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.02 * s,   # r2: 1 (tris budget)
                                   matrix=Matrix.Translation(back + Vector((dx, -0.012, 0.0))) @ Matrix.Diagonal((1.2, 0.6, 0.8, 1)))
    for sx, L in ((1, 0.2), (-1, 0.16)):
        ctrl = [back + Vector((0.008 * sx, -0.016, -0.008)), back + Vector((0.02 * sx, -0.03, -0.06)),
                back + Vector((0.03 * sx, -0.038, -0.06 - L * 0.55)), back + Vector((0.036 * sx, -0.04, -0.06 - L))]
        pts = catmull(ctrl, 9)
        ws = [0.04 - 0.006 * i / 8 for i in range(9)]
        ribbon(bm, pts, ws, [0.003] * 9, lambda p, i: Vector((sx, 0.25, 0)).normalized())
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.calc_center_median().z > back.z - 0.03 and f.normal.dot(f.calc_center_median() - Vector((0, -0.01, f.calc_center_median().z))) < 0:
            f.normal_flip()
    wl = [({'Head': 1.0} if v.co.z > back.z - 0.025 else chain_weights(v.co, TAIL_BONES)) for v in bm.verts]
    ob = finish2('KN_03_Hachimaki', bm, wl, ['Ronin_Cloth'])
    s = ob.modifiers.new('Solidify', 'SOLIDIFY'); s.thickness = HB_T; s.offset = 1.0; s.use_rim = True
    return ob


# r2 hair/face iteration: bun lower and further back (crown-back, ref 3), thinner loose strands, no spikes over the
# band; leaner cheeks and jaw angle (the iteration-3 face read puffy)
BUN_C = Vector((0.0, -0.072, 1.912))
HAIRLINE[-3:] = [(125, 1.76), (150, 1.70), (180, 1.685)]
STRANDS = {
    'temple_r1': ([(0.064, 0.06, 1.85), (0.075, 0.066, 1.815), (0.079, 0.06, 1.775), (0.076, 0.056, 1.742)], 0.0075),
    'temple_r2': ([(0.07, 0.045, 1.848), (0.081, 0.048, 1.81), (0.084, 0.04, 1.772)], 0.006),
    'temple_l1': ([(-0.064, 0.06, 1.85), (-0.076, 0.065, 1.812), (-0.08, 0.058, 1.772), (-0.077, 0.052, 1.738)], 0.0075),
    'temple_l2': ([(-0.07, 0.045, 1.848), (-0.082, 0.046, 1.806), (-0.085, 0.04, 1.775)], 0.006),
    'temple_l3': ([(-0.058, 0.07, 1.852), (-0.066, 0.078, 1.82), (-0.07, 0.074, 1.795)], 0.005),
}
HEAD_SHAPE.update(
    face=((0.0, 0.03, 1.752), (0.066, 0.07, 0.082)),
    jaw_angle=((0.052, -0.006, 1.708), (0.011, 0.018, 0.017)),
    cheek=((0.05, 0.054, 1.762), (0.024, 0.02, 0.016)),
)


# ---------------------------------------------------------------- feet: tabi + rope waraji (r1 critic defect 7)
# ref 1 (red): off-white tabi in rope waraji; ref 2 (blue): bare feet in waraji. Tabi are used (one material less, no
# toes to model). The tabi bottom sits exactly on the top of the sole (z = WJ_T), the sole on the floor (z = 0).
WJ_T = 0.015                 # sole thickness 1.5 cm (critic)
FOOT = [  # y, top z, half-width, (x offset of the section centre towards the inside)
    (-0.078, 0.07, 0.03, 0.0), (-0.06, 0.1, 0.038, 0.0), (-0.03, 0.112, 0.042, 0.0), (0.01, 0.1, 0.045, 0.002),
    (0.06, 0.08, 0.048, 0.004), (0.11, 0.062, 0.05, 0.006), (0.155, 0.05, 0.05, 0.006), (0.19, 0.042, 0.046, 0.006),
    (0.212, 0.036, 0.036, 0.008), (0.222, 0.03, 0.022, 0.01)]


def _se(u, k=3.0):
    return math.copysign(abs(u) ** (2 / k), u)


def foot_weights(p, sd):
    ft, bl, cf = 'foot_' + sd, 'ball_' + sd, 'calf_' + sd
    if p.z > 0.11:
        a = smooth01((p.z - 0.11) / 0.06)
        return {cf: a, ft: 1 - a}
    b = smooth01((p.y - 0.095) / 0.05)
    return {ft: 1 - b, bl: b}


def build_feet2():
    for o in [o for o in bpy.data.objects if o.name.startswith(('KN_12_Tabi', 'KN_12_Zori', 'KN_12_Waraji'))]:
        bpy.data.objects.remove(o, do_unlink=True)
    for sd, sg in (('r', 1), ('l', -1)):
        cx = sg * 0.089
        # --- tabi: lofted foot + ankle tube
        bm = bmesh.new(); W = []
        n = 18; rings = []
        for y, zt, hw, xin in FOOT:
            ring = []
            zc = (zt + WJ_T) / 2; hz = (zt - WJ_T) / 2
            for k in range(n):
                a = 2 * math.pi * k / n
                x = cx - sg * xin + hw * _se(math.sin(a))
                z = zc + hz * _se(math.cos(a), 2.4)
                z = max(z, WJ_T)
                # split-toe groove between the big toe and the others (top front)
                if y > 0.17 and z > WJ_T + 0.01:
                    g = math.exp(-((x - (cx - sg * 0.012)) / 0.006) ** 2)
                    z -= 0.008 * g * smooth01((y - 0.17) / 0.03)
                v = bm.verts.new(Vector((x, y, z))); ring.append(v); W.append(foot_weights(v.co, sd))
            rings.append(ring)
        for r0, r1 in zip(rings, rings[1:]):
            for k in range(n):
                bm.faces.new((r0[k], r0[(k + 1) % n], r1[(k + 1) % n], r1[k]))
        bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
        tube = []
        for z, r in ((0.06, 0.036), (0.1, 0.04), (0.14, 0.043), (0.18, 0.046)):
            ring = []
            for k in range(n):
                a = 2 * math.pi * k / n
                v = bm.verts.new(Vector((cx + r * math.sin(a), -0.038 + r * 1.05 * math.cos(a), z)))
                ring.append(v); W.append(foot_weights(v.co, sd))
            tube.append(ring)
        for r0, r1 in zip(tube, tube[1:]):
            for k in range(n):
                bm.faces.new((r0[k], r0[(k + 1) % n], r1[(k + 1) % n], r1[k]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        ob = finish2('KN_12_Tabi' + sd.upper(), bm, W, ['Ronin_Cloth'])
        # --- waraji: rope sole + straps
        bm = bmesh.new(); W = []
        m = 28; ring_b = []; ring_t = []
        for k in range(m):
            a = 2 * math.pi * k / m
            y = 0.072 + 0.158 * _se(math.cos(a), 3.2)
            x = cx - sg * 0.004 + 0.058 * _se(math.sin(a), 3.2) * (0.88 if math.cos(a) < 0 else 1.0)
            vb = bm.verts.new(Vector((x, y, 0.0))); vt = bm.verts.new(Vector((x, y, WJ_T)))
            ring_b.append(vb); ring_t.append(vt)
            W.append(foot_weights(vb.co, sd)); W.append(foot_weights(vt.co, sd))
        for k in range(m):
            bm.faces.new((ring_b[k], ring_b[(k + 1) % m], ring_t[(k + 1) % m], ring_t[k]))
        bm.faces.new(list(reversed(ring_b))); bm.faces.new(ring_t)
        # straps (rope, r 4 mm): toe cord between the toes up to the instep, two side loops, the tie round the ankle
        P = lambda dx, y, z: Vector((cx + sg * dx, y, z))
        cords = [
            [P(-0.012, 0.19, WJ_T), P(-0.012, 0.175, 0.04), P(0.0, 0.12, 0.066), P(0.0, 0.06, 0.088)],
            [P(-0.05, 0.03, WJ_T), P(-0.048, 0.04, 0.06), P(-0.02, 0.05, 0.09), P(0.0, 0.06, 0.092)],
            [P(0.052, 0.03, WJ_T), P(0.05, 0.04, 0.06), P(0.02, 0.05, 0.09), P(0.0, 0.06, 0.092)],
            [P(0.0, 0.06, 0.092), P(0.046, 0.0, 0.11), P(0.03, -0.075, 0.105), P(-0.03, -0.075, 0.105),
             P(-0.046, 0.0, 0.11), P(0.0, 0.06, 0.092)],
            [P(-0.036, -0.07, WJ_T), P(-0.04, -0.075, 0.06), P(-0.03, -0.077, 0.1)],
            [P(0.036, -0.07, WJ_T), P(0.04, -0.075, 0.06), P(0.03, -0.077, 0.1)],
        ]
        for c in cords:
            pts = catmull(c, 3 * len(c))
            rings_c = lens_tube(bm, pts, [0.008] * len(pts), [0.007] * len(pts),
                                lambda p, i: Vector((0, 0, 1)), sides=5, tip=False, root_cap=True)
            for rr in rings_c:
                for v in rr:
                    W.append(foot_weights(v.co, sd) if v.co.z < 0.11 else {'foot_' + sd: 1.0})
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        finish2('KN_12_Waraji' + sd.upper(), bm, W, ['Ronin_Straw'])
    return True


_build_head_mesh2_raw = build_head_mesh2


def build_head_mesh2(n_lon=64):
    """+ one light smoothing pass (the ray-cast surface has small ripples where the field's pieces blend)"""
    bm = _build_head_mesh2_raw(n_lon)
    for _ in range(2):
        bmesh.ops.smooth_vert(bm, verts=bm.verts, factor=0.35, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    return bm


def build_bun(bm):
    """r2 iteration: a looser bun: two large overlapping coils, the gathered base, and three short loose ends"""
    lobes = [((0.0, 0.0, 0.014), (0.036, 0.032, 0.026), 0, -25), ((0.008, -0.006, 0.032), (0.028, 0.025, 0.02), 35, -15)]
    for (dx, dy, dz), (rx, ry, rz), rz_, rx_ in lobes:
        m = (Matrix.Translation(BUN_C + Vector((dx, dy, dz))) @ Matrix.Rotation(math.radians(rz_), 4, 'Z') @
             Matrix.Rotation(math.radians(rx_), 4, 'X') @ Matrix.Diagonal((rx, ry, rz, 1)))
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0, matrix=m)
    base = Matrix.Translation(BUN_C + Vector((0, 0.01, -0.012))) @ Matrix.Rotation(math.radians(-25), 4, 'X') @ \
        Matrix.Diagonal((0.03, 0.028, 0.014, 1))
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0, matrix=base)
    ends = [((0.004, -0.018, 0.045), (0.016, -0.05, 0.062), 0.014), ((-0.012, -0.02, 0.04), (-0.034, -0.045, 0.05), 0.011),
            ((0.014, -0.012, 0.036), (0.04, -0.026, 0.046), 0.01)]
    for a, b, w in ends:
        A = BUN_C + Vector(a); B = BUN_C + Vector(b)
        pts = catmull([A, A.lerp(B, 0.5) + Vector((0, 0, 0.004)), B], 6)
        lens_tube(bm, pts, [w * (1 - i / 5) ** 0.8 for i in range(6)], [w * 0.4 * (1 - i / 5) ** 0.8 for i in range(6)],
                  lambda p, i: (p - BUN_C).normalized(), sides=5, tip=True, root_cap=True)


STRANDS = {
    'temple_r1': ([(0.066, 0.058, 1.85), (0.077, 0.062, 1.815), (0.08, 0.057, 1.778), (0.077, 0.054, 1.745)], 0.006),
    'temple_r2': ([(0.072, 0.044, 1.848), (0.082, 0.046, 1.81), (0.084, 0.04, 1.78)], 0.005),
    'temple_l1': ([(-0.066, 0.058, 1.85), (-0.078, 0.061, 1.812), (-0.081, 0.055, 1.775), (-0.078, 0.05, 1.742)], 0.006),
    'temple_l2': ([(-0.072, 0.044, 1.848), (-0.083, 0.045, 1.806), (-0.085, 0.04, 1.778)], 0.005),
}


# ---------------------------------------------------------------- saya (r1 critic defect 8)
# The clips key the 'scabbard' bone so that the saya hung straight down between the legs in every pose. The saya is
# re-parented to the 'pelvis' bone (bones and clips unchanged; Unity finds it by the name "Saya"), with its mouth through
# the obi at the front-left hip, pointing back 18 deg outward and 35 deg below horizontal (critic: 30-40; ref 2 side).
SAYA_MOUTH = Vector((-0.155, 0.125, 1.05))
SAYA_PITCH, SAYA_YAW = 35.0, 18.0


def fix_saya():
    s = bpy.data.objects['Saya']
    pp = RIG.data.pose_position
    RIG.data.pose_position = 'REST'; bpy.context.view_layer.update()
    old = s.matrix_world.copy()
    h = Vector((-math.sin(math.radians(SAYA_YAW)), -math.cos(math.radians(SAYA_YAW)), 0.0))
    d = h * math.cos(math.radians(SAYA_PITCH)) + Vector((0, 0, -math.sin(math.radians(SAYA_PITCH))))
    z = d.normalized()
    x0 = old.to_3x3() @ Vector((1, 0, 0))
    x = (x0 - z * x0.dot(z)).normalized()
    y = z.cross(x).normalized()
    R = Matrix((x, y, z)).transposed()
    new = Matrix.Translation(SAYA_MOUTH) @ R.to_4x4()
    s.parent = RIG; s.parent_type = 'BONE'; s.parent_bone = 'pelvis'
    bpy.context.view_layer.update()
    s.matrix_world = new
    bpy.context.view_layer.update()
    RIG.data.pose_position = pp; bpy.context.view_layer.update()
    return tuple(z)


def fix_saya_idle(set_pose, idle_pose):
    """r2 iteration: the clips hold the pelvis about 15 deg more upright than the rest pose, so a saya set at 35 deg in
    rest hangs at about 50 deg in play. Set the angle in the idle pose instead (35 deg below horizontal, 18 deg outward
    from straight back of the hips); the mouth keeps its place on the obi. Needs review_renders.set_pose."""
    s = bpy.data.objects['Saya']
    saved = {pb.name: (pb.rotation_mode, tuple(pb.location), tuple(pb.rotation_quaternion), tuple(pb.rotation_euler),
                       tuple(pb.scale)) for pb in RIG.pose.bones}
    ad = RIG.animation_data
    act = ad.action if ad else None
    set_pose(*idle_pose)
    pel = RIG.matrix_world @ RIG.pose.bones['pelvis'].matrix
    f = pel.to_3x3() @ Vector((0, 0, 1)); f.z = 0; f.normalize()
    up = Vector((0, 0, 1)); left = up.cross(f)
    h = -f * math.cos(math.radians(SAYA_YAW)) + left * math.sin(math.radians(SAYA_YAW))
    z = (h * math.cos(math.radians(SAYA_PITCH)) - up * math.sin(math.radians(SAYA_PITCH))).normalized()
    old = s.matrix_world.copy()
    x0 = old.to_3x3() @ Vector((1, 0, 0))
    x = (x0 - z * x0.dot(z)).normalized(); y = z.cross(x).normalized()
    s.matrix_world = Matrix.Translation(old.translation) @ Matrix((x, y, z)).transposed().to_4x4()
    bpy.context.view_layer.update()
    for pb in RIG.pose.bones:
        m, l, q, e, sc = saved[pb.name]
        pb.rotation_mode = m; pb.location = l; pb.rotation_quaternion = q; pb.rotation_euler = e; pb.scale = sc
    if ad:
        ad.action = act
    bpy.context.view_layer.update()
    return tuple(z)


# ---------------------------------------------------------------- sleeves (r1 critic minor 10): 8 cm shorter
# The r1 sleeve table is compressed from 0.115..0.56 m to 0.115..0.48 m along the T-pose arm, so the rolled cuff
# ends above the elbow (ref 2: rolled to mid upper arm); the base mesh's own arm shows below it.
def build_sleeves2():
    global SLEEVE
    src = [(0.115, 0.098, 0.084, 0.0), (0.17, 0.094, 0.083, 0.004), (0.23, 0.09, 0.081, 0.012), (0.30, 0.087, 0.079, 0.018),
           (0.37, 0.083, 0.076, 0.018), (0.43, 0.077, 0.072, 0.012), (0.48, 0.07, 0.066, 0.006), (0.515, 0.066, 0.063, 0.0),
           (0.535, 0.069, 0.066, 0.0), (0.55, 0.066, 0.063, 0.0), (0.56, 0.06, 0.058, 0.0)]
    k = (0.48 - 0.115) / (0.56 - 0.115)
    SLEEVE = [(0.115 + (x - 0.115) * k, rz, ry, sag) for x, rz, ry, sag in src]
    out = []
    for sd in ('r', 'l'):
        ob = build_sleeve(sd)
        palette_to_final(ob)
        out.append(ob)
    return out


def build_all_r2():
    """everything round 2 changed, in order. Run in a copy of Ronin2_r1.blend saved as Ronin2_r2.blend.
    face.png is repainted by paint_face(); the r1 image is kept as tools/face_r1.png."""
    exec(open(TOOLS + r"\review_renders.py").read(), globals())      # set_pose, pose_table for fix_saya_idle
    build_materials(); skin_material(); convert_all()
    build_hakama2(); build_tasuki2()
    strip_base_head(); build_head2(); build_facetex2(); paint_face()
    build_hair2(); build_headband3()
    build_feet2(); build_sleeves2()
    fix_saya(); fix_saya_idle(set_pose, pose_table()['idle'])
    set_export_colours()
    for n in ('KN_00_Base', 'KN_08_ForearmR', 'KN_08_ForearmL'):
        set_rest_attr(bpy.data.objects[n])


# r2 iteration: the bun sits at the back of the crown (ref 3), lower and flatter, instead of a ball stack on top
BUN_C = Vector((0.0, -0.088, 1.895))

_paint_face_raw = paint_face


def paint_face(path=TEX):
    """+ the soft (alpha < 0.45) skin variation fades out before the overlay's edge, so the edge never shows"""
    p = _paint_face_raw(path)
    im = bpy.data.images['face.png']
    n = im.size[0]
    a = np.empty(n * n * 4, dtype=np.float32); im.pixels.foreach_get(a); a = a.reshape(n, n, 4)
    B = FACE_BOX
    s = (np.arange(n) + 0.5) / n * B['size']
    X = (B['x0'] + s)[None, :]; Z = (B['z0'] + s)[:, None]
    m = (np.clip((0.07 - np.abs(X)) / 0.015, 0, 1) * np.clip((1.822 - Z) / 0.012, 0, 1) *
         np.clip((Z - 1.66) / 0.008, 0, 1))
    soft = a[..., 3] < 0.45
    a[..., 3] = np.where(soft, a[..., 3] * m, a[..., 3])
    im.pixels.foreach_set(a.ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save(); im.reload()
    return p


def build_hair_cap():
    """r2 iteration: faces with ANY vertex above the hairline; the vertices below it are snapped up onto the hairline
    on the scalp (ray from the head axis at the hairline height), so the hair edge follows the hairline curve instead
    of the face grid (the face-based cut left a staircase behind the ears)"""
    head = bpy.data.objects['KN_14_Head']
    mw = RIG.matrix_world
    verts = [mw @ v.co for v in head.data.vertices]
    hbvh = BVHTree.FromPolygons(verts, [list(p.vertices) for p in head.data.polygons])
    bm = bmesh.new(); bm.from_mesh(head.data)
    for v in bm.verts:
        v.co = mw @ v.co
    bm.normal_update()
    keep = set(f for f in bm.faces if any(v.co.z > hairline_z(v.co) for v in f.verts) and
               all(v.co.y < 0.075 or v.co.z > 1.84 for v in f.verts))
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.normal_update()
    for v in bm.verts:
        zh = hairline_z(v.co)
        if v.co.z < zh:
            c = Vector((0, -0.012, zh))
            d = Vector((v.co.x, v.co.y + 0.012, 0)).normalized()
            hit = hbvh.ray_cast(c + d * 0.3, -d, 0.3)
            if hit[0] is not None:
                v.co = hit[0]
    bm.normal_update()
    for v in bm.verts:
        n = v.normal if v.normal.dot(v.co - HEAD_C2) > 0 else -v.normal
        v.co = v.co + n * hair_offset(v.co)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.dot(f.calc_center_median() - HEAD_C2) < 0:
            f.normal_flip()
    return bm


STRANDS = {   # one short loose strand at each temple, close to the skin, ending in front of the ear (no long strands
              # over the cheek: their shadow lines read like scratches or a scar)
    'temple_r1': ([(0.066, 0.056, 1.848), (0.077, 0.058, 1.818), (0.08, 0.052, 1.79), (0.079, 0.046, 1.77)], 0.006),
    'temple_l1': ([(-0.066, 0.056, 1.848), (-0.078, 0.057, 1.815), (-0.081, 0.05, 1.787), (-0.08, 0.044, 1.768)], 0.006),
    'temple_l2': ([(-0.072, 0.04, 1.846), (-0.083, 0.041, 1.81), (-0.085, 0.036, 1.785)], 0.005),
}


def build_hair2():
    """r2 final: cap + bun in KN_01_Hair; the loose strands in KN_01_HairStrands, which casts no shadow in Blender
    (their thin shadow lines on the cheek read like scratches; Unity's toon shader is unaffected)"""
    for nme in ('KN_01_Hair', 'KN_01_HairLocks', 'KN_02_Ponytail', 'KN_02_Tie', 'KN_01_HairStrands'):
        o = bpy.data.objects.get(nme)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    bm = build_hair_cap()
    build_bun(bm)
    ob = finish2('KN_01_Hair', bm, [{'Head': 1.0} for _ in bm.verts], ['Ronin_Hair'])
    head = bpy.data.objects['KN_14_Head']
    mw = RIG.matrix_world
    bvh = BVHTree.FromPolygons([mw @ v.co for v in head.data.vertices], [list(p.vertices) for p in head.data.polygons])
    bm = bmesh.new()
    build_strands(bm, bvh)
    st = finish2('KN_01_HairStrands', bm, [{'Head': 1.0} for _ in bm.verts], ['Ronin_Hair'])
    st.visible_shadow = False
    return ob
# r2 iteration: from the 3/4 review camera the saya tip showed between the legs; turn it further out (30 deg from
# straight back) and a little flatter (30 deg below horizontal, the low end of the critic's 30-40)
SAYA_PITCH, SAYA_YAW = 30.0, 30.0


def set_export_colours():
    """the FBX exporter writes the Principled 'Base Color' socket's own value when it is fed by procedural nodes, not
    the node colour; so every r2 material also stores its Unity colour (sRGB numbers) there, and in diffuse_color"""
    out = {}
    for name in list(MAT) + ['Skin']:
        m = bpy.data.materials.get(name)
        if not m:
            continue
        rgba = tuple(m.node_tree.nodes['BASE'].outputs[0].default_value)
        b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        b.inputs['Base Color'].default_value = rgba
        m.diffuse_color = rgba
        out[name] = '%02x%02x%02x' % tuple(int(round(c * 255)) for c in rgba[:3])
    return out
