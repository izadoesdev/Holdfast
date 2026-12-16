"""Free Towns road fleet. Front is -Z, dimensions in metres."""
from math import cos, sin, pi

from free_light import chassis as support_chassis, stripes
from machines import FieldModel, SIDES, breach, debris, lights, wheels


def chassis(name, w, end, r, stations, paint, belt, back):
    """Leave the wheel wells open below the continuous shoulder of the body."""
    m = FieldModel("Free"+name)
    width = .72*r
    wheels(m, stations, w-width*.43, r, width)
    m.rounded((0,r*1.25,0),(2*w-2*width-.12,r,2*end-.18),"coal",.06)
    deck = r*2.17
    m.rounded((0,(deck+belt)/2,(back-end)/2),(2*w,belt-deck,end+back),paint,.055,cut=.115)
    left = -end+.05
    for z in stations:
        right = z-r*1.12
        if right > left:
            m.rounded((0,1.5*r,(left+right)/2),(2*w-.04,1.4*r,right-left),paint,.055)
            for s in SIDES:
                m.block((s*(w-.021),r*.94,(left+right)/2),(.054,r*.26,right-left),"rim",.018)
        left = z+r*1.12
        for s in SIDES:
            x = s*(w-.015)
            m.tube([(x,r+1.11*r*sin(i*pi/10),z+1.11*r*cos(i*pi/10))
                    for i in range(11)],.055,"rubber",6)
            m.block((s*(w-width/2),r*.72,z+r*1.13),(width,.92*r,.045),"rubber")
    if end-.05 > left:
        m.rounded((0,1.5*r,(left+end-.05)/2),(2*w-.04,1.4*r,end-.05-left),paint,.045)
    for s in SIDES:
        m.rounded((0,1.24*r,s*end),(2*w,.52*r,.17),"alloy",.045)
        m.block((0,1.27*r,s*(end+.09)),(.46,.12,.018),"cream")
        m.rounded((s*w*.72,belt-.115,-end),(.41,.125,.065),"lamp",.024)
        m.block((s*w*.72,1.62*r,end-.036),(.26,.13,.045),"red")
        m.block((s*w*.72,1.76*r+.045,end-.036),(.26,.05,.045),"amber")
    m.rounded((0,belt-.19,-end),(w*.92,.27,.06),"grille",.025)
    for i in range(3):
        m.detail.block((0,belt-.27+i*.08,-end-.034),(w*.86,.015,.014),"silver")
    return m


