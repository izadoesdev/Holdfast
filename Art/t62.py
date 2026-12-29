"""Rebel T-62, 1972 loader's cupola and RMSh running gear.

External dimensions and 97 RMSh links per side
https://tanks-encyclopedia.com/coldwar/ussr/soviet_t-62.php
Broadside used to check the wheel stations
https://tanks-encyclopedia.com/wp-content/uploads/imported/coldwar_ussr_soviet_t-62_php/6LOnRrw.png
https://weaponsystems.net/system/633-T-62
Orthographic views, S. R. Cobb, reproduced in fig. 1 on page 8
https://archive.org/details/combatdamageasse80006stol/page/n15/mode/1up
1972 glacis, rear drums, engine deck, loader's ring and lamp arrangement
https://commons.wikimedia.org/wiki/File:ParkPatriot2015part10-12.jpg
https://commons.wikimedia.org/wiki/File:Rear_view_of_a_T-62A.JPEG
https://thesovietarmourblog.blogspot.com/2015/12/t-62.html
"""
from functools import partial
from math import cos, sin, pi

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation

# The 6.63 m datum runs between fenders. The removable fuel drums sit aft of it.
STERN = 3.275
BOW = STERN-6.63
PIVOT = (0,1.482,STERN-(6.63+(9.335-9.068))/2)
GUN = (0,1.758,PIVOT[2]-1.1225)
TIP = (0,GUN[1],STERN-9.335)
COMMANDER = (-.566,2.222,.016)
LOADER = (.562,2.222,.056)
FUEL = ((-1.959,1.025),(.846,1.237),(2.015,1.021))
# Port bins, with a salvaged front box and a replacement lid by the exhaust.
STOWAGE = ((-1.763,1.155,"salvage","salvage"),(.54,1.23,"hull","panel"),
           (2.171,.811,"panel","repaint"))
TAIL = (1.189,1.298,2.662)
# The brackets sit below the deck, clear of the level barrel over the stern.
DRUM_Y,DRUM_Z = 1.306,3.421


def cast_wheel(p,s,r,w,teeth=0,*,steel=False,game=False):
    """Five-spoke casting, a bare idler and the four-window final drive."""
    x,y,z = p.pivot
    drive = bool(teeth)
    roller = p.name.startswith("FreeTank_Roll")

    def axle(t):
        return x+s*t*w,y,z

    def rim(profile,paint):
        # A closed annular section keeps the gaps between spokes open.
        n = (40 if roller else 32) if not game else (28 if half>0 else 20)
        start = len(p.verts)
        for t,radius in profile:
            p.verts.extend((axle(t)[0],y+r*radius*a,z-s*r*radius*b) for a,b in circle(n))
        for i in range(len(profile)):
            a,b = start+i*n,start+(i+1)%len(profile)*n
            for j in range(n):
                k = (j+1)%n
                p.smooth.append(len(p.faces))
                p.face((a+j,b+j,b+k,a+k),paint)

    p.pipe(axle(-.454 if drive else -.37),axle(.421 if drive else .392),r*.288,"hub",n=16 if game else 28)
    p.lathe(axle(.376),axle(.452),[(0,r*.272),(.33,r*.27),(.38,r*.172),
                                 (.78,r*.161),(1,r*.117)],"hub",16 if game else 24)
    for a,b in circle(6):
        p.stud((axle(.504 if drive else .398)[0],y+r*.22*a,z+r*.22*b),(s,0,0),r*.029,"armor")
    for half in SIDES:
        depth = half*(.438 if drive else .208)
        if drive:
            rim([(depth-.046,.883),(depth+.046,.883),(depth+.046,.671),(depth-.046,.671)],"hub")
            for a,b in circle(teeth):
                p.bar((axle(depth)[0],y+r*.81*a,z+r*.81*b),
                      (axle(depth)[0],y+r*1.051*a,z+r*1.051*b),.049,.061,"steel",0 if game else .013)
        elif game and half<0:
            # The inside tyre and the back of the casting are behind the guide.
            if roller:
                rim([(depth-.137,1),(depth+.137,1),(depth+.137,.842),(depth-.137,.842)],"rubber")
            rim([(depth-.149,.85 if roller else 1),(depth+.149,.85 if roller else 1),
                 (depth+.034,.672),(depth-.064,.672)],"hub")
        else:
            if roller:
                rim([(depth-.137,.973),(depth-.113,1),(depth+.116,1),(depth+.137,.972),
                     (depth+.137,.842),(depth-.137,.842)],"rubber")
            outside = .865 if roller else 1
            rim([(depth-.149,outside),(depth+.149,outside),(depth+.149,.807),
                 (depth+.071,.739),(depth+.031,.672),(depth-.064,.672),(depth-.149,.818)],"hub")
        # One cast web around each opening. On the rollers the five large
        # pear-shaped windows alternate with smaller holes in the raised ribs.
        holes = 4 if drive else 10 if roller else 8
        for j in range(holes):
            small = roller and j%2
            dx = .237 if small else .732
            dy = .207 if small else .61
            half_angle = pi/holes
            def point(u,v,offset):
                angle = (2*j+u)*half_angle
                rad = r*(.477+.229*v)
                return (axle(depth+offset)[0], y+rad*cos(angle), z-s*rad*sin(angle))
            n = 12 if not game else 4 if half<0 else 8
            first = len(p.verts)
            for side in (-1,1):
                for outer in (True,False):
                    for a,b in circle(n,-pi*.75):
                        if outer:
                            scale = max(abs(a),abs(b))
                            u,v = a/scale,b/scale
                        else:
                            u,v = a*dx*(1-.18*b),b*dy+(.46 if small else .05)
                        loft = .024+.061*(1-abs(u))*(1-v*.42) if small else .024
                        p.verts.append(point(u,v,loft if side>0 else -.039))
            for i in range(n):
                a,b = first+i,first+(i+1)%n
                p.face((a,b,b+n,a+n),"hub")
                p.face((a+3*n,b+3*n,b+2*n,a+2*n),"armor")
                p.face((a+n,b+n,b+3*n,a+3*n),"armor")
    if drive:
        p.pipe(axle(.411),axle(.509),r*.319,"hub",cap="armor",n=20)
        for a,b in circle(14):
            p.stud((axle(.477)[0],y+r*.759*a,z+r*.759*b),(s,0,0),r*.049,"hub")


