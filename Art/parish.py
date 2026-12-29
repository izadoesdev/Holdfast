"""A chapel, village school, bakehouse and worker's cottage for the district street plans."""
from math import atan, cos, degrees, hypot, pi, sin
from random import Random

from district import canvas, chimney_soot, flowers, porch_light, roof_shade, roof_tank
from interior import Room, solid
from landmarks import arch, jar, shade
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
                m.block((side*(x-.03), top/2, t), (.28, top, .33), "lime" if p.salt else "brick", .018)
                m.block((side*(x-.03), 3.18, t), (.392, .236, .426), "crete")
        elif p.name == "Bakery":
            if not damaged or side < 0:
                centre, post = side*p.front, .132
                paint="timber" if p.salt else "trim"
                m.block((centre, .73, -z-.043), (p.display+2*post, .85, .106), paint)
                m.block((centre, 1.223 if p.salt else 1.035, -z-.17), (p.display+post, .09, .4), "wood", .026)
                for edge in SIDES:
                    u = centre+edge*(p.display+post)/2
                    m.block((u, 1.56, -z-.05), (post, 2.29, .178), paint)
                if not p.salt:
                    m.block((side*.796,1.538,-z-.072),(.285,2.28,.191),paint)
                    m.block((centre,.433,-z-.117),(1.701,.186,.111),"alloy")
                    m.block((centre,.761,-z-.102),(1.381,.371,.052),"cargo")
            m.block((side*x, .44, 0), (.13, .83, 2*z if p.salt else 2*z-.03), "brick")
        elif p.salt:
            axis = entry_axis(side, (.28, 2.5, .3))
            m.block((axis, 1.42, -z-.105), (.28, 2.84, .3), "cream", .027)
            m.bar((axis, 2.33, -z-.147), (axis, 2.862, -z-.743), .11, .129, "log")
            for end in SIDES:
                height = 1.19 if damaged and side>0 and end<0 else top
                m.hull([(0,.53,.53,.065,side*x,end*z),
                        (height,.317,.317,.04,side*x,end*z)], "plaster")
        else:
            # Cast brackets on a pair of stone door cheeks.
            u=side*.82
            m.block((u,1.55,-z-.051),(.201,2.34,.154),"crete",.018)
            m.block((u,.617,-z-.077),(.249,.472,.207),"alloy",.019)
            m.bar((u,2.25,-z-.135),(u,2.795,-z-.75),.056,.068,"trim")
            m.block((u,2.787,-z-.421),(.067,.074,.703),"trim")
            if not damaged or side<0:
                m.block((side*p.front,2.619,-z-.028),(1.331,.22,.158),"crete",.014)

    if p.name == "Schoolhouse":
        if p.salt:
            arch(m,0,2.489,-z-.321,1.716,.553,"plaster")
            m.block((0,3.209,-z-.251),(2.293,.102,.617),"timber")
            m.block((0,3.312,-z-.251),(2.387,.107,.691),"cream")
            return
        m.block((0, 2.72, -z-.264), (2.53, .214, .644), "cream")
        m.hull([(2.82, 2.41, .55, 0, 0, -z-.24), (3.35, .06, .55, 0, 0, -z-.24)], "plaster")
        for side in SIDES:
            m.bar((side*1.315, 2.79, -z-.575), (0, 3.36, -z-.575), .105, .15, "cream")
    if p.name=="Bakery" and not p.salt:
        # The fascia breaks at the last surviving shop pier.
        end=.935 if damaged else 2.64
        m.block(((end-2.64)/2,2.765,-z-.088),(end+2.64,.351,.201),"trim")
        for y in (2.581,2.94):
            m.block(((end-2.64)/2,y,-z-.127),(end+2.7,.055,.227),"cargo")
    if p.name == "Lodge":
        for side in SIDES:
            if damaged and side>0:
                continue
            for bay in p.front_bays[1:]:
                u=side*bay
                if p.salt:
                    # Short projecting timber lintels and reed blinds tied up above the glass.
                    m.block((u,2.718,-z-.184),(1.702,.114,.47),"log")
                    m.pipe((u-.64,2.617,-z-.286),(u+.64,2.617,-z-.286),.092,"straw",n=7)
                else:
                    m.block((u,2.619,-z-.028),(1.331,.22,.158),"crete")
                    m.block((u,1.217,-z-.064),(1.329,.101,.214),"crete")
    if p.name == "Lodge" and p.salt:
        m.block((0, 2.837, -z-.132), (3.17, .203, .27), "timber")
        m.block((0, 2.958, -z-.383), (3.33, .117, .954), "plank", rot=rotation(-12))
    elif p.name=="Lodge":
        m.block((0,2.605,-z-.063),(1.891,.296,.18),"crete")
        m.block((0,2.958,-z-.383),(2.198,.117,.954),"roof",rot=rotation(-12))
        m.block((0,2.854,-z-.84),(2.231,.131,.074),"zinc")


