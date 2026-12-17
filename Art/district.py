"""Rural infrastructure at Alder reach. Each prop has its own UV'd mesh."""
from collections import namedtuple
from hashlib import sha256
from functools import cache
import json
from math import atan2, cos, degrees, pi, radians, sin, tan
from random import Random

import bpy
import mesh
import numpy as np
from mathutils import Vector
from PIL import Image

from hud import output
from interior import STAIRS, TOP, UPPER, UPPER_WINDOWS, furnish_barn, furnish_house
from mesh import Atlas, Model, MODELS, RESOURCES, Part, UV_INSET, UV_SPAN, rotation
from paint import SWATCHES, image, noise, rgb
from valley import brush

FINISHES = {name: SWATCHES[name] for name in (
    "alloy","bag","bark","brick","canvas","cargo","crate","cream","crete","glass",
    "lamp","log","night","plank","red","roof","rust","steel","straw","trim","vent",
    "web","wood","zinc")}
FINISHES.update(plaster="bdb198", clay="905842", timber="867056", decking="887460",
                brick="92604a", roof="646960", log="655344", wood="847156", rust="804f3e",
                fabric="5d6458", rug="7a4a3a")  # upholstery and rugs; appended so other tiles keep their places


class VillageAtlas(Atlas):
    """Metres per swatch on unsplit faces. A short chimney gets a few
    bricks across, and a slat gets a strip of grain along its long axis.
    Walls with openings and round parts keep their continuous UV islands."""
    sizes = {"brick":(6.4,3.25), "clay":(3.75,6.4), "roof":(4.4,7.3),
             "zinc":(3.2,2.6), "timber":(4.6,3), "plank":(2.45,.94),
             "log":(3.2,.62), "wood":(2.1,.49), "bark":(2.1,.54)}

    def quad(self, tile, verts, ids):
        if tile not in self.sizes:
            return super().quad(tile, verts, ids)
        a,b,c,d = (Vector(verts[i]) for i in ids)
        edges = ((b-a+c-d)*.5,(d-a+c-b)*.5)
        # In roof paint U runs down the pitch. Individual pieces can
        # be turned through 90 degrees or laid on the opposite slope.
        if tile=="brick":
            swap = abs(edges[0].y)>abs(edges[1].y)
        elif tile in ("clay","roof","zinc"):
            swap = abs(edges[0].y)<=abs(edges[1].y)
        else:
            swap = edges[0].length<edges[1].length
        u,v = edges[::-1] if swap else edges
        w,h = self.sizes[tile]
        du,dv = min(1,u.length/w),min(1,v.length/h)
        # Sample a different section of the same material on neighbouring
        # boards. Keep mortar courses level around all four chimney faces.
        center=(a+b+c+d)*.25
        x = (1-du)*((center.x*.71+center.z*.39+center.y*1.67)%1)
        y = (1-dv)*(.5 if tile=="brick" else (center.z*.54+center.x*.37+center.y*.83)%1)
        if tile in ("clay","roof","zinc") and u.y>0:
            x,du=x+du,-du
        if tile=="brick" and v.y>0:
            y,dv=y+dv,-dv
        corners = ((0,0),(0,1),(1,1),(1,0)) if swap else ((0,0),(1,0),(1,1),(0,1))
        return [(x+s*du,y+t*dv) for s,t in corners]


VILLAGE = VillageAtlas("Village", FINISHES, 6)


@cache
def village_sheet():
    # Walls already project their UVs continuously across the window and door cuts.
    # Relief is independent of albedo so stains and grain do not emboss the surfaces.
    rng = np.random.default_rng(373)
    weather = np.random.default_rng(119)
    n = 320
    sheet = Image.new("RGB",(n*VILLAGE.columns,n*VILLAGE.rows))
    normals = Image.new("RGB",sheet.size)
    y,x = np.mgrid[:n,:n]/n
    # Work in the visible part of each swatch. Continue the pattern into the
    # padding so downsampling never adds a contrasting line at an edge.
    u0,v0 = (x-UV_INSET)/UV_SPAN,(y-UV_INSET)/UV_SPAN
    edge = np.minimum.reduce([u0,v0,1-u0,1-v0])

    def grain(cols,rows=None):
        return noise(rng,n,n,cols,rows)

    for name,(i,j) in VILLAGE.tiles.items():
        base = rgb(FINISHES[name])
        cloud = grain(5)*.61+grain(14)*.39+grain(49)*.31
        grit = rng.normal(0,1,(n,n))
        tone = cloud*18+grit*5
        height = grit*.018
        if name in ("plaster","brick","timber","cargo"):
            tone -= np.clip((y-.65)*3+grain(41,6)*.14,0,1)*44
            tone -= np.clip((.25-y)*5,0,1)*26
        if name in ("brick","clay"):
            # On roof planes U runs from ridge to eave. Pantile flutes line
            # up across the courses, while masonry has a staggered bond.
            clay = name=="clay"
            u,v = (v0*27,u0*12) if clay else (u0*26,v0*36)
            u += .025*cloud
            v += .039*cloud
            if not clay:
                u += .5*(np.floor(v)%2)
            course = rng.uniform(-1,1,(45,35))[np.floor(v).astype(int)+4,np.floor(u).astype(int)+3]
            body = rgb("c28156" if clay else "a75d43")
            base = base+(body-base)*np.maximum(0,course)[:,:,None]
            tone += 14*course
            if clay:
                # A narrow convex roll over a wide concave pan. A little
                # kiln colour survives on the noses between darker laps.
                roll = np.exp(-22*(u%1-.5)**2)
                lip = (v+.057*roll+.031*course)%1
                gap = np.exp(-lip*12)
                tone += 23*roll+13*lip-42*gap-9+9*(lip>.903)
                height += .89*roll+.57*lip+.13*course-.15*gap
            else:
                joint = np.minimum(.465-abs(u%1-.5), (.43-abs(v%1-.5))*.76)
                face = np.clip(joint*12+.096*grit+.14,0,1)
                mortar = rgb("b0a08a") + cloud[:,:,None]*7
                base += (mortar-base)*(1-face)[:,:,None]
                tone += 5*grit*face-17*np.exp(-8*abs(joint-.045))
                height += face*(.53+.17*course+.05*grit)
        if name in ("timber","wood","log","plank","bark","decking","crate"):
            tone += grain(7,119)*15+grain(5,51)*14
            # Tapered growth rings bow around knots and pull apart at split grain.
            rings = 66*y+cloud
            for a,b in ((.28,.38),(.74,.81)):
                radius = np.hypot(6*(x-a),24*(y-b))
                rings += 3*np.exp(-radius)*np.sign(y-b)
                tone += (12*np.cos(11*radius)-18)*np.exp(-radius)
            fibre = np.sin(2*pi*rings)
            tone += 6*fibre
            height += .048*fibre-.18*((fibre<-.83)&(cloud>.38))
            if name in ("timber","plank","crate","decking"):
                pitch = {"timber":21,"plank":6,"crate":7,"decking":3}[name]
                seam = v0*pitch+.019*cloud
                tone += rng.uniform(-12,11,pitch)[np.floor(seam).astype(int)%pitch]
                joint = abs((seam+.5)%1-.5)
                tone += 12*np.exp(-((joint-.086)*30)**2)-39*np.exp(-(joint*18)**2)
                height += .32*np.clip(joint*11,0,1)
                # Recessed iron nails at both ends of the short boards.
                if name in ("plank","crate","decking"):
                    head = np.hypot((np.minimum(u0,1-u0)-.063)*n, (joint-.26)*n/pitch)
                    tone += np.where(head<1.68,-57,0)+np.where((head>1.68)&(head<2.4),24,0)
                    height -= .27*np.clip(2.3-head,0,1)
        if name in ("roof","cargo","zinc","vent"):
            seam = x*59 if name=="cargo" else y*(47 if name=="roof" else 9)
            fold = np.cos(2*pi*seam)
            height += .23*fold
            tone += fold*8+grain(7,92)*7
            tone -= (seam%7<.21)*18
        if name in ("rust","steel","alloy","zinc","roof","cargo"):
            patina = cloud+grain(27,5)*.24+grit*.09
            base = base+(rgb("764a34")-base)*(patina>.72)[:,:,None]*.72
        if name in ("plaster","brick","timber"):
            runoff = noise(weather,n,n,72,5)
            damp = np.clip((y-.73)*5+cloud*.47+runoff*.25,0,1)
            base = base+(rgb("716c4d")-base)*damp[:,:,None]*.48
            tone -= np.maximum(0,runoff)*np.clip(.54-y,0,1)*31
            # Mineral haze just above the damp line, then ochre runoff
            # down individual channels below the eaves.
            chalk = np.exp(-((v0-.829-.038*cloud-.017*runoff)*18)**2)
            tone += 15*chalk-11*np.clip(1-13*v0,0,1)
            base += (rgb("856744")-base)*(np.clip(runoff-.32,0,1)*np.maximum(.74-v0,0)*.54)[:,:,None]
            if name=="plaster":
                # Chipped limewash with bits of masonry showing at the foot.
                chips = cloud+.23*runoff+.11*grit+.53*damp
                mortar = ((y*38%1<.16)|((x*28+.5*np.floor(y*38))%1<.08))
                worn = np.clip((chips-.74)*6,0,1)
                brick = rgb("a47255")+mortar[:,:,None]*42
                base += (brick-base)*worn[:,:,None]
                height -= .35*worn+.15*worn*mortar
                tone += 13*((chips>.65)&(chips<.74))
        if name in ("clay","roof"):
            streak = noise(weather,n,n,6,83)
            stain = np.clip(.97*cloud+streak*.38+grit*.08-.31,0,1)
            base = base+(rgb("606337" if name=="clay" else "914829")-base)*stain[:,:,None]
            # Lichen colonies follow damp seams and gather at the eaves.
            crust = .67*cloud+.46*noise(weather,n,n,19)+.25*noise(weather,n,n,85)+.08*grit
            crust += .37*u0**3 + (.24*gap if name=="clay" else .11*fold)
            moss = np.clip(5*(crust-.68),0,1)
            base += (rgb("737343")-base)*moss[:,:,None]
            tone += 23*((crust>.625)&(crust<.68))-11*moss
            height += (.23+.058*grit)*moss
            if name=="roof":
                # Lap joints, sheet-to-sheet variation and paired fixing rows.
                panel = y*8
                tone += weather.uniform(-13,12,8)[panel.astype(int)]
                fixing = (panel%1<.085)&(abs((x*4+.5)%1-.5)<.022)
                tone += fixing*36-19*(x*4%1<.03)
                height += .24*fixing+.13*(x*4%1)
        if name in ("bag","fabric","rug","canvas"):
            weave = np.sin(x*2*pi*114)*np.sin(y*2*pi*107)
            tone += weave*9
            height += .064*weave
            if name=="rug":
                edge = np.minimum.reduce([x,y,1-x,1-y])-UV_INSET
                border = (edge>.035)&(edge<.13)
                diamonds = np.abs((x*9)%1-.5)+np.abs((y*9)%1-.5)
                tone += np.where(border,32,-6)*(diamonds<.42)
                tone += 42*((edge>.138)&(edge<.156))-24*((edge>.018)&(edge<.035))
        if name=="glass":
            # Cool skylight above a soft, uneven reflected tree line.
            sky = np.clip((.52-y+grain(6)*.095)*10,0,1)
            base = base+(rgb("748a91")-base)*sky[:,:,None]*.67
            tone = (1-y)*15-9+noise(weather,n,n,72,3)*4
            # Keep the panes smooth except for the rolled putty along the frame.
            rim = np.clip((.055-edge)*26,0,1)
            tone -= rim*13
            height = .63*rim+.04*grain(4)
        if name=="decking":
            # Raised grain around the splits in the bridge planks.
            knots = np.sin(53*x+5*cloud)*np.exp(-((y-.56)*11)**2)
            split = noise(weather,n,n,6,132)+.32*knots
            tone += knots*11-42*(split>.79)
            height -= np.maximum(split-.57,0)*.42
        if name=="crete":
            pores = (grit+cloud*.4)>1.51
            tone -= pores*25+np.maximum(0,cloud)*13
            height -= pores*.11
            stone = noise(weather,n,n,97)+.14*grit
            fleck = np.clip((abs(stone)-.56)*4,0,1)
            tone += 21*fleck*np.sign(stone)
            height += .116*fleck
        if name in ("red","cream","canvas","bag","fabric"):
            line = np.exp(-((edge-.035)*119)**2)
            tone += 8*grain(7,62)-12*line
            height += .13*line
        if name=="straw":
            tone += grain(87,7)*26
        offset = (i*n,j*n)
        sheet.paste(image(base+tone[:,:,None]),offset)
        gy,gx = np.gradient(height)
        normal = np.stack([-1.54*gx,1.54*gy,np.ones_like(gx)],axis=2)
        normal /= np.linalg.norm(normal,axis=2,keepdims=True)
        normals.paste(image(127.5+127.5*normal),offset)
    sheet.save(MODELS/"Village.png")
    normals.save(MODELS/"Village_Normal.png")


