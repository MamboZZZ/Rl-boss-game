"""Blender 5.3, run from project root with -b ArtSource/Ronin2/Ronin2_r6.blend -P ArtSource/Ronin2/tools/r7.py.
Writes a separate editable source and staged FBX. Use RoninImport after copying the staged FBX and TGA files into Art/Ronin and Art/Ronin/Textures.
"""
from pathlib import Path
import random, struct, sys
from math import sin, cos, pi, radians, exp
import bpy, bmesh
import numpy as np
from mathutils import Vector as V, Quaternion
home = Path(bpy.data.filepath).parent
stage=home/'export_r7'
stage.mkdir(exist_ok=True)
assert Path(bpy.data.filepath).name == 'Ronin2_r6.blend'
sys.path.insert(0, str(home/'tools'))
import ronin_export as exporter
import r7_surfaces as portrait
rig = exporter.rig
rig.data.pose_position = 'REST'
bpy.context.view_layer.update()
rng = random.Random(701)
rnd = rng.uniform

# One atlas. Each strip carries its own metal, AO and smoothness response.
palette = [('565968',.45,.38), ('ab8659',.49,.391), ('503529',.04,.28), ('28232a',0,.25),
           ('867564',0,.19), ('a28c73',0,.21), ('594d45',0,.16), ('28232b',.02,.33)]
def atlas():
    rand = np.random.default_rng(71)
    tex = stage
    rgb,mask = [],[]
    y,x = np.mgrid[:128,:1024]
    for i,(color,metal,gloss) in enumerate(palette):
        tone = np.array(list(bytes.fromhex(color)))
        grain = rand.normal(0, .055, x.shape)
        mottling = .045*np.sin(.08*x+.12*y)*np.cos(.07*y)+.04*np.sin(.034*x-.031*y)
        wear = np.maximum(0,rand.normal(0,1,x.shape)-1.56)*.38
        if i < 2:
            grain += .082*np.sin(x*.64+y*.42)*np.cos(y*.74)
            mottling += .09*np.sin(x*.06+y*.22)
        if i >= 4:
            grain += rand.normal(0,.13,(1,1024)) + .13*np.sin(x*.52+y*.034)
            mottling += .54*y/128-.32
            if i==6:
                grain*=.22
                mottling*=.32
            wear *= .1
        elif i==0:
            wear += np.where((y%43 < 1)&(np.cos(x*.039)>.25), .23,0)
        val = (1+grain+mottling+wear)
        rgb.append(tone*val[:,:,None])
        mask.append(255*np.stack((metal+wear*.2,.92+grain*.3,x*0,gloss-grain*.7),2))
    for suffix,rows in [('BaseColor',rgb),('Mask',mask)]:
        data = np.clip(np.concatenate(rows),0,255).astype('uint8')
        n=data.shape[2]
        with open(tex/('Ronin_Kit_'+suffix+'.tga'),'wb') as file:
            file.write(struct.pack('<BBB9xHHBB',0,0,2,1024,1024,8*n,8 if n==4 else 0))
            file.write(data[:,:,[2,1,0]+([3] if n==4 else [])].tobytes())

atlas()
mat=exporter.flat_mat('Ronin_Kit',(1,1,1,1))
nodes=mat.node_tree.nodes
tex=nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(home.parents[1]/'Assets/ArenaRL/Art/Ronin/Textures/Ronin_Kit_BaseColor.tga'))
mat.node_tree.links.new(tex.outputs[0],next(n for n in nodes if n.type=='BSDF_PRINCIPLED').inputs['Base Color'])
verts,faces,weights,uvs=[],[],[],[]
def loft(rows,slot,skin):
    n=len(rows[0])
    offset=len(verts)
    for j,row in enumerate(rows):
        for co in row:
            verts.append(co)
            weights.append(skin(co) if callable(skin) else {skin:1})
        if j:
            for i in range(n):
                a=offset+(j-1)*n+i
                b=offset+(j-1)*n+(i+1)%n
                faces.append((a,b,b+n,a+n))
                uvs.append([(.02+.96*u/n,(slot+.11+.78*v/(len(rows)-1))/8)
                            for u,v in [(i,j-1),(i+1,j-1),(i+1,j),(i,j)]])
    for k in [offset,offset+(len(rows)-1)*n]:
        faces.append(tuple(range(k,k+n)))
        uvs.append([(.5+.36*cos(i*2*pi/n),(slot+.5+.28*sin(i*2*pi/n))/8) for i in range(n)])

