"""MQ-9A Block 5 Reaper. Flight configuration in field metres, nose along -Z.

GA-ASI gives 11 m length, 20 m span for the standard wing. The USAF lists
20.1 m for the same 66 ft. Use the roster's manufacturer dimensions. The
3.8 m overall height includes wheels down. The origin is near the wing
quarter chord. Include the pitot and spinner in the longitudinal extent.
https://www.ga-asi.com/images/products/aircraft_systems/pdf/2509_MQ-9A-BLK-5_E.pdf#page=2
https://www.af.mil/About-Us/Fact-Sheets/Display/Article/104470/mq-9-reaper/mq-9-reaper/
https://commons.wikimedia.org/wiki/File:MQ-9_Reaper_dimensioned_sketch.png
https://www.navy.mil/Resources/Fact-Files/Display-FactFiles/Article/2168362/agm-114bkm-hellfire-missile/agm-114bkmn-hellfire-missile/

Logs/mq9/SOURCES.md pairs the photos with the views. The sketch is an
early general arrangement. Sections, foil shapes, three-blade prop, wheel
recesses, aerials, optical face, pylon spacing and pivots are estimated
from photographs. A single visible AGM-114 represents the roster strike.
https://defensemirror.com/uploads/news/big/2_1686973353.jpg
https://ukdj.ams3.digitaloceanspaces.com/2024/02/20240109-UK_REAPER-UK_MINISTRY_OF_DEFENCE__CROWN_COPYRIGHT_2024-2-1021x580.jpg
https://cdn.defenseone.com/media/img/cd/2023/03/15/5625968/860x394.jpg
https://www.richard-seaman.com/Aircraft/AirShows/Nellis2007/Highlights/Reaper07.jpg
https://ipms.nl/images/foto-specials/WA_vliegtuigen/reaper/reaper-nellis/mq-9-reaper-8.jpg
"""
from math import cos, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, circle, rotation


PITOT = (0, -.055, -5.34)
SHAFT = (0, .126, 5.037)
CAMERA = (0, -.698, -3.87)
RAIL = 2.245
STORE = (RAIL+.162, -.523, -.214)

# Station, half breadth, waterline of the shoulder, crown, keel.
# A flat-bottomed chin blends into the rounder engine barrel aft.
SECTIONS = (
    (-4.948,.048,-.056, .013,-.105),
    (-4.908,.158,-.057, .086,-.165),
    (-4.825,.265,-.060, .191,-.243),
    (-4.696,.365,-.067, .332,-.315),
    (-4.502,.455,-.071, .519,-.385),
    (-4.295,.511,-.074, .670,-.433),
    (-4.072,.536,-.073, .778,-.457),
    (-3.870,.542,-.071, .834,-.465),
    (-3.643,.543,-.068, .854,-.466),
    (-3.415,.539,-.062, .847,-.463),
    (-3.128,.533,-.055, .797,-.453),
    (-2.842,.524,-.049, .710,-.437),
    (-2.541,.516,-.045, .596,-.421),
    (-2.264,.509,-.040, .502,-.404),
    (-2.047,.504,-.037, .457,-.389),
    (-1.812,.498,-.031, .437,-.374),
    (-1.482,.495,-.024, .431,-.361),
    (-1.156,.494,-.018, .426,-.355),
    ( -.781,.493,-.010, .420,-.350),
    ( -.515,.492,-.004, .417,-.348),
    ( -.212,.491, .000, .414,-.348),
    (  .210,.489, .005, .411,-.348),
    (  .510,.486, .010, .406,-.349),
    (  .980,.479, .017, .401,-.352),
    ( 1.472,.469, .025, .399,-.355),
    ( 1.848,.460, .036, .399,-.359),
    ( 2.169,.454, .047, .408,-.362),
    ( 2.514,.449, .057, .433,-.363),
    ( 2.820,.447, .062, .455,-.361),
    ( 3.143,.446, .069, .466,-.355),
    ( 3.460,.443, .078, .465,-.342),
    ( 3.851,.431, .095, .460,-.313),
    ( 4.268,.409, .111, .455,-.272),
    ( 4.628,.375, .120, .448,-.231),
    ( 4.891,.336, .126, .445,-.196),
)


