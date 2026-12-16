"""A continuous head sculpt, individually modeled features, tied cloth and swept hair for R8."""
from r8_mesh import *
# height, temporal radius, front plane, rear plane. The jaw and neck have separate topology.
profile=[(1.631,.014,.074,.049),(1.634,.025,.085,.026),(1.641,.042,.094,.001),
         (1.652,.054,.096,-.022),(1.662,.062,.096,-.043),(1.672,.069,.096,-.052),
         (1.683,.07,.098,-.066),(1.696,.073,.098,-.079),(1.711,.076,.099,-.089),
         (1.726,.08,.1,-.098),(1.736,.082,.101,-.104),(1.746,.081,.101,-.108),
         (1.754,.08,.104,-.112),(1.766,.08,.107,-.116),(1.777,.081,.104,-.117),
         (1.795,.082,.099,-.116),(1.818,.081,.094,-.113),(1.842,.079,.086,-.108),
         (1.862,.074,.076,-.098),(1.884,.061,.059,-.082),(1.898,.041,.039,-.061),
         (1.907,.015,.012,-.032),(1.909,.004,-.004,-.014)]
def raised(x,z):
    x=abs(x)
    def lump(dx,dz,rx,rz):
        val=((x-dx)/rx)**2+((z-dz)/rz)**2
        return 0 if val>13 else exp(-val)
    bridge=interp([(1.675,.0,.01),(1.695,.002,.008),(1.7,.011,.009),(1.706,.022,.011),
                   (1.711,.025,.012),(1.728,.021,.011),(1.746,.013,.01),(1.762,.005,.011),(1.778,0,.011)],z)
    v=bridge[0]*exp(-(x/bridge[1])**2)
    v+=.0083*lump(.0138,1.705,.0068,.0078)-.0022*lump(.0084,1.701,.0039,.0019)
    v+=.0036*lump(.04,1.723,.03,.018)-.0018*lump(.051,1.698,.015,.024)
    v-=.0041*lump(.033,1.748,.019,.0104)
    v+=.0033*lump(.03,1.762+(.006*x/.04),.027,.0067)+.002*lump(.009,1.766,.005,.012)
    v+=.0031*lump(.029,1.731,.022,.005)-.0015*lump(.029,1.735,.016,.0016)
    v+=.006*lump(0,1.685,.027,.017)+.002*lump(.005,1.694,.0026,.007)
    v-=.0018*lump(.02+(1.702-z)*.34,1.692,.0025,.011)
    v+=.0031*lump(.006,1.654,.016,.008)-.0024*lump(.003,1.667,.016,.003)
    v+=.002*lump(.026,1.677,.021,.012)
    return v
def front(x,z):
    r,f,b=interp(profile,z)
    v=abs(x)/r
    return .5*(f+b)+(f-b)*.5*(max(0,1-v**2.19)**.445)+raised(x,z)*ease(1,.77,v)
def uvface(x,z):
    return (.5+atan2(x,sqrt(max(.0000001,interp(profile,z)[0]**2-x*x)))/TAU,(z-1.516)/.396)
def skull():
    q=Tailor()
    n=94;zs=sorted(set([a[0] for a in profile]+[1.645+i*.0023 for i in range(61)]))
    zs=[v for i,v in enumerate(zs) if i==0 or v-zs[i-1]>.00072]
    def angle(u):
        a=2*u-1
        return pi*a*(.397+.603*abs(a)**2.65)
    rows=[]
    for h in zs:
        r,f,b=interp(profile,h)
        row=[]
        for i in range(n):
            a=angle(i/n);x=r*sin(a)
            if cos(a)>=0:y=front(x,h)
            else:y=(f+b)*.5+cos(a)*(f-b)*.5
            # Pull the mandibular angle back up into the ear.
            z=h+.016*ease(.42,1.91,abs(a))*ease(1.705,1.637,h)
            row.append(V((x,y,z)))
        rows.append(row)
    def uvs(u,v):return (.5+angle(u)/TAU,(zs[round(v*(len(zs)-1))]-1.516)/.396)
    q.loft(rows,FACE,'Head',flip=True,uv=uvs)
    def neck(p):
        return between('neck_01','Head',ease(1.59,1.689,p.z)*.65)
    q.bands([(1.486,.082,.077,0,-.01),(1.545,.074,.069,0,-.011),(1.594,.063,.068,0,-.011),(1.639,.058,.059,0,-.01),(1.682,.06,.061,0,-.012),(1.709,.06,.071,0,-.01)],SKIN,neck,28)
    for side in [-1,1]:
        def ear(dx,dy,dz):return V((side*(.078+dx),dy,1.718+dz))
        q.bead(ear(.002,-.008,.002),(.015,.019,.034),SKIN,'Head',13,8)
        q.bead(ear(.0153,-.004,.002),(.0025,.01,.02),STRAP,'Head',10,5)
        outer=[ear(.012+.002*cos(t),-.008+.014*sin(t)+.008*cos(t),.031*cos(t)) for t in [i*TAU/16 for i in range(17)]]
        q.sweep(outer,.0039,SKIN,'Head',6)
        q.sweep([ear(.017,.001,-.013),ear(.019,-.008,.004),ear(.016,-.006,.017)],[.003,.0035,.002],SKIN,'Head',6)
    q.finish('40_Sculpt')
