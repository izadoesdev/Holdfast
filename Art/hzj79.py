"""Rebel HZJ79 single cab. Field-fitted DShK and folding passenger benches.

Toyota's export envelope and the 3.18 m single-cab wheelbase, 7.50R16 tyres
https://toyota-gib.com/en/models/land-cruiser-70.html
https://globalautomotive.dk/wp-content/uploads/2016/08/Toyota_Land_Cruiser_HZJ79_Pickup_SC_DSL_42D_Snorkel_O-HZJ79L-TJMRSV.pdf
Three projections, 1.515 / 1.420 m track and 2.23 m cargo box
https://getoutlines.com/blueprints/car/toyota/hzj79_clearance.jpg
https://pressroom.toyota.com.au/PressRelease?pr-code=4863af45-1948-40ab-bc77-b3b4fdf00d84
https://itemscatalogue.redcross.int/detail.aspx?from=kit&itemcode=TTOYLCPUH79L
Cab, broadside profile, tray and period conversions. Bed fittings vary by truck.
https://img.autotrader.co.za/45786764/Crop800x600
https://i.obozrevatel.com/gallery/2011/11/30/181976.jpg
https://www.importomiauto.com/pics/3332/import-export-toyota-land-cruiser-79-3332-354344.jpg
https://1.bp.blogspot.com/-ZYqCoogmpg4/TY92GALz_rI/AAAAAAAADHs/NNCLe3ZaOQc/s1600/IMG_7129.jpg
https://f.ptcdn.info/018/054/000/oxe8jzm5syEb315R2g7-o.jpg
https://cdn.legendmotorsglobal.com/uploads/2026-TOYOTA-LC79-SingleCab-6-595442-compressed.jpg
https://weaponsystems.net/system/744-DShK
https://www.imfdb.org/images/thumb/9/9c/DShK_post-1943.jpg/1000px-DShK_post-1943.jpg
"""
from math import cos, sin, pi, tau

from armour import Assembly, Plate, SIDES, Vector, breach, circle, debris, rotation, stencil
from mesh import octagon


# Metres, z=0 halfway between axles. Includes rear tow fitting, excludes mirrors.
AXLES = ((-1.59,.7575),(1.59,.71))
RADIUS = .405
NOSE,TAIL = -2.45,2.82
FLOOR = .806
# The field nest also uses the unmounted DShK and its grip positions.
DSHK = (0,2.197,1.468)
TIP = (0,DSHK[1],DSHK[2]-1.07)
RING = (0,1.914,1.450)
GUN = (0,DSHK[1],1.400)
PAINT = dict(hull="c6ad86",panel="b7a07c",armor="8d785a",weld="948163",hub="979484",
             grip="524e43",canvas="6e6048",web="48412f",salvage="656041",repaint="a5916c",
             vinyl="3a352c",seat="706455",lens="b4ae96",reflector="d4cbae")


def section(p,s,inner,outer,zy,tile):
    """Extrude a side elevation, following its lower edge towards the rear."""
    p.sweep([[(x,y,z) for z,y in zy] for x in sorted((s*inner,s*outer))],tile)


def wheel(p,s,centre,spare=False):
    """Five-stud pressed steel rim with dished centre and split shoulder blocks."""
    x,y,z = centre
    def axle(t):
        return (x+s*t,y,z)
    p.lathe(axle(-.104),axle(.104),[(0,.231),(.012,.316),(.046,.362),(.117,.392),
            (.883,.392),(.954,.362),(.988,.316),(1,.262),(.98,.232),(.901,.206)],
            "rubber",52)
    for radius in (.249,.331,.35):
        p.ring(axle(.101 if radius<.34 else .096),radius,.004,"rubber",rotation(z=90),48)
    # Alternate pitch breaks on the shoulders, with the highest point exactly
    # on the tyre rolling radius for the game's steering and ground contact.
    for j in range(48):
        for half in SIDES:
            for shoulder in (False,True):
                turn = (j+(.49 if half>0 else 0)+(.27 if shoulder else 0))*tau/48
                offsets = (.042,.089) if shoulder else (.004,.039)
                sections = []
                for d in sorted(half*t for t in offsets):
                    a = turn+(.377 if shoulder else -.436)*abs(d)
                    peak = RADIUS-.008 if abs(d)>.08 else RADIUS
                    sections.append([(x+d,y+r*cos(a+da),z+r*sin(a+da)) for r,da in
                                    ((.377,-.056),(.377,.056),(peak,.047),(peak,-.047))])
                p.sweep(sections,"rubber")
    p.lathe(axle(.059),axle(.106),[(0,.218),(.82,.224),(.924,.221),(.98,.208),
             (.94,.198),(.351,.183),(.229,.171),(.467,.113),(.86,.089),(1,.069)],"hub",40)
    p.ring(axle(.099),.219,.007,"hub",rotation(z=90),40)
    for a,b in circle(5):
        u,v = y+.146*a,z+.146*b
        p.pipe((x+s*.067,u,v),(x+s*.084,u,v),.036,"steel",tip=.031,cap="coal",n=14)
        p.pipe((x+s*.093,y+.074*a,z+.074*b),(x+s*.118,y+.074*a,z+.074*b),.014,"silver",n=6)
    p.pipe(axle(.092),axle(.116 if spare else .142),.057,"trim",cap="alloy",n=18)
    p.pipe(axle(.111 if spare else .14),axle(.122 if spare else .151),.038,"alloy",cap="steel",n=14)


