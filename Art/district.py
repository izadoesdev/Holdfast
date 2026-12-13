"""Rural infrastructure at Alder reach. Each prop has its own UV'd mesh."""
from collections import namedtuple
from functools import cache
from math import atan2, cos, degrees, pi, radians, sin, tan
from random import Random

import numpy as np
from mathutils import Vector
from PIL import Image

from interior import STAIRS, TOP, UPPER, UPPER_WINDOWS, furnish_barn, furnish_house
from mesh import Atlas, Model, MODELS, Part, rotation
from paint import SWATCHES, image, noise, rgb
from valley import brush

FINISHES = {name: SWATCHES[name] for name in (
    "alloy","bag","bark","brick","canvas","cargo","crate","cream","crete","glass",
    "lamp","log","night","plank","red","roof","rust","steel","straw","trim","vent",
    "web","wood","zinc")}
FINISHES.update(plaster="bdb198", clay="905842", timber="867056", decking="887460",
                brick="92604a", roof="646960", log="655344", wood="847156", rust="804f3e",
                fabric="5d6458", rug="7a4a3a")  # upholstery and rugs; appended so other tiles keep their places
VILLAGE = Atlas("Village", FINISHES, 6)


@cache
def village_sheet():
    # Walls already project their UVs continuously across the window and door cuts.
    # Relief is independent of albedo so stains and grain do not emboss the surfaces.
    rng = np.random.default_rng(373)
    n = 320
    sheet = Image.new("RGB",(n*VILLAGE.columns,n*VILLAGE.rows))
    normals = Image.new("RGB",sheet.size)
    y,x = np.mgrid[:n,:n]/n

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
            # Overlapping pantiles run down local U on the roof caps.
            clay = name=="clay"
            u,v = (y*31,x*14) if clay else (x*32,y*43)
            u += .5*(np.floor(v)%2)
            course = rng.uniform(-1,1,(45,35))[v.astype(int),u.astype(int)]
            joint = ((v%1<.14)|(u%1<.075))
            tone += 17*course+joint*(-31 if clay else 28)
            height += .26*(~joint)
            if clay:
                tone += (v%1)*16-9
                height += .17*np.cos(2*pi*u)
        if name in ("timber","wood","log","plank","bark","decking","crate"):
            tone += grain(7,119)*15+grain(5,51)*14
            if name in ("timber","plank","crate","decking"):
                pitch = {"timber":21,"plank":6,"crate":7,"decking":3}[name]
                seam = y*pitch
                tone += rng.uniform(-8,9,pitch)[seam.astype(int)]
                tone -= (seam%1<.075)*34
                height += (seam%1>.075)*.24
        if name in ("roof","cargo","zinc","vent"):
            seam = x*59 if name=="cargo" else y*(47 if name=="roof" else 9)
            fold = np.cos(2*pi*seam)
            height += .23*fold
            tone += fold*8+grain(7,92)*7
            tone -= (seam%7<.21)*18
        if name in ("rust","steel","alloy","zinc","roof","cargo"):
            patina = cloud+grain(27,5)*.24+grit*.09
            base = base+(rgb("764a34")-base)*(patina>.72)[:,:,None]*.72
        if name=="glass":
            tone = (1-y)*26-14+grain(6)*4
        if name=="straw":
            tone += grain(87,7)*26
        offset = (i*n,j*n)
        sheet.paste(image(base+tone[:,:,None]),offset)
        gy,gx = np.gradient(height)
        normals.paste(image(np.stack([128-196*gx,128+196*gy,np.full_like(gx,255)],axis=2)),offset)
    sheet.save(MODELS/"Village.png")
    normals.save(MODELS/"Village_Normal.png")


class Building(Model):
    def __init__(self,name):
        super().__init__(name,VILLAGE)

    def export(self,material):
        village_sheet()
        return super().export(material)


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


