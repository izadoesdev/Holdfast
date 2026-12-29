"""Rural infrastructure at Alder reach. Each prop has its own UV'd mesh."""
from collections import namedtuple
from hashlib import sha256
from functools import cache
from itertools import combinations
import json
from math import atan2, cos, degrees, hypot, pi, radians, sin, tan
from random import Random

import bpy
import mesh
import rime
import numpy as np
from mathutils import Vector
from PIL import Image

from autumn import TREES
from hud import output
from interior import STAIRS, STAIRWELL, STEPS, TOP, UPPER, UPPER_WINDOWS, rural
from mesh import Atlas, Model, MODELS, RESOURCES, Part, UV_INSET, UV_SPAN, rotation
from paint import SWATCHES, finish, image, noise, rgb

FINISHES = {name: SWATCHES[name] for name in (
    "alloy","bag","bark","brick","canvas","cargo","crate","cream","crete","glass",
    "lamp","log","night","plank","red","roof","rust","steel","straw","trim","vent",
    "web","wood","zinc")}
FINISHES.update(plaster="bdb198", clay="905842", timber="867056", decking="887460",
                brick="92604a", roof="646960", log="655344", wood="847156", rust="804f3e",
                fabric="5d6458", rug="7a4a3a")


class VillageAtlas(Atlas):
    """Metres per swatch on unsplit faces. A short chimney gets a few
    bricks across, and a slat gets a strip of grain along its long axis.
    Walls with openings and round parts keep their continuous UV islands."""
    sizes = {"brick":(6.4,3.25), "clay":(3.75,6.4), "roof":(4.4,7.3),
             "zinc":(3.2,2.6), "timber":(4.6,3), "plank":(2.45,.94),
             "log":(3.2,.62), "wood":(2.1,.49), "bark":(2.1,.54)}

    def region(self, tile):
        if tile=="snow":
            x,y=self.tiles["cream"]
            return x,y-1/32,1,1/16
        if tile=="footing" and self is VILLAGE:
            # A narrow strip between wood and fabric, clear of both sets of UVs.
            x,y=self.tiles["fabric"]
            return x,y-1/32,1,1/16
        if tile=="earth":
            # Warm, dust-darkened lime at the base of the drum, clear of the curved edge.
            x,y=self.tiles["lime"]
            return x+.562,y+.737,.09,.068
        return super().region("clay" if tile=="pantile" else tile)

    def quad(self, tile, verts, ids):
        if tile=="pantile":
            # Register the pans across all the overlapping rows on each pitch.
            length = self.sizes["clay"][1]
            sheet = round(sum(verts[i].x for i in ids)/len(ids)/length)
            return [(.01+abs(verts[i].z)*.245,.5+verts[i].x/length-sheet) for i in ids]
        if tile not in self.sizes:
            return super().quad(tile, verts, ids)
        a,b,c,d = (Vector(verts[i]) for i in ids)
        edges = ((b-a+c-d)*.5,(d-a+c-b)*.5)
        # In roof paint U runs down the pitch. Individual pieces can
        # be turned through 90 degrees or laid on the opposite slope.
        if tile in ("brick","cream","plaster","crete"):
            swap = abs(edges[0].y)>abs(edges[1].y)
        elif tile in ("clay","roof","zinc"):
            swap = abs(edges[0].y)<=abs(edges[1].y)
        else:
            swap = edges[0].length<edges[1].length
        u,v = edges[::-1] if swap else edges
        w,h = self.sizes[tile]
        du,dv = min(1,u.length/w),min(1,v.length/h)
        # Sample a different section of the same material on neighbouring
        # boards. Keep mortar courses level around all four chimney faces.
        center=(a+b+c+d)*.25
        x = (1-du)*((center.x*.71+center.z*.39+center.y*1.67)%1)
        y = (1-dv)*(.5 if tile=="brick" else (center.z*.54+center.x*.37+center.y*.83)%1)
        if tile in ("plaster","cream"):
            # Only the main wall has a damp course. Keep it off lintels and coping.
            y,dv=.18+.59*y,.59*dv
        if tile in ("clay","roof","zinc") and u.y>0:
            x,du=x+du,-du
        if tile in ("brick","cream","plaster","crete") and v.y>0:
            y,dv=y+dv,-dv
        corners = ((0,0),(0,1),(1,1),(1,0)) if swap else ((0,0),(1,0),(1,1),(0,1))
        return [(x+s*du,y+t*dv) for s,t in corners]


VILLAGE = VillageAtlas("Village", FINISHES, 6)
# Retain the door and window slots used by the game. The souk has no tree
# bark or webbing, so give its roof lime and glazed tesserae that space.
BAZAAR = VillageAtlas("Bazaar", [{"bark":"lime","web":"mosaic"}.get(k,k) for k in FINISHES]+["footing"], 8)
BAZAAR.sizes = dict(VillageAtlas.sizes, plaster=(10,3.2), cream=(9,3.2), crete=(5,4),
                    mosaic=(18,4), red=(3.8,3), straw=(3.8,3), fabric=(3.8,3))
BAZAAR_COLOURS = dict(FINISHES, footing="81755e", plaster="c1a684", cream="d1bfa2", brick="9d745c",
                      lime="ad9677", mosaic="587370", red="964938", straw="b78543",
                      fabric="46695c", rug="774b40", timber="705946", log="544538")


@cache
def village_sheet(atlas=VILLAGE):
    # Walls already project their UVs continuously across the window and door cuts.
    # Relief is independent of albedo so stains and grain do not emboss the surfaces.
    rng = np.random.default_rng(373)
    weather = np.random.default_rng(119)
    bazaar = atlas is BAZAAR
    n = 512 if bazaar else 320
    sheet = Image.new("RGB",(n*atlas.columns,n*atlas.rows))
    normals = Image.new("RGB",sheet.size)
    masks = Image.new("RGB",sheet.size)
    y,x = np.mgrid[:n,:n]/n
    # Work in the visible part of each swatch. Continue the pattern into the
    # padding so downsampling never adds a contrasting line at an edge.
    u0,v0 = (x-UV_INSET)/UV_SPAN,(y-UV_INSET)/UV_SPAN
    edge = np.minimum.reduce([u0,v0,1-u0,1-v0])

    def grain(cols,rows=None):
        return noise(rng,n,n,cols,rows)

    for name,(i,j) in atlas.tiles.items():
        base = rgb((BAZAAR_COLOURS if bazaar else FINISHES)[name])
        cloud = grain(5)*.61+grain(14)*.39+grain(49)*.31
        grit = rng.normal(0,1,(n,n))
        tone = cloud*18+grit*5
        height = grit*.018
        if name in ("plaster","brick","timber","cargo"):
            tone -= np.clip((y-.65)*3+grain(41,6)*.14,0,1)*44
            tone -= np.clip((.25-y)*5,0,1)*26
        if name in ("brick","clay"):
            # On roof planes U runs from ridge to eave. Pantile flutes line
            # up across the courses, while masonry has a staggered bond.
            clay = name=="clay"
            u,v = (v0*27,u0*12) if clay else (u0*26,v0*36)
            u += .025*cloud
            v += .039*cloud
            if not clay:
                u += .5*(np.floor(v)%2)
            course = rng.uniform(-1,1,(45,35))[np.floor(v).astype(int)+4,np.floor(u).astype(int)+3]
            body = rgb("c28156" if clay else "a75d43")
            base = base+(body-base)*np.maximum(0,course)[:,:,None]
            tone += 14*course
            if clay:
                # A narrow convex roll over a wide concave pan. A little
                # kiln colour survives on the noses between darker laps.
                roll = np.exp(-22*(u%1-.5)**2)
                lip = (v+.057*roll+.031*course)%1
                gap = np.exp(-lip*12)
                tone += 23*roll+13*lip-42*gap-9+9*(lip>.903)
                height += .89*roll+.57*lip+.13*course-.15*gap
            else:
                joint = np.minimum(.465-abs(u%1-.5), (.43-abs(v%1-.5))*.76)
                face = np.clip(joint*12+.096*grit+.14,0,1)
                # Coal dust has worked into the joints as well as the brick faces.
                if not bazaar:
                    base = base*.84+rgb("514842")*.16
                mortar = rgb("b0a08a" if bazaar else "876f60") + cloud[:,:,None]*7
                base += (mortar-base)*(1-face)[:,:,None]
                tone += 5*grit*face-17*np.exp(-8*abs(joint-.045))
                height += face*(.53+.17*course+.05*grit)
                if not bazaar:
                    height *= .58
        if name in ("timber","wood","log","plank","bark","decking","crate"):
            tone += grain(7,119)*15+grain(5,51)*14
            # Tapered growth rings bow around knots and pull apart at split grain.
            rings = 66*y+cloud
            for a,b in ((.28,.38),(.74,.81)):
                radius = np.hypot(6*(x-a),24*(y-b))
                rings += 3*np.exp(-radius)*np.sign(y-b)
                tone += (12*np.cos(11*radius)-18)*np.exp(-radius)
            fibre = np.sin(2*pi*rings)
            tone += 6*fibre
            height += .048*fibre-.18*((fibre<-.83)&(cloud>.38))
            if name in ("timber","plank","crate","decking"):
                pitch = {"timber":21,"plank":6,"crate":7,"decking":3}[name]
                seam = v0*pitch+.019*cloud
                tone += rng.uniform(-12,11,pitch)[np.floor(seam).astype(int)%pitch]
                joint = abs((seam+.5)%1-.5)
                tone += 12*np.exp(-((joint-.086)*30)**2)-39*np.exp(-(joint*18)**2)
                height += .32*np.clip(joint*11,0,1)
                # Recessed iron nails at both ends of the short boards.
                if name in ("plank","crate","decking"):
                    head = np.hypot((np.minimum(u0,1-u0)-.063)*n, (joint-.26)*n/pitch)
                    tone += np.where(head<1.68,-57,0)+np.where((head>1.68)&(head<2.4),24,0)
                    height -= .27*np.clip(2.3-head,0,1)
        if name in ("roof","cargo","zinc","vent"):
            seam = x*59 if name=="cargo" else y*(47 if name=="roof" else 9)
            fold = np.cos(2*pi*seam)
            height += .23*fold
            tone += fold*8+grain(7,92)*7
            tone -= (seam%7<.21)*18
        metal = float(name in ("steel","alloy","zinc"))
        rough = .49 if metal else .81
        if not bazaar:
            rough = .61 if metal else .865
            metal *= .48
        if name in ("rust","steel","alloy","zinc","roof","cargo"):
            patina = cloud+grain(27,5)*.24+grit*.09
            oxide = patina>.72
            base = base+(rgb("764a34")-base)*oxide[:,:,None]*.72
            if metal and not bazaar:
                metal *= 1-.72*oxide
                rough += (.865-rough)*(.72*oxide)
        if name in ("plaster","brick","timber") and not (bazaar and name=="plaster"):
            runoff = noise(weather,n,n,72,5)
            damp = np.clip((y-.73)*5+cloud*.47+runoff*.25,0,1)
            base = base+(rgb("716c4d")-base)*damp[:,:,None]*.48
            tone -= np.maximum(0,runoff)*np.clip(.54-y,0,1)*31
            # Mineral haze just above the damp line, then ochre runoff
            # down individual channels below the eaves.
            chalk = np.exp(-((v0-.829-.038*cloud-.017*runoff)*18)**2)
            tone += 15*chalk-11*np.clip(1-13*v0,0,1)
            base += (rgb("856744")-base)*(np.clip(runoff-.32,0,1)*np.maximum(.74-v0,0)*.54)[:,:,None]
            if name=="plaster":
                # Chipped limewash with bits of masonry showing at the foot.
                chips = cloud+.23*runoff+.11*grit+.53*damp
                mortar = ((y*38%1<.16)|((x*28+.5*np.floor(y*38))%1<.08))
                worn = np.clip((chips-.74)*6,0,1)
                brick = rgb("a47255")+mortar[:,:,None]*42
                base += (brick-base)*worn[:,:,None]
                height -= .35*worn+.15*worn*mortar
                tone += 13*((chips>.65)&(chips<.74))
        if name in ("clay","roof"):
            streak = noise(weather,n,n,6,83)
            stain = np.clip(.97*cloud+streak*.38+grit*.08-.31,0,1)
            base = base+(rgb("606337" if name=="clay" else "914829")-base)*stain[:,:,None]
            # Lichen colonies follow damp seams and gather at the eaves.
            crust = .67*cloud+.46*noise(weather,n,n,19)+.25*noise(weather,n,n,85)+.08*grit
            crust += .37*u0**3 + (.24*gap if name=="clay" else .11*fold)
            moss = np.clip(5*(crust-.68),0,1)
            base += (rgb("737343")-base)*moss[:,:,None]
            tone += 23*((crust>.625)&(crust<.68))-11*moss
            height += (.23+.058*grit)*moss
            if name=="clay" and not bazaar:
                # Smoke dulls the fired faces evenly. Keep the rolls and dark laps legible.
                base=base*.32+rgb("855243")*.68
                tone=tone*.46+cloud*8
                height*=.63
            if name=="roof":
                # Lap joints, sheet-to-sheet variation and paired fixing rows.
                panel = y*8
                tone += weather.uniform(-13,12,8)[panel.astype(int)]
                fixing = (panel%1<.085)&(abs((x*4+.5)%1-.5)<.022)
                tone += fixing*36-19*(x*4%1<.03)
                height += .24*fixing+.13*(x*4%1)
        if name in ("bag","fabric","rug","canvas"):
            weave = np.sin(x*2*pi*114)*np.sin(y*2*pi*107)
            tone += weave*9
            height += .064*weave
            if name=="rug":
                edge = np.minimum.reduce([x,y,1-x,1-y])-UV_INSET
                border = (edge>.035)&(edge<.13)
                diamonds = np.abs((x*9)%1-.5)+np.abs((y*9)%1-.5)
                tone += np.where(border,32,-6)*(diamonds<.42)
                tone += 42*((edge>.138)&(edge<.156))-24*((edge>.018)&(edge<.035))
        if name=="glass":
            # Cool skylight above a soft, uneven reflected tree line.
            sky = np.clip((.52-y+grain(6)*.095)*10,0,1)
            base = base+(rgb("748a91")-base)*sky[:,:,None]*.67
            tone = (1-y)*15-9+noise(weather,n,n,72,3)*4
            # Keep the panes smooth except for the rolled putty along the frame.
            rim = np.clip((.055-edge)*26,0,1)
            tone -= rim*13
            height = .63*rim+.04*grain(4)
        if name=="decking":
            # Raised grain around the splits in the bridge planks.
            knots = np.sin(53*x+5*cloud)*np.exp(-((y-.56)*11)**2)
            split = noise(weather,n,n,6,132)+.32*knots
            tone += knots*11-42*(split>.79)
            height -= np.maximum(split-.57,0)*.42
        if name=="crete":
            pores = (grit+cloud*.4)>1.51
            tone -= pores*25+np.maximum(0,cloud)*13
            height -= pores*.11
            stone = noise(weather,n,n,97)+.14*grit
            fleck = np.clip((abs(stone)-.56)*4,0,1)
            tone += 21*fleck*np.sign(stone)
            height += .116*fleck
        if not bazaar and name in ("red","cream","canvas","bag","fabric"):
            line = np.exp(-((edge-.035)*119)**2)
            tone += 8*grain(7,62)-12*line
            height += .13*line
        if not bazaar and name=="straw":
            tone += grain(87,7)*26
        offset = (i*n,j*n)
        if bazaar:
            if name in ("plaster","cream","lime"):
                # The wall island spans a whole storey. Work in metres so a
                # curved trowel stroke stays round across the cuts for openings.
                aspect=1.28 if name=="lime" else 3
                stucco=grain(28,round(28/aspect))+.39*grain(87,round(87/aspect))
                pocks=grain(199,round(199/aspect))+.26*grit
                trowel=np.exp(-((stucco-.09)*13)**2)
                chip=np.clip((stucco+.18*pocks-.88)*6,0,1)
                tone=17*stucco+8*pocks+6*grit-40*chip+10*trowel
                height=.087*pocks+.095*trowel+.09*stucco-.42*chip
                # Split plaster, with fine branches fading into the limewash.
                for a,b,lean in ((.086,.1,-.07),(.733,.31,.095),(.549,.68,-.042)):
                    d=v0-b
                    line=u0-a-d*lean+.011*stucco+.003*pocks
                    crack=np.minimum(abs(line),abs(line-.26*np.maximum(.13-d,0)))
                    split=np.exp(-(crack*564)**2-((d-.11)*6)**2)
                    tone-=94*split
                    height-=.22*split
                if name=="lime":
                    # Dust rings under the dome drums and a darker parapet return.
                    radius=np.hypot((u0-.5)*10.32,(v0-.5)*8.08)
                    tone-=36*np.exp(-abs(radius-2.85)*4)+27*np.exp(-abs(edge-.021)*61)
                else:
                    runoff=np.maximum(grain(133,5)+.22*stucco,0)
                    damp=np.clip((v0-.79)*6+.35*stucco+.14*pocks,0,1)
                    mortar=(v0*33%1<.14)|((u0*38+.5*np.floor(v0*33))%1<.08)
                    worn=np.clip((.65*stucco+.2*pocks+.85*damp-.79)*7,0,1)
                    brick=rgb("996c53")+mortar[:,:,None]*46
                    base=base+(brick-base)*worn[:,:,None]
                    height-=worn*(.33+.18*mortar)
                    splash=(pocks+.64*grit>1.16)*np.clip((v0-.57)*3,0,1)
                    tone-=21*damp+37*splash+(24+48*runoff)*np.exp(-7*v0)
                    tone+=16*np.exp(-((v0-.81-.04*stucco)*28)**2)
            if name=="mosaic":
                # Yazd's diagonal lattice is continuous around the drum.
                # The smaller linked ivory lozenges sit above the foot course.
                u,v=u0*144+.04*cloud,v0*38+.037*cloud
                col,row=np.floor(u).astype(int),np.floor(v).astype(int)
                glaze=rng.uniform(-1,1,(38,144))[row%38,col%144]
                seam=np.minimum(abs((u+.5)%1-.5),abs((v+.5)%1-.5))
                face=np.clip(10*seam-.36,0,1)
                a,b=u0*24,(v0-.795)*5.45
                lattice=np.minimum(abs((a+b+.5)%1-.5),abs((a-b+.5)%1-.5))
                border=abs((2*a+.5)%1-.5)+abs((v0-.886)*8)
                ivory=((abs(border-.41)<.145)|(abs(v0-.952)<.012)|
                       (abs(v0-.831)<.008)|((lattice>.413)&(v0<.8)))
                base=np.where(((lattice<.081)|(v0>.81))[:,:,None],rgb("293f42"),base)
                base=np.where(ivory[:,:,None],rgb("d1c5a5"),base)
                lost=np.clip((glaze+.38*cloud-1.11)*17,0,1)
                repair=(glaze<-.81)&(cloud>.46)
                base=np.where(repair[:,:,None],rgb("768986"),base)
                base+=(rgb("906f56")-base)*lost[:,:,None]
                tone=9*glaze+9*cloud+3*grit-11*(1-face)-15*v0**4
                height+=(.21+.047*glaze-.32*lost)*face
                rough=.79-.39*face*(1-lost)
            if name in ("red","fabric","rug","straw"):
                # The cloth UVs run from the high rail to the trailing hem.
                weave=np.sin(x*2*pi*213)*np.sin(y*2*pi*197)
                hem=np.exp(-((edge-.029)*148)**2)
                sun=np.clip(1.34-3.1*abs(v0-.42)+.47*cloud,0,1)
                fade=.34 if name=="rug" else .23
                base=base+(rgb("caba99")-base)*(fade*sun)[:,:,None]
                speck=grain(29)
                dirt=np.clip(cloud+.3*speck+.32*grit+.78*v0**4-.47,0,1)
                tone=11*cloud+8*weave+4*grit-23*dirt-17*hem
                height=.047*weave+.12*hem+.023*cloud
                rough=.89
                if name=="rug":
                    motif=abs(u0*7%1-.5)+abs(v0*9%1-.5)
                    tone+=44*(abs(motif-.32)<.06)-23*(motif<.21)
                else:
                    # Hand-lapped widths, with a different offcut sewn over each tear.
                    join,a,b,w,h,tilt,dye={
                        "red":   (.41,.25,.69,.077,.055, .18, 30),
                        "straw": (.62,.83,.33,.059,.093,-.12,-29),
                        "fabric":(.53,.19,.23,.095,.037, .08, 23),
                    }[name]
                    lap=u0-join+.006*cloud+.002*speck
                    patch=np.maximum(abs(u0-a+tilt*(v0-b))-w,abs(v0-b-tilt*(u0-a))-h)+.003*speck
                    seam=np.minimum.reduce([edge-.029,abs(lap)-.011,patch])
                    stitch=(abs(seam+.007)<.0025)&(np.sin(531*(u0+v0))>0)
                    tone+=dye*(patch<0)+8*(lap<0)-29*(abs(seam)<.003)+39*stitch
                    height+=.14*(seam<0)+.084*stitch
                    # Dust collects at the bindings and in the wet edge below the rail.
                    stain=np.clip(1.02-10*edge+.8*cloud+.45*speck+.4*v0**6,0,1)
                    tone-=29*stain
                    rough-=.08*stain
        masks.paste(image(finish(name,height,cloud,rough,metal)),offset)
        if name=="footing":
            # A spare swatch on the last row. V runs down the lowest metre,
            # with ground level halfway down. The buried half also paints drifts.
            sand=rgb("b49773")
            gritline=grain(11,2)+.42*grain(53,6)+.21*grain(163,24)
            height_at=.5-v0
            tide=.21+.064*gritline+.037*cloud+.016*grit
            damp=np.clip(.61+12*(tide-height_at),0,1)
            splash=(grit+cloud>.83)*np.clip(.64+6*(tide-height_at),0,1)
            base=rgb("ae9980")
            base=base+(sand-base)*np.maximum(damp,splash)[:,:,None]
            tone=13*cloud+8*grit+8*gritline-38*np.exp(-((height_at-.012-.024*cloud)*8)**2)
            height=.052*grit+.11*cloud+.13*splash
        sheet.paste(image(base+tone[:,:,None]),offset)
        gy,gx = np.gradient(height)
        normal = np.stack([-1.54*gx,1.54*gy,np.ones_like(gx)],axis=2)
        normal /= np.linalg.norm(normal,axis=2,keepdims=True)
        normals.paste(image(127.5+127.5*normal),offset)
    if atlas is VILLAGE:
        # Keep moss off the limewash used on the gables. Leave ten texels
        # of padding against each neighbour, even with the two bleed rows.
        i,j=atlas.tiles["fabric"]
        height_at=(11.5-np.arange(24))[:,None]/(n*UV_SPAN/16)
        cloud=noise(weather,n,24,13,3)+.49*noise(weather,n,24,51,9)
        grit=weather.normal(0,1,cloud.shape)
        splash=np.clip((.19-height_at)*8+.71*cloud+.28*grit,0,1)
        moss=np.clip(.46+.7*cloud+.21*grit,0,1)
        earth=rgb("695544")+(rgb("50552f")-rgb("695544"))*moss[:,:,None]
        stone=rgb("928b7c")+(9*cloud+6*grit)[:,:,None]
        sheet.paste(image(stone+(earth-stone)*splash[:,:,None]),(i*n,j*n-12))
        rime.snow_strip(sheet,atlas)
    sheet.save(MODELS/f"{atlas.name}.png")
    normals.save(MODELS/f"{atlas.name}_Normal.png")
    masks.save(MODELS/f"{atlas.name}_Mask.png")


DORMERS = mesh.ROOT/"Art"/"Dormers.blend"


def dormer_piece(part, *names):
    part.dormer_digest = sha256(DORMERS.read_bytes()).digest()
    return mesh.authored(DORMERS.stem, *names)


def farm_fingerprint(parts, target):
    """Include the entire house so a change outside the dormers also forces a bake."""
    digest = sha256(DORMERS.read_bytes())
    revision = digest.digest()
    for part in parts:
        if getattr(part, "dormer_digest", revision) != revision:
            raise ValueError(f"{DORMERS} changed while loading {part.name}. Restart the bake.")
        data = (part.name, part.atlas.name, part.pivot, part.verts, part.faces, part.uvs, part.smooth)
        digest.update(json.dumps(data, default=list, allow_nan=False).encode())
    if not target.is_file():
        return None
    digest.update(target.read_bytes())
    return digest.hexdigest()


class BuildingMesh(Model):
    def export(self, material):
        # Reuse the reviewed triangles without skipping the Village sheet or masonry survey.
        target = MODELS / f"{self.name}.fbx"
        reviewed = "2b32f8878da1735bedc39a512f132155d9cdd738e74521a267314804ec90f993"
        if self.name != "Farm" or farm_fingerprint(self.parts, target) != reviewed:
            return super().export(material)
        group = bpy.data.collections.new(self.name)
        bpy.context.scene.collection.children.link(group)
        for part in self.parts:
            part.object(material, group)
        bpy.context.view_layer.update()
        return group


class Building(BuildingMesh):
    def __init__(self,name,atlas=VILLAGE):
        super().__init__(name,atlas)

    def export(self,material):
        for atlas in {part.atlas for part in self.parts}:
            village_sheet(atlas)
        group = super().export(material)
        if hasattr(self, "shell"):
            write_survey([{"name":self.name, **self.masonry(), "stands":self.stands}])
        return group

    def masonry(self):
        """A regional finish must match the original shell and room survey."""
        rooms = [box for part in self.parts if part.name.endswith(("_Floor", "_Rooms0"))
                 for box in getattr(part, "partitions", ())]
        model = {}
        for key, boxes in {**self.shell, "rooms": rooms}.items():
            # Opposite corners in model metres, ordered so Unity can clip directly.
            model[key] = [round(end(axis), 5) for box in boxes for end in (min,max) for axis in zip(*box)]
        return {**model, **getattr(self, "finishes", {})}

    def sharing_plan(self, original):
        """Check the export against the playable house, then keep only its survey."""
        # The same walls and cover can surround different tall furnishings on each map.
        for key in ("screen0","screen1"):
            if key in self.shell:
                original.shell["desertScreen"+key[-1]] = self.shell[key]
                self.shell["desertScreen"+key[-1]] = self.shell[key]
                self.shell[key] = original.shell[key]
        if self.masonry()!=original.masonry() or self.stands!=original.stands:
            raise ValueError(f"{self.name} changed the {original.name} masonry survey")
        parts={part.name:part for part in self.parts}
        if parts.keys()!={"Salt"+part.name for part in original.parts}:
            raise ValueError(f"{self.name} needs the same stages as {original.name}")
        for part in original.parts:
            if part.name.endswith("_Roof") and original.name!="Barn":
                roof=parts["Salt"+part.name]
                if abs(max(v[1] for v in roof.verts)-max(v[1] for v in part.verts))>=.04:
                    raise ValueError(f"{roof.name} changed roof height")
        del self.shell
        return original,self


