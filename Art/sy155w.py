"""Sany SY155W, wheeled excavator on twin tyres, ChinaMole. Field metres, nose at -Z.

The manufacturer's sheets give the 7.690 x 2.490 m travelling size, 3.200 m to
the cab roof, 3.610 m over the raised arm, 1.944 m track, 2.800 m wheelbase,
2.310 m tail, 1.230 m under the counterweight, 360 mm clearance, a 598 mm blade
2.490 m wide, boom 4.600 m, arm 2.100 m, 10.00-20 twin tyres and the cylinders:
2x105, 115 and 100 mm.
https://sanyglobal-img.sany.com.cn/product/picture_album/20220423/SY155W-155950.pdf#page=2
https://www.sanyglobal.com/d/file/product/excavator-wheeled/2017-10-23/bad48b80606e86593d1c36e4c9621a68.pdf#page=3

Side stations are read off the scale drawing on that sheet. Cab, deck lamps,
steps, twin wheels, frame box and arm plumbing follow the maker's photographs.
https://www.sanyglobal.com/d/file/product/excavator-wheeled/2017-10-23/bad48b80606e86593d1c36e4c9621a68.pdf#page=1
https://sanyglobal-img.sany.com.cn/product/goods/20201120/155-2-145536.png

The origin is the swing axis. Boom foot and lift foot stand behind the cab in
every picture, so their height is an estimate and their distance follows from
the boom length. The bucket is 1.02 m wide for its 0.58 cubic metres. The bucket
rod uses a direct ear in place of a separate four-bar linkage. The blade is
carried 0.3 m off the road.

The civil SY155W stands in for the army's own wheeled excavators. Pictures of
those in the troops show plain green all over, so the paint is that of the
army's EQ2102 here.
http://military.people.com.cn/GB/8221/71065/209106/209109/13432674.html
"""
from math import cos, sin, sqrt, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from diggercab import SEAT, cockpit, cylinder, hinge, plate, shell
from machines import studs

GAUGE, RADIUS, TWIN, TYRE = .972,.528,.145,.128
AXLES = (-1.69,1.11)
HALF, TAIL, FRONT = 1.245,2.31,-5.38
CAB, X = (0,1.228,0),.1
STICK = (X,2.575,-4.64)
BOOM = (X,1.64,STICK[2]+sqrt(4.6**2-(STICK[1]-1.64)**2))
BUCKET = (X,1.234,STICK[2]+sqrt(2.1**2-(STICK[1]-1.234)**2))
CUT = (X,1.66,-1.84)
LIFT = ((X,1.43,-.66),(X,2.994,-1.713))
REACH = ((X,3.26,-2.46),(X,2.79,-5.27))
CURL = ((X,2.18,-4.93),(X,.86,-3.115))


def wheel(p,s):
    """Two 10.00-20 tyres on one hub, with the deep block tread of the photographs."""
    x,y,z = p.pivot
    n = 40
    for side in SIDES:
        c = x+side*TWIN
        def at(t):
            return c+s*t,y,z
        p.lathe(at(-TYRE),at(TYRE),[(0,.29),(.01,.35),(.06,.435),(.15,.487),(.27,.504),
                (.73,.504),(.85,.487),(.94,.435),(.99,.35),(1,.29),(.95,.262),(.30,.255)],"rubber",56)
        p.ring(at(TYRE-.002),.40,.006,"rubber",rotation(z=90),40)
        # Alternate shoulder blocks reach past the crown and wrap down the wall.
        for i in range(26):
            for half in SIDES:
                a = (i+(.5 if half>0 else 0))*tau/26
                for u,v,w0,w1 in ((.004,.074,.060,.075),(.070,.121,.079,.072)):
                    layers = []
                    for d,w in ((half*u,w0),(half*v,w1)):
                        turn = a+.5*abs(d)
                        top = RADIUS-max(0,abs(d)-.088)*1.25
                        layers.append([(c+d,y+r*cos(turn+t),z+r*sin(turn+t))
                                       for t,r in ((-w,.47),(w,.47),(w*.84,top),(-w*.84,top))])
                    p.sweep(layers if half>0 else layers[::-1],"rubber")
        # The outer disc is dished inwards, the inner one shows its deep barrel.
        p.lathe(at(-TYRE+.015),at(TYRE-.012),[(0,.262),(.04,.274),(.93,.274),(1,.283),(.985,.252),(.62,.240),
                (.44,.206),(.40,.09)] if side==s else [(0,.262),(.04,.274),(.95,.274),(1,.25),(.5,.21)],"rim",n)
    def out(t):
        return x+s*t,y,z
    p.ring(out(TWIN+TYRE-.012),.272,.009,"hub",rotation(z=90),40)
    p.pipe(out(-.26),out(TWIN+.02),.128,"axle",n=24)
    p.lathe(out(TWIN-.02),out(TWIN+.108),[(0,.137),(.55,.135),(.66,.117),(.93,.112),(1,.092)],"hub",28)
    p.pipe(out(TWIN+.104),out(TWIN+.119),.047,"axle",cap="hub",n=16)
    for a,b in circle(10):
        p.pipe((out(TWIN-.02)[0],y+a*.168,z+b*.168),(out(TWIN+.02)[0],y+a*.168,z+b*.168),.017,"steel",n=6)
        p.stud((out(TWIN+.02)[0],y+a*.168,z+b*.168),(s,0,0),.011,"alloy")
    for a,b in circle(8,.2):
        p.stud((out(TWIN+.104)[0],y+a*.075,z+b*.075),(s,0,0),.01,"steel")


