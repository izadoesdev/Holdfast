"""Free Towns civil aviation. Noses point down -Z, landing gear rests on Y=0."""
from math import cos, sin, tau

from mesh import Model, Vector, rotation

SIDES = (-1, 1)


def insignia(m, x, y, z, size):
    m.block((x,y,z),(size,.032,size*.86),"yellow",size*.08)
    for i in (-1,0,1):
        m.block((x,y+.018,z+i*size*.21),(size*.68,.012,size*.105),"lamp")


def body(m, stations, paint, windows=()):
    # Longitudinal sections (station, centre height, beam, depth).
    colors = {(j,i):"glass" for j in windows for i in (0,1,2,6,7)}
    m.hull([(z,w,h,min(w,h)*.26,0,-y) for z,y,w,h in stations],
           paint,side=colors,rot=rotation(90))


def fan(m, name, center, radius, count, axis=rotation(), phase=0):
    p = m.joint(name,center)
    hub = Vector(center)
    r = min(.23,radius*.16)
    shaft = axis @ Vector((0,r,0))
    p.pipe(hub-shaft,hub+shaft,r,"steel",r*.68,"yellow",8)
    width = min(.34,radius*.14)
    for i in range(count):
        rot = axis @ rotation(y=phase+i*360/count)
        p.hull([(r*.45,width*.19,width*.51,0,0,0),
                (radius*.9,width*.19,width,0,0,0),
                (radius,width*.16,width*.84,0,0,0)],
               "coal","yellow",{(1,j):"yellow" for j in range(4)},
               rot=rot @ rotation(z=-90),origin=hub)


def gear(m, x, z, y, r):
    axle = Vector((x,r,z))
    m.bar((x*.58,y,z+.19),axle,r*.41,r*.45,"steel")
    offset = Vector((r*.32,0,0))
    m.pipe(axle-offset,axle+offset,r,"tire",n=12)
    m.detail.pipe(axle-offset*1.05,axle+offset*1.05,r*.52,"alloy",cap="silver",n=8)


def wing(m, span, y, z, chord, paint):
    for s in SIDES:
        m.hull([(0,.24,chord,.085,0,0),
                (.72*span,.19,chord*.89,.075,0,.08),
                (.94*span,.14,chord*.61,.055,-s*.13,.21),
                (span,.09,chord*.39,.04,-s*.23,.26)],
               paint,"yellow",{(2,i):"yellow" for i in range(8)},
               rot=rotation(z=-90*s),origin=(0,y,z))
        m.detail.block((s*span*.4,y+.108,z+chord*.32),(span*.56,.015,.03),"steel",
                       rot=rotation(z=-s*1.99/span))
        insignia(m,s*span*.56,y+.108,z,chord*.59)


def tail(m, x, y, z, height):
    m.hull([(y,.18,1.52,.07,x,z),(y+height*.86,.13,.81,.05,x,z+.42),
            (y+height,.1,.61,.04,x,z+.49)],"yellow","cream")
    m.detail.bar((x,y+.2,z+.64),(x,y+height*.93,z+.72),.145,.08,"ochre")


def sparrow():
    m = Model("FreeSparrow")
    body(m,[(-3.22,1.42,.81,.82),(-2.65,1.43,1.06,1.1),(-.4,1.49,1.29,1.38),
            (1,1.45,1.14,1.17),(4.79,1.27,.24,.35)],"yellow")
    body(m,[(-.52,2,.99,.18),(.05,2.34,1.04,.95),(.89,2.32,.91,.91),
            (1.54,1.92,.69,.22)],"cream",(0,1,2))
    m.block((0,2.81,.47),(.66,.07,.92),"cream",.08)
    m.rounded((0,2.14,-1.24),(.85,.21,1.09),"alloy",.07,top="steel")
    wing(m,6.45,1.02,-.69,1.83,"cream")
    m.block((0,1.35,4.18),(3.94,.14,1.04),"cream",.32)
    tail(m,0,1.3,4.22,1.55)
    fan(m,"Prop",(0,1.42,-3.35),1.24,3,rotation(-90),12)
    gear(m,0,4.12,1.26,.15)
    for s in SIDES:
        gear(m,s*1.19,-1.33,1,.34)
        m.bar((s*.65,.69,.55),(s*5.32,.69,.55),.066,.066,"steel")
        m.bar((s*4.6,.69,.55),(s*4.6,1,-.36),.06,.06,"alloy")
        m.bar((s*.89,.69,.55),(s*.89,1,-.12),.06,.06,"alloy")
        for i in range(9):
            m.detail.pipe((s*(1+i*.48),.69,.55),(s*(1+i*.48),.54,.55),.038,"coal",n=5)
    return m


