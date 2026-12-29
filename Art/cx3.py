"""JCB 3CX Plus, backhoe loader with an extending dipper, FreeMole. Field metres, shovel at -Z.

The maker's sheet gives 5.620 m on the road with the arm swung aside, 2.350 m
width, 2.170 m wheelbase, 1.360 m from the rear axle to the king post, 3.030 m
over the roof, 3.610 m over the arm, 520 mm under the king post and 370 mm
under the feet. Side stations come from its drawing, through `at`, which holds
those published lengths. Widths are read off its front view.
https://www.abbaplanthire.co.uk/wp-content/uploads/2017/06/jcb-3cx-plus-2022.pdf#page=2
Colours, lamps, steps and hoses follow the photograph on page 1.

`backhoe` is JCB's arm for this machine and for the HMEE, whose sheet shows it
square on. The driver's cab stands still here: `Cab` is the king post, and the
arm swings from it, 90 degrees to either side of straight back. The model has
it straight back, so on the road it is 90 degrees round. `Swivel_Detail` is the
seat, which turns to face the arm. The bucket ram uses a direct ear in place of
the tipping links, and the extending dipper is drawn in.
"""
from math import cos, sin, tau

import numpy as np

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from diggercab import SEAT, cockpit, cylinder, hinge, plate, shell
from machines import studs

HALF = 2.35/2
ANCHORS = (36,590,1232,1642,1744),(-2.81,-1.06,1.11,2.47,2.81)
FRONT, REAR, SLEW = ANCHORS[1][1:4]


def at(px,py):
    """Length and height of a point on the maker's side view."""
    return float(np.interp(px,*ANCHORS)),(1113-py)*3.61/1075


def line(*points):
    return [at(*q) for q in points]


def ram(p,x,a,b,r,share=.58,barrel="axle"):
    """A cylinder of the loader or the legs that never moves in play."""
    a,b = Vector((x,*a[::-1])),Vector((x,*b[::-1]))
    mid = a.lerp(b,share)
    p.lathe(a,mid,[(0,.75*r),(.04,r),(.9,r),(.91,1.12*r),(.98,1.12*r),(1,.9*r)],barrel,20)
    p.pipe(mid,b,r*.56,"silver",n=16)
    for q in (a,b):
        p.pipe(q-Vector((.05,0,0)),q+Vector((.05,0,0)),r*1.05,barrel,n=16)
        p.pipe(q-Vector((.075,0,0)),q+Vector((.075,0,0)),r*.5,"steel",n=12)


def wheel(p,s,radius,rim,width,lugs,bars=.030):
    """Traction tyre with interlocking bars on a dished steel wheel."""
    x,y,z = p.pivot
    h = width/2
    def out(t):
        return x+s*t,y,z
    crown = radius-bars
    p.lathe(out(-h),out(h),[(0,rim+.012),(.004,rim+.05),(.03,rim+.45*(crown-rim)),(.085,rim+.80*(crown-rim)),(.17,crown-.012),
            (.33,crown),(.67,crown),(.83,crown-.012),(.915,rim+.80*(crown-rim)),(.97,rim+.45*(crown-rim)),(.996,rim+.05),(1,rim+.012),(.95,rim-.012),(.35,rim-.02)],"rubber",60)
    for r in (rim+.03,rim+.45*(crown-rim)):
        p.ring(out(h*(.985 if r<rim+.1 else .95)),r,.006,"rubber",rotation(z=90),48)
    for i in range(lugs):
        for half in SIDES:
            layers = []
            for d,lean,top,w in ((.012,0,radius,.055),(.10,.13,radius,.060),(h*.80,.30,radius-.008,.064),(h*1.0,.37,radius-.055,.058)):
                a = (i+(.5 if half>0 else 0))*tau/lugs-lean*.55/radius
                w *= .55/radius
                foot = min(top-.02,crown-.02)
                layers.append([(x+half*d,y+r*cos(a+t),z+r*sin(a+t)) for t,r in ((-w*.62,foot),(w*.62,foot),(w*.42,top),(-w*.42,top))])
            p.sweep(layers if half>0 else layers[::-1],"rubber")
    p.lathe(out(-h*.9),out(h*.93),[(0,rim-.01),(.05,rim),(.93,rim),(1,rim+.012),(.985,rim-.018),(.80,rim-.030),(.62,rim*.80),(.60,rim*.60),(.70,rim*.52),(.71,.10)],"rim",44)
    p.ring(out(h*.92),rim+.004,.008,"rim",rotation(z=90),44)
    p.lathe(out(h*.30),out(h*.93),[(0,.45*rim),(.55,.44*rim),(.72,.40*rim),(.95,.38*rim),(1,.30*rim)],"axle",26)
    p.pipe(out(h*.92),out(h*.98),.13*rim+.02,"steel",n=16)
    for a,b in circle(10):
        r = rim*.52
        q = out(h*.44)
        p.pipe((q[0]-s*.01,y+a*r,z+b*r),(q[0]+s*.028,y+a*r,z+b*r),.013,"steel",n=6)