def farm_fingerprint(parts, target):
    """Include the entire house so a change outside the dormers also forces a bake."""
    digest = sha256((mesh.ROOT/"Art"/"Dormers.blend").read_bytes())
    for part in parts:
        data = (part.name, part.atlas.name, part.pivot, part.verts, part.faces, part.uvs, part.smooth)
        digest.update(json.dumps(data, default=list, allow_nan=False).encode())
    digest.update(target.read_bytes())
    return digest.hexdigest()


class BuildingMesh(Model):
    def export(self, material):
        # Reuse the reviewed triangles without skipping the Village sheet or masonry survey.
        target = MODELS / f"{self.name}.fbx"
        reviewed = "8af1cd06ef5b8091e7b931aee0d6a14a9a73f6169f333dd1f749a6e2a397d4ff"
        if self.name != "Farm" or not target.is_file() or farm_fingerprint(self.parts, target) != reviewed:
            return super().export(material)
        group = bpy.data.collections.new(self.name)
        bpy.context.scene.collection.children.link(group)
        for part in self.parts:
            part.object(material, group)
        bpy.context.view_layer.update()
        return group


class Building(BuildingMesh):
    def __init__(self,name):
        super().__init__(name,VILLAGE)

    def export(self,material):
        village_sheet()
        group = super().export(material)
        if hasattr(self, "shell"):
            self.save_masonry()
        return group

    def save_masonry(self):
        """A partial model bake replaces only its own collision survey."""
        path = RESOURCES/"Masonry.json"
        previous = path.read_text() if path.exists() else None
        models = {p["name"]: p for p in json.loads(previous)["models"]} if previous is not None else {}
        rooms = [box for part in self.parts if part.name.endswith("Rooms0")
                 for box in getattr(part, "partitions", ())]
        model = {"name": self.name}
        for key, boxes in {**self.shell, "rooms": rooms}.items():
            # Opposite corners in model metres, ordered so Unity can clip directly.
            model[key] = [round(end(axis), 5) for box in boxes for end in (min,max) for axis in zip(*box)]
        models[self.name] = model
        rows = [json.dumps(models[k], separators=(",",":")) for k in sorted(models)]
        data = '{"models":[\n'+',\n'.join(rows)+'\n]}\n'
        if data != previous:
            with output(path) as ready:
                ready.write_text(data)


ORIGIN = (0, 0, 0)
FRAME, PROUD = .065, .03  # window frame bar width; how far frames stand out of the wall face
# Wreckage of an enterable building: blast holes (wall, s, y, width, height), lowered wall tops
# {wall: [(s0, s1, height)]}, windows blown out with their frames {(wall, s)}, and debris paints.
Damage = namedtuple("Damage", "blasts broken blown debris")
INTACT = Damage((), {}, frozenset(), ())


def spread(p, axis, side, lo, hi, band):
    """Tile coordinates of a box corner, oriented like the faces of an unsplit block. Tops of
    split walls take one thin band of the tile running along their length (axis `band`)."""
    t = [min(1, max(0, (p[i]-lo[i])/(hi[i]-lo[i]))) for i in range(3)]
    if axis == 1:
        return (t[0], t[2]) if band is None else (t[band], .47+.06*t[2-band])
    u = t[2-axis]
    return (1-u if (axis == 0) == bool(side) else u), 1-t[1]


def box(m, lo, hi, tile, paint=None, *, open_top=False):
    """Axis-aligned box between two corners. `paint` stretches one tile over a larger box, so a
    wall split around its openings keeps the paint of the solid block it replaces."""
    lo, hi = Vector(tuple(map(min, lo, hi))), Vector(tuple(map(max, lo, hi)))
    if min(hi-lo) < 1e-4:
        return
    band = None if paint is None else 0 if hi.x-lo.x >= hi.z-lo.z else 2
    plo, phi = paint or (lo, hi)
    k = len(m.verts)
    m.verts.extend(Vector((x, y, z)) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z))
    for axis in range(3):
        a, b = (i for i in range(3) if i != axis)
        for side in (0, 1):
            if open_top and axis==1 and side:
                continue
            ids = []
            for i, j in ((0, 0), (0, 1), (1, 1), (1, 0)):
                bit = [0, 0, 0]
                bit[axis], bit[a], bit[b] = side, i, j
                ids.append(k + 4*bit[0] + 2*bit[1] + bit[2])
            p = [m.verts[i] for i in ids]
            if ((p[1]-p[0]).cross(p[2]-p[1])[axis] > 0) != bool(side):
                ids.reverse()
            uv = None if paint is None and tile in VILLAGE.sizes else [
                spread(m.verts[i], axis, side, plo, phi, band) for i in ids]
            m.face(tuple(ids), tile, uv)


def ragged(s, y, width, height):
    """A blast hole as overlapping rectangles, so its outline steps like broken masonry."""
    return [(s+a*width, s+b*width, y+c*height, y+d*height) for a, b, c, d in
            ((-.42, .4, -.38, .36), (-.5, -.12, -.12, .26), (.12, .5, -.3, .12),
             (-.2, .26, .3, .5), (-.32, .06, -.5, -.3))]


def bag(m, p, length, height, depth, tile, turn):
    """One sandbag: a soft hexagonal pillow, left open underneath where it rests."""
    rot, k = rotation(0, turn), len(m.verts)
    for y, r in ((-.5, .55), (0, 1), (.5, .55)):
        m.verts.extend(Vector(p) + rot @ Vector((length/2*r*cos(i*pi/3), height*y, depth/2*r*sin(i*pi/3)))
                       for i in range(6))
    for ring in (k, k+6):
        for i in range(6):
            a, b = ring+i, ring+(i+1) % 6
            m.smooth.append(len(m.faces))
            m.face((a, a+6, b+6, b), tile)
    m.face(tuple(range(k+17, k+11, -1)), tile)


def sandbags(m, start, end, base, courses, rng):
    """Staggered courses of sandbags laid from start to end (model points; y is ignored)."""
    run = Vector((end[0]-start[0], end[2]-start[2]))
    count = max(1, round(run.length/.55))
    turn = degrees(atan2(-run.y, run.x))
    for row in range(courses):
        for i in range(count - row % 2 if count > 1 else 1):
            k = (i+.5+.5*(row % 2 if count > 1 else 0))/count
            bag(m, (start[0]+run.x*k, base+.11+.19*row, start[2]+run.y*k), run.length/count*rng.uniform(1.06, 1.2),
                .22, rng.uniform(.32, .36), "canvas" if rng.random() < .3 else "bag", turn+rng.uniform(-7, 7))


class Wall:
    """A straight wall: s runs along it in model x or z, n points out of the building."""

    def __init__(self, along, plane, out, span, thickness):
        self.along, self.plane, self.out, self.span, self.t = along, plane, out, span, thickness

    def at(self, s, y, n=0):
        p = [s, y, s]
        p[2-self.along] = self.plane + self.out*n
        return Vector(p)

    def size(self, ds, dy, dn):
        return (ds, dy, dn) if self.along == 0 else (dn, dy, ds)

    def turn(self, angle):
        """A rotation within the wall's own plane."""
        return rotation(z=angle) if self.along == 0 else rotation(x=angle)

    def slab(self, m, s0, s1, y0, y1, n0, n1, tile, paint=None, survey=None):
        a, b = self.at(s0, y0, n0), self.at(s1, y1, n1)
        if survey is not None:
            survey.append((a,b))
        box(m, a, b, tile, paint)

    def solids(self, holes, bottom, top):
        """Continuous rectangles of wall left after cutting openings and broken edges."""
        lo, hi = self.span
        cuts = sorted({lo, hi, *(c for h in holes for c in h[:2] if lo < c < hi)})
        laid = {}
        for a, b in zip(cuts, cuts[1:]):
            mid = (a+b)/2
            solid = [(bottom, top)]
            for s0, s1, h0, h1 in holes:
                if s0 < mid < s1:
                    solid = [piece for y0, y1 in solid
                             for piece in ((y0, min(y1, h0)), (max(y0, h1), y1)) if piece[1]-piece[0] > 1e-3]
            for span in [k for k in laid if k not in solid]:
                yield laid.pop(span), a, *span
            for span in solid:
                laid.setdefault(span, a)
        for span, a in laid.items():
            yield a, hi, *span


