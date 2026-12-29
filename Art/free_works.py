"""Free Towns municipal buildings and improvised yards. Entrances face -Z."""
from machines import SIDES
from mesh import rotation
from works import (broken_hall, broken_mast, broken_relay, broken_stores, casualty_bay, crushed_box,
                   drum, flysheet, generator, mast, site, skeleton, skin, stores, topple, torn_tent, worklight)


def yard(name):
    m,f = site("Free"+name)
    wreck = None if m.editor_only else m.fallen()
    m.gravel(.048,.3)
    if wreck:
        wreck.gravel(.048,.3)
    return m,f,wreck


def table(m,x,z):
    m.block((x,.843,z),(2.15,.09,.86),"plank",.035)
    for s in SIDES:
        a=x+s*.79
        for t in SIDES:
            m.bar((a,.04,z+t*.44),(a,.81,z-t*.32),.075,.085,"wood")
        m.block((x,.47,z+s*.78),(1.98,.09,.3),"wood")
        for t in SIDES:
            m.block((a,.245,z+t*.78),(.12,.42,.24),"plank")
    m.detail.block((x-.16,.897,z),(1.12,.019,.66),"cream",rot=rotation(0,7))
    for a in (-.9,.78):
        m.detail.pipe((x+a,.887,z-.21),(x+a,1.03,z-.21),.066,"silver",cap="coal",n=7)


def command():
    m,f,wreck=yard("Command")
    # Branik city bus. The council meets on the pavement beside the folding doors.
    x=4.117
    skeleton(f,x,1.419,2.379,5.177,2.485)
    m.rounded((x,.896,.35),(2.43,1.04,8.24),"olive",.13,cut=.23)
    m.rounded((x,1.965,.35),(2.4,1.19,8.19),"glass",.09,cut=.22)
    m.rounded((x,2.659,.35),(2.46,.35,8.28),"cream",.14,cut=.28)
    m.block((x,1.398,.35),(2.46,.146,8.25),"trim",.22)
    for s in SIDES:
        for z in (-2.34,2.88):
            m.pipe((x+s*.91,.532,z),(x+s*1.25,.532,z),.49,"tire",cap="coal",n=16)
            m.pipe((x+s*1.24,.532,z),(x+s*1.28,.532,z),.26,"steel",cap="alloy")
        for j in range(8):
            m.block((x+s*1.2,1.96,j*1.09-3.47),(.064,1.15,.088),"cream")
        m.block((x+s*.85,.877,-3.77),(.383,.174,.069),"lamp",.028)
        m.detail.bar((x+s*1.04,2.35,-3.52),(x+s*1.47,2.35,-3.89),.046,.052,"steel")
        m.detail.rounded((x+s*1.47,2.184,-3.89),(.156,.367,.092),"coal",.032)
    m.block((x,1.94,-3.74),(.089,1.17,.071),"cream")
    m.block((x,2.53,-3.794),(1.47,.284,.075),"serial")
    m.block((x,.55,-3.78),(2.32,.2,.18),"alloy",.065)
    for z in (-2.91,1.45):
        m.block((x-1.229,1.49,z),(.078,2.13,1.01),"trim")
        for s in SIDES:
            m.block((x-1.273,1.72,z+s*.237),(.028,1.43,.37),"visor")
        m.block((x-1.42,.207,z),(.47,.324,1.08),"pad")
    for z in (-1.4,2.78):
        m.rounded((x,2.933,z),(1.55,.28,1.51),"steel",.085,top="vent")
    skeleton(f,-.601,.461,5.181,6.439,3.394)
    for s in SIDES:
        for z in (-1.63,3.62):
            m.block((-.34+s*3.14,1.29,z),(.11,2.56,.11),"wood")
            m.bar((-.34+s*3.14,2.52,z),(-.34,3.39,z),.12,.12,"wood")
        m.block((-.34+s*1.57,3.01,1),(3.41,.092,5.51),"canvas",rot=rotation(0,0,-s*15.5))
        m.block((-.34+s*1.57,3.07,-.91),(3.42,.045,.62),"strap",rot=rotation(0,0,-s*15.5))
    m.block((-.34,3.464,1),(.16,.13,5.56),"web")
    table(m,-1.73,-2.74)
    table(m,1.03,-2.74)
    tower = (-4.656,2.691,6.916)
    mast(m,*tower)
    stores(m,-4.65,-.95,.79)
    generator(m,-4.37,-3.86)
    worklight(m,-3.48,5.49,-1.63)
    broken_mast(wreck,*tower)
    torn_tent(wreck,-.34,1,6.28,5.51,3.39,awning=True)
    for a in (-1.73,1.03):
        start=len(wreck.verts)
        table(wreck,a,-2.74)
        topple(wreck,start,(a,0,-2.74),(a,-3.16),rotation(96,a*7,0))
    generator(wreck,-4.37,-3.86)
    burnt_bus(wreck,x)
    return m