def undercarriage(m):
    p,d = m.body,m.parts["Detail"]
    for i,z in enumerate(AXLES):
        for s in SIDES:
            wheel(m.joint(f"Wheel{int(s>0)}{i}",(s*GAUGE,RADIUS,z)),s)
        # Drop-box axle: central differential, tapering tubes and the end castings.
        inner = 1 if i==0 else -1
        p.pipe((-.70,RADIUS,z),(.70,RADIUS,z),.098,"axle",n=20)
        d.bulb((0,RADIUS,z),(.235,.198,.215),"hub",20,10)
        d.pipe((0,RADIUS,z),(0,RADIUS,z+inner*.29),.118,"axle",tip=.082,n=18)
        for a,b in circle(10):
            d.stud((a*.105,RADIUS+b*.105,z+inner*.236),(0,0,inner),.012,"steel")
        for s in SIDES:
            d.pipe((s*.235,RADIUS,z),(s*.53,RADIUS,z),.137,"hub",tip=.108,n=18)
            d.pipe((s*.53,RADIUS,z),(s*.645,RADIUS,z),.165,"axle",n=22)
            for a,b in circle(10):
                d.stud((s*.645,RADIUS+a*.143,z+b*.143),(s,0,0),.011,"steel")
        d.block((0,.735,z),(.62,.13,.34),"hub",.03)
        if i==0:
            # Steering ram, track rod and the lock-out rams of the floating axle.
            d.pipe((-.43,.47,z+.21),(.43,.47,z+.21),.039,"axle",n=14)
            for s in SIDES:
                d.pipe((s*.43,.47,z+.21),(s*.60,.485,z+.17),.021,"silver",n=12)
                d.block((s*.60,.50,z+.12),(.07,.11,.19),"hub",.016)
                d.pipe((s*.40,.60,z-.02),(s*.40,.90,z-.02),.062,"axle",n=14)
    d.pipe((0,.55,-1.40),(0,.56,-.42),.043,"steel",n=14)
    d.pipe((0,.56,.12),(0,.55,.82),.043,"steel",n=14)
    d.rounded((0,.56,-.15),(.30,.27,.46),"hub",.045)
    for z in (-1.37,-.44,.14,.79):
        d.pipe((0,.553,z-.036),(0,.553,z+.036),.068,"axle",n=12)
    # Box frame. Its ends step up over the axles, as the drawing shows.
    p.sweep([[(x,y,z) for z,y in [(-2.27,.80),(-2.27,.98),(-1.62,1.08),(1.36,1.08),(1.62,.95),(1.62,.72),(1.30,.78),
              (.62,.66),(-.98,.66),(-1.32,.80)]] for x in (.41,-.41)],"axle")
    for s in SIDES:
        plate(d,s*.417,.02,[(-2.24,.82),(-2.24,.96),(-1.62,1.055),(1.34,1.055),(1.58,.94),(1.58,.75),(1.29,.81),
              (.60,.69),(-.96,.69),(-1.31,.83)],"hub")
        # Tool box, open tread plate and the two hanging steps between the wheels.
        p.rounded((s*.79,.862,-.29),(.78,.415,1.36),"axle",.03)
        d.rounded((s*1.187,.862,-.29),(.022,.325,1.20),"hub",.014)
        for z in (-.70,.12):
            d.block((s*1.203,.985,z),(.022,.055,.075),"steel",.007)
        for z in (-.84,.26):
            d.stud((s*1.198,.72,z),(s,0,0),.012,"alloy")
        for y,o in ((.605,1.225),(.38,1.235)):
            d.block((s*(o-.075),y,-.29),(.17,.022,1.02),"hub",.006)
            for i in range(13):
                d.block((s*(o-.075),y+.017,-.74+i*.075),(.145,.016,.018),"steel",.003)
        for z in (-.79,.21):
            d.tube([(s*1.12,.66,z),(s*1.15,.60,z),(s*1.16,.38,z)],.014,"axle",8)
        # Formed mudguards, thin and open below, on two brackets each.
        for z,e in zip(AXLES,SIDES):
            line = [(z-e*.74,.84),(z-e*.56,1.06),(z-e*.34,1.158),(z+e*.26,1.186),(z+e*.44,1.14)]
            thick = line+[(u,h-.022) for u,h in line[::-1]]
            plate(p,s*.93,.63,thick,"hub")
            for u,h in ((z-e*.40,1.105),(z+e*.20,1.155)):
                d.bar((s*.40,1.03,u),(s*1.10,h-.02,u),.05,.05,"axle",.008)
            for i in range(9):
                u = z-e*.28+e*i*.062
                d.block((s*1.02,1.170+.045*(i*.062)/.6,u),(.40,.012,.018),"steel",.003)
        d.tube([(s*.45,.93,-2.29),(s*.45,1.00,-2.37),(s*.98,1.00,-2.37),(s*.98,.90,-2.29)],.016,"axle",8)
    d.block((0,.89,-2.29),(.99,.24,.05),"hub",.016)
    studs(d,(-.42,.90,-2.317),(.42,.90,-2.317),6,.013,"steel",(0,0,-1))
    # Slewing ring with its bolt circle and grease guard.
    p.pipe((0,1.06,0),(0,1.150,0),.60,"hub",n=48)
    p.pipe((0,1.146,0),(0,1.228,0),.555,"axle",n=48)
    for a,b in circle(28):
        d.stud((a*.577,1.146,b*.577),(0,1,0),.011,"steel")
    # Dozer blade, carried clear of the road on two arms and two rams.
    foot = .30
    face = [(2.05,foot+.598),(2.01,foot+.44),(1.995,foot+.24),(2.03,foot+.08),(2.10,foot),(2.13,foot+.01),
            (2.085,foot+.10),(2.055,foot+.25),(2.07,foot+.43),(2.095,foot+.598)]
    plate(p,0,2.49,face,"axle")
    d.bar((-1.235,foot+.035,2.118),(1.235,foot+.035,2.118),.11,.022,"steel",.004)
    studs(d,(-1.15,foot+.055,2.134),(1.15,foot+.055,2.134),10,.012,"alloy",(0,0,1))
    for x in (-1.235,-.42,.42,1.235):
        plate(d,x,.026,[(2.06,foot+.56),(1.90,foot+.46),(1.87,foot+.17),(2.05,foot+.05)],"hub")
    for s in SIDES:
        d.bar((s*.37,.76,1.55),(s*.42,foot+.20,1.95),.10,.13,"hub",.014)
        d.pipe((s*.30,.77,1.57),(s*.46,.77,1.57),.058,"axle",n=16)
        d.pipe((s*.22,.93,1.60),(s*.22,foot+.52,1.82),.047,"axle",n=16)
        d.pipe((s*.22,foot+.53,1.81),(s*.22,foot+.44,2.00),.025,"silver",n=12)
        d.rounded((s*.66,.90,1.70),(.21,.10,.05),"hub",.012)
        d.rounded((s*.66,.90,1.728),(.18,.075,.014),"red",.006)
    d.block((0,.86,1.70),(1.60,.07,.05),"hub",.012)
    m.hit("Hull",(0,.86,-.29),(2.4,.70,3.95))
    for s,tag in zip(SIDES,"LR"):
        m.hit("Track"+tag,(s*GAUGE,RADIUS,-.29),(.54,2*RADIUS,2.8+2*RADIUS))


