"""Russian TOS-1A BM-1, RivalTOS1A. Metres, facing field -Z.

The BM-1 data sheet measures the 7.24 m length over the rear supports,
width 3.58 over the skirts, height 3.073 over the roof fittings and
470 mm belly clearance. Three crew.
https://vpk.name/library/f/solncepek.html
https://roe.ru/pdfs/pdf_4470.pdf#page=1
T-72 running gear, 97 steel links per side, 137 mm pitch and 580 mm width.
http://miltorg.com/gusenichnaja-tehnika/t-72
https://www.theworldwars.net/weapons/entry.php?b=land&m=t-72
Hull smoke, crew hatches and side enclosures
https://www.armyrecognition.com/military-products/army/artillery-vehicles-and-weapons/multiple-launch-rocket-systems/tos-1a-russia-uk
https://btvt.info/1inservice/tos1a.files/image014.jpg
Fore and aft views, deck, towing ropes, blade and raised stabilisers
https://commons.wikimedia.org/wiki/File:Heavy_flamethrower_system_%22Solntsepyok%22_during_the_%22Armiya_2020%22_exhibition_(front_view).jpg
https://commons.wikimedia.org/wiki/File:Heavy_flamethrower_system_%22Solntsepyok%22_during_the_%22Armiya_2020%22_exhibition_(rear_view).jpg
https://commons.wikimedia.org/wiki/File:TOS-1A_ParkPatriot_at_Army-2016.jpg
Level travel profile, raised box, side relief and rear pivot
https://tank-afv.com/coldwar/ussr/photos/Moscow_Victory_Parade_2010_-_Training_on_May_4_-TOS1A.jpg
https://commons.wikimedia.org/wiki/File:TOS-1A_Army-2016.jpg
https://photo.weaponsystems.net/image/s-carousel/c-640-400/n-ar_mrl_tos-1a_p07.jpg/--/img/ws/ar_mrl_tos-1a_p07.jpg

The roller midpoint is the origin. Pack offsets, periscopes, small roof
fittings, support travel and seat positions are visual estimates. The
front and rear closures are removed as on the field vehicle. Tube markers
run left to right from the top row for the game's firing animation.
"""
from functools import partial
from math import atan2, cos, pi, sin

from armour import Assembly, OLIVE_DECK, SIDES, Vector, breach, circle, debris, rotation
from mesh import octagon
from ural4320 import side_plate
from armour import wheel as tank_wheel


NOSE,STERN = -3.54,3.70
DECK = 1.392
PAN = (0,1.428,-.126)
PIVOT = (0,1.795,2.184)
TIP = (0,2.558,-2.163)
BACK = 1.584
RAM = (0,1.714,1.522)
ROD = (0,2.034,.456)
FOOT = Vector((0,-.8,.6))


def casting(p,s,r,w,teeth=0,*,steel=False,game=False):
    """Twin tyres flanking the steel shoe's centre guide, a dished
    pressing with eight recessed lobes, and a double-ring rear sprocket."""
    x,y,z = p.pivot
    def axle(t):
        return (x+s*t,y,z)
    if teeth:
        if not game:
            tank_wheel(p,s,r,w,teeth,steel=True)
            return
        p.pipe(axle(-.23),axle(.23),r*.41,"alloy",n=18)
        for half in SIDES:
            dx = half*w*.442
            p.pipe(axle(dx-.027),axle(dx+.027),r*.883,"hub",n=2*teeth)
            for a,b in circle(teeth):
                p.block((x+s*dx,y+a*r*.947,z+b*r*.947),(.052,r*.204,r*.18),
                        "hub",rot=rotation(x=atan2(b,a)*180/pi))
        p.pipe(axle(w*.461),axle(w*.534),r*.32,"hub",cap="alloy",n=16)
        return
    road = "_Roll" in p.name
    n = 24 if game else 40
    for sign in SIDES:
        a = sign*.126
        p.lathe(axle(a-.073),axle(a+.073),[(0,r*.946),(.11,r),(.906,r),
                (1,r*.957),(1,r*.81)],"rubber" if road else "hub",n)
    p.lathe(axle(-.203),axle(.222),[(0,r*.808),(.916,r*.807),(.968,r*.876),
            (1,r*.858),(1,r*.79),(.962,r*.738),(.903,r*.673),(.887,r*.361)],"hub",n)
    p.lathe(axle(.149),axle(.273),[(0,r*.377),(.387,r*.358),(.479,r*.254),
            (.791,r*.251),(.918,r*.224),(1,r*.143)],"hub",20 if game else 32)
    # Shallow flared scallops on the visible outer web. Keep their shape
    # in the moving version while dropping the separate lip welds.
    for a,b in circle(8):
        u,v = y+a*r*.551,z+b*r*.551
        p.pipe((x+s*.161,u,v),(x+s*.196,u,v),r*.154,"hub",
               tip=r*.138,cap="armor",n=8 if game else 16)
        if not game:
            p.ring((x+s*.193,u,v),r*.145,.008,"hub",rotation(z=90),16)
            p.stud((x+s*.211,y+r*.305*a,z+r*.305*b),(s,0,0),.014,"alloy")
    if not game:
        for a,b in circle(6):
            p.stud((x+s*.258,y+a*.065,z+b*.065),(s,0,0),.01,"steel")
        p.ring(axle(.216),r*.815,.009,"weld",rotation(z=90),40)


