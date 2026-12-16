"""Two flat-roofed premises on the commercial street."""
from math import pi, sin, cos

from district import box
from interior import UPPER


def piers(m, p, damaged, upstairs):
    bottom, top = (p.split,p.top) if upstairs else (.025,p.split)
    post = p.name == "PostOffice"
    pier, cap = ("cream", "crete") if post else ("brick", "steel")
    for side in (-1, 1):
        for end in (-1, 1):
            if damaged and side > 0 and end < 0:
                continue
            x, z = side*(p.x-.117), end*(p.z-.117)
            m.block((x,(top+bottom)/2,z),(.39,top-bottom,.39),pier)
            m.block((x,top-.22,z),(.477,.19,.477),cap)
            if not upstairs:
                m.block((x,bottom+.174,z),(.45,.348,.45),cap)
        loss = 1.64 if damaged and side < 0 else 0
        m.block((-loss/2,top-.089,side*p.z),(2*p.x+.23-loss,.172,.23),cap)
        m.block((-side*p.x,top-.089,loss/2),(.23,.172,2*p.z-loss),cap)
        if post:
            m.block((side*.893,(top+bottom)/2,-p.z),(.25,top-bottom,.315),pier)
            m.block((side*.893,top-.236,-p.z-.107),(.34,.122,.285),cap)
        else:
            m.block((side*p.x,(top+bottom)/2,0),(.225,top-bottom,.31),pier)


def trim(m,p,damaged):
    piers(m,p,damaged,False)
    z = -p.z
    if p.name == "PostOffice":
        # Fan-shaped copper hood and a freestanding pillar box.
        m.hull([(2.51,2.21,.93,.11,0,z-.42),(2.63,2.27,.99,.13,0,z-.42),
                (2.82,1.65,.45,.07,0,z-.2)],"trim",top="zinc")
        for s in (-1,1):
            m.bar((s*.89,2.06,z-.1),(s*.89,2.53,z-.78),.073,.071,"steel")
        x, a = -p.x+.54,z-.54
        for lo, hi, radius, tile in ((-.15,.18,.235,"night"),(.18,1.21,.192,"red"),
                                      (1.21,1.29,.233,"red"),(1.29,1.34,.18,"steel")):
            m.pipe((x,lo,a),(x,hi,a),radius,tile,n=12)
        m.block((x,.99,a-.182),(.264,.081,.036),"night")
        m.block((x,.664,a-.185),(.177,.241,.023),"cream")
    else:
        # Cantilevered dispatch hoist with a pulley and suspended hook.
        m.block((0,2.665,z-.433),(2.4,.112,.99),"cargo")
        m.block((0,2.893,z-.655),(.142,.177,1.62),"steel")
        for side in (-1,1):
            m.bar((side*1.127,2.955,z),(side*1.127,2.68,z-.916),.061,.07,"rust")
        m.pipe((-.105,2.805,z-1.39),(.105,2.805,z-1.39),.157,"rust",cap="alloy")
        m.pipe((0,2.83,z-1.52),(0,2.41,z-1.52),.022,"steel",n=6)
        m.tube([(0,2.42,z-1.52),(-.05,2.34,z-1.52),(.04,2.3,z-1.52),
                (.09,2.37,z-1.52)],.027,"rust",n=6)


def upper(m,p,damaged):
    piers(m,p,damaged,True)
    if p.name == "PostOffice":
        # Fluted centre bay with a carved, enamelled envelope.
        for i in range(-3,4):
            m.block((i*.19,4.4,-p.z-.034),(.062,2.48,.103),"crete")
        m.block((0,4.56,-p.z-.133),(1.49,1.057,.17),"cream")
        m.block((0,4.56,-p.z-.238),(1.233,.768,.062),"red")
        for side in (-1,1):
            m.bar((side*.59,4.896,-p.z-.286),(0,4.465,-p.z-.286),.058,.047,"cream")
            m.bar((side*.59,4.216,-p.z-.282),(side*.14,4.556,-p.z-.282),.045,.042,"cream")
    else:
        # Glazed loading doors and their iron balcony.
        m.block((0,4.232,-p.z-.064),(1.691,1.97,.123),"timber")
        for side in (-1,1):
            m.block((side*.41,4.543,-p.z-.136),(.674,.923,.037),"glass")
            m.block((side*.41,4.54,-p.z-.166),(.711,.063,.042),"wood")
        m.block((0,3.22,-p.z-.33),(2.02,.135,.84),"steel")
        for i in range(-4,5):
            m.block((i*.236,3.714,-p.z-.71),(.037,.947,.037),"steel")
        m.block((0,4.187,-p.z-.71),(1.99,.06,.056),"rust")
        for side in (-1,1):
            m.block((side*.945,4.187,-p.z-.354),(.056,.06,.715),"steel")