class Shell:
    """A hollow building on a slab that soldiers can enter: walls laid around real openings, plus
    the parts the game toggles as it is fortified or wrecked. Model space; the door side is -Z."""

    def __init__(self, width, depth, floor, top, tile, solid, base=-.16, plinth=.08, clear=.16):
        """tile paints the walls as if they were still the solid block `solid` (lo, hi corners);
        base is the footing's underside, plinth how far it stands out, clear how far corner
        sandbags keep off the walls."""
        t = .22
        x, z = width/2, depth/2
        self.width, self.depth, self.floor, self.top, self.t = width, depth, floor, top, t
        self.tile, self.solid, self.base, self.plinth, self.clear = tile, solid, base, plinth, clear
        self.walls = {"front": Wall(0, -z+t/2, -1, (-x, x), t), "back": Wall(0, z-t/2, 1, (-x, x), t),
                      "left": Wall(2, -x+t/2, -1, (-z+t, z-t), t), "right": Wall(2, x-t/2, 1, (-z+t, z-t), t)}
        self.holes = {name: [] for name in self.walls}
        self.windows, self.doorway, self.standoff = [], None, {}
        self.eaves, self.shutters = [], False
        # A second storey: (underside of its floor, top of its floor, eaves), and what it adds
        # outside (eave beams, downpipes) as upper_trim(part, damage).
        self.storey, self.upper_trim = None, None

    def level(self, low):
        """0 for a ground-floor opening, 1 for one in the upper storey."""
        return int(self.storey is not None and low > self.storey[0])

    def window(self, wall, s, width, low, high, frame, bars):
        """An opening from low to high; bars are (axis "v"/"h", fraction across, paint)."""
        self.holes[wall].append((s-width/2, s+width/2, low, high))
        self.windows.append((wall, s, width, low, high, frame, bars))

    def door(self, wall, s, width, height):
        head = self.floor+height
        opening = (s-width/2, s+width/2, self.floor, head)
        self.holes[wall].append(opening)
        self.doorway = self.walls[wall], opening
        return head

    def door_frame(self, m, jamb=0):
        """Fit the head between existing posts, or give it its own pair of jambs."""
        wall, (a, b, base, head) = self.doorway
        out = self.t/2
        if jamb:
            for edge, side in ((a, -1), (b, 1)):
                wall.slab(m, edge, edge+side*jamb, base, head, out, out+.06, "timber")
        wall.slab(m, a-jamb, b+jamb, head, head+.075, out, out+.08, "timber")

    def height(self, wall, s, damage, width=0):
        """Lowest surviving wall top across a fitting, or at a single point."""
        top = self.storey[2] if self.storey else self.top
        return min((h for a, b, h in damage.broken.get(wall, ())
                    if a < s+width/2 and b > s-width/2), default=top)

    def assemble(self, m, trim, roof, ruin, damage, shores, seed):
        """The root shell and the parts the game toggles, all sharing the model origin. A
        second storey stays in the root shell, so from afar the house is one mesh as before;
        `_Ground` and `_Upper` split it for when the game cuts the upper floor away to show
        the one below, and the upper floor has its own detail, sandbags, boards and wreck."""
        m.shell = self.survey = {"intact": [], "damaged": [], "floors": [], "bags": [], "boards": []}
        self.survey["floors"].append(((-self.width/2,self.base,-self.depth/2),
                                      (self.width/2,self.floor,self.depth/2)))
        rng = Random(seed)
        self.lay(m, trim, INTACT, rng, m.joint("Glass", ORIGIN))
        if self.storey:
            self.lay_upper(m, INTACT, m.joint("Upper_Glass", ORIGIN))
        self.fittings(m.detail, 0)
        roof(m.joint("Roof", ORIGIN))
        self.sandbag(m.joint("Sandbags", ORIGIN), rng, 0)
        self.bunker(m.joint("Bunker", ORIGIN), shores, rng, 0)
        self.lay(m.joint("ShellDamaged", ORIGIN), trim, damage, rng)
        ruin(m.joint("RoofDamaged", ORIGIN))
        self.rubble(m.joint("Rubble", ORIGIN), damage, rng)
        if self.storey:
            scrap = Part("Scrap", atlas=m.atlas)  # panes are already in the glass parts
            self.lay(m.joint("Ground", ORIGIN), trim, INTACT, rng, scrap)
            self.lay_upper(m.joint("Upper", ORIGIN), INTACT, scrap)
            m.upper_detail=m.joint("Upper_Detail", ORIGIN)
            self.fittings(m.upper_detail, 1)
            self.sandbag(m.joint("Upper_Sandbags", ORIGIN), rng, 1)
            self.bunker(m.joint("Upper_Bunker", ORIGIN), (), rng, 1)
            self.lay_upper(m.joint("Upper_ShellDamaged", ORIGIN), damage)
        return m

    def lay(self, m, trim, damage, rng, panes=None):
        """Footing ring, plank floor flush with its top, walls and windows; trim(part, damage) adds
        the building's own fittings."""
        x, z, t, e = self.width/2, self.depth/2, self.t, self.plinth
        ix, iz = x-t, z-t
        paint = ((-x-e, self.base, -z-e), (x+e, self.floor, z+e))
        for s in (-1, 1):
            box(m, (-x-e, self.base, s*(z+e)), (x+e, self.floor, s*iz), "crete", paint)
            box(m, (s*(x+e), self.base, -iz), (s*ix, self.floor, iz), "crete", paint)
        strips = round(2*iz/.9)
        for i in range(strips):
            box(m, (-ix, self.floor-.06, iz*(2*i/strips-1)), (ix, self.floor, iz*(2*(i+1)/strips-1)), "plank")
        self.masonry(m, damage, 0, self.solid, panes)
        trim(m, damage)
        if damage is not INTACT:
            self.strew(m, damage.debris, rng)

    def lay_upper(self, m, damage, panes=None):
        """The upper storey: its floor over the ground-floor rooms with the stairwell left open,
        a beam round the house at floor level, and walls up to the eaves. Over a stretch of
        ground-floor wall that damage broke, the wall above is gone."""
        under, floor, top = self.storey
        x, z, t = self.width/2, self.depth/2, self.t
        ix, iz = x-t, z-t
        sx0, sx1, sz0, sz1 = STAIRS
        for lo, hi in (((-ix, -iz), (sx0, iz)), ((sx1, -iz), (ix, iz)), ((sx0, -iz), (sx1, sz0)), ((sx0, sz1), (sx1, iz))):
            box(m, (lo[0], under, lo[1]), (hi[0], floor, hi[1]), "plank")
            if damage is INTACT and not m.name.endswith("_Upper"):
                self.survey["floors"].append(((lo[0], under, lo[1]), (hi[0], floor, hi[1])))
        self.masonry(m, damage, 1, ((-x, under, -z), (x, top, z)), panes)
        if self.upper_trim:
            self.upper_trim(m, damage)

    def masonry(self, m, damage, storey, paint, panes):
        """Run the wall and its floor beam only where the wall reaches this storey."""
        bottom, top = (self.storey[0], self.storey[2]) if storey else (self.floor, self.top)
        # Both cutaway meshes duplicate the intact shell.
        survey = None if m.name.endswith(("_Ground","_Upper")) else self.survey["intact" if damage is INTACT else "damaged"]
        for name, wall in self.walls.items():
            blasts = [r for w, s, y, a, b in damage.blasts if w == name for r in ragged(s, y, a, b)]
            lost = [(a, b, h, top) for a, b, h in damage.broken.get(name, ())]
            for rect in wall.solids(self.holes[name]+blasts+lost, bottom, top):
                wall.slab(m, *rect, -self.t/2, self.t/2, self.tile, paint, survey)
            if storey:
                # Return around intact corners only. Side walls stop inside the end walls.
                lo, hi = wall.span
                e = PROUD+.05
                extra = self.t if wall.along==2 else e
                for a, b, _, _ in wall.solids(lost, bottom, self.storey[1]):
                    wall.slab(m, a-extra if a==lo else a, b+extra if b==hi else b,
                              bottom-.02, bottom+.16, self.t/2, self.t/2+e, "timber")
        self.glaze(m, damage, storey, panes)

    def fittings(self, m, storey):
        """Window joinery and rainwater fittings on the intact building."""
        out = self.t/2
        top_storey = 1 if self.storey else 0
        for name, s, width, low, high, tile, bars in self.windows:
            if self.level(low) != storey:
                continue
            wall = self.walls[name]
            wall.slab(m, s-width/2-.07, s+width/2+.07, low-.07, low-.005, out, out+.11, "crete")
            wall.slab(m, s-width/2-.05, s+width/2+.05, high+.005, high+.09, out, out+.05, "timber" if tile == "wood" else tile)
            if self.shutters:
                for side in (-1, 1):
                    a = s+side*(width/2+.06)
                    # Fold the panels narrower where adjoining windows share a pier.
                    pier = side*((wall.span[1] if side>0 else wall.span[0])-a)
                    span = min([width*.5,pier-.065]+[abs(other-s)/2-width/2-.075
                               for face,other,_,bottom,*_rest in self.windows
                               if face==name and bottom==low and (other-s)*side>0])
                    if span < .09:
                        continue
                    left,right = sorted((a,a+side*span))
                    # Recessed panel between the stiles and two steel pintles.
                    wall.slab(m,left,right,low+.02,high-.02,out+.01,out+.041,"wood")
                    for edge in (left+.024,right-.024):
                        wall.slab(m,edge-.021,edge+.021,low+.02,high-.02,out+.04,out+.055,"timber")
                    for k in (.3, .7):
                        y=low+k*(high-low)
                        wall.slab(m,left+.016,right-.016,y-.028,y+.028,out+.041,out+.064,"trim")
                        wall.slab(m,a-.026,a+.026,y-.064,y+.064,out+.041,out+.085,"steel")
        for name, y0, reach, run in self.eaves:
            wall = self.walls[name]
            at, side = wall.at, wall.along==2
            # Stand the pipes clear of the projecting side cornices.
            gutter = out+reach
            face = out+(.27 if side else .157)
            if storey==top_storey:
                m.pipe(at(-run,y0,gutter), at(run,y0,gutter), .075, "zinc", n=8)
                for i in range(-3,4):
                    s = (run-.34)*i/3
                    m.bar(at(s,y0-.05,gutter), at(s,y0+.074,out), .05, .049, "trim")
            # Keep side pipes in the pier between the corner and the first window.
            end = self.depth/2-.68 if side else run-.286
            for s in (-end, end):
                path = []
                if storey==top_storey:
                    path.extend([at(s,y0,gutter), at(s,y0-.24,face)])
                if self.storey:
                    path.append(at(s,self.top,face))  # both halves meet at the cut
                if not storey:
                    if self.shutters and name=="front" and s<0:
                        path.extend([at(s,1.11,face), (-2.65,.99,-3.38), (-2.65,.88,-3.38)])
                    else:
                        path.extend([at(s,.3,face), at(s,.095,face+.148)])
                m.tube(path,.045,"zinc",7)
                for y in (self.floor_of(storey)+.83,path[0][1]-.48):
                    wall.slab(m, s-.039, s+.039, y-.03, y+.03, out, face, "steel")
                    m.pipe(at(s,y-.038,face),at(s,y+.038,face),.062,"trim",n=7)

    def glaze(self, m, damage, storey, panes=None):
        """Frames lining each window with a pane near the outer face. In a wrecked building each
        window in turn loses its head and hangs its bars, keeps a shard of glass, or loses a jamb
        that ends up wedged across the opening; blown windows are bare holes. Whole panes go in
        `panes` when given. The pane and its crossbars are one removable sash;
        only the surrounding jambs, sill and lintel belong to the wall."""
        t, f = self.t, FRAME
        for i, (name, s, width, low, high, tile, bars) in enumerate(self.windows):
            if self.level(low) != storey or (name, s) in damage.blown or high > self.height(name, s, damage, width):
                continue
            wall, a, b = self.walls[name], s-width/2, s+width/2
            harm = i % 3 if damage is not INTACT else -1
            frame = [(a, a+f, low, high), (b-f, b, low, high), (a+f, b-f, low, low+f), (a+f, b-f, high-f, high)]
            if harm == 0:
                frame.pop()
            if harm == 2:
                frame.pop(1)
                m.block(wall.at(s, (low+high)/2, t/2-.02), wall.size(f, ((b-a)**2+(high-low)**2)**.5-.2, .07),
                        tile, rot=wall.turn(degrees(atan2(b-a, high-low))))
            for s0, s1, y0, y1 in frame:
                wall.slab(m, s0, s1, y0, y1, -t/2, t/2+PROUD, tile)
            pane = {-1: high-f, 1: low+f+.3*(high-low)}.get(harm)
            if pane:
                wall.slab(panes or m, a+f, b-f, low+f, pane, t/2-.05, t/2-.03, "glass")
            hang = harm == 0
            for axis, k, paint in bars if harm < 1 else ():
                if axis == "v":
                    centre, size = wall.at(a+k*width, (low+high)/2, t/2-.035), (.06, high-low-2*f, .09)
                else:
                    centre, size = wall.at(s, low+k*(high-low), t/2-.035), (width-2*f, .07, .09)
                (panes or m).block(centre-Vector((0, .14*hang, 0)), wall.size(*size), paint, rot=wall.turn(32*hang))

    def strew(self, m, tiles, rng):
        """Broken masonry and loose boards across the floor."""
        ix, iz = self.width/2-self.t-.35, self.depth/2-self.t-.35
        for i in range(min(30, int(ix*iz*2.2))):
            board = i % 6 == 5
            size = (rng.uniform(1, 1.7), .045, .2) if board else \
                (rng.uniform(.16, .5), rng.uniform(.07, .2), rng.uniform(.14, .38))
            m.block((rng.uniform(-ix, ix), self.floor+size[1]*.42, rng.uniform(-iz, iz)), size,
                    "plank" if board else tiles[i % len(tiles)],
                    rot=rotation(rng.uniform(-12, 12), rng.uniform(0, 180), rng.uniform(-12, 12)))

    def floor_of(self, storey):
        return self.storey[1] if storey else self.floor

    def sandbag(self, m, rng, storey):
        """Fortification 1: inside every window a bank of sandbags built up from the floor, its
        top two courses standing in the opening above the sill, so whoever holds the window
        kneels behind them; and an L outside the door."""
        t = self.t
        for name, s, width, low, high, *_ in self.windows:
            if self.level(low) != storey:
                continue
            wall, base = self.walls[name], low-.14
            start = len(m.verts)
            wall.slab(m, s-width/2-.1, s+width/2+.1, self.floor_of(storey), base, -t/2-.35, -t/2-.03, "bag")
            sandbags(m, wall.at(s-width/2-.1, 0, -t/2-.19), wall.at(s+width/2+.1, 0, -t/2-.19), base, 2, rng)
            # One continuous bank up to the crest of the actual upper course.
            self.survey["bags"].append(m.verts[start:])
        if storey:
            return
        wall, (a, b, _, _) = self.doorway
        side, end, near, far = a-.6, b+.2, t/2+.3, t/2+1.6
        sandbags(m, wall.at(side, 0, near), wall.at(side, 0, far-.22), 0, 3, rng)
        sandbags(m, wall.at(side-.2, 0, far), wall.at(end, 0, far), 0, 3, rng)

    def bunker(self, m, shores, rng, storey):
        """Fortification 2: boards over the windows leaving a firing slit just over the sandbags,
        propped from inside by two posts and a head beam; raking shores against the walls
        (at s, standing off any trim), and sandbags built up around the corners."""
        t, out = self.t, self.t/2+PROUD
        for name, s, width, low, high, *_ in self.windows:
            if self.level(low) != storey:
                continue
            wall, slit = self.walls[name], low+.3
            for a,b in ((low-.04,slit), (slit+.16,high+.04)):
                wall.slab(m, s-width/2-.07, s+width/2+.07, a,b, out+.005, out+.045, "plank",
                          survey=self.survey["boards"])
            for k in (.33, .67):
                wall.slab(m, s-width/2-.04, s+width/2+.04, slit+.16+k*(high-slit-.16)-.03,
                          slit+.16+k*(high-slit-.16)+.03, out+.045, out+.07, "timber")
            floor = self.floor_of(storey)
            for side in (-1, 1):
                a = s+side*(width/2+.05)
                wall.slab(m, a-.05, a+.05, floor, high+.12, -t/2-.12, -t/2-.01, "log")
            wall.slab(m, s-width/2-.12, s+width/2+.12, high+.02, high+.12, -t/2-.13, -t/2-.01, "log")
        if storey:
            return
        for name, s in shores:
            wall = self.walls[name]
            face = t/2 + self.standoff.get(name, 0)
            wall.slab(m, s-.09, s+.09, self.floor+.6, self.floor+2.3, face, face+.07, "wood")
            wall.slab(m, s-.14, s+.14, -.03, .1, face+.95, face+1.5, "wood")
            m.bar(wall.at(s, .08, face+1.3), wall.at(s, self.floor+2.05, face+.14), .14, .14, "log")
        x, z, c = self.width/2, self.depth/2, self.clear+.17
        for sx in (-1, 1):
            for sz in (-1, 1):
                sandbags(m, (sx*(x-.7), 0, sz*(z+c)), (sx*(x+c+.2), 0, sz*(z+c)), 0, 3, rng)
                sandbags(m, (sx*(x+c), 0, sz*(z-1.05)), (sx*(x+c), 0, sz*(z+c-.2)), 0, 3, rng)

    def rubble(self, m, damage, rng):
        """Spill below every blast hole and fallen stretch of wall, with boards thrown wider."""
        t, tiles = self.t, damage.debris
        spots = [(w, s, a) for w, s, y, a, b in damage.blasts]
        spots += [(w, (s0+s1)/2, s1-s0) for w, run in damage.broken.items() for s0, s1, h in run if h < self.top-.5]
        for name, s, reach in spots:
            wall = self.walls[name]
            m.bulb(wall.at(s, -.12, t/2+.5), (.5*reach+.3, .38, .5*reach+.3), tiles[0], 7, 4,
                   rotation(0, rng.uniform(0, 90)), lambda: rng.uniform(.72, 1.18))
            for i in range(9):
                size = (rng.uniform(.15, .45), rng.uniform(.08, .22), rng.uniform(.12, .35))
                m.block(wall.at(s+rng.uniform(-1, 1)*(.6*reach+.3), size[1]*.35, t/2+rng.uniform(.25, 1.5)), size,
                        tiles[i % len(tiles)], rot=rotation(rng.uniform(-20, 20), rng.uniform(0, 180), rng.uniform(-20, 20)))
        for wall in (self.walls[name] for name in ("front", "left", "right")):  # the back has stacked stores
            for _ in range(2):
                s = rng.uniform(*wall.span)
                m.block(wall.at(s, .04, t/2+rng.uniform(.7, 2.2)), (rng.uniform(1, 1.8), .045, .2), "plank",
                        rot=rotation(rng.uniform(-5, 5), rng.uniform(0, 180), rng.uniform(-5, 5)))