def running_gear(m):
    p = m.body
    for s in SIDES:
        p.block((s*.353,.501,.124),(.092,.138,4.019),"alloy",.012)
        p.bar((s*.353,.5,-1.873),(s*.353,.647,-2.323),.085,.087,"alloy")
        p.bar((s*.353,.5,2.088),(s*.353,.616,2.651),.087,.096,"alloy")
    for i,(z,gauge) in enumerate(AXLES):
        p.pipe((-gauge,RADIUS,z),(gauge,RADIUS,z),.063,"alloy",n=18)
        for s in SIDES:
            hub = (s*gauge,RADIUS,z)
            wheel(m.joint(f"Wheel{int(s>0)}{i}",hub),s,hub)
    for s,tag in zip(SIDES,"LR"):
        m.hit("Track"+tag,(s*.736,RADIUS,0),(.206,2*RADIUS,3.98))


def suspension(m):
    p = m.parts["Detail"]
    for i,(z,gauge) in enumerate(AXLES):
        x = .172 if i==0 else -.029
        p.bulb((x,RADIUS,z),(.177,.159,.144),"alloy",20,10)
        p.pipe((x,RADIUS,z-.078),(x,RADIUS,z-.153),.11,"coal",cap="alloy",n=18)
        for a,b in circle(8):
            p.stud((x+.087*a,RADIUS+.087*b,z-.151),(0,0,-1),.012,"steel")
        for s in SIDES:
            p.pipe((s*.354,.461,z),(s*.373,.761,z),.045,"trim",n=12)
            p.pipe((s*.366,.654,z),(s*.366,.767,z),.063,"steel")
            if i==0:
                # Coil springs in front, longitudinal leaf packs at the back.
                p.tube([(s*.353+.071*cos(t*.485),.432+t*.0047,z+.071*sin(t*.485))
                        for t in range(66)],.013,"steel")
            else:
                for j in range(4):
                    span = .755-j*.093
                    path = [(s*.404,.433+.017*j+.111*(k/4)**2,z+span*k/4) for k in range(-4,5)]
                    for a,b in zip(path,path[1:]):
                        p.bar(a,b,.063,.017,"steel")
                for q in (-.676,.676):
                    p.pipe((s*.343,.537,z+q),(s*.443,.537,z+q),.041,"alloy")
    p.pipe((.174,.409,-1.594),(-.029,.405,1.589),.044,"alloy",n=16)
    p.rounded((-.094,.501,.679),(.558,.238,.767),"trim",.056)
    p.tube([(-.261,.523,-1.23),(-.273,.359,.007),(-.247,.362,1.109),
            (-.232,.52,1.565),(-.253,.427,1.936),(-.629,.45,2.378),(-.63,.43,2.739)],.035,"steel",12)
    p.pipe((-.63,.432,2.715),(-.63,.43,2.762),.036,"alloy",cap="night",n=16)
    p.lathe((-.272,.37,.079),(-.246,.367,.832),[(0,.052),(.071,.088),(.93,.088),
            (1,.056)],"steel",20)


def engine(m):
    p = m.body
    p.rounded((0,.681,-2.299),(1.816,.287,.246),"alloy",.041,cut=.104)
    p.rounded((0,.881,-1.623),(.836,.468,1.298),"armor",.068)
    p.hull([(.99,1.723,1.423,.092,0,-1.584),(1.084,1.725,1.438,.085,0,-1.595),
            (1.155,1.59,1.451,.018,0,-1.598),(1.184,1.59,1.441,.019,0,-1.595),
            (1.237,1.535,.75,.029,0,-1.252),
            (1.274,1.513,.178,.017,0,-.965)],"hull")
    p.rounded((0,.963,-2.312),(.971,.267,.111),"trim",.026,cut=.045)
    for s in SIDES:
        section(p,s,.421,.876,[(-2.272,.776),(-2.091,.776),(-2.022,.884),
                (-1.911,.982),(-1.302,.982),(-1.217,.921),(-1.096,.588),
                (-1.021,.535),(-.866,.539),(-.866,1.142),(-2.272,1.059)],"hull")
        p.block((s*.811,.893,-.867),(.076,.657,.034),"trim",.005)
        p.rounded((s*.61,.967,-2.306),(.26,.238,.112),"trim",.021)
        pressings(m.parts["Detail"],s)
        lamps(m.parts["Detail"],s)
    m.hit("Engine",(0,.896,-1.625),(1.713,.574,1.426))


