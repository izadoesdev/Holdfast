"""Rooms inside the farmhouses, mills and barns: partitions, stairs and furniture.

The plans mirror Structure.Rooms() in Assets/Scripts/Simulation/Structures.cs: every
window post, the way a soldier walks to it from the doorway and the spot beside the
window where they keep low. Furniture stands off those ways and spots, and furnish()
refuses a layout that blocks one. Model space: x across, y up, z deep, door at -z."""
from collections import namedtuple
from random import Random

GROUND, SPLIT, UPPER, TOP = .46, 3.1, 3.25, 5.75  # floor, underside and top of the upper floor, eaves
STAIRS = (-.6, .08, -.55, 2.25)  # x from, x to, z at the top step, z at the foot: rising toward the door
UPPER_WINDOWS = [("left", -1.3), ("left", 1.3), ("right", -1.3), ("right", 1.7), ("front", -1.6), ("front", 1.6)]
BODY = .27  # how far furniture keeps from a walked line, a post or a cover spot

Post = namedtuple("Post", "at facing storey via cover")


def house_plan(hx):
    """Window posts of a farmhouse or mill, ground floor then upper floor interleaved so a
    platoon holds both. via: (x, z, storey) from the doorway at (0, -2.4)."""
    px, lane = hx-.55, hx-.22-.67
    kitchen = [(-.33, -1.7, 0), (-1.3, -1.7, 0)]
    living = [(.36, -1.7, 0), (1.3, -1.7, 0)]
    back = [(.36, -1.7, 0), (.36, 1.8, 0), (1.3, 1.9, 0)]
    up = [(.36, -1.7, 0), (.36, 2.42, 0), (-.26, 2.42, 0), (-.26, -.8, 1), (-.2, -1.7, 1)]
    return [
        Post((-1.947, -2.3), (0, -1), 0, kitchen, (-1.167, -2.3)),
        Post((1.947, -2.3), (0, -1), 0, living, (1.167, -2.3)),
        Post((-1.6, -2.3), (0, -1), 1, up+[(-1.3, -1.7, 1)], (-.95, -2.3)),
        Post((1.6, -2.3), (0, -1), 1, up+[(1.3, -1.7, 1)], (.95, -2.3)),
        Post((-px, 0), (-1, 0), 0, kitchen+[(-lane, -1.15, 0), (-lane, -.35, 0)], (-px, .72)),
        Post((px, 0), (1, 0), 0, living+[(lane, -1.15, 0), (lane, -.35, 0)], (px, .72)),
        Post((-px, -1.3), (-1, 0), 1, up+[(-1.3, -1.7, 1)], (-px, -.55)),
        Post((px, -1.3), (1, 0), 1, up+[(1.3, -1.7, 1)], (px, -.55)),
        Post((-1.5, 2.3), (0, 1), 0, kitchen+[(-lane, -1.15, 0), (-lane, 1.35, 0)], (-.92, 2.3)),
        Post((1.5, 2.3), (0, 1), 0, back, (.92, 2.3)),
        Post((-px, 1.3), (-1, 0), 1, up+[(-1.3, -1.7, 1), (-lane, -.9, 1), (-lane, .95, 1)], (-px, .55)),
        Post((px, 1.7), (1, 0), 1, up+[(.36, -1.15, 1), (.36, 1.4, 1), (1.3, 1.4, 1)], (px, .95)),
        Post((-px, -1.604), (-1, 0), 0, kitchen, (-px, -.8)),
        Post((px, -1.604), (1, 0), 0, living, (px, -.8)),
        Post((-px, 1.604), (-1, 0), 0, kitchen+[(-lane, -1.15, 0), (-lane, 1.35, 0)], (-px, 2.38)),
        Post((px, 1.604), (1, 0), 0, back, (px, 2.38)),
    ]


