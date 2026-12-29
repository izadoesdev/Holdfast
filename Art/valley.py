"""Open windbreaks, orchard trees and river scrub at Alder Reach."""
from functools import cache
from math import sin, cos, pi
from random import Random

import autumn
import numpy as np
from PIL import Image, ImageDraw
from mathutils import Vector

from mesh import Atlas, Model, MODELS, RESOURCES, Part, blender, rotation
from paint import encoded, image, noise, rgb

COLORS = {
    "bark": "524736", "birch": "c6c1b4", "grass": "a19c5d", "rush": "81804a",
    "grain": "bd9f55", "poppy": "737c3d", "daisy": "86914c", "bulrush": "728345",
    "sunflower": "71823c", "maize": "8c983b", "lavender": "738062", "flax": "738842",
    "fern": "577c37", "iris": "739153", "goldenrod": "8b883c", "thistle": "7c9064",
}


GROVE = Atlas("Grove", ("skirt","skirtTip","fir","bark","leaf0","leaf1","leaf2","birch","ochre0","ochre1","ochre2",
                       "grass","rock0","rock1","rock2","rush","grain","poppy","daisy","bulrush",
                       "sunflower","maize","lavender","flax","fern","iris","goldenrod","thistle","copper",
                       "pinna","pinnaTip","fibre"),4)


def spray(name, base, rnd):
    """Crop and grass cutouts, within the 442 px UV inset."""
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

    raise ValueError(f"Missing Grove spray for {name}")


def sandstone(sheet):
    # Paint relative to half reflectance. The field gives the stone its local colour.
    rng=np.random.default_rng(731)
    def grain(x,y=None):
        return noise(rng,512,512,x,y)
    def scan(tile):
        with Image.open(RESOURCES/f"{tile}.png") as picture:
            return picture.getchannel("B")
    def paint(tile,value):
        shade=value-value.mean()
        colour=encoded(np.clip(.5+shade,0,1))
        i,j=GROVE.tiles[tile]
        sheet.paste(image(np.rint(255*colour)).convert("RGB"),(i*512,j*512))

    # A single split slab from the same scan as the cliff. Cross joints cut through the beds.
    slab=scan("Ledges").crop((347,669,650,874)).resize((512,512),Image.Resampling.BICUBIC)
    seam=grain(5,3)+.14*grain(23)+.038*grain(91)
    crack=np.maximum(0,1-abs(seam)*39)
    grit=grain(41,59)+.8*grain(177)+rng.normal(0,.8,(512,512))
    chips=np.clip((grain(29,53)+.45*grit-.77)*5,0,1)
    face=.052*grit+.11*np.gradient(chips,axis=0)-.09*chips-.27*crack
    paint("rock0",face+np.asarray(slab)*.0013)

    # Uneven layers end at a fracture, but continue around the edge of a block.
    y=np.arange(512)[:,None]+11*grain(3,5)+2*grain(13,31)
    beds=np.interp(y,np.arange(-32,545,4),rng.normal(0,.07,145))
    split=np.maximum(0,1-abs(grain(4,17)+.15*grain(23,83))*10)
    paint("rock1",face+.5*beds+.05*grain(4,30)-.14*split+.09*np.gradient(split,axis=0)+.085*grain(7,8))
    sand=np.asarray(scan("Scree").resize((512,512)),dtype="f")
    paint("rock2",.0018*sand+.043*grit)
    sheet.save(MODELS/"Grove.png")


def paint_fir(sheet,atlas):
    x,y=atlas.tiles["fir"]
    sheet.paste(autumn.needles(),(512*x,512*y))


