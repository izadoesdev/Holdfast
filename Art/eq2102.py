"""Dongfeng EQ2102 6x6. The original two-row cab, short 4.27 m bed and singles.

Envelope, axle centres, gauge, unladen deck height and box clear dimensions
https://www.dfwarrior.com/Dongfeng-EQ2102-Series-Off-road-Motors-Handbook-Parameter-and-Features-Basic-Parameters-id3712609.html
https://www.eastwindtrucks.com/en/products/eq2102-family/eq2102/
Ladder section and tyre size
https://www.ricalttruck.com/Products_center/Dongfeng_EQ2102_off-road_vehicle.html
Fanya short-bed walkaround, front, sides, rear, headboard
https://fydftruck.com/uploads/2330.jpg
https://fydftruck.com/uploads/2258.jpg
https://fydftruck.com/uploads/9124.jpg
https://fydftruck.com/uploads/8178.jpg
https://fydftruck.com/uploads/7186.jpg
https://fydftruck.com/uploads/6204.jpg
Six sockets, roof bows from inside the related long bed, cab details
https://www.dfwarrior.com/Dongfeng-EQ2102-Series-Off-road-Motor-User-Manual-Parameter-and-Feature-Assembly-Structure-2-id3571609.html
https://www.fydftruck.com/uploads/4251.jpg
https://www.sohu.com/a/541411882_121213303
The retractable canvas, cases and folding seats are the game's supply fit.
"""
from math import cos, sin, pi, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation

# The handbook gives 4100 mm to the centre of the tandem. The overhang
# and the arch crown are estimates from Fanya's left side photograph.
AXLES = (-2.47,1.005,2.255)
GAUGES = (.938,.935,.935)
RADIUS = .538
HEAD, TAIL, DECK = -.66,3.67,1.36
CENTER = (HEAD+TAIL)/2
FIRST, LAST = HEAD+.029,TAIL-.081


def panel(p,x,width,outline,tile):
    p.sweep([[Vector((u,y,z)) for z,y in outline] for u in (x-width/2,x+width/2)],tile)


def tyre(p,center,normal):
    along,up = Vector(normal),Vector((0,1,0))
    tangent = along.cross(up)
    def at(u,y=0,z=0):
        return Vector(center)+along*u+up*y+tangent*z
    p.lathe(at(-.159),at(.159),[(0,.257),(.009,.384),(.049,.458),(.138,.511),
            (.221,.518),(.779,.518),(.862,.511),(.951,.458),(.991,.384),
            (1,.298),(.995,.266),(.91,.25)],"rubber",44)
    # Offset chevrons meet at the crown. Each lug turns down onto its shoulder.
    for i in range(28):
        for s in SIDES:
            angle = tau*(i+s*.182)/28
            def lug(x,z,r):
                a = angle+(z-.41*x)/RADIUS
                r -= max(0,x-.097)*.92
                return at(s*x,r*cos(a),r*sin(a))
            outline = [(.003,-.03),(.024,-.042),(.081,-.042),(.089,-.026),
                       (.149,-.026),(.149,.032),(.111,.032),(.086,.045),(.003,.045)]
            p.sweep([[lug(x,z,r) for x,z in outline[::s]] for r in (.496,RADIUS)],"rubber")
    for r,u,w in ((.409,.154,.005),(.317,.157,.004),(.277,.157,.006)):
        points = [at(u,r*a,r*b) for a,b in circle(36)]
        p.tube(points+points[:1],w,"rubber")
    p.lathe(at(-.119),at(.167),[(0,.252),(.978,.27),(1,.259),(.985,.246),
            (.792,.224),(.761,.194),(.907,.138),(.905,.079)],"hub",36)
    p.pipe(at(.132),at(.164),.099,"axle",tip=.086,n=18)
    p.pipe(at(.163),at(.181),.063,"hub",tip=.051,n=16)
    for a,b in circle(8):
        p.pipe(at(.101,.196*a,.196*b),at(.113,.196*a,.196*b),.034,"night",n=10)
        p.pipe(at(.134,.126*a,.126*b),at(.147,.126*a,.126*b),.022,"steel",n=10)
        p.stud(at(.147,.126*a,.126*b),along,.015,"alloy")
        p.stud(at(.164,.075*a,.075*b),along,.009,"hub")


