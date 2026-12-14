"""Field support fleet. Keep axle, load, light and implement pivots on the shared chassis."""
from mathutils import Vector

from machines import SIDES
from mesh import rotation
from rival_armor import bars


def panels(part):
    # Each pressed panel or length of tubing is an independent, consecutive
    # sweep. Move its entire island, including the bevels and glazing seals.
    start = last = -1
    for face in part.faces:
        if min(face)>last:
            if start>=0:
                yield range(start,last+1)
            start=min(face)
        last=max(last,max(face))
    if start>=0:
        yield range(start,last+1)


def truck(m):
    # Set the cab back behind the front axle, keeping its rear wall
    # against the cab mounts. Keep the bumper, wheel arches and lamps in place.
    d=m.detail
    for part in (m,d):
        for indices in panels(part):
            _,ys,zs=zip(*(part.verts[i] for i in indices))
            if min(ys)<1.38 or max(zs)>-1.446 or min(zs)<-4.12:
                continue
            for i in indices:
                x,y,z=part.verts[i]
                part.verts[i]=Vector((x*.939,y,-1.45+(z+1.45)*.602))

    # Rounded bonnet with a crown down the spine and a recessed radiator.
    m.hull([(1.365,1.602,1.26,.137,0,-3.436),
            (1.821,1.542,1.264,.131,0,-3.441),
            (1.941,1.394,1.219,.133,0,-3.427),
            (1.99,1.098,1.148,.084,0,-3.407)],"hull","fleck")
    m.rounded((0,1.998,-3.492),(.134,.032,.97),"armor",.014)
    bars(m,(0,2.001,-3.53),1.034,.768)
    m.rounded((0,1.565,-4.141),(1.396,.692,.079),"armor",.032,cut=.087,side={(1,0):"grille"})
    for i in range(-6,7):
        d.block((i*.094,1.557,-4.187),(.028,.571,.036),"alloy")
    m.block((0,1.817,-4.209),(.308,.083,.024),"serial")
    for s in SIDES:
        m.rounded((s*.968,1.481,-3.495),(.613,.156,1.196),"armor",.072,cut=.131)
        m.block((s*.977,1.547,-3.837),(.408,.043,.176),"team",.02)
        m.rounded((s*.784,1.711,-3.511),(.07,.227,.763),"trim",.021,
                  side={(1,2 if s>0 else 6):"louver"})
        for z in (-3.772,-3.231):
            d.block((s*.821,1.655,z),(.046,.184,.049),"steel")
        for x in (.828,.99,1.132):
            d.tube([(s*x,1.22,-4.127),(s*x,1.246,-4.222),
                    (s*x,1.43,-4.222),(s*x,1.449,-4.083)],.013,"alloy",5)
        m.rounded((s*1.053,1.383,-2.268),(.336,.113,1.532),"dust",.036)
        d.tube([(s*1.056,2.718,-2.886),(s*1.231,2.656,-2.873),
                (s*1.323,2.523,-2.848)],.022,"steel",6)
    # Mushroom air intake beside the driver's post, with a separate filter bowl.
    m.tube([(-.715,1.771,-3.08),(-.981,1.805,-3.12),
            (-1.074,1.928,-3.122),(-1.074,2.907,-3.122)],.068,"rubber",9)
    m.lathe((-1.074,2.815,-3.122),(-1.074,3.062,-3.122),
            [(0,.085),(.12,.128),(.66,.128),(.75,.163),(.9,.16),(1,.11)],"trim",12,top="armor")
    if m.name=="Bowser":
        # Raised outriggers and long return hoses sit outside the level gauges.
        for s in SIDES:
            m.tube([(s*.606,3.079,-.741),(s*.798,3.199,-.683),
                    (s*.798,3.199,3.127),(s*.606,3.079,3.244)],.054,"armor",8)
            for z in (-.716,.538,1.926,3.18):
                d.bar((s*.793,2.799,z),(s*.798,3.198,z),.049,.065,"steel")
            for z in (-.35,2.861):
                m.pipe((s*.798,3.199,z-.087),(s*.798,3.199,z+.087),.07,"white",n=8)
    elif m.name=="Highland":
        # A pair of full-length channels carrying the expedition tent poles.
        for s in SIDES:
            m.pipe((s*1.167,3.278,-.883),(s*1.167,3.278,3.89),.097,"hull",cap="trim",n=10)
            for z in (-.838,.625,2.018,3.799):
                m.block((s*1.166,3.213,z),(.202,.369,.083),"alloy",.026)
    else:
        # Low expedition roof basket over the short cab.
        m.rounded((0,3.052,-2.211),(1.871,.06,1.039),"alloy",.029,top="grille")
        for s in SIDES:
            m.rounded((s*.437,3.21,-2.211),(.825,.289,.899),"tarp",.064,top="canvasroll")
            for z in (-2.52,-1.902):
                m.block((s*.437,3.223,z),(.854,.292,.067),"web",.023)
                m.block((s*.895,2.963,z),(.064,.182,.074),"steel")
            d.tube([(s*.918,3.064,-2.664),(s*.918,3.214,-2.593),
                    (s*.918,3.214,-1.846),(s*.918,3.064,-1.774)],.023,"steel")


