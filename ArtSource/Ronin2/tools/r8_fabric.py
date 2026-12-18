"""Deterministic fabric, edge wear, skin and fur maps. No external images."""
from pathlib import Path
import bpy, numpy as np, struct, sys
pi=np.pi
rnd=np.random.default_rng(805)
def tga(dest,field):
    h,w,c=field.shape
    with dest.open('wb') as f:
        f.write(struct.pack('<BBBHHBHHHHBB',0,0,2,0,0,0,0,0,w,h,c*8,8 if c==4 else 0))
        f.write(np.ascontiguousarray(np.clip(field[:,:,[2,1,0,3] if c==4 else [2,1,0]],0,255).astype('uint8')).tobytes())
def sat(v):return np.clip(v,0,1)
def fade(a,b,v):
    u=sat((v-a)/(b-a))
    return u*u*(3-2*u)
def interp(u,a,b):return (1-u)*a+u*b
def rgb(tone,value):return np.asarray(tone,dtype='float32')*value[...,None]
def grid(h,w):
    return np.mgrid[:h,:w].astype('float32')
def field(h,w,sx,sy=None):
    if not sy:sy=sx
    ny,nx=round(h/sy)+1,round(w/sx)+1
    mat=rnd.normal(0,1,(ny,nx)).astype('float32')
    y,x=grid(h,w)
    x*=(nx-1)/w;y*=(ny-1)/h
    s,t=x.astype(int),y.astype(int)
    f,g=fade(0,1,x-s),fade(0,1,y-t)
    return interp(g,interp(f,mat[t,s],mat[t,s+1]),interp(f,mat[t+1,s],mat[t+1,s+1])).astype('float32')
def normal(h,intensity):
    gy,gx=np.gradient(h)
    f=1/np.sqrt(1+(gx*gx+gy*gy)*intensity*intensity)
    return 127.5+127.5*np.stack((-gx*intensity*f,-gy*intensity*f,f),axis=2)
def mask(r,g,a):
    return np.stack((r+g*0,g,g*0,a+g*0),axis=2)*255
def make(stage,name,base,norm=None,packed=None):
    for suffix,img in [('BaseColor',base),('Normal',norm),('Mask',packed)]:
        if img is not None:tga(stage/(name+'_'+suffix+'.tga'),img)
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    nodes=mat.node_tree.nodes;links=mat.node_tree.links
    p=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
    image=bpy.data.images.load(str(stage/(name+'_BaseColor.tga')));image.pack()
    tex=nodes.new('ShaderNodeTexImage');tex.image=image;tex.location=(-450,240)
    links.new(tex.outputs['Color'],p.inputs['Base Color'])
    if base.shape[2]==4:
        links.new(tex.outputs['Alpha'],p.inputs['Alpha'])
    if norm is not None:
        tex=nodes.new('ShaderNodeTexImage');tex.location=(-820,-220)
        tex.image=bpy.data.images.load(str(stage/(name+'_Normal.tga')))
        tex.image.colorspace_settings.name='Non-Color';tex.image.pack()
        n=nodes.new('ShaderNodeNormalMap');n.location=(-390,-190)
        links.new(tex.outputs['Color'],n.inputs['Color']);links.new(n.outputs[0],p.inputs['Normal'])
    if packed is not None:
        tex=nodes.new('ShaderNodeTexImage');tex.location=(-1160,60)
        tex.image=bpy.data.images.load(str(stage/(name+'_Mask.tga')))
        tex.image.colorspace_settings.name='Non-Color';tex.image.alpha_mode='CHANNEL_PACKED';tex.image.pack()
        split=nodes.new('ShaderNodeSeparateColor');split.location=(-740,0)
        links.new(tex.outputs['Color'],split.inputs[0])
        if name=='R10_Visage' and '--r11' in sys.argv:
            links.new(split.outputs[0],p.inputs['Subsurface Weight'])
            p.inputs['Subsurface Scale'].default_value=.0014
        else:
            links.new(split.outputs[0],p.inputs['Metallic'])
        inv=nodes.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;inv.location=(-440,-95)
        links.new(tex.outputs['Alpha'],inv.inputs[1]);links.new(inv.outputs[0],p.inputs['Roughness'])
