"""Ural-4320-50911-40, long three-axle carrier.

The factory handbook gives the bed and tyre options, the 0911 drawing
supplies long chassis dimensions. Cab trim and cover follow the long truck
in the snow. This carrier uses the game's two crew and twelve passengers.

https://shop.uralaz.ru/upload/iblock/177/gbi0hzkra33fxegptx403q43t7harkm0.pdf#page=16
https://shop.uralaz.ru/upload/iblock/100/uej69u7h1gr8bqbip16f8azv7y37t910.pdf#page=28
http://www.avtomash.ru/pred/uralaz/ural4320091140.htm
https://www.td-kama.com/ru/tyre_catalog/truck_all/kama-ural/390-95r20j156/
https://commons.wikimedia.org/wiki/File:Длинный_Урал-4320.JPG
https://commons.wikimedia.org/wiki/File:Ural-4320.jpg
https://commons.wikimedia.org/wiki/File:Ural-4320-truck-Russian_Army.jpg
https://www.autodom03.ru/product/10/69/
https://hdpic.club/uploads/posts/2022-01/1642031412_16-hdpic-club-p-ural-4320-szadi-21.jpg
Short 4320 cab, spare and bonnet in plan
https://www.autoopt.ru/acat/info/ural/ural-4320/images/razmer1.jpg
"""
from math import cos, pi, sin

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs


# Field metres, +X right, +Y up, -Z forward. Only the frame ends at the
# crossmember. The long bed continues aft over the rear towing attachment.
FRONT,REAR = -4.7725,4.7725
AXLES = (FRONT+1.492,FRONT+1.492+4.555,FRONT+1.492+4.555+1.4)
GAUGE,RADIUS = 1.005,.63
FLOOR = 1.50
TAIL = REAR-.0515
HEAD = TAIL-.0515-5.685
HALF = 2.346/2
PEAK = 2.965
LOAD = (0,FLOOR,2.0405)


def side_plate(p,x,width,profile,tile):
    """Extrude a side elevation drawn as (height, longitudinal station)."""
    area = sum(y*v-z*u for (y,z),(u,v) in zip(profile,profile[1:]+profile[:1]))
    section = profile if area<0 else profile[::-1]
    p.sweep([[(a,y,z) for y,z in section] for a in (x-width/2,x+width/2)],tile)


def tyre(p,center,axis,side):
    """Kama-Ural tyre. The spare uses the same casing in its vertical rack."""
    def at(x,y=0,z=0):
        return Vector(center)+axis@Vector((x,y,z))
    p.lathe(at(-.195),at(.195),[(0,.312),(.024,.471),(.051,.526),(.123,.594),
            (.328,.597),(.672,.597),(.877,.594),(.949,.526),(.976,.471),
            (1,.365),(.992,.316),(.965,.283)],"rubber",44)
    # Open chevrons with a paired shoulder tooth. Project the upper contour
    # onto the rolling circle so no corner gives a wheel a different radius.
    for i in range(26):
        for s in SIDES:
            a = (i+s*.232)*2*pi/26
            for row in (((.002,-.011),(.076,-.068),(.132,-.053),(.132,.001),(.069,.023),(.002,.061)),
                        ((.125,.021),(.164,-.017),(.181,.012),(.169,.077),(.134,.078))):
                points = list(row[::s])
                rings = []
                for r in (.547,RADIUS):
                    ring = []
                    for x,t in points:
                        h = r-max(0,x-.132)*.59
                        angle = a+t/RADIUS
                        ring.append(at(s*x,h*cos(angle),h*sin(angle)))
                    rings.append(ring)
                p.sweep(rings,"rubber")
    p.lathe(at(-.199),at(.209),[(0,.278),(.048,.288),(.926,.292),(.982,.326),
            (1,.326),(1,.301),(.838,.211),(.851,.192),(.946,.159),(.964,.141)],"hub",36)
    p.pipe(at(.181),at(.232),.132,"alloy",cap="hub",n=24)
    p.pipe(at(.228),at(.242),.083,"armor",cap="hub",n=16)
    for n,r,u,finish in ((10,.147,.193,"alloy"),(8,.107,.229,"hub")):
        for a,b in circle(n):
            p.stud(at(u,r*a,r*b),axis@Vector((1,0,0)),.014,finish)
    for r,u,tile in ((.307,.206,"alloy"),(.343,.195,"rubber"),(.479,.182,"rubber"),(.513,.176,"rubber")):
        p.ring(at(u),r,.006,tile,axis@rotation(z=90),40)
    p.tube([at(.204,.304,.014),at(.224,.251,.011),at(.237,.125,.008),
            at(.244,.052,.103*side)],.009,"hub",7)


