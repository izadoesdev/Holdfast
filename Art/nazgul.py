"""FreeScoutDrone. iFlight Nazgul ECO XL5 V1.1 analog camera quad.

https://shop.iflight.com/Nazgul-XL5-ECO-6S-Pro2193
https://shop.iflight.com/Nazgul-XL5-ECO-Frame-Kit-Pro2197
https://shop.iflight.com/xing-e-pro-2207-2-6s-fpv-nextgen-motor-pro874
https://shop.iflight.com/nazgul-5140-tri-blades-cw-ccw-propellers-3sets-6-pairs-pro964
https://shop.iflight.com/iFlight-Fullsend-6S-1550mAh-150C-Battery-Pro2411

Photos retained in Logs/nazgul. iFlight Europe top, front, side, underside
and rear views (file suffixes 335413, 708634, 331451, 116535, 713674)
https://iflight-rc.eu/en-nl/products/nazgul-xl5-eco-v1-1-6s-analog
https://www.racedayquads.com/cdn/shop/files/iflight-iflight-nazgul-xl5-eco-v1-1-5-drone-analog-6s-quad-32464790945905.jpg?v=1736978101&width=416
https://rcdrone.top/cdn/shop/files/1309208b90c1_Fullsend-1550mAh-3.png?v=1774621025&width=420

The 173 x 173 number fits the motor centres on a 245 diagonal. F5 discs
extend the swept span to 302.78. The kit lists 33.5 for the frame body
and 36.5 for the frame, the complete quad page gives 34 +/- 2. Use 33.5
between the outside plate faces, 36.5 over their TPU guards. Plate and
arm thicknesses, motor and prop dimensions are from the parts sheets.
Show the optional stock 1550 pack on the pad for flight. Body outline,
wire routes, foot shape, lens tilt, antenna and blade profiles estimated
from the product photos. Fixed FPV camera only. +Y up, -Z forward.
Millimetres about the flight centre, converted once at the assembly.
"""
from math import cos, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, circle, rotation
from mavic3e import loft, metres


DIAGONAL = 245
OFFSET = DIAGONAL / sqrt(8)
DISC = 5.1 * 25.4
UP = Vector((0,1,0))
CAMERA = (0,-9.5,-81)
TILT = 17


def laminate(p, y, thickness, profile, tile="hull"):
    """Carbon plate with a symmetric outline at the given fore-aft stations."""
    rim = [(w,z) for z,w in profile] + [(-w,z) for z,w in reversed(profile)]
    p.sweep([[(x,h,z) for x,z in rim] for h in (y,y+thickness)], tile,
            side={(0,i):"edge" for i in range(len(rim))})


def cheek(p, x, width, stations, tile):
    # Individual folded side covers. The lower edge steps over the arms.
    rim = [(bottom,z) for z,bottom,top in stations]
    rim.extend((top,z) for z,bottom,top in reversed(stations))
    p.sweep([[(u,y,z) for y,z in rim] for u in (x-width/2,x+width/2)],tile)


def socket(d, centre, normal=UP, radius=2.65):
    a, axis = Vector(centre), Vector(normal)
    d.lathe(a-axis*.28,a+axis*1.1,
            [(0,radius),(.56,radius),(.87,.84*radius),(1,.69*radius)],"silver",12)
    d.pipe(a+axis,a+axis*1.23,.48*radius,"night",n=6)