def axle(p,z,y,half,inner,r=.085):
    p.bulb((0,y,z),(.20,.18,.19),"axle",20,10)
    p.pipe((0,y,z),(0,y,z+inner*.30),.10,"axle",tip=.075,n=18)
    for s in SIDES:
        p.pipe((s*.14,y,z),(s*half,y,z),r*1.25,"axle",tip=r,n=18)
        p.pipe((s*(half-.05),y,z),(s*(half+.10),y,z),r*1.9,"axle",n=22)
        for a,b in circle(10):
            p.stud((s*(half+.10),y+a*r*1.6,z+b*r*1.6),(s,0,0),.011,"steel")


# ---- the arm, off the square side view of the HMEE, 1914 px for 10.10 m ----
SCALE = 10.10/1914


def backhoe(m,slew,drop,extending=False):
    """King post, boom, dipper and bucket behind `slew`, lowered by `drop`. Gives the tooth contact."""
    def q(px,py):
        return slew+(392-px)*SCALE,(757-py)*SCALE-drop
    def path(*points):
        return [q(*u) for u in points]
    def pin(px,py):
        z,y = q(px,py)
        return 0,y,z
    foot,elbow,wrist,cut = pin(330,578),pin(281,128),pin(85,426),pin(218,306)
    lift = pin(374,566),pin(356,325)
    reach = pin(403,372),pin(317,47)
    curl = pin(222,121),pin(46,418)
    base = m.joint("Cab",(0,foot[1],slew))
    d = m.joint("Cab_Detail",(0,foot[1],slew))
    # King post: a casting between two hinge plates, with the slew ram eyes.
    low,high = q(0,598)[1],q(0,462)[1]
    base.pipe((0,low,slew),(0,high,slew),.075,"axle",n=24)
    for y in (low+.03,low+.17,high-.12,high-.03):
        base.pipe((0,y-.03,slew),(0,y+.03,slew),.125,"hull",n=24)
    for s in SIDES:
        plate(base,s*.150,.045,path((410,596),(410,560),(385,520),(383,470),(400,462),(372,460),(362,500),(360,535),(322,556),(312,580),(322,598),(350,602)),"hull")
        d.pipe((s*.20,low+.10,slew-.02),(s*.13,low+.10,slew-.02),.055,"axle",n=16)
        d.ring((s*.176,foot[1],foot[2]),.075,.009,"weld",rotation(z=90),22)
    base.block((0,(low+high)/2+.02,slew+.06),(.26,.10,.14),"hull",.02)
    hinge(base,*foot,.36,.062)
    hinge(base,*lift[0],.30,.048)

    p,d = m.joint("Boom",foot),m.joint("Boom_Detail",foot)
    outer = path((293,560),(293,500),(284,350),(271,185),(264,140),(268,118),(281,109),(295,116),(304,140))
    inner = path((340,235),(380,325),(410,362),(414,380),(396,404),(370,455),(354,530),(347,588),(330,602),(308,590))
    for s in SIDES:
        plate(p,s*.105,.032,outer+inner,"hull")
        plate(p,s*.126,.020,path((262,128),(281,107),(300,120),(312,165),(290,185),(270,165)),"panel")
        plate(p,s*.126,.020,path((312,600),(345,600),(352,540),(330,520),(300,540),(300,575)),"panel")
        plate(p,s*.126,.020,path((382,345),(412,360),(418,382),(398,400),(372,385)),"panel")
        for part in (outer[:5],inner[:3]):
            d.tube([(s*.122,y,z) for z,y in part],.007,"weld")
        # Hard lines up the flank and the hose loop at the elbow.
        for i in range(2):
            u = s*.130
            d.tube([(u,y,z+.028*i) for z,y in path((318,520),(309,420),(300,300),(291,205))],.009,"axle",8)
        for py in (470,370,260):
            z,y = q(306-(470-py)*.05,py)
            d.block((s*.134,y,z),(.024,.035,.085),"axle",.005)
        d.tube([(s*.130,*q(291,205)[::-1]),(s*.17,*q(283,170)[::-1]),(s*.19,*q(262,128)[::-1]),(s*.17,*q(240,150)[::-1]),(s*.13,*q(228,185)[::-1])],.014,"rubber",9)
    # Closing web down the outside and across the head. The ram works in the open side.
    web = outer[:8]
    for a,b in zip(web,web[1:]):
        p.bar((0,a[1],a[0]-.012),(0,b[1],b[0]-.012),.19,.026,"hull",.003)
    for a,b in zip(inner[:2],inner[1:3]):
        p.bar((0,a[1],a[0]+.012),(0,b[1],b[0]+.012),.19,.026,"hull",.003)
    hinge(p,*elbow,.34,.060,"panel")
    hinge(p,*lift[1],.27,.046,"panel")
    hinge(p,*reach[0],.29,.048,"panel")
    z,y = q(287,235)
    d.rounded((-.155,y,z+.02),(.055,.09,.10),"axle",.010)
    d.rounded((-.155,y,z+.074),(.045,.075,.012),"lamp",.005)

    p,d = m.joint("Stick",elbow),m.joint("Stick_Detail",elbow)
    outline = path((312,22),(328,31),(337,48),(333,78),(306,140),(268,200),(121,400),(103,440),(84,447),(68,432),(76,396),(125,325),(210,180),(211,112),(250,75),(285,42))
    plate(p,0,.165,outline,"hull")
    for s in SIDES:
        plate(d,s*.090,.018,path((318,80),(302,95),(262,150),(214,215),(212,222),(248,205),(290,150),(315,110)),"panel")
        plate(d,s*.090,.020,path((335,45),(312,20),(295,35),(300,66),(326,72)),"panel")
        for part in (outline[4:7],outline[10:14]):
            d.tube([(s*.086,y,z) for z,y in part],.006,"weld")
        plate(d,s*.092,.022,path((125,372),(110,365),(68,428),(84,450),(106,442)),"panel")
        d.tube([(s*.098,y,z) for z,y in path((240,190),(205,240),(150,325))],.009,"axle",8)
    if extending:
        # The second section rides on the first, its ram on top.
        a,b = Vector((0,*q(258,212)[::-1])),Vector((0,*q(118,408)[::-1]))
        p.bar(a,b,.215,.10,"hull",.012)
        for t in (.03,.35,.68,.97):
            c = a.lerp(b,t)
            p.bar(c-(b-a).normalized()*.03,c+(b-a).normalized()*.03,.245,.13,"panel",.008)
        for s in SIDES:
            a,b = Vector((s*.145,*q(262,196)[::-1])),Vector((s*.145,*q(130,384)[::-1]))
            if s<0:
                d.lathe(a,a.lerp(b,.8),[(0,.022),(.03,.032),(.93,.032),(.94,.037),(1,.037)],"axle",16)
                d.pipe(a.lerp(b,.8),b,.018,"silver",n=12)
            else:
                d.tube([a,a.lerp(b,.4)+Vector((.02,0,0)),b],.010,"rubber",8)
    hinge(p,*reach[1],.28,.046,"panel")
    hinge(p,*curl[0],.25,.044,"panel")
    hinge(p,*wrist,.27,.046,"panel")

    p,d = m.joint("Bucket",wrist),m.joint("Bucket_Detail",wrist)
    half = .61/2-.012
    shell = path((92,440),(120,480),(150,489),(196,481),(222,457),(234,418),(233,384),(228,350))
    back = path((223,351),(228,384),(228,416),(218,453),(194,475),(151,483),(124,475),(98,438))
    plate(p,0,2*half,shell+back,"bucket")
    mouth = path((214,350),(190,364),(140,392),(100,424))
    for s in SIDES:
        u = s*half
        plate(p,u,.024,shell+mouth,"bucket")
        d.tube([(u+s*.010,y,z) for z,y in shell[-1:]+mouth],.012,"steel",7)
        plate(d,u+s*.018,.018,path((236,392),(230,344),(214,342),(205,362),(215,388)),"steel")
        for v in ((224,356),(220,372),(226,381)):
            z,y = q(*v)
            d.stud((u+s*.027,y,z),(s,0,0),.012,"alloy")
        plate(p,s*.118,.032,path((36,418),(46,406),(60,410),(85,412),(104,424),(128,462),(118,484),(92,468),(66,440),(46,430)),"bucket")
        for c,r in ((wrist,.052),(curl[1],.044)):
            d.ring((s*.138,c[1],c[2]),r,.007,"steel",rotation(z=90),18)
    hinge(p,*curl[1],.27,.036)
    root = Vector((0,*q(225,350)[::-1]))
    along = (Vector(cut)-root).normalized()
    up = Vector((0,along.z,-along.y))
    reached = (Vector(cut)-root).length
    def section(x,w,rows):
        # Backward-facing machine: the lip runs the other way round, so the rings do too.
        p.sweep([[root+Vector((x+e*w/2,0,0))+along*t+up*(v*h/2) for e,v in ((-1,-1),(1,-1),(1,1),(-1,1))] for t,h in rows][::-1],"steel")
    section(0,2*half+.02,((-.05,.028),(.02,.028),(.04,.010)))
    for i in range(4):
        x = (i-1.5)*.182
        section(x,.066,((-.07,.055),(.045,.060),(.06,.050)))
        section(x,.050,((.055,.045),(.12,.034),(reached,.010)))
    for x in (-.18,0,.18):
        for a,b in zip(shell[1:6],shell[2:7]):
            d.bar((x,a[1],a[0]),(x,b[1],b[0]),.05,.018,"alloy",.003)
    m.joint("Teeth",cut)
    cylinder(m,"Lift",lift,.090,.80,.76)
    cylinder(m,"Reach",reach,.080,.98,.98)
    cylinder(m,"Curl",curl,.070,1.02,1.0)
    z0,z1 = q(410,0)[0],q(262,0)[0]
    m.hit("Boom",(0,(foot[1]+elbow[1])/2,(z0+z1)/2),(.30,elbow[1]-foot[1]+.2,z1-z0))
    m.hit("Stick",(0,q(0,235)[1],q(200,0)[0]),(.28,2.2,1.45))
    m.hit("Bucket",(0,q(0,400)[1],q(160,0)[0]),(.63,1.0,.80))
    return cut


