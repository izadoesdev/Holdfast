"""Bake only Red Salt with .art-env/bin/python Art/red_salt.py."""
import json
from math import cos, hypot, radians, sin
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt, gaussian_filter
from scipy.spatial import cKDTree

import ground
from ground import path, saturate
from hud import FIELD as OUT
from paint import image, noise, rgb

W, H = 1280, 1024
SPAN = W+64
NORTH = (SPAN+H)//2
BASES = [(160,86),(1120,938)]
WELLS, QUARRY, MARKET, KILNS, GATE = TOWNS = [(284,266),(395,794),(640,512),(885,230),(996,758)]
SITES = [(427,366),(610,580),(853,658)]
MARKET_RADIUS = 57
FLANKS = [(158,936),(1134,80)]
APRON = 32

# Freight enters at the south and north gates. The caravan road climbs from
# well to well, meeting the quarry haulers on the pan's narrow strip of marl.
ROADS = [
    (4.5,[(150,-48),(150,73)]), (4.5,[(1130,1072),(1130,951)]),
    (5.7,[(-45,40),(55,58),(150,73),(214,112),(259,183),(279,232),WELLS,
          (290,299),(362,339),(438,391),(509,402),(565,465),(599,505),(618,511),
          MARKET,(664,513),(682,518),(726,563),(771,622),(842,633),(915,684),
          (988,722),GATE,(1002,793),(1026,836),(1068,914),(1130,951),(1214,974),(1326,966)]),
    (5.3,[(217,1076),(267,952),(347,896),(390,832),QUARRY,(401,755),(455,681),
          (551,616),(606,563),(636,535),MARKET,(644,489),(677,450),(748,409),
          (826,346),(879,269),KILNS,(889,189),(943,119),(1023,72),(1084,-45)]),
    # South escarpment, cut through the dune sea and kilns' loading street.
    (4.6,[(214,112),(334,113),(454,166),(566,160),(678,213),(786,216),
          (854,230),KILNS,(918,230),(1011,204),(1122,227),(1195,210),(1326,137)]),
    (3.4,[(454,166),(477,99),(542,-52)]),
    (3.6,[(678,213),(681,292),(741,329),(826,346)]),
    (3.3,[(854,230),(851,210),(865,200),(889,189),(933,191),(962,209),(1011,204)]),
    (3.2,[(879,269),(916,263),(939,239),(957,215),(962,209)]),
    (3.5,[(918,230),(980,293),(988,363),(1034,414)]),
    # The northern post road bends around the excavation above Quarry.
    (4.6,[(-40,909),(87,846),(191,820),(284,803),(365,794),QUARRY,
          (431,794),(486,812),(617,831),(720,876),(816,858),(944,902),(1068,914)]),
    (3.5,[(816,858),(814,947),(759,1071)]),
    (3.4,[(617,831),(575,758),(542,693),(551,616)]),
    (3.6,[(365,794),(364,767),(401,755),(434,759),(454,781),(431,794)]),
    (3.2,[(365,794),(312,746),(289,679),(241,609)]),
    # Windward side of the salt lake. Stone walls and houses line the back
    # lane at the wells, with room to turn out onto the old coach road.
    (4.2,[(-45,228),(105,246),(187,255),(252,265),WELLS,(317,267),(381,273),
          (434,299),(438,391)]),
    (3.1,[(187,255),(215,281),(243,295),(290,299),(324,308),(362,339)]),
    (3.3,[(252,265),(246,231),(259,183)]),
    (4.1,[(55,58),(91,160),(105,246),(89,355),(157,445),(212,495),(241,609),
          (202,729),(191,820),(149,928),(124,1064)]),
    (3.5,[(-40,567),(69,536),(157,445),(231,379),(290,299)]),
    (3.6,[(241,609),(326,582),(413,515),(438,391)]),
    (3.3,[(326,582),(386,634),(455,681)]),
    # The gate takes traffic around the eastern mesa, with two lower passes.
    (4.2,[(842,633),(837,706),(905,749),(962,757),GATE,(1028,757),
          (1090,780),(1185,789),(1328,838)]),
    (3.4,[(962,757),(967,786),(1002,793),(1035,792),(1090,780)]),
    (3.2,[(988,722),(1032,727),(1028,757),(1035,792)]),
    (4.2,[(1214,974),(1195,870),(1185,789),(1201,686),(1129,591),(1061,533),
          (1034,414),(1080,314),(1122,227),(1132,127),(1211,-46)]),
    (3.2,[(988,722),(1041,650),(1129,591),(1218,508),(1322,489)]),
    (3.7,[(842,633),(875,522),(960,443),(1034,414)]),
    (3.3,[(826,346),(902,386),(960,443)]),
    # Exchange court, south arcades, and the miners' shortcut over the salt.
    (3.4,[(413,515),(519,551),(606,563)]),
    (3.7,[(599,505),(609,531),(636,535),(667,538),(682,518)]),
    (3.4,[(618,511),(621,490),(644,489),(670,493),(682,518)]),
    (3.3,[(677,450),(770,468),(875,522)]),
]


