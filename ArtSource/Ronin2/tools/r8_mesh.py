"""Lofted editable tailoring for the R8 ronin. World-space garment coordinates, +Y forward."""
from math import pi, sin, cos, sqrt, exp, atan2, acos, radians
from mathutils import Vector as V, Quaternion, Matrix
import bpy, bmesh, random
from collections import defaultdict

rng=random.Random(813)
rnd=rng.uniform
rig=bpy.data.objects['SamuraiRig']
zaxis=V((0,0,1))
X,Y=V((1,0,0)),V((0,1,0))
TAU=pi*2
STEEL,HIDE,GILT,STRAP,IVORY,TWILL,HAIR,BRAID,SKIN,LINER,EYES,INK=range(12)
BROCADE,FACE,FUR=20,21,22
def matname(slot):
    return {BROCADE:'Armor_Brocade', FACE:'R8_Face', FUR:'R8_Mantle'}.get(slot,'R8_Craft')
def sat(x):return max(0.,min(1.,x))
def ease(a,b,x):
    t=sat((x-a)/(b-a))
    return t*t*(3-2*t)
def mix(a,b,t):return a+(b-a)*t
def interp(rows,t):
    if t<rows[0][0]:return rows[0][1:]
    for a,b in zip(rows,rows[1:]):
        if t<=b[0]:
            k=(t-a[0])/(b[0]-a[0])
            return [mix(l,r,k) for l,r in zip(a[1:],b[1:])]
    return rows[-1][1:]
def bez(knots,n=12):
    q=list(map(V,knots))
    def f(t):
        points=q
        while len(points)>1:points=[a.lerp(b,t) for a,b in zip(points,points[1:])]
        return points[0]
    return [f(i/n) for i in range(n+1)]
def between(a,b,x):
    t=sat(x)
    return {a:1-t,b:t}
def trunk(p):
    z=p[2]
    if z<1.19:return between('pelvis','spine_01',ease(1.022,1.185,z))
    if z<1.33:return between('spine_01','spine_02',ease(1.19,1.33,z))
    if z<1.5:return between('spine_02','spine_03',ease(1.33,1.48,z))
    return {'spine_03':1}
def mantle_skin(p):
    shoulder=ease(.09,.28,abs(p[0]))*.62
    b=trunk(p)
    return {**{k:v*(1-shoulder) for k,v in b.items()},'clavicle_'+('l' if p[0]<0 else 'r'):shoulder}
def uv_for(slot,u,v):
    return (u,v) if slot>=20 else (u,(slot+.05+.9*v)/12)
def skin_eval(skin,p):
    if callable(skin):skin=skin(p)
    if isinstance(skin,str):return {skin:1.}
    w={k:max(0,v) for k,v in skin.items() if v>.0005}
    return {k:v/sum(w.values()) for k,v in w.items()}