def fenders(p,s):
    # Carry the pressed ribs and rolled lip around the same creases as the sheet.
    # The left corner is peeled up, the right nose pushed in and tail crumpled.
    def bend(dx,y,z):
        u = s*dx
        if z<0:
            corner = max(0,(u-.098)/.233)*max(0,(-z-2.861)/.494)
            dent = max(0,1-abs(u-.079)/.205)*max(0,(-z-3.011)/.344)
            rise = .103*corner if s<0 else -.029*dent
            retreat = .051*corner if s<0 else .058*dent
        else:
            fold = max(0,(u-.041)/.29)*max(0,(z-2.898)/.377)
            rise = (.072 if s>0 else .014)*fold
            retreat = -.053*fold if s>0 else 0
        return (s*1.319+dx,y+rise,z+retreat)

    spans = sorted(s*u for u in (-.331,-.126,.041,.079,.098,.179,.284,.331))
    for curve in (
        [(.898,BOW+.017),(1.023,-3.231),(1.114,-3.11),(1.171,-2.945),
         (1.207,-2.78),(1.22,-2.59)],
        [(1.22,2.567),(1.207,2.794),(1.151,2.97),(1.094,3.053),(.81,STERN)]):
        section = curve+[(y-.024,z) for y,z in reversed(curve)]
        p.sweep([[bend(dx,y,z) for y,z in reversed(section)] for dx in spans],"hull")
        for dx in (-.318,-.119,.119,.318):
            p.tube([bend(dx,y,z) for y,z in curve],.011,"armor")
    p.tube([bend(dx,.887,BOW+.017) for dx in [-.32,*spans[1:-1],.32]],.017,"hull",12)


def hull(m):
    p = m.body
    # Keep the sheet-metal wings narrow above the five exposed road wheels.
    p.hull([(.43,1.87,5.115,.067,0,.061),(.616,2.01,5.933,.034,0,.107),
            (.807,2.01,6.213,.024,0,-.013),(1.415,2.01,5.162,.014,0,.512)],"armor")
    p.hull([(1.402,2.013,3.407,.012,0,-.359),
            (1.465,2.01,3.281,.012,0,-.305)],"hull",top="turret")
    p.pipe((0,1.216,PIVOT[2]),PIVOT,1.148,"armor",n=56)
    p.pipe((0,1.449,PIVOT[2]),(0,1.512,PIVOT[2]),1.135,"trim",n=56)
    p.pipe((0,.793,2.974),(0,.793,3.13),.363,"armor",n=28)
    for s in SIDES:
        x = s*1.319
        p.rounded((x,1.196,-.003),(.662,.046,5.242),"hull",.009)
        p.block((s*1.637,1.194,-.003),(.024,.067,5.24),"armor")
        fenders(p,s)
        # Starboard fuel cells and port stowage leave the exhaust recess open.
        boxes = ((z,length,"hull","panel") for z,length in FUEL) if s>0 else STOWAGE
        for z,length,body,lid in boxes:
            p.rounded((x,1.319,z),(.537,.213,length),body,.027)
            p.rounded((x,1.416,z),(.567,.046,length+.01),lid,.013)
        # Strapped external drums over the engine tail, separate from the hull datum.
        x = s*.464
        p.lathe((x-.438,DRUM_Y,DRUM_Z),(x+.438,DRUM_Y,DRUM_Z),
                [(0,.269),(.013,.284),(.986,.284),(1,.269)],"panel",40)
        for a in (-.423,-.17,.17,.423):
            p.ring((x+a,DRUM_Y,DRUM_Z),.282,.011,"hull",rotation(z=90),36)
    m.hit("Hull",(0,.94,-.876),(2.012,1.027,4.432))
    m.hit("Engine",(0,.969,2.225),(2.012,.975,1.77))
    # Broadside hub gaps at 860px wide are about 82,86,99,102px over 4.23m.
    # The last two pairs have 321 and 361mm clear between the tyres.
    m.tracks(gauge=1.32,stations=(-2.115,-1.152,-.187,.944,2.115),roller=.405,
             pitch=.137,teeth=14,links=97,lift=.26,stroke=.064,width=.58,rear_drive=True,
             steel=True,wheel_builder=cast_wheel,running_wheel=partial(cast_wheel,game=True))


