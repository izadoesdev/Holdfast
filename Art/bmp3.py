"""BMP-3 (Object 688M), standard low two-man turret, swimming trim vane stowed.

Dimensions and layout
https://roe.ru/pdfs/pdf_6378.pdf
https://weaponsystems.net/system/344-BMP-3
https://armor.photos/Tanks/Modern/BMP3/bmp3.gif
LS track catalogue p.16, 150 mm pitch, 174 shoes
https://cdn.komachine.com/media/company-catalog/ls-mtron-6857_rhphdv.pdf#page=16
Front quarter, profile and roof, Vitaly V. Kuzmin
https://commons.wikimedia.org/wiki/File:Army2016demo-008.jpg
https://commons.wikimedia.org/wiki/File:Alabino110416-26.jpg
https://commons.wikimedia.org/wiki/File:Alabino110416-27.jpg
https://commons.wikimedia.org/wiki/File:VDayRehearsal05052016-14.jpg
Bow stations and rear doors, including the passage above the engine
https://commons.wikimedia.org/wiki/File:BMP-3_(4).jpg
https://commons.wikimedia.org/wiki/File:BMP-3_(6).jpg
https://commons.wikimedia.org/wiki/File:BMP-3_(7).jpg
"""
from math import cos, sin, pi

from armour import Assembly, OLIVE_DECK, SIDES, Vector, breach, circle, debris, rotation
from machines import studs

# Metres, x to vehicle right, y up, -z forward. The axle bed is the origin.
STERN = 3.216
# Hull 7.14 m, 7.20 m over the gun: https://ru.wikipedia.org/wiki/БМП-3
# The side and plan views above, scaled to 3.20 m wide, give 7.14 and 7.19 m, with the
# muzzle 5 cm past the bow. A 6.72 m hull under a 7.14 m gun would put it 42 cm past.
BOW = STERN-7.14
PIVOT = (0,1.816,-.543)
GUN = (.095,2.115,-1.318)
MAIN = (GUN[0],GUN[1],-3.49)
AUX = (-.088,GUN[1],STERN-7.20)
AXLES = (-2.05,-1.277,-.294,.505,1.207,2.05)
SIDES_LR = tuple(zip(SIDES,"LR"))
GLACIS = rotation(x=-6.85)


def glacis(x,z):
    return Vector((x,1.547+.12*(z+3.872),z))


def cross(p,x,width,profile,tile):
    p.sweep([[(u,y,z) for y,z in profile] for u in (x-width/2,x+width/2)],tile)


def shoe(p,sign,width,pitch):
    # Steel cleats outside, twin rubber running surfaces for the tyres inside.
    x = p.pivot.x
    p.block((x,.054,0),(width-.052,.054,pitch*.923),"alloy",.014)
    for s in SIDES:
        p.block((x+s*.094,.088,0),(.116,.022,pitch*.879),"rubber",.009)
        p.block((x+s*.077,.015,0),(.158,.03,.032),"steel",rot=rotation(y=-s*22))
        u = x+s*(width/2-.017)
        p.block((u,.055,.047),(.032,.067,.095),"steel",.009)
        p.pipe((u,.055,.012),(u+s*.024,.055,.012),.019,"alloy",n=8)
    p.hull([(.075,.054,.086,.004,x,0),(.178,.019,.04,.004,x,.013)],"steel")


def wheel(p,s,r,w,teeth=0,*,steel=False):
    """Pressed twin discs, eight-spoke idler and open rear sprocket."""
    x,y,z = p.pivot
    def axle(t):
        return (x+s*t*w,y,z)
    roller = "_Roll" in p.name
    p.pipe(axle(-.426),axle(.41),.26*r,"hub",n=24)
    for side in SIDES:
        if roller:
            c = side*.222
            p.lathe(axle(c-.14),axle(c+.14),[(0,r*.945),(.073,r),(.925,r),(1,r*.957)],"rubber",32)
            p.lathe(axle(c-.15),axle(c+.165),[(0,.688*r),(.89,.889*r),(.955,.902*r),
                    (1,.872*r),(1,.811*r),(.948,.766*r),(.922,.413*r),(.932,.291*r)],"hub",32)
            continue
        # A continuous metal tyre with an open centre around the cast spokes.
        c = side*(.438 if teeth else .218)
        outer,inner,h = (.88,.683,.048) if teeth else (1,.81,.142)
        start = len(p.verts)
        for u,radius in ((c-h,outer),(c+h,outer),(c+h,inner),(c-h,inner)):
            p.verts.extend((axle(u)[0],y+r*radius*a,z+s*r*radius*b) for a,b in circle(32))
        for j in range(4):
            a,b = start+32*j,start+32*((j+1)%4)
            for i in range(32):
                k = (i+1)%32
                p.face((a+i,a+k,b+k,b+i),"hub")
        for a,b in circle(5 if teeth else 8):
            dx = axle(c-.032*side)[0]
            p.bar((dx,y+r*.186*a,z+r*.186*b),(dx,y+r*(inner+.052)*a,z+r*(inner+.052)*b),
                  .061 if teeth else .045,.046,"hub",.008)
        if teeth:
            for a,b in circle(teeth):
                dx = axle(c)[0]
                p.bar((dx,y+r*.833*a,z+r*.833*b),(dx,y+r*1.04*a,z+r*1.04*b),.048,.053,"steel",.008)
    p.lathe(axle(.38),axle(.486),[(0,.253*r),(.35,.239*r),(.37,.188*r),
              (.88,.178*r),(1,.141*r)],"hub",24)
    for a,b in circle(6):
        p.stud((axle(.412)[0],y+r*.207*a,z+r*.207*b),(s,0,0),.012,"alloy")
    for a,b in circle(10 if teeth else 4,pi/4):
        radius = r*(.767 if teeth else .51 if roller else .904)
        p.stud((axle(.481 if teeth else .35)[0],y+radius*a,z+radius*b),(s,0,0),.013,"armor")


