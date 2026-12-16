"""Free Towns river district. Fronts face -Z, with the three bars at the entrance."""
from math import cos, pi, sin

from industry import slope
from mesh import Model, rotation
from works import stores


def sign(m, x, y, z):
    m.block((x, y, z-.06), (1.18, .93, .15), "ochre", .04)
    for i in (-1, 0, 1):
        m.block((x, y+i*.21, z-.14), (.85, .105, .025), "cream")


def room(m, x, z, w, d, h, wall="brick"):
    """Masonry footing, ribbon windows, patched metal shutter and guide rails."""
    front = z-d/2
    m.block((x, h/2, z), (w, h, d), wall)
    m.block((x, .24, z), (w+.13, .48, d+.13), "crete", .06)
    door = x-w*.15
    width, height = min(w*.48, 3.8), min(h-.42, 3.65)
    m.block((door, height/2, front-.07), (width, height, .1), "steel")
    for i in range(1, 8):
        m.detail.block((door, height*i/8, front-.13), (width, .035, .03), "alloy")
    for s in (-1, 1):
        m.block((door+s*width/2, height/2, front-.12), (.14, height, .16), "rust")
        side = x+s*w/2
        m.block((side, h-.94, z), (.08, .91, d-.72), "glass")
        count = round(d/.95)
        for i in range(count+1):
            m.detail.block((side, h-.94, z+(d-.72)*(i/count-.5)), (.15, 1, .075), "zinc")
        for end in (-1, 1):
            m.block((side, h/2, z+end*(d/2-.11)), (.19, h, .22), "alloy")
    m.block((door, height+.08, front-.17), (width+.38, .19, .39), "trim")
    sign(m, x+w*.32, min(h-.72, 2.6), front)


def gable(m, x, z, w, d, h, rise, tile="roof"):
    m.hull([(h, w, d, 0, x, z), (h+rise, w, .06, 0, x, z)], "plank")
    for s in (-1, 1):
        edge = (h-.24*rise*2/d, z+s*(d/2+.24))
        peak = (h+rise, z)
        slope(m, x-w/2-.24, x+w/2+.24, edge, peak, tile, .18)
        bays = round(w/1.4)
        for i in range(bays+1):
            a = x+w*(i/bays-.5)
            slope(m.detail, a-.033, a+.033, edge, peak, "zinc", .25)
    m.block((x, h+rise+.08, z), (w+.58, .17, .28), "alloy")


def hut(m, x, z, w=4.2, d=3.2):
    room(m, x, z, w, d, 3, "sand")
    m.block((x, 3.08, z), (w+.52, .2, d+.55), "roof", .08, top="zinc")


def sawmill():
    m = Model("FreeSawmill")
    room(m, -2, 1, 7, 6, 4, "plank")
    gable(m, -2, 1, 7, 6, 4, 1.55, "rust")
    # Open log carriage and belt rollers under the lean-to.
    slope(m, 1.45, 5.9, (3.3, -2.4), (4, 4.2), "zinc")
    for z in (-2, 1, 4):
        h = 3.3+.7*(z+2.4)/6.6
        m.block((5.56, h/2, z), (.24, h, .24), "log")
        m.bar((5.56, h-1, z), (4.54, h-.05, z), .16, .16, "wood")
    for x in (2.47, 4.08):
        m.block((x, .41, .34), (.19, .82, 7.5), "alloy")
    for i in range(12):
        z = i*.63-3.15
        m.pipe((2.4, .83, z), (4.15, .83, z), .13, "steel", n=8)
    m.pipe((3.2, 1.29, 3.6), (3.33, 1.29, -3.8), .35, "bark", .32, "wood")
    for j in range(3):
        for i in range(4-j):
            z = -4.7+.64*i+.32*j
            m.pipe((-5.6, .32+.55*j, z), (.8-.16*((i+j)%3), .32+.55*j, z),
                   .32, "bark", .31, "wood", 9)
    return m