def craft(stage):
    atlas=[((69,67,65),.54,.37),((60,40,33),.05,.27),((159,122,79),.68,.43),((102,68,45),.02,.3),
           ((201,186,161),0,.17),((48,46,53),0,.17),((33,25,23),.015,.22),((152,115,80),.06,.24),
           ((175,124,93),0,.25),((33,26,24),0,.22),((160,142,119),0,.33),((24,17,14),0,.21)]
    h,w=160,2048
    y,x=grid(h,w);v=y/(h-1)
    base=[];norm=[];mix=[]
    for k,(tone,metal,shine) in enumerate(atlas):
        f=field(h,w,4);blob=field(h,w,43,26);fine=rnd.normal(size=(h,w)).astype('float32')
        edge=fade(.37,.48,np.abs(v-.5));pits=fade(1.24,2.35,f+.22*blob)
        silk=np.sin(x*1.34+y*.3)*np.cos(y*1.7-x*.39)
        weather=.1*blob+.07*f+.044*fine
        bump=.06*f+.03*fine
        brightness=1+weather
        if k in [0,1,2,3,9]:
            streak=field(h,w,44,2)
            score=fade(1.43,2.4,streak+.17*fine)
            edge=fade(.315,.46,np.abs(v-.5)+.024*f+.017*blob)
            scratch=fade(.89,1.7,blob+fine*.11)*np.maximum(0,np.cos(x*.062+y*.65)**18)
            if k in [0,2]:
                wear=.21*score+.3*edge+.19*pits+scratch*.66
                brightness=1.0+weather*1.2+wear-.19*fade(-.8,-2,blob)
                brightness-=.28*fade(.048,.005,np.abs(v-.111))
                shine=shine+wear*.19-weather*.35-.09*pits
                bump=.07*f+.15*score+.022*fine-.15*pits-.075*scratch+.44*edge
            else:
                seam=fade(3,1,np.abs(y-20)) + fade(3,1,np.abs(y-(h-21)))
                thread=(fade(2,.8,np.abs(y-24))+fade(2,.8,np.abs(y-(h-25))))*fade(-.45,.2,np.sin(x*.32+.1*y))
                brightness=1+weather*1.31+.06*streak-.27*seam+.59*thread+.29*edge+.12*pits
                shine+=.04*streak-.06*blob
                bump=.065*fine+.07*f-.12*pits+.4*thread-.2*seam+.13*streak
        elif k in [4,5,7]:
            fold=field(h,w,30,112)
            brightness=1+weather*.65+.09*silk+.095*fold
            bump=.13*silk+.044*fine+.1*fold
            if k==7:
                rope=np.sin(y*.69+np.sin(x*.19)*1.4+x*.19)
                brightness=1+weather*.74+.24*rope
                bump+=.3*rope
        elif k==6:
            lock=field(h,w,8,130);wisps=field(h,w,1,125)
            brightness=1+.29*lock+.17*wisps+.06*fine+.11*blob
            shine=shine+.07*lock+.05*wisps
            bump=.19*lock+.08*wisps
        else:
            brightness=1+.04*weather
            bump*=.2
        base.append(rgb(tone,brightness))
        norm.append(normal(bump,1.16))
        mix.append(mask(metal,.955+.05*blob+.04*weather,shine))
    make(stage,'R8_Craft',np.vstack(base),np.vstack(norm),np.vstack(mix))
def fabric(stage):
    h=w=1024;y,x=grid(h,w);u=x/(w-1);v=y/(h-1)
    dye=field(h,w,89);cloud=field(h,w,25);grain=field(h,w,3);lint=rnd.normal(size=(h,w))
    twill=np.sin(y*1.79+.122*x)*np.sin(x*1.39-y*.46)
    damask=np.cos((x+y)*.13)*np.cos((x-y)*.13)
    hem=np.exp(-((v-.108)/.087)**2)
    # A stepped mountain brocade. 4 linked peaks with a small lozenge between repeats.
    tx=np.abs(((u*4+.5)%1)-.5)
    peak=v-(.184-.218*tx)
    outline=fade(.005,.001,np.abs(peak))+.76*fade(.005,.001,np.abs(peak+.019))
    line=fade(.005,.001,np.abs(v-.063))+fade(.005,.001,np.abs(v-.037))
    diamond=fade(.005,.001,np.abs(v-.108)+tx*.33-.029)*fade(-.005,-.001,np.abs(v-.108)+tx*.33-.025)
    trim=sat(outline+line+.82*diamond)
    shade=.875+.056*dye+.043*cloud+.04*grain+.043*lint+.097*twill+.045*damask+.056*hem
    shade-=.21*fade(.04,.0,v)
    base=rgb((219,224,230),shade)+rgb((80,61,36),trim)
    bump=.093*twill+.025*lint+.055*grain+.15*trim+.05*damask
    make(stage,'Armor_Brocade',base,normal(bump,1.35),mask(.025+trim*.25,.943+.028*cloud,.18+.04*grain+.21*trim))