def running_gear(m):
    # The transmission and final drives are aft, visible below both doors.
    m.tracks(gauge=1.33,stations=AXLES,roller=.286,pitch=.15,teeth=13,links=87,
             lift=.38,stroke=.085,width=.38,rear_drive=True,steel=True,
             wheel_builder=wheel,pad_builder=shoe)
    p = m.parts["Detail"]
    for s in SIDES:
        for z in (-1.591,.145,1.779):
            p.pipe((s*1.087,.913,z),(s*1.363,.913,z),.052,"alloy",n=10)
            p.pipe((s*1.237,.913,z),(s*1.409,.913,z),.118,"rubber",cap="hub",n=18)
            p.pipe((s*1.403,.913,z),(s*1.436,.913,z),.066,"hub",cap="alloy",n=14)
        for i,z in enumerate(AXLES):
            p.rounded((s*1.094,.559,z-.229),(.114,.162,.277),"armor",.013)
            if i in (0,1,5):
                p.pipe((s*1.14,.582,z-.207),(s*1.137,.932,z-.491),.039,"alloy")
                p.pipe((s*1.138,.704,z-.305),(s*1.135,.956,z-.509),.061,"armor")
        for tag in ("Drive","Idler"):
            _,y,z = m.parts[tag+("L" if s<0 else "R")+"_Detail"].pivot
            p.pipe((s*1.068,y,z),(s*1.22,y,z),.13,"armor",n=18)


def hull(m):
    p = m.body
    # The lower boat hull widens above the wheels. The long folded trim
    # vane is a separate plate on the short, steep part of the bow.
    p.hull([(.45,2.074,5.69,.105,0,.203),(.944,2.225,6.682,.059,0,-.214),
            (1.057,2.231,6.772,.05,0,-.25)],"armor")
    p.hull([(1.042,2.23,4.823,.03,0,-1.221),
            (1.312,2.245,4.95,.03,0,-1.284)],"armor")
    cross(p,0,2.154,[(1.535,BOW),(.976,-3.597),(.962,-3.534),(1.54,BOW+.074)],"hull")
    # The upper glacis is narrower than its shelf. The cutaways at the
    # corners let both bow guns sweep independently above the fender line.
    def section(x,low,top,z):
        return [(-x,low,z),(-x,top,z),(x,top,z),(x,low,z)]
    p.sweep([section(1.054,1.469,1.545,-3.88),section(1.218,1.163,1.418,-3.653),
             section(1.478,1.21,1.416,-2.541)],"hull")
    # One uninterrupted side plate from the ball pockets to the engine.
    p.sweep([section(1.074,1.466,1.547,-3.872),section(.976,1.347,glacis(0,-3.512).y,-3.512),
             section(1.116,1.347,glacis(0,-2.747).y,-2.747),
             section(1.488,1.209,glacis(0,-2.571).y,-2.571),
             section(1.488,1.203,1.818,-1.614),section(1.488,1.202,1.775,1.158)],"hull")
    for s in SIDES:
        p.rounded((s*1.083,1.478,2.12),(.818,.55,2.086),"hull",.012)
        p.rounded((s*1.107,1.119,2.108),(.783,.235,2.083),"armor",.023)
        # Rolled fenders terminate well behind the bow, over the idlers.
        fold = [(.858,-3.52),(1.024,-3.429),(1.163,-3.303),(1.239,-3.152),
                (1.278,-2.974),(1.278,2.849),(1.228,3.126)]
        cross(p,s*1.341,.518,[(y-.054,z+.01) for y,z in fold]+fold[::-1],"skirt")
        cross(p,s*1.566,.057,[(.831,-3.425),(.857,-3.341),(.964,-3.177),
                              (1.016,-2.946),(1.012,3.114)]+
                              [(y-.031,z+.007) for y,z in reversed(fold[1:])],"skirt")
    p.pipe((0,1.774,PIVOT[2]),PIVOT,.984,"armor",n=48)
    m.hit("Hull",(0,1.144,-.926),(2.968,1.37,5.602))
    m.hit("Engine",(0,.888,2.495),(2.244,.862,1.268))