def frame(p,d):
    laminate(p,-26.5,2.5,((-96,13),(-92,18),(-72,18),(-58,14),(-48,17),
             (-39,28),(-32,29),(-20,17),(18,17),(31,28),(38,28),(47,18),
             (72,18),(76,15),(83,15),(87,13)))
    laminate(p,-19,3,((-59,14),(-48,19),(-39,29),(-30,29),(-19,24),
             (19,24),(30,29),(39,29),(48,18),(52,16)))
    laminate(p,5,2,((-91,14),(-88,18),(-62,18),(-55,14),(-36,14),
             (-22,17),(53,17),(60,14),(75,14),(82,11)))
    # The two moulded end skids and four motor guards are the bright TPU
    # components fitted to the stock frame. The carbon remains exposed.
    p.hull([(-29.5,31,9,4,0,-89),(-27.6,38,14,5,0,-89),
            (-26.4,38,14,5,0,-89)],"guard")
    p.rounded((0,-27.9,73),(33,3.2,13),"guard",1.3,cut=4)
    # Electronics remain visible only at the openings in the side covers.
    p.rounded((0,-6,1),(36,19,95),"rubber",2.2)
    p.rounded((0,-10,56),(33,23,37),"night",2.3)
    for s in SIDES:
        for z,x in ((-86,14),(-59,12.5),(-13,14),(34,14),(70,12)):
            p.pipe((s*x,-24.2,z),(s*x,5.3,z),2.6,"alloy")
            socket(d,(s*x,7,z))
            socket(d,(s*x,-26.45,z),-UP,2.3)
        cheek(p,s*17.7,3.8,((-68,-19,-4),(-57,-18.9,5),(-31,-14,5),
                            (-10,-15,5),(20,-15,5),(48,-18,5),(69,-21,3)),"panel")
        cheek(p,s*19.6,1.8,((-61,-13,-6),(-49,-13,2),(-29,-11,2),
                            (-22,-10,4),(-8,-12,4),(-2,-11,3)),"trim")
        cheek(p,s*19.6,1.9,((3,-10,4),(20,-11,4),(42,-13,2),
                            (49,-16,2),(58,-16,1),(64,-11,-1)),"alloy")
        cheek(d,s*20.55,.6,((13,-7,-2),(20,-9,1),(32,-8,-3),
                            (38,-10,1),(42,-9,-1)),"panel")
        d.rounded((s*20.6,-1.7,-17),(1.7,5.3,11.8),"night",.78)
        d.rounded((s*21.1,-1.8,-17),(1.4,1.7,7.6),"steel",.5)
        for z in (27,34,41):
            d.rounded((s*20.8,-6,z),(.86,6.4,2),"rubber",.42,rotation(x=31))
        # Shallow pockets on the lower sandwich plate and arm clamp screws.
        for z in (-44,-32,31,43):
            socket(d,(s*(15 if abs(z)>40 else 23),-26.48,z),-UP,2.6)
        for z in (-69,-60,-49,49,59):
            d.rounded((s*5,-26.5,z),(6,.43,4),"night",.18,rotation(y=s*27),cut=1)
        for z in (-15.25,15.25):
            socket(d,(s*15.25,-26.4,z),-UP,2.2)
    for z in (-38,38):
        d.pipe((0,-26.2,z),(0,-26.72,z),4.4,"night",n=18)
        d.pipe((0,-26.6,z),(0,-26.82,z),2.7,"alloy",n=12)


def optics(m,d):
    p = m.body
    for s in SIDES:
        # Paired aluminium uprights with a swept front edge and a through axle.
        cheek(p,s*13.5,6.7,((-93,-22,-17),(-89,-24,-7),(-81,-24,4),
                           (-75,-24,5),(-65,-22,5),(-55,-16,-7)),"alloy")
        cheek(p,s*16.9,1.9,((-91,-20,-17),(-80,-21,1),(-71,-20,1),
                            (-61,-16,-5)),"panel")
        p.pipe((s*8.5,-9.5,-81),(s*18,-9.5,-81),3.5,"rubber",n=16)
        socket(d,(s*18,-9.5,-81),(s,0,0))
        d.tube([(s*8,-10,-76),(s*6,-6,-69),(s*5,-11,-61),(s*4,-10,-43)],
               1.1,"rubber" if s<0 else "red")
    # Empty factory camera bracket on the upper plate.
    p.rounded((0,8.2,-73),(30,3.4,28),"panel",1.3,cut=4)
    for x in (-6,0,6):
        cheek(p,x,3,((-85,9,10),(-80,9,16),(-77,9,18),(-71,9,18),
                     (-68,9,16),(-63,9,10)),"panel")
        d.pipe((x-1.6,13,-74),(x+1.6,13,-74),2.55,"night",n=12)
    # Gimbal is the fleet camera joint. Its inclination is baked into the
    # geometry so it stays fixed to the airframe when the quad banks.
    g = m.joint("Gimbal",CAMERA)
    c, rot = Vector(CAMERA), rotation(x=TILT)
    forward = rot @ Vector((0,0,-1))
    g.rounded(c-forward*1.2,(19,19,15),"trim",1.8,rot,cut=2.7)
    g.rounded(c+forward*5.9,(18.2,17.8,2.7),"panel",1,rot)
    g.lathe(c+forward*6.5,c+forward*15.7,
            [(0,7.9),(.16,7.9),(.19,6.8),(.49,6.8),(.54,7.4),
             (.91,7.4),(1,6.8),(1,5.95),(.84,5.6)],"alloy",24,top="night")
    for t in (9.2,10.2,12.1,13.4):
        g.ring(c+forward*t,6.9 if t<11 else 7.42,.29,"rubber",rotation(x=TILT-90),24)
    g.lathe(c+forward*14,c+forward*16,
            [(0,5.66),(.53,5.41),(.84,4.16),(1,2.24)],"glass",28)