def gull():
    m = Model("FreeGull")
    body(m,[(-2.93,1.3,.66,.63),(-2,1.36,1.21,1.02),(-1.21,1.57,1.45,1.73),
            (.96,1.56,1.41,1.69),(1.91,1.43,.97,.93),(5.12,1.62,.23,.31)],
         "cream",(1,2))
    wing(m,5.83,2.46,-.22,1.53,"band")
    for s in SIDES:
        m.bar((s*.49,.92,.01),(s*3.54,2.41,-.23),.093,.12,"silver")
        m.bar((s*.71,.99,-.18),(s*.72,2.13,-.18),.065,.09,"cream")
        gear(m,s*1.03,.64,1,.26)
    gear(m,0,-2.12,1.2,.21)
    fan(m,"Prop",(0,1.3,-3.03),1.07,2,rotation(-90),29)
    tail(m,0,1.6,4.66,1.64)
    m.block((0,2.98,4.94),(3.67,.12,.87),"band",.26)
    m.bulb((0,.71,-.77),(.31,.29,.31),"steel",8,4)
    m.pipe((0,.61,-.93),(0,.51,-1.08),.17,"coal",cap="glass")
    return m


def courier():
    m = Model("FreeCourier")
    body(m,[(-5.14,1.65,.73,.76),(-4.23,1.83,1.98,1.69),(-3.22,2.03,2.46,2.52),
            (2.34,2.03,2.46,2.52),(4.61,2.49,1.34,1.28),(6.09,2.74,.42,.51)],
         "zinc",(1,))
    wing(m,8.35,3.28,-.78,2.49,"cream")
    m.block((0,2.84,5.29),(5.6,.19,1.49),"cream",.44)
    gear(m,0,-3.86,1.2,.31)
    for s in SIDES:
        tail(m,s*2.23,2.8,5.23,1.79)
        x = s*2.94
        m.lathe((x,2.91,-3.02),(x,2.91,.74),
                [(0,.4),(.19,.56),(.67,.54),(1,.13)],"yellow",10)
        fan(m,"Prop"+str(s),(x,2.91,-3.17),1.61,4,rotation(-90),22)
        m.rounded((s*1.21,1.04,.97),(.72,.63,2.8),"alloy",.14)
        for z in (.51,1.46):
            gear(m,s*1.41,z,1.04,.41)
        m.block((s*1.23,2.01,1.02),(.06,1.2,2.12),"cream",.024)
        for z in (-2.66,-1.93,-1.2,.43,1.54):
            m.block((s*(1.26 if z>0 else 1.24),2.27,z),(.04,.44,.48),"glass",.014)
        m.detail.block((s*1.263,1.63,1.04),(.03,.08,1.95),"yellow")
    return m


def skids(m, half, length, z, height, r):
    for s in SIDES:
        x = s*half
        m.tube([(x,r,z+length),(x,r,z-length*.81),(x,3*r,z-length)],r,"alloy",8)
        for end in SIDES:
            at = z+end*length*.56
            m.bar((x,r,at),(x*.54,height,at),r*1.6,r*1.8,"steel")


def helicopter(medical):
    m = Model("FreeLifeline" if medical else "FreeHeron")
    paint = "cream" if medical else "band"
    rear = 2.21 if medical else .73
    body(m,[(-3.66,1.52,.89,.74),(-3.22,1.62,1.69,1.75),(-2.17,1.73,2.03,2.31),
            (-1.23,1.73,2.03,2.31),(rear,1.73,2.03,2.31),
            (rear+1.26,1.94,1.09,1.12),(rear+5.57,2.36,.27,.36)],paint,(0,1,2))
    skids(m,1.18,2.12+rear*.23,(rear-2.17)/2,.97,.083)
    m.rounded((0,2.96,-.24),(1.48,.83,2.92),paint,.22,cut=.39,top="yellow")
    insignia(m,0,3.386,.52,.83)
    m.pipe((0,3.31,-.44),(0,3.86,-.44),.19,"alloy")
    fan(m,"Rotor",(0,3.98,-.44),5.71 if medical else 4.93,4 if medical else 3,phase=17)
    z = rear+5.13
    tail(m,0,2.3,z,1.46)
    m.block((0,2.28,z-.89),(2.72,.12,.66),paint,.21)
    m.pipe((0,3.17,z+.34),(.36,3.17,z+.34),.1,"steel")
    fan(m,"TailRotor",(.39,3.17,z+.34),.81,3,rotation(z=-90),23)
    for s in SIDES:
        x = s*1.02
        m.bar((x,1.19,-2.16),(x,2.27,-2.16),.074,.1,paint)
        m.block((x,1.69,-.32),(.056,1.06,1.66),"silver",.02)
        m.block((x*1.03,1.91,-.32),(.047,.59,1.43),"glass",.02)
        m.pipe((s*.48,2.98,.75),(s*.48,3.07,1.53),.236,"steel",cap="night",n=8)
        for i in range(6):
            m.detail.block((s*.744,2.97,-1.27+i*.14),(.03,.29,.072),"vent")
        if medical:
            m.block((x,1.72,1.37),(.06,1.08,1.39),"aid",.02)
            for h,d in ((.29,.91),(.91,.29)):
                m.block((x*1.035,1.72,1.37),(.032+.01*h,h,d),"red")
        else:
            m.block((x,1.28,-1.58),(.07,.19,1.2),"yellow")
    if medical:
        m.block((0,2.54,-2.74),(.27,.11,.32),"red",.035,rotation(20))
    else:
        m.bulb((0,.72,-2.66),(.32,.32,.37),"alloy",8,4)
        m.pipe((0,.64,-2.83),(0,.56,-3.1),.225,"coal",cap="lamp")
    return m


