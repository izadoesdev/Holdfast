"""Rebel MT-LB with a salvaged open ZU-23-2 on the troop compartment.

Vehicle dimensions, wheelbase and track centres
https://military.wikireading.ru/62353
https://alttrac.ru/catalog/mtlb/mtlb
350 mm shoes, 108 links per side. The 111 mm pitch is the related 2S1's.
https://skarn.ru/semejstvo-mt-lb/
https://ru.wikipedia.org/wiki/2%D0%A11
15 teeth: assumption, no open source found.
Four projections, compartment layout and six-wheel base
https://warhistory.org/media/2024/12/mt-lb_multipurpose_tracked_armoured_vehicle_russia_russian_army_defense_industry_line_drawing_blueprint_001.jpg
Front windows, road wheels, open rear doors and deck conversion (photos 7,3,2,5)
https://weaponsystems.net/system/683-MT-LB
https://www.williammaloney.com/Aviation/VermontMilitaryMuseum/RussianMTLBMultipurposeTrackedVehicle/pages/05RussianMTLBDriversPosition.htm
https://www.williammaloney.com/Aviation/VermontMilitaryMuseum/RussianMTLBMultipurposeTrackedVehicle/pages/08RussianMTLBRear.htm
https://www.williammaloney.com/Aviation/VermontMilitaryMuseum/RussianMTLBMultipurposeTrackedVehicle/pages/11MTLBMultiPurposeTrackedVehicle.htm
Reference conversion, forward PKT retained and rounded ZU ammunition carriers
https://militarnyi.com/en/articles/mt-lb-combat-chariot-of-the-russo-ukrainian-war/
https://s.militarnyi.com/qb1XFinJoOwOJdRQ/i/676x/p/9/dc/7719756f053679c4e962a2e9f7800dc9.jpg
2A14 length, paired cradle, seats, sight and carriage height
https://weaponsystems.net/system/1580-23mm%202A14
https://weaponsystems.net/system/116-ZU-23-2
https://www.generalequipment.info/General%20information%20ZU-23-2.pdf
"""
from math import cos, sin, pi

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from mesh import octagon


# The wheelbase datum sits slightly aft of the hull mid-point. Conversion
# pedestal height and setback are estimates from the front and side photos.
BOW,STERN = -3.353,3.097
DECK = 1.564
PKT = (.592,DECK,-1.401)
PINTLE = (.592,1.753,-1.657)
PKT_TIP = (.592,1.753,-2.116)
RING = (0,1.716,1.936)
GUN = (0,2.336,1.829)
TIP = (-.115,GUN[1],GUN[2]-2.01)


def shoe(p,sign,width,pitch):
    """Open hinge track. A single narrow wheel runs between paired horns."""
    x = p.pivot.x
    p.block((x,.065,0),(width-.012,.067,pitch*.755),"alloy",.008)
    for s in SIDES:
        u = x+s*.105
        p.hull([(.096,.055,.07,.008,u,0),(.173,.025,.038,.006,u+s*.008,0)],"steel")
        p.bar((x+s*.009,.025,-pitch*.287),(x+s*.152,.025,pitch*.202),.04,.034,"steel")
        p.pipe((x+s*.081,.064,pitch*.446),(x+s*width*.5,.064,pitch*.446),
               .024,"steel",cap="rust",n=8)
    p.pipe((x-.082,.064,-pitch*.446),(x+.082,.064,-pitch*.446),.023,"alloy",n=8)


def idler(p,s):
    """Eight cast openings below the rear water deflector."""
    x,y,z = p.pivot
    p.pipe((x-s*.077,y,z),(x+s*.067,y,z),.106,"hub",n=32)
    for i in range(8):
        # Connect a circular opening to the two curved edges of each sector.
        start = len(p.verts)
        for dx in (-.049,.057):
            for inner in (False,True):
                for a,b in circle(12,-.75*pi):
                    scale = .626 if inner else 1/max(abs(a),abs(b))
                    angle = (2*i+scale*a)*pi/8
                    r = .157+.06*scale*b
                    p.verts.append((x+s*dx,y+r*cos(angle),z-s*r*sin(angle)))
        for j in range(12):
            a,b = start+j,start+(j+1)%12
            p.face((a,b,b+12,a+12),"hub")
            p.face((a+36,b+36,b+24,a+24),"hub")
            p.face((a+12,b+12,b+36,a+36),"armor")
    # A closed annulus, so the holes stay open through both sides of the idler.
    start = len(p.verts)
    for dx,r in ((-.061,.255),(.061,.255),(.071,.244),(.071,.211),(-.071,.211),(-.071,.244)):
        p.verts.extend((x+s*dx,y+r*a,z-s*r*b) for a,b in circle(40))
    for i in range(6):
        a,b = start+40*i,start+40*((i+1)%6)
        for j in range(40):
            k = (j+1)%40
            p.smooth.append(len(p.faces))
            p.face((a+j,b+j,b+k,a+k),"hub")