class Tailor:
    def __init__(self):
        self.verts=[];self.weights=[];self.faces=[];self.uv=[];self.slots=[];self.smooth=[]
    def vert(self,p,w):
        p=V(p)
        self.verts.append(p)
        self.weights.append(skin_eval(w,p))
        return len(self.verts)-1
    def face(self,idx,uv,slot,smooth=True):
        self.faces.append(idx);self.uv.append([uv_for(slot,u,v) for u,v in uv])
        self.slots.append(matname(slot));self.smooth.append(smooth)
    def grid(self,rows,slot,w,closed=False,caps=False,uv=None,flip=False,smooth=True,weight=None):
        n=len(rows[0]);m=len(rows)
        assert n>1 and m>1
        span=n if closed else n-1
        idx=[]
        for j,row in enumerate(rows):
            assert len(row)==n
            idx.append([self.vert(p,w if weight is None else weight(i/span,j/(m-1),p)) for i,p in enumerate(row)])
        def coords(i,j):
            u,v=i/span,j/(m-1)
            return uv(u,v) if uv else (u,v)
        for j in range(m-1):
            for i in range(span):
                k=(i+1)%n
                ids=(idx[j][i],idx[j][k],idx[j+1][k],idx[j+1][i])
                q=(coords(i,j),coords(i+1,j),coords(i+1,j+1),coords(i,j+1))
                self.face(ids[::-1] if flip else ids,q[::-1] if flip else q,slot,smooth)
        if closed and caps:
            for j in [0,m-1]:
                ids=idx[j][:]
                if flip==(j!=0):ids.reverse()
                self.face(ids,[(.5+.41*sin(TAU*i/n),.5+.41*cos(TAU*i/n)) for i in range(n)],slot,False)
    def loft(self,rows,slot,w,**kv):
        self.grid(rows,slot,w,True,True,**kv)
    def sweep(self,points,radii,slot,w,n=7,axis=(0,1,0),ovality=1,uv=None,twist=0):
        points=list(map(V,points))
        rows=[]
        normal=V(axis)
        for i,p in enumerate(points):
            d=(points[min(i+1,len(points)-1)]-points[max(0,i-1)]).normalized()
            if abs(d.dot(normal))>.97:normal=d.orthogonal().normalized()
            side=d.cross(normal).normalized()
            normal=side.cross(d).normalized()
            t=i/(len(points)-1)
            r=radii(t) if callable(radii) else radii[i] if isinstance(radii,(list,tuple)) else radii
            q=ovality(t) if callable(ovality) else ovality
            rows.append([p+max(.00007,r)*(normal*cos(TAU*k/n+twist*t)+q*side*sin(TAU*k/n+twist*t)) for k in range(n)])
        self.loft(rows,slot,w,uv=uv)
    def bands(self,rows,slot,w,n=24,uv=None):
        self.loft([[V((cx+rx*sin(i*TAU/n),cy+ry*cos(i*TAU/n),z)) for i in range(n)] for z,rx,ry,cx,cy in rows],slot,w,flip=True,uv=uv)
    def bead(self,c,r,slot,w,n=9,m=5):
        c=V(c)
        rx,ry,rz=r
        self.bands([(c.z+rz*sin(a),rx*cos(a),ry*cos(a),c.x,c.y) for a in [(i/m-.5)*3.04 for i in range(m+1)]],slot,w,n)
    def stud(self,c,d,w,r=.006,slot=GILT):
        p=V(c);d=V(d).normalized()
        self.sweep([p-d*r*.62,p+d*r*.18,p+d*r*.54],[r,r,r*.61],slot,w,6)
    def ring(self,c,u,v,r,slot,w,n=20,k=6):
        pts=[V(c)+V(u)*cos(TAU*i/n)+V(v)*sin(TAU*i/n) for i in range(n+1)]
        self.sweep(pts,r,slot,w,k,axis=V(u).cross(V(v)).normalized())
    def finish(self,name,recalc=True):
        name='R8_'+name
        assert self.verts and not bpy.data.objects.get(name),name
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts,[],self.faces)
        slots=list(dict.fromkeys(self.slots))
        for mat in slots:mesh.materials.append(bpy.data.materials[mat])
        layer=mesh.uv_layers.new(name='UVMap')
        for face,coords,material,smooth in zip(mesh.polygons,self.uv,self.slots,self.smooth):
            face.use_smooth=smooth;face.material_index=slots.index(material)
            for i,q in zip(face.loop_indices,coords):layer.data[i].uv=q
        if recalc:
            bm=bmesh.new();bm.from_mesh(mesh)
            bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
            bm.to_mesh(mesh);bm.free()
        mesh.update()
        o=bpy.data.objects.new(name,mesh)
        bpy.data.collections['Kenshin'].objects.link(o)
        o.parent=rig;o.matrix_parent_inverse=rig.matrix_world.inverted()
        o.modifiers.new('R8 armature','ARMATURE').object=rig
        by=defaultdict(lambda:defaultdict(list))
        for i,w in enumerate(self.weights):
            for k,v in w.items():
                assert k in rig.data.bones,(name,k)
                by[k][round(v,5)].append(i)
        for k,group in by.items():
            vg=o.vertex_groups.new(name=k)
            for value,indices in group.items():vg.add(indices,value,'REPLACE')
        return o

