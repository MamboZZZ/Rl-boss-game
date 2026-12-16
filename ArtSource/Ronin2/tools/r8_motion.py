"""R8 upper-body animation for the original Arena rig.
Coordinates are body relative, in metres, X across, Y forward, Z up. Every
pose is evaluated against the pelvis of the Unity locomotion reference.
The rendering layer consumes the keys and never drives the gameplay root.
"""
import bpy, math
from math import radians as rad, degrees, atan2, asin, sin, cos, pi, sqrt
from mathutils import Matrix, Quaternion, Vector as V
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
I=Matrix.Identity(4)
def rotate(axis,x):
    return Quaternion(axis,rad(x)).to_matrix().to_4x4()
def orient(heading,pitch,roll):
    return rotate(Z,-heading)@rotate(X,pitch)@rotate(Y,roll)
def at(m,p):
    v=m.copy()
    v.translation=p
    return v
def turn(a,b):
    return a.normalized().rotation_difference(b.normalized()).to_matrix().to_4x4()
def unit(v):
    return v.normalized()
def sample(keys,f):
    if f<=keys[0][0]:return list(keys[0][1:])
    if f>=keys[-1][0]:return list(keys[-1][1:])
    for i,(a,b) in enumerate(zip(keys,keys[1:])):
        if f>b[0]:continue
        prev=keys[max(0,i-1)];nxt=keys[min(len(keys)-1,i+2)]
        dt=b[0]-a[0];t=(f-a[0])/dt
        def tangent(x,y,dx,dy):
            if x*y<=0:return 0.
            return 2.0/(dx/x+dy/y)
        vals=[]
        for n in range(1,len(a)):
            da=a[n]-prev[n];diff=b[n]-a[n];db=nxt[n]-b[n]
            m0=tangent(da,diff,a[0]-prev[0],dt)*dt
            m1=tangent(diff,db,dt,nxt[0]-b[0])*dt
            vals.append(a[n]+diff*t*t*(3-2*t)+m0*t*(1-t)**2-m1*(1-t)*t*t)
        return vals

