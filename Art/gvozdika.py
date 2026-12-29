"""Russian 2S1 Gvozdika, RivalSokol. Metres, forward along field -Z.

Roster fit and 7.26 x 2.85 x 2.73 m overall with the gun facing forward.
https://weaponsystems.net/system/725-2S1%2BGvozdika
350 mm chevron shoes, 111 mm pitch
https://ru.wikipedia.org/wiki/2%D0%A11
MT-LBu chassis, 4.445 m wheelbase, 2.5 m track centres, 400 mm clearance
https://ru.wikipedia.org/wiki/%D0%9C%D0%A2-%D0%9B%D0%91%D1%83
15 teeth, 121-123 links per side, 1640 mm hull roof nominal:
assumption, no open source found.
Four projections, hull folds, suspension spacing, hatch and turret locations.
https://modelist-konstruktor.com/wp-content/uploads/2022/07/3-17.jpg
https://www.inetres.com/gp/military/cv/arty/2S1/2S1.gif
Front lip and searchlights, side profile and wheel pressings (ignore the
modified cupola), rear hatch, water vanes and mantlet photos.
https://commons.wikimedia.org/wiki/File:2S1_Gvozdika_Front_View_2017-12-24.jpg
https://commons.wikimedia.org/wiki/File:2S1_Gvozdika_1_4.jpg
https://cs10.pikabu.ru/post_img/2019/01/16/8/154764258313918401.jpg
https://cs4.pikabu.ru/post_img/2019/01/16/8/1547642705158039227.jpg

The wheelbase midpoint is the origin. Nose offset, wheel radius, suspension
travel, trunnion, brake, crew positions and small fittings are estimates
from the drawings and photographs. Height is to the raised panoramic head.
"""
from functools import partial
from math import asin, cos, sin, pi, tau

from armour import Assembly, OLIVE_DECK, SIDES, Vector, breach, circle, debris, rotation
from mesh import octagon
import mtlb


NOSE = -3.83
STERN = NOSE+7.26
DECK = 1.64
RING = (0,1.677,1.012)
GUN = (0,1.926,.111)
TIP = (0,GUN[1],-3.474)
DRIVER = (-.809,1.603,-1.934)


def wheel(p,s,r,w,teeth=0,*,steel=False,game=False):
    """The 2S1 shares the MT-LB drive and open cast idler. The pressed
    road wheels have a corrugated dish running into a plain rubber rim."""
    x,y,z = p.pivot
    def axle(t):
        return (x+s*t,y,z)
    if "_Roll" not in p.name:
        if not game:
            mtlb.wheel(p,s,r,w,teeth,steel=steel)
        elif teeth:
            p.pipe(axle(-.121),axle(.121),.13,"armor",n=18)
            for h in SIDES:
                d = h*.139
                p.pipe(axle(d-.021),axle(d+.021),.238,"hub",n=2*teeth)
                for a,b in circle(teeth):
                    p.bar((x+s*d,y+a*r*.871,z+b*r*.871),
                          (x+s*d,y+a*r*1.068,z+b*r*1.068),.043,.04,"steel")
            p.pipe(axle(.142),axle(.174),.079,"hub",n=14)
        else:
            # The holes have to survive reduction. Retain the ring and
            # web from the casting, simplify the centre nut and fasteners.
            mtlb.idler(p,s)
            p.pipe(axle(.057),axle(.125),.063,"hub",n=14)
        return
    n = 24 if game else 48
    p.lathe(axle(-.071),axle(.071),[(0,r),(.97,r),(1,r-.013),(1,r-.04)],"rubber",n)
    p.lathe(axle(-.072),axle(.073),[(0,r-.036),(.94,r-.036),(1,r-.047),
            (.99,r-.063),(.765,r-.077)],"hub",n)
    first = len(p.faces)
    sections = []
    for radius,depth,press in ((.263,.043,0),(.241,.042,.016),(.139,.061,.023),(.101,.081,0)):
        sections.append([(x+s*(depth+press*(.5+.5*cos(12*i*tau/n))),y+a*radius,z-s*b*radius)
                         for i,(a,b) in enumerate(circle(n))])
    p.sweep(sections,"hub")
    p.smooth.extend(range(first+1,len(p.faces)-1))
    p.lathe(axle(.069),axle(.132),[(0,.102),(.42,.101),(.46,.064),(.84,.052),(1,.035)],
            "hub",16 if game else 24)
    if not game:
        p.ring(axle(.069),.277,.008,"weld",rotation(z=90),40)
        for a,b in circle(6):
            p.stud((x+s*.094,y+a*.081,z+b*.081),(s,0,0),.012,"steel")