def ease(t):
    t=saturate(t)
    return t*t*(3-2*t)


def approaches():
    # Keep clear foot entries from both mustering aprons. The lanes bend for
    # vehicles, but people can cut straight across the salt and between houses.
    clear=Image.new("L",(W+1,H+1),255)
    for a,b in BASES:
        start=(a+6,b+5) if a<W/2 else (a-6,b-5)
        for town in TOWNS:
            ImageDraw.Draw(clear).line([start,town],0)
    return distance_transform_edt(clear)


def streets(walk):
    # Each centre has real rooms on both sides of the junction. Architecture
    # names go into the survey directly. Keep the parent lot for yard painting.
    plans={p["name"]:p["lot"] for p in json.loads((OUT/"Architecture.json").read_text())["buildings"]}
    radii=dict(Farm=3.7,Mill=4,Barn=4.3,Hangar=6.6,Cistern=2.2,Ruin=3.2,Stores=1.7)
    landmarks=dict(SpiceStall=1.7,RugStall=1.7,SaltBench=1.4,ClockHall=3.5,Granary=3)
    props=[]
    def place(town,rows):
        for name,u,v,yaw in rows:
            x,z=town[0]+u,town[1]+v
            if name in landmarks:
                props.append(dict(model="Landmark",variety=name,x=x,z=z,yaw=yaw,radius=landmarks[name],size=1))
            else:
                props.append(dict(model=name,x=x,z=z,yaw=yaw,radius=radii[plans.get(name,name)],size=1))
    place(WELLS,[("Inn",-10,9,0),("Schoolhouse",10,-10,180),("Cistern",-18,8,0),
                 ("Cistern",-24,8,0),("Bakery",20,-9,180),("Farm",-19,-9,180)])
    place(QUARRY,[("Smithy",10,-10,-90),("Tenement",-10,10,90),("Ruin",-14,-9,180),
                  ("GoodsHall",22,-11,180),("Stores",13,8,0),("Stores",19,8,0)])
    # Keep the diagonal foot approaches between the four trading courts.
    # Stalls stop at counter height in the sight grid, below their cloth.
    place(MARKET,[
        ("GrandBazaar",-24,10,0),("SaltArcade",-10,16,5),("SaltBench",-16,18,180),
        ("RugStall",-33,4,-90),("SpiceStall",-33,8,-90),("SpiceStall",-16,6,0),
        ("RugStall",-12,6,0),("RugStall",-7,10,0),
        ("MerchantHouse",7,14,-90),("MerchantHouse",29,13,0),("SaltBench",34,9,0),
        ("SaltBench",5,8,90),("SaltBench",11,6,0),("RugStall",15,7,0),("SpiceStall",20,7,0),
        ("RugStall",25,7,0),("SpiceStall",17,11,-90),("RugStall",21,12,-90),
        ("SpiceStall",23,16,-90),("RugStall",12,19,0),("SpiceStall",16,19,0),
        ("Caravanserai",25,-10,180),("SaltArcade",10,-16,185),("SaltBench",18,-5,180),
        ("RugStall",34,-4,90),("SpiceStall",16,-10,180),("RugStall",14,-6,180),
        ("SpiceStall",7,-10,180),("RugStall",16,-18,90),
        ("MerchantHouse",-7,-14,90),("SaltArcade",-31,-14,180),("SaltBench",-37,-12,180),
        ("RugStall",-27,-8,180),("SpiceStall",-26,-18,-90),("SpiceStall",-16,-18,-90),
        ("SpiceStall",-12,-19,180),("SaltBench",-17,-11,90),("SaltBench",-5,-8,-90),
        ("RugStall",-17,-7,180),("SpiceStall",-13,-6,180)])
    place(KILNS,[("Mill",-11,10,0),("Smithy",11,-10,180),("LoomWorks",-19,19,90),
                 ("Granary",10,13,0),("Granary",19,13,0),("Mill",-13,-9,180)])
    place(GATE,[("PostOffice",-10,10,0),("Tenement",10,-10,180),("ClockHall",20,-9,180),
                ("GoodsHall",-21,11,0),("Inn",21,9,0),("Stores",19,-17,180)])
    blocks=[(*MARKET,MARKET_RADIUS,38),(*QUARRY,50,24),(*KILNS,48,24),(*WELLS,45,24),(*GATE,46,24)]
    # Road houses, isolated dismantled sheds and the last stops before the pan.
    stops=[(214,112),(438,391),(157,445),(241,609),(551,616),(678,213),
           (826,346),(842,633),(1034,414),(1129,591),(1068,914),(816,858)]
    blocks.extend((x,z,28,4) for x,z in stops)
    lots=ground.frontages(ROADS,SITES,BASES,blocks,props,[],lambda z:(-100,0),lambda x,z:walk[z,x]<8)
    for model,x,z,yaw,r in lots:
        # Full-length freight sheds need a deeper lot than a house frontage.
        if model=="Hangar": model,r="Barn",radii["Barn"]
        if hypot(x-MARKET[0],z-MARKET[1])<MARKET_RADIUS+r:
            model="MerchantHouse" if model=="Barn" else "SaltArcade"
            r=radii[plans[model]]
        props.append(dict(model=model,x=x,z=z,yaw=yaw,radius=r,size=1))
    return [dict(p,model=plans.get(p["model"],p["model"])) for p in props],props


