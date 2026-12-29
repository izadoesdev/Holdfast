"""JCB HMEE-I, High Mobility Engineer Excavator with the A-kit cab, Mole. Field metres, shovel at -Z.

The maker's sheet gives 10.100 m with the spare wheel in the shovel, 2.440 m
over the shovel, 3.890 m over the arm, 3.070 m over the roof pack, 2.670 m to
the cab roof, 3.060 m wheelbase, 850 mm under the king post and 445/80 R25
tyres. Every station comes from its side view, through `at`, and widths from
the front and rear views on the same page.
https://www.ihsystems.pl/wp-content/uploads/2020/12/HMEE.pdf#page=8

The arm behind it is cx3.py's `backhoe`, which was measured on this machine.
The driver's cab stands still; `Cab` is the king post and `Swivel_Detail` the
seat that turns to face it. Heights of parts hidden behind the wheels and the
loader arms are estimates.
"""
from math import cos, sin, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from cx3 import SCALE, axle, backhoe, ram
from diggercab import SEAT, cockpit, plate, shell
from machines import studs

HALF, RADIUS, GAUGE = 1.22,.674,.98


def at(px,py):
    """Length and height of a point on the maker's side view: 1914 px for 10.10 m, the nose at 1950."""
    return (993-px)*SCALE,(757-py)*SCALE


def line(*points):
    return [at(*q) for q in points]


SLEW = at(392,0)[0]
AXLES = at(1216,0)[0],at(636,0)[0]


def wheel(p,s,spare=False):
    """445/80 R25 with staggered cross-country blocks on a flat steel disc."""
    x,y,z = (0,0,0) if spare else p.pivot
    h,rim,crown = .2225,.322,RADIUS-.024
    def out(t):
        return x+s*t,y,z
    p.lathe(out(-h),out(h),[(0,rim+.02),(.006,rim+.07),(.035,rim+.19),(.09,rim+.27),(.17,crown-.016),(.32,crown),(.68,crown),(.83,crown-.016),
            (.91,rim+.27),(.965,rim+.19),(.994,rim+.07),(1,rim+.02),(.95,rim-.01),(.4,rim-.02)],"rubber",60)
    for r in (rim+.045,rim+.15):
        p.ring(out(h*(.985 if r<rim+.1 else .955)),r,.0055,"rubber",rotation(z=90),52)
    n = 30
    for i in range(n):
        # Two staggered middle rows of skewed blocks and a shoulder block on each side.
        for row,(d,w,span,skew,top) in enumerate(((-.049,.040,.076,.030,RADIUS),(.049,.040,.076,-.030,RADIUS),(-.148,.046,.070,-.022,RADIUS-.006),(.148,.046,.070,.022,RADIUS-.006))):
            a = (i+(.5 if row in (1,2) else 0))*tau/n
            layers = []
            for e in (-1,1):
                u = d+e*w
                c = a+e*skew
                t = top-(max(0,abs(u)-.16)*.9)
                half = span/RADIUS*(.98 if e*d<0 else .86)
                layers.append([(x+u,y+r*cos(c+v),z+r*sin(c+v)) for v,r in ((-half,crown-.02),(half,crown-.02),(half*.88,t),(-half*.88,t))])
            p.sweep(layers,"rubber")
    p.lathe(out(-h*.9),out(h*.95),[(0,rim-.02),(.05,rim),(.93,rim),(1,rim+.018),(.99,rim-.006),(.93,rim-.018),(.91,.10)],"rim",48)
    p.ring(out(h*.94),rim+.006,.007,"rim",rotation(z=90),48)
    face = h*.835
    for a,b in circle(22):
        p.stud((out(face)[0],y+a*.262,z+b*.262),(s,0,0),.011,"steel")
    p.ring(out(face),.225,.005,"rim",rotation(z=90),36)
    if spare:
        return
    p.lathe(out(face-.01),out(face+.075),[(0,.135),(.5,.132),(.7,.118),(1,.110)],"rim",28)
    p.pipe(out(face+.07),out(face+.085),.062,"steel",cap="rim",n=18)
    for a,b in circle(4,tau/8):
        q = out(face+.070)
        p.bar((q[0],y+a*.030,z+b*.030),(q[0],y+a*.112,z+b*.112),.022,.020,"rim",.004)
    for a,b in circle(12):
        p.stud((out(face)[0],y+a*.168,z+b*.168),(s,0,0),.013,"steel")


