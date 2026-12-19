"""Bake Foundry's street survey, relief and field textures with python Art/foundry.py."""
import base64
import json
from collections import Counter
from math import atan2, cos, degrees, hypot, radians, sin
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt, gaussian_filter, label
from scipy.spatial import cKDTree

import ground
from ground import H, NORTH, SPAN, W, path, project, saturate
from hud import FIELD as OUT, save
from paint import image, noise, rgb

WORKS, PARK, SQUARE, YARD, HEIGHTS = TOWNS = [(370,300),(435,694),(640,512),(845,330),(910,724)]
BASES = [(238,176),(1042,848),(158,936),(1134,80)]
SITES = [(462,370),(618,588),(818,654)]
TOWERS = {"Slab":31,"CourtTower":22}
X,Z = np.arange(W+1,dtype="f")[None,:],np.arange(H+1,dtype="f")[:,None]


def reflect(nodes):
    return [(W-x,H-z) for x,z in nodes[::-1]]


# The two old arterial roads straighten into a cross at the civic square.
# Mirror the approach bends and junctions, then fit the side streets to each district.
MILL = [(-44,86),(116,110),(184,148),(228,163),(264,160),(293,219),
        (312,278),(335,298),WORKS,(419,301),(469,325),(489,381),
        (512,440),(546,493),(582,511),(612,512)]
RIDGE = [(199,894),(294,851),(354,776),(389,711),
         (415,694),PARK,(483,694),(531,678),(574,638),(629,611),(640,570),(640,544)]
BELT = [(-44,288),(106,302),(214,268),(312,278)]
WEST = [(184,148),(184,225),(214,268),(237,362),(207,454),(231,571),
        (281,661),(311,716),(354,776)]
CROSS = [(370,224),WORKS,(370,361),(390,438),(467,480),(546,493)]
SPINE = [(419,301),(533,270),(621,282),(708,300),(797,330)]
LINK = [(214,268),(286,372),(390,438),(420,508),(396,590),(435,643),PARK,(435,751),
        (485,810),(551,855),(580,939),(552,1070)]
SIDE = [(-40,795),(126,781),(206,749),(311,716),(389,711)]
ESTATE = [(354,776),(435,751),(522,750),(615,772),(698,819),(753,880),(767,1070)]
ROADS = [
    (9,MILL+[SQUARE]+reflect(MILL)), (8,[(148,949),(139,915),(154,899)]+RIDGE+[SQUARE]+reflect(RIDGE)+[(1122,131),(1157,108),(1144,67)]),
    (5,[(228,-52),(228,163)]),(5,[(1052,1076),(1052,861)]),
    (5,[(148,1076),(148,949)]),(5,[(1144,-52),(1144,67)]),
    (6.2,BELT),(6.2,reflect(BELT)),(5.6,WEST),(5.6,reflect(WEST)),
    (6,CROSS),(6,reflect(CROSS)),(6.5,SPINE),(6.5,reflect(SPINE)),
    (5.4,LINK),(5.4,reflect(LINK)),(6,SIDE),(6,reflect(SIDE)),
    (5,ESTATE),(5,reflect(ESTATE)),
    # Freight yards, hill roads and the long wooded bypasses.
    (5,[(370,224),(366,161),(354,98),(328,-45)]),
    (5,[(910,800),(928,875),(957,940),(993,1072)]),
    (4.5,[(228,163),(354,98),(458,115),(527,144)]),
    (4.5,[(1052,861),(957,940),(851,930),(753,880)]),
    (4.6,[(148,949),(85,909),(68,841),(126,781),(128,687),(85,574),
          (106,470),(106,302),(116,110),(66,-42)]),
    (4.6,[(1144,67),(1211,138),(1215,207),(1154,243),(1173,376),(1195,450),
          (1184,558),(1174,722),(1164,914),(1200,1072)]),
    (5.2,[(-45,560),(85,574),(231,571),(320,548),(420,508),(491,514),(546,493)]),
    (5.2,[(1325,442),(1195,450),(1049,453),(972,468),(860,516),(791,508),(734,531)]),
    (4.8,[(294,851),(381,902),(485,810)]),
    (4.4,[(381,902),(380,972),(343,1072)]),
    (4.4,[(986,173),(970,111),(940,-40)]),
    (4.8,[(986,173),(906,140),(795,214)]),
    (4.5,[(615,772),(638,708),(574,638)]),
    (4.5,[(665,252),(642,316),(706,386)]),
    # The old rolling mill, truck scales and machine shops.
    (4.8,[(293,219),(370,224),(426,232),(468,257),(469,325)]),
    (4.1,[(312,278),(352,254),(419,255),(468,257),(533,270)]),
    (4.2,[(286,372),(320,353),(370,361),(423,368),(460,382),(489,381)]),
    (4.4,[(335,298),(333,329),(320,353),(343,415),(390,438)]),
    (4.1,[(419,255),(419,301),(423,368),(445,421),(467,480)]),
    (3.8,[(237,362),(286,372),(272,449),(231,571)]),
    # North Park. A crescent on the high side and a foot-only meadow in the west.
    (4.8,[(281,661),(337,628),(396,590),(468,596),(546,576),(582,511)]),
    (4.5,[(435,643),(476,639),(531,678),(522,750)]),
    (4.1,[(389,711),(389,739),(435,751),(484,742),(483,694),(476,639)]),
    (3.8,[(396,590),(387,654),(389,711)]),
    (4.1,[(522,750),(583,721),(638,708)]),
    (4.2,[(294,851),(243,827),(206,749),(231,571)]),
    # Union's inner boulevard, the back streets of the theatre block and a tram loop.
    (6,[(582,511),(585,554),(603,568),(640,570),(682,568),(699,553),(698,513)]),
    (6,[(582,511),(581,470),(598,455),(640,454),(680,456),(696,468),(698,513)]),
    (4.2,[(489,381),(553,395),(590,414),(598,455)]),
    (4.4,[(640,454),(629,414),(590,414),(546,445),(512,440)]),
    (4.2,[(546,493),(546,542),(546,576),(574,638)]),
    (4.2,[(546,576),(564,594),(603,568)]),
    (4.1,[(734,531),(737,490),(734,448),(706,386)]),
    (4.1,[(682,568),(705,606),(771,628),(791,508)]),
    (4.2,[(629,611),(664,610),(705,606),(737,564),(734,531)]),
    (4.2,[(696,468),(734,448),(814,429),(852,487),(860,516)]),
    (3.8,[(737,490),(760,483),(782,478),(813,478),(852,487)]),
    (4.1,[(533,270),(558,319),(542,354),(553,395)]),
    (4.4,[(489,381),(542,354),(597,340),(642,316),(708,300)]),
    (4.1,[(638,708),(689,699),(729,658),(771,628)]),
    (4.6,[(698,819),(719,775),(689,699),(664,610)]),
    # Rail Yard. Keep sidings level between two parallel loading streets.
    (5,[(845,381),YARD,(845,276),(845,214)]),
    (4.8,[(706,386),(760,375),(845,381),(918,377),(999,363)]),
    (4.4,[(795,214),(845,214),(914,218),(986,173)]),
    (4.2,[(708,300),(745,276),(845,276),(927,276),(969,308)]),
    (4.4,[(797,330),(805,374),(814,429),(884,434),(918,377),(918,330),(927,276)]),
    (4.2,[(918,377),(972,468),(943,549),(951,599)]),
    # Heights. Stagger the ends of the rows to break sight into the hill estate.
    (5.1,[(791,508),(813,571),(890,586),(951,599),(994,652),(968,746)]),
    (4.2,[(860,516),(858,621),(857,675),(861,723),(864,768),(910,800)]),
    (4.5,[(791,643),(821,637),(857,675),(910,663),(965,675),(994,652)]),
    (4.4,[(968,746),(957,789),(910,800),(855,811),(811,699)]),
    (4.1,[(910,663),(890,586),(972,468)]),
    (4.3,[(1049,453),(1088,583),(1066,756)]),
]

