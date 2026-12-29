"""PLA Army Z-10, side intakes and aft-facing exhausts, with the early fairings.

14.15 m length, 13 m rotor, 3.85 m height, preliminary figures.
https://mags.shephardmedia.com/legacy-handbooks/MA2022.pdf#page=77
Chin mount, four stations, 8 stores and a pair of 19-place pods.
https://indsr.org.tw/uploads/indsr/files/202206/662ad7f5-96a4-453f-98a2-10d534e6d2cb.pdf#page=32
Photographic proportions and finish, including LH96101 side and a front view.
https://www.19fortyfive.com/2022/05/chinas-z-10-fierce-thunderbolt-crossed-into-taiwans-adiz/
https://en.thairath.co.th/news/auto/2911224
https://www.sohu.com/a/796519174_121462986
The length here runs from the level muzzle to the fin. Offsets, blade chords,
tail disc, stations and section shapes are visual estimates. No image is a texture.
"""
from math import sqrt

from armour import SIDES, Vector, breach, circle, debris, rotation
from apache import airman, foil, seam, shell
from apacherig import wheel
from blackhawk import panel
from cnhub import airframe, centre, rotors

MAIN = Vector((0,3.57,0))
TAIL = Vector((.495,3.07,7.65))
END = TAIL.z+.182  # Aft edge of the fixed tail gearbox, flush with the fin.
TIP = Vector((0,.446,END-14.15))
SHIFT = Vector((0,0,-(END+TIP.z)/2))
RADIUS, TAIL_RADIUS = 6.50, 1.12


def keel(m):
    p,d = m.body,m.parts["Detail"]
    # The chine at the wing root continues unbroken to the nose. A narrow
    # keel and a heavier, faceted shoulder distinguish it from a round boom.
    section = ((1,.64),(.79,.23),(.57,.035),(.4,0),(-.4,0),(-.57,.035),
               (-.79,.23),(-1,.64),(-.99,.72),(-.69,1),(.69,1),(.99,.72))
    ribs = []
    for z,w,lo,hi in ((-4.67,.219,1.067,1.69),(-4.34,.376,1.008,1.773),
            (-3.82,.543,.956,1.852),(-3.18,.635,.883,1.866),(-2.45,.725,.812,1.856),
            (-1.71,.793,.737,1.878),(-.87,.896,.654,1.95),(.43,.914,.624,2.058),
            (1.31,.788,.695,2.13),(2.24,.594,.814,2.082),(3.39,.439,.983,1.988),
            (4.77,.309,1.152,1.879),(5.72,.229,1.255,1.837),(6.69,.153,1.304,1.849)):
        ribs.append([Vector((a*w,lo+b*(hi-lo),z)) for a,b in section])
    p.sweep(ribs,"hull",side={(j,i):"armor" for j in range(len(ribs)-1) for i in (1,2,3,4,5)})
    for i in (1,4,7,9,11,12):
        seam(d,ribs[i],.005)
    for s in SIDES:
        for i in (2,4,6,8):
            a,b = ribs[i:i+2]
            def at(u,v):
                q = a[0].lerp(b[0],u).lerp(a[1].lerp(b[1],u),v)
                return Vector(((q.x+.005)*s,q.y,q.z))
            rim = [at(u,v) for u,v in ((.11,.08),(.86,.08),(.93,.21),(.93,.91),(.08,.91),(.08,.18))]
            seam(d,rim,.003)
            for j in range(6):
                d.stud(at(.126+j*.142,.091),(s,0,0),.006,"alloy")
            if i in (2,5,8):
                d.bar(at(.51,.211),at(.67,.211),.025,.018,"steel")
        d.rounded((s*.702,1.226,-2.683),(.096,.099,.175),"trim",.036)
        p.bulb((s*.565,1.029,-3.072),(.165,.124,.28),"panel",18,7)
        d.rounded((s*.607,1.125,-3.551),(.099,.134,.147),"alloy",.016,rotation(z=-10*s))
        for y,z,x in ((1.398,-2.402,.735),(1.297,-3.248,.638),(1.492,-1.228,.855)):
            d.block((s*x,y,z),(.009,.051,.026),"amber")
        for j in range(5):
            d.stud((s*.559,1.353,-3.87+.076*j),(s,0,0),.008,"steel")
    # Transmission shoulder closes behind the rear cockpit.
    rings = shell(p,[(-.715,0,.409,1.79,3.047),(-.398,0,.592,1.718,3.129),
                    (.16,0,.615,1.794,3.054),(.93,0,.545,1.854,2.821),
                    (1.986,0,.491,1.864,2.473),(3.15,0,.363,1.796,2.072),
                    (4.704,0,.176,1.718,1.884)],"panel",.52)
    for i in (1,3,5):
        seam(d,rings[i])
    # The shroud is much narrower head-on than in LH96101's side view.
    collar = [[Vector((x*rx,y,.085+z*rz)) for x,z in circle(36)] for y,rx,rz in
              ((2.788,.401,.779),(2.862,.419,.797),(3.238,.446,.826),
               (3.253,.458,.837),(3.305,.454,.834))]
    first = len(p.faces)
    p.sweep(collar,"armor",top="seal")
    p.smooth.extend(range(first+1,len(p.faces)-1))
    d.tube(collar[-1]+collar[-1][:1],.012,"alloy",6)
    for s in SIDES:
        for i in range(7):
            x = .442+i*.0013
            d.bar((s*x,3.068+i*.018,.156),(s*(x-.012),3.068+i*.018,.291),.014,.011,"night")
        d.pipe((s*.489,2.824,-.616),(s*.538,2.829,-.613),.042,"trim",cap="lamp")
    p.rounded((0,.659,.337),(.74,.106,.884),"armor",.045)
    d.block((0,.593,.541),(.317,.041,.294),"trim",.012)
    d.pipe((0,.577,.541),(0,.559,.541),.099,"alloy",cap="night",n=20)