def running(m):
    pitch = .137
    stations = tuple((i/5-.5)*(4.27-pitch) for i in range(6))
    m.tracks(gauge=1.395,roller=.375,stations=stations,pitch=pitch,teeth=14,links=97,
             lift=.289,stroke=.09,width=.58,rear_drive=True,steel=True,
             wheel_builder=casting,running_wheel=partial(casting,game=True))
    d = m.parts["Detail"]
    for s,tag in zip(SIDES,"LR"):
        for z in (-1.677,.004,1.624):
            d.pipe((s*1.052,.912,z),(s*1.389,.912,z),.106,"alloy",n=16)
            for x in (1.266,1.523):
                d.pipe((s*(x-.059),.912,z),(s*(x+.059),.912,z),.109,"rubber",cap="hub",n=20)
        for i in (0,1,5):
            z = stations[i]
            d.pipe((s*1.111,.932,z-.242),(s*1.111,.673,z-.113),.059,"armor")
            arm = m.parts[f"Arm{tag}{i}_Detail"]
            arm.pipe((s*1.111,.716,z-.136),(s*1.111,.474,z-.019),.028,"alloy")


def hull(m):
    p = m.body
    # Cut the lower bow back to accept the folded spade. The glacis
    # ascends between two nearly flat rows of fuel cells and tool lockers.
    p.hull([(.47,2.036,5.515,.046,0,.264),(.907,2.178,6.586,.043,0,-.062),
            (1.37,2.214,5.31,.061,0,.569)],"armor")
    p.hull([(1.131,3.426,5.698,.055,0,.33),(DECK,3.446,5.21,.069,0,.624)],"hull")
    p.rounded((0,1.152,-2.717),(2.106,.102,1.381),"hull",.018,rotation(x=-20))
    p.pipe((0,1.366,PAN[2]),PAN,1.167,"alloy",n=56)
    for s in SIDES:
        # Curved steel fender, bolted flexible front lip and two side
        # returns. Air remains visible over the idler from the front.
        fold = [(1.37,-2.196),(1.358,-2.757),(1.331,-2.963),(1.285,-3.136),
                (1.201,-3.271),(1.111,-3.36),(.972,NOSE)]
        side_plate(p,s*1.411,.721,fold+[(y-.039,z+.016) for y,z in fold[::-1]],"hull")
        for x in (1.073,1.748):
            side_plate(p,s*x,.033,[(1.354,-2.762),(1.321,-2.967),(1.269,-3.136),
                       (1.192,-3.271),(.948,-3.526),(.853,-3.421),(.782,-2.763)],"skirt")
        side_plate(p,s*1.412,.708,[(1.181,-3.282),(.962,NOSE),(.883,NOSE),
                   (1.096,-3.257)],"rubber")
        p.rounded((s*1.427,1.265,.137),(.641,.234,5.234),"hull",.018)
        p.rounded((s*1.388,1.207,2.924),(.608,.22,.932),"hull",.036)
        # Six detachable skirt panels with a shorter trailing guard.
        for i in range(6):
            z = -2.302+i*.858
            p.rounded((s*1.739,1.019,z),(.068,.58,.848),"skirt",.011)
        side_plate(p,s*1.725,.055,[(1.262,2.429),(1.191,3.211),(1.061,3.34),
                   (.957,3.19),(.807,2.429)],"armor")
    m.hit("Hull",(0,.949,-.804),(3.37,.978,5.167))
    m.hit("Engine",(0,.943,2.523),(3.271,.961,1.652))


