"""Vehicles and the weathered enamel, fabric and hardware shared with field works."""
from functools import lru_cache
from math import cos, sin, pi, radians

import bpy
import numpy as np
from mathutils import Vector
from PIL import Image, ImageDraw

from mesh import Atlas, Model, MODELS, circle, paint, rotation

SIDES = (-1, 1)
# Enamel in sun, shade and road dust, then identification paint and canvas.
LIVERIES = {
    "": ("bca481", "8e7c60", "78644c", "286eb1", "938364"),
    "_Rival": ("57664b", "404d3d", "554f3e", "cd502e", "566047"),
    "_Neutral": ("898b85", "616360", "696356", "b2afa0", "71746d"),
}
COLORS = {
    "hull": 0, "armor": 1, "dust": 2, "team": 3, "canvas": 4, "panel": 0, "band": 3, "flag": 3,
    "glass": "1b3038", "visor": "122026", "night": "171919", "coal": "292a27",
    "tire": "363330", "alloy": "494b45", "steel": "74766f", "silver": "abb0a9",
    "plank": "99744e", "wood": "795538", "log": "65492f", "bag": "978464",
    "web": "504939", "rope": "c1ad87", "crate": "867353", "cargo": 1,
    "lamp": "eee0bd", "red": "9e3525", "amber": "d9973e", "hazard": "c39545",
    "vent": "282d2b", "hub": 1, "trim": "393c34", "olive": "69674e",
    "crete": "888579", "gravel": "8c7b62", "earth": "68553b", "sod": "757043",
    "roof": 1, "cream": "cfc9ad", "aid": "e2decb", "rib": 0,
    "pad": "656560", "flap": 4, "tarp": "5c604b", "white": "dfd9bc",
    "rust": "82583c", "strap": 1, "grille": "222425", "rim": "4a4640",
}
ATLAS = Atlas("VehicleWorks", COLORS)
ATLAS.rows = ATLAS.columns  # Square texture, including the unused rows.


def surface(key, livery):
    """Swatch UVs cover pixels 17..239. Wear falls off into a matching mip gutter."""
    tint = COLORS[key]
    base = paint.rgb(livery[tint] if isinstance(tint, int) else tint)
    rng = np.random.default_rng(271 + list(COLORS).index(key))
    y, x = np.mgrid[:256, :256]
    def noise(n, m=None):
        return paint.noise(rng, 256, 256, n, m)
    edge = np.minimum.reduce((x, y, 255-x, 255-y)) - 17
    grain = rng.normal(0, 4, x.shape)
    wear = 7*noise(5) + 4*noise(26) + grain
    wear += np.where((edge <= 3) & (noise(73) > .12), 25, 0)
    wear -= np.clip(19-edge, 0, 19)*.65
    if key in ("panel", "cargo", "pad", "flap", "grille"):
        wear += np.where(edge < 4, -48, np.where(edge < 6, 19, 0))
    if key in ("bag", "canvas", "tarp", "flap", "cream"):
        folds = np.sin(x*.075 + 3*noise(3, 2) + y*.009)
        wear += 2*folds + 3*np.sin(x*2) + 3*np.sin(y*2) - 4*(folds < -.87)
        wear += 7*noise(8, 4) - .08*y + 4
    if key in ("bag", "tarp"):
        wear += 7*noise(15) + grain - 12
    if key in ("hull", "armor", "panel", "canvas", "cargo", "dust"):
        wear += 7*noise(13,6) + 4*noise(12,46)
        wear -= np.maximum(y-122,0) * (.17 + .1*noise(14, 3))
        wear += np.where(noise(63)+.35*noise(8) > .92, 22, 0)
    if key in ("wood", "log", "crate", "plank"):
        wear += 18*noise(7, 97) + 12*noise(4, 23)
    if key in ("earth", "gravel", "sod", "crete", "pad"):
        wear += 11*noise(8) + 11*noise(106) + grain*1.5
    if key == "dust":
        wear += (y-100)*.15 + 11*noise(46, 7)
    if key in ("glass", "visor"):
        wear = 12*np.cos((y+x*.26)/45) + 27*(y+.32*x < 147) + grain*.22
    if key in ("rib", "roof"):
        wear += np.interp(x % 22, [0, 4, 6, 10, 13, 17, 21], [-28,-26,15,12,0,0,-12])
    if key in ("vent", "grille"):
        wear += np.where(y % 18 < 6, 35, -14)
    if key == "hazard":
        wear += np.where((x+y*.48) % 63 < 31, 0, -130)
    if key == "rim":
        wear += 7*np.cos(np.hypot(x-128, y-128)*.92)
    tile = Image.new("RGB", (256, 256), tuple(base.astype(int)))
    draw = ImageDraw.Draw(tile)
    if key in ("flag", "band"):
        draw.line([(60,167),(128,98),(196,167)], "#d9d4bb", 25, joint="curve")
    if key == "aid":
        draw.rectangle((48,101,208,155), "#b23124")
        draw.rectangle((101,48,155,208), "#b23124")
    if key in ("panel", "crate", "cargo", "flap"):
        for a in (28, 228):
            for b in (28, 228):
                draw.ellipse((a-4,b-4,a+4,b+4), "#403e34")
                draw.ellipse((a-3,b-3,a+2,b+1), "#b1aa90")
    if key == "crate":
        for i in (64, 106, 148, 190):
            draw.line((0,i,256,i), "#503f2f", 3)
        draw.rectangle((42,50,102,83), "#cbc4a4")
        for i in range(57,81,6):
            draw.line((47,i,93,i), "#514632", 3)
    if key == "hub":
        for r, color in ((103,"#363632"), (98,"#aaa08b"), (94,"#575649"), (75,tuple(base.astype(int)))):
            draw.ellipse((128-r,128-r,128+r,128+r),color)
        for u,v in circle(10):
            for radius, size, tint in ((85,7,"#21241f"), (53,8,"#373933"), (53,5,"#afaa96")):
                a,b = 128+u*radius,128+v*radius
                draw.ellipse((a-size,b-size,a+size,b+size),tint)
    return paint.image(np.asarray(tile) + wear[:,:,None])