def deck(m):
    p,d = m.joint("Cab",CAB),m.joint("Cab_Detail",CAB)
    # Black lower frame. The tail is one swing arc with rolled corners.
    arc = (1.232,1.205,1.14,1.02,.84,.60,.31,0,-.31,-.60,-.84,-1.02,-1.14,-1.205,-1.232)
    def ring(y,r,w,start):
        edge = [(-w,y,start),(w,y,start)]
        for x in arc:
            u = x*w/1.232
            edge.append((u,y,sqrt(r*r-u*u)-max(0,abs(u)-1.03)**2*4.2))
        return edge
    p.rounded((0,1.345,-.14),(2*HALF,.235,2.19),"axle",.036,cut=.09)
    p.sweep([ring(1.228,2.262,1.215,.92),ring(1.262,2.30,1.24,.92),ring(1.46,TAIL,HALF,.92)],"axle")
    for s in SIDES:
        d.block((s*1.247,1.452,.40),(.012,.022,3.0),"hub",.003)
        # Paired square lamps let into the front corners.
        d.rounded((s*.94,1.345,-1.236),(.40,.135,.03),"hub",.012)
        for x in (.85,1.02):
            d.rounded((s*x,1.345,-1.251),(.125,.097,.022),"silver",.01)
            d.rounded((s*x,1.345,-1.262),(.109,.081,.012),"lamp",.007)
        d.pipe((s*.735,1.345,-1.249),(s*.735,1.345,-1.263),.036,"amber",n=14)
    # Yellow counterweight, joined to the engine doors along one vertical seam.
    p.sweep([ring(1.462,TAIL,HALF,1.66),ring(2.10,2.298,HALF,1.66),ring(2.215,2.25,1.222,1.66),
             ring(2.262,2.16,1.17,1.66)],"hull")
    for s in SIDES:
        turn = rotation(y=s*24)
        d.rounded((s*.985,1.62,2.045),(.25,.115,.05),"hub",.016,turn)
        d.rounded((s*.988,1.62,2.066),(.225,.087,.02),"red",.008,turn)
        d.handle((s*.62,2.258,1.95),.13,.055,.013,"steel")
    d.pipe((0,1.50,2.302),(0,1.50,2.322),.055,"axle",n=16)
    d.rounded((0,2.285,2.05),(.12,.09,.09),"hub",.012)
    d.pipe((0,2.292,2.085),(0,2.292,2.11),.028,"axle",cap="optic",n=12)
    p.rounded((0,1.80,1.16),(1.90,.72,1.04),"hub",.05)
    for s in SIDES:
        fore = -.11 if s<0 else .10
        plate(p,s*.985,.516,[(fore,1.462),(1.655,1.462),(1.655,2.262),(.58,2.262),
              (.565,2.10)] if s<0 else [(fore,1.462),(1.655,1.462),(1.655,2.262),(fore,2.262)],"hull")
        cuts = (.60,1.02,1.64) if s<0 else (.12,.62,1.02,1.64)
        for a,b in zip(cuts,cuts[1:]):
            d.rounded((s*1.247,1.855,(a+b)/2),(.014,.77,b-a-.018),"panel",.005)
            for h in (1.55,2.16):
                d.pipe((s*1.258,h-.04,a+.02),(s*1.258,h+.04,a+.02),.011,"hub",n=8)
        # Two mesh intakes one above the other, a latch and the louvred battery door.
        for h in (2.02,1.67):
            d.rounded((s*1.256,h,1.33),(.012,.165,.54),"hub",.005)
            d.block((s*1.263,h,1.33),(.006,.135,.51),"night",.002)
            for i in range(17):
                d.block((s*1.267,h,1.09+i*.03),(.004,.135,.006),"axle",0)
            for i in range(4):
                d.block((s*1.267,h-.051+i*.034,1.33),(.004,.006,.51),"axle",0)
        d.rounded((s*1.258,1.845,1.085),(.012,.075,.095),"steel",.008)
        d.pipe((s*1.262,1.845,1.085),(s*1.272,1.845,1.085),.014,"axle",n=10)
        for i in range(7):
            d.block((s*1.259,1.71+i*.052,.81),(.014,.024,.24),"hub",.004,rotation(z=s*24))
        d.stud((s*1.256,1.53,.92),(s,0,0),.013,"axle")
    # Engine cover: raised black grille box, exhaust elbow and hand rail.
    p.rounded((0,2.285,1.16),(2.40,.05,1.02),"hull",.014)
    p.rounded((-.16,2.375,1.16),(1.36,.15,.92),"axle",.026,cut=.05)
    for s in SIDES:
        for i in range(13):
            d.block((-.16+s*.683,2.385,.79+i*.061),(.012,.078,.024),"night",.004)
    for i in range(12):
        d.block((-.16,2.454,.775+i*.07),(1.16,.018,.032),"hub",.005,rotation(x=-15))
    d.tube([(.36,2.43,1.34),(.36,2.53,1.34),(.36,2.585,1.375),(.36,2.605,1.45)],.043,"coal",16)
    d.pipe((.36,2.598,1.425),(.36,2.612,1.48),.047,"alloy",cap="night",n=16)
    d.tube([(1.12,2.30,.72),(1.12,2.44,.72),(1.12,2.44,1.52),(1.12,2.30,1.52)],.014,"axle",8)
    # Fuel and oil tanks ahead of the pump bay, stepped down to the tool box.
    p.rounded((.845,1.86,-.17),(.735,.80,.55),"hull",.045)
    d.rounded((.86,2.268,-.17),(.56,.022,.40),"grip",.008)
    d.pipe((1.02,2.27,-.28),(1.02,2.325,-.28),.066,"axle",n=16)
    d.handle((1.02,2.322,-.28),.09,.026,.009,"alloy")
    p.rounded((.845,1.655,-.79),(.735,.39,.70),"panel",.035)
    d.rounded((.845,1.857,-.79),(.64,.020,.60),"grip",.007)
    for z in (-1.0,-.60):
        d.block((1.219,1.79,z),(.018,.09,.04),"hub",.006)
    # Two hoops beside the steps and the mirror on the forward one.
    for y,z0,z1 in ((2.22,-1.19,-.98),(2.83,-.58,-.02)):
        d.tube([(1.21,1.47,z0),(1.21,y-.06,z0),(1.21,y,z0+.05),(1.21,y,z1-.05),(1.21,y-.06,z1),
                (1.21,1.88 if z0<-1 else 2.27,z1)],.016,"axle",8)
    d.pipe((1.21,1.98,-1.19),(1.21,1.98,-.98),.012,"axle",n=8)
    d.bar((1.21,2.08,-1.19),(1.30,2.12,-1.25),.022,.022,"axle")
    d.rounded((1.32,2.13,-1.25),(.15,.25,.045),"hub",.018,rotation(y=20))
    d.rounded((1.325,2.13,-1.224),(.125,.22,.012),"steel",.006,rotation(y=20))
    # Hose bundle where the boom's lines leave the swivel.
    for i in range(6):
        x = X-.13+i*.052
        d.tube([(x,1.47,-.74),(x,1.66,-.80),(x,1.80,-.70),(x,1.80,-.48)],.016,"coal",8)
        d.pipe((x,1.455,-.74),(x,1.50,-.748),.022,"steel",n=6)
    m.hit("Engine",(0,1.75,1.35),(2.45,1.04,1.90))


