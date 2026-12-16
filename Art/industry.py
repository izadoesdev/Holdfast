"""Workshops and mills. Each roof lifts with its vents, stacks and trusses."""
from math import atan2, cos, degrees, hypot, pi, sin

from district import box, crates, porch_light
from mesh import rotation


def doorpost(p):
    """Centre line and section shared by the jamb and its fittings."""
    return p.door+.235, -p.z-.029, (.193, 3.02, .195)


def trim(m, p, damaged):
    x, z, top = p.x, p.z, p.top
    forge = p.name == "Smithy"
    pier, foot = {"Smithy": ("log", "crete"), "LoomWorks": ("brick", "plaster"),
                  "Creamery": ("cream", "brick"), "GoodsHall": ("trim", "crete")}[p.name]
    # Masonry piers or timber bents between the side lights. Leave the broken
    # corner open, including the cornice and projecting lintel above it.
    bays = 2*len(p.bays)
    seat, edge = top-.22, z+.133
    post, centre, size = doorpost(p)
    for s in (-1, 1):
        cut = damaged and s > 0
        for i in range(1 if cut else 0, bays+1):
            at = (z-.16)*(2*i/bays-1)
            m.block((s*x, seat/2, at), (.29, seat, .245), pier)
            for h in (.37, top-.32):
                m.block((s*x, h, at), (.37, .19, .325), foot)
        # The shell owns the wall top in cutaway. Return the fascia outside it.
        start = -.32 if cut else -edge
        box(m, (s*x, seat, start), (s*(x+.155), top, edge), pier)
        left, right = -x, .5 if damaged and s < 0 else x
        box(m, (left, seat, s*z), (right, top, s*edge), pier)
        if p.name == "LoomWorks":
            # Two oversailing courses and dog-tooth brickwork above the windows.
            m.block(((left+right)/2, top-.33, s*(z+.067)), (right-left, .093, .213), "plaster")
            for i in range(14):
                a = x*(2*i-13)/14
                if a < right:
                    m.block((a, top-.21, s*(z+.143)), (.23, .15, .13), "brick")
        if forge:
            for end in (-1, 1):
                if cut and end < 0:
                    continue
                m.bar((s*(x+.078), 2.39, end*1.16), (s*(x+.078), top-.13, end*.13), .14, .13, "wood")
        if not cut:
            m.block((s*post, size[1]/2, centre), size, pier)
    if damaged:
        return
    # The hall's cantilevered hoist projects from the arch above this beam.
    if p.name == "GoodsHall":
        for s in (-1, 1):
            m.bar((s*1.63, 2.48, -z-.06), (s*1.63, 3.24, -z-.5), .08, .09, "rust")
        m.block((0, 3.27, -z-.24), (4.44, .13, .68), "roof", rot=rotation(-7))
    if p.name == "Creamery":
        for s in (-1, 1):
            m.block((0, 3.23, s*(z+.025)), (2*x, .145, .09), "red")
            m.block((s*(x+.025), 3.23, 0), (.09, .145, 2*z), "red")
    m.block((0, 3.04, -z-.094), (3.57, .105, .13), "timber" if forge else "steel")


def detail(m, p):
    z = -p.z
    post, centre, size = doorpost(p)
    face = centre-size[2]/2
    porch_light(m, -post, 2.7, face)
    if p.name == "Smithy":
        # A woodpile under the low end of the pentice and a forged shoe sign.
        for j in range(3):
            for i in range(6-j):
                x = -2.46+(i-(5-j)/2)*.202
                m.pipe((x, .13+j*.177, z), (x+.019, .135+j*.177, z-.33-.057*((i+j)%3)),
                       .104, "bark", cap="wood", n=7)
        m.block((post, 2.21, face-.076/2), (2*(post-p.door), .66, .076), "plank", .035)
        m.tube([(post+.171*sin(i*.41), 2.265-.206*cos(i*.41), face-.076)
                for i in range(-6, 7)], .039, "trim")
    elif p.name == "GoodsHall":
        # Chafing plates and rubber stops for the loading bay.
        for s in (-1, 1):
            for at in (.26, .53):
                m.block((s*2.61, at, z-.13), (1.5, .127, .21), "log")
            for x in (1.89, 3.31):
                m.rounded((s*x, .45, z-.23), (.178, .76, .18), "web")
                m.block((s*x, .69, z-.324), (.135, .073, .017), "cream")
    elif p.name == "LoomWorks":
        for s in (-1, 1):
            m.block((s*2.53, 3.19, z-.023), (2.08, .96, .075), "glass")
            for j in range(-3, 4):
                m.block((s*2.53+j*.345, 3.19, z-.087), (.053, 1.012, .069), "alloy")
            for h in (2.71, 3.18, 3.67):
                m.block((s*2.53, h, z-.087), (2.17, .055, .089), "alloy")
    else:
        # Milk churns on a low collection shelf.
        m.block((2.24, .2, z-.21), (1.48, .37, .42), "crete")
        for i in range(3):
            x = 1.76+i*.47
            m.lathe((x, .385, z-.263), (x, .91, z-.263),
                    [(0, .184), (.72, .174), (.85, .123), (.94, .123), (1, .146)], "zinc", 9, top="steel")
            m.tube([(x+dx, .91+dy, z-.263) for dx, dy in
                    [(-.114, 0), (-.093, .082), (.093, .082), (.114, 0)]], .014, "alloy")