@lru_cache(maxsize=1)
def paint_fleet():
    for suffix, livery in LIVERIES.items():
        sheet = Image.new("RGB", (2048, 2048))
        for key, (column, row) in ATLAS.tiles.items():
            sheet.paste(surface(key, livery), (column*256, row*256))
        sheet.save(MODELS / f"{ATLAS.name}{suffix}.png")


class FieldModel(Model):
    """Keep hand-chamfered profiles and tyre treads within budget, without auto-bevels."""
    def __init__(self, name):
        super().__init__(name, ATLAS)

    def export(self, material):
        paint_fleet()
        group = bpy.data.collections.new(self.name)
        bpy.context.scene.collection.children.link(group)
        bpy.ops.object.select_all(action="DESELECT")
        for part in self.parts:
            part.object(material, group).select_set(True)
        bpy.context.view_layer.update()
        bpy.ops.export_scene.fbx(filepath=str(MODELS / f"{self.name}.fbx"), use_selection=True,
            axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL",
            bake_space_transform=True, object_types={"MESH"}, use_triangles=True,
            bake_anim=False, path_mode="RELATIVE", add_leaf_bones=False)
        for obj in group.objects:
            obj.hide_render = obj.name.endswith(("_Site", "_Frame"))
        return group


def wheels(m, stations, track, radius, width):
    for s in SIDES:
        for i, z in enumerate(stations):
            x = s*track
            p = m.joint(f"Wheel{int(s>0)}{i}", (x,radius,z))
            # Rounded shoulders, recessed painted wheel face, chunky alternating lugs.
            layers = []
            for u,r in ((-.5,.83),(-.4,.96),(.38,.96),(.49,.84),(.51,.62),(.46,.56)):
                layers.append([(x+s*width*u,radius+radius*r*b,z+radius*r*a*s)
                               for a,b in circle(20)])
            p.sweep(layers, "tire", "hub", {(j,k):tile for j,tile in
                    enumerate(("tire","coal","tire","rim","alloy")) for k in range(20)})
            p.pipe((x+s*width*.45,radius,z),(x+s*width*.57,radius,z),radius*.18,"armor",cap="steel",n=10)
            for j in range(20):
                a = j*pi/10
                p.block((x,radius+radius*.954*cos(a),z+radius*.954*sin(a)),
                        (width*.89,radius*.092,radius*.19),"tire",
                        rot=rotation(j*18,(-1)**j*9))
            m.pipe((0,radius,z),(x,radius,z),.145,"coal",n=8)


