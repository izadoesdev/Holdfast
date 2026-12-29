"""Rooms inside the farmhouses, mills and barns: partitions, stairs and furniture.

The plans mirror Structure.Rooms() in Assets/Scripts/Simulation/Structures.cs: every
window post, the way a soldier walks to it from the doorway and the spot beside the
window where they keep low. Furniture stands off those ways and spots, and furnish()
refuses a layout that blocks one. Model space: x across, y up, z deep, door at -z."""
from collections import namedtuple
from copy import copy
from random import Random
from types import SimpleNamespace
from mathutils import Vector
from mathutils.geometry import normal

GROUND, UPPER, TOP = .46, 3.25, 5.75  # ground floor, upper floor, eaves
STAIRS = (-.6, .08, -.55, 2.25)  # x from, x to, z at the top step, z at the foot: rising toward the door
STAIRWELL = (STAIRS[0], STAIRS[2], STAIRS[1], STAIRS[3])
STEPS = 11
UPPER_WINDOWS = [("left", -1.3), ("left", 1.3), ("right", -1.3), ("right", 1.7), ("front", -1.6), ("front", 1.6)]
BODY = .27  # how far furniture keeps from a walked line, a post or a cover spot
ABREAST = .55  # between a man at his window and one who walks past (Person.Gap in Interiors.cs)

Post = namedtuple("Post", "at facing storey via cover")
UP = [(.36, -1.7, 0), (.36, 2.42, 0), (-.26, 2.42, 0), (-.26, -.8, 1), (-.2, -1.7, 1)]


def house_plan(hx):
    """Window posts of a farmhouse or mill, ground floor then upper floor interleaved so a
    platoon holds both. via: (x, z, storey) from the doorway at (0, -2.4)."""
    px, lane = hx-.55, hx-.22-.67
    kitchen = [(-.33, -1.7, 0), (-1.3, -1.7, 0)]
    living = [(.36, -1.7, 0), (1.3, -1.7, 0)]
    back = [(.36, -1.7, 0), (.36, 1.8, 0), (1.3, 1.9, 0)]
    up = UP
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


