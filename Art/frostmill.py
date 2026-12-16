"""Frostmill reservoir, rail villages and timber roads. Bake with ground.py."""
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import PchipInterpolator
from scipy.ndimage import distance_transform_edt

from ground import W, H, NORTH, SPAN, OUT, export, farmyards, frontages, landform, path, roadmask, saturate, town_streets
from hud import SNOW_CHART
from paint import noise, image

HOME = (200,74)
BASES = (HOME,(W-HOME[0],H-HOME[1]))
SITES = [(234,173),(293,256),(411,330)]
BRIDGES = [82,205,314,436]
# Straight narrows for the decks, with open water between them. The timber
# lighter passes the quay at 154 and under the railway at 174.
bank = PchipInterpolator(
    [0,35,73,90,127,151,160,174,197,213,245,279,306,322,351,395,428,444,484,512],
    [103,91,86,86,52,68,68,67,85,85,120,173,190,190,246,274,308,308,294,273])
width = PchipInterpolator(
    [0,34,76,88,124,151,174,199,211,246,271,298,308,320,346,375,400,430,442,487,512],
    [12,17,6.3,6.3,13,9,8,6.3,6.3,31,46,13,6.3,6.3,32,56,46,6.3,6.3,21,14])


def river(z):
    return bank(z),width(z)


ROADS = [
    # Station forecourt, the lower switchback and the south gate.
    (4.8,[(-32,97),(38,84),(66,82),(101,82),(142,87),(164,111),(164,135)]),
    (4.1,[(128,141),(126,114),(142,87),(176,61),(216,61),(274,82),(355,73),(424,108),
          (478,119),(547,96),(669,102)]),
    (4.3,[(190,-20),(190,60)]),
    (3.1,[(85,154),(97,157),(108,162),(127,162)]),
    (5.3,[(185,148),(230,148),(265,167),(289,203),(319,226),(342,265),(388,288),
          (426,330),(485,351),(541,335),(591,281),(670,260)]),
    (3.5,[(185,177),(185,148),(211,110),(274,82)]),
    (3.6,[(164,175),(170,213),(216,237),(262,226),(289,203)]),
    (4.1,[(-22,232),(37,209),(67,205),(106,205),(128,191),(128,162)]),
    (3.2,[(106,205),(137,212),(170,213)]),
    # A logging road on the far bank serves both reservoir crossings.
    (3.5,[(38,84),(22,136),(37,209),(57,257),(49,322),(84,370),(94,433),(51,536)]),
    (4.5,[(49,322),(100,310),(170,314),(212,314),(248,310),(289,282),(296,260),(319,226)]),
    (3.8,[(216,237),(246,273),(248,310)]),
    (3.1,[(296,260),(298,284),(325,295),(342,265)]),
    (3.2,[(325,295),(368,312),(405,368),(397,410),(420,451)]),
    (4.6,[(94,433),(140,445),(184,390),(212,406),(256,428),(283,436),(329,436),
          (377,444),(420,451),(483,451),(541,421),(582,425),(675,465)]),
    (4.3,[(450,452),(450,535)]),
    (3.2,[(100,310),(126,346),(181,373),(184,390)]),
    (3.2,[(212,406),(205,456),(237,533)]),
    # A horseshoe at the quarry, with a single climb up to the lift.
    (4.1,[(355,73),(381,39),(431,43),(448,88),(424,108)]),
    (3.3,[(448,88),(480,80),(516,59),(529,-24)]),
    (4.2,[(424,108),(411,168),(366,204),(342,265)]),
    (3.1,[(366,204),(335,223),(304,240),(296,260)]),
    # Ironworks sits between two long terraces. Beyond the last row of
    # sheds the road bends into the pass and follows the mountain east.
    (3.9,[(426,330),(460,314),(488,319),(511,336),(541,335)]),
    (3.4,[(488,319),(485,351),(507,387),(541,421)]),
    (4.1,[(478,119),(487,193),(467,249),(460,314)]),
    (3.5,[(366,204),(405,242),(467,249),(527,264),(591,281)]),
    (3.3,[(547,96),(599,115),(622,195),(591,281),(586,362),(582,425)]),
    (3.1,[(541,421),(518,496),(534,541)]),
]


