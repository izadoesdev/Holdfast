"""Open windbreaks, orchard trees and river scrub at Alder Reach."""
from functools import cache
from hashlib import sha256
import json
from math import sin, cos, pi
from random import Random

import bmesh
import bpy
import numpy as np
from PIL import Image, ImageDraw
from mathutils import Vector

from mesh import Atlas, Model, MODELS, ROOT, Part, authored, rotation
from paint import image, noise, rgb

COLORS = {
    "pine0": "384635", "pine1": "45583c", "pine2": "61734a", "bark": "524736",
    "leaf0": "535f32", "leaf1": "697941", "leaf2": "88904e", "birch": "aba590",
    "ochre0": "635f33", "ochre1": "80783d", "ochre2": "a69b51", "grass": "a19c5d",
    "rock0": "736f61", "rock1": "817f71", "rock2": "968d7e", "rush": "81804a",
    "grain": "bd9f55", "poppy": "737c3d", "daisy": "86914c", "bulrush": "728345",
    "sunflower": "71823c", "maize": "8c983b", "lavender": "738062", "flax": "738842",
    "fern": "577c37", "iris": "739153", "goldenrod": "8b883c", "thistle": "7c9064",
    "copper": "a45833", "willow": "809553", "blossom": "719044", "pineblue": "48635c"
}
# The full height of the birch tile carries its vertical grain. Use the
# other half for eight 128 px clusters, without a new sheet or material.
CROWNS = {
    "fir": ("pine0","pine1"), "leader": ("pine1","pine2"),
    "spruce": ("pineblue","pineblue","pine1"), "aspen": ("leaf0","leaf1","leaf2"),
    "gold": ("ochre0","ochre1","ochre2"), "orchard": ("leaf1","blossom","blossom"),
    "bronze": ("copper","copper","ochre0","copper"), "drape": ("leaf1","willow","willow"),
}
CROWN_CELLS = {key:(2+i%2,i//2) for i,key in enumerate(CROWNS)}


class GroveAtlas(Atlas):
    def region(self,tile):
        x,y=self.tiles["birch"]
        if tile=="birch":
            return x,y,.5,1
        if tile in CROWN_CELLS:
            i,j=CROWN_CELLS[tile]
            return x+i*.25,y+j*.25,.25,.25
        return super().region(tile)


GROVE = GroveAtlas("Grove", COLORS, 4)


def spray(name, base, rnd):
    """A stem, pairs of side shoots and clusters of individual leaves, in a 442px UV inset."""
    tile = Image.new("RGBA",(512,512))
    d = ImageDraw.Draw(tile)
    uniform = rnd.uniform

    def tint(amount):
        return tuple(int(v*amount) for v in base)

    # Broad leaves, tassels and individual ray florets read differently from
    # the fine-grained seed heads, even at the first few mip levels.
    if name in ("maize","sunflower"):
        for j in range(4):
            x=87+j*110
            y=uniform(95,190)
            d.line((x,485,x,y),tint(.89),12)
            for k in range(6):
                side=(-1)**k
                a=y+76+k*48
                tip=x+side*uniform(77,123)
                if name=="maize":
                    d.polygon([(x,a),(x+side*44,a-72),(tip,a-64),(tip+side*14,a-6),
                               (tip-side*10,a-38),(x+side*53,a-42)],tint(uniform(.72,1.24)))
                    d.line([(x,a),(x+side*50,a-55),(tip,a-57)],tint(1.38),3)
                else:
                    d.polygon([(x,a),(x+side*48,a-54),(tip,a-26),(x+side*68,a+10)],tint(uniform(.7,1.17)))
                    d.line((x,a,tip,a-26),tint(1.29),3)
            if name=="maize":
                for k in range(-3,4):
                    d.line((x,y+47,x+k*12,y-42+abs(k)*11),"#c7ad64",4)
            else:
                for k in range(19):
                    a=k*2*pi/19
                    d.line((x,y,x+51*cos(a),y+47*sin(a)),"#ffc52c" if k%2 else "#e99413",14)
                d.ellipse((x-32,y-29,x+32,y+29),"#673b17")
                d.ellipse((x-23,y-22,x+23,y+22),"#3e2a19")
                for k in range(23):
                    a,b=x+cos(2.4*k)*k,y+sin(2.4*k)*k
                    d.ellipse((a-2,b-2,a+2,b+2),"#986931")
        return tile

    if name=="fern":
        for j in range(5):
            lean=(j-2)*89
            h=408-abs(lean)*.57
            def stem(t):
                return (256+lean*t**1.6,481-h*t)
            d.line([stem(i/20) for i in range(21)],tint(1.39),5)
            for i in range(18):
                t=.17+.045*i
                x,y=stem(t)
                for sign in (-1,1):
                    w=sign*(58-38*t)
                    d.polygon([(x,y),(x+w*.44,y-14),(x+w,y-21),(x+w*.52,y-3)],
                              tint(uniform(.76,1.13)+t*.31))
        return tile

    if name in ("lavender","iris","goldenrod","thistle","flax"):
        hue,highlight={"lavender":("#785794","#bca1db"),"iris":("#5455b0","#a9a7ee"),
                       "goldenrod":("#d69624","#ffe280"),"thistle":("#983f73","#df91af"),
                       "flax":("#6a8fc4","#c3d6f0")}[name]
        for j in range(17 if name!="iris" else 9):
            x=uniform(70,445)
            y=uniform(96,228)
            foot=256+(x-256)*.68
            d.line((foot,480,x,y),tint(1.16),6)
            for side in (-1,1):
                b=uniform(180,348)
                d.polygon([(foot,480),(x+side*24,b+28),(x+side*51,b-61),(x+side*42,b+51)],
                          tint(uniform(.64,1.21)))
            if name in ("flax","iris"):
                # Flax flowers are small against the leaf, so a field reads green.
                r=31 if name=="iris" else 9
                for i in range(5):
                    a=2*pi*i/5
                    d.line((x,y,x+r*cos(a),y+r*sin(a)),hue if i%2 else highlight,r)
                d.ellipse((x-6,y-6,x+6,y+6),"#f6d273")
            else:
                for i in range(12):
                    a=x+uniform(-1,1)*(6+i*1.64 if name=="goldenrod" else 7)
                    b=y+i*(2 if name=="thistle" else 6)
                    d.ellipse((a-9,b-10,a+9,b+7),hue)
                    d.ellipse((a-6,b-11,a+2,b-4),highlight)
        return tile

    if name in ("grain","poppy","daisy","bulrush"):
        # Stems bow independently. Keep the heads inside the model UV inset.
        wheat=name=="grain"
        for j in range(52 if wheat else 21):
            x=uniform(55,457)
            y=uniform(99,245) if wheat else uniform(90,351)
            lean=uniform(-42,42)
            foot=x+lean
            tone=uniform(.63,1.14)
            d.line([(foot,480),(x+lean*.38,y+114),(x,y)],tint(tone),5)
            for side in (-1,1):
                a=y+uniform(68,137)
                d.polygon([(x+lean*.5,a+87),(x+side*25,a),(x+side*49,a-23),
                           (x+side*36,a+14)],tint(tone*.85))
            if wheat:
                for k in range(9):
                    a=x-lean*(8-k)*.045
                    d.line((a,y+k*8,a+(-1)**k*8,y+k*8-14),tint(tone*1.23),8)
                    d.line((a,y+k*8,a+(-1)**k*9,y+k*8-32),tint(1.22),2)
            elif name=="bulrush":
                if j%5==0:
                    d.line((x,y-25,x+lean*.16,y+42),"#724632",15)
                    d.line((x-3,y-22,x+lean*.16-3,y+30),"#ac794d",4)
            elif j%3==0:
                for k in range(7):
                    a=k*2*pi/7
                    d.line((x,y,x+17*cos(a),y+15*sin(a)),
                           "#e54b2d" if name=="poppy" else "#fff2cf",12)
                d.ellipse((x-7,y-7,x+7,y+7),"#41291c" if name=="poppy" else "#e4b02e")
        values=np.array(tile)
        light=np.interp(np.arange(512),[0,140,310,480],[1,1,.73,.41])
        values[:,:,:3]=(values[:,:,:3]*light[:,None,None]).clip(0,255)
        return Image.fromarray(values)

    if name in ("grass","rush"):
        rush=name=="rush"
        # Upright, folded sedge blades contrast with long, overhanging grass.
        for _ in range(48):
            x = uniform(198,314)
            dx = uniform(-126,126)
            y = uniform(47,330)+abs(dx)*.72
            tone=uniform(.62,1.29)
            bend=abs(dx)*(.34 if rush else 1.06)
            width=6.9 if rush else 4.6
            blade=[]
            for j in range(9):
                t=j/8
                blade.append((x+dx*t**1.65,480+(y-480)*t-bend*4*t*(1-t)))
            for side in (-1,1):
                edge=[(a+side*width*(1-(j/8)**2),b) for j,(a,b) in enumerate(blade)]
                d.polygon(blade+edge[::-1],tint(tone*(1+side*.19)))
            d.line(blade,tint(tone*1.26),1)
        for x,y,lean in ((163,97,-.48),(274,53,.28),(359,135,.43)):
            d.line([(252,480),(x-lean*61,y+119),(x,y)],tint(1.27),4)
            for k in range(9):
                a,b=x-k*lean*7,y+k*7
                if rush:
                    if k in (3,6):
                        d.line((a,b,a+lean*16+(-1)**k*7,b-11),"#8d7046",6)
                    continue
                tip=a+lean*16+(-1)**k*7
                d.line((a,b,tip,b-14),"#d9c488" if k%2 else "#b7a267",6)
                d.line((tip,b-14,tip+lean*7,b-26),"#caad65",2)
        # Darker tangled growth at the roots, preserving cutout alpha.
        values=np.array(tile)
        values[:,:,:3]=(values[:,:,:3]*np.linspace(1.07,.59,512)[:,None,None]).clip(0,255)
        tile=Image.fromarray(values)
        return tile

    fir = name.startswith("pine")
    # Vary the leader and narrow it towards the bud. Grow each lateral
    # from the curved centreline so gaps in the cutout reveal connected wood.
    def axis(t):
        return 256+(14 if fir else 28)*sin(5*t)*t,480-417*t
    for j in range(24):
        a,b=axis(j/24),axis((j+1)/24)
        d.line([a,b],"#483627",9-j//3)
        d.line([a,b],"#8e744e",3-j//9)
    for j in range(17):
        t = j/17
        a = (1 if j%2 else -1)*uniform(.78,1.43)
        length = uniform(143,201)*(1-t**2*.81)
        x0,y0=axis(.124+t*.8)
        dx,dy = length*sin(a),-length*cos(a)
        def lateral(u):
            return x0+u*dx,y0+u*dy+u*(1-u)*length*(.28 if fir else .52)
        d.line([lateral(k/11) for k in range(12)],"#5b4d36",4)
        for k in range(10):
            u = (k+1)/11
            cx,cy = lateral(u)
            b = a+(-1 if k%2 else 1)*uniform(.38,1.29)
            reach = uniform(37,79)*(1-u*.43)
            ex,ey = reach*sin(b),-reach*cos(b)
            d.line((cx,cy,cx+ex,cy+ey),"#685436",2)
            tone = uniform(.71,1.16)*(.83+t*.22+.13*u)
            count=18 if fir else 6
            for n in range(count):
                # Opposing ranks of needles spread at the heel of each shoot
                # and converge at its tip. Larger leaves follow alternating buds.
                v = (n+rnd.random())/count
                x,z = cx+v*ex,cy+v*ey
                yaw = b+(-1)**n*uniform(.43,1.41)*(1-.52*v)
                size = uniform(8,19 if fir else 17)
                if name=="willow":
                    size*=1.17
                vx,vz = size*sin(yaw),-size*cos(yaw)
                light = tone*uniform(.77,1.23)*(.79+.42*v)
                if fir:
                    w=rnd.randint(2,4)
                    d.line((x,z,x+vx,z+vz),tint(light*.85),w)
                    d.line((x+vx*.28,z+vz*.28,x+vx,z+vz),tint(light*1.23),w-1)
                else:
                    px,pz = x+vx*.54,z+vz*.54
                    # Long willow blades and round orchard leaves catch the
                    # light on different sides of the vein.
                    w = .16 if name=="willow" else .47 if name=="blossom" else .39
                    for side in (-w,w):
                        leaf=[(x,z),(x+vx*.26-vz*side*.84,z+vz*.26+vx*side*.84),
                              (px-vz*side,pz+vx*side),(x+vx*.81-vz*side*.55,z+vz*.81+vx*side*.55),
                              (x+vx,z+vz)]
                        d.polygon(leaf,tint(light*(1+side*.35)))
                    d.line((x,z,x+vx*.74,z+vz*.74),tint(light*1.32),1)
                    if name=="blossom" and rnd.random()<.28:
                        petal=rnd.choice(("#efc8ba","#faf0d6","#da958e"))
                        for petal_index in range(5):
                            angle=yaw+petal_index*2*pi/5
                            d.line((x,z,x+6*cos(angle),z+6*sin(angle)),petal,6)
                        d.ellipse((x-2,z-2,x+2,z+2),"#da9153")
    return tile


def crown_tiles(sheet):
    """Layer the same branch sprays radially. Solid centres survive minification
    while broken outer shoots keep a leafy silhouette above the ground."""
    x,y=(i*512 for i in GROVE.tiles["birch"])
    sheet.paste(sheet.crop((x,y,x+512,y+512)).resize((256,512),Image.Resampling.LANCZOS),(x,y))
    rnd=Random(8733)
    rng=np.random.default_rng(704)
    for key,tiles in CROWNS.items():
        crown=Image.new("RGBA",(384,384))
        for j in range(23):
            # Outer boughs first, short bright sprays at the apex.
            scale=(1-.68*(j/23)**2)*rnd.uniform(.68,1)
            width=round(202*scale)
            a,b=(i*512 for i in GROVE.tiles[rnd.choice(tiles)])
            spray=sheet.crop((a+35,b+35,a+477,b+477)).resize((width,width),Image.Resampling.LANCZOS)
            branch=Image.new("RGBA",crown.size)
            branch.paste(spray,(192-width//2,199-width))
            crown.alpha_composite(branch.rotate(j*137.51,Image.Resampling.BILINEAR))
        # Self-shade where boughs overlap. Preserve the light/dark clusters
        # within each crown even after individual twigs become subpixel.
        pixels=np.array(crown)
        v,u=np.ogrid[-192:192,-192:192]
        light=.63-.13*np.minimum(1,np.hypot(u,v)/165)
        if key in ("fir","spruce","bronze"):
            light+=.09
        pockets=noise(rng,384,384,8)+.39*noise(rng,384,384,21)
        light+=np.clip(pockets*.38,-.35,.2)
        pixels[:,:,:3]=(pixels[:,:,:3]*light[:,:,None]).clip(0,255)
        cell=np.array(Image.fromarray(pixels).resize((128,128),Image.Resampling.LANCZOS))
        # Below the material's .5 clip threshold this padding is invisible.
        # Tint it and leave enough coverage that a two-texel crown survives
        # the atlas-wide alpha test, even on a low-resolution overview.
        alpha=cell[:,:,3]
        cell[alpha==0,:3]=cell[alpha>127,:3].mean(axis=0)
        cell[:,:,3]=np.maximum(alpha,74)
        i,j=CROWN_CELLS[key]
        sheet.paste(Image.fromarray(cell),(x+i*128,y+j*128))


@cache
def grove_sheet():
    rng, rnd = np.random.default_rng(489), Random(383)
    sheet = Image.new("RGBA",(512*GROVE.columns,512*GROVE.rows))
    for tile,(i,j) in GROVE.tiles.items():
        base = rgb(COLORS[tile])
        if tile in ("bark","birch") or tile.startswith("rock"):
            def grain(x,y=None):
                return noise(rng,512,512,x,y)
            value = grain(6)*14+grain(31)*9+grain(128)*9+rng.normal(0,6,(512,512))
            if tile=="birch":
                # Paper curls at the scars, short horizontal dark lenticels.
                scars=grain(8,66)+grain(15,172)*.49
                value -= 92*np.clip((scars-.54)*6,0,1)
                value += 27*((scars>.42)&(scars<.54))
                value += 13*grain(4,185)
            elif tile=="bark":
                value += grain(19,4)*29+grain(47,14)*11
                fissure=grain(67,7)+.42*grain(121,15)
                value+=np.clip(fissure*5,-1,1)*8-39*(fissure<-.67)
                value+=np.clip(np.gradient(fissure,axis=1)*72,-14,14)
            color=base+value[:,:,None]
            # Keep additional surface variation local to this tile. A new
            # knot or mineral fleck shouldn't reseed all the other swatches.
            detail=np.random.default_rng(i+4*j)
            def texture(x,y=None):
                return noise(detail,512,512,x,y)
            if tile.startswith("rock"):
                stratum=np.arange(512)[:,None]*.078+grain(4)*3+grain(15)*.36
                seam=grain(5)+.22*grain(21)+.054*grain(76)
                color+=np.clip((np.sin(stratum)-.94)*15,0,1)[:,:,None]*23
                color-=np.maximum(0,1-abs(seam)*28)[:,:,None]*49
                color+=np.maximum(0,1-abs(seam-.041)*42)[:,:,None]*27
                moss=np.clip((grain(8)+grain(38)*.51+value*.012-.59)*3,0,1)
                color+=(rgb("83843c")+value[:,:,None]*.8-color)*moss[:,:,None]*.78
                color+=np.clip((.18-abs(moss-.4))*6,0,1)[:,:,None]*26
                # Flaking beds, quartz inclusions and pits. Highlights sit
                # on the edge above the recessed chips rather than their centre.
                rock=texture(17,26)+.56*texture(47,82)+.25*texture(171)
                chips=np.clip((rock-.32)*5,0,1)
                edge=np.gradient(chips,axis=0)
                color+=(30*edge-14*chips)[:,:,None]
                quartz=np.clip((texture(119)+rock*.22-.64)*6,0,1)
                color+=(rgb("dfd4b9")-color)*(.63*quartz*(1-moss))[:,:,None]
            else:
                # Trunks are much taller than their circumference. Split
                # the grain into short plates around flattened branch scars.
                y,x=np.ogrid[:512,:512]
                warp=texture(8,17)*3+texture(31,80)
                for a,b,w in ((132,117,37),(356,218,58),(208,343,49)):
                    ring=np.hypot((x-a)/w,(y-b+warp)*7/w)
                    knot=np.clip(1-ring,0,1)
                    lip=np.clip(1-abs(ring-1)*3,0,1)
                    color+=(rgb("322a1e")-color)*knot[:,:,None]
                    color+=(lip*34*np.sign(b-y))[:,:,None]
                flakes=texture(18,26)+.53*texture(48,79)+.3*texture(83,133)
                ridge=np.clip((flakes+.14)*4,0,1)
                color+=((ridge-.5)*13+np.gradient(ridge,axis=1)*35)[:,:,None]
                damp=np.clip((np.arange(512)[:,None]-360)/127+grain(14)*.18,0,1)
                color+=(rgb("444831")-color)*damp[:,:,None]*.78
            art = image(color)
        else:
            art = spray(tile,base,rnd)
            # Sunlit growing tips above a shaded core. Preserve the cutout.
            pixels=np.array(art)
            leaf_rng=np.random.default_rng(i+4*j)
            light=1.14-.31*np.arange(512)[:,None]/512
            if tile.startswith(("pine","leaf","ochre")):
                light*=1.21
            light=light+.12*noise(leaf_rng,512,512,7,9)+.07*noise(leaf_rng,512,512,31)
            pixels[:,:,:3]=np.clip(pixels[:,:,:3]*light[:,:,None],0,255)
            art=Image.fromarray(pixels)
        sheet.paste(art,(i*512,j*512))
    crown_tiles(sheet)
    sheet.save(MODELS/"Grove.png")


class Cards:
    """Leaf cards lit like volumes. Opposite faces of one card share the canopy
    normal, so a spray never turns into a dark flat triangle."""
    def __init__(self,*args):
        super().__init__(*args)
        self.cards=set()
        self.bowed=set()

    def frond(self,p,tip,side,tile,bow=0):
        start = len(self.faces)
        if not bow:
            Part.frond(self,p,tip,side,tile)
        else:
            # Bow the spray over its supporting branch, preserving the
            # original UV at both ends. Far meshes keep the single card.
            a,b,v=Vector(p),Vector(tip),Vector(side)
            mid=a.lerp(b,.5)+Vector((0,bow,0))
            # Twist the tip away from the midrib to break up flat silhouettes.
            tip_side=v*.67+(b-a).cross(v).normalized()*(v.length*.29)
            for sign in (-1,1):
                k=len(self.verts)
                self.verts.extend((a-v*.8,a+v*.8,mid+v,mid-v,b+tip_side,b-tip_side))
                for ids,t in (((k,k+1,k+2,k+3),1),((k+3,k+2,k+4,k+5),.5)):
                    self.bowed.add(len(self.faces))
                    self.face(ids[::sign],tile,[(0,t),(1,t),(1,t-.5),(0,t-.5)][::sign])
        self.cards.update(range(start,len(self.faces)))

    def object(self,material,collection):
        obj = Part.object(self,material,collection)
        if not self.cards:
            return obj
        data = obj.data
        normals = [(0,0,0)] * len(data.vertices)
        for index in self.cards:
            face = data.polygons[index]
            face.use_smooth = True
            for i in face.vertices:
                p = data.vertices[i].co
                normals[i] = Vector((p.x,p.y,1.45)).normalized()
        if self.bowed:
            # Splitting twisted cards changes the local frame of each corner.
            # Use the FBX exporter's triangulation before encoding split normals.
            bm = bmesh.new()
            bm.from_mesh(data)
            bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if f.index in self.bowed])
            bm.to_mesh(data)
            bm.free()
        data.normals_split_custom_set([normals[loop.vertex_index] for loop in data.loops])
        return obj


class Foliage(Cards,Part):
    pass


class Plant(Cards,Model):
    """A plant drawn close up, with `<name>_LOD1` as the cheaper mesh the landscape
    instances once the view is wide."""
    def __init__(self,name,build=None):
        super().__init__(name,GROVE)
        if build:
            build(self,True)
            far = Foliage(name+"_LOD1",(0,0,0),GROVE)
            self.parts.append(far)
            build(far,False)

    def export(self,material):
        grove_sheet()
        if reviewed_plant(self):
            group = bpy.data.collections.new(self.name)
            bpy.context.scene.collection.children.link(group)
            for part in self.parts:
                part.object(material,group)
            bpy.context.view_layer.update()
            return group
        return super().export(material)


def trunk(m,base,top,r,tip,tile,fine,lean=(0,0)):
    """Tapered trunk with a root flare; close up it is rounder and slightly sinuous."""
    a,b = Vector(base),Vector(top)
    points = [a,b]

    # Place every branch root on the actual trunk at its fork height. The
    # upper stem can be thinner than the offset introduced by trunk lean.
    def fork(y):
        for p,q in zip(points,points[1:]):
            if y<=q.y:
                return p.lerp(q,(y-p.y)/(q.y-p.y))
        return points[-1]

    if not fine:
        m.pipe(base,top,r,tile,tip,n=8)
        return fork
    points = [a.lerp(b,t)+Vector((lean[0]*sin(t*5.1),0,lean[1]*sin(t*3.7)))*t for t in (0,.04,.12,.3,.55,.8,1)]
    radii = [r*1.55,r*1.2,r,r*.85,r*.62,(r*.4+tip),tip]
    m.tube(points,radii,tile,12)
    for i in range(6):
        angle=i*2.4
        reach=.63+.21*sin(i*13)
        dx,dz=reach*cos(angle),reach*sin(angle)
        m.tube([(0,.39,0),(dx*.42,.095,dz*.42),(dx,-.084,dz)],
               [.122,.093,.014],tile,5)
    m.trunk_end=len(m.faces)
    return fork


def alternative(model,name,build):
    for suffix in ("","_LOD1"):
        part=Foliage(model.name+"_"+name+suffix,(0,0,0),GROVE)
        model.parts.append(part)
        build(part,not suffix)


def crown_fan(m,x,z,peak,low,reach,yaw,shade,rnd,rim):
    """Irregular, sloping sprays with a common tip and continuous UVs."""
    hub=len(m.verts)
    m.verts.append((x,peak,z))
    uv=[]
    for i in range(rim):
        a=i*2*pi/rim+yaw
        r=reach*rnd.uniform(.85,1.34)
        m.verts.append((x+r*cos(a),low+rnd.uniform(-.24,.24)*reach,z+r*sin(a)))
        uv.append((.5+.55*cos(a-yaw),.5+.55*sin(a-yaw)))
    for i in range(rim):
        j=(i+1)%rim
        m.cards.add(len(m.faces))
        m.face((hub,hub+1+j,hub+1+i),shade,[(.5,.5),uv[j],uv[i]])


def crown(model,tile,radius,base,variant=""):
    """Fir and spruce tiers for the steep overview camera."""
    name=model.name+("_"+variant if variant else "")
    source=next(p for p in model.parts if p.name==name)
    h=max(v[1] for v in source.verts)
    m=Foliage(name+"_LOD2",(0,0,0),GROVE)
    model.parts.append(m)
    m.pipe((0,-.35,0),(.1,h*.9,0),.21,"bark",.055,n=4)
    rnd=Random(name)
    layers=7
    for layer in range(layers):
        t=layer/(layers-1)
        yaw=2.4*layer
        # Long drooping lower tiers, tight overlapping sprays at the tip.
        reach=radius*.91*(1-.77*t**1.4)
        low=base+(h-base)*t*.89
        peak=min(h,low+(h-base)*(.23-.108*t))
        shade="leader" if tile=="fir" and layer>=4 else tile
        a,b=cos(yaw),sin(yaw)
        x,z=.12*a,.12*b
        crown_fan(m,x,z,peak,low,reach,yaw,shade,rnd,9)
        if layer%2==0:
            end=reach*.99
            start=(x,peak-(peak-low)*.65,z)
            tip=(x+end*a,low,z+end*b)
            m.frond(start,tip,(-b*end*.45,.22,a*end*.45),CROWNS[shade][0])


def pine(k):
    def build(m,fine):
        rnd = Random(3412+k)
        h = (12.6,14.5,10.4)[k]
        fork=trunk(m,(0,-.38,0),(.107,h,-.13),.181,.018,"bark",fine,(.05,.04))
        # Matching random draws keep the leader and outermost boughs in
        # place when we remove branch wood and secondary sprays.
        count = 110
        for j in range(count):
            t = j/count
            a = 2.4*j+rnd.uniform(-.47,.47)
            # Long mid-level boughs and a short leader; avoid bare spires at the tip.
            r = (2.16-.14*k)*(1-t**1.45*.86)*rnd.uniform(.71,1.23)
            x,z = r*cos(a),r*sin(a)
            y = h*((.19,.31,.16)[k]*(1-t)+t)
            center = fork(y)
            droop = rnd.uniform(-.91,-.15)*(1-t)+.55*t
            tip = (x+.107*y/h,y+droop,z-.13*y/h)
            color = "pine"+str(min(2,int(t*1.7+rnd.random())))
            if fine and j%2 == 0 and t < .85:
                # A drooping bough under each layered spray.
                mid = (x*.55+center[0],y+droop*.35+.12,z*.55+center[2])
                m.tube([center,mid,(x*.85+center[0],y+droop*.8,z*.85+center[2])],[.05*(1-t)+.012,.025,.008],"bark",4)
            elif j%(4 if fine else 8)==0:
                m.pipe(center,(x*.7,y*.4+tip[1]*.6,z*.7),.041,"bark",.012,n=4)
            m.frond(center,tip,(-.49*z,rnd.uniform(-.26,.26),.49*x),color,.14*r if fine else 0)
            if fine or j%2==0:
                m.frond(center,tip,(-.19*z,-.33*r,.19*x),color)
            if fine and j%3 == 0:
                # A second, shorter layer under the bough thickens the tier.
                under = (x*.8+center[0],y+droop-.25,z*.8+center[2])
                m.frond((center[0],y-.15,center[2]),under,(-.4*z,.1,.4*x),"pine"+str(max(0,int(t*1.7)-1)))
    m=Plant("Fir"+str(k),build)
    crown(m,"fir",2.56-.15*k,(1.67,3.66,.96)[k])
    if k==0:
        def spruce(part,fine):
            rnd=Random(562)
            trunk(part,(0,-.31,0),(0,12.5,0),.205,.025,"bark",fine)
            for layer in range(14):
                for j in range(9):
                    a=j*2.4+layer*1.71
                    r=(2.35-layer*.153)*rnd.uniform(.85,1.17)
                    if not fine and j%3==1:
                        continue
                    y=1.44+layer*.82
                    dx,dz=r*cos(a),r*sin(a)
                    tip=(dx,y-.34*r+.44,dz)
                    tile="pineblue" if j%4 else "pine1"
                    if fine:
                        part.pipe((0,y,0),tip,.046,"bark",.009,n=4)
                    part.frond((0,y+.24,0),tip,(-dz*.58,.11,dx*.58),tile,.13*r if fine else 0)
                    part.frond((0,y+.69,0),tip,(-dz*.29,-.41,dx*.29),tile)
        alternative(m,"Spruce",spruce)
        crown(m,"spruce",2.84,.84,"Spruce")
    return m


def broadleaf(part,fine,name):
    # A low spreading orchard crown, taller copper canopy and pendulous willow
    # all use the existing single-trunk footprint.
    rnd=Random(612)
    willow=name=="Willow"
    h={"Willow":8.9,"Blossom":8.1,"Copper":11.8}[name]
    fork=trunk(part,(0,-.37,0),(.16,h*.86,0),.24,.058,"bark",fine,(.11,-.08))
    count=22
    for j in range(count):
        t=j/count
        a=j*2.4
        r=(2.52 if willow else 2.08)*rnd.uniform(.76,1.14)*(1-.79*t**3)
        x,z=r*cos(a),r*sin(a)
        y=h*(.56+.4*t)
        elbow=(x*.56,y-.74,z*.56)
        origin=fork(h*(.26+.49*t))
        part.tube([origin,elbow,(x,y,z)],[.119,.072,.022],"bark",5 if fine else 3)
        for k in range(10):
            u=a+2.4*k
            dx,dz=cos(u),sin(u)
            tile=name.lower() if k%4 else ("ochre1" if name=="Copper" else "leaf1")
            if willow:
                drop=rnd.uniform(1.48,3.82)
                if not fine and k>=4:
                    continue
                start=(x+dx*.38,y+.42,z+dz*.38)
                tip=(x*1.17+dx*.54,y-drop,z*1.17+dz*.54)
                part.frond(start,tip,(-dz*.54,0,dx*.54),tile,.28 if fine else 0)
                part.frond((x*.54,y-.79,z*.54),start,(dz*.75,.44,-dx*.75),"willow")
            else:
                tip=(x+dx*1.02,y+rnd.uniform(-.38,1.19),z+dz*1.02)
                if not fine and k>=4:
                    continue
                part.frond((x*.62,y-.58,z*.62),tip,(-dz*.83,.25,dx*.83),tile,.29 if fine else 0)
                part.frond((x*.74,y-.35,z*.74),tip,(dz*.42,.72,-dx*.42),tile)


def aspen(k):
    def build(m,fine):
        rnd = Random(8932+k)
        bark = "birch" if k else "bark"
        h = 10.4+k*1.62
        fork=trunk(m,(0,-.31,0),(.23,h,.1),.193,.032,bark,fine,(.08,.06))
        for i in range(19):
            t = i/19
            a = i*2.4+rnd.uniform(-.34,.34)
            # The orchard variety forks into a rounder crown than the upright birch.
            r = (1.94-k*.61)*rnd.uniform(.64,1.21)*sin(pi*(.18+t*.8))**.62
            origin = fork(h*(.29+t*.65))
            x,y,z = r*cos(a),origin[1]+rnd.uniform(.91,1.67),r*sin(a)
            if fine:
                # A bent limb that thins out into the crown.
                elbow = (origin[0]*.5+x*.5,origin[1]*.4+y*.6+.25,origin[2]*.5+z*.5)
                m.tube([origin,elbow,(x,y,z)],[.085*(1-t*.68),.05*(1-t*.5),.015],bark,6)
            else:
                m.pipe(origin,(x,y,z),.079*(1-t*.68),bark,.017,n=5)
            for j in range(10):
                b = a+j*2.4
                dx,dz = cos(b),sin(b)
                span = rnd.uniform(.78,1.32)*(1-k*.17)
                base = (x*.81,y-.45,z*.81)
                top = (x+dx*span,y+rnd.uniform(-.61,1.16),z+dz*span)
                hue = "ochre" if k and i%3 else "leaf"
                tint = hue+str(min(2,int(1.56*t+rnd.random()*1.44)))
                side=(dz*.62,rnd.uniform(-.44,.44),-dx*.62)
                if not fine and j>=7:
                    continue
                m.frond(base,top,side,tint,.28*span if fine else 0)
                if j%2==0:
                    m.frond(base,top,(-.27*dz,.51,.27*dx),tint)
    m=Plant("Aspen"+str(k),build)
    if k:
        gold, copper = distant_cards(m, "_LOD2", "_Copper_LOD2")
        m.parts.append(gold)
        alternative(m,"Copper",lambda part,fine: broadleaf(part,fine,"Copper"))
        m.parts.append(copper)
    else:
        tree, willow, blossom = distant_cards(m, "_LOD2", "_Willow_LOD2", "_Blossom_LOD2")
        m.parts.append(tree)
        for name in ("Willow","Blossom"):
            alternative(m,name,lambda part,fine: broadleaf(part,fine,name))
        m.parts.extend((willow, blossom))
    return m


STONE_LIBRARY = ROOT/"Art"/"Stone.blend"
REVIEWED_PLANTS = {
    "Brush": (ROOT/"Art"/"Brush.blend", "faad5eb26aad27baef1e5c6daa2373a25e8b9197169e7fe3d013f2a3cb18d873"),
    "Aspen0": (ROOT/"Art"/"Orchard.blend", "c264c86fc9ac4bf367fee7819ec616e1e3da0c35cecdc043b5ecd6cb28d7fa4c"),
    "Aspen1": (ROOT/"Art"/"Aspen.blend", "82510624c3eada05d8eb0afc70ea3a0fe102b6caafa2e55e27e2fae277d77695"),
}


class AuthoredCards(Foliage):
    """Keep the two sides separate. The closed-mesh loader welds coincident points."""
    def __init__(self, obj, library_digest):
        super().__init__(obj.name, (0,0,0), GROVE)
        self.library_digest = library_digest
        data = obj.data
        if not data.polygons or not data.has_custom_normals or "Paint" not in data.uv_layers:
            raise ValueError(f"{obj.name}: missing leaf cards, split normals or Paint UVs")
        paint = data.uv_layers["Paint"].data
        for tri in data.loop_triangles:
            a,b,c = (paint[i].uv for i in tri.loops)
            if abs((b-a).cross(c-a)) <= 1e-10:
                raise ValueError(f"{obj.name}: collapsed Paint UVs")
        self.verts = [(v.co.x, v.co.z, -v.co.y) for v in data.vertices]
        self.faces = [p.vertices[:] for p in data.polygons]
        self.smooth = [p.index for p in data.polygons if p.use_smooth]
        self.uvs = [loop.uv[:] for loop in paint]
        self.normals = [n.vector[:] for n in data.corner_normals]

    def object(self, material, collection):
        obj = super().object(material, collection)
        obj.data.normals_split_custom_set(self.normals)
        return obj


def distant_cards(model, *suffixes):
    library, _ = REVIEWED_PLANTS[model.name]
    library_digest = sha256(library.read_bytes()).digest()
    names = [model.name+suffix for suffix in suffixes]
    with bpy.data.libraries.load(str(library), link=True) as (available, source):
        missing = set(names).difference(available.objects)
        if missing:
            raise ValueError(f"{library}: missing {sorted(missing)}")
        source.objects = names
    try:
        for obj in source.objects:
            bpy.context.scene.collection.objects.link(obj)
        graph = bpy.context.evaluated_depsgraph_get()
        return [AuthoredCards(obj.evaluated_get(graph), library_digest) for obj in source.objects]
    finally:
        bpy.data.libraries.remove(source.objects[0].library)


def checked_library(library, parts):
    # The catalogue can queue detached meshes before an artist saves a new revision.
    digest = sha256(library.read_bytes())
    revision = digest.digest()
    for part in parts:
        if part.library_digest != revision:
            raise ValueError(f"{library} changed while loading {part.name}. Restart the bake.")
    return digest


def reviewed_plant(model):
    """Preserve the approved custom normals only while the entire bake is unchanged."""
    if model.name == STONE_LIBRARY.stem:
        checked_library(STONE_LIBRARY, model.parts)
        return False
    if model.name not in REVIEWED_PLANTS:
        return False
    library, expected = REVIEWED_PLANTS[model.name]
    digest = checked_library(library, (p for p in model.parts if isinstance(p, AuthoredCards)))
    target = MODELS/f"{model.name}.fbx"
    if not target.is_file():
        return False
    for p in model.parts:
        if not isinstance(p, Cards):
            return False
        data = (p.name, p.atlas.name, p.pivot, p.verts, p.faces, p.uvs, p.smooth,
                sorted(p.cards), sorted(p.bowed), getattr(p,"normals",()))
        digest.update(json.dumps(data, default=list, allow_nan=False).encode())
    digest.update(target.read_bytes())
    return digest.hexdigest()==expected


def brush():
    def build(m):
        rnd = Random(26)
        count = 40
        for i in range(count):
            a = 2*pi*i/count
            radius = rnd.uniform(.32,1.19)
            x,z = cos(a)*radius,sin(a)*radius
            y = rnd.uniform(.77,2.28)-.48*radius
            if i%2==0:
                m.tube([(.12*x,-.11,.12*z),(x*.45,y*.5,z*.45),(x*.78,y*.79,z*.78)],[.035,.02,.008],"bark",4)
            elif i%3==0:
                m.pipe((.12*x,-.11,.12*z),(x*.78,y*.79,z*.78),.031,"bark",.009,n=4)
            side=(-.53*sin(a),.17,.53*cos(a))
            fork=(x*.45,y*.5,z*.45)
            m.frond(fork,(x,y,z),side,"leaf"+str(i%2),.13)
            m.frond((x*.12,-.07,z*.12),(x*.89,y*.67,z*.89),(.32*cos(a),-.12,.32*sin(a)),"leaf0",.12)
        for j in range(9):
            a=j*2.4
            x,z=cos(a),sin(a)
            m.frond((.09*x,1.02,.09*z),(.83*x,1.48+.49*sin(4.3*j),.83*z),
                    (-z*.46,.15,x*.46),"leaf1" if j%3 else "leaf0",.12)
    def briar(m):
        for j in range(26):
            a=j*2.4
            dx,dz=cos(a),sin(a)
            h=.87+.52*sin(4.91*j)
            m.tube([(0,-.13,0),(dx*.46,h*.56,dz*.46),(dx*.93,h*.67,dz*.93)],[.032,.02,.009],"bark",4)
            m.frond((0,-.04,0),(dx,h,dz),(-dz*.54,.24,dx*.54),"blossom" if j%3==0 else "leaf0",.18)
            if j%2==0:
                m.frond((dx*.17,.42,dz*.17),(dx*.83,1.32+.19*sin(3.7*j),dz*.83),
                        (-dz*.49,.12,dx*.49),"blossom" if j%4==0 else "leaf1",.23)
            m.frond((dx*.51,h*.64,dz*.51),(dx*1.23,.16,dz*1.23),(-dz*.4,.05,dx*.4),"leaf1")
    m=Plant("Brush")
    build(m)
    flowering=Foliage("Brush_Briar",(0,0,0),GROVE)
    briar(flowering)
    far,far_briar = distant_cards(m, "_LOD1", "_Briar_LOD1")
    m.parts.extend((far,flowering,far_briar))
    return m


def boulders():
    # Each LOD1 shares its master's mesh. The Blender modifiers reduce
    # the faces and fit each stone back to its original bounds.
    def build(part, _fine):
        # A name-only cache hit could pair a new digest with an older mesh.
        part.library_digest = sha256(STONE_LIBRARY.read_bytes()).digest()
        part.fit(authored.__wrapped__(STONE_LIBRARY.stem,part.name),(0,0,0),(1,1,1))

    m=Plant(STONE_LIBRARY.stem,build)
    alternative(m,"Ledge",build)
    alternative(m,"Scree",build)
    return m


def tuft():
    m, rnd = Plant("Tuft"), Random(67)
    # Taller central growth with shorter, splayed shoots on the outside.
    # Offset satellite clumps to avoid the regular crossed-card silhouette.
    for cx,cz,count,scale in ((0,0,6,1),(.16,-.09,3,.62),(-.14,.14,2,.48)):
        for i in range(count):
            a = i*2.4+rnd.uniform(-.3,.3)
            spread=(i+1)/count
            x,z = cos(a)*scale,sin(a)*scale
            h = (.46-.19*spread)*scale*rnd.uniform(.85,1.15)
            bend=.04+.21*spread
            m.frond((cx+x*.04,-.028,cz+z*.04),(cx+x*bend+.046*scale,h,cz+z*bend),
                    (-z*.15,.018,x*.15),"rush" if spread<.75 else "grass")
    # Alternate instanced meshes share the grass atlas and clearance rules.
    for variety in ("Grain","Poppy","Daisy","Bulrush","Sunflower","Maize","Lavender","Flax",
                    "Fern","Iris","Goldenrod","Thistle"):
        patch=Foliage("Tuft_"+variety,(0,0,0),GROVE)
        m.parts.append(patch)
        if variety=="Grain":
            for row in range(3):
                x=(row-1)/3.25
                z=rnd.uniform(-.07,.07)
                patch.frond((x,-.08,z),(x+.052,.83+row*.036,z),(.045,0,.69),"grain")
                patch.frond((x,-.08,z),(x-.042,.78,z+.03),(-.069,0,.66),"grain")
            continue
        if variety in ("Sunflower","Maize","Lavender","Flax"):
            height={"Sunflower":1.21,"Maize":1.29,"Lavender":.67,"Flax":.73}[variety]
            for row in (-1,1):
                for j in (-1,1):
                    x,z=row*.232+rnd.uniform(-.033,.033),j*.269+rnd.uniform(-.036,.036)
                    h=height*rnd.uniform(.86,1.04)
                    patch.frond((x,-.065,z),(x+.054,h,z),(.04,.018,.39),variety.lower())
                    patch.frond((x,-.065,z),(x-.046,h*.94,z+.025),(.318,0,-.055),variety.lower())
                    if variety=="Lavender":
                        patch.frond((x,-.04,z),(x+row*.225,h*.77,z+j*.19),(-j*.19,.04,row*.22),"lavender")
            continue
        if variety=="Fern":
            for j in range(9):
                dx,dz=cos(j*2.4),sin(j*2.4)
                r=.31+j*.042
                patch.frond((0,-.035,0),(dx*r,.68-j*.055,dz*r),(-dz*.253,0,dx*.253),"fern")
            continue
        for i in range(7):
            a=i*2.4
            x,z=cos(a),sin(a)
            h=rnd.uniform(.36,.58)*{"Bulrush":2.35,"Iris":1.79,"Goldenrod":1.61,"Thistle":1.27}.get(variety,1)
            patch.frond((x*.09,-.045,z*.09),(x*.19,h,z*.19),(-z*.23,0,x*.23),
                        variety.lower() if i<3 else "rush")
    return m


def models():
    for k in range(3):
        yield pine(k)
    for k in range(2):
        yield aspen(k)
    yield boulders()
    yield tuft()
