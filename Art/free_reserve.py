"""Free Towns municipal reserve. Metres, nose towards -Z."""
from mesh import Model, rotation

SIDES = (-1, 1)


def chassis(name, width, length, deck, axles):
    m = Model("Free" + name)
    half, end = width/2, length/2
    m.rounded((0, deck-.21, 0), (width, .42, length), "ochre", .065, cut=.18)
    m.block((0, deck-.46, 0), (width-.72, .36, length-.6), "alloy", .13)
    for s in SIDES:
        m.rounded((0, deck-.32, s*end), (width-.12, .16, .19), "steel", .035)
        for x in SIDES:
            m.block((x*(half-.31), deck-.14, s*end), (.21, .11, .05),
                    "lamp" if s < 0 else "red", .018)
        m.block((s*half, deck-.17, 0), (.03, .1, length-.42), "yellow")
        m.detail.block((s*(half+.018), deck-.17, .17*s), (.018, .105, .23), "rust")
    if axles:
        r = (deck-.45)/2
        for i,z in enumerate(axles):
            m.pipe((-half+.14,r,z), (half-.14,r,z), .09, "alloy")
            for s in SIDES:
                x = s*half
                tyre=m.joint(f"Wheel{int(s>0)}{i}",(x-.125*s,r,z))
                tyre.lathe((x-.31*s,r,z), (x+.06*s,r,z),
                        [(0,.84*r),(.15,r),(.83,r),(1,.85*r)], "tire", 16, "coal")
                tyre.pipe((x+.05*s,r,z), (x+.09*s,r,z), .58*r, "steel", cap="sand", n=12)
                tyre.pipe((x+.08*s,r,z), (x+.12*s,r,z), .26*r, "alloy", cap="ochre")
                m.block((x-.09*s,deck-.42,z), (.39,.07,2*r+.19), "roof", .03)
    else:
        for s in SIDES:
            x = s*(half-.23)
            m.rounded((x,.57,0), (.5,1.1,length-.18), "tire", .18)
            for i in range(5):
                z = (i-2)*(length-1.36)/4
                m.pipe((x,.53,z), (x+s*.29,.53,z), .4, "coal", cap="alloy", n=16)
                m.pipe((x+s*.28,.53,z), (x+s*.32,.53,z), .24, "steel", cap="ochre")
            count = round((length-.54)/.24)
            for i in range(count):
                m.block((x,.055,(i-(count-1)/2)*.24), (.56,.11,.21), "coal", .02)
    return m


def cabin(m, width, front, rear, floor, roof, panes, paint="sand", x=0):
    center, depth = (front+rear)/2, rear-front
    sill = roof-.83
    m.rounded((x,(floor+sill)/2,center), (width,sill-floor,depth), paint, .05, cut=.14)
    m.hull([(sill-.02,width,depth,.14,x,center),
            (roof-.08,width-.14,depth-.32,.12,x,center+.11)], "glass")
    m.rounded((x,roof-.055,center+.11), (width,.11,depth-.18), "ochre", .035, cut=.13)
    m.bar((x,sill,front-.01), (x,roof-.06,front+.235), .057,.06,"alloy")
    for s in SIDES:
        side = x+s*width/2
        for i in range(panes+1):
            z = front+.15+(depth-.3)*i/panes
            m.bar((side,sill,z), (side-.07*s,roof-.07,z+.25-.29*i/panes), .08,.105,paint)
        m.block((side,sill-.06,center), (.034,.09,depth-.28), "yellow")
        m.detail.block((side,sill-.14,front+.88), (.06,.045,.19), "silver")
        m.detail.pipe((side,sill,front+.23), (side+s*.18,sill+.25,front+.15), .022,"steel")
        m.rounded((side+s*.18,sill+.29,front+.15), (.11,.22,.08), "alloy", .03)
    for i in (-1,0,1):
        m.block((x,roof+.008,front+.66+i*.115), (.58,.018,.067), "cream")