def survey(lots,walk):
    lanes=[(width/2,cKDTree(path(nodes,[]))) for width,nodes in ROADS]
    for i,(_,nodes) in enumerate(ROADS):
        for x,z in (nodes[0],nodes[-1]):
            if 0<x<W and 0<z<H:
                assert any(i!=j and line.query((x,z))[0]<w for j,(w,line) in enumerate(lanes)), (x,z)
    points=[(p["x"],p["z"]) for p in lots]+SITES
    margin=np.minimum.reduce([line.query(points)[0]-w for w,line in lanes])
    for i,(x,z) in enumerate(SITES,len(lots)):
        assert margin[i]>6 and walk[z,x]>6, (x,z)
    for i,p in enumerate(lots):
        x,z,r=p["x"],p["z"],p["radius"]
        assert margin[i]>r+.5 and walk[z,x]>r+1, ("Obstructed approach",p)
        assert all(hypot(x-a,z-b)>r+APRON for a,b in BASES+FLANKS), ("Blocked camp",p)
        u,v=x-MARKET[0],z-MARKET[1]
        for a,b in FLANKS:
            if hypot(u,v)<MARKET_RADIUS+r:
                dx,dz=a-MARKET[0],b-MARKET[1]
                if dx*u+dz*v>0:
                    assert abs(dx*v-dz*u)/hypot(dx,dz)>r+1, ("Blocked market alley",p)
        for q in lots[:i]:
            assert hypot(q["x"]-x,q["z"]-z)>q["radius"]+r+.5, ("Overlapping lots",p,q)
    for a,b in TOWNS:
        count=sum(1 for p in lots if p["model"] in ("Barn","Farm","Mill","Hangar") and
                  hypot(p["x"]-a,p["z"]-b)<=20)
        assert count>=2, (a,b,count)
        print((a,b),count,"garrisons in flag")