def running_gear(m):
    p = m.body
    for s,side in zip(SIDES,"LR"):
        p.rounded((s*.374,1.013,-.192),(.111,.232,8.831),"hub",.009)
        for i,z in enumerate(AXLES):
            x = s*GAUGE
            q = m.joint(f"Wheel{int(s>0)}{i}",(x,RADIUS,z))
            tyre(q,q.pivot,rotation(y=180 if s<0 else 0),s)
        m.hit("Track"+side,(s*GAUGE,RADIUS,(AXLES[0]+AXLES[-1])/2),
              (.39,RADIUS*2,AXLES[-1]-AXLES[0]+RADIUS*2))
    for z in AXLES:
        p.pipe((-.905,RADIUS,z),(.905,RADIUS,z),.092,"hub",n=12)
        p.bulb((0,RADIUS,z),(.274,.251,.271),"hub",16,7)
        p.rounded((0,.871,z),(.221,.329,.173),"alloy",.019)
    p.rounded((-.787,.831,-.352),(.587,.594,1.619),"armor",.062)
    p.rounded((.783,.822,-.283),(.629,.538,1.249),"hub",.03)
    # Spare carried upright and crosswise between the cab and headboard.
    tyre(p,(.45,1.899,-1.305),rotation(y=90),1)
    p.rounded((.45,1.207,-1.309),(.763,.164,.418),"armor",.018)


def equipment(p):
    # Leaf springs, trunnions and the propeller shafts linking the tandem.
    for z in AXLES:
        p.rounded((0,.973,z),(.881,.134,.139),"hub",.012)
        for s in SIDES:
            p.pipe((s*.256,.63,z),(s*.441,.63,z),.12,"alloy",n=12)
            p.pipe((s*.67,.63,z),(s*.755,.63,z),.145,"hub",n=12)
            p.bar((s*.372,1.033,z-.298),(s*.492,.645,z),.069,.072,"alloy")
            for d in SIDES:
                p.tube([(s*.43,.78,z+.133*d),(s*.443,.541,z+.089*d),
                        (s*.443,.512,z+.043*d)],.014,"alloy")
    p.pipe((0,.846,-2.67),(0,.721,1.127),.068,"alloy",n=12)
    p.pipe((0,.63,1.468),(0,.63,2.487),.076,"alloy",n=12)
    for s in SIDES:
        for z,half in ((AXLES[0],.794),((AXLES[1]+AXLES[2])/2,.844)):
            for i in range(5):
                w = half-i*.066
                y = .821-i*.019
                side_plate(p,s*.413,.091-i*.003,[(y+.081,z-w),(y,z-.165),(y,z+.165),
                    (y+.081,z+w),(y+.097,z+w),(y+.017,z+.165),(y+.017,z-.165),(y+.097,z-w)],"hub")
            for u in (z-half,z+half):
                p.rounded((s*.419,.966,u),(.151,.223,.137),"armor",.016)
                p.stud((s*.491,.915,u),(s,0,0),.033,"alloy")
        p.rounded((s*.427,.888,1.975),(.179,.339,.38),"hub",.024)
        p.pipe((s*.47,.814,1.975),(s*.585,.814,1.975),.123,"hub",cap="alloy",n=16)
        for z in (-.812,.124):
            p.rounded((s*.749,.799,z),(.739,.612,.081),"alloy",.019)
            p.rounded((s*.77,.773,z),(.677,.566,.097),"hub",.014)
            p.bar((s*.387,.959,z),(s*.79,.525,z),.044,.057,"hub")
        for j in range(3):
            p.rounded((s*.388,.94,3.337+.299*j),(.16,.105,.081),"armor",.009)
        # The carrier supports the wheel through its centre and can fold down.
        x = .45+s*.344
        p.bar((x,1.224,-1.226),(x,1.903,-1.126),.05,.064,"armor",.006)
        p.pipe((x-.06,1.222,-1.233),(x+.06,1.222,-1.233),.05,"hub",n=10)
        p.bar((x,1.888,-1.126),(.451,2.062,-1.127),.045,.038,"armor",.007)
    p.pipe((.45,1.899,-1.301),(.45,1.899,-1.097),.08,"hub",n=12)
    p.pipe((-.903,1.096,-.44),(-.903,1.168,-.44),.072,"armor",cap="hub",n=16)
    p.block((-.903,1.17,-.44),(.094,.016,.033),"ink",.005)
    p.rounded((1.1,.821,-.291),(.058,.451,1.175),"armor",.009)
    for z in (-.726,.129):
        p.rounded((1.134,.995,z),(.03,.083,.058),"alloy",.006)
        p.stud((1.144,.994,z),(1,0,0),.014,"steel")
    p.pipe((.482,.775,-1.19),(.482,.775,-.563),.113,"alloy",n=18)
    p.tube([(.447,.761,-1.218),(.591,.591,-1.372),(.653,.445,-1.407),
            (.706,.412,-1.233),(1.018,.412,-.908)],.059,"alloy",10)
    p.lathe((.998,.412,-.928),(1.123,.412,-.803),
            [(0,.06),(.971,.061),(1,.058),(1,.048),(.43,.048)],"steel",14,top="night")


