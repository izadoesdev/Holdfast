"""PLA PLL-05 6x6, rear two-man gun-mortar turret on the WZ-551 chassis.

Army Recognition gives 6.695 x 2.800 m. Weaponsystems rounds the length
to 6.70 m and gives 2.82 m to the cupola, 1.90 + 1.90 m wheelbase,
14.00 x 20 singles, 410 mm clearance and the QJC-88 fit used here.
https://www.armyrecognition.com/military-products/army/artillery-vehicles-and-weapons/mortar-carrier/pll05-china-uk
https://weaponsystems.net/system/146-PLL05

The 2.44 m track is inferred from the WZ-551. The aft photograph confirms
the single right-hinged door and shows a plain leaf on the mortar carrier.
The first axle setback, loaded tyre radius and section, armour slopes,
pivots, fighting seats, gun projection and stowed propulsor detail are
estimates from the following photographs and the Type 92 side drawing.
https://www.army-guide.com/eng/product.php?printmode=1&prodID=1860
https://warwheels.net/images/ChinesePLA_WheeledPersonnelCarriersMorgan.pdf#page=6
Port profile, starboard front, deck and cupola
https://commons.wikimedia.org/wiki/File:PLL-05_Self-propelled_gun-mortar_202307.jpg
https://commons.wikimedia.org/wiki/File:PLL-05_self-propelled_gun-mortar.jpg
https://album.udn.com/community/img/PSN_PHOTO/YST2000/f_4237519_1.jpg
Stern door, tool mounts, turret cutout and right-hand pintle
https://commons.wikimedia.org/wiki/File:Masters_of_artillery_fire_10.jpg
https://commons.wikimedia.org/wiki/File:Masters_of_artillery_fire_15.jpg
Bow, slanted turret cheeks, port exhaust, stern shrouds
https://photo.weaponsystems.net/image/s-carousel/n-ar_spm_pll05_m3.jpg/--/img/ws/ar_spm_pll05_m3.jpg
https://photo.weaponsystems.net/image/s-carousel/n-ar_spm_pll05_v1.jpg/--/img/ws/ar_spm_pll05_v1.jpg
Fighting crew placement and alternative commander's riding position
https://kknews.cc/military/j3xel.html
"""
from math import cos, sin, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs

BOW, STERN = -3.3475,3.3475
AXLES = (-1.73,.17,2.07)
GAUGE, RADIUS, HALF_TYRE = 1.22,.61,.178
ROOF, CUPOLA = 2.018,2.82
PIVOT = (0,ROOF,1.128)
GUN = (0,2.377,.129)
TIP = (0,GUN[1],-2.835)
RING = (.491,2.658,1.360)
PINTLE = (RING[0],3.109,.740)
FLANKS = tuple(zip(SIDES,"LR"))


def tyre(p,s):
    x,y,z = p.pivot
    def axle(t):
        return x+s*t,y,z
    p.lathe(axle(-HALF_TYRE),axle(HALF_TYRE),
            [(0,.269),(.004,.411),(.031,.507),(.095,.563),(.18,.585),
             (.82,.585),(.905,.563),(.969,.507),(.997,.411),(1,.294),(.967,.263)],"rubber",44)
    # Interlocking tread blocks, with each outer shoulder falling away from
    # the rolling diameter. Both front steering axles have identical singles.
    for i in range(30):
        for hand in SIDES:
            for lo,hi,phase,skew in ((.002,.089,0,.022),(.096,.153,.44,-.013)):
                a = tau*(i+phase+hand*.216)/30
                def lug(u,v,d):
                    t = a+(v+skew*(u-lo)/(hi-lo))/RADIUS
                    r = RADIUS-d-max(0,u-.114)*1.13
                    return (x+hand*u,y+r*cos(t),z+r*sin(t))
                block = [(lo,-.022),(lo+.017,-.041),(hi,-.041),
                         (hi,.025),(hi-.017,.043),(lo,.043)]
                p.sweep([[lug(u,v,d) for u,v in block[::hand]] for d in (.036,0)],"rubber")
    for r,t in ((.309,.178),(.368,.177),(.487,.169)):
        p.ring(axle(t),r,.005,"rubber",rotation(z=90),36)
    # Pressed rim, recessed drum, ventilation holes and the ten wheel nuts.
    p.lathe(axle(-.121),axle(.173),[(0,.261),(.986,.281),(1,.273),(.961,.247),
            (.741,.225),(.723,.19),(.897,.149),(.907,.085)],"hub",40)
    p.pipe(axle(.142),axle(.169),.103,"armor",tip=.08,n=20)
    p.pipe(axle(.169),axle(.18),.058,"alloy",tip=.052,n=16)
    for a,b in circle(10):
        p.pipe((x+s*.094,y+a*.208,z+b*.208),(x+s*.107,y+a*.208,z+b*.208),
               .031,"night",tip=.027,n=10)
        p.stud((x+s*.143,y+a*.126,z+b*.126),(s,0,0),.017,"alloy")
    for a,b in circle(8):
        p.stud((x+s*.163,y+a*.085,z+b*.085),(s,0,0),.009,"hub")