def lights(m, x, y, z):
    for s in SIDES:
        m.block((x*s,y,z),(.49,.22,.14),"coal",.03)
        for i, tile in enumerate(("lamp","lamp","amber")):
            m.pipe((s*(x-.145+i*.145),y,z-.056),(s*(x-.145+i*.145),y,z-.092),
                   .064 if i<2 else .044,"steel",cap=tile,n=8)


def grab(m, x, y, z, width, depth):
    for s in SIDES:
        m.block((x+s*width/2,y,z),(.035,.035,depth),"alloy")
    m.block((x,y,z-depth/2),(width,.038,.04),"steel")


def warden():
    m = FieldModel("Warden")
    stations = (-2.63,-1.13,.98,2.48)
    wheels(m,stations,1.206,.646,.51)
    m.hull([(.41,1.67,6.26,.28,0,.09),(.97,1.93,7.39,.31,0,.03),
            (1.34,2.84,7.69,.31,0,0),(1.58,2.88,7.68,.32,0,0),
            (2.22,2.42,6.10,.25,0,.68),(2.29,2.22,5.89,.21,0,.69)],
           "armor","hull",{(0,0):"dust",(1,0):"dust",(3,0):"hull",(3,4):"panel"})
    for s in SIDES:
        m.block((s*1.22,1.341,.06),(.48,.096,6.91),"dust",.045)
        for i,z in enumerate((-2.77,-1.38,.01,1.4,2.79)):
            m.block((s*1.346,1.72,z),(.155,.61,1.36),"panel",.024,rotation(0,0,16*s))
            m.block((s*1.31,1.997,z),(.163,.067,1.33),"hull")
            if i in (1,2):
                m.block((s*1.432,1.739,z),(.03,.295,1.351),"team",rot=rotation(0,0,16*s))
            if i>=3:
                for off in (-.31,.31):
                    m.block((s*1.284,2.061,z+off),(.37,.406,.567),"tarp",.09)
                    m.block((s*1.294,2.074,z+off),(.385,.414,.068),"web",.025)
        m.block((s*.945,1.59,3.815),(.39,.17,.098),"red",.02)
        m.block((s*1.176,1.055,3.343),(.499,.634,.07),"coal",rot=rotation(11))
        grab(m,s*.785,1.213,-3.773,.21,.193)
        for z in (1.28,2.74):
            m.block((s*.562,2.32,z),(1.045,.098,1.286),"armor",.085,top="panel")
            m.block((s*.535,2.377,z),(.999,.024,.38),"team")
            for d in (-.43,.43):
                m.block((s*.978,2.38,z+d),(.14,.063,.226),"steel")
        m.pipe((s*.82,2.29,3.25),(s*.82,2.55,3.25),.083,"alloy")
        m.pipe((s*.82,2.55,3.25),(s*.902,3.89+s*.246,3.51),.023,"coal",.008,n=6)
    lights(m,.93,1.488,-3.825)
    for s in SIDES:
        for z in (-2.727,-1.35,.039,1.425,2.792):
            for dz in (-.479,.479):
                m.block((s*1.462,1.582,z+dz),(.041,.068,.063),"alloy")
        for z in (-2.82,2.943):
            m.block((s*1.304,1.983,z),(.199,.149,.266),"alloy",.029)
    m.block((0,1.455,-3.86),(1.243,.199,.073),"team")
    m.block((0,1.924,-3.108),(1.5,.037,.545),"team",rot=rotation(-23.5))
    m.block((0,1.37,3.79),(1.61,1.645,.146),"trim",.04)
    m.block((0,1.37,3.852),(1.48,1.513,.074),"panel")
    for y in (.77,1.92):
        m.block((0,y,3.902),(1.34,.087,.07),"armor")
    m.block((.564,2.315,-1.714),(.955,.097,1.305),"alloy",.072,top="vent")
    for z in (-2.19,-1.753,-1.304):
        m.block((.565,2.368,z),(.916,.06,.055),"armor")
    for x,z,r in ((-.547,-1.743,.498),(-.67,-.54,.388)):
        m.pipe((x,2.271,z),(x,2.376,z),r,"trim",cap="armor",n=12)
        m.pipe((x,2.376,z),(x,2.414,z),r*.86,"hull",cap="panel",n=12)
        for a in (-.62,0,.62):
            m.block((x+r*sin(a),2.425,z-r*cos(a)),(.226,.147,.133),"alloy",.016,
                    rotation(0,-a*180/pi),front="glass")
    # Compact remotely operated station and separate offset optics housing.
    m.pipe((.268,2.287,-.122),(.268,2.445,-.122),.728,"trim",.66,"armor",16)
    m.pipe((.268,2.445,-.122),(.268,2.582,-.122),.557,"armor",.45,"hull",12)
    m.block((.268,2.753,-.183),(.635,.424,.924),"panel",.11,top="hull")
    m.block((.664,2.737,-.127),(.302,.347,.674),"armor",.046,front="visor")
    m.block((-.12,2.813,-.221),(.214,.451,.452),"armor",.035,front="glass")
    m.pipe((.267,2.855,-.538),(.267,2.855,-1.04),.103,"trim",.065,n=8)
    m.pipe((.267,2.855,-.987),(.267,2.855,-1.95),.045,"coal",n=8)
    return m


