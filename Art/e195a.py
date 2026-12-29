"""UMG E195A, excavator on the KamAZ-43118-50 truck, RivalMole. Field metres, nose at -Z.

The maker's catalogue gives 8.550 x 2.550 x 3.990 m on the road, 3.030 m over
the driver's cab, 0.8 cubic metres and 8.080 m reach on the ground. The truck
is the one kamaz43118.py builds, here with the day cab and without its bed.
https://umg-sdm.com/upload/uf/105/kolesnye-ekskavatory-_web_.pdf#page=5

Stations come from the scale drawing on that page, through `at`. Upper
structure, supports, guards, tanks and hoses follow the maker's photographs.
https://umg-sdm.com/upload/iblock/9b6/ok52wpr4lb9hb7x0gast10gvm40a5vm6/E195A_1.jpg
https://umg-sdm.com/upload/iblock/049/f0bugrdajh4mswxri86io2o6l1as1108/E195A_2.jpg
https://umg-sdm.com/upload/iblock/273/4hji1la9s2kllszekn8814yqlzxtyscc/E195A_3.jpg
https://umg-sdm.com/upload/iblock/7f5/nnadkyjz5gvgpvrgs3nwybl29595ovnx/E195A_4.jpg
https://umg-sdm.com/upload/iblock/419/2vucyv4dy0yyejvye51i1utgu9omflaj/E195A_5.jpg

Boom foot and lift foot stand behind the operator's cab in the drawing and are
photo estimates, as are all widths but the overall one. The bucket ram uses a
direct ear in place of the rocker and link. The boom rests on its road post.

The civil E195A stands in for the army's EOV-3522 and EOV-3523 on KamAZ trucks.
Pictures of those show truck, house and arm in one plain green, so the paint is
that of the army's Ural-4320 here.
http://uncle-vova.com/card/jeov-3521-ea-16-gidravlicheskij-jekskavator-na-shassi-kamaz-43118/
"""
from math import sqrt

import kamaz43118
from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from diggercab import SEAT, cockpit, cylinder, hinge, plate, shell
from kamaz43118 import END, frame, sleeper, wheel
from machines import studs


def at(px,py):
    """Length and height of a point on the maker's drawing: 1602 px for 8.55 m, the bumper at 114."""
    return -END+(px-114)*8.55/1602,(951-py)*8.55/1602


def line(*points):
    return [at(*q) for q in points]


def pin(px,py):
    z,y = at(px,py)
    return X,y,z


TAILEND = 8.55-END
X, HALF = .06,1.255
SLEW = at(1310,0)[0]
CAB = (0,1.729,SLEW)
TAIL = at(1706,0)[0]-SLEW
BOOM = (X,2.08,1.70)
STICK, BUCKET, CUT = pin(347,279),pin(731,392),pin(1003,582)
LIFT = ((X,1.86,1.20),pin(945,266))
REACH = (pin(772,242),pin(232,232))
CURL = (pin(380,378),pin(738,462))


def day_cab(m):
    """The truck's cab without the bunk: what stands behind the doors draws up to the short rear wall."""
    sleeper(m)
    door,rear,wall = -2.93,-2.08,-2.61
    for part in m.parts.values():
        part.verts[:] = [Vector((x,y if y<2.9 else 2.9+(y-2.9)*.55,
                                 z if z<door else door+(z-door)*(wall-door)/(rear-door)))
                         if z<rear+.2 else Vector((x,y,z)) for x,y,z in map(Vector,part.verts)]


    # The digging crew sits in the turning cab. This marks the seat behind the wheel for the road.
    m.joint("SeatRoad",m.parts.pop("SeatDriver").pivot)
    del m.parts["SeatCabR"]
    hull = m.group.objects["HitHull"]
    front = hull.location.y+hull.scale.y/2
    hull.scale.y = front+wall
    hull.location.y = (front-wall)/2