def running_gear(m):
    p,d = m.body,m.parts["Detail"]
    for s,side in FLANKS:
        tag = f"Wheel{int(s>0)}0"
        x = s*GAUGE
        tyre(m.joint(tag,(x,RADIUS,AXLES[0])),s)
        for i,z in enumerate(AXLES):
            if i:
                m.copies.append((tag[:-1]+str(i),tag,(x,RADIUS,z),0))
            p.pipe((s*.687,.71,z),(s*1.153,RADIUS,z),.097,"axle",n=12)
            d.pipe((s*.976,RADIUS,z),(s*1.117,RADIUS,z),.194,"axle",n=14)
            for h in (.516,.773):
                for k in SIDES:
                    d.bar((s*.726,h+.038,z+k*.239),(s*1.035,h,z),.052,.046,"axle")
            d.pipe((s*.934,.715,z+.102),(s*.885,1.292,z+.191),.052,"coal")
            d.pipe((s*.934,.715,z+.102),(s*.909,.991,z+.144),.064,"steel")
        m.hit("Track"+side,(x,RADIUS,AXLES[1]),(2*HALF_TYRE,2*RADIUS,3.8+2*RADIUS))


def arches(p,s):
    # The outer skin slopes inward between wheels. Individual wells remain
    # open to the suspension, with an angled return ahead of the front axle.
    edge = [(-3.306,1.415),(-2.732,.704),(-2.563,.593)]
    for i,z in enumerate(AXLES):
        edge.extend([(z-.739,.561),(z-.739,.905),(z-.539,1.228),
                     (z-.294,1.364),(z+.296,1.364),(z+.543,1.228),(z+.747,.901)])
        if i<2:
            edge.extend([(z+.747,.561),(z+.823,.476),(z+1.088,.476)])
    edge.extend([(2.841,1.328),(STERN-.06,1.328),(STERN-.06,1.445),(-3.306,1.445)])
    def skin(z,y):
        return s*(1.397-.206*max(0,1.37-y)),y,z
    loops = [[(s*.862,y,z) for z,y in edge],[skin(z,y) for z,y in edge]]
    p.sweep(loops[::s],"hull")
    for z in AXLES:
        p.tube([(s*(1.388-.206*max(0,1.37-y)),y,z+dz)
                for dz,y in ((-.719,.943),(-.54,1.234),(-.294,1.372),
                             (.298,1.372),(.546,1.234),(.719,.943))],.012,"weld")


def hull(m):
    p = m.body
    # Boat keel and two inclined facets at the waterline.
    p.hull([(.41,1.479,5.384,.104,0,.213),(.652,1.804,5.829,.115,0,.144),
            (1.429,1.808,6.293,.046,0,-.139)],"armor")
    p.hull([(.59,2.265,.221,.039,0,-2.541),(1.423,2.781,.659,.055,0,-2.987)],
           "hull")
    p.hull([(1.411,2.793,6.272,.054,0,-.178),(1.458,2.8,6.28,.051,0,-.18)],"hull")
    p.hull([(1.45,2.797,5.79,.069,0,.054),(ROOF,2.372,5.331,.066,0,.2775)],
           "hull",top="panel")
    for s in SIDES:
        arches(p,s)
    m.hit("Hull",(0,1.223,-.014),(2.779,1.604,6.565))
    m.hit("Engine",(-.446,1.387,-.969),(1.413,1.198,1.209))


