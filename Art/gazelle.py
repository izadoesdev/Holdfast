"""SA 342 Gazelle, four tube fit, original metre-scale surfaces.

Airframe stations from Aérospatiale, SA 341 G RFM, Appendix D, fig 1:
https://uniforce-sog.org/wp-content/uploads/2024/07/0001708-eurocopter_sa341g_rfm_rev_02_1995-1.pdf#page=156
Confirmed SA 342 envelope and load, French Army:
https://www.terre.defense.gouv.fr/alat/nos-helicopteres/gazelle
The French M's APX M397 sight is a proxy for the Syrian aircraft's roof sight.
https://archives.defense.gouv.fr/content/download/170866/1843269/hot%20gazelle.pdf
SA 341 family main and fan blade chords:
https://www.heli-archive.ch/en/helicopters/in-depth-articles/sa-341g-gazelle
https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/252
Photo stations and finish references, including the captured airframe and a Syrian shelter:
https://www.aviationmuseum.eu/World/Middle-East/Israel/Hatzerim_AFB/Israel/SA342L_Merkava_907.jpg
https://static.srpcdigital.com/2025-01/907143.jpeg
https://www.terre.defense.gouv.fr/sites/default/files/alat/20160309_gazelle_JeanBaptisteTalone.jpg
"""
from math import ceil, cos, pi, radians, sin, sqrt

from armour import Loss, SIDES, Vector, circle, rotation
from apache import foil, seam, shell
from blackhawk import panel, pane
from skidcraft import aircraft, broken_roots, damage, finish, pilots, skids, spar  # wrecks.py takes damage from here

RADIUS = 10.50/2
END = 11.972-RADIUS
NOSE = END-9.533
SHIFT = Vector((0,0,-(NOSE+END)/2))
MAIN = Vector((0,2.69,0))
TAIL = Vector((0,1.595,5.872))
FAN = .695/2
HINGE = .429
ANGLES = (90,210,330)