def box(m, lo, hi, tile, paint=None):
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
            ids = []
            for i, j in ((0, 0), (0, 1), (1, 1), (1, 0)):
                bit = [0, 0, 0]
                bit[axis], bit[a], bit[b] = side, i, j
                ids.append(k + 4*bit[0] + 2*bit[1] + bit[2])
            p = [m.verts[i] for i in ids]
            if ((p[1]-p[0]).cross(p[2]-p[1])[axis] > 0) != bool(side):
                ids.reverse()
            m.face(tuple(ids), tile, [spread(m.verts[i], axis, side, plo, phi, band) for i in ids])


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

    def slab(self, m, s0, s1, y0, y1, n0, n1, tile, paint=None):
        box(m, self.at(s0, y0, n0), self.at(s1, y1, n1), tile, paint)

    def build(self, m, holes, bottom, top, broken, tile, paint):
        """Lay the wall around its holes: piers where nothing is cut, sills and lintels elsewhere."""
        lo, hi = self.span
        cuts = sorted({lo, hi, *(c for h in holes for c in h[:2]), *(c for b in broken for c in b[:2])})
        cuts = [c for c in cuts if lo <= c <= hi]
        laid = {}
        for a, b in zip(cuts, cuts[1:]):
            mid = (a+b)/2
            solid = [(bottom, next((h for s0, s1, h in broken if s0 <= mid <= s1), top))]
            for s0, s1, h0, h1 in holes:
                if s0 < mid < s1:
                    solid = [piece for y0, y1 in solid
                             for piece in ((y0, min(y1, h0)), (max(y0, h1), y1)) if piece[1]-piece[0] > 1e-3]
            for span in [k for k in laid if k not in solid]:
                self.slab(m, laid.pop(span), a, *span, -self.t/2, self.t/2, tile, paint)
            for span in solid:
                laid.setdefault(span, a)
        for span, a in laid.items():
            self.slab(m, a, hi, *span, -self.t/2, self.t/2, tile, paint)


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
        self.holes[wall].append((s-width/2, s+width/2, self.floor, self.floor+height))
        self.doorway = wall, s, width

    def height(self, wall, s, damage):
        """Top of a wall at s once damage has broken it."""
        return next((h for s0, s1, h in damage.broken.get(wall, ()) if s0 <= s <= s1), self.top)

    def assemble(self, m, trim, roof, ruin, damage, shores, seed):
        """The root shell and the parts the game toggles, all sharing the model origin. A
        second storey stays in the root shell, so from afar the house is one mesh as before;
        `_Ground` and `_Upper` split it for when the game cuts the upper floor away to show
        the one below, and the upper floor has its own detail, sandbags, boards and wreck."""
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
            self.fittings(m.joint("Upper_Detail", ORIGIN), 1)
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
        for name, wall in self.walls.items():
            blasts = [r for w, s, y, a, b in damage.blasts if w == name for r in ragged(s, y, a, b)]
            wall.build(m, self.holes[name]+blasts, self.floor, self.top, damage.broken.get(name, ()),
                       self.tile, self.solid)
        self.glaze(m, damage, 0, panes)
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
        e = PROUD+.05
        for s in (-1, 1):
            box(m, (-x-e, under-.02, s*z), (x+e, under+.16, s*(z+e)), "timber")
            box(m, (s*x, under-.02, -z), (s*(x+e), under+.16, z), "timber")
        paint = ((-x, under, -z), (x, top, z))
        for name, wall in self.walls.items():
            blasts = [r for w, s, y, a, b in damage.blasts if w == name for r in ragged(s, y, a, b)]
            gone = [(s0, s1, under) for s0, s1, h in damage.broken.get(name, ())]
            wall.build(m, self.holes[name]+blasts, under, top, gone, self.tile, paint)
        self.glaze(m, damage, 1, panes)
        if self.upper_trim:
            self.upper_trim(m, damage)

    def fittings(self, m, storey):
        """Close-up joinery on the intact building: a sill and lintel at every window,
        shutters where the house has them, a framed door, and gutters
        with downpipes along the eaves (on the top storey)."""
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
                    wall.slab(m, min(a, a+side*width*.5), max(a, a+side*width*.5), low+.02, high-.02, out+.01, out+.045, "wood")
                    for k in (.3, .7):
                        wall.slab(m, min(a, a+side*width*.5)+.03, max(a, a+side*width*.5)-.03, low+k*(high-low)-.02,
                                  low+k*(high-low)+.02, out+.045, out+.06, "timber")
        if storey == top_storey:
            for y0, z, x0, x1 in self.eaves:
                m.lathe((x0, y0, z), (x1, y0, z), [(0, .075), (1, .075)], "zinc", 8, smooth=False)
                face = (self.depth/2+.07)*(1 if z > 0 else -1)
                for x in (x0+.45, x1-.45):
                    m.tube([(x, y0, z), (x, y0-.25, face), (x, .3, face), (x, .08, face*1.06)], .045, "zinc", 8)
        if storey:
            return
        name, s, width = self.doorway
        wall = self.walls[name]
        top = self.floor+2.0 if self.floor > .3 else min(self.top-.2, 2.95)
        for side in (-1, 1):
            a = s+side*width/2
            wall.slab(m, min(a, a+side*.11), max(a, a+side*.11), max(self.floor-.05, 0), top+.1, out, out+.06, "timber")
        wall.slab(m, s-width/2-.13, s+width/2+.13, top, top+.13, out, out+.08, "timber")

    def glaze(self, m, damage, storey, panes=None):
        """Frames lining each window with a pane near the outer face. In a wrecked building each
        window in turn loses its head and hangs its bars, keeps a shard of glass, or loses a jamb
        that ends up wedged across the opening; blown windows are bare holes. Whole panes go in
        `panes` when given. The pane and its crossbars are one removable sash;
        only the surrounding jambs, sill and lintel belong to the wall."""
        t, f = self.t, FRAME
        for i, (name, s, width, low, high, tile, bars) in enumerate(self.windows):
            if (name, s) in damage.blown or self.level(low) != storey:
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
            wall.slab(m, s-width/2-.1, s+width/2+.1, self.floor_of(storey), base, -t/2-.35, -t/2-.03, "bag")
            sandbags(m, wall.at(s-width/2-.1, 0, -t/2-.19), wall.at(s+width/2+.1, 0, -t/2-.19), base, 2, rng)
        if storey:
            return
        name, s, width = self.doorway
        wall = self.walls[name]
        side, end, near, far = s-width/2-.6, s+width/2+.2, t/2+.3, t/2+1.6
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
            wall.slab(m, s-width/2-.07, s+width/2+.07, low-.04, slit, out+.005, out+.045, "plank")
            wall.slab(m, s-width/2-.07, s+width/2+.07, slit+.16, high+.04, out+.005, out+.045, "plank")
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
    shell.eaves = [(3.72, -6.5, -4.3, 4.3), (3.72, 6.5, -4.3, 4.3)]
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
                part.block((s*2.163, 4.61, z), (4.813, .115, .833), "roof", rot=rotation(0, 0, -s*21.8))
                for x in (1.5, 3.21):
                    part.block((s*x, 5.56-.4*x, z), (1.63+.28*sin(i), .115, .844),
                               "zinc" if i % 5 or x < 3 else "roof", rot=rotation(0, 0, -s*21.8))

    def roof(part):
        for j in range(13):
            part.block((0, 3.82+j*.141, 0), (8.192-j*.58, .162, 12.653), "rust")
        slats(part, False)
        for z in (-4.62, 4.62):
            part.block((0, 5.619, z), (1.212, .644, 1.59), "vent")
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

    return shell.assemble(m, trim, roof, ruin, damage,
                          [(side, z) for side in ("left", "right") for z in (-3.98, .02, 4.02)]
                          + [("back", -2), ("back", 2)], seed=53)