@cache
def grove_sheet(patch=None):
    path = MODELS/"Grove.png"
    if patch and path.exists():
        sheet = Image.open(path)
        patch(sheet,GROVE)
        sheet.save(path)
        return
    rng, rnd = np.random.default_rng(489), Random(383)
    # The grass and crops began this far into the shared MT19937 stream.
    # Preserve their exact stems and seeds after removing the old trees.
    rnd.getrandbits(144351*32)
    sheet = Image.new("RGBA",(512*GROVE.columns,512*GROVE.rows))
    for tile,tint in COLORS.items():
        i,j = GROVE.tiles[tile]
        base = rgb(tint)
        if tile in ("bark","birch"):
            def grain(x,y=None):
                return noise(rng,512,512,x,y)
            value = grain(6)*14+grain(31)*9+grain(128)*9+rng.normal(0,6,(512,512))
            if tile=="birch":
                # Paper curls at the scars, short horizontal dark lenticels.
                scars=grain(8,66)+grain(15,172)*.49
                value -= 112*np.clip((scars-.57)*7,0,1)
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
            if tile=="birch":
                # Coal-black plates opening through the paper low on the stem.
                plates=texture(13,36)+texture(44,87)*.54+texture(113,210)*.36
                split=np.clip((plates-.91+y*.00138)*8,0,1)
                color+=(rgb("373632")-color)*split[:,:,None]*.88
            else:
                # Break vertical fissures with short lifting slabs and lichen.
                plates=texture(33,84)+.41*texture(69,235)
                color+=((plates*13)+(np.gradient(plates,axis=0)*34))[:,:,None]
                lichen=np.clip((texture(17,41)+.68*texture(39,121)+.3*texture(119,255)-.63)*4,0,1)
                color+=(rgb("878570")-color)*lichen[:,:,None]*.52
            damp=np.clip((np.arange(512)[:,None]-435)/84+grain(14)*.18,0,1)
            color+=(rgb("444831")-color)*damp[:,:,None]*.62
            art = image(color)
        else:
            art = spray(tile,base,rnd)
            # Sunlit growing tips above a shaded core. Preserve the cutout.
            pixels=np.array(art)
            leaf_rng=np.random.default_rng(i+4*j)
            light=1.14-.31*np.arange(512)[:,None]/512
            light=light+.12*noise(leaf_rng,512,512,7,9)+.07*noise(leaf_rng,512,512,31)
            pixels[:,:,:3]=np.clip(pixels[:,:,:3]*light[:,:,None],0,255)
            art=Image.fromarray(pixels)
        sheet.paste(art,(i*512,j*512))
    for name in autumn.SHOOTS:
        x,y=GROVE.tiles[name]
        sheet.paste(autumn.shoot(name),(x*512,y*512))
    autumn.paint_palm(sheet,GROVE)
    paint_fir(sheet,GROVE)
    sandstone(sheet)


class Cards:
    """Leaf cards lit like volumes. Opposite faces of one card share the canopy
    normal, so a spray never turns into a dark flat triangle."""
    def __init__(self,*args):
        super().__init__(*args)
        self.cards=set()
        self.leaf_normals={}
        self.shoots=[]
        self.sprays=[]
        self.spray_tiles=[]
        self.arrivals=None

    def frond(self,p,tip,side,tile):
        start = len(self.faces)
        self.sprays.append(tuple(range(len(self.verts),len(self.verts)+4)))
        self.spray_tiles.append(tile)
        Part.frond(self,p,tip,side,tile)
        self.cards.update(range(start,len(self.faces)))
        if self.name.endswith(("_LOD1","_LOD2")) and self.name.startswith(("Maple","Sapling")):
            # Include a little more of the transparent margin on the large middle sprays.
            expand = .09 if self.name.startswith("Sapling") else .071
            w,h = self.atlas.columns,self.atlas.rows
            self.uvs[-8:] = [(u+(u*w%1-.5)*expand/w,v+(v*h%1-.5)*expand/h) for u,v in self.uvs[-8:]]

    def ranks(self):
        """When each spray leaves as a tree thins, from 0 to 1."""
        if self.arrivals:
            return self.arrivals
        sprays = self.shoots or self.sprays
        order = list(range(len(sprays)))
        Random(self.name.replace("_Copper","")).shuffle(order)
        # The close mesh retains more bare twigs in front of the squad.
        last = .962 if self.shoots else .994
        ranks = np.empty(len(sprays))
        ranks[order] = [(i+.5)/len(sprays)*last for i in range(len(sprays))]
        return ranks

    def object(self,material,collection):
        obj = Part.object(self,material,collection)
        if hasattr(self,"stone_normals"):
            obj.data.normals_split_custom_set_from_vertices([blender(n) for n in self.stone_normals])
        if not self.cards:
            return obj
        data = obj.data
        if self.name.startswith(tuple(autumn.TREES)):
            # Both faces and both halves of a bent spray leave together. Wood keeps 255.
            colour = np.ones((len(data.vertices),4),'f')
            sprays = [ids for _,_,ids in self.shoots] or [range(ids[0],ids[0]+8) for ids in self.sprays]
            for ids,rank in zip(sprays,self.ranks(),strict=True):
                colour[ids,3] = rank
            assert np.count_nonzero(colour[:,3]<1)==4*len(self.cards)
            data.color_attributes.new(name="Parting",type="BYTE_COLOR",domain="POINT").data.foreach_set("color_srgb",colour.ravel())
        if self.leaf_normals:
            # Compare principal stretches in square swatches, including distant crowns.
            data.calc_loop_triangles()
            leaves = [t for t in data.loop_triangles if t.polygon_index in self.cards]
            xyz = np.asarray(self.verts)[[t.vertices[:] for t in leaves]]
            uv = np.asarray(self.uvs)[[t.loops[:] for t in leaves]]*(self.atlas.columns,self.atlas.rows)
            frame = np.linalg.solve(uv[:,1:]-uv[:,:1],xyz[:,1:]-xyz[:,:1])
            major,minor = np.linalg.svd(frame,compute_uv=False).T
            if np.any(major>1.5*minor):
                raise ValueError(f"{self.name}: stretched leaves")
        normals = [(0,0,0)] * len(data.vertices)
        for index in self.cards:
            face = data.polygons[index]
            face.use_smooth = True
            for i in face.vertices:
                p = data.vertices[i].co
                normals[i] = self.leaf_normals.get(i) or Vector((p.x,p.y,1.45)).normalized()
        data.normals_split_custom_set([normals[loop.vertex_index] for loop in data.loops])
        return obj


