"""Free Towns motor pool. Dorna farm trucks and Velin municipal vans."""
from machines import FieldModel, SIDES, breach, debris, fender, slide, treatment_bay, wheels
from mesh import rotation
from mathutils import Vector


def stripes(m, center, width, height, bank=0):
    plane = rotation(0,90 if bank else 0,bank)
    m.block(center,(width,.034,height),"team",.022,plane)
    for i in (-1,0,1):
        offset = plane @ Vector((0,.021,i*height*.244))
        m.block(Vector(center)+offset,(width*.76,.014,height*.113),"white",rot=plane)


def chassis(m, stations, track, radius, tyre, half, front, rear, belt, finish, tail):
    wheels(m,stations,track,radius,tyre)
    d = m.detail
    m.block((0,radius+.19,0),(1.28,.39,rear-front-.28),"coal",.086)
    cuts = [front]+[(a+b)/2 for a,b in zip(stations,stations[1:])]+[rear]
    for a,z,b in zip(cuts,stations,cuts[1:]):
        fender(m,half,a,b,z,radius+.103,belt,radius+.073,finish)
    for s in SIDES:
        d.block((s*track,radius-.06,stations[-1]+radius+.11),(tyre,.46,.04),"rubber")
        x,y,z = tail
        m.rounded((s*x,y,z-.073),(.325,.213,.158),"trim",.025)
        m.block((s*x,y,z),(.262,.136,.044),"red",.012)
        d.block((s*x,y+.047,z+.018),(.244,.036,.019),"amber")
    m.rounded((0,radius+.26,rear+.057),(2*half+.05,.176,.196),"alloy",.038)
    d.block((0,radius+.29,rear+.159),(.445,.123,.024),"serial")


def cab(m, half, front, back, belt, roof, bonnet, finish, mirror):
    d = m.detail
    nose = front+bonnet
    # A curved brow above the raked screen and a recessed rubber window seal.
    def section(y, inset, start):
        return (y,2*(half-inset),back-start,.104,0,(start+back)/2)
    m.hull([section(belt,.04,nose),section(roof-.132,.16,nose+.42)],
           "glass",finish,{(0,i):finish for i in (1,3,4,5,7)})
    m.rounded((0,roof-.084,(nose+.39+back)/2),
              (half*2-.176,.168,back-nose-.25),finish,.063,cut=.136)
    m.rounded((0,belt+.033,(front+nose)/2),(half*2-.09,.118,bonnet+.12),finish,.049)
    m.rounded((0,belt-.173,front-.032),(half*2-.095,.326,.118),"trim",.042)
    m.block((0,belt-.17,front-.099),(half*1.12,.259,.036),"grille")
    for i in range(4):
        d.block((0,belt-.256+i*.059,front-.121),(half*1.08,.019,.023),"silver")
    m.rounded((0,belt-.442,front-.061),(half*2+.082,.147,.211),"steel",.039)
    d.block((0,belt-.435,front-.178),(.438,.116,.028),"serial")
    for s in SIDES:
        x = s*half
        m.bar((x-s*.098,belt,nose+.064),(x-s*.216,roof-.082,nose+.494),.124,.119,finish)
        m.bar((x-s*.054,belt,back-.12),(x-s*.169,roof-.079,back-.12),.109,.245,finish)
        m.pipe((x*.733,belt-.171,front-.06),(x*.733,belt-.171,front-.126),
               .139,"silver",cap="lamp",n=14)
        d.block((x*.913,belt-.178,front-.098),(.092,.162,.049),"amber")
        d.bar((x*.11,belt+.065,nose+.014),(x*.64,belt+.233,nose+.104),.027,.032,"coal")
        d.bar((x*.31,belt+.112,nose+.03),(x*.31,roof-.12,nose+.402),.032,.029,"rubber")
        d.bar((x-s*.109,belt+.28,nose+.51),(s*mirror,belt+.23,nose+.41),.044,.047,"alloy")
        d.rounded((s*mirror,belt+.235,nose+.41),(.115,.254,.101),"coal",.032)
        d.block((s*mirror,belt+.235,nose+.465),(.094,.213,.019),"glass")
        d.block((x,belt-.05,back-.679),(.052,.044,1.33),"steel")
        d.block((x+s*.023,belt-.155,back-.203),(.06,.062,.231),"trim")
        d.block((x,belt-.355,back-.042),(.018,.688,.024),"rust")
        d.block((x*.583,belt+.094,(front+nose)/2),(.057,.026,bonnet*.81),"panel")
        d.block((x*.853,roof-.028,(nose+.42+back)/2),(.042,.053,back-nose-.42),"steel")


