"""M142 HIMARS, protected M1140 crew cab and one six-round GMLRS pod.

Lockheed Martin, HIMARS product card (2023), p. 2, lists 7.8 x 2.4 x 2.9 m
stowed. The model length, width and cab roof height round to those values.
The model reaches 3.036 m at the hatch handle.
https://lockheedmartin.com/content/dam/lockheed-martin/mfc/pc/high-mobility-artillery-rocket-system/himars-product-card%20.pdf#page=2
https://odin.t2com.army.mil/WEG/Asset/M142_
https://www.lockheedmartin.com/en-us/products/himars.html

USMC left profile, 16 July 2023. Front hub to rear tandem centre spans
about 58% of the vehicle length, consistent with the 4.5 m model wheelbase.
https://www.dvidshub.net/image/7939048/masa-23-us-marines-conduct-adgr-and-hirain-operations-philippines

US service photos, right rear, front armour and door opening
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/1702/3174016/500w_q95.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2209/7439816/500w_q95.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2101/6496639/500w_q95.jpg
Rails, underside, cover, elevated frame and front opening
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2202/7032203/500w_q95.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2011/6411173/500w_q95.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2012/6446360/500w_q95.jpg

Tyres, track width and tandem spacing assume the FMTV family fit.
Cab facets, pod spacing, slew ring, trunnion, hydraulic pins and seat
locations are photo estimates.
The model has stowed antennas and no optional roof armament.
"""
from math import pi

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs
from m1085 import AXLES as FMTV_AXLES, FMTV_PAINT, FMTV_WEATHER, RADIUS, TRACK, tyre

LENGTH,WIDTH,HEIGHT = 7.765,2.438,3.036
FRONT,TAIL = -LENGTH/2,LENGTH/2
TANDEM = (FMTV_AXLES[2]-FMTV_AXLES[1])/2
AXLES = (-2.44,2.06-TANDEM,2.06+TANDEM)
RING = (0,1.386,1.934)
TRUNNION = (0,1.654,3.546)
FACE = (0,2.036,-.372)
BACK = 3.761
RAM = (0,1.546,2.968)
# Keep the clevis below the underside of the removable pod (y 1.660).
ROD = (0,1.581,.632)
SIDES_LR = tuple(zip(SIDES,"LR"))


def section(p,profile,a,b,tile):
    """Sweep (z,height) points between the inner and outer skins."""
    area = sum(z*h-y*d for (z,y),(d,h) in zip(profile,profile[1:]+profile[:1]))
    boundary = profile if area>0 else profile[::-1]
    p.sweep([[(f(y),y,z) for z,y in boundary] for f in (a,b)],tile)


def side_plate(p,x,width,profile,tile):
    section(p,profile,lambda y:x-width/2,lambda y:x+width/2,tile)


def chassis(m):
    p = m.body
    for s,tag in SIDES_LR:
        p.rounded((s*.449,.994,-.021),(.145,.271,7.44),"axle",.017)
        p.block((s*.49,1.16,1.517),(.131,.091,4.282),"armor",.01)
        name = f"Wheel{int(s>0)}0"
        center = (s*TRACK,RADIUS,AXLES[0])
        tyre(m.joint(name,center),center,(s,0,0))
        for i,z in enumerate(AXLES[1:],1):
            m.copies.append((name[:-1]+str(i),name,(s*TRACK,RADIUS,z),0))
        m.hit("Track"+tag,(s*TRACK,RADIUS,(AXLES[0]+AXLES[-1])/2),
              (.395,2*RADIUS,AXLES[-1]-AXLES[0]+2*RADIUS))
        p.rounded((s*.827,1.129,-1.015),(.654,.219,1.147),"armor",.021)
        p.rounded((s*.831,.937,.079),(.642,.469,.901),"hull",.026)
        p.rounded((s*.911,1.686,-.877),(.421,.629,.681),"hull",.022)
    for z in AXLES:
        p.pipe((-TRACK,RADIUS,z),(TRACK,RADIUS,z),.109,"axle",n=18)
    for z in (-3.412,-2.631,-1.342,-.329,.868,2.063,3.641):
        p.block((0,1.014,z),(.925,.216,.139),"trim",.018)
    p.rounded((0,.965,FRONT+.205),(WIDTH,.276,.268),"hull",.022)
    p.hull([(.561,1.233,.424,.04,0,-3.382),(.942,1.678,.644,.078,0,-3.488)],"armor")
    p.rounded((0,1.023,TAIL-.157),(2.351,.264,.217),"hull",.022)
    p.rounded((0,1.244,1.557),(1.432,.131,4.352),"armor",.021)
    m.hit("Hull",(0,2.104,-2.803),(2.242,1.638,1.797))
    m.hit("Bed",(0,1.089,1.557),(1.432,.442,4.352))
    m.hit("Engine",(0,1.532,-2.139),(1.851,1.062,1.824))
    m.joint("TailLight",(.892,1.045,TAIL))


