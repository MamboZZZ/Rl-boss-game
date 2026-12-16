"""R8 wrap coat, pleats, tassets and harness. Artwork is modeled on the rest skeleton."""
from r8_mesh import *
def garment_rig():
    bpy.context.view_layer.objects.active=rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    def extra(key,parent,p,q):
        b=rig.data.edit_bones.new(key)
        b.parent=rig.data.edit_bones[parent]
        b.head=p;b.tail=q;b.use_connect=False
        b.use_deform=True
    for sign,s in [(-1,'l'),(1,'r')]:
        extra('skirt_'+s,'thigh_'+s,(-sign*.093,.003,1.01),(-sign*.109,.0,.641))
        extra('coat_'+s,'pelvis',(-sign*.096,.052,1.06),(-sign*.165,.176,.68))
        extra('tail_'+s,'Head',(-sign*.014,.108,1.814),(-sign*.035,.139,1.615))
    extra('crest','Head',(0,.057,1.907),(0,.108,2.042))
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.update()

def robe():
    shop=Tailor()
    fit=[(.945,.195,.161,-.025),(1.021,.187,.162,-.02),(1.093,.17,.144,-.011),(1.147,.16,.14,-.006),
         (1.18,.176,.151,.003),(1.23,.17,.146,.006),(1.28,.183,.16,.01),(1.35,.185,.154,.012),
         (1.407,.21,.165,.008),(1.475,.223,.167,.001),(1.51,.231,.155,-.007),(1.552,.216,.13,-.01),
         (1.58,.146,.103,-.007),(1.602,.067,.073,-.004)]
    def chest(z,t,stretch=0):
        x,y,cy=interp(fit,z)
        ripple=.0085*sin(13*t+23*z)+.004*sin(26*t-18*z)+.004*sin(39*z+t*4.2)
        ripple*=.37+.65*ease(1.51,1.18,z)
        return V(((x+ripple+stretch)*sin(t),cy+(y+ripple+stretch)*cos(t),z))
    rows=[[chest(z,i*TAU/52) for i in range(52)] for z,*_ in fit]
    shop.loft(rows,BROCADE,trunk,flip=True,uv=lambda u,v:(u,.24+v*.74))
    # Two broad rolled lapels. Follow the changing rib cage, not the rest-space chord.
    for side in (-1,1):
        lower=1.387 if side==1 else 1.148
        off=.012 if side==1 else .025
        rows=[]
        for i in range(27):
            t=i/26;z=mix(lower,1.606,t)
            angle=side*mix(-.24 if side==1 else -.88,1.017,t**1.45)
            rows.append([chest(z,angle+side*u*.193,off+.007*(1-u*u)) for u in (-1,-.72,-.33,.1,.5,.8,1)])
        shop.grid(rows,BROCADE,trunk,uv=lambda u,v:(.01+u*.26,.225+v*.64),flip=side>0)
        for k,slot,r in [(0,LINER,.005),(-1,HIDE,.0039)]:
            shop.sweep([row[k] for row in rows],r,slot,trunk,5)
        if side==-1:strip=[row[0] for row in rows[-13:]]
        else:strip=[row[0] for row in rows[-20:]]
        shop.sweep([p+V((-.006*side,.002,.002)) for p in strip],.006,TWILL,trunk,8,ovality=.86)
    # Quilted shoulder cording and back seam
    for angle in (pi,pi-.078,pi+.078):
        path=[chest(1.15+i*.026,angle,.004) for i in range(16)]
        shop.sweep(path,.0027,LINER,trunk,5)
    # Folded inset neckline extending into the neck rather than ending at the sleeve seam.
    for side in (-1,1):
        def roll(t,k):
            z=1.301+.337*t+.006*side
            x=side*(-.022+.139*t+k*.05)
            y=.205-.046*t-.093*t**3-.015*k*t+.006*side
            return V((x,y+.011*sin(t*pi),z))
        rows=[[roll(j/20,i/3) for i in range(-3,4)] for j in range(21)]
        shop.grid(rows,BROCADE,trunk,uv=lambda u,v:(.24+.42*u,.3+.58*v),flip=side>0)
        # Fold the contrast binding around the same seam and under the neck.
        # It shares four rows with the lapel, so neither end can float away.
        tape=[]
        for j in range(25):
            t=j/24
            pts=[]
            for k in range(5):
                h=k/4
                p=roll(t,-1.08+h*.41)
                p.y += .001+.0028*sin(pi*h)-.039*ease(.76,.995,t)-.028*ease(.24,.01,t)
                pts.append(p)
            tape.append(pts)
        shop.grid(tape,IVORY,trunk,flip=side>0)
        shop.sweep([r[-1] for r in tape],.0021,LINER,trunk,6)
        shop.sweep([r[-1] for r in rows],.005,HIDE,trunk,7)
    shop.bands([(1.501,.118,.116,0,-.006),(1.566,.102,.108,0,-.004),(1.587,.076,.083,0,-.006),(1.612,.069,.071,0,-.011)],TWILL,mantle_skin,32)
    shop.finish('01_Coat')
    for sign,s in [(-1,'l'),(1,'r')]:
        arm='upperarm_'+s;clav='clavicle_'+s
        def armpit(p):
            k=ease(.135,.266,abs(p.x))
            return {arm:k,'spine_03':(1-k)*.24,clav:(1-k)*.76}
        body=Tailor()
        # Diagonal gathered folds on the short sleeves and stuffed edges
        controls=[(.116,.102),(.185,.124),(.256,.127),(.315,.117),(.338,.124),(.358,.118),(.382,.131),(.399,.124),(.413,.111),(.425,.12),(.438,.105),(.443,.082)]
        rows=[]
        for pos,r in controls:
            row=[]
            for i in range(32):
                a=TAU*i/32;d=r+.0055*sin(a*9+pos*22)+.003*sin(a*17)
                row.append(V((sign*(pos+.009*cos(a*3+pos*13)),-.072+sin(a)*d,1.527+cos(a)*d)))
            rows.append(row)
        body.loft(rows,BROCADE,armpit,uv=lambda u,v:(u,.038+.85*(1-v)))
        def cuff(x,r):return [(sign*x,-.073,1.527),r]
        for pos,r,slot in [(.422,.119,HIDE),(.438,.111,TWILL)]:
            pts,rad=zip(*[cuff(pos+x,r+y) for x,y in [(-.012,-.004),(-.009,.004),(.007,.006),(.012,0)]])
            body.sweep(pts,rad,slot,arm,24)
        body.finish('02_Sleeves_'+s)