def van(m):
    # Forward-control van with a near-vertical split windscreen and a deep
    # rain visor. Hold the rear seam, roof lights and all door hinges fixed.
    ambulance=m.name=="Ambulance"
    paint="cream" if ambulance else "hull"
    d=m.detail
    for part in (m,d):
        for indices in panels(part):
            _,ys,zs=zip(*(part.verts[i] for i in indices))
            if min(ys)<1.36 or max(ys)>2.408 or max(zs)>-.435:
                continue
            for i in indices:
                x,y,z=part.verts[i]
                rake=max(0,min(1,(y-1.43)/.86))
                part.verts[i]=Vector((x,y,z-.262*rake*(-z-.45)))
    m.rounded((0,2.35,-2.592),(2.215,.124,.387),paint,.052,rotation(-8))
    m.rounded((0,1.409,-2.754),(2.088,.125,.206),paint,.045)
    m.rounded((0,.824,-2.828),(2.281,.217,.172),"armor",.042)
    m.block((0,1.104,-2.865),(.13,.409,.056),"steel")
    bars(m,(0,2.417,-2.061),1.396,.468)
    for s in SIDES:
        m.bar((s*.866,1.436,-2.685),(s*.85,2.302,-2.584),.081,.083,paint)
        m.block((s*1.06,1.854,-2.225),(.072,.868,.059),paint)
        m.pipe((s*.872,1.174,-2.832),(s*.872,1.174,-2.924),.168,"trim",cap="lamp",n=14)
        m.block((s*.924,1.41,-2.864),(.216,.084,.036),"amber")
        d.tube([(s*.651,.771,-2.91),(s*.651,.762,-2.994),
                (s*.945,.762,-2.994),(s*.945,.771,-2.91)],.034,"alloy",7)
    if ambulance:
        # A vaulted insulated cap with light wells in the shoulders. Retain
        # the furnished treatment bay, rear entry, safety step and flashers.
        m.hull([(2.845,2.304,3.163,.132,0,1.128),(3.017,2.192,3.066,.194,0,1.132),
                (3.131,1.938,2.962,.236,0,1.134),(3.187,1.485,2.83,.224,0,1.134)],
               "cream","cream")
        m.block((0,3.191,1.119),(1.381,.019,.452),"team")
        for s in SIDES:
            m.block((0,3.191,1.119+s*.456),(.451,.019,.462),"team")
            m.rounded((s*1.148,2.565,1.121),(.077,.247,2.689),"trim",.026)
            for z in (.213,1.117,2.021):
                m.rounded((s*1.187,2.567,z),(.043,.185,.789),"glass",.02)
                d.block((s*1.216,2.564,z),(.018,.202,.034),"cream")
            m.rounded((0,3.221,1.12+s*1.045),(.83,.104,.418),"alloy",.041,top="vent")
            for z in (-.148,2.381):
                d.tube([(s*1.127,1.327,z),(s*1.181,1.358,z),
                        (s*1.181,2.362,z),(s*1.127,2.401,z)],.021,"steel")
    else:
        # The mobile shop carries its pipes in an arched ladder rack. Uprights
        # land outside the folding bench so it can swing to its full travel.
        for s in SIDES:
            m.rounded((s*1.026,2.163,1.071),(.306,.621,2.735),"armor",.044,
                      side={(1,2 if s>0 else 6):"panel"})
            m.block((s*1.185,2.319,1.055),(.029,.142,2.552),"team")
            for z in (.067,1.144,2.238):
                m.tube([(s*1.071,2.411,z),(s*1.071,2.792,z),(s*.88,3.02,z),
                        (s*.63,3.075,z),(0,3.075,z)],.039,"alloy",7)
                d.block((s*1.19,2.089,z),(.042,.075,.253),"steel",.012)
            m.block((s*.495,3.123,1.099),(.069,.103,3.101),"steel")
            m.block((s*.494,3.127,-.408),(.086,.119,.113),"team")
        for i in range(9):
            m.block((0,3.123,-.295+i*.348),(.949,.044,.061),"alloy")