def piece(name, material=mat):
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    mesh.materials.append(material)
    uv=mesh.uv_layers.new(name='UVMap')
    for face,coords in zip(mesh.polygons,uvs):
        face.use_smooth=len(coords)==4
        for idx,st in zip(face.loop_indices,coords): uv.data[idx].uv=st
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    obj=bpy.data.objects.new(name,mesh)
    bpy.data.collections['Kenshin'].objects.link(obj)
    obj.parent=rig
    obj.matrix_parent_inverse=rig.matrix_world.inverted()
    obj.modifiers.new('Bind','ARMATURE').object=rig
    for idx,w in enumerate(weights):
        assert abs(sum(w.values())-1)<.001
        for key,val in w.items():
            assert key in rig.data.bones
            if val>.0001:
                group=obj.vertex_groups.get(key) or obj.vertex_groups.new(name=key)
                group.add([idx],val,'REPLACE')
    verts.clear();faces.clear();weights.clear();uvs.clear()

def tube(points,radii,slot,skin,n=8):
    rows=[]
    axis=V((0,1,0))
    for i,point in enumerate(points):
        d=(V(points[min(len(points)-1,i+1)])-V(points[max(0,i-1)])).normalized()
        if abs(d.dot(axis))>.98: axis=V((1,0,0))
        side=d.cross(axis).normalized()
        axis=side.cross(d).normalized()
        rows.append([V(point)+radii[i]*(axis*cos(a*2*pi/n)+side*sin(a*2*pi/n)) for a in range(n)])
    loft(rows,slot,skin)

def band(rows,slot,skin,n=18):
    loft([[(cx+rx*cos(t*2*pi/n),cy+ry*sin(t*2*pi/n),z) for t in range(n)]
          for z,rx,ry,cx,cy in rows],slot,skin)

def stud(p,d,skin):
    tube([p-d*.003,p+d*.004,p+d*.008],[.0075,.007,.003],1,skin,5)

# Shape the trouser legs around the greaves. Keep the original pleat UVs and skin.
def reshape(name,func):
    o=bpy.data.objects[name]
    m=o.matrix_world
    for v in o.data.vertices: v.co=m.inverted()@V(func(*(m@v.co)))
    o.data.update()

def cuff(x,y,z):
    if z>.61:return x,y,z
    k=max(0,min(1,(.61-z)/.55))
    cx=.089 if x>0 else -.089
    s=1-.48*k**4+.033*sin(93*x+27*z)
    return cx+(x-cx)*s,y*s,z+.29*k
reshape('KN_10_Hakama',cuff)
def jaw(x,y,z):
    k=exp(-((z-1.707)/.044)**2)
    # Round the chin, soften the eye socket shelf and model the lips in profile.
    m=exp(-(x/.022)**4)*max(0,min(1,y/.076))
    lips=(.003*exp(-((z-1.733)/.005)**2)-.002*exp(-((z-1.728)/.002)**2)+.0032*exp(-((z-1.724)/.004)**2))
    eye=.0026*exp(-((z-1.786)/.012)**2)*exp(-((abs(x)-.031)/.024)**2)
    return x*(1-.061*k),y+.003*k*max(0,min(1,y/.06))+m*lips+eye*(y>.045),z