def bell(m, x, y, z, scale):
    """An open waist, flared lip and suspended clapper under the timber yoke."""
    m.block((x, y+.78*scale, z), (1.12*scale, .14*scale, .22*scale), "log")
    m.lathe((x, y, z), (x, y+.78*scale, z),
            [(0, .39*scale), (.105, .39*scale), (.17, .34*scale), (.43, .25*scale),
             (.78, .21*scale), (.86, .16*scale), (.9, .07*scale), (1, .067*scale)], "rust", 10)
    m.pipe((x, y-.11*scale, z), (x, y, z), .064*scale, "steel", n=7)


def slates(m,side,course,run,peak,slope,front,back):
    # Two courses per roof board. Sample between ribs on the shared metal swatch.
    rng=Random(course*13+side)
    for row in (0,1):
        a=run*(course+row*.5)
        lo=-back-.182*row
        while lo<back:
            left,right=max(front,lo),min(back,lo+.352)
            lo+=.364
            if right-left<.015:
                continue
            k=len(m.verts)
            for u,h,v in ((a,.108,left),(a,.108,right),(a+run/2,.144,right),(a+run/2,.144,left)):
                m.verts.append((side*u,peak-u*slope+h,v))
            u,v=rng.uniform(.04,.52),rng.uniform(.35,.47)
            uv=[(u,v),(u,v+.014),(u+.094,v+.014),(u+.094,v)]
            m.face(tuple(range(k,k+4))[::side],"roof",uv[::side])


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
        z=side*(p.z-.09 if chapel else p.z-.095)
        m.hull([(base,w,.18,0,w/2-p.x,z),(cap,.05,.18,0,0,z)],"plaster")
        turn = rotation(z=-side*degrees(atan(slope)))
        for course in range(courses):
            d = run*(course+.5)
            front = -rd if not damaged or side < 0 or course < 2 else -1.68+.286*course+.21*sin(course*17)
            y = peak-d*slope
            m.block((side*d, y, (rd+front)/2),(length, .146, rd-front),"roof" if chapel else "alloy",rot=turn)
            if not chapel:
                slates(m,side,course,run,peak,slope,front,rd)
        for end in SIDES:
            span = rw if not damaged or side < 0 or end > 0 else rw*.23
            m.bar((0, peak, end*rd), (side*span, peak-span*slope, end*rd),
                  .24, .16, "zinc" if chapel else "crete")
        begin = .37 if damaged and side > 0 else -rd
        m.block((side*rw, peak-rw*slope-.03, (rd+begin)/2), (.096, .21, rd-begin), "trim")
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
    m.pipe((0, peak+.051, -rd-.066), (0, peak+.051, rd+.066), .137, "zinc", n=8)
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
    sheet = m.atlas.sizes["clay"][1]
    for side in SIDES:
        end = .51 if side > 0 and damaged else p.z
        m.hull([(p.top-.03, .178, p.z+end, 0, side*(p.x-.09), (p.z-end)/2),
                (ridge-.034, .178, .04, 0, side*(p.x-.09), 0)], "plaster")
        turn = rotation(side*degrees(atan(slope)))
        for i in range(courses):
            reach = x if side > 0 or not damaged or i < 3 else 1.37-i*.144+.18*cos(i*3)
            z = run*(i+.5)
            y = ridge-slope*z
            # The painted sheet of tiles is laid again to either side of the one in the middle.
            cuts = [-x]+[u for u in (-sheet/2, sheet/2) if -x < u < reach]+[reach]
            for left, right in zip(cuts, cuts[1:]):
                m.block(((left+right)/2, y, side*z), (right-left, .12, length), "pantile", rot=turn)
                m.block(((left+right)/2, y-.009, side*run*(i+1)), (right-left, .072, .062), "pantile", rot=turn)
    caps = round(2*x/.45)
    for i in range(caps):
        start = x*(2*i/caps-1)
        m.pipe((start, ridge+.021, 0), (start+2*x/caps+.007, ridge+.021, 0), .142, "clay", .119, n=7)
    if damaged:
        for i in range(4):
            m.bar((.497+i*.608, ridge-.105, 0), (.497+i*.608, p.top+.11, -2.17), .114, .115, "timber")
    x, z, pots = bakery_flue(p)
    m.block((x, 4.21, z), (.885, 1.43, .639), "brick", .042)
    m.block((x, 4.943, z), (1.066, .12, .78), "trim")
    chimney_soot(m,x,z,.885,.639,4.883)
    for cx in pots:
        m.lathe((cx, 4.994, z), (cx, p.height, z), [(0, .158), (.78, .111), (.82, .15), (1, .15)], "clay", 8, "night")


