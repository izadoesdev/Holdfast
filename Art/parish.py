"""A chapel, village school, bakehouse and hill lodge for the district street plans."""
from math import atan, cos, degrees, hypot, sin
from random import Random

from interior import Room
from mesh import rotation

SIDES = (-1, 1)


def trim(m, p, damaged):
    """The fallen corner is always on the right of the entrance."""
    x, z, top = p.x, p.z, p.top

    def entry_axis(side, size):
        # Allow half the depth of the widest section beside the swinging door.
        width, _, depth = size
        return side*(p.door+(width+depth)/2)

    for side in SIDES:
        if p.name == "Chapel":
            # Tapered masonry buttresses with a weathering slab at each setback.
            for t in (-z+.23, 0, z-.23):
                if damaged and side > 0 and t < 0:
                    continue
                for bottom, height, projection, width in ((.02, .82, .43, .57), (.84, 2.14, .32, .43), (2.98, .94, .21, .36)):
                    cx = side*(x+projection/2-.04)
                    m.block((cx, bottom+height/2, t), (projection+.08, height, width), "crete", .036)
                    m.block((cx, bottom+height, t), (projection+.14, .098, width+.07), "cream", .026)
            cap = (.47, .18, .36)
            axis = entry_axis(side, cap)
            m.block((axis, 1.47, -z-.096), (.33, 2.1, .25), "crete", .046)
            m.block((axis, 2.52, -z-.12), cap, "cream", .033)
            m.bar((side*.89, 2.61, -z-.126), (0, 3.42, -z-.126), .223, .27, "crete")
        elif p.name == "Schoolhouse":
            # Both piers stand beside the entrance step, on their own bases.
            base, capital = .64, 2.56
            m.block((side*.94, base/2, -z-.32), (.352, base, .34), "crete", .04)
            m.block((side*.94, (base+capital)/2, -z-.32), (.203, capital-base, .21), "cream", .03)
            m.block((side*.94, capital, -z-.32), (.352, .231, .34), "crete", .04)
            m.block((side*x, 1.076, 0), (.126, .141, 2*z), "cream")
            for t in (-z+.087, .0, z-.087):
                if damaged and side > 0 and t < 0:
                    continue
                m.block((side*(x-.03), top/2, t), (.28, top, .33), "brick", .018)
                m.block((side*(x-.03), 3.18, t), (.392, .236, .426), "crete")
        elif p.name == "Bakery":
            if not damaged or side < 0:
                centre, post = side*p.front, .132
                m.block((centre, .73, -z-.043), (p.display+2*post, .85, .106), "timber")
                m.block((centre, 1.223, -z-.17), (p.display+post, .09, .4), "wood", .026)
                for edge in SIDES:
                    u = centre+edge*(p.display+post)/2
                    m.block((u, 1.56, -z-.05), (post, 2.29, .178), "timber")
            m.block((side*x, .44, 0), (.13, .83, 2*z), "brick")
        else:
            # Saddle-notched log ends and the two beams framing the entry.
            post = (.218, 2.4, .26)
            axis = entry_axis(side, post)
            m.block((axis, 1.58, -z-.13), post, "timber", .031)
            # Seat the brace flush with the outside of its post.
            width = .12
            brace = axis+side*(post[0]-width)/2
            m.bar((brace, 2.16, -z-.17), (brace, 2.91, -z-.76), width, .13, "log")
            for t in SIDES:
                height = 1.32 if damaged and side > 0 and t < 0 else top
                m.block((side*(x-.076), height*.5, t*(z-.076)), (.352, height, .352), "log", .046)
                for i in range(5):
                    y = .71+i*.512
                    if y+.14 > height:
                        break
                    m.pipe((side*(x-.08), y, t*z), (side*(x-.08), y, t*(z+.255)), .135, "bark", cap="wood", n=7)

    if p.name == "Schoolhouse":
        m.block((0, 2.72, -z-.264), (2.53, .214, .644), "cream")
        m.hull([(2.82, 2.41, .55, 0, 0, -z-.24), (3.35, .06, .55, 0, 0, -z-.24)], "plaster")
        for side in SIDES:
            m.bar((side*1.315, 2.79, -z-.575), (0, 3.36, -z-.575), .105, .15, "cream")
    if p.name == "Lodge":
        m.block((0, 2.837, -z-.132), (3.17, .203, .27), "timber")
        m.block((0, 2.958, -z-.383), (3.33, .117, .954), "plank", rot=rotation(-12))