def running(m):
    p,d = m.body,m.parts["Detail"]
    for i,z in enumerate(AXLES):
        for s in SIDES:
            wheel(m.joint(f"Wheel{int(s>0)}{i}",(s*GAUGE,RADIUS,z)),s)
            # Two dampers and a spring to each wheel: this one is sprung for the road.
            for e in SIDES:
                d.pipe((s*.60,RADIUS+.02,z+e*.16),(s*.52,1.20,z+e*.13),.042,"axle",n=14)
            d.pipe((s*.62,RADIUS+.05,z),(s*.55,.98,z),.060,"steel",n=14)
            for j in range(6):
                d.ring((s*(.615-.011*j),RADIUS+.11+.052*j,z),.072,.012,"trim",rotation(z=6*s),18)
            d.pipe((s*.70,RADIUS,z),(s*.715,RADIUS,z),.23,"steel",n=30)
        axle(d,z,RADIUS,.62,1 if i==0 else -1,.10)
        d.pipe((-.60,RADIUS-.02,z+(.22 if i==0 else -.22)),(.60,RADIUS-.02,z+(.22 if i==0 else -.22)),.024,"silver",n=12)
    for s in SIDES:
        p.block((s*.36,.90,.55),(.12,.32,5.3),"hull",.014)
    for z in (-1.95,-.55,.45,2.55):
        p.block((0,.90,z),(.62,.24,.14),"hull",.012)
    d.pipe((0,.72,AXLES[0]+.3),(0,.80,-.1),.045,"steel",n=14)
    d.pipe((0,.80,.6),(0,.72,AXLES[1]-.3),.045,"steel",n=14)
    d.rounded((0,.80,.25),(.46,.46,.75),"axle",.05)
    # Belly pan between the wheels.
    plate(p,0,1.30,line((772,560),(775,672),(790,686),(1070,686),(1082,672),(1086,560)),"hull")
    for s,tag in zip(SIDES,"LR"):
        m.hit("Track"+tag,(s*GAUGE,RADIUS,(AXLES[0]+AXLES[1])/2),(.46,2*RADIUS,3.06+2*RADIUS))


