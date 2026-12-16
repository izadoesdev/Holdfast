"""Free Towns river traffic. Bow towards -Z, water at Y=0."""
from mathutils import Vector

from mesh import Model, circle, rotation

SIDES = (-1, 1)


def colors(m, y, z, size):
    m.block((0,y+.012,z),(size,.028,size*.76),"ochre",.018)
    for i in (-1,0,1):
        m.block((0,y+.031,z+i*size*.2),(size*.71,.014,size*.098),"cream")


def boat(name, length, beam, rail, paint, bow=.06, floor=None):
    m = Model("Free"+name)
    # Half breadths from stem to transom. Fold the gunwale back down to
    # the sole so the open boats have a real well, even seen broadside.
    stations = [(bow,-1),(.65+.35*bow,-.81),(1,-.49),(1,.72),(.84,1)]
    if bow == 1:
        stations = [(.87,-1),(1,-.91),(1,.91),(.87,1)]
    elif name == "Tug":
        stations = [(bow,-1),(.74,-.91),(.93,-.73),(1,-.49),(1,.65),
                    (.96,.84),(.81,.96),(.57,1)]
    outline = [(x*s,z) for s in SIDES for x,z in stations[::s]]
    def ring(y, w, d):
        return [Vector((x*w*beam/2,y,z*d*length/2)) for x,z in outline]

    keel = ring(-rail*.75,.62,.83)
    if name == "Tug":
        # Keep the broad bilge immersed through the roll. Turn the rubbing
        # strake in over the deck and lift the bulwark at the stem.
        layers = [keel,ring(.16,.94,.97),ring(rail-.21,1,1),
                  ring(rail-.15,1.026,1.013),ring(rail+.08,1.026,1.013),
                  ring(rail+.08,.95,.974),ring(rail,.95,.974)]
        for layer in layers[3:6]:
            for p in layer:
                p.y += max(0,-p.z-length*.25)*.15
        finishes = ["rust",paint,"alloy","tire","steel",paint]
    else:
        layers = [keel,ring(.035,.92,.96),ring(rail*.83,1,1),ring(rail,1,1)]
        finishes = ["rust",paint,"coal" if length >= 7 else "cream"]
    if floor is not None:
        layers.extend([ring(rail,.89,.94),ring(floor,.79,.87)])
        finishes.extend(["wood",paint])
    m.sweep(layers,"coal","wood" if name == "Tug" else "plank",
            {(j,i):tile for j,tile in enumerate(finishes) for i in range(len(outline))})
    if length >= 7:
        offset, radius = (.13,.31) if name == "Tug" else (.07,.235)
        for s in SIDES:
            x = s*beam/2
            for z in (-.21*length,.29*length):
                # Tires hung by rope, paired mooring bitts inboard.
                at = x+s*offset
                if name == "Tug":
                    m.tube([(x-s*.09,rail+.04,z),(at,rail+.12,z),(at,rail-.16,z)],.036,"rope")
                else:
                    m.detail.bar((x-s*.18,rail,z),(at,rail-.2,z),.043,.043,"rope")
                rim = [(at,rail-.35+a*radius,z+b*radius) for a,b in circle(10)]
                m.tube(rim+rim[:1],.084,"tire",5)
                for dz in (-.13,.13):
                    p = (x-s*.22,rail,z+dz)
                    m.detail.pipe(p,(p[0],rail+.24,p[2]),.075,"alloy",n=6)
                    m.detail.block((p[0],rail+.24,p[2]),(.21,.045,.21),"steel",.04)
    return m


def outboard(m, z):
    m.block((0,.18,z),(.18,.73,.19),"alloy",.04)
    m.rounded((0,.63,z),(.49,.51,.5),"coal",.08,top="red")
    m.detail.bar((0,.56,z),(.33,.62,z-.65),.055,.055,"tire")


def cabin(m, y, z, w, d, roof):
    m.block((0,y+.52,z),(w,1.04,d),"cream",.14)
    m.block((0,y+1.44,z),(w,.8,d),"glass",.16)
    m.block((0,y+1.91,z),(w+.32,.14,d+.38),roof,.17)
    for s in SIDES:
        for t in SIDES:
            m.bar((s*(w/2-.08),y+1,z+t*(d/2-.08)),
                  (s*(w/2-.08),y+1.85,z+t*(d/2-.08)),.14,.14,"cream")
        for i in range(1,round(d)):
            m.block((s*w/2,y+1.44,z-d/2+d*i/round(d)),(.055,.82,.08),"cream")
        m.detail.block((s*(w/2+.012),y+.54,z+d/2-.55),(.042,.94,.69),"number")
        m.block((s*w*.16,y+1.44,z-d/2),(.075,.82,.06),"cream")
    colors(m,y+1.98,z,min(w*.66,1.5))


