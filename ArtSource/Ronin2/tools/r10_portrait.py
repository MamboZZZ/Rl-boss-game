"""Hanae. Adult ronin. Sculpt built over Dan Ulrich's CC0 realistic head topology.
Source coordinates are in metres, transformed onto the new skull and neck. +Y forward.
"""
from r8_mesh import *
import r10_maps
import sys

if '--r11' in sys.argv:
    import r11_style as style
    import r11_mouth
else:
    style=None

from mathutils import Quaternion
MANE,IRIS,FRINGE=23,24,25
class Form(Tailor):
    def face(self,idx,uv,slot,smooth=True):
        super().face(idx,uv,slot,smooth)
        if slot in (MANE,FACE,FUR,IRIS,FRINGE): self.slots[-1]={MANE:'R10_Mane',IRIS:'R10_Iris',FACE:'R10_Visage',FUR:'R10_Mantle',FRINGE:'R10_Fringe'}[slot]
    def finish(self,name,recalc=True):
        obj=super().finish('Study_'+name,recalc)
        obj.name=obj.data.name='R10_'+name
        obj.modifiers[0].name='R10 armature'
        return obj

import gzip, json
from pathlib import Path
from mathutils.bvhtree import BVHTree

def sculpt(v,globe=False):
    x,y,z=v
    d=abs(x);side=1 if x>0 else -1
    def lump(a,b,w,h):
        r=((d-a)/w)**2+((z-b)/h)**2
        return exp(-r)*ease(.06,.103,y) if r<17 else 0.
    # Malar plane, jaw, chin pad, nasal bridge, philtrum, fuller lower eyelid.
    jaw=lump(.046,1.455,.036,.041)
    X=x*(1.101-.102*jaw+.006*lump(.053,1.507,.02,.022))
    X-=side*.0018*lump(.014,1.499,.009,.015)
    X+=side*.0015*lump(.023,1.478,.009,.019)
    X-=side*.0011*lump(.031,1.534,.021,.024)
    Y=(y-.055)*1.093+.003
    Y+=.0034*lump(.043,1.514,.022,.018)-.0016*lump(.041,1.479,.014,.021)
    Y-=.00347*lump(.003,1.502,.02,.012)
    Y+=.0009*lump(.006,1.522,.0065,.023)+.0015*lump(.033,1.524,.018,.0052)
    Y+=.0011*lump(.004,1.445,.018,.009)-.0005*lump(.01,1.457,.012,.003)
    Y-=.0021*lump(.015,1.469,.02,.014)
    Y+=.0009*lump(.027,1.548,.018,.007)
    Y+=.0012*lump(.034,1.521,.019,.012)+.00082*lump(.012,1.463,.015,.005)
    Z=1.727+(z-1.5344)*1.114-.0029*lump(.003,1.422,.018,.015)
    Z+=.0015*lump(.041,1.534,.011,.013)+.00063*side*lump(.033,1.536,.018,.021)
    Z+=.00085*side*lump(.022,1.467,.012,.009)+.00164*lump(.024,1.465,.009,.008)
    # Soften the upper lid and wind it over the eye rather than pushing the iris back.
    # Keep the interior edge loop with the upper rim. Inner and outer corners remain fixed.
    if not globe and y>.107 and .015<d<.053 and 1.514<z<1.551:
        a,lo,hi=lid(sat((d-.019)/.027),side)
        w=ease(.017,.028,d)*ease(.049,.039,d)*ease(.108,.123,y)
        if z>(lo+hi)*.5:
            w*=ease(.0095,.0022,abs(z-hi))
            Z-=.00174*w
            Y+=.00196*w
        else:
            w*=ease(.008,.0017,abs(z-lo))
            Z+=.00055*w
            Y+=.00054*w
    Z+=.00063*lump(.017,1.466,.009,.006)
    # Bring the neck under the raised garment instead of truncating above its rim.
    lower=ease(1.422,1.375,z)*ease(.119,.07,y)
    X*=1-.33*lower
    Y=mix(Y,(y-.037)*.99-.013,lower)
    Z-=lower*.071
    collar=ease(1.427,1.391,z)*ease(.103,.068,y)
    X*=1-.13*collar
    Y-=.006*collar
    result=V((X,Y,Z))
    return style.refine(v,result,globe) if style else result

def uv_skin(p):
    x,y,z=p
    return (.5+atan2(x,y-.055)/TAU,(z-1.367)/.28)
def uv_eye(v):
    x,y,z=v
    return (.5+(x-(.03302 if x>0 else -.03302))/.028,.5+(z-1.53462)/.028)