def roof(m,p,damaged):
    y = p.deck
    if p.name == "PostOffice":
        # Telegraph crossarms on porcelain insulators. Keep the hatch and
        # paths to all four parapets clear, even with a watch on the roof.
        x,z = 1.95,1.77
        m.block((x,y+.224,z),(.68,.448,.68),"crete",.058)
        top = 7.087 if damaged else p.height
        m.pipe((x,y+.36,z),(x,top,z),.109,"log",tip=.069,n=8)
        if not damaged:
            for h in (7.92,8.401):
                m.block((x,h,z),(1.39,.092,.116),"wood")
                for a in (-.556,-.263,.263,.556):
                    m.pipe((x+a,h,z),(x+a,h+.185,z),.062,"cream",cap="trim",n=7)
        for side in (-1,1):
            m.block((side*(p.x-.146),6.536,p.z-.146),(.55,1.032,.55),"cream")
            m.block((side*(p.x-.146),7.057,p.z-.146),(.612,.101,.612),"crete")
    else:
        # Offset flue and a riveted ventilation cowl.
        x,z = p.flue["x"],p.flue["y"]
        top = 7.14 if damaged else p.height-.147/2
        m.hull([(y,.742,.742,.049,x,z),(top,.548,.548,.033,x,z)],"brick")
        m.block((x,top,z),(.71,.147,.71),"crete",top="night")
        m.pipe((1.486,y,1.654),(1.486,6.859,1.654),.316,"zinc")
        m.pipe((1.486,6.86,1.654),(1.486,7.072,1.654),.49,"steel",tip=.183,n=12)
        m.pipe((1.486,6.643,1.654),(1.486,6.806,1.654),.321,"vent")


def detail(m,p):
    for s in (-1,1):
        x,z = s*1.112,-p.z-.15
        m.block((x,2.25,z),(.127,.083,.29),"steel")
        m.pipe((x,2.017,z-.116),(x,2.23,z-.116),.092,"lamp",n=6)
        m.pipe((x,2.198,z-.116),(x,2.294,z-.116),.147,"steel",tip=.053,n=6)


def furnish(m,p,level):
    y = UPPER if level else p.floor
    mid, thickness = y+.867, .105
    counter = mid+thickness/2
    for side in (-1,1):
        x = side*1.292
        box(m,(x-.323,y,-.9925),(x+.323,mid-thickness/2,.9925),"timber")
        m.block((x,mid,0),(.771,thickness,2.101),"wood")
        if p.name == "PostOffice":
            spacing, board = .21, .047
            for i in range(4):
                m.block((x,counter+board/2+i*spacing,.365),(.681,board,1.156),"plank")
            for i in range(5):
                z = -.192+i*.278
                box(m,(x-.323,counter+board,z-.0195),(x+.323,counter+3*spacing,z+.0195),"timber")
            for i in range(3):
                m.block((x,counter+(i+.5)*.129,-.673),(.436-i*.052,.129,.29),
                        ("crate","cream","canvas")[(i+level)%3])
        elif level:
            radius = .187
            axis = counter+radius
            for i in range(5):
                a = (i-2)*.387
                m.pipe((x-.31,axis,a),(x+.31,axis,a),radius,"cream",cap="plaster")
                m.pipe((x-.323,axis,a),(x+.323,axis,a),.057,"log")
        else:
            radius = .274
            axis = counter+radius
            for a in (-.69,-.12):
                m.pipe((x-.294,axis,a),(x+.294,axis,a),radius,"steel",cap="alloy",n=12)
            m.block((x,counter+.112/2,.615),(.54,.112,.65),"cream")
            hub = x+side*.334
            for i in range(8):
                angle = i*pi/4
                m.bar((hub,axis,-.69),(hub,axis+radius*cos(angle),-.69+radius*sin(angle)),
                      .046,.048,"rust")
            m.pipe((hub-.044,axis,-.69),(hub+.044,axis,-.69),.084,"alloy")
