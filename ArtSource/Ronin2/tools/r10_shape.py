"""Hanae, original adult body proportions and fitting. Blender 5.3, metres in rest space.
The actual collision body and the root of the actions are not part of this operation.
"""
from r8_mesh import *
from pathlib import Path
import json

# Measured landmarks of the fitted doublet, not a uniform transform.
station=[(0,0),(0.105,.101),(.575,.558),(1,.986),(1.13,1.105),(1.26,1.219),
         (1.398,1.342),(1.527,1.47),(1.576,1.514),(1.677,1.619),(1.79,1.73),(1.92,1.854),(2.06,1.983)]
def level(h):
    return interp(station,h)[0] if h>0 else h
def limb(p):
    x,y,z=p
    sign=1 if x>=0 else -1
    a=abs(x)
    u,r=interp([(0,0,.81),(.123,.107,.83),(.203,.1735,.86),(.36,.317,.857),
                (.488,.438,.865),(.62,.563,.866),(.772,.704,.88),(.89,.8078,.88),(1.084,.9785,.88)],a)
    y=-.0715+(y+.073)*r+.018
    return V((sign*u,y,1.47+(z-1.527)*r))
def leg(p):
    x,y,z=p
    sign=1 if x>=0 else -1
    centre=.093+.007*ease(.27,.98,z)
    # Fitted calf, wider pelvis. All the way down to the articulated toe pivots.
    r=interp([(0,.878),(.16,.878),(.41,.855),(.58,.887),(.8,.899),(1,.925),(1.2,.975)],z)[0]
    x=sign*centre+(x-sign*.089)*r
    return V((x,y*(.921-.047*ease(0,.4,z)),level(z)))
def core(p):
    x,y,z=p
    rad,depth=interp([(.35,1.01,1.03),(.82,1.035,1.04),(.95,1.052,1.026),
        (1.025,.96,.946),(1.083,.904,.882),(1.144,.872,.852),(1.219,.878,.859),
        (1.33,.901,.899),(1.398,.88,.898),(1.465,.838,.856),
        (1.525,.825,.843),(1.6,.857,.825),(1.8,.855,.844)],z)
    # A single shallow convex breastplate held clear of the ribcage, under both cross-belts.
    projection=.029*exp(-((z-1.379)/.081)**2)*ease(.028,.122,y)*exp(-(x/.17)**4)
    return V((x*rad, y*depth+projection,level(z)))
def attachment(p):
    return V((p.x*.858,.006+(p.y-.009)*.903,level(p.z)))
def rig_landmark(name,point):
    if name.startswith(('upperarm_','lowerarm_','hand_','weapon_','index_','thumb_','pinky_','ring_','middle_','sleeve_','clavicle_')):
        return limb(point)
    if name.startswith(('thigh_','calf_','ball_','foot_')):return leg(point)
    if name in ('Head','neck_01','crest') or name.startswith(('tail_','hair_')):return attachment(point)
    if name=='root':return point
    return core(point)