def fittings(m):
    p = m.joint("Detail")
    # Splash deflector, tow hooks, and the paired lamps inside the right guard.
    p.rounded((0,1.117,-2.636),(1.953,.103,.119),"hull",.008,rotation(x=-13))
    for s in SIDES:
        x = s*.587
        p.rounded((x,.997,-2.837),(.13,.078,.243),"armor",.017,rotation(x=-30))
        p.ring((x,.996,-2.916),.081,.025,"steel",rotation(z=90),18)
        p.pipe((x-.08,1.055,-2.86),(x+.08,1.055,-2.86),.029,"hull",cap="alloy")
        for i in range(3):
            p.stud((s*(.225+.296*i),1.112,-2.691),(0,0,-1),.012)
        for z in (-2.601,2.597):
            for dx in (-.235,0,.235):
                p.pipe((s*1.319+dx-.063,1.223,z),(s*1.319+dx+.063,1.223,z),.022,"armor")
        for z in (-2.502,-1.272,-.898,.058,1.201,1.698,2.526):
            p.bar((s*1.004,1.044,z),(s*1.598,1.181,z),.043,.033,"armor")
            p.rounded((s*1.62,1.222,z),(.055,.108,.073),"armor",.008)
            p.stud((s*1.62,1.274,z),r=.015)
        # Fuel drum cradle, retaining hoops and the hinge along the rear plate.
        for dx in (-.326,.326):
            x = s*.464+dx
            p.bar((x,DRUM_Y-.319,3.073),(x,DRUM_Y-.319,DRUM_Z+.22),.063,.052,"armor")
            p.bar((x,DRUM_Y-.319,DRUM_Z+.164),(x,.712,3.063),.055,.046,"hull")
            p.ring((x,DRUM_Y,DRUM_Z),.295,.017,"web",rotation(z=90),36)
            p.rounded((x,DRUM_Y+.136,DRUM_Z+.262),(.066,.081,.034),"steel",.008,rotation(x=27))
        p.pipe((s*.639,DRUM_Y+.268,DRUM_Z-.025),(s*.639,DRUM_Y+.299,DRUM_Z-.025),
               .041,"armor",cap="alloy",n=12)
        p.ring((s*.902,DRUM_Y,DRUM_Z),.258,.012,"hull",rotation(z=90),32)
        p.pipe((s*.892,DRUM_Y+.174,DRUM_Z-.022),(s*.915,DRUM_Y+.174,DRUM_Z-.022),
               .032,"hub",cap="alloy",n=12)
        p.ring((s*.786,.876,3.158),.081,.023,"steel",rotation(z=90),18)
        p.rounded((s*.786,.887,3.104),(.111,.198,.091),"hull",.016)
        x = s*TAIL[0]
        p.rounded((x,TAIL[1],2.586),(.134,.149,.106),"armor",.013)
        p.pipe((x,TAIL[1],2.624),(x,TAIL[1],TAIL[2]),.052,"alloy",cap="red",n=16)
    m.joint("TailLight",TAIL)
    p.pipe((-.958,.876,3.25),(.958,.876,3.25),.095,"armor",cap="trim",n=20)
    for x in (.438,.666):
        p.pipe((x,1.266,-2.314),(x,1.266,-2.529),.091,"hull",cap="lamp" if x<.5 else "glass",n=22)
        p.ring((x,1.266,-2.53),.086,.008,"steel",rotation(x=90),24)
        p.block((x,1.183,-2.384),(.036,.103,.079),"alloy")
    for z in (-2.543,-2.381):
        p.tube([(.286,1.138,z),(.307,1.371,z),(.353,1.401,z),
                (.748,1.401,z),(.789,1.364,z),(.815,1.139,z)],.013,"armor")
    for x in (.337,.548,.77):
        p.pipe((x,1.392,-2.539),(x,1.392,-2.069),.011,"armor",n=6)
    p.tube([(.452,1.235,-2.344),(.365,1.166,-2.492),(.217,1.146,-2.533),
            (.185,1.118,-2.703),(.048,.998,-2.824)],.012,"rubber")
    # The driver's lid swings aside on an offset post.
    hatch = m.joint("DriverHatch",(-.815,1.48,-1.586))
    hatch.pipe((-.815,1.445,-1.586),(-.815,1.517,-1.586),.067,"armor",n=16)
    hatch.rounded((-.603,1.484,-1.769),(.563,.054,.538),"hull",.012,top="turret",cut=.136)
    hatch.handle((-.628,1.51,-1.911),.136,.032,.011,"armor")
    for x in (-.725,-.49):
        p.block((x,1.467,-2.045),(.219,.085,.085),"trim",.012,front="glass")
        p.rounded((x,1.516,-2.047),(.234,.025,.113),"armor",.005)
    for x in (.363,.625):
        p.pipe((x,1.46,-1.853),(x,1.482,-1.853),.088,"armor",cap="panel",n=18)
        for s in SIDES:
            p.stud((x+.073*s,1.481,-1.853),r=.012)
    # Embossed fuel cells on the right, with a continuous pipe along the shelf.
    for z,length in FUEL:
        for s in SIDES:
            p.bar((1.109,1.439,z+s*(length*.5-.066)),(1.539,1.439,z-s*(length*.5-.066)),
                  .014,.012,"hull")
            p.rounded((1.32,1.439,z+s*length*.299),(.556,.019,.045),"web",.004)
            p.rounded((1.589,1.329,z+s*length*.299),(.023,.213,.045),"web",.006)
            p.rounded((1.601,1.373,z+s*length*.299),(.021,.055,.076),"alloy",.006)
            p.stud((1.607,1.376,z+s*length*.299),(1,0,0),.012)
        p.pipe((1.329,1.438,z),(1.329,1.469,z),.082,"armor",cap="panel",n=18)
        p.handle((1.329,1.464,z),.093,.022,.006,"alloy")
    p.tube([(1.572,1.293,-2.479),(1.611,1.242,-2.466),(1.611,1.242,2.484),
            (1.559,1.298,2.503)],.017,"alloy")
    for z,length,body,lid in STOWAGE:
        p.rounded((-1.319,1.438,z),(.382,.015,length-.156),body,.006,cut=.075)
        p.rounded((-1.319,1.446,z),(.341,.009,length-.199),lid,.004,cut=.059)
        p.handle((-1.501,1.442,z),.141,.018,.008,"armor",rotation(y=90))
        p.rounded((-1.592,1.313,z),(.018,.087,length-.369),body,.007)
        for side in SIDES:
            q = z+side*(length*.5-.133)
            p.rounded((-1.605,1.353,q),(.034,.12,.064),"armor",.007)
            p.pipe((-1.628,1.368,q-.041),(-1.628,1.368,q+.041),.013,"steel")
            p.stud((-1.617,1.324,q),(-1,0,0),.012)
            p.pipe((-1.068,1.44,q-.067),(-1.068,1.44,q+.067),.016,"armor",n=10)
    # Left exhaust cuts across the gap between the two rear boxes.
    p.rounded((-1.293,1.291,1.463),(.657,.145,.487),"steel",.025)
    p.rounded((-1.627,1.291,1.463),(.03,.092,.441),"night",.009)
    p.rounded((-1.593,1.367,1.463),(.113,.029,.503),"alloy",.008)
    p.tube([(-1.491,1.235,-1.242),(-1.506,1.265,-1.084),(-1.489,1.259,-.204),
            (-1.432,1.264,-.076),(-1.301,1.264,-.08),(-1.234,1.246,-.266),
            (-1.248,1.255,-1.062),(-1.398,1.247,-1.225)],.023,"steel")