def brow_line(t,side):
    x=.012+.045*t
    z=1.54863+.00457*sin(pi*.79*t)+.0019*t-.0028*ease(.73,1,t)+side*.00064
    if style:z=1.55245+.00174*sin(pi*.87*t)+.00041*t-.0021*ease(.80,1,t)+side*.00054
    return x,z
def lid(t,side):
    x=.019+.027*t
    z=1.5314+.0017*t+.00018*side
    wave=sin(pi*t)**.75
    return x,z-.00267*wave,z+.00763*wave
def skin(v):
    x,y,z=v
    if z<1.441:
        val=ease(1.386,1.443,z)*.94+ease(.049,.116,y)*.64
        if z<1.397:
            return between('spine_03','neck_01',ease(1.369,1.397,z))
        chin=ease(.079,.129,y)*ease(.065,.022,abs(x))
        if chin>.002:return {'neck_01':(1-sat(val))*(1-chin),'Head':sat(val)*(1-chin),'chin':chin}
        return between('neck_01','Head',val)
    if z<1.478 and y>.081 and abs(x)<.064:
        jaw=ease(1.478,1.459,z)*ease(.079,.133,y)*ease(.065,.022,abs(x))
        if jaw>.003:return between('Head','chin',jaw)
    if abs(x)<.061 and y>.101 and 1.511<z<1.568:
        d=abs(x)
        side='r' if x>=0 else 'l'
        _,low,high=lid(sat((d-.019)/.027),1 if x>=0 else -1)
        opening=max(0,high-low)
        w=ease(.016,.024,d)*ease(.049,.043,d)*ease(.108,.124,y)
        if 1.518<z<1.5495:
            up=z>(low+high)*.5
            w*=ease(.010,.0018,abs(z-(high if up else low)))
            if w>.005:return between('Head',('lidU_' if up else 'lidD_')+side,w)
        b=brow_line(sat((d-.012)/.045),1 if x>=0 else -1)[1]
        if abs(z-b)<.01:return between('Head','brow_'+side,ease(.01,.003,abs(z-b)))
    return 'Head'
def addmesh(batch,mesh,skinfn,slot,uv,eye=False):
    pts=mesh['vertices']
    ids=[]
    for p in pts:
        q=sculpt(p,eye)
        if eye:
            q.y+=.00027
            q.x+=(.00063 if p[0]>0 else -.00063)*(abs(p[0])-.033)/.012
        ids.append(batch.vert(q,skinfn(p)))
    for f in mesh['faces']:
        a=[uv(pts[i])for i in f]
        if not eye and max(k[0]for k in a)-min(k[0]for k in a)>.55:
            a=[(u+1 if u<.5 else u,v) for u,v in a]
        batch.face([ids[i]for i in f],a,slot)