def chassis(m):
    p = m.body
    for s,side in zip(SIDES,"LR"):
        p.block((s*.449,.972,-.012),(.075,.232,6.818),"axle",.009)
        tag = f"Wheel{int(s>0)}0"
        center = (s*GAUGES[0],RADIUS,AXLES[0])
        tyre(m.joint(tag,center),center,(s,0,0))
        for i in (1,2):
            m.copies.append((tag[:-1]+str(i),tag,(s*GAUGES[i],RADIUS,AXLES[i]),0))
        m.hit("Track"+side,(s*.9365,RADIUS,(AXLES[0]+AXLES[-1])/2),
              (.321,2*RADIUS,AXLES[-1]-AXLES[0]+2*RADIUS))
        p.block((s*.935,.944,2.958),(.473,.70,.038),"rubber",.008,rotation(x=-16))
    for z in AXLES:
        p.pipe((-.861,RADIUS,z),(.861,RADIUS,z),.086,"axle",n=14)
        p.lathe((-.26,RADIUS,z),(.26,RADIUS,z),[(0,.082),(.28,.183),(.63,.196),(1,.086)],"axle",16)
    p.rounded((-.804,.79,-.08),(.557,.496,1.087),"armor",.079)
    p.rounded((.811,.824,-.238),(.549,.447,.748),"hub",.036)
    p.block((0,1.159,-.987),(2.076,.176,.542),"armor",.048)
    tyre(m.parts["Detail"],(-.491,1.797,-.997),(0,0,1))
    p.rounded((.723,1.692,-.973),(.549,.928,.406),"armor",.042)


def undercarriage(p):
    for z in (-3.247,-1.481,-.669,.408,1.645,2.911,3.349):
        p.block((0,.963,z),(.837,.169,.069),"axle",.012)
    for a,b in ((-2.441,-1.167),(-1.006,.988),(1.05,2.213)):
        p.pipe((0,.543,a),(0,.543,b),.047,"steel",n=10)
    p.rounded((0,.732,-1.11),(.427,.391,.44),"axle",.04)
    for s in SIDES:
        # Front shackles and the back-to-back rear spring packs on the equalizer.
        for z,length,bow in ((AXLES[0],.683,.103),(1.63,.66,-.109)):
            for h in range(4):
                a = length-.063*h
                y = .692+.021*h
                for i in (-2,-1,0,1):
                    def end(j):
                        return (s*.52,y+bow*((j/2)**2-.48),z+j*a/2)
                    p.bar(end(i),end(i+1),.093,.022,"axle")
        for z in (-3.125,-1.825,1.63):
            p.block((s*.519,.838,z),(.11,.234,.129),"axle",.012)
            p.pipe((s*.458,.782,z),(s*.598,.782,z),.044,"hub",cap="steel")
        for z in AXLES:
            p.rounded((s*.697,RADIUS,z),(.182,.346,.347),"axle",.036)
            p.pipe((s*.502,.617,z),(s*.421,1.056,z+.276),.033,"steel")
            p.pipe((s*.454,.878,z+.164),(s*.421,1.056,z+.276),.054,"axle")
        p.bar((s*.497,.99,2.768),(s*1.126,1.233,2.867),.061,.052,"axle")
        p.block((s*.935,1.206,2.889),(.487,.078,.052),"armor",.008)
        for x in (.761,.935,1.109):
            p.stud((s*x,1.203,2.916),(0,0,1),.014,"steel")
        p.bar((s*.461,.821,3.278),(s*1.087,.964,3.315),.066,.07,"hub")
    for z in (-.378,.217):
        p.tube([(-.501,1.084,z),(-1.008,1.05,z),(-1.092,.979,z),(-1.092,.609,z),
                (-1.008,.531,z),(-.56,.531,z),(-.461,.935,z)],.021,"alloy",8)
    p.pipe((-.929,1.012,.011),(-.982,1.081,.011),.062,"steel",cap="hub",n=16)
    p.block((.811,1.028,-.238),(.569,.048,.765),"panel",.009)
    for z in (-.503,.028):
        p.block((1.089,.988,z),(.037,.135,.062),"steel",.006)
    for y in (.681,.91):
        p.pipe((.703,y,.164),(.703,y,.56),.101,"axle",n=14)
    p.tube([(.382,.672,-1.823),(.42,.694,-1.045),(.723,.782,-.899),
            (.862,.838,-.893),(1.123,.776,-.893)],.051,"steel",10)
    p.pipe((1.12,.776,-.893),(1.132,.772,-.893),.039,"night",n=12)
    p.pipe((-.491,1.797,-1.257),(-.491,1.797,-.728),.067,"steel",n=12)
    for x in (-.913,-.085):
        p.bar((x,1.218,-.792),(-.491,1.797,-.792),.062,.07,"armor")
    p.tube([(-.519,1.214,-1.189),(-.519,2.27,-1.189),(-.519,2.344,-1.091),
            (-.519,2.344,-.899),(-.519,2.267,-.806),(-.519,1.237,-.806)],.021,"web")
    p.rounded((.723,2.146,-.973),(.556,.055,.416),"hub",.012)
    p.handle((.723,2.17,-.973),.19,.043,.012,"steel")
    p.block((0,.873,3.456),(1.149,.261,.137),"armor",.019)
    p.tube([(-.131,.857,3.497),(-.118,.802,3.598),(0,.783,3.623),
            (.118,.802,3.598),(.131,.857,3.497)],.025,"steel",10)