def rooftop(m,p,y):
    if p.name=="Schoolhouse":
        # A shaded teaching space with a free-standing bell frame over the gate.
        roof_shade(m,-.63,y,.525,4.369,3.644,"red")
        # A strip of new render across the cracked corner below the coping.
        m.block((2.312,y+.396,-p.z+.012),(1.841,.713,.033),"cream")
        for z in (-.43,.505,1.44):
            m.block((-.628,y+.386,z),(3.485,.09,.324),"plank")
            for x in (-1.971,.716):
                m.block((x,y+.162,z),(.14,.389,.319),"log")
        z=-2.279
        for s in SIDES:
            x=s*.566
            m.block((x,(p.height+y)/2-.074,z),(.129,p.height-y-.102,.136),"wood")
            m.bar((x,y,z+.635),(x,y+1.647,z),.096,.123,"timber")
            m.bar((x,p.height-.849,z),(s*.213,p.height-.257,z),.09,.09,"log")
        bell(m,0,p.height-1.213,z,.934)
        m.block((0,p.height-.188,z),(1.512,.202,.268),"log")
        m.block((0,p.height-.049,z),(1.737,.098,.904),"zinc")
        m.pipe((0,p.height-1.306,z),(0,y+.263,z),.015,"bag",n=5)
        return
    if p.name=="Lodge":
        roof_tank(m,-1.681,y,-1.328)
        # The old vent has been bricked in on the blind side of the stair head.
        m.block((1.48,y+1.08,2.487),(.736,.612,.045),"brick")
        m.block((1.48,y+1.433,2.502),(.839,.094,.117),"cream")
        return
    # Flour sacks and sun-drying trays above the bakehouse.
    for x,count in ((-1.492,4),(.261,2),(1.647,0)):
        for z in (-1.861,-.317):
            m.block((x,y+.311,z),(.944,.676,.078),"log")
        m.block((x,y+.639,-1.104),(1.064,.097,1.932),"plank",top="straw")
        for side in SIDES:
            for j in range(count):
                u,v=x+side*.232+.044*sin(x+j),-1.77+j*.451
                m.pipe((u,y+.687,v),(u,y+.741,v),.17+.019*cos(3*j+x),"bag",cap="cream",n=8)
        if not count:
            m.pipe((x-.522,y+.807,-.71),(x+.522,y+.807,-.71),.131,"bag",cap="wood",n=9)
    for i in range(3):
        m.rounded((.715+i*.541,y+.285,1.523),(.535,.608,1.06),"bag",.118)