def bubble(m):
    # The nose is one continuous transparent bow. The keel, roof, seal and
    # narrow instrument spine wrap its actual sections instead of covering it.
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    bow = []
    for ang in (4,12,22,33,45,58,71,82,90):
        t = radians(ang)
        z = -1.949+(NOSE+1.949)*cos(t)
        y = 1.119-.155*cos(t)
        bow.append((z,0,.70*sin(t),y-.743*sin(t),y+.743*sin(t)))
    rings = shell(g,bow,"glass",.807)
    # Open the back of the windscreen to the cabin.
    del g.uvs[-len(g.faces.pop()):]
    g.finishes.pop()
    seam(p,rings[-1],.022)
    spine = [row[6] for row in rings[::-1]]+[row[18] for row in rings]
    p.tube(spine,.029,"hull",10)
    d.tube([v+Vector((0,0,-.013)) for v in spine],.012,"seal",7)
    # Raised instrument fairing between the pilot's footwells.
    for s in SIDES:
        line = [v+Vector((s*w,0,-.009)) for v,w in zip(spine[4:12],(.077,.093,.106,.111,.112,.111,.108,.083))]
        p.tube(line,.014,"panel")
        d.tube([v+Vector((s*.045,.014,-.027)) for v in spine[10:16]],.008,"trim")
        d.pipe(spine[14]+Vector((s*.031,0,0)),spine[14]+Vector((s*.056,.013,-.017)),.011,"alloy")
        d.tube([v+Vector((s*.022,.008,-.008)) for v in spine[11:17]],.006,"steel")
    p.rounded((0,.941,-2.782),(.214,.391,.049),"trim",.021,rotation(x=-5))
    d.rounded((0,1.022,-2.814),(.164,.158,.016),"seal",.006,rotation(x=-5))
    d.pipe((0,.853,-2.803),(0,.853,-2.829),.049,"alloy",cap="lamp",n=16)
    for s in SIDES:
        d.stud((s*.084,1.119,-2.829),(0,0,-1),.007,"steel")
    d.pipe((0,.512,-2.441),(0,.308,-2.55),.011,"alloy",tip=.004)
    # Solid floor and roof run back into the fuel cell behind the seats.
    shell(p,[(-2.398,0,.23,.465,.496),(-2.178,0,.436,.371,.537),
             (-1.949,0,.599,.33,.549),(-1.419,0,.676,.303,.551),
             (-.81,0,.685,.291,.55),(-.282,0,.651,.302,.549)],"hull",.53)
    shell(p,[(-2.215,0,.172,1.722,1.772),(-2.109,0,.301,1.734,1.814),
             (-1.949,0,.421,1.734,1.862),
             (-1.117,0,.548,1.723,1.891),(-.24,0,.518,1.705,1.884)],"panel",.53)
    shell(d,[(-2.233,0,.268,.486,.513),(-2.117,0,.409,.493,.533),
             (-1.949,0,.505,.497,.545),(-1.419,0,.596,.497,.545),
             (-.481,0,.596,.497,.545)],"trim",.47)
    for s,role in ((1,"Pilot"),(-1,"Gunner")):
        def pt(x,y,z):
            return Vector((s*x,y,z))
        # The hinges are on the windshield post. A positive angle opens either side outwards.
        axis = [pt(.676,y,-1.939) for y in (.717,1.433)][::s]
        door = m.joint("Door"+role,axis[0])
        glass = m.joint(role+"_Glass",axis[0])
        m.joint("Door"+role+"End",axis[1])
        for a in axis:
            d.pipe(a-Vector((0,.051,0)),a+Vector((0,.051,0)),.026,"alloy",cap="trim")
        nose = [rings[-1][(j if s>0 else 12-j)%24] for j in range(-5,6)]
        # The cheeks taper from the rounded windshield into the nearly flat half-doors.
        post = [pt(x,v.y,-1.914) for x,v in zip((.28,.452,.593,.652,.67,.681,.667,.631,.555,.424,.26),nose)]
        for a,b,c,e in zip(nose,nose[1:],post[1:],post):
            panel(p,[a,b,c,e],(s,0,-.4),"hull",.014)
        lower = [pt(.636,.569,-1.914),pt(.677,.565,-.975),pt(.698,1.126,-.936),pt(.688,1.126,-1.914)]
        upper = [lower[-1],lower[-2],pt(.641,1.559,-.935),pt(.619,1.583,-1.893)]
        brow = [upper[-1],upper[-2],pt(.493,1.757,-.95),pt(.425,1.738,-1.918)]
        for outline in (lower,upper,brow):
            pane(door,glass,outline,(s,.15,0))
        for f in (.28,.67):
            door.pipe(upper[0].lerp(upper[1],f),upper[3].lerp(upper[2],f),.011,"silver")
        door.tube([pt(.701,1.143,-1.164),pt(.746,1.144,-1.147),
                   pt(.746,1.144,-1.019),pt(.699,1.143,-1.005)],.013,"trim",8)
        # Fixed rear quarter window, hatch, latch and sill.
        p.pipe(pt(.671,.508,-.911),pt(.615,1.709,-.911),.037,"sand",n=12)
        panel(p,[pt(.657,.532,-.894),pt(.667,.524,-.372),pt(.694,1.12,-.372),
                 pt(.681,1.12,-.894)],(s,0,0),"panel")
        pane(p,g,[pt(.681,1.12,-.894),pt(.694,1.12,-.372),pt(.593,1.701,-.362),
                  pt(.621,1.696,-.894)],(s,.18,0))
        panel(p,[pt(.494,1.757,-.95),pt(.621,1.696,-.894),pt(.593,1.701,-.362),
                 pt(.495,1.812,-.321)],(s,.6,0),"sand")
        d.rounded(pt(.692,.915,-.788),(.027,.104,.046),"trim",.01)
        d.tube([pt(.684,.536,-1.937),pt(.697,.502,-.925),pt(.653,.503,-.389)],.013,"join")
        for j in range(13):
            d.stud(pt(.684,.523,-1.92+j*.121),(s,0,0),.006,"alloy")
    pilots(m,.327,.801,-1.312,"Gunner")
    # Day sight, with the optical head turning separately from the roof flange.
    center = Vector((-.217,1.99,-1.405))
    p.pipe((-.217,1.818,-1.405),center,.176,"armor",tip=.146,n=28)
    d.ring((-.217,1.911,-1.405),.157,.009,"alloy",n=24)
    q = m.joint("Gimbal",center)
    q.rounded(center,(.387,.217,.367),"armor",.035)
    q.rounded((-.217,2.071,-1.417),(.408,.079,.336),"panel",.022)
    for x,r in ((-.303,.066),(-.132,.043)):
        q.pipe((x,1.995,-1.569),(x,1.995,-1.615),r+.013,"seal",cap="optic",n=24)
        q.ring((x,1.995,-1.616),r,.006,"steel",rotation(x=90),20)