def hauler():
    m = FieldModel("Hauler")
    wheels(m,(-2.736,1.556,3.019),1.035,.57,.437)
    m.block((0,.786,.038),(1.67,.382,7.927),"coal",.096)
    m.block((0,1.076,-2.75),(2.348,.318,2.463),"dust",.153)
    m.hull([(1.176,2.4,2.573,.13,0,-2.756),(1.981,2.452,2.621,.14,0,-2.762),
            (2.784,2.342,2.275,.16,0,-2.652)],"hull","armor",
           {(1,i):"glass" if i in (0,2,6) else "armor" for i in range(8)})
    m.block((0,2.813,-2.658),(2.424,.139,2.347),"armor",.145,top="panel")
    m.block((0,2.903,-2.979),(2.246,.058,.599),"team",.025)
    m.pipe((-.436,2.871,-2.134),(-.436,2.97,-2.134),.392,"armor",cap="hull",n=14)
    m.block((0,1.567,-4.063),(1.437,.685,.153),"trim",.063,front="vent")
    m.block((0,.947,-4.111),(2.493,.31,.278),"alloy",.098)
    m.bar((0,1.966,-4.081),(0,2.813,-3.806),.075,.071,"trim")
    lights(m,.956,1.334,-4.081)
    m.block((0,1.249,1.495),(2.486,.23,5.429),"dust",.04,top="plank")
    m.block((0,1.675,4.171),(2.453,.602,.103),"panel",.04)
    m.block((0,1.003,4.089),(2.414,.19,.207),"trim",.028)
    for s in SIDES:
        for z in (-3.702,-2.016,-1.688):
            m.block((s*1.197,2.387,z),(.082,.852,.086),"armor")
        m.block((1.236*s,1.633,-2.761),(.041,.623,1.772),"panel")
        m.block((1.263*s,1.741,-2.806),(.03,.274,1.623),"team")
        m.block((s*1.294,1.89,-2.176),(.042,.068,.261),"trim")
        m.bar((s*1.151,2.647,-3.627),(s*1.416,2.552,-3.771),.036,.036,"alloy")
        m.block((s*1.416,2.314,-3.771),(.134,.494,.12),"trim",.03)
        for y in (.524,.799):
            m.block((s*1.021,y,-1.822),(.46,.074,.61),"steel")
        m.block((s*.972,.815,-.079),(.574,.596,1.811),"armor",.083,front="dust")
        for z in (-.687,.511):
            m.block((s*.973,.814,z),(.589,.643,.097),"alloy")
        m.block((s*1.207,1.673,1.474),(.117,.619,5.355),"armor",.021)
        m.block((s*1.26,1.953,1.474),(.06,.093,5.356),"hull")
        m.block((s*1.036,.836,3.751),(.449,.758,.072),"tire")
        m.block((s*.951,1.011,4.207),(.394,.127,.053),"red")
        for j in range(5):
            z = -1.192+j*1.327
            m.block((s*1.263,1.661,z),(.073,.741,.089),"dust")
            if j<4:
                m.block((s*1.272,1.644,z+.664),(.019,.44,1.198),"panel")
    m.pipe((.981,1.119,-1.365),(.981,3.071,-1.365),.087,"coal",cap="night")
    m.pipe((.981,1.463,-1.365),(.981,2.652,-1.365),.129,"alloy")
    # Rolled rear curtain leaves a deep opening to see the removable load.
    outline = [(-1.22,1.96),(-1.22,2.738),(-1.107,2.971),(-.72,3.13),
               (0,3.21),(.72,3.13),(1.107,2.971),(1.22,2.738),(1.22,1.96)]
    for j in range(5):
        z = -1.174+j*1.323
        for (x,y),(u,v) in zip(outline, outline[1:]):
            m.bar((x,y,z),(u,v,z),.054,.064,"web")
            if j<4:
                for k in range(2):
                    a,b = z+k*.6615,z+(k+1)*.6615
                    sag = -.044 if k else 0
                    points = [(x,y+sag,a),(x,y-.044-sag,b),(u,v-.044-sag,b),(u,v+sag,a)]
                    for side in SIDES:
                        start = len(m.verts)
                        m.verts.extend((u*(1+side*.007),v+side*.009,w) for u,v,w in points)
                        m.face(tuple(range(start,start+4))[::side],"team" if j==1 and k==0 else "canvas")
    m.block((0,2.416,-1.159),(2.359,1.012,.065),"canvas",.03)
    m.hull([(2.839,2.331,.073,0,0,-1.159),(3.115,1.551,.073,0,0,-1.159),
            (3.196,.242,.073,0,0,-1.159)],"canvas")
    for s in SIDES:
        for z in (-.504,.827,2.145,3.468):
            m.block((s*1.234,2.08,z),(.035,.21,.055),"web")
            m.block((s*1.252,2.028,z),(.035,.059,.074),"steel")
        m.bar((s*.125,2.012,-4.084),(s*.925,2.371,-3.969),.029,.044,"coal")
    m.pipe((-1.193,2.904,4.123),(1.193,2.904,4.123),.127,"tarp")
    load = m.joint("Freight",(0,1.364,1.494))
    for x in (-.56,.56):
        for z in (-.467,.814,2.095,3.376):
            load.block((x,1.45,z),(1.091,.161,1.196),"plank")
            load.block((x,2.006,z),(1.052,.964,1.145),"crate",.034,top="cargo")
            for offset in (-.337,.337):
                load.block((x+offset,2.015,z),(.065,.995,1.167),"web")
    return m