def wheel(p,s,r,w,teeth=0,*,steel=False):
    """Dished aluminium road wheel, cast idler and two toothed drive rims."""
    x,y,z = p.pivot
    def axle(offset):
        return (x+s*offset,y,z)
    if teeth:
        p.pipe(axle(-.121),axle(.121),.13,"armor",n=32)
        for half in SIDES:
            d = half*.139
            p.lathe(axle(d-half*.021),axle(d+half*.021),[(0,.224),(.175,.238),(.9,.238),
                    (1,.23),(1,.198),(.842,.188),(.842,.106)],"hub",2*teeth)
            for a,b in circle(teeth):
                p.bar((x+s*d,y+a*r*.871,z+b*r*.871),(x+s*d,y+a*r*1.068,z+b*r*1.068),
                      .043,.04,"steel",.009)
        for a,b in circle(10):
            u,v = y+a*.162,z+b*.162
            p.pipe((x+s*.144,u,v),(x+s*.168,u,v),.028,"armor",tip=.024,cap="coal")
        d = .111
    elif "_Roll" in p.name:
        p.lathe(axle(-.07),axle(.07),[(0,r-.014),(.074,r),(.931,r),(1,r-.014),
                (1,r-.045),(.918,r-.049)],"rubber",44)
        rim = r-.038
        p.lathe(axle(-.071),axle(.074),[(0,rim-.019),(.09,rim),(.92,rim),(1,rim-.01),
                (1,rim-.024),(.948,rim-.03),(.761,rim-.043),(.705,.145),
                (.748,.118),(.931,.091),(1,.084)],"hub",44)
        p.ring(axle(.064),rim-.03,.008,"weld",rotation(z=90),40)
        d = .064
    else:
        idler(p,s)
        d = .064
    p.lathe(axle(d-.013),axle(d+.063),[(0,.091),(.361,.09),(.411,.061),
            (.863,.049),(1,.033)],"hub",24)
    for a,b in circle(6):
        p.stud((x+s*(d+.012),y+.074*a,z+.074*b),(s,0,0),.012,"steel")


def hull(m):
    p = m.body
    # Slab transmission nose breaks twice up to the two driver windows.
    p.hull([(.415,1.912,3.081,.031,0,-1.231),(.556,2.02,3.25,.05,0,-1.31),
            (1.012,2.02,3.541,.037,0,-1.451)],"armor")
    stations = [(BOW,1.1,1.118,.864,.862),(-3.215,.955,1.14,.988,.915),
                (-2.412,.947,1.269,1.009,1.008),(-1.796,.979,DECK,1.221,.971),
                (-1.213,.998,DECK,1.41,1.168),(.346,1.004,DECK,1.41,1.168)]
    p.sweep([[(-a,lo,z),(-b,hi,z),(b,hi,z),(a,lo,z)] for z,lo,hi,a,b in stations],"hull")
    # Hollow troop bay, including the sponsons over the top run of the tracks.
    p.block((0,.456,1.597),(2.018,.082,2.824),"armor",.037,top="coal")
    p.block((0,1.532,1.651),(2.338,.064,2.698),"hull",.024)
    for s in SIDES:
        p.block((s*.975,.744,1.638),(.09,.595,2.73),"armor",.02)
        p.hull([(1.003,.508,2.721,.012,s*1.155,1.635),
                (1.56,.282,2.721,.012,s*1.029,1.635)],"hull")
        # Thin front wings flare over the sprockets. The return run stays exposed.
        p.hull([(.979,.409,1.705,.034,s*1.206,-2.042),
                (1.018,.409,1.662,.034,s*1.206,-2.043)],"hull")
        p.block((s*1.203,.947,-2.951),(.413,.037,.198),"armor",.008,rotation(x=-27))
        p.block((s*1.207,.871,2.988),(.398,.287,.045),"rubber",.012,rotation(x=-12))
    m.hit("Hull",(0,.988,-.069),(2.056,1.142,6.124))
    m.hit("Engine",(-.337,.967,-.393),(1.513,1.134,1.269))
    m.tracks(gauge=1.25,stations=(-1.85,-1.11,-.37,.37,1.11,1.85),roller=.335,
             pitch=.111,teeth=15,links=108,lift=.226,stroke=.063,width=.35,
             rear_drive=False,steel=True,wheel_builder=wheel,pad_builder=shoe)