# Abandoned standard-gauge railway. The switches and worn paths are ground paint,
# never invisible collision. Reserve the ballast shoulders before placing walls.
MAIN = [(-40,484),(108,430),(174,369),(300,246),(452,198),(592,226),
        (709,291),(787,296),(905,296),(983,300),(1105,374),(1316,557)]
RAILS = [MAIN]+[[(709,291),(767,296+shift),(836,296+shift),(920,296+shift),(983,300)]
                for shift in (-14,-7,7)]

# A formal recreation ground and a former quarry reclaimed as a hillside park.
GREENS = [(340,684,39,42),(763,748,36,52),(585,335,25,20),(991,446,22,32)]
PITCH = (340,675)
COURT = (747,722)
WALKS = [[(311,716),(331,705),(356,704),(361,686),(360,653),(343,643),(337,628)],
         [(281,661),(310,658),(320,675),(323,697),(331,705),(377,705),(389,711)],
         [(320,675),(323,650),(343,643)],[(361,686),(389,711)],
         [(719,775),(735,742),(761,740),(788,740),(798,774),(771,792),(747,778),(735,742)],
         [(689,699),(735,702),(762,702),(802,698),(857,675)],[(762,702),(767,722),(761,740)]]
POSTS = {(x,z):[(x+u,z+v) for u in (-17,17) for v in (-17,17)] for x,z in TOWNS}
OBJECTIVES = TOWNS+[post for group in POSTS.values() for post in group]
LANDMARK = dict(CourtWall=1.9,YardWall=3.6,KilnStack=1.8,ClockHall=3.5,Granary=3,SaltBench=1.4)
HALF = {p["name"]:(p["x"],p["z"]) for p in json.loads((OUT/"Architecture.json").read_text())["buildings"]}
HALF.update(Farm=(2.845,2.85),Mill=(3.1,2.85),Barn=(3.9,3.37),Hangar=(4.1,6.35),Ruin=(2.9,2.9))
HALF.update({name:(8.5,5.25) for name in TOWERS})


def inset(field,x,z,r):
    area=np.s_[max(0,z-r):min(field.shape[0],z+r+1),max(0,x-r):min(field.shape[1],x+r+1)]
    return field[area],X[:,area[1]]-x,Z[area[0]]-z


def reserve(clear,x,z,r):
    # Only update cells within reach of the largest candidate footprint.
    a,u,v=inset(clear,x,z,int(r)+15)
    np.minimum(a,np.hypot(u,v)-r,out=a)


def distance(routes):
    # Keep all four height samples of each road cell on the graded bed.
    mask,_=ground.roadmask(2*SPAN,routes)
    cropped=np.asarray(mask)[2*(NORTH-H):2*NORTH,64:64+2*W][::-1]
    bed=np.pad(cropped.reshape(H,2,W,2).any(axis=(1,3)),1)
    return distance_transform_edt(~(bed[:-1,:-1]|bed[1:,:-1]|bed[:-1,1:]|bed[1:,1:])).astype("f")


def easements(verge,rail):
    # Preserve foot passage from both opening companies to the two closest blocks.
    alleys=Image.new("L",(W+1,H+1),255)
    for a,b in BASES[:2]:
        start=(a+6,b+5) if a<W/2 else (a-6,b-5)
        side=1 if a<W/2 else -1
        for (x,z),posts in POSTS.items():
            for i,post in enumerate(sorted(posts,key=lambda p:hypot(p[0]-a,p[1]-b))[:2]):
                route=[start,post]
                if (x,z)==SQUARE:
                    bends=[(-45,-45),(-29,-29)] if i==0 else [(-60,-30),(-54,0),(-17,0)]
                    route[1:1]=[(x+side*u,z+side*v) for u,v in bends]
                elif (x,z)==(HEIGHTS if a<W/2 else WORKS):
                    route[1:1]=[(640+side*u,512+side*v) for u,v in [(-47,-47),(47,47)]]
                ImageDraw.Draw(alleys).line(route,0,2)
    clear=np.minimum(np.minimum(verge-1.5,rail-1.5),distance_transform_edt(alleys)-.9).astype("f")
    for x,z in BASES: reserve(clear,x,z,64)
    for x,z in SITES: reserve(clear,x,z,12)
    for x,z in OBJECTIVES: reserve(clear,x,z,8.5)
    return clear