def cockpit(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    # Join the sloping roof of each station directly to the next windscreen.
    # Width, height, station along the keel. Seat positions stay independent.
    crest = (.356,2.56,-2.30)
    for role,base,header,eave,seat in (
            ("Gunner",(.386,1.87,-3.87),(.338,2.39,-3.20),crest,(0,1.477,-2.56)),
            ("Pilot",crest,(.338,2.96,-1.60),(.352,3.06,-.70),(0,2.037,-1.278))):
        foot,floor,front = base
        width,top,high = header
        edge,crown,back = eave
        run,rise = high-front,top-floor
        wind = [(-foot,floor,front),base,header,(-width,top,high)]
        panel(g,wind,(0,run,-rise),"glass",.011)
        seam(p,wind,.034)
        panel(p,[(-width,top,high),header,eave,(-edge,crown,back)],
              (0,back-high,top-crown),"armor",.043)
        def wiper(x,t):
            return (x,floor+t*rise+.016,front+t*run-.021)
        d.tube([wiper(.246,0),wiper(.164,.1),wiper(-.123,.36)],.009,"seal")
        d.pipe(wiper(-.262,.125),wiper(.025,.612),.011,"trim")
        if role=="Gunner":
            panel(p,[(-.488,floor-.392,front),(.488,floor-.392,front),
                     base,(-foot,floor,front)],(0,0,-1),"panel")
        for s in SIDES:
            def at(x,y,z):
                return Vector((s*x,y,z))
            sill,a,b = at(*base),at(*header),at(*eave)
            if role=="Gunner":
                corner,lip = at(.454,2.101,-3.49),at(.539,1.748,-3.316)
                lower,rear = at(.548,1.743,-3.113),at(.524,2.046,-2.156)
                keel = [at(.576,1.714,rear.z),at(.491,1.678,front)]
            else:
                corner,lip = at(.423,2.773,-1.888),at(.514,2.298,-1.781)
                lower,rear = at(.528,2.289,-1.608),at(.508,2.532,-.824)
                keel = [at(.574,1.759,back),at(.576,1.714,-2.156),at(.524,2.046,-2.156)]
            panel(p,[sill,a,corner],(s,0,0),"panel",.034)
            panel(p,[sill,corner,lip,lower,rear,*keel],(s,0,0),"hull",.037)
            rim = [lip,corner,a,b,rear,lower]
            mid = sum(rim,Vector((0,0,0)))/len(rim)
            pane = [v.lerp(mid,.13) for v in rim]
            frame,glass = p,g
            if s<0:
                frame = m.joint("Door"+role,a)
                glass = m.joint(role+"_Glass",a)
                m.joint("Door"+role+"End",b)
                for t in (.16,.81):
                    frame.pipe(a.lerp(b,t-.053),a.lerp(b,t+.056),.039,"alloy")
                handle = lower.lerp(rear,.59)
                frame.handle(handle+Vector((-.02,.027,0)),.124,.028,.008,"steel",rotation(y=90,z=90))
            for i,v in enumerate(rim):
                panel(frame,[rim[i-1],v,pane[i],pane[i-1]],(s,.19,0),"armor")
            panel(glass,pane,(s,.19,0),"glass",.009)
            seam(frame,pane,.013)
            p.pipe(sill,a,.034,"panel")
            p.pipe(b,rear,.034,"hull")
            if role=="Pilot":
                panel(p,[b,rear,(s*.574,1.759,back),(s*.59,1.815,-.435),
                         (s*.556,2.978,-.435)],(s,.06,0),"panel",.041)
            for j in range(6):
                d.stud(lower.lerp(rear,.08+j*.156),(s,0,0),.007,"alloy")
        d.pipe((-.289,top+.009,high+.092),(-.289,top+.101,high+.137),.011,"alloy")
        airman(m,role,seat)
    # One probe at the starboard roof post, opposite the opening hatches.
    pivot = Vector(crest)
    tip = pivot+Vector((1.24,-.055,0))
    d.lathe(pivot,tip,[(0,.068),(.27,.039),(.34,.044),(.4,.027),(.88,.023),
            (.89,.032),(.96,.032),(1,.019)],"trim",10)
    d.pipe(tip+Vector((0,-.132,0)),tip+Vector((0,.149,0)),.023,"steel",tip=.009)
    d.pipe(tip+Vector((0,0,-.07)),tip+Vector((0,0,.07)),.017,"alloy")
    # Flat nose deck narrows ahead of the forward glazing.
    panel(p,[(-.386,1.87,-3.87),(.386,1.87,-3.87),(.243,1.691,-4.666),
             (-.243,1.691,-4.666)],(0,1,-.14),"hull")
    d.rounded((0,1.808,-4.073),(.211,.112,.118),"alloy",.016)
    for u in (-.044,0,.044):
        d.pipe((u,1.839,-4.073),(u,1.919,-4.073),.009,"steel")


def engine(m,s):
    p,d = m.body,m.parts["Detail"]
    # The inlet faces sideways through a curved guard. The tailpipe bevel
    # turns outwards, exposing the soot-black inner lip.
    rows = shell(p,[(-.453,s*.687,.059,2.197,2.344),(-.281,s*.725,.233,2.047,2.539),
             (.148,s*.785,.345,1.92,2.683),(.565,s*.819,.398,1.868,2.755),
             (1.337,s*.825,.395,1.85,2.708),(1.913,s*.81,.348,1.867,2.533),
             (2.267,s*.784,.32,1.881,2.421),(2.494,s*.806,.272,1.914,2.362)],"hull",.81)
    for i in (2,3,5,6):
        seam(d,rows[i],.006)
    def intake(u,v,depth):
        return Vector((s*(1.207+depth+.031*u),2.309+.246*v,.386+.218*u))
    rim = [intake(u,v,.041) for u,v in circle(32)]
    panel(p,rim,(s,0,-.142),"night",.145)
    seam(p,rim,.026)
    seam(d,[intake(u,v,.049) for u,v in circle(32)],.009)
    for j in range(-6,7):
        u = j/7
        v = sqrt(1-u*u)
        d.tube([intake(u,v,.046),intake(u,0,.046+.049*v),intake(u,-v,.046)],.005,"alloy",5)
        d.tube([intake(v,u,.046),intake(0,u,.046+.049*v),intake(-v,u,.046)],.004,"steel",5)
    for t in SIDES:
        d.pipe((s*1.204,2.162+t*.074,1.116),(s*1.229,2.162+t*.074,1.116),
               .059,"trim",cap="night",n=12)
    a,b = Vector((s*.811,2.14,2.294)),Vector((s*1.057,2.116,2.739))
    p.lathe(a,b,[(0,.196),(.37,.246),(.82,.248),(.86,.259),(1,.254),
                 (1,.228),(.923,.221),(.57,.211)],"alloy",28,top="soot")
    d.pipe(a.lerp(b,.611),a.lerp(b,.618),.222,"soot",n=24)
    d.rounded((s*1.095,2.178,2.034),(.021,.242,.155),"alloy",.009,rotation(y=s*5))
    for j in range(6):
        d.stud((s*1.203,2.321,.74+j*.094),(s,0,0),.008,"alloy")
    m.drains.append((a.x,a.y,a.z+SHIFT.z,.285))


def tail(m):
    p,d = m.body,m.parts["Detail"]
    # Swept dorsal pylon and the separate deep ventral fin at the tail fork.
    p.hull([(1.45,.391,1.189,.114,0,6.118),(1.828,.312,1.041,.097,0,6.457),
            (2.321,.213,.934,.072,0,6.949),(3.066,.139,.734,.047,0,END-.367),
            (3.245,.118,.463,.043,0,END-.261)],"hull")
    p.hull([(.856,.092,.962,.028,0,5.843),(1.404,.271,1.177,.079,0,6.072)],"armor")
    p.rounded((0,3.076,7.554),(.308,.242,.438),"armor",.064)
    m.joint("TailLight",(0,3.264,7.593))
    d.pipe((0,3.216,7.593),(0,3.283,7.593),.026,"red",cap="lamp")
    q = m.joint("Stabilator",(0,1.464,6.334))
    for s in SIDES:
        foil(q,[(.043,1.477,5.735,6.618,.132),(.369,1.476,5.812,6.65,.119),
                (1.282,1.468,6.153,6.652,.058),(1.339,1.47,6.204,6.629,.035)],s,"hull")
        d.pipe((s*.132,1.389,6.51),(s*.141,1.305,6.583),.019,"alloy",cap="red")
        for j in range(9):
            v = Vector((s*(.301-.014*j),1.573,4.834+.109*j))
            d.stud(v,(s,0,0),.006,"steel")
    for z,y,h in ((3.659,1.064,-.39),(4.913,1.847,.357)):
        fin = [(0,.03,.218,.009,0,0),(h,.021,.121,.007,0,.048)]
        p.hull(fin if h>0 else fin[::-1],"armor",origin=(0,y,z))
    d.pipe((0,1.911,3.025),(0,2.057,3.041),.023,"alloy",cap="trim")
    d.rounded((0,1.861,4.192),(.079,.092,.211),"trim",.021)


def undercarriage(m):
    p,d = m.body,m.parts["Detail"]
    for s,tag in zip(SIDES,("Wheel00","Wheel10")):
        x,z = s*1.236,-1.72
        wheel(m,tag,Vector((x,.283,z)),.283,.213,s)
        hub = Vector((s*1.098,.283,z))
        leg = Vector((s*.696,1.362,-2.159))
        p.lathe(hub,leg,[(0,.066),(.27,.065),(.31,.046),(.6,.046),
                (.62,.077),(.72,.081),(.96,.062),(1,.068)],"trim",14)
        d.pipe(hub.lerp(leg,.314),hub.lerp(leg,.587),.048,"steel",n=14)
        p.pipe(hub,(x,.283,z),.063,"alloy")
        for a in (-2.48,-1.194):
            mount = Vector((s*.496,1.039,a))
            p.pipe(hub,mount,.034,"alloy")
            d.pipe(hub.lerp(mount,.17),leg.lerp(hub,.547),.014,"steel")
        d.tube([(s*.722,1.334,-2.105),(s*.957,.84,-1.846),
                (s*1.131,.344,-1.663),hub],.012,"seal")
    wheel(m,"TailWheel",Vector((0,.157,5.637)),.157,.12,1)
    p.lathe((0,1.095,5.424),(0,.161,5.634),[(0,.071),(.48,.06),(.49,.036),
            (.76,.036),(.77,.061),(1,.043)],"alloy")
    for s in SIDES:
        d.pipe((s*.057,1.125,5.986),(s*.041,.494,5.559),.026,"steel")
        d.pipe((s*.041,.494,5.559),(s*.071,.157,5.636),.021,"trim")


def sights(m):
    p,d = m.body,m.parts["Detail"]
    p.bar((0,1.58,-4.571),(0,1.58,-4.934),.182,.395,"panel",.03)
    p.lathe((0,1.533,-4.903),(0,1.862,-4.903),[(0,.256),(.38,.259),(.73,.197),
            (.787,.136),(.93,.134),(1,.09)],"armor",24,top="trim")
    eye = Vector((0,1.36,-4.904))
    g = m.joint("Gimbal",eye)
    for s in SIDES:
        p.rounded((s*.212,1.446,-4.902),(.055,.318,.183),"trim",.026)
        d.pipe((s*.23,1.374,-4.9),(s*.249,1.374,-4.9),.054,"alloy",cap="seal",n=14)
    g.bulb(eye,(.205,.222,.206),"trim",28,15)
    for x,y,r,tile in ((-.06,.039,.083,"glass"),(.084,.034,.044,"optic"),(-.057,-.073,.033,"amber")):
        a = eye+Vector((x,y,-.14))
        g.pipe(a,a+Vector((0,0,-.064)),r+.011,"seal",cap="alloy",n=18)
        g.pipe(a+Vector((0,0,-.061)),a+Vector((0,0,-.069)),r,"trim",cap=tile,n=20)
    # Keep the gun clear of the lower airframe's sand wash. Only the
    # exposed muzzle sleeve has a warm oxide tint, with soot on the lip.
    m.paint.update(gunmetal="2d3236",tempered="51423b")
    ring = Vector((0,.926,-4.241))
    cradle = Vector((0,TIP.y,-4.336))
    t = m.joint("Turret",ring)
    detail = m.joint("Turret_Detail",ring)
    c = m.joint("Cradle",cradle)
    tube = m.joint("Emitter",TIP)
    p.pipe((0,.923,ring.z),(0,1.115,ring.z),.226,"gunmetal",n=24)
    t.pipe((0,.794,ring.z),(0,.94,ring.z),.204,"carbon",cap="alloy",n=24)
    for s in SIDES:
        t.hull([(.332,.094,.244,.039,s*.18,-4.386),(.491,.122,.413,.047,s*.186,-4.332),
                (.812,.114,.453,.045,s*.156,-4.229)],"gunmetal")
        detail.pipe((s*.193,TIP.y,cradle.z),(s*.26,TIP.y,cradle.z),.074,"alloy",cap="steel",n=16)
        for a,b in circle(6):
            detail.stud((s*.26,TIP.y+.056*a,cradle.z+.056*b),(s,0,0),.009,"carbon")
        detail.tube([(s*.13,.806,-4.11),(s*.207,.676,-4.07),(s*.19,.408,-4.089),
                     (s*.121,.37,-4.139)],.022,"seal")
    c.hull([(.336,.162,.864,.035,0,-4.604),(.413,.234,1.124,.039,0,-4.729),
            (.534,.231,1.061,.038,0,-4.692),(.604,.164,.577,.023,0,-4.45)],"gunmetal")
    tube.lathe((0,TIP.y,-5.149),TIP,[(0,.057),(.18,.054),(.24,.029),(.88,.02),
               (.897,.026),(1,.026),(1,.012),(.942,.012)],"gunmetal",16,top="night",
               side={(i,j):tile for i,tile in ((4,"tempered"),(5,"soot"),(6,"night")) for j in range(16)})


def pod(m,side,x):
    p,d = m.body,m.parts["Detail"]
    y,z = 1.109,-.996
    m.joint("AuxEmitter"+("" if side=="L" else "R"),(x,y,z))
    p.lathe((x,y,z),(x,y,.747),[(0,.214),(.079,.238),(.117,.237),(.873,.237),
            (.924,.231),(1,.209)],"armor",32,top="alloy")
    for a in (-.852,-.639,.366,.594):
        p.ring((x,y,a),.236,.009,"steel",rotation(x=90),28)
    i = 0
    for row,count in enumerate((3,4,5,4,3)):
        for col in range(count):
            u = x+.082*(col-(count-1)/2)
            v = y+.082*(row-2)*sqrt(3)/2
            p.pipe((u,v,z+.003),(u,v,z-.015),.039,"steel",cap="night",n=12)
            d.pipe((u,v,.741),(u,v,.759),.038,"steel",cap="soot",n=10)
            tag = f"Rocket{side}{i:02}"
            point = Vector((u,v,z-.059))
            if tag=="RocketL00":
                cap = m.joint(tag,point)
                cap.lathe((u,v,z-.013),point,[(0,.031),(.62,.027),(1,.014)],"alloy",12,top="steel")
            else:
                m.copies.append((tag,"RocketL00",point,0))
            i += 1
    assert i==19


def wing(m,s,side):
    p,d = m.body,m.parts["Detail"]
    foil(p,[(.554,1.653,-1.065,.749,.354),(1.027,1.648,-.876,.716,.218),
            (1.668,1.624,-.617,.622,.138),(2.452,1.582,-.365,.495,.096),
            (2.54,1.578,-.323,.463,.063)],s,"panel")
    d.rounded((s*2.527,1.579,.054),(.061,.072,.757),"alloy",.028)
    d.pipe((s*2.51,1.581,-.236),(s*2.573,1.581,-.236),.033,"trim",cap="nav" if s>0 else "red")
    for u in (1.573,2.314):
        p.hull([(1.361,.139,.547,.036,u*s,.042),(1.478,.118,.684,.031,u*s,.053),
                (1.612,.173,.754,.043,u*s,.032)],"armor")
        d.rounded((u*s,1.35,.027),(.191,.052,.533),"alloy",.012)
        for z in (-.183,.212):
            d.pipe((s*u-.094,1.383,z),(s*u+.094,1.383,z),.021,"steel",cap="alloy")
    pod(m,side,s*1.573)
    x = s*2.314
    m.joint("Missile"+side+"Cradle",(x,1.366,.026))
    m.joint("Missile"+side,(x,1.058,-.918))
    p.rounded((x,1.102,.026),(.104,.496,.702),"trim",.027)
    for j in range(4):
        y = 1.202-.299*(j//2)
        u = x+s*(.166 if j%2 else -.166)
        for z in (-.261,.295):
            p.bar((x,y+.118,z),(u,y+.118,z),.047,.094,"alloy",.007)
        p.rounded((u,y+.114,.019),(.104,.047,1.163),"trim",.012)
        d.tube([(x,y+.121,.162),(u,y+.147,.244),(u,y+.113,.269)],.009,"seal")
        tag = f"Store{2*j+int(s>0)}"
        tip = Vector((u,y,-.918))
        if tag!="Store0":
            m.copies.append((tag,"Store0",tip,0))
            continue
        q = m.joint(tag,tip)
        q.lathe(tip,tip+Vector((0,0,1.837)),[(0,.023),(.014,.059),(.038,.078),
                (.069,.086),(.809,.086),(.914,.081),(1,.079)],"store",20,top="soot")
        q.lathe(tip,tip+Vector((0,0,.065)),[(0,.024),(.34,.054),(1,.077)],"optic",16)
        for a in (.153,.684,1.511):
            q.pipe(tip+Vector((0,0,a)),tip+Vector((0,0,a+.019)),.088,"alloy",n=20)
        for a in (45,135,225,315):
            turn = rotation(z=a)
            for z,length in ((.51,.212),(1.643,.158)):
                q.sweep([[tip+turn@Vector((t,b,z+c*length)) for b,c in
                          ((.073,0),(.161,.65),(.159,1),(.076,1))] for t in (.005,-.005)],"trim")


def z10():
    m = airframe("Z10","343836","40433f","494d49",(.404,1.87,2.96,1))
    keel(m)
    cockpit(m)
    for s,side in zip(SIDES,"LR"):
        engine(m,s)
        wing(m,s,side)
    undercarriage(m)
    tail(m)
    sights(m)
    rotors(m,MAIN,TAIL,RADIUS,.413,5,.564,.345,TAIL_RADIUS,.185,4)
    centre(m,SHIFT)
    assert TAIL.z>RADIUS+TAIL_RADIUS
    assert abs(max(v.z for v in m.body.verts)-m.parts["Emitter"].pivot.z-14.15)<.002
    m.hit("Hull",Vector((0,1.49,-.421))+SHIFT,(1.48,1.676,7.45))
    m.hit("Engine",Vector((0,2.298,1.086))+SHIFT,(2.414,.934,3.109))
    m.hit("Turret",Vector((0,.636,-4.33))+SHIFT,(.468,.654,.837))
    breach(m,Vector((.982,2.503,1.112))+SHIFT,.257)
    debris(m,1.621,4.302)
    return m


def master():
    z10().build(dust=.205,service=.74,
        wear=[((s*.887,-SHIFT.z+.508,1.553),(2.136,2.641,9.09)) for s in SIDES],
        exhaust=((0,-(2.548+SHIFT.z),2.183),(.47,1.734,2.19)))