def coachwork(m):
    p,d = m.body,m.parts["Detail"]
    # Keep the skin joints at their stations. Paint crosses the joints.
    frames = [(-.401,0,.685,.32,1.845),(-.151,0,.699,.302,1.844),(.196,0,.691,.345,1.842),
              (.552,0,.638,.415,1.796),(.81,0,.577,.543,1.717),(1.12,0,.474,.668,1.659),
              (1.445,0,.396,.783,1.626),(1.814,0,.339,.884,1.598),(2.312,0,.296,.96,1.581),
              (2.966,0,.258,1.056,1.592),(3.706,0,.224,1.145,1.602),(4.461,0,.184,1.224,1.606),
              (5.055,0,.151,1.303,1.641),(5.483,0,.138,1.336,1.678)]
    rings = shell(p,frames,"hull",.818)
    for i in (1,4,6,9,12):
        seam(d,rings[i],.004)
        for j in range(0,24,2):
            d.stud(rings[i][j],(cos(j*pi/12),-sin(j*pi/12),0),.006,"alloy")
    for s in SIDES:
        d.rounded((s*.69,1.184,-.122),(.029,.126,.214),"armor",.012)
        for z in range(6):
            d.block((s*.707,1.184,-.199+z*.03),(.009,.102,.012),"night")
        d.pipe((s*.604,.932,.533),(s*.672,.932,.533),.154,"trim",cap="seal",n=24)
        d.pipe((s*.672,.932,.533),(s*.688,.932,.533),.079,"alloy",cap="night",n=20)
        d.tube([(s*.611,.466,-.211),(s*.718,.405,-.196),(s*.717,.406,.131),
                (s*.585,.482,.153)],.013,"alloy",7)
    # Exposed drive shaft, bearing pedestals, protective fairing and ventral aerials.
    def drive(z):
        return Vector((0,1.656+.014*(z-2),z))
    p.pipe(drive(1.605),drive(5.534),.029,"steel",n=14)
    for z in (1.993,2.862,3.827,4.678,5.135):
        at = drive(z)
        d.rounded(at-Vector((0,.061,0)),(.122,.116,.113),"trim",.018)
        d.pipe(at-Vector((0,0,.036)),at+Vector((0,0,.036)),.051,"alloy",cap="trim",n=12)
    shell(p,[(4.803,0,.08,1.58,1.674),(5.03,0,.096,1.553,1.746),
             (5.456,0,.122,1.547,1.764)],"hull")
    for z,y in ((1.415,.841),(3.498,1.181)):
        p.hull([(y-.31,.028,.149,.009,0,z+.034),(y,.05,.217,.014,0,z)],"trim")


