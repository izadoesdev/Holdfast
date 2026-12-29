"""AH-64E moving parts. See apache.py for the Army drawings and photographs.

Tail rotor offset and hub stations use the earlier Apache as a proxy
(55 degrees, 30.6 and 36.5 inches to port, section 2).
https://www.sciencedirect.com/science/article/abs/pii/S0022460X09003824
Blade curvature, cross-sections, exposed linkages and fittings are visual
approximations. Rest droop follows the parked side photograph in apache.py.
"""
from math import cos, hypot, radians, sin, sqrt

from armour import SIDES, Vector, circle, rotation
import mq9

INCH = .0254
SHIFT = Vector((0,0,-2.45))
NOSE = -4.975
RADIUS = 294*INCH
TAIL_RADIUS = 55*INCH
MAIN = Vector((0,142*INCH,0))
TAIL = Vector((-(30.6+36.5)*INCH/2,140*INCH,703*INCH-RADIUS-TAIL_RADIUS))
RING = Vector((0,.804,-2.171))
CRADLE = Vector((0,.457,-2.311))
TIP = Vector((0,CRADLE.y,-3.761))
FLAP = .674

SECTION = ((-.5,0),(-.475,-.53),(-.411,-.83),(-.299,-.94),(-.109,-.806),
           (.219,-.388),(.5,-.041),(.5,.047),(.154,.671),(-.128,.955),
           (-.324,1),(-.44,.743),(-.482,.442))


def blade(m,i,a):
    """Cuff and swept composite spar move together about the horizontal flap pin."""
    v = rotation(y=a)

    def at(r,y=0,q=0):
        return MAIN+v@Vector((r,y,q))

    hub = m.parts["Rotor"]
    detail = m.parts["Rotor_Detail"]
    b = m.joint("Blade"+str(i),at(FLAP))
    hub.lathe(at(.116),at(FLAP),[(0,.112),(.27,.151),(.58,.124),(.62,.093),
              (.76,.094),(.79,.131),(1,.122)],"trim",16,top="alloy")
    for s in SIDES:
        hub.bar(at(.168,s*.078),at(.661,s*.079),.193,.045,"armor",.012)
        detail.pipe(at(.552,-.119,s*.074),at(.552,.126,s*.074),.021,"steel",cap="alloy")
        detail.pipe(at(.271,-.014,s*.084),at(.644,.002,s*.122),.016,"steel")
    hub.pipe(at(FLAP,0,-.145),at(FLAP,0,.145),.061,"alloy",cap="steel",n=16)
    detail.bar(at(.472,.012),at(.391,.016,-.214),.046,.041,"trim")
    detail.tube([at(.391,.016,-.214),at(.38,-.155,-.222),at(.294,-.319,-.153)],.018,"steel",8)
    detail.pipe(at(.194,-.014,.168),at(.425,-.314,.076),.028,"alloy")
    detail.bar(at(.425,-.314,.076),at(.172,-.361,.093),.04,.052,"trim")
    detail.tube([at(.121,.134),at(.254,.174,.048),at(.49,.154,.08),
                 at(.641,.14,.099),at(.749,.071,.079)],.009,"seal",6)
    b.lathe(at(.65),at(1.121),[(0,.076),(.24,.086),(.36,.113),(.46,.115),(.5,.096),
            (.8,.071),(1,.055)],"carbon",16)
    for r in (.727,.83,.937):
        b.pipe(at(r),at(r+.037),.117 if r==.83 else .098,"alloy",n=16)
    layers = []
    for distance,chord,sweep,half,pitch in (
            (.875,.162,0,.071,9),(.994,.283,.017,.059,9),(1.22,.449,.033,.043,8),
            (1.51,.536,.057,.034,7),(2.42,.538,.057,.032,6),(3.76,.538,.057,.031,4),
            (4.91,.538,.057,.03,2),(5.88,.538,.057,.029,1),(6.78,.538,.057,.029,0),
            (7.108,.529,.112,.027,-1),(7.347,.485,.219,.024,-2),
            (RADIUS-.042,.412,.284,.021,-2),(RADIUS,.352,.313,.016,-2)):
        t = (distance-FLAP)/(RADIUS-FLAP)
        bend = -.53*t*(.46+.54*t)
        c,h = cos(radians(pitch)),sin(radians(pitch))
        rim = []
        for u,vh in SECTION:
            q = sweep+c*u*chord+h*vh*half
            y = bend-h*u*chord+c*vh*half
            rim.append(at(sqrt(distance**2-q**2),y,q))
        layers.append(rim)
    first = len(b.faces)
    b.sweep(layers,"carbon","trim",side={(j,k):"alloy" if j<10 else "trim"
            for j in range(2,len(layers)-1) for k in (0,len(SECTION)-1)})
    b.smooth.extend(range(first+1,len(b.faces)-1))
    assert abs(max(hypot(pt.x,pt.z) for pt in b.verts)-RADIUS)<.001
    if not i:
        m.joint("BladeRest",at(RADIUS,bend))