def passage(m):
    p = m.parts["Detail"]
    # The crew walk out across the engine. Each roof leaf opens outboard.
    p.rounded((0,1.087,2.122),(1.371,.077,2.01),"trim",.012)
    p.block((0,1.45,2.151),(.114,.711,1.994),"armor",.009)
    p.rounded((0,1.694,1.139),(1.411,.075,.05),"hull",.008)
    for s,side in SIDES_LR:
        p.rounded((s*.361,1.119,2.111),(.566,.022,1.925),"grip",.005)
        p.block((s*.361,1.424,1.151),(.638,.608,.023),"night")
        for u in (-.194,-.062,.062,.194):
            p.block((s*.361+u,1.132,2.126),(.019,.011,1.758),"armor",.005)
        door = m.joint("Door"+side,(s*.688,1.402,3.195))
        shape = [(.062,1.176),(.062,1.728),(.67,1.728),(.67,1.074),(.159,1.074)]
        door.sweep([[(s*x,y,z) for x,y in shape[::s]] for z in (3.15,3.198)],"hull")
        lid = m.joint("RoofDoor"+side,(s*.691,1.786,2.164))
        lid.rounded((s*.363,1.77,2.161),(.605,.059,1.986),"panel",.013)
        # Two split pintles per door, with a lug on each side of the pin.
        for y in (1.262,1.593):
            x = s*.688
            p.block((s*.747,y,3.164),(.128,.067,.053),"armor",.006)
            door.block((s*.635,y,3.193),(.126,.071,.036),"armor",.005)
            door.pipe((x,y-.034,3.195),(x,y+.034,3.195),.022,"alloy")
            for d in SIDES:
                p.pipe((x,y+d*.035,3.195),(x,y+d*.067,3.195),.021,"armor")
                door.stud((s*.6,y+d*.021,3.211),(0,0,1),.01)
                p.stud((s*.778,y+d*.018,3.19),(0,0,1),.011)
        x = s*.167
        door.pipe((x,1.608,3.194),(x,1.608,3.227),.046,"armor",cap="alloy",n=18)
        door.bar((x,1.608,3.219),(s*.342,1.626,3.23),.022,.032,"armor",.004)
        door.handle((s*.102,1.568,3.197),.136,.055,.011,"armor",rotation(x=90,z=90))
        door.bar((s*.132,1.632,3.138),(s*.47,1.388,3.138),.033,.033,"armor")
        door.handle((s*.36,1.341,3.154),.198,.055,.009,"hull",rotation(x=-90))
        for z in (1.283,2.103,3.047):
            p.rounded((s*.723,1.762,z),(.089,.043,.156),"hull",.006)
            lid.block((s*.651,1.795,z),(.079,.029,.075),"armor",.004)
            lid.pipe((s*.691,1.786,z-.036),(s*.691,1.786,z+.036),.022,"alloy")
            for d in SIDES:
                p.pipe((s*.691,1.786,z+d*.039),(s*.691,1.786,z+d*.079),.022,"armor")
        # Dismount hatch, lock pins and bars on the inner face of the roof lid.
        x = s*.361
        lid.pipe((x,1.792,1.681),(x,1.818,1.681),.247,"hull",n=28)
        lid.ring((x,1.815,1.681),.238,.008,"weld")
        lid.pipe((x,1.806,1.811),(x,1.837,1.811),.042,"armor")
        lid.handle((s*.115,1.797,2.644),.16,.019,.008,"armor",rotation(y=90))
        lid.handle((s*.493,1.796,2.677),.153,.021,.008,"armor",rotation(y=90))
        lid.ring((x,1.738,1.681),.225,.014,"armor")
        for z in (2.116,2.447,2.788):
            lid.handle((x,1.743,z),.398,.041,.013,"armor",rotation(x=180))
        studs(lid,(s*.632,1.798,1.233),(s*.632,1.798,3.092),12,.008,axis=(0,1,0))
        # Waterjet shutters sit below the sill, inboard of the drive units.
        p.rounded((s*.347,.721,3.14),(.413,.359,.116),"armor",.042)
        p.rounded((s*.347,.721,3.196),(.349,.298,.012),"night",.005)
        for j in range(6):
            p.block((s*.347,.594+.051*j,3.203),(.344,.014,.026),"hull",.004,rotation(x=24))
        p.rounded((s*.347,.721,3.211),(.018,.331,.017),"armor",.004)
        p.rounded((s*.903,.624,3.087),(.227,.259,.127),"armor",.047)
        p.ring((s*.809,.748,3.149),.062,.019,"alloy",rotation(z=90),18)
        p.pipe((s*.831,.683,3.103),(s*.867,.766,3.147),.035,"armor")
        for y in (1.265,1.452,1.635):
            x = s*1.396
            p.pipe((x,y,3.141),(x,y,3.193),.052,"armor",n=14)
            p.pipe((x,y,3.191),(x,y,3.206),.035,"alloy",cap="trim",n=14)
        p.pipe((s*1.261,1.662,3.135),(s*1.261,1.662,3.2),.054,"armor",cap="red",n=16)
        p.block((s*1.313,.978,3.129),(.496,.296,.025),"skirt",.011,rotation(x=5))
        p.block((s*1.313,.841,3.145),(.493,.029,.031),"armor",.005)
        p.pipe((s*1.073,1.125,3.132),(s*1.544,1.125,3.132),.024,"armor")


