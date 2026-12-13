"""Things the company builds: the FOB, clinic, depot, relay mast, trench cut, stores and the
construction frame. Local forward is -Z; the door or front faces -Z."""
from math import sin, cos, radians, tan
from random import Random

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


def works():
    m = Model("Frame")
    for x in (-2.38,2.38):
        for z in (-2.23,0,2.23):
            m.block((x,.183,z),(.46,.481,.46),"crete")
            m.block((x,1.59,z),(.147,2.795,.152),"wood")
            m.bar((x,2.96,z),(0,3.641,z),.141,.142,"log")
            m.bar((x,2.56,z),(0,3.591,z),.08,.09,"wood")
        m.block((x,2.54,0),(.185,.134,4.75),"wood")
        m.bar((x,.41,-2.21),(x,2.47,-.277),.14,.106,"log")
        for y in (.387,.55):
            m.block((x*.62,y,-1.5),(1.04,.156,.82),"plank")
    m.block((0,.163,0),(4.72,.301,4.381),"plank")
    m.block((0,3.629,0),(.17,.16,4.75),"wood")
    return m


def models():
    for build in (base, clinic, depot, relay, trench, supply_yard, works):
        yield build()
