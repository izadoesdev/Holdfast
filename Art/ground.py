"""Alder reach. Generate the walkable surface, relief, road paint and chart together."""
import json
import sys
from math import cos, sin, pi, hypot, radians
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import CubicSpline

if sys.flags.isolated:
    sys.path.append(str(Path(__file__).resolve().parent))

from paint import image, noise, rgb

OUT = Path(__file__).resolve().parents[1]/"Assets"/"Resources"/"Field"
W, H = 320, 256
HOME = (40,104)
SITES = [(113,182),(161,128),(232,80)]
BRIDGES = [43,108,192]
ROADS = [
    (5.6,[(-40,94),(0,94),(25,94),(41,94),(58,107),(66,108),(80,108),(108,106),
          (131,111),(158,123),(180,125),(212,106),(236,92),(266,90),(356,75)]),
    (4.3,[(35,94),(32,113),(39,129),(42,163),(45,190),(61,192),(89,192),(118,190),
          (144,177),(174,175),(204,183),(235,158),(271,159),(310,143),(360,140)]),
    (4.2,[(19,-65),(23,18),(36,41),(54,43),(83,43),(119,45),(136,70),(139,104),
          (149,133),(132,162),(127,184),(128,219),(133,332)]),
    (4.1,[(240,-65),(242,33),(240,68),(238,90),(250,126),(246,145),(240,165),(232,222),(194,330)]),
    (3.8,[(-50,195),(20,184),(45,190),(55,230),(51,310)]),
    (3.3,[(186,55),(211,73),(232,74),(244,78),(257,96)]),
    (3.2,[(79,108),(105,116),(109,144),(98,171),(106,190),(104,227)]),
    (3.2,[(36,90),(30,73),(32,53),(43,43)]),
    (3.1,[(125,180),(138,193),(166,203),(182,229),(222,252)]),
    (2.5,[(39,94),(48,99),(46,107),(40,116),(32,115)]),
    (2.2,[(48,100),(56,100),(63,106)]),
    (2.0,[(43,112),(53,121),(54,145)]),
    (2.5,[(203,183),(214,159),(209,130),(212,106)]),
    (2.8,[(279,160),(288,194),(320,204),(354,228)]),
]

# Centre, dimensions, bearing, crop. The old orchard, fallow strips and
# harvested fields have different furrow spacing as well as different colour.
FIELDS = [
    (11,115,39,29,-8,1),(12,75,30,26,-10,3),(40,71,26,30,7,0),
    (52,140,19,26,6,1),(24,151,27,37,-6,0),(29,170,25,13,-8,2),
    (97,89,25,19,11,3),(123,81,19,38,7,1),(118,139,13,34,1,0),
    (153,60,25,51,-6,2),(184,82,34,43,19,0),(184,150,32,32,3,1),
    (160,149,16,29,6,3),(116,210,14,29,-5,2),(150,222,21,34,8,1),
    (222,125,15,39,12,2),(263,114,15,36,13,1),(302,108,40,41,9,3),
    (263,212,32,44,-6,0),(209,195,32,12,-9,2),(130,28,68,15,1,0),
    (200,23,36,47,5,3),(99,17,37,29,10,2),(109,65,27,15,6,0),
    (301,178,29,43,9,1),(185,189,31,18,3,3),(18,221,41,42,6,1)
]

def river(z):
    middle = 66+10*np.sin((z-94)/21)+4.1*np.sin((z-107)/9)+.054*(z-100)
    radius = 6.53+1.93*np.sin(z/18)+.73*np.sin(z/4.19)+.27*np.cos(z*1.34)
    for crossing in BRIDGES:
        blend = np.clip(1-(np.abs(z-crossing)-3)/9,0,1)
        center = 66+10*sin((crossing-94)/21)+4.1*sin((crossing-107)/9)+.054*(crossing-100)
        middle += (center-middle)*blend
        radius += (6.3-radius)*blend
    return middle,radius


