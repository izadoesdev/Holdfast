"""Free Towns display figures. Metres, Y up, facing -Z."""
from math import cos, pi, sin

from mesh import Model, align, rotation
from mathutils import Vector
from people import Kit, face, garment, panel
from uniform import UNIFORM

# Name, coat, trousers, headwear, portrait, load, free hand, gaze, stride, height.
CREWS = (
    ("VeteranFireCaptain","radio","web","fire",9,"lamp","hip",24,.06,1.83),
    ("HoseTender","web","radio","fire",1,"hose","belt",-16,-.09,1.79),
    ("RescueClimber","dust","leaf","hard",3,"line","strap",14,.12,1.74),
    ("AmbulanceDriver","smock","canvas","cap",11,"aid","hip",-21,-.05,1.81),
    ("WardNurse","linen","pad","knit",2,"aid","belt",11,.08,1.65),
    ("RadioOperator","leaf","shell","knit",7,"radio","strap",19,-.08,1.73),
    ("CableSplicer","canvas","web","hard",0,"wire","hip",-11,.04,1.85),
    ("WorksForeman","bag","radio","hard",6,"plans","belt",-24,-.06,1.78),
    ("MillHand","cloth","pad","cap",1,"pail","down",17,.11,1.87),
    ("DieselFitter","metal","web","cap",3,"tools","hip",-18,.05,1.76),
    ("GarageHand","canvas","shell","knit",2,"oil","down",9,-.12,1.69),
    ("ForestWarden","leaf","web","felt",6,"staff","strap",26,.1,1.84),
    ("SaplingPlanter","smock","bag","felt",10,"tree","hip",-14,-.08,1.7),
    ("PostRunner","dust","leaf","cap",0,"mail","down",-27,.14,1.72),
    ("FerryDeckhand","radio","pad","knit",1,"line","belt",13,-.11,1.8),
    ("RiverPilot","shell","radio","peak",9,"lamp","hip",-19,.04,1.77),
    ("RailConductor","radio","radio","peak",7,"flag","belt",31,-.06,1.82),
    ("StationPorter","cloth","web","peak",2,"trunk","down",-15,.1,1.71),
    ("CouncilChair","pad","shell","felt",10,"folio","belt",18,-.04,1.68),
    ("MountainWatch","smock","web","knit",8,"staff","strap",-28,-.13,1.81),
    ("TownWatch","shell","canvas","peak",0,"lamp","belt",23,.09,1.86),
    ("DistrictVolunteer","dust","pad","knit",6,"pail","hip",-9,.07,1.78),
    ("PartisanGuide","leaf","bag","beret",4,"plans","strap",16,-.1,1.75),
    ("FormerRegular","web","leaf","beret",11,"folio","hip",-23,.06,1.84),
    ("RidgePathfinder","canvas","smock","felt",3,"line","strap",32,.14,1.76),
)


def portrait(m, look, hat, yaw, coat):
    # Keep only the chosen wardrobe islands, including their per-corner UVs.
    face(m,"Line",Kit(True))
    hidden = {i for span,_,wearers in m.options if look not in wearers
              for i in range(span.start,span.stop)}
    visible = (i for i in range(len(m.verts)) if i not in hidden)
    remap = {i:j for j,i in enumerate(visible)}
    m.verts = [m.verts[i] for i in remap]
    faces, uvs, smooth = m.faces, m.uvs, set(m.smooth)
    m.faces, m.uvs, m.smooth = [], [], []
    offset = 0
    for i,f in enumerate(faces):
        if f[0] in remap:
            if i in smooth:
                m.smooth.append(len(m.faces))
            m.faces.append(tuple(remap[v] for v in f))
            m.uvs.extend(uvs[offset:offset+len(f)])
        offset += len(f)
    del m.options
    skin = {1:"umber",7:"umber",11:"umber",2:"ochre",6:"ochre",10:"ochre",3:"shade",8:"shade"}.get(look,"face")
    for s in (-1,1):
        m.bulb((s*.084,1.596,-.012),(.015,.032,.02),skin)
    m.bulb((0,1.65,.029),(.094,.103,.083),"steel" if look==9 else "brow",16,8)
    hard = hat in ("fire","hard")
    tile = {"fire":"leather","hard":"brass","peak":"radio","beret":"leaf","knit":"web"}.get(hat,coat)
    if hat in ("felt","fire","hard"):
        r = {"felt":.165,"fire":.146,"hard":.119}[hat]
        m.bulb((0,1.663,-.021),(r,.012,r+.034),tile,24)
    elif hat in ("cap","peak"):
        m.bulb((0,1.66,-.126),(.099,.014,.085),"grip",18,5,rotation(-9))
    spread = .129 if hat in ("beret","peak") else .112
    lean = .036 if hat=="beret" else 0
    top = 1.811 if hard else 1.785
    m.cloth([(0,1.655,-.02,.098,.114),(0,1.68,-.019,.111,.13),
             (lean,1.723,-.018,spread,.135),(lean,top-.019,-.014,.089,.099),
             (lean,top,-.012,.053,.065)],tile,20)
    m.cloth([(0,1.658,-.02,.107,.124),(0,1.688,-.019,.115,.135)],
            "linen" if hard else "elastic",20)
    if hard:
        m.rounded((0,top-.012,-.02),(.035,.054,.204),tile,.015)
    if hat in ("fire","peak","beret"):
        m.bulb((0,1.71,-.154),(.021,.026,.006),"brass")
    pivot = Vector((0,1.53,0))
    turn = rotation(-4,yaw,0)
    m.verts = [pivot+turn @ (Vector(v)-pivot) for v in m.verts]
    m.pipe((0,1.409,0),(0,1.578,-.012),.071,skin)