def bow(m):
    p,d = m.body,m.parts["Detail"]
    # Hinged trim vane stowed on the waterline shelf, with two lifting rams.
    p.rounded((0,1.467,BOW+.2895),(2.193,.046,.579),"panel",.008,cut=.053)
    d.pipe((-1.076,1.487,-3.321),(1.076,1.487,-3.321),.017,"hub",n=12)
    slope = rotation(x=38.6)
    for s,side in FLANKS:
        x = s*.534
        d.pipe((x-.133,1.481,-2.81),(x+.133,1.481,-2.81),.027,"hub")
        d.bar((x,1.493,-2.81),(x,1.494,-3.139),.045,.019,"armor")
        d.pipe((s*1.319,1.401,-3.206),(s*1.192,1.474,-2.871),.036,"hub")
        d.handle((s*1.021,.858,-2.886),.209,.057,.024,"hub",rotation(x=-50))
        # Raked armoured windscreen and the forward-folded shutter above it.
        p.rounded((x,1.749,-2.628),(.895,.581,.055),"hub",.019,slope)
        d.rounded((x,1.756,-2.656),(.828,.514,.039),"trim",.016,slope)
        d.rounded((x,1.762,-2.676),(.769,.461,.023),"glass",.009,slope)
        d.bar((x-.254,1.621,-2.824),(x+.047,1.679,-2.776),.022,.019,"night")
        d.bar((x+.047,1.679,-2.778),(x+.253,1.818,-2.665),.018,.012,"coal")
        for a in SIDES:
            d.pipe((x+.251*a-.068,1.956,-2.506),(x+.251*a+.068,1.956,-2.506),.022,"alloy")
        d.rounded((x,1.973,-2.739),(.862,.042,.496),"armor",.01,rotation(x=5))
        d.block((x,2.001,-2.819),(.257,.024,.059),"hub",.008,rotation(x=5))
        d.bar((x+s*.37,1.821,-2.608),(x+s*.37,1.979,-2.92),.015,.018,"alloy")
        # Paired circular lenses inside the original tubular lamp cage.
        x = s*1.178
        d.rounded((x,1.66,-2.818),(.368,.382,.207),"hub",.022)
        for dx,r,y,tile in ((-.058,.101,1.646,"lamp"),(.109,.041,1.708,"amber")):
            z = -2.985
            u = x+s*dx
            d.pipe((u,y,-2.881),(u,y,z),r+.014,"alloy",n=18)
            d.pipe((u,y,z),(u,y,z-.016),r,"steel",cap=tile,n=18)
            d.ring((u,y,z-.017),r,.009,"trim",rotation(x=90),18)
        for j in range(5):
            u = x+(j-2)*.084
            d.tube([(u,1.49,-2.98),(u,1.545,-3.037),(u,1.8,-3.037),
                    (u,1.86,-2.977),(u,1.854,-2.804)],.009,"hub")
        for y in (1.55,1.678,1.797):
            d.pipe((x-.169,y,-3.035),(x+.169,y,-3.035),.009,"armor",n=7)
        d.pipe((s*1.335,1.713,-2.813),(s*1.373,1.713,-2.813),.048,"armor",cap="amber",n=14)
        # Rear-view mirror and side block, below the shallow cab roof.
        d.tube([(s*1.355,1.571,-2.419),(s*1.505,1.606,-2.589),
                (s*1.509,1.854,-2.602)],.015,"alloy")
        d.rounded((s*1.523,1.838,-2.604),(.161,.294,.053),"hub",.023,rotation(y=s*19))
        d.rounded((s*1.534,1.838,-2.573),(.139,.264,.017),"glass",.008,rotation(y=s*19))
        d.rounded((s*1.296,1.743,-2.194),(.043,.244,.301),"hub",.013,rotation(z=s*20.4))
        d.block((s*1.318,1.746,-2.194),(.028,.181,.239),"glass",.011,rotation(z=s*20.4))
        d.handle((s*1.276,1.819,-1.471),.22,.047,.013,"armor",rotation(y=90,z=-s*72))
        x,z = s*.601,-1.947
        p.pipe((x,2.012,z),(x,2.062,z),.329,"hub",n=32)
        d.ring((x,2.063,z),.297,.012,"trim",n=32)
        lid = m.joint("Hatch"+str(int(s>0)),(x,2.078,z+.298))
        lid.lathe((x,2.055,z),(x,2.108,z),[(0,.303),(.45,.309),(.9,.285),(1,.231)],"hull",28)
        lid.pipe((x-.13,2.078,z+.298),(x+.13,2.078,z+.298),.025,"hub",cap="alloy")
        lid.handle((x,2.106,z-.146),.131,.031,.011,"armor")
        for j in range(3):
            d.block((x+.145*(j-1),2.052,z-.323),(.134,.069,.092),"armor",.006,front="glass")


