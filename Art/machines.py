"""Vehicles and the weathered enamel, fabric and hardware shared with field works."""
from collections import namedtuple
from functools import lru_cache
from math import asin, atan2, cos, sin, pi, hypot, isfinite, sqrt, tau

import bmesh
import bpy

import numpy as np
from mathutils import Vector
from mathutils.geometry import normal
from PIL import Image, ImageDraw

from mesh import ROOT, blender, KIT, Atlas, Model, MODELS, UV_INSET, UV_SPAN, circle, paint, rotation

SIDES = (-1, 1)
# Enamel in sun, shade and road dust, then canvas.
LIVERIES = {
    "": ("bca481", "8e7c60", "78644c", "938364"),
    "_Rival": ("57664b", "404d3d", "554f3e", "566047"),
    "_Free": ("69776c", "48554d", "876e52", "8f8469"),
    "_China": ("527576", "354d53", "656457", "536660"),
}
# Preserve the UV indices of the shared works meshes across the unused cells.
COLORS = {
    "hull": 0, "armor": 1, "dust": 2, "_3": 0, "canvas": 3, "panel": 0, "_6": 0, "_7": 0,
    "glass": "1b3038", "visor": "122026", "night": "171919", "coal": "292a27",
    "tire": "363330", "alloy": "494b45", "steel": "74766f", "silver": "abb0a9",
    "plank": "99744e", "wood": "795538", "log": "65492f", "bag": "978464",
    "web": "504939", "rope": "c1ad87", "crate": "867353", "cargo": 1,
    "lamp": "eee0bd", "red": "9e3525", "amber": "d9973e", "hazard": "c39545",
    "vent": "282d2b", "hub": 1, "trim": "393c34", "olive": "69674e",
    "crete": "888579", "gravel": "8c7b62", "earth": "68553b", "sod": "757043",
    "roof": 1, "cream": "cfc9ad", "aid": "e2decb", "rib": 0,
    "pad": "656560", "flap": 3, "tarp": "5c604b", "white": "dfd9bc",
    "rust": "82583c", "strap": 1, "grille": "222425", "rim": "4a4640",
    "fleck": 0, "rubber": "292927", "serial": "2a302d", "louver": "373d3a",
    "canvasroll": 3,
}
ATLAS = Atlas("VehicleWorks", COLORS)
ATLAS.rows = ATLAS.columns  # Square texture, including the unused rows.
# Only two enamels change on each of these mortars. Use the four vacant
# cells so the hardware, glass and webbing stay in their original places.
MORTAR_TILES = {
    "Rival": {"hull": ATLAS.tiles["_3"], "armor": ATLAS.tiles["_6"]},
    "Free": {"hull": ATLAS.tiles["_7"], "armor": (0,7)},
}
AID_TRACE = ((23,137),(73,137),(95,63),(131,194),(155,108),(174,137),(233,137))
AID_INK = "17605f"

GUTTER = round(256*UV_INSET)
SCREW_INSET = 28
SCREW_RADIUS = 5
FRAMED = ("panel", "cargo", "pad", "flap", "grille", "serial", "louver")


