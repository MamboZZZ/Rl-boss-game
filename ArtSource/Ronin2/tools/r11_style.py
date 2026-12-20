"""High-detail female ronin pass. Shape controls use the same CC0 anatomical coordinates as R10.
Values are local art direction in metres. The body, clip timing, bone hierarchy and controls stay intact.
"""
from math import exp,sin,cos,pi,tanh
import numpy as np
from r8_mesh import V, ease
from r8_fabric import grid,field,normal,mask,rgb,make,fade,sat

def refine(source,result,globe):
    x,y,z=source
    s=1 if x>=0 else -1
    d=abs(x)
    front=ease(.037,.108,y)
    def patch(cx,cz,w,h):
        q=((d-cx)/w)**2+((z-cz)/h)**2
        return front*exp(-q) if q<14 else 0
    # Shorten the lower third continuously from the orbital floor.
    a,b,c=result
    c+=.0146*ease(1.509,1.415,z)*ease(1.38,1.42,z)
    # A rounded zygoma, a less squared mandible, a soft transition to the chin.
    a*=1-.065*patch(.051,1.509,.037,.026)-.045*patch(.043,1.449,.032,.026)
    a*=1-.041*ease(1.501,1.452,z)*ease(1.403,1.422,z)*ease(.009,.069,y)
    b-=.0037*patch(.044,1.507,.023,.022)+.0026*patch(.029,1.509,.024,.015)
    b+=.00145*patch(.041,1.473,.025,.017)
    b-=.006*patch(.003,1.432,.023,.021)
    b-=.0028*patch(.032,1.469,.02,.019)
    a*=1+.052*patch(.030,1.438,.024,.017)
    # Refine the nose wings, bridge and tip without collapsing the nostril loops.
    a-=s*(.00079*patch(.012,1.499,.007,.010)+.00068*patch(.009,1.51,.006,.018))*ease(0,.008,d)
    b-=.0017*patch(.000,1.501,.017,.013)+.0018*patch(.004,1.517,.011,.016)
    b+=.0049*patch(.004,1.505,.012,.011)+.00086*patch(.0,1.520,.006,.016)
    b+=.0022*patch(.007,1.501,.007,.005)
    c+=.00375*patch(.0,1.503,.011,.009)+.0026*patch(.000,1.491,.007,.008)
    c-=.0010*patch(.013,1.495,.008,.009)
    b+=.00384*patch(.013,1.496,.008,.008)
    b-=.0006*patch(.008,1.494,.0059,.0029)
    # Soften the transition across the alar rim. The cavity stays behind the cartilage.
    c-=.00188*patch(.006,1.500,.008,.008)*ease(.153,.164,y)
    b+=.00143*patch(.012,1.499,.007,.006)
    b-=.0014*patch(.005,1.498,.0045,.005)*ease(.160,.150,y)
    # Broaden the rounded tip across the alae and let the bridge run
    # further down before it rolls back into the upper lip.
    a+=s*.00136*patch(.013,1.501,.007,.009)*ease(.001,.011,d)
    b+=.00096*patch(.009,1.504,.011,.009)-.00098*patch(.002,1.505,.007,.006)
    b+=.00087*patch(.004,1.512,.008,.015)
    c-=.00192*patch(.004,1.503,.017,.013)
    c-=.00046*patch(.010,1.498,.011,.009)
    # A defined lip bow, lip roll, relaxed corners and little asymmetries.
    a+=s*.00354*patch(.019,1.467,.010,.011)*ease(.002,.011,d)
    b+=.00243*patch(.007,1.461,.014,.0056)+.00155*patch(.008,1.470,.014,.006)
    b-=.0006*patch(.004,1.452,.014,.004)
    b-=.0088*patch(.000,1.469,.035,.021)
    c+=.0013*patch(.008,1.467,.021,.014)
    c+=.0017*patch(.0,1.47,.007,.006)-.00025*patch(.0,1.458,.019,.005)
    c-=.00037*patch(.021,1.465,.009,.008)-s*.00039*patch(.014,1.488,.029,.019)
    c-=.00056*patch(0,1.476,.007,.005)
    # Roll the inner lip margins together at rest. A recessed cavity follows jaw motion.
    c-=.00092*tanh((z-1.46683)/.00051)*patch(.008,1.4668,.017,.00281)
    b-=.00014*patch(.001,1.467,.025,.005)
    b+=.00126*patch(.010,1.471,.018,.005)
    c-=.00121*patch(.005,1.468,.021,.015)
    b+=.00275*patch(.026,1.484,.025,.019)
    b+=.00252*patch(.019,1.439,.018,.019)
    c+=.00095*patch(.034,1.440,.018,.014)
    a+=s*.00185*patch(.04,1.451,.019,.014)
    b-=.00038*patch(.014,1.435,.021,.017)
    # A small medial ridge separates the nasal bridge from the tear trough.
    b+=.00138*patch(.003,1.521,.007,.015)-.00157*patch(.012,1.515,.006,.016)
    # Both eyeballs, sculpted lids and lash roots share the same local deformation.
    # Leave blink stroke length invariant about the lid midline.
    w=ease(.011,.023,d)*ease(.060,.047,d)*ease(1.512,1.525,z)*ease(1.559,1.544,z)*ease(.084,.114,y)
    a+=s*(d-.0334)*(.21 if globe else .258)*w
    c+=(-.038*(d-.033)-.00094)*w
    b+=.00012*w
    # Carry the lid edge over the upper cornea. Eyes maintain room to rotate.
    if not globe:
        c-=.00015*patch(.032,1.540,.014,.0045)
        b+=.0007*patch(.034,1.540,.015,.0043)
        c+=.00064*patch(.033,1.529,.016,.0031)
        c+=.00062*patch(.031,1.523,.018,.0046)
        b-=.00128*patch(.037,1.549,.022,.008)
        b+=.00195*patch(.031,1.524,.018,.006)
        c+=.00060*patch(.036,1.553,.02,.01)
        b+=.00113*patch(.022,1.536,.011,.015)
    return V((a,b,c))

