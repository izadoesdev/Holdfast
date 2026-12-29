"""AFT-10 tracked carrier, PLA eight-canister vehicle seen in September 2015.

The roster uses the ZBD-04A's 7.20 x 3.20 m envelope. Its published 2.50 m
height is to the IFV turret, not to the AFT-10 launcher. Scale the deck and
the launcher separately from the side views. Six twin road wheels, front
drive, right front power pack and the driver's position follow the base.
https://weaponsystems.net/system/398-CC04%20-%20ZBD04A
https://photo.weaponsystems.net/image/s-carousel/n-ve_micv_zbd04a_v1.jpg/--/img/ws/ve_micv_zbd04a_v1.jpg
https://photo.weaponsystems.net/image/s-carousel/n-ve_micv_zbd04a_o1.jpg/--/img/ws/ve_micv_zbd04a_o1.jpg
https://commons.wikimedia.org/wiki/File:ZBD-04A_rear_20170902.jpg

Port front, starboard profile and high rear views of the missile carrier.
Roof apertures, rear grilles, skirts, raised ends of the track, two rows
of sealed square cases on each side and the lifting frame are visible.
https://www.shephardmedia.com/news/landwarfareintl/chinese-atgm-system-makes-parade-debut/
https://photo.weaponsystems.net/image/s-carousel/c-640-400/n-ve_micv_zbd04a_m05.jpg/--/img/ws/ve_micv_zbd04a_m05.jpg
https://www.chinanews.com/mil/2015/09-03/7504602.shtml
https://www.chinanews.com/mil/2015/09-03/U422P4T8D7504602F107DT20150903111543.jpg

Exercise photos, extended and lowered sight, antennas, canister fittings.
https://defence-blog.com/china-released-images-of-aft-10-anti-tank-missile-system-during-the-live-fire-training/
https://www.forte.jor.br/wp-content/uploads/2017/10/AFT-10-5-640x409.jpg
https://en.missilery.info/missile/hj-10
https://en.missilery.info/files/m/hj-10/aft-10.jpeg
https://en.missilery.info/files/m/hj-10/aft-10-3.jpg

Track dimensions and tooth count, roof height, stern access panel, stations,
crew seats, pivots, 8 degree road angle and telescoping sight travel are
photo estimates. The photographed launcher has no separate gun or smoke bank.
"""
from math import atan, cos, degrees, sin, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation, wheel
from machines import studs

BOW, STERN, HALF = -3.83,3.37,1.6
RECESS = 3.072
KNEE, DECK, LIP = -1.107,1.956,1.529
SLOPE = (DECK-LIP)/(KNEE-BOW)
RAKE = rotation(x=-degrees(atan(SLOPE)))
AXLES = (-2.105,-1.263,-.421,.421,1.263,2.105)
GAUGE, ROLLER, WIDTH = 1.335,.276,.414
RING = (0,1.991,1.571)
CRADLE = (0,2.463,2.079)
TIP = (0,2.906,.247)
BACK = 2.761
ROAD, RISE = 8.,1.164


def plate(p,x,w,profile,tile):
    p.sweep([[(u,h,z) for z,h in profile] for u in (x-w/2,x+w/2)],tile)


def deck_height(z):
    return min(DECK,LIP+SLOPE*(z-BOW))


def casting(p,s,r,w,teeth=0,*,steel=False):
    # Toothed front drive and a smaller tail tensioner. Road wheels have
    # shallow dished faces, an offset central hub and narrow rubber tyres.
    if teeth:
        wheel(p,s,r,w,teeth,steel=steel)
        return
    x,y,z = p.pivot
    def at(f):
        return (x+s*w*f,y,z)
    for sign in SIDES:
        t = sign*.212
        p.lathe(at(t-.145),at(t+.145),[(0,r*.947),(.076,r),(.906,r),(1,r*.957)],
                "rubber",32)
        p.lathe(at(t-.161),at(t+.164),[(0,r*.79),(.91,r*.83),(.97,r*.887),
                (1,r*.873),(1,r*.82),(.92,r*.76),(.844,r*.601),(.821,r*.422),
                (.904,r*.294)],"hub",32)
    p.pipe(at(-.353),at(.361),.277*r,"hub",n=18)
    p.lathe(at(.324),at(.436),[(0,.304*r),(.149,.315*r),(.288,.261*r),
            (.881,.238*r),(1,.188*r)],"hub",20)
    p.pipe(at(.436),at(.46),.085*r,"hub",n=8)
    for a,b in circle(8):
        p.stud((at(.35)[0],y+r*.359*a,z+r*.359*b),(s,0,0),.012,"hub")
    if "_Idler" in p.name:
        for a,b in circle(6):
            p.pipe((at(.321)[0],y+r*.595*a,z+r*.595*b),
                   (at(.354)[0],y+r*.595*a,z+r*.595*b),r*.112,"hub",cap="axle",n=12)