def running_gear(p):
    p.tube([(0,RADIUS,AXLES[0]),(0,.808,-1.23),(0,.808,.274),
            (0,RADIUS,AXLES[1]),(0,RADIUS,AXLES[2])],.065,"axle",10)
    for z in AXLES:
        p.bulb((0,RADIUS,z),(.239,.222,.229),"axle",18,9)
        p.pipe((0,RADIUS,z-.161),(0,RADIUS,z-.282),.167,"trim",tip=.091,n=16)
        for s in SIDES:
            p.pipe((s*.687,RADIUS,z),(s*.862,RADIUS,z),.183,"trim",n=18)
            p.pipe((s*.634,.605,z+.016),(s*.544,.924,z+.321),.038,"steel")
            p.pipe((s*.564,.863,z+.263),(s*.492,1.124,z+.511),.063,"axle")
            for a in SIDES:
                p.pipe((s*.471,.527,z+a*.113),(s*.471,.859,z+a*.113),.018,"hub")
    for s in SIDES:
        for i in range(5):
            for t in SIDES:
                length = (.735-i*.071)*t
                p.bar((s*.449,.739+i*.021,AXLES[0]),(s*.449,.862+i*.021,AXLES[0]+length),
                      .107,.021,"axle")
                p.bar((s*.449,.976-i*.022,2.06),(s*.449,.842-i*.022,2.06+length),
                      .128,.021,"trim")
        p.pipe((s*.425,.953,2.06),(s*.717,.953,2.06),.189,"hub",cap="axle",n=18)
        for z in (.695,3.447):
            p.rounded((s*.988,.797,z),(.447,.906,.043),"rubber",.013)
            p.block((s*.972,1.223,z),(.485,.093,.092),"hub",.014)
        p.rounded((s*.971,1.271,2.073),(.452,.044,2.77),"armor",.009)
        for z in (.7,1.986,3.445):
            p.block((s*.818,1.303,z),(.752,.053,.077),"hub",.009)
        for z in (-1.591,-.438):
            p.block((s*.851,.991,z),(.58,.524,.048),"hub",.008)
            p.bar((s*.545,.736,z),(s*1.117,.736,z),.064,.066,"axle")
        # A low locker beneath the forward edge of the revolving frame.
        p.rounded((s*1.151,.945,.081),(.024,.421,.85),"grip",.01)
        p.rounded((s*1.164,.945,.081),(.015,.39,.82),"hull",.006)
        for z in (-.173,.335):
            p.rounded((s*1.177,1.107,z),(.038,.081,.055),"hub",.006)
            p.pipe((s*1.197,1.123,z-.036),(s*1.197,1.123,z+.036),.011,"steel",n=8)
    # Four end-on air bottles on the left. Filler and tank straps on the right.
    for i in range(4):
        z = -1.434+i*.278
        p.lathe((-.559,.85,z),(-1.106,.85,z),
                [(0,.089),(.094,.128),(.907,.128),(.979,.095),(1,.05)],"armor",16)
        p.stud((-1.106,.85,z),(-1,0,0),.021,"alloy")
        p.pipe((-.929,.85,z),(-.963,.85,z),.132,"hub",n=16)
    p.rounded((.833,.93,-1.019),(.608,.489,1.121),"hull",.055)
    for z in (-1.408,-.672):
        p.rounded((.833,.931,z),(.625,.515,.067),"armor",.023)
        p.stud((1.146,.773,z),(1,0,0),.018)
    p.pipe((1.081,1.108,-1.181),(1.159,1.215,-1.181),.067,"steel",cap="trim",n=14)