def flanks(m):
    """Rear body and wings, steps, tanks, stowage and the stays of the stack and intake."""
    p,d = m.body,m.parts["Detail"]
    for s in SIDES:
        wing = line((478,455),(700,455),(780,540),(780,560),(752,548),(720,512),(690,489),(640,474),(585,480),(540,502),(520,530),(500,532),(500,612),(478,612))
        plate(p,s*.985,.41,wing,"hull")
        plate(d,s*1.193,.012,line((530,525),(565,485),(640,464),(705,482),(748,528),(790,610),(778,612),(740,540),(700,494),(640,476),(570,496),(542,528)),"panel")
        d.block((s*.98,1.16,at(497,0)[0]),(.38,.84,.022),"hull",.008)
        # Rear lamp panel, reflector and grille of each corner.
        z = at(476,0)[0]
        d.rounded((s*1.04,1.33,z),(.28,.36,.05),"hull",.03)
        d.pipe((s*1.085,1.45,z+.02),(s*1.085,1.45,z+.055),.068,"trim",n=24)
        d.pipe((s*1.085,1.45,z+.05),(s*1.085,1.45,z+.062),.055,"red",n=24)
        d.pipe((s*.975,1.33,z+.02),(s*.975,1.33,z+.035),.050,"trim",n=20)
        for i in range(4):
            d.block((s*.975,1.31+i*.015,z+.036),(.075,.005,.006),"alloy",0)
        d.rounded((s*1.10,1.22,z+.028),(.07,.045,.012),"amber",.005)
        # Boarding ladder, chained battery bin and drum on the right; tank and bins on the left.
        x = s*1.10
        for px in (800,876):
            d.tube([(x,at(0,560)[1],at(px,0)[0]),(x,at(0,674)[1],at(px,0)[0])],.018,"hull",8)
        for py in (598,634,672):
            z0,z1 = at(804,0)[0],at(872,0)[0]
            d.block((s*1.07,at(0,py)[1],(z0+z1)/2),(.20,.026,z0-z1),"hull",.005)
            for i in range(7):
                d.block((s*1.07,at(0,py)[1]+.016,z1+.025+i*(z0-z1-.05)/6),(.18,.010,.014),"steel",.002)
        p.rounded((s*.86,at(0,613)[1],at(1003,0)[0]),(.46,.56,.60),"hull",.04)
        for px in (978,1026):
            z = at(px,0)[0]
            d.bar((s*1.098,at(0,560)[1],z),(s*1.098,at(0,668)[1],z),.035,.012,"trim",.003)
        d.pipe((s*1.00,at(0,556)[1],at(992,0)[0]),(s*1.00,at(0,530)[1],at(992,0)[0]),.055,"trim" if s>0 else "hull",n=18)
        d.pipe((s*.92,at(0,642)[1],at(886,0)[0]),(s*.92,at(0,642)[1],at(912,0)[0]),.095,"hull",n=20)
        d.rounded((s*.95,at(0,605)[1],at(932,0)[0]),(.20,.22,.14),"hull",.015)
        d.pipe((s*.95,at(0,585)[1],at(932,0)[0]),(s*.95,at(0,576)[1],at(932,0)[0]),.040,"trim",n=14)
        # Grab handles on the wing and shackle at the tail.
        d.tube([(s*1.195,at(0,392)[1],at(520,0)[0]),(s*1.225,at(0,392)[1],at(515,0)[0]),(s*1.225,at(0,415)[1],at(515,0)[0]),(s*1.195,at(0,415)[1],at(520,0)[0])],.012,"hull",8)
        # Front wing: a thin rubber hoop on two stays.
        hoop = line((1076,586),(1090,545),(1120,506),(1165,476),(1215,463),(1262,470),(1306,494))
        plate(p,s*.985,.43,hoop+[(z,y-.022) for z,y in hoop[::-1]],"trim")
        for z,y in (hoop[2],hoop[5]):
            d.tube([(s*.52,1.15,z),(s*.66,y-.03,z),(s*1.10,y-.03,z)],.016,"trim",8)
        d.block((s*.98,.98,at(1080,0)[0]),(.42,.34,.022),"rubber",.006)
    # Exhaust on the right: a guarded silencer that leans back beside the windscreen.
    a,b = at(944,548),at(884,304)
    p.bar((.97,a[1],a[0]),(.97,b[1],b[0]),.17,.22,"trim",.05)
    for i in range(1,8):
        c = Vector((.97,a[1],a[0])).lerp(Vector((.97,b[1],b[0])),i/8)
        d.rounded(c,(.182,.012,.232),"seal",.004,rotation(x=-14))
    d.tube([(.97,b[1]-.02,b[0]),(.97,at(0,280)[1],at(881,0)[0]),(.97,at(0,262)[1],at(884,0)[0]),(.99,at(0,254)[1],at(893,0)[0])],.062,"trim",16)
    for py in (325,455):
        z,y = at(886+(py-304)*.246,py)
        d.block((.93,y,z+.10),(.05,.17,.13),"hull",.010)
    # Air intake on the left, a ribbed trunk under a mushroom cap.
    d.tube([(-.62,1.62,-.10),(-.86,1.60,-.02),(-1.00,1.68,.10),(-1.00,1.86,.20),(-.98,2.30,.42),(-.93,2.52,.50)],.085,"hull",18)
    d.pipe((-.93,2.50,.50),(-.93,2.60,.51),.10,"hull",n=20)
    d.lathe((-.93,2.60,.51),(-.93,2.68,.51),[(0,.15),(.4,.145),(.8,.09),(1,.03)],"hull",24)
    for y,z in ((1.90,.215),(2.20,.36),(2.42,.462)):
        d.ring((-.99,y,z),.090,.008,"steel",rotation(x=20),20)