def barn_plan():
    hub = (0, -2.2, 0)
    left, right = [hub, (-2.65, -2.0, 0)], [hub, (2.65, -2.0, 0)]
    return [
        Post((-3.35, -1.6), (-1, 0), 0, left, (-3.35, -.8)),
        Post((3.35, -1.6), (1, 0), 0, right, (3.35, -.8)),
        Post((-3.35, 1.6), (-1, 0), 0, left+[(-2.65, 1.3, 0)], (-3.35, .8)),
        Post((3.35, 1.6), (1, 0), 0, right+[(2.65, 1.3, 0)], (3.35, .8)),
        Post((-2.4, 2.82), (0, 1), 0, left+[(-2.65, 2.25, 0)], (-1.62, 2.82)),
        Post((0, 2.82), (0, 1), 0, left+[(-2.65, 2.25, 0), (-.9, 2.3, 0)], (.78, 2.82)),
        Post((2.4, 2.82), (0, 1), 0, right+[(2.65, 2.25, 0)], (1.62, 2.82)),
        Post((-.56, -2.82), (0, -1), 0, [], (-1.4, -2.82)),
        Post((.56, -2.82), (0, -1), 0, [], (1.4, -2.82)),
    ]


def _segment_gap(rect, a, b):
    """Shortest distance between a floor rectangle and a walked line."""
    x0, z0, x1, z1 = rect
    best = 9.0
    for i in range(41):
        t = i/40
        x, z = a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t
        dx, dz = max(x0-x, 0, x-x1), max(z0-z, 0, z-z1)
        best = min(best, (dx*dx+dz*dz)**.5)
    return best


