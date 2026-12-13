"""The five field uniforms and four vehicles. Local forward is -Z."""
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


def warden():
    m = Model("Warden")
    # Slab sides are built around a tapered belly and a sloping forward glacis.
    m.hull([(.37, 1.94, 5.07, .4, 0, .24), (1.26, 2.91, 6.35, .4, 0, 0),
            (1.66, 2.86, 6.26, .41, 0, .018), (2.04, 2.54, 5.21, .39, 0, .32)],
           "armor", "hull", {(0, 0): "trim", (2, 0): "hull", (1, 4): "plate"})
    for s in SIDES:
        for i, z in enumerate((-2.125, -.795, .77, 2.11)):
            part = m.joint(f"Wheel{int(s>0)}{i}",(1.374*s,.606,z))
            def wheel(x, x2, radius, paint, cap=None):
                part.pipe((x*s, .606, z), (x2*s, .606, z), radius, paint, cap=cap, n=20)
            wheel(1.02, 1.604, .612, "tire", "coal")
            wheel(1.6, 1.628, .495, "tire")
            wheel(1.62, 1.66, .352, "alloy", "armor")
            wheel(1.65, 1.705, .174, "trim", "steel")
            for j in range(8):
                a = j*pi/4
                y, zz = .61+cos(a)*.268, z+sin(a)*.268
                part.pipe((1.657*s, y, zz), (1.689*s, y, zz), .034, "silver", n=5)
            for j in range(16):
                a = j*pi/8
                part.block((1.52*s,.606+.59*cos(a),z+.59*sin(a)),(.217,.055,.126),
                           "coal",rot=rotation(j*22.5,s*12))
            m.block((1.49*s, 1.464, z), (.401, .34, 1.23), "hull", .068, top="plate")
            m.block((1.704*s, 1.52, z), (.052, .16, 1.064), "team" if i in (1, 2) else "trim")
        m.block((s*1.466, 1.308, .02), (.445, .095, 5.9), "night", .036)
        m.block((s*.943, 1.545, -3.13), (.472, .203, .157), "night", .035, front="lamp")
        m.block((s*1.013, 1.388, 3.16), (.281, .119, .114), "red")
        m.block((s*.951, 2.102, 1.761), (.396, .201, 1.942), "alloy", .064, top="vent")
        m.bar((s*.93, 2, -1.68), (s*1.652, 2.332, -1.98), .048, .052, "night")
        m.block((s*1.663, 2.356, -1.98), (.137, .32, .124), "trim")
        m.block((s*.563, 1.88, -2.7), (.871, .08, 1.013), "trim", .053, rotation(-24), top="glass")
        for z in (-.64, .0, .64):
            m.block((s*1.22, 1.986, z), (.26, .143, .483), "trim", top="visor")
    m.block((0, 1.256, -3.148), (1.94, .207, .209), "alloy", .085)
    m.block((0, 1.54, -3.181), (.54, .296, .075), "number")
    m.block((0, 2.061, 1.451), (2.374, .078, .63), "team")
    m.block((0, 2.051, 2.361), (1.124, .139, .781), "crate", .061, top="badge")
    m.pipe((0, 2.04, -.286), (0, 2.29, -.286), .891, "trim", .807, "armor", 12)
    m.pipe((0, 2.29, -.286), (0, 2.357, -.286), .685, "team", cap="badge", n=12)
    m.bar((-.33, 2.453, -.014), (.33, 2.453, -.014), .076, .065, "alloy")
    for s in SIDES:
        m.block((s*.31, 2.411, -.014), (.08, .11, .08), "alloy")
    m.pipe((-.94, 2.11, 2.416), (-.94, 3.75, 2.684), .037, "night", .013)
    for side in SIDES:
        for z in (.53,1.22,2.04):
            m.block((1.611*side,1.775,z),(.234,.398,.552),"field",.045,top="olive")
            m.block((1.637*side,1.811,z),(.223,.424,.066),"web")
        for z in (-1.621,-.812,.101):
            m.bar((side*1.114,2.078,z),(side*1.114,2.078,z+.307),.052,.048,"alloy")
    for x in (-.93,-.53,-.13,.27,.67):
        m.block((x,2.118,2.617),(.38,.22,.59),"canvas",.059)
        m.block((x,2.12,2.617),(.065,.236,.61),"web")
    return m