def factory():
    m = Model("FreeFactory")
    room(m, -1, 0, 12, 10.5, 5)
    for z in (-5.25, -1.75, 1.75):
        m.hull([(5, 12, 3.5, 0, -1, z+1.75), (6.62, 12, .1, 0, -1, z+.05)], "brick")
        m.block((-1, 5.8, z), (11.84, 1.53, .09), "glass")
        for x in range(-6, 5):
            m.detail.block((x, 5.8, z-.06), (.07, 1.6, .09), "silver")
        slope(m, -7.2, 5.2, (6.74, z-.11), (5.03, z+3.5), "roof", .2)
    for z, h in ((1, 10), (4, 13)):
        m.block((6.34, 1.4, z), (2.44, 2.8, 2.44), "crete", .2)
        m.pipe((6.34, 2.7, z), (6.34, h, z), 1.09, "brick", .62, "night", 16)
        for y in (h-2, h-1, h):
            m.pipe((6.34, y-.26, z), (6.34, y+.04, z), .8, "frost", cap="night", n=16)
    return m


def cooperative():
    m = Model("FreeCooperative")
    room(m, 0, -2, 9, 4, 3.7, "wood")
    gable(m, 0, -2, 9, 4, 3.7, 1)
    for x in (-3.6, 0, 3.6):
        m.lathe((x, 0, 2.1), (x, 8.3, 2.1),
                [(0, 1.74), (.06, 1.74), (.07, 1.62), (.88, 1.62), (1, .3)], "zinc", 16)
        for h in (.8, 3, 5.2, 7.28):
            m.pipe((x, h-.07, 2.1), (x, h+.07, 2.1), 1.67, "alloy", n=16)
        m.pipe((x, 8.2, 2.1), (x, 8.8, 2.1), .26, "rust")
    m.block((0, 8.87, 2.1), (8, .36, .66), "yellow")
    m.block((0, 5, .25), (1.3, 10, 1.2), "plank")
    m.block((0, 9.26, 1.28), (.6, .52, 2), "steel")
    return m


