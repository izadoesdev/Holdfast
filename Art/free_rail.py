"""Free Towns rolling stock. Rail heads at x = ±.74, y = 0, nose toward -Z."""
from free_freight import log_stack
from mesh import Model

SIDES = (-1, 1)


def colours(m, y, z, size=1):
    # A roof patch reads even when the viaduct masks the sides.
    m.block((0,y+.012,z),(size,.03,size*.74),"yellow",.04)
    for i in (-1,0,1):
        m.block((0,y+.032,z+i*.17*size),(.64*size,.016,.085*size),"cream")


def axle(m, z, r):
    wheels=m.joint(f"Wheel{len(m.parts):02}",(0,r,z))
    wheels.pipe((-.93,r,z),(.93,r,z),r*.24,"alloy",n=6)
    for s in SIDES:
        # The flange runs inside the rail. The bearing stays on the frame.
        wheels.pipe((s*.6,r,z),(s*.64,r,z),r+.025,"alloy",n=20)
        wheels.pipe((s*.63,r,z),(s*.83,r,z),r,"steel",n=20)
        wheels.pipe((s*.82,r,z),(s*.85,r,z),r-.048,"alloy",cap="coal",n=16)
        wheels.pipe((s*.84,.11,z),(s*.86,.11,z),.042,"rust",cap="steel",n=6)
        m.pipe((s*.99,r,z),(s*1.06,r,z),.122,"rust",cap="steel",n=8)
        m.block((s*.92,r,z),(.18,r*.8,r*.86),"alloy",top="rust")


def frame(name, half=4.2):
    m = Model(name)
    m.block((0,.93,0),(2.4,.22,2*half),"coal",.09,top="plate")
    for s in SIDES:
        mid = s*(half-1.32)
        for z in (mid-.57,mid+.57):
            axle(m,z,.39)
        for x in (-.94,.94):
            m.block((x,.57,mid),(.14,.28,1.88),"alloy",.04)
            m.block((x,.42,mid),(.18,.14,.69),"steel")
            m.block((x,.75,mid),(.2,.18,.84),"rust",.04)
            for t in SIDES:
                m.bar((x,.34,mid+t*.28),(x,.54,mid+t*.72),.17,.085,"steel")
        m.block((s*1.19,.97,0),(.05,.09,half*2-.28),"ochre")
        m.block((0,.86,s*half),(2.31,.32,.14),"rust")
        # Opposite knuckles overlap across AidTrip's .86 m gap between frames.
        m.block((0,.84,s*(half+.19)),(.29,.21,.34),"alloy",.035)
        m.block((s*.09,.84,s*(half+.417)),(.18,.25,.206),"steel",.045)
        m.pipe((s*.09,.94,s*(half+.4)),(s*.09,1,s*(half+.4)),.056,"rust",n=8)
        for x in (-.8,.8):
            m.pipe((x,.86,s*half),(x,.86,s*(half+.34)),.135,"coal",cap="steel",n=8)
            m.pipe((x,.86,s*(half+.29)),(x,.86,s*(half+.36)),.187,"rust",cap="alloy")
    return m


def bike():
    m = Model("FreeRailBike")
    for z in (-.8,.8):
        axle(m,z,.23)
        m.block((0,.36,z),(.13,.28,.13),"alloy")
    m.block((0,.47,0),(.16,.12,1.76),"steel")
    for s in SIDES:
        m.block((s*.94,.405,0),(.11,.2,2.08),"ochre")
        m.bar((0,.55,.16),(s*.94,.54,.8),.085,.085,"steel")
        m.block((s*.94,.53,.8),(.12,.1,.16),"rust")
    m.block((0,.49,0),(1.7,.1,1.02),"plank")
    m.block((0,.68,.05),(.49,.37,.73),"vent",.06)
    m.bar((0,.61,.33),(0,1.04,.39),.09,.09,"steel")
    m.block((0,1.05,.39),(.47,.13,.42),"boot",.1)
    m.bar((0,.48,-.8),(0,1.35,-.46),.11,.11,"alloy")
    m.block((0,1.35,-.46),(.89,.065,.07),"steel")
    for s in SIDES:
        m.pipe((s*.26,1.35,-.46),(s*.49,1.35,-.46),.052,"boot",n=8)
        m.block((s*.42,.56,.02),(.18,.05,.68),"alloy",top="vent")
    m.block((0,.54,.81),(1.16,.093,.54),"steel")
    m.block((0,.77,.81),(.89,.37,.46),"bag",.09)
    for x in (-.27,.27):
        m.block((x,.77,.81),(.083,.39,.48),"web")
        m.detail.block((x,.81,1.06),(.1,.09,.04),"steel")
    m.pipe((0,1.18,-.47),(0,1.18,-.74),.14,"ochre",cap="lamp")
    colours(m,.865,0,.44)
    return m


