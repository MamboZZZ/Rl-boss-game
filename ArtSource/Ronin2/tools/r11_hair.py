"""R11 hair. A loose off-centre fringe, weighted side locks and a low, bound fall.
Guides are authored in millimetres relative to the Blender rest pose, Z up, +Y forward.
The alpha ends are real geometry with tapered coverage, not a screen-space overlay.
"""
from math import cos,sin,pi,sqrt
from random import Random
import numpy as np
from r8_mesh import V,X,Y,zaxis,TAU,ease,bez,between,GILT,STRAP,TWILL
from r8_fabric import grid,field,normal,mask,rgb,make,fade,sat

def fibre(stage):
    h,w=768,2048
    y,x=grid(h,w)
    u=x/w;v=y/h
    hair=field(h,w,1.4,276)
    group=field(h,w,11,287)
    frost=field(h,w,47,191)
    grain=field(h,w,1.37,45)
    p=x+1.72*np.sin(v*4.2+u*27)+.4*group+.15*hair
    line=np.sin(p*1.65+.31*grain)+.39*np.cos(p*2.65)
    glint=sat(.26+.5*hair+.13*frost)
    dye=rgb((65,61,66),.904+.096*line+.113*hair+.071*group+.076*frost+.023*grain)
    dye+=rgb((18,17,17),glint)
    dye-=rgb((6,6,6),fade(.36,0.,v))
    make(stage,'R10_Mane',dye,normal(.027*line+.021*hair+.016*group,1.19),mask(0,.98+0*v,.309+.053*group+.12*glint))

def fringe(stage):
    # Each clump splits into several smaller groups, with a final layer of stray fibres.
    h,w=1024,2048
    y,x=grid(h,w); t=y/(h-1); island=x//256
    a=(x%256)/255-.5
    bend=.019*np.sin(4.1*t+island*2.3)+.014*np.cos(t*6+island)*t
    p=a+bend+.008*np.sin(island+t*3+a*10)
    line=(p+.5)*256 + 1.6*np.sin(p*32+t*2.4+island)
    grain=field(h,w,1.17,38);dust=field(h,w,1.21)
    pattern=np.cos(2.18*line+.43*np.sin(line*1.62)+dust*.27)
    clump=np.sin(line*.45+np.sin(line*.091+2*t)+island)
    split=np.sin(line*.192+island+np.sin(t*5+line*.041))
    end=.948-.262*abs(2*p)**1.24+.048*clump+.053*split+.068*pattern
    edge=fade(.491,.433,np.abs(a))
    alpha=fade(0,.065,t)*edge*fade(0,.038,end-t)
    alpha*=sat(.92-.61*fade(.19,.483,np.abs(p))+.165*clump+.255*pattern+.141*split+.031*grain)
    color=rgb((65,60,66),.934+.116*split+.157*clump+.183*pattern+.052*grain+.022*dust+.025*t)
    make(stage,'R10_Fringe',np.dstack([color,255*alpha]),normal(.025*pattern+.023*clump+.009*grain,1.1),mask(0,.91+0*t,.289+.042*clump+.12*pattern))