def trousers():
    # Each leg is independently pleated, with gathered folds compressing above the gaiter.
    for side,s in [(-1,'l'),(1,'r')]:
        leg='thigh_'+s;calf='calf_'+s
        def weight(p):
            if p.z>.86:return between(leg,'pelvis',ease(.87,1.07,p.z))
            return between(calf,leg,ease(.466,.673,p.z))
        shop=Tailor()
        pattern=[(.397,.08,.093),(.423,.085,.096),(.444,.112,.135),(.46,.114,.151),(.479,.128,.159),
                 (.503,.119,.155),(.529,.124,.154),(.572,.13,.163),(.68,.12,.168),(.787,.115,.17),(.905,.104,.162),(.993,.102,.15),(1.065,.089,.129)]
        rows=[]
        for k,(z,rx,ry) in enumerate(pattern):
            row=[]
            for i in range(42):
                a=i*TAU/42
                fold=1+.071*sin(a*9-z*4)+.047*sin(13*a+8*z)+.03*sin(24*a+z*5)
                droop=.014*sin(3*a+14*z)+.007*sin(a*7+z*29)
                cx=side*(.087+.035*ease(.96,.51,z))
                row.append(V((cx+rx*fold*sin(a),(-.026+.017*ease(.48,.86,z))+ry*fold*cos(a),z+droop*ease(.76,.48,z))))
            rows.append(row)
        shop.loft(rows,TWILL,weight,flip=True)
        for i in (2,9,16,24,32,39):
            shop.sweep([r[i] for r in rows[2:-1]],.0024,LINER,weight,4)
        shop.finish('10_Pleats_'+s)
    shop=Tailor()
    shop.bands([(z,x,y,0,-.013) for z,x,y in [(.855,.066,.089),(.905,.164,.136),(1,.186,.156),(1.075,.174,.131)]],TWILL,'pelvis',28)
    shop.finish('10_Underwrap')

