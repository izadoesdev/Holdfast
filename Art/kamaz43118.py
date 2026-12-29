"""Rebel S1. Civilian KAMAZ 43118 6x6, flatbed AMC with a field-fitted cover and troop benches.

The distributor gives 8510 x 2550 x 3510, 6200 x 2550 platform, 2050 track,
390/95R20 tyres, two seats and 3690 + 1320 wheelbase. White sleeper cab,
pressed ochre steel drop sides and black wheels follow the stock truck.
https://kamaz.cz/en/catalogue/kamaz/kamaz-6x6-43118-flatbed
https://kamaz.cz/photo/1409/kamaz-ceska-republika/710x370-d0c5731cedee.webp
https://kamaz.cz/photo/9217/kamaz-ceska-republika/710x370-93eb94e3f8be.webp
https://kamaz.cz/photo/9223/kamaz-ceska-republika/710x370-5b9a1a44eea9.webp
https://kamaz.cz/photo/9224/kamaz-ceska-republika/710x370-68a197796f13.webp
https://kamaz.cz/photo/11982/kamaz-ceska-republika/710x370-b3c347891c86.webp
https://kamaz.cz/photo/11981/kamaz-ceska-republika/710x370-ffda3bd86bbc.webp
Awning hems and tie-downs on a related covered truck, not the AMC cab.
https://promplace.ru/articles_img/kamaz_43118_s_restailingovoi_kabinoi.jpg
Front, side and roof drawing of the longer 43118-3011. Only the 1360 front
overhang and running gear are common. The AMC box starts closer to the cab.
https://uzst.ru/images/bort-kamaz-43118-3011-54.jpg
https://uzst.ru/tech/bortovye-avtomobili/bortovye-kamaz/bortovoj-kamaz-43118-3011-50-54
"""
from math import cos, pi, sin, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from mesh import octagon

PAINT = dict(hull="ada792",panel="a19b87",armor="967943",weld="775f36",hub="33322f",
             salvage="826635",canvas="68634c",web="554b39",grip="554633",oak="8a6f4e",
             seat="615c52",chassis="363432",locker="4b4940",pallet="a2845b",tarpaulin="6c6952",
             hem="595740",strap="574f35",lens="afa993",seal="262825")
END = 8.51/2
GAUGE = 2.05/2
RADIUS = .508/2+.39*.95
FRONT = -END+1.36
AXLES = (FRONT,FRONT+3.69,FRONT+3.69+1.32)
START = END-6.2
MIDDLE = (START+END)*.5
DECK = 1.515
SILL = DECK+.61
GATE = END-.103/2


def profile(p,s,inner,outer,zy,tile):
    """Extrude the side profile from front lower edge to rear, in field metres."""
    p.sweep([[(x,y,z) for z,y in zy] for x in sorted((s*inner,s*outer))],tile)


def wheel(p,s,spare=False):
    """Single 390/95R20 on a dished steel wheel. Off-road lugs follow the crown."""
    x,y,z = (0,0,0) if spare else p.pivot
    def axle(t):
        return x+s*t,y,z
    p.lathe(axle(-.195),axle(.195),[(0,.296),(.004,.392),(.046,.517),(.13,.587),
            (.25,.596),(.75,.596),(.87,.587),(.954,.517),(.996,.392),(1,.319),
            (.957,.275)],"rubber",56)
    for inset,r in ((.193,.34),(.195,.387),(.182,.48)):
        p.ring(axle(inset),r,.006,"rubber",rotation(z=90),48)
    for i in range(34):
        for half in SIDES:
            theta = (i+(.49 if half>0 else 0))*tau/34
            for shoulder in (False,True):
                layers = []
                for d in sorted(half*j for j in ((.092,.159,.179) if shoulder else (.003,.082))):
                    a = theta+.69*abs(d)+(.019 if shoulder else 0)
                    top = RADIUS-max(0,abs(d)-.132)*1.1
                    layers.append([(x+d,y+r*cos(a+t),z+r*sin(a+t))
                                   for t,r in ((-.067,.503),(.061,.503),(.051,top),(-.057,top))])
                p.sweep(layers,"rubber")
    p.lathe(axle(.048),axle(.197),[(0,.275),(.78,.286),(.98,.294),(1,.274),
            (.843,.256),(.36,.229),(.29,.199),(.526,.16),(.695,.142),(.751,.113)],"hub",40)
    p.ring(axle(.188),.28,.009,"alloy",rotation(z=90),40)
    for a,b in circle(10):
        def radial(r,t):
            return (x+s*t,y+a*r,z+b*r)
        p.pipe(radial(.208,.077),radial(.208,.113),.031,"chassis",tip=.028,cap="night",n=10)
        p.pipe(radial(.132,.121),radial(.132,.167),.021,"steel",n=12)
        p.pipe(radial(.132,.165),radial(.132,.19),.016,"silver",cap="steel",n=6)
    if spare:
        p.pipe(axle(.135),axle(.176),.088,"locker",cap="ink",n=20)
        return
    p.lathe(axle(.135),axle(.225),[(0,.124),(.43,.123),(.47,.102),(.92,.1),(1,.082)],"hub",24)
    for a,b in circle(8):
        p.stud((x+s*.22,y+.073*a,z+.073*b),(s,0,0),.011,"alloy")
    p.pipe(axle(.214),axle(.231),.048,"hub",cap="alloy",n=16)
    p.tube([(x+s*t,y+h,z) for t,h in ((.223,0),(.239,0),(.232,.095),
           (.21,.224),(.193,.268))],.009,"chassis")