def supports(m):
    # A positive local X rotation lowers the central blade. At +55 degrees
    # its cutting edge is on the ground. Each rear shoe slides along FOOT.
    d = m.parts["Detail"]
    blade = m.joint("Blade",(0,.892,-3.373))
    rake = rotation(x=29.5)
    c = Vector((0,.673,-2.986))
    blade.rounded(c,(1.955,.054,.882),"armor",.013,rake,cut=.055)
    blade.block(c+rake@Vector((0,-.015,.413)),(1.97,.066,.081),"alloy",.008,rake)
    for i in range(-2,3):
        x = i*.391
        blade.block(c+rake@Vector((x,-.037,0)),(.046,.052,.804),"hull",.006,rake)
        blade.stud(c+rake@Vector((x,-.051,.406)),rake@Vector((0,-1,0)),.014,"steel")
        d.pipe((x-.091,.892,-3.373),(x+.091,.892,-3.373),.051,"armor",n=14)
        blade.pipe((x-.044,.892,-3.373),(x+.044,.892,-3.373),.057,"panel",n=14)
    for s,tag in zip(SIDES,"LR"):
        foot = Vector((s*1.107,.72,STERN-.24))
        leg = m.joint("Leg"+tag,foot)
        leg.pipe(foot-FOOT*.065,foot,.3,"armor",cap="alloy",n=36)
        leg.pipe(foot-FOOT*.124,foot-FOOT*.056,.164,"hub",tip=.252,n=24)
        leg.pipe(foot-FOOT*.798,foot-FOOT*.119,.112,"steel",n=20)
        d.pipe(foot-FOOT*.704,foot-FOOT*.101,.152,"armor",n=22)
        d.pipe(foot-FOOT*.168,foot-FOOT*.098,.162,"hub",n=24)
        d.rounded((s*1.101,1.004,3.122),(.392,.478,.421),"armor",.054)
        for a in SIDES:
            d.pipe((s*1.096+a*.144,1.216,3.074),(s*1.096+a*.144,1.278,3.074),
                   .037,"hub",cap="alloy",n=12)