def relief(lots,rng):
    x=np.arange(W+1,dtype="f")[None,:]
    z=np.arange(H+1,dtype="f")[:,None]
    def field(k):
        return noise(rng,W+1,H+1,k,round(k*H/W))
    # The crust follows a chain of shallow depressions, low between the
    # protruding fingers of red sandstone. The same shoreline drives the tint.
    swell,fold,cut,chip=map(field,[11,32,75,177])
    u=x+15*fold+6*cut+3*chip
    v=z+12*field(23)+6*field(57)+2*field(163)
    def basin(a,b,length,width,lean):
        return np.hypot((u-a+lean*(v-b))/length,(v-b)/width)
    pan=np.minimum.reduce([basin(517,507,116,65,.42),basin(717,518,159,93,-.39),
                           basin(639,522,110,39,-.41),basin(488,444,58,38,.63)])
    salt=ease((1.12-pan)*3.6)
    # Strata weather in steps. Fork the scarps at the approaches to the
    # quarry, then leave isolated stacks and a broad red apron on the lee.
    bed=np.zeros_like(pan)
    for a,b,length,width,lean,high in [
        (34,696,140,96,-.58,19),(162,572,48,130,.32,15),(259,678,39,96,-.24,13),
        (306,929,62,112,.62,17),(419,891,67,50,-.62,14),(510,932,45,121,.61,19),
        (422,698,32,82,.33,12),(463,628,50,50,.63,9),(358,470,52,104,-.47,14),
        (184,337,77,41,.36,8),(74,297,43,77,-.58,9),(363,210,50,53,-.5,12),
        (574,324,39,107,-.62,13),(688,359,32,48,.67,8),(685,714,51,104,.32,12),
        (805,763,29,52,-.24,9),(935,855,65,31,.42,9),(934,571,48,96,-.41,11),
        (1054,672,38,64,.56,10),(1187,661,49,92,.28,11),(1249,367,81,96,-.34,18),
        (1128,452,51,113,.4,16),(1014,293,30,75,.28,12),(952,123,73,42,.68,13),
        (822,122,57,74,-.27,15),(711,59,61,84,.76,18)]:
        r=basin(a,b,length,width,lean)
        stack=.32*ease(1.65-r)+.36*ease((1.12-r)*2.8)+.32*ease((.72-r)*3.5)
        bed=np.maximum(bed,high*stack)
    # Windward ramps have a long run-up and short, steep slip faces. Break
    # each train over a shoulder before the next crest appears.
    dune=ease(np.maximum.reduce([(285-z+.31*(620-x))/166,(z-730+.3*(x-640))/168,
                                 (328-x+84*swell)/182,(x-975+84*swell)/189]))
    dune*=1-ease(bed/6)
    phase=(x*.53+z+22*swell+7*fold+11*np.sin(x*.041+z*.013))/47
    sand=1-abs(phase%1-.7)/np.where(phase%1>.7,.3,.7)
    h=4.9+1.9*swell+.7*fold+.28*cut
    h+=bed*(1+.056*cut+.038*chip)+dune*(4.2+2*swell)*ease(sand)
    h+=(1.6+.08*cut-h)*ease((1.42-pan)*2.2)
    lanes,_=ground.roadmask(SPAN,roads=ROADS,crossings=[])
    verge=distance_transform_edt(np.asarray(lanes)==0)[NORTH-H:NORTH+1,32:33+W][::-1].astype("f")
    # Cut through the narrow spurs and grade the passes, preserving the
    # exposed walls beyond the shoulders instead of smoothing the whole map.
    roadbed=gaussian_filter(h,23)
    h+=(np.minimum(roadbed,7.5)-h)*ease((28-verge)/23)
    for a,b in BASES+TOWNS:
        home=(a,b) in BASES
        apron=64 if home else 37
        d=np.hypot(x-a,z-b)
        h+=((5.5 if home else h[b,a])-h)*ease(1-(d-apron)/(58 if home else 31))
    for a,b,r in [(a,b,9) for a,b in SITES]+[(p["x"],p["z"],p["radius"]+1) for p in lots]:
        area=np.s_[b-16:b+17,a-16:a+17]
        d=np.hypot(x[:,area[1]]-a,z[area[0]]-b)
        h[area]+=(h[b,a]-h[area])*ease((r+7-d)/7)
    return np.round(h,2),verge,salt,dune


