"""Fit dormant sim joints to Hanae's actual hair, layered hems and cuff cloth.
Called in rest pose by r12_outfit.py. All distances are metres in Blender world.
"""
import bpy
from mathutils import Vector as V


def ease(a,b,x):
    u=max(0,min(1,(x-a)/(b-a)))
    return u*u*(3-2*u)


def fit(rig):
    # The old action set still contains unused keys for the former long coat.
    # Remove only those helper curves so the rest pose anchors the spring solver.
    loose={b.name for b in rig.data.bones if b.name.startswith(('haori_', 'hair_tail_'))}
    assert len(loose)==13
    for action in bpy.data.actions:
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for fc in list(bag.fcurves):
                        if fc.data_path.split('"')[1:2] and fc.data_path.split('"')[1] in loose:
                            bag.fcurves.remove(fc)
    rig.animation_data.action = None
    for k in loose:
        pb=rig.pose.bones[k]
        pb.location=(0,0,0)
        pb.rotation_quaternion=(1,0,0,0)
        pb.scale=(1,1,1)
    for ob in bpy.context.selected_objects:
        ob.select_set(False)
    rig.hide_set(False)
    rig.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.object.mode_set(mode='EDIT')
    bones=rig.data.edit_bones
    inv=rig.matrix_world.inverted()
    # The two back coat joints of the old tunic have no weights on R11. The
    # split back shares the coat chains below, leaving one joint per sleeve.
    for k in loose:
        bones[k].use_connect=False
    bones['haori_back_01'].name='sleeve_l'
    bones['haori_back_02'].name='sleeve_r'

    def chain(names,parent,knots):
        for name,start,end in zip(names,knots,knots[1:]):
            b=bones[name]
            b.parent=bones[parent]
            b.head=inv@V(start)
            b.tail=inv@V(end)
            b.roll=0
            parent=name

    chain(['hair_tail_01','hair_tail_02','hair_tail_03'],'Head',
          [(0,-.146,1.673),(.009,-.213,1.658),(-.026,-.271,1.591),(-.025,-.321,1.494)])
    for side,sign in (('l',-1),('r',1)):
        chain(['haori_front_'+side+'_01','haori_front_'+side+'_02'],'skirt_'+side,
              [(.162*sign,.121,.827),(.204*sign,.135,.654),(.234*sign,.146,.466)])
        chain(['haori_side_'+side+'_01','haori_side_'+side+'_02'],'coat_'+side,
              [(.141*sign,-.163,.881),(.157*sign,-.205,.718),(.183*sign,-.261,.538)])
        chain(['sleeve_'+side],'upperarm_'+side,
              [(.24*sign,-.055,1.47),(.414*sign,-.054,1.47)])
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.update()

    totals={}
    def assign(o,v,weights):
        for name,amount in weights.items():
            group=o.vertex_groups.get(name) or o.vertex_groups.new(name=name)
            if amount<.00001:
                group.remove([v.index])
            else:
                group.add([v.index],amount,'REPLACE')
                totals[name]=totals.get(name,0)+1

    for key in ('R10_43_Hair','R10_46_Fringe','R10_44_Bindings'):
        o=bpy.data.objects[key]
        for v in o.data.vertices:
            weights={o.vertex_groups[g.group].name:g.weight for g in v.groups}
            tag=next((t for t in ('crest','tail_l','tail_r') if weights.get(t,0)>.0001),None)
            if not tag:continue
            p=o.matrix_world@v.co
            # The long fall descends behind the collar. Project onto the
            # rest arc, not simply the height, so upper strands stay bound.
            t=(-p.y-.144)+max(0,1.67-p.z)*.52
            root=ease(0,.061,t)
            bend=ease(.045,.117,t)
            tip=ease(.128,.218,t)
            tie=weights[tag]*(.06 if tag=='crest' else .17)
            amount=(1-tie)*root
            assign(o,v,{'Head':1-tie-amount,tag:tie,
                        'hair_tail_01':amount*(1-bend),'hair_tail_02':amount*(bend-tip),'hair_tail_03':amount*tip})

    for o in bpy.data.collections['Kenshin'].objects:
        if not o.name.startswith(('R8_11_Panel','R8_12_SplitBack','R8_02_Sleeves')):continue
        for v in o.data.vertices:
            p=o.matrix_world@v.co
            weights={o.vertex_groups[g.group].name:g.weight for g in v.groups}
            for side in ('l','r'):
                sleeve='upperarm_'+side
                if sleeve in weights:
                    w=weights[sleeve]
                    cuff=w*.79*ease(.247,.39,abs(p.x))
                    assign(o,v,{sleeve:w-cuff,'sleeve_'+side:cuff})
                for src,chain_name in (('skirt_','haori_front_'),('coat_','haori_side_')):
                    key=src+side
                    if key not in weights: continue
                    w=weights[key]
                    a=w*ease(.89,.68,p.z)
                    b=a*ease(.754,.55,p.z)
                    assign(o,v,{key:w-a,chain_name+side+'_01':a-b,chain_name+side+'_02':b})
    print('R12 anchors',totals)
    assert len(rig.data.bones)==100
    assert all(totals[n]>25 for n in ('hair_tail_01','hair_tail_02','hair_tail_03','sleeve_l','sleeve_r'))
    return totals