def bow(m):
    p = m.parts["Detail"]
    rake = rotation(x=-20)
    def at(x,u,t=.059):
        return Vector((0,1.152,-2.717))+rake@Vector((x,t,u))
    for i in range(-2,3):
        x = i*.272
        p.rounded(at(x,-.314),(.257,.029,.53),"panel",.006,rake)
        p.block(at(x,-.584,.083),(.198,.027,.049),"armor",.004,rake)
        for u in (-.512,-.118):
            p.stud(at(x,u,.078),rake@Vector((0,1,0)),.011)
    for i in range(5):
        p.block(at(0,.067+.079*i,.083),(.91,.028,.026),"hull",.005,rake)
    p.rounded(at(0,.548,.069),(.506,.071,.241),"armor",.012,rake)
    p.rounded(at(0,.523,.104),(.327,.041,.117),"hub",.006,rake)
    p.block(at(0,.466,.106),(.289,.029,.014),"optic",.004,rake)
    p.pipe((.312,1.364,-1.732),(.312,1.427,-1.732),.307,"armor",cap="night",n=36)
    lid = m.joint("DriverHatch",(.592,1.446,-1.674))
    lid.lathe((.312,1.415,-1.732),(.312,1.467,-1.732),[(0,.303),(.572,.304),
              (1,.277)],"hull",36)
    lid.handle((.233,1.464,-1.773),.146,.04,.011,"panel")
    lid.rounded((.559,1.445,-1.673),(.147,.052,.082),"armor",.011)
    p.pipe((.592,1.364,-1.674),(.592,1.484,-1.674),.044,"hub",cap="armor",n=16)
    for s,tag in zip(SIDES,"LR"):
        # Two smoke cups on each outer shoulder of the glacis, fixed in
        # hull space. The centre of the paired mouths is the effect anchor.
        bank = m.joint("Smoke"+tag,(s*.746,1.457,-2.693))
        p.rounded(at(s*.741,.281,.115),(.313,.148,.264),"armor",.019,rake)
        for j in SIDES:
            a = Vector((s*(.682+j*.064),1.307,-2.411))
            b = bank.pivot+Vector((s*j*.072,0,0))
            bank.pipe(a,b,.055,"armor",n=18)
            bank.pipe(a.lerp(b,.736),b,.061,"hull",cap="coal",n=18)
            bank.pipe(a.lerp(b,.978),b.lerp(a,-.009),.044,"trim",cap="alloy",n=16)
            bank.pipe(a.lerp(b,.342),a.lerp(b,.391),.062,"steel",n=14)
        bank.tube([(s*.633,1.309,-2.424),(s*.598,1.282,-2.376),
                   (s*.612,1.315,-2.226)],.014,"rubber",8)
        # Headlights, folded guard rods, bolted skirts and towing eyes.
        x = s*.957
        p.rounded(at(x,-.128,.098),(.237,.126,.313),"armor",.021,rake)
        p.pipe((x,1.244,-2.721),(x,1.244,-2.968),.112,"hub",cap="lamp" if s<0 else "coal",n=24)
        p.ring((x,1.244,-2.962),.11,.013,"armor",rotation(x=90),24)
        for z,y in ((-2.774,1.166),(-2.976,1.119)):
            p.tube([(x+s*dx,h,z) for dx,h in ((-.143,y),(-.143,1.351),
                    (-.096,1.392),(.101,1.392),(.15,1.351),(.15,y))],.012,"armor",8)
        for dx in (-.089,.089):
            p.pipe((x+dx,1.393,-2.786),(x+dx,1.393,-2.976),.011,"armor",n=8)
        p.rounded(at(s*.658,-.31,.084),(.149,.095,.267),"armor",.018,rake)
        p.ring(at(s*.658,-.298,.162),.073,.024,"alloy",rotation(z=90),18)
        p.tube([(s*.629,1.196,-2.987),(s*.535,1.229,-2.924),
                (s*.313,1.189,-2.964),(.003,1.154,-2.971)],.028,"steel",10)
        p.pipe((s*.48,1.221,-2.939),(s*.608,1.204,-2.98),.04,"armor",n=12)
        for i in range(9):
            x = s*(1.124+i*.072)
            p.stud((x,1.326,-2.977),(0,.922,-.388),.011)
        for x in (1.209,1.43,1.645):
            p.tube([(s*x,h,z) for h,z in ((1.363,-2.711),(1.344,-2.962),
                    (1.297,-3.132),(1.196,-3.264))],.012,"panel",7)


def shelves(m):
    d = m.parts["Detail"]
    for s in SIDES:
        for i in range(6):
            z = -2.302+i*.858
            x = s*1.769
            for h in (.828,1.174):
                for u in (-.342,.342):
                    d.stud((x,h,z+u),(s,0,0),.012)
            for u in (-.22,.22):
                d.pipe((s*1.731,1.308,z+u-.072),(s*1.731,1.308,z+u+.072),
                       .022,"hub",cap="steel",n=10)
            if i:
                # The strap turns over the plate joint. Its two fixings
                # are the outermost points across the removable shields.
                d.rounded((s*1.771,1.162,z-.429),(.024,.151,.078),"armor",.006)
                for y in (1.119,1.209):
                    d.pipe((s*1.781,y,z-.429),(s*1.79,y,z-.429),.014,"steel",n=6)
            if i<5:
                u = z+.082
                d.rounded((s*1.426,1.394,u),(.603,.048,.837),"panel",.012)
                for k in (-1,0,1):
                    d.rounded((s*(1.426+k*.156),1.423,u),(.046,.018,.605),"hull",.007)
                for v in (-.236,.236):
                    d.pipe((s*1.691,1.427,u+v-.067),(s*1.691,1.427,u+v+.067),.019,"alloy")
                    d.rounded((s*1.164,1.423,u+v),(.071,.032,.106),"armor",.006)
                    d.stud((s*1.166,1.442,u+v),r=.012,tile="steel")
        for z in (-1.906,.911):
            d.pipe((s*1.384,1.41,z),(s*1.384,1.449,z),.099,"armor",cap="panel",n=18)
            d.handle((s*1.384,1.449,z),.093,.025,.009,"armor")
        d.rounded((s*1.423,1.278,2.284),(.611,.144,.753),"hull",.021)
        d.rounded((s*1.441,1.346,2.933),(.538,.095,.528),"panel",.017)
        d.pipe((s*1.446,1.226,3.332),(s*1.446,1.226,3.415),.062,"armor",cap="red",n=18)
        d.ring((s*1.446,1.226,3.418),.057,.008,"trim",rotation(x=90),18)
    # Port exhaust grille, starboard self-recovery log with two clamps.
    d.block((-1.751,1.207,1.983),(.043,.203,.568),"night",.007)
    for j in range(8):
        d.block((-1.777,1.199,1.746+j*.069),(.018,.158,.028),"hub",.005,rotation(y=17))
    d.rounded((-1.698,1.332,1.987),(.165,.049,.646),"hull",.009)
    d.lathe((1.553,1.527,.838),(1.539,1.489,3.304),[(0,.114),(.074,.118),(.416,.113),
            (.734,.119),(.982,.118),(1,.106)],"bark",18,top="timber")
    d.pipe((1.553,1.527,.845),(1.553,1.527,.834),.102,"timber",n=18)
    for i in range(7):
        a = i*.401
        d.tube([(1.553+.113*cos(a),1.528+.113*sin(a),.862),
                (1.548+.111*cos(a+.056),1.514+.111*sin(a+.056),1.773),
                (1.539+.116*cos(a),1.489+.116*sin(a),3.268)],.006,"woodgrain",5)
    for z in (1.186,2.931):
        y = 1.527-.0154*(z-.838)
        d.ring((1.548,y,z),.123,.013,"armor",rotation(x=90),18)
        d.rounded((1.548,1.401,z),(.287,.059,.067),"hub",.011)
    m.joint("TailLight",(1.446,1.226,3.425))