def burnt_bus(m,x):
    # The axles and skirt stay put. Above the belt line only the burnt hoops carry the roof.
    m.rounded((x,.657,.35),(2.43,1.02,8.24),"olive",.13,cut=.23)
    m.block((x,1.18,.35),(2.38,.12,8.21),"coal",.19)
    m.block((x,.39,-3.78),(2.32,.2,.18),"alloy",.065)
    for s in SIDES:
        for z in (-2.34,2.88):
            m.pipe((x+s*.91,.414,z),(x+s*1.25,.414,z),.41,"tire",cap="coal",n=12)
            m.pipe((x+s*1.24,.414,z),(x+s*1.28,.414,z),.26,"steel",cap="alloy")
        m.block((x+s*.85,.663,-3.77),(.383,.174,.069),"trim",.028)
        m.block((x+s*1.19,1.17,.35),(.082,.126,8.07),"trim")
    bows=[]
    for j,h in enumerate((2.24,2.18,1.46,1.31,1.54,1.87,2.19,2.27)):
        z=j*1.09-3.47
        bow=[]
        for s in SIDES:
            p=(x+1.18*s+(h-2.24)*.34,h+s*.09,z)
            m.bar((x+1.19*s,1.19,z),p,.071,.086,"cream" if j in (0,1,6,7) else "alloy")
            bow.append(p)
        m.bar(*bow,.128,.081,"steel")
        if bows and j!=4:
            skin(m,[bows[-1],bow],"coal" if j in (3,5) else "cream")
            for a,b in zip(bows[-1],bow):
                m.bar(a,b,.101,.145,"cream")
        bows.append(bow)
    m.block((x,2.33,2.85),(1.55,.28,1.51),"steel",.085,rotation(-6,0,4),top="vent")
    m.block((x-.19,1.59,-1.21),(1.55,.28,1.51),"alloy",.085,rotation(19,7,-4),top="vent")


def hall(m,x,z,w,d,wall):
    """Reclaimed hall with tall sash windows and a shallow folded roof."""
    front=z-d/2
    m.block((x,1.27,z),(w,2.54,d),wall,.055)
    m.block((x,.245,z),(w+.08,.42,d+.08),"crete")
    m.hull([(2.5,w+.22,d+.24,.04,x,z),(2.65,w+.22,d+.24,.04,x,z),
            (3.16,.26,d+.24,.04,x,z)],"roof","steel")
    for s in SIDES:
        a=x+s*w*.32
        m.block((a,1.52,front),(w*.23,1.19,.115),"glass")
        m.block((a,2.18,front-.083),(w*.27,.131,.22),"cream")
        m.detail.block((a,1.52,front-.072),(.069,1.21,.054),"cream")
        for j in range(3):
            b=z+(j-1)*d*.3
            m.block((x+s*w/2,1.52,b),(.108,1.19,d*.205),"glass")
            m.detail.block((x+s*(w/2+.058),1.52,b),(.043,1.22,.057),"cream")
    m.block((x,1.11,front-.04),(1.31,2.15,.114),"wood")
    m.block((x,1.68,front-.11),(.99,.61,.047),"visor")
    m.block((x,2.264,front-.115),(1.64,.155,.29),"steel")
    m.detail.block((x+.45,1.07,front-.12),(.16,.059,.076),"silver")