def write_survey(changes):
    path = RESOURCES/"Masonry.json"
    previous = path.read_text() if path.exists() else None
    models = {p["name"]: p for p in json.loads(previous)["models"]} if previous is not None else {}
    models.update((p["name"],p) for p in changes)
    rows = [json.dumps(models[k], separators=(",",":")) for k in sorted(models)]
    well = json.dumps(STAIRWELL, separators=(",",":"))
    data = f'{{"stairwell":{well},"steps":{STEPS},"models":[\n'+',\n'.join(rows)+'\n]}\n'
    if data != previous:
        with output(path) as ready:
            ready.write_text(data)


def fallen_cover(part):
    """Pack the uneven log and sandbag surfaces into the same boxes as a fallen house."""
    from mathutils.bvhtree import BVHTree
    from scipy.ndimage import binary_fill_holes
    # A cell touching the mesh is at most one diagonal (13.9 cm) from it.
    step = .08
    reach = 3**.5*step/2
    tree = BVHTree.FromPolygons(part.verts,part.faces)
    lo = np.min(part.verts,axis=0)
    hi = np.max(part.verts,axis=0)
    lo[1] = 0
    shape = np.ceil((hi-lo)/step).astype(int)
    cells = np.zeros(shape,dtype=bool)
    for index in np.ndindex(*shape):
        center = lo+step*np.array(index)+step/2
        cells[index] = tree.find_nearest(center,reach)[0] is not None
    cells = binary_fill_holes(cells)
    boxes = []
    for x,y,z in zip(*np.nonzero(cells)):
        if not cells[x,y,z]:
            continue
        end,top,back = x+1,y+1,z+1
        while end<shape[0] and cells[end,y,z]:
            end+=1
        while back<shape[2] and cells[x:end,y,back].all():
            back+=1
        while top<shape[1] and cells[x:end,top,z:back].all():
            top+=1
        cells[x:end,y:top,z:back] = False
        for corner in ((x,y,z),(end,top,back)):
            boxes.extend(np.minimum(hi,lo+step*np.array(corner)).round(5).tolist())
    return boxes


def scenery_survey(model):
    """Keep the solid faces of the near mesh, in model millimetres. No rig or LOD in the simulation."""
    for part in model.parts:
        if part.name.endswith("_Fallen") and hasattr(model,"footprint"):
            extent = np.abs(part.verts).max(axis=0)[[0,2]]
            if np.any(extent>np.array(model.footprint)+1e-5):
                raise ValueError(f"{part.name} extends beyond the site: {extent}")
    if model.name in ("Bunker","MGNest"):
        part = next(p for p in model.parts if p.name.endswith("_Fallen"))
        write_survey([dict(name=model.name,fallen=fallen_cover(part))])
        return
    if model.name=="SaltStores":
        from mathutils.bvhtree import BVHTree
        rows=json.loads((RESOURCES/"Masonry.json").read_text())["models"]
        row=next(r for r in rows if r["name"]=="Stores")
        cover=BVHTree.FromPolygons(np.reshape(row["vertices"],(-1,3))*.001,
                                   np.reshape(row["faces"],(-1,3)),all_triangles=True)
        for part in model.parts:
            if any(cover.find_nearest(v,.05)[0] is None for v in part.verts):
                raise ValueError(f"{part.name} is over 5 cm from the Stores survey")
        return
    service = model.name.removeprefix("Free") in ("Command","Clinic","Bunkhouse","Depot","Relay","HelipadBay")
    tree = model.name.startswith(tuple(TREES))
    if not service and not tree and model.name not in ("Tuft","Landmark","Stone","Stores","Cistern","WorksKit"):
        return
    changes = []
    for part in model.parts:
        name = part.name.removeprefix(model.name+"_")
        if service:
            # Construction stages, signs and detail meshes are not permanent cover.
            if part.name.endswith("_Fallen"):
                name=part.name.removesuffix("_Fallen")+"Fallen"
            elif part is not model:
                continue
        elif tree:
            # The near tree and its colour variants mark the last solid face.
            if not hasattr(part,"trunk_end"):
                continue
        elif model.name=="WorksKit":
            if name!="Hedgehog":
                continue
            name="TankTraps"
        elif not hasattr(part,"impact") and name not in ("Stone","Scree","Ledge","Cistern","Stores","ClockHall","Granary",
                        "RugStall","SpiceStall","ProduceStall","ClothStall","Handcart","FruitUmbrella",
                        "SaltBench","CourtWall","YardWall","KilnStack",
                        "StreetLamp","BusShelter","Saloon","PanelVan",
                        "PowerPole","PowerPoleTransformer","Generator","RoadBlock","RoadBlockTall","Rubble0","Rubble1"):
            continue
        points, faces, impact = {}, [], []
        for i,face in enumerate(part.faces[:getattr(part,"trunk_end",None)]):
            if i in getattr(part,"canopy",()) or i in getattr(part,"backfaces",()):
                continue
            ids = []
            for v in face:
                point = tuple(round(1000*t) for t in part.verts[v])
                ids.append(points.setdefault(point,len(points)))
            for b,c in zip(ids[1:],ids[2:]):
                if len({ids[0],b,c})==3:
                    faces.append((ids[0],b,c))
                    if hasattr(part,"impact"):
                        impact.append(part.impact[i])
        vertices = np.array(list(points))
        if tree:
            # Millimetre rounding can flatten a triangle on a sapling's tip.
            a,b,c = vertices[faces].transpose(1,0,2)
            faces = np.array(faces)[np.cross(b-a,c-a).any(axis=1)]
        centers = vertices[faces].sum(axis=1)

        # Neighbours in the tree share a bounds test. Split at the median
        # on the widest axis here, once, independent of machine and faction.
        def split(order):
            if len(order)==1:
                return [order[0]]
            c=centers[order]
            axis=np.ptp(c,axis=0).argmax()
            order=order[np.argsort(c[:,axis],kind="stable")]
            half=len(order)//2
            return split(order[:half])+split(order[half:])

        order=split(np.arange(len(faces)))
        row=dict(name=name,vertices=vertices.ravel().tolist(),faces=np.array(faces)[order].ravel().tolist())
        if impact:
            row["impact"]=[impact[i] for i in order]
        if hasattr(part,"wall_path"):
            row["wallPath"]=[dict(x=x,y=z) for x,z in part.wall_path]
        changes.append(row)
    write_survey(changes)


ORIGIN = (0, 0, 0)
FRAME, PROUD = .065, .03  # window frame bar width; how far frames stand out of the wall face
# Wreckage of an enterable building: blast holes (wall, s, y, width, height), lowered wall tops
# {wall: [(s0, s1, height)]}, windows blown out with their frames {(wall, s)}, and debris paints.
Damage = namedtuple("Damage", "blasts broken blown debris")
INTACT = Damage((), {}, frozenset(), ())


def spread(p, axis, side, lo, hi, band):
    """Tile coordinates of a box corner, oriented like the faces of an unsplit block. Tops of
    split walls take one thin band of the tile running along their length (axis `band`)."""
    t = [min(1, max(0, (p[i]-lo[i])/(hi[i]-lo[i]))) for i in range(3)]
    if axis == 1:
        return (t[0], t[2]) if band is None else (t[band], .47+.06*t[2-band])
    u = t[2-axis]
    return (1-u if (axis == 0) == bool(side) else u), 1-t[1]


def box(m, lo, hi, tile, paint=None, *, open_top=False):
    """Axis-aligned box between two corners. `paint` stretches one tile over a larger box, so a
    wall split around its openings keeps the paint of the solid block it replaces."""
    lo, hi = Vector(tuple(map(min, lo, hi))), Vector(tuple(map(max, lo, hi)))
    if min(hi-lo) < 1e-4:
        return
    band = None if paint is None else 0 if hi.x-lo.x >= hi.z-lo.z else 2
    plo, phi = paint or (lo, hi)
    k = len(m.verts)
    m.verts.extend(Vector((x, y, z)) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z))
    for axis in range(3):
        a, b = (i for i in range(3) if i != axis)
        for side in (0, 1):
            if open_top and axis==1 and side:
                continue
            ids = []
            for i, j in ((0, 0), (0, 1), (1, 1), (1, 0)):
                bit = [0, 0, 0]
                bit[axis], bit[a], bit[b] = side, i, j
                ids.append(k + 4*bit[0] + 2*bit[1] + bit[2])
            p = [m.verts[i] for i in ids]
            if ((p[1]-p[0]).cross(p[2]-p[1])[axis] > 0) != bool(side):
                ids.reverse()
            uv = None if paint is None and tile in getattr(m.atlas,"sizes",()) else [
                spread(m.verts[i], axis, side, plo, phi, band) for i in ids]
            if paint and m.atlas is BAZAAR and tile in ("plaster","cream") and plo[1]>1:
                uv=[(1-u,.76*v) for u,v in uv]
            if tile=="footing":
                if axis==1:
                    uv=[(u,.75+.18*v) for u,v in uv]
                else:
                    uv=[(u,.5-m.verts[i][1]) for i,(u,v) in zip(ids,uv)]
            m.face(tuple(ids), tile, uv)


def ragged(s, y, width, height):
    """A blast hole as overlapping rectangles, so its outline steps like broken masonry."""
    return [(s+a*width, s+b*width, y+c*height, y+d*height) for a, b, c, d in
            ((-.42, .4, -.38, .36), (-.5, -.12, -.12, .26), (.12, .5, -.3, .12),
             (-.2, .26, .3, .5), (-.32, .06, -.5, -.3))]


def bag(m, p, length, height, depth, tile, turn):
    """One sandbag: a soft hexagonal pillow, left open underneath where it rests."""
    rot, k = rotation(0, turn), len(m.verts)
    for y, r in ((-.5, .55), (0, 1), (.5, .55)):
        m.verts.extend(Vector(p) + rot @ Vector((length/2*r*cos(i*pi/3), height*y, depth/2*r*sin(i*pi/3)))
                       for i in range(6))
    for ring in (k, k+6):
        for i in range(6):
            a, b = ring+i, ring+(i+1) % 6
            m.smooth.append(len(m.faces))
            m.face((a, a+6, b+6, b), tile)
    m.face(tuple(range(k+17, k+11, -1)), tile)


def sandbags(m, start, end, base, courses, rng):
    """Staggered courses of sandbags laid from start to end (model points; y is ignored)."""
    run = Vector((end[0]-start[0], end[2]-start[2]))
    count = max(1, round(run.length/.55))
    turn = degrees(atan2(-run.y, run.x))
    for row in range(courses):
        for i in range(count - row % 2 if count > 1 else 1):
            k = (i+.5+.5*(row % 2 if count > 1 else 0))/count
            bag(m, (start[0]+run.x*k, base+.11+.19*row, start[2]+run.y*k), run.length/count*rng.uniform(1.06, 1.2),
                .22, rng.uniform(.32, .36), "canvas" if rng.random() < .3 else "bag", turn+rng.uniform(-7, 7))