def cabin(m, w, front, back, belt, roof, rake, tail, paint, panes, stripe, entry=None):
    a, b = front+rake, back-tail
    coach = entry is not None
    m.hull([(belt-.025,2*w-.09,back-front,.115,0,(front+back)/2),
            (roof,2*w-.31,b-a,.105,0,(a+b)/2)],"glass")
    if coach:
        # A pressed crown, with a deep brow above the destination board.
        m.hull([(roof-.224,2*w-.23,b-a+.076,.15,0,(a+b)/2),
                (roof-.061,2*w-.109,b-a+.184,.18,0,(a+b)/2),
                (roof+.052,2*w-.47,b-a-.061,.19,0,(a+b)/2)],paint)
        m.bar((0,belt,front),(0,roof,a),.071,.077,stripe)
        side, bay = entry
        coach_door(m,w,side,a+(bay+.5)*(b-a)/panes,belt,roof)
    else:
        m.rounded((0,roof,(a+b)/2),(2*w-.2,.105,b-a+.105),paint,.045,cut=.125)
    door = min(.94,(b-a)/panes)
    for s in SIDES:
        for z,t in ((front+.065,a+.065),(back-.065,b-.065)):
            m.bar((s*(w-.076),belt,z),(s*(w-.18),roof,t),.14,.155,paint)
        for i in range(1,panes):
            z = a+i*(b-a)/panes
            m.bar((s*(w-.04),belt,z),(s*(w-.15),roof,z),.06,.083,"coal")
        m.block((s*w,belt-.21,(front+back)/2),(.025,.105,back-front-.13),stripe)
        if coach:
            # Sliding top lights, gutter and split mirrors on long brackets.
            m.block((s*(w-.12),roof-.479,(a+b)/2),(.045,.052,b-a-.19),"alloy")
            m.block((s*(w-.067),roof-.074,(a+b)/2),(.073,.062,b-a-.16),"steel")
            x=s*(w+.14)
            m.tube([(s*(w-.155),roof-.157,a+.15),(x,roof-.195,a-.1),
                    (x,belt+.53,a-.1),(s*(w-.111),belt+.46,a+.15)],.029,"alloy")
            m.rounded((x,belt+.659,a-.1),(.18,.427,.121),"trim",.042)
            for dy,h in ((.049,.247),(-.14,.088)):
                m.detail.block((x,belt+.659+dy,a-.038),(.144,h,.022),"silver")
            m.detail.bar((s*.19,belt+.092,front),(s*.841,belt+.35,front+.041),.031,.041,"rubber")
            stripes(m,(s*(w+.014),belt-.21,a+door*.46),.51,.266,-90*s)
            continue
        for i in range(min(panes,2)):
            z = a+(i+1)*(b-a)/panes
            m.detail.block((s*w,belt-.092,z-.15),(.042,.04,.17),"silver")
        m.bar((s*(w-.08),belt+.08,front+.24),(s*(w+.14),belt+.17,front+.26),.045,.055,"coal")
        m.rounded((s*(w+.14),belt+.19,front+.26),(.155,.145,.105),"trim",.03)
        m.detail.block((s*(w+.14),belt+.19,front+.315),(.125,.11,.012),"silver")
        z = a+door*.46
        m.block((s*(w+.017),belt-.21,z),(.026,.24,.43),"team")
        for j in (-1,0,1):
            m.block((s*(w+.034),belt-.21,z+j*.108),(.015,.158,.055),"white")
        slope = rake/(roof-belt+.025)
        m.detail.bar((s*.39,belt+.016,front+.041*slope-.008),
                     (s*.39+.33,belt+.095,front+.12*slope-.008),
                     .021,.026,"rubber")
    # A second hand-painted mark stays visible from overhead.
    if coach:
        stripes(m,(0,roof+.064,a+.45),.94,.59)
        return
    m.block((0,roof+.055,a+.31),(.66,.017,.4),"team")
    for i in (-1,0,1):
        m.block((i*.17,roof+.068,a+.31),(.09,.014,.27),"white")


def coach_door(m, w, s, mid, belt, roof):
    for z in (mid-.24,mid+.24):
        m.block((s*w,(belt+.68)/2,z),(.092,belt-.68,.47),"trim")
        m.bar((s*(w-.031),belt,z),(s*(w-.121),roof-.12,z),.097,.47,"trim")
        m.bar((s*(w+.018),belt+.04,z),(s*(w-.067),roof-.26,z),.041,.362,"visor")
        m.detail.pipe((s*(w+.052),.972,z),(s*(w+.039),belt,z),.025,"team")
    for x,y in ((w,.641),(w+.061,.387)):
        m.block((s*x,y,mid),(.299,.089,1.023),"steel",.027,top="vent")
    for z in (mid-.45,mid+.45):
        m.block((s*(w-.068),.521,z),(.102,.304,.068),"alloy")


def rack(m, roof, start, stop, x=.61):
    for s in SIDES:
        m.pipe((s*x,roof+.14,start),(s*x,roof+.14,stop),.034,"alloy",n=8)
        for z in (start,stop):
            m.block((s*x,roof+.09,z),(.084,.11,.11),"rubber")
    for z in (start,stop):
        m.block((0,roof+.15,z),(2*x+.18,.052,.073),"silver")