def barracks():
    m,f,_=yard("Barracks")
    for s in SIDES:
        x=s*2.942
        skeleton(f,x,.511,4.46,6.84,3.191)
        hall(m,x,.511,4.632,7.018,"rust")
        flysheet(m,x,-3,2.04,1.07,2.23,True)
        for j in range(3):
            m.block((x,3.34,j*1.73-1.16),(1.31,.47,1.34),"glass",.04)
            m.block((x,3.61,j*1.73-1.16),(1.55,.12,1.49),"steel",.04)
        drum(m,s*5.61,3.28)
    stores(m,0,3.45,.43)
    worklight(m,-.47,4.74,-3.67)
    return m


def bunkhouse():
    m,f=site("FreeBunkhouse")
    wreck=m.fallen()
    for part in (m,wreck):
        part.block((0,.15,0),(8.7,.35,5.7),"crete")
    for s in SIDES:
        skeleton(f,s*2.13,0,4,5.41,2.52)
    plan=(0,0,8.4,5.48,"cream")
    hall(m,*plan)
    broken_hall(wreck,*plan,.325)
    # Stove flue, drying line and blankets clipped under the eaves.
    m.pipe((-2.9,2.6,1.83),(-2.9,4.06,1.83),.157,"rust")
    m.pipe((-2.9,4.06,1.83),(-2.9,4.2,1.83),.29,"alloy",.12)
    m.bar((-3.87,1.88,-2.93),(-.88,1.88,-2.93),.027,.027,"rope")
    for j,tile in enumerate(("tarp","white","canvas","rust")):
        m.block((-3.49+j*.69,1.46,-2.93),(.57,.87,.048),tile,.018)
    for x in (-3.87,-.88):
        m.detail.block((x,1.88,-2.83),(.063,.068,.26),"steel")
    worklight(m,.88,4.07,-2.89)
    wreck.tube([(-2.9,1.79,1.83),(-2.87,2.57,1.79),(-2.31,2.73,1.71),(-1.53,2.16,1.65)],.157,"rust",8)
    wreck.pipe((-1.53,2.16,1.65),(-1.41,2.06,1.65),.29,"alloy",.12)
    wreck.tube([(-3.87,1.76,-2.86),(-2.11,.26,-2.91),(-.88,.073,-2.84)],.021,"rope")
    for i,tile in enumerate(("tarp","white","canvas","rust")):
        wreck.block((-3.49+i*.69,max(.35,1.11-.53*i),-2.87),(.57,.87 if i<2 else .34,.048),
                    tile,.018,rotation(9,0,-41))
    return m


def clinic():
    m,f,wreck=yard("Clinic")
    skeleton(f,-.71,.329,5.374,5.358,3.299)
    plan=(-.71,.329,5.544,5.533,"white")
    hall(m,*plan)
    broken_hall(wreck,*plan,.05)
    casualty_bay(wreck,3.19,(-1.84,.68),3.19,2.74)
    wreck.block((-.71,.85,.36),(2.32,.49,2.31),"trim",.126,rotation(14,8,-13))
    wreck.block((-.65,1.14,.41),(2.54,.131,2.54),"cream",.14,rotation(14,8,-13),top="aid")
    wreck.block((-.71,.23,-2.89),(3.74,.084,.88),"canvas",rot=rotation(-17,0,3))
    for a in (-2,.58):
        wreck.block((a,.34,-2.88),(1,.099,.42),"plank",rot=rotation(12,13*a,a*8))
    # A high glazed dispensary lantern and a shaded waiting bench.
    m.block((-.71,3.23,.36),(2.32,.69,2.31),"glass",.126)
    m.block((-.71,3.62,.36),(2.54,.131,2.54),"cream",.14,top="aid")
    m.block((-.71,2.69,-2.54),(.783,.783,.096),"aid")
    flysheet(m,-.71,-2.44,3.74,.88,2.19,True)
    for x in (-2, .58):
        m.block((x,.53,-2.84),(1,.099,.42),"plank")
        for s in SIDES:
            m.block((x+s*.36,.27,-2.84),(.11,.5,.35),"wood")
    for z in (-1.84,.68):
        m.block((3.19,.77,z),(.87,.13,1.98),"cream",.07,top="aid")
        m.rounded((3.19,.92,z+.734),(.74,.19,.41),"white",.075)
        for s in SIDES:
            x=3.19+s*.429
            m.pipe((x,.76,z-1.16),(x,.76,z+1.16),.041,"steel",n=6)
            for t in SIDES:
                m.bar((x,.04,z+t*.67),(x,.73,z-t*.65),.057,.049,"alloy")
    generator(m,3.19,2.74)
    worklight(m,-3.94,4.37,-2.74)
    return m


