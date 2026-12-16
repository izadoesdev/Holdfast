"""Free Towns farm, woodland and winter transport. Front is -Z."""
from math import cos, sin, pi

from mesh import Model, circle, rotation

SIDES = (-1, 1)


def mark(m, x, y, z, w):
    m.block((x,y+.006,z), (w,.014,w*.76), "ochre")
    for i in (-1,0,1):
        m.block((x,y+.015,z+i*w*.2), (w*.74,.006,w*.094), "cream")


def roll(m, x, y, z, w, color="canvas"):
    r = w*.19
    m.pipe((x-w/2,y,z),(x+w/2,y,z),r,color,n=8)
    for s in SIDES:
        a = x+s*w*.31
        m.detail.pipe((a-.022,y,z),(a+.022,y,z),r+.008,"boot",n=8)


def pressed_wheel(part, w, farm=False):
    # AidTrip uses the pivot height as rolling radius. Keep the tread on that circle.
    x,r,z = part.pivot
    s = 1 if x>0 else -1
    inner, outer = (x-s*w*.5,r,z), (x+s*w*.5,r,z)
    crown = .94 if farm else 1
    part.lathe(inner,outer,[(0,.77*r),(.09,.91*r),(.19,crown*r),(.81,crown*r),
                           (.95,.88*r),(1,.75*r),(.94,.56*r)],"tire",24)
    part.lathe(inner,outer,[(.91,.57*r),(1.035,.61*r),(1.05,.54*r),(.97,.43*r)],
               "steel",16,top="cream" if farm else "alloy")
    edge = outer[0]
    part.pipe((edge-s*.05*w,r,z),(edge+s*.11*w,r,z),.22*r,"alloy",cap="rust" if farm else "steel")
    for u,v in circle(6):
        y,b = r+.33*r*u,z+.33*r*v
        part.pipe((edge-s*.04*w,y,b),(edge+s*.026*w,y,b),.046*r,"steel",n=6)
    if farm:
        tread = .094*r
        center = r-tread/2
        for i,(u,v) in enumerate(circle(16)):
            for side in SIDES:
                part.block((x+side*.225*w,r+center*u,z+center*v),(.5*w,tread,.122*r),
                           "coal",rot=rotation(x=i*22.5) @ rotation(y=side*24))


def wheel(m, w):
    x,r,z = m.pivot
    side = 1 if x >= 0 else -1
    edge = x+side*w*.5
    m.lathe((x-side*w*.5,r,z),(edge,r,z),
            [(0,r*.82),(.16,r),(.84,r),(1,r*.82)],"tire",12)
    m.pipe((x,r,z),(edge+side*.014,r,z),r*.57,"alloy",cap="cream",n=12)
    m.pipe((edge,r,z),(edge+side*.055,r,z),r*.26,"steel",cap="rust",n=8)
    for i in range(16):
        a = 2*pi*(i+.5)/16
        m.block((x,r+.957*r*cos(a),z+.957*r*sin(a)),
                       (w*.9,.09*r,.16*r),"coal",rot=rotation(x=360*(i+.5)/16))


def axle(m, track, z, r, w, farm=False):
    m.block((0,r,z),(2*track,r*.44,r*.48),"alloy")
    for s in SIDES:
        p = m.joint(f"Wheel{len(m.parts):02}",(s*track,r,z))
        if farm:
            pressed_wheel(p,w,farm=True)
        else:
            wheel(p,w)


def spokes(m, x, z):
    # Open centres keep daylight through the bike wheels.
    m = m.joint(f"Wheel{len(m.parts):02}",(x,.35,z))
    rim = circle(16)
    start = len(m.verts)
    section = [(-.068,.265),(-.068,.31),(0,.35),(.068,.31),(.068,.265)]
    for dx,r in section:
        m.verts.extend((x+dx,.35+r*a,z+r*b) for a,b in rim)
    for j in range(len(section)):
        a, b = start+16*j, start+16*((j+1)%len(section))
        for i in range(16):
            k = (i+1)%16
            m.face((a+i,a+k,b+k,b+i),"steel" if j==4 else "tire")
    for a,b in rim[:8:2]:
        m.bar((x,.35-.28*a,z-.28*b),(x,.35+.28*a,z+.28*b),.024,.024,"steel")
    m.pipe((x-.115,.35,z),(x+.115,.35,z),.085,"alloy",n=8)