def arm(p,d,s,end):
    # The booms run from the tabs of the long body, not from its centre.
    root = Vector((s*15,-21.5,end*32))
    motor = Vector((s*OFFSET,-21.5,end*OFFSET))
    axis = (motor-root).normalized()
    side = Vector((-axis.z,0,axis.x))
    rows = []
    for t,w in ((0,8.2),(.16,8.9),(.29,7.3),(.76,7.3),(.9,10.4),(1,11)):
        rim = ((w-.6,-2.5),(w,-1.9),(w,1.9),(w-.6,2.5),
               (.6-w,2.5),(-w,1.9),(-w,-1.9),(.6-w,-2.5))
        rows.append([root.lerp(motor,t)+side*u+UP*v for u,v in rim])
    p.sweep(rows,"hull",side={(j,i):"edge" for j in range(5) for i in (0,1,2,4,5,6)})
    p.pipe(motor-2.56*UP,motor+2.55*UP,13.7,"edge",cap="hull",n=26)
    # Bundle under a flat arm sleeve, with the three tails visible at both ends.
    for k in (-3,0,3):
        d.tube([root.lerp(motor,t)+side*k+UP*h for t,h in
                ((.015,6.2),(.14,4.1),(.77,4.1),(.83,4.8),(.91,6.5))],
               1.24,"rubber",8)
    p.sweep([[root.lerp(motor,t)+side*u+UP*h for u,h in
              ((5,2.45),(5,4.9),(3.6,5.9),(-3.6,5.9),(-5,4.9),(-5,2.45))]
             for t in (.26,.731)],"panel")
    for k in SIDES:
        d.pipe(root.lerp(motor,.27)+side*(k*3.5)+UP*5.8,
               root.lerp(motor,.723)+side*(k*3.5)+UP*5.8,.35,"trim",n=6)
    # Scalloped feet hook around the leading edge of each motor pad.
    for y0,y1,w,length in ((-8.35,-3.85,11.4,16),(-3.85,-2.4,12.8,18.7)):
        rim = ((-8,-10),(8,-10),(w,-6),(w,3),(.61*w,12),
               (2.8,length),(-2.8,length),(-.61*w,12),(-w,3),(-w,-6))
        p.sweep([[motor-side*u+axis*v+UP*y for u,v in rim] for y in (y0,y1)],"guard")
    for k in SIDES:
        for j in SIDES:
            pos = motor+side*(k*8)+axis*(j*8)
            # The two outer holes sit under the tapered bumper corners.
            d.pipe(pos-UP*8.42,pos-UP*2.43,2.8,"edge",n=12)
            socket(d,pos-UP*8.4,-UP,2.27)
    return motor+UP*2.5


# Radial position, half chord, thickness radius, sweep, local twist.
# The F5 tips curl back and narrow just before the rounded end.
BLADE = ((5.2,3.05,1.77,0,39),(9,4.15,1.48,.7,38),
         (16,5.9,1.11,1.87,33),(24,6.6,.96,2.57,29),
         (35,6.45,.83,2.81,24),(46,5.87,.67,1.85,19),
         (55,4.94,.55,.15,17),(61,3.78,.46,-2.4,15),
         (63.6,2.25,.41,-3.9,14),(DISC/2,.7,.34,-4.55,14))


