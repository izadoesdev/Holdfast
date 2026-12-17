"""Retired Vardan municipal fleet, still carrying the yard crews' belongings."""
import machines
from mathutils import Vector
from machines import SIDES, cage, grab, lights, roof_hatch, slide, studs
from mesh import rotation
from rival_armor import rail


def depot_plate(part, center, plane, width, depth):
    part.block(center, (width,.036,depth), "amber", .025, plane)
    for row in (-1,0,1):
        at = Vector(center) + plane @ Vector((0,.022,row*depth*.245))
        part.block(at, (width*.64,.014,depth*.124), "white", rot=plane)


def lunchbox(part, detail, x, y, z):
    part.rounded((x,y+.117,z), (.39,.234,.26), "rust", .034)
    part.rounded((x,y+.235,z), (.407,.052,.277), "cream", .018)
    detail.block((x,y+.188,z+.137), (.07,.097,.019), "steel")
    detail.tube([(x-.089,y+.25,z),(x-.078,y+.315,z),
                 (x+.078,y+.315,z),(x+.089,y+.25,z)], .014, "web", 6)


def bedroll(part, detail, a, b, r):
    a,b = Vector(a),Vector(b)
    part.lathe(a,b,[(0,.8*r),(.075,r),(.3,.94*r),(.55,r),(.91,.98*r),(1,.8*r)],
               "canvasroll",12,top="bag")
    for f in (.18,.76):
        part.pipe(a.lerp(b,f),a.lerp(b,f+.068),r+.006,"web",n=12)
        detail.block(a.lerp(b,f+.034)+Vector((0,r+.009,0)),(.089,.026,.089),"steel",.009)


def wolf(m):
    # A short yard ladder lashed across two wooden sleepers.
    depot_plate(m, (0,1.886,-2.488), rotation(-28.8), .62, .69)
    for z in (1.69,2.78):
        m.block((-.58,2.56,z), (.75,.084,.105), "wood", .012)
        m.block((-.58,2.69,z), (.636,.035,.073), "web")
        for x in (-.89,-.27):
            m.block((x,2.618,z), (.035,.16,.073), "web")
    for x in (-.83,-.33):
        m.block((x,2.631,2.24), (.086,.082,1.69), "plank", .012)
    for i in range(6):
        z = 1.562+i*.27
        m.pipe((-.8,2.63,z),(-.36,2.63,z),.034,"steel",n=7)
    bedroll(m,m.detail,(.557,2.736,1.51),(.557,2.736,2.57),.217)
    lunchbox(m,m.detail,.56,2.523,2.81)


def bear_locker(t, d):
    # The locker and bedroll travel with the original revolving shelf.
    t.rounded((.166,2.826,1.277),(2.061,.113,.663),"alloy",.03,cut=.084)
    t.rounded((-.252,3.108,1.284),(1.074,.46,.565),"olive",.045)
    t.rounded((-.252,3.347,1.284),(1.104,.082,.594),"panel",.024)
    for x in (-.638,.134):
        t.block((x,3.14,1.284),(.075,.518,.611),"web",.018)
        d.block((x,3.278,1.595),(.102,.128,.028),"steel",.01)
    lunchbox(t,d,-.252,3.388,1.29)
    bedroll(t,d,(.358,3.144,1.288),(1.129,3.144,1.288),.268)
    rail(d,(-.748,2.867,1.602),(1.087,2.867,1.602),(0,.294,0))


def titan(m):
    depot_plate(m, (0,1.548,-3.125), rotation(-18.7), 1.32, .648)
    t = next(p for p in m.parts if p.name=="Tank_Turret")
    d = next(p for p in m.parts if p.name=="Tank_Turret_Detail")
    # Salvaged plank platform with a dropped lip and rusted corner braces.
    for x in (-1.18,0,1.18):
        t.bar((x,2.286,1.217),(x,2.286,2.103),.112,.11,"alloy")
        t.bar((x,2.04,1.324),(x,2.295,2.037),.076,.08,"rust")
    for z in (1.607,1.81,2.013):
        t.block((0,2.364,z),(2.67,.065,.193),"plank",.012)
    t.block((0,2.419,2.121),(2.71,.207,.058),"wood",.014)
    t.block((0,2.421,2.156),(.58,.149,.023),"hazard")
    for s in machines.SIDES:
        x = s*1.285
        rail(d,(x,2.395,1.533),(x,2.395,2.082),(0,.355,0))
        d.block((s*.89,2.419,2.156),(.186,.086,.028),"red")
    bedroll(t,d,(-1.212,2.669,1.81),(.373,2.669,1.81),.278)
    t.rounded((.826,2.578,1.818),(.729,.379,.512),"crate",.028)
    lunchbox(t,d,.826,2.767,1.818)