def running(m):
    stations = tuple(i*4.445/6 for i in range(-3,4))
    m.tracks(gauge=1.25,stations=stations,roller=.335,pitch=.111,teeth=15,links=123,
             lift=.208,stroke=.066,width=.35,rear_drive=False,steel=True,
             wheel_builder=wheel,pad_builder=mtlb.shoe,running_wheel=partial(wheel,game=True))
    p = m.parts["Detail"]
    for s,tag in zip(SIDES,"LR"):
        for i,z in enumerate(stations):
            p.pipe((s*.941,.434,z-.32),(s*1.078,.434,z-.32),.088,"armor",n=16)
            if i in (0,6):
                p.pipe((s*1.042,.992,z-.18),(s*1.042,.688,z-.084),.055,"hub")
                arm = m.parts[f"Arm{tag}{i}_Detail"]
                arm.pipe((s*1.042,.722,z-.094),(s*1.042,.456,z-.012),.029,"alloy")


def hull(m):
    p = m.body
    # Low boat bow and flat belly. Leave the rear of the fighting
    # compartment hollow all the way through the access door.
    p.hull([(.4,1.985,4.708,.018,0,-.769),(.986,2.035,5.213,.019,0,-1.0215),
            (1.223,2.04,5.415,.019,0,NOSE+5.415/2)],"armor")
    p.block((0,.446,2.385),(2.018,.092,1.658),"armor",.016,top="coal")
    p.block((0,1.536,2.388),(2.126,.208,1.661),"hull",.019)
    # The transmission cover is a shallow incline between the projecting
    # wings, then the main engine deck flattens out below the turret.
    sections = [(NOSE,1.209,1.242,1.01),(-2.586,1.111,1.486,1.028),
                (-2.238,1.107,1.551,1.037),(-1.619,1.102,1.587,1.037),
                (-.216,1.102,DECK,1.05),(1.598,1.105,DECK,1.05)]
    p.sweep([[(-w,lo,z),(-w,top,z),(w,top,z),(w,lo,z)] for z,lo,top,w in sections],"hull")
    for s in SIDES:
        p.block((s*.967,.994,2.395),(.099,1.106,1.66),"armor",.019)
        # Sloped armour above the tracks with a narrow crown that meets
        # the inboard roof. The lower edge stops above the return run.
        wings = [(-3.762,1.069,1.176,1.245),(-2.565,1.038,1.332,1.481),
                 (-1.627,1.038,1.48,1.587),(-.216,1.038,1.48,DECK),
                 (3.219,1.038,1.48,DECK)]
        p.sweep([[(s*x,y,z) for x,y in [(1.003,lo),(1.003,top),(1.075,top),
                 (1.349,h),(1.418,lo)][::s]] for z,lo,h,top in wings],"hull")
    p.pipe((0,1.576,RING[2]),RING,1.165,"armor",n=64)
    m.hit("Hull",(0,1.019,.05),(2.571,1.238,6.42))
    m.hit("Engine",(.172,1.021,-2.14),(1.999,1.131,2.821))


