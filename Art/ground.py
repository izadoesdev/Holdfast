"""Alder reach. Generate the walkable surface, relief, road paint and chart together."""
import base64
import json
import sys
from math import cos, sin, pi, hypot, radians
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import CubicSpline, PchipInterpolator
from scipy.ndimage import binary_opening, distance_transform_edt, find_objects, gaussian_filter, label

if sys.flags.isolated:
    sys.path.append(str(Path(__file__).resolve().parent))

import hud
from paint import image, noise, rgb

# Red Salt supplies its player destination explicitly.
OUT = hud.ROOT/"Builds"/"RetiredMaps"
W, H = 640, 512
SPAN = W+64
NORTH = H+(SPAN-H)//2
AREA_SCALE = W*H/(320*256)
HOME = (156,438)
BASES = (HOME,(W-HOME[0],H-HOME[1]))
SITES = [(228,344),(308,234),(408,166)]
BRIDGES = [43,108,192,270,348,448]
# Public ground shared by the district lots: clock square, freight court,
# hill village common, low road threshing yard and wharf apron.
COMMONS = [
    [(144,102),(150,97),(166,97),(169,106),(153,110),(144,109)],
    [(276,113),(285,113),(301,124),(295,134),(281,130)],
    [(201,231),(211,222),(219,222),(218,232),(211,238),(204,237)],
    [(142,34),(157,30),(163,42),(153,45),(141,41)],
    [(77,152),(84,149),(91,147),(96,152),(94,158),(81,158),(78,161),(76,159)],
    [(109,264),(128,264),(130,281),(110,281)],
    [(342,212),(355,211),(364,224),(358,236),(344,233)],
    [(303,321),(319,318),(325,331),(312,339),(299,332)]
]
ROADS = [
    # Bellmarket, the quay and the orchard road.
    (5.6,[(-40,94),(0,94),(25,94),(41,94),(58,107),(66,108),(80,108),(108,106),
          (131,111),(158,123),(180,125),(212,106),(236,92),(266,90),(356,75)]),
    (4.3,[(35,94),(32,113),(39,129),(42,163),(45,190),(61,192),(89,192),(118,190),
          (144,177),(174,175),(204,183),(235,158),(271,159),(310,143),(360,140)]),
    (4.2,[(19,-65),(23,18),(36,41),(54,43),(83,43),(119,45),(136,70),(139,104),
          (149,133),(132,162),(127,184),(128,219),(133,332)]),
    (4.1,[(240,-65),(242,33),(240,68),(238,90),(250,126),(246,145),(240,165),(232,222),(194,330)]),
    (3.8,[(-50,195),(20,184),(45,190),(51,207),(55,230),(51,310)]),
    (3.2,[(83,108),(105,116),(109,144),(98,171),(106,190),(104,227),(110,239),(129,242)]),
    (3.1,[(127,180),(138,193),(166,203),(182,229),(225,253)]),
    (3.6,[(119,45),(140,41),(164,39),(186,55),(207,56),(225,56),(240,68)]),
    (2.8,[(164,39),(170,69),(162,98),(158,123)]),
    (3.2,[(139,104),(149,99),(162,98),(174,103),(191,111),(201,113)]),
    (3.4,[(182,229),(205,233),(232,222),(250,193),(270,174),(278,156)]),
    (3.6,[(266,90),(277,110),(271,132),(254,145),(246,145)]),
    (2.8,[(277,110),(295,123),(310,143),(307,168),(288,194)]),
    (2.8,[(279,156),(288,194),(320,204),(354,228)]),
    # Ferry village and the lake shore. The two banks meet on the bridge decks.
    (4.4,[(-35,261),(20,265),(53,270),(68,270),(95,270),(127,270),
          (159,277),(201,286),(243,275),(294,253),(318,252)]),
    (3.9,[(-40,355),(32,348),(57,348),(92,348),(132,351),
          (166,341),(194,330),(246,320),(308,328),(359,348),(405,348),(512,364),(553,382),(660,371)]),
    (3.1,[(51,310),(42,331),(32,348),(21,372),(22,408),(35,448),(21,492),(19,538)]),
    (3.2,[(133,332),(132,351),(120,378),(111,412),(99,448)]),
    (3.4,[(204,183),(215,207),(205,233),(201,265),(201,286),(194,330),(183,375),(222,411)]),
    (2.8,[(129,242),(151,244),(159,277)]),
    # Crossroads has a high street, a back lane and a through road to the works.
    (5.1,[(360,140),(379,163),(368,194),(354,228),(346,277),(359,348),(383,411),(395,475),(418,548)]),
    (4.2,[(356,75),(394,87),(432,81),(475,61),(531,61),(586,96),(674,74)]),
    (3.8,[(320,204),(329,176),(333,141),(330,102),(356,75),(368,34),(359,-35)]),
    (3.6,[(379,163),(421,152),(442,114),(432,81),(420,33),(429,-45)]),
    (4.5,[(354,228),(390,252),(419,283),(456,290),(512,295),(574,274),(675,316)]),
    (3.2,[(246,320),(286,280),(318,252),(354,228)]),
    (3.8,[(320,204),(317,228),(318,252),(321,281),(322,302),(325,316),(322,332)]),
    (2.9,[(294,253),(296,279),(321,281),(346,277)]),
    (3.2,[(308,328),(306,352),(285,403),(281,465),(273,548)]),
    # The two yard gates and the grain road.
    (4.3,[(146,452),(146,536)]),
    (4.3,[(494,58),(494,-32)]),
    (4.7,[(-35,457),(35,448),(65,448),(99,448),(150,452),(187,452),(222,411),
          (285,403),(345,420),(383,411),(466,410),(521,426),(590,463),(669,461)]),
    (3.8,[(194,330),(239,360),(285,403)]),
    (3.2,[(447,351),(466,410),(490,447),(470,550)]),
    (3.4,[(456,290),(462,318),(447,351),(461,378),(502,386),(512,364)]),
    (2.9,[(502,386),(506,415),(490,447)]),
    # East Mill. Keep the long forested shoulders above the mill clear.
    (4.5,[(512,364),(536,324),(512,295),(513,247),(503,192),(534,131),(586,96)]),
    (3.4,[(421,152),(464,156),(503,192),(577,179),(672,191)]),
    (4.1,[(586,96),(577,179),(598,219),(574,274),(597,340),(553,382)]),
    (3.1,[(503,192),(541,207),(554,230),(574,274)]),
    (3.3,[(554,230),(598,219),(665,226)]),
    (3.5,[(368,194),(415,188),(440,202),(459,236),(513,247)]),
]

# Centre, dimensions, bearing, crop. The old orchard, fallow strips and
# harvested fields have different furrow spacing as well as different colour.
FIELDS = [
    (9,111,14,25,-8,1),(12,75,30,26,-10,3),(44,62,19,26,7,0),
    (49,151,10,19,6,1),(27,149,18,24,-6,0),(25,170,14,13,-8,2),
    (97,89,25,19,11,3),(123,81,19,38,7,1),(118,139,13,34,1,0),
    (154,66,17,34,-6,2),(185,78,24,30,14,0),(184,151,28,25,3,1),
    (159,151,15,23,3,3),(116,223,14,21,-5,2),(150,222,21,34,8,1),
    (224,126,14,34,12,2),(262,113,14,29,13,1),(302,101,29,22,9,3),
    (271,211,24,34,-6,0),(231,187,17,24,-9,2),(137,25,48,18,1,0),
    (200,23,36,41,5,3),(99,17,37,29,10,2),(109,65,27,15,6,0),
    (296,174,14,19,9,1),(185,189,31,15,3,3),(18,221,41,42,6,1),
    (96,145,10,25,-4,2),(117,166,11,19,-6,0),(205,84,11,22,14,1),
    (254,57,13,23,7,0),(245,232,13,33,-5,1),(188,211,19,18,11,0),
    (147,86,10,21,-5,1),(173,27,13,19,-8,2),(313,65,14,27,8,0),
    (18,300,22,41,12,0),(20,328,23,11,8,2),
    (115,308,19,40,-8,2),
    (218,304,29,18,5,1),(217,356,33,45,-6,2),(269,365,30,37,12,0),
    (268,296,26,34,-6,1),(270,268,22,12,3,0),
    (320,360,23,36,-8,0),(384,362,24,19,-5,3),
    (415,322,24,42,18,1),(464,319,17,30,-9,0),
    (438,207,19,17,4,1),(399,205,18,20,-8,0),
    (350,174,22,28,-4,1),(394,175,18,19,8,2),
    (382,115,24,32,7,0),(349,105,21,12,-4,1),(418,109,15,31,-9,0),
    (396,59,29,31,4,2),
    (315,17,20,20,-8,1),(389,16,35,19,2,0),(386,262,19,19,-8,1),
    (241,482,22,31,9,0),
    (254,398,32,20,12,3),(303,485,24,41,12,1),(335,382,37,26,-8,0),(364,486,23,38,6,3),
    (418,411,22,43,4,1),(441,480,32,21,6,2),(535,470,39,23,-14,1),(559,437,20,29,14,2),
    (617,487,34,22,7,0),(601,304,26,21,-15,3),(557,328,22,34,11,0),
    (478,342,22,28,-7,1),(490,269,16,27,-12,0),(554,206,28,23,10,2),
    (551,94,20,24,7,2),(612,47,33,47,-6,1),(494,149,22,38,14,2)
]

