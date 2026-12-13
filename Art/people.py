"""Alder Reach infantry. Metres, Y up, -Z forward, before conversion to Blender."""
from math import cos, pi, sin
from random import Random

import numpy as np
from PIL import Image, ImageDraw
from mesh import Atlas, Model, MODELS, rotation
from mathutils import Vector
from paint import noise, rgb

# Each row is a fabric or hardware finish, with the same UVs on both teams.
PALETTE = {
    "cloth": ("b69f79","525b3d"), "lid": ("c2ab83","616946"),
    "canvas": ("97815d","3e4835"), "web": ("6f6047","2e3527"),
    "tape": ("227fec","f64c21"), "pad": ("605641","353829"),
    "sole": ("302c27","242521"), "leather": ("776046","484539"),
    "patch": ("e8dfca","e8dfca"), "molle": ("948060","464c34"),
    "pocket": ("a18a65","515840"), "flap": ("b09a77","5f6745"),
    "buckle": ("393930","272d27"), "scarf": ("695842","373f31"),
    "glove": ("534738","282b25"), "lining": ("493f31","24261f"),
    "carbon": ("252729","252729"), "metal": ("414541","414541"),
    "lens": ("192527","192527"), "light": ("a3b5aa","a3b5aa"),
    "face": ("bb805a","ae7552"), "shade": ("82513c","7a4f39"),
    "wood": ("936134","836035"), "edge": ("989077","757668"),
    "leaf": ("7a7947","444e2d"), "dust": ("c4b18c","7a7c57"),
    "bag": ("86724e","404835"), "zip": ("59503c","272b21"),
    "grip": ("332f28","21201e"), "radio": ("414238","242824"),
    "trim": ("baa479","767a55"), "glass": ("45595a","45595a")
}
UNIFORM = Atlas("Uniform", PALETTE)
SIDES = (("L",-1), ("R",1))