def cab(m):
    p = m.body
    # Nose below the single screen, wheel-arch floor, rear shell and roof cap.
    p.rounded((0,1.006,-3.527),(2.235,.243,.218),"axle",.024)
    p.hull([(1.101,2.091,.506,.052,0,-3.264),(1.783,2.171,.55,.067,0,-3.254),
            (1.893,2.16,.524,.071,0,-3.231)],"hull")
    p.rounded((0,1.363,-2.242),(2.098,.114,1.848),"coal",.031)
    p.rounded((0,1.989,-1.349),(2.102,1.274,.101),"hull",.025)
    p.hull([(2.598,2.164,1.959,.073,0,-2.279),(2.663,2.141,1.912,.091,0,-2.272),
            (2.711,2.073,1.818,.128,0,-2.267),(2.74,1.807,1.575,.123,0,-2.258)],"panel")
    p.rounded((0,2.239,-3.361),(2.041,.811,.078),"trim",.034,rotation(x=19))
    p.rounded((0,2.242,-3.39),(1.983,.75,.056),"glass",.024,rotation(x=19))
    p.rounded((0,1.323,-3.539),(2.041,.378,.058),"night",.018)
    for i in range(3):
        p.block((0,1.195+.119*i,-3.57),(2.037,.067,.042),"armor",.013)
    p.tube([(-.685,1.216,-3.641),(-.685,1.685,-3.641),(-.625,1.751,-3.641),
            (.625,1.751,-3.641),(.685,1.685,-3.641),(.685,1.216,-3.641)],.025,"hub",10)
    guard = [(.981,1.119),(1.034,1.133),(1.074,1.177),(1.088,1.228),
             (1.088,1.447),(1.077,1.497),(1.034,1.538),(.981,1.552)]
    p.tube([(-x,y,-3.72) for x,y in guard]+[(x,y,-3.72) for x,y in guard[::-1]]
           +[(-.981,1.119,-3.72)],.0275,"hub",12)
    for s,side in zip(SIDES,"LR"):
        p.rounded((s*.373,1.308,-3.634),(.077,.9,.129),"armor",.016)
        p.rounded((s*.844,1.298,-3.576),(.368,.177,.045),"trim",.017)
        p.rounded((s*.86,1.678,-3.536),(.233,.147,.037),"trim",.018)
        p.bar((s*1.03,1.854,-3.473),(s*1.03,2.615,-3.209),.083,.095,"hull",.013)
        p.rounded((s*1.043,1.977,-2.254),(.093,1.262,.093),"hull",.014)
        p.rounded((s*1.04,1.977,-1.362),(.092,1.264,.111),"hull",.014)
        rear = m.joint("SideDoor"+side,(s*1.097,1.804,-2.199))
        rear.rounded((s*1.066,1.974,-1.812),(.062,1.242,.773),"hull",.018)
        for w,h,x,tile in ((.631,.659,1.101,"trim"),(.58,.607,1.114,"glass")):
            rear.rounded((s*x,2.225,-1.823),(.024,h,w),tile,.011)
        door = m.joint("CabDoor"+side,(s*1.097,1.804,-3.414))
        panel(door,s*1.066,.062,[(-3.412,1.15),(-3.015,1.15),(-2.919,1.29),
               (-2.789,1.353),(-2.31,1.353),(-2.31,2.595),(-3.169,2.595),(-3.412,1.872)],"hull")
        for pad,x,tile in ((0,1.101,"trim"),(.032,1.115,"glass")):
            panel(door,s*x,.024,[(-3.354+pad,1.89+pad),(-2.354-pad,1.89+pad),
                    (-2.354-pad,2.561-pad),(-3.122+pad,2.561-pad)],tile)
        door.rounded((s*1.341,2.272,-3.258),(.163,.342,.085),"coal",.026)
        door.tube([(s*1.074,1.846,-3.401),(s*1.354,2.042,-3.302),
                   (s*1.354,2.564,-3.302),(s*1.073,2.639,-3.146)],.014,"hub")
        p.rounded((s*.557,1.493,-2.714),(.508,.153,.477),"coal",.032)
        p.rounded((s*.557,1.797,-2.444),(.496,.726,.123),"trim",.039,rotation(x=9))
        p.block((s*.937,.975,-3.27),(.354,.067,.389),"grip",.015)
        p.bar((s*.933,.995,-3.08),(s*.933,1.33,-2.903),.401,.06,"hub")
        p.bar((s*.935,1.328,-1.982),(s*.935,.753,-1.777),.408,.047,"axle")
        for y in (.606,.932):
            p.block((s*1.001,y,-1.532),(.257,.039,.312),"grip",.012)
        for z in (-1.68,-1.385):
            p.bar((s*.94,1.361,z),(s*1.062,.608,z),.034,.033,"armor")
    p.rounded((0,1.509,-1.763),(1.896,.167,.432),"coal",.03)
    p.rounded((0,1.829,-1.481),(1.894,.696,.119),"trim",.032,rotation(x=6))
    m.joint("SeatDriver",(-.557,1.57,-2.714))
    m.joint("SeatCabR",(.557,1.57,-2.714))
    m.hit("Hull",(0,1.842,-2.428),(2.134,1.78,2.243))
    m.hit("Engine",(0,1.079,-2.477),(1.178,.879,1.62))