def rotor(m,d,base,s,end):
    """Fixed stator and separate rotating bell, spindle, nut and F5 prop."""
    p = m.body
    # 33.1 overall motor with 13.5 exposed shaft and a 6.3 thick F5 hub.
    shoulder = base+UP*(33.1-13.5)
    pivot = shoulder+UP*3.15
    tag = "Rotor"+("F" if end<0 else "R")+("L" if s<0 else "R")
    r = m.joint(tag,pivot)
    p.lathe(base,base+UP*4,[(0,10.8),(.28,11.8),(.74,11.8),(1,10.8)],
            "alloy",20)
    p.pipe(base+UP*3,base+UP*15.4,10.6,"night",n=20)
    for a,b in circle(12):
        c = base+Vector((a*8.7,0,b*8.7))
        d.pipe(c+UP*4,c+UP*15.6,2.09,"copper",n=8)
        d.bulb(c+UP*15.45,(1.95,1.06,1.95),"copper",n=8,rows=4)
    r.lathe(base+UP*4.3,base+UP*17.55,
            [(0,13.44),(.07,14.25),(.82,14.25),(.94,13.85),(1,12.8),
             (1,11.9),(.89,11.75),(.69,11.75)],"alloy",30,top="night")
    r.lathe(base+UP*14.2,shoulder,
            [(0,4.6),(.49,5.5),(.82,6.1),(1,6.1)],"trim",20)
    for a,b in circle(7,.25):
        axis, side = Vector((a,0,b)),Vector((-b,0,a))
        r.sweep([[shoulder+axis*t+side*(u*w+offset)+UP*(h+v) for u,v in
                  ((1,-1.35),(1,0),(-1,0),(-1,-1.35))]
                 for t,w,h,offset in ((4.6,1.95,-.18,0),(8.3,1.45,-.51,.81),
                                      (12.9,1.52,-2,1.59))],"trim")
    r.lathe(shoulder,shoulder+6.3*UP,
            [(0,5.8),(.11,6.5),(.88,6.5),(1,5.82)],"blade",24)
    r.pipe(shoulder+UP*6.24,shoulder+UP*7.08,5.52,"steel",n=16)
    r.pipe(shoulder+UP*7,shoulder+UP*11.3,4.58,"steel",n=6)
    r.lathe(shoulder+UP*11.17,shoulder+UP*13.5,
            [(0,3.28),(.32,3.14),(.39,2.5),(1,2.5),(1,1.5),(.63,1.5)],
            "silver",14,top="night")
    hand = s*end
    for a,b in circle(3,radians(-end*90+s*3)):
        axis, side = Vector((a,0,b)), Vector((-b,0,a))
        rows = []
        for radius,w,h,trail,angle in BLADE:
            t = radians(hand*angle)
            chord = side*cos(t)+UP*sin(t)
            normal = UP*cos(t)-side*sin(t)
            section = []
            for u,v in circle(12):
                q = side*(hand*trail)+chord*(u*w)+normal*(v*h+.26*(1-u*u))
                reach = sqrt(radius**2-q.dot(side)**2) if radius==DISC/2 else radius
                section.append(pivot+axis*reach+q)
            rows.append(section)
        loft(r,rows,"blade")
    swept = max(sqrt((v.x-pivot.x)**2+(v.z-pivot.z)**2) for v in r.verts)
    assert abs(swept-DISC/2)<.01


def battery(p,d):
    # A 39 x 46.5 x 77 soft pack on the rubber pad. Six softened cell
    # edges show through the shrink wrap on each side of the pack.
    p.rounded((0,8,-1),(30,2.2,92),"rubber",.9,cut=4)
    p.rounded((0,32.25,-1),(39,46.5,77),"wrap",3.2,cut=3.7)
    p.rounded((0,55.48,-1),(31,.45,69),"rubber",.2,cut=2)
    for s in SIDES:
        for i in range(6):
            d.rounded((s*19.24,13.5+7.5*i,-1),(1.12,7.32,70.2),"cell",.48,cut=.55)
        for z in (-35.9,33.9):
            d.rounded((s*19.16,32.25,z),(1.8,41.5,3.4),"wrap",.82)
    # Two 20 mm webbing straps pass under the top deck. Run the band
    # continuously around the four folds so there are no detached ends.
    for z in (-20,18):
        route = ((-17,4.15),(-20.9,8),(-20.9,52.7),(-17,56.75),
                 (17,56.75),(20.9,52.7),(20.9,8),(17,4.15))
        start = len(p.verts)
        for i,(x,y) in enumerate(route):
            before = route[i-1]
            after = route[(i+1)%len(route)]
            a = Vector((x-before[0],y-before[1],0)).normalized()
            b = Vector((after[0]-x,after[1]-y,0)).normalized()
            across = (a+b).normalized()
            out = Vector((-across.y,across.x,0))
            p.verts.extend(Vector((x,y,z+v))+out*u for u,v in
                           ((-.84,-10),(-.84,10),(.84,10),(.84,-10)))
        # Join the last section to the first without two coincident caps.
        for i in range(len(route)):
            a,b = start+4*i,start+4*((i+1)%len(route))
            for j in range(4):
                k = (j+1)%4
                p.face((a+j,b+j,b+k,a+k),"web")
        d.rounded((0,58,z),(32,1.75,19.6),"rubber",.76)
        for k in SIDES:
            d.pipe((-15,58.78,z+k*8.2),(15,58.78,z+k*8.2),.34,"trim",n=6)
        # Thin return through a black, open buckle with a steel centre bar.
        for v in (-11.4,11.4):
            d.rounded((22.46,36,z+v),(3.4,13,2.8),"alloy",1.1)
        for h in (30.4,41.6):
            d.pipe((22.46,h,z-11.6),(22.46,h,z+11.6),1.39,"alloy",n=8)
        d.pipe((22.46,36,z-11.6),(22.46,36,z+11.6),1.32,"steel",n=8)