def rear(m):
    p = m.parts["Detail"]
    # The one-piece stern leaf swings to port. Keep the seal and hinge
    # pins on the transom and both interior handles on the leaf.
    p.block((0,.586,3.187),(1.993,.246,.075),"hull",.02)
    p.block((0,1.569,3.194),(2.024,.118,.074),"hull",.015)
    for s in SIDES:
        p.block((s*.745,1.101,3.192),(.573,.885,.076),"hull",.018)
        p.rounded((s*.807,1.052,2.396),(.213,.865,1.306),"armor",.043)
        for y in (.831,1.226):
            p.pipe((s*.693,y,1.868),(s*.693,y,2.986),.018,"steel")
        for i in range(5):
            p.rounded((s*.746,1.187,1.916+i*.221),(.148,.423,.192),"canvas",.028)
    for w,h,r,tile in ((.94,.845,.029,"hull"),(.895,.798,.014,"rubber")):
        edge = [(x,1.112+y,3.231) for x,y in octagon(w,h,.072)]
        p.tube(edge+edge[:1],r,tile,8)
    door = m.joint("DoorL",(-.463,1.112,3.294))
    door.rounded((0,1.112,3.269),(.916,.065,.823),"hull",.012,rotation(x=90),cut=.077)
    door.rounded((0,1.112,3.237),(.849,.027,.754),"armor",.01,rotation(x=90),cut=.067)
    for y in (.903,1.333):
        p.pipe((-.463,y-.062,3.294),(-.463,y+.062,3.294),.024,"steel")
        p.rounded((-.504,y,3.255),(.116,.151,.06),"armor",.007)
        door.bar((-.463,y,3.291),(-.332,y,3.295),.047,.051,"panel",.007)
        door.stud((.371,y,3.303),(0,0,1),.019,"armor")
        door.handle((.329,y,3.227),.133,.052,.012,"steel",rotation(x=-90,z=90))
    door.pipe((0,1.234,3.287),(0,1.234,3.321),.101,"armor",cap="panel",n=24)
    door.bar((0,1.234,3.315),(.132,1.234,3.314),.028,.02,"hull")
    door.stud((.131,1.234,3.321),(0,0,1),.012,"steel")
    p.handle((0,1.589,3.224),.215,.065,.016,"panel",rotation(x=90))
    for s in SIDES:
        # Amphibious steering vanes folded over the back of each track.
        for dx in (-.163,.163):
            p.sweep([[(x,y,z) for y,z in ((1.038,3.208),(1.038,3.348),
                     (1.414,STERN),(1.528,3.207))] for x in (s*1.245+dx-.008,s*1.245+dx+.008)],"armor")
        for i in range(6):
            x = s*1.245+(i-2.5)*.056
            p.block((x,1.392,3.309),(.012,.193,.198),"hull",.004,rotation(x=13))
        for i in range(3):
            p.rounded((s*1.245,1.087+.077*i,3.294+i*.012),(.322,.023,.174),
                      "panel",.008,rotation(x=19))
        p.pipe((s*1.039,1.562,3.097),(s*1.039,1.562,3.288),.053,"armor",cap="red",n=16)
        p.handle((s*.879,.678,3.22),.116,.101,.027,"alloy",rotation(x=90,z=90))
    m.joint("TailLight",(1.039,1.562,3.29))


def bow(m):
    p = m.parts["Detail"]
    # Ribbed transmission access cover on the upper slope and a separate
    # swim trim plate stowed against the inclined lower nose.
    rake = rotation(x=-11.1)
    centre = Vector((0,1.365,-3.263))
    p.rounded(centre,(1.213,.031,.814),"panel",.009,rake,cut=.092)
    for i in range(-2,3):
        p.rounded(centre+rake@Vector((i*.208,.017,.007)),(.106,.022,.576),
                  "hull",.009,rake,cut=.033)
    p.rounded((0,.948,-3.618),(1.602,.036,.467),"hull",.009,rotation(x=50),cut=.039)
    for x in (-.727,0,.727):
        p.bar((x-.042,1.118,-3.775),(x+.042,1.118,-3.775),.036,.025,"armor")
        p.rounded((x,.771,-3.482),(.048,.051,.041),"panel",.009)
    for s in SIDES:
        p.tube([(s*.254,1.314,-3.67),(s*.254,1.342,-3.691),
                (s*.381,1.342,-3.691),(s*.381,1.314,-3.67)],.012,"armor")
        p.pipe((s*.401,1.47,-2.841),(s*.511,1.47,-2.841),.021,"armor")
        p.handle((s*.273,1.05,-3.707),.111,.055,.014,"armor",rotation(x=-90))
        p.rounded((s*.908,.875,-3.567),(.068,.175,.094),"armor",.011,rotation(x=-40))
        p.ring((s*.908,.861,-3.62),.068,.022,"alloy",rotation(z=90),18)
        # A thin visor spans each pair of recessed headlamps.
        p.block((s*1.214,1.094,-3.622),(.376,.171,.153),"trim",.018)
        p.block((s*1.214,.966,-3.671),(.396,.177,.04),"skirt",.009,rotation(x=-14))
        p.rounded((s*1.205,1.192,-3.647),(.382,.028,.298),"hull",.008,rotation(x=-8))
        for i in range(2):
            x = s*(1.134+.153*i)
            p.pipe((x,1.095,-3.643),(x,1.095,-3.735),.075,"armor",cap="silver",n=18)
            p.pipe((x,1.095,-3.733),(x,1.095,-3.745),.058,"lamp",n=18)
            p.ring((x,1.095,-3.746),.062,.009,"panel",rotation(x=90),20)
            u = s*(1.213+i*.081)
            p.pipe((u,1.218,-3.683),(u,1.218,-3.777),.034,"armor",cap="lamp",n=12)
        # The vertical seam and two tie-downs belong to the side wall,
        # clear of the unsupported top run and its guide teeth.
        for z in (-1.194,1.013):
            p.pipe((s*1.416,1.052,z),(s*1.349,1.488,z),.008,"weld",n=6)
        for z,h in ((-.935,1.532),(1.522,1.549)):
            p.handle((s*1.214,h,z),.216,.056,.011,"hull",rotation(y=90))
        p.tube([(s*1.388,1.237,-2.48),(s*1.415,1.237,-2.48),
                (s*1.415,1.237,-2.385),(s*1.388,1.237,-2.385)],.009,"armor")
    # Folded barrel support stays low for traverse and depression.
    p.block((0,1.484,-2.681),(.367,.056,.132),"armor",.017,rotation(x=-11))
    for x in (-.122,.122):
        p.pipe((x-.052,1.51,-2.687),(x+.052,1.51,-2.687),.029,"alloy")
        p.bar((x,1.513,-2.687),(x,1.554,-2.382),.037,.048,"panel",.007)
    p.tube([(-.163,1.569,-2.337),(-.113,1.569,-2.432),(0,1.569,-2.472),
            (.113,1.569,-2.432),(.163,1.569,-2.337)],.023,"armor",10)