def bumpers(m):
    p = m.parts["Detail"]
    for j in range(4):
        p.block((0,.595+j*.059,-3.619-j*.033),(.829,.027,.037),"axle",.004)
    p.rounded((0,.944,FRONT+.063),(.543,.19,.02),"ink",.007)
    p.rounded((0,1.021,TAIL-.053),(.681,.268,.092),"armor",.019)
    p.block((0,.684,3.637),(1.856,.089,.092),"trim",.013)
    p.pipe((0,.951,3.684),(0,.951,3.808),.088,"axle",cap="hub",n=18)
    p.ring((0,.925,3.811),.049,.021,"alloy",rotation(z=90),n=14)
    for i in range(3):
        p.rounded(((i-1)*.142,1.118,TAIL-.023),(.11,.061,.036),"hub",.009)
        p.block(((i-1)*.142,1.119,TAIL-.004),(.077,.037,.008),"red",.003)
    for s in SIDES:
        p.pipe((s*.105,.976,FRONT+.067),(s*.105,.976,FRONT+.041),.045,
               "alloy",cap="red" if s<0 else "steel",n=14)
        for x,r,tile in ((.757,.104,"lamp"),(1.007,.076,"amber")):
            p.pipe((s*x,.967,FRONT+.085),(s*x,.967,FRONT+.027),r+.028,"trim",n=20)
            p.pipe((s*x,.967,FRONT+.032),(s*x,.967,FRONT+.009),r,"silver",cap=tile,n=22)
            p.ring((s*x,.967,FRONT+.013),r,.006,"steel",rotation(x=90),22)
        p.rounded((s*1.144,1.025,FRONT+.064),(.119,.067,.039),"trim",.012)
        p.block((s*1.144,1.025,FRONT+.042),(.102,.039,.011),"amber",.004)
        p.rounded((s*.979,1.042,TAIL-.063),(.383,.276,.046),"grip",.011)
        for x,h,r,tile in ((.892,1.054,.091,"red"),(1.072,.964,.042,"red"),
                           (1.072,1.112,.045,"red"),(.664,1.044,.076,"lamp")):
            p.pipe((s*x,h,TAIL-.069),(s*x,h,TAIL-.024),r+.015,"trim",n=16)
            p.pipe((s*x,h,TAIL-.026),(s*x,h,TAIL-.005),r,"steel",cap=tile,n=16)
        for x,z,d in ((.437,FRONT,1),(.468,TAIL,-1)):
            p.rounded((s*x,.99,z+d*.095),(.178,.21,.091),"armor",.021)
            p.pipe((s*x-.065,1.062,z+d*.059),(s*x+.065,1.062,z+d*.059),.034,"alloy",n=14)
            p.tube([(s*x+u,y,z+d*e) for u,y,e in
                    ((-.053,1.071,.058),(-.066,.951,.024),(-.044,.911,.022),
                     (0,.899,.022),(.044,.911,.022),(.066,.951,.024),(.053,1.071,.058))],
                   .022,"hub",9)
        p.bar((s*.774,.719,3.646),(s*.489,1.064,3.578),.074,.089,"armor")
        # Suspended entry rungs beside the front recovery eyes.
        for z in (-3.743,-3.444):
            p.bar((s*1.124,.884,min(z,-3.568)),(s*1.172,.561,z),.029,.023,"steel")
        p.block((s*1.156,.566,-3.594),(.124,.041,.352),"grip",.009)
        for i in range(6):
            p.block((s*1.156,.592,-3.726+i*.052),(.118,.012,.014),"alloy",.004)


def shell_x(y):
    return 1.188+(.259 if y<2.145 else -.206)*(y-2.145)


def armour_panel(p,s,profile,tile,thickness=.083,offset=0):
    # The upper and lower plates meet at the waist of the armoured cab.
    inner = lambda y:s*(shell_x(y)+offset-thickness)
    outer = lambda y:s*(shell_x(y)+offset)
    a,b = (inner,outer) if s>0 else (outer,inner)
    section(p,profile,a,b,tile)


def cab(m):
    p = m.body
    p.block((0,1.31,-2.811),(1.936,.178,1.472),"armor",.045)
    p.block((0,1.428,-2.322),(1.865,.092,.875),"hull",.033)
    # Brow, angled windshield, blast plate and the sloped lower chin.
    p.hull([(1.192,1.686,.264,.05,0,-3.397),(1.438,1.995,.365,.059,0,-3.523),
            (2.145,2.376,.304,.083,0,-3.657),(2.867,2.078,.283,.068,0,-3.337)],"hull")
    p.rounded((0,2.873,-2.738),(2.105,.085,1.694),"hull",.022)
    p.rounded((0,2.268,-1.966),(1.977,1.192,.166),"armor",.026)
    p.rounded((0,1.865,-3.409),(1.834,.349,.32),"grip",.041)
    p.rounded((0,1.726,-2.122),(1.897,.508,.464),"armor",.029)
    for s,tag in SIDES_LR:
        p.rounded((s*.483,2.515,-3.673),(.871,.482,.118),"armor",.022,rotation(x=24.6))
        p.rounded((s*.483,2.524,-3.724),(.681,.317,.055),"glass",.017,rotation(x=24.6))
        # A continuous open step well behind the outward-swinging hard door.
        armour_panel(p,s,[(-3.654,1.437),(-3.563,1.437),(-3.621,2.145),(-3.754,2.145)],"hull")
        armour_panel(p,s,[(-3.754,2.145),(-3.619,2.145),(-3.316,2.862),(-3.45,2.862)],"hull")
        armour_panel(p,s,[(-3.093,1.437),(-2.123,1.437),(-1.905,1.937),(-1.905,2.145),
                           (-2.536,2.145),(-2.611,1.939)],"hull")
        armour_panel(p,s,[(-2.536,2.145),(-1.905,2.145),(-1.905,2.862),(-2.467,2.862)],"hull")
        armour_panel(p,s,[(-2.366,2.257),(-2.032,2.257),(-2.032,2.571),(-2.366,2.571)],
                     "trim",.047,.031)
        armour_panel(p,s,[(-2.339,2.286),(-2.061,2.286),(-2.061,2.543),(-2.339,2.543)],
                     "glass",.019,.044)
        door = m.joint("CabDoor"+tag,(s*1.214,2.122,-3.62))
        armour_panel(door,s,[(-3.562,1.442),(-3.114,1.442),(-2.622,1.946),(-2.546,2.145),
                              (-3.614,2.145)],"hull",offset=.008)
        armour_panel(door,s,[(-3.614,2.145),(-2.546,2.145),(-2.48,2.842),(-3.311,2.842)],
                     "hull",offset=.008)
        armour_panel(door,s,[(-3.435,2.327),(-2.759,2.327),(-2.707,2.745),(-3.262,2.745)],
                     "armor",.048,.042)
        armour_panel(door,s,[(-3.36,2.392),(-2.838,2.392),(-2.802,2.683),(-3.237,2.683)],
                     "glass",.028,.051)
        p.block((s*.985,1.393,-2.482),(.447,.065,1.396),"armor",.019)
        p.bar((s*.992,1.391,-3.152),(s*.992,.766,-3.396),.424,.046,"trim")
        p.bar((s*.992,1.389,-1.788),(s*.992,.709,-1.62),.433,.048,"trim")
    for i,tag in enumerate(("Driver","Gunner","Commander")):
        x = (i-1)*.612
        p.rounded((x,1.536,-2.821),(.491,.26,.484),"web",.045)
        p.rounded((x,1.984,-2.548),(.502,.726,.122),"web",.039,rotation(x=7))
        m.joint("Seat"+tag,(x,1.666,-2.821))
    p.pipe((.557,2.896,-2.487),(.557,2.963,-2.487),.362,"armor",n=36)
    hatch = m.joint("CabHatch",(.557,2.98,-2.198))
    hatch.pipe((.557,2.96,-2.487),(.557,3.004,-2.487),.319,"hull",n=36)
    hatch.handle((.557,3.002,-2.682),.164,.027,.007,"hub")
    m.parts["Detail"].ring((.557,2.955,-2.487),.354,.011,"hub")