def roof(m, p, damaged):
    {"LoomWorks": northlights, "GoodsHall": barrel, "Smithy": pentice, "Creamery": dairy}[p.name](m, p, damaged)


def slope(m, a, b, start, end, tile, thickness=.12):
    """A sheet between (height, depth) endpoints, running across the building."""
    y0, z0 = start
    y1, z1 = end
    angle = degrees(atan2(y0-y1, z1-z0))
    m.block(((a+b)/2, (y0+y1)/2, (z0+z1)/2),
            (b-a, thickness, hypot(y1-y0, z1-z0)), tile, rot=rotation(angle))


def northlights(m, p, damaged):
    width = p.x+.16
    pitch = (p.z+.12)*2/3
    low, high = p.top+.044, p.top+1.442
    for bay in range(3):
        z = -p.z-.12+bay*pitch
        broken = damaged and bay == 0
        # A slender end wall closes the triangular gap below each sawtooth.
        for s in (-1, 1):
            if s > 0 and broken:
                continue
            m.hull([(p.top-.04, .18, pitch, 0, s*(p.x-.09), z+pitch/2),
                    (high, .18, .09, 0, s*(p.x-.09), z+.045)], "brick")
        stop = 4 if broken else 8
        for j in range(stop):
            a = width*(j/4-1)
            b = a+width/4
            m.block(((a+b)/2, (low+high)/2, z), (b-a-.038, high-low, .061), "glass")
            m.block((a+.024, (low+high)/2, z), (.076, high-low, .114), "trim")
            slope(m, a, b, (high, z), (low, z+pitch), "zinc" if (j+3*bay)%7 == 1 else "roof")
            slope(m, a, a+.042, (high+.075, z), (low+.075, z+pitch), "steel", .055)
        end = 0 if broken else width
        for y, h in ((low, .159), (low+.88, .051), (high+.05, .123)):
            m.block(((end-width)/2, y, z), (width+end, h, .185), "alloy")
        m.block((end-.032, (low+high)/2, z), (.089, high-low, .115), "trim")
        if broken:
            for x in (1, 2.06):
                slope(m, x, x+.12, (high-.12, z), (low-.11, z+pitch), "rust")
                m.bar((x, high-.12, z), (x, low, z), .114, .11, "trim")
            slope(m, 1.1, 2.1, (low-.58, z+2.8), (low, z+pitch), "roof")
    # A tapered brick stack with an oversailing lip and a black throat.
    x, z = p.flue["x"], p.flue["y"]
    top = 7.06 if damaged else p.height-.008
    m.block((x, p.top+.54, z), (1.19, 1.08, 1.24), "brick", .086)
    m.pipe((x, p.top+.91, z), (x, top-.19, z), .526, "brick", tip=.344, n=14)
    for t in (.14, .44, .75):
        y = p.top+.91+t*(top-.19-p.top-.91)
        m.pipe((x, y, z), (x, y+.061, z), .55-.182*t, "trim", n=14)
    m.pipe((x, top-.22, z), (x, top, z), .452, "brick" if damaged else "plaster", n=14)
    m.pipe((x, top, z), (x, top+.008, z), .3, "night", n=14)


