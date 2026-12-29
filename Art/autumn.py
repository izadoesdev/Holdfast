"""Alder Reach in October. Distances in metres, Y up, X mirrored on import."""
from math import cos, sin, pi
from random import Random

import numpy as np
from mathutils import Vector
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt

from paint import encoded, image, linear, noise, rgb

# A shoot is 0.8–1.5 m long. Half-blades, from petiole around one edge to tip.
BIRCH = ((.05,.23),(.26,.43),(.41,.39),(.42,.43),(.6,.29),(.62,.33),(.76,.19),(1,0))
MAPLE = ((-.07,.28),(.18,.25),(.14,.53),(.32,.47),(.41,.62),(.47,.5),
         (.7,.6),(.61,.34),(.48,.22),(.75,.25),(.73,.14),(1,0))
THORN = ((.21,.13),(.34,.37),(.48,.43),(.53,.34),(.44,.17),
         (.69,.33),(.8,.31),(.8,.19),(.67,.12),(.93,.11),(1,0))
SHOOT_PAD = 43
SHOOTS = {
    "leaf0": (THORN, "729057","aca052"), "leaf1": (THORN, "8c994b","c18e4e"),
    "leaf2": (MAPLE, "498e5b","939750"), "ochre0": (MAPLE, "c5c664","dd9762"),
    "ochre1": (BIRCH, "bfd467","eda75b"), "ochre2": (BIRCH, "719759","b58450"),
    "copper": (MAPLE, "a06360","bc9b5b"),
}


def reflectance(pixels):
    return linear(pixels[pixels[:,:,3]>=128,:3]/255).mean(axis=0)