def pressings(p,s):
    # Sections across the bonnet and wings. Each fold returns into the steel,
    # including where the arch shoulder drops to meet the crease on the door.
    def cross_section(z,points):
        return [(s*x,y,z) for x,y in points[::s]]
    crown = []
    for z,h,x,lift in ((-2.197,1.181,.543,0.),(-2.133,1.188,.538,.017),
                      (-1.627,1.237,.486,.019),(-1.083,1.272,.435,.019),
                      (-.98,1.274,.42,.014),(-.944,1.274,.421,0.)):
        crown.append(cross_section(z,[(x-.016,h-.025),(x,h-.003),(x+.025,h+lift),
                      (x+.047,h+lift),(x+.132,h+.002),(x+.146,h-.026)]))
    p.sweep(crown,"hull")
    wing,fold = [],[]
    for z,hip,top,crease in ((-2.274,1.087,1.102,1.032),(-2.227,1.113,1.153,1.052),
                             (-1.631,1.148,1.224,1.081),(-1.216,1.17,1.249,1.097),
                             (-1.096,1.18,1.259,1.102),(-.94,1.19,1.27,1.034),
                             (-.866,1.194,1.271,1.034)):
        wing.append(cross_section(z,[(.676,1.004),(.676,top),(.743,top),
                    (.828,hip+.013),(.867,hip),(.872,hip-.015),(.874,1.004)]))
        fold.append(cross_section(z,[(.861,crease-.066),(.861,crease+.022),(.874,crease+.022),
                    (.889,crease-.014),(.892,crease-.025),(.886,crease-.05),(.87,crease-.066)]))
    p.sweep(wing,"hull")
    p.sweep(fold,"hull")
    # Shut line below the bonnet, supported along the upper fender return.
    p.bar((s*.873,1.105,-2.125),(s*.873,1.183,-.868),.008,.008,"trim")
    p.rounded((s*.886,1.047,-1.293),(.024,.048,.079),"steel",.009)
    p.rounded((s*.897,1.049,-1.293),(.014,.038,.068),"amber",.006)


def lamps(p,s):
    # A tapered corner indicator wraps onto the wing. A narrow clear lip
    # surrounds the amber insert, separate from the rectangular headlamp.
    p.hull([(.861,.121,.143,.037,s*.779,-2.271),(.886,.157,.173,.042,s*.794,-2.26),
            (1.034,.184,.298,.048,s*.798,-2.188),(1.073,.181,.317,.05,s*.798,-2.181),
            (1.087,.138,.284,.051,s*.797,-2.179)],"lens")
    p.hull([(.887,.119,.147,.039,s*.803,-2.286),(.911,.142,.174,.04,s*.812,-2.274),
            (1.026,.157,.268,.047,s*.817,-2.219),(1.048,.145,.264,.049,s*.82,-2.216)],"amber")
    p.rounded((s*.611,.969,-2.352),(.246,.211,.036),"silver",.016)
    p.rounded((s*.611,.969,-2.37),(.221,.193,.018),"reflector",.008)
    p.lathe((s*.61,.97,-2.375),(s*.61,.97,-2.384),[(0,.092),(.6,.087),(.95,.069),
            (.71,.052),(1,.043)],"lens",24,top="lamp")
    for i in range(13):
        x = s*(.61+(i-6)*.016)
        for y in (.897,1.044):
            p.block((x,y,-2.379),(.002,.031,.004),"lamp",.0007)


def number_plate(p):
    # Positive field X reads right to left from the front. Emboss the strokes
    # through the plate face so neither mipmaps nor depth sorting break them.
    p.rounded((0,.69,-2.441),(.326,.118,.015),"lens",.005)
    for x in (-.138,.138):
        p.pipe((x,.69,-2.44),(x,.69,NOSE),.007,"steel",n=8)
    glyph = Plate("Stamp",(0,0,0),p.atlas)
    stencil(glyph,(-.087,.69,0),.08,"4014",0)
    for face in glyph.faces:
        stroke = [glyph.verts[i] for i in face]
        p.sweep([[(-v.x,v.y,z) for v in stroke] for z in (NOSE,-2.445)],"ink")


def nose(m):
    p = m.parts["Detail"]
    # Continuous grille rails with a folded surround.
    p.block((0,.965,-2.367),(.919,.222,.016),"night",.005)
    for i in range(23):
        x = -.431+.0392*i
        p.block((x,.965,-2.378),(.008,.209,.009),"coal")
    for y in (.893,.998,1.072):
        p.rounded((0,y,-2.381),(.935,.033,.036),"trim",.009)
        p.block((0,y+.006,-2.401),(.916,.008,.009),"silver",.003)
    frame = [(x,.966+y,-2.373) for x,y in octagon(.942,.249,.036)]
    p.tube(frame+frame[:1],.012,"steel",8)
    # Recessed bumper intake, central plate and two small rectangular corner lamps.
    p.rounded((0,.688,-2.417),(1.128,.162,.042),"trim",.012)
    p.block((0,.688,-2.437),(1.073,.121,.011),"night",.004)
    for s in SIDES:
        for i in range(4):
            p.block((s*(.203+.091*i),.688,-2.445),(.023,.132,.01),"alloy",.003)
        p.rounded((s*.728,.686,-2.398),(.201,.139,.054),"trim",.012)
        p.pipe((s*.728,.686,-2.418),(s*.728,.686,-2.43),.06,"silver",cap="ink",n=20)
        p.pipe((s*.728,.686,-2.429),(s*.728,.686,-2.434),.047,"lens",cap="lamp",n=20)
        p.pipe((s*.618,.609,-2.237),(s*.612,.541,-2.302),.031,"alloy")
        p.ring((s*.611,.529,-2.308),.036,.013,"steel",rotation(z=90),18)
    number_plate(p)
    # Raised intake panel at the foot of the windscreen.
    p.rounded((0,1.286,-1.002),(.767,.035,.15),"hull",.011,rotation(x=-5))
    for i in range(21):
        p.block((-.319+.032*i,1.306,-1.006),(.013,.009,.071),"trim",.003,rotation(x=-5))