def cabin(m):
    p = m.body
    # Cab floor and rounded shoulders beside full door openings.
    p.rounded((0,1.237,-2.178),(1.706,.249,1.165),"armor",.046)
    p.rounded((0,1.934,-1.614),(1.835,1.304,.106),"hull",.041)
    p.hull([(2.551,1.835,1.152,.082,0,-2.128),(2.671,1.952,1.293,.114,0,-2.163),
            (2.728,1.681,1.111,.131,0,-2.16),(2.75,1.224,.843,.164,0,-2.166)],"hull")
    side_plate(p,0,1.819,[(1.438,-2.89),(1.319,-2.677),(2.625,-2.677),
                        (2.628,-2.773),(2.004,-2.916)],"hull")
    for s,side in zip(SIDES,"LR"):
        x = s*.467
        p.rounded((x,2.297,-2.864),(.884,.59,.091),"ink",.029,rotation(x=13))
        p.rounded((x,2.298,-2.899),(.832,.539,.056),"glass",.02,rotation(x=13))
        door = m.joint("CabDoor"+side,(s*.978,1.896,-2.668))
        side_plate(door,s*.896,.112,[(1.348,-2.638),(1.348,-1.796),
                   (1.477,-1.696),(2.538,-1.696),(2.538,-2.628)],"hull")
        door.rounded((s*.95,2.295,-2.157),(.058,.49,.853),"hub",.018)
        door.rounded((s*.977,2.295,-2.157),(.027,.437,.799),"glass",.011)
        p.rounded((s*.892,.805,-2.091),(.442,.087,.973),"hub",.018)
        p.rounded((s*.805,1.005,-2.128),(.117,.427,1.026),"armor",.014)
        p.rounded((s*.967,.677,-2.499),(.492,.39,.054),"rubber",.009)
    m.joint("SeatDriver",(-.486,1.61,-2.014))
    m.joint("SeatCabR",(.476,1.61,-2.014))