def scrapyard():
    m = Model("FreeScrapyard")
    hut(m, -3, 2.5)
    for x in (-5.3, 5.3):
        m.block((x, .82, -.05), (.18, 1.64, 8.4), "rust")
        for z in (-4, -1, 1, 4):
            m.block((x, .94, z), (.27, 1.88, .19), "alloy")
    m.block((0, .82, 4.15), (10.8, 1.64, .18), "steel")
    for i in range(8):
        x, z = 1.32+(i%2)*2.22, -2.62+(i//2)*1.7
        m.block((x, .34, z), (2.28, .68, 1.55), "rust", .18, rotation(0, i*7%19-9))
        m.block((x, 1.07, z), (2.53, .68, 1.35), ("rust", "steel", "olive")[i%3],
                .18, rotation(9, i*43, -12))
    # Magnet crane and its sagging power lead.
    m.pipe((-3, 0, -2), (-3, 1.2, -2), 1.28, "alloy")
    m.block((-3.4, 1.92, -2), (1.74, 1.55, 1.91), "yellow", .14, front="glass")
    for z in (-2.5, -1.5):
        m.bar((-2.57, 1.28, z), (.33, 5.9, z), .34, .26, "ochre")
        m.bar((-4, 2.63, z), (.33, 5.9, z), .06, .06, "coal")
    m.block((.33, 5.9, -2), (.5, .42, 1.32), "steel")
    m.tube([(.33, 5.9, -2), (.33, 3.6, -2), (.58, 3.08, -2)], .06, "coal")
    m.pipe((.58, 2.77, -2), (.58, 3.15, -2), .73, "rust", .5)
    return m


def construction_yard():
    m = Model("FreeConstructionYard")
    hut(m, -3, -1.6)
    for z in (-3, .5, 4):
        for x in (.1, 5.4):
            m.block((x, 2.52, z), (.32, 5.04, .32), "rust")
            m.bar((x, 4.98, z), (2.75, 6.4, z), .26, .24, "yellow")
        m.block((2.75, 4.91, z), (5.66, .24, .24), "alloy")
    for x, h in ((.1, 5), (2.75, 6.4), (5.4, 5)):
        m.block((x, h, .5), (.21, .19, 7.54), "steel")
    for i in range(3):
        for j in range(3-i):
            x, y = -4.7+j*1.24+i*.62, .62+1.07*i
            m.pipe((x, y, 4), (x, y, 1), .62, "crete", n=14)
            m.pipe((x, y, 1), (x, y, .98), .48, "coal", n=14)
    stores(m, 2, 1)
    return m


def rail_depot():
    m = Model("FreeRailDepot")
    room(m, -2, 1.8, 10, 4, 3.7, "brick")
    gable(m, -2, 1.8, 10, 4, 3.7, 1.38, "rust")
    m.block((0, .36, -1.56), (15, .72, 2.65), "crete", .09, top="plank")
    for x in (-6.7, -.48, 3.24, 7):
        m.block((x, 1.95, -1.6), (.17, 2.54, .17), "trim")
        for s in (-1, 1):
            m.bar((x, 2.3, -1.6), (x+s*.76, 3.15, -1.6), .12, .12, "wood")
    m.block((0, 3.24, -1.6), (15.6, .19, 3.14), "roof", top="zinc")
    for i in range(-10, 11):
        m.block((i*.74, .09, -4.33), (.23, .18, 2.62), "log")
    for z in (-5.05, -3.61):
        m.block((0, .23, z), (15.6, .15, .13), "rust", top="silver")
    for x in (4.5, 6):
        m.block((x, 1.24, -1.6), (1.32, 1.04, 1.36), "crate", .04)
    return m


def substation():
    m = Model("FreeSubstation")
    hut(m, -2.3, -2.1)
    for z in (-2, 2.5):
        for x in (-5, 5):
            m.block((x, 3.1, z), (.26, 6.2, .26), "steel")
            m.bar((x, 4.8, z), (x*.76, 6, z), .11, .11, "alloy")
        m.block((0, 6.1, z), (10.6, .29, .32), "rust")
        m.block((2, 1.36, z), (3, 2.72, 2.1), "olive", .16, top="steel")
        for i in range(10):
            m.block((.8+i*.27, 1.29, z-1.08), (.105, 2.07, .52), "alloy")
        for x in (1, 2, 3):
            m.lathe((x, 2.7, z), (x, 3.8, z),
                    [(i/10, .12 if i%2 == 0 else .24) for i in range(11)], "cream", 8)
            m.pipe((x, 3.8, z), (x, 6.4, z), .045, "coal", n=6)
            m.pipe((x, 6.2, z), (x, 6.64, z), .14, "glass", n=8)
    for x in (1, 2, 3):
        m.tube([(x, 6.61-.41*sin(i*pi/8), -2+i*4.5/8) for i in range(9)], .045, "coal")
    return m


def pumping_station():
    m = Model("FreePumpingStation")
    room(m, -2, 1.7, 6, 4, 3.4)
    gable(m, -2, 1.7, 6, 4, 3.4, 1)
    m.pipe((3.35, 0, 1.6), (3.35, 2.7, 1.6), 1.94, "crete", cap="glass", n=20)
    m.pipe((3.35, 2.7, 1.6), (3.35, 2.74, 1.6), 1.65, "visor", n=20)
    m.block((3.35, 2.84, 1.6), (4.1, .22, .49), "steel")
    for i in range(2):
        x, z, h = -1.8+i*1.88, -3.4+i*1.52, 1.62-i*.64
        m.tube([(x, h, 0), (x, h, z+.55), (x+.5, h, z), (2.9+i, h, z),
                (3.35+i, h, z+.5), (3.35+i, h, 1)], .31, "band", 12)
        for a in (.8, 1.7):
            m.pipe((a, h, z), (a+.16, h, z), .41, "rust", n=12)
        m.pipe((1.32, h, z), (1.32, h+.79, z), .095, "alloy")
        m.pipe((1.32, h+.78, z), (1.32, h+.86, z), .29, "red")
        m.block((1.28, (h-.2)/2, z), (.63, h-.2, .52), "crete")
    return m


def fuel_station():
    m = Model("FreeFuelStation")
    hut(m, 0, 2.55, 6)
    m.block((0, 4.16, -1.93), (10.6, .51, 5.4), "red", .22, top="frost")
    m.block((0, 3.92, -1.93), (10.65, .13, 5.45), "cream", .23)
    for x in (-3, 3):
        m.block((x, .12, -2), (1.36, .24, 4), "crete", .5)
        m.block((x, 2, -2), (.44, 4, .44), "alloy")
        for z in (-3.12, -1):
            m.rounded((x, .91, z), (.74, 1.4, .59), "red", .07)
            m.rounded((x, 1.55, z), (.85, .61, .65), "cream", .06)
            m.block((x, 1.6, z-.33), (.55, .27, .04), "night")
            m.tube([(x+.38, 1.65, z), (x+.62, 1.43, z), (x+.71, .56, z),
                    (x+.6, .41, z), (x+.42, .55, z), (x+.37, 1.21, z)], .046, "tire")
    return m


def warehouse():
    m = Model("FreeWarehouse")
    room(m, 0, 1, 14, 8, 5.3, "steel")
    gable(m, 0, 1, 14, 8, 5.3, 1.66)
    for x in (-6.7, -4.3, .14, 3, 6.7):
        m.block((x, 2.65, -3.06), (.22, 5.3, .24), "rust")
    for x in (-5.4, 1.55, 4.85):
        m.block((x, 4.32, -3.04), (2, .74, .12), "glass")
        stores(m, x, -4.36, .86)
    slope(m, -7.2, 7.2, (3.46, -5.8), (3.92, -3), "zinc")
    for x in (-6.7, .14, 6.7):
        m.bar((x, 2.2, -3), (x, 3.52, -5.15), .14, .14, "alloy")
    return m


def dock():
    m = Model("FreeDock")
    for x in (-5, -2, 2, 5):
        for z in (-4.5, 0, 4.5):
            m.pipe((x, 0, z), (x, 1.21, z), .29, "log", cap="wood")
        m.block((x, .62, 0), (.36, .37, 10), "log")
    for i in range(22):
        m.block((0, .9, (i-10.5)*.45), (10.6, .25, .438), "wood" if i%4 else "plank")
    # Pivoting timber derrick with a suspended crate.
    m.pipe((2, 1, 1), (2, 7, 1), .28, "log")
    m.bar((2, 1.6, 1), (2, 6, -4.3), .31, .33, "yellow")
    m.tube([(2, 1, 4.4), (2, 7, 1), (2, 6, -4.3), (2, 3, -4.3)], .058, "coal")
    for s in (-1, 1):
        m.bar((2, 3, -4.3), (2+s*.72, 2.46, -4.3), .08, .08, "rope")
        m.bar((2, 4.7, 1), (2+s*2.3, 1, 1), .19, .2, "log")
    m.block((2, 1.85, -4.3), (1.5, 1.27, 1.27), "crate", .05)
    m.block((-2.63, 2.5, 2.25), (4.3, 3, 3.5), "plank", front="vent")
    gable(m, -2.63, 2.25, 4.3, 3.5, 4, .92, "rust")
    sign(m, -3.84, 3.18, .5)
    return m


def airstrip():
    m = Model("FreeAirstrip")
    m.block((0, .06, -5), (21, .12, 9), "crete", .4)
    for x in (-7, 7):
        m.block((x, .127, -6.6), (.13, .02, 5.5), "yellow")
    # Barrel vault, sliding door leaves pulled back from the dark opening.
    m.block((-2, 1.85, 2), (16, 3.7, 12), "steel", front="night")
    for i in range(12):
        a, b = pi*i/12, pi*(i+1)/12
        x0, x1 = -2+8*cos(a), -2+8*cos(b)
        y0, y1 = 3.7+4*sin(a), 3.7+4*sin(b)
        m.bar((x0, y0, 2), (x1, y1, 2), .22, 12.5, "zinc" if i%5 else "roof")
        for z in (-4.12, 8.12):
            m.bar((x0, y0, z), (x1, y1, z), .34, .34, "alloy")
    # Close the vault with a half-ellipse swept down the length of the hangar.
    m.sweep([[(-2+8*cos(i*pi/12), 3.7+4*sin(i*pi/12), z) for i in range(13)]
             for z in (8, -4)], "steel", "glass")
    for x in (-8.3, 4.3):
        m.block((x, 1.9, -4.14), (3.4, 3.64, .21), "olive")
        for i in range(-2, 3):
            m.block((x+i*.65, 1.9, -4.27), (.08, 3.61, .09), "steel")
    m.block((-2, 3.72, -4.21), (16.4, .28, .34), "rust")
    hut(m, 8.2, 1.5, 4, 6)
    m.block((8.2, 4.06, 1.5), (3.75, 1.78, 3.9), "glass", .28)
    m.block((8.2, 5, 1.5), (4.26, .21, 4.45), "roof")
    return m


def weather_station():
    m = Model("FreeWeatherStation")
    hut(m, -1.7, 1)
    m.pipe((2, 0, 0), (2, 8.3, 0), .15, "zinc", .07)
    for i in range(3):
        a = i*2*pi/3
        x, z = cos(a), sin(a)
        m.pipe((2+2.5*x, 0, 2.5*z), (2+2.5*x, .25, 2.5*z), .13, "crete")
        m.bar((2, 5, 0), (2+2.5*x, .2, 2.5*z), .035, .035, "steel")
        m.pipe((2, 8.24, 0), (2+x, 8.24, z), .044, "alloy", n=6)
        m.pipe((2+x-.15*z, 8.24, z+.15*x), (2+x+.17*z, 8.24, z-.17*x),
               .08, "silver", .23, "night")
    m.pipe((2, 7.28, 0), (2, 7.28, 1.8), .056, "alloy")
    m.block((2, 7.3, 1.46), (.09, .73, .87), "red")
    for x in (-2.1, -.9):
        m.block((x, .71, -2.54), (.12, 1.42, .12), "wood")
    m.block((-1.5, 1.73, -2.54), (1.46, 1, .88), "steel")
    for i in range(7):
        m.block((-1.5, 1.31+i*.14, -2.54), (1.56, .085, .99), "cream")
    m.block((-1.5, 2.31, -2.54), (1.8, .17, 1.17), "cream")
    return m


def farmhouse():
    m = Model("FreeFarmhouse")
    m.block((0, 1.59, 0), (8, 3.18, 5.6), "frost")
    m.block((0, .25, 0), (8.16, .5, 5.76), "rock1")
    gable(m, 0, 0, 8, 5.6, 3.18, 2.74, "rust")
    m.block((2.83, 4.9, .8), (.81, 3.2, .78), "brick")
    m.block((2.83, 6.48, .8), (.97, .24, .94), "crete", top="night")
    for x in (-2.62, 0, 2.62):
        m.block((x, 1.69, 2.82), (1.28, 1.45, .1), "glass")
        if x:
            m.block((x, 1.69, -2.82), (1.28, 1.45, .1), "glass")
            for s in (-1, 1):
                m.block((x+s*.91, 1.69, -2.87), (.5, 1.54, .13), "olive")
            m.block((x, 1.69, -2.9), (.08, 1.46, .09), "cream")
    m.block((0, 1.22, -2.89), (1.18, 2.44, .19), "plank")
    m.block((0, .15, -3.67), (3.65, .3, 1.89), "crete")
    slope(m, -1.98, 1.98, (2.54, -4.7), (3, -2.78), "roof")
    for x in (-1.66, 1.66):
        m.block((x, 1.42, -4.48), (.15, 2.31, .15), "log")
    sign(m, 1.21, 1.92, -2.8)
    return m


def generator_shed():
    m = Model("FreeGeneratorShed")
    hut(m, -.96, 0, 4.9, 4)
    for x in (-2.6, -1.5):
        m.pipe((x, 3, 1), (x, 4.95, 1), .17, "coal")
        m.pipe((x, 3.37, 1), (x, 4.52, 1), .34, "rust")
        m.pipe((x, 4.9, 1), (x, 5.05, 1), .31, "alloy", .1)
    m.block((2.57, 1.08, 0), (1.95, 2.16, 3.56), "olive", .12, front="night")
    for i in range(9):
        m.block((2.57, .31+i*.19, -1.81), (1.7, .085, .22), "steel", rot=rotation(21))
    m.pipe((2.57, 2.13, 0), (2.57, 2.38, 0), .88, "alloy", cap="night", n=16)
    for i in range(4):
        m.block((2.57, 2.4, 0), (1.63, .07, .15), "zinc", rot=rotation(17, i*45))
    m.pipe((2.57, 2.37, 0), (2.57, 2.49, 0), .21, "alloy")
    m.tube([(1, 2.49, 1.3), (2.54, 2.49, 1.3), (2.54, 2, 1.3)], .14, "rust")
    return m


def models():
    for build in (sawmill, factory, cooperative, scrapyard, construction_yard, rail_depot,
                  substation, pumping_station, fuel_station, warehouse, dock, airstrip,
                  weather_station, farmhouse, generator_shed):
        yield build()