def barrel(m, p, damaged):
    # Segmented corrugated sheets on curved hoops. Keep the ribs exposed
    # where the first sheets have peeled back at the right side of the bay.
    x, z, y = p.x+.15, p.z+.135, p.top
    arch = [(x*sin(i*pi/16), y+1.99*cos(i*pi/16)) for i in range(-8, 9)]
    for i, ((a, h), (b, k)) in enumerate(zip(arch, arch[1:])):
        start = -z if not damaged or i < 9 else -2.73+(i%3)*.66
        m.bar((a, h, (z+start)/2), (b, k, (z+start)/2), .108, z-start, "zinc" if i%6 else "roof")
        m.bar((a, h, start), (b, k, start), .147, .115, "rust")
    for i in range(1, 7):
        at = z*(i/3-1)
        m.tube([(u, h+.057, at) for u, h in arch], .064, "alloy", 5)
    for s in (-1, 1):
        layers = []
        for a, h in arch[8:][::-1]:
            left = -max(.072, a)
            right = .19*a if damaged and s < 0 else -left
            layers.append((h, right-left, .136, 0, (left+right)/2, s*(p.z-.066)))
        m.hull(layers, "cargo")
        if damaged and s < 0:
            m.tube([(u, h, -z) for u, h in arch[8:14]], .082, "rust")
            m.bar((1.6, y+1.81, -z), (2.26, y-.33, -z), .079, .094, "steel")
            continue
        m.block((0, y+.884, s*(p.z+.017)), (2.75, .923, .105), "vent")
        for j in range(5):
            m.block((0, y+.528+j*.18, s*(p.z+.118)), (2.81, .078, .17), "steel", rot=rotation(s*19))
    if not damaged:
        m.bar((0, y+.09, -p.z+.22), (0, y+.09, -p.z-.66), .14, .17, "rust")
        m.pipe((0, y+.02, -p.z-.59), (0, y-.36, -p.z-.59), .037, "trim", n=6)
        m.pipe((-.09, y-.376, -p.z-.59), (.09, y-.376, -p.z-.59), .108, "alloy", n=9)


def pentice(m, p, damaged):
    # The shallow lean-to continues the steeper roof over the forge.
    x = p.x+.18
    eave, knee = (p.top+.01, -p.z-.45), (p.top+.38, -1.77)
    crest, back = (p.top+1.63, .74), (p.top+.01, p.z+.27)
    for s in (-1, 1):
        at = s*(p.x-.093)
        front = 0 if damaged and s > 0 else -p.z
        m.hull([(p.top-.02, .182, p.z-front, 0, at, (p.z+front)/2),
                (knee[0], .182, 2.75-max(front, knee[1]), 0, at, (2.75+max(front, knee[1]))/2),
                (crest[0], .182, .09, 0, at, crest[1])], "timber")
        if s < 0 or not damaged:
            for u in (1.65, 3.51):
                m.bar((s*u, p.top-.64, -p.z-.05), (s*u, eave[0]-.08, eave[1]+.08), .107, .114, "log")
    stop = .73 if damaged else x
    slope(m, -x, stop, eave, knee, "plank")
    slope(m, -x, stop, knee, crest, "clay")
    slope(m, -x, x, crest, back, "clay")
    m.block((0, crest[0]+.078, crest[1]), (x*2+.1, .14, .254), "log", .034)
    for i in range(11):
        at = (x-.064)*(i/5-1)
        if at > stop:
            if i in (7, 9):
                slope(m, at-.051, at+.051, (knee[0]-.13, knee[1]), crest, "wood")
            continue
        slope(m, at-.033, at+.033, (eave[0]+.064, eave[1]), (knee[0]+.064, knee[1]), "log", .06)
    for h, z in (eave, knee):
        m.block(((stop-x)/2, h-.03, z), (x+stop, .19, .14), "web")
    # Flared flashing, stone flue, soot-black cap on four small corbels.
    a, b = p.flue["x"], p.flue["y"]
    m.hull([(p.top, 1.32, 1.37, .061, a, b), (4.88, .89, 1.03, .052, a, b),
            (5.27, .78, .84, .054, a, b), (5.91, .78, .84, .054, a, b)], "crete")
    for h in (5.04, 5.83):
        m.block((a, h, b), (.944, .15, 1.014), "brick", .04)
    for i in (-1, 1):
        for j in (-1, 1):
            m.block((a+i*.33, 5.99, b+j*.36), (.127, .226, .135), "web")
    m.block((a, p.height-.105/2, b), (1.04, .105, 1.117), "alloy", .053)


def dairy(m, p, damaged):
    # Two stainless vessels penetrate a shallow hipped roof. The broken front
    # quarter exposes the hip rafter and the underside of the feed header.
    x, z, top = p.x+.19, p.z+.19, p.top
    flat = top+.43
    for s in (-1, 1):
        first = -.23 if damaged and s > 0 else -z
        m.hull([(top, x, z-first, 0, s*x/2, (first+z)/2),
                (flat, x-.71, z-first-.94, 0, s*(x-.71)/2, (first+z)/2)], "zinc", top="roof")
        for j in range(5):
            a = s*(.15+j*.59)
            m.block((a, flat+.017, (first+z)/2), (.041, .041, z-first-.86), "steel")
        if not damaged or s < 0:
            m.bar((s*x, top, -z), (s*(x-.71), flat, .47-z), .112, .11, "alloy")
    if damaged:
        m.bar((.09, flat, .47-z), (x-.11, top-.29, -z+.45), .13, .11, "timber")
        m.bar((1.87, top-.32, -z+.32), (1.87, flat, .05), .11, .12, "trim")
    for s in (-1, 1):
        vat(m, 1.36*s, .78, top-.05, 5.58 if s > 0 else 6.03)
    m.tube([(-1.36, 6.01, .78), (-1.36, 6.19, .78), (-1.18, 6.19, .78),
            (.96, 5.99, .78), (1.36, 5.91, .78), (1.36, 5.56, .78)], .055, "alloy")
    for i in range(2):
        a = -1.97+i*1.21
        m.block((a, flat+.224, -1.31), (.89, .45, .876), "vent")
        for j in range(3):
            m.block((a, flat+.15+j*.129, -1.31), (.955, .045, .93), "steel")
        m.block((a, flat+.49, -1.31), (1, .094, .98), "cream", .029)