def crates(m, x, z, floor):
    box(m, (x-.75, floor, z-.35), (x+.05, floor+.7, z+.4), "crate")
    box(m, (x+.1, floor, z-.3), (x+.75, floor+.55, z+.32), "crate")
    box(m, (x-.6, floor+.7, z-.25), (x-.05, floor+1.15, z+.3), "cargo")


def shed():
    m = Building("Hangar")
    shell = Shell(8.2, 12.7, .12, 3.83, "cargo", ((-4.1, -.47, -6.35), (4.1, 3.83, 6.35)),
                  base=-.45, plinth=.06, clear=.22)
    bars = [("v", .5-.627/1.64, "steel"), ("v", .5, "steel"), ("v", .5+.627/1.64, "steel"), ("h", .5, "alloy")]
    for z in range(-5, 6, 2):
        for side in ("left", "right"):
            shell.window(side, z, 1.64, 2.005, 3.205, "alloy", bars)
    shell.door("front", 0, 2.6, 2.88)
    shell.standoff = {"left": .185, "right": .185}
    shell.eaves = [(side, 3.72, .15, 4.3) for side in ("front", "back")]
    damage = Damage(blasts=[("right", -5, 1, 1.25, 1), ("left", 1, 1, 1.2, 1.1), ("back", -1.5, 1.8, 1.6, 1.4)],
                    broken={"right": [(1.9, 2.6, 3.45), (2.6, 4, 2.4), (4, 5.3, 1.6), (5.3, 6.13, 2.2)],
                            "back": [(2.4, 3.3, 3.2), (3.3, 4.1, 2.2)]},
                    blown={("right", 3), ("right", 5)}, debris=("crete", "cargo", "zinc", "plank"))
    hole = 1.9  # the +X roof slope is torn open behind z = hole, over the broken back corner

    def trim(part, damage):
        for s, side in ((-1, "left"), (1, "right")):
            for z in range(-5, 6, 2):
                top = min(3.83, shell.height(side, z-.98, damage))
                box(part, (s*4.0955, -.546, z-1.042), (s*4.2845, top, z-.918), "trim")
            box(part, (s*1.3, -.05, -6.47), (s*3.3, 3.3, -6.35), "plank")
            part.bar((s*1.42, .101, -6.5), (s*3.18, 3.159, -6.5), .147, .06, "steel")
            part.block((s*3.612, 2.576, -6.45), (.163, .24, .167), "lamp")
        part.block((0, 3.475, -6.598), (7.128, .176, .513), "alloy", top="zinc")
        crates(part, 0, 0, .12)

    def slats(part, broken):
        for s in (-1, 1):
            for i in range(16):
                z = i*.827-6.22
                if broken and s > 0 and z > hole:
                    continue
                part.block((s*2.163, 4.61, z), (4.813, .115, .827), "roof", rot=rotation(0, 0, -s*21.8))
                for x in (1.5, 3.21):
                    part.block((s*x, 5.56-.4*x, z), (1.63+.28*sin(i), .115, .812),
                               "zinc" if i % 5 or x < 3 else "roof", rot=rotation(0, 0, -s*21.8))

    def roof(part):
        # A continuous loft profile sits under the metal skin without stepped
        # gables breaking through the roof or skylights.
        part.hull([(3.77,8.19,12.653,0,0,0),(5.46,.06,12.653,0,0,0)],"rust")
        slats(part, False)
        # Clerestory strips break up the long zinc sheets. The frame follows
        # the pitch, with a cap over the seam between both halves.
        for s in (-1,1):
            for z in (-2.48,0,2.48):
                tilt=rotation(0,0,-s*21.8)
                part.block((s*2.18,4.726,z),(1.44,.108,1.84),"trim",rot=tilt)
                for i in (-1,0,1):
                    part.block((s*2.21,4.8,z+i*.565),(1.279,.052,.506),"glass",rot=tilt)
        part.pipe((0,5.6,-6.71),(0,5.6,6.71),.132,"steel",n=8)
        for z in (-4.62, 4.62):
            part.block((0, 5.619, z), (1.212, .644, 1.59), "vent")
            for j in range(3):
                part.block((0,5.652+j*.098,z),(1.298,.041,1.684),"alloy")
            part.block((0, 5.97, z), (1.373, .181, 1.774), "zinc", .062)

    def ruin(part):
        # Hollow courses: the visible treads on each slope, the gable ends and the ridge.
        for j in range(13):
            half, y = 4.096-j*.29, 3.82+j*.141
            if j == 12:
                box(part, (-half, y-.081, -6.3265), (half, y+.081, 6.3265), "rust")
                continue
            for s in (-1, 1):
                box(part, (s*half, y-.081, -6.3265), (s*(half-.34), y+.081, hole if s > 0 else 6.3265), "rust")
            box(part, (.34-half, y-.081, -6.3265), (half-.34, y+.081, -6.1065), "rust")
            box(part, (.34-half, y-.081, 6.1065), (min(half-.34, 2.4), y+.081, 6.3265), "rust")
        slats(part, True)
        part.block((0, 5.619, -4.62), (1.212, .644, 1.59), "vent")
        part.block((0, 5.97, -4.62), (1.373, .181, 1.774), "zinc", .062)
        part.block((-.25, 5.5, 4.62), (1.212, .644, 1.59), "vent", rot=rotation(0, 9, 14))
        # Exposed rafters under the torn slope, snapped where the wall below gave way.

        def under(x):
            return 5.413-.4*x-.075
        for z, reach in ((2.45, 2.6), (3.55, 1.5), (5.75, 2.1)):
            part.bar((.15, under(.15), z), (reach, under(reach), z), .14, .08, "steel")
        part.bar((.15, under(.15), 4.65), (3.1, .2, 4.1), .14, .08, "steel")
        box(part, (1.33, under(1.4)-.2, hole), (1.47, under(1.4)-.06, 4.1), "steel")
        part.block((1.19, 4.03, 2.3), (3.37, .115, .833), "roof", rot=rotation(0, 0, -51.8))
        part.block((5.2, .1, 4.2), (1.9, .06, .9), "zinc", rot=rotation(4, 28, -3))
        part.block((5.0, .2, 6.9), (1.7, .06, .85), "roof", rot=rotation(-9, -15, 6))

    shell.assemble(m, trim, roof, ruin, damage,
                   [(side, z) for side in ("left", "right") for z in (-3.98, .02, 4.02)]
                   + [("back", -2), ("back", 2)], seed=53)
    shell.door_frame(m.detail)
    # Carriages on the sheltered rail, with separate rollers and grab bars.
    m.detail.block((0,3.338,-6.532),(7.032,.082,.096),"trim")
    for side in (-1,1):
        for offset in (1.56,3.11):
            x=side*offset
            m.detail.block((x,3.225,-6.539),(.103,.256,.169),"steel")
            m.detail.pipe((x,3.351,-6.568),(x,3.351,-6.658),.083,"alloy",cap="zinc",n=8)
        x=side*1.537
        m.detail.tube([(x,1.26,-6.424),(x,1.26,-6.62),(x,1.716,-6.62),(x,1.716,-6.424)],.032,"alloy")
        for y in (.296,2.933):
            m.detail.block((side*2.31,y,-6.554),(1.961,.131,.049),"trim")
    return m


def crossarm():
    pole = Building("Utility")
    for m in (pole, pole.joint("LOD1", ORIGIN)):
        m.lathe((0,-.45,0),(0,7.48,0),[(0,.17),(.6,.14),(1,.092)],"log",10 if m is pole else 6)
        for y in (6.13,7.176):
            m.block((0,y,0),(2.361,.122,.154),"wood",.02)
            for s in (-1,1):
                m.bar((s*.86,y,0),(0,y-.69,0),.063,.063,"alloy")
                for x in (s,s*.45):
                    if m is pole:
                        m.lathe((x,y+.06,0),(x,y+.3,0),[(0,.035),(.15,.09),(.3,.05),(.45,.09),(.6,.05),(.75,.08),(1,.03)],"cream",7)
                    else:
                        m.pipe((x,y+.06,0),(x,y+.3,0),.081,"cream",n=5)
        m.block((.237,5.46,0),(.457,.728,.48),"steel",.05,top="zinc")
    m=pole
    for y in (6.13,7.176):
        m.block((0,y,0),(.288,.184,.272),"alloy",.019)
        m.pipe((0,y,-.15),(0,y,.15),.046,"zinc",n=6)
    # Two drooping insulated leads loop out around the arm, clear of the braces.
    for s in (-1,1):
        x=.264+s*.104
        m.pipe((x,5.81,0),(x,5.96,0),.052,"cream",n=6)
        m.tube([(x,5.95,0),(x,5.993,s*.153),(s*.4,5.89,s*.25),
                (s*.51,5.86,s*.27),(s*.62,6.03,s*.217),(s*.56,6.312,s*.141),
                (s*.45,6.36,0)],.022,"trim",5)
    for i in range(5):
        m.block((.237,5.2+i*.11,.264),(.42,.035,.064),"alloy",.01)
    m.block((.237,5.8,0),(.508,.064,.53),"zinc",.038)
    for y in (5.19,5.68):
        m.pipe((0,y,0),(0,y+.06,0),.175,"alloy",n=9)
    m.block((0,2.04,-.144),(.178,.266,.036),"cream",.013)
    m.block((0,2.09,-.166),(.121,.075,.024),"red")
    for y in (.36,.86):
        m.pipe((0,y,0),(0,y+.063,0),.176,"rust",n=9)
    return m


def tank():
    m = Building("Cistern")
    cistern(m,True)
    cistern(m.joint("LOD1",ORIGIN),False)
    return m