def rotors(m):
    p = m.body
    hub = m.joint("Rotor",MAIN)
    detail = m.joint("Rotor_Detail",MAIN)

    def mast(y):
        return (0,MAIN.y+y,0)

    p.lathe(mast(-.715),mast(-.079),[(0,.276),(.23,.213),(.26,.181),(.43,.173),
            (.5,.106),(.96,.105),(1,.143)],"trim",32)
    p.pipe(mast(-.328),mast(-.135),.111,"silver",n=28)
    hub.lathe(mast(-.407),mast(-.313),[(0,.193),(.48,.365),(.86,.365),(1,.309)],"alloy",28)
    hub.lathe(mast(-.137),mast(.157),[(0,.208),(.21,.249),(.71,.25),(.78,.209),(1,.182)],"trim",28)
    for a,b in circle(14):
        detail.stud((.205*a,MAIN.y+.098,.205*b),r=.017,tile="steel")
    for i in range(4):
        blade(m,i,47.25+90*i)
    # Keep the drawing's height. The rear view gives 62 px of radome over 172 px of width.
    radius = .625
    top = 193*INCH-MAIN.y
    base = top-2*radius*62/172
    assert base>.174 and base<top
    p.lathe(mast(.116),mast(base),[(0,.161),(.13,.174),(.18,.167),(.21,.148),
            (.517,.146),(.532,.185),(.698,.184),(.735,.198),(.86,.192),(1,.274)],"trim",32)
    for y,r in ((.259,.149),(.501,.192),(.635,.202),(.784,.234)):
        p.ring(mast(y),r,.011,"alloy",n=28)
    p.lathe(mast(base),mast(top),[(0,.284),(.023,.48),(.066,.535),(.164,.582),
            (.318,.616),(.486,radius),(.663,.619),(.824,.591),(.918,.552),
            (.961,.505),(.989,.359),(1,.058)],"hull",48)
    p.ring(mast(base+.029),.535,.005,"join",n=48)
    fixed = m.parts["Detail"]
    for x,z in circle(8):
        fixed.pipe((x*.184,MAIN.y+.631,z*.184),(x*.311,MAIN.y+base,z*.311),.014,"alloy")
        fixed.stud((x*.38,MAIN.y+base+.006,z*.38),(0,-1,0),.012,"steel")
    for s in SIDES:
        fixed.rounded((s*.164,MAIN.y+.562,0),(.104,.174,.204),"armor",.012)
        fixed.tube([(s*.171,MAIN.y+.522,-.069),(s*.228,MAIN.y+.437,-.073),
                    (s*.217,MAIN.y+.333,-.065),(s*.134,MAIN.y+.291,-.021)],.012,"seal")

    def shaft(x):
        return (x,TAIL.y,TAIL.z)

    p.lathe(shaft(-.093),shaft(-.706),[(0,.283),(.247,.276),(.34,.177),(.491,.172),
            (.52,.105),(.877,.104),(1,.081)],"armor",20)
    t = m.joint("TailRotor",TAIL)
    t.pipe(shaft(-.657),shaft(-.999),.077,"alloy",cap="steel",n=20)
    for x,angle in ((-30.6*INCH,19),(-36.5*INCH,74)):
        t.pipe(shaft(x+.039),shaft(x-.039),.109,"trim",cap="alloy",n=16)
        for a in (angle,angle+180):
            turn = rotation(x=a)

            def local(u,r,w):
                return Vector(shaft(x))+turn@Vector((u,r,w))

            t.pipe(local(0,.071,0),local(0,.352,0),.044,"steel",tip=.031,n=12)
            t.pipe(local(-.059,.203,0),local(.059,.203,0),.037,"alloy",cap="trim")
            t.pipe(local(.034,.206,.067),local(.055,.099,.048),.013,"steel")
            t.bar(local(0,.246,0),local(0,.369,0),.041,.136,"trim")
            t.sweep([[local(-v*h,r,w*c) for w,v in SECTION]
                     for r,c,h in ((.276,.087,.026),(.37,.163,.017),(.444,.189,.013),
                                   (TAIL_RADIUS-.027,.185,.011),(TAIL_RADIUS,.171,.008))],
                    "carbon","alloy",side={(j,0):"steel" for j in range(4)})