def skin_maps(stage):
    # Red is a local scattering/thickness weight, green is cavity occlusion, blue is a lip mask.
    w,h=2560,1536
    y,x=grid(h,w)
    a=(x/(w-1)-.5)*(2*pi)
    z=1367+280*y/(h-1)
    r=np.interp(z,[1367,1415,1430,1450,1466,1477,1497,1510,1520,1537,1550,1570,1647],
                [46,58,86,94,101,103,103,100,92,86,89,89,66]).astype('float32')
    signed=np.sin(a)*r
    dx=np.abs(signed)
    face=fade(1.56,1,np.abs(a))
    def spot(cx,cz,rx,rz):
        return face*np.exp(-((dx-cx)/rx)**2-((z-cz)/rz)**2)
    pore=field(h,w,1.34)
    freckle=field(h,w,2.27)
    speckle=field(h,w,5.6)
    cloud=field(h,w,21)
    skin=rgb((230,184,165),.996+.0056*pore+.0083*freckle+.008*cloud+.0075*speckle)
    # Pink in the cheeks, the rim of the ear and the nose, cool tints around the orbit.
    for tint,f in [
        ((-22,-30,-28),spot(33,1537,22,10)),((-10,-9,-7),spot(38,1527,22,9)),
        ((13,-17,-6),spot(45,1517,24,15)),((12,-8,-2),spot(50,1510,22,15)),
        ((-18,-21,-13),spot(56,1535,16,16)),((4,6,7),spot(31,1518,23,8)),
        ((16,18,20),spot(0,1518,6,21)),((10,-10,-1),spot(0,1504,18,10)),
        ((-14,-10,-5),spot(11,1492,8,8)),
        ((-19,-24,-20),spot(10,1509,4.9,16)),((10,-27,-13),spot(60,1511,6.8,17)),((-8,-13,-11),spot(0,1487,11,7)),
        ((-18,-20,-17),spot(5,1481,6.0,6.9)),((-7,-10,-9),spot(23,1466,8,5)),
        ((-13,-10,-9),spot(0,1452,15,5)),((15,12,8),spot(0,1435,17,11)),
        ((6,1,4),spot(59,1484,23,26)),((-29,-28,-26),fade(1428,1373,z)),
        ((15,18,22),spot(31,1457,30,22)),((-5,-6,-7),spot(46,1518,19,12)),
        ((-8,-12,-6),spot(4,1484,9,9)),((-17,-15,-12),spot(20,1534,6,9)),
        ((8,7,7),spot(11,1563,38,18)),((-25,-25,-21),fade(1577,1613,z))]:
        skin+=rgb(tint,f)
    # Layered pigment: crease, diffuse shadow, waterline and a small eyelid highlight.
    t=sat((dx-19)/27)
    inner=fade(11,23,dx)*fade(55,40,dx)*face
    hline=1530.6+t*2.8
    lo=hline-2.58*sat(np.sin(pi*t))**.74
    hi=hline+7.6*sat(np.sin(pi*t))**.76
    def line(z0,k):return np.exp(-((z-z0)/k)**2)*inner
    skin-=rgb((31,32,30),line(hi+2.5,4.14))
    skin-=rgb((22,27,25),line(hi+3.55,1.3))
    skin-=rgb((43,39,32),line(hi-.4,1.39))
    skin-=rgb((39,33,26),line(lo-.27,1.41))
    skin+=rgb((10,10,9),line(lo-2.7,1.36))
    skin-=rgb((9,9,7),line(lo-5.25,1.71))
    skin-=rgb((19,23,20),spot(43,1535,11,8))
    skin+=rgb((-8,-3,-3),spot(18,1534,4,4))
    skin+=rgb((16,14,14),spot(23,1492,19,10))
    skin-=rgb((15,11,10),spot(7,1496,4.7,2.7))
    skin-=rgb((12,9,7),spot(15,1491,5.5,2.1))
    # Trace the brow on the same polar UVs as the lids. Individual geometry
    # follows the moving brow above this soft shadow and darkens the centre.
    browT=sat((dx-13)/45)
    arch=1552.45+1.74*np.sin(pi*.87*browT)+.41*browT-2.1*fade(.8,1,browT)+np.sign(signed)*.54
    thick=2.11+.28*np.sin(4.1*browT)-.72*fade(.71,1,browT)
    tint=face*fade(11,19,dx)*fade(60,50,dx)
    coverage=tint*np.exp(-((z-arch-.16*cloud)/thick)**2)
    skin-=rgb((50,39,35),coverage*(.88+.08*speckle))
    skin-=rgb((23,19,17),tint*np.exp(-((z-arch)/3.2)**2))
    skin-=rgb((19,15,13),spot(34,1552,28,8))
    skin-=rgb((24,18,16),spot(8,1493,4.5,2.3))
    skin-=rgb((18,19,17),spot(26,1499,14,7))
    skin+=rgb((7,9,6),spot(2,1505,6,4))
    q=sat(dx/25.6)
    seam=1466.42-.32*np.exp(-(dx/4.6)**2)+1.26*np.sin(q*pi)-.47*q
    top=7.98+1.36*np.exp(-((dx-6)/5.6)**2)
    under=9.29
    height=(z-seam)/np.maximum(.85,np.where(z>seam,top,under)*(1-q**1.89))
    lip=fade(1.794,.34,np.abs(height))*fade(27.9,17.9,dx)*face
    ridge=np.cos(3.1*signed+.91*height+.34*cloud)
    pigment=rgb((172,84,92),1+.014*fade(.22,-.36,height)-.025*fade(.05,.87,height)+.013*ridge+.012*freckle)
    pigment-=rgb((4,3,3),fade(.39,.0,np.abs(height)))
    skin-=rgb((45,41,37),spot(24,1465,5.23,2.89))
    skin=skin*(1-lip[...,None])+pigment*lip[...,None]
    hairline=np.interp(np.abs(a),[0,.35,.65,.91,1.14,1.38,1.65,2.4,3.15],[1589,1591,1583,1575,1569,1553,1519,1464,1450])
    roots=fade(-11.,6.,z-hairline+1.3*np.sin(8.1*a)+1.9*freckle)
    skin-=rgb((47,44,39),roots)
    skin-=rgb((27,22,19),sat((freckle+.29*cloud-1.87)*1.4)*spot(35,1510,26,10))
    gloss=.283+.137*spot(0,1511,9,28)+.050*spot(40,1518,16,8)+.288*lip+.016*speckle+.008*pore
    bump=.022*pore+.009*freckle+.001*cloud+.020*lip*ridge
    coverage=.54+.18*spot(43,1511,18,10)+.37*spot(0,1501,14,10)
    ao=1-.244*spot(32,1536,22,12)-.14*spot(0,1492,12,6)-.24*fade(1424,1391,z)-.21*roots
    ao-=.18*spot(7,1495,4.9,3.3)+.09*spot(2,1490,5,3)
    ao-=.041*spot(6.56,1498.4,3.19,3.52)
    ao-=.031*np.exp(-((z-seam)/1.9)**2)*face*fade(24,18,dx)
    # Unused corner of the atlas underneath the nape. The mouth recess
    # has a muted vermilion tone, so light between the lips is never black.
    inside=(x<w*.011)&(y<h*.02)
    skin[inside]=[83,35,39]
    ao[inside]=.97
    gloss[inside]=.08
    coverage[inside]=.13
    enamel=(x>w*.014)&(x<w*.041)&(y<h*.019)
    u=(x[enamel]/w-.028)/.008
    shade=np.maximum(.45,.961-.112*u*u-.073*np.abs(u)**6)
    skin[enamel]=shade[:,None]*[239,225,201]
    coverage[enamel]=.04
    ao[enamel]=.91
    gloss[enamel]=.18
    packed=mask(coverage,ao,gloss)
    packed[:,:,2]=lip*255
    assert np.isfinite(skin).all() and np.isfinite(packed).all()
    make(stage,'R10_Visage',skin,normal(bump,1.24),packed)