def engine_deck(m):
    p = m.parts["Detail"]
    # Hinged centre access panel, two banks of radiator shutters and the
    # smaller bolted inspection covers on the rear slope.
    p.rounded((0,1.406,1.587),(1.944,.041,.787),"panel",.011,cut=.074)
    for s in SIDES:
        p.pipe((s*.65,1.423,1.679),(s*.65,1.457,1.679),.181,"armor",cap="hull",n=20)
        p.handle((s*.65,1.455,1.679),.131,.031,.011,"armor")
        p.rounded((s*.483,1.413,2.531),(.929,.039,.955),"armor",.009,top="night")
        for i in range(19):
            p.block((s*.483,1.445,2.107+i*.047),(.858,.024,.038),"hub",.004,rotation(x=31))
        for x in (.064,.483,.905):
            p.block((s*x,1.471,2.533),(.019,.024,.932),"hull",.004)
        for z in (2.083,2.977):
            p.block((s*.483,1.462,z),(.941,.036,.034),"panel",.005)
            for i in range(5):
                p.stud((s*(.078+.203*i),1.481,z),r=.01)
        p.pipe((s*.556,1.402,3.178),(s*.855,1.402,3.178),.029,"hub",cap="steel",n=12)
        p.rounded((s*.814,1.123,3.211),(.246,.219,.154),"armor",.021)
        p.ring((s*.807,1.188,3.308),.079,.024,"alloy",rotation(z=90),18)
        p.rounded((s*.318,.804,3.244),(.349,.058,.321),"armor",.022,rotation(x=90))
        p.pipe((s*.317,.866,3.208),(s*.317,.866,3.269),.135,"hub",cap="panel",n=20)
        for a,b in circle(8):
            p.stud((s*.317+.108*a,.866+.108*b,3.27),(0,0,1),.012,"steel")
    p.tube([(-1.313,1.411,3.04),(-.902,1.347,3.22),(-.321,1.389,3.23),
            (.278,1.355,3.247),(.912,1.331,3.241),(1.367,1.393,3.012)],.034,"alloy",10)
    p.tube([(-.797,1.214,3.337),(-.172,1.179,3.347),(.124,1.056,3.347),
            (.187,.803,3.359),(.058,.663,3.331),(-.232,.627,3.318),
            (-.448,.769,3.301),(-.236,.982,3.311),(.728,1.207,3.334)],.026,"steel",10)