def cistern(m,near):
    for s in (-1,1):
        for k in (-1,1):
            m.bar((s*1.84,-.51,k*1.84),(s*1.31,6.73,k*1.31),.24,.24,"alloy")
            m.block((s*1.8,-.062,k*1.8),(.47,.514,.47),"crete",.048)
            if near:
                m.block((s*1.79,.21,k*1.79),(.404,.073,.404),"rust")
        m.bar((s*1.83,.62,-1.71),(s*1.365,6.37,1.383),.146,.118,"rust")
        m.bar((-1.818,.631,s*1.833),(1.38,6.38,s*1.367),.109,.154,"rust")
        m.bar((s*1.553,3.39,-1.57),(s*1.553,3.39,1.57),.123,.12,"alloy")
        m.bar((-1.57,3.39,s*1.553),(1.57,3.39,s*1.553),.123,.12,"alloy")
    n=24 if near else 16
    m.pipe((0,6.39,0),(0,6.7,0),2.349,"alloy",n=n)
    m.pipe((0,6.7,0),(0,9.569,0),2.224,"rust",n=n)
    m.pipe((0,9.54,0),(0,10.571,0),2.364,"zinc",.231,n=n)
    m.pipe((0,10.54,0),(0,10.78,0),.29,"alloy",n=12)
    m.pipe((0,10.78,0),(0,10.88,0),.39,"zinc",.23,n=12)
    m.pipe((.74,-.2,0),(.74,6.48,0),.106,"steel",n=8)
    for y in (7,8.1,9.31):
        m.pipe((0,y,0),(0,y+.116,0),2.278,"trim",n=n)
    for x in (-.284,.284):
        m.pipe((x,0,-2.39),(x,9.72,-2.39),.053,"steel",n=6)
    # A service walk around the tank, with an opening at the ladder.
    for i in range(24):
        if i in (11,12): continue
        # Taper the planks towards the wall so their top faces never overlap.
        m.sweep([[(r*sin(i*pi/12+a),y,r*cos(i*pi/12+a))
                  for r,a in ((2.19,.002),(2.19,pi/12-.002),(2.75,pi/12-.002),(2.75,.002))]
                 for y in (6.516,6.604)],"decking")
    for i in range(-11,12,2):
        x,z=sin(i*pi/12),cos(i*pi/12)
        m.bar((2.09*x,6.4,2.09*z),(2.73*x,6.51,2.73*z),.075,.075,"rust")
        m.pipe((2.71*x,6.57,2.71*z),(2.71*x,7.49,2.71*z),.039,"steel",n=5)
    for y in (7,7.48):
        m.tube([(2.71*sin(i*pi/12),y,2.71*cos(i*pi/12)) for i in range(-11,12)],.033,"alloy",5)
    for j in range(28):
        m.bar((-.29,.193+j*.341,-2.39),(.29,.193+j*.341,-2.39),.055,.057,"steel")
    for x in (-.284,.284):
        for y in (6.47,8.19,9.38):
            m.bar((x,y,-2.39),(x,y,-2.14),.068,.092,"steel")
    if not near:
        return
    for i in range(12):
        x,z=sin(i*pi/6),cos(i*pi/6)
        m.bar((.234*x,10.578,.234*z),(2.361*x,9.552,2.361*z),.055,.059,"steel")
    for y in (.47,3.32,6.21):
        m.pipe((.74,y,0),(.74,y+.088,0),.159,"rust",n=8)
    # A service ladder on stand-offs. Fasten the cage to the rails and
    # turn the handholds over the eave onto the roof.
    for s in (-1,1):
        x=s*.284
        m.bar((x,.31,-2.39),(s*1.79,.31,-1.79),.113,.11,"steel")
        m.bar((x,3.39,-2.39),(s*1.553,3.39,-1.553),.113,.11,"steel")
        m.tube([(x,9.7,-2.39),(x,9.893,-2.34),(x,9.95,-2.23),(x,9.97,-1.95),
                (x,9.794,-1.805)],.052,"steel",6)
    for y in (2.6,3.9,5.2,6.5,7.8,9.1):
        m.tube([(.42*cos(i*pi/8),y,-2.34-.59*sin(i*pi/8)) for i in range(9)],.031,"zinc",5)
        m.bar((-.42,y,-2.34),(.42,y,-2.34),.047,.058,"steel")
    for i in (2,4,6):
        z=-2.34-.59*sin(i*pi/8)
        m.pipe((.42*cos(i*pi/8),2.6,z),(.42*cos(i*pi/8),9.1,z),.023,"rust",n=5)


def rail():
    m = Building("SplitRail")
    for x in (-1.72,1.72):
        m.lathe((x,-.34,0),(x+.02*x,1.13,.01),[(0,.07),(.9,.065),(1,.05)],"log",7)
        m.pipe((x*1.02,1.128,.01),(x*1.02,1.147,.01),.054,"wood",n=7)
        for y in (.41,.88):
            # The repair straps follow the sag in the split rails.
            h=y+(.018 if x>0 else -.024)
            m.block((x,h,-.116),(.066,.158,.028),"rust")
            m.pipe((x,h,-.123),(x,h,-.142),.022,"steel",n=5)
    for y in (.41,.88):
        m.tube([(-1.85,y-.02,-.06),(-.68,y-.041,-.073),(.42,y-.019,-.058),(1.85,y+.02,-.06)],
               [.054,.069,.062,.046],"wood",6,smooth=False)
    # Keep the same span, ground clearance and walk-through gaps for each run.
    paddock=m.joint("Paddock",ORIGIN)
    paling=m.joint("Paling",ORIGIN)
    for x in (-1.71,1.71):
        for part in (paddock,paling):
            part.hull([(-.29,.15,.16,.012,x,0),(1.04,.15,.16,.012,x,0),
                       (1.13,.082,.087,.009,x,0)],"log",top="wood")
        for y in (.24,.92):
            paddock.block((x*.921,y,-.131),(.372,.072,.023),"alloy")
            paddock.pipe((x,y-.105,-.136),(x,y+.105,-.136),.038,"steel",n=6)
    for y in (.24,.58,.92):
        paddock.block((0,y,-.094),(3.56,.139,.063),"plank")
    paddock.bar((-1.65,.2,.092),(1.65,.97,.092),.087,.047,"wood")
    for sign in (-1,1):
        paddock.bar((sign*1.65,.585-sign*.385,.092),(sign*.043,.585-sign*.01,.092),.087,.047,"timber")
    for y in (.28,.75):
        paling.block((0,y,-.086),(3.56,.089,.082),"log")
    for j in range(-8,9):
        x=j*.192
        h=.96+.065*sin(j*4.37)
        lean=.026*sin(j*2.2)
        paling.hull([(.044,.124,.049,0,x,-.15),(h,.124,.049,0,x+lean,-.15),
                     (h+.106,.018,.049,0,x+lean,-.15)],"wood" if j%5 else "plank",top="timber")
    return m


def ruin():
    m = Building("Ruin")
    rng = Random(61)
    for i in range(92):
        x,z = rng.uniform(-3.16,3.16),rng.uniform(-3.16,3.16)
        m.block((x,rng.uniform(-.118,.235),z),(.49,.39,.385),rng.choice(["crete","brick","plank"]),
                rot=rotation(rng.uniform(-29,29),i*77,7),top="crete" if i%3==1 else "brick")
    for i in range(13):
        k = 4.05-.253*i
        m.block((k*.5-3,.17+i*.223,2.441),(k,.234,.434),"brick",top="crete")
        m.block((-2.89,.17+i*.223,2.51-k*.78),(.336,.23,k*1.56),"brick",top="crete")
    # A broken corner with the last rafter resting on its brick seat.
    m.block((-2.78,3.014,2.426),(.503,.228,.409),"brick",.037)
    m.bar((-2.81,3.198,2.37),(2.65,.05,-1.61),.25,.21,"bark")
    d=m.detail
    for i in range(1,13,2):
        k=4.05-.253*i
        d.block((k-2.921,.17+i*.223,2.434),(.188,.195,.371),"brick",.024)
        d.block((-2.9,.17+i*.223,2.44-k*1.56),(.323,.195,.161),"clay",.026)
    # Slates and a timber shutter lie among the masonry at ground level.
    for i in range(13):
        d.block((rng.uniform(-2.72,2.72),.054,rng.uniform(-2.79,2.79)),(.427,.081,.292),
                "clay" if i%3 else "roof",rot=rotation(rng.uniform(17,41),i*93,-8))
    for j in range(4):
        d.block((-.705+j*.174,.149,-2.546),(.166,.077,.978),"wood",rot=rotation(16,0,0))
    for z in (-2.873,-2.216):
        d.block((-.44,.206-(z+2.546)*tan(radians(16)),z),(.72,.052,.085),"trim",rot=rotation(16,0,0))
    return m


def waypost():
    m=Building("Waypost")
    m.hull([(-.18,.188,.19,.018,0,0),(.73,.147,.144,.012,0,0),
            (.79,.092,.09,.01,0,0)],"cream")
    m.block((0,.57,0),(.164,.196,.161),"trim",.014)
    m.block((0,.039,0),(.237,.178,.235),"crete",.027)
    for s in (-1,1):
        m.block((0,.575,s*.084),(.103,.066,.018),"red" if s>0 else "lamp")
    sign=m.joint("Fingerpost",ORIGIN)
    sign.pipe((0,-.22,0),(0,2.57,0),.087,"log",tip=.065,n=7)
    sign.pipe((0,2.55,0),(0,2.68,0),.12,"zinc",tip=.025,n=7)
    for s in (-1,1):
        y=2.07+s*.21
        # Arrow-shaped boards with two different trail marks, readable from
        # either approach. Reverse the contour on the left-pointing arm.
        sign.sweep([[(s*x,y+h,z) for x,h in ((-.245,-.167),(-.245,.167),(.861,.167),
                                              (1.025,0),(.861,-.167))[::s]]
                    for z in (-.053,.053)],"wood")
        for face in (-1,1):
            z=face*.063
            sign.block((s*.329,y,z),(1.084,.273,.027),"cream")
            sign.pipe((0,y,z),(0,y,face*.102),.039,"alloy",n=6)
            for k in (-1,1):
                sign.bar((s*.689,y+k*.092,z*1.29),(s*.818,y,z*1.29),.046,.036,"red")
            h=.068 if s>0 else .034
            for i in range(4):
                sign.bar((s*(.155+.117*i),y-h,z*1.27),
                         (s*(.272+.117*i),y+h,z*1.27),.037,.027,"trim")
                h=-h
    return m


def riverboat(m,workboat):
    # Keel, flared sides and the sheer of a raised bow. +Z points forward.
    width=.84 if workboat else .62
    stations=[(-1.83,.76,.38),(-1.3,.95,.36),(-.33,1,.34),(.68,.93,.37),(1.49,.53,.48),(2,.054,.58)]
    rings=[]
    for z,w,y in stations:
        r=w*width
        section=[(r,y,z),(r*.68,-.17,z),(0,-.29,z),(-r*.68,-.17,z),(-r,y,z)]
        if not workboat:
            section.extend([(-r*.88,y,z),(-r*.72,.095,z),(r*.72,.095,z),(r*.88,y,z)])
        rings.append(section)
    deck={4:"decking"} if workboat else {4:"wood",5:"log",6:"decking",7:"log",8:"wood"}
    m.sweep(rings,"red" if workboat else "rust",side={(i,j):tile for j,tile in deck.items() for i in range(5)})
    for s in (-1,1):
        for height,r,tile in ((0,.05,"wood"),(-.096,.041,"cream")):
            m.tube([(s*w*width,y+height,z) for z,w,y in stations],r,tile,6)
    if workboat:
        m.block((0,.78,.29),(1.31,.88,1.48),"cream",.083)
        for s in (-1,1):
            m.block((s*.658,.952,.29),(.033,.434,1.196),"glass")
            m.block((s*.677,.952,.31),(.051,.452,.06),"wood")
            m.block((s*.289,.958,1.04),(.512,.43,.052),"glass")
            m.block((s*.668,.713,.29),(.071,.057,1.343),"red")
            m.block((s*.668,1.172,.29),(.071,.052,1.343),"wood")
            m.block((s*.67,1.365,.763),(.124,.106,.163),"red" if s<0 else "trim")
            # Tether each rubber fender to its own cleat on the tapering stern.
            for z,x in ((-1.4,.769),(-.79,.82)):
                m.block((s*x,.412,z),(.091,.078,.189),"steel")
                m.tube([(s*x,.434,z-.07),(s*.834,.459,z),(s*.844,.316,z)],.021,"straw",5)
                m.pipe((s*.792,.245,z),(s*.882,.245,z),.171,"trim",cap="night",n=10)
                m.pipe((s*.879,.245,z),(s*.893,.245,z),.083,"rust",n=8)
        m.block((0,1.262,.269),(1.55,.119,1.72),"roof",.06)
        m.block((0,.705,1.032),(1.199,.063,.106),"red")
        m.block((0,1.187,1.072),(1.25,.056,.134),"wood")
        m.block((0,.951,-.459),(1.095,.39,.047),"glass")
        m.block((0,.951,-.489),(.06,.416,.029),"wood")
        m.block((-.28,1.345,.064),(.72,.076,.724),"cream",.044,top="glass")
        m.block((-.28,1.389,.064),(.044,.026,.711),"wood")
        # A life ring lies flat beside the skylight.
        m.tube([(.399+.224*cos(i*pi/8),1.376,.01+.224*sin(i*pi/8))
                for i in range(17)],.061,"red",6)
        for i in range(4):
            x,z=cos(i*pi/2),sin(i*pi/2)
            m.bar((.399+.224*x-.043*z,1.376,.01+.224*z+.043*x),
                  (.399+.224*x+.043*z,1.376,.01+.224*z-.043*x),.137,.137,"cream",.032)
        for s in (-1,1):
            m.tube([(s*.684,.379,.94),(s*.684,.667,.94),(s*.389,.722,1.57),
                    (s*.085,.734,1.887),(s*.085,.53,1.887)],.024,"steel",5)
        m.pipe((.438,.329,-.687),(.438,1.58,-.687),.09,"alloy",cap="night",n=8)
        m.pipe((.438,1.479,-.687),(.438,1.556,-.687),.112,"rust",n=8)
        m.pipe((0,1.31,.49),(0,1.77,.49),.034,"steel",n=6)
        m.bulb((0,1.78,.49),(.076,.083,.076),"lamp",6,4)
        m.block((-.24,.61,-1.161),(.761,.492,.84),"crate",.047)
        for x in (-.448,-.032):
            m.block((x,.86,-1.161),(.059,.036,.876),"web")
            for z in (-1.582,-.74):
                m.block((x,.61,z),(.059,.49,.028),"web")
    else:
        # Fit the thwarts to the sheer so the oars rest on the seats.
        for z,w in ((-1.1,1.092),(-.12,1.127),(.81,.977)):
            m.block((0,.403,z),(w,.09,.239),"plank",.018)
            for s in (-1,1):
                m.block((s*(w*.5-.073),.309,z),(.119,.146,.173),"log")
        for s in (-1,1):
            m.pipe((s*.17,.469,-1.29),(s*.334,.479,.93),.032,"wood",n=6)
            m.block((s*.156,.469,-1.456),(.152,.037,.464),"cream",.038)
            m.pipe((s*.307,.479,.563),(s*.316,.479,.671),.045,"rust",n=6)
        m.pipe((-.356,.213,-.682),(.356,.213,-.682),.128,"canvas",n=9)
        for x in (-.23,.19):
            m.pipe((x,.213,-.682),(x+.057,.213,-.682),.136,"web",n=9)