def cab_details(m):
    p = m.parts["Detail"]
    face = rotation(x=24.6)
    normal = face @ Vector((0,0,-1))
    for s,tag in SIDES_LR:
        # Fasteners and wiper linkage follow the inclined armour plane.
        center = Vector((s*.483,2.515,-3.673))
        def point(x,y,d):
            return center+face @ Vector((x,y,-d))
        for t in SIDES:
            studs(p,point(-.38,t*.203,.059),point(.38,t*.203,.059),6,.01,"hub",normal)
            studs(p,point(t*.395,-.202,.059),point(t*.395,.202,.059),3,.011,"armor",normal)
        a = point(.21,.291,.096)
        b = point(-.112,.033,.107)
        p.pipe(point(.21,.291,0),a,.035,"trim",cap="alloy",n=14)
        p.bar(a,b,.017,.016,"ink")
        p.bar(a+Vector((.029,0,0)),b+Vector((.068,0,0)),.011,.012,"trim")
        p.bar(point(-.303,.035,.103),point(.09,.031,.103),.017,.02,"rubber")
        p.bar(point(-.291,.035,.117),point(.075,.031,.117),.009,.013,"alloy")
        # Two separate louvred inlets in the lower front plate.
        tilt = rotation(x=-8.3)
        for i in range(2):
            y = 1.527+i*.139
            z = -3.722-i*.020
            p.rounded((s*.194,y,z),(.346,.105,.019),"ink",.006,tilt)
            for j in range(3):
                p.block((s*.194,y+.036*(j-1),z-.013-j*.005),(.335,.012,.014),"armor",.003,tilt)
            for x in (.036,.345):
                p.block((s*x,y,z-.02),(.012,.102,.018),"hub",.003,tilt)
        for y in (1.581,1.992):
            z = -3.708-(y-1.438)*.146
            for x in (.615,.917):
                p.stud((s*x,y,z),(0,0,-1),.023,"armor")
        # Angled stirrup and wheel arch, with a second tread on the bumper.
        p.block((s*1.1,1.122,-3.497),(.217,.062,.374),"hub",.011)
        for z in (-3.644,-3.561,-3.478,-3.395):
            p.block((s*1.101,1.155,z),(.189,.014,.028),"grip",.005)
        p.block((s*1.102,1.393,-3.361),(.218,.088,.447),"armor",.012)
        p.bar((s*1.199,1.39,-3.165),(s*1.199,.811,-3.38),.027,.023,"steel")
        studs(p,(s*1.207,1.398,-3.165),(s*1.207,1.398,-1.881),9,.011,"panel",(s,0,0))
        p.handle((s*1.029,2.915,-2.753),.293,.054,.013,"hub",rotation(y=90))
        p.handle((s*.851,2.912,-2.045),.218,.044,.011,"hub")
        for y,z in ((2.573,-2.05),(2.573,-2.35),(2.25,-2.05),(2.25,-2.35)):
            p.stud((s*(shell_x(y)+.03),y,z),(s,0,0),.012)

        door = m.parts["CabDoor"+tag]
        for y,z in ((1.821,-3.587),(2.121,-3.619),(2.533,-3.451)):
            x = s*(shell_x(y)+.019)
            door.rounded((x,y,z+.046),(.044,.075,.148),"hub",.009,rotation(z=s*11 if y>2.145 else -s*14))
            door.pipe((x,y-.059,z),(x,y+.059,z),.024,"steel",cap="panel",n=12)
            door.stud((x+s*.021,y,z+.092),(s,0,0),.014,"alloy")
        # The latch and both grab handles move with the door leaf.
        door.rounded((s*1.186,2.026,-2.796),(.026,.111,.193),"hub",.009,rotation(z=-s*14))
        door.pipe((s*1.185,2.044,-2.745),(s*1.216,2.044,-2.745),.037,"trim",cap="steel",n=12)
        door.bar((s*1.211,2.038,-2.745),(s*1.204,1.986,-2.926),.032,.023,"alloy")
        door.handle((s*1.082,2.029,-3.192),.252,.057,.014,"trim",rotation(z=s*90) @ rotation(y=90))
        door.handle((s*1.106,2.559,-2.624),.286,.06,.016,"hub",rotation(z=-s*78.4))
        for y,z in ((2.715,-3.237),(2.715,-2.799),(2.36,-2.797),(2.36,-3.368)):
            door.stud((s*(shell_x(y)+.04),y,z),(s,0,0),.012)
        for y in (1.555,1.836,2.075):
            door.stud((s*(shell_x(y)+.008),y,-3.501),(s,0,0),.012,"hub")
        # Fold the mirror against the leaf so it clears the opening door.
        door.tube([(s*1.066,2.743,-3.309),(s*1.171,2.779,-3.464),
                   (s*1.184,2.71,-3.483),(s*1.184,2.301,-3.494),
                   (s*1.178,2.265,-3.552),(s*1.158,2.269,-3.521)],.013,"ink")
        door.rounded((s*1.181,2.517,-3.481),(.06,.32,.117),"trim",.018)
        door.rounded((s*1.209,2.517,-3.481),(.013,.288,.096),"optic",.006)
        m.drains.extend([(s*1.188,2.045,-2.748,.247),(s*1.145,2.298,-2.056,.192),
                         (s*.612,1.99,-3.789,.241)])
    for x in (-.828,-.203,0,.203,.828):
        p.rounded((x,2.893,-3.572),(.166,.094,.069),"armor",.015)
        p.rounded((x,2.898,-3.608),(.126,.047,.021),"amber",.009)
    # Steering column, recessed dash and central radio, visible through the open doors.
    p.rounded((-.582,1.944,-3.324),(.573,.232,.193),"trim",.028,rotation(x=-16))
    p.pipe((-.597,1.746,-3.323),(-.597,2.043,-3.116),.039,"axle",n=12)
    p.ring((-.597,2.043,-3.116),.184,.015,"rubber",rotation(x=35),26)
    for u,v in circle(3,pi/2):
        p.pipe((-.597,2.043,-3.116),(-.597+u*.181,2.043-v*.104,-3.116+v*.149),.011,"trim")
    p.rounded((0,2.127,-3.257),(.388,.295,.084),"ink",.021,rotation(x=-14))
    p.block((0,2.122,-3.212),(.318,.217,.015),"optic",.005,rotation(x=-14))
    p.pipe((.383,2.977,-2.198),(.731,2.977,-2.198),.026,"hub",n=14)
    hatch = m.parts["CabHatch"]
    hatch.ring((.557,3.001,-2.487),.294,.008,"hub")
    for a,b in circle(14):
        p.stud((.557+.335*a,2.96,-2.487+.335*b),r=.012,tile="alloy")
    for s in SIDES:
        hatch.block((.557+s*.124,2.984,-2.228),(.064,.039,.127),"armor",.009)