def gear(m):
    for s in SIDES:
        x,z = 40*INCH*s,-1.115
        axle = Vector((x,.307,z))
        a = (s*.48,.994,-1.479)
        b = (s*.891,.313,z)
        m.body.lathe(a,b,[(0,.089),(.36,.076),(.42,.092),(.51,.095),(.52,.058),
                           (.77,.051),(.79,.078),(1,.069)],"trim",14)
        d = m.parts["Detail"]
        d.pipe(Vector(a).lerp(Vector(b),.52),Vector(a).lerp(Vector(b),.74),.061,"silver",n=12)
        d.tube([(s*.629,.895,-1.379),(s*.784,.586,-1.17),(s*.842,.462,-1.131),b],.011,"seal")
        m.body.pipe(b,(x,.307,z),.082,"alloy",n=16)
        m.body.pipe((s*.614,.835,-.337),b,.043,"armor",n=12)
        d.bar((s*.831,.444,-1.249),(s*.774,.469,-.816),.036,.039,"alloy")
        d.bar((s*.737,.641,-1.283),(s*1.03,.659,-1.283),.052,.118,"trim")
        d.block((s*1.084,.658,-1.285),(.218,.032,.157),"armor",.011)
        wheel(m,"Wheel00" if s<0 else "Wheel10",axle,.307,.218,s)
    for s in SIDES:
        m.body.tube([(s*.103,.979,9.111),(s*.068,.706,9.288),(s*.071,.439,9.457),
                     (s*.064,.196,9.632)],.033,"trim",10)
        d.pipe((s*.122,.473,9.009),(s*.068,.234,9.568),.024,"alloy")
        d.pipe((s*.063,.196,9.632),(s*.068,.172,9.713),.04,"trim")
        d.pipe((s*.065,.172,9.713),(0,.172,9.713),.036,"steel")
    m.body.lathe((0,.87,9.207),(0,.321,9.482),[(0,.09),(.27,.072),(.32,.053),
                 (.61,.054),(.62,.032),(1,.031)],"alloy",12)
    wheel(m,"TailWheel",Vector((0,.172,9.713)),.172,.108,1)


def wheel(m,tag,axle,r,width,side):
    p = m.joint(tag,axle)

    def rim(t):
        return axle+Vector((t*width*side,0,0))

    p.lathe(rim(-.5),rim(.5),[(0,.557*r),(.053,.786*r),(.137,.937*r),(.28,.991*r),
            (.378,r),(.622,r),(.72,.991*r),(.863,.937*r),(.947,.786*r),(1,.557*r)],
            "rubber",32,top="trim")
    for t in (-.166,0,.166):
        p.ring(rim(t),r*.987,.009*r,"seal",rotation(z=90),32)
    p.lathe(rim(.482),rim(.556),[(0,.538*r),(.76,.529*r),(1,.477*r),
            (.68,.447*r),(.64,.261*r),(1,.194*r)],"alloy",24,top="trim")
    for y,z in circle(8):
        p.stud(rim(.537)+Vector((0,y*r*.34,z*r*.34)),(side,0,0),r*.039,"steel")