def scatter(props,h,verge,salt,walk,rng):
    # Coppices survive around the two watered settlements. Elsewhere the
    # windbreaks diminish to thorn, dry bunchgrass, and loose caprock.
    rnd=Random(3207)
    x=np.arange(W+1,dtype="f")[None,:]
    z=np.arange(H+1,dtype="f")[:,None]
    clear=(verge>4)&(salt<.31)
    for a,b in BASES+SITES+TOWNS:
        clear &= np.hypot(x-a,z-b)>(69 if (a,b) in BASES else 13)
    for p in props:
        a,b=p["x"],p["z"]
        area=np.s_[b-11:b+12,a-11:a+12]
        clear[area] &= np.hypot(x[:,area[1]]-a,z[area[0]]-b)>p["radius"]+3
    groves=np.zeros_like(h)
    for a,b,w,l in [(241,302,24,57),(322,239,34,22),(269,217,23,34),(934,779,47,16),
                    (1043,717,22,46),(662,547,23,13),(214,489,19,32),(1094,512,24,42)]:
        groves+=np.exp(-((x-a+.3*(z-b))/w)**2-((z-b)/l)**2)
    clusters=noise(rng,W+1,H+1,42,36)+noise(rng,W+1,H+1,123,97)*.62
    slope=np.hypot(*np.gradient(h))
    for _ in range(46000):
        a,b=rnd.randrange(4,W-3),rnd.randrange(4,H-3)
        if not clear[b,a]: continue
        grove=groves[b,a]
        growth=clusters[b,a]
        variety=None
        if walk[b,a]>4 and grove+.21*growth>.37 and rnd.random()<.58:
            model=rnd.choice(["Aspen0","Aspen1","Aspen1"])
            if model=="Aspen1" and growth<.6: variety="Copper"
        elif walk[b,a]>4 and growth+.69*slope[b,a]>.78 and h[b,a]>5:
            model="Stone"
            variety=rnd.choice(["Ledge","Scree",None])
        elif grove+growth>.71 and slope[b,a]<.25:
            model="Brush"
            if rnd.random()<.73: variety="Briar"
        elif slope[b,a]<.22 and rnd.random()<.06+.25*grove+.14*growth:
            model="Tuft"
        else: continue
        p=dict(model=model,x=a,z=b,size=round(rnd.uniform(.56,1.03),2),yaw=rnd.randrange(360),
               radius=-1 if model=="Tuft" else 0)
        if variety: p["variety"]=variety
        props.append(p)
        if model!="Tuft": clear[b-3:b+4,a-3:a+4]=False

    # Reserve the extra starts after scattering to keep the same random
    # draws for every grove outside the aprons.
    for a,b in FLANKS:
        d=np.hypot(x-a,z-b)
        h+=np.round((h[b,a]-h)*ease((2*APRON-d)/APRON),2)
        props[:]=[p for p in props if d[p["z"],p["x"]]>APRON]


def crust(salt,rng,unit):
    # Jittered salt polygons. Sample only the evaporite beds, with a raised
    # white lip and a darker seam where neighbouring crystals meet.
    y,x=np.nonzero(salt>.02)
    points=np.column_stack([x,y]).astype("f")/(unit*4.2)
    seeds=np.mgrid[:int(points[:,0].max())+3,:int(points[:,1].max())+3].reshape(2,-1).T
    a,b=cKDTree(seeds+rng.uniform(-.46,.46,seeds.shape)).query(points,k=2)[0].T
    salt[y,x]*=.92+.09*np.exp(-((b-a-.13)*9)**2)-.19*np.exp(-((b-a)*18)**2)