def relay(m, farm=False, broadcast=False):
    pivot = (.268,2.445,-.122) if farm else (0,2.65,.371)
    x,y,z = pivot
    m.pipe((x,2.281,z),pivot,.48,"alloy",.416,"steel",16)
    t = m.joint("Turret",pivot)
    t.rounded((x,y+.143,z),(.887,.286,.727),"panel",.064)
    if farm:
        t.rounded((x,y+.351,z-.148),(.724,.346,.612),"olive",.057,side={(1,0):"visor"})
        slide(m,(.267,2.855,-.538),(.267,2.855,-2.2),.064,"coal")
    else:
        t.rounded((.453,2.852,.347),(.302,.332,.61),"alloy",.049)
        slide(m,(.48,2.83,.05),(.48,2.83,-1.62),.064,"coal")
    d = m.joint("Turret_Detail",pivot)
    if broadcast:
        # Spun reflector with rolled lip and three struts converging at the feed.
        t.lathe((-.178,3.083,.414),(-.178,3.283,.018),
                [(0,.126),(.37,.433),(.96,.678),(1,.681),(.98,.619),(.56,.409),(.32,.102)],
                "white",20,top="steel")
        for a,b in ((-.54,.18),(.54,.18),(0,-.55)):
            d.pipe((-.178+a,3.249+b,.078+b*.5),(-.178,3.391,-.279),.019,"alloy",n=6)
        t.pipe((-.178,3.36,-.215),(-.178,3.42,-.339),.081,"trim")
    elif not farm:
        for s in SIDES:
            t.rounded((-.112,3.183,.36+s*.11),(1.306,.622,.135),
                      "team" if s>0 else "white",.043,rotation(-12))
            d.bar((s*.29,2.835,.612),(s*.29,3.238,.513),.058,.058,"steel")
    else:
        t.pipe((x+.25,2.927,z),(x+.34,4.19,z+.211),.022,"coal",.009,n=6)
        d.rounded((x-.227,2.855,z-.48),(.182,.184,.109),"trim",.025,side={(1,0):"glass"})
    for i in range(5):
        d.block((x-.24+i*.12,y+.147,z+.365),(.055,.158,.036),"vent")


def dorna(farm):
    m = FieldModel("FreeWarden" if farm else "FreeAFV")
    if farm:
        half,front,back,rear,belt = 1.398,-3.948,-.56,3.864,1.527
        chassis(m,(-2.63,-1.13,.98,2.48),1.206,.646,.51,half,front,rear,belt,"hull",(1,1.48,3.98))
    else:
        half,front,back,rear,belt = 1.156,-2.372,.016,2.403,1.422
        chassis(m,(-1.577,1.47),1.039,.61,.462,half,front,rear,belt,"armor",(.805,1.32,2.54))
    cab(m,half,front,back,belt,2.304,1.22 if farm else .708,"hull",1.466 if farm else 1.245)
    stripes(m,(0,2.315,back-.69),1.467,.932)
    d = m.detail
    length = rear-back
    center = (back+rear)/2
    m.block((0,belt+.029,center),(half*2,.071,length),"wood")
    m.block((0,belt+.268,rear-.066),(2*half,.453,.132),"panel",.032)
    d.block((0,belt+.374,rear+.012),(.413,.081,.041),"trim")
    for i in range(-4,5):
        d.block((i*half*.2,belt+.068,center),(half*.186,.033,length-.104),"plank")
    for s in SIDES:
        x = s*(half-.069)
        m.block((x,belt+.274,center),(.138,.526,length),"hull",.032)
        m.block((x,belt+.542,center),(.168,.048,length),"steel")
        stripes(m,(s*(half+.011),belt+.269,center),1.103,.453,-90*s)
        for z in (back+.109,rear-.16):
            m.block((x,belt+.4,z),(.166,.806,.094),"alloy")
            d.tube([(x,belt+.64,z),(x+s*.142,belt+.64,z),(x+s*.142,belt+.453,z),
                    (x,belt+.453,z)],.021,"steel")
        if farm:
            for h in (.649,.845):
                m.block((x,belt+h,center),(.082,.128,length),"plank")
            for z in (back+.109,center,rear-.16):
                m.block((x+s*.067,belt+.497,z),(.071,.963,.088),"wood")
                for h in (.649,.845):
                    d.pipe((x,h+belt,z),(x+s*.124,h+belt,z),.024,"steel",n=6)
    m.rounded((0,1.935,back+.474),(1.689,.922,.942),"armor",.053,top="panel")
    if farm:
        m.block((0,.842,4.014),(1.68,.093,.248),"steel",.031,top="vent")
        # Tied hay bales and a patched canvas cover in the long stake bed.
        for s in SIDES:
            for z in (1.219,2.813):
                m.rounded((s*.595,1.93,z),(1.14,.694,1.51),"bag",.086)
                for offset in (-.418,.418):
                    d.block((s*.595,1.932,z+offset),(1.153,.702,.041),"rope")
        m.rounded((0,2.293,1.74),(2.176,.159,1.842),"tarp",.076)
        for x in (-.71,.71):
            d.block((x,2.375,1.74),(.061,.023,1.835),"web")
    else:
        m.rounded((0,1.968,1.649),(1.793,1.008,1.276),"canvas",.117)
        for x in (-.568,.568):
            m.block((x,2.467,1.654),(.086,.045,1.108),"web")
            d.block((x,2.019,2.288),(.086,.747,.043),"web")
        d.rounded((0,2.133,2.288),(.812,.322,.039),"visor",.015)
    relay(m,farm)
    return m