def power_pack(m):
    p = m.parts["Detail"]
    rake = rotation(x=-2.16)
    # The long left radiator abuts the driver's seat. Lay the two levels
    # of mesh below the coaming so the grille retains depth at grazing angles.
    p.hull([(1.418,.579,1.83,.032,-.991,-.807),
            (1.634,.538,1.774,.023,-.982,-.807)],"panel")
    p.rounded((-.981,1.641,-.889),(.429,.018,1.331),"night",.007)
    for i in range(43):
        p.block((-.981,1.651,-1.529+i*.03),(.394,.012,.014),"trim",rot=rotation(x=33))
    for i in range(6):
        p.block((-1.164+i*.073,1.663,-.898),(.009,.009,1.303),"alloy")
    for s in SIDES:
        p.block((-.981+s*.221,1.654,-.894),(.026,.034,1.386),"hull",.006)
        for z in (-1.502,-.856,-.337):
            p.stud((-.981+s*.246,1.635,z),r=.012)
    for z in (-1.569,-.212):
        p.block((-.981,1.655,z),(.458,.035,.023),"hull",.006)
    # Segmented engine cover. Hinge barrels and their keeper plates follow
    # the long edge on the starboard side.
    centre = Vector((-.057,1.626,-1.088))
    p.rounded(centre,(1.208,.037,1.871),"hull",.012,rake,cut=.141)
    for dz in (-.582,-.041,.653):
        u = centre+rake@Vector((.612,.036,dz))
        p.rounded(u,(.101,.022,.139),"panel",.005,rake)
        p.pipe(u+Vector((0,.014,-.073)),u+Vector((0,.014,.073)),.019,"armor")
    for dz in (-.711,.578):
        p.handle(centre+rake@Vector((-.516,.018,dz)),.166,.042,.011,"panel",rotation(y=90))
    for i in range(9):
        z = -1.811+i*.191
        p.stud((-.638,1.66+.0377*(z+1.088),z),r=.009)
    # Low mushroom breathers with open shadow beneath both rain caps.
    for z in (-1.158,-.778):
        p.pipe((.763,1.57,z),(.763,1.67,z),.117,"coal",n=24)
        p.lathe((.763,1.647,z),(.763,1.701,z),
                [(0,.154),(.36,.158),(.65,.142),(1,.084)],"panel",24)
        p.stud((.763,1.7,z),r=.011)
    p.lathe((1.141,1.463,-1.833),(1.141,1.74,-1.833),
            [(0,.148),(.29,.146),(.77,.076),(1,.072)],"armor",24)
    p.pipe((1.132,1.736,-1.833),(1.328,1.736,-1.833),.089,"armor",cap="night",n=24)
    p.ring((1.328,1.736,-1.833),.083,.009,"alloy",rotation(z=90),24)
    # Raised driver's hatch behind the low rectangular viewing shutter.
    x,h,z = DRIVER
    p.hull([(1.424,.708,.723,.062,x,z),(h,.651,.665,.079,x,z)],"hull")
    p.pipe((x,h-.008,z),(x,h+.019,z),.29,"armor",cap="night",n=36)
    lid = m.joint("DriverHatch",(x,h+.048,z+.256))
    lid.lathe((x,h+.017,z),(x,h+.063,z),[(0,.273),(.74,.267),(1,.242)],"panel",32)
    lid.handle((x,h+.062,z-.132),.132,.042,.011,"armor")
    for s in SIDES:
        u = x+s*.102
        p.pipe((u-.031,h+.043,z+.266),(u+.031,h+.043,z+.266),.026,"armor")
        lid.block((u,h+.048,z+.22),(.041,.032,.109),"hull",.006)
    p.rounded((x,1.49,-2.431),(.683,.054,.328),"hull",.012,rotation(x=-11))
    p.block((x,1.589,-2.248),(.551,.073,.083),"armor",.018)
    for i in range(3):
        p.block((x+(i-1)*.172,1.589,-2.292),(.144,.039,.014),"glass",.006)
    p.tube([(x-.29,1.569,-2.209),(x-.29,1.639,-2.215),
            (x+.29,1.639,-2.215),(x+.29,1.569,-2.209)],.018,"panel",8)


