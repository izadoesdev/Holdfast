"""Field structures, earthworks and the Amber Vale treeline."""
from math import sin, cos, radians, tan
from random import Random

from district import INTACT, Damage, Shell, box
from mesh import Model, rotation


def flag(m, x, y, z, width):
    h = width*.63
    m.pipe((x, -.05, z), (x, y+.13, z), .059, "alloy", .039)
    m.bulb((x, y+.129, z), (.094, .094, .094), "silver", 6, 3)
    for side in (-1, 1):
        start = len(m.verts)
        for i in range(9):
            t = i/8
            for j in range(2):
                m.verts.append((x+width*t, y-h*j-.12*t+.048*sin(t*6), z+.139*sin(t*8+j*.44)))
            if i:
                a = start + 2*i
                face = (a-2, a, a+1, a-1)
                uv = [((i-1)/8, 0), (t, 0), (t, 1), ((i-1)/8, 1)]
                m.face(face[::side], "flag", uv[::side])


def stores(m, x, z, scale=1):
    def box(a, b, c, w, h, d, color):
        m.block((x+a*scale, b*scale, z+c*scale), (w*scale, h*scale, d*scale), color, .034)
    box(0, .023, 0, 2.49, .202, 1.44, "plank")
    for i in (-1, 1):
        box(i*.588, .495, 0, 1.138, .77, 1.235, "crate")
    box(-.4, 1.159, 0, 1.354, .563, 1.11, "cargo")
    for side in (-1, 1):
        box(-.4+side*.41, 1.162, 0, .093, .592, 1.15, "rope")


def canopy(m, w, d, h, color, accent):
    m.hull([(-.25, w, d, .31, 0, 0), (h*.79, w, d, .38, 0, 0),
            (h, w*.705, d-.57, .361, 0, 0), (h+.349, w*.288, d-.78, .24, 0, 0)],
           color, top=color)
    for z in (-.401*d, -.17*d, .17*d, .401*d):
        for s in (-1, 1):
            m.bar((s*w*.505, 0, z), (s*w*.505, h*.797, z), .087, .13, "web")
            m.bar((s*w*.505, h*.797, z), (s*w*.354, h+.048, z), .112, .108, "web")
            m.bar((s*w*.354, h+.048, z), (s*w*.144, h+.389, z), .086, .09, "web")
        m.block((0, h+.382, z), (w*.292, .069, .12), "web")
    m.block((0, 1.05, -.5*d), (1.96, 2.35, .24), "trim", .039)
    m.block((0, .987, -.5*d-.135), (1.607, 2.19, .08), "night")
    m.block((0, 2.234, -.5*d-.12), (2, .277, .55), accent, .074)
    m.block((0, .079, -.5*d-.31), (2.289, .211, .871), "plank", .083)
    for s in (-1, 1):
        m.block((.368*w*s, 1.369, -.5*d), (.874, .632, .097), "visor")
        m.block((.368*w*s, 1.738, -.5*d), (1.118, .155, .418), "web", .057, rotation(-12))
        for z in (-.285*d, 0, .285*d):
            m.block((.5*w*s, 1.37, z), (.101, .63, .872), "visor")
            m.block((.51*w*s, 1.702, z), (.285, .116, 1.114), accent)
    if accent == "aid":
        m.block((0,h+.383,-.078),(w*.285,.086,d*.294),accent,.062,top=accent)
    for side in (-1,1):
        m.block((side*w*.153,h+.34,0),(.063,.075,d-.62),"web")
        m.bar((side*.192*w,h*.81,-.5*d),(side*.23*w,0,-.69*d),.042,.042,"rope")
        m.pipe((side*.23*w,.02,-.69*d),(side*.23*w,.29,-.69*d),.044,"log")


def mast(m, x, z, height):
    for i in range(4):
        a = (i % 2)*2-1
        b = 1 if i < 2 else -1
        m.pipe((x+a*.49, 0, z+b*.49), (x+.21*a, height, z+.21*b), .081, "alloy", .038, n=6)
    for j in range(6):
        y = height*j/6
        w = .49-.28*j/6
        w2 = w-.28/6
        for s in (-1, 1):
            m.bar((x+s*w, y, z-w), (x+s*w2, y+height/6, z+w2), .054, .052, "steel")
            m.bar((x-s*w, y, z+s*w), (x+s*w2, y+height/6, z+s*w2), .051, .054, "steel")
        m.block((x, y, z), (2*w+.047, .08, 2*w+.047), "alloy")
    m.pipe((x, height-.3, z), (x, height+.49, z), .235, "team", cap="lamp")
    m.pipe((x, height+.49, z), (x, height+1.63, z), .04, "steel")
    m.bulb((x, height+1.65, z), (.098, .1, .098), "red", 8, 4)