def running_gear(p):
    # Transfer case between the axles, front leaf springs and rear equaliser.
    p.rounded((0,.853,-1.318),(.518,.481,.59),"locker",.062)
    p.tube([(.018,.632,FRONT),(0,.79,-1.296),(.026,.63,AXLES[1]),(.025,.631,AXLES[2])],
           .065,"alloy",12)
    for i,z in enumerate(AXLES):
        p.bulb((0,RADIUS,z),(.267,.2295,.236),"chassis",20,10)
        p.pipe((0,RADIUS,z-.125),(0,RADIUS,z-.225),.178,"hub",cap="alloy",n=18)
        for a,b in circle(10):
            p.stud((.149*a,RADIUS+.149*b,z-.222),(0,0,-1),.015,"steel")
        for s in SIDES:
            p.pipe((s*.39,.627,z),(s*.38,.991,z+.108),.047,"locker",n=12)
            p.pipe((s*.385,.873,z+.076),(s*.388,1.057,z+.128),.064,"alloy",n=12)
            p.block((s*.387,.724,z),(.154,.117,.164),"steel",.014)
            if i:
                p.pipe((s*.438,.631,z),(s*.848,.631,z),.118,"chassis",n=14)
                p.pipe((s*.771,.631,z),(s*.915,.631,z),.203,"alloy",n=18)
    for s in SIDES:
        for centre,span,up in ((FRONT,.829,1),(1.455,.714,-1)):
            for j in range(5):
                path = [(s*.39,.824-.016*j+up*(k*k-4.5)*.016,centre+(span-.043*j)*k/3)
                        for k in range(-3,4)]
                for a,b in zip(path,path[1:]):
                    p.bar(a,b,.096,.023,"chassis")
        p.block((s*.39,1.011,1.455),(.152,.292,.326),"chassis",.038)
        p.pipe((s*.415,.917,1.455),(s*.518,.917,1.455),.112,"locker",cap="alloy",n=16)
        for z in (FRONT-.795,FRONT+.795):
            p.block((s*.384,.945,z),(.149,.196,.179),"locker",.022)
            p.stud((s*.448,.902,z),(s,0,0),.036,"steel")
    for z in (-3.805,-1.853,-.67,.48,1.455,2.197,3.713):
        p.block((0,1.063,z),(.835,.164,.131),"chassis",.012)


def frame(m):
    """Rails, axles and wheels, engine and the panels around the front wheels."""
    p = m.body
    for s in SIDES:
        p.block((s*.387,1.067,-.059),(.102,.276,7.918),"chassis",.012)
        p.block((s*.387,1.312,1.087),(.108,.242,5.965),"alloy",.009)
    for i,z in enumerate(AXLES):
        p.pipe((-GAUGE,RADIUS,z),(GAUGE,RADIUS,z),.096,"chassis",n=16)
        for s in SIDES:
            wheel(m.joint(f"Wheel{int(s>0)}{i}",(s*GAUGE,RADIUS,z)),s)
    for s,tag in zip(SIDES,"LR"):
        m.hit("Track"+tag,(s*GAUGE,RADIUS,(FRONT+AXLES[-1])/2),(.39,2*RADIUS,5.01+2*RADIUS))
    p.rounded((0,.998,-3.091),(.959,.731,1.805),"alloy",.094)
    p.rounded((0,.998,-4.049),(2.438,.512,.325),"hull",.048,cut=.124)
    running_gear(m.parts["Detail"])
    for s in SIDES:
        p.rounded((s*1.044,.774,-3.747),(.358,.082,.351),"panel",.032)
        profile(p,s,.66,1.22,[(-3.901,1.223),(-3.512,1.223),(-3.367,1.388),
                (-3.221,1.477),(-2.497,1.477),(-2.275,1.354),(-2.168,1.354),
                (-2.172,1.526),(-2.472,1.653),(-3.218,1.653),(-3.39,1.481),
                (-3.539,1.295),(-3.901,1.293)],"panel")
    m.hit("Engine",(0,1.076,-3.33),(1.523,1.018,1.637))