def digger(frame):
    # Keep the counterweight and roof cage on the slewing upper frame.
    cab=next(p for p in frame.parts if p.name=="Mole_Cab")
    d=next(p for p in frame.parts if p.name=="Mole_Cab_Detail")
    cab.hull([(1.462,2.714,.81,.28,0,1.98),(1.705,3.015,1.12,.367,0,2.009),
              (2.312,2.964,1.155,.415,0,1.998),(2.426,2.791,1.019,.391,0,1.977)],
             "armor","hull")
    cab.rounded((0,1.945,2.571),(1.979,.393,.073),"team",.03)
    for s in SIDES:
        x=-.79+s*.635
        cab.tube([(x,2.075,-1.714),(x,3.361,-1.827),(x,3.584,-1.689),
                  (x,3.584,.123),(x,3.426,.237),(x,2.291,.237)],.048,"alloy",8)
        cab.block((s*.87,1.946,2.612),(.136,.355,.034),"white")
        cab.rounded((s*1.043,1.782,2.564),(.221,.143,.115),"trim",.022)
        cab.block((s*1.043,1.782,2.627),(.162,.093,.028),"red",.01)
        cab.rounded((s*1.476,2.084,1.833),(.096,.408,.466),"louver",.039)
        d.bar((s*1.393,1.613,2.175),(s*1.092,1.613,2.469),.079,.069,"steel")
    cab.rounded((-.79,3.563,-1.296),(1.38,.124,.857),"armor",.045,top="hull")
    bars(cab,(-.79,3.639,-1.296),1.205,.718)
    for i in range(4):
        cab.block((-.79,3.574,-.777+i*.204),(1.265,.057,.108),"steel")
    for x in (-1.203,-.892,-.58,-.329):
        d.bar((x,2.148,-1.754),(x,3.321,-1.849),.027,.03,"trim")
    for y,z in ((2.151,-1.758),(3.321,-1.846)):
        cab.bar((-1.425,y,z),(-.155,y,z),.047,.057,"alloy")
    cab.lathe((.981,2.478,1.116),(.981,3.217,1.116),
              [(0,.174),(.086,.193),(.684,.193),(.75,.156),(.926,.156),(1,.119)],"alloy",12,top="trim")
    cab.pipe((.981,2.808,1.116),(.981,2.887,1.116),.198,"team",n=12)
    d.tube([(.983,3.194,1.115),(.983,3.284,1.115),(.983,3.335,1.201),
            (.983,3.335,1.46)],.073,"rubber",8)


def dress(m):
    if m.name in {"Hauler","Bowser","Highland"}:
        truck(m)
    elif m.name in {"Ambulance","Workshop"}:
        van(m)
    elif m.name=="Mole":
        digger(m)
    return m