def depot():
    m,f,wreck=yard("Depot")
    # Old freight exchange with twin roller shutters and a shared loading canopy.
    for x in (-3.491,-.845):
        crushed_box(wreck,x,1.077,2.392,5.073,2.48,reverse=x< -2,shutter=True)
        skeleton(f,x,1.077,2.373,4.976,2.497)
        m.block((x,1.24,1.077),(2.392,2.48,5.073),"rib")
        m.block((x,1.17,-1.493),(2.14,2.31,.092),"vent")
        for j in range(6):
            m.block((x,2.24-j*.244,-1.56),(2.02,.23,.08),"steel")
        stores(m,x,-2.39,.76)
    m.block((-2.168,2.56,1.08),(5.42,.19,5.36),"roof",.06)
    m.block((-2.168,2.42,-2.04),(5.42,.137,1.44),"roof",rot=rotation(-8))
    for x in (-4.71,.36):
        m.bar((x,1.59,-1.46),(x,2.31,-2.64),.093,.093,"alloy")
    for j in range(3):
        m.block((2.67,.31+j*.51,1.48),(3.78-j*.49,.53,3.72-j*.56),"tarp",.23)
    for s in SIDES:
        m.block((2.67+s*.87,1.592,1.48),(.115,.046,2.66),"rope")
        stores(m,2.23,-1.87+s*.79,.82)
        drum(m,4.33,-1.91+s*.36)
    worklight(m,3.24,3.95,3.41)
    broken_stores(wreck,True)
    return m


def relay():
    m,f,wreck=yard("Relay")
    skeleton(f,-1.374,.239,2.379,3.427,2.448)
    mast(f,1.437,.456,3.346,partial=True)
    tower = (1.437,.456,8.893)
    mast(m,*tower)
    broken_relay(wreck,*tower,1.39,-1.69)
    wreck.block((-1.374,.55,.239),(2.42,1.1,3.53),"rust",.17,top="coal")
    for s in SIDES:
        for j in range(4):
            z=j*1.03-1.31
            wreck.bar((-1.374+s*1.19,1.08,z),(-1.29+s*1.14,1.35+j*.211,z+.14),.09,.09,"cream")
    wreck.rounded((-1.32,1.66,.239),(2.77,.22,3.92),"cream",.101,rotation(-12,0,-4),cut=.32)
    wreck.lathe((-1.39,1.32,-.38),(-1.15,1.93,-.82),
                [(0,.16),(.47,.78),(.89,1.12),(.96,1.11),(.58,.74),(.19,.09)],"cream",20)
    wreck.pipe((-1.36,1.49,-.49),(-1.07,2.21,-1.06),.056,"steel",cap="coal")
    m.block((1.437,.17,.456),(1.942,.337,1.948),"crete",.187)
    # Tram dispatch booth with wraparound windows and a salvaged dish.
    m.block((-1.374,.64,.239),(2.42,1.28,3.53),"rust",.17)
    m.block((-1.374,1.84,.239),(2.38,1.17,3.48),"glass",.17)
    m.rounded((-1.374,2.49,.239),(2.77,.25,3.92),"cream",.104,cut=.32)
    for s in SIDES:
        for j in range(4):
            m.block((-1.374+s*1.19,1.82,j*1.03-1.31),(.09,1.2,.09),"cream")
    m.block((-1.374,1.11,-1.54),(.97,2.16,.11),"wood")
    m.block((-1.374,1.65,-1.61),(.76,.89,.054),"glass")
    m.pipe((-1.37,2.61,.61),(-1.37,3.29,.61),.134,"alloy")
    m.lathe((-1.37,3.24,.61),(-1.37,3.73,-.04),
            [(0,.16),(.47,.78),(.89,1.12),(.96,1.11),(.58,.74),(.19,.09)],"cream",20)
    m.pipe((-1.37,3.37,.45),(-1.37,4.07,-.49),.056,"steel",cap="coal")
    generator(m,1.39,-1.69)
    worklight(m,-2.63,4.4,-1.62)
    return m


