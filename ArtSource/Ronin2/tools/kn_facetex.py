# Hand-drawn face: a thin overlay on the front of the head, UV-projected straight from the front,
# with an image texture face.png (transparent PNG) mixed over the skin.
# The template is rendered by an orthographic camera that covers exactly the same square as the UVs,
# so one pixel of the template = one pixel of face.png.
import bpy, bmesh, math, json, os
from mathutils import Vector, Matrix
D = r'D:\Unity\Rl boss game\ArtSource\Ronin2\tools'
exec(open(D + r'\kn_anime.py').read())

# head shape for the drawn face: a little smaller and longer than A5
HEAD_S = 1.3
FACE_SHORT = 0.95
HEAD_SX = 0.88   # narrower head to match the drawn face (portrait proportions)
TEX = D + r'\face.png'
OUT = D + r'\face_template'
RES = 2048
BOX = {}   # x0, z0, size (armature space), filled by face_box()


def face_box():
    me = BASE.data
    M = {m.name: i for i, m in enumerate(me.materials)}
    zs = [v.co.z for v in me.vertices if abs(v.co.x) < 0.01 and v.co.y < -0.03 and v.co.z > 1.6]
    chin = min(zs)
    size = 0.26
    BOX.update(x0=-size / 2, z0=chin - 0.012, size=size)
    return BOX


def uv_of_co(co):
    return ((co.x - BOX['x0']) / BOX['size'], (co.z - BOX['z0']) / BOX['size'])


def face_material():
    m = bpy.data.materials.get('KN_FaceTex') or bpy.data.materials.new('KN_FaceTex')
    m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    mix = nt.nodes.new('ShaderNodeMixShader')
    tr = nt.nodes.new('ShaderNodeBsdfTransparent')
    pb = nt.nodes.new('ShaderNodeBsdfPrincipled')
    tx = nt.nodes.new('ShaderNodeTexImage')
    img = bpy.data.images.get('face.png')
    if img:
        img.filepath = TEX; img.reload()
    else:
        img = bpy.data.images.load(TEX)
    img.alpha_mode = 'STRAIGHT'
    tx.image = img; tx.interpolation = 'Linear'; tx.extension = 'CLIP'
    pb.inputs['Roughness'].default_value = 0.8
    nt.links.new(tx.outputs['Color'], pb.inputs['Base Color'])
    nt.links.new(tx.outputs['Alpha'], mix.inputs['Fac'])
    nt.links.new(tr.outputs['BSDF'], mix.inputs[1])
    nt.links.new(pb.outputs['BSDF'], mix.inputs[2])
    nt.links.new(mix.outputs['Shader'], out.inputs['Surface'])
    if hasattr(m, 'surface_render_method'):
        m.surface_render_method = 'BLENDED'
    m.diffuse_color = (1, 1, 1, 0.0)
    return m


def build_overlay():
    o = bpy.data.objects.get('KN_13_FaceTex')
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
    me = BASE.data
    M = {m.name: i for i, m in enumerate(me.materials)}
    src = bmesh.new(); src.from_mesh(me)
    src.normal_update()
    x1 = BOX['x0'] + BOX['size']; z1 = BOX['z0'] + BOX['size']
    keep = [f for f in src.faces if f.material_index == M['Skin'] and f.calc_center_median().y < -0.03
            and all(BOX['x0'] < v.co.x < x1 and BOX['z0'] < v.co.z < z1 for v in f.verts)]
    bm = bmesh.new(); vmap = {}
    for f in keep:
        for v in f.verts:
            if v not in vmap:
                vmap[v] = bm.verts.new(v.co + v.normal * 0.0004)
        bm.faces.new([vmap[v] for v in f.verts])
    src.free()
    uv = bm.loops.layers.uv.new('UVMap')
    for f in bm.faces:
        for l in f.loops:
            u, v = uv_of_co(l.vert.co)
            l[uv].uv = (u, v)
    me2 = bpy.data.meshes.new('KN_13_FaceTex'); bm.to_mesh(me2); bm.free()
    ob = bpy.data.objects.new('KN_13_FaceTex', me2); col().objects.link(ob)
    ob.parent = RIG; ob.matrix_parent_inverse = Matrix.Identity(4)
    me2.materials.append(face_material())
    for p in me2.polygons:
        p.use_smooth = True
    setw(ob, lambda co: {'Head': 1.0})
    return ob