def cab(m):
    p,d = m.parts["Cab"],m.parts["Cab_Detail"]
    x,w,floor = -.755,.96,1.48
    upper = [(-1.01,2.135),(-.215,2.135),(-.215,2.93),(-.80,2.965),(-.885,2.87)]
    lower = [(-1.055,1.905),(-.93,1.80),(-.885,1.60),(-.47,1.60),(-.275,1.80),(-.215,1.84),(-.215,2.085),(-1.055,2.085)]
    rear = [(-.08,1.945),(.375,2.225),(.325,2.965),(-.075,2.985)]
    shell(p,m.joint("Cab_Glass",CAB),x,w,
          [(-1.20,1.465),(-.13,1.465),(.555,2.085),(.545,3.02),(.455,3.135),(-.86,3.105),(-.965,3.01),(-1.175,1.95)],
          (upper,lower,rear),{2:(.1,.24,.88),6:(.06,.05,1.02),7:(.06,.10,.42)},"hull")
    cockpit(d,x,floor,-.10,-1.17)
    p.rounded((x,3.148,-.205),(.985,.075,1.44),"hull",.03,cut=.07)
    d.rounded((x,3.190,-.33),(.62,.018,.66),"glass",.006,cut=.05)
    for s in SIDES:
        u = x+s*(w/2+.004)
        for pane in (upper,lower,rear):
            d.tube([(u,h,z) for z,h in pane+pane[:1]],.012,"hub",7)
        # Door leaf, hinges and handle.
        d.tube([(u+s*.004,h,z) for z,h in [(-1.095,1.545),(-.19,1.545),(-.15,1.60),(-.15,2.99),(-.83,3.02),(-.92,2.94),(-1.095,2.04),(-1.095,1.545)]],
               .008,"hub",6)
        for h in (1.70,2.80):
            d.pipe((u+s*.012,h-.055,-.135),(u+s*.012,h+.055,-.135),.017,"hub",n=10)
        d.block((u+s*.012,2.02,-.965),(.024,.05,.12),"alloy",.009)
        d.tube([(u+s*.012,2.20,-1.075),(u+s*.05,2.20,-1.085),(u+s*.05,2.72,-.985),(u+s*.012,2.72,-.975)],.012,"steel",8)
        a = x+s*.33
        d.block((a,3.185,-.915),(.045,.07,.05),"hub",.008)
        d.rounded((a,3.245,-.935),(.135,.105,.08),"axle",.014)
        d.rounded((a,3.245,-.979),(.112,.082,.013),"lamp",.006)
    # Split windscreen: the bar at the seam, a wiper and its motor.
    d.bar((x-.42,1.945,-1.187),(x+.42,1.945,-1.187),.045,.035,"hub")
    d.pipe((x+.30,1.985,-1.18),(x+.30,1.985,-1.215),.028,"hub",n=12)
    d.bar((x+.30,1.99,-1.210),(x+.12,2.52,-1.105),.014,.014,"axle")
    d.bar((x+.21,2.17,-1.172),(x-.02,2.80,-1.045),.015,.018,"rubber")
    # Mirror on the driver's door pillar, beacon and aerial at the rear roof edge.
    d.tube([(x-.475,2.62,-1.05),(x-.56,2.64,-1.14),(x-.56,2.80,-1.13)],.011,"axle",8)
    d.rounded((x-.565,2.68,-1.155),(.15,.27,.045),"hub",.018,rotation(y=-18))
    d.rounded((x-.57,2.68,-1.128),(.125,.24,.012),"steel",.006,rotation(y=-18))
    d.pipe((x+.30,3.18,.37),(x+.30,3.23,.37),.054,"hub",n=16)
    d.pipe((x+.30,3.225,.37),(x+.30,3.335,.37),.047,"amber",tip=.040,n=16)
    d.pipe((x-.36,3.18,.42),(x-.36,3.60,.47),.006,"axle",tip=.003,n=6)
    m.joint("SeatDriver",(x,floor+SEAT,-.10))
    m.joint("CabLight",(x-.33,3.245,-.985))
    m.hit("Cab",(x,2.32,-.32),(w,1.72,1.76))