def crane():
    m = Model("FreeCrane")
    body(m,[(-7.22,1.93,1.49,1.36),(-6.69,2.24,2.62,2.22),(-5.41,2.36,3.01,3.34),
            (-4.42,2.36,3.01,3.34),(4.86,2.36,3.01,3.34),(7.11,2.87,2.21,2.06)],
         "sand",(0,1,2))
    for s in SIDES:
        z = s*5.43
        m.hull([(3.72,1.88,3.19,.45,0,z-s*.46),(4.81,1.32,1.72,.38,0,z),
                (5.18,1.16,1.42,.34,0,z)],"yellow","steel")
        m.pipe((0,5,z),(0,5.66,z),.26,"alloy")
        fan(m,"Rotor"+str(s),(0,5.78,z),5.21,4,phase=28*s)
        x = s*1.54
        m.rounded((x,1.36,.11),(.96,1.11,9.74),"alloy",.29,cut=.44)
        for at in (-3.77,3.92):
            gear(m,s*1.77,at,1.41,.47)
        m.lathe((x,3.75,2.47),(x,3.75,5.85),
                [(0,.32),(.12,.55),(.74,.54),(1,.36)],"steel",10,top="night")
        for i in range(6):
            at = -3.66+i*1.38
            m.pipe((s*1.48,2.66,at),(s*1.55,2.66,at),.31,"cream",cap="glass",n=8)
            m.detail.block((s*1.516,2.42,at+.64),(.04,1.09,.059),"ochre")
        m.block((s*1.31,2.04,6),(.12,.16,2.34),"yellow",rot=rotation(-27))
    insignia(m,0,4.04,0,1.72)
    return m


def drone(cargo):
    m = Model("FreeParcel" if cargo else "FreeSurveyor")
    y = .91 if cargo else .49
    if cargo:
        m.rounded((0,.49,0),(.84,.68,1.16),"wood",.05)
        for z in (-.38,.38):
            m.block((0,.49,z),(.87,.71,.084),"web")
        m.block((0,y,0),(1.08,.24,1.53),"alloy",.16)
        skids(m,.64,.89,0,y,.037)
        arms = [(1.06,-1.16),(1.39,0),(1.06,1.16)]
        radius = .55
    else:
        m.rounded((0,y,0),(.51,.26,.91),"cream",.08,cut=.17)
        m.pipe((0,.39,-.31),(0,.23,-.31),.093,"steel")
        m.bulb((0,.21,-.31),(.146,.14,.153),"coal",8,4)
        m.pipe((0,.19,-.39),(0,.14,-.49),.084,"steel",cap="glass",n=8)
        skids(m,.34,.45,0,y,.023)
        arms = [(.67,-.52),(.67,.52)]
        radius = .36
    insignia(m,0,y+.134,0,.78 if cargo else .36)
    for s in SIDES:
        for i,(x,z) in enumerate(arms):
            end = (s*x,y,z)
            m.bar((s*x*.24,y,z*.36),end,radius*.26,radius*.21,"coal")
            m.pipe((s*x,y-.08,z),(s*x,y+.14,z),radius*.23,"steel",cap="yellow",n=8)
            fan(m,f"Rotor{s}_{i}",(s*x,y+.17,z),radius,2,phase=s*(32+i*57))
    return m


def models():
    yield sparrow()
    yield gull()
    yield courier()
    yield helicopter(False)
    yield helicopter(True)
    yield crane()
    yield drone(False)
    yield drone(True)
