"""Two-layer guard hair and softer underfur on the original mantle pattern."""
from math import sin,cos,pi
import bpy
import numpy as np
from r8_mesh import V,zaxis,mantle_skin,FUR,ease,rng,rnd
from r8_fabric import grid,field,normal,rgb,make,fade,sat

def atlas(stage):
    h,w=1024,2048
    y,x=grid(h,w)
    t=y/(h-1)
    island=x//256
    a=(x%256)/255-.5
    u=a+.021*np.sin(6*t+island*2.7+a*7)+.041*t*t*np.sin(7*a+island)
    u+=.012*np.sin(a*13+2.7*t+island*4)
    centre=fade(.498,.324,abs(a))
    fibre=u*256+1.58*np.sin(2*t+28*u)
    twist=np.sin(1.68*fibre+np.sin(fibre*.21+t*5))
    clump=np.sin(fibre*.307+np.sin(fibre*.077+island))
    lock=field(h,w,9,460);strand=field(h,w,1.3,610);dust=field(h,w,1.7,28)
    length=.86-.31*abs(2*u)**1.46+.188*twist+.137*clump+.091*strand+.111*lock
    alpha=fade(0,.122,t)*centre*fade(0,.077,length-t)
    alpha*=sat(.57+.40*twist+.197*clump+.12*strand+.32*fade(.74,.16,t)+.156*lock)
    shade=.79+.093*twist+.178*strand+.04*dust+.147*clump+.163*lock+.13*t+.069*np.sin(4.71*island)
    color=rgb((106,95,84),shade)+rgb((29,28,27),fade(.44,.89,t)*sat(.68+.59*lock))
    color-=rgb((34,29,25),fade(.27,0,t))
    make(stage,'R10_Mantle',np.dstack([color,alpha*255]),normal(.038*twist+.029*strand+.014*clump,1.17))

def tuft(form):
    # Only the previous card shell is replaced, the fitted hide and clasps stay.
    bpy.data.objects.remove(bpy.data.objects['R8_31_Mantle'],do_unlink=True)
    hair=form()
    def surface(a,t):
        c=cos(a)
        v=min(1,t)
        ht=1.614+.062*sin(pi*v)-.124*v**1.47-.068*c-.146*max(c,0)**5*(.35+.65*v)
        return V(((.09+.195*v)*sin(a),(.095+.146*v)*c-.013,ht-.316*max(0,t-1)))
    for side in (-1,1):
        for level in range(3):
            for j in range(10 if not level else 7):
                count=(49+10*j if not level else 36+8*j if level==1 else 37+7*j)
                for i in range(count):
                    a=side*(.408+(pi-.4)*(i+rnd(-.49,.49))/count)
                    start=(j+rnd(-.46,.46))/(10 if not level else 7)
                    start=max(.001,start)
                    lateral=V((cos(a),-sin(a),0))
                    out=V((sin(a),cos(a),0))
                    width=rnd(.012,.024) if not level else rnd(.0032,.0092)
                    span=rnd(.22,.49) if not level else rnd(.207,.537)
                    if level==2:
                        width*=.45
                        span*=.81
                    sweep=rnd(-.022,.022)+sin(8*a+3.9*start)*.015
                    curl=rnd(.012,.025)+.006*level
                    rise=rnd(.003,.027)+level*.012
                    swing=rnd(-.21,.21)
                    twist=rnd(-.26,.26)
                    seed=rng.randrange(8)
                    length=rnd(.13,.20)
                    rows=[]
                    steps=7 if not level else 6
                    for k in range(steps+1):
                        t=k/steps
                        frac=start+span*t
                        p=surface(a,frac)
                        p+=out*(length*max(0,frac-1)+t*rise)+lateral*(t*sweep+sin(t*pi)*.0064+sin(3.7*t+6*a)*.0043)
                        p+=zaxis*(.008+curl*sin(2.73*t)+.003*level)
                        across=lateral+zaxis*(swing+t*twist)
                        half=.5*width*(.88+.059*sin(pi*t)-.849*t**1.73)
                        rows.append([p+across*half*u+(out+zaxis)*.038*width*(1-u*u) for u in (-1,0,1)])
                    hair.grid(rows,FUR,mantle_skin,uv=lambda u,v:((seed+.005+.99*u)/8,.002+.996*v),flip=side<0)
    hair.finish('33_GuardHair',False)