def broadcast_van(m):
    m.rounded((0,1.933,1.176),(2.389,1.187,3.066),"hull",.087)
    for s in SIDES:
        x = s*1.196
        m.rounded((x,2.113,1.189),(.064,.468,2.671),"trim",.025)
        for z in (.328,1.182,2.036):
            m.block((x+s*.036,2.132,z),(.024,.356,.789),"glass")
        stripes(m,(x+s*.011,1.633,1.159),2.752,.416,-90*s)
        m.block((s*.533,1.981,2.716),(1.042,.939,.096),"panel",.028)
        m.block((s*.533,2.127,2.771),(.823,.409,.041),"visor")
        m.detail.block((s*.148,1.723,2.797),(.068,.224,.053),"silver")
    m.pipe((.267,1.861,2.762),(.267,1.861,3.062),.478,"rubber",cap="rim",n=22)
    m.pipe((.267,1.861,3.051),(.267,1.861,3.103),.233,"steel",cap="hub",n=12)
    m.rounded((.236,2.583,1.921),(1.346,.169,.964),"alloy",.062,top="vent")
    for i in range(6):
        m.detail.block((.236,2.675,1.606+.128*i),(1.178,.043,.039),"steel")
    mast = m.joint("Mast",(-.778,2.563,1.992))
    m.block((-.778,2.548,1.992),(.288,.112,.658),"trim",.041)
    for z,h in ((1.832,3.936),(2.152,3.572)):
        mast.pipe((-.778,2.563,z),(-.778,2.883,z),.079,"rubber",.036,n=8)
        mast.pipe((-.778,2.876,z),(-.778,h,z+.159),.026,"steel",.012,n=7)
        mast.pipe((-.778,h-.069,z+.148),(-.778,h,z+.159),.028,"amber",n=7)
    relay(m,broadcast=True)


def rescue(m):
    treatment_bay(m)
    m.rounded((0,2.469,-.782),(1.754,.151,.368),"trim",.043)
    for s,side in zip(SIDES,"LR"):
        m.rounded((s*.556,2.561,-.782),(.608,.187,.352),"red",.068)
        m.block((s*.556,2.57,-.96),(.184,.111,.022),"lamp")
        m.block((s*1.137,1.323,1.123),(.034,.138,3.012),"red")
        m.rounded((s*1.137,2.111,2.189),(.054,.518,.596),"visor",.021)
        door = m.joint("Door"+side,(s*.969,1.894,2.84))
        door.rounded((s*.485,1.915,2.84),(.962,1.794,.095),"aid",.034)
        for direction in SIDES:
            door.rounded((s*.48,2.329,2.84+direction*.056),(.717,.535,.046),"glass",.019)
        door.block((s*.486,1.334,2.895),(.943,.154,.032),"red")
        door.block((s*.161,1.825,2.92),(.073,.258,.066),"trim")
        door.block((s*.485,1.568,2.788),(.827,.438,.044),"pad",.019)
        door.tube([(s*.24,1.903,2.81),(s*.24,1.903,2.711),
                   (s*.719,1.903,2.711),(s*.719,1.903,2.81)],.024,"steel")
        for y in (1.271,2.552):
            m.detail.block((s*1.039,y,2.739),(.193,.101,.176),"alloy")
            door.pipe((s*.969,y-.119,2.84),(s*.969,y+.119,2.84),.046,"steel",n=8)
            door.block((s*.864,y,2.893),(.244,.083,.048),"alloy")
    m.block((0,.824,2.743),(1.352,.094,.446),"steel",.023,top="hazard")