def portrait():
    f=json.loads(gzip.decompress(Path(__file__).with_name('r10_head.json.gz').read_bytes()))
    assert f['license']=='CC0' and f['author']=='Dan Ulrich'
    skull=Form()
    addmesh(skull,f,skin,FACE,uv_skin)
    if style:r11_mouth.split_lips(f,skull)
    obj=skull.finish('40_Face',False)
    obj['source']='Original sculpt over CC0 Body Female - Realistic topology by Dan Ulrich'
    # A light even relaxation across the wing and tip of the nose, retaining the nostril rim.
    me=obj.data
    neighbors={}
    for e in me.edges:
        i,j=e.vertices
        neighbors.setdefault(i,[]).append(j);neighbors.setdefault(j,[]).append(i)
    for _ in range(4):
        coords=[v.co.copy() for v in me.vertices]
        for v in me.vertices:
            x,y,z=v.co
            if y<.083 or abs(x)>.031 or not 1.661<z<1.716:continue
            weight=.52*ease(.032,.016,abs(x))*ease(.083,.099,y)*ease(1.665,1.68,z)*ease(1.716,1.703,z)
            ring=neighbors[v.index]
            v.co=v.co.lerp(sum((coords[i] for i in ring),V((0,0,0)))/len(ring),weight)
    me.update()
    if style:style.relax(me)
    eyes=Form()
    for label in ('L','R'):
        addmesh(eyes,f[label],lambda p:'iris_'+label.lower(),IRIS,uv_eye,True)
    eyes.finish('41_Eyes',False)
    tree=BVHTree.FromPolygons(f['vertices'],f['faces'])
    def surface(x,z):
        p=tree.ray_cast(V((x,.217,z)),V((0,-1,0)),.147)[0]
        return p.y if p else .09
    tails=Form()
    for sign,suffix in [(-1,'l'),(1,'r')]:
        # Trace each lash root from the visible aperture all the way to the outer canthus.
        edges=[]
        for i in range(49):
            t=(i+.25)/48.5
            d,lo,hi=lid(t,sign);x=sign*d
            inside=[z for z in (1.527+j*.00018 for j in range(90)) if surface(x,z)<.1193]
            if not inside:continue
            q=[]
            for k,z in enumerate([min(inside)-.00023,max(inside)+.00025]):
                y=max(.123,surface(x,z))
                raw=(x,y,z)
                q.append((sculpt(raw)+Y*((.00181 if k else .00080) if style else (.00132 if k else .00042)),skin(raw)))
            edges.append((t,q))
        assert len(edges)>25
        for k in [0,1]:
            curve=[pair[k][0] for _,pair in edges]
            def wt(p):
                dist,j=min(((x-p).length_squared,i)for i,x in enumerate(curve))
                return edges[j][1][k][1]
            tails.sweep(curve,lambda t:((.00146 if style else .00061) if k else .00015)*sin(pi*t)**.49,INK if k else STRAP,wt,6,Y,.81)
            for i,(t,pair) in enumerate(edges):
                if i%2 and not k or t<.13:continue
                root,weight=pair[k]
                length=((rnd(.0029,.0054) if style else rnd(.0019,.0043)) if k else (rnd(.00158,.00325) if style else rnd(.0006,.0018)))*(.33+t)
                end=root+X*sign*t*length*.59+Y*length*.74+zaxis*length*(.75 if k else -.88)
                mid=root+Y*length*.74+X*sign*.17*length
                tails.sweep(bez([root,mid,end],4),([.000373,.000325,.00023,.00014,.000084]if style else [.000194,.000177,.000135,.00009,.000072])if k else ([.000261,.000231,.000179,.000105,.000063]if style else [.000119,.0001,.00009,.00008,.00007]),MANE,weight,4)
        if style:style.lashes(tails,edges,sign)
        def brow(t,j):
            x,z=brow_line(t,sign)
            z+=j*((.00140 if style else .0015)+.00017*sin(t*5))*ease(1,.67,t)**.49*ease(0,.09,t)**.39
            x=sign*(x+.00176*j)
            return sculpt((x,surface(x,z),z))+Y*.00046
        if not style:tails.grid([[brow(i/32,j/3-1)for i in range(33)]for j in range(7)],MANE,'brow_'+suffix,
                 flip=sign>0,uv=lambda u,v:(.34+v*.36,.08+.76*u))
        for j in range(88 if style else 77):
            t=rnd(.021,.926); h=rnd(-1.22,.59)
            length=rnd(.048,.097)
            rise=rnd(.26,.97)+.87*ease(.46,.0,t)
            path=[brow(min(.994,t+length*v),h+rise*v)+Y*.00034 for v in (0,.33,.71,1)]
            tails.sweep(path,[.000075,.000102,.000089,.000056] if style else [.00012,.00021,.00017,.00007],MANE,'brow_'+suffix,4,Y,.83)
    if style:r11_mouth.arch(tails)
    tails.finish('42_Lashes',False)