# ---- the machine ----
def running(m):
    p,d = m.body,m.parts["Detail"]
    for i,(z,r,rim,w,x) in enumerate(((FRONT,.507,.235,.34,.955),(REAR,.705,.365,.43,.945))):
        for s in SIDES:
            wheel(m.joint(f"Wheel{int(s>0)}{i}",(s*x,r,z)),s,r,rim,w,22 if i==0 else 24,.026 if i==0 else .036)
        axle(d,z,r,x-.30,1 if i==0 else -1,.075 if i==0 else .10)
    for s in SIDES:
        d.pipe((s*.22,.507,FRONT+.20),(s*.62,.507,FRONT+.17),.022,"silver",n=12)
        # Chassis rails, belly plate and the yellow rear frame uprights.
        p.block((s*.31,.79,.28),(.10,.26,3.3),"axle",.012)
        plate(p,s*.33,.09,line((1370,780),(1470,730),(1480,700),(1482,960),(1440,950),(1440,820),(1375,800)),"hull")
    p.block((0,.62,.10),(.55,.05,1.9),"axle",.010)
    d.pipe((0,.70,FRONT+.3),(0,.75,-.25),.035,"steel",n=14)
    d.rounded((0,.80,.05),(.42,.40,.62),"axle",.05)
    d.pipe((0,.75,.36),(0,.72,REAR-.3),.035,"steel",n=14)
    for s,tag in zip(SIDES,"LR"):
        m.hit("Track"+tag,(s*.945,.705,.13),(.45,1.41,3.4))