def landing():
    m=Building("Landing")
    for style in ("Open","Boathouse","NetLoft"):
        covered=style!="Open"
        loft=style=="NetLoft"
        pier=m.joint(style,ORIGIN) if covered else m
        for i in range(18):
            z=-.42+i*.21
            pier.block((0,.344,z),(3.46 if covered or i>=12 else 1.39,.127,.198),
                       "decking" if i%4 else "wood")
        for s in (-1,1):
            for z in (.23,2.97):
                x=s*(1.53 if covered or z>1 else .554)
                pier.pipe((x,-2,z),(x,.79,z),.124,"log",cap="wood",n=8)
                pier.pipe((x,.594,z),(x,.672,z),.132,"steel",n=8)
                pier.bar((x,-.38,z),(x*.381,.204,z),.113,.139,"timber")
            pier.block((s*.52,.194,1.32),(.153,.21,3.87),"log")
            # The skiff bobs separately. Lead the lines down into the water
            # behind its gunwale instead of leaving a loose end in mid-air.
            pier.tube([(s*1.53,.617,2.97),(s*1.492,.429,3.277),
                       (s*1.421,.209,3.434),(s*1.286,-.049,3.717)],.026,"straw",5)
            if covered:
                pier.block((s*1.397,.194,1.32),(.167,.21,3.872),"log")
        for z in (.23,2.208,2.97):
            pier.block((0,.153,z),(3.319 if covered or z>1 else 1.242,.217,.176),"timber")
        pier.block((0,.247,-.659),(1.46,.157,.381),"log")
        if covered:
            for s in (-1,1):
                pier.block((s*1.41,1.45,1.36),(.127,2.107,2.14),"plaster" if loft else "timber")
                pier.block((s*1.41,1.62,1.39),(.156,.669,.934),"glass")
                pier.block((s*1.42,1.62,1.39),(.18,.69,.059),"wood")
                pier.block((s*.814,2.76,1.347),(1.84,.142,2.71),"clay" if loft else "roof",rot=rotation(0,0,-s*22))
                pier.block((s*1.013,1.44,2.406),(.743,2.11,.107),"red")
                pier.bar((s*.73,.57,2.482),(s*1.27,2.3,2.482),.087,.061,"wood")
                for y in (.591,2.307):
                    pier.block((s*1.158,y,2.477),(.435,.068,.059),"alloy")
                pier.block((s*1.414,1.438,2.423),(.129,2.089,.167),"timber")
                pier.block((s*1.662,2.414,1.353),(.088,.161,2.685),"timber")
                for z in (.39,1.388,2.256):
                    pier.bar((s*1.452,2.104,z),(s*1.65,2.421,z),.074,.09,"wood")
                pier.bar((s*1.672,2.421,2.667),(0,3.1,2.667),.079,.116,"cream")
                pier.bar((s*1.257,2.483,2.496),(0,3.021,2.496),.097,.102,"wood")
            pier.block((0,2.471,2.487),(2.936,.122,.153),"log")
            pier.block((0,2.701,2.464),(.613,.292,.081),"vent")
            pier.block((0,2.88,2.51),(.697,.071,.163),"zinc")
            pier.block((0,1.446,.315),(2.81,2.097,.13),"timber")
            pier.hull([(2.436,2.89,2.19,0,0,1.36),(3.056,.056,2.19,0,0,1.36)],"wood")
            pier.pipe((0,3.11,0),(0,3.11,2.72),.086,"zinc")
            if loft:
                pier.block((.87,3.076,.733),(.354,1.297,.381),"brick")
                pier.block((.87,3.735,.733),(.447,.119,.444),"crete",top="night")
                for s in (-1,1):
                    for y in (1.21,2.041):
                        pier.block((s*1.53,y,1.38),(.152,.089,1.21),"wood")
            else:
                pier.pipe((0,3.07,.59),(0,4.171,.59),.033,"log",n=6)
                pier.block((.254,3.926,.59),(.508,.318,.032),"red")
            for s in (-1,1):
                pier.tube([(s*1.52,1.093+.283*cos(j*pi/8),.635+.283*sin(j*pi/8))
                           for j in range(17)],.064,"red",6)
                for j in range(4):
                    y,z=cos(j*pi/2),sin(j*pi/2)
                    pier.pipe((s*1.52,1.093+.283*y-.053*z,.635+.283*z+.053*y),
                              (s*1.52,1.093+.283*y+.053*z,.635+.283*z-.053*y),.072,"cream",n=6)
        else:
            pier.block((1.04,.64,2.54),(.589,.466,.588),"crate")
            pier.block((1.04,.891,2.54),(.647,.058,.631),"wood")
            for x in (.831,1.249):
                pier.block((x,.918,2.54),(.06,.04,.645),"alloy")
            pier.pipe((-.975,.398,2.56),(-.975,.97,2.56),.231,"rust",cap="zinc",n=10)
            for y in (.498,.839):
                pier.pipe((-.975,y,2.56),(-.975,y+.049,2.56),.249,"steel",n=10)
            pier.tube([(.189+.017*i*cos(i*pi/4),.438,2.748+.017*i*sin(i*pi/4))
                       for i in range(17)],.033,"straw",5)
    riverboat(m.joint("Skiff",ORIGIN),False)
    riverboat(m.joint("Launch",ORIGIN),True)
    return m


def bridge():
    m=Building("Bridge")
    span(m,True)
    span(m.joint("LOD1",ORIGIN),False)
    return m


def span(m,near):
    m.block((0,-.37,0),(23.5,.53,6.6),"alloy")
    # Use groups of three cross timbers at distance. Both keep the exact
    # clearance above the river and the same edges at the approaches.
    step=1 if near else 3
    for i in range(0,63,step):
        x=(i-31+(step-1)*.5)*.372
        m.block((x,-.092,0),(step*.372-.01,.18,6.62),"decking" if i%5 else "wood")
    for x in (-5.6,5.6):
        m.block((x,-.681,0),(.865,.134,6.562),"crete",.057)
        if near:
            for s in (-1,1):
                m.bar((x,-1.451,s*2.31),(x,-.664,s*3.105),.292,.263,"crete")
                m.pipe((x,-1.362,s*2.31),(x,-1.246,s*2.31),.471,"alloy",n=10)
    for s in (-1,1):
        z=s*3.172
        # Staggered wheel boards end over the cross timbers, with paired dogs.
        start=-11.75
        for i,end in enumerate([j*.372 for j in range(-26 if s>0 else -22,30,9)]+[11.75]):
            m.block(((start+end)/2,.039,s*1.086),(end-start-.018,.091,.738),
                    "plank" if i%3 else "wood",.012)
            if near:
                for x in (start+.1,end-.1):
                    for side in (-1,1):
                        m.pipe((x,.08,s*1.086+side*.25),(x,.099,s*1.086+side*.25),.034,"alloy",n=5)
            start=end
        m.block((0,.038,z),(23.8,.176,.262),"steel")
        m.block((0,1.183,z),(23.71,.146,.175),"trim")
        m.block((0,-.584,s*3.298),(23.485,.097,.228),"steel")
        for i in range(-6,7):
            x=i*1.93
            m.block((x,.535,z),(.163,1.339,.166),"alloy")
            if near:
                m.block((x,.19,z+s*.094),(.42,.34,.047),"steel",.021)
                for dx in (-.135,.135):
                    m.pipe((x+dx,.21,z+s*.11),(x+dx,.21,z+s*.148),.044,"trim",n=6)
                m.block((x,1.277,z),(.22,.05,.213),"zinc",.025)
                m.block((x,-.341,s*3.301),(.179,.564,.108),"steel")
            if i<6:
                # Put each diagonal on its own side of the joint plate.
                m.bar((x,.135,z-.035),(x+1.93,1.14,z-.035),.086,.066,"steel")
                m.bar((x,1.14,z+.035),(x+1.93,.135,z+.035),.086,.066,"steel")
                if near:
                    m.block((x+.965,.638,z),(.168,.168,.162),"alloy",.021)
        for x in (-10.81,10.81):
            m.block((x,-.58,z),(.96,2.19,.442),"crete")
            m.block((x,.582,z),(.15,.98,.16),"cream")
            m.block((x,.953,z),(.17,.19,.18),"red")
            if near:
                m.block((x,.528,z),(.99,.089,.473),"zinc",.044)
                m.block((x,.785,z+s*.108),(.659,.451,.082),"trim",.043)
                for dx in (-.196,0,.196):
                    m.block((x+dx,.806,z+s*.156),(.084,.359,.034),"cream",rot=rotation(0,0,s*26))
        for x in (-5.6,5.6):
            m.pipe((x,-3.1,s*2.31),(x,-.41,s*2.31),.432,"crete",n=10)
            m.pipe((x,-.94,s*2.31),(x,-.61,s*2.31),.55,"crete",n=10)
        m.pipe((-11.6,-.39,s*3.39),(11.6,-.39,s*3.39),.096,"rust",n=8)
        if not near:
            continue
        for i in range(-5,6):
            x=i*1.93
            m.block((x,-.4,s*3.345),(.107,.29,.37),"alloy")
            m.pipe((x-.067,-.39,s*3.39),(x+.067,-.39,s*3.39),.136,"steel",n=8)


def porch_light(m,x,y,z):
    m.block((x,y,z),(.13,.25,.09),"trim")
    m.tube([(x,y,z),(x,y+.14,z-.19),(x,y+.14,z-.32),(x,y+.05,z-.32)],.026,"steel")
    m.pipe((x,y-.04,z-.32),(x,y+.06,z-.32),.176,"trim",tip=.055,n=10)
    m.bulb((x,y-.089,z-.32),(.081,.105,.081),"lamp",8,4)


def barn_tools(m):
    for s in (-1,1):
        # Sliding doors ride on the steel track above the clear opening.
        for x in (1.45,2.16):
            m.block((s*x,2.816,-3.548),(.084,.283,.048),"trim")
            m.pipe((s*x,2.96,-3.49),(s*x,2.96,-3.61),.084,"alloy",n=8)
            m.pipe((s*x,2.96,-3.6),(s*x,2.96,-3.627),.033,"zinc",n=6)
        x=s*1.38
        m.tube([(x,1.04,-3.45),(x,1.04,-3.61),(x,1.36,-3.61),(x,1.36,-3.45)],.024,"steel")
        for y in (.23,2.64):
            m.block((s*1.81,y,-3.535),(1.08,.11,.05),"wood")
    m.block((0,2.947,-3.463),(5.04,.104,.158),"trim")
    # A spare cart wheel leans on the doorpost, iron tyre over a wooden felloe.
    def rim(i,r):
        a=i*pi/10
        return (-2.97+r*cos(a),.64+r*sin(a),-3.65+.24*r*sin(a))
    for r,width,tile in ((.58,.052,"wood"),(.628,.026,"trim")):
        m.tube([rim(i,r) for i in range(21)],width,tile,6)
    for i in range(0,10,2):
        m.bar(rim(i,.58),rim(i+10,.58),.048,.045,"plank")
    m.pipe((-2.97,.64,-3.81),(-2.97,.64,-3.54),.116,"alloy",n=8)
    for x,z,h in ((2.72,-3.74,.76),(3.21,-3.82,.66)):
        m.lathe((x,0,z),(x,h,z),[(0,.199),(.07,.214),(.1,.198),(.66,.198),(.82,.126),
                                 (.93,.126),(.94,.159),(1,.159)],"zinc",10,top="steel")
        m.tube([(x-.075,h,z),(x-.075,h+.06,z),(x+.075,h+.06,z),(x+.075,h,z)],.016,"trim",5)
    porch_light(m,0,3.17,-3.4)


def canvas(m,sections,tile):
    """Continuous cloth with separate front and back normals and a single
    swatch across the curved surface, including the hem."""
    width=len(sections[0])
    for side in (-1,1):
        start=len(m.verts)
        for row in sections:
            m.verts.extend(row)
        first=len(m.faces)
        for i in range(1,len(sections)):
            a,b=(i-1)/(len(sections)-1),i/(len(sections)-1)
            for j in range(width-1):
                u,v=j/(width-1),(j+1)/(width-1)
                k=start+width*i+j
                face=(k-width,k-width+1,k+1,k)
                uv=[(u,a),(v,a),(v,b),(u,b)]
                m.face(face[::side],tile,uv[::side])
        m.smooth.extend(range(first,len(m.faces)))