def relief(rng):
    z,x = np.mgrid[:H+1,:W+1]
    center,width = river(z)
    shore = abs(x-center)-width
    hills = noise(rng,W+1,H+1,6)*4.25 + noise(rng,W+1,H+1,17)*.74
    hills += 8*np.exp(-((x-184)**2+(z-231)**2)/764)
    hills += 6*np.exp(-((x-296)**2+(z-48)**2)/727)
    for cx,cz in [HOME,(280,152),*SITES]:
        hills *= np.clip((np.hypot(x-cx,z-cz)-18)/24,0,1)
    hills *= np.clip((shore-5)/20,0,1)
    y = 1.18+hills
    y = np.where(shore<4, np.interp(shore,[-4,-1.5,0,1.1,4],[-1.93,-.81,0,.45,1.18]),y)
    return y.astype("f")


def path(nodes):
    a = np.asarray(nodes)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(a,axis=0),axis=1))]
    points=CubicSpline(t,a,axis=0,bc_type="natural")(np.arange(0,t[-1],.2))
    if nodes==ROADS[0][1]:
        points[points[:,0]<41,1]=94
    for cross in BRIDGES:
        mid,_ = river(cross)
        hit = (np.abs(points[:,0]-mid)<15)&(np.abs(points[:,1]-cross)<4)
        points[hit,1] = cross
    return points


def roadmask(n, verge=False):
    unit=n/384
    road=Image.new("L",(n,n))
    rut=Image.new("L",(n,n))
    def xy(v):
        return [tuple(p) for p in (v*np.array([1,-1])+np.array([32,320]))*unit]
    for width,route in ROADS:
        p=path(route)
        tangent=np.gradient(p,axis=0)
        tangent/=np.maximum(np.linalg.norm(tangent,axis=1)[:,None],.0001)
        right=tangent[:,::-1]*np.array([1,-1])
        ImageDraw.Draw(road).line(xy(p),255,max(1,round(unit*width)),"curve")
        if verge:
            # Grassy ridge on lanes, a strip of loose gravel on the wider roads.
            ImageDraw.Draw(road).line(xy(p),61 if width<=3.3 else 202,
                                      max(1,round(unit*width*.21)),"curve")
        for s in (-1,1):
            distance = min(width*.23,1.06)*s+.09*np.sin(np.arange(len(p))*.083)
            trace=p+right*distance[:,None]
            ImageDraw.Draw(rut).line(xy(trace),190,max(1,round(unit*.287)),"curve")
            if n>1000 and not verge:
                for a,b in zip(xy(trace[::2]),xy(trace[::2]+right[::2]*.25+tangent[::2]*.1)):
                    ImageDraw.Draw(rut).line([a,b],255,1)
    return road,rut


