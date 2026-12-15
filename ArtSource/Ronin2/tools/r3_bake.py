# Round 3 (art loop, 2026-12-15): UVs and baked PBR textures for URP Lit (loop.md "Shader decision").
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r3_bake.py").read(), ns)
#   ns['unwrap_all'](); ns['bake_all'](); ns['make_final_materials']()
# Materials after this step (5 in the FBX; r2 had 7 on the body + 8 on the katana and saya):
#   Skin        head, hands, arms              2048  (the painted face.png is baked into it; KN_13_FaceTex is hidden)
#   Armor_Gi    gi, lapels, collar, sleeves    2048  neutral near-white base colour: Unity multiplies it by giColor
#   Ronin_Cloth hakama, obi ties, koshi-ita, tasuki, headband, wraps, under-collar, tabi, waraji (atlas)   2048
#   Ronin_Hair  hair cap, bun, clumps          1024
#   Ronin_Props katana and saya (one atlas)    1024
# Texture sizes: the brief's 2048 body / 1024 others (proposed); the gi and cloth atlases are also 2048 because they
# cover most of the surface. Per material: <name>_BaseColor.png (sRGB, albedo, no lighting), <name>_Normal.png
# (tangent space, OpenGL Y+, Blender's default), <name>_Mask.png (linear: R metallic, G AO, B unused = 0,
# A smoothness = 1 - roughness). The source is the r2 procedural materials (weave, slub, wear, skin tone noise, face
# paint), evaluated on the rest-pose mesh with the Solidify modifiers off (so the inner shell, which shares the outer
# UVs, does not write into the texture).
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
OUT = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r3"
RIG = bpy.data.objects['SamuraiRig']
GROUPS = {   # final material: (size, source materials)
    'Skin': (2048, ('Skin',)),
    'Armor_Gi': (2048, ('Armor_Gi',)),
    'Ronin_Cloth': (2048, ('Ronin_Cloth', 'Ronin_Hakama', 'Ronin_Straw')),
    'Ronin_Hair': (1024, ('Ronin_Hair',)),
    'Ronin_Props': (1024, ('Katana_Blade', 'Katana_Ito', 'Katana_Same', 'Katana_Iron', 'Katana_Brass', 'Saya_Lacquer',
                           'Saya_Horn', 'Saya_Cord')),
}
SRC2GRP = {s: g for g, (_, ss) in GROUPS.items() for s in ss}
GI_GREY = 'f0f0f0'      # neutral gi base (sRGB 0.94, proposed): near white, Unity multiplies by giColor
TABI_HEX = 'c2b59a'     # unbleached beige tabi (r2 critic minor 8; proposed, by eye between ref 1 tabi and ref 2 rope)
FACE_BOX = dict(x0=-0.11, z0=1.64, size=0.22)
HEAD_SCALE = 2.2        # texel density of the head vs the rest of the skin atlas (face priority; proposed)
PASSES = ('albedo', 'rough', 'metal', 'ao', 'normal')
AO_DIST = 0.05         # AO ray length in m: contact occlusion only (proposed). Cycles' default 10 m, and a first try at 0.15 m, darkened whole hands and the head


def lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hexlin(h):
    return tuple(lin(int(h[i:i + 2], 16) / 255) for i in (0, 2, 4)) + (1.0,)


def char_objects():
    obs = [o for o in bpy.data.collections['Kenshin'].objects if o.type == 'MESH' and not o.hide_render
           and o.name != 'KN_13_FaceTex']
    return obs + [bpy.data.objects['Katana'], bpy.data.objects['Saya']]


# ---------------------------------------------------------------- UVs
def one_uv_layer(o):
    me = o.data
    keep = me.uv_layers.get('UVMap')
    for l in list(me.uv_layers):
        if l != keep:
            me.uv_layers.remove(l)
    if not me.uv_layers:
        me.uv_layers.new(name='UVMap')
    me.uv_layers.active = me.uv_layers['UVMap']