def machinery(m):
    d = m.parts["Detail"]
    for x,z,w,h in ((-.566,-1.343,.764,.352),(-.565,-.766,.819,.66),(.528,-1.175,.716,.693)):
        d.rounded((x,2.027,z),(w+.072,.043,h+.034),"hub",.009)
        d.block((x,2.053,z),(w,.01,h),"night",.007)
        count = round(h/.036)
        for i in range(count):
            d.block((x,2.069,z+(i+.5-count/2)*h/count),(w-.01,.024,.026),"armor",
                    .003,rotation(x=24))
        for s in SIDES:
            d.block((x+s*w*.314,2.082,z),(.019,.011,h),"steel")
            studs(d,(x+s*(w/2+.016),2.049,z-h/2),(x+s*(w/2+.016),2.049,z+h/2),5,.009,"hub",(0,1,0))
    d.rounded((.593,2.034,-.585),(.661,.032,.361),"panel",.011)
    d.pipe((.623,2.047,-.591),(.623,2.088,-.591),.104,"armor",cap="hub",n=18)
    d.handle((.623,2.088,-.591),.086,.024,.008,"steel")
    # Port exhaust duct with the perforated heat guard and dark outlet.
    d.pipe((-1.218,1.81,-.038),(-1.322,1.831,-.038),.122,"armor",n=20)
    d.tube([(-1.312,1.842,-.051),(-1.355,1.876,.026),
            (-1.354,1.87,.178),(-1.347,1.864,1.977)],.058,"steel",12)
    d.pipe((-1.35,1.868,.319),(-1.35,1.868,1.908),.092,"hub",n=18)
    for z in (.356,1.144,1.876):
        d.pipe((-1.35,1.868,z-.026),(-1.35,1.868,z+.026),.098,"armor",n=18)
        d.block((-1.264,1.832,z),(.169,.117,.07),"alloy",.008)
    for i in range(23):
        z = .416+i*.062
        for y in (1.844,1.892):
            d.block((-1.44,y,z),(.009,.021,.037),"trim",.004)
    d.pipe((-1.347,1.864,1.973),(-1.374,1.851,2.067),.061,"coal",cap="night",n=16)
    d.pipe((1.22,1.851,-.405),(1.302,1.851,-.405),.094,"armor",cap="hub",n=18)
    d.pipe((1.22,1.799,-.318),(1.306,1.799,-.318),.037,"hub",n=12)
    for s,side in FLANKS:
        # Split-height service doors between the two steering axles.
        z = (AXLES[0]+AXLES[1])/2
        door = m.joint("CabDoor"+side,(s*1.371,1.108,z-.19))
        for p,w,tile in ((d,.429,"trim"),(door,.368,"hull")):
            x = 1.322 if p is d else 1.347
            p.rounded((s*x,1.001,z),(.041,.828,w),tile,.019,rotation(z=-s*11.6))
        door.handle((s*1.425,1.366,z+.047),.111,.036,.012,"steel",rotation(z=-s*90))
        door.tube([(s*1.269,.661,z-.119),(s*1.375,.589,z-.119),
                   (s*1.375,.589,z+.119),(s*1.269,.661,z+.119)],.014,"hub")
        for y in (.774,1.248):
            x = s*(1.354+.204*(y-1.))
            door.pipe((x,y-.051,z-.196),(x+s*.021,y+.051,z-.196),.017,"armor")
        d.tube([(s*1.313,1.741,-1.095),(s*1.382,1.621,-.95),
                (s*1.35,1.583,-.71),(s*1.308,1.732,-.557)],.011,"alloy")
        for z in (-.43,.454,2.091,2.652):
            d.stud((s*1.282,1.784,z),(s,.33,0),.018,"hub")
        studs(d,(s*1.395,1.462,-2.44),(s*1.395,1.462,2.923),20,.01,"hub",(s,.23,0))
        d.tube([(s*1.178,ROOF,-2.179),(s*1.178,ROOF,2.925)],.008,"weld")
    for z in (1.627,2.154,2.826):
        for y in (1.533,1.901):
            x = 1.394-(y-1.45)*.374
            d.handle((x,y,z),.086,.034,.009,"hub",rotation(y=90,z=-70))


def propulsor(p,s):
    # Stowed sideways on the road. Sweep the annulus without end caps so the
    # blades, hub and struts can be seen through both ends of the shroud.
    z,y = 3.049,1.027
    n = 28
    start = len(p.verts)
    for x,r in ((1.075,.267),(1.376,.267),(1.376,.244),(1.075,.244)):
        p.verts.extend([(s*x,y+a*r,z+b*r) for a,b in circle(n)])
    for k in range(4):
        a,b = start+k*n,start+(k+1)%4*n
        for i in range(n):
            j = (i+1)%n
            p.face((a+i,a+j,b+j,b+i)[::s],"hub" if k else "armor")
    p.pipe((s*.886,y,z),(s*1.332,y,z),.066,"alloy",tip=.048,cap="hub",n=18)
    for i in range(4):
        turn = rotation(x=90*i+24)
        c = Vector((s*1.233,y,z))
        p.rounded(c+turn @ Vector((0,.129,0)),(.033,.199,.092),"steel",.013,
                  turn @ rotation(y=s*22))
        p.bar((s*1.092,y,z),Vector((s*1.092,y,z))+turn @ Vector((0,.25,0)),.023,.024,"hub")
    p.rounded((s*1.093,1.107,3.012),(.136,.486,.118),"hub",.014)
    p.bar((s*.902,.711,2.799),(s*1.096,.975,3.012),.052,.07,"armor")
    p.pipe((s*1.014,.78,3.011),(s*1.177,.78,3.011),.062,"steel",cap="hub",n=16)


