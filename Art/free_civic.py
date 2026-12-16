"""Free Towns civic display miniatures. Metres, entrance towards -Z."""
from math import atan2, degrees, hypot

from mesh import Model, rotation

SIDES = (-1, 1)


def hall(name, x, z, wall, floors=1, porch=1.35):
    """Half spans measured to the wall. A braced street canopy carries the town mark."""
    m = Model("Free"+name)
    h = 3*floors + .35
    windows = max(1, int(x/2.3))
    m.block((0, .16, 0), (2*x+.22, .32, 2*z+.22), "crete", .09)
    m.block((0, h/2+.15, 0), (2*x, h-.3, 2*z), wall)
    for s in SIDES:
        for t in SIDES:
            m.block((s*x, h/2, t*z), (.19, h, .19), "log")
        for level in range(floors):
            y = 1.82+3*level
            m.block((s*x, y+1.35, 0), (.22, .22, 2*z+.4), "wood")
            m.block((0, y+1.36, s*z), (2*x+.34, .2, .21), "log")
            bays = max(2, round(z*.85))
            for i in range(bays):
                u = z*((2*i+1)/bays-1)
                m.block((s*x, y, u), (.13, 1.39, 1.29), "trim")
                m.block((s*(x+.08), y, u), (.05, 1.2, 1.1), "glass")
                m.block((s*(x+.1), y-.7, u), (.26, .11, 1.51), "wood")
                m.block((s*(x+.12), y, u), (.05, 1.24, .07), "frost")
            for i in range(windows):
                u = s*(1.35+(x-1.35)*(i+.5)/windows)
                for t in SIDES:
                    m.block((u, y, t*z), (1.31, 1.48, .14), "log")
                    m.block((u, y, t*(z+.085)), (1.12, 1.26, .05), "glass")
                    m.block((u, y+.24, t*(z+.12)), (1.16, .08, .05), "cream")
                    m.block((u, y-.74, t*(z+.11)), (1.51, .13, .28), "crete")
        m.block((s*.39, 1.32, -z-.08), (.75, 2.06, .16), "plank")
        m.block((s*.39, 1.84, -z-.17), (.56, .69, .04), "glass")
        m.block((s*.105, 1.28, -z-.2), (.05, .32, .09), "zinc")
        u = s*(porch-.2)
        m.block((u, 1.35, -z-1.23), (.18, 2.7, .18), "log")
        m.bar((u, 1.93, -z-1.23), (u, 2.57, -z-.51), .13, .14, "wood")
    m.block((0, .08, -z-1), (2*porch+.24, .16, 2), "crete")
    m.block((0, .22, -z-.78), (2*porch, .14, 1.56), "rock1")
    m.block((0, 2.73, -z-.78), (2*porch+.22, .15, 1.66), "roof", rot=rotation(-8))
    m.block((0, 2.52, -z-1.54), (2*porch, .23, .14), "wood")
    m.block((0, 2.62, -z-1.65), (1.21, .79, .1), "yellow", .04)
    for i in (-1, 0, 1):
        m.block((0, 2.62+.19*i, -z-1.714), (.84, .1, .035), "lamp")
    return m, h


def gable(m, x, z, h, rise, skin, cx=0, offset=0):
    peak = h+rise
    m.hull([(h-.03, 2*x, 2*z-.04, 0, cx, 0), (peak, .06, 2*z-.04, 0, cx+offset, 0)], "plank")
    for s in SIDES:
        run = x-s*offset
        slope = degrees(atan2(rise, run))
        length = hypot(run, rise)
        turn = rotation(z=-s*slope)
        for t in SIDES:
            end = t*(z+.085)
            m.bar((cx+s*x, h-.08, end), (cx+offset, peak-.08, end), .19, .22, "log")
            m.bar((cx+offset, h, end), (cx+offset+s*run*.56, h+rise*.44, end), .125, .13, "wood")
        m.block((cx+(offset+s*x)/2, h+rise/2+.065, 0),
                (length+.12, .16, 2*z+.74), skin, rot=turn)
        # The twin school roofs share one valley gutter.
        if cx+s*x != 0 or s < 0:
            m.block((cx+s*x, h+.03, 0), (.21, .24, 2*z+.78), "rust")
    m.block((cx+offset, peak+.13, 0), (.29, .19, 2*z+.83), "zinc")