def tail(p,d):
    # Raised fixed socket, short strain relief and folded-back battery leads.
    p.rounded((0,-6,77),(33,33,20),"panel",3.5)
    p.rounded((0,8.8,77),(27,10,17),"trim",2.2,rotation(x=-16))
    p.rounded((0,11,80),(19,10.2,12.3),"rubber",1.7,rotation(x=-16))
    p.rounded((0,14,84),(16.8,8.8,10),"plug",1.6,rotation(x=-16))
    p.rounded((0,16,89.5),(17.1,9.4,8),"trim",1.6,rotation(x=-16))
    for s in SIDES:
        for x in (4,8,12):
            d.rounded((s*x,13.7,77),(1.1,1.6,12),"panel",.52,rotation(x=-16))
        socket(d,(s*12.3,2.7,86.9),(0,0,1),2.2)
        p.tube([(s*x,y,z) for x,y,z in ((4,16,91),(4,18,96),(5,23,98),
                (6.5,29,96),(7,34,91),(7.5,37,78),(8,38,57),(8,37,36))],
               2.05,"rubber" if s<0 else "red",9)
        d.pipe((s*8,37,35),(s*8,37,42),2.7,"rubber",n=10)
    # A hexagonal antenna head on the angled centreline stalk. The thin
    # transverse receiver aerial sits low, below both rear propellers.
    base = Vector((0,-10,85))
    axis = Vector((0,.61,.792)).normalized()
    p.lathe(base,base+15*axis,
            [(0,5.4),(.38,5.4),(.5,4.7),(.81,4.7),(.91,3.8),(1,3.8)],
            "plug",n=6,smooth=False)
    p.pipe(base+13*axis,base+79*axis,2.07,"rubber",n=12)
    p.pipe(base+14*axis,base+27*axis,3.26,"trim",tip=2.2,n=10)
    p.lathe(base+74*axis,base+93*axis,
            [(0,4.3),(.12,7.8),(.34,11.2),(.85,11.2),(1,9.8)],
            "panel",n=6,smooth=False,top="trim")
    p.rounded((0,-20,88),(35,8.5,9),"panel",1.9)
    for s in SIDES:
        p.pipe((s*13,-20,88),(s*13,-20,97),2.63,"alloy",n=10)
        p.pipe((s*13,-20,95),(s*71,-20,95),1.19,"rubber",n=8)
        p.pipe((s*64,-20,95),(s*74,-20,95),1.93,"trim",n=8)
        d.tube([(s*15,-13,68),(s*18,-13,74),(s*18,-14,84),
                (s*15,-18,89)],1.04,"rubber",n=8)


def nazgul():
    m = Assembly("FreeScoutDrone",dict(
        hull="272a2d",edge="45474b",panel="242629",trim="393b3f",
        blade="34373a",alloy="34363a",steel="68696b",silver="9c9c9a",
        copper="8f5128",guard="b1c735",rubber="15171a",night="0c0d0f",
        wrap="393b3d",cell="777675",web="252527",plug="b88834",red="91342b"))
    p,d = m.body,m.joint("Detail")
    frame(p,d)
    optics(m,d)
    battery(p,d)
    tail(p,d)
    for s in SIDES:
        for end in SIDES:
            base = arm(p,d,s,end)
            rotor(m,d,base,s,end)
    return metres(m,DIAGONAL)


def master():
    nazgul().build(dust=0.,service=0.)
