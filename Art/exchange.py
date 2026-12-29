"""Street offices and the factory district."""
from math import atan2, degrees, pi, sin, cos

from district import canvas, salt_flue
from highstreet import upstairs_flat
from interior import UPPER
from landmarks import arch, jar, shade
from parish import cross_walls
from mesh import rotation


def pier(p,s,t):
    return s*(p.x-.117),t*(p.z-.117),.39


def piers(m, p, damaged, upstairs):
    bottom, top = (p.split,p.top) if upstairs else (.025,p.split if p.upper else p.top)
    post = p.name == "PostOffice"
    finish, cap = ("cream", "crete") if post else ("brick", "steel")
    if p.salt:
        finish,cap="plaster","lime"
    for side in (-1, 1):
        for end in (-1, 1):
            if damaged and side > 0 and end < 0:
                continue
            x,z,w = pier(p,side,end)
            m.block((x,(top+bottom)/2,z),(w,top-bottom,w),finish)
            m.block((x,top-.22,z),(.477,.19,.477),cap)
            if not upstairs:
                m.block((x,bottom+.174,z),(.45,.348,.45),cap)
        loss = (0,0) if not damaged or side > 0 else p.gap(top) if hasattr(p,"gap") else (2.52,)*2 if p.name=="SignalBox" else (1.64,)*2
        m.block((-loss[0]/2,top-.089,side*p.z),(2*p.x+.23-loss[0],.172,.23),cap)
        m.block((-side*p.x,top-.089,loss[1]/2),(.23,.172,2*p.z-loss[1]),cap)
        if post:
            # Paired end windows share a stone surround either side of the postal hall.
            if not damaged or side<0:
                a,b = p.front_bays[1:]
                base = UPPER if upstairs else p.floor
                h = (top+bottom)/2
                u = side*(a-.968)
                m.block((u,h,-p.z-.031),(.264,top-bottom,.201),finish)
                m.block((u,top-.239,-p.z-.063),(.389,.179,.257),cap)
                for bay in (a,b):
                    m.block((side*bay,base+2.194,-p.z-.093),(1.451,.157,.291),finish)
                    m.block((side*bay,base+2.178,-p.z-.172),(.242,.218,.165),cap)
                m.block((side*(a+b)/2,base+.747,-p.z-.056),(b-a+1.502,.109,.18),cap)
            m.block((side*.893,(top+bottom)/2,-p.z),(.25,top-bottom,.315),finish)
            m.block((side*.893,top-.236,-p.z-.107),(.34,.122,.285),cap)
        else:
            m.block((side*p.x,(top+bottom)/2,0),(.225,top-bottom,.31),finish)