class Foliage(Cards,Part):
    pass


class Plant(Cards,Model):
    """A plant drawn close up, with `<name>_LOD1` and `_LOD2` as the cheaper meshes the landscape
    instances once the view is wide."""
    def __init__(self,name):
        super().__init__(name,GROVE)

    def export(self,material):
        # A stone-only bake must leave every leaf and crop texel untouched.
        path = MODELS/"Grove.png"
        if self.name=="Stone" and path.exists():
            sandstone(Image.open(path))
        else:
            grove_sheet(autumn.paint_palm if self.name.startswith("Palm") else
                        paint_fir if self.name.startswith("Fir") else None)
        if self.name.startswith("Palm"):
            import bpy
            sheet = bpy.data.materials.get("GroveSheet")
            if not sheet:
                sheet = (material(GROVE) if callable(material) else material).copy()
                sheet.name = "GroveSheet"
            material = sheet
        return super().export(material)


# Opposite corners, metres, in the original survey frame. Preserve the root as well as the span.
STONE_BOUNDS = {
    "Stone": ((-1.777,-.720,-1.381),(1.482,1.097,1.215)),
    "Stone_Ledge": ((-1.658,-.661,-1.290),(1.429,1.226,1.383)),
    "Stone_Scree": ((-1.538,-.286,-1.405),(1.582,.696,1.566)),
}


