"""Original field fabrics, chipped enamel, stencils, bark and branch cutouts."""
from math import cos, sin, pi
from random import Random

import numpy as np

TILE = 256
SWATCHES = {
    "team": "394e51", "cream": "c9c6b8", "coal": "242728", "tire": "242322",
    "steel": "777871", "silver": "989e98", "alloy": "454940", "visor": "1c282a",
    "band": "687f85", "olive": "565948", "field": "494c3f", "web": "34362e",
    "boot": "3e372d", "sand": "877b60", "canvas": "71684d", "camo": "656658",
    "badge": "52615c", "yellow": "b08338", "ochre": "865b24", "rust": "824934",
    "lamp": "e2dbc2", "red": "a84a34", "glass": "293735", "night": "151b1e",
    "number": "58604c", "hull": "666b56", "armor": "535a46", "trim": "373e33",
    "frost": "b3ae96", "vent": "343b31", "hazard": "af8848", "plate": "6c6d58",
    "aid": "5d7068", "wood": "886643", "bark": "524539", "log": "644c37",
    "bag": "877659", "crete": "807d72", "roof": "52574e", "solar": "344346",
    "flag": "535f55", "crate": "67654c", "cargo": "595e50", "blue": "93694c",
    "brick": "86533c", "rope": "ad9e75", "black": "111416", "plank": "73543a",
    "pine0": "263c27", "pine1": "3f552e", "pine2": "5c703d", "pine3": "777d4c",
    "leaf0": "50602c", "leaf1": "77813c", "leaf2": "879444", "zinc": "858a84",
    "gold0": "84562e", "gold1": "af743c", "gold2": "bc8c49", "straw": "b1a574",
    "rock0": "5d594f", "rock1": "777369", "rock2": "939085", "grass": "838557"
}


def linear(c):
    """Light from a picture's sRGB value, 0 to 1."""
    return np.where(c<=.04045,c/12.92,((np.maximum(c,0)+.055)/1.055)**2.4)


def encoded(c):
    """The sRGB value of an amount of light, 0 to 1."""
    return np.where(c<=.0031308,c*12.92,1.055*np.maximum(c,1e-9)**(1/2.4)-.055)


def rgb(code):
    return np.array(list(bytes.fromhex(code)), dtype="f")


def noise(rng, w, h, cells, y_cells=None):
    rows = y_cells or cells
    grid = rng.uniform(-1, 1, (rows, cells)).astype("f")
    x = np.arange(w, dtype="f") * (cells / w)
    y = np.arange(h, dtype="f") * (rows / h)
    def fade(t):
        return t*t*(3-2*t)
    dx, dy = fade(x % 1), fade(y % 1)[:, None]
    ix, iy = x.astype(int) % cells, y.astype(int) % rows
    strips = grid[:, ix]*(1-dx) + grid[:, (ix+1) % cells]*dx
    return strips[iy]*(1-dy) + strips[(iy+1) % rows]*dy


def image(pixels):
    from PIL import Image
    return Image.fromarray(pixels.clip(0,255).astype("uint8"))


def finish(name, height, cloud, rough, metal):
    """Linear occlusion, roughness and metal. Use the same pits and weathering as the paint."""
    from scipy.ndimage import gaussian_filter
    if name in ("glass","visor"):
        rough = .16
    recess = np.maximum(0,gaussian_filter(height,3)-height)
    return 255*np.stack((1-.81*recess,rough+.07*cloud+.09*recess,
                         metal*np.clip(1.38-.9*cloud,0,1)),axis=2)