def trolley():
    m = Model("FreeTrolley")
    for z in (-1.18,1.18):
        axle(m,z,.28)
    # Retain the boarding height while clearing the tops of the flanges.
    m.block((0,.67,0),(2.12,.12,3.46),"ochre",.06,top="plank")
    for s in SIDES:
        m.block((s*.94,.5,0),(.13,.28,3.19),"alloy")
        m.block((s*.74,.93,.23),(.49,.43,2.12),"crate",top="wood")
        m.block((s*.98,1.27,.23),(.08,.58,2.12),"plank")
        for z in (-1.43,1.43):
            m.block((s*.94,1.52,z),(.084,1.68,.084),"steel")
            m.bar((s*.94,1.93,z),(s*.94,2.34,z*.69),.054,.057,"steel")
            m.detail.tube([(s*.94,1.05,z),(s*1.08,1.11,z),
                           (s*1.08,1.73,z),(s*.94,1.79,z)],.027,"silver")
        m.pipe((s*.68,1.13,-1.54),(s*.68,1.13,-1.68),.14,"coal",cap="lamp")
        m.block((s*.75,.92,1.62),(.19,.12,.09),"red")
        m.block((s*.94,2.28,0),(.11,.13,3.16),"alloy")
    m.block((0,.92,1.55),(2.03,.41,.1),"ochre",top="steel")
    m.tube([(-.89,.71,1.65),(-.89,.4,1.65),(.89,.4,1.65),(.89,.71,1.65)],.048,"steel")
    m.block((0,.41,1.65),(1.85,.079,.28),"alloy",top="steel")
    m.block((0,1.1,-1.43),(1.86,.78,.26),"yellow")
    m.block((0,1.9,-1.43),(1.85,.82,.08),"glass")
    m.block((0,1.9,-1.48),(.08,.84,.06),"alloy")
    m.hull([(2.31,2.19,3.28,.13,0,0),(2.39,2.19,3.28,.13,0,0),
            (2.45,1.52,3.17,.1,0,0)],"canvas")
    colours(m,2.45,-.78)
    return m


def shunter():
    m = frame("FreeShunter",3.62)
    d = m.detail
    m.block((0,1.76,1.36),(2.37,1.49,2.13),"yellow",.12)
    m.hull([(2.49,2.4,2.16,.13,0,1.36),(3.37,2.28,2.04,.13,0,1.36)],
           "glass",side={(0,i):"yellow" for i in (1,3,5,7)})
    for s in SIDES:
        for z in (.46,1.53,2.26):
            m.bar((1.2*s,2.47,z),(1.14*s,3.38,z),.075,.095,"ochre")
        m.bar((0,2.47,1.36+s*1.08),(0,3.38,1.36+s*1.02),.12,.07,"yellow")
        m.block((s*1.19,1.79,1.89),(.06,1.39,.73),"ochre")
        m.block((s*1.19,2.46,1.36),(.11,.085,1.93),"steel")
        m.block((s*1.19,1.87,1),(.044,.38,.54),"number")
        m.block((s*1.26,.81,1.89),(.29,.095,.78),"alloy",top="steel")
        d.tube([(s*1.17,1.23,1.47),(s*1.32,1.28,1.47),
                (s*1.32,2.31,1.47),(s*1.17,2.36,1.47)],.029,"silver")
        d.block((s*1.23,2.01,1.7),(.09,.052,.19),"steel")
        m.tube([(s*1.13,1,-3.34),(s*1.13,1.91,-3.34),
                (s*1.13,1.91,.07),(s*1.13,1,.07)],.04,"steel",5)
        m.pipe((s*1.13,1.03,-1.67),(s*1.13,1.91,-1.67),.033,"yellow",n=6)
        m.block((s*.81,1.92,-1.52),(.072,.74,2.46),"vent")
        for z in (-2.23,-1.33,-.43):
            m.block((s*.85,1.92,z),(.05,.82,.06),"ochre")
            d.block((s*.82,1.33,z-.13),(.06,.09,.24),"rust",top="silver")
        m.pipe((s*.55,2.28,-3.07),(s*.55,2.28,-3.32),.124,"coal",cap="lamp")
        m.block((s*.65,1.74,3.39),(.26,.16,.09),"red")
    m.rounded((0,1.81,-1.4),(1.63,1.57,3.55),"ochre",.12,side={(1,0):"vent"})
    m.block((0,1.58,2.87),(1.82,1.12,1.05),"armor",.13)
    m.block((0,2.15,2.94),(1.56,.08,.69),"steel",.08,top="vent")
    m.pipe((0,2.55,-2.21),(0,2.68,-2.21),.62,"steel",cap="vent",n=16)
    for x in (-.39,0,.39):
        d.block((x,2.69,-2.21),(.044,.04,1.2 if x == 0 else .92),"alloy")
    m.pipe((0,2.54,-.57),(0,2.68,-.57),.29,"rust",n=8)
    m.lathe((0,2.64,-.57),(0,3.64,-.57),[(0,.21),(.6,.19),(.69,.13),(.95,.13),(1,.16)],
            "coal",10,top="black")
    m.rounded((0,3.47,1.36),(2.62,.23,2.42),"alloy",.062,top="zinc",cut=.16)
    colours(m,3.585,1.36,1.32)
    return m