def vat(m, x, z, lo, hi):
    m.lathe((x, lo, z), (x, hi, z),
            [(0, .599), (.82, .599), (.904, .558), (.958, .409), (.981, .178), (1, .16)], "zinc", 14, top="alloy")
    for t in (.22, .76):
        y = lo+(hi-lo)*t
        m.pipe((x, y, z), (x, y+.074, z), .626, "steel", n=14)
    m.pipe((x, lo+(hi-lo)*.59, z), (x, lo+(hi-lo)*.645, z), .608, "red", n=14)


def loom(m, x, z, y, cloth):
    # Heddles between the cloth roll and warp beam.
    for s in (-1, 1):
        a = x+s*.737
        for b in (-.687, .687):
            m.block((a, y+.59, z+b), (.122, 1.18, .137), "log")
        m.block((a, y+.78, z), (.13, .178, 1.66), "wood")
        m.pipe((x-.707, y+.86, z+s*.69), (x+.707, y+.86, z+s*.69), .171, cloth, n=9)
        m.bar((a, y+.15, z-.65), (a, y+1.34, z), .093, .105, "trim")
    m.block((x, y+1.29, z), (1.57, .137, .142), "wood")
    slope(m, x-.677, x+.677, (y+.988, z-.69), (y+1.16, z), cloth, .039)
    slope(m, x-.677, x+.677, (y+1.16, z), (y+.988, z+.69), "canvas", .04)
    for i in range(-5, 6):
        m.block((x+i*.121, y+.91, z), (.026, .699, .063), "steel")


def furnish(m, p, level):
    y = p.floor
    if p.name == "LoomWorks":
        for s in (-1, 1):
            for i, cloth in enumerate(("cream", "rug", "fabric")):
                loom(m, s*1.65, (i-1)*2.96, y, cloth)
    elif p.name == "GoodsHall":
        for i in range(4):
            for s in (-1, 1):
                x, z = s*1.62, i*2.22-3.33
                if i == 1 and s > 0:
                    # A stack of cable drums keeps the loading bay legible.
                    for b in (-.49, .49):
                        m.pipe((x, y+.045, z+b), (x, y+.974, z+b), .34, "rust", n=9)
                        for h in (0, .96):
                            m.pipe((x, y+h, z+b), (x, y+h+.085, z+b), .46, "wood", n=10)
                        m.pipe((x, y+1.04, z+b), (x, y+1.057, z+b), .084, "night", n=8)
                    continue
                for j in (-1, 0, 1):
                    m.block((x+j*.65, y+.067, z), (.135, .134, 1.15), "log")
                m.block((x, y+.153, z), (1.61, .059, 1.16), "plank")
                crates(m, x, z, y+.18)
    elif p.name == "Smithy":
        # Cold hearth and hood under the chimney, pleated bellows beside it.
        x, z = p.flue["x"], p.flue["y"]
        m.block((x, y+.386, z), (1.46, .772, 1.42), "brick", .077, top="night")
        m.hull([(y+1.6, 1.45, 1.48, .12, x, z), (y+2.2, 1.08, 1.124, .07, x, z),
                (p.top, 1.08, 1.124, .07, x, z)], "alloy")
        m.block((x-.624, y+1.217, z), (.162, .94, 1.44), "brick")
        m.block((x, y+.249, -.941), (.807, .498, 1.114), "log")
        m.lathe((x, y+.82, -1.45), (x, y+.82, .13),
                [(i/12, .073+(.328 if i%2 else .251)*(1-i/12)) for i in range(13)], "rust", 8, smooth=False)
        m.block((1.61, y+.405, -.714), (1.18, .81, 1.27), "timber", .033, top="steel")
        m.block((1.435, y+.264, .779), (1.12, .526, 1.33), "wood", .074, top="alloy")
    else:
        for s in (-1, 1):
            x = s*1.36
            vat(m, x, .78, y, p.top)
            m.tube([(x, y+.5, .24), (x, y+.5, -.16), (x, y+.86, -.16), (x, y+.86, -.77)], .069, "steel")
            m.block((x, y+.389, -.944), (1.088, .778, .929), "zinc", .035, top="steel")
            m.pipe((x, y+.777, -.949), (x, y+.84, -.949), .384, "alloy", n=12)