def roof(m, p, damaged):
    if p.name == "Chapel":
        chapel_roof(m, p, damaged)
    elif p.name == "Schoolhouse":
        school_roof(m, p, damaged)
    elif p.name == "Bakery":
        bakery_roof(m, p, damaged)
    else:
        nave(m, p, damaged, 2.964, .548)
        # Painted loft sash set in a stone reveal. Keep the original flue and smoke point.
        for end in SIDES:
            z = end*(p.z+.023)
            # Close the mitre with a cast ridge end at the old beam projection.
            m.pipe((0,6.081,end*(p.z+.586)),(0,6.081,end*(p.z+.6395)),.127,"zinc",n=8)
            width=p.x+.45 if damaged and end<0 else 2*p.x
            m.block((width/2-p.x,3.096,z),(width,.118,.129),"crete")
            m.block((0, 4.134, z), (1.04, 1.296, .082), "night")
            m.block((0, 4.185, z+end*.043), (.785, 1.041, .06), "glass")
            m.block((0,4.185,z+end*.084),(.054,1.08,.07),"cream")
            m.block((0,4.247,z+end*.084),(.79,.062,.07),"cream")
            m.block((0,3.501,z+end*.105),(1.22,.105,.311),"crete")
            m.block((0,4.837,z+end*.057),(1.21,.162,.181),"crete")
            for side in SIDES:
                m.block((side*.421,4.151,z+end*.068),(.078,1.207,.083),"cream")
                m.block((0,4.185+side*.552,z+end*.064),(.853,.079,.086),"cream")
        x, z = p.flue["x"], p.flue["y"]
        m.block((x,5.44,z),(.672,1.223,.684),"brick")
        m.block((x,5.195,z),(.819,.154,.91),"alloy",rot=rotation(z=44))
        m.block((x,5.841,z),(.751,.098,.777),"brick")
        m.block((x,6.005,z),(.833,.121,.799),"crete")
        m.block((x, 6.174, z), (.447, .317, .462), "night")
        m.block((x, p.height-.035, z), (.956, .07, .942), "zinc", .055)


def bread_shop(m,p):
    f=-p.z
    # A scored gilt loaf between the two shade rollers.
    m.bulb((0,2.757,f-.21),(.435,.131,.073),"straw",12,5)
    for i in (-1,0,1):
        m.bar((i*.162-.036,2.724,f-.281),(i*.162+.026,2.858,f-.261),.027,.03,"wood")
    for side in SIDES:
        x=side*p.front
        m.block((x,.765,f-.135),(.064,.431,.046),"trim")
        for s in SIDES:
            u=x+s*.791
            m.block((u,2.486,f-.104),(.199,.153,.159),"cargo")
            m.bar((u,2.31,f-.143),(u,2.733,f-.807),.037,.046,"steel")
        # Sun-faded duck canvas with a scalloped hem and a steel roller.
        rows=[]
        for t in (0,.25,.5,.75,1):
            rows.append([(x+.062*j,2.913-.196*t-.23*t*(1-t)*(1-(j/16)**2),f-.187-.618*t)
                         for j in range(-16,17)])
        rows.append([(u,y-.112-.052*abs(sin(j*pi/4)),z-.012) for j,(u,y,z) in enumerate(rows[-1])])
        canvas(m,rows,"canvas")
        m.pipe((x-1.009,2.711,f-.797),(x+1.009,2.711,f-.797),.033,"trim",n=7)
        # Shallow bread trays fit the old counter, clear of the window opening.
        m.block((x,1.099,f-.231),(1.376,.045,.252),"wood")
        m.block((x,1.14,f-.349),(1.398,.076,.023),"timber")
        count=5 if side<0 else 3
        for j in range(count):
            u=x+((j+.5)/count-.5)*1.32
            m.bulb((u,1.186+.009*cos(j),f-.221),(.64/count,.093,.109),
                   "bag" if (j+side)%4==0 else "straw",8,4)


