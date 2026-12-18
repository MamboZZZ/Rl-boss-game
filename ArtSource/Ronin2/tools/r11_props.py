"""Lay a second material over just the working steel of the original katana.
U is 0 on the cutting edge and 1 on the spine. V measures distance along the blade.
The original triangles, point, guard collar, mount and animation remain unchanged.
"""
import bpy
from collections import defaultdict

def edge():
    mesh=bpy.data.objects['Katana'].data
    assert len(mesh.materials)==1 and mesh.materials[0].name=='Ronin_Props'
    steel=bpy.data.materials.new('R11_Blade')
    steel.diffuse_color=(.68,.72,.77,1.)
    steel.metallic=.97
    steel.roughness=.19
    mesh.materials.append(steel)
    assert mesh.uv_layers.active
    rings=defaultdict(list)
    for p in mesh.vertices:
        if p.co.z>.1015:
            rings[round(p.co.z,5)].append(p)
    sections=[(z,verts)for z,verts in sorted(rings.items()) if len(verts) in (5,1)]
    assert len(sections)>25 and len(sections[-1][1])==1
    lo,hi=sections[0][0],sections[-1][0]
    coords={}
    for z,verts in sections:
        a=min(p.co.x for p in verts)
        b=max(p.co.x for p in verts)
        for p in verts:
            u=(b-p.co.x)/(b-a) if b>a else .27
            coords[p.index]=(u,(z-lo)/(hi-lo))
    count=0
    for face in mesh.polygons:
        if all(v in coords for v in face.vertices):
            face.material_index=1
            for j in face.loop_indices:
                mesh.uv_layers.active.data[j].uv=coords[mesh.loops[j].vertex_index]
            count+=1
    mesh.update()
    assert count>=120
    print('Hamon UV',len(sections),'sections',count,'faces',lo,hi)
