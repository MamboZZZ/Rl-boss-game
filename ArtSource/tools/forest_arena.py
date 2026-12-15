# Mountain-forest clearing around the fight area (student's choice 2026-12-05: a map that suits samurai better than the
# colosseum, no obstacles yet). Decoration only: no colliders. In Unity the collision wall ring and the fight floor stay
# exactly as before (ArenaSceneBuilder); the colosseum was hidden, then removed (2026-12-14); ForestScenery.UseForestInScene shows this.
# Layout (metres, Blender Z up, arena centre at the origin, fight radius 8 m, collision wall at 8.25 m):
#   clearing of packed earth to 8.6 m; a shimenawa (straw rope on wooden posts, paper streamers) at 8.45 m marks the
#   wall; grass beyond, rising into low hills from 16 m; cedar trees 14-60 m, bamboo groves and bushes nearer;
#   two torii gates with team banners (blue east +X, red west -X, like the colosseum's gate towers); stone lanterns;
#   rocks; snow-capped mountains 110-180 m away. Low-poly, flat colours, one mesh per material.
# Every size and colour is (proposed), set by eye; no published source.
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

R_FIGHT, R_ROPE = 8.0, 8.45
COLORS = {
    "Earth": (0.46, 0.36, 0.25), "EarthDark": (0.36, 0.28, 0.2), "Grass": (0.33, 0.45, 0.22), "GrassDark": (0.24, 0.35, 0.17),
    "Moss": (0.4, 0.42, 0.22), "Wood": (0.32, 0.22, 0.14), "Rope": (0.78, 0.68, 0.42), "Paper": (0.95, 0.95, 0.92),
    "Stone": (0.55, 0.54, 0.5), "StoneDark": (0.42, 0.41, 0.38), "Bark": (0.3, 0.2, 0.14), "Cedar": (0.14, 0.27, 0.16),
    "CedarLight": (0.2, 0.34, 0.18), "Bamboo": (0.48, 0.6, 0.3), "BambooLeaf": (0.36, 0.52, 0.24), "Bush": (0.22, 0.38, 0.18),
    "Mountain": (0.38, 0.43, 0.52), "MountainFar": (0.5, 0.56, 0.66), "Snow": (0.92, 0.94, 0.97), "Vermilion": (0.78, 0.2, 0.1),
    "Black": (0.08, 0.07, 0.07), "BlueCloth": (0.18, 0.36, 0.8), "RedCloth": (0.78, 0.2, 0.16),
}
GROUND = ("Earth", "EarthDark", "Moss", "Grass", "GrassDark")
rnd = random.Random(7)
BM = {}                                   # material name -> bmesh being filled

def bm_for(mat):
    if mat not in BM: BM[mat] = bmesh.new()
    return BM[mat]

def add_geom(mat, verts, faces):
    bm = bm_for(mat); vs = [bm.verts.new(v) for v in verts]
    for f in faces:
        try: bm.faces.new([vs[i] for i in f])
        except ValueError: pass

def cyl(mat, base, top, r0, r1, n=8, cap=True):
    """Frustum from base to top (Vectors), radii r0 at base, r1 at top."""
    base, top = Vector(base), Vector(top); ax = (top - base).normalized()
    u = ax.orthogonal().normalized(); v = ax.cross(u)
    verts = [base + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * r0 for i in range(n)]
    verts += [top + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * r1 for i in range(n)]
    faces = [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    if cap: faces += [tuple(range(n - 1, -1, -1))]
    if cap and r1 > 1e-4: faces += [tuple(range(n, 2 * n))]
    if r1 <= 1e-4:
        verts = verts[:n] + [top]; faces = [(i, (i + 1) % n, n) for i in range(n)] + ([tuple(range(n - 1, -1, -1))] if cap else [])
    add_geom(mat, verts, faces)

def box(mat, c, size, rotz=0.0):
    c = Vector(c); sx, sy, sz = [s * 0.5 for s in size]; R = Matrix.Rotation(rotz, 3, 'Z')
    p = [c + R @ Vector((x, y, z)) for z in (-sz, sz) for y in (-sy, sy) for x in (-sx, sx)]
    add_geom(mat, p, [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)])

