"""Retired Vardan municipal fleet, still carrying the yard crews' belongings."""
import machines
from mathutils import Vector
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


def models():
    for m in (machines.ifv(), machines.ifv(True,bear_locker), machines.tank()):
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