def hip(m, x, z, h, rise, ridge, skin):
    m.hull([(h-.11, 2*x+.74, 2*z+.74, 0, 0, 0),
            (h+.09, 2*x+.74, 2*z+.74, 0, 0, 0),
            (h+rise, ridge, .32, 0, 0, 0)], skin)
    for s in SIDES:
        for t in SIDES:
            m.bar((s*(x+.37), h+.09, t*(z+.37)), (s*ridge/2, h+rise, t*.16), .14, .14, "zinc")


def deck(m, x, z, h):
    m.block((0, h, 0), (2*x+.46, .24, 2*z+.46), "alloy", top="roof")
    for s in SIDES:
        m.block((s*x, h+.23, 0), (.18, .36, 2*z), "zinc")
        m.block((0, h+.23, s*z), (2*x-.18, .36, .18), "zinc")


def models():
    m, h = hall("Council", 4.6, 3.6, "cream", 2, 2.1)
    hip(m, 4.6, 3.6, h, 2, 4, "roof")
    # Village clock with a folded copper cap.
    m.block((0, h+2, 0), (1.85, 2.9, 1.85), "brick")
    for s in SIDES:
        m.pipe((0, h+2.63, s*.91), (0, h+2.63, s*1.02), .66, "trim", cap="lamp", n=16)
        for a,b in ((-.34,.27),(.19,.48)):
            m.bar((0,h+2.63,s*1.05), (a,h+2.63+b,s*1.05), .08,.07,"coal")
    hip(m, .91, .91, h+3.46, 1.42, .32, "rust")
    yield m

    m, h = hall("School", 6, 3.4, "brick", porch=1.7)
    for s in SIDES:
        gable(m, 3, 3.4, h, 1.65, "roof", 3*s)
    # A glazed stair lantern bridges the two classrooms.
    m.block((0, h+.48, 0), (2.3, 1.59, 5.6), "glass")
    for i in range(-2, 3):
        m.block((i*.52, h+.57, -2.84), (.09, 1.38, .12), "cream")
    m.block((0, h+1.33, 0), (2.65,.17,5.98), "yellow")
    yield m

    m, h = hall("ChurchHall", 3.3, 5.3, "frost")
    gable(m, 3.3, 5.3, h, 3.95, "roof")
    for s in SIDES:
        for t in SIDES:
            m.block((s*.65, 7.57, -4+t*.65), (.18, 2.65, .18), "log")
    m.lathe((0,7.46,-4), (0,8.72,-4), [(0,.51),(.12,.5),(.31,.34),(.83,.24),(1,.09)], "ochre")
    m.hull([(8.86,2,2,0,0,-4), (11.47,.12,.12,0,0,-4)], "rust")
    m.block((0,5.1,-5.38), (.19,1.98,.26), "cream")
    m.block((0,5.44,-5.43), (1.12,.18,.16), "cream")
    yield m

    m, h = hall("PublicKitchen", 4, 3.5, "brick", porch=3.94)
    gable(m, 4, 3.5, h, 1.58, "rust", offset=-1.45)
    for s in SIDES:
        m.block((s*2.67, 1.09, -3.93), (2.15,.13,.88), "plank")
        m.block((s*2.67, 1.72, -3.65), (1.91,1.1,.1), "night")
        m.pipe((-1.5, 4.3, s*1.54), (-1.5, 6.59, s*1.54), .31, "steel")
        m.pipe((-1.5, 6.54, s*1.54), (-1.5, 6.93, s*1.54), .52, "alloy", tip=.09)
    yield m

    m, h = hall("Shelter", 3.6, 5, "rock1")
    # Low segmented barrel vault with standing seams.
    m.hull([(h-.1,7.76,10.66,0,0,0), (h+.82,6.44,10.66,0,0,0),
            (h+1.42,4,10.66,0,0,0), (h+1.63,1.53,10.66,0,0,0)], "roof")
    for i in range(-2,3):
        m.tube([(x,h+y,i*2.41) for x,y in ((-3.88,0),(-3.22,.82),(-2,1.42),(-.76,1.63),
                                           (.76,1.63),(2,1.42),(3.22,.82),(3.88,0))], .088, "zinc")
    yield m

    m, h = hall("Reception", 3.2, 2.6, "plank", porch=3.1)
    deck(m, 3.2, 2.6, h)
    m.block((0,h+.84,-1.77), (1.52,1.53,.25), "yellow")
    m.block((0,h+.69,-1.93), (.22,.72,.1), "lamp")
    m.pipe((0,h+1.28,-1.87), (0,h+1.28,-1.99), .15,"lamp")
    for s in SIDES:
        m.block((s*2.27,1.09,-3.01), (1.45,.13,.86),"wood")
    yield m

    m, h = hall("Hospital", 6.8, 4, "cream", 2, 3.18)
    deck(m, 6.8, 4, h)
    m.block((0,h+.19,0), (5.3,.17,5.3), "trim", top="aid")
    for s in SIDES:
        m.block((s*4.64,h+.64,0), (2.62,1.08,6.14), "frost", front="aid")
        m.block((s*4.64,h+1.26,0), (2.93,.21,6.48), "zinc")
    yield m

    m, h = hall("VolunteerOffice", 3.75, 3, "frost")
    hip(m, 3.75, 3, h, 1.52, 3.55, "rust")
    m.block((-2.54,1.72,-3.23), (1.92,1.61,.24), "wood", front="trim")
    for i in range(3):
        for j in range(2):
            m.block((-3.05+i*.5,1.43+j*.6,-3.36), (.38,.5,.04), "lamp" if i!=j else "yellow",
                    rot=rotation(z=5-4*i-3*j))
    m.block((2.98,.15,-3.29),(.45,.29,.74),"crete")
    m.pipe((2.98,0,-3.52),(2.98,6.37,-3.52),.072,"steel")
    m.block((3.7,5.32,-3.52),(1.52,1.86,.08),"yellow")
    for i in (-1,0,1):
        m.block((3.7,5.36+.33*i,-3.52),(1.04,.15,.12),"lamp")
    yield m

    m, h = hall("EmergencyHQ", 5.4, 3.8, "brick", 2)
    deck(m, 5.4, 3.8, h)
    m.block((-3.38,h+1.06,0), (2.88,2.1,3.16), "crete")
    m.block((-3.38,h+2.64,0), (3.18,1.21,3.49), "glass")
    for s in SIDES:
        for t in SIDES:
            m.block((-3.38+s*1.59,h+2.64,t*1.75), (.16,1.25,.16), "red")
    m.block((-3.38,h+3.3,0), (3.67,.25,3.94), "red")
    m.pipe((-3.38,h+3.4,0),(-3.38,h+4.21,0),.39,"alloy",cap="red")
    for s in SIDES:
        m.block((s*3.38,1.54,-3.98), (3.15,2.84,.2), "red")
        m.block((s*3.38,2.17,-4.1), (2.85,.49,.07), "glass")
        m.block((s*3.38,.42,-4.1), (3.09,.19,.07), "cream")
    yield m

    m, h = hall("Parliament", 7.3, 4.6, "rock2", 2, 5.64)
    hip(m, 7.3, 4.6, h, 1.88, 8.4, "roof")
    m.lathe((0,h+.63,0), (0,h+4.83,0),
            [(0,3.32),(.33,3.32),(.36,3.55),(.44,3.55),(.67,2.98),(.86,2.04),(1,.54)],
            "rust", n=12, smooth=False)
    for s in SIDES:
        for u in (1.42,3.43,5.44):
            m.pipe((s*u,.28,-5.84),(s*u,5.78,-5.84),.24,"cream",n=8)
            m.block((s*u,5.69,-5.84),(.68,.32,.68),"crete")
    m.block((0,5.99,-5.35), (11.92,.42,2.18),"cream")
    m.hull([(6.19,12.28,2.31,0,0,-5.35),(7.9,.09,2.31,0,0,-5.35)], "plank")
    for s in SIDES:
        m.bar((s*6.17,6.22,-6.54),(0,7.94,-6.54),.2,.24,"cream")
    yield m

    m, h = hall("MountainRescue", 3.6, 4.3, "log", porch=2.66)
    gable(m, 3.6, 4.3, h, 4.46, "rust", offset=.81)
    m.block((.81,5.52,-4.45), (1.67,1.67,.16),"wood",front="aid")
    for s in SIDES:
        m.bar((-2.78+s*.52,.21,-4.8),(-2.78-s*.47,2.54,-4.64),.16,.11,"yellow")
        m.block((s*2.35,2.33,-5.51),(.41,.29,.3),"trim",front="lamp")
    yield m

    m, h = hall("Radio", 3.4, 3.3, "crete")
    deck(m, 3.4, 3.3, h)
    for s in SIDES:
        for t in SIDES:
            m.bar((s*1.52,h, t*1.52),(s*.22,h+6,t*.22),.17,.17,"red")
            for i in range(3):
                a = 1.52-1.3*i/3
                b = a-1.3/3
                y = h+i*2
                m.bar((s*a,y,t*a),(-s*b,y+2,t*b),.085,.085,"cream")
                m.bar((s*a,y,t*a),(s*b,y+2,-t*b),.085,.085,"cream")
    m.pipe((0,h+5.87,0),(0,h+6.23,0),.54,"steel")
    m.pipe((0,h+6,0),(0,h+9,0),.095,"red")
    for i in range(4):
        m.block((0,h+6.61+.63*i,0),(3.2-i*.59,.1,.12),"zinc")
    yield m

    m, h = hall("Newspaper", 5.7, 3.75, "brick")
    for i in (-1,0,1):
        u = 3.8*i
        m.hull([(h-.02,3.8,7.5,0,u,0),(h+1.66,.09,7.5,0,u+1.85,0)],"log")
        m.block((u,h+.86,0),(4.21,.17,8.03),"roof",rot=rotation(z=24))
        m.block((u+1.91,h+.77,0),(.13,1.35,7.36),"glass")
        for t in (-3.5,0,3.5):
            m.block((u+1.93,h+.77,t),(.17,1.51,.11),"steel")
    m.block((0,h+.72,-3.91),(2.82,1.39,.2),"trim",front="cream")
    m.block((0,h+1.18,-4.04),(2.39,.16,.08),"coal")
    m.block((-.77,h+.57,-4.04),(.81,.73,.08),"rust")
    for i in range(3):
        m.block((.52,h+.35+.23*i,-4.04),(1.32,.085,.08),"coal")
    yield m

    m, h = hall("TrainingGround", 3, 2.45, "plank")
    gable(m, 3, 2.45, h, 1.16, "roof")
    # Timber climbing frame and balance beams on the practice yard.
    m.block((0,.025,5.67),(8,.05,6.42),"sand")
    for s in SIDES:
        for z in (3.42,7.77):
            m.block((s*2.66,1.54,z),(.21,3.08,.21),"log")
        m.block((s*2.66,3.08,5.59),(.22,.24,4.79),"wood")
        for z in (4,7):
            m.block((s*.92,.32,z),(.4,.59,.41),"log")
        m.block((s*.92,.68,5.5),(.28,.24,4.39),"yellow")
    for i in range(8):
        m.pipe((-2.66,3.14,3.55+i*.58),(2.66,3.14,3.55+i*.58),.09,"steel",n=6)
    yield m

    m, h = hall("Shop", 3.75, 2.9, "cream", porch=3.73)
    gable(m, 3.75, 2.9, h, 1.28, "roof", offset=1.81)
    for i in range(-5,6):
        u = i*.69
        tile = "yellow" if i%2 else "lamp"
        m.block((u,2.84,-3.68),(.687,.07,1.69),tile,rot=rotation(-8))
        m.block((u,2.6,-4.5),(.684,.28,.07),tile)
    for s in SIDES:
        m.block((s*2.36,.64,-3.38),(1.94,.69,.74),"plank")
        for i in (-1,0,1):
            m.block((s*2.36+i*.61,1.05,-3.38),(.57,.28,.68),"wood",top=("red","olive","yellow")[i+1])
    yield m