def workshop(m):
    # A recessed worktop behind the folding gate, with drawers below it.
    m.rounded((0,1.834,.862),(2.246,1.342,2.583),"armor",.054)
    m.block((0,1.437,2.409),(2.234,.563,.571),"hull",.028,top="plank")
    m.block((0,2.458,2.381),(2.219,.105,.618),"hull",.034)
    for s in SIDES:
        m.block((s*.969,2.054,2.384),(.304,.817,.612),"armor")
        for z in (.367,1.868):
            m.rounded((s*1.135,1.834,z),(.064,1.137,1.446),"panel",.026)
            m.detail.block((s*1.184,1.629,z),(.059,.074,.354),"trim")
            m.block((s*.693,2.554,z),(.142,.123,.141),"alloy")
        stripes(m,(s*1.173,2.111,.367),1.308,.447,-90*s)
        for i in range(6):
            m.detail.block((s*1.168,1.877+.073*i,1.868),(.048,.039,1.126),"steel")
        for y in (1.311,1.568):
            m.detail.block((s*.511,y,2.707),(.964,.222,.048),"panel",.018)
            m.detail.block((s*.511,y+.027,2.744),(.346,.046,.041),"steel")
    gate = m.joint("Gate",(0,1.727,2.736))
    gate.rounded((0,2.069,2.736),(1.613,.683,.093),"hull",.036)
    gate.block((0,2.077,2.681),(1.544,.586,.035),"plank")
    gate.block((0,2.252,2.789),(1.551,.152,.035),"hazard")
    for x in (-.663,0,.663):
        gate.pipe((x-.098,1.727,2.736),(x+.098,1.727,2.736),.053,"steel",n=8)
        m.detail.rounded((x*.77,1.86,2.329),(.421,.272,.364),"crate",.029)
        m.detail.block((x*.77,1.915,2.523),(.106,.069,.034),"steel")
    m.block((0,.811,2.786),(1.312,.081,.282),"steel",.032,top="vent")
    # Ladder and strapped canvas tool bag ride on separate sides of the rack.
    for z in (.367,1.868):
        m.block((0,2.633,z),(2.097,.083,.102),"steel")
    for x in (-.864,-.176):
        m.block((x,2.738,1.009),(.091,.128,3.571),"silver",.023)
    for i in range(10):
        m.pipe((-.864,2.74,-.588+i*.352),(-.176,2.74,-.588+i*.352),.042,"steel",n=7)
    m.rounded((.537,2.786,1.167),(.801,.269,1.936),"tarp",.112)
    for z in (.367,1.868):
        m.block((.537,2.793,z),(.813,.284,.087),"web",.038)
    m.pipe((.853,2.377,-1.491),(.853,2.49,-1.491),.18,"trim")
    m.pipe((.853,2.49,-1.491),(.853,2.696,-1.491),.142,"amber",.11,n=12)


def velin(name):
    m = FieldModel(name)
    if name=="FreeMarten":
        chassis(m,(-1.68,.48,1.79),1.052,.567,.444,1.182,-2.669,2.682,1.371,"armor",(.932,1.445,2.821))
        cab(m,1.182,-2.669,-.331,1.371,2.423,.493,"hull",1.413)
        broadcast_van(m)
    else:
        finish = "white" if name=="FreeAmbulance" else "hull"
        chassis(m,(-1.73,1.53),.93,.49,.354,1.107,-2.7,2.645,1.193,finish,(.91,.98,2.79))
        m.block((0,1.311,-1.565),(2.213,.244,2.27),finish,.048)
        cab(m,1.107,-2.7,-.43,1.433,2.402,.497,finish,1.286)
        if name=="FreeAmbulance":
            rescue(m)
        else:
            workshop(m)
    for s in SIDES:
        stripes(m,(s*(1.192 if name=="FreeMarten" else 1.117),1.192,-.799),.651,.338,-90*s)
    stripes(m,(0,2.436 if name=="FreeMarten" else 2.414,-1.397),1.428,.834)
    return m


def models():
    for model,w,d,at,r in (
            (dorna(True),1.46,3.8,(.31,2.373,1.74),.78),
            (dorna(False),1.24,2.44,(.35,2.472,1.44),.49),
            (velin("FreeMarten"),1.32,2.79,(.35,2.668,1.74),.49),
            (velin("FreeAmbulance"),1.15,2.73,(.22,2.898,.67),.73),
            (velin("FreeWorkshop"),1.15,2.73,(.08,2.836,1.34),.75)):
        debris(model,w,d)
        breach(model,at,r)
        yield model
