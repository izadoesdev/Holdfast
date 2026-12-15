"""Bake the two open districts, their terrain materials and briefing charts."""
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt

from frostmill import snow_cover
from ground import (W, H, SPAN, NORTH, OUT, cover_map, export, farmyards, far_cover,
                    landform, path, plant_verges, roadmask, saturate, tussocks)
from paint import image, noise, rgb


def approach(home):
    # DeliverySchedule's two straight approaches, continuing through the mist.
    x,z=home
    start=-48 if z<H/2 else H+48
    spur=[(x-10,start),(x-10,z+(-13 if z<H/2 else 13))]
    return [(4.5,spur),(4.5,[(W-u,H-v) for u,v in spur])]


# The cattle track skirts a bluff, crosses a high saddle and drops into
# the hay fields. Only the two farm tracks continue over the shoulders.
HOLLOW=(102,84)
HOLLOW_ROADS=approach(HOLLOW)+[
    (4.6,[(-40,104),(92,71),(149,111),(163,171),(211,208),(273,226),
          (320,256),(373,309),(433,315),(480,343),(497,406),(548,441),(678,425)]),
    (3.5,[(-35,374),(64,354),(106,306),(128,268),(163,171)]),
    (3.2,[(106,306),(187,352),(260,410),(313,418),(373,309)]),
    (3.4,[(273,226),(306,156),(362,89),(464,59),(556,108),(680,135)]),
    (3.1,[(480,343),(536,277),(558,223),(540,167),(556,108)]),
]
# A glacial trough crossed by a single high road. Spur tracks climb the
# basin walls and join the outer pass at either end of the ice pan.
BASIN=(258,428)
BASIN_ROADS=approach(BASIN)+[
    (4.6,[(-42,466),(116,434),(248,441),(263,391),(221,334),(235,304),
          (278,268),(320,256),(386,262),(415,182),(392,71),(503,57),(679,101)]),
    (3.8,[(116,434),(97,362),(151,302),(137,227),(110,156),(169,91),(246,-30)]),
    (3.4,[(110,156),(195,181),(234,220),(278,268)]),
    (3.1,[(221,334),(193,302),(151,302)]),
    (3.8,[(503,57),(561,173),(522,260),(530,356),(478,438),(390,523)]),
    (3.2,[(530,356),(466,343),(414,293),(386,262)]),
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
        # Cut a glacier tongue through the western rim. Split the opposite
        # shelf into a steep back wall and an apron descending to the floor.
        h*=1-.58*ridge(160,267,35,114,-1.6)
        h+=17*ridge(468,385,102,33,-.29)+12*ridge(175,390,89,26,.63)
        h+=wave*1.7+detail*.75
        return 1.4+saturate(r*1.9)*(h+.6)
    # The northern spurs fork into separate heads. A broad saddle and
    # weathered shoulders interrupt the parallel chalk ridges to the south.
    u=x+13*wave+4*detail
    v=z+8*detail
    h=3.3+1.35*wave+.57*detail
    for a,b,height,length,width,tilt in [
        (81,296,10,104,38,.22),(180,232,10,63,29,.28),
        (278,156,12,57,32,.67),(311,72,7,42,55,-.48),
        (347,374,11,66,30,.38),(391,418,8,48,32,-.38),
        (456,269,9,57,37,.76),(553,217,12,118,42,.33),
        (201,454,7,76,47,-.4),(430,48,8,71,50,-.53),
        (297,296,6,48,19,.54),(340,217,6,53,20,.56)]:
        h+=height*ridge(a,b,length,width,tilt)*(1+.14*wave+.09*detail)
    h+=12*ridge(105,405,113,37,-.46)+11*ridge(543,82,70,46,-.8)
    h+=8*ridge(228,283,76,25,.73)+9*ridge(409,216,46,24,.74)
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
    yards,access=farmyards(props,n,HOLLOW,roads,[],None)
    verge=mask(lanes,1.27)
    fine=patch(462)*.84+patch(1536)*.49
    tuft=tussocks(n,79)
    rut=np.maximum(mask(ruts,.17),mask(access,.15))*saturate(.76+fine*.48+tuft*.24)
    dry=saturate(.018*alt+.26+.48*patch(16)+.26*patch(55)+.15*fine-.27*basin)
    dirt=saturate(mask(lanes,.32)*1.24+mask(yards,.44)+rut*.73+verge*(fine*.39-.27))
    tint=rgb("647946")+(rgb("d2b271")-rgb("647946"))*dry[:,:,None]
    # Broken chalk beds show on the steep faces. Loose fragments extend a
    # little way onto the apron, interrupted by the cut of the road.
    seam=patch(130)
    ledge=patch(41)*.59+patch(85)*.46+seam*.36
    strata=np.cos(alt*3.9+ledge*4+fine*1.7)
    rock=saturate((slope-.29)*4.6+ledge+.47*fine+.35*tuft+.24*strata)
    stone=rock*saturate(.49+.51*patch(23)+.37*patch(9))*(1-dirt)
    tint+=(rgb("ad9c7e")-tint)*stone[:,:,None]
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
    tint*=(1+.085*patch(29)+.063*seam+.096*fine+.081*strata*stone-.05*basin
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
    # The basin is bare below the snow line. In the hollow the trees
    # grow along the valley floor and stop at the exposed chalk.
    stands=noise(rng,W+1,H+1,19,15)*.54+noise(rng,W+1,H+1,52,37)*.27
    if winter:
        stands+=.78*saturate((h-9)/9)*saturate((29-h)/6)
        clear &= np.hypot((x-320)/134,(z-256)/85)>1
    else:
        stands+=.27*saturate((10-h)/6)
        clear &= (h<11) | (x<340) | (z>275)
    for a,b,width,length,lean in ([(89,301,39,147,.31),(539,199,45,141,.46),
            (419,426,72,48,-.51),(191,88,94,48,.22)] if winter else
            [(124,269,51,93,.43),(521,268,50,96,.62),(326,423,67,43,-.84),
             (312,104,47,53,-.61),(42,445,69,104,-.7),(604,90,46,102,-.7),
             (222,284,14,75,.73),(419,201,14,51,.74)]):
        stands+=1.42*np.exp(-((x-a+lean*(z-b))/width)**2-((z-b)/length)**2)
    # Keep an uninterrupted walk between the basin's opposite shelves.
    if winter:
        slope=(home[0]-W/2)/(home[1]-H/2)
        clear &= abs(x-W/2-slope*(z-H/2))>5
    for _ in range(17500):
        a,b=rnd.randrange(3,W-3),rnd.randrange(3,H-3)
        if not clear[b,a] or (a-W/2)**2+(b-H/2)**2<19**2: continue
        if stands[b,a]>.72:
            model=rnd.choice(["Fir0","Fir1","Fir2","Stone"] if winter else ["Aspen1","Aspen0","Brush","Stone"])
            clear[b-2:b+3,a-2:a+3]=False
        elif not winter and rnd.random()<.19:
            model="Tuft"
        else: continue
        put(model,a,b,rnd.randrange(360),round(rnd.uniform(.6,1.16),2),-1 if model=="Tuft" else 0)
    if not winter:
        lanes,_=roadmask(2*SPAN,roads=roads,crossings=[])
        yards,_=farmyards(props,2*SPAN,home,roads,[],None)
        plant_verges(props,home,roads,lanes,yards)
    export(name,home,props,sites,roads,[],None,h)
    chart(name,h,roads,sites,props,winter)
    if winter: snow_cover(h,props,rnd,"BasinCover.png",roads,[],home)
    else: meadow(h,props,roads,rng)


if __name__=="__main__":
    bake(False)
    bake(True)