def arches(m):
    p = m.parts["Detail"]
    for s in SIDES:
        front = [(-2.256,.786),(-2.097,.8),(-2.016,.921),(-1.938,.984),
                 (-1.84,1.001),(-1.311,1.001),(-1.209,.945),(-1.09,.591)]
        rear = [(1.116,.661),(1.238,.939),(1.302,.993),(1.864,.993),
                (1.938,.929),(2.065,.66)]
        for line,offset in ((front,.884),(rear,.873)):
            p.tube([(s*offset,y,z) for z,y in line],.021,"panel",10)
        for z,gauge in AXLES:
            p.rounded((s*gauge,.436,z+.514),(.247,.326,.032),"rubber",.009,rotation(x=9))
            p.block((s*gauge,.628,z+.54),(.24,.098,.044),"trim",.007)
            for dx in (-.078,.078):
                p.stud((s*gauge+dx,.596,z+.558),(0,0,1),.012,"steel")
        # Three brackets hold the narrow steel sill to the ladder frame.
        for z in (-.761,-.247,.317):
            p.bar((s*.342,.531,z),(s*.846,.451,z),.062,.051,"alloy")
        for dx in (-.059,-.023,.014,.052):
            p.block((s*(.824+dx),.501,-.203),(.016,.013,1.394),"grip",.004)
        for z in (-.899,.488):
            p.rounded((s*.824,.465,z),(.172,.065,.091),"trim",.013)


def cab(m):
    p = m.body
    p.rounded((0,.597,-.208),(1.468,.133,1.369),"hull",.024)
    p.rounded((0,.947,-.906),(1.632,.682,.115),"hull",.032)
    p.rounded((0,.951,.358),(1.679,.811,.18),"hull",.039)
    p.hull([(1.872,1.536,1.002,.063,0,-.04),(1.948,1.547,.973,.068,0,-.033),
            (1.981,1.462,.883,.088,0,-.022),(1.99,1.28,.724,.089,0,-.019)],"hull")
    pane = m.joint("Glass")
    pane.block((0,1.582,-.708),(1.478,.009,.722),"glass",.046,rotation(x=-59))
    pane.block((0,1.596,.407),(1.431,.578,.009),"glass",.045,rotation(x=-5))
    for s in SIDES:
        p.bar((s*.745,1.251,-.904),(s*.738,1.914,-.511),.091,.084,"hull",.018)
        p.bar((s*.774,1.209,.361),(s*.704,1.909,.362),.142,.182,"hull",.023)
        p.rounded((s*.824,.468,-.203),(.172,.061,1.472),"steel",.016)
        door = m.joint("CabDoorL" if s<0 else "CabDoorR",(s*.859,.952,-.847))
        # The lower cab returns inward sharply below the second broad crease.
        door.hull([(.551,.064,1.096,.014,s*.777,-.29),(.709,.104,1.101,.012,s*.786,-.29),
                   (.757,.132,1.102,.01,s*.802,-.29),(.782,.137,1.102,.01,s*.806,-.29),
                   (1.001,.143,1.102,.01,s*.804,-.29),(1.018,.139,1.102,.01,s*.802,-.29),
                   (1.057,.105,1.099,.011,s*.789,-.29),(1.114,.104,1.099,.011,s*.787,-.29),
                   (1.134,.091,1.099,.011,s*.783,-.29),(1.276,.091,1.094,.013,s*.77,-.29)],"hull")
        door.bar((s*.778,1.24,.226),(s*.746,1.855,.223),.066,.061,"hull",.01)
        door.bar((s*.773,1.265,-.799),(s*.742,1.849,-.434),.061,.063,"hull",.009)
        door.block((s*.747,1.837,-.103),(.064,.061,.699),"hull",.009)
        door_trim(door,s)
        # Louvered outlet behind the door and two hinge pins at its leading edge.
        p.rounded((s*.839,1.101,.359),(.023,.117,.173),"rubber",.007)
        for y in (1.069,1.102,1.135):
            p.block((s*.852,y,.359),(.01,.012,.158),"trim",.003)
        for y in (.738,1.127):
            p.block((s*.826,y,-.88),(.076,.049,.07),"panel",.008)
            p.pipe((s*.859,y-.035,-.847),(s*.859,y+.035,-.847),.012,"armor")
            door.block((s*.84,y,-.814),(.046,.04,.066),"hull",.007)
    glazing(m.parts["Detail"])
    interior(m.parts["Detail"])
    m.joint("SeatDriver",(-.436,.892,-.116))
    m.joint("SeatCabC",(.034,.892,-.116))
    m.joint("SeatCabR",(.47,.892,-.116))