def dress(form, mane, cards, surface):
    q,bind,locks=form(),form(),form()
    rng=Random(711813)
    rnd=rng.uniform
    def at(p):return V(p)*.001
    def guides(*rows):return [at(row) for row in rows]

    def sweep(path,radius,axis=X,weight='Head',b=.43,turn=0.,n=22,width=8,start=.54):
        # Strands run in the V direction in the tangent frame, including the final flyaways.
        a=rnd(.02,.8)
        scale=max(.002,min(.18,radius*7.2))
        q.sweep(bez(path,n),lambda t:radius*(.006+start*(1-t)**2+(.88+.122*t)*sin(pi*t)**.74),
                mane,weight,width,axis=axis,ovality=b,twist=turn,uv=lambda u,v:(a+u*scale,.01+.98*v))

    def card(knots,axis,radius,weight='Head',twist=0.,n=19,bend=.16):
        path=bez(knots,n)
        rows=[]
        span=axis
        for j,p in enumerate(path):
            t=j/n
            tangent=(path[min(j+1,n)]-path[max(0,j-1)]).normalized()
            if abs(tangent.dot(span))>.996:span=tangent.orthogonal()
            span=(span-tangent*tangent.dot(span)).normalized()
            up=tangent.cross(span)
            turn=twist*t
            normal=span*cos(turn)+up*sin(turn)
            arch=up*cos(turn)-span*sin(turn)
            r=radius*(.69+.34*sin(pi*t)-.47*t*t)
            rows.append([p+normal*r*u+arch*r*bend*(1-u*u) for u in (-1.,-.5,0.,.5,1.)])
        l=rng.randrange(8)
        locks.grid(rows,cards,weight,uv=lambda u,v:((l+.009+.982*u)/8,.002+.996*v))

    def lock(path,radius,axis=X,weight='Head',turn=0.,fan=3,bulk=.34,loose=2,near=Y,framed=False):
        # Sweep the core of each tress, then break the outline with curved cards.
        axis=axis.normalized()
        p=path[-1].lerp(path[-2],.139 if framed else .17)
        sweep(path[:-1]+[p],radius*.838,axis,weight,bulk,turn,22,10,.53)
        for i in range(fan):
            f=i/max(1,fan-1)*2-1
            side=(f*.65+rnd(-.12,.12))*radius
            lift=near*(radius*(bulk+.027)*rnd(.6,1.06))
            delta=axis*side
            roots=[k+delta+lift*(sin(pi*(j+.21)/len(path))**.65) for j,k in enumerate(path)]
            roots[-1]+=axis*rnd(-.004,.004)+zaxis*rnd(-.0045,.009)
            card(roots,axis,radius*rnd(.45,.7),weight,turn+rnd(-.19,.19),bend=rnd(-.18,.18))
        for j in range(loose):
            off=rnd(-.9,1.04)*radius
            tips=[k+off*axis+near*radius*bulk*rnd(1.,1.67) for k in path]
            tips[-1]+=axis*rnd(-.0038,.0038)+zaxis*rnd(-.004,.004)
            if framed:tips[-1]=tips[-1].lerp(path[-2],.158)
            sweep(tips,rnd(.00009,.000213),axis,weight,.68,turn,16,4,.57)

    # A continuous domed base directs the highlights over the parting rather than
    # tracing raised individual tubes from the temples to the crown.
    def shell(a,t):
        k=abs(a)
        bottom=1.797+.036*ease(.45,.012,k)-.036*ease(.49,1.34,k)-.063*ease(1.25,1.69,k)-.024*ease(1.69,2.8,k)
        z=bottom+(1.862-bottom)*t
        v=max(0,(z-1.743)/.119)
        width=sqrt(max(.0001,1-v*v))
        x=.092*sin(a)*width
        y=-.007+.116*cos(a)*width
        direction=V((sin(a),cos(a),0))
        loc=V((x,y,z))
        if k>1.64:
            loc.y+=.023*ease(1.64,2.57,k)*ease(1.752,1.67,z)
            loc.x*=1-.24*ease(1.55,1.92,k)*ease(1.73,1.66,z)
            loc.z+=.003*sin(21*a+.6)*ease(.23,.0,t)
        if t<.58:
            s=surface(a,z)
            loc=loc.lerp(s+direction*(.007-.011*ease(.55,.01,k)*ease(.19,0,t)),ease(.58,.03,t)*ease(1.68,.91,k))
        # Tuck the cap behind the ear. Break the short lower edge under the
        # swept locks instead of exposing a line across the ear cartilage.
        tuck=ease(1.16,1.47,k)*ease(2.62,1.97,k)*ease(1.78,1.709,z)
        loc.x*=1-.39*tuck
        loc.y-=.009*tuck
        loc.z+=.008*tuck*sin(15*a)
        return loc
    q.loft([[shell(TAU*(i/112-.5),t/21)for i in range(112)]for t in range(22)],mane,'Head',flip=True)
    knot=at((0,-131,1706))
    part=at((-15,37,1854))

    # Long parallel sections blend the crown into the nape. An oblique part leaves the brow exposed.
    for side in (-1,1):
        lateral=side*X
        for j in range(22):
            t=j/21
            a=.65+t*2.39
            root=part.lerp(at((0,-74,1836)),t)
            root+=lateral*rnd(.0005,.006)
            u=V((sin(a)*side,cos(a),0))
            hi=at((side*(88-55*t),98-217*t,1868+9*sin(4.3*t)))+u*.008
            cheek=at((side*(119-96*t*t),42-195*t,1741+32*t))
            tuck=at((side*(93-78*t),-114-18*t,1673+49*t))
            end=knot+(u+zaxis*t)*.024
            nodes=[root,hi,cheek,tuck,end]
            axis=(Y*(1-t)+X*side*t).normalized()
            lock(nodes,.016+rnd(-.001,.003),axis,turn=side*.51,fan=2,bulk=.31,loose=0,near=u)
        # Over the ear, guides sweep backwards leaving a sliver of ear visible.
        for j in range(6):
            t=j/5
            nodes=guides((-14,60-52*t,1849+6*t),(side*76,105-45*t,1852),
                          (side*(105+5*t),53-43*t,1760),(side*94,-53,1683),(side*13,-135,1697))
            lock(nodes,.014,Y,turn=-side*.63,fan=2,loose=1,near=lateral)

    # Three sweeps split at centre-left. All tips sit in front of the brow and orbit.
    bangs=[
        [(-14,21,1859),(-22,92,1854),(-15,114,1787),(6,112,1753),(2,105,1733),5.8],
        [(-14,26,1860),(-15,97,1857),(14,114,1792),(26,105,1753),(16,102,1730),10.49],
        [(-4,24,1857),(38,91,1849),(42,113,1775),(39,102,1751),(29,93,1731),13.72],
        [(0,33,1859),(65,76,1857),(78,92,1774),(74,72,1734),(72,63,1694),18],
        [(-8,46,1859),(-15,102,1839),(-41,111,1765),(-87,89,1725),(-47,86,1696),9.38],
        [(-11,36,1860),(-25,104,1848),(-58,106,1776),(-95,73,1719),(-54,81,1680),10.91],
        [(-11,19,1859),(-57,97,1859),(-81,94,1782),(-93,57,1718),(-64,63,1667),11.1],
        [(-8,29,1859),(-71,86,1855),(-78,90,1793),(-95,38,1725),(-82,46,1674),15.3]]
    for i,section in enumerate(bangs):
        path=guides(*section[:-1])
        direction=1 if path[-1].x>0 else -1
        axis=(X-direction*Y*.13).normalized()
        lock(path,section[-1]*.001,axis,turn=-direction*.22,fan=5,bulk=.23,loose=2,framed=i>=4)
    for offset in (-.003,.002,.006):
        # Fine, curved shoots at the natural part. Root and tip have independent tangents.
        points=guides((-14,31,1858),(-15,104,1833),(-35,110,1778),(-90,88,1727),(-48,85,1698))
        card([p+X*offset for p in points],X,.004,'Head',twist=.39)
    # Scalp transition. Keep the opening narrow around the top of the forehead.
    for i in range(7):
        path=guides((-13,37,1855),(-15,87,1841),(-15,112,1799),(10,112,1763),(1,105,1732))
        card([p+X*(i-3)*.0012 for p in path],X,.0031,'Head',twist=-.32)
    for i in range(8):
        path=guides((-14,35,1856),(-17,99,1840),(0,115,1787),(16,112,1758),(11,104,1734))
        card([p+X*(i-3)*.00172 for p in path],X,.0048,'Head',twist=-.21)
    # Narrow splits where the bangs feather toward the eyes.
    for i,j in enumerate((0,0,1,2,4,4,5,6)):
        path=guides(*bangs[j][:-1])
        edge=-1
        drift=X*rnd(.002,.006)*edge
        knots=[p+drift+Y*.0047 for p in path]
        knots[-1]+=zaxis*rnd(.002,.017)
        card(knots,X,.0032,twist=edge*.34)

    state=rng.getstate()
    for j in (4,5,6):
        for k in range(3):
            path=guides(*bangs[j][:-1])
            points=[p+X*(k-1)*.00188+Y*.0025 for p in path]
            points[-2]+=X*rnd(-.0018,.0018)
            points[-1]+=zaxis*rnd(.0,.009)+X*rnd(.0006,.00234)
            card(points,X,.00315,twist=-.16)
    rng.setstate(state)

    for side in (-1,1):
        # These longer locks are carried by the two damped tress joints below the ear.
        name='tress_'+('r' if side>0 else 'l')
        def carry(p):return between('Head',name,.53*ease(1.751,1.601,p.z))
        outward=X*side
        for j in range(5):
            k=j/4
            path=guides((side*39,51,1832),(side*(88+3*k),82-32*k,1793),
                        (side*84,63-14*k,1721),(side*(92+8*k),46-21*k,1660),
                        (side*(66+16*k),65-12*k,1543+55*k))
            lock(path,.00835,(X-Y*side*.7).normalized(),carry,-side*.46,4,.43,2,(Y+outward).normalized())
        for j in range(18):
            t=j/17
            path=guides((side*72,32,1785),(side*(86+9*t),50-25*t,1712),
                        (side*(81+12*t),20-18*t,1642),(side*(60+5*t),66,1610+rnd(-25,20)))
            card(path,Y,.00345,carry,.51*side,n=15)
        # A light veil connects the sideburn to the crown while the ear stays visible.
        state=rng.getstate()
        for j in range(7):
            t=j/6
            path=guides((side*63,59,1816),(side*(92+7*t),52-31*t,1771),
                        (side*(90+6*t),28-32*t,1735),(side*(86+3*t),9-19*t,1693+rnd(-6,7)))
            card(path,Y,.0064,carry,-.35*side)
        for j in range(4):
            t=j/3
            path=guides((side*87,57,1726),(side*(91+7*t),57-14*t,1668),
                        (side*(89-8*t),56-4*t,1625),(side*(61+9*t),64,1607+rnd(-21,14)))
            card(path,(X*.62-Y*side).normalized(),.00365,carry,-.56*side)
        rng.setstate(state)
        # Slim, layered locks sweep over the upper edge of the ear.
        for j in range(10):
            t=j/9
            path=guides((side*57,17,1833),(side*96,26,1791),
                        (side*107,14-29*t,1755),(side*92,-27*t,1684-18*t))
            card(path,Y,.012,carry,side*.38,n=20)
        for j in range(6):
            t=j/5
            path=guides((side*86,-23,1770),(side*103,-62,1714),
                        (side*76,-112,1664),(side*43,-110,1651+rnd(-10,14)))
            card(path,Y,.011,twist=.35*side)
    # Loose curls across the jaw in front of the lower strands.
    for side in (-1,1):
        name='tress_'+('r' if side>0 else 'l')
        def carry(p):return between('Head',name,.53*ease(1.751,1.601,p.z))
        for j in range(15):
            u=j/14.
            knots=guides((side*78,52,1763),(side*(94+2*u),58-19*u,1691),
                         (side*87,59-16*u,1654),(side*(57+6*u),71-9*u,1633-23*u+rnd(-9,7)))
            card(knots,(X-Y*side*.53).normalized(),.0025,carry,twist=side*.25,n=13)
    # A soft under-layer where the bangs part, then sparse temple-to-nape wisps.
    for i in range(6):
        path=guides((-12,18,1853),(-2,91,1847),(17,112,1797),(32,98,1751),(25,97,1737))
        card([p+X*(i-2.5)*.0024 for p in path],X,.0082,twist=-.16)
    for side in (-1,1):
        for i in range(16):
            t=i/15
            path=guides((side*64,34,1821),(side*(97+7*t),26-26*t,1788),
                        (side*107,21-46*t,1741),(side*88,-46-13*t,1685),
                        (side*58,-109,1668+15*t))
            card(path,Y,.0091,twist=.44*side)
        for i in range(14):
            t=i/13
            path=guides((side*70,-29,1788),(side*93,-51-17*t,1736),
                        (side*83,-104,1671),(side*52,-133,1656+32*t))
            card(path,zaxis,.0096,twist=.12*side)
    # Fine strands drift across the temple and disappear into the tie.
    for side in (-1,1):
        for j in range(28):
            t=j/27
            path=guides((side*78,31,1812),(side*103,36-28*t,1760),
                        (side*(102+4*t),7-21*t,1721),(side*91,-28-29*t,1688+7*t))
            off=(Y+side*X*.43).normalized()
            card(path,off,rnd(.0018,.0045),twist=.34*side)
            if j%2==0:sweep(path,rnd(.000166,.000255),off,n=17,width=4)
        # Break up the contour of the jaw with a few independent tips.
        for j in range(5):
            path=guides((side*83,56,1720),(side*91,56-3*j,1681),
                        (side*79,64,1646),(side*(59+j),71,1625-5*j))
            sweep(path,.00032,X,n=18,width=4)
    # The bind and fall clear the mantle at rest. Use the existing crest and cord springs.
    bind.bead(knot-Y*.005,(.047,.038,.04),TWILL,'Head',22,10)
    for j in range(4):
        p=knot-Y*(.011+.003*j)
        bind.ring(p,X*.047,zaxis*.041,.0032,GILT if j in (0,3) else STRAP,'Head',32,7)
    def tail(p):return between('Head','crest',.83*ease(-.144,-.273,p.y))
    for i in range(18):
        a=i*TAU/18
        d=X*sin(a)+zaxis*cos(a)
        knots=[knot+d*.02,at((3,-169,1728))+d*.047,at((18,-232,1696))+d*.044,
               at((-11,-236,1634))+d*.041,at((-43,-290,1581))+d*.027,
               at((-27+rnd(-17,17),-309+rnd(-35,21),1546+rnd(-42,17)))]
        lock(knots,rnd(.012,.019),d.cross(Y),tail,rnd(-1.17,.77),fan=2,loose=1,near=d)
    for side,suf in ((-1,'l'),(1,'r')):
        def tie(p):return between('Head','tail_'+suf,ease(-.14,-.262,p.y))
        path=guides((28*side,-132,1729),(57*side,-187,1696),(52*side,-240,1642),(37*side,-288,1550))
        strap=bez(path,18)
        bind.grid([[v+X*.0055*u+zaxis*.003*u for u in (-1,0,1)] for v in strap],STRAP,tie)
        bind.sweep([p+X*.0055+zaxis*.003 for p in strap],.00081,GILT,tie,5)
    # Round the crown as a whole so the crown guides follow the skull.
    for group in (q,locks):
        for p in group.verts:
            uplift=ease(1.771,1.852,p.z)
            p.z+=uplift*(.0105-.014*min(1.46,(p.x/.087)**2+(p.y/.105)**2))
            # Give the back-combed locks some volume down to the tie.
            p.y-=.0146*ease(-.034,-.104,p.y)*ease(1.822,1.748,p.z)*ease(1.672,1.696,p.z)
            if p.z>1.764 and p.y>.056:
                p.y-=.0058*ease(1.764,1.85,p.z)*ease(.056,.106,p.y)
    q.finish('43_Hair')
    bind.finish('44_Bindings',False)
    locks.finish('46_Fringe',False)