def iris_maps(stage):
    w=h=768
    y,x=grid(h,w)
    u=(x/(w-1)-.5)*.02952-.00035
    v=(y/(h-1)-.5)*.02722-.00103
    r=np.hypot(u,v);t=np.arctan2(v,u)
    shade=1-.58*fade(-.001,.0045,v)-.26*fade(.005,.012,np.abs(u))-.20*fade(-.003,-.009,v)
    white=rgb((196,169,166),shade)
    ray=np.cos(t*115+np.sin(t*26)*1.72+r*1040)*.075+np.sin(t*63-r*1630)*.084+.078*field(h,w,5.1)
    crypt=np.sin(t*25+np.sin(t*44)*.92+r*383)
    ring=np.exp(-((r-.00443-.00031*crypt)/.00143)**2)
    limbus=fade(.00366,.00517,r)
    pupil=fade(.00223,.00184,r)
    iris=rgb((101,126,90),.88+1.19*ray+.27*ring+.21*fade(.003,-.005,v)-.56*limbus-.36*fade(-.002,.004,v))
    iris+=rgb((20,14,7),np.exp(-((r-.0034-.00035*crypt)/.00078)**2))
    iris=iris*(1-pupil[...,None])+rgb((32,27,28),pupil)
    k=fade(.00527,.00461,r)[...,None]
    result=white*(1-k)+iris*k
    make(stage,'R10_Iris',result,normal(.003*ray,1),mask(0,.99+0*u,.73+0*u))

