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


class Kit:
    """One description of a soldier at two levels of detail on the same rig. The fine
    mesh doubles garment sections and ring segments, bevels hard kit and adds small
    fittings; the coarse mesh is the cheap version the game draws from further out."""
    def __init__(self, fine):
        self.fine = fine

    def n(self, count):
        return count+round(count*.5) if self.fine else count

    def rows(self, rows):
        return resample(rows, 2) if self.fine else list(rows)

    def box(self, part, p, size, tile, r=.01, rot=None, top=None):
        rot = rot or rotation()
        if self.fine:
            part.rounded(p, size, tile, r, rot, top)
        else:
            part.block(p, size, tile, min(r, *size[::2])*.9, rot, top)


def resample(rows, k):
    """Catmull-Rom between garment sections, so the fine mesh bends smoothly at joints."""
    if k <= 1 or len(rows) < 3:
        return list(rows)
    out = []
    for i in range(len(rows)-1):
        p0, p1, p2, p3 = (rows[min(max(j, 0), len(rows)-1)] for j in (i-1, i, i+1, i+2))
        for j in range(k):
            t = j/k
            out.append(tuple(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3)
                             for a, b, c, d in zip(p0, p1, p2, p3)))
    out.append(rows[-1])
    return out


def garment(part, rows, tile, count=10, rumple=0, kit=None):
    rows = kit.rows(rows) if kit else rows
    count = kit.n(count) if kit else count
    start = len(part.verts)
    part.cloth(rows,tile,count)
    # Offset alternating folds along the bias so the trouser knees don't concertina.
    if rumple:
        step = 1.7*len(rows)**-.5*3
        for j in range(1,len(rows)-1):
            for i in range(count):
                k = start + count*j+i
                x,y,z = part.verts[k]
                a = 2*pi*i/count + j*step
                part.verts[k] = x+rumple*cos(a), y+rumple*sin(a)*1.6, z+rumple*sin(a*2)


def legs(m,side,s,kit):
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
        (.81,.009,.106,.123),(.922,.002,.101,.113),(.976,0,.081,.102))],"cloth",8,.005,kit)
    # Bellowed cargo pocket with a buttoned flap.
    kit.box(thigh,(s*.181,.728,.019),(.062,.162,.143),"pocket",.018,rotation(-6))
    kit.box(thigh,(s*.188,.795,.012),(.072,.044,.153),"flap",.012,rotation(-6))
    if kit.fine:
        thigh.lathe((s*.213,.79,-.03),(s*.222,.79,-.03),[(0,.011),(1,.009)],"buckle",6,smooth=False)
        for z in (-.05,.09):
            thigh.rounded((s*.155,.73,z),(.012,.17,.014),"web",.004,rotation(-6))
    # Knee pad on its strap.
    shin.bulb((x,.519,-.08),(.077,.102,.042),"pad",kit.n(7),5 if kit.fine else 4)
    if kit.fine:
        shin.rounded((x,.519,-.118),(.05,.058,.008),"molle",.004,rotation(-4))
        garment(shin,[(x,.498,.004,.086,.095),(x,.534,.004,.086,.095)],"web",10,0,kit)
    else:
        shin.block((x,.516,-.115),(.091,.043,.009),"web")
    # Boot: laced upper, padded cuff, toe cap and a lugged sole with a heel step.
    garment(foot,[(x,y,z,w,d) for y,z,w,d in (
        (.002,-.053,.064,.135),(.033,-.055,.069,.14),(.073,-.054,.069,.139),
        (.101,-.025,.064,.107),(.146,.004,.058,.078),(.226,.006,.065,.077))],"leather",8,0,kit)
    if kit.fine:
        foot.rounded((x,.017,-.105),(.142,.034,.17),"sole",.012)
        foot.rounded((x,.022,.035),(.13,.044,.1),"sole",.012)
        foot.bulb((x,.055,-.155),(.064,.045,.052),"leather",10,4)
        foot.rounded((x,.128,-.083),(.072,.095,.02),"molle",.008,rotation(28))
        for i in range(4):
            foot.rounded((x,.093+i*.026,-.083-.013*i),(.084,.007,.012),"web",.003,rotation(28))
        garment(foot,[(x,.168,.004,.067,.083),(x,.21,.006,.072,.086),(x,.232,.006,.068,.081)],"pad",8,0,kit)
    else:
        foot.block((x,.018,-.052),(.14,.036,.28),"sole",.04)
        foot.block((x,.128,-.085),(.087,.089,.018),"molle",rot=rotation(28))
        foot.block((x,.183,-.056),(.114,.026,.054),"web")