def skirt():
    # Panels fall over the moving thigh with a second, delayed layer across the back.
    for side,s in [(-1,'l'),(1,'r')]:
        leg='thigh_'+s
        # lower angle, sweep, drop, layer clearance, back follow
        spec=[(-.58,1.29,.577,.003,0),(.52,1.33,.582,.004,0),(1.725,1.42,.56,.009,1),
              (-.31,1.37,.445,.022,0),(1.003,1.18,.477,.023,0),(2.09,1.26,.387,.025,1),
              (.484,1.12,.308,.042,0),(1.595,1.11,.254,.05,1)]
        for index,(lo,span,drop,gap,back) in enumerate(spec):
            shop=Tailor()
            def pos(u,t,extra=0):
                a=lo+span*(u-.05*(t-.4))
                d=sin(a)
                z=1.082-drop*t+.018*sin(a*2.9+.42*index)*t*t+.009*(2*u-1)**2
                # Fit from a continuous small waist into two separate shells below the hips.
                f=ease(0,.29,t)
                cx=.089+.031*ease(.95,.58,z)
                rx=.111+.023*ease(.94,.625,z)+.017*t
                ry=.168+.036*t
                ripple=.008*sin(11*a+t*2.4)+.004*cos(19*a-t*5)
                rad=gap+f*ripple+extra
                x=mix(.178*sin((a+.46)*.839),cx+rx*d,f)+rad*d
                x=max(-.015,x)
                y=mix(.157*cos((a+.46)*.839),ry*cos(a),f)-.014+rad*cos(a)
                return V((side*x,y,z))
            def skin(p):
                t=sat((1.087-p.z)/drop)
                mixleg=ease(1.086,.862,p.z)
                follower=ease(.12,.88,t)
                if back:
                    return {'pelvis':(1-mixleg),leg:mixleg*(.85-.26*follower),'coat_'+s:mixleg*(.15+.26*follower)}
                return {'pelvis':1-mixleg,leg:mixleg*(1-follower*.67),'skirt_'+s:mixleg*follower*.67}
            rows=[[pos(i/11,j/11) for i in range(12)] for j in range(12)]
            shop.grid(rows,BROCADE,skin,uv=lambda u,t:(.006+.99*u,.014+.962*(1-t)),flip=side<0)
            # Rolled edge, narrow tape, dull gilt brocade and corner studs.
            for u in (0,1):
                shop.sweep([pos(u,j/11,.003) for j in range(12)],.0045,HIDE,skin,5)
            for h,r,slot in [(1,.0053,STRAP),(.969,.0026,BRAID)]:
                shop.sweep([pos(i/14,h,.0035) for i in range(15)],r,slot,skin,5)
            if index>2:
                for u in (.073,.927):
                    v=pos(u,.93,.005);d=(pos(u,.93,.01)-v).normalized()
                    shop.stud(v,d,skin,.0068)
                if index in (3,4,5):
                    for j,scale in enumerate((1,.72)):
                        pts=[pos(.12+.76*k/14,.934-.117*(1-abs(2*k/14-1))*scale,.004) for k in range(15)]
                        shop.sweep(pts,.0024,BRAID if j else GILT,skin,4)
            shop.finish('11_Panel_'+s+str(index),False)
    shop=Tailor()
    # Two central back tails, split and layered over the leg panels
    for side,s in [(-1,'l'),(1,'r')]:
        def back(u,t):
            return V((side*(-.007+.121*u+t*.034),-.214-.085*t+.019*u*u+.008*sin(8*u+t*1.7),1.083-.433*t-.013*t*u))
        def w(p):
            f=ease(1.068,.805,p.z)
            return {'pelvis':1-f,'coat_'+s:f*.72,'thigh_'+s:f*.28}
        shop.grid([[back(i/7,j/10) for i in range(8)] for j in range(11)],BROCADE,w,flip=side>0,uv=lambda u,t:(.5+side*u*.48,1-t))
        for t in (1,.956):
            shop.sweep([back(i/9,t) for i in range(10)],.004 if t==1 else .0024,STRAP if t==1 else GILT,w,5)
        shop.sweep([back(.86,j/10) for j in range(11)],.009,HIDE,w,6)
        for t in (.26,.885):shop.stud(back(.86,t)-Y*.007,-Y,w,.0065)
    def backcloth(p):return {'pelvis':1}
    def pad(a,t):
        return V(((.178+.102*t)*sin(a),-.009-(.149+.071*t)*cos(a)+.012*sin(11*a),1.103-.377*t+.041*t*cos(a)))
    shop.grid([[pad(.84*(i/7-1),j/9) for i in range(15)] for j in range(10)],TWILL,backcloth,flip=True)
    # Narrow raised jacquard on two separate tails. Each stitch takes the cloth weight.
    for side,s in [(-1,'l'),(1,'r')]:
        def stitch(u,t):
            return V((side*(-.007+.121*u+t*.034),-.221-.085*t+.019*u*u+.008*sin(8*u+t*1.7),1.083-.433*t-.013*t*u))
        def stitchskin(p):
            f=ease(1.068,.805,p.z)
            return {'pelvis':1-f,'coat_'+s:f*.72,'thigh_'+s:f*.28}
        for h in (0,.044,.078):
            shop.sweep([stitch(.08+.8*i/18,.932-.133*(1-abs(i/9-1))-h) for i in range(19)],.0026,BRAID,stitchskin,5)
        for t in (.946,.975):
            shop.sweep([stitch(i/16,t) for i in range(17)],.0028,STRAP,stitchskin,5)
    shop.finish('12_SplitBack',False)