def skin(p, rings, tile, side=None, top=None):
    first = len(p.faces)
    p.sweep(rings, tile, top=top, side=side)
    p.smooth.extend(range(first+1, len(p.faces)-1))


def section(z, w, chine, crown, keel):
    # The lower moulding has flattish sides and a shallow floor.
    t = min(1.,max(0.,(z-1.9)/2.99))
    return [Vector((w*x*(1.+(.18 if down>0 else .052)*(1.-t)*down**2),
                    chine-down*(chine-keel if down>0 else crown-chine), z))
            for x,down in circle(48)]


def fuselage(p):
    rings = [section(*row) for row in SECTIONS]
    panels = {}
    for j,(z,*_) in enumerate(SECTIONS[:-1]):
        # Retraction slots stay open to the slipstream. Keep the slot
        # edges on the fuselage so the shadow follows the belly curve.
        if -2.264 <= z < -.515:
            for i in range(10,14):
                panels[j,i] = "ink"
        if .210 <= z < 2.514:
            for i in ((6,7,16,17) if z<1.848 else (5,6,7,16,17,18)):
                panels[j,i] = "ink"
        if z < -2.047:
            for i in range(24,48):
                panels[j,i] = "radome"
        if z >= 3.851:
            for i in range(48):
                panels[j,i] = "panel"
    skin(p,rings,"hull",panels)
    for i in (0,24):
        p.tube([r[i] for r in rings[:15]],.006,"seal")
    for j in (14,18,23,26,32,33):
        loop = rings[j]
        p.tube(loop+loop[:1],.004,"join",5)
    # Nose probe with insulated base and stepped stainless tip.
    p.lathe(PITOT,(0,-.055,-4.925),[(0,.005),(.22,.007),(.25,.012),(.61,.012),
            (.68,.022),(.86,.026),(.9,.045),(1,.049)],"steel",16)
    p.pipe((0,-.055,-5.03),(0,-.055,-4.985),.031,"ink",n=16)
    for s in SIDES:
        p.pipe((.51*s,-.106,-3.12),(.538*s,-.106,-3.12),.034,"trim",cap="night",n=16)
        for j in (8,10,12,14,17,21,23,25,28,30):
            for i in (2,46):
                pt = rings[j][i if s>0 else (24-i)%48]
                p.stud(pt,(s,0,0),.007,"steel")
        # The access plate follows the shoulder of the saddle, with
        # captive latches on the forward and rear edges.
        for a,b in ((15,17),(23,25),(28,30)):
            indices = (45,46,47,0,1,2) if s>0 else (27,26,25,24,23,22)
            loop = [rings[a][i] for i in indices]+[rings[j][indices[-1]] for j in range(a+1,b)]
            loop += [rings[b][i] for i in reversed(indices)]+[rings[j][indices[0]] for j in range(b-1,a,-1)]
            p.tube(loop+loop[:1],.0036,"join",5)
            for j in (a,b):
                x,y,z = rings[j][indices[3]]
                p.rounded((x+s*.002,y,z),(.013,.044,.071),"panel",.004)
                p.stud((x+s*.009,y,z),(s,0,0),.009,"trim")
    # Raised fuselage spine, dielectric discs and communication aerials.
    for z,h,r in ((-1.32,.428,.085),(-.735,.419,.067),(.094,.413,.091),
                  (.726,.404,.064),(1.584,.399,.082),(2.018,.401,.061)):
        p.pipe((0,h-.019,z),(0,h+.007,z),r+.011,"join",cap="panel",n=24)
        p.pipe((0,h+.006,z),(0,h+.011,z),r*.68,"trim",n=20)
        for u,v in circle(6):
            p.stud((u*r*.88,h+.007,z+v*r*.88),r=.004,tile="steel")
    for s in SIDES:
        for z in (-.36,-.12,.39):
            p.rounded((s*.095,.411,z),(.081,.026,.101),"radome",.012)
    p.lathe((0,.411,-1.831),(0,.591,-1.831),[(0,.079),(.6,.057),(.87,.143),(1,.13)],"panel",24)
    p.bulb((0,.588,-1.831),(.142,.046,.19),"radome",20,8)
    p.hull([(.413,.09,.344,.024,0,-1.46),(.473,.062,.30,.014,0,-1.47),
            (.838,.037,.167,.011,0,-1.672)],"panel")
    p.rounded((0,.843,-1.652),(.062,.032,.614),"radome",.013)
    p.hull([(.357,.063,.63,.019,0,1.194),(.681,.027,.123,.007,0,1.386)],"panel")
    p.bulb((0,-.453,-2.501),(.168,.113,.148),"panel",20,10)
    p.pipe((0,-.544,-2.501),(0,-.711,-2.501),.013,"trim",tip=.006)