def features():
    eyes=Tailor()
    def place(side,x,z,thickness=0):return V((side*x,front(x,z)+thickness,z))
    # Three nested eyelid arches. The visible sclera and iris lie inside the wet margin.
    for side in (-1,1):
        def bounds(t):
            turn=sin(pi*t)**.72
            line=1.7418+.00355*t
            return .014+.0355*t,line-.0029*turn,line+(.0045+.00046*(1-t))*turn
        def sclera(t,v):
            x,z0,z1=bounds(t)
            z=mix(z0,z1,v)
            return place(side,x,z,.00125+.00245*sin(pi*t)*(.5+.5*sin(pi*v)))
        eyes.grid([[sclera(t/26,v/6) for t in range(27)] for v in range(7)],EYES,'Head',flip=side>0)
        for k in [0,1]:
            edge=[sclera(i/24,k) for i in range(25)]
            eyes.sweep(edge,lambda f:(.00097 if k else .00039)*sin(pi*f)**.4,INK if k else STRAP,'Head',5)
            for r in (0,1):
                curve=[]
                for i in range(19):
                    t=(i+1)/20; x,z0,z1=bounds(t)
                    distance=(.0021+.0035*r)*sin(t*pi)
                    z=z1+distance if k else z0-distance
                    curve.append(place(side,x,z,.0015 if not r else .0007))
                eyes.sweep(curve,lambda f:(.00183 if not r else .00063)*sin(pi*f)**.65,SKIN if not r else STRAP,'Head',5)
        # Curved iris patches conform exactly to the eye aperture.
        for rad,slot,dy in [(.00664,INK,.00026),(.00581,HIDE,.00053),(.00361,INK,.00082)]:
            grid=[]
            for i in range(18):
                v=i/17;t=.48+(v-.5)*rad*2/.0355
                x,z0,z1=bounds(t);cut=sqrt(max(0,1-(v*2-1)**2))*rad
                grid.append([sclera(t,sat((1.74425+f*cut-z0)/(z1-z0)))+Y*dy for f in (-1,-.66,-.33,0,.33,.66,1)])
            eyes.grid(grid,slot,'Head',flip=side<0)
        eyes.bead(sclera(.48-.057*side,.703)+Y*.0011,(.00064,.00033,.00064),IVORY,'Head',7,4)
        # Brow with a clean downward cut at the inner end and broken hair tips.
        path=[]
        for i in range(18):
            t=i/17
            x=.0105+t*.051
            z=1.7535+.0087*sin(pi*t*.74)+.0012*t-.002*ease(.72,1,t)
            path.append(place(side,x,z,.0027))
        eyes.sweep(path,lambda t:(.00093+.00022*sin(t*pi))*ease(1.02,.76,t),HAIR,'Head',8,Y,3.05)
        for j in range(17):
            t=rnd(.02,.72)
            i=round(t*17)
            a=path[i];b=path[i+3]
            dz=rnd(-.004,.002)
            eyes.sweep([a+Y*.0014+zaxis*dz,b+Y*.0018+zaxis*(dz+.0023)],[.00055,.00015],INK,'Head',3)
        # Nostrils tilt upward into the clamped alar crease.
        eyes.sweep([place(side,x,z,.0012) for x,z in [(.005,1.701),(.008,1.7022),(.0128,1.7026),(.0163,1.701)]],[.00043,.00145,.00127,.00028],LINER,'Head',7)
        eyes.sweep([place(side,x,z,.00063) for x,z in [(.0173,1.701),(.0197,1.704),(.0178,1.711)]],[.00019,.00073,.00024],STRAP,'Head',5)
    # Closed lip seam and separate cupid's bow.
    def mouth(t,v):
        a=abs(t);x=t*.027
        fall=max(0,1-a*a)
        line=1.678+.0017*exp(-((a-.257)/.22)**2)-.0016*a
        z=line+v*fall*(.0041 if v>=0 else .005)
        return V((x,front(x,z)+(.0013+.00203*sin(pi*abs(v))+.00162*(1-v*v))*fall+.00028,z))
    for up in (-1,1):
        rows=[[mouth(i/15-1,up*(.044+j*.95/5)) for i in range(31)] for j in range(6)]
        eyes.grid(rows,FACE,'Head',uv=lambda u,v:uvface((u-.5)*.048,1.678+up*v*.005),flip=up>0)
    eyes.sweep([mouth(i/15-1,0)+Y*.00078 for i in range(31)],lambda t:.00037+.00019*sin(t*pi),LINER,'Head',5)
    eyes.finish('41_EyesAndLips',False)