def head_cylinder_uv(o):
    """cylindrical projection round the vertical head axis (seam at the back of the head, under the hair)"""
    mw = RIG.matrix_world
    me = o.data
    uv = me.uv_layers['UVMap'].data
    for p in me.polygons:
        us = []
        for li in p.loop_indices:
            c = mw @ me.vertices[me.loops[li].vertex_index].co
            u = (math.atan2(c.x, c.y) / math.pi + 1) * 0.5        # 0.5 = the front of the face
            us.append([u * 0.6, c.z])                             # metres: head circumference about 0.6 m
        xs = [u for u, _ in us]
        if max(xs) - min(xs) > 0.3:                               # the face crosses the back seam
            us = [[u + 0.6 if u < 0.3 else u, v] for u, v in us]
        for li, (u, v) in zip(p.loop_indices, us):
            uv[li].uv = (u, v)


def _edit(objs):
    bpy.ops.object.mode_set(mode='OBJECT') if bpy.context.object and bpy.context.object.mode != 'OBJECT' else None
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.mode_set(mode='EDIT')


def _select_faces(objs, pred):
    """pred(obj, material_name, face) -> bool; sets the face selection of every object in edit mode"""
    # face select mode, and deselect everything before selecting, so a deselected neighbour of another material
    # does not deselect the shared vertices (which dropped a ring of arm faces from the first unwrap)
    bpy.context.scene.tool_settings.mesh_select_mode = (False, False, True)
    for o in objs:
        bm = bmesh.from_edit_mesh(o.data)
        for f in bm.faces:
            f.select_set(False)
        for f in bm.faces:
            m = o.data.materials[f.material_index] if f.material_index < len(o.data.materials) else None
            if pred(o, m.name if m else None, f):
                f.select_set(True)
        bmesh.update_edit_mesh(o.data)


def unwrap_all():
    objs = char_objects()
    for o in objs:
        one_uv_layer(o)
    head = bpy.data.objects['KN_14_Head']
    head_cylinder_uv(head)
    ts = bpy.context.scene.tool_settings
    ts.use_uv_select_sync = True
    report = {}
    for grp, (size, srcs) in GROUPS.items():
        gobjs = [o for o in objs if any(m and m.name in srcs for m in o.data.materials)]
        _edit(gobjs)
        # smart project everything of this group except the head (which keeps its cylinder map)
        _select_faces(gobjs, lambda o, m, f: m in srcs and o.name != 'KN_14_Head')
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.002, area_weight=0.0,
                                 correct_aspect=True, scale_to_bounds=False)
        _select_faces(gobjs, lambda o, m, f: m in srcs)
        bpy.ops.uv.average_islands_scale()
        if grp == 'Skin':
            bpy.ops.object.mode_set(mode='OBJECT')
            me = head.data; uv = me.uv_layers['UVMap'].data
            a = np.empty(len(uv) * 2, dtype=np.float32); uv.foreach_get('uv', a)
            a *= HEAD_SCALE; uv.foreach_set('uv', a)
            _edit(gobjs)
            _select_faces(gobjs, lambda o, m, f: m in srcs)
        bpy.ops.uv.pack_islands(rotate=True, scale=True, margin_method='FRACTION', margin=0.006)
        bpy.ops.object.mode_set(mode='OBJECT')
        report[grp] = [o.name for o in gobjs]
    return report


# ---------------------------------------------------------------- bake sources
def _principled(nt):
    return next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')


def _input_source(nt, sock):
    """(linked socket or None, default value)"""
    if sock.is_linked:
        return sock.links[0].from_socket, None
    return None, sock.default_value


