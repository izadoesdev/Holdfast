"""Workshops and mills. Each roof lifts with its vents, stacks and trusses."""
from math import atan2, cos, degrees, hypot, pi, sin

from district import box, collectors, dish, porch_light, rebar
from landmarks import jar, shade
from mesh import rotation


def doorpost(p):
    """Centre line and section shared by the jamb and its fittings."""
    return p.door+.235, -p.z-.029, (.193, 3.02, .195)


def loading(m,fine,p):
    """Keep the big masses at distance. Only the fittings use the near layer."""
    z=-p.z
    if p.name in ("SignalBox","WorksOffice"):
        # A cable trunk under the windows, porcelain bushings and a fuse board.
        for side in (-1,1):
            x=side*(p.x+.21)
            m.block((x,.74,0),(.28,.92,1.22),"trim",.04)
            fine.block((x+side*.151,.77,0),(.04,.691,1.08),"zinc")
            for i in range(-2,3):
                fine.pipe((x,1.19,i*.224),(x,1.34,i*.224),.062,"cream",n=7)
                fine.tube([(x,1.34,i*.224),(x,1.49,i*.224),(x-side*.19,1.62,i*.224)],.018,"steel")
            m.block((x,.29,0),(.24,.23,2*p.z),"steel")
        for i in range(3):
            fine.block((p.x-.56,.1+i*.154,z-.44),(.94,.138,.76),"wood")
            for j in range(4):
                fine.block((p.x-.56,.18+i*.154,z-.77+j*.217),(.99,.035,.15),"plank")
        return

    # Split dock with a clear approach to the working door. A short crane
    # on the end wall reaches the truck bed without a post in the lane.
    for s in (-1,1):
        x=s*(p.x-.94)
        m.block((x,.225,z-.61),(1.88,.57,1.24),"crete",.063)
        m.block((x,.546,z-.66),(1.97,.086,1.33),"steel")
        for j in (-1,1):
            fine.rounded((x+j*.67,.35,z-1.29),(.173,.38,.16),"trim" if p.salt else "web")
        if s<0:
            m.block((x,.75,z-.78),(1.54,.32,.78),"crate")
            for u in (-.62,-.09,.24,.63):
                fine.block((x+u,.75,z-.78),(.035,.336,.793),"steel")
        else:
            for i in range(2):
                a=x+i*.81-.4
                m.pipe((a-.38,.761,z-.74),(a+.38,.761,z-.74),.17,"rust" if i else "trim",cap="steel")
                for u in (-.32,0,.32):
                    fine.pipe((a+u,.761,z-.74),(a+u+.037,.761,z-.74),.179,"zinc")
                for v in (-.19,.19):
                    fine.block((a,.63,z-.74+v),(.69,.09,.078),"wood")
    if p.name=="MachineShop":
        # Feed lines bend over the headers without crossing the side windows.
        for side in (-1,1):
            x=side*(p.x+.27)
            for i,tile in enumerate(("rust","alloy")):
                v=side*(i-.5)*.29
                y=2.69+i*.24
                m.tube([(x,-.12,v),(x,y-.16,v),(x,y,v+.15),(x,y,p.z-.41),(x-side*.29,y,p.z-.32)],.092,tile,n=8)
                for h in (.36,1.27,2.24):
                    fine.pipe((x,h,v),(x,h+.07,v),.129,"steel",n=8)
        return
    x=p.x-.23
    for h in (2.43,3.54):
        m.block((x,h,z-.18),(.39,.21,.36),"steel")
    m.pipe((x,2.31,z-.35),(x,3.75,z-.35),.11,"rust")
    m.bar((x,2.4,z-.35),(x,3.42,z-2.1),.124,.126,"steel")
    m.block((x,3.49,z-1.42),(.18,.22,2.44),"rust")
    fine.block((x,3.34,z-1.42),(.253,.05,2.46),"steel")
    fine.block((x,3.29,z-2.35),(.34,.24,.32),"trim",.04)
    fine.pipe((x,3.29,z-2.35),(x,2.49,z-2.35),.025,"steel",n=6)
    fine.tube([(x,2.49,z-2.35),(x-.092,2.36,z-2.35),(x,2.264,z-2.35),
               (x+.11,2.34,z-2.35)],.036,"rust")