def hair():
    q=Form()
    ties=Form()
    def wisp(hull,r,axis,w='Head',thick=.55,turn=.15,n=14,tip=.00013,start=.67):
        path=bez(hull,n)
        k=rnd(.04,.181); j=rnd(.017,.78)
        q.sweep(path,lambda u:r*(start*(1-u)**2+.854*sin(pi*u)**.84)+tip*u,MANE,w,8 if r>.005 else 5,
                axis=axis,ovality=thick,twist=turn,uv=lambda u,v:(j+u*k,.01+.974*v))
    skull=bpy.data.objects['R10_40_Face'].data
    roots=BVHTree.FromPolygons([v.co for v in skull.vertices],[tuple(f.vertices) for f in skull.polygons])
    def skin_radius(a,h):
        direction=V((sin(a),cos(a),0))
        axis=V((0,-.009,h))
        p=roots.ray_cast(axis+direction*.19,-direction,.16)[0]
        return p if p is not None else axis+direction*.078
    def hairline(a):
        k=abs(a)
        return 1.791-.016*ease(.17,.98,k)-.013*ease(.99,1.22,k)-.093*ease(1.32,2.67,k)+.0018*sin(8*a)+.001*sin(16*a)
    locks=Form()
    def strip(knots,axis,width,weight,layer,twist=0):
        path=bez(knots,18)
        rows=[]
        for j,p in enumerate(path):
            t=j/(len(path)-1)
            tangent=(path[min(j+1,len(path)-1)]-path[max(0,j-1)]).normalized()
            span=(axis-tangent*tangent.dot(axis)).normalized()
            span=Quaternion(tangent,twist*t)@span
            up=tangent.cross(span)
            radius=width*(.73+.375*sin(pi*t)-.31*t)
            rows.append([p+span*(u*radius)+up*(.0018*(1-u*u))for u in (-1,-.5,0,.5,1)])
        locks.grid(rows,FRINGE,weight,uv=lambda u,v:((layer%8+.012+.976*u)/8,.002+.996*v))
    def tether(sign):
        name='tress_'+('r' if sign>0 else 'l')
        return lambda p:between('Head',name,.83*ease(1.78,1.68,p.z))
    if style:
        import r11_hair
        r11_hair.dress(Form, MANE, FRINGE, skin_radius)
        return
    def scalp(a,t):
        # Fitted underlayer disappears below the directionally combed sections.
        h=hairline(a)-.0065*ease(.86,.12,abs(a))
        height=mix(h,1.858,t)
        width=sqrt(max(.00016,1-(max(0,height-1.743)/.12)**2))
        nape=1-.165*ease(1.72,1.646,height)
        cap=V((.089*sin(a)*width*nape,-.009+.114*cos(a)*width*nape,height))
        if t<.58 and abs(a)<1.55:
            root=skin_radius(a,height)+V((sin(a),cos(a),0))*(.0045*ease(0,.096,t)-.0014)
            return cap.lerp(root,ease(.58,.12,t)*ease(1.55,1.28,abs(a)))
        return cap
    q.loft([[scalp(TAU*(i/112-.5),t/24) for i in range(112)] for t in range(25)],MANE,'Head',flip=True)
    knot=V((-.006,-.093,1.856))
    for i in range(60):
        a=TAU*(i/60-.5)+rnd(-.03,.03)
        outward=V((sin(a),cos(a),0)); across=outward.cross(zaxis)
        root=scalp(a,.115)-outward*.004
        first=scalp(a,.24)+outward*rnd(.0035,.008)+across*.006
        axis=scalp(a,.72)+outward*rnd(.005,.012)+zaxis*.013
        back=knot+.019*outward+across*rnd(.001,.011)
        wisp([root,first,axis,back],rnd(.009,.015),across,thick=.42,turn=rnd(-.36,.39),n=18,tip=.0037,start=.24)
        if i%3:
            wisp([root,first+outward*.005,axis+zaxis*.004,back],rnd(.00042,.00126),across,n=14)
    # An undercut part and curved hairs rooted just under the forehead.
    # As the root sweeps over the head the tangent gradually blends into the parted sections.
    for j in range(110):
        a=-1.38+j*.025+rnd(-.011,.011)
        h=hairline(a)+rnd(-.002,.0039)
        side=1 if a>-.24 else -1
        outward=V((sin(a),cos(a),0))
        root=skin_radius(a,h)-outward*.0021
        fan=a+side*rnd(.055,.22)
        middle=skin_radius(a+.078*side,h+.0035)+outward*.00068
        wisp([root,middle,scalp(fan,.17)+outward*.003,scalp(a+.24*side,.36)+outward*.0025],
             rnd(.00032,.00119),V((cos(a),-sin(a),0)),thick=.51,n=9,tip=.00014,start=.1)
    # A longer sweep on the right flows across the forehead. A tighter bank on the left
    # leaves the temple and the fastening in view. Avoid the silhouette of two crests.
    for side in [-1,1]:
        long=side>0
        for j in range(12):
            k=j/11; delta=rnd(-.0026,.0026)
            root=V((-.026+side*(.004+.003*k),.085-.061*k,1.802+.046*k))
            ridge=V((side*(.008+.04*k),.109-.092*k,1.793+.068*k+delta))
            front=V((side*(.066+.036*k),.1-.071*k,(1.746 if long else 1.767)+.074*k+delta))
            flow=V((side*(.1-.009*k),-.013-.06*k,1.756+.071*k))
            end=V((side*.049,-.11,1.801+.026*k))
            wisp([root,ridge,front,flow,end],rnd(.009,.014),zaxis,thick=.30,turn=side*.44,n=22,start=.22)
            if j%2:
                wisp([root,ridge+Y*.004,front+Y*.004,flow+X*side*.004,end],rnd(.00037,.00126),zaxis,thick=.58,turn=side*.66,n=18)
        # Fill the temple underneath the braid so the side lock joins the sideburn.
        for j in range(10):
            k=j/9
            root=V((side*.068,.048-.046*k,1.797))
            mid=V((side*(.084+.004*k),.061-.048*k,1.718))
            tip=V((side*(.058+.011*k),.036-.028*k,1.677+.036*k+rnd(-.019,.009)))
            wisp([root,mid+zaxis*.065,mid,tip],.007-rnd(.0003,.002),Y,n=16,turn=side*.36,thick=.46)
        def strand(t):
            a=side*(1.236+1.34*t)
            return V(((.098-.026*t)*sin(a),-.008+.122*cos(a),1.761+.068*t+.011*sin(pi*t)))
        for i in range(3):
            path=[]
            for j in range(56):
                t=j/55; phase=i*TAU/3+t*TAU*5.6
                path.append(strand(t)+V((.003*side*sin(phase),-.002*sin(phase),.0036*cos(phase))))
            q.sweep(path,.0036,MANE,'Head',6,X,.74)
        # Face-framing locks follow their own damped pivots below the temples.
        hold=tether(side)
        for j in range(5):
            k=j/4
            a=V((side*(.04+.029*k),.074-.043*k,1.799+.019*k))
            b=V((side*(.07+.021*k),.107-.061*k,1.781+j*.005))
            top=V((side*(.071+.025*k),.082-.068*k,1.733))
            d=V((side*(.057+.039*k),.067-.038*k,1.694+j*.003))
            end=V((side*(.087+.002*k),.048-.023*k,(1.659 if long else 1.62)+.056*k))
            strip([a,b,top,d,end],(X-Y*side*(.48+.66*k)).normalized(),.0072+.0033*k,hold,j,side*.49)
        # Low underlayer joins the open parting to the swept sections.
        for j in range(4):
            t=j/3
            path=[V((-.016+side*.008*t,.082,1.811+.013*t)),V((side*.016,.116,1.808+.01*t)),
                  V((side*.061,.078,1.775+.017*t)),V((side*.082,.02,1.759+.009*t))]
            wisp(path,.011,zaxis,thick=.44,n=16,turn=side*.26,start=.19)
        # Small loose wisps where the parting meets the rolled locks.
        for j in range(6):
            k=j/5
            start=V((-.019+side*k*.016,.071-k*.043,1.816+.023*k))
            part=V((side*.003,.11-.04*k,1.795+.03*k))
            fall=V((side*.045,.107-.038*k,1.765+.033*k))
            end=V((side*.083,.035-.033*k,1.77+.025*k))
            strip([start,part,fall,end],zaxis,.008+rnd(-.001,.004),'Head',j+1,.12)
        # Feather the hair edge around the ear rather than finishing in a straight cut.
        for j in range(11):
            k=j/10
            a=side*(1.2+1.23*k)
            normal=V((sin(a),cos(a),0))
            path=[scalp(a,.48),scalp(a,.19)+normal*.014,scalp(a,0)+normal*.013,
                  scalp(a,.0)+normal*.006-zaxis*rnd(.008,.035)]
            strip(path,normal.cross(zaxis),.0135,'Head',j+2,.33)
        # Three large unequal groupings, a bent return and a pair of escape fibres.
        # Varying their arc, termination and width avoids parallel lines near the eyes.
        heights=(1.672,1.708,1.684) if long else (1.65,1.686,1.66)
        for j in range(3):
            off=(0.,.011,.0047)[j]
            root=V((side*(.029+off),.073,1.802+j*.009))
            high=V((side*(.054+off),.103-j*.011,1.793-j*.009))
            eye=V((side*(.073+off),.082-j*.014,1.737+j*.014))
            bend=V((side*(.059+off),.068-j*.009,1.706))
            end=V((side*(.078+.004*sin(j)),.044+j*.003,heights[j]))
            wisp([root,high,eye,bend,end],(.0063,.0065,.0056)[j],X,hold,turn=side*(.67+.23*j),n=21,thick=.33,tip=.000096,start=.45)
        for j in range(4):
            t=(0,.69,.25,.82)[j]
            a=V((side*(.012+.023*t),.069,1.815))
            b=V((side*(.043+.038*t),.136-.048*t,1.781+.019*t))
            c=V((side*(.072+.012*t),.074+.012*t,1.758-.039*t))
            d=V((side*(.054+.038*t),.067-.017*t,1.699-.017*t))
            e=V((side*(.072+.014*t),.049+.009*t,heights[j%3]+.008*j))
            wisp([a,b,c,d,e],rnd(.00027,.00071),X,hold,n=21,thick=.56,turn=side*.9,start=.13)
        for i in range(8):
            a=side*rnd(1.83,2.7)
            out=V((sin(a),cos(a),0))
            wisp([scalp(a,.4),scalp(a,.1)+out*.023,scalp(a,0)+out*.008-zaxis*rnd(.015,.049)],.0035,Y,n=9)
    # A dark silk binding with narrow aged bronze keepers.
    ties.bead(knot,(.036,.04,.036),TWILL,'Head',18,10)
    for j in range(5):
        c=knot+V((0,-.0019*j,-.012+.005*j))
        ties.ring(c,X*.035,Y*.035,.00385,GILT if j in (0,4) else STRAP,'Head',27,6)
    for side in (-1,1):
        c=V((side*.096,.021,1.769))
        ties.bead(c,(.004,.012,.012),GILT,'Head',14,7)
        ties.bead(c+X*.003*side,(.003,.0078,.0078),STEEL,'Head',12,6)
        ties.bead(c+X*.006*side,(.0028,.0037,.0037),GILT,'Head',9,6)
    def tail(p):
        f=.87*ease(-.108,-.237,p.y)
        return between('Head','crest',f)
    # The tail sweeps clear of the raised collar and responds to the crest spring.
    for i in range(29):
        a=i*TAU/29;d=V((sin(a),cos(a),0));lat=d.cross(zaxis)
        high=knot+V((.006,-.047,.074))+d*.031+zaxis*rnd(-.017,.016)
        upper=V((.016,-.214,1.916))+d*.055
        low=V((-.047,-.22,1.756))+d*.061
        end=V((.08+.04*sin(a),-.304+rnd(-.043,.011),1.681+rnd(-.038,.069)))
        wisp([knot+d*.016,high,upper,low,end],rnd(.014,.024),lat,tail,.63,rnd(-1.23,.8),17)
        if i%2:wisp([knot+d*.018,high+zaxis*.01,upper+d*.021,low,end+X*.021],.00097,lat,tail,.71,rnd(-.5,1),16)
    for j in range(15):
        side=-1 if j%2 else 1
        p=knot+V((side*rnd(.013,.057),-.043,.084))
        m=V((side*rnd(.041,.094),-.183,1.889+rnd(-.016,.034)))
        end=V((side*rnd(.049,.133),-.259+rnd(-.062,.016),1.751+rnd(-.041,.11)))
        wisp([knot,p,m,end],rnd(.00034,.00097),Y,tail,.56,rnd(-.65,.56),14)
    for side,suf in ((-1,'l'),(1,'r')):
        def ribbon(p):
            return between('Head','tail_'+suf,ease(-.105,-.233,p.y))
        def tie(u,t):
            path=V((side*(.023+.05*t+.014*sin(5*t)),-.095-.265*t,1.851-.183*t+.009*sin(8*t)))
            return path+V((u*.012*(1+.27*t),.0035*u*u,.011*u*sin(t*5)+.003*u*u))
        ties.grid([[tie(i/3-1,j/18)for i in range(7)]for j in range(19)],IVORY,ribbon,flip=side>0)
        ties.sweep([tie(1,j/18)for j in range(19)],.00113,BRAID,ribbon,4)
    ties.finish('44_Bindings',False)
    # Draw several real broken edges along the flowing tail, carried by its animated crest.
    for i in range(20):
        a=i*TAU/20
        d=V((sin(a),cos(a),0))
        knots=[knot+d*.013,knot+V((.01,-.061,.076))+d*.048,V((.02,-.205,1.927))+d*.062,
               V((-.046,-.222,1.752))+d*.072,V((.08+.035*sin(a),-.33,1.645+rnd(-.056,.072)))]
        strip(knots,d.cross(zaxis),.017,tail,i,.81*sin(a))
    q.finish('43_Hair')
    locks.finish('46_Fringe',False)

