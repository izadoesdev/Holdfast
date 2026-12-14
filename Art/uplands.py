"""Bake the two open districts, their terrain materials and briefing charts."""
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt

from frostmill import snow_cover
from ground import W, H, SPAN, NORTH, OUT, cover_map, export, far_cover, landform, path, roadmask, saturate, tussocks
from paint import image, noise, rgb


def approach(home):
    # DeliverySchedule's two straight approaches, continuing through the mist.
    x,z=home
    start=-48 if z<H/2 else H+48
    spur=[(x-10,start),(x-10,z+(-13 if z<H/2 else 13))]
    return [(4.5,spur),(4.5,[(W-u,H-v) for u,v in spur])]


# Old drove roads follow the hollows between three oblique chalk ridges.
HOLLOW=(102,84)
HOLLOW_ROADS=approach(HOLLOW)+[
    (4.6,[(-40,65),(92,71),(164,118),(216,149),(232,204),(285,241),
          (324,258),(372,284),(420,357),(476,384),(548,441),(686,449)]),
    (3.5,[(164,118),(160,202),(123,258),(140,318),(219,385),(268,421),(309,536)]),
    (3.5,[(476,384),(492,318),(523,253),(487,172),(421,128),(363,92),(316,-34)]),
    (2.8,[(140,318),(209,272),(285,241)]),
    (3.0,[(372,284),(419,246),(487,172)]),
]
# The basin has a long, low floor ringed by shelves. Two passes off the rim
# lead around the outside and a pair of narrow tracks cross the depression.
BASIN=(258,428)
BASIN_ROADS=approach(BASIN)+[
    (4.1,[(248,441),(187,418),(162,369),(107,312),(111,265),(89,197),
          (119,164),(176,158),(219,112),(296,112),(392,71)]),
    (4.1,[(392,71),(458,95),(490,165),(547,204),(534,249),(553,312),
          (521,347),(463,351),(421,393),(345,394),(248,441)]),
    (3.3,[(187,418),(238,349),(258,287),(273,257),(303,249),(320,245),(359,236),(401,191),(458,95)]),
    (2.9,[(-40,219),(43,240),(111,265),(171,247),(224,245),(273,257)]),
    (2.9,[(320,245),(371,274),(418,276),(472,251),(534,249),(614,214),(676,219)]),
]


def relief(x,z,winter,rng):
    # Long swells and narrow lips are part of the height lattice used by both
    # the mesh and the sight tests. Smaller deviations break up the contours.
    wave=noise(rng,W+1,H+1,10,8)
    detail=noise(rng,W+1,H+1,23,19)
    u=x+5*wave
    v=z+4*detail
    def ridge(a,b,length,width,tilt):
        return np.exp(-((u-a+tilt*(v-b))/width)**2-((v-b)/length)**2)
    if winter:
        r=np.hypot((u-320)/175,(v-256)/116)
        h=1.65+10*saturate((r-.58)*1.35)**2
        h+=8*np.exp(-((r-1.21)/.24)**2)
        h*=1-.74*np.exp(-((u-320+.76*(v-256))/44)**2)
        h*=1-.62*np.exp(-((v-256-.14*(u-320))/28)**2)
        h+=9*ridge(279,299,56,20,.54)+8*ridge(360,207,51,20,.48)
        h+=15*ridge(65,343,137,42,.33)+14*ridge(586,133,121,48,.48)
        h+=8*ridge(425,466,45,93,-1)+9*ridge(186,44,41,100,-1.1)
        h+=wave*1.7+detail*.75
        return 1.4+saturate(r*1.9)*(h+.6)
    h=3.3+1.35*wave+.57*detail
    for a,b,height,length,width,tilt in [
        (81,296,10,124,38,.34),(191,229,11,81,26,.71),
        (287,136,13,112,33,.66),(354,375,12,118,32,.61),
        (462,276,10,89,31,.76),(553,217,12,118,42,.33),
        (201,454,7,76,47,-.4),(430,48,8,71,50,-.53),
        (297,296,6,48,19,.54),(340,217,6,53,20,.56)]:
        h+=height*ridge(a,b,length,width,tilt)
    return h