# Species, proxy colour, straw fraction. Keep near meshes and the aerial
# terrain in agreement when switching from a close lens to the field chart.
PLANTING = {
    (44,62):"Maize", (49,151):"Sunflower", (25,170):"Lavender",
    (123,81):"Flax", (118,139):"Lavender", (154,66):"Maize",
    (185,78):"Sunflower", (116,223):"Flax", (150,222):"Lavender",
    (224,126):"Maize", (262,113):"Sunflower", (231,187):"Lavender",
    (99,17):"Flax", (109,65):"Sunflower", (296,174):"Maize",
    (96,145):"Flax",(205,84):"Sunflower",(245,232):"Lavender",
    (173,27):"Maize",(147,86):"Flax",
    (18,300):"Flax",(115,308):"Lavender",
    (217,356):"Lavender",(269,365):"Sunflower",(268,296):"Maize",
    (320,360):"Sunflower",
    (464,319):"Lavender",(399,205):"Flax",
    (350,174):"Sunflower",(382,115):"Maize",(418,109):"Sunflower",
    (396,59):"Maize",(389,16):"Lavender",
    (241,482):"Maize",(335,382):"Maize",
    (535,470):"Sunflower",(557,328):"Flax",(612,47):"Sunflower"
}
# Ground under each crop: flax and lavender rows show green leaf and dry soil,
# not the colour of their flowers, so the fields read as crops from any height.
CROP_TINT = {"Maize":("859345",.25),"Sunflower":("a99a44",.44),
             "Lavender":("857461",.23),"Flax":("6c8243",.31)}


# Two flooded meadows and a reed-fringed inlet above Ferry. Taper the pools
# into the old channel before each crossing.
reaches=[270,289,309,328,348,364,378,391,406,423,448,462,476,495,512]
pools=PchipInterpolator(reaches,[0,8,12,6,0,10,18,24,19,5,0,10,18,26,22])
axes=PchipInterpolator(reaches,[81,77,74,78,79,81,81,72,65,61,44,56,66,64,59])


def river(z):
    middle = 66+10*np.sin((z-94)/21)+4.1*np.sin((z-107)/9)+.054*(z-100)-np.clip((z-350)*.35,0,32)
    radius = 6.53+1.93*np.sin(z/18)+.73*np.sin(z/4.19)+.27*np.cos(z*1.34)
    reach=np.clip(z,270,H)
    extra=pools(reach)
    edge=np.clip(extra/7,0,1)
    middle+=(axes(reach)+1.6*np.sin(z/5.3)-middle)*edge
    radius+=extra+edge*(1.38*np.sin(z/3.63)+.73*np.sin(z/1.9))
    for crossing in BRIDGES:
        blend = np.clip(1-(np.abs(z-crossing)-3)/9,0,1)
        center = 66+10*sin((crossing-94)/21)+4.1*sin((crossing-107)/9)+.054*(crossing-100)-np.clip((crossing-350)*.35,0,32)
        middle += (center-middle)*blend
        radius += (6.3-radius)*blend
    return middle,radius


def deposits(x,z,center,shore):
    """Inside bends collect silt. Leave the waterline and bridge beds fixed."""
    curve=river(z+4)[0]+river(z-4)[0]-2*center
    inside=np.clip((x-center)*curve*.24,0,1)
    clear=np.minimum.reduce([np.clip((abs(z-b)-5)/5,0,1) for b in BRIDGES])
    return inside*clear*np.exp(-((shore+.65)/2.25)**2)


def relief(rng,props):
    z,x = np.mgrid[:H+1,:W+1]
    center,width = river(z)
    shore = abs(x-center)-width
    hills = noise(rng,W+1,H+1,9)*4.25 + noise(rng,W+1,H+1,25)*.74
    for a,b,high in [(45,308,5),(198,367,7),(282,308,6),(360,257,4),
                     (405,325,7),(460,96,6),(328,22,5),(378,206,4)]:
        hills+=high*np.exp(-((x-a)**2/485+(z-b)**2/928))
    hills += 8*np.exp(-((x-184)**2+(z-231)**2)/764)
    hills += 6*np.exp(-((x-296)**2+(z-48)**2)/727)
    # A broken escarpment north of the orchard road and low spurs separating
    # the southern farms. Leave the main river floodplain flat.
    hills += 4.3*np.exp(-((x-191+.46*(z-219))**2/295+(z-219)**2/1190))
    hills += 3.8*np.exp(-((x-280)**2/546+(z-224)**2/355))
    hills += 3*np.exp(-((x-178)**2/245+(z-19)**2/615))
    for a,b,high in [(285,445,8),(367,435,9),(573,241,6),(552,139,7),(586,431,10),(476,222,6)]:
        hills+=high*np.exp(-((x-a)**2/972+(z-b)**2/572))
    # Tilted scarps above the river and a long wooded divide to the east.
    for a,b,high,length,width,lean in [(145,313,8,66,20,.42),(179,270,6,49,24,-.29),
            (393,287,9,86,24,.5),(483,202,12,84,26,-.39),(600,382,12,93,41,.56),
            (291,441,10,49,54,-.8),(347,42,9,85,38,.74)]:
        hills+=high*np.exp(-((x-a+lean*(z-b))/width)**2-((z-b)/length)**2)
    for cx,cz in BASES:
        hills *= np.clip((np.hypot(x-cx,z-cz)-60)/25,0,1)
    for cx,cz in SITES:
        hills *= np.clip((np.hypot(x-cx,z-cz)-18)/24,0,1)
    hills *= np.clip((shore-5)/20,0,1)
    y = 1.18+np.maximum(hills,-.82)
    y = np.where(shore<4, np.interp(shore,[-4,-1.5,0,1.1,4],[-1.93,-.81,0,.45,1.18]),y)
    # Cut level building pads into the slopes; ease back to the natural grade
    # beyond the walls. Never pull the riverbank or a bridge approach uphill.
    for p in props:
        if p["radius"]<2: continue
        a,b=round(p["x"]),round(p["z"])
        distance=np.hypot(x-a,z-b)-p["radius"]
        t=np.clip(1-distance/5,0,1)*np.clip((shore-4)/4,0,1)
        y+=(y[b,a]-y)*t*t*(3-2*t)
    # Taper off before the last few centimetres so quantization cannot expose land.
    y *= 1-.55*deposits(x,z,center,shore)*np.clip((-y-.04)*6,0,1)
    return y.astype("f")


def path(nodes, crossings=BRIDGES, channel=river):
    a = np.asarray(nodes)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(a,axis=0),axis=1))]
    points=CubicSpline(t,a,axis=0,bc_type="natural")(np.arange(0,t[-1],.2))
    if nodes==ROADS[0][1]:
        points[points[:,0]<41,1]=94
    for cross in crossings:
        mid,_ = channel(cross)
        hit = (np.abs(points[:,0]-mid)<15)&(np.abs(points[:,1]-cross)<4)
        points[hit,1] = cross
    return points


def roadmask(n, verge=False, roads=ROADS, crossings=BRIDGES, channel=river):
    unit=n/SPAN
    road=Image.new("L",(n,n))
    rut=Image.new("L",(n,n))
    def xy(v):
        return [tuple(p) for p in (v*np.array([1,-1])+np.array([32,NORTH]))*unit]
    for width,route in roads:
        p=path(route,crossings,channel)
        tangent=np.gradient(p,axis=0)
        tangent/=np.maximum(np.linalg.norm(tangent,axis=1)[:,None],.0001)
        right=tangent[:,::-1]*np.array([1,-1])
        ImageDraw.Draw(road).line(xy(p),255,max(1,round(unit*width)),"curve")
        if verge:
            # Grassy ridge on lanes, a strip of loose gravel on the wider roads.
            ImageDraw.Draw(road).line(xy(p),61 if width<=3.3 else 202,
                                      max(1,round(unit*width*(.34 if width<=3.3 else .21))),"curve")
        for s in (-1,1):
            distance = min(width*.23,1.06)*s+.09*np.sin(np.arange(len(p))*.083)
            trace=p+right*distance[:,None]
            ImageDraw.Draw(rut).line(xy(trace),190,max(1,round(unit*.287)),"curve")
            if n>1000 and not verge:
                for a,b in zip(xy(trace[::2]),xy(trace[::2]+right[::2]*.25+tangent[::2]*.1)):
                    ImageDraw.Draw(rut).line([a,b],255,1)
    return road,rut


def check_districts(props):
    """Catch broken junctions, wet lanes and overlapping sites before export."""
    from scipy.spatial import cKDTree
    roads=[(width/2,cKDTree(path(route))) for width,route in ROADS]
    for i,(_,nodes) in enumerate(ROADS):
        for x,z in (nodes[0],nodes[-1]):
            if 0<x<W and 0<z<H and not any(j!=i and road.query((x,z))[0]<=r
                    for j,(r,road) in enumerate(roads)):
                raise ValueError(f"Unconnected lane at {x},{z}")
        radius,road=roads[i]
        x,z=road.data.T
        mid,width=river(z)
        wet=(abs(x-mid)<width+radius) & (x>=0) & (x<W) & (z>=0) & (z<H)
        for crossing in BRIDGES:
            wet &= abs(z-crossing)>3
        if wet.any():
            raise ValueError(f"Lane {i} enters the river at {road.data[wet][0]}")
    lots=[p for p in props if p["radius"]>1.5]
    for i,p in enumerate(lots):
        x,z,r=p["x"],p["z"],p["radius"]
        center,water=river(z)
        if abs(x-center)<water+r:
            raise ValueError(f"Flooded lot: {p}")
        if any(road.query((x,z))[0]<r+w for w,road in roads):
            raise ValueError(f"Road through {p}")
        for q in lots[:i]:
            if hypot(q["x"]-x,q["z"]-z)<q["radius"]+r:
                raise ValueError(f"Overlapping lots: {q}, {p}")
    # Check the exported positions after rounding, including headlands
    # clipped by a bridge approach or the edge of a construction site.
    crops=np.array([(p["x"],p["z"]) for p in props
                    if p.get("variety")=="Grain" or p.get("variety") in CROP_TINT])
    x,z=crops.T
    middle,width=river(z)
    blocked=abs(x-middle)<width+1.5
    for a,b in BASES:
        blocked |= np.hypot(x-a,z-b)<60
    for r,road in roads:
        blocked |= road.query(crops,distance_upper_bound=r)[0]<r
    if blocked.any():
        raise ValueError(f"Crop on a road, bank or base at {crops[blocked][0]}")