def engine_deck(m):
    p = m.parts["Detail"]
    # Transverse ribbed cover, paired radiator screens and split fan hatch.
    p.rounded((0,1.441,1.648),(1.896,.055,.569),"turret",.007)
    for i in range(16):
        p.rounded((-.84+.112*i,1.468,1.648),(.041,.02,.409),"panel",.009)
    for s in SIDES:
        x = .468*s
        # Recess the radiator screens under the barrel beside the drum sector.
        p.rounded((x,1.414,2.297),(.909,.062,.589),"armor",.009)
        p.block((x,1.448,2.297),(.825,.012,.519),"night",.012)
        for i in range(21):
            p.block((x-.395+.0395*i,1.458,2.297),(.012,.009,.52),"trim")
        for i in range(14):
            p.block((x,1.463,2.042+.039*i),(.827,.009,.011),"alloy")
        for dx in (-.41,0,.41):
            p.block((x+dx,1.476,2.297),(.022,.023,.541),"turret")
        p.block((x,1.475,2.297),(.84,.018,.021),"turret")
        p.rounded((x,1.438,2.842),(.918,.049,.345),"turret",.01)
        p.rounded((x,1.462,2.842),(.778,.022,.239),"panel",.011,cut=.057)
        p.handle((x,1.468,2.824),.152,.047,.009,"armor")
        for j in range(11):
            p.stud((s*.963,1.411,1.386+.156*j),r=.014)
    for z in (1.964,2.635):
        p.pipe((-.958,1.45,z),(.958,1.45,z),.019,"steel",n=12)
        for i in range(6):
            x = -.851+i*.335
            p.pipe((x-.048,1.45,z),(x+.048,1.45,z),.031,"hull")
            p.rounded((x,1.446,z-.055),(.091,.022,.11),"armor",.006)