def cars():
    for name,w,end,r,axle,belt,roof,front,rake,tail,paint,stripe in (
        ("ScoutCar",.91,2.04,.381,1.29,1.16,1.81,-.89,.32,.11,"olive","cream"),
        ("Rally",.92,2.12,.329,1.31,.99,1.39,-1.28,.74,.66,"red","white"),
        ("Estate",.915,2.41,.324,1.43,1.01,1.48,-1.35,.71,.28,"steel","cream"),
        ("Funeral",.975,2.81,.35,1.65,1.07,1.79,-1.22,.61,.08,"night","silver")):
        m = chassis(name,w,end,r,(-axle,axle),paint,belt,end)
        cabin(m,w,front,end-.1,belt,roof,rake,tail,paint,2 if name=="ScoutCar" else 3,stripe)
        if name=="ScoutCar":
            m.lathe((0,1.02,1.97),(0,1.02,2.29),[(0,.32),(.15,.38),(.87,.38),(1,.32)],"tire",20)
            m.pipe((0,1.02,2.28),(0,1.02,2.32),.208,"steel",cap="rim")
            rack(m,roof,.08,1.52)
            m.rounded((-.18,2.122,.8),(.9,.29,1.51),"tarp",.105)
            for z in (.32,1.27):
                m.block((-.18,2.13,z),(.914,.295,.054),"web")
        elif name=="Rally":
            for s in SIDES:
                m.block((s*.18,1,-1.685),(.16,.03,.71),"white")
                m.bar((s*.56,1,1.88),(s*.56,1.315,1.99),.054,.11,"coal")
                m.pipe((s*.74,.83,2.07),(s*.74,.83,2.21),.069,"silver",cap="night")
            m.rounded((0,1.335,1.985),(1.87,.07,.25),"coal",.027)
            m.rounded((0,1.455,.38),(.62,.11,.41),"red",.045,side={(1,0):"vent"})
            for i in range(4):
                m.pipe(((i-1.5)*.21,.72,-2.12),((i-1.5)*.21,.72,-2.255),.101,"rim",cap="lamp")
        elif name=="Estate":
            rack(m,roof,.12,1.77)
            m.hull([(1.647,.72,1.84,.15,0,.94),(1.77,.92,2,.22,0,.94),
                    (1.98,.68,1.46,.18,0,1.04)],"cream")
            m.rounded((0,1.76,.94),(.935,.046,2.015),"trim",.02,cut=.22)
        else:
            for s in SIDES:
                m.bar((s*.91,1.11,1.48),(s*.807,1.74,1.48),.065,2.12,"coal")
                for i in range(14):
                    z = .52+i*.145
                    m.detail.bar((s*.941,1.11,z),(s*.836,1.745,z),.025,.042,"alloy")
                m.bar((s*.903,1.295,1.1),(s*.851,1.59,1.82),.049,.048,"silver")
                m.block((s*.78,1.85,1.26),(.048,.055,2.64),"silver")
        yield m