def doors(m):
    p = m.parts["Detail"]
    p.block((0,.631,2.962),(1.946,.349,.089),"hull",.037)
    p.block((0,1.14,2.967),(.083,.78,.073),"armor")
    for s in SIDES:
        x = s*.464
        door = m.joint("DoorL" if s<0 else "DoorR",(s*.902,1.148,3.051))
        paint = "hull" if s<0 else "repaint"
        # A continuous jamb and inner rubber seal, with a clear opening into the bay.
        for w,h,z,r,tile in ((.882,.77,2.988,.024,"hull"),(.841,.729,3.003,.009,"rubber")):
            path = [(x+u,1.15+v,z) for u,v in octagon(w,h,.061)]
            p.tube(path+path[:1],r,tile,8)
        door.rounded((x,1.15,3.04),(.836,.741,.056),paint,.018,cut=.076)
        door.rounded((x,1.15,3.016),(.748,.66,.032),"armor",.011,cut=.067)
        door.pipe((x,1.266,3.06),(x,1.266,3.077),.109,"trim",cap="coal",n=28)
        door.pipe((x,1.266,3.073),(x,1.266,3.089),.095,"panel",n=20)
        door.bar((x,1.266,3.079),(x-s*.147,1.26,3.079),.03,.026,"hull",.007)
        door.stud((x-s*.141,1.26,3.088),(0,0,1),.01)
        door.block((x+s*.201,1.386,3.065),(.163,.066,.015),"trim",.007)
        door.block((x+s*.201,1.386,3.074),(.146,.051,.008),"glass",.004)
        door.pipe((x-s*.275,.918,3.03),(x-s*.275,.918,3.09),.026,"steel")
        door.bar((x-s*.275,.918,3.086),(x-s*.127,.94,3.086),.023,.022,"armor",.006)
        door.handle((x-s*.282,1.157,3.008),.186,.064,.012,"steel",rotation(x=-90,z=90))
        for y in (.917,1.376):
            p.rounded((s*.945,y,2.99),(.119,.142,.08),"hull",.014)
            p.pipe((s*.902,y-.067,3.051),(s*.902,y+.067,3.051),.022,"armor",cap="steel")
            door.bar((s*.902,y,3.052),(s*.779,y,3.052),.051,.053,"armor",.006)
            door.stud((s*.81,y,3.072),(0,0,1),.015)
        # Padded benches are visible when the two leaves swing away.
        for z in (.942,1.581,2.22):
            p.rounded((s*.713,.756,z),(.443,.104,.558),"canvas",.042)
            p.block((s*.713,.593,z),(.326,.231,.06),"steel")
        p.rounded((s*.912,1.072,1.585),(.109,.337,1.913),"canvas",.043)
        p.pipe((s*.817,1.345,.508),(s*.817,1.345,2.812),.022,"steel")
        for z in (.561,1.667,2.752):
            p.pipe((s*.817,1.345,z),(s*.967,1.345,z),.022,"steel")
        # Stamped X on each mudguard, above its flexible rubber extension.
        p.rounded((s*1.203,.932,3.017),(.391,.257,.038),"panel",.009,rotation(x=-12))
        for dx in SIDES:
            p.bar((s*1.203+dx*.155,1.021,3.016),(s*1.203-dx*.155,.835,3.055),
                  .023,.024,"panel",.006)
        p.pipe((s*1.022,1.054,3.007),(s*1.391,1.054,3.007),.015,"steel")
        p.ring((s*.523,.685,3.029),.043,.014,"steel",rotation(z=90),14)
        p.pipe((s*1.049,1.584,2.85),(s*1.049,1.584,2.993),.061,"armor",cap="red",n=18)
        p.ring((s*1.049,1.584,2.991),.054,.01,"alloy",rotation(x=90),20)
    m.joint("TailLight",(1.049,1.584,2.993))
    p.pipe((0,.658,2.971),(0,.658,STERN),.057,"steel",cap="alloy",n=16)
    for i,z in enumerate((.942,1.581,2.22)):
        for j,s in enumerate(SIDES):
            m.joint("SeatPassenger"+str(2*i+j),(s*.713,.808,z))