def relax(mesh):
    # Local relaxation across the malar plane and the wings of the nose. The
    # aperture and mouth seam have zero weight. Preserve UVs and all bindings.
    n=len(mesh.vertices)
    coords=np.empty(n*3,dtype=np.float32)
    mesh.vertices.foreach_get("co",coords)
    coords=coords.reshape(-1,3)
    edge=np.empty(len(mesh.edges)*2,dtype=np.int32)
    mesh.edges.foreach_get("vertices",edge)
    edge=edge.reshape(-1,2)
    i,j=np.vstack((edge,edge[:,::-1])).T
    count=np.maximum(1,np.bincount(i,minlength=n))
    x,y,z=coords.T
    d=abs(x)
    cheek=fade(.004,.041,d)*fade(.03,.085,y)*fade(1.612,1.664,z)*fade(1.718,1.695,z)
    nose=fade(.035,.014,d)*fade(.081,.102,y)*fade(1.665,1.681,z)*fade(1.720,1.709,z)
    jaw=fade(.048,.089,y)*fade(1.657,1.634,z)*fade(1.594,1.613,z)
    amount=sat(.71*cheek+.61*nose+.62*jaw)[:,None]
    for k in range(11):
        avg=np.column_stack([np.bincount(i,c[j],minlength=n)/count for c in coords.T])
        coords+=amount*(avg-coords)
    # Remove the small bright ridge around the lip and soften the base of the nose.
    roll=fade(.036,.023,d)*fade(1.638,1.652,z)*fade(1.688,1.673,z)*fade(.082,.102,y)
    tip=fade(.024,.009,d)*fade(1.677,1.692,z)*fade(1.710,1.704,z)*fade(.084,.103,y)
    for _ in range(4):
        avg=np.column_stack([np.bincount(i,c[j],minlength=n)/count for c in coords.T])
        coords+=(.33*roll+.71*tip)[:,None]*(avg-coords)
    # The aperture faces down. Roll its front edge over the recess without
    # squeezing the bridge. Keep recess depth separate from the UV skin tone.
    fold=fade(.0006,.0049,d)*fade(.017,.009,d)*fade(.099,.108,y)*fade(1.672,1.681,z)*fade(1.697,1.689,z)
    alar=fade(.0011,.0041,d)*fade(.014,.010,d)*fade(.098,.106,y)*fade(.117,.110,y)
    recess=alar*fade(1.679,1.684,z)*fade(1.694,1.688,z)
    z+=.255*fold*(1.6846-z)
    z+=.00051*fold*fade(.102,.114,y)
    y-=.00143*fold*fade(.109,.119,y)
    y-=.0021*np.exp(-((d-.004)/.010)**2-((z-1.686)/.008)**2)*fade(.105,.120,y)
    central=fade(.009,.0018,d)*fade(.104,.116,y)*fade(1.675,1.682,z)*fade(1.701,1.687,z)
    flank=fade(.0045,.010,d)*fade(.021,.013,d)*fade(.098,.111,y)*fade(1.673,1.686,z)*fade(1.702,1.692,z)
    z-=.00156*central
    y+=.00173*central
    y-=.00274*flank
    z-=.00052*flank
    # A smooth oval cap on the tip. Only move the outer cartilage,
    # leaving the inner nasal passage and the philtrum free to turn in.
    width=fade(.015,.006,d)*fade(.11,.118,y)*fade(1.682,1.688,z)*fade(1.708,1.699,z)
    cap=.12436-.094*(z-1.693)-27*(z-1.693)**2-40*d*d
    y+=width*.53*(cap-y)
    for _ in range(6):
        avg=np.column_stack([np.bincount(i,c[j],minlength=n)/count for c in coords.T])
        coords+=(.41*fold+.18*central+.31*flank)[:,None]*(avg-coords)
    mesh.vertices.foreach_set("co",coords.ravel())
    # Inner walls overlap the bridge in the cylindrical albedo map.
    # Carry their local occlusion independently through the skinned vertices.
    secondary=mesh.uv_layers.new(name='Recess',do_init=False)
    for face in mesh.polygons:
        for slot in face.loop_indices:
            secondary.data[slot].uv=(float(recess[mesh.loops[slot].vertex_index]),0.)
    mesh.uv_layers.active_index=0
    mesh.update()