def nose(m):
    """Engine cover, grille and the loader tower cheeks."""
    p,d = m.body,m.parts["Detail"]
    top = [(895,545),(830,556),(700,612),(600,652),(520,685),(503,694)]
    for s in SIDES:
        plate(p,s*.375,.055,line((900,560),(830,570),(700,625),(505,700),(470,770),(432,835),(438,940),(560,900),(700,860),(900,815)),"hull")
    rows = []
    for px,py in top:
        z,y = at(px,py)
        rows.append([(-.41,y-.22,z),(.41,y-.22,z),(.41,y-.07,z),(.36,y-.012,z),(.22,y+.004,z),(.09,y+.010,z),(.075,y+.028,z),(-.075,y+.028,z),(-.09,y+.010,z),(-.22,y+.004,z),(-.36,y-.012,z),(-.41,y-.07,z)])
    p.sweep(rows,"hull")
    (z0,y0),(z1,y1) = at(503,700),at(440,838)
    p.sweep([[(-.40,y0+.02,z0),(.40,y0+.02,z0),(.40,y0-.10,z0+.25),(-.40,y0-.10,z0+.25)][::-1],
             [(-.40,y1+.30,z1+.05),(.40,y1+.30,z1+.05),(.40,y1+.20,z1+.30),(-.40,y1+.20,z1+.30)][::-1]],"hull")
    p.rounded((0,1.10,z1+.16),(.70,.58,.20),"axle",.03)
    for i in range(15):
        d.block(((i-7)*.040,1.12,z1+.055),(.012,.50,.018),"night",.003)
    for x in (-.17,.17):
        d.block((x,1.12,z1+.050),(.022,.54,.026),"axle",.004)
    d.rounded((0,1.17,z1+.038),(.14,.14,.012),"hull",.004)
    d.block((0,.66,z1+.08),(.82,.24,.16),"axle",.02)
    d.pipe((-.10,.66,z1-.01),(.10,.66,z1-.01),.030,"steel",n=14)
    for s in SIDES:
        for i in range(6):
            d.block((s*.405,1.50-.018*i,-.86+i*.10),(.010,.20-.018*i,.045),"night",.003)
        d.rounded((s*.300,at(0,760)[1],z1+.045),(.11,.08,.05),"axle",.012)
        d.rounded((s*.300,at(0,760)[1],z1+.018),(.090,.062,.012),"lamp",.006)
    # Exhaust stack through its collar in the cover, on the right.
    z = at(848,0)[0]
    d.pipe((.23,1.78,z),(.23,2.04,z),.055,"coal",n=20)
    d.pipe((.23,2.02,z),(.23,2.90,z),.040,"silver",n=20)
    d.tube([(.23,2.89,z),(.23,2.97,z),(.245,3.015,z+.02),(.30,3.03,z+.05)],.040,"silver",16)
    d.pipe((.29,3.028,z+.047),(.315,3.035,z+.058),.041,"silver",cap="night",n=16)
    d.bar((.23,1.96,z),(.23,1.99,z+.17),.03,.03,"axle",.004)
    m.hit("Engine",(0,1.30,-.85),(.86,1.10,1.55))