def boulders():
    from scipy.spatial import ConvexHull

    # Offset the split faces by a rolling sphere. At the maps' .56–1.12 scale
    # the same 43 mm shoulder runs from 24 to 48 mm, including at a joint.
    radius=.043
    hand=.09/.56

    def rounded(core,level):
        # The face tangencies are the distant chamfers. Only the close
        # mesh needs samples between them on the cylinders and corners.
        hull=ConvexHull(core)
        normals=[[] for _ in core]
        close=.995

        def sample(i,n,limit=close):
            n=n/np.linalg.norm(n)
            if all(n@m<limit for m in normals[i]):
                normals[i].append(n)

        def tangents(limit=close):
            for tri,eq in zip(hull.simplices,hull.equations):
                for i in tri: sample(i,eq[:3],limit)

        for axis in np.vstack([np.eye(3),-np.eye(3)]):
            sample((hull.points@axis).argmax(),axis)
        tangents(.77)
        wear=[np.mean(fan,axis=0) if fan else None for fan in normals]
        if level==2:
            # Over a whole valley a shoulder is far thinner than a pixel. Keep the bare block.
            normals=[[] if fan is None else [fan/np.linalg.norm(fan)] for fan in wear]
        if level==0:
            tangents()
            for tri,adj,eq in zip(hull.simplices,hull.neighbors,hull.equations):
                for j,other in enumerate(adj):
                    a,b=eq[:3],hull.equations[other,:3]
                    if a@b>.94: continue
                    for i in np.delete(tri,j):
                        for t in (.25,.5,.75): sample(i,a*(1-t)+b*t)
            for i,fan in enumerate(normals):
                if fan: sample(i,np.mean(fan,axis=0))
        points,shading=[],[]
        for p,fan,direction in zip(core,normals,wear):
            for n in fan:
                points.append(p+radius*n)
                shading.append(Vector(n+.46*direction).normalized())
        return points,shading

    def build(part,level):
        name=part.name.split("_LOD")[0]
        lo,hi=np.array(STONE_BOUNDS[name])
        part.stone_normals=[]
        rnd=Random(name)

        if name=="Stone":
            blocks=[
                (hi[1],-.13,.12,[(-1.45,-.38),(-1.19,-.88),(-.27,-1.13),(.08,-.91),
                                 (.45,.45),(.14,1),(-.78,.84),(-1.26,.47)]),
                (.71,.12,-.17,[(.15,-.91),(.68,-1.06),(1.23,-.57),(1.11,.22),
                               (.71,.64),(.51,.44)])]
            pocket=(-1.20,.64,.24,1.20,.86,-.12)
        elif name=="Stone_Ledge":
            blocks=[
                (hi[1],.19,-.18,[(-1.35,-.48),(-.93,-.94),(.01,-1.12),(.25,-.09),(-.91,.34),(-1.24,.15)]),
                (.88,.11,-.13,[(.09,-1.08),(.64,-.88),(1.18,-.59),(.96,-.24),(.32,-.10)]),
                (.61,.08,-.07,[(-1.09,.79),(.95,-.19),(1.21,.34),(.81,.79),(-.58,1.12),(-1.26,.96)])]
            pocket=(-1.02,.35,.27,1.24,.79,-.12)
        else:
            blocks=[
                (hi[1],-.21,.13,[(-1.17,-.74),(-.9,-1.17),(-.25,-.93),(.06,-.39),(-.64,.08),(-1.03,-.13)]),
                (.52,.13,-.06,[(-.45,.08),(.25,-.32),(.55,.22),(.02,.59),(-.28,.50)]),
                (.43,-.12,-.08,[(.09,-.83),(.56,-.95),(.97,-.55),(.84,-.21),(.31,-.39)]),
                (.30,.06,-.03,[(-1.03,.49),(-.65,.21),(-.53,.55),(-.78,.76),(-1.06,.71)]),
                (.37,-.04,-.07,[(.23,.65),(.85,.36),(1.12,.62),(.56,1.18),(.29,.98)])]
            pocket=(.39,.67,.16,.92,.69,-.255)

        def broken(foot):
            """Split long edges where the stone cracked, never quite in line."""
            foot=np.array(foot,dtype=float)
            out=[]
            for a,b in zip(foot,np.roll(foot,-1,axis=0)):
                run=b-a
                cuts=int(np.linalg.norm(run)/.5)
                out.append(a)
                for i in range(1,cuts+1):
                    t=(i+rnd.uniform(-.27,.27))/(cuts+1)
                    push=rnd.uniform(.05,.13)*4*t*(1-t)
                    out.append(a+run*t+push*np.array((run[1],-run[0]))*turn(foot))
            return np.array(out)

        def turn(foot):
            x,z=foot.T
            return np.sign(np.sum(x*np.roll(z,-1)-z*np.roll(x,-1)))

        blocks=[(height,dx,dz,broken(foot) if level<2 else np.array(foot,dtype=float)) for height,dx,dz,foot in blocks]
        plan=np.vstack([foot for *_,foot in blocks])
        scale=(hi[[0,2]]-lo[[0,2]]-2*radius)/np.ptp(plan,axis=0)

        def fit(xz):
            return lo[[0,2]]+radius+(xz-plan.min(0))*scale

        def surface(points,normals,bedding=None):
            hull=ConvexHull(points)
            ids={}
            for i in hull.vertices:
                ids[i]=len(part.verts)
                part.verts.append(hull.points[i])
                part.stone_normals.append(normals[i])
            for tri,eq in zip(hull.simplices,hull.equations):
                a,b,c=hull.points[tri]
                n=eq[:3]
                if np.cross(b-a,c-a)@n<0: tri=tri[::-1]
                tile="rock0" if bedding else "rock2"
                projection=hull.points[tri][:,[0,2]]
                if abs(n[1])<=.75:
                    projection[:,0]=hull.points[tri,0 if abs(n[2])>abs(n[0]) else 2]
                    projection[:,1]=hull.points[tri,1]
                    if bedding:
                        # Continue the bedding around the sides along the dip.
                        tile="rock1"
                        projection[:,1]-=hull.points[tri][:,[0,2]]@bedding+.5
                uv=.5+projection/4
                part.smooth.append(len(part.faces))
                part.face(tuple(ids[i] for i in tri),tile,uv)
            return hull

        for height,dx,dz,foot in blocks:
            base=fit(foot)
            center=base.mean(0)
            # The widest course is buried. Each shoulder retreats from it.
            shoulder=np.array([center+(v-center)*rnd.uniform(.82,.98) for v in base])
            # A bed splits along one plane. Let the weather take more from
            # some shoulders than others without tilting the cap into flakes.
            cap=np.array([center+(v-center)*rnd.uniform(.49,.93) for v in base])
            dip=cap@(dx,dz)
            if height>1:
                # The top bulges a little.
                cap=np.vstack((cap,center))
                dip=np.r_[dip,center@(dx,dz)+.05]
            top=height-radius+dip-dip.max()
            assert top.min()>hand
            buried=max(-.3,lo[1]+.09) if level<2 else lo[1]
            core=[(x,buried+radius,z) for x,z in base]
            core.extend((x,y,z) for (x,z),y in zip(cap,top))
            for (x,z),y in zip(shoulder,top):
                core.append((x,max(hand,y*rnd.uniform(.42,.86)),z))

            rock=surface(*rounded(core,level),(dx,dz))
            outline=ConvexHull(rock.points[:,[0,2]])
            assert rock.points[outline.vertices,1].max()<=.2*height

            if level==2: continue
            # Each underside meets a separate footing of earth, recessed on
            # level ground and keyed back into the survey pivot on a slope.
            bed=[(x,buried+.005,z) for x,z in base]
            bed.extend((x*.77,lo[1],z*.77) for x,z in base)
            bed.append((0,lo[1],0))
            surface(bed,[Vector((x-center[0],y,z-center[1])).normalized() for x,y,z in bed])

        # A sand tongue in the sheltered cleft, carried with the split as
        # the map turns the block. Feather its toe into the bed.
        x,z,crest,runout,width,toe=pocket
        drift=[(x,crest,z),(x,-.28,z)]
        normals=[(0,1,0),(0,-1,0)]
        if name=="Stone_Scree":
            # Carry the ridge to the last stone, then turn down into the soil.
            drift.append((.22,.043,1.03))
            normals.append(Vector((-.11,1,.20)).normalized())
        toes=24 if level<2 else 12
        for i in range(toes):
            u,v=cos(i*2*pi/toes),sin(i*2*pi/toes)
            run=min(x-lo[0],width) if u<0 else runout
            reach=hi[2]-z if v>0 else width
            drift.append((x+run*u*(1+.32*v*v),toe,z+reach*v*(1+.32*u*u)))
            normals.append(Vector(((crest-toe)*u/run,1,(crest-toe)*v/reach)).normalized())
        sand=surface(drift,normals)
        assert abs(sand.equations[:,1]).min()>=cos(33*pi/180)

        xyz=np.array(part.verts)
        assert len(part.faces)<=(4000,700,200)[level], (part.name,len(part.faces))
        assert all(0<u<.75 and .5<v<.625 for u,v in part.uvs)
        assert np.allclose(xyz.min(0),lo,atol=.09*(level==2)) and np.allclose(xyz.max(0),hi,atol=.09*(level==2))

    m=Plant("Stone")
    for name in STONE_BOUNDS:
        for level in range(3):
            part=m
            if level or name!=m.name:
                part=Foliage(name+("_LOD%d"%level if level else ""),(0,0,0),GROVE)
                m.parts.append(part)
            build(part,level)
    for near,far in zip(m.parts[::3],m.parts[1::3],strict=True):
        assert set(map(tuple,far.verts))<=set(map(tuple,near.verts))
    return m