def cab_fittings(m):
    p = m.parts["Detail"]
    # Three wiper arcs share one raked pane. Keep the parked blades on the glass.
    for x in (-.667,0,.667):
        p.pipe((x+.187,1.826,-3.49),(x+.187,1.826,-3.554),.027,"coal")
        p.bar((x+.187,1.826,-3.554),(x,1.935,-3.544),.018,.016,"ink")
        p.bar((x-.269,1.951,-3.531),(x+.231,1.91,-3.545),.022,.013,"ink")
        p.block((x,1.932,-3.546),(.071,.027,.014),"trim",.004)
    p.block((0,1.782,-3.516),(2.043,.022,.021),"armor",.008)
    p.block((0,1.005,-3.639),(.594,.122,.022),"night",.007)
    p.rounded((0,2.16,-1.301),(1.623,.603,.037),"trim",.016)
    p.rounded((0,2.16,-1.281),(1.565,.552,.027),"glass",.011)
    for i in range(-6,7):
        p.bar((i*.127,1.886,-1.254),(i*.127,2.439,-1.254),.009,.012,"axle")
    for y in (1.898,2.164,2.43):
        p.block((0,y,-1.257),(1.581,.014,.017),"axle")
    for i in range(-3,4):
        p.rounded((i*.229,2.739,-2.241),(.074,.014,1.402),"panel",.006,cut=.029)
    p.rounded((0,1.826,-3.043),(1.973,.168,.298),"coal",.029)
    p.rounded((-.557,1.915,-3.023),(.477,.139,.211),"trim",.028)
    p.pipe((-.557,1.671,-3.021),(-.557,1.956,-2.925),.038,"coal")
    p.ring((-.557,1.956,-2.925),.196,.018,"ink",rotation(x=19),28)
    for a,b in circle(3):
        p.bar((-.557,1.956,-2.925),(-.557+.192*a,1.956-.062*b,-2.925+.181*b),.026,.018,"coal")
    for s,side in zip(SIDES,"LR"):
        door,rear = m.parts["CabDoor"+side],m.parts["SideDoor"+side]
        # Raised waist pressings, fixed quarter lights and latch bars.
        for leaf,front,back in ((door,-3.412,-2.31),(rear,-2.198,-1.426)):
            for y,h in ((1.514,.016),(1.774,.028)):
                leaf.block((s*1.098,y,(front+back)/2),(.013,h,back-front-.023),"panel",.005)
            leaf.rounded((s*1.108,1.522,back-.126),(.031,.054,.176),"ink",.011)
            leaf.rounded((s*1.125,1.536,back-.126),(.029,.031,.148),"steel",.008)
            leaf.pipe((s*1.094,1.454,back-.083),(s*1.112,1.454,back-.083),.017,"alloy",n=10)
            m.drains.append((s*1.098,1.493,back-.119,.156))
            for y in (1.415,1.786):
                leaf.pipe((s*1.094,y-.033,front+.011),(s*1.094,y+.033,front+.011),.012,"hub")
        door.block((s*1.125,2.222,-3.048),(.022,.63,.03),"trim",.005)
        door.rounded((s*1.106,1.323,-3.239),(.027,.073,.157),"amber",.011)
        door.rounded((s*1.341,2.272,-3.21),(.13,.306,.019),"glass",.008)
        door.pipe((s*1.352,2.284,-3.302),(s*1.31,2.284,-3.273),.022,"steel")
        p.tube([(s*1.084,1.393,-2.254),(s*1.143,1.423,-2.254),
                (s*1.143,2.152,-2.254),(s*1.081,2.19,-2.254)],.013,"axle",8)
        p.block((s*1.078,2.605,-2.274),(.051,.034,1.903),"hub",.014)
        p.tube([(s*1.102,.984,-3.097),(s*1.102,1.154,-3.015),
                (s*1.102,1.269,-2.932),(s*1.102,1.317,-2.857),
                (s*1.102,1.34,-2.769),(s*1.102,1.34,-1.355)],.021,"armor",8)
        for z,y,depth in ((-3.27,1.011,.347),(-1.532,.628,.284),(-1.532,.954,.284)):
            for i in range(6):
                p.block((s*1.008,y,z+depth*(i-2.5)/6),(.217,.012,.014),"steel")
        for x in (.76,.925):
            p.rounded((s*x,1.298,-3.602),(.153,.138,.024),"alloy",.008)
            p.rounded((s*x,1.298,-3.617),(.127,.109,.017),"lamp",.006)
        p.rounded((s*.828,1.678,-3.555),(.144,.119,.022),"amber",.009)
        p.rounded((s*.935,1.678,-3.555),(.061,.119,.022),"lamp",.007)
        p.rounded((s*.873,1.005,-3.638),(.214,.129,.036),"trim",.011)
        p.rounded((s*.873,1.005,-3.659),(.169,.092,.019),"lamp",.008)
        for y in (.924,1.071,1.729):
            p.stud((s*.373,y,-3.699),(0,0,-1),.017,"steel")
        for y in (1.132,1.541):
            p.pipe((s*.373,y,-3.654),(s*.373,y,-3.719),.031,"hub")
        p.rounded((s*.598,1.002,-3.635),(.128,.104,.026),"night",.011)
        p.tube([(s*.542,.982,-3.64),(s*.561,.915,-3.687),
                (s*.635,.915,-3.687),(s*.654,.982,-3.64)],.015,"steel",8)
        for x in (.162,.626):
            p.stud((s*x,1.433,-3.592),(0,0,-1),.011,"steel")
    # Kerb mirror on the passenger side is fixed to the forward roof corner.
    p.tube([(.927,2.605,-3.194),(.971,2.613,-3.588),(1.267,2.617,-3.592),
            (1.314,2.57,-3.592),(1.314,2.409,-3.592)],.012,"hub")
    p.bar((1.02,2.34,-3.36),(.971,2.613,-3.588),.024,.022,"hub")
    p.pipe((1.314,2.44,-3.592),(1.308,2.392,-3.562),.086,"hub",cap="glass",n=20)