def trucks():
    for name,w,end,r,axles,back,roof,paint,stripe in (
        ("Timber",.96,2.64,.395,(-1.64,1.53),.25,1.87,"tarp","amber"),
        ("HeavyPickup",1.09,3.03,.445,(-1.92,1.79),.84,2.06,"rust","cream"),
        ("Milk",1.15,3.46,.46,(-2.13,2.09),-1.02,2.52,"white","olive"),
        ("Logger",1.24,4.63,.52,(-3.29,1.87,3.12),-2.23,2.91,"red","cream"),
        ("Recovery",1.16,3.77,.48,(-2.54,2.19),-1.39,2.62,"team","red")):
        pickup = back>0
        belt = r*3.12
        front = -end+(1.36 if pickup else .26)
        m = chassis(name,w,end,r,axles,paint,belt,back)
        cabin(m,w,front,back-.08,belt,roof,.47 if pickup else .21,.06,paint,2 if pickup else 1,stripe)
        floor = r*2.17+.105
        mid = (end+back)/2
        length = end-back
        m.block((0,floor-.06,mid),(2*w,.12,length),"plank" if pickup else "alloy",.04)
        for s in SIDES:
            m.block((s*(w-.13),floor-.132,mid),(.23,.035,length),"rim")
            for i in range(5):
                m.detail.block((s*w,floor-.061,back+length*(i+.5)/5),(.019,.065,.22),"cream")
        if pickup:
            for s in SIDES:
                m.rounded((s*(w-.079),floor+.195,mid),(.158,.42,length),paint,.039,top="rim")
                m.block((s*w,floor+.29,mid),(.018,.068,length-.14),stripe)
            m.rounded((0,floor+.195,end-.065),(2*w-.21,.42,.13),paint,.027)
            m.block((0,floor+.3,end),(.34,.081,.031),"coal")
            if name=="Timber":
                for z in (.49,2.24):
                    m.tube([(-.89,1.25,z),(-.89,1.96,z),(.89,1.96,z),(.89,1.25,z)],.046,"steel")
                for i in range(5):
                    x = -.6+i*.29
                    m.pipe((x,2.107,-.85+i*.08),(x,2.107,2.72-i*.09),.116,"log",.087,"rope",9)
                for z in (.49,2.24):
                    m.tube([(-.75,1.96,z),(-.75,2.21,z),(.71,2.21,z),(.71,1.96,z)],.032,"amber")
                m.rounded((-.32,1.19,.89),(.8,.51,.92),"crate",.048)
            else:
                for s in SIDES:
                    m.tube([(s*.91,1.48,1.83),(s*.91,2.14,1.05),(s*.91,1.38,.98)],.069,"silver")
                    m.rounded((s*1.08,.47,-.05),(.21,.105,2.5),"steel",.046)
                m.block((0,2.14,1.05),(1.9,.1,.12),"silver")
                m.rounded((0,1.373,1.28),(1.77,.57,.68),"steel",.053,top="silver")
                m.lathe((0,1.05,2.29),(0,1.39,2.29),[(0,.36),(.1,.44),(.9,.44),(1,.35)],"tire",20,top="rim")
        elif name=="Milk":
            y = floor+.96
            m.lathe((0,y,back+.055),(0,y,end),[(0,.59),(.04,.87),(.1,.976),(.9,.976),
                    (.96,.87),(1,.59)],"silver",24,top="white")
            for z in (-.43,1.26,2.85):
                m.pipe((0,y,z-.056),(0,y,z+.056),.995,"olive",n=24)
                m.pipe((0,y+.96,z),(0,y+1.105,z),.24,"steel",cap="white",n=12)
            for s in SIDES:
                m.block((s*.976,y,mid),(.041,.225,3.51),"white")
                m.block((s*.985,y+.044,mid),(.04,.063,3.52),"olive")
        elif name=="Logger":
            for z in (-1.81,1.14,4.09):
                m.block((0,floor+.066,z),(2.47,.15,.185),"steel")
                for s in SIDES:
                    m.block((s*1.138,floor+.875,z),(.118,1.75,.16),"hazard")
            for row in range(3):
                for i in range(4-row):
                    x = (i-(3-row)/2)*.525
                    y = floor+.4+row*.45
                    m.pipe((x,y,-2.08+.06*i),(x,y,4.69-.09*((i+row)%4)),.26,
                           ("log","wood","web")[i%3],.238,"plank",12)
            for z in (-.94,3.35):
                m.tube([(-1.13,floor,z),(-1.04,1.97,z),(-.49,2.78,z),
                        (.49,2.78,z),(1.04,1.97,z),(1.13,floor,z)],.04,"amber")
        else:
            for s in SIDES:
                m.rounded((s*.891,1.44,.58),(.52,.63,3.63),"team",.055,top="steel")
                for z in (-.75,.15,1.05,1.95):
                    m.block((s*1.151,1.45,z),(.026,.47,.84),"silver",.01)
                    m.block((s*1.17,1.57,z),(.025,.067,.19),"rim")
                m.bar((s*.54,1.16,-.8),(s*.135,2.42,2.95),.22,.26,"red")
                m.bar((s*.52,1.16,1.97),(s*.21,2.18,2.15),.12,.13,"steel")
            m.pipe((-.32,2.42,2.95),(.32,2.42,2.95),.178,"alloy",cap="silver")
            m.tube([(0,2.42,3.08),(0,1.59,3.08),(0,1.48,3.22),(0,1.62,3.35)],.043,"steel")
            m.rounded((0,2.751,-1.83),(1.59,.175,.29),"amber",.045)
        yield m