def _sidesteps(lines, spots):
    """Where a man walks who keeps his distance from those standing beside his way (Person.Sidestep)."""
    for a, b in lines:
        length = ((b[0]-a[0])**2+(b[1]-a[1])**2)**.5
        for i in range(41):
            x, z = a[0]+(b[0]-a[0])*i/40, a[1]+(b[1]-a[1])*i/40
            for sx, sz in spots:
                along = ((sx-x)*(b[0]-a[0])+(sz-z)*(b[1]-a[1]))/length
                dx, dz = x-sx+along*(b[0]-a[0])/length, z-sz+along*(b[1]-a[1])/length
                across = (dx*dx+dz*dz)**.5
                short = ABREAST*(1-along*along/1.44)-across
                if short > 0 and across > .05:
                    yield x+dx/across*short, z+dz/across*short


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
        self.lines, self.spots, halls = [], [], []
        for post in plan:
            points = [(door[0], door[1], 0)]+list(post.via)+[(post.at[0], post.at[1], post.storey)]
            for a, b in zip(points, points[1:]):
                if a[2] == b[2] == storey:
                    self.lines.append((a, b))
                    if b is not points[-1]:
                        halls.append((a, b))
            if post.storey == storey:
                self.spots += [post.at, post.cover]
        self.asides = set(_sidesteps(halls, self.spots))
        self.blocked = list(blocked)
        self.entry = (-.26,-.80) if storey else door
        self.placed, self.cover, self.pieces = [], [], []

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
        for s in self.asides:
            gap = _segment_gap(rect, s, s)
            assert gap >= BODY, f"{name} {rect} leaves no way round a man at his window at {s} ({gap:.2f} m clear)"
        for other, label in self.blocked+self.placed:
            assert rect[2] <= other[0]+1e-3 or other[2] <= rect[0]+1e-3 or rect[3] <= other[1]+1e-3 or \
                other[3] <= rect[1]+1e-3, f"{name} {rect} overlaps {label} {other}"
        self.placed.append((rect, name))
        self.pieces.append((rect,len(self.m.verts)))

    def screens(self):
        # A claim starts the piece, including the stock on a counter or an open rack.
        for i,((a,b,c,d),start) in enumerate(self.pieces):
            if any((a,b)==(x,z) for (x,_,z),_ in self.cover):
                continue
            end = self.pieces[i+1][1] if i+1<len(self.pieces) else len(self.m.verts)
            top = max(v[1] for v in self.m.verts[start:end])
            if top>self.floor+1.10001:
                yield ((a,self.floor,b),(c,top,d))

    # Pieces. Each takes its floor rectangle (x0, z0, x1, z1); `face` is the side a seat or
    # front looks toward: "+x", "-x", "+z" or "-z".

    def box(self, x0, y0, z0, x1, y1, z1, tile):
        f = self.floor
        self.m.block(((x0+x1)/2, f+(y0+y1)/2, (z0+z1)/2), (x1-x0, y1-y0, z1-z0), tile)

    def finish(self, rect, y, tile, uv=None):
        a,b,c,d = rect
        panel(self.m,[Vector((x,self.floor+y,z)) for x,z in ((a,b),(a,d),(c,d),(c,b))],tile,uv)

    def cover_block(self, rect, cap, use):
        self.claim(rect,use)
        a,b,c,d = rect
        self.cover.append(((a,self.floor,b),(c,self.floor+cap,d)))
        # Continue the ray from the entrance to the first face beyond the centre.
        dx,dz = (a+c)/2-self.entry[0],(b+d)/2-self.entry[1]
        if abs(dx)*(d-b)>abs(dz)*(c-a):
            free = (c,b,c+.62,d) if dx>0 else (a-.62,b,a,d)
        else:
            free = (a,d,c,d+.62) if dz>0 else (a,b-.62,c,b)
        for other,label in self.placed+self.blocked:
            assert min(free[2],other[2])-max(free[0],other[0])<.001 or min(free[3],other[3])-max(free[1],other[1])<.001, (free,label)
        self.placed.append((free,"kneeling behind "+use))

    def check_access(self):
        """Each kneeling position needs a straight 40 cm passage to a walked segment."""
        obstacles = [r for r,label in self.placed+self.blocked if not label.startswith("kneeling behind ")
                     and label not in ("rear aisle","stairwell aisle","clear approach","broken plaster and glass")]

        def clear(x,z,u,v):
            # Separating axes of a segment and the rectangles expanded by half the passage.
            dx,dz = u-x,v-z
            for a,b,c,d in obstacles:
                if max(u,x)<=a-.2 or min(u,x)>=c+.2 or max(v,z)<=b-.2 or min(v,z)>=d+.2:
                    continue
                if abs(dx*(b+d-2*z)-dz*(a+c-2*x)) < abs(dx)*(d-b+.4)+abs(dz)*(c-a+.4):
                    return False
            return True

        ways = {(a[0],a[1],b[0],b[1]) for a,b in self.lines}
        for (a,b,c,d),label in self.placed:
            if label.startswith("kneeling behind "):
                x,z = (a+c)/2,(b+d)/2
                assert any(clear(x,z,u+(w-u)*t/40,v+(q-v)*t/40)
                           for u,v,w,q in ways for t in range(41)), (self.m.name,label,x,z)

    def masonry(self, rect, use):
        """Survey the solid base through its cap. Handles, burners and crockery don't stop fire."""
        a,b,c,d = rect
        cap = .844 if use=="washstand" else .93
        self.cover_block(rect,cap,use)
        self.box(a,0,b,c,.14,d,"brick")
        self.box(a+.01,.14,b+.01,c-.01,cap-.09,d-.01,"cream" if use=="heater" else "plaster")
        self.box(a,cap-.09,b,c,cap,d,"alloy" if use=="stove" else "crete")
        if use in ("stove","heater"):
            self.box(a+.12,.28,b-.012,c-.12,.61,b+.012,"steel")
            self.box(a+.19,.35,b-.018,c-.19,.54,b-.012,"night")
        if use=="heater":
            self.box(a+.22,.43,b-.043,a+.38,.46,b-.018,"alloy")
            self.m.tube([(a+.22,self.floor+h,z) for h,z in
                         ((cap,b+.12),(1.89,b+.12),(2.01,b+.07),(2.07,b-.06),(2.07,self.bounds[1]))],
                        .076,"steel",n=7)
        if use=="stove":
            for x in (a+.24,c-.23):
                self.m.pipe((x,self.floor+.93,(b+d)/2),(x,self.floor+.95,(b+d)/2),.153,"steel",n=9)
        if use=="washstand":
            x,z = (a+c)/2-.073,(b+d)/2
            self.m.lathe((x,self.floor+.844,z),(x,self.floor+.93,z),
                         [(0,.156),(.84,.223),(1,.217),(1,.188),(.23,.141)],"cream",14,top="glass")
            self.box(c-.193,.844,b+.038,c-.041,.886,d-.038,"fabric")
            self.box(c-.19,.886,b+.081,c-.043,.897,b+.124,"cream")

    def strongpoint(self, level, variant, use):
        """Low masonry opposite the entry, clear of the stair aisle and perimeter patrol."""
        offset = variant*.045
        if level:
            rect = (.85+offset,-1.36,1.51+offset,-.89)
        else:
            rect = (-1.48,-1.29,-.84,-.78-offset)
        self.masonry(rect,use)

    def desk(self, x, z, variant):
        self.table((x-.216,z-.427,x+.216,z+.427),"timber","plank" if variant else "wood")
        self.finish((x-.201,z-.22,x+.201,z+.14),.765,"fabric" if variant else "log")
        self.box(x-.18,.767,z-.15,x+.12,.795,z+.10,"cream")
        for i in range(3):
            self.box(x-.2+i*.14,.76,z+.24,x-.08+i*.14,.91+.06*(i%2),z+.44,
                     ("rug","cream","fabric")[i])

    def files(self, x, z, variant):
        """A pair of open shelves over closed archival drawers."""
        self.cabinet((x-.223,z-.531,x+.223,z+.531),.79,"log","wood")
        for i in (-1,1):
            self.box(x-.215,.83,z+i*.508-.022,x+.215,1.64,z+i*.508+.022,"timber")
        for row in range(2):
            h=.83+.4*row
            self.box(x-.22,h+.354,z-.51,x+.22,h+.4,z+.51,"wood")
            for i in range(3):
                v=z-.47+i*.314
                self.box(x-.179,h,v,x+.179,h+.293+.019*((i+row)%3),v+.297,
                         ("fabric","bag","cream","rug")[(i+variant+row)%4])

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

    def bales(self, rect, high=2):
        self.claim(rect, "hay")
        x0, z0, x1, z1 = rect
        along_x = x1-x0 >= z1-z0
        n = max(2, round(((x1-x0) if along_x else (z1-z0))/.9))
        height = .4
        for level in range(high):
            base = level*height
            for i in range(n-level % 2):
                t0, t1 = (i+.5*(level % 2))/n, (i+1+.5*(level % 2))/n
                if along_x:
                    self.box(x0+(x1-x0)*t0+.02, base, z0, x0+(x1-x0)*t1-.02, base+height, z1, "straw")
                else:
                    self.box(x0, base, z0+(z1-z0)*t0+.02, x1, base+height, z0+(z1-z0)*t1-.02, "straw")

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
        self.finish((x0+.05,z0+.05,x1-.05,z1-.05),.454,"straw")