def trim(m,p,damaged):
    piers(m,p,damaged,False)
    z = -p.z
    if p.name == "PostOffice":
        if p.salt:
            arch(m,0,2.425,z-.132,1.546,.412,"cream")
            # The blast below the front sill takes the mail slots with it.
            if damaged:
                return
            m.block((-1.879,.743,z-.118),(1.331,.687,.255),"timber")
            for i in range(4):
                for j in range(2):
                    m.block((-2.355+i*.316,.606+.287*j,z-.252),(.253,.195,.031),"night")
            return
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
    elif p.name in ("WorksOffice","SignalBox"):
        # A continuous sun visor with pressed steel brackets clear of the panes.
        loss = 2.48 if damaged and p.name=="SignalBox" else 0
        m.block((-loss/2,2.77,z-.47),(2*p.x+.38-loss,.107,1.08),"roof",rot=rotation(-6))
        for side in (-1,1):
            for dx in (.97,p.x-.15):
                if loss and side>0: continue
                m.bar((dx*side,2.46,z),(dx*side,2.7,z-.94),.055,.052,"trim")
        for h,tile in ((.41,"brick"),(1.19,"crete"),(2.94,"trim")):
            for side in (-1,1):
                if damaged and side>0: continue
                m.block((side*p.x,h,0),(.137,.103,2*p.z),tile)
    else:
        # Cantilevered dispatch hoist with a pulley and suspended hook. The first hit brings it down.
        if damaged:
            m.block((0,2.893,z-.23),(.142,.177,.77),"steel",rot=rotation(7))
            return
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
        if p.salt:
            # Painted seal and brush strokes in the blind bay, clear of both firing windows.
            z=-p.z-.154
            m.block((0,4.476,z+.086),(1.49,1.291,.154),"timber")
            m.block((0,4.476,z),(1.337,1.158,.051),"fabric")
            for s in (-1,1):
                m.block((0,4.68+s*.232,z-.036),(1.053,.045,.031),"cream")
                m.block((s*.504,4.68,z-.036),(.045,.447,.031),"cream")
                m.bar((s*.503,4.895,z-.039),(0,4.586,z-.039),.054,.039,"cream")
                m.bar((s*.501,4.46,z-.039),(s*.199,4.704,z-.039),.041,.039,"cream")
            m.block((0,4.203,z-.036),(1.04,.046,.031),"cream")
            for i,h in enumerate((.157,.097,.192,.061,.105,.211)):
                m.block((-.493+i*.196,4.204+h/2,z-.037),(.047,h,.034),"cream")
            for x in (-.345,-.229,.303):
                m.block((x,4.09,z-.037),(.06,.06,.039),"cream",rot=rotation(z=45))
            return
        # Fluted centre bay with a carved, enamelled envelope.
        for i in range(-3,4):
            m.block((i*.19,4.4,-p.z-.034),(.062,2.48,.103),"crete")
        m.block((0,4.56,-p.z-.133),(1.49,1.057,.17),"cream")
        m.block((0,4.56,-p.z-.238),(1.233,.768,.062),"red")
        for side in (-1,1):
            m.bar((side*.59,4.896,-p.z-.286),(0,4.465,-p.z-.286),.058,.047,"cream")
            m.bar((side*.59,4.216,-p.z-.282),(side*.14,4.556,-p.z-.282),.045,.042,"cream")
    elif p.name=="WorksOffice":
        for s in (-1,1):
            m.block((0,3.98,s*(p.z+.05)),(p.x*2,.15,.25),"crete")
            for i in range(-2,3):
                m.block((i*.31,4.76,s*(p.z+.09)),(.18,1.46,.24),"brick")
            for end in (-1,1):
                m.block((s*p.x,5.46,end*p.z*.54),(.51,.11,1.52),"trim")
    else:
        # Glazed loading doors and their iron balcony.
        m.block((0,4.232,-p.z-.064),(1.691,1.97,.123),"timber")
        for side in (-1,1):
            m.block((side*.41,4.543,-p.z-.136),(.674,.923,.037),"glass")
            m.block((side*.41,4.54,-p.z-.166),(.711,.063,.042),"wood")
        if damaged:
            m.block((-.61,3.16,-p.z-.29),(.79,.135,.76),"steel",rot=rotation(-9,0,-6))
            return
        m.block((0,3.22,-p.z-.33),(2.02,.135,.84),"steel")
        for i in range(-4,5):
            m.block((i*.236,3.714,-p.z-.71),(.037,.947,.037),"steel")
        m.block((0,4.187,-p.z-.71),(1.99,.06,.056),"rust")
        for side in (-1,1):
            m.block((side*.945,4.187,-p.z-.354),(.056,.06,.715),"steel")