def bakery_wings(m,p):
    # Ventilated brickwork below the bakehouse windows, with separate drip hoods.
    f = -p.z
    for bay in p.front_bays[1:]:
        x = -bay
        m.block((x,.805,f-.039),(1.865,.753,.101),"brick")
        m.block((x,1.176,f-.078),(1.91,.096,.184),"cream")
        m.block((x,.822,f-.094),(.714,.336,.05),"night")
        for y in (.725,.824,.923):
            m.block((x,y,f-.121),(.746,.049,.057),"timber" if p.salt else "zinc")
        m.block((x,2.803,f-.31),(1.98,.085,.714),"plank" if p.salt else "pantile",rot=rotation(-14))
        m.block((x,2.719,f-.653),(1.982,.101,.069),"log")
        for dx in (-.864,.864):
            m.bar((x+dx,2.395,f),(x+dx,2.689,f-.612),.07,.071,"timber")
    # The flat has a kitchen box and folded shutters in the two wide reveals.
    x = p.front_bays[1]
    m.block((x,.94,f-.136),(1.26,.247,.275),"clay" if p.salt else "wood",top="log")
    if p.salt:
        for dx,h in ((-.41,.21),(-.155,.159),(.286,.238)):
            jar(m,x+dx,1.061,f-.16,h,"cream" if dx<0 else "rust")
    else:
        flowers(m,x,1.056,f-.154,1.12)
    for u in (x-.986,x+.986):
        m.block((u,1.92,f-.073),(.344,1.265,.082),"plank" if p.salt else "trim")
        for y in (1.472,2.368):
            m.block((u,y,f-.123),(.348,.077,.035),"timber")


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
        z = -p.z-(.471 if p.salt else .545)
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
        bakery_wings(m,p)
        if not p.salt:
            bread_shop(m,p)
            return
        shade(m,0,3.08,-p.z-.05,5.556,1.116,"straw",.214,.057)
        for dx in (-2.706,2.706):
            m.bar((dx,2.107,-p.z),(dx,2.862,-p.z-1.17),.079,.085,"log")
        for side in SIDES:
            x = side*p.front
            z = -p.z-.271
            for dx in (-.538, .538):
                m.lathe((x+dx, .014, z), (x+dx, .514, z),
                        [(0, .17), (.71, .235), (.91, .22), (.94, .24), (1, .228)], "crate", 8, "wood")
                for i in range(3):
                    m.bulb((x+dx+(i-1)*.106, .624, z), (.066, .229, .082), "straw", 6, 4,
                           rotation(z=(1-i)*11))
    elif p.salt:
        for side in SIDES:
            for bay in p.front_bays[1:]:
                for dx in (-.472,.472):
                    m.block((side*bay+dx,2.627,-p.z-.287),(.052,.203,.211),"log")
            # Pegged plank shutters on the market houses.
            for end in SIDES:
                z = end*(p.z+.094)
                for t in SIDES:
                    x = side*p.front+.749*t
                    m.block((x, 1.905, z), (.294, 1.216, .089), "plank")
                    for y in (1.477, 2.349):
                        m.block((x, y, z+end*.062), (.331, .069, .035), "steel")
            jar(m,side*(p.x+.268),.01,.13,.859,"rust")
            jar(m,side*(p.x+.21),.01,-.378,.588,"cream")
    else:
        # The second household keeps the outer shutters open on strap hinges.
        for bay in p.front_bays[1:]:
            for dx in SIDES:
                u=bay+.767*dx
                m.block((u,1.91,-p.z-.049),(.351,1.216,.079),"fabric")
                for y in (1.486,2.327):
                    m.block((u,y,-p.z-.098),(.378,.051,.03),"trim")
        # Keep the low coal store and the ash bins inside the old woodpile bays.
        x=p.x+.204
        m.block((x,.291,0),(.371,.615,1.366),"brick",top="night")
        for s in SIDES:
            m.block((x,.436,s*.645),(.381,.895,.119),"crete")
            m.block((x+.198,.371,s*.296),(.038,.433,.523),"cargo",.012)
            m.block((x+.22,.541,s*.296),(.044,.034,.177),"steel")
        for j in range(11):
            m.bulb((x+.068,.647+.042*sin(j*7),-.497+j*.099),(.102,.1,.095),
                   "night" if j%3 else "vent",5,3,rotation(j*71))
        m.block((x,.862,0),(.442,.074,1.462),"roof",rot=rotation(z=-9))
        for z in (-.394,.074):
            m.lathe((-x,-.014,z),(-x,.686,z),
                    [(0,.17),(.77,.19),(.8,.202),(.84,.19),(.95,.19),(1,.201)],"zinc",12,"night")
            if z<0:
                m.pipe((-x,.684,z),(-x,.737,z),.207,"alloy",tip=.106)
                m.block((-x,.753,z),(.141,.043,.047),"steel")
        m.bulb((-x,.19,.49),(.196,.231,.206),"vent",8,5)
        m.pipe((-x,.358,.49),(-x+.035,.45,.475),.034,"trim",tip=.068,n=6)
        # Gas meter, return elbow and an outdoor stopcock against the rear wall.
        m.block((-.493,1.07,p.z+.078),(.47,.532,.156),"cargo",.029)
        m.block((-.493,1.14,p.z+.159),(.287,.139,.035),"trim")
        m.tube([(-.59,.83,p.z+.073),(-.59,.69,p.z+.073),(-.83,.69,p.z+.073),
                (-.83,.382,p.z+.073)],.028,"steel")
        m.tube([(-.389,1.33,p.z+.073),(-.389,1.51,p.z+.073),(.41,1.51,p.z+.073),
                (.41,2.869,p.z+.073),(.41,2.869,p.z-.013)],.032,"zinc")
        m.pipe((.41,1.67,p.z+.099),(.41,1.67,p.z+.157),.069,"rust",cap="alloy",n=8)
        porch_light(m,-1.078,2.211,-p.z-.035)
        m.block((1.128,1.494,-p.z-.065),(.308,.476,.151),"cargo",.019)
        m.pipe((1.128,1.55,-p.z-.142),(1.128,1.55,-p.z-.166),.086,"alloy",cap="glass")
        m.tube([(1.129,.39,-p.z-.063),(1.129,1.89,-p.z-.063),(.93,2.076,-p.z-.063),
                (.93,2.589,-p.z-.063)],.022,"steel")
        m.block((-p.front,1.087,-p.z-.144),(1.108,.22,.258),"rust",.022,top="bark")
        flowers(m,-p.front,1.182,-p.z-.144,1.)