class Room:
    """One storey's furniture in one part, checked against the posts on that storey."""

    def __init__(self, part, plan, storey, floor, bounds, door, blocked=()):
        self.m, self.floor, self.bounds = part, floor, bounds
        self.lines, self.spots = [], []
        for post in plan:
            points = [(door[0], door[1], 0)]+list(post.via)+[(post.at[0], post.at[1], post.storey)]
            for a, b in zip(points, points[1:]):
                if a[2] == b[2] == storey:
                    self.lines.append((a, b))
            if post.storey == storey:
                self.spots += [post.at, post.cover]
        self.blocked = list(blocked)
        self.placed = []

    def claim(self, rect, name):
        x0, z0, x1, z1 = rect
        bx0, bz0, bx1, bz1 = self.bounds
        assert bx0-1e-3 <= x0 < x1 <= bx1+1e-3 and bz0-1e-3 <= z0 < z1 <= bz1+1e-3, f"{name} outside the walls {rect}"
        for a, b in self.lines:
            gap = _segment_gap(rect, a, b)
            assert gap >= BODY, f"{name} {rect} blocks the way {a}->{b} ({gap:.2f} m clear)"
        for s in self.spots:
            gap = _segment_gap(rect, s, s)
            assert gap >= BODY, f"{name} {rect} sits on a post or cover spot {s}"
        for other, label in self.blocked+self.placed:
            assert rect[2] <= other[0]+1e-3 or other[2] <= rect[0]+1e-3 or rect[3] <= other[1]+1e-3 or \
                other[3] <= rect[1]+1e-3, f"{name} {rect} overlaps {label} {other}"
        self.placed.append((rect, name))

    # Pieces. Each takes its floor rectangle (x0, z0, x1, z1); `face` is the side a seat or
    # front looks toward: "+x", "-x", "+z" or "-z".

    def box(self, x0, y0, z0, x1, y1, z1, tile):
        f = self.floor
        self.m.block(((x0+x1)/2, f+(y0+y1)/2, (z0+z1)/2), (x1-x0, y1-y0, z1-z0), tile)

    def rug(self, rect, tile):
        x0, z0, x1, z1 = rect
        self.box(x0, 0, z0, x1, .015, z1, tile)
        self.box(x0+.08, .015, z0+.08, x1-.08, .02, z1-.08, "cream" if tile != "cream" else "canvas")
        self.box(x0+.12, .02, z0+.12, x1-.12, .024, z1-.12, tile)

    def table(self, rect, tile="wood", top=None, height=.76):
        self.claim(rect, "table")
        x0, z0, x1, z1 = rect
        self.box(x0, height-.05, z0, x1, height, z1, top or tile)
        for x in (x0+.04, x1-.09):
            for z in (z0+.04, z1-.09):
                self.box(x, 0, z, x+.05, height-.05, z+.05, tile)

    def chair(self, x, z, face, tile="wood"):
        r = .21
        self.claim((x-r, z-r, x+r, z+r), "chair")
        self.box(x-.2, .42, z-.2, x+.2, .47, z+.2, tile)
        for dx in (-.17, .14):
            for dz in (-.17, .14):
                self.box(x+dx, 0, z+dz, x+dx+.04, .42, z+dz+.04, tile)
        bx, bz = {"+x": (-1, 0), "-x": (1, 0), "+z": (0, -1), "-z": (0, 1)}[face]
        if bx:
            self.box(x+bx*.2-.02, .47, z-.2, x+bx*.2+.02, .95, z+.2, tile)
        else:
            self.box(x-.2, .47, z+bz*.2-.02, x+.2, .95, z+bz*.2+.02, tile)

    def bed(self, rect, head, blanket="rug"):
        """A bed with its headboard on the `head` side ("-x", "+x", "-z", "+z")."""
        self.claim(rect, "bed")
        x0, z0, x1, z1 = rect
        self.box(x0, .12, z0, x1, .32, z1, "wood")
        for x in (x0, x1-.06):
            for z in (z0, z1-.06):
                self.box(x, 0, z, x+.06, .12, z+.06, "wood")
        self.box(x0+.04, .32, z0+.04, x1-.04, .48, z1-.04, "cream")
        along = head[1]
        sign = -1 if head[0] == "-" else 1
        if along == "z":
            hz = z0 if sign < 0 else z1
            self.box(x0, 0, min(hz, hz-sign*.07), x1, .9, max(hz, hz-sign*.07), "wood")
            pz = hz-sign*.3
            self.box(x0+.1, .48, min(pz, hz-sign*.08), x1-.1, .6, max(pz, hz-sign*.08), "cream")
            fz = hz-sign*.62
            self.box(x0+.02, .48, min(fz, z1 if sign < 0 else z0), x1-.02, .55, max(fz, z1 if sign < 0 else z0), blanket)
        else:
            hx = x0 if sign < 0 else x1
            self.box(min(hx, hx-sign*.07), 0, z0, max(hx, hx-sign*.07), .9, z1, "wood")
            px = hx-sign*.3
            self.box(min(px, hx-sign*.08), .48, z0+.1, max(px, hx-sign*.08), .6, z1-.1, "cream")
            fx = hx-sign*.62
            self.box(min(fx, x1 if sign < 0 else x0), .48, z0+.02, max(fx, x1 if sign < 0 else x0), .55, z1-.02, blanket)

    def on_plinth(self, rect, height, tile):
        x0, z0, x1, z1 = rect
        self.box(x0, .06, z0, x1, height, z1, tile)
        self.box(x0+.03, 0, z0+.03, x1-.03, .06, z1-.03, "night")

    def cabinet(self, rect, height, tile="wood", top=None, doors=True):
        """Wardrobes, dressers, counters, cupboards: a carcass with a dark seam between doors."""
        self.claim(rect, "cabinet")
        self.on_plinth(rect, height, tile)
        x0, z0, x1, z1 = rect
        if top:
            self.box(x0-.02, height, z0-.02, x1+.02, height+.04, z1+.02, top)
        if doors:
            if x1-x0 > z1-z0:
                mid = (x0+x1)/2
                self.box(mid-.01, .1, z0-.005, mid+.01, height-.06, z1+.005, "night")
            else:
                mid = (z0+z1)/2
                self.box(x0-.005, .1, mid-.01, x1+.005, height-.06, mid+.01, "night")

    def shelves(self, rect, height, rng, boards=4, tile="plank"):
        self.claim(rect, "shelves")
        x0, z0, x1, z1 = rect
        long_x = x1-x0 > z1-z0
        for end in ((x0, x0+.04) if long_x else (z0, z0+.04)), ((x1-.04, x1) if long_x else (z1-.04, z1)):
            if long_x:
                self.box(end[0], 0, z0, end[1], height, z1, tile)
            else:
                self.box(x0, 0, end[0], x1, height, end[1], tile)
        for i in range(boards):
            y = .08+i*(height-.12)/(boards-1)
            self.box(x0, y, z0, x1, y+.03, z1, tile)
            if i == boards-1:
                break
            # Jars, tins and boxes on each board.
            span = (x1-x0) if long_x else (z1-z0)
            k = .06
            while k < span-.14:
                w = rng.uniform(.08, .2)
                h = rng.uniform(.1, min(.3, (height-.12)/(boards-1)-.06))
                tile_ = rng.choice(["crate", "cream", "alloy", "canvas", "red", "bag", "zinc"])
                if rng.random() < .8:
                    if long_x:
                        self.box(x0+k, y+.03, z0+.03, x0+k+w, y+.03+h, z1-.03, tile_)
                    else:
                        self.box(x0+.03, y+.03, z0+k, x1-.03, y+.03+h, z0+k+w, tile_)
                k += w+rng.uniform(.02, .08)

    def stove(self, rect, flue_top):
        self.claim(rect, "stove")
        x0, z0, x1, z1 = rect
        self.box(x0, 0, z0, x1, .08, z1, "crete")
        self.box(x0+.03, .08, z0+.03, x1-.03, .82, z1-.03, "night")
        self.box(x0, .82, z0, x1, .87, z1, "steel")
        cx, cz = (x0+x1)/2, (z0+z1)/2
        self.m.pipe((cx, self.floor+.87, cz), (cx, flue_top, cz), .07, "zinc", n=8)

    def sofa(self, rect, face, tile="fabric"):
        self.claim(rect, "sofa")
        x0, z0, x1, z1 = rect
        self.on_plinth(rect, .42, tile)
        d = {"+x": (x0, x0+.18, z0, z1), "-x": (x1-.18, x1, z0, z1),
             "+z": (x0, x1, z0, z0+.18), "-z": (x0, x1, z1-.18, z1)}[face]
        self.box(d[0], .42, d[2], d[1], .85, d[3], tile)
        if face in ("+x", "-x"):
            for z in (z0, z1-.14):
                self.box(x0, .42, z, x1, .62, z+.14, tile)
        else:
            for x in (x0, x1-.14):
                self.box(x, .42, z0, x+.14, .62, z1, tile)

    def crates(self, rect, rng, high=2):
        self.claim(rect, "crates")
        x0, z0, x1, z1 = rect
        tops = [0, 0] if x1-x0 > .9 else [0]
        width = (x1-x0)/len(tops)
        for level in range(high):
            inset = .04*level
            for k, y in enumerate(tops):
                a = x0+k*width
                tops[k] = y+rng.uniform(.38, .55)
                self.box(a+inset, y, z0+inset, a+width-.03, tops[k], z1-inset, rng.choice(["crate", "crate", "cargo"]))
            if rng.random() < .4:
                break

    def barrels(self, rect, tile="rust"):
        self.claim(rect, "barrels")
        x0, z0, x1, z1 = rect
        r = min(x1-x0, z1-z0)/2-.01
        n = max(1, round(max(x1-x0, z1-z0)/(2*r+.02)))
        for i in range(n):
            t = (i+.5)/n
            cx = x0+(x1-x0)*t if x1-x0 > z1-z0 else (x0+x1)/2
            cz = (z0+z1)/2 if x1-x0 > z1-z0 else z0+(z1-z0)*t
            self.m.lathe((cx, self.floor, cz), (cx, self.floor+.88, cz), [(0, r*.9), (.5, r), (1, r*.9)], tile, 10)

    def sacks(self, rect, rng):
        self.claim(rect, "sacks")
        x0, z0, x1, z1 = rect
        # Lay two across the seams of three. Flat, soft shoulders meet the tier above.
        width, depth = x1-x0, z1-z0
        stride, height = max(width, depth)/3, .18
        for layer, count in enumerate((3, 2)):
            y = self.floor+height*(layer+.5)
            for i in range(count):
                along = (i-(count-1)/2)*stride
                x, z = (along, 0) if width>depth else (0, along)
                w, d = stride*rng.uniform(.88, 1), min(width, depth, .4)*rng.uniform(.86, 1)
                size = (w, height, d) if width>depth else (d, height, w)
                self.m.rounded(((x0+x1)/2+x, y, (z0+z1)/2+z), size,
                               rng.choice(["bag", "canvas"]), w*rng.uniform(.1, .16))

    def bales(self, rect, rng, high=2):
        self.claim(rect, "hay")
        x0, z0, x1, z1 = rect
        along_x = x1-x0 >= z1-z0
        n = max(1, round(((x1-x0) if along_x else (z1-z0))/.9))
        height = .4
        for level in range(high):
            base = level*height
            for i in range(n-level % 2):
                t0, t1 = (i+.5*(level % 2))/n, (i+1+.5*(level % 2))/n
                if along_x:
                    self.box(x0+(x1-x0)*t0+.02, base, z0, x0+(x1-x0)*t1-.02, base+height, z1, "straw")
                else:
                    self.box(x0, base, z0+(z1-z0)*t0+.02, x1, base+height, z0+(z1-z0)*t1-.02, "straw")

    def bench(self, rect, rng):
        """A workbench with a vice, a tool board above it on the wall side."""
        self.table(rect, "timber", "plank", .86)
        x0, z0, x1, z1 = rect
        self.box(x0+.05, .12, z0+.05, x1-.05, .16, z1-.05, "plank")
        self.box(x1-.22, .86, z0+.05, x1-.08, .98, z0+.2, "steel")
        for i in range(3):
            a = x0+.15+i*.32
            if a+.2 < x1-.25:
                self.box(a, .86, z0+.15, a+.2, .9, z0+.24, rng.choice(["steel", "rust", "alloy"]))

    def sawhorse(self, x, z):
        self.claim((x-.5, z-.25, x+.5, z+.25), "sawhorse")
        self.box(x-.5, .62, z-.04, x+.5, .68, z+.04, "timber")
        for dx in (-.4, .4):
            for side in (-1, 1):
                self.m.hull([(self.floor, .04, .04, 0, x+dx, z+side*.18),
                             (self.floor+.62, .04, .04, 0, x+dx, z+side*.02)], "timber")
        self.box(x-.3, .68, z-.12, x+.45, .72, z+.12, "plank")

    def timber(self, rect, rng):
        """Sawn boards stacked on bearers."""
        self.claim(rect, "lumber")
        x0, z0, x1, z1 = rect
        along_x = x1-x0 >= z1-z0
        for k in (.15, .5, .85):
            if along_x:
                self.box(x0+(x1-x0)*k-.04, 0, z0, x0+(x1-x0)*k+.04, .08, z1, "log")
            else:
                self.box(x0, 0, z0+(z1-z0)*k-.04, x1, .08, z0+(z1-z0)*k+.04, "log")
        thickness = .05
        for layer in range(rng.randint(5, 8)):
            y = .08+layer*thickness
            span = (z1-z0) if along_x else (x1-x0)
            n = max(2, int(span/.2))
            for i in range(n):
                a = i*span/n+.01
                b = (i+1)*span/n-.01
                if along_x:
                    self.box(x0+rng.uniform(0, .1), y, z0+a, x1-rng.uniform(0, .1), y+thickness, z0+b, "plank")
                else:
                    self.box(x0+a, y, z0+rng.uniform(0, .1), x0+b, y+thickness, z1-rng.uniform(0, .1), "plank")

    def cart(self, rect):
        self.claim(rect, "cart")
        x0, z0, x1, z1 = rect
        self.box(x0, .45, z0, x1, .52, z1, "plank")
        for side in (z0, z1-.05):
            self.box(x0, .52, side, x1, .85, side+.05, "wood")
        self.box(x0, .52, z0, x0+.05, .85, z1, "wood")
        self.box(x1-.05, .52, z0, x1, .85, z1, "wood")
        mid, radius = (x0+x1)/2, .38
        axle = self.floor+radius
        for z in (z0-.02, z1+.02):
            self.m.lathe((mid, axle, z-.03), (mid, axle, z+.03), [(0, radius), (1, radius)], "wood", 12)
        self.box(x1, .45, (z0+z1)/2-.03, x1+.01, .5, (z0+z1)/2+.03, "wood")

    def trough(self, rect):
        self.claim(rect, "trough")
        x0, z0, x1, z1 = rect
        self.box(x0, 0, z0, x1, .45, z1, "timber")
        self.box(x0+.05, .3, z0+.05, x1-.05, .44, z1-.05, "straw")