def harness():
    b=Tailor()
    def belt(a,z,r=0):return V(((.192+r)*sin(a),-.012+(.177+r)*cos(a),z))
    for j,(h,width,r,slot,slope) in enumerate([(1.102,.141,0,LINER,0),(1.143,.037,.012,HIDE,.019),(1.096,.045,.017,STRAP,-.017),(1.052,.035,.023,HIDE,.014)]):
        def p(a,v):return belt(a,h+width*v+slope*sin(a),r+.0035*cos(pi*v))
        b.grid([[p(TAU*i/44,v) for i in range(44)] for v in (-.5,-.39,0,.39,.5)],slot,trunk,True,False,flip=True)
        for v in (-.44,.44):
            b.sweep([p(i*TAU/44,v) for i in range(45)],.0038 if j==0 else .0024,BRAID if j==2 else STRAP,trunk,5)
        if j:
            for k in range(14):
                a=TAU*(k/14)+.19*j
                b.stud(p(a,0),V((sin(a),cos(a),0)),trunk,.0044)
    for a in (-.84,.47,1.5,2.2,2.78,-2.78,-1.92):
        d=V((sin(a),cos(a),0))
        path=[belt(a,z,r) for z,r in [(1.17,.01),(1.155,.026),(1.11,.03),(1.058,.032),(1.03,.025)]]
        b.sweep(path,.009,HIDE,trunk,7,d,1.93)
        for z in [1.15,1.046]:b.stud(belt(a,z,.04),d,trunk,.0057)
    for a in (-.22,2.98):
        p=belt(a,1.039,.037);d=V((cos(a),-sin(a),0))
        b.ring(p,d*.044,zaxis*.044,.007,GILT,trunk,22)
        b.sweep([p+zaxis*z+V((0,.008*cos(a),0)) for z in (.025,.045,.068)],.011,STRAP,trunk,8,ovality=1.35)
    center=belt(.388,1.094,.035)
    h=V((.933,-.37,-.08))
    for i in [-1,1]:
        b.sweep([center+h*.043*i+zaxis*.027*j for j in (-1,1)],.0057,GILT,trunk)
        b.sweep([center+h*.043*j+zaxis*.027*i for j in (-1,1)],.0057,GILT,trunk)
    b.sweep([center-h*.045,center+Y*.012+h*.006],.0046,GILT,trunk)
    # Crossed leather load straps around the back.
    for side in [-1,1]:
        curve=bez([(side*.169,-.034,1.57),(side*.169,-.169,1.486),(side*.045,-.219,1.32),(-side*.214,-.094,1.115)],25)
        curve=[V((p.x,min(p.y,-.16+.046*(p.x/.185)**2)-.009*side,p.z)) for p in curve]
        b.sweep(curve,.009,HIDE,trunk,8,(0,1,0),2.55)
        for e in [-1,1]:
            b.sweep([p+V((e*.012,-.007,-side*e*.01)) for p in curve],.0023,STRAP,trunk,5)
        for i in (6,10,16,21):b.stud(curve[i]-Y*.009,-Y,trunk,.006)
    # Studded leather keeper where the two back straps cross.
    for height,radius in [(1.34,.026),(1.448,.019)]:
        c=V((0,-.21 if height<1.4 else -.216,height))
        b.ring(c,X*radius,zaxis*radius,.0043,STRAP,trunk,18,6)
        b.stud(c,-Y,trunk,radius*.59,GILT)
    b.finish('13_Obi_Harness')
    b=Tailor()
    for side in [-1,1]:
        p=belt(side*.72,1.082,.041)
        path=bez([p,p+V((side*.043,.034,-.059)),p+V((side*.028,.047,-.146))],7)
        b.sweep(path,.0088,HIDE,'pelvis',8,Y,1.65)
        for k in (2,6):b.stud(path[k]+Y*.008,Y,'pelvis')
        end=path[-1];b.ring(end,X*.017,zaxis*.018,.0043,GILT,'pelvis',12,5)
        for k in range(6):
            d=V((.013*sin(k*1.05),.011*cos(k*1.05),0))
            b.sweep([end-zaxis*.01,end-zaxis*.034+d*.65,end-zaxis*rnd(.068,.079)+d],[.005,.005,.0037],BRAID,'pelvis',4)
    b.finish('14_Fasteners')