def door_trim(p,s):
    # Quarter light, rolled-down main window, pull, lock cylinder and chrome mirror.
    section(p,s,.746,.762,[(-.779,1.265),(-.532,1.265),(-.532,1.68)],"glass")
    p.bar((s*.76,1.239,-.534),(s*.748,1.691,-.534),.022,.028,"rubber")
    p.rounded((s*.787,1.275,-.276),(.045,.021,1.021),"trim",.006)
    p.block((s*.836,1.111,-.29),(.012,.016,1.072),"panel",.004)
    # Narrow chrome inset on the upper door and trim around the open window.
    p.rounded((s*.849,1.08,-.604),(.021,.035,.268),"trim",.005)
    p.block((s*.86,1.082,-.604),(.004,.013,.232),"silver",.001)
    p.tube([(s*.784,1.272,-.772),(s*.754,1.78,-.458),
            (s*.753,1.811,-.402),(s*.758,1.811,.192),(s*.782,1.27,.199)],.012,"rubber",8)
    p.rounded((s*.83,1.146,.126),(.021,.065,.181),"rubber",.009)
    p.rounded((s*.847,1.157,.126),(.028,.03,.157),"silver",.007)
    p.pipe((s*.812,1.215,.173),(s*.834,1.215,.173),.015,"silver",cap="steel",n=12)
    p.rounded((s*.825,1.249,-.56),(.057,.117,.094),"rubber",.014)
    p.bar((s*.832,1.252,-.561),(s*.969,1.338,-.55),.037,.041,"silver")
    p.rounded((s*.976,1.422,-.55),(.159,.23,.076),"silver",.027,cut=.038)
    p.rounded((s*.976,1.422,-.513),(.153,.218,.014),"rubber",.006,cut=.023)
    p.rounded((s*.976,1.422,-.505),(.133,.2,.009),"glass",.004,cut=.022)
    p.rounded((s*.725,.958,-.27),(.04,.531,.946),"seat",.014)
    p.rounded((s*.689,1.045,-.145),(.073,.067,.338),"vinyl",.022)
    p.rounded((s*.7,1.163,-.432),(.028,.054,.142),"trim",.01)
    p.block((s*.684,1.166,-.423),(.018,.025,.103),"steel",.005)


def glazing(p):
    # Recess the rubber inside the A-pillars. The painted return and its
    # narrow lock strip both bed into the rubber along the whole perimeter.
    front = Vector((0,1.582,-.708))
    slope = rotation(x=-59)
    for w,h,depth,r,tile in ((1.416,.699,.023,.023,"hull"),
                             (1.376,.655,.027,.017,"rubber"),
                             (1.39,.67,.041,.0035,"silver")):
        seal = [front+slope@Vector((x,depth,t)) for x,t in octagon(w,h,.033)]
        p.tube(seal+seal[:1],r,tile,10)
    seal = [Vector((0,1.596,.407))+rotation(x=-5)@Vector((x,t,.023))
            for x,t in octagon(1.383,.535,.042)]
    p.tube(seal+seal[:1],.018,"rubber",8)
    for s in SIDES:
        x = s*.335
        p.pipe((x+.178,1.254,-.954),(x+.178,1.29,-.954),.023,"trim",cap="steel",n=12)
        p.tube([(x+.178,1.279,-.954),(x+.156,1.34,-.952),
                (x-.037,1.401,-.872)],(.014,.011,.007),"trim",8)
        p.bar((x-.283,1.374,-.873),(x+.194,1.412,-.85),.013,.018,"rubber")
        p.tube([(x-.205,1.381,-.872),(x-.16,1.399,-.88),(x-.04,1.401,-.872),
                (x+.108,1.412,-.869),(x+.134,1.407,-.855)],.005,"trim")
        # Rolled gutter and the slim aluminium edge around the side opening.
        p.tube([(s*.773,1.253,-.91),(s*.765,1.853,-.555),(s*.764,1.894,-.494),
                (s*.762,1.894,.381),(s*.763,1.853,.431)],.013,"panel",8)
        p.tube([(s*.779,1.285,-.876),(s*.767,1.844,-.524),
                (s*.771,1.884,-.466),(s*.77,1.884,.391)],.006,"silver",8)
    # Radio whip bolted to the driver's side cowl, below the roofline.
    foot = (-.745,1.274,-.991)
    p.pipe((-.745,1.238,-.991),foot,.023,"trim",cap="steel",n=12)
    p.pipe(foot,(-.753,1.337,-.994),.011,"rubber",tip=.006,n=10)
    p.pipe((-.753,1.33,-.994),(-.773,1.963,-1.026),.004,"steel",tip=.0024,n=8)
    p.pipe((0,1.913,-.472),(0,1.812,-.392),.01,"trim")
    p.rounded((0,1.809,-.392),(.223,.079,.028),"trim",.012)


def interior(p):
    # Single driver's seat and a two-place vinyl bench on the passenger side.
    for x,width in ((-.432,.49),(.236,.882)):
        p.block((x,.73,-.111),(width-.071,.188,.359),"trim",.014)
        p.rounded((x,.856,-.111),(width,.12,.478),"seat",.047)
        p.rounded((x,1.154,.143),(width,.624,.128),"seat",.047,rotation(x=9))
        for s in SIDES:
            p.rounded((x+s*(width*.5-.043),1.148,.093),(.08,.55,.09),"vinyl",.034,rotation(x=9))
    for x in (-.434,.451):
        for dx in (-.071,.071):
            p.pipe((x+dx,1.436,.192),(x+dx,1.544,.204),.009,"steel")
        p.rounded((x,1.593,.207),(.282,.188,.119),"seat",.042)
    p.rounded((0,1.122,-.756),(1.387,.293,.259),"vinyl",.041)
    p.rounded((-.422,1.241,-.694),(.431,.16,.206),"trim",.038)
    for x in (-.513,-.357):
        p.pipe((x,1.244,-.616),(x,1.244,-.58),.063,"steel",cap="night",n=20)
    p.pipe((-.43,1.091,-.702),(-.43,1.228,-.438),.035,"rubber")
    column = Vector((-.43,1.228,-.438))
    p.ring(column,.18,.016,"vinyl",rotation(x=61))
    for a,b in circle(3,pi/2):
        p.bar(column,column+rotation(x=61)@Vector((a*.176,0,b*.176)),.034,.031,"vinyl",.007)
    p.rounded(column,(.134,.077,.057),"vinyl",.017,rotation(x=-29))
    p.rounded((-.056,.754,-.447),(.28,.213,.487),"vinyl",.042)
    for x,top in ((-.116,1.088),(.012,.978)):
        p.pipe((x,.839,-.463),(x,top,-.345),.016,"steel")
        p.bulb((x,top,-.345),(.031,.046,.031),"rubber")