def fenders(m):
    p = m.parts["Detail"]
    for s in SIDES:
        # A pressed shoulder rolls down to the skirt face. Each stiffening
        # rib follows that curve, fading into the lower return flange.
        shoulder = [(1.483,1.316),(1.524,1.311),(1.575,1.282),
                    (1.601,1.237),(1.602,1.202)]
        profile = [(1.47,1.24)]+shoulder+[(1.578,1.193),(1.543,1.218)]
        p.sweep([[(s*x,y,z) for x,y in profile[::s]] for z in (-2.963,2.833)],"skirt")
        for i in range(27):
            z = -2.891+i*.218
            p.tube([(s*x,y,z) for x,y in shoulder]+[(s*1.592,1.102,z+.011)],.012,"panel",8)
        p.rounded((s*1.594,1.041,.033),(.023,.04,6.072),"panel",.008)
        for z in (-2.452,-.616,1.208,2.788):
            p.rounded((s*1.595,1.153,z),(.016,.197,.09),"armor",.004)
            for h in (1.096,1.213):
                p.stud((s*1.602,h,z),(s,0,0),.012,"alloy")
        for y,z,a in ((1.24,-3.146,-16),(1.155,-3.297,-39),(1.03,-3.425,-54)):
            p.block((s*1.354,y,z),(.468,.019,.027),"skirt",.006,rotation(x=a))
        p.block((s*1.348,.817,-3.521),(.461,.212,.025),"skirt",.011,rotation(x=32))
        p.pipe((s*1.116,.901,-3.464),(s*1.58,.901,-3.464),.02,"armor")
        # Tie-down lugs and hinge straps above the joint between hull sections.
        for z in (-1.52,1.135):
            p.rounded((s*1.487,1.685,z),(.037,.166,.196),"hull",.008)
            p.handle((s*1.352,1.762,z),.121,.064,.013,"armor",rotation(y=90))
            for d in (-.062,.062):
                p.stud((s*1.503,1.646,z+d),(s,0,0),.015)
        p.pipe((s*1.487,1.312,-2.631),(s*1.487,1.312,3.107),.009,"weld",n=6)
        for z in (-.516,.422):
            p.rounded((s*1.487,1.487,z),(.02,.151,.239),"armor",.012)
            p.rounded((s*1.498,1.484,z),(.016,.108,.19),"hull",.007)
            p.pipe((s*1.507,1.524,z-.089),(s*1.507,1.524,z+.092),.012,"armor")
        for z in (-1.293,-.711,-.103,.56,.923):
            y = 1.818-(z+1.627)*.01544
            p.handle((s*1.357,y-.006,z),.079,.042,.009,"armor",rotation(y=90))


def engine_deck(m):
    p = m.parts["Detail"]
    # Cooling bank on the right, with a continuous dark opening below the
    # mesh. The opposite side carries the self-recovery log.
    p.rounded((1.087,1.758,2.386),(.75,.037,1.383),"armor",.014)
    p.block((1.087,1.779,2.386),(.712,.009,1.337),"night",.005)
    for i in range(41):
        p.block((1.087,1.789,1.75+i*.032),(.716,.014,.017),"trim",rot=rotation(x=28))
    for x in (.732,.967,1.207,1.442):
        p.rounded((x,1.797,2.386),(.018,.021,1.359),"armor",.004)
    for x in (.718,1.454):
        studs(p,(x,1.776,1.773),(x,1.776,3.025),8,.011,axis=(0,1,0))
    p.rounded((1.49,1.421,2.388),(.027,.255,1.357),"armor",.008)
    p.block((1.506,1.412,2.388),(.011,.194,1.294),"night",.006)
    for z in (1.773,2.112,2.456,2.794,3.008):
        p.block((1.517,1.413,z),(.027,.208,.024),"armor",.005)
    for x,z in ((1.25,1.416),(-1.152,2.739)):
        p.pipe((x,1.742,z),(x,1.804,z),.184,"armor",cap="hull",n=24)
        p.ring((x,1.805,z),.17,.007,"weld")
        p.pipe((x,1.8,z),(x,1.829,z),.038,"armor",n=12)
    p.rounded((-.959,1.756,2.031),(.433,.025,1.641),"panel",.009)
    studs(p,(-.76,1.766,1.261),(-.76,1.766,2.821),9,.01,axis=(0,1,0))
    p.lathe((-1.327,1.879,-1.417),(-1.327,1.817,1.365),
            [(0,.069),(.054,.074),(.436,.071),(.736,.076),(1,.07)],"timber",16,top="web")
    for z in (-.856,.64):
        p.rounded((-1.327,1.81,z),(.253,.053,.069),"armor",.008)
        y = 1.922-.022*z
        p.tube([(-1.446,1.8,z),(-1.399,y-.044,z),(-1.362,y,z),
                (-1.291,y,z),(-1.252,y-.044,z),(-1.207,1.8,z)],.011,"web")
        p.stud((-1.214,1.831,z),r=.012)