def cab_fittings(m,p):
    p.rounded((0,2.301,-2.913),(.038,.586,.054),"hull",.008,rotation(x=13))
    p.rounded((0,2.658,-2.754),(1.779,.06,.204),"hull",.009,rotation(x=6))
    p.rounded((0,1.888,-2.641),(1.596,.205,.221),"hub",.026)
    p.rounded((0,1.391,-2.157),(1.618,.107,.96),"ink",.013)
    p.tube([(-.52,1.326,-2.561),(-.52,1.538,-2.526),(-.52,1.911,-2.336)],.023,"hub")
    p.ring((-.52,1.911,-2.336),.197,.014,"ink",rotation(x=46),24)
    for a,b in circle(3):
        p.bar((-.52,1.911,-2.336),(-.52+a*.197,1.911-b*.142,-2.336+b*.137),.024,.027,"hub")
    for i in range(3):
        x = (i-1)*.296
        p.rounded((x,2.742,-2.471),(.095,.035,.137),"hub",.009)
        p.rounded((x,2.767,-2.502),(.071,.042,.09),"amber",.016)
    for s,side in zip(SIDES,"LR"):
        p.rounded((s*.461,1.499,-2.014),(.592,.234,.494),"hub",.027)
        p.rounded((s*.461,1.618,-2.014),(.623,.111,.539),"web",.036)
        p.rounded((s*.461,1.877,-1.778),(.624,.552,.118),"web",.034,rotation(x=8))
        p.rounded((s*.9,1.922,-1.646),(.103,1.297,.068),"hull",.013)
        p.rounded((s*.899,1.967,-2.671),(.11,1.201,.054),"hull",.011)
        p.tube([(s*.953,2.59,-1.644),(s*.951,2.619,-1.698),
                (s*.951,2.619,-2.681),(s*.874,2.607,-2.803)],.016,"panel",8)
        p.tube([(s*.912,2.019,-2.942),(s*.913,2.58,-2.817),(s*.862,2.625,-2.799)],.017,"hull",8)
        p.pipe((s*.148,2.056,-2.924),(s*.148,2.051,-3.006),.024,"alloy",n=12)
        p.bar((s*.148,2.066,-3.),(s*.562,2.116,-2.98),.015,.012,"hub")
        p.bar((s*.248,2.134,-2.979),(s*.823,2.103,-2.991),.017,.016,"ink")
        p.rounded((s*.858,.877,-2.083),(.374,.058,.899),"armor",.01)
        for i in range(19):
            p.block((s*.951,.912,-2.486+i*.044),(.248,.015,.015),"grip",.004)
        p.rounded((s*.892,1.107,-2.109),(.304,.053,.898),"armor",.01)
        for z in (-2.491,-1.694):
            p.bar((s*.881,.814,z),(s*.881,1.328,z),.033,.049,"hub")
        # Outboard mirror frames attach to the fixed windscreen pillars.
        p.tube([(s*.899,2.059,-2.772),(s*1.268,1.992,-2.827),
                (s*1.327,2.041,-2.832),(s*1.327,2.529,-2.841),
                (s*1.274,2.562,-2.84),(s*.835,2.57,-2.817)],.012,"hub",8)
        mirror = rotation(y=-28 if s>0 else 18)
        center = Vector((s*1.324,2.277,-2.838))
        p.rounded(center,(.166,.373,.066),"hub",.022,mirror)
        p.rounded(center+mirror@Vector((0,0,.035)),(.145,.346,.016),"glass",.007,mirror)
        q = m.parts["CabDoor"+side]
        q.rounded((s*.987,2.297,-2.364),(.026,.448,.029),"hull",.006)
        q.rounded((s*.953,2.034,-2.152),(.047,.036,.878),"hull",.009)
        q.rounded((s*.954,1.916,-2.151),(.014,.019,.891),"panel",.004)
        q.rounded((s*.956,1.914,-1.814),(.029,.079,.081),"armor",.012)
        q.tube([(s*.955,1.916,-1.824),(s*1.014,1.914,-1.824),
                (s*1.018,1.914,-1.984),(s*.95,1.914,-1.984)],.012,"alloy",8)
        q.pipe((s*.949,1.626,-2.397),(s*.968,1.626,-2.397),.05,"hub",cap="amber",n=16)
        for y in (1.511,1.971):
            p.rounded((s*.95,y,-2.691),(.051,.107,.083),"armor",.009)
            q.rounded((s*.954,y,-2.614),(.045,.09,.127),"hull",.007)
            p.pipe((s*.978,y-.071,-2.668),(s*.978,y+.071,-2.668),.015,"hub",n=12)
            q.pipe((s*.978,y-.04,-2.668),(s*.978,y+.04,-2.668),.022,"armor",n=12)
            q.stud((s*.971,y,-2.582),(s,0,0),.013,"alloy")


def bonnet(m):
    p = m.body
    # Narrow, tapering engine cover. Lamps live on the wings, air cleaner
    # on the passenger side and a full-width bumper ahead of the radiator.
    p.hull([(.938,.857,1.938,.087,0,-3.626),(1.477,.896,1.955,.065,0,-3.628),
            (1.699,1.083,1.906,.081,0,-3.635)],"armor")
    def section(z,w,y):
        return [(x,h,z) for x,h in ((-w,1.527),(-w,y-.086),(-w*.89,y-.028),
               (-w*.53,y-.005),(0,y),(w*.53,y-.005),(w*.89,y-.028),(w,y-.086),(w,1.527))]
    p.sweep([section(-4.54,.466,1.931),section(-4.436,.51,1.987),
             section(-3.791,.574,2.054),section(-2.882,.682,2.076)],"hull")
    p.rounded((0,1.52,-4.525),(1.012,.824,.203),"hull",.061)
    p.rounded((0,1.503,-4.621),(.908,.704,.048),"night",.019)
    for i in range(-3,4):
        side_plate(p,i*.116,.032,[(1.145,-4.627),(1.143,-4.664),(1.704,-4.695),
                   (1.787,-4.681),(1.876,-4.611),(1.851,-4.594),(1.713,-4.635)],"hull")
    p.rounded((0,.96,FRONT+.089),(2.444,.209,.178),"armor",.016)
    for s in SIDES:
        side_plate(p,s*.896,.675,[(1.595,-4.324),(1.617,-3.101),(1.516,-2.921),
                 (.795,-2.51),(.833,-2.435),(1.591,-2.848),(1.697,-3.053),(1.673,-4.324)],"hull")
        p.rounded((s*.913,1.382,-4.166),(.475,.453,.222),"armor",.049)
        p.pipe((s*.881,1.349,-4.235),(s*.881,1.349,-4.317),.123,"hub",cap="silver",n=20)
    p.lathe((.865,1.889,-3.036),(.865,1.889,-3.816),
            [(0,.188),(.042,.193),(.943,.193),(1,.163)],"hub",22)
    p.pipe((.865,1.946,-3.349),(.865,2.259,-3.349),.093,"ink",n=16)
    p.pipe((.865,2.211,-3.349),(.865,2.288,-3.349),.159,"hub",n=20)