def bars(m, x, y, z):
    m.tube([(x-.4,y,z+.085),(x-.21,y,z),(x,y-.08,z),
            (x+.21,y,z),(x+.4,y,z+.085)],.026,"steel")
    for s in SIDES:
        m.detail.pipe((x+s*.26,y,z+.02),(x+s*.414,y,z+.09),.036,"coal",n=6)


def bike(name):
    m = Model(name)
    x = 0 if name=="FreeMotorcycle" else -.42
    for z in (-.72,.72):
        spokes(m,x,z)
    for s in SIDES:
        a = x+s*.096
        m.pipe((a,.35,-.72),(a,1.06,-.44),.035,"silver",n=6)
        m.bar((a,.35,.72),(a,.34,0),.05,.062,"alloy")
        m.bar((a,.35,.72),(a,.78,.42),.045,.045,"steel")
    m.bar((x,.35,.05),(x,1.04,-.46),.14,.12,"coal")
    m.rounded((x,.5,0),(.38,.39,.47),"alloy",.07)
    m.hull([(.65,.27,.44,.09,x,-.15),(.86,.4,.6,.12,x,-.18),
            (.945,.26,.36,.08,x,-.18)],"red")
    mark(m,x,.945,-.18,.2)
    m.rounded((x,.786,.425),(.33,.14,.76),"boot",.052)
    roll(m,x,.94,.69,.54)
    bars(m,x,1.14,-.44)
    m.pipe((x,.94,-.46),(x,.94,-.686),.116,"coal",cap="lamp")
    m.detail.tube([(x+.15,.55,-.15),(x+.22,.29,-.09),(x+.22,.38,.92)],.046,"steel")
    if name=="FreeSidecar":
        m.block((.12,.35,.19),(1.42,.085,.15),"alloy")
        spokes(m,.79,.19)
        m.hull([(.24,.43,1.13,.14,.3,.06),(.59,.67,1.5,.22,.3,0),
                (.69,.61,1.28,.18,.3,.055)],"band")
        m.block((.3,.694,.2),(.49,.035,.62),"boot",.08)
        m.rounded((.3,.81,.48),(.51,.32,.112),"boot")
        m.block((.3,.805,-.146),(.53,.29,.04),"glass",rot=rotation(x=23))
    return m


def runabout(mule):
    m = Model("FreeMule" if mule else "FreeQuad")
    m.block((0,.394,.04),(.68,.26,1.5),"alloy",.09)
    m.rounded((0,.62,-.09),(.48,.34,.8),"yellow",.06)
    bars(m,0,1.045,-.4)
    m.pipe((0,.69,-.37),(0,.98,-.4),.053,"coal",n=6)
    if mule:
        spokes(m,0,-1.02)
        for s in SIDES:
            m.bar((s*.1,.35,-1.02),(s*.1,.97,-.44),.058,.06,"steel")
        m.block((0,.83,-.684),(.28,.16,.21),"yellow",.04,front="lamp")
        axle(m,.565,.84,.34,.25)
        m.block((0,.586,.873),(.79,.211,1.176),"alloy")
        m.block((0,.732,.956),(1.42,.108,1.34),"plank")
        for s in SIDES:
            m.block((s*.676,.933,.956),(.067,.35,1.34),"wood")
            m.block((0,.933,.956+s*.63),(1.3,.35,.076),"wood")
            for z in (.4,1.47):
                m.detail.block((s*.715,.92,z),(.04,.43,.067),"steel")
        m.block((-.28,.971,1.2),(.62,.38,.53),"crate",.04)
        roll(m,.12,.923,.604,.79,"bag")
        mark(m,-.28,1.161,1.2,.31)
    else:
        for z in (-.66,.66):
            axle(m,.494,z,.33,.318)
            m.block((0,.69,z),(1.29,.108,.63),"red",.15)
        m.block((0,.59,-.908),(.66,.21,.16),"coal",.04)
        for s in SIDES:
            m.block((s*.227,.61,-.99),(.146,.106,.04),"lamp")
        roll(m,0,.865,.72,.69)
        mark(m,0,.744,-.689,.32)
    m.rounded((0,.801,.075),(.41,.149,.49),"boot",.052)
    return m