def workwear(m, coat, pants, stride, hat, load, hand):
    for s in (-1,1):
        x,z = s*(.135+abs(stride)*.24),s*stride
        toe = rotation(0,-s*12)
        m.rounded((x+s*.012,.023,z-.05),(.15,.046,.301),"sole",.014,toe,cut=.042)
        m.bulb((x+s*.014,.075,z-.061),(.077,.062,.149),"boot",14,7,toe)
        m.pipe((x,.065,z),(x,.225,z),.078,"leather",.071)
        for y in (.112,.133,.154):
            m.block((x,y,z-.074),(.084,.009,.013),"strap")
        garment(m,[(x,.18,z,.074,.08),(x,.214,z,.086,.09),(x,.25,z,.076,.084),
                   (x,.353,z*.84,.085,.094),(s*.127,.48,z*.62-.039,.077,.09),
                   (s*.125,.53,z*.58-.048,.083,.092),(s*.12,.565,z*.51-.038,.091,.096),
                   (s*.104,.748,z*.25,.101,.112),(s*.093,.927,0,.099,.12),
                   (s*.087,.986,0,.091,.106)],pants,14,.005)
        if hat=="fire":
            m.pipe((x,.28,z*.94),(x,.323,z*.87),.096,"linen")
    garment(m,[(0,.867,0,.183,.133),(0,.901,0,.203,.151),(0,1.01,0,.18,.13),
               (0,1.065,0,.19,.142),(0,1.11,0,.178,.133),(0,1.28,-.01,.213,.148),
               (0,1.385,-.013,.224,.133),(0,1.43,-.006,.18,.117),
               (0,1.463,0,.084,.087)],coat,22,.004)
    m.cloth([(0,.974,0,.192,.142),(0,1.027,0,.19,.142)],"leather",20)
    m.rounded((0,1,-.145),(.074,.047,.019),"brass",.006)
    m.tube([(0,1.029,-.14),(0,1.29,-.161),(0,1.39,-.148),(0,1.45,-.095)],.006,"zip")
    m.cloth([(0,1.413,0,.124,.127),(0,1.479,0,.097,.106),
             (0,1.508,0,.104,.108)],"scarf",18)
    for s in (-1,1):
        tilt = rotation(0,-s*21)
        m.rounded((s*.099,1.258,-.136),(.123,.13,.039),coat,.012,tilt)
        m.rounded((s*.1,1.302,-.15),(.129,.041,.026),"flap",.007,tilt)
        m.bulb((s*.1,1.295,-.166),(.009,.009,.006),"buckle")
        if hand=="strap":
            m.tube([(s*.129,1.127,.161),(s*.143,1.375,.122),(s*.132,1.45,0),
                    (s*.132,1.383,-.126),(s*.135,1.24,-.154),(s*.159,1.08,-.071)],.023,"strap",9)
    if hand=="strap":
        m.rounded((0,1.24,.212),(.332,.433,.208),"bag",.043)
        m.rounded((0,1.33,.312),(.321,.136,.047),"canvas",.019)
        if load!="radio":
            m.pipe((-.207,1.466,.218),(.207,1.466,.218),.078,"roll")
            for x in (-.123,.123):
                m.pipe((x-.014,1.466,.218),(x+.014,1.466,.218),.082,"web")
    if hat=="fire":
        m.cloth([(0,.907,0,.207,.155),(0,.949,0,.201,.152)],"linen",22)
    if load=="aid":
        panel(m,(-.097,1.251,-.163),.086,.081,"Medic",rotation(0,21))