def allotments(blocked):
    """Extend the planted cores to hedge lines, lanes, woods and farm courts.
    One half-metre survey drives the stems, headlands and paper chart."""
    n=2*SPAN
    x=(np.arange(n,dtype="f")[None,:]+.5)/2-32
    z=NORTH-(np.arange(n,dtype="f")[:,None]+.5)/2
    middle,water=river(z)
    clear=(np.asarray(blocked)==0)&(abs(x-middle)>water+2)
    rng=Random(429)
    best=np.zeros((n,n),dtype="f")
    owners=np.zeros((n,n),dtype="i")
    for i,(cx,cz,w,h,yaw,k) in enumerate(FIELDS,1):
        # Broader tenancy strips on the high plain, short crofts by the river.
        growth=rng.uniform(.26,.73) if cx>230 else rng.uniform(.12,.46)
        c,s=cos(radians(yaw)),sin(radians(yaw))
        radius=2*hypot(w,h)
        area=np.s_[max(0,int(2*(NORTH-cz-radius))):int(2*(NORTH-cz+radius)),
                   max(0,int(2*(cx+32-radius))):int(2*(cx+32+radius))]
        dx,dz=x[:,area[1]]-cx,z[area[0]]-cz
        u=dx*c+dz*s
        v=dz*c-dx*s
        skew=rng.uniform(-.32,.32)
        side=w*(.5+growth)-abs(u+skew*v)+.54*np.sin(v*.19+cx)
        end=h*(.5+growth)-abs(v-u*rng.uniform(-.43,.43))
        score=np.minimum(side,end)
        take=score>best[area]
        owners[area][take]=i
        best[area][take]=score[take]
    # Allow space to turn the harvester around groups of trunks instead
    # of tracing the outline of every tree and leaving scalloped edges.
    cover=gaussian_filter((~clear).astype("f"),6)
    owners[(~clear)|(cover>.26)]=0
    fields=[]
    for i,bounds in enumerate(find_objects(owners),1):
        if bounds is None: continue
        y,x=bounds
        top,left=max(0,y.start-3),max(0,x.start-3)
        area=np.s_[top:y.stop+3,left:x.stop+3]
        # Leave slivers across a road or behind a house as pasture.
        pieces,count=label(binary_opening(owners[area]==i,iterations=7))
        if not count: continue
        part=pieces==1+np.argmax(np.bincount(pieces.ravel())[1:])
        if part.sum()<260: continue
        edge=gaussian_filter((distance_transform_edt(part)-distance_transform_edt(~part)).astype("f")*.5,2.6)
        fields.append((FIELDS[i-1],top,left,edge))
    return fields


def headland(cx):
    return 1.48+.48*sin(cx)


def harvest(cx,width,kind):
    # Some strips are still standing, others are partway through a cut.
    return width*((.42,.04,.6)[kind]+.32*sin(cx*.81))


def town_streets(props,lanes):
    """Packed centre, gutter and flagstones where adjacent houses share a street."""
    n=lanes.width
    unit=n/SPAN
    # Survey the distance to the third closest facade on a coarse grid.
    from scipy.spatial import cKDTree
    blocks=cKDTree([(p["x"],p["z"]) for p in props if p["model"] in ("Barn","Farm","Mill","Hangar")])
    z,x=np.mgrid[:SPAN,:SPAN]
    distance=blocks.query(np.stack((x-32,NORTH-z),axis=2),k=[3])[0][:,:,0]
    built=Image.fromarray(saturate((23-distance)/8).astype("f"))
    built=np.asarray(built.resize((n,n),Image.Resampling.BILINEAR))
    inside=np.asarray(lanes)>0
    edge=distance_transform_edt(~inside).astype("f")/unit
    gutter=saturate(1-abs(edge-.36)*3.8)
    kerb=saturate(1-abs(edge-.72)*3.7)
    return built*saturate((2.33-edge)*2.6),inside,kerb-gutter


def frontages(roads,sites,bases,towns,props,bridges,channel,keep_clear):
    """Walk both sides of the street, setting doors square to the kerb.
    Leave breaks at side roads, protected courts and the ends of each row."""
    from scipy.spatial import cKDTree
    lanes=[(w/2,path(nodes,bridges,channel)) for w,nodes in roads]
    streets=[(w,cKDTree(line)) for w,line in lanes]
    occupied=[(p["x"],p["z"],p["radius"]) for p in props if p["radius"]>0]
    occupied.extend((x,z,60) for x,z in bases)
    occupied.extend((x,z,8) for x,z in sites)
    occupied.extend((x,z,2) for x,z,_,_ in towns)
    rng=Random(915)
    for a,b,extent,count in towns:
        nearby=[]
        for w,line in lanes:
            distance=np.hypot(*(line-(a,b)).T)
            near=np.flatnonzero(distance<extent)
            if len(near)>=20: nearby.append((distance.min(),w,line,near))
        for _,w,line,near in sorted(nearby,key=lambda lane:lane[0]):
            if not count: break
            for step in range(6,len(near),51):
                for side in (-1,1):
                    if count<=0: break
                    i=near[min(step+(4 if side==1 else 0),len(near)-1)]
                    tangent=line[min(i+12,len(line)-1)]-line[max(i-12,0)]
                    normal=side*tangent[::-1]*(1,-1)/np.linalg.norm(tangent)
                    name=rng.choice(("Farm","Farm","Farm","Mill","Mill","Barn","Barn","Hangar"))
                    r={"Farm":3.7,"Mill":4,"Barn":4.2,"Hangar":5.6}[name]
                    x,z=map(round,line[i]+normal*(w+r+rng.uniform(1.1,2.5)))
                    if not (9<x<W-9 and 9<z<H-9) or keep_clear(x,z): continue
                    if any(hypot(x-u,z-v)<r+s+1.8 for u,v,s in occupied): continue
                    mid,water=channel(z)
                    if abs(x-mid)<water+r+4: continue
                    if any(tree.query((x,z))[0]<r+half+.6 for half,tree in streets): continue
                    occupied.append((x,z,r))
                    count-=1
                    yield name,x,z,round(np.degrees(np.arctan2(*normal))),r