def monitor(m,p,damaged):
    # A folded standing-seam roof, raised over the draughting room.
    y=p.top
    signal=p.name=="SignalBox"
    rise=.81
    for s in (-1,1):
        run=p.z+.43
        length=(run**2+rise**2)**.5
        angle=s*180/pi*atan2(rise,run)
        torn = signal and damaged and s<0
        pitch = rotation(angle)
        # The verge unzips at the standing seams. A few rafters still reach past the tin.
        step = (p.x+.31)/6
        def strip(x,width,depth,tile,h,thickness):
            m.block((x,y+rise*(1-depth/2)+h,s*run*depth/2),(width,thickness,length*depth),tile,rot=pitch)
        if torn:
            end = 2*step
            strip((end-p.x-.385)/2,end+p.x+.385,1,"roof",0,.17)
            for i,depth in enumerate((.53,.42,.29,.34),2):
                strip((i+.5)*step,step,depth,"roof",0,.17)
                strip(i*step,.126,depth+.16,"log",-.15,.17)
        else:
            strip(0,2*p.x+.77,1,"roof",0,.17)
        for i in range(-6,7):
            depth = (.53,.42,.29,.29,.34)[i-2] if torn and i>=2 else 1
            strip(i*step,.044,depth,"zinc",.102,.045)
        for side in (-1,1):
            if torn and side>0: continue
            m.bar((side*(p.x+.35),y-.09,s*run),(side*(p.x+.35),y+rise-.09,0),.14,.14,"wood")
        cut = 2.24 if signal and damaged and s>0 else 0
        m.hull([(y, .156,2*p.z-cut,.01,s*p.x,cut/2),(y+rise,.156,.09,.01,s*p.x,0)],p.wall)
    m.block((0,y+rise+.09,0),(2*p.x+.86,.098,.28),"zinc")
    if damaged: return
    if signal:
        # Railway semaphore, pivot boss, spectacle plate and its pull rod.
        x,z=-2.28,1.17
        m.pipe((x,y+.32,z),(x,p.height,z),.106,"cream",tip=.067,cap="steel")
        h=p.height-.46
        m.pipe((x,h,z-.17),(x,h,z+.19),.17,"steel")
        m.block((x+.59,h,z-.15),(1.54,.28,.086),"red")
        m.block((x+1.052,h,z-.15),(.216,.29,.098),"cream")
        m.pipe((x-.29,h,z-.197),(x-.29,h,z-.114),.208,"steel")
        m.pipe((x-.29,h,z-.211),(x-.29,h,z-.19),.128,"lamp")
        m.bar((x-.22,h-.14,z-.15),(x-.22,y+.53,z-.15),.026,.03,"steel")
    else:
        m.block((0,y+1.11,0),(4.94,1.36,1.48),"trim")
        for s in (-1,1):
            for i in range(-3,4):
                m.block((i*.687,y+1.32,s*.747),(.61,.712,.06),"glass")
            m.block((s*2.47,y+1.32,0),(.054,.71,1.19),"vent")
        m.block((0,p.height-.073,0),(5.38,.146,1.89),"zinc")


def press_yard(m,fine,p):
    # Paper reels on a low cradle, opposite a stack of strapped newspapers.
    # Keep both loads below the raised window sills and off the front step.
    z=-p.z-.62
    for s in (-1,1):
        x=s*2.08
        for u in (-.71,0,.71):
            m.block((x+u,.078,z),(.11,.18,1.04),"log")
        for j in range(6):
            m.block((x,.2,z+(j-2.5)*.181),(1.72,.083,.162),"plank")
        if s<0:
            for i in (-1,1):
                a=x+i*.409
                m.pipe((a,.63,z-.51),(a,.63,z+.51),.381,"rug" if p.salt else "bag",cap="cream",n=18)
                fine.pipe((a,.63,z-.52),(a,.63,z+.52),.106,"clay",cap="night",n=12)
                for v in (-.342,.342):
                    fine.pipe((a,.63,z+v),(a,.63,z+v+.034),.387,"trim",n=18)
        else:
            for i in range(3):
                a=x+(i-1)*.52
                n=(5,8,7)[i]
                m.block((a,.24+.048*n,z),(.471,.096*n,.78),"cream")
                for j in range(1,n):
                    fine.block((a,.24+.096*j,z),(.48,.012,.79),"crete")
                for u in (-.125,.125):
                    fine.block((a+u,.24+.048*n,z),(.023,.096*n+.01,.793),"timber" if p.salt else "web")
        # Side cabinets feed the extraction risers between the windows.
        x=s*(p.x+.245)
        m.block((x,.677,0),(.49,1.35,1.13),"steel",.06)
        fine.block((x+s*.248,.74,0),(.037,.82,.92),"vent")
        for j in range(7):
            fine.block((x+s*.283,.39+j*.115,0),(.128,.047,.956),"zinc",rot=rotation(z=-s*19))
        m.tube([(x,1.31,0),(x,2.58,0),(x-s*.183,2.76,0),(x-s*.32,2.76,0)],.179,"zinc",n=10)
        for h in (1.42,2.36):
            fine.pipe((x,h,0),(x,h+.073,0),.198,"rust")