def bedroll(p):
    """A canvas roll cinched to the rear starboard grab rail, clear of the ejector."""
    def centre(a):
        return Vector((1.451*sin(a),1.923+.026*sin((a-1.812)*4.3),-.209-1.49*cos(a)))

    # Pinch the roll where the two straps compress the cloth against the rail.
    folds = [(1.812,.111),(1.831,.133),(1.863,.136),(1.888,.129),(1.938,.138),
             (1.97,.115),(2.01,.115),(2.04,.132),(2.135,.143),(2.17,.138),
             (2.284,.141),(2.354,.132),(2.39,.115),(2.43,.115),(2.457,.136),
             (2.509,.131),(2.541,.135),(2.56,.106)]
    p.tube([centre(a) for a,r in folds],[r for a,r in folds],"canvas",18)
    p.tube([centre(a)+Vector((sin(a),-.4,-cos(a)))*(.918*r) for a,r in folds],
           .008,"canvas",6)
    for a in (1.99,2.41):
        # Wrap webbing around both the cloth and its supporting steel pipe.
        rot = rotation(y=180-a*180/pi)
        p.tube([centre(t)-rot @ Vector((0,0,.013)) for t in (a-.017,a+.017)],.138,"web",20)
        p.rounded(centre(a)+rot @ Vector((0,0,.123)),(.067,.081,.017),"steel",.006,rot)
        p.block(centre(a)+rot @ Vector((0,0,.133)),(.047,.054,.009),"web",.003,rot)
        p.rounded(centre(a)+rot @ Vector((0,0,.139)),(.056,.013,.011),"alloy",.004,rot)