def vans():
    for name,w,end,r,axle,belt,roof,hood,paint,stripe,panes in (
        ("Transit",1.02,2.73,.36,1.66,1.18,2.12,.83,"cream","red",5),
        ("Postal",.92,2.28,.333,1.41,1.08,1.97,.92,"team","red",1),
        ("SchoolBus",1.18,4.39,.46,2.72,1.47,2.84,1.36,"amber","coal",7),
        ("SurveyVan",1.04,3.05,.392,1.86,1.27,2.54,.74,"white","olive",1)):
        front = hood-end
        if name=="SchoolBus":
            m = FieldModel("FreeSchoolBus")
            width = .72*r
            support_chassis(m,(-axle,axle),w-width*.43,r,width,w,-end,end,belt,
                            paint,(.91,1.07,end+.12))
            cabin(m,w,front,end-.08,belt,roof,.19,.064,paint,panes,stripe,entry=(1,1))
            # Raised engine cover between the two wing lamps.
            m.hull([(belt-.06,1.48,hood,.17,0,front-hood/2),
                    (belt+.142,1.24,hood-.19,.18,0,front-(hood-.19)/2)],paint)
            m.rounded((0,1.157,-end),(1.23,.721,.144),"steel",.06,side={(1,0):"grille"})
            m.rounded((0,.711,-end),(2*w+.07,.262,.229),"alloy",.055)
            lights(m,.895,1.239,-end)
            for s in SIDES:
                m.block((s*w,1.405,.64),(.043,.076,7.15),"coal")
                m.detail.block((s*.39,belt+.145,front-.64),(.265,.021,.414),"louver")
                for z in (-2.88,4.255):
                    for i,tile in enumerate(("red","amber")):
                        m.pipe((s*(.91-i*.19),2.72,z-.09),(s*(.91-i*.19),2.72,z+.09),.082,tile)
            m.rounded((0,2.73,-2.888),(1.3,.257,.124),"coal",.033)
            for z in (-.52,2.69):
                m.rounded((0,2.921,z),(.83,.095,.81),"cream",.034)
                m.detail.block((0,2.973,z),(.589,.025,.51),"vent")
            yield m
            continue
        m = chassis(name,w,end,r,(-axle,axle),paint,belt,end)
        back = front+1.62 if panes==1 else end-.08
        cabin(m,w,front,back,belt,roof,.48,.064,paint,panes,stripe)
        if panes==1:
            mid = (back+end)/2
            m.rounded((0,(belt+roof)/2,mid-.035),(2*w,roof-belt+.09,end-back+.07),paint,.093)
            m.block((0,(belt+roof)/2,end),(.023,roof-belt+.01,.019),"rim")
            for s in SIDES:
                m.block((s*w,belt-.21,mid),(.025,.105,end-back),stripe)
                m.block((s*w,belt+.24,mid),(.028,.17,end-back-.21),stripe)
                for y in (belt+.11,roof-.18):
                    m.detail.block((s*(w-.17),y,end),(.158,.055,.041),"steel")
            if name=="Postal":
                for s in SIDES:
                    x = s*(w+.018)
                    m.block((x,1.558,.91),(.023,.46,.84),"white")
                    for offset in SIDES:
                        m.bar((x+s*.016,1.755,.91+offset*.389),(x+s*.016,1.49,.91),.022,.035,"red")
                for x in (-.52,-.26,0,.26,.52):
                    m.block((x,2.024,.91),(.048,.03,2.38),"cream")
            else:
                rack(m,roof,-.36,2.51,.707)
                for s in SIDES:
                    m.pipe((s*.7,2.79,-.82),(s*.7,2.79,2.86),.096,"steel",cap="amber")
                m.block((0,2.71,.96),(1.16,.085,2.66),"alloy")
                m.lathe((0,2.75,.53),(0,3.35,.53),[(0,.34),(.22,.34),(.27,.13),(.57,.13),
                        (.64,.23),(.9,.23),(1,.185)],"silver",16,top="amber")
                m.pipe((0,3.145,.53),(0,3.26,.53),.235,"visor",n=16)
        elif name=="Transit":
            m.rounded((0,2.226,1.45),(1.37,.16,1.51),"white",.064)
            for i in range(7):
                m.detail.block((0,2.309,1.24+i*.11),(.89,.018,.047),"vent")
            m.block((1.044,1.07,.48),(.067,.046,1.97),"steel")
            m.block((1.025,.3,.19),(.275,.09,1.71),"rubber")
        yield m