def turret(m):
    p = m.joint("Turret",RING)
    z0 = RING[2]
    p.pipe((0,1.671,z0),(0,1.711,z0),1.179,"armor",n=64)
    p.pipe((0,1.701,z0),(0,1.733,z0),1.193,"panel",n=64)
    # A rolled semicircular front meets flat sides under two sloping roof
    # shoulders. Leave the slot in the front open for the elevating drum.
    def cheek(h,r,back):
        start = asin(.241/r)
        half = [(r*sin(start+i*(pi/2-start)/12),z0-r*cos(start+i*(pi/2-start)/12))
                for i in range(13)]
        half += [(r,back-.035),(r-.043,back)]
        points = half+[(-x,z) for x,z in reversed(half)]
        return [(x,h,z) for x,z in points+[(-.219,.374),(.219,.374)]]
    p.sweep([cheek(1.717,1.167,2.489),cheek(1.769,1.164,2.479),
             cheek(2.216,.987,2.349),cheek(2.304,.731,2.313)],"turret")
    p.rounded((0,2.011,.353),(.454,.57,.068),"coal",.012)
    m.hit("Turret",(0,2.008,1.151),(2.24,.607,2.641))
    d = m.joint("Turret_Detail",RING)
    for s in SIDES:
        # A continuous weld at the edge of the roof and the two lifting eyes.
        d.tube([(s*.985*sin(a),2.215,z0-.985*cos(a))
                for a in (.231,.363,.496,.629,.762,.895,1.028,1.161,1.294,1.427,pi/2)]
               +[(s*.985,2.215,2.316)],.009,"weld",6)
        d.tube([(s*.246,1.72,-.126),(s*.246,1.772,-.126),
                (s*.246,2.216,.054),(s*.246,2.301,.32)],.014,"armor",8)
        d.tube([(s*.685,1.852,.132),(s*.701,1.864,.037),(s*.696,1.921,.03),
                (s*.67,1.946,.069),(s*.645,1.946,.137)],.018,"hub",10)
        d.handle((s*.603,1.955,2.41),.125,.074,.017,"armor",rotation(x=90,z=90))
        for y in (1.824,2.061):
            d.stud((s*.844,y,2.47-(y-1.77)*.294),(0,0,1),.012)
    # The gunner's direct sight sits to port of the mantlet behind a hood.
    d.rounded((-.406,2.04,.013),(.206,.316,.25),"armor",.019,rotation(x=18))
    d.rounded((-.406,2.037,-.121),(.165,.244,.029),"coal",.01,rotation(x=16))
    d.rounded((-.406,2.038,-.135),(.099,.189,.019),"optic",.008,rotation(x=16))
    d.tube([(-.503,1.949,-.141),(-.503,2.158,-.083),(-.473,2.189,-.062),
            (-.345,2.189,-.062),(-.314,2.158,-.083),(-.314,1.949,-.141)],.018,"hull",8)
    # Long port-side tools box conforms to the slope of the turret.
    tilt = rotation(z=-21)
    c = Vector((-1.164,1.951,1.724))
    d.rounded(c,(.259,.274,1.31),"panel",.019,tilt)
    d.rounded(c+tilt@Vector((-.131,0,0)),(.029,.232,1.249),"hull",.008,tilt)
    for i in (-.564,-.286,.29,.562):
        for h in (-.117,.12):
            d.rounded(c+tilt@Vector((-.147,h,i)),(.039,.058,.038),"armor",.007,tilt)
            d.stud(c+tilt@Vector((-.166,h,i)),(-1,0,0),.009,"alloy")
    d.pipe((-1.183,1.777,1.109),(-1.183,1.777,2.328),.023,"armor",n=12)
    # Filler caps and lashing loops on the opposite cheek.
    d.pipe((1.044,1.975,1.688),(1.13,2.009,1.688),.113,"armor",cap="hull",n=20)
    for z in (1.312,2.139):
        d.handle((1.078,1.972,z),.146,.058,.013,"armor",rotation(z=-69,y=90))
    # Rear stowage frame and rolled cover above the access leaf.
    d.pipe((-.435,2.011,2.551),(.436,2.011,2.551),.161,"canvas",n=20)
    for x in (-.432,-.225,.225,.432):
        d.tube([(x,1.793,2.437),(x,1.833,2.702),(x,1.86,2.734),
                (x,2.191,2.664),(x,2.225,2.608),(x,2.202,2.341)],.017,"armor",8)
    for y,z in ((1.836,2.71),(1.933,2.721),(2.164,2.681)):
        d.pipe((-.466,y,z),(.466,y,z),.016,"hull",n=8)
    for x in (-.273,.273):
        d.ring((x,2.011,2.551),.16,.016,"web",rotation(z=90),20)