def platform(m):
    p,d = m.body,m.parts["Detail"]
    p.block((0,DECK-.087,CENTER),(2.391,.122,4.382),"hub",.012)
    for i in range(-5,6):
        x = i*.208
        p.block((x,DECK-.014,CENTER),(.204,.028,4.266),"plank",.005)
        for z in (HEAD+.123,TAIL-.123):
            d.stud((x,DECK,z),r=.007,tile="alloy")
    p.block((0,DECK+.452,HEAD),(2.352,.904,.06),"hull",.009)
    p.block((0,2.577,HEAD),(2.38,.061,.063),"armor",.009)
    for i in range(-4,5):
        p.block((i*.291,2.403,HEAD),(.037,.378,.035),"hub",.007)
    p.block((.764,2.403,HEAD),(.756,.362,.05),"hull",.008)
    for s,side in zip(SIDES,"LR"):
        for half in SIDES:
            z = CENTER+half*1.071
            p.block((s*1.168,DECK+.258,z),(.042,.516,2.121),"hull",.008)
            p.block((s*1.168,DECK+.721,z),(.042,.358,2.121),"panel",.008)
            for h in (.062,.202,.342,.482,.873):
                d.rounded((s*1.19,DECK+h,z),(.04,.053,2.119),"armor",.009)
            for h in (.075,.484,.881):
                d.block((s*1.145,DECK+h,z),(.008,.04,2.119),"hub")
        for z in (HEAD+.047,CENTER,TAIL-.047):
            d.block((s*1.211,DECK+.164,z),(.041,.384,.079),"hub",.007)
            d.handle((s*1.211,1.66,z),.132,.037,.011,"steel",rotation(z=-s*90))
        for i in range(6):
            z = HEAD+.068+i*(TAIL-HEAD-.136)/5
            p.block((s*1.208,DECK+.398,z),(.054,.998,.069),"armor",.009)
            d.block((s*1.208,DECK+.897,z),(.054,.014,.069),"hub",.004,top="night")
            for h in (.059,.474,.839):
                d.stud((s*1.235,DECK+h,z),(s,0,0),.012,"steel")
            d.pipe((s*1.206,DECK-.018,z-.12),(s*1.206,DECK-.018,z+.12),.026,"hub",cap="alloy")
            d.block((s*1.215,DECK+.044,z),(.029,.119,.122),"hub",.006)
            d.bar((s*.449,1.092,z),(s*1.175,1.214,z),.067,.056,"axle")
            if i<5:
                # Shallow inward stampings under the upper lap of each dropside.
                for j in range(7):
                    for y in (1.977,2.074,2.171):
                        d.pipe((s*1.188,y,z+.124+j*.098),(s*1.195,y,z+.124+j*.098),
                               .019,"hub",tip=.011,cap="armor",n=8)
                for dz in (.211,.631):
                    d.handle((s*1.19,1.567,z+dz),.126,.044,.009,"steel",rotation(y=90,z=-s*90))
        for i in range(4):
            z = CENTER+(i-1.5)*1.149
            d.block((s*1.129,DECK+.186,z),(.038,.376,.052),"armor")
            d.pipe((s*1.111,DECK+.391,z-.091),(s*1.111,DECK+.391,z+.091),.024,"steel")
        bench=m.joint("Bench"+side,(s*1.111,DECK+.391,CENTER))
        for x in (.862,1.032):
            bench.rounded((s*x,DECK+.389,CENTER),(.159,.047,3.985),"web",.012)
        for i in range(4):
            z = CENTER+(i-1.5)*1.149
            bench.block((s*.954,DECK+.346,z),(.308,.041,.045),"armor",.008)
            for x in (.862,1.032):
                bench.stud((s*x,DECK+.412,z),r=.006,tile="alloy")
        for i in range(6):
            m.joint("SeatPassenger"+str(i*2+int(s>0)),(s*.947,DECK+.415,CENTER+(i-2.5)*.656))
        d.block((s*.917,.965,3.312),(.377,.197,.162),"hub",.017)
        d.rounded((s*.877,.965,3.405),(.215,.127,.039),"red",.011)
        d.rounded((s*1.039,.965,3.405),(.084,.127,.039),"amber",.011)
        d.bar((s*1.074,1.218,3.329),(s*.926,1.054,3.312),.042,.039,"hub")
        d.bar((s*.749,1.218,3.329),(s*.854,1.054,3.312),.042,.039,"hub")
        d.block((s*1.157,1.769,3.673),(.081,.081,.099),"hub",.007)
        d.pipe((s*1.119,1.77,3.724),(s*1.193,1.77,3.724),.018,"steel")
        # Inside edge of the boards doubles as the upright stop for the seats.
        d.block((s*1.145,DECK+.686,CENTER),(.006,.137,4.21),"web")
    g = m.joint("Gate",(0,DECK,TAIL))
    g.block((0,DECK+.269,TAIL),(2.287,.538,.06),"hull",.01)
    for h in (.065,.202,.339,.476):
        g.block((0,DECK+h,TAIL+.034),(2.258,.048,.029),"armor",.009)
    for x in (-.723,0,.723):
        d.pipe((x-.125,DECK,TAIL),(x+.125,DECK,TAIL),.031,"hub",cap="steel")
        g.block((x,DECK+.059,TAIL+.043),(.113,.11,.037),"hub",.006)
        for offset in (-.037,.037):
            g.stud((x+offset,DECK+.091,TAIL+.062),(0,0,1),.012,"alloy")
    for x in (-1.09,-.724,-.358,0,.358,.724,1.09):
        g.block((x,DECK+.269,TAIL+.047),(.065,.536,.034),"armor",.004)
        for h in (.068,.464):
            g.stud((x,DECK+h,TAIL+.064),(0,0,1),.011,"hub")
    for x in (-.91,-.365,.42):
        g.handle((x,DECK+.535,TAIL),.203,.107,.015,"hub")
    d.block((0,1.147,3.653),(.437,.127,.033),"axle",.008)
    m.joint("TailLight",(.917,.965,3.426))
    m.hit("Cargo",(0,DECK+.536,CENTER),(1.93,1.072,3.822))


