import bpy
from mathutils.bvhtree import BVHTree
from mathutils.geometry import intersect_point_line

RIG = bpy.data.objects['SamuraiRig']
S = bpy.data.objects['Samurai']
sm = S.data
gnames = {g.index: g.name for g in S.vertex_groups}
bones = set(b.name for b in RIG.data.bones)
vw = [{gnames[g.group]: g.weight for g in v.groups if gnames[g.group] in bones and g.weight > 0.001} for v in sm.vertices]
bvh = BVHTree.FromPolygons([v.co for v in sm.vertices], [p.vertices[:] for p in sm.polygons])


def setw(ob, fn):
    ob.vertex_groups.clear()
    for v in ob.data.vertices:
        w = fn(v.co)
        tot = sum(w.values()) or 1
        for n, x in w.items():
            g = ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
            g.add([v.index], x / tot, 'REPLACE')
    for m in [m for m in ob.modifiers if m.type == 'ARMATURE']:
        ob.modifiers.remove(m)
    am = ob.modifiers.new('Armature', 'ARMATURE')
    am.object = RIG
    ob.modifiers.move(ob.modifiers.find(am.name), 0)


def transfer(co):
    loc, nor, idx, d = bvh.find_nearest(co)
    p = sm.polygons[idx]
    acc = {}
    for i in p.vertices:
        k = 1 / max(1e-4, (sm.vertices[i].co - loc).length)
        for n, x in vw[i].items():
            acc[n] = acc.get(n, 0) + k * x
    tot = sum(acc.values()) or 1
    return {n: x / tot for n, x in acc.items() if x / tot > 0.02} or {'pelvis': 1.0}


def seg_w(co, names):
    best = []
    for n in names:
        b = RIG.data.bones[n]
        pt, t = intersect_point_line(co, b.head_local, b.tail_local)
        t = min(1, max(0, t))
        best.append(((co - (b.head_local + (b.tail_local - b.head_local) * t)).length, n))
    best.sort()
    (d0, n0), (d1, n1) = best[0], best[1]
    a = d1 / (d0 + d1 + 1e-6)
    return {n0: a, n1: 1 - a} if a < 0.85 else {n0: 1.0}


def weight_all():
    out = []
    for ob in bpy.data.collections['Kenshin'].objects:
        if ob.type != 'MESH' or ob.name == 'KN_00_Base':
            continue
        n = ob.name
        if n in ('KN_01_Hair', 'KN_03_Scar'):
            setw(ob, lambda co: {'Head': 1.0})
        elif n in ('KN_02_Ponytail', 'KN_02_Tie'):
            setw(ob, lambda co: {'Head': 1.0} if co.z > 1.78 else seg_w(co, ['hair_tail_01', 'hair_tail_02', 'hair_tail_03']))
        elif n in ('KN_09_Himo', 'KN_09_Bow', 'KN_11_KoshiIta'):
            setw(ob, lambda co: {'pelvis': 1.0})
        elif n in ('KN_12_Tabi', 'KN_12_Zori'):
            setw(ob, lambda co: {('foot_l' if co.x > 0 else 'foot_r'): 1.0} if co.y > -0.11 else {('ball_l' if co.x > 0 else 'ball_r'): 1.0})
        else:
            setw(ob, transfer)
        out.append(n)
    return out