def stern(m):
    p,d = m.body,m.parts["Detail"]
    # Leave an inset doorway between the aft corners, clear of the hinges.
    p.hull([(.41,1.44,.318,.041,0,2.736),(.721,1.782,.414,.056,0,3.028)],"armor")
    p.rounded((0,1.306,2.994),(.938,1.243,.056),"coal",.016)
    p.rounded((0,1.963,3.129),(2.342,.11,.398),"hull",.018)
    p.block((0,.708,3.106),(1.035,.069,.317),"hub",.011)
    for s,side in FLANKS:
        p.hull([(.639,.424,.419,.042,s*.675,3.006),
                (1.436,.454,.456,.033,s*.69,3.059)],"armor")
        p.hull([(1.327,.921,.459,.018,s*.935,3.118),
                (1.45,.924,.448,.018,s*.938,3.115),
                (ROOF,.704,.381,.021,s*.834,3.132)],"hull")
        d.block((s*.462,1.322,3.211),(.056,1.215,.096),"hub",.012)
        d.rounded((s*1.008,1.619,3.334),(.326,.148,.021),"hub",.008)
        d.rounded((s*.958,1.621,3.343),(.147,.098,.009),"red",.004)
        d.rounded((s*1.111,1.621,3.343),(.097,.098,.009),"amber",.004)
        for z in (2.714,3.166):
            d.handle((s*.961,2.01,z),.156,.041,.013,"armor")
        d.pipe((s*.619,.829,3.248),(s*.769,.829,3.248),.024,"steel")
        d.tube([(s*.633,.829,3.238),(s*.661,.745,3.285),
                (s*.728,.745,3.285),(s*.752,.829,3.238)],.016,"hub")
        # Pioneer tools are on the fixed aft pillars, leaving the full door free.
        for x in (.619,.794):
            d.pipe((s*x,.957,3.317),(s*x,1.793,3.317),.021,"wood",n=9)
            for h in (1.034,1.627):
                d.block((s*x,h,3.294),(.096,.048,.095),"hub",.008)
                d.stud((s*x,h,3.34),(0,0,1),.01,"steel")
        d.rounded((s*.619,.92,3.304),(.124,.169,.039),"alloy",.012,cut=.029)
        d.handle((s*.619,1.785,3.314),.098,.065,.012,"hub")
        d.tube([(s*.676,1.733,3.318),(s*.748,1.783,3.318),
                (s*.837,1.796,3.318),(s*.938,1.775,3.318)],(.008,.025,.026,.008),"steel",8)
        propulsor(d,s)
    door = m.joint("DoorL",(.449,1.315,3.281))
    door.rounded((0,1.322,3.251),(.878,1.146,.089),"panel",.029,cut=.05)
    door.rounded((0,1.323,3.197),(.793,1.036,.022),"armor",.011)
    door.rounded((0,1.322,3.298),(.811,1.084,.019),"hub",.007,cut=.054)
    door.rounded((0,1.322,3.306),(.758,1.032,.018),"panel",.007,cut=.047)
    door.handle((-.322,1.299,3.289),.179,.042,.012,"hub",rotation(z=90) @ rotation(x=90))
    door.handle((-.321,1.299,3.193),.179,.041,.012,"hub",rotation(x=-90))
    for y in (.924,1.303,1.714):
        door.block((.372,y,3.293),(.151,.073,.036),"hub",.008)
        door.pipe((.449,y-.053,3.281),(.449,y+.053,3.281),.027,"hub",cap="steel")
        door.stud((.327,y,3.309),(0,0,1),.012,"steel")
    d.tube([(-.267,.708,3.19),(-.222,.592,3.292),(.222,.592,3.292),
            (.267,.708,3.19)],.023,"steel",10)
    d.block((0,.589,3.27),(.462,.032,.106),"grip",.009)
    m.joint("TailLight",(.958,1.621,STERN))