def paving(tint,x,z,lane,grain,wash):
    # Worn limestone across the shared courts. Sand returns over the edges
    # and the caravan tracks wear through the flags at the crossing.
    u,v=x[0]-MARKET[0],z[:,0]-MARKET[1]
    rows=np.ix_(abs(v)<26,abs(u)<40)
    u,v=u[rows[1]],v[rows[0]]
    edge=np.maximum.reduce(np.broadcast_arrays(abs(u)-34,abs(v)-19,abs(u)+abs(v)-47))
    wear=ease(.73-.24*edge+.23*wash[rows]+.13*grain[rows])*(1-.81*lane[rows])
    row=np.floor(v)
    joint=np.minimum(abs((u*.72+.5*row+.5)%1-.5),abs((v+.5)%1-.5))
    stone=rgb("d5b187")*(1-.16*ease(1-joint*6)+.057*np.sin(13*row+5*np.floor(u*.72+.5*row)))[:,:,None]
    tint[rows]+=(stone-tint[rows])*wear[:,:,None]


def surface(lots,props,h,salt,dune,rng):
    n=4096
    unit=n/SPAN
    def patch(k):
        return noise(rng,n,n,k)
    def project(data):
        pad=np.pad(data[::-1],((NORTH-H,NORTH-H),(32,32)),mode="edge")
        return np.asarray(Image.fromarray(pad.astype("f")).resize(
            (n,n),Image.Resampling.BILINEAR,box=(.5,.5,SPAN+.5,SPAN+.5)))
    def mask(layer,blur):
        return np.asarray(layer.filter(ImageFilter.GaussianBlur(unit*blur)),dtype="f")/255

    alt,slope,basin=ground.landform(h,n)
    grain=.68*patch(1971)+.48*patch(912)
    chips=patch(369)
    wash=patch(64)+.46*patch(218)
    drift=project(dune)
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit-32
    z=NORTH-(np.arange(n,dtype="f")[:,None]+.5)/unit
    # Ripples run across the prevailing wind and peter out on rock.
    ripple=np.sin(z*4.5+x*2.4+wash*4+chips*1.3)
    sand=saturate(.43+drift*.45+.28*patch(16)+.14*wash-.21*basin)
    tint=rgb("b7875e")+(rgb("e4bd7f")-rgb("b7875e"))*sand[:,:,None]
    stratum=np.sin(alt*3.48+chips*.81+wash*1.3+grain*.4)
    rock=saturate((slope-.26)*3.6+.35*wash+.41*chips+.25*grain+.43*saturate((alt-8)/5))
    oxide=saturate(.44+.39*patch(25)+.13*wash+.19*stratum-.24*basin)
    ledge=rgb("8a5946")+(rgb("ca8961")-rgb("8a5946"))*oxide[:,:,None]
    tint+=(ledge-tint)*rock[:,:,None]
    del ledge,oxide,sand
    salt=saturate(project(salt)+(.14*wash+.11*chips+.1*grain)*saturate(2.6-alt))
    crust(salt,rng,unit)
    tint+=(rgb("ebe0c4")-tint)*salt[:,:,None]
    exposure=1+grain*.086+chips*.045+wash*.038-.075*basin+rock*(.12*stratum+.094*grain)
    exposure+=drift*(.036*ripple+.061*patch(22))*(1-rock)
    del alt,drift,ripple,slope,stratum

    # The wheel paths, yards, and tracks to doorways come from the same
    # splines and wall bearings as the packed lanes and garrison survey.
    lanes,ruts=ground.roadmask(n,verge=True,roads=ROADS,crossings=[])
    yards,access=ground.farmyards(lots,n,BASES[0],ROADS,[],None)
    lane=saturate(mask(lanes,.31)*(1.18+.13*grain))
    rut=np.maximum(mask(ruts,.16),mask(access,.18))*saturate(.79+.36*chips+.25*grain)
    verge=saturate(mask(lanes,1.33)-lane)
    apron=mask(yards,.58)*saturate(.95+.19*grain)
    earth=saturate(np.maximum(lane,apron)+rut*.44)
    # A darker compacted stripe on pale salt and a lip of kicked-up sand.
    tint+=(rgb("997253")-tint)*earth[:,:,None]
    tint+=(rgb("d8ad7e")-tint)*(verge*1.27)[:,:,None]
    paving(tint,x,z,lane,grain,wash)
    exposure*=1-.24*rut+.052*lane*wash+.047*apron
    gravel=saturate(rock*.94+salt*.27+grain*.18)*(1-earth)
    gravel+=earth*saturate(.44+.3*chips+.18*wash-.25*rut)+.63*verge
    contact=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(contact)
    for p in props:
        if p["model"]=="Tuft": continue
        a,b=(p["x"]+32)*unit,(NORTH-p["z"])*unit
        r=unit*max(p["radius"],p["size"]*(1.76 if p["model"].startswith("Aspen") else .91))
        stamp.ellipse((a-r,b-r,a+r,b+r),255)
    exposure*=1-.23*mask(contact,.74)-.11*mask(contact,2)
    atlas=image(tint*exposure[:,:,None])
    plan=atlas.resize((SPAN,SPAN),Image.Resampling.BOX).crop((32,NORTH-H,32+W,NORTH))
    atlas.putalpha(image(255*earth))
    atlas.save(OUT/"RedSaltGround.png")
    ground.cover_map("RedSaltCover.png",2048,np.ones_like(earth),saturate(gravel),
                     np.zeros_like(earth),np.full_like(earth,4*(32-24)),folder=OUT)
    ground.far_cover(props,"RedSaltCanopy.png",folder=OUT)
    return plan