def make_source(mat):
    """a copy of the material for baking: colours converted from the stored Unity sRGB numbers to linear (as
    review_renders does), the face paint, the gi in neutral grey, hair strands, cloth folds; plus an Emission node
    the scalar/colour passes are routed through and one image node per pass"""
    c = mat.copy(); c.name = 'BK_' + mat.name
    nt = c.node_tree; L = nt.links.new
    b = _principled(nt)
    base = nt.nodes.get('BASE')
    if base is not None:
        v = base.outputs[0].default_value
        if mat.name == 'Armor_Gi':
            base.outputs[0].default_value = hexlin(GI_GREY)
        else:
            base.outputs[0].default_value = tuple(lin(x) for x in v[:3]) + (1.0,)
    elif not b.inputs['Base Color'].is_linked:
        v = b.inputs['Base Color'].default_value
        b.inputs['Base Color'].default_value = tuple(lin(x) for x in v[:3]) + (1.0,)
    if mat.name == 'Skin':
        add_face_paint(nt, b)
    if mat.name == 'Ronin_Hair':
        add_hair_strands(nt, b)
    if mat.name in ('Ronin_Hakama', 'Armor_Gi'):
        add_folds(nt, mat.name)
    em = nt.nodes.new('ShaderNodeEmission'); em.name = 'BK_EMIT'
    return c


def add_face_paint(nt, b):
    """face.png (the r2 painted features and soft tone) projected from the front in rest-pose world x/z, as the old
    overlay KN_13_FaceTex did, mixed over the skin by its alpha; only on the front of the head (rest y > 0.02)"""
    L = nt.links.new
    src = b.inputs['Base Color'].links[0].from_socket
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = 'rest_pos'
    sep = nt.nodes.new('ShaderNodeSeparateXYZ'); L(att.outputs['Vector'], sep.inputs[0])
    B = FACE_BOX
    mu = nt.nodes.new('ShaderNodeMapRange'); mu.inputs['From Min'].default_value = B['x0']
    mu.inputs['From Max'].default_value = B['x0'] + B['size']; mu.clamp = False; L(sep.outputs['X'], mu.inputs['Value'])
    mv = nt.nodes.new('ShaderNodeMapRange'); mv.inputs['From Min'].default_value = B['z0']
    mv.inputs['From Max'].default_value = B['z0'] + B['size']; mv.clamp = False; L(sep.outputs['Z'], mv.inputs['Value'])
    comb = nt.nodes.new('ShaderNodeCombineXYZ'); L(mu.outputs['Result'], comb.inputs['X']); L(mv.outputs['Result'], comb.inputs['Y'])
    img = nt.nodes.new('ShaderNodeTexImage'); img.image = bpy.data.images['face.png']; img.extension = 'CLIP'
    img.name = 'FACE_PAINT'
    L(comb.outputs['Vector'], img.inputs['Vector'])
    my = nt.nodes.new('ShaderNodeMapRange'); my.inputs['From Min'].default_value = 0.015
    my.inputs['From Max'].default_value = 0.035; L(sep.outputs['Y'], my.inputs['Value'])
    fac = nt.nodes.new('ShaderNodeMath'); fac.operation = 'MULTIPLY'
    L(img.outputs['Alpha'], fac.inputs[0]); L(my.outputs['Result'], fac.inputs[1])
    mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'
    L(fac.outputs[0], mix.inputs['Factor']); L(src, mix.inputs[6]); L(img.outputs['Color'], mix.inputs[7])
    L(mix.outputs[2], b.inputs['Base Color'])