def mortar(m):
    # The trunnion turns in the turret's open slot. The round shield rotates
    # with it, while the plain, stepped tube recoils on a separate pivot.
    x,y,z = GUN
    c = m.joint("Cradle",GUN)
    c.pipe((-.263,y,z),(.263,y,z),.261,"armor",n=36)
    c.pipe(GUN,(0,y,-.211),.174,"hub",tip=.142,n=28)
    c.pipe((0,y,-.193),(0,y,-.225),.153,"armor",cap="trim",n=28)
    for a,b in circle(12):
        c.stud((a*.138,y+b*.138,-.225),(0,0,-1),.01,"steel")
    for s in SIDES:
        c.pipe((s*.201,y,z),(s*.232,y,z),.269,"hub",n=32)
        c.bar((s*.161,y+.103,z),(s*.108,y+.087,-.153),.033,.031,"weld")
    b = m.joint("Emitter",TIP)
    b.lathe((0,y,-.112),TIP,[(0,.116),(.318,.112),(.324,.103),(.657,.098),
            (.663,.091),(.927,.086),(.931,.082),(.993,.082),(1,.079),(1,.06),
            (.884,.06)],"hull",36,top="night")
    for z,r in ((-1.011,.108),(-1.928,.102),(-2.627,.089)):
        b.pipe((0,y,z+.016),(0,y,z-.016),r,"armor",n=32)
    b.pipe((0,y,TIP[2]+.32),(0,y,TIP[2]+.003),.0595,"night",n=32)


def turret(m):
    p = m.joint("Turret",PIVOT)
    d = m.joint("Turret_Detail",PIVOT)
    p.pipe((0,2.004,PIVOT[2]),(0,2.09,PIVOT[2]),.994,"hub",n=52)
    d.ring((0,2.039,PIVOT[2]),.992,.013,"alloy",n=52)
    def plate(y,w,nose,tail):
        half = [(.246,.428),(.246,nose),(.703,nose),(.91*w,nose+.124),
                (w,nose+.389),(w,tail-.304),(.822*w,tail),(.302,tail)]
        return [(-x,y,z) for x,z in half[::-1]]+[(x,y,z) for x,z in half]
    crown = plate(2.659,1.021,.151,2.208)
    p.sweep([plate(2.067,1.13,-.077,2.306),plate(2.139,1.139,-.047,2.303),crown],
            "hull",top="panel")
    d.tube(crown+crown[:1],.008,"weld")
    # Dark backing and slim elevating-shield flanges leave the open sector
    # over the barrel clear, including the steep gun-mortar firing pose.
    d.block((0,2.354,.429),(.491,.544,.012),"night")
    for s,side in FLANKS:
        d.bar((s*.259,2.089,-.079),(s*.259,2.656,.135),.037,.053,"armor")
        for a,b in circle(12):
            d.stud((s*.286,2.387+.252*a,.151+.239*b),(s,0,0),.012,"hub")
        # Angled side loading port, latch and grab iron.
        d.rounded((s*1.086,2.378,.808),(.04,.211,.326),"armor",.014,rotation(z=s*12.7))
        d.rounded((s*1.108,2.382,.808),(.021,.162,.277),"panel",.009,rotation(z=s*12.7))
        d.pipe((s*1.087,2.497,.746),(s*1.087,2.497,.87),.013,"steel")
        d.handle((s*1.119,2.199,1.132),.512,.052,.014,"hub",rotation(y=90,z=-s*79))
        d.handle((s*.807,2.658,1.821),.144,.051,.014,"hub",rotation(y=90))
        # Both sockets sit on the rear left basket rail, outside the QJC's sweep.
        u,v = (-.881,2.541) if s<0 else (-.744,2.673)
        d.rounded((u,2.627,v),(.117,.052,.125),"armor",.009)
        d.lathe((u,2.652,v),(u,2.767,v),
                [(0,.046),(.371,.047),(.423,.031),(.927,.031),(1,.016)],"alloy",12)
        d.pipe((u,2.763,v),(u+s*.103,4.057,v+.261),.009,"trim",tip=.004,n=7)
        centre = Vector((s*1.079,2.356,.409))
        axis = Vector((s*.121,.126,-.292))
        bank = m.joint("Smoke"+side,centre+axis*1.018)
        bank.rounded((s*1.045,2.381,.369),(.147,.393,.181),"armor",.012,rotation(14,-s*19,s*11))
        for i in (-1,0,1):
            start = centre+Vector((-s*.026,.119,.046))*i
            bank.lathe(start,start+axis,[(0,.059),(.186,.059),(.219,.048),
                       (.878,.048),(.894,.055),(1,.054)],"hub",14,top="alloy")
            bank.pipe(start+.998*axis,start+1.018*axis,.043,"armor",cap="coal",n=14)
            bank.stud(start+1.013*axis,axis.normalized(),.011,"hub")
    m.hit("Turret",(0,2.355,1.128),(2.221,.612,2.336))
    mortar(m)