def bearings(p):
    normal=np.gradient(p,axis=0)[:,::-1]*(-1,1)
    return normal/np.linalg.norm(normal,axis=1)[:,None]


def street_rows():
    # Give a whole row the bearing of the kerb, including on bends.
    for w,nodes in ROADS:
        p=path(nodes)
        yield w,p,bearings(p)


def buildings(clear):
    rng=Random(638)
    lots=[]
    frontage=clear.copy()
    for x,z,rx,rz in GREENS:
        reserve(frontage,x,z,min(rx,rz))

    def put(name,x,z,yaw):
        if not (14<x<W-14 and 14<z<H-14): return
        if name in HALF:
            w,h=HALF[name]
            r=round(max(h+.38,min(w,h)+.82),1)
            span=max(hypot(w,h)+.4,r)
        else:
            r=LANDMARK.get(name,2.7 if name=="Cistern" else 2)
            span=3.6 if name=="Stores" else r+.75
        if frontage[z,x]<span: return
        p=dict(model=name,x=x,z=z,yaw=yaw,radius=r,size=1)
        if name in LANDMARK: p.update(model="Landmark",variety=name)
        lots.append(p)
        reserve(frontage,x,z,span+1.65)
        reserve(clear,x,z,span+1)

    # Civic square: four inner courts with shops on the corners and slab ends facing
    # garden passages. No tower occupies a capture post or closes its access lane.
    for a in (-1,1):
        for b in (-1,1):
            put("Slab",640+a*38,512+b*17,0 if b>0 else 180)
            put("CourtTower",640+a*17,512+b*38,90*a)
            if a!=b: put("Drapers",640+a*41,512+b*41,180 if b>0 else 0)

    # Leave spaces along the sorting tracks for loading, and keep the water
    # tanks, towers and school in their authored groups before infilling.
    for x in (744,765,786,807): put("GoodsHall",x,255,180)
    for name,x,z,yaw in [
            ("Stores",823,266,0),("KilnStack",834,265,0),("Hangar",863,255,180),("KilnStack",953,265,0),
            ("SaltBench",631,521,-3),("SaltBench",649,503,177),
            ("CourtWall",378,309,90),("SaltBench",360,292,0),
            ("SaltBench",902,714,-90),("SaltBench",920,732,90),
            ("Smithy",798,316,179),("Mill",811,317,182),("Ruin",876,311,-13),
            ("KilnStack",838,320,0),("CourtWall",835,338,0),("CourtWall",853,340,180),
            ("ClockHall",401,683,-90),("Schoolhouse",401,662,-87),("Chapel",466,731,8),
            ("TownHall",446,733,180),("ClockHall",475,708,-90),("Printworks",404,730,-176),
            ("LoomWorks",350,339,-3),("CustomsHouse",389,343,180),("Hangar",384,264,0),
            ("Cistern",400,269,0),("Cistern",410,269,0),("Smithy",336,281,168),
            ("Granary",883,363,180),("Granary",893,363,180),("Cistern",903,363,0),
            ("GoodsHall",882,344,0),("GoodsHall",901,344,0),("LoomWorks",819,364,-180),
            ("Tenement",889,685,180),("Chapel",929,778,10),("TownHall",933,690,171)]:
        put(name,x,z,yaw)

    # The breaks between these two rows connect shops to the factory yard.
    for name,a,b,yaw in [("Slab",762,498,14),("CourtTower",786,493,3),("CourtTower",810,493,-6),
                         ("CourtTower",757,467,195),("Slab",781,462,185),("Slab",805,462,177)]:
        put(name,a,b,yaw)

    # Long slab estates on the ridge, shorter apartment courts along the tram line.
    estates=[(640,512,145),(913,723,128),(461,708,107),(687,699,68),
             (532,366,67),(349,338,68),(819,372,63),(1008,584,64)]
    for w,p,normal in street_rows():
        for s in (-1,1):
            for i in range(rng.randrange(40,135),len(p)-30,121):
                x,z=p[i]
                if not any(hypot(x-a,z-b)<r for a,b,r in estates): continue
                n=normal[i]*s
                u,v=map(round,p[i]+n*(w/2+13.8))
                name="Slab" if (u>870 or abs(u-640)<115) and rng.random()<.64 else "CourtTower"
                put(name,u,v,round(degrees(atan2(*n))))

    retail=("Tenement","Drapers","Bakery","PostOffice","Lodge","Printworks","Inn","Tenement")
    works=("Smithy","GoodsHall","Barn","Hangar","Ruin","Mill","LoomWorks","Creamery")
    edges=("Farm","Mill","Lodge","Tenement","Ruin","Smithy")
    # Leave stretches of open hillside between districts. Along industrial roads
    # the large doors face the yard. Short shops turn into gaps between them.
    for w,p,normal in street_rows():
        for s in (-1,1):
            for i in range(rng.randrange(26,85),len(p)-15,57):
                x,z=p[i]
                dist,town=min((hypot(x-a,z-b),(a,b)) for a,b in TOWNS)
                if dist>130 and rng.random()>(.42 if dist<190 else .12 if dist<256 else .035): continue
                model=rng.choice(edges if dist>176 else works if town in (WORKS,YARD) else retail)
                n=normal[i]*s
                u,v=map(round,p[i]+n*(w/2+hypot(*HALF[model])+rng.uniform(2.9,4.2)))
                put(model,u,v,round(degrees(atan2(*n))))

    # Short returns create firing positions between storefronts, with separate
    # pedestrian gaps. Avoid long barriers across the main through streets.
    for w,p,normal in street_rows():
        for i in range(25,len(p),43):
            x,z=p[i]
            d,town=min((hypot(x-a,z-b),(a,b)) for a,b in TOWNS)
            if d>110 and (d>215 or rng.random()>.12): continue
            n=normal[i]*rng.choice((-1,1))
            kind=rng.choice(("YardWall","CourtWall","CourtWall","SaltBench","KilnStack","Stores")
                            if town in (WORKS,YARD) else ("YardWall","CourtWall","SaltBench"))
            u,v=map(round,p[i]+n*(w/2+LANDMARK.get(kind,3.6)+3.6))
            put(kind,u,v,round(degrees(atan2(*n))))
    return lots