def nose_fittings(p):
    # The split bonnet narrows around eight open radiator slots. The front
    # intake and two retaining bands belong to the right air cleaner.
    p.tube([(0,1.935,-4.541),(0,1.991,-4.436),(0,2.058,-3.791),
            (0,2.079,-2.914)],.009,"panel")
    p.rounded((0,1.827,-4.638),(.939,.068,.075),"hull",.013,rotation(x=29))
    p.rounded((0,1.16,-4.661),(.983,.062,.071),"armor",.012)
    p.rounded((0,1.429,-4.664),(.869,.038,.032),"hub",.008)
    p.rounded((0,1.11,-4.634),(.829,.063,.028),"ink",.009)
    for i in range(18):
        p.block(((i-8.5)*.048,1.481,-4.647),(.006,.628,.009),"hub")
    for s in SIDES:
        p.rounded((s*.473,1.514,-4.64),(.062,.635,.057),"hull",.016)
        p.rounded((s*.631,1.077,-4.422),(.437,.035,.46),"armor",.008)
        p.rounded((s*.866,1.177,-4.338),(.427,.147,.063),"armor",.011)
        p.pipe((s*.881,1.349,-4.306),(s*.881,1.349,-4.33),.101,"silver",cap="alloy",n=24)
        p.ring((s*.881,1.349,-4.321),.107,.011,"hub",rotation(x=90),24)
        p.bulb((s*.881,1.349,-4.335),(.078,.079,.022),"silver",16,6)
        p.bulb((s*.881,1.349,-4.35),(.035,.035,.016),"lamp",10,5)
        p.pipe((s*1.056,1.481,-4.219),(s*1.056,1.481,-4.285),.066,"ink",n=14)
        p.bulb((s*1.056,1.481,-4.285),(.052,.052,.03),"amber",12)
        p.pipe((s*1.016,1.648,-3.902),(s*1.016,1.712,-3.902),.047,"hub",cap="amber",n=12)
        p.pipe((s*.484,.964,-4.719),(s*.484,.971,-4.554),.064,"hub",n=14)
        p.tube([(s*.444,.99,-4.651),(s*.444,1.084,-4.686),
                (s*.437,1.111,-4.721),(s*.418,1.089,-4.745),
                (s*.411,1.055,-4.742)],.021,"hub",9)
        p.tube([(s*1.225,1.66,-4.312),(s*1.225,1.679,-3.083),
                (s*1.222,1.579,-2.863),(s*1.221,.813,-2.461)],.019,"panel",8)
        for z in (-4.364,-3.073):
            x = .513 if z<-4 else .662
            p.rounded((s*x,1.836,z),(.029,.098,.043),"hub",.005)
            p.pipe((s*(x+.007),1.721,z),(s*(x+.019),1.913,z),.011,"alloy",n=8)
            p.stud((s*(x+.007),1.871,z),(s,0,0),.014,"steel")
        # Cowl joints, seven stamped cooling slots and wing fasteners.
        p.tube([(s*.518,1.841,-4.391),(s*.577,1.869,-3.791),
                (s*.679,1.871,-2.917)],.008,"armor")
        for j in range(7):
            x,z = .564+j*.013,-3.926+j*.119
            p.rounded((s*x,1.773,z),(.017,.124,.074),"ink",.006,rotation(y=s*6))
            p.rounded((s*(x+.012),1.773,z+.026),(.018,.137,.039),"hull",.008,rotation(y=s*18))
        studs(p,(s*1.155,1.67,-4.262),(s*1.155,1.694,-3.067),8,.011,"alloy",(0,1,0))
        p.rounded((s*.449,.924,-4.653),(.153,.202,.144),"hub",.013)
        p.rounded((s*.773,1.026,-4.508),(.596,.056,.225),"grip",.009)
        for j in range(9):
            p.block((s*(.538+j*.059),1.055,-4.531),(.017,.016,.122),"armor")
    for z in (-3.173,-3.644):
        p.rounded((.865,1.712,z),(.311,.068,.081),"armor",.008)
        p.ring((.865,1.889,z),.195,.013,"steel",rotation(x=90),24)
        p.stud((1.06,1.87,z),(1,0,0),.017,"alloy")
    p.tube([(.865,1.888,-3.776),(.865,1.888,-3.908),(.822,1.88,-3.972),
            (.671,1.826,-4.058),(.498,1.801,-4.1)],.082,"hub",12)
    p.pipe((.865,1.888,-3.796),(.865,1.888,-3.835),.12,"alloy",n=18)
    p.lathe((.865,2.263,-3.349),(.865,2.304,-3.349),
            [(0,.164),(.49,.17),(1,.112)],"armor",20)