def truck(m):
    p,d = m.body,m.parts["Detail"]
    # Spare wheel upright behind the cab, on the right, in its hoop carrier.
    start = len(d.verts)
    wheel(d,1,spare=True)
    d.verts[start:] = [Vector((.62,2.01,-1.85))+rotation(y=90)@Vector(v) for v in d.verts[start:]]
    for x in (.36,.88):
        d.bar((x,1.16,-1.60),(x,2.42,-1.60),.07,.05,"locker",.008)
    d.bar((.36,2.30,-1.60),(.88,2.30,-1.60),.06,.05,"locker",.008)
    d.bar((.36,1.36,-1.62),(.88,1.36,-1.62),.20,.05,"locker",.008)
    d.pipe((.62,2.01,-1.70),(.62,2.01,-1.59),.10,"locker",cap="steel",n=16)
    # Intake: drum filter outboard of the spare, ribbed stack on the left.
    d.pipe((.70,1.80,-2.36),(1.17,1.80,-2.36),.205,"trim",n=28)
    d.pipe((1.10,1.80,-2.36),(1.135,1.80,-2.36),.216,"locker",n=28)
    d.pipe((1.165,1.80,-2.36),(1.185,1.80,-2.36),.18,"seal",n=28)
    d.pipe((1.18,1.80,-2.36),(1.187,1.80,-2.36),.05,"lens",n=3)
    for s in SIDES:
        d.rounded((s*1.02,2.55,-2.45),(.22,.62,.21),"seal",.05)
        for i in range(8):
            d.block((s*1.133,2.31+i*.068,-2.45),(.012,.03,.15),"trim",.004)
        d.pipe((s*.98,1.50,-2.46),(s*1.01,2.26,-2.45),.075,"seal",n=16)
    d.tube([(-.98,1.50,-2.46),(-.96,1.30,-2.42),(-.80,1.16,-2.30),(-.60,1.10,-2.20)],.082,"silver",14)
    for z in (-2.42,-2.33):
        d.ring((-.90,1.24,z),.088,.007,"steel",rotation(x=40),18)
    d.pipe((-1.08,1.02,-2.18),(-1.08,1.34,-2.18),.062,"lens",n=18)
    d.pipe((-1.08,1.34,-2.18),(-1.08,1.39,-2.18),.067,"locker",n=18)
    # Fuel tanks on both sides, strapped twice; batteries in the ribbed box.
    for s in SIDES:
        p.rounded((s*.89,.895,-1.12),(.60,.56,.78),"chassis" if s>0 else "trim",.10,cut=.09)
        for z in (-1.32,-.92):
            for a,b in (((s*1.196,.66,z),(s*1.196,1.13,z)),((s*1.11,1.181,z),(s*.62,1.181,z)),((s*1.11,.609,z),(s*.62,.609,z))):
                d.bar(a,b,.045,.012,"silver",.003)
        for i in range(6):
            d.bar((s*1.193,.72,-1.42+i*.07+(.05 if i>2 else 0)),(s*1.193,1.08,-1.36+i*.07+(.05 if i>2 else 0)),.012,.008,"alloy",.002)
        d.pipe((s*.98,1.17,-1.12),(s*.98,1.235,-1.12),.062,"locker" if s<0 else "blue",n=18)
        p.rounded((s*.90,.89,-1.79),(.56,.50,.46),"trim" if s>0 else "silver",.035)
        for i in range(7):
            if s>0:
                d.block((1.186,.89,-1.97+i*.06),(.022,.42,.028),"locker",.009)
        d.bar((s*.42,.80,-1.79),(s*1.0,.63,-1.79),.07,.05,"alloy",.008)
        d.block((s*1.055,.80,-2.17),(.40,.66,.030),"rubber",.010)
        plate(d,s*1.05,.36,line((445,672),(470,690),(500,745),(508,800),(498,800),(488,748),(460,700),(440,682)),"trim")
        d.block((s*1.215,1.03,-2.10),(.022,.085,.045),"amber",.006)
    d.pipe((-.80,.98,-.23),(-.80,.98,.16),.125,"locker",cap="alloy",n=20)
    d.pipe((-.80,.69,-.23),(-.80,.69,.16),.125,"locker",cap="alloy",n=20)
    for z in (-.16,.08):
        d.bar((-.68,1.16,z),(-.68,.56,z),.05,.018,"steel",.004)