def arms(m,side,s,role,kit):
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
        (1.461,0,.079,.083),(1.487,0,.045,.052))],"cloth",8,.004,kit)
    if kit.fine:
        garment(sleeve,[(x,.846,0,.052,.056),(x,.866,0,.06,.063),(x,.886,0,.063,.064)],"web",8,0,kit)
        # Elbow pad behind the joint, and a sleeve pocket under the ID band.
        sleeve.bulb((x,1.1,.055),(.052,.058,.026),"pad",10,4)
        sleeve.rounded((x+s*.078,1.205,-.004),(.022,.075,.07),"pocket",.008)
        sleeve.rounded((x+s*.09,1.232,-.004),(.01,.022,.072),"flap",.004)
    else:
        sleeve.pipe((x,.844,0),(x,.884,0),.061,"web",n=8)
    garment(sleeve,[(x,1.268,0,.088,.098),(x,1.356,0,.099,.108)],"tape",10,0,kit)
    if role=="Medic":
        sleeve.block((s*.318,1.319,0),(.017,.076,.07),"patch")
    if role=="Guard":
        sleeve.bulb((s*.242,1.406,0),(.105,.101,.122),"pad",kit.n(6),4 if kit.fine else 3)
    garment(hand,[(x,.716,0,.029,.039),(x,.739,0,.046,.053),
                  (x,.798,0,.048,.055),(x,.851,0,.04,.043)],"glove",6,0,kit)
    hand.bulb((x-s*.036,.792,-.028),(.023,.043,.026),"grip",kit.n(5),3)
    kit.box(hand,(x+s*.036,.774,0),(.018,.05,.074),"pad",.006)
    for i in range(4):
        z = -.033+i*.022
        if kit.fine:
            hand.rounded((x-s*.029,.768,z),(.036,.044,.019),"glove",.007,rotation(0,0,-17*s))
            hand.rounded((x-s*.044,.73,z),(.03,.04,.017),"glove",.006,rotation(0,0,-38*s))
            hand.rounded((x+s*.04,.79,z),(.008,.02,.017),"pad",.003)
        else:
            hand.block((x-s*.03,.756,z),(.039,.062,.019),"glove",rot=rotation(0,0,-17*s))