def base():
    m = Model("Command")
    m.block((0, -.127, 0), (10.9, .297, 8.818), "crete", .546)
    canopy(m, 6.497, 7.113, 3.489, "olive", "badge")
    mast(m, -4.397, 1.793, 7.416)
    flag(m, 4.105, 5.551, -2.671, 2.537)
    for z in (-.448, 1.78):
        m.block((4.225, .959, z), (1.565, 2.137, 2.079), "cargo", .11, top="solar")
        m.block((4.225, 1.54, z), (1.58, .138, 2.144), "team")
        m.block((4.231, 1.115, z-1.033), (.941, .465, .097), "vent")
    stores(m, -4.271, -2.469, .808)
    stores(m, 2.42, 3.939, .78)
    for z in (-3.795, .632):
        for s in (-1, 1):
            m.bar((3.019*s, 2.711, z), (5.507*s, -.133, z-.391), .035, .035, "rope")
    m.pipe((-2.48,.4,2.83),(-2.48,5.22,2.83),.129,"alloy",n=14)
    m.pipe((-2.48,5.191,2.83),(-2.48,5.264,2.83),.192,"trim",n=14)
    for s in (-1,1):
        m.block((s*1.104,1.962,-3.673),(.092,.121,.118),"lamp")
        for t in range(4):
            m.bulb((s*(1.41+t*.57),.222,-4.02),(.399,.234,.297),"bag",9,4)
    return m


def clinic():
    m = Model("Clinic")
    canopy(m, 4.64, 4.374, 2.973, "cream", "aid")
    flag(m, -2.336, 3.951, -2.02, 1.508)
    m.block((1.943, .353, -2.58), (1.21, .749, .889), "frost", .06, top="aid", front="aid")
    return m


def depot():
    m = Model("Depot")
    m.block((0, -.089, 0), (5.42, .259, 4.983), "plank", .131)
    m.block((-1.103, 1.195, .056), (2.455, 2.39, 4.368), "cargo", .078, front="plate")
    for s in (-1, 1):
        m.block((-1.103+s*.781, 1.186, -2.152), (.099, 2.281, .23), "alloy")
        m.block((-1.103, 1.086, s*2.162), (.811, .758, .154), "number")
    m.block((-1.101, 2.558, .093), (2.343, .25, 3.862), "trim", .063, rotation(0, 0, -7), top="solar")
    m.block((-1.105, 2.159, .033), (2.533, .153, 4.411), "team", .069)
    stores(m, 1.338, -1.326, .914)
    stores(m, 1.431, .123, .842)
    for x in (.732, 1.701):
        m.pipe((x, 0, 1.418), (x, 1.42, 1.418), .424, "alloy", cap="steel", n=12)
        m.pipe((x, .67, 1.418), (x, 1.034, 1.418), .437, "yellow", n=12)
    flag(m, 1.999, 4.23, 1.91, 1.862)
    return m


def relay():
    m = Model("Relay")
    m.pipe((0, -.215, 0), (0, .182, 0), 1.852, "crete", 1.71, "plate", 8, .39)
    m.pipe((0, .182, 0), (0, .45, 0), 1.562, "hazard", 1.351, "alloy", 8, .39)
    mast(m, 0, 0, 5.33)
    m.block((0, .996, -.669), (1.677, 1.213, .716), "trim", .123, front="vent")
    for side in (-1, 1):
        m.block((side*.743, 3.819, 0), (.579, 1.804, .729), "team", .083, front="badge")
        m.block((0, 3.081, side*.614), (.963, 1.097, .296), "team", .048, front="badge")
    m.pipe((0, 5.155, 0), (0, 5.521, 0), .727, "team", .56, "lamp", 8)
    return m


def trench():
    # Unit length, laid end to end. The deck and wall panels sit below grade.
    m = Model("Cut")
    for i in range(5):
        m.block((0, -1.012+(i % 2)*.011, i*.2-.4), (1.277, .132, .185), "wood" if i % 2 else "plank")
    for side in (-1, 1):
        for i in range(4):
            m.block((side*(.681+i*.082), -.892+i*.269, 0), (.115, .25, 1), "log" if i % 2 else "wood")
        m.block((side*.707, -.459, -.186), (.101, 1.233, .11), "alloy", 0, rotation(0, 0, -side*16))
        for z in (-.238, .24):
            m.bulb((side*1.395, .206, z), (.411, .171, .32), "bag" if z > 0 else "canvas",
                   7, 4, rotation(0, side*(11 if z < 0 else -11)))
    return m