def solid(m, center, size, tile, cut=None):
    """Keep structural blocks for the shot survey, independently of furniture."""
    if cut is None:
        m.block(center, size, tile)
    else:
        x,y,z = center
        w,h,d = size
        m.block((x,y+(cut-h)/2,z), (w,cut,d), tile)
    if not hasattr(m, "partitions"):
        m.partitions = []
    m.partitions.append(tuple(tuple(c+s*d for c,d in zip(center,size)) for s in (-.5,.5)))


def stairs(m, tread=None, stock=None):
    """A closed flight from the back of the hall up to the landing over the front door."""
    x0, x1, top, foot = STAIRS
    rise, run = (UPPER-GROUND)/STEPS, (foot-top)/STEPS
    for i in range(STEPS):
        z = foot-(i+1)*run
        start = len(m.verts)
        solid(m, ((x0+x1)/2, GROUND+(i+1)*rise/2, z+run/2), (x1-x0, (i+1)*rise, run),
              "plaster" if tread else "plank")
        if stock and i>=5:
            # Stock fills the lower part of the flight. Survey the full risers as before.
            for point in m.verts[start:]:
                point.y = max(point.y,GROUND+.953)
        m.block(((x0+x1)/2, GROUND+(i+1)*rise+.012, z+run/2+.01), (x1-x0+.02, .025, run+.03),
                "wood", top=tread)
        if tread:
            # A pale strip worn through at the leading edge.
            y = GROUND+(i+1)*rise+.028
            edge = z+run+.02
            panel(m,[Vector((x,y,s)) for x,s in ((x0+.085,edge-.054),(x0+.057,edge),
                  (x1-.06,edge),(x1-.079,edge-.037))],"cream")
    if stock:
        x = (x0+x1)/2
        if stock=="Inn":
            for v in (-.181,.512):
                m.lathe((x,GROUND,v),(x,GROUND+.889,v),
                        [(0,.282),(.495,.336),(1,.281)],"wood",6,top="straw")
                m.pipe((x,GROUND+.68,v),(x,GROUND+.751,v),.325,"steel",n=6)
        else:
            for i in range(3):
                v=top+.242+i*.485
                m.lathe((x-.096,GROUND,v),(x-.096,GROUND+.795-.084*(i%2),v),
                        [(0,.181),(.61,.231),(.891,.076),(1,.114)],"bag" if i==1 else "straw",6)
                m.block((x+.215,GROUND+.172,v),(.239,.344,.41),"plaster",top="cream")
    # Handrail on the open side, on posts at the foot and the top.
    m.bar((x1+.02, GROUND+.95, foot), (x1+.02, UPPER+.92, top), .05, .06, "wood")
    for z, y in ((foot, GROUND), (top+.05, UPPER-.02)):
        m.block((x1+.02, y+.5, z), (.08, 1.0, .08), "timber")


def landing_rail(m, through=False, bays=8):
    """The rail round the stairwell on the upper floor."""
    x0, x1, top, foot = STAIRS
    height = .95
    m.block((x1+.02, UPPER+height, (top+foot)/2), (.05, .05, foot-top), "wood")
    for i in range(bays+1):
        z = top+.1+i*(foot-top-.2)/bays
        m.block((x1+.02, UPPER+height/2, z), (.035, height, .035), "timber")
    if through:
        return  # A second flight starts here.
    m.block(((x0+x1)/2, UPPER+height, foot+.02), (x1-x0, .05, .05), "wood")
    for k in (.25, .5, .75):
        m.block((x0+(x1-x0)*k, UPPER+height/2, foot+.02), (.035, height, .035), "timber")


def rural(m,shell,door,salt):
    """The original farm plans predate Architecture.json and have their own window routes."""
    p = SimpleNamespace(name=m.name.removeprefix("Salt"),x=shell.width/2,z=shell.depth/2,
                        upper=bool(shell.storey),top=shell.storey[2] if shell.storey else shell.top,
                        floor=shell.floor,split=shell.top,door=door/2,sliding=not shell.storey,
                        family="rural",salt=salt,terrace=False)
    cutaway(m,p,shell,furnish_house if p.upper else furnish_barn,None)