def boom(m):
    base = m.parts["Cab"]
    p,d = m.joint("Boom",BOOM),m.joint("Boom_Detail",BOOM)
    f = BOOM[2]
    for s in SIDES:
        plate(base,X+s*.215,.05,[(-.80,1.45),(f+.32,1.45),(f+.17,1.74),(f-.02,1.80),(f-.20,1.72),(-.56,1.56),(-.78,1.53)],"hub")
    hinge(base,*BOOM,.52,.092)
    hinge(base,X,LIFT[0][1],LIFT[0][2],.66,.062)
    # One-piece gooseneck read off the drawing: foot, broad knee, tapering nose.
    outline = [(f+.13,1.60),(f+.115,1.78),(-.62,2.32),(-1.16,2.94),(-1.42,3.14),(-1.72,3.25),(-2.05,3.265),(-2.42,3.20),
               (-4.05,2.83),(-4.45,2.71),(-4.63,2.70),(-4.75,2.62),(-4.73,2.49),(-4.55,2.46),(-4.17,2.475),
               (-2.68,2.705),(-2.32,2.745),(-1.98,2.735),(-1.70,2.67),(-1.42,2.53),(-1.10,2.22),(f-.12,1.535)]
    plate(p,X,.34,outline,"hull")
    for s in SIDES:
        u = X+s*.175
        # Cast ends, welded doubler round the lift pin and the two seams.
        plate(p,u,.045,[(-4.20,2.49),(-4.16,2.80),(-4.62,2.715),(-4.77,2.62),(-4.74,2.475),(-4.55,2.44)],"armor")
        d.ring((u+s*.012,LIFT[1][1],LIFT[1][2]),.150,.010,"weld",rotation(z=90),28)
        for line in (outline[2:9],outline[14:21]):
            d.tube([(X+s*.168,y,z) for z,y in line],.009,"weld")
        for i in range(2):
            x = X+s*(.095+.042*i)
            path = [(x,1.86,-.30),(x,2.42,-.74),(x,3.00,-1.23),(x,3.20,-1.47),(x,3.305,-1.74),(x,3.32,-2.06),(x,3.25,-2.44),(x,2.90,-4.0)]
            d.tube(path,.0115,"alloy",8)
            d.tube([(x,2.90,-4.0),(u+s*.02,2.88,-4.12),(u+s*.08,2.76,-4.30),(u+s*.09,2.52,-4.46),(u+s*.08,2.36,-4.42),(u+s*.045,2.28,-4.33)],.015,"coal",8)
        for z,y in ((-.95,2.735),(-1.95,3.30),(-2.75,3.165),(-3.35,3.03),(-3.90,2.905)):
            d.block((X+s*.115,y,z),(.10,.055,.042),"armor",.008)
            d.stud((X+s*.115,y+.027,z),(0,1,0),.009,"alloy")
        plate(d,X+s*.07,.035,[(-2.62,3.14),(-2.27,3.22),(-2.36,3.34),(-2.50,3.345)],"armor")
    d.block((X-.205,3.02,-2.10),(.07,.05,.06),"hub",.01)
    d.rounded((X-.225,3.075,-2.14),(.115,.095,.065),"axle",.011)
    d.rounded((X-.225,3.075,-2.176),(.096,.075,.012),"lamp",.005)
    hinge(p,*STICK,.47,.080,"armor")
    hinge(p,*LIFT[1],.68,.074,"armor")
    hinge(p,*REACH[0],.20,.062,"armor")
    m.hit("Boom",(X,2.55,-2.45),(.46,1.75,4.6))