def turret(m):
    p = m.joint("Turret",PIVOT)
    p.lathe(PIVOT,(0,2.232,PIVOT[2]),[(0,.904),(.074,.958),(.223,.957),
            (.924,.853),(1,.807)],"turret",48)
    # Stand-off frontal shield, open behind the cheeks.
    for s in SIDES:
        def sheet(y,radius):
            arc = [(.261+i*.109) for i in range(13)]
            ring = [(s*r*sin(a),y,PIVOT[2]-r*cos(a))
                    for r,angles in ((radius,arc),(radius-.105,reversed(arc))) for a in angles]
            return ring[::s]
        p.sweep([sheet(1.84,1.105),sheet(2.218,.959)],"armor",top="panel")
    m.hit("Turret",(0,2.045,-.616),(2.191,.469,2.072))
    p = m.joint("Turret_Detail",PIVOT)
    # End both seams at the mantlet opening so the recoil path is clear.
    arc = [.37+(2*pi-.74)*i/44 for i in range(45)]
    for r,y,paint in ((.818,2.227,"weld"),(.952,1.862,"armor")):
        p.tube([(r*sin(a),y,PIVOT[2]-r*cos(a)) for a in arc],.012,paint)
    # The rear equipment bin closely follows the circular turret wall.
    for angle in range(-60,61,24):
        a = angle*pi/180
        p.rounded((.936*sin(a),2.029,PIVOT[2]+.936*cos(a)),(.386,.373,.133),
                  "turret",.018,rotation(y=angle))
        p.rounded((.983*sin(a),2.198,PIVOT[2]+.983*cos(a)),(.121,.073,.061),
                  "armor",.008,rotation(y=angle))
    for s,side in SIDES_LR:
        for i in range(5):
            a = .333+i*.245
            x,z = sin(a)*s,-cos(a)
            p.stud((x*1.072,1.912,PIVOT[2]+z*1.072),(x,.42,z),.014,"panel")
            p.stud((x*.97,2.18,PIVOT[2]+z*.97),(x,.42,z),.011,"panel")
        # A separate bank per cheek. The marker is the centre tube's cap.
        smoke = m.joint("Smoke"+side,(s*.889,2.135,-1.406))
        smoke.rounded((s*.745,1.944,-1.243),(.362,.171,.098),"armor",.016,rotation(y=-s*45))
        for i in (-1,0,1):
            tip = smoke.pivot+Vector((s*i*.083,0,i*.083))
            root = tip-Vector((s*.152,.194,-.165))
            smoke.lathe(root,tip,[(0,.054),(.175,.054),(.18,.046),(.87,.046),
                        (.88,.051),(1,.051)],"hull",16,top="trim")
            smoke.pipe(root.lerp(tip,.96),tip,.042,"trim",cap="coal",n=16)
        p.handle((s*.884,2.118,-.131),.234,.047,.012,"hull",rotation(y=90,z=-s*65))
        # Spring-base antennae either side of the rear stowage.
        x,z = s*.786,.061
        p.pipe((x,2.049,z),(x,2.236,z),.059,"armor",tip=.046,n=16)
        for i in range(5):
            y = 2.163+i*.017
            p.pipe((x,y,z),(x,y+.01,z),.061,"rubber",n=12)
        p.lathe((x,2.233,z),(x+s*.094,3.682,.225),[(0,.026),(.094,.012),
                (.12,.006),(1,.003)],"alloy",8)