def solid(m, center, size, tile):
    """Keep structural blocks for the shot survey, independently of furniture."""
    m.block(center, size, tile)
    if not hasattr(m, "partitions"):
        m.partitions = []
    m.partitions.append(tuple(tuple(c+s*d for c,d in zip(center,size)) for s in (-.5,.5)))


def partition(m, axis, at, start, end, floor, height, gaps, tile):
    """Place the wall on a fixed x or z, with jambs up to each lintel."""
    def block(s, y, length, h, depth, paint):
        if axis=="x":
            solid(m, (at, floor+y, s), (depth, h, length), paint)
        else:
            solid(m, (s, floor+y, at), (length, h, depth), paint)

    head = 2.05
    cuts = [start]+[c for gap in sorted(gaps) for c in gap]+[end]
    for a, b in zip(cuts[::2], cuts[1::2]):
        if b-a > 1e-3:
            block((a+b)/2, height/2, b-a, height, .1, tile)
    for a, b in gaps:
        block((a+b)/2, (height+head)/2, b-a, height-head, .1, tile)
        for edge in (a, b):
            block(edge, head/2, .06, head, .14, "timber")


def stairs(m):
    """A closed flight from the back of the hall up to the landing over the front door."""
    x0, x1, top, foot = STAIRS
    steps = 11
    rise, run = (UPPER-GROUND)/steps, (foot-top)/steps
    for i in range(steps):
        z = foot-(i+1)*run
        solid(m, ((x0+x1)/2, GROUND+(i+1)*rise/2, z+run/2), (x1-x0, (i+1)*rise, run), "plank")
        m.block(((x0+x1)/2, GROUND+(i+1)*rise+.012, z+run/2+.01), (x1-x0+.02, .025, run+.03), "wood")
    # Handrail on the open side, on posts at the foot and the top.
    m.bar((x1+.02, GROUND+.95, foot), (x1+.02, UPPER+.92, top), .05, .06, "wood")
    for z, y in ((foot, GROUND), (top+.05, UPPER-.02)):
        m.block((x1+.02, y+.5, z), (.08, 1.0, .08), "timber")