def place_objects():
    rnd=Random(357)
    out=[]
    keep=[]
    def put(name,x,z,scale=1,yaw=None,block=0):
        out.append(dict(model=name,x=round(x,2),z=round(z,2),size=round(scale,3),
                        yaw=rnd.randrange(360) if yaw is None else yaw,radius=block))
        if block>=0 and name!="Tuft":
            keep.append((x,z,max(1.95,block+.5)))
    for x,z in [HOME,(280,152),*SITES]:
        keep.append((x,z,10))
    for cross in BRIDGES:
        x,_=river(cross)
        put("Bridge",float(x),cross,1,0,-1)
    for name,x,z,angle,r in [
        ("Farm",18,102,-6,3.6),("Barn",24,112,0,4.1),("Cistern",23,86,0,2.15),
        ("Farm",37,130,-4,3.6),("Barn",45,130,-6,4),("Mill",103,94,8,4),
        ("Hangar",99,125,3,5),("Farm",112,119,8,3.7),("Farm",119,116,-6,3.7),
        ("Cistern",96,135,8,2.3),("Barn",92,102,0,4),("Ruin",98,150,-18,3.1),
        ("Farm",117,198,0,3.7),("Barn",109,200,2,4.1),("Stores",97,180,0,1.7),
        ("Mill",155,115,17,4),("Ruin",163,112,-8,3.2),("Barn",175,117,-8,4.25),
        ("Farm",180,133,-8,3.66),("Ruin",195,119,25,3.1),
        ("Hangar",219,91,-10,5.6),("Cistern",227,96,10,2.3),("Mill",221,64,5,3.6),
        ("Farm",247,73,0,3.6),("Barn",257,81,4,4.3),("Farm",232,64,-8,3.8),
        ("Hangar",262,166,5,5.9),("Cistern",275,142,15,2.4),("Ruin",286,161,5,3.1),
        ("Barn",96,33,15,4.1),("Farm",86,50,11,3.6),("Ruin",139,50,13,3),
        ("Mill",150,199,-7,4),("Farm",160,194,2,3.7),("Stores",179,168,2,2),
    ]: put(name,x,z,1,angle,r)
    for x,z,angle,count in [(10,98,0,5),(19,121,0,4),(31,119,-4,5),(34,85,0,6),
                            (44,124,0,5),(56,128,89,4),(75,97,8,5),(100,158,90,3),
                            (92,202,-11,5),(143,102,27,8),(160,141,0,8),(120,163,9,5),
                            (207,96,-8,6),(95,66,11,6),(232,59,0,4),(270,107,78,6)]:
        for i in range(count):
            if i==2: continue
            dx,dz=cos(radians(angle))*i*3.55,-sin(radians(angle))*i*3.55
            if abs(x+dx-river(z+dz)[0])>river(z+dz)[1]+1:
                put("SplitRail",x+dx,z+dz,1,angle,1.15)
    # The feeder line follows a road; poles are ordered for the wire renderer.
    for x,z in [(6,89),(20,89),(34,89),(48,90),(60,99),(84,101),(96,101),(110,101),
                (122,102),(136,108),(150,114),(164,118),(178,119),(194,115)]:
        put("Utility",x,z,1,-82,.2)

    fields,_ = roadmask(768)
    mid,rad=river(np.arange(-32,300))
    def valid(x,z,r):
        if not (-22<x<342 and -22<z<278): return False
        if abs(mid[int(z)+32]-x)<rad[int(z)+32]+1.3: return False
        if 0<x<64 and 89<z<116: return False
        if 36<x<60 and 110<z<124: return False
        if fields.getpixel((int((x+32)*2),int((320-z)*2))): return False
        return not any(abs(x-a)<gap+r and abs(z-b)<gap+r and hypot(x-a,z-b)<gap+r for a,b,gap in keep)

    # A few deliberate cultivated windbreaks and two working orchards.
    for x0,z0,nx,nz in [(10,129,5,3),(109,158,4,4),(125,202,5,3),(197,174,4,3)]:
        for i in range(nx):
            for j in range(nz):
                x=x0+5.6*i+rnd.uniform(-.45,.45)
                z=z0+5.1*j+rnd.uniform(-.45,.45)
                if valid(x,z,1.3): put("Aspen0",x,z,rnd.uniform(.54,.72))
    for cx,cz,size in [(9,37,22),(4,74,11),(19,83,6),(29,129,6),(5,164,14),(36,223,13),
                       (65,160,12),(57,155,9),(83,127,9),(100,210,14),(65,249,16),(92,16,14),
                       (111,62,10),(131,128,13),(154,161,10),(150,18,17),(160,235,19),
                       (196,53,14),(211,128,12),(203,217,18),(257,53,14),(260,174,15),
                       (293,64,16),(294,211,19),(300,24,13),(278,119,7),(198,14,8),
                       (78,65,9),(37,80,5),(69,78,5),(111,151,5),(173,140,5),(99,86,4)]:
        for _ in range(int(size*5.6)):
            x,z=rnd.gauss(cx,size*.7),rnd.gauss(cz,size*.72)
            if not valid(x,z,.39): continue
            put(rnd.choice(["Aspen0","Fir0","Fir1","Fir2","Aspen1","Stone"]),x,z,rnd.uniform(.52,1.12))
    for _ in range(620):
        x,z=rnd.randrange(318),rnd.randrange(254)
        edge=rad[z+32]*rnd.choice([-1,1])
        if min(abs(z-b) for b in BRIDGES)<4: continue
        x=mid[z+32]+edge*rnd.uniform(1.12,1.64)
        if rnd.random()<.46:
            put("Brush",x,z,rnd.uniform(.4,1.16),block=-1)
        elif valid(x,z,.44):
            put(rnd.choice(["Stone","Aspen0","Fir2"]),x,z,rnd.uniform(.48,.87))
    for x,z in [(29,109),(31,116),(38,120),(46,126),(54,136),(59,122),(24,103),
                (19,97),(22,81),(42,81),(57,85),(83,112),(90,118),(88,92),(90,98)]:
        put(rnd.choice(["Fir0","Aspen0","Aspen1"]),x,z,rnd.uniform(.65,1.04))
    for _ in range(3300):
        x,z = rnd.uniform(-6,326),rnd.uniform(-6,262)
        if fields.getpixel((int((x+32)*2),int((320-z)*2))): continue
        if abs(x-mid[int(z)+32])<rad[int(z)+32]: continue
        put("Brush" if rnd.random()<.088 else "Tuft",x,z,rnd.uniform(.38,1.16),block=-1)
    for _ in range(98):
        x,z=rnd.uniform(16,73),rnd.uniform(79,134)
        if (hypot(x-40,z-104)>9 and not (91<z<99) and x<mid[int(z)+32]-rad[int(z)+32]):
            put("Tuft",x,z,rnd.uniform(.55,1.04),block=-1)
    return out