def mantlet(m):
    p = m.joint("Cradle",GUN)
    p.rounded((0,2.048,-1.504),(.535,.324,.328),"canvas",.066)
    for i in range(4):
        z = -1.463-.051*i
        p.tube([(-.254,2.14,z),(-.267,1.993,z),(-.207,1.928,z),(-.068,1.886,z),
                (.094,1.899,z),(.218,1.928,z),(.253,1.995,z),(.251,2.149,z)],.017,"canvas")
    p.rounded((0,2.192,-1.506),(.548,.068,.361),"armor",.014,rotation(x=-7))
    for x in (-.226,.226):
        for z in (-1.428,-1.579):
            p.stud((x,2.225+(z+1.506)*.12,z),r=.012)
    # The 30 mm tube runs through guides tied to the 100 mm barrel. Both
    # emitters slide independently, the cross-piece elevates with the cradle.
    for x,r in ((MAIN[0],.059),(AUX[0],.101)):
        p.pipe((x,GUN[1],-1.607),(x,GUN[1],-1.776),r,"armor",cap="alloy",n=20)
    for z in (-2.737,-3.129):
        p.pipe((AUX[0],GUN[1],z+.034),(AUX[0],GUN[1],z-.034),.081,"panel",n=24)
        p.pipe((MAIN[0],GUN[1],z+.034),(MAIN[0],GUN[1],z-.034),.045,"panel",n=20)
        p.rounded((.021,GUN[1],z),(.149,.067,.067),"panel",.007)
    p.pipe((MAIN[0],GUN[1],-2.755),(MAIN[0],GUN[1],-3.117),.041,"hull",n=18)
    for name,tip,radius,bore in (("Emitter",MAIN,.03,.015),("AuxEmitter",AUX,.068,.05),
                                 ("CoaxEmitter",(-.207,2.09,-1.83),.022,.004)):
        barrel = m.joint(name,tip)
        start = (tip[0],tip[1],-1.525)
        barrel.lathe(start,tip,[(0,radius*1.243),(.263,radius*1.02),
                     (.845,radius),(.957,radius)],"hull",24)
        # Local muzzle finish. World-space powder would darken the entire bow.
        length = tip[2]-start[2]
        barrel.lathe((tip[0],tip[1],tip[2]-.046*length),tip,
                     [(0,radius),(.93,radius),(1,.958*radius),(1,bore),(.136,bore)],
                     "alloy",24,top="night",side={(3,i):"coal" for i in range(24)})
    aux = m.parts["AuxEmitter"]
    aux.pipe((AUX[0],AUX[1],-3.439),(AUX[0],AUX[1],-3.482),.074,"panel",n=24)


def bow(m):
    p = m.parts["Detail"]
    # Stowed vane, bottom seam and folded operating arms on both corners.
    p.pipe((-1.06,.982,-3.591),(1.06,.982,-3.591),.019,"weld")
    p.bar((-1.065,1.523,-3.91),(1.065,1.523,-3.91),.026,.041,"armor")
    for z in (-3.844,-3.717):
        y = glacis(0,z).y
        p.rounded((0,y,z),(2.024,.031,.067),"panel",.006,GLACIS)
        studs(p,(-.968,y+.012,z),(.968,y+.012,z),13,.012,axis=(0,1,0))
    for z in (-2.452,-3.634):
        y = glacis(0,z).y
        p.bar((-.929,y,z),(.929,y,z),.017,.02,"weld")
    # The removable glacis panel slopes uniformly back to the driver's row.
    p.block(glacis(0,-3.044),(1.823,.018,1.16),"panel",.016,GLACIS)
    for z in (-2.497,-3.591):
        y = glacis(0,z).y+.006
        studs(p,(-.919,y,z),(.919,y,z),11,.012,axis=(0,1,0))
    for s in SIDES:
        x = s*.869
        for i in range(7):
            p.stud(glacis(x,-3.528+.161*i)+Vector((0,.007,0)),r=.012)
        p.rounded((s*1.092,1.291,-3.602),(.105,.157,.156),"armor",.01)
        p.pipe((s*1.051,1.321,-3.627),(s*1.252,1.321,-3.627),.063,"hull",cap="alloy",n=18)
        p.bar((s*1.206,1.308,-3.646),(s*1.109,1.507,-3.798),.062,.037,"hull",.007)
        p.bar((s*1.156,1.325,-3.636),(s*1.127,1.487,-3.337),.048,.033,"armor")
        p.ring((s*.846,.646,-3.003),.061,.018,"alloy",rotation(z=90),18)
        p.pipe((s*.846,.607,-2.899),(s*.846,.679,-3.057),.033,"armor")
        # A dark filtered lamp on vehicle right, clear lamp to the left.
        x = s*.513
        p.rounded(glacis(x,-3.414),(.247,.062,.197),"armor",.015,GLACIS)
        p.pipe((x,1.687,-3.334),(x,1.687,-3.518),.08,"armor",cap="trim",n=20)
        p.pipe((x,1.687,-3.515),(x,1.687,-3.53),.063,"alloy",cap="lamp" if s<0 else "glass",n=18)
        for z in (-3.542,-3.34):
            p.handle(glacis(x,z)-Vector((0,.011,0)),.215,.214,.011,"hull")
        for u in (-.086,.086):
            p.pipe((x+u,1.776,-3.542),(x+u,1.802,-3.34),.009,"armor",n=6)
        p.tube([(x,1.615,-3.32),(x,1.652,-3.148),(s*.822,1.715,-2.562),
                (s*.821,1.722,-2.452)],.008,"trim",6)
    for x,name in ((-.747,"BowL"),(0,"Driver"),(.747,"BowR")):
        pivot = glacis(x,-1.712)
        lid = m.joint(name+"Hatch",pivot)
        c = glacis(x,-1.968)
        lid.pipe(c+GLACIS @ Vector((0,-.021,0)),c+GLACIS @ Vector((0,.034,0)),.249,"panel",n=32)
        p.ring(c,.255,.013,"armor",GLACIS)
        lid.ring(c+GLACIS @ Vector((0,.029,0)),.238,.008,"weld",GLACIS)
        lid.pipe(pivot-Vector((.131,0,0)),pivot+Vector((.131,0,0)),.038,"armor",n=14)
        lid.handle(glacis(x,-2.087)+Vector((0,.028,0)),.109,.025,.009,"armor",GLACIS)
        for a,b in circle(6):
            lid.stud(c+GLACIS @ Vector((a*.199,.03,b*.199)),r=.009)
        for d in SIDES:
            g = glacis(x+d*.148,-2.236)
            rot = rotation(x=-7,y=-d*26)
            p.rounded(g+Vector((0,.017,0)),(.215,.082,.077),"armor",.008,rot)
            p.block(g+rot @ Vector((0,.027,-.038)),(.162,.044,.014),"glass",.004,rot)
            p.rounded(g+rot @ Vector((0,.062,-.01)),(.221,.013,.105),"hull",.004,rot)