class FleetAtlas(Atlas):
    """Project wear in metres, keeping rain vertical even on tapered bodywork."""
    def side(self, tile, verts, ids):
        if (tile in FRAMED and tile != "panel") or tile in (
                "glass", "visor", "lamp", "red", "amber", "hub", "vent", "crate",
                "aid", "hazard", "canvasroll"):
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
# Glazing.shader uses these same offsets for glass and weathering.
FLEET = FleetAtlas(ATLAS.name, COLORS)
FLEET.rows = ATLAS.rows
FLEET_TILES = dict(hull=53, armor=54, dust=55, canvas=57, panel=58, aid=59,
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


def surface(key, suffix, vehicle, coords, texture, damage):
    livery = LIVERIES[suffix]
    rival = suffix=="_Rival"
    china = suffix=="_China"
    canopy = vehicle and key=="canvas"
    field_finish = vehicle or key in ("fleck","canvasroll","hub")
    tint = COLORS[key]
    base = paint.rgb(livery[tint] if isinstance(tint, int) else tint)
    rng = np.random.default_rng(271 + list(COLORS).index(key))
    x,y,edge = coords
    def noise(n, m=None):
        return paint.noise(rng, 256, 256, n, m)
    grain = rng.normal(0, 4, x.shape)
    cloud = noise(5)
    wear = 7*cloud + 4*noise(26) + grain + 45*texture
    # Keep the original dry finishes. Bare steel shows through flaked enamel.
    dull,steel_rough,steel_metal = .8,.58,.46
    rough,metal = dull,0.
    if key in ("hull","armor","dust","panel","fleck"):
        rough = .73
    elif key in ("bag","canvas","canvasroll","flap","tarp","web","rope","strap"):
        rough = .9
    elif key in ("steel","alloy"):
        rough,metal = steel_rough,steel_metal
    elif key=="silver":
        rough,metal = .37,.78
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
    if key in ("canvas","flap","tarp","bag") and not canopy:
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
    if key == "aid":
        # Clinics, aid tents and ambulances all carry the same pulse.
        draw.line(AID_TRACE, "#"+AID_INK, 19, joint="curve")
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
    if (rival or china) and (key=="fleck" or vehicle and key in ("hull","armor","canvas")):
        # Keep broad patches crisp through the mip chain. China's overprint is stepped.
        field = noise(5,4)+.4*noise(13,9)+.16*noise(32)
        if china:
            field = field[y//8*8,x//8*8]
        opacity = {"fleck":.96, "hull":.55, "armor":.42, "canvas":.35}[key]
        light = np.clip((field-.36)*11+.5,0,1)
        pale = np.clip((field-.76)*11+.5,0,1)
        dark = np.clip((-.38-field)*11+.5,0,1)
        pigments = ("243c44","778d83","abb5a4") if china else ("293629","88896b","aba985")
        for match, pigment in zip((dark,light-pale,pale),pigments):
            color += (paint.rgb(pigment)-base)*(opacity*match[:,:,None])
    elif key == "fleck":
        # Broad patches remain distinct when several plates share a handful of pixels.
        islands = noise(4,5)+.26*noise(12)+.09*noise(37)
        shade = np.clip((islands+.08)*11,0,1)
        olive = paint.rgb(livery[1])*.54 + paint.rgb("545b42")*.46
        color += (olive-base)*shade[:,:,None]
        color += (paint.rgb(livery[2])*.61-base)*np.clip((-islands-.45)*10,0,1)[:,:,None]
    if key in ("hull", "armor", "panel", "cargo", "cream", "dust", "olive", "fleck"):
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
        stain *= .29
        chip *= .82
        color += (paint.rgb("844c2c")-color)*stain[:,:,None]
        color += (paint.rgb("635e51")+grain[:,:,None]*3-color)*chip[:,:,None]
        rough += (dull-rough)*stain
        metal *= 1-stain
        rough += (steel_rough-rough)*chip
        metal += (steel_metal-metal)*chip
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
    return color,cloud,rough,metal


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
    if key in ("canvas","flap","bag") and damage is None:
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


def works_sheet(suffix="", maps=None):
    """The shared player sheet, or a full livery for the editable collection."""
    sheet = Image.new("RGB", (2048, 2048), "#"+LIVERIES[suffix][1])
    y,x = np.mgrid[:256,:256]
    ends = np.minimum(y,255-y)-GUTTER
    frame = np.minimum(ends,np.minimum(x,255-x)-GUTTER)
    tiles = [(key,xy,False,suffix) for key,xy in ATLAS.tiles.items() if not key.startswith("_")]
    tiles.extend((key,FLEET.tiles[key],True,suffix) for key in FLEET_TILES)
    if not suffix:
        tiles.extend((key,xy,False,"_"+army) for army,paintwork in MORTAR_TILES.items()
                     for key,xy in paintwork.items())
    for key, (column, row), vehicle, livery in tiles:
        # A finish shared by plates and cylinders can wear at the ends,
        # but has no physical edge where the cylinder closes.
        wrap_u = (key in ("coal","tire","silver","web","rope","lamp","red","amber","hazard",
                          "trim","olive","cream","tarp","rim","rubber","canvasroll") or
                  vehicle and key in ("hull","armor","dust","canvas","alloy","steel"))
        wrap_v = vehicle and key=="canvas"
        coords = x,y,ends if wrap_u else frame
        texture = relief(key,*coords,wrap_u)
        worn = (vehicle and key!="aid") or key in ("fleck","canvasroll")
        damage = field_wear(key,*coords) if worn else None
        at = column*256, row*256
        color,cloud,rough,metal = surface(key,livery,vehicle,coords,texture,damage)
        if maps is not None:
            normals,masks = maps
            height = finish_height(key,coords,texture,damage)
            normals.paste(swatch_image(height,wrap_u,wrap_v),at)
            finish = paint.finish(key,height,cloud,rough,metal)
            masks.paste(swatch_image(finish,wrap_u,wrap_v),at)
        sheet.paste(swatch_image(color,wrap_u,wrap_v),at)
    return sheet


@lru_cache(maxsize=1)
def paint_fleet():
    normals = Image.new("RGB", (2048, 2048), (128,128,255))
    masks = Image.new("RGB", normals.size)
    works_sheet(maps=(normals,masks)).save(MODELS / f"{ATLAS.name}.png")
    normals.save(MODELS / f"{ATLAS.name}_Normal.png")
    masks.save(MODELS / f"{ATLAS.name}_Mask.png")


class FieldModel(Model):
    """Share the works atlas and keep construction and damage parts out of portraits."""
    def __init__(self, name, atlas=FLEET):
        super().__init__(name, atlas)

    def export(self, material):
        if self.atlas.name==ATLAS.name and not all(
                (MODELS / f"{ATLAS.name}{suffix}.png").is_file() for suffix in ("", "_Normal", "_Mask")):
            paint_fleet.cache_clear()
            paint_fleet()
        group = super().export(material)
        for obj in group.objects:
            obj.hide_render = obj.name.endswith(("_Site", "_Frame", "_Debris", "_Breach", "_FreightRow", "_Running_LOD1", "_Fallen"))
            if obj.name.endswith(("_Debris", "_Breach", "_FreightRow", "_Running_LOD1", "_Fallen")):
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


def lights(m, x, y, z):
    for s in SIDES:
        m.block((x*s,y,z),(.49,.22,.14),"coal",.03)
        for i, tile in enumerate(("lamp","lamp","amber")):
            u = s*(x-.145+i*.145)
            r = .064 if i<2 else .044
            m.pipe((u,y,z-.056),(u,y,z-.092),r,"steel",cap=tile,n=10)
            m.detail.lathe((u,y,z-.088),(u,y,z-.112),
                           [(0,r*.87),(.55,r*.8),(1,r*.57)],tile,10)


GUN = "Turret Turret_Detail Cradle Emitter "
ROOF = "RoofTurret RoofCradle RoofEmitter "
LOADER = "LoaderTurret LoaderCradle LoaderEmitter "
MISSILES = "Missile?Cradle Missile? "
CABIN = "CabDoor? "
TRUCK = CABIN+"Freight Gate Canopy Bow_Detail Bench? "
DIGGER = "Cab Boom Stick Bucket LiftRam_Detail LiftRod_Detail ReachRam_Detail ReachRod_Detail CurlRam_Detail CurlRod_Detail Cab_Detail Boom_Detail Stick_Detail Bucket_Detail "
# The driver of a backhoe loader sits in a cab that never turns. His seat does.
BACKHOE = DIGGER+"Glass Swivel_Detail"
ROTOR = "Rotor Rotor_Detail Glass Pilot_Detail PilotHead_Detail "
LIFTER = ROTOR+"TailRotor Copilot_Detail CopilotHead_Detail Slider? Slider?_Glass ChiefL_Detail ChiefLHead_Detail "
CHIEF = "ChiefR_Detail ChiefRHead_Detail "
GUNSHIP = ROTOR+"Gimbal Gunner_Detail GunnerHead_Detail DoorPilot Pilot_Glass DoorGunner Gunner_Glass "
LANDING = "Wheel00 Wheel10 "
ROPES = "BladeRest TailLight TailAxis Door? Rope? Slider?End "
PYLONS = "BladeRest TailLight DoorPilotEnd DoorGunnerEnd Missile? Missile?Cradle "
PODS = "AuxEmitter AuxEmitterR "
QUADCOPTER = "Gimbal RotorFL RotorFR RotorRL RotorRR Detail"
LIT = "TailLight LoadingLight"


class Card(namedtuple("Card","pitch turn shift front",defaults=({},{},True))):
    """How a gun or launcher stands on its card: the tube's elevation in degrees,
    then joints turned (degrees, axis) and moved (metres) out of the bind pose. It
    is seen from the front unless told otherwise."""


class Row(namedtuple("Row","script gear parts seats points bed card loss atlas editor",
                     defaults=("","TailLight",False,None,"",None,False))):
    """Everything a vehicle's Blender file must hold, and nothing else. `script` sculpts
    that file and `loss` breaks an aircraft. `gear` says what it stands on. `?` stands for L and R, `*4` for 0 to 3, `#12` for 00 to 11.
    Wheels, track links and arms are counted in the file."""


# Adding a vehicle is adding its row and its file in Art/Vehicles. U.S. and
# Chinese vehicles, then Russian and Rebel ones, in the order they are baked.
VEHICLES = {
    "Mole": Row("hmee","wheels",BACKHOE,"Driver","TailLight Teeth CabLight"),
    "Hauler": Row("m1085","wheels",TRUCK,"Driver CabR Passenger*12"),
    "Tank": Row("abrams","tracks",GUN+ROOF+LOADER+"Sight CommanderHatch CoaxEmitter DriverHatch LoaderHatch Smoke?","Driver Commander Loader Gunner"),
    "IFV": Row("bradley","tracks",GUN+MISSILES+"Sight CoaxEmitter Smoke? Gate TroopHatch DriverHatch GunnerHatch CommanderHatch",
               "Driver Gunner Commander Passenger*7",LIT),
    "AFV": Row("maxxpro","wheels",GUN+CABIN+"Gate","Driver Gunner Passenger*6"),
    "Ambulance": Row("m997","wheels",CABIN+"Door? Step_Detail","Driver CabR Medic Passenger*4",LIT+" RoofLight"),
    "Workshop": Row("","wheels","Gate",points="",atlas=FLEET),
    "ScoutDrone": Row("x2d","air",QUADCOPTER,points=""),
    "Reaper": Row("mq9","air","Gimbal Propeller Payload",points=""),
    "Apache": Row("apache","rotor",GUN+GUNSHIP+LANDING+"Blade*4 TailRotor TailWheel Stabilator Store*8 Rocket?#19","Driver Gunner",PYLONS+PODS,loss="apachewreck"),
    "BlackHawk": Row("blackhawk","rotor",LIFTER+CHIEF+LANDING+"Blade*4 TailWheel Stabilator","Driver Copilot Chief? Passenger*11",ROPES,loss="blackhawk"),
    "Ka52": Row("ka52","rotor",GUN+GUNSHIP+LANDING+"Blade*3 RotorUpper RotorUpper_Detail UpperBlade*3 NoseWheel Store*12 Rocket?#20",
                "Driver Gunner",PYLONS+PODS+"UpperBladeRest",loss="rotorwreck"),
    "Mi8": Row("mi8","rotor",LIFTER+LANDING+"Blade*5 NoseWheel","Driver Copilot ChiefL Passenger*24",ROPES,loss="rotorwreck"),
    "Z10": Row("z10","rotor",GUN+GUNSHIP+LANDING+"Blade*5 TailRotor TailWheel Stabilator Store*8 Rocket?#19","Driver Gunner",PYLONS+PODS+"TailAxis",loss="rotorwreck"),
    "Z8L": Row("z8l","rotor",LIFTER+CHIEF+LANDING+"Blade*6 NoseWheel","Driver Copilot Chief? Passenger*27",ROPES,loss="rotorwreck"),
    "Gazelle": Row("gazelle","rotor",GUNSHIP+"Blade*3 TailRotor Store*4","Driver Gunner",PYLONS+"TailAxis Skid?",loss="gazelle"),
    "Huey": Row("huey","rotor",LIFTER+CHIEF+"Blade*2","Driver Copilot Chief? Passenger*9",ROPES+"Skid?",loss="huey"),
    "Badger": Row("m1064","tracks",GUN+ROOF+"DriverHatch CommanderHatch Gate RoofDoorL RoofDoorC RoofDoorR MortarLeg?",
                  "Driver Commander Loader Gunner","TailLight MortarCollar?",card=Card(-65,front=False)),
    "Himars": Row("himars","wheels",GUN+CABIN+"CabHatch LiftRam_Detail LiftRod_Detail Tube#6","Driver Commander Gunner",bed=True,card=Card(35)),
    "ChinaBadger": Row("pll05","wheels",GUN+ROOF+CABIN+"GunnerHatch LoaderHatch Hatch*2 DoorL Sight Smoke?",
                       "Driver Commander Loader Gunner",card=Card(65)),
    "ChinaTank": Row("ztz99a","tracks",GUN+ROOF+"Sight CommanderHatch CoaxEmitter GunnerHatch DriverHatch Smoke?","Driver Gunner Commander"),
    "ChinaIFV": Row("zbl08","wheels",GUN+MISSILES+"Sight CoaxEmitter Smoke? DoorL DriverHatch GunnerHatch CommanderHatch DeckHatch? Step_Detail",
                    "Driver Gunner Commander Passenger*7"),
    "ChinaAFV": Row("csk181","wheels",GUN+CABIN+"SideDoor? DoorL Sight","Driver Gunner Passenger*8",LIT),
    "ChinaAmbulance": Row("ctl181a","wheels",CABIN+"SideDoor? Door? Step_Detail","Driver CabR Medic Passenger*4",LIT+" RoofLight"),
    "ChinaHauler": Row("eq2102","wheels",TRUCK+"SideDoor?","Driver CabR Passenger*12"),
    "ChinaMole": Row("sy155w","wheels",DIGGER+"Cab_Glass","Driver","Teeth CabLight"),
    "ChinaAFT10": Row("aft10","tracks",GUN+"Cradle_Detail Sight HullDriverHatch HullCommanderHatch HullGunnerHatch DoorL",
                      "Driver Commander Gunner","TailLight Tube#8",card=Card(24,shift={"Sight":(0,0,1.164)})),
    "ChinaSokol": Row("pcl181","wheels",GUN+CABIN+"Cradle_Detail SideDoor? CabHatch Jack?","Driver CabR Passenger*4",bed=True,
                      card=Card(35,{"JackL":(-80,"y"),"JackR":(80,"y")})),
    "ChinaScoutDrone": Row("evo2","air",QUADCOPTER,points=""),
    "ChinaReaper": Row("gj2","air","Gimbal Propeller Payload Detail",points=""),

    "RivalMole": Row("e195a","wheels",CABIN+DIGGER+"Cab_Glass","Driver Road","TailLight Teeth CabLight",bed=True),
    "RivalHauler": Row("ural4320","wheels",TRUCK,"Driver CabR Passenger*12",LIT),
    "RivalTank": Row("proryv","tracks",GUN+ROOF+"Sight CommanderHatch CoaxEmitter GunnerHatch DriverHatch Smoke?","Driver Gunner Commander"),
    "RivalIFV": Row("bmp3","tracks",GUN+"Sight CoaxEmitter AuxEmitter Smoke? Door? RoofDoor? Bow?Turret Bow?Cradle Bow?Emitter Bow?Hatch "
                    "DriverHatch GunnerHatch CommanderHatch","Driver Gunner Commander Passenger*7"),
    "RivalAFV": Row("typhoon","wheels",GUN+CABIN+"SideDoor? DoorL Gate Sight Hatch*2","Driver Commander Passenger*8"),
    "RivalAmbulance": Row("uaz396295","wheels",CABIN+"SideDoorR Door? Step_Detail","Driver CabR Medic Passenger*4",LIT+" RoofLight"),
    "RivalWorkshop": Row("","wheels","Door? Gate",points="",atlas=FLEET),
    "RivalScoutDrone": Row("mavic3e","air",QUADCOPTER,points=""),
    "RivalReaper": Row("orion","air","Gimbal Propeller Payload",points=""),
    "RivalSokol": Row("gvozdika","tracks",GUN+"DriverHatch CommanderHatch LoaderHatch DoorL Sight","Driver Commander Loader Gunner",card=Card(35)),
    "RivalTOS1A": Row("tos1a","tracks",GUN+"LiftRam_Detail LiftRod_Detail Blade Leg? Smoke? DriverHatch GunnerHatch CommanderHatch Sight",
                      "Driver Commander Gunner","TailLight Tube#24",
                      card=Card(35,{"Blade":(55,"x")},{"LegL":(0,-.405,-.54),"LegR":(0,-.405,-.54)})),
    "RivalKatyusha": Row("bm21","wheels",GUN+CABIN+"Sight","Driver CabC CabR","TailLight Tube#40",bed=True,card=Card(35)),

    "FreeWarden": Row("hzj79","wheels",GUN+CABIN+"Gate Glass Bench?","Driver CabC CabR Gunner Passenger*6"),
    "FreeMole": Row("cx3","wheels",BACKHOE,"Driver","TailLight Teeth CabLight"),
    "FreeHauler": Row("kamaz43118","wheels",TRUCK,"Driver CabR Passenger*12",LIT),
    "FreeFieldBus": Row("vicinity","wheels","Glass Door? SideDoor? Mast","Driver CabR Passenger*18"),
    "FreeTank": Row("t62","tracks",GUN+LOADER+"Sight CommanderHatch CoaxEmitter LoaderHatch DriverHatch","Driver Commander Gunner Loader"),
    "FreeIFV": Row("mtlb","tracks",GUN+ROOF+"Emitter_Detail Sight Door? DriverVisor CommanderVisor DriverHatch DeckHatch?",
                   "Driver Commander Gunner Loader Passenger*6","TailLight TwinEmitter"),
    "FreeAmbulance": Row("hiace","wheels",CABIN+"Slider Gate","Driver CabR Medic Passenger*4",LIT+" RoofLight"),
    "FreeBranik": Row("type63","wheels",GUN+CABIN+"Glass Gate","Driver CabC CabR","TailLight Tube#12",card=Card(-35)),
    "FreeSPG9": Row("spg9","wheels",GUN+CABIN+"Glass Gate","Driver CabC CabR Gunner Loader","TailLight Backblast"),
    "FreeScoutDrone": Row("nazgul","air",QUADCOPTER,points=""),
    "FreeReaper": Row("shaheen","air","Gimbal Propeller",points=""),

    # Retired from the game. The editor's checks still open them.
    "FreeDistrictBus": Row("","wheels","",points="",atlas=KIT,editor=True),
    "FreeLogger": Row("","wheels","",points="",atlas=FLEET,editor=True),
    "FreeShunter": Row("","rail","",points="",atlas=KIT,editor=True),
    "FreePassenger": Row("","rail","",points="",atlas=KIT,editor=True),
    "FreeFreight": Row("","rail","",points="",atlas=KIT,editor=True),
}


def joints(text):
    """The names a row's shorthand stands for."""
    for word in text.split():
        for name in (word.replace("?","L"),word.replace("?","R")) if "?" in word else (word,):
            stem,mark,count = name.partition("*") if "*" in name else name.partition("#")
            yield from (f"{stem}{i:0{1+(mark=='#')}}" for i in range(int(count))) if mark else (name,)


BATTERIES = [name for name,row in VEHICLES.items() if row.card]
GUN_CARRIERS = (*BATTERIES,"FreeSPG9")
HELICOPTERS = {name:row for name,row in VEHICLES.items() if row.gear=="rotor"}
TUBES = {name for name,row in VEHICLES.items() if "Tube#" in row.parts+row.points}
AIRCRAFT = ("ScoutDrone","Reaper")


def aisle(freight, name):
    """The load beside seated men: one row of the same cases at their own size, on a pallet cut to it.

    The bed carries two columns. The left one moves to the middle. Whatever lies across both,
    boards and straps, loses the breadth of the other column."""
    from armour import islands
    data = freight.data.copy()
    mesh = bmesh.new()
    mesh.from_mesh(data)
    mesh.verts.ensure_lookup_table()
    pieces = []
    for ids in islands(data):
        points = np.array([data.vertices[i].co for i in ids])
        pieces.append((ids,points,points.min(0),points.max(0)))
    # The bulkiest things on the left are its cases.
    bulk = max((p for p in pieces if p[3][0]<=.02),key=lambda p:np.prod(p[3]-p[2]))
    column = -(bulk[2][0]+bulk[3][0])/2
    kept, spare = [], []
    for ids,points,lo,hi in pieces:
        middle = (lo[0]+hi[0])/2
        side = np.sign(points[:,0] if abs(middle)<.05 else middle)
        points[:,0] -= side*column
        box = np.r_[points.min(0),points.max(0)]
        # A bearer under the gap has nothing left to carry. The right cases now stand where the left ones do.
        if max(-lo[0],hi[0])<column or any(np.allclose(box,other,atol=.01) for other in kept):
            spare.extend(mesh.verts[i] for i in ids)
            continue
        kept.append(box)
        for i,x in zip(ids,points[:,0]):
            mesh.verts[i].co.x = x
    bmesh.ops.delete(mesh,geom=spare,context="VERTS")
    mesh.to_mesh(data)
    mesh.free()
    half = max(abs(v.co.x) for v in data.vertices)
    if not .35<half<.505:
        raise ValueError(f"{name}: a row {2*half:.2f} m wide leaves the men no room for their legs")
    row = bpy.data.objects.new(name,data)
    row.location = freight.location
    return row


class Vehicle(FieldModel):
    """Append protected metre-scale artwork. Export the flattened bind pose."""
    def __init__(self, name):
        self.row = VEHICLES[name]
        super().__init__(name, self.row.atlas or Atlas("Finish"+name, {}))
        self.editor_only = self.row.editor

    def assemble(self, material, group):
        master = self.name
        folder = ROOT/"Art"/"Vehicles"
        with bpy.data.libraries.load(str(folder/(master+".blend"))) as (_, source):
            source.collections = [master]
        rig = source.collections[0]
        if not rig or rig.children:
            raise ValueError(f"{master}: expected a flat collection")
        if self.atlas in (FLEET,KIT):
            forbidden = (3,6,7,56) if self.atlas is FLEET else (0,8,40)
            for data in {o.data for o in rig.objects if o.type=="MESH"}:
                uv = data.uv_layers["Paint"].data
                coords = np.empty((len(uv),2),dtype=np.float32)
                uv.foreach_get("uv",coords.ravel())
                tiles = np.floor(8*coords[:,0])+8*np.floor(8*(1-coords[:,1]))
                if np.isin(tiles,forbidden).any():
                    raise ValueError(f"{data.name}: team marking on a vehicle")
        parts = {obj.name:obj for obj in rig.objects}
        paint = material(self.atlas) if callable(material) else material
        prefix = self.name+"_"

        def marker(tag, point):
            obj = bpy.data.objects.new(prefix+tag, None)
            obj.location = blender(point)
            group.objects.link(obj)

        def check(obj):
            if obj.parent or obj.constraints or obj.modifiers or obj.library or (obj.hide_viewport and not obj.name.startswith("Hit")):
                raise ValueError(f"{obj.name}: bake the joint in local space")
            if min(obj.scale)<=0 or not all(isfinite(x) for row in obj.matrix_basis for x in row):
                raise ValueError(f"{obj.name}: invalid transform")
            if not obj.name.startswith(prefix+"Pad") and obj.matrix_basis.to_quaternion().angle>.0001:
                raise ValueError(f"{obj.name}: apply bind rotation")

        def take(name, kind):
            obj = parts.pop(name,None)
            if not obj or obj.type!=kind:
                raise ValueError(f"{master}: missing {kind} {name}")
            check(obj)
            group.objects.link(obj)
            x,y,z = obj.location
            return Vector((x,z,-y))

        def mesh(tag):
            name = prefix+tag if tag else master
            obj = parts.get(name)
            at = take(name,"MESH")
            if (obj.scale-Vector((1,1,1))).length>.0001 or not obj.data.uv_layers.get("Paint") or not obj.data.polygons:
                raise ValueError(f"{obj.name}: apply scale and provide geometry with Paint UVs")
            if tag.startswith("Roll"):
                vertices = obj.data.vertices
                if abs(max(hypot(v.co.y,v.co.z) for v in vertices)-rig["radius"])>.001:
                    raise ValueError(f"{obj.name}: rolling radius differs from the tyre")
            obj.data.materials.clear()
            obj.data.materials.append(paint)
            return at

        row = self.row
        ground = row.gear!="air"
        at = {tag:mesh(tag) for tag in ("",*("Detail",)*ground,*joints(row.parts),*("Breach","Debris")*(ground and not row.editor))}
        at |= {tag:take(prefix+tag,"EMPTY") for tag in (*("Seat"+seat for seat in joints(row.seats)),*joints(row.points))}
        if row.gear=="tracks":
            self.tracks(rig,mesh,marker,parts)
        elif row.gear=="rotor":
            self.rotors(at)
        elif row.gear=="rail":
            # Wagon axles are solid. The shunter has separate left and right wheels.
            axles = [mesh(f"Wheel{i:02}") for i in range(1,5)]
            for i,p in enumerate(axles):
                if p.y<=0 or abs(p.x)>.001 or i and p.z<=axles[i-1].z:
                    raise ValueError(f"{master}: invalid rail axle {i+1}")
                if master=="FreeShunter" and (mesh(f"Wheel{i+5:02}")-p).length>.001:
                    raise ValueError(f"{master}: split wheelset {i+1}")
        elif row.gear=="wheels":
            count = sum(name.startswith(prefix+"Wheel") for name in parts)
            if count not in (4,6,8):
                raise ValueError(f"{master}: incomplete axles")
            for i in range(count//2):
                left, right = (mesh(f"Wheel{side}{i}") for side in range(2))
                if (left.x>=0 or left.y<=0 or i and left.z<=previous or
                        (right-Vector((-left.x,left.y,left.z))).length>.001):
                    raise ValueError(f"{master}: misaligned wheel pair {i}")
                previous = left.z
        if "Freight" in at:
            freight,gate = at["Freight"],at["Gate"]
            if abs(freight.y-gate.y)>.002 or not at["Canopy"].z<freight.z<at["Bow_Detail"].z<=gate.z:
                raise ValueError(f"{master}: cargo bed and cover disagree with the tailgate")
            group.objects.link(aisle(group.objects[prefix+"Freight"],prefix+"FreightRow"))
        zones = [*("Hull","Engine")*ground, *("TrackL","TrackR")*(ground and row.gear!="rotor"), *("Bed",)*row.bed,
                 *("Cargo",)*("Freight" in at), *(tag for tag in ("Turret","Cab","Boom","Stick","Bucket") if tag in at)]
        for zone in zones:
            box = parts.pop("Hit"+zone,None)
            if not box or box.type!="EMPTY":
                raise ValueError(f"{master}: missing {zone} hit box")
            check(box)
            size = box.scale * box.empty_display_size
            if box.empty_display_type!="CUBE" or min(size)<=0 or not all(map(isfinite,size)):
                raise ValueError(f"{master}: invalid {zone} hit box")
            for suffix, sign in (("Min",-1),("Max",1)):
                x,y,z = box.location+Vector((size.x,-size.y,size.z))*sign
                marker("Hit"+zone+suffix, (x,z,-y))
            bpy.data.objects.remove(box,do_unlink=True)
        if parts:
            raise ValueError(f"{master}: not in its row: {sorted(parts)}")
        bpy.data.collections.remove(rig)

    def rotors(self, at):
        name = self.name

        def disc(tag, blade):
            hub = at[tag]
            roots = [at[key]-hub for key in at if key.startswith(blade) and key[len(blade):].isdigit()]
            for i,root in enumerate(roots):
                a = roots[i-1]
                if (abs(root.y)>.001 or root.length<.01 or abs(root.length-a.length)>.001 or
                        abs(a.normalized().dot(root.normalized())-cos(tau/len(roots)))>.001 or
                        len(roots)>2 and a.cross(root).y*roots[-1].cross(roots[0]).y<=0):
                    raise ValueError(f"{name}: {blade}{i} off the rotor head")
            return hub

        hub = disc("Rotor","Blade")
        if "RotorUpper" in at:
            upper = disc("RotorUpper","UpperBlade")
            if upper.y<=hub.y or hypot(upper.x-hub.x,upper.z-hub.z)>.001:
                raise ValueError(f"{name}: misaligned coaxial rotors")
        elif hub.z>=at["TailRotor"].z:
            raise ValueError(f"{name}: tail rotor in front of mast")
        if "SkidL" in at and (at["SkidL"].x>=0 or at["SkidR"].x<=0):
            raise ValueError(f"{name}: check skid locations")
        if "NoseWheel" in at and at["NoseWheel"].z>=hub.z:
            raise ValueError(f"{name}: nose gear behind mast")
        if "TailWheel" in at and at["TailWheel"].z<=hub.z:
            raise ValueError(f"{name}: check wheel stations")
        if name=="BlackHawk" and (at["TailRotor"].x<=0 or at["TailRotor"].z<=at["TailWheel"].z):
            raise ValueError(f"{name}: check canted tail rotor")
        if name=="Apache" and (at["Gimbal"].z>=hub.z or at["TailRotor"].x>=0 or at["TailRotor"].z>=at["TailWheel"].z):
            raise ValueError(f"{name}: check nose, mast and tail orientation")
        for door,window in (("SliderL","SliderL_Glass"),("SliderR","SliderR_Glass"),("DoorPilot","Pilot_Glass"),("DoorGunner","Gunner_Glass")):
            if window in at and (at[door]-at[window]).length>.001:
                raise ValueError(f"{name}: {door} separated from its window")
        for tag,store in at.items():
            if tag.startswith("Store") and store.x*SIDES[int(tag[5:])%2]<=0:
                raise ValueError(f"{name}: {tag} on wrong wing")

    def tracks(self, rig, mesh, marker, parts):
        pitch, radius, stroke = (rig[k] for k in ("pitch","radius","stroke"))
        if not (0 < pitch and 0 < stroke < radius and isfinite(radius) and rig["teeth"]>0):
            raise ValueError(f"{self.name}: invalid track pitch, wheel radius or suspension stroke")
        mesh("Running_LOD1")
        stations = sum(name.startswith(self.name+"_ArmL") for name in parts)
        for side, sign in zip("LR",SIDES):
            links = 1+sum(name.startswith(self.name+"_Pad"+side) for name in parts)
            if stations<2 or links<2:
                raise ValueError(f"{self.name}: incomplete track or suspension")
            front,rear = sorted((mesh(tag+side+"_Detail") for tag in ("Drive","Idler")),key=lambda p:p.z)
            wheels = []
            for i in range(stations):
                wheel = mesh(f"Roll{'' if side=='L' else side}{i}_Detail")
                pin = mesh(f"Arm{side}{i}_Detail")
                if (abs(wheel.x-front.x)+abs(pin.x-wheel.x)+abs(pin.y-wheel.y)>.001 or
                        wheel.z-pin.z<=stroke or wheels and abs(wheel.y-wheels[0].y)>.001):
                    raise ValueError(f"{self.name}: misaligned swing arm {side}{i} or impossible travel")
                wheels.append(wheel)
            shoes = [mesh(f"Belt{side}_Detail")]+[mesh(f"Pad{side}{i:02}_Detail") for i in range(1,links)]
            r = wheels[0].y-shoes[0].y
            drive_r = shoes[links//2].y-rear.y
            dr = r-drive_r
            perimeter = (rear-front).length + tau*drive_r + wheels[-1].z-wheels[0].z
            for a,b in zip(wheels,wheels[1:]):
                if b.z-a.z<=2*radius:
                    raise ValueError(f"{self.name}: overlapping or reversed wheels on {side}")
            for hub,wheel,sign_z in ((front,wheels[0],-1),(rear,wheels[-1],1)):
                d = hub-wheel
                if d.z*sign_z<=0 or d.length<=max(abs(dr),2*radius-dr):
                    raise ValueError(f"{self.name}: end wheel overlaps a roller on {side}")
                angle = atan2(d.y,abs(d.z))+asin(dr/d.length)
                perimeter += sqrt(d.length_squared-dr*dr)+dr*angle
            if (pitch>=drive_r or sign*front.x<=0 or abs(front.y-rear.y)+abs(front.x-rear.x)>.001 or
                    abs(front.z+rear.z)+abs(shoes[0].z)+abs(wheels[0].z+wheels[-1].z)>.001 or
                    abs(tau*drive_r-pitch*rig["teeth"])>.001 or abs(perimeter-len(shoes)*pitch)>.001):
                raise ValueError(f"{self.name}: {side} track length or drive pitch mismatch")
            for i,shoe in enumerate(shoes):
                if abs(shoe.x-front.x)>.001 or abs((shoe-shoes[i-1]).length-pitch)>.004:
                    raise ValueError(f"{self.name}: disconnected shoe {side}{i}")
        marker("TrackSpec", (pitch,radius,stroke))


def aid():
    return (Vehicle(name) for name,row in VEHICLES.items() if row.editor)


def district():
    return (Vehicle(name) for name,row in VEHICLES.items() if name.startswith("Free") and not row.editor)


def models(rival=False):
    return (Vehicle(name) for name in VEHICLES if not name.startswith("Free") and name.startswith("Rival")==rival)