def bed(m):
    p = m.body
    span = TAIL-HEAD
    z = (TAIL+HEAD)/2
    p.rounded((0,FLOOR-.041,z-.013),(2.449,.066,span-.026),"armor",.012)
    for s in SIDES:
        p.rounded((s*.453,1.271,z),(.146,.326,span-.071),"hub",.021)
        for i in range(3):
            p.rounded((s*1.201,FLOOR+.309,HEAD+(i+.5)*5.685/3),(.056,.6,1.884),"hull",.013)
        for i in range(6):
            m.joint("SeatPassenger"+str(i*2+int(s>0)),(s*.925,FLOOR+.446,HEAD+.78+i*.793))
    p.rounded((0,FLOOR+.439,HEAD-.037),(2.459,.915,.074),"hull",.013)
    m.hit("Cargo",(0,FLOOR+.572,LOAD[2]),(1.955,1.144,4.824))


def boards(m,p):
    # The latches stay below the travel of the moving sheet.
    span = TAIL-HEAD-.083
    middle = HEAD+span/2
    for i in range(12):
        x = (i-5.5)*.195
        p.rounded((x,FLOOR-.013,middle),(.193,.026,span),"plank" if i%4 else "board",.004)
        for z in (HEAD+.12,middle,TAIL-.19):
            p.pipe((x,FLOOR-.012,z),(x,FLOOR+.001,z),.012,"alloy",n=6)
    for i in range(8):
        z = HEAD+.137+i*.766
        # Crossmembers stop at the chassis in the tandem wheel wells.
        wide = min(abs(z-a) for a in AXLES)>.56
        p.rounded((0,1.379,z),(2.369 if wide else 1.273,.119,.09),"armor",.012)
    for s in SIDES:
        p.rounded((s*1.199,1.474,middle),(.096,.09,span+.029),"panel",.009)
        p.rounded((s*1.182,1.788,HEAD+.009),(.125,.627,.084),"armor",.011)
        p.rounded((s*1.153,1.639,middle),(.044,.13,span-.11),"armor",.007)
        seat = m.joint("BenchL" if s<0 else "BenchR",(s*1.145,1.922,middle))
        for j in range(2):
            seat.rounded((s*(1.037-.158*j),1.922,middle),(.147,.046,span-.368),"plank",.009)
        for j in range(6):
            z=HEAD+.78+j*.793
            p.pipe((s*1.145,1.922,z-.08),(s*1.145,1.922,z+.08),.026,"hub")
            seat.bar((s*.821,1.903,z),(s*1.145,1.903,z),.026,.024,"hub")
            seat.stud((s*.879,1.944,z),r=.009,tile="steel")
        for i in range(3):
            z = HEAD+(i+.5)*1.895
            p.rounded((s*1.213,2.094,z),(.073,.046,1.884),"armor",.005)
            for j in range(4):
                p.rounded((s*1.23,1.611+j*.13,z),(.026,.041,1.857),"panel",.005)
            for offset in (-.89,-.338,.338,.89):
                u = z+offset
                p.rounded((s*1.231,1.796,u),(.038,.582,.064),"hull",.006)
                for h in (1.583,1.906):
                    p.stud((s*1.246,h,u),(s,0,0),.012,"alloy")
                p.rounded((s*1.147,1.736,u),(.061,.383,.046),"hub",.009)
                p.pipe((s*1.231,1.501,u-.067),(s*1.231,1.501,u+.067),.024,"alloy",n=12)
            for d in SIDES:
                u = z+d*.819
                p.rounded((s*1.227,1.842,u),(.035,.073,.147),"hub",.007)
                p.stud((s*1.24,1.844,u),(s,0,0),.015,"steel")
            p.pipe((s*1.219,1.459,z),(s*1.251,1.459,z),.048,"hub",cap="amber",n=14)
        for d in (.25,.76):
            p.rounded((s*d,1.896,HEAD-.087),(.074,.959,.059),"armor",.007)
        for z in (.536,3.411):
            p.rounded((s*1.003,.911,z),(.468,1.025,.038),"rubber",.011)
            p.rounded((s*1.007,1.398,z),(.481,.099,.089),"hub",.009)
            studs(p,(s*.794,1.389,z+.042),(s*1.209,1.389,z+.042),5,.014,"alloy")
        # Tail lamp pods sit on the steel cross rail, below the gate arc.
        p.rounded((s*.995,.973,4.418),(.446,.24,.176),"hub",.024)
        p.rounded((s*.995,.971,4.501),(.416,.196,.061),"ink",.017)
        for i,tile in enumerate(("lamp","red","amber")):
            x = s*(.866+.129*i)
            p.rounded((x,.971,4.532),(.118,.148,.026),tile,.009)
            for j in range(5):
                p.block((x,.925+.023*j,4.546),(.098,.005,.004),tile)
        p.bar((s*.93,1.464,4.482),(s*.93,.951,4.405),.067,.072,"hub")
        p.rounded((s*.842,.726,4.386),(.697,.061,.145),"armor",.013)
        p.bar((s*.421,1.283,4.059),(s*.687,.737,4.375),.061,.083,"alloy")
        p.tube([(s*.399,1.146,4.198),(s*.477,.873,4.255),(s*.644,.929,4.356),
                (s*.894,1.024,4.437)],.017,"ink",7)
        p.rounded((s*.526,1.218,4.597),(.181,.435,.108),"armor",.013)
        p.stud((s*.53,1.144,4.648),(0,0,1),.025,"hub")
    p.rounded((0,.977,4.301),(2.373,.14,.126),"armor",.015)
    p.rounded((0,.934,4.281),(.788,.397,.198),"hub",.021)
    p.pipe((0,.881,4.301),(0,.881,4.533),.091,"alloy",n=14)
    p.ring((0,.871,4.55),.082,.025,"hub",rotation(z=90),18)
    for y in (.815,1.04):
        studs(p,(-.369,y,4.377),(.369,y,4.377),7,.017,"steel")