def ease(t):
    t=saturate(t)
    return t*t*(3-2*t)


def relief(lots,verge,rail):
    rng=np.random.default_rng(1141)
    def patch(n):
        return noise(rng,W+1,H+1,n,round(n*H/W))
    # Old spoil tips and quarried shoulders sit above a shallow rail cutting.
    broad,fold,chip=map(patch,(13,42,136))
    u=X+6*fold+2*chip
    v=Z+6*patch(33)+2*patch(135)
    h=15+1.9*broad+.55*fold+.19*chip
    for a,b,rx,rz,lean,rise in [
            (820,741,205,146,-.53,18),(443,738,222,173,.46,10),(623,500,163,113,-.4,3),
            (286,281,155,102,-.3,-4),(918,311,241,105,.25,-6),(596,212,208,106,-.3,-3),
            (638,897,85,61,.4,12),(65,710,75,221,-.13,16),(1140,562,91,177,.5,15),
            (222,502,84,147,-.26,14),(590,76,128,52,-.5,7),(458,536,98,53,-.2,-5)]:
        h+=rise*np.exp(-((X-a+lean*(Z-b))/rx)**2-((Z-b)/rz)**2)
    for x,z,rx,rz,lean in [(293,550,46,83,.56),(488,204,68,38,.74),(754,847,74,39,-.4),
                           (1063,370,81,41,-1),(1183,805,41,98,-.38),(637,661,61,31,.33),
                           (122,504,48,97,.52),(268,843,58,52,-.5),(1017,565,40,78,.67)]:
        d=np.hypot((u-x+lean*(v-z))/rx,(v-z)/rz)
        h+=5.5*ease((1.35-d)*2.2)+4*ease((.84-d)*3.9)+3*ease((.48-d)*5)
    h+=(10.5+1.45*np.cos(X/190)-h)*ease((50-rail)/44)
    for (x,z),alt in zip(TOWNS,[12,23,18,10,29]):
        h+=(alt-h)*ease((115-np.hypot(X-x,Z-z))/74)
    for x,z in BASES:
        h+=(15-h)*ease((161-np.hypot(X-x,Z-z))/90)
    # Level the railway through the sidings. The outlying line can climb gently.
    grade=gaussian_filter(h,44)
    grade+=(10.25-grade)*ease((245-np.hypot(X-845,(Z-296)*1.6))/117)
    h+=(grade-h)*ease((48-np.minimum(verge,rail))/34)
    for x,z in BASES:
        h+=(15-h)*ease((140-np.hypot(X-x,Z-z))/75)
    for (x,z),rx,rz in [(PITCH,16,25),(COURT,9,16)]:
        border=np.maximum(abs(X-x)-rx,abs(Z-z)-rz)
        h+=(h[z,x]-h)*ease((19-border)/19)
    # Cut terraces around the actual foundation, including both ends of a slab.
    # Blend adjoining shoulders by distance. Foundation edges are always level.
    grade=np.zeros_like(h)
    weight=np.zeros_like(h)
    for x,z,w,l,yaw in ([(a,b,8,8,0) for a,b in SITES]+[
            (p["x"],p["z"],*HALF.get(p["model"],(p["radius"],p["radius"])),p["yaw"]) for p in lots]):
        r=int(hypot(w,l))+11
        pad,dx,dz=inset(grade,x,z,r)
        alpha,_,_=inset(weight,x,z,r)
        c,s=cos(radians(yaw)),sin(radians(yaw))
        dist=np.hypot(np.maximum(abs(dx*c-dz*s)-w,0),np.maximum(abs(dx*s+dz*c)-l,0))
        k=ease((10-dist)/9)
        influence=k/np.maximum(.0001,1-k)
        pad+=h[z,x]*influence
        alpha+=influence
    bed=np.minimum(verge,rail)
    return np.round(h+(grade-h*weight)/(1+weight)*ease(bed/2),2)


def planting(clear,verge,h):
    rng=Random(921)
    props=[]
    def grow(x,z,model,space):
        if not (4<x<W-4 and 4<z<H-4) or clear[z,x]<space: return
        size=round(rng.uniform(.67,1.12),2)
        p=dict(x=x,z=z,model=model,yaw=rng.randrange(360),size=size,radius=-1 if model=="Tuft" else 0)
        if model=="Aspen1" and rng.random()<.36: p["variety"]="Copper"
        if model=="Brush" and rng.random()<.66: p["variety"]="Briar"
        if model=="Stone": p["variety"]=rng.choice(("Scree","Ledge"))
        props.append(p)
        reserve(clear,x,z,space)

    # Formal avenues stop at crossings. Coppices leave the meadow and the
    # walk between apartment courts open, with gaps in the trees for vehicles.
    for (x,z),rx,rz in [(PITCH,18,27),(COURT,11,18)]:
        clear[z-rz:z+rz+1,x-rx:x+rx+1]=0
    for w,p,normal in street_rows():
        if w<5: continue
        for i in range(30,len(p),59):
            x,z=p[i]
            if min(hypot(x-a,z-b) for a,b in TOWNS)>220 and rng.random()<.68: continue
            for side in (-1,1):
                a,b=map(round,p[i]+side*normal[i]*(w/2+5.25))
                grow(a,b,rng.choice(("Aspen0","Aspen1")),2.48)

    woods=np.zeros_like(h)
    for x,z,rx,rz in GREENS+[(145,648,41,178),(228,790,107,54),(345,496,48,80),(553,880,119,60),
                            (731,629,70,43),(897,856,54,77),(1063,624,86,80),(1082,299,91,50),
                            (593,162,161,42),(290,113,103,49),(617,520,113,75),(447,681,110,74)]:
        woods+=np.exp(-((X-x+.22*(Z-z))/rx)**2-((Z-z)/rz)**2)
    rng2=np.random.default_rng(812)
    woods+=.32*noise(rng2,W+1,H+1,37)+.15*noise(rng2,W+1,H+1,104)
    walks=distance([(2,nodes) for nodes in WALKS])
    slope=np.hypot(*np.gradient(h))
    for _ in range(26000):
        x,z=rng.randrange(5,W-4),rng.randrange(5,H-4)
        if clear[z,x]<.9 or walks[z,x]<1.5: continue
        grove=woods[z,x]
        if grove>.49 and slope[z,x]<.28 and rng.random()<.46:
            grow(x,z,rng.choice(("Aspen0","Aspen1","Aspen1")),2.78)
        elif slope[z,x]>.31 and verge[z,x]>7 and rng.random()<.65:
            grow(x,z,"Stone",2.82)
        elif grove>.31 and rng.random()<.19:
            grow(x,z,"Brush",1.22)
        elif rng.random()<.069:
            grow(x,z,"Tuft",.91)
    return props