def chassis(m):
    p = m.body
    p.rounded((-.811,.904,-.951),(.673,.626,1.426),"chassis",.097)
    p.rounded((.851,.911,-.921),(.629,.613,1.126),"locker",.042)
    frame(m)


def fascia(p):
    # The AMC cab has two horizontal radiator slots above a third bumper inlet.
    # The ladder grille and the lamp reflectors are inset behind a moulded lip.
    for y,w,z in ((1.042,1.097,-4.214),(1.491,1.359,-4.188),(1.683,1.499,-4.184)):
        p.hull([(y-.084,w-.046,.045,.016,0,z),(y-.066,w+.021,.057,.017,0,z),
                (y+.063,w+.103,.057,.017,0,z),(y+.082,w+.079,.037,.014,0,z)],"panel")
        p.hull([(y-.059,w-.059,.014,.004,0,z-.026),(y+.057,w+.013,.014,.004,0,z-.026)],"night")
        for j in (-1,0,1):
            p.block((0,y+.031*j,z-.032),(w-.087,.009,.01),"coal",.003)
    p.rounded((0,2.029,-4.167),(1.926,.038,.029),"panel",.011)
    p.block((0,1.276,-4.029),(2.213,.056,.203),"trim",.019)
    p.rounded((0,.854,-4.219),(.544,.135,.032),"trim",.008)
    p.block((0,.854,-4.236),(.514,.109,.009),"lens",.004)
    for s in SIDES:
        p.stud((s*.225,.855,-4.238),(0,0,-1),.009,"steel")
        p.rounded((s*.91,1.053,-4.206),(.482,.239,.05),"panel",.014)
        p.rounded((s*.91,1.053,-4.229),(.449,.203,.023),"seal",.01)
        for x,r in ((.792,.079),(.962,.075)):
            p.lathe((s*x,1.054,-4.231),(s*x,1.054,-4.255),[(0,r),(.37,r),
                    (.79,.84*r),(.64,.61*r),(.84,.41*r),(1,.29*r)],"silver",16,top="lamp")
        p.rounded((s*1.082,1.053,-4.235),(.066,.161,.022),"lens",.009)
        p.rounded((s*.91,.85,-4.207),(.254,.118,.037),"trim",.013)
        p.rounded((s*.91,.85,-4.226),(.203,.079,.014),"lamp",.005)
        p.rounded((s*.986,1.632,-4.165),(.215,.362,.084),"panel",.027)
        p.rounded((s*.975,1.631,-4.204),(.159,.278,.018),"hull",.007)
        p.rounded((s*1.032,1.818,-4.165),(.197,.056,.109),"hull",.017)
        for x in (.46,.621):
            p.stud((s*x,.911,-4.209),(0,0,-1),.016,"steel")
        p.bar((s*.953,.751,-3.936),(s*1.018,1.237,-3.913),.119,.17,"panel",.019)
        p.block((s*.895,1.011,-3.764),(.105,.502,.392),"panel",.018)
        for y in (.797,1.11):
            p.rounded((s*1.054,y,-3.762),(.353,.042,.294),"trim",.011)
            for i in range(5):
                p.bar((s*1.183,y+.022,-3.859+.05*i),(s*1.216,y+.022,-3.859+.05*i),
                      .017,.017,"steel",.003)
        p.tube([(s*1.149,.775,-3.876),(s*1.159,.518,-3.872),(s*1.159,.486,-3.844),
                (s*1.159,.486,-3.683),(s*1.159,.518,-3.654),(s*1.149,.775,-3.654)],.011,"chassis")
        # Indicator and the folded return around the front wheel opening.
        p.rounded((s*1.222,1.567,-2.657),(.025,.087,.166),"trim",.008)
        p.rounded((s*1.233,1.567,-2.657),(.016,.067,.142),"amber",.006)
        p.tube([(s*1.219,y,z) for z,y in ((-3.838,1.242),(-3.492,1.242),(-3.339,1.408),
                (-3.191,1.496),(-2.54,1.496),(-2.281,1.369),(-2.187,1.369))],.025,"hull",10)