def bow_guns(m):
    p = m.parts["Detail"]
    for s,side in SIDES_LR:
        x = s*1.275
        axis = (x,1.612,-2.756)
        base = m.joint("Bow"+side+"Turret",axis)
        base.pipe((x,1.373,axis[2]),axis,.134,"armor",n=20)
        pitch = m.joint("Bow"+side+"Cradle",axis)
        pitch.bulb(axis,(.146,.131,.149),"armor",20,11)
        pitch.ring((x,1.612,-2.889),.068,.011,"canvas",rotation(x=90),20)
        pitch.pipe((x,1.612,-2.846),(x,1.612,-2.937),.053,"canvas",tip=.041,cap="coal",n=16)
        gun = m.joint("Bow"+side+"Emitter",(x,axis[1],-3.247))
        gun.lathe((x,axis[1],axis[2]-.132),gun.pivot,[(0,.026),(.243,.026),
                  (.258,.017),(.892,.014),(.901,.019),(1,.023),(1,.005),(.941,.005)],
                  "alloy",14,top="night")
        # Deflector tubes run above and outside the gunners' fields of fire.
        p.tube([(s*u,y,z) for u,y,z in ((1.019,1.578,-3.697),(1.103,1.793,-3.44),
                (1.239,1.826,-2.973),(1.338,1.801,-2.62),(1.377,1.691,-2.528))],.012,"panel",8)
        p.tube([(s*u,y,z) for u,y,z in ((1.146,1.402,-3.538),(1.526,1.439,-3.193),
                (1.471,1.673,-2.737),(1.407,1.684,-2.551))],.013,"armor",8)