def foliage(name, base, rnd):
    from PIL import Image, ImageDraw
    p = Image.new("RGBA", (256,256), tuple(map(int,base))+(0,))
    d = ImageDraw.Draw(p)
    evergreen = name.startswith("pine")

    def branch(x, y, angle, length, depth):
        end = x+length*cos(angle), y-length*sin(angle)
        d.line((x,y,*end), "#493f31", 1+depth)
        if depth:
            for j in range(13 if evergreen else 8):
                t = .04+.072*j if evergreen else .07+.12*j
                a = angle + (-1 if j%2 else 1)*rnd.uniform(.61,1.24)
                branch(x+(end[0]-x)*t,y+(end[1]-y)*t,a,length*(.47-.245*t),depth-1)
            return
        for _ in range(23):
            t = rnd.random()
            a = angle+rnd.uniform(-1.06,1.06)
            cx = x+(end[0]-x)*t
            cy = y+(end[1]-y)*t
            tint = tuple(np.clip(base*rnd.uniform(.69,1.43)+rnd.uniform(0,12),0,255).astype(int))
            if evergreen:
                d.line((cx,cy,cx+13*cos(a),cy-13*sin(a)),tint,rnd.choice([1,1,2,3]))
            else:
                dx, dy = rnd.uniform(4,11), rnd.uniform(3,9)
                d.ellipse((cx-dx,cy-dy,cx+dx,cy+dy),tint)
    branch(128,250,pi/2,211,2)
    if not evergreen:
        branch(127,248,pi*.397,146,2)
        branch(130,248,pi*.635,142,2)
    pixels = np.array(p)
    # Subtle variations along each bough.
    rng = np.random.default_rng(71+sum(map(ord,name)))
    mottling = noise(rng,256,256,5,16)*.18+noise(rng,256,256,18,37)*.12
    exposure = 1.25-np.arange(256)[:,None]*.0019
    pixels[:,:,:3] = np.clip(pixels[:,:,:3]*(exposure+mottling)[:,:,None],0,255)
    return Image.fromarray(pixels)


SEAMS = {"solar":30,"plate":220,"crate":54,"plank":61,"roof":14,"vent":14,"cargo":14}


def stencils(p, name, rnd):
    from PIL import ImageDraw
    d = ImageDraw.Draw(p)
    bone, dark = "#bab89f", "#2c312b"
    if name == "aid":
        d.rectangle((53,101,203,155), bone)
        d.rectangle((101,53,155,203), bone)
    if name == "band":
        d.rectangle((0,91,256,164), "#989c91")
    if name == "number":
        d.line((73,86,119,86,119,128,73,128,73,170,119,170),bone,7)
        d.line((139,86,189,86,158,175),bone,7)
    if name in ("glass","visor"):
        d.polygon([(0,0),(256,0),(0,91)], "#445252")
        d.line((0,95,256,4), "#59615e",3)
        d.rectangle((14,14,242,242),outline="#1c241f",width=10)
    if name == "flag":
        d.rectangle((0,138,256,254), "#3b4944")
        d.rectangle((0,119,256,138), bone)
    if name == "hazard":
        for x in range(-21,420,61):
            d.line((x,0,x-153,256), "#323126",27)
    if name in SEAMS:
        gap = SEAMS[name]
        for y in range(17,249,gap):
            d.line((9,y,247,y), "#212723",5)
            d.line((9,y+4,247,y+4), "#89836e",2)
        if name in ("solar","crate"):
            for x in range(38,255,30 if name == "solar" else 171):
                d.line((x,0,x,256), "#8b9893" if name == "solar" else dark, 1 if name == "solar" else 17)
        for x in (25,231):
            for y in (26,230):
                d.ellipse((x-4,y-4,x+4,y+4),dark)
                d.ellipse((x-3,y-3,x+1,y+1),bone)
    if name == "tire":
        for y in range(-20,285,19):
            d.line((0,y,86,y+15,157,y+14,256,y-1),"#171818",7)
    if name in ("team","hull","cargo","armor","badge","trim","steel","plate","yellow","ochre"):
        for _ in range(95):
            x,y = rnd.randrange(256),rnd.randrange(256)
            d.line((x,y,x+rnd.randrange(-12,13),y+rnd.randrange(3)),rnd.choice(["#5e5944","#8b8771",dark]))