def nose(m):
    p,d = m.body,m.parts["Detail"]
    p.lathe((0,1.694,-4.26),(0,1.694,-4.617),
            [(0,.362),(.26,.364),(.52,.339),(.94,.278),(1,.219)],"armor",28)
    p.pipe((-.461,1.703,-4.531),(.461,1.703,-4.531),.128,"trim",tip=.128,n=16)
    # The shallow pilot's viewer sits on top of the two unequal windows.
    p.lathe((0,1.818,-4.569),(0,2.103,-4.569),[(0,.173),(.33,.194),(.43,.211),
            (.86,.207),(1,.164)],"panel",28)
    p.rounded((0,1.955,-4.724),(.271,.163,.122),"trim",.028)
    p.rounded((0,1.959,-4.791),(.198,.107,.019),"optic",.009)
    d.pipe((.135,1.941,-4.737),(.135,1.941,-4.8),.028,"steel",cap="optic")
    for s in SIDES:
        p.tube([(s*.393,1.698,-4.503),(s*.309,1.781,-4.679),
                (s*.086,1.792,-4.763)],.052,"armor",10)
        d.pipe((s*.364,1.719,-4.501),(s*.461,1.719,-4.649),.067,"trim",cap="alloy",n=12)
    c = Vector((0,1.435,-4.633))
    p.pipe((0,1.689,-4.633),(0,1.798,-4.633),.115,"alloy",n=20)
    q = m.joint("Gimbal",c)
    q.lathe(c-Vector((.372,0,0)),c+Vector((.372,0,0)),
            [(0,.041),(.023,.126),(.09,.219),(.187,.271),(.362,.294),
             (.47,.28),(.486,.243),(.516,.243),(.527,.278),(.681,.292),
             (.842,.263),(.937,.192),(.983,.103),(1,.033)],"armor",32)
    q.ring(c,.259,.018,"seal",rotation(z=90),32)
    q.rounded((-.168,1.436,-4.891),(.214,.329,.114),"trim",.043)
    for x,y,r in ((-.169,1.513,.079),(-.169,1.365,.063),(-.284,1.527,.024)):
        q.lathe((x,y,-4.879),(x,y,NOSE),[(0,r),(.81,r),(.87,.968*r),(1,.84*r),
                (.92,.787*r)],"alloy",24,top="optic")
        q.pipe((x,y,NOSE+.008),(x,y,NOSE+.004),r*.487,"optic",cap="display",n=18)
    pupil = ((-.114,-.122),(-.064,-.161),(.082,-.157),(.119,-.098),(.115,.071),
             (.053,.151),(-.021,.166),(-.114,.078))
    q.sweep([[Vector((.167+u*scale,1.439+v*scale,z)) for u,v in reversed(pupil)]
             for scale,z in ((.884,NOSE+.019),(1,NOSE),(1.045,NOSE+.014),(1.082,NOSE+.132))],
            "optic",side={(j,i):"alloy" if j==1 else "trim" for j in (1,2) for i in range(8)})
    q.rounded((0,1.431,-4.914),(.046,.424,.06),"trim",.011)
    for y in (1.267,1.412,1.602):
        q.stud((0,y,-4.947),(0,0,-1),.009,"steel")


def gun(m):
    t = m.joint("Turret",RING)
    d = m.joint("Turret_Detail",RING)
    c = m.joint("Cradle",CRADLE)
    barrel = m.joint("Emitter",TIP)
    m.body.pipe((0,.857,RING.z),(0,.951,RING.z),.269,"armor",n=24)
    t.lathe((0,.715,RING.z),(0,.887,RING.z),
            [(0,.162),(.37,.21),(.48,.242),(.68,.242),(.78,.224),(1,.224)],"trim",28)
    for a,b in circle(12):
        d.stud((.198*a,.771,RING.z+.198*b),(0,-1,0),.013,"steel")
    for s in SIDES:
        t.bar((s*.159,.775,-2.249),(s*.175,.459,-2.326),.058,.078,"alloy",.009)
        t.pipe((s*.126,.757,-2.055),(s*.171,.46,-2.298),.026,"steel")
        d.tube([(s*.132,.735,-2.28),(s*.211,.664,-2.409),(s*.239,.332,-2.396),
                (s*.167,.249,-2.308),(s*.144,.261,-1.891),(s*.142,.432,-1.818),
                (s*.126,.71,-2.049)],.017,"trim",8)
        d.pipe((s*.15,.464,-2.316),(s*.224,.464,-2.316),.053,"alloy",cap="steel",n=16)
        d.stud((s*.224,.464,-2.316),(s,0,0),.028,"trim")
        c.pipe((s*.078,.458,-2.17),(s*.09,.453,-2.665),.037,"alloy",n=10)
    d.tube([(.004,.718,-2.046),(.097,.626,-1.849),(.091,.506,-1.779),
            (.118,.394,-1.829),(.122,.418,-2.064)],.045,"seal",10)
    c.rounded((0,.454,-2.154),(.241,.223,.583),"alloy",.043)
    c.rounded((-.077,.328,-2.087),(.12,.089,.369),"trim",.026)
    c.pipe((0,.457,-2.34),(0,.457,-2.729),.083,"trim",tip=.063,n=16)
    for z in (-2.586,-2.682):
        c.ring((0,.457,z),.067,.012,"steel",rotation(x=90),16)
    # Straight barrel, squared brake shoulders and daylight through both side ports.
    barrel.lathe(CRADLE,TIP,[(0,.053),(.327,.053),(.357,.039),(.751,.031),
                 (.844,.029),(.849,.044),(.874,.044),(.875,.052),(.901,.052)],
                 "alloy",20,top="night")
    barrel.lathe(CRADLE,TIP,[(.975,.052),(.997,.052),(1,.048),(1,.018),(.977,.018)],
                 "alloy",20,top="night",smooth=False,side={(3,i):"night" for i in range(20)})
    for s in SIDES:
        barrel.block(TIP+Vector((0,s*.04,.091)),(.059,.019,.11),"trim",.004)
    barrel.pipe(TIP+Vector((0,0,.104)),TIP+Vector((0,0,.078)),.051,"alloy",n=20)