def stations(m):
    p = m.parts["Turret_Detail"]
    for x,name in ((-.419,"Gunner"),(.397,"Commander")):
        commander = name=="Commander"
        y = 2.295 if commander else 2.241
        z = -.334
        p.pipe((x,2.199,z),(x,y,z),.34 if commander else .29,"armor",n=36)
        p.ring((x,y,z),.277,.011,"weld")
        lid = m.joint(name+"Hatch",(x,y+.025,-.075))
        lid.lathe((x,y-.006,z),(x,y+.041,z),[(0,.263),(.834,.263),(1,.248)],"panel",32)
        lid.pipe((x-.118,y+.024,-.075),(x+.118,y+.024,-.075),.031,"armor",n=14)
        lid.handle((x,y+.038,z-.118),.129,.032,.009,"armor")
        lid.pipe((x-.131,y+.033,z+.071),(x-.131,y+.059,z+.071),.037,"armor",n=14)
        for a,b in circle(8):
            lid.stud((x+.223*a,y+.038,z+.223*b),r=.01)
        for j in (-1,0,1):
            a = j*.609
            u,v = x+.302*sin(a),z-.302*cos(a)
            rot = rotation(y=-a*180/pi)
            p.rounded((u,y+.021,v),(.139,.086,.084),"armor",.01,rot)
            p.block(Vector((u,y+.031,v))+rot @ Vector((0,0,-.041)),(.114,.042,.012),"glass",.004,rot)
            p.block((u,y+.067,v),(.151,.013,.095),"hull",.004,rot)
    # Commander's illuminator swivels on its own bearing. The gunner's
    # periscopic housing and small white search lamp sit across the gun.
    sight = m.joint("Sight",(.414,2.223,-.91))
    sight.rounded((.414,2.305,-.91),(.247,.222,.29),"hull",.021)
    sight.pipe((.414,2.35,-1.019),(.414,2.35,-1.137),.112,"armor",cap="glass",n=24)
    sight.ring((.414,2.35,-1.137),.106,.013,"panel",rotation(x=90),24)
    sight.pipe((.338,2.316,-.836),(.338,2.383,-.836),.048,"armor",n=12)
    sight.handle((.414,2.401,-.918),.181,.044,.009,"armor")
    p.rounded((-.365,2.29,-.945),(.229,.169,.288),"armor",.017)
    p.rounded((-.365,2.292,-1.089),(.178,.115,.019),"glass",.006)
    p.rounded((-.365,2.368,-1.025),(.251,.025,.201),"panel",.005)
    p.pipe((-.365,2.369,-.907),(-.365,2.469,-.907),.025,"alloy",n=12)
    p.pipe((-.365,2.456,-.858),(-.365,2.456,-.987),.074,"armor",cap="lamp",n=18)
    p.ring((-.365,2.456,-.985),.07,.009,"hull",rotation(x=90),20)
    p.rounded((0,2.231,-.124),(.21,.036,.347),"panel",.009)
    p.rounded((0,2.254,-.031),(.178,.022,.105),"armor",.005)
    p.rounded((-.018,2.235,-.926),(.221,.031,.253),"panel",.006)
    for z in (-.794,-1.059):
        p.pipe((-.118,2.249,z),(.089,2.249,z),.014,"armor")
    for s in SIDES:
        p.pipe((s*.641,2.223,-.888),(s*.641,2.243,-.888),.074,"armor",n=14)
        p.handle((s*.641,2.242,-.888),.097,.027,.008,"hull")


def bmp3():
    m = Assembly("RivalIFV",dict(hull="49543d",armor="3c4734",panel="526045",turret="414f39",
                                 skirt="565d44",canvas="39372b",hub="464d37",grip="444d37",weld="49543e",
                                 timber="655f4c"),
                 deck=OLIVE_DECK)
    hull(m)
    m.joint("Detail")
    running_gear(m)
    passage(m)
    fenders(m)
    engine_deck(m)
    turret(m)
    mantlet(m)
    bow(m)
    bow_guns(m)
    stations(m)
    for name,pivot in dict(Driver=(0,.918,-1.937),Gunner=(-.432,1.266,-.387),
                           Commander=(.432,1.266,-.387)).items():
        m.joint("Seat"+name,pivot)
    riders = [(s*.771,.914,-1.93) for s in SIDES]+[(i*.477,.914,.793) for i in range(-2,3)]
    for i,seat in enumerate(riders):
        m.joint("SeatPassenger"+str(i),seat)
    m.joint("TailLight",(1.261,1.662,3.2))
    breach(m,(1.084,1.789,2.502),.412)
    debris(m,1.525,3.245)
    for tag in ("Emitter","AuxEmitter","CoaxEmitter","BowLEmitter","BowREmitter"):
        part = m.parts[tag]
        assert abs(min(v[2] for v in part.verts)-part.pivot.z)<.0001, tag
    assert m.parts["Cradle"].pivot.xy==m.parts["Emitter"].pivot.xy
    assert abs(max(abs(v[0]) for v in m.body.verts)-1.6)<.001
    return m


def master():
    # Keep the rubbed patches at the tie-downs and the climb over the
    # shoulder. The rest of the side plate collects dust and vertical runs.
    bmp3().build(broken=.8,dust=1.05,service=.95,
                 wear=[((0,1.946,1.801),(1.6,2.5,6.5)),((.397,.334,2.318),(2.5,2.5,7)),
                       ((-.419,.334,2.271),(2.5,2.5,7)),((.36,-2.194,1.808),(2.8,.89,6)),
                       ((-.36,-2.194,1.808),(2.8,.89,6)),((0,-3.18,1.564),(2.4,6,2.6)),
                       *[((s*1.467,1.52,1.689),(5.4,3.8,5.6)) for s in SIDES],
                       *[((s*1.467,-1.135,1.685),(5.4,4.7,6.)) for s in SIDES],
                       *[((s*1.538,.516,1.323),(6.,2.2,3.7)) for s in SIDES]],
                 fuel=[(1.25,-1.416,1.804),(-1.152,-2.739,1.804)],
                 exhaust=((1.491,-2.392,1.333),(3.1,.98,3.5)))