def gun(m):
    # Trunnions and external recoil casing elevate together. Only the tube,
    # extractor and open muzzle brake slide back along the bore.
    _,y,z = GUN
    p = m.joint("Cradle",GUN)
    p.pipe((-.205,y,z),(.205,y,z),.314,"armor",n=44)
    for s in SIDES:
        p.pipe((s*.197,y,z),(s*.237,y,z),.324,"turret",n=44)
        for a,b in circle(18):
            if b<.04:
                p.stud((s*.239,y+.296*a,z+.296*b),(s,0,0),.012,"steel")
    p.rounded((0,y+.091,-.203),(.366,.38,.187),"turret",.027)
    p.rounded((0,y+.213,-.292),(.29,.133,.211),"armor",.039)
    p.rounded((0,y+.213,-.402),(.269,.037,.117),"panel",.015,rotation(x=90),cut=.036)
    p.lathe(GUN,(0,y,-.485),[(0,.176),(.655,.175),(.709,.153),
            (.936,.145),(.945,.15),(1,.148)],"hull",32)
    p.ring((0,y,-.485),.128,.014,"alloy",rotation(x=90),32)
    b = m.joint("Emitter",TIP)
    b.lathe((0,y,-.283),(0,y,-2.964),[(0,.119),(.247,.118),(.253,.126),(.273,.123),
            (.277,.101),(.538,.092),(.571,.098),(.91,.081),(1,.078)],"turret",36)
    # The broad cylindrical fume extractor tapers back onto the tube.
    b.lathe((0,y,-1.593),(0,y,-2.493),[(0,.098),(.06,.12),(.077,.127),
            (.931,.125),(.952,.119),(1,.088)],"hull",36)
    for z,r in ((-.54,.123),(-.946,.121),(-1.692,.13),(-2.401,.129),(-2.927,.091)):
        b.pipe((0,y,z+.016),(0,y,z-.016),r,"armor",n=32)
    # Two lateral ports on each side, joined by curved top and bottom
    # bridges. Recess each baffle to the actual 61 mm bore radius.
    b.lathe((0,y,-2.948),(0,y,-3.085),[(0,.094),(.704,.117),(.97,.139),
            (1,.138),(1,.061),(.82,.061)],"armor",32,top="night")
    for z in (-3.265,TIP[2]):
        b.lathe((0,y,z+.047),(0,y,z),[(0,.138),(.11,.146),(.776,.147),
                (1,.131),(1,.069),(.78,.061),(.086,.061)],"coal",36,top="night")
    for s in SIDES:
        b.sweep([[(.147*sin(a),y+s*.147*cos(a),z) for a in (-.747,-.36,0,.36,.747)[::s]]
                +[(.119*sin(a),y+s*.119*cos(a),z) for a in (.747,.36,0,-.36,-.747)[::s]]
                for z in (-3.459,-3.268,-3.081)],"armor")
    b.ring((0,y,TIP[2]+.012),.086,.008,"alloy",rotation(x=90),32)