def bustle(d):
    # The open wire basket stands free above the rear hull. It has no floor plate.
    path = [(-.857,2.144),(-.881,2.541),(-.759,2.673),(.759,2.673),
            (.881,2.541),(.857,2.144)]
    for y in (2.171,2.278,2.384,2.491,2.597):
        d.tube([(x,y,z) for x,z in path],.011,"hub")
    for i in range(-6,7):
        x = i*.124
        d.tube([(x,2.156,2.288),(x,2.156,2.648),(x,2.184,2.676),(x,2.605,2.676)],
               .008,"alloy")
    for s in SIDES:
        d.pipe((s*.881,2.177,2.541),(s*.881,2.599,2.541),.014,"hub")
        d.bar((s*.758,2.139,2.231),(s*.88,2.171,2.541),.031,.027,"armor")
        d.bar((s*.758,2.568,2.18),(s*.868,2.594,2.412),.023,.024,"armor")
        d.block((s*.511,2.383,2.274),(.343,.215,.039),"armor",.012,rotation(x=-9))
    d.rounded((0,2.363,2.263),(.471,.393,.044),"hub",.014,rotation(x=-9))
    d.handle((0,2.388,2.289),.168,.047,.012,"steel",rotation(x=90))


def cupolas(m):
    d = m.parts["Turret_Detail"]
    for s,label in zip(SIDES,("Gunner","Loader")):
        x,z = s*RING[0],RING[2]
        y = CUPOLA-(.045 if s<0 else .079)
        d.lathe((x,2.641,z),(x,y,z),[(0,.396),(.313,.392),(.48,.35),(1,.349)],"armor",32)
        d.ring((x,y-.012,z),.349,.014,"hub",n=32)
        d.pipe((x,y-.004,z),(x,y+.006,z),.313,"night",n=32)
        lid = m.joint(label+"Hatch",(x,y+.019,z+.303))
        lid.lathe((x,y,z),(x,y+.045,z),[(0,.309),(.363,.325),(.781,.305),(1,.244)],"panel",32)
        if s<0:
            assert abs(max(v[1] for v in lid.verts)-CUPOLA)<.001
        lid.pipe((x-.122,y+.02,z+.303),(x+.122,y+.02,z+.303),.024,"steel",n=12)
        lid.handle((x,y+.044,z-.139),.145,.036,.009,"hub")
        for a,b in circle(12):
            d.stud((x+.369*a,2.681,z+.369*b),r=.012,tile="hub")
        for i in (-1,0,1):
            a = i*.437
            u,v = x+.369*sin(a),z-.369*cos(a)
            d.block((u,2.702,v),(.128,.073,.087),"hub",.009,rotation(y=-i*25),front="glass")
            d.block((u,2.741,v),(.145,.013,.105),"armor",.004,rotation(y=-i*25))
    x,z = -.536,.608
    sight = m.joint("Sight",(x,2.657,z))
    # The low sight pedestal fits under the depressed cupola gun.
    sight.lathe((x,2.649,z),(x,2.764,z),
                [(0,.146),(.206,.138),(.262,.107),(.942,.11),(1,.121)],"hub",18)
    sight.rounded((x,2.790,z-.019),(.209,.112,.216),"panel",.015)
    sight.block((x,2.786,z-.126),(.148,.071,.028),"alloy",.008,front="glass")
    sight.block((x,2.854,z-.048),(.227,.019,.235),"armor",.009)
    d.pipe((-.36,2.475,.124),(-.36,2.475,.009),.063,"hub",cap="glass",n=18)
    d.tube([(-.312,2.52,.053),(-.386,2.632,.109),(-.619,2.665,.171),
            (-.67,2.664,.397)],.013,"weld")
    bustle(d)