def loader(m):
    """The shovel at the nose, its arms and linkage. It stays in the road position."""
    p,d = m.body,m.parts["Detail"]
    arm = line((868,578),(700,592),(624,607),(500,700),(395,850),(287,1022),(280,1062),(298,1066),(340,1026),(455,905),(545,812),(620,770),(770,705),(868,640),(884,608))
    for s in SIDES:
        x = s*.48
        plate(p,x,.115,arm,"hull")
        for part in (arm[1:6],arm[7:13]):
            d.tube([(x+s*.060,y,z) for z,y in part],.007,"weld")
        for u in (x-s*.075,x+s*.075):
            plate(d,u,.020,line((600,528),(626,528),(632,600),(622,680),(624,776),(596,782),(568,676),(588,610)),"panel")
            plate(d,u,.018,line((342,822),(366,822),(428,946),(420,964),(402,958)),"panel")
        plate(d,x,.05,line((342,828),(362,842),(262,978),(240,968)),"panel")
        ram(d,x,at(613,536),at(355,834),.043,.70)
        ram(d,x+s*.10,at(848,785),at(512,828),.045,.72)
        d.bar((x+s*.02,at(818,664)[1],at(818,664)[0]),(x+s*.02,at(612,772)[1],at(612,772)[0]),.035,.055,"panel",.006)
        for q,w in (((848,607),.26),((593,672),.20),((613,536),.20),((609,772),.20),((818,664),.20),((414,951),.18),((287,1060),.20),((250,970),.16),((355,834),.20)):
            z,y = at(*q)
            d.pipe((x-w/2,y,z),(x+w/2,y,z),.040,"panel",n=18)
            d.pipe((x-w/2-.012,y,z),(x+w/2+.012,y,z),.024,"steel",n=14)
        for i in range(2):
            u = x+s*(.02-.03*i)
            d.tube([(u,at(0,py)[1]+.02,at(px,0)[0]) for px,py in ((860,575),(700,590),(626,604),(560,652))],.010,"rubber",8)
        # Uprights that carry arm and ram, tied to the frame.
        plate(p,s*.40,.05,line((900,560),(860,560),(800,620),(780,700),(800,830),(890,830)),"hull")
    z,y = at(560,740)
    p.pipe((-.44,y,z),(.44,y,z),.055,"hull",n=20)
    # Shovel: rolled shell, two cheeks, toe plate and bolted wear edge.
    shell = line((112,852),(168,852),(212,900),(262,962),(292,1030),(296,1070),(270,1113),(180,1117),(50,1118))
    back = line((50,1109),(180,1108),(262,1103),(284,1066),(280,1034),(252,970),(204,910),(160,862),(112,861))
    plate(p,0,2*HALF-.03,shell+back,"axle")
    for s in SIDES:
        plate(p,s*(HALF-.012),.024,shell+line((36,1117),(100,935),(108,870)),"axle")
        plate(d,s*(HALF+.002),.008,line((38,1115),(62,1062),(98,1100),(96,1115)),"steel")
        for q in ((66,1085),(84,1104)):
            z,y = at(*q)
            d.stud((s*HALF,y,z),(s,0,0),.012,"alloy")
        plate(d,s*.48,.17,line((262,962),(292,1030),(296,1070),(312,1062),(300,1000),(268,945)),"axle")
        ring = at(204,890)
        d.ring((s*.70,ring[1]+.05,ring[0]),.040,.010,"steel",rotation(z=90),16)
    z,y = at(48,1116)
    d.block((0,y+.002,z+.03),(2*HALF-.02,.020,.22),"steel",.004)
    studs(d,(-1.10,y+.012,z+.09),(1.10,y+.012,z+.09),12,.014,"alloy",(0,1,0))
    for x in (-.80,-.27,.27,.80):
        for a,b in zip(shell[1:6],shell[2:7]):
            d.bar((x,a[1],a[0]+.004),(x,b[1],b[0]+.004),.045,.016,"axle",.003)
    # One low box from the shovel's edge to the stabilisers.
    m.hit("Hull",(0,.53,(SLEW-3.0)/2),(2.2,.86,SLEW+2.6))