def headgear(m,role,kit):
    neck = m.joint("Neck",(0,1.462,0))
    garment(neck,[(0,1.416,0,.107,.103),(0,1.507,-.008,.096,.094),
                  (0,1.584,-.009,.087,.102)],"scarf",10,0,kit)
    h = m.joint("Head",(0,1.531,-.012))
    skin = "shade" if role in ("Engineer","Scout") else "face"
    garment(h,[(0,1.532,-.05,.057,.066),(0,1.571,-.043,.081,.093),
               (0,1.62,-.034,.092,.113),(0,1.668,-.027,.095,.113),
               (0,1.731,-.021,.091,.096)],skin,10,0,kit)
    h.bulb((0,1.627,-.142),(.02,.036,.023),skin,kit.n(6),3)
    garment(h,[(0,1.506,-.015,.085,.085),(0,1.534,-.032,.099,.117),
               (0,1.567,-.047,.096,.122),(0,1.59,-.046,.088,.109)],"scarf",9,.004,kit)
    for s in (-1,1):
        # Wraparound lenses, ear defenders and chin straps.
        tilt = rotation(-6,-s*19)
        kit.box(h,(s*.047,1.658,-.134),(.103,.05,.027),"carbon",.009,tilt)
        kit.box(h,(s*.046,1.658,-.148),(.09,.039,.014),"lens",.006,tilt)
        h.bar((s*.09,1.659,-.113),(s*.099,1.66,-.036),.012,.018,"carbon")
        h.bar((s*.095,1.656,-.056),(s*.058,1.553,-.126),.014,.018,"web")
        if kit.fine:
            h.lathe((s*.09,1.635,-.01),(s*.142,1.635,-.01),
                    [(0,.046),(.25,.056),(.75,.058),(.92,.052),(1,.04)],"buckle",14)
            h.lathe((s*.075,1.635,-.01),(s*.095,1.635,-.01),[(0,.048),(1,.05)],"pad",14)
        else:
            h.bulb((s*.108,1.635,-.01),(.032,.063,.052),"buckle",7,4)
            h.block((s*.132,1.636,-.01),(.022,.073,.068),"pad")
        h.bar((s*.133,1.647,.015),(s*.123,1.715,-.006),.01,.017,"metal")
    if kit.fine:
        h.tube([(.128,1.612,-.046),(.114,1.592,-.112),(.079,1.574,-.164)],.0055,"carbon",5)
        h.rounded((.05,1.577,-.169),(.04,.017,.02),"carbon",.007)
    else:
        h.pipe((.128,1.612,-.046),(.079,1.574,-.164),.005,"carbon",n=5)
        h.bar((.079,1.574,-.164),(.027,1.578,-.171),.013,.017,"carbon")
    # Helmet shell in its cover, a rolled rim, the team band, side rails, a front
    # mount and a rear counterweight pouch.
    garment(h,[(0,1.681,-.025,.123,.151),(0,1.718,-.02,.128,.158),
               (0,1.769,-.017,.117,.14),(0,1.81,-.015,.084,.104),
               (0,1.828,-.01,.05,.065),(0,1.834,-.009,.012,.016)][:6 if kit.fine else 5],"lid",12,0,kit)
    garment(h,[(0,1.672,-.025,.13,.16),(0,1.684,-.025,.135,.165),(0,1.697,-.025,.13,.159)],"web",12,0,kit)
    garment(h,[(0,1.697,-.022,.13,.161),(0,1.745,-.02,.129,.158)],"tape",12,0,kit)
    kit.box(h,(0,1.729,-.18),(.064,.066,.018),"buckle",.008,rotation(-13))
    kit.box(h,(0,1.726,-.192),(.038,.034,.018),"metal",.006)
    if kit.fine:
        for s in (-1,1):
            h.rounded((s*.131,1.716,-.02),(.012,.022,.17),"carbon",.004,rotation(0,0,s*10))
            for z in (-.07,.03):
                h.rounded((s*.137,1.716,z),(.008,.014,.018),"metal",.003)
        h.rounded((0,1.732,.142),(.1,.052,.036),"pocket",.012,rotation(16))
        h.rounded((0,1.759,.149),(.1,.012,.038),"flap",.005,rotation(16))
        h.rounded((0,1.83,-.014),(.084,.01,.116),"patch" if role=="Medic" else "tape",.004)
    else:
        for s in (-1,1):
            h.block((s*.125,1.701,-.017),(.017,.023,.14),"web")
        h.block((0,1.735,.135),(.098,.048,.031),"web")
        h.block((0,1.829,-.014),(.084,.009,.116),"patch" if role=="Medic" else "tape")
    if role=="Scout":
        rng = Random(47)
        for i in range(28 if kit.fine else 18):
            a = i*pi/(14 if kit.fine else 9)
            p = Vector((.103*cos(a),1.771,.121*sin(a)-.018))
            b = Vector((.177*cos(a),rng.uniform(1.671,1.769),.199*sin(a)-.014))
            h.frond(p,b,(.021*sin(a),.018,-.021*cos(a)),rng.choice(("leaf","dust","bag","pad")))
    if role=="Medic":
        h.block((0,1.749,.157),(.09,.081,.009),"patch",rot=rotation(13))