def gear(p):
    # The fork folds aft, with just the bottom of the tyre visible.
    for s in SIDES:
        p.tube([(s*.071,-.408,-2.18),(s*.052,-.397,-1.448),
                (s*.079,-.357,-1.024),(s*.082,-.316,-.831)],.022,"steel",8)
    p.pipe((0,-.381,-2.222),(0,-.361,-1.082),.05,"alloy",n=16)
    p.lathe((-.076,-.266,-.851),(.076,-.266,-.851),
            [(0,.11),(.16,.148),(.35,.157),(.65,.157),(.84,.148),(1,.11)],"rubber",28)
    for s in SIDES:
        # Inward-folded struts and part-exposed main wheels.
        a,b = Vector((s*.322,-.294,.304)), Vector((s*.392,-.231,2.159))
        p.tube([a,a+Vector((0,-.02,.23)),(s*.367,-.269,1.09),
                (s*.386,-.257,1.771),b],[.048,.056,.044,.04,.035],"panel",12)
        p.pipe((s*.384,-.236,.452),(s*.365,-.28,1.201),.023,"alloy",n=8)
        p.pipe((s*.365,-.28,1.201),(s*.324,-.263,1.591),.018,"silver",n=8)
        p.tube([(s*.294,-.302,.401),(s*.306,-.315,.769),
                (s*.332,-.293,1.479),(s*.426,-.244,2.136)],.011,"ink",6)
        p.lathe((s*.345,-.103,2.193),(s*.498,-.103,2.193),
                [(0,.172),(.13,.216),(.34,.232),(.66,.232),(.87,.216),(1,.172)],"rubber",32)
        for x in (.388,.429,.457):
            p.ring((s*x,-.103,2.193),.231,.003,"ink",rotation(z=90))
        p.lathe((s*.472,-.103,2.193),(s*.51,-.103,2.193),
                [(0,.126),(.69,.117),(.71,.087),(1,.066)],"alloy",24,top="steel")
        for y,z in circle(6):
            p.stud((s*.502,.077*y-.103,2.193+.077*z),(s,0,0),.009,"steel")


def foil(p, root, tip, chord, tip_chord, sign, wing=False):
    """Tapered foil with a continuous nose and separate trailing surfaces."""
    span = Vector(tip)-Vector(root)
    normal = Vector((0,1,0)) if wing else Vector((-span.y,span.x,0)).normalized()*sign
    hinge = .744 if wing else .692

    def at(t, u, face=0, offset=0):
        c = chord+(tip_chord-chord)*t
        camber = .077*u*(1.-u) if wing else 0.
        half = (.14-.033*t if wing else .11)*5*(
            .2969*sqrt(u)-.1260*u-.3516*u**2+.2843*u**3-.1015*u**4)
        return Vector(root)+span*t+Vector((0,0,c*u))+normal*(c*(camber+face*half)+offset)

    def shell(ts, us, tile, edges=False):
        layers = []
        for t in ts:
            ring = [at(t,u,-1) for u in us]
            ring += [at(t,u,1) for u in reversed(us) if u]
            layers.append(ring[::sign])
        paint = {}
        for j in range(len(ts)-1):
            if edges:
                paint[j,len(layers[0])-1] = "seal"
            else:
                paint[j,len(us)-1 if sign>0 else len(us)-2] = "join"
        skin(p,layers,tile,paint)

    stations = (0,.05,.203,.361,.535,.715,.845,.979,1) if wing else (0,.25,.58,.96,1)
    shell(stations,(0,.002,.006,.014,.031,.056,.083,.126,.19,.26,.32,.40,.51,.61,hinge),"hull")
    boundaries = (0,.045,.526,.975,1) if wing else (0,.055,.954,1)
    for a,b in zip(boundaries,boundaries[1:]):
        gap = .004/span.length
        lo,hi = (a+gap if a else a),(b-gap if b<1 else b)
        shell((lo,(lo+hi)*.5,hi),(hinge+.006,hinge+.018,.815,.92,.984,1),
              "control" if a and b<1 else "hull",True)
        if not a or b==1:
            continue
        for k in (.065,.493,.917):
            t = a+(b-a)*k
            d = .046/span.length
            p.pipe(at(t-d,hinge,.0),at(t+d,hinge,.0),.014,"alloy",n=10)
            for side in SIDES:
                p.bar(at(t-d,hinge-.032,side),at(t-d,hinge+.046,side),
                      .019,.011,"panel",.003)
        for t in (a+.014,b-.014):
            p.pipe(at(t,.981),at(t,1)+Vector((0,0,.124)),.004,"trim",tip=.002,n=6)
    return at