reshape('KN_14_Head',jaw)
# Soften the angular transition between the temples and the jaw.
head=bpy.data.objects['KN_14_Head']
bm=bmesh.new()
bm.from_mesh(head.data)
cheeks=[v for v in bm.verts if 1.68<(head.matrix_world@v.co).z<1.8 and .032<abs((head.matrix_world@v.co).x)<.076]
for _ in range(3): bmesh.ops.smooth_vert(bm,verts=cheeks,factor=.42,use_axis_x=True,use_axis_y=True,use_axis_z=True)
bm.to_mesh(head.data)
bm.free()
portrait.face(stage,head)
# Drop fully hidden interior shell faces. The cloth material draws both sides in Unity.
for name in ['KN_10_Hakama','KN_05_Gi','KN_06_SleeveR','KN_07_SleeveL']:
    obj=bpy.data.objects[name]
    for modifier in list(obj.modifiers):
        if modifier.type=='SOLIDIFY': obj.modifiers.remove(modifier)
        elif modifier.type=='SUBSURF':
            modifier.levels=1
            modifier.render_levels=1
# New under-collar covers the opening even when the neck and sternum turn separately.
for name in ['KN_04_Tasuki','KN_09_Bow','KN_04_JubanV']:bpy.data.objects[name].hide_render=True
for sign,s in [(-1,'l'),(1,'r')]:
    arm='upperarm_'+s
    fore='lowerarm_'+s
    calf='calf_'+s
    cx=sign*.089
    def shoulder(p):
        w=max(0,min(.6,(.282-abs(p[0]))*5.2))
        return {arm:1-w,'clavicle_'+s:w*.8,'spine_03':w*.2}
    # Curved overlapping lames with turned lips. Segment each cap at the armpit.
    for j in range(3):
        start=.156+j*.066
        rad=.144-j*.011
        def pos(x,r,a):return V((sign*x,-.073+r*sin(a),1.527+r*cos(a)))
        arc=[(i/10-.5)*3.55 for i in range(11)]
        def section(x,r):
            return [pos(x-.017*(abs(a)/1.8)**4,r,a) for a in arc]+[pos(x-.017*(abs(a)/1.8)**4,r-.009,a) for a in reversed(arc)]
        loft([section(start,rad-.024),section(start+.03,rad-.009),section(start+.089,rad),section(start+.095,rad-.003)],0,shoulder)
        tube([pos(start+.09-.017*(abs(a)/1.8)**4,rad,a) for a in arc],[.0036]*11,1,shoulder,4)
        for a in [-1.33,-.47,.47,1.33]:
            stud(pos(start+.066,rad,a),V((0,sin(a),cos(a))),shoulder)
        for a in [-1.24,1.24]:
            tube([pos(start+x,rad+r,a) for x,r in [(.012,.005),(.037,.004),(.075,.001)]],[.006]*3,2,shoulder,6)
    piece('R7_Lamellar_'+s)
    def armring(rows,slot):
        tube([(sign*x,-.073,1.527) for x,r in rows],[r for x,r in rows],slot,fore,12)
    armring([(.54,.056),(.555,.061),(.619,.058),(.752,.047),(.767,.045)],2)
    armring([(.554,.061),(.56,.065),(.632,.061),(.739,.052)],0)
    for x,r in [(.567,.066),(.704,.057),(.744,.053)]:
        armring([(x-.008,r),(x+.008,r)],2)
        armring([(x+.006,r+.001),(x+.01,r+.001)],1)
    for i in range(6):
        d=V((0,sin(i*pi/3),cos(i*pi/3)))
        stud(V((sign*.568,-.073,1.527))+d*.066,d,fore)
    piece('R7_Bracers_'+s)
    def shin(rows,slot):band([(z,r,r*1.1,cx,-.04+.07*z) for z,r in rows],slot,calf,12)
    shin([(.08,.058),(.16,.059),(.33,.074),(.39,.082),(.409,.074)],2)
    shin([(.17,.061),(.32,.078),(.36,.08)],0)
    for z,r in [(.152,.064),(.21,.071),(.31,.081),(.36,.085)]:
        shin([(z-.012,r),(z+.012,r)],3)
        shin([(z+.009,r+.002),(z+.013,r+.002)],1)
        stud(V((cx,-.04+.07*z+r*1.1,z)),V((0,1,0)),calf)
    piece('R7_Greave_'+s)