def yard_litter(m,kind):
    """Paper, split packing boards and tins caught against a wall, or piled on a torn sack."""
    rnd=Random(m.name)
    heap=kind=="Heap"
    if heap:
        m.hull([(-.045,1.21,.69,.15,0,0),(.074,.97,.56,.18,-.033,.04),
                (.13,.52,.32,.08,-.09,.025)],"bag",top="log")
    for i in range({"Heap":27,"Drift":15,"Paper":9}[kind]):
        x=rnd.uniform(-.66,.66) if heap else -.63+1.43*rnd.random()**2
        z=rnd.uniform(-.33,.33) if heap else rnd.uniform(-.36,.36)*(.83-.53*x)
        y=.014+.12*max(0,1-(x/.66)**2-(z/.38)**2) if heap else .012
        tile=rnd.choice(("cream","lamp","rust","plank","fabric","zinc","rug","alloy"))
        angle=rnd.randrange(180)
        if i%7==0 and kind!="Paper":
            # A crushed can lying on its rim.
            m.pipe((x,.032,z),(x+.14,.038,z+.05),.047,tile,tip=.039,cap="steel",n=6)
        elif i%4==0:
            m.block((x,y,z),(.29,.035,.071),tile,rot=rotation(7,angle,6))
        else:
            w=rnd.uniform(.052,.134)
            k=len(m.verts)
            for u,v,h in ((-1,-.43,.009),(.9,-.51,.012),(.75,.58,.03),(-.74,.36,.004)):
                m.verts.append(Vector((x,y,z))+rotation(y=angle)@Vector((u*w,h,v*w)))
            m.face((k,k+3,k+2,k+1),tile)
    assert max(v[1] for v in m.verts)<=.2