def flowers(m,cx,y,z,width):
    """Leaf fans and irregular heads planted along the rim of a window box."""
    rnd=Random(round(cx*1000)+round(y*83))
    count=round(width/.127)
    for i in range(count):
        x=cx+width*((i+.5)/count-.5)
        h=y+rnd.uniform(.116,.235)
        for j in range(3):
            a=i*1.87+j*2.094
            dx,dz=cos(a),sin(a)
            stop=rnd.uniform(.105,.173)
            n=len(m.verts)
            m.verts.extend([(x,y-.027,z),(x+dx*.065-dz*.066,y+.098,z+dz*.065+dx*.066),
                            (x+dx*stop,y+rnd.uniform(.04,.151),z+dz*stop),
                            (x+dx*.065+dz*.066,y+.098,z+dz*.065-dx*.066),
                            (x+dx*.071,y+.129,z+dz*.071)])
            for k in range(4):
                m.face((n+k,n+(k+1)%4,n+4),"fabric" if (k+i)%3 else "canvas")
        m.pipe((x,y-.013,z),(x,h,z-.037),.013,"web",n=4)
        m.bulb((x,h,z-.037),(.069,.062,.075),"cream" if i%3==0 else "red",6,3)


def farm_front(m):
    for s in (-1,1):
        cx=1.947*s
        m.block((cx,1.353,-3.014),(1.03,.186,.255),"plank",.025,top="log")
        for dx in (-.35,.35):
            m.block((cx+dx,1.36,-3.02),(.046,.21,.284),"trim")
        flowers(m,cx,1.446,-3.041,.986)
    # Coopered water butt, rolled hoops and an inlet under the downspout.
    x,z=-2.65,-3.38
    m.lathe((x,-.04,z),(x,.91,z),[(0,.31),(.5,.36),(1,.31)],"plank",14,top="night",smooth=False)
    for y,r in ((.12,.341),(.69,.346),(.88,.321)):
        m.pipe((x,y,z),(x,y+.046,z),r,"trim",n=14,cap="night")
    porch_light(m,.96,2.96,-2.87)


def lumber(m):
    # Saw-cut boards on cross bearers, banded for collection.
    for x in (-2.68,-1.53):
        m.block((x,.078,-3.39),(.145,.19,.89),"log")
    for j in range(5):
        for i in range(3):
            m.block((-2.09+.046*sin(i*9+j),.222+j*.104,-3.68+i*.275),
                    (1.86+.106*cos(j*7+i),.096,.266),"plank" if (i+j)%3 else "timber")
    for x in (-2.68,-1.53):
        m.block((x,.696,-3.405),(.062,.02,.84),"alloy")
        m.block((x,.427,-3.821),(.062,.524,.021),"alloy")
        m.block((x,.427,-2.989),(.062,.524,.021),"alloy")
    porch_light(m,1.2,2.96,-2.89)


def barn():
    m = Building("Barn")
    shell = Shell(7.8, 6.74, .12, 3.4285, "brick", ((-3.9, -.5025, -3.37), (3.9, 3.4285, 3.37)),
                  base=-.45, plinth=.06)
    cross = [("v", .5, "wood"), ("h", .5, "wood")]
    for z in (-1.6, 1.6):
        for side in ("left", "right"):
            shell.window(side, z, .9, 1.3, 2.4, "wood", cross)
    for x in (-2.4, 0, 2.4):
        shell.window("back", x, .9, 1.3, 2.4, "wood", cross)
    door = 2.2
    shell.door("front", 0, door, 2.7)
    damage = Damage(blasts=[("left", 0, 1.5, 1.3, 1.1), ("right", 1, .75, 1, .6), ("back", 1.2, 1, .9, .9)],
                    broken={"front": [(2.5, 3.2, 2.6), (3.2, 3.9, 1.7)],
                            "right": [(-3.15, -2.2, 1.7), (-2.2, -1, 2.55), (-1, -.2, 3)]},
                    blown=frozenset(), debris=("brick", "plank", "log", "crete"))
    edge = 1.6  # the front slope is torn off beyond x = edge, over the broken corner

    def trim(part, damage):
        for x, z in [(x, -1) for x in (-3, -door/2-.07, door/2+.07, 3)] + [(x, 1) for x in (-3, -1.8, -.6, .6, 1.8, 3)]:
            top = min(3.3745, shell.height("front" if z < 0 else "back", x, damage)-.05)
            box(part, (x-.07, -.0525, z*3.3065), (x+.07, top, z*3.4975), "log")
        for s in (-1, 1):
            box(part, (s*1.26, .02, -3.47), (s*2.36, 2.84, -3.37), "plank")
            part.bar((s*1.34, .2, -3.5), (s*2.28, 2.66, -3.5), .151, .06, "wood")
        for i in range(5):
            part.pipe((-3.5+i*.922, .478, 3.99), (-3.5+i*.922, .478, 5.22), .468, "straw", n=12)

    def roof(part,style=0):
        for s in (-1, 1):
            part.block((0, 4.149, s*1.781), (8.35, .191, 4.036), barn_cover, rot=rotation(25,180 if s<0 else 0))
            if style!=2:
                for i in range(-3,4):
                    part.block((i*1.045,4.243,s*1.825),(.044,.042,4.04),"zinc",rot=rotation(25*s))
        if style==0:
            ventilator(part)
        elif style==1:
            # Long raised monitor with a row of small lights under each eave.
            part.block((0,5.091,0),(5.92,.89,1.33),"timber")
            for s in (-1,1):
                for j in range(-4,5):
                    part.block((j*.619,5.214,s*.667),(.55,.424,.044),"glass")
                part.block((0,5.641,s*.42),(6.26,.128,.931),"roof",rot=rotation(17*s))
        else:
            for j in range(-11,12):
                part.pipe((j*.36-.18,5.115,0),(j*.36+.18,5.115,0),.161,"clay",.128,n=8)
        part.hull([(3.31,7.75,6.63,0,0,0),(4.87,7.75,.08,0,0,0)],"wood")
        part.block((0, 4.94, 0), (8.47, .147, .265), "trim")
        for sx in (-1, 1):
            for sz in (-1, 1):
                part.bar((sx*4.2, 5.0, 0), (sx*4.2, 3.32, sz*3.62), .05, .22, "wood")

    def ventilator(part):
        # Timber loft ventilator and a folded, four-sided cap on the ridge.
        part.block((0,5.19,0),(1.02,.92,.93),"night")
        for s in (-1,1):
            for z in (-.47,.47):
                part.block((s*.51,5.19,z),(.095,.96,.095),"wood")
            for i in range(4):
                y=5.12+i*.14
                part.block((0,y,s*.5),(.98,.056,.12),"plank",rot=rotation(23*s))
                part.block((s*.545,y,0),(.12,.056,.91),"plank",rot=rotation(0,0,-23*s))
        part.hull([(5.68,1.45,1.35,0,0,0),(6.13,.14,.14,0,0,0)],"zinc")
        part.pipe((0,6.12,0),(0,6.36,0),.056,"steel",tip=.017,n=6)

    def ruin(part):
        for j in range(12):
            half, y = (6.523-.53*j)/2, 3.387+.119*j
            box(part, (-3.855, y-.0635, -half), (-3.635, y+.0635, half), "wood")
            box(part, (3.635, y-.0635, max(-half, -.2)), (3.855, y+.0635, half), "wood")
        part.block((0, 4.149, 1.781), (8.35, .191, 4.036), barn_cover, rot=rotation(25))
        part.block(((edge-4.175)/2, 4.149, -1.781), (edge+4.175, .191, 4.036), barn_cover, rot=rotation(-25))
        part.block(((edge-4.235)/2, 4.94, 0), (edge+4.235, .147, .265), "trim")
        box(part, (-3.855, 4.72, -.07), (3.855, 4.88, .07), "log")
        tilt = tan(radians(25))

        def under(z):
            return 4.149+(z+1.781)*tilt-.105-.07
        for x, low in ((1.9, -3.25), (2.3, -3.25), (3.4, -1.6)):
            part.bar((x, under(low), low), (x, under(-.06), -.06), .08, .14, "wood")
        part.bar((3.75, under(-.06), -.06), (3.3, .25, -2.7), .08, .14, "wood")
        part.block((2.8, 4.0, -.95), (.7, .191, 2.4), "roof", rot=rotation(-45))
        part.block((4.6, .14, -4.3), (1.6, .05, 1.2), "roof", rot=rotation(8, 32, -6))
        part.block((3.3, .3, -4.6), (1.3, .05, .9), "roof", rot=rotation(-12, -24, 15))

    shell.eaves = [(side, 3.3, .25, 4.1) for side in ("front", "back")]
    barn_cover="roof"
    shell.assemble(m, trim, roof, ruin, damage,
                   [("left", 0), ("right", 0), ("back", 1.2), ("front", -2.65), ("front", 2.65)], seed=47)
    shell.door_frame(m.detail)
    barn_tools(m.detail)
    for s in (-1,1):
        # A sheltered hay rack and a braced loft door mark working barns.
        m.detail.block((s*3.43,1.68,-3.413),(.67,.86,.112),"night")
        for j in range(6):
            m.detail.block((s*3.43,1.327+j*.142,-3.491),(.714,.056,.129),
                           "wood",rot=rotation(-21))
        for y in (.62,2.97):
            m.detail.block((s*3.379,y,-3.41),(.972,.096,.13),"timber")
    for style,barn_cover in enumerate(("zinc","clay"),1):
        roof(m.joint(f"Style{style}_Roof",ORIGIN),style)
        ruin(m.joint(f"Style{style}_RoofDamaged",ORIGIN))
        front=m.joint(f"Style{style}_Facade",ORIGIN)
        for side in (-1,1):
            if style==1:
                # Mill-yard barn: track hood and full-height external braces.
                front.block((side*1.44,3.29,-3.76),(2.88,.093,.871),"roof",rot=rotation(-12))
                front.bar((side*2.56,2.45,-3.41),(side*2.56,3.17,-4.05),.085,.078,"log")
                for z in (-2.91,-.67,.67,2.91):
                    front.block((side*3.933,1.68,z),(.141,3.36,.187),"timber")
            else:
                # Tile-roofed barns have pale brick piers and a stepped plinth.
                for x in (-3.8,3.8):
                    front.block((x,1.68,side*3.344),(.342,3.44,.382),"plaster")
                    front.block((x,.26,side*3.344),(.457,.61,.448),"crete")
                front.block((side*3.929,.38,0),(.094,.62,6.68),"plaster")
    for variant in range(3):
        furnish_barn(m.joint(f"Rooms{variant}", ORIGIN), variant)
    return m