def supplies(m):
    load = m.joint("Freight",(0,DECK,CENTER))
    for i in range(3):
        z = CENTER+(i-1)*1.278
        for x in (-.825,0,.825):
            load.block((x,DECK+.041,z),(.119,.082,1.234),"plank",.004)
        for k in range(6):
            load.block((0,DECK+.097,z+(k-2.5)*.212),(1.91,.03,.184),"plank",.004)
        for s in SIDES:
            for j in range(2):
                y = DECK+.352+j*.48
                load.rounded((s*.478,y,z),(.929,.476,1.206),"olive" if (i+j)%2 else "web",.023)
                load.rounded((s*.478,y+.145,z),(.946,.071,1.225),"hub",.012)
                for u in (-.277,.277):
                    load.block((s*.478+u,y+.122,z+.615),(.071,.107,.025),"alloy",.007)
                load.handle((s*.478,y+.024,z+.601),.186,.032,.011,"steel",rotation(x=90))
            for offset in (-.413,.413):
                load.block((s*.956,DECK+.573,z+offset),(.014,1.006,.046),"grip")
                load.block((s*.966,DECK+.552,z+offset),(.023,.102,.069),"steel",.006)
        for offset in (-.413,.413):
            load.block((0,DECK+1.073,z+offset),(1.921,.015,.046),"grip")
    # The seats fold up beside the full load. Coming down they meet one row of cases (machines.aisle).
    half_load = max(abs(v[0]) for v in load.verts)
    for side in "LR":
        bench = m.parts["Bench"+side]
        pivot = abs(bench.pivot.x)
        reach = pivot-min(abs(v[0]) for v in bench.verts)
        drop = bench.pivot.y-min(v[1] for v in bench.verts)
        assert pivot-reach-(half_load-.478) > .05 and pivot-half_load-drop > .05
        assert pivot+max(v[1] for v in bench.verts)-bench.pivot.y < 1.142