def tray(m):
    p = m.body
    # Split the bed around the wheel wells so both tyres can travel up .155 m.
    p.block((0,FLOOR-.045,1.579),(1.056,.09,2.24),"armor")
    p.block((0,1.014,.496),(1.67,.053,.426),"hull",.011,rotation(x=90))
    p.rounded((0,.663,2.71),(1.688,.193,.111),"hull",.025)
    for s in SIDES:
        section(p,s,.808,.871,[(.457,.655),(1.132,.655),(1.243,.913),
                (1.319,.982),(1.854,.982),(1.924,.913),(2.047,.655),
                (2.766,.655),(2.766,1.189),(.457,1.189)],"hull")
        p.rounded((s*.839,1.189,1.614),(.086,.042,2.324),"panel",.009)
        for z,length in ((.805,.695),(2.365,.667)):
            p.block((s*.679,FLOOR-.045,z),(.306,.09,length),"armor")
        section(p,s,.516,.812,[(1.134,.771),(1.277,.972),(1.902,.972),
                (2.061,.771),(2.066,.808),(1.913,.995),(1.259,.995),(1.13,.808)],"hull")
        p.rounded((s*.534,.886,1.59),(.051,.216,.842),"hull",.018,cut=.025)
        p.block((s*.353,.641,1.586),(.099,.171,2.298),"alloy")
    p.pipe((0,.624,2.721),(0,.624,TAIL),.052,"alloy",n=14)
    deck(m)
    tailgate(m)


def deck(m):
    p = m.parts["Detail"]
    # Long pressings stop either side of the wheel housings. The rear corners
    # take their own lamp pods and the latches for the folding tailgate.
    for i in range(-5,6):
        p.rounded((i*.09,FLOOR,1.596),(.054,.027,2.148),"panel",.01)
    for y in (.897,1.01,1.124):
        p.rounded((0,y,.524),(1.599,.055,.028),"panel",.012)
    for s in SIDES:
        for x in (.57,.66,.75):
            for z in (.806,2.377):
                p.rounded((s*x,FLOOR,z),(.052,.024,.555),"panel",.01)
        for z in (1.328,1.522,1.718,1.853):
            p.block((s*.654,.99,z),(.29,.022,.019),"panel",.004)
        p.rounded((s*.87,1.031,1.604),(.026,.054,2.266),"panel",.008)
        for z,size in ((.789,.641),(2.409,.698)):
            p.rounded((s*.87,.705,z),(.024,.041,size),"panel",.007)
        p.handle((s*.746,.742,.801),.344,.207,.027,"panel",rotation(x=180,y=90))
        for z in (.604,1.008,1.426,1.844,2.262,2.68):
            p.tube([(s*.88,1.18,z),(s*.881,1.117,z),
                    (s*.897,1.118,z),(s*.901,1.14,z)],.008,"steel")
        p.rounded((s*.591,.675,2.761),(.38,.158,.052),"trim",.014)
        for x,width,paint in ((.445,.072,"lens"),(.57,.169,"red"),(.707,.092,"amber")):
            lens = Vector((s*x,.675,2.786))
            p.rounded(lens,(width,.129,.026),paint,.009)
            if s>0 and paint=="red":
                m.joint("TailLight",lens+Vector((0,0,.019)))
        p.block((s*.84,1.101,2.765),(.063,.042,.048),"steel",.008)
        p.block((s*.836,.849,2.762),(.057,.05,.039),"rubber",.007)
        p.block((s*.564,.767,2.724),(.103,.087,.039),"panel",.007)
        p.pipe((s*.479,FLOOR,2.751),(s*.654,FLOOR,2.751),.019,"steel",n=12)
    # Right filler, just below the cab outlet.
    p.rounded((.837,.931,.358),(.022,.141,.151),"panel",.009)
    p.pipe((.841,.935,.358),(.866,.935,.358),.053,"rubber",cap="silver",n=20)
    p.block((.869,.935,.358),(.017,.022,.075),"alloy",.005)


def tailgate(m):
    gate = m.joint("Gate",(0,FLOOR,2.751))
    gate.rounded((0,1.005,2.744),(1.583,.392,.064),"hull",.019)
    gate.rounded((0,1.19,2.744),(1.574,.04,.087),"panel",.009)
    edge = [(x,.964+y,2.772) for x,y in octagon(1.461,.202,.021)]
    gate.tube(edge+edge[:1],.014,"hull",8)
    for x in (-.752,-.271,.271,.752):
        gate.rounded((x,.995,2.711),(.061,.37,.033),"panel",.012)
    for s in SIDES:
        gate.pipe((s*.509,FLOOR,2.751),(s*.621,FLOOR,2.751),.024,"panel",n=12)
        gate.rounded((s*.679,1.114,2.779),(.198,.029,.024),"steel",.007)
        gate.pipe((s*.752,1.114,2.763),(s*.752,1.114,2.797),.022,"silver")
        for x in (.226,.614):
            gate.pipe((s*x,1.182,2.786),(s*x,1.122,2.795),.008,"steel")


