"""Infantry textiles. Faction dyes, one set of UVs and one physical relief map."""
import numpy as np
from PIL import Image, ImageDraw

from marks import FACTIONS
from mesh import Atlas, MODELS
from paint import TILE, image, noise, rgb


# Sand and alder green share the same hardware, faces and wear. The saturated
# company colours stay on the silhouette even when the cloth mipmaps average out.
PALETTE = {
    "cloth": ("ac9774","525d42"), "lid": ("b09c75","596345"),
    "canvas": ("8b775a","424c39"), "web": ("61543e","2f362c"),
    "tape": ("1d80d6","e95327"), "pad": ("594e3c","393d31"),
    "sole": ("36312a","282926"), "leather": ("725537","4b4335"),
    "patch": ("b8362c","b8362c"), "molle": ("826d4f","424934"),
    "pocket": ("96805f","4c563e"), "flap": ("b09a74","626d4d"),
    "buckle": ("393932","282d28"), "scarf": ("62523e","333c30"),
    "glove": ("504535","30332d"), "lining": ("41372b","26291f"),
    "carbon": ("24282a","24282a"), "metal": ("464b49","464b49"),
    "lens": ("10252a","10252a"), "light": ("d4d6c9","cccebf"),
    "face": ("bc8060","bc8060"), "shade": ("986348","986348"),
    "wood": ("926037","825335"), "edge": ("b0a480","92947a"),
    "leaf": ("757847","485536"), "dust": ("c2ae88","7d8059"),
    "bag": ("806d4d","404837"), "zip": ("554b36","282d24"),
    "grip": ("372f29","25221f"), "radio": ("383d35","252a24"),
    "trim": ("c4ae80","818967"), "glass": ("405c64","405c64"),
    "sleeve": ("aa9570","536247"), "smock": ("898563","47543d"),
    "boot": ("826443","574b3d"), "shell": ("73634d","48513d"),
    "elastic": ("4d4537","363a31"), "linen": ("e1dbc4","d4d6bd"),
    "collar": ("71614b","3d4939"), "seam": ("cbbb98","a5aa82"),
    "umber": ("80503c","80503c"), "ochre": ("d29a75","d29a75"),
    "brow": ("362b24","362b24"), "lip": ("8a453b","8a453b"),
    "eye": ("d8c4a9","d8c4a9"), "iris": ("352b1c","352b1c"),
    "brass": ("b19257","b19257"), "steel": ("737979","737979"),
    "binding": ("22639d","a93b1e"), "grille": ("383a33","2e312b"),
    "visor": ("1c343f","1c343f"), "tread": ("302e29","272722"),
    "roll": ("716346","424a39"), "lamp": ("d4bf8a","d4bf8a"),
    "strap": ("786446","434d38"),
}
# Mortar fills the slot an old patch left, so Sniper and Specialist keep
# the UVs of the exported infantry and the sheet stays 8 by 8.
ROLES = ("Line","Scout","Medic","Engineer","Guard","AntiArmor","Mortar","Sniper","Specialist")
for role in ROLES:
    PALETTE[role] = PALETTE["patch" if role=="Medic" else "binding"]
UNIFORM = Atlas("Uniform", PALETTE)


def insignia(key):
    """Large, simple embroidery shapes that survive the tactical camera."""
    mask = Image.new("L", (TILE,TILE))
    draw = ImageDraw.Draw(mask)
    def line(*points, width=18):
        draw.line(points, 255, width, joint="curve")
    if key in ("Medic","patch"):
        draw.rectangle((99,47,156,208),255)
        draw.rectangle((47,99,208,156),255)
    elif key=="Line":
        for y in (60,114):
            line((55,y+58),(128,y),(201,y+58),width=24)
    elif key=="Scout":
        line((70,186),(128,58),(186,186),(128,152),(70,186))
    elif key=="Engineer":
        line((58,175),(58,88),(198,88),(198,175),width=24)
        line((58,147),(128,100),(198,147))
    elif key=="Guard":
        line((65,71),(191,71),(178,157),(128,194),(78,157),(65,71),width=22)
        line((128,84),(128,165))
    elif key=="AntiArmor":
        line((128,50),(195,128),(128,206),(61,128),(128,50),width=22)
        line((54,128),(202,128))
    elif key=="Sniper":
        line((46,128),(128,76),(210,128),(128,180),(46,128))
        draw.ellipse((107,107,149,149),255)
    elif key=="Specialist":
        for x in (80,128,176):
            line((x,65),(x,191),width=24)
        line((50,128),(206,128),width=15)
    elif key=="Mortar":
        # Tube raised over its baseplate, the bipod standing under the muzzle half.
        line((80,190),(196,56),width=26)
        line((136,206),(140,124),(198,206),width=18)
        line((44,204),(116,204),width=22)
    return np.asarray(mask,dtype="f")/255


