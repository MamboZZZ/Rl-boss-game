"""Procedural skin, eye, fur and fibre response for Hanae. All maps are generated locally."""
from r8_fabric import grid,field,fade,mask,sat,rgb,make,normal
import numpy as np
from math import pi

def face(stage):
    w,h=1536,1024
    y,x=grid(h,w)
    a=(x/(w-1)-.5)*(2*pi)
    z=1367+280*y/(h-1)
    # Reference coordinates in the anatomical shell, before the portrait sculpt.
    r=np.interp(z,[1367,1415,1430,1450,1466,1477,1497,1510,1520,1537,1550,1570,1647],
                [46,58,86,94,101,103,103,100,92,86,89,89,66])
    dx=np.abs(np.sin(a)*r)
    face=fade(1.57,.99,np.abs(a))
    def tone(cx,cz,rx,rz):
        return face*np.exp(-((dx-cx)/rx)**2-((z-cz)/rz)**2)
    pore=field(h,w,1.27); f=field(h,w,2.6); speckle=field(h,w,5.5)
    cloudy=field(h,w,21); skin=rgb((209,161,142),.995+.008*pore+.009*f+.012*cloudy+.009*speckle)
    # Malars, orbital shadow, alar folds and thin capillary colour.
    for tint,place in [
       ((-12,-11,-7),tone(34,1537,21,14)),((-7,-14,-10),tone(32,1541,20,7)),
       ((-4,-5,-2),tone(33,1526,19,5)),((12,-11,-6),tone(44,1513,24,15)),
       ((11,11,9),tone(39,1519,25,9)),((13,9,6),tone(1,1523,8,20)),
       ((8,-3,-3),tone(1,1506,16,10)),((-11,-9,-7),tone(14,1492,11,7)),
       ((-11,-15,-14),tone(4,1491,13,4)),((-7,-5,-4),tone(22,1483,7,15)),
       ((10,6,7),tone(7,1485,4,8)),((-8,-19,-12),tone(14,1466,19,12)),
       ((-14,-15,-11),tone(2,1450,19,5)),((12,10,5),tone(2,1434,17,13)),
       ((-15,-9,-6),tone(55,1481,18,25)),((-18,-16,-15),fade(1428,1371,z)),
       ((10,8,9),tone(10,1565,37,19)),((-32,-30,-32),fade(1572,1612,z))]:
        skin+=rgb(tint,place)
    # A gently asymmetrical closed lip. Pigment feathers at the edge, small ridges catch the key.
    q=sat(dx/24)
    seam=1466-.96*np.exp(-(dx/4.2)**2)+1.4*np.sin(q*pi)-.84*q
    top=5.3+3.05*np.exp(-((dx-6)/5.4)**2)
    under=8.4
    height=(z-seam)/np.maximum(.89,np.where(z>seam,top,under)*(1-q**1.88))
    lipstick=fade(1.24,.6,np.abs(height))*fade(25,18,dx)*face
    ridge=np.cos(2.66*dx+.83*height+.42*cloudy)
    blush=rgb((178,91,92),1+.06*fade(.22,-.34,height)-.13*fade(.05,.87,height)+.022*ridge+.018*f)
    blush-=rgb((40,31,26),fade(.25,.0,np.abs(height)))
    skin=skin*(1-lipstick[...,None])+blush*lipstick[...,None]
    moles=sat((f+.22*cloudy-1.67)*.99)*tone(28,1510,38,10)
    # Graduated baby hairs and soft contact shadow at the hairline.
    step=np.interp(np.abs(a),[0,.35,.65,.91,1.14,1.38,1.65,2.4,3.15],[1589,1591,1583,1575,1569,1553,1519,1464,1450])
    dark=fade(-11.,6.,z-step+1.3*np.sin(8.1*a)+1.9*f)
    skin-=rgb((51,42,33),dark)
    skin-=rgb((25,19,15),moles)
    # Broad variation in roughness, tiny skin texture. No baked specular on the cheeks.
    gloss=.285+.044*tone(0,1524,12,36)+.046*tone(44,1519,16,7)+.149*lipstick+.012*speckle
    bump=.016*pore+.012*f+.011*lipstick*ridge
    make(stage,'R10_Visage',skin,normal(bump,1.66),mask(0,.97+.01*cloudy,gloss))