def float_locks():
    # A strand may appear to end in the skin and then reappear in profile. Solve a clearance
    # envelope around the individual cheek rather than pushing all of the hair out equally.
    # Each vertex keeps its binding. The root is buried only in the hair above the temples.
    skull=bpy.data.objects['R10_40_Face'].data
    skin=BVHTree.FromPolygons([v.co for v in skull.vertices],[tuple(f.vertices)for f in skull.polygons])
    for name in ('R10_43_Hair','R10_46_Fringe'):
        ob=bpy.data.objects[name]
        m=ob.data
        for side,s in [('l',-1),('r',1)]:
            group=ob.vertex_groups['tress_'+side].index
            center=V((s*.062,.07,1.778))
            wts={v.index:g.weight for v in m.vertices for g in v.groups if g.group==group}
            push={}
            for i,w in wts.items():
                p=m.vertices[i].co
                outward=V((p.x,p.y+.009,0)).normalized()
                hit=skin.ray_cast(p+.067*outward,-outward,.111)[0]
                margin=.0029+.155*(p-center).length*w
                gap=(p-hit).dot(outward) if hit is not None else .1
                push[i]=max(0,margin-gap)*ease(1.779,1.759,p.z)
            edges=[tuple(e.vertices) for e in m.edges if all(i in wts for i in e.vertices)]
            # Spread the largest offsets across the strand so that it keeps a convex section.
            for _ in range(6):
                q=push.copy()
                for a,b in edges:
                    length=(m.vertices[a].co-m.vertices[b].co).length
                    q[a]=max(q[a],push[b]-.25*length)
                    q[b]=max(q[b],push[a]-.25*length)
                push=q
            for i,d in push.items():
                p=m.vertices[i].co
                p+=V((p.x,p.y+.009,0)).normalized()*d
        m.update()