def cab_trim(p):
    glass = Vector((0,2.492,-4.052))
    slope = rotation(x=-77)
    for w,h,t,r,key in ((2.083,.795,.028,.026,"hull"),(2.01,.723,.032,.02,"seal")):
        rim = [glass+slope@Vector((x,t,y)) for x,y in octagon(w,h,.051)]
        p.tube(rim+rim[:1],r,key,10)
    p.rounded((0,1.945,-3.925),(1.916,.218,.245),"seat",.043)
    p.rounded((0,1.608,-3.134),(2.019,.11,1.688),"trim",.026)
    p.rounded((0,1.856,-2.531),(2.057,.194,.553),"seat",.051)
    for i in range(3):
        x = (i-1)*.635
        p.pipe((x+.232,2.049,-4.141),(x+.232,2.069,-4.209),.025,"trim")
        p.tube([(x+.232,2.069,-4.209),(x+.201,2.103,-4.208),(x-.069,2.204,-4.166)],
               (.016,.011,.009),"trim")
        p.bar((x-.298,2.217,-4.152),(x+.281,2.18,-4.163),.019,.028,"seal")
        p.rounded(((i-1)*.151,3.024,-3.887),(.085,.053,.162),"seal",.016)
        p.rounded(((i-1)*.151,3.04,-3.928),(.068,.041,.088),"amber",.013)
    for s in SIDES:
        p.tube([(s*1.106,2.856,-3.895),(s*1.111,2.889,-3.828),
                (s*1.112,2.889,-2.139)],.019,"panel",8)
        # Stamped sleeper recess, rear window and cab grab handle.
        p.rounded((s*1.119,2.455,-2.483),(.027,.644,.671),"panel",.012)
        p.rounded((s*1.131,2.455,-2.483),(.019,.576,.613),"hull",.008)
        p.rounded((s*.651,2.452,-2.082),(.619,.339,.028),"seal",.013,cut=.047)
        p.rounded((s*.651,2.452,-2.066),(.569,.288,.017),"glass",.008,cut=.032)
        p.tube([(s*1.119,1.811,-2.786),(s*1.168,1.833,-2.786),
                (s*1.168,2.309,-2.786),(s*1.118,2.325,-2.786)],.015,"panel",8)
        for h in (1.529,1.981):
            p.block((s*1.102,h,-4.043),(.067,.111,.065),"panel",.011)
            p.pipe((s*1.141,h-.047,-4.014),(s*1.141,h+.047,-4.014),.019,"steel")
        x = s*.631
        p.block((x,1.698,-3.345),(.454,.217,.398),"chassis",.023)
        p.rounded((x,1.822,-3.345),(.562,.112,.483),"seat",.049)
        p.rounded((x,2.102,-3.063),(.566,.657,.137),"seat",.054,rotation(x=8))
        p.rounded((x,2.486,-3.016),(.311,.182,.154),"trim",.048)
    p.pipe((-.631,1.902,-3.984),(-.631,2.121,-3.687),.047,"trim")
    p.ring((-.631,2.121,-3.687),.212,.021,"seal",rotation(x=52))
    for a,b in circle(3,pi/2):
        c = Vector((-.631,2.121,-3.687))
        p.bar(c,c+rotation(x=52)@Vector((.21*a,0,.21*b)),.037,.024,"trim")
    # Access panel and long roof swages visible at gameplay zoom.
    p.rounded((0,3.073,-3.246),(.793,.043,.647),"panel",.018)
    p.rounded((0,3.102,-3.246),(.714,.035,.586),"hull",.015)
    for s in SIDES:
        for i in range(3):
            p.rounded((s*(.488+.149*i),3.08,-2.97),(.068,.019,1.326),"panel",.009)


def door_trim(p,s):
    p.bar((s*1.118,2.088,-3.687),(s*1.118,2.777,-3.687),.029,.029,"seal",.004)
    p.tube([(s*1.105,2.105,-3.899),(s*1.105,2.735,-3.761),(s*1.105,2.748,-2.986),
            (s*1.105,2.105,-2.986),(s*1.105,2.105,-3.899)],.014,"seal")
    p.rounded((s*1.142,1.839,-3.086),(.037,.094,.227),"trim",.013)
    p.rounded((s*1.166,1.852,-3.086),(.046,.047,.176),"seal",.017)
    p.block((s*1.146,1.708,-3.455),(.015,.019,1.06),"panel",.004)
    p.rounded((s*1.14,2.008,-3.846),(.054,.088,.253),"seal",.012)
    p.tube([(s*1.109,2.796,-3.78),(s*1.311,2.794,-3.888),(s*1.337,2.696,-3.963)],.017,"trim",8)
    for h,height in ((2.372,.188),(2.607,.245)):
        p.rounded((s*1.337,h,-3.879),(.151,height,.014),"glass",.006,cut=.019)
    p.block((s*1.14,1.533,-3.991),(.035,.077,.054),"panel",.009)
    p.block((s*1.14,1.981,-3.991),(.035,.077,.054),"panel",.009)
    p.rounded((s*1.011,1.905,-3.429),(.061,.351,.919),"trim",.027)
    p.rounded((s*.959,1.89,-3.349),(.083,.087,.35),"seat",.029)