def furnish_house(m,p,level,r,variant):
    mill = p.name=="Mill"
    if level:
        r.masonry((.85,-1.237,1.46+.042*variant,-.774),"counter" if p.salt else "heater")
    else:
        r.masonry((-1.34,-1.18,-.84,-.68-.047*variant),"counter" if mill or p.salt else "stove")
    cloth = "rug" if variant else "fabric"
    if level:
        r.bed((-1.385,-.907,-.801,1.034),"+z" if variant else "-z",cloth)
        r.finish((-1.64,-1.22,-.817,1.37),.018,"fabric" if variant else "rug")
        r.cabinet((-1.372,1.105,-.91,1.587),1.58,"timber","wood")
        if variant or mill:
            r.desk(1.342,.031,variant)
            r.chair(1.342,.782,"-z")
        else:
            r.sofa((.861,-.74,1.533,1.052),"+x",cloth)
        r.finish((.815,-.764,1.852,1.101),.019,cloth)
        return
    if mill:
        # Bedstone, runner, iron hoop and a grain hopper on a fork over the spindle.
        x,z = (1.767,.837) if variant else (-1.21,.397)
        r.claim((x-.38,z-.38,x+.38,z+.38),"millstones")
        for h,k,radius,tile in ((0,.23,.346,"brick"),(.23,.465,.374,"crete"),
                               (.465,.51,.378,"steel"),(.51,.69,.37,"plaster")):
            m.pipe((x,p.floor+h,z),(x,p.floor+k,z),radius,tile,n=12)
        m.pipe((x,p.floor+.69,z),(x,p.floor+.919,z),.064,"steel",n=6)
        for side in (-1,1):
            r.box(x+.313*side-.036,.69,z-.056,x+.313*side+.036,1.194,z+.056,"wood")
        m.lathe((x,p.floor+.862,z),(x,p.floor+1.26,z),
                [(0,.091),(.9,.34),(1,.34),(1,.302),(.7,.215)],"timber",6,top="straw")
        r.sacks((-1.59,.188,-.869,1.235) if variant else (1.373,.188,2.082,1.235),Random(582+variant))
        r.cabinet((1.365,-1.03,1.648,-.336),.836,"timber","wood")
        return
    r.finish((-1.634,-.128,-.832,1.404),.017,cloth)
    if variant:
        r.sofa((-1.32,-.051,-.856,1.153),"-x",cloth)
        r.table((1.367,.107,1.887,.886),"timber","wood")
        r.chair(1.589,1.14,"-z")
    else:
        r.table((-1.32,-.051,-.856,.774),"wood","plank")
        r.chair(-1.149,1.08,"-z")
        r.cabinet((1.346,.198,1.856,1.294),.91,"timber","cream")
    x = 1.631 if variant else -1.142
    for z in (.321,.645):
        m.pipe((x,p.floor+.76,z),(x,p.floor+.794,z),.121,"cream",cap="bag",n=8)


def furnish_barn(m,p,level,r,variant):
    side = 1 if variant else -1
    x = 1.454*side
    r.cart((x-.695,-1.428,x+.695,-.49))
    r.bales((-x-.662,-1.447,-x+.662,-.218),3)
    # A feed alley between the wheelbarrow and low boarded horse stalls.
    for u in (-2.03,-.68,.68,2.03):
        r.claim((u-.07,.23,u+.07,1.88),"stall")
        for v in (.29,1.82):
            r.box(u-.068,0,v-.06,u+.068,1.16,v+.06,"log")
        for h in (.17,.61):
            r.box(u-.044,h,.3,u+.044,h+.342,1.814,"wood")
    for u in (-1.36,0,1.36):
        r.trough((u-.585,1.43,u+.585,1.911))


def street_plan(p, shell):
    """Plan posts in Structure.Rooms, in authoring axes. Take each firing line from its opening."""
    if p.name in ("Barn","Farm","Mill"):
        for post in (barn_plan() if p.name=="Barn" else house_plan(p.x)):
            cover = tuple(x-.12*f+(.05 if c>x else -.05 if c<x else 0)
                          for x,f,c in zip(post.at,post.facing,post.cover))
            yield post._replace(cover=cover)
        if p.upper:
            yield terrace_post(p.z)
        return
    cross = p.z-.86
    for name, s, _, low, *_ in shell.windows:
        wall = shell.walls[name]
        level = shell.level(low)
        x, _, z = wall.at(s, 0, wall.t/2-.55)
        via = (UP if level else [])+[(0, -cross, level)]
        side = 1 if x>0 else -1
        lane = side*(p.x-.88)
        if name!="front":
            via += [(lane, -cross, level), (lane, cross if name=="back" else z, level)]
        if wall.along==0 and len(p.back_bays if name=="back" else p.front_bays)>1:
            via += [(side*min(abs(x),abs(lane)), cross if name=="back" else -cross, level)]
        dx,dz = (0,wall.out) if wall.along==0 else (wall.out,0)
        shift = -.05 if s>0 else .05
        yield Post((x,z), (dx,dz), level, via, (x-.12*dx+abs(dz)*shift,z-.12*dz+abs(dx)*shift))
    if p.sliding:
        for s in (-1,1):
            yield Post((s*.56,-p.z+.55),(0,-1),0,[],(s*.61,-p.z+.67))
    if p.terrace:
        yield terrace_post(p.z)


def terrace_post(z):
    # All roof posts take the same way through the furnished storeys.
    via = UP+[(.36,-1.15,1),(.36,2.42,1),(-.26,2.42,1),(-.26,-.8,2)]
    return Post((0,-z+.55),(0,-1),2,via,(-.05,-z+.67))


def panel(m, points, tile, uv=None):
    start = len(m.verts)
    m.verts.extend(points)
    m.face(tuple(range(start,len(m.verts))), tile, uv)


