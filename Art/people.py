"""The five field uniforms and the instanced far-view silhouette. Local forward is -Z."""
from math import sin, cos, pi

from mesh import Model, rotation

SIDES = (-1, 1)


def trooper(role):
    pelvis = Model(role)
    m = pelvis.joint("Spine",(0,.967,0))
    heavy = role == "Guard"
    light = role == "Scout"
    medic = role == "Medic"
    tech = role == "Engineer"
    suit = "olive" if tech else "camo"
    jacket = "sand" if medic else "trim" if heavy else "field"
    lid = "ochre" if tech else "olive" if heavy else "camo"
    pelvis.cloth([(0,.82,.02,.173,.115),(0,.894,.023,.203,.142),
                  (0,.967,0,.181,.127),(0,1.04,0,.164,.123)],suit)
    pelvis.block((0,.997,0),(.401,.066,.303),"web",.089)
    pelvis.block((0,.995,-.152),(.082,.051,.014),"alloy",.005)
    for s in SIDES:
        x, k, foot = s*.101, s*.135, s*.149
        dz = 0
        side = "L" if s < 0 else "R"
        leg = pelvis.joint("Leg"+side,(x,.895,0))
        leg.cloth([(k,.429,-.045+dz,.084,.085),(k,.501,-.046+dz,.087,.102),
                   (k,.545,-.031+dz,.099,.113),(k,.581,-.024+dz,.086,.096),
                   (k,.605,-.014+dz,.105,.105),(k,.67,dz*.79,.097,.111),
                   (x,.842,.019,.114,.133),(x,.923,.018,.102,.113)],suit)
        leg.block((s*.215,.687,dz*.76),(.069,.156,.151),"olive",.023,rotation(-6))
        leg.block((s*.231,.754,dz*.74),(.051,.048,.153),"field",.017,rotation(-6))
        shin = pelvis.joint("Shin"+side,(k,.469,-.045+dz))
        shin.cloth([(foot,.151,.042+dz,.068,.077),(foot,.219,.037+dz,.081,.085),
                    (foot,.232,.03+dz,.072,.077),(foot,.274,.025+dz,.088,.099),
                    (foot,.348,.017+dz,.092,.096),(k,.454,-.021+dz,.078,.083),
                    (k,.512,-.045+dz,.074,.087)],suit)
        shin.bulb((k,.468,-.119+dz),(.083,.094,.051),jacket,10,5)
        shin.block((k,.481,-.16+dz),(.098,.047,.018),"web",.008)
        boot = pelvis.joint("Foot"+side,(foot,.115,.031))
        boot.cloth([(foot,.038,-.019+dz,.069,.146),(foot,.083,-.024+dz,.073,.145),
                    (foot,.11,.003+dz,.067,.111),(foot,.146,.031+dz,.063,.08),
                    (foot,.22,.034+dz,.074,.083)],"boot")
        boot.block((foot,.029,-.026+dz),(.146,.053,.293),"boot",.046)
        for i in range(7):
            boot.block((foot,.013,-.143+dz+i*.038),(.135,.023,.023),"tire")
        for i in range(4):
            boot.block((foot,.124+i*.02,-.088+dz+i*.012),(.09,.008,.011),"web",.004,rotation(-16))
        pelvis.block((s*.177,.947,.027),(.087,.168,.143),jacket,.018)

    m.cloth([(0,.972,0,.16,.118),(0,1.072,-.003,.18,.128),
             (0,1.204,-.014,.187,.143),(0,1.338,-.031,.225,.154),
             (0,1.426,-.035,.223,.127),(0,1.491,-.048,.117,.094)],suit,18)
    m.hull([(1.048,.377,.309,.066,0,-.01),(1.299,.432,.345,.079,0,-.027),
            (1.407,.352,.295,.074,0,-.046)],jacket)
    for y in (1.069,1.131,1.195,1.262,1.312):
        m.block((0,y,-.195),(.312,.022,.014),"web",.005)
    for i in range(4):
        x = -.121+i*.081
        m.block((x,1.147,-.211),(.078,.126,.053),"olive",.011,rotation(-3))
        m.block((x,1.187,-.242),(.07,.039,.012),"web")
        m.block((x,1.176,-.249),(.022,.024,.006),"alloy")
    m.block((.061,1.352,-.202),(.116,.057,.015),"aid" if medic else "band",.006)
    # Sewn shoulder straps, wrinkled sleeves, cuffs and gripping hands.
    for s in SIDES:
        m.bar((s*.112,1.31,-.197),(s*.127,1.482,-.125),.059,.042,"web")
        m.bar((s*.127,1.479,-.145),(s*.129,1.456,.119),.069,.044,jacket)
        m.block((s*.124,1.415,-.166),(.071,.036,.049),"alloy",.006)
        side = "L" if s < 0 else "R"
        shoulder = pelvis.joint("Arm"+side,(s*.221,1.401,-.023))
        shoulder.cloth([(s*.285,1.068,.008,.057,.064),(s*.287,1.114,.014,.077,.084),
                        (s*.28,1.163,.008,.071,.068),(s*.274,1.194,.002,.081,.083),
                        (s*.26,1.256,-.01,.075,.086),(s*.25,1.355,-.027,.091,.103),
                        (s*.218,1.416,-.025,.092,.096),(s*.193,1.464,-.034,.048,.066)],suit)
        shoulder.block((s*.329,1.32,-.023),(.026,.116,.111),jacket,.012,rotation(0,0,s*11))
        shoulder.block((s*.346,1.333,-.024),(.01,.047,.098),"aid" if medic else "band",.004)
        if heavy:
            shoulder.bulb((s*.253,1.394,-.038),(.105,.108,.135),"field",10,5)
        arm = pelvis.joint("Forearm"+side,(s*.284,1.111,.014))
        arm.cloth([(s*.259,.854,-.061,.049,.045),(s*.271,.9,-.049,.067,.056),
                   (s*.277,.942,-.042,.06,.054),(s*.28,1.018,-.025,.078,.07),
                   (s*.284,1.077,.002,.082,.081),(s*.284,1.136,.013,.063,.06)],suit)
        arm.bulb((s*.28,1.113,.067),(.072,.075,.038),"web",9,4)
        arm.pipe((s*.264,.902,-.051),(s*.254,.84,-.075),.065,"web",.049)
        arm.bulb((s*.251,.813,-.086),(.05,.073,.061),"boot",10,5)
        for j in range(4):
            arm.bulb((s*.242,.771,-.121+.022*j),(.038,.021,.016),"boot",7,4)
        arm.bulb((s*.216,.808,-.125),(.019,.04,.024),"web",8,4)
    # Keep the collar with the torso and articulate the covered head above it.
    torso = m
    # Balaclava, goggles, fabric-covered helmet and communication headset.
    m.cloth([(0,1.413,-.044,.116,.102),(0,1.494,-.047,.093,.119),
             (0,1.522,-.067,.081,.088),(0,1.559,-.077,.097,.089)],"web")
    m = pelvis.joint("Head",(0,1.511,-.054))
    m.bulb((0,1.634,-.083),(.113,.15,.129),"boot",16,9)
    m.bulb((0,1.635,-.176),(.091,.067,.05),"blue",13,6)
    m.bulb((0,1.581,-.159),(.093,.073,.076),"web",14,6)
    for s in SIDES:
        m.bulb((s*.051,1.669,-.202),(.064,.036,.033),"coal",11,6)
        m.bulb((s*.051,1.671,-.213),(.058,.028,.027),"visor",12,5)
        m.block((s*.114,1.658,-.113),(.027,.041,.146),"web",.011)
        m.bulb((s*.121,1.628,-.072),(.034,.068,.056),"trim",10,6)
        m.bulb((s*.138,1.628,-.072),(.025,.055,.042),"alloy",10,6)
        m.bar((s*.103,1.689,-.102),(s*.066,1.539,-.182),.012,.015,"web")
    m.pipe((.142,1.61,-.09),(.106,1.58,-.225),.006,"coal",n=6)
    m.pipe((.106,1.58,-.225),(.037,1.584,-.235),.006,"coal",n=6)
    m.bulb((.034,1.584,-.236),(.017,.011,.011),"coal",8,4)
    m.cloth([(0,1.697,-.075,.139,.164),(0,1.747,-.071,.142,.171),
             (0,1.806,-.069,.112,.134),(0,1.838,-.064,.058,.069),
             (0,1.844,-.064,.018,.023)],lid,20)
    m.pipe((0,1.692,-.077),(0,1.712,-.077),.145,"web",.147,n=20)
    m.block((0,1.732,-.228),(.072,.06,.022),"trim",.008,rotation(-17))
    if light:
        m.bulb((0,1.703,-.074),(.204,.019,.217),"camo",18,4)
    for s in SIDES:
        m.block((s*.133,1.724,-.078),(.024,.037,.13),"web",.008)
    # Layered daypack and role-specific gear.
    m = torso
    depth = .234 if heavy or medic else .15 if not light else .095
    m.hull([(1.002,.295,depth,.043,0,.155+depth/2),(1.329,.356,depth,.054,0,.14+depth/2),
            (1.479,.278,depth*.848,.047,0,.105+depth/2)],"canvas" if tech else "olive")
    m.block((0,1.231,.158+depth),(.26,.263,.089),jacket,.032,rotation(5))
    if medic:
        m.block((0,1.277,.213+depth),(.113,.106,.018),"aid")
    for s in SIDES:
        m.bar((s*.113,1.07,.178+depth),(s*.11,1.451,.11+depth),.032,.052,"web")
    if light or role == "Line":
        m.block((-.157,1.316,.193),(.084,.219,.112),"trim",.021)
        m.pipe((-.163,1.39,.218),(-.209,1.944 if light else 1.77,.254),.009,"coal",.005,n=6)
    if tech:
        m.pipe((-.189,1.469,.223),(.189,1.469,.223),.047,"sand",cap="wood",n=12)
    if medic:
        m.block((.09,1.201,.15+depth),(.236,.244,.158),"field",.047,rotation(4))
        m.block((.09,1.209,.235+depth),(.143,.131,.014),"aid",.005)
    if heavy:
        m.pipe((-.18,1.51,.243),(.18,1.51,.243),.069,"camo",cap="web",n=16)
    if light:
        m.block((-.102,1.34,-.203),(.108,.146,.072),"web",.017,front="glass")
    pelvis.articulated = True
    return pelvis


def distant_person():
    """One instanced silhouette for the district view, without a skeleton."""
    m = Model("DistantPerson")
    for s in SIDES:
        m.bar((s*.11,.91,0),(s*.16,.09,s*.156),.195,.19,"olive")
        m.block((s*.16,.092,s*.156-.04),(.19,.18,.316),"boot")
        m.bar((s*.237,1.39,-.02),(s*.283,1.02,-s*.16),.16,.185,"camo")
        m.bar((s*.283,1.02,-s*.16),(s*.18,.991,-s*.16-.16),.12,.14,"web")
    m.block((0,1.147,-.018),(.445,.621,.362),"field")
    m.block((0,1.251,.197),(.414,.477,.247),"olive",top="bag")
    m.pipe((0,1.445,-.068),(0,1.751,-.068),.144,"web",n=6)
    m.pipe((0,1.649,-.07),(0,1.821,-.07),.192,"camo",.127,n=8)
    return m


def models():
    for role in ("Line", "Scout", "Medic", "Engineer", "Guard"):
        yield trooper(role)
    yield distant_person()