def watchtower():
    m,f=site("FreeWatchtower")
    # Repurposed mill lookout. Keep the original 4.60 m landing.
    for p in (m,f):
        for s in SIDES:
            for t in SIDES:
                p.bar((s*1.29,0,t*1.29),(s*.91,4.47,t*.91),.141,.141,"alloy")
                p.block((s*1.29,.18,t*1.29),(.37,.36,.37),"crete")
            for y,r in ((.21,1.27),(2.32,1.09)):
                b=r-.18
                p.bar((s*r,y,r),(s*b,y+2.11,-b),.095,.101,"rust")
                p.bar((r,y,s*r),(-b,y+2.11,s*b),.095,.101,"rust")
                p.block((s*b,y+2.11,0),(.14,.16,2*b+.14),"steel")
                p.block((0,y+2.11,s*b),(2*b+.14,.16,.14),"steel")
        p.block((0,4.5,0),(2.74,.2,2.74),"plank",.1)
    for s in SIDES:
        for t in SIDES:
            m.block((s*1.13,5.69,t*1.13),(.11,2.22,.11),"wood")
        m.block((s*1.17,5.06,0),(.126,.94,2.37),"rib")
        m.block((s*.797,5.06,-1.17),(.79,.94,.12),"rib")
        m.block((s*.31,2.71,-1.415),(.065,5.42,.079),"steel")
    for j in range(16):
        m.block((0,.28+j*.283,-1.428),(.65,.057,.074),"steel")
    m.block((0,5.06,1.17),(2.38,.94,.12),"rib")
    m.block((0,6.76,0),(2.98,.16,2.98),"rust",.14,rotation(-4))
    m.detail.block((.91,6.33,-1.18),(.37,.26,.24),"alloy",.035,front="lamp")
    worklight(m,-1.13,7.98,1.13)
    return m


def motor_pool():
    m,f,_=yard("MotorPool")
    # Open tram repair shed, travelling hoist and two inspection pits.
    for s in SIDES:
        x=s*2.71
        m.block((x,.068,0),(4.99,.079,9.6),"crete",.11)
        m.block((x,.112,-.41),(1.03,.025,5.14),"night")
        for t in SIDES:
            m.block((x+t*.59,.13,-.41),(.14,.06,5.16),"hazard")
        for p in (m,f):
            for z in (-1.64,1.37,4.38):
                a=s*5.31
                p.block((a,2.12,z),(.26,4.24,.26),"rust")
                p.bar((a,3.03,z),(s*4.12,4.16,z),.16,.19,"steel")
                p.bar((a,4.16,z),(0,5.17,z),.17,.24,"alloy")
            p.block((s*5.31,4.13,1.37),(.28,.24,6.27),"steel")
        m.block((x,4.78,1.37),(5.61,.139,6.51),"roof",rot=rotation(0,0,-s*10.77))
        m.block((s*5.32,1.34,2.86),(.16,2.58,3.04),"rib")
        stores(m,s*3.51,3.39,.91)
        for j in range(4):
            m.pipe((s*6.14,.05+j*.27,-2.56),(s*6.14,.31+j*.27,-2.56),.53,"tire",cap="coal",n=14)
    m.block((0,2.07,4.39),(10.62,4.14,.14),"rib")
    m.block((0,4.06,-1.66),(10.98,.44,.32),"steel")
    m.block((-2.34,3.76,-1.66),(1.07,.47,.62),"hazard")
    for s in SIDES:
        m.pipe((-2.34+s*.27,3.54,-1.66),(-2.34+s*.08,2.36,-1.66),.032,"coal",n=6)
    m.detail.tube([(-2.34,2.37,-1.66),(-2.34,2.13,-1.66),(-2.18,2.09,-1.66),
                   (-2.11,2.22,-1.66)],.054,"steel",7)
    generator(m,4.77,-3.96)
    worklight(m,-5.31,5.72,-1.64)
    return m


def models():
    for build in (command,barracks,bunkhouse,clinic,depot,relay,watchtower,motor_pool):
        yield build()