def nose(m):
    p,d = m.body,m.parts["Detail"]
    rows = []
    for px,py,w in ((900,374,.47),(945,371,.47),(1010,376,.47),(1080,388,.465),(1150,404,.46),(1230,426,.45),(1300,452,.44),(1342,476,.42)):
        z,y = at(px,py)
        rows.append([(-w,1.02,z),(w,1.02,z),(w,y-.20,z),(w-.035,y-.08,z),(w-.12,y-.02,z),(.22,y,z),(-.22,y,z),(-w+.12,y-.02,z),(-w+.035,y-.08,z),(-w,y-.20,z)])
    p.sweep(rows,"hull")
    z = at(1342,0)[0]
    # Grille under a sloping brow, bumper with its towing eyes, tie-down horns.
    for i in range(17):
        d.block(((i-8)*.040,1.16,z-.012),(.014,.34,.03),"trim",.003)
    d.rounded((0,1.16,z-.004),(.72,.40,.02),"night",.02)
    for s in SIDES:
        d.bar((s*.20,1.40,z-.012),(s*.40,1.30,z-.012),.05,.04,"hull",.008)
        for i in range(5):
            d.block((s*.472,1.30,-.10-i*.075),(.010,.13,.040),"night",.003)
    p.rounded((0,.80,at(1385,0)[0]),(1.02,.44,.32),"hull",.03)
    for s in SIDES:
        d.ring((s*.42,at(0,623)[1],at(1420,0)[0]),.055,.022,"hull",rotation(z=90),22)
        d.pipe((s*.42-.05,at(0,612)[1],at(1433,0)[0]),(s*.42+.05,at(0,612)[1],at(1433,0)[0]),.024,"steel",n=12)
    studs(d,(-.40,.92,at(1417,0)[0]),(.40,.92,at(1417,0)[0]),6,.013,"steel",(0,0,-1))
    # Blackout driving lamps on their posts beside the cover.
    for s in SIDES:
        z,y = at(936,370)
        d.bar((s*.62,1.70,z+.02),(s*.88,y-.06,z+.02),.04,.03,"hull",.006)
        d.rounded((s*.87,y,z),(.25,.17,.10),"hull",.015)
        d.pipe((s*.87,y,z-.04),(s*.87,y,z-.062),.072,"lamp",n=22)
        for i in range(5):
            d.bar((s*(.77+i*.05),y-.09,z-.075),(s*(.77+i*.05),y+.09,z-.075),.007,.007,"trim",0)
        for h in (-.045,.045):
            d.bar((s*.75,y+h,z-.075),(s*.99,y+h,z-.075),.007,.007,"trim",0)
        # Hose reel for the hydraulic tools, inboard of the stack.
        c = Vector((s*.80,at(0,453)[1],at(1048,0)[0]))
        d.pipe(c-Vector((.075,0,0)),c+Vector((.075,0,0)),.19,"rubber",n=36)
        for e in SIDES:
            d.pipe(c+Vector((e*.075,0,0)),c+Vector((e*.092,0,0)),.275,"hull",n=40)
            d.ring(c+Vector((e*.084,0,0)),.275,.009,"hull",rotation(z=90),40)
        d.pipe(c+Vector((s*.09,0,0)),c+Vector((s*.13,0,0)),.055,"steel",n=16)
        d.block((s*.89,c.y,at(1003,0)[0]),(.03,.10,.22),"hull",.008)
        d.block((s*.80,c.y,at(970,0)[0]),(.18,.32,.05),"hull",.012)
        for i in range(12):
            d.block((s*.86,at(0,523)[1],at(972+i*9.8,0)[0]),(.03,.11,.010),"night",.002)
        d.rounded((s*.84,at(0,523)[1],at(1026,0)[0]),(.04,.135,.62),"trim",.010)
    m.hit("Engine",(0,1.45,-.85),(.98,1.05,1.9))