def rock(mat, c, s, n=7):
    c = Vector(c); verts = []
    for j in range(3):
        z = (j - 0.6) * 0.5 * s; rr = s * (1.0 if j == 1 else 0.7 if j == 0 else 0.45)
        for i in range(n):
            a = 2 * math.pi * (i + rnd.random() * 0.4) / n
            verts.append(c + Vector((math.cos(a) * rr * rnd.uniform(0.8, 1.2), math.sin(a) * rr * rnd.uniform(0.8, 1.2), z)))
    verts.append(c + Vector((0, 0, s * 0.75)))
    faces = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(2) for i in range(n)]
    faces += [(2 * n + i, 2 * n + (i + 1) % n, 3 * n) for i in range(n)]
    add_geom(mat, verts, faces)

def height(x, y):
    r = math.hypot(x, y)
    if r < 15: return 0.0
    t = r - 15
    return 0.045 * t ** 1.25 + 0.6 * math.sin(x * 0.13) * math.cos(y * 0.11) * min(1, t / 10)

def ground():
    """Polar grid: earth clearing, moss band, grass; material per face by radius."""
    rings = [0, 2, 4, 6, 7.5, 8.6, 9.4, 10.5, 12, 14, 17, 21, 26, 32, 40, 50, 62, 78, 96, 120, 150, 190, 240]
    n = 96; grid = []
    for r in rings:
        row = []
        for i in range(n):
            a = 2 * math.pi * i / n + (0 if r < 9 else rnd.uniform(-0.01, 0.01))
            rr = r if r < 9 else r * rnd.uniform(0.98, 1.02)
            x, y = math.cos(a) * rr, math.sin(a) * rr
            row.append(Vector((x, y, height(x, y))))
        grid.append(row)
    for j in range(len(rings) - 1):
        rmid = (rings[j] + rings[j + 1]) * 0.5
        for i in range(n):
            q = [grid[j][i], grid[j][(i + 1) % n], grid[j + 1][(i + 1) % n], grid[j + 1][i]]
            if rmid < 8.6: mat = "Earth" if (j % 2 == 0 or rmid < 6) else "EarthDark"
            elif rmid < 9.4: mat = "Moss"
            else: mat = "Grass" if rnd.random() < 0.7 else "GrassDark"
            if rings[j] == 0: add_geom(mat, [q[0], q[2], q[3]], [(0, 2, 1)]); continue
            add_geom(mat, q, [(0, 1, 2, 3)])