def roof(m):
    p = m.parts["Turret_Detail"]
    # The commander's taller cupola to port has a swept bank of vision
    # blocks ahead of the lid. The loader's opening is flush to starboard.
    for tag,x,z,r,h in (("Commander",-.553,1.43,.327,2.411),("Loader",.585,1.339,.276,2.341)):
        p.lathe((x,2.21,z),(x,h,z),[(0,r+.04),(.43,r+.029),(.78,r),
                (.93,r+.009),(1,r+.009),(1,r-.04)],"armor",40,top="night")
        for dx in (-.086,.086):
            p.pipe((x+dx-.034,h+.021,z-r+.049),(x+dx+.034,h+.021,z-r+.049),
                   .022,"hub",cap="steel")
        lid = m.joint(tag+"Hatch",(x,h+.021,z-r+.049))
        lid.lathe((x,h-.009,z),(x,h+.033,z),[(0,r-.021),(.653,r-.017),
                  (.88,r-.028),(1,r-.056)],"panel",40)
        lid.handle((x,h+.031,z+.129),.133,.029,.009,"armor")
        lid.handle((x,h-.007,z+.109),.119,.043,.012,"steel",rotation(x=180))
        for dx in (-.086,.086):
            lid.rounded((x+dx,h+.032,z-r+.104),(.038,.027,.119),"hull",.006)
        if tag=="Commander":
            for i in range(-2,3):
                a = i*.437
                rot = rotation(y=-a*180/pi)
                u = Vector((x+.305*sin(a),h-.058,z-.305*cos(a)))
                p.rounded(u,(.128,.085,.089),"hull",.014,rot)
                p.block(u+rot@Vector((0,.002,-.046)),(.099,.041,.013),"optic",.004,rot)
            p.handle((x-.321,h-.049,z),.157,.054,.009,"armor",rotation(y=90,z=84))
    # Fold-over inspection cover and dome behind the commander's hatch.
    p.rounded((-.617,2.316,2.031),(.531,.049,.427),"panel",.013,cut=.091)
    for x in (-.729,-.518):
        p.pipe((x-.038,2.344,1.841),(x+.038,2.344,1.841),.021,"armor")
    p.pipe((-.398,2.298,1.851),(-.398,2.366,1.851),.057,"armor",n=18)
    p.pipe((.591,2.293,.913),(.591,2.345,.913),.122,"hull",cap="panel",n=22)
    p.block((.591,2.349,.886),(.14,.047,.093),"armor",.012)
    p.block((.591,2.348,.838),(.111,.032,.011),"glass",.004)
    p.lathe((0,2.282,1.231),(0,2.393,1.231),[(0,.166),(.571,.154),
            (.791,.132),(1,.083)],"turret",28)
    p.pipe((0,2.36,1.149),(0,2.36,1.428),.078,"armor",cap="coal",n=18)
    for i in range(-2,3):
        p.block((0,2.36+.023*i,1.429),(.128,.009,.012),"hull")
    p.handle((.274,2.302,1.936),.17,.052,.012,"armor")
    for x in (-.269,.269):
        p.pipe((x,2.312,1.187),(x,2.312,1.625),.012,"panel",n=8)
        for z in (1.187,1.625):
            p.stud((x,2.313,z),r=.012)
    # PG-2 panoramic head, with a hooded objective at the published height.
    x,z = -.51,.535
    p.lathe((x,2.214,z),(x,2.414,z),[(0,.148),(.29,.145),(.55,.103),
            (.85,.081),(1,.086)],"armor",24)
    sight = m.joint("Sight",(x,2.414,z))
    sight.pipe((x,2.401,z),(x,2.57,z),.044,"alloy",n=18)
    sight.rounded((x,2.617,z),(.164,.226,.139),"panel",.017)
    sight.pipe((x,2.633,z-.045),(x,2.633,z-.134),.067,"armor",cap="glass",n=20)
    sight.ring((x,2.633,z-.132),.061,.007,"trim",rotation(x=90),18)
    sight.rounded((x,2.692,z-.121),(.148,.017,.106),"hull",.006)
    sight.pipe((x-.081,2.604,z),(x-.104,2.604,z),.043,"hub",cap="alloy",n=14)
    # Rear-facing night convoy light and short insulated antenna socket.
    p.pipe((.155,2.331,2.26),(.155,2.331,2.387),.074,"armor",cap="lamp",n=18)
    p.ring((.155,2.331,2.389),.069,.008,"hull",rotation(x=90),20)
    p.lathe((-.875,2.211,1.883),(-.875,2.513,1.883),[(0,.069),(.18,.061),
            (.281,.026),(.72,.021),(.735,.015),(1,.011)],"armor",16)
    for i in range(5):
        p.ring((-.875,2.308+i*.018,1.883),.023,.006,"rubber",n=12)