def yard_goods(model):
    """Low stacks along the wall. Keep even the tallest jars under half a metre across."""
    from district import BAZAAR, VILLAGE, bag, canvas
    def piece(kind,atlas=BAZAAR,**materials):
        part=Part("Tuft_Yard"+kind,atlas=atlas)
        part.survey_cover(**materials)
        model.parts.append(part)
        return part
    for kind in ("Drift","Paper","Heap"):
        yard_litter(piece(kind),kind)

    m=piece("Stack",fabric="canvas")
    # Two courses of blocks. A loose tarp hangs over one end.
    for i in range(2):
        for j in range(4):
            for k in (-1,1):
                m.block(((j-1.5)*.464,.091+.222*i,k*.234),(.451,.215,.451),
                        "lime" if (j+i+k)%3 else "brick",rot=rotation(y=1.4*sin(j*3+i)))
    sections=[]
    for i in range(9):
        x=-.96+.164*i
        sections.append([(x+.026*sin(i*3+j),y+.027*cos(i*4+j)-.14*max(0,1-i),
                          z+.023*sin(i+j)) for j,(y,z) in enumerate(
                          ((.146,-.519),(.45,-.498),(.475,-.39),(.469,.12),(.48,.47),(.177,.512)))])
    canvas(m,sections,"fabric")
    for x in (-.68,.174):
        m.tube([(x,.06,-.56),(x,.526,-.477),(x,.541,.475),(x,.066,.561)],.018,"bag",4)

    m=piece("Cart",night="rubber")
    for s in (-1,1):
        z=s*.452
        m.lathe((-.291,.26,z-.05),(-.291,.26,z+.05),
                [(0,.242),(.18,.281),(.84,.281),(1,.242)],"night",12,top="wood")
        m.pipe((-.291,.26,z-.083),(-.291,.26,z+.083),.065,"steel",n=7)
        m.bar((-.887,.254,s*.265),(.994,.042,s*.289),.071,.083,"log")
        for h in (.367,.491):
            m.block((-.298,h,s*.372),(1.25,.097,.051),"wood",rot=rotation(0,0,-6))
        m.block((-.297+s*.587,.442,0),(.048,.256,.745),"wood",rot=rotation(0,0,-6))
    m.block((-.292,.267,0),(1.22,.059,.758),"plank",rot=rotation(0,0,-6))
    bag(m,(-.339,.39,.024),.81,.246,.51,"bag",12)

    m=piece("Timber")
    for i in range(12):
        row=0 if i<5 else 1 if i<9 else 2
        z=(i-(2,6.5,10)[row])*.201
        h=.067+row*.155
        m.pipe((-.87+.11*sin(i),h,z),(.81+.14*cos(i*3),h+.024,z+.025*sin(i)),
               .104,"wood" if i%3 else "log",tip=.089,cap="bag",n=6)
    for x in (-.48,.42):
        m.tube([(x,.04,-.49),(x,.36,-.37),(x,.492,-.22),(x,.492,.22),
                (x,.36,.37),(x,.04,.49)],.022,"rust",5)

    m=piece("Logs",rust="log")
    for i in range(9):
        row=0 if i<4 else 1 if i<7 else 2
        z=(i-(1.5,5,7.5)[row])*.186
        h=.061+row*.149
        m.pipe((-.52+.08*sin(i*5),h,z),(.55+.073*cos(4*i),h+.017,z+.02*sin(i)),
               .096,"log" if i%3 else "rust",tip=.087,cap="wood",n=6)

    m=piece("Bricks")
    for i in range(3):
        for j in range(3):
            for k in range(1+(i+2*j)%3):
                m.block(((i-1)*.398+.038*k,.043+k*.131,(j-1)*.212),(.378,.129,.198),
                        "brick" if (j+k)%3 else "lime",rot=rotation(y=2*sin(i+5*k)))

    m=piece("Sacks")
    for x in (-.43,.43): m.block((x,.022,0),(.113,.105,.764),"log")
    for j in range(4): m.block((0,.09,(j-1.5)*.199),(1.21,.049,.171),"plank")
    for i in range(3):
        bag(m,((i-1)*.396,.204,.025*sin(i)),.75,.223,.45,"bag",84+9*i)
    bag(m,(.068,.368,.01),.84,.19,.442,"canvas",7)

    m=piece("Tyres",night="rubber",earth="rubber")
    for x,y,z in ((-.31,-.027,-.036),(.32,-.017,.09),(-.27,.169,-.014)):
        m.lathe((x,y,z),(x,y+.202,z),[(0,.261),(.19,.322),(.79,.322),(1,.269),(1,.171),(.08,.171)],
                "night",12,top="earth")

    m=piece("Drums")
    for x,z,tile in ((.26,.073,"rust"),(-.261,-.067,"fabric")):
        m.pipe((x,-.026,z),(x,.675,z),.218,tile,n=10,cap="zinc")
        for h in (.19,.438,.658): m.pipe((x,h,z),(x,h+.024,z),.229,"steel",n=10)
        m.pipe((x+.11,.682,z),(x+.11,.712,z),.039,"log",n=6)

    m=piece("Oven",night="brick",rust="brick")
    # A clay dome on a brick hearth, with a soot-black throat set back from the lip.
    x=-.142
    m.lathe((x,-.031,.067),(x,.349,.067),[(0,.527),(.81,.523),(.94,.552),(1,.552)],"brick",14)
    m.lathe((x,.338,.067),(x,1.041,.067),[(0,.528),(.19,.535),(.54,.469),(.76,.366),
            (.93,.227),(1,.096)],"rust",16)
    m.block((x,.331,-.488),(.636,.088,.291),"earth",.054)
    arch=[(-1,0)]+[(sin(i*pi/10),.65+cos(i*pi/10)) for i in range(-5,6)]+[(1,0)]
    m.sweep([[(x+u*r,.365+h*r,z) for u,h in reversed(arch)] for r,z in
             ((.296,-.20),(.276,-.512),(.214,-.544),(.195,-.476))],"earth","night")
    for j in range(3):
        for i in range(3-j):
            a=.394+.112*i+.054*j
            m.pipe((a,.046+.098*j,-.312+.043*sin(4*i+j)),(a+.02,.057+.098*j,.327),
                   .057,"log",cap="wood",n=6)

    m=piece("Bin",VILLAGE,night="rubber")
    m.hull([(.059,.473,.421,.056,0,.018),(.886,.561,.536,.045,0,0)],"fabric")
    m.block((0,.903,0),(.627,.058,.589),"web",.054)
    m.block((0,.948,.019),(.551,.055,.427),"fabric",.06)
    for sign in (-1,1):
        m.pipe((sign*.194,.089,.196),(sign*.286,.089,.196),.105,"night",n=8)
        m.block((sign*.184,.932,.283),(.049,.097,.136),"trim")
    m.pipe((-.247,.969,.319),(.247,.969,.319),.028,"steel",n=6)
    bag(m,(.431,.152,-.238),.481,.37,.43,"web",39)

    m=piece("Bottles",VILLAGE)
    for x,z,h,tile in ((-.291,.048,1.031,"rust"),(.097,.077,.786,"cargo"),(.396,-.226,.69,"zinc")):
        r=.15*h+.033
        m.lathe((x,-.018,z),(x,h,z),[(0,r),(.07,r),(.09,.93*r),(.76,.93*r),
                (.818,.81*r),(.871,.34*r)],tile,9,top="trim")
        m.pipe((x,h*.86,z),(x,h,z),.034,"steel",n=6)
        m.pipe((x-.069,h*.964,z),(x+.069,h*.964,z),.021,"alloy",n=5)

    m=piece("Pallet",VILLAGE)
    for i in range(3):
        turn=rotation(y=4*i-5)
        at=Vector((-.072*i,.177*i-.024,.038*i))
        for j in (-1,0,1):
            m.block(at+turn@Vector((j*.585,.083,0)),(.113,.149,.929),"log",rot=turn)
        for j in range(5):
            m.block(at+turn@Vector((0,.153,.183*(j-2))),(1.427,.04,.151),
                    "plank" if (i+j)%4 else "wood",rot=turn)

    m=piece("Bench",VILLAGE)
    for s in (-1,1):
        for v in (-.213,.216):
            m.bar((s*.608,-.028,v),(s*.608,.443,.78*v),.073,.068,"trim")
        m.bar((s*.608,.396,.154),(s*.608,.981,.338),.058,.059,"steel")
        m.block((s*.608,.399,0),(.081,.054,.482),"trim")
    for j in range(3):
        m.block((0,.447,(j-1)*.161),(1.713,.053,.144),"wood")
        m.block((0,.601+.145*j,.173+.046*j),(1.713,.124,.044),"plank",rot=rotation(17))

    m=piece("Bicycle",VILLAGE,night="rubber")
    # Two open rims, crossed spokes and a diamond frame leaning into the wall.
    for x in (-.548,.548):
        rim=[(x+.337*cos(i*pi/8),.329+.337*sin(i*pi/8),0) for i in range(17)]
        m.tube(rim,.032,"night",5)
        for i in range(0,8,2): m.bar(rim[i],rim[i+8],.009,.01,"alloy")
    axle=(-.548,.329,0)
    crank=(-.081,.285,0)
    post=(-.215,.812,0)
    fork=(.373,.805,0)
    for a,b in ((axle,crank),(axle,post),(crank,post),(post,fork),(crank,fork),
                ((.548,.329,0),(.319,1.012,0)),(post,(-.249,.929,0))):
        m.bar(a,b,.043,.039,"rust")
    m.block((-.245,.94,0),(.246,.054,.146),"night",.046)
    m.tube([(.217,1.034,-.248),(.332,1.021,-.15),(.332,1.021,.15),(.217,1.034,.248)],.022,"trim",5)
    m.pipe((-.081,.285,-.046),(-.081,.285,.046),.093,"steel",n=8)
    m.bar((-.535,.321,0),(-.39,.007,-.139),.023,.022,"trim")

    m=piece("Leaves",VILLAGE)
    rnd=Random("leaf fall")
    for i in range(46):
        x=rnd.random()
        y=.018+.048*(1-x)*rnd.random()
        at=Vector((1.53*x*x-.693,y,rnd.uniform(-.41,.41)*(1-.6*x)))
        turn=rotation(8,rnd.uniform(0,360),rnd.uniform(-11,11))
        k=len(m.verts)
        m.verts.extend(at+turn@Vector(p) for p in ((-.114,0,0),(.016,.021,.068),
                      (.085,.027,.027),(.113,.008,-.01),(.025,.016,-.068)))
        m.face(tuple(range(k,k+5)),rnd.choice(("bag","rust","log","straw","rug","wood")))

    for part in model.parts:
        if "Yard" in part.name:
            large=part.name.endswith(("Stack","Cart","Timber","Bench","Bicycle","Pallet"))
            radius=1.12 if large else 1.07 if part.name.endswith(("Paper","Heap","Drift","Leaves")) else .78
            assert max(x*x+z*z for x,y,z in part.verts)<=radius**2,part.name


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
    # Small, flexible growth and loose scraps use the same vehicle pressure as grass.
    bush=Foliage("Tuft_YardBush",(0,0,0),GROVE)
    m.parts.append(bush)
    for i in range(15):
        a=i*2.4
        x,z=cos(a),sin(a)
        r=.19+.031*i
        bush.frond((x*.04,-.05,z*.04),(x*r,.5-.019*i,z*r),(-z*.267,.045,x*.267),
                   "fern" if i%3==0 else "leaf"+str(i%2))
    thorns=Foliage("Tuft_YardThorns",(0,0,0),GROVE)
    m.parts.append(thorns)
    for i in range(27):
        x,z=cos(i*2.4),sin(i*2.4)
        r=.29+.015*i
        thorns.frond((.19*x,-.126,.19*z),(r*x,.64-.017*i,r*z),(-z*.265,.052,x*.265),
                     "leaf1" if i%3 else "fern")
    yard_goods(m)
    return m