def pickup(model="FreeWarden",paint=None):
    """Shared HZJ79 cab and tray. No job-specific equipment on the base truck."""
    m = Assembly(model,PAINT | (paint or {}),screen=(.714,1.277,1.886))
    m.drains.extend([(-.87,1.119,.604,.223),(-.87,1.119,2.262,.131),
                     (.87,1.119,1.008,.182),(.87,1.119,2.68,.331)])
    m.joint("Detail")
    running_gear(m)
    suspension(m)
    engine(m)
    nose(m)
    arches(m)
    cab(m)
    tray(m)
    # The simulation has one fixed hull volume covering the cab and open bed.
    m.hit("Hull",(0,1.022,.961),(1.702,.988,3.586))
    breach(m,(.066,1.196,-1.481),.38)
    debris(m,.892,2.527)
    return m


def troop_kit(m):
    p = m.parts["Detail"]
    for s in SIDES:
        p.bar((s*.804,.831,.501),(s*.728,1.951,.501),.048,.052,"hull")
        p.bar((s*.8,1.182,.751),(s*.768,1.562,.51),.049,.039,"armor")
        p.block((s*.344,1.582,.501),(.035,.74,.034),"hull",.006)
        bench = m.joint("BenchL" if s<0 else "BenchR",(s*.76,1.035,1.614))
        for x in (.527,.68):
            bench.rounded((s*x,1.04,1.727),(.147,.044,1.793),"canvas",.007)
        for z in (.927,1.636,2.493):
            bench.block((s*.603,1.013,z),(.322,.022,.049),"salvage",.005)
            p.block((s*.79,1.036,z),(.067,.053,.083),"trim",.008)
            p.pipe((s*.76,1.035,z-.078),(s*.76,1.035,z+.078),.019,"steel")
            bench.pipe((s*.76,1.035,z-.041),(s*.76,1.035,z+.041),.024,"salvage")
            for x in (.529,.682):
                bench.stud((s*x,1.06,z),r=.009,tile="steel")
        for i in range(3):
            m.joint("SeatPassenger"+str((0 if s<0 else 3)+i),(s*.632,1.061,1.117+.54*i))
    p.pipe((-.73,1.951,.501),(.73,1.951,.501),.027,"hull",n=12)
    p.block((0,1.582,.501),(.035,.74,.034),"hull",.006)
    # Spare stands on the deck with the rim facing the crew.
    p.pipe((-.36,1.22,.506),(-.36,1.22,.69),.054,"alloy")
    start = len(p.verts)
    wheel(p,1,(0,0,0),spare=True)
    rot = rotation(y=-90)
    p.verts[start:] = [Vector((-.36,1.22,.653))+rot@Vector(v) for v in p.verts[start:]]


def stand(m):
    p = m.parts["Detail"]
    # Feet and braces are fixed to the bed. Only the upper fork traverses.
    p.lathe((0,FLOOR,RING[2]),RING,[(0,.106),(.033,.1),(.064,.044),(.82,.044),
            (.845,.063),(.959,.067),(.975,.092),(.995,.092),(1,.066)],"alloy",24)
    for x,z in ((-.379,2.17),(.379,2.17),(0,.743)):
        p.rounded((x,FLOOR+.018,z),(.128,.036,.153),"alloy",.008)
        for dx in (-.041,.041):
            p.stud((x+dx,FLOOR+.033,z),r=.012,tile="steel")
        p.lathe((x,FLOOR+.03,z),(0,1.797,RING[2]),[(0,.027),(.031,.027),
                (.032,.021),(.412,.021),(.414,.029),(.488,.029),(.49,.025),
                (.82,.025),(.821,.035),(.928,.035),(1,.028)],"salvage",12)
    ring = m.joint("Turret",RING)
    ring.lathe(RING,(0,2.007,RING[2]),[(0,.079),(.18,.102),(.48,.102),
               (.51,.077),(1,.064)],"salvage",24)
    trim = m.joint("Turret_Detail",RING)
    trim.pipe((-.113,1.984,RING[2]),(.113,1.984,RING[2]),.036,"alloy",n=16)
    for a,b in circle(8):
        trim.stud((.086*a,1.956,RING[2]+.086*b),r=.009,tile="steel")
    for s in SIDES:
        x = s*.098
        ring.bar((x,1.984,RING[2]),(x,GUN[1],GUN[2]),.046,.064,"salvage",.013)
        trim.bar((s*.116,1.999,RING[2]),(s*.116,2.171,GUN[2]),.019,.041,"olive",.005)
        trim.pipe((x,1.984,RING[2]),(s*.128,1.984,RING[2]),.025,"steel",n=6)
        trim.pipe((s*.073,GUN[1],GUN[2]),(s*.128,GUN[1],GUN[2]),.044,"salvage",n=20)
        trim.stud((s*.127,GUN[1],GUN[2]),(s,0,0),.018,"steel")
    trim.tube([(.076,1.94,RING[2]),(.158,1.944,RING[2]),(.18,1.873,RING[2])],.012,"steel")