def shoot(name):
    """Branching silhouettes, with some bare tips past the last leaves."""
    blade, early, late = SHOOTS[name]
    thorn = blade is THORN
    rnd = Random(name)
    u = rnd.uniform
    art = Image.new("RGBA", (1600,1440))
    d = ImageDraw.Draw(art)
    length = 74 if blade is MAPLE else 43
    thickness = (5,9,15) if thorn else (3,6,14)
    early, late = rgb(early), rgb(late)
    def line(a,b,w):
        d.line((a,b),"#4b3d32",w)
        if w>3:
            d.line((a,b),"#856f52",w//3)
    def grow(x,y,a,r,depth):
        dx,dy = sin(a),-cos(a)
        bend = u(-.16,.16)*r
        def at(t):
            k = bend*4*t*(1-t)
            return x+r*dx*t-dy*k, y+r*dy*t+dx*k
        count = ((5,4,8) if blade is MAPLE else (7,5,9) if blade is BIRCH else (6,4,9))[depth]
        base = early+(late-early)*rnd.random()+u(-9,9)
        if thorn and not depth and rnd.random()<.1:
            # Thorn tips poke through the last rosette.
            line(at(0),at(1.45),5)
            return
        for j in range(count):
            line(at(j/count),at((j+1)/count),int(thickness[depth]*(1-.7*j/count))+1)
            t = (j+u(.5,1))/count
            if j==0 or rnd.random()<.1:
                continue
            p,q = at(t)
            side = (-1)**j
            if depth:
                yaw = a+side*u(.51,1.46)
                if thorn:
                    span = u(.78,1.16)*(97 if depth==1 else 205)*(1-.52*t**3)
                else:
                    span = u(.59,1.12)*(163 if depth==1 else 312)*(1-.49*t*t)
                grow(p,q,yaw,span,depth-1)
                continue
            yaw = a+side*u(.32,1.94)
            size = u(36,52) if thorn else length*u(.69,1.23)
            vx,vy = sin(yaw)*size,-cos(yaw)*size
            w = u(.35,1.06)
            def point(s,h):
                return p+vx*(s+.24)-vy*w*h,q+vy*(s+.24)+vx*w*h
            line((p,q),point(0,0),2)
            tint = base+(late-early)*u(-.23,.23)
            def color(amount):
                return tuple(round(c) for c in (tint*amount).clip(0,255))
            for sign in (-1,1):
                d.polygon([point(0,0)]+[point(s,sign*h) for s,h in blade],color(1+sign*.046))
                if blade is MAPLE:
                    d.line((point(.04,0),point(.61,sign*.49)),color(1.08),1)
            d.line((point(0,0),point(.84,0)),color(1.12),2)
            if thorn and rnd.random()<.058:
                for _ in range(rnd.randint(2,5)):
                    cx,cy = p+u(-21,21),q+u(9,33)
                    line((p,q),(cx,cy),1)
                    d.ellipse((cx-8,cy-9,cx+8,cy+9),rnd.choice(("#b42718","#d63216","#9e231c")))
                    d.ellipse((cx-4,cy-5,cx,cy-2),"#ff9b68")

    if thorn:
        # Separate fans leave gaps between fruiting spurs even on a 64 px mip.
        for a in (-.72,.68,-.29,.27,0):
            grow(800,1280,a+u(-.06,.06),u(540,715) if abs(a)>.5 else u(790,995),2)
    else:
        for a in (-.48,.48,0):
            grow(800,1280,a+u(-.09,.09),u(525,635) if a else 743,2)
    x0,y0,x1,_ = art.getbbox()
    half = max(800-x0,x1-800)+5
    if thorn:
        # The largest planted, twisted spray stretches a full UV span to 1.57 m.
        # Keep a 52 px blade below 8 cm even on the shortest crop.
        half = max(half,550)
        y0 = min(y0,180)
    crop = art.crop((800-half,y0-5,800+half,1280))
    tile = Image.new("RGBA",(512,512))
    tile.paste(crop.resize((442,442),Image.Resampling.LANCZOS),(35,35))
    pixels = np.array(tile)
    # A faint hem below clip keeps filaments connected under minification.
    pigment = reflectance(pixels)
    pixels[pixels[:,:,3]<=SHOOT_PAD,:3] = np.rint(encoded(pigment)*255)
    pixels[:,:,3] = np.maximum(pixels[:,:,3],SHOOT_PAD)
    return Image.fromarray(pixels)


def ray(a,r,h):
    return Vector((cos(a)*r,h,sin(a)*r))


def spray(part,origin,tip,tile,roll,width,bow=0):
    # A roll around the twig (especially the hanging ones) keeps both the
    # plan and the side view broken up.
    axis = tip-origin
    side = ray(0,1,0) if abs(axis.y)>.9*axis.length else Vector((0,1,0))
    cross = axis.cross(side).normalized()
    span = (cross*cos(roll)+cross.cross(axis.normalized())*sin(roll))*axis.length*width
    start = len(part.verts)
    if not bow:
        part.frond(origin,tip,span,tile)
    else:
        # Stagger two short sprays around the same twig. One still shows
        # its broad face when the other turns edge-on.
        across = axis.normalized().cross(span)
        part.frond(origin,origin+axis*.7,(span-across)*.59,tile)
        part.frond(tip-axis*.7,tip,(span+across)*.59,tile)
        # Keep the bowed shoot's envelope independent of the card layout.
        mid = origin.lerp(tip,.5)+Vector((0,bow,0))
        end = span*.67+axis.cross(span).normalized()*(span.length*.29)
        peak = max((p+v*s).y for p,v in ((origin,span*.8),(mid,span),(tip,end)) for s in (-1,1))
        part.shoots.append((peak,origin,range(start,len(part.verts))))
    # Blend the shoot direction with the crown. Centre each length of a
    # hedge on its own stems so sunlight never repeats at the seam.
    center = origin.x if part.name.startswith("Hedge") else 0
    normal = axis.normalized()
    for i in range(start,len(part.verts)):
        x,y,z = part.verts[i]
        part.leaf_normals[i] = Vector((x-center+normal.x,-z-normal.z,.87+normal.y*.71)).normalized()


# Height of the leader, first live fork, reach of the woody limbs, trunk radius.
TREES = {
    "Fir": ((12.6,2.2,2.63,.18),(11.4,1.85,2.79,.17),(13.8,2.9,2.48,.20),(12.1,2.4,2.22,.16)),
    "Palm": ((5,0,3.42,.16),(7.5,0,3.83,.17),(10,0,3.7,.166),(13,0,3.95,.175)),
    "Birch": ((11.2,3.1,1.95,.158),(12.8,4.3,1.8,.176),(10.4,2.8,2.3,.166),(12,3.6,2.1,.19)),
    "Maple": ((10.3,2.35,3.0,.246),(9.1,1.95,3.3,.26),(11.6,3.25,2.86,.228),(9.9,2.7,2.48,.212)),
    "Poplar": ((15.8,2.5,1.36,.219),(17.6,3.9,1.26,.245),(13.8,1.94,1.12,.191),(16.3,3.4,1.58,.252)),
    "Sapling": ((4.1,1.42,1.04,.064),(5.3,1.77,.84,.075),(3.25,.78,.79,.05),(4.8,1.26,1.18,.085)),
}


def tree(levels,kind,k,copper=False):
    near,middle,far = levels
    rnd = Random(kind+str(k))
    u = rnd.uniform
    h,clear,reach,radius = TREES[kind][k]
    birch, poplar, young = kind=="Birch",kind=="Poplar",kind=="Sapling"
    broad = not (birch or poplar)
    # The same dominant pigment follows the tree through all three meshes.
    if broad:
        primary = "copper" if copper else ("leaf2","ochre0","copper","ochre0")[k]
        accent = "copper" if primary=="ochre0" else "ochre0"
    else:
        primary,accent = ("ochre1","ochre2") if k in (1,2) else ("ochre2","ochre1")
    bark = "birch" if birch else "bark"
    lean = ray(k*2.4,(.44,.84,.62,.28)[k],0)
    def stem(y):
        t = max(0,y/h)
        return lean*t**1.46+ray(t*13+k,(.24 if young else .49)*t,y)

    # The ground flare and the full stem come first for the timber survey.
    knots = [-.26,.16,.65,clear,h*.49,h*.72,h*.9,h]
    trunk = [stem(y) for y in knots]
    for part,heights,sides in ((middle,knots,6),(far,[-.26,h*.61,h],3)):
        part.tube([stem(y) for y in heights],
                  [radius*(1.57 if y<0 else 1.22 if y<.2 else 1.04-(y/h)**1.38) for y in heights],bark,sides)
    # Flute the continuous bark surface, tapering each buttress into the shaft.
    sides = 21
    heights = [-.26,.02,radius*.66,radius*1.5,*knots[2:]]
    centers = [stem(y) for y in heights]
    near.tube(centers,[max(.008,radius*(1.04-(max(y,0)/h)**1.38)) for y in heights],bark,sides)
    lobes = (5,4,6,5)[k]
    phase = u(0,2*pi)
    strength = [u(.67,1.18) for _ in range(6)]
    for i,v in enumerate(near.verts):
        ring,j = divmod(i,sides)
        center = centers[ring]
        a = 2*pi*j/sides+phase
        scale = 1+.05*sin(3*a)+.029*cos(7*a)
        if ring<5:
            offset = (a+.113*sin(a*2)+.032*ring)*lobes
            ridge = (.5+.5*cos(offset))**1.5*strength[round(offset/(2*pi))%lobes]
            scale += (1.46,1.02,.53,.21,.045)[ring]*(.18+.83*ridge)
        near.verts[i] = center+(v-center)*scale
    near.trunk_end = len(near.faces)
    count = 10 if young else 24 if poplar else 19 if birch else 16
    for j in range(count):
        t = j/(count-1)
        a = j*2.4+k+u(-.45,.45)
        y = clear+(h-clear)*t*(.87 if poplar else .91)
        # Interpolate on the real mesh, including at the slender top.
        i = next(i for i,p in enumerate(knots) if p>=y)
        origin = trunk[i-1].lerp(trunk[i],(y-knots[i-1])/(knots[i]-knots[i-1]))
        span = reach*u(.73,1.13)*(1+.17*cos(a-k))
        if poplar:
            span *= 1-.64*t**3
            rise = (h-y)*u(.21,.47)
        elif birch:
            span *= (1-.68*t*t)
            rise = (h-y)*u(.15,.39)
        else:
            span *= 1-.84*t**2.7
            rise = (h-y)*u(.16,.54)
        if j==count-1:
            rise = h-y
        elbow = origin+ray(a+u(-.33,.33),span*(.75 if poplar else .56),rise*u(.34,.66))
        tip = origin+ray(a,span,rise)
        r = radius*(.41-.32*t)*(1.15 if broad else .77)
        crook = ray(a+1.52,u(-.21,.21),u(-.12,.12))*min(1,span)
        heel = origin.lerp(elbow,.18)+ray(a,.024,r*.77)
        wrist = heel.lerp(elbow,.57)+crook
        knuckle = elbow.lerp(tip,.48)-crook*.76
        near.tube([origin,heel,wrist,elbow,knuckle,tip],
                  [r*1.36,r*.91,r*.74,r*.58,r*.31,r*.1],bark if birch and t<.52 else "bark",7)
        middle.tube([origin,elbow,tip],[r,r*.58,.009],bark,3)
        if j%3!=1:
            # Broken lower growth and bare leaders past the last leaf clusters.
            bud = wrist+ray(a-1.3,span*.26,.13+rise*.12)
            near.tube([wrist,wrist.lerp(bud,.5)+crook*.47,bud],[r*.38,r*.18,.005],"bark",5)
            near.pipe(bud,bud+ray(a-.8,.21,.36),.008,"bark",.0015,n=3)
        tile = accent if rnd.random()<.09 else primary
        branches = 3 if young else 4 if poplar else 5
        for i in range(branches):
            side = (-1)**i
            start = (wrist,elbow,tip,knuckle,knuckle.lerp(tip,.63))[i]
            coarse = (origin.lerp(elbow,.65),elbow,tip,elbow.lerp(tip,.48),elbow.lerp(tip,.81))[i]
            b = a+side*u(.56,1.92)
            length = u(.54,1.02)*(.54 if young else 1)
            lift = u(.22,.94)
            if poplar:
                length *= .52
                lift = u(.45,1.32)
            if birch:
                lift = u(-.36,.61)
            joint = start+ray(b-.18*side,length*.53,lift*length*.61+.12)
            end = start+ray(b,length,lift*length)
            near.tube([start,joint,end],[r*.29,r*.17,.004],"bark",4)
            # A few spent shoots stand clear of the leaves.
            spur = joint+ray(b+1.4*side,length*.48,lift*.23)
            near.pipe(joint,spur,.009,"bark",.002,n=3)
            roll = u(-pi,pi)
            for n in range(3):
                yaw = b+(n-1.5)*1.34+u(-.5,.5)
                size = u(.83,1.42)*(.72 if young else 1)
                base = (joint,spur,end)[n]
                slope = u(-.38,.92)
                if birch:
                    slope = u(-1.35,-.39) if n else u(-.21,.36)
                elif poplar:
                    slope = u(.64,1.43)
                delta = ray(yaw,size*cos(slope),size*sin(slope))
                tone = accent if rnd.random()<.02 else tile
                if n!=1 or (i+j)%2==0:
                    spray(near,base,base+delta,tone,roll+n*1.5,.44,size*.12)
                if n==2:
                    spray(middle,coarse,end+delta*.98,tone,roll+3,.5)
            if i%2==0:
                spray(middle,coarse,end+ray(b,.51,-.66 if birch else .58),tile,roll,.44)


def scrub(levels,hedge,k):
    near,middle = levels
    rnd = Random(("hedge" if hedge else "thorn")+str(k))
    u = rnd.uniform
    # Continue the same lattice across the seam. A ragged final stool
    # slopes down at negative source X (positive local X in Unity).
    count = 10 if hedge else 8
    height = (1.78,1.67,1.94,1.62,1.72)[k] if hedge else (1.6,2.18,1.32,1.92)[k]
    for i in range(count):
        x = (i+.5)*.4-2+u(-.09,.09) if hedge else 0
        a = (-1)**i*pi*.5+u(-.83,.83) if hedge else i*2.4
        root = ray(a,u(.04,.22),-.17)+Vector((x,0,0))
        h = height*u(.76,1.11)
        spread = u(.29,.75) if hedge else u(.39,1.04)
        if k==4 and x<0:
            h *= 1+x*.38
            spread *= 1+x*.19
        elbow = root+ray(a+u(-1.26,1.26),.49*spread,h*.37)
        top = root+ray(a,spread*.9,h*.79)
        knee = root.lerp(elbow,.53)+ray(a+1.9,.094,.076)
        near.tube([root,knee,elbow,top],[.038,.031,.022,.009],"bark",5)
        if i%5==0:
            middle.pipe(root,top,.032,"bark",.01,n=3)
        tile = "leaf0" if u(0,1)<(.68,.33,.56,.83,.58)[k] else "leaf1"
        for j in range(5):
            b = a+j*2.4
            start = elbow.lerp(top,.24*j) if j else knee
            end = start+ray(b,u(.21,.49),u(.04,.21) if not j else u(-.14,.36))
            fork = start.lerp(end,.48)+ray(b+.84,.12,.07)
            near.tube([start,fork,end],[.015,.011,.005],"bark",4)
            near.pipe(fork,fork+ray(b-.78,.22,u(.12,.39)),.006,"bark",.001,n=3)
            for sign in (-1,1):
                tip = end+ray(b+sign*.94,u(.24,.62),u(.34,.83) if j else u(.06,.56))
                spray(near,end,tip,tile,u(-pi,pi),.52,.066)
        if hedge:
            # The low laid limbs grow along the run between the upright stems.
            laid = knee+ray(pi*(i%2),.73,h*.24)
            near.tube([knee,knee.lerp(laid,.4)+ray(a,.14,.12),laid],[.021,.014,.004],"bark",4)
            spray(near,knee,laid+ray(a,.13,.48),tile,a,.46,.09)
            spray(near,laid,laid+ray(a,.39,.52),tile,a+.8,.51,.09)
        spray(middle,root,top+ray(a,.12,h*.43),tile,u(-.84,.84),.44)
        sweep = ray(a+.32,h*.48,.07)
        spray(middle,top-sweep,top+sweep,tile,u(-.39,.39),.72)
        rnd.random()  # Keep the next stem's seed when replacing the old distance sprays.


SHAPES = [(kind,k) for kind in (*TREES,"Hawthorn","Hedge") for k in range(4)]+[("Hedge",4)]


def visibility(points,area):
    """How much of each spray the sky, a high lens and the sun still reach through the sprays around it (Beer and Lambert)."""
    looks = [Vector(d).normalized() for d in ((0,1,0),(.35,1,0),(-.35,1,0),(0,1,.35),(0,1,-.35),
                                                (1,.62,0),(-1,.62,0),(0,.62,1),(0,.62,-1))]
    apart = points[None]-points[:,None]
    radius = np.sqrt(np.median(area)/pi)
    out = []
    for look in looks:
        along = apart@np.array(look)
        beside = np.linalg.norm(apart-along[:,:,None]*np.array(look),axis=2)
        # Two in five of a card's pixels are leaf.
        out.append(np.exp(-.55*((along>.15)&(beside<radius)).sum(axis=1)))
    return np.stack(out,axis=1)


def thin(middle,far,keep=3):
    """The mesh for a wide view: one in `keep` of the same sprays on the same branches, each grown to fill the
    volume of the ones left out. Its colours, normals and light are then the nearer mesh's own."""
    verts = np.array(middle.verts)
    sprays = np.array(middle.sprays)
    count = len(sprays)
    corners = verts[sprays]
    centre = corners.mean(axis=1)
    normal = np.array([[middle.leaf_normals[i] for i in ids] for ids in sprays]).mean(axis=1)
    area = np.linalg.norm(np.cross(corners[:,1]-corners[:,0],corners[:,3]-corners[:,0]),axis=1)
    tiles = sorted(set(middle.spray_tiles))
    q = (centre-centre.mean(axis=0))/np.ptp(centre,axis=0)
    # Leaf colour, place, spread, distance from the trunk, the way it faces.
    traits = np.column_stack([[t==tile for t in middle.spray_tiles] for tile in tiles]
                             +[q,q*q,q[:,:1]*q[:,1:],np.hypot(q[:,0],q[:,2]),normal])
    weight = area[:,None]*np.column_stack([np.ones(count),visibility(centre,area)])
    goal = traits.T@weight/weight.sum(axis=0)
    rng = np.random.default_rng(383)
    order = centre[:,1].argsort()
    want = round(count/keep)
    best = None
    for _ in range(4000):
        # One from each layer of the crown.
        pick = order[((np.arange(want)+rng.random(want))*count/want).astype(int)]
        seen = weight[pick]
        miss = ((traits[pick].T@seen/seen.sum(axis=0)-goal)**2).sum(axis=0)*9
        thickness = seen.mean(axis=0)/weight.mean(axis=0)-1
        score = 2*miss[0]+miss[1:].mean()+4*(thickness**2).mean()
        if best is None or score<best[0]:
            best = score,pick
    pick = best[1]
    growth = keep**(1/3)*np.sqrt(area.mean()/area[pick].mean())
    for i in pick:
        a,b,c,d = (Vector(centre[i]+(v-centre[i])*growth) for v in corners[i])
        start = len(far.verts)
        far.frond((a+b)/2,(c+d)/2,(b-a)/2,middle.spray_tiles[i])
        for j in range(8):
            far.leaf_normals[start+j] = middle.leaf_normals[sprays[i][0]+j]
    # A grown spray takes over in the moment the one it replaces leaves.
    ranks = middle.ranks()
    far.arrivals = [1-ranks[i] for i in pick]


def paint_palm(sheet,atlas):
    """Two adjoining square swatches per frond. Continue the cutouts into both gutters."""
    def paste(tile,art):
        x,y = atlas.tiles[tile]
        sheet.paste(art,(512*x,512*y))

    rng = np.random.default_rng(327)
    fibre = 22*noise(rng,512,512,9,5)+33*noise(rng,512,512,92,6)+rng.normal(0,12,(512,512))
    fibre += 14*np.gradient(fibre,axis=1).clip(-1,1)
    paste("fibre",image(rgb("826e54")+fibre[:,:,None]))
    for name in ("pinna","skirt"):
        dry = name=="skirt"
        rnd = Random(name)
        u = rnd.uniform
        art = Image.new("RGBA",(1536,2862))
        d = ImageDraw.Draw(art)
        for side in (-1,1):
            for i in range(77):
                t = (i+u(.05,.95))/77
                y = 2755-2490*t
                if dry and u(0,1)<.23:
                    continue
                dx = side*(110+480*sin(pi*t**.77)**.65)*u(.62,1.04)
                dy = -u(85,330)-165*t
                bend = u(-78,85)
                width = u(10,26)*(1-.45*t*t)
                col = rgb(rnd.choice(("ad844f","c2a473","937751") if dry else
                                     ("697957","7d8a69","5e7358","8d9468","6d8063")))*u(.81,1.16)
                def at(f,w=0):
                    return 768+dx*f, y+dy*f+bend*f*(1-f)*4+w*width
                for sign in (-1,1):
                    d.polygon([at(0),at(.33,sign),at(.78,.56*sign),at(1),at(.5)],
                              tuple(np.clip(col*(1+.12*sign),0,255).astype(int)))
                d.line((at(.7),at(1)), "#ba995d" if dry else "#a29c67", 3)
        for i in range(16):
            y = 2770-i*165
            d.line((768,y,768,y-167),"#917042" if dry else "#899457",42-2*i)
            d.line((762,y,762,y-167),"#c4a370",12-i//2)
        pixels = np.array(art.resize((512,954),Image.Resampling.LANCZOS))
        pixels[pixels[:,:,3]<SHOOT_PAD,:3] = encoded(reflectance(pixels))*255
        pixels[:,:,3] = np.maximum(pixels[:,:,3],SHOOT_PAD)
        paste(name,Image.fromarray(pixels[-512:]))
        paste(name+"Tip",Image.fromarray(pixels[:512]))


def palm(levels,k):
    """Phoenix dactylifera. FAO Plant Production & Protection Paper 156, I §3.1."""
    h,_,length,r = TREES["Palm"][k]
    near,middle,far = levels
    lean = ray(2.4*k,(.34,.69,.27,.86)[k],0)
    def stem(y):
        t = y/h
        return lean*t+ray(k+1.85,.14*sin(t*pi*1.8),y)

    for part,n in zip(levels,(15,9,5)):
        heights = [-.24,.56,h*.33,h*.66,h] if part is far else [-.24,.12,.56,h*.33,h*.66,h-.62,h]
        part.tube([stem(y) for y in heights],
                  [r*(1.56 if y<.2 else 1.24 if y<.6 or y>h-1 else 1 if part is near else 1.19)
                   for y in heights],"bark" if part is near else "fibre",n)
    near.trunk_end = len(near.faces)
    # Pruned leaf bases spiral up the column. The last courses still carry long heels.
    scars = Random(918+k).uniform
    for i in range(int((h-.37)/.019)):
        y = .16+i*.019
        a = i*2.4+k
        p = stem(y)
        side = ray(a+pi/2,scars(.093,.132),0)
        toe = r+scars(.032,.081)+.12*max(0,y-h+1)
        low = p+ray(a,r*.93,-.147)
        left = p+ray(a,r*.88,.017)
        high = p+ray(a,toe,scars(.071,.123))
        ridge = p+ray(a,toe-.006,-.012)
        j = len(near.verts)
        near.verts.extend([low,left-side,high-side*.65,high+side*.65,left+side,ridge])
        # The fibres run from the root of the sheath to the sawn face.
        uv = ((.5,1),(.03,.4),(.17,.02),(.82,.04),(.96,.47),(.5,.46))
        for face in ((0,1,5),(1,2,5),(2,3,5),(3,4,5),(4,0,5),(1,4,3,2)):
            near.face(tuple(j+n for n in face),"bark" if len(face)==4 else "fibre",[uv[n] for n in face])

    # The juvenile spears stand upright. Older leaves arch below the crown.
    skirt = (0,14,0,21)[k]
    count = (54,63,58,69)[k]
    u = Random(1400+k).uniform
    for i in range(-skirt,count):
        dry = i<0
        t = i/count
        a = k+i*2.4+u(-.14,.14)
        angle = u(-1.06,.16) if dry else .06+1.63*t+u(-.22,.22)
        bow = u(.55,1.18) if dry else u(.83,1.23)*(1-.79*t)
        roll = u(-.88,.88)
        span = length*(u(.59,.99) if dry else u(.91,1.01)*(1-.24*t**8))
        base = stem(h-.47+.47*t)
        side = ray(a+pi/2,1,0)
        def axis(s):
            # Circular arc, parameterised by distance along the midrib.
            return base+ray(a,(sin(angle)-sin(angle-bow*s))*span/bow,
                            (cos(angle-bow*s)-cos(angle))*span/bow)
        tile = "skirt" if dry else "pinna"
        width = span*.18*u(.96,1.02)
        for lod,part in enumerate(levels):
            if lod==0:
                part.tube([axis(s) for s in (0,.14,.28,.46,.64,.82,1)],
                          [.084,.045,.026,.019,.013,.009,.002],"fibre",4,False)
            elif lod==2:
                # Preserve the projected area of the 62 mm wide stalk as a tapered blade.
                j = len(part.verts)
                part.verts.extend((base-side*.062,base+side*.062,axis(.28)))
                part.face((j,j+1,j+2),"fibre",[(0,1),(1,1),(.5,0)])
            else:
                part.pipe(base,axis(.28),.056,"fibre",.018,n=3)
            start = len(part.verts)
            steps = (3,2,1)[lod]
            def edge(s,b):
                cross = ray(a,-sin(angle-bow*s),cos(angle-bow*s))
                twist = roll*(.46+.54*s)
                return axis(s)+width*(side*(b*cos(twist))+cross*(b*sin(twist)-.16*abs(b)*(lod==0)))
            for half in range(2):
                for j in range(steps):
                    lo,hi = j/steps,(j+1)/steps
                    for l,b in ((-1,0),(0,1)) if lod==0 else ((-1,1),):
                        corners = ((l,lo),(b,lo),(b,hi),(l,hi))
                        # Both sides use the same authored normal and UV. GroveSheet draws both.
                        idx = len(part.verts)
                        uv = []
                        for x,v in corners:
                            s = .28+.36*(half+v)
                            part.leaf_normals[len(part.verts)] = ray(-a,cos(angle-bow*s),.86+sin(angle-bow*s)*.53).xzy.normalized()
                            part.verts.append(edge(s,x))
                            uv.append(((x+1)*.5,1-v))
                        part.cards.add(len(part.faces))
                        part.face(tuple(range(idx,idx+4)),tile+("Tip" if half else ""),uv)
            part.shoots.append((0,base,range(start,len(part.verts))))
    ranks = near.ranks()
    middle.arrivals = list(1-ranks)
    far.arrivals = list(ranks)
    assert all(len(part.shoots)==len(ranks) and min(v[1] for v in part.verts)<0 for part in levels)
    assert 3*sum(len(f)-2 for f in far.faces) < sum(len(f)-2 for f in middle.faces)


def needles():
    """Two shoots in one Grove cell. Snow bridges adjacent twigs but leaves their tips free."""
    u = Random("rime").uniform
    rng = np.random.default_rng(63)
    art = Image.new("RGBA",(512,512))
    for x in (141,371):
        d = ImageDraw.Draw(art)
        d.line((x,477,x,49),"#544433",4)
        def twig(px,py,a,length,light):
            vx,vy = sin(a),-cos(a)
            d.line((px,py,px+vx*length,py+vy*length),"#645439",2)
            # Short needles swept forward: a shoot is a slim bristling finger and no feather.
            for i in range(int(1.4*length)):
                yaw = a+(-1)**i*u(.35,1.0)
                n = u(4,7)
                p,q = px+i/1.4*vx,py+i/1.4*vy
                tint = light*u(.68,1.32)*(.76+.42*i/(1.4*length))
                d.line((p,q,p+sin(yaw)*n,q-cos(yaw)*n),tuple(int(c*tint) for c in (40,79,65)),2)
        # Pairs of side shoots, longest low on the stem, each with two or three pairs of its own that point the same way on.
        for j in range(27):
            t = j/27
            side = (-1)**j
            y = 466-385*t+u(-5,5)
            a = side*(u(.72,.95)-.2*t)
            length = u(88,120)*(1-.76*t**2)
            light = u(.75,1.23)
            for i in range(1,4):
                s = length*(.2+.2*i)
                for turn in (-1,1):
                    if length>45 and u(0,1)<.8: twig(x+sin(a)*s,y-cos(a)*s,a+turn*u(.5,.7),length*u(.2,.36)*(1.1-.2*i),light*u(.85,1.15))
            twig(x,y,a,length,light)
        twig(x,470,0,300,1)
        twig(x,177,0,124,1.1)
    pixels = np.array(art)
    y,x = np.ogrid[:512,:512]
    wind = noise(rng,512,512,9,18)
    clumps = noise(rng,512,512,18,29)+.5*noise(rng,512,512,47,83)
    drift = (1-((x-369-12*wind)/53)**2-((y-262)/166)**4+.77*clumps+.74*wind)
    cap = (drift>0)&(x>290)&(x<454)&(y>60)&(y<453)
    shade = 188+37*np.minimum(drift[cap],1)+rng.normal(0,4,cap.sum())
    pixels[cap,:3] = np.clip(shade[:,None]+[-8,2,10],0,255)
    pixels[cap,3] = 255
    # The nearest colour runs on past every edge, or a cap of snow would wear a dark rim.
    clear = pixels[:,:,3]==0
    gap,(j,i) = distance_transform_edt(clear,return_indices=True)
    near = np.maximum(0,1-gap[clear]/24)[:,None]
    pixels[clear,:3] = pixels[j[clear],i[clear],:3]*near+np.array([31,61,53])*(1-near)
    pixels[clear,3] = SHOOT_PAD
    return Image.fromarray(pixels)


def fir(levels,k):
    """One whorl layout at every distance. The ridge buckles under snow, the last flush turns up."""
    near,middle,far = levels
    h,clear,reach,r = TREES["Fir"][k]
    u = Random(731+k).uniform
    lean = ray(k*2.4,(.16,.34,.23,.55)[k],0)
    def stem(y):
        return Vector((0,y,0))+lean*max(0,y/h)**2

    for part,sides in zip(levels,(14,6,3)):
        heights = [-.26,.16,.7,clear,h*.57,h*.82,h] if part!=far else [-.26,h*.6,h]
        part.tube([stem(y) for y in heights],
                  [r*(1.7 if y<0 else 1.22 if y<.3 else 1.04-(y/h)**1.3) for y in heights],"bark",sides)
    near.trunk_end = len(near.faces)
    for i in range(12):
        start = stem(u(.36,clear))
        near.pipe(start,start+ray(i*2.4,u(.17,.55),u(-.22,.05)),.029,"bark",.009,n=5)

    def fan(part,base,end,roll,snow,fold=False):
        axis = end-base
        side = axis.cross(Vector((0,1,0))).normalized()
        up = side.cross(axis.normalized())
        width = axis.length*(.25 if part==near else .29 if part==middle else .33)
        across = width*(side*cos(roll)+up*sin(roll))
        ridge = across.cross(axis.normalized())*.49 if fold else Vector()
        for l,b in ((-1,0),(0,1)) if fold else ((-1,1),):
            normal = (up+side*(.45*(l+b)-sin(roll))+.42*axis.normalized()).normalized()
            corners = [(p+across*s-ridge*abs(s),s,t)
                       for p,s,t in ((base,l,1),(base,b,1),(end,b,0),(end,l,0))]
            for sign in (-1,1):
                index = len(part.verts)
                uv = []
                for p,s,t in corners[::sign]:
                    part.leaf_normals[len(part.verts)] = Vector((normal.x,-normal.z,normal.y))
                    part.verts.append(p)
                    uv.append(((.76 if snow else .24)+s*.225,t))
                part.cards.add(len(part.faces))
                part.face(tuple(range(index,index+4)),"fir",uv)

    tiers,count = ((19,8),(17,9),(21,7),(18,8))[k]
    retained = []
    for j in range(tiers):
        t = 1-(1-j/tiers)**1.34
        for i in range(count):
            a = j*2.4+2*pi*i/count+u(-.21,.21)
            root = stem(clear+(h-clear)*t+u(-.33,.33)*(1-t)**.35)
            length = reach*(1-t)**.73*u(.72,1.1)
            slope = u(.3,.56)-.27*t*t
            roll = u(-.72,.72)
            snow = u(0,1)<.64+.21*cos(a-k)+.14*t
            elbow = root+ray(a,length*.69,-length*slope*.69)
            tip = root+ray(a,length,length*(.13-slope))
            radius = .018*length
            near.tube([root,elbow,tip],[radius,.4*radius,.003],"bark",4)
            start = len(near.verts)
            fan(near,root,elbow+Vector((0,radius,0)),roll,snow,True)
            fan(near,elbow,tip,-roll,snow,True)
            for side in (-1,1):
                for q in (.20,.60,.91):
                    heel = root.lerp(elbow,q)
                    twig = heel+ray(a+side*u(.46,.85),length*u(.34,.49),-length*u(-.04,.29))
                    fan(near,heel,twig,side*u(.25,1.15),snow and u(0,1)<.56)
            near.shoots.append((0,root,range(start,len(near.verts))))
            start = len(middle.verts)
            crown = root+ray(a,length,-length*(slope-.06))
            fan(middle,root,crown,roll,snow)
            fan(middle,root,elbow.lerp(tip,.5),roll+1.1,False)
            middle.shoots.append((0,root,range(start,len(middle.verts))))
            if (j+i)%4!=0:
                retained.append(len(middle.shoots)-1)
                start = len(far.verts)
                fan(far,root,crown,roll,snow)
                far.shoots.append((0,root,range(start,len(far.verts))))
    ranks = near.ranks()
    middle.arrivals = list(1-ranks)
    far.arrivals = list(ranks[retained])
    for part in levels:
        ys = [v.y for v in part.verts]
        assert min(ys)<0 and h-.01<=max(ys)<=14