def turntable(m):
    p = m.joint("Turret",PAN)
    d = m.joint("Turret_Detail",PAN)
    z = PAN[2]
    p.lathe(PAN,(0,1.765,z),[(0,1.163),(.132,1.181),(.224,1.165),
            (.246,1.104),(.733,.917),(1,.746)],"turret",48)
    d.ring((0,1.466,z),1.171,.015,"panel",n=48)
    for a,b in circle(28):
        d.stud((1.121*a,1.507,z+1.121*b),r=.012)
    # Two low hatch rings under the pack. The commander is on the right,
    # the gunner's day sight and rangefinder to the left.
    for s,tag in zip(SIDES,("Gunner","Commander")):
        x = s*.534
        p.lathe((x,1.638,-.398),(x,1.849,-.398),[(0,.367),(.316,.341),
                (.729,.336),(.754,.348),(1,.339),(1,.281)],"armor",32,top="night")
        lid = m.joint(tag+"Hatch",(x,1.874,-.109))
        lid.lathe((x,1.84,-.398),(x,1.903,-.398),
                  [(0,.304),(.546,.312),(.763,.302),(1,.26)],"turret",36)
        lid.handle((x,1.903,-.499),.126,.027,.009,"armor")
        for u in (-.11,.11):
            lid.block((x+u,1.87,-.168),(.051,.042,.149),"panel",.009)
            d.pipe((x+u-.054,1.874,-.109),(x+u+.054,1.874,-.109),.027,"hub")
        for i in range(-1,2):
            a = i*.602
            c = Vector((x+.314*sin(a),1.814,-.398-.314*cos(a)))
            rot = rotation(y=-a*180/pi)
            d.rounded(c,(.167,.133,.097),"armor",.014,rot)
            d.block(c+rot@Vector((0,.011,-.051)),(.131,.072,.014),"optic",.004,rot)
        d.handle((s*.982,1.572,-.264),.273,.081,.013,"panel",rotation(y=90,z=-s*57))
    sight = m.joint("Sight",(-.566,1.683,-.906))
    sight.rounded((-.566,1.725,-.906),(.293,.238,.163),"armor",.023)
    sight.rounded((-.566,1.743,-.989),(.225,.147,.043),"hub",.014)
    sight.rounded((-.566,1.749,-1.013),(.195,.109,.019),"optic",.008)
    d.pipe((.305,1.803,-.718),(.305,1.828,-.919),.107,"armor",cap="glass",n=24)
    d.ring((.305,1.828,-.918),.098,.009,"hub",rotation(x=90),24)
    # The shoulders rise as they leave the ring. Both arms have to sweep
    # over the self-recovery log on the right, even with the box horizontal.
    for s in SIDES:
        side_plate(p,s*.514,.166,[(1.664,.391),(1.593,.875),(1.681,1.482),
                   (1.715,2.221),(1.876,2.218),(1.904,1.086),(1.887,.681)],"turret")
        d.bar((s*.606,1.697,.763),(s*.606,1.795,2.166),.027,.058,"panel")
        p.pipe((s*.37,PIVOT[1],PIVOT[2]),(s*.986,PIVOT[1],PIVOT[2]),.094,"armor",n=24)
        d.pipe((s*.44,PIVOT[1],PIVOT[2]),(s*.61,PIVOT[1],PIVOT[2]),.115,"hub",n=24)
        d.pipe((s*.971,PIVOT[1],PIVOT[2]),(s*1.011,PIVOT[1],PIVOT[2]),.081,"panel",cap="alloy",n=18)
    p.pipe((-.441,PIVOT[1],PIVOT[2]),(.441,PIVOT[1],PIVOT[2]),.091,"hub",n=22)
    p.bar((-.465,RAM[1],RAM[2]),(.465,RAM[1],RAM[2]),.142,.141,"armor",.013)
    m.hit("Turret",(0,2.229,-.256),(2.167,1.584,3.817))


def lift(m):
    # Each half has its pivot at a different pin. The rod slides into the
    # barrel as the pack returns to its horizontal travel position.
    fixed,moving = m.parts["Turret"],m.parts["Cradle"]
    a,b = Vector(RAM),Vector(ROD)
    barrel = m.joint("LiftRam_Detail",a)
    rod = m.joint("LiftRod_Detail",b)
    barrel.pipe(a,a.lerp(b,.847),.089,"armor",n=20)
    rod.pipe(b,b.lerp(a,.816),.056,"silver",n=18)
    for t in (.056,.223,.766,.841):
        barrel.pipe(a.lerp(b,t-.024),a.lerp(b,t+.004),.099,"hub",n=20)
    for part,(_,y,z) in ((fixed,a),(moving,b)):
        part.pipe((-.174,y,z),(.174,y,z),.061,"steel",cap="hub",n=18)
        for s in SIDES:
            part.rounded((s*.126,y+.043,z),(.062,.179,.213),"armor",.014)