def trim(m, p, damaged):
    x, z, top = p.x, p.z, p.top
    forge = p.name == "Smithy"
    pier, foot = {"Smithy": ("log", "crete"), "LoomWorks": ("brick", "plaster"),
                  "Creamery": ("cream", "brick"), "GoodsHall": ("trim", "crete")}[p.name]
    if p.salt:
        pier,foot="plaster","brick"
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
        if p.name == "LoomWorks" and not p.salt:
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
            a=s*(1.24 if p.salt else 1.63)
            m.bar((a, 2.48, -z-.06), (a, 3.24, -z-.5), .08, .09, "rust")
        m.block((0, 3.27, -z-.24), (2.81 if p.salt else 4.44, .13, .68), "roof", rot=rotation(-7))
    if p.name == "Creamery" and not p.salt:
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
        # Cut fuel below the forge windows and a forged shoe sign.
        for j in range(3):
            for i in range(6-j):
                x = -2.46+(i-(5-j)/2)*.202
                m.pipe((x, .13+j*.177, z), (x+.019, .135+j*.177, z-.33-.057*((i+j)%3)),
                       .104, "log" if p.salt else "bark", cap="wood", n=7)
        m.block((post, 2.21, face-.076/2), (2*(post-p.door), .66, .076), "plank", .035)
        m.tube([(post+.171*sin(i*.41), 2.265-.206*cos(i*.41), face-.076)
                for i in range(-6, 7)], .039, "trim")
    elif p.name == "GoodsHall":
        # Chafing plates and rubber stops for the loading bay.
        for s in (-1, 1):
            for at in (.26, .53):
                m.block((s*2.61, at, z-.13), (1.5, .127, .21), "log")
            for x in (1.89, 3.31):
                m.rounded((s*x, .45, z-.23), (.178, .76, .18), "trim" if p.salt else "web")
                m.block((s*x, .69, z-.324), (.135, .073, .017), "cream")
        if p.salt:
            # Shade the weighing dock only. Keep the opposite hoist free to swing.
            shade(m,-2.67,3.58,z-.076,2.48,1.697,"red",.349,.062)
            for a in (-3.76,-1.53):
                m.bar((a,2.41,z-.113),(a,3.239,z-1.779),.085,.08,"log")
    elif p.name == "LoomWorks":
        if p.salt:
            shade(m,-2.52,3.819,z-.096,2.42,1.48,"straw",.253,.05)
            for x in (-3.63,-1.43):
                m.bar((x,2.454,z-.115),(x,3.563,z-1.574),.075,.084,"log")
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


def loom_lights(m,y,damaged):
    # Glazed light scoops on iron angles. One cracked pane has a tin patch.
    for i,z in enumerate((-4.57,-1.09,2.39)):
        count=3 if damaged and i==0 else 7
        for j in range(count):
            a=(j-3)*.904
            pane="zinc" if (i,j)==(1,5) else "glass"
            slope(m,a-.45,a+.45,(y+.031,z),(y+1.087,z+.501),pane,.045)
        end=(count-3.5)*.904
        slope(m,-3.164,end,(y+1.082,z+.501),(y+.037,z+1.744),"zinc",.066)
        for j in range(count+1):
            a=(j-3.5)*.904
            m.bar((a,y,z),(a,y+1.116,z+.5),.064,.083,"steel")
            m.bar((a,y+1.116,z+.5),(a,y,z+1.78),.064,.095,"trim")
        centre=(end-3.164)/2
        m.block((centre,y+1.126,z+.5),(end+3.397,.082,.192),"alloy")
        m.block((centre,y+.533,z+.21),(end+3.203,.044,.093),"steel")