def snow_cover(heights,props,rnd,filename,roads,crossings,home=HOME):
    trees=Image.new("L",(SPAN*3,SPAN*3))
    stamp=ImageDraw.Draw(trees)
    for p in props:
        if not p["model"].startswith("Fir"): continue
        a,b=(p["x"]+32)*3,(NORTH-p["z"])*3
        r=p["size"]*6
        stamp.ellipse((a-r,b-r,a+r,b+r),rnd.randrange(120,242))
    trees=trees.filter(ImageFilter.GaussianBlur(1.35))
    # Red remains local canopy shade. The other channels hold accumulated
    # snow on the lee side and exposed scree on steep wind-scoured slopes.
    n=trees.width
    alt,slope,basin=landform(heights,n)
    south,east=np.gradient(alt)
    windward=(east*.94-south*.34)*(n/SPAN)
    rng=np.random.default_rng(1971)
    breaks=noise(rng,n,n,117,154)*.64+noise(rng,n,n,585)*.41
    # Crosswind streaks gather into drifts behind stands and on lee slopes.
    scud=noise(rng,n,n,18,63)+.46*noise(rng,n,n,47,223)
    lee=np.asarray(trees.filter(ImageFilter.GaussianBlur(6)),dtype="f")/255
    drift=saturate(.5+.34*basin-1.32*windward+.13*breaks+.28*scud+.48*np.roll(lee,12,axis=1))
    scree=saturate((slope-.31)*4.6+(1-drift)*.28+breaks*.54-.18*scud)
    # Alpha is linear. Follow the same splines as the movement mask, keeping
    # the paired wheel tracks inside the packed lane even round tight bends.
    channel=river if crossings else None
    lanes,ruts=roadmask(n*3,roads=roads,crossings=crossings,channel=channel)
    yards,access=farmyards(props,n*3,home,roads,crossings,channel)
    def coverage(layer,blur):
        small=layer.resize(trees.size,Image.Resampling.BOX)
        return np.asarray(small.filter(ImageFilter.GaussianBlur(blur)),dtype="f")
    packed=np.maximum(coverage(lanes,1.14),coverage(yards,1.5)*.89)
    tracks=np.maximum(coverage(ruts,.37),coverage(access,.42))
    # Blown powder occasionally crosses both wheel marks. Keep the road
    # bed broad enough to read as one continuous lane at map scale.
    road=packed*(.61+.13*breaks-.12*scud)+tracks*saturate(.39+breaks*.25-.2*scud)
    if crossings:
        paved,street,edge=town_streets(props,lanes.resize(trees.size,Image.Resampling.BOX))
        # Compacted snow on footpaths, a pale ploughed lip and grey gutters.
        road+=paved*(95+54*street-104*edge-.46*road+21*breaks)
    Image.merge("RGBA",(trees,image(255*drift**(1/2.2)),image(255*scree**(1/2.2)),image(road))).save(OUT/filename)
    return np.asarray(trees.crop((96,(NORTH-H)*3,(W+32)*3,NORTH*3)).resize((W,H)))/255