def check_survey(h):
    """Check the exported cell convention with the outer envelope of solid scenery."""
    layout=json.loads((OUT/"Foundry.json").read_bytes())
    props=layout["props"]
    packed=np.frombuffer(base64.b64decode(layout["roads"]),dtype=np.uint8)
    roads=np.unpackbits(packed,bitorder="little").reshape(H,W).astype(bool)
    assert label(roads)[1]==1, "Broken street"
    assert np.array_equal(np.fromfile(OUT/"FoundryHeights.bytes","<i2"),np.rint(h*100).ravel())
    dx,dz=np.diff(h,axis=1),np.diff(h,axis=0)
    grade=.5*np.hypot(dx[1:]+dx[:-1],dz[:,1:]+dz[:,:-1])
    assert grade[roads].max()<.32, "Steep street"
    foot=np.ones_like(roads)
    wheel=foot.copy()
    doors=[]

    def solid(x,z,r,w,l,yaw):
        c,s=cos(radians(yaw)),sin(radians(yaw))
        f,u,v=inset(foot,x,z,15)
        t,_,_=inset(wheel,x,z,15)
        u,v=u+.5,v+.5
        if w:
            extra=.5*(abs(c)+abs(s))
            outside=(abs(u*c-v*s)>w+extra)|(abs(u*s+v*c)>l+extra)
            f &= outside
            t &= outside
            doors.append((int(x-(r+1.2)*s),int(z-(r+1.2)*c)))
        dist=np.hypot(u,v)
        f &= dist>r+.55
        t &= dist>r+1.68

    for x,z in BASES:
        solid(x,z,6,0,0,0)
        assert np.ptp(inset(h,x,z,43)[0])==0, (x,z)
    for (x,z),name,yaw in zip(SITES,["Farm","Relay","Mill"],[12,0,-34]):
        solid(x,z,3.6,*HALF.get(name,(0,0)),yaw)
    for p in props:
        name=p["model"]
        if name in ("Brush","Tuft"): continue
        r=p["radius"]
        if name.startswith("Aspen"): r=.55
        if name=="Stone": r=1.7*p["size"]
        if name=="Landmark": r+=.5
        solid(p["x"],p["z"],r,*HALF.get(name,(0,0)),p["yaw"])
    for x,z in TOWNS:
        structures=[p for p in props if p["model"] in HALF and
                    max(abs(p["x"]-x),abs(p["z"]-z))<=52]
        assert len(structures)>=4, ("Sparse capture area",x,z)
        if (x,z)==SQUARE: assert sum(p["model"] in TOWERS for p in structures)>=8
    assert wheel[roads].all(), ("Blocked carriageway",np.argwhere(roads&~wheel)[:8])
    for open_cells in (foot,wheel):
        connected=label(open_cells)[0]
        main=connected[BASES[0][1]-13,BASES[0][0]-10]
        assert main
        for x,z in OBJECTIVES:
            area,u,v=inset(connected,x,z,8)
            assert (area[np.hypot(u+.5,v+.5)<=7]==main).all(), ("Blocked approach",x,z)
        for x,z in BASES:
            a=x+(-10 if x<W/2 else 10)
            spur=roads[:z-13,a] if z<H/2 else roads[z+13:,a]
            assert spur.all(), ("Broken convoy spur",x,z)
        if open_cells is foot:
            misses=[(x,z) for x,z in doors if connected[z,x]!=main]
            assert not misses, ("Inaccessible front steps",misses)
    print(int(roads.sum()),"connected road cells,",len(doors),"front steps,",len(OBJECTIVES),"clear objectives")


def footprint(x,z,yaw,w,l):
    c,s=cos(radians(yaw)),sin(radians(yaw))
    return [(x+c*u+s*v,z-s*u+c*v) for u,v in ((-w,-l),(w,-l),(w,l),(-w,l))]