def cab(m, z, floor, w, d, color):
    h = floor+1.32
    m.block((0,floor,z),(w,.32,d),color,.09)
    m.hull([(floor+.15,w-.06,d-.06,.085,0,z),
            (h,w-.15,d-.22,.085,0,z+.034)],"glass")
    for s in SIDES:
        for t in SIDES:
            m.bar((s*(w/2-.086),floor,z+t*(d/2-.06)),
                  (s*(w/2-.126),h,z+.034+t*(d/2-.136)),.09,.093,color)
        m.detail.block((s*(w/2-.04),floor+.69,z+.16),(.076,1.2,.056),"coal")
        m.block((s*(w*.5-.2),h-.024,z-d/2),(.187,.106,.105),"lamp")
    m.block((0,h+.06,z),(w+.13,.137,d+.1),"cream",.112)
    mark(m,0,h+.1285,z,.48)
    m.detail.pipe((w*.39,h+.12,z+.38),(w*.39,h+.275,z+.38),.071,"yellow",n=8)


def tractor():
    m = Model("FreeTractor")
    axle(m,.89,.98,.85,.49,farm=True)
    axle(m,.79,-1.26,.505,.31,farm=True)
    m.block((0,.791,-.15),(1.01,.546,3.42),"alloy",.13)
    m.hull([(.89,.94,1.75,.09,0,-1.03),(1.04,1.13,1.86,.13,0,-1.02),
            (1.55,1.13,1.86,.13,0,-1.02),(1.68,.85,1.71,.11,0,-.993)],"red",
           side={(0,i):"rust" for i in range(8)})
    m.rounded((0,1.283,-1.95),(.903,.56,.084),"alloy",.036)
    m.block((0,1.284,-1.994),(.81,.465,.024),"vent")
    for i in range(-4,5):
        m.detail.block((i*.084,1.284,-2.01),(.026,.46,.028),"steel")
    m.rounded((0,.728,-1.982),(.95,.375,.38),"alloy",.045)
    for i in range(-2,3):
        m.block((i*.152,.741,-2.103),(.128,.404,.244),"steel",.028)
    for s in SIDES:
        x = s*.888
        m.block((s*.588,1.457,.963),(.093,.638,.87),"rust")
        m.rounded((x,1.776,.98),(.644,.106,.846),"red",.04)
        for t in SIDES:
            m.bar((x,1.777,.98+t*.402),(x,1.495,.98+t*.813),.634,.097,"red")
        m.block((x,1.511,1.794),(.237,.123,.079),"red",.027)
        m.pipe((s*.464,1.522,-1.831),(s*.464,1.522,-2.004),.105,"alloy",cap="lamp")
        m.block((s*.566,1.318,-1.174),(.032,.27,.694),"vent")
        m.block((s*.69,.654,-.191),(.424,.092,.405),"steel",top="vent")
        m.detail.tube([(s*.55,.65,-.31),(s*.55,.39,-.31),(s*.87,.39,-.31),
                       (s*.87,.65,-.31)],.032,"rust")
        m.detail.tube([(s*.601,1.36,.189),(s*.697,1.397,.189),
                       (s*.697,2.08,.204),(s*.58,2.122,.204)],.026,"steel")
    m.block((0,1.102,.793),(1.148,.209,1.579),"alloy")
    cab(m,.808,1.316,1.285,1.461,"red")
    m.tube([(.438,1.56,-.471),(.438,2.58,-.471),(.438,2.706,-.578)],.063,"coal",8)
    m.pipe((.438,1.8,-.471),(.438,2.36,-.471),.098,"alloy",n=8)
    for y in (1.87,2.29):
        m.detail.pipe((.438,y,-.471),(.438,y+.041,-.471),.106,"rust",n=8)
    m.block((0,.665,1.91),(.23,.16,.71),"steel")
    return m