def place_objects():
    rnd=Random(357)
    out=[]
    keep=[]
    def put(name,x,z,scale=1,yaw=None,block=0):
        out.append(dict(model=name,x=round(x,2),z=round(z,2),size=round(scale,3),
                        yaw=rnd.randrange(360) if yaw is None else yaw,radius=block))
        if block>=0 and name!="Tuft":
            keep.append((x,z,max(1.95,block+.5)))
    for x,z in BASES:
        keep.append((x,z,60))
    for x,z in SITES:
        keep.append((x,z,10))
    for cross in BRIDGES:
        x,_=river(cross)
        put("Bridge",float(x),cross,1,0,-1)
    for name,x,z,angle,r in [
        ("Farm",18,102,-6,3.6),("Barn",24,112,0,4.1),("Cistern",23,86,0,2.15),
        ("Farm",33,131,-82,3.6),("Barn",50,130,-6,4),("Mill",103,94,8,4),
        ("Hangar",99,125,3,5),("Farm",111,114,8,3.7),("Farm",119,116,-6,3.7),
        ("Cistern",96,135,8,2.3),("Barn",94,91,177,4),("Ruin",100,148,-18,3.1),
        ("Farm",118,198,0,3.7),("Barn",115,207,88,4.1),("Stores",96,180,0,1.7),
        ("Mill",140,124,17,4),("Ruin",166,111,-8,3.2),("Barn",173,116,-8,4.25),
        ("Farm",180,133,-8,3.66),("Ruin",199,124,25,3.1),
        ("Hangar",219,90,-10,5.6),("Cistern",230,101,10,2.3),("Mill",221,64,5,3.6),
        ("Farm",247,73,0,3.6),("Barn",257,81,4,4.3),("Farm",230,67,-8,3.8),
        ("Hangar",262,168,5,5.9),("Cistern",275,142,15,2.4),("Ruin",287,162,5,3.1),
        ("Barn",96,33,15,4.1),("Farm",86,50,11,3.6),("Ruin",139,50,13,3),
        ("Mill",148,203,-7,4),("Farm",160,193,2,3.7),("Stores",179,168,2,2),
        # The clock square, with shops facing the southern ring.
        ("Farm",150,92,180,3.7),("Farm",172,94,158,3.7),
        ("Farm",181,97,151,3.7),("Barn",194,104,159,4.1),
        # Low road cooperative and its yard.
        ("Mill",145,32,176,4),("Barn",158,46,-6,4.1),
        ("Farm",183,45,139,3.7),("Cistern",193,49,8,2.2),
        # Ridge village above the north fields.
        ("Farm",201,225,172,3.7),("Farm",216,238,-14,3.7),
        ("Barn",223,217,-115,4.1),("Mill",227,204,86,4),
        ("Farm",256,204,75,3.7),("Farm",265,188,42,3.7),
        # Freight court, with the wide hangar facing the bypass.
        ("Hangar",292,133,-145,5.8),("Mill",286,104,103,4),
        ("Stores",302,124,13,1.8),("Cistern",279,131,16,2.3),
        # West bank and the wharf lane.
        ("Farm",23,144,-21,3.7),("Barn",22,175,8,4.1),
        ("Farm",95,154,80,3.7),("Stores",84,145,-91,1.8),
        # Upper crossing, ferry village and the high pass.
        ("Farm",109,262,-179,3.7),("Farm",120,262,178,3.7),("Barn",108,278,-130,4.2),
        ("Mill",139,280,93,4),("Farm",33,275,116,3.7),("Barn",23,257,171,4.2),
        ("Farm",105,358,-7,3.7),("Barn",118,342,175,4.2),("Mill",183,323,-159,4),
        ("Stores",186,339,-106,1.7),("Farm",218,293,68,3.7),("Barn",228,289,18,4.2),
        # Northern granaries and the inland freight junction.
        ("Farm",300,318,-81,3.7),("Farm",315,319,98,3.7),("Barn",299,336,-94,4.2),
        ("Mill",320,341,-25,4),("Hangar",337,224,-41,5.9),("Cistern",350,217,138,2.3),
        ("Mill",367,226,152,4),("Stores",345,238,21,1.7),("Farm",387,239,-107,3.7),
        ("Barn",407,235,64,4.2),("Farm",447,308,-100,3.7),("Hangar",419,302,-20,5.9),
        ("Ruin",414,269,133,3.1),("Farm",395,337,-72,3.7),("Mill",417,356,-2,4),
        # Eastern farmsteads and sawmill road.
        ("Farm",380,148,129,3.7),("Barn",399,153,48,4.2),("Cistern",388,175,75,2.3),
        ("Farm",348,92,40,3.7),("Barn",357,87,42,4.2),("Mill",382,77,164,4),
        ("Farm",402,40,-2,3.7),("Farm",308,36,-30,3.7),("Barn",320,43,-21,4.2),
        ("Ruin",451,161,178,3.1),
        ("Farm",333,264,107,3.7),("Mill",312,269,-40,4),("Barn",332,253,-24,4.2),
        ("Farm",474,401,170,3.7),("Mill",484,402,163,4),("Barn",488,426,83,4.2),
        ("Farm",524,236,-15,3.7),("Barn",531,244,21,4),("Hangar",525,253,-81,5.6),
        ("Farm",232,423,-94,3.7),("Barn",216,400,145,4),("Mill",315,462,41,4),
        ("Farm",381,468,70,3.7),("Barn",410,485,-8,4),("Hangar",547,251,130,5.6),
        ("Farm",562,268,99,3.7),("Farm",562,165,80,3.7),("Mill",594,193,-90,4),
        ("Barn",544,43,13,4),("Farm",565,61,145,3.7),("Mill",606,361,35,4),
        ("Farm",207,387,-87,3.7),("Farm",433,125,93,3.7),("Farm",96,461,15,3.7),("Barn",20,431,99,4),("Farm",33,397,-84,3.7),
    ]: put(name,x,z,1,angle,r)
    for style,x,z,yaw,r in [
        ("Windmill",207,463,8,2.5),("Granary",496,406,14,3),("ClockHall",528,220,27,3.5),
        ("Windmill",37,70,-19,2.5), ("Windmill",96,186,24,2.5),
        ("Windmill",234,151,-31,2.5), ("Granary",115,98,177,3),
        ("Granary",287,179,102,3), ("Glasshouse",141,62,17,3.4),
        ("Glasshouse",296,158,-35,3.4), ("ClockHall",148,106,-22,3.5),
        ("Market",49,138,-96,2.46), ("Market",115,142,78,2.46),
        ("Market",248,163,-5,2.46), ("Market",193,127,32,2.46),
        ("Market",155,104,8,2.46),("Market",165,104,4,2.46),
        ("Market",214,224,-67,2.46),("Granary",153,31,174,3),
        ("Glasshouse",208,241,8,3.4),("Granary",284,126,35,3),
        ("Market",123,281,42,2.46),("ClockHall",118,287,50,3.5),
        ("Windmill",46,278,-6,2.5),("Glasshouse",126,337,-93,3.4),
        ("Windmill",252,340,29,2.5),("Market",313,345,81,2.46),
        ("Granary",312,311,102,3),("Glasshouse",347,132,176,3.4),
        ("Windmill",434,54,-22,2.5),("Granary",450,82,19,3),("Windmill",285,248,-61,2.5)]:
        put("Landmark",x,z,1,yaw,r)
        if style!="Windmill": out[-1]["variety"]=style
    # A long commercial spine, short streets round the old square, and
    # smaller settlements where the grain road meets the country lanes.
    towns=[(322,254,49,24),(160,102,40,15),(114,266,32,11),(482,394,38,12),
           (518,236,38,12),(310,328,30,9),(105,122,30,8),(205,228,24,5)]
    for name,x,z,yaw,r in frontages(ROADS,SITES,BASES,towns,out,BRIDGES,river,
            lambda x,z: 87<x<123 and 137<z<163):
        put(name,x,z,1,yaw,r)
    fields,_ = roadmask(2*SPAN)
    verges=fields.filter(ImageFilter.MaxFilter(7))
    def on_lane(x,z):
        return verges.getpixel((int((x+32)*2),int((NORTH-z)*2)))
    for run,(x,z,angle,count) in enumerate([(10,98,0,5),(19,121,0,4),(31,119,-4,5),(34,85,0,6),
                            (44,124,0,5),(56,128,89,4),(75,97,8,5),(100,158,90,3),
                            (92,202,-11,5),(143,102,27,8),(160,141,0,8),(120,163,9,5),
                            (207,96,-8,6),(95,66,11,6),(232,59,0,4),(270,107,78,6)]):
        for i in range(count):
            if i==2: continue
            dx,dz=cos(radians(angle))*i*3.55,-sin(radians(angle))*i*3.55
            if abs(x+dx-river(z+dz)[0])>river(z+dz)[1]+1 and not on_lane(x+dx,z+dz):
                put("SplitRail",x+dx,z+dz,1,angle,1.15)
                if run%3!=1:
                    out[-1]["variety"]="Paling" if run%3==0 else "Paddock"
    # The feeder line follows a road; poles are ordered for the wire renderer.
    for x,z in [(6,89),(20,89),(34,89),(48,90),(60,99),(84,101),(96,101),(110,101),
                (122,102),(136,108),(150,114),(164,118),(178,119),(194,115)]:
        put("Utility",x,z,1,-82,.2)

    mid,rad=river(np.arange(-32,H+44))
    yards,_=farmyards(out,2*SPAN)
    paved,_,_=town_streets(out,fields)
    yards=Image.fromarray(np.maximum(np.asarray(yards),np.uint8(255*(paved>.4))))
    plots=Image.new("L",fields.size)
    for cx,cz,w,h,yaw,_ in FIELDS:
        c,s=cos(radians(yaw)),sin(radians(yaw))
        ImageDraw.Draw(plots).polygon([((cx+c*u-s*v+32)*2,(NORTH-cz-s*u-c*v)*2)
            for u,v in [(-w/2,-h/2),(w/2,-h/2),(w/2,h/2),(-w/2,h/2)]],255)
    reserved=Image.fromarray(np.maximum.reduce([np.asarray(m) for m in (verges,yards,plots)]))
    def valid(x,z,r):
        if not (-22<x<W+22 and -22<z<H+22): return False
        if abs(mid[int(z)+32]-x)<rad[int(z)+32]+1.3: return False
        if reserved.getpixel((int((x+32)*2),int((NORTH-z)*2))): return False
        return not any(abs(x-a)<gap+r and abs(z-b)<gap+r and hypot(x-a,z-b)<gap+r for a,b,gap in keep)

    # Remnants of an orchard frame the two yards. Keep the middle open
    # for construction and the delivery approaches clear to the boundary.
    for a,b in BASES:
        sign=1 if b>H/2 else -1
        for u,v,dx,dz,n in [(-45,-29,1,5.5,11),(26,39,5,-1,6),(-21,-45,5.6,1,6)]:
            for i in range(n):
                x=a+sign*(u+i*dx)
                z=b+sign*(v+i*dz)
                if on_lane(x,z) or abs(x-mid[int(z)+32])<rad[int(z)+32]+3: continue
                if any(hypot(x-j,z-k)<gap+2 for j,k,gap in keep if gap<60): continue
                put("Aspen1" if dx==1 else "Aspen0",x,z,rnd.uniform(.57,.92))

    # A few deliberate cultivated windbreaks and two working orchards.
    for x0,z0,nx,nz in [(10,129,5,3),(109,158,4,4),(125,202,5,3),(197,174,4,3),
                        (261,71,5,3),(219,240,4,3),(40,211,3,5),(173,133,6,2)]:
        for i in range(nx):
            for j in range(nz):
                x=x0+5.6*i+rnd.uniform(-.45,.45)
                z=z0+5.1*j+rnd.uniform(-.45,.45)
                if valid(x,z,1.3): put("Aspen0",x,z,rnd.uniform(.54,.72))
    # Double rows on the long approaches; interrupt at yards and junctions.
    for a,b in [((138,71),(139,92)),((243,172),(236,211)),((115,191),(140,178)),
                ((169,58),(164,87)),((39,142),(43,171)),((265,96),(274,113))]:
        direction=np.subtract(b,a)
        length=np.linalg.norm(direction)
        direction=direction/length
        for step in np.arange(0,length,5.7):
            for side in (-1,1):
                x,z=a+direction*step+side*direction[::-1]*(5.3,-5.3)
                if valid(x,z,.9):
                    put("Aspen1",float(x),float(z),rnd.uniform(.61,.83))
    # Continuous, broken woods follow the ridges. The fingers between
    # adjacent valleys are narrower and denser than the foothills.
    z,x=np.mgrid[:H+1,:W+1]
    rng=np.random.default_rng(1913)
    wood=noise(rng,W+1,H+1,22)*.43+noise(rng,W+1,H+1,71)*.32
    for a,b,length,width,lean in [(21,74,132,33,-.27),(151,320,63,43,.5),
            (179,267,52,24,-.38),(251,457,51,70,-.8),(384,300,74,37,.48),
            (473,192,79,49,-.46),(338,44,66,57,.75),(589,394,97,50,.51),
            (585,116,81,51,-.5),(109,401,52,15,-.4),(261,216,42,25,-.53),
            (247,126,26,32,1),(23,378,81,16,.01),(353,483,35,63,1)]:
        wood+=1.25*np.exp(-((x-a+lean*(z-b))/width)**2-((z-b)/length)**2)
    for _ in range(24200):
        x,z=rnd.uniform(1,W-1),rnd.uniform(1,H-1)
        if wood[int(z),int(x)]<.55 or not valid(x,z,.64): continue
        tree=rnd.choice(("Aspen0","Aspen1","Aspen0") if x<200 or z>390 else
                        ("Fir0","Fir1","Fir2","Fir0"))
        put("Stone" if rnd.random()<.115 else tree,x,z,rnd.uniform(.68,1.34))
    for _ in range(round(620*H/256)):
        x,z=rnd.randrange(W-2),rnd.randrange(H-2)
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
    put("Aspen0",152,102,.51,35)
    put("Aspen1",171,107,.74,70)
    for _ in range(round(3300*AREA_SCALE)):
        x,z = rnd.uniform(-6,W+6),rnd.uniform(-6,H+6)
        if fields.getpixel((int((x+32)*2),int((NORTH-z)*2))): continue
        if abs(x-mid[int(z)+32])<rad[int(z)+32]: continue
        put("Brush" if rnd.random()<.088 else "Tuft",x,z,rnd.uniform(.38,1.16),block=-1)
    for _ in range(98):
        x,z=rnd.uniform(16,73),rnd.uniform(79,134)
        if (hypot(x-40,z-104)>9 and not (91<z<99) and x<mid[int(z)+32]-rad[int(z)+32]):
            put("Tuft",x,z,rnd.uniform(.55,1.04),block=-1)
    # Windblown patches rather than isolated single plants. Append after the
    # authored layout so the deterministic obstacle and road positions stay put.
    for prop in list(out):
        if prop["model"] not in ("Tuft","Stone","SplitRail"): continue
        for _ in range(rnd.randrange(2,6)):
            x=prop["x"]+rnd.gauss(0,.79)
            z=prop["z"]+rnd.gauss(0,.42)
            if not (1<x<W-1 and 1<z<H-1): continue
            if abs(x-mid[int(z)+32])<rad[int(z)+32]+.25: continue
            if fields.getpixel((int((x+32)*2),int((NORTH-z)*2))): continue
            put("Tuft",x,z,rnd.uniform(.33,.92),block=-1)
    # Broken stands of rushes follow the waterline, leaving bridge approaches clear.
    for side in (-1,1):
        for _ in range(round(44*H/256)):
            center=rnd.uniform(3,H-3)
            for _ in range(rnd.randrange(6,18)):
                z=center+rnd.uniform(-2.2,2.2)
                if min(abs(z-b) for b in BRIDGES)<5: continue
                i=int(z)+32
                bank=mid[i]+side*rad[i]
                bank+=(mid[i+1]+side*rad[i+1]-bank)*(z-int(z))
                put("Tuft",bank+side*rnd.uniform(-.31,.68),z,rnd.uniform(.78,1.34),block=-1)
                if (int(z*.6)+side)%4:
                    out[-1]["variety"]="Bulrush"
    # Grass survives under the fence rails and around posts where a mower
    # cannot reach. Respect authored gaps, roads and doors.
    for rail in [p for p in out if p["model"]=="SplitRail"]:
        angle=radians(rail["yaw"])
        for _ in range(rnd.randrange(9,18)):
            u=rnd.uniform(-1.78,1.78)
            v=rnd.gauss(0,.21)
            x=rail["x"]+u*cos(angle)+v*sin(angle)
            z=rail["z"]-u*sin(angle)+v*cos(angle)
            if fields.getpixel((int((x+32)*2),int((NORTH-z)*2))): continue
            if any(hypot(x-a,z-b)<gap+.5 for a,b,gap in keep if gap>3): continue
            put("Tuft",x,z,rnd.uniform(.58,1.26),block=-1)
    # The floodplain, orchards and dry ridges have different plant communities.
    # Repaint existing stems, without changing the collision or clearing map.
    for p in out:
        x,z=p["x"],p["z"]
        if not (0<x<W and 0<z<H): continue
        bank=abs(x-mid[int(z)+32])-rad[int(z)+32]
        patch=sin(.14*x+.26*z)+cos(.23*x-.13*z)
        # Keep the original trunks and their scale. Choose crowns in stands
        # so the orchards, mixed low woods and evergreen hills read apart.
        if p["model"].startswith(("Aspen","Fir")) and bank>8:
            grove=sin(.043*x+.027*z)+cos(.063*z-.021*x)+.2*patch
            if grove>.6: p["model"]="Aspen0" if grove>1.36 else "Aspen1"
            elif grove<-.71: p["model"]="Fir0" if patch>0 else "Fir1"
        if p["model"]=="Aspen0":
            if bank<7.7:
                p["variety"]="Willow"
            elif p["size"]<.67 and patch>.15:
                p["variety"]="Blossom"
        elif p["model"]=="Aspen1" and patch<-.77:
            p["variety"]="Copper"
        elif p["model"]=="Fir0" and patch<.38:
            p["variety"]="Spruce"
        elif p["model"]=="Stone":
            if bank<8 or patch<-.83:
                p["variety"]="Scree"
            elif patch>.37:
                p["variety"]="Ledge"
        elif p["model"]=="Brush" and patch>.22:
            p["variety"]="Briar"
        elif p["model"]=="Tuft":
            if bank<1.3 and patch<-.45:
                p["variety"]="Iris"
            elif 1.3<bank<6 and patch>.62:
                p["variety"]="Fern"
            elif bank>6 and patch>1.47:
                p["variety"]="Goldenrod"
            elif bank>6 and patch< -1.52:
                p["variety"]="Thistle"

    # Place flowers in colonies rather than scattering primary colours evenly.
    blooms=Random(713)
    for p in out:
        if p["model"]!="Tuft" or "variety" in p: continue
        x,z=p["x"],p["z"]
        if abs(x-mid[int(z)+32])<rad[int(z)+32]+1: continue
        bloom=sin(x*.72+z*.19)+cos(z*.64-x*.23)
        if abs(bloom)>1.15 and blooms.random()<.62:
            p["variety"]="Poppy" if bloom<0 else "Daisy"

    out[:]=[p for p in out if p["model"] not in ("Tuft","Brush") or not
            yards.getpixel((int((p["x"]+32)*2),int((NORTH-p["z"])*2)))]

    # Keep the survey clear of every trunk and drive before planting.
    blocked=Image.fromarray(np.maximum(np.asarray(fields),np.asarray(yards)))
    draw=ImageDraw.Draw(blocked)
    for x,z,gap in keep:
        a,b=(x+32)*2,(NORTH-z)*2
        r=gap*2
        draw.ellipse((a-r,b-r,a+r,b+r),255)
    blocked=blocked.filter(ImageFilter.MaxFilter(3))
    parcels=allotments(blocked)
    # Mown grass and flowers survive along the banks between tenancies.
    meadow=np.ones((SPAN*2,SPAN*2),bool)
    wild=len(out)
    for (cx,cz,w,h,yaw,k),top,left,edge in parcels:
        rows,cols=edge.shape
        meadow[top:top+rows,left:left+cols][edge>.4]=False
        c,s=cos(radians(yaw)),sin(radians(yaw))
        crop=PLANTING.get((cx,cz),"Grain")
        # Broken, low hedges on the unploughed side of a boundary.
        for j,i in zip(*np.where((edge>-.43)&(edge<.18))):
            x,z=(left+i+.5)/2-32,NORTH-(top+j+.5)/2
            if not (1<x<W-1 and 1<z<H-1) or blocked.getpixel((left+i,top+j)): continue
            if abs(x-mid[int(z)+32])<rad[int(z)+32]+1.5: continue
            if sin(x*.19+z*.13)+cos(z*.32-x*.27)<.47 or rnd.random()>.42: continue
            put("Brush" if rnd.random()<.36 else "Tuft",x,z,rnd.uniform(.56,1.19),block=-1)
            if out[-1]["model"]=="Brush": out[-1]["variety"]="Briar"
        if k==3: continue
        # Restrict planting to the uncut passes. Follow the same drill phase
        # as the shader, even where the field extends past the original core.
        u0=2-w*.5
        dx=(left+np.array([0,cols]))/2-32-cx
        dz=NORTH-(top+np.array([0,rows]))/2-cz
        row=3/3.25
        across=(dx*c+dz[:,None]*s-u0)/row
        along=dz[:,None]*c-dx*s
        for u in u0+row*np.arange(np.ceil(across.min()),np.ceil(across.max())):
            if abs(abs((u+3.6)%7.2-3.6)-.91)<.4 or u>harvest(cx,w,k): continue
            v=np.arange(along.min(),along.max(),1.07)+rnd.random()
            xs,zs=cx+c*u-s*v,cz+s*u+c*v
            i=((xs+32)*2).astype(int)-left
            j=((NORTH-zs)*2).astype(int)-top
            inside=(i>=0)&(i<cols)&(j>=0)&(j<rows)&(xs>1)&(zs>1)&(xs<W-1)&(zs<H-1)
            for x,z,d in zip(xs[inside],zs[inside],edge[j[inside],i[inside]]):
                if d<headland(cx) or blocked.getpixel((int((x+32)*2),int((NORTH-z)*2))): continue
                vigour=.94+.13*sin(x*.34+z*.15)+.085*cos(z*1.28-x*.43)
                bearing=-yaw+rnd.choice((0,180))+rnd.uniform(-6,6)
                put("Tuft",x,z,vigour+rnd.uniform(-.1,.1),round(bearing,2),block=-1)
                out[-1]["variety"]=crop
    out[:wild]=[p for p in out[:wild] if p["model"] not in ("Tuft","Brush") or
            meadow[int((NORTH-p["z"])*2),int((p["x"]+32)*2)]]
    # Piers start at the zero contour and point towards the channel.
    for z,side,house in [(123,1,True),(157,-1,False),(164,1,True),(243,1,False),
                         (281,1,True),(317,-1,False),(364,1,True)]:
        x=mid[z+32]+side*rad[z+32]
        out[:]=[p for p in out if not (p["model"]=="Tuft" and
                abs(p["z"]-z)<2.25 and -.72<(x-p["x"])*side<4.99)]
        put("Landing",x,z,1,-90*side,-1)
        if house: out[-1]["variety"]="NetLoft" if z==123 else "Boathouse"

    # Road furniture follows spline tangents. Keep crossroads, driveways,
    # bridge decks and existing solid scenery clear.
    for width,route in ROADS:
        if width<3.1: continue
        points=path(route)
        for j in range(16,len(points)-5,128):
            dx,dz=points[j+4]-points[j-4]
            length=hypot(dx,dz)
            if length<.1: continue
            side=(-1)**(j//128)
            x,z=points[j]+np.array([dz,-dx])*side*(width*.5+.48)/length
            if not (2<x<W-2 and 2<z<H-2): continue
            if abs(x-mid[int(z)+32])<rad[int(z)+32]+5: continue
            pixel=(int((x+32)*2),int((NORTH-z)*2))
            if fields.getpixel(pixel) or yards.getpixel(pixel): continue
            if any(hypot(x-a,z-b)<gap+.25 for a,b,gap in keep): continue
            sign=j//128%5==2
            bearing=np.degrees(np.arctan2(dx,dz))+(90 if sign else 0)
            put("Waypost",x,z,1,round(float(bearing),1),-1)
            if sign: out[-1]["variety"]="Fingerpost"
    out=[p for p in out if p["model"]!="Brush" or
         all(hypot(p["x"]-a,p["z"]-b)>60 for a,b in BASES)]
    plant_verges(out,HOME,ROADS,fields,yards,meadow,river)
    return out,parcels


def plant_verges(props,home,roads,lanes,yards,meadow=None,channel=None):
    """Stretches of low, clearable scrub on the uncut side of lanes."""
    rng=Random(362)
    occupied=Image.fromarray(np.maximum(np.asarray(yards),np.asarray(lanes))).filter(ImageFilter.MaxFilter(5))
    camps=(home,(W-home[0],H-home[1]))
    for width,nodes in roads:
        points=path(nodes,BRIDGES if channel else [],channel)
        for i in range(10,len(points)-10,53):
            x,z=points[i]
            distance=min(hypot(x-a,z-b) for a,b in camps)
            if rng.random()>(.86 if distance<51 else .17): continue
            side=rng.choice((-1,1))
            for j in range(i,min(len(points)-2,i+rng.randrange(15,72)),5):
                dx,dz=points[j+1]-points[j-1]
                step=side*(width*.5+rng.uniform(1,2.3))/max(.01,hypot(dx,dz))
                a,b=points[j]+(dz*step,-dx*step)
                if not (2<a<W-2 and 2<b<H-2): continue
                if channel:
                    center,water=channel(b)
                    if abs(a-center)<water+2: continue
                pixel=int((a+32)*2),int((NORTH-b)*2)
                if occupied.getpixel(pixel) or meadow is not None and not meadow[pixel[::-1]]: continue
                shrub=rng.random()<.61
                p=dict(model="Brush" if shrub else "Tuft",x=round(a,2),z=round(b,2),
                       yaw=rng.randrange(360),size=round(rng.uniform(.43,.84) if shrub else 1.13,2),radius=-1)
                if not shrub: p["variety"]=rng.choice(("Thistle","Goldenrod","Daisy"))
                props.append(p)


def materials(folder):
    """Optional refresh with python -I Art/ground.py <Poly Haven source folder>.
    Use the 1k JPG diffuse and OpenGL normal pairs, named <id>_{Diffuse,nor_gl}.jpg.
    Bake the fixed afternoon micro-shading here to save four fetches per pixel.
    """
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
        image(color*136).resize((512,512),Image.Resampling.LANCZOS).save(hud.FIELD/f"{tile}.png")


def saturate(a):
    return np.clip(a,0,1)


def farmyards(props,n,home=HOME,routes=ROADS,bridges=BRIDGES,channel=river):
    """Paint in building space, with swept approaches to nearby roads."""
    yards=Image.new("L",(n,n))
    tracks=Image.new("L",(n,n))
    pad,ruts=ImageDraw.Draw(yards),ImageDraw.Draw(tracks)
    roads=np.concatenate([path(route,bridges,channel) for _,route in routes])
    unit=n/SPAN
    def pixels(points):
        return list(map(tuple,((np.asarray(points)*(1,-1)+(32,NORTH))*unit).round().astype(int)))
    if home==HOME:
        for lot in COMMONS:
            pad.polygon(pixels(lot),230)
    def drive(route,wear):
        pad.line(pixels(route),wear,round(unit*2.75))
        normal=np.gradient(route,axis=0)[:,::-1]*(1,-1)
        normal/=np.maximum(.001,np.linalg.norm(normal,axis=1,keepdims=True))
        for sign in (-1,1):
            ruts.line(pixels(route+sign*.76*normal),210,max(1,round(unit*.32)))
    # Follow the actual freight spur into a turning yard. Feather a less
    # travelled service loop into the grass outside the building footprint.
    for side,(a,b) in enumerate([home,(W-home[0],H-home[1])]):
        def local(u,v):
            return a+(-u if side else u),b+(v if b>H/2 else -v)
        pad.polygon(pixels([local(*p) for p in [(-11,9),(-12,1),(-8,-7),
            (5,-10),(9,-7),(8,4),(4,8)]]),187)
        for nodes,wear in [([(-10,14),(-10,10),(-7,7),(3,7),(8,4),(8,-5),
                              (5,-9),(-5,-9),(-10,-4),(-10,10)],207),
                           ([(-9,-6),(-15,-13),(-21,-14),(-25,-10),(-25,-4),(-17,2),(-10,9)],86)]:
            drive(path([local(*p) for p in nodes],[]),wear)
    for prop in props:
        name=prop["model"]
        if name not in ("Barn","Farm","Mill","Hangar","Cistern","Ruin","Landmark"): continue
        center=np.array([prop["x"],prop["z"]])
        yaw=radians(prop["yaw"])
        front=np.array([-sin(yaw),-cos(yaw)])
        side=np.array([cos(yaw),-sin(yaw)])
        r=prop["radius"]
        pad.polygon(pixels([center+r*(a*side+b*front) for a,b in
                     [(-1,-1),(1,-1),(1.1,.91),(.48,1.55),(-.61,1.5),(-1.1,.84)]]),215)
        if name in ("Cistern","Ruin") or prop.get("variety") in ("CourtWall","YardWall","KilnStack"): continue
        door=center+front*r
        delta=roads-door
        # Never cut back through the facade to reach a closer road behind it.
        distance=np.where(delta@front>-.1,np.sum(delta**2,axis=1),np.inf)
        index=distance.argmin()
        if not 1<distance[index]<18**2: continue
        t=np.linspace(0,1,36)[:,None]
        route=door+front*min(8,distance[index]**.5)*t*(1-t)+delta[index]*t*t
        if channel:
            middle,width=channel(route[:,1])
            if np.any(abs(route[:,0]-middle)<width+1.5): continue
        drive(route,172)
    return yards,tracks


def landform(heights,n):
    """Sample the metre grid at atlas texel centres, including the mist border."""
    def project(data):
        padded=np.pad(data[::-1],((NORTH-H,NORTH-H),(32,32)),mode="edge")
        return np.asarray(Image.fromarray(padded.astype("f")).resize(
            (n,n),Image.Resampling.BILINEAR,box=(.5,.5,SPAN+.5,SPAN+.5)))
    # Height relative to the local watershed. A depression on a high shelf
    # still catches runoff, whereas the crown of a low ridge will dry out.
    basin=gaussian_filter(heights,10,mode="nearest")-heights
    return project(heights),project(np.hypot(*np.gradient(heights))),project(np.tanh(basin*1.85))


def cover_map(filename,size,straw,gravel,rows,bearing,folder=OUT):
    # Only albedo needs the full 4K. Average the continuous weights separately
    # so the image resampler never treats the packed bearing as transparency.
    def weight(data):
        return image(data*255).resize((size,size),Image.Resampling.BOX)
    direction=image(bearing).resize((size,size),Image.Resampling.NEAREST)
    Image.merge("RGBA",(weight(straw),weight(gravel),weight(rows),direction)).save(folder/filename)


def tussocks(n,seed):
    # Ragged clumps between the two-metre scans and the broad pasture tint.
    # Keep both isolated seed heads and the darker gaps between tufts.
    rng=np.random.default_rng(seed)
    grass=noise(rng,n,n,952,1323)*.65+noise(rng,n,n,2410,1845)*.54
    grass+=rng.uniform(-.43,.43,(n,n)).astype("f")
    return np.tanh(1.6*grass)


def survey_masks(parcels,unit,west,north):
    for plot,top,left,edge in parcels:
        y=round((north-NORTH+top/2)*unit)
        x=round((left/2-32-west)*unit)
        h,w=(round(a*unit/2) for a in edge.shape)
        mask=Image.fromarray(edge).resize((w,h),Image.Resampling.BILINEAR)
        yield plot,y,x,np.asarray(mask)


def surface(heights,props,parcels,rng):
    # Ground RGB stores the landscape tint; alpha selects exposed soil.
    n=4096
    def patch(cells):
        return noise(rng,n,n,cells)
    def mask(layer,metres):
        return np.asarray(layer.filter(ImageFilter.GaussianBlur(metres*unit)),dtype="f")/255
    unit=n/SPAN
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit-32
    z=NORTH-(np.arange(n,dtype="f")[:,None]+.5)/unit
    middle,width=river(z)
    shore=abs(x-middle)-width
    fine=patch(658)*.62+patch(358)*.48+patch(139)*.39
    broad=patch(12)*.78+patch(36)*.65+patch(88)*.48
    alt,slope,basin=landform(heights,n)
    runoff=saturate(.39+basin*.57-alt*.041-broad*.17+fine*.15)
    dry=saturate(.47+broad*.36+fine*.29-runoff*.54+slope*.32)
    tuft=tussocks(n,43)
    exposure=1+broad*.065+fine*.075+patch(264)*.045+patch(1670)*.048-basin*.079+tuft*.107
    tint=rgb("47603a")+(rgb("b9a86a")-rgb("47603a"))*dry[:,:,None]
    # Meadow macro colour from its own seed, so every other baked noise is
    # unchanged: lush hollows of deep green, sun-dried olive swells and
    # sparse sorrel and clover drifts, at 5-40 m, the scale a player sees.
    own=np.random.default_rng(6113)
    lush=noise(own,n,n,9)*.55+noise(own,n,n,23)*.45+noise(own,n,n,61)*.25
    tint+=(rgb("3f5b30")-tint)*saturate(lush*1.3)[:,:,None]*.42
    tint+=(rgb("8f8a4c")-tint)*saturate(-lush*1.3)[:,:,None]*.3
    drift=saturate((noise(own,n,n,140)*.6+noise(own,n,n,37)*.5+tuft*.26-.42)*4)
    tint+=(rgb("7a6a40")-tint)*drift[:,:,None]*.22
    del lush,drift,alt,basin
    # A soft verge around the real road and yard outlines keeps the crop
    # setback continuous even on the inside of a bend or at a junction.
    yards,access=farmyards(props,n)
    road,tracks=roadmask(n,verge=True)
    verge=np.maximum(mask(road,.93),mask(yards,.84))
    soil=np.zeros_like(dry)
    rows=np.zeros_like(dry)
    angle=np.full_like(dry,128)
    for (cx,cz,w,h,yaw,k),top,left,edge in survey_masks(parcels,unit,-32,NORTH):
        section=np.s_[top:top+edge.shape[0],left:left+edge.shape[1]]
        c,s=cos(radians(yaw)),sin(radians(yaw))
        u=(x[:,section[1]]-cx)*c+(z[section[0]]-cz)*s
        edge=np.minimum(edge,5-26*verge[section])+.19*fine[section]+.09*tuft[section]
        cut=saturate(edge*1.65+.24)
        # Paired wheel tracks sweep into the headland before the last row.
        turn=saturate((5-edge)/3.2)
        offset=u+np.sin(u*.39+cz)*turn**2*1.5+.09*fine[section]
        lane=abs((offset+3.6)%7.2-3.6)
        wheel=np.minimum(abs(lane-.91)+turn**3,abs(abs(edge-2.05)-.91))
        worn=saturate(1-wheel*3.9+fine[section]*.34)*saturate(edge-.4)
        # Each third drill carries a planted strip. Keep broader differences
        # between passes after individual stalks become sub-pixel.
        first=2-w*.5
        drill=np.cos((u-first)*(2*pi*3.25/3))
        passes=np.cos(u*(pi/3.6))*.047+np.sin(u*(pi/1.8)+.4)*.028
        ripeness=broad[section]*.32+fine[section]*.22-runoff[section]*.64+.16
        color,straw=CROP_TINT.get(PLANTING.get((cx,cz)),
                                  (("a39555","be9e62","7f8748","826348")[k],(.68,.95,.32,.08)[k]))
        bare=saturate((headland(cx)-edge)*1.6+.4)
        if k!=3:
            bare=np.maximum.reduce([bare,worn,saturate(u-harvest(cx,w,k)+.4+fine[section]*.21)])
        # Dry cut stubble and open soil replace standing stems on all
        # harvested strips, including the unmarked grain plots.
        color=rgb(color)+ripeness[:,:,None]*[26,10,-7]
        if k!=3:
            # Short stubble keeps some of the field colour at the margins.
            cut_straw=.61+.23*cos(cz)+.16*runoff[section]
            color+=(rgb("c7ab70")-color)*(bare*cut_straw)[:,:,None]
        exposed=1 if k==3 else bare*(.56+.19*runoff[section])
        exposure[section]*=1+cut*(passes+(.071-.041*bare)*drill-.16*worn)-.07*saturate(1-abs(edge+.22)*1.7)
        tint[section]+=(color-tint[section])*cut[:,:,None]
        dry[section]+=(saturate(straw+.27*ripeness+.4*bare)-dry[section])*cut
        soil[section]+=(exposed-soil[section])*cut
        rows[section]*=1-cut
        rows[section]+=saturate(edge-.46)*(.56,.68,.46,1)[k]*(1-bare)
        # Six bits of heading and two bits of drill phase place each crest
        # within 4 cm of the row planted by place_objects().
        phase=round((cx*c+cz*s+first)*3.25*4)%4
        angle[section][edge>-.4]=4*(32+yaw)+phase

    woods=Image.new("L",(n,n))
    del verge
    contact=Image.new("L",(n,n))
    footing=Image.new("L",(n,n))
    stamp_woods,stamp_contact=map(ImageDraw.Draw,(woods,contact))
    stamp_footing=ImageDraw.Draw(footing)
    for item in props:
        name=item["model"]
        if name in ("Tuft","Bridge","Landing"): continue
        a,b=(item["x"]+32)*unit,(NORTH-item["z"])*unit
        if name=="SplitRail":
            yaw=radians(item["yaw"])
            dx,dz=1.72*unit*cos(yaw),1.72*unit*sin(yaw)
            stamp_contact.line((a-dx,b-dz,a+dx,b+dz),155,3)
            for s in (-1,1):
                px,pz=a+s*dx,b+s*dz
                stamp_contact.ellipse((px-2,pz-2,px+2,pz+2),255)
            continue
        tree=name.startswith(("Fir","Aspen"))
        r=unit*(.22 if name=="Waypost" else max(item["radius"],item["size"]*(1.56 if tree else .84)))
        stamp_contact.ellipse((a-r,b-r,a+r,b+r),255)
        if not tree and name!="Brush":
            # The skirt follows the footprint of the walls, not the plot circle.
            f=r*(.72 if item["radius"]>2.2 else 1)
            stamp_footing.ellipse((a-f,b-f,a+f,b+f),255)
        if tree:
            stamp_woods.ellipse((a-r,b-r,a+r,b+r),255)
    litter=saturate(mask(woods,.97)*(1.47+fine*.43))
    # A tight dark contact line and a wide soft skirt: buildings, poles and
    # stones sit in the ground instead of on it.
    exposure*=1-.17*mask(contact,.8)-.045*litter-.2*mask(footing,1.46)-.09*mask(footing,3.9)
    soil=np.maximum(soil,litter*.77)
    tint+=(rgb("68583f")-tint)*litter[:,:,None]
    lane=saturate(mask(road,.28)*(1.23+fine*.3)-.11)
    rut=np.maximum(mask(tracks,.18),mask(access,.17))*saturate(.71+fine*.44+tuft*.27)
    shoulder=saturate(mask(road,.86)-lane)
    berm=saturate(mask(tracks,.47)-rut)
    silt=deposits(x,z,middle,shore)
    bank=saturate(1.59-shore*.82+fine*.62+silt*1.75)
    wet=saturate(1.22-shore*1.42+fine*.32)
    apron=saturate(mask(yards,.62)*(1+fine*.52))
    earth=np.maximum(np.maximum(lane,bank),apron)
    # Loose aggregate collects on lane edges and above the wet bank. The
    # compacted wheel paths are finer, with darker pockets of damp earth.
    loose=saturate(.65+fine*.49+broad*.25+tuft*.31)
    gravel=saturate(shoulder*1.42+berm+bank*(1-wet)*.84+apron*.67)*loose
    tint+=(rgb("b79b76")-tint)*earth[:,:,None]
    tint+=(rgb("938978")-tint)*gravel[:,:,None]
    tint+=(rgb("c2aa7c")-tint)*silt[:,:,None]
    damp=saturate(wet+rut*saturate(.13+runoff*.78-fine*.5-broad*.25))
    tint+=(rgb("695441")-tint)*damp[:,:,None]*.68
    # Patches of newly rolled stone and washed-out depressions in wheel tracks.
    patchwork=saturate((broad*.58+fine*.19-.14)*3)*lane
    hollows=saturate((runoff-.48-broad*.32+fine*.29-slope)*5)*rut
    gravel=np.maximum(gravel,patchwork*.77)
    tint+=(rgb("918472")-tint)*patchwork[:,:,None]*.74
    tint+=(rgb("615d51")-tint)*hollows[:,:,None]
    # A broad stone pavement runs from door to door in town. Country lanes
    # keep the grass crown. Wear through the paving at the last houses.
    paved,street,edge=town_streets(props,road)
    finish=paved*saturate(1.12+.24*fine)
    curb=rgb("bba88a")+edge[:,:,None]*56
    setts=rgb("817666")+(fine*14+tuft*8)[:,:,None]
    tint+=(np.where(street[:,:,None],setts,curb)-tint)*finish[:,:,None]
    gravel=np.maximum(gravel,finish*.88)
    earth=np.maximum(earth,finish)
    exposure*=1+finish*(.21*edge-.09*rut)
    del paved,street,edge,curb,setts,finish
    # Staggered stone courses distinguish each civic square from the lanes.
    square=Image.new("L",(n,n))
    for plaza in COMMONS:
        ImageDraw.Draw(square).polygon([((a+32)*unit,(NORTH-b)*unit) for a,b in plaza],255)
    left,top,right,bottom=square.getbbox()
    area=np.s_[top-6:bottom+6,left-6:right+6]
    paving=mask(square,.38)[area]*(1-.79*lane[area])
    sx,sz=x[:,area[1]],z[area[0]]
    u,v=sx+.16*sz,sz-.16*sx
    course=np.floor(v/.53)
    block=u/.93+.5*(course%2)
    seam=np.minimum(.465-.93*abs(block%1-.5),.265-abs(v%.53-.265))
    stone=.95+.055*np.sin(np.floor(block)*37+course*17)+.12*fine[area]-.24*saturate(1-seam*14)
    tint[area]+=(rgb("a79f8b")*stone[:,:,None]-tint[area])*paving[:,:,None]
    gravel[area]*=1-.74*paving
    exposure*=1-.24*hollows+.093*patchwork-.18*shoulder
    exposure*=1+berm*.17-rut*(.16+.08*gravel)-wet*.18-.06*bank
    # The open building sites used to be hay meadows. Leave broad,
    # alternating swaths with uncut margins where the grass meets the yard.
    for a,b in BASES:
        u=x-a+.24*(z-b)+1.7*np.sin((z-b)*.12)
        v=z-b-.24*(x-a)
        edge=np.minimum(48-abs(u+.23*v),36-abs(v)) + broad*4+fine
        hay=saturate(edge*.23)*(1-earth)*(1-gravel)
        swath=np.sin(u*1.36)+.36*np.sin(u*2.72+.4)
        tint+=(rgb("bcac70")-tint)*(hay*(.28+.062*swath))[:,:,None]
        dry+=hay*(.65-dry)
        exposure*=1+hay*.02*swath
    ground=tint*exposure[:,:,None]
    atlas=image(ground)
    atlas.putalpha(image(255*np.maximum(soil,earth)))
    atlas.save(OUT/"Ground.png")
    rows*=saturate(.78+fine*.51)*(1-np.maximum(earth,gravel))
    cover_map("Cover.png",2880,dry,gravel,rows,angle)


def far_cover(props,filename="Canopy.png",folder=OUT):
    # Real trees remain visible at full zoom. Only the local sky occlusion
    # remains under the crown, within the area erased when a tree falls.
    n=2048
    unit=n/SPAN
    shade=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(shade)
    widths={"Willow":2.62,"Copper":2.26,"Blossom":2.14,"Spruce":1.99}
    for prop in props:
        name=prop["model"]
        if not name.startswith(("Fir","Aspen")): continue
        x,y=unit*(prop["x"]+32),unit*(NORTH-prop["z"])
        radius=widths.get(prop.get("variety"),1.72 if name.startswith("Fir") else 2.04)
        r=unit*prop["size"]*radius
        stamp.ellipse((x-r,y-r,x+r,y+r),235)
    shade.filter(ImageFilter.GaussianBlur(.52*unit)).save(folder/filename)


def export(name,home,props,sites,roads,bridges,channel,heights,folder=OUT):
    levels=np.rint(heights*100)
    if levels.shape!=(H+1,W+1) or not ((levels>=-32768)&(levels<=32767)).all():
        raise ValueError(f"{name} needs a {W+1} by {H+1} grid of signed 16-bit centimetres")
    mid,width=channel(np.arange(H+1)) if channel else (np.array([]),np.array([]))
    # One bit per metre cell, south row first. Sample the same splines and
    # widths as the painted surface, before adding gravel or grassy verges.
    lanes,_=roadmask(2*SPAN,roads=roads,crossings=bridges,channel=channel)
    road=np.asarray(lanes)[2*(NORTH-H):2*NORTH,64:64+2*W][::-1]
    cells=road.reshape(H,2,W,2).mean(axis=(1,3))>=128
    layout={"home":dict(x=home[0],y=home[1]),"props":props,"relays":[dict(x=x,y=z) for x,z in sites],
            "roads":base64.b64encode(np.packbits(cells,bitorder="little")).decode("ascii"),
            "bridges":bridges,"middle":mid.round(3).tolist(),"halfWidth":width.round(3).tolist()}
    # Finish both staged files before replacing either half of the survey.
    with hud.output(folder/(name+".json")) as survey, hud.output(folder/(name+"Heights.bytes")) as samples:
        survey.write_text(json.dumps(layout,separators=(",",":")),encoding="utf8")
        samples.write_bytes(levels.astype("<i2").tobytes())
    print(name,len(props),"objects,",levels.size,"height samples")

def bake():
    rng=np.random.default_rng(2757)
    props,parcels=place_objects()
    check_districts(props)
    heights=relief(rng,props)
    mid,width=river(np.arange(H+1))
    export("Vale",HOME,props,SITES,ROADS,BRIDGES,river,heights)
    surface(heights,props,parcels,rng)
    if len(sys.argv)>1:
        materials(Path(sys.argv[1]))

    # Orthographic plan. All relief, roads, wood lines and building footprints
    # come from the same dataset used to make the terrain, not a second map.
    n=4*W
    def plan(x,z): return round(x*4),round((H-z)*4)
    x=np.arange(n,dtype="f")[None,:]/4
    z=H-np.arange(4*H,dtype="f")[:,None]/4
    mx,radius=river(z)
    shore=abs(x-mx)-radius
    reliefmap=np.asarray(Image.fromarray(heights[::-1]).resize((n,4*H)),dtype="f")
    slope=np.gradient(reliefmap,axis=0)-np.gradient(reliefmap,axis=1)
    # Use the same plot boundaries and canopy footprints at both map scales.
    # Ink the wood lines as groups so they're legible even on the small chart.
    land=Image.new("RGB",(n,4*H),"#7b8566")
    for (cx,cz,w,h,yaw,k),top,left,edge in survey_masks(parcels,4,0,H):
        crop=PLANTING.get((cx,cz))
        ink="#"+CROP_TINT[crop][0] if crop else ["#939159","#ab9866","#889361","#907957"][k]
        rect=(left,top,left+edge.shape[1],top+edge.shape[0])
        land.paste("#596a46",rect,Image.fromarray(edge>0))
        land.paste(ink,rect,Image.fromarray(edge>.62))
    d=ImageDraw.Draw(land)
    for lot in COMMONS:
        d.polygon([plan(*corner) for corner in lot],"#a69979",outline="#71694f",width=2)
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
        if item["model"]=="Landing":
            a,b=plan(item["x"],item["z"])
            tip=a+13*(1 if item["yaw"]>0 else -1)
            d.line((a,b,tip,b),"#ebd69e",6)
            d.line((tip,b-6,tip,b+6),"#ebd69e",4)
            if item.get("variety") in ("Boathouse","NetLoft"):
                d.rectangle((a-6,b-6,a+6,b+6),"#c38357",outline="#38413b",width=2)
            continue
        if item["model"]=="Landmark":
            a,b=plan(item["x"],item["z"])
            style=item.get("variety","Windmill")
            ink,paper="#24312e","#ffe4ac"
            if style=="ClockHall":
                d.ellipse((a-13,b-13,a+13,b+13),paper,outline=ink,width=3)
                d.line((a-6,b-4,a,b,a,b-8),ink,3)
            elif style=="Windmill":
                for color,width in ((ink,8),(paper,4)):
                    for s in (-1,1): d.line((a-10,b-10*s,a+10,b+10*s),color,width)
            elif style=="Granary":
                for x,y in ((-6,4),(6,4),(0,-6)):
                    d.ellipse((a+x-6,b+y-6,a+x+6,b+y+6),paper,outline=ink,width=2)
            else:
                d.rectangle((a-10,b-8,a+10,b+8),paper,outline=ink,width=2)
                for x in (-6,0,6):
                    d.line((a+x,b-6,a+x,b+6),"#b15b41" if style=="Market" else "#59868a",3)
            continue
        if item["radius"]<=2.2: continue
        a,b=plan(item["x"],item["z"])
        w,h={"Hangar":(13,20),"Barn":(12,11),"Farm":(9,9),"Mill":(10,9)}.get(item["model"],(9,7))
        angle=radians(item["yaw"])
        c,s=cos(angle),sin(angle)
        d.polygon([(a+x*c-y*s,b+x*s+y*c) for x,y in [(-w,-h),(w,-h),(w,h),(-w,h)]],
                  "#e1d9b9",outline="#242a2a",width=3)
        d.line((a-w*c,b-w*s,a+w*c,b+w*s),"#a47955",2)
    for a,b in map(lambda p:plan(*p),SITES):
        d.rectangle((a-11,b-8,a+11,b+8),"#e1d9b9",outline="#242a2a",width=3)
    for cross in BRIDGES:
        a,b=plan(mid[cross],cross)
        d.rectangle((a-42,b-9,a+42,b+9),"#ffedc0",outline="#171e1c",width=4)
    hud.save(chart.resize((640,512),Image.Resampling.LANCZOS),OUT/"Chart.png")
    far_cover(props)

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
    image(np.stack([124+glint*26,137+curl*17,142+curl*34],axis=2)).save(hud.FIELD/"Grit.png")
    y,x = np.mgrid[-1:1:512j,-1:1:512j]
    alpha=.91-np.hypot(x,y)+patch(5)*.27+patch(12)*.16+patch(28)*.11+patch(64)*.06
    alpha*=np.clip((.97-np.hypot(x,y))*5,0,1)
    image(255*np.sqrt(np.clip(alpha,0,1))).save(hud.FIELD/"Vapour.png")


if __name__=="__main__":
    bake()