def sleeper(m):
    p = m.body
    p.rounded((0,1.75,-3.024),(.994,.918,1.884),"panel",.046)
    p.hull([(1.281,2.214,.152,.056,0,-4.112),(1.423,2.275,.167,.069,0,-4.112),
            (2.042,2.272,.143,.058,0,-4.098),(2.133,2.227,.126,.051,0,-4.087)],"hull")
    fascia(m.parts["Detail"])
    p.rounded((0,2.427,-2.18),(2.204,1.093,.187),"hull",.045)
    p.hull([(2.853,2.245,1.915,.076,0,-3.021),(2.996,2.237,1.894,.089,0,-3.016),
            (3.052,2.107,1.794,.103,0,-3.012),(3.081,1.821,1.408,.131,0,-2.967)],"hull")
    p.block((0,2.492,-4.052),(2.108,.054,.777),"glass",.061,rotation(x=-77))
    for s in SIDES:
        p.bar((s*1.067,2.061,-4.126),(s*1.076,2.914,-3.931),.107,.122,"hull",.022)
        profile(p,s,.628,1.121,[(-2.894,1.597),(-2.52,1.565),(-2.249,1.661),
                (-2.088,2.019),(-2.088,2.883),(-2.894,2.883)],"hull")
        door = m.joint("CabDoorL" if s<0 else "CabDoorR",(s*1.141,1.863,-4.014))
        profile(door,s,1.032,1.142,[(-4.002,1.313),(-3.558,1.313),(-3.411,1.511),
                (-3.237,1.665),(-2.905,1.669),(-2.905,2.109),(-4.002,2.109)],"hull")
        profile(door,s,1.064,1.103,[(-3.958,2.09),(-2.931,2.09),(-2.931,2.809),(-3.796,2.809)],"glass")
        door.bar((s*1.092,2.083,-3.957),(s*1.092,2.803,-3.799),.092,.089,"hull",.014)
        door.block((s*1.098,2.464,-2.948),(.097,.758,.085),"hull",.013)
        door.block((s*1.096,2.797,-3.368),(.088,.096,.901),"hull",.015)
        door.rounded((s*1.337,2.492,-3.932),(.187,.517,.106),"trim",.034)
        door.bar((s*1.114,2.021,-3.901),(s*1.36,2.269,-3.934),.039,.041,"trim")
        door_trim(door,s)
        # Dirt washes down from the mirror foot and the rear of the door pull.
        m.drains.extend([(s*1.142,1.964,-3.846,.264),(s*1.142,1.793,-3.159,.146)])
    cab_trim(m.parts["Detail"])
    m.joint("SeatDriver",(-.628,1.862,-3.374))
    m.joint("SeatCabR",(.628,1.862,-3.374))
    m.hit("Hull",(0,2.12,-3.107),(2.251,1.751,2.095))