def carrier(m,role,kit):
    m.joint("Spine",(0,1.037,0))
    chest = m.joint("Chest",(0,1.239,0))
    if role in ("AntiArmor","AirGuard"):
        tall=role=="AirGuard"
        kit.box(chest,(0,1.32,.275),(.36,.58 if tall else .4,.22),"bag",.04)
        for x in (-.115,.115):
            kit.box(chest,(x,1.32,.392),(.038,.55 if tall else .39,.012),"web",.004)
        kit.box(chest,(0,1.42,.405),(.28,.05,.014),"tape",.004)
        if tall:
            kit.box(chest,(0,1.33,.405),(.28,.05,.014),"tape",.004)
    garment(m,[(0,.86,.01,.138,.095),(0,.922,.013,.192,.128),
                (0,.998,0,.176,.112),(0,1.084,0,.158,.111),
                (0,1.22,0,.183,.129),(0,1.35,0,.208,.135),
                (0,1.411,0,.221,.113),(0,1.468,0,.15,.094)],"cloth",12,0,kit)
    # Riggers belt with its buckle and hip pouches.
    if kit.fine:
        garment(m,[(0,.972,.001,.186,.13),(0,1.003,0,.19,.134),(0,1.034,0,.185,.128)],"web",12,0,kit)
        m.rounded((0,1.003,-.137),(.078,.045,.02),"buckle",.006)
        m.rounded((0,1.003,-.149),(.04,.02,.008),"metal",.003)
        # Canteen on the back of the left hip.
        m.lathe((-.15,.905,.11),(-.15,1.045,.11),[(0,.035),(.08,.048),(.85,.048),(.95,.04),(1,.018)],"bag",14)
        m.lathe((-.15,1.045,.11),(-.15,1.07,.11),[(0,.017),(1,.017)],"metal",8)
    else:
        m.block((0,1.003,0),(.366,.062,.264),"web",.073)
        m.block((0,1.003,-.135),(.074,.041,.015),"buckle")
    for s in (-1,1):
        kit.box(m,(s*.174,.966,.047),(.085,.119,.134),"pocket",.018)
        if kit.fine:
            m.rounded((s*.178,1.022,.047),(.09,.03,.138),"flap",.01)
        chest.bar((s*.115,1.322,-.148),(s*.132,1.47,-.089),.071,.043,"web",.012 if kit.fine else 0)
        chest.bar((s*.132,1.47,-.106),(s*.124,1.459,.121),.069,.048,"flap",.014 if kit.fine else 0)
        kit.box(chest,(s*.127,1.419,-.122),(.074,.033,.043),"buckle",.008)
    # Plate carrier: a padded wrap, proud front and back plates and side cummerbund.
    if kit.fine:
        chest.hull([(1.062,.349,.275,.07,0,0),(1.085,.372,.292,.088,0,0),(1.2,.392,.312,.095,0,0),
                    (1.316,.397,.317,.092,0,0),(1.39,.34,.284,.08,0,0),(1.422,.294,.258,.062,0,0)],"molle")
        chest.rounded((0,1.25,-.152),(.29,.3,.034),"molle",.016)
        chest.rounded((0,1.25,.152),(.29,.3,.034),"molle",.016)
        for s in (-1,1):
            chest.rounded((s*.193,1.17,0),(.02,.11,.2),"web",.006)
            for y in (1.13,1.2):
                chest.rounded((s*.2,y,0),(.008,.016,.21),"buckle",.003)
    else:
        chest.hull([(1.062,.349,.275,.056,0,0),(1.316,.397,.317,.07,0,0),
                    (1.422,.294,.258,.049,0,0)],"molle")
    front = -.185 if kit.fine else -.17
    for i in range(3 if role=="Scout" else 4):
        x = (i-1.5)*.078
        kit.box(chest,(x,1.17,front),(.074,.156,.065),"pocket",.012)
        kit.box(chest,(x,1.212,front-.031),(.068,.05,.017),"flap",.006)
        kit.box(chest,(x,1.188,front-.044),(.019,.046,.007),"web",.003)
        if kit.fine:
            chest.rounded((x,1.254,front-.004),(.05,.024,.04),"carbon",.006)
    kit.box(chest,(.053,1.337,-.165),(.091,.064,.015),"patch" if role=="Medic" else "tape",.005)
    kit.box(chest,(-.123,1.347,-.162),(.055,.075,.041),"radio",.008,rotation(-9,0,12))
    if kit.fine:
        chest.tube([(-.123,1.385,-.17),(-.13,1.43,-.16),(-.14,1.47,-.12),(-.16,1.48,-.07)],.006,"carbon",5)
        # Tourniquet on the left strap.
        chest.lathe((-.15,1.38,-.145),(-.11,1.38,-.15),[(0,.016),(1,.016)],"grip",8)
    depth,width,top = {"Scout":(.109,.25,1.39),"Guard":(.229,.38,1.502),
                       "Medic":(.254,.395,1.518),"Engineer":(.197,.349,1.438)}.get(role,(.16,.318,1.442))
    z = .123+depth*.5
    if kit.fine:
        chest.hull([(1.069,width*.84,depth*.82,.05,0,z),(1.09,width*.96,depth*.95,.06,0,z),
                    (1.12,width,depth,.065,0,z),(top-.07,width,depth,.065,0,z),
                    (top-.03,width*.95,depth*.93,.06,0,z),(top,width*.84,depth*.8,.05,0,z)],"bag")
        chest.bulb((0,top-.004,z),(width*.42,.03,depth*.42),"bag",12,4)
        for s in (-1,1):
            chest.rounded((s*(width*.5+.024),1.2,z),(.05,.17,depth*.66),"pocket",.016)
            chest.rounded((s*(width*.5+.027),1.29,z),(.054,.03,depth*.68),"flap",.01)
    else:
        chest.hull([(1.069,width*.87,depth*.87,.043,0,z),
                    (1.11,width,depth,.042,0,z),(top-.062,width,depth,.046,0,z),
                    (top,width*.87,depth*.83,.052,0,z)],"bag")
    back = z+depth*.5
    kit.box(chest,(0,1.245,back),(.84*width,.239,.092),"pocket",.026)
    if kit.fine:
        chest.rounded((0,1.37,back+.004),(.84*width,.03,.1),"flap",.012)
    for s in (-1,1):
        chest.bar((s*width*.32,1.098,back+.041),(s*width*.32,top-.034,back+.031),.022,.023,"web")
        kit.box(chest,(s*width*.32,1.186,back+.057),(.033,.045,.016),"buckle",.005)
    if role!="Medic":
        chest.block((0,1.312,back+.049),(.098,.039,.008),"tape")
    if kit.fine and role in ("Line","Guard"):
        # Rolled bivvy bag strapped over the pack lid.
        chest.lathe((-width*.5,top+.045,z),(width*.5,top+.045,z),
                    [(0,.03),(.04,.05),(.96,.05),(1,.03)],"canvas",14)
        for s in (-1,1):
            garment(chest,[(s*width*.3,top+.045-.054,z,.012,.055),(s*width*.3,top+.045+.054,z,.012,.055)],"web",8)
    if role in ("Line","Scout"):
        kit.box(chest,(-.149,1.294,.182),(.075,.221,.106),"radio",.012)
        chest.pipe((-.147,1.385,.198),(-.217,1.874 if role=="Scout" else 1.713,.254),.007,"carbon",.004,n=5)
    if role=="Scout":
        # Break up the shoulder line without obscuring the sleeve colours.
        for s in (-1,1):
            for i in range(6):
                z2 = .048*i-.113
                chest.frond((s*.132,1.484,z2),(s*(.321-.005*i),1.389+.018*(i%3),z2+.028),
                            (0,.008,.034),("leaf","dust","bag")[i%3])
    if role=="Medic":
        kit.box(chest,(0,1.293,back+.062),(.191,.186,.017),"patch",.006)
        chest.block((0,top,.275),(.169,.013,.174),"patch")
        for s in (-1,1):
            kit.box(chest,(s*.21,1.261,z),(.101,.235,.171),"pocket",.03)
    if role=="Engineer":
        kit.box(chest,(.155,1.176,back+.023),(.178,.222,.154),"leather",.03)
        if kit.fine:
            # Pick and saw strapped beside the tool roll.
            chest.lathe((-.1,1.08,back+.03),(-.1,1.5,back+.03),[(0,.012),(1,.012)],"wood",8)
            chest.rounded((-.1,1.49,back+.03),(.2,.03,.03),"metal",.01,rotation(0,0,6))
            chest.rounded((.155,1.31,back+.11),(.16,.05,.008),"metal",.003)
            for i in range(3):
                chest.lathe((.112+i*.041,1.25,back+.056),(.112+i*.041,1.36,back+.056),
                            [(0,.013),(1,.013)],"metal" if i else "wood",8)
        else:
            for i in range(3):
                chest.block((.112+i*.041,1.299,back+.056),(.026,.108,.026),"metal" if i else "wood")
    if role=="Guard":
        chest.pipe((-.257,1.534,.246),(.257,1.534,.246),.094,"bag",cap="web",n=kit.n(8))
        for s in (-1,1):
            chest.pipe((s*.142,1.534,.246),(s*.181,1.534,.246),.099,"web",n=kit.n(8))
            kit.box(chest,(s*.197,1.153,-.051),(.111,.208,.154),"pocket",.02)
    return chest