def mantle():
    # Longer guard hairs sit over a close ruff. Use the same normalized weights as the undercoat.
    mantle=bpy.data.objects['R8_31_Mantle']
    for slot in mantle.material_slots:
        if slot.material.name=='R8_Mantle':slot.material=bpy.data.materials['R10_Mantle']
    out=Form()
    for side in (-1,1):
        for i in range(432):
            a=side*rnd(.435,pi)
            t=rnd(.016,.8)
            radius=V((sin(a),cos(a),0));lateral=V((cos(a),-sin(a),0))
            def collar(r):
                v=min(r,1)
                z=1.619+.063*sin(pi*v)-.124*v**1.47-.068*cos(a)-.146*max(0,cos(a))**5*(.35+.65*v)
                return V(((.09+.195*v)*sin(a),(.095+.146*v)*cos(a)-.013,z))
            span=rnd(.178,.414)
            drift=lateral*rnd(-.033,.036)+radius*rnd(.006,.029)
            length=rnd(.012,.026)
            blade=rng.randrange(8)
            curl=rnd(.018,.054)
            roll=rnd(-.68,.68)
            sweep=[]
            for j in range(6):
                u=j/5
                k=t+u*span
                v=collar(k)+drift*u+zaxis*(.009+curl*sin(2.69*u)-.245*max(k-1,0))
                tangent=(lateral+zaxis*(roll+u*.36)).normalized()
                sweep.append([v+tangent*length*w+zaxis*.0014*(1-2*abs(w)) for w in (-.5,0,.5)])
            out.grid(sweep,FUR,mantle_skin,uv=lambda u,v:((blade+.007+.986*u)/8,.005+.987*v))
    out.finish('33_GuardHair',False)