def materials(folder):
    """Optional refresh with python -I Art/ground.py <Poly Haven source folder>.
    Use the 1k JPG diffuse and OpenGL normal pairs, named <id>_{Diffuse,nor_gl}.jpg.
    Bake the fixed afternoon micro-shading here to save four fetches per pixel.
    """
    from scipy.ndimage import gaussian_filter
    for tile,source,contrast in (("Pasture","grass_ground",1.62), ("Straw","withered_grass",1.26),
                                 ("Loam","farm_soil",1.05), ("Shingle","gravel_ground_01",1.19)):
        def read(kind):
            with Image.open(folder/f"{source}_{kind}.jpg") as photo:
                return np.asarray(photo.convert("RGB"),dtype="f")/255
        color=read("Diffuse")
        normal=read("nor_gl")*2-1
        # Remove slow luminance changes that would expose the two-metre repeat.
        color/=np.maximum(.035,gaussian_filter(color,(41,41,0),mode="wrap"))
        # Keep short blades and stones legible after mip filtering at command scale.
        color=color**contrast*(1+np.clip(-normal[:,:,0]*.72+normal[:,:,1]*.36,-.52,.52))[:,:,None]
        color/=np.sqrt((color**2).mean(axis=(0,1)))
        image(color*136).resize((512,512),Image.Resampling.LANCZOS).save(OUT/f"{tile}.png")


def saturate(a):
    return np.clip(a,0,1)