def mole():
    m = Model("Mole")
    m.block((0, .762, 0), (2.237, .65, 3.054), "alloy", .138)
    for s in SIDES:
        x = 1.172*s
        m.block((x, .609, 0), (.735, .824, 3.941), "tire", .121)
        for j in range(6):
            z = (j-2.5)*.715
            m.pipe((.813*s, .564, z), (1.581*s, .564, z), .437, "coal", cap="alloy", n=12)
            m.pipe((1.58*s, .564, z), (1.61*s, .564, z), .244, "trim", cap="ochre")
        for i in range(15):
            for y in (.071, 1.078):
                m.block((x, y, (i-7)*.258), (.831, .16, .221), "coal", .03)
        for end in SIDES:
            for a in (-60, -30, 0, 30, 60):
                m.block((x, .573+.51*sin(a*pi/180), end*(1.8+.51*cos(a*pi/180))),
                        (.842, .238, .159), "tire", 0, rotation(-end*a))
    m.pipe((0, 1.015, .06), (0, 1.372, .06), 1.095, "night", cap="alloy", n=14)
    m.block((0, 1.49, .163), (2.77, .312, 3.29), "ochre", .163)
    m.block((0, 1.965, 1.131), (2.789, .871, 1.673), "yellow", .315, top="plate")
    m.block((0, 1.938, 1.966), (1.969, .231, .062), "hazard")
    m.block((-.688, 2.397, -.53), (1.376, 1.591, 1.853), "night", .14)
    m.block((-.688, 2.502, -.568), (1.42, 1.191, 1.86), "glass", .19)
    for x in (-1.345, -.058):
        for z in (-1.358, -.104, .196):
            m.block((x, 2.467, z), (.13, 1.483, .157), "trim")
    m.block((-.688, 3.183, -.572), (1.595, .171, 2.074), "yellow", .122, top="number")
    m.block((-.693, 1.812, -.54), (1.433, .356, 1.971), "yellow", .16, front="band")
    m.block((.913, 1.94, -.392), (.846, .65, 1.64), "yellow", .119, top="vent")
    m.pipe((.937, 2.269, 1.383), (.937, 2.928, 1.383), .09, "coal")
    m.pipe((-.13, 3.256, -.04), (-.13, 3.446, -.04), .127, "red", cap="lamp")
    # The arm rocks as a unit about the deck pin; the scoop curls on its own pin.
    pivot = (.503, 2.195, -.905)
    arm = m.joint("Boom", pivot)
    joint = (.503, 4.133, -2.349)
    tip = (.503, 3.468, -3.987)
    wrist = (.503, 1.05, -4.439)
    arm.bar(pivot, joint, .517, .575, "yellow", .061)
    arm.bar(joint, tip, .489, .574, "yellow", .063)
    arm.bar(tip, wrist, .394, .46, "ochre", .034)
    for x, y, z in (pivot, joint, tip, wrist):
        arm.pipe((x-.323, y, z), (x+.323, y, z), .218, "yellow", cap="coal")
        arm.pipe((x-.34, y, z), (x+.34, y, z), .115, "steel")
    for x in (.184, .81):
        arm.pipe((x, 1.781, -1.417), (x, 2.898, -1.918), .095, "coal")
        arm.pipe((x, 2.898, -1.918), (x, 3.806, -2.192), .052, "silver")
    arm.pipe((.503, 4.397, -2.318), (.503, 4.309, -3.347), .111, "coal")
    arm.pipe((.503, 4.309, -3.347), (.503, 3.648, -4.055), .066, "silver")
    arm.pipe((.503, 3.474, -4.336), (.503, 1.98, -4.638), .099, "coal")
    arm.pipe((.503, 1.98, -4.638), (.503, 1.152, -4.69), .06, "silver")
    bucket = m.joint("Bucket", wrist)
    bucket.bar((.503, 1.072, -4.645), (.503, .461, -4.573), 1.353, .22, "alloy")
    bucket.block((.503, .41, -4.19), (1.39, .17, .973), "trim", .045, rotation(-11))
    for s in SIDES:
        bucket.block((.503+s*.629, .669, -4.253), (.14, .54, .902), "steel", .037, rotation(-24))
    for i in range(5):
        bucket.block((.503+(i-2)*.288, .286, -3.664), (.15, .12, .306), "silver", .037, rotation(-14))
    return m