def body(m):
    p,d = m.body,m.parts["Detail"]
    # Tanks between the wheels, each with two steps, and the rear wings.
    for s in SIDES:
        plate(p,s*.76,.52,line((700,838),(780,815),(1036,800),(1000,975),(790,980),(745,975),(700,900)),"axle")
        d.rounded((s*1.022,at(0,895)[1],at(900,0)[0]),(.016,.34,.62),"trim",.010)
        for py,a,b in ((832,790,1010),(974,826,984)):
            z0,z1,y = at(a,0)[0],at(b,0)[0],at(0,py)[1]
            d.block((s*1.05,y,(z0+z1)/2),(.17,.035,z1-z0),"steel",.006)
            for i in range(11):
                d.block((s*1.05,y+.021,z0+.03+i*(z1-z0-.06)/10),(.15,.012,.016),"alloy",.003)
        wing = line((1026,800),(1048,742),(1108,680),(1180,640),(1260,624),(1370,638),(1452,680),(1480,716),(1440,712),(1330,696),(1235,690),(1140,712),(1078,760),(1046,800))
        plate(p,s*.89,.52,wing,"axle")
        for z,y in line((1240,690),(1400,708)):
            d.stud((s*1.152,y+.05,z),(s,0,0),.012,"steel")
        # Leg housings of the side-shift frame: a square ram each, foot stowed high.
        z = at(1503,0)[0]
        p.block((s*1.03,(at(0,617)[1]+at(0,958)[1])/2,z),(.17,at(0,617)[1]-at(0,958)[1],.17),"hull",.012)
        p.block((s*1.03,at(0,972)[1],z),(.13,.16,.13),"panel",.008)
        p.rounded((s*1.03,at(0,1002)[1],z),(.38,.055,.42),"hull",.02)
        d.pipe((s*1.03,at(0,972)[1],z-.09),(s*1.03,at(0,972)[1],z+.09),.030,"steel",n=16)
        for h in (1.60,.60):
            d.stud((s*1.03,h,z+.086),(0,0,1),.018,"steel")
        d.rounded((s*1.03,1.40,z+.090),(.10,.20,.02),"trim",.006)
        for x,tile in ((.72,"red"),(.82,"amber"),(.90,"red")):
            d.rounded((s*x,1.36,z+.045),(.085,.12,.03),tile,.010)
        p.block((s*.89,1.30,z-.10),(.16,.26,.18),"axle",.015)
    z = at(1503,0)[0]
    # The frame the king post slides on, clamped by its carriage.
    for y in (.66,1.22):
        p.block((0,y,z+.02),(2.02,.13,.11),"hull",.010)
        d.block((0,y+.066,z+.045),(1.90,.014,.050),"steel",.003)
    p.block((0,.94,z+.10),(.62,.74,.09),"hull",.014)
    for y in (.60,.76,1.10,1.26):
        plate(p,0,.30,[(z+.10,y-.022),(SLEW+.07,y-.022),(SLEW+.07,y+.022),(z+.10,y+.022)],"hull")
    for s in SIDES:
        for y in (.68,1.20):
            d.pipe((s*.24,y,z+.14),(s*.24,y,z+.18),.040,"steel",n=6)
        ram(d,s*.21,(z+.12,.93),(SLEW+.02,.87),.036,.6)
    for i in range(6):
        x = -.15+i*.06
        d.tube([(x,1.34,z+.06),(x,1.46,z+.22),(x*.8,1.40,SLEW-.08),(x*.6,1.18,SLEW+.02)],.013,"rubber",8)
    m.joint("TailLight",(.72,1.36,z+.065))