def paint_kit(folder):
    from PIL import Image
    folder.mkdir(parents=True,exist_ok=True)
    sheet = Image.new("RGBA",(2048,2048))
    normal = Image.new("RGB",(2048,2048))
    rng, rnd = np.random.default_rng(962), Random(98)
    y, x = np.mgrid[:256,:256]
    border = np.minimum.reduce([x,255-x,y,255-y])
    for i,(name,color) in enumerate(SWATCHES.items()):
        where = ((i%8)*256,(i//8)*256)
        base = rgb(color)
        if name in ("pine0","pine1","pine2","leaf0","leaf1","leaf2","gold0","gold1","gold2"):
            sheet.paste(foliage(name,base,rnd),where)
            normal.paste((128,128,255),(*where,where[0]+256,where[1]+256))
            continue
        n = lambda a,b=None: noise(rng,256,256,a,b)
        t = np.zeros((256,256,3),dtype="f") + base
        grit = n(7)*9+n(22)*6+n(64)*6+rng.normal(0,5,(256,256))
        relief = np.random.default_rng(2719+i)
        height = noise(relief,256,256,104)*.05
        if name in ("sand","olive","field","web","canvas","camo","boot","bag"):
            fold = np.sin(y*.23+n(3)*4)
            twill = np.sin(x*1.51)*np.sin(y*1.51)+.51*np.cos((x-y)*.76)
            seam = (border==26)&((x+y)%8<5)
            grit += twill*5 + fold*3 + 28*seam - 16*(border==24)
            height += twill*.085+fold*.17+.16*seam+.12*((border>=25)&(border<29))
            grit -= np.maximum(0,26-border)*1.18
            if name in ("camo","olive"):
                edge = n(10)*.62+n(32)*.31+n(99)*.14
                scale = 1 if name == "camo" else .35
                t[edge < -.2] += (rgb("474834")-base)*scale
                t[edge > .3] += (rgb("a99f87")-base)*scale
                t[(n(7)+n(31)*.3 > .68)] += (rgb("3b3832")-base)*scale
        if name == "zinc":
            grit += np.sin(x*.43)*12 + n(77,7)*8
            height += .55*np.sin(x*.43)
        if name in ("roof","crate","log","rust","wood","brick"):
            drift = n(6)+n(18)*.38+n(67)*.31+n(120)*.115
            t[drift > .82] = rgb("96886a")
        if name in ("armor","hull","badge","team","trim","yellow","cargo"):
            grit -= np.maximum(0, y-111)*(.06+.072*n(57,4))
            grit += (n(4)+n(16)*.17 > .47)*12 - (n(7) < -.52)*14
        if name in ("bark","log","plank","wood"):
            grain = n(8,118)+n(12,44)*.66
            knot = np.hypot((x-99)*.37,y-142)
            grain += np.cos(knot*.84)*np.clip((27-knot)/16,0,1)
            grit += grain*18-20*(knot<4)
            height += grain*.16-.17*(grain<-.85)
        if name in ("steel","silver","alloy","rust","roof"):
            brush=noise(relief,256,256,5,128)
            oxide=noise(relief,256,256,14)+noise(relief,256,256,87)*.47
            t += (rgb("794931")-base)*np.clip((oxide-.78)*2,0,.67)[:,:,None]
            grit += brush*6
            height += .075*brush-.18*(oxide>.94)
        if name in SEAMS:
            pitch = SEAMS[name]
            height -= np.clip(3-abs((y-17+pitch/2)%pitch-pitch/2),0,1)*.44
        if name in ("glass","visor","lamp","night"):
            height *= 0
        tex = image(t+grit[:,:,None])
        stencils(tex,name,rnd)
        sheet.paste(tex,where)
        # Print, shadow and discoloration are flat. Only physical surface
        # features belong in the normal map.
        gy,gx = np.gradient(height)
        direction = np.stack([-gx,gy,np.ones_like(gx)],axis=2)
        direction /= np.linalg.norm(direction,axis=2,keepdims=True)
        normal.paste(image(127.5+127.5*direction),where)
    sheet.save(folder/"kit.png")
    normal.save(folder/"Wear.png")