def ports(p,x,y,z,sign):
    # Square sheet cell with an actual circular cutout. Its inner edge
    # meets the rim of the recessed tube, leaving no flat black disk.
    n = 20
    start = len(p.verts)
    for a,b in circle(n,-pi*.75):
        k = max(abs(a),abs(b))
        p.verts.extend(((x+.1275*a/k,y+.131*b/k,z),(x+.118*a,y+.118*b,z)))
    for j in range(n):
        i = start+2*j
        k = start+2*((j+1)%n)
        p.face((i,k,k+1,i+1)[::sign],"armor")


def pack(m):
    q = m.joint("Cradle",PIVOT)
    p = m.joint("Emitter",TIP)
    h = TIP[1]
    # Individual tube lips and dark inner walls at both faces. One common
    # core and four folded edge strips close the long span in between.
    outline = octagon(2.126,.908,.079)
    q.sweep([[(x,h+y,z) for x,y in outline[::-1]] for z in (TIP[2]+.245,BACK-.235)],"mount")
    for i in range(24):
        row,col = divmod(i,8)
        x,y = (col-3.5)*.255,h+(1-row)*.262
        m.joint(f"Tube{i:02}",(x,y,TIP[2]))
        for sign,z in ((-1,TIP[2]),(1,BACK)):
            ports(p,x,y,z-sign*.014,sign)
            p.lathe((x,y,z-sign*.256),(x,y,z),[(0,.117),(.872,.117),(.938,.122),
                    (.983,.122),(1,.117),(1,.11),(.173,.11)],"tube",20,top="night",
                    side={(5,j):"coal" for j in range(20)})
    span = BACK-TIP[2]-.028
    mid = (BACK+TIP[2])/2
    for s in SIDES:
        q.rounded((s*1.042,h,mid),(.048,.831,span),"mount",.007)
        q.rounded((0,h+s*.419,mid),(2.047,.062,span),"mount",.008)
        # Chamfered corner rails and the bolted upper cover.
        for dy in (-.394,.394):
            q.block((s*1.032,h+dy,mid),(.088,.063,span),"mount",.006,
                    rotation(z=-s*(41 if dy>0 else -41)))
        q.block((s*1.066,h+.313,mid),(.026,.12,span-.049),"hull",.006)
        for i in range(18):
            z = -2.046+.205*i
            q.stud((s*1.079,h+.306,z),(s,0,0),.012,"steel")
        for z in (-1.461,-.342,.774):
            q.rounded((s*1.081,h+.317,z),(.061,.087,.134),"armor",.012)
            q.pipe((s*1.106,h+.333,z-.063),(s*1.106,h+.333,z+.063),.023,"hub",n=10)
        for z in (-1.991,1.309):
            for u in (-.124,.123):
                q.pipe((s*1.056,h+u,z),(s*1.089,h+u,z),.067,"panel",n=18)
                q.stud((s*1.091,h+u,z),(s,0,0),.014,"hub")
        q.handle((s*1.061,2.527,.119),.663,.068,.015,"panel",rotation(y=90,z=-s*90))
        q.tube([(s*1.065,2.257,-1.191),(s*1.137,2.245,-1.124),
                (s*1.126,2.312,-1.113),(s*1.065,2.341,-1.133)],.017,"armor",8)
        q.rounded((s*1.061,2.198,-1.918),(.043,.142,.163),"panel",.007)
        # Deep rear ears and short lower return on the front half.
        side_plate(q,s*.908,.141,[(2.147,-2.116),(2.095,-2.012),(2.034,-1.813),
                   (2.034,-.266),(2.146,-.119)],"mount")
        side_plate(q,s*.926,.121,[(2.221,.701),(1.975,.778),(1.721,2.118),
                   (1.733,2.229),(1.841,2.265),(1.946,2.126),(2.104,1.744),
                   (2.152,1.519),(2.269,1.401)],"mount")
        q.bar((s*.981,1.995,.816),(s*.981,PIVOT[1],PIVOT[2]),.045,.082,"edge",.009)
        q.pipe((s*.81,PIVOT[1],PIVOT[2]),(s*.972,PIVOT[1],PIVOT[2]),.108,"mount",n=22)
        for j in range(6):
            q.stud((s*.999,1.971-j*.028,.981+j*.192),(s,0,0),.014,"steel")
        q.rounded((s*.954,1.985,1.674),(.149,.262,.275),"hull",.014)
        q.ring((s*.958,1.937,1.769),.059,.011,"steel",rotation(z=90),14)
    q.rounded((0,1.989,1.651),(1.945,.135,.186),"mount",.014)
    q.block((0,2.048,1.572),(2.026,.108,.188),"armor",.009)
    for z in (-1.998,-1.327,-.697,.327,1.223):
        q.rounded((0,2.084,z),(1.911,.058,.097),"armor",.009)
    # Shallow lid, continuous longitudinal seams, strap fasteners and
    # lifting points. The crown of each lifting point is 3.073 m.
    q.rounded((0,3.009,mid),(2.021,.038,span-.058),"hull",.007,cut=.056)
    for s in SIDES:
        q.rounded((s*.891,3.031,mid),(.045,.018,span-.201),"panel",.005)
        for z in (-1.723,1.179):
            q.rounded((s*.837,3.046,z),(.135,.054,.157),"hull",.009)
            q.pipe((s*.787,3.052,z),(s*.917,3.052,z),.018,"hub",n=12)
        for i in range(9):
            q.stud((s*.891,3.036,-1.903+i*.407),r=.011)
    q.rounded((1.081,2.616,1.456),(.166,.234,.207),"mount",.013)
    q.pipe((1.125,2.632,1.494),(1.125,2.632,1.683),.089,"hub",cap="lamp",n=20)
    q.ring((1.125,2.632,1.683),.083,.009,"armor",rotation(x=90),20)