def stick(m):
    p,d = m.joint("Stick",STICK),m.joint("Stick_Detail",STICK)
    z = BUCKET[2]
    outline = [(-5.36,2.73),(-5.345,2.83),(-5.27,2.875),(-5.19,2.82),(-4.93,2.68),(-4.62,2.70),(-4.44,2.60),(-3.62,1.87),
               (-3.44,1.66),(z+.055,1.325),(z+.095,1.24),(z+.05,1.155),(z-.06,1.145),(-3.40,1.29),(-4.72,2.08),(-4.92,2.09),
               (-5.03,2.17),(-5.375,2.50)]
    plate(p,X,.25,outline,"hull")
    for s in SIDES:
        u = X+s*.130
        plate(d,u,.018,[(-5.30,2.55),(-4.98,2.62),(-4.66,2.66),(-4.44,2.56),(-4.28,2.38),(-4.70,2.15),(-4.98,2.20)],"armor")
        for line in (outline[5:9],outline[12:16]):
            d.tube([(X+s*.125,h,a) for a,h in line],.008,"weld")
        d.tube([(u+s*.02,2.29,-4.34),(u+s*.02,2.05,-4.12),(u+s*.02,1.62,-3.60),(u+s*.03,1.46,-3.42)],.012,"alloy",8)
        d.block((u+s*.022,1.94,-4.01),(.04,.085,.06),"steel",.008)
        for a,h in ((-4.20,2.13),(-3.78,1.78)):
            d.block((u+s*.012,h,a),(.03,.045,.06),"armor",.006,rotation(x=40))
        d.tube([(u,2.20,-4.55),(u+s*.06,2.24,-4.72),(u+s*.075,2.24,-4.86),(u+s*.05,2.20,-4.93)],.014,"coal",8)
        plate(d,u,.026,[(z-.34,1.42),(z-.04,1.15),(z+.08,1.22),(z-.24,1.52)],"armor")
    hinge(p,*REACH[1],.30,.066,"armor")
    hinge(p,*CURL[0],.33,.062,"armor")
    hinge(p,*BUCKET,.42,.078,"armor")
    m.hit("Stick",(X,2.0,(FRONT+z)/2),(.34,1.72,z-FRONT))