def crossarm():
    m = Building("Utility")
    m.lathe((0,-.45,0),(0,7.48,0),[(0,.17),(.6,.14),(1,.092)],"log",10)
    for y in (6.13,7.176):
        m.rounded((0,y,0),(2.361,.122,.154),"wood",.02)
        for s in (-1,1):
            m.bar((s*.86,y,0),(0,y-.69,0),.063,.063,"alloy")
            for x in (s,s*.45):
                m.lathe((x,y+.06,0),(x,y+.3,0),[(0,.035),(.15,.09),(.3,.05),(.45,.09),(.6,.05),(.75,.08),(1,.03)],"cream",8)
    m.rounded((.237,5.46,0),(.457,.728,.48),"steel",.05,top="zinc")
    for i in range(5):
        m.rounded((.237,5.2+i*.11,.27),(.42,.035,.05),"alloy",.01)
    for y in (5.19,5.68):
        m.pipe((0,y,0),(0,y+.06,0),.175,"alloy",n=9)
    return m


def tank():
    m = Building("Cistern")
    for s in (-1,1):
        for k in (-1,1):
            m.bar((s*1.84,-.51,k*1.84),(s*1.31,6.73,k*1.31),.24,.24,"alloy")
        m.bar((s*1.83,.62,-1.71),(s*1.365,6.37,1.383),.146,.118,"rust")
        m.bar((-1.818,.631,s*1.833),(1.38,6.38,s*1.367),.109,.154,"rust")
    m.pipe((0,6.39,0),(0,6.7,0),2.349,"alloy",n=24)
    m.pipe((0,6.7,0),(0,9.569,0),2.224,"rust",n=24)
    m.pipe((0,9.54,0),(0,10.571,0),2.364,"zinc",.231,n=24)
    m.pipe((0,10.54,0),(0,10.78,0),.29,"alloy",n=12)
    m.pipe((0,10.78,0),(0,10.88,0),.39,"zinc",.23,n=12)
    m.pipe((.74,-.2,0),(.74,6.48,0),.106,"steel",n=8)
    for y in (7,8.1,9.31):
        m.pipe((0,y,0),(0,y+.116,0),2.278,"trim",n=24)
    for x in (-.284,.284):
        m.pipe((x,0,-2.39),(x,9.72,-2.39),.053,"steel",n=6)
    for j in range(28):
        m.bar((-.29,.193+j*.341,-2.39),(.29,.193+j*.341,-2.39),.055,.057,"steel")
    return m


