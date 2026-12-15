# Round 4 (art loop, 2026-12-15): UVs and baked textures for the r4 meshes.
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r4_bake.py").read(), ns)
#   ns['unwrap4'](); ns['bake4'](); ns['finals4']()
# Executes r3_bake.py first; same five materials, texture names and channel layout as r3 (BaseColor sRGB; Normal
# OpenGL Y+; Mask linear R metallic, G AO, B 0, A smoothness), written to textures_r4\.
# Source materials: r3's make_final_materials() replaced the procedural materials Skin, Armor_Gi, Ronin_Cloth and
# Ronin_Hair in place, and Ronin_Hakama / Ronin_Straw had no users left, so the r4 file appends the r2 procedural
# materials from Ronin2_r2.blend as SRC_Skin, SRC_Armor_Gi, SRC_Ronin_Cloth, SRC_Ronin_Hair, SRC_Ronin_Hakama and
# SRC_Ronin_Straw (fake users; never exported). Ronin_Props (katana + saya) is not re-baked: the r3 per-face source
# materials are gone, the props did not change, so its three r3 textures are copied to textures_r4.
import bpy, os, math, shutil
import numpy as np
from mathutils import Vector

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r3_bake.py").read())
OUT = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r4"
OUT_R3 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r3"
BAKE_GROUPS = ('Skin', 'Armor_Gi', 'Ronin_Cloth', 'Ronin_Hair')

# ---------------------------------------------------------------- r4 material values (r3 critic N2, N3, N4, r2-8)
HAKAMA_HEX = '4d5664'   # r3 '262b38' (V 56) -> V 100 (1.8x) in ref 2's measured hakama hue (lit patch 2c3039, ref 4 2c3138);
                        # the first r4 try '4c5670' (2x per channel) read saturated denim blue in Blender (critic N2; proposed)
HAKAMA_ROUGH = 0.80     # smoothness 0.2 (critic N2: matte cotton; proposed)
WEAVE_SCALE = 560.0     # r2/r3 160 (thread period about 2 mm = 1.5 hakama texels -> moire/ribbing); 3.5x finer (critic
                        # N3: 3-4x). It is finer than a texel, so the normal bake is supersampled (NORMAL_SAMPLES) and
                        # the weave averages into a fine grain instead of aliasing into ribs
NORMAL_SAMPLES = 16
SLUB_BUMP = 0.8         # irregular slub bump (critic N3, ref 3): long thin noise along the warp, added to the weave height
GI_SLUB = (0.93, 1.04)  # r2/r3 0.86-1.10: steadier gi value so the team colour reads as one mid value (critic N4; proposed)
TABI_HEX = '3b3f4c'     # r3 'c2b59a' beige: dark navy tabi so the pale rope straps read as sandal straps (critic r2-8,
                        # r3 list 5: darker tabi; proposed)
HAKAMA_PARTS = ('KN_10_Hakama', 'KN_11_KoshiIta', 'KN_09_Himo', 'KN_09_Bow')
STRAW_PARTS = ('KN_12_WarajiR', 'KN_12_WarajiL')
TABI_PARTS = ('KN_12_TabiR', 'KN_12_TabiL')


def src_name(o, final):
    if final == 'Ronin_Cloth':
        if o.name in HAKAMA_PARTS:
            return 'Ronin_Hakama'
        if o.name in STRAW_PARTS:
            return 'Ronin_Straw'
        if o.name in TABI_PARTS:
            return 'Tabi'
    return final


def _nodes(nt, kind):
    return [n for n in nt.nodes if n.type == kind]


