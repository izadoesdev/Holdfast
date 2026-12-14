"""Frostmill reservoir, rail villages and timber roads. Bake with ground.py."""
from math import hypot
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import PchipInterpolator
from scipy.ndimage import distance_transform_edt

from ground import W, H, NORTH, SPAN, OUT, export, landform, path, roadmask, saturate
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
    (4.6,[(94,433),(140,445),(212,406),(256,428),(283,436),(329,436),
          (377,444),(420,451),(483,451),(541,421),(582,425),(675,465)]),
    (4.3,[(450,452),(450,535)]),
    (3.2,[(100,310),(126,346),(181,373),(212,406),(205,456),(237,533)]),
    (2.6,[(140,445),(117,476),(129,536)]),
    # Pass over the ridge to the ore works and the eastern road loop.
    (4.2,[(424,108),(411,168),(366,204),(342,265)]),
    (3.8,[(355,73),(332,124),(345,161),(366,204),(428,234),(491,215),(547,96)]),
    (3.3,[(478,119),(455,165),(491,215),(531,244),(591,281),(620,369),(582,425)]),
    (4.3,[(428,234),(454,276),(485,351),(528,385),(541,421),(518,496),(534,541)]),
    (3.2,[(541,335),(521,298),(531,244),(588,196),(670,195)]),
    (3.9,[(426,330),(446,382),(483,451)]),
    (3.1,[(547,96),(606,41),(622,-30)]),
    (3.4,[(424,108),(443,58),(422,-30)]),
    (2.9,[(355,73),(331,39),(341,-19)]),
    (2.6,[(319,226),(359,235),(366,204)]),
]


def snow_cover(heights,props,rnd,filename,roads,crossings):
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
    drift=saturate(.49+.28*basin-.86*windward+.19*breaks+.15*noise(rng,n,n,45,94))
    scree=saturate((slope-.39)*4.6+(1-drift)*.22+breaks*.61)
    # Alpha is linear. Follow the same splines as the movement mask, keeping
    # the paired wheel tracks inside the packed lane even round tight bends.
    lanes,ruts=roadmask(n*3,roads=roads,crossings=crossings,channel=river)
    def coverage(layer,blur):
        small=layer.resize(trees.size,Image.Resampling.BOX)
        return np.asarray(small.filter(ImageFilter.GaussianBlur(blur)),dtype="f")
    road=coverage(lanes,.91)*.75+coverage(ruts,.45)*saturate(.48+breaks*.34)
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
    # Each settlement fronts its own road. Cut level floors into the ridge
    # and leave gaps at the junctions for vehicles.
    lots=[]
    for a,b,count in [(320,256,9),(424,108,12),(212,406,9),(485,351,13),
            (137,212,4),(289,203,5),(100,310,5),(591,281,6),(541,421,7),
            (246,273,6),(126,346,5),(355,73,4),(37,209,4),(491,215,8),
            (368,312,6),(140,445,5),(547,96,6),(377,444,5),(181,373,3)]:
        for i in range(count):
            model=rnd.choice(["Farm","Farm","Mill","Barn","Hangar" if i==0 else "Farm"])
            r={"Farm":3.7,"Mill":4,"Barn":4.2,"Hangar":5.6}[model]
            for trial in range(250):
                u,v=a+rnd.randint(-32,32),b+rnd.randint(-32,32)
                if not (9<u<W-9 and 9<v<H-9 and clear[v,u]): continue
                if min(hypot(u-j,v-k) for j,k in SITES)<11: continue
                if abs(v-170)<26 or (287<u<381 and abs(v-260)<10): continue
                if shore[v,u]<r+5 or not r+3<=distance[v,u]<r+10: continue
                if hypot(u-a,v-b)>(19 if i<4 else 36): continue
                if any(hypot(u-j,v-k)<r+s+2.5 for j,k,s in lots): continue
                dz,dx=np.gradient(distance[v-1:v+2,u-1:u+2])
                yaw=round(np.degrees(np.arctan2(dx[1,1],dz[1,1]))/5)*5
                put(model,u,v,yaw,r)
                lots.append((u,v,r))
                d=np.hypot(x-u,z-v)
                clear &= d>r+4
                t=np.clip((r+5-d)/5,0,1)
                heights+=(heights[v,u]-heights)*t*t*(3-2*t)
                break
    # Broken evergreen belts follow the folded slopes. Leave long sightlines
    # across the frozen meadows and clear the north and south supply roads.
    density=noise(rng,W+1,H+1,14)+.47*noise(rng,W+1,H+1,38)+.28*noise(rng,W+1,H+1,82)
    clear &= (density+.04*hills>.19)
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
    chart.resize((560,448),Image.Resampling.LANCZOS).save(OUT/"SnowChart.png")


if __name__=="__main__":
    bake()