def landing_rail(m, through=False):
    """The rail round the stairwell on the upper floor."""
    x0, x1, top, foot = STAIRS
    height = .95
    m.block((x1+.02, UPPER+height, (top+foot)/2), (.05, .05, foot-top), "wood")
    for i in range(9):
        z = top+.1+i*(foot-top-.2)/8
        m.block((x1+.02, UPPER+height/2, z), (.035, height, .035), "timber")
    if through:
        return  # A second flight starts here.
    m.block(((x0+x1)/2, UPPER+height, foot+.02), (x1-x0, .05, .05), "wood")
    for k in (.25, .5, .75):
        m.block((x0+(x1-x0)*k, UPPER+height/2, foot+.02), (.035, height, .035), "timber")


def furnish_house(m, mill, hx, storey, variant):
    """Partitions, stairs and one furnishing of one storey. Variants differ by which
    rooms are which and what stands in them; every variant keeps every way clear."""
    ix, iz = hx-.22, 2.63
    plan = house_plan(hx)
    rng = Random(101+7*storey+31*variant+3*mill)
    wall = "timber" if mill else "plaster"
    door = (0, -2.4)
    stair = ((STAIRS[0], STAIRS[2], STAIRS[1], STAIRS[3]), "stairs")
    if storey == 0:
        floor, height = GROUND, SPLIT-GROUND
        if not mill:
            partition(m, "x", -.65, -iz, iz, floor, height, [(-2.1, -1.3)], wall)
            partition(m, "x", .65, -iz, iz, floor, height, [(-2.1, -1.3), (1.4, 2.2)], wall)
        partition(m, "z", 1.0, -ix, -.7, floor, height, [(-ix+.67-.42, -ix+.67+.42)], wall)
        if not mill:
            partition(m, "z", 1.0, .7, ix, floor, height, [], wall)
        stairs(m)
        partitions = [((-.7, -iz, -.6, iz), "hall wall"), ((.6, -iz, .7, iz), "hall wall"),
                      ((-ix, .95, -.7, 1.05), "divider"), ((.7, .95, ix, 1.05), "divider")]
        room = Room(m, plan, 0, floor, (-ix, -iz, ix, iz), door, [stair]+(partitions if not mill else partitions[2:3]))
        if mill:
            workshop(room, ix, variant, rng)
        else:
            ground_floor(room, ix, variant, rng)
    else:
        floor, height = UPPER, TOP-UPPER
        partition(m, "x", -.65, -iz, iz, floor, height, [(-2.1, -1.3)], wall)
        partition(m, "x", .65, -iz, iz, floor, height, [(-2.1, -1.3), (1.0, 1.8)], wall)
        partition(m, "z", .5, .7, ix, floor, height, [], wall)
        landing_rail(m)
        partitions = [((-.7, -iz, -.6, iz), "hall wall"), ((.6, -iz, .7, iz), "hall wall"), ((.7, .45, ix, .55), "divider")]
        room = Room(m, plan, 1, floor, (-ix, -iz, ix, iz), door, [stair]+partitions)
        upstairs(room, ix, mill, variant, rng)
    return room