def sponsons(m):
    p = m.parts["Detail"]
    for s in SIDES:
        # Welded angle along the slope and the small triangular stays beneath it.
        p.block((s*1.379,1.019,.887),(.07,.036,4.23),"armor",.008)
        p.pipe((s*1.169,1.554,-1.214),(s*1.169,1.554,2.989),.012,"weld")
        for i in range(12):
            z = -1.18+.376*i
            p.bar((s*1.406,1.027,z),(s*1.34,1.161,z),.028,.018,"hull",.004)
            p.bar((s*1.398,1.026,z),(s*1.357,1.136,z-.057),.021,.013,"weld")
            p.stud((s*1.35,1.141,z),(s*.91,.41,0),.011)
        for z in (-.542,.276,1.699,2.482):
            p.handle((s*1.011,1.56,z),.142,.042,.011,"steel",rotation(y=90))
        # Sloped side firing port and protected viewing slit.
        rot = rotation(z=s*23.4)
        q = Vector((s*1.253,1.36,.548))
        p.pipe(q-rot @ Vector((s*.021,0,0)),q+rot @ Vector((s*.013,0,0)),
               .107,"armor",cap="panel",n=20)
        p.stud((s*1.256,1.336,.448),(s*.91,.41,0),.022,"alloy")
        p.rounded((s*1.222,1.436,.832),(.022,.082,.211),"armor",.009,rot)
        p.block((s*1.231,1.44,.832),(.008,.045,.147),"glass",.002,rot)
        for z in (-2.681,-2.083,-1.529):
            p.pipe((s*1.019,1.02,z),(s*1.394,1.02,z),.012,"weld",n=8)
            p.stud((s*1.376,1.027,z),r=.012,tile="steel")
        p.pipe((s*1.006,.907,-3.037),(s*1.408,.907,-3.037),.017,"armor",n=12)
        for z in (-2.539,2.539):
            p.pipe((s*.974,.66,z),(s*1.247,.66,z),.127,"armor",n=18)
            p.pipe((s*1.012,.66,z),(s*1.076,.66,z),.166,"alloy",n=18)


def bow(m):
    p = m.parts["Detail"]
    # Folding trim vane, tow eyes and the transmission access cover.
    tilt = rotation(x=-32)
    p.rounded((0,.842,-3.145),(1.692,.626,.032),"panel",.01,tilt,cut=.063)
    p.pipe((-.826,1.091,-3.328),(.826,1.091,-3.328),.017,"weld",n=12)
    for x in (-.651,-.313,0,.313,.651):
        p.pipe((x-.043,1.091,-3.329),(x+.043,1.091,-3.329),.022,"armor",n=12)
        p.rounded((x,1.05,-3.3),(.06,.099,.034),"armor",.008,tilt)
    rot = rotation(x=-9)
    p.rounded((0,1.201,-2.865),(1.49,.044,.742),"panel",.014,rot,cut=.145)
    p.rounded((0,1.226,-2.86),(1.354,.017,.619),"hull",.007,rot,cut=.13)
    for s in SIDES:
        p.bar((s*.863,.813,-3.03),(s*.962,.91,-3.145),.108,.084,"armor",.014)
        p.ring((s*.963,.918,-3.158),.065,.017,"steel",rotation(z=90),18)
        p.handle((s*.532,1.19,-3.137),.132,.033,.011,"armor",rot)
        for dz in (-.25,0,.25):
            p.stud((s*.641,1.219+dz*.158,-2.865+dz),r=.013,tile="steel")
        # Round headlamp and wire guard flanking each wing.
        x = s*1.182
        p.pipe((x,1.018,-2.347),(x,1.131,-2.347),.059,"armor")
        p.ring((x,1.119,-2.406),.093,.012,"steel",rotation(x=90),24)
        for z in (-2.265,-2.447):
            p.tube([(x+dx,y,z) for dx,y in ((-.146,1.012),(-.146,1.169),(-.096,1.246),
                    (.099,1.246),(.146,1.196),(.146,1.012))],.009,"alloy")
        for dx in (-.083,.083):
            p.pipe((x+dx,1.246,-2.267),(x+dx,1.246,-2.446),.009,"alloy")
            p.pipe((x+dx,1.021,-2.446),(x+dx,1.247,-2.446),.007,"steel")
        p.pipe((x+s*.14,1.083,-2.272),(x+s*.14,1.083,-2.307),.033,"armor",cap="amber")
    p.rounded((0,1.28,-2.472),(.369,.124,.211),"armor",.017,rot)
    p.block((0,1.291,-2.582),(.313,.068,.025),"trim",.009,rot,front="night")
    for i in range(11):
        p.block((-.138+i*.0276,1.289,-2.597),(.006,.069,.009),"steel",rot=rot)
    p.rounded((.004,1.344,-2.489),(.403,.024,.237),"panel",.008,rot)