def loader(m):
    p,d = m.body,m.parts["Detail"]
    arm = line((948,402),(975,396),(1100,404),(1270,398),(1318,408),(1362,440),(1582,690),(1580,712),(1562,722),(1545,712),(1408,545),(1348,482),(1290,466),(1180,470),(1010,440),(955,430))
    for s in SIDES:
        x = s*.555
        plate(p,x,.115,arm,"hull")
        for part in (arm[1:7],arm[9:15]):
            d.tube([(x+s*.060,y,z) for z,y in part],.007,"weld")
        for px,py,l in ((1165,438,.20),(1290,446,.18)):
            z,y = at(px,py)
            d.rounded((x+s*.058,y,z),(.010,.065,l),"panel",.004,rotation(x=0 if px<1200 else 14))
        for q,w in (((975,413),.24),((1565,705),.22),((1143,460),.22)):
            z,y = at(*q)
            d.pipe((x-w/2,y,z),(x+w/2,y,z),.050,"panel",n=20)
            d.pipe((x-w/2-.012,y,z),(x+w/2+.012,y,z),.030,"steel",n=14)
        ram(d,x-s*.02,at(1040,585),at(1405,560),.055,.60,"hull")
        plate(p,s*.455,.06,line((930,560),(930,410),(960,392),(990,400),(1020,440),(1080,500),(1080,585)),"hull")
        # Hook hitch at the foot of each arm.
        plate(d,s*.46,.05,line((1550,700),(1602,572),(1622,565),(1634,590),(1612,660),(1622,734),(1580,742),(1562,728)),"hull")
        z,y = at(1601,617)
        d.pipe((s*.42,y,z),(s*.50,y,z),.045,"steel",n=16)
    for q,r in (((1330,452),.055),((1500,628),.055)):
        z,y = at(*q)
        p.pipe((-.56,y,z),(.56,y,z),r,"hull",n=20)
    # One tilt frame in the middle carries the lamp mast; its ram works between the legs.
    for s in SIDES:
        plate(d,s*.13,.04,line((1486,624),(1505,470),(1518,440),(1532,452),(1610,612),(1590,628),(1522,490),(1506,624)),"hull")
        plate(d,s*.30,.03,line((1486,640),(1492,600),(1512,600),(1516,640)),"hull")
    ram(d,0,at(1520,470),at(1562,690),.060,.52,"hull")
    z,y = at(1518,455)
    d.pipe((-.20,y,z),(.20,y,z),.040,"panel",n=18)
    d.pipe((0,y+.02,z),(0,y+.24,z+.01),.060,"hull",n=20)
    for h in (.08,.16,.235):
        d.pipe((0,y+h,z),(0,y+h+.016,z),.070,"panel",n=20)
    # Four-in-one shovel: back plate, clam with its bolted toe, and the opening rams.
    back = line((1612,640),(1622,600),(1645,574),(1690,570),(1755,572),(1757,590),(1742,625),(1692,742),(1640,738),(1622,720))
    clam = line((1755,592),(1812,604),(1945,716),(1945,736),(1790,736),(1816,754),(1700,746),(1682,700),(1740,630))
    for s in SIDES:
        plate(p,s*(HALF-.015),.030,back,"hull")
        plate(p,s*(HALF-.045),.028,clam,"hull")
        plate(d,s*(HALF+.004),.012,line((1690,742),(1740,630),(1775,706),(1816,754)),"panel")
        for q in ((1757,608),(1715,609),(1660,630)):
            z,y = at(*q)
            d.pipe((s*(HALF-.05),y,z),(s*(HALF+.02),y,z),.040,"panel",n=18)
            d.pipe((s*(HALF+.01),y,z),(s*(HALF+.03),y,z),.022,"steel",n=12)
        ram(d,s*(HALF-.12),at(1745,565),at(1690,725),.040,.6,"hull")
        plate(d,s*.62,.03,line((1622,600),(1650,572),(1695,570),(1660,640),(1690,735),(1625,730)),"hull")
        # Two boxes for the ancillary tools in the mouth, with handles.
        z0,y0 = at(1880,690)
        d.rounded((s*.98,.47,z0+.20),(.33,.56,.42),"hull",.012)
        for h in (.68,.32):
            d.tube([(s*.98-.07,h,z0-.012),(s*.98-.07,h,z0-.045),(s*.98+.07,h,z0-.045),(s*.98+.07,h,z0-.012)],.011,"steel",8)
        for y in (.56,.24):
            d.block((s*.98,y,z0-.016),(.31,.012,.012),"trim",.002)
        plate(d,s*.73,.05,line((1698,480),(1708,478),(1735,548),(1752,560),(1750,578),(1722,580),(1722,560)),"hull")
    skin = back[-3:]+back[:5]
    for a,b in zip(skin,skin[1:]):
        p.bar((0,a[1],a[0]),(0,b[1],b[0]),2*HALF-.05,.028,"hull",.004)
    z,y = at(1800,741)
    p.block((0,.10,at(1830,0)[0]),(2*HALF-.09,.030,1.10),"hull",.006)
    p.block((0,.20,at(1941,0)[0]),(2*HALF-.10,.16,.03),"hull",.006)
    p.block((0,.045,at(1760,0)[0]),(2*HALF,.028,.42),"steel",.005)
    for i in range(9):
        x = (i-4)*.272
        d.rounded((x,.050,at(1816,0)[0]),(.062,.055,.14),"steel",.010)
        d.stud((x,.080,at(1812,0)[0]),(0,1,0),.013,"alloy")
    # Spare wheel lying in the shovel under two straps, as the A-kit carries it.
    start = len(d.verts)
    wheel(d,1,spare=True)
    turn = rotation(z=90)
    d.verts[start:] = [Vector((0,.44,at(1819,0)[0]))+turn@Vector(v) for v in d.verts[start:]]
    c = at(1819,0)[0]
    for s in SIDES:
        d.tube([(s*.16,.70,c-.62),(s*.16,.70,c),(s*.16,.70,c+.60),(s*.16,.40,c+.70)],.012,"web",6)
        d.tube([(s*.16,.70,c-.60),(s*.16,.62,c-.67),(s*.16,.22,c-.67)],.012,"web",6)
    # One low box from the shovel's edge to the stabilisers.
    front,rear = at(1780,0)[0]-.875,SLEW-.35
    m.hit("Hull",(0,.62,(front+rear)/2),(2.3,.95,rear-front))