def turret(m):
    p = m.joint("Turret",PIVOT)
    # Eccentric foundry sections leave a broad rear shoulder and a shallow crown.
    sections = [(1.477,1.233,1.28,-.228),(1.518,1.353,1.363,-.228),
                (1.576,1.375,1.388,-.228),(1.741,1.336,1.361,-.219),
                (1.87,1.266,1.311,-.212),(1.999,1.161,1.212,-.206),
                (2.095,1.071,1.087,-.186),(2.148,.987,.937,-.163),
                (2.191,.871,.779,-.157),(2.223,.624,.54,-.156),
                (2.243,.362,.31,-.162),(2.248,.19,.156,-.162)]
    # Subdivide the exposed belt of the casting for patches of fresh enamel.
    # Paint the faces themselves so the patches follow the rounded shoulders.
    rings = []
    for lower,upper in zip(sections,sections[1:]):
        count = max(1,round((upper[0]-lower[0])/.032))
        for i in range(count):
            rings.append(tuple(a+(b-a)*i/count for a,b in zip(lower,upper)))
    rings.append(sections[-1])
    rim = circle(160)
    layers = [[(a*rx,y,z+b*rz) for a,b in rim] for y,rx,rz,z in rings]
    touchups = {}
    for j,layer in enumerate(layers[:-1]):
        for i,(x,y,z) in enumerate(layer):
            edge = 1+.17*sin(34*z+23*y)+.12*sin(51*x-47*y)
            if (x<0 and ((z+.416)/.341)**2+((y-1.752)/.154)**2<edge or
                x>0 and ((z+.967)/.192)**2+((y-1.882)/.124)**2<edge or
                z>.6 and ((x+.436)/.263)**2+((y-1.818)/.112)**2<edge):
                touchups[j,i] = "repaint"
    p.sweep(layers,"turret",side=touchups)
    p.smooth.extend(range(1,len(p.faces)-1))
    m.hit("Turret",(0,1.862,-.228),(2.74,.771,2.736))
    p = m.joint("Cradle",GUN)
    p.rounded((0,1.796,-1.531),(.52,.444,.318),"armor",.057)
    # Gather the lower half of the flexible cover above the driver's lid.
    folds = [(0,.283),(.29,.284),(.34,.269),(.47,.272),(.54,.232),(.7,.221),
             (.8,.187),(.86,.194),(1,.143)]
    p.sweep([[(a*r,GUN[1]+b*(r if b>0 else min(r,.183)),-1.551-.288*t)
              for a,b in circle(32)] for t,r in folds],"canvas")
    barrel = m.joint("Emitter",TIP)
    barrel.lathe(GUN,TIP,[(0,.138),(.144,.136),(.159,.113),(.57,.094),(.573,.112),
                        (.583,.121),(.736,.121),(.742,.111),(.742,.087),(.95,.078),
                        (.95,.082),(.993,.082),(1,.079),(1,.0575),(.926,.0575)],"hull",40,top="night")
    coax = m.joint("CoaxEmitter",(.401,1.783,-1.711))
    coax.pipe((.401,1.783,-1.43),(.401,1.783,-1.652),.074,"armor",cap="night",n=20)
    coax.pipe((.401,1.783,-1.6),coax.pivot,.026,"alloy",cap="night",n=14)
    p = m.joint("Turret_Detail",PIVOT)
    for x,y,z in (COMMANDER,LOADER):
        p.lathe((x,y-.134,z),(x,y+.065,z),[(0,.371),(.4,.364),(.52,.336),(1,.325)],"armor",32)
        p.ring((x,y+.016,z),.337,.014,"hull",n=32)
        for a,b in circle(14):
            p.stud((x+.344*a,y-.038,z+.344*b),r=.012,tile="steel")
        lid = m.joint(("Commander" if x<0 else "Loader")+"Hatch",(x,y+.08,z+.263))
        lid.lathe((x,y+.057,z),(x,2.395 if x<0 else 2.337,z),
                  [(0,.314),(.178,.32),(.435,.292),(.83,.202),(1,.065)],"turret",36)
        lid.pipe((x-.156,y+.101,z+.268),(x+.156,y+.101,z+.268),.024,"armor",cap="steel")
        for s in SIDES:
            lid.rounded((x+s*.119,y+.101,z+.243),(.046,.065,.132),"armor",.009)
        lid.handle((x,2.362 if x<0 else 2.323,z-.135),.149,.045,.009,"armor")
        p.rounded((x,y+.073,z-.297),(.258,.104,.087),"hull",.016)
        p.block((x,y+.082,z-.341),(.181,.059,.013),"trim",.004,front="glass")
        for s in SIDES:
            p.rounded((x+s*.225,y+.056,z-.26),(.051,.092,.084),"armor",.008)
            p.stud((x+s*.225,y+.098,z-.26),r=.019)
    # Two forward blocks on the ring and two rotating with the commander's lid.
    x,y,z = COMMANDER
    for angle in (-2.016,-.987,.987,2.016):
        a,b = x+sin(angle)*.265,z-cos(angle)*.265
        rot = rotation(y=-angle*180/pi)
        owner = p if b<z else m.parts["CommanderHatch"]
        owner.block((a,2.345,b),(.145,.097,.083),"armor",.015,rot,front="glass")
        owner.rounded((a,2.395,b),(.161,.012,.102),"hull",.005,rot)
    m.parts["CommanderHatch"].pipe((x-.264,2.367,z+.021),(x+.264,2.367,z+.021),.014,"armor")
    # The ejection door lies across the sloping rear of the crown.
    p.rounded((0,2.117,.839),(.51,.048,.369),"armor",.018,rotation(x=27),cut=.062)
    p.rounded((0,2.139,.849),(.449,.045,.296),"panel",.015,rotation(x=27),cut=.042)
    p.pipe((-.206,2.195,.701),(.206,2.195,.701),.023,"armor",cap="steel")
    p.handle((0,2.107,.937),.114,.04,.008,"steel",rotation(x=27))
    for dx in (-.167,.167):
        p.rounded((dx,2.185,.739),(.069,.031,.148),"armor",.006,rotation(x=27))
        p.stud((dx,2.187,.746),(0,.891,.454),.013)
    for sign in SIDES:
        # Two separate lengths of pipe, welded to the casting at their ends.
        for lo,hi in ((.643,1.525),(1.684,2.684)):
            path = []
            for i in range(13):
                angle = lo+(hi-lo)*i/12
                scale = .945 if i in (0,12) else 1.012 if i in (1,11) else 1.025
                path.append((sign*1.306*sin(angle)*scale,1.91+.045*sin(i*pi/12),
                             -.209-1.355*cos(angle)*scale))
            p.tube(path,.016,"hull",8)
            for a,b in ((path[0],path[1]),(path[-1],path[-2])):
                p.pipe(a,Vector(a).lerp(Vector(b),.31),.029,"weld",n=10)
        p.ring((sign*.851,1.959,-1.117),.058,.019,"armor",rotation(z=90),18)
        p.rounded((sign*.851,1.926,-1.117),(.061,.098,.202),"hull",.02,rotation(x=-26))
    bedroll(p)
    # The right-hand lamp is above the coax. The left has the gunner's aperture.
    p.pipe((-.442,1.729,-1.421),(-.442,1.729,-1.563),.084,"armor",cap="night",n=24)
    p.pipe((-.442,1.729,-1.557),(-.442,1.729,-1.567),.047,"glass",n=20)
    p.ring((-.442,1.729,-1.564),.067,.01,"weld",rotation(x=90),n=18)
    p.rounded((-.807,2.116,-.577),(.247,.193,.269),"hull",.042)
    p.block((-.807,2.141,-.717),(.165,.102,.018),"trim",.008,front="glass")
    p.rounded((-.807,2.211,-.614),(.256,.031,.28),"armor",.006)
    # Outboard socket on the cast shoulder, clear of the loader's muzzle.
    p.pipe((-1.115,1.812,-.839),(-1.115,2.06,-.839),.062,"armor",cap="rubber",n=16)
    p.pipe((-1.115,2.051,-.839),(-1.133,2.951,-.91),.013,"alloy",tip=.005,n=8)
    p.tube([(-1.092,1.984,-.819),(-.982,2.03,-.764),(-.915,2.119,-.573),
            (-.826,2.186,-.369),(-.596,2.286,-.268)],.012,"rubber")
    # Mantlet cover lacing follows the rounded casting onto the cheek.
    for s in SIDES:
        path = [(s*.271,1.535,-1.627),(s*.265,1.78,-1.65),(s*.291,1.931,-1.57),
                (s*.336,2.043,-1.342),(s*.237,2.1,-1.195),(0,2.12,-1.211)]
        p.tube(path,.017,"canvas")
        for q in path[1:-1]:
            p.stud(q,(0,.6,-.8),.013,"steel")
    p.rounded((.461,1.966,-1.31),(.388,.034,.291),"armor",.012)
    for dx in (-.088,.088):
        p.bar((.46+dx,1.807,-1.377),(.46+dx,1.955,-1.421),.035,.035,"hull")
    p.lathe((.461,2.183,-1.143),(.461,2.183,-1.551),
            [(0,.104),(.18,.161),(.34,.168),(.93,.168),(.945,.18),(1,.18)],
            "hull",36,top="glass")
    p.ring((.461,2.183,-1.553),.168,.013,"armor",rotation(x=90),32)
    for a,b in circle(8):
        p.stud((.461+.171*a,2.183+.171*b,-1.545),(0,0,-1),.012)
    p.pipe((.46,1.955,-1.337),(.46,2.047,-1.337),.051,"steel")
    p.tube([(.462,2.128,-1.173),(.528,2.042,-1.104),(.739,1.97,-1.134),
            (.734,1.889,-1.279),(.721,1.765,-1.339)],.013,"rubber")
    p.pipe((.664,1.828,-1.313),(.664,1.828,-1.525),.11,"hull",cap="glass",n=20)
    p.ring((.664,1.828,-1.524),.11,.009,"armor",rotation(x=90),18)
    sight = m.joint("Sight",(-.566,2.279,.016))
    sight.rounded((-.566,2.365,-.259),(.204,.153,.144),"armor",.011)
    # Carry the OU-3 ahead of the lid, below the level DShKM's gas tube.
    x,h,z = -.566,2.339,-.355
    sight.lathe((x,h,z),(x,h,z-.228),
                [(0,.062),(.18,.092),(.92,.094),(1,.103)],"hull",24,top="glass")
    sight.ring((x,h,z-.230),.099,.009,"steel",rotation(x=90),24)
    for dx in (-.097,.097):
        sight.bar((x+dx,2.329,-.279),(x+dx,h-.005,z-.084),.019,.043,"armor")
    sight.tube([(x-.025,h-.009,z-.028),(-.681,2.336,-.374),(-.708,2.323,-.273),
                (-.725,2.28,-.228)],.009,"rubber")