def surface(props,rng):
    # Ground RGB stores the landscape tint; alpha selects exposed soil.
    # Cover stores straw, gravel, row intensity and the bearing (degrees + 128).
    n=2048
    def patch(cells):
        return noise(rng,n,n,cells)
    def mask(layer,blur):
        return np.asarray(layer.filter(ImageFilter.GaussianBlur(blur)),dtype="f")/255
    unit=n/384
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit-32
    z=320-(np.arange(n,dtype="f")[:,None]+.5)/unit
    middle,width=river(z)
    shore=abs(x-middle)-width
    fine=patch(658)*.62+patch(358)*.48+patch(139)*.39
    broad=patch(12)*.78+patch(36)*.65+patch(88)*.48
    dry=saturate(.29+broad*.41+fine*.32)
    exposure=1+broad*.057+fine*.091+patch(264)*.055+patch(1670)*.127
    tint=rgb("627446")+(rgb("a19460")-rgb("627446"))*dry[:,:,None]
    soil=np.zeros_like(dry)
    rows=np.zeros_like(dry)
    angle=np.full_like(dry,128)
    for cx,cz,w,h,yaw,k in FIELDS:
        # Paint in local field coordinates, restricting work to its bounding square.
        radius=hypot(w,h)/2+2
        section=np.s_[int((320-cz-radius)*unit):int((320-cz+radius)*unit),
                      max(0,int((32+cx-radius)*unit)):int((32+cx+radius)*unit)]
        dx=x[:,section[1]]-cx
        dz=z[section[0]]-cz
        c,s=cos(radians(yaw)),sin(radians(yaw))
        u=dx*c+dz*s
        v=dz*c-dx*s
        edge=np.minimum(w/2-abs(u),h/2-abs(v))
        cut=saturate(edge*2.1+fine[section]*.64)
        # Interrupted tramlines and rough headlands, distinct from the fine drill rows.
        lane=np.abs((u+3.6)%7.2-3.6)
        worn=saturate(1-abs(lane-.91)*3.5+fine[section]*.3)*saturate(edge-.8)
        # Broad passes remain visible on the aerial map after individual rows fade.
        passes=np.cos(u*(pi/3.6))*.039+np.sin(u*(pi/1.8)+.4)*.023
        exposure[section]*=1+passes*cut-.18*worn-.16*saturate(1-abs(edge+.22)*1.7)
        color=rgb(("a39555","be9e62","7f8748","826348")[k])
        tint[section]+=(color-tint[section])*cut[:,:,None]
        dry[section]+=((.68,.95,.32,.08)[k]-dry[section])*cut
        soil[section]+=(float(k==3)-soil[section])*cut
        rows[section]*=1-cut
        rows[section]+=saturate(edge-.46)*(.56,.68,.46,1)[k]*(1-.8*worn)
        angle[section][edge>-.4]=128+yaw

    woods=Image.new("L",(n,n))
    yards=Image.new("L",(n,n))
    contact=Image.new("L",(n,n))
    stamp_woods,stamp_yards,stamp_contact=map(ImageDraw.Draw,(woods,yards,contact))
    for item in props:
        name=item["model"]
        if name in ("Tuft","Bridge"): continue
        a,b=(item["x"]+32)*unit,(320-item["z"])*unit
        tree=name.startswith(("Fir","Aspen"))
        r=unit*max(item["radius"],item["size"]*(1.56 if tree else .84))
        stamp_contact.ellipse((a-r,b-r,a+r,b+r),255)
        if name in ("Barn","Farm","Mill","Hangar","Cistern","Ruin"):
            # Worn ground and access aprons extend past the doors.
            r=item["radius"]*unit
            stamp_yards.ellipse((a-1.32*r,b-r,a+1.32*r,b+1.48*r),203)
        if tree:
            stamp_woods.ellipse((a-r,b-r,a+r,b+r),255)
    litter=saturate(mask(woods,4)*(1.47+fine*.43))
    exposure*=1-.17*mask(contact,3.3)-.045*litter
    soil=np.maximum(soil,litter*.77)
    tint+=(rgb("68583f")-tint)*litter[:,:,None]
    road,tracks=roadmask(n,verge=True)
    lane=saturate(mask(road,1.18)*(1.23+fine*.26)-.11)
    rut=mask(tracks,.76)
    gravel=saturate((9.55-np.hypot((x-HOME[0])*.93,z-HOME[1]))*.72+fine*.61)
    bank=saturate(1.59-shore*.82+fine*.62)
    wet=saturate(1.22-shore*1.42+fine*.32)
    apron=saturate(mask(yards,4)*(1+fine*.52))
    earth=np.maximum(np.maximum(lane,bank),apron)
    tint+=(rgb("ad936e")-tint)*earth[:,:,None]
    tint+=(rgb("968d7b")-tint)*gravel[:,:,None]
    # Keep wheel paths visible where the road crosses a gravel apron.
    exposure*=1-rut*(.33+.11*gravel)-wet*.31-.06*bank
    ground=tint*exposure[:,:,None]
    atlas=image(ground)
    atlas.putalpha(image(255*np.maximum(soil,earth)))
    atlas.save(OUT/"Ground.png")
    cover=np.stack([255*dry,255*gravel,255*rows*saturate(.78+fine*.51)*(1-np.maximum(earth,gravel)),angle],axis=2)
    image(cover).save(OUT/"Cover.png")
    return atlas.convert("RGB")