def tailgate(m,p):
    # FreightLift also uses this panel for its receiving table. Preserve the
    # .31 centre offset and .103 thickness right out to the ends of the ribs.
    gate = m.joint("Gate",(0,FLOOR,TAIL))
    gate.rounded((0,FLOOR+.31,TAIL-.016),(2.453,.602,.071),"hull",.012)
    for j in range(4):
        gate.rounded((0,FLOOR+.094+j*.134,TAIL+.023),(2.387,.046,.026),"panel",.005)
    for i in range(4):
        x = (i-1.5)*.773
        gate.rounded((x,FLOOR+.308,TAIL+.033),(.096,.595,.037),"hull",.007)
        for y in (.083,.537):
            gate.stud((x,FLOOR+y,TAIL+.039),(0,0,1),.013,"armor")
    for s in SIDES:
        for x in (.431,.995):
            p.pipe((s*x-.103,FLOOR,TAIL),(s*x+.103,FLOOR,TAIL),.026,"hub",n=14)
            p.rounded((s*x,1.468,TAIL-.03),(.142,.074,.089),"armor",.008)
        gate.handle((s*.657,FLOOR+.207,TAIL+.017),.222,.025,.009,"alloy",rotation(x=90))
    gate.rounded((0,FLOOR+.584,TAIL+.023),(2.42,.053,.034),"armor",.007)


def supplies(m):
    # FieldLogistics rotates two scaled copies into pallet skids.
    freight = m.joint("Freight",LOAD)
    middle = LOAD[2]
    for x in (-.84,0,.84):
        freight.rounded((x,FLOOR+.065,middle),(.256,.13,4.824),"plank",.011)
    for i in range(17):
        freight.rounded((0,FLOOR+.149,middle+(i-8)*.284),(1.948,.054,.274),"board",.009)
    for i in range(4):
        z = middle+(i-1.5)*1.185
        for s in SIDES:
            # One of the two columns stands between the knees of seated men.
            x = s*.482
            for j in range(2):
                y = FLOOR+.406+j*.459
                freight.rounded((x,y,z),(.944,.467,1.177),"web" if (i+j)%3 else "olive",.021)
                freight.rounded((x,y+.18,z),(.955,.066,1.183),"armor",.009)
                for d in SIDES:
                    freight.rounded((x+d*.297,y+.113,z+.587),(.066,.117,.031),"hub",.009)
            freight.rounded((x,FLOOR+1.103,z),(.946,.062,1.178),"web",.014)
        for d in SIDES:
            u=z+d*.392
            freight.rounded((0,FLOOR+1.137,u),(1.948,.014,.043),"hub",.004)
            for s in SIDES:
                freight.rounded((s*.968,FLOOR+.64,u),(.019,1.004,.043),"hub",.004)