def rotor(m, suffix, p, radius, blades):
    r = m.joint(f"Rotor{suffix}", p)
    x, y, z = p
    r.pipe((x, y-.117, z), (x, y+.093, z), radius*.114, "night", cap="steel")
    for i in range(blades):
        a = 2*pi*i/blades
        for length, center, paint in ((.792, .484, "coal"), (.116, .941, "yellow")):
            r.block((x+radius*center*cos(a), y, z-radius*center*sin(a)),
                    (length*radius, radius*.036, radius*.109), paint, radius*.024,
                    rotation(4, a*180/pi))


def kite():
    m = Model("Kite")
    m.hull([(-.215, .48, .71, .134, 0, .08), (.047, .76, 1.132, .23, 0, 0),
            (.28, .529, .927, .147, 0, .05)], "frost", "badge")
    m.block((0, -.071, -.468), (.503, .159, .191), "visor", .064)
    m.bulb((0, -.255, -.297), (.219, .215, .223), "night")
    m.pipe((0, -.264, -.402), (0, -.264, -.56), .121, "alloy", cap="glass")
    for i, (s, e) in enumerate(((-1, 1), (1, 1), (-1, -1), (1, -1))):
        x, z = .863*s, .795*e
        m.bar((.14*s, .018, .224*e), (x, .124, z), .157, .15, "armor")
        m.pipe((x, -.026, z), (x, .255, z), .177, "trim", .129)
        m.pipe((x, .155, z), (x, .216, z), .162, "team")
        m.bar((.295*s, -.062, .22*e), (.49*s, -.537, .273*e), .05, .049, "coal")
        rotor(m, i, (x, .317, z), .639, 3)
    for s in SIDES:
        m.pipe((s*.491, -.541, -.465), (s*.491, -.541, .465), .04, "steel")
    return m


def kestrel():
    m = Model("Kestrel")
    m.hull([(-1.11, 1.351, 5.64, .483, 0, -.74), (-.61, 2.231, 7.512, .729, 0, -.54),
            (.12, 2.467, 7.76, .978, 0, -.561), (.828, 1.999, 6.442, .61, 0, -.276),
            (1.151, 1.538, 4.867, .598, 0, .02)], "armor", "hull",
           {(1, 0): "trim", (1, 1): "hull", (1, 7): "hull", (2, 0): "visor",
            (2, 1): "glass", (2, 7): "glass"})
    m.block((0, .967, 0), (8.796, .346, 1.587), "hull", .245, top="armor")
    m.block((0, 1.231, .225), (1.472, .339, 2.275), "trim", .211, top="number")
    m.block((0, 1.177, -1.807), (1.226, .083, .432), "team", .039)
    for s in SIDES:
        x = 4.263*s
        m.block((s*1.207, -.128, -.255), (.191, 1.32, 2.526), "trim", .049)
        m.block((s*1.274, -.111, -.256), (.17, 1.176, 2.399), "hull", .056)
        for z in (-1, -.301, .395):
            m.block((s*1.359, .187, z), (.06, .35, .506), "visor", .03)
        m.block((s*1.382, -.351, -.275), (.094, .164, 2.817), "team")
        m.bar((s*.955, .582, .491), (s*1.838, 1.123, 5.62), .53, .481, "armor", .096)
        m.block((s*1.746, 1.503, 5.286), (.211, 1.83, 1.125), "hull", .089, rotation(30))
        m.block((s*1.739, 2.11, 5.64), (.232, .284, 1.15), "team", .088, rotation(30))
        m.block((s*3.064, 1.152, 0), (.846, .049, 1.546), "team", top="band")
        m.block((s*4.147, 1.136, -.134), (1.139, .973, 2.994), "trim", .314)
        m.block((s*4.147, 1.203, .07), (1.161, .779, 2.279), "armor", .304, top="vent")
        m.pipe((x, 1.426, -.68), (x, 1.965, -.68), .563, "team", .486, "coal", 12)
        m.pipe((x, 1.961, -.68), (x, 2.19, -.68), .268, "alloy", .21)
        rotor(m, "L" if s < 0 else "R", (x, 2.197, -.68), 2.99, 4)
        for z in (-2.42, 1.682):
            m.bar((s*.707, -.8, z), (s*1.065, -1.292, z), .142, .145, "steel")
            m.pipe((s*.959, -1.321, z), (s*1.223, -1.321, z), .293, "tire", cap="alloy")
    m.block((0, 1.051, 5.134), (4.873, .189, 1.084), "armor", .222, top="hull")
    m.block((0, -.394, -4.306), (.602, .201, .34), "lamp", .072)
    return m