def harvester():
    m = Model("FreeHarvester")
    axle(m,1.24,-.985,.833,.594)
    axle(m,1.09,2.028,.559,.41)
    m.block((0,1.447,.429),(2.089,1.09,4.72),"olive",.239)
    m.block((0,2.12,1.362),(2.402,1.11,3.26),"yellow",.21)
    m.hull([(2.54,1.96,1.92,.18,0,.85),(3.385,2.86,2.556,.22,0,.85)],"olive","night")
    cab(m,-1.389,1.873,2.048,1.71,"yellow")
    m.tube([(-1,2.34,1.635),(-1.658,3.045,1.635),(-1.658,3.045,-2.29),
            (-1.658,2.795,-2.61)],.157,"cream",8)
    m.bar((0,1.339,-1.529),(0,.488,-2.974),1.39,.59,"olive")
    m.block((0,.29,-3.242),(5.52,.164,1.43),"steel",.09)
    m.block((0,.614,-2.638),(5.5,.699,.126),"yellow")
    for s in SIDES:
        m.bar((s*2.688,.357,-2.647),(s*2.688,.947,-3.411),.118,.27,"yellow")
    m.pipe((-2.78,.947,-3.411),(2.78,.947,-3.411),.112,"coal",n=8)
    for a,b in circle(6):
        y,z = .947+a*.476,-3.411+b*.476
        m.block((0,y,z),(5.32,.068,.069),"wood")
        for x in (-2.57,0,2.57):
            m.bar((x,.947,-3.411),(x,y,z),.058,.056,"alloy")
    for i in range(-16,17):
        m.detail.block((i*.161,.294,-3.976),(.077,.052,.267),"silver")
    return m


def belt(m, x, z, w, h, length):
    m.block((x,h/2,z),(h,w,length),"tire",h*.32,rot=rotation(z=90))
    s = 1 if x>=0 else -1
    edge = x+s*w*.5
    for i in range(-2,3):
        a = z+i*(length-h)*.24
        m.pipe((edge-s*.02,h*.5,a),(edge+s*.037,h*.5,a),h*.352,"alloy",cap="steel",n=10)
        m.detail.pipe((edge,h*.5,a),(edge+s*.052,h*.5,a),h*.155,"coal",n=8)
    for i in range(19):
        m.detail.block((x,.057,z+(i-9)*(length-h*.66)/18),(w+.043,.114,.063),"alloy")


def earthmover(loader):
    m = Model("FreeLoader" if loader else "FreeDozer")
    if loader:
        for z in (-1.177,1.177):
            axle(m,.918,z,.677,.47)
    else:
        for s in SIDES:
            belt(m,s*.96,0,.643,1.013,3.52)
    m.block((0,1.051,0),(1.51,.877,3.788),"yellow",.158)
    m.block((0,1.559,1.33 if loader else -1.002),(1.424,.721,1.48),"yellow",.121,
            front="vent")
    cab(m,.026 if loader else .879,1.527,1.39,1.485,"yellow")
    if loader:
        m.block((0,1.207,1.978),(1.86,.646,.393),"alloy",.164)
        for s in SIDES:
            x = s*.738
            m.bar((x,1.14,-.542),(x,1.968,-1.129),.189,.24,"yellow")
            m.bar((x,1.968,-1.129),(x,.665,-2.437),.189,.279,"yellow")
            m.pipe((x,.878,-1.439),(x,1.505,-1.681),.066,"silver",n=6)
        m.block((0,.185,-2.835),(2.56,.156,1.265),"alloy",.071)
        m.block((0,.638,-2.339),(2.56,1.103,.164),"yellow",rot=rotation(x=11))
        for s in SIDES:
            m.hull([(.21,.113,1.24,0,s*1.218,-2.818),
                    (1.158,.113,.341,0,s*1.218,-2.374)],"yellow")
        for i in range(-3,4):
            m.block((i*.371,.168,-3.505),(.145,.117,.316),"steel")
    else:
        for s in SIDES:
            x = s*1.35
            m.bar((x,.528,.462),(x,.531,-2.195),.187,.229,"alloy")
            m.pipe((s*.591,1.719,-1.321),(s*.994,.452,-2.171),.09,"steel",n=8)
        m.hull([(.116,3.47,.217,0,0,-2.438),(.618,3.47,.234,0,0,-2.15),
                (1.346,3.47,.191,0,0,-2.274)],"yellow")
        m.block((0,.142,-2.548),(3.51,.146,.106),"silver")
    return m