def running_gear(m):
    m.tracks(gauge=GAUGE,stations=AXLES,roller=ROLLER,pitch=.132,teeth=14,
             links=103,lift=.356,stroke=.092,width=WIDTH,rear_drive=False,
             wheel_builder=casting)
    p = m.parts["Detail"]
    for s,side in zip(SIDES,"LR"):
        for name in ("Drive","Idler"):
            _,y,z = m.parts[name+side+"_Detail"].pivot
            p.pipe((s*.957,y,z),(s*1.216,y,z),.176,"hub",n=18)
            p.pipe((s*1.072,y,z),(s*1.141,y,z),.211,"axle",n=18)
        for i,z in enumerate(AXLES):
            p.rounded((s*1.062,.479,z-.274),(.129,.177,.291),"axle",.023)
            if i in (0,1,5):
                p.pipe((s*1.115,.49,z-.227),(s*1.092,.921,z-.485),.033,"steel")
                p.pipe((s*1.104,.616,z-.297),(s*1.098,.962,z-.501),.055,"hub")
        for z in (-1.687,0,1.687):
            p.pipe((s*1.037,.847,z),(s*1.378,.847,z),.051,"alloy")
            p.pipe((s*1.242,.847,z),(s*1.417,.847,z),.124,"rubber",cap="hub",n=18)
            p.pipe((s*1.409,.847,z),(s*1.445,.847,z),.066,"hub",n=14)


def hull(m):
    p,d = m.body,m.parts["Detail"]
    # Boat-shaped belly, broad pitched upper plate and squared rear deck.
    p.hull([(.426,1.948,5.437,.121,0,.1125),
            (.533,2.107,5.879,.132,0,.0345),
            (1.092,2.156,6.448,.113,0,-.152),
            (1.376,2.251,6.714,.088,0,-.285)],"hub")
    p.hull([(1.106,3.031,6.463,.051,0,-.1595),
            (1.152,3.143,6.542,.042,0,-.199),
            (LIP,3.143,RECESS-BOW,.035,0,(BOW+RECESS)/2),
            (DECK,3.102,RECESS-KNEE,.033,0,(KNEE+RECESS)/2)],"hull")
    for s in SIDES:
        d.block((s*1.307,1.105,.007),(.532,.051,6.58),"axle",.013)
        d.block((s*1.113,.825,-.009),(.044,.562,5.594),"hub",.014)
        for z in (-2.505,-1.318,-.169,.966,2.106,3.03):
            d.bar((s*1.084,.965,z),(s*1.246,1.115,z),.073,.121,"armor",.009)
        # Thin, flush upper side panels with short recessed fasteners.
        cuts = (-3.309,-2.445,-1.574,KNEE,-.165,.831,1.881,2.633,3.348)
        for a,b in zip(cuts,cuts[1:]):
            u,v = a+.004,b-.004
            plate(d,s*1.565,.021,[(u,1.191),(v,1.191),(v,deck_height(v)-.042),
                                   (u,deck_height(u)-.042)],"panel")
            for z in (a+.046,b-.046):
                for y in (1.243,deck_height(z)-.094):
                    d.stud((s*1.578,y,z),(s,0,0),.013,"hub")
        d.block((s*1.579,1.152,-.024),(.036,.065,6.727),"armor",.008)
        for z in (-2.748,-1.48,-.666,.018,2.857):
            d.handle((s*1.45,deck_height(z)-.005,z),.151,.053,.011,"armor",
                     (RAKE if z<KNEE else rotation()) @ rotation(y=90))
        skirt(m,s)
    m.hit("Hull",(0,1.2,-.088),(3.076,1.483,6.814))
    m.hit("Engine",(.584,1.249,-2.091),(1.6,1.211,2.107))