def ground_floor(r, ix, variant, rng):
    """Kitchen (front left), pantry (back left), parlour (front right), study (back right);
    variant 1 makes the parlour a bedroom, variant 2 is a house left in a hurry."""
    lane = ix-.67
    # Kitchen: a stove on the pantry wall, a dresser on the hall wall, the table between.
    r.stove((-1.55, .45, -1.05, .92), SPLIT)
    r.cabinet((-.98, -1.1, -.72, .4), 1.9, "wood", "plank")
    if variant == 2:
        # The table knocked on its side against the stove, a chair left by it.
        r.claim((-1.6, -.95, -1.05, -.05), "upturned table")
        r.box(-1.6, 0, -.95, -1.55, .76, -.05, "wood")
        for z in (-.95, -.14):
            r.box(-1.55, .3, z, -1.05, .35, z+.09, "wood")
        r.chair(-1.3, .2, "-z")
    else:
        r.table((-1.6, -.95, -1.08, -.05), "wood")
        r.chair(-1.34, .17, "-z")
        if variant == 0:
            r.rug((-1.75, -1.2, -1.0, .25), "rug")
    # Pantry: shelves on the hall wall, crates or sacks beside them.
    r.shelves((-.98, 1.1, -.72, 1.58), 1.8, rng)
    if variant == 1:
        r.sacks((-1.55, 1.1, -1.03, 1.55), rng)
    else:
        r.crates((-1.5, 1.1, -1.04, 1.5), rng)
    r.barrels((-1.02, 1.64, -.72, 1.96), "wood")
    # Front right: parlour or bedroom.
    if variant == 1:
        r.bed((.75, -1.05, 1.55, .9), "+z", "fabric")
        r.cabinet((1.62, .55, 2.0, .93), 1.0, "wood", "plank")
    else:
        r.sofa((.75, -.95, 1.2, .55), "+x", "fabric" if variant == 0 else "canvas")
        r.table((1.33, -.5, 1.68, .15), "wood", height=.45)
        if variant == 0:
            r.rug((1.25, -1.15, 1.75, .85), "rug")
            r.cabinet((1.3, .6, 1.95, .93), .95, "wood", "plank")
        else:
            r.crates((1.3, .55, 1.95, .93), rng, 1)
    # Back right: a desk and a cupboard in the study.
    r.table((1.45, 1.08, 2.0, 1.36), "wood")
    if variant != 2:
        r.cabinet((.75, 1.08, 1.05, 1.5), 1.7, "wood", "plank")