def fittings(p):
    # Sling the spare below the rear overhang. Its keeper and carrier sit
    # below the frame, ahead of the tail lamps and clear of the last axle.
    start = len(p.verts)
    wheel(p,1,spare=True)
    p.verts[start:] = [Vector((0,.708,3.45))+rotation(z=-90)@Vector(v) for v in p.verts[start:]]
    p.pipe((0,.477,3.45),(0,1.131,3.45),.047,"steel",n=12)
    p.block((0,.499,3.45),(.613,.058,.1),"chassis",.012)
    p.block((0,1.051,3.45),(.941,.12,.149),"alloy",.012)
    for s in SIDES:
        p.bar((s*.406,1.083,3.799),(s*.586,.587,4.132),.087,.082,"alloy",.012)
        p.block((s*.764,1.193,3.877),(.587,.488,.049),"chassis",.017)
        p.rounded((s*.76,1.17,3.931),(.442,.213,.101),"seal",.019)
        for x,mat in ((.617,"lens"),(.759,"red"),(.901,"amber")):
            p.rounded((s*x,1.176,3.99),(.124,.149,.036),mat,.011)
        p.block((s*.761,1.016,3.928),(.344,.054,.047),"red",.01)
        # Wheel guards end below the platform and follow the last shoulder.
        p.bar((s*1.014,1.412,2.433),(s*1.014,.958,2.824),.432,.045,"chassis")
        p.block((s*1.018,.73,2.824),(.468,.504,.029),"rubber",.008)
        p.block((s*1.018,.937,2.839),(.473,.073,.032),"chassis",.009)
        p.bar((s*.37,1.145,2.666),(s*1.127,1.149,2.666),.069,.062,"steel")
        for dx in (-.171,0,.171):
            p.stud((s*1.018+dx,.937,2.85),(0,0,1),.012,"steel")
        p.bar((s*.408,1.116,-2.105),(s*1.093,1.188,-2.096),.068,.059,"chassis")
        p.block((s*1.055,.891,-2.109),(.432,.628,.038),"rubber",.014)
        p.block((s*1.046,1.272,-2.104),(.39,.19,.071),"chassis",.016)
        # Two straps and cradles support each under-bed tank or tool bin.
        for z in (-1.277,-.578):
            p.block((s*.729,.602,z),(.747,.054,.086),"chassis",.008)
            p.block((s*.451,.856,z),(.061,.555,.074),"steel",.009)
            x = 1.148 if s<0 else 1.164
            p.rounded((s*x,.9,z),(.028,.511,.056),"steel",.009)
            for y in (.672,1.135):
                p.stud((s*(x+.011),y,z),(s,0,0),.013,"hub")
    p.pipe((-1.078,1.143,-1.522),(-1.142,1.222,-1.524),.066,"trim",cap="steel",n=16)
    p.pipe((-.951,1.195,-1.513),(-1.09,1.144,-1.519),.052,"steel")
    p.pipe((-.789,.972,-1.744),(-.789,.972,-1.986),.101,"locker",n=16)
    p.pipe((-.785,.962,-1.879),(-.785,1.44,-1.879),.101,"chassis",n=16)
    # The factory lateral guard sits on the right, in front of the locker.
    for y in (.632,1.031):
        p.rounded((1.192,y,-.936),(.05,.094,1.902),"silver",.009)
    for z in (-1.742,-.907,-.118):
        p.block((1.171,1.008,z),(.056,.866,.059),"steel",.009)
    p.pipe((-.987,.579,4.134),(.987,.579,4.134),.054,"chassis",n=14)
    p.block((0,1.065,3.933),(.859,.199,.125),"alloy",.011)
    p.pipe((0,1.051,3.955),(0,1.051,4.107),.094,"chassis",n=16)
    p.ring((0,1.05,4.114),.087,.023,"steel",n=18)


def drop_sides(p,s):
    # Horizontal pressings on two independently built sections per side.
    for start,stop in ((START+.066,MIDDLE-.028),(MIDDLE+.026,GATE-.064)):
        centre = (start+stop)*.5
        length = stop-start
        p.block((s*1.233,DECK+.307,centre),(.046,.583,length),"armor",.009)
        for y,h in ((1.558,.061),(1.749,.091),(1.939,.084),(2.083,.045)):
            p.hull([(y-h/2,.021,length-.113,.008,s*1.252,centre),
                    (y-h*.18,.036,length-.14,.008,s*1.257,centre),
                    (y+h*.26,.036,length-.14,.008,s*1.257,centre),
                    (y+h/2,.021,length-.113,.008,s*1.252,centre)],"armor")
        for end in (start+.024,stop-.024):
            p.rounded((s*1.251,1.82,end),(.036,.588,.054),"salvage",.008)
            p.block((s*1.245,2.032,end),(.044,.064,.119),"chassis",.005)
            p.stud((s*1.26,2.032,end),(s,0,0),.012,"steel")
        for offset in (-1.18,0,1.18):
            z = centre+offset
            p.block((s*1.233,1.498,z),(.069,.107,.156),"chassis",.009)
            p.pipe((s*1.247,1.529,z-.096),(s*1.247,1.529,z+.096),.027,"salvage")
        p.block((s*1.249,1.454,start+.191),(.042,.062,.135),"seal",.004)
        p.block((s*1.272,1.454,start+.191),(.006,.044,.103),"amber",.002)
    p.block((s*1.222,1.453,4.115),(.088,.127,.195),"chassis",.011)
    for i in range(7):
        z = -1.531+.845*i
        p.bar((s*.371,1.361,z),(s*1.238,1.404,z),.076,.081,"chassis",.008)