def hair():
    hair=Tailor()
    # A fitted scalp under swept volumes, sufficiently low below the headband all around.
    def shell(a,t):
        front=cos(a)
        base=1.794-.12*ease(.47,-.85,front)
        h=mix(base,1.929,t)
        crown=sqrt(max(.0005,1-(max(0,h-1.818)/.111)**2))
        return V((.088*sin(a)*crown,-.013+.115*cos(a)*crown,h))
    hair.loft([[shell(TAU*i/40,j/16) for i in range(40)] for j in range(17)],HAIR,'Head',flip=True)
    # A ribbon sweep whose flattened plane turns into the high knot.
    def lock(pts,root,thick,normal,w='Head',n=6,spin=0,slot=HAIR,tip=.001,profile=.51):
        pts=bez(pts,n)
        def r(t):return root*(1-t)**1.3+sin(pi*t)**.79*thick+t*tip
        hair.sweep(pts,r,slot,w,5 if root<.004 else 7,axis=normal,ovality=profile,twist=spin,uv=lambda u,v:(u*.37+.11,v*.94+.034))
    # Back-combed crown. Paths retain high ridges in silhouette without a sawtooth hairline.
    for side in (-1,1):
        for i in range(19):
            a=side*(.023+i*.165+rnd(-.053,.045))
            outward=V((sin(a),cos(a),0))
            tangent=V((cos(a),-sin(a),0))
            start=shell(a,.0)+outward*.001
            top=shell(a,.38)+outward*rnd(.003,.018)
            mid=shell(a,.84)+zaxis*rnd(.008,.042)+outward*.016
            end=V((side*rnd(-.003,.034),-.056+rnd(-.023,.024),1.909+rnd(-.013,.028)))
            lock([start,top,mid,end],.008,.009,tangent,n=10,spin=rnd(-.69,.66),profile=.68)
        # Hair pulled past the ear and over the temple.
        for i in range(6):
            a=side*(.87+i*.071)
            start=shell(a,.32)
            p=V((side*(.08+.003*i),.058-.007*i,1.794))
            end=V((side*rnd(.074,.093),.001+.007*i,rnd(1.701,1.753)))
            lock([start,p+Y*.026,p+zaxis*(-.014),end],.005,.004,Y,n=8,profile=.51)
        for k in range(9):
            a=side*rnd(1.66,2.94)
            p=shell(a,.32);off=V((sin(a),cos(a),0))
            end=shell(a,.016)+off*rnd(.011,.045)-zaxis*rnd(.015,.059)
            lock([p,p+off*.038-zaxis*.06,end],.004,.0035,off.cross(zaxis),n=6,spin=rnd(-1,1))
        for k in range(5):
            # Loose windswept forelocks above the forehead wrap.
            d=V((side*(.083+k*.003),.067+k*.002,1.854-.011*k))
            lock([(side*(.014+.004*k),.036,1.92),(.067*side,.112,1.936-rnd(0,.025)),d+Y*.002,d-zaxis*rnd(.015,.052)],.004,.004,X,n=10,spin=side*.57)
    # A tied-up knot supported by overlapping loops. Tip bones carry secondary motion.
    def knot(p):return between('Head','crest',ease(1.899,1.985,p.z))
    hair.bead((0,-.06,1.926),(.052,.053,.047),HAIR,knot,16,8)
    for j in range(3):
        hair.ring((0,-.055,1.93+j*.006),X*.04,Y*.044,.0051,HIDE,knot,20)
    for j in range(26):
        a=j*TAU/26
        off=V((sin(a),cos(a),0));lat=off.cross(zaxis)
        p0=V((0,-.055,1.939))+off*.022
        high=p0+off*.036+zaxis*rnd(.065,.116)-Y*.026
        p2=V((0,-.096,1.983))+off*rnd(.048,.117)+zaxis*rnd(-.022,.066)
        end=V((0,-.098,1.925))+off*rnd(.031,.085)+zaxis*rnd(-.04,.054)
        lock([p0,high,p2,end],.009,.0135,lat,knot,10,spin=rnd(-1.08,1.08),profile=.71)
    for j in range(39):
        a=j*TAU/39;off=V((sin(a),cos(a),0))
        p0=V((0,-.063,1.949))+off*.018
        arc=V((0,-.085,2.062))+off*rnd(.054,.105)
        end=V((0,-.127,1.946))+off*rnd(.061,.109)+zaxis*rnd(-.04,.07)
        lock([p0,arc,end],rnd(.0008,.0019),.0014,off.cross(zaxis),knot,9,spin=rnd(-1,1),tip=.00016)
    # Curving crown flyaways, with several stepped tips over the tie.
    for i in range(30):
        a=i*TAU/30
        d=V((sin(a),cos(a),0))
        side=d.cross(zaxis)
        root=V((0,-.062,1.945))+d*.026
        high=root+d*rnd(.034,.07)+side*.025+zaxis*rnd(.092,.143)-Y*.03
        middle=V((0,-.104,2.038))+d*rnd(.093,.139)+side*rnd(.025,.091)
        tip=V((0,-.136,rnd(1.922,2.006)))+d*rnd(.081,.145)+side*rnd(.043,.089)
        lock([root,high,middle,tip],.0037,.0048,side,knot,11,spin=rnd(-.75,.84),profile=.66,tip=.00019)
    # Seat swept strands below the compression wrap. A handful of loose forelocks are added separately.
    for p in hair.verts:
        a=atan2(p.x/.098,(p.y+.009)/.124)
        z0=1.786+.004*sin(2*a)-.046*ease(.27,-.97,cos(a))
        squeeze=ease(z0-.015,z0+.003,p.z)*ease(z0+.081,z0+.045,p.z)
        radius=((p.x/.089)**2+((p.y+.009)/.115)**2)**.5
        if radius>1:
            r=mix(1,1/radius,squeeze)
            p.x*=r;p.y=(p.y+.009)*r-.009
    hair.finish('42_TiedHair')
    # A folded ivory hachimaki, a rear knot, and two independently rigged tails.
    wrap=Tailor()
    def band(a,t):
        inset=.0014*sin(a*9+t*3)+.002*sin(a*4-2*t)
        b=.0015*sin(t*13+a*2)+.0037*sin(t*pi)
        z=1.786+.052*t+.005*sin(a*2+t)-.046*ease(.27,-.97,cos(a))
        return V(((.099+inset+b)*sin(a),-.009+(.126+b+inset)*cos(a),z))
    wrap.grid([[band(TAU*i/54,t/9) for i in range(54)] for t in range(10)],IVORY,'Head',True,False,flip=True)
    for t in (0,1):
        wrap.sweep([band(TAU*i/54,t) for i in range(55)],.0024,IVORY,'Head',5)
    wrap.bead((.001,-.136,1.761),(.033,.025,.021),IVORY,'Head',12,6)
    for side,s in [(-1,'l'),(1,'r')]:
        def wt(p):
            return between('Head','tail_'+s,ease(1.765,1.658,p.z))
        def trail(u,t):
            return V((side*(.011+.055*t+.026*u+.008*sin(6*t)),-.14-.048*t-.021*sin(pi*t)+.006*u*u,1.77-(.181+.012*side)*t+.014*u*t))
        wrap.grid([[trail(i/3-1,j/10) for i in range(7)] for j in range(11)],IVORY,wt,flip=side>0)
        for u in [-1,1]:wrap.sweep([trail(u,i/10) for i in range(11)],.0018,IVORY,wt,4)
        # Flyaways crossing the wrap
        for i in range(3):
            pts=bez([(side*(.01+.02*i),.066,1.883),(.078*side,.152-i*.004,1.875),(.11*side,.087,1.811-i*.016),(.081*side,.052,1.741-i*.012)],12)
            wrap.sweep(pts,lambda t:(.0039-.00098*i)*(1-t*.985),HAIR,'Head',5)
    wrap.finish('43_Headband',False)
def build():
    skull();features();hair()