def bell(m, x, y, z, scale):
    """An open waist, flared lip and suspended clapper under the timber yoke."""
    m.block((x, y+.78*scale, z), (1.12*scale, .14*scale, .22*scale), "log")
    m.lathe((x, y, z), (x, y+.78*scale, z),
            [(0, .39*scale), (.105, .39*scale), (.17, .34*scale), (.43, .25*scale),
             (.78, .21*scale), (.86, .16*scale), (.9, .07*scale), (1, .067*scale)], "rust", 10)
    m.pipe((x, y-.11*scale, z), (x, y, z), .064*scale, "steel", n=7)


def nave(m, p, damaged, rise, projection):
    """Hollow steep roofs. The missing quarter exposes the purlins and rafters."""
    chapel = p.name == "Chapel"
    slope, peak = rise/p.x, p.top+rise
    rw, rd = p.x+projection, p.z+projection
    courses = 8
    run = rw/courses
    length = hypot(run, slope*run)
    for side in SIDES:
        # Two thin gable ends leave actual air under the roof.
        base, cap = p.top-.034, peak-.04
        w = p.x*2 if not damaged or side > 0 else p.x+.46
        m.hull([(base, w, .18, 0, w/2-p.x, side*(p.z-.09)), (cap, .05, .18, 0, 0, side*(p.z-.09))],
               "plaster" if chapel else "plank")
        turn = rotation(z=-side*degrees(atan(slope)))
        for course in range(courses):
            d = run*(course+.5)
            front = -rd if not damaged or side < 0 or course < 2 else -1.68+.286*course+.21*sin(course*17)
            y = peak-d*slope
            m.block((side*d, y, (rd+front)/2),
                    (length, .146, rd-front),
                    "roof" if chapel else "timber" if course%3 else "bark", rot=turn)
            if not chapel:
                lip = run*(course+1)
                m.block((side*lip, peak-lip*slope+.074, (rd+front)/2),
                        (.094, .064, rd-front), "wood", rot=turn)
        for end in SIDES:
            span = rw if not damaged or side < 0 or end > 0 else rw*.23
            m.bar((0, peak, end*rd), (side*span, peak-span*slope, end*rd),
                  .24, .16, "zinc" if chapel else "wood")
        begin = .37 if damaged and side > 0 else -rd
        m.block((side*rw, peak-rw*slope-.03, (rd+begin)/2), (.096, .21, rd-begin), "trim" if chapel else "wood")
        if chapel:
            for i in range(-4, 5):
                span = rw if not damaged or side < 0 or i >= 1 else rw*.23
                z = rd*i/4.5
                m.bar((0, peak+.093, z), (side*span, peak+.093-slope*span, z), .05, .059, "zinc")
    if damaged:
        for i in range(4):
            end, z = rw*(.52+.12*i), -rd+.33+i*.78
            m.bar((0, peak-.186, z), (end, peak-.186-slope*end, z), .162, .131, "log")
        m.block((rw*.4, peak-rw*.4*slope-.294, -1.52), (.156, .168, 4.28), "timber")
    m.pipe((0, peak+.051, -rd-.066), (0, peak+.051, rd+.066), .137, "zinc" if chapel else "log", n=8)
    return peak


def chapel_roof(m, p, damaged):
    peak = nave(m, p, damaged, 2.57, .26)
    z = -p.z+.465
    # Octagonal belfry projects from the front gable, transitioning from a
    # stone square to an open timber lantern and a flared slate spire.
    m.block((0, (p.top+peak)/2, z), (1.75, peak-p.top+.084, 1.78), "plaster", .145)
    m.block((0, peak+.045, z), (2.016, .246, 2.035), "crete", .194)
    for side in SIDES:
        for end in SIDES:
            m.block((side*.708, peak+.842, z+end*.718), (.217, 1.495, .217), "timber", .037)
            m.bar((side*.712, peak+1.072, z+end*.718), (side*.222, peak+1.464, z+end*.718), .085, .12, "wood")
    bell(m, 0, peak+.368, z, 1.26)
    m.block((0, peak+1.53, z), (1.853, .167, 1.877), "wood", .156)
    m.hull([(peak+1.613, 2.322, 2.322, .272, 0, z),
            (peak+1.98, 1.383, 1.383, .39, 0, z),
            (peak+2.154, 1.29, 1.29, .38, 0, z),
            (peak+3.968, .11, .11, .028, 0, z)], "roof")
    m.pipe((0, peak+3.95, z), (0, p.height, z), .043, "rust", n=6)
    m.block((0, p.height-.18, z), (.332, .06, .06), "rust")
    # Eight-spoked rose window above the portal.
    front = z-.904
    m.pipe((0, 5.39, front+.04), (0, 5.39, front-.035), .586, "cream", n=16)
    m.pipe((0, 5.39, front-.035), (0, 5.39, front-.054), .484, "glass", n=16)
    for i in range(4):
        m.block((0, 5.39, front-.074), (.98, .048, .042), "crete", rot=rotation(z=i*45))
    m.pipe((0, 5.39, front-.064), (0, 5.39, front-.108), .105, "cream", n=8)