def skirt(m,s):
    p,d = m.body,m.parts["Detail"]
    # Pressed splash shields scalloped at each wheel. A real lower hem and
    # two diagonal ribs per bay catch light along the length of the hull.
    edges = [(-3.416,.769),(-2.526,.803)]+[
            ((a+b)/2,.696) for a,b in zip(AXLES,AXLES[1:])]+[(2.526,.714),(3.337,.822)]
    for i,((a,h),(b,k)) in enumerate(zip(edges,edges[1:])):
        line = []
        for j in range(9):
            t = j/8
            rise = .106 if 0<i<7 else .031
            line.append((a+.004+(b-a-.008)*t,h+(k-h)*t+rise*sin(t*tau/2)**2))
        plate(p,s*1.58,.04,line+[(b-.004,1.136),(a+.004,1.136)],"hull")
        d.tube([(s*1.598,y+.011,z) for z,y in line],.009,"weld")
        for z in (a+.191,b-.257):
            d.bar((s*1.607,.884,z-.081),(s*1.607,1.047,z+.146),.027,.023,"panel",.006)
            d.block((s*1.604,1.139,z+.041),(.029,.069,.089),"armor",.005)
            d.pipe((s*1.615,1.135,z-.022),(s*1.615,1.135,z+.104),.016,"hub")


def bow(m):
    p,d = m.body,m.parts["Detail"]
    # Hinged trim vane folded against the bow. Short outer fenders and
    # recessed round headlamps sit to either side of the lower plate.
    plate(p,0,2.184,[(-3.816,1.512),(-2.836,.548),(-2.743,.601),(-3.731,1.523)],"armor")
    d.block((0,1.532,-3.791),(3.077,.046,.078),"armor",.009,RAKE)
    for s in SIDES:
        p.rounded((s*1.337,1.373,-3.573),(.438,.239,.147),"hub",.014,rotation(x=-36))
        d.pipe((s*1.334,1.367,-3.625),(s*1.334,1.367,-3.72),.084,"axle",n=18)
        d.pipe((s*1.334,1.367,-3.719),(s*1.334,1.367,-3.743),.069,"steel",tip=.061,cap="lamp",n=18)
        d.ring((s*1.334,1.366,-3.745),.064,.006,"hub",rotation(x=90),18)
        d.block((s*1.334,1.197,-3.498),(.453,.387,.052),"armor",.009,rotation(x=-34))
        d.block((s*1.334,.962,-3.404),(.452,.189,.042),"axle",.006,rotation(x=-13))
        d.handle((s*1.447,1.538,-3.732),.11,.055,.011,"armor")
        for side in (-.086,.086):
            d.bar((s*1.333+side,1.327,-3.718),(s*1.333+side,1.45,-3.718),.013,.014,"armor")
        d.pipe((s*1.527,1.469,-3.461),(s*1.584,1.469,-3.461),.038,"hub",cap="amber",n=14)
        for z in (-3.472,-3.181,-2.899):
            h = 1.505-(z+3.816)*.983
            d.stud((s*.986,h,z-.009),(0,-.7,-.71),.022,"hub")
        d.ring((s*.857,.774,-3.112),.069,.023,"hub",rotation(z=90),16)
        d.block((s*.857,.821,-3.063),(.124,.164,.094),"armor",.021,rotation(x=-44))
    for x in (-.766,-.322,.322,.766):
        d.pipe((x-.093,1.542,-3.771),(x+.093,1.542,-3.771),.025,"hub",n=12)
        d.block((x,1.546,-3.668),(.092,.029,.208),"armor",.008,RAKE)