def power_pack(m):
    p = m.body
    d = m.parts["Detail"]
    # The transmission tunnel and two small service lockers leave the
    # centreline clear for the forward end of the hoist in the travel lock.
    p.rounded((0,1.176,-1.276),(1.113,1.187,1.171),"axle",.071)
    p.rounded((0,1.726,-1.314),(1.177,.412,1.062),"armor",.034)
    for i in range(10):
        d.block((0,1.937,-1.711+i*.087),(.969,.027,.039),"grip",.006,rotation(x=12))
    for s in SIDES:
        p.rounded((s*.899,1.317,-1.201),(.558,.085,1.427),"armor",.012)
        p.bar((s*.625,1.168,-1.153),(s*.958,1.328,-1.153),.064,.076,"hub")
        d.rounded((s*1.125,1.683,-.877),(.026,.572,.639),"grip",.01)
        d.rounded((s*1.141,1.683,-.877),(.018,.536,.616),"panel",.007)
        for y in (1.468,1.896):
            studs(d,(s*1.15,y,-1.194),(s*1.15,y,-.572),5,.011,"hub",(s,0,0))
            d.pipe((s*1.144,y-.045,-1.188),(s*1.144,y+.045,-1.188),.017,"alloy")
        d.handle((s*1.148,1.68,-.637),.118,.029,.009,"hub",rotation(z=-s*90))
        d.tube([(s*.562,1.244,-.781),(s*.617,1.541,-.706),(s*.671,1.651,-.733),
                (s*.757,1.665,-.753)],.034,"rubber",8)
    # Large cylindrical air cleaner, forward-facing cap and upturned snorkel.
    p.lathe((-.569,1.744,-1.563),(-1.12,1.744,-1.563),[(0,.174),(.173,.202),(.842,.219),
            (.923,.233),(.967,.228),(1,.19)],"armor",24)
    p.pipe((-.854,1.808,-1.563),(-.854,2.571,-1.563),.16,"trim",n=20)
    p.pipe((-.854,1.931,-1.563),(-.854,2.151,-1.563),.182,"panel",n=20)
    for y in (2.135,2.361,2.529):
        d.pipe((-.854,y,-1.563),(-.854,y+.042,-1.563),.174,"steel",n=20)
    p.hull([(2.561,.252,.244,.041,-.854,-1.563),(2.776,.338,.399,.037,-.854,-1.491),
            (2.805,.338,.389,.038,-.854,-1.493)],"trim")
    d.rounded((-.854,2.805,-1.493),(.356,.027,.397),"hub",.009)
    d.ring((-1.119,1.744,-1.563),.17,.009,"hub",rotation(z=90),24)
    for a,b in circle(6):
        d.stud((-1.118,1.744+.127*a,-1.563+.127*b),(-1,0,0),.014,"hub")
    d.tube([(-.716,1.147,-1.549),(-.766,1.273,-1.663),(-.816,1.428,-1.728),
            (-.856,1.716,-1.763)],.061,"rubber",10)
    # Cooling pack and exhaust on the other side of the cab.
    p.rounded((.843,1.921,-1.551),(.507,1.162,.527),"armor",.032)
    d.rounded((1.093,1.937,-1.536),(.027,.856,.424),"ink",.011)
    for i in range(17):
        d.block((1.118,1.566+i*.047,-1.536),(.046,.021,.424),"hub",.006,rotation(z=22))
    d.tube([(.612,1.454,-1.472),(.628,2.492,-1.431),(.709,2.57,-1.456),
            (.814,2.615,-1.456),(1.022,2.622,-1.456)],.078,"alloy",14)
    d.pipe((.979,2.622,-1.456),(1.041,2.622,-1.456),.081,"steel",cap="ink",n=16)
    for s in SIDES:
        d.rounded((s*.986,2.728,-1.91),(.105,.18,.134),"hub",.014)
        d.pipe((s*.986,2.794,-1.902),(s*.986,2.948,-1.902),.037,"trim",tip=.022,n=12)