def bench_seat(m,s):
    p = m.parts["Detail"]
    bench = m.joint("BenchL" if s<0 else "BenchR",(s*1.155,1.922,MIDDLE))
    for x in (.943,1.093):
        bench.rounded((s*x,1.93,MIDDLE),(.143,.046,5.188),"oak",.009)
    for i in range(6):
        z = MIDDLE+.85*(i-2.5)
        m.joint(f"SeatPassenger{6*int(s>0)+i}",(s*1.019,1.953,z))
        p.block((s*1.194,1.922,z),(.086,.053,.113),"chassis",.005)
        p.pipe((s*1.155,1.922,z-.096),(s*1.155,1.922,z+.096),.018,"steel")
        bench.pipe((s*1.155,1.922,z-.053),(s*1.155,1.922,z+.053),.023,"locker")
        bench.block((s*1.021,1.898,z),(.291,.029,.083),"chassis",.006)
        for x in (.949,1.079):
            bench.stud((s*x,1.949,z),r=.011,tile="steel")


def platform(m):
    p = m.body
    p.block((0,DECK-.047,1.122),(2.508,.094,6.046),"chassis",.016)
    p.block((0,DECK+.41,START+.029),(2.456,.82,.058),"armor",.009)
    for s in SIDES:
        for z in (START+.032,MIDDLE,GATE):
            p.block((s*1.254,1.774,z),(.042,.678,.076),"chassis",.009)
        drop_sides(m.parts["Detail"],s)
        bench_seat(m,s)
    fittings(m.parts["Detail"])
    gate = m.joint("Gate",(0,DECK,GATE))
    gate.rounded((0,DECK+.31,GATE),(2.453,.602,.061),"armor",.012)
    for s in SIDES:
        for y in (1.557,1.737,1.927,2.089):
            gate.rounded((0,y,GATE+s*.036),(2.356,.055,.031),"armor",.009)
        gate.block((s*1.195,1.823,GATE),(.049,.598,.09),"salvage",.009)
        gate.rounded((s*1.136,2.029,GATE+.038),(.15,.042,.027),"chassis",.008)
        for x in (.47,1.025):
            p.block((s*x,1.467,4.159),(.198,.085,.141),"chassis",.007)
            p.pipe((s*x-.145,DECK,GATE),(s*x+.145,DECK,GATE),.021,"alloy")
            gate.pipe((s*x-.083,DECK+.028,GATE),(s*x+.083,DECK+.028,GATE),.019,"salvage")
    m.joint("TailLight",(.759,1.176,4.008))
    m.joint("LoadingLight",(.901,1.176,4.008))
    m.hit("Cargo",(0,DECK+.557,MIDDLE),(1.658,1.114,3.987))


def cargo(m):
    # FieldLogistics rotates each scaled copy of the freight across the truck.
    freight = m.joint("Freight",(0,DECK,MIDDLE))
    for x in (-.651,0,.651):
        freight.block((x,DECK+.061,MIDDLE),(.116,.122,3.987),"oak",.013)
    for i in range(16):
        freight.block((0,DECK+.131,MIDDLE+(i-7.5)*.248),(1.605,.046,.237),"pallet",.008)
    for s in SIDES:
        z = MIDDLE+s*.984
        for t in SIDES:
            # Two lockers abreast. With the benches down one of them fits between the men.
            x = t*.392
            freight.rounded((x,2.113,z),(.775,.917,1.932),"locker",.037)
            freight.rounded((x,2.569,z),(.782,.085,1.951),"salvage",.028)
            for dx in (-.225,.225):
                freight.block((x+dx,2.108,z+s*.962),(.066,.912,.036),"web",.009)
                freight.rounded((x+dx,2.438,z+s*.977),(.107,.144,.044),"steel",.009)
        for dz in (-.599,.599):
            strap = [(x,2.13+y,z+dz) for x,y in octagon(1.594,.971,.048)]
            for a,b in zip(strap,strap[1:]+strap[:1]):
                freight.bar(a,b,.017,.063,"web")
            for t in SIDES:
                freight.rounded((t*.791,2.163,z+dz),(.052,.123,.113),"alloy",.011)


def headboard(p):
    # Rigid mesh protector between the load and the sleeper. Keep its rear
    # edge at the roller origin so the moving sheet cannot pull it backwards.
    z = START+.043
    for s in SIDES:
        p.block((s*1.152,2.486,z),(.062,2.003,.067),"chassis",.009)
        p.block((s*1.145,2.348,z),(.122,.148,.109),"trim",.009)
    for y in (2.334,3.435):
        p.block((0,y,z),(2.334,.05,.057),"chassis",.009)
    for i in range(-10,11):
        p.block((i*.108,2.881,z),(.013,1.106,.012),"alloy")
    for i in range(8):
        p.block((0,2.418+i*.134,z+.007),(2.292,.011,.012),"steel")
    for h in (1.632,1.862,2.092,2.274):
        p.rounded((0,h,z+.018),(2.334,.074,.049),"salvage",.009)
    # The rear windows and raised air intake are visible through the mesh.
    p.pipe((-.574,1.576,-2.043),(-.574,2.719,-2.043),.088,"seal",n=16)
    p.rounded((-.574,2.773,-2.043),(.349,.247,.171),"chassis",.052)
    for i in range(5):
        p.block((-.574,2.69+i*.04,-1.957),(.272,.013,.012),"trim",.004)