def mole():
    m = FieldModel("Mole")
    m.block((0,.626,0),(2.279,.653,3.495),"alloy",.18)
    for s in SIDES:
        x = s*1.127
        m.block((x,.588,0),(.537,.982,3.654),"coal",.053)
        for j in range(7):
            z = (j-3)*.602
            r = .472 if j in (0,6) else .289
            y = .58 if j in (0,6) else .38
            m.pipe((s*.816,y,z),(s*1.463,y,z),r,"tire",cap="alloy",n=14)
            m.pipe((s*1.46,y,z),(s*1.488,y,z),r*.786,"dust",cap="hub",n=14)
        for j in range(16):
            for y in (.073,1.087):
                m.block((x,y,(j-7.5)*.231),(.788,.146,.211),"tire")
                m.block((x,y+(.074 if y>1 else -.054),(j-7.5)*.231),(.776,.038,.055),"alloy")
        for end in SIDES:
            for a in range(-75,76,25):
                m.block((x,.58+.499*sin(radians(a)),end*(1.832+.499*cos(radians(a)))),
                        (.783,.204,.129),"tire",rot=rotation(-a*end))
    m.pipe((0,1.011,0),(0,1.339,0),1.067,"trim",cap="alloy",n=18)
    m.block((0,1.487,.27),(2.91,.337,3.97),"armor",.206,top="panel")
    m.hull([(1.591,2.896,2.096,.291,0,1.285),(2.278,2.906,2.114,.374,0,1.285),
            (2.462,2.755,1.986,.329,0,1.238)],"hull","armor")
    m.block((0,2.04,2.346),(2.103,.271,.044),"team")
    for s in SIDES:
        m.block((s*1.46,1.964,1.218),(.051,.579,1.301),"panel")
        m.block((s*1.496,2.092,1.16),(.027,.232,1.22),"team")
        m.block((s*.686,2.473,1.212),(1.213,.067,1.543),"panel",.082,top="vent" if s>0 else "hull")
        m.block((s*1.056,1.757,2.236),(.205,.143,.123),"red")
    m.block((-.764,1.916,-.752),(1.304,.614,1.934),"hull",.105)
    m.hull([(2.061,1.29,1.884,.109,-.765,-.76),(3.315,1.26,1.691,.076,-.765,-.68)],
           "glass",side={(0,i):"trim" for i in (1,3,4,5,7)})
    for x in (-1.371,-.168):
        for z in (-1.601,-.539,.066):
            m.block((x,2.698,z),(.086,1.318,.092),"armor",rot=rotation(8 if z< -1 else 0))
    m.block((-.759,3.356,-.692),(1.398,.162,1.873),"hull",.086,top="panel")
    m.block((-1.419,1.902,-1.067),(.042,.464,.973),"panel",.024)
    m.block((-1.456,2.009,-.688),(.046,.064,.185),"trim")
    m.block((-1.443,1.354,-1.063),(.151,.057,.958),"steel",.021,top="vent")
    for z in (-1.494,-.642):
        m.block((-1.435,1.511,z),(.053,.311,.062),"alloy")
    m.bar((-1.315,2.076,-1.696),(-.558,2.762,-1.609),.042,.043,"coal")
    for i in range(4):
        m.block((-.76,3.24,-1.553+i*.381),(1.27,.062,.065),"armor")
    for z in (-1.18,-.812,-.444):
        m.block((1.447,1.921,z),(.041,.401,.237),"vent")
    for x in (-1.209,-.367):
        m.block((x,3.371,-1.645),(.281,.149,.119),"trim",.028,front="lamp")
    m.block((-.759,3.451,-.982),(1.23,.064,.623),"team")
    m.block((1.104,1.953,-.667),(.67,.639,1.731),"panel",.064,top="vent")
    m.pipe((1.099,2.245,.499),(1.099,2.986,.499),.092,"coal",cap="night")
    m.pipe((-1.19,3.407,.016),(-1.19,3.638,.016),.099,"amber",cap="lamp")
    for z in (-1.375,-.158):
        m.pipe((1.385,2.117,z),(1.385,2.82,z),.027,"alloy",n=6)
    m.pipe((1.385,2.82,-1.375),(1.385,2.82,-.158),.026,"alloy",n=6)
    pivot = (.381,1.94,-1.147)
    elbow = (.381,4.022,-3.293)
    tip = (.381,3.534,-5.778)
    wrist = (.381,1.215,-6.653)
    arm = m.joint("Boom",pivot)
    for a,b,w,d in ((pivot,elbow,.527,.631),(elbow,tip,.471,.552),(tip,wrist,.37,.436)):
        arm.bar(a,b,w,d,"hull",.04)
    for a,b in ((.19,.41),(.45,.67)):
        arm.bar(Vector(elbow).lerp(Vector(tip),a),Vector(elbow).lerp(Vector(tip),b),
                .481,.565,"hazard" if a<.3 else "team")
    for x,y,z in (pivot,elbow,tip,wrist):
        arm.pipe((x-.32,y,z),(x+.32,y,z),.264,"armor",cap="trim",n=12)
        arm.pipe((x-.337,y,z),(x+.337,y,z),.147,"alloy",cap="steel",n=10)
    for a,b in [((x,1.706,-1.538),(x,3.845,-3.232)) for x in (.071,.697)] + [
            ((.381,4.253,-3.27),(.381,3.877,-5.817)),((.381,3.634,-6.02),(.381,1.315,-6.942))]:
        mid = Vector(a).lerp(Vector(b),.572)
        arm.pipe(a,mid,.096,"armor")
        arm.pipe(mid,b,.061,"silver")
        arm.pipe(mid,mid.lerp(Vector(b),.083),.115,"coal")
    for s in SIDES:
        for a,b in zip((pivot,elbow),(elbow,tip)):
            offset = Vector((s*.156,.388,.041))
            arm.pipe(Vector(a)+offset,Vector(b)+offset,.031,"coal",n=6)
    bucket = m.joint("Bucket",wrist)
    for a,b in (((.381,1.306,-6.84),(.381,.699,-7.014)),
                ((.381,.699,-7.014),(.381,.327,-6.78)),((.381,.327,-6.78),(.381,.304,-5.955))):
        bucket.bar(a,b,1.246,.136,"alloy")
    for s in SIDES:
        # Taper the cheeks into the cutting edge; carry the steel up to the hinge.
        outline = ((-6.84,1.285),(-7.014,.699),(-6.78,.327),(-5.955,.304),
                   (-6.233,.676),(-6.653,1.215))
        bucket.sweep([[(x,y,z) for z,y in outline] for x in (.381+s*.598-.049,.381+s*.598+.049)],
                     "dust", "alloy")
    for i in range(5):
        bucket.block((.381+(i-2)*.273,.279,-5.875),(.143,.123,.339),"steel",.034,rotation(-12))
    return m