def paving(n,lots):
    # Draw below the texture's pixel pitch to keep a rail, road stripe and
    # turnout distinct even on streets diagonal to the metre grid.
    k=n*2/SPAN
    layer=Image.new("RGBA",(n*2,n*2))
    pen=ImageDraw.Draw(layer)

    def xy(points):
        return list(map(tuple,(np.asarray(points)*(1,-1)+(32,NORTH))*k))
    def line(points,tone,width):
        pen.line(xy(points),tone,max(1,round(width*k)),"curve")
    def rect(x,z,w,l,yaw,tone):
        pen.polygon(xy(footprint(x,z,yaw,w,l)),tone)
    def circle(x,z,r,tone):
        pen.circle(((x+32)*k,(NORTH-z)*k),r*k,outline=tone,width=2)

    # Grey stockyards and the slag-stained strip between the sorting tracks.
    for x,z,w,l,yaw in [(845,303,94,41,0),(786,251,58,16,0),(373,258,47,21,0),
                       (399,340,25,22,2),(516,357,36,17,16)]:
        rect(x,z,w,l,yaw,"#897f70")
    for x,z in TOWNS:
        r=49 if (x,z)==SQUARE else 25
        rect(x,z,r,r,0,"#a4a091" if (x,z)==SQUARE else "#989485")
    # Flush brick panels, expansion strips and compass inlays in the civic courts.
    for a in (-1,1):
        for b in (-1,1):
            x,z=640+a*17,512+b*17
            rect(x,z,9.4,9.4,0,"#786d61")
            rect(x,z,8.9,8.9,0,"#a18570")
            rect(x,z,5.65,5.65,45,"#b9ac93")
            circle(x,z,3.1,"#796658")
            circle(x,z,2.55,"#826c58")
            for j in (27,47):
                rect(640+a*j,512+b*27,.23,21,0,"#786e5f")
                rect(640+a*27,512+b*j,21,.23,0,"#786e5f")
    for x,z in BASES:
        rect(x,z,17,15,0,"#928b7c")
        for u in (-15,12):
            for v in (-8,-4,0,4,8):
                line([(x+u,z+v),(x+u+3,z+v)],"#c9b485",.25)
    for x,z in SITES: rect(x,z,6,6,0,"#a19c8e")
    rows=list(street_rows())
    kerb=cKDTree(np.concatenate([p[::4] for _,p,_ in rows]))
    for p in lots:
        x,z,yaw,name=p["x"],p["z"],p["yaw"],p["model"]
        w,l=HALF.get(name,(p["radius"],p["radius"]))
        cargo=name in ("Hangar","GoodsHall","LoomWorks","Stores")
        if name=="Landmark": continue
        rect(x,z,w+1.8,l+1.75,yaw,"#867f73" if cargo else "#a39f93")
        c,s=cos(radians(yaw)),sin(radians(yaw))
        door=np.array([x-s*l,z-c*l])
        distance_to_lane,edge=kerb.query(door)
        target=kerb.data[edge]
        if (target-door)@(-s,-c)<0 or distance_to_lane>18:
            target=door-(s*5,c*5)
        line([door,target],"#959181",5.6 if cargo else 2.4)
        if cargo or name in TOWERS:
            for side in (-1,1):
                u=side*(w-.6)
                line([(x+c*u-s*v,z-s*u-c*v) for v in (l+.6,l+4.6)],"#ccb681",.24)
    for nodes in WALKS: line(path(nodes),"#ab9f86",2.24)

    # A worn five-a-side pitch, and the red hardcourt in the hillside estate.
    white="#dad6ba"
    for (x,z),w,l,tone in [(PITCH,14,23,"#728051"),(COURT,6,12,"#aa7257")]:
        rect(x,z,w+2,l+3,0,tone)
        corners=footprint(x,z,0,w,l)
        line(corners+corners[:1],white,.22)
        line([(x-w,z),(x+w,z)],white,.22)
        if (x,z)==PITCH:
            circle(x,z,4,white)
            for v in (-1,1):
                line([(x+u,z+v*(l-t)) for u,t in [(-8,0),(-8,7),(8,7),(8,0)]],white,.24)
                line([(x-2,z+v*(l+1)),(x+2,z+v*(l+1))],"#485140",.65)
        else:
            line([(x,z-6),(x,z+6)],white,.17)
            for v in (-1,1):
                line([(x-5,z+v*6),(x+5,z+v*6)],white,.17)
                line([(x+v*5,z-l),(x+v*5,z+l)],white,.17)

    # Cast kerbs first across the full network, then the continuous carriageway.
    for w,p,normal in rows: line(p,"#aba99c",w+3.15 if w>=6 else w+1.92)
    for w,p,normal in rows: line(p,"#424545",w+.53)
    for w,p,normal in rows: line(p,"#626566" if w>=6 else "#737472",w)

    nodes=Counter(q for _,route in ROADS for q in route)
    crossings=cKDTree([p for p,count in nodes.items() if count>1])
    for w,p,normal in rows:
        if w<5: continue
        distance_to_cut=crossings.query(p)[0]
        runs=np.flatnonzero(np.diff(np.r_[False,distance_to_cut>6,False])).reshape(-1,2)
        for a,b in runs:
            if b-a<24: continue
            if w>6:
                for side in (-1,1):
                    line(p[a:b]+normal[a:b]*(w/2-.43)*side,"#c5c5af",.15)
            for i in range(a+6,b-13,39):
                line(p[i:i+14],"#d3a454" if w>=8 else "#c9c5b1",.27 if w>=8 else .19)
        # Zebra crossings square to the actual tangent, plus a setback stop bar.
        for x,z in TOWNS:
            gaps=np.hypot(*(p-(x,z)).T)
            middle=gaps.argmin()
            if gaps[middle]>2: continue
            for sign in (-1,1):
                j=middle+sign*47
                if not 0<=j<len(p): continue
                side=normal[j]*sign
                along=side[::-1]*(1,-1)
                for t in np.arange(.5,w-.24,.87):
                    centre=p[j]+side*(t-w/2)
                    line([centre-along*1.44,centre+along*1.44],white,.47)
                at=p[j]+along*2.8
                line([at+side*.38,at+side*(w/2-.3)],white,.38)
                if w>=8:
                    turn=at+along*8+side*w*.25
                    line([turn+along*2,turn-along],white,.37)
                    line([turn+side*.69,turn-along,turn-side*.69],white,.28)

    # Faded loading bays and a hatched keep-clear apron at the rail crossing.
    for x in (*range(739,836,6),*range(863,938,6)):
        line([(x,262),(x,270),(x+5,270),(x+5,262)],"#b4a489",.18)
    for i in range(8):
        x=851+2*i
        line([(x,271),(x+5,265)],"#d1a557",.44)
    # Oxidised ballast, dark ties and narrow steel rail heads. Replace sleepers
    # with flat crossing panels at road level so traffic can pass over the tracks.
    lane=ground.roadmask(SPAN,ROADS)[0]
    for route in RAILS: line(path(route),"#817567",3.9)
    for route in RAILS:
        p=path(route)
        normal=bearings(p)
        line(p,"#6e6963",2.85)
        for pt,side in zip(p[::4],normal[::4]):
            a,b=pt
            if not -31<a<W+31: continue
            if lane.getpixel((int(a+32),int(NORTH-b))):
                line([pt-side*1.97,pt+side*1.97],"#86847c",.76)
            else:
                line([pt-side*1.28,pt+side*1.28],"#4a4036",.25)
        for sign in (-1,1):
            edge=p+normal*(.73*sign)
            line(edge,"#47362b",.3)
            line(edge,"#b8b7ac",.14)
    return layer.resize((n,n),Image.Resampling.LANCZOS)