def cab(m):
    p = m.parts["Detail"]
    for s in SIDES:
        x = s*.564
        rot = rotation(x=-25.6)
        centre = Vector((x,1.403,-2.152))
        p.block(centre,(.699,.039,.452),"armor",.062,rot)
        p.rounded(centre+rot @ Vector((0,.019,0)),(.63,.021,.367),"trim",.008,rot,
                  top="glass",cut=.063)
        p.pipe(centre+rot @ Vector((0,.035,-.171)),
               centre+rot @ Vector((s*.212,.035,.063)),.009,"alloy",n=8)
        p.bar(centre+rot @ Vector((s*.161,.036,.105)),
              centre+rot @ Vector((s*.268,.036,-.007)),.014,.016,"rubber")
        visor = m.joint("DriverVisor" if s<0 else "CommanderVisor",(x,1.531,-1.95))
        visor.rounded((x,1.552,-2.134),(.714,.034,.452),"panel",.011,rotation(x=5))
        for dx in (-.248,.248):
            visor.pipe((x+dx-.06,1.54,-1.95),(x+dx+.06,1.54,-1.95),.024,"steel")
            visor.handle((x+dx,1.56,-2.262),.058,.031,.007,"armor")
        p.pipe((s*1.182,1.119,-2.298),(s*1.182,1.119,-2.407),.103,"armor",cap="lamp",n=20)
        # A grab loop follows the weld behind the side viewing slot.
        p.tube([(s*1.008,1.441,-1.789),(s*1.121,1.457,-1.765),
                (s*1.229,1.462,-1.477),(s*1.109,1.46,-1.448)],.015,"hull",8)
        p.block((s*1.144,1.38,-1.523),(.045,.054,.214),"night",.007,rotation(y=s*19,z=s*22))
    # Fixed collar and scopes stay behind as the driver's circular lid lifts.
    p.pipe((-.634,1.549,-1.407),(-.634,1.595,-1.407),.304,"armor",cap="night",n=36)
    hatch = m.joint("DriverHatch",(-.634,1.616,-1.115))
    hatch.lathe((-.634,1.595,-1.398),(-.634,1.649,-1.398),
                [(0,.255),(.602,.262),(1,.227)],"hull",32)
    hatch.handle((-.628,1.644,-1.341),.168,.041,.012,"steel")
    hatch.pipe((-.757,1.616,-1.115),(-.508,1.616,-1.115),.027,"armor",cap="steel")
    for x in (-.708,-.558):
        hatch.rounded((x,1.617,-1.16),(.049,.036,.115),"armor",.008)
    for angle in (-49,0,49):
        yaw = rotation(y=angle)
        a = Vector((-.634,1.611,-1.421))+yaw @ Vector((0,0,-.309))
        p.rounded(a,(.153,.103,.096),"armor",.008,yaw)
        p.block(a+yaw @ Vector((0,.005,-.05)),(.121,.065,.016),"trim",.005,yaw,front="glass")
    turret = m.joint("RoofTurret",PKT)
    turret.lathe(PKT,(PKT[0],1.89,PKT[2]),[(0,.361),(.092,.382),(.193,.38),
                 (.228,.363),(.912,.234),(.936,.226),(.942,.208),(1,.202)],
                 "hull",36,top="panel")
    turret.ring((PKT[0],1.604,PKT[2]),.378,.013,"armor",n=32)
    turret.ring((.592,1.869,-1.401),.218,.008,"weld",n=32)
    for a,b in circle(8):
        turret.stud((.592+.22*a,1.867,-1.401+.22*b),r=.012,tile="armor")
    turret.block((.592,1.737,-1.67),(.138,.216,.074),"trim",.012,rotation(x=27))
    turret.block((.423,1.754,-1.639),(.109,.161,.064),"armor",.013,rotation(x=27,y=26),
                 front="glass")
    for angle in (-42,42,128):
        yaw = rotation(y=angle)
        a = Vector((.592,1.727,-1.401))+yaw @ Vector((0,0,-.288))
        turret.handle(a,.123,.042,.009,"weld",yaw @ rotation(x=-63))
    cradle = m.joint("RoofCradle",PINTLE)
    cradle.rounded(PINTLE,(.109,.117,.211),"armor",.019)
    cradle.pipe((.592,1.753,-1.721),(.592,1.753,-1.786),.044,"steel",cap="night",n=16)
    emitter = m.joint("RoofEmitter",PKT_TIP)
    emitter.lathe(PINTLE,PKT_TIP,[(0,.026),(.376,.021),(.39,.014),(.89,.014),
                  (.904,.023),(1,.02),(1,.013),(.96,.013)],"alloy",16,top="night")