def far_cover(atlas,props):
    # Four pixels per metre. Stamp shadows separately so overlapping trees
    # share shade, then light the crown edges facing the afternoon sun.
    proxy=atlas.resize((1536,1536),Image.Resampling.LANCZOS)
    shade=Image.new("L",proxy.size)
    shadow=ImageDraw.Draw(shade)
    crowns=Image.new("RGBA",proxy.size)
    leaves=ImageDraw.Draw(crowns)
    rnd=Random(750)
    heights={"Aspen0":11.6,"Aspen1":13.1,"Fir0":13,"Fir1":15,"Fir2":11,"Brush":1.7}
    for prop in props:
        name=prop["model"]
        if name not in heights: continue
        x,y=4*(prop["x"]+32),4*(320-prop["z"])
        scale=4*prop["size"]
        pine=name.startswith("Fir")
        width=scale*(1 if name=="Brush" else 1.84 if pine else 2.19)
        height=scale*heights[name]
        # Light Euler(46,116,0): cast down and right in atlas space.
        for j in range(18):
            t=.21+.79*j/18
            a=x+.87*height*t
            b=y+.42*height*t
            r=width*rnd.uniform(.73,1.12)*(1-t*.85 if pine else sin(pi*t)**.55)
            shadow.ellipse((a-r,b-r,a+r,b+r),104)
        base=rgb("405338" if pine else "898445" if name=="Aspen1" else "69783f")
        base*=rnd.uniform(.83,1.08)
        for j in range(24):
            t=j*2.4
            distance=(1-j/24)**.65
            dx,dy=distance*cos(t),distance*sin(t)
            a,b=x+width*dx,y+width*dy
            r=width*rnd.uniform(.21,.48)
            light=1.18-.36*distance-.34*dx-.17*dy+rnd.uniform(-.18,.18)
            leaves.ellipse((a-r,b-r,a+r,b+r),tuple(map(int,base*light)))
    proxy.paste((28,37,33),(0,0,*proxy.size),shade.filter(ImageFilter.GaussianBlur(1.35)))
    proxy.paste(crowns,mask=crowns)
    proxy.save(OUT/"Canopy.png")