def engine(m):
    p,d = m.body,m.parts["Detail"]
    normal = RAKE @ Vector((0,1,0))
    def at(x,z,offset):
        return Vector((x,deck_height(z),z))+normal*offset
    def cover(x,z,width,length):
        p.rounded(at(x,z,.009),(width,.029,length),"panel",.009,RAKE,cut=.029)
        for t in SIDES:
            for a in range(4):
                u = x+t*(width/2-.039)
                v = z+length*(a-1.5)*.264
                d.stud(at(u,v,.023),normal,.011,"hub")
            d.handle(at(x+t*width*.286,z-.132,.022),.116,.038,.009,"armor",RAKE)
    for x in (-.726,.726):
        cover(x,-3.442,1.393,.46)
    cover(-.871,-2.863,1.092,.622)
    cover(.509,-2.863,1.591,.622)
    cover(.469,-1.838,1.578,1.311)
    # Right hand engine louvres and narrow grille down the centre seam.
    for x,z,w,n,spacing in ((.695,-1.901,.839,15,.058),(-.097,-1.834,.238,12,.061)):
        d.block(at(x,z,.031),(w,.021,n*spacing+.024),"axle",.008,RAKE)
        for i in range(n):
            u = z+(i-(n-1)/2)*spacing
            d.block(at(x,u,.054),(w-.029,.022,spacing*.85),"hub",.004,rotation(x=-31))
        for t in SIDES:
            u = x+t*(w/2-.04)
            d.bar(at(u,z-.5*n*spacing,.077),at(u,z+.5*n*spacing,.077),.017,.017,"armor")
    for z in (-3.166,-2.534):
        for x in (-1.229,-.544,-.084,.482,1.039):
            d.pipe(at(x-.071,z,.035),at(x+.071,z,.035),.017,"hub")
    d.pipe((1.491,1.727,-1.632),(1.603,1.727,-1.632),.089,"hub",tip=.081,cap="night",n=20)
    d.ring((1.604,1.727,-1.632),.079,.007,"alloy",rotation(z=90),20)
    # Low, folding exterior mirrors in the parade position.
    for s in SIDES:
        x,z = s*1.349,-2.371
        h = deck_height(z)
        d.pipe((x,h,z),(x,h+.089,z),.033,"hub",n=10)
        d.tube([(x,h+.085,z),(x+s*.094,h+.173,z),
                (x+s*.182,h+.192,z-.031)],.012,"hub")
        d.rounded((s*1.525,h+.204,z-.038),(.119,.125,.032),"armor",.012,rotation(y=s*-24))
        d.rounded((s*1.519,h+.204,z-.021),(.096,.097,.011),"steel",.005,rotation(y=s*-24))


def roof(m):
    p,d = m.body,m.parts["Detail"]
    # Three fixed crew positions forward of the unmanned launch table.
    # Hull-prefixed lids stay independent of the yawing assembly.
    for role,x,z in (("Driver",-.865,-1.82),("Commander",-.858,-.396),("Gunner",.856,-.396)):
        h = DECK+.035
        if role=="Driver":
            p.hull([(1.684,.924,1.205,.139,x,z+.061),
                    (h,.891,1.134,.124,x,z+.061)],"armor")
        p.rounded((x,h-.019,z),(.862,.102,.858),"armor",.016,cut=.112)
        p.rounded((x,h+.04,z),(.773,.038,.713),"axle",.012,cut=.103)
        lid = m.joint("Hull"+role+"Hatch",(x,h+.087,z+.358))
        lid.rounded((x,h+.083,z),(.755,.068,.707),"panel",.019,cut=.112)
        lid.handle((x,h+.113,z-.196),.174,.047,.012,"armor")
        lid.pipe((x,h+.11,z+.06),(x,h+.141,z+.06),.071,"hub",n=16)
        for t in SIDES:
            u = x+t*.204
            lid.block((u,h+.108,z+.293),(.087,.043,.182),"armor",.008)
            lid.pipe((u-.078,h+.074,z+.36),(u+.078,h+.074,z+.36),.033,"hub",n=12)
            d.block((u,h+.012,z+.367),(.109,.103,.106),"hub",.012)
        for i in (-1,0,1):
            u,v = x+i*.221,z-.424+abs(i)*.039
            face = rotation(y=-i*15)
            d.block((u,h+.047,v),(.197,.119,.133),"armor",.014,face)
            d.block((u+i*.017,h+.059,v-.07),(.164,.069,.023),"axle",.008,face)
            d.block((u+i*.021,h+.059,v-.084),(.136,.043,.008),"optic",.003,face)
            d.block((u,h+.114,v-.026),(.212,.022,.184),"panel",.006,face)
        m.joint("Seat"+role,(x,1.178,z+.041))
    p.rounded((0,1.973,-.377),(.661,.045,1.221),"panel",.01)
    for s in SIDES:
        d.bar((s*.263,2.,-.84),(s*.263,2.,.145),.032,.024,"weld")
        d.handle((s*1.359,DECK,.408),.237,.061,.013,"armor",rotation(y=90))
        d.pipe((s*1.339,DECK,.89),(s*1.339,2.001,.89),.092,"hub",n=18)
        d.handle((s*1.339,2.001,.89),.104,.026,.008,"steel")
        d.tube([(s*1.127,1.969,.532),(s*1.127,1.988,.787),
                (s*1.127,1.988,2.802),(s*1.198,1.979,2.98)],.019,"hub")
    d.block((0,1.997,-.515),(.477,.02,.446),"hub",.01)
    for i in range(7):
        d.block((0,2.012,-.68+i*.054),(.451,.019,.027),"armor",.005,rotation(x=-21))