def rail():
    m = Building("SplitRail")
    for x in (-1.72,1.72):
        m.lathe((x,-.34,0),(x+.02*x,1.13,.01),[(0,.07),(.9,.065),(1,.05)],"log",7)
    for y in (.41,.88):
        m.lathe((-1.85,y-.02,-.06),(1.85,y+.02,-.06),[(0,.05),(.5,.06),(1,.05)],"wood",6)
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
    m.bar((-2.81,3.32,2.37),(2.65,.05,-1.61),.25,.21,"bark")
    return m


def bridge():
    m=Building("Bridge")
    m.block((0,-.37,0),(23.5,.53,6.6),"alloy")
    for i in range(63):
        x=(i-31)*.372
        m.block((x,-.092,0),(.362,.18,6.62),"decking" if i%5 else "wood")
    for s in (-1,1):
        z=s*3.172
        m.block((0,.039,s*1.086),(23.5,.091,.738),"plank")
        m.block((0,.038,z),(23.8,.176,.262),"steel")
        m.block((0,1.183,z),(23.71,.146,.175),"trim")
        for i in range(-6,7):
            x=i*1.93
            m.block((x,.535,z),(.163,1.339,.166),"alloy")
            if i<6:
                m.bar((x,.135,z),(x+1.93,1.14,z),.086,.066,"steel")
                m.bar((x,1.14,z),(x+1.93,.135,z),.086,.066,"steel")
        for x in (-10.81,10.81):
            m.block((x,-.58,z),(.96,2.19,.442),"crete")
            m.block((x,.582,z),(.15,.98,.16),"cream")
            m.block((x,.953,z),(.17,.19,.18),"red")
        for x in (-5.6,5.6):
            m.pipe((x,-3.1,s*2.31),(x,-.41,s*2.31),.432,"crete",n=10)
    return m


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
    shell.door("front", 0, 2.2, 2.7)
    damage = Damage(blasts=[("left", 0, 1.5, 1.3, 1.1), ("right", 1, .75, 1, .6), ("back", 1.2, 1, .9, .9)],
                    broken={"front": [(2.5, 3.2, 2.6), (3.2, 3.9, 1.7)],
                            "right": [(-3.15, -2.2, 1.7), (-2.2, -1, 2.55), (-1, -.2, 3)]},
                    blown=frozenset(), debris=("brick", "plank", "log", "crete"))
    edge = 1.6  # the front slope is torn off beyond x = edge, over the broken corner

    def trim(part, damage):
        for x, z in [(x, -1) for x in (-3, -1.18, 1.18, 3)] + [(x, 1) for x in (-3, -1.8, -.6, .6, 1.8, 3)]:
            top = min(3.3745, shell.height("front" if z < 0 else "back", x, damage)-.05)
            box(part, (x-.07, -.0525, z*3.3065), (x+.07, top, z*3.4975), "log")
        for s in (-1, 1):
            box(part, (s*1.26, .02, -3.47), (s*2.36, 2.84, -3.37), "plank")
            part.bar((s*1.34, .2, -3.5), (s*2.28, 2.66, -3.5), .151, .06, "wood")
        for i in range(5):
            part.pipe((-3.5+i*.922, .478, 3.99), (-3.5+i*.922, .478, 5.22), .468, "straw", n=12)

    def roof(part):
        for s in (-1, 1):
            part.block((0, 4.149, s*1.781), (8.35, .191, 4.036), "roof", rot=rotation(25*s))
        for j in range(12):
            part.block((0, 3.387+.119*j, 0), (7.71, .127, 6.523-.53*j), "wood")
        part.block((0, 4.94, 0), (8.47, .147, .265), "trim")
        part.lathe((-4.24, 5.02, 0), (4.24, 5.02, 0), [(0, .1), (1, .1)], "roof", 8)
        for sx in (-1, 1):
            for sz in (-1, 1):
                part.bar((sx*4.2, 5.0, 0), (sx*4.2, 3.32, sz*3.62), .05, .22, "wood")

    def ruin(part):
        for j in range(12):
            half, y = (6.523-.53*j)/2, 3.387+.119*j
            box(part, (-3.855, y-.0635, -half), (-3.635, y+.0635, half), "wood")
            box(part, (3.635, y-.0635, max(-half, -.2)), (3.855, y+.0635, half), "wood")
        part.block((0, 4.149, 1.781), (8.35, .191, 4.036), "roof", rot=rotation(25))
        part.block(((edge-4.175)/2, 4.149, -1.781), (edge+4.175, .191, 4.036), "roof", rot=rotation(-25))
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

    shell.eaves = [(3.3, -3.62, -4.1, 4.1), (3.3, 3.62, -4.1, 4.1)]
    shell.assemble(m, trim, roof, ruin, damage,
                   [("left", 0), ("right", 0), ("back", 1.2), ("front", -2.65), ("front", 2.65)], seed=47)
    for variant in range(3):
        furnish_barn(m.joint(f"Rooms{variant}", ORIGIN), variant)
    return m