def turbine(m):
    p,d = m.body,m.parts["Detail"]
    shell(p,[(-.615,0,.114,1.811,2.04),(-.564,0,.239,1.787,2.147),
             (-.452,0,.281,1.735,2.203),(.234,0,.317,1.746,2.183),
             (.573,0,.294,1.757,2.14)],"hull",.53)
    # Single Astazou behind the mast. Rounded intake lip, radial screen and
    # asymmetric jet pipe with a recessed throat.
    shell(p,[(.425,0,.421,1.752,2.212),(.482,0,.512,1.697,2.394),
             (.591,0,.507,1.654,2.452),(.724,0,.40,1.658,2.322)],"hull",.731)
    shell(p,[(.673,0,.319,1.694,2.218),(.776,0,.344,1.654,2.249),
             (1.187,0,.367,1.615,2.251),(1.528,0,.343,1.587,2.194),
             (1.632,0,.272,1.586,2.151)],"sand",.744)
    p.pipe((0,2.03,.451),(0,2.03,.418),.344,"alloy",cap="night",n=32)
    d.ring((0,2.03,.414),.337,.019,"armor",rotation(x=90),36)
    for i in range(-11,12):
        x = .028*i
        dy = sqrt(.329**2-x*x)
        d.pipe((x,2.03-dy,.409),(x,2.03+dy,.409),.003,"alloy",n=5)
    p.pipe((0,2.02,.074),(0,2.032,.448),.144,"armor",tip=.194,n=20)
    for s in SIDES:
        d.pipe((s*.278,1.823,.372),(s*.392,1.845,.629),.024,"trim")
        d.tube([(s*.296,1.811,.479),(s*.407,1.815,.621),(s*.422,1.862,.722),
                (s*.368,1.859,1.067)],.016,"alloy")
        d.pipe((s*.332,1.959,1.237),(s*.378,1.959,1.237),.044,"trim",cap="night")
        d.tube([(s*.322,1.739,1.28),(s*.353,1.954,1.292),
                (s*.291,2.127,1.326),(s*.18,2.208,1.378)],.006,"join")
        for i in range(8):
            d.stud((s*.344,1.847,.832+.053*i),(s,0,0),.008,"steel")
    a,b = Vector((-.045,1.942,1.51)),Vector((-.157,2.037,2.116))
    p.lathe(a,b,[(0,.204),(.25,.189),(.32,.164),(.358,.154),
                 (.88,.154),(.959,.15),(1,.157)],"alloy",28,top="soot")
    p.pipe(b,b+(b-a)*.028,.142,"steel",cap="night",n=32)
    d.pipe(a.lerp(b,.436),a.lerp(b,.492),.161,"steel",n=28)
    d.rounded((0,2.249,1.137),(.126,.028,.166),"armor",.011)