def freight():
    m = frame("FreeFreight")
    for s in SIDES:
        m.block((0,1.85,s*4),(2.39,1.68,.15),"plank")
        m.block((s*1.13,1.54,0),(.14,1.06,7.96),"plank",top="steel")
        for i in range(-3,4):
            m.block((s*1.21,1.68,1.25*i),(.11,1.46,.13),"rust" if i%3 else "yellow")
            m.detail.block((s*1.23,1.39,1.25*i),(.16,.34,.21),"steel")
        m.block((s*1.13,2.06,0),(.22,.097,7.98),"alloy",top="zinc")
        m.block((0,2.69,s*4),(2.42,.11,.21),"rust",top="steel")
    log_stack(m,1.04,-3.86,3.86,(-2.5,2.5),"steel")
    m.block((0,2.49,0),(1.26,.12,1.06),"plank")
    colours(m,2.55,0)
    return m


def coach(kind, paint, bays):
    m = frame("Free"+kind)
    m.block((0,2.12,0),(2.46,2.2,8.14),paint,.09)
    m.hull([(3.19,2.65,8.34,.1,0,0),(3.32,2.65,8.34,.1,0,0),
            (3.55,1.81,8.22,.08,0,0)],"alloy",top="zinc")
    for s in SIDES:
        m.block((0,2.07,s*4.09),(.93,2.06,.12),"trim",front="cargo")
        m.block((0,2.57,s*4.16),(.62,.7,.04),"glass")
        m.block((s*1.23,1.98,0),(.04,.1,7.98),"yellow")
        m.block((s*1.24,2.09,-3.47),(.06,2.12,.86),"ochre")
        m.block((s*1.28,2.59,-3.47),(.04,.71,.62),"glass")
        m.block((s*1.31,.78,-3.47),(.26,.11,.94),"steel")
        m.block((s*1.3,1.97,-2.98),(.06,1.47,.055),"silver")
        d = m.detail
        for z in bays:
            m.block((s*1.24,2.57,z),(.053,.82,.77),"glass")
            m.block((s*1.27,2.75,z),(.035,.056,.79),"steel")
        m.block((s*1.27,3.16,0),(.09,.074,8.09),"steel")
        m.block((s*1.24,1.13,.46),(.07,.11,6.91),"trim",top="ochre")
        for z in bays:
            # Expose a narrow metal rim around the glass and painted panels.
            d.block((s*1.24,2.57,z),(.039,.91,.845),"zinc")
            d.block((s*1.24,1.56,z),(.041,.59,.84),"alloy")
            if kind != "Sleeper":
                d.block((s*1.26,1.56,z),(.025,.51,.76),paint)
        if kind == "Passenger":
            for z in (bays[1],bays[4]):
                d.block((s*1.27,2.88,z),(.028,.17,.76),"canvas")
        for z in (-3.84,-3.1):
            d.bar((s*1.19,.92,z),(s*1.36,.51,z),.066,.065,"rust")
            d.block((s*1.27,1.58,z),(.067,.16,.061),"steel")
        d.block((s*1.36,.51,-3.47),(.256,.075,.89),"alloy",top="steel")
        d.block((s*1.31,1.94,-3.2),(.115,.054,.21),"silver")
        for y in (1.25,2.68):
            d.block((s*1.26,y,-2.98),(.14,.073,.072),"steel")
        m.pipe((s*.94,1.79,4.04),(s*.94,1.79,4.18),.115,"coal",cap="red")
        if kind == "HospitalCar":
            m.block((s*1.26,2.22,.33),(.09,1.77,1.77),"aid")
            for z in bays:
                m.block((s*1.27,2.41,z),(.034,.49,.75),"frost")
        elif kind == "WorkshopCar":
            m.block((s*1.26,2.11,.36),(.11,2.1,3.08),"plank")
            m.block((s*1.32,3.13,.36),(.08,.11,4.7),"steel")
            m.block((s*1.32,1.1,.36),(.08,.1,3.22),"rust")
            for t in SIDES:
                edge=.36+t*1.46
                m.bar((s*1.33,1.14,.36),(s*1.33,3.08,edge),.09,.09,"yellow")
                m.block((s*1.32,2.1,edge),(.075,1.97,.095),"steel")
                d.pipe((s*1.31,3.08,edge),(s*1.41,3.08,edge),.104,"rust",cap="steel",n=8)
            d.tube([(s*1.31,1.78,.36),(s*1.45,1.84,.36),
                    (s*1.45,2.32,.36),(s*1.31,2.38,.36)],.035,"silver")
        elif kind == "Sleeper":
            for z in bays:
                m.block((s*.54,3.62,z),(.56,.19,.88),"roof",.08)
                m.block((s*1.26,1.57,z),(.05,.32,.73),"visor")
                d.block((s*.54,3.72,z),(.41,.04,.72),"vent")
                d.block((s*1.28,2.87,z),(.046,.21,.76),"canvas")
        elif kind == "CommandCar":
            m.rounded((s*1.24,1.67,.41),(.2,.97,2.37),"armor",.06)
            for z in (-.15,.97):
                m.block((s*1.34,1.69,z),(.068,.69,.9),"vent")
                d.block((s*1.39,1.69,z),(.04,.068,.97),"steel")
    if kind == "Passenger":
        m.block((0,3.65,.41),(1.31,.32,5.79),"glass",.09)
        m.hull([(3.79,1.52,5.96,.11,0,.41),(3.87,1.52,5.96,.11,0,.41),
                (3.98,1.03,5.86,.085,0,.41)],"alloy",top="steel")
        for z in (-1.62,-.62,.38,1.38,2.38):
            m.block((0,3.67,z),(1.36,.29,.09),"alloy")
            m.detail.tube([(-.75,3.87,z),(-.51,3.984,z),(.51,3.984,z),(.75,3.87,z)],.025,"zinc")
        for z in (-1.12,.88,2.88):
            m.lathe((0,3.96,z),(0,4.17,z),[(0,.13),(.55,.105),(.6,.195),(.85,.19),(1,.12)],
                    "alloy",10,top="zinc")
    elif kind == "HospitalCar":
        m.block((0,3.57,.33),(1.8,.07,1.8),"aid")
        for z in (-1.59,2.26,3.19):
            m.lathe((0,3.51,z),(0,3.93,z),[(0,.33),(.24,.33),(.32,.21),(.64,.21),
                    (.68,.35),(.87,.35),(1,.23)],"cream",12,top="zinc")
    elif kind == "WorkshopCar":
        for z in (-1.47,-.43,.61,1.65):
            m.block((0,3.68,z),(1.56,.31,.81),"steel",.06,top="vent")
        m.pipe((0,3.53,3.12),(0,4.13,3.12),.18,"rust",n=8)
        m.pipe((0,4.12,3.12),(0,4.24,3.12),.31,"coal",tip=.16,n=8)
    elif kind == "CommandCar":
        m.block((0,3.78,.56),(1.76,.55,2.26),"armor",.17)
        m.block((0,3.97,.56),(1.8,.22,2.3),"visor",.18)
        m.block((0,4.12,.56),(1.94,.13,2.44),"alloy",.19)
        for s in SIDES:
            for z in (-.39,.22,.9,1.51):
                m.block((s*.9,3.97,z),(.078,.23,.064),"alloy")
            m.pipe((s*.61,3.51,2.89),(s*.61,3.74,2.89),.139,"rust",cap="steel")
            m.pipe((s*.61,3.54,2.89),(s*.61,4.43,2.89),.047,"steel",n=6)
            m.block((s*.61,4.41,2.89),(.09,.08,1.54),"steel")
    colours(m,3.55,-3.18,1.29)
    return m


def models():
    yield bike()
    yield trolley()
    yield shunter()
    yield coach("Passenger","team",(-2.38,-1.43,-.48,.47,1.42,2.37,3.32))
    yield freight()
    yield coach("HospitalCar","cream",(-2.38,-1.43,2.37,3.32))
    yield coach("WorkshopCar","armor",(-2.38,2.66,3.54))
    yield coach("Sleeper","badge",(-1.78,-.11,1.56,3.23))
    yield coach("CommandCar","field",(-2.38,-1.43,2.37,3.32))
