"""Surface detailing for the adult ronin. Input meshes are in bind pose, +Y facing."""
import bpy
import numpy as np
from math import pi,sin,cos,atan2,exp
from mathutils import Vector as V
import struct


def painted(name, array, stage):
    size,width,channels=array.shape
    path=stage/(name+'_BaseColor.tga')
    order=[2,1,0]+([3] if channels==4 else [])
    with open(path,'wb') as file:
        file.write(struct.pack('<BBB9xHHBB',0,0,2,width,size,8*channels,8 if channels==4 else 0))
        file.write(np.clip(array[:,:,order],0,255).astype('uint8').tobytes())
    material=bpy.data.materials.new(name)
    material.use_nodes=True
    nodes=material.node_tree.nodes
    p=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
    t=nodes.new('ShaderNodeTexImage')
    t.image=bpy.data.images.load(str(path))
    t.image.pack()
    material.node_tree.links.new(t.outputs[0],p.inputs['Base Color'])
    if channels==4:
        material.node_tree.links.new(t.outputs[1],p.inputs['Alpha'])
    return material


def face(stage, head):
    # Orthographic face island in millimetres with a separate border for the back of head.
    # Don't project the brows through onto the nape.
    rng=np.random.default_rng(247)
    n=1024
    z,x=np.mgrid[0:n,0:n].astype(np.float32)
    x=(x+.5)/n*200-100
    z=(z+.5)/n*258+1610
    d=np.abs(x)
    a=np.clip
    grain=rng.normal(0,1.75,x.shape)
    rgb=np.full((n,n,3),[186,143,118],dtype=np.float32)
    def spot(cx,cz,w,h):
        return np.exp(-((d-cx)/w)**2-((z-cz)/h)**2)
    def mix(color,opacity):
        rgb[:]+=(color-rgb)*a(opacity,0,1)[:,:,None]
    def line(mid,width):
        return a(1.3-np.abs(z-mid)/width,0,1)
    # Warm planes of the cheek, cool beard shadow and the recesses of the orbit.
    mix([121,78,58],.295*a((d-39)/36,0,1)+.27*a((1690-z)/33,0,1))
    mix([210,164,124],spot(8,1799,36,52)*.57+spot(32,1765,18,12)*.54)
    mix([170,81,66],spot(44,1755,17,15)*.28+spot(0,1761,16,7)*.29)
    mix([115,85,79],spot(19,1709,36,21)*.43+spot(45,1726,16,40)*.38)
    mix([86,49,42],spot(29,1788,25,11)*.6+spot(13,1781,6,14)*.26)
    mix([106,60,47],spot(26,1775,15,3)*.21)
    # Curved brow, outer tail and short individual hairs.
    u=(d-10)/39
    arch=1796.8+10.1*u-5.35*a((u-.65)/.35,0,1)**1.5+.5*np.sign(x)
    brow=a((d-8)*.8,0,1)*a((51-d)*.56,0,1)
    bw=3.18*(1-.77*a(u,0,1)**2)
    mix([44,30,25],line(arch,4.4)*brow*.24)
    mix([27,22,22],line(arch+.28*np.sin(d*9+z*1.9),bw)*brow*.97)
    # Eyes with tapered corners, raised outer lid, iris and corneal glint.
    h=(d-29.7)/14.4
    lens=a(1-h*h,0,1)
    slope=1785.2+1.76*h+.51*np.sign(x)
    upper=slope+4.14*lens
    lower=slope-2.76*lens
    outer=a(lens*15,0,1)
    mix([94,52,45],line(upper+2.32,.53)*outer*.75)
    mix([225,162,119],line(upper+1.36,.68)*outer*.5)
    mix([110,57,47],line(lower-1.35,.44)*outer*.46)
    mask=a((z-lower)*2.7,0,1)*a((upper-z)*2.6,0,1)*outer
    mix([207,190,172],mask)
    iris=np.hypot(d-29.65,z-1785.9-.51*np.sign(x))
    mix([39,26,25],mask*a(11.9-2.14*iris,0,1))
    mix([104,65,35],mask*a(9.6-2.1*iris,0,1)*a((1787-z)/4,0,1))
    mix([17,16,17],mask*a(7.5-2.5*iris,0,1))
    mix([45,31,25],mask*a(1-(upper-z)/2,0,1)*.7)
    mix([240,234,211],mask*np.exp(-((x-np.sign(x)*29.5+1.52)/.82)**2-((z-1786.65)/.7)**2))
    mix([38,22,23],line(upper,.88)*outer)
    mix([84,44,38],line(lower,.56)*outer*.83)
    # Long nose bridge, nostril shadow and philtrum.
    mix([231,179,139],spot(0,1773,4.3,17)*.32+spot(0,1763,5,2.9)*.58)
    mix([116,64,54],spot(0,1756,12,3.4)*.44+spot(11,1760,3,4.6)*.36)
    mix([57,30,27],spot(7.2,1756.9+.31*(d-7),3.25,1.25)*.96)
    mix([96,52,45],spot(2,1747,2.1,5.3)*.28)
    # Cupid's bow, mouth corners and occlusion under lower lip.
    lip=a(1-(d/22)**2,0,1)
    split=1732+.61*np.exp(-((d-4)/3.6)**2)-1.2*(d/22)**2+.009*x
    top=split+lip*(3.28+1.43*np.exp(-((d-5)/4)**2))
    bottom=split-5.25*lip
    mix([127,64,53],a(top-z,0,1)*a(z-split,0,1)*lip)
    mix([170,83,73],a(z-bottom,0,1)*a(split-z,0,1)*lip)
    mix([86,43,36],line(split,.65)*a(lip*4,0,1))
    mix([75,42,36],spot(20,1732,2,1.5)*.86+spot(0,1724,13,2.53)*.38)
    mix([246,170,129],spot(3,1729,7,.65)*.44)
    mix([225,166,124],spot(0,1712,14,6)*.29)
    rgb+=grain[:,:,None]
    material=painted('Ronin_Visage',rgb,stage)
    mesh=head.data
    mesh.materials.clear()
    mesh.materials.append(material)
    uv=mesh.uv_layers.active
    for f in mesh.polygons:
        front=(head.matrix_world@f.center).y>.021
        for loop in f.loop_indices:
            pos=head.matrix_world@mesh.vertices[mesh.loops[loop].vertex_index].co
            uv.data[loop].uv=(.5+pos.x*5 if front else .99,max(.002,min(.998,(pos.z-1.61)/.258)))
    for v in mesh.vertices:
        p=head.matrix_world@v.co
        x,y,z=p
        # Taper the lower jaw and lay the cheeks over the flat base's sharp side planes.
        chin=exp(-((z-1.696)/.032)**2)
        p.x*=1-.093*chin
        p.y+=max(0,min(1,(y-.04)/.025))*(.003*exp(-((abs(x)-.045)/.018)**2-((z-1.765)/.022)**2)-.005*chin)
        if z<1.676:p.x*=.92
        # Expose the jaw under the ear instead of a continuous shelf.
        if abs(x)>.071 and 1.715<z<1.809:
            p.x*=.974
            p.y-=.004
        p.z-=.008*min(1,max(0,(z-1.61)/.07))
        v.co=head.matrix_world.inverted()@p
    mesh.update()