def tex_camera():
    cam = bpy.data.objects.get('KN_CamFaceTex')
    if not cam:
        cd = bpy.data.cameras.new('KN_CamFaceTex')
        cam = bpy.data.objects.new('KN_CamFaceTex', cd)
        bpy.data.collections['KN_Stage'].objects.link(cam)
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = BOX['size']
    cam.data.clip_start = 0.01; cam.data.clip_end = 5
    zc = BOX['z0'] + BOX['size'] / 2
    cam.matrix_world = RIG.matrix_world @ Matrix.Translation((0, -1.0, zc)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    return cam


def render_to(path, cam, engine=None, transparent=False, only=None, standard=False):
    sc = bpy.context.scene; r = sc.render
    saved = dict(engine=r.engine, x=r.resolution_x, y=r.resolution_y, pct=r.resolution_percentage,
                 tr=r.film_transparent, cam=sc.camera, vt=sc.view_settings.view_transform,
                 look=sc.view_settings.look)
    hidden = {}
    if only is not None:
        for o in sc.objects:
            hidden[o.name] = o.hide_render
            o.hide_render = o.name not in only
    try:
        if engine:
            r.engine = engine
        if engine == 'BLENDER_WORKBENCH':
            sh = sc.display.shading
            sh.light = 'FLAT'; sh.color_type = 'MATERIAL'
        r.resolution_x = r.resolution_y = RES; r.resolution_percentage = 100
        r.film_transparent = transparent
        if standard:
            sc.view_settings.view_transform = 'Standard'; sc.view_settings.look = 'None'
        sc.camera = cam
        r.filepath = path
        bpy.ops.render.render(write_still=True)
    finally:
        r.engine = saved['engine']; r.resolution_x = saved['x']; r.resolution_y = saved['y']
        r.resolution_percentage = saved['pct']; r.film_transparent = saved['tr']; sc.camera = saved['cam']
        sc.view_settings.view_transform = saved['vt']; sc.view_settings.look = saved['look']
        for n, h in hidden.items():
            if n in sc.objects:
                sc.objects[n].hide_render = h


def guides():
    """thin cyan lines in front of the face: centre line, eye line, nose tip, mouth, chin"""
    bm = bmesh.new()
    t = 0.0006
    zs = {'eye': P(0, IRIS['c'][1]).z, 'nose': P(0, NOSE['tip'][1]).z, 'mouth': P(0, MOUTH['z']).z, 'chin': BOX['z0'] + 0.012}
    for z in zs.values():
        box(bm, Vector((0, -0.4, z)), (BOX['size'], 0.001, t))
    box(bm, Vector((0, -0.4, BOX['z0'] + BOX['size'] / 2)), (t, 0.001, BOX['size']))
    for s in (1, -1):
        c = P(s * IRIS['c'][0], IRIS['c'][1])
        box(bm, Vector((c.x, -0.4, c.z)), (t, 0.001, 0.02))
    me = bpy.data.meshes.new('KN_Guides'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('KN_Guides', me); bpy.data.collections['KN_Stage'].objects.link(ob)
    ob.parent = RIG; ob.matrix_parent_inverse = Matrix.Identity(4)
    m = bpy.data.materials.get('KN_GuideMat') or bpy.data.materials.new('KN_GuideMat')
    m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    e = nt.nodes.new('ShaderNodeEmission'); e.inputs['Color'].default_value = (0, 0.8, 1, 1)
    o_ = nt.nodes.new('ShaderNodeOutputMaterial'); nt.links.new(e.outputs[0], o_.inputs['Surface'])
    me.materials.append(m)
    return ob, zs


def add_scar_decal(d):
    return None   # r1 (2026-12-14): the brief says no scar, so this is disabled
    """scar drawn into the face texture instead of a separate mesh"""
    cx, cz = SCAR['x'], SCAR['z']; L = SCAR['length']; a = math.radians(15)
    dx, dz = math.sin(a) * L / 2, math.cos(a) * L / 2
    px, pz = math.cos(a) * 0.0014, -math.sin(a) * 0.0014
    d.fill([(cx - dx, cz + dz), (cx + px, cz + pz), (cx + dx, cz - dz), (cx - px, cz - pz)], 'scar', rings=3)


COLS['scar'] = '683830'
LAYER['scar'] = 0.0011


def run_facetex():
    rebuild(OPS, NECK)
    strip_old_features()
    face_box()
    RIG.data.pose_position = 'REST'; bpy.context.view_layer.update()
    # decals: the A5 face, now only used to make the starter face.png
    _orig = Decal.finish
    def finish_with_scar(self, name):
        add_scar_decal(self)
        return _orig(self, name)
    Decal.finish = finish_with_scar
    try:
        dec = build_face()
    finally:
        Decal.finish = _orig
    build_nose()
    nz = bpy.data.objects.get('KN_13_Nose')
    if nz:   # the drawn face has its own nose
        nz.hide_render = True; nz.hide_viewport = True
    s = bpy.data.objects.get('KN_03_Scar')
    if s:
        bpy.data.objects.remove(s, do_unlink=True)
    build_hair()
    neck_collar(); build_eri()
    j = bpy.data.objects.get('KN_04_Juban')
    if j:
        j.hide_render = True; j.hide_viewport = True
    RIG.data.pose_position = 'REST'; bpy.context.view_layer.update()
    cam = tex_camera()
    os.makedirs(OUT, exist_ok=True)
    # 1) starter face.png = the A5 face lines on a transparent background, flat colours
    if not os.path.exists(TEX):
        render_to(TEX, cam, engine='BLENDER_WORKBENCH', transparent=True, only={'KN_13_Face'}, standard=True)
    render_to(OUT + r'\face_A5_start.png', cam, engine='BLENDER_WORKBENCH', transparent=True, only={'KN_13_Face'}, standard=True)
    # 2) templates: head without the face decals, with and without guide lines
    dec.hide_render = True; dec.hide_viewport = True
    render_to(OUT + r'\template_head.png', cam)
    g, zs = guides()
    render_to(OUT + r'\template_guides.png', cam)
    bpy.data.objects.remove(g, do_unlink=True)
    # 3) the overlay that shows face.png
    build_overlay()
    RIG.data.pose_position = 'POSE'
    json.dump({'box_armature_space': BOX, 'resolution': RES, 'head_scale': HEAD_S,
               'guide_z': zs}, open(OUT + r'\box.json', 'w'), indent=1)
    shots('t1')
    bpy.ops.wm.save_mainfile()