def planes(p,s):
    wing = foil(p,(s*.31,.006,-.667),(s*10,.129,-.037),1.713,.709,s,True)
    # Blended root fillet and small upper wing fences at the flap runs.
    p.bulb((s*.378,.003,.168),(.326,.187,1.156),"hull",32,15)
    for t in (.112,.422):
        p.sweep([[wing(t,u,1,dy)+Vector((dx,0,0))
                  for u,dy in ((.43,-.014),(.49,.096),(.584,.184),(.68,.198),
                               (.729,.177),(.746,.012),(.749,-.018))]
                 for dx in (.012,-.012)],"panel")
    # Inspection covers inboard of the flaps, fuel caps on the upper surface.
    for t in (.071,.26,.298,.459,.637):
        a,b = t-.011,t+.011
        rim = [wing(u,v,1,.001) for u,v in ((a,.244),(a,.352),(a,.48),(a,.603),
                                             (b,.603),(b,.48),(b,.352),(b,.244))]
        p.tube(rim+rim[:1],.003,"join",5)
        for u in (a,b):
            for v in (.279,.565):
                p.stud(wing(u,v,1),r=.005,tile="steel")
    for t in (.073,.274,.632):
        pos = wing(t,.279,1)
        p.pipe(pos-Vector((0,.009,0)),pos+Vector((0,.007,0)),.093,"panel",n=28)
        p.pipe(pos+Vector((0,.006,0)),pos+Vector((0,.012,0)),.068,"seal",cap="trim",n=24)
        p.rounded(pos+Vector((0,.014,0)),(.079,.008,.021),"steel",.003)
        for x,z in circle(8):
            p.stud(pos+Vector((.08*x,.007,.08*z)),r=.004,tile="join")
    for t in (.56,.756,.917):
        p.bulb(wing(t,.711,-1,-.011),(.038,.049,.171),"panel",14,7)
        p.hull([(0,.011,.052,.005,0,.081),(.094,.025,.212,.012,0,.021)],
               "panel",origin=wing(t,.713,-1,-.113))
    # Dielectric end caps, downturned tips and paired position lights.
    p.tube([wing(.977,u,1) for u in (.012,.084,.18,.33,.54,.742)],.004,"join",5)
    p.hull([(-.099,.028,.371,.013,s*9.964,.218),
            (.008,.058,.607,.021,s*9.962,.279),
            (.13,.068,.632,.024,s*9.96,.285)],"panel")
    p.bulb((s*9.96,.112,.04),(.037,.032,.061),"red" if s<0 else "nav",16,9)
    p.bulb((s*9.963,.12,.569),(.032,.026,.067),"lamp",12,7)
    p.pipe((s*9.962,.027,.449),(s*9.962,-.184,.501),.009,"trim",tip=.004,n=8)
    # Upper tail planes carry narrow blister fairings on the outboard faces.
    tail = foil(p,(s*.213,.002,2.981),(s*3.062,1.791,3.918),1.552,.694,s)
    for t in (.292,.729):
        p.bulb(tail(t,.683,-1,-.022),(.047,.068,.278),"panel",16,8,rotation(z=s*32))
    p.tube([tail(.942,u,1) for u in (.002,.044,.166,.32,.51,.68)],.004,"join",5)
    p.bulb(tail(.99,.23),(.032,.038,.111),"panel",12,7)
    p.bulb(tail(.991,.138),(.021,.026,.049),"lamp",12,7)