FREE = {
    "cloth":"303b44", "sleeve":"495055", "smock":"575737", "leaf":"4c553b",
    "canvas":"7d684e", "lid":"76735c", "bag":"615744", "pad":"292c2c",
    "web":"35372b", "pocket":"635c46", "flap":"867e5f", "strap":"765638",
    "leather":"583e2b", "boot":"604730", "tape":"da9627", "binding":"985c17", "scarf":"514637", "roll":"343531",
    **{role:"aa6c1b" for role in ROLES if role!="Medic"},
}
CHINA = {
    "cloth":"476568", "sleeve":"4a696d", "smock":"456164", "leaf":"466355",
    "canvas":"475957", "lid":"526f70", "bag":"394f4f", "pad":"323f41",
    "web":"2c4144", "molle":"3c504f", "pocket":"425855", "flap":"5b7069",
    "tape":"58afa2", "binding":"166561", "strap":"3e514e", "roll":"405653",
    **{role:"166561" for role in ROLES if role!="Medic"},
}


def swatch(key, suffix, seed):
    """The paint and the heights use the same seams, never the same shadows."""
    rng = np.random.default_rng(seed)
    def grain(cells, rows=None):
        return noise(rng,TILE,TILE,cells,rows)
    y,x = np.mgrid[:TILE,:TILE].astype("f")
    # Part.face insets the UVs by .068. Keep one extra texel for bilinear
    # taps and height gradients. Beyond it, continue the material without
    # spreading the cut's shadow or polished rim across the mip padding.
    inset = int(.068*TILE)
    hem_distance = np.minimum(y,TILE-1-y)-inset
    edge = np.minimum(hem_distance,hem_distance.T)
    cut = edge >= -1
    free = suffix=="_Free"
    china = suffix=="_China"
    team = int(suffix=="_Rival" or china)
    dye = PALETTE[key][team]
    if free or china:
        dye = (FREE if free else CHINA).get(key,dye)
    pixels = np.broadcast_to(rgb(dye),(TILE,TILE,3)).copy()
    variation = rng.normal(0,2.1,x.shape).astype("f")
    value = variation+4*grain(6)
    height = .014*variation

    if key in ("cloth","lid","sleeve","bag","smock","roll","canvas","leaf"):
        # Broad overlapping shapes first, then sparse broken edges. The left
        # and right sleeve panels don't share a print with the trousers.
        colors = (("746947","74604a","bbae84","443f34","dbcca9"),
                  ("304432","594930","849159","1e2920","a2aa75"))[team]
        if china:
            colors = ("334c55","666f5e","6d8c86","202e37","a5b3a1")
        strength = {"cloth":.83,"sleeve":.9,"lid":.81,"smock":.68,"leaf":.52}.get(key,.34)
        if team:
            # Coarse woodland islands with a broken, stepped overprint. Keep
            # dye independent of the relief and the underlying yarn samples.
            strength = {"canvas":.53,"roll":.52,"bag":.64,"leaf":.82}.get(key,.95)
        for i,tint in enumerate(colors):
            cells = (5,8,10,15,24)[i]
            dye = grain(cells,round(cells*1.6))+.32*grain(cells*3,cells*4)+.11*grain(83)
            if team:
                step = (5,6,4,3,3)[i]
                dye = dye[(y//step*step).astype(int),(x//step*step).astype(int)]
            cutoff = ((.03,.2,.28,.63,.7),(-.03,.3,.23,.47,.59))[team]
            cover = np.clip((dye-cutoff[i])*19,0,1)
            if free:
                continue  # Keep the same yarn and fold samples under plain dyes.
            pixels += (rgb(tint)-pixels)*(strength*cover)[:,:,None]

    if key in ("cloth","sleeve","lid","canvas","smock","bag","roll","linen","dust","collar","scarf","leaf"):
        # Bias-cut twill, ripstop grid, and low-frequency compression folds.
        ribs = np.cos((x+2*y)*1.21)
        # Fitted covers and fine linen keep the weave without the gathers.
        if key in ("lid","linen"):
            fold = shadow = 0
        else:
            bias = y+.24*x+grain(4,2)*13
            fold = np.sin(bias*.12+grain(7,6)*1.8)
            if key in ("scarf","collar"):
                fold = np.sin(.19*y+.034*x+grain(4,3)*2.1)
            shadow = 26*np.exp(-((y-18)/23)**2)
        u,v = x+1.4*fold, y+.55*fold
        grid = ((u%19<1.4) | (v%19<1.4)).astype("f")
        trough = np.maximum(0,-fold-.56)
        value += 3*ribs+6*grid+8*fold-36*trough-shadow
        height += .055*ribs+.105*grid+.73*fold-1.4*trough
        if key in ("cloth","sleeve","smock","canvas","bag"):
            s = np.minimum(abs(u-70),abs(u-186))
            thread = np.exp(-((s-3.4)/.94)**2)*np.clip(2.7-abs(v%7-3.5),0,1)
            value += np.interp(s,[0,1,2,4,7],[-29,-18,11,-6,0])+39*thread
            height += .48*np.exp(-((s-2.4)/1.4)**2)+.38*thread
        if key in ("cloth","sleeve","bag","roll","leaf","smock","canvas"):
            hem = (y-166)/73
            grit = grain(71)
            dirt = np.clip(hem+.28*grain(13)+.19*grit,0,1)
            flecks = np.clip((grit+.29*hem-.75)*6,0,1)
            pixels += (rgb("705538" if not team else "4c4836")-pixels)*(.54*dirt*dirt)[:,:,None]
            value += 7*dirt*grit-21*flecks
            height += .21*flecks

    if key in ("web","strap","molle","pocket","flap","pad","tape","binding","leather",
               "glove","elastic","patch","zip","grip","shell","boot") or key in ROLES:
        # Rolled edges, lock stitching and bar tacks.
        stitch = (abs(edge-9)<1.6)&((x+y)%10<6)
        thread = np.sin(x*1.4)+np.sin(y*1.8)
        value += cut*np.interp(edge,[0,3,5,10,18,32],[-39,10,-13,-6,4,0])+stitch*40+3*thread
        height += np.interp(edge,[0,3,6,10,18],[0,1.1,.35,.6,.85])+.48*stitch+.044*thread
        if key in ("tape","binding","web","strap","elastic"):
            value += 5*np.sin(.56*x)+10*np.cos(.044*x)-16*(cut & (hem_distance<12))
            height += .11*np.sin(.56*x)+.27*np.sin(.05*x)
        if free and key=="tape":
            # The band wraps once. Repeat the town mark around the arm.
            bars = (abs((x-17)%55-27)<14) & (abs(y-128)<65) & (abs((y-128+23)%46-23)<11)
            pixels[bars] = rgb("f4f1df")
        if key=="molle":
            row = (y-inset)%45
            tack = ((x-inset)%39<4)&(row>15)
            value += np.interp(row,[0,5,13,16,22,41,44],[-24,-8,-34,22,7,0,-18])-33*tack
            height += np.interp(row,[0,13,16,21,40,44],[0,0,1.45,1.7,1.6,0])-.6*tack
        if key=="pocket":
            flap = y-85+abs(x-128)*.15
            value += np.interp(flap,[-8,-3,0,4,13],[0,22,-29,-36,0])
            height += np.clip(-flap*.35,0,1.4)
        if key in ("leather","glove","boot","shell","grip"):
            cracks = abs(grain(43,28))
            value += 10*grain(14)-13*(cracks<.12)
            height += .19*cracks
            # Flatten the grain where repeated abrasion has polished it.
            wear = cut*np.clip(1-edge/28+.41*grain(12,6)+.23*grain(42),0,1)
            height *= 1-.41*wear
            value += (26+7*grain(9,64))*wear
        if key in ("strap","web","elastic"):
            warp = np.sin(1.12*x+.28*np.sin(.68*y))
            rib = np.cos(.66*y+.5*warp)
            value += 4*warp+6*rib
            height += .08*warp+.11*rib
        if key in ROLES or key=="patch":
            embroidery = insignia(key)
            pixels += (rgb("f9efcf")-pixels)*embroidery[:,:,None]
            height += .73*embroidery

    if key in ("lens","visor","glass","lamp"):
        # Cool sky and a warm, broken horizon in dark curved glass.
        horizon = y+.16*(x-128)+.0018*(x-128)**2+grain(16,2)*7
        sky = np.clip((126-horizon)/41,0,1)
        value = 2*grain(8)+np.interp(horizon,[31,95,118,143,224],[6,31,3,-13,8])
        pixels += sky[:,:,None]*np.array([3,19,29])
        value += 62*np.clip(1-abs(x+.54*y-139)/11,0,1)
        value -= 25*np.clip((13-edge)/12,0,1)
        height *= 0
    elif key in ("metal","carbon","brass","steel","buckle","radio","edge","grille"):
        wear = cut*np.clip(1-(edge+grain(38)*3)/6,0,1)
        value += 36*wear+4*grain(4,91)
        height += np.clip(.18*edge,0,1)
        if key=="grille":
            slots = np.clip((6-abs(y%21-10))*.45,0,1)
            value -= 36*slots
            height -= slots
    elif key in ("face","shade","ochre","umber"):
        # UV centre is the bridge of the nose. Warm the cheeks, keep the
        # brow in the shade of the helmet and cool the jaw under the lip.
        # The head rings place the eyes at row 100 and the mouth at 180.
        cheek = np.exp(-((abs(x-128)-20)/12)**2-((y-133)/21)**2)
        socket = np.exp(-((abs(x-128)-14)/9)**2-((y-99)/12)**2)
        jaw = np.clip((y-158+.48*abs(x-128))/45,0,1)
        pixels += cheek[:,:,None]*np.array([14,1,-4])-jaw[:,:,None]*np.array([5,2,0])
        value = 1.3*variation+4*grain(12)+np.interp(y,[22,72,100,145,205,240],[-42,-18,4,0,-12,-32])
        value += 7*cheek-24*socket-jaw*(8+grain(101)*14)
        height *= .25
    elif key in ("sole","tread","wood"):
        detail = grain(9,51)
        value += detail*15+6*grain(6)
        height += .25*detail
        if key=="tread":
            lug = ((y+.36*abs(x-128))%36<25)&(abs(x-128)>9)
            value += 23*lug
            height += .85*lug

    # Derive normals before adding albedo variation. +V points up the image.
    dy,dx = np.gradient(height)
    normal = np.stack((-dx,dy,np.ones_like(dx)),axis=2)
    normal /= np.linalg.norm(normal,axis=2,keepdims=True)
    return image(pixels+value[:,:,None]), image(127.5+127.5*normal)


def paint_uniform():
    size = (UNIFORM.columns*TILE, UNIFORM.rows*TILE)
    bump = Image.new("RGB",size,(128,128,255))
    for suffix in FACTIONS:
        sheet = Image.new("RGB",size)
        for i,(key,(col,row)) in enumerate(UNIFORM.tiles.items()):
            pigment,normal = swatch(key,suffix,743+i)
            sheet.paste(pigment,(col*TILE,row*TILE))
            if not suffix:
                bump.paste(normal,(col*TILE,row*TILE))
        sheet.save(MODELS/f"Uniform{suffix}.png")
    bump.save(MODELS/"Uniform_Normal.png")