def paint_uniform():
    """Layer irregular islands of dye, weave, sun-faded ridges and stitched webbing."""
    n = 256
    y,x = np.mgrid[:n,:n]
    for team, suffix in enumerate(("", "_Rival")):
        rng = np.random.default_rng(743)
        sheet = Image.new("RGB",(8*n,4*n))
        for i,(key,pair) in enumerate(PALETTE.items()):
            base = rgb(pair[team])
            pixels = np.broadcast_to(base,(n,n,3)).copy()
            if key in ("cloth","lid","bag"):
                colors = (("868254","876748","c1b58b","514733","e1cca0"),
                          ("374532","605139","74794f","262b23","92906a"))[team]
                for k,tint in enumerate(colors):
                    cells = (9,13,16,22,34)[k]
                    dye = noise(rng,n,n,cells,2*cells) + .39*noise(rng,n,n,48,52)
                    mask = np.clip((dye-(.08,.21,.26,.63,.68)[k])*14,0,1)
                    pixels += mask[:,:,None]*(rgb(tint)-pixels)*(.33 if key=="bag" else .89)
            value = rng.normal(0,3.5,(n,n)) + 6*noise(rng,n,n,7,8)
            value += 2.1*np.cos((x+y)*pi*.78)
            if key in ("cloth","scarf","lid","bag"):
                folds = noise(rng,n,n,5,23)
                value += folds*12 - 22*np.exp(-((folds+.6)/.14)**2)
                value -= 24*np.exp(-((y-18)/21)**2)
            if key in ("molle","pocket","web","flap","pad","tape","leather","grip"):
                edge = np.minimum.reduce([x-17,y-17,238-x,238-y])
                value += np.interp(edge,[0,4,8,14,28],[-30,7,-9,4,0])
                value += 22*((abs(edge-10)<1.5)&((x+y)%10<6))
            if key=="molle":
                value += np.interp((y-18)%44,[0,5,14,17,20,42],[-19,-7,-18,17,5,2])
                value -= 25*(((x-18)%36<3)&((y-18)%44>16))
            if key=="lens":
                value += np.interp(y,[0,58,79,102,147,230],[0,22,41,2,-10,5])
            if key in ("metal","carbon","buckle"):
                value += 20*(np.minimum.reduce((x,y,255-x,255-y))<23)
            tile = Image.fromarray(np.clip(pixels+value[:,:,None],0,255).astype("uint8"))
            draw = ImageDraw.Draw(tile)
            if key=="patch":
                draw.rectangle((21,21,234,234),outline="#ae9f83",width=5)
                for a,b in ((36,95),(95,36)):
                    draw.rectangle((a,b,255-a,255-b),fill="#bd2417")
            if key=="pocket":
                draw.line((19,70,126,86,236,70),fill="#302b22",width=8)
                draw.line((19,65,126,81,236,65),fill="#b2a27c" if not team else "#797858",width=3)
            sheet.paste(tile,(i%8*n,i//8*n))
        sheet.save(MODELS/f"Uniform{suffix}.png")


def garment(part, rows, tile, count=10, rumple=0):
    start = len(part.verts)
    part.cloth(rows,tile,count)
    # Offset alternating folds along the bias so the trouser knees don't concertina.
    if rumple:
        for j in range(1,len(rows)-1):
            for i in range(count):
                k = start + count*j+i
                x,y,z = part.verts[k]
                a = 2*pi*i/count + j*1.7
                part.verts[k] = x+rumple*cos(a), y+rumple*sin(a)*1.6, z+rumple*sin(a*2)


def legs(m,side,s):
    x = .098*s
    thigh = m.joint("Leg"+side,(x,.95,0))
    shin = m.joint("Shin"+side,(x,.52,0))
    foot = m.joint("Foot"+side,(x,.095,0))
    m.joint("Toe"+side,(x,.036,-.112))
    # One uninterrupted trouser surface across the knee and boot cuff.
    garment(thigh,[(x,y,z,w,d) for y,z,w,d in (
        (.179,.003,.063,.071),(.216,.002,.078,.084),
        (.269,.009,.081,.087),(.35,.018,.084,.094),(.432,.007,.073,.079),
        (.473,.002,.08,.087),(.52,0,.082,.091),(.568,0,.083,.089),
        (.593,-.005,.093,.104),(.686,.004,.097,.106),
        (.81,.009,.106,.123),(.922,.002,.101,.113),(.976,0,.081,.102))],"cloth",8,.005)
    thigh.block((s*.183,.728,.019),(.065,.162,.143),"pocket",.018,rotation(-6))
    thigh.block((s*.187,.793,.012),(.07,.044,.151),"flap",.012,rotation(-6))
    shin.bulb((x,.519,-.078),(.076,.1,.04),"pad",7,4)
    shin.block((x,.516,-.115),(.091,.043,.009),"web")
    garment(foot,[(x,y,z,w,d) for y,z,w,d in (
        (.002,-.053,.064,.135),(.033,-.055,.069,.14),(.073,-.054,.069,.139),
        (.101,-.025,.064,.107),(.146,.004,.058,.078),(.226,.006,.065,.077))],"leather",8)
    foot.block((x,.018,-.052),(.14,.036,.28),"sole",.04)
    foot.block((x,.128,-.085),(.087,.089,.018),"molle",rot=rotation(28))
    foot.block((x,.183,-.056),(.114,.026,.054),"web")


def arms(m,side,s,role):
    x = s*.223
    m.joint("Clavicle"+side,(s*.042,1.404,0))
    sleeve = m.joint("Arm"+side,(x,1.422,0))
    m.joint("Forearm"+side,(x,1.107,0))
    hand = m.joint("Hand"+side,(x,.837,0))
    garment(sleeve,[(x,y,z,w,d) for y,z,w,d in (
        (.84,0,.048,.052),(.888,0,.061,.061),
        (.97,0,.066,.073),(1.043,0,.074,.076),(1.083,.005,.064,.069),
        (1.113,.004,.07,.077),(1.152,0,.069,.071),
        (1.237,0,.074,.082),(1.336,0,.088,.097),(1.404,0,.097,.109),
        (1.461,0,.079,.083),(1.487,0,.045,.052))],"cloth",8,.004)
    sleeve.pipe((x,.844,0),(x,.884,0),.061,"web",n=8)
    garment(sleeve,[(x,1.268,0,.088,.098),(x,1.356,0,.099,.108)],"tape",10)
    if role=="Medic":
        sleeve.block((s*.318,1.319,0),(.017,.076,.07),"patch")
    if role=="Guard":
        sleeve.bulb((s*.242,1.406,0),(.105,.101,.122),"pad",6,3)
    garment(hand,[(x,.716,0,.029,.039),(x,.739,0,.046,.053),
                  (x,.798,0,.048,.055),(x,.851,0,.04,.043)],"glove",6)
    hand.bulb((x-s*.036,.792,-.028),(.023,.043,.026),"grip",5,3)
    hand.block((x+s*.036,.774,0),(.018,.05,.074),"pad")
    for i in range(4):
        hand.block((x-s*.03,.756,-.033+i*.022),(.039,.062,.019),"glove",rot=rotation(0,0,-17*s))


def headgear(m,role):
    neck = m.joint("Neck",(0,1.462,0))
    garment(neck,[(0,1.416,0,.107,.103),(0,1.507,-.008,.096,.094),
                  (0,1.584,-.009,.087,.102)],"scarf")
    h = m.joint("Head",(0,1.531,-.012))
    skin = "shade" if role in ("Engineer","Scout") else "face"
    garment(h,[(0,1.532,-.05,.057,.066),(0,1.571,-.043,.081,.093),
               (0,1.62,-.034,.092,.113),(0,1.668,-.027,.095,.113),
               (0,1.731,-.021,.091,.096)],skin,10)
    h.bulb((0,1.627,-.142),(.02,.036,.023),skin,6,3)
    garment(h,[(0,1.506,-.015,.085,.085),(0,1.534,-.032,.099,.117),
               (0,1.567,-.047,.096,.122),(0,1.59,-.046,.088,.109)],"scarf",9,.004)
    for s in (-1,1):
        # Wraparound lenses, ear defenders and chin straps.
        tilt = rotation(-6,-s*19)
        h.block((s*.047,1.658,-.134),(.103,.05,.027),"carbon",.007,tilt)
        h.block((s*.046,1.658,-.148),(.09,.039,.014),"lens",.005,tilt)
        h.bar((s*.09,1.659,-.113),(s*.099,1.66,-.036),.012,.018,"carbon")
        h.bar((s*.095,1.656,-.056),(s*.058,1.553,-.126),.014,.018,"web")
        h.bulb((s*.108,1.635,-.01),(.032,.063,.052),"buckle",7,4)
        h.block((s*.132,1.636,-.01),(.022,.073,.068),"pad")
        h.bar((s*.133,1.647,.015),(s*.123,1.715,-.006),.01,.017,"metal")
    h.pipe((.128,1.612,-.046),(.079,1.574,-.164),.005,"carbon",n=5)
    h.bar((.079,1.574,-.164),(.027,1.578,-.171),.013,.017,"carbon")
    garment(h,[(0,1.681,-.025,.123,.151),(0,1.718,-.02,.128,.158),
               (0,1.769,-.017,.117,.14),(0,1.81,-.015,.084,.104),
               (0,1.828,-.01,.05,.065)],"lid",12)
    garment(h,[(0,1.675,-.025,.129,.158),(0,1.694,-.025,.132,.161)],"web",12)
    garment(h,[(0,1.692,-.022,.129,.16),(0,1.745,-.02,.128,.157)],"tape",12)
    h.block((0,1.729,-.18),(.064,.066,.018),"buckle",.006,rotation(-13))
    h.block((0,1.726,-.192),(.038,.034,.018),"metal")
    for s in (-1,1):
        h.block((s*.125,1.701,-.017),(.017,.023,.14),"web")
    h.block((0,1.735,.135),(.098,.048,.031),"web")
    h.block((0,1.829,-.014),(.084,.009,.116),"patch" if role=="Medic" else "tape")
    if role=="Scout":
        rng = Random(47)
        for i in range(28):
            a = i*pi/14
            p = Vector((.103*cos(a),1.771,.121*sin(a)-.018))
            b = Vector((.177*cos(a),rng.uniform(1.671,1.769),.199*sin(a)-.014))
            h.frond(p,b,(.021*sin(a),.018,-.021*cos(a)),rng.choice(("leaf","dust","bag","pad")))
    if role=="Medic":
        h.block((0,1.749,.157),(.09,.081,.009),"patch",rot=rotation(13))


def carrier(m,role):
    m.joint("Spine",(0,1.037,0))
    chest = m.joint("Chest",(0,1.239,0))
    garment(m,[(0,.86,.01,.138,.095),(0,.922,.013,.192,.128),
                (0,.998,0,.176,.112),(0,1.084,0,.158,.111),
                (0,1.22,0,.183,.129),(0,1.35,0,.208,.135),
                (0,1.411,0,.221,.113),(0,1.468,0,.15,.094)],"cloth",12)
    m.block((0,1.003,0),(.366,.062,.264),"web",.073)
    m.block((0,1.003,-.135),(.074,.041,.015),"buckle")
    for s in (-1,1):
        m.block((s*.174,.966,.047),(.085,.119,.134),"pocket",.018)
        chest.bar((s*.115,1.322,-.148),(s*.132,1.47,-.089),.071,.043,"web")
        chest.bar((s*.132,1.47,-.106),(s*.124,1.459,.121),.069,.048,"flap")
        chest.block((s*.127,1.419,-.122),(.074,.033,.043),"buckle")
    chest.hull([(1.062,.349,.275,.056,0,0),(1.316,.397,.317,.07,0,0),
                (1.422,.294,.258,.049,0,0)],"molle")
    for i in range(3 if role=="Scout" else 4):
        x = (i-1.5)*.078
        chest.block((x,1.17,-.17),(.076,.156,.065),"pocket",.009)
        chest.block((x,1.209,-.201),(.068,.051,.017),"flap")
        chest.block((x,1.185,-.213),(.019,.046,.007),"web")
    chest.block((.053,1.337,-.16),(.091,.064,.015),"patch" if role=="Medic" else "tape")
    chest.block((-.123,1.347,-.157),(.055,.075,.041),"radio",.006,rotation(-9,0,12))
    depth,width,top = {"Scout":(.109,.25,1.39),"Guard":(.229,.38,1.502),
                       "Medic":(.254,.395,1.518),"Engineer":(.197,.349,1.438)}.get(role,(.16,.318,1.442))
    z = .123+depth*.5
    chest.hull([(1.069,width*.87,depth*.87,.043,0,z),
                (1.11,width,depth,.042,0,z),(top-.062,width,depth,.046,0,z),
                (top,width*.87,depth*.83,.052,0,z)],"bag")
    back = z+depth*.5
    chest.block((0,1.245,back),(.84*width,.239,.092),"pocket",.029)
    for s in (-1,1):
        chest.bar((s*width*.32,1.098,back+.041),(s*width*.32,top-.034,back+.031),.022,.023,"web")
        chest.block((s*width*.32,1.186,back+.057),(.033,.045,.016),"buckle")
    if role!="Medic":
        chest.block((0,1.312,back+.049),(.098,.039,.008),"tape")
    if role in ("Line","Scout"):
        chest.block((-.149,1.294,.182),(.075,.221,.106),"radio")
        chest.pipe((-.147,1.385,.198),(-.217,1.874 if role=="Scout" else 1.713,.254),.007,"carbon",.004,n=5)
    if role=="Scout":
        # Break up the shoulder line without obscuring the sleeve colours.
        for s in (-1,1):
            for i in range(6):
                z = .048*i-.113
                chest.frond((s*.132,1.484,z),(s*(.321-.005*i),1.389+.018*(i%3),z+.028),
                            (0,.008,.034),("leaf","dust","bag")[i%3])
    if role=="Medic":
        chest.block((0,1.293,back+.062),(.191,.186,.017),"patch")
        chest.block((0,top,.275),(.169,.013,.174),"patch")
        for s in (-1,1):
            chest.block((s*.21,1.261,z),(.101,.235,.171),"pocket",.03)
    if role=="Engineer":
        chest.block((.155,1.176,back+.023),(.178,.222,.154),"leather",.035)
        for i in range(3):
            chest.block((.112+i*.041,1.299,back+.056),(.026,.108,.026),"metal" if i else "wood")
    if role=="Guard":
        chest.pipe((-.257,1.534,.246),(.257,1.534,.246),.094,"bag",cap="web",n=8)
        for s in (-1,1):
            chest.pipe((s*.142,1.534,.246),(s*.181,1.534,.246),.099,"web",n=8)
            chest.block((s*.197,1.153,-.051),(.111,.208,.154),"pocket")
    return chest


def props(m,role):
    # Decorative game silhouettes. Their local origin is the right glove.
    p = m.joint("Prop",(0,0,0))
    long = role in ("Guard","Scout")
    p.block((0,.068,-.091),(.063,.084,.446),"carbon")
    p.block((0,.065,.186),(.059,.091,.158),"metal",rot=rotation(6))
    p.block((0,.058,-.266),(.069,.071,.223),"metal",.011)
    p.block((0,-.01,-.093),(.055,.124,.079),"buckle",rot=rotation(11))
    p.block((0,.007,0),(.042,.109,.053),"carbon",rot=rotation(14))
    p.pipe((0,.062,-.326),(0,.062,-(.718 if long else .536)),.024 if long else .017,"carbon",n=6)
    p.pipe((0,.139,.059),(0,.139,-(.177 if role=="Scout" else .034)),.033,"carbon",cap="glass",n=8)
    p.block((0,.116,-.013),(.047,.039,.083),"metal")
    if role=="Guard":
        p.block((.039,-.017,-.122),(.163,.163,.159),"pad")
        p.block((0,.077,-.419),(.093,.091,.326),"metal")
    if role=="Scout":
        p.pipe((0,.138,-.132),(0,.138,-.226),.031,"metal",.048,"lens",n=8)
        p.pipe((0,.065,-.367),(0,.065,-.57),.035,"bag",n=7)
    spade = m.joint("Spade",(0,0,0))
    spade.pipe((0,-.53,0),(0,.16,0),.018,"wood",n=6)
    spade.block((0,.16,0),(.135,.032,.036),"grip")
    spade.hull([(-.725,.084,.024,.009,0,-.017),(-.679,.173,.029,.009,0,-.009),
                (-.523,.166,.036,.008,0,0)],"metal")
    hammer = m.joint("Mallet",(0,0,0))
    hammer.block((0,.105,0),(.03,.379,.031),"wood")
    hammer.block((0,.278,0),(.058,.065,.151),"metal")
    # A folded passenger appears only on Carry and shares the same draw call.
    load = m.joint("Passenger",(0,0,0))
    load.bar((-.211,.05,0),(.225,.051,0),.256,.318,"bag",.049)
    load.bulb((-.341,-.062,0),(.124,.137,.119),"lid",7,3)
    for s in (-1,1):
        load.bar((.181,.06,s*.08),(.353,-.253,s*.098),.139,.153,"cloth")
        load.bar((.353,-.238,s*.098),(.411,-.595,s*.09),.119,.146,"cloth")
        load.block((.455,-.611,s*.09),(.21,.109,.117),"sole")
        load.bar((-.208,.048,s*.154),(-.35,-.364,s*.174),.112,.109,"cloth")
        load.block((-.353,-.391,s*.177),(.093,.139,.091),"glove")


def trooper(role):
    m = Model(role,UNIFORM)
    m.articulated = True
    carrier(m,role)
    for side,s in SIDES:
        legs(m,side,s)
        arms(m,side,s,role)
    headgear(m,role)
    props(m,role)
    return m


def distant_person():
    m = Model("DistantPerson",UNIFORM)
    for _,s in SIDES:
        m.bar((s*.098,.94,0),(s*.153,.083,s*.139),.169,.181,"cloth")
        m.block((s*.153,.083,s*.139-.049),(.15,.166,.289),"sole")
        m.bar((s*.222,1.396,-.037),(s*.284,1.121,-.11),.16,.175,"cloth")
        m.block((s*.253,1.313,-.064),(.185,.104,.188),"tape")
        m.bar((s*.284,1.121,-.11),(s*.069,1.14+s*.056,-.376+s*.085),.117,.139,"web")
    m.block((0,1.161,-.047),(.387,.597,.326),"canvas",.056)
    m.block((0,1.254,.171),(.339,.396,.201),"bag")
    m.pipe((0,1.434,-.116),(0,1.712,-.116),.12,"scarf",n=6)
    m.pipe((0,1.637,-.116),(0,1.735,-.116),.157,"tape",n=8)
    m.pipe((0,1.735,-.116),(0,1.806,-.116),.157,"lid",.103,n=8)
    m.bar((.186,1.324,-.121),(-.269,1.003,-.703),.07,.087,"carbon")
    return m


def models():
    for role in ("Line","Scout","Medic","Engineer","Guard"):
        yield trooper(role)
    yield distant_person()