def roof(m,p,damaged,fine=None):
    if p.name in ("SignalBox","WorksOffice"):
        return monitor(m,p,damaged)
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
        if p.salt and not damaged:
            # Service drop to the rear parapet, behind the watch position.
            for a in (-.556,-.263):
                m.tube([(x+a+(p.x-.146-x-a)*t,8.045-.938*t-.514*sin(pi*t),
                         z+(p.z-.146-z)*t+.17*a*t) for t in (0,.25,.5,.75,1)],.017,"trim",5)
            m.block((1.823,y+.26,-1.715),(1.293,.552,.782),"crate")
            for i in range(3):
                m.rounded((1.471+.369*i,y+.679,-1.716),(.35,.372,.733),"bag",.11)
    elif p.salt:
        # Steam pipe above the print tables. Hang the lengths clear of the stair and lookouts,
        # and of the two places where men come down a rope: 1.77 m out, .8 m to the front, half a metre round each.
        salt_flue(m,p.flue["x"],p.flue["y"],y,7.14 if damaged else p.height,iron=True)
        if damaged:
            return
        for x in (-2.731,-1.036):
            for z in (-2.321,-1.47):
                m.pipe((x,y,z),(x,y+1.846,z),.059,"log",n=7)
            m.bar((x,y+1.756,-2.419),(x,y+1.756,-1.372),.089,.089,"wood")
        for i in range(3):
            z=-2.262+.36*i
            m.pipe((-2.832,y+1.825,z),(-.944,y+1.825,z),.035,"timber",n=7)
            rows=[]
            for h,v in ((.54+.19*i,-.186),(1.38,-.072),(1.875,-.045),(1.875,.044),
                        (1.09,.11),(.66-.084*i,.172)):
                rows.append([(-2.629+.182*j,y+h+.019*cos(j*2+i),z+v+.032*sin(j*2+h))
                             for j in range(9)])
            canvas(m,rows,"rug")
        for i in range(4):
            jar(fine,1.185+.819*(i%2),y,-2.28+.61*(i//2),.875-i*.052,"clay" if i!=1 else "bag")
    elif p.name=="MachineShop":
        # Keep the stair hatch and the centre of each parapet open for lookouts.
        x,z=p.flue["x"],p.flue["y"]
        h=7.21 if damaged else p.height
        m.lathe((x,y,z),(x,h,z),[(0,.55),(.19,.55),(.21,.43),(.91,.325),(.93,.39),(1,.39)],"brick",14,top="night")
        if damaged: return
        for j in range(4):
            r=.438-j*.027
            m.pipe((x,y+.74+j*.62,z),(x,y+.81+j*.62,z),r,"steel",n=14)
        for i in range(2):
            u=-p.x+.65+i*.37
            m.tube([(u,y,1.39),(u,y+.84,1.39),(u,y+1.03,1.58),(u,y+1.03,2.17),
                    (u,y+.88,2.32),(u,y,2.32)],.129,"zinc" if i else "rust",n=9)
    else:
        # Offset flue and a riveted ventilation cowl.
        x,z = p.flue["x"],p.flue["y"]
        top = 7.14 if damaged else p.height-.147/2
        m.hull([(y,.742,.742,.049,x,z),(top,.548,.548,.033,x,z)],"brick")
        m.block((x,top,z),(.71,.147,.71),"crete",top="night")
        m.pipe((1.486,y,1.654),(1.486,6.859,1.654),.316,"zinc")
        m.pipe((1.486,6.86,1.654),(1.486,7.072,1.654),.49,"steel",tip=.183,n=12)
        m.pipe((1.486,6.643,1.654),(1.486,6.806,1.654),.321,"vent")
        if damaged: return
        # Two ink extractors on a common plinth, away from the parapet posts.
        x,z=-1.85,-1.69
        m.block((x,y+.16,z),(1.97,.32,1.25),"crete",.07)
        m.rounded((x,y+.617,z),(1.86,.68,1.12),"trim",.037)
        for s in (-1,1):
            a=x+s*.451
            m.pipe((a,y+.945,z),(a,y+1.106,z),.408,"zinc",cap="night",n=16)
            for j in range(7):
                t=2*pi*j/7
                fine.block((a+.194*cos(t),y+1.118,z+.194*sin(t)),(.337,.023,.129),
                           "alloy",rot=rotation(16,-degrees(t),0))
            fine.pipe((a,y+1.1,z),(a,y+1.18,z),.103,"steel",n=9)
            for j in range(-4,5):
                v=j*.083
                fine.block((a+v,y+1.195,z),(.019,.019,2*(.398**2-v*v)**.5),"steel")
        m.tube([(x,y+.647,z+.42),(x,y+.647,z+.94),(x,y+.48,z+1.12),
                (x,y,z+1.12)],.248,"zinc",n=10)
        for j in range(6):
            h=6.37+j*.313
            fine.block((2.34,h,1.76),(.452,.049,.218),"steel")
        for a in (2.12,2.56):
            fine.block((a,7.21,1.66),(.048,2.14,.043),"rust")


def detail(m,p):
    if p.name=="PostOffice":
        # Opening hours behind a glazed panel and brass letter slots under the next sill.
        x,z = -(p.front_bays[1]+p.front_bays[2])/2,-p.z
        m.block((x,1.813,z-.048),(.685,.968,.123),"timber")
        m.block((x,1.816,z-.116),(.571,.854,.026),"glass")
        for dx,h in ((-.123,1.943),(.118,1.691)):
            m.block((x+dx,h,z-.135),(.206,.306,.014),"bag" if dx<0 else "cream")
        u = -p.front_bays[1]
        m.block((u,.855,z-.058),(1.19,.553,.133),"timber" if p.salt else "trim")
        for dx in (-.281,.281):
            m.block((u+dx,.908,z-.132),(.471,.196,.055),"straw")
            m.block((u+dx,.911,z-.165),(.367,.073,.031),"night")
            m.block((u+dx,.754,z-.131),(.226,.079,.027),"cream")
    if p.salt and p.name=="PostOffice":
        shade(m,0,3.133,-p.z-.103,5.514,1.171,"fabric",.233,.053)
        for x in (-2.694,-.871,.871,2.694):
            m.bar((x,2.329,-p.z-.115),(x,2.904,-p.z-1.271),.078,.085,"log")
    for s in (-1,1):
        x,z = s*1.112,-p.z-.15
        m.block((x,2.25,z),(.127,.083,.29),"steel")
        m.pipe((x,2.017,z-.116),(x,2.23,z-.116),.092,"lamp",n=6)
        m.pipe((x,2.198,z-.116),(x,2.294,z-.116),.147,"steel",tip=.053,n=6)


def sorting(room, x, z, variant, grille):
    """Open pigeonholes above the postal counter. Mail is stacked in alternating bays."""
    room.cabinet((x-.214,z-.607,x+.214,z+.607),.89,"straw","cream")
    if grille:
        u = x-.19*(1 if x>0 else -1)
        for i in range(6):
            v=z-.562+i*.22
            room.box(u-.016,.93,v,u+.016,1.766,v+.026,"alloy")
        for h in (1.321,1.766):
            room.box(u-.024,h,z-.585,u+.024,h+.042,z+.585,"wood")
        return
    for i in range(4):
        room.box(x-.19,.93+i*.206,z-.612,x+.19,.963+i*.206,z+.612,"wood")
    for i in range(5):
        u = z-.59+i*.295
        room.box(x-.185,.96,u-.018,x+.185,1.548,u+.018,"log")
        if i<4:
            for row in range(3):
                if (i+row+variant)%3:
                    h=.963+row*.206
                    room.box(x-.18,h,u+.038,x+.18,h+.033*(1+(2*row+i)%3),u+.26,
                             "cream" if (row+i)%2 else "bag")


def machinery(room,x,z,printing):
    m,y = room.m,room.floor
    half = .222 if printing and x>0 else .265
    room.claim((x-half,z-.68,x+half,z+.68),"press" if printing else "lathe")
    start = len(m.verts)
    for side in (-1,1):
        v = z+side*.484
        room.box(x-.24,0,v-.132,x+.24,.72,v+.132,"steel")
    room.box(x-.26,.72,z-.672,x+.26,.83,z+.672,"trim")
    if printing:
        # Inking drum, impression cylinder, delivery board and the paper coming off it.
        for v in (z-.413,z+.033):
            m.pipe((x-.202,y+1.054,v),(x+.202,y+1.054,v),.222,"zinc" if v<z else "cream",cap="alloy",n=10)
        for side in (-1,1):
            at=x+side*.22
            room.box(at-.018,.83,z-.509,at+.018,1.117,z+.124,"rust")
        room.box(x-.256,.83,z+.24,x+.256,.914,z+.66,"cream")
        m.pipe((x-.26,y+1.054,z-.413),(x+.26,y+1.054,z-.413),.093,"alloy",n=8)
        room.box(x-.196,1.271,z-.389,x+.196,1.283,z+.14,"cream")
        for v in m.verts[start:]:
            v[0]=x+(v[0]-x)*half/.265
            v[1]=y+(v[1]-y)*1.214
    else:
        # Headstock and tailstock on a pair of ways. Leave the bright spindle exposed.
        for u in (x-.177,x+.177):
            room.box(u-.046,.83,z-.64,u+.046,.896,z+.64,"alloy")
        room.box(x-.244,.896,z-.658,x+.244,1.388,z-.267,"zinc")
        room.box(x-.156,.896,z+.384,x+.156,1.18,z+.57,"steel")
        m.pipe((x,y+1.10,z-.28),(x,y+1.10,z-.151),.171,"trim",cap="alloy",n=10)
        m.pipe((x,y+1.10,z-.151),(x,y+1.10,z+.39),.066,"zinc",n=9)
        room.box(x-.246,.89,z+.023,x+.247,.98,z+.209,"steel")
        m.pipe((x+.242,y+.951,z+.12),(x+.26,y+.951,z+.12),.118,"rust",n=9)


def furnish(m,p,level,room,variant):
    if p.name=="SignalBox":
        x = 1.044 if variant else -1.044
        room.cabinet((x-.318,-1.12,x+.318,1.11),.751,"timber","steel")
        for i in range(7):
            at=(i-3)*.281
            end=(x+(-.201 if i%3 else .182),p.floor+1.362,at)
            m.bar((x,p.floor+.79,at),end,.044,.061,"steel")
            m.pipe(end,(end[0],end[1]+.2,at),.049,"red" if i%2 else "wood",n=6)
        room.desk(-x,-.182,variant)
        room.chair(-x,.544,"-z")
        return
    room.strongpoint(level,variant,"heater" if level and not p.salt else "counter")
    side = 1 if variant else -1
    if not level and p.name in ("MachineShop","Printworks"):
        printing = p.name=="Printworks"
        x = -1.238 if side<0 else 1.572 if printing else 1.67
        machinery(room,x,.558 if x<0 else -.015,printing)
        x = -1.282 if side>0 else 1.564
        room.table((x-.222,-.143,x+.222,.707),"wood","straw",.86)
        if printing:
            for i in range(3):
                v=.003+i*.28
                room.box(x-.204,.86,v-.135,x+.202,1.048+.07*i,v+.135,"cream")
        else:
            room.box(x-.126,.86,.068,x+.184,.981,.412,"steel")
            for v in (.091,.331):
                room.box(x-.132,.98,v,x+.197,1.098,v+.061,"alloy")
            m.pipe((x,p.floor+.929,.018),(x,p.floor+.929,.743),.044,"trim",n=7)
        room.finish((x-.49,-1.28,x+.59,1.33),.017,"rug" if variant else "fabric")
        return
    x = side*(1.29 if level or side<0 else 1.56)
    if p.name=="PostOffice":
        if level:
            upstairs_flat(room,p,variant)
        else:
            cross_walls(room,p,-2.983,front=-.44)
            cross_walls(room,p,2.894)
            # The sorting clerk faces the pigeonholes across the parcel bench.
            sorting(room,-3.363,.381,variant,False)
            room.table((-5.336,-.741,-4.578,1.129),"timber","wood")
            for i in range(3+variant):
                v=-.614+i*.418
                h=.891+.107*(i%2)
                room.box(-5.246,.76,v,-4.674,h,v+.331,"crate" if i%2 else "bag")
                room.box(-5.003,h,v,-4.954,h+.011,v+.331,"cream")
                room.box(-5.246,h,v+.159,-4.674,h+.014,v+.184,"cream")
            room.rug((3.149,-1.285,5.413,1.284),"mosaic" if p.salt else "fabric")
            room.files(3.292,.483,variant)
            room.desk(4.468,-.361,variant)
            room.chair(4.988,-.386,"-x")
            room.cabinet((4.197,.61,5.327,1.117),.746,"timber","plank")
            # Postal scale on a cast base, pan and balance arm.
            room.box(-1.37,.93,-1.16,-1.01,1.0,-.93,"steel")
            m.pipe((-1.19,p.floor+1,-1.04),(-1.19,p.floor+1.13,-1.04),.05,"zinc",n=6)
            m.pipe((-1.19,p.floor+1.13,-1.04),(-1.19,p.floor+1.18,-1.04),.153,"steel",tip=.179,cap="alloy",n=10)
        room.finish((x-.57,-1.36,x+.57,1.32),.017,"mosaic" if p.salt else "rug" if variant else "fabric")
        sorting(room,x,.46 if x<0 and not level else .23 if level else 0,variant,not level)
    else:
        if x>0 and not level: x=1.6
        room.files(x,.57,variant)
        if level:
            room.table((x-.318,-.817,x+.318,-.037),"wood","plank")
            room.finish((x-.29,-.705,x+.29,-.211),.764,"cream")
            for v in (-.72,-.15):
                m.pipe((x-.29,room.floor+.82,v),(x+.29,room.floor+.82,v),.06,"bag",cap="cream",n=7)
    x = -side*(1.29 if level or side>0 else 1.56)
    if p.name!="PostOffice":
        room.finish((x-.49,-1.28,x+.59,1.33),.017,"rug" if variant else "fabric")
    if p.name=="WorksOffice" and not level:
        room.table((x-.217,-.15,x+.217,1.269),"wood","plank")
        room.finish((x-.203,-.101,x+.201,1.15),.77,"cream")
        for z in (.079,.577,.798):
            room.finish((x-.18,z,x+.127,z+.024),.775,"fabric")
        for v in (-.073,1.196):
            m.pipe((x-.214,p.floor+.823,v),(x+.214,p.floor+.823,v),.061,"bag",cap="cream",n=7)
        return
    room.desk(x,.27 if x<0 and not level else .09,variant)
    if x<0 or level:
        room.chair(x,.96 if not level else .79,"-z")
    else:
        room.claim((x-.163,-.71,x+.163,-.36),"clerk stool")
        m.pipe((x,p.floor,-.535),(x,p.floor+.405,-.535),.15,"steel",tip=.043,n=6)
        m.pipe((x,p.floor+.405,-.535),(x,p.floor+.46,-.535),.16,"wood",n=9)
    if not level:
        room.box(x-.182,.764,.31,x+.178,.988,.505,"crate")
    if level:
        room.cabinet((-1.49,-1.32,-.92,-.72 if p.name=="PostOffice" else -.83),1.36,"timber","plank")