def add_hair_strands(nt, b):
    """strand streaks: noise stretched so it changes fast across x and slowly along y/z (the locks run front-to-back
    on top and down the back), as value variation of the base colour (0.65-1.35, proposed) and as bump"""
    L = nt.links.new
    base = nt.nodes['BASE']
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = 'rest_pos'
    sc = nt.nodes.new('ShaderNodeVectorMath'); sc.operation = 'MULTIPLY'
    sc.inputs[1].default_value = (420.0, 18.0, 18.0); L(att.outputs['Vector'], sc.inputs[0])
    nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 1.0
    nz.inputs['Detail'].default_value = 3.0; L(sc.outputs[0], nz.inputs['Vector'])
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs['To Min'].default_value = 0.65; mr.inputs['To Max'].default_value = 1.35
    L(nz.outputs['Fac'], mr.inputs['Value'])
    mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'
    mul.inputs['Factor'].default_value = 1.0
    L(base.outputs[0], mul.inputs[6]); L(mr.outputs['Result'], mul.inputs[7])
    L(mul.outputs[2], b.inputs['Base Color'])
    bp = nt.nodes.new('ShaderNodeBump'); bp.inputs['Strength'].default_value = 0.6
    bp.inputs['Distance'].default_value = 0.0008
    L(nz.outputs['Fac'], bp.inputs['Height']); L(bp.outputs['Normal'], b.inputs['Normal'])
    b.inputs['Roughness'].default_value = 0.6


def add_folds(nt, name):
    """broad cloth folds added to the weave bump: vertical drape folds on the hakama, soft horizontal compression folds
    on the gi (proposed; distorted wave bands in rest-pose space)"""
    L = nt.links.new
    bump = next(n for n in nt.nodes if n.type == 'BUMP')
    h = bump.inputs['Height'].links[0].from_socket
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = 'rest_pos'
    w = nt.nodes.new('ShaderNodeTexWave'); w.wave_type = 'BANDS'
    w.bands_direction = 'X' if name == 'Ronin_Hakama' else 'Z'
    w.inputs['Scale'].default_value = 9.0 if name == 'Ronin_Hakama' else 14.0
    w.inputs['Distortion'].default_value = 6.0; w.inputs['Detail'].default_value = 1.0
    L(att.outputs['Vector'], w.inputs['Vector'])
    m = nt.nodes.new('ShaderNodeMath'); m.operation = 'MULTIPLY_ADD'
    L(w.outputs['Fac'], m.inputs[0]); m.inputs[1].default_value = 6.0
    L(h, m.inputs[2])
    L(m.outputs[0], bump.inputs['Height'])


# ---------------------------------------------------------------- bake
def _route(c, pass_name):
    nt = c.node_tree; L = nt.links.new
    out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output)
    b = _principled(nt); em = nt.nodes['BK_EMIT']
    for l in list(em.inputs['Color'].links):
        nt.links.remove(l)
    if pass_name in ('ao', 'normal'):
        L(b.outputs['BSDF'], out.inputs['Surface'])
        return
    sock = {'albedo': 'Base Color', 'rough': 'Roughness', 'metal': 'Metallic'}[pass_name]
    s, v = _input_source(nt, b.inputs[sock])
    if s is not None:
        L(s, em.inputs['Color'])
    else:
        em.inputs['Color'].default_value = tuple(v) if sock == 'Base Color' else (v, v, v, 1.0)
    em.inputs['Strength'].default_value = 1.0
    L(em.outputs['Emission'], out.inputs['Surface'])


def _image(grp, pass_name, size):
    name = '%s_%s_bake' % (grp, pass_name)
    im = bpy.data.images.get(name)
    if im:
        bpy.data.images.remove(im)
    im = bpy.data.images.new(name, size, size, alpha=False, float_buffer=False)
    im.colorspace_settings.name = 'sRGB' if pass_name == 'albedo' else 'Non-Color'
    return im