def resize_rig(out):
    rig.animation_data.action=None
    for b in rig.pose.bones:b.matrix_basis=Matrix.Identity(4)
    rig.data.pose_position='REST'
    rig.hide_set(False)
    bpy.context.view_layer.objects.active=rig;rig.select_set(True);bpy.context.view_layer.update()
    matrix=rig.matrix_world.copy(); inv=matrix.inverted()
    bones={b.name:(matrix@b.head_local,matrix@b.tail_local) for b in rig.data.bones}
    bpy.ops.object.mode_set(mode='EDIT')
    db=rig.data.edit_bones
    for b in db:b.use_connect=False
    for name,points in bones.items():
        b=db[name];roll=b.roll
        p,t=[rig_landmark(name,k) for k in points]
        if name=='crest':p,t=V((0,-.081,1.837)),V((0,-.211,1.774))
        if name.startswith('tail_'):
            s=-1 if name.endswith('_l') else 1
            p,t=V((s*.031,-.103,1.827)),V((s*.073,-.184,1.603))
        b.head=inv@p;b.tail=inv@t;b.roll=roll
    for s,side in [(-1,'l'),(1,'r')]:
        for where,h in [('lidU',1.732),('lidD',1.725),('brow',1.751),('iris',1.727)]:
            x=s*.036
            b=db.new(where+'_'+side)
            b.parent=db['Head'];b.use_connect=False;b.use_deform=True
            b.head=inv@V((x,.067,h));b.tail=inv@V((x,.094,h))
        tuft=db.new('tress_'+side)
        tuft.parent=db['Head'];tuft.use_connect=False;tuft.use_deform=True
        tuft.head=inv@V((s*.062,.07,1.778))
        tuft.tail=inv@V((s*.073,.057,1.679))
    lower=db.new('chin')
    lower.parent=db['Head'];lower.use_connect=False;lower.use_deform=True
    lower.head=inv@V((0,.035,1.663));lower.tail=inv@V((0,.052,1.616))
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.update()
    proof={}
    for name in ('pelvis','thigh_r','calf_r','foot_r','spine_02','neck_01','Head','upperarm_r','lowerarm_r','hand_r'):
        before=bones[name];b=rig.data.bones[name];after=[matrix@b.head_local,matrix@b.tail_local]
        proof[name]=dict(before=[list(v) for v in before],after=[list(v) for v in after])
    (out/'anthropometry.json').write_text(json.dumps(proof,indent=1))
    print('R10 landmarks',*(round(proof[k]['after'][0][0],4) for k in ['thigh_r','upperarm_r','lowerarm_r','hand_r']))

def fit(out):
    body=[o for o in bpy.data.collections['Kenshin'].objects if o.type=='MESH' and not o.hide_render]
    for ob in body:
        name=ob.name
        if name.startswith(('R8_40','R8_41','R8_42','R8_43')):
            ob.hide_render=True;ob.hide_set(True);continue
        # Face, ponytail and forehead tie were built in the new rest space.
        if name.startswith(('R10_4','R10_5')):continue
        if name in ['Katana','Saya']:continue
        inv=ob.matrix_world.inverted()
        for v in ob.data.vertices:
            p=ob.matrix_world@v.co
            if name=='KN_00_Base' or name.startswith(('R8_21','R10_22')):
                q=limb(p)
            elif name.startswith(('R8_02','R8_20')):
                q=core(p).lerp(limb(p),ease(.125,.241,abs(p.x)))
            elif name.startswith(('R8_10_Pleats','R8_22_Gaiters')):
                q=leg(p)
            elif name.startswith(('R8_11','R8_12','R8_10_Under')):
                # Let the split panels skim the thighs with a separate outer hem.
                q=core(p)
                q.x*=1+.039*ease(1,.7,p.z)
                q.y*=1+.018*ease(1,.74,p.z)
            else:q=core(p)
            if name.startswith('R8_20_Lamellae_'):
                # The inner plate needs to float over the clavicle in high guard.
                # A softer bend follows the outside of the arm without folding into the neck.
                side=name[-1]
                x=abs(q.x)
                k=.26+.493*min(1.,max(0.,(x-.183)/.187))
                for bone,w in [('upperarm_'+side,k),('clavicle_'+side,.84*(1-k)),('spine_03',.16*(1-k))]:
                    ob.vertex_groups[bone].add([v.index],w,'REPLACE')
                q.x+=(.007+.009*ease(.295,.151,x))*(1 if q.x>0 else -1)
            if name.startswith('R8_02_Sleeves_'):
                side=name[-1]
                x=abs(q.x)
                k=ease(.149,.334,x)*.78+.22*ease(.299,.39,x)
                for bone,w in [('upperarm_'+side,k),('clavicle_'+side,.76*(1-k)),('spine_03',.24*(1-k))]:
                    ob.vertex_groups[bone].add([v.index],w,'REPLACE')
            v.co=inv@q
        ob.data.update()
    resize_rig(out)