def fit_head(rig):
    """Fit the crown, eyes and jaw together. Leave support, hand and weapon bones alone."""
    import bpy
    factor=.947
    pivot=rig.matrix_world@rig.data.bones['Head'].head_local
    def scaled(p):
        return pivot+(p-pivot)*factor
    for part in ('40_Face','41_Eyes','42_Lashes','43_Hair','44_Bindings','46_Fringe'):
        mesh=bpy.data.objects['R10_'+part].data
        for vertex in mesh.vertices:
            p=vertex.co
            if part=='40_Face':
                # The neck tapers between jaw and wrap. Keep its lower edge buried.
                p.x*=1-.027*ease(1.552,1.58,p.z)*ease(1.632,1.598,p.z)
                p[:]=p.lerp(scaled(p),ease(1.526,1.59,p.z))
            else:
                p[:]=scaled(p)
        mesh.update()
    bpy.context.view_layer.objects.active=rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    to_world=rig.matrix_world
    to_rest=to_world.inverted()
    for b in rig.data.edit_bones:
        if b.name=='chin' or b.name.startswith(('iris_','lidU_','lidD_','brow_','tress_')):
            head,tail,roll=b.head.copy(),b.tail.copy(),b.roll
            b.head=to_rest@scaled(to_world@head)
            b.tail=to_rest@scaled(to_world@tail)
            b.roll=roll
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.update()

def shoulders():
    # Leave room for the hanging locks and open the corner between ear and pelt.
    import bpy
    for name in ('R8_30_Pelt','R10_33_GuardHair'):
        ob=bpy.data.objects[name]
        mesh=ob.data
        for vert in mesh.vertices:
            p=vert.co
            amount=ease(1.51,1.661,p.z)*ease(.225,.113,abs(p.x))*ease(.072,-.022,p.y)
            p.z-=.042*amount
            p.y-=.010*amount
            p.x*=1+.061*amount
        mesh.update()

def lashes(mesh,edges,side):
    from r8_mesh import X,Y,zaxis,INK,bez
    from random import Random
    rand=Random(5662+side)
    for i,(u,pair) in enumerate(edges):
        if u<.17 or u>.995:continue
        for k in (0,1):
            if i%(2 if k else 3):continue
            root,weight=pair[k]
            jitter=.00022 if k else .00034
            root=root+Y*.00042+X*rand.uniform(-jitter,jitter)
            fan=(u-.16)*.77+rand.uniform(-.154,.154)
            length=(rand.uniform(.00389,.00591) if k else rand.uniform(.00191,.00318))*(.56+fan)
            for t in (-.25,.18) if k else ((-.123,.19) if i%4 else (.0,)):
                drift=side*(fan+t)*length
                middle=root+X*drift*.19+Y*length*.76+zaxis*length*(.07 if k else -.28)
                tip=root+X*drift+Y*length*.99+zaxis*length*(rand.uniform(.46,.74) if k else rand.uniform(-1.17,-.88))
                r=(.000315 if k else .000198)*(.69+u*.63)
                mesh.sweep(bez([root,middle,tip],5),lambda a:r*(1.0-.94*a**1.7),INK,weight,4,X,.65)