def bake_all(ao_samples=128, margin=8):
    S = bpy.context.scene
    objs = char_objects()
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
    for o in objs:
        for md in o.modifiers:
            if md.type == 'SOLIDIFY' and md.show_render:
                md.show_render = False; md.show_viewport = False; solid.append(md)
    keep = {o.name for o in objs}
    for o in S.objects:
        if o.name not in keep:
            o.hide_render = True
    bpy.context.view_layer.update()
    # bake copies of every source material
    srcs = {}
    for o in objs:
        for i, m in enumerate(o.data.materials):
            if m is None or m.name not in SRC2GRP:
                continue
            if m.name not in srcs:
                srcs[m.name] = make_source(m)
            o.data.materials[i] = srcs[m.name]
    # tabi: own copy with the beige colour
    tabi = srcs['Ronin_Cloth'].copy(); tabi.name = 'BK_Tabi'
    tabi.node_tree.nodes['BASE'].outputs[0].default_value = hexlin(TABI_HEX)
    for n in ('KN_12_TabiR', 'KN_12_TabiL'):
        bpy.data.objects[n].data.materials[0] = tabi
    srcs['_tabi'] = tabi
    images = {}
    try:
        for pass_name in PASSES:
            imgs = {g: _image(g, pass_name, GROUPS[g][0]) for g in GROUPS}
            images[pass_name] = imgs
            for sname, c in srcs.items():
                grp = SRC2GRP['Ronin_Cloth' if sname == '_tabi' else sname]
                _route(c, pass_name)
                nt = c.node_tree
                node = nt.nodes.get('BK_TARGET') or nt.nodes.new('ShaderNodeTexImage')
                node.name = 'BK_TARGET'; node.image = imgs[grp]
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
                S.cycles.samples = 1
                bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', normal_r='POS_X', normal_g='POS_Y',
                                    normal_b='POS_Z')
            else:
                S.cycles.samples = 1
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
    return write_textures(images)


