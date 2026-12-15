import bpy, bmesh, math
from mathutils import Vector, Matrix

RIG = bpy.data.objects['SamuraiRig']
PAL = {'gi': '8e1f26', 'gi_in': '360608', 'hair': '141519', 'hakama': '434a5a', 'hakama_dk': '2c313d',
       'white': 'e6e4de', 'tabi': 'dcd8cc', 'wood': '4a3426', 'black': '1c100d', 'steel': 'c9ccd2',
       'gold': 'b08a3c', 'cord': '5a2ea0', 'tasuki': 'd9b25f', 'tie': 'e2e2de'}
KEYS = list(PAL)


def col():
    c = bpy.data.collections.get('Kenshin')
    if not c:
        c = bpy.data.collections.new('Kenshin')
        bpy.context.scene.collection.children.link(c)
    return c


def palette_mat():
    img = bpy.data.images.get('KN_Palette')
    if not img or img.size[0] != len(KEYS):
        if img:
            bpy.data.images.remove(img)
        img = bpy.data.images.new('KN_Palette', len(KEYS), 1, alpha=False)
    px = []
    for k in KEYS:
        h = PAL[k]
        px += [int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, 1.0]
    img.pixels[:] = px
    img.update()
    out = []
    for name, mult in (('KN_Palette', 1.0), ('KN_PaletteInner', 0.5)):
        m = bpy.data.materials.get(name)
        if not m:
            m = bpy.data.materials.new(name)
            m.use_nodes = True
            nt = m.node_tree
            nt.nodes.clear()
            o = nt.nodes.new('ShaderNodeOutputMaterial')
            b = nt.nodes.new('ShaderNodeBsdfPrincipled')
            t = nt.nodes.new('ShaderNodeTexImage')
            t.image = img
            t.interpolation = 'Closest'
            b.inputs['Roughness'].default_value = 0.65
            if mult < 1:
                mx = nt.nodes.new('ShaderNodeMix')
                mx.data_type = 'RGBA'
                mx.blend_type = 'MULTIPLY'
                mx.inputs['Factor'].default_value = 1.0
                mx.inputs[7].default_value = (mult, mult, mult, 1)
                nt.links.new(t.outputs['Color'], mx.inputs[6])
                nt.links.new(mx.outputs[2], b.inputs['Base Color'])
            else:
                nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
            nt.links.new(b.outputs['BSDF'], o.inputs['Surface'])
        else:
            for n in m.node_tree.nodes:
                if n.type == 'TEX_IMAGE':
                    n.image = img
        out.append(m)
    return out


def uv_of(key):
    return ((KEYS.index(key) + 0.5) / len(KEYS), 0.5)


def make(name, bm, key, smooth=True):
    old = bpy.data.objects.get(name)
    if old:
        bpy.data.objects.remove(old, do_unlink=True)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    col().objects.link(ob)
    ob.parent = RIG
    ob.matrix_parent_inverse = Matrix.Identity(4)
    mats = palette_mat()
    me.materials.append(mats[0])
    me.materials.append(mats[1])
    paint(ob, key)
    for p in me.polygons:
        p.use_smooth = smooth
    return ob


def paint(ob, key, faces=None):
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name='UVMap')
    uv = me.uv_layers.active.data
    u = uv_of(key)
    for p in me.polygons:
        if faces is None or p.index in faces:
            for li in p.loop_indices:
                uv[li].uv = u


def loft(bm, rings, closed=True, cap_top=False, cap_bot=False):
    vs = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    for a, b in zip(vs, vs[1:]):
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if cap_bot:
        bm.faces.new(list(reversed(vs[0])))
    if cap_top:
        bm.faces.new(vs[-1])
    return vs


def ellipse(cx, cy, z, a, b, n, fn=None):
    pts = []
    for i in range(n):
        t = 2 * math.pi * i / n
        x, y = a * math.cos(t), b * math.sin(t)
        if fn:
            x, y = fn(t, x, y, z)
        pts.append(Vector((cx + x, cy + y, z)))
    return pts


def cone(bm, base, tip, r, seg=6, r2=0.0005):
    d = (tip - base)
    L = d.length
    d.normalize()
    q = d.to_track_quat('Z', 'Y')
    return bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r2, depth=L,
                                 matrix=Matrix.Translation(base + d * L / 2) @ q.to_matrix().to_4x4())


def box(bm, center, size, rot=None):
    m = Matrix.Translation(center)
    if rot is not None:
        m = m @ rot
    m = m @ Matrix.Diagonal((size[0], size[1], size[2], 1))
    return bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def solidify(ob, t, inner=True, offset=1.0):
    m = ob.modifiers.new('Solidify', 'SOLIDIFY')
    m.thickness = t
    m.offset = offset
    if inner:
        m.material_offset = 1
    return m


def subsurf(ob, lv=1):
    m = ob.modifiers.new('Subdivision', 'SUBSURF')
    m.levels = lv
    m.render_levels = lv
    return m


def tris(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    e = ob.evaluated_get(dg)
    me = e.to_mesh()
    n = sum(len(p.vertices) - 2 for p in me.polygons)
    e.to_mesh_clear()
    return n