def weapon(p,role,kit):
    """Rifle, marksman rifle, light machine gun or carbine. Origin is the right
    glove on the pistol grip; the muzzle points down local -Z."""
    if not kit.fine:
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
        return
    mg, marksman, carbine = role=="Guard", role=="Scout", role in ("Medic","Engineer")
    y = .072
    guard_end = -.33 if carbine else -.52 if marksman else -.46 if mg else -.42
    muzzle = -.5 if carbine else -.82 if marksman else -.74 if mg else -.6
    bore = .017 if mg else .013 if marksman else .011
    # Receiver, magazine well, pistol grip and trigger guard.
    p.rounded((0,y,-.035),(.064 if mg else .048,.1 if mg else .072,.3 if mg else .26),"carbon",.012)
    p.rounded((0,.004,.008),(.036,.105,.046),"grip",.011,rotation(14))
    p.tube([(0,.036,-.068),(0,.01,-.056),(0,.008,-.018),(0,.03,-.004)],.0042,"carbon",4)
    for i in range(3):
        p.block((.0,.004-i*.03,-.003+i*.008),(.037,.006,.012),"carbon",rot=rotation(14))
    if mg:
        # Belt box on the left, feed cover and carry handle, perforated barrel shroud.
        p.rounded((-.052,-.025,-.095),(.068,.11,.13),"pad",.018)
        p.rounded((-.052,.032,-.095),(.074,.014,.136),"web",.006)
        p.rounded((0,y+.058,-.06),(.058,.018,.2),"metal",.006)
        p.tube([(0,y+.04,-.27),(0,y+.095,-.31),(0,y+.095,-.4),(0,y+.04,-.44)],.008,"carbon",6)
        for i in range(8):
            z = -.18-i*.035
            p.lathe((0,y,z),(0,y,z-.035),[(0,.03),(.2,.034),(.8,.034),(1,.03)],"metal" if i%2 else "carbon",10)
    else:
        mag = .12 if marksman else .14
        p.rounded((0,.008,-.106),(.034,.066,.062),"carbon",.008)
        p.rounded((0,-.06,-.112),(.03,mag*.7,.066),"metal",.008,rotation(-10))
        p.rounded((0,-.11-mag*.2,-.095),(.03,mag*.4,.062),"metal",.008,rotation(-24))
        # Handguard with side vents and a full-length top rail.
        start = -.16
        p.rounded((0,y,(start+guard_end)/2),(.054,.064,start-guard_end),"metal",.016)
        for i in range(int((start-guard_end)/.045)):
            for s in (-1,1):
                p.block((s*.027,y-.004,start-.03-i*.045),(.004,.024,.026),"grip")
    rail_end = guard_end+.01
    p.rounded((0,y+.039 if not mg else y+.068,(rail_end+.13)/2),(.024,.012,.13-rail_end),"carbon",.003)
    for i in range(int((.12-rail_end)/.024)):
        p.block((0,(y+.047) if not mg else y+.076,.11-i*.024),(.026,.006,.009),"carbon")
    p.rounded((0,y+.006,guard_end-.015),(.024,.034,.028),"carbon",.005)
    p.lathe((0,y,guard_end),(0,y,muzzle+.06),[(0,bore),(1,bore)],"carbon",8,smooth=True)
    p.lathe((0,y,muzzle+.06),(0,y,muzzle),[(0,bore+.006),(.15,bore+.008),(.85,bore+.008),(1,bore+.004)],"carbon",8)
    # Stock: buffer tube and an adjustable butt, a cheek riser on the marksman rifle.
    p.lathe((0,y+.012,.09),(0,y+.012,.21),[(0,.016),(1,.016)],"carbon",8)
    p.rounded((0,y-.006,.22),(.044,.085,.15),"carbon",.014,rotation(4))
    p.rounded((0,y-.012,.3),(.047,.105,.018),"grip",.007)
    if marksman:
        p.rounded((0,y+.046,.2),(.034,.03,.12),"carbon",.01)
        for s in (-1,1):
            p.tube([(s*.012,y-.03,guard_end+.02),(s*.016,y-.035,-.27)],.0055,"metal",5)
    if mg:
        for s in (-1,1):
            p.tube([(s*.012,y-.025,-.44),(s*.018,y-.03,-.24)],.006,"metal",5)
    # Optic: a long scope on the marksman rifle, magnified sight on the rifle and
    # gun, a red dot on the carbine.
    p.rounded((0,y+.058 if not mg else y+.085,-.03),(.03,.022,.06),"carbon",.005)
    sight = y+.083 if not mg else y+.11
    if carbine:
        p.rounded((0,sight,-.03),(.04,.04,.055),"carbon",.012)
        p.rounded((0,sight+.004,-.058),(.03,.028,.004),"glass",.003)
    else:
        a,b,r = (.07,-.19,.026) if marksman else (.03,-.09,.021)
        p.lathe((0,sight,a),(0,sight,b),[(0,r*1.05),(.1,r*1.15),(.22,r*.86),(.78,r*.86),(.88,r*1.2),(1,r*1.25)],
                "carbon",12,top="glass")
        p.lathe((0,sight,(a+b)/2),(0,sight+r*1.5,(a+b)/2),[(0,r*.45),(1,r*.45)],"carbon",8)
        if marksman:
            p.lathe((0,sight,(a+b)/2),(r*1.5,sight,(a+b)/2),[(0,r*.4),(1,r*.4)],"carbon",8)