def module(m):
    p = m.body
    p.pipe((0,1.288,RING[2]),RING,.797,"alloy",n=48)
    base = m.joint("Turret",RING)
    base.pipe(RING,(0,1.471,RING[2]),.841,"armor",n=48)
    fixed = m.joint("Turret_Detail",RING)
    fixed.ring((0,1.413,RING[2]),.843,.019,"trim",n=40)
    arm = m.joint("Cradle",TRUNNION)
    for s in SIDES:
        # Leave the cassette's lower corners free to drop behind the bearings.
        base.rounded((s*.574,1.488,1.93),(.194,.132,3.191),"armor",.022)
        side_plate(base,s*.61,.136,[(3.017,1.471),(3.674,1.471),(3.674,1.697),
                   (3.611,1.771),(3.48,1.771)],"hull")
        base.pipe((s*.533,TRUNNION[1],TRUNNION[2]),(s*.763,TRUNNION[1],TRUNNION[2]),
                  .094,"alloy",cap="hull",n=22)
        # Side enclosures belong to the launcher. Only the centre cassette
        # and the six face closures are removed during a pod exchange.
        side_plate(arm,s*.921,.48,[(-.281,1.574),(3.732,1.574),(3.732,2.539),
                   (.927,2.539),(.828,2.469),(-.281,2.469)],"hull")
        arm.rounded((s*.604,2.251,1.289),(.152,.353,4.939),"armor",.019)
        arm.rounded((s*.582,1.697,1.481),(.098,.156,3.644),"armor",.014)
    arm.rounded((0,2.306,-1.177),(1.327,.149,.124),"panel",.018)
    arm.rounded((0,2.571,1.529),(.488,.174,1.557),"armor",.021)
    for z in (.611,2.445):
        arm.rounded((0,2.487,z),(1.276,.126,.143),"armor",.019)
    a,b = Vector(RAM),Vector(ROD)
    barrel = m.joint("LiftRam_Detail",RAM)
    rod = m.joint("LiftRod_Detail",ROD)
    barrel.pipe(a,a.lerp(b,.736),.066,"alloy",n=18)
    rod.pipe(b,b.lerp(a,.605),.042,"silver",n=16)
    for t in (.055,.68,.728):
        barrel.pipe(a.lerp(b,t-.012),a.lerp(b,t+.006),.077,"hub",n=18)
    # Pins keep their own parent's motion. Only the two sliding halves
    # of the lift cylinder need to aim at the opposite pin in the view.
    for part,(_,y,z) in ((fixed,RAM),(arm,ROD)):
        part.pipe((-.162,y,z),(.162,y,z),.052,"steel",cap="hub",n=16)
        for s in SIDES:
            part.rounded((s*.128,y,z),(.055,.122,.179),"armor",.014)
            part.block((s*.312,y,z),(.464,.094,.111),"hub",.014)
    for s in SIDES:
        fixed.rounded((s*.484,1.472,.419),(.277,.137,.25),"panel",.018)
        fixed.pipe((s*.514,1.516,.404),(s*.514,1.644,.404),.058,"trim",n=14)
        fixed.pipe((s*.623,1.652,3.546),(s*.776,1.652,3.546),.065,"steel",cap="grip",n=20)
        fixed.tube([(s*.418,1.456,2.182),(s*.421,1.497,2.519),(s*.365,1.509,2.811),
                    (s*.242,1.497,2.921),(s*.139,1.479,2.951)],.019,"rubber",8)
        for z in (.487,.885,1.473,2.344,2.898,3.132):
            fixed.stud((s*.671,1.487,z),(s,0,0),.018,"steel")
    for u,v in circle(28):
        fixed.stud((.762*u,1.467,RING[2]+.762*v),r=.019,tile="hub")
    m.hit("Turret",(0,2.046,1.698),(2.319,1.004,4.139))