def wrists():
    # Preserve the finger mesh, complete bone weights and all keyframes. Only the surface changes.
    base=bpy.data.objects['KN_00_Base']
    old=base.data
    old.use_fake_user=True
    me=base.data=old.copy()
    me.name='R10_GloveAndFingertips'
    assert len(me.materials)==1 and me.materials[0].name=='Skin'
    me.materials[0]=bpy.data.materials['R8_Craft']
    uv=me.uv_layers.active
    assert uv
    pos=[base.matrix_world@v.co for v in me.vertices]
    for f in me.polygons:
        center=base.matrix_world@f.center
        x=abs(center.x)
        # The glove ends across the first joint. Leave the two terminal phalanges exposed.
        thumb=center.y>-.022 and center.z<1.502
        limit=.842 if thumb else .908+min(0,center.y+.078)*.27
        slot=SKIN if x>limit else HIDE if x<limit-.011 else STRAP
        for i in f.loop_indices:
            p=pos[me.loops[i].vertex_index]
            u=.23+1.8*(abs(p.x)-.769)+.52*(p.z-1.52)
            v=.106+4.85*(p.y+.129)+.38*(p.z-1.5)
            uv.data[i].uv=uv_for(slot,sat(u),sat(v))
        f.use_smooth=True
    me.update()
    # Bound leather welt at the bracer opening.
    edge=Form()
    for sign,suffix in ((1,'r'),(-1,'l')):
        def skin(p):return between('lowerarm_'+suffix,'hand_'+suffix,ease(.735,.812,abs(p.x)))
        def point(a,x,r):
            return V((sign*(x+.0028*cos(a)), -.073+.7*r*sin(a),1.527+r*cos(a)))
        edge.loft([[point(TAU*j/22,x,r) for j in range(22)] for x,r in [(.795,.049),(.8,.055),(.809,.056),(.816,.055),(.82,.049)]],STRAP,skin)
        for dx in (-.006,.006):
            edge.sweep([point(TAU*j/28,.808+dx,.0554) for j in range(29)],.0015,BRAID,skin,5,X)
        for i in range(14):
            t=TAU*i/14
            edge.sweep([point(t-.093,.804,.0561),point(t+.093,.812,.0561)],.0011,LINER,skin,4)
    edge.finish('22_WristBinding')