def engine_deck(m):
    p = m.parts["Detail"]
    p.block((-.912,1.558,-.452),(.441,.055,1.282),"armor",.02,top="night")
    for i in range(27):
        p.block((-.912,1.596,-1.04+.045*i),(.416,.019,.027),"grip",.005,rotation(x=-27))
    for x in (-1.122,-.912,-.702):
        p.block((x,1.605,-.454),(.021,.017,1.247),"hull")
    p.rounded((.078,1.575,-.422),(1.033,.048,1.231),"panel",.014,cut=.095)
    p.rounded((.078,1.6,-.422),(.914,.014,1.124),"hull",.006,cut=.078)
    for i in range(7):
        z = -.87+i*.146
        p.stud((-.402,1.596,z),r=.012,tile="steel")
        p.stud((.558,1.596,z),r=.012,tile="steel")
    p.pipe((-.484,1.553,-.059),(-.484,1.642,-.059),.107,"armor",cap="steel",n=24)
    p.ring((-.484,1.64,-.059),.093,.011,"hull",n=20)
    p.handle((-.485,1.638,-.059),.106,.026,.008,"steel")
    p.rounded((-.44,1.602,-.826),(.343,.104,.258),"armor",.022)
    p.block((-.592,1.646,-.826),(.091,.081,.224),"night",.014)
    p.rounded((-.503,1.685,-.826),(.301,.023,.278),"panel",.008,rotation(z=8))
    for s in SIDES:
        lid = m.joint("DeckHatchL" if s<0 else "DeckHatchR",(s*.392,1.591,.499))
        p.rounded((s*.392,1.562,.809),(.679,.015,.643),"trim",.006,cut=.071)
        lid.rounded((s*.392,1.597,.809),(.662,.056,.627),"hull",.016,cut=.064)
        lid.handle((s*.405,1.621,1.004),.134,.034,.011,"armor")
        for dx in (-.207,.207):
            x = s*.392+dx
            lid.pipe((x-.05,1.595,.49),(x+.05,1.595,.49),.023,"armor",cap="steel")
            p.rounded((x,1.576,.45),(.072,.041,.085),"panel",.007)
        # Spare track links anchored to the deck clear of the traversing seats.
        x = s*.926
        for i in range(4):
            z = 1.801+.118*i
            p.block((x,1.59,z),(.331,.064,.102),"steel",.016)
            for dx in (-.106,.106):
                p.block((x+dx,1.644,z),(.043,.061,.061),"alloy",.008)
        p.bar((x,1.622,1.721),(x,1.622,2.218),.048,.031,"web")


def carriage(m):
    p = m.body
    p.pipe((0,1.552,RING[2]),RING,.581,"armor",tip=.536,n=36)
    ring = m.joint("Turret",RING)
    ring.lathe(RING,(0,1.828,RING[2]),[(0,.584),(.242,.596),(.5,.53),(1,.475)],"hull",40)
    detail = m.joint("Turret_Detail",RING)
    p = m.parts["Detail"]
    for y,r,tile in ((1.588,.581,"weld"),(1.696,.547,"steel")):
        p.ring((0,y,RING[2]),r,.018,tile,n=44)
    for a,b in circle(24):
        detail.stud((a*.547,1.763,RING[2]+b*.547),r=.015,tile="steel")
    # Field-fitted mounting plate, braced onto the deck beyond the original hatches.
    for s in SIDES:
        p.rounded((s*.378,1.591,RING[2]),(.146,.058,1.482),"repaint",.01)
        p.bar((s*.297,1.614,2.61),(s*.449,1.666,2.146),.084,.055,"armor",.009)
        for z in (1.259,2.598):
            p.stud((s*.378,1.611,z),r=.023,tile="steel")
    cradle = m.joint("Cradle",(TIP[0],GUN[1],GUN[2]))
    cradle.pipe((-.243,GUN[1],GUN[2]),(.243,GUN[1],GUN[2]),.094,"steel",n=22)
    cradle.rounded((0,2.264,1.647),(.403,.081,.348),"armor",.014)
    twin = m.joint("TwinEmitter",(-TIP[0],TIP[1],TIP[2]))
    left = m.joint("Emitter",TIP)
    right = m.joint("Emitter_Detail",twin.pivot)
    for s in SIDES:
        ring.hull([(1.773,.106,.826,.04,s*.275,1.926),
                   (2.332,.079,.417,.027,s*.275,1.841)],"armor")
        ring.pipe((s*.232,GUN[1],GUN[2]),(s*.337,GUN[1],GUN[2]),.211,"hull",n=28)
        autocannon(cradle,left if s<0 else right,right)
        ammunition(detail,s)
        ring.bar((s*.352,1.822,2.063),(s*.652,1.932,2.538),.106,.094,"armor")
        ring.rounded((s*.652,1.978,2.538),(.376,.084,.357),"rubber",.023,cut=.09)
        ring.bar((s*.652,1.918,2.67),(s*.652,2.284,2.743),.031,.033,"armor")
        ring.rounded((s*.652,2.264,2.731),(.353,.142,.051),"rubber",.017,rotation(x=13))
        station(detail,s)
    sight = m.joint("Sight",(-.446,2.522,2.137))
    ring.pipe((-.434,1.804,2.135),sight.pivot,.041,"hull")
    sight.rounded(sight.pivot,(.25,.165,.242),"armor",.035)
    optics(sight)
    m.hit("Turret",(0,2.16,1.947),(1.516,.862,1.308))