def hairs(stage):
    # Alpha-tested tufts on curved shells. Every strand is continuous from root to tip.
    rng=np.random.default_rng(20)
    n=512
    vals=np.zeros((n,n,4),np.float32)
    vals[:,:,:3]=[91,76,64]
    for i in range(484):
        start=rng.uniform(.06,.94)
        span=rng.uniform(-.16,.16)
        bend=rng.uniform(-.088,.088)
        end=rng.uniform(.5,.994)-.49*abs(start-.5)
        width=rng.uniform(.67,1.53)
        y=np.arange(int(n*end))
        t=y/(n*end)
        x=n*(.5+(start-.5)*(1-.46*t*t)+span*t+bend*np.sin(t*3.14))
        tone=rng.uniform(.72,1.36)*(.52+.59*t+.18*np.sin(t*pi))
        tint=np.array([111,95,82])+rng.normal(0,3.4,3)
        for j in range(-2,3):
            k=np.rint(x+j).astype(int)
            alpha=np.clip(width*(1-t**3)+.63-abs(k-x),0,1)
            ok=(k>2)&(k<n-3)&(alpha>.01)
            uv=(y[ok],k[ok])
            old=vals[uv]
            old[:,:3]+=(tint*tone[ok,None]-old[:,:3])*alpha[ok,None]
            old[:,3]=np.maximum(old[:,3],alpha[ok]*255)
            vals[uv]=old
    return painted('Ronin_Fur',vals,stage)