def supports(m):
    """Subframe, decking, the four folded legs and the tail."""
    p,d = m.body,m.parts["Detail"]
    top = at(0,664)[1]
    for s in SIDES:
        plate(p,s*.46,.06,line((800,664),(1553,664),(1575,700),(1575,730),(800,730)),"chassis")
        # Longitudinal shelf over the wheels, turned down at each end.
        shelf = line((955,706),(1008,668),(1385,668),(1442,706),(1438,712),(1383,675),(1010,675),(960,712))
        plate(p,s*.90,.70,shelf,"alloy")
        for i in range(22):
            d.block((s*.93,top-.004,.62+i*.086),(.56,.010,.022),"steel",.002)
        d.bar((s*1.245,at(0,672)[1],.52),(s*1.245,at(0,672)[1],2.52),.03,.05,"chassis",.005)
        for z in (.60,2.42):
            d.rounded((s*1.258,at(0,672)[1],z),(.026,.05,.10),"amber",.008)
        for px in (1024,1194,1366):
            z = at(px,0)[0]
            plate(d,s*.80,.55,[(z-.045,1.19),(z+.045,1.19),(z+.045,1.49),(z-.045,1.49)],"chassis")
        for a,b,c,e in ((772,878,805,848),(1447,1553,1475,1528)):
            z0,z1,z2,z3 = at(a,0)[0],at(b,0)[0],at(c,0)[0],at(e,0)[0]
            mid = (z2+z3)/2
            # Cross beam, then the leg folded up against its bent cheek plate.
            p.block((0,1.42,mid),(1.60,.25,z3-z2+.04),"chassis",.012)
            p.sweep([[(s*x,y,z) for x,y in ((.62,1.55),(1.01,1.55),(1.265,1.30),(1.235,1.27),(.99,1.42),(.62,1.42))[::s]]
                     for z in (z0,z1)],"locker")
            p.rounded((s*1.135,.95,mid),(.20,.90,z3-z2),"locker",.012)
            for z in (z2-.02,z3+.02):
                plate(d,s*1.02,.36,[(z-.012,.47),(z+.012,.47),(z+.012,.62),(z-.012,.62)],"chassis")
                d.sweep([[(s*x,y,u) for x,y in ((1.24,.46),(1.24,1.30),(1.05,1.30),(.80,.92),(.80,.62),(1.0,.46))[::s]] for u in (z+.010,z-.010)],"chassis")
            d.pipe((s*1.14,.50,z2-.06),(s*1.14,.50,z3+.06),.052,"alloy",cap="steel",n=18)
            d.pipe((s*.86,.70,z2-.05),(s*.86,.70,z3+.05),.040,"alloy",cap="steel",n=16)
            d.pipe((s*.72,1.28,mid),(s*.84,.78,mid),.058,"trim",n=18)
            d.pipe((s*.84,.78,mid),(s*.86,.70,mid),.030,"silver",n=12)
            for z in (z0+.07,z1-.07):
                for x,y in ((1.075,1.487),(1.195,1.37)):
                    d.stud((s*x,y+.003,z),(s*.7,.7,0),.022,"steel")
    # Slewing ring on the subframe.
    p.pipe((0,1.42,SLEW),(0,1.60,SLEW),.70,"chassis",n=48)
    p.pipe((0,1.59,SLEW),(0,1.735,SLEW),.63,"locker",n=48)
    for a,b in circle(28):
        d.stud((a*.665,1.60,SLEW+b*.665),(0,1,0),.013,"steel")
    # Post that carries the folded arm on the road, with its padded saddle.
    z = at(683,0)[0]
    p.block((X,1.95,z),(.14,1.62,.10),"locker",.012)
    d.block((X,2.765,z),(.40,.045,.13),"locker",.010)
    d.block((X,2.795,z),(.36,.030,.12),"rubber",.008)
    for s in SIDES:
        d.bar((X+s*.40,1.20,z),(X+s*.05,1.62,z),.05,.05,"locker",.008)
        # Tail of the truck frame, lamp boxes, underrun bar.
        p.block((s*.387,1.045,(3.88+TAILEND-.11)/2),(.10,.26,TAILEND-.11-3.88),"chassis",.010)
        d.bar((s*.42,.98,3.95),(s*.95,.86,4.06),.06,.05,"locker",.008)
        d.rounded((s*.90,.80,4.09),(.46,.20,.12),"trim",.015)
        for x,tile in ((.74,"lens"),(.86,"red"),(.95,"amber"),(1.05,"red")):
            d.rounded((s*x,.80,4.155),(.10,.135,.022),tile,.008)
        d.bar((s*1.02,.62,at(1528,0)[0]),(s*1.02,.56,4.14),.075,.075,"trim",.008)
        for i in range(3):
            d.bar((s*(.80+i*.075),.523,4.179),(s*(.835+i*.075),.597,4.179),.030,.004,"white",.0)
    d.bar((-1.05,.56,4.14),(1.05,.56,4.14),.075,.075,"trim",.008)
    p.block((0,1.045,TAILEND-.13),(.87,.26,.09),"chassis",.010)
    d.block((0,1.06,TAILEND-.08),(.30,.19,.03),"alloy",.008)
    d.pipe((0,1.06,TAILEND-.09),(0,1.06,TAILEND-.012),.045,"steel",n=14)
    d.ring((0,1.045,TAILEND-.045),.040,.013,"steel",rotation(z=90),18)
    studs(d,(-.36,.98,TAILEND-.086),(.36,.98,TAILEND-.086),6,.012,"steel",(0,0,1))
    m.joint("TailLight",(.86,.80,4.17))