def meadow(heights,props,roads,rng):
    # Use the existing ground shader's straw and exposed-earth channels. Late
    # summer pasture stays green along the bottoms and dries along the crests.
    n=4096
    unit=n/SPAN
    def patch(k):
        return noise(rng,n,n,k)
    def mask(img,metres):
        return np.asarray(img.filter(ImageFilter.GaussianBlur(metres*unit)),dtype="f")/255
    alt,slope,basin=landform(heights,n)
    lanes,ruts=roadmask(n,verge=True,roads=roads,crossings=[])
    verge=mask(lanes,1.27)
    fine=patch(462)*.84+patch(1536)*.49
    tuft=tussocks(n,79)
    rut=mask(ruts,.17)*saturate(.76+fine*.48+tuft*.24)
    dry=saturate(.065*alt-.08+.31*patch(16)+.26*patch(55)+.23*fine-.36*basin)
    dirt=saturate(mask(lanes,.32)*1.24+rut*.73+verge*(fine*.39-.27))
    tint=rgb("73834b")+(rgb("cfaa63")-rgb("73834b"))*dry[:,:,None]
    # Broken chalk beds show on the steep faces. Loose fragments extend a
    # little way onto the apron, interrupted by the cut of the road.
    seam=patch(130)
    ledge=patch(41)*.59+patch(85)*.46+seam*.36
    strata=np.cos(alt*3.9+ledge*4+fine*1.7)
    stone=saturate((slope-.31)*6.7+ledge+.47*fine+.35*tuft+.105*strata)*(1-dirt)
    tint+=(rgb("958979")-tint)*stone[:,:,None]
    shoulder=saturate(verge-mask(lanes,.35))
    damp=saturate(.38+basin*.62-slope+fine*.32)
    tint+=(rgb("b79c74")-tint)*dirt[:,:,None]
    tint+=(rgb("6c573b")-tint)*(damp*rut)[:,:,None]
    contact=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(contact)
    for item in props:
        if item["model"]=="Tuft": continue
        a,b=unit*(item["x"]+32),unit*(NORTH-item["z"])
        r=unit*max(item["radius"],item["size"]*(.82 if item["model"] in ("Stone","Brush") else 1.47))
        stamp.ellipse((a-r,b-r,a+r,b+r),255)
    tint*=(1+.085*patch(29)+.063*seam+.096*fine+.081*strata*stone-.085*basin
           +tuft*(.12+.16*stone)-.17*rut-.18*shoulder-.26*mask(contact,.65))[:,:,None]
    atlas=image(tint)
    far_cover(props,"HollowCanopy.png")
    atlas.putalpha(image(255*dirt))
    atlas.save(OUT/"HollowGround.png")
    gravel=saturate(stone+dirt*(.47+.26*patch(25)+.22*fine-.27*rut)+shoulder*.84)
    cover_map("HollowCover.png",2048,dry,gravel,np.zeros_like(dry),np.full_like(dry,4*(32-24)))


def chart(name,heights,roads,sites,props,winter):
    dz,dx=np.gradient(heights)
    tint=rgb("b6cad6") if winter else rgb("959758")
    shade=(dz-dx)*44+heights*1.55-16*(heights%2.5<.18)
    land=tint+shade[:,:,None]
    if not winter:
        land+=saturate(heights/13)[:,:,None]*[33,6,5]
    paper=image(land[-2::-1,:W]).resize((W*3,H*3),Image.Resampling.BICUBIC)
    d=ImageDraw.Draw(paper)
    for item in props:
        if item["model"] in ("Stone","Tuft","Brush","Barn"): continue
        x,z=item["x"]*3,(H-item["z"])*3
        d.ellipse((x-5,z-5,x+5,z+5),"#435853" if winter else "#495928")
    for width,points in roads:
        line=[(3*x,3*(H-z)) for x,z in path(points,[])]
        d.line(line,"#596469" if winter else "#604e34",round(width*2)+4,joint="curve")
        d.line(line,"#f3e6c2",round(width*2),joint="curve")
    for x,z in sites+[(p["x"],p["z"]) for p in props if p["model"]=="Barn"]:
        x,z=x*3,(H-z)*3
        d.rectangle((x-9,z-7,x+9,z+7),"#9c5538",outline="#303841",width=3)
    paper.resize((W,H),Image.Resampling.LANCZOS).save(Path(__file__).with_name(name+".png"))