for z,r in [(1.033,.178),(1.091,.167)]:
    band([(z-.027,r,.156,0,-.008),(z,r+.003,.159,0,-.008),(z+.027,r,.155,0,-.008)],2,'pelvis')
    band([(z+.017,r+.002,.158,0,-.008),(z+.022,r+.002,.158,0,-.008)],1,'pelvis')
    for i in range(12):
        d=V((cos(i*pi/6),sin(i*pi/6),0))
        stud(V((d.x*(r+.003),d.y*.159-.008,z)),d,'pelvis')
piece('R7_Belt')

# New woven scale panels. Main cloth and coloured lacquer use distinct UVs on the shared skin.
# Panels follow each thigh individually, so there is no rigid sheet across the stride.
def weave_maps():
    n=512
    y,x=np.mgrid[0:n,0:n]
    noise=np.random.default_rng(81)
    cloth=.891 + noise.normal(0,.048,x.shape) + .042*np.sin(x*1.7)*np.sin(y*.76)
    cloth+=.041*np.cos(x*.119+np.sin(y*.019))+.034*np.cos(x*.068)
    dist=np.minimum(np.minimum(x,n-1-x)*.6,np.minimum(y,n-1-y))
    # Interlocking woven diamonds and an embroidered cedar hem.
    quilt=np.minimum(np.abs((.64*x+y)%38-19),np.abs((.64*x-y)%38-19))
    cloth-=np.where(quilt<1.65,.151,0)
    line=(abs(dist-9)<1.6)|(abs(dist-16)<.75)
    motif=(abs(y-43-abs(x%84-42)*.68)<2.0)|(abs(y-36-abs(x%84-42)*.68)<1.1)
    stitch=(abs(dist-22)<1.3)&((x+y)%9<5)
    thread=(line|motif|stitch)&(dist>4)
    cloth=np.where(thread,1,cloth)
    rgb=np.stack((cloth,cloth,cloth),axis=2)*228
    rgb[thread]=255
    gloss=np.where(thread,.5,.17+noise.normal(0,.045,x.shape))
    mask=255*np.stack((thread*.35,.77+.15*cloth,0*x,gloss),2)
    tex=stage
    for suffix,data in [('BaseColor',rgb),('Mask',mask)]:
        m=data.shape[-1]
        with open(tex/('Armor_Panels_'+suffix+'.tga'),'wb') as file:
            file.write(struct.pack('<BBB9xHHBB',0,0,2,n,n,8*m,8 if m==4 else 0))
            file.write(np.clip(data[:,:,[2,1,0]+([3] if m==4 else [])],0,255).astype('uint8').tobytes())
    shader=exporter.flat_mat("Armor_Panels",(1,1,1,1))
    image=shader.node_tree.nodes.new('ShaderNodeTexImage')
    image.image=bpy.data.images.load(str(tex/'Armor_Panels_BaseColor.tga'))
    shader.node_tree.links.new(image.outputs[0],next(n for n in shader.node_tree.nodes if n.type=='BSDF_PRINCIPLED').inputs['Base Color'])
    return shader

panel=weave_maps()
def flap(xsign,side,angle,span,length,extra):
    # Wrapped panel with a raised angle at the corner and a double stitched welt.
    def point(u,t):
        a=angle+span*(u-.5)
        rx=.17+.113*t+extra
        ry=.153+.069*t+extra
        pleat=.009*sin(9*u+1.4*t)*t
        return V((xsign*(rx+pleat)*sin(a),-.009+(ry+pleat)*cos(a),1.053-length*t+.026*t**4*abs(2*u-1)**4))
    def skin(p):
        k=min(.93,max(0,(1.01-p[2])/.238))
        return {'pelvis':1-k,'thigh_'+side:k}
    m,n=6,5
    for i in range(n+1):
        for j in range(m+1):
            v=point(j/m,i/n)
            weights.append(skin(v))
            verts.append(v)
            if i*j:
                a=len(verts)-m-3
                faces.append([a,a+1,a+m+2,a+m+1])
                uvs.append([(x/m,1-y/n) for x,y in [(j-1,i-1),(j,i-1),(j,i),(j-1,i)]])
    piece('R7_Haori_'+side+'_'+str(round(angle*10)),panel)
    for u in [0,1]:
        tube([point(u,i/n) for i in range(n+1)],[.0045]*(n+1),2,skin,4)
    tube([point(j/m,1) for j in range(m+1)],[.0055]*(m+1),1,skin,4)
    for u in [.12,.88]:
        p=point(u,.89)
        stud(p,V((p.x,p.y,0)).normalized(),skin)
    piece('R7_HaoriTrim_'+side+'_'+str(round(angle*10)))