def rotor(m, suffix, center, radius, count):
    p = m.joint(f"Rotor{suffix}",center)
    x,y,z = center
    p.pipe((x,y-radius*.071,z),(x,y+radius*.057,z),radius*.081,"alloy",radius*.059,"armor",12)
    for i in range(count):
        angle = i*360/count
        def section(t, chord, offset):
            return [Vector(center)+rotation(6,angle) @ Vector((t*radius,v*radius,(u*chord+offset)*radius))
                    for u,v in ((-.5,-.005),(.5,-.005),(.5,.005),(-.5,.005))]
        p.sweep([section(.035,.045,0),section(.215,.092,0),section(.926,.064,.048),
                 section(1,.044,.072)],"coal",side={(2,k):"cream" for k in range(4)})


def kite():
    m = FieldModel("Kite")
    m.hull([(.098,.115,.245,.048,0,.018),(.16,.214,.317,.073,0,0),
            (.224,.152,.29,.046,0,.002)],"armor","hull")
    m.block((0,.225,.037),(.136,.019,.139),"team",.025,top="band")
    m.block((0,.19,-.144),(.135,.046,.041),"visor",.014)
    m.bulb((0,.094,-.111),(.061,.058,.06),"alloy",12,7)
    m.pipe((0,.094,-.14),(0,.094,-.186),.042,"night",cap="glass",n=16)
    for i,(s,t) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
        x,z = .258*s,.249*t
        m.bar((.06*s,.157,.077*t),(x,.197,z),.044,.042,"coal",.008)
        m.bar((.064*s,.16,.079*t),(.169*s,.19,.169*t),.048,.047,"hull",.009)
        for a,b,r,tile in ((.155,.21,.044,"trim"),(.21,.222,.044,"team"),(.222,.25,.039,"steel")):
            m.pipe((x,a,z),(x,b,z),r,tile,n=14)
        m.bar((.067*s,.119,.091*t),(.117*s,.007,.116*t),.014,.016,"trim")
        rotor(m,i,(x,.26,z),.230,3)
    for s in SIDES:
        m.pipe((s*.117,.007,-.154),(s*.117,.007,.156),.007,"tire",n=8)
    return m