def stern(m):
    p,d = m.body,m.parts["Detail"]
    # A recessed single leaf between the projecting corner boxes of the base
    # chassis. The starboard upper grille is specific to the AFT parade view.
    p.rounded((0,1.148,2.993),(1.159,1.384,.221),"armor",.034)
    p.rounded((0,1.189,3.109),(.981,1.291,.035),"axle",.016)
    gate = m.joint("DoorL",(.452,1.195,3.167))
    gate.rounded((0,1.19,3.149),(.926,1.236,.081),"panel",.026)
    gate.rounded((0,1.209,3.189),(.763,1.047,.042),"armor",.018)
    for y in (.711,1.625):
        gate.pipe((.457,y-.082,3.168),(.457,y+.082,3.168),.038,"hub",n=14)
        gate.block((.385,y,3.181),(.167,.081,.065),"armor",.014)
        for u in (.333,.389):
            gate.stud((u,y,3.215),(0,0,1),.012,"steel")
        d.block((.519,y,3.144),(.169,.117,.091),"hub",.014)
    gate.handle((-.319,1.396,3.211),.227,.061,.014,"hub",rotation(x=90) @ rotation(y=90))
    gate.rounded((-.23,1.655,3.213),(.182,.106,.045),"hub",.009)
    gate.block((-.23,1.655,3.237),(.143,.063,.01),"optic",.004)
    d.handle((0,.499,3.067),.402,.154,.021,"steel",rotation(x=90))
    p.rounded((0,1.88,3.154),(1.231,.152,.422),"armor",.017)
    for s in SIDES:
        p.rounded((s*1.056,1.542,3.153),(1.011,.818,.434),"hull",.018)
        d.block((s*1.052,1.545,3.372),(.937,.752,.018),"panel",.008)
        d.rounded((s*1.432,1.893,3.385),(.279,.119,.065),"axle",.013)
        for i,tile in enumerate(("red","amber","red")):
            d.block((s*(1.346+.086*i),1.893,3.423),(.081,.082,.026),tile,.006)
        d.block((s*1.29,.934,3.247),(.476,.458,.107),"axle",.013)
        for i in range(4):
            d.block((s*1.289,.787+i*.096,3.319),(.491,.027,.154),"hub",.005,rotation(x=26))
        d.block((s*.721,.724,3.075),(.208,.29,.135),"armor",.022)
        d.ring((s*.721,.676,3.173),.076,.023,"hub",rotation(z=90),18)
        d.block((s*1.043,1.959,3.156),(.907,.018,.381),"hub",.007)
        for i in range(5):
            for t in SIDES:
                d.block((s*(.712+i*.161),1.972,3.157+t*.076),(.097,.012,.056),"axle",.004)
        d.handle((s*1.435,1.968,3.15),.157,.041,.013,"armor",rotation(y=90))
    d.rounded((1.576,1.745,2.361),(.038,.338,1.136),"hub",.008)
    d.block((1.597,1.742,2.361),(.02,.292,1.087),"axle",.005)
    for i in range(28):
        d.block((1.61,1.741,1.845+i*.038),(.034,.284,.016),"hub",.003,rotation(y=26))
    d.bar((1.625,1.741,1.805),(1.625,1.741,2.917),.019,.021,"armor")
    m.joint("TailLight",(1.439,1.892,3.437))