def workshop(r, ix, variant, rng):
    """The mill's ground floor: benches, sawhorses and stacked boards in one open room."""
    r.bench((-1.62, -1.0, -.68, -.4), rng)
    if variant == 1:
        r.crates((-1.62, -.1, -.7, .6), rng)
    else:
        r.timber((-1.62, -.1, -.68, .9), rng)
    r.shelves((-.98, 1.1, -.68, 1.58), 1.8, rng)
    if variant == 2:
        r.crates((-1.55, 1.1, -1.03, 1.5), rng)
    else:
        r.sacks((-1.6, 1.1, -1.03, 1.6), rng)
    if variant == 0:
        r.sawhorse(1.15, -.2)
        r.bench((.72, .45, 1.6, .92), rng)
    else:
        r.bench((.75, -.9, 1.6, -.3), rng) if variant == 1 else r.timber((.72, -.9, 1.6, -.25), rng)
        r.sawhorse(1.2, .25)
    r.stove((1.75, .5, 2.15, .92), SPLIT)
    r.barrels((.8, 1.0, 1.6, 1.4), "rust")


def upstairs(r, ix, mill, variant, rng):
    """Two bedrooms and a box room in the farmhouse; in the mill a bunk room, the
    office and the store."""
    edge = ix-.03
    if mill:
        r.bed((-1.55, .6, -.75, 2.55), "+z", "canvas")
        r.bed((-1.5, -1.05, -.75, .45), "-z", "canvas")
        r.crates((-2.55 if ix < 2.7 else -2.8, 2.05, -2.05 if ix < 2.7 else -2.3, 2.58), rng)
        r.table((.75, -1.2, 1.45, -.45), "timber", "plank")
        r.chair(1.1, -.2, "-z")
        r.cabinet((1.7, .0, 2.5, .43), 1.25, "steel", "alloy")
        r.crates((.75, 1.95, 1.9, 2.55), rng)
        r.sacks((.75, .6, 1.6, 1.1), rng)
        return
    r.bed((-1.55, .6, -.75, 2.55), "+z", "rug" if variant != 1 else "fabric")
    r.cabinet((-1.35, -1.15, -.75, -.6), 1.95, "wood", "wood")
    r.cabinet((-2.55 if ix < 2.7 else -2.8, 2.08, -2.08 if ix < 2.7 else -2.33, 2.58), .55, "wood", "plank", False)
    if variant != 2:
        r.rug((-1.75, -.4, -.9, .45), "rug" if variant == 0 else "fabric")
    if variant == 1:
        r.bed((.75, -1.25, 1.58, .42), "+z", "rug")
        r.cabinet((1.9, -.1, 2.55, .42), 1.6, "wood", "wood")
    else:
        r.bed((.78, -1.25, 1.6, .42), "+z", "fabric")
        r.chair(1.95, .1, "-z")
    if variant == 2:
        r.crates((.75, 1.95, 1.95, 2.55), rng)
        r.sacks((.75, .6, 1.5, 1.05), rng)
    else:
        r.table((.75, .6, 1.15, 1.05), "wood", "cream")  # washstand
        r.cabinet((.75, 2.0, 1.6, 2.58), .85, "wood", "plank")