def autocannon(p,barrel,fittings):
    """Only the barrel and its sleeve slide. The receiver follows the trunnion."""
    x = barrel.pivot.x
    h,z = GUN[1:]
    s = 1 if x>0 else -1
    p.rounded((x,h,1.962),(.175,.19,.624),"alloy",.018)
    p.rounded((x,h+.092,1.948),(.144,.046,.563),"armor",.009)
    p.rounded((x,h+.114,1.948),(.098,.021,.473),"steel",.005)
    for dz in (-.188,.02,.197):
        p.pipe((x-.084,h+.116,1.956+dz),(x+.084,h+.116,1.956+dz),.014,"alloy")
    p.rounded((x,h,2.264),(.141,.138,.049),"steel",.016)
    p.pipe((x,h,2.27),(x,h,2.293),.04,"alloy",cap="coal",n=14)
    p.block((x+s*.084,h,2.126),(.018,.064,.208),"coal",.007)
    p.bar((x+s*.079,h+.017,2.185),(x+s*.108,h+.017,2.185),.029,.025,"steel")
    p.lathe((x,h,z),(x,h,1.399),[(0,.079),(.805,.073),(.823,.082),
            (.949,.082),(1,.067)],"alloy",24,top="night")
    p.pipe((x,h-.074,1.591),(x,h-.074,1.197),.027,"steel",cap="ink",n=16)
    barrel.lathe((x,h,z),(x,h,TIP[2]),[(0,.058),(.314,.056),(.325,.043),
                 (.497,.041),(.515,.033),(.855,.027),(.868,.035)],"alloy",24)
    for dz,r in ((.443,.063),(.554,.061),(.911,.05),(1.665,.036)):
        barrel.pipe((x,h,z-dz),(x,h,z-dz-.037),r,"steel",n=20)
    # Hollow, soot-stained flash hider. A hull-space soot wash would also
    # blacken the cab in front of this short deck-mounted gun.
    barrel.lathe((x,h,z-1.715),(x,h,TIP[2]),[(0,.034),(.068,.056),(.102,.06),
                 (.898,.057),(.98,.06),(1,.057),(1,.047),(.745,.046)],
                 "coal",28,top="night")
    # Both handles and cams recoil on the detail child. FleetView takes the
    # centre of the primary mesh bounds as the bore, so keep that mesh round.
    fittings.tube([(x,h-.021,1.101),(x+s*.047,h-.089,1.062),(x+s*.053,h-.113,1.018),
                   (x+s*.053,h-.113,.759),(x+s*.042,h-.091,.729),(x,h-.015,.706)],.012,"steel")
    fittings.pipe((x,h+.029,1.214),(x+s*.061,h+.071,1.185),.014,"steel")
    fittings.pipe((x+s*.061,h+.071,1.185),(x+s*.061,h+.071,1.315),.017,"alloy")


def ammunition(p,s):
    """Pressed rims of the two ammunition carriers and their feed guides."""
    x = s*.534
    paint = "panel" if s<0 else "salvage"
    # Form each corner over the same die, then roll the two retaining lips.
    def casing(z,width,depth,height,r,lip,tile):
        sections = []
        for dz,recess in ((-depth*.5,lip),(lip-depth*.5,0),(depth*.5-lip,0),(depth*.5,lip)):
            path = []
            for corner,(u,v) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
                for step in range(6):
                    a = (corner+step/5)*pi*.5
                    path.append((x+u*(width*.5-r)+(r-recess)*cos(a),
                                 2.266+v*(height*.5-r)+(r-recess)*sin(a),z+dz))
            sections.append(path[::-1])
        p.sweep(sections,tile)
    casing(1.611,.468,.444,.603,.137,.018,paint)
    for z in (1.397,1.819):
        casing(z,.486,.035,.616,.145,.009,"armor")
        casing(z,.439,.055,.561,.124,.006,paint)
        for dy in (-.112,0,.112):
            p.rounded((x,2.266+dy,z),(.327,.019,.067),paint,.008,cut=.019)
    for y in (2.116,2.404):
        p.pipe((x+s*.224,y,1.41),(x+s*.224,y,1.808),.018,"weld")
        p.rounded((x+s*.241,y,1.597),(.029,.053,.092),"steel",.006)
    p.handle((x,2.56,1.625),.16,.038,.009,"armor")
    p.rounded((s*.395,2.239,1.839),(.231,.24,.125),"armor",.018)
    for i in range(6):
        u = .219+.024*i
        h = 2.371+.028*sin(i*.53)
        p.pipe((s*u,h,1.976),(s*u,h,1.815),.015,"steel",tip=.012,n=10)
        p.pipe((s*u,h,1.825),(s*u,h,1.775),.012,"alloy",tip=.004,n=8)
    p.bar((s*.364,1.82,1.777),(s*.513,2.011,1.53),.046,.048,"armor",.008)