def arm(m, s, coat, pose):
    shoulder = Vector((s*.208,1.363,-.013))
    elbow, grip = {
        "strap": ((.31,1.074,-.08),(.137,1.296,-.201)),
        "hip": ((.365,1.134,.108),(.201,1.015,-.133)),
        "belt": ((.275,1.087,-.08),(.051,1.065,-.199)),
        "down": ((.289,1.064,.023),(.308,.779,-.108)),
        "raised": ((.289,1.072,-.051),(.281,1.208,-.351)),
        "radio": ((.294,1.124,-.18),(.127,1.412,-.248)),
        "carry": ((.28,1.057,-.041),(.316,.762,-.095)),
    }[pose]
    e,g = Vector(elbow),Vector(grip)
    e.x *= s
    g.x *= s
    wrist = g.lerp(e,.215)
    m.bulb(shoulder,(.079,.082,.092),coat,14,7)
    m.tube([shoulder,shoulder.lerp(e,.34),shoulder.lerp(e,.75),e,e.lerp(wrist,.18),
            e.lerp(wrist,.55),e.lerp(wrist,.81),wrist],
           [.078,.083,.072,.069,.073,.062,.064,.048],coat,14)
    m.pipe(wrist,wrist.lerp(e,.161),.052,"elastic",.063)
    if s<0:
        a,b = shoulder.lerp(e,.312),shoulder.lerp(e,.592)
        m.pipe(a,b,.088,"brass",.084,n=18)
        for t in (.22,.5,.78):
            m.pipe(a.lerp(b,t-.064),a.lerp(b,t+.064),.089-t*.004,"linen",n=18)
    m.pipe(wrist,g,.04,"glove",.045)
    m.bulb(g,(.046,.054,.05),"glove",12)
    for j in range(4):
        m.bulb(g+Vector((-.029*s,0,(j-1.5)*.02)),(.021,.039,.013),"glove")
    m.bulb(g+Vector((-.019*s,.031,-.027)),(.026,.022,.033),"leather")
    return g