def _badger_body(m):
    m.hull([(.38,1.79,5.39,.22,0,.14),(1.21,1.98,6.54,.24,0,.02),
            (1.39,3.12,6.59,.27,0,0),(2.29,2.75,4.87,.21,0,.786),
            (2.42,2.57,4.67,.16,0,.812)],"armor","hull",{(2,0):"hull"})
    lights(m,1.065,1.351,-3.246)
    m.block((0,1.856,-2.47),(.63,.044,1.73),"team",rot=rotation(-28.8))
    m.block((.78,1.867,-2.461),(.686,.08,1.19),"alloy",.04,rotation(-28.8),top="vent")
    # The rear service hatch opens only when the parked vehicle shares stock.
    m.block((0,1.495,3.289),(1.648,1.674,.147),"trim",.052)
    gate=m.joint("Gate",(0,.746,3.487))
    gate.block((0,1.495,3.487),(1.49,1.506,.074),"panel",.035)
    for y in (.928,1.947):
        gate.block((0,y,3.542),(1.38,.092,.046),"alloy")
    for s in SIDES:
        m.pipe((s*.42,.746,3.487),(s*.662,.746,3.487),.076,"steel",n=8)
        for y in (1.14,1.774):
            m.rounded((s*.351,y,3.394),(.661,.552,.093),"crate",.024)
            m.block((s*.351,y,3.444),(.116,.549,.018),"web")
    for s in SIDES:
        for i in range(5):
            z = -.965+i*.872
            m.rounded((s*1.466,1.886,z),(.18,.73,.841),"panel",.034,rotation(0,0,11*s))
            if i<2:
                m.block((s*1.557,1.909,z),(.034,.32,.83),"team",rot=rotation(0,0,11*s))
            else:
                m.rounded((s*1.481,2.265,z),(.304,.42,.707),"olive",.073)
                m.block((s*1.487,2.27,z),(.315,.427,.096),"web",.03)
        m.rounded((s*.56,2.463,2.189),(1.044,.124,1.438),"panel",.041)
        m.block((s*.56,2.541,2.338),(1.019,.032,.437),"team")
        m.pipe((s*1.138,2.4,2.87),(s*1.196,3.69+s*.17,3.02),.024,"coal",.009,n=6)
        m.block((s*1.115,1.937,3.228),(.35,.151,.096),"red")


def _bradley_ramp(m):
    # Recess the stock behind the moving door. The narrow jambs stay with
    # the hull while the outer fittings and inside tread travel with Gate.
    m.rounded((0,1.525,3.236),(1.842,1.818,.184),"rubber",.052)
    m.block((0,1.507,3.331),(1.536,1.506,.036),"night")
    for s in SIDES:
        m.rounded((s*.839,1.516,3.334),(.148,1.698,.187),"armor",.027)
        m.pipe((s*.769,.746,3.487),(s*.915,.746,3.487),.085,"steel",cap="rim",n=10)
        m.block((s*.825,.749,3.374),(.133,.208,.26),"armor",.028)
        for y in (1.097,1.795):
            m.rounded((s*.355,y,3.349),(.659,.602,.123),"crate",.024,top="cargo")
            m.block((s*.355,y,3.406),(.111,.589,.022),"web")
        # Recessed tail lights and a two-rung boarding step on each return.
        m.rounded((s*1.177,1.986,3.221),(.482,.227,.152),"trim",.029)
        for offset,tile in ((-.108,"red"),(.091,"amber")):
            m.pipe((s*(1.177+offset),1.986,3.278),(s*(1.177+offset),1.986,3.326),.077,tile,n=10)
        for y in (1.265,1.637):
            x=s*1.168
            m.detail.tube([(x-.142,y,3.133),(x-.142,y-.053,3.412),
                           (x+.142,y-.053,3.412),(x+.142,y,3.133)],.027,"alloy",6)
    gate=m.joint("Gate",(0,.746,3.487))
    trim=m.joint("Gate_Detail",gate.pivot)
    gate.rounded((0,1.527,3.487),(1.518,1.531,.091),"hull",.037)
    for s in SIDES:
        gate.pipe((s*.433,.746,3.487),(s*.756,.746,3.487),.079,"steel",cap="rim",n=10)
    gate.rounded((-.151,1.534,3.547),(.936,1.279,.069),"trim",.02,cut=.084)
    gate.rounded((-.151,1.534,3.579),(.871,1.203,.072),"fleck",.022,cut=.073)
    gate.block((-.151,1.942,3.617),(.422,.166,.048),"steel",.018)
    gate.block((-.151,1.942,3.646),(.362,.103,.018),"glass")
    gate.block((.528,1.51,3.557),(.245,1.371,.066),"team",.014)
    for y in (1.207,1.793):
        trim.pipe((.292,y-.102,3.61),(.292,y+.102,3.61),.045,"alloy",cap="steel",n=8)
    trim.tube([(-.458,1.524,3.601),(-.458,1.524,3.704),
               (-.458,1.353,3.704),(-.458,1.353,3.601)],.026,"steel")
    for i in range(7):
        trim.block((0,.914+i*.204,3.439),(1.335,.057,.013),"alloy")