def station(p,s):
    # Handwheels, seat frame, footboard and the tubular guard around each crewman.
    x = s*.652
    p.tube([(s*.314,1.819,1.719),(s*.713,1.854,1.726),(s*.836,1.889,1.846),
            (s*.837,1.91,2.472),(s*.802,1.929,2.588),(x,1.926,2.609)],.024,"armor",8)
    p.tube([(x,2.24,2.735),(s*.813,2.24,2.737),(s*.871,2.183,2.677),
            (s*.871,2.14,2.432),(s*.827,1.905,2.372)],.017,"steel",8)
    p.rounded((s*.596,1.862,1.982),(.388,.04,.409),"grip",.011,cut=.07)
    for j in range(5):
        p.block((s*.607,1.885,1.846+.064*j),(.264,.014,.024),"armor",.005)
    p.pipe((s*.281,2.116,2.029),(s*.552,2.116,2.029),.053,"hull",cap="steel",n=16)
    p.pipe((s*.544,2.116,2.029),(s*.544,2.116,2.244),.025,"steel")
    p.ring((s*.544,2.116,2.222),.119,.012,"alloy",rotation(x=90),24)
    for a,b in circle(4):
        p.bar((s*.544,2.116,2.222),(s*.544+.119*a,2.116+.119*b,2.222),.016,.016,"steel")
    p.pipe((s*.663,2.116,2.213),(s*.663,2.116,2.314),.015,"trim")
    # Reinforced cheek and circular bearing cap around the common elevation axis.
    for z in (1.669,2.003):
        p.bar((s*.318,1.818,z),(s*.318,2.236,z),.036,.044,"hull")
    p.ring((s*.334,GUN[1],GUN[2]),.173,.013,"weld",rotation(z=90),28)
    for a,b in circle(10):
        p.stud((s*.332,GUN[1]+a*.15,GUN[2]+b*.15),(s,0,0),.014)


def optics(p):
    # Optical director on the left, above the handwheel.
    x,y,z = p.pivot
    p.lathe((x,y-.163,z),(x,y+.128,z),[(0,.05),(.166,.089),(.71,.078),
            (.839,.104),(1,.085)],"salvage",24)
    for dx in (-.062,.062):
        p.pipe((x+dx,y+.103,z-.09),(x+dx,y+.103,z+.146),.045,"armor",cap="glass",n=16)
        p.ring((x+dx,y+.103,z+.142),.042,.009,"rubber",rotation(x=90),16)
        p.pipe((x+dx,y+.103,z-.088),(x+dx,y+.103,z-.135),.048,"steel",cap="glass",n=16)
    p.pipe((x-.096,y,z),(x-.166,y,z),.052,"alloy",cap="hull",n=18)
    p.ring((x-.167,y,z),.061,.012,"steel",rotation(z=90),20)
    p.pipe((x,y+.108,z),(x,y+.197,z),.008,"alloy")
    p.ring((x,y+.214,z),.045,.006,"steel",rotation(x=90),16)


def mtlb():
    m = Assembly("FreeIFV",dict(hull="505037",armor="3e3d29",panel="605e40",hub="514f32",
                                canvas="74664e",web="48412f",grip="424027",weld="515338",
                                repaint="3e4328",salvage="6f6542"))
    hull(m)
    m.joint("Detail")
    doors(m)
    sponsons(m)
    bow(m)
    cab(m)
    engine_deck(m)
    carriage(m)
    for name,pivot in dict(Driver=(-.596,.831,-1.511),Commander=(.592,.842,-1.462),
                           Gunner=(-.652,2.021,2.538),Loader=(.652,2.021,2.538)).items():
        m.joint("Seat"+name,pivot)
    breach(m,(-.683,DECK,-.343),.398)
    debris(m,1.385,3.025)
    for tag in ("Emitter","Emitter_Detail","RoofEmitter"):
        part = m.parts[tag]
        assert abs(min(v[2] for v in part.verts)-part.pivot.z)<.0001, tag
    for axis in (0,1):
        bounds = [v[axis] for v in m.parts["Emitter"].verts]
        assert abs(.5*(min(bounds)+max(bounds))-TIP[axis])<.0001
    fixed = m.body.verts+m.parts["Detail"].verts
    assert abs(min(v[2] for v in fixed)-BOW)<.001 and abs(max(v[2] for v in fixed)-STERN)<.001
    assert abs(max(v[1] for v in m.parts["RoofTurret"].verts)-1.89)<.001
    return m


def master():
    mtlb().build(broken=.8,dust=.40,service=1.,wear=[((-.634,1.421,1.621),(2.68,2.67,7.)),
                 ((0,-1.93,1.67),(1.28,1.28,4.)),((0,-3.04,.953),(2.58,6.,2.83)),
                 ((-.438,-2.16,2.252),(3.25,2.14,3.8))],fuel=[(-.484,.059,1.64)],
                 exhaust=((-.591,.826,1.645),(2.68,2.65,3.21)))