class Wall:
    """A straight wall: s runs along it in model x or z, n points out of the building."""

    def __init__(self, along, plane, out, span, thickness):
        self.along, self.plane, self.out, self.span, self.t = along, plane, out, span, thickness
        self.repeat=False
        self.finish=None

    def at(self, s, y, n=0):
        p = [s, y, s]
        p[2-self.along] = self.plane + self.out*n
        return Vector(p)

    def size(self, ds, dy, dn):
        return (ds, dy, dn) if self.along == 0 else (dn, dy, ds)

    def turn(self, angle):
        """A rotation within the wall's own plane."""
        return rotation(z=angle) if self.along == 0 else rotation(x=angle)

    def slab(self, m, s0, s1, y0, y1, n0, n1, tile, paint=None, survey=None):
        a, b = self.at(s0, y0, n0), self.at(s1, y1, n1)
        if survey is not None:
            survey.append((a,b))
        if paint and self.repeat:
            # Repeat the bond at its authored scale. Keep the survey rectangle whole
            # and register the courses to one height across every sill and lintel.
            w,h=m.atlas.sizes[tile]
            top=paint[1][1]
            left=((s0+w/2)//w)*w-w/2
            while left<s1:
                lo=self.at(left,top-h,-self.t/2*self.out)
                hi=self.at(left+w,top,self.t/2*self.out)
                box(m,self.at(max(s0,left),y0,n0),self.at(min(s1,left+w),y1,n1),tile,(lo,hi))
                left+=w
            return
        box(m, a, b, tile, paint)

    def stain(self, m, s, y, reach, tile="lime"):
        # A tapered mineral streak directly below a sill or pipe bracket.
        n=self.t/2+.003
        start=len(m.verts)
        for i,k in enumerate((0,.17,.53,1)):
            u=s+.012*sin(i*7+s)
            w=reach*(.073-.067*k)
            m.verts.extend(self.at(u+edge*w,y-k*reach,n) for edge in (-1,1))
            if i:
                a=start+2*i
                m.face((a-2,a,a+1,a-1)[::self.out*(1-self.along)],tile,
                       [(.4,.1),(.4,.2),(.42,.2),(.42,.1)])

    def patch(self,m,s,y,w,h,finish="brick"):
        """Irregular edge of a render repair, with exposed undercoat around the infill."""
        rng=Random(round(1000*s+y*100))
        ring=[(w*cos(i*pi/11)*rng.uniform(.29,.5),h*sin(i*pi/11)*rng.uniform(.31,.5)) for i in range(22)]
        layers=((1,"lime",.004),(.84,finish,.007)) if m.atlas is BAZAAR else ((1,finish,.004),)
        v0=.48 if m.atlas is BAZAAR else .71
        for r,tile,offset in layers:
            center=len(m.verts)
            m.verts.append(self.at(s,y,self.t/2+offset))
            m.verts.extend(self.at(s+u*r,y+v*r,self.t/2+offset) for u,v in ring)
            for i in range(len(ring)):
                j=(i+1)%len(ring)
                m.face((center,center+1+i,center+1+j)[::self.out*(1-self.along)],tile,
                       [(.48+u/6.4,v0-v/3.25) for u,v in ((0,0),ring[i],ring[j])[::self.out*(1-self.along)]])

    def fracture(self, m, start, a, b, low, h, end, rng, tile):
        """Tear the plaster and the core on different lines inside the survey tolerance."""
        slope = end*(.111+.043*sin(a*13+b*7))
        if m.atlas is BAZAAR:
            slope *= .62
        for p in m.verts[start:]:
            if p.y>h-.001:
                # Recess the chipped face so it cannot coincide with a sill or exposed floor end.
                axis = 2-self.along
                p[axis] += (self.plane-p[axis])*.06
                along = (p[self.along]-a)/(b-a)
                lip = slope*(along-.5)-rng.uniform(0,.057)
                p.y = h+max(low-h+.002,-.077,min(.067,lip))
        if b-a<.11 or h-low<.11:
            return
        # Break the core short of the face, with a few teeth above the last course.
        rings = []
        count = max(1,round((b-a)/.14))
        for i in range(count+1):
            k = i/count
            s = a+.035+k*(b-a-.07)
            y = h+.75*slope*(k-.5)-(.04 if i in (0,count) else 0)
            rings.append([self.at(s,h-.16,-.098),self.at(s,h-.16,.098),
                          self.at(s,y+rng.uniform(-.05,.06),rng.uniform(.05,.115)),
                          self.at(s,y+rng.uniform(-.05,.06),-rng.uniform(.05,.115))][::self.out*(1-self.along)])
        core = "earth" if m.atlas is BAZAAR else tile if tile in ("brick","cargo","timber","log") else "crete"
        m.sweep(rings,core)

    def solids(self, holes, bottom, top):
        """Continuous rectangles of wall left after cutting openings and broken edges."""
        lo, hi = self.span
        cuts = sorted({lo, hi, *(c for h in holes for c in h[:2] if lo < c < hi)})
        laid = {}
        for a, b in zip(cuts, cuts[1:]):
            mid = (a+b)/2
            solid = [(bottom, top)]
            for s0, s1, h0, h1 in holes:
                if s0 < mid < s1:
                    solid = [piece for y0, y1 in solid
                             for piece in ((y0, min(y1, h0)), (max(y0, h1), y1)) if piece[1]-piece[0] > 1e-3]
            for span in [k for k in laid if k not in solid]:
                yield laid.pop(span), a, *span
            for span in solid:
                laid.setdefault(span, a)
        for span, a in laid.items():
            yield a, hi, *span

    def standing(self, holes, floor, top, posts):
        """Follow bearing faces from the footing, including sideways into broken lintels."""
        pieces = [(a,b,y,h) for a,b,y,h in self.solids(holes,floor,top)
                  if b-a>=.0001 and (not posts or y==floor)]
        stack = [piece for piece in pieces if piece[2]<=floor+.03]
        carried = set(stack)
        while stack:
            a,b,y,h = stack.pop()
            for piece in pieces:
                if piece in carried:
                    continue
                l,r,low,high = piece
                along = min(b,r)-max(a,l)
                rise = min(h,high)-max(y,low)
                if min(along,rise)>=-.03 and max(along,rise)*self.t>=.02:
                    carried.add(piece)
                    stack.append(piece)
        for piece in pieces:
            yield piece, piece in carried


def spall(m, p, normal, width, depth, height, ceiling, tile, rng):
    """A loose brick on a broken edge, a bonded panel, or an angular clod of fill."""
    # Four draws, also used by the breach fans before the final collapse.
    turn = mesh.align(ORIGIN,normal) @ rotation(y=rng.uniform(0,360))
    cut,u,v = rng.uniform(.16,.42),rng.uniform(.21,.79),rng.uniform(.29,.71)
    brick = tile=="brick" and m.atlas is VILLAGE
    if brick and width<.33:
        # One stretcher or a snapped half. Sample inside a single brick on the atlas.
        width,depth,height = (.235 if width>.19 else .115),.11,.083
        row = int(v*36)
        u,v = (int(u*26)+.5-.5*(row%2))/26,(row+.5)/36
    k = len(m.verts)
    def point(x,y,z):
        q = p+turn@Vector((x*width,y*height,z*depth))
        q.y = min(q.y,ceiling)
        m.verts.append(q)

    if width<.33 and not brick:
        for a in ((-.58,-.42,-.39),(-.31,-.55,.63),(.64,-.3,.14),(cut,.79,-.22)):
            point(*a)
        for i in range(3):
            m.face((k+i,k+(i+1)%3,k+3),tile)
        return
    if width<.33:
        for x,y,z in ((-.5,-.25,-.5),(.5,-.17,-.5),(.5,1,.5),(-.5,.77,.5),
                      (.5,-.4,.47),(-.5,-.4,.48)):
            point(x,y,z)
        uv = [(u+x/26,v+y/36) for x,y in ((-.39,-.33),(.39,-.33),(.39,.33),(-.39,.33))]
        for face in ((3,2,1,0),(5,4,2,3),(0,5,3),(1,2,4)):
            m.face(tuple(k+i for i in face),tile,uv[:len(face)])
        return
    # A chipped arris and a missing corner. Leave the broken bond in relief on larger panels.
    edge = [(-.5,-.5+cut),(-.5+cut,-.5),(.5,-.44),(.49,.5),(-.42,.41)]
    if brick and width>.72:
        edge[2:4] = [(.5,-.47),(.5,-.13),(.36,-.13),(.36,.14),(.46,.14),(.46,.35),
                     (.19,.35),(.19,.5),(-.17,.5),(-.17,.38)]
    n = len(edge)
    for x,z in edge:
        point(x,-.65,z)
    for x,z in edge:
        point(x,.38+z*.48+x*(u-.46),z)
    for i in range(n):
        j = (i+1)%n
        m.face((k+i,k+n+i,k+n+j,k+j),tile)
    w,d = m.atlas.sizes.get(tile,(3,3))
    du,dv = min(width/w,1),min(depth/d,1)
    u,v = .5+(u-.5)*(1-du),.5+(v-.5)*(1-dv)
    m.face(tuple(reversed(range(k+n,k+2*n))),tile,[(u+x*du,v+z*dv) for x,z in edge[::-1]])


def chimney_soot(m, x, z, width, depth, cap):
    # Rain carries carbon down from the overhanging cap, mainly at the corners.
    for side in (-1,1):
        for axis,center,span,plane in ((0,x,width,z+side*depth/2),(2,z,depth,x+side*width/2)):
            wall=Wall(axis,plane,side,(-span/2,span/2),0)
            for i,u in enumerate((-.39,-.31,-.13,.14,.34,.4)):
                wall.stain(m,center+u*span,cap,.34+.19*cos(i*2+axis+side),"alloy" if i%2 else "trim")


# Laws.RubbleSpill and RubbleHeight in the rules, which also check every survey against theirs.
RUBBLE_SHARE,RUBBLE_SLOPE = .33,.8391


class Shell:
    """A hollow building on a slab that soldiers can enter: walls laid around real openings, plus
    the parts the game toggles as it is fortified or wrecked. Model space; the door side is -Z."""

    def __init__(self, width, depth, floor, top, tile, solid, base=-.16, plinth=.08, clear=.16,
                 construction="masonry", height=0):
        """tile paints the walls as if they were still the solid block `solid` (lo, hi corners);
        base is the footing's underside, plinth how far it stands out, clear how far corner
        sandbags keep off the walls."""
        t = .22
        x, z = width/2, depth/2
        self.width, self.depth, self.floor, self.top, self.t = width, depth, floor, top, t
        self.tile, self.solid, self.base, self.plinth, self.clear = tile, solid, base, plinth, clear
        self.construction = construction
        self.limit = 8.2 if construction=="tower" else .4*height if height>=9 else 3.4
        # How far a third of the building's volume runs out at the slope of tipped rubble, the same all round.
        wide,deep,self.spill = min(width,depth),max(width,depth),0
        rest = RUBBLE_SHARE*width*depth*height/RUBBLE_SLOPE-wide*wide*(3*deep-wide)/12
        for _ in range(8):
            e = self.spill
            self.spill -= (((pi/3*e+wide+deep)*e+wide*deep)*e-rest)/((pi*e+2*(wide+deep))*e+wide*deep)
        self.spill = max(0,self.spill)
        self.walls = {"front": Wall(0, -z+t/2, -1, (-x, x), t), "back": Wall(0, z-t/2, 1, (-x, x), t),
                      "left": Wall(2, -x+t/2, -1, (-z+t, z-t), t), "right": Wall(2, x-t/2, 1, (-z+t, z-t), t)}
        self.holes = {name: [] for name in self.walls}
        self.windows, self.doorway, self.standoff = [], None, {}
        self.eaves, self.shutters, self.open_sashes = [], False, False
        self.runoff=False
        self.beam="timber"
        # A second storey: (underside of its floor, top of its floor, eaves), and what it adds
        # outside (eave beams, downpipes) as upper_trim(part, damage).
        self.storey, self.upper_trim = None, None

    def level(self, low):
        """0 for a ground-floor opening, 1 for one in the upper storey."""
        return int(self.storey is not None and low > self.storey[0])

    def window(self, wall, s, width, low, high, frame, bars):
        """An opening from low to high; bars are (axis "v"/"h", fraction across, paint)."""
        self.holes[wall].append((s-width/2, s+width/2, low, high))
        self.windows.append((wall, s, width, low, high, frame, bars))

    def door(self, wall, s, width, height):
        head = self.floor+height
        opening = (s-width/2, s+width/2, self.floor, head)
        self.holes[wall].append(opening)
        self.doorway = self.walls[wall], opening
        return head

    def door_frame(self, m, jamb=0):
        """Fit the head between existing posts, or give it its own pair of jambs."""
        wall, (a, b, base, head) = self.doorway
        out = self.t/2
        if jamb:
            for edge, side in ((a, -1), (b, 1)):
                wall.slab(m, edge, edge+side*jamb, base, head, out, out+.06, "timber")
        wall.slab(m, a-jamb, b+jamb, head, head+.075, out, out+.08, "timber")

    def height(self, wall, s, damage, width=0):
        """Lowest surviving wall top across a fitting, or at a single point."""
        top = self.storey[2] if self.storey else self.top
        return min((h for a, b, h in damage.broken.get(wall, ())
                    if a < s+width/2 and b > s-width/2), default=top)

    def assemble(self, m, trim, roof, ruin, damage, shores, seed):
        """The root shell and the parts the game toggles, all sharing the model origin. A
        second storey stays in the root shell, so from afar the house is one mesh as before;
        `_Ground` and `_Upper` split it for when the game cuts the upper floor away to show
        the one below, and the upper floor has its own detail, sandbags, boards and wreck."""
        m.shell = self.survey = {"intact": [], "damaged": [], "floors": [], "bags": [], "boards": []}
        self.survey["floors"].append(((-self.width/2,self.base,-self.depth/2),
                                      (self.width/2,self.floor,self.depth/2)))
        rng = Random(seed)
        self.lay(m, trim, INTACT, rng, m.joint("Glass", ORIGIN))
        if self.storey:
            self.lay_upper(m, INTACT, m.joint("Upper_Glass", ORIGIN))
        self.fittings(m.detail, 0)
        roof(m.joint("Roof", ORIGIN))
        self.sandbag(m.joint("Sandbags", ORIGIN), rng, 0)
        self.bunker(m.joint("Bunker", ORIGIN), shores, rng, 0)
        self.lay(m.joint("ShellDamaged", ORIGIN), trim, damage, rng)
        broken_roof = m.joint("RoofDamaged", ORIGIN)
        ruin(broken_roof)
        self.drum = getattr(broken_roof,"drum",None)
        self.cover = self.roof_finish(broken_roof)
        self.rubble(m.joint("Rubble", ORIGIN), damage, rng)
        if self.storey:
            scrap = Part("Scrap", atlas=m.atlas)  # panes are already in the glass parts
            self.lay(m.joint("Ground", ORIGIN), trim, INTACT, rng, scrap)
            self.lay_upper(m.joint("Upper", ORIGIN), INTACT, scrap)
            m.upper_detail=m.joint("Upper_Detail", ORIGIN)
            self.fittings(m.upper_detail, 1)
            self.sandbag(m.joint("Upper_Sandbags", ORIGIN), rng, 1)
            self.bunker(m.joint("Upper_Bunker", ORIGIN), (), rng, 1)
            self.lay_upper(m.joint("Upper_ShellDamaged", ORIGIN), damage)
        m.stands = self.fallen(m.joint("Fallen", ORIGIN), damage, seed)
        return m

    def lay(self, m, trim, damage, rng, panes=None):
        """Footing ring, plank floor flush with its top, walls and windows; trim(part, damage) adds
        the building's own fittings."""
        x, z, t, e = self.width/2, self.depth/2, self.t, self.plinth
        ix, iz = x-t, z-t
        paint = ((-x-e, self.base, -z-e), (x+e, self.floor, z+e))
        for s in (-1, 1):
            box(m, (-x-e, self.base, s*(z+e)), (x+e, self.floor, s*iz), "footing", paint)
            box(m, (s*(x+e), self.base, -iz), (s*ix, self.floor, iz), "footing", paint)
        strips = round(2*iz/.9)
        for i in range(strips):
            box(m, (-ix, self.floor-.06, iz*(2*i/strips-1)), (ix, self.floor, iz*(2*(i+1)/strips-1)), "plank")
        self.masonry(m, damage, 0, self.solid, panes)
        trim(m, damage)
        if damage is not INTACT:
            self.strew(m, damage.debris, rng)
            if m.atlas is VILLAGE:
                # Fragments cling to the breached shell and leave with it.
                shards=Random(m.name+" glass")
                for name,s,y,*_ in damage.blasts:
                    if y>self.top: continue
                    wall=self.walls[name]
                    for i in range(7):
                        u=s+shards.uniform(-.63,.63)
                        if name=="front" and abs(u)<1.55: continue
                        at=wall.at(u,.016,self.t/2+shards.uniform(.2,.61))
                        if i<2:
                            m.block(at+Vector((0,.036,0)),(.24,.111,.13),"brick",.019,rot=rotation(12,51*i,4))
                        else:
                            k=len(m.verts)
                            turn=rotation(5,shards.randrange(360),-4)
                            m.verts.extend(at+turn@Vector(v) for v in ((-.085,0,0),(.05,0,.062),(.07,0,-.041)))
                            m.face((k,k+1,k+2),"glass" if i%2 else "zinc")

    def lay_upper(self, m, damage, panes=None):
        """The upper storey: its floor over the ground-floor rooms with the stairwell left open,
        a beam round the house at floor level, and walls up to the eaves. Over a stretch of
        ground-floor wall that damage broke, the wall above is gone."""
        under, floor, top = self.storey
        x, z, t = self.width/2, self.depth/2, self.t
        ix, iz = x-t, z-t
        sx0, sx1, sz0, sz1 = STAIRS
        for lo, hi in (((-ix, -iz), (sx0, iz)), ((sx1, -iz), (ix, iz)), ((sx0, -iz), (sx1, sz0)), ((sx0, sz1), (sx1, iz))):
            box(m, (lo[0], under, lo[1]), (hi[0], floor, hi[1]), "plank")
            if damage is INTACT and not m.name.endswith("_Upper"):
                self.survey["floors"].append(((lo[0], under, lo[1]), (hi[0], floor, hi[1])))
        self.masonry(m, damage, 1, ((-x, under, -z), (x, top, z)), panes)
        if self.upper_trim:
            self.upper_trim(m, damage)

    def breaches(self, name, damage, top):
        blasts = [r for w, s, y, a, b in damage.blasts if w == name for r in ragged(s, y, a, b)]
        lost = [(a, b, h, top) for a, b, h in damage.broken.get(name, ())]
        return self.holes[name]+blasts+lost, lost

    def masonry(self, m, damage, storey, paint, panes):
        """Run the wall and its floor beam only where the wall reaches this storey."""
        bottom, top = (self.storey[0], self.storey[2]) if storey else (self.floor, self.top)
        # Both cutaway meshes duplicate the intact shell.
        survey = None if m.name.endswith(("_Ground","_Upper")) else self.survey["intact" if damage is INTACT else "damaged"]
        for name, wall in self.walls.items():
            holes, lost = self.breaches(name, damage, top)
            for rect in wall.solids(holes, bottom, top):
                wall.slab(m, *rect, -self.t/2, self.t/2, wall.finish or self.tile, paint, survey)
            if not storey and bottom<.3:
                # Sliding doors have a shallow step. Continue up the render,
                # cutting the same holes in the splash as in the wall.
                for a,b,low,high in wall.solids(holes,bottom,.36):
                    k=len(m.verts)
                    span=wall.span[1]
                    strip=[(a,low),(b,low),(b,high),(a,high)][::wall.out*(1-wall.along)]
                    m.verts.extend(wall.at(u,h,self.t/2+.004) for u,h in strip)
                    m.face(tuple(range(k,k+4)),"footing",[(.5+u/(2*span),.5-h) for u,h in strip])
            if storey:
                # Return around intact corners only. Side walls stop inside the end walls.
                lo, hi = wall.span
                e = PROUD+.05
                extra = self.t if wall.along==2 else e
                for a, b, _, _ in wall.solids(lost, bottom, self.storey[1]):
                    wall.slab(m, a-extra if a==lo else a, b+extra if b==hi else b,
                              bottom-.02, bottom+.16, self.t/2, self.t/2+e, self.beam, survey=survey)
        self.glaze(m, damage, storey, panes)

    def fittings(self, m, storey):
        """Window joinery and rainwater fittings on the intact building."""
        out = self.t/2
        top_storey = 1 if self.storey else 0
        for name, s, width, low, high, tile, bars in self.windows:
            if self.level(low) != storey:
                continue
            wall = self.walls[name]
            wall.slab(m, s-width/2-.07, s+width/2+.07, low-.07, low-.005, out, out+.11, "crete")
            wall.slab(m, s-width/2-.05, s+width/2+.05, high+.005, high+.09, out, out+.05, "timber" if tile == "wood" else tile)
            if m.atlas is BAZAAR or self.runoff:
                for side in (-1,1):
                    wall.stain(m,s+side*(width/2+.018),low-.068,.39+.21*sin(s+side+low),
                               "lime" if m.atlas is BAZAAR else "cargo")
                wall.stain(m,s-.24*width,low-.068,.17,"bag")
            if self.shutters:
                for side in (-1, 1):
                    a = s+side*(width/2+.06)
                    # Fold the panels narrower where adjoining windows share a pier.
                    pier = side*((wall.span[1] if side>0 else wall.span[0])-a)
                    span = min([width*.5,pier-.065]+[abs(other-s)/2-width/2-.075
                               for face,other,_,bottom,*_rest in self.windows
                               if face==name and bottom==low and (other-s)*side>0])
                    if span < .09:
                        continue
                    left,right = sorted((a,a+side*span))
                    # Recessed panel between the stiles and two steel pintles.
                    wall.slab(m,left,right,low+.02,high-.02,out+.01,out+.041,"wood")
                    for edge in (left+.024,right-.024):
                        wall.slab(m,edge-.021,edge+.021,low+.02,high-.02,out+.04,out+.055,"timber")
                    for k in (.3, .7):
                        y=low+k*(high-low)
                        wall.slab(m,left+.016,right-.016,y-.028,y+.028,out+.041,out+.064,"trim")
                        wall.slab(m,a-.026,a+.026,y-.064,y+.064,out+.041,out+.085,"steel")
        for name, y0, reach, run in self.eaves:
            wall = self.walls[name]
            at, side = wall.at, wall.along==2
            # Stand the pipes clear of the projecting side cornices.
            gutter = out+reach
            face = out+(.27 if side else .157)
            if storey==top_storey:
                m.pipe(at(-run,y0,gutter), at(run,y0,gutter), .075, "zinc", n=8)
                for i in range(-3,4):
                    s = (run-.34)*i/3
                    m.bar(at(s,y0-.05,gutter), at(s,y0+.074,out), .05, .049, "trim")
            # Keep side pipes in the pier between the corner and the first window.
            end = self.depth/2-.68 if side else run-.286
            for s in (-end, end):
                path = []
                if storey==top_storey:
                    path.extend([at(s,y0,gutter), at(s,y0-.24,face)])
                if self.storey:
                    path.append(at(s,self.top,face))  # both halves meet at the cut
                if not storey:
                    if self.shutters and name=="front" and s<0:
                        path.extend([at(s,1.11,face), (-2.65,.99,-3.38), (-2.65,.88,-3.38)])
                    else:
                        path.extend([at(s,.3,face), at(s,.095,face+.148)])
                        # A shallow, irregular wet patch directly under the outlet.
                        if m.atlas is VILLAGE and (s>0)==(wall.out>0):
                            for r,h,tile in ((1,.009,"bark"),(.89,.013,"steel")):
                                k=len(m.verts)
                                for i,(u,v) in enumerate(mesh.circle(12)):
                                    spread=r*(1+.16*sin(5*i+s)+.12*cos(i*7+y0))
                                    m.verts.append(at(s+u*.49*spread,h,face+.248+v*.31*spread))
                                m.face(tuple(range(k,k+12))[::-wall.out*(1-wall.along)],tile)
                m.tube(path,.045,"zinc",7)
                for y in (self.floor_of(storey)+.83,path[0][1]-.48):
                    wall.slab(m, s-.039, s+.039, y-.03, y+.03, out, face, "steel")
                    m.pipe(at(s,y-.038,face),at(s,y+.038,face),.062,"trim",n=7)

    def glaze(self, m, damage, storey, panes=None):
        """Frames lining each window with a pane near the outer face. In a wrecked building each
        window in turn loses its head and hangs its bars, keeps a shard of glass, or loses a jamb
        that ends up wedged across the opening; blown windows are bare holes. Whole panes go in
        `panes` when given. The pane and its crossbars are one removable sash;
        only the surrounding jambs, sill and lintel belong to the wall."""
        t, f = self.t, FRAME
        for i, (name, s, width, low, high, tile, bars) in enumerate(self.windows):
            if self.level(low) != storey or (name, s) in damage.blown or high > self.height(name, s, damage, width):
                continue
            wall, a, b = self.walls[name], s-width/2, s+width/2
            harm = i % 3 if damage is not INTACT else -1
            frame = [(a, a+f, low, high), (b-f, b, low, high), (a+f, b-f, low, low+f), (a+f, b-f, high-f, high)]
            if harm == 0:
                frame.pop()
            if harm == 2:
                frame.pop(1)
                m.block(wall.at(s, (low+high)/2, t/2-.02), wall.size(f, ((b-a)**2+(high-low)**2)**.5-.2, .07),
                        tile, rot=wall.turn(degrees(atan2(b-a, high-low))))
            for s0, s1, y0, y1 in frame:
                wall.slab(m, s0, s1, y0, y1, -t/2, t/2+PROUD, tile)
            pane = {-1: high-f, 1: low+f+.3*(high-low)}.get(harm)
            ventilated=m.atlas is BAZAAR and harm==-1
            if pane:
                # Put the boards, tape and curtain on the removable sash too.
                if ventilated:
                    rail=low+.66*(high-low)
                    wall.slab(panes, a+f,b-f,rail,pane,-.015,.005,"glass")
                    state=(5*i+int(10*self.width)+storey)%7 if width<1.4 else 0
                    if self.open_sashes:
                        state=(0,3,6)[state%3]  # Keep firing positions clear of boards and curtains.
                    left,right=(a+f,s) if i%2 else (s,b-f)
                    if state in (1,2):
                        left,right=a+f,b-f
                    if state!=3:
                        wall.slab(panes,left,right,low+f,rail,-.015,.005,"glass")
                    if state==2:
                        for k in (-1,1):
                            panes.bar(wall.at(s-k*.39,low+.13,.023),wall.at(s+k*.39,rail-.07,.023),
                                      .034,.008,"cream")
                    if state==4:
                        for j in range(2):
                            panes.block(wall.at(s,low+.24+.31*j,.063),wall.size(width-.082,.118,.035),
                                        "wood",rot=wall.turn(7-13*j))
                    if state==5:
                        canvas(panes,[[wall.at(s+(.41-.09*j)*(k/6.5-1),rail-j*.327+.014*sin(k),
                                                 -.069+.026*sin(1.7*k)) for k in range(14)]
                                      for j in range(3)],"straw")
                    if state==6:
                        # Broken leaf with a few triangular shards caught in the putty.
                        for j in range(5):
                            x=(s if i%2 else a+f)+.087*j
                            for side in (-1,1):
                                start=len(panes.verts)
                                panes.verts.extend(wall.at(u,h,0) for u,h in
                                                   ((x,low+f),(x+.078,low+f),(x+.031,low+.17+.066*sin(4*j))))
                                panes.face(tuple(range(start,start+3))[::side],"glass")
                else:
                    wall.slab(panes or m, a+f, b-f, low+f, pane, t/2-.05, t/2-.03, "glass")
            hang = harm == 0
            depth = -.005 if ventilated else t/2-.035
            for axis, k, paint in bars if harm < 1 else ():
                if axis == "v":
                    centre, size = wall.at(a+k*width, (low+high)/2, depth), (.06, high-low-2*f, .09)
                else:
                    centre, size = wall.at(s, low+k*(high-low), depth), (width-2*f, .07, .09)
                if hang and axis=="h" and len(bars)==1:
                    # A slipped crossbar on its own is still pinned at one jamb.
                    centre = wall.at(a+f+size[0]*.39,low+k*(high-low),depth)
                (panes or m).block(centre-Vector((0, .14*hang, 0)), wall.size(*size), paint, rot=wall.turn(32*hang))

    def strew(self, m, tiles, rng):
        """Broken masonry and loose boards across the floor."""
        ix, iz = self.width/2-self.t-.35, self.depth/2-self.t-.35
        for i in range(min(30, int(ix*iz*2.2))):
            board = i % 6 == 5
            size = (rng.uniform(1, 1.7), .045, .2) if board else \
                (rng.uniform(.16, .5), rng.uniform(.07, .2), rng.uniform(.14, .38))
            m.block((rng.uniform(-ix, ix), self.floor+size[1]*.42, rng.uniform(-iz, iz)), size,
                    "plank" if board else tiles[i % len(tiles)],
                    rot=rotation(rng.uniform(-12, 12), rng.uniform(0, 180), rng.uniform(-12, 12)))

    def floor_of(self, storey):
        return self.storey[1] if storey else self.floor

    def sandbag(self, m, rng, storey):
        """Fortification 1: inside every window a bank of sandbags built up from the floor, its
        top two courses standing in the opening above the sill, so whoever holds the window
        kneels behind them; and an L outside the door."""
        t = self.t
        for name, s, width, low, high, *_ in self.windows:
            if self.level(low) != storey:
                continue
            wall, base = self.walls[name], low-.14
            start = len(m.verts)
            wall.slab(m, s-width/2-.1, s+width/2+.1, self.floor_of(storey), base, -t/2-.35, -t/2-.03, "bag")
            sandbags(m, wall.at(s-width/2-.1, 0, -t/2-.19), wall.at(s+width/2+.1, 0, -t/2-.19), base, 2, rng)
            # One continuous bank up to the crest of the actual upper course.
            self.survey["bags"].append(m.verts[start:])
        if storey:
            return
        wall, (a, b, _, _) = self.doorway
        side, end, near, far = a-.6, b+.2, t/2+.3, t/2+1.6
        sandbags(m, wall.at(side, 0, near), wall.at(side, 0, far-.22), 0, 3, rng)
        sandbags(m, wall.at(side-.2, 0, far), wall.at(end, 0, far), 0, 3, rng)

    def bunker(self, m, shores, rng, storey):
        """Fortification 2: boards over the windows leaving a firing slit just over the sandbags,
        propped from inside by two posts and a head beam; raking shores against the walls
        (at s, standing off any trim), and sandbags built up around the corners."""
        t, out = self.t, self.t/2+PROUD
        for name, s, width, low, high, *_ in self.windows:
            if self.level(low) != storey:
                continue
            wall, slit = self.walls[name], low+.3
            for a,b in ((low-.04,slit), (slit+.16,high+.04)):
                wall.slab(m, s-width/2-.07, s+width/2+.07, a,b, out+.005, out+.045, "plank",
                          survey=self.survey["boards"])
            for k in (.33, .67):
                wall.slab(m, s-width/2-.04, s+width/2+.04, slit+.16+k*(high-slit-.16)-.03,
                          slit+.16+k*(high-slit-.16)+.03, out+.045, out+.07, "timber")
            floor = self.floor_of(storey)
            for side in (-1, 1):
                a = s+side*(width/2+.05)
                wall.slab(m, a-.05, a+.05, floor, high+.12, -t/2-.12, -t/2-.01, "log")
            wall.slab(m, s-width/2-.12, s+width/2+.12, high+.02, high+.12, -t/2-.13, -t/2-.01, "log")
        if storey:
            return
        for name, s in shores:
            wall = self.walls[name]
            face = t/2 + self.standoff.get(name, 0)
            wall.slab(m, s-.09, s+.09, self.floor+.6, self.floor+2.3, face, face+.07, "wood")
            wall.slab(m, s-.14, s+.14, -.03, .1, face+.95, face+1.5, "wood")
            m.bar(wall.at(s, .08, face+1.3), wall.at(s, self.floor+2.05, face+.14), .14, .14, "log")
        x, z, c = self.width/2, self.depth/2, self.clear+.17
        for sx in (-1, 1):
            for sz in (-1, 1):
                sandbags(m, (sx*(x-.7), 0, sz*(z+c)), (sx*(x+c+.2), 0, sz*(z+c)), 0, 3, rng)
                sandbags(m, (sx*(x+c), 0, sz*(z-1.05)), (sx*(x+c), 0, sz*(z+c-.2)), 0, 3, rng)

    def debris(self, m):
        """Fines and fragments. Village plaster takes a facade tint, even on the ground."""
        if m.atlas is BAZAAR:
            return "lime", ("earth","earth","lime","plaster","cream","footing")
        if self.construction=="tower" and self.tile!="brick":
            return "crete", ("crete","crete","plaster","brick","brick","steel")
        if self.tile in ("crete","cargo"):
            return "crete", (self.tile,"crete","crete","steel",self.tile,"roof")
        if self.tile=="brick":
            return "crete", ("brick","brick","brick","crete","brick","brick")
        if self.tile=="timber":
            return "crete", (self.tile,"wood","crete","timber","crete","log")
        if self.construction=="masonry":
            return "crete", ("brick","brick","crete","plaster","crete")
        return "crete", ("crete","brick","crete","steel","crete","brick")

    def pile(self, u, v):
        """The height of the heap, its ridges worn round."""
        a,b = self.width/2-abs(u),self.depth/2-abs(v)
        inset = -hypot(a,b) if a<0 and b<0 else (a+b-hypot(a-b,.3*min(1,max(0,a,b))))/2
        gap = min(self.width,self.depth)/2-inset
        return RUBBLE_SLOPE*max(0,self.spill+inset-.5*max(0,hypot(gap,.6)-gap))

    def lean(self, u, v):
        """Upright on the heap's surface."""
        e = .15
        return Vector((self.pile(u-e,v)-self.pile(u+e,v),2*e,self.pile(u,v-e)-self.pile(u,v+e)))

    def heap(self, m, rng, stands):
        """Fines settle in hollows. Coarse fragments come to rest in fans below the shoulders."""
        from scipy.spatial import Delaunay, cKDTree
        x,z = self.width/2,self.depth/2
        dust,tiles = self.debris(m)
        salt = m.atlas is BAZAAR
        tower = self.construction=="tower"
        brick = not salt and self.tile=="brick"
        r = rng.uniform
        step = min(.72,max(.43,(self.width*self.depth)**.5/14))
        waves = [(r(.6,2.6),r(-2.6,2.6),r(0,2*pi)) for _ in range(4)]
        # A ring around each firing step keeps the full 45 cm radius level between vertices.
        path = []
        pads = []
        for place in stands:
            way = np.reshape(place["way"],(-1,3))
            path.extend(p for a,b in zip(way,way[1:]) for p in np.linspace(a,b,8))
            pads.extend((place["x"]+.48*a,place["foot"],place["z"]+.48*b) for a,b in mesh.circle(12))
        path = np.array(path)
        track = cKDTree(path[:,:2])
        feet = cKDTree([(p["x"],p["z"]) for p in stands])
        foot = stands[0]["foot"]
        def row(half):
            reach = half+self.spill+.22
            n = round(2*reach/step)
            return [reach*(2*i/n-1) for i in range(n+1)]
        xs,zs = row(x),row(z)
        grid = []
        for a in xs:
            for b in zs:
                u,v = a+r(-.32,.32)*step,b+r(-.32,.32)*step
                if abs(a)==xs[-1] or abs(b)==zs[-1]:
                    u,v = a,b
                h = self.pile(u,v)
                if h==0 and hypot(max(0,abs(u)-x),max(0,abs(v)-z))>self.spill+step+.22:
                    continue
                drift = sum(sin(i*u+j*v+k) for i,j,k in waves)*.098+r(-.105,.105)
                grid.append((u,h+max(-.22,min(.21,drift)) if h else -.07,v))
        points = np.array(grid)
        dist,index = track.query(points[:,::2])
        flat = feet.query(points[:,::2])[0]
        points[:,1] += (path[index,2]-points[:,1])*np.clip((.65-dist)/.39,0,1)
        points[:,1] += (foot-points[:,1])*np.clip((.91-flat)/.42,0,1)
        points = np.vstack((points[flat>.51],pads))
        start = len(m.verts)
        m.verts.extend(map(Vector,points))
        self.foot(m,dust)
        end = len(m.verts)
        faces = Delaunay(points[:,::2]).simplices[:,::-1]
        centers = points[faces].mean(axis=1)
        clear = np.minimum(track.query(centers[:,::2])[0]-.34,feet.query(centers[:,::2])[0]-.46)
        chips = Random(m.name+" fines")
        for face,(u,h,v),space in zip(faces,centers,clear):
            ids = tuple(start+int(i) for i in face)
            a,b,c = (m.verts[i] for i in ids)
            if max(a.y,b.y,c.y)<0 and space>0:
                continue
            # The uninterrupted bed of fines is roughest along each shoulder.
            rise = h-self.pile(u,v)
            grit = rise+r(-.12,.12)
            if rise<.06:
                m.smooth.append(len(m.faces))
            ox,oz = r(.25,.75),r(.25,.75)
            uv = [(ox+(q.x-u)*.23,oz+(q.z-v)*.23) for q in (a,b,c)]
            m.face(ids,dust,uv)
            if h<.01 or space<.18:
                continue
            toe = max(0,1-h/(.87+self.spill*.42))
            p = (a+b+c)/3
            # Small fragments weather out of the same pocket, leaving the trough between fans clean.
            if not tower and space>.35 and chips.random()<.10+grit+.10*toe:
                for q in (a,c):
                    t = p.lerp(q,chips.uniform(.24,.62))
                    w = chips.uniform(.075,.18)
                    tile = chips.choice(("footing","earth","cream") if salt else ("crete","bag","rust"))
                    spall(m,t,(0,1,0),w,.76*w,.67*w,t.y+.14,tile,chips)
            if rng.random()>(.46 if tower else .48)+toe*.23+grit*1.25:
                continue
            normal = (b-a).cross(c-a)
            if normal.y<.001:
                continue
            # A few torn wall sections among many smaller, still bonded lumps.
            size = rng.random()
            if size<.011+.041*toe:
                w = r(1.02,1.86)
            elif size<.16+.22*toe:
                w = r(.34,.70)
            else:
                w = r(.11,.30)
            if not brick and not tower:
                w *= 1.18
            w = min(w,space*1.17,1.87)
            tile = rng.choice(tiles)
            if tile=="earth" and w>.33:
                tile = "footing"
            if w>.7:
                if brick or salt or self.construction=="masonry":
                    tile = "brick" if brick else "plaster"
                elif tower:
                    tile = "crete"
            d = w*r(.49,.91)
            spall(m,p,normal,w,d,min(.29,.62*w),p.y+w,tile,rng)
            if size<.18 and space>step+.16:
                # The fragments breaking away at impact share the same patch of slope.
                for q in (a,b,c):
                    if rng.random()<.72:
                        t = p.lerp(q,r(.37,.88))
                        w = r(.09,.265)
                        spall(m,t,normal,w,.71*w,.46*w,t.y+.23,rng.choice(tiles),rng)
        return track,feet,range(start,end)

    def foot(self, m, dust):
        """The slope runs on below the floor, where only falling ground uncovers it. Towns stand on up to 1.7 m of that."""
        r = Random(m.name+" foot").uniform
        x,z = self.width/2,self.depth/2
        n = round((4*(x+z)+2*pi*self.spill)/.9)
        rows = []
        for out in (-.3,.35,1.1,2):
            reach = self.spill+out
            rim = [(sx*x+reach*cos(a),sz*z+reach*sin(a)) for sx,sz,q in ((1,1,0),(-1,1,1),(-1,-1,2),(1,-1,3))
                   for a in (pi/2*(q+i/6) for i in range(7))]
            rim.append(rim[0])
            along = np.concatenate(([0],np.cumsum([hypot(c-a,d-b) for (a,b),(c,d) in zip(rim,rim[1:])])))
            at = np.arange(n)/n*along[-1]
            us,vs = (np.interp(at,along,[p[k] for p in rim]) for k in (0,1))
            rows.append(len(m.verts))
            m.verts.extend(Vector((u,-RUBBLE_SLOPE*out-.1+(r(-.1,.1) if out>0 else 0),v)) for u,v in zip(us,vs))
        for low,high in zip(rows[1:],rows):
            for i in range(n):
                j = (i+1)%n
                ids = high+i,high+j,low+j,low+i
                m.smooth.append(len(m.faces))
                m.face(ids,dust,[(.5+.23*(m.verts[k].x-m.verts[ids[0]].x),.5+.23*(m.verts[k].z-m.verts[ids[0]].z)) for k in ids])

    @staticmethod
    def roof_finish(roof):
        """Choose the covering with the largest plan area, ignoring vertical trim and flues."""
        atlas = roof.atlas
        if atlas is BAZAAR:
            return "earth"
        tiles = ("roof","clay","zinc","crete")
        area = {atlas.tiles[k]:0 for k in tiles}
        start = 0
        for face in roof.faces:
            u,v = roof.uvs[start]
            start += len(face)
            key = int(u*atlas.columns),int((1-v)*atlas.rows)
            if key in area:
                pts = [roof.verts[i] for i in face]
                area[key] += abs(sum(a[0]*b[2]-b[0]*a[2] for a,b in zip(pts,pts[1:]+pts[:1])))
        return max(tiles,key=lambda k:area[atlas.tiles[k]])

    def wreckage(self,m,corner):
        """The torn ends of the boards and the last fitting caught in them."""
        name = m.name.removeprefix("Salt").removesuffix("_Fallen")
        r = Random(m.name+" wreckage").uniform
        sx,sz = corner
        x,z = self.width/2-2.1,self.depth/2-2.1
        # Trusses and the upper floor have already taken the bearing corner.
        for side in ([-1,1] if max(x,z)>3 else [-1]):
            origin = Vector((sx*side*x*r(.5,.96),0,-sz*z*r(.38,.92)))
            origin.y = self.pile(origin.x,origin.z)+.105
            turn = mesh.align(ORIGIN,self.lean(origin.x,origin.z))@rotation(r(-3,3),r(-33,33)+90*(z>x),r(-4,4))
            def at(a,h,b):
                return origin+turn@Vector((a,h,b))
            def piece(a,h,b,w,t,d,tile,yaw=0):
                m.block(at(a,h,b),(w,t,d),tile,rot=turn@rotation(y=yaw))

            if not self.storey or side==1:
                for j in range(4):
                    piece(r(-.19,.14),r(-.052,.009),.11+j*.18,r(1.24,1.91),.095,.164,
                          "plank" if j%2 else "wood",r(-8,7) if j==3 else 0)
            if name in ("Drapers","LoomWorks","GrandBazaar","Arcade","DryingHall"):
                # Bolts spill off the split stall, one still wound round the spindle.
                piece(-.11,-.036,-.22,1.71,.145,.82,"timber")
                for j,tile in enumerate(("rug","straw","fabric")):
                    m.pipe(at(r(-.86,-.52),.067,.02-.26*j),at(r(.55,.83),.09,.09-.31*j),
                           .112,tile,cap="wood",n=7)
            elif name in ("Farm","Inn","Lodge","Tenement","MerchantHouse","Caravanserai"):
                # One end of the bedstead has come through the shell with the mattress.
                piece(0,-.05,-.21,1.95,.15,.94,"timber")
                piece(-.11,.032,-.23,1.49,.132,.86,"fabric" if sx>0 else "rug",7)
                piece(.67,.044,-.17,.345,.14,.63,"bag",-15)
                piece(.89,.039,-.2,.07,.26,1.03,"wood",3)
            elif name in ("MachineShop","Printworks","Smithy","Creamery","SignalBox"):
                piece(0,-.03,-.27,1.67,.19,.66,"steel")
                for j in range(5 if name=="SignalBox" else 2):
                    a=-.56+j*(.26 if name=="SignalBox" else .92)
                    m.pipe(at(a,.04,-.49),at(a+.13,.106,.24),.045 if name=="SignalBox" else .123,
                           "rust" if j%2 else "alloy",cap="wood" if name=="SignalBox" else "steel",n=6)
            elif name in ("Barn","Mill","Bakery","Hangar","GoodsHall","Exchange","CustomsHouse"):
                piece(0,-.051,-.25,1.39,.18,.82,"crate")
                for a in (-.6,.58):
                    piece(a,.025,-.24,.11,.106,.88,"log")
                piece(.22,.06,-.23,.115,.085,1.24,"wood",57)
                piece(-.71,.038,.27,.57,.19,.38,"bag",-24)
            else:
                # An overturned desk, with a rail and two splintered legs.
                piece(0,-.017,-.26,1.62,.128,.46 if name=="Chapel" else .71,"plank")
                piece(0,.06,-.44,1.49,.138,.074,"wood")
                for a in (-.68,.68):
                    m.bar(at(a,.04,-.45),at(a*.89,.2,r(-.33,.037)),.072,.077,"log")

    def roof_fall(self, m, rng, feet):
        """Loose roofs slide off the bearing corner, still tied to a few snapped joists."""
        x,z = self.width/2,self.depth/2
        salt = m.atlas is BAZAAR
        metal = m.atlas is VILLAGE and self.construction in ("hall","concrete")
        if self.drum:
            radius,cap = self.drum
            for i in range(26):
                if rng.random()<.31:
                    continue
                a = 2*pi*i/26
                r = radius*rng.uniform(.94,1.04)
                m.block((r*cos(a),self.pile(r*cos(a),r*sin(a))+rng.uniform(-.07,.02),r*sin(a)),(.56,.185,r*.237),"brick",
                        top=cap,rot=rotation(rng.uniform(-5,6),-degrees(a),rng.uniform(-4,5)))
        count = min(11,3+round(x*z/5))
        for i in range(count):
            # Pairs of rafters still tied by pieces of the roof. The next bay shears across them.
            a = 2*pi*i/count+rng.uniform(-.24,.24)
            u,v = (x-1.04)*cos(a)*rng.uniform(.48,1),(z-1.04)*sin(a)*rng.uniform(.48,1)
            # A bay tears off short where it would foul the firing step.
            reach = min(1,(feet.query((u,v))[0]-.57)/1.83)
            if reach<.38:
                continue
            at = Vector((u,self.pile(u,v)+rng.uniform(.09,.18),v))
            turn = mesh.align(ORIGIN,self.lean(u,v))@rotation(rng.uniform(-6,6),rng.uniform(0,180),rng.uniform(-7,7))
            def point(s,h,t):
                return at+turn@Vector((s*reach,h,t*reach))
            if not metal and i%3!=2:
                w = rng.uniform(.73,1.35)
                d = rng.uniform(.32,.83)
                rim = [(-w,-d),(.72*w,-d),(w,-d*.44),(w*.87,d),(-.42*w,d),
                       (-.47*w,.78*d),(-.69*w,.87*d),(-w,.22*d)]
                m.sweep([[point(s,h,t) for s,t in rim] for h in (-.12,0)],
                        "plaster" if salt else "timber","footing" if salt else self.cover)
            for side in (-1,1):
                a = point(rng.uniform(.93,1.64),-.06,.33*side)
                b = point(-rng.uniform(.95,1.78),-.085,.30*side)
                if salt:
                    m.pipe(a,b,.078,"log",tip=.059,cap="wood",n=5)
                else:
                    m.bar(a,b,.13,.14,"steel" if metal else "wood")
            m.bar(point(-1.13,-.14,.72),point(1.29,.052,-.86),.083,.104,"rust" if metal else "log")

    def ridge(self,m,corner):
        sx,sz = corner
        x,z = self.width/2,self.depth/2
        # The two finishes share one fallen survey, including the projecting ridge pole.
        plan = Random(m.name.removeprefix("Salt")+" ridge")
        a = Vector((sx*x*plan.uniform(-.62,.29),.72,sz*z*plan.uniform(-.53,.54)))
        b = Vector((sx*(x-.22),plan.uniform(1.76,2.63),sz*(z-.24)))
        exposed = a.lerp(b,(.90-a.y)/(b.y-a.y))
        count = int((b-exposed).length/.32)+1
        half = Vector(abs(v)/(2*count)+.04 for v in b-exposed)
        for i in range(count):
            p = exposed.lerp(b,(i+.5)/count)
            self.survey["fallen"].append((p-half,p+half))
        m.pipe(a,b,.092,"log",tip=.063,cap="wood",n=6)
        for i in range(3):
            m.pipe(b-(b-a)*.09,b+Vector((-.052*i*sx,.07+.117*i,.048*i)),.043,"wood",tip=.012,n=4)

    def truss(self,m,corner,top,rng):
        """A roof bay unzips from the wall plate. Its web keeps the buckled sheets together."""
        sx,sz = corner
        hall = self.construction=="hall"
        salt = m.atlas is BAZAAR
        steel = hall and not salt
        tile = "steel" if steel else "wood"
        x,z = self.width/2,self.depth/2
        plan = Random(m.name.removeprefix("Salt")+" truss")
        run = x*plan.uniform(1.02,1.43)
        span = z*plan.uniform(.4,.69)
        def at(d,s,rise=0):
            y = (top-.26)*(1-d)+.67*d
            return Vector((sx*(x-.17-d*run),y+rise,sz*(z-.3-s*span)))
        m.bar(at(0,0),at(0,1),.165,.16,tile)
        boxes = self.survey["fallen"]
        boxes.append((at(0,0)-Vector((.08,.08,0)),at(0,1)+Vector((.08,.08,0))))
        # Trace the two open webs separately so the gap between them stays shootable.
        count = int((top-.93)/.29)+1
        for side in (0,1):
            def chord(t):
                return at(t,side,.06+.35*sin(pi*t))
            m.bar(at(0,side),at(1,side),.134,.13,tile)
            for i in range(count):
                t = (i+.5)/count
                a,b = at(i/count,side),at((i+1)/count,side)
                a.y,b.y = at(t,side).y-.105,chord(t).y+.08
                a.z -= .065
                b.z += .065
                boxes.append((a,b))
            for i in range(4):
                a,b = i/4,(i+1)/4
                m.bar(chord(a),chord(b),.105,.08,tile)
                m.bar(at((a+b)/2,side),chord(a),.067,.063,tile)
                m.bar(at((a+b)/2,side),chord(b),.067,.063,tile)
        if hall:
            # The metal (or reed) cover buckles once at the middle purlin.
            for start,end,bend in ((0,.42,.34),(.42,1,-.34)):
                drop = (top-.93)*(end-start)-bend
                n = int(drop/.30)+1
                for i in range(n):
                    a,b = at(start+i*(end-start)/n,0),at(start+(i+1)*(end-start)/n,1)
                    h = at(start,0,.16 if not start else .50).y-drop*(i+.5)/n
                    a.y,b.y = h+.02,h+.02-drop/n
                    boxes.append((a,b))
            for i in range(5):
                s = i/5
                runout = rng.uniform(.96,1.05)
                sheets = [[at(t*runout,s+j*.196,.14+.35*sin(pi*t*runout)+i*.009)
                           for j in (0,1)] for t in (0,.42,1)]
                canvas(m,sheets,"straw" if salt else "roof" if i%3 else "zinc")
        else:
            for i in range(5):
                a = at(.16*i,0)
                b = at(.16*i+.08,plan.uniform(1.45,2.46),-.39)
                m.bar(a,b.lerp(a,.04),.11,.135,"log")
                for j in (0,1):
                    p,q = a.lerp(b,j*.5),a.lerp(b,(j+1)*.5)
                    p.y,q.y = p.y+.02,q.y-.02
                    boxes.append((p,q))

    def sheet_fall(self,m,corner,rng,feet):
        """The purlins pull several buckled sheets off each bay, exposing strips of slab."""
        x,z = self.width/2,self.depth/2
        sx,sz = corner
        bays = round(self.depth/1.92)
        for i in range(bays):
            u = sx*x*rng.uniform(.01,.25)*(-1 if i%2 else 1)
            v = sz*(2*(i+.5)/bays-1)*(z-1.22)
            turn = rotation(y=rng.uniform(-27,27))
            reach = min(1,(feet.query((u,v))[0]-.56)/3.3)
            if reach<.34:
                continue
            def at(a,y,b):
                p = Vector((u,0,v))+turn@Vector((sx*a*reach,0,b*reach))
                p.y = self.pile(p.x,p.z)+y
                return p
            for side in (-1,1):
                length = rng.uniform(1.58,3.03)
                rear = rng.uniform(-1.27,-.76)
                end = rng.uniform(.47,1.12)
                folds = []
                for j in range(6):
                    t = j/5
                    a = side*(t*length-.21)
                    h = rng.uniform(.06,.28)
                    folds.append([at(a,h,rear+.29*t),at(a+.14,h+rng.uniform(-.13,.17),end-.25*t)])
                canvas(m,folds,rng.choice(("cargo","zinc","roof")))
            for j in range(2):
                a,b = rng.uniform(1.22,2.28),rng.uniform(1.32,2.41)
                m.bar(at(-a,.14,j*.8-.62),at(b,.04,j*.86-.24),.097,.13,"alloy")

    def stair_remnant(self,m,boxes):
        """The two returns of the stair well and the torn ends of its landings."""
        court = self.tile=="brick"
        x = 6.08 if court else -6.08
        crest = 7.38 if court else 7.94
        wall = "brick" if court else "crete"
        def course(a,b,low,high,front,back,tile):
            p,q = (x+a,low,front),(x+b,high,back)
            box(m,p,q,tile)
            boxes.append((p,q))

        # The break climbs to the junction. Keep the open side open to sight.
        for a,b,h in ((-1.34,-.96,crest),(-.96,.23,crest-.31),(.23,.91,6.45),(.91,1.34,4.47)):
            course(a,b,.8,h,1.63,1.88,wall)
        for a,b,h in ((1.88,2.61,crest-.19),(2.61,3.65,6.68),(3.65,4.48,4.26)):
            course(-1.34,-1.1,.8,h,a,b,"crete")
        for y,reach in ((3.13,4.39),(6.02,3.45)):
            course(-1.1,1.14,y-.18,y,1.88,reach,"crete")
            course(-.98,.24,y-.18,y,reach,reach+.38,"crete")
            # One course through the middle of the last pair of treads.
            for i in range(2):
                box(m,(x-1.08,y,2.87-i*.28),(x-.26,y+.17*(i+1),3.15-i*.28),"crete")
            boxes.append(((x-1.08,y,2.59),(x-.26,y+.255,3.15)))
            m.block((x+.27,y-.60,1.90),(1.55,.78,.06),"cargo")
            m.block((x+.27,y-.60,1.61),(1.55,.78,.06),"fabric")
            for i in range(4):
                u=x-.86+i*.29
                m.tube([(u,y-.1,reach+.24),(u,y-.11,reach+.45),
                        (u-.12,y-.24-i*.021,reach+.49-i*.035)],.025,"rust",4)
        # A jammed fire door in its reveal, with the head peeling away.
        m.block((x+.41,4.21,1.908),(.95,2.12,.045),"vent")
        m.block((x+.43,4.14,1.944),(.82,1.93,.038),"cargo",rot=rotation(z=-3))
        m.bar((x-.09,5.29,1.91),(x+.89,5.14,1.98),.07,.08,"zinc")
        for a,h in ((-1.18,crest),(-.56,crest-.31),(.51,6.45)):
            for i in range(3):
                m.block((x+a+i*.093,h,1.75),(.13,.17,.19),"crete",rot=rotation(0,13,37))
        m.tube([(x-1.2,crest-.22,1.76),(x-1.16,crest+.09,1.76),
                (x-1.02,crest+.05,1.56)],.027,"rust",4)

    def pancake(self,m,rng):
        """The stair core catches one stack. An independent fall leaves a lower pile across the hall."""
        court = self.tile=="brick"
        facade = "brick" if court else "plaster"
        boxes = self.survey["fallen"]
        r = rng.uniform
        chips = Random(m.name+" aggregate")
        break_at = Random(m.name+" broken lips").uniform

        def scree(p,size,tile,normal):
            spall(m,p,normal,size,.81*size,.58*size,p.y+size,tile,chips)

        def pack(cx,cz,heading,pitch,twist,w,d,layers,finish,detail=""):
            # Turn the fractures within the inclined deck. Horizontal slices through
            # the four corners give the tapered survey, even for diagonal packs.
            hand = -1 if court else 1
            turn = rotation(y=hand*heading) @ rotation(x=-pitch) @ rotation(y=hand*twist)
            up = turn@Vector((0,1,0))
            corners = [turn@Vector((u,0,v)) for u,v in mesh.octagon(w,d,0)]
            rise = 2*max(p.y for p in corners)
            # Its middle rests in the heap, so one edge sticks out and the other is buried.
            high = self.pile(hand*cx,cz)+.12+rise/2
            origin = Vector((hand*cx,high-rise/2,cz))
            corners = [origin+p for p in corners]
            def at(u,v,h=0):
                return origin+turn@Vector((u,0,v))+Vector((0,h,0))

            steps = int(rise/.275)+1
            axis = 0 if heading%180 else 2
            for i in range(steps):
                h = high-rise*(i+.5)/steps
                line = [p.lerp(q,(h-p.y)/(q.y-p.y)) for p,q in zip(corners,corners[1:]+corners[:1])
                        if min(p.y,q.y)<=h<max(p.y,q.y)]
                a,b = line
                half = rise/steps/2/tan(radians(pitch))
                a[axis] -= half
                b[axis] += half
                a.y,b.y = h-rise/steps-.6,h+.011
                boxes.append((tuple(a),tuple(b)))

            # Compacted rubble fills the spaces under each projecting lip. The floors
            # slide downhill together, still separated by the crushed contents.
            rim = mesh.octagon(w-.58,d-.66,.29)
            m.sweep([[at(u,v,min(-.16,self.pile(at(u,v).x,at(u,v).z)-.1-at(u,v).y)) for u,v in rim],
                     [at(u,v,-.115) for u,v in rim]],"alloy")
            h = 0
            for j in range(layers):
                u,v = w/2+r(-.06,.035),d/2+r(-.07,.03)
                a,b = r(.16,.4),r(.15,.39)
                # Split the long shear faces at a different aggregate pocket on each floor.
                cut = u*break_at(-.56,.22)
                rim = [(-u,-v),(cut-.2,-v),(cut,-v+break_at(.10,.33)),(cut+.09,-v+.048),
                       (cut+.34,-v),(u-a,-v),(u,-v+b),(u,.1*v),(u-.23,.17*v),(u,.37*v),
                       (u,v),(.53*u,v-break_at(.08,.25)),(.38*u,v),(-u*.17,v),
                       (-u*.32,v-r(.08,.3)),(-u,v),(-u+.08,-v*.48)]
                if rng.random()<.5:
                    rim = [(-s,-t) for s,t in rim]
                rim = [(s+r(-.055,.055),t-j*.044) for s,t in rim]
                if detail=="frame":
                    rim = [(s*.92,t*.89) for s,t in rim]
                thick = r(.18,.22)/up.y
                m.sweep([[at(s,t,h+k) for s,t in rim] for k in (-thick,0)],"crete",finish if not j else facade)
                if j<layers-1 and detail=="bar":
                    # Torn bars hang over the exposed lip, bent together by the slide.
                    for k in range(4):
                        s = (.28-k*.18)*w
                        m.tube([at(s,v-.38,h-.11),at(s,v+.08,h-.1),
                                at(s+r(-.18,.18),v+r(.12,.25),h-r(.22,.55))],.02,"rust",4)
                gap = r(.09,.18)/up.y
                if j<layers-1:
                    for side in (-1,1):
                        for k in range(3):
                            p = at(side*(u-.022),v*r(-.88,.88),h-thick-gap*r(.17,.86))
                            scree(p,r(.083,.20),chips.choice(("crete","steel",facade)),turn@Vector((side,0,0)))
                        for k in range(2 if j==0 else 1):
                            p = at(chips.uniform(-.76,.76)*u,side*(v-.04)-j*.047,h-thick-gap*.46)
                            scree(p,chips.uniform(.092,.19),"crete",turn@Vector((0,0,side)))
                h -= thick+gap

            # Pulverised concrete spreads further across the lower face than the upper one.
            start = len(m.verts)
            for i in range(7):
                u = w*(i/6-.5)*.88
                m.verts.extend((at(u,-d*chips.uniform(.365,.45),.004),at(u,-d*r(.09,.36),.004)))
                a = start+2*i
                if i: m.face((a-2,a-1,a+1,a),"crete")

            # Cracks run downslope through the dust.
            u = r(-.23,.23)*w
            start = len(m.verts)
            for i in range(10):
                v = (d-.44)*(i/9-.5)
                u = max(-w*.37,min(w*.37,u+r(-.26,.26)))
                m.verts.extend((at(u,v,.007),at(u+r(.018,.062),v,.007)))
                a = start+2*i
                if i: m.face((a-2,a,a+1,a-1),"alloy")
            for _ in range(13):
                u,v = r(-.45,.45)*w,(r(0,1)**2-.45)*d*.85
                scree(at(u,v),r(.044,.19),chips.choice(("crete","crete","steel",finish)),up)

            if detail in ("bar","pipe","table","door"):
                side = 1 if cx<0 else -1
                if detail=="bar":
                    for v in (-.29,.08):
                        m.tube([at(side*(w/2-.26),v,-.51),at(side*(w/2+.12),v,-.46),
                                at(side*(w/2+break_at(.22,.41)),v-.21,break_at(-.72,-.34))],
                               .021,"rust",4)
                for k in range(rng.randint(3,6)):
                    v = d*r(-.34,.34)
                    reach = side*r(.21,.46)
                    m.tube([at(side*(w/2-.21),v,-.125),at(side*w/2+reach*.31,v,-.18),
                            at(side*w/2+reach,v+r(-.24,.24),r(-.83,-.51))],r(.018,.033),"rust",4)
            if detail in ("table","door"):
                def part(u,v,h,size,tile):
                    m.block(at(u,v,h),size,tile,rot=turn)
                if detail=="door":
                    part(0,.28,.054,(1.98,.08,.84),"wood")
                    part(.22,-.01,.113,(.16,.045,.04),"steel")
                else:
                    part(0,.15,.05,(1.28,.1,.66),"timber")
                    for u in (-.55,.55):
                        for v in (-.27,.27):
                            part(u,v+.15,.16,(.06,.21,.06),"wood")
            elif detail=="frame":
                # The glass and one jamb have gone. The last mullion folds into the reveal.
                rim = [(-1.07,-.39),(-.88,.57),(.62,.41),(1.04,-.32),(.37,-.46)]
                k = len(m.verts)
                m.verts.extend(at(u,v,.016) for u,v in rim)
                m.face(tuple(range(k,k+len(rim))),"night")
                m.tube([at(u,v,.052) for u,v in rim[1:]],.045,"zinc",4)
                m.tube([at(.12,.43,.068),at(.06,.10,.11),at(-.47,-.45,.034)],.037,"alloy",4)
            elif detail=="pipe":
                m.tube([at(-1.14,.32,-.09),at(-.29,.29,.082),at(.06,.11,.093),
                        at(.89,-.53,.04)],.071,"zinc",6)

        # Centre, direction of climb, pitch, twist in plane, spans and storeys.
        pack(-3.21,.34,180,44,0,3.09,3.51,5,"rug","bar")
        pack(-5.14,-1.48,90,39,0,3.24,3.55,5,facade,"pipe")
        pack(-2.18,-2.56,0,41,0,3.18,3.65,4,"decking","door")
        pack(-6.46,.13,90,22,-20,2.74,2.85,4,"fabric","frame")
        pack(-3.23,3.01,180,25,24,2.83,2.64,4,facade)
        pack(-.51,.42,-90,16,-31,3.02,3.1,3,"decking","table")
        pack(3.49,-.39,-90,23,0,3.34,3.64,4,facade,"table")
        pack(1.73,-2.61,0,19,26,2.58,3.04,3,"roof","frame")
        pack(3.71,2.44,180,19,-33,3.35,2.6,3,facade,"bar")
        pack(6.34,.34,-90,14,23,3.15,2.62,3,"rug","door")
        # Three stacks have run right off the footing.
        pack(-5.94,-4.53,0,35,0,2.69,3.82,3,"roof")
        pack(.11,4.64,180,34,0,2.82,3.71,3,facade,"bar")
        pack(4.87,-4.63,0,33,0,2.87,3.69,3,"cargo")

    def slab_edges(self,m,rng,track):
        """Outside the footprint only the sheared ends of the slipped floors show through the fines."""
        r = rng.uniform
        for wall in self.walls.values():
            bays = round(wall.span[1]/1.85)
            for i in range(bays):
                s = wall.span[0]+(i+.5)*(wall.span[1]-wall.span[0])/bays
                toe = r(.36,.84)*self.spill
                origin = wall.at(s,0,toe)
                half = min(r(1.46,2.51),track.query((origin.x,origin.z))[0]-.94)
                if half<.85:
                    continue
                # One direction of shear per stack, with a different broken lip on each floor.
                skew = r(-.27,.27)
                for j in range(rng.randint(2,4)):
                    w = half*r(.77,1)
                    n = toe-j*.48
                    def at(u,v,h):
                        p = wall.at(s+u,0,n+v+skew*u)
                        front = wall.at(s+u,0,n+skew*u)
                        p.y = self.pile(front.x,front.z)+h-.29*v
                        return p
                    edge = [(-w,-.95),(w*.88,-.91),(w,-.22),(w*.9,.04),(.36*w,.07),
                            (.22*w,-.18),(.09*w,.019),(-.59*w,r(-.18,.06)),(-w,-.05)]
                    edge = edge[::wall.out*(1-wall.along)]
                    m.sweep([[at(u,v,h) for u,v in edge] for h in (-.09,.23)],
                            "crete",rng.choice(("crete","plaster","steel","crete")))
                    if j==0:
                        for k in range(4):
                            u = w*(-.7+k*.16)
                            m.tube([at(u,-.31,.07),at(u,.09,.023),at(u+r(-.13,.13),.35,r(-.45,-.16))],
                                   .018,"rust",4)

    def dropped_floor(self, m, wall, end, plan, rng):
        """A strip of the upper floor pivots into the heap, tearing along the joists."""
        under,floor,_ = self.storey
        across = (self.width,self.depth)[wall.along//2]
        depth = self.depth if wall.along==0 else self.width
        concrete = self.construction=="concrete"
        side = end*(across/2-self.t-(.04 if concrete else .28))
        span = min(1.29,abs(side)-.99)
        run = min(2.91,depth*.52)
        if wall.along or wall.out>0 or self.limit>3.4 or concrete or self.bearing:
            span *= plan.uniform(1.5,2.27) if concrete else plan.uniform(.69,1.38)
            run = min(depth*.73,plan.uniform(2.25,4.17))
        drop = floor-.79
        def height(d):
            fold = .8*min(d/run,1-d/run) if concrete else 0
            return floor+fold-d*drop/run

        def at(s,d,h=0):
            return wall.at(s,height(d)+h,-self.t/2-d)

        # One third snapped off. Slice the remaining slope to within 7.5 cm of either face.
        steps = int(max(run,drop+(.8 if concrete else 0))/.15)+1
        split = steps*2//5
        for j in range(steps):
            if height(run*j/steps) <= .87:
                break
            d = run*j/steps
            y = height(run*(j+.5)/steps)
            far = side-end*span*(1 if j<split else 2/3)
            self.survey["fallen"].append((wall.at(side,y+under-floor,-self.t/2-d),
                                          wall.at(far,y,-self.t/2-run*(j+1)/steps)))
        for i in range(6):
            l,r = sorted((side-end*span*i/6,side-end*span*(i+1)/6))
            tip = run*split/steps if i>=4 else run+rng.uniform(-.14,.44)
            if concrete:
                cuts = (0,run/2,tip) if tip>run/2 else (0,tip)
                ring = [(l,under-floor),(l,0),(r-.005,0),(r-.005,under-floor)]
                m.sweep([[at(s,d,h) for s,h in ring[::-wall.out*(1-wall.along)]] for d in cuts],"crete")
            else:
                outline = [(l,0),(r-.004,0),(r-.004,tip+.021),(l,tip-.069)][::-wall.out*(1-wall.along)]
                # The boards settle into the broken joists, clear of the firing step.
                m.sweep([[at(s,d,h) for s,d in outline] for h in (under-floor-.10,-.10)],"decking")
        for s in (side-end*.068,side-end*span*.64):
            m.pipe(at(s,-.066,-.19),at(s,run,-.19),.078,"steel" if concrete else "log",n=6)
        if m.atlas is BAZAAR:
            s = side-end*span*.62
            mat = []
            for j in range(12):
                d = .87+j*.074
                start = at(s,d,-.084)
                tip = at(s-end*rng.uniform(.27,.85),d+.02,-.08-.006*j)
                m.pipe(start,tip,.026,"wood",tip=.017,n=3)
                mat.append([start,start.lerp(tip,.72)])
            canvas(m,mat,"wood")

    def fallen(self, m, damage, seed):
        """Pick a bearing corner away from the breach. Regional versions share the same load path."""
        rng = Random(seed)
        plan = Random(m.name.removeprefix("Salt").removesuffix("_Fallen"))
        kind = self.construction
        boxes = self.survey["fallen"] = []
        self.remains = {name:[] for name in self.walls}
        hit = sum((self.walls[name].at((a+b)/2,0)*(b-a)*(self.top-h)
                   for name,run in damage.broken.items() for a,b,h in run),Vector(ORIGIN))
        sx,sz = (1 if v>0 else -1 for v in (hit.x,hit.z))
        corner = plan.choice(((sx,-sz),(-sx,sz),(-sx,-sz)))
        # A running failure down the line of trusses leaves the bay furthest from the hit.
        failure = Random(seed).random()
        if (kind=="tower" and self.tile=="brick") or (kind=="hall" and failure<.4):
            corner = (-sx,-sz)
        across = plan.randrange(2)
        support = self.walls[("front" if corner[1]<0 else "back") if not across
                             else ("left" if corner[0]<0 else "right")]
        # With sound masonry on one side a longer run stays up, but its return tears away.
        # The floor then bears on the longer wall instead of a narrow corner.
        self.bearing = None
        if kind=="masonry" and (failure>.44 or self.limit>3.4 or self.floor<.3):
            self.bearing = support
        # A taller pile doesn't change which walls the falling pieces tear away from.
        top = 3.33 if kind=="tower" else min(self.limit-.07,self.storey[2] if self.storey else self.top)
        for name, wall in self.walls.items():
            axis = wall.along//2
            high = wall.out==corner[1-axis]
            end = corner[axis] if high else -corner[axis]
            self.stump(m,name,damage,high,end,top,plan,rng)

        if kind=="tower":
            self.stair_remnant(m,boxes)
        # Only this masonry stays in place. The heap and folded floors arrive with the fall.
        m.standing = len(m.faces)
        m.pile = self.pile
        m.construction = kind
        detail = Random(m.name)
        if kind=="tower":
            self.pancake(m,detail)
        else:
            if kind not in ("hall","concrete","timber"):
                self.ridge(m,corner)
            if self.storey:
                self.dropped_floor(m,support,corner[across],plan,detail)
            if kind in ("hall","timber"):
                self.truss(m,corner,top,detail)
        # Stump walls used to rely on an extra flat lot blocker below the old floor.
        for i,(a,b) in enumerate(boxes):
            if abs(min(a[1],b[1])-self.floor)<.0001:
                p,q = (a,b) if a[1]<b[1] else (b,a)
                boxes[i] = ((p[0],self.base,p[2]),q)
        stands = self.firing_places(m)
        track,feet,surface = self.heap(m,detail,stands)
        loose = surface.stop
        if kind=="tower":
            self.slab_edges(m,detail,track)
        else:
            self.roof_fall(m,detail,feet)
            if kind=="hall" and m.atlas is VILLAGE:
                self.sheet_fall(m,corner,detail,feet)
            self.wreckage(m,corner)
        # Loose wreckage settles below the cover tolerance. Tread it into the path at each breach.
        points = np.array(m.verts[loose:])[:,::2]
        clear = track.query(points)[0]-.34
        for p,gap in zip(m.verts[loose:],clear):
            limit = self.pile(p.x,p.z)+min(.29,gap-.09)
            if p.y>limit-.08:
                # Compress the exposed edge without flattening both faces onto each other.
                p.y = limit-.08/(1+(p.y-limit+.08)/.08)
        self.bury(m,boxes,surface)
        # Test the triangles underfoot, including long pieces whose ends lie clear of the step.
        from mathutils.bvhtree import BVHTree
        fallen = BVHTree.FromPolygons(m.verts,m.faces[m.standing:])
        for place in stands:
            for a,b in [(0,0),*mesh.circle(20)]:
                y = place["foot"]
                hit = fallen.ray_cast((place["x"]+.45*a,y+1.8,place["z"]+.45*b),(0,-1,0),2)[0]
                assert hit is not None and abs(hit.y-y)<.002, (m.name,place,hit)
        assert len(boxes)<=(180 if self.width>=10 else 130), (m.name,len(boxes))
        for u,y,v in m.verts:
            dx,dz = max(0,abs(u)-self.width/2),max(0,abs(v)-self.depth/2)
            assert y<-.3 or hypot(dx,dz)<=self.spill*1.5+1.2, (m.name,u,y,v)
        return stands

    def bury(self,m,boxes,surface):
        """The heap in the survey, a step at a time and never above the stones that are drawn. What lies under it goes."""
        x,z = self.width/2,self.depth/2
        top = RUBBLE_SLOPE*(self.spill+min(x,z))
        count = round(top/.3)
        under = lambda a,b: max(a[1],b[1])<RUBBLE_SLOPE*(self.spill+min(x-max(abs(a[0]),abs(b[0])),z-max(abs(a[2]),abs(b[2]))))-.3
        boxes[:] = [(a,b) for a,b in boxes if not under(a,b)]
        for i in range(1,count):
            low,high = top*(i-1)/count,top*i/count
            d = self.spill-high/RUBBLE_SLOPE
            # Two boxes across each other leave out the round corners.
            for e,f in (((d,.38*d),(.38*d,d)) if d>.4 else ((d,d),)):
                boxes.append(((-x-e,low if i>1 else -.1,-z-f),(x+e,high,z+f)))
        kept,uvs,smooth,at = [],[],[],0
        shaded,standing = set(m.smooth),0
        for i,face in enumerate(m.faces):
            # The level step cuts into the uphill side. Never cull its own surface.
            if face[0] in surface or any(m.verts[k].y>self.pile(m.verts[k].x,m.verts[k].z)-.3 for k in face):
                if i in shaded:
                    smooth.append(len(kept))
                kept.append(face)
                uvs.extend(m.uvs[at:at+len(face)])
                standing += i<m.standing
            at += len(face)
        m.faces[:],m.uvs[:],m.smooth[:],m.standing = kept,uvs,smooth,standing

    def firing_places(self,m):
        """Fire over the remains of a wall, entering across the bank beside the break."""
        tower = self.construction=="tower"
        boxes = self.survey["fallen"]
        x,z = self.width/2,self.depth/2
        # Up the slope at an angle, as metres inside the walls, height and lateral run. The last step is a level place.
        edge = -self.spill
        rise = RUBBLE_SLOPE*(self.spill+.71)
        foot = round(rise,2)
        climb = max(3,round(rise/.45))
        steps = [(edge-.5,0,1.36 if tower else .9)]
        steps.extend((edge+(.63-edge)*i/climb,round(foot*i/climb,3),(1.36 if tower else .9)*(1-i/climb)) for i in range(climb+1))
        rng = Random(m.name.removeprefix("Salt")+" sills")
        places = []
        corners = []  # places reached round a corner, each with the same climb laid towards that corner
        pairs = 0
        for wall in self.walls.values():
            # Work along the wall (s) and inwards from the footprint (d).
            edge = abs(wall.plane)+self.t/2
            axis = wall.along

            def local(p):
                return p[axis],edge-wall.out*p[2-axis],p[1]
            spans = []
            for p,q in boxes:
                a,b = local(p),local(q)
                spans.append((*map(min,a,b),*map(max,a,b)))

            obstacles = [(a-.315,d-.315,y,b+.315,e+.315) for a,d,y,b,e,h in spans if h>foot+.001]
            def clear(s,top):
                # The outer face subtends the widest part of the 90 degree firing arc.
                return not any(d<.71 and y<=top+.25<=h and max(a-s,s-b)<=.71-d
                               for a,d,y,b,e,h in spans)

            def approaches(s):
                for sign in (-1,1):
                    path = [(s+sign*(.96+t),d,h) for d,h,t in steps]
                    if all(abs(u)<=wall.span[1]-.55 for u,_,_ in path):
                        yield path+[(s+sign*.48,.68,foot),(s,.71,foot)]
                # If the fallen floor seals that breach, round the open end of a return.
                end = (x,z)[axis//2]
                if end-1.8<abs(s)<end-.96:
                    sign = 1 if s>0 else -1
                    path = [(sign*(end-d),.71+t,h) for d,h,t in steps]
                    yield path+[((s+path[-1][0])/2,.71,foot),(s,.71,foot)]

            def laid(path):
                way = []
                for u,d,h in path:
                    p = wall.at(u,h,self.t/2-d)
                    way.extend((round(p.x,4),round(p.z,4),h))
                return way

            def approach(s,top):
                if not clear(s,top):
                    return
                for path in approaches(s):
                    if any(a<max(s1,s2) and b>min(s1,s2) and d<max(d1,d2) and e>min(d1,d2) and y<h+1.8
                           for (s1,d1,_),(s2,d2,h) in zip(path,path[1:]) for a,d,y,b,e in obstacles):
                        continue
                    way = laid(path)
                    place = dict(x=way[-3],z=way[-2],foot=foot,dx=wall.out if axis else 0,
                                 dz=0 if axis else wall.out,sill=round(top-foot,5),way=way)
                    if path[0][1]>0:
                        corners.append((place,laid([(u,1.42-d,h) for u,d,h in path])))
                    return place

            crossings = []
            for place in places:
                route = [(p[axis//2],edge-wall.out*p[1-axis//2]) for p in np.reshape(place["way"],(-1,3))]
                for (u,d),(v,e) in zip(route,route[1:]):
                    if min(d,e)<self.t+.31 and max(d,e)>-.31:
                        crossings.append((min(u,v)-.31,max(u,v)+.31))

            def gap(a,b):
                if any(l<b and r>a for l,r in crossings):
                    return False
                if wall is self.doorway[0] and self.doorway[1][0]<b and self.doorway[1][1]>a:
                    return False
                return not any(d<self.t and e>0 and h>foot+.001 and left<b and right>a
                               for left,d,y,right,e,h in spans)

            # Prefer an existing sill. Otherwise retain one short course, clear of the doorway.
            candidates = [(round((a+b)/2,4),h) for a,d,y,b,e,h in spans
                          if abs(d)<.01 and e>=.2 and b-a>=.701 and y<=foot and .75<=h-foot<=1.1]
            preferred = (-2.5,2.5,6.25,-6.25) if tower and not axis else (-1.44,-.4) if tower else ()
            offsets = [i*.11 for i in range(-int(wall.span[1]*9),int(wall.span[1]*9)+1)]
            rng.shuffle(offsets)
            for s,h in candidates+[(s,None) for s in (*preferred,*offsets)]:
                if abs(s)>wall.span[1]-.95 or h is None and not gap(s-.62,s+.62):
                    continue
                top = h if h is not None else foot+rng.uniform(.84,1.02)
                place = approach(s,top)
                if place is None:
                    continue
                if h is None:
                    a,b = s-rng.uniform(.42,.59),s+rng.uniform(.42,.59)
                    if tower and pairs<2:
                        # A long broken panel can shelter a second man at its far end.
                        sign = 1 if place["way"][-6+axis//2]<s else -1
                        u = s+sign*1.04
                        left,right = min(a,u-.42),max(b,u+.42)
                        if abs(u)<wall.span[1]-.95 and gap(left,right) and clear(u,top):
                            if not any(lo<max(s,u) and hi>min(s,u) and d<.71<e and y<foot+1.8
                                       for lo,d,y,hi,e in obstacles):
                                pairs += 1
                                a,b = left,right
                                way = place["way"].copy()
                                for t in ((s+u)/2,u):
                                    p = wall.at(t,foot,self.t/2-.71)
                                    way.extend((round(p.x,4),round(p.z,4),foot))
                                places.append({**place,"x":way[-3],"z":way[-2],"way":way})
                    first = len(m.verts)
                    wall.slab(m,a,b,self.base,top,-self.t/2,self.t/2,wall.finish or self.tile,self.solid,boxes)
                    wall.fracture(m,first,a,b,self.floor,top,1 if s<0 else -1,Random(s),wall.finish or self.tile)
                places.append(place)
                break
        assert 2<=len(places)<=6 and all(.75<=p["sill"]<=1.1 for p in places), m.name

        # Everybody climbs on his own, so no way may cross another. A pair in a tower goes up in one file.
        def points(way):
            path = np.reshape(way,(-1,3))
            return np.concatenate([np.linspace(a,b,13) for a,b in zip(path,path[1:])])

        def apart(way,other):
            return way[:3]==other[:3] or np.linalg.norm(points(way)[:,None,:2]-points(other)[None,:,:2],axis=2).min()>=.55

        def free(way):
            path = points(way)
            for lo,hi in ((np.minimum(a,b),np.maximum(a,b)) for a,b in boxes):
                gap = np.maximum(0,np.maximum(lo[::2]-path[:,:2],path[:,:2]-hi[::2]))
                if hi[1]>foot+.001 and ((np.hypot(*gap.T)<.315) & (lo[1]<path[:,2]+1.8)).any():
                    return False
            return True

        for place,turned in corners:
            if not all(apart(place["way"],p["way"]) for p in places if p is not place):
                place["way"] = turned
                assert free(turned), m.name
        assert all(apart(p["way"],q["way"]) for p,q in combinations(places,2)), m.name
        return places

    def stump(self, m, name, damage, high, end, top, plan, rng):
        """Cut the broken skyline through the same masonry, window and blast runs as half damage."""
        wall = self.walls[name]
        lo,hi = wall.span
        corner = lo if end<0 else hi
        kind = self.construction
        posts = kind in ("concrete","timber") or (kind=="tower" and self.tile=="crete")
        holes,_ = self.breaches(name,damage,top)
        for side,s,y,w,h in damage.blasts:
            if side==name and y-h/2<1.1:
                holes.append((s-w/2,s+w/2,self.floor,max(1.1,y+h*.4)))
        windows = [(s,w,y,h,frame) for side,s,w,y,h,frame,_ in self.windows
                   if side==name and not self.level(y) and (side,s) not in damage.blown]
        if windows:
            s,w,sill,head,frame = min(windows,key=lambda opening:abs(opening[0]-corner))
            near = abs(corner-s)-w/2
        if posts:
            # Narrow piers follow the jambs. Between them only the sill course survives.
            post = .2 if kind=="timber" else .42
            rise = top if high else plan.uniform(1.2,2.48)
            crest = [(post,rise)]
            if windows:
                reach = near+w
                crest += [(reach,plan.uniform(.7,1.01)),(reach+post,rise*plan.uniform(.63,.97))]
        elif kind=="hall" and high and wall.along==2:
            reach = (hi-lo)*plan.uniform(.31,.57)
            crest = [(reach,top),(reach+.37,top-.41),(reach+.61,1.72),(reach+1.19,.94)]
        elif kind=="earth" and self.limit>3.4:
            length = (hi-lo)*plan.uniform(.34,.63)
            rise = top if high else plan.uniform(1.92,2.98)
            crest = [(length*.54,rise),(length*.74,.78*rise),(length,.62*rise),(length+.47,1.16)]
        elif self.bearing and high:
            if wall is self.bearing:
                reach = (hi-lo)*plan.uniform(.37,.69)
                crest = [(reach*.54,top),(reach,top-plan.uniform(.08,.56)),
                         (reach+.26,top*.69),(reach+.43,1.28)]
            else:
                pier = plan.uniform(.34,.88)
                crest = [(pier,top),(pier+.18,top*.76),(pier+.5,1.13)]
                windows = []
        elif self.bearing and not high:
            reach = plan.uniform(.58,2.24)
            crest = [(reach,plan.uniform(1.23,2.58)),(reach+.31,1.13)]
            windows = []
        elif not high and (kind!="masonry" or name=="front" or name in damage.broken and not windows):
            crest = [(plan.uniform(.44,1.33),plan.uniform(1.19,2.04)),(plan.uniform(1.4,2.45),.93)]
        elif high and name=="front" and kind=="masonry":
            a,b,_,lintel = self.doorway[1]
            reach = abs(corner-(a if end<0 else b))
            far = reach+b-a
            crest = [(reach-.48,top), (reach-.27,top-.17), (reach+.09,lintel+.41),
                     (reach+.37,lintel+.22), (reach+.61,lintel+.13),
                     (far+.18,lintel-.82), (far+.31,1.16)]
        elif not windows:
            crest = [(.54,top),(.71,top-.36),(1.05,1.23)]
        elif high and (kind!="masonry" or top>3.34 or plan.random()<.25):
            reach = near+w+plan.uniform(.19,.68)
            crest = [(reach,top),(reach+.28,top*.87),(reach+.47,head-.43),(reach+.73,1.29)]
        elif high:
            crest = [(near+.34*w,top), (near+.53*w,top-.19), (near+.68*w,head+.17),
                     (near+w,sill), (near+w+.16,1.76), (near+w+.28,1.37)]
        else:
            height = head+.27 if wall.along==0 else head-.44
            crest = [(near*.58,height), (near*.78,height-.16), (near+.12,height-.33),
                     (near+w*.82,sill), (near+w,1.03)]
        foot = min(hi-lo,crest[-1][0]+rng.uniform(.29,.72))
        crest += [(foot,rng.uniform(.58,.91)),(hi-lo,self.floor)]
        start = corner
        for distance,level in crest:
            stop = corner-end*distance
            holes.append((min(start,stop),max(start,stop),level,top))
            start = stop
        t = self.t/2
        wall.slab(m,corner,corner-end*foot,self.base,self.floor,-t,t,"crete")
        boxes = self.survey["fallen"]
        if self.storey:
            under,floor,_ = self.storey
            for a,b,low,h in wall.solids(holes,under,floor):
                if h==floor and b-a>=.0001:
                    wall.slab(m,a,b,low,h,-t-.085,-t,self.beam,survey=boxes)
        for (a,b,low,h),standing in wall.standing(holes,self.floor,top,posts):
            # Fracture the lost pieces off-mesh so the next wall keeps its seeded cuts.
            part = m if standing else Part("Scrap",atlas=m.atlas)
            first = len(part.verts)
            tile = wall.finish or self.tile
            if kind=="timber" and h>1.1 and m.atlas is VILLAGE:
                tile = "log"
            paint = self.solid
            if h>3.34 and self.storey:
                paint = (self.solid[0],(self.width/2,self.storey[2],self.depth/2))
            wall.slab(part,a,b,low,h,-t,t,tile,paint,boxes if standing else None)
            if standing:
                self.remains[name].append((a,b,h))
            if posts and h>1.1:
                # One solid cut across each post. The loose crown on masonry would overhang it.
                for p in part.verts[first:]:
                    if p.y>h-.001:
                        p.y -= .067*(p[wall.along]-a)/(b-a)
            elif any(h==level for _,level in crest):
                wall.fracture(part,first,a,b,low,h,end,rng,tile)
        if windows and near>0 and not posts and self.height(name,s,damage,w)>=head:
            edge = s+end*w/2
            if high:
                wall.slab(m,s-w/2,s+w/2,sill,sill+FRAME,-t,t,frame)
                wall.slab(m,edge,edge-end*FRAME,sill+FRAME,head,-t,t,frame)
            elif wall.along==0 and kind=="masonry" and name!="front":
                wall.slab(m,edge,edge-end*FRAME,sill,head-.19,-t,t,frame)

    def rubble(self, m, damage, rng):
        """Small fans below the first breaches can slide with the hit independently of the heap."""
        dust,tiles = self.debris(m)
        spots = [(w, s, a) for w,s,y,a,b in damage.blasts]
        spots += [(w,(a+b)/2,b-a) for w,run in damage.broken.items() for a,b,h in run if h<self.top-.5]
        # Preserve the random sequence shared with the upper sandbags: 29 draws per fan, 8 per chip.
        for name,s,reach in spots:
            wall = self.walls[name]
            s = max(wall.span[0]+.47,min(wall.span[1]-.47,s))
            origin = wall.at(s,0,self.t/2+.38)
            axes = Vector(wall.size(min(.93,.42+reach*.31),0,.59))
            phase = rng.uniform(0,2*pi)
            rings = []
            for scale,y in ((1,-.062),(.43,.151)):
                rings.append([origin+Vector((a*axes.x,0,b*axes.z))*scale*rng.uniform(.71,1.05)
                              +Vector((0,y+rng.uniform(-.037,.028),0)) for a,b in mesh.circle(7,phase)])
            first = len(m.faces)
            m.sweep(rings,dust,wrap=True)
            m.smooth.extend(range(first,len(m.faces)))
            for j,(a,b) in enumerate(mesh.circle(9,phase)):
                r = rng.uniform(.17,.89)
                p = origin+Vector((r*a*axes.x,.17-.18*r*r,r*b*axes.z))
                w = rng.uniform(.21,.56)
                spall(m,p,(a*r*.47,1,b*r*.47),w,w*rng.uniform(.54,.91),rng.uniform(.08,.2),
                      .286,tiles[j%len(tiles)],rng)
        for name in ("front","left","right"):
            wall = self.walls[name]
            for _ in range(2):
                s = rng.uniform(wall.span[0]+.74,wall.span[1]-.74)
                p = wall.at(s,.065,self.t/2+rng.uniform(.36,.72))
                turn = rotation(rng.uniform(-6,6),rng.uniform(-27,27),rng.uniform(-6,6))
                m.block(p,wall.size(rng.uniform(.72,1.4),.058,.14),"wood",rot=turn)


def crates(m, x, z, floor):
    box(m, (x-.75, floor, z-.35), (x+.05, floor+.7, z+.4), "crate")
    box(m, (x+.1, floor, z-.3), (x+.75, floor+.55, z+.32), "crate")
    box(m, (x-.6, floor+.7, z-.25), (x-.05, floor+1.15, z+.3), "cargo")


def shed():
    m = Building("Hangar")
    shell = Shell(8.2, 12.7, .12, 3.83, "cargo", ((-4.1, -.47, -6.35), (4.1, 3.83, 6.35)),
                  base=-.45, plinth=.06, clear=.22, construction="hall", height=6.4)
    bars = [("v", .5-.627/1.64, "steel"), ("v", .5, "steel"), ("v", .5+.627/1.64, "steel"), ("h", .5, "alloy")]
    for z in range(-5, 6, 2):
        for side in ("left", "right"):
            shell.window(side, z, 1.64, 2.005, 3.205, "alloy", bars)
    shell.door("front", 0, 2.6, 2.88)
    shell.standoff = {"left": .185, "right": .185}
    shell.eaves = [(side, 3.72, .15, 4.3) for side in ("front", "back")]
    damage = Damage(blasts=[("right", -5, 1, 1.25, 1), ("left", 1, 1, 1.2, 1.1), ("back", -1.5, 1.8, 1.6, 1.4)],
                    broken={"right": [(1.9, 2.6, 3.45), (2.6, 4, 2.4), (4, 5.3, 1.6), (5.3, 6.13, 2.2)],
                            "back": [(2.4, 3.3, 3.2), (3.3, 4.1, 2.2)]},
                    blown={("right", 3), ("right", 5)}, debris=("crete", "cargo", "zinc", "plank"))
    hole = 1.9  # the +X roof slope is torn open behind z = hole, over the broken back corner

    def trim(part, damage):
        for s, side in ((-1, "left"), (1, "right")):
            for z in range(-5, 6, 2):
                top = min(3.83, shell.height(side, z-.98, damage))
                box(part, (s*4.0955, -.546, z-1.042), (s*4.2845, top, z-.918), "trim")
            box(part, (s*1.3, -.05, -6.47), (s*3.3, 3.3, -6.35), "plank")
            part.bar((s*1.42, .101, -6.5), (s*3.18, 3.159, -6.5), .147, .06, "steel")
            part.block((s*3.612, 2.576, -6.45), (.163, .24, .167), "lamp")
        part.block((0, 3.475, -6.598), (7.128, .176, .513), "alloy", top="zinc")
        crates(part, 0, 0, .12)

    def slats(part, broken):
        for s in (-1, 1):
            for i in range(16):
                z = i*.827-6.22
                if broken and s > 0 and z > hole:
                    continue
                part.block((s*2.163, 4.61, z), (4.813, .115, .827), "roof", rot=rotation(0, 0, -s*21.8))
                for x in (1.5, 3.21):
                    part.block((s*x, 5.56-.4*x, z), (1.63+.28*sin(i), .115, .812),
                               "zinc" if i % 5 or x < 3 else "roof", rot=rotation(0, 0, -s*21.8))

    def roof(part):
        # A continuous loft profile sits under the metal skin without stepped
        # gables breaking through the roof or skylights.
        part.hull([(3.77,8.19,12.653,0,0,0),(5.46,.06,12.653,0,0,0)],"rust")
        slats(part, False)
        # Clerestory strips break up the long zinc sheets. The frame follows
        # the pitch, with a cap over the seam between both halves.
        for s in (-1,1):
            for z in (-2.48,0,2.48):
                tilt=rotation(0,0,-s*21.8)
                part.block((s*2.18,4.726,z),(1.44,.108,1.84),"trim",rot=tilt)
                for i in (-1,0,1):
                    part.block((s*2.21,4.8,z+i*.565),(1.279,.052,.506),"glass",rot=tilt)
        part.pipe((0,5.6,-6.71),(0,5.6,6.71),.132,"steel",n=8)
        for z in (-4.62, 4.62):
            part.block((0, 5.619, z), (1.212, .644, 1.59), "vent")
            for j in range(3):
                part.block((0,5.652+j*.098,z),(1.298,.041,1.684),"alloy")
            part.block((0, 5.97, z), (1.373, .181, 1.774), "zinc", .062)

    def ruin(part):
        # Hollow courses: the visible treads on each slope, the gable ends and the ridge.
        for j in range(13):
            half, y = 4.096-j*.29, 3.82+j*.141
            if j == 12:
                box(part, (-half, y-.081, -6.3265), (half, y+.081, 6.3265), "rust")
                continue
            for s in (-1, 1):
                box(part, (s*half, y-.081, -6.3265), (s*(half-.34), y+.081, hole if s > 0 else 6.3265), "rust")
            box(part, (.34-half, y-.081, -6.3265), (half-.34, y+.081, -6.1065), "rust")
            box(part, (.34-half, y-.081, 6.1065), (min(half-.34, 2.4), y+.081, 6.3265), "rust")
        slats(part, True)
        part.block((0, 5.619, -4.62), (1.212, .644, 1.59), "vent")
        part.block((0, 5.97, -4.62), (1.373, .181, 1.774), "zinc", .062)
        part.block((-.25, 5.5, 4.62), (1.212, .644, 1.59), "vent", rot=rotation(0, 9, 14))
        # Exposed rafters under the torn slope, snapped where the wall below gave way.

        def under(x):
            return 5.413-.4*x-.075
        box(part, (-.12,5.217,hole-.25),(.245,5.51,6.18),"steel")
        for z, reach in ((2.45, 2.6), (3.55, 1.5), (5.75, 2.1)):
            part.bar((.15, under(.15), z), (reach, under(reach), z), .14, .08, "steel")
        part.bar((.15, under(.15), 4.65), (3.1, .2, 4.1), .14, .08, "steel")
        box(part, (1.33, under(1.4)-.2, hole), (1.47, under(1.4)-.06, 4.1), "steel")
        part.block((1.19, 4.03, 2.3), (3.37, .115, .833), "roof", rot=rotation(0, 0, -51.8))
        part.block((5.2, .1, 4.2), (1.9, .06, .9), "zinc", rot=rotation(4, 28, -3))
        part.block((5.0, .2, 6.9), (1.7, .06, .85), "roof", rot=rotation(-9, -15, 6))

    shell.assemble(m, trim, roof, ruin, damage,
                   [(side, z) for side in ("left", "right") for z in (-3.98, .02, 4.02)]
                   + [("back", -2), ("back", 2)], seed=53)
    shell.door_frame(m.detail)
    # Carriages on the sheltered rail, with separate rollers and grab bars.
    m.detail.block((0,3.338,-6.532),(7.032,.082,.096),"trim")
    for side in (-1,1):
        for offset in (1.56,3.11):
            x=side*offset
            m.detail.block((x,3.225,-6.539),(.103,.256,.169),"steel")
            m.detail.pipe((x,3.351,-6.568),(x,3.351,-6.658),.083,"alloy",cap="zinc",n=8)
        x=side*1.537
        m.detail.tube([(x,1.26,-6.424),(x,1.26,-6.62),(x,1.716,-6.62),(x,1.716,-6.424)],.032,"alloy")
        for y in (.296,2.933):
            m.detail.block((side*2.31,y,-6.554),(1.961,.131,.049),"trim")
    return m


def crossarm():
    pole = Building("Utility")
    for m in (pole, pole.joint("LOD1", ORIGIN)):
        m.lathe((0,-.45,0),(0,7.48,0),[(0,.17),(.6,.14),(1,.092)],"log",10 if m is pole else 6)
        for y in (6.13,7.176):
            m.block((0,y,0),(2.361,.122,.154),"wood",.02)
            for s in (-1,1):
                m.bar((s*.86,y,0),(0,y-.69,0),.063,.063,"alloy")
                for x in (s,s*.45):
                    if m is pole:
                        m.lathe((x,y+.06,0),(x,y+.3,0),[(0,.035),(.15,.09),(.3,.05),(.45,.09),(.6,.05),(.75,.08),(1,.03)],"cream",7)
                    else:
                        m.pipe((x,y+.06,0),(x,y+.3,0),.081,"cream",n=5)
        m.block((.237,5.46,0),(.457,.728,.48),"steel",.05,top="zinc")
    m=pole
    for y in (6.13,7.176):
        m.block((0,y,0),(.288,.184,.272),"alloy",.019)
        m.pipe((0,y,-.15),(0,y,.15),.046,"zinc",n=6)
    # Two drooping insulated leads loop out around the arm, clear of the braces.
    for s in (-1,1):
        x=.264+s*.104
        m.pipe((x,5.81,0),(x,5.96,0),.052,"cream",n=6)
        m.tube([(x,5.95,0),(x,5.993,s*.153),(s*.4,5.89,s*.25),
                (s*.51,5.86,s*.27),(s*.62,6.03,s*.217),(s*.56,6.312,s*.141),
                (s*.45,6.36,0)],.022,"trim",5)
    for i in range(5):
        m.block((.237,5.2+i*.11,.264),(.42,.035,.064),"alloy",.01)
    m.block((.237,5.8,0),(.508,.064,.53),"zinc",.038)
    for y in (5.19,5.68):
        m.pipe((0,y,0),(0,y+.06,0),.175,"alloy",n=9)
    m.block((0,2.04,-.144),(.178,.266,.036),"cream",.013)
    m.block((0,2.09,-.166),(.121,.075,.024),"red")
    for y in (.36,.86):
        m.pipe((0,y,0),(0,y+.063,0),.176,"rust",n=9)
    return m


def tank():
    m = Building("Cistern")
    cistern(m,True)
    cistern(m.joint("LOD1",ORIGIN),False)
    return m


def cistern(m,near):
    for s in (-1,1):
        for k in (-1,1):
            m.bar((s*1.84,-.51,k*1.84),(s*1.31,6.73,k*1.31),.24,.24,"alloy")
            m.block((s*1.8,-.062,k*1.8),(.47,.514,.47),"crete",.048)
            if near:
                m.block((s*1.79,.21,k*1.79),(.404,.073,.404),"rust")
        m.bar((s*1.83,.62,-1.71),(s*1.365,6.37,1.383),.146,.118,"rust")
        m.bar((-1.818,.631,s*1.833),(1.38,6.38,s*1.367),.109,.154,"rust")
        m.bar((s*1.553,3.39,-1.57),(s*1.553,3.39,1.57),.123,.12,"alloy")
        m.bar((-1.57,3.39,s*1.553),(1.57,3.39,s*1.553),.123,.12,"alloy")
    n=24 if near else 16
    m.pipe((0,6.39,0),(0,6.7,0),2.349,"alloy",n=n)
    m.pipe((0,6.7,0),(0,9.569,0),2.224,"rust",n=n)
    m.pipe((0,9.54,0),(0,10.571,0),2.364,"zinc",.231,n=n)
    m.pipe((0,10.54,0),(0,10.78,0),.29,"alloy",n=12)
    m.pipe((0,10.78,0),(0,10.88,0),.39,"zinc",.23,n=12)
    m.pipe((.74,-.2,0),(.74,6.48,0),.106,"steel",n=8)
    for y in (7,8.1,9.31):
        m.pipe((0,y,0),(0,y+.116,0),2.278,"trim",n=n)
    for x in (-.284,.284):
        m.pipe((x,0,-2.39),(x,9.72,-2.39),.053,"steel",n=6)
    # A service walk around the tank, with an opening at the ladder.
    for i in range(24):
        if i in (11,12): continue
        # Taper the planks towards the wall so their top faces never overlap.
        m.sweep([[(r*sin(i*pi/12+a),y,r*cos(i*pi/12+a))
                  for r,a in ((2.19,.002),(2.19,pi/12-.002),(2.75,pi/12-.002),(2.75,.002))]
                 for y in (6.516,6.604)],"decking")
    for i in range(-11,12,2):
        x,z=sin(i*pi/12),cos(i*pi/12)
        m.bar((2.09*x,6.4,2.09*z),(2.73*x,6.51,2.73*z),.075,.075,"rust")
        m.pipe((2.71*x,6.57,2.71*z),(2.71*x,7.49,2.71*z),.039,"steel",n=5)
    for y in (7,7.48):
        m.tube([(2.71*sin(i*pi/12),y,2.71*cos(i*pi/12)) for i in range(-11,12)],.033,"alloy",5)
    for j in range(28):
        m.bar((-.29,.193+j*.341,-2.39),(.29,.193+j*.341,-2.39),.055,.057,"steel")
    for x in (-.284,.284):
        for y in (6.47,8.19,9.38):
            m.bar((x,y,-2.39),(x,y,-2.14),.068,.092,"steel")
    if not near:
        return
    for i in range(12):
        x,z=sin(i*pi/6),cos(i*pi/6)
        m.bar((.234*x,10.578,.234*z),(2.361*x,9.552,2.361*z),.055,.059,"steel")
    for y in (.47,3.32,6.21):
        m.pipe((.74,y,0),(.74,y+.088,0),.159,"rust",n=8)
    # A service ladder on stand-offs. Fasten the cage to the rails and
    # turn the handholds over the eave onto the roof.
    for s in (-1,1):
        x=s*.284
        m.bar((x,.31,-2.39),(s*1.79,.31,-1.79),.113,.11,"steel")
        m.bar((x,3.39,-2.39),(s*1.553,3.39,-1.553),.113,.11,"steel")
        m.tube([(x,9.7,-2.39),(x,9.893,-2.34),(x,9.95,-2.23),(x,9.97,-1.95),
                (x,9.794,-1.805)],.052,"steel",6)
    for y in (2.6,3.9,5.2,6.5,7.8,9.1):
        m.tube([(.42*cos(i*pi/8),y,-2.34-.59*sin(i*pi/8)) for i in range(9)],.031,"zinc",5)
        m.bar((-.42,y,-2.34),(.42,y,-2.34),.047,.058,"steel")
    for i in (2,4,6):
        z=-2.34-.59*sin(i*pi/8)
        m.pipe((.42*cos(i*pi/8),2.6,z),(.42*cos(i*pi/8),9.1,z),.023,"rust",n=5)


def rail():
    m = Building("SplitRail")
    for x in (-1.72,1.72):
        m.lathe((x,-.34,0),(x+.02*x,1.13,.01),[(0,.07),(.9,.065),(1,.05)],"log",7)
        m.pipe((x*1.02,1.128,.01),(x*1.02,1.147,.01),.054,"wood",n=7)
        for y in (.41,.88):
            # The repair straps follow the sag in the split rails.
            h=y+(.018 if x>0 else -.024)
            m.block((x,h,-.116),(.066,.158,.028),"rust")
            m.pipe((x,h,-.123),(x,h,-.142),.022,"steel",n=5)
    for y in (.41,.88):
        m.tube([(-1.85,y-.02,-.06),(-.68,y-.041,-.073),(.42,y-.019,-.058),(1.85,y+.02,-.06)],
               [.054,.069,.062,.046],"wood",6,smooth=False)
    # Keep the same span, ground clearance and walk-through gaps for each run.
    paddock=m.joint("Paddock",ORIGIN)
    paling=m.joint("Paling",ORIGIN)
    for x in (-1.71,1.71):
        for part in (paddock,paling):
            part.hull([(-.29,.15,.16,.012,x,0),(1.04,.15,.16,.012,x,0),
                       (1.13,.082,.087,.009,x,0)],"log",top="wood")
        for y in (.24,.92):
            paddock.block((x*.921,y,-.131),(.372,.072,.023),"alloy")
            paddock.pipe((x,y-.105,-.136),(x,y+.105,-.136),.038,"steel",n=6)
    for y in (.24,.58,.92):
        paddock.block((0,y,-.094),(3.56,.139,.063),"plank")
    paddock.bar((-1.65,.2,.092),(1.65,.97,.092),.087,.047,"wood")
    for sign in (-1,1):
        paddock.bar((sign*1.65,.585-sign*.385,.092),(sign*.043,.585-sign*.01,.092),.087,.047,"timber")
    for y in (.28,.75):
        paling.block((0,y,-.086),(3.56,.089,.082),"log")
    for j in range(-8,9):
        x=j*.192
        h=.96+.065*sin(j*4.37)
        lean=.026*sin(j*2.2)
        paling.hull([(.044,.124,.049,0,x,-.15),(h,.124,.049,0,x+lean,-.15),
                     (h+.106,.018,.049,0,x+lean,-.15)],"wood" if j%5 else "plank",top="timber")
    return m


def landing():
    m=Building("Landing")
    for style in ("Open","Boathouse","NetLoft"):
        covered=style!="Open"
        loft=style=="NetLoft"
        pier=m.joint(style,ORIGIN) if covered else m
        for i in range(18):
            z=-.42+i*.21
            pier.block((0,.344,z),(3.46 if covered or i>=12 else 1.39,.127,.198),
                       "decking" if i%4 else "wood")
        for s in (-1,1):
            for z in (.23,2.97):
                x=s*(1.53 if covered or z>1 else .554)
                pier.pipe((x,-2,z),(x,.79,z),.124,"log",cap="wood",n=8)
                pier.pipe((x,.594,z),(x,.672,z),.132,"steel",n=8)
                pier.bar((x,-.38,z),(x*.381,.204,z),.113,.139,"timber")
            pier.block((s*.52,.194,1.32),(.153,.21,3.87),"log")
            if covered:
                pier.block((s*1.397,.194,1.32),(.167,.21,3.872),"log")
        for z in (.23,2.208,2.97):
            pier.block((0,.153,z),(3.319 if covered or z>1 else 1.242,.217,.176),"timber")
        pier.block((0,.247,-.659),(1.46,.157,.381),"log")
        if covered:
            for s in (-1,1):
                pier.block((s*1.41,1.45,1.36),(.127,2.107,2.14),"plaster" if loft else "timber")
                pier.block((s*1.41,1.62,1.39),(.156,.669,.934),"glass")
                pier.block((s*1.42,1.62,1.39),(.18,.69,.059),"wood")
                pier.block((s*.814,2.76,1.347),(1.84,.142,2.71),"clay" if loft else "roof",rot=rotation(0,0,-s*22))
                pier.block((s*1.013,1.44,2.406),(.743,2.11,.107),"red")
                pier.bar((s*.73,.57,2.482),(s*1.27,2.3,2.482),.087,.061,"wood")
                for y in (.591,2.307):
                    pier.block((s*1.158,y,2.477),(.435,.068,.059),"alloy")
                pier.block((s*1.414,1.438,2.423),(.129,2.089,.167),"timber")
                pier.block((s*1.662,2.414,1.353),(.088,.161,2.685),"timber")
                for z in (.39,1.388,2.256):
                    pier.bar((s*1.452,2.104,z),(s*1.65,2.421,z),.074,.09,"wood")
                pier.bar((s*1.672,2.421,2.667),(0,3.1,2.667),.079,.116,"cream")
                pier.bar((s*1.257,2.483,2.496),(0,3.021,2.496),.097,.102,"wood")
            pier.block((0,2.471,2.487),(2.936,.122,.153),"log")
            pier.block((0,2.701,2.464),(.613,.292,.081),"vent")
            pier.block((0,2.88,2.51),(.697,.071,.163),"zinc")
            pier.block((0,1.446,.315),(2.81,2.097,.13),"timber")
            pier.hull([(2.436,2.89,2.19,0,0,1.36),(3.056,.056,2.19,0,0,1.36)],"wood")
            pier.pipe((0,3.11,0),(0,3.11,2.72),.086,"zinc")
            if loft:
                pier.block((.87,3.076,.733),(.354,1.297,.381),"brick")
                pier.block((.87,3.735,.733),(.447,.119,.444),"crete",top="night")
                for s in (-1,1):
                    for y in (1.21,2.041):
                        pier.block((s*1.53,y,1.38),(.152,.089,1.21),"wood")
            else:
                pier.pipe((0,3.07,.59),(0,4.171,.59),.033,"log",n=6)
                pier.block((.254,3.926,.59),(.508,.318,.032),"red")
            for s in (-1,1):
                pier.tube([(s*1.52,1.093+.283*cos(j*pi/8),.635+.283*sin(j*pi/8))
                           for j in range(17)],.064,"red",6)
                for j in range(4):
                    y,z=cos(j*pi/2),sin(j*pi/2)
                    pier.pipe((s*1.52,1.093+.283*y-.053*z,.635+.283*z+.053*y),
                              (s*1.52,1.093+.283*y+.053*z,.635+.283*z-.053*y),.072,"cream",n=6)
        else:
            pier.block((1.04,.64,2.54),(.589,.466,.588),"crate")
            pier.block((1.04,.891,2.54),(.647,.058,.631),"wood")
            for x in (.831,1.249):
                pier.block((x,.918,2.54),(.06,.04,.645),"alloy")
            pier.pipe((-.975,.398,2.56),(-.975,.97,2.56),.231,"rust",cap="zinc",n=10)
            for y in (.498,.839):
                pier.pipe((-.975,y,2.56),(-.975,y+.049,2.56),.249,"steel",n=10)
            pier.tube([(.189+.017*i*cos(i*pi/4),.438,2.748+.017*i*sin(i*pi/4))
                       for i in range(17)],.033,"straw",5)
    return m


def bridge():
    m=Building("Bridge")
    span(m,True)
    span(m.joint("LOD1",ORIGIN),False)
    return m


def span(m,near):
    m.block((0,-.37,0),(23.5,.53,6.6),"alloy")
    # Use groups of three cross timbers at distance. Both keep the exact
    # clearance above the river and the same edges at the approaches.
    step=1 if near else 3
    for i in range(0,63,step):
        x=(i-31+(step-1)*.5)*.372
        m.block((x,-.092,0),(step*.372-.01,.18,6.62),"decking" if i%5 else "wood")
    for x in (-5.6,5.6):
        m.block((x,-.681,0),(.865,.134,6.562),"crete",.057)
        if near:
            for s in (-1,1):
                m.bar((x,-1.451,s*2.31),(x,-.664,s*3.105),.292,.263,"crete")
                m.pipe((x,-1.362,s*2.31),(x,-1.246,s*2.31),.471,"alloy",n=10)
    for s in (-1,1):
        z=s*3.172
        # Staggered wheel boards end over the cross timbers, with paired dogs.
        start=-11.75
        for i,end in enumerate([j*.372 for j in range(-26 if s>0 else -22,30,9)]+[11.75]):
            m.block(((start+end)/2,.039,s*1.086),(end-start-.018,.091,.738),
                    "plank" if i%3 else "wood",.012)
            if near:
                for x in (start+.1,end-.1):
                    for side in (-1,1):
                        m.pipe((x,.08,s*1.086+side*.25),(x,.099,s*1.086+side*.25),.034,"alloy",n=5)
            start=end
        m.block((0,.038,z),(23.8,.176,.262),"steel")
        m.block((0,1.183,z),(23.71,.146,.175),"trim")
        m.block((0,-.584,s*3.298),(23.485,.097,.228),"steel")
        for i in range(-6,7):
            x=i*1.93
            m.block((x,.535,z),(.163,1.339,.166),"alloy")
            if near:
                m.block((x,.19,z+s*.094),(.42,.34,.047),"steel",.021)
                for dx in (-.135,.135):
                    m.pipe((x+dx,.21,z+s*.11),(x+dx,.21,z+s*.148),.044,"trim",n=6)
                m.block((x,1.277,z),(.22,.05,.213),"zinc",.025)
                m.block((x,-.341,s*3.301),(.179,.564,.108),"steel")
            if i<6:
                # Put each diagonal on its own side of the joint plate.
                m.bar((x,.135,z-.035),(x+1.93,1.14,z-.035),.086,.066,"steel")
                m.bar((x,1.14,z+.035),(x+1.93,.135,z+.035),.086,.066,"steel")
                if near:
                    m.block((x+.965,.638,z),(.168,.168,.162),"alloy",.021)
        for x in (-10.81,10.81):
            m.block((x,-.58,z),(.96,2.19,.442),"crete")
            m.block((x,.582,z),(.15,.98,.16),"cream")
            m.block((x,.953,z),(.17,.19,.18),"red")
            if near:
                m.block((x,.528,z),(.99,.089,.473),"zinc",.044)
                m.block((x,.785,z+s*.108),(.659,.451,.082),"trim",.043)
                for dx in (-.196,0,.196):
                    m.block((x+dx,.806,z+s*.156),(.084,.359,.034),"cream",rot=rotation(0,0,s*26))
        for x in (-5.6,5.6):
            m.pipe((x,-3.1,s*2.31),(x,-.41,s*2.31),.432,"crete",n=10)
            m.pipe((x,-.94,s*2.31),(x,-.61,s*2.31),.55,"crete",n=10)
        m.pipe((-11.6,-.39,s*3.39),(11.6,-.39,s*3.39),.096,"rust",n=8)
        if not near:
            continue
        for i in range(-5,6):
            x=i*1.93
            m.block((x,-.4,s*3.345),(.107,.29,.37),"alloy")
            m.pipe((x-.067,-.39,s*3.39),(x+.067,-.39,s*3.39),.136,"steel",n=8)


def porch_light(m,x,y,z):
    m.block((x,y,z),(.13,.25,.09),"trim")
    m.tube([(x,y,z),(x,y+.14,z-.19),(x,y+.14,z-.32),(x,y+.05,z-.32)],.026,"steel")
    m.pipe((x,y-.04,z-.32),(x,y+.06,z-.32),.176,"trim",tip=.055,n=10)
    m.bulb((x,y-.089,z-.32),(.081,.105,.081),"lamp",8,4)


def barn_tools(m):
    for s in (-1,1):
        # Sliding doors ride on the steel track above the clear opening.
        for x in (1.45,2.16):
            m.block((s*x,2.816,-3.548),(.084,.283,.048),"trim")
            m.pipe((s*x,2.96,-3.49),(s*x,2.96,-3.61),.084,"alloy",n=8)
            m.pipe((s*x,2.96,-3.6),(s*x,2.96,-3.627),.033,"zinc",n=6)
        x=s*1.38
        m.tube([(x,1.04,-3.45),(x,1.04,-3.61),(x,1.36,-3.61),(x,1.36,-3.45)],.024,"steel")
        for y in (.23,2.64):
            m.block((s*1.81,y,-3.535),(1.08,.11,.05),"wood")
    m.block((0,2.947,-3.463),(5.04,.104,.158),"trim")
    if m.atlas is BAZAAR:
        # Salt sacks are kept off the ground on a split pallet.
        for s in (-1,1):
            x=s*2.97
            m.block((x,.094,-3.829),(1.07,.183,.846),"crate")
            for j in range(5):
                bag(m,(x+.254*(-1)**j,.315+.221*(j//2),-3.81),.652,.298,.937,
                    "bag" if j!=3 else "canvas",13*sin(j+s))
        porch_light(m,-1.46,2.401,-3.47)
        return
    # A spare cart wheel leans on the doorpost, iron tyre over a wooden felloe.
    def rim(i,r):
        a=i*pi/10
        return (-2.97+r*cos(a),.64+r*sin(a),-3.65+.24*r*sin(a))
    for r,width,tile in ((.58,.052,"wood"),(.628,.026,"trim")):
        m.tube([rim(i,r) for i in range(21)],width,tile,6)
    for i in range(0,10,2):
        m.bar(rim(i,.58),rim(i+10,.58),.048,.045,"plank")
    m.pipe((-2.97,.64,-3.81),(-2.97,.64,-3.54),.116,"alloy",n=8)
    for x,z,h in ((2.72,-3.74,.76),(3.21,-3.82,.66)):
        m.lathe((x,0,z),(x,h,z),[(0,.199),(.07,.214),(.1,.198),(.66,.198),(.82,.126),
                                 (.93,.126),(.94,.159),(1,.159)],"zinc",10,top="steel")
        m.tube([(x-.075,h,z),(x-.075,h+.06,z),(x+.075,h+.06,z),(x+.075,h,z)],.016,"trim",5)
    porch_light(m,0,3.17,-3.4)


def canvas(m,sections,tile,*,v_range=(0,1)):
    """Continuous cloth with separate front and back normals and a single
    swatch across the curved surface, including the hem."""
    width=len(sections[0])
    for side in (-1,1):
        start=len(m.verts)
        for row in sections:
            m.verts.extend(row)
        first=len(m.faces)
        for i in range(1,len(sections)):
            low,high=v_range
            a,b=(low+(high-low)*j/(len(sections)-1) for j in (i-1,i))
            for j in range(width-1):
                u,v=j/(width-1),(j+1)/(width-1)
                k=start+width*i+j
                face=(k-width,k-width+1,k+1,k)
                uv=[(u,a),(v,a),(v,b),(u,b)]
                m.face(face[::side],tile,uv[::side])
        m.smooth.extend(range(first,len(m.faces)))


def flowers(m,cx,y,z,width):
    """Leaf fans and irregular heads planted along the rim of a window box."""
    first=len(m.verts),len(m.faces),len(m.uvs)
    rnd=Random(round(cx*1000)+round(y*83))
    count=round(width/.127)
    for i in range(count):
        x=cx+width*((i+.5)/count-.5)
        h=y+rnd.uniform(.116,.235)
        for j in range(3):
            a=i*1.87+j*2.094
            dx,dz=cos(a),sin(a)
            stop=rnd.uniform(.105,.173)
            n=len(m.verts)
            m.verts.extend([(x,y-.027,z),(x+dx*.065-dz*.066,y+.098,z+dz*.065+dx*.066),
                            (x+dx*stop,y+rnd.uniform(.04,.151),z+dz*stop),
                            (x+dx*.065+dz*.066,y+.098,z+dz*.065-dx*.066),
                            (x+dx*.071,y+.129,z+dz*.071)])
            for k in range(4):
                m.face((n+k,n+(k+1)%4,n+4),"fabric" if (k+i)%3 else "canvas")
        m.pipe((x,y-.013,z),(x,h,z-.037),.013,"web",n=4)
        m.bulb((x,h,z-.037),(.069,.062,.075),"cream" if i%3==0 else "red",6,3)
    if not hasattr(m,"planters"):
        m.planters=[]
    m.planters.append((first,(len(m.verts),len(m.faces),len(m.uvs)),cx,y,z,width))


def farm_front(m,fine):
    if m.atlas is BAZAAR:
        from landmarks import jar
        for x,z,h,tile in ((-2.47,-3.31,.97,"rust"),(-1.94,-3.52,.614,"plaster"),(-1.53,-3.28,.79,"lime")):
            jar(m,x,-.03,z,h,tile)
    else:
        for s in (-1,1):
            cx=1.947*s
            m.block((cx,1.353,-3.014),(1.03,.186,.255),"plank",.025,top="log")
            for dx in (-.35,.35):
                m.block((cx+dx,1.36,-3.02),(.046,.21,.284),"trim")
            flowers(m,cx,1.446,-3.041,.986)
        # Coopered water butt, rolled hoops and an inlet under the downspout.
        x,z=-2.65,-3.38
        m.lathe((x,-.04,z),(x,.91,z),[(0,.31),(.5,.36),(1,.31)],"plank",14,top="night",smooth=False)
        for y,r in ((.12,.341),(.69,.346),(.88,.321)):
            m.pipe((x,y,z),(x,y+.046,z),r,"trim",n=14,cap="night")
    porch_light(m,.96,2.162 if m.atlas is BAZAAR else 2.96,-2.87)
    # A hand pump and a shallow irrigation trough at the front corner.
    x,z=2.57,-3.39
    m.block((1.91,.191,z),(1.54,.41,.69),"crete",.07,top="trim")
    for s in (-1,1):
        m.block((1.91,.426,z+s*.314),(1.54,.104,.074),"crete")
        m.block((1.91+s*.73,.426,z),(.081,.104,.58),"crete")
    m.lathe((x,.39,z),(x,1.14,z),[(0,.16),(.12,.16),(.18,.087),(.85,.087),(.91,.132),(1,.122)],"trim",9)
    fine.tube([(x,.91,z),(x-.19,.94,z),(x-.31,.89,z),(x-.34,.77,z)],.048,"rust")
    fine.tube([(x-.064,1.12,z),(x+.14,1.22,z),(x+.296,1.09,z),(x+.33,.78,z)],.025,"steel")
    fine.pipe((x+.33,.81,z),(x+.33,.63,z),.042,"wood",n=8)
    if m.atlas is not BAZAAR:
        packing_bench(m,fine)
    for j in range(2):
        for k in range(2-j):
            bag(fine,(-.22+.43*k+.21*j,.146+j*.232,3.51),.52,.305,.77,"bag",7-17*k)


def packing_bench(m,fine):
    # Rear packing bench under a woven reed roof. Corner posts fall outside
    # the windows, and produce stays below the sill even in the top crates.
    for s in (-1,1):
        m.block((s*2.39,1.37,3.98),(.11,2.92,.116),"log")
        m.bar((s*2.39,2.77,3.98),(s*2.39,3.03,2.86),.114,.12,"timber")
        fine.bar((s*2.39,2.29,3.98),(s*1.94,2.75,3.98),.078,.077,"wood")
        for u in (-.68,.68):
            m.block((s*1.41+u,.324,3.55),(.12,.711,.74),"wood")
        m.block((s*1.41,.671,3.55),(1.75,.104,.81),"plank")
        for j in (-1,1):
            u=s*1.41+j*.414
            m.block((u,.845,3.55),(.762,.24,.589),"crate",top="log")
            for h in (.791,.927):
                fine.block((u,h,3.851),(.794,.051,.035),"plank")
            for k in range(10):
                fine.bulb((u+(k%5-2)*.131,.981+.023*sin(13*k),3.51+(k//5-.5)*.216),
                          (.139,.146,.144),"red" if s<0 else "straw",6,3)
    m.block((0,2.787,3.98),(5.16,.145,.154),"log")
    for j in range(8):
        u=(j-3.5)*.663
        m.block((u,2.94,3.52),(.658,.073,1.44),"straw" if j!=5 else "bag",rot=rotation(13))
        fine.bar((u-.3,3.138,2.87),(u-.3,2.826,4.23),.029,.038,"wood")


def lumber(m,fine):
    # Saw-cut boards on cross bearers, banded for collection.
    for x in (-2.68,-1.53):
        m.block((x,.078,-3.39),(.145,.19,.89),"log")
    for j in range(5):
        for i in range(3):
            m.block((-2.09+.046*sin(i*9+j),.222+j*.104,-3.68+i*.275),
                    (1.86+.106*cos(j*7+i),.096,.266),"plank" if (i+j)%3 else "timber")
    for x in (-2.68,-1.53):
        m.block((x,.696,-3.405),(.062,.02,.84),"alloy")
        m.block((x,.427,-3.821),(.062,.524,.021),"alloy")
        m.block((x,.427,-2.989),(.062,.524,.021),"alloy")
    porch_light(m,1.2,2.162 if m.atlas is BAZAAR else 2.96,-2.89)
    # A toothed blade on a cradle beside the sawmill, with its arbor removed.
    x=-3.57
    for z in (-.88,.88):
        m.block((x,.146,z),(.91,.34,.23),"log")
        for side in (-1,1):
            m.bar((x+side*.36,.16,z),(x+side*.13,.76,z),.13,.14,"wood")
    for side in (-1,1):
        m.block((x+side*.18,.462,0),(.106,.13,2.05),"plank")
    m.pipe((x-.036,.597,0),(x+.036,.597,0),.494,"alloy",n=24)
    m.pipe((x-.046,.597,0),(x+.046,.597,0),.128,"steel",cap="night")
    for i in range(24):
        a=i*pi/12
        fine.block((x,.597+.507*cos(a),.507*sin(a)),(.067,.093,.076),"steel",rot=rotation(i*15+23))
    for j in range(3):
        fine.pipe((x-.29,.098,1.29+j*.217),(x+.34,.098,1.29+j*.217),.103,
                  "log" if m.atlas is BAZAAR else "bark",cap="wood",n=8)


def foundry_stock(m,fine):
    """Flanged castings on skids and a pair of strapped pipe cradles in the old saw yard."""
    porch_light(m,1.2,2.96,-2.89)
    for x in (-2.68,-1.53):
        m.block((x,.058,-3.39),(.146,.149,.864),"timber")
    for j in range(3):
        z=-3.663+j*.269
        for i in range(2):
            y=.268+i*.26
            m.lathe((-2.99+.041*j,y,z),(-1.18+.036*i,y,z),
                    [(0,.13),(.93,.13),(.94,.139),(1,.139),(1,.102),(.91,.102)],
                    "alloy" if j!=i else "rust",10,"night")
    for x in (-2.68,-1.53):
        m.block((x,.67,-3.395),(.053,.017,.831),"steel")
        for z in (-3.806,-2.984):
            m.block((x,.397,z),(.053,.545,.02),"steel")
    for z,count in ((-.521,3),(.426,2)):
        x=-3.566
        m.block((x,.054,z),(.858,.152,.831),"timber")
        for i in range(count):
            y=.13+.329*i
            m.lathe((x,y,z),(x,y+.329,z),[(0,.382),(.19,.382),(.26,.265),(.82,.265),
                                         (.83,.318),(1,.318),(1,.207),(.46,.207)],
                    "rust" if i==1 else "alloy",12,"night",smooth=False)
        for i in range(6):
            a=i*pi/3
            u,v=x+.265*cos(a),z+.265*sin(a)
            fine.pipe((u,y+.326,v),(u,y+.356,v),.026,"steel",n=6)


def pipe_bundle(m):
    # Nest each course in the gaps below. Offset the sockets to clear the next pipe.
    for row in range(3):
        y=.238+row*.293
        for j in range(4-row):
            z=3.16+(j+.5*row)*.338
            a=-2.12+.083*((row+2*j)%3)
            b=2.32-.146*((j+row)%3)
            tile="rust" if (j+2*row)%4==1 else "alloy"
            m.pipe((a+.005,y,z),(b-.005,y,z),.169,tile,n=10)
            m.pipe((a,y,z),(b,y,z),.131,"night",n=10)
            end=a+.116 if j%2 else b-.116
            m.pipe((end-.057,y,z),(end+.057,y,z),.18,"steel",n=10)
    for x in (-1.27,1.32):
        m.block((x,.029,3.667),(.193,.094,1.356),"timber")
        m.block((x,.998,3.667),(.074,.018,.352),"zinc")
        for side in (-1,1):
            points=[(x,y,3.667+side*z) for y,z in
                    ((.066,.671),(.283,.671),(.919,.314),(.998,.176))]
            for a,b in zip(points,points[1:]):
                m.bar(a,b,.074,.018,"zinc")


def separator(m):
    # Dust cyclone on the blind gable bay. The duct and hopper end above
    # the ground-floor window and lift with the upper shell.
    x=3.69
    for z in (-.39,.39):
        m.bar((3.1,3.33,z),(x+.25,3.92,z),.071,.074,"steel")
        m.block((x-.11,3.92,z),(.974,.086,.093),"rust")
    m.lathe((x,3.3,0),(x,5.19,0),[(0,.094),(.11,.094),(.51,.413),(.92,.413),(1,.215)],"zinc",14)
    for h in (4.28,4.96):
        m.pipe((x,h,0),(x,h+.067,0),.432,"steel",n=14)
    m.tube([(x,5.14,0),(x,5.37,0),(x-.12,5.51,0),(3.04,5.51,0)],.153,"trim",n=10)
    m.tube([(x,4.69,.359),(x,4.69,.73),(x-.13,4.69,.836),(3.04,4.69,.836)],.116,"zinc",n=9)


def salt_flue(m,x,z,base,peak,iron=False):
    """A tapered, lime-sealed curb and an open pot at the smoke outlet."""
    neck=base+.68*(peak-base)
    m.hull([(base,.71,.72,.065,x,z),(neck,.48,.47,.052,x,z)],"plaster")
    m.block((x,neck,z),(.556,.094,.56),"lime",.056)
    m.lathe((x,neck,z),(x,peak,z),[(0,.192),(.15,.192),(.2,.14),(.79,.126),
            (.82,.155),(1,.155),(1,.102),(.82,.102)],"alloy" if iron else "rust",12,top="night")


def salt_deck(m,x,z,top,cut,damaged,flue=None,room=None):
    """Flat mud cap. The front-right rectangular loss also takes the two parapet returns."""
    y=top+.25
    a,b=cut if damaged else (x,-z)
    rng=Random(sum(map(ord,m.name.split("_")[0])))
    def surface(v):
        return y-.018*(z-v)/(2*z)
    def slab(l,r,f,h):
        corners=((l,f),(r,f),(r,h),(l,h))
        m.sweep([[(u,top,v) for u,v in corners],[(u,surface(v),v) for u,v in corners]],
                "plaster","earth")
    slab(-x,x,b,z)
    if damaged:
        slab(-x,a,-z,b)
        # Expose the ends of snapped palms beneath a torn strip of reed mat.
        for j in range(5):
            u=a+(x-a)*(.11+j*.184)
            m.pipe((u,y-.14,b+.09),(u,y-.168,b-.127-rng.random()*.31),.076,"log",cap="wood",n=7)
            m.block((a-.227,y+.067,b-.3*j),(.307,.153,.194),"brick" if j%2 else "crete",
                    rot=rotation(8,37*j,6))
    for side in (-1,1):
        end=a if side<0 else x
        start=b if side>0 and damaged else -z+.25
        # Worn coping over a continuous wall. Only the highest stones reach the nominal top.
        for front,l,r in ((True,-x,end),(False,start,z-.25)):
            def stone(lo,hi,h,depth,tile):
                p=((lo+hi)/2,y+h,side*(z-.125)) if front else (side*(x-.125),y+h,(lo+hi)/2)
                size=(hi-lo,depth,.25) if front else (.25,depth,hi-lo)
                m.block(p,size,tile)
            stone(l,r,.368,.788,"plaster")
            count=round((r-l)/1.23)
            for j in range(count):
                lo=l+(r-l)*j/count
                hi=l+(r-l)*(j+1)/count
                height=.098 if j==0 else rng.uniform(.065,.098)
                stone(lo,hi-.006,.762+height/2,height,"cream" if rng.random()>.24 else "lime")
        for i in range(11):
            u=(i-5)*(x-.276)/5
            if u+.071<end:
                m.pipe((u,top+.082,side*(z-.09)),(u,top+.076,side*(z+rng.uniform(.13,.249))),
                       .068,"log",cap="wood",n=7)
        # Split clay gargoyle through the foot of the parapet.
        u=-side*.39*x if side>0 else -.73*x
        v=side*(z+.142)
        m.block((u,y+.071,v),(.268,.123,.377),"brick")
        m.block((u,y+.126,v),(.164,.038,.382),"trim")
        for du in (-.112,.112):
            m.block((u+du,y+.169,v),(.049,.153,.378),"plaster")
    # Small high vents between the heads of the front windows.
    for i in (-1,0,1):
        if i*.24+.08<a:
            m.block((i*.24,top-.188,-z-.01),(.144,.171,.035),"vent")
    for i in range(16):
        u=rng.uniform(-x+.38,x-.38)
        v=rng.choice((-1,1))*(z-.241)
        if damaged and u>a-.15 and v<0:
            continue
        length=rng.uniform(.32,.97)
        w=rng.uniform(.035,.135)
        n=len(m.verts)
        for j in range(4):
            t=j/3
            d=v-(length*t if v>0 else -length*t)
            m.verts.extend((u+k*w*(1-.87*t)+.027*sin(i+j),surface(d)+.005,d) for k in (-1,1))
            if j:
                m.face((n,n+1,n+3,n+2)[::1 if v>0 else -1],"decking",
                       [(.43,.751),(.48,.751),(.48,.88),(.43,.88)])
                n+=2
    assert abs(max(v[1] for v in m.verts)-y-.86)<.0001
    if room:
        l,f,r,h,peak=room
        box(m,(l,y-.02,f),(r,peak-.12,h),"plaster")
        box(m,(l,peak-.12,f),(r,peak,h),"cream")
        door=(l+r)/2
        m.block((door,y+.814,f-.012),(.822,1.628,.038),"timber")
        m.block((door,y+1.648,f-.036),(1.041,.084,.116),"wood")
        for h0 in (.29,1.342):
            m.block((door-.27,y+h0,f-.048),(.354,.069,.044),"trim")
        m.pipe((door+.313,y+.821,f-.024),(door+.313,y+.821,f-.11),.052,"alloy",n=8)
        for i in (-1,1):
            m.block((r+.01,peak-.51,(f+h)/2+i*.181),(.035,.32,.261),"vent")
    if flue:
        u,v,peak=flue
        # The pipe comes out of the roof room, or beside it straight through the deck.
        base=room[-1] if room and room[0]<=u<=room[2] and room[1]<=v<=room[3] else y
        m.block((u,base+.049,v),(.442,.136,.439),"zinc",.033)
        m.lathe((u,base,v),(u,peak,v),[(0,.139),(.14,.139),(.16,.106),(.91,.106),
                (.92,.134),(1,.134),(1,.084),(.961,.084)],"steel",10,top="night")
        m.pipe((u,base+.302,v),(u,base+.354,v),.137,"rust",n=10)
    return y


def roof_shade(m,x,y,z,w,d,tile):
    """A low, guyed sunshade tied to four poles, with a slack centre."""
    for s in (-1,1):
        for t in (-1,1):
            u,v=x+s*w/2,z+t*d/2
            m.pipe((u,y-.022,v),(u,y+1.46+.154*t,v),.043,"log",n=6)
        m.bar((x-w/2,y+1.41+.154*s,z+s*d/2),(x+w/2,y+1.41+.154*s,z+s*d/2),.052,.067,"wood")
    canvas(m,[[(x+w*(j/10-.5),y+1.434+.154*(i/4-1)-.226*sin(i*pi/8)*(.61+.39*sin(j*pi/10))
                +.026*sin(3*j+i*.33),z+d*(i/8-.5)) for j in range(11)] for i in range(9)],tile)


def roof_tank(m,x,y,z):
    for s in (-1,1):
        for t in (-1,1):
            m.block((x+s*.457,y+.28,z+t*.457),(.068,.61,.068),"trim")
        m.bar((x-.457,y,z+s*.457),(x+.457,y+.561,z+s*.457),.043,.051,"rust")
    m.block((x,y+.584,z),(1.272,.084,1.272),"steel")
    m.lathe((x,y+.617,z),(x,y+1.694,z),[(0,.475),(.1,.593),(.87,.593),(.954,.43),(1,.277)],
            "trim",16,top="alloy")
    for j in range(3):
        h=y+.846+.249*j
        m.pipe((x,h,z),(x,h+.062,z),.62,"alloy",n=16)
    m.tube([(x+.51,y+.893,z),(x+.844,y+.893,z),(x+.899,y+.82,z),(x+.899,y-.026,z)],.036,"rust")


def dish(m,x,y,z):
    """Pressed steel reflector on a foot bolted through the roof."""
    m.block((x,y+.045,z),(.411,.116,.43),"crete",.04)
    m.pipe((x,y+.08,z),(x,y+.946,z),.042,"steel",n=7)
    m.bar((x,y+.34,z),(x+.22,y+.858,z-.1),.047,.045,"trim")
    m.lathe((x,y+.891,z),(x+.152,y+1.021,z-.106),
            [(0,.064),(.18,.226),(.51,.401),(.91,.531),(1,.534),(1,.509),
             (.61,.39),(.31,.222),(.16,.058)],"cream",18)
    m.bar((x+.357,y+.634,z-.253),(x+.681,y+1.157,z-.482),.035,.034,"steel")
    m.pipe((x+.681,y+1.157,z-.482),(x+.526,y+1.103,z-.373),.068,"trim",tip=.087,cap="bag",n=8)


def rebar(m,x,y,z):
    m.block((x,y+.554,z),(.349,1.123,.337),"crete",.036)
    for i in (-1,1):
        for j in (-1,1):
            m.pipe((x+i*.113,y+1.09,z+j*.104),(x+i*.158,y+1.857+.108*i-.163*j,z+j*.135),
                   .021,"rust",n=5)
    for h in (1.218,1.478):
        m.tube([(x+.137*i,y+h+.019*j,z+.121*j) for i,j in ((1,1),(-1,1),(-1,-1),(1,-1),(1,1))],
               .012,"steel",4)


def collectors(m,x,y,z):
    """Two glazed panels clamped to a tilted steel frame."""
    m.pipe((x-1.24,y+1.261,z+.776),(x+1.24,y+1.261,z+.776),.235,"cream",cap="zinc",n=14)
    for side in (-1,1):
        a=x+.98*side
        m.pipe((a-.029,y+1.261,z+.776),(a+.029,y+1.261,z+.776),.244,"trim",n=14)
    tilt=rotation(-21)
    def plate(u,h,v,w,t,d,tile):
        at=Vector((x,y+.73,z))+tilt@Vector((u,h,v))
        m.block(at,(w,t,d),tile,rot=tilt)
    for s in (-1,1):
        a=x+s*.98
        m.bar((a,y-.02,z-.67),(a,y+.943,z+.62),.058,.062,"steel")
        m.block((a,y+.46,z+.62),(.058,.954,.058),"alloy")
        m.block((a,y+.215,z-.62),(.058,.46,.058),"alloy")
        u=.629*s
        plate(u,0,0,1.236,.082,1.81,"zinc")
        plate(u,.043,0,1.158,.012,1.73,"glass")
        for j in range(-2,3):
            plate(u,.05,j*.287,1.16,.006,.012,"steel")
        for j in (-1,0,1):
            plate(u+j*.29,.052,0,.012,.008,1.73,"steel")


def wash_line(m):
    # The line hangs from the blind upper wall, above the rear lintels.
    def line(u):
        return 4.63-.24*(1-(u/2.32)**2)
    for s in (-1,1):
        m.pipe((2.32*s,4.63,2.83),(2.32*s,4.63,3.57),.037,"steel",n=6)
    m.tube([(u,line(u),3.48) for u in np.linspace(-2.32,2.32,13)],.013,"log",4)
    for x,w,drop,tile in [(-1.69,.81,.74,"rug"),(-.76,.74,1.12,"canvas"),
                          (.32,1.13,.83,"bag"),(1.51,.73,1.05,"fabric")]:
        rows=[]
        for i in range(6):
            u=x+w*(i/5-.5)
            ripple=.063*sin(5*i+x)
            rows.append([(u,line(u)+h,3.48+v) for h,v in
                         [(-.21,-.083),(.02,-.028),(.019,.025),(-.3,.061+ripple),
                          (-drop+.048*sin(i+x),.136+1.3*ripple)]])
        canvas(m,rows,tile)
        for u in (x-.39*w,x+.39*w):
            m.block((u,line(u),3.48),(.039,.152,.057),"wood",rot=rotation(12))


def sheaf(m,x,y,z,length,radius,turn,seed):
    """Cut reeds tied twice: every stalk shows, the waist is pulled in and both ends fray."""
    rng=Random(seed)
    a=radians(turn)
    along,across=(sin(a),cos(a)),(cos(a),-sin(a))
    def at(t,u,h):
        return x+along[0]*t+across[0]*u,y+h,z+along[1]*t+across[1]*u
    ties=(-.27*length,.24*length)
    # Heads lie heavier than butts, and the loose bundle flattens on the deck.
    for i in range(34):
        ring=(1 if i<21 else .62)*radius*rng.uniform(.88,1.06)
        t=i*2.39996
        u,h=cos(t)*1.13,sin(t)*.84
        thick=rng.uniform(.021,.037)
        def lie(place,spread):
            return at(place,ring*u*spread,max(thick*.7,radius*.86+ring*h*spread))
        ends=(-.5*length*rng.uniform(.86,1.05),.5*length*rng.uniform(.82,1.13))
        path=[lie(ends[0],rng.uniform(1.02,1.3)),lie(ties[0],.8),lie(ties[1],.8),
              lie(ends[1],rng.uniform(1.1,1.75))]
        for j,(b,c) in enumerate(zip(path,path[1:])):
            m.pipe(b,c,thick,("straw","straw","bag","wood")[i%4],thick*(.45 if j==2 else 1),n=4)
    for t in ties:
        m.pipe(at(t-.026,0,radius*.86),at(t+.026,0,radius*.86),radius*.93,"log",n=9)


def crop(m,x,y,z,w,d,turn,cloth,fruit,seed):
    """A pair of shallow woven drying trays on a creased cloth."""
    a=radians(turn)
    def at(u,h,v):
        return x+u*cos(a)+v*sin(a),y+h,z-u*sin(a)+v*cos(a)
    canvas(m,[[at((i/8-.5)*w+.05*sin(j*1.7+seed),.021+.016*sin(i*2.1+j*1.3+seed),(j/6-.5)*d+.045*sin(i*1.9+seed))
               for i in range(9)] for j in range(7)],cloth)
    for sign,radius in ((-1,.42),(1,.37)):
        cx,cz=sign*.239*w,sign*.118*d
        m.lathe(at(cx,.021,cz),at(cx,.143,cz),[(0,radius-.052),(.85,radius),(1,radius),
                (1,radius-.036),(.58,radius-.058)],"wood",20,top="bag",smooth=False)
        for i in range(19):
            t,k=i*2.4,(radius-.099)*((i+.5)/19)**.5
            m.bulb(at(cx+k*cos(t),.119,cz+k*sin(t)),(.057,.032,.052),
                   fruit if i%4 else "rust",5,3)


def cot(m,x,y,z,turn):
    """A rope bed carried up for the cool of the night, its bedding rolled against the sun."""
    q=rotation(0,turn)
    a=radians(turn)
    def at(u,h,v):
        return x+u*cos(a)+v*sin(a),y+h,z-u*sin(a)+v*cos(a)
    for u in (-.43,.43):
        m.pipe(at(u,.4,-.95),at(u,.4,.95),.038,"wood",n=6)
        for v in (-.93,.93):
            m.pipe(at(u,-.02,v),at(u,.49,v),.043,"log",n=6)
    for v in (-.93,.93):
        m.pipe(at(-.43,.4,v),at(.43,.4,v),.034,"wood",n=6)
    for i in range(11):
        m.block(at(0,.402,-.8+i*.16),(.84,.022,.104),"bag",rot=q)
    m.pipe(at(-.36,.52,-.7),at(.36,.52,-.7),.125,"rug",n=9)
    m.block(at(.03,.43,.21),(.74,.035,1.06),"cream",rot=rotation(0,turn+4))


def farm_roof(m,x,mill,style,damaged):
    y=salt_deck(m,x,2.85,TOP,(.95,-.35),damaged,(1.838,1.021,8.62))
    if damaged:
        return
    if mill and style==2:
        dish(m,-1.749,y,-1.225)
        for z in (-2.53,2.53):
            rebar(m,-2.74,y,z)
    elif style==2:
        # Thermosiphon collector carried by a pair of steel trestles.
        for a in (-1.864,.084):
            m.bar((a,y-.022,-1.72),(a,y+1.061,.18),.091,.084,"trim")
            m.block((a,y+.559,.18),(.091,1.152,.091),"trim")
        m.block((-.89,y+.603,-.754),(2.49,.13,2.156),"steel",rot=rotation(-29))
        for j in range(10):
            m.block((-1.933+j*.232,y+.678,-.788),(.208,.046,2.123),"glass",rot=rotation(-29))
        m.pipe((-2.226,y+1.343,.214),(.396,y+1.343,.214),.274,"zinc",cap="steel",n=16)
        for a in (-1.864,.084):
            m.pipe((a-.032,y+1.343,.214),(a+.032,y+1.343,.214),.284,"trim",n=12)
    elif mill and style==1:
        roof_shade(m,-.698,y,.06,3.212,3.93,"straw")
        for v,l,q,t in ((-.61,-1.52,.071,.09),(-.4,-1.31,.092,-.03),(.36,-1.47,.083,.13)):
            m.pipe((l,y+q,v),(l+2.31,y+q,v+t),q,"log",q*.77,cap="wood",n=7)
    elif mill:
        for j in range(3):
            a=-1.962+j*1.404
            for side in (-1,1):
                m.block((a,y+.238,side*1.316),(1.035,.516,.092),"steel")
            m.block((a,y+.546,0),(1.234,.135,2.908),"log")
            for i in range(11):
                m.block((a,y+.653,(i-5)*.254),(1.17,.059,.244),"wood",rot=rotation(-16))
    elif style==1:
        for v in (-1.41,.875):
            for u in (-2.08,.971):
                m.pipe((u,y-.027,v),(u,y+1.345,v),.047,"log",n=7)
            m.bar((-2.17,y+1.276,v),(1.052,y+1.276,v),.067,.075,"wood")
        for i,tile in enumerate(("bag","bag","straw")):
            canvas(m,[[(-2+.961*i+.852*j/5,y+1.323-.263*sin(pi*k/10)+.023*cos(j*3+k*.26),
                        -1.41+.2285*k) for j in range(6)] for k in range(11)],tile)
    else:
        from landmarks import jar
        roof_tank(m,-1.44,y,1.07)
        m.block((.144,y+.019,-.978),(2.419,.052,1.369),"rug",rot=rotation(y=-8))
        for i in range(3):
            jar(m,1.753,y-.02,-1.332+i*.537,.62-.073*i,"rust" if i!=1 else "cream")


def barn(salt=False):
    m = Building("SaltBarn",BAZAAR) if salt else Building("Barn")
    shell = Shell(7.8, 6.74, .12, 3.4285, "plaster" if salt else "brick", ((-3.9, -.5025, -3.37), (3.9, 3.4285, 3.37)),
                  base=-.45, plinth=.06, height=5.3)
    cross = [("v", .5, "wood"), ("h", .5, "wood")]
    for z in (-1.6, 1.6):
        for side in ("left", "right"):
            shell.window(side, z, .9, 1.3, 2.4, "wood", cross)
    for x in (-2.4, 0, 2.4):
        shell.window("back", x, .9, 1.3, 2.4, "wood", cross)
    door = 2.2
    shell.door("front", 0, door, 2.7)
    damage = Damage(blasts=[("left", 0, 1.5, 1.3, 1.1), ("right", 1, .75, 1, .6), ("back", 1.2, 1, .9, .9)],
                    broken={"front": [(2.5, 3.2, 2.6), (3.2, 3.9, 1.7)],
                            "right": [(-3.15, -2.2, 1.7), (-2.2, -1, 2.55), (-1, -.2, 3)]},
                    blown=frozenset(), debris=("brick", "plank", "log", "crete"))
    edge = 1.6  # the front slope is torn off beyond x = edge, over the broken corner

    def trim(part, damage):
        for x, z in [(x, -1) for x in (-3, -door/2-.07, door/2+.07, 3)] + [(x, 1) for x in (-3, -1.8, -.6, .6, 1.8, 3)]:
            top = min(3.3745, shell.height("front" if z < 0 else "back", x, damage)-.05)
            box(part, (x-.07, -.0525, z*3.3065), (x+.07, top, z*3.4975), "cream" if salt else "log")
        for s in (-1, 1):
            box(part, (s*1.26, .02, -3.47), (s*2.36, 2.84, -3.37), "plank")
            part.bar((s*1.34, .2, -3.5), (s*2.28, 2.66, -3.5), .151, .06, "wood")
        if salt:
            # A kiln delivery is stacked against the rear, below the window sills.
            for row in range(5):
                for i in range(8-row//3):
                    part.block((-3.458+.614*i+row%2*.189,.094+.185*row,3.546),
                               (.598,.18,.312),"brick" if (i+row)%5 else "plaster",.019)
        else:
            for i in range(5):
                part.pipe((-3.5+i*.922, .478, 3.99), (-3.5+i*.922, .478, 5.22), .468, "straw", n=12)

    def roof(part,style=0):
        if salt:
            y=salt_deck(part,3.9,3.37,3.4285,(1.6,0),False)
            if style==0:
                roof_shade(part,-1.087,y,.827,4.318,3.092,"rug")
                cot(part,2.41,y-.012,.93,24)
            elif style==1:
                collectors(part,1.94,y,1.83)
                # Three bundles of cut reed, dropped where they came up the ladder.
                for u,v,length,girth,turn,seed in ((-1.43,.36,2.83,.247,9,3),(-.62,.12,2.55,.221,-6,11),(1.71,-1.02,2.34,.232,71,23)):
                    sheaf(part,u,y-.012,v,length,girth,turn,seed)
            else:
                roof_tank(part,-2.57,y-.08,-1.86)
                # The harvest dries on whatever cloth the house can spare.
                crop(part,-1.92,y-.012,.71,2.61,1.93,7,"canvas","red",5)
                crop(part,.93,y-.012,1.16,2.17,1.57,-11,"rug","straw",8)
                for u,v,t in ((-.31,-1.23,.29),(.39,-1.42,.24)):
                    part.lathe((u,y-.02,v),(u,y+t,v),[(0,.19),(.7,.29),(1,.31)],"straw",12,top="red")
            return
        for s in (-1, 1):
            part.block((0, 4.149, s*1.781), (8.35, .191, 4.036), barn_cover, rot=rotation(25,180 if s<0 else 0))
            if style!=2:
                for i in range(-3,4):
                    part.block((i*1.045,4.243,s*1.825),(.044,.042,4.04),"zinc",rot=rotation(25*s))
        if style==0:
            ventilator(part)
        elif style==1:
            # Long raised monitor with a row of small lights under each eave.
            part.block((0,5.091,0),(5.92,.89,1.33),"timber")
            for s in (-1,1):
                for j in range(-4,5):
                    part.block((j*.619,5.214,s*.667),(.55,.424,.044),"glass")
                part.block((0,5.641,s*.42),(6.26,.128,.931),"roof",rot=rotation(17*s))
        else:
            for j in range(-11,12):
                part.pipe((j*.36-.18,5.115,0),(j*.36+.18,5.115,0),.161,"clay",.128,n=8)
        part.hull([(3.31,7.75,6.63,0,0,0),(4.87,7.75,.08,0,0,0)],"wood")
        part.block((0, 4.94, 0), (8.47, .147, .265), "trim")
        for sx in (-1, 1):
            for sz in (-1, 1):
                part.bar((sx*4.2, 5.0, 0), (sx*4.2, 3.32, sz*3.62), .05, .22, "wood")

    def ventilator(part):
        # Timber loft ventilator and a folded, four-sided cap on the ridge.
        part.block((0,5.19,0),(1.02,.92,.93),"night")
        for s in (-1,1):
            for z in (-.47,.47):
                part.block((s*.51,5.19,z),(.095,.96,.095),"wood")
            for i in range(4):
                y=5.12+i*.14
                part.block((0,y,s*.5),(.98,.056,.12),"plank",rot=rotation(23*s))
                part.block((s*.545,y,0),(.12,.056,.91),"plank",rot=rotation(0,0,-23*s))
        part.hull([(5.68,1.45,1.35,0,0,0),(6.13,.14,.14,0,0,0)],"zinc")
        part.pipe((0,6.12,0),(0,6.36,0),.056,"steel",tip=.017,n=6)

    def ruin(part):
        if salt:
            salt_deck(part,3.9,3.37,3.4285,(1.6,0),True)
            return
        for j in range(12):
            half, y = (6.523-.53*j)/2, 3.387+.119*j
            box(part, (-3.855, y-.0635, -half), (-3.635, y+.0635, half), "wood")
            box(part, (3.635, y-.0635, max(-half, -.2)), (3.855, y+.0635, half), "wood")
        part.block((0, 4.149, 1.781), (8.35, .191, 4.036), barn_cover, rot=rotation(25))
        part.block(((edge-4.175)/2, 4.149, -1.781), (edge+4.175, .191, 4.036), barn_cover, rot=rotation(-25))
        part.block(((edge-4.235)/2, 4.94, 0), (edge+4.235, .147, .265), "trim")
        box(part, (-3.855, 4.72, -.07), (3.855, 4.88, .07), "log")
        tilt = tan(radians(25))

        def under(z):
            return 4.149+(z+1.781)*tilt-.105-.07
        for x, low in ((1.9, -3.25), (2.3, -3.25), (3.4, -1.6)):
            part.bar((x, under(low), low), (x, under(-.06), -.06), .08, .14, "wood")
        part.bar((3.75, under(-.06), -.06), (3.3, .25, -2.7), .08, .14, "wood")
        part.block((2.8, 4.0, -.95), (.7, .191, 2.4), "roof", rot=rotation(-45))
        part.block((4.6, .14, -4.3), (1.6, .05, 1.2), "roof", rot=rotation(8, 32, -6))
        part.block((3.3, .3, -4.6), (1.3, .05, .9), "roof", rot=rotation(-12, -24, 15))

    shell.open_sashes=salt
    if not salt:
        shell.eaves = [(side, 3.3, .25, 4.1) for side in ("front", "back")]
    barn_cover="roof"
    shell.assemble(m, trim, roof, ruin, damage,
                   [("left", 0), ("right", 0), ("back", 1.2), ("front", -2.65), ("front", 2.65)], seed=47)
    shell.door_frame(m.detail)
    barn_tools(m.detail)
    if salt:
        shell.walls["left"].patch(m.detail,-.2,.76,1.81,1.24)
        shell.walls["right"].patch(m.detail,1.48,.79,2.45,.84,"cream")
    for s in (-1,1):
        # A sheltered hay rack and a braced loft door mark working barns.
        m.detail.block((s*3.43,1.68,-3.413),(.67,.86,.112),"night")
        for j in range(6):
            m.detail.block((s*3.43,1.327+j*.142,-3.491),(.714,.056,.129),
                           "wood",rot=rotation(-21))
        for y in (.62,2.97):
            m.detail.block((s*3.379,y,-3.41),(.972,.096,.13),"timber")
    for style,barn_cover in enumerate(("zinc","clay"),1):
        roof(m.joint(f"Style{style}_Roof",ORIGIN),style)
        ruin(m.joint(f"Style{style}_RoofDamaged",ORIGIN))
        front=m.joint(f"Style{style}_Facade",ORIGIN)
        if salt:
            from landmarks import shade
            if style==1:
                shade(front,0,3.387,-3.37,5.86,1.16,"fabric",.196)
                for s in (-1,1):
                    front.bar((s*2.82,2.26,-3.41),(s*2.82,3.19,-4.53),.083,.089,"log")
            else:
                # Woven mats leaned between the side windows under a reed lean-to.
                for i,tile in enumerate(("straw","rug")):
                    z=-.41+.86*i
                    front.block((-4.14,.746,z),(.058,1.61,.8),tile,rot=rotation(0,0,-14))
                    for h in (-.56,.53):
                        front.block((-4.178+.249*h,.746+h,z),(.039,.054,.805),"log",rot=rotation(0,0,-14))
                for z in (-.94,.94):
                    front.bar((-3.88,1.62,z),(-5.14,2.16,z),.064,.066,"wood")
                    front.bar((-3.88,2.51,z),(-5.17,2.16,z),.069,.067,"log")
                canvas(front,[[(-3.886-.165*i,2.55-.046*i-.122*sin(i*pi/8)+.022*cos(j*3+i*.4),
                                 (j-6)*.174) for j in range(13)] for i in range(9)],"straw")
                # Split masonry at the loading end has been buttressed and strapped.
                for s in (-1,1):
                    x=s*3.816
                    front.hull([(-.12,.449,.65,.036,x,-3.484),(2.98,.307,.303,.026,x,-3.376)],"cream")
                    for h in (.41,1.21,2.65):
                        front.block((x,h,-3.48+.037*h),(.459-.043*h,.078,.68-.11*h),"rust")
            continue
        for side in (-1,1):
            if style==1:
                # Mill-yard barn: track hood and full-height external braces.
                front.block((side*1.44,3.29,-3.76),(2.88,.093,.871),"roof",rot=rotation(-12))
                front.bar((side*2.56,2.45,-3.41),(side*2.56,3.17,-4.05),.085,.078,"log")
                for z in (-2.91,-.67,.67,2.91):
                    front.block((side*3.933,1.68,z),(.141,3.36,.187),"timber")
            else:
                # Tile-roofed barns have pale brick piers and a stepped plinth.
                for x in (-3.8,3.8):
                    front.block((x,1.68,side*3.344),(.342,3.44,.382),"plaster")
                    front.block((x,.26,side*3.344),(.457,.61,.448),"crete")
                front.block((side*3.929,.38,0),(.094,.62,6.68),"plaster")
    rural(m,shell,door,salt)
    return m


def house(mill,salt=False):
    """A farmhouse or mill soldiers can enter. Ridge runs along X; the door is on the -Z front."""
    name="Mill" if mill else "Farm"
    m = Building("Salt"+name,BAZAAR) if salt else Building(name)
    width = 6.2 if mill else 5.69
    dormers = (-1.42, 1.42)
    x = width/2
    workshop=mill and not salt
    wall, cover, rib = ("brick", "roof", "trim") if mill else ("plaster", "clay", "rust")
    if salt:
        wall="plaster" if mill else "cream"
    door = 1.3 if mill else 1.1
    shell = Shell(width, 5.7, .46, 3.095, wall, ((-x, -.355, -2.85), (x, 3.095, 2.85)), height=7.9)
    rise = TOP-3.095  # everything from the eaves up sits on the upper storey
    shell.storey = (3.095, UPPER, TOP)
    sash = [("h", .5, "wood")]
    frame="log" if salt else "web"
    if workshop:
        shell.beam="crete"
        frame="alloy"
        sash=[("h",.34,"steel"),("h",.68,"steel"),("v",.5,"steel")]
    for s in (-1, 1):
        for z in (-1.604, 0, 1.604):
            shell.window("right" if s > 0 else "left", z, .98, 1.203, 2.523, frame, sash)
        shell.window("front", 1.947*s, .94, 1.26, 2.48, frame if workshop else "wood",
                     sash if workshop else [("v", .5, "wood")])
        shell.window("back", 1.5*s, .98, 1.203, 2.523, frame, sash)
    for side, s in UPPER_WINDOWS:
        shell.window(side, s, .9, UPPER+.9, UPPER+2.1, frame if workshop or side != "front" else "wood", sash)
    head = shell.door("front", 0, door, 1.96)
    # Keep the porch inside the flanking awnings, with its lowest edge at the door head.
    canopy, lip = door+1.1, .072
    fascia = head+lip/2
    # The mill's stock fills the back, so its third blast hole is in the -X wall instead.
    third = ("left", -.8, .85, .95, .6) if mill else ("back", 0, 1.75, 1.2, 1)
    damage = Damage(blasts=[("front", -1.75, .86, 1, .62), ("right", .8, .8, .95, .6), third, ("left", 0, 4.5, 1, .8)],
                    broken={"front": [(1.55, 2, 2.75), (2, x, 1.8)],
                            "right": [(-2.63, -1.7, 1.8), (-1.7, -.95, 2.4), (-.95, -.35, 2.8)]},
                    blown={("front", 1.947), ("right", -1.604)}, debris=("crete", wall, "brick", "alloy" if workshop else "plank"))
    edge = .95  # the front slope is torn off beyond x = edge, over the broken corner

    def eaves(part, damage):
        wrecked = damage is not INTACT
        fascia_tile="alloy" if mill else "log"
        box(part, (-x-.219, 2.904+rise, -2.99), (1.5 if wrecked else x+.219, 3.056+rise, -2.85), fascia_tile)
        box(part, (-x-.219, 2.904+rise, 2.85), (x+.219, 3.056+rise, 2.99), fascia_tile)
        # Exposed joist tails support the projecting eaves, ending at the break.
        for s in (-1,1):
            for i in range(-4,5):
                at=i*(x-.31)/4
                if wrecked and s<0 and at>edge:
                    continue
                part.block((at,3.04+rise,s*2.955),(.112,.132,.41),"steel" if mill else "wood",rot=rotation(s*24))

    def trim(part, damage):
        wrecked = damage is not INTACT
        if wrecked:
            part.bar((1.75, .1, -3.35), (3.4, .34, -4.15), .152, .14, "alloy" if workshop else "log")
        for s in (-1, 1):
            box(part, (1.947*s-.6055, 1.124, -3.0905), (1.947*s+.6055, 1.26, -2.8), "crete")
            if mill:
                box(part, (s*door/2, shell.floor, -2.91), (s*1.33, head, -2.85), "cargo" if workshop else "plank")
            else:
                box(part, (s*door/2, shell.floor, -2.89), (s*(door/2+.08), head, -2.85), "plank")
                box(part, (s*.57, .47, -2.63), (s*1.1, 2.38, -2.58), "plank")
        if mill:
            box(part, (-1.4, head, -2.95), (1.4, head+.06, -2.85), "steel")
            if salt:
                if wrecked:
                    for u in (-1.64,1.64):
                        part.block((u,.013,3.66),(.16,.085,1.27),"wood")
                for i in range(9):
                    y, z = .214+(i//4)*.34, 3.16+(i % 4)*.338
                    part.pipe((-2.12,y,z),(1.99+.042*i,y,z),.181,"log",cap="wood",n=9)
            else:
                pipe_bundle(part)
        else:
            box(part, (-door/2-.08, head, -2.89), (door/2+.08, head+.08, -2.85), "plank")
        part.block((0, fascia+.11, -3.1), (canopy, .097, .81), "alloy", rot=rotation(-12))
        box(part, (-door/2-.2, -.05, -3.33), (door/2+.2, .23, -2.93), "crete")

    def slopes(part, keep):
        """Both roof planes and their ribs; the front plane only up to x = keep."""
        # Keep the folded ridge and rolled eaves of the first alternate workshop roof.
        part.block((0, 3.69, 1.54), (width+.62, .19, 3.473), cover, rot=rotation(24))
        part.block(((keep-x-.31)/2, 3.69, -1.54), (keep+x+.31, .19, 3.473), cover, rot=rotation(24,180))
        if cover=="clay" or mill and style==1:
            count=round((keep+x+.31)/.395)
            step=(keep+x+.31)/count
            for i in range(count):
                start=-x-.31+i*step
                part.pipe((start,4.48,0),(start+step,4.48,0),.158,cover,tip=.131,n=9)
            return
        part.pipe((-x-.32,4.466,0),(keep,4.466,0),.136,"zinc",n=8)
        for i in range(-6,7):
            for s in (-1, 1) if i*width/12 < keep-.06 else (1,):
                part.block((i*width/12, 3.789, s*1.54), (.044, .04, 3.49), rib, rot=rotation(s*24))

    def lifted(build):
        def lift(part):
            k = len(part.verts)
            build(part)
            for v in part.verts[k:]:
                v.y += rise
        return lift

    @lifted
    def roof(part):
        part.hull([(3.06,width-.008,5.58,0,0,0),(4.34,width-.008,.06,0,0,0)],wall)
        slopes(part, x+.31)
        if cover=="clay" or mill and style==1:
            # Overlapping courses with open, projecting barrel ends at the eaves.
            for side in (-1,1):
                for j in range(1,10):
                    d=.343*j
                    part.block((0,4.497-d*.445,side*d),(width+.63,.055,.098),cover,rot=rotation(24*side))
                for i in range(-10,11):
                    a=i*(width+.39)/20
                    part.pipe((a,3.18,side*2.94),(a,3.042,side*3.25),.082,cover,tip=.093,
                              cap="vent" if mill else "timber",n=7)
        if style==1:
            # Deep dormers with inset sashes and overhanging gable caps.
            for cx in dormers:
                casing="alloy" if mill else "wood"
                part.block((cx,3.964,-1.69),(1.264,1.027,1.18),"zinc" if mill else "plaster")
                part.hull([(4.47,1.264,1.18,0,cx,-1.69),(4.85,.04,1.18,0,cx,-1.69)],casing)
                part.block((cx,4.065,-2.289),(.885,.648,.048),"glass")
                part.block((cx,4.065,-2.33),(.065,.678,.054),casing)
                for s in (-1,1):
                    if mill:
                        part.block((cx+s*.354,4.66,-1.736),(.85,.103,1.534),"roof",rot=rotation(0,0,-s*31))
                    part.block((cx,4.065+s*.335,-2.329),(.992,.066,.107),casing)
        elif style==2:
            for cx in (-1.37,.14):
                part.block((cx,3.813,-1.578),(1.422,.16,1.91),"alloy",rot=rotation(-24))
                for i in range(4):
                    part.block((cx,4.174-.175*i,-1.024-.393*i),(1.31,.066,.4),"glass",rot=rotation(-24))
        elif mill:
            # A raised glazed strip brings daylight into the upper workshop.
            for i in range(3):
                bx=-2.04+i*1.13
                part.block((bx,3.91,-1.42),(1.12,.17,1.54),"steel",rot=rotation(-24))
                part.block((bx,4.002,-1.46),(.98,.037,1.39),"glass",rot=rotation(-24))
                part.block((bx,4.025,-1.47),(.05,.043,1.4),"zinc",rot=rotation(-24))
        # Flashing on the actual back pitch, and a dark bore inside each pot.
        part.block((1.838,4.034,1.02),(.95,.075,1.06),"zinc",rot=rotation(24))
        part.block((1.838, 4.601, 1.021), (.622, 1.97, .625), "brick")
        for at in (5.268,5.454):
            part.block((1.838,at,1.021),(.69,.086,.692),"brick")
        part.block((1.838, 5.597, 1.021), (.732, .202, .754), "crete")
        for dx in (-.14, .14):
            part.lathe((1.838+dx,5.69,1.021),(1.838+dx,5.965,1.021),
                       [(0,.123),(.24,.097),(.82,.086),(.84,.112),(1,.112),(1,.071),(.62,.071)],
                       "clay",10,top="night",smooth=False)
        for sx in (-1, 1):
            part.block((sx*x,3.686,0),(.064,.632,.752),"night")
            for j in range(5):
                part.block((sx*(x+.047),3.421+j*.132,0),(.132,.048,.789),
                           "steel" if mill else "timber",rot=rotation(0,0,-sx*28))
            for sz in (-1, 1):
                part.bar((sx*(x+.33), 4.44, 0), (sx*(x+.33), 3.0, sz*3.18), .05, .2, "alloy" if mill else "timber")

    @lifted
    def ruin(part):
        # Hollow gable ends; the +X one lost its front half with the corner below it.
        for j in range(10):
            half, y = (5.519-.523*j)/2, 3.104+.119*j
            box(part, (-x+.004, y-.064, -half), (-x+.224, y+.064, half), wall)
            box(part, (x-.224, y-.064, max(-half, -.3)), (x-.004, y+.064, half), wall)
        slopes(part, edge)
        box(part, (-x+.004, 4.1, -.07), (x-.004, 4.26, .07), "alloy" if mill else "log")
        tilt = tan(radians(24))

        def under(z):
            return 3.69+(z+1.54)*tilt-.104-.07
        for rx, low in ((.9, -2.74), (1.45, -2.74), (2.55, -.8)):
            part.bar((rx, under(low), low), (rx, under(-.05), -.05), .08, .14, "steel" if mill else "wood")
        part.bar((2.55, under(-.8), -.8), (2.2, .52, -2.25), .08, .14, "steel" if mill else "wood")
        part.block((2.0, 3.68, -.75), (.7, .19, 2), cover, rot=rotation(-44))
        part.block((1.838, 4.03, 1.021), (.622, .83, .625), "brick")
        part.block((1.74, 4.57, .96), (.36, .25, .44), "brick", rot=rotation(0, 0, 9))
        part.block((1.0, 3.68, 2.05), (.732, .202, .754), "crete", rot=rotation(24, 25, 0), top="night")
        part.block((3.55, .16-rise, -3.75), (1.5, .05, 1.1), cover, rot=rotation(9, 30, -7))
        part.block((2.5, .3-rise, -4.2), (1.2, .05, .9), cover, rot=rotation(-14, -20, 18))

    shell.open_sashes=salt
    shell.shutters = not mill and not salt
    if salt:
        def roof(part):
            farm_roof(part,x,mill,style,False)
        def ruin(part):
            farm_roof(part,x,mill,style,True)
    else:
        shell.upper_trim = eaves
        shell.eaves = [(side, 3.0+rise, .27, x+.25) for side in ("front", "back")]
    style=0
    shores = [(side, z) for side in ("left", "right") for z in (-.802, .802)] + ([] if mill else [("back", 0)])
    shell.assemble(m, trim, roof, ruin, damage, shores, seed=43 if mill else 41)
    if salt:
        shell.walls["front"].patch(m.detail,-2.76 if mill else -1.067,1.16,.62,1.27)
        shell.walls["left"].patch(m.detail,.688,.809,1.81,.68,"cream" if mill else "plaster")
        if mill: shell.walls["back"].patch(m.upper_detail,1.68,4.517,1.949,1.644)
        # A line sags between the insulators, above the upper window heads.
        for a in (1-x,0,x-.36):
            m.upper_detail.pipe((a,5.568,-2.85),(a,5.568,-3.095),.043,"cream",n=7)
        for a in (1-x,x-.36):
            m.upper_detail.tube([(a*j/9,5.567-.163*sin(pi*j/9),-3.055) for j in range(10)],.018,"trim",5)
    for s in (-1,1):
        # The canopy returns to the jambs. Keep both braces outside the doorway.
        at=s*(canopy/2-.12)
        m.detail.bar((at,fascia-.338,-2.875),(at,fascia+.028,-3.357),.062,.067,"alloy")
        m.detail.block((at,fascia-.204,-2.886),(.077,.49,.072),"trim")
    m.detail.block((0,fascia,-3.491),(canopy+.048,lip,.071),"rust")
    covers=("roof","roof" if mill else "zinc")
    for style,cover in enumerate(covers,1):
        intact = m.joint(f"Style{style}_Roof",ORIGIN)
        damaged = m.joint(f"Style{style}_RoofDamaged",ORIGIN)
        roof(intact)
        ruin(damaged)
        if style==1 and not mill and not salt:
            # The library seats on the lifted pitch. Only the left footing survives the tear.
            cap = dormer_piece(intact,"Crown","Gutter","Stiles","Apron")
            foot = dormer_piece(damaged,"Fold","Sole")
            if any(dormers[0]+v[0]>edge for v in foot.verts):
                raise ValueError("Dormer footing extends beyond the torn roof")
            for cx in dormers:
                intact.fit(cap,(cx,6.12,-2.28),(1,1,1))
            damaged.fit(foot,(dormers[0],6.12,-2.28),(1,1,1))
        front=m.joint(f"Style{style}_Facade",ORIGIN)
        if salt:
            from landmarks import shade
            if style==1 and mill:
                # Leave the hoist beam and its sheave in the open.
                for s in (-1,1):
                    a=s*1.967
                    front.block((a,2.828,-3.55),(2.048,.094,1.45),"zinc",rot=rotation(-13))
                    for t in (-.884,.884):
                        front.bar((a+t,2.384,-2.86),(a+t,2.635,-4.16),.059,.069,"steel")
            elif style==1:
                wash_line(front)
                shade(front,0,3.09,-2.856,2*x-.23,1.46,"fabric",.232)
                for s in (-1,1):
                    front.pipe((s*(x-.211),-.05,-4.303),(s*(x-.211),2.871,-4.303),.059,"log",n=7)
                    front.bar((s*(x-.211),2.834,-4.29),(s*(x-.211),3.047,-2.864),.076,.097,"wood")
            else:
                if not mill:
                    shell.walls["back"].patch(front,1.68,4.517,1.949,1.644)
                    packing_bench(front,front)
                for s in (-1,1):
                    a=s*1.947
                    front.block((a,2.704,-3.275),(1.53,.078,.906),"plank",rot=rotation(-14))
                    for i in range(6):
                        u=a+(i-2.5)*.262
                        front.bar((u,2.774,-2.89),(u,2.548,-3.753),.068,.066,"log")
                    front.pipe((a-.72,2.582,-3.701),(a+.72,2.582,-3.701),.087,"fabric" if mill else "red",n=7)
        elif mill:
            for s in (-1,1):
                front.block((s*(x-.079),1.53,-2.91),(.199,3.06,.201),"crete")
                front.bar((s*(x-.079),2.73,-2.97),(s*(x-.66),3.017,-2.97),.095,.095,"alloy")
            front.block((0,3.026,-2.953),(width,.115,.184),"alloy")
            front.block((2.05,.442,-3.385),(1.062,.882,.708),"crate",.042)
            for sx in (1.69,2.42):
                front.block((sx,.45,-3.385),(.056,.917,.727),"steel")
        elif style==1:
            # Exposed beams stop at the storey cut and frame the existing windows.
            for s in (-1,1):
                front.block((0,3.014,s*2.919),(width+.1,.138,.169),"log")
                front.block((s*(x+.047),3.014,0),(.147,.138,5.93),"log")
                for dx in (1.199,x-.156):
                    front.block((s*dx,1.737,-2.944),(.128,2.578,.117),"log")
                for z in (-2.594,-.802,.802,2.594):
                    front.block((s*(x+.066),1.737,z),(.154,2.578,.134),"timber")
                front.bar((s*1.19,.476,-2.933),(s*2.593,1.043,-2.933),.103,.101,"log")
        else:
            # A pair of faded canvas sunshades marks the orchard cottages.
            for s in (-1,1):
                for j in range(9):
                    dx=1.947*s+(j-4)*.178
                    cloth="cream" if j%2 else "red"
                    front.block((dx,2.528,-3.23),(.178,.048,.874),cloth,rot=rotation(-19))
                    front.block((dx,2.301,-3.632),(.178,.181,.039),cloth)
                for j in (-1,1):
                    dx=s*1.947+j*.721
                    front.bar((dx,2.054,-2.946),(dx,2.377,-3.611),.043,.047,"steel")
    if mill:
        stock=lumber if salt else foundry_stock
        stock(m.detail,m.joint("Yard_Detail",ORIGIN))
        separator(m.upper_detail)
        if workshop:
            # Louvered make-up air intake opposite the cyclone.
            m.upper_detail.block((-.94,4.61,2.907),(1.67,.912,.147),"alloy")
            m.upper_detail.block((-.94,4.61,2.984),(1.55,.79,.032),"vent")
            for i in range(6):
                m.upper_detail.block((-.94,4.28+i*.127,3.035),(1.514,.055,.153),"zinc",rot=rotation(26))
            # Folded edges on the sliding steel shutters and a riveted lintel.
            for s in (-1,1):
                for dx in (.687,1.294):
                    m.detail.block((s*dx,1.44,-2.926),(.064,1.96,.044),"alloy")
                for h in (.59,1.86,2.32):
                    m.detail.block((s*.99,h,-2.933),(.623,.062,.047),"steel")
                m.detail.block((s*.755,1.31,-2.961),(.038,.23,.076),"rust")
                m.upper_detail.block((s*1.60,5.471,-2.891),(1.26,.164,.158),"crete")
            m.detail.block((0,2.847,-3.516),(.232,.047,1.426),"rust")
            m.detail.block((0,3.041,-3.516),(.232,.047,1.426),"steel")
        # Hoist beam, braced to the masonry, with a double sheave above the entrance.
        m.detail.block((0,2.947,-3.516),(.159,.158,1.426),"log" if salt else "alloy")
        for s in (-1,1):
            m.detail.bar((s*.739,2.741,-2.888),(0,2.947,-3.87),.103,.091,"timber" if salt else "steel")
        m.detail.pipe((-.096,2.772,-4.063),(.096,2.772,-4.063),.152,"alloy",cap="steel",n=10)
        m.detail.tube([(-.042,2.937,-4.068),(-.042,2.68,-4.068),
                       (0,2.586,-4.068),(.042,2.68,-4.068),(.042,2.937,-4.068)],.019,"straw")
    else:
        farm_front(m.detail,m.joint("Yard_Detail",ORIGIN))
    if not mill and not salt:
        for s in (-1,1):
            for j in range(8):
                # Alternating long and short corner stones, stopping at the floor cut.
                w=.29 if j%2 else .442
                for side in (-1,1):
                    m.detail.block((s*(x-w*.5+.035),.63+j*.315,side*2.861),
                                   (w,.284,.068),"cream",.015)
                    m.detail.block((s*(x+.011),.63+j*.315,side*(2.89-(.73-w)*.5)),
                                   (.064,.284,.73-w),"cream",.015)
    rural(m,shell,door,salt)
    return m


def models():
    for mill in (False,True):
        original=house(mill)
        yield from house(mill,salt=True).sharing_plan(original)
        if not mill:
            yield rime.winter(original)
    hangar=shed()
    yield hangar
    yield rime.winter(hangar)
    for create in (crossarm, tank, rail, bridge):
        yield create()
    original=barn()
    yield from barn(salt=True).sharing_plan(original)
    yield landing()