def field_bus():
    """Branik command coach. The single rear axle sits at the hauler bogie's centre."""
    m = FieldModel("FreeFieldBus")
    support_chassis(m,(-2.736,2.2875),1.035,.57,.437,1.23,-4.145,4.086,1.56,
                    "olive",(.95,1,4.242))
    cabin(m,1.23,-4.145,4.059,1.56,3.04,.19,.064,"olive",8,"cream",entry=(-1,3))
    m.rounded((0,.837,-4.15),(2.47,.25,.23),"alloy",.041)
    m.rounded((0,1.214,-4.153),(1.193,.388,.082),"grille",.032)
    lights(m,.924,1.253,-4.145)
    m.rounded((0,2.844,-4.056),(1.41,.255,.173),"trim",.032,side={(1,0):"serial"})
    for s in SIDES:
        # Tied canvas shades on the last three window bays.
        m.bar((s*1.186,1.58,2.485),(s*1.079,2.96,2.485),.08,2.96,"tarp")
        for z in (1.056,2.011,2.966,3.921):
            m.bar((s*1.226,1.58,z),(s*1.119,2.96,z),.036,.055,"web")
        m.block((s*1.234,1.031,3.564),(.033,.419,.854),"louver")
        m.detail.block((s*.947,2.912,4.066),(.19,.065,.052),"red")
    # Stowed canvas awning over the folding door, clipped to the gutter.
    m.lathe((-1.21,3.062,-1.88),(-1.21,3.062,1.93),
            [(0,.103),(.04,.145),(.37,.129),(.69,.143),(.955,.149),(1,.094)],"canvasroll",12)
    for z in (-1.64,-.44,.76,1.71):
        m.pipe((-1.21,3.062,z-.043),(-1.21,3.062,z+.043),.155,"web",n=12)
        m.bar((-1.003,3.022,z),(-1.212,2.931,z),.066,.092,"alloy")
        m.detail.block((-1.356,3.062,z),(.031,.118,.122),"steel")
    for z in (-1.373,-.41,.553):
        m.rounded((1.237,.988,z),(.051,.524,.924),"alloy",.021)
        m.block((1.264,.988,z),(.026,.443,.845),"panel")
        m.detail.block((1.29,1.126,z),(.043,.058,.18),"rim")

    m.rounded((0,3.226,1.139),(1.62,.314,2.53),"cream",.085)
    for z in (.54,1.71):
        m.pipe((0,3.38,z),(0,3.41,z),.481,"grille",n=20)
        for i in range(-3,4):
            m.detail.block((0,3.416,z+i*.113),(.686,.017,.028),"alloy")
    m.lathe((0,3.078,-1.88),(0,3.615,-1.88),[(0,.53),(.37,.53),(.7,.44),
            (.93,.26),(1,.094)],"white",20)
    m.tube([(0,3.11,-1.39),(0,3.11,-.32),(.932,3.11,-.32),(.932,3.11,3.35)],.027,"coal")
    # The aerial folds forward along the clear strip beside the roof fans.
    m.rounded((.815,3.127,3.35),(.57,.156,.577),"alloy",.047)
    m.pipe((.932,3.166,3.35),(.932,3.316,3.35),.113,"rubber")
    m.pipe((.805,3.318,3.35),(1.059,3.318,3.35),.079,"steel",cap="alloy")
    mast=m.joint("Mast",(.932,3.318,3.35))
    mast.lathe(mast.pivot,(.932,3.673,3.35),
               [(0,.081),(.37,.102),(.72,.092),(1,.062)],"steel",10)
    mast.pipe((.932,3.493,3.35),(.932,3.569,3.35),.102,"team")
    mast.pipe(mast.pivot,(.932,4.236,3.35),.052,"alloy",.041,n=8)
    mast.pipe((.932,4.235,3.35),(.932,5.344,3.35),.033,"steel",.016,n=8)
    mast.pipe((.932,4.187,3.35),(.932,4.271,3.35),.055,"team",n=8)
    mast.pipe((.932,5.32,3.35),(.932,5.407,3.35),.031,"amber",n=8)
    debris(m,1.25,4.16)
    breach(m,(-.267,3.093,-.823),.671)
    return m


def models():
    yield from cars()
    yield from trucks()
    yield from vans()
    yield field_bus()