def hauler():
    m = Model("Hauler")
    m.block((0,.855,0),(2.28,.444,6.72),"trim",.12)
    m.block((0,1.191,1.278),(2.495,.381,4.879),"plank",.045,top="wood")
    m.hull([(.942,2.322,2.26,.105,0,-2.231),(1.968,2.404,2.421,.128,0,-2.263),
            (2.76,2.275,1.976,.156,0,-2.095)],"olive",top="field",
           side={(1,0):"glass",(1,2):"glass",(1,6):"glass"})
    m.block((0,2.786,-2.109),(2.374,.153,2.1),"field",.128)
    m.block((0,1.523,-3.511),(1.594,.684,.143),"trim",.063,front="vent")
    m.block((0,1.028,-3.441),(2.529,.253,.339),"coal",.077)
    m.bar((0,1.93,-3.492),(0,2.794,-3.085),.091,.073,"trim")
    for s in SIDES:
        m.block((s*.969,1.301,-3.443),(.362,.184,.127),"lamp")
        m.bar((s*1.13,2.575,-2.736),(s*1.547,2.402,-2.736),.052,.04,"trim")
        m.block((s*1.543,2.217,-2.736),(.145,.476,.16),"trim",.048)
        m.block((s*1.22,1.637,1.253),(.117,.621,4.833),"field",top="steel")
        for i in range(4):
            z = i*1.49-1.008
            m.block((s*1.278,1.539,z),(.118,.867,.088),"alloy")
        for i,z in enumerate((-2.339,1.42,2.791)):
            tire = m.joint(f"Wheel{int(s>0)}{i}",(s*1.096,.547,z))
            for a,b,r,p in ((.69,1.284,.544,"tire"),(1.279,1.32,.346,"alloy"),(1.32,1.365,.19,"field")):
                tire.pipe((s*a,.547,z),(s*b,.547,z),r,p,n=18)
            for j in range(6):
                a = j*pi/3
                tire.block((s*1.34,.547+.268*cos(a),z+.268*sin(a)),(.059,.043,.043),"steel")
    m.block((0,1.655,3.64),(2.46,.683,.123),"olive")
    load = m.joint("Freight",(0,1.412,1.208))
    for x in (-.563,.563):
        for z in (-.374,.736,1.846,2.956):
            load.block((x,1.936,z),(1.078,1.103,1.053),"crate",.046,top="canvas")
            load.block((x,2.014,z),(1.092,1.139,.093),"web")
    return m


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


def roster():
    for role in ("Line", "Scout", "Medic", "Engineer", "Guard"):
        yield trooper(role)
    yield warden()
    yield mole()
    yield kite()
    yield kestrel()
    yield hauler()
    yield distant_person()