def plan(y,rear,w,front):
    """One level of the engine cover: straight sides and a tail on the swing arc."""
    r = rear-SLEW
    edge = [(-w,y,front),(w,y,front)]
    for i in range(17):
        u = 1-i/8
        x = w*(abs(u)**.72)*(1 if u>0 else -1)
        z = SLEW+sqrt(max(0,r*r-x*x))-max(0,abs(x)/w-.80)**2*2.6*r*.30
        edge.append((x,y,z))
    return edge


def house(m):
    p,d = m.joint("Cab",CAB),m.joint("Cab_Detail",CAB)
    rear = SLEW+TAIL
    # Dark frame and ballast, the ballast undercut toward the middle of the tail.
    p.rounded((0,1.832,1.93),(2*HALF,.197,2.0),"dark",.024,cut=.12)
    p.sweep([plan(1.735,rear-.06,HALF-.05,2.80),plan(1.80,rear-.012,HALF,2.80),plan(2.023,rear,HALF,2.80)],"dark")
    levels = ((2.026,.003,1.25),(2.20,.012,1.25),(2.34,.055,1.246),(2.44,.115,1.222),(2.52,.195,1.17),
              (2.58,.30,1.09),(2.63,.44,.98),(2.665,.62,.84),(2.69,.86,.66))
    p.sweep([plan(y,rear-back,w,2.40) for y,back,w in levels],"hull")
    # Rounded cover over the tanks, from the lamp step up to the engine bay.
    rows = []
    for z,top,out in ((.99,2.10,1.18),(1.02,2.23,1.215),(1.12,2.36,1.235),(1.30,2.47,1.246),(1.55,2.55,1.25),(1.95,2.61,1.25),(2.42,2.64,1.25)):
        roll = .24*min(1,(top-1.93)/.55)
        rows.append([(.40,1.93,z),(out,1.93,z),(out,top-roll,z),(out-.03,top-roll*.55,z),(out-.10,top-roll*.22,z),
                     (out-.24,top-.012,z),(out-.42,top,z),(.44,top,z),(.40,top-.04,z)])
    p.sweep(rows[::-1],"hull")
    # Grey swash that divides the covers.
    for s in SIDES:
        band = ([(2.385,2.03),(3.42,2.03),(3.08,2.06),(2.86,2.13),(2.71,2.25),(2.64,2.42),(2.385,2.42)] if s<0 else
                [(1.62,2.03),(3.42,2.03),(3.08,2.06),(2.86,2.13),(2.71,2.25),(2.64,2.42),(2.42,2.42),(2.34,2.24),(2.17,2.12),(1.92,2.055)])
        plate(d,s*1.252,.016,band,"dark")
        # Three groups of slots, deep behind formed lips.
        for z,h,w in ((2.92,2.36,.24),(3.21,2.37,.24),(3.53,2.38,.30)):
            for i in range(3):
                u = 1.240
                d.rounded((s*u,h-.062*i,z),(.030,.034,w),"night",.008)
                d.rounded((s*(u+.008),h+.026-.062*i,z),(.034,.014,w+.018),"panel",.005)
        d.rounded((s*1.09,2.17,3.80),(.10,.13,.17),"red",.02,rotation(y=-s*38))
        d.block((s*1.249,1.98,1.9),(.014,.02,1.9),"trim",.004)
        d.rounded((s*(1.0 if s>0 else .92),1.835,.925),(.27,.125,.03),"trim",.012)
        d.rounded((s*(1.0 if s>0 else .92),1.835,.908),(.235,.10,.02),"lamp",.010)
    d.rounded((1.256,2.27,1.42),(.02,.05,.20),"trim",.010)
    d.tube([(1.255,2.27,1.33),(1.285,2.27,1.35),(1.285,2.27,1.49),(1.255,2.27,1.51)],.011,"seal",8)
    d.tube([(-.14,2.30,rear-.028),(-.14,2.315,rear+.02),(.14,2.315,rear+.02),(.14,2.30,rear-.028)],.014,"seal",8)
    for x in (-.45,0,.45):
        d.tube([(x,2.692,2.70),(x,2.695,3.35),(x*.97,2.645,3.72),(x*.94,2.53,3.98)],.010,"panel",6)
    d.pipe((-.34,2.66,3.62),(-.34,2.78,3.62),.050,"steel",n=16)
    d.tube([(-.34,2.77,3.62),(-.34,2.84,3.63),(-.34,2.90,3.69)],.046,"coal",16)
    d.tube([(-.70,2.68,2.55),(-.70,2.83,2.55),(-.70,2.87,2.59),(-.70,2.87,2.66)],.010,"alloy",8)
    # Pump bay behind the arm, hoses curving over to the boom.
    p.block((.05,2.18,2.22),(1.0,.52,.40),"locker",.02)
    for i in range(5):
        x = X-.13+i*.065
        d.tube([(x,2.42,2.12),(x,2.60,2.10),(x,2.76,1.99),(x,2.79,1.86),(x,2.74,1.70)],.021,"rubber",9)
        d.pipe((x,2.40,2.12),(x,2.47,2.115),.027,"steel",n=6)
    m.hit("Bed",(0,2.20,3.25),(2.45,.94,1.90))