def fenestron(m):
    p,d = m.body,m.parts["Detail"]
    # Aft, height from fan centre and half-thickness. The shelter photograph
    # shows a single fin, duct and keel, with a short light on the trailing edge.
    outline = [Vector((w,y,z)) for z,y,w in (
        (.78,1.53,.017),(.32,1.52,.034),(.24,1.49,.037),(-.52,.36,.102),
        (-.75,-.10,.124),(-.53,-.48,.072),(-.34,-.56,.059),(-.10,-.80,.031),
        (.12,-.77,.034),(.34,-.45,.058),(.64,-.24,.038),(.745,-.111,.026),
        (.76,.03,.024),(.55,.48,.026))]
    edge = []
    for a,b in zip(outline,outline[1:]+outline[:1]):
        count = ceil((b-a).length/.072)
        edge.extend(a.lerp(b,j/count) for j in range(count))
    # Follow each ray from the throat to the outer skin. The rolled lips
    # and the taper of the fin share vertices all the way around the bore.
    rays = [Vector((0,v.y,v.z)).normalized() for v in edge]
    def skin(s):
        rows = [[Vector((s*x,0,0))+r*ray for ray in rays] for x,r in (
            (.074 if s>0 else .055,.354),(.117,.36),(.141,.384),(.147,.409),(.144,.441))]
        rim = [Vector((s*v.x,v.y,v.z)) for v in edge]
        rows.append([a.lerp(b,.84)+Vector((s*.022,0,0)) for a,b in zip(rows[-1],rim)])
        return rows+[rim]
    rings = skin(-1)+skin(1)[::-1]
    start = len(p.faces)
    n = len(edge)
    for row in rings:
        p.verts.extend(TAIL+v for v in row)
    base = len(p.verts)-len(rings)*n
    for i in range(len(rings)):
        for j in range(n):
            a = base+i*n
            b = base+(i+1)%len(rings)*n
            k = (j+1)%n
            p.face((a+j,b+j,b+k,a+k),"trim" if i<2 or i>=len(rings)-3 else "hull")
    p.smooth.extend(range(start,len(p.faces)))
    p.pipe((0,1.613,6.589),(0,1.613,END),.028,"alloy",tip=.017,cap="lamp",n=12)
    p.pipe((0,3.097,6.429),(0,3.154,6.429),.045,"seal",n=14)
    p.pipe((0,3.149,6.429),(0,3.192,6.429),.034,"red",tip=.026,n=16)
    m.joint("TailLight",(0,3.192,6.429))
    for s in SIDES:
        d.ring(TAIL+Vector((s*.145,0,0)),.437,.004,"join",rotation(z=90),48)
        for a,b in circle(18):
            d.stud(TAIL+Vector((s*.146,.428*a,.428*b)),(s,0,0),.005,"alloy")
    # Fixed right-side drive bearing with transverse brace. Leave 7 mm
    # radial clearance to the moving fan at the duct throat.
    p.pipe(TAIL+Vector((.102,0,-.482)),TAIL+Vector((.102,0,0)),.045,"armor",n=16)
    p.pipe(TAIL+Vector((.058,0,0)),TAIL+Vector((.145,0,0)),.109,"trim",cap="steel",n=20)
    q = m.joint("TailRotor",TAIL)
    m.joint("TailAxis",TAIL-Vector((1,0,0)))
    q.lathe(TAIL-Vector((.126,0,0)),TAIL+Vector((.059,0,0)),
            [(0,.045),(.19,.103),(.37,.124),(.92,.128),(1,.104)],"alloy",24,top="trim")
    for i in range(13):
        turn = rotation(x=360*i/13)
        def loc(x,y,z):
            return TAIL+turn@Vector((x,y,z))
        q.pipe(loc(0,.105,0),loc(0,.154,0),.012,"steel")
        rows = []
        for radius,twist in ((.131,27),(.173,23),(.274,18),(FAN,14.5)):
            rows.append([TAIL+turn@(Vector((0,radius,0))+rotation(y=twist)@Vector((x,0,z)))
                         for x,z in ((-.003,-.016),(.001,-.0195),(.003,-.011),
                                     (.001,.0195),(-.001,.0195),(-.003,.006))])
        q.sweep(rows,"alloy","silver",side={(j,1):"steel" for j in range(3)})
    for s in SIDES:
        foil(p,[(.099,1.421,4.214,4.878,.105),(.879,1.419,4.245,4.824,.066),
                (.983,1.419,4.263,4.811,.047)],s,"hull")
        p.hull([(.977,.023,.322,.008,.983*s,4.626),(1.389,.042,.592,.016,.983*s,4.548),
                (1.732,.031,.388,.013,.983*s,4.545)],"sand")
        d.pipe((s*.972,1.437,4.682),(s*1.008,1.437,4.682),.024,"trim",
               cap="red" if s<0 else "nav",n=10)


def rotor(m):
    hub = m.joint("Rotor",MAIN)
    d = m.joint("Rotor_Detail",MAIN)
    p = m.body
    p.lathe((0,2.141,0),(0,2.645,0),[(0,.121),(.17,.108),(.42,.068),(.63,.052),
            (.848,.052),(.914,.079),(1,.087)],"alloy",26)
    hub.lathe((0,2.418,0),(0,2.508,0),[(0,.093),(.223,.138),(.733,.142),(1,.087)],"steel",24)
    hub.lathe((0,2.593,0),(0,2.785,0),[(0,.083),(.317,.144),(.727,.139),
              (.843,.111),(1,.071)],"trim",24,top="alloy")
    for i,a in enumerate(ANGLES):
        frame = rotation(y=a)
        def at(x,y=0,z=0):
            return MAIN+frame@Vector((x,y,z))
        # Star arms and two opposed retention bolts per blade.
        hub.bar(at(.108),at(.461),.123,.077,"alloy",.013)
        hub.pipe(at(.324,-.008),at(.497,-.008),.058,"steel",tip=.048,n=16)
        for z in (-.049,.049):
            d.pipe(at(.302,-.055,z),at(.302,.058,z),.013,"steel",cap="trim",n=8)
        hub.pipe(at(.182,0,-.116),at(.182,0,.116),.035,"trim",n=12)
        p.pipe(at(.131,-.542),at(.107,-.239),.013,"steel",n=8)
        d.pipe(at(.111,-.208,.066),at(.267,-.024,.106),.014,"steel",n=8)
        d.pipe(at(.235,-.016,.091),at(.424,-.038,.068),.012,"alloy",n=8)
        d.tube([at(.131,.061),at(.197,.091),at(.392,.091),at(.493,.014)],.007,"seal")
        spar(m,MAIN,i,a,HINGE,RADIUS,.30,.252,6+20/60,True)