def table(m):
    p = m.joint("Turret",RING)
    d = m.joint("Turret_Detail",RING)
    z = RING[2]
    m.body.pipe((0,DECK-.023,z),(0,1.989,z),.856,"hub",n=48)
    d.ring((0,1.993,z),.806,.014,"alloy",n=44)
    p.pipe((0,1.976,z),(0,2.057,z),.781,"axle",tip=.746,n=44)
    p.rounded((0,2.108,z+.098),(2.214,.175,1.871),"armor",.026,cut=.202)
    p.rounded((0,2.108,2.537),(2.449,.15,.37),"panel",.024)
    for s in SIDES:
        # The trunnion axis sits low and behind the middle of the containers.
        plate(p,s*.761,.271,[(1.267,2.172),(2.371,2.172),(2.331,2.299),
              (2.172,2.534),(1.998,2.551),(1.549,2.246)],"hub")
        p.pipe((s*.548,CRADLE[1],CRADLE[2]),(s*1.139,CRADLE[1],CRADLE[2]),.094,"hub",n=18)
        d.pipe((s*1.128,CRADLE[1],CRADLE[2]),(s*1.196,CRADLE[1],CRADLE[2]),
               .107,"armor",cap="hub",n=20)
        for a,b in circle(6):
            d.stud((s*1.195,CRADLE[1]+a*.078,CRADLE[2]+b*.078),(s,0,0),.011,"alloy")
        d.rounded((s*.736,2.242,.967),(.495,.14,.479),"panel",.023)
        d.block((s*.731,2.314,.965),(.438,.026,.419),"hub",.013)
        for t in SIDES:
            studs(d,(s*(.742+t*.175),2.33,.831),(s*(.742+t*.175),2.33,1.11),4,.009,"steel",(0,1,0))
        d.rounded((s*.421,2.292,2.38),(.239,.206,.318),"panel",.017)
        d.pipe((s*.423,2.307,2.532),(s*.423,2.307,2.566),.064,"hub",cap="alloy",n=12)
        for i in range(2):
            u = s*(.733+.17*i)
            d.tube([(u,2.18,2.633),(u,2.224,2.761),(u,2.311,2.811),
                    (u,2.352,2.771),(u,2.384,2.538)],.029,"axle",8)
        # Twin turret whips stand just aft of the rear caps.
        x = s*1.152
        d.rounded((x,2.116,2.756),(.149,.135,.422),"hub",.016)
        d.pipe((x,2.113,2.896),(x,2.267,2.896),.066,"hub",tip=.051,n=14)
        d.pipe((x,2.239,2.896),(x,2.421,2.896),.032,"axle",tip=.019,n=12)
        for j in range(5):
            d.ring((x,2.279+.023*j,2.896),.029,.006,"alloy",n=12)
        d.pipe((x,2.412,2.896),(x,4.582,2.896),.01,"axle",tip=.005,n=7)
    m.hit("Turret",(0,2.685,1.516),(2.659,1.199,2.59))