def cab(m):
    p,d = m.parts["Cab"],m.parts["Cab_Detail"]
    x,w,floor = -.765,.96,1.95
    door = line((1068,560),(1050,520),(1042,488),(1046,430),(1062,362),(1086,315),(1112,304),(1222,297),(1222,470),(1165,482),(1118,512),(1090,552))
    rear = line((1236,466),(1236,297),(1312,303),(1330,348),(1341,400),(1343,452),(1290,456))
    shell(p,m.joint("Cab_Glass",CAB),x,w,
          line((1092,588),(1050,570),(1027,530),(1013,488),(1018,436),(1035,368),(1062,310),(1105,293),(1230,284),(1322,293),(1343,350),(1356,440),(1358,588)),
          (door,rear),{1:(.07,.03,9),2:(.07,.03,9),3:(.07,.02,9),4:(.07,.02,9),5:(.07,.02,9),10:(.08,.05,9),9:(.08,.02,.28)},"hull")
    cockpit(d,x,floor,1.72,.70)
    guard = line((1040,566),(1019,530),(1004,488),(1009,434),(1026,366),(1053,306),(1100,286))
    for i in range(7):
        # Curved bars of the windscreen guard, on two frames hinged at the roof.
        u = x-.40+i*.80/6
        d.tube([(u,y,z) for z,y in guard],.0135 if 0<i<6 else .020,"seal",8)
    for z,y in guard[1:-1]:
        d.bar((x-.42,y,z-.012),(x+.42,y,z-.012),.022,.012,"seal",.003)
    for s in SIDES:
        u = x+s*(w/2+.004)
        for pane in (door,rear):
            d.tube([(u,y,z) for z,y in pane+pane[:1]],.012,"rubber",7)
        d.tube([(u+s*.003,y,z) for z,y in line((1229,584),(1229,290))],.007,"trim",6)
        for py in (560,330):
            z,y = at(1231,py)
            d.pipe((u+s*.012,y-.05,z),(u+s*.012,y+.05,z),.015,"alloy",n=10)
    # Entry side: door pull, sliding pane, grab rail along the front pillar.
    u = x-w/2
    for a,b in (((1068,340),(1068,425)),((1068,425),(1130,425)),((1130,425),(1130,340)),((1130,340),(1068,340))):
        (z0,y0),(z1,y1) = at(*a),at(*b)
        d.bar((u-.004,y0,z0+.17),(u-.004,y1,z1+.17),.020,.014,"seal",.003)
    d.tube([(u-.01,2.12,.86),(u-.045,2.12,.85),(u-.045,2.30,.80),(u-.01,2.30,.79)],.012,"seal",8)
    d.tube([(u-.01,1.99,.93),(u-.06,2.0,.86),(u-.06,2.35,.62),(u-.06,2.72,.60),(u-.06,3.10,.72),(u-.06,3.34,.86),(u-.01,3.38,.90)],.017,"hull",10)
    d.rounded((u-.012,2.10,1.78),(.03,.05,.11),"alloy",.010)
    # Roof hatch, two lamps in their hoop, beacon, lifting eyes and the round mirror.
    d.rounded((x,3.565,1.55),(.62,.024,.62),"glass",.008,cut=.06)
    for s in SIDES:
        d.rounded((x+s*.20,3.62,.98),(.16,.12,.09),"seal",.014)
        d.rounded((x+s*.20,3.62,.930),(.135,.095,.014),"lamp",.006)
        d.tube([(x+s*.36,3.50,.99),(x+s*.36,3.68,.96),(x+s*.30,3.72,.95),(x,3.72,.95)],.013,"hull",8)
        d.ring((x+s*.40,3.57,2.10),.028,.008,"steel",rotation(z=90),16)
    d.pipe((x+.32,3.54,2.02),(x+.32,3.58,2.02),.055,"trim",n=16)
    d.pipe((x+.32,3.575,2.02),(x+.32,3.69,2.02),.048,"amber",tip=.041,n=16)
    d.bar((x-.18,2.30,.505),(x+.10,2.92,.535),.014,.016,"rubber")
    m.joint("SeatDriver",(x,floor+SEAT,1.72))
    m.joint("CabLight",(x-.20,3.62,.92))
    m.hit("Cab",(x,2.74,1.46),(w,1.62,1.82))