def kestrel():
    m = FieldModel("Kestrel")
    # Nose to tail sections, with a continuous chine below the cockpit glazing.
    rings = []
    for z,y,w,h in ((-6.91,1.585,.881,.473),(-6.46,1.774,2.095,1.226),(-5.53,1.991,2.657,2.089),
                    (-4.358,2.252,2.998,2.963),(-3.1,2.239,3.13,3.183),(1.725,2.265,3.06,3.212),
                    (3.021,2.524,2.633,2.576),(5.576,3.017,1.462,1.328),(6.842,3.232,.726,.675)):
        rings.append([(u*w,y-v*h,z) for u,v in ((-.297,-.5),(.297,-.5),(.471,-.31),(.5,-.064),
                      (.477,.252),(.322,.46),(0,.5),(-.322,.46),(-.477,.252),(-.5,-.064),(-.471,-.31))])
    sides = {(j,i):"glass" for j in (2,3) for i in (1,2,9,10)}
    sides.update({(0,i):"armor" for i in range(11)})
    sides.update({(2,0):"glass",(4,0):"panel",(6,0):"team"})
    m.sweep(rings,"hull","armor",sides)
    m.smooth.extend(i for i in range(1,len(m.faces)-1) if sides.get(divmod(i-1,11)) != "glass")
    m.bar((0,3.033,-5.53),(0,3.743,-4.358),.084,.076,"armor")
    for s in SIDES:
        m.bar((s*.772,2.967,-5.531),(s*.893,3.751,-4.326),.059,.092,"armor")
        m.bar((s*.884,3.717,-4.339),(s*1.397,3.202,-4.331),.081,.071,"armor")
        m.bar((s*1.397,3.202,-4.331),(s*1.492,2.431,-4.331),.081,.071,"armor")
        m.bar((s*1.208,2.371,-5.524),(s*.795,2.989,-5.51),.058,.061,"armor")
        m.bar((s*.585,2.904,-5.673),(s*.094,2.772,-5.821),.038,.052,"coal")
        for z in (-1.944,-.761,.412):
            m.block((s*1.668,1.403,z),(.081,.115,.324),"alloy",.017)
        for z in (-.26,.355,1.024):
            m.block((s*.691,4.131,z),(.235,.069,.286),"hull",.044)
        m.pipe((s*.831,1.617,-6.506),(s*.831,1.617,-6.602),.092,"trim",cap="lamp",n=10)
    m.block((0,3.894,-.628),(2.044,.431,3.511),"armor",.39,top="vent")
    m.block((0,3.281,5.822),(5.728,.185,1.675),"armor",.372,top="hull")
    for s in SIDES:
        m.bar((s*1.27,2.36,-5.518),(s*1.493,2.443,-4.324),.084,.083,"armor")
        m.block((s*1.536,2.138,-.675),(.126,2.108,3.394),"trim",.036)
        m.block((s*1.593,2.138,-.675),(.067,1.972,3.262),"panel",.029)
        for z in (-1.69,-.676,.338):
            m.block((s*1.64,2.554,z),(.063,.588,.681),"alloy",.03)
            m.block((s*1.675,2.554,z),(.032,.488,.576),"glass",.015)
        m.block((s*1.64,1.886,-.675),(.051,.287,3.24),"team")
        m.block((s*1.457,1.237,.166),(.754,.735,4.791),"armor",.321,top="panel")
        for z in (-4.316,1.374):
            x = (.533 if z<0 else 1.541)*s
            m.bar((x*.81,1.274,z+.14),(x,.341,z),.147,.137,"steel")
            m.pipe((x-.128,.331,z),(x+.128,.331,z),.331,"tire",n=16)
            m.pipe((x,.331,z),(x+s*.144,.331,z),.188,"steel",cap="hub",n=14)
        m.hull([(2.978,.184,1.915,.053,s*2.472,5.592),(5.264,.129,1.213,.044,s*2.875,6.423),
                (5.518,.111,1.103,.041,s*2.926,6.528)],"hull","team",
               {(1,i):"team" for i in range(8)})
        m.block((s*2.889,3.708,-.299),(4.936,.316,2.143),"hull",.414,rotation(0,-s*6),top="panel")
        m.block((s*3.63,3.875,-.212),(.805,.029,2.094),"team",rot=rotation(0,-s*6))
        m.block((s*2.993,3.669,.892),(3.799,.174,.421),"armor",.069,rotation(0,-s*6))
        # Hover configuration, engines vertical above a shrouded exhaust.
        x = s*5.148
        m.hull([(1.841,.914,1.264,.321,x,.144),(2.414,1.307,1.968,.392,x,.079),
                (4.653,1.413,2.029,.418,x,.045),(5.097,1.175,1.512,.381,x,-.104)],
               "armor","alloy", {(1,0):"vent",(1,2):"panel",(1,6):"panel"})
        m.block((x,4.412,.043),(1.438,.265,2.037),"team",.439)
        m.block((x+s*.703,3.683,.065),(.046,.823,1.132),"panel",.02)
        m.block((x+s*.728,3.806,.244),(.021,.332,.585),"vent")
        m.block((x+s*.697,2.817,.059),(.049,.075,1.141),"alloy")
        m.block((x+s*.723,4.433,.039),(.077,.105,.228),"lamp",.03)
        m.pipe((x,1.461,.217),(x,2.003,.217),.463,"alloy",.498,n=16)
        m.pipe((x,5.063,-.232),(x,5.489,-.232),.523,"trim",.376,"steel",16)
        m.pipe((x,5.421,-.232),(x,5.738,-.232),.204,"steel")
        rotor(m,"L" if s<0 else "R",(x,5.766,-.232),3.84,4)
    m.bulb((0,1.201,-6.303),(.374,.358,.332),"trim",12,6)
    m.block((0,1.187,-6.587),(.393,.178,.135),"glass",.049)
    return m


def models():
    for build in (warden, mole, kite, kestrel, hauler):
        yield build()