def forester():
    m = Model("FreeForester")
    for z in (-2.524,-1.235,1.295,2.584):
        axle(m,1.004,z,.61,.484)
    m.block((0,.857,0),(1.511,.735,6.43),"alloy",.116)
    m.block((0,1.566,-2.533),(1.554,.915,1.506),"olive",.158,front="vent")
    cab(m,-1.169,1.461,1.69,1.52,"olive")
    for z in (.879,2.759):
        m.block((0,1.315,z),(2.389,.171,.153),"steel")
        for s in SIDES:
            m.bar((s*.963,1.278,z),(s*1.194,2.835,z),.118,.128,"yellow")
    for i,count in enumerate((5,4,3)):
        for j in range(count):
            x,y = (j-(count-1)*.5)*.371,1.579+i*.324
            m.pipe((x,y,.381+.075*j),(x,y,3.383+.117*((j+i)%3)),.183,
                   "log" if j%2 else "bark",tip=.163,cap="wood",n=8)
    # Folded loading crane and two open grapple jaws.
    m.pipe((0,1.19,.094),(0,2.829,.094),.222,"yellow",n=8)
    m.bar((0,2.72,.094),(0,3.627,2.182),.286,.316,"yellow")
    m.bar((0,3.627,2.182),(0,2.986,1.045),.162,.197,"alloy")
    for s in SIDES:
        m.tube([(0,3.007,1.045),(s*.466,2.776,1.045),
                (s*.503,2.54,1.045),(s*.379,2.417,1.045)],.063,"steel")
    return m


def snowcat():
    m = Model("FreeSnowcat")
    for s in SIDES:
        belt(m,s*1.026,0,1.017,.83,4.146)
    m.block((0,.949,0),(2.441,.383,3.859),"red",.164)
    cab(m,-.822,1.181,2.204,2.104,"red")
    m.block((0,1.317,1.054),(1.787,.547,1.47),"band",.147)
    for s in SIDES:
        m.tube([(s*.994,1.104,.446),(s*.994,1.704,.446),
                (s*.994,1.704,1.847),(s*.994,1.104,1.847)],.044,"steel")
    roll(m,-.211,1.79,1.38,1.153,"bag")
    m.block((.549,1.823,.832),(.481,.47,.694),"crate",.035)
    return m


def snowmobile():
    m = Model("FreeSnowmobile")
    belt(m,0,.492,.431,.377,1.557)
    m.block((0,.445,.216),(.584,.157,2.23),"alloy",.077)
    m.hull([(.259,.522,1.013,.133,0,-.537),(.581,.898,1.166,.21,0,-.618),
            (.846,.656,.737,.134,0,-.488)],"band")
    mark(m,0,.846,-.669,.287)
    m.block((0,.68,-1.066),(.392,.114,.072),"lamp",.035)
    m.block((0,.971,-.383),(.599,.348,.042),"glass",rot=rotation(x=34))
    m.pipe((0,.67,-.193),(0,.943,-.044),.049,"coal",n=6)
    bars(m,0,1.022,-.044)
    m.rounded((0,.611,.476),(.499,.261,1.107),"boot",.084)
    roll(m,0,.624,1.172,.611,"red")
    for s in SIDES:
        x = s*.503
        m.bar((s*.212,.521,-.544),(x,.072,-.825),.079,.092,"steel")
        m.block((x,.041,-.812),(.177,.082,1.224),"coal",.039)
        m.bar((x,.041,-1.403),(x,.199,-1.665),.177,.079,"coal")
        m.detail.tube([(x,.165,-1.625),(x,.241,-1.445),(x,.07,-1.307)],.021,"red")
    return m


def models():
    yield bike("FreeMotorcycle")
    yield bike("FreeSidecar")
    yield runabout(False)
    yield runabout(True)
    yield tractor()
    yield harvester()
    yield earthmover(True)
    yield earthmover(False)
    yield forester()
    yield snowcat()
    yield snowmobile()