def shoulders():
    for sign,s in [(-1,'l'),(1,'r')]:
        arm='upperarm_'+s
        def bind(p):
            # The upper lip hangs on the shoulder, lower lames follow the humerus.
            turn=ease(.159,.368,abs(p.x))
            pivot=.49+.49*turn
            return {arm:pivot,'clavicle_'+s:(1-pivot)*.84,'spine_03':(1-pivot)*.16}
        shop=Tailor()
        for j in range(3):
            start=.174+.074*j
            span=.111
            # Weathered shells with rolled front edges and distinct lower bevels.
            def p(u,t,r=0):
                a=(u-.5)*(3.77-.137*j)
                l=.009*abs(sin(a))**2
                x=start+span*t-.026*abs((u-.5)*2)**5+.004*sin(a)
                radius=.166-.012*j+.013*t-.016*(1-t)**3
                return V((sign*x,-.073+sin(a)*(radius+r-l),1.527+cos(a)*(radius+r)))
            def row(t,r):
                return [p(i/20,t,r) for i in range(21)]+[p(i/20,t,r-.011) for i in reversed(range(21))]
            shop.loft([row(t,r) for t,r in [(0,-.009),(.035,0),(.14,.003),(.72,.002),(.91,.003),(.985,0),(1,-.005)]],STEEL,bind)
            for t,delta,wid,slot in [(1,-.012,.008,HIDE),(.908,.004,.0035,STRAP),(.862,.004,.0019,GILT)]:
                shop.sweep([p(i/21,t,delta) for i in range(22)],wid,slot,bind,5,axis=(1,0,0))
            for u in (.015,.985):
                shop.sweep([p(u,t/8,.003) for t in range(9)],.005,HIDE,bind,6)
            for u in (.074,.25,.5,.75,.926):
                for t in ([.687,.32] if u in (.074,.926) else [.7]):
                    d=(p(u,t,.01)-p(u,t)).normalized()
                    shop.stud(p(u,t,.004),d,bind,.0072 if u in (.074,.926) else .0058)
            for u in (.18,.82):
                for flip in (-1,1):
                    path=[p(u+flip*f*.023,t,r) for f,t,r in [(-1,.13,.002),(-.8,.23,.014),(0,.36,.02),(1,.53,.012),(1,.636,.001)]]
                    shop.sweep(path,.0056,BRAID,bind,6)
        shop.finish('20_Lamellae_'+s)
        # Tapered vambraces, common wrist, articulated glove and the elbow beneath.
        shop=Tailor()
        fore='lowerarm_'+s;hand='hand_'+s
        def sleeve(p):
            if abs(p.x)<.66:return between(arm,fore,ease(.421,.54,abs(p.x)))
            return between(fore,hand,ease(.735,.812,abs(p.x)))
        def point(x,t,r):return V((sign*x,-.073+r*sin(t),1.527+r*cos(t)))
        def cuff(rows,slot,n=16):
            shop.loft([[point(x,TAU*i/n,r) for i in range(n)] for x,r in rows],slot,sleeve)
        cuff([(.38,.068),(.443,.06),(.468,.056),(.491,.052),(.511,.053),(.544,.06),(.577,.059),(.625,.052),(.738,.04),(.804,.029)],SKIN)
        cuff([(.544,.057),(.551,.066),(.588,.072),(.632,.068),(.74,.051),(.791,.041),(.827,.035)],HIDE)
        for segment in range(5):
            angle=segment*TAU/5
            def armrow(x,r):
                return [point(x,angle+.54*i/3,r+(.005 if abs(i)<2 else 0)) for i in range(-3,4)]+[point(x,angle+.54*i/3,r-.008) for i in reversed(range(-3,4))]
            shop.loft([armrow(x,r) for x,r in [(.561,.07),(.583,.076),(.675,.067),(.762,.053)]],STEEL,sleeve)
            for x,r in [(.588,.081),(.736,.062)]:
                shop.stud(point(x,angle,r),V((0,sin(angle),cos(angle))),sleeve,.0052)
        for x,r in [(.557,.071),(.622,.08),(.711,.068),(.765,.059)]:
            cuff([(x-.012,r-.003),(x-.008,r+.002),(x+.01,r),(x+.013,r-.004)],STRAP)
            cuff([(x-.01,r+.002),(x-.006,r+.003)],GILT,14)
        # Dorsal guard anchored to the wrist, underneath the finger knuckles.
        shop.loft([[V((sign*x,-.073+sin(t)*r*.69,1.527+cos(t)*r)) for t in [TAU*k/16 for k in range(16)]] for x,r in [(.755,.039),(.803,.05),(.842,.054),(.868,.046)]],HIDE,sleeve)
        shop.finish('21_Bracers_'+s)

