"""Mortar loads and deployed weapons. Axes in metres, Y up, fire towards -Z."""
from copy import copy
from math import cos, pi, radians, sin

from mathutils import Vector

from machines import ATLAS, MORTAR_TILES, FieldModel, SIDES
from mesh import align, rotation

# Barrel length, outer radius and baseplate radius. Plate and mounting outlines
# estimated from the photographs in docs/ROSTER.md and the following profiles.
# https://man.fas.org/dod-101/sys/land/m224.htm
# https://commons.wikimedia.org/wiki/File:Oboronexpo2014part3-20.jpg
# https://weaponsystems.net/system/1377-82mm%20PP87
# https://weaponsystems.net/system/1143-82mm%2BBM-37
SETS = {
    "":      (1.00, .037, .215),   # M224A1
    "Rival": (1.22, .048, .272),   # 2B14
    "China": (1.40, .049, .333),   # PP87, triangular plate
    "Free":  (1.28, .050, .302),   # BM-37
}
ELEVATION = radians(65)
BREECH = Vector((0,.072,0))


def finish(prefix):
    # The PP87 has olive enamel and a phosphated tube. All three loads of
    # each mortar point straight at their finishes on the same works sheet.
    atlas = copy(ATLAS)
    if prefix=="China":
        atlas.tiles = dict(ATLAS.tiles, hull=ATLAS.tiles["olive"], armor=ATLAS.tiles["alloy"])
    elif prefix:
        atlas.tiles = dict(ATLAS.tiles, **MORTAR_TILES[prefix])
    return atlas


def plate(p, prefix, radius):
    if prefix=="China":
        outline = ((-.088,-.89),(.088,-.89),(.95,.49),(.85,.66),(-.85,.66),(-.95,.49))
        p.sweep([[(x*k*radius,y,z*k*radius) for x,z in outline]
                 for k,y in ((1,0),(1,.016),(.93,.036),(.74,.039))],"armor",top="hull")
        angles = [-pi/2,pi/6,5*pi/6]
    else:
        p.lathe((0,0,0),(0,.044,0),[(0,radius),(.36,radius),(.43,radius-.011),
                (.85,radius-.025),(1,radius-.056)],"armor",32,top="hull")
        count = {"":6,"Rival":8,"Free":4}[prefix]
        angles = [2*pi*i/count+pi/count for i in range(count)]
    p.lathe((0,.035,0),(0,.083,0),[(0,.092),(.36,.082),(.42,.068),(1,.061)],
            "alloy",18,top="night")
    for a in angles:
        spoke = Vector((cos(a),0,sin(a)))
        p.bar(spoke*.068+Vector((0,.057,0)),spoke*(radius-.033)+Vector((0,.039,0)),.019,.021,"armor")
        if prefix=="China":
            p.bar(spoke*.11+Vector((0,.04,0)),spoke*.25+Vector((0,.04,0)),.054,.009,"alloy")
    for sign in SIDES:
        x = sign*(radius-.057) * (.65 if prefix=="China" else 1)
        p.tube([(x,.032,-.057),(x,.071,-.052),(x,.071,.052),(x,.032,.057)],.008,"steel",8)


def barrel(p, prefix, length, r):
    def band(a,b,radius,tile):
        p.pipe((0,a,0),(0,b,0),radius,tile,n=20)
    y = length
    # A different finish on the muzzle lip must not repeat the paint on each facet.
    p.lathe((0,0,0),(0,y,0),[(0,r),(.032,r+.009),(.052,r+.009),(.058,r+.004),
            (.26,r+.004),(.29,r),(.955,r),(.967,r+.005),(1,r+.005),(1,r-.006),
            (.956,r-.006)],"armor",24,top="night",side={(8,i):"alloy" for i in range(24)},wrap=True)
    p.bulb((0,0,0),(.043,)*3,"steel",12,6)
    band(.016,.024,r+.011,"alloy")
    band(y-.012,y-.005,r+.006,"alloy")
    if not prefix:
        for i in range(11):
            band(.072+.017*i,.080+.017*i,r+.011,"alloy")
        p.tube([(0,.165,.038),(0,.203,.113),(0,.385,.114),(0,.41,.034)],.015,"coal",8)
        p.block((0,.27,.075),(.022,.054,.052),"alloy",.006)
    elif prefix=="China":
        band(.393,.947,.071,"hull")
        for t in (.39,.414,.9,.943):
            band(t,t+.017,.077,"alloy")
    elif prefix=="Rival":
        band(y-.079,y-.025,.062,"alloy")
        for s in SIDES:
            p.block((s*.058,y-.042,0),(.018,.08,.036),"hull",.005)
        p.tube([(0,.168,.04),(0,.183,.083),(0,.293,.083),(0,.31,.04)],.009,"web")
    else:
        band(.089,.11,.059,"alloy")
        band(.275,.287,.058,"alloy")
    t = length*.595
    band(t-.035,t+.035,.08 if prefix=="China" else r+.02,"hull")
    for s in SIDES:
        band(t+s*.031-.005,t+s*.031+.005,.083 if prefix=="China" else r+.023,"steel")


