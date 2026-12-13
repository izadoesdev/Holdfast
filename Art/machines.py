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
        knot=np.hypot((x-79)*.34,y-146)
        wear+=np.cos(knot*.87)*np.clip(24-knot,0,15)-17*(knot<5)
        wear-=24*(noise(5,105)>.84)
    if key in ("earth", "gravel", "sod", "crete", "pad"):
        wear += 11*noise(8) + 11*noise(106) + grain*1.5
        wear+=10*noise(21)+14*noise(142)-22*(grain<-6)
    if key in ("canvas","flap","tarp","flag","bag"):
        # Folded hems and intermittent thread catches inside the UV gutter.
        wear+=12*(edge==8)-17*((edge==6)|(edge==13))
        wear+=24*((edge==10)&((x+y)%8<5))
        wear-=np.clip((y-174)*.32+noise(14,5)*12,0,29)
    if key == "dust":
        wear += (y-100)*.15 + 11*noise(46, 7)
    if key in ("glass", "visor"):
        wear = 12*np.cos((y+x*.26)/45) + 27*(y+.32*x < 147) + grain*.22
    if key in ("rib", "roof"):
        wear += np.interp(x % 22, [0, 4, 6, 10, 13, 17, 21], [-28,-26,15,12,0,0,-12])
        wear+=rng.uniform(-9,9,12)[x//22]
        wear-=np.clip(noise(49,4)-.37,0,1)*42
        wear+=32*((x%22==9)&(y%64<3))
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
    color = np.asarray(tile) + wear[:,:,None]
    if key in ("hull", "armor", "panel", "cargo", "cream", "dust", "team", "olive"):
        # Mineral splashes and rain streaks collect below the seams. Keep the
        # pigments separate from the underlying side colours and markings.
        runs = np.maximum(0, noise(47, 3)+.34*noise(109, 8)-.38)
        mud = np.clip((y-153)/93 + .32*noise(9, 4) + .14*noise(81), 0, 1)
        flecks = noise(96)+noise(24)*.36 > .76
        deposits = np.clip(.31*mud**2 + .42*mud*flecks + .14*runs, 0, .68)
        color += (paint.rgb("826646")-color)*deposits[:,:,None]
        chip = (edge<2+noise(21)*3) & (noise(87)+.48*noise(12)>.38)
        color[chip] = paint.rgb("66635a") + grain[chip,None]*2
    if key in ("glass", "visor"):
        # A cool sky band above a darker, broken horizon and rubber seal.
        sky = np.clip((126-y-.19*x+6*noise(16, 3))/28,0,1)
        color += sky[:,:,None]*np.array([4,14,22])
        color += np.clip(1-abs(x+.46*y-126)/14,0,1)[:,:,None]*13
        color *= np.clip(.56+edge*.055,.56,1)[:,:,None]
    if key in ("tire", "coal", "rim"):
        color += np.maximum(0,noise(14)+.6*noise(65)-.22)[:,:,None]*np.array([23,16,10])
    return paint.image(color)


def finish_normal(key):
    """Tangent-space relief shared by all liveries. Paint, shadows and glass
    reflections aren't height, so build this from physical features only."""
    rng = np.random.default_rng(2539 + list(COLORS).index(key))
    y,x = np.mgrid[:256,:256]
    edge = np.minimum.reduce((x,y,255-x,255-y))-17
    height = .05*paint.noise(rng,256,256,76)
    if key in ("panel","cargo","flap","pad","grille"):
        height += np.clip((edge-2)*.42,0,1.2)
        if key in ("panel","cargo","flap"):
            radius = np.hypot(np.minimum(x,256-x)-28,np.minimum(y,256-y)-28)
            height += np.clip((5-radius)*.31,0,1)
    if key in ("vent","grille","rib","roof"):
        height += np.interp((x%22) if key in ("rib","roof") else (y%18),
                            [0,3,6,9,15,18], [0,.9,.9,0,0,0])
    if key in ("canvas","tarp","flap","bag","web","flag"):
        height += .46*np.sin(.075*x+paint.noise(rng,256,256,4)*3)
        height += .085*(np.sin(x*2)+np.sin(y*2))
        height += .36*((edge>6)&(edge<13))
    if key in ("earth","gravel","sod","crete","pad"):
        height+=.23*paint.noise(rng,256,256,95)+.12*paint.noise(rng,256,256,158)
    if key in ("plank","wood","log","crate"):
        height+=.22*paint.noise(rng,256,256,6,92)
    if key in ("tire","hub","rim"):
        radius = np.hypot(x-128,y-128)
        height += .24*np.cos(radius*.64) * np.clip((radius-80)/16,0,1)
    if key in ("glass","visor","lamp","night"):
        height *= 0
    dy,dx = np.gradient(height)
    normal = np.stack([-dx,dy,np.ones_like(dx)],axis=2)
    normal /= np.linalg.norm(normal,axis=2,keepdims=True)
    return paint.image(127.5+127.5*normal)


@lru_cache(maxsize=1)
def paint_fleet():
    normals = Image.new("RGB", (2048, 2048), (128,128,255))
    for key, (column, row) in ATLAS.tiles.items():
        normals.paste(finish_normal(key), (column*256, row*256))
    normals.save(MODELS / f"{ATLAS.name}_Normal.png")
    for suffix, livery in LIVERIES.items():
        sheet = Image.new("RGB", (2048, 2048))
        for key, (column, row) in ATLAS.tiles.items():
            sheet.paste(surface(key, livery), (column*256, row*256))
        sheet.save(MODELS / f"{ATLAS.name}{suffix}.png")


class FieldModel(Model):
    """Keep hand-chamfered profiles and tyre treads within budget, without auto-bevels."""
    def __init__(self, name):
        super().__init__(name, ATLAS)
        self.refresh_paint = True

    def export(self, material):
        if self.refresh_paint or not all((MODELS / f"{ATLAS.name}{suffix}.png").exists()
                                         for suffix in LIVERIES):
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
            obj.hide_render = obj.name.endswith(("_Site", "_Frame", "_Debris", "_Breach"))
            if obj.name.endswith(("_Debris", "_Breach")):
                obj.hide_set(True)
        return group


def breach(m, at, radius):
    """A scorched opening and folded sheet edges. Its pivot also anchors smoke."""
    part = m.joint("Breach", at)
    center = part.pivot
    def point(x, y, z):
        return center + Vector((x,y,z))*radius

    # A dark irregular recess, a split lip and peeled strips. Vary the tears
    # per model; keep this a single hidden mesh until the vehicle is lost.
    rim = circle(13, len(m.name)*.41)
    size = [1+.19*sin(i*5.7+at[1]*4) for i in range(len(rim))]
    part.sweep([[point(x*r*spread, h, z*r*spread*.86)
                 for (x,z),r in zip(rim,size)] for h,spread in ((-.24,1.2),(.108,1))],
               "coal", "night")
    for i,(x,z) in enumerate(rim):
        u,v = rim[(i+1)%len(rim)]
        a = point(x*size[i],.08,z*size[i]*.86)
        b = point(u*size[(i+1)%len(rim)],.08,v*size[(i+1)%len(rim)]*.86)
        # Triangular folds with thickness, so both faces catch the light.
        peak = point(x*1.19,.21+(.5+.5*sin(i*7.9+radius))**2*.81,z*.97)
        inset = Vector((x,-.12,z))*(radius*.061)
        part.sweep([[a,b,peak],[a+inset,b+inset,peak+inset]],
                   "steel", ("trim","alloy","rust")[i%3])
    if m.name != "Kite":
        part.tube([point(-.78,.12,.38),point(-.89,.61,.29),point(-.71,.74,-.12),
                   point(-.36,.32,-.33)],radius*.042,"coal",5)
        part.bar(point(.27,.17,.74),point(.97,.6,.24),radius*.15,radius*.1,"steel")


def debris(m, width, depth):
    """Collapsed panels and loose fittings, shown only when the hull comes to rest."""
    part = m.joint("Debris", (0,0,0))
    if m.name == "Kite":
        # Little snapped blade tips and pieces of the fairing, not the
        # full-size sheet metal and hubs scattered around the ground fleet.
        for i in range(9):
            a = i*2.4
            x,z = (width+.053*(i%3))*cos(a),(depth+.045*(i%4))*sin(a)
            tilt = rotation(2+i%3,i*77,-4)
            if i%3 == 0:
                part.block((x,.009,z),(.059,.016,.092),"alloy",.009,tilt,top="trim")
                part.block((x,.017,z),(.021,.004,.066),"steel",rot=tilt)
            elif i%3 == 1:
                part.pipe((x,0,z),(x,.019,z),.022,"trim",cap="hub",n=8)
            else:
                part.hull([(0,.119,.019,.005,0,0),(.008,.121,.016,.004,.008,0)],
                          "coal","trim",rot=tilt,origin=(x,.003,z))
        return
    size = min(width, 1.7)
    # Keep this as one cheap mesh. It rests on the ground plane independently
    # of the rolled vehicle. The live model and roster portraits never draw it.
    for i in range(13):
        a = (i+len(m.name)*.7)*2.4
        x = (width+(.16+i%3*.28)*size)*cos(a)
        z = (depth+(.23+i%4*.21)*size)*sin(a)
        tilt = rotation(6+i%3*4, i*77, -8)
        if i%4 == 0:
            part.block((x,size*.069,z),(size*.4,size*.082,size*.5),"rust",.04*size,tilt,top="trim")
            part.block((x,size*.116,z),(size*.4,size*.03,size*.08),"steel",rot=tilt)
        elif i%4 == 1:
            part.pipe((x,0,z),(x,size*.094,z),size*.106,"alloy",cap="hub",n=8)
            part.pipe((x,size*.09,z),(x,size*.125,z),size*.039,"coal",n=6)
        else:
            part.hull([(0,.18,.27,0,0,0),(.094,.068,.165,0,.063,.047)],
                      "coal" if i%2 else "alloy","rust",rot=tilt,origin=(x,0,z))
    for side in SIDES:
        x = side*(width+.12*size)
        z = side*depth*.37
        part.rounded((x,.31,z),(.17,.88,1.15),"trim",.036,rotation(13,side*17,-side*53))
        part.block((x+.16*side,.46,z),(.19,.68,.56),"rust",.038,rotation(-21,-12,-side*37))
        part.bar((x,.09,z-.95),(x+side*.38,.27,z-.38),.085,.104,"steel")


def wheels(m, stations, track, radius, width):
    for s in SIDES:
        for i, z in enumerate(stations):
            x = s*track
            p = m.joint(f"Wheel{int(s>0)}{i}", (x,radius,z))
            # Rounded shoulders, recessed painted wheel face, chunky alternating lugs.
            layers = []
            for u,r in ((-.5,.83),(-.4,.96),(.38,.96),(.49,.84),(.52,.74),
                        (.51,.62),(.54,.60),(.54,.56),(.43,.49)):
                layers.append([(x+s*width*u,radius+radius*r*b,z+radius*r*a*s)
                               for a,b in circle(20)])
            p.sweep(layers, "tire", "hub", {(j,k):tile for j,tile in
                    enumerate(("tire","coal","tire","rim","tire","alloy","steel","armor")) for k in range(20)})
            # The hub and fasteners sit on the recessed dish, not in mid-air.
            p.pipe((x+s*width*.41,radius,z),(x+s*width*.49,radius,z),radius*.37,"rim",cap="armor",n=16)
            p.pipe((x+s*width*.45,radius,z),(x+s*width*.57,radius,z),radius*.18,"armor",cap="steel",n=10)
            for j in range(20):
                a = j*pi/10
                p.block((x,radius+radius*.954*cos(a),z+radius*.954*sin(a)),
                        (width*.89,radius*.092,radius*.19),"tire",
                        rot=rotation(j*18,(-1)**j*9))
            for u,v in circle(8):
                q = (x+s*width*.485,radius+u*radius*.3,z+v*radius*.3)
                p.pipe(q,(q[0]+s*.03,q[1],q[2]),radius*.035,"steel",n=6)
            m.pipe((0,radius,z),(x,radius,z),.145,"coal",n=8)


def studs(part, a, b, count, r, tile="alloy", axis=(0, 0, 1)):
    """A row of hex bolt heads from a to b, standing out along `axis`."""
    a, b, axis = Vector(a), Vector(b), Vector(axis)
    for i in range(count):
        q = a.lerp(b, (i+.5)/count)
        part.pipe(q, q+axis*r*.7, r, tile, n=6)


def jerrycan(part, p, turn=0, tile="olive"):
    rot = rotation(0, turn)
    part.rounded(p, (.17, .46, .34), tile, .035, rot)
    for dz in (-.06, .06):
        part.rounded(Vector(p)+rot @ Vector((0, .25, dz)), (.035, .05, .05), "coal", .012, rot)
    part.pipe(Vector(p)+rot @ Vector((0, .2, .13)), Vector(p)+rot @ Vector((0, .29, .15)), .03, "steel", n=8)


def cage(part, x, y, z, w, h):
    """Wire guard over a lamp cluster."""
    for u in (-.5, 0, .5):
        part.tube([(x+u*w, y-h*.5, z), (x+u*w, y-h*.5, z-.09), (x+u*w, y+h*.5, z-.09), (x+u*w, y+h*.5, z)],
                  .011, "coal", 5)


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


def slide(model, base, tip, width, color):
    """The moving mesh's origin is its visible end, including at distant LOD.
    Its parent supplies the pitch pivot; Unity derives travel from the pair."""
    cradle = model.joint("Cradle", base)
    shaft = model.joint("Emitter", tip)
    a, b = cradle.pivot, shaft.pivot
    def at(t):
        return a.lerp(b, t)
    cradle.pipe(at(-.045),at(.19),width*1.62,"trim",width*1.35,"steel",12)
    shaft.pipe(a,at(.95),width,color,width*.78,n=12)
    shaft.pipe(at(.32),at(.48),width*1.09,"armor",width,n=12)
    shaft.pipe(at(.89),b,width*.99,"alloy",width*.94,"night",12)
    for t in (.22,.48,.91):
        shaft.pipe(at(t),at(t+.018),width*1.14,"trim",n=12)
    return cradle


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
    # Keep the plinth fixed. The entire miniature on top turns as one piece.
    m.pipe((.268,2.287,-.122),(.268,2.445,-.122),.728,"trim",.66,"armor",16)
    t = m.joint("Turret",(.268,2.445,-.122))
    t.pipe((.268,2.445,-.122),(.268,2.582,-.122),.557,"armor",.45,"hull",12)
    t.block((.268,2.753,-.183),(.635,.424,.924),"panel",.11,top="hull")
    t.block((.664,2.737,-.127),(.302,.347,.674),"armor",.046,front="visor")
    t.block((-.12,2.813,-.221),(.214,.451,.452),"armor",.035,front="glass")
    slide(m,(.267,2.855,-.538),(.267,2.855,-2.2),.064,"coal")
    d = m.joint("Turret_Detail", t.pivot)
    d.pipe((.52,2.8,-.6),(.52,2.8,-1.12),.022,"coal",n=6)
    for s in SIDES:
        for i in range(3):
            q = Vector((.268+s*.36,2.72+i*.085,.12))
            d.pipe(q,q+Vector((s*.11,.04,-.17)),.042,"trim",cap="night",n=8)
    d.rounded((-.16,2.69,.28),(.32,.26,.42),"olive",.04)
    d.pipe((-.08,2.99,.26),(-.08,4.2,.4),.012,"coal",.006,n=5)
    d = m.detail
    # Commander's and driver's hatches with hinges and handles; periscope hoods.
    for s in SIDES:
        for z in (1.28,2.74):
            d.pipe((s*.94,2.39,z-.38),(s*.94,2.39,z+.38),.04,"steel",n=8)
            d.tube([(s*.25,2.38,z-.15),(s*.25,2.44,z-.1),(s*.25,2.44,z+.1),(s*.25,2.38,z+.15)],.015,"alloy",5)
            studs(d,(s*.1,2.375,z-.58),(s*.1,2.375,z+.58),6,.022,"alloy",(0,1,0))
    for x,z,r in ((-.547,-1.743,.498),(-.67,-.54,.388)):
        for a in (-.62,0,.62):
            d.rounded((x+r*1.03*sin(a),2.5,z-r*1.03*cos(a)),(.26,.03,.16),"armor",.01,rotation(0,-a*180/pi))
    # Bolted appliqué seams, towing eyes, cable and pioneer tools along the hull.
    for s in SIDES:
        for i,z in enumerate((-2.77,-1.38,.01,1.4,2.79)):
            studs(d,(s*1.43,1.48,z-.6),(s*1.43,1.48,z+.6),5,.026,"alloy",(s,0,0))
            studs(d,(s*1.39,1.97,z-.6),(s*1.39,1.97,z+.6),5,.026,"alloy",(s,0,0))
        for z in (-3.93,3.93):
            d.lathe((s*.62,1.02,z),(s*.62,1.02,z+(.16 if z>0 else -.16)),[(0,.09),(1,.09)],"coal",8)
            d.tube([(s*.56,.95,z+(.12 if z>0 else -.12)),(s*.62,.85,z+(.18 if z>0 else -.18)),
                    (s*.68,.95,z+(.12 if z>0 else -.12))],.03,"steel",6)
        d.tube([(s*1.47,1.36,-3.2),(s*1.5,1.3,-1.8),(s*1.5,1.3,1.8),(s*1.47,1.36,3.2)],.025,"steel",6)
        d.lathe((s*1.0,2.32,-2.9),(s*1.0,2.32,-1.9),[(0,.022),(1,.022)],"wood",6)
        d.rounded((s*1.0,2.32,-2.95),(.2,.02,.26),"steel",.008)
        jerrycan(d,(s*.75,1.65,4.02),90)
        cage(d,s*.93,1.488,-3.95,.36,.22)
        d.rounded((s*1.0,1.48,3.94),(.22,.12,.04),"red",.015)
        d.rounded((s*1.2,.72,3.6),(.5,.5,.02),"coal",.01)
    d.tube([(-.6,1.9,3.92),(-.2,1.6,3.97),(.2,1.6,3.97),(.6,1.9,3.92)],.025,"steel",6)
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
    gate = m.joint("Gate",(0,1.365,4.171))
    gate.block((0,1.675,4.171),(2.453,.602,.103),"panel",.04)
    gate.block((0,1.739,4.23),(1.15,.159,.025),"hazard")
    for s in SIDES:
        gate.block((s*.87,1.86,4.26),(.24,.055,.064),"alloy")
        gate.pipe((s*.76,1.36,4.223),(s*1.07,1.36,4.223),.047,"steel",n=8)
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
    # The hoop frame stays when the canvas folds away over the empty bed.
    canopy = m.joint("Canopy",(0,1.96,-1.174))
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
                        start = len(canopy.verts)
                        canopy.verts.extend((u*(1+side*.007),v+side*.009,w) for u,v,w in points)
                        canopy.face(tuple(range(start,start+4))[::side],"team" if j==1 and k==0 else "canvas")
    m.block((0,2.416,-1.159),(2.359,1.012,.065),"canvas",.03)
    m.hull([(2.839,2.331,.073,0,0,-1.159),(3.115,1.551,.073,0,0,-1.159),
            (3.196,.242,.073,0,0,-1.159)],"canvas")
    for s in SIDES:
        for z in (-.504,.827,2.145,3.468):
            canopy.block((s*1.234,2.08,z),(.035,.21,.055),"web")
            canopy.block((s*1.252,2.028,z),(.035,.059,.074),"steel")
        m.bar((s*.125,2.012,-4.084),(s*.925,2.371,-3.969),.029,.044,"coal")
    canopy.pipe((-1.193,2.904,4.123),(1.193,2.904,4.123),.127,"tarp")
    d = m.detail
    # Grille slats, bumper bolts, wipers, mirrors, steps, fuel tank straps,
    # spare wheel and the tilt's tie-down rope.
    for i in range(7):
        d.rounded((0,1.3+i*.08,-4.15),(1.3,.03,.03),"coal",.008)
    studs(d,(-1.1,.95,-4.25),(1.1,.95,-4.25),8,.025,"steel",(0,0,-1))
    for s in SIDES:
        d.tube([(s*.1,2.42,-3.92),(s*.4,2.6,-3.88),(s*.75,2.7,-3.84)],.012,"coal",5)
        d.rounded((s*1.42,2.32,-3.68),(.05,.46,.26),"glass",.02)
        for y in (.58,.86):
            d.rounded((s*1.21,y,-2.0),(.1,.04,.46),"alloy",.012)
        for z in (-.5,.4):
            d.rounded((s*1.27,.815,z),(.02,.66,.06),"coal",.008)
        d.rounded((s*.95,1.0,4.26),(.26,.13,.05),"red",.015)
        d.rounded((s*1.05,.42,3.95),(.5,.44,.02),"coal",.01)
        d.tube([(s*1.16,1.95,-1.14),(s*1.16,2.34,-1.25),(s*1.16,2.34,-1.45)],.024,"web")
        for j in range(5):
            z = -.6+j*1.1
            d.tube([(s*1.25,2.08,z),(s*1.255,1.85,z+.2),(s*1.265,1.6,z+.1)],.01,"rope",4)
    d.lathe((0,1.75,-1.35),(0,1.75,-1.05),[(0,.48),(.1,.5),(.9,.5),(1,.48)],"tire",16,smooth=False)
    d.lathe((0,1.75,-1.36),(0,1.75,-1.04),[(0,.25),(1,.25)],"rim",10,smooth=False)
    for i in range(3):
        d.rounded((0,2.98,-3.6+i*.25),(.18,.08,.12),"amber",.03)
    load = m.joint("Freight",(0,1.364,1.494))
    for x in (-.56,.56):
        for z in (-.467,.814,2.095,3.376):
            load.block((x,1.45,z),(1.091,.161,1.196),"plank")
            load.block((x,2.006,z),(1.052,.964,1.145),"crate",.034,top="cargo")
            for offset in (-.337,.337):
                load.block((x+offset,2.015,z),(.065,.995,1.167),"web")
    return m


def running_gear(m, pivots, edge, segments, pitch, height):
    """The static tyre silhouette survives at any zoom. Only the close-up hubs
    and the two runs of shoes need movable meshes, not one object per pad."""
    for i,(y,z,r) in enumerate(pivots):
        hub = m.joint(f"Roll{i}_Detail",(0,y,z))
        for s in SIDES:
            x = edge*s
            hub.pipe((x,y,z),(x+s*.026,y,z),r,"alloy",cap="hub",n=14)
            for a,b in circle(6):
                v,w = y+r*a*.67,z+r*b*.67
                hub.pipe((x+s*.023,v,w),(x+s*.052,v,w),.028,"steel",n=5)
            hub.block((x+s*.041,y+.32*r,z),(.026,.4*r,.046),"cream")
    for s,side in zip(SIDES,"LR"):
        belt = m.joint("Belt"+side+"_Detail",(edge*s,height,0))
        for j in range(segments):
            z = pitch*(j-(segments-1)*.5)
            belt.block((edge*s,height,z),(.098,.138,pitch*.68),"rim",.019)
            belt.block(((edge+.045)*s,height,z),(.054,.055,.09),"alloy")


def mole():
    frame = FieldModel("Mole")
    frame.block((0,.626,0),(2.279,.653,3.495),"alloy",.18)
    for s in SIDES:
        x = s*1.127
        frame.block((x,.588,0),(.537,.982,3.654),"coal",.053)
        for j in range(7):
            z = (j-3)*.602
            r = .472 if j in (0,6) else .289
            y = .58 if j in (0,6) else .38
            frame.pipe((s*.816,y,z),(s*1.463,y,z),r,"tire",cap="alloy",n=14)
            frame.pipe((s*1.46,y,z),(s*1.488,y,z),r*.786,"dust",cap="hub",n=14)
        for j in range(16):
            for y in (.073,1.087):
                frame.block((x,y,(j-7.5)*.231),(.788,.146,.211),"tire")
                frame.block((x,y+(.074 if y>1 else -.054),(j-7.5)*.231),(.776,.038,.055),"alloy")
        for end in SIDES:
            for a in range(-75,76,25):
                frame.block((x,.58+.499*sin(radians(a)),end*(1.832+.499*cos(radians(a)))),
                            (.783,.204,.129),"tire",rot=rotation(-a*end))
    running_gear(frame, [(.58 if j in (0,6) else .38, (j-3)*.602, .235) for j in range(7)],
                 1.509,16,.231,.104)
    frame.pipe((0,1.011,0),(0,1.339,0),1.067,"trim",cap="alloy",n=18)
    m = frame.joint("Cab",(0,1.313,0))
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
    d = frame.joint("Cab_Detail",m.pivot)
    for s in SIDES:
        x = s*1.127
        for j in range(16):
            for y in (.0,1.16):
                frame.detail.block((x,y,(j-7.5)*.231),(.8,.05,.03),"coal")
        for j in range(12):
            a = j*pi/6
            frame.detail.block((s*1.49,.58+.5*sin(a),-1.832+.5*cos(a)),(.04,.09,.09),"alloy",rot=rotation(-a*180/pi))
        d.tube([(s*1.47,2.0,1.8),(s*1.5,2.6,1.75),(s*1.5,2.6,.6),(s*1.47,2.0,.55)],.025,"hazard",6)
        # Mount the lifting eyes on the rear deck, not at cab-window height.
        d.rounded((s*.55,2.513,1.6),(.21,.036,.24),"trim",.01)
        d.tube([(s*.55,y,z) for y,z in ((2.52,1.53),(2.605,1.55),(2.63,1.6),
                                         (2.605,1.65),(2.52,1.67))],.024,"steel",8)
    for y in (1.35,1.7):
        d.rounded((-1.55,y,-.2),(.22,.04,.4),"alloy",.01)
    d.tube([(-1.47,2.0,-1.75),(-1.5,3.2,-1.7),(-1.5,3.2,-.4)],.022,"hazard",6)
    for x in (-1.2,-.35):
        d.tube([(x,2.6,-1.68),(x+.25,3.05,-1.66)],.012,"coal",4)
    pivot = (.381,1.94,-1.147)
    elbow = (.381,4.022,-3.293)
    tip = (.381,3.534,-5.778)
    wrist = (.381,1.215,-6.653)
    arm = frame.joint("Boom",pivot)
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
    # Hydraulic hoses running down the boom to the rams.
    for s in SIDES:
        q = Vector((s*.12,.33,.05))
        arm.tube([Vector(pivot)+q,Vector(pivot).lerp(Vector(elbow),.5)+q,Vector(elbow)+q+Vector((0,.08,0)),
                  Vector(elbow).lerp(Vector(tip),.5)+q,Vector(tip)+q],.03,"coal",6)
    bucket = frame.joint("Bucket",wrist)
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
        x = .381+(i-2)*.273
        bucket.hull([(-.06,.15,.12,.03,0,0),(.1,.13,.1,.03,0,-.04),(.26,.05,.04,.012,0,-.06)],"steel",
                    rot=rotation(-90-12),origin=(x,.279,-5.83))
    for s in SIDES:
        bucket.rounded((.381+s*.62,.42,-6.1),(.06,.25,.3),"steel",.02,rotation(-12))
    return frame


def rotor(m, suffix, center, radius, count):
    p = m.joint(f"Rotor{suffix}",center)
    x,y,z = center
    p.pipe((x,y-radius*.071,z),(x,y+radius*.057,z),radius*.081,"alloy",radius*.059,"armor",12)
    p.lathe((x,y+radius*.057,z),(x,y+radius*.16,z),[(0,radius*.06),(.5,radius*.045),(1,radius*.006)],"armor",12)
    for i in range(count):
        angle = i*360/count
        def section(t, chord, offset):
            return [Vector(center)+rotation(6,angle) @ Vector((t*radius,v*radius,(u*chord+offset)*radius))
                    for u,v in ((-.5,-.005),(.5,-.005),(.5,.005),(-.5,.005))]
        p.sweep([section(.035,.045,0),section(.1,.07,0),section(.215,.092,0),section(.6,.08,.02),
                 section(.926,.064,.048),section(1,.044,.072)],"coal",side={(4,k):"cream" for k in range(4)})
        p.rounded(Vector(center)+rotation(6,angle) @ Vector((.12*radius,0,0)),
                  (.09*radius,.035*radius,.11*radius),"alloy",.01*radius,rotation(6,angle))


def kite():
    m = FieldModel("Kite")
    m.hull([(.098,.115,.245,.048,0,.018),(.16,.214,.317,.073,0,0),
            (.224,.152,.29,.046,0,.002)],"armor","hull")
    m.block((0,.225,.037),(.136,.019,.139),"team",.025,top="band")
    m.block((0,.19,-.144),(.135,.046,.041),"visor",.014)
    g = m.joint("Gimbal",(0,.094,-.111))
    g.bulb(g.pivot,(.061,.058,.06),"alloy",12,7)
    g.pipe((0,.094,-.14),(0,.094,-.186),.042,"night",cap="glass",n=16)
    g.pipe((0,.094,-.185),(0,.094,-.189),.018,"steel",cap="visor",n=10)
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
    d = m.detail
    for s,t in ((1,1),(-1,1),(-1,-1),(1,-1)):
        d.lathe((.258*s,.225,.249*t),(.258*s,.262,.249*t),[(0,.03),(1,.026)],"alloy",10)
        d.rounded((.258*s,.19,.249*t+.05*t),(.02,.012,.02),"red" if s>0 else "lamp",.004)
    d.pipe((0,.22,.11),(0,.32,.13),.004,"coal",n=4)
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
        # The glazed doors slide aft for the relief team. Keep the dark
        # interior, jamb and sill on the fuselage, not on the sliding panel.
        m.block((s*1.536,2.138,-.675),(.126,2.108,3.394),"trim",.036)
        m.block((s*1.603,2.138,-1.482),(.017,1.88,1.52),"night")
        for z in (-2.18,-.79):
            m.pipe((s*1.619,1.29,z),(s*1.619,3,z),.024,"alloy",n=6)
        m.block((s*1.615,1.204,-1.48),(.036,.072,1.458),"hazard")
        door = m.joint("Door"+("L" if s<0 else "R"),(s*1.66,2.138,-.675))
        door.block((s*1.66,2.138,-.675),(.067,1.972,3.262),"panel",.029)
        for z in (-1.69,-.676,.338):
            door.block((s*1.704,2.554,z),(.063,.588,.681),"alloy",.03)
            door.block((s*1.739,2.554,z),(.032,.488,.576),"glass",.015)
        door.block((s*1.704,1.886,-.675),(.051,.287,3.24),"team")
        door.block((s*1.707,2.171,-2.1),(.05,.083,.222),"trim",.016)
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
        # The detail and rotor are parented to the same tilting nacelle at bind time.
        x = s*5.148
        side = "L" if s<0 else "R"
        pod = m.joint("Tilt"+side,(x,3.708,-.299))
        pod.hull([(1.841,.914,1.264,.321,x,.144),(2.414,1.307,1.968,.392,x,.079),
                (4.653,1.413,2.029,.418,x,.045),(5.097,1.175,1.512,.381,x,-.104)],
               "armor","alloy", {(1,0):"vent",(1,2):"panel",(1,6):"panel"})
        pod.block((x,4.412,.043),(1.438,.265,2.037),"team",.439)
        pod.block((x+s*.703,3.683,.065),(.046,.823,1.132),"panel",.02)
        pod.block((x+s*.728,3.806,.244),(.021,.332,.585),"vent")
        pod.block((x+s*.697,2.817,.059),(.049,.075,1.141),"alloy")
        pod.block((x+s*.723,4.433,.039),(.077,.105,.228),"lamp",.03)
        pod.pipe((x,1.461,.217),(x,2.003,.217),.463,"alloy",.498,n=16)
        pod.pipe((x,5.063,-.232),(x,5.489,-.232),.523,"trim",.376,"steel",16)
        pod.pipe((x,5.421,-.232),(x,5.738,-.232),.204,"steel")
        rotor(m,side,(x,5.766,-.232),3.84,4)
        d = m.joint("Tilt"+side+"_Detail",pod.pivot)
        d.lathe((x,4.2,-1.1),(x,4.2,-1.25),[(0,.5),(1,.55)],"trim",16,smooth=False)
        d.lathe((x,1.85,.15),(x,1.7,.15),[(0,.38),(1,.33)],"night",16,smooth=False)
        studs(d,(x+s*.72,2.4,-.8),(x+s*.72,2.4,.9),7,.03,"alloy",(s,0,0))
        d.rounded((x+s*.74,3.2,.065),(.02,1.4,1.0),"trim",.006)
    d = m.detail
    d.pipe((.35,2.2,-6.6),(.42,2.25,-8.1),.05,"steel",.03,n=8)
    d.pipe((-.4,1.35,-6.7),(-.4,1.35,-7.1),.02,"coal",n=6)
    for s in SIDES:
        d.rounded((s*1.58,2.25,-3.0),(.03,1.9,1.3),"trim",.01)
        d.tube([(s*1.6,1.4,-3.5),(s*1.63,1.4,-2.5)],.02,"steel",5)
        for z in (-2.2,-.8,.6):
            d.rounded((s*1.61,1.05,z),(.04,.05,.3),"steel",.015)
    d.pipe((0,3.33,5.0),(0,4.6,6.2),.015,"coal",.008,n=5)
    g = m.joint("Gimbal",(0,1.201,-6.303))
    g.bulb(g.pivot,(.374,.358,.332),"trim",12,6)
    g.block((0,1.187,-6.587),(.393,.178,.135),"glass",.049)
    return m


def service_van(medical):
    m = FieldModel("Ambulance" if medical else "Workshop")
    wheels(m,(-1.73,1.53),.93,.49,.354)
    finish = "cream" if medical else "hull"
    m.block((0,.69,0),(1.91,.43,5.34),"coal",.08)
    m.block((0,1.12,-1.6),(2.14,.62,2.34),"armor",.08)
    m.hull([(1.43,2.13,2.19,.09,0,-1.57),(2.29,2.04,1.6,.1,0,-1.33)],"glass")
    m.block((0,2.33,-1.34),(2.16,.15,1.8),finish,.07)
    m.block((0,1.11,-2.79),(1.27,.42,.08),"vent")
    lights(m,.87,1.17,-2.78)
    m.block((0,1.32,1.13),(2.27,.96,3.12),finish,.06)
    d = m.detail
    m.block((0,.826,2.713),(1.461,.098,.428),"steel",.023,top="hazard")
    d.block((0,1.497,-2.404),(1.07,.031,.24),"team")
    d.block((0,1.52,-2.416),(.47,.03,.18),"flag")
    # Follow the taper of the cab rather than leaving an unbroken glass box.
    d.bar((0,1.43,-2.678),(0,2.29,-2.144),.049,.051,"trim")
    d.rounded((0,.783,-2.766),(2.26,.176,.233),"alloy",.042)
    for j in range(5):
        d.block((0,.98+j*.068,-2.836),(1.225,.021,.027),"trim")
    studs(d,(-.94,.85,-2.68),(.94,.85,-2.68),8,.04,"alloy",(0,0,-1))
    for s in SIDES:
        d.bar((s*.98,1.43,-2.666),(s*.92,2.29,-2.13),.078,.071,finish)
        d.bar((s*1.036,1.424,-.583),(s*.998,2.29,-.634),.075,.126,finish)
        d.block((s*1.073,1.448,-1.521),(.046,.041,1.94),"trim")
        # Rolled wheel arch lips, rear splash guards and side markers.
        for z in (-1.73,1.53):
            x=s*(1.138 if z<0 else 1.166)
            arc=[(x,.49+.577*sin(j*pi/10),z+.606*cos(j*pi/10)) for j in range(11)]
            d.tube(arc,.041,"trim",6)
            d.block((s*.953,.377,z+.609),(.365,.437,.033),"tire")
            d.block((x,1.177,z+.376),(.025,.057,.149),"amber" if z<0 else "red")
        d.rounded((s*1.075,1.219,-1.364),(.084,.497,1.272),finish,.021)
        d.bar((s*1.03,1.935,-2.02),(s*1.284,1.85,-2.073),.046,.045,"steel")
        d.rounded((s*1.284,1.796,-2.073),(.12,.28,.085),"coal",.015)
        d.block((s*1.284,1.796,-2.022),(.1,.245,.02),"glass")
        d.block((s*1.13,1.353,-.89),(.05,.059,.215),"trim")
        d.block((s*1.064,.58,-.576),(.19,.073,.876),"steel")
        d.tube([(s*.12,1.505,-2.651),(s*.27,1.734,-2.56),(s*.723,1.902,-2.503)],.017,"coal",5)
        m.block((s*1.055,1.43,-1.45),(.06,1.88,.097),"alloy")
        m.block((s*1.084,1.08,-1.48),(.04,.23,1.64),"team")
        m.block((s*.91,.98,2.72),(.32,.16,.08),"red")
        for z in (-.28,1.07,2.44):
            m.block((s*1.14,1.38,z),(.06,.81,.07),"alloy")
    if medical:
        m.block((0,2.26,1.13),(2.27,1.26,3.12),finish,.07)
        for w,d in ((1.32,.42),(.42,1.32)):
            m.block((0,2.9+(w>1)*.01,1.12),(w,.032,d),"team")
            for s in SIDES:
                m.block((s*(1.14+(w>1)*.01),2.08,1.08),(.04,w,d),"team")
        m.block((0,2.48,-1.4),(1.606,.17,.37),"alloy",.06)
        m.block((0,1.912,2.708),(1.925,1.784,.065),"night")
        for s,side in zip(SIDES,"LR"):
            m.rounded((s*.568,2.596,-1.4),(.468,.19,.339),"team",.043)
            m.block((s*.438,1.26,2.756),(.719,.395,.082),"cargo")
            door = m.joint("Door"+side,(s*.969,1.894,2.84))
            door.rounded((s*.485,1.915,2.84),(.962,1.794,.095),finish,.027)
            door.rounded((s*.468,2.305,2.903),(.653,.497,.052),"visor",.025)
            door.block((s*.487,1.663,2.908),(.944,.161,.049),"team")
            door.block((s*.142,1.836,2.948),(.064,.233,.051),"steel")
            for y in (1.239,2.62):
                door.block((s*.947,y,2.891),(.122,.183,.062),"alloy")
    else:
        m.block((0,1.96,.29),(2.19,.88,1.23),"trim",.06,front="vent")
        m.block((0,2.496,-1.437),(.305,.237,.305),"amber",.068)
        bench = m.joint("Gate",(0,1.727,2.736))
        bench.rounded((0,2.087,2.736),(1.601,.703,.083),"alloy",.021)
        bench.block((0,2.311,2.784),(1.532,.194,.042),"hazard")
        for s in SIDES:
            bench.block((s*.68,2.029,2.794),(.081,.354,.063),"steel")
            d.rounded((s*1.152,1.377,1.814),(.074,.662,.974),"panel",.027)
            for h in (1.27,1.443):
                d.block((s*1.194,h,1.814),(.051,.056,.797),"trim")
        for s in SIDES:
            m.block((s*.85,1.96,1.73),(.53,.5,1.63),"crate")
            for z in (-.23,2.41):
                m.bar((s,1.74,z),(s,2.63,z),.08,.08,"steel")
                m.bar((s,2.63,z),(0,2.63,z),.08,.08,"steel")
            for j in range(3):
                x=s*(.14+.31*j)
                m.pipe((x,2.78,-.87),(x,2.78,2.84),.118,"silver",n=9)
    return m


def tracks(m, count, gauge, width):
    # A dark inset behind the wheels keeps the tread silhouette solid at map scale.
    end = (count-1)*.42
    running_gear(m, [(.59 if i in (0,count-1) else .5, i*.84-end, .314) for i in range(count)],
                 gauge+width*.46+.081,3*(count-1),.28,.108)
    for s in SIDES:
        x = gauge*s
        edge = x+s*width*.46
        m.block((x,.59,0),(width*.64,1.01,end*2+.12),"night")
        for i in range(count):
            z = i*.84-end
            y = .59 if i in (0,count-1) else .5
            m.pipe((x,y,z),(edge,y,z),.411,"coal",cap="tire",n=16)
            m.pipe((edge,y,z),(edge+s*.045,y,z),.354,"dust",cap="hub",n=16)
            m.pipe((edge+s*.04,y,z),(edge+s*.08,y,z),.109,"armor",cap="steel",n=8)
        for j in range(3*(count-1)):
            z = .28*j-end+.14
            for y in (.06,1.12):
                m.block((x,y,z),(width,.12,.264),"tire")
                m.block((edge,y,z),(.092,.13,.16),"alloy")
        for sign in SIDES:
            for a in range(-75,76,30):
                p = (x,.59+.53*sin(radians(a)),sign*(end+.53*cos(radians(a))))
                m.block(p,(width,.266,.12),"tire",rot=rotation(-sign*a))
        m.rounded((x,1.24,0),(width+.09,.18,2*end+1.26),"dust",.042,top="hull")
        for i in range(count):
            z = i*.84-end
            m.rounded((edge+s*.06,1.19,z),(.159,.66,.816),"armor",.036,
                      side={(1,2 if s>0 else 6):"panel"})
            m.block((edge+s*.146,1.25,z),(.02,.24,.804),"team" if i in (2,3) else "hull")
            m.block((edge+s*.147,1.459,z),(.045,.058,.31),"alloy")


def roof_hatch(m, x, y, z, r):
    m.pipe((x,y-.02,z),(x,y+.052,z),r,"trim",n=14)
    m.pipe((x,y+.051,z),(x,y+.12,z),r*.94,"armor",cap="panel",n=14)
    m.block((x,y+.144,z),(r,.058,.082),"steel")
    m.block((x,y+.134,z-r*.78),(r,.167,.165),"alloy",.026,front="glass")


def tank():
    m = FieldModel("Tank")
    tracks(m,8,1.49,.84)
    m.hull([(.32,2.06,6.13,.3,0,0),(1.13,2.3,7.28,.29,0,0),
            (1.32,3.73,7.32,.39,0,0),(1.69,3.29,5.95,.38,0,.41)],
           "armor","hull",{(2,0):"hull",(0,0):"dust"})
    lights(m,1.34,1.28,-3.548)
    m.block((0,1.515,-3.113),(1.47,.042,.664),"team",rot=rotation(-18.7))
    m.pipe((0,1.67,-.18),(0,1.86,-.18),1.39,"trim",n=20)
    t = m.joint("Turret",(0,1.82,-.18))
    t.hull([(1.82,2.73,3.2,.55,0,-.18),(2.14,3.26,3.74,.76,0,-.26),
            (2.61,2.65,3.09,.55,0,-.1),(2.68,2.53,2.96,.51,0,-.1)],
           "armor","hull",{(1,i):"panel" for i in (1,2,6,7)})
    cradle = slide(m,(0,2.246,-1.98),(0,2.246,-5.49),.146,"armor")
    cradle.block((0,2.246,-2.04),(.71,.618,.72),"hull",.125,front="panel")
    d = m.joint("Turret_Detail", t.pivot)
    d.rounded((0,2.699,.401),(.411,.068,.649),"panel",.021)
    for s in SIDES:
        roof_hatch(t,s*.62,2.68,-.37,.438)
        m.block((s*.79,1.728,2.555),(1.39,.095,1.32),"alloy",.06,top="vent")
        for z in (2.16,2.55,2.94):
            m.block((s*.79,1.79,z),(1.34,.064,.059),"armor")
        t.rounded((s*.694,2.72,.834),(1.15,.103,.465),"team",.032)
        t.rounded((s*1.49,2.362,.63),(.42,.482,1.235),"tarp",.092)
        for z in (.26,.97):
            t.block((s*1.49,2.37,z),(.433,.483,.077),"web",.04)
        t.pipe((s*.95,2.66,.34),(s*1.02,3.56+s*.156,.54),.023,"coal",.009,n=6)
        d.tube([(s*1.33,2.552,.05),(s*1.53,2.72,.12),(s*1.53,2.72,1.116),(s*1.26,2.532,1.147)],.029,"alloy")
        studs(d,(s*.22,2.685,-1.344),(s*.851,2.685,-1.344),5,.03,"steel",(0,1,0))
        studs(m.detail,(s*1.829,1.325,-2.711),(s*1.829,1.325,2.711),14,.031,"steel",(s,0,0))
        jerrycan(m.detail,(s*1.439,1.918,2.69),0,"olive")
        cage(m.detail,s*1.34,1.28,-3.641,.418,.232)
        m.block((s*1.27,1.355,3.63),(.36,.111,.086),"red")
        grab(m,s*.79,.97,-3.519,.24,.19)
    return m


def ifv():
    m = FieldModel("IFV")
    tracks(m,7,1.255,.684)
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
    m.pipe((.166,2.399,0),(.166,2.595,0),.989,"trim",n=16)
    t = m.joint("Turret",(.166,2.556,0))
    t.hull([(2.556,1.97,2.12,.34,.166,0),(3.207,1.643,1.652,.302,.166,.157)],
           "hull","panel",{(0,0):"armor",(0,2):"team",(0,6):"team"})
    roof_hatch(t,.313,3.207,.222,.459)
    t.rounded((-.785,2.976,-.368),(.536,.615,.933),"armor",.06,top="panel")
    t.block((-.785,3.042,-.843),(.431,.274,.044),"visor")
    slide(m,(.211,2.932,-.748),(.211,2.932,-2.996),.084,"alloy")
    d = m.joint("Turret_Detail", t.pivot)
    for s in SIDES:
        grab(d,.172+s*.625,3.262,-.295,.375,.189)
        studs(d,(.156+s*.42,3.214,.78),(.156+s*.67,3.214,.78),3,.022,"alloy",(0,1,0))
        studs(m.detail,(s*1.571,1.897,-1.31),(s*1.571,1.897,2.78),12,.028,"steel",(s,0,0))
        m.detail.tube([(s*.979,2.43,1.82),(s*1.041,2.607,1.86),(s*1.041,2.607,2.707),
                       (s*.979,2.43,2.752)],.023,"alloy")
        for z in (1.831,2.603):
            m.detail.rounded((s*.142,2.55,z),(.147,.061,.096),"steel",.021)
    return m


def afv():
    m = FieldModel("AFV")
    wheels(m,(-1.577,1.47),1.039,.61,.462)
    m.hull([(.464,1.429,3.832,.206,0,0),(1.134,1.664,4.848,.23,0,0),
            (1.292,2.445,4.963,.24,0,0),(1.627,2.249,4.274,.235,0,.285)],
           "armor","hull",{(2,0):"panel"})
    lights(m,.802,1.313,-2.42)
    m.hull([(1.588,2.169,3.037,.226,0,.516),(2.386,1.844,2.204,.178,0,.679)],
           "glass","armor",{(0,i):"hull" for i in (1,3,4,5,7)})
    m.rounded((0,2.427,.68),(1.964,.147,2.38),"hull",.047,cut=.191)
    m.bar((0,1.605,-1.034),(0,2.421,-.414),.081,.077,"armor")
    m.block((0,1.65,-1.441),(.626,.05,.764),"team")
    m.block((0,1.019,-2.328),(1.134,.366,.089),"grille",rot=rotation(-33))
    # The relay carrier has a distinctive moving communications pod.
    m.pipe((0,2.491,.371),(0,2.65,.371),.591,"trim",cap="armor",n=14)
    t = m.joint("Turret",(0,2.65,.371))
    t.rounded((0,2.767,.371),(.86,.274,.775),"armor",.051)
    t.rounded((0,3.126,.325),(1.179,.542,.245),"hull",.072,rotation(-16),side={(1,0):"visor"})
    t.block((0,3.129,.462),(.887,.209,.056),"team",.021,rotation(-16))
    t.rounded((.48,2.83,.305),(.36,.31,.63),"panel",.04)
    slide(m,(.48,2.83,.05),(.48,2.83,-1.62),.064,"coal")
    d = m.joint("Turret_Detail",t.pivot)
    for x in (-.44,-.228,0,.228,.44):
        d.block((x,3.096,.181),(.033,.348,.077),"alloy",rot=rotation(-16))
    for s in SIDES:
        cage(m.detail,s*.802,1.313,-2.517,.44,.239)
        m.detail.tube([(s*1.006,1.679,.387),(s*1.161,1.76,.471),(s*1.161,1.76,.896),
                       (s*1.006,1.679,1.056)],.024,"alloy")
        grab(m.detail,s*.477,2.566,1.521,.359,.183)
        m.block((s*1.066,1.822,.668),(.119,.53,2.395),"panel",.033,rotation(0,0,11*s))
        m.block((s*1.125,1.823,.667),(.034,.234,2.375),"team",rot=rotation(0,0,11*s))
        for z in (.42,1.249):
            m.block((s*.998,2.227,z),(.079,.45,.083),"armor",rot=rotation(0,0,11*s))
        m.block((s*1.098,1.069,-.031),(.371,.101,1.688),"steel",.04,top="vent")
        m.block((s*.68,2.513,1.289),(.376,.041,.961),"team")
        jerrycan(m,(s*.82,1.867,2.103),90)
        m.block((s*.805,1.321,2.453),(.302,.146,.123),"red")
    m.pipe((0,1.77,1.915),(0,1.77,2.388),.546,"tire",cap="hub",n=18)
    m.pipe((-.72,2.48,1.617),(-.792,3.49,1.879),.025,"coal",.009,n=6)
    return m


def models():
    # Footprint for scattered fragments; roof position and size of the torn panel.
    for model,w,d,at,r in (
            (warden(),1.46,3.8,             (.31,2.375,1.74), .78),
            (mole(),1.48,2.24,              (.38,2.48,1.25), .68),
            (kite(),.37,.319,               (0,.227,.017), .079),
            (kestrel(),2.29,5.94,           (.04,4.094,-.74), 1.01),
            (hauler(),1.25,4.16,            (.29,2.89,-2.56), .66),
            (tank(),1.91,3.65,              (.48,1.785,2.48), .89),
            (ifv(),1.57,3.21,               (.39,2.523,2.13), .74),
            (afv(),1.24,2.44,               (.35,2.497,1.44), .49),
            (service_van(True),1.15,2.73,   (.22,2.898,.67), .73),
            (service_van(False),1.15,2.73,  (.08,2.836,1.34), .75)):
        debris(model,w,d)
        breach(model,at,r)
        yield model