def lining(room, high, wall, holes, top, souk, shop):
    """Leave the paint and short jambs on the floor when the high wall drops away."""
    base, face, out = room.floor, -wall.t/2-.006, wall.t/2
    cut = base+.58
    left,right = wall.span
    winding = wall.out*(1-wall.along)

    def skin(m, corners, tile):
        panel(m, [wall.at(*v) for v in corners[::winding]], tile)

    def paint(m,a,b,y,h,n,tile):
        skin(m, [(a,y,n),(a,h,n),(b,h,n),(b,y,n)], tile)

    def ledge(m,a,b,y,n,d,tile):
        skin(m, [(a,y,n),(a,y,d),(b,y,d),(b,y,n)], tile)

    def end(m,s,y,h,n,d,tile):
        skin(m, [(s,y,n),(s,h,n),(s,h,d),(s,y,d)], tile)

    dado = "fabric" if souk else "cream"
    for a,b,y,h in wall.solids(holes,base,cut):
        paint(room.m,a,b,y,h,face,dado)
        paint(room.m,a,b,y,y+.112,face-.007,"log")
    for a,b,y,h in wall.solids(holes,cut,top):
        paint(high,a,b,y,h,face,"cream")
        if y==cut:
            paint(high,a,b,cut,base+.79,face-.002,dado)
            paint(high,a,b,base+.79,base+.86,face-.003,"mosaic" if souk else "fabric")
    # The two section ends and the top expose the core between two lips of plaster.
    for n,d,tile in ((face,face+.024,"cream"),(face+.024,out-.018,"brick"),(out-.018,out,"plaster")):
        ledge(high,left,right,top,n,d,tile)
        end(high,left,cut,top,d,n,tile)
        end(high,right,cut,top,n,d,tile)

    inside = copy(wall)
    inside.out *= -1
    inside.plane += wall.out*(face+wall.t/2-.003)
    fitted = shop in ("PostOffice","Inn","TownHall","Printworks","MachineShop","WorksOffice")
    if fitted:
        # Fixed shelving uses the actual free piers. Keep the returns and window jambs clear.
        for a,b,_,_ in wall.solids(holes,base+.94,base+1.87):
            a,b = max(a+.072,left+.43),min(b-.072,right-.43)
            if b-a<.39:
                continue
            width = b-a
            paint(high,a,b,base+.9,base+2.2,face-.013,"straw" if shop=="Inn" else "wood")
            if shop=="PostOffice":
                # Three rows of letter pockets. Vary the piles, leaving a few slots empty.
                columns = max(1,round(width/.393))
                for i in range(4):
                    y=base+.925+i*.414
                    ledge(high,a,b,y,face-.155,face-.013,"straw")
                    paint(high,a,b,y-.041,y,face-.155,"bag")
                for i in range(columns):
                    u,v = a+i*width/columns,a+(i+1)*width/columns
                    paint(high,u,u+.043,base+.925,base+2.167,face-.157,"straw")
                    for j in range(3):
                        if (j+i*3)%4==2:
                            continue
                        y=base+.925+j*.414
                        paint(high,u+.061,v-.022,y,y+.084+.046*((i+j)%3),face-.119,"cream")
            elif shop=="Inn":
                paint(high,a+.033,b-.033,base+.967,base+2.156,face-.019,"zinc")
                skin(high,[(a+.039,base+1.15,face-.022),(a+.039,base+1.38,face-.022),
                           (b-.038,base+2.132,face-.022),(b-.038,base+1.906,face-.022)],"cream")
                for j in range(2):
                    y=base+.985+j*.609
                    ledge(high,a,b,y,face-.164,face-.013,"straw")
                    paint(high,a,b,y-.066,y,face-.164,"wood")
                    count=max(1,round(width/.303))
                    for i in range(count):
                        u = a+(i+.5)*width/count
                        tile = ("fabric","rust","glass","cream","straw")[(i+2*j)%5]
                        h = y+.244+.046*((i+j)%3)
                        paint(high,u-.085,u+.085,y,h,face-.09,tile)
                        paint(high,u-.032,u+.032,h,h+.131,face-.09,tile)
            else:
                paint(high,a+.035,b-.035,base+.953,base+2.147,face-.017,"fabric")
                if shop=="MachineShop" or shop=="WorksOffice" and wall.along==2:
                    count=max(1,round(width/.292))
                    for i in range(count):
                        u=a+(i+.5)*width/count
                        paint(high,u-.028,u+.028,base+1.13+.125*(i%4),base+1.889,face-.027,"straw")
                        paint(high,u-.095,u+.095,base+1.889,base+2.002,face-.027,"cream")
                elif shop=="WorksOffice":
                    paint(high,a+.074,b-.074,base+1.032,base+2.06,face-.022,"cream")
                    for i in range(1,4):
                        u=a+width*i/4
                        paint(high,a+.091,b-.091,base+1.05+i*.24,base+1.074+i*.24,face-.026,"fabric")
                        paint(high,u,u+.024,base+1.13,base+1.872,face-.027,"wood")
                else:
                    count=max(1,round(width/.438))
                    for i in range(count):
                        u=a+(i+.5)*width/count
                        half=.394*width/count
                        paint(high,u-half,u+half,base+1.054+.15*(i%2),base+2.067,face-.027,
                              "bag" if i==1 and shop!="Printworks" else "cream")
                        paint(high,u-.035,u+.035,base+1.995,base+2.084,face-.03,"log")
    elif wall.along==2 and all(a>.42 or b<-.42 for a,b,_,_ in holes):
        # Small framed print or hanging textile on the blank pier between the windows.
        paint(high,-.42,.42,base+1.08,base+1.99,face-.02,"log")
        paint(high,-.385,.385,base+1.115,base+1.955,face-.024,"cream")
        paint(high,-.317,.317,base+1.18,base+1.89,face-.028,"rug" if souk else "fabric")
        if not souk:
            skin(high,[(-.317,base+1.18,face-.032),(-.317,base+1.4,face-.032),
                       (.317,base+1.63,face-.032),(.317,base+1.18,face-.032)],"bag")
    elif shop in ("Farm","Mill","Barn") and wall.along==0 and wall.out>0 and all(a>.51 or b<-.51 for a,b,_,_ in holes):
        # Peg rail between the rear windows. A folded apron hangs from the end peg.
        paint(high,-.51,.51,base+1.65,base+1.756,face-.019,"wood")
        for u in (-.37,-.12,.12,.37):
            paint(high,u-.028,u+.028,base+1.68,base+1.739,face-.025,"alloy")
        skin(high,[(-.18,base+.874,face-.03),(.08,base+1.70,face-.03),
                   (.148,base+1.70,face-.03),(.231,base+.893,face-.03)],"rug" if souk else "fabric")
    elif not wall.along and wall.out>0 and all(a>.94 or b<-.94 for a,b,_,_ in holes):
        # The long rear wall carries a carpet on a rail, or a board of notices, large enough to read from above.
        paint(high,-.92,.92,base+2.1,base+2.17,face-.03,"wood")
        paint(high,-.83,.83,base+.98,base+2.1,face-.021,"rug" if souk else "wood")
        if not souk:
            for u,y,w,h in ((-.72,1.52,.42,.46),(-.21,1.42,.36,.56),(.24,1.5,.46,.44),(-.62,1.08,.5,.34),(.05,1.06,.33,.3),(.46,1.08,.27,.36)):
                paint(high,u,u+w,base+y,base+y+h,face-.026,"cream" if u!=.24 else "bag")
    for a,b,sill,head in holes:
        door = sill==base
        foot = cut if door else sill
        end(high,a,foot,head,face,out,"plaster")
        end(high,b,foot,head,out,face,"plaster")
        ledge(high,a,b,head,out,face,"plaster")
        if not door:
            ledge(high,a,b,sill,face-.047,out,"wood")
            paint(high,a-.04,b+.04,sill-.05,sill,face-.047,"timber")
        else:
            wall.slab(room.m,a,b,base,base+.036,face-.044,out,"crete")
        # Stop just under the sill. The full casing sits proud of the stub on both sides.
        for edge in (a,b-.053):
            wall.slab(room.m,edge+.003,edge+.05,base+.036 if door else cut,cut+.27,-.056,.013,"wood")
            paint(high,edge,edge+.053,foot,head,-.065,"log")
            if door:
                end(high,edge+.053 if edge==a else edge,cut,head,-.065 if edge==a else .022,
                    .022 if edge==a else -.065,"log")
        paint(high,a+.053,b-.053,head-.061,head,-.065,"wood")
        if door:
            continue
        paint(high,a+.053,b-.053,sill,sill+.054,-.065,"wood")
        # Open casements below a fixed glazed fanlight.
        transom = sill+.66*(head-sill)
        mid = (a+b)/2
        paint(high,a+.053,b-.053,transom,head-.061,-.033,"glass")
        paint(high,a+.053,b-.053,transom-.022,transom+.022,-.067,"timber")
        paint(high,mid-.018,mid+.018,transom+.022,head-.061,-.068,"timber")
        if not fitted and a<0 and wall.out<0 and (len(holes)<=3 or a==holes[0][0]):
            inside.patch(high,b+.14,head-.09,.38,.29)
        for j in (a+.036,b-.098):
            skin(high,[(j,base+.625+.054*(j%1),face-.009),(j-.024,sill-.05,face-.009),
                       (j+.07,sill-.05,face-.009),(j+.022,base+.683,face-.009)],"lime" if souk else "bag")
        if fitted or len(holes)>3 and (a>0 or room.bounds[2]>6):
            continue
        # A gathered half curtain, pulled clear of the firing line.
        side = 1 if a<0 else -1
        edge = b if a<0 else a
        def fold(j):
            n = face-.025-.021*(j%2)
            return ((edge+side*(j*.056-.07),sill+.085+.018*(j%2),n),
                    (edge+side*(j*.076-.095),head+.07,n))
        for i in range(5):
            skin(high,[*fold(i),*reversed(fold(i+1))][::side],"rug" if souk else "bag")