def bucket(m):
    p,d = m.joint("Bucket",BUCKET),m.joint("Bucket_Detail",BUCKET)
    half = .51
    # Outer skin from the hinge round the heel to the lip, carried with its mouth up.
    outer = [(-3.02,1.20),(-3.085,1.06),(-3.055,.86),(-2.90,.69),(-2.64,.585),(-2.36,.60),(-2.15,.76),(-2.055,1.03),(-1.975,1.33),(-1.93,1.45)]
    inner = [(-1.975,1.465),(-2.02,1.34),(-2.10,1.05),(-2.19,.80),(-2.38,.65),(-2.63,.635),(-2.865,.73),(-3.005,.88),(-3.03,1.05),(-2.975,1.18)]
    plate(p,X,2*half,outer+inner,"bucket")
    mouth = [(-2.09,1.475),(-2.31,1.385),(-2.60,1.27),(-2.88,1.23)]
    for s in SIDES:
        u = X+s*half
        plate(p,u,.034,outer+mouth,"bucket")
        d.tube([(u+s*.014,y,z) for z,y in outer[-1:]+mouth],.017,"steel",7)
        # Bolted side cutter and the pressed rib of the photograph.
        plate(d,u+s*.026,.026,[(-2.12,1.10),(-2.02,1.38),(-1.95,1.475),(-2.12,1.50),(-2.25,1.42),(-2.27,1.22)],"steel")
        for z,y in ((-2.16,1.20),(-2.08,1.24),(-2.13,1.35),(-2.05,1.38)):
            d.stud((u+s*.039,y,z),(s,0,0),.017,"alloy")
        plate(d,u+s*.022,.018,[(-2.62,.66),(-2.54,.64),(-2.62,1.13),(-2.71,1.12)],"alloy")
        # Hinge ears. The upper hole takes the arm, the lower one the bucket ram.
        plate(p,X+s*.170,.05,[(-2.96,1.30),(-3.07,1.325),(-3.13,1.24),(-3.20,.88),(-3.135,.775),(-3.02,.78),(-2.78,.665),(-2.78,.80),(-2.94,1.02)],"hub")
        for q,r in ((BUCKET,.082),(CURL[1],.066)):
            d.ring((X+s*.197,q[1],q[2]),r,.010,"steel",rotation(z=90),20)
    hinge(p,*CURL[1],.42,.056)
    for x in (-.32,0,.32):
        for a,b in zip(outer[2:8],outer[3:9]):
            d.bar((X+x,a[1],a[0]),(X+x,b[1],b[0]),.085,.026,"alloy",.004)
    # Lip and five points on their adapters. The points end at the tooth contact.
    lip = Vector((0,CUT[1]-1.45,CUT[2]+1.95)).normalized()
    up = Vector((0,lip.z,-lip.y))
    root = Vector((X,1.45,-1.95))
    def section(x,w,rows):
        """A wedge along the lip: (distance, thickness) rows."""
        p.sweep([[root+Vector((x+e*w/2,0,0))+lip*t+up*(v*h/2) for e,v in ((-1,-1),(1,-1),(1,1),(-1,1))]
                 for t,h in rows][::-1],"steel")
    section(0,2*half+.03,((-.075,.045),(.035,.045),(.062,.014)))
    reach = (Vector(CUT)-root).length
    for i in range(-2,3):
        section(i*.232,.088,((-.09,.085),(.05,.095),(.075,.078)))
        section(i*.232,.070,((.070,.070),(.15,.052),(reach,.016)))
        d.pipe((X+i*.232-.05,*(root+lip*.045).yz),(X+i*.232+.05,*(root+lip*.045).yz),.014,"alloy",n=8)
    m.joint("Teeth",CUT)
    m.hit("Bucket",(X,1.12,-2.50),(1.06,1.10,1.34))