def rooftop(m,p,y):
    if p.name=="Creamery":
        # A bank of porous cooling jars beside the milk tank and its breather.
        x,z=-1.735,1.017
        vat(m,x,z,y-.027,p.height-.422,band="alloy")
        m.pipe((x,p.height-.44,z),(x,p.height-.141,z),.103,"steel")
        m.pipe((x,p.height-.141,z),(x,p.height,z),.242,"zinc",tip=.061,n=10)
        m.tube([(x+.513,y+.528,z),(x+1.169,y+.528,z),(x+1.316,y+.434,z),
                (x+1.316,y-.021,z)],.08,"alloy",8)
        for i in range(2):
            v=.253+1.066*i
            m.block((1.342,y+.169,v),(2.802,.378,.768),"plank")
            for j in range(3):
                jar(m,.42+.928*j,y+.356,v+.061*sin(i+2*j),1.043-.034*(i+j),"rust" if i!=j else "bag")
        for a in (-1.852,-.58):
            m.block((a,y+.372,-1.473),(.913,.792,.874),"vent")
            for j in range(4):
                m.block((a,y+.31+j*.179,-1.473),(1,.051,.951),"steel")
            m.block((a,y+.893,-1.473),(1.084,.097,1.031),"cream",.033)
        return
    collectors(m,-1.651,y,-1.539)
    dish(m,2.238,y,.943)
    for z in (-2.84,2.84):
        rebar(m,3.461,y,z)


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
        if p.salt:
            # A lime vault with one bay re-covered in folded sheet after a collapse.
            for j in range(6):
                lo,hi=max(start,z*(j/3-1)),z*((j+1)/3-1)
                if hi<=lo: continue
                tile="zinc" if (j==3 and 1<i<8) else "cream" if j==4 else "plaster"
                m.bar((a,h,(lo+hi)/2),(b,k,(lo+hi)/2),.108,hi-lo,tile)
        else:
            m.bar((a, h, (z+start)/2), (b, k, (z+start)/2), .108, z-start, "zinc" if i%6 else "roof")
        m.bar((a, h, start), (b, k, start), .147, .115, "cream" if p.salt else "rust")
    for i in range(1, 7):
        at = z*(i/3-1)
        m.tube([(u, h+.057, at) for u, h in arch], .064, "cream" if p.salt else "alloy", 5)
    for s in (-1, 1):
        layers = []
        for a, h in arch[8:][::-1]:
            left = -max(.072, a)
            right = .19*a if damaged and s < 0 else -left
            layers.append((h, right-left, .136, 0, (left+right)/2, s*(p.z-.066)))
        m.hull(layers, p.wall)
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


def vat(m, x, z, lo, hi, band="red"):
    m.lathe((x, lo, z), (x, hi, z),
            [(0, .599), (.82, .599), (.904, .558), (.958, .409), (.981, .178), (1, .16)], "zinc", 14, top="alloy")
    for t in (.22, .76):
        y = lo+(hi-lo)*t
        m.pipe((x, y, z), (x, y+.074, z), .626, "steel", n=14)
    m.pipe((x, lo+(hi-lo)*.59, z), (x, lo+(hi-lo)*.645, z), .608, band, n=14)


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
    for i in (-1,0,1):
        m.block((x+i*.38,y+.91,z),(.032,.699,.063),"steel")