def pod(m,s,side):
    p = m.body
    x,y,z = s*2.244,1.035,-1.107
    m.joint("AuxEmitter" if side=="L" else "AuxEmitterR",(x,y,z))
    p.lathe((x,y,z),(x,y,.609),[(0,.201),(.041,.211),(.08,.214),(.877,.214),
            (.947,.207),(1,.201)],"armor",32,top="trim")
    for a in (z+.029,z+.145,.452,.564):
        p.ring((x,y,a),.209,.008,"alloy",rotation(x=90),28)
    # Recess the dark tube ends under independent linked covers. Empty
    # launchers keep the same mouth, aft grid, collars and suspension lugs.
    p.pipe((x,y,z+.008),(x,y,z-.008),.204,"steel",n=36)
    index = 0
    for row,count in enumerate((3,4,5,4,3)):
        for col in range(count):
            u = x+.078*(col-(count-1)/2)
            v = y+.078*(row-2)*sqrt(3)/2
            m.parts["Detail"].pipe((u,v,.606),(u,v,.617),.035,"alloy",cap="night",n=10)
            p.pipe((u,v,z-.006),(u,v,z-.013),.035,"trim",cap="night",n=12)
            name = f"Rocket{side}{index:02}"
            origin = (u,v,z-.019)
            if not index and s<0:
                cap = m.joint(name,origin)
                cap.lathe((u,v,z-.012),origin,[(0,.031),(.53,.03),(1,.024)],"silver",12,top="steel")
            else:
                m.copies.append((name,"RocketL00",origin,0))
            index += 1
    assert index==19


def stores(m):
    d = m.parts["Detail"]
    # The Reaper carries the same store. Reuse the authored surfaces and
    # one set of UV islands for all eight. Each origin is its own nose.
    mq9.payload(m)
    item = m.parts.pop("Payload")
    item.pivot.z = min(v.z for v in item.verts)
    for s,side in zip(SIDES,"LR"):
        for x,low in ((1.524,1.307),(2.244,1.257)):
            m.body.hull([(low,.136,.609,.048,x*s,-.216),(low+.051,.169,.671,.061,x*s,-.214),
                         (1.645,.193,.838,.072,x*s,-.171)],"panel")
            d.rounded((x*s,low+.021,-.229),(.223,.052,.615),"alloy",.01)
            for z in (-.468,.037):
                d.pipe((x*s-.114,low,z),(x*s+.114,low,z),.033,"steel",cap="trim")
        pod(m,s,side)
        x = s*1.524
        m.joint("Missile"+side+"Cradle",(x,1.32,-.237))
        m.joint("Missile"+side,(x,.972,-1.247))
        m.body.rounded((x,1.019,-.194),(.112,.563,.769),"trim",.032)
        for j in range(4):
            y = 1.128-.326*(j//2)
            u = x+s*(.164 if j%2 else -.164)
            for z in (-.559,.094):
                m.body.bar((x,y+.11,z),(u,y+.11,z),.043,.091,"alloy",.007)
            m.body.rounded((u,y+.125,-.27),(.112,.058,1.192),"trim",.014)
            for offset in (-.042,.042):
                d.block((u+offset,y+.099,-.27),(.016,.019,1.184),"steel")
            d.tube([(u,y+.134,.272),(u,y+.174,.337),(x,y+.124,.184)],.012,"seal")
            tag = "Store"+str(j*2+(s>0))
            tip = Vector((u,y,-1.247))
            if tag=="Store0":
                item.verts = [v-item.pivot+tip for v in item.verts]
                item.name = m.name+"_"+tag
                item.pivot = tip
                m.parts[tag] = item
            else:
                m.copies.append((tag,"Store0",tip,0))