def sy155w():
    m = Assembly("ChinaMole",dict(hull="55593f",armor="4d523c",panel="575b44",weld="4f5341",hub="464934",axle="32322c",
                 steel="6b6456",alloy="4d483f",bucket="2f2e2a",grip="4b4940",rim="3d3c37"),screen=(1.24,1.23,2.31,1),spray=.97)
    m.joint("Detail")
    undercarriage(m)
    deck(m)
    cab(m)
    boom(m)
    stick(m)
    bucket(m)
    cylinder(m,"Lift",LIFT,.105,1.19,1.10,.262)
    cylinder(m,"Reach",REACH,.115,1.52,1.42)
    cylinder(m,"Curl",CURL,.100,1.31,1.13)
    breach(m,(-.20,2.41,1.16),.33)
    debris(m,1.3,2.1)
    assert abs((Vector(STICK)-Vector(BOOM)).length-4.6)<.001
    assert abs((Vector(BUCKET)-Vector(STICK)).length-2.1)<.001
    assert abs(max(abs(v[0]) for tag in ("Wheel00","Wheel11") for v in m.parts[tag].verts)-HALF)<.012
    assert abs(max(v[2] for v in m.parts["Cab"].verts)-TAIL)<.002
    assert abs(min(v[2] for v in m.parts["Stick"].verts)-FRONT)<.02
    assert abs(TAIL-FRONT-7.69)<.001
    for tag in ("Wheel00","Wheel11"):
        w = m.parts[tag]
        assert abs(max((Vector(v)-w.pivot).yz.length for v in w.verts)-RADIUS)<.001
    return m


def master():
    # Shared finish coordinates are x, forward and up.
    sy155w().build(service=.82,dust=.64,fuel=[(1.02,.28,2.32)],
                  wear=[((-.755,.90,1.50),(2.47,2.61,4.14)),((X,-CUT[2],1.4),(1.31,1.83,2.16)),
                        ((.845,.79,1.86),(3.25,3.41,6.12))],
                  exhaust=((.36,-1.48,2.605),(3.37,3.46,4.)))


if __name__=="__main__":
    master()