def sight(m):
    p,d = m.parts["Turret"],m.parts["Turret_Detail"]
    # The sensor remains upright as the two launch banks elevate around it.
    # Its travelling pole retracts into the armoured centre of the pedestal.
    z = 1.367
    p.rounded((0,2.307,z),(.606,.289,.612),"hub",.032)
    p.lathe((0,2.364,z),(0,2.715,z),[(0,.261),(.27,.261),(.389,.221),
            (.82,.218),(.856,.23),(1,.23)],"armor",28)
    for a,b in circle(12):
        d.stud((.241*a,2.461,z+.241*b),(0,1,0),.011,"hub")
    d.ring((0,2.715,z),.198,.011,"axle",n=28)
    head = m.joint("Sight",(0,2.773,z))
    head.pipe((0,1.431,z),(0,2.771,z),.091,"hub",tip=.067,n=18)
    for i in range(3):
        y = 1.702+i*.452
        head.pipe((0,y,z),(0,y+.045,z),.103,"alloy",n=18)
    wire = []
    for i in range(111):
        a = i*tau/10
        wire.append((.143*cos(a),1.536+i*.011,z+.143*sin(a)))
    head.tube(wire,.01,"axle")
    head.pipe((0,2.732,z),(0,2.83,z),.164,"axle",n=24)
    head.rounded((0,2.981,z),(.452,.422,.405),"sight",.088)
    head.rounded((0,2.947,z-.179),(.388,.299,.092),"hub",.034)
    head.rounded((0,2.931,z-.229),(.318,.219,.03),"axle",.014)
    for x,y,r in ((-.066,2.93,.079),(.092,2.971,.042),(.092,2.877,.035)):
        head.pipe((x,y,z-.237),(x,y,z-.264),r,"alloy",n=20)
        head.pipe((x,y,z-.26),(x,y,z-.269),r*.812,"axle",cap="optic",n=18)
    head.block((0,3.087,z-.227),(.383,.026,.148),"sight",.012,rotation(x=-7))
    for s in SIDES:
        head.pipe((s*.193,2.966,z),(s*.232,2.966,z),.087,"hub",n=18)
        head.pipe((s*.229,2.966,z),(s*.241,2.966,z),.061,"sight",n=16)
        for i in range(3):
            head.block((s*.071,2.932+i*.041,z+.205),(.122,.013,.016),"axle",.004)


def cradle(m):
    p = m.joint("Cradle",CRADLE)
    d = m.joint("Cradle_Detail",CRADLE)
    for s in SIDES:
        # A separate pair of rails on each side keeps the mast aperture clear.
        for x in (.732,1.202):
            p.rounded((s*x,2.486,1.492),(.139,.086,2.241),"rail",.014)
            d.block((s*x,2.527,1.49),(.086,.024,2.218),"alloy",.008)
            for z in (.534,1.434,2.485):
                d.block((s*x,2.481,z),(.167,.112,.105),"hub",.009)
                d.stud((s*(x+.082),2.479,z),(s,0,0),.015,"steel")
        for z in (.449,1.54,2.426):
            p.block((s*.968,2.464,z),(.835,.104,.11),"rail",.011)
            for x in (.644,1.296):
                d.block((s*x,2.546,z),(.077,.127,.091),"rail",.008)
        plate(p,s*.843,.174,[(1.291,2.44),(2.035,2.36),(2.224,2.379),
                              (2.332,2.5),(1.291,2.5)],"hub")
        d.pipe((s*1.237,2.476,2.082),(s*1.311,2.476,2.082),.067,"hub",n=16)
        d.pipe((s*1.307,2.476,2.082),(s*1.331,2.476,2.082),.041,"steel",n=12)
        d.bar((s*.636,2.479,.386),(s*.636,2.353,1.183),.043,.061,"hub")
        d.bar((s*.636,2.353,1.183),(s*.636,2.479,1.608),.043,.061,"hub")
        # Junction boxes and a curved cable return at the back of each tray.
        d.rounded((s*1.227,2.467,2.53),(.231,.151,.239),"hub",.018)
        for i in range(3):
            x = s*(1.16+i*.064)
            d.pipe((x,2.458,2.622),(x,2.458,2.693),.026,"alloy",n=10)
            d.tube([(x,2.458,2.679),(x,2.442,2.749),(x,2.39,2.772),
                    (x,2.354,2.716),(x,2.354,2.527),(x,2.41,2.473)],.012,"axle")
        for z in (.632,2.331):
            d.block((s*1.397,2.902,z),(.045,.852,.073),"hub",.008)
            for y in (2.577,2.911,3.228):
                d.stud((s*1.424,y,z),(s,0,0),.012,"alloy")
            d.block((s*.968,3.316,z),(.892,.038,.073),"hub",.007)
            d.block((s*.553,2.908,z),(.047,.814,.073),"hub",.007)