def props(m,role,kit):
    # Decorative game silhouettes. Their local origin is the right glove.
    weapon(m.joint("Prop",(0,0,0)),role,kit)
    spade = m.joint("Spade",(0,0,0))
    if kit.fine:
        spade.lathe((0,-.53,0),(0,.13,0),[(0,.017),(.9,.018),(1,.02)],"wood",8)
        spade.tube([(-.05,.13,0),(-.05,.2,0),(0,.235,0),(.05,.2,0),(.05,.13,0),(-.05,.13,0)],.011,"grip",6)
        spade.hull([(-.73,.03,.02,.009,0,-.02),(-.7,.15,.026,.009,0,-.014),(-.62,.18,.032,.009,0,-.006),
                    (-.535,.16,.036,.008,0,0),(-.51,.06,.04,.01,0,.004)],"metal")
        spade.lathe((0,-.56,0),(0,-.49,0),[(0,.026),(1,.02)],"metal",8)
    else:
        spade.pipe((0,-.53,0),(0,.16,0),.018,"wood",n=6)
        spade.block((0,.16,0),(.135,.032,.036),"grip")
        spade.hull([(-.725,.084,.024,.009,0,-.017),(-.679,.173,.029,.009,0,-.009),
                    (-.523,.166,.036,.008,0,0)],"metal")
    hammer = m.joint("Mallet",(0,0,0))
    if kit.fine:
        hammer.lathe((0,-.08,0),(0,.25,0),[(0,.019),(.5,.016),(1,.018)],"wood",8)
        hammer.lathe((0,.278,-.08),(0,.278,.08),[(0,.028),(.06,.033),(.94,.033),(1,.028)],"metal",8)
        hammer.lathe((0,-.09,0),(0,-.02,0),[(0,.02),(1,.02)],"grip",8)
    else:
        hammer.block((0,.105,0),(.03,.379,.031),"wood")
        hammer.block((0,.278,0),(.058,.065,.151),"metal")
    # A folded passenger appears only on Carry and shares the same draw call.
    load = m.joint("Passenger",(0,0,0))
    cut = .03 if kit.fine else 0
    load.bar((-.211,.05,0),(.225,.051,0),.256,.318,"bag",.049+cut)
    load.bulb((-.341,-.062,0),(.124,.137,.119),"lid",kit.n(7),4 if kit.fine else 3)
    for s in (-1,1):
        load.bar((.181,.06,s*.08),(.353,-.253,s*.098),.139,.153,"cloth",cut)
        load.bar((.353,-.238,s*.098),(.411,-.595,s*.09),.119,.146,"cloth",cut)
        kit.box(load,(.455,-.611,s*.09),(.21,.109,.117),"sole",.02)
        load.bar((-.208,.048,s*.154),(-.35,-.364,s*.174),.112,.109,"cloth",cut)
        kit.box(load,(-.353,-.391,s*.177),(.093,.139,.091),"glove",.02)


def trooper(role,fine=True):
    m = Model(role,UNIFORM)
    m.articulated = True
    kit = Kit(fine)
    carrier(m,role,kit)
    for side,s in SIDES:
        legs(m,side,s,kit)
        arms(m,side,s,role,kit)
    headgear(m,role,kit)
    props(m,role,kit)
    if fine:
        # The cheaper mesh for mid zoom shares this rig and its 25 takes.
        m.lod1 = trooper(role,False)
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
    for role in ("Line","Scout","Medic","Engineer","Guard","AntiArmor","AirGuard"):
        yield trooper(role)
    yield distant_person()