def bake():
    OUT.mkdir(parents=True,exist_ok=True)
    rng=np.random.default_rng(2757)
    props=place_objects()
    heights=relief(rng)
    mid,width=river(np.arange(H+1))
    layout={"home":dict(x=HOME[0],y=HOME[1]),"props":props,"relays":[dict(x=x,y=z) for x,z in SITES],
            "bridges":BRIDGES,"middle":mid.round(3).tolist(),"halfWidth":width.round(3).tolist(),
            "levels":np.rint(heights*100).astype(int).ravel().tolist()}
    (OUT/"Vale.json").write_text(json.dumps(layout,separators=(",",":")),encoding="utf8")
    print(len(props),"objects,",len(layout["levels"]),"height samples")

    atlas=surface(props,rng)
    if len(sys.argv)>1:
        materials(Path(sys.argv[1]))

    # Orthographic plan. All relief, roads, wood lines and building footprints
    # come from the same dataset used to make the terrain, not a second map.
    n=1280
    def plan(x,z): return round(x*4),round((H-z)*4)
    x=np.arange(n,dtype="f")[None,:]/4
    z=H-np.arange(1024,dtype="f")[:,None]/4
    mx,radius=river(z)
    shore=abs(x-mx)-radius
    reliefmap=np.asarray(Image.fromarray(heights[::-1]).resize((n,1024)),dtype="f")
    slope=np.gradient(reliefmap,axis=0)-np.gradient(reliefmap,axis=1)
    # Use the same plot boundaries and canopy footprints at both map scales.
    # Ink the wood lines as groups so they're legible even on the small chart.
    land=Image.new("RGB",(n,1024),"#7b8566")
    d=ImageDraw.Draw(land)
    for cx,cz,w,h,yaw,k in FIELDS:
        c,s=cos(radians(yaw)),sin(radians(yaw))
        bounds=[plan(cx+a*w*c-b*h*s,cz+b*h*c+a*w*s)
                for a,b in ((-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5))]
        d.polygon(bounds,["#939159","#ab9866","#889361","#907957"][k],outline="#696e4d",width=2)
    woods=Image.new("L",land.size)
    wood=ImageDraw.Draw(woods)
    for tree in props:
        if tree["model"].startswith(("Fir","Aspen","Brush")):
            a,b=plan(tree["x"],tree["z"])
            r=round(tree["size"]*14)
            wood.ellipse((a-r,b-r,a+r,b+r),255)
    canopy=np.asarray(woods.filter(ImageFilter.GaussianBlur(5)),dtype="f")[:,:,None]
    cover=np.clip((canopy-30)/100,0,1)
    base=np.asarray(land,dtype="f")*(1-cover)+cover*(rgb("435f47")-canopy*.057)
    base += (np.clip(reliefmap,-3,7)*2+slope*97)[:,:,None]
    base -= ((reliefmap%1.65)<.105)[:,:,None]*14
    base[shore<1.1]=rgb("c3be8b")
    base[shore<0]=rgb("538a9a")
    base[shore<-1.7]=rgb("315f77")
    chart=image(base)
    d=ImageDraw.Draw(chart)
    for breadth,route in ROADS:
        p=[plan(a,b) for a,b in path(route)]
        d.line(p,"#474e3f",round(breadth*1.82+5),joint="curve")
        d.line(p,"#e8ce96" if breadth>=4 else "#c5b592",round(breadth*1.82),joint="curve")
    for item in props:
        if item["radius"]<=2.2: continue
        a,b=plan(item["x"],item["z"])
        d.rectangle((a-9,b-7,a+9,b+7),"#e1d9b9",outline="#242a2a",width=3)
    for a,b in map(lambda p:plan(*p),SITES):
        d.rectangle((a-11,b-8,a+11,b+8),"#e1d9b9",outline="#242a2a",width=3)
    for cross in BRIDGES:
        a,b=plan(mid[cross],cross)
        d.rectangle((a-42,b-9,a+42,b+9),"#ffedc0",outline="#171e1c",width=4)
    chart.resize((640,512),Image.Resampling.LANCZOS).save(OUT/"Chart.png")
    far_cover(atlas,props)

    # Current samples R and B at different speeds and headings. Bake periodic
    # wave slopes so the highlights drift without the old speckled grit.
    n=512
    def patch(cells):
        return noise(rng,n,n,cells)
    def ripple(across,along):
        waves=noise(rng,n,n,across,along)+.45*noise(rng,n,n,across*2,along*2)
        slope=np.roll(waves,1,axis=0)-np.roll(waves,-1,axis=0)
        return slope/slope.std()
    glint=ripple(29,107)*(.74+.46*patch(5))+.32*patch(12)
    curl=ripple(21,63).T
    image(np.stack([124+glint*26,137+curl*17,142+curl*34],axis=2)).save(OUT/"Grit.png")
    y,x = np.mgrid[-1:1:512j,-1:1:512j]
    alpha=.91-np.hypot(x,y)+patch(5)*.27+patch(12)*.16+patch(28)*.11+patch(64)*.06
    alpha*=np.clip((.97-np.hypot(x,y))*5,0,1)
    image(255*np.sqrt(np.clip(alpha,0,1))).save(OUT/"Vapour.png")


if __name__=="__main__":
    bake()