def loader_gun(m):
    x,y,z = LOADER
    post = m.joint("LoaderTurret",(x,y,z))
    post.ring((x,2.271,z),.333,.017,"steel",n=32)
    post.bar((x,2.273,z-.332),(x,2.312,z-.441),.097,.056,"armor")
    # Rake the pintle forward from the rotating ring to the trunnions.
    foot = Vector((x,2.296,z-.44))
    h,z = y+.411,z-.410
    head = Vector((x,h-.114,z-.326))
    post.pipe(foot,head,.041,"armor",n=16)
    post.pipe(foot.lerp(head,.71),foot.lerp(head,.89),.058,"hull",cap="hub",n=16)
    cradle = m.joint("LoaderCradle",(x,h,z-.326))
    cradle.rounded((x,h-.047,z-.3),(.147,.134,.374),"alloy",.008)
    cradle.rounded((x-.126,h-.15,z-.329),(.235,.035,.347),"alloy",.007)
    cradle.bar((x-.024,h-.147,z-.329),(x-.024,h-.059,z-.329),.054,.165,"alloy")
    gun = m.joint("LoaderEmitter",(x,h,z-1.405))
    gun.rounded((x,h+.008,z-.205),(.124,.162,.641),"coal",.011)
    gun.rounded((x,h+.091,z-.226),(.154,.071,.285),"alloy",.009)
    for s in SIDES:
        post.bar(head,(x+s*.094,h+.002,z-.326),.043,.056,"armor")
        post.pipe((x+s*.077,h,z-.326),(x+s*.123,h,z-.326),.039,"alloy",cap="steel")
        gun.bar((x+s*.039,h+.014,z+.086),(x+s*.092,h+.003,z+.188),.021,.031,"steel")
        gun.pipe((x+s*.092,h-.068,z+.188),(x+s*.092,h+.088,z+.188),.021,"rubber",n=10)
        gun.block((x+s*.062,h+.023,z-.153),(.021,.071,.242),"alloy",.005)
        gun.stud((x+s*.069,h+.033,z-.134),(s,0,0),.014,"steel")
    # Finned jacket, under-barrel tube, slotted brake and raised sight frame.
    gun.pipe((x,h,z-.48),(x,h,z-1.337),.027,"alloy",tip=.021,n=18)
    gun.pipe((x,h-.058,z-.441),(x,h-.058,z-.951),.022,"alloy",n=12)
    for i in range(18):
        q = z-.523-i*.024
        gun.pipe((x,h,q),(x,h,q-.012),.035,"coal",n=12)
    gun.lathe((x,h,z-1.293),gun.pivot,[(0,.021),(.18,.043),(.87,.046),
              (1,.038),(1,.011),(.72,.011)],"alloy",18,top="night")
    for dx in (-.043,.043):
        gun.rounded((x+dx,h,z-1.355),(.006,.036,.042),"night",.002)
    gun.rounded((x,h+.05,z-1.006),(.029,.121,.043),"coal",.005)
    gun.ring((x,h+.119,z-1.006),.022,.006,"alloy",rotation(x=90),12)
    gun.bar((x,h+.097,z-.232),(x+.071,h+.19,z-.196),.021,.037,"steel")
    gun.rounded((x+.071,h+.224,z-.196),(.095,.086,.093),"armor",.008)
    gun.block((x+.071,h+.228,z-.247),(.068,.063,.012),"alloy",.004,front="glass")
    cradle.rounded((x-.174,h-.052,z-.329),(.169,.192,.33),"olive",.018)
    cradle.rounded((x-.174,h+.048,z-.329),(.19,.035,.347),"web",.009)
    cradle.handle((x-.174,h+.064,z-.342),.104,.026,.008,"steel",rotation(y=90))
    cradle.block((x-.104,h+.078,z-.294),(.14,.012,.066),"alloy",rot=rotation(z=17))
    for i in range(6):
        u = x-.156+.018*i
        cradle.pipe((u,h+.069+i*.0054,z-.234),(u,h+.069+i*.0054,z-.354),.009,"steel",n=8)