def school_roof(m, p, damaged):
    # A shallow hipped roof with raised seams and a white school bell cupola.
    x, z, peak = p.x+.34, p.z+.34, 5.0
    base = p.top-.047
    if damaged:
        # Retain the back and left planes and part of the front. The east
        # hip remains standing above the hole in the broken classroom.
        m.hull([(base, 2*x, z, 0, 0, z/2), (peak, 2.8, .06, 0, 0, .03)], "roof")
        m.hull([(base, x+.22, z, 0, -x/2+.11, -z/2), (peak, 2.02, .06, 0, -.39, -.03)], "roof")
        for i in range(3):
            m.bar((.74+i*.28, peak-.09, 0), (.74+i*.28, base-.06, -z+.38*i), .125, .11, "log")
        m.bar((1.4, peak-.02, 0), (x-.37, base, -z+.55), .24, .2, "timber")
    else:
        m.hull([(base, 2*x, 2*z, 0, 0, 0), (peak, 2.8, .072, 0, 0, 0)], "roof")
    for side in SIDES:
        for end in SIDES:
            if not damaged or side < 0 or end > 0:
                m.bar((side*1.402, peak, 0), (side*x, base, end*z), .123, .111, "zinc")
        reach = .22 if damaged and side < 0 else x
        m.block(((reach-x)/2, base, side*z), (reach+x, .148, .12), "trim")
        for i in range(-4, 5):
            if not damaged or side > 0 or i < 0:
                m.bar((i*.299, peak+.031, 0), (i*.824, base+.031, side*z), .042, .046, "zinc")
    m.block((0, 5.014, 0), (2.966, .169, .22), "zinc")
    m.block((0, 5.077, 0), (1.21, .832, 1.12), "plaster")
    for x in SIDES:
        for z in SIDES:
            m.block((x*.48, 5.8, z*.441), (.108, 1.087, .108), "cream")
    bell(m, 0, 5.579, 0, .78)
    m.block((0, 6.307, 0), (1.22, .14, 1.16), "cream")
    m.hull([(6.36, 1.524, 1.48, .06, 0, 0), (6.78, .22, .22, .035, 0, 0)], "zinc")
    m.pipe((0, 6.77, 0), (0, p.height, 0), .057, "rust", n=7)


def bakery_flue(p):
    """The oven and stack sit between two pots. Smoke leaves the left one."""
    left = p.flue["x"]
    centre = left+.223
    return centre, p.flue["y"], (left, 2*centre-left)


def bakery_roof(m, p, damaged):
    """Uneven rows of pantiles and a paired clay pot over the bake oven."""
    hip, ridge, x = p.z+.296, 4.635, p.x+.27
    slope = (ridge-p.top)/p.z
    courses = 9
    run = hip/courses
    length = hypot(run, slope*run)
    for side in SIDES:
        end = .51 if side > 0 and damaged else p.z
        m.hull([(p.top-.03, .178, p.z+end, 0, side*(p.x-.09), (p.z-end)/2),
                (ridge-.034, .178, .04, 0, side*(p.x-.09), 0)], "plaster")
        turn = rotation(side*degrees(atan(slope)))
        for i in range(courses):
            reach = x if side > 0 or not damaged or i < 3 else 1.37-i*.144+.18*cos(i*3)
            z = run*(i+.5)
            y = ridge-slope*z
            m.block(((reach-x)/2, y, side*z), (reach+x, .12, length), "clay", rot=turn)
            m.block(((reach-x)/2, y-.009, side*run*(i+1)), (reach+x, .072, .062), "rust", rot=turn)
    for i in range(14):
        start = x*(i/7-1)
        m.pipe((start, ridge+.021, 0), (start+x/7+.007, ridge+.021, 0), .142, "clay", .119, n=7)
    if damaged:
        for i in range(4):
            m.bar((.497+i*.608, ridge-.105, 0), (.497+i*.608, p.top+.11, -2.17), .114, .115, "timber")
    x, z, pots = bakery_flue(p)
    m.block((x, 4.21, z), (.885, 1.43, .639), "brick", .042)
    m.block((x, 4.943, z), (1.066, .12, .78), "crete")
    for cx in pots:
        m.lathe((cx, 4.994, z), (cx, p.height, z), [(0, .158), (.78, .111), (.82, .15), (1, .15)], "clay", 8, "night")