def crop(u,v,w,h):
    """Corners of a clean piece of a swatch, for a face laid by Room.finish."""
    return [(u,v),(u,v+h),(u+w,v+h),(u+w,v)]


def checks(room,size,tile,uv):
    """Every other field of a floor in a second tone. A joint is thinner than a pixel from the usual
    height and breaks into dots there. The step between two tones holds from any distance."""
    x,z = room.bounds[2:]
    cols,rows = max(2,round(2*x/size)),max(2,round(2*z/size))
    dx,dz = 2*x/cols,2*z/rows
    for i in range(cols):
        for j in range(i%2,rows,2):
            room.finish((i*dx-x,j*dz-z,(i+1)*dx-x,(j+1)*dz-z),.011,tile,uv(i,j))


def floor_finish(room,level,finish):
    part,base = room.m,room.floor
    x,z = room.bounds[2:]
    if not level and finish=="screed":
        # Concrete poured in broad bays, every other one first.
        room.finish(room.bounds,.008,"plaster",crop(.03,.28,.94,.34))
        checks(room,2,"plaster",lambda i,j: crop(.04+.17*((i+2*j)%5),.14,.2,.1))
        return
    if not level and finish=="tile":
        # Pale tile laid as a checkerboard.
        room.finish(room.bounds,.008,"cream",crop(.09,.22,.82,.42))
        checks(room,.72,"plaster",lambda i,j: crop(.05+.13*((i+3*j)%7),.3+.09*(j%3),.1,.1))
        cols,rows = round(2*x/.36),round(2*z/.36)
        dx,dz = 2*x/cols,2*z/rows
        for i,j in ((1,3),(4,rows-1),(cols-1,rows-3),(cols-2,1)):
            u,v = i*dx-x,j*dz-z
            panel(part,[Vector((u+a,base+.015,v+b)) for a,b in
                        ((0,0),(0,.17),(.074,.08),(.133,.065),(.18,0))],"crete")
            panel(part,[Vector((u+a,base+.016,v+b)) for a,b in
                        ((.02,.036),(.032,.113),(.097,.048))],"plaster")
        return
    # Leave the opening in the slab exactly as wide as the flight.
    l,r,a,b = STAIRS
    fields = [(-x,-z,l,z),(r,-z,x,z),(l,-z,r,a),(l,b,r,z)] if level else [room.bounds]
    for field in fields:
        if finish=="screed":
            room.finish(field,.008,"cream",crop(.09,.22,.82,.42))
            continue
        # Limed boards with staggered ends, no two neighbours alike. Crop the pale worn grain above the exposed brick.
        x0,z0,x1,z1 = field
        count = round((x1-x0)/.22)
        width = (x1-x0)/count
        for i in range(count):
            u = x0+i*width
            end = (i*1.37)%2.6-1.3
            for n,(v,w) in enumerate([(z0,end),(end,z1)] if z1-z0>4 else [(z0,z1)]):
                worn = (3*i+5*n)%7
                room.finish((u,v,u+width,w),.012,"plaster",crop(.06+.053*((i+4*n)%9),(.16,.4,.28)[worn%3],.04,.08 if worn%3==0 else .3))
    if not level:
        return
    for edge in (l-.048,r+.048):
        part.block((edge,base-.05,(a+b)/2),(.103,.148,b-a),"cream")
    for edge in (a-.045,b+.045):
        part.block(((l+r)/2,base-.05,edge),(r-l+.19,.148,.09),"cream")