def _px(im):
    a = np.empty(im.size[0] * im.size[1] * 4, dtype=np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(im.size[1], im.size[0], 4)


def _save(name, arr, colorspace, size):
    im = bpy.data.images.get(name)
    if im:
        bpy.data.images.remove(im)
    im = bpy.data.images.new(name, size, size, alpha=True, float_buffer=False)
    im.colorspace_settings.name = colorspace
    im.alpha_mode = 'CHANNEL_PACKED'
    im.pixels.foreach_set(arr.astype(np.float32).ravel())
    path = os.path.join(OUT, name + '.png')
    im.filepath_raw = path; im.file_format = 'PNG'
    im.save()
    im.filepath = path; im.reload()
    return path


def write_textures(images):
    os.makedirs(OUT, exist_ok=True)
    files = {}
    stats = {}
    for g, (size, _) in GROUPS.items():
        alb = _px(images['albedo'][g]); alb[..., 3] = 1.0
        files[g + '_BaseColor'] = _save(g + '_BaseColor', alb, 'sRGB', size)
        nrm = _px(images['normal'][g]); nrm[..., 3] = 1.0
        files[g + '_Normal'] = _save(g + '_Normal', nrm, 'Non-Color', size)
        ao = _px(images['ao'][g])[..., 0]
        ro = _px(images['rough'][g])[..., 0]
        me = _px(images['metal'][g])[..., 0]
        mask = np.stack([me, ao, np.zeros_like(ao), 1.0 - ro], axis=-1)
        files[g + '_Mask'] = _save(g + '_Mask', mask, 'Non-Color', size)
        stats[g] = {'ao_mean': round(float(ao.mean()), 3), 'smooth_mean': round(float((1 - ro).mean()), 3),
                    'albedo_mean_srgb': [round(float(x), 3) for x in alb[..., :3].reshape(-1, 3).mean(axis=0)]}
    for p in images.values():
        for im in p.values():
            bpy.data.images.remove(im)
    return {'files': files, 'stats': stats}


# ---------------------------------------------------------------- final materials (what Unity gets)
GI_TINT_RED = '843a36'     # Unity side giColor values (coordinator note, 2026-12-15)
GI_TINT_BLUE = '2c4a7e'


def _img(path, colorspace):
    name = os.path.basename(path)
    im = bpy.data.images.get(name)
    if im is None:
        im = bpy.data.images.load(path)
    im.colorspace_settings.name = colorspace
    if colorspace == 'Non-Color':
        im.alpha_mode = 'CHANNEL_PACKED'
    return im


def final_material(grp):
    m = bpy.data.materials.get(grp) or bpy.data.materials.new(grp)
    m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear(); L = nt.links.new
    out = nt.nodes.new('ShaderNodeOutputMaterial'); out.location = (700, 0)
    b = nt.nodes.new('ShaderNodeBsdfPrincipled'); b.location = (400, 0)
    L(b.outputs['BSDF'], out.inputs['Surface'])
    tc = nt.nodes.new('ShaderNodeTexImage'); tc.location = (-500, 300); tc.name = 'BaseColor'
    tc.image = _img(os.path.join(OUT, grp + '_BaseColor.png'), 'sRGB')
    if grp == 'Armor_Gi':
        # BASE = the tint Unity applies (giColor, stored as sRGB numbers like r2's colours); review_renders converts
        base = nt.nodes.new('ShaderNodeRGB'); base.name = 'BASE'; base.location = (-500, 550)
        base.outputs[0].default_value = tuple(int(GI_TINT_RED[i:i + 2], 16) / 255 for i in (0, 2, 4)) + (1.0,)
        mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'
        mul.inputs['Factor'].default_value = 1.0; mul.location = (-100, 400)
        L(tc.outputs['Color'], mul.inputs[6]); L(base.outputs[0], mul.inputs[7])
        L(mul.outputs[2], b.inputs['Base Color'])
    else:
        L(tc.outputs['Color'], b.inputs['Base Color'])
    tm = nt.nodes.new('ShaderNodeTexImage'); tm.location = (-500, 0); tm.name = 'Mask'
    tm.image = _img(os.path.join(OUT, grp + '_Mask.png'), 'Non-Color')
    sep = nt.nodes.new('ShaderNodeSeparateColor'); sep.location = (-200, 0)
    L(tm.outputs['Color'], sep.inputs['Color']); L(sep.outputs['Red'], b.inputs['Metallic'])
    inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0
    inv.location = (-200, -150)
    L(tm.outputs['Alpha'], inv.inputs[1]); L(inv.outputs[0], b.inputs['Roughness'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.location = (-500, -350); tn.name = 'Normal'
    tn.image = _img(os.path.join(OUT, grp + '_Normal.png'), 'Non-Color')
    nm = nt.nodes.new('ShaderNodeNormalMap'); nm.location = (-200, -350)
    L(tn.outputs['Color'], nm.inputs['Color']); L(nm.outputs['Normal'], b.inputs['Normal'])
    if grp == 'Skin':
        b.inputs['Subsurface Weight'].default_value = 0.1
        b.inputs['Subsurface Radius'].default_value = (1.0, 0.35, 0.2)
        b.inputs['Subsurface Scale'].default_value = 0.01
    m.diffuse_color = (0.8, 0.8, 0.8, 1.0)
    return m


def make_final_materials():
    finals = {g: final_material(g) for g in GROUPS}
    objs = char_objects()
    for o in objs:
        me = o.data
        for i, m in enumerate(me.materials):
            if m is not None and m.name in SRC2GRP:
                me.materials[i] = finals[SRC2GRP[m.name]]
        # merge duplicate slots (e.g. Ronin_Cloth + Ronin_Hakama -> Ronin_Cloth twice)
        first = {}
        remap = {}
        for i, m in enumerate(me.materials):
            key = m.name if m else None
            remap[i] = first.setdefault(key, i)
        for p in me.polygons:
            p.material_index = remap[p.material_index]
        used = {p.material_index for p in me.polygons}
        for i in reversed(range(len(me.materials))):
            if i not in used:
                me.materials.pop(index=i)
    fx = bpy.data.objects.get('KN_13_FaceTex')
    if fx:
        fx.hide_render = True; fx.hide_set(True)     # its paint is in Skin_BaseColor now; export skips hidden parts
    return {o.name: [m.name for m in o.data.materials] for o in objs}