def roof(m, p, damaged):
    if p.name == "Chapel":
        chapel_roof(m, p, damaged)
    elif p.name == "Schoolhouse":
        school_roof(m, p, damaged)
    elif p.name == "Bakery":
        bakery_roof(m, p, damaged)
    else:
        peak = nave(m, p, damaged, 2.964, .548)
        # Boarded alpine gable, a little loft window, projecting tie beams
        # and a stone flue capped with an iron rain hood.
        for end in SIDES:
            z = end*(p.z+.023)
            m.block((0, 4.134, z), (1.04, 1.296, .082), "night")
            m.block((0, 4.185, z+end*.043), (.785, 1.041, .06), "glass")
            m.block((0, 4.185, z+end*.084), (.073, 1.08, .07), "wood")
            m.block((0, 4.247, z+end*.084), (.79, .068, .07), "wood")
            m.block((0, 3.501, z+end*.105), (1.22, .105, .311), "plank")
            for side in SIDES:
                if damaged and end < 0 and side > 0:
                    continue
                m.bar((side*2.415, 3.182, z), (side*.44, 5.32, z), .14, .176, "timber")
                for x in (.73, 1.764, 2.782):
                    y = peak-(peak-p.top)*x/p.x-.117
                    m.block((side*x, y, z+end*.27), (.16, .228, .693), "bark", .024, front="wood")
        x, z = p.flue["x"], p.flue["y"]
        m.block((x, 5.44, z), (.672, 1.223, .684), "crete", .045)
        for i in range(3):
            m.block((x, 5.29+.311*i, z), (.718, .081, .727), "brick")
        m.block((x, 6.174, z), (.447, .317, .462), "night")
        m.block((x, p.height-.035, z), (.956, .07, .942), "zinc", .055)


def detail(m, p):
    if p.name == "Chapel":
        # Pointed stone tracery above the rectangular glass. Project the
        # same silhouette on each wall without covering the opening.
        for side in SIDES:
            for end in SIDES:
                for front in (True, False):
                    def point(u, y, out):
                        if front:
                            return (side*p.front+u, y, end*(p.z+out))
                        return (side*(p.x+out), y, end*p.z*p.bays[0]+u)
                    for t in SIDES:
                        m.bar(point(t*.606, 1.297, .052), point(t*.606, 3.295, .052), .145, .15, "crete")
                        m.bar(point(t*.611, 3.31, .073), point(t*.371, 3.758, .073), .16, .157, "cream")
                        m.bar(point(t*.371, 3.758, .073), point(0, 4.064, .073), .16, .157, "cream")
                    m.pipe(point(0, 3.616, 0), point(0, 3.616, .062), .225, "crete", n=9)
                    m.pipe(point(0, 3.616, .061), point(0, 3.616, .072), .157, "glass", n=9)
    elif p.name == "Schoolhouse":
        z = -p.z-.545
        m.pipe((0, 3.049, z+.037), (0, 3.049, z-.035), .208, "steel", n=12)
        m.pipe((0, 3.049, z-.035), (0, 3.049, z-.071), .176, "cream", n=12)
        for x, y in ((.073, .057), (-.085, .089)):
            m.bar((0, 3.049, z-.087), (x, 3.049+y, z-.087), .022, .029, "night")
        for side in SIDES:
            for i in range(6):
                m.block((side*(p.x-.117), .68+.439*i, -p.z-.069), (.373, .212, .164), "plaster")
            m.block((side*1.312, 1.85, -p.z-.053), (.37, .58, .094), "wood")
            for j in range(3):
                m.block((side*1.312, 1.742+.097*j, -p.z-.106), (.256, .022, .014), "cream")
    elif p.name == "Bakery":
        # Long loaves, wicker trays and a scalloped canvas awning.
        for side in SIDES:
            x = side*p.front
            for i in range(9):
                tile = "cream" if i%2 else "fabric"
                cx = x+(i-4)*.222
                m.block((cx, 2.827, -p.z-.395), (.223, .064, .866), tile, rot=rotation(-18))
                m.block((cx, 2.591, -p.z-.803), (.224, .216, .049), tile, .023)
            for dx in (-.93, .93):
                m.bar((x+dx, 2.29, -p.z), (x+dx, 2.719, -p.z-.81), .043, .049, "steel")
            z = -p.z-.271
            for dx in (-.538, .538):
                m.lathe((x+dx, .014, z), (x+dx, .514, z),
                        [(0, .17), (.71, .235), (.91, .22), (.94, .24), (1, .228)], "crate", 8, "wood")
                for i in range(3):
                    m.bulb((x+dx+(i-1)*.106, .624, z), (.066, .229, .082), "straw", 6, 4,
                           rotation(z=(1-i)*11))
    else:
        for side in SIDES:
            # Cut timber framing, pegged plank shutters and stacked firewood.
            for end in SIDES:
                z = end*(p.z+.094)
                for t in SIDES:
                    x = side*p.front+.749*t
                    m.block((x, 1.905, z), (.294, 1.216, .089), "plank")
                    for y in (1.477, 2.349):
                        m.block((x, y, z+end*.062), (.331, .069, .035), "steel")
            for row in range(3):
                for j in range(4-row):
                    z = -.58+row*.19+j*.389
                    y = .168+row*.298
                    m.pipe((side*(p.x+.02), y, z), (side*(p.x+.433), y, z),
                           .166, "bark", cap="wood", n=7)