def bipod(p, prefix, yoke, spread, packed):
    # The same traverse head, uprights and feet travel folded against the tube.
    heavy = prefix=="Free"
    width = .161 if heavy else .114
    fork = yoke+Vector((0,-(.27 if heavy else .21),0 if packed else -.068))
    p.pipe(yoke-Vector((width,0,0)),yoke+Vector((width,0,0)),.024,"alloy",n=12)
    p.pipe(yoke,fork,.021,"steel")
    p.pipe(yoke.lerp(fork,.21),yoke.lerp(fork,.74),.033,"hull")
    p.block(fork,(.106,.047,.064),"armor",.009)
    ends = []
    for s in SIDES:
        start = fork+Vector((s*.032,0,0))
        end = Vector((s*spread,.015,yoke.z-.247))
        if packed:
            end = start+Vector((s*.008,-spread,0))
        ends.append(end)
        p.pipe(start,end,.019 if heavy else .016,"armor")
        for a,b in ((.02,.18),(.88,.96)):
            p.pipe(start.lerp(end,a),start.lerp(end,b),.022,"alloy")
        p.block(end,(.069,.024,.065),"steel",.007)
        if not packed and prefix!="China":
            a = yoke+Vector((s*.057,0,0))
            b = a+Vector((0,.086,.126))
            p.pipe(a,b,.021 if heavy else .016,"hull")
            if heavy:
                for i in range(7):
                    p.pipe(a.lerp(b,i*.11),a.lerp(b,i*.11+.055),.024,"alloy")
    if not packed:
        p.tube([fork.lerp(ends[0],.59),fork.lerp(ends[0].lerp(ends[1],.5),.67),
                fork.lerp(ends[1],.59)],.005,"coal",5)
        sight = yoke+Vector((-width-.016,.081,.023))
        p.bar(yoke+Vector((-width,0,0)),sight,.029,.023,"alloy")
        p.rounded(sight,(.058,.079,.084),"hull",.009)
        p.pipe(sight,sight+Vector((0,.027,.095)),.019,"coal",cap="glass",n=12)
        p.pipe(sight,sight+Vector((0,.025,-.061)),.022,"coal",cap="glass",n=12)
    for a in (yoke+Vector((width,0,0)),yoke.lerp(fork,.52)):
        p.bar(a,a+Vector((.037,-.047,0)),.014,.013,"steel")
        p.pipe(a+Vector((.037,-.047,0)),a+Vector((.082,-.047,0)),.011,"coal")


def model(prefix, part="Tube"):
    length,r,radius = SETS[prefix]
    p = FieldModel(prefix+"Mortar"+part, finish(prefix))
    depth = {"":.362,"Rival":.367,"China":.349,"Free":.371}[prefix]
    if part=="Plate":
        plate(p,prefix,radius)
        turn = rotation(x=90)
        p.verts = [turn @ Vector(v)+Vector((0,.039,depth)) for v in p.verts]
        for s in SIDES:
            p.bar((s*.103,.24,depth-.1),(s*.103,.16,depth+.055),.034,.014,"web")
            p.bar((s*.103,.16,depth+.055),(s*.103,-.17,depth+.055),.034,.014,"web")
            p.block((s*.103,.1,depth+.067),(.045,.046,.01),"alloy",.004)
        return p
    barrel(p,prefix,length,r)
    if part=="Barrel":
        low = .065-length/2
        p.verts = [Vector(v)+Vector((-.079,low,depth+.047)) for v in p.verts]
        reach = .595*length*sin(ELEVATION)+BREECH.y-.086-(.27 if prefix=="Free" else .21)-.015
        bipod(p,prefix,Vector((.076,.365,depth+.034)),Vector((radius+.085,reach,.247)).length,True)
        for h in (-.105,.182):
            p.tube([(-.112,h,depth-.11),(-.155,h,depth+.05),(-.101,h,depth+.117),
                    (.103,h,depth+.084),(.117,h,depth-.093)],.014,"web")
            p.block((-.03,h,depth+.11),(.048,.038,.014),"alloy",.004)
        return p
    assert part=="Tube"
    axis = Vector((0,sin(ELEVATION),-cos(ELEVATION)))
    tilt = align((0,0,0),axis)
    p.verts = [BREECH+tilt @ Vector(v) for v in p.verts]
    plate(p,prefix,radius)
    collar = BREECH+axis*(length*.595)
    yoke = collar+Vector((0,-.086,-.126))
    if prefix=="China":
        p.bar(yoke,collar,.068,.066,"hull",.008)
    bipod(p,prefix,yoke,radius+.085,False)
    for x,y,z in ((.47,.05,.06),(.575,.05,.09),(.522,.137,.07)):
        p.lathe((x,y,z-.22),(x,y,z+.22),[(0,.044),(.04,.049),(.96,.049),(1,.044)],"coal",10,top="olive")
        p.pipe((x,y,z-.04),(x,y,z+.04),.05,"olive")
    tip = BREECH+axis*length
    assert abs(max(axis.dot(Vector(v)-tip) for v in p.verts))<.0001
    p.joint("Emitter",tip)
    return p


def models():
    for prefix in SETS:
        for part in ("Tube","Barrel","Plate"):
            yield model(prefix,part)