def launchers(m):
    p,d = m.body,m.parts["Detail"]
    for s,side in zip(SIDES,"LR"):
        x,y,z = s*1.294,1.031,-.791
        m.joint("Missile"+side+"Cradle",(x,y,.143))
        m.joint("Missile"+side,(x,y,z))
        p.pipe((s*.587,1.085,.143),(s*.884,1.085,.143),.078,"alloy",n=20)
        p.bar((s*.84,1.085,.143),(s*1.128,.893,.143),.114,.076,"armor",.014)
        p.pipe((s*.622,1.085,.143),(s*.751,1.085,.143),.128,"hull",cap="armor",n=20)
        p.bar((s*.608,.812,.386),(s*1.231,.901,.307),.066,.048,"trim")
        p.rounded((s*1.27,.894,.101),(.689,.067,.842),"armor",.022)
        d.tube([(s*.682,1.149,.248),(s*.859,1.143,.201),
                (s*1.062,.953,.221),(x,.943,.333)],.014,"seal")
        for slot in range(2):
            u = x+s*(slot-.5)*.314
            # The canisters and tie straps remain on the rack after launch.
            p.lathe((u,y,z),(u,y,.811),[(0,.121),(.027,.125),(.049,.114),(.916,.114),
                    (.953,.125),(.972,.125),(1,.114)],"store",24,top="trim")
            p.pipe((u,y,z+.005),(u,y,z-.007),.105,"seal",cap="night",n=24)
            cap = m.joint("Store"+str(2*slot+int(s>0)),(u,y,z-.025))
            cap.lathe((u,y,z-.009),(u,y,z-.027),[(0,.108),(.54,.105),(1,.071)],
                      "olive",20,top="trim")
            cap.pipe((u,y,z-.026),(u,y,z-.034),.026,"steel",cap="alloy",n=16)
            for k in (-.692,-.273,.341,.737):
                d.pipe((u,y,k),(u,y,k+.027),.119,"trim",n=24)
            for k in (-.255,.356):
                d.rounded((u,.925,k),(.151,.048,.108),"alloy",.013)
                d.pipe((u,.904,k-.053),(u,.904,k+.053),.028,"trim",n=10)
            for j,w in enumerate((.091,.054,.076)):
                d.block((u+s*.115,1.054-j*.014,-.481),(.004,.006,w),"ivory")


def gazelle():
    m = aircraft("Gazelle",dict(hull="62796d",sand="a18d6b",armor="625548",panel="7f8064",
                 trim="494b3e",store="53553d"),(.666,.412,1.764,2),
                 dict(hull="7b8e81",sand="b59f7b",armor="786a58",panel="909076"))
    m.camo = (m.paint["sand"],m.paint["armor"],m.paint["hull"])
    bubble(m)
    coachwork(m)
    turbine(m)
    fenestron(m)
    rotor(m)
    skids(m,2.04-.078,.078,-2.173,.857,(-1.138,.417),.622,.532,"sand")
    launchers(m)
    assert abs(max(v.y for v in m.body.verts)-3.192)<.001
    return finish(m,SHIFT,((0,1.106,-.737),(1.398,1.512,3.957)),
                  ((0,1.981,1.006),(.813,.72,1.437)),((.063,2.222,1.106),.19),(1.04,2.57))


LOSSES = {"Gazelle": Loss(((0,-SHIFT.z-1.11,2.022),(0,1.29-SHIFT.z,.896),None),
    limit=(1.624,4.811))}


def deck(name,far,stopped):
    return broken_roots(MAIN+SHIFT,ANGLES,HINGE,stopped)


def master():
    gazelle().build(dust=.26,service=.78,
        wear=[((s*.632,1.334-SHIFT.z,.55),(4.13,1.31,8.79)) for s in SIDES],
        exhaust=((-.151,-(2.115+SHIFT.z),2.037),(.688,2.05,2.31)))
