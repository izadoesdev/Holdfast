"""Vehicles and the weathered enamel, fabric and hardware shared with field works."""
from functools import lru_cache
from math import cos, sin, pi, hypot, isfinite, tau

import bpy

import numpy as np
from mathutils import Vector
from mathutils.geometry import normal
from PIL import Image, ImageDraw

import marks
from mesh import ROOT, blender, KIT, Atlas, Model, Part, MODELS, UV_INSET, UV_SPAN, authored, circle, paint, rotation

SIDES = (-1, 1)
# Enamel in sun, shade and road dust, then identification paint and canvas.
LIVERIES = {
    "": ("bca481", "8e7c60", "78644c", "286eb1", "938364"),
    "_Rival": ("57664b", "404d3d", "554f3e", "cd502e", "566047"),
    "_Free": ("69776c", "48554d", "876e52", "ce8e32", "8f8469"),
    "_China": ("527576", "354d53", "656457", "519c90", "536660"),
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
    if key=="flag" and suffix!="_Neutral":
        # Both faces of an authored flag use the full UV island, inside the mirrored gutter.
        span = 256-2*GUTTER
        tile.paste(marks.flag(suffix,(span,span)),(GUTTER,GUTTER))
    elif key in ("flag", "band"):
        if rival:
            for a in (56,122):
                draw.polygon([(a,181),(a+29,181),(a+80,75),(a+51,75)],"#ebe9d4")
        elif china:
            marks.star(draw,128,128,85,"#f3d572")
        elif suffix=="_Free":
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
        for suffix in LIVERIES:
            color = surface(key,suffix,vehicle,coords,texture,damage)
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
            obj.hide_render = obj.name.endswith(("_Site", "_Frame", "_Debris", "_Breach", "_Running_LOD1"))
            if obj.name.endswith(("_Debris", "_Breach", "_Running_LOD1")):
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


def wheels(m, stations, track, radius, width, *, casing="Field", centre="Patrol"):
    # The Blender master has a .60 m rolling radius and a .46 m section.
    wheel = authored("RunningGear", casing, centre)
    if abs(max(y*y+z*z for _,y,z in wheel.verts)-.60**2)>.00001:
        raise ValueError(f"{casing}: tread does not match the rolling radius")
    for s in SIDES:
        for i, z in enumerate(stations):
            x = s*track
            p = m.joint(f"Wheel{int(s>0)}{i}", (x,radius,z))
            p.fit(wheel, (x,radius,z), (s*width/.46, radius/.60, radius/.60))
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


def lights(m, x, y, z):
    for s in SIDES:
        m.block((x*s,y,z),(.49,.22,.14),"coal",.03)
        for i, tile in enumerate(("lamp","lamp","amber")):
            u = s*(x-.145+i*.145)
            r = .064 if i<2 else .044
            m.pipe((u,y,z-.056),(u,y,z-.092),r,"steel",cap=tile,n=10)
            m.detail.lathe((u,y,z-.088),(u,y,z-.112),
                           [(0,r*.87),(.55,r*.8),(1,r*.57)],tile,10)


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



def weapon_portrait(role, aft, height, length, elevation):
    """Catalogue silhouettes of BatteryRig in firing position, with full racks."""
    mount = Part(role+"Armament", atlas=FLEET)
    pivot = Vector((0,height,aft))
    tilt = rotation(x=elevation)
    def point(x,y,z):
        return pivot + tilt @ Vector((x,y,z))

    mortar = role=="Badger"
    deck = 2.93 if mortar else 1.36
    mount.rounded((0,deck+.08,aft), (1.93,.2,1.73) if mortar else (2.14,.2,2.38), "armor")
    for sign in SIDES:
        if mortar:
            mount.rounded((sign*.68,height,aft),(.1,.72,1.34),"armor",rot=rotation(z=-sign*21))
            mount.block((sign*.74,height+.17,aft),(.12,.14,1.36),"team",rot=rotation(z=-sign*21))
            mount.rounded((sign*1.13,3.09,.44),(.49,.33,1.46),"crate")
        else:
            for end in SIDES:
                mount.bar((sign*.92,deck+.12,aft+end*1.02),(sign*.42,height-.5,aft+end*.27),.18,.25,"hull")
            mount.rounded((sign*.52,height-.3,aft),(.24,.77,.6),"panel")

    if not mortar:
        mount.rounded((0,height-.57,aft),(1.55,.38,1.18),"alloy")
    if mortar or role=="Sokol":
        radius = .13 if mortar else .17
        mount.lathe(pivot,point(0,0,-length),[(0,radius+.08),(.4,radius+.08),(.42,radius),(.94,radius),
                     (.95,radius+.04),(1,radius+.04)],"steel",top="night")
        if not mortar:
            for sign in SIDES:
                rake = rotation(y=-sign*18)
                mount.rounded((sign*.72,height+.16,aft-.56),(.78,1.09,.11),"hull",rot=rake)
                mount.block((sign*.72,height+.44,aft-.56),(.8,.12,.13),"team",rot=rake)
                mount.pipe(point(sign*.14,.2,0),point(sign*.14,.2,-1.65),.1,"panel",cap="steel")
                mount.rounded(point(.19*sign,0,-length+.27),(.105,.34,.48),"armor",rot=tilt)
    else:
        heavy = role=="Katyusha"
        lanes, pitch, radius = (8,.285,.117) if heavy else (4,.46,.15)
        for i in range(lanes):
            x = (i-(lanes-1)*.5)*pitch
            mount.bar(point(x,0,.4),point(x,0,-length),.13,.12,"steel")
            for y in ((-.19,.19) if heavy else (.18,)):
                mount.pipe(point(x,y,.22),point(x,y,-length+.32),radius,"olive",cap="night")
                mount.pipe(point(x,y,-length+.32),point(x,y,-length),radius,"silver",tip=.02)
        for i in range(4 if heavy else 3):
            z = .2-i*(length-.25)/(3 if heavy else 2)
            mount.block(point(0,0,z),(lanes*pitch,.13,.14),"alloy",rot=tilt)
            for sign in SIDES:
                mount.block(point(sign*lanes*pitch/2,0,z),(.08,.64,.16),"team" if i==0 else "armor",rot=tilt)
        for sign in SIDES:
            x = sign*lanes*pitch/2
            mount.bar(point(x,.29,.27),point(x,.29,-length+.3),.08,.08,"hull")
    return mount


class Vehicle(FieldModel):
    """Append protected metre-scale artwork. Export the flattened bind pose."""
    def __init__(self, name, atlas=FLEET):
        super().__init__(name,atlas)
        self.editor_only = name in AID
        if name=="RivalTank":
            # The original Grom predates the damage meshes in the other masters.
            debris(self,1.91,3.19)
            breach(self,(.31,1.542,1.98),.74)

    def assemble(self, material, group):
        master = "Grom" if self.name=="RivalTank" else self.name
        folder = ROOT/"Art" if master=="Grom" else ROOT/"Art"/"Vehicles"
        with bpy.data.libraries.load(str(folder/(master+".blend"))) as (_, source):
            source.collections = [master]
        rig = source.collections[0]
        if not rig or rig.children:
            raise ValueError(f"{master}: expected a flat collection")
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
            return obj

        def mesh(tag):
            obj = take(prefix+tag if tag else self.name,"MESH")
            if (obj.scale-Vector((1,1,1))).length>.0001 or not obj.data.uv_layers.get("Paint") or not obj.data.polygons:
                raise ValueError(f"{obj.name}: apply scale and provide geometry with Paint UVs")
            if tag.startswith("Roll") and abs(max(hypot(v.co.y,v.co.z) for v in obj.data.vertices)-rig["radius"])>.001:
                raise ValueError(f"{obj.name}: rolling radius differs from the tyre")
            obj.data.materials.clear()
            obj.data.materials.append(paint)
            group.objects.link(obj)
            x,y,z = obj.location
            return Vector((x,z,-y))

        zones = ["Hull","TrackL","TrackR","Engine"]
        mesh("")
        mesh("Detail")
        if self.name.endswith(("Tank","IFV","Warden","AFV")):
            zones.append("Turret")
            for tag in ("Turret","Turret_Detail","Cradle","Emitter"):
                mesh(tag)
        if self.name.endswith("Mole"):
            for tag in ("Cab","Boom","Stick","Bucket"):
                mesh(tag)
                zones.append(tag)
        if self.name.endswith("Hauler"):
            mesh("Freight")
            zones.append("Cargo")
        if self.name.endswith(("Tank","IFV","Mole")):
            self.tracks(rig,mesh,marker,parts)
        elif AID.get(self.name)=="rail":
            # Wagon axles are solid. The shunter has separate left and right wheels.
            axles = [mesh(f"Wheel{i:02}") for i in range(1,5)]
            for i,p in enumerate(axles):
                if p.y<=0 or abs(p.x)>.001 or i and p.z<=axles[i-1].z:
                    raise ValueError(f"{master}: invalid rail axle {i+1}")
                if self.name=="FreeShunter" and (mesh(f"Wheel{i+5:02}")-p).length>.001:
                    raise ValueError(f"{master}: split wheelset {i+1}")
        else:
            count = sum(name.startswith(prefix+"Wheel") for name in parts)
            if count not in (4,6,8):
                raise ValueError(f"{master}: incomplete axles")
            for i in range(count//2):
                left, right = (mesh(f"Wheel{side}{i}") for side in range(2))
                if (left.x>=0 or left.y<=0 or i and left.z<=previous or
                        (right-Vector((-left.x,left.y,left.z))).length>.001):
                    raise ValueError(f"{master}: misaligned wheel pair {i}")
                previous = left.z
        if self.name not in AID and master!="Grom":
            mesh("Breach")
            mesh("Debris")
        for zone in zones:
            box = take("Hit"+zone,"EMPTY")
            size = box.scale * box.empty_display_size
            if box.empty_display_type!="CUBE" or min(size)<=0 or not all(map(isfinite,size)):
                raise ValueError(f"{master}: invalid {zone} hit box")
            for suffix, sign in (("Min",-1),("Max",1)):
                x,y,z = box.location+Vector((size.x,-size.y,size.z))*sign
                marker("Hit"+zone+suffix, (x,z,-y))
            bpy.data.objects.remove(box,do_unlink=True)
        for name in list(parts):
            if not name.startswith(prefix) or "." in name or name.startswith((prefix+"Hit",prefix+"Wheel")):
                raise ValueError(f"{master}: unbound or duplicated joint {name}")
            if parts[name].type=="EMPTY":
                group.objects.link(take(name,"EMPTY"))
            else:
                mesh(name[len(prefix):])
        bpy.data.collections.remove(rig)
        for part in self.parts[1:]:
            part.object(paint,group)

    def tracks(self, rig, mesh, marker, parts):
        pitch, radius, stroke = (rig[k] for k in ("pitch","radius","stroke"))
        if not (0 < pitch < radius and 0 < stroke < radius and isfinite(radius) and rig["teeth"]>0):
            raise ValueError(f"{self.name}: invalid track pitch, wheel radius or suspension stroke")
        mesh("Running_LOD1")
        stations = sum(name.startswith(self.name+"_ArmL") for name in parts)
        if stations not in (5,6):
            raise ValueError(f"{self.name}: unsupported road wheel count {stations}")
        for side, sign in zip("LR",SIDES):
            front = mesh("Drive"+side+"_Detail")
            rear = mesh("Idler"+side+"_Detail")
            wheels = []
            for i in range(stations):
                wheel = mesh(f"Roll{'' if side=='L' else side}{i}_Detail")
                pin = mesh(f"Arm{side}{i}_Detail")
                if (abs(wheel.x-front.x)+abs(pin.x-wheel.x)+abs(pin.y-wheel.y)>.001 or
                        wheel.z-pin.z<=stroke or wheels and abs(wheel.y-wheels[0].y)>.001):
                    raise ValueError(f"{self.name}: misaligned swing arm {side}{i} or impossible travel")
                wheels.append(wheel)
            shoes = [mesh(f"Belt{side}_Detail")]+[mesh(f"Pad{side}{i:02}_Detail") for i in range(1,64)]
            r = wheels[0].y-shoes[0].y
            hubs = [front,*wheels,rear]
            perimeter = (rear-front).length + tau*r
            for a,b in zip(hubs,hubs[1:]):
                if b.z<=a.z or (b-a).length<=2*radius:
                    raise ValueError(f"{self.name}: overlapping or reversed wheels on {side}")
                perimeter += (b-a).length
            if (sign*front.x<=0 or abs(front.y-rear.y)+abs(front.x-rear.x)>.001 or
                    abs(front.z+rear.z)+abs(shoes[0].z)+abs(wheels[0].z+wheels[-1].z)>.001 or
                    abs(tau*r-pitch*rig["teeth"])>.001 or abs(perimeter-len(shoes)*pitch)>.001):
                raise ValueError(f"{self.name}: {side} track length or drive pitch mismatch")
            for i,shoe in enumerate(shoes):
                if abs(shoe.x-front.x)>.001 or abs((shoe-shoes[i-1]).length-pitch)>.004:
                    raise ValueError(f"{self.name}: disconnected shoe {side}{i}")
        marker("TrackSpec", (pitch,radius,stroke))


AID = {"FreeDistrictBus":"municipal", "FreeLogger":"cars", "FreePassenger":"rail",
       "FreeFreight":"rail", "FreeShunter":"rail"}


def aid():
    for name in AID:
        yield Vehicle(name, FLEET if name=="FreeLogger" else KIT)


def district():
    for name in ("FreeWarden","FreeMole","FreeHauler","FreeFieldBus"):
        yield Vehicle(name)


def models(rival=False):
    for name in ("Warden","Mole","Hauler","Tank","IFV","AFV","Ambulance","Workshop"):
        yield Vehicle(("Rival" if rival else "")+name)