def tos1a():
    m = Assembly("RivalTOS1A",dict(hull="555f46",armor="47503b",panel="5a654b",
                 turret="4c583f",skirt="505a43",hub="505940",grip="4c5540",weld="4f5a43",
                 mount="4a543e",edge="586448",tube="3a4032",bark="504832",
                 timber="877156",woodgrain="62573d"),
                 deck=dict(OLIVE_DECK,tube="393c28",mount="43442c",edge="494a31"))
    m.joint("Detail")
    hull(m)
    running(m)
    supports(m)
    bow(m)
    shelves(m)
    engine_deck(m)
    turntable(m)
    pack(m)
    lift(m)
    for role,at in dict(Driver=(0,.88,-1.815),Gunner=(-.534,1.18,-.398),
                        Commander=(.534,1.21,-.398)).items():
        m.joint("Seat"+role,at)
    breach(m,(.455,1.444,2.411),.446)
    debris(m,1.677,3.368)
    exits = [m.parts[f"Tube{i:02}"].pivot for i in range(24)]
    assert len({tuple(v) for v in exits})==24 and all(abs(v.z-TIP[2])<.0001 for v in exits)
    assert abs(min(v[2] for v in m.parts["Emitter"].verts)-TIP[2])<.0001
    # These are folded overall dimensions, including the removable skirts.
    visible = [v for tag,p in m.parts.items() if tag not in ("Breach","Debris") for v in p.verts]
    assert abs(max(v[2] for v in visible)-min(v[2] for v in visible)-7.24)<.001
    assert abs(max(abs(v[0]) for v in visible)-1.79)<.001
    assert abs(max(v[1] for v in visible)-3.073)<.001
    return m


def master():
    # The weather shader samples object coordinates, with +Y at the bow.
    tos1a().build(dust=.78,service=.9,
                  wear=[((s*.534,.398,1.865),(2.93,2.93,6.6)) for s in SIDES]+
                       [((s*1.107,-3.39,.845),(3.4,4.7,3.2)) for s in SIDES]+
                       [((.312,1.732,1.466),(2.65,2.71,6.6)),
                        ((-1.602,1.371,1.367),(4.1,2.65,4.71)),
                        ((1.578,2.512,1.334),(4.1,2.65,4.71))],
                  fuel=[(-1.384,1.906,1.449),(1.384,-.911,1.449)],
                  exhaust=((-1.751,-1.983,1.207),(4.5,2.1,3.6)))