def furnish(m,p,level,r,variant):
    y = p.floor
    side = 1 if variant else -1
    if p.name=="LoomWorks":
        # Leave one aisle between the looms and a single bank of folded and bound bolts.
        x = side*1.576
        for v,cloth in ((-2.54,"rug"),(-.356,"fabric" if variant else "straw")):
            v += 1.663*variant
            r.claim((x-.808,v-.872,x+.808,v+.872),"loom")
            loom(m,x,v,y,cloth)
        for i,height in enumerate((2,3,1)):
            v = -.638+1.211*i-variant*1.283
            u = -x+side*(.143 if i==0 else -.094)
            r.claim((u-.636,v-.57,u+.636,v+.57),"woven bales")
            r.box(u-.633,0,v-.569,u+.633,.12,v+.569,"plank")
            for j in range(height):
                h = .12+j*.428
                r.box(u-.612,h,v-.559,u+.612,h+.428,v+.559,("straw","rug","fabric")[(i+j+variant)%3])
            for d in (-.342,.342) if height>1 else (0,):
                r.finish((u+d-.047,v-.558,u+d+.047,v+.558),h+.431,"bag")
    elif p.name=="GoodsHall":
        # The cable reels stand together. Two crated machines sit on separate skids.
        x = side*1.663
        for u,v,extra in ((x,-2.762+.691*variant,.754),(-x,.953+1.481*variant,0)):
            r.cover_block((u-.797,v-.918,u+.797,v+.918),.987,"crated machine")
            for d in (-.573,.573):
                r.box(u+d-.102,0,v-.917,u+d+.102,.138,v+.917,"timber")
            r.box(u-.797,.138,v-.918,u+.797,.987,v+.918,"crate")
            for d in (-.562,.562):
                r.box(u-.802,.144,v+d-.053,u+.802,.995,v+d+.053,"steel")
            r.finish((u-.286,v-.438,u+.241,v-.087),1.001,"cream")
            if extra:
                r.pieces.append(((u-.735,v-.017,u+.266,v+.87),len(m.verts)))
                r.box(u-.735,.987,v-.017,u+.266,.987+extra,v+.87,"plank")
                r.box(u-.262,1,v-.024,u-.181,1.75,v+.876,"steel")
        for u,v in ((x-.289*side,2.218),(x+.243*side,3.43)):
            v -= variant*1.061
            r.claim((u-.525,v-.519,u+.525,v+.519),"cable drum")
            m.pipe((u,y+.035,v),(u,y+1.116,v),.366,"rust",n=9)
            for h in (0,1.079):
                m.pipe((u,y+h,v),(u,y+h+.084,v),.508,"wood",cap="plank",n=9)
    elif p.name=="Smithy":
        # The hood sits on the two cheeks of the hearth. Bellows point into its mouth.
        x = 1.407*side
        r.claim((x-.579,-.36,x+.579,1.261),"forge")
        m.block((x,y+.37,.459),(1.143,.74,1.571),"brick",top="night")
        for d in (-.491,.491):
            r.box(x+d-.057,.74,.249,x+d+.057,1.521,1.151,"brick")
        m.hull([(y+1.517,1.141,1.22,.05,x,.601),(y+2.14,.477,.484,.046,x,.704)],"alloy")
        r.box(x-.167,2.14,.547,x+.167,2.456,.881,"trim")
        r.claim((x-.371,-1.498,x+.371,-.365),"bellows")
        r.box(x-.288,0,-1.39,x+.288,.547,-.482,"wood")
        m.lathe((x,y+.881,-1.482),(x,y+.881,-.37),
                [(i/8,.077+(.295 if i%2 else .244)*(1-i/9)) for i in range(9)],"rust",7,smooth=False)
        r.claim((-x-.54,-.85,-x+.54,.429),"anvil")
        r.box(-x-.394,0,-.69,-x+.394,.552,.348,"log")
        m.hull([(y+.549,.51,.84,0,-x,-.186),(y+.78,.283,.456,0,-x,-.186),
                (y+.886,.44,1.19,0,-x,-.19),(y+.99,.44,1.19,0,-x,-.19)],"steel",top="alloy")
        r.cabinet((-x-.552,.683,-x+.552,1.453),.747,"timber","plank")
    else:
        x = side*1.276
        r.claim((x-.632,.028,x+.632,1.302),"milk vat")
        vat(m,x,.665,y,y+1.943,band="alloy" if p.salt else "red")
        r.cabinet((x-.47,-1.31,x+.47,-.36),.721,"zinc","steel")
        m.pipe((x,y+.761,-.827),(x,y+.821,-.827),.321,"alloy",n=9)
        for i in range(3):
            v=.751*i-.823
            r.claim((-x-.351,v-.352,-x+.351,v+.352),"milk churn")
            m.lathe((-x,y,v),(-x,y+.918,v),[(0,.303),(.761,.312),(.91,.186),(1,.206)],
                    "zinc",8,top="steel")