def surface(h,lots,props,rail):
    n=4096
    unit=n/SPAN
    rng=np.random.default_rng(2984)
    def patch(k):
        return noise(rng,n,n,k)
    def mask(layer,blur=0):
        if blur: layer=layer.filter(ImageFilter.GaussianBlur(unit*blur))
        return np.asarray(layer,dtype="f")/255

    paving_map=paving(n,lots)
    lanes,ruts=ground.roadmask(n,ROADS,verge=True)
    paved=mask(paving_map.getchannel("A"))
    lane=mask(lanes,.21)
    rut=mask(ruts,.15)
    alt,slope,basin=ground.landform(h,n)
    grain=patch(2083)+.52*patch(1133)
    weather=patch(283)+.57*patch(581)
    wash=patch(58)+.48*patch(133)
    # The damp hollows keep their darker green. Coarser outcrops and the
    # yellowed exposed grass above the old pit follow the surveyed contours.
    dry=saturate(.34+.4*patch(13)+.14*wash+.135*weather-.22*basin+.012*(alt-17))
    tint=rgb("536d54")+(rgb("a6a569")-rgb("536d54"))*dry[:,:,None]
    # Bed of cinders around the sidings, weathered red iron in the old mills.
    works=np.exp(-((X-380)/124)**2-((Z-287)/96)**2)
    yard=np.exp(-((X-865)/168)**2-((Z-292)/104)**2)
    soot=project(np.maximum(ease(1-rail/14),yard*.9+works*.7),n)
    scrap=saturate((soot+.16*wash+.14*weather-.16)*1.3)*saturate(soot*5)
    tint+=(rgb("8e725b")-tint)*scrap[:,:,None]
    tint+=(rgb("605e58")-tint)*saturate(soot*1.8-1+.19*grain)[:,:,None]
    # Cooler, denser turf below the planted belts, dull straw on the open flanks.
    leaf=np.zeros_like(h)
    for p in props:
        if p["model"].startswith("Aspen"): leaf[p["z"],p["x"]]=1
    groves=project(saturate(gaussian_filter(leaf,12)*120),n)
    tint+=(rgb("38594a")-tint)*(groves*.74)[:,:,None]
    del leaf,groves,soot
    strata=np.sin(alt*4.1+weather+.78*grain)
    rock=saturate((slope-.22)*4+.24*wash+.2*weather+.12*grain)
    tint+=(rgb("817c74")-tint)*rock[:,:,None]
    shade=1+.034*wash+.048*weather+.063*grain-.078*basin+rock*.115*strata
    del dry,alt,slope,strata

    # Soften the torn edges, leaving the road paint legible in the wheel tracks.
    edge=mask(paving_map.getchannel("A"),1.7)
    fringe=saturate(edge-.7*paved+.31*weather+.19*grain)*saturate(edge*3)
    tint+=(rgb("988a71")-tint)*fringe[:,:,None]
    concrete=np.asarray(paving_map.convert("RGB"),dtype="f")
    worn=saturate(paved+(paved-edge)*.18+.13*grain+.17*weather)*saturate(4*paved)
    tint+=(concrete-tint)*worn[:,:,None]
    del concrete,edge
    shade+=worn*(.055*grain+.035*weather-.19*rut)
    # Sett joints in the plazas and larger expansion cuts in the freight aprons.
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit-32
    z=NORTH-(np.arange(n,dtype="f")[:,None]+.5)/unit
    for (a,b),width,depth,tile in [(SQUARE,50,50,1.18),((845,300),93,40,5.2),((372,260),45,20,4.1)]:
        pick=np.ix_(abs(z[:,0]-b)<depth,abs(x[0]-a)<width)
        u,v=(x[:,pick[1][0]]-a)/tile,(z[pick[0][:,0]]-b)/tile
        offset=u+(.5*(np.floor(v)%2) if tile<2 else 0)
        joint=np.minimum(abs((offset+.5)%1-.5),abs((v+.5)%1-.5))
        stain=np.sin(13.13*np.floor(v)+5.67*np.floor(offset))
        shade[pick]+=(.05*stain-.145*ease(1-joint*tile*5))*(1-lane[pick])
    gravel=saturate(rock+fringe*.54+.12*grain+scrap*.82)*(1-paved)
    gravel+=paved*saturate(.27+.15*weather+.12*grain-.18*lane+.17*rut)
    soil=saturate(np.maximum(worn,lane)+.48*fringe+.6*scrap)
    # Contact under eaves and ballast. Canopy shading has its own removable atlas.
    contact=Image.new("L",(n,n))
    pen=ImageDraw.Draw(contact)
    for p in props:
        name=p["model"]
        if name in ("Brush","Tuft") or name.startswith("Aspen"): continue
        a,b=p["x"],p["z"]
        if name in HALF:
            corners=footprint(a,b,p["yaw"],*HALF[name])
            pen.polygon([((u+32)*unit,(NORTH-v)*unit) for u,v in corners],255)
        else:
            pen.circle(((a+32)*unit,(NORTH-b)*unit),unit*max(p["radius"],p["size"]),208)
    shade*=1-.28*mask(contact,.75)-.14*mask(contact,2.6)
    atlas=image(tint*shade[:,:,None])
    atlas.putalpha(image(255*soil))
    save(atlas,OUT/"FoundryGround.png")
    save(image(255*saturate(gravel)).resize((2048,2048),Image.Resampling.BOX),OUT/"FoundryCover.png")
    ground.far_cover(props,"FoundryCanopy.png",folder=OUT)