def shimenawa():
    posts = 24
    for i in range(posts):
        a = 2 * math.pi * (i + 0.5) / posts; p = Vector((math.cos(a), math.sin(a), 0)) * R_ROPE
        box("Wood", p + Vector((0, 0, 0.45)), (0.12, 0.12, 0.9), a)
        cyl("Wood", p + Vector((0, 0, 0.9)), p + Vector((0, 0, 0.98)), 0.085, 0.0, 6)
    # rope: sagging tube between posts
    seg = 8
    for i in range(posts):
        a0 = 2 * math.pi * (i + 0.5) / posts; a1 = 2 * math.pi * (i + 1.5) / posts
        pts = []
        for k in range(seg + 1):
            t = k / seg; a = a0 + (a1 - a0) * t
            pts.append(Vector((math.cos(a) * R_ROPE, math.sin(a) * R_ROPE, 0.8 - 0.12 * math.sin(math.pi * t))))
        for k in range(seg): cyl("Rope", pts[k], pts[k + 1], 0.045, 0.045, 6, cap=False)
        # paper streamers (shide): a zig-zag strip hanging at the middle of every span
        mid = pts[seg // 2]; tang = (pts[seg // 2 + 1] - pts[seg // 2 - 1]).normalized()
        for s in (-0.25, 0.25):
            c = mid + tang * s * 1.2
            zz = [c + Vector((0, 0, -0.04)) + tang * (0.03 if k % 2 else -0.03) + Vector((0, 0, -0.07 * k)) for k in range(5)]
            vs = []; fs = []
            for k, q in enumerate(zz): vs += [q - tang * 0.025, q + tang * 0.025]
            fs = [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(4)]
            add_geom("Paper", vs, fs); add_geom("Paper", vs, [tuple(reversed(f)) for f in fs])
    for i in range(36):
        a = 2 * math.pi * (i + rnd.random() * 0.6) / 36; r = rnd.uniform(8.75, 9.2)
        rock("Stone" if i % 3 else "StoneDark", (math.cos(a) * r, math.sin(a) * r, 0.05), rnd.uniform(0.12, 0.24), 6)

def cedar(x, y, h):
    z0 = height(x, y) - 0.2; b = Vector((x, y, z0))
    cyl("Bark", b, b + Vector((0, 0, h * 0.45)), 0.04 * h, 0.025 * h, 6)
    tiers = 4
    for k in range(tiers):
        zb = z0 + h * (0.22 + 0.19 * k); rr = h * (0.24 - 0.045 * k) * rnd.uniform(0.9, 1.1)
        cyl("Cedar" if k % 2 == 0 else "CedarLight", (x, y, zb), (x, y, zb + h * 0.34), rr, 0.0, 7)

def bamboo(x, y):
    for k in range(rnd.randint(5, 9)):
        px, py = x + rnd.uniform(-1.2, 1.2), y + rnd.uniform(-1.2, 1.2); h = rnd.uniform(6, 10); z0 = height(px, py)
        lean = Vector((rnd.uniform(-0.4, 0.4), rnd.uniform(-0.4, 0.4), 0))
        cyl("Bamboo", (px, py, z0), Vector((px, py, z0 + h)) + lean, 0.06, 0.045, 5, cap=False)
        for j in range(3):
            c = Vector((px, py, z0 + h * (0.7 + 0.12 * j))) + lean * (0.7 + 0.12 * j)
            rock("BambooLeaf", c, rnd.uniform(0.5, 0.8), 5)

def torii(angle, r, cloth, name):
    """Torii gate facing the centre, with two nobori banners in the team colour. Kept as its own object (team side marker)."""
    global BM
    saved = BM; BM = {}
    w, h = 3.4, 4.0
    for s in (-1, 1):
        cyl("Vermilion", (s * w / 2, 0, 0), (s * w / 2, 0, h), 0.2, 0.17, 10)
        cyl("Black", (s * w / 2, 0, 0), (s * w / 2, 0, 0.45), 0.23, 0.23, 10)
        cyl("Wood", (s * (w / 2 + 1.0), 0.4, 0), (s * (w / 2 + 1.0), 0.4, 4.6), 0.05, 0.05, 6)        # banner pole
        box(cloth, (s * (w / 2 + 1.0) + s * 0.32, 0.4, 3.0), (0.6, 0.03, 2.6))                       # nobori
        box(cloth, (s * (w / 2 + 1.0) + s * 0.32, 0.4, 4.4), (0.6, 0.03, 0.08))
    box("Vermilion", (0, 0, h * 0.78), (w + 0.6, 0.3, 0.26))                                          # nuki
    box("Vermilion", (0, 0, h + 0.12), (w + 1.6, 0.4, 0.3))                                           # kasagi
    box("Black", (0, 0, h + 0.36), (w + 2.0, 0.46, 0.2))
    box("Vermilion", (0, 0, h * 0.89), (0.25, 0.2, 0.55))                                             # gakuzuka
    objs = flush(name)
    M = Matrix.Rotation(angle, 4, 'Z') @ Matrix.Translation((r, 0, 0)) @ Matrix.Rotation(math.pi / 2, 4, 'Z')
    for o in objs: o.matrix_world = M @ o.matrix_world
    BM = saved
    return objs

def lantern(x, y):
    z = height(x, y)
    cyl("Stone", (x, y, z), (x, y, z + 0.15), 0.32, 0.28, 6)
    cyl("Stone", (x, y, z + 0.15), (x, y, z + 0.85), 0.1, 0.1, 6)
    cyl("Stone", (x, y, z + 0.85), (x, y, z + 0.95), 0.3, 0.3, 6)
    box("Paper", (x, y, z + 1.12), (0.34, 0.34, 0.3))
    cyl("StoneDark", (x, y, z + 1.27), (x, y, z + 1.6), 0.42, 0.0, 6)

def mountains():
    for i in range(14):
        a = 2 * math.pi * i / 14 + rnd.uniform(-0.15, 0.15); r = rnd.uniform(120, 185); h = rnd.uniform(38, 85)
        far = r > 155
        c = Vector((math.cos(a) * r, math.sin(a) * r, -2)); n = 9; verts = []
        for j, (zf, rf) in enumerate(((0, 1.0), (0.45, 0.62), (0.75, 0.32))):
            for k in range(n):
                t = 2 * math.pi * k / n; rr = h * 0.9 * rf * rnd.uniform(0.85, 1.15)
                verts.append(c + Vector((math.cos(t) * rr, math.sin(t) * rr, h * zf)))
        top = c + Vector((rnd.uniform(-3, 3), rnd.uniform(-3, 3), h))
        body = "MountainFar" if far else "Mountain"
        add_geom(body, verts, [(j * n + k, j * n + (k + 1) % n, (j + 1) * n + (k + 1) % n, (j + 1) * n + k) for j in range(1) for k in range(n)])
        add_geom(body, verts, [(n + k, n + (k + 1) % n, 2 * n + (k + 1) % n, 2 * n + k) for k in range(n)])
        add_geom("Snow", verts[2 * n:] + [top], [(k, (k + 1) % n, n) for k in range(n)])

def scatter():
    trees = 0
    for _ in range(4000):
        if trees >= 150: break
        a = rnd.uniform(0, 2 * math.pi); r = 14 + (rnd.random() ** 0.8) * 48
        if min(abs((a % (2 * math.pi)) - g) for g in (0, math.pi, 2 * math.pi)) < 0.22 and r < 22: continue    # keep the gates open
        cedar(math.cos(a) * r, math.sin(a) * r, rnd.uniform(7, 16) * (1 + (r - 14) / 80)); trees += 1
    for k in range(6):
        a = (k + 0.5) * 2 * math.pi / 6 + rnd.uniform(-0.2, 0.2); r = rnd.uniform(12.5, 15)
        bamboo(math.cos(a) * r, math.sin(a) * r)
    for k in range(40):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(10, 14)
        if min(abs((a % (2 * math.pi)) - g) for g in (0, math.pi, 2 * math.pi)) < 0.3: continue
        rock("Bush", (math.cos(a) * r, math.sin(a) * r, height(math.cos(a) * r, math.sin(a) * r) + 0.25), rnd.uniform(0.4, 0.8), 6)
    for k in range(22):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(11, 40)
        rock("Stone" if k % 2 else "StoneDark", (math.cos(a) * r, math.sin(a) * r, height(math.cos(a) * r, math.sin(a) * r)), rnd.uniform(0.4, 1.4))
    for k in range(8):
        a = (k + 0.5) * 2 * math.pi / 8
        if min(abs(a - g) for g in (0, math.pi, 2 * math.pi)) < 0.5: continue
        lantern(math.cos(a) * 10.2, math.sin(a) * 10.2)

def material(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True; bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf: bsdf.inputs["Base Color"].default_value = (*COLORS[name], 1); bsdf.inputs["Roughness"].default_value = 0.9
    m.diffuse_color = (*COLORS[name], 1)
    return m

def flush(prefix):
    objs = []
    coll = bpy.data.collections.get("ForestArena") or bpy.data.collections.new("ForestArena")
    if coll.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(coll)
    for mat, bm in BM.items():
        bm.normal_update()
        if mat in GROUND:                     # ground must face up (Unity culls back faces; Blender draws both sides)
            down = [f for f in bm.faces if f.normal.z < 0]
            if down: bmesh.ops.reverse_faces(bm, faces=down)
        elif mat != "Paper":                  # closed solids: outward normals (the paper strips are two-sided on purpose)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        me = bpy.data.meshes.new(f"{prefix}_{mat}"); bm.normal_update(); bm.to_mesh(me); bm.free()
        for p in me.polygons: p.use_smooth = False
        me.materials.append(material(mat))
        o = bpy.data.objects.new(f"{prefix}_{mat}", me); coll.objects.link(o); objs.append(o)
    BM.clear()
    return objs

def build():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    ground(); shimenawa(); scatter(); mountains()
    objs = flush("Forest")
    objs += torii(0.0, 13.5, "BlueCloth", "Torii_Blue")          # +X = east = blue side
    objs += torii(math.pi, 13.5, "RedCloth", "Torii_Red")
    return {o.name: len(o.data.polygons) for o in objs}

def export(path):
    keep = set(bpy.data.collections["ForestArena"].objects)          # not the preview camera, sun or reference capsules
    for o in bpy.context.view_layer.objects: o.select_set(o in keep)
    w = bpy.context.window_manager.windows[0]
    with bpy.context.temp_override(window=w, screen=w.screen):
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, apply_scale_options='FBX_SCALE_ALL',
                                 mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
    return path