def canopy(m):
    # The bow remains cylindrical as the sheet gathers to 6.5% of its length.
    # A slight sag between rails keeps the canvas clear of the folded benches.
    start,end = START+.067,4.17
    cover = m.joint("Canopy",(0,3.401,start))
    sections = []
    for i in range(73):
        z = start+(end-start)*i/72
        sag = .046*sin(i*pi/12)**2
        sections.append((z,sag))
    roof = []
    for z,sag in sections:
        roof.append([(x,h-sag,z) for x,h in ((-1.249,3.364),(-1.249,3.405),
                     (-1.194,3.438),(-.508,3.494),(0,3.51),(.508,3.494),
                     (1.194,3.438),(1.249,3.405),(1.249,3.364),(0,3.454))])
    cover.sweep(roof,"canvas")
    # The sliding bows sit in the top rails, outboard of the folding benches.
    # Group them with the cloth so the weapon carrier loses the entire frame.
    for i in range(0,73,12):
        z = sections[i][0]
        cover.tube([(x,y,z) for x,y in ((-1.224,2.052),(-1.175,2.36),
                   (-1.172,3.332),(-1.109,3.386),(0,3.449),(1.109,3.386),
                   (1.172,3.332),(1.175,2.36),(1.224,2.052))],.018,"steel",10)
    for s in SIDES:
        curtain = []
        hem = []
        for j,(z,sag) in enumerate(sections):
            fold = .009*sin(j*pi/3)+.011*sin(j*pi/6)**2
            x = 1.226+fold
            bottom = 2.099+.014*sin(j*pi/6)**2
            outline = [(x-.013,bottom),(x-.027,2.352),(x-.025,2.592),
                       (1.192+fold*.53,3.064),(1.196,3.403-sag),
                       (1.23,3.404-sag),(1.221+fold*.53,3.063),
                       (x,2.589),(x+.008,2.337),(x+.015,bottom)]
            curtain.append([(s*u,h,z) for u,h in outline[::s]])
            hem.append((s*(x+.011),bottom+.019,z))
        cover.sweep(curtain,"canvas")
        cover.tube(hem,.013,"hem")
        for i in range(1,12):
            x,h,z = hem[i*6]
            cover.pipe((x-s*.02,h+.029,z),(x+s*.019,h+.029,z),.028,"steel",cap="hem",n=12)
            if i%2==0:
                # The strap eyelets shed water across the pressed yellow boards.
                m.drains.append((x,h,z,.29+.083*(i%3)))
                cover.bar((s*1.227,h+.029,z),(s*1.223,3.417,z),.017,.039,"hem")
                cover.rounded((s*1.236,2.342,z),(.024,.079,.058),"alloy",.005)
    bow = m.joint("Bow_Detail",(0,3.4,4.17))
    bow.pipe((-1.257,3.4,4.17),(1.257,3.4,4.17),.081,"tarpaulin",n=24)
    for s in SIDES:
        bow.pipe((s*1.188,3.4,4.17),(s*1.263,3.4,4.17),.084,"hem",cap="locker",n=24)
        bow.stud((s*1.254,3.4,4.17),(s,0,0),.023,"steel")


def kamaz43118():
    m = Assembly("FreeHauler",PAINT,screen=(1.054,2.11,2.874))
    m.joint("Detail")
    chassis(m)
    sleeper(m)
    platform(m)
    headboard(m.parts["Detail"])
    cargo(m)
    canopy(m)
    breach(m,(.183,1.437,-3.829),.535)
    debris(m,1.164,3.947)
    return m


def master():
    # Wear uses Blender space. Boots scuff the steps and sill, hands catch
    # the door pulls and the two pairs of drop-side latches at the centre.
    kamaz43118().build(dust=1.,service=.9,
                       wear=[((0,-1.23,1.552),(1.25,.42,3.1)),
                             *[((s*1.051,3.73,1.076),(3.2,2.3,2.6)) for s in SIDES],
                             *[((s*1.142,3.086,1.839),(8.,5.8,7.)) for s in SIDES],
                             *[((s*1.251,-MIDDLE,2.032),(8.,5.,4.8)) for s in SIDES]],
                       fuel=[(-1.129,1.522,1.108)])