def boots():
    for sign,s in [(-1,'l'),(1,'r')]:
        cx=sign*.089; calf='calf_'+s;foot='foot_'+s;toe='ball_'+s
        def skin(p):
            if p.z>.12:return between(foot,calf,ease(.12,.209,p.z))
            return between(foot,toe,ease(.067,.149,p.y))
        def ring(z,r,n=24):
            return [V((cx+r*sin(i*TAU/n),-.045+.083*z+1.13*r*cos(i*TAU/n),z)) for i in range(n)]
        shop=Tailor()
        shop.loft([ring(z,r) for z,r in [(.073,.063),(.128,.061),(.147,.066),(.166,.057),(.191,.063),(.212,.057),(.278,.069),(.345,.079),(.406,.09),(.424,.083),(.46,.077)]],HIDE,skin,flip=True)
        # Vertical shin splints beneath three chunky belt buckles.
        for i in range(9):
            a=TAU*i/9
            def row(z,r):
                def q(t,delta):return V((cx+(r+delta)*sin(t),-.045+.083*z+1.13*(r+delta)*cos(t),z))
                return [q(a-.302,0),q(a-.143,.006),q(a+.143,.006),q(a+.302,0),q(a+.29,-.008),q(a-.29,-.008)]
            shop.loft([row(z,r) for z,r in [(.175,.061),(.23,.066),(.328,.081),(.416,.092)]],STEEL,skin)
        for j,(z,r) in enumerate([(.162,.068),(.207,.072),(.285,.082),(.367,.095),(.406,.098),(.439,.099)]):
            shop.loft([ring(z+dz,r+dr) for dz,dr in [(-.016,-.004),(-.013,.001),(.011,.002),(.015,-.002)]],STRAP if j%2 else HIDE,skin,flip=True)
            if j in [1,2,3,4]:
                c=V((cx+sign*.03,-.045+.083*z+1.09*r,z))
                h=V((.022,-sign*.007,0));v=zaxis*.017
                for k in (-1,1):
                    shop.sweep([c+h*k-v,c+h*k+v],.0034,GILT,skin,5)
                    shop.sweep([c+v*k-h,c+v*k+h],.0034,GILT,skin,5)
                shop.stud(c,Y,skin,.0055)
                for a in (-1,1):shop.stud(V((cx+sin(a)*r,-.045+.083*z+cos(a)*1.14*r,z)),V((sin(a),cos(a),0)),skin,.0056)
        # Leather shoe with widened toe box, real heel roll and a welt. Keep sole at z=0.
        shape=[(-.103,.028,.084),(-.088,.05,.109),(-.068,.055,.15),(-.042,.058,.175),(-.003,.059,.156),(.033,.06,.127),(.071,.065,.099),(.107,.069,.082),(.137,.069,.07),(.164,.064,.066),(.192,.059,.061),(.209,.047,.056),(.217,.024,.046)]
        def shoe(y,r,h,t,scale=1):
            x=cx+sign*(.006*sin(17*y))+r*scale*sin(t)
            return V((x,y,.022+(h-.022)*(.5+.5*cos(t))**.76))
        shop.loft([[shoe(y,r,h,TAU*i/16) for i in range(16)] for y,r,h in shape],HIDE,skin)
        for z,slot in [(0,LINER),(.016,STRAP)]:
            shop.loft([[V((cx+sign*.006*sin(y*17)+r*scale*k,y,z+dz+.009*ease(.176,.22,y))) for k,scale,dz in [(-1,1,0),(-1,1.04,.004),(-1,1.03,.014),(-1,.93,.019),(1,.93,.019),(1,1.03,.014),(1,1.04,.004),(1,1,0)]] for y,r,h in shape],slot,skin)
        for a,b in [(0,6),(6,9),(9,13)]:
            strip=[]
            for y,r,h in shape[a:b+1]:
                strip.append([shoe(y,r,h,1.61*i/8,1.026)+zaxis*.006 for i in range(-8,9)]+[shoe(y,r,h,1.6*i/8,.97)-zaxis*.004 for i in reversed(range(-8,9))])
            shop.loft(strip,STEEL if a==9 else HIDE,skin)
            y,r,h=shape[a]
            shop.sweep([shoe(y,r,h,1.59*i/8,1.018)+zaxis*.007 for i in range(-8,9)],.0032,STRAP,skin,5)
        for j in [4,5,6]:
            y,r,h=shape[j]
            shop.sweep([shoe(y,r,h,1.73*i/8,1.046)+zaxis*.009 for i in range(-8,9)],.0056,STRAP,skin,5,axis=(0,1,0),ovality=1.37)
        shop.finish('22_Gaiters_'+s)