def ventral(p):
    fin = foil(p,(0,-.241,2.911),(0,-1.593,3.61),1.571,.767,1)
    for s in SIDES:
        p.bulb(fin(.41,.657,s,.009*s),(.047,.041,.235),"panel",14,7)
    p.bulb((0,-1.591,4.21),(.018,.019,.162),"alloy",12,7)


def powerplant(p):
    # Dorsal air intake and exhaust. Roll each lip into a dark recessed mouth.
    def duct(z, y, w, h, rake):
        return [Vector((w*a,y-h*b,z+rake*b)) for a,b in circle(32)]

    rings = [duct(*row) for row in (
        (2.604,.545,.156,.101,.027),(2.502,.546,.184,.11,.046),
        (2.473,.551,.196,.119,.048),(2.481,.555,.218,.142,.047),
        (2.534,.552,.235,.166,.046),(2.722,.535,.258,.214,.021),
        (3.014,.522,.279,.241,0),(3.346,.513,.28,.251,0),
        (3.622,.503,.275,.243,0),(3.842,.506,.264,.222,0),
        (4.096,.525,.244,.196,.041),(4.257,.545,.222,.163,.081),
        (4.289,.546,.212,.152,.089),(4.267,.542,.186,.134,.089),
        (4.182,.536,.174,.123,.068))]
    sides = {(j,i):("alloy" if j in (2,11,12) else "ink" if j<2 or j>12 else "hull")
             for j in range(len(rings)-1) for i in range(32)}
    skin(p,rings,"night",sides,"night")
    for j in (5,8,10):
        p.tube(rings[j]+rings[j][:1],.004,"join",5)
    for s in SIDES:
        p.tube([(s*.194,.415,2.429),(s*.24,.378,2.674),
                (s*.267,.389,3.44),(s*.218,.403,4.16)],.012,"panel")
        for j in range(7):
            z = 3.123+.073*j
            p.rounded((s*.269,.551,z),(.031,.138,.04),"panel",.009,rotation(x=-18))
            p.rounded((s*.284,.552,z+.006),(.004,.118,.018),"alloy",.002,rotation(x=-18))
        p.pipe((s*.391,.226,4.044),(s*.416,.215,4.055),.055,"steel",cap="ink",n=20)
        p.tube([(s*.25,.277,4.594),(s*.267,.32,4.412),(s*.268,.32,4.189)],.013,"steel")
    p.lathe((0,.126,4.766),(0,.126,4.954),
            [(0,.323),(.68,.338),(.71,.337),(.76,.292),(1,.276)],"trim",40)


def propeller(m):
    p = m.joint("Propeller",SHAFT)
    p.lathe((0,.126,4.921),(0,.126,5.66),[(0,.315),(.025,.319),(.19,.316),
            (.32,.304),(.51,.267),(.71,.201),(.872,.119),(.975,.047),(1,.013)],"silver",48)
    p.ring((0,.126,4.95),.318,.005,"alloy",rotation(x=90),48)
    for x,y in circle(15):
        p.stud((.316*x,.126+.316*y,4.977),(x,y,0),.007,"steel")
    # Broad roots twist into thin outer blades. The spinner, cuffs and
    # fasteners all turn about the same longitudinal axis.
    for blade in range(3):
        rot = rotation(z=18+120*blade)

        def local(x,r,z):
            return Vector(SHAFT)+rot @ Vector((x,r,z))

        p.lathe(local(0,.267,0),local(0,.421,0),
                [(0,.108),(.35,.11),(.52,.085),(.86,.071),(1,.065)],"ink",24)
        p.lathe(local(0,.345,0),local(0,.37,0),[(0,.09),(1,.082)],"alloy",20)
        rings = []
        for r,sweep,c,pitch,h in ((.372,.0,.114,51,.039),(.458,.005,.148,43,.033),
                                  (.585,.021,.173,37,.025),(.757,.039,.185,30,.018),
                                  (.962,.058,.184,24,.014),(1.122,.066,.167,21,.012),
                                  (1.295,.062,.143,17,.009),(1.369,.051,.122,15,.008),
                                  (1.39,.043,.093,14,.006)):
            ca,sa = cos(radians(pitch)),sin(radians(pitch))
            rings.append([local(sweep+ca*u*c-sa*v*h,r,sa*u*c+ca*v*h)
                          for u,v in ((-.5,0),(-.447,-.62),(-.291,-.91),(-.086,-.82),
                                      (.244,-.374),(.493,-.084),(.5,.02),(.251,.365),
                                      (-.043,.973),(-.255,1),(-.43,.665))])
        skin(p,rings,"carbon",{(7,i):"trim" for i in range(11)})