for xsign,side in [(-1,'l'),(1,'r')]:
    flap(xsign,side,.55,.80,.32,.003)
    flap(xsign,side,1.57,1.34,.39,.008)
    flap(xsign,side,2.636,.95,.35,.015)
    # Soft crossed leather harness behind the collar. Chest weights transition up the rib cage.
    def harness(p):
        k=min(1,max(0,(p[2]-1.11)/.38))
        return {'spine_01':(1-k)**2,'spine_02':2*k*(1-k),'spine_03':k*k}
    pts=[(xsign*.134,-.097,1.113),(xsign*.099,-.117,1.26),(xsign*.084,-.123,1.389),(xsign*.122,-.126,1.535)]
    tube(pts,[.015,.017,.017,.019],2,harness,7)
    for i in (1,2): stud(V(pts[i]),V((0,-1,0)),harness)
    piece('R7_Harness_'+side)

# Worn leather and brass clasp on the obi.
for y in [.162,-.172]:
    chain=[V((.047*sin(i*2*pi/16),y,1.046+.046*cos(i*2*pi/16))) for i in range(17)]
    tube(chain,[.008]*17,1,'pelvis',5)
piece('R7_ObiClasp')

# A heavy fur roll. Short overlapping tufts follow the rounded form in layers.
def mantle(p):
    w=max(0,min(.38,(abs(p[0])-.08)*3.6))
    return {'spine_03':1-w,'clavicle_'+('l' if p[0]<0 else 'r'):w}

def collar(a):
    return V((.157*sin(a),-.027-.131*cos(a),1.581+.033*cos(a)-.096*max(0,-cos(a))**2))

def throat(p):
    w=min(.7,max(0,(p[2]-1.535)*7))
    return {'spine_03':1-w,'neck_01':w}

band([(1.475,.119,.136,0,-.006),(1.53,.112,.142,0,-.004),(1.588,.09,.113,0,-.002),
      (1.623,.083,.087,0,-.004),(1.647,.079,.081,0,-.005)],3,throat,24)
for z,rx,ry in [(1.591,.092,.114),(1.61,.087,.101),(1.632,.083,.089)]:
    band([(z-.006,rx,.004+ry,0,-.005),(z+.009,rx-.002,ry,0,-.005)],2,throat,24)
piece('R7_Throat')
# A low-profile, dark lining anchors the groom to the shoulders, even through guard.
tube([collar(i*2.72/20) for i in range(-20,21)],[.059]*41,6,mantle,8)
piece("R7_Lining")
fur=portrait.hairs(stage)
for row in range(4):
    for i in range(58):
        a=(i-28.5)*.094+rnd(-.047,.047)
        d=V((sin(a),-cos(a),0))
        side=V((cos(a),sin(a),0))
        up=V((0,0,1))
        length=rnd(.79,1.23)
        spread=rnd(.028,.049)
        bend=rnd(-.04,.04)
        root=collar(a)
        # The top row covers the roll, the lower rows drape down the shoulder.
        start=[(-.058,.009),(-.024,.042),(.028,.038),(.05,.004)][row]
        arc=[(.005,.082),(.045,.079),(.076,.048),(.08,-.01)][row]
        crest=[(.063,.061),(.082,.04),(.088,-.015),(.09,-.057)][row]
        tip=[(.096,-.028),(.106,-.066),(.112,-.101),(.102,-.138)][row]
        shift=rnd(-.012,.012)
        for j,(rad,z) in enumerate((start,arc,crest,tip)):
            t=j/3
            for k in range(3):
                u=k-1
                mid=root+(rad*d+z*up)*length+side*bend*t+up*shift
                p=mid+u*spread*side+.009*(1-u*u)*(up*(1-t)+d*t)
                verts.append(p)
                weights.append(mantle(p))
                if k*j:
                    index=len(verts)-5
                    faces.append((index,index+1,index+4,index+3))
                    uvs.append([((k-1)*.5,(j-1)/3),(k*.5,(j-1)/3),(k*.5,j/3),((k-1)*.5,j/3)])