def cross_walls(room,p,*stations,front=None):
    """Timber doorposts face the two passages along the windows."""
    end = p.z-1.49
    start = -end if front is None else front
    for x in stations:
        room.claim((x-.06,start-.035,x+.06,end+.035),"partition")
        solid(room.m,(x,room.floor+1.21,(start+end)/2),(.096,2.42,end-start),"plaster",cut=1.025)
        room.box(x-.057,1.025,start,x+.057,1.05,end,"wood")
        room.box(x-.056,0,start,x+.056,.128,end,"log")
        for z in (start,end):
            room.box(x-.06,0,z-.035,x+.06,1.05,z+.035,"timber")


def furnish(m,p,level,room=None,variant=0):
    if p.name=="Chapel":
        x,z = p.x-1.43,p.z-1.45
        room = Room(m,(),level,p.floor,(-x,-z,x,z),(0,-p.z),[((-.65,-z,.65,z),"aisle")])
        for side in SIDES:
            for i in range(4):
                cx, cz = side*1.47, -.99+.81*i
                room.claim((cx-.753, cz-.262, cx+.753, cz+.253), "pew")
                m.block((cx, .906, cz), (1.49, .081, .414), "plank")
                m.block((cx, 1.093, cz-.212), (1.49, .49, .075), "wood", rot=rotation(-7))
                for dx in (-.684, .684):
                    m.block((cx+dx, .731, cz), (.068, .542, .462), "timber")
        return
    side = 1 if variant else -1
    x = 1.036*side
    y = p.floor
    if p.name=="Schoolhouse":
        # Rows of double desks with a writing slope, bench and a coloured exercise book.
        for u in (-1.33,1.33):
            for i in range(3):
                v=-1.192+i*.994
                room.claim((u-.603,v-.36,u+.603,v+.383),"school desk")
                for j in (-1,1):
                    room.box(u+j*.513-.047,0,v-.328,u+j*.513+.047,.642,v+.324,"timber")
                room.box(u-.596,.641,v-.048,u+.596,.704,v+.378,"wood")
                room.box(u-.593,.367,v-.351,u+.593,.433,v-.117,"plank")
                room.finish((u-.195,v+.024,u+.117,v+.212),.711,"rug" if i%2 else "cream")
        u=side*1.338
        room.claim((u-.771,1.466,u+.771,1.823),"blackboard")
        room.box(u-.77,.51,1.682,u+.77,1.706,1.715,"wood")
        room.box(u-.722,.57,1.655,u+.722,1.659,1.674,"steel")
        for d in (-.625,.625):
            room.box(u+d-.031,0,1.54,u+d+.031,1.593,1.672,"log")
    elif p.name=="Bakery":
        # The oven stays under the twin pots even when the shop is refitted.
        cross_walls(room,p,-3.61,-.587,2.97)
        x = bakery_flue(p)[0]
        room.claim((x-.342,-.13,x+.342,1.127),"bread oven")
        m.block((x,y+.416,.49),(.671,.832,1.12),"brick")
        m.hull([(y+.829,.676,1.11,.061,x,.49),(y+1.353,.507,.695,.178,x,.61)],"clay")
        room.box(x-.241,.504,-.104,x+.241,.877,-.065,"night")
        room.box(x-.159,1.328,.611,x+.159,p.top-y,.929,"brick")
        room.table((-3.46,-1.07,-2.71,1.08),"timber","plank")
        room.finish((-3.408,-.56,-2.763,.315),.767,"bag")
        m.pipe((-3.428,y+.844,-.291),(-2.752,y+.844,-.291),.08,"wood",cap="log",n=7)
        for v in (.51,.858):
            m.pipe((-3.086,y+.76,v),(-3.086,y+.84,v),.149,"clay",tip=.171,cap="cream",n=7)
        room.sacks((-5.65,-1.06,-5.203,.76),Random(variant))
        room.cabinet((-4.28,-1.09,-3.71,.15),.968,"wood","bag")
        room.sacks((-5.15,.783,-3.786,1.203),Random(variant+2))
        room.cabinet((2.385,-1.081,2.849,1.071),.874,"timber","wood")
        for i in range(3+variant):
            v = -.729+.424*i
            room.box(2.399,.914,v,2.812,1.032,v+.317,"bag" if i%2 else "straw")
        room.table((1.655,-1.039,2.295,1.039),"timber","cream")
        for i in range(5):
            v=i*.395-.8
            m.hull([(y+.76,.489,.255,.054,1.975,v),(y+.875,.382,.183,.069,1.975,v)],"straw")
        room.finish((1.542,-1.24,2.408,1.24),.018,"mosaic" if p.salt else "bag")
        room.rug((3.212,-1.375,5.741,1.315),"fabric" if variant else "rug")
        room.bed((4.632,-.993,5.65,1.034),"+z" if variant else "-z","bag" if p.salt else "fabric")
        room.cabinet((3.089,.643,3.693,1.2),1.693,"wood","plank")
        room.table((3.144,-1.087,3.85,-.176),"timber","plank")
        room.chair(4.143,-.663,"-x")
    else:
        # Two family rooms sharing a stove and the front sitting room.
        cross_walls(room,p,-2.412,2.412)
        room.rug((-5.672,-1.281,-2.459,1.248),"rug" if p.salt else "fabric")
        room.bed((-5.622,.095,-3.624,1.168),"-x","fabric" if variant else "bag")
        room.cabinet((-3.131,.277,-2.562,1.256),1.79,"timber","wood")
        room.desk(-2.849,-.696,variant)
        room.chair(-3.412,-.715,"+x")
        room.cabinet((-5.611,-1.095,-4.749,-.608),.51,"log","plank")
        room.rug((2.765,-1.335,5.407,1.203),"bag" if variant else "rug")
        room.bed((2.579,-1.102,3.737,.953),"-z" if variant else "+z","rug")
        room.cabinet((4.906,.642,5.596,1.193),1.607,"wood","plank")
        if variant:
            room.bed((4.457,-1.213,5.38,.593),"-z","fabric")
        else:
            room.table((4.823,-1.158,5.533,-.123),"wood","plank")
            room.chair(4.497,-.589,"+x")
        room.sofa((x-.328,-1.089,x+.328,.671),"-x" if variant else "+x","rug" if variant else "fabric")
        room.finish((x-.487,-1.293,x+.482,1.216),.018,"fabric" if variant else "rug")
        room.table((-x-.332,-.92,-x+.332,.081),"timber","plank")
        room.chair(-x,.378,"-z")
        room.cabinet((-x-.328,.861,-x+.328,1.357),1.614,"timber","wood")
        room.claim((x-.31,1.05,x+.31,1.235),"firewood")
        for k in range(3):
            m.pipe((x-.307,y+.089+.143*k,1.141),(x+.307,y+.089+.143*k,1.141),.086,"log",cap="wood",n=6)