def cab(m):
    p,d = m.body,m.parts["Detail"]
    w,floor = 1.80,1.19
    door = line((718,272),(812,272),(842,394),(718,394))
    low = line((722,404),(845,404),(862,462),(790,462),(762,456),(722,456))
    side = line((556,308),(684,308),(684,366),(546,366))
    outline = line((484,454),(512,252),(866,252),(886,470),(884,536),(790,536),(712,458))
    shell(p,m.joint("Glass"),0,w,outline,(door,low,side),{0:(.10,.06,.86),2:(.05,.42,9)},"hull")
    p.block((0,floor-.035,at(690,0)[0]),(1.70,.06,1.95),"hull",.01)
    seat = at(655,0)[0]
    swivel = m.joint("Swivel_Detail",(-.30,floor,seat))
    cockpit(swivel,-.30,floor,seat,at(860,0)[0]+.10)
    # Fixed seat of the second man, instrument binnacle and wheel.
    d.rounded((.45,floor+.32,seat-.10),(.46,.12,.44),"trim",.04)
    d.rounded((.45,floor+.66,seat+.15),(.44,.60,.11),"trim",.04,rotation(x=8))
    d.block((.45,floor+.14,seat-.08),(.36,.26,.34),"trim",.02)
    d.rounded((0,floor+.52,at(858,0)[0]+.06),(1.55,.24,.22),"trim",.04)
    column = Vector((-.30,floor+.40,at(845,0)[0]+.10)),Vector((-.30,floor+.78,at(825,0)[0]+.18))
    d.pipe(*column,.034,"trim",n=14)
    d.ring(column[1],.21,.014,"rubber",rotation(x=-30),32)
    for a,b in circle(3,.5):
        d.bar(column[1],column[1]+rotation(x=-30)@Vector((.20*a,0,.20*b)),.024,.012,"trim",.003)
    for s in SIDES:
        u = s*(w/2+.004)
        for pane in (door,low,side):
            d.tube([(u,y,z) for z,y in pane+pane[:1]],.011,"seal",7)
        # Door leaf, hinges, pull and the long grab rail behind it.
        leaf = line((704,262),(846,262),(880,466),(782,466),(752,458),(704,458))
        d.tube([(u+s*.003,y,z) for z,y in leaf+leaf[:1]],.009,"panel",7)
        d.bar((u+s*.006,at(0,399)[1],at(706,0)[0]),(u+s*.006,at(0,399)[1],at(856,0)[0]),.014,.05,"panel",.003)
        for px,py in ((848,325),(872,452)):
            z,y = at(px,py)
            d.block((u+s*.014,y,z),(.030,.10,.11),"hull",.008)
            for e in SIDES:
                d.stud((u+s*.029,y+e*.03,z),(s,0,0),.010,"steel")
        d.block((u+s*.012,at(0,436)[1],at(714,0)[0]),(.024,.07,.05),"steel",.006)
        d.tube([(u,at(0,268)[1],at(698,0)[0]),(u+s*.05,at(0,268)[1],at(692,0)[0]),(u+s*.05,at(0,448)[1],at(692,0)[0]),(u,at(0,448)[1],at(698,0)[0])],.018,"trim",10)
        # Side blower box over the rear pane, louvred.
        z,y = at(626,280)
        d.rounded((u+s*.014,y,z),(.040,.23,.56),"hull",.012)
        d.rounded((u+s*.036,y,z),(.012,.11,.29),"panel",.005)
        for i in range(4):
            d.block((u+s*.043,y-.032+i*.021,z),(.006,.009,.24),"night",.001)
        d.block((u+s*.004,at(0,408)[1],at(604,0)[0]),(.010,.42,.80),"hull",.012)
        # Mirrors: two heads on a bent tube braced to the sill.
        z = at(822,0)[0]
        d.tube([(u,at(0,262)[1],at(780,0)[0]),(s*1.10,at(0,262)[1],z),(s*1.29,at(0,264)[1],z-.05),(s*1.32,at(0,285)[1],z-.05),(s*1.32,at(0,385)[1],z-.05),(s*1.20,at(0,430)[1],at(790,0)[0]),(u,at(0,462)[1],at(780,0)[0])],.016,"trim",10)
        d.rounded((s*1.34,at(0,320)[1],z-.05),(.20,.39,.08),"trim",.03)
        d.rounded((s*1.34,at(0,320)[1],z-.008),(.17,.35,.010),"steel",.012)
        d.rounded((s*1.34,at(0,382)[1],z-.05),(.20,.17,.08),"trim",.03)
        d.rounded((s*1.34,at(0,382)[1],z-.008),(.17,.14,.010),"steel",.012)
        # Caged work lamps, two at the back and one in front on each side.
        for px,e,xs in ((492,1,(.42,.62)),(872,-1,(.64,))):
            z,y = at(px,264)
            for x in xs:
                d.pipe((s*x,y,z-e*.05),(s*x,y,z+e*.02),.070,"hull",n=22)
                d.pipe((s*x,y,z+e*.02),(s*x,y,z+e*.032),.062,"lamp",n=22)
            mid = sum(xs)/len(xs)
            reach = .11*len(xs)
            for i in range(4*len(xs)+1):
                u1 = mid-reach+2*reach*i/(4*len(xs))
                d.bar((s*u1,y-.08,z+e*.055),(s*u1,y+.08,z+e*.055),.007,.007,"trim",0)
            for h in (-.08,-.027,.027,.08):
                d.bar((s*(mid-reach),y+h,z+e*.055),(s*(mid+reach),y+h,z+e*.055),.007,.007,"trim",0)
            d.block((s*mid,y+.095,z-e*.02),(2*reach,.020,.14),"hull",.004)
    # Roof plate with stowed-gear lugs, cooling pack behind its hoop, marker lamps.
    z0,z1 = at(853,0)[0],at(510,0)[0]
    p.rounded((0,at(0,247)[1],(z0+z1)/2),(1.78,.05,z1-z0),"hull",.02)
    d.block((0,at(0,240)[1],(z0+z1)/2),(2.02,.022,z1-z0),"panel",.005)
    for s in SIDES:
        for px in (570,690,805):
            d.rounded((s*.94,at(0,234)[1],at(px,0)[0]),(.09,.04,.10),"hull",.008)
        d.lathe((s*.74,at(0,238)[1],at(560,0)[0]),(s*.74,at(0,214)[1],at(560,0)[0]),[(0,.050),(.6,.045),(.9,.028),(1,.008)],"hull",16)
        d.tube([(s*.62,at(0,240)[1],at(556,0)[0]),(s*.50,at(0,190)[1],at(556,0)[0]),(s*.48,at(0,184)[1],at(562,0)[0]),(s*.46,at(0,174)[1],at(590,0)[0]),(s*.46,at(0,174)[1],at(625,0)[0]),(s*.48,at(0,186)[1],at(658,0)[0]),(s*.56,at(0,218)[1],at(680,0)[0]),(s*.60,at(0,240)[1],at(664,0)[0])],.022,"hull",10)
    p.rounded((0,at(0,216)[1],at(608,0)[0]),(.92,.20,.44),"hull",.025)
    d.block((0,at(0,194)[1],at(608,0)[0]),(.96,.014,.46),"panel",.004)
    # Slotted guard in front of the pack.
    z = at(662,0)[0]
    d.tube([(-.50,at(0,186)[1],z),(-.44,at(0,177)[1],z+.02),(.44,at(0,177)[1],z+.02),(.50,at(0,186)[1],z)],.018,"hull",10)
    for i in range(23):
        d.block(((i-11)*.039,at(0,197)[1],z),(.017,.12,.018),"hull",.004)
    d.block((0,at(0,212)[1],z),(.92,.035,.022),"hull",.005)
    for i in range(3):
        d.pipe(((i-1)*.135,at(0,256)[1],at(866,0)[0]),((i-1)*.135,at(0,256)[1],at(872,0)[0]),.026,"amber",n=14)
    d.bar((-.10,1.98,at(882,0)[0]+.0),(-.42,2.40,at(872,0)[0]),.014,.014,"trim",.002)
    d.bar((.50,1.98,at(882,0)[0]),(.18,2.40,at(872,0)[0]),.014,.014,"trim",.002)
    d.pipe((-.70,at(0,240)[1],at(520,0)[0]),(-.70,3.75,at(505,0)[0]),.007,"trim",tip=.003,n=6)
    m.joint("SeatDriver",(-.30,floor+SEAT,seat))
    m.joint("CabLight",(-.52,at(0,264)[1],at(484,0)[0]))
    m.joint("TailLight",(1.085,1.45,at(476,0)[0]+.07))
    m.hit("Cab",(0,1.95,at(685,0)[0]),(1.86,1.50,2.05))


