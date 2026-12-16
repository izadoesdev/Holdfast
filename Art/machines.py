"""Vehicles and the weathered enamel, fabric and hardware shared with field works."""
from functools import lru_cache
from math import cos, sin, pi, radians

import numpy as np
from mathutils import Vector
from mathutils.geometry import normal
from PIL import Image, ImageDraw

from mesh import Atlas, Model, MODELS, UV_INSET, UV_SPAN, circle, paint, rotation

SIDES = (-1, 1)
# Keep every livery on the axle centres and half-track in WheelSteer.cs.
AMBULANCE_AXLES = ((-1.505,1.468),.924)
WORKSHOP_AXLES = ((-1.99,1.85),.987)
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

GUTTER = round(256*UV_INSET)
SCREW_INSET = 28
SCREW_RADIUS = 5
FRAMED = ("panel", "cargo", "pad", "flap", "grille", "serial", "louver")


class FleetAtlas(Atlas):
    """Project wear in metres, keeping rain vertical even on tapered bodywork."""
    def side(self, tile, verts, ids):
        if (tile in FRAMED and tile != "panel") or tile in (
                "glass", "visor", "lamp", "red", "amber", "hub", "vent", "crate",
                "team", "aid", "band", "flag", "hazard", "canvasroll"):
            return self.quad(tile, verts, ids)

        points = [Vector(verts[i]) for i in ids]
        n = normal(points)
        u = n.cross(Vector((0, -1, 0)))
        grain = tile in ("plank", "wood")
        if tile == "panel":
            # A tilted plate carries its fasteners with it.
            u = points[0]-points[3]
        elif grain or not u.length_squared:
            u = max(points[1]-points[0], points[3]-points[0], key=lambda e: e.length_squared)
        u.normalize()
        v = u.cross(n)
        across = [p.dot(u) for p in points]
        down = [p.dot(v) for p in points]
        w, h = max(across)-min(across), max(down)-min(down)
        if not w or not h:
            return self.quad(tile, verts, ids)

        # One swatch per metre. Fit longer sheets uniformly, except
        # across wood grain. Offset adjacent sheets in model space.
        span = max(1, w, h)
        x, y, z = sum(points, Vector())*.25

        def project(coords, length, scale, phase):
            size = length/scale
            start = (1-size)*phase
            if tile == "panel":
                # Keep a full frame or one complete screw row where it fits.
                # Thin returns need bare metal on both axes. Oversize panels
                # can keep the frame ends but would magnify the screws.
                margin = (SCREW_INSET+SCREW_RADIUS+1-GUTTER)/(256-2*GUTTER)
                inner = 1-2*margin
                if min(w,h) < 2*margin*span:
                    start, size = margin+inner*start, inner*size
                elif size >= inner:
                    start, size = 0, 1
                elif span == 1:
                    start = 1-size
                else:
                    start = margin+(inner-size)*phase
            origin = min(coords)
            return [start+(value-origin)*size/length for value in coords]

        us = project(across, w, span, ((x+y+z)*.5)%1)
        vs = project(down, h, max(1,h) if grain else span, ((x+y-z)*.5)%1)
        # Mirror alternate courses of stacked plates without inverting the drips.
        if tile == "panel" and round(y/h)%2:
            us = [1-s for s in us]
        return list(zip(us, vs))


# Vehicles and buildings keep a single material. Remap only the vehicles'
# worn surfaces to the spare rows, preserving the construction mesh UVs.
# Glazing.shader uses these same offsets for the underlying finishes.
FLEET = FleetAtlas(ATLAS.name, COLORS)
FLEET.rows = ATLAS.rows
FLEET_TILES = dict(hull=53, armor=54, dust=55, team=56, canvas=57, panel=58, aid=59,
                   glass=61, alloy=62, steel=63)