def boom(m):
    base = m.parts["Cab"]
    p,d = m.joint("Boom",BOOM),m.joint("Boom_Detail",BOOM)
    f,h = BOOM[2],BOOM[1]
    for s in SIDES:
        plate(base,X+s*.225,.05,[(.93,1.90),(f+.36,1.90),(f+.17,h+.12),(f,h+.17),(f-.17,h+.10),(1.38,1.98),(1.02,1.985),(.94,1.95)],"dark")
    hinge(base,*BOOM,.54,.092)
    hinge(base,X,LIFT[0][1],LIFT[0][2],.86,.066)
    outline = [(f+.13,h-.04),(f+.14,h+.10),(1.62,2.62),(1.30,3.12)]+line((1105,300),(1060,272),(1010,250),(940,233),(800,229),(752,240),(600,262),
              (435,262),(352,258),(328,268),(325,290),(342,303),(400,313),(640,331),(960,356),(1000,372))+[(.86,2.92),(1.12,2.56),(f-.13,h-.04)]
    plate(p,X,.35,outline,"hull")
    for s in SIDES:
        u = X+s*.182
        plate(p,u,.040,line((352,252),(440,258),(452,272),(450,292),(430,304),(395,314),(338,304),(322,290),(324,268)),"panel")
        p.pipe((u,LIFT[1][1],LIFT[1][2]),(u+s*.030,LIFT[1][1],LIFT[1][2]),.185,"panel",n=32)
        d.ring((u+s*.030,LIFT[1][1],LIFT[1][2]),.150,.008,"weld",rotation(z=90),30)
        for part in (outline[2:8],outline[17:21]):
            d.tube([(X+s*.172,y,z) for z,y in part],.009,"weld")
        for i in range(2):
            v = X+s*(.105+.042*i)
            d.tube([(v,2.66,1.66),(v,3.17,1.30),*((v,y+.045,z) for z,y in outline[4:9]),(v,3.79,-.30),(v,3.745,-1.10)],.017,"rubber",8)
        # Hard lines low on the flank, held by the maker's cross-shaped clamps.
        for i in range(2):
            y = .030*i
            d.tube([(u+s*.030,3.71-y,-.28),(u+s*.030,3.665-y,-1.4),(u+s*.030,3.64-y,-2.35)],.011,"panel",8)
        for px in (460,560,664):
            z,y = at(px,268)
            d.block((u+s*.018,y-.02,z),(.038,.10,.045),"weld",.006)
            d.stud((u+s*.038,y-.02,z),(s,0,0),.012,"steel")
        d.tube([(u+s*.030,3.65,-2.35),(u+s*.06,3.66,-2.55),(u+s*.13,3.58,-2.95),(u+s*.13,3.33,-3.04),(u+s*.07,3.12,-2.80)],.021,"rubber",10)
        for z,y in ((1.50,2.87),(1.10,3.32),(.52,3.735),(-.10,3.86)):
            d.block((X+s*.13,y+.01,z),(.13,.05,.05),"weld",.008,rotation(x=0))
        plate(d,X+s*.075,.035,line((742,262),(745,230),(765,222),(784,226),(800,246),(800,262)),"weld")
    d.rounded((X+.215,3.47,-.42),(.07,.10,.16),"seal",.014)
    d.rounded((X+.252,3.47,-.42),(.012,.08,.135),"lamp",.006)
    hinge(p,*STICK,.52,.088,"panel")
    hinge(p,*LIFT[1],.80,.080,"panel")
    hinge(p,*REACH[0],.24,.066,"panel")
    m.hit("Boom",(X,3.25,-.70),(.46,1.35,4.6))