def sensor(m):
    c = Vector(CAMERA)
    p = m.body
    p.lathe(c+Vector((0,.167,0)),c+Vector((0,.322,0)),
            [(0,.292),(.09,.302),(.4,.301),(.56,.326),(.94,.337),(1,.317)],"panel",48)
    p.ring(c+Vector((0,.18,0)),.297,.006,"seal",n=48)
    for x,z in circle(18):
        p.stud(c+Vector((.287*x,.166,.287*z)),(0,-1,0),.008,"steel")
    q = m.joint("Gimbal",c)
    # Truncated forward face and the two shoulders around the optical head.
    q.lathe(c+Vector((0,0,-.171)),c+Vector((0,0,.29)),
            [(0,.23),(.026,.248),(.10,.269),(.22,.289),(.36,.297),(.491,.288),
             (.639,.262),(.757,.23),(.864,.182),(.94,.124),(.986,.067),(1,.016)],
            "housing",48)
    q.ring(c+Vector((0,0,-.157)),.247,.004,"seal",rotation(x=90),48)
    for s in SIDES:
        q.lathe(c+Vector((s*.246,0,0)),c+Vector((s*.309,0,0)),
                [(0,.151),(.33,.14),(.82,.122),(1,.105)],"panel",28)
        q.ring(c+Vector((s*.301,0,0)),.112,.005,"join",rotation(z=90),24)
        for y,z in circle(8):
            q.stud(c+Vector((s*.31,y*.087,z*.087)),(s,0,0),.006,"silver")
    # The large window has two straight chords. Shape the glazing and the
    # stepped bezel together so even the tiny adjacent windows remain legible.
    for x,y,r,clip,tile in ((0,-.064,.166,.761,"glass"),(-.065,.122,.058,.89,"optic"),
                            (.055,.117,.035,1,"alloy"),(.151,.097,.051,1,"optic"),
                            (-.153,.116,.033,1,"glass"),(-.179,.052,.021,1,"optic")):
        rim = [(u,-max(-clip,min(clip,v))) for u,v in circle(40 if r>.1 else 24)]
        o = c+Vector((x,y,-.171))
        rings = [[o+Vector((u*size,v*size,d)) for u,v in rim]
                 for size,d in ((r*.42,-.024),(r*.87,-.021),(r*.941,-.017),
                                (r*.952,-.019),(r,-.018),(r+.002,-.015),(r+.003,.004))]
        skin(q,rings,tile,{(j,i):"silver" if j in (3,4) else "seal"
                            for j in (2,3,4,5) for i in range(len(rim))})
    q.pipe(c+Vector((.055,.117,-.194)),c+Vector((.055,.117,-.198)),.017,"silver",cap="optic",n=20)
    for x,y in circle(28):
        if y<.61 and abs(x)>.65:
            q.stud(c+Vector((x*.222,y*.222,-.171)),(0,0,-1),.004,"alloy")