def qjc88(m):
    # Exposed right-hand pintle. Feed box and elevation fork carry the gun
    # without following its short recoil. All three are independent of mortar pitch.
    x,y,z = PINTLE
    post = m.joint("RoofTurret",RING)
    foot = Vector((x,2.698,RING[2]-.398))
    head = Vector((x,y-.091,z))
    post.lathe(foot,head,[(0,.102),(.112,.101),(.175,.061),
               (.669,.058),(.722,.038),(1,.038)],"hub",18)
    for s in SIDES:
        post.bar(foot.lerp(head,.87),(x+s*.084,y+.012,z),.033,.056,"armor")
        post.pipe((x+s*.061,y,z),(x+s*.102,y,z),.027,"steel",cap="hub",n=12)
    c = m.joint("RoofCradle",PINTLE)
    c.rounded((x,y-.072,z),(.165,.092,.408),"armor",.01)
    c.bar((x,y-.111,z+.138),(x+.188,y-.183,z+.138),.046,.043,"alloy")
    c.rounded((x+.196,y-.051,z+.024),(.173,.238,.308),"olive",.018)
    c.rounded((x+.196,y+.056,z+.024),(.192,.036,.319),"hub",.007)
    c.handle((x+.195,y+.071,z+.024),.128,.027,.009,"steel",rotation(y=90))
    for k in (-1,1):
        c.block((x+.282,y-.052,z+.026+k*.084),(.018,.235,.026),"web",.005)
    for i in range(6):
        u,h = x+.046+.019*i,y+.045+.036*sin(i*.494)
        c.pipe((u,h,z-.074),(u,h,z+.031),.009,"steel",n=7)
    gun = m.joint("RoofEmitter",(x,y,z-1.106))
    gun.rounded((x,y,z+.055),(.11,.137,.615),"alloy",.008)
    gun.rounded((x,y+.078,z+.006),(.095,.034,.39),"steel",.006)
    gun.pipe((x,y,z-.229),(x,y,z-1.013),.023,"steel",tip=.016,n=14)
    gun.pipe((x,y,z-.241),(x,y,z-.445),.041,"coal",tip=.034,n=14)
    gun.pipe((x,y-.048,z-.236),(x,y-.048,z-.798),.014,"alloy",n=10)
    gun.pipe((x,y,z-.767),(x,y,z-.839),.036,"trim",n=12)
    gun.bar((x,y-.048,z-.787),(x,y+.085,z-.787),.033,.052,"alloy")
    gun.ring((x,y+.093,z-.787),.022,.006,"alloy",rotation(x=90),12)
    gun.lathe((x,y,z-.984),gun.pivot,[(0,.028),(.511,.024),(.939,.036),
              (1,.035),(1,.022),(.71,.015)],"alloy",16,top="night")
    gun.ring((x,y+.126,z+.119),.035,.007,"trim",rotation(x=90),14)
    gun.pipe((x,y+.126,z+.128),(x,y+.126,z+.11),.027,"alloy",cap="glass",n=14)
    for s in SIDES:
        gun.bar((x,y,z+.324),(x+s*.091,y,z+.416),.028,.028,"steel")
        gun.pipe((x+s*.091,y-.063,z+.416),(x+s*.091,y+.059,z+.416),.019,"rubber")
    gun.pipe((x-.052,y+.013,z+.147),(x-.121,y+.066,z+.192),.013,"steel")
    gun.pipe((x-.121,y+.066,z+.192),(x-.121,y+.101,z+.192),.017,"rubber")


def pll05():
    m = Assembly("ChinaBadger",dict(hull="555a3f",armor="50563c",panel="595e42",
                   hub="494e38",grip="555941",weld="4f533b",axle="302f2a",wood="795d3e"),
                 camo=("494631","323627","b59670"))
    m.joint("Detail")
    hull(m)
    running_gear(m)
    bow(m)
    machinery(m)
    stern(m)
    turret(m)
    cupolas(m)
    m.well = ((RING[0],CUPOLA-.073,RING[2]),.281,("_Turret","_Turret_Detail"))
    qjc88(m)
    # Combat positions. The commander can also travel beside the driver.
    for role,seat in dict(Driver=(-.601,1.129,-1.947),Commander=(-.473,1.72,1.691),
                          Gunner=(-.524,1.651,.89),Loader=(.491,1.695,1.36)).items():
        m.joint("Seat"+role,seat)
    breach(m,(-.576,2.022,-.811),.461)
    debris(m,1.272,3.126)
    assert abs(max(abs(v[0]) for v in m.body.verts)-1.4)<.001
    assert abs(min(v[2] for v in m.body.verts)-BOW)<.001
    assert abs(max(v[2] for v in m.body.verts)-STERN)<.001
    assert all(abs(b-a-1.9)<.001 for a,b in zip(AXLES,AXLES[1:]))
    for tag in ("Emitter","RoofEmitter"):
        gun = m.parts[tag]
        assert abs(min(v[2] for v in gun.verts)-gun.pivot.z)<.001,tag
    for tag in ("Wheel00","Wheel10"):
        w = m.parts[tag]
        assert abs(max((Vector(v)-w.pivot).yz.length for v in w.verts)-RADIUS)<.001,tag
    return m


def master():
    # The shared finish uses Blender coordinates, +Y pointing towards the bow.
    pll05().build(service=.73,dust=.55,wear=[
        ((s*.491,-1.36,2.782),(2.62,2.62,6.)) for s in SIDES]+[
        ((-.601,1.947,2.095),(2.63,2.63,7.)),((0,-3.288,.702),(2.3,7.,4.6))],
        fuel=[(.623,.591,2.078)],exhaust=((-1.37,-2.059,1.858),(4.5,2.8,4.)))