def canopy(m):
    cover = m.joint("Canopy",(0,DECK+.863,FIRST))
    def section(t):
        z = FIRST+(LAST-FIRST)*t
        sag = sin(5*pi*t)**2
        def arch(s):
            return [(s*1.24,2.211+.011*sin(59*t+s),z),(s*(1.25-.021*sag),2.339,z),
                    (s*(1.227-.039*sag),2.597+.014*sin(43*t+s),z),(s*(1.223-.019*sag),2.981,z),
                    (s*1.16,3.048-.022*sag,z),(s*.851,3.143-.033*sag,z),
                    (s*.424,3.209-.04*sag,z)]
        skin = arch(-1)+[(0,3.224-.047*sag,z)]+arch(1)[::-1]
        return skin+[(x*.986,y-.015,z) for x,y,z in skin[::-1]]
    rows = [section(i/40) for i in range(41)]
    cover.sweep(rows,"canvas")
    for j in (0,5,7,9,14):
        cover.tube([row[j] for row in rows],.013,"web")
    for i in range(6):
        z = rows[i*8][0][2]
        cover.tube(rows[i*8][:15],.016,"web",8)
        for s in SIDES:
            cover.bar((s*1.252,2.204,z),(s*1.236,2.974,z),.016,.043,"web")
            cover.block((s*1.257,2.315,z),(.023,.079,.063),"alloy",.007)
    bow = m.joint("Bow_Detail",(0,3.116,LAST))
    bow.pipe((-.865,3.116,LAST),(.865,3.116,LAST),.076,"canvas",n=18)
    for x in (-.742,-.293,.293,.742):
        bow.pipe((x-.029,3.116,LAST),(x+.029,3.116,LAST),.081,"web",n=18)