def _bradley_body(m):
    d=m.detail
    m.hull([(.379,1.829,5.616,.238,0,.19),(1.184,2.02,6.485,.186,0,-.022),
            (1.38,3.15,6.54,.18,0,-.05),(2.302,2.955,5.062,.17,0,.674),
            (2.42,2.819,4.84,.169,0,.755)],"armor","hull",{(2,0):"fleck",(0,0):"dust"})
    # Anchor the inset grille, paint and tie-downs in the plane of the nose.
    pitch=rotation(-32.22)
    def nose(x,h,z):
        return Vector((x,1.841,-2.5885))+pitch @ Vector((0,h,z))
    m.rounded(nose(.712,.028,.039),(1.021,.099,1.344),"hull",.035,pitch,top="louver")
    m.block(nose(.712,.083,.039),(.055,.022,1.302),"armor",rot=pitch)
    m.block(nose(-.49,.014,-.365),(1.149,.044,.424),"team",.022,pitch)
    for s in SIDES:
        d.bar(nose(.712+s*.451,.078,-.577),nose(.712+s*.451,.078,.677),.032,.032,"alloy")
        studs(d,nose(1.287*s,-.005,-.611),nose(1.287*s,-.005,.662),6,.03,"steel",pitch @ Vector((0,1,0)))
    # The offset driver's brow and wraparound panes have a different
    # profile from the flat Badger roof and clear the rotating assembly.
    m.hull([(1.881,1.22,1.105,.24,-.719,-1.937),(2.376,1.065,.922,.227,-.719,-1.831),
            (2.504,.968,.891,.198,-.719,-1.817)],"hull","panel",
           {(1,i):"glass" for i in (0,1,7)})
    m.rounded((-.719,2.531,-1.817),(1.019,.077,.93),"armor",.024,top="fleck",cut=.221)
    d.tube([(-.889,2.551,-1.669),(-.889,2.635,-1.669),
            (-.549,2.635,-1.669),(-.549,2.551,-1.669)],.019,"alloy")
    lights(m,1.213,1.428,-3.247)
    for s in SIDES:
        cage(d,s*1.213,1.428,-3.298,.425,.202)
        d.tube([(s*.591,1.004,-3.04),(s*.579,.918,-3.366),
                (s*.364,.918,-3.366),(s*.344,1.004,-3.04)],.041,"steel",7)
        # A stepped cheek over the track, with separate overlapping skirts
        # and a continuous shadow seam behind the top rail.
        m.hull([(1.395,.264,1.604,.045,s*1.452,-2.301),
                (2.239,.233,.265,.04,s*1.409,-1.636)],"armor","hull",{(0,0):"fleck"})
        m.rounded((s*1.481,1.915,.81),(.139,.85,4.688),"rubber",.025)
        cant=rotation(0,0,6*s)
        for i in range(6):
            z=-1.12+i*.769
            m.rounded((s*1.573,1.906,z),(.178,.787,.748),"fleck" if i in (0,3,5) else "armor",.038,cant)
            m.block((s*1.636,2.192,z),(.036,.091,.567),"alloy",rot=cant)
            studs(d,(s*1.688,1.611,z-.31),(s*1.688,1.611,z+.31),3,.023,"steel",(s,0,0))
            if i in (1,2):
                m.block((s*1.664,1.896,z),(.025,.263,.74),"team",rot=cant)
            if i==0:
                d.block((s*1.669,1.908,z),(.024,.231,.517),"serial",rot=cant)
        m.block((s*1.51,2.328,.071),(.172,.079,3.316),"alloy",.025)
        for z in (-1.172,.137,1.423):
            d.tube([(s*1.479,2.349,z-.208),(s*1.541,2.465,z-.188),
                    (s*1.541,2.465,z+.188),(s*1.479,2.349,z+.208)],.018,"steel")
        # Canvas rolls sit in their own strapped cradles along the rear deck.
        x=s*1.522
        m.block((x,2.308,2.419),(.341,.086,1.32),"trim",.03)
        m.lathe((x,2.427,1.809),(x,2.427,3.029),[(0,.117),(.045,.148),(.47,.143),
                (.73,.151),(.961,.145),(1,.116)],"canvasroll" if s>0 else "tarp",10,top="bag")
        for z in (2.036,2.779):
            m.pipe((x,2.427,z-.04),(x,2.427,z+.04),.158,"web",n=10)
            d.block((x,2.584,z),(.124,.023,.084),"steel",.009)
    m.rounded((0,2.464,2.213),(2.011,.139,1.502),"armor",.038,top="fleck",cut=.157)
    m.block((0,2.539,2.439),(1.837,.024,.361),"team",.012)
    for s in SIDES:
        m.rounded((s*.481,2.545,1.878),(.793,.063,.498),"alloy",.018,top="rubber")
        d.pipe((s*.249,2.536,2.909),(s*.775,2.536,2.909),.058,"steel",cap="rim",n=8)
    _bradley_ramp(m)