def stick(m):
    p,d = m.joint("Stick",STICK),m.joint("Stick_Detail",STICK)
    outline = line((222,218),(245,220),(300,250),(395,316),(610,334),(712,360),(748,378),(752,398),(735,412),(700,410),(640,396),(410,372),(395,394),(362,391),(318,372),(275,338),(240,292),(218,238))
    plate(p,X,.27,outline,"hull")
    for s in SIDES:
        u = X+s*.140
        plate(d,u,.020,line((300,262),(395,322),(470,331),(455,345),(405,360),(390,384),(350,376),(300,338),(262,290)),"panel")
        for part in (outline[2:6],outline[9:12]):
            d.tube([(X+s*.134,y,z) for z,y in part],.008,"weld")
        plate(d,u,.026,line((690,360),(735,366),(756,386),(748,408),(728,414),(700,404)),"panel")
        d.tube([(u+s*.02,3.14,-2.76),(u+s*.02,3.17,-2.4),(u+s*.02,3.12,-1.6),(u+s*.02,3.05,-1.30)],.012,"panel",8)
        for z,y in ((-2.2,3.155),(-1.75,3.13)):
            d.block((u+s*.018,y,z),(.035,.05,.05),"weld",.006)
    hinge(p,*REACH[1],.30,.070,"panel")
    hinge(p,*CURL[0],.35,.064,"panel")
    hinge(p,*BUCKET,.44,.080,"panel")
    m.hit("Stick",(X,3.35,-2.3),(.34,.85,2.7))