class Animator:
    def __init__(self,rig):
        self.rig=rig
        self.pb=rig.pose.bones
        self.scene=bpy.context.scene
        def select(name,f=1):
            rig.animation_data.action=bpy.data.actions[name]
            self.scene.frame_set(f)
            bpy.context.view_layer.update()
        def world(n):return rig.matrix_world@self.pb[n].matrix
        select('Idle_swordRight')
        pelvis=world('pelvis')
        self.lower={b.name:b.matrix_basis.copy() for b in self.pb}
        select('Katana_Hold')
        parent=pelvis@world('pelvis').inverted()
        self.ref={b.name:parent@world(b.name) for b in self.pb}
        self.base={b.name:b.matrix_basis.copy() for b in self.pb}
        self.rest={b.name:rig.matrix_world@b.bone.matrix_local for b in self.pb}
        self.head=at(self.rest['Head'],V((0,0,0)))
        self.hands=[self.ref['hand_'+q].translation for q in ('l','r')]
        self.mid=(self.hands[0]+self.hands[1])*.5
        item=bpy.data.objects['Katana']
        origin=parent@item.matrix_world.translation
        tip=max([parent@item.matrix_world@v.co for v in item.data.vertices],key=lambda v:(v-origin).length_squared)
        d=(tip-origin).normalized()
        self.rotation=orient(degrees(atan2(d.x,d.y)),degrees(asin(d.z)),0).inverted()
        self.limit=0.
        self.maxerr=0.
    def key(self,bone,basis,f):
        b=self.pb[bone]
        p,q,s=basis.decompose()
        b.rotation_mode='QUATERNION'
        if bone in self.last and self.last[bone].dot(q)<0:q.negate()
        self.last[bone]=q
        b.location=p;b.rotation_quaternion=q;b.scale=s
        for prop in ['location','rotation_quaternion','scale']:
            b.keyframe_insert(data_path=prop,frame=f,group=bone)
    def pose(self,params):
        # Rotation about each local pivot is composed in world space for precise arcs.
        pitch,yaw,bank,x,y,z,a,e,r,look,nod,spread=params
        d=self.ref;pose={'pelvis':d['pelvis']}
        def follow(n):
            k=self.pb[n].parent.name
            return pose[k]@d[k].inverted()@d[n]
        for name,k in [('spine_01',.32),('spine_02',.3),('spine_03',.38)]:
            m=follow(name)
            pose[name]=at(rotate(Z,k*yaw)@rotate(X,-pitch*k)@rotate(Y,k*bank)@m,m.translation)
        neck=follow('neck_01')
        pose['neck_01']=at(rotate(X,7+.39*pitch)@rotate(Z,-.34*yaw)@neck,neck.translation)
        head=follow('Head')
        pose['Head']=at(orient(look,nod,.23*bank)@self.head,head.translation)
        R=orient(a,e,r)@self.rotation
        cen=V((x,y,z))
        for sign,q in [(-1,'l'),(1,'r')]:
            clav='clavicle_'+q
            m=follow(clav)
            pose[clav]=at(rotate(Z,sign*spread)@rotate(Y,-sign*(z-1.025)*22)@m,m.translation)
        goals=[]
        for sign,q in [(-1,'l'),(1,'r')]:
            arm='upperarm_'+q
            fore='lowerarm_'+q
            hand='hand_'+q
            aa=follow(arm)
            root=aa.translation
            u=d[fore].translation-d[arm].translation
            v=d[hand].translation-d[fore].translation
            dp=R.to_3x3()@(d[hand].translation-self.mid)
            goals.append((sign,arm,fore,hand,root,u,v,dp))
        # Project the two wrists as one unit. Independent arm clamping opens the grip.
        for _ in range(6):
            for sign,arm,fore,hand,root,u,v,dp in goals:
                vec=cen+dp-root;limit=u.length+v.length-.012
                if vec.length>limit:cen-=vec.normalized()*(vec.length-limit)
        self.limit=max(self.limit,(cen-V((x,y,z))).length)
        for sign,arm,fore,hand,root,u,v,dp in goals:
            goal=cen+dp
            axis=goal-root;dist=axis.length;axis.normalize()
            pole=V((sign*(.84+spread*.015),-.31,-.87+.33*max(0,z-1.05)))
            bend=(pole-axis*axis.dot(pole)).normalized()
            proj=(dist**2+u.length**2-v.length**2)/(2*dist)
            mid=root+axis*proj+bend*sqrt(max(0,u.length**2-proj**2))
            upper=turn(u,mid-root)
            pose[arm]=at(upper@d[arm],root)
            lower=turn(upper.to_3x3()@v,goal-mid)@upper
            pose[fore]=at(lower@d[fore],mid)
            pose[hand]=at(R@d[hand],goal)
            self.maxerr=max(self.maxerr,abs((goal-mid).length-v.length))
        return pose
    def animate(self,name,keys):
        if name in bpy.data.actions:bpy.data.actions[name].name='Source7_'+name
        act=bpy.data.actions.new(name)
        act.use_fake_user=True
        self.rig.animation_data.action=act
        self.last={};self.limit=0.;self.maxerr=0.
        const=self.pose(keys[0][1:])
        for b in self.pb:
            n=b.name
            if n in const and n!='pelvis':continue
            use=self.lower[n] if n in ['pelvis','root'] or n.startswith(('calf','thigh','ball','foot')) else self.base[n]
            self.key(n,use,1)
        # One sampled key per frame through contact, with adjacent keys sharing quaternion hemisphere.
        for f in range(1,keys[-1][0]+1):
            pose=self.pose(sample(keys,f))
            for n,m in pose.items():
                if n=='pelvis':continue
                parent=self.pb[n].parent.name
                local=self.rest[n].inverted()@self.rest[parent]@pose[parent].inverted()@m
                self.key(n,local,f)
        assert self.maxerr<.004,(name,self.maxerr)
        print('ANIM',name,keys[-1][0],'frames, paired reach correction mm',round(self.limit*1000,1),'chain residual',round(self.maxerr*1000,3))