def pine(k):
    rnd = Random(3412+k)
    m = Model("Fir"+str(k))
    h = (10.47, 14.61, 7.19)[k]
    m.pipe((0,-.38,0),(.107,h,-.13),.277,"bark",.037,n=10)
    for j in range(78):
        t = j/78
        a = 2.4*j+rnd.uniform(-.47,.47)
        r = (2.84-.21*k)*(1-t*.86)*rnd.uniform(.79,1.23)
        x, z = r*cos(a),r*sin(a)
        y = h*(.14+.86*t)
        center = (.1*t,y,-.13*t)
        tip = (x,y+rnd.uniform(-.95,.18)+1.17*t,z)
        color = "pine"+str(min(2,int(t*2+rnd.random())))
        if j%3 == 0:
            m.pipe(center,(x*.7,y*.4+tip[1]*.6,z*.7),.044,"bark",.012,n=4)
        m.frond(center,tip,(-.513*z,.47,.513*x),color)
        m.frond(center,tip,(-.389*z,-.723,.389*x),color)
    return m


def aspen(k):
    rnd = Random(8932+k)
    m = Model("Aspen"+str(k))
    h = 4.7+k*.49
    m.pipe((0,-.27,0),(.23,h+2.28,.1),.243,"bark",.081,n=10)
    for i in range(14):
        a = i*2.42
        r = 2.16*(1-i/18)
        x, y, z = r*cos(a), h+.318*i, r*sin(a)
        m.pipe((0,h*.4+i*.268,0),(x,y,z),.112,"bark",.034,n=6)
        for j in range(9):
            t = j*2.4
            dx,dz = cos(t),sin(t)
            base = (x*.741,y-.74,z*.741)
            top = (x+dx*1.58,y+rnd.uniform(-.94,1.923),z+dz*1.58)
            tint = ("gold" if k and i%2==1 else "leaf")+str(rnd.randrange(3))
            if j%3==0: m.pipe(base,top,.042,"bark",.01,n=4)
            m.frond(base,top,(dz*.95,rnd.uniform(-.43,.43),-dx*.95),tint)
            m.frond(base,top,(dx*.35,.86,dz*.35),tint)
    return m


def boulders():
    m, rnd = Model("Stone"), Random(11)
    for i in range(8):
        s = 1.52/(1+i*.41)
        x, z = (0, 0) if i == 0 else (rnd.uniform(-1.85, 1.85), rnd.uniform(-1.44, 1.44))
        m.bulb((x, .28*s, z), (1.05*s, s, 1.153*s), "rock"+str(i % 3), 7, 4,
               rotation(13, i*64, 12), lambda: rnd.uniform(.66, 1.22))
    return m


def tuft():
    m, rnd = Model("Tuft"), Random(67)
    for i in range(19):
        x, z = rnd.uniform(-.75, .75), rnd.uniform(-.45, .45)
        h = rnd.uniform(.189, .437)
        a = rnd.uniform(-.196, .196)
        blade = [(x-.013, -.024, z), (x+a, h, z+.079), (x+.019, -.024, z+.016)]
        j = len(m.verts)
        m.verts.extend(blade)
        color = rnd.choice(["straw", "grass", "pine3"])
        m.face((j, j+1, j+2), color)
        m.verts.extend(blade)
        m.face((j+5, j+4, j+3), color)
    return m