def bundle(m, x, y, z, width, depth, height):
    # The tarp pulls in at the shoulder under two over-the-top lashings.
    m.hull([(y,width,depth,.09,x,z), (y+height*.72,width-.06,depth-.04,.12,x,z),
            (y+height,width-.34,depth-.22,.12,x+.045,z)], "canvas", "bag")
    for s in SIDES:
        a = z+s*depth*.29
        m.tube([(x-width/2,y,a), (x-width/2+.025,y+height*.72,a),
                (x-width/2+.205,y+height+.012,a), (x+width/2-.115,y+height+.012,a),
                (x+width/2-.025,y+height*.72,a), (x+width/2,y,a)], .032, "web")


def models():
    m = chassis("Shield", 2.18, 4.85, 1.27, (-1.54,1.54))
    cabin(m,2.08,-1.92,2.32,1.27,2.59,4,"badge")
    m.rounded((0,1.43,-2.12), (1.86,.34,.58), "badge", .08)
    m.block((0,2.66,-.55), (1.53,.15,.28), "alloy", .06)
    for s in SIDES:
        m.rounded((s*.56,2.76,-.55), (.42,.13,.235), "yellow", .05)
    yield m

    m = chassis("Bastion", 2.42, 6.3, 1.39, (-2,1.97))
    cabin(m,2.32,-3.08,2.98,1.39,3.04,6,"roof")
    for s in SIDES:
        for i in range(10):
            z = -1.72+i*.46
            m.bar((s*1.18,2.16,z), (s*1.11,2.94,z), .045,.047,"steel")
        m.block((s*1.18,1.64,.51), (.09,.3,4.48), "sand", .03)
    for z in (-.7,1.65):
        m.rounded((0,3.12,z), (1.54,.18,1.15), "roof", .07, top="vent")
    yield m

    m = chassis("Lynx", 1.75, 3.89, 1.13, (-1.25,1.26))
    cabin(m,1.67,-.94,1.31,1.13,2.21,2,"olive")
    m.rounded((0,1.24,-1.41), (1.59,.26,1.07), "olive", .09, top="field")
    m.rounded((0,1.22,1.56), (1.62,.21,.72), "olive", .08)
    m.pipe((0,1.31,1.59), (0,1.52,1.59), .33, "tire", cap="steel", n=16)
    yield m

    m = chassis("Boar", 2.44, 5.85, 1.5, (-1.95,.63,1.83))
    cabin(m,2.28,-2.76,-.86,1.5,2.75,2)
    for s in SIDES:
        m.block((s*1.12,1.91,1), (.13,.84,3.68), "wood", .04)
        m.block((s*.86,1.69,1), (.43,.36,3.48), "canvas", .06)
        for z in (-.68,.95,2.68):
            m.tube([(s*1.12,2.3,z),(s*1.12,2.62,z),(s*.9,2.77,z),(0,2.77,z)], .044,"steel")
    yield m

    m = chassis("Bison", 2.55, 9.4, 1.4, (-3.02,2.16,3.38))
    cabin(m,2.47,-4.64,4.62,1.4,3.29,9,"cream")
    m.block((0,1.79,-4.64), (1.3,.53,.06), "vent", .025)
    for z in (-1.85,2.78):
        m.rounded((0,3.4,z), (1.86,.24,1.73), "sand", .1, top="vent")
    for z in (-3.9,.16):
        m.block((1.24,1.65,z), (.052,1.57,.91), "alloy")
        for a in (-.21,.21):
            m.block((1.27,1.68,z+a), (.03,1.41,.37), "glass")
        m.block((1.26,.85,z), (.26,.09,1.03), "steel")
    yield m

    m = chassis("Jackal", 1.86, 4.16, 1.17, (-1.32,1.34))
    cabin(m,1.78,-2.01,-.36,1.17,2.34,1,"rust")
    for s in SIDES:
        m.rounded((s*.67,1.44,.82), (.48,.56,2.24), "yellow", .04, top="steel")
        for z in (.13,.84,1.55):
            m.block((s*.92,1.45,z), (.036,.09,.21), "alloy")
    m.pipe((0,1.45,.5), (0,1.45,1.76), .28, "rope", cap="wood", n=14)
    yield m

    m = chassis("Ox", 2.58, 5.25, 1.51, ())
    cabin(m,2.14,-2.47,.06,1.51,2.96,2,"red")
    m.rounded((0,1.96,1.31), (2.26,.92,2.35), "cream", .07)
    for s in SIDES:
        m.pipe((s*.78,2.41,.31), (s*.78,2.41,2.32), .16, "red", cap="alloy")
    bundle(m,0,2.42,1.23,1.13,1.68,.32)
    yield m

    m = chassis("Crown", 2.48, 7.45, 1.43, (-2.43,1.46,2.69))
    cabin(m,2.28,-3.62,-1.68,1.43,2.89,2,"field")
    m.rounded((0,2.46,1.05), (2.41,2.09,5.24), "sand", .09, top="cream")
    for s in SIDES:
        m.pipe((s*1.21,3.34,-1.35), (s*1.21,3.34,3.41), .115, "canvas")
        for z in (-.63,.69,2.01):
            m.block((s*1.21,2.78,z), (.055,.47,.86), "glass", .025)
    m.pipe((0,3.49,.17), (0,3.65,.17), .68, "alloy", n=20)
    m.bulb((0,3.65,.17), (.65,.39,.65), "cream", n=20)
    m.rounded((0,3.61,2.49), (1.35,.25,1.02), "roof", .06, top="vent")
    yield m

    m = chassis("Atlas", 2.81, 4.88, 1.51, ())
    cabin(m,1.35,-.89,1.31,1.51,3.32,2,"yellow",-.57)
    m.rounded((.69,1.96,.46), (1.1,.94,3.48), "yellow", .11, top="vent")
    m.rounded((-.57,1.87,1.83), (1.37,.77,1.06), "alloy", .1)
    for s in SIDES:
        m.bar((s*.85,1.25,-1.67), (s*.85,.58,-2.92), .19,.22,"yellow")
    m.rounded((0,.69,-2.94), (3.15,1.19,.28), "ochre", .08, rotation(12))
    m.block((0,.13,-3.09), (3.23,.19,.16), "steel")
    yield m

    m = chassis("Dorna", 1.98, 5.28, 1.29, (-1.69,1.72))
    cabin(m,1.89,-1.44,.61,1.29,2.49,2,"sand")
    m.rounded((0,1.43,-2), (1.84,.31,1.23), "sand", .09)
    for s in SIDES:
        m.block((s*.91,1.51,1.58), (.12,.46,1.93), "ochre", .045)
        m.bar((s*.83,1.7,2.31), (s*.83,2.45,.77), .07,.07,"alloy")
    m.block((0,1.51,2.53), (1.77,.46,.1), "wood")
    bundle(m,0,1.29,1.5,1.58,1.53,.72)
    m.rounded((0,2.59,.09), (1.56,.22,.69), "canvas", .09)
    yield m

    m = chassis("Hammer", 2.38, 6.18, 1.48, (-2.03,1.92))
    cabin(m,2.16,-1.81,-.04,1.48,2.88,1,"rust")
    m.rounded((0,1.76,-2.39), (1.66,.59,1.32), "ochre", .11)
    m.block((0,1.73,-3.05), (1.14,.54,.07), "vent", .03)
    bundle(m,0,1.48,1.52,2.21,2.91,1.62)
    yield m

    m = chassis("Meteor", 2.55, 7.96, 1.54, (-2.93,-1.62,1.71,3))
    cabin(m,2.4,-3.89,-2.15,1.54,2.76,2,"alloy")
    for z,h in ((-1.07,.72),(.9,1.21),(2.87,.87)):
        bundle(m,0,1.54,z,2.31,1.87,h)
    yield m