def cab(m):
    p,d = m.body,m.parts["Detail"]
    w,floor = 1.74,.98
    door = line((950,738),(932,695),(966,625),(934,568),(1000,276),(1186,276),(1186,622),(1120,650),(1060,712),(1030,738))
    side = line((1240,272),(1356,272),(1438,650),(1330,628),(1240,618))
    outline = line((915,758),(893,650),(904,560),(972,262),(1392,262),(1476,650),(1478,712),(1330,650),(1235,642),(1130,672),(1040,758))
    shell(p,m.joint("Glass"),0,w,outline,(door,side),{1:(.08,.03,9),2:(.08,.0,9),4:(.07,.06,9)},"axle")
    # Seat, consoles and levers turn as one to face the arm.
    seat = at(1165,0)[0]
    swivel = m.joint("Swivel_Detail",(0,floor,seat))
    cockpit(swivel,0,floor,seat,at(925,0)[0]+.10)
    p.block((0,floor-.03,at(1180,0)[0]),(1.62,.05,1.45),"axle",.01)
    d.rounded((0,1.32,at(925,0)[0]+.10),(.34,.68,.18),"axle",.03)
    column = Vector((0,1.62,at(925,0)[0]+.16)),Vector((0,1.90,at(925,0)[0]+.30))
    d.pipe(*column,.034,"axle",n=14)
    d.ring(column[1],.19,.014,"rubber",rotation(x=-27),32)
    for a,b in circle(3,.5):
        d.bar(column[1],column[1]+rotation(x=-27)@Vector((.18*a,0,.18*b)),.024,.012,"axle",.003)
    d.rounded((.62,1.55,at(1010,0)[0]),(.20,.55,.34),"trim",.03)
    # Roof: a yellow moulding that overhangs front and rear and folds down at the eaves.
    rows = []
    for px,py,low,half in ((918,262,268,.80),(930,248,266,.84),(972,234,260,.865),(1060,218,258,.87),(1160,213,258,.87),(1290,218,258,.87),(1390,236,260,.865),(1425,252,266,.84),(1434,264,270,.80)):
        z,top = at(px,py)
        eave = at(0,low)[1]
        rows.append([(-half,eave,z),(half,eave,z),(half-.02,min(top,eave+.055),z),(half-.12,top-.018*(top-eave)/.15,z),(half-.32,top,z),(-half+.32,top,z),(-half+.12,top-.018*(top-eave)/.15,z),(-half+.02,min(top,eave+.055),z)])
    p.sweep(rows[::-1],"hull")
    d.block((0,at(0,226)[1]+.035,at(1155,0)[0]),(.60,.016,.80),"panel",.006)
    for s in SIDES:
        u = s*(w/2+.004)
        for pane in (door,side):
            d.tube([(u,y,z) for z,y in pane+pane[:1]],.011,"rubber",7)
        d.bar((u,at(0,640)[1],at(1212,0)[0]),(u,at(0,270)[1],at(1212,0)[0]),.030,.075,"axle",.006)
        for py in (328,542):
            z,y = at(1210,py)
            d.rounded((u+s*.018,y,z),(.028,.10,.19),"axle",.010)
        d.tube([(u+s*.01,*at(968,300)[::-1]),(u+s*.06,*at(948,300)[::-1]),(u+s*.06,*at(905,500)[::-1]),(u+s*.06,*at(890,600)[::-1]),(u+s*.06,*at(893,650)[::-1]),(u+s*.01,*at(915,655)[::-1])],.016,"axle",10)
        z,y = at(942,624)
        d.rounded((u+s*.016,y,z),(.026,.17,.07),"trim",.012)
        d.block((u+s*.032,y,z),(.012,.11,.022),"alloy",.004)
        # Four lamps under each end of the roof, mirrors on their arms.
        for x in (.60,.36):
            for px,e in ((930,-1),(1424,1)):
                z,y = at(px,280)
                d.rounded((s*x,y+.015,z-e*.02),(.15,.095,.07),"trim",.012)
                d.rounded((s*x,y+.015,z+e*.018),(.125,.072,.012),"lamp",.005)
        d.tube([(u,2.62,at(985,0)[0]),(s*1.02,2.64,at(930,0)[0]),(s*1.05,2.52,at(925,0)[0])],.011,"axle",8)
        d.rounded((s*1.06,2.36,at(922,0)[0]),(.17,.30,.045),"trim",.018,rotation(y=s*14))
        d.rounded((s*1.06,2.36,at(922,0)[0]+.025),(.145,.27,.010),"steel",.006,rotation(y=s*14))
    z = at(1405,0)[0]
    d.pipe((-.55,3.00,z-.15),(-.55,3.04,z-.15),.055,"trim",n=16)
    d.pipe((-.55,3.035,z-.15),(-.55,3.15,z-.15),.048,"amber",tip=.041,n=16)
    z,y = at(935,600)
    d.bar((.12,y+.05,z-.05),(-.20,y+.72,z+.04),.014,.014,"axle",.002)
    m.joint("SeatDriver",(0,floor+SEAT,seat))
    m.joint("CabLight",(-.48,at(0,280)[1],at(1430,0)[0]))
    m.hit("Cab",(0,2.0,at(1190,0)[0]),(1.80,2.0,1.72))