def omit_undersides(part):
    # The cutaway is only seen from above. Omit undersides, including the closed treads.
    faces,uvs,smooth = part.faces,part.uvs,set(part.smooth)
    part.faces,part.uvs,part.smooth = [],[],[]
    start = 0
    for i,face in enumerate(faces):
        if normal([part.verts[j] for j in face]).y>-.999:
            if i in smooth:
                part.smooth.append(len(part.faces))
            part.faces.append(face)
            part.uvs.extend(uvs[start:start+len(face)])
        start += len(face)


def wreck(room, level, rng):
    """A stool on its side and chips in the pockets the perimeter route passes by."""
    x,z = (room.bounds[2]-.199)*(1 if level else -1),0
    edge = room.bounds[2]-.04
    chips = ((edge-.23,-.82,edge,-.29),(-edge,.29,.23-edge,.81))
    if any(.2<=abs(t)<1.1 for _,t in room.spots):
        chips = ((edge-.23,-.589,edge,-.28),(-edge,.28,.23-edge,.581))
    if any(abs(t)<.2 for _,t in room.spots):
        z = .76
        chips = ((edge-.23,.44,edge,1.09),(-edge,-1.13,.23-edge,-.49))
    room.claim((x-.188,z-.206,x+.188,z+.206),"overturned stool")
    room.box(x-.18,.018,z-.2,x-.124,.418,z+.2,"wood")
    for h in (.05,.341):
        for u in (z-.17,z+.125):
            room.box(x-.124,h,u,x+.186,h+.045,u+.045,"timber")
    for rect in chips:
        room.claim(rect,"broken plaster and glass")
        a,b,c,d = rect
        for i in range(12):
            rad = rng.uniform(.03,.094)
            u,v = rng.uniform(a+rad,c-rad),rng.uniform(b+rad,d-rad)
            y = room.floor+.019+i*.0007
            if i%3:
                panel(room.m,[Vector((u+dx*rad,y+h,v+dz*rad))
                              for dx,h,dz in ((-.8,0,-.44),(-.28,.009,.83),(.87,0,.21))],
                      "glass" if i%2 else "zinc")
            else:
                room.m.pipe((u,room.floor+.013,v),(u,y+.034,v),rad,"crete",
                            tip=.79*rad,cap="cream",n=5,phase=i*1.3)


def underfoot(p,souk):
    """What a boot meets on each storey. A flight belongs to the storey it leads up to."""
    ground = "screed" if p.sliding or p.name in ("MachineShop","Printworks","Mill") else "tile"
    if p.name in ("Lodge","Schoolhouse","SignalBox"):
        ground = "screed" if souk else "boards"
    return [ground]+(["screed" if souk else "boards"] if p.upper else [])