def enclosures(m):
    p = m.parts["Cradle"]
    for s in SIDES:
        # The two sides have different equipment door patterns.
        covers = ((.702,1.143),(1.205,1.982),(2.044,2.865)) if s<0 else (
                  (.631,1.441),(1.516,2.412),(2.498,2.997))
        p.rounded((s*.931,1.577,1.716),(.449,.052,3.931),"armor",.011)
        p.rounded((s*.929,2.539,2.317),(.476,.029,2.793),"panel",.009)
        p.rounded((s*.929,2.468,.258),(.476,.029,1.086),"panel",.009)
        p.block((s*1.164,1.678,1.723),(.017,.02,3.974),"weld",.003)
        for k,(front,back) in enumerate(covers):
            z = (front+back)*.5
            width = back-front
            p.rounded((s*1.163,2.084,z),(.013,.669,width+.013),"grip",.005)
            p.rounded((s*1.173,2.084,z),(.031,.647,width),"armor",.012)
            p.rounded((s*1.188,2.084,z),(.018,.584,width-.057),
                      "panel" if k==0 else "hull",.008)
            for y in (1.848,2.319):
                p.block((s*1.182,y,front+.011),(.038,.074,.065),"hub",.009)
                p.pipe((s*1.195,y-.048,front),(s*1.195,y+.048,front),.014,"steel",n=8)
                for a in (front+.067,back-.067):
                    p.stud((s*1.196,y,a),(s,0,0),.01,"panel")
            p.rounded((s*1.197,2.051,back-.083),(.021,.123,.052),"grip",.009)
            p.handle((s*1.203,2.051,back-.083),.091,.011,.005,"steel",rotation(z=-s*90))
            m.drains.append((s*1.198,2.006,back-.083,.126+k*.046))
        # Rear access panel and paired top tie-downs.
        p.rounded((s*.926,2.053,3.739),(.422,.861,.023),"armor",.01)
        p.rounded((s*.926,2.053,3.752),(.388,.813,.016),"hull",.007)
        for x in (.77,1.081):
            studs(p,(s*x,1.654,3.758),(s*x,2.457,3.758),5,.012,"hub")
        for z in (1.097,3.553):
            p.handle((s*.916,2.55,z),.176,.038,.011,"hub")
        for z in (.786,1.995,2.99,3.579):
            p.block((s*.926,2.557 if z>.788 else 2.486,z),(.422,.009,.017),"weld",.003)
        # Forward connector recess, cable loop, sockets and fasteners.
        p.rounded((s*.923,2.003,-.285),(.365,.648,.024),"armor",.011)
        for y in (1.847,2.121):
            for x in (.847,1.016):
                p.pipe((s*x,y,-.294),(s*x,y,-.337),.063,"trim",cap="grip",n=12)
        p.tube([(s*.847,1.847,-.337),(s*.849,1.785,-.381),(s*.885,1.727,-.39),
                (s*.954,1.727,-.39),(s*1.011,1.789,-.378),(s*1.016,1.847,-.337)],.013,"rubber")
        for y in (1.743,2.332):
            studs(p,(s*1.16,y,-.258),(s*1.16,y,.591),5,.012,"hub",(s,0,0))
        if s>0:
            for i in range(10):
                p.block((1.166,1.851+i*.047,3.374),(.026,.023,.423),"hub",.005,rotation(z=15))