def collar():
    # Double folded woven neck-wrap between the padded coat and throat.
    # It follows the neck while the lower edge remains on the torso.
    q=Form()
    def weight(p):
        return between('spine_03','neck_01',.23+.69*ease(1.51,1.584,p.z))
    def shape(a,t,extra=0):
        turn=sin(a)
        depth=cos(a)
        rise=.006*sin(a+.6)+.0034*sin(3*a-.34)
        h=1.504+.069*t+rise*t+.009*(1-depth)-.007*depth
        r=.082-.023*t+.006*sin(pi*t)+.0023*cos(13*t-.51*sin(a)+.37)+extra
        return V(((r-.0035)*turn,(-.021-.002*t)+depth*(r+.009),h))
    q.loft([[shape(TAU*i/64,j/18) for i in range(64)]for j in range(19)],TWILL,weight,flip=True)
    for j in [0,1]:
        edge=[shape(TAU*i/72,.99-j*.103,.00032) for i in range(73)]
        q.sweep(edge,.00215 if not j else .00116,STRAP if not j else BRAID,weight,7,zaxis,.8)
    def seam(a,t,s):
        u=.27+.353*t+.13*sin(a*s-.26)+.1*s
        return shape(a,u,.004+.002*sin(t*pi)+.0013*s)
    for side in [-1,1]:
        q.grid([[seam(k*.048-1.44,j/6,side)for k in range(61)]for j in range(7)],TWILL,weight,flip=True)
        q.sweep([seam(k*.048-1.44,1,side) for k in range(61)],.0015,STRAP,weight,6,zaxis)
    q.finish('45_Collar')

def seat_lining():
    # In the pose above the sternum the underside of the pelt stood 1.54 mm proud of the coat.
    # Push only that hidden lining in, fading out before the shoulders and the outer locks.
    under=bpy.data.objects['R8_30_Pelt']
    under.data=under.data.copy()
    for vertex in under.data.vertices:
        p=vertex.co
        amount=ease(.09,.044,abs(p.x))*ease(.038,.081,p.y)*ease(1.536,1.574,p.z)*ease(1.623,1.594,p.z)
        p.y-=amount*.014
    under.data.update()


def build(output):
    from r10_shape import fit
    rng.seed(10034)
    rig.data.pose_position='REST'
    bpy.context.view_layer.update()
    if style:
        style.skin_maps(output)
        style.iris_maps(output)
        import r11_hair
        r11_hair.fibre(output)
        import r11_fleece
        r11_fleece.atlas(output)
        r11_hair.fringe(output)
    else:
        r10_maps.build(output)
    wrists()
    seat_lining()
    if style:r11_fleece.tuft(Form)
    else:mantle()
    fit(output)
    if style:style.shoulders()
    portrait()
    collar()
    hair()
    float_locks()
    if style:style.fit_head(rig)
    for obj in bpy.data.collections['Kenshin'].objects:
        if obj.type!='MESH' or obj.hide_render:continue
        if obj.name.startswith(('R8_4','R9_4')):raise RuntimeError(obj.name)
        assert all(v.groups for v in obj.data.vertices),obj.name
        if obj.name.startswith('R10_4'):
            pos=[obj.matrix_world@v.co for v in obj.data.vertices]
            extents=[max(abs(v[j]) for v in pos) for j in range(3)]
            assert extents[0]<.172 and extents[1]<.43 and extents[2]<2.1,(obj.name,extents)
            print('BOUNDS',obj.name,*[round(v,4) for v in extents])
    rig.data.pose_position='POSE'
    bpy.context.view_layer.update()