def pylons(p,s):
    # Empty inboard and outboard stations flank a paired rail on each side.
    for arm,depth,chord in ((1.14,.235,1.107),(RAIL,.313,1.126),(3.064,.186,.818)):
        x = arm*s
        layers = []
        for w in (-.073,-.053,.053,.073):
            d = depth-(.021 if abs(w)>.06 else 0)
            layers.append([Vector((x+w,y,z*chord)) for y,z in (
                (.008,-.495),(-.09,-.49),(-d,-.384),(-d,.219),
                (-.107,.47),(-.023,.534),(.01,.48))])
        p.sweep(layers,"panel")
        for sign in SIDES:
            p.tube([(x+sign*.073,-.095,-chord*.368),
                    (x+sign*.074,-depth+.048,-chord*.297),
                    (x+sign*.074,-depth+.048,chord*.169)],.004,"join",5)
        if arm!=RAIL:
            p.rounded((x,-depth,-chord*.068),(.123,.029,.575*chord),"panel",.009)
            for a in (-.27,-.121,.107):
                p.pipe((x,-depth+.003,a*chord),(x,-depth-.019,a*chord),.025,"trim",cap="ink")
            continue
        p.rounded((x,-.313,-.162),(.428,.116,.765),"alloy",.019)
        for a in (-.483,-.197,.091):
            p.rounded((x,-.292,a),(.467,.099,.067),"steel",.009)
            for sign in SIDES:
                p.stud((x+sign*.234,-.291,a),(sign,0,0),.017,"ink")
        for sign in SIDES:
            rx = x+.162*sign
            p.rounded((rx,-.389,-.164),(.128,.071,1.082),"trim",.012)
            p.rounded((rx,-.422,-.164),(.057,.024,1.037),"ink",.006)
            for dx in (-.049,.049):
                p.block((rx+dx,-.425,-.164),(.019,.021,1.041),"steel",.004)
            p.tube([(rx,-.355,.254),(rx,-.296,.237),(x,-.282,.169)],.011,"rubber")


def payload(m):
    p = m.joint("Payload",STORE)
    c = Vector(STORE)
    def axis(z):
        return c+Vector((0,0,z))

    # Cosmetic outer envelope. Keep every visible store part on the release
    # joint so the two fixed launch rails remain empty after the strike.
    p.lathe(axis(-.8123),axis(-.714),[(0,.009),(.12,.038),(.34,.061),
            (.61,.075),(.83,.081),(1,.083)],"optic",32)
    p.lathe(axis(-.719),axis(.809),[(0,.082),(.048,.0889),(.922,.0889),
            (.962,.085),(.988,.077),(1,.069)],"store",32,top="ink")
    for z in (-.707,-.498,-.201,.268,.586):
        p.ring(axis(z),.088,.0026,"steel",rotation(x=90),24)
    p.pipe(axis(.808),axis(.8123),.056,"alloy",cap="night",n=24)
    p.rounded(c+Vector((0,.087,.081)),(.053,.038,.657),"trim",.007)
    for i in range(4):
        rot = rotation(z=45+90*i)
        for plan in (((.079,-.392),(.079,-.251),(.143,-.242),(.143,-.287)),
                     ((.079,.347),(.077,.764),(.164,.767),(.164,.622))):
            p.sweep([[c+rot@Vector((x,r,z)) for r,z in plan] for x in (-.006,.006)],"store")


def mq9():
    m = Assembly("Reaper",dict(hull="838e96",radome="8b959c",panel="78838c",
                 control="7e8990",housing="6b757b",join="636e75",seal="464f54",
                 steel="687077",alloy="515960",silver="a7acae",trim="434a4e",
                 carbon="252830",ink="202329",rubber="25292b",store="43473e",nav="4b966f"))
    fuselage(m.body)
    gear(m.body)
    for s in SIDES:
        planes(m.body,s)
        pylons(m.body,s)
    ventral(m.body)
    powerplant(m.body)
    propeller(m)
    sensor(m)
    payload(m)
    points = [v for p in m.parts.values() for v in p.verts]
    for i,extent in ((0,20.),(2,11.)):
        assert abs(max(v[i] for v in points)-min(v[i] for v in points)-extent)<.001
    return m


def master():
    mq9().build(dust=.015,service=.05,exhaust=((0,-4.293,.527),(4.7,2.68,6.1)))