def t62():
    # Keep the weathered olive casting and exposed deck separate from the hull enamel.
    m = Assembly("FreeTank",dict(hull="394b32",armor="2c3b28",panel="505334",
                                repaint="353c27",salvage="6a6544",weld="38472d",hub="425233",
                                canvas="766443",web="41402b",grip="36472e",turret="44472e"))
    hull(m)
    turret(m)
    loader_gun(m)
    m.well = ((LOADER[0],LOADER[1]+.065,LOADER[2]),.279,("_Turret","_Turret_Detail"))
    fittings(m)
    engine_deck(m)
    for tag,seat in dict(Driver=(-.603,.928,-1.761),Commander=(-.566,1.566,.016),
                         Gunner=(-.531,1.195,-.728),Loader=(.562,1.266,.056)).items():
        m.joint("Seat"+tag,seat)
    breach(m,(.238,1.48,2.161),.565)
    debris(m,1.601,3.16)
    for tag in ("Emitter","CoaxEmitter","LoaderEmitter"):
        part = m.parts[tag]
        assert abs(min(v[2] for v in part.verts)-part.pivot.z)<.0001, tag
    assert abs(max(abs(v[0]) for v in m.body.verts)-1.65)<.001
    assert abs(min(v[2] for v in m.body.verts)-BOW)<.001
    assert abs(max(v[1] for v in m.parts["Turret"].verts)-2.248)<.001
    return m


def master():
    # Finish coordinates use Blender axes, with +Y towards the bow.
    t62().build(broken=.8,dust=.84,service=1.,wear=[((x,-z,y+.09),(2.32,2.32,6.)) for x,y,z in (LOADER,COMMANDER)]+
                     [((-.603,1.769,1.493),(2.66,2.63,7.)),((-1.44,.64,1.23),(5.,1.7,6.))],
                fuel=[(1.329,-z,1.458) for z,_ in FUEL],
                exhaust=((-1.619,-1.463,1.313),(2.1,2.6,2.01)),muzzle=-TIP[2])