def fur():
    # The collar rolls over both clavicles and gathers behind the neck. A dark underpelt
    # encloses the shoulder while short, irregular locks and split guard hairs catch light.
    def field(a,t):
        chest=cos(a)
        rx=.09+.195*t
        ry=.095+.146*t
        x=rx*sin(a)
        y=ry*chest-.013
        z=1.614+.062*sin(pi*t)-.124*max(0,t)**1.47-.068*chest-.146*max(chest,0)**5*(.35+.65*t)
        return V((x,y,z))
    base=Tailor()
    for side in (-1,1):
        def section(a):
            return [field(a,t)+zaxis*dz for t,dz in [(0,-.027),(.045,.003),(.23,.009),(.48,.003),(.72,.004),(.966,0),(1,-.017),(.86,-.066),(.55,-.109),(.12,-.118)]]
        base.loft([section(side*(.407+(pi-.376)*i/44)) for i in range(45)],HIDE,mantle_skin)
    base.bands([(1.352,.113,.118,0,-.025),(1.451,.217,.149,0,-.036),(1.511,.246,.166,0,-.065),(1.576,.204,.154,0,-.055),(1.595,.099,.093,0,-.021)],HIDE,mantle_skin,32)
    base.finish('30_Pelt')
    fur=Tailor()
    for side in (-1,1):
        for j in range(6):
            length=60+9*j
            for i in range(length):
                t0=.022+.142*j+rnd(-.038,.057)
                a=side*(.405+(pi-.356)*(i+rnd(-.5,.55))/length)
                root=field(a,t0)
                lateral=V((cos(a),-sin(a),0))
                normal=V((sin(a),cos(a),0))
                width=rnd(.031,.066)*(1+.15*j/5)
                span=rnd(.224,.54)
                outward=rnd(.003,.026)
                lean=rnd(-.068,.065)+.019*sin(a*6)
                ruffle=rnd(-.013,.018)
                roll=rnd(-.97,.97)
                blade=rng.randrange(8)
                rows=[]
                for k in range(5):
                    t=k/4
                    v=t0+t*span
                    p=field(a,min(v,1))+normal*(max(0,v-1)*.102)
                    p+=lateral*lean*t+zaxis*(.005+(outward+.006)*sin(t*2.73)+t*ruffle-max(v-1,0)*.291)
                    p+=normal*(outward*t+.02*max(0,t0-.45))
                    tangent=(lateral+zaxis*(roll*(.25+t*.67))).normalized()
                    across=[]
                    for f in [-.5,0,.5]:
                        q=p+tangent*(width*f*(.82+.42*t))+normal*.008*(1-abs(f)*2)+zaxis*.006*(1-abs(f)*2)
                        across.append(q)
                    rows.append(across)
                fur.grid(rows,FUR,mantle_skin,uv=lambda u,v:((blade+.006+.988*u)/8,.002+.99*v),flip=False)
    fur.finish('31_Mantle',False)
    clasp=Tailor()
    # Front cords bridge the two collar tabs. Side knots and horn are individually bound.
    for sign in [-1,1]:
        center=V((.113*sign,.202,1.41))
        clasp.ring(center,.024*X,.027*zaxis,.006,STRAP,mantle_skin,14)
        clasp.stud(center,Y,mantle_skin,.011,GILT)
        for j in range(2):
            pts=bez([center+zaxis*.007,center+V((.016*sign,.025,-.062)),center+V((rnd(-.022,.022),.004,-.106-j*.032))],7)
            clasp.sweep(pts,.0056,BRAID,mantle_skin,6)
            clasp.sweep([pts[-1]+zaxis*z for z in [.009,0,-.031]],[.009,.008,.013],STRAP,mantle_skin)
    for k in range(3):
        pts=[V((.118*(2*t-1),.205+.006*cos(t*67+k*TAU/3),1.413-.036*sin(pi*t)+.006*sin(t*67+k*TAU/3))) for t in [i/32 for i in range(33)]]
        clasp.sweep(pts,.00475,BRAID,trunk,5)
    horn=bez([(-.121,.22,1.402),(-.113,.246,1.348),(-.153,.239,1.311),(-.198,.2,1.321)],10)
    clasp.sweep(horn,lambda t:.016*(1-t*t)+.0009,IVORY,mantle_skin,10)
    clasp.finish('32_FurClasps')
def build():
    garment_rig()
    robe();trousers();skirt();harness();shoulders();boots();fur()