def house(mill):
    """A farmhouse or mill soldiers can enter. Ridge runs along X; the door is on the -Z front."""
    m = Building("Mill" if mill else "Farm")
    width = 6.2 if mill else 5.69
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
    shell.door("front", 0, door, 1.96)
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
        for s in (-1, 1):
            part.pipe((s*(x-.2), 3+rise, 2.913), (s*(x-.2), 3.095, 2.913), .074, "steel")

    def trim(part, damage):
        wrecked = damage is not INTACT
        if wrecked:
            part.bar((1.75, .1, -3.35), (3.4, .34, -4.15), .152, .14, "log")
        for s in (-1, 1):
            part.pipe((s*(x-.2), 3.095, 2.913), (s*(x-.2), 0, 2.913), .074, "steel")
            box(part, (1.947*s-.6055, 1.124, -3.0905), (1.947*s+.6055, 1.26, -2.8), "crete")
            if mill:
                box(part, (s*.66, .47, -2.92), (s*1.33, 2.43, -2.85), "plank")
            else:
                box(part, (s*.55, .46, -2.89), (s*.63, 2.5, -2.85), "plank")
                box(part, (s*.57, .47, -2.63), (s*1.1, 2.38, -2.58), "plank")
        if mill:
            box(part, (-1.4, 2.43, -2.95), (1.4, 2.49, -2.85), "steel")
            for i in range(9):
                y, z = .214+(i//4)*.34, 3.16+(i % 4)*.338
                part.pipe((-2.12, y, z), (1.99+.042*i, y, z), .181, "bark", cap="wood", n=9)
        else:
            box(part, (-.63, 2.42, -2.89), (.63, 2.5, -2.85), "plank")
        part.block((0, 2.524, -3.1), (2.81, .097, .81), "alloy", rot=rotation(-12))
        box(part, (-door/2-.2, -.05, -3.33), (door/2+.2, .23, -2.93), "crete")

    def slopes(part, keep):
        """Both roof planes and their ribs; the front plane only up to x = keep."""
        part.block((0, 3.69, 1.54), (width+.62, .19, 3.473), cover, rot=rotation(24))
        part.block(((keep-x-.31)/2, 3.69, -1.54), (keep+x+.31, .19, 3.473), cover, rot=rotation(-24))
        if not mill:
            part.pipe((-x-.31,4.49,0),(keep,4.49,0),.109,"rust",n=8)
            return
        for i in range(17):
            for s in (-1, 1) if (i-8)*width/16 < keep-.06 else (1,):
                part.block(((i-8)*width/16, 3.789, s*1.54), (.052, .04, 3.49), rib, .012, rotation(s*24))

    def lifted(build):
        def lift(part):
            k = len(part.verts)
            build(part)
            for v in part.verts[k:]:
                v.y += rise
        return lift

    @lifted
    def roof(part):
        for j in range(10):
            part.block((0, 3.104+.119*j, 0), (width-.008, .128, 5.519-.523*j), wall)
        slopes(part, x+.31)
        part.block((1.838, 4.601, 1.021), (.622, 1.97, .625), "brick")
        part.block((1.838, 5.597, 1.021), (.732, .202, .754), "crete", top="night")
        for dx in (-.14, .14):
            part.lathe((1.838+dx, 5.69, 1.021), (1.838+dx, 5.92, 1.021), [(0, .09), (.8, .075), (1, .085)], "clay", 8)
        # Ridge cap and bargeboards on both gables.
        part.lathe((-x-.32, 4.43, 0), (x+.32, 4.43, 0), [(0, .13), (1, .13)], "clay" if not mill else "zinc", 8)
        for sx in (-1, 1):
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
    shell.eaves = [(3.0+rise, -3.12, -x-.25, x+.25), (3.0+rise, 3.12, -x-.25, x+.25)]
    shores = [(side, z) for side in ("left", "right") for z in (-.802, .802)] + ([] if mill else [("back", 0)])
    shell.assemble(m, trim, roof, ruin, damage, shores, seed=43 if mill else 41)
    # Three furnishings of each floor; the game shows one per building.
    for variant in range(3):
        furnish_house(m.joint(f"Rooms{variant}", ORIGIN), mill, x, 0, variant)
        furnish_house(m.joint(f"Upper_Rooms{variant}", ORIGIN), mill, x, 1, variant)
    return m


def models():
    yield house(False)
    yield house(True)
    for create in (shed, crossarm, tank, rail, ruin, brush, bridge, barn):
        yield create()