def dshk(m):
    """Finned barrel, double disc brake and spade grips of the post-1943 gun."""
    y = DSHK[1]
    barrel = m.joint("Emitter",TIP)
    # The game locates the bore at the centre of the recoiling mesh.
    # Keep sights, gas cylinder and the belt on the elevating cradle.
    barrel.lathe(DSHK,TIP,[(0,.04),(.072,.045),(.096,.027),(.644,.022),
                 (.668,.018),(.871,.017),(.874,.023),(.914,.024),(.922,.037),
                 (.938,.04),(.938,.011),(.908,.011)],"coal",20,top="night")
    for j in range(48):
        z = 1.361-.0123*j
        r = .033-.000105*j
        barrel.pipe((0,y,z),(0,y,z-.0065),r,"alloy",n=16)
    barrel.lathe((0,y,.424),TIP,[(0,.034),(.2,.039),(.544,.039),(.73,.021),
                 (1,.019),(1,.009),(.021,.009)],"coal",24,top="night")
    for s in SIDES:
        barrel.rounded((0,y+s*.029,.446),(.031,.014,.062),"coal",.004)
    assert abs(barrel.pivot.z-min(v[2] for v in barrel.verts))<1e-5
    cradle = m.joint("Cradle",DSHK)
    cradle.rounded((0,y,1.694),(.123,.132,.5),"alloy",.012)
    cradle.pipe((-.103,y,DSHK[2]),(.103,y,DSHK[2]),.023,"steel",n=12)
    cradle.rounded((0,2.264,1.627),(.138,.085,.232),"coal",.016)
    cradle.rounded((0,2.262,1.747),(.109,.057,.094),"alloy",.01)
    cradle.pipe((0,2.13,1.58),(0,2.13,.691),.016,"alloy",n=14)
    for z in (.74,1.118,1.339):
        cradle.rounded((0,2.154,z),(.058,.087,.038),"coal",.008)
        cradle.pipe((0,2.13,z+.03),(0,2.13,z-.026),.022,"steel",n=12)
    # Front sight ears, open rear ladder and folded leaf.
    cradle.rounded((0,2.218,.649),(.046,.077,.057),"alloy",.006)
    cradle.pipe((0,2.25,.649),(0,2.295,.649),.004,"coal")
    cradle.rounded((0,2.272,1.837),(.068,.041,.102),"coal",.006)
    cradle.rounded((0,2.216,1.946),(.165,.052,.061),"coal",.011)
    cradle.block((0,2.145,1.946),(.149,.038,.05),"coal",.007)
    for s in SIDES:
        cradle.bar((s*.018,2.24,.649),(s*.027,2.31,.649),.009,.026,"alloy")
        cradle.pipe((s*.022,2.275,1.842),(s*.022,2.374,1.842),.005,"alloy")
        cradle.rounded((s*.055,2.137,1.749),(.028,.033,.434),"coal",.005)
        for z in (1.527,1.748,1.874,1.912):
            cradle.stud((s*.06,2.181,z),(s,0,0),.009,"steel")
        for h in (2.137,2.251):
            cradle.bar((s*.056,h,1.942),(s*.096,h,2.001),.023,.026,"alloy",.005)
        cradle.lathe((s*.096,2.127,2.001),(s*.096,2.264,2.001),[(0,.021),(.058,.022),
                     (.139,.018),(.844,.018),(.924,.022),(1,.021)],"grip",12)
    cradle.block((0,2.372,1.842),(.051,.011,.015),"steel",.003)
    cradle.block((0,2.305,1.842),(.059,.018,.022),"alloy",.004)
    feed(cradle)


def feed(p):
    # The can and feed chute elevate with the receiver. Show a short portion of
    # the hanging belt rather than painting a brass stripe on the cover.
    p.rounded((-.241,2.119,1.69),(.17,.221,.303),"salvage",.013)
    p.rounded((-.241,2.221,1.69),(.179,.034,.313),"olive",.008)
    p.rounded((-.24,2.012,1.69),(.19,.029,.319),"steel",.006)
    for z in (1.595,1.785):
        p.bar((-.157,2.014,z),(-.157,2.166,z),.025,.034,"alloy",.004)
        p.bar((-.157,2.162,z),(-.058,2.213,z),.026,.031,"alloy",.004)
        p.block((-.325,2.113,z),(.011,.179,.035),"olive",.004)
    p.handle((-.322,2.168,1.691),.089,.024,.008,"web",rotation(y=90,z=90))
    belt = []
    for i in range(8):
        t = i/7
        x = -.194+.145*t
        y = 2.232+.055*sin(t*pi*.805)
        belt.append((x,y,1.687))
        p.pipe((x,y,1.722),(x,y,1.636),.009,"armor",tip=.007,n=8)
        p.pipe((x,y,1.641),(x,y,1.599),.007,"steel",tip=.001,n=8)
        p.pipe((x,y,1.697),(x,y,1.676),.011,"trim",n=8)
    p.tube(belt,.006,"steel")


def gun(m):
    stand(m)
    dshk(m)
    offset = Vector(GUN)-Vector(DSHK)
    for tag in ("Cradle","Emitter"):
        part = m.parts[tag]
        part.verts[:] = [Vector(v)+offset for v in part.verts]
        part.pivot += offset
    m.joint("SeatGunner",(0,FLOOR,2.168))
    m.hit("Turret",Vector((0,2.159,1.636))+offset,(.456,.461,.823))


def hzj79():
    m = pickup()
    troop_kit(m)
    gun(m)
    return m


def master():
    hzj79().build(dust=.28,service=.48,wear=[((0,-1.458,.858),(1.27,1.11,4.)),
                    ((-.807,.183,.583),(3.,1.62,3.)),((.807,.183,.583),(3.,1.62,3.))],
                  fuel=[(.869,-.36,.861)],exhaust=((-.63,-2.752,.433),(4.,4.,4.)))