piece('R7_Mantle',fur)
# Tied high knot with curved wisps. Keep stray locks off the eyes.
for i in range(24):
    a=i*2.4
    p=V((.023*sin(a),-.044+.019*cos(a),1.887))
    d=V((sin(a),cos(a)*.73-.61,0))
    tube([p,p+d*.014+V((0,0,.041)),p+d*.043+V((0,0,rnd(.05,.072))),
          p+d*rnd(.05,.069)+V((0,0,rnd(.006,.034)))],[.016,.017,.013,.001],7,'Head',5)
for s in [-1,1]:
    for i in range(6):
        x=i*.007
        tube([(s*x,.05,1.888),(s*(x+.014),.078-x*.42,1.916),(s*(.055+x*.52),.062-x,1.891),
              (s*(.074+x*.28),.033-x,1.835-rnd(0,.052))],[.012,.011,.007,.0006],7,'Head',5)
    tube([(s*.034,.061,1.881),(s*.066,.085,1.853),(s*.079,.08,1.81),(s*.078,.065,1.754)],
         [.006,.005,.003,.0006],7,'Head',5)
piece('R7_Knot')

# Sample the existing two-hand chains, add keyed arcs in armature space above the pelvis.
rig.data.pose_position='POSE'
scene=bpy.context.scene
def response(name,base,keys):
    rig.animation_data.action=bpy.data.actions[base]
    scene.frame_set(1)
    rest={b.name:b.matrix_basis.copy() for b in rig.pose.bones}
    action=bpy.data.actions.new(name)
    action.use_fake_user=True
    rig.animation_data.action=action
    for frame,pitch,twist,nod in keys:
        for b in rig.pose.bones: b.matrix_basis=rest[b.name]
        bpy.context.view_layer.update()
        for bone,angle,yaw in [('spine_01',pitch*.38,twist*.35),('spine_03',pitch*.62,twist*.65),('Head',nod,-twist*.35)]:
            b=rig.pose.bones[bone]
            m=b.matrix.copy()
            m=(Quaternion((0,0,1),radians(yaw))@Quaternion((1,0,0),radians(angle))).to_matrix().to_4x4()@m
            m.translation=b.matrix.translation
            b.matrix=m
            bpy.context.view_layer.update()
        for b in rig.pose.bones:
            for key in ('location','rotation_quaternion' if b.rotation_mode=='QUATERNION' else 'rotation_euler','scale'):
                b.keyframe_insert(data_path=key,frame=frame,group=b.name)
    exporter.CLIPS+=(name,)
response('Brace','Katana_Block',[(1,4,0,8),(3,1,4,4),(6,4,2,6),(10,3,2,5),(16,4,1,6)])
response('Absorb','Katana_Block',[(1,4,1,6),(3,15,-5,1),(5,11,-3,4),(8,2,3,6),(11,4,1,6)])
response('Flinch','Katana_Hold',[(1,0,0,0),(3,16,13,6),(5,11,16,10),(8,-5,8,-6),(11,-3,2,-2),(13,0,0,0)])
rig.animation_data.action=bpy.data.actions['Katana_Hold']
scene.frame_set(1)
tex.image.pack()
next(n for n in panel.node_tree.nodes if n.type=='TEX_IMAGE').image.pack()
bpy.ops.wm.save_as_mainfile(filepath=str(home/'Ronin2_r7.blend'),relative_remap=True)
print(exporter.export(str(stage/'Ronin_r7.fbx')))