for key, index in FLEET_TILES.items():
    FLEET.tiles[key] = (index%8, index//8)


def field_wear(key, x, y, edge):
    """Height of the exposed surface, in texels. Use the same damage in every livery."""
    rng = np.random.default_rng(551 + list(COLORS).index(key))
    if key in ("canvas", "canvasroll"):
        # The canopy is continuous in both directions. Only the roll has hems.
        u,v = x*(2*pi/256), y*(2*pi/256)
        crease = np.sin(6*u+.9*np.sin(2*v+3*u)) + .45*np.sin(13*u+2*v)
        if key == "canvas":
            return .42*crease
        height = .42*crease*(.6+np.clip(1-edge/52,0,1)) - .36*(edge==8)
        height += .24*((edge==10)&(x%8<4))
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
        r = np.hypot(np.minimum(x,256-x)-SCREW_INSET, np.minimum(y,256-y)-SCREW_INSET)
        height -= .42*np.clip(1-abs(r-SCREW_RADIUS),0,1)
    return height


def relief(key, x, y, edge, wrap_u):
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
        cut = np.minimum(abs((x-GUTTER)%111-55),abs((y-GUTTER)%55-27))
        return -.53*np.clip(1.25-cut,0,1)
    if key in ("steel", "alloy", "silver", "rim", "rust"):
        # Rolled steel with pits and narrow scuffs across the brushing.
        rng = np.random.default_rng(347)
        brush = paint.noise(rng,256,256,6,184)
        oxide = paint.noise(rng,256,256,22)+.46*paint.noise(rng,256,256,116)
        return .086*brush-.36*np.maximum(0,oxide-(.2 if key=="rust" else .78))
    if key in ("bag","canvas","tarp","flap","web","strap","rope","canvasroll"):
        if wrap_u:
            u,v = x*(2*pi/256), y*(2*pi/256)
            return .078*np.sin(51*u)*np.sin(51*v)+.04*np.sin(26*(u-v))
        warp = np.sin(x*1.45)*np.sin(y*1.45)
        seam = (edge==10)&((x+y)%8<5)
        return .078*warp+.04*np.sin((x-y)*.73)+.22*seam
    if key in ("grille","vent"):
        grille = np.hypot((x+5*(y//10%2))%10-5,y%10-5)
        return -.35*np.clip(4-grille,0,1)*(y%18>=7)
    if key in ("lamp","red","amber"):
        return .18*np.cos(28*2*pi*x/256)+.12*np.cos(y*.76)
    if key=="hub":
        # Both fixed and spinning caps use this pressing. The studs are meshes.
        r = np.hypot(x-127.5,y-127.5)
        return np.interp(r,[75,77,93,95,98,102,104],[0,-.35,-.35,.65,.65,-.5,0])
    if key=="tire":
        # Sipes and thin moulded rings continue around the shoulder in the cylindrical UV.
        rib = x*40/256+.036*abs(y-128)
        depth = np.clip(abs(y-128)/56,0,1)
        return .11*np.cos(y*.43)-.34*depth*np.clip(1-abs(rib%1-.5)*5,0,1)
    if key=="rubber":
        return np.interp(y%13,[0,2,4,9,11,13],[-.46,-.46,.16,.24,.06,-.46])
    if key=="louver":
        vane = np.interp((y-28)%20,[0,4,6,15,17,20],[-.7,-.7,-.2,.56,.62,-.7])
        return vane*np.clip((edge-8)*.5,0,1)
    return 0.


def surface(key, livery, vehicle, coords, texture, damage):
    rival = livery==LIVERIES["_Rival"]
    canopy = vehicle and key=="canvas"
    field_finish = vehicle or key in ("fleck","canvasroll","hub")
    tint = COLORS[key]
    base = paint.rgb(livery[tint] if isinstance(tint, int) else tint)
    rng = np.random.default_rng(271 + list(COLORS).index(key))
    x,y,edge = coords
    def noise(n, m=None):
        return paint.noise(rng, 256, 256, n, m)
    grain = rng.normal(0, 4, x.shape)
    wear = 7*noise(5) + 4*noise(26) + grain + 45*texture
    speckle = noise(73)
    if field_finish:
        wear += 3*speckle
    else:
        wear += np.where((edge <= 3) & (speckle > .12), 25, 0)
        wear -= np.clip(19-edge, 0, 19)*.65
    if key in FRAMED:
        wear += np.where(edge < 4, -48, np.where(edge < 6, 19, 0))
    if key in ("bag", "canvas", "flap") and not canopy:
        folds = np.sin(x*.075 + 3*noise(3, 2) + y*.009)
        wear += 2*folds + 3*np.sin(x*2) + 3*np.sin(y*2) - 4*(folds < -.87)
        wear += 7*noise(8, 4) - .08*y + 4
    if key in ("bag", "tarp"):
        wear += 7*noise(15) + grain - 12
    if key in ("hull", "armor", "panel", "canvas", "cargo", "dust", "fleck") and not canopy:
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
    if key in ("canvas","flap","tarp","flag","bag") and not canopy:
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
        wear += np.where((x+y*.48) % 64 < 32, 0, -130)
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
    if key == "aid" and vehicle:
        # The vehicle panel has its own swatch. Use the same pulse on both sides.
        draw.line([(23,137),(73,137),(95,63),(131,194),(155,108),(174,137),(233,137)],
                  "#17605f", 19, joint="curve")
    elif key == "aid":
        draw.rectangle((48,101,208,155), "#b23124")
        draw.rectangle((101,48,155,208), "#b23124")
    if key in ("panel", "crate", "cargo", "flap", "serial", "louver"):
        corners = (SCREW_INSET, 256-SCREW_INSET)
        for a in corners:
            for b in corners:
                draw.ellipse((a-4,b-4,a+4,b+4), "#403e34")
                draw.ellipse((a-3,b-3,a+2,b+1), "#b1aa90")
    if key == "crate":
        for i in (64, 106, 148, 190):
            draw.line((0,i,256,i), "#503f2f", 3)
        draw.rectangle((42,50,102,83), "#cbc4a4")
        for i in range(57,81,6):
            draw.line((47,i,93,i), "#514632", 3)
    color = np.asarray(tile) + wear[:,:,None]
    if rival and (key=="fleck" or vehicle and key in ("hull","armor","canvas")):
        # Keep the broad spruce and lichen patches crisp through the mip chain.
        field = noise(5,4)+.4*noise(13,9)+.16*noise(32)
        opacity = {"fleck":.96, "hull":.55, "armor":.42, "canvas":.35}[key]
        light = np.clip((field-.36)*11+.5,0,1)
        pale = np.clip((field-.76)*11+.5,0,1)
        dark = np.clip((-.38-field)*11+.5,0,1)
        for match, pigment in ((dark,"293629"),(light-pale,"88896b"),(pale,"aba985")):
            color += (paint.rgb(pigment)-base)*(opacity*match[:,:,None])
    elif key == "fleck":
        # Broad patches remain distinct when several plates share a handful of pixels.
        islands = noise(4,5)+.26*noise(12)+.09*noise(37)
        shade = np.clip((islands+.08)*11,0,1)
        olive = paint.rgb(livery[1])*.54 + paint.rgb("545b42")*.46
        color += (olive-base)*shade[:,:,None]
        color += (paint.rgb(livery[2])*.61-base)*np.clip((-islands-.45)*10,0,1)[:,:,None]
    if key in ("hull", "armor", "panel", "cargo", "cream", "dust", "olive", "fleck") or (key=="team" and not vehicle):
        # Mineral splashes and rain streaks collect below the seams. Keep the
        # pigments separate from the underlying side colours and markings.
        runs = np.maximum(0, noise(47, 3)+.34*noise(109, 8)-.38)
        mud = np.clip((y-153)/93 + .32*noise(9, 4) + .14*noise(81), 0, 1)
        flecks = noise(96)+noise(24)*.36 > .76
        deposits = np.clip(.31*mud**2 + .42*mud*flecks + .14*runs, 0, .68)
        color += (paint.rgb("826646")-color)*deposits[:,:,None]
        if not field_finish:
            chip = (edge<2+noise(21)*3) & (noise(87)+.48*noise(12)>.38)
            color[chip] = paint.rgb("66635a") + grain[chip,None]*2
    if key in ("glass", "visor"):
        # A cool sky band above a darker, broken horizon and rubber seal.
        sky = np.clip((126-y-.19*x+6*noise(16, 3))/28,0,1)
        color += sky[:,:,None]*np.array([4,14,22])
        color += np.clip(1-abs(x+.46*y-126)/14,0,1)[:,:,None]*13
        color *= np.clip(.56+edge*.055,.56,1)[:,:,None]
    if key in ("tire", "coal", "rim", "rubber"):
        color += np.maximum(0,noise(14)+.6*noise(65)-.22)[:,:,None]*np.array([23,16,10])
    if not vehicle and key in ("steel","alloy","rust","hull","armor","dust","panel","rib","roof"):
        # Flaked primer at exposed edges and narrow oxide tails below chips.
        exposed = np.clip(1-edge/12,0,1)
        worn = noise(21)+noise(79)*.44+exposed*.75
        chip = np.clip((worn-1.04)*6,0,1)
        stain = np.zeros_like(chip)
        for k in range(1,25):
            stain[GUTTER+k:] = np.maximum(stain[GUTTER+k:], chip[GUTTER:-k]*(1-k/25))
        color += (paint.rgb("844c2c")-color)*(.29*stain)[:,:,None]
        color += (paint.rgb("635e51")+grain[:,:,None]*3-color)*(.82*chip)[:,:,None]
    if damage is not None:
        if key in ("alloy","steel"):
            color += damage[:,:,None]*41
            color += (10*noise(3,9)+5*noise(5,102))[:,:,None]
        elif key in ("canvas","canvasroll"):
            color *= .9
            color += damage[:,:,None]*(38 if key=="canvasroll" else 28)
            color += np.maximum(0,noise(7,3)+.45*noise(17,13))[:,:,None]*[23,20,15]
        elif key!="glass":
            # Chalky sun fade on exposed flats, long dirty runs dragged
            # through the lighter bloom, then the lifted edges of the chips.
            fade = noise(5,3)+.49*noise(11)+.24*noise(26)
            color += fade[:,:,None]*[19,18,16]
            runs = np.clip(noise(31,4)+.51*noise(93,7)-.38,0,1)
            color -= (runs*np.clip((y-39)/143,0,1))[:,:,None]*[22,23,24]
            primer = paint.rgb("726453")+grain[:,:,None]*2
            color += (primer-color)*np.clip(-damage*2,0,1)[:,:,None]
            color += np.maximum(0,damage)[:,:,None]*32
    return color


def finish_height(key, coords, texture, damage):
    """Paint, shadows and reflections aren't height. Only emboss physical features."""
    rng = np.random.default_rng(2539 + list(COLORS).index(key))
    x,y,edge = coords
    height = .05*paint.noise(rng,256,256,76)+texture
    if key in FRAMED:
        height += np.clip((edge-2)*.42,0,1.2)
        if key in ("panel","cargo","flap","serial","louver"):
            radius = np.hypot(np.minimum(x,256-x)-SCREW_INSET, np.minimum(y,256-y)-SCREW_INSET)
            height += np.clip((SCREW_RADIUS-radius)*.31,0,1)
    if key in ("vent","grille"):
        height += np.interp(y%18,[0,3,6,9,15,18], [0,.9,.9,0,0,0])
    if key in ("canvas","flap","bag","flag") and damage is None:
        height += .46*np.sin(.075*x+paint.noise(rng,256,256,4)*3)
        height += .055*(np.sin(x*2)+np.sin(y*2))
        height += .36*((edge>6)&(edge<13))
    if key in ("earth","gravel","sod","crete","pad"):
        height+=.23*paint.noise(rng,256,256,95)+.12*paint.noise(rng,256,256,158)
    if key in ("plank","wood","log","crate"):
        height+=.22*paint.noise(rng,256,256,6,92)
    if key in ("glass","visor","night"):
        height *= 0
    if damage is not None:
        height += damage
    return height


def swatch_image(data, wrap_u, wrap_v):
    """Continue a full cycle of paint.noise through the gutter, or mirror
    the edge of a discrete panel."""
    for axis, repeat in enumerate((wrap_v,wrap_u)):
        if repeat:
            u = (np.arange(256)+.5-256*UV_INSET)/UV_SPAN
            i = np.floor(u).astype(int)
            src = np.moveaxis(data,axis,-1)
            a,b = src[...,i%256],src[...,(i+1)%256]
            data = np.moveaxis(a+(b-a)*(u-i),-1,axis)
    if data.ndim==2:
        # Differentiate the continuous height before mirroring the normals,
        # so the rim of a plate doesn't acquire a reversed highlight.
        dy,dx = np.gradient(data)
        normal = np.stack([-dx,dy,np.ones_like(dx)],axis=2)
        normal /= np.linalg.norm(normal,axis=2,keepdims=True)
        data = 127.5+127.5*normal
    mirror = np.pad(np.arange(GUTTER,256-GUTTER),GUTTER,mode="symmetric")
    if not wrap_v:
        data = data[mirror]
    if not wrap_u:
        data = data[:,mirror]
    return paint.image(data)


@lru_cache(maxsize=1)
def paint_fleet():
    normals = Image.new("RGB", (2048, 2048), (128,128,255))
    sheets = {suffix: Image.new("RGB", normals.size, "#"+livery[1]) for suffix,livery in LIVERIES.items()}
    y,x = np.mgrid[:256,:256]
    ends = np.minimum(y,255-y)-GUTTER
    frame = np.minimum(ends,np.minimum(x,255-x)-GUTTER)
    tiles = [(key,xy,False) for key,xy in ATLAS.tiles.items()]
    tiles.extend((key,FLEET.tiles[key],True) for key in FLEET_TILES)
    for key, (column, row), vehicle in tiles:
        # A finish shared by plates and cylinders can wear at the ends,
        # but has no physical edge where the cylinder closes.
        wrap_u = (key in ("coal","tire","silver","web","rope","lamp","red","amber","hazard",
                          "trim","olive","cream","tarp","rim","rubber","canvasroll") or
                  vehicle and key in ("hull","armor","dust","team","canvas","alloy","steel"))
        wrap_v = vehicle and key=="canvas"
        coords = x,y,ends if wrap_u else frame
        texture = relief(key,*coords,wrap_u)
        worn = (vehicle and key not in ("team","aid")) or key in ("fleck","canvasroll")
        damage = field_wear(key,*coords) if worn else None
        at = column*256, row*256
        height = finish_height(key,coords,texture,damage)
        normals.paste(swatch_image(height,wrap_u,wrap_v),at)
        for suffix,livery in LIVERIES.items():
            color = surface(key,livery,vehicle,coords,texture,damage)
            sheets[suffix].paste(swatch_image(color,wrap_u,wrap_v),at)
    normals.save(MODELS / f"{ATLAS.name}_Normal.png")
    for suffix, sheet in sheets.items():
        sheet.save(MODELS / f"{ATLAS.name}{suffix}.png")


class FieldModel(Model):
    """Share the works atlas and keep construction and damage parts out of portraits."""
    def __init__(self, name, atlas=FLEET):
        super().__init__(name, atlas)

    def export(self, material):
        if not all((MODELS / f"{ATLAS.name}{suffix}.png").is_file() for suffix in (*LIVERIES, "_Normal")):
            paint_fleet.cache_clear()
        paint_fleet()
        group = super().export(material)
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


def wheels(m, stations, track, radius, width, compact=False, dished=False):
    segments = 16 if compact else 24
    # The relay has a single full-width lug instead of paired chevrons.
    lugs = (0,) if compact else SIDES
    for s in SIDES:
        for i, z in enumerate(stations):
            x = s*track
            p = m.joint(f"Wheel{int(s>0)}{i}", (x,radius,z))
            # Rounded shoulders, recessed painted wheel face, chunky alternating lugs.
            layers = []
            for u,r in ((-.5,.83),(-.4,.96),(.38,.96),(.49,.84),(.52,.74),
                        (.51,.62),(.54,.60),(.54,.56),(.43,.49)):
                layers.append([Vector((x+s*width*u,radius+radius*r*b,z+radius*r*a*s))
                               for a,b in circle(segments)])
            p.sweep(layers, "tire", "hub", {(j,k):tile for j,tile in
                    enumerate(("tire","coal","tire","rim","tire","alloy","steel","armor")) for k in range(segments)},
                    wrap=True)
            p.smooth.extend(range(1,1+5*segments))
            # The hub and fasteners sit on the recessed dish, not in mid-air.
            p.pipe((x+s*width*.41,radius,z),(x+s*width*.49,radius,z),radius*.37,"rim",cap="armor",n=16)
            p.pipe((x+s*width*.45,radius,z),(x+s*width*.57,radius,z),radius*.18,"armor",cap="steel",n=10)
            for j in range(segments):
                # Staggered chevrons straddle the tread, with the outer lug
                # dipping onto the shoulder. Rotate in the tyre's own frame.
                for side in lugs:
                    turn = j*360/segments+side*1.6
                    a = radians(turn)
                    p.block((x+width*.226*side,radius+radius*.95*cos(a),z+radius*.95*sin(a)),
                            (width*(.94 if compact else .47),radius*.09,radius*3.48/segments),"tire",
                            rot=rotation(turn) @ rotation(0,side*24,-side*3))
            if dished:
                # Deep pressed dish with a projecting centre cap on the resident fleet.
                p.lathe((x+s*width*.478,radius,z),(x+s*width*.637,radius,z),
                        [(0,radius*.51),(.49,radius*.456),(.61,radius*.312),
                         (.88,radius*.287),(1,radius*.219)],"armor",segments,top="rim")
            for u,v in circle(6 if compact else 8):
                q = (x+s*width*(.58 if dished else .485),radius+u*radius*.3,z+v*radius*.3)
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


def slide(model, base, tip, width, color, collar=False):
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
    if collar:
        shaft.lathe(at(.37),at(.59),[(0,width),(.089,width*1.42),(.871,width*1.42),(1,width)],"armor",14)
    for t in (.22,.48,.91):
        shaft.pipe(at(t),at(t+.018),width*1.14,"trim",n=12)
    return cradle


def warden():
    """Short patrol car with an open ring above a shallow, glazed crew well."""
    m = FieldModel("Warden")
    d = m.detail
    front, rear = -1.7, 1.58
    door = (front+rear)/2
    wheels(m,(front,rear),1.069,.595,.462)
    # The dark tub steps in farther at the steering axle. The painted body
    # starts above the tread even at full compression.
    m.hull([(.39,.784,4.236,.17,0,0),(.858,.89,4.896,.12,0,-.026),
            (1.406,.89,5.07,.12,0,-.026)],"night")
    m.block((0,.996,rear),(1.4,.841,1.682),"night",.096)
    m.block((0,1.111,door),(2.376,.995,1.48),"armor",.068)
    m.block((0,1.177,-2.443),(2.21,.473,.183),"armor",.05)
    m.block((0,1.062,2.338),(2.15,.691,.187),"armor",.061)
    m.hull([(1.394,2.409,5.06,.279,0,-.026),(1.456,2.385,4.91,.254,0,0),
            (1.635,2.252,3.863,.237,0,.435),(2.042,1.953,2.602,.231,0,.216)],
           "armor","hull",{(1,0):"hull",(2,0):"glass",(2,1):"glass",(2,7):"glass"})
    m.rounded((0,2.057,.206),(2.013,.114,2.709),"hull",.033,cut=.232)
    m.bar((0,1.62,-1.512),(0,2.082,-1.075),.077,.092,"hull")
    m.rounded((0,1.162,-2.527),(1.311,.44,.099),"trim",.036,side={(1,0):"grille"})
    m.rounded((0,.896,-2.545),(2.374,.226,.263),"alloy",.041,cut=.117)
    m.block((0,1.556,-1.936),(.9,.048,.879),"team",rot=rotation(-10.6))
    m.block((0,.903,-2.688),(.47,.138,.033),"serial")
    lamp_x, lamp_y, lamp_z = .926, 1.314, -2.514
    lights(m,lamp_x,lamp_y,lamp_z)
    for i in range(-5,6):
        d.block((i*.104,1.166,-2.587),(.04,.352,.034),"steel")
    # The outside and dark return of the wing share a rolled lip.
    # Each corner gives (z, height) and its offset to the outside.
    flap, crown = .876, 1.449
    rim = [(flap,.688,.05,0),(.774,1.292,.048,.027),(.626,crown,.024,.055)]
    rim += [(-z,y,-dz,dy) for z,y,dz,dy in reversed(rim)]
    profile = [(z+dz,y+dy) for z,y,dz,dy in rim]+[(z-dz,y-dy) for z,y,dz,dy in reversed(rim)]
    finish = {(0,i):"night" for i in range(len(rim),len(profile)-1)}
    finish[0,2] = "panel"
    for s in SIDES:
        for z,offset,marker in ((front,-.516,"amber"),(rear,.516,"red")):
            m.sweep([[(s*1.06+dx,y,z+dz) for dz,y in profile] for dx in (-.26,.26)],
                    "armor",side=finish)
            d.tube([(s*1.32,y,z+dz) for dz,y,_,_ in rim],.024,"alloy")
            d.block((s*1.089,.486,z+flap),(.487,.413,.044),"rubber",rot=rotation(6))
            d.block((s*1.34,crown,z+offset),(.061,.093,.204),"trim",.017)
            d.block((s*1.376,crown,z+offset),(.026,.063,.141),marker,.009)
            # A short ribbed boot sits against the return, clear of the tread.
            d.lathe((s*1.087,.717,z-.839),(s*1.087,1.337,z-.673),
                    [(0,.057),(.42,.057),(.45,.086),(.57,.086),(.6,.065),
                     (.65,.086),(.77,.086),(.8,.065),(.85,.086),(1,.086)],"alloy",6)
        # Sweep out to the jamb, then back to the painted door skin.
        m.hull([(1.16,.951,1.45,.092,0,0),(1.28,.922,1.42,.084,0,0),
                (1.28,.842,1.338,.064,0,0),(1.225,.798,1.291,.051,0,0)],
               "armor","panel",{(2,i):"night" for i in range(8)},
               rotation(0,0,-90*s),(0,1.14,door))
        m.block((s*1.228,1.282,door),(.016,.288,1.281),"team")
        m.block((s*1.104,.651,door),(.506,.106,1.446),"alloy",.058,top="vent")
        d.block((s*1.354,.685,door),(.048,.052,1.332),"steel")
        d.tube([(s*1.125,.618,door-.521),(s*1.356,.491,door-.461),
                (s*1.356,.491,door+.461),(s*1.125,.618,door+.521)],.037,"alloy",8)
        d.block((s*1.356,.491,door),(.112,.096,.792),"rubber",.028,top="steel")
        # Fold the painted edge back to a dark seal around the glass.
        cant=rotation(0,0,s*20)
        window=Vector((s*1.071,1.821,-.183))
        m.hull([(-.071,.486,1.398,.052,0,0),(.1,.461,1.378,.044,0,0),
                (.1,.383,1.292,.029,0,0),(.032,.332,1.236,.019,0,0)],
               "armor","night",{(2,i):"night" for i in range(8)},
               cant @ rotation(0,0,-90*s),window)
        m.block(window+cant @ Vector((s*.042,0,0)),(.024,.356,1.263),"glass",rot=cant)
        m.block((s*1.157,1.83,-.502),(.062,.433,.081),"hull",rot=cant)
        m.block((s*1.075,2.025,-.183),(.178,.067,1.354),"armor",.022)
        m.rounded((s*.96,1.319,2.473),(.465,.221,.168),"trim",.022)
        m.block((s*.97,1.319,2.567),(.305,.123,.026),"red",.012)
        m.block((s*.979,1.547,-1.933),(.283,.094,.624),"alloy",.018,rotation(-5),top="louver")
        d.tube([(s*1.091,1.636,-.992),(s*1.373,1.798,-.986),
                (s*1.373,1.951,-.92)],.022,"alloy",7)
        d.rounded((s*1.373,1.934,-.898),(.145,.261,.096),"trim",.03,side={(1,4):"glass"})
        d.bar((s*.13,1.676,-1.482),(s*.695,1.782,-1.384),.031,.037,"coal")
        d.block((s*1.229,1.471,.289),(.024,.099,.355),"trim",.012)
        d.tube([(s*x,1.471,z) for x,z in ((1.228,.146),(1.333,.146),
                                         (1.333,.432),(1.228,.432))],.026,"steel")
        for y in (.875,1.388):
            d.block((s*1.252,y,-.664),(.095,.123,.205),"alloy",.015)
            d.pipe((s*1.302,y-.091,-.674),(s*1.302,y+.091,-.674),.035,"steel",n=8)
        studs(d,(s*1.224,.797,-.612),(s*1.224,.797,.519),6,.021,"alloy",(s,0,0))
        cage(d,s*lamp_x,lamp_y,lamp_z-.05,.433,.204)
        d.tube([(s*.627,.81,-2.578),(s*.627,.756,-2.763),
                (s*.827,.756,-2.763),(s*.827,.81,-2.578)],.039,"steel",8)
        # Lash the packs to the canted shoulders, clear of the rotating ring.
        for z in (.918,1.546):
            m.rounded((s*1.094,1.751,z),(.357,.47,.576),"tarp",.073,cant)
            m.block((s*1.107,1.75,z),(.366,.493,.081),"web",.03,cant)
            d.rounded((s*1.299,1.749,z),(.046,.137,.103),"steel",.012,cant)
        jerrycan(d,(s*.641,1.316,2.583),90)
    m.rounded((0,1.238,2.502),(1.582,1.058,.114),"panel",.038)
    m.rounded((0,1.844,1.945),(1.414,.085,.862),"alloy",.023,rotation(26),top="louver")
    m.block((0,2.121,1.117),(1.503,.034,.419),"team",.012)
    patrol_kit(m)
    # Return down the inside of the rim to a recessed dark floor. Only the
    # rim and its two cheek plates turn, leaving the well open from above.
    x,z=.268,-.122
    m.pipe((x,2.077,z),(x,2.237,z),.72,"trim",.68,cap="night",n=24)
    d.rounded((x,2.264,z+.016),(.49,.082,.491),"tarp",.033)
    d.rounded((x,2.345,z+.298),(.548,.264,.143),"canvas",.043,rotation(9))
    t=m.joint("Turret",(x,2.445,z))
    t.sweep([[(x+r*u,y,z+r*v) for u,v in circle(24)]
             for y,r in ((2.201,.68),(2.404,.664),(2.482,.716),(2.521,.687),
                         (2.521,.55),(2.458,.532),(2.24,.532))],"armor","night",
            {(j,i):tile for j,tile in ((1,"alloy"),(3,"hull"),(5,"trim")) for i in range(24)})
    t.rounded((x,2.667,-.699),(.944,.453,.202),"panel",.049,rotation(-13),cut=.078)
    slide(m,(.267,2.855,-.538),(.267,2.855,-2.2),.064,"coal")
    trim=m.joint("Turret_Detail",t.pivot)
    for s in SIDES:
        t.rounded((x+s*.468,2.686,-.491),(.114,.518,.485),"hull",.031,rotation(0,s*22))
        trim.block((x+s*.292,2.771,-.802),(.214,.121,.055),"visor",.018,rotation(-13))
        trim.tube([(x+s*.556,2.504,.021),(x+s*.592,2.659,.023),
                   (x+s*.428,2.658,.311),(x+s*.387,2.498,.352)],.027,"steel",7)
    for u,v in circle(18):
        trim.pipe((x+.623*u,2.507,z+.623*v),(x+.623*u,2.544,z+.623*v),.021,"steel",n=6)
    return m


def patrol_kit(m):
    """Twin rear cases, roof lamps and a tow cable."""
    d=m.detail
    tilt=rotation(11)
    for s in SIDES:
        x=s*.41
        m.rounded((x,1.783,2.309),(.729,.408,.539),"armor",.058,tilt,top="panel")
        for dx in (-.229,.229):
            m.block((x+dx,1.796,2.32),(.072,.424,.541),"web",.021,tilt)
            d.rounded((x+dx,1.792,2.595),(.108,.114,.034),"steel",.01,tilt)
        d.tube([(x-.127,1.956,2.259),(x-.119,2.066,2.279),
                (x+.119,2.066,2.279),(x+.127,1.956,2.259)],.023,"alloy",7)
        d.tube([(s*.84,1.58,2.171),(s*.84,1.58,2.621),(s*.742,1.58,2.692),
                (s*.072,1.58,2.692),(s*.072,1.58,2.161)],.034,"steel",8)
        m.rounded((s*.742,2.137,-.938),(.419,.152,.244),"alloy",.031,side={(1,0):"lamp"})
        d.tube([(s*.502,2.083,-.991),(s*.502,2.207,-1.037),(s*.554,2.241,-1.063),
                (s*.888,2.241,-1.063),(s*.945,2.191,-1.055),(s*.945,2.067,-1.011)],.023,"steel",7)
        # The fairlead and tow cable sit ahead of the radiator.
        d.pipe((s*.497,.987,-2.696),(s*.497,1.199,-2.696),.058,"steel",n=9)
        d.bar((s*.527,.859,-2.548),(s*.527,1.145,-2.713),.082,.077,"alloy")
    m.rounded((0,1.078,-2.615),(1.036,.255,.167),"trim",.034)
    for y in (.991,1.167):
        d.pipe((-.462,y,-2.69),(.462,y,-2.69),.043,"steel",n=10)
    coil = 3*circle(16)+[(1,0)]
    d.tube([(.383*u,1.074+.076*v,-2.724-.0024*i) for i,(u,v) in enumerate(coil)],.022,"rope",7)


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


def hauler():
    m = FieldModel("Hauler")
    wheels(m,(-2.736,1.556,3.019),1.035,.57,.437)
    m.block((0,.786,.038),(1.388,.382,7.927),"coal",.096)
    fender(m,1.202,-4.04,-1.477,-2.736,.608,1.414,.741,"dust")
    # The sill steps in to the glazing, then back out under the rolled roof.
    m.hull([(1.411,2.4,2.573,.13,0,-2.756),(1.981,2.452,2.621,.14,0,-2.762),
            (2.026,2.34,2.531,.145,0,-2.779),(2.704,2.241,2.25,.15,0,-2.679),
            (2.764,2.374,2.312,.15,0,-2.658)],"hull","armor",
           {(2,i):"glass" if i in (0,2,6) else "trim" for i in range(8)})
    m.rounded((0,2.813,-2.658),(2.424,.139,2.347),"armor",.036,cut=.145,top="panel")
    m.block((0,2.903,-2.979),(2.246,.058,.599),"team",.025)
    m.pipe((-.436,2.871,-2.134),(-.436,2.97,-2.134),.392,"armor",cap="hull",n=14)
    m.rounded((0,1.567,-4.063),(1.437,.685,.153),"trim",.042,cut=.063,side={(1,0):"grille"})
    m.rounded((0,.947,-4.111),(2.493,.31,.278),"alloy",.044,cut=.098)
    m.bar((0,1.98,-4.069),(0,2.757,-3.799),.078,.098,"trim")
    lights(m,.956,1.334,-4.081)
    for s in SIDES:
        for sill,roof in ((-3.89,-3.636),(-2.016,-2.016),(-1.688,-1.704)):
            m.bar((s*1.192,1.971,sill),(s*1.146,2.761,roof),.108,.106,"armor")
        m.block((1.224*s,1.67,-2.761),(.061,.55,1.772),"panel")
        m.block((1.263*s,1.741,-2.806),(.03,.274,1.623),"team")
        m.block((s*1.294,1.89,-2.176),(.042,.068,.261),"trim")
        m.bar((s*1.151,2.647,-3.651),(s*1.416,2.552,-3.771),.036,.036,"alloy")
        m.block((s*1.416,2.314,-3.771),(.134,.494,.12),"trim",.03)
        for y in (.524,.799):
            m.block((s*1.105,y,-1.739),(.446,.074,.433),"steel",top="vent")
        m.block((s*.972,.815,-.079),(.574,.596,1.811),"armor",.083,front="dust")
        for z in (-.687,.511):
            m.block((s*.973,.814,z),(.589,.643,.097),"alloy")
        m.bar((s*.125,2.012,-4.084),(s*.637,2.272,-4.004),.031,.038,"coal")
    m.pipe((.981,1.119,-1.365),(.981,3.071,-1.365),.087,"coal",cap="night")
    m.pipe((.981,1.463,-1.365),(.981,2.652,-1.365),.129,"alloy")
    canvas_bed(m)
    cab_detail(m)
    return m


def truck_gate(m):
    """Both beds meet the lift at the same sill. Leave travel above the rear tyres."""
    deck = 1.364
    m.block((0,1.133,1.45),(1.56,.34,5.34),"coal")
    m.block((0,deck-.042,1.472),(2.486,.04,5.384),"dust",.04,top="trim")
    m.block((0,1.213,-.185),(2.42,.184,2.01),"dust",.04)
    m.block((0,1.185,3.935),(2.44,.243,.44),"dust",.035)
    m.rounded((0,.995,4.103),(2.414,.205,.237),"trim",.028)

    # The lift also instances this panel as its deck and arms. Taper the
    # leading edge down to the hinge and keep both faces inside 2.453 x .602 x .103.
    hinge = deck+.001
    gate = m.joint("Gate",(0,hinge,4.171))
    gate.hull([(hinge+.009,2.453,.043,0,0,4.1875),
               (hinge+.16,2.453,.074,0,0,4.172),
               (hinge+.611,2.453,.074,0,0,4.172)],"armor",side={(1,0):"panel",(1,2):"panel"})
    gate.block((0,1.739,4.214),(1.15,.159,.017),"hazard")
    for s in SIDES:
        # Stagger the board ends. The steel skid paths continue onto the open gate.
        for i,x in enumerate((.135,.405,.675,1.114)):
            offset = .312*s*(-1)**i
            ends = (-1.19,.56+offset,2.34+offset,4.09)
            for a,b in zip(ends,ends[1:]):
                m.block((s*x,deck-.013,(a+b)/2),(.259,.026,b-a-.009),"plank")
        x = s*.897
        m.block((x,deck-.013,1.45),(.174,.026,5.338),"steel")
        gate.hull([(hinge+.009,.174,.009,0,x,4.165),
                   (hinge+.16,.174,.022,0,x,4.1305),
                   (hinge+.611,.174,.022,0,x,4.1305)],"steel")
        gate.block((s*.405,1.748,4.133),(.083,.368,.021),"armor")
        gate.block((s*.87,1.86,4.214),(.24,.055,.017),"alloy")
        m.detail.pipe((s*.53,hinge,4.171),(s*.764,hinge,4.171),.028,"steel",n=8)
        m.block((s*1.038,.808,3.751),(.52,.841,.072),"rubber")
        m.block((s*.95,1,4.228),(.373,.143,.062),"red",.019)
    return deck


def canvas_bed(m):
    deck = truck_gate(m)
    rows, gaps = freight(m,deck,("cargo","olive"))
    canopy = m.joint("Canopy",(0,1.96,-1.174))
    ties = m.joint("Canopy_Detail",canopy.pivot)
    bow = m.joint("Bow_Detail",(0,2.904,4.123))
    hoops = (canopy.pivot.z,*gaps,bow.pivot.z)
    m.block((0,1.986,-1.159),(2.359,1.268,.065),"armor",.03)
    m.block((0,2.697,-1.159),(2.345,.16,.065),"louver")
    # The front curtain closes the tilt above the headboard.
    m.hull([(2.77,2.345,.073,0,0,-1.159),(2.839,2.331,.073,0,0,-1.159),(3.115,1.551,.073,0,0,-1.159),
            (3.196,.242,.073,0,0,-1.159)],"canvas")
    for s in SIDES:
        m.block((s*1.207,1.673,1.474),(.117,.619,5.355),"armor",.021)
        m.block((s*1.26,1.953,1.474),(.06,.093,5.356),"hull")
        for z in hoops:
            m.block((s*1.263,1.661,z),(.073,.741,.089),"dust")
        for a,b,z in zip(hoops,hoops[1:],rows):
            m.block((s*1.272,1.644,(a+b)/2),(.019,.44,b-a-.117),"panel")
            # Only the cloth and lacing gather. The cleat stays on the drop side.
            m.detail.tube([(s*1.272,1.747,z-.074),(s*1.323,1.709,z-.074),
                           (s*1.323,1.709,z+.074),(s*1.272,1.747,z+.074)],.02,"alloy",4)
            canopy.bar((s*1.243,2.154,z),(s*1.298,1.717,z),.032,.083,"web")
            ties.block((s*1.274,2.028,z),(.043,.059,.107),"steel")
            ties.tube([(s*1.276,2.044,z),(s*1.304,1.939,z+.144),(s*1.316,1.711,z+.067),
                       (s*1.309,1.679,z-.068),(s*1.299,1.94,z-.144),(s*1.276,2.044,z)],.014,"rope",5)

    # Form each bay over its two supports. The swatch runs from the hem
    # to the ridge on both slopes, independent of the number of subdivisions.
    half = [(1.225,1.965,1),(1.225,2.682,.705),(1.186,2.949,.607),
            (.994,3.147,.49),(.558,3.194,.32),(0,3.219,.091)]
    profile = [(-x,y,v) for x,y,v in half[:-1]] + half[::-1]
    for z in hoops:
        m.tube([(x*.968,y-.048,z-.023) for x,y,_ in profile],.026,"alloy",4,False)
    n = len(profile)
    for j,(a,b) in enumerate(zip(hoops,hoops[1:])):
        for side,steps in ((-1,2),(1,4)):
            for k in range(steps+1):
                t = k/steps
                dip = sin(pi*t)
                start = len(canopy.verts)
                for x,y,_ in profile:
                    u = x*(1+.012*dip+.005*side)
                    canopy.verts.append((u,y-.045*dip+.006*side,a+(b-a)*t))
                if k==0:
                    continue
                tile = "team" if j==1 and t<=.5 else "canvas"
                for i in range(n-1):
                    p = start+i
                    v,w = profile[i][2],profile[i+1][2]
                    uv = ((t-1/steps,v),(t,v),(t,w),(t-1/steps,w))
                    canopy.smooth.append(len(canopy.faces))
                    canopy.face((p-n,p,p+1,p+1-n)[::side],tile,uv[::side])

    # Suspend the roll below the hoops so it clears each one on the way in.
    _,y,z = bow.pivot
    bow.pipe((-.936,y,z),(.936,y,z),.072,"canvasroll",n=12)
    for s in SIDES:
        x = s*.758
        ties.block((x,3.037,z),(.077,.269,.026),"web")
        bow.pipe((x-.043,y,z),(x+.043,y,z),.081,"web",n=10)


def freight(m, deck, lids):
    """The lift copies this whole mesh. Keep the runners, lids and bands on the load."""
    load = m.joint("Freight",(0,deck,1.494))
    rows = tuple(-.467+i*1.281 for i in range(4))
    for x in (-.56,.56):
        for i,z in enumerate(rows):
            load.block((x,deck+.13,z),(1.091,.058,1.196),"plank")
            load.block((x,1.986,z),(1.052,.93,1.145),"crate",.034,top="cargo")
            load.block((x,2.454,z),(.566,.034,.966),lids[i%2])
            load.block((x,2.474,z+.169),(.253,.012,.171),"cream")
            load.block((x,2.462,z-.497),(.206,.036,.086),"steel")
            for u in (x-.337,x+.337):
                load.block((u,deck+.051,z),(.163,.102,1.173),"wood")
                load.block((u,1.971,z),(.086,1.01,1.19),"web")
    return rows, tuple((a+b)/2 for a,b in zip(rows,rows[1:]))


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


def running_gear(m, pivots, edge, segments, pitch, height, *, wheel_face=None):
    """The static tyre silhouette survives at any zoom. Only the close-up hubs
    and the two runs of shoes need movable meshes, not one object per pad."""
    if wheel_face is None:
        back,face,stud = edge-.012,edge+.026,edge+.052
        rim,taper,bolt_circle = "alloy",1,.67
    else:
        # Seat the bevel in the fixed pressing and leave the axle cap proud.
        back,face,stud = wheel_face-.004,wheel_face+.014,wheel_face+.030
        rim,taper,bolt_circle = "steel",.91,.75
    for i,(y,z,r) in enumerate(pivots):
        hub = m.joint(f"Roll{i}_Detail",(0,y,z))
        for s in SIDES:
            hub.pipe((s*back,y,z),(s*face,y,z),r,rim,tip=taper*r,cap="hub",n=14)
            for a,b in circle(6):
                v,w = y+r*a*bolt_circle,z+r*b*bolt_circle
                hub.pipe((s*(face-.003),v,w),(s*stud,v,w),.028,"steel",n=5)
            if wheel_face is None:
                hub.block((s*(edge+.034),y+.32*r,z),(.026,.4*r,.046),"cream")
            else:
                # Stagger the paint marks between studs, out near the moving rim.
                turn = rotation(150+60*i)
                mark = Vector((s*(face+.003),y,z))+turn @ Vector((0,.63*r,0))
                hub.block(mark,(.008,.48*r,.21*r),"cream",rot=turn)
    for s,side in zip(SIDES,"LR"):
        belt = m.joint("Belt"+side+"_Detail",(edge*s,height,0))
        for j in range(segments):
            z = pitch*(j-(segments-1)*.5)
            belt.block((edge*s,height,z),(.098,.138,pitch*.68),"rim",.019)
            belt.block(((edge+.045)*s,height,z),(.054,.055,.09),"alloy")


def digger_cab(frame,m):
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
    # Raked windscreen. Sill and header locate both the seals and the uprights.
    sill,head,post = 2.205,3.291,.61
    front,back,rake = -1.684,.159,.148
    m.hull([(y,2*post-.027,back-z,.071,-.764,(back+z)/2) for y,z in ((sill,front),(head,front+rake))],
           "trim",side={(0,i):"glass" for i in (0,2,6)})
    for s in SIDES:
        x = -.764+s*post
        for z,lean in ((front+.055,rake),(-.539,0),(back-.064,0)):
            m.bar((x,sill,z),(x,head,z+lean),.096,.109,"armor")
        m.block((x,2.235,-.761),(.103,.087,1.753),"armor")
    m.block((-.759,3.356,-.692),(1.398,.162,1.873),"hull",.086,top="panel")
    m.block((-1.419,1.902,-1.067),(.042,.464,.973),"panel",.024)
    m.block((-1.456,2.009,-.688),(.046,.064,.185),"trim")
    m.block((-1.443,1.354,-1.063),(.151,.057,.958),"steel",.021,top="vent")
    for z in (-1.494,-.642):
        m.block((-1.435,1.511,z),(.053,.311,.062),"alloy")
    m.block((-.76,3.24,-1.553),(1.27,.062,.065),"armor")
    for z in (-1.18,-.812,-.444):
        m.block((1.447,1.921,z),(.041,.401,.237),"vent")
    for x in (-1.209,-.367):
        m.block((x,3.371,-1.645),(.281,.149,.119),"trim",.028,front="lamp")
    m.block((-.759,3.451,-.982),(1.23,.064,.623),"team")
    m.block((1.144,1.953,-.667),(.59,.639,1.731),"panel",.064,top="vent")
    m.pipe((1.099,2.245,.499),(1.099,2.986,.499),.092,"coal",cap="night")
    m.pipe((-1.19,3.426,.016),(-1.19,3.493,.016),.121,"trim")
    m.pipe((-1.19,3.493,.016),(-1.19,3.653,.016),.099,"amber",cap="lamp")
    for z in (-1.375,-.158):
        m.pipe((1.385,2.117,z),(1.385,2.82,z),.027,"alloy",n=6)
    m.pipe((1.385,2.82,-1.375),(1.385,2.82,-.158),.026,"alloy",n=6)
    d = frame.joint("Cab_Detail",m.pivot)
    for s in SIDES:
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
            (-1.5,3.2,-.539),(-1.404,3.2,-.539)],.022,"hazard")
    d.tube([(-1.376,3.32,-1.459),(-1.679,3.268,-1.561),(-1.67,2.95,-1.656)],.022,"trim")
    d.rounded((-1.67,2.976,-1.66),(.173,.309,.076),"coal",.032,rotation(0,-23))
    d.rounded((-1.687,2.976,-1.626),(.148,.277,.02),"visor",.009,rotation(0,-23))
    d.pipe((-1.315,2.076,-1.682),(-1.315,2.076,-1.746),.044,"trim")
    d.bar((-1.315,2.076,-1.738),(-.558,2.762,-1.638),.033,.036,"coal")
    d.bar((-.767,2.391,-1.683),(-.341,3.145,-1.581),.029,.039,"trim")
    for z in (-1.368,-1.115,-.862,-.609,-.356,-.103):
        d.rounded((1.15,2.281,z),(.484,.046,.073),"armor",.014,rotation(-16))
    d.lathe((1.099,2.414,.499),(1.099,2.95,.499),
            ((0,.143),(.08,.165),(.83,.165),(.89,.126),(1,.124)),"alloy",n=12)
    d.tube([(1.099,2.94,.499),(1.099,3.02,.499),(1.099,3.083,.553),
            (1.099,3.105,.699)],.091,"coal",10)
    return d


def mole(cabin=digger_cab,straight=False):
    frame = FieldModel("Mole")
    frame.block((0,.626,0),(2.279,.653,3.495),"alloy",.18)
    segments,pitch = 16,.231
    rollers = [(.58,j*.602,.472) if abs(j)==3 else (.38,j*.602,.289) for j in range(-3,4)]
    for s in SIDES:
        x = s*1.127
        frame.block((x,.588,0),(.537,.982,3.654),"coal",.053)
        for y,z,r in rollers:
            frame.pipe((s*.816,y,z),(s*1.463,y,z),r,"tire",cap="alloy",n=14)
            frame.pipe((s*1.46,y,z),(s*1.488,y,z),r*.786,"dust",cap="hub",n=14)
        for j in range(segments):
            z = (j-(segments-1)*.5)*pitch
            for y in (.073,1.087):
                frame.block((x,y,z),(.788,.146,.211),"tire")
            frame.block((x,1.17,z),(.776,.041,.055),"alloy")
        for end in SIDES:
            for a in range(-75,76,25):
                frame.block((x,.58+.499*sin(radians(a)),end*(1.832+.499*cos(radians(a)))),
                            (.783,.204,.129),"tire",rot=rotation(-a*end))
    running_gear(frame,[(y,z,.235) for y,z,_ in rollers],1.509,segments,pitch,.104)
    # The turntable clears the upper shoes on both track runs.
    frame.pipe((0,.921,0),(0,1.223,0),.708,"alloy",n=18)
    frame.pipe((0,1.204,0),(0,1.339,0),1.067,"trim",cap="alloy",n=22)
    frame.detail.pipe((0,1.243,0),(0,1.287,0),1.089,"steel",n=32)
    y,z,_ = rollers[-1]
    for s in SIDES:
        for a in range(0,360,30):
            frame.detail.block((s*1.49,y+.5*sin(radians(a)),z+.5*cos(radians(a))),
                               (.04,.09,.09),"alloy",rot=rotation(-a))
    m = frame.joint("Cab",(0,1.313,0))
    d = cabin(frame,m)

    # The heel, knuckle and wrist define FleetView's two links. Each spine
    # carries its own cylinder mounts, including the moving end of the reach ram.
    def point(y,z):
        return Vector((offset_x,y,z))

    def across(x):
        return Vector((x,0,0))

    offset_x,shoulder_y,saddle_y,horn_z = (
        (-.427,3.033,3.518,-4.90) if straight else (.381,3.762,4.642,-5.13))
    pivot = point(1.94,-1.147)
    tip = point(3.85,-5.05)
    wrist = point(1.215,-6.653)
    down = wrist-tip
    lift,shoulder = point(1.767,-1.672),point(shoulder_y,-3.347)
    saddle,horn = point(saddle_y,-2.9),point(4.51,horn_z)
    clevis,ear = point(3.635,-6.057),point(1.261,-7.211)
    if straight:
        # Taper the heel clear of the deck at full extension.
        sections = ((.432,.464),(.424,.493),(.56,.486),(.665,.464),
                    (.656,.456),(.581,.425),(.479,.387),(.391,.344))
        stations = [(pivot.y+(tip.y-pivot.y)*i/7,pivot.z+(tip.z-pivot.z)*i/7,h,w)
                    for i,(h,w) in enumerate(sections)]
    else:
        stations = ((pivot.y,pivot.z,.45,.4),(2.465,-1.56,.78,.472),(3.718,-2.55,.91,.478),
                    (4.005,-2.929,.805,.472),(4.025,-3.28,.704,.46),
                    (3.978,-3.755,.632,.446),(3.925,-4.2,.542,.418),(tip.y,tip.z,.36,.336))
    arm = frame.joint("Boom",pivot)
    stick = frame.joint("Stick",tip)
    bucket = frame.joint("Bucket",wrist)
    upper = frame.joint("Boom_Detail",pivot)
    lower = frame.joint("Stick_Detail",tip)
    arm.hull([(-z,w,h,.04,0,y) for y,z,h,w in stations],"hull",rot=rotation(-90),origin=point(0,0),
             side={(j,k):tile for j,tile in ((4,"hazard"),(5,"team")) for k in (2,6)})
    rake = Vector((0,1,0)).rotation_difference(down)
    stick.hull([(.475,.342,.313,.038,0,.084),(.758,.364,.514,.046,0,0),
                (1.95,.321,.431,.045,0,0),(down.length,.246,.27,.032,0,0)],"hull",rot=rake,origin=tip)

    # Hoses feed the two rotating collars. Both halves meet the same ring
    # through the full swing without spanning two independently animated links.
    def pin(part,detail,p,width,r):
        end = across(width)
        part.pipe(p-end,p+end,r,"armor",cap="alloy",n=12)
        end = across(width+.024)
        part.pipe(p-end,p+end,r*.61,"alloy",cap="steel",n=10)
        if not detail:
            return
        for s in SIDES:
            detail.lathe(p+across(s*(width-.006)),p+across(s*(width+.021)),
                         ((0,r*.92),(.6,r*.92),(1,r*.78)),"steel",12,top="coal")
            for u,v in circle(6):
                a = p+across(s*(width+.02))+Vector((0,u*r*.445,v*r*.445))
                detail.pipe(a,a+across(s*.02),.018,"trim",n=6)

    collar = .326
    pin(m,d,pivot,collar,.235)
    pin(arm,upper,tip,collar,.218)
    pin(stick,None,wrist,.286,.134)
    heel = max(w for _,_,_,w in stations[:2])/2+.05
    y,z,h,_ = min(stations,key=lambda row: abs(row[1]-saddle.z))
    foot = point(y+h/2-.107,z)
    for s in SIDES:
        side = across(s*heel)
        m.bar(pivot+side,point(1.614,-1.072)+side,.07,.38,"armor",.017)
        # Put the load-bearing webs on the silhouette, outside the rod travel.
        side = across(s*.239)
        stick.hull([(0,.079,.327,.016,side.x,0),(.41,.079,.36,.016,side.x,.04),
                    (.85,.079,.29,.016,s*.173,0)],"armor",rot=rake,origin=tip)
        stick.bar(tip+side,horn+side,.079,.238,"hull",.016)
        v = across(s*.152)
        arm.bar(saddle+v,foot+v,.076,.31,"armor",.015)
        stick.bar(clevis+v,tip+down*.16+v,.076,.249,"armor",.016)
        lower.bar(clevis+v,tip+down*.33+v,.067,.119,"hull",.014)
        a = lift+across(s*.354)
        d.bar(a+Vector((0,-.025,.031)),a+Vector((0,-.181,.092)),.162,.117,"armor",.022)

        side = across(s*(collar-.014))
        d.tube([point(1.631,-.576)+side,point(1.86,-.601)+side,
                point(2.005,-.708)+side,pivot+side+Vector((0,.058,.192))],.03,"rubber")
        line = [point(y+h/2+.01,z)+across(s*(w/2+.032)) for y,z,h,w in stations[1:-1]]
        port = tip+side+Vector((0,.096,.157))
        bend = line[-1].lerp(port,.52)+across(s*.04)
        upper.tube([pivot+side+Vector((0,.181,-.087)),pivot+side+Vector((0,.332,-.128)),
                    *line,bend,port],.026,"rubber")
        for clip in line[1::2]:
            upper.block(clip,(.115,.103,.073),"steel",.014)
        lower.tube([tip+side+Vector((0,-.036,-.183)),tip+side+Vector((0,-.058,-.382)),
                    clevis+across(s*.256)+Vector((0,.028,.29)),clevis+across(s*.196)],.026,"rubber")

    # Each end of a cylinder follows its own link. Only the eyes cross the
    # cheeks; the slimmer hard line runs on the barrel, not on the stick.
    def hydraulic(name,start,end,length,rod_length,offsets=(0,),pins=(.2,.2)):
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
            for part,p,width in ((barrel,a,pins[0]),(rod,b,pins[1])):
                part.pipe(p-across(.074),p+across(.074),.123,"alloy",n=10)
                part.pipe(p-across(width),p+across(width),.063,"steel",n=8)
            if not x:
                top = Vector((0,-axis.z,axis.y))
                barrel.tube([a+axis*(t*length)+top*r for t,r in
                             ((.139,.088),(.18,.136),(.811,.136),(.847,.088))],.017,"steel",5)

    hydraulic("Lift",lift,shoulder,1.635,1.47,(-.354,.354),(.096,.096))
    hydraulic("Reach",saddle,horn,1.55,1.665,pins=(.2,.291))
    hydraulic("Curl",clevis,ear,1.71,1.505)
    upper.pipe(shoulder-across(.274),shoulder+across(.274),.081,"steel")

    # One rolled shell from the hanger to the lip. Sweep the return face
    # back up inside the bucket so the dark throat has no gaps between bars.
    outer = ((1.216,-6.975),(.96,-7.04),(.708,-7.075),(.45,-6.995),
             (.278,-6.785),(.24,-6.54),(.24,-6.01))
    inner = ((.36,-6.01),(.36,-6.517),(.391,-6.734),(.519,-6.887),
             (.721,-6.953),(.942,-6.923),(1.216,-6.853))
    bucket.sweep([[(offset_x+x,y,z) for y,z in outer+inner] for x in (-.549,.549)],
                 "alloy",side={(0,i):"steel" if i<9 else "coal" for i in range(5,13)})
    bucket.block(point(1.123,-6.982),(1.119,.158,.194),"alloy",.035)
    wall = list(zip(map(Vector,outer),map(Vector,reversed(inner))))[1:5]
    rib = [a.lerp(b,-.32) for a,b in wall]+[a.lerp(b,.28) for a,b in reversed(wall)]
    outline = (*outer, (.675,-6.231),(1.215,-6.653))
    for s in SIDES:
        v = across(s*.146)
        lug = wrist+across(s*.228)
        bucket.bar(ear+v,lug,.107,.163,"alloy",.024)
        bucket.bar(ear+v,point(.785,-7.014)+v,.091,.151,"steel",.018)
        bucket.bar(lug,point(.991,-6.938)+across(s*.228),.101,.191,"alloy",.016)
        bucket.sweep([[(offset_x+s*x,y,z) for y,z in outline[::-s]] for x in (.647,.549)],
                     "dust","coal")
        bucket.rounded((offset_x+s*.622,.42,-6.117),(.067,.25,.31),"steel",.02,rotation(-12))
        bucket.sweep([[(offset_x+s*.45+x,y,z) for y,z in rib] for x in (-.048,.048)],"steel")
    bucket.rounded((offset_x,.303,-6.013),(1.31,.158,.149),"steel",.024)
    for i in range(5):
        x = offset_x+(i-2)*.273
        bucket.hull([(-.05,.147,.126,.022,0,0),(.084,.136,.116,.02,0,0),(.239,.063,.043,.012,0,0)],
                    "alloy","silver",{(1,j):"steel" for j in range(8)},rot=rotation(105),origin=(x,.315,-6.023))
    return frame


def treatment_bay(m):
    # Both bodies meet the same insulated floor and rear opening. The cab
    # and the roof over this compartment belong to each chassis.
    d = m.detail
    m.block((0,1.958,.316),(2.27,1.62,1.492),"cream",.045)
    m.block((0,1.208,1.849),(1.96,.032,1.626),"trim",top="steel")
    m.block((0,1.113,2.715),(2.117,.222,.106),"alloy",.019,top="silver")
    m.block((0,.985,2.61),(2.196,.422,.174),"alloy",.034)
    m.block((0,.826,2.713),(1.461,.098,.428),"steel",.023,top="hazard")
    for s in SIDES:
        m.block((s*1.05,1.983,1.9),(.17,1.584,1.684),"cream",.028)
        m.block((s*1.139,1.914,1.121),(.038,1.186,2.09),"team",.014)
        m.block((s*1.164,1.914,1.121),(1.957,1.053,.022),"cream",rot=rotation(0,-s*90),front="aid")
    patient_doors(m)

    # Keep the empty cot and cabinet silhouettes when the fittings drop out.
    m.block((-.711,1.921,1.823),(.489,1.42,1.342),"silver",.026)
    for i in range(4):
        y=1.403+i*.337
        d.block((-.711,y,2.512),(.438,.061,.302),"cream",.018,rotation(90))
        d.block((-.711,y+.053,2.551),(.244,.055,.039),"trim")
    d.tube([(.976,1.348,2.56),(.824,1.39,2.56),(.824,2.355,2.56),
            (.976,2.397,2.56)],.033,"amber",8)

    bed=.119
    m.rounded((bed,1.565,1.91),(.768,.151,1.51),"tarp",.061)
    m.rounded((bed,1.653,1.918),(.756,.093,1.495),"white",.036)
    d.rounded((bed,1.755,1.427),(.598,.14,.438),"cream",.055,rotation(8))
    for z in (1.726,2.398):
        d.block((bed,1.615,z),(.786,.106,.193),"web",.037,rotation(90))
        d.block((bed+.149,1.717,z),(.105,.031,.116),"silver")
    # Continuous side rails return across the foot, just inside the doors.
    left,right=bed-.389,bed+.389
    d.tube([(left,1.525,1.144),(left,1.525,2.609),(left+.046,1.604,2.697),
            (right-.046,1.604,2.697),(right,1.525,2.609),(right,1.525,1.144)],.036,"silver",8)
    for s in SIDES:
        x=bed+s*.356
        for z in (1.406,2.39):
            m.bar((x,1.245,z),(x,1.514,3.796-z),.053,.047,"steel")
            d.pipe((x-.035,1.295,z),(x+.035,1.295,z),.071,"tire",cap="steel",n=8)

    step=m.joint("Step_Detail",(0,.703,2.853))
    step.pipe((-.637,.703,2.853),(.637,.703,2.853),.052,"steel",n=10)
    # Tuck the tread just aft of the chassis. Its offset from the pivot
    # lowers the deployed step as the stowed rear face (+Z) turns up.
    tread_z=2.668
    for s in SIDES:
        d.block((s*.564,.79,2.853),(.092,.066,.093),"trim")
        step.bar((s*.564,.703,2.853),(s*.564,.532,tread_z),.063,.048,"steel")
    step.rounded((0,.472,tread_z),(1.214,.298,.061),"silver",.017,side={(1,4):"vent"})
    for y in (.438,.526):
        step.block((0,y,tread_z+.033),(1.068,.018,.013),"steel")
    step.block((0,.33,tread_z),(1.214,.058,.074),"amber")


def aid_roof(m,height):
    m.block((0,height+.012,1.12),(1.562,.031,1.947),"team",.023)
    m.block((0,height+.034,1.12),(1.421,.018,1.806),"cream",top="aid")


def ambulance():
    # Forward-control van. The short nose, windshield surround and insulated
    # roof are one continuous shell with the sides of the treatment bay.
    m=FieldModel("Ambulance")
    d=m.detail
    stations,track=AMBULANCE_AXLES
    wheels(m,stations,track,.462,.343)
    m.block((0,.652,.172),(1.221,.412,4.902),"coal",.084)
    fender(m,1.124,-2.334,-.43,stations[0],.493,1.381,.622,"cream")
    fender(m,1.124,-.43,2.576,stations[1],.493,1.2,.622,"cream")
    m.hull([(1.312,2.246,1.958,.097,0,-1.361),(1.489,2.246,1.956,.111,0,-1.36),
            (2.398,2.183,1.719,.162,0,-1.242),(2.686,2.261,1.596,.183,0,-1.18),
            (2.886,2.271,1.271,.168,0,-1.018)],"cream","cream",
           {(1,i):"glass" for i in (0,1,2,6,7)})
    m.block((0,1.157,-2.35),(1.186,.34,.053),"grille",.021)
    m.rounded((0,.794,-2.344),(2.264,.234,.201),"alloy",.039,cut=.079)
    m.block((0,1.419,-2.348),(2.031,.108,.039),"team")
    m.rounded((0,2.897,-1.352),(1.809,.129,.357),"alloy",.046)
    m.block((0,2.815,1.13),(2.29,.147,3.151),"cream",.052)
    aid_roof(m,2.889)
    lights(m,.864,1.166,-2.352)
    d.bar((0,1.483,-2.355),(0,2.413,-2.11),.047,.059,"trim")
    for j in range(4):
        d.block((0,1.041+j*.074,-2.381),(1.136,.019,.022),"steel")
    for s in SIDES:
        # Broad rear pillars and a continuous stripe join the short cab to the box.
        m.rounded((s*.619,3.017,-1.352),(.522,.177,.334),"team",.043)
        m.block((s*1.062,1.955,-.677),(.146,1.584,.516),"cream",.034)
        m.bar((s*1.037,1.487,-2.296),(s*.972,2.414,-2.069),.092,.082,"cream",.016)
        m.block((s*1.128,1.417,-1.313),(.045,.119,1.789),"team")
        m.block((s*.91,.98,2.72),(.32,.16,.08),"red")
        d.block((s*.91,.98,2.768),(.15,.12,.026),"amber")
        d.block((s*1.142,1.611,-.822),(.052,.069,.186),"trim")
        d.bar((s*1.047,1.971,-1.914),(s*1.244,1.874,-2.071),.042,.047,"alloy")
        d.rounded((s*1.249,1.816,-2.081),(.147,.296,.092),"trim",.031)
        d.block((s*1.249,1.816,-2.032),(.121,.256,.017),"glass")
        d.bar((s*.123,1.484,-2.357),(s*.633,1.725,-2.311),.022,.034,"coal")
        d.bar((s*.321,1.617,-2.336),(s*.858,1.812,-2.285),.024,.031,"trim")
        d.rounded((s*1.143,.962,.224),(.043,.561,.816),"cream",.016)
        d.block((s*1.168,1.163,.217),(.041,.048,.237),"trim")
        d.block((s*1.135,1.235,1.116),(.036,.059,3.119),"alloy")
        d.block((s*.945,2.765,1.111),(.425,.11,3.163),"alloy",.029)
        for z in (-.331,2.573):
            d.block((s*1.141,2.73,z),(.052,.086,.19),"amber" if z<0 else "red")
        for z in (.17,2.031):
            d.block((s*.873,2.889,z),(.131,.078,.571),"steel",.032,top="vent")
        for z in stations:
            d.block((s*.927,.362,z+.639),(.361,.391,.039),"rubber")
            d.block((s*1.135,1.097,z-.594),(.043,.043,.14),"amber" if z<0 else "red")
    treatment_bay(m)
    return m


def patient_doors(m):
    d=m.detail
    # Recessed stops overlap the door skins, leaving room for the hinge
    # straps to turn past the jambs even on the extra travel of a wreck.
    m.block((0,2.787,2.72),(2.223,.115,.094),"cream",.023)
    m.block((0,2.755,2.756),(1.877,.058,.042),"rubber")
    d.block((0,2.683,2.683),(.965,.137,.104),"trim")
    d.block((0,2.667,2.742),(.893,.075,.027),"lamp")
    for s,side in zip(SIDES,"LR"):
        m.block((s*1.018,1.94,2.713),(.204,1.68,.105),"cream",.016)
        m.block((s*.934,1.954,2.756),(.075,1.551,.042),"rubber")
        door = m.joint("Door"+side,(s*.969,1.894,2.84))
        door.rounded((s*.485,1.94,2.84),(.962,1.744,.095),"cream",.027)
        door.rounded((s*.478,2.323,2.84),(.716,.522,.157),"rubber",.037,
                     side={(1,0):"visor",(1,4):"glass"})
        door.block((s*.483,1.663,2.84),(.924,.168,.119),"team")
        door.block((s*.471,1.326,2.79),(.765,.349,.031),"steel",.014)
        door.tube([(s*.214,1.906,2.805),(s*.248,1.906,2.722),
                   (s*.683,1.906,2.722),(s*.717,1.906,2.805)],.027,"silver",7)
        door.block((s*.142,1.892,2.892),(.137,.256,.032),"trim",.012)
        door.tube([(s*.142,1.789,2.898),(s*.142,1.814,2.946),
                   (s*.142,1.97,2.946),(s*.142,1.995,2.898)],.0275,"silver",7)
        for y in (1.239,2.62):
            door.block((s*.88,y,2.886),(.171,.127,.034),"alloy")
            door.pipe((s*.969,y-.111,2.84),(s*.969,y+.111,2.84),.048,"steel",n=8)
            m.block((s*1.01,y+.093,2.762),(.107,.052,.056),"alloy")


def crane(m):
    # A stowed knuckle boom. The hanging block and hook stay clear of the rear bench.
    m.pipe((0,1.338,.1),(0,1.56,.1),.478,"trim",cap="steel",n=14)
    m.pipe((0,1.544,.1),(0,1.883,.1),.362,"amber",.325,cap="alloy",n=12)
    ankle,elbow,head=Vector((0,1.853,.1)),Vector((0,3.529,.733)),Vector((0,3.198,2.569))
    m.bar(ankle,elbow,.464,.482,"amber",.058)
    m.bar(elbow,elbow.lerp(head,.731),.41,.398,"amber",.054)
    m.bar(elbow.lerp(head,.646),head,.269,.269,"steel",.024)
    m.bar(elbow.lerp(head,.592),elbow.lerp(head,.726),.447,.441,"trim",.034)
    m.bar(elbow.lerp(head,.177),elbow.lerp(head,.537),.421,.221,"hazard")
    # Through pins tie the paired lift rams into the column and the jib.
    heel,eye=Vector((0,1.698,.411)),Vector((0,3.267,1.343))
    for pt in (heel,eye):
        m.block(pt+Vector((0,.046,-.066)),(.378,.225,.213),"amber",.032)
    for pt,r,span in ((ankle,.225,.261),(elbow,.268,.261),(head,.187,.261),
                      (heel,.098,.302),(eye,.076,.302)):
        pin=Vector((span,0,0))
        m.pipe(pt-pin,pt+pin,r,"amber",n=10)
        for s in SIDES:
            end=pt+s*pin
            m.detail.pipe(end,end+Vector((s*.032,0,0)),r*.71,"trim",cap="steel",n=8)
    for s in SIDES:
        offset=Vector((s*.238,0,0))
        sleeve=heel.lerp(eye,.42)+offset
        m.pipe(heel+offset,sleeve,.077,"alloy",n=8)
        m.pipe(sleeve,eye+offset,.043,"silver",n=8)
        m.detail.tube([(s*.245,1.758,.092),(s*.293,2.209,.152),(s*.29,3.416,.57),
                       (s*.286,3.719,.813),(s*.207,3.701,1.189),(s*.204,3.53,1.753)],.024,"rubber")
        m.pipe((s*.086,3.197,2.558),(s*.086,2.716,2.558),.023,"coal",n=6)
    m.rounded((0,2.736,2.558),(.331,.248,.206),"hazard",.038)
    m.tube([(0,2.679,2.549),(0,2.518,2.639),(0,2.413,2.607),
            (0,2.39,2.467),(0,2.46,2.401),(0,2.535,2.403)],.043,"alloy",7)


def recovery_cab(m):
    # A separate cab behind a narrow bonnet, on two full-length frame rails.
    # The rear axle is exposed under the deck, clear of the folding bench.
    d=m.detail
    wheels(m,*WORKSHOP_AXLES,.547,.397)
    m.rounded((0,.854,-2.764),(2.286,.235,.241),"steel",.046)
    # Drop the rear crossmember below the chest, between the lamp clusters.
    m.block((0,.809,2.612),(2.163,.214,.145),"alloy",.029)
    m.block((0,.809,2.689),(.784,.129,.034),"hazard")
    m.hull([(.87,.852,1.277,.108,0,-2.119),(1.105,1.051,1.277,.108,0,-2.119),
            (1.259,1.462,1.277,.108,0,-2.119),(1.594,1.446,1.289,.126,0,-2.125),
            (1.768,1.235,1.196,.153,0,-2.078)],"hull","panel")
    m.rounded((0,1.289,-2.789),(1.192,.625,.127),"trim",.044,side={(1,0):"grille"})
    for j in range(-5,6):
        d.block((j*.089,1.286,-2.862),(.03,.513,.023),"steel")
    # The bottom of the cab steps back from the rising front tyres.
    m.hull([(.821,2.012,.906,.069,0,-.891),(1.181,2.012,.906,.069,0,-.891),
            (1.321,2.012,1.201,.069,0,-1.031),(1.727,2.012,1.201,.069,0,-1.031)],
           "armor","hull")
    m.hull([(1.657,1.981,1.196,.084,0,-1.032),(2.538,1.861,1.069,.097,0,-.973)],
           "glass","trim")
    m.rounded((0,2.549,-1.061),(2.137,.167,1.382),"hull",.061)
    m.bar((0,1.701,-1.642),(0,2.497,-1.532),.064,.057,"hull")
    m.block((0,2.083,-.443),(1.898,.923,.083),"hull",.022)
    m.block((0,2.137,-.393),(1.422,.518,.032),"glass",.014)
    m.pipe((0,2.617,-1.251),(0,2.693,-1.251),.153,"trim",n=12)
    m.lathe((0,2.685,-1.251),(0,2.865,-1.251),[(0,.137),(.84,.127),(1,.103)],"amber",12)
    # Short crossmembers carry the steps and the tanks outside the rails.
    m.block((0,.793,-.793),(1.848,.148,.643),"trim")
    m.block((0,.921,.589),(1.663,.184,.583),"trim")
    for s in SIDES:
        x=s*.342
        m.block((x,.856,-.393),(.185,.394,4.71),"coal")
        m.block((x,.808,2.272),(.185,.305,.647),"coal")
        m.block((x,1.16,.742),(.165,.233,2.278),"alloy")
        m.rounded((s*.957,1.39,-2.148),(.489,.212,1.284),"armor",.046)
        m.bar((s*.956,1.286,-1.481),(s*.956,.608,-1.257),.468,.081,"dust")
        m.pipe((s*.925,1.225,-2.746),(s*.925,1.225,-2.867),.149,"trim",cap="lamp",n=14)
        m.block((s*.925,1.521,-2.573),(.336,.073,.176),"amber",.018)
        m.rounded((s*.725,1.555,-2.117),(.071,.212,.753),"trim",.019,
                  side={(1,2 if s>0 else 6):"louver"})
        m.bar((s*.935,1.679,-1.604),(s*.877,2.531,-1.497),.088,.077,"hull")
        m.block((s*.924,2.09,-.521),(.113,.856,.179),"hull")
        m.block((s*1.018,1.534,-1.011),(.048,.209,1.072),"team")
        m.rounded((s*.969,.681,-.793),(.463,.166,.834),"steel",.034,top="vent")
        m.pipe((s*.901,.808,.168),(s*.901,.808,1.007),.277,"alloy",cap="steel",n=12)
        for z in (.245,.825):
            m.pipe((s*.901,.808,z),(s*.901,.808,z+.069),.292,"trim",n=10)
        m.block((s*.91,.949,2.684),(.365,.245,.134),"trim")
        m.block((s*.91,.98,2.778),(.318,.145,.078),"red")
        m.block((s*.966,.61,2.54),(.471,.834,.046),"rubber")
        d.block((s*.91,.98,2.824),(.124,.111,.026),"amber")
        d.block((s*1.033,1.352,-.718),(.06,.054,.183),"alloy")
        d.tube([(s*.949,2.292,-1.387),(s*1.238,2.247,-1.487),
                (s*1.238,1.952,-1.487),(s*.959,1.836,-1.35)],.023,"alloy",6)
        d.rounded((s*1.239,2.087,-1.47),(.144,.309,.092),"trim",.018)
        d.block((s*1.239,2.087,-1.417),(.111,.269,.022),"glass")
        d.bar((s*.163,1.725,-1.641),(s*.767,1.923,-1.612),.024,.035,"trim")


def workshop():
    m=FieldModel("Workshop")
    recovery_cab(m)
    d=m.detail
    # End the high deck at the spares. The tool well drops between the wheels.
    m.rounded((0,1.317,.751),(2.377,.086,2.31),"steel",.032,top="plank")
    crane(m)
    m.block((0,1.151,-.096),(2.121,.202,.337),"trim")
    for s in SIDES:
        # Retracted jack and foot on each end of the crossbeam.
        x=s*1.057
        m.block((x,.91,-.096),(.218,.699,.254),"alloy",.026)
        m.pipe((x,.417,-.096),(x,.59,-.096),.08,"silver",n=8)
        m.block((x,.408,-.096),(.288,.087,.319),"hazard",.024)
        m.rounded((s*.851,1.687,.187),(.658,.68,1.046),"armor",.045,top="team")
        for j in range(3):
            y=1.481+.195*j
            m.block((s*1.181,y,.177),(.041,.169,.912),"panel")
            d.block((s*1.214,y+.039,.171),(.048,.048,.433),"trim")
        m.block((s*1.143,1.381,1.698),(.097,.134,1.851),"team")
        for z in (.911,1.962):
            d.tube([(s*1.109,1.36,z),(s*1.11,1.509,z+.043),
                    (s*1.11,1.509,z+.233),(s*1.109,1.36,z+.282)],.025,"steel")
        x=s*.548
        m.lathe((x,1.356,1.286),(x,1.737,1.286),[(0,.444),(.16,.521),(.82,.521),
                (.978,.456),(1,.321),(.774,.289)],"tire",14,top="hub")
        m.pipe((x,1.635,1.286),(x,1.71,1.286),.157,"rim",cap="steel",n=10)
        for z in (.982,1.59):
            m.block((x,1.559,z),(.869,.373,.067),"web")
            d.block((x,1.759,z),(.118,.036,.092),"steel")

    # A carry case and a strapped pair of bottles leave the blue shoulders visible.
    m.block((.851,2.126,.178),(.411,.203,.675),"red",.039)
    m.block((.851,2.228,.178),(.436,.05,.693),"trim",.03,top="red")
    d.tube([(.851,2.25,.046),(.851,2.326,.046),(.851,2.326,.31),(.851,2.25,.31)],.024,"alloy")
    for z,tile in ((.046,"olive"),(.326,"red")):
        m.lathe((-.85,2.02,z),(-.85,2.564,z),[(0,.125),(.84,.125),(.95,.082),(1,.052)],tile,8)
        d.pipe((-.85,2.56,z),(-.85,2.624,z),.047,"amber",n=6)
    m.block((-.85,2.321,.186),(.269,.071,.561),"web",.073)
    m.block((-.986,2.208,.186),(.047,.368,.41),"alloy")

    # Rear-facing cubbies. The short drawer bank leaves the right pocket
    # free for the vise as the bench closes.
    m.block((0,1.34,1.988),(1.369,.711,.204),"night")
    m.block((0,.999,2.358),(1.369,.088,.543),"steel")
    m.block((0,1.726,2.269),(2.16,.085,.829),"armor",.036,top="plank")
    m.block((.177,1.359,2.374),(.047,.644,.579),"alloy")
    for y,tile in ((1.215,"red"),(1.482,"panel")):
        m.block((-.277,y,2.321),(.796,.233,.468),tile,.018)
        d.block((-.277,y+.036,2.58),(.462,.054,.068),"steel")
    m.block((.449,1.159,2.308),(.439,.198,.441),"olive",.025,top="trim")
    d.block((.449,1.613,2.124),(.445,.071,.069),"lamp")
    hinge,z=1.04,2.754
    bench=m.joint("Gate",(0,hinge,z))
    # Above the chest lip when stowed, the bright outer edge is still
    # visible beyond the deck from the cab end when the bench is down.
    bench.block((0,hinge+.481,z),(1.294,.93,.078),"alloy")
    bench.block((0,hinge+.331,z-.05),(1.218,.514,.028),"plank")
    bench.block((0,hinge+.753,z-.05),(1.218,.33,.028),"silver")
    bench.block((0,hinge+.842,z+.052),(1.219,.124,.031),"hazard")
    bench.pipe((-.659,hinge,z),(.659,hinge,z),.058,"steel",n=8)
    for s in SIDES:
        m.block((s*.875,1.48,2.268),(.424,.408,.826),"armor",.027)
        m.block((s*.905,1.16,2.563),(.364,.25,.237),"armor")
        m.block((s*.703,hinge,z-.048),(.084,.176,.234),"alloy",.019)
        m.rounded((s*.918,1.949,2.247),(.314,.377,.702),"tarp",.05)
        m.block((s*.918,1.97,2.228),(.331,.38,.073),"web",.023)
        # Folded stays run along the underside, clipped at their feet.
        bench.block((s*.336,hinge+.269,z+.063),(.568,.068,.052),"steel")
        bench.block((s*.587,hinge+.269,z+.062),(.089,.097,.089),"trim")
        bench.block((s*.064,hinge+.269,z+.069),(.044,.156,.087),"rubber")
    bench.block((.451,hinge+.369,z-.112),(.214,.204,.103),"red",.021)
    for y in (.302,.436):
        bench.block((.451,hinge+y,z-.188),(.253,.055,.069),"steel")
    bench.pipe((.451,hinge+.457,z-.138),(.451,hinge+.548,z-.138),.032,"silver",n=6)
    return m


def tracks(m,rival=False,*,free=False):
    # Keep the belt pitch fixed. Space the axles independently of the shoe
    # joints so the six-wheel frames can have different lengths.
    short=free or m.name=="IFV"
    gauge,width=(1.255,.684) if short else (1.49,.84)
    if free:
        count,segments,radius=7,18,.411
    elif rival:
        count,segments,radius=(6,15,.377) if short else (6,18,.469)
    else:
        count,segments,radius=(5,16,.525) if short else (8,21,.411)
    pitch=.28
    spacing=segments/(count-1)
    end=segments*pitch*.5
    rise=radius-.411
    center=.59+rise
    arc=center-.06
    top=center+arc
    pivots=[(center if i in (0,count-1) else .5+rise,i*spacing*pitch-end,radius*.764)
            for i in range(count)]
    tyre_edge=gauge+width*.46
    # The skirt starts at 1.922 m. Recess the pressing and axle cap together
    # so even the rotating stud heads clear it without moving the shoes.
    skirted=not short and not rival
    wheel_face=tyre_edge+(.010 if skirted else .045)
    axle_cap=tyre_edge+(.040 if skirted else .080)
    running_gear(m,pivots,tyre_edge+.081,segments,pitch,.108,
                 wheel_face=None if short else wheel_face)
    for s in SIDES:
        x=gauge*s
        edge=tyre_edge*s
        m.block((x,center,0),(width*.64,top-.11,end*2+.12),"night")
        for y,z,_ in pivots:
            m.pipe((x,y,z),(edge,y,z),radius,"coal",cap="tire",n=16)
            m.pipe((edge,y,z),(s*wheel_face,y,z),radius*.86,"dust",cap="hub",n=16)
            m.pipe((s*(wheel_face-.005),y,z),(s*axle_cap,y,z),radius*.265,"armor",cap="steel",n=8)
        for j in range(segments):
            z=pitch*(j+.5)-end
            for y in (.06,top):
                m.block((x,y,z),(width,.12,.264),"tire")
                m.block((edge,y,z),(.092,.13,.16),"alloy")
        for sign in SIDES:
            for a in range(-75,76,30):
                p=(x,center+arc*sin(radians(a)),sign*(end+arc*cos(radians(a))))
                m.block(p,(width,arc*.51,.12),"tire",rot=rotation(-sign*a))
        if rival:
            # Open upper run with separate mud flaps at the ends.
            for sign in SIDES:
                m.block((x,top+.106,sign*(end+.149)),(width+.086,.081,.712),"dust",.039)
                m.block((x,top-.117,sign*(end+.542)),(width+.043,.48,.061),"rubber",rot=rotation(-sign*13))
            continue
        m.rounded((x,top+.12,0),(width+.09,.18,2*(end+arc+.1)),"dust",.042,top="hull")
        if free:
            for i,(_,z,_) in enumerate(pivots):
                m.rounded((edge+s*.06,1.19,z),(.159,.66,.816),"armor",.036,
                          side={(1,2 if s>0 else 6):"panel"})
                m.block((edge+s*.146,1.25,z),(.02,.24,.804),"team" if i in (2,3) else "hull")
                m.block((edge+s*.147,1.459,z),(.045,.058,.31),"alloy")
        if short:
            continue
        # Keep the top seam. End the rubber trim at the end axle so the
        # lower arc of each recessed wheel reads from the elevated camera.
        hem, seam = center, 1.503
        for i in range(4):
            z=(i-1.5)*1.66
            m.rounded((s*1.974,(hem+seam)*.5,z),(.104,seam-hem,1.639),"armor",.035,
                      side={(1,2 if s>0 else 6):"panel"})
            m.block((s*2.028,hem+.077,z),(.031,.154,1.611),"rubber")
            m.block((s*2.029,1.129,z),(.029,.299,1.618),"team" if i==1 else "hull")
            for dz in (-.513,.513):
                m.block((s*2.029,1.422,z+dz),(.038,.093,.24),"alloy")
                m.detail.block((s*2.055,1.417,z+dz),(.039,.055,.126),"steel")


def roof_hatch(m, x, y, z, r):
    m.pipe((x,y-.02,z),(x,y+.052,z),r,"trim",n=14)
    m.pipe((x,y+.051,z),(x,y+.12,z),r*.94,"armor",cap="panel",n=14)
    m.block((x,y+.144,z),(r,.058,.082),"steel")
    m.block((x,y+.134,z-r*.78),(r,.167,.165),"alloy",.026,front="glass")


def tank():
    m = FieldModel("Tank")
    tracks(m)
    m.hull([(.32,2.06,6.13,.3,0,0),(1.13,2.3,7.28,.29,0,0),
            (1.32,3.73,7.32,.39,0,0),(1.69,3.29,5.95,.38,0,.41)],
           "armor","hull",{(2,0):"hull",(0,0):"dust"})
    lamp_x,lamp_y,lamp_z = 1.34,1.443,-3.548
    lights(m,lamp_x,lamp_y,lamp_z)
    m.block((0,1.511,-3.113),(1.47,.033,.664),"team",.048,rotation(-18.7))
    m.pipe((0,1.67,-.18),(0,1.86,-.18),1.39,"trim",n=20)
    t = m.joint("Turret",(0,1.82,-.18))
    t.hull([(1.82,3.026,3.43,.61,0,-.18),(2.14,3.618,3.941,.812,0,-.21),
            (2.61,2.991,3.318,.58,0,-.1),(2.68,2.773,3.094,.563,0,-.1)],
           "armor","hull",{(1,i):"panel" for i in (1,2,6,7)})
    cradle = slide(m,(0,2.246,-1.98),(0,2.246,-6.18),.146,"armor")
    cradle.block((0,2.246,-2.04),(.71,.618,.72),"hull",.125,front="panel")
    d = m.joint("Turret_Detail", t.pivot)
    d.rounded((0,2.692,-1.19),(1.864,.054,.398),"armor",.019,top="panel",cut=.116)
    d.rounded((0,2.699,.312),(.41,.068,.495),"alloy",.021,top="vent")
    d.rounded((0,2.362,1.673),(.52,.211,.035),"alloy",.011,rotation(-23.2),side={(1,4):"serial"})
    for s in SIDES:
        # Fold the long skirt cap down into the existing end plates.
        lip = s*1.841
        m.detail.hull([(1.311,.333,7.116,.062,lip,0),(1.356,.333,7.095,.055,lip,0),
                       (1.498,.333,6.618,.048,lip,0),(1.53,.269,6.512,.032,lip,0)],
                      "armor","hull")
        grille = s*.73
        m.block((grille,1.728,2.555),(1.27,.095,1.32),"alloy",.06,top="vent")
        for z in (2.16,2.55,2.94):
            m.block((grille,1.79,z),(1.214,.064,.059),"armor")
        # Hang the cans broadside below the rear lip, between the tail lamps.
        x,seat,z = grille,.84,3.766
        m.detail.rounded((x,seat-.04,z-.15),(.47,.08,.602),"alloy",.024)
        jerrycan(m.detail,(x,seat+.23,z),s*90)
        hoop = [(.2,seat-.018,z),(.2,seat+.195,z),(.155,seat+.244,z+.109)]
        m.detail.tube([(x-dx,y,w) for dx,y,w in hoop]+
                      [(x+dx,y,w) for dx,y,w in reversed(hoop)],.019,"steel")
        cage(m.detail,s*lamp_x,lamp_y,lamp_z-.046,.418,.202)
        x,y = s*1.27,1.355
        m.detail.block((x,y,3.609),(.424,.078,.172),"trim",.032,rotation(90))
        m.block((x,y,3.63),(.36,.111,.086),"red")
        grab(m,s*.79,.97,-3.519,.24,.19)

        roof_hatch(t,s*.62,2.68,-.37,.438)
        studs(d,(s*.22,2.714,-1.302),(s*.851,2.714,-1.302),3,.03,"steel",(0,1,0))
        d.pipe((s*.412,2.701,-.996),(s*.658,2.701,-.996),.033,"alloy",n=6)
        t.rounded((s*.694,2.689,.831),(1.15,.04,.465),"team",.014,cut=.063)
        # A wide, bevelled shoulder carries the turret outline at field zoom.
        t.hull([(1.934,.364,1.378,.088,s*1.522,-.459),
                (2.14,.515,1.849,.171,s*1.592,-.573),
                (2.538,.433,1.361,.158,s*1.431,-.47)],"armor","panel")
        t.block((s*1.588,2.524,-.602),(.193,.069,.761),"team",.024,rotation(0,0,-s*19))
        # Turn the chamfer into the bag's cross-section so the webbing hugs it.
        x,y,z = s*1.603,2.362,.798
        t.rounded((x,y,z),(.42,.482,1.01),"tarp",.092)
        for end in SIDES:
            strap = z+end*.286
            t.block((x,y,strap),(.438,.077,.5),"web",.097,rotation(90))
            d.block((x+s*.22,y,strap),(.024,.058,.102),"alloy",.009)
        t.pipe((s*.95,2.66,.34),(s*1.02,3.56+s*.156,.54),.023,"coal",.009,n=6)
        d.tube([(s*1.33,2.552,.05),(s*1.53,2.72,.12),(s*1.53,2.72,1.116),(s*1.26,2.532,1.147)],.029,"alloy")
    return m


def ifv_body(m):
    # A high, short wedge. The front deck is split between a low driver's
    # canopy and a broad dark grille, clear of the offset rotating roof pod.
    bay=1.98
    m.hull([(y,w,bay-bow,cut,0,(bay+bow)/2) for y,w,bow,cut in (
        (.42,1.773,-2.36,.2),(1.34,1.988,-2.921,.206),(1.492,3.068,-2.931,.211),
        (2.491,2.907,-2.222,.248),(2.586,2.749,-2.049,.234))],
        "armor","hull",{(2,0):"hull"})
    lights(m,1.147,1.491,-2.913)
    m.block((0,1.997,-2.592),(.956,.048,1.138),"team",rot=rotation(-54.6))
    m.rounded((.64,2.592,-1.281),(1.21,.134,1.428),"alloy",.044,top="grille")
    for i in range(5):
        m.block((.642,2.672,-1.837+i*.277),(1.111,.059,.074),"armor")
    m.hull([(2.43,1.211,1.522,.131,-.698,-1.566),(2.751,1.13,1.119,.174,-.698,-1.487),
            (2.918,.982,.852,.164,-.698,-1.428)],"glass","armor",{(0,0):"armor"})
    m.rounded((-.698,2.935,-1.395),(1.075,.088,.993),"hull",.027,cut=.151)
    for dx in (-.389,0,.389):
        m.bar((-.698+dx,2.737,-2.067),(-.698+dx*.88,2.913,-1.874),.053,.06,"armor")
    m.hull([(2.487,2.893,3.755,.157,0,.853),(2.816,2.787,3.252,.164,0,1.049)],
           "hull","panel",{(0,0):"armor"})
    ramp(m,bay)
    for s in SIDES:
        # A continuous waist rail and recessed side windows replace the
        # long row of individual panels used on the tank.
        m.rounded((s*1.499,1.699,.24),(.243,.256,4.914),"hull",.046,top="armor")
        m.block((s*1.625,1.704,.274),(.032,.132,4.606),"team")
        m.rounded((s*1.463,2.281,1.153),(.131,.477,2.864),"trim",.039)
        for z in (.276,1.156,2.036):
            m.rounded((s*1.537,2.279,z),(.079,.292,.711),"glass",.027)
            m.block((s*1.55,2.486,z),(.226,.074,.795),"hull",.018,rotation(z=-s*13))
            m.detail.block((s*1.581,2.369,z),(.022,.029,.606),"steel")
        m.rounded((s*1.476,2.118,-1.337),(.272,.594,1.294),"panel",.052)
        m.block((s*1.623,2.345,-1.337),(.048,.044,1.174),"alloy")
        for z in (-1.709,-.965):
            m.detail.block((s*1.648,2.294,z),(.046,.181,.074),"steel",.013)
        studs(m.detail,(s*1.616,1.614,-1.95),(s*1.616,1.614,2.419),13,.023,"steel",(s,0,0))
        m.detail.tube([(s*1.312,2.715,.157),(s*1.381,2.94,.241),
                       (s*1.381,2.94,2.372),(s*1.312,2.715,2.47)],.027,"alloy")
        for z in (.712,1.614):
            m.detail.pipe((s*1.351,2.765,z),(s*1.381,2.94,z),.024,"steel",n=6)
        cage(m.detail,s*1.147,1.491,-2.967,.443,.212)
        x=s*.619
        m.block((x,2.823,1.997),(1.22,.048,1.111),"trim",.075)
        m.rounded((x,2.869,1.997),(1.186,.088,1.074),"armor",.026,top="panel",cut=.066)
        m.block((x,2.925,2.066),(1.164,.041,.514),"team")
        m.detail.tube([(x-.184,2.899,1.651),(x-.155,2.972,1.651),
                       (x+.155,2.972,1.651),(x+.184,2.899,1.651)],.019,"steel")
        for z in (1.679,2.301):
            m.detail.pipe((s*1.201,2.877,z-.084),(s*1.201,2.877,z+.084),.043,"alloy",n=8)
    m.rounded((-.744,2.891,.416),(.925,.211,1.478),"olive",.048,top="tarp")
    for z in (-.034,.892):
        m.block((-.744,2.905,z),(.948,.218,.09),"web",.027)


def ramp(m,bay):
    # The two rear corners continue the hull past the recessed bulkhead.
    # The deck ends at the hinge, with an overhanging brow above the ramp.
    gate=m.joint("Gate",(0,.55,2.65))
    trim=m.joint("Gate_Detail",gate.pivot)
    _,y,z=gate.pivot
    length=1.8
    lean=rotation(17.5)
    top=gate.pivot+lean @ Vector((0,length,0))
    sill=y+.067
    depth=z-bay-.081
    m.block((0,1.45,bay),(1.6,1.762,.04),"night")
    m.block((0,sill-.099,bay+depth/2),(1.647,.198,depth),"trim",top="pad")
    m.block((0,sill,z-.125),(1.534,.024,.088),"steel")
    m.hull([(top.y+.021,1.834,top.z-bay,.045,0,(top.z+bay)/2),
            (2.401,1.858,1.19,.081,0,2.593),(2.526,1.742,.79,.093,0,2.339)],
           "armor","hull",{(0,4):"trim"})
    for s in SIDES:
        m.hull([(.421,.123,.966,.031,s*.832,2.159),(1.34,.225,1.113,.04,s*.883,2.204),
                (1.498,.742,1.133,.125,s*1.141,2.164),(2.502,.666,1.046,.104,s*1.103,2.154)],
               "armor")
        # The raked jambs follow the closed plate up to the brow.
        m.hull([(.427,.134,.659,.032,s*.84,2.359),
                (top.y+.036,.134,1.16,.032,s*.84,top.z-.61)],"hull")
        m.pipe((s*.762,y,z),(s*.946,y,z),.084,"steel",cap="rim",n=10)
        m.block((s*.747,1.465,bay+.263),(.056,1.7,.526),"trim")
        # Low strapped cases flank a clear passage under the deep header.
        x=s*.499
        m.rounded((x,sill+.243,bay+.253),(.433,.49,.496),"crate",.024,top="cargo")
        m.block((x,sill+.25,bay+.252),(.074,.514,.521),"web")
        m.block((x,sill+.543,bay+.261),(.461,.068,.522),"alloy",.02)
        m.rounded((x,sill+.764,bay+.216),(.427,.383,.416),"olive",.048,top="canvas")
        m.detail.block((x,sill+.773,bay+.22),(.083,.396,.431),"web")
        m.detail.block((x,sill+.777,bay+.442),(.112,.079,.026),"steel")
        # Steps attach to the fender deck and the rear corners above it.
        m.rounded((s*1.168,1.94,2.69),(.482,.227,.152),"trim",.029)
        for offset,tile in ((-.053,"red"),(.122,"amber")):
            m.pipe((s*(1.168+offset),1.94,2.748),(s*(1.168+offset),1.94,2.785),.077,tile,n=10)
        x=s*1.181
        m.detail.block((x,1.568,2.829),(.406,.041,.218),"alloy",.023,top="pad")
        m.detail.tube([(x-.141,2.244,2.642),(x-.141,2.197,2.848),
                       (x+.141,2.197,2.848),(x+.141,2.244,2.642)],.026,"steel")
        m.detail.tube([(s*.851,1.437,2.89),(s*.851,1.479,3.051),
                       (s*.851,2.129,3.243),(s*.851,2.184,3.103)],.022,"alloy")

    # Model in the gate's own frame. The rest lean plus FleetView's 88°
    # travel leaves 4 cm for the brief bounce past the end stop.
    gate.pipe((-.755,0,0),(.755,0,0),.07,"steel",cap="rim",n=12)
    edge=[(.012,-.052),(.012,.052),(length-.19,.052),(length,.029),(length-.145,-.052)]
    gate.sweep([[Vector((x,h,d)) for h,d in edge] for x in (-.755,.755)],"hull",side={(0,3):"steel"})
    gate.rounded((-.151,.847,.061),(.936,1.331,.053),"trim",.017,cut=.084)
    gate.rounded((-.151,.847,.089),(.871,1.25,.043),"panel",.017,cut=.073)
    gate.block((-.151,1.24,.116),(.459,.19,.042),"trim",.018)
    gate.block((-.151,1.24,.141),(.377,.112,.024),"visor")
    gate.block((.528,.847,.063),(.245,1.331,.046),"team",.014)
    for h in (.531,1.199):
        trim.pipe((.292,h-.102,.102),(.292,h+.102,.102),.045,"alloy",cap="steel",n=8)
    trim.tube([(-.458,.917,.101),(-.458,.917,.191),
               (-.458,.746,.191),(-.458,.746,.101)],.026,"steel")
    run=length-.27
    gate.block((0,.845,-.055),(1.402,run,.022),"trim",.01)
    gate.block((0,.845,-.068),(1.118,run-.024,.015),"pad")
    for i in range(7):
        gate.block((0,.845+(i-3)*run/7,-.078),(1.296,.055,.027),"alloy")
    for part in (gate,trim):
        part.verts=[gate.pivot+lean @ v for v in part.verts]


def ifv():
    m=FieldModel("IFV")
    tracks(m)
    ifv_body(m)
    x,z=.563,.444
    m.pipe((x,2.796,z),(x,2.961,z),.636,"trim",cap="steel",n=16)
    t=m.joint("Turret",(x,2.935,z))
    t.hull([(2.935,1.233,1.321,.271,x,z),(3.422,.947,.996,.223,x,z+.052)],
           "hull","panel",{(0,0):"armor",(0,2):"team",(0,6):"team"})
    roof_hatch(t,x+.057,3.422,z+.087,.303)
    t.rounded((x-.537,3.289,z-.147),(.301,.388,.614),"armor",.042,top="panel")
    t.block((x-.537,3.353,z-.466),(.237,.139,.044),"visor")
    slide(m,(x,3.267,z-.568),(x,3.267,-3.074),.069,"alloy")
    d=m.joint("Turret_Detail",t.pivot)
    for s in SIDES:
        u=x+s*.266
        d.tube([(u-.089,3.402,z-.214),(u-.089,3.497,z-.263),
                (u+.089,3.497,z-.263),(u+.089,3.402,z-.214)],.019,"steel")
        studs(d,(x+s*.097,3.418,z+.443),(x+s*.336,3.418,z+.443),3,.022,"alloy",(0,1,0))
    return m


def relay_body(m):
    """Six-wheel radio van with a forward cab and a raised equipment bay."""
    # Leave room for full steering lock below the shoulders and bump travel above.
    m.hull([(.47,.901,4.56,.11,0,0),(.89,.954,5.27,.13,0,.07),
            (1.317,1.312,5.39,.161,0,.01)],"dust","alloy")
    hood=[(1.594,2.326,5.405,.244,0,.043),(1.786,2.249,4.536,.208,0,.45)]
    m.hull([(1.3,1.558,5.382,.22,0,.01),(1.374,2.462,5.561,.274,0,.012),*hood],
           "armor","panel",{**{(0,i):"dust" for i in range(8)},(2,0):"fleck"})
    nose,brow=(Vector((0,y,z-depth/2)) for y,_,depth,_,_,z in hood)
    slope=Vector((0,0,1)).rotation_difference(brow-nose)
    # Break the side face at the pillar so only the cab uses window glass.
    sill=Vector((1.122,1.754,0))
    eave=Vector((.996,2.375,0))
    cabin=[]
    for (x,y,_),front,rear,cut in ((sill,-1.753,2.677,.235),(eave,-1.2145,2.5925,.213)):
        side=[(x-cut,y,front),(x,y,front+cut),(x,y,-.104),(x,y,rear-cut),(x-cut,y,rear)]
        cabin.append(side+[(-u,h,z) for u,h,z in reversed(side)])
    m.sweep(cabin,"fleck","hull",{(0,i):"glass" for i in (1,7,9)})
    m.rounded((0,2.42,.684),(2.098,.152,3.964),"hull",.038,cut=.22)
    m.bar((0,1.72,-1.798),(0,2.409,-1.214),.066,.076,"armor")
    m.rounded((0,1.419,-2.715),(1.148,.26,.152),"trim",.031,side={(1,0):"louver"})
    m.rounded((0,1.072,-2.584),(2.168,.165,.245),"alloy",.035,cut=.09)
    m.block((0,1.075,-2.715),(.442,.131,.027),"serial")
    lights(m,.864,1.417,-2.714)
    d=m.detail
    for s in SIDES:
        # One continuous rear arch carries the flap behind the tandem.
        for start,end in ((-2.358,-1.002),(-.19,2.46)):
            z=(start+end)/2
            m.hull([(1.308,.412,end-start,.059,s*1.123,z),
                    (1.421,.412,end-start-.215,.049,s*1.123,z)],"armor","hull")
            d.block((s*1.051,.868,end-.026),(.474,.961,.048),"rubber",rot=rotation(-4))
            studs(d,(s*1.327,1.365,start),(s*1.327,1.365,end),2,.016,"steel",(s,0,0))
        m.block((s*.885,.978,-.596),(.47,.691,.756),"panel",.04)
        m.block((s*1.055,.623,-.596),(.461,.085,.835),"steel",.032,top="vent")
        # A recessed intake between two service doors, all on the same raked wall.
        wall=Vector((s*sill.x,sill.y,0))
        rake=Vector((0,1,0)).rotation_difference(Vector((s*eave.x,eave.y,0))-wall)
        m.block(wall+rake @ Vector((0,.315,-.104)),(.103,.68,.118),"hull",rot=rake)
        for z in (.29,1.997):
            door=wall+rake @ Vector((s*.048,.295,z))
            m.rounded(door,(.117,.536,.64),"panel",.023,rake)
            m.block(door+rake @ Vector((s*.06,-.081,0)),(.028,.144,.588),"team",rot=rake)
            d.block(door+rake @ Vector((s*.069,.119,0)),(.047,.047,.246),"alloy",.009,rake)
        vent=wall+rake @ Vector((s*.021,.295,1.144))
        m.rounded(vent,(.069,.526,.986),"louver",.022,rake)
        for y in (-.162,0,.162):
            m.block(vent+rake @ Vector((s*.068,y,0)),(.096,.067,.941),"armor",.016,rake)
        m.block((s*1.181,1.555,-.707),(.104,.36,.924),"armor",.028)
        d.tube([(s*1.219,1.679,-.32),(s*1.272,1.664,-.35),
                (s*1.272,1.664,-.533),(s*1.217,1.68,-.559)],.019,"alloy",6)
        d.tube([(s*1.059,1.807,-1.432),(s*1.398,1.879,-1.427),
                (s*1.398,2.195,-1.427),(s*.986,2.276,-1.228)],.021,"steel",6)
        d.rounded((s*1.398,2.037,-1.421),(.145,.298,.084),"trim",.021,side={(1,4):"glass"})
        d.bar((s*.719,1.774,-1.758),(s*.236,1.881,-1.666),.027,.043,"coal")
        cage(d,s*.864,1.418,-2.762,.427,.202)
        m.rounded((nose+brow)/2+slope @ Vector((s*.619,.018,0)),(.542,.047,.727),
                  "armor",.013,slope,top="louver")
        m.block((s*.932,1.445,2.771),(.277,.134,.069),"red",.016)
        m.block((s*.649,2.499,-.788),(.36,.026,.645),"team")
        d.tube([(s*.954,2.479,1.362),(s*.954,2.605,1.471),
                (s*.954,2.605,2.061),(s*.954,2.471,2.144)],.024,"alloy",7)
    m.rounded((0,1.837,2.693),(1.384,1.133,.161),"armor",.052)
    m.lathe((.263,1.864,2.732),(.263,1.864,3.048),
            [(0,.449),(.19,.507),(.79,.507),(1,.445)],"rubber",24,top="hub")
    m.lathe((.263,1.864,3.045),(.263,1.864,3.104),[(0,.166),(1,.146)],"alloy",12,top="steel")
    m.rounded((.19,2.553,1.991),(1.353,.132,.824),"armor",.024,top="louver")


def aerials(m):
    # The cable stays on the fixed shoe. Only the post above it flexes.
    x,z=-.76,2.372
    m.lathe((x,2.475,z),(x,2.655,z),[(0,.25),(.4,.25),(.81,.175),(1,.171)],
            "armor",16,top="trim",side={(0,i):"trim" for i in range(16)})
    m.tube([(x,2.548,2.213),(-.708,2.55,1.772),(-.748,2.55,1.439),
            (-.911,2.55,1.234),(-1.064,2.512,1.158),(-1.117,2.43,1.144),
            (-1.116,2.252,1.144)],.052,"coal",8)
    m.detail.block((-.708,2.542,1.772),(.147,.117,.055),"alloy",.016)
    mast=m.joint("Mast",(x,2.611,z))
    mast.lathe(mast.pivot,(x,4.578,z),
               [(0,.137),(.13,.131),(.16,.098),(.55,.098),(.56,.069),(1,.061)],"steel",10)
    for y,r in ((2.675,.155),(3.608,.12),(4.393,.083)):
        mast.lathe((x,y,z),(x,y+.122,z),[(0,r),(1,r*.938)],"trim",10)
    # Keep the blue ends separated in the usual three-quarter view.
    swivel=rotation(0,-12)
    def offset(distance,y):
        return Vector((x,y,z))+swivel @ Vector((distance,0,-.364))
    mast.bar((x,3.263,z),offset(.649,4.198),.081,.094,"armor")
    mast.block(offset(.649,4.24),(.159,1.295,.144),"trim",rot=swivel)
    for y,length in ((3.819,2.259),(4.163,1.902),(4.526,1.613),(4.846,1.368)):
        mast.block(offset(.649,y),(length-.398,.111,.142),"cream",.035,swivel)
        mast.block(offset(.649,y-.064),(.149,.103,length*.761),"trim",rot=swivel)
        for s in SIDES:
            mast.block(offset(.649+s*(length*.5-.114),y),(.236,.145,.173),"team",.041,swivel)
    mast.lathe((x,4.538,z),(x,4.711,z),[(0,.089),(.79,.089),(1,.066)],"amber",10)


def afv():
    m=FieldModel("AFV")
    # More axles on a short wheelbase. Use a lighter tread on these small tyres.
    wheels(m,(-1.68,.48,1.79),1.052,.567,.444,compact=True)
    relay_body(m)
    aerials(m)
    # Keep the whole pod forward of the flexing mast.
    m.lathe((0,2.481,0),(0,2.65,0),[(0,.631),(.26,.631),(.78,.571),(1,.571)],"trim",16,top="armor")
    t = m.joint("Turret",(0,2.65,0))
    t.rounded((0,2.767,0),(.86,.274,.775),"armor",.051)
    t.rounded((0,3.126,-.046),(1.179,.542,.245),"hull",.072,rotation(-16),side={(1,0):"visor"})
    t.block((0,3.129,.091),(.887,.209,.056),"team",.021,rotation(-16))
    t.rounded((.48,2.83,-.066),(.36,.31,.63),"panel",.04)
    slide(m,(.48,2.83,-.321),(.48,2.83,-1.991),.064,"coal")
    d = m.joint("Turret_Detail",t.pivot)
    for x in (-.44,-.228,0,.228,.44):
        d.block((x,3.096,-.19),(.033,.348,.077),"alloy",rot=rotation(-16))
    return m


def models(rival=False):
    # Each chassis owns its debris footprint and the patch on its roof.
    if rival:
        import rival_armor as armor
        import rival_support as support
        fleet=(
            (armor.warden,1.36,3.04,  (-.11,2.051,1.73), .46),
            (support.digger,1.48,2.24,(-.47,2.913,1.47), .67),
            (support.truck,1.25,4.16, (.29,2.91,-2.17), .62),
            (armor.heavy,1.91,3.19,   (.31,1.542,1.98), .74),
            (armor.ifv,1.57,2.94,     (.42,1.906,1.68), .57),
            (armor.relay,1.32,2.78,   (.27,3.076,.42), .55),
            (support.ambulance,1.15,2.73,(.22,3.19,.67), .73),
            (support.workshop,1.15,2.73,(.16,2.953,.32), .55))
    else:
        fleet=(
            (warden,1.31,2.55,    (.16,2.121,1.125), .51),
            (mole,1.48,2.24,      (.38,2.48,1.25), .68),
            (hauler,1.25,4.16,    (.29,2.89,-2.56), .66),
            (tank,1.91,3.65,      (.48,1.785,2.48), .89),
            (ifv,1.57,2.81,       (.39,2.934,2.03), .74),
            (afv,1.32,2.79,       (.35,2.599,1.89), .49),
            (ambulance,1.15,2.52, (.22,2.898,.67), .73),
            (workshop,1.15,2.73,  (.08,2.646,-1.128), .55))
    for build,w,d,at,r in fleet:
        model=build()
        if rival:
            for part in model.parts:
                part.name="Rival"+part.name
        debris(model,w,d)
        breach(model,at,r)
        yield model