def cover(m):
    # The rear bow rolls independently while FleetView gathers the sheet
    # to 6.5 percent of its length against the forward headboard.
    start,end = HEAD+.04,TAIL-.079
    p = m.joint("Canopy",(0,FLOOR+.46,start))
    bays = 5
    def section(t):
        # Tight over each bow, loose at half-span. Creases run diagonally
        # from the lashings and fade before reaching the crown.
        fall = sin(pi*bays*t)**2
        def flank(s):
            row = []
            for j in range(9):
                v = j/8
                angle = 2*pi*bays*(t+.056*s*v+.023*sin(9*t+2*s)*v)
                fold = .014*sin(angle)+.005*cos(2*angle)
                x = 1.259-.027*v-.012*fall+sin(pi*v)*fold
                y = FLOOR+.46+.626*v-fall*(.009+.017*v)
                row.append((s*x,y))
            row.extend(((s*(1.223+.012*fall),2.63-.026*fall),
                        (s*(1.098+.013*fall),2.798-.023*fall),
                        (s*.964,2.922-.029*fall),(s*.803,2.945-.036*fall),
                        (s*.447,2.958-.041*fall)))
            return row
        outer = flank(-1)+[(0,PEAK-.045*fall)]+flank(1)[::-1]
        inner = [(x*.991,y-.012) for x,y in outer[::-1]]
        return [(x,y,start+t*(end-start)) for x,y in outer+inner]
    p.sweep([section(i/(bays*16)) for i in range(bays*16+1)],"canvas")
    p.smooth.extend(range(1,len(p.faces)-1))
    for s in SIDES:
        p.tube([(s*1.258,FLOOR+.468-.009*sin(pi*bays*t/40)**2,
                 start+t*(end-start)/40) for t in range(41)],.012,"hem",7)
        for i in range(bays*3+1):
            z = start+.057+i*(end-start-.114)/(bays*3)
            p.ring((s*1.264,2.013,z),.024,.006,"alloy",rotation(z=90),12)
            if i==bays*3:
                continue
            half = (end-start-.114)/(bays*6)
            p.tube([(s*1.264,2.015,z),(s*1.281,1.986,z+.011),
                    (s*1.272,1.754,z+half),(s*1.284,1.989,z+2*half-.007),
                    (s*1.264,2.015,z+2*half)],.009,"rope",7)
        for i in range(1,bays):
            z = start+(end-start)*i/bays
            p.tube([(s*1.251,1.967,z),(s*1.25,2.31,z),
                    (s*1.231,2.593,z),(s*.956,2.92,z),
                    (s*.803,2.946,z),(0,2.963,z)],.01,"hem",7)
    front = [(-1.221,2.081),(-1.221,2.576),(-.95,2.901),(-.814,2.924),
             (0,2.952),(.814,2.924),(.95,2.901),(1.221,2.576),(1.221,2.081)]
    p.sweep([[(x,y,z) for x,y in front] for z in (start,start+.026)],"hem")
    bow = m.joint("Bow_Detail",(0,2.894,end))
    bow.lathe((-.94,2.894,end),(.94,2.894,end),
              [(0,.052),(.017,.063),(.12,.066),(.313,.061),(.492,.07),(.71,.065),
               (.88,.067),(.986,.062),(1,.048)],"hem",20,top="canvas")
    for x in (-.815,-.443,.442,.817):
        bow.pipe((x-.026,2.894,end),(x+.026,2.894,end),.069,"rope",n=16)


def ural4320():
    m = Assembly("RivalHauler",dict(hull="4c523b",armor="41472f",panel="535840",
                grip="393d2e",hub="262723",weld="414833",canvas="595849",hem="4b4b40",
                rope="373629",web="6b684c",plank="736649",board="645a44"),
                screen=(.9,2.037,2.56))
    running_gear(m)
    cabin(m)
    bonnet(m)
    bed(m)
    cover(m)
    detail = m.joint("Detail")
    equipment(detail)
    cab_fittings(m,detail)
    nose_fittings(detail)
    boards(m,detail)
    tailgate(m,detail)
    supplies(m)
    m.hit("Hull",(0,1.924,-2.154),(1.917,1.628,1.271))
    m.hit("Engine",(0,1.476,-3.739),(1.132,1.115,1.775))
    m.joint("TailLight",(.995,.971,4.546))
    m.joint("LoadingLight",(1.124,.971,4.546))
    breach(m,(.023,2.037,-3.534),.349)
    debris(m,1.181,4.19)
    return m


def master():
    wear = [((0,-TAIL,FLOOR+.564),(1.17,6.66,8.12))]
    for s in SIDES:
        wear.extend((((s*1.02,2.108,.932),(5.21,2.1,3.1)),
                     ((s*.984,1.889,1.914),(8.9,5.8,8.1)),
                     ((s*1.21,-3.744,FLOOR+.432),(6.1,2.8,3.61))))
    ural4320().build(dust=.28,service=.8,wear=wear,fuel=[(-.903,.44,1.136)],
                     exhaust=((1.121,.811,.415),(4.7,3.91,4.12)))