def furnish(m, p, level):
    x, z = p.x-1.43, p.z-1.45
    room = Room(m, (), level, p.floor, (-x, -z, x, z), (0, -p.z), [((-.65, -z, .65, z), "aisle")])
    if p.name == "Chapel":
        for side in SIDES:
            for i in range(4):
                cx, cz = side*1.47, -.99+.81*i
                room.claim((cx-.753, cz-.262, cx+.753, cz+.253), "pew")
                m.block((cx, .906, cz), (1.49, .081, .414), "plank")
                m.block((cx, 1.093, cz-.212), (1.49, .49, .075), "wood", rot=rotation(-7))
                for dx in (-.684, .684):
                    m.block((cx+dx, .731, cz), (.068, .542, .462), "timber")
    elif p.name == "Schoolhouse":
        for side in SIDES:
            for i in range(3):
                cx, cz = side*1.392, -1.011+i*.93
                room.table((cx-.58, cz, cx+.58, cz+.434), "wood", "plank", .685)
                room.chair(cx, cz-.263, "+z")
                m.block((cx+.154, p.floor+.71, cz+.229), (.268, .049, .183), "cream", top="rug", rot=rotation(y=13*i))
            room.cabinet((min(side*.778, side*2.061), 1.43, max(side*.778, side*2.061), 1.745), .779, top="plank")
    elif p.name == "Bakery":
        room.cabinet((.734, -1.244, 1.319, .314), .811, "timber", "cream")
        room.shelves((.752, .449, 1.193, 1.248), 1.569, Random(93))
        room.sacks((-1.334, -1.256, -.753, -.354), Random(18))
        cx, cz, _ = bakery_flue(p)
        oven, width, depth = cz-.161, .718, 1.122
        mouth = oven-depth/2-.015
        room.claim((cx-width/2, mouth-.038, cx+width/2, oven+depth/2), "bread oven")
        m.block((cx, .938, oven), (width, .956, depth), "brick")
        m.hull([(1.412, width, 1.11, .062, cx, oven), (1.86, .512, .602, .186, cx, cz-.044)], "clay")
        m.block((cx, 1.157, mouth), (.446, .322, .076), "night")
        m.block((cx, 2.69, cz), (.411, 1.694, .423), "brick")
    else:
        room.sofa((.778, -1.32, 1.486, .169), "-x")
        cx, cz = p.flue["x"], p.flue["y"]
        room.stove((cx-.308, cz-.273, cx+.308, cz+.273), 4.94)
        room.table((-1.524, -1.287, -.766, -.491), "timber", "plank")
        room.chair(-1.141, -.183, "-z")
        room.cabinet((.712, .788, 1.511, 1.319), .786, "timber", "plank")