def bake(winter):
    name,home,roads,sites,barns=(
        ("WhiteBasin",BASIN,BASIN_ROADS,[(242,280),(345,233),(398,232)],[]) if winter else
        ("DryHollow",HOLLOW,HOLLOW_ROADS,[(198,154),(300,225),(442,358)],[(126,325),(512,186)]))
    seed=1604 if winter else 1743
    rng=np.random.default_rng(seed)
    rnd=Random(seed)
    z,x=np.mgrid[:H+1,:W+1]
    h=relief(x,z,winter,rng)
    lanes,_=roadmask(SPAN,roads=roads,crossings=[])
    dist=distance_transform_edt(np.asarray(lanes)==0)[NORTH-z,x+32]
    clear=dist>6
    assert all(dist[b,a]>5 for a,b in sites+barns), "A building blocks a road"
    for a,b in [home,(W-home[0],H-home[1])]+sites+barns:
        d=np.hypot(x-a,z-b)
        camp=(a,b) not in sites+barns
        blend=saturate((d-64)/40 if camp else (d-6)/12)
        h+=(1-blend*blend*(3-2*blend))*((6 if camp else h[b,a])-h)
        clear &= d>(67 if camp else 13)
    props=[]
    def put(model,a,b,yaw,size=1,radius=0):
        props.append(dict(model=model,x=a,z=b,yaw=yaw,radius=radius,size=size))
    for a,b in barns:
        put("Barn",a,b,48 if a<320 else -123,radius=4.2)
    # Isolated copses on the margins. Keep the central plateau open and
    # scatter rocks and short grasses without creating continuous walls.
    stands=noise(rng,W+1,H+1,13,11)+.36*noise(rng,W+1,H+1,46,31)
    stands+=.27*(np.minimum.reduce([x,z,W-x,H-z])<65)
    # Narrow belts of trees and loose stone pick out the shoulders of the
    # hills. Leave the spaces between belts and the long approaches open.
    for a,b,lean in ([(143,295,.44),(232,188,-.82),(396,322,-.78),(498,207,.42),
                      (275,280,.68),(381,215,.55)] if winter else
                     [(168,259,.69),(283,130,.56),(347,362,.64),(482,238,.77),
                      (304,280,.54),(334,224,.36)]):
        stands+=1.35*np.exp(-((x-a+lean*(z-b))/10)**2-((z-b)/43)**2)
    # Keep an uninterrupted walk between the basin's opposite shelves.
    if winter:
        slope=(home[0]-W/2)/(home[1]-H/2)
        clear &= abs(x-W/2-slope*(z-H/2))>5
    for _ in range(13800):
        a,b=rnd.randrange(3,W-3),rnd.randrange(3,H-3)
        if not clear[b,a] or (a-W/2)**2+(b-H/2)**2<19**2: continue
        if stands[b,a]>.78:
            model=rnd.choice(["Fir0","Fir1","Fir2","Stone"] if winter else ["Aspen1","Aspen0","Brush","Stone"])
            clear[b-3:b+4,a-3:a+4]=False
        elif not winter and rnd.random()<.19:
            model="Tuft"
        else: continue
        put(model,a,b,rnd.randrange(360),round(rnd.uniform(.6,1.16),2),-1 if model=="Tuft" else 0)
    export(name,home,props,sites,roads,[],None,h)
    chart(name,h,roads,sites,props,winter)
    if winter: snow_cover(h,props,rnd,"BasinCover.png",roads,[])
    else: meadow(h,props,roads,rng)


if __name__=="__main__":
    bake(False)
    bake(True)