def district(h,lots,growth):
    # Height wash and raking light. Leave names, unit pins and ownership to the HUD.
    level=project(h,SPAN*2)[2*(NORTH-H):2*NORTH,64:64+W*2]
    smooth=gaussian_filter(level,3)
    south,east=np.gradient(smooth,.5)
    slope=np.hypot(south,east)
    contour=abs((smooth+1.5)%3-1.5)/np.maximum(.02,slope)
    shade=(south+east)*79/(1+slope)-19*saturate(1-contour)
    with Image.open(OUT/"FoundryGround.png") as base:
        surface=base.convert("RGB").resize((SPAN*2,SPAN*2),Image.Resampling.LANCZOS)
    soil=np.asarray(surface.crop((64,2*(NORTH-H),64+W*2,2*NORTH)),dtype="f")
    shade+=.4*(soil[:,:,1]-gaussian_filter(soil[:,:,1],8))
    color=rgb("273d43")+saturate((smooth-9)/28)[:,:,None]*rgb("344234")
    paper=image(color+shade[:,:,None]+.26*(soil-rgb("72785d")))
    k=5
    ink=Image.new("RGBA",(W*k,H*k))
    pen=ImageDraw.Draw(ink)
    edges=Image.new("L",ink.size)
    cover=ImageDraw.Draw(edges)
    def xy(points):
        return list(map(tuple,np.asarray(points)*(k,-k)+(0,H*k)))
    for nodes in WALKS: pen.line(xy(path(nodes)),"#948d70",k*2)
    for (a,b),w,l in [(PITCH,14,23),(COURT,6,12)]:
        pen.polygon(xy(footprint(a,b,0,w,l)),"#798955" if (a,b)==PITCH else "#9c6551","#c6bb98",3)
        pen.line(xy([(a-w,b),(a+w,b)]),"#c6bb98",3)
    for p in growth:
        name=p["model"]
        if name=="Tuft": continue
        x,y=k*p["x"],k*(H-p["z"])
        r=k*p["size"]*(2.45 if name.startswith("Aspen") else 1.04)
        pen.circle((x+r*.45,y+r*.51),r,"#203537")
        pen.circle((x,y),r,"#736f62" if name=="Stone" else "#32564b")
        pen.circle((x-r*.19,y-r*.21),r*.72,"#889074" if p.get("variety")=="Copper" else
                   "#9e9687" if name=="Stone" else "#598061")
    # Reserve the alpha channel for the same road and roof edges as the survey shader.
    rows=list(street_rows())
    for scale in (.56,.44,.31):
        for w,p,normal in rows:
            side=normal*(w*scale)
            ribbon=xy(np.vstack((p+side,(p-side)[::-1])))
            inner="#e2cb92" if w>=7 else "#b8b9a2" if w>=5 else "#8b9b92"
            pen.polygon(ribbon,"#172e34" if scale==.56 else "#778077" if scale==.44 else inner)
            if scale==.44: cover.polygon(ribbon,255)
    for nodes in RAILS:
        track=path(nodes)
        pen.line(xy(track),"#273539",k*3)
        pen.line(xy(track),"#ad8a6d",k)
        for i in range(0,len(track)-3,30):
            a,b=track[i],track[i+3]
            p=(b-a)[::-1]*(-2.95,2.95)
            pen.line(xy([a-p,a+p]),"#c69a77",k)
    relays=[dict(x=x,z=z,model=name,yaw=yaw) for (x,z),name,yaw in
            [(SITES[0],"Farm",12),(SITES[2],"Mill",-34)]]
    for p in lots+relays:
        a,b,yaw,name=p["x"],p["z"],p["yaw"],p["model"]
        if name not in HALF:
            r=p["radius"]
            pen.polygon(xy(footprint(a,b,yaw,r,r*.54)),"#8d8374","#233237",2)
            continue
        w,l=HALF[name]
        corners=xy(footprint(a,b,yaw,w,l))
        reach=k*(TOWERS.get(name,7)*.21)
        pen.polygon([(u+reach,v+reach) for u,v in corners],"#16272e")
        cover.polygon(corners,255)
        warehouse=name in ("CustomsHouse","Hangar","GoodsHall","LoomWorks","Smithy")
        if name in TOWERS:
            pen.polygon(corners,"#eee0bc","#233639",3)
            pen.polygon(xy(footprint(a,b,yaw,w-1.08,l-1.08)),"#a6afb1","#46565a",3)
            pen.polygon(xy(footprint(a,b,yaw,3,1.5)),"#dad5bf","#4b5f66",3)
        else:
            pen.polygon(corners,"#c38c69" if warehouse else "#cdc7b2")
            middle=xy(footprint(a,b,yaw,w,0))[:2]
            pen.polygon([*middle,*corners[2:]],"#845749" if warehouse else "#89948f")
            pen.line(corners+corners[:1],"#1d3034",3)
            pen.line(middle,"#f3daad",3)
    ink=ink.resize(paper.size,Image.Resampling.LANCZOS)
    paper.paste(ink,mask=ink.getchannel("A"))
    coverage=edges.filter(ImageFilter.GaussianBlur(.52*k)).resize(paper.size,Image.Resampling.BOX)
    for p in lots+relays:
        if p["model"] in HALF:
            assert coverage.getpixel((2*p["x"],2*(H-p["z"])))>240, p
    paper.putalpha(coverage)
    save(paper,OUT/"FoundryDistrict.png")


def bake():
    verge=distance(ROADS)
    rail=distance([(3.2,line) for line in RAILS])
    clear=easements(verge,rail)
    lots=buildings(clear)
    h=relief(lots,verge,rail)
    growth=planting(clear,verge,h)
    props=lots+growth
    ground.export("Foundry",BASES[0],props,SITES,ROADS,h,folder=OUT)
    check_survey(h)
    surface(h,lots,props,rail)
    district(h,lots,growth)


if __name__=="__main__":
    bake()