def cx3():
    m = Assembly("FreeMole",dict(hull="d99a22",panel="c88d1f",weld="b98327",armor="c88d1f",axle="33322f",trim="272623",bucket="2d2c29",
                 steel="6b6456",alloy="4d483f",rim="d49620",hub="33322f",coal="22211f"),screen=(.87,1.55,2.75),spray=1.15)
    m.joint("Detail")
    running(m)
    nose(m)
    loader(m)
    body(m)
    cab(m)
    cut = backhoe(m,SLEW,.29,extending=True)
    breach(m,(-.08,1.90,-.55),.33)
    debris(m,1.15,2.2)
    low = min(v[2] for v in m.body.verts)
    assert abs(low+2.81)<.03,low
    top = max(v[1] for v in m.parts["Stick"].verts)
    assert abs(top-3.61)<.05,top
    return m,cut


def master():
    m,cut = cx3()
    m.build(service=1.,dust=.85,fuel=[(.95,.2,1.05)],
            wear=[((0,1.9,.5),(1.2,1.6,1.6)),((0,-cut[2],1.9),(1.8,2.0,1.6)),((1.03,.35,.6),(2.6,2.2,3.0)),((-1.03,.35,.6),(2.6,2.2,3.0))],
            exhaust=((.31,.35,3.03),(3.37,3.46,4.)))


if __name__=="__main__":
    master()