def hoist(m):
    p = m.parts["Cradle"]
    for s in SIDES:
        # Guide rails extend past the mouth. The removable pack must
        # leave all of this framework on the cradle during a pod exchange.
        p.block((s*.604,2.423,1.291),(.117,.044,4.814),"hub",.011)
        p.pipe((s*.606,2.457,-1.067),(s*.606,2.457,3.674),.031,"steel",cap="hub",n=14)
        p.pipe((s*.607,2.106,-1.088),(s*.607,2.106,-.277),.041,"silver",n=14)
        p.block((s*.609,2.26,-1.089),(.166,.365,.071),"panel",.009)
        p.bar((s*.609,2.114,-1.09),(s*.558,2.261,-1.201),.084,.081,"hub")
        p.block((s*.611,2.369,3.691),(.167,.223,.126),"hub",.009)
        p.pipe((s*.61,2.382,3.724),(s*.61,2.382,3.771),.057,"steel",cap="trim",n=12)
        for z in (-.257,.494,1.111,2.148,2.578,3.559):
            p.rounded((s*.607,2.438,z),(.147,.098,.064),"armor",.01)
            p.stud((s*.607,2.483,z),r=.013,tile="steel")
        p.tube([(s*.545,2.419,3.623),(s*.548,2.469,3.491),(s*.549,2.459,2.703),
                (s*.526,2.487,2.576),(s*.494,2.53,2.454)],.015,"rubber")
        for z in (.655,2.396):
            p.bar((s*.573,2.539,z),(s*.191,2.684,z),.091,.083,"hub",.009)
            p.block((s*.205,2.629,z),(.092,.127,.247),"armor",.012)
            p.stud((s*.21,2.697,z),r=.017,tile="alloy")
        p.block((s*.161,2.682,1.533),(.019,.032,1.418),"hub",.007)
        p.handle((s*.096,2.656,1.486),.168,.041,.013,"steel",rotation(y=90))
        for z in (.933,1.568,2.194):
            p.stud((s*.207,2.658,z),r=.014,tile="alloy")
    p.rounded((0,2.652,1.516),(.369,.053,1.39),"hull",.016)
    p.rounded((0,2.308,-1.237),(.976,.083,.024),"armor",.011)
    p.pipe((0,2.31,-1.245),(0,2.31,-1.267),.044,"steel",cap="ink",n=16)
    for x in (-.51,-.394,.394,.51):
        p.stud((x,2.31,-1.241),(0,0,-1),.012,"hub")


def cassette(m):
    pack = m.joint("Emitter",FACE)
    mid = (BACK+FACE[2])/2
    for s in SIDES:
        pack.rounded((s*.508,FACE[1],mid),(.027,.712,BACK-FACE[2]),"grip",.005)
        for t in SIDES:
            pack.block((s*.473,FACE[1]+t*.337,mid),(.054,.048,BACK-FACE[2]),"armor",.006)
        for z in (FACE[2]+.032,.408,1.157,2.379,3.081,BACK-.032):
            pack.block((0,FACE[1]+s*.342,z),(1.023,.047,.064),"panel",.006)
            for t in SIDES:
                pack.stud((t*.433,FACE[1]+s*.364,z),(0,s,0),.013,"steel")
        for z in (FACE[2],BACK-.043):
            pack.block((s*.491,FACE[1],z+.0215),(.042,.68,.043),"hub",.005)
            pack.block((s*.165,FACE[1],z+.0215),(.017,.655,.038),"hub",.004)
    for z in (FACE[2],BACK-.028):
        pack.block((0,FACE[1],z+.014),(.971,.021,.028),"hub",.004)
    for i in range(6):
        x = (i%3-1)*.329
        y = FACE[1]+(.163 if i<3 else -.163)
        # Keep a dark recessed mouth behind each removable transport seal.
        pack.lathe((x,y,BACK),(x,y,FACE[2]),
                   [(.029,.121),(0,.121),(0,.154),(.998,.154),(1,.149),(1,.121),(.962,.121)],
                   "armor",24,top="night")
        pack.pipe((x,y,BACK-.17),(x,y,BACK-.113),.119,"ink",cap="night",n=20)
        cap = m.joint(f"Tube{i:02}",(x,y,FACE[2]))
        cap.lathe((x,y,FACE[2]+.017),cap.pivot,
                  [(0,.124),(.85,.136),(1,.131),(1,.108),(.519,.103)],"hull",24,top="panel")
        for a,b in circle(4,pi/4):
            cap.bar((x+.017*a,y+.017*b,FACE[2]+.006),(x+.104*a,y+.104*b,FACE[2]+.006),
                    .008,.009,"hull")
        cap.pipe((x,y,FACE[2]+.011),cap.pivot,.023,"hub",n=12)
        cap.lathe((x,y,BACK-.004),(x,y,BACK+.023),
                  [(0,.133),(.368,.136),(.846,.125),(1,.105),(1,.073),(.78,.069)],
                  "grip",24,top="armor")
        cap.ring((x,y,BACK+.018),.114,.005,"hub",rotation(x=90),24)
        for z in (.444,3.117):
            pack.pipe((x,y,z),(x,y,z+.032),.158,"armor",n=20)


def himars():
    m = Assembly("Himars",FMTV_PAINT,screen=(.834,2.378,2.67))
    d = m.joint("Detail")
    chassis(m)
    running_gear(d)
    bumpers(m)
    cab(m)
    cab_details(m)
    power_pack(m)
    module(m)
    enclosures(m)
    hoist(m)
    cassette(m)
    breach(m,(.445,2.878,-2.231),.393)
    debris(m,1.129,3.682)
    return m


def master():
    # Wear volumes use Blender coordinates (field x, -z, y).
    wear = [((s*x,-z,y),scale) for s in SIDES for x,y,z,scale in (
        (1.13,1.137,-3.49,(7.,4.7,9.)),(1.194,2.045,-2.747,(9.,6.8,8.)),
        (1.144,1.698,-.65,(8.,12.,6.)),(.594,2.417,-1.092,(9.,8.,6.)))]
    wear.append(((.557,2.49,2.986),(2.8,2.8,9.)))
    himars().build(**FMTV_WEATHER,wear=wear,fuel=[(1.139,1.18,1.169)],
                   exhaust=((1.034,1.456,2.624),(5.,4.8,7.)))
