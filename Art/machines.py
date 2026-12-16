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
    "_Free": ("69776c", "48554d", "876e52", "ce8e32", "8f8469"),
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
    "fleck": 0, "rubber": "292927", "serial": "2a302d", "louver": "373d3a",
    "canvasroll": 4,
}
ATLAS = Atlas("VehicleWorks", COLORS)
ATLAS.rows = ATLAS.columns  # Square texture, including the unused rows.

# Vehicles and buildings keep a single material. Remap only the vehicles'
# worn surfaces to the spare rows, preserving the construction mesh UVs.
# Glazing.shader uses these same offsets for the underlying finishes.
FLEET = Atlas(ATLAS.name, COLORS)
FLEET.rows = ATLAS.rows
FLEET_TILES = dict(hull=53, armor=54, dust=55, team=56, canvas=57, panel=58,
                   glass=61, alloy=62, steel=63)
for key, index in FLEET_TILES.items():
    FLEET.tiles[key] = (index%8, index//8)


def field_wear(key, x, y, edge):
    """Height of the exposed surface, in texels. Use the same damage in every livery."""
    rng = np.random.default_rng(551 + list(COLORS).index(key))
    if key in ("canvas", "canvasroll"):
        # Fabric gathers at the two stitched hems. The roll wraps in U.
        u = (x-17.408)*(2*pi/221.184)
        hem = np.minimum(y,255-y)-17
        crease = np.sin(6*u+.9*np.sin(y*.055+3*u)) + .45*np.sin(13*u+y*.041)
        fold = np.clip(1-hem/52,0,1)
        height = .42*crease*(.6+fold) - .36*(hem==8) + .24*((hem==10)&(x%7<4))
        if key == "canvasroll":
            # A wrapped edge with a double-stitched overlap along the roll.
            lap = x-147+3*np.sin(.075*y)
            height += np.interp(lap,[-8,-4,-2,0,3,12],[0,.13,.54,-.7,-.35,0])
            height += .34*((abs(lap+8)<1) | (abs(lap+13)<1))*(y%7<4)
        return height
    if key in ("steel","alloy"):
        # Scoring across the grain and run-out at the edges of rolled stock.
        n = paint.noise(rng,256,256,8,159)
        return -.42*np.clip((n-.47)*3,0,1)+.24*np.exp(-.32*(edge-2)**2)
    if key == "glass":
        return .38*np.clip(7-edge,0,2)
    # A lip of loose paint catches the light where the primer has chipped.
    n = paint.noise(rng,256,256,41)+.62*paint.noise(rng,256,256,131)
    cut = n+.56*paint.noise(rng,256,256,12,8)-1.16+.62*np.exp(-np.maximum(edge,0)/8)
    height = .18*np.exp(-39*cut**2) - .42*np.clip(cut*4,0,1)
    if key == "panel":
        # A narrow pass of overlapping welds, clear of the corner screws.
        d = edge-8+.6*np.sin(x*.92)
        height += np.exp(-d*d*.42)*(.57+.14*np.cos(x*.92))*(abs(x-128)<90)
        r = np.hypot(np.minimum(x,256-x)-28,np.minimum(y,256-y)-28)
        height -= .42*np.clip(1-abs(r-5),0,1)
    return height


def relief(key, x, y, edge):
    """Shared by albedo and normals. The direction of light comes from the scene."""
    if key in ("rib","roof"):
        # Vertical flutes in the cladding, downhill flutes on the fly roofs.
        # Parts with an explicit top project X across the ridge and Z along it.
        u,v = (y,x) if key=="roof" else (x,y)
        corrugation = np.interp(u%22,[0,4,6,10,13,17,22],[-.38,-.33,.4,.39,.02,0,-.38])
        fixing = np.hypot(u%22-8,(v+8)%67-32)
        return corrugation + .64*np.clip(2.1-fixing,0,1)-.29*np.clip(1-abs(fixing-2.6),0,1)
    if key=="pad":
        # Expansion cuts divide a concrete slab. Leave the surface between
        # the pours smooth enough to keep painted bay lines clear.
        cut = np.minimum(abs((x-17)%111-55),abs((y-17)%55-27))
        return -.53*np.clip(1.25-cut,0,1)
    if key in ("steel", "alloy", "silver", "rim", "rust"):
        # Rolled steel with pits and narrow scuffs across the brushing.
        rng = np.random.default_rng(347)
        brush = paint.noise(rng,256,256,6,184)
        oxide = paint.noise(rng,256,256,22)+.46*paint.noise(rng,256,256,116)
        return .086*brush-.36*np.maximum(0,oxide-(.2 if key=="rust" else .78))
    if key in ("bag","canvas","tarp","flap","web","strap","rope","canvasroll"):
        warp = np.sin(x*1.45)*np.sin(y*1.45)
        seam = (edge==10)&((x+y)%8<5)
        return .078*warp+.04*np.sin((x-y)*.73)+.22*seam
    if key in ("grille","vent"):
        grille = np.hypot((x+5*(y//10%2))%10-5,y%10-5)
        return -.35*np.clip(4-grille,0,1)*(y%18>=7)
    if key in ("lamp","red","amber"):
        return .18*np.cos(.8*x)+.12*np.cos(y*.76)
    if key=="hub":
        r = np.hypot(x-128,y-128)
        return .65*np.clip(np.minimum(102-r,r-94)*.5,0,1)-.35*((r>75)&(r<94))
    if key=="tire":
        # Sipes and thin moulded rings continue around the shoulder in the cylindrical UV.
        shoulder = np.minimum(y,255-y)
        rib = (x-17.408)*40/221.184+.036*abs(y-128)
        return .11*np.cos(y*.43)-.34*np.clip(1-abs(rib%1-.5)*5,0,1)*(shoulder<72)
    if key=="rubber":
        return np.interp(y%13,[0,2,4,9,11,13],[-.46,-.46,.16,.24,.06,-.46])
    if key=="louver":
        vane = np.interp((y-28)%20,[0,4,6,15,17,20],[-.7,-.7,-.2,.56,.62,-.7])
        return vane*np.clip((edge-8)*.5,0,1)
    return 0.


def surface(key, livery, vehicle=False):
    """Swatch UVs cover pixels 17..239. Wear falls off into a matching mip gutter."""
    rival = livery==LIVERIES["_Rival"]
    tint = COLORS[key]
    base = paint.rgb(livery[tint] if isinstance(tint, int) else tint)
    rng = np.random.default_rng(271 + list(COLORS).index(key))
    y, x = np.mgrid[:256, :256]
    def noise(n, m=None):
        return paint.noise(rng, 256, 256, n, m)
    edge = np.minimum.reduce((x, y, 255-x, 255-y)) - 17
    grain = rng.normal(0, 4, x.shape)
    wear = 7*noise(5) + 4*noise(26) + grain + 45*relief(key,x,y,edge)
    wear += np.where((edge <= 3) & (noise(73) > .12), 25, 0)
    wear -= np.clip(19-edge, 0, 19)*.65
    if key in ("panel", "cargo", "pad", "flap", "grille", "serial", "louver"):
        wear += np.where(edge < 4, -48, np.where(edge < 6, 19, 0))
    if key in ("bag", "canvas", "tarp", "flap", "cream", "canvasroll"):
        folds = np.sin(x*.075 + 3*noise(3, 2) + y*.009)
        wear += 2*folds + 3*np.sin(x*2) + 3*np.sin(y*2) - 4*(folds < -.87)
        wear += 7*noise(8, 4) - .08*y + 4
    if key in ("bag", "tarp"):
        wear += 7*noise(15) + grain - 12
    if key in ("hull", "armor", "panel", "canvas", "cargo", "dust", "fleck"):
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
        u,v = (y,x) if key=="roof" else (x,y)
        wear += rng.uniform(-11,10,12)[u//22]
        runs = noise(49,4)
        wear -= np.clip((runs.T if key=="roof" else runs)-.37,0,1)*42
        wear += 10*np.cos(v*.027)+6*noise(6,5)
    if key=="pad":
        wheel = abs(abs(x-128)-44)+noise(3,8)*5
        wear -= np.clip((14-wheel)*.09,0,1)*np.maximum(0,11+noise(5,14)*16)
        wear += noise(9,5)*12
    if key=="canvas" and not vehicle:
        # Broad fabric fades and dark gathers beneath the stitched hems.
        wear += noise(4,3)*13+noise(39,7)*5-10*np.exp(-((edge-16)/6)**2)
    if key in ("vent", "grille"):
        wear += np.where(y % 18 < 6, 35, -14)
    if key == "hazard":
        wear += np.where((x+y*.48) % 63 < 31, 0, -130)
    if key == "rim":
        wear += 7*np.cos(np.hypot(x-128, y-128)*.92)
    tile = Image.new("RGB", (256, 256), tuple(base.astype(int)))
    draw = ImageDraw.Draw(tile)
    if key == "serial" and rival:
        # Stencilled depot number, with a break in the horizontal strokes.
        draw.rectangle((24,27,232,229),outline="#898b71",width=3)
        for start,lower in ((50,102),(140,140)):
            for a in (62,118,174):
                for b in (start,start+39):
                    draw.rectangle((b,a,b+29,a+16),"#e5e4d5")
            draw.rectangle((start+52,76,start+68,117),"#e5e4d5")
            draw.rectangle((lower,134,lower+16,174),"#e5e4d5")
        wear -= 54*(noise(106)+.49*noise(20)>.99)
    elif key == "serial":
        # Slot breaks in the paint read both on a gate and on narrow side plates.
        ink = "#e0d9b8"
        draw.rectangle((24,27,232,229),outline="#a19b80",width=3)
        for a in (47,84):
            draw.rectangle((a,67,a+10,189),ink)
        draw.rectangle((56,117,85,136),ink)
        draw.rectangle((104,117,120,136),ink)
        for a in (130,178):
            draw.rounded_rectangle((a,67,a+36,189),9,outline=ink,width=10)
            draw.rectangle((a+16,65,a+20,191),tuple(base.astype(int)))
        draw.rectangle((185,118,207,137),ink)
        wear -= 54*(noise(106)+.49*noise(20)>.99)
    if key in ("flag", "band"):
        if rival:
            for a in (56,122):
                draw.polygon([(a,181),(a+29,181),(a+80,75),(a+51,75)],"#ebe9d4")
        elif livery==LIVERIES["_Free"]:
            for y in (72,116,160):
                draw.rectangle((46,y,210,y+23),"#eee9d6")
        else:
            draw.line([(60,167),(128,98),(196,167)], "#d9d4bb", 25, joint="curve")
    if key == "aid":
        draw.rectangle((48,101,208,155), "#b23124")
        draw.rectangle((101,48,155,208), "#b23124")
    if key in ("panel", "crate", "cargo", "flap", "serial", "louver"):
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
    if rival and (key=="fleck" or vehicle and key in ("hull","armor","canvas")):
        # Broken blocks of spruce and light lichen. Let large patches carry
        # the pattern through the mip chain and reserve fine flecks for zoom.
        field = noise(5,4)+.4*noise(13,9)+.16*noise(32)
        patch = field[(y//7)*7,(x//6)*6]
        opacity = {"fleck":.96, "hull":.55, "armor":.42, "canvas":.35}[key]
        for match, pigment in ((patch<-.38,"293629"),((patch>.36)&(patch<=.76),"88896b"),(patch>.76,"aba985")):
            color += (paint.rgb(pigment)-base)*(opacity*match[:,:,None])
    elif key == "fleck":
        # Broad patches remain distinct when several plates share a handful of pixels.
        islands = noise(4,5)+.26*noise(12)+.09*noise(37)
        shade = np.clip((islands+.08)*11,0,1)
        olive = paint.rgb(livery[1])*.54 + paint.rgb("545b42")*.46
        color += (olive-base)*shade[:,:,None]
        color += (paint.rgb(livery[2])*.61-base)*np.clip((-islands-.45)*10,0,1)[:,:,None]
    if key in ("hull", "armor", "panel", "cargo", "cream", "dust", "team", "olive", "fleck"):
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
        if vehicle:
            # Salt at the seal and the arch swept clear by the cab wiper.
            arc = np.hypot(x-93,y-252)
            film = np.clip((arc-191)/8,0,1)+np.clip((77-arc)/18,0,1)
            color += (film*np.clip(.53+noise(39)*.58,0,1))[:,:,None]*[30,23,11]
            color += np.exp(-((x+.41*y-127)/3)**2)[:,:,None]*[12,18,20]
    if key in ("tire", "coal", "rim", "rubber"):
        color += np.maximum(0,noise(14)+.6*noise(65)-.22)[:,:,None]*np.array([23,16,10])
    if key in ("steel","alloy","rust","hull","armor","dust","panel","rib","roof"):
        # Flaked primer at exposed edges and narrow oxide tails below chips.
        exposed = np.clip(1-edge/12,0,1)
        worn = noise(21)+noise(79)*.44+exposed*.75
        chip = np.clip((worn-1.04)*6,0,1)
        stain = np.maximum.reduce([np.roll(chip,k,axis=0)*(1-k/25) for k in range(1,25)])
        color += (paint.rgb("844c2c")-color)*(.29*stain)[:,:,None]
        color += (paint.rgb("635e51")+grain[:,:,None]*3-color)*(.82*chip)[:,:,None]
    if vehicle or key in ("fleck","canvasroll"):
        height = field_wear(key,x,y,edge)
        if key in ("alloy","steel"):
            color += height[:,:,None]*41
            color += (10*noise(3,9)+5*noise(5,102))[:,:,None]
        elif key in ("canvas","canvasroll"):
            color += height[:,:,None]*(38 if key=="canvasroll" else 28)
            color += np.maximum(0,noise(7,3)+.45*noise(17,13))[:,:,None]*[23,20,15]
        elif key!="glass":
            # Chalky sun fade on exposed flats, long dirty runs dragged
            # through the lighter bloom, then the lifted edges of the chips.
            fade = noise(5,3)+.49*noise(11)+.24*noise(26)
            color += fade[:,:,None]*[19,18,16]
            runs = np.clip(noise(31,4)+.51*noise(93,7)-.38,0,1)
            color -= (runs*np.clip((y-39)/143,0,1))[:,:,None]*[22,23,24]
            primer = paint.rgb("726453")+grain[:,:,None]*2
            color += (primer-color)*np.clip(-height*2,0,1)[:,:,None]
            color += np.maximum(0,height)[:,:,None]*32
    return paint.image(color)


def finish_normal(key, vehicle=False):
    """Tangent-space relief shared by all liveries. Paint, shadows and glass
    reflections aren't height, so build this from physical features only."""
    rng = np.random.default_rng(2539 + list(COLORS).index(key))
    y,x = np.mgrid[:256,:256]
    edge = np.minimum.reduce((x,y,255-x,255-y))-17
    height = .05*paint.noise(rng,256,256,76)+relief(key,x,y,edge)
    if key in ("panel","cargo","flap","pad","grille","serial","louver"):
        height += np.clip((edge-2)*.42,0,1.2)
        if key in ("panel","cargo","flap","serial","louver"):
            radius = np.hypot(np.minimum(x,256-x)-28,np.minimum(y,256-y)-28)
            height += np.clip((5-radius)*.31,0,1)
    if key in ("vent","grille"):
        height += np.interp(y%18,[0,3,6,9,15,18], [0,.9,.9,0,0,0])
    if key in ("canvas","tarp","flap","bag","web","flag"):
        height += .46*np.sin(.075*x+paint.noise(rng,256,256,4)*3)
        height += .055*(np.sin(x*2)+np.sin(y*2))
        height += .36*((edge>6)&(edge<13))
    if key in ("earth","gravel","sod","crete","pad"):
        height+=.23*paint.noise(rng,256,256,95)+.12*paint.noise(rng,256,256,158)
    if key in ("plank","wood","log","crate"):
        height+=.22*paint.noise(rng,256,256,6,92)
    if key in ("hub","rim"):
        radius = np.hypot(x-128,y-128)
        height += .24*np.cos(radius*.64) * np.clip((radius-80)/16,0,1)
    if key in ("glass","visor","night"):
        height *= 0
    if vehicle or key in ("fleck","canvasroll"):
        height += field_wear(key,x,y,edge)
    dy,dx = np.gradient(height)
    normal = np.stack([-dx,dy,np.ones_like(dx)],axis=2)
    normal /= np.linalg.norm(normal,axis=2,keepdims=True)
    return paint.image(127.5+127.5*normal)


@lru_cache(maxsize=1)
def paint_fleet():
    normals = Image.new("RGB", (2048, 2048), (128,128,255))
    tiles = [(key,xy,False) for key,xy in ATLAS.tiles.items()]
    tiles.extend((key,FLEET.tiles[key],True) for key in FLEET_TILES)
    for key, (column, row), vehicle in tiles:
        normals.paste(finish_normal(key,vehicle), (column*256, row*256))
    normals.save(MODELS / f"{ATLAS.name}_Normal.png")
    for suffix, livery in LIVERIES.items():
        sheet = Image.new("RGB", (2048, 2048))
        for key, (column, row), vehicle in tiles:
            sheet.paste(surface(key,livery,vehicle), (column*256, row*256))
        sheet.save(MODELS / f"{ATLAS.name}{suffix}.png")


class FieldModel(Model):
    """Keep hand-chamfered profiles and tyre treads within budget, without auto-bevels."""
    def __init__(self, name, atlas=FLEET):
        super().__init__(name, atlas)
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
    part.tube([point(-.78,.12,.38),point(-.89,.61,.29),point(-.71,.74,-.12),
               point(-.36,.32,-.33)],radius*.042,"coal",5)
    part.bar(point(.27,.17,.74),point(.97,.6,.24),radius*.15,radius*.1,"steel")


def debris(m, width, depth):
    """Collapsed panels and loose fittings, shown only when the hull comes to rest."""
    part = m.joint("Debris", (0,0,0))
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
                layers.append([Vector((x+s*width*u,radius+radius*r*b,z+radius*r*a*s))
                               for a,b in circle(24)])
            p.sweep(layers, "tire", "hub", {(j,k):tile for j,tile in
                    enumerate(("tire","coal","tire","rim","tire","alloy","steel","armor")) for k in range(24)},
                    wrap=True)
            p.smooth.extend(range(1,1+5*24))
            # The hub and fasteners sit on the recessed dish, not in mid-air.
            p.pipe((x+s*width*.41,radius,z),(x+s*width*.49,radius,z),radius*.37,"rim",cap="armor",n=16)
            p.pipe((x+s*width*.45,radius,z),(x+s*width*.57,radius,z),radius*.18,"armor",cap="steel",n=10)
            for j in range(24):
                # Staggered chevrons straddle the tread, with the outer lug
                # dipping onto the shoulder. Rotate in the tyre's own frame.
                for side in SIDES:
                    turn = j*15+side*1.6
                    a = radians(turn)
                    p.block((x+width*.226*side,radius+radius*.95*cos(a),z+radius*.95*sin(a)),
                            (width*.47,radius*.09,radius*.145),"tire",
                            rot=rotation(turn) @ rotation(0,side*24,-side*3))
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
    def at(x,y,z):
        return Vector(p)+rot @ Vector((x,y,z))
    part.tube([at(0,.215,-.126), at(0,.273,-.096), at(0,.273,.034), at(0,.217,.071)],.021,tile,7)
    part.pipe(at(0,.2,.13), at(0,.265,.145), .037, "steel", cap="coal",n=8)
    for s in SIDES:
        for z in (-.11,.11):
            part.bar(at(s*.083,-.162,z),at(s*.083,.162,-z),.013,.019,tile)


def cage(part, x, y, z, w, h):
    """Wire guard over a lamp cluster."""
    for u in (-.5, 0, .5):
        part.tube([(x+u*w, y-h*.5, z), (x+u*w, y-h*.5, z-.09), (x+u*w, y+h*.5, z-.09), (x+u*w, y+h*.5, z)],
                  .011, "coal", 5)


def lights(m, x, y, z):
    for s in SIDES:
        m.block((x*s,y,z),(.49,.22,.14),"coal",.03)
        for i, tile in enumerate(("lamp","lamp","amber")):
            u = s*(x-.145+i*.145)
            r = .064 if i<2 else .044
            m.pipe((u,y,z-.056),(u,y,z-.092),r,"steel",cap=tile,n=10)
            m.detail.lathe((u,y,z-.088),(u,y,z-.112),
                           [(0,r*.87),(.55,r*.8),(1,r*.57)],tile,10)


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


def fender(m, half, front, back, axle, y, ceiling, gap, tile):
    """Body cut around the tyre, including travel above the resting contact.
    A single UV projection across all sections keeps the paint continuous."""
    arch = [(front,y)]+[(axle-gap*cos(a*pi/14), y+gap*sin(a*pi/14)) for a in range(15)]+[(back,y)]
    for z,h in arch:
        k=len(m.verts)
        m.verts.extend([(-half,h,z),(half,h,z),(half,ceiling,z),(-half,ceiling,z)])
        if z==front:
            m.face((k+3,k+2,k+1,k),tile)
            continue
        for j in range(4):
            a,b=k+j,k+(j+1)%4
            ids=(a-4,b-4,b,a)
            uv = [((w-front)/(back-front), (ceiling-v)/(ceiling-y) if j%2 else .5+.5*u/half)
                  for u,v,w in (m.verts[i] for i in ids)]
            m.face(ids,"trim" if j==0 else tile,uv)
    m.face((k,k+1,k+2,k+3),tile)
    for side in SIDES:
        m.detail.tube([(side*(half+.015),h,z) for z,h in arch[1:-1]],.034,"trim",7)


def hauler(name="Hauler"):
    m = FieldModel(name)
    wheels(m,(-2.736,1.556,3.019),1.035,.57,.437)
    m.block((0,.786,.038),(1.388,.382,7.927),"coal",.096)
    fender(m,1.202,-4.04,-1.477,-2.736,.608,1.414,.741,"dust")
    m.hull([(1.411,2.4,2.573,.13,0,-2.756),(1.981,2.452,2.621,.14,0,-2.762),
            (2.784,2.342,2.275,.16,0,-2.652)],"hull","armor",
           {(1,i):"glass" if i in (0,2,6) else "armor" for i in range(8)})
    m.block((0,2.813,-2.658),(2.424,.139,2.347),"armor",.145,top="panel")
    m.block((0,2.903,-2.979),(2.246,.058,.599),"team",.025)
    m.pipe((-.436,2.871,-2.134),(-.436,2.97,-2.134),.392,"armor",cap="hull",n=14)
    m.block((0,1.567,-4.063),(1.437,.685,.153),"trim",.063,front="vent")
    m.block((0,.947,-4.111),(2.493,.31,.278),"alloy",.098)
    m.bar((0,1.966,-4.081),(0,2.813,-3.806),.075,.071,"trim")
    lights(m,.956,1.334,-4.081)
    # The rigid beds stop before the tailboard pivot so the panel can fold
    # down past horizontal. The pallet lift still spans the original deck.
    setback=0 if name=="Hauler" else .117
    m.block((0,1.249,1.495-setback/2),(2.486,.23,5.429-setback),"dust",.04,top="plank")
    gate = m.joint("Gate",(0,1.365,4.171))
    gate.block((0,1.675,4.171),(2.453,.602,.103),"panel",.04)
    gate.block((0,1.739,4.23),(1.15,.159,.025),"hazard")
    for s in SIDES:
        gate.block((s*.87,1.86,4.246),(.24,.055,.064),"alloy")
        if setback:
            m.block((s*.915,1.327,4.087),(.352,.072,.066),"trim")
            gate.pipe((s*.76,1.365,4.171),(s*1.07,1.365,4.171),.05,"steel",n=10)
        else:
            gate.pipe((s*.76,1.36,4.223),(s*1.07,1.36,4.223),.047,"steel",n=8)
    m.block((0,1.003,4.089),(2.414,.19,.207),"trim",.028)
    for s in SIDES:
        for z in (-3.702,-2.016,-1.688):
            m.block((s*1.197,2.387,z),(.082,.852,.086),"armor")
        m.block((1.224*s,1.67,-2.761),(.061,.55,1.772),"panel")
        m.block((1.263*s,1.741,-2.806),(.03,.274,1.623),"team")
        m.block((s*1.294,1.89,-2.176),(.042,.068,.261),"trim")
        m.bar((s*1.151,2.647,-3.627),(s*1.416,2.552,-3.771),.036,.036,"alloy")
        m.block((s*1.416,2.314,-3.771),(.134,.494,.12),"trim",.03)
        for y in (.524,.799):
            m.block((s*1.105,y,-1.739),(.446,.074,.433),"steel",top="vent")
        m.block((s*.972,.815,-.079),(.574,.596,1.811),"armor",.083,front="dust")
        for z in (-.687,.511):
            m.block((s*.973,.814,z),(.589,.643,.097),"alloy")
        m.block((s*1.036,.836,3.751),(.449,.758,.072),"tire")
        m.block((s*.951,1.011,4.207),(.394,.127,.053),"red")
        m.bar((s*.125,2.012,-4.084),(s*.637,2.272,-4.004),.031,.038,"coal")
    m.pipe((.981,1.119,-1.365),(.981,3.071,-1.365),.087,"coal",cap="night")
    m.pipe((.981,1.463,-1.365),(.981,2.652,-1.365),.129,"alloy")
    {"Hauler":canvas_bed,"Bowser":bowser_bed,"Highland":highland_bed}[name](m)
    cab_detail(m)
    return m


def canvas_bed(m):
    for s in SIDES:
        m.block((s*1.207,1.673,1.474),(.117,.619,5.355),"armor",.021)
        m.block((s*1.26,1.953,1.474),(.06,.093,5.356),"hull")
        for j in range(5):
            z = -1.192+j*1.327
            m.block((s*1.263,1.661,z),(.073,.741,.089),"dust")
            if j<4:
                m.block((s*1.272,1.644,z+.664),(.019,.44,1.198),"panel")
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
    ties=m.joint("Canopy_Detail",canopy.pivot)
    for s in SIDES:
        for z in (-.504,.827,2.145,3.468):
            canopy.block((s*1.234,2.08,z),(.035,.21,.055),"web")
            canopy.block((s*1.252,2.028,z),(.035,.059,.074),"steel")
            ties.tube([(s*1.264,2.044,z),(s*1.299,1.939,z+.13),(s*1.305,1.72,z+.11),
                       (s*1.296,1.695,z),(s*1.295,1.711,z-.115),(s*1.282,2.03,z)],.012,"rope",5)
            ties.block((s*1.29,1.713,z),(.038,.052,.102),"alloy")
    bow=m.joint("Bow_Detail",(0,2.904,4.123))
    bow.pipe((-1.153,2.904,4.123),(1.153,2.904,4.123),.109,"tarp",n=14)
    for x in (-1.025,-.51,.51,1.025):
        bow.pipe((x-.035,2.904,4.123),(x+.035,2.904,4.123),.117,"web",n=14)
        bow.block((x,2.952,4.22),(.074,.056,.042),"alloy")
    load = m.joint("Freight",(0,1.364,1.494))
    for x in (-.56,.56):
        for z in (-.467,.814,2.095,3.376):
            load.block((x,1.45,z),(1.091,.161,1.196),"plank")
            load.block((x,2.006,z),(1.052,.964,1.145),"crate",.034,top="cargo")
            for offset in (-.337,.337):
                load.block((x+offset,2.015,z),(.065,.995,1.167),"web")


def cab_detail(m):
    d = m.detail
    # Grille slats, bumper bolts, wipers, mirrors, steps, fuel tank straps,
    # spare wheel and the tilt's tie-down rope.
    for i in range(7):
        d.rounded((0,1.3+i*.08,-4.15),(1.3,.03,.03),"coal",.008)
    studs(d,(-1.1,.95,-4.25),(1.1,.95,-4.25),8,.025,"steel",(0,0,-1))
    for s in SIDES:
        d.bar((s*.271,2.1,-4.061),(s*.967,2.434,-3.95),.025,.037,"trim")
        d.pipe((s*.125,2.012,-4.094),(s*.125,2.012,-4.028),.044,"alloy",n=8)
        d.rounded((s*1.42,2.32,-3.68),(.05,.46,.26),"glass",.02)
        d.tube([(s*1.218,1.448,-1.61),(s*1.288,1.468,-1.61),
                (s*1.288,2.026,-1.61),(s*1.18,2.062,-1.61)],.025,"steel",6)
        for z in (-1.899,-1.585):
            d.bar((s*1.169,.493,z),(s*1.169,.928,z),.063,.051,"alloy")
        for z in (-.5,.4):
            d.rounded((s*1.259,.815,z),(.04,.625,.06),"coal",.008)
        d.rounded((s*.95,1.0,4.247),(.26,.13,.05),"red",.015)
        d.block((s*1.04,.416,3.751),(.457,.135,.079),"coal")
        d.tube([(s*1.16,1.346,-1.188),(s*1.16,2.34,-1.25),(s*1.11,2.34,-1.584)],.024,"web")
        d.rounded((s*1.023,2.911,-3.595),(.137,.082,.205),"amber",.025)
        d.bar((s*.72,1.079,-4.138),(s*.72,1.949,-4.138),.055,.054,"alloy")
        d.tube([(s*.946,.87,-4.205),(s*.946,.75,-4.29),(s*.775,.75,-4.29),
                (s*.775,.87,-4.205)],.034,"steel",7)
        for z in (-3.595,-1.929):
            for y in (1.51,1.89):
                d.pipe((s*1.254,y-.056,z),(s*1.254,y+.056,z),.024,"alloy",n=7)
    d.lathe((0,1.75,-1.46),(0,1.75,-1.214),[(0,.46),(.1,.5),(.9,.5),(1,.46)],"tire",20,smooth=False)
    d.lathe((0,1.75,-1.47),(0,1.75,-1.209),[(0,.25),(1,.25)],"rim",12,smooth=False)
    for x in (-.271,0,.271):
        d.rounded((x,2.905,-3.568),(.192,.068,.143),"trim",.017)
        d.rounded((x,2.952,-3.568),(.152,.067,.119),"amber",.019)
    d.tube([(-.28,2.966,-2.24),(-.28,3.027,-2.211),(-.28,3.027,-2.027),
            (-.28,2.966,-2.0)],.021,"alloy",7)


def deck_cover(m, half, y, start, end):
    """A narrow retracting sheet. Stock, side runners and the roller stay rigid."""
    sheet=m.joint("Canopy",(0,y,start))
    roll=m.joint("Bow_Detail",(0,y,end))
    mid=(start+end)*.5
    sheet.rounded((0,y,mid),(2*half,.039,end-start),"canvasroll",.014)
    roll.pipe((-half,y,end),(half,y,end),.066,"tarp",n=12)
    for s in SIDES:
        x=s*half
        m.block((x+s*.028,y-.037,mid),(.049,.088,end-start+.17),"steel")
        sheet.block((x-s*.045,y+.021,mid),(.046,.011,end-start),"web")
        roll.pipe((x-s*.04,y,end),(x+s*.001,y,end),.071,"alloy",cap="steel",n=10)


def bowser_bed(m):
    # A shallow oval on four transverse saddles. The long shell uses a single
    # UV wrap so the weathering runs through the rolled shoulders.
    d=m.detail
    # Raised amber markers and a hazard band distinguish the cab at low zoom.
    for s in SIDES:
        x=s*.93
        m.pipe((x,2.869,-2.044),(x,2.958,-2.044),.114,"trim",cap="steel",n=10)
        m.lathe((x,2.943,-2.044),(x,3.106,-2.044),
                [(0,.093),(.71,.091),(.95,.077),(1,.059)],"amber",12)
        d.block((s*.989,.946,-4.253),(.411,.116,.022),"hazard")
    load=m.joint("Freight",(0,1.364,1.494))
    def shell(profile, tile):
        first=len(m.faces)
        m.sweep([[Vector((x*1.08*r,2.28-y*.79*r,z)) for x,y in circle(24)]
                 for z,r in profile],tile,wrap=True)
        m.smooth.extend(range(first+1,len(m.faces)-1))
    shell([(-1.117,.55),(-1.073,.8),(-.996,.94),(-.87,1),
           (3.31,1),(3.446,.94),(3.53,.8),(3.573,.55)],"hull")
    for z in (-.72,.54,1.93,3.18):
        m.block((0,1.449,z),(2.16,.182,.19),"alloy",.042)
        shell([(z-.07,1.003),(z-.056,1.022),(z+.056,1.022),(z+.07,1.003)],"steel")
        for s in SIDES:
            m.bar((s*.97,1.48,z),(s*.8,1.797,z),.15,.158,"armor")
            d.block((s*1.098,2.129,z),(.068,.168,.151),"trim",.014)
            studs(d,(s*1.132,2.058,z),(s*1.132,2.2,z),2,.025,"steel",(s,0,0))
    for z in (-.126,2.56):
        shell([(z-.124,1.006),(z+.124,1.006)],"team")
    # Hatches remain on the tank when the weather sheet rolls forward.
    for z in (-.126,1.219,2.56):
        m.pipe((0,3.028,z),(0,3.119,z),.284,"trim",cap="steel",n=14)
        m.pipe((0,3.117,z),(0,3.157,z),.246,"armor",cap="panel",n=14)
        d.block((0,3.173,z),(.269,.04,.067),"alloy")
    deck_cover(m,.354,3.278,-.793,3.27)
    for s in SIDES:
        # Shallow service lockers below the hose rails, outside the saddles.
        for z in (-.094,1.235,2.56):
            m.rounded((s*1.058,1.524,z),(.356,.33,1.172),"armor",.03,
                      side={(1,2 if s>0 else 6):"panel"})
            d.block((s*1.247,1.556,z),(.033,.083,.177),"steel",.013)
        m.pipe((s*1.136,1.805,-.928),(s*1.136,1.805,3.593),.08,"rubber",cap="trim",n=10)
        for z in (-.84,.579,1.888,3.441):
            m.pipe((s*1.136,1.805,z-.05),(s*1.136,1.805,z+.05),.097,"alloy",n=10)
            d.block((s*1.136,1.69,z),(.11,.18,.095),"steel")
        m.block((s*.522,3.073,1.248),(.35,.057,4.202),"steel",top="grille")
        for z in (-.659,1.219,3.092):
            m.block((s*.397,3.112,z),(.059,.312,.07),"alloy")
            m.bar((s*.616,2.892,z),(s*.616,3.062,z),.069,.077,"armor")
            d.bar((s*.675,3.094,z),(s*.675,3.332,z),.033,.033,"alloy")
        d.pipe((s*.675,3.332,-.659),(s*.675,3.332,3.092),.021,"steel",n=6)
        # A sight strip stays recessed when the coloured level disappears.
        m.rounded((s*1.076,2.29,1.217),(.101,.859,.16),"trim",.023)
        load.block((s*1.129,2.27,1.217),(.016,.717,.084),"amber")
        for j in range(5):
            d.block((s*1.14,2+j*.14,1.185),(.013,.019,.07),"cream")
    # A scrolled hose on one side of the rear service deck, access steps on
    # the other. Both sit forward of the folding tailboard's hinge plane.
    m.pipe((-.384,2.341,3.55),(-.384,2.341,3.766),.411,"armor",cap="alloy",n=20)
    m.pipe((-.384,2.341,3.755),(-.384,2.341,3.934),.136,"steel",cap="hub",n=12)
    coil=[]
    for i in range(70):
        a=i*pi/9
        r=.391-.0033*i
        coil.append((-.384+r*cos(a),2.341+r*sin(a),3.805))
    d.tube([(-.056,1.693,3.717),(.005,1.815,3.796)]+coil,.029,"rubber",6)
    m.rounded((-.386,1.656,3.737),(1.03,.521,.594),"panel",.034)
    for x in (-.658,-.381,-.104):
        m.pipe((x,1.65,4.01),(x,1.65,4.103),.087,"steel",cap="night",n=10)
    for x in (.39,.799):
        m.tube([(x,1.365,3.722),(x,3.04,3.722),(x,3.153,3.592),(x,3.094,3.284)],.03,"alloy",7)
    for i in range(5):
        d.block((.594,1.62+.305*i,3.734),(.432,.047,.061),"steel")


def highland_bed(m):
    d=m.detail
    # Carry the locker trim over the cab. Luggage rides inside the roof rails.
    m.rounded((0,2.817,-3.861),(2.21,.097,.371),"olive",.032,cut=.139)
    m.rounded((.439,3.032,-2.099),(.784,.311,.62),"tarp",.054,top="canvasroll")
    for x in (.182,.706):
        m.rounded((x,3.036,-2.099),(.077,.334,.632),"web",.017)
        d.block((x,3.203,-2.104),(.078,.014,.122),"steel")
    for s in SIDES:
        m.tube([(s*1.055,2.866,-1.771),(s*1.055,3.064,-1.831),
                (s*1.055,3.064,-2.422),(s*1.055,2.866,-2.518)],.026,"alloy",7)
        d.tube([(s*.677,.978,-4.198),(s*.717,1.099,-4.34),
                (s*.717,1.87,-4.34),(s*.677,1.934,-4.033)],.036,"alloy",7)
    for y in (1.192,1.582,1.845):
        d.pipe((-.729,y,-4.344),(.729,y,-4.344),.034,"steel",n=7)
    load=m.joint("Freight",(0,1.364,1.494))
    # Set back the lower bulkhead to leave a real opening behind the gate.
    m.rounded((0,2.154,1.189),(2.322,1.579,4.696),"fleck",.069)
    m.rounded((0,2.469,3.813),(2.322,.955,.631),"armor",.047)
    m.block((0,2.452,4.133),(1.995,.676,.043),"louver")
    m.block((0,2.977,1.488),(2.42,.104,5.35),"armor",.108,top="pad")
    for x in (-.681,0,.681):
        load.rounded((x,1.655,3.828),(.641,.579,.534),"crate",.023)
        load.block((x,1.653,3.835),(.092,.586,.556),"web")
    for s in SIDES:
        m.block((s*1.107,1.681,3.789),(.115,.67,.568),"trim")
        m.block((s*1.158,2.748,1.48),(.137,.192,5.196),"team")
        m.block((s*1.167,1.439,1.479),(.133,.137,5.207),"alloy")
        # Stiffened locker shutters with a recessed catch below each one.
        for i,z in enumerate((-.485,.823,2.131,3.439)):
            side=2 if s>0 else 6
            m.rounded((s*1.171,2.073,z),(.112,1.11,1.228),"alloy",.025)
            m.rounded((s*1.227,2.12,z),(.061,.916,1.135),"hull",.022,
                      side={(1,side):"louver" if i in (0,3) else "panel"})
            for j in range(1,5):
                d.block((s*1.268,1.668+.18*j,z),(.027,.029,1.108),"armor")
            d.block((s*1.242,1.591,z),(.061,.054,.222),"steel",.017)
            for t in SIDES:
                m.block((s*1.243,2.087,z+t*.603),(.095,1.143,.051),"dust")
        m.rounded((s*1.18,2.88,3.976),(.113,.106,.193),"amber",.026)
        # The upper rack keeps strapped hard cases even with an empty truck.
        for i,z in enumerate((-.385,1.135,2.655)):
            m.rounded((s*.866,3.161,z),(.512,.275,1.341),
                      "tarp" if i==1 else "olive",.05,top="cargo")
            for t in SIDES:
                m.block((s*.866,3.173,z+t*.39),(.53,.296,.07),"web",.014)
                d.block((s*1.137,3.169,z+t*.39),(.028,.077,.096),"steel")
        m.block((s*1.152,3.081,1.482),(.052,.123,5.062),"alloy")
        m.block((s*.548,3.189,1.427),(.062,.329,4.99),"steel")
    # The sheet rolls over the centre channel only. The soft packs beneath
    # belong to the payload, along with the crates inside the lower hatch.
    for z in (-.322,.826,1.974,3.122):
        load.rounded((0,3.159,z),(.947,.263,1.075),"bag",.067,top="canvasroll")
    deck_cover(m,.508,3.381,-1.037,3.85)
    for x in (.516,.942):
        m.tube([(x,2.024,4.128),(x,2.094,4.243),(x,3.139,4.243),
                (x,3.194,4.178),(x,3.194,3.864),(x,3.022,3.821)],.027,"steel",7)
    for i in range(4):
        d.bar((.516,2.147+.254*i,4.241),(.942,2.147+.254*i,4.241),.049,.053,"alloy")
    m.block((-.648,2.479,4.169),(.503,.293,.032),"serial")


def running_gear(m, pivots, edge, segments, pitch, height):
    """The static tyre silhouette survives at any zoom. Only the close-up hubs
    and the two runs of shoes need movable meshes, not one object per pad."""
    for i,(y,z,r) in enumerate(pivots):
        hub = m.joint(f"Roll{i}_Detail",(0,y,z))
        for s in SIDES:
            x = edge*s
            hub.pipe((x-s*.012,y,z),(x+s*.026,y,z),r,"alloy",cap="hub",n=14)
            for a,b in circle(6):
                v,w = y+r*a*.67,z+r*b*.67
                hub.pipe((x+s*.023,v,w),(x+s*.052,v,w),.028,"steel",n=5)
            hub.block((x+s*.034,y+.32*r,z),(.026,.4*r,.046),"cream")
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
    # The turntable clears the upper shoes on both track runs.
    frame.pipe((0,.921,0),(0,1.223,0),.708,"alloy",n=18)
    frame.pipe((0,1.204,0),(0,1.339,0),1.067,"trim",cap="alloy",n=22)
    frame.detail.pipe((0,1.243,0),(0,1.287,0),1.089,"steel",n=32)
    m = frame.joint("Cab",(0,1.313,0))
    m.block((0,1.487,.27),(2.91,.337,3.97),"armor",.206,top="panel")
    m.hull([(1.591,2.896,2.096,.291,0,1.285),(2.278,2.906,2.114,.374,0,1.285),
            (2.462,2.755,1.986,.329,0,1.238)],"hull","armor")
    m.block((0,2.04,2.346),(2.103,.271,.044),"team")
    for s in SIDES:
        m.block((s*1.46,1.964,1.218),(.051,.579,1.301),"panel")
        m.block((s*1.496,2.092,1.16),(.027,.232,1.22),"team")
        m.block((s*.686,2.473,1.212),(1.213,.067,1.543),"panel",.082,top="vent" if s>0 else "hull")
        m.block((s*1.043,1.782,2.344),(.205,.143,.095),"red")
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
    m.bar((-1.315,2.076,-1.722),(-.558,2.762,-1.654),.033,.036,"coal")
    m.block((-.76,3.24,-1.553),(1.27,.062,.065),"armor")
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
        d.rounded((s*1.043,1.782,2.34),(.259,.183,.067),"trim",.023)
    # Cab access, mirror, wiper shoe and rubber blade, all seated on the shell.
    for y in (1.35,1.7):
        d.rounded((-1.515,y,-.2),(.26,.04,.4),"alloy",.01,top="vent")
    d.tube([(-1.342,2.0,-1.65),(-1.47,2.0,-1.75),(-1.5,3.2,-1.7),
            (-1.5,3.2,-.4),(-1.333,3.2,-.4)],.022,"hazard")
    d.tube([(-1.376,3.32,-1.459),(-1.679,3.268,-1.561),(-1.67,2.95,-1.656)],.022,"trim")
    d.rounded((-1.67,2.976,-1.66),(.173,.309,.076),"coal",.032,rotation(0,-23))
    d.rounded((-1.687,2.976,-1.626),(.148,.277,.02),"visor",.009,rotation(0,-23))
    d.pipe((-1.315,2.076,-1.682),(-1.315,2.076,-1.746),.044,"trim")
    d.bar((-.767,2.391,-1.693),(-.341,3.145,-1.587),.029,.039,"trim")
    for z in (-1.368,-1.115,-.862,-.609,-.356,-.103):
        d.rounded((1.15,2.281,z),(.484,.046,.073),"armor",.014,rotation(-16))
    d.lathe((1.099,2.414,.499),(1.099,2.95,.499),
            ((0,.143),(.08,.165),(.83,.165),(.89,.126),(1,.124)),"alloy",n=12)
    d.tube([(1.099,2.94,.499),(1.099,3.02,.499),(1.099,3.083,.553),
            (1.099,3.105,.699)],.091,"coal",10)

    # The heel, knuckle and wrist are independent pivots. The arm and
    # dipper carry the pin centres used by the two-link solver in FleetView.
    def point(y,z):
        return Vector((.381,y,z))

    def across(x):
        return Vector((x,0,0))

    pivot = point(1.94,-1.147)
    tip = point(3.85,-5.05)
    wrist = point(1.215,-6.653)
    arm = frame.joint("Boom",pivot)
    stick = frame.joint("Stick",tip)
    bucket = frame.joint("Bucket",wrist)
    upper = frame.joint("Boom_Detail",pivot)
    lower = frame.joint("Stick_Detail",tip)
    # Folded box section, deep under the bend and narrow at the wrist.
    # Cross sections run down -Z. Draw the two bands directly on the skin.
    stations = ((pivot.y,pivot.z,.45,.4),(2.465,-1.56,.78,.472),(3.718,-2.55,.91,.478),
                (4.005,-2.929,.805,.472),(4.025,-3.28,.704,.46),
                (3.978,-3.755,.632,.446),(3.925,-4.2,.542,.418),(tip.y,tip.z,.36,.336))
    arm.hull([(-z,w,h,.04,0,y) for y,z,h,w in stations],"hull",rot=rotation(-90),origin=point(0,0),
             side={(j,k):tile for j,tile in ((4,"hazard"),(5,"team")) for k in (2,6)})
    down = wrist-tip
    stick.hull([(0,.294,.40,.038,0,0),(.56,.364,.514,.046,0,0),
                (1.95,.321,.431,.045,0,0),(down.length,.246,.27,.032,0,0)],"hull",
               rot=Vector((0,1,0)).rotation_difference(down),origin=tip)

    def pin(part,p,width,r):
        part.pipe(p-across(width),p+across(width),r,"armor",cap="alloy",n=12)
        end = across(width+.024)
        part.pipe(p-end,p+end,r*.61,"alloy",cap="steel",n=10)

    pin(m,pivot,.307,.235)
    pin(arm,tip,.294,.218)
    pin(stick,wrist,.356,.134)
    for s in SIDES:
        # Cheeks straddle the central web. Hose clips land on the folds.
        m.bar(pivot+across(s*.263),point(1.614,-1.072)+across(s*.263),.09,.415,"armor",.022)
        side = across(s*.214)
        stick.bar(tip+side,tip+down*.246+side*.68,.094,.314,"armor",.019)
        for part,p,width,r in ((d,pivot,.331,.145),(upper,tip,.318,.132)):
            for u,v in circle(6):
                a = p+across(s*(width-.004))+Vector((0,u*r*.731,v*r*.731))
                part.pipe(a,a+across(s*.02),.018,"trim",n=6)
        offset = across(s*.162)
        upper.tube([point(y,z)+offset for y,z in ((2.092,-1.158),(2.301,-1.074),(3.025,-1.593),(4.242,-2.54),
                    (4.475,-2.932),(4.45,-3.244),(4.284,-4.217),(4.133,-4.82),(4.01,-4.946))],.028,"trim")
        for index in (2,4,6):
            y,z,h,w = stations[index]
            upper.rounded(point(y+h*.5+.037,z)+offset,(.101,.084,.075),"steel",.014)
        for x in (.093,.130):
            lower.tube([tip+down*t+across(s*x)+Vector((0,y,z))
                        for t,y,z in ((.094,.107,-.19),(.26,.163,-.232),(.76,.126,-.195),
                                      (.87,.094,-.156),(.888,.064,-.089))],.016,"trim",5)

    # Moving barrels and polished rods overlap through the whole stroke.
    # Pin both ends independently, with the paired lift rams on one axis.
    def hydraulic(name,start,end,length,rod_length,offsets=(0,)):
        barrel = frame.joint(name+"Ram_Detail",start)
        rod = frame.joint(name+"Rod_Detail",end)
        axis = (end-start).normalized()
        for x in offsets:
            a,b = start+across(x),end+across(x)
            head = a+axis*length
            barrel.lathe(a,head,((.035,.066),(.08,.095),(.956,.095),(.986,.106)),"armor",n=10)
            barrel.pipe(head-axis*.075,head,.112,"trim",cap="steel")
            for t in (.139,.847):
                barrel.pipe(a+axis*length*t,a+axis*(length*t+.044),.102,"steel")
            rod.pipe(b-axis*rod_length,b,.057,"silver")
            rod.pipe(b-axis*.18,b-axis*.068,.074,"alloy")
            for part,p in ((barrel,a),(rod,b)):
                part.pipe(p-across(.074),p+across(.074),.123,"alloy",n=10)
                part.pipe(p-across(.096),p+across(.096),.063,"steel",n=8)

    lift = point(1.767,-1.672)
    shoulder = point(3.762,-3.347)
    saddle = point(4.642,-2.9)
    horn = point(4.51,-5.13)
    clevis = point(3.635,-6.057)
    ear = point(1.261,-7.211)
    hydraulic("Lift",lift,shoulder,1.635,1.47,(-.354,.354))
    hydraulic("Reach",saddle,horn,1.55,1.665)
    hydraulic("Curl",clevis,ear,1.71,1.505)
    upper.pipe(shoulder-across(.409),shoulder+across(.409),.087,"steel")
    for s in SIDES:
        a = lift+across(s*.354)
        d.bar(a,a+Vector((0,-.181,.092)),.162,.19,"armor",.027)
        # Fixed ears on each link support the free ends of the cylinders.
        v = across(s*.124)
        upper.bar(saddle+v,point(4.28,-2.92)+v,.085,.31,"armor",.015)
        lower.bar(tip+v,horn+v,.085,.238,"hull",.016)
        lower.bar(clevis+v,tip+down*.16+v,.085,.249,"armor",.016)
        lower.bar(clevis+v,tip+down*.33+v,.072,.119,"hull",.014)
        bucket.bar(ear+v,wrist+across(s*.228),.117,.163,"alloy",.024)
        bucket.bar(ear+v,point(.785,-7.014)+v,.091,.151,"steel",.018)
        bucket.bar(wrist+across(s*.228),point(.991,-6.938)+across(s*.228),.101,.191,"alloy",.016)

    # Rolled back, replaceable cutting lip and five tapered teeth pointing
    # in the direction of the scoop. The effects attach at their leading edge.
    profile = ((1.24,-6.883),(.967,-6.98),(.713,-7.014),(.488,-6.939),
               (.332,-6.758),(.3,-6.517),(.3,-5.988))
    for a,b in zip(profile,profile[1:]):
        bucket.bar(point(*a),point(*b),1.214,.122,"alloy")
    for s in SIDES:
        outline = (*profile, (.675,-6.231),(1.215,-6.653))
        bucket.sweep([[(x,y,z) for y,z in outline] for x in (.381+s*.598-.049,.381+s*.598+.049)],
                     "dust","alloy")
        bucket.rounded((.381+s*.622,.42,-6.117),(.067,.25,.31),"steel",.02,rotation(-12))
        offset = across(s*.45)
        for a,b in zip(profile[1:4],profile[2:5]):
            bucket.bar(point(*a)+offset,point(*b)+offset,.095,.171,"steel",.014)
    bucket.rounded((.381,.303,-6.013),(1.31,.158,.149),"steel",.024)
    for i in range(5):
        x = .381+(i-2)*.273
        bucket.hull([(-.05,.147,.126,.022,0,0),(.084,.136,.116,.02,0,0),(.239,.063,.043,.012,0,0)],
                    "steel","silver",rot=rotation(105),origin=(x,.315,-6.023))
    return frame


def treatment_bay(m):
    # The rear doors reveal a recessed, furnished compartment. Keep the
    # loading sill above the axle and the open doors outside the rails.
    d = m.detail
    m.block((0,1.958,.316),(2.27,1.62,1.492),"cream",.045)
    for s in SIDES:
        m.block((s*1.05,1.96,1.874),(.17,1.63,1.632),"cream",.028)
        m.block((s*1.128,2.104,1.11),(.039,.402,1.316),"team")
        for y in (1.677,2.531):
            m.block((s*1.128,y,1.11),(.039,.452,.402),"team")
        for z in (-.331,2.573):
            d.block((s*1.141,2.73,z),(.052,.086,.19),"amber" if z<0 else "red")
        d.block((s*.945,2.765,1.111),(.425,.11,3.163),"alloy",.029)
        for z in (.17,2.031):
            d.block((s*.873,2.889,z),(.131,.078,.571),"steel",.032,top="vent")
        d.tube([(s*1.056,1.3,2.67),(s*1.056,1.336,2.761),
                (s*1.056,2.296,2.761),(s*1.056,2.348,2.67)],.022,"steel",7)
        d.block((s*.76,2.741,2.689),(.39,.099,.078),"trim")
        d.block((s*.76,2.71,2.723),(.34,.065,.047),"lamp")
    m.block((0,2.815,1.13),(2.29,.147,3.151),"cream",.052)
    m.block((0,2.894,1.12),(1.32,.023,.42),"team")
    for s in SIDES:
        m.block((0,2.894,1.12+s*.434),(.42,.023,.45),"team")
    m.block((0,1.177,1.866),(1.96,.094,1.68),"trim",top="pad")
    m.block((0,1.95,1.088),(1.93,1.55,.062),"trim")
    # Cabinets, tie-down rails and a padded stretcher on its carriage.
    d.block((-.711,1.921,1.823),(.489,1.42,1.342),"alloy",.026)
    for i in range(4):
        y=1.403+i*.337
        d.rounded((-.719,y,2.512),(.438,.302,.061),"cream",.012)
        d.block((-.719,y+.053,2.551),(.244,.041,.039),"trim")
    for s in SIDES:
        x=.237+s*.378
        d.pipe((x,1.502,1.122),(x,1.502,2.687),.037,"silver",n=8)
        for z in (1.406,2.39):
            d.bar((x,1.247,z),(x,1.514,3.796-z),.053,.047,"steel")
            d.pipe((x-.035,1.288,z),(x+.035,1.288,z),.071,"tire",cap="steel",n=9)
    d.rounded((.237,1.565,1.883),(.768,.151,1.51),"tarp",.061)
    d.rounded((.237,1.697,1.392),(.598,.14,.438),"cream",.055)
    for z in (1.697,2.353):
        d.rounded((.237,1.587,z),(.778,.128,.084),"web",.013)
        d.block((.386,1.658,z),(.098,.028,.09),"steel")
    step=m.joint("Step_Detail",(0,.703,2.853))
    step.pipe((-.637,.703,2.853),(.637,.703,2.853),.052,"steel",n=10)
    for s in SIDES:
        d.block((s*.564,.764,2.859),(.092,.164,.093),"trim")
        step.block((s*.564,.526,2.853),(.063,.339,.048),"steel")
    step.rounded((0,.397,2.853),(1.214,.241,.061),"alloy",.017,side={(1,0):"vent"})
    step.block((0,.274,2.853),(1.18,.036,.065),"hazard")


def service_van(medical):
    m = FieldModel("Ambulance" if medical else "Workshop")
    wheels(m,(-1.73,1.53),.93,.49,.354)
    finish = "cream" if medical else "hull"
    m.block((0,.69,0),(1.238,.43,5.34),"coal",.08)
    fender(m,1.07,-2.77,-.43,-1.73,.526,1.43,.667,"armor")
    fender(m,1.124 if medical else 1.135,-.43,2.69,1.53,.526,1.222 if medical else 1.8,.667,finish)
    m.hull([(1.43,2.13,2.19,.09,0,-1.57),(2.29,2.04,1.6,.1,0,-1.33)],"glass")
    m.block((0,2.33,-1.34),(2.16,.15,1.8),finish,.07)
    m.block((0,1.11,-2.79),(1.27,.42,.08),"vent")
    lights(m,.87,1.17,-2.78)
    d = m.detail
    m.block((0,.826,2.713),(1.461,.098,.428),"steel",.023,top="hazard")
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
        # Rear splash guards and side markers clear the tyre at full bump.
        for z in (-1.73,1.53):
            x=s*(1.079 if z<0 else 1.143)
            d.block((s*.953,.39,z+.69),(.365,.437,.033),"tire")
            d.block((x,1.106,z-.566),(.04,.057,.143),"amber" if z<0 else "red")
        d.rounded((s*1.075,.976,-.789),(.059,.761,.476),finish,.021)
        d.bar((s*1.03,1.935,-2.02),(s*1.284,1.85,-2.073),.046,.045,"steel")
        d.rounded((s*1.284,1.796,-2.073),(.12,.28,.085),"coal",.015)
        d.block((s*1.284,1.796,-2.022),(.1,.245,.02),"glass")
        d.block((s*1.107,1.377,-.773),(.068,.059,.215),"trim")
        d.block((s*1.064,.541,-.576),(.288,.073,.876),"steel",top="vent")
        d.bar((s*.12,1.457,-2.688),(s*.498,1.736,-2.51),.021,.036,"coal")
        d.bar((s*.29,1.664,-2.563),(s*.751,1.821,-2.464),.023,.029,"trim")
        m.block((s*1.05,1.845,-1.45),(.074,.93,.076),"alloy")
        m.block((s*1.077,1.303,-1.48),(.04,.136,1.64),"team")
        m.block((s*.91,.98,2.72),(.32,.16,.08),"red")
        for z in (-.28,2.44):
            m.block((s*1.14,1.38,z),(.06,.81,.062),"alloy")
        d.rounded((s*1.14,1.081,.204),(.048,.575,.771),"panel",.016)
        d.block((s*1.168,1.233,.204),(.041,.054,.218),"trim")
        d.block((s*.91,.98,2.768),(.15,.12,.026),"amber")
    if medical:
        treatment_bay(m)
        for s in SIDES:
            d.block((s*1.135,1.235,1.116),(.036,.059,3.119),"alloy")
        m.block((0,2.48,-1.4),(1.606,.17,.37),"alloy",.06)
        for s,side in zip(SIDES,"LR"):
            m.rounded((s*.568,2.596,-1.4),(.468,.19,.339),"team",.043)
            door = m.joint("Door"+side,(s*.969,1.894,2.84))
            door.rounded((s*.485,1.915,2.84),(.962,1.794,.095),finish,.027)
            door.rounded((s*.468,2.305,2.903),(.653,.497,.052),"visor",.025)
            door.rounded((s*.468,2.305,2.782),(.653,.497,.038),"visor",.019)
            door.block((s*.468,1.681,2.783),(.749,.36,.048),"pad",.012)
            door.tube([(s*.224,1.982,2.805),(s*.224,1.982,2.736),
                       (s*.617,1.982,2.736),(s*.617,1.982,2.805)],.019,"steel",6)
            door.block((s*.487,1.663,2.908),(.944,.161,.049),"team")
            door.block((s*.142,1.836,2.948),(.064,.233,.051),"steel")
            for y in (1.239,2.62):
                door.block((s*.947,y,2.891),(.122,.183,.062),"alloy")
                door.pipe((s*.969,y-.111,2.84),(s*.969,y+.111,2.84),.041,"steel",n=8)
                d.block((s*.99,y,2.748),(.159,.092,.161),"alloy")
    else:
        m.block((0,1.96,.29),(2.19,.88,1.23),"trim",.06,front="vent")
        m.pipe((0,2.389,-1.437),(0,2.46,-1.437),.17,"trim",n=14)
        m.lathe((0,2.447,-1.437),(0,2.65,-1.437),[(0,.146),(.84,.136),(1,.112)],"amber",14)
        bench = m.joint("Gate",(0,1.727,2.736))
        bench.rounded((0,2.087,2.736),(1.601,.703,.083),"alloy",.021)
        bench.block((0,2.311,2.784),(1.532,.194,.042),"hazard")
        for s in SIDES:
            bench.block((s*.68,2.029,2.794),(.081,.354,.063),"steel")
            d.rounded((s*1.152,1.482,1.814),(.074,.52,.974),"panel",.027)
            for h in (1.27,1.443):
                d.block((s*1.194,h,1.814),(.051,.056,.797),"trim")
        for s in SIDES:
            m.block((s*.85,1.96,1.73),(.53,.5,1.63),"crate")
            for z in (-.23,2.41):
                m.bar((s,1.74,z),(s,2.63,z),.08,.08,"steel")
                m.bar((s,2.63,z),(0,2.63,z),.08,.08,"steel")
                d.tube([(s*.942,2.616,z),(s*.932,2.858,z),(s*.849,2.907,z),(0,2.907,z)],.025,"web",6)
                d.rounded((s*.955,2.756,z),(.064,.121,.089),"alloy",.013)
            for j in range(3):
                x=s*(.14+.31*j)
                m.pipe((x,2.78,-.87),(x,2.78,2.84),.118,"silver",cap="night",n=12)
                d.pipe((x,2.78,2.842),(x,2.78,2.86),.122,"steel",cap="coal",n=12)
        d.block((0,1.805,2.183),(1.119,.065,1.017),"plank")
        for i in range(6):
            d.block((-.435+i*.175,1.896,2.18),(.149,.106,.77),"web" if i%2 else "cargo",.019)
        for x in (-.61,0,.61):
            bench.pipe((x-.092,1.727,2.736),(x+.092,1.727,2.736),.049,"steel",n=9)
        for y in (1.258,1.556):
            d.rounded((0,y,2.708),(1.401,.286,.074),"panel",.014)
            d.block((0,y+.051,2.763),(.395,.054,.048),"alloy")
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
        studs(d,(s*.22,2.675,-1.344),(s*.851,2.675,-1.344),5,.03,"steel",(0,1,0))
        studs(m.detail,(s*1.829,1.325,-2.711),(s*1.829,1.325,2.711),14,.031,"steel",(s,0,0))
        jerrycan(m.detail,(s*1.439,1.918,2.69),0,"olive")
        cage(m.detail,s*1.34,1.28,-3.594,.418,.202)
        m.block((s*1.27,1.355,3.63),(.36,.111,.086),"red")
        grab(m,s*.79,.97,-3.519,.24,.19)
    return m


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


def roof_luggage(t,d):
    # A low, open rack follows the roof as a unit. The bags have individual
    # tie-downs and creased ends. Keep the bottom above the driver's brow.
    t.rounded((.166,2.807,1.227),(1.721,.088,.571),"alloy",.021,cut=.088)
    for x,r,tile in ((-.337,.204,"olive"),(.188,.228,"canvasroll"),(.684,.197,"tarp")):
        y=2.839+r
        t.lathe((x-.261,y,1.231),(x+.25,y,1.231),
                [(0,.11),(.09,r*.94),(.24,r),(.55,r*.93),(.87,r),(1,r*.69)],tile,12,top="bag")
        for shift in (-.136,.14):
            d.pipe((x+shift-.021,y,1.231),(x+shift+.021,y,1.231),r+.004,"web",n=12)
            d.block((x+shift,y+r,1.231),(.065,.024,.088),"steel",.009)
    t.tube([(-.717,3.096,.776),(-.717,3.096,1.426),(-.626,3.096,1.517),
            (.95,3.096,1.517),(1.049,3.096,1.426),(1.049,3.096,.776)],.028,"alloy",7)
    for x in (-.604,-.077,.421,.937):
        t.bar((x,2.795,1.483),(x,3.1,1.517),.036,.04,"steel")
    for s in SIDES:
        x=.166+.74*s
        t.pipe((x,3.039,.659),(x,3.287,.659),.055,"rubber",n=7)
        t.pipe((x,3.273,.659),(x+.083*s,4.133+.185*s,.883),.019,"coal",.008,n=6)


def ifv(bradley=False, luggage=roof_luggage):
    m = FieldModel("Bradley" if bradley else "IFV")
    tracks(m,7,1.255,.684)
    if bradley:
        _bradley_body(m)
    else:
        _badger_body(m)
    m.pipe((.166,2.399,0),(.166,2.595,0),.954,"trim",n=16)
    t = m.joint("Turret",(.166,2.556,0))
    t.hull([(2.556,1.97,2.12,.34,.166,0),(3.207,1.643,1.652,.302,.166,.157)],
           "fleck" if bradley else "hull","panel",{(0,0):"armor",(0,2):"band" if bradley else "team",
                                                     (0,6):"band" if bradley else "team"})
    roof_hatch(t,.313,3.207,.222,.459)
    t.rounded((-.785,2.976,-.368),(.536,.615,.933),"armor",.06,top="panel")
    t.block((-.785,3.042,-.843),(.431,.274,.044),"visor")
    slide(m,(.211,2.932,-.748),(.211,2.932,-2.996),.084,"alloy")
    d = m.joint("Turret_Detail", t.pivot)
    if bradley:
        luggage(t,d)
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


def marten_body(m):
    """Long six-wheel relay van. The instrument cabin bridges the tandem axles."""
    wheels(m,(-1.68,.48,1.79),1.052,.567,.444)
    m.hull([(.47,1.15,4.56,.235,0,0),(.89,1.382,5.27,.23,0,.07),
            (1.203,1.52,5.39,.227,0,.01)],"dust","alloy")
    m.hull([(1.173,1.558,5.382,.22,0,.01),(1.288,2.462,5.561,.274,0,.012),
            (1.594,2.326,5.405,.244,0,.043),(1.786,2.249,4.536,.208,0,.45)],
           "armor","panel",{**{(0,i):"dust" for i in range(8)},(2,0):"fleck"})
    # A deep windscreen with a faceted brow. Split the glass at the door pillars.
    m.hull([(1.754,2.244,4.43,.235,0,.462),(2.375,1.992,3.807,.213,0,.689)],
           "glass","hull",{(0,i):"fleck" for i in (1,3,4,5,7)})
    m.rounded((0,2.42,.684),(2.098,.152,3.964),"hull",.038,cut=.22)
    m.bar((0,1.72,-1.798),(0,2.409,-1.214),.066,.076,"armor")
    m.rounded((0,1.419,-2.715),(1.148,.26,.152),"trim",.031,side={(1,0):"louver"})
    m.rounded((0,1.072,-2.584),(2.168,.165,.245),"alloy",.035,cut=.09)
    m.block((0,1.075,-2.715),(.442,.131,.027),"serial")
    lights(m,.864,1.417,-2.714)
    d=m.detail
    for s in SIDES:
        # Segmented arch caps, mudflaps and a recessed step between axles.
        for z in (-1.68,.48,1.79):
            m.rounded((s*1.123,1.261,z),(.412,.081,1.287),"armor",.018,cut=.065)
            d.block((s*1.051,.818,z+.655),(.474,.85,.054),"rubber",rot=rotation(-4))
            studs(d,(s*1.327,1.261,z-.467),(s*1.327,1.261,z+.467),4,.016,"steel",(s,0,0))
        m.block((s*.885,.893,-.596),(.47,.51,.756),"panel",.04)
        m.block((s*1.055,.623,-.596),(.461,.085,.835),"steel",.032,top="vent")
        # The door and the rear instrument bay follow the sloping cabin wall.
        m.bar((s*1.131,1.726,-.104),(s*.983,2.427,-.104),.103,.118,"hull")
        m.rounded((s*1.064,2.054,1.139),(.105,.652,2.524),"fleck",.023,rotation(0,0,s*11))
        for j in range(3):
            z=.315+.826*j
            m.rounded((s*1.137,1.986,z),(.107,.442,.743),"panel",.016,rotation(0,0,11*s))
            m.block((s*1.195,1.933,z),(.028,.144,.677),"team",rot=rotation(0,0,11*s))
            d.block((s*1.183,2.099,z),(.062,.044,.264),"steel",.009)
        m.block((s*1.181,1.555,-.707),(.104,.36,.924),"armor",.028)
        d.tube([(s*1.219,1.679,-.32),(s*1.272,1.664,-.35),
                (s*1.272,1.664,-.533),(s*1.217,1.68,-.559)],.019,"alloy",6)
        d.tube([(s*1.059,1.807,-1.432),(s*1.398,1.879,-1.427),
                (s*1.398,2.195,-1.427),(s*.986,2.276,-1.228)],.021,"steel",6)
        d.rounded((s*1.398,2.037,-1.421),(.145,.298,.084),"trim",.021,side={(1,4):"glass"})
        d.bar((s*.719,1.774,-1.758),(s*.236,1.881,-1.666),.027,.043,"coal")
        cage(d,s*.864,1.418,-2.762,.427,.202)
        m.rounded((s*.619,1.684,-2.161),(.542,.047,.727),"armor",.013,rotation(-12.45),top="louver")
        m.block((s*.932,1.445,2.771),(.277,.134,.069),"red",.016)
        m.block((s*.649,2.499,-.788),(.36,.026,.645),"team")
        d.tube([(s*.954,2.479,.996),(s*.954,2.605,1.13),
                (s*.954,2.605,2.239),(s*.954,2.471,2.319)],.024,"alloy",7)
    m.rounded((0,1.837,2.693),(1.384,1.133,.161),"armor",.052)
    m.pipe((.263,1.864,2.732),(.263,1.864,3.048),.507,"rubber",cap="hub",n=24)
    m.pipe((.263,1.864,3.045),(.263,1.864,3.104),.166,"alloy",cap="steel",n=10)
    # The two roof aerials share a sprung base. Their tips lag as the van turns.
    mast=m.joint("Mast",(-.778,2.563,1.992))
    for z,h in ((1.881,3.94),(2.108,3.584)):
        x=-.778
        m.pipe((x,2.477,z),(x,2.588,z),.098,"armor",cap="steel",n=10)
        mast.pipe((x,2.558,z),(x,2.849,z),.051,"rubber",.033,n=8)
        mast.pipe((x,2.814,z),(x,h,z+.143),.021,"coal",.01,n=7)
        mast.pipe((x,h-.057,z+.135),(x,h,z+.143),.019,"amber",n=7)
    m.lathe((-.425,2.639,2.168),(.797,2.639,2.168),
            [(0,.084),(.024,.14),(.164,.154),(.51,.141),(.961,.154),(1,.112)],"canvasroll",12)
    for x in (-.284,.617):
        m.pipe((x,2.638,2.168),(x+.072,2.638,2.168),.16,"web",n=12)


def swift_body(m):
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
    for s in SIDES:
        cage(m.detail,s*.802,1.313,-2.465,.431,.202)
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


def afv(marten=False):
    m=FieldModel("Marten" if marten else "AFV")
    if marten:
        marten_body(m)
    else:
        swift_body(m)
    # The relay carriers share a moving communications pod.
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
    return m


def models(rival=False):
    if rival:
        import rival_armor, rival_support
    # Footprint for scattered fragments; roof position and size of the torn panel.
    for model,w,d,at,r in (
            (warden(),1.46,3.8,             (.31,2.375,1.74), .78),
            (mole(),1.48,2.24,              (.38,2.48,1.25), .68),
            (hauler(),1.25,4.16,            (.29,2.89,-2.56), .66),
            (hauler("Bowser"),1.25,4.16,    (.29,2.89,-2.56), .66),
            (hauler("Highland"),1.25,4.16,  (.29,2.89,-2.56), .66),
            (tank(),1.91,3.65,              (.48,1.785,2.48), .89),
            (ifv(),1.57,3.21,               (.39,2.523,2.13), .74),
            (ifv(True,rival_armor.luggage if rival else roof_luggage),
                      1.57,3.21,           (.39,2.523,2.13), .74),
            (afv(),1.24,2.44,               (.35,2.497,1.44), .49),
            (afv(True),1.32,2.79,           (.35,2.497,1.44), .49),
            (service_van(True),1.15,2.73,   (.22,2.898,.67), .73),
            (service_van(False),1.15,2.73,  (.08,2.836,1.34), .75)):
        if rival:
            family = rival_armor if model.name in {"Tank","Warden","IFV","Bradley","AFV","Marten"} else rival_support
            model = family.dress(model)
            # Keep damage patches on the new deck, roof or set-back cab.
            at={"Tank":(.48,1.67,2.48), "Warden":(.31,2.34,1.9),
                "IFV":(.39,2.47,2.13), "Ambulance":(.22,3.19,.67)}.get(model.name,at)
            if model.name in {"Hauler","Highland","Bowser"}:
                at=(.29,2.89,-2.17)
            for part in model.parts:
                part.name = "Rival"+part.name
        debris(model,w,d)
        breach(model,at,r)
        yield model