def make_source4(kind):
    base_mat = bpy.data.materials['SRC_' + ('Ronin_Cloth' if kind == 'Tabi' else kind)]
    c = base_mat.copy(); c.name = 'BK4_' + kind
    nt = c.node_tree; L = nt.links.new
    b = _principled(nt)
    base = nt.nodes.get('BASE')
    hexes = {'Armor_Gi': GI_GREY, 'Ronin_Hakama': HAKAMA_HEX, 'Tabi': TABI_HEX}
    if kind in hexes:
        base.outputs[0].default_value = hexlin(hexes[kind])
    elif base is not None:
        v = base.outputs[0].default_value
        base.outputs[0].default_value = tuple(lin(x) for x in v[:3]) + (1.0,)
    # finer weave on every cloth source (the two crossed BANDS waves of r2's cloth_material)
    for w in _nodes(nt, 'TEX_WAVE'):
        if w.wave_type == 'BANDS' and abs(w.inputs['Scale'].default_value - 160.0) < 1e-3:
            w.inputs['Scale'].default_value = WEAVE_SCALE
    if kind == 'Ronin_Hakama':
        for mr in _nodes(nt, 'MAP_RANGE'):
            if mr.outputs['Result'].is_linked and any(l.to_socket == b.inputs['Roughness'] for l in mr.outputs['Result'].links):
                mr.inputs['To Min'].default_value = HAKAMA_ROUGH - 0.05
                mr.inputs['To Max'].default_value = HAKAMA_ROUGH + 0.05
    if kind == 'Armor_Gi':
        for mr in _nodes(nt, 'MAP_RANGE'):
            if abs(mr.inputs['To Min'].default_value - 0.86) < 1e-3:
                mr.inputs['To Min'].default_value, mr.inputs['To Max'].default_value = GI_SLUB
    if kind in ('Ronin_Hakama', 'Armor_Gi', 'Ronin_Cloth', 'Tabi'):
        add_slub(nt)
    if kind == 'Skin':
        add_face_paint(nt, b)
    if kind == 'Ronin_Hair':
        add_hair_strands(nt, b)
    if kind in ('Ronin_Hakama', 'Armor_Gi'):
        add_folds(nt, kind)
    em = nt.nodes.new('ShaderNodeEmission'); em.name = 'BK_EMIT'
    return c


def add_slub(nt):
    """slub: thicker/thinner yarn sections, a noise stretched along the vertical warp (about 2 cm long, 1.5 mm wide),
    added to the weave bump height (proposed)"""
    L = nt.links.new
    bumps = _nodes(nt, 'BUMP')
    if not bumps:
        return
    bump = bumps[0]
    h = bump.inputs['Height'].links[0].from_socket
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = 'rest_pos'
    sc = nt.nodes.new('ShaderNodeVectorMath'); sc.operation = 'MULTIPLY'
    sc.inputs[1].default_value = (500.0, 500.0, 40.0); L(att.outputs['Vector'], sc.inputs[0])
    nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 1.0
    nz.inputs['Detail'].default_value = 2.0; L(sc.outputs[0], nz.inputs['Vector'])
    m = nt.nodes.new('ShaderNodeMath'); m.operation = 'MULTIPLY_ADD'
    L(nz.outputs['Fac'], m.inputs[0]); m.inputs[1].default_value = SLUB_BUMP; L(h, m.inputs[2])
    L(m.outputs[0], bump.inputs['Height'])


# ---------------------------------------------------------------- UVs (all four baked groups; the props keep theirs)
def unwrap4():
    global GROUPS
    keep = dict(GROUPS)
    try:
        GROUPS = {g: keep[g] for g in BAKE_GROUPS}
        return unwrap_all()
    finally:
        GROUPS = keep