def models():
    m = boat("Rowboat",3.8,1.44,.39,"wood",floor=.04)
    for z,w in ((-1.12,1.07),(0,1.36),(1.15,1.29)):
        m.block((0,.3,z),(w,.075,.36),"wood",.035)
    colors(m,.338,0,.45)
    for s in SIDES:
        m.pipe((s*.45,.385,-1.19),(s*.45,.385,.68),.031,"rope",n=6)
        m.block((s*.45,.385,.91),(.138,.048,.51),"wood",.05)
    yield m

    m = boat("Skiff",5.2,1.86,.52,"badge",.61,.1)
    m.block((0,.48,-1.79),(1.42,.09,1.03),"wood",.19)
    colors(m,.525,-1.79,.82)
    for z in (.46,1.54):
        m.block((0,.39,z),(1.74,.11,.39),"plank")
    m.block((-.31,.36,-.62),(.7,.52,.87),"crate",.03)
    outboard(m,2.69)
    yield m

    m = boat("Motorboat",6.2,2.24,.68,"red",floor=.17)
    m.hull([(.17,1.82,1.91,.44,0,-1.28),(.79,1.93,1.78,.54,0,-1.28)],"cream","roof")
    colors(m,.79,-1.26,1.04)
    m.block((0,1.05,-.48),(1.79,.6,.08),"glass",rot=rotation(22))
    for z in (.43,1.91):
        m.rounded((0,.52,z),(1.78,.73,.53),"cream",.09,top="canvas")
    outboard(m,3.19)
    yield m

    m = boat("RescueBoat",8.6,2.96,.73,"red")
    cabin(m,.73,-.61,2.17,2.46,"red")
    for s in SIDES:
        m.pipe((s*.82,2.71,-1.4),(s*.82,2.93,-1.4),.113,"lamp",cap="red",n=8)
        m.tube([(s*1.32,.73,.8),(s*1.32,1.45,.96),
                (s*1.32,1.45,3.13),(s*1.32,.73,3.34)],.043,"silver")
    m.rounded((0,.99,2.18),(1.12,.52,2.21),"cream",.08,top="aid")
    yield m

    m = boat("Trawler",13,4.28,1.19,"badge")
    cabin(m,1.19,-2.41,3.16,3,"roof")
    # Stern gantry, net drum and fish boxes.
    for s in SIDES:
        m.bar((s*1.79,1.19,4.8),(s*1.31,4.65,5.36),.18,.18,"yellow")
        m.bar((s*1.79,1.19,3.18),(s*1.38,4.12,5.27),.105,.105,"rust")
        m.pipe((s*1.12,1.91,3.58),(s*1.24,1.91,3.58),.76,"steel")
        for z in (.09,1.39):
            m.block((s*.97,1.61,z),(1.32,.84,1.08),"crate",.05,top="rope")
    m.block((0,4.65,5.36),(3.12,.19,.22),"yellow")
    m.pipe((-1.13,1.91,3.58),(1.13,1.91,3.58),.61,"web",n=12)
    m.pipe((0,3.17,-3.58),(0,5.54,-3.58),.084,"steel",tip=.045)
    m.block((0,5.33,-3.58),(1.62,.09,.09),"cream")
    yield m

    m = boat("Ferry",17,5.8,.91,"ochre",1)
    for s in SIDES:
        m.block((0,1.29,s*7.74),(4.64,.16,1.65),"steel",rot=rotation(-s*27),top="hazard")
        for z in (-5,-3,-1,1,3,5):
            m.block((s*2.44,2.12,z),(.129,2.42,.129),"cream")
            m.block((s*1.91,1.19,z),(1.34,.56,.48),"wood",.05)
    m.block((0,3.37,0),(5.24,.18,10.64),"roof",.28)
    cabin(m,3.46,-3.48,3.19,2.52,"cream")
    for z in (0,2,4):
        m.block((0,3.58,z),(2.31,.25,1.17),"zinc",.12,top="glass")
    yield m

    m = boat("Barge",23,6.5,1.28,"rust",1)
    for s in SIDES:
        m.block((s*2.75,1.74,0),(.17,.93,17.61),"steel")
        for z in (-6,-2,2,6):
            m.rounded((s*1.31,2.14,z),(2.57,1.75,3.92),
                      "canvas" if z*s>0 else "cargo",.17)
            for dz in (-1.19,1.19):
                m.block((s*1.31,3.02,z+dz),(2.42,.046,.109),"web")
    m.block((0,1.48,-9.88),(2.42,.4,1.73),"alloy",.12)
    colors(m,1.68,-9.88,1.64)
    yield m

    m = boat("Tug",11.4,4.8,1.34,"coal",.47)
    d = m.detail
    m.rounded((0,2.02,-.47),(3.46,1.38,5.37),"red",.09,top="cream",cut=.38)
    m.block((0,1.4,-.47),(3.54,.16,5.45),"rust",.41)
    cabin(m,2.71,-1.58,3.08,2.67,"yellow")
    for s in SIDES:
        x = s*.89
        m.pipe((x,2.67,1.1),(x,2.91,1.1),.54,"alloy",cap="rust",n=12)
        m.lathe((x,2.83,1.1),(x,5.11,1.41),[(0,.43),(.63,.35),(.78,.35),(.94,.35),
                (.95,.4),(1,.4),(1,.29),(.84,.29)],"coal",top="black",
                side={(1,i):"yellow" for i in range(12)},smooth=False)
        m.block((s*.53,4.15,-.245),(.08,.84,.08),"cream")
        m.block((s*1.54,3.73,-1.58),(.11,.092,2.45),"steel")
        for z in (-2.23,-1.26,-.29,.68):
            m.pipe((s*1.7,2.14,z),(s*1.79,2.14,z),.207,"steel",cap="glass",n=10)
        m.tube([(s*2.15,1.32,-3.25),(s*2.15,2.1,-3.1),
                (s*2.15,2.1,1.91),(s*2.15,1.32,2.08)],.042,"cream")
        for z in (-1.52,.34):
            d.pipe((s*2.15,1.33,z),(s*2.15,2.1,z),.034,"steel",n=6)
        d.pipe((s*2.15,1.74,-3.17),(s*2.15,1.74,1.99),.025,"steel",n=6)
        # Tow winch and reinforced bitts.
        m.block((s*.81,1.64,2.96),(.17,.64,.88),"alloy",.06)
        m.pipe((s*.63,1.93,2.96),(s*.74,1.93,2.96),.51,"yellow",cap="rust",n=12)
        m.pipe((s*.7,1.93,2.96),(s*.97,1.93,2.96),.16,"steel",n=8)
        m.pipe((s*.59,1.32,3.85),(s*.59,1.48,3.85),.3,"rust")
        m.pipe((s*.59,1.34,3.85),(s*.59,2.17,3.85),.19,"alloy")
    m.pipe((-.66,1.93,2.96),(.66,1.93,2.96),.373,"rope",n=16)
    for i in range(-5,6):
        d.pipe((i*.11-.047,1.93,2.96),(i*.11+.047,1.93,2.96),.39,"rope",n=16)
    m.block((0,2.17,3.85),(1.97,.18,.43),"steel",.08)
    m.rounded((0,1.17,-5.68),(2.32,1.42,.57),"tire",.14)
    # A ladder and life ring flank the engine-room hatch.
    m.block((0,1.99,2.23),(.87,1.17,.09),"alloy",.04)
    d.block((0,2.31,2.28),(.66,.36,.04),"vent")
    for x in (-1.19,-.68):
        d.tube([(x,1.32,2.38),(x,2.83,2.38),(x,2.83,2.07),(x,2.68,2.07)],.036,"steel")
    for i in range(4):
        d.pipe((-1.19,1.62+i*.29,2.38),(-.68,1.62+i*.29,2.38),.032,"silver",n=6)
    rim = [(1+a*.342,2.05+b*.342,2.29) for a,b in circle(16)]
    m.tube(rim+rim[:1],.098,"yellow",8)
    for i in range(0,16,4):
        d.pipe(rim[i],rim[i+1],.108,"cream",n=8)
    m.pipe((0,4.64,-.48),(0,5.98,-.48),.079,"cream",tip=.052,n=8)
    m.block((0,5.49,-.48),(1.61,.068,.085),"steel")
    m.pipe((0,5.91,-.48),(0,6.11,-.48),.118,"alloy",cap="lamp",n=8)
    yield m

    m = boat("FloatingClinic",19,6.8,1.13,"cream",1)
    cabin(m,1.13,-5.87,3.78,2.94,"badge")
    m.block((0,2.52,1.85),(5.23,2.78,10.89),"cream",.15)
    m.block((0,3.98,1.85),(5.69,.19,11.34),"zinc",.22)
    m.block((0,4.09,1.85),(4.46,.05,4.46),"badge",top="aid")
    for s in SIDES:
        for z in (-2.49,-.94,2.5,4.05,5.6):
            m.block((s*2.62,2.84,z),(.072,.84,1.16),"glass")
        m.block((s*2.63,2.21,.78),(.09,2.16,1.49),"badge")
        m.block((s*2.94,3.48,.78),(.94,.12,2.21),"yellow")
        m.detail.bar((s*3.18,1.13,-.24),(s*3.18,3.48,-.24),.07,.07,"steel")
        m.rounded((s*1.49,4.37,5.94),(1.68,.61,1.38),"cream",.09,top="vent")
    yield m