def canister(p,s,outer,x,y):
    # Moulded cases, three raised clamp zones and solid dark travel covers
    # on the front. Each end cap sits in its own reinforced square frame.
    front = TIP[2]
    center = (front+BACK)/2
    p.rounded((x,y,center),(.349,.351,BACK-front-.123),"case",.014)
    for z in (front+.291,center,BACK-.291):
        p.rounded((x,y,z),(.373,.377,.373),"case",.009)
        for offset in (-.162,.162):
            p.block((x,y,z+offset),(.381,.385,.026),"rail",.006)
        if outer:
            p.handle((x+s*.184,y+.014,z),.134,.034,.011,"hub",rotation(z=-s*90) @ rotation(y=90))
            for v in (z-.073,z+.073):
                p.block((x+s*.191,y+.012,v),(.026,.043,.039),"rail",.004)
    for hand,face in ((-1,front),(1,BACK)):
        p.rounded((x,y,face-hand*.091),(.391,.391,.121),"rail",.011)
        p.rounded((x,y,face-hand*.048),(.361,.361,.056),"case",.012)
        p.rounded((x,y,face-hand*.016),(.311,.311,.032),"cap",.009)
        if hand>0:
            p.block((x,y,face+.003),(.216,.206,.014),"rail",.006)
            p.pipe((x,y,face),(x,y,face+.036),.059,"hub",cap="axle",n=14)
        for a in SIDES:
            u = x+a*.169
            for b in SIDES:
                v = y+b*.168
                p.block((u,v,face-hand*.036),(.052,.053,.042),"rail",.005)
                p.stud((u,v,face-hand*.016),(0,0,hand),.012,"steel")
            p.block((u,y,face-hand*.045),(.032,.103,.059),"alloy",.005)
        if outer:
            p.block((x+s*.193,y,face-hand*.098),(.031,.153,.059),"hub",.005)
            p.pipe((x+s*.191,y-.104,face-hand*.099),(x+s*.191,y+.104,face-hand*.099),.016,"steel")


def battery(m):
    p = m.joint("Emitter",TIP)
    # In vehicle coordinates and looking forwards, read the upper row first
    # in each bank. Markers stay flat so the loader can bind all eight once.
    for bank,s in enumerate(SIDES):
        for i in range(4):
            row,col = divmod(i,2)
            x = s*.968+(col-.5)*.416
            y = TIP[1]+(.5-row)*.407
            m.joint(f"Tube{4*bank+i:02}",(x,y,TIP[2]))
            canister(p,s,abs(x)>1.,x,y)


def aft10():
    m = Assembly("ChinaAFT10",dict(hull="555a3f",armor="4e553b",panel="575d41",
                 hub="4a5038",grip="555941",weld="4f533b",axle="302f2a",wood="795d3e",
                 case="5d6347",rail="414631",cap="313331",sight="393e2f"),
                 camo=("494631","323627","b59670"))
    m.joint("Detail")
    hull(m)
    running_gear(m)
    bow(m)
    engine(m)
    roof(m)
    stern(m)
    table(m)
    sight(m)
    cradle(m)
    battery(m)
    breach(m,(.548,1.859,-1.908),.384)
    debris(m,HALF,3.592)
    assert abs(max(abs(v[0]) for v in m.body.verts)-HALF)<.001
    assert abs(min(v[2] for v in m.body.verts)-BOW)<.001
    assert abs(max(v[2] for v in m.body.verts)-STERN)<.001
    tips = [m.parts[f"Tube{i:02}"].pivot for i in range(8)]
    assert len({tuple(t) for t in tips})==8
    assert all(abs(t.z-TIP[2])<.0001 for t in tips)
    assert abs(min(v[2] for v in m.parts["Emitter"].verts)-TIP[2])<.0001
    return m


def master():
    model = aft10()
    # Shared wear uses Blender coordinates, +Y towards the bow.
    model.build(service=.73,dust=.57,wear=[
        ((x,-z,2.008),(2.36,2.38,4.7)) for x,z in ((-.865,-1.82),(-.858,-.396),(.856,-.396))]+[
        ((0,-3.126,.648),(2.44,6.,2.8))],
        fuel=[(s*1.339,-.89,1.994) for s in SIDES],
        exhaust=((1.573,1.632,1.723),(5.4,2.7,4.9)))