def face(stage):
    h=w=1024;y,x=grid(h,w);v=y/(h-1);u=x/(w-1)
    z=1.516+.396*v
    a=(u-.5)*2*pi
    dx=np.abs(.077*np.sin(a))
    front=fade(1.55,.9,np.abs(a))
    def gauss(cx,cz,rx,rz):
        return front*np.exp(-((dx-cx)/rx)**2-((z-cz)/rz)**2)
    pore=rnd.normal(size=(h,w)); freckle=field(h,w,2)
    blot=field(h,w,24); speck=field(h,w,5)
    features=np.zeros((h,w,3))
    for tone,where in [
        ((-43,-39,-36),gauss(.032,1.748,.025,.015)),((-33,-30,-28),gauss(.029,1.758,.031,.006)),
        ((-15,-18,-18),gauss(.034,1.734,.023,.006)),((10,-6,-6),gauss(.048,1.717,.025,.014)),
        ((20,12,7),gauss(.045,1.727,.03,.009)),((-18,-16,-13),gauss(.056,1.689,.015,.022)),
        ((12,8,4),gauss(0,1.737,.009,.027)),((5,-7,-7),gauss(0,1.709,.019,.012)),
        ((-27,-22,-21),gauss(.014,1.701,.006,.005)),((-14,-15,-15),gauss(.022,1.692,.006,.013)),
        ((-10,-24,-13),gauss(.001,1.679,.025,.005)),((-23,-21,-15),gauss(.002,1.665,.016,.004)),
        ((16,11,6),gauss(.005,1.653,.02,.009)),((14,10,4),gauss(.015,1.784,.035,.021))]:
        features+=rgb(tone,where)
    stubble=front*sat(fade(1.672+dx*.6,1.658+dx*.6,z)*fade(1.6,1.646,z)+gauss(.012,1.69,.018,.006)*.74)
    shade=.97+.018*blot+.012*speck+.009*pore-.16*fade(1.651,1.593,z)-.115*fade(1.79,1.84,z)
    skin=rgb((185,132,99),shade)+features-rgb((23,12,5),stubble*(.91+.31*freckle))
    skin-=rgb((16,14,9),sat((speck+.13*blot-1.96)*2)*front)
    norm=.023*freckle+.015*pore+.019*stubble*freckle
    make(stage,'R8_Face',skin,normal(norm,1.14),mask(0,.95+.02*blot,.26+.031*speck+.1*gauss(0,1.72,.012,.019)))
def fur(stage):
    w,h=1024,512
    y,x=grid(h,w);t=y/(h-1)
    # Seven slightly different clumps broken by long fibres, roots at v=0.
    i=x//128
    center=(x%128)/128-.5
    curve=.075*np.sin(t*4.3+i*3)*t+.055*t*t*np.sin(i*3.2)
    p=center+curve+.014*np.sin(i*2.7+t*4+center*11)
    seed=field(h,w,3,128); dust=field(h,w,2,28);bunch=field(h,w,10,93)
    strand=np.cos(p*248+i*13+np.sin(p*39+i*3)*2.7+np.sin(18*t+i)*.18)
    hair=seed*.115+dust*.076+.167*strand+.17*bunch
    tip=sat((t-.35)*1.7)
    length=.94-.48*(np.abs(p)*2)**1.56+.087*seed+.055*strand+.087*bunch
    alpha=sat((length-t)*30)*fade(.49,.365,np.abs(center))*fade(-.012,.045,t)
    shade=.79+.125*np.sin(i*4.9)+hair+.63*t-.58*fade(.68,.95,t)
    base=rgb((100,83,72),shade)+rgb((34,37,34),tip*sat(bunch+.2))
    base-=rgb((26,24,18),fade(.3,.02,t))
    make(stage,'R8_Mantle',np.dstack([base,alpha*255]),normal(.037*strand+.044*seed+.021*dust,1.4))
def build(stage):
    for f in (craft,fabric,face,fur):f(stage)