def cargo(m, load, g):
    x,y,z = g
    if load in ("staff","flag"):
        m.pipe((x,.002 if load=="staff" else .97,z),(x,1.764,z),.018,"wood")
        if load=="flag":
            m.hull([(dx,.194,.009,0,dx*.32,dz) for dx,dz in
                    ((0,0),(.11,-.041),(.22,.016),(.33,-.025))],
                   "brass",rot=rotation(0,0,-90),origin=(x,1.652,z))
        else:
            m.pipe((x,.001,z),(x,.084,z),.021,"metal")
            m.bulb((x,1.76,z),(.031,.033,.031),"leather")
    elif load=="radio":
        m.rounded((x-.033,y+.046,z),(.065,.166,.058),"carbon",.009)
        m.pipe((x-.049,y+.11,z),(x-.049,y+.26,z),.005,"radio")
        m.pipe((.139,1.41,.221),(.197,1.947,.25),.006,"carbon",.003)
        m.tube([(x,y,z),(.114,1.281,-.193),(.19,1.42,-.09),(.151,1.465,.111),
                (.118,1.387,.237)],.006,"carbon")
    elif load in ("plans","mail"):
        for i in (-1,0,1):
            p = g+Vector((.039*i,0,0))
            m.pipe(p+Vector((0,-.14,.066)),p+Vector((0,.22,-.102)),.021,"linen",n=14)
        m.rounded((x,y+.081,z-.039),(.128,.026,.051),"leather",.006,rotation(-25))
        if load=="mail":
            m.tube([(.184,1.423,0),(.09,1.34,-.16),(-.097,1.117,-.133),(-.186,1,.031),
                    (-.058,1.24,.146),(.184,1.423,0)],.019,"leather")
            m.rounded((-.182,.916,.139),(.141,.25,.264),"bag",.025)
            m.rounded((-.248,.958,.139),(.036,.115,.268),"leather",.012)
    elif load in ("line","wire","hose"):
        tile = {"line":"dust","wire":"carbon","hose":"canvas"}[load]
        for i in range(4):
            m.tube([(x+(i-1.5)*.024,y-.163+.163*cos(j*pi/14),z+.136*sin(j*pi/14))
                    for j in range(29)],.013,tile,8)
        m.pipe((x,y-.302,z),(x,y-.36,z),.054,"leather")
        if load=="hose":
            m.pipe((x,y-.344,z),(x,y-.426,z),.039,"brass",.046)
    else:
        m.tube([(x,y-.115,z-.092),(x,y,z-.061),(x,y,z+.061),(x,y-.115,z+.092)],.012,"grip")
        if load in ("pail","tree","oil"):
            m.pipe((x,y-.337,z),(x,y-.104,z),.083,"metal",.105,"lining",n=18)
            m.pipe((x,y-.128,z),(x,y-.108,z),.109,"steel",cap="lining",n=18)
            if load=="tree":
                m.pipe((x,y-.117,z-.051),(x,y+.38,z-.192),.012,"wood",.004)
                for j in range(5):
                    m.pipe((x,y+.033+j*.066,z-.095-j*.019),(x,y+.2+j*.054,z-.145-j*.015),
                           .108-j*.016,"leaf",.007)
            if load=="oil":
                m.pipe((x,y-.16,z-.072),(x,y-.039,z-.253),.034,"steel",.014)
        elif load=="lamp":
            m.pipe((x,y-.31,z),(x,y-.111,z),.064,"lamp")
            for h in (.114,.318):
                m.pipe((x,y-h-.021,z),(x,y-h+.021,z),.086,"metal",.076)
            for s in (-1,1):
                m.pipe((x,y-.31,z+s*.071),(x,y-.109,z+s*.071),.009,"metal")
        else:
            tile,w,h,d = {"aid":("linen",.161,.24,.334),"tools":("metal",.178,.196,.41),
                          "trunk":("leather",.181,.304,.451),"folio":("bag",.092,.267,.37)}[load]
            m.rounded((x,y-.1-h/2,z),(w,h,d),tile,.02)
            m.rounded((x,y-.125,z),(w+.006,.052,d+.007),"strap",.009)
            for dz in (-.111,.111):
                m.rounded((x+w/2,y-.153,z+dz),(.017,.052,.034),"brass",.005)
            if load=="aid":
                panel(m,(x+w/2+.005,y-.232,z),.136,.136,"Medic",rotation(0,-90))
                panel(m,(x,y-.231,z-d/2-.005),.102,.102,"Medic")


def models():
    for name,coat,pants,hat,look,load,hand,yaw,stride,height in CREWS:
        m = Model("Free"+name,UNIFORM)
        portrait(m,look,hat,yaw,coat)
        workwear(m,coat,pants,stride,hat,load,hand)
        if name in ("FerryDeckhand","RiverPilot"):
            for s in (-1,1):
                m.rounded((s*.105,1.252,-.157),(.162,.354,.103),"brass",.033,rotation(0,-s*18))
                m.block((s*.103,1.364,-.213),(.089,.043,.009),"linen",rot=rotation(0,-s*18))
                m.tube([(s*.109,1.391,-.154),(s*.11,1.438,0),(s*.11,1.382,.086)],.046,"brass")
            for y in (1.177,1.248):
                m.rounded((0,y,-.214),(.311,.029,.018),"web",.006)
        if name in ("GarageHand","DieselFitter","MillHand"):
            m.cloth([(0,.682,.002,.223,.169),(0,.92,0,.212,.162),
                     (0,1.062,0,.197,.151)],"leather",20)
            m.rounded((0,1.209,-.162),(.261,.346,.024),"leather",.009)
            for s in (-1,1):
                m.bar((s*.103,1.35,-.17),(s*.124,1.45,-.041),.039,.012,"strap")
            m.rounded((0,1.14,-.18),(.203,.112,.024),"bag",.01)
        arm(m,-1,coat,hand)
        pose = "raised" if load in ("flag","staff","plans","mail","tree") else "carry"
        cargo(m,load,arm(m,1,coat,"radio" if load=="radio" else pose))
        m.verts = [Vector(v)*(height/1.785) for v in m.verts]
        yield m