def house(mill):
    """A farmhouse or mill soldiers can enter. Ridge runs along X; the door is on the -Z front."""
    m = Building("Mill" if mill else "Farm")
    width = 6.2 if mill else 5.69
    dormers = (-1.42, 1.42)
    x = width/2
    wall, cover, rib = ("timber", "roof", "trim") if mill else ("plaster", "clay", "rust")
    door = 1.3 if mill else 1.1
    shell = Shell(width, 5.7, .46, 3.095, wall, ((-x, -.355, -2.85), (x, 3.095, 2.85)))
    rise = TOP-3.095  # everything from the eaves up sits on the upper storey
    shell.storey = (3.095, UPPER, TOP)
    sash = [("h", .5, "wood")]
    for s in (-1, 1):
        for z in (-1.604, 0, 1.604):
            shell.window("right" if s > 0 else "left", z, .98, 1.203, 2.523, "web", sash)
        shell.window("front", 1.947*s, .94, 1.26, 2.48, "wood", [("v", .5, "wood")])
        shell.window("back", 1.5*s, .98, 1.203, 2.523, "web", sash)
    for side, s in UPPER_WINDOWS:
        shell.window(side, s, .9, UPPER+.9, UPPER+2.1, "web" if side != "front" else "wood", sash)
    head = shell.door("front", 0, door, 1.96)
    # Keep the porch inside the flanking awnings, with its lowest edge at the door head.
    canopy, lip = door+1.1, .072
    fascia = head+lip/2
    # The mill's log pile fills the back, so its third blast hole is in the -X wall instead.
    third = ("left", -.8, .85, .95, .6) if mill else ("back", 0, 1.75, 1.2, 1)
    damage = Damage(blasts=[("front", -1.75, .86, 1, .62), ("right", .8, .8, .95, .6), third, ("left", 0, 4.5, 1, .8)],
                    broken={"front": [(1.55, 2, 2.75), (2, x, 1.8)],
                            "right": [(-2.63, -1.7, 1.8), (-1.7, -.95, 2.4), (-.95, -.35, 2.8)]},
                    blown={("front", 1.947), ("right", -1.604)}, debris=("crete", wall, "brick", "plank"))
    edge = .95  # the front slope is torn off beyond x = edge, over the broken corner

    def eaves(part, damage):
        wrecked = damage is not INTACT
        box(part, (-x-.219, 2.904+rise, -2.99), (1.5 if wrecked else x+.219, 3.056+rise, -2.85), "log")
        box(part, (-x-.219, 2.904+rise, 2.85), (x+.219, 3.056+rise, 2.99), "log")
        # Exposed joist tails support the projecting eaves, ending at the break.
        for s in (-1,1):
            for i in range(-4,5):
                at=i*(x-.31)/4
                if wrecked and s<0 and at>edge:
                    continue
                part.block((at,3.04+rise,s*2.955),(.112,.132,.41),"wood",rot=rotation(s*24))

    def trim(part, damage):
        wrecked = damage is not INTACT
        if wrecked:
            part.bar((1.75, .1, -3.35), (3.4, .34, -4.15), .152, .14, "log")
        for s in (-1, 1):
            box(part, (1.947*s-.6055, 1.124, -3.0905), (1.947*s+.6055, 1.26, -2.8), "crete")
            if mill:
                box(part, (s*door/2, shell.floor, -2.91), (s*1.33, head, -2.85), "plank")
            else:
                box(part, (s*door/2, shell.floor, -2.89), (s*(door/2+.08), head, -2.85), "plank")
                box(part, (s*.57, .47, -2.63), (s*1.1, 2.38, -2.58), "plank")
        if mill:
            box(part, (-1.4, head, -2.95), (1.4, head+.06, -2.85), "steel")
            for i in range(9):
                y, z = .214+(i//4)*.34, 3.16+(i % 4)*.338
                part.pipe((-2.12, y, z), (1.99+.042*i, y, z), .181, "bark", cap="wood", n=9)
        else:
            box(part, (-door/2-.08, head, -2.89), (door/2+.08, head+.08, -2.85), "plank")
        part.block((0, fascia+.11, -3.1), (canopy, .097, .81), "alloy", rot=rotation(-12))
        box(part, (-door/2-.2, -.05, -3.33), (door/2+.2, .23, -2.93), "crete")

    def slopes(part, keep):
        """Both roof planes and their ribs; the front plane only up to x = keep."""
        part.block((0, 3.69, 1.54), (width+.62, .19, 3.473), cover, rot=rotation(24))
        part.block(((keep-x-.31)/2, 3.69, -1.54), (keep+x+.31, .19, 3.473), cover, rot=rotation(24,180))
        if cover=="clay":
            count=round((keep+x+.31)/.395)
            step=(keep+x+.31)/count
            for i in range(count):
                start=-x-.31+i*step
                part.pipe((start,4.48,0),(start+step,4.48,0),.158,"clay",tip=.131,n=9)
            return
        part.pipe((-x-.32,4.466,0),(keep,4.466,0),.136,"zinc",n=8)
        for i in range(-6,7):
            for s in (-1, 1) if i*width/12 < keep-.06 else (1,):
                part.block((i*width/12, 3.789, s*1.54), (.044, .04, 3.49), rib, rot=rotation(s*24))

    def lifted(build):
        def lift(part):
            k = len(part.verts)
            build(part)
            for v in part.verts[k:]:
                v.y += rise
        return lift

    @lifted
    def roof(part):
        part.hull([(3.06,width-.008,5.58,0,0,0),(4.34,width-.008,.06,0,0,0)],wall)
        slopes(part, x+.31)
        if style==1:
            # Deep dormers with inset sashes and overhanging gable caps.
            for cx in dormers:
                part.block((cx,3.964,-1.69),(1.264,1.027,1.18),"timber" if mill else "plaster")
                part.hull([(4.47,1.264,1.18,0,cx,-1.69),(4.85,.04,1.18,0,cx,-1.69)],"wood")
                part.block((cx,4.065,-2.289),(.885,.648,.048),"glass")
                part.block((cx,4.065,-2.33),(.065,.678,.054),"wood")
                for s in (-1,1):
                    if mill:
                        part.block((cx+s*.354,4.66,-1.736),(.85,.103,1.534),"roof",rot=rotation(0,0,-s*31))
                    part.block((cx,4.065+s*.335,-2.329),(.992,.066,.107),"wood")
        elif style==2:
            for cx in (-1.37,.14):
                part.block((cx,3.813,-1.578),(1.422,.16,1.91),"alloy",rot=rotation(-24))
                for i in range(4):
                    part.block((cx,4.174-.175*i,-1.024-.393*i),(1.31,.066,.4),"glass",rot=rotation(-24))
        elif mill:
            # A raised glazed strip brings daylight into the upper workshop.
            for i in range(3):
                bx=-2.04+i*1.13
                part.block((bx,3.91,-1.42),(1.12,.17,1.54),"steel",rot=rotation(-24))
                part.block((bx,4.002,-1.46),(.98,.037,1.39),"glass",rot=rotation(-24))
                part.block((bx,4.025,-1.47),(.05,.043,1.4),"zinc",rot=rotation(-24))
        # Flashing on the actual back pitch, and a dark bore inside each pot.
        part.block((1.838,4.034,1.02),(.95,.075,1.06),"zinc",rot=rotation(24))
        part.block((1.838, 4.601, 1.021), (.622, 1.97, .625), "brick")
        for at in (5.268,5.454):
            part.block((1.838,at,1.021),(.69,.086,.692),"brick")
        part.block((1.838, 5.597, 1.021), (.732, .202, .754), "crete")
        for dx in (-.14, .14):
            part.lathe((1.838+dx,5.69,1.021),(1.838+dx,5.965,1.021),
                       [(0,.123),(.24,.097),(.82,.086),(.84,.112),(1,.112),(1,.071),(.62,.071)],
                       "clay",10,top="night",smooth=False)
        for sx in (-1, 1):
            part.block((sx*x,3.686,0),(.064,.632,.752),"night")
            for j in range(5):
                part.block((sx*(x+.047),3.421+j*.132,0),(.132,.048,.789),
                           "timber",rot=rotation(0,0,-sx*28))
            for sz in (-1, 1):
                part.bar((sx*(x+.33), 4.44, 0), (sx*(x+.33), 3.0, sz*3.18), .05, .2, "timber")

    @lifted
    def ruin(part):
        # Hollow gable ends; the +X one lost its front half with the corner below it.
        for j in range(10):
            half, y = (5.519-.523*j)/2, 3.104+.119*j
            box(part, (-x+.004, y-.064, -half), (-x+.224, y+.064, half), wall)
            box(part, (x-.224, y-.064, max(-half, -.3)), (x-.004, y+.064, half), wall)
        slopes(part, edge)
        box(part, (-x+.004, 4.1, -.07), (x-.004, 4.26, .07), "log")
        tilt = tan(radians(24))

        def under(z):
            return 3.69+(z+1.54)*tilt-.104-.07
        for rx, low in ((.9, -2.74), (1.45, -2.74), (2.55, -.8)):
            part.bar((rx, under(low), low), (rx, under(-.05), -.05), .08, .14, "wood")
        part.bar((2.55, under(-.8), -.8), (2.2, .52, -2.25), .08, .14, "wood")
        part.block((2.0, 3.68, -.75), (.7, .19, 2), cover, rot=rotation(-44))
        part.block((1.838, 4.03, 1.021), (.622, .83, .625), "brick")
        part.block((1.74, 4.57, .96), (.36, .25, .44), "brick", rot=rotation(0, 0, 9))
        part.block((1.0, 3.68, 2.05), (.732, .202, .754), "crete", rot=rotation(24, 25, 0), top="night")
        part.block((3.55, .16-rise, -3.75), (1.5, .05, 1.1), cover, rot=rotation(9, 30, -7))
        part.block((2.5, .3-rise, -4.2), (1.2, .05, .9), cover, rot=rotation(-14, -20, 18))

    shell.shutters = not mill
    shell.upper_trim = eaves
    shell.eaves = [(side, 3.0+rise, .27, x+.25) for side in ("front", "back")]
    style=0
    shores = [(side, z) for side in ("left", "right") for z in (-.802, .802)] + ([] if mill else [("back", 0)])
    shell.assemble(m, trim, roof, ruin, damage, shores, seed=43 if mill else 41)
    for s in (-1,1):
        # The canopy returns to the jambs. Keep both braces outside the doorway.
        at=s*(canopy/2-.12)
        m.detail.bar((at,fascia-.338,-2.875),(at,fascia+.028,-3.357),.062,.067,"alloy")
        m.detail.block((at,fascia-.204,-2.886),(.077,.49,.072),"trim")
    m.detail.block((0,fascia,-3.491),(canopy+.048,lip,.071),"rust")
    for style,cover in enumerate(("clay" if mill else "roof","zinc"),1):
        intact = m.joint(f"Style{style}_Roof",ORIGIN)
        damaged = m.joint(f"Style{style}_RoofDamaged",ORIGIN)
        roof(intact)
        ruin(damaged)
        if style==1 and not mill:
            # The library seats on the lifted pitch. Only the left footing survives the tear.
            cap = mesh.authored("Dormers","Crown","Gutter","Stiles","Apron")
            foot = mesh.authored("Dormers","Fold","Sole")
            if any(dormers[0]+v[0]>edge for v in foot.verts):
                raise ValueError("Dormer footing extends beyond the torn roof")
            for cx in dormers:
                intact.fit(cap,(cx,6.12,-2.28),(1,1,1))
            damaged.fit(foot,(dormers[0],6.12,-2.28),(1,1,1))
        front=m.joint(f"Style{style}_Facade",ORIGIN)
        if mill:
            for s in (-1,1):
                front.block((s*(x-.079),1.53,-2.91),(.199,3.06,.201),"log")
                front.bar((s*(x-.079),2.73,-2.97),(s*(x-.66),3.017,-2.97),.095,.095,"wood")
            front.block((0,3.026,-2.953),(width,.115,.184),"timber")
            front.block((2.05,.442,-3.385),(1.062,.882,.708),"crate",.042)
            for sx in (1.69,2.42):
                front.block((sx,.45,-3.385),(.056,.917,.727),"steel")
        elif style==1:
            # Exposed beams stop at the storey cut and frame the existing windows.
            for s in (-1,1):
                front.block((0,3.014,s*2.919),(width+.1,.138,.169),"log")
                front.block((s*(x+.047),3.014,0),(.147,.138,5.93),"log")
                for dx in (1.199,x-.156):
                    front.block((s*dx,1.737,-2.944),(.128,2.578,.117),"log")
                for z in (-2.594,-.802,.802,2.594):
                    front.block((s*(x+.066),1.737,z),(.154,2.578,.134),"timber")
                front.bar((s*1.19,.476,-2.933),(s*2.593,1.043,-2.933),.103,.101,"log")
        else:
            # A pair of faded canvas sunshades marks the orchard cottages.
            for s in (-1,1):
                for j in range(9):
                    dx=1.947*s+(j-4)*.178
                    cloth="cream" if j%2 else "red"
                    front.block((dx,2.528,-3.23),(.178,.048,.874),cloth,rot=rotation(-19))
                    front.block((dx,2.301,-3.632),(.178,.181,.039),cloth)
                for j in (-1,1):
                    dx=s*1.947+j*.721
                    front.bar((dx,2.054,-2.946),(dx,2.377,-3.611),.043,.047,"steel")
    if mill:
        lumber(m.detail)
        # Hoist beam, braced to the masonry, with a double sheave above the entrance.
        m.detail.block((0,2.947,-3.516),(.159,.158,1.426),"log")
        for s in (-1,1):
            m.detail.bar((s*.739,2.741,-2.888),(0,2.947,-3.87),.103,.091,"timber")
        m.detail.pipe((-.096,2.772,-4.063),(.096,2.772,-4.063),.152,"alloy",cap="steel",n=10)
        m.detail.tube([(-.042,2.937,-4.068),(-.042,2.68,-4.068),
                       (0,2.586,-4.068),(.042,2.68,-4.068),(.042,2.937,-4.068)],.019,"straw")
    else:
        farm_front(m.detail)
        for s in (-1,1):
            for j in range(8):
                # Alternating long and short corner stones, stopping at the floor cut.
                w=.29 if j%2 else .442
                for side in (-1,1):
                    m.detail.block((s*(x-w*.5+.035),.63+j*.315,side*2.861),
                                   (w,.284,.068),"cream",.015)
                    m.detail.block((s*(x+.011),.63+j*.315,side*(2.89-(.73-w)*.5)),
                                   (.064,.284,.73-w),"cream",.015)
    # Three furnishings of each floor; the game shows one per building.
    for variant in range(3):
        furnish_house(m.joint(f"Rooms{variant}", ORIGIN), mill, x, 0, variant)
        furnish_house(m.joint(f"Upper_Rooms{variant}", ORIGIN), mill, x, 1, variant)
    return m


def models():
    yield house(False)
    yield house(True)
    for create in (shed, crossarm, tank, rail, ruin, brush, bridge, barn, landing, waypost):
        yield create()