def bucket(m):
    p,d = m.joint("Bucket",BUCKET),m.joint("Bucket_Detail",BUCKET)
    half = .55
    outer = line((722,450),(708,478),(698,520),(712,570),(745,604),(795,620),(850,613),(912,598),(950,590))
    inner = line((950,583),(910,590),(850,604),(797,610),(751,596),(721,565),(708,520),(717,482),(730,456))
    plate(p,X,2*half,outer+inner,"bucket")
    mouth = line((950,578),(905,562),(868,532),(832,488),(802,432),(770,418),(735,440))
    for s in SIDES:
        u = X+s*half
        plate(p,u,.036,outer+mouth,"bucket")
        d.tube([(u+s*.014,y,z) for z,y in outer[1:-1]],.013,"alloy",7)
        d.tube([(u+s*.014,y,z) for z,y in mouth[:5]],.016,"steel",7)
        plate(d,u+s*.026,.024,line((955,592),(900,602),(872,585),(884,552),(950,578)),"steel")
        for px,py in ((925,588),(895,580),(897,592)):
            z,y = at(px,py)
            d.stud((u+s*.038,y,z),(s,0,0),.017,"alloy")
        plate(p,X+s*.185,.05,line((715,372),(742,366),(795,378),(804,398),(800,432),(772,470),(728,482),(706,474),(712,430)),"dark")
        for q,r in ((BUCKET,.086),(CURL[1],.070)):
            d.ring((X+s*.212,q[1],q[2]),r,.010,"steel",rotation(z=90),20)
        z,y = at(787,393)
        d.pipe((X+s*.15,y,z),(X+s*.225,y,z),.045,"steel",n=16)
    hinge(p,*CURL[1],.44,.060)
    p.pipe((X-half,*at(796,440)[::-1]),(X+half,*at(796,440)[::-1]),.05,"bucket",n=14)
    d.ring((X,at(0,592)[1]-.03,at(700,0)[0]-.02),.055,.016,"steel",rotation(z=90),18)
    for x in (-.36,-.12,.12,.36):
        for a,b in zip(outer[2:7],outer[3:8]):
            d.bar((X+x,a[1],a[0]),(X+x,b[1],b[0]),.085,.028,"alloy",.004)
    # Lip and four points on their adapters, ending at the tooth contact.
    root = Vector((X,*at(946,587)[::-1]))
    along = (Vector(CUT)-root).normalized()
    up = Vector((0,along.z,-along.y))
    reach = (Vector(CUT)-root).length
    def section(x,w,rows):
        p.sweep([[root+Vector((x+e*w/2,0,0))+along*t+up*(v*h/2) for e,v in ((-1,-1),(1,-1),(1,1),(-1,1))] for t,h in rows][::-1],"steel")
    section(0,2*half+.036,((-.09,.05),(.03,.05),(.07,.015)))
    for i in range(4):
        x = (i-1.5)*.34
        section(x,.105,((-.12,.10),(.07,.11),(.095,.09)))
        section(x,.082,((.09,.080),(.18,.058),(reach,.016)))
        c = root+along*.055
        d.pipe((X+x-.058,c.y,c.z),(X+x+.058,c.y,c.z),.015,"alloy",n=8)
    m.joint("Teeth",CUT)
    m.hit("Bucket",(X,2.35,-.45),(1.15,1.15,1.35))


def e195a():
    paint = dict(kamaz43118.PAINT,hull="4c523b",panel="535840",weld="414833",dark="3b4230",locker="33353a",chassis="292a2c",
                 trim="222325",alloy="4b4944",bucket="3b3e44",axle="41472f",silver="85857f",rim="2c2d2f",white="b9b8b0",
                 blue="2f5578",steel="6b6660",coal="1f1f1f")
    m = Assembly("RivalMole",paint,screen=(1.054,2.11,2.874))
    m.joint("Detail")
    day_cab(m)
    frame(m)
    truck(m)
    supports(m)
    house(m)
    cab(m)
    boom(m)
    stick(m)
    bucket(m)
    cylinder(m,"Lift",LIFT,.110,1.27,1.02,.345)
    cylinder(m,"Reach",REACH,.125,1.60,1.55)
    cylinder(m,"Curl",CURL,.100,1.23,.98)
    breach(m,(.10,2.69,2.95),.35)
    debris(m,1.164,3.947)
    end = max((v[2],tag) for tag,part in m.parts.items() if tag not in ("Debris","Breach") for v in part.verts)
    assert abs(end[0]-TAILEND)<.03,end
    return m


def master():
    e195a().build(dust=1.,service=.85,
                  wear=[((0,-1.23,1.552),(1.25,.42,3.1)),((-.765,-.75,2.0),(2.4,2.6,3.6)),((X,-CUT[2],2.0),(1.3,1.8,2.1))],
                  fuel=[(-.98,1.12,1.2),(.98,1.12,1.2)],
                  exhaust=((-.34,-3.69,2.90),(3.37,3.46,4.)))


if __name__=="__main__":
    master()