def cutaway(m,p,shell,furnish,pier):
    """One permanent floor, four independent wall linings and two furniture layouts."""
    m.finishes = {"underfoot":underfoot(p,p.family=="bazaar"),"desertUnderfoot":underfoot(p,True)}
    plan = list(street_plan(p,shell))
    x,z = p.x-shell.t,p.z-shell.t
    souk = p.salt or p.family=="bazaar"
    for level,prefix in enumerate(("", "Upper_") if p.upper else ("",)):
        base = shell.floor_of(level)
        part = m.joint(prefix+"Floor",(0,0,0))
        blocked = [(STAIRWELL,"stairs")] if p.upper else []
        if level:
            landing_rail(part,through=p.terrace,bays=4)
        elif p.upper:
            stairs(part,"plaster" if souk else "wood",p.name if p.name in ("PostOffice","Inn") else None)
            blocked.append(((.08,-z,1.34,STAIRS[3]),"clear approach"))
        span = min(p.z-1.49,2.068)
        for side in ((-1,1) if level else (-1,) if p.upper else ()):
            center = side*.733
            # Open the right room onto the head of the stairs, including the shot survey.
            start = STAIRS[2]-.05 if side>0 or p.name in ("CustomsHouse","SaltExchange") else -span
            if not level and p.name not in ("MerchantHouse","Tenement"):
                # Keep the hall return out of the line from the left counter to the entrance.
                start = -.81
            # In the farmhouse plan men leave the landing through the right-hand rear room.
            end = .982 if side>0 and p.family=="rural" else span
            length,mid = end-start,(end+start)/2
            solid(part,(center,base+1.21,mid),(.078,2.42,length),"cream",cut=1.025)
            part.block((center,base+1.0375,mid),(.108,.025,length-.07),"wood")
            part.block((center,base+.066,mid),(.1,.132,length),"log")
            blocked.append(((center-.054,start,center+.054,end),"hall"))
            for jamb in (start,end):
                part.block((center,base+.525,jamb),(.112,1.05,.07),"timber")
        room = Room(part,plan,level,base,(-x,-z,x,z),(0,-p.z+.45),blocked)
        room.spots.extend((s*(p.door+.45),-p.z+.55) for s in (-1,1))
        if p.upper:
            room.blocked.append(((-x,2.42-.31,x,2.42+.31),"rear aisle"))
            if level:
                room.blocked.append(((.36-.31,-1.15,.36+.31,2.42),"stairwell aisle"))
        floor_finish(room,level,m.finishes["desertUnderfoot" if souk else "underfoot"][level])
        if p.name in ("CustomsHouse","SaltExchange"):
            # Floor columns survive every furnishing. Keep the full shot volume under the cut.
            h = (p.top if level else p.split)-base
            for u in (-p.x*.48,p.x*.48):
                for v in (2.13-p.z,0,p.z-2.13):
                    room.claim((u-.32,v-.32,u+.32,v+.32),"column")
                    solid(part,(u,base+h/2,v),(.44,h,.44),"brick",cut=1.05)
                    part.block((u,base+.15,v),(.64,.3,.64),"crete")
        if not level and p.name!="Tenement" and (p.family!="bazaar" or not p.upper):
            # A cupboard fitted within the solid stair and loose stock on the worn threshold.
            if p.upper and p.name not in ("Inn","PostOffice"):
                for i in range(2):
                    v=-.453+i*.579
                    part.block((.084,base+.55,v+.28),(.011,.961,.556),"timber",front="wood")
                    part.block((.096,base+.667,v+(.508 if not i else .063)),(.018,.086,.045),"alloy")
            room.finish((-.42,-z+.07,.426,.614-z),.021,"bag" if souk else "fabric")
            for i in range(4):
                u,v=.58+.269*i,1.562+.239*(i%2)
                tile,slope = "cream" if i!=2 else "bag",.23
                if not p.upper or p.family=="rural":
                    v = z-.874+.183*(i%3)
                    tile = "straw" if p.family=="rural" else "fabric" if i==2 else "cream"
                    slope = (-.54,.17,.38,-.12)[i]
                panel(part,[Vector((u+a,base+.024,v+b+slope*a)) for a,b in
                            ((0,0),(0,.16),(.229,.16),(.229,0))],tile)
        if pier:
            for s in (-1,1):
                for t in (-1,1):
                    u,v,w = pier(p,s,t)
                    room.finish((u-w/2,v-w/2,u+w/2,v+w/2),.584,"brick")
        for name,wall in shell.walls.items():
            high = m.joint(prefix+"Inside_"+name.title(),(0,0,0))
            holes = [h for h in shell.holes[name] if shell.level(h[2])==level]
            lining(room,high,wall,holes,p.split if p.upper and not level else p.top,souk,None if level else p.name)
        omit_undersides(part)
        room.m = m.joint(prefix+"Wreck",(0,0,0))
        wreck(room,level,Random(sum(map(ord,m.name))+level))
        omit_undersides(room.m)
        room.blocked.extend(room.placed)
        for variant in range(2):
            room.m = m.joint(prefix+"Rooms"+str(variant),(0,0,0))
            room.placed,room.cover,room.pieces = [],[],[]
            if not p.upper:
                # A waist-high masonry base faces the door without closing the cross aisle.
                depth = -min(1.22,p.z-1.38)+variant*.065
                if p.name in ("Lodge","SignalBox","Smithy","Creamery","Schoolhouse","SaltArcade"):
                    depth = p.z-1.814+variant*.065
                room.masonry((-.432,depth,.432,depth+.528),"stove" if p.name=="Lodge" else "counter")
            furnish(room.m,p,level,room,variant)
            assert len(room.cover)==(3 if p.name in ("CustomsHouse","SaltExchange","GoodsHall") else 1)
            room.check_access()
            m.shell.setdefault("cover"+str(variant),[]).extend(room.cover)
            m.shell.setdefault("screen"+str(variant),[]).extend(room.screens())
            omit_undersides(room.m)