def chart(plan,h,lots,props):
    dz,dx=np.gradient(h)
    # Sun in the northwest. Ink a hairline at each three metres of ascent.
    shade=np.clip((dz-dx)*62,-63,43)+.75*h-22*(h%3<.16)-8
    paper=image(np.asarray(plan,dtype="f")+shade[-2::-1,:W,None])
    chart=paper.resize((W*3,H*3),Image.Resampling.BICUBIC)
    d=ImageDraw.Draw(chart)
    for p in props:
        if p["model"] in ("Brush","Stone") or p["model"].startswith("Aspen"):
            a,b=3*p["x"],3*(H-p["z"])
            r=p["size"]*(8 if p["model"].startswith("Aspen") else 4)
            d.ellipse((a-r,b-r,a+r,b+r),"#80523a" if p["model"]=="Stone" else "#566638")
    # Print all casings first so junctions read as continuous tracks.
    roads=[(w,[(a*3,(H-b)*3) for a,b in path(nodes,[])]) for w,nodes in ROADS]
    for width,line in roads:
        d.line(line,"#573b31",round(width*2.4)+6,joint="curve")
    for width,line in sorted(roads):
        d.line(line,"#fff1bd" if width>4 else "#e8c490",round(width*2.4),joint="curve")
    for p in lots+[dict(x=a,z=b,radius=4,yaw=0,model="Relay") for a,b in SITES]:
        a,b=3*p["x"],3*(H-p["z"])
        yaw=radians(p["yaw"])
        c,s=cos(yaw),sin(yaw)
        w=3*p["radius"]
        l=.8*w if p["model"]!="Hangar" else 1.14*w
        d.polygon([(a+c*u-s*v,b+s*u+c*v) for u,v in [(-w,-l),(w,-l),(w,l),(-w,l)]],
                  "#efd4a4" if p["model"]=="Landmark" else "#a24832",outline="#332a29",width=4)
        d.line((a-.74*w*c,b-.74*w*s,a+.74*w*c,b+.74*w*s),"#eda777",2)
    chart=chart.resize((W,H),Image.Resampling.LANCZOS)
    chart.save(Path(__file__).with_name("RedSalt.png"))
    chart.save(Path(__file__).parents[1]/"Site/media/red-salt.webp",quality=93,method=6)


def bake():
    walk=approaches()
    lots,props=streets(walk)
    survey(lots,walk)
    rng=np.random.default_rng(8802)
    h,verge,salt,dune=relief(lots,rng)
    scatter(props,h,verge,salt,walk,rng)
    ground.export("RedSalt",BASES[0],props,SITES,ROADS,[],None,h,folder=OUT)
    plan=surface(lots,props,h,salt,dune,rng)
    chart(plan,h,lots,props)


if __name__=="__main__":
    # The shared atlas and survey writers read the extent from their module.
    ground.W,ground.H,ground.SPAN,ground.NORTH=W,H,SPAN,NORTH
    bake()