def house(mill):
    """A farmhouse or mill soldiers can enter. Ridge runs along X; the door is on the -Z front."""
    m = Model("Mill" if mill else "Farm")
    width = 6.2 if mill else 5.69
    x = width/2
    wall, cover, rib = ("plank", "roof", "trim") if mill else ("crete", "brick", "rust")
    door = 1.3 if mill else 1.1
    shell = Shell(width, 5.7, .46, 3.095, wall, ((-x, -.355, -2.85), (x, 3.095, 2.85)))
    sash = [("h", .5, "wood")]
    for s in (-1, 1):
        for z in (-1.604, 0, 1.604):
            shell.window("right" if s > 0 else "left", z, .98, 1.203, 2.523, "web", sash)
        shell.window("front", 1.947*s, .94, 1.26, 2.48, "wood", [("v", .5, "wood")])
        shell.window("back", 1.5*s, .98, 1.203, 2.523, "web", sash)
    shell.door("front", 0, door, 1.96)
    # The mill's log pile fills the back, so its third blast hole is in the -X wall instead.
    third = ("left", -.8, .85, .95, .6) if mill else ("back", 0, 1.75, 1.2, 1)
    damage = Damage(blasts=[("front", -1.75, .86, 1, .62), ("right", .8, .8, .95, .6), third],
                    broken={"front": [(1.55, 2, 2.75), (2, x, 1.8)],
                            "right": [(-2.63, -1.7, 1.8), (-1.7, -.95, 2.4), (-.95, -.35, 2.8)]},
                    blown={("front", 1.947), ("right", -1.604)}, debris=("crete", wall, "brick", "plank"))
    edge = .95  # the front slope is torn off beyond x = edge, over the broken corner

    def trim(part, damage):
        wrecked = damage is not INTACT
        box(part, (-x-.219, 2.904, -2.99), (1.5 if wrecked else x+.219, 3.056, -2.85), "log")
        box(part, (-x-.219, 2.904, 2.85), (x+.219, 3.056, 2.99), "log")
        if wrecked:
            part.bar((1.75, .1, -3.35), (3.4, .34, -4.15), .152, .14, "log")
        for s in (-1, 1):
            part.pipe((s*(x-.2), 3, 2.913), (s*(x-.2), 0, 2.913), .074, "steel")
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
            box(part, (-.75, .46, -.3), (.05, 1.12, .4), "crate")
            box(part, (.1, .46, -.25), (.8, 1, .35), "crate")
        else:
            box(part, (-.63, 2.42, -2.89), (.63, 2.5, -2.85), "plank")
            box(part, (-.55, 1.14, -.35), (.55, 1.2, .35), "wood")
            for sx in (-1, 1):
                for sz in (-1, 1):
                    box(part, (sx*.47-.03, .46, sz*.27-.03), (sx*.47+.03, 1.14, sz*.27+.03), "wood")
        part.block((0, 2.524, -3.1), (2.81, .097, .81), "alloy", rot=rotation(-12))
        box(part, (-door/2-.2, -.05, -3.33), (door/2+.2, .23, -2.93), "crete")

    def slopes(part, keep):
        """Both roof planes and their ribs; the front plane only up to x = keep."""
        part.block((0, 3.69, 1.54), (width+.62, .19, 3.473), cover, rot=rotation(24))
        part.block(((keep-x-.31)/2, 3.69, -1.54), (keep+x+.31, .19, 3.473), cover, rot=rotation(-24))
        for i in range(17):
            for s in (-1, 1) if (i-8)*width/16 < keep-.06 else (1,):
                part.block(((i-8)*width/16, 3.789, s*1.54), (.052, .04, 3.49), rib, .012, rotation(s*24))

    def roof(part):
        for j in range(10):
            part.block((0, 3.104+.119*j, 0), (width-.008, .128, 5.519-.523*j), wall)
        slopes(part, x+.31)
        part.block((1.838, 4.601, 1.021), (.622, 1.97, .625), "brick")
        part.block((1.838, 5.597, 1.021), (.732, .202, .754), "crete", top="night")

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
        part.block((3.55, .16, -3.75), (1.5, .05, 1.1), cover, rot=rotation(9, 30, -7))
        part.block((2.5, .3, -4.2), (1.2, .05, .9), cover, rot=rotation(-14, -20, 18))

    shores = [(side, z) for side in ("left", "right") for z in (-.802, .802)] + ([] if mill else [("back", 0)])
    return shell.assemble(m, trim, roof, ruin, damage, shores, seed=43 if mill else 41)


def supply_yard():
    m = Model("Stores")
    stores(m,0,0)
    for i in range(3):
        x = 1.59+i*.633
        m.pipe((x,-.04,.16),(x,.946,.16),.301,"armor",cap="alloy",n=18)
        for y in (.16,.428,.769):
            m.pipe((x,y,.16),(x,y+.038,.16),.316,"trim",n=18)
    for j in range(2):
        for i in range(6):
            m.bulb((-1.836,.145+j*.243,-1.268+i*.491+j*.161),
                   (.218,.147,.351),"bag",9,4,rotation(0,i*6))
    return m


def scenery():
    for build in (base, clinic, depot, relay, trench, boulders, tuft):
        yield build()
    for k in range(3):
        yield pine(k)
    for k in range(2):
        yield aspen(k)
    yield house(False)
    yield house(True)
    yield supply_yard()
    from district import buildings
    yield from buildings()