def deck(m):
    p = m.parts["Detail"]
    # Twin towing ropes wrap around the turret ring. They stay below the
    # bustle when traversing, with the thimbles held down on the rear deck.
    for i in range(2):
        x = 1.142+i*.064
        z = -.127+i*.232
        h = 1.614-.037*i
        path = [(x-.15,1.656,z),(x-.092,1.651-.022*i,z+.109),(x,h,z+.367),
                (x,h,2.427),(x-.068,1.647-.037*i,2.743),(x-.16,1.654,2.842),
                (x-.297,1.661,2.681),(x-.309,1.657,2.475)]
        p.tube(path,.015,"steel",8)
        for a,b in ((path[0],path[1]),(path[-1],path[-2])):
            pos = Vector(a)
            way = (Vector(b)-pos).normalized()
            side = way.cross(Vector((0,1,0))).normalized()
            p.tube([pos+side*dx+way*dz for dx,dz in ((0,.009),(-.048,-.079),
                    (-.034,-.123),(.008,-.144),(.048,-.102),(0,.009))],.012,"alloy",8)
            p.pipe(pos,pos+way*.085,.027,"hub",n=10)
    for z in (.609,1.871,2.407):
        p.bar((1.109,1.633,z),(1.232,1.568,z),.031,.037,"hull",.007)
    for s in SIDES:
        p.pipe((s*1.003,1.623,3.019),(s*1.003,1.659,3.019),.097,"armor",cap="panel",n=20)
        p.handle((s*1.003,1.659,3.019),.083,.022,.008,"armor")
        p.ring((s*1.211,1.561,3.126),.071,.018,"armor",rotation(z=90),16)
        p.rounded((s*1.204,1.503,3.126),(.108,.065,.228),"hull",.012)


def gvozdika():
    m = Assembly("RivalSokol",dict(hull="555e45",panel="5c654b",armor="48533e",
                                   turret="49583f",skirt="60654b",hub="505b43",
                                   grip="515b43",weld="4f583f",canvas="56533c"),deck=OLIVE_DECK)
    m.joint("Detail")
    hull(m)
    running(m)
    rear(m)
    bow(m)
    power_pack(m)
    deck(m)
    turret(m)
    gun(m)
    roof(m)
    for tag,pivot in dict(Driver=(-.809,.861,-1.934),Gunner=(-.517,1.364,.603),
                          Commander=(-.556,1.465,1.43),Loader=(.572,1.169,1.339)).items():
        m.joint("Seat"+tag,pivot)
    breach(m,(.168,1.641,-1.106),.456)
    debris(m,1.313,3.44)
    assert m.parts["Emitter"].pivot.xy==m.parts["Cradle"].pivot.xy
    assert abs(min(v[2] for v in m.parts["Emitter"].verts)-TIP[2])<.0001
    visible = [v for tag,p in m.parts.items() if tag not in ("Breach","Debris") for v in p.verts]
    assert abs(max(v[2] for v in visible)-min(v[2] for v in visible)-7.26)<.001
    assert abs(max(abs(v[0]) for v in visible)-1.425)<.001
    assert abs(max(v[1] for v in visible)-2.73)<.001
    return m


def master():
    # Weather anchors use Blender coordinates, with the bow along +Y.
    gvozdika().build(dust=.78,service=.89,
                     wear=[((-.809,1.934,1.659),(2.77,2.59,6.6)),
                           ((-.553,-1.43,2.437),(2.76,2.66,6.1)),
                           ((.585,-1.339,2.371),(3.1,2.86,6.1)),
                           ((.211,-3.284,1.071),(2.82,6.6,2.39)),
                           ((-1.339,.956,1.464),(4.5,2.38,4.7))],
                     fuel=[(-1.003,-3.019,1.659),(1.003,-3.019,1.659)],
                     exhaust=((1.319,1.833,1.732),(4.1,1.72,4.3)),muzzle=-TIP[2])