def carrier(bradley=False):
    m = machines.FieldModel("Bradley" if bradley else "IFV")
    machines.tracks(m,free=True)
    if bradley:
        _bradley_body(m)
    else:
        _badger_body(m)
    m.pipe((.166,2.399,0),(.166,2.595,0),.954,"trim",n=16)
    t = m.joint("Turret",(.166,2.556,0))
    t.hull([(2.556,1.97,2.12,.34,.166,0),(3.207,1.643,1.652,.302,.166,.157)],
           "fleck" if bradley else "hull","panel",{(0,0):"armor",(0,2):"band" if bradley else "team",
                                                     (0,6):"band" if bradley else "team"})
    d = m.joint("Turret_Detail", t.pivot)
    roof_hatch(t,d,.313,3.207,.222,.459)
    t.rounded((-.785,2.976,-.368),(.536,.615,.933),"armor",.06,top="panel")
    t.block((-.785,3.042,-.843),(.431,.274,.044),"visor")
    slide(m,(.211,2.932,-.748),(.211,2.932,-2.996),.084,"alloy")
    if bradley:
        bear_locker(t,d)
    for s in SIDES:
        x=.172+s*.553
        grab(d,x,3.262,-.295,.354,.189)
        for dx in (-.177,.177):
            d.pipe((x+dx,3.194,-.208),(x+dx,3.265,-.208),.019,"alloy",n=6)
        studs(d,(.156+s*.42,3.204,.78),(.156+s*.67,3.204,.78),3,.022,"alloy",(0,1,0))
        if bradley:
            continue
        studs(m.detail,(s*1.571,1.897,-1.31),(s*1.571,1.897,2.78),12,.028,"steel",(s,0,0))
        m.detail.tube([(s*.979,2.43,1.82),(s*1.041,2.607,1.86),(s*1.041,2.607,2.707),
                       (s*.979,2.43,2.752)],.023,"alloy")
        for z in (1.831,2.603):
            m.detail.rounded((s*.142,2.55,z),(.147,.061,.096),"steel",.021)
    return m


def models():
    for m in (carrier(), carrier(True), machines.tank(muzzle_z=-5.49)):
        # Paint over the former owners' bands without changing the shared sheet.
        atlas = m.atlas
        old = {atlas.tiles["team"], atlas.tiles["band"]}
        x,y = atlas.tiles["dust"]
        for part in m.parts:
            if part is m or part.name.endswith("_Turret"):
                for i,(u,v) in enumerate(part.uvs):
                    col,row = int(u*atlas.columns),int((1-v)*atlas.rows)
                    if (col,row) in old:
                        part.uvs[i] = (u+(x-col)/atlas.columns,v+(row-y)/atlas.rows)
        edge,z = (2.016,-.42) if m.name=="Tank" else (1.709,-.84)
        for side in machines.SIDES:
            plane = rotation(0,90,-90*side)
            depot_plate(m,(side*edge,1.25,z),plane,.694,.29)
        if m.name=="Tank":
            titan(m)
            machines.debris(m,1.91,3.65)
            machines.breach(m,(.48,1.785,2.48),.89)
        else:
            if m.name=="IFV":
                wolf(m)
            else:
                depot_plate(m,(-.49,1.688,-2.923),rotation(-32.22),1.143,.43)
            machines.debris(m,1.57,3.21)
            machines.breach(m,(.39,2.523,2.13),.74)
        for part in m.parts:
            part.name = "Free"+part.name
        yield m