def furnish_barn(m, variant):
    plan = barn_plan()
    rng = Random(77+variant)
    r = Room(m, plan, 0, .12, (-3.68, -3.15, 3.68, 3.15), (0, -2.92))
    if variant == 0:
        r.bales((-2.25, .3, -1.1, 1.9), rng, 3)
        r.cart((-.6, -1.3, 1.5, -.25))
        r.trough((.2, .8, 2.2, 1.15))
        r.bales((1.4, 1.45, 2.25, 1.9), rng, 2)
    elif variant == 1:
        r.crates((-2.2, -1.6, -1.2, -.8), rng, 2)
        r.crates((-2.2, -.4, -1.2, .4), rng, 2)
        r.sacks((-.9, -1.5, .2, -.6), rng)
        r.barrels((.6, -1.5, 2.2, -1.07), "rust")
        r.crates((.6, .1, 2.2, 1.0), rng, 2)
        r.bales((-2.25, 1.0, -.6, 1.9), rng, 2)
    else:
        for x in (-1.2, .3, 1.8):  # stalls: low boarded walls
            r.claim((x-.04, 0, x+.04, 1.9), "stall")
            r.box(x-.04, 0, 0, x+.04, 1.2, 1.9, "timber")
        r.trough((-2.2, 1.55, -1.3, 1.9))
        r.trough((.4, 1.55, 1.7, 1.9))
        r.bales((-2.2, -1.6, -.7, -.9), rng, 2)
        r.cart((.4, -1.5, 2.2, -.55))
    return r


def plot(rooms, path):
    """Top-down sketch of furnished storeys: footprints, walked lines and cover spots."""
    from PIL import Image, ImageDraw
    scale = 60
    images = []
    for title, r in rooms:
        bx0, bz0, bx1, bz1 = r.bounds
        w, h = int((bx1-bx0+1)*scale), int((bz1-bz0+1)*scale)
        img = Image.new("RGB", (w, h+20), "white")
        d = ImageDraw.Draw(img)

        def p(x, z):
            return ((x-bx0+.5)*scale, h-(z-bz0+.5)*scale)
        d.rectangle([p(bx0, bz1), p(bx1, bz0)], outline="black")
        for rect, name in r.blocked:
            d.rectangle([p(rect[0], rect[3]), p(rect[2], rect[1])], fill="#888")
        for rect, name in r.placed:
            d.rectangle([p(rect[0], rect[3]), p(rect[2], rect[1])], fill="#c96", outline="#630")
        for a, b in r.lines:
            d.line([p(*a[:2]), p(*b[:2])], fill="blue", width=2)
        for s in r.spots:
            q = p(*s)
            d.ellipse([q[0]-6, q[1]-6, q[0]+6, q[1]+6], outline="red", width=2)
        d.text((4, h+4), title, fill="black")
        images.append(img)
    sheet = Image.new("RGB", (sum(i.width for i in images), max(i.height for i in images)), "white")
    x = 0
    for img in images:
        sheet.paste(img, (x, 0))
        x += img.width
    sheet.save(path)