def supports(m):
    """Rear frame with the two inclined legs, folded up beside the cab glass."""
    p,d = m.body,m.parts["Detail"]
    z = at(452,0)[0]
    p.block((0,.92,at(470,0)[0]),(1.10,.62,.16),"hull",.014)
    p.block((0,.58,at(468,0)[0]),(.92,.13,.20),"hull",.010)
    for py in (470,582):
        plate(p,0,.42,[(at(470,0)[0],at(0,py)[1]-.030),(SLEW+.06,at(0,py)[1]-.030),(SLEW+.06,at(0,py)[1]+.030),(at(470,0)[0],at(0,py)[1]+.030)],"hull")
        d.block((0,at(0,py)[1]+.045,at(430,0)[0]),(.80,.030,.10),"panel",.005)
    for s in SIDES:
        # Cheek that both leg pins pass through.
        p.sweep([[(s*x,y,u) for x,y in ((.28,.80),(.62,.80),(.60,1.20),(.44,1.60),(.28,1.60))[::s]] for u in (z+.03,z-.03)],"hull")
        low,top = Vector((s*.55,.66,z)),Vector((s*.80,2.02,z))
        p.bar(low,top,.17,.15,"hull",.016)
        d.bar(low+Vector((0,0,.082)),top+Vector((0,0,.082)),.10,.012,"panel",.003)
        d.pipe(low+Vector((s*.13,.04,0)),low+Vector((s*.34,1.10,0)),.055,"hull",n=20)
        d.pipe(low+Vector((s*.34,1.10,0)),low+Vector((s*.37,1.30,0)),.032,"silver",n=14)
        # Foot, turned up at the head of the leg.
        head = Vector((s*.98,1.98,z))
        p.sweep([[(s*x,y,u) for x,y in ((.74,2.06),(1.14,2.14),(1.22,2.08),(1.20,1.98),(.94,1.78),(.86,1.84))[::s]] for u in (z-.20,z+.20)],"hull")
        for q in (low,top,Vector((s*.52,1.18,z)),Vector((s*.56,.86,z))):
            d.pipe(q-Vector((0,0,.10)),q+Vector((0,0,.10)),.042,"panel",n=18)
            d.pipe(q-Vector((0,0,.112)),q+Vector((0,0,.112)),.024,"steel",n=12)
        d.ring((s*.55,at(0,622)[1],at(466,0)[0]),.060,.020,"hull",rotation(z=90),22)
        d.tube([(s*.36,1.62,z),(s*.36,1.70,z+.05),(s*.26,1.70,z+.09),(s*.22,1.55,z+.10)],.014,"rubber",8)
        ram(d,s*.23,at(440,556),at(388,560),.040,.6)
    for i in range(6):
        x = -.15+i*.06
        d.tube([(x,1.50,at(456,0)[0]),(x,1.66,at(430,0)[0]),(x*.8,1.58,at(402,0)[0]),(x*.6,1.36,at(388,0)[0])],.014,"rubber",8)