def eq2102():
    m = Assembly("ChinaHauler",dict(hull="55593f",panel="575b44",armor="4d523c",hub="464934",
                                   grip="474936",weld="4f5341",axle="32322c",web="50513c",
                                   canvas="696b4e",plank="766449"),screen=(.99,1.89,2.597,3))
    m.joint("Detail")
    chassis(m)
    undercarriage(m.parts["Detail"])
    cab(m)
    cab_fittings(m)
    platform(m)
    supplies(m)
    canopy(m)
    assert abs((AXLES[1]+AXLES[2])/2-AXLES[0]-4.10)<.001 and abs(AXLES[2]-AXLES[1]-1.25)<.001
    assert abs(TAIL-HEAD-.06-4.27)<.001
    for name in ("Wheel00","Wheel10"):
        w = m.parts[name]
        assert abs(max((Vector(v)-w.pivot).yz.length for v in w.verts)-RADIUS)<.001
    breach(m,(.06,2.707,-2.548),.374)
    debris(m,1.109,3.541)
    return m


def master():
    # Weather uses Blender coordinates (x, -z, y), including on the hinged parts.
    scuffs = [((s*x,-z,y),radius) for s in SIDES for x,y,z,radius in (
        (1.07,1.017,-3.272,(8,6,21)),(1.09,.946,-1.529,(9,7,23)),
        (1.103,1.51,-2.436,(18,8,14)),(1.103,1.51,-1.552,(18,8,14)),
        (.722,1.416,3.707,(6,16,12)))]
    eq2102().build(wear=scuffs,fuel=((-1.,-.011,1.056),),
                   exhaust=((1.114,.893,.781),(5,5,6)),dust=.4,service=.72)