def eyes(stage):
    w=h=512;y,x=grid(h,w);u=(x/(w-1)-.5)*.0262;v=(y/(h-1)-.5)*.0262+.00049
    r=np.hypot(u,v);a=np.arctan2(v,u)
    shade=1-.32*fade(.001,.0064,v)-.24*fade(.008,.014,np.abs(u))-.17*fade(-.003,-.009,v)
    white=rgb((176,157,150),shade)
    ray=np.cos(a*86+np.sin(a*22)*2+r*835)*.078+np.sin(a*41-r*1440)*.083+.1*field(h,w,3.4)
    limbus=fade(.00468,.00585,r)
    pupil=fade(.0033,.00296,r)
    iris=rgb((106,72,45),.79+ray+.314*fade(.003,-.005,v)-.43*limbus-.36*fade(.001,.005,v))
    iris+=rgb((31,27,15),np.exp(-((r-.00318)/.00068)**2))
    iris=iris*(1-pupil[...,None])+rgb((21,16,20),pupil)
    k=fade(.00632,.00572,r)[...,None]
    eye=white*(1-k)+iris*k
    make(stage,'R10_Iris',eye,normal(.005*ray,1),mask(0,.99+0*u,.71+0*u))

def fibre(stage):
    h,w=512,1024
    y,x=grid(h,w)
    u=x/w;v=y/h
    noise=field(h,w,1.8,154); clump=field(h,w,9,128)
    tint=field(h,w,32,178);grain=field(h,w,1.2,27)
    p=x+.92*np.sin(v*7+u*33)+.3*clump+.18*noise
    striae=np.sin(p*1.57+.3*grain)+.31*np.cos(p*2.45)
    shine=sat(.15+.46*noise+.21*tint)
    dye=rgb((54,46,44),.95+.112*striae+.13*noise+.097*clump+.116*tint+.07*grain)
    dye+=rgb((24,21,18),shine)
    dye-=rgb((8,7,6),fade(.21,.0,v))
    make(stage,'R10_Mane',dye,normal(.046*striae+.03*noise+.027*clump,1.36),mask(0,.98+0*v,.268+.044*clump+.078*shine))

def fringe(stage):
    # Eight individual wispy swatches follow their own partings. Keep alpha at grazing edges.
    w,h=1536,1024
    y,x=grid(h,w)
    t=y/(h-1)
    swatch=x//192
    a=(x%192)/192-.5
    bend=.033*np.sin(5*t+swatch*2.8)+.034*np.cos(8*t+swatch)*t
    p=a+bend+.014*np.sin(swatch+t*3+a*10)
    line=(p+.5)*192 + 1.6*np.sin(p*28+t*2.4+swatch)
    micro=field(h,w,1.04)
    wave=np.cos(2.08*line+.5*np.sin(line*1.5)+micro*.43)
    fork=np.sin(line*.47+np.sin(line*.092+2*t)+swatch)
    flake=np.sin(line*.251+swatch+np.sin(t*5+line*.048))
    stop=.87-.35*abs(2*p)**1.4+.052*fork+.065*flake+.107*wave
    alpha=fade(0,.16,t)*fade(.498,.45,np.abs(a))*fade(0,.036,stop-t)
    alpha*=sat(1.12-.21*fade(.19,.4,np.abs(p))+.27*fork+.28*wave+.12*flake)
    color=rgb((61,50,46),.92+.112*flake+.144*fork+.198*wave+.063*micro)
    color+=rgb((13,10,9),fade(.38,.88,t))
    make(stage,'R10_Fringe',np.dstack([color,255*alpha]),normal(.047*wave+.028*fork,1.1),mask(0,.92+0*t,.316+.059*fork+.066*wave))

def pelt(stage):
    h,w=512,1024
    y,x=grid(h,w); t=y/h; i=x//128
    strand=field(h,w,1.8,395); lock=field(h,w,6,262); dust=field(h,w,1.65,25)
    a=(x%128)/128-.5
    p=a+.076*np.sin(t*4.1+2*i)*t+.043*t*t*np.sin(i*3.2)+.016*np.sin(i*1.7+t*4+a*10)
    line=np.cos(p*201+np.sin(p*54+i*3)*1.7+np.sin(12*t+i)*.2)
    length=.91-.39*np.abs(p*2)**1.48+.062*strand+.115*line+.13*lock
    edge=fade(.493,.41,np.abs(a))
    mask_a=sat((length-t)*27)*edge*fade(0,.038,t)
    shade=.77+.092*np.sin(i*4.9)+.094*strand+.068*dust+.14*line+.11*lock+.42*t
    color=rgb((97,81,71),shade)+rgb((34,32,27),fade(.32,.68,t)*sat(.6+.44*lock))
    color-=rgb((43,40,33),fade(.64,.93,t))
    color-=rgb((27,22,18),fade(.37,.025,t))
    make(stage,'R10_Mantle',np.dstack([color,255*mask_a]),normal(.038*line+.05*strand+.024*dust,1.5))

def build(stage):
    face(stage)
    eyes(stage)
    fibre(stage)
    pelt(stage)
    fringe(stage)