def deciduous(kind,k):
    name = kind+("End" if k==4 else str(k))
    model = Plant(name)
    def grow(root):
        levels = [root]
        for suffix in ("_LOD1","_LOD2") if kind in autumn.TREES else ("_LOD1",):
            part = Foliage(root.name+suffix,(0,0,0),GROVE)
            model.parts.append(part)
            levels.append(part)
        if kind=="Palm":
            autumn.palm(levels,k)
            return
        if kind=="Fir":
            autumn.fir(levels,k)
            return
        if kind in autumn.TREES:
            autumn.tree(levels,kind,k,root is not model)
        else:
            autumn.scrub(levels,kind=="Hedge",k)
        # Fit only the outermost shoots to the crown, keeping their stems fixed.
        height = max(peak for peak,_,_ in root.shoots)
        shoots = []
        for _,p,ids in root.shoots:
            rise = max(root.verts[i].y for i in ids)-p.y
            if rise>0:
                shoots.append(((height-p.y)/rise,p,ids))
        limit = max(1,min(scale for scale,_,_ in shoots))
        for scale,p,ids in shoots:
            if scale<=limit:
                for i in ids:
                    root.verts[i] = Vector([a+(b-a)*scale for a,b in zip(p,root.verts[i])])
        middle = levels[1]
        scale = height/max(v[1] for v in middle.verts)
        middle.verts = [(x,y*scale,z) for x,y,z in middle.verts]
        if kind in autumn.TREES:
            autumn.thin(middle,levels[2])
        for part in levels:
            x,y,_ = zip(*part.verts)
            if min(y)>0 or kind=="Hedge" and (min(x)>=-2 or max(x)<=2):
                raise ValueError(f"{part.name}: lost ground contact or hedge overlap")
    grow(model)
    if name=="Maple0":
        copper = Foliage(name+"_Copper",(0,0,0),GROVE)
        model.parts.append(copper)
        grow(copper)
    return model


def models():
    for kind,k in autumn.SHAPES:
        yield deciduous(kind,k)
    yield boulders()
    yield tuft()