# ---------------------------------------------------------------- bake
def bake4(ao_samples=128, margin=8):
    S = bpy.context.scene
    objs = [o for o in char_objects() if o.name not in ('Katana', 'Saya')]
    saved = dict(engine=S.render.engine, pp=RIG.data.pose_position,
                 hide={o.name: o.hide_render for o in S.objects},
                 mats={o.name: [m for m in o.data.materials] for o in objs})
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = 'OPTIX'; prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == 'OPTIX'
    S.render.engine = 'CYCLES'; S.cycles.device = 'GPU'
    S.render.bake.margin = margin; S.render.bake.margin_type = 'EXTEND'
    S.render.bake.use_selected_to_active = False; S.render.bake.target = 'IMAGE_TEXTURES'
    ao_dist = S.world.light_settings.distance
    S.world.light_settings.distance = AO_DIST
    RIG.data.pose_position = 'REST'
    solid = []
    for o in objs + [bpy.data.objects['Katana'], bpy.data.objects['Saya']]:
        for md in o.modifiers:
            if md.type == 'SOLIDIFY' and md.show_render:
                md.show_render = False; md.show_viewport = False; solid.append(md)
    keep = {o.name for o in objs}
    for o in S.objects:
        if o.name not in keep:
            o.hide_render = True
    bpy.context.view_layer.update()
    srcs = {}
    grp_of = {}
    for o in objs:
        for i, m in enumerate(o.data.materials):
            if m is None or m.name not in BAKE_GROUPS:
                continue
            kind = src_name(o, m.name)
            if kind not in srcs:
                srcs[kind] = make_source4(kind); grp_of[kind] = m.name
            o.data.materials[i] = srcs[kind]
    images = {}
    try:
        for pass_name in PASSES:
            imgs = {g: _image(g, pass_name, GROUPS[g][0]) for g in BAKE_GROUPS}
            images[pass_name] = imgs
            for kind, c in srcs.items():
                _route(c, pass_name)
                nt = c.node_tree
                node = nt.nodes.get('BK_TARGET') or nt.nodes.new('ShaderNodeTexImage')
                node.name = 'BK_TARGET'; node.image = imgs[grp_of[kind]]
                nt.nodes.active = node
            for o in bpy.context.view_layer.objects:
                o.select_set(False)
            for o in objs:
                o.hide_set(False); o.select_set(True)
            bpy.context.view_layer.objects.active = objs[0]
            if pass_name == 'ao':
                S.cycles.samples = ao_samples
                bpy.ops.object.bake(type='AO')
            elif pass_name == 'normal':
                S.cycles.samples = NORMAL_SAMPLES
                bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', normal_r='POS_X', normal_g='POS_Y',
                                    normal_b='POS_Z')
            else:
                S.cycles.samples = 4 if pass_name == 'albedo' else 1
                bpy.ops.object.bake(type='EMIT')
    finally:
        for o in objs:
            for i, m in enumerate(saved['mats'][o.name]):
                o.data.materials[i] = m
        for md in solid:
            md.show_render = True; md.show_viewport = True
        for n, h in saved['hide'].items():
            if n in S.objects:
                S.objects[n].hide_render = h
        RIG.data.pose_position = saved['pp']
        S.world.light_settings.distance = ao_dist
        S.render.engine = saved['engine']
        for c in srcs.values():
            bpy.data.materials.remove(c)
    return write_textures4(images)


def write_textures4(images):
    os.makedirs(OUT, exist_ok=True)
    files = {}; stats = {}
    for g in BAKE_GROUPS:
        size = GROUPS[g][0]
        alb = _px(images['albedo'][g]); alb[..., 3] = 1.0
        files[g + '_BaseColor'] = _save(g + '_BaseColor', alb, 'sRGB', size)
        nrm = _px(images['normal'][g]); nrm[..., 3] = 1.0
        files[g + '_Normal'] = _save(g + '_Normal', nrm, 'Non-Color', size)
        ao = _px(images['ao'][g])[..., 0]
        ro = _px(images['rough'][g])[..., 0]
        me = _px(images['metal'][g])[..., 0]
        mask = np.stack([me, ao, np.zeros_like(ao), 1.0 - ro], axis=-1)
        files[g + '_Mask'] = _save(g + '_Mask', mask, 'Non-Color', size)
        stats[g] = {'ao_mean': round(float(ao.mean()), 3), 'smooth_mean': round(float((1 - ro).mean()), 3)}
    for p in images.values():
        for im in p.values():
            bpy.data.images.remove(im)
    for suf in ('BaseColor', 'Normal', 'Mask'):
        n = 'Ronin_Props_%s.png' % suf
        shutil.copyfile(os.path.join(OUT_R3, n), os.path.join(OUT, n))
        files['Ronin_Props_' + suf] = os.path.join(OUT, n)
    return {'files': files, 'stats': stats}


def finals4():
    """point the five final materials at textures_r4 (same node set-up as r3's final_material)"""
    out = {}
    for g in GROUPS:
        m = final_material(g)
        out[g] = [n.image.filepath for n in m.node_tree.nodes if n.type == 'TEX_IMAGE']
    return out


def finals4():
    """point the five final materials at textures_r4: the image datablocks loaded from textures_r3 are re-pointed
    (r3_bake._img reuses an image by file name), then the final materials are rebuilt as in r3"""
    for im in list(bpy.data.images):
        fp = bpy.path.abspath(im.filepath)
        if os.path.normcase(os.path.dirname(fp)) == os.path.normcase(OUT_R3):
            im.filepath = os.path.join(OUT, os.path.basename(fp)); im.reload()
    for im in [i for i in bpy.data.images if i.users == 0 and i.name.endswith(('_BaseColor', '_Normal', '_Mask'))]:
        bpy.data.images.remove(im)
    out = {}
    for g in GROUPS:
        m = final_material(g)
        out[g] = [bpy.path.abspath(n.image.filepath) for n in m.node_tree.nodes if n.type == 'TEX_IMAGE']
    return out