# key rows: frame, bend, shoulder turn, tilt, hand centre XYZ, heading/elevation/roll,
# gaze heading and elevation, clavicle spread. Times match the existing hit cues.
READY=(-6,20,1, .058,.283,1.006, 16,24,0, 1,-3,4)
GUARD=(-1,30,1, .145,.284,1.228, -59,56,-10, -2,-4,9)
JOG=(5,18,-3,.143,.245,.981,35,16,-9,-1,-5,5)
def k(f,pose):return (f,*pose)
def build(rig,exporter):
    a=Animator(rig)
    a.animate('Katana_Hold',[k(1,READY),
        (15,-7.8,21,.1, .05,.276,1.025, 14,25.8,-1, 0,-2,5),
        (29,-5.5,18,1.2, .065,.285,1.004, 18,21,1, -1,-3.3,3),
        (41,-5.8,19.2,1.7, .06,.29,.995, 17,22,.7, .4,-3.5,3.4),k(51,READY)])
    a.animate('Brace',[k(1,READY),
        (3,-3,27,.6,.14,.315,1.136,-23,48,-12,0,-3,7),
        (5,1,33,2,.155,.295,1.251,-63,53,-14,-2,-6,10),
        (8,-.6,31,1,.151,.281,1.219,-57,57,-9,-2,-4,8),
        k(13,GUARD),k(19,GUARD)])
    a.animate('Absorb',[k(1,GUARD),
        (2,-5,24,-3,.108,.218,1.271,-68,52,-19,-6,-8,4),
        (4,-9,18,-6,.071,.211,1.291,-75,47,-17,-8,-7,1),
        (6,-4,23,-3,.12,.237,1.258,-69,54,-12,-5,-6,6),
        (9,.7,32,1,.146,.307,1.221,-56,59,-8,-1,-3,10),k(11,GUARD)])
    a.animate('Flinch',[k(1,READY),
        (2,-14,8,-6,.149,.202,.992,36,20,-8,9,5,1),
        (4,-18,-4,-8,.214,.128,1.035,57,23,-17,18,6,-3),
        (6,-12,4,-4,.184,.187,.985,46,11,-12,11,-1,0),
        (9,1,21,1,.099,.272,.93,18,12,-3,-1,-9,4),k(13,READY)])
    a.animate('Katana_Stagger',[k(1,GUARD),
        (3,-12,13,-8,.206,.161,1.323,-20,82,-8,9,7,-2),
        (6,-25,-5,-12,.301,.019,1.408,47,78,18,23,15,-5),
        (10,-27,-10,-13,.343,-.041,1.277,78,61,22,28,12,-6),
        (15,-16,2,-9,.272,.042,1.105,82,18,11,15,2,-2),
        (19,9,20,-4,.16,.145,.857,62,-4,4,-1,-17,2),
        (24,12,31,2,.023,.254,.841,24,1,-3,-5,-13,5),
        (29,-3,22,2,.039,.28,.97,13,19,-1,0,-5,6),k(33,READY)])
    # Diagonal and returning cuts. Every attack starts and ends at the shared ready pose.
    a.animate('Katana_N1',[k(1,READY),
        (3,-9,9,-2,.161,.208,1.026,46,33,3,1,-3,4),
        (5,-10,-6,-5,.28,.055,1.16,87,34,5,2,-3,1),
        (7,-4,12,-3,.246,.271,1.167,51,18,-2,0,-5,7),
        (8,2,31,1,.022,.414,1.061,4,0,-6,-1,-5,10),
        (10,7,55,5,-.276,.315,.955,-56,-14,-12,-7,-9,7),
        (13,9,64,7,-.338,.196,.913,-92,-14,-17,-12,-10,4),
        (16,6,55,5,-.271,.244,.916,-75,-9,-8,-6,-7,6),
        (21,-4,26,2,-.02,.306,.954,-8,13,-2,0,-4,5),k(25,READY)])
    a.animate('Katana_N2',[k(1,READY),
        (3,-5,35,4,-.09,.264,1.024,-31,23,-7,-3,-4,6),
        (5,-3,57,7,-.248,.207,1.079,-89,18,-14,-5,-5,4),
        (7,-2,49,4,-.229,.32,1.049,-59,8,-6,-3,-5,8),
        (8,3,33,1,-.039,.409,1.086,-5,3,0,-2,-4,10),
        (10,1,8,-5,.255,.251,1.132,56,16,9,4,-4,5),
        (13,-4,-6,-8,.302,.065,1.146,96,24,15,9,-4,0),
        (18,-8,8,-2,.194,.176,1.053,60,22,4,3,-3,3),k(25,READY)])
    a.animate('Katana_N3',[k(1,READY),
        (6,-8,6,1,.212,.17,1.016,64,15,7,2,-4,4),
        (13,-5,-9,-1,.288,.004,.951,102,-13,14,5,-4,1),
        (16,1,-4,-5,.261,.082,.862,82,-26,9,3,-6,2),
        (18,5,19,-3,.132,.341,.97,32,-15,1,0,-7,8),
        (20,-1,38,2,-.104,.39,1.167,-13,13,-7,-4,-2,10),
        (22,-6,52,7,-.217,.301,1.316,-45,40,-17,-6,0,6),
        (26,-9,59,8,-.251,.256,1.346,-62,62,-17,-7,2,3),
        (30,-8,42,3,-.125,.293,1.203,-27,48,-6,-4,0,4),k(37,READY)])
    a.animate('Katana_N4',[k(1,READY),
        (4,-11,8,-3,.204,.218,1.271,49,69,1,-1,-2,4),
        (6,-13,11,-5,.169,.208,1.456,19,99,-6,-1,1,7),
        (7,-5,17,-3,.141,.289,1.31,11,68,-5,0,-3,8),
        (9,4,35,1,-.022,.394,1.088,-8,8,-4,0,-8,10),
        (11,11,49,4,-.187,.336,.905,-32,-28,-11,-2,-11,8),
        (14,14,53,6,-.232,.228,.832,-48,-39,-18,-6,-14,4),
        (19,3,36,3,-.113,.275,.896,-23,-14,-8,-1,-7,5),k(26,READY)])
    a.animate('Katana_Heavy',[k(1,READY),
        (4,-7,12,-3,.173,.195,1.154,45,53,5,1,-3,2),
        (8,-14,-1,-5,.238,.077,1.453,18,113,-4,1,-1,-1),
        (10,-16,1,-6,.188,.094,1.541,8,129,-9,1,0,-2),
        (11,-12,7,-5,.164,.166,1.513,7,113,-8,1,-1,0),
        (12,-6,13,-3,.128,.27,1.411,7,78,-7,0,-3,6),
        (14,6,32,1,-.038,.401,1.127,-8,11,-5,-2,-9,10),
        (16,14,51,7,-.222,.305,.881,-48,-29,-19,-7,-13,8),
        (20,18,66,8,-.329,.178,.818,-88,-32,-26,-13,-18,2),
        (23,16,62,7,-.311,.171,.803,-86,-28,-23,-9,-13,0),
        (28,10,51,5,-.245,.227,.86,-65,-14,-9,-3,-7,2),
        (34,-3,30,2,-.052,.266,.944,-17,12,-4,-1,-4,4),
        (39,-7,21,1,.043,.285,1.013,13,25,-1,0,-3,6),k(42,READY)])
    a.animate('Stride',[k(1,JOG),
        (5,8,13,-5,.173,.227,.963,42,10,-11,1,-7,5),
        (10,3,23,1,.074,.268,1.071,19,24,-4,0,-3,7),
        (13,4,28,3,.039,.264,1.058,12,22,1,0,-4,6),
        (17,7,31,5,.016,.261,.99,8,13,-1,-1,-6,5),
        (22,3,21,-1,.11,.246,1.043,27,22,-7,0,-3,6),k(25,JOG)])
    a.animate('Footwork',[k(1,READY),
        (8,-2,17,-2,.091,.244,.979,25,18,-3,1,-4,4),
        (16,-6,21,2,.05,.273,1.018,14,27,3,-1,-3,6),
        (24,-3,26,3,.028,.281,.986,8,16,1,0,-5,3),k(31,READY)])
    a.animate('Plant',[k(1,JOG),
        (3,10,15,-5,.165,.29,.946,38,5,-12,0,-8,7),
        (5,12,18,-4,.128,.31,.921,29,1,-8,0,-9,8),
        (8,6,24,1,.076,.305,.948,16,6,-3,-1,-6,7),
        (12,-4,23,2,.041,.277,1.007,11,21,1,0,-3,5),
        (15,-7,20,1,.057,.273,1.021,17,26,-1,1,-2,4),k(18,READY)])
    a.animate('Slip',[k(1,READY),
        (3,4,11,-3,.176,.22,.939,48,7,-9,0,-8,3),
        (6,11,6,-6,.236,.122,.867,67,1,-15,2,-10,0),
        (9,8,14,-4,.197,.205,.911,54,8,-11,1,-7,5),
        (11,7,21,-2,.146,.282,.947,34,12,-6,1,-6,7),
        (14,-3,23,2,.071,.284,1.003,19,21,2,-1,-4,4),k(16,READY)])
    exporter.CLIPS+=('Stride','Footwork','Plant','Slip')