def bake():
    rng = np.random.default_rng(702)
    rnd = Random(802)
    z,x = np.mgrid[:H+1,:W+1]
    mid,radius = river(z)
    shore = abs(x-mid)-radius
    roads = [(w,path(route,BRIDGES,river)) for w,route in ROADS]
    distance = np.full(x.shape,100.)
    for w,line in roads:
        u,v=line.T
        wet=(abs(u-bank(v))<width(v)+w/2)&(v>=0)&(v<=H)
        for bridge in BRIDGES:
            wet &= abs(v-bridge)>3
        if wet.any():
            raise ValueError(f"Road runs into the lake at {line[wet][0]}")
        # Mark the road verges on a metre lattice, including the bends.
        k=np.rint(line).astype(int).clip((0,0),(W,H))
        distance[k[:,1],k[:,0]]=0
    distance=distance_transform_edt(distance)
    hills=2.4+noise(rng,W+1,H+1,12)*2.7+noise(rng,W+1,H+1,38)*.76
    for a,b,h,l,w,lean in [(91,354,14,76,32,.29),(166,461,11,48,29,-.4),
            (274,144,9,70,21,.8),(378,269,17,76,30,.7),(367,361,11,40,22,-.36),
            (462,204,10,50,31,-.55),(565,302,16,98,31,.37),(602,122,10,52,39,.6),
            (538,475,15,48,42,-.78),(302,44,9,38,17,-.64),(92,30,6,23,54,0)]:
        hills+=h*np.exp(-((x-a+lean*(z-b))/w)**2-((z-b)/l)**2)
    # Snow gathers on a winding spine between the quarry and the valley.
    spine=x-551-32*np.sin(z/62)
    hills+=17*np.exp(-(spine/29)**2-((z-218)/115)**2)
    hills+=9*np.exp(-((x-284+.44*(z-77))/31)**2-((z-77)/79)**2)
    hills*=np.clip((shore-4)/22,0,1)
    clear=(distance>5)&(shore>3)
    for a,b in BASES:
        d=np.hypot(x-a,z-b)
        hills*=np.clip((d-60)/29,0,1)
        clear &= d>63
    for a,b in SITES:
        clear &= np.hypot(x-a,z-b)>12
    heights=np.where(shore<4,np.interp(shore,[-5,-1,0,1,4],[-2.4,-.5,0,.46,1.18]),
                     1.18+np.maximum(-.63,hills))
    heights[147:162,74:81]=np.minimum(heights[147:162,74:81],.87)
    props=[]
    def put(model,a,b,yaw,r,size=1):
        props.append(dict(model=model,x=a,z=b,yaw=yaw,radius=r,size=size))
    for b in BRIDGES:
        put("Bridge",float(bank(b)),b,0,-1)
    towns=[(312,246,44,21),(448,88,45,24),(190,382,36,16),(479,339,49,27),
           (135,211,32,9),(100,310,28,6),(591,281,31,8),(541,421,27,6),
           (355,73,26,6),(467,249,30,7),(368,312,22,5),(140,445,25,5)]
    def reserved(u,v):
        return abs(v-170)<26 or (282<u<384 and abs(v-260)<13)
    lots=[]
    for model,u,v,yaw,r in frontages(ROADS,SITES,BASES,towns,props,BRIDGES,river,reserved):
        put(model,u,v,yaw,r)
        lots.append((u,v,r))
        d=np.hypot(x-u,z-v)
        clear &= d>r+4
        t=np.clip((r+5-d)/5,0,1)
        heights+=(heights[v,u]-heights)*t*t*(3-2*t)
    # Broken evergreen belts follow the folded slopes. Leave long sightlines
    # across the frozen meadows and clear the north and south supply roads.
    density=noise(rng,W+1,H+1,14)+.47*noise(rng,W+1,H+1,38)+.28*noise(rng,W+1,H+1,82)
    forest=np.exp(-((shore-21)/18)**2)
    forest+=np.exp(-((abs(spine)-33)/21)**2-((z-237)/130)**2)
    clear &= (density+.034*hills+.73*forest>.32) & (hills<16)
    clear &= ~((x>73)&(x<199)&(z>126)&(z<182))
    clear &= ~((x>289)&(x<376)&(abs(z-260)<7))
    for _ in range(22500):
        a,b=rnd.randrange(2,W-2),rnd.randrange(2,H-2)
        if not clear[b,a]: continue
        clear[b-2:b+3,a-2:a+3]=False
        model=rnd.choice(["Fir0","Fir1","Fir2","Fir0","Fir1","Stone"])
        put(model,a,b,rnd.randrange(360),0,round(rnd.uniform(.58,1.19),2))
    export("Frostmill",HOME,props,SITES,ROADS,BRIDGES,river,heights)
    cover=snow_cover(heights,props,rnd,"SnowCover.png",ROADS,BRIDGES)
    dz,dx=np.gradient(heights)
    light=(dz-dx)*39+heights*1.25-13*(heights%2<.16)
    color=np.array([191,206,215])+light[:-1,:-1,None]
    color-=cover[::-1,:,None]*[176,151,132]
    color[shore[:-1,:-1]<1]=[114,153,173]
    color[shore[:-1,:-1]<-2]=[48,91,118]
    chart=image(color[::-1]).resize((W*3,H*3),Image.Resampling.BICUBIC)
    d=ImageDraw.Draw(chart)
    for w,route in roads:
        line=[(u*3,(H-v)*3) for u,v in route]
        d.line(line,"#4c6474",round(w*2)+4,joint="curve")
        d.line(line,"#f8e7c9",round(w*2),joint="curve")
    for a,b,r in lots+[(u,v,4) for u,v in SITES]:
        u,v=a*3,(H-b)*3
        d.rectangle((u-8,v-6,u+8,v+6),"#994d35",outline="#303841",width=2)
    for b in BRIDGES:
        u,v=bank(b)*3,(H-b)*3
        d.rectangle((u-32,v-7,u+32,v+7),"#ffedc0",outline="#182632",width=3)
    chart.resize((560,448),Image.Resampling.LANCZOS).save(SNOW_CHART)


if __name__=="__main__":
    bake()