def hmee():
    m = Assembly("Mole",dict(hull="b39d72",panel="a89268",weld="9c875f",armor="a89268",rim="a3906a",axle="4a443a",trim="2f2f2c",seal="262622",
                 bucket="8f7d5c",steel="6b6456",alloy="4d483f",web="5d5540",hub="4a443a",coal="262521"),screen=(.90,1.55,2.6),spray=1.2)
    m.joint("Detail")
    running(m)
    flanks(m)
    nose(m)
    loader(m)
    cab(m)
    supports(m)
    cut = backhoe(m,SLEW,0)
    breach(m,(.05,1.98,-.45),.33)
    debris(m,1.2,3.2)
    parts = [part for tag,part in m.parts.items() if tag not in ("Debris","Breach")]
    length = max(v[2] for p in parts for v in p.verts)-min(v[2] for p in parts for v in p.verts)
    assert abs(length-10.10)<.06,length
    top = max(v[1] for v in m.parts["Stick"].verts)
    assert abs(top-3.89)<.05,top
    return m,cut


def master():
    m,cut = hmee()
    m.build(service=.9,dust=1.,fuel=[(.98,0,1.2)],
            wear=[((0,-1.6,1.4),(1.1,1.3,1.8)),((0,-cut[2],2.3),(1.8,2.0,1.6)),((1.08,.8,.6),(2.6,2.2,3.0)),((-1.08,.8,.6),(2.6,2.2,3.0))],
            exhaust=((.99,-at(893,0)[0],at(0,254)[1]),(3.37,3.46,4.)))


if __name__=="__main__":
    master()
