"""Bake a metre survey from ODbL outlines and Copernicus elevations (see docs/FORMULAS.md).
python Art/fallujah.py DATA [--frame west south east north] [--out FIELD]
DATA contains fal.json (Microsoft footprints), osm.json and water.json (OSM)
and the unmodified Copernicus GLO-30 tile named below.
Needs Shapely 2.1 or later and the usual ground bake dependencies.
After import run Holdfast/Bake city survey to save the house fronts and clear the streets.
"""
import argparse
import heapq
import json
import math
from pathlib import Path
from random import Random

import numpy as np
import shapely as sh
import shapely.affinity
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter, grey_opening, label, map_coordinates, minimum_filter
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import polygonize, substring, unary_union

import city_around
import city_streets
import ground
import land
from hud import FIELD, output, save
from paint import image, linear, noise, rgb

FRAME=(-1010,-1329,14,-305)
# Survey origin, 33.3535 N, 43.766 E. Local tangent plane, metres east and north.
EAST=111320*math.cos(math.radians(33.3535))
YARD, SHED=9, 35 # Metres of open ground a yard takes in on each side of the house, and the floor below which nobody lives.
CLOSED=Path(__file__).with_name("FallujahClosed.png")
DEM="Copernicus_DSM_COG_10_N33_00_E043_00_DEM.tif"
WATER,DEPTH=-3,5
WIDTH={"trunk":22,"primary":20,"secondary":14,"tertiary":10,"residential":6,
       "unclassified":6,"service":4.5,"living_street":5}
# Cars an hour each way on an ordinary day, by eye.
CARS={"trunk":500,"primary":400,"secondary":200,"tertiary":100,"residential":10,"unclassified":10,"service":3,"living_street":5}


def metres(lon,lat):
    return (lon-43.766)*EAST,(lat-33.3535)*110900


def point(node):
    return metres(node["lon"],node["lat"])


def polygons(g):
    if g.is_empty: return
    if g.geom_type=="Polygon": yield g
    else:
        for part in getattr(g,"geoms",()): yield from polygons(part)


def banks(elements):
    # OSM relation members can be open pieces of the same bank.
    def rings(parts):
        lines=[LineString([point(p) for p in part if p]) for part in parts if len(part)>1]
        return unary_union(list(polygonize(unary_union(lines))))
    areas=[]
    for way in elements:
        tags=way.get("tags",{})
        if tags.get("natural")!="water" and tags.get("waterway")!="riverbank": continue
        if way["type"]=="way":
            areas.append(rings([way["geometry"]]))
        else:
            def role(name):
                return rings([m.get("geometry",[]) for m in way["members"] if m["role"]==name])
            areas.append(role("outer").difference(role("inner")))
    return unary_union(areas)


def raster(region,frame):
    x,y,right,top=frame
    sh.prepare(region)
    return sh.intersects_xy(region,np.arange(x,right)[None,:]+.5,np.arange(y,top)[:,None]+.5)


def frontage(b,streets,buildings):
    # Prefer an unobstructed walk to the nearest street in front of the wall.
    ring=list(b.exterior.coords)
    choices=[]
    for i,(a,z) in enumerate(zip(ring,ring[1:])):
        wall=LineString([a,z])
        mid=wall.centroid
        road=streets.geometries[streets.nearest(mid)]
        goal=road.interpolate(road.project(mid))
        walk=LineString([mid,goal])
        front=(z[1]-a[1])*(goal.x-mid.x)>(z[0]-a[0])*(goal.y-mid.y)
        free=front and not any(buildings.geometries[j]!=b for j in buildings.query(walk,predicate="intersects"))
        choices.append(((wall.length<1.2,not free,not front,walk.length,-wall.length),i,wall))
    return min(choices)[1:]


def storeys(rng,b,edge,main,mosque):
    kind="mosque" if mosque else "hall" if b.area>400 else "shop" if edge.distance(main)<14 else "home"
    odds=(.12,.55,.33) if b.distance(main)<14 else (.25,.68,.07)
    return kind,1 if mosque or b.area<28 else rng.choice((1,2)) if b.area>900 else rng.choices((1,2,3),odds)[0]


def bearing(shapes):
    # The direction most of these outlines follow, as a turn below a right angle.
    x=y=0
    for s in shapes:
        c=np.asarray(s.exterior.coords)
        d=np.diff(c,axis=0)
        a=4*np.arctan2(d[:,1],d[:,0])
        n=np.hypot(d[:,0],d[:,1])**2
        x+=(n*np.cos(a)).sum()
        y+=(n*np.sin(a)).sum()
    return math.atan2(y,x)/4


def plots(ground,homes):
    # Land there was shared out with straight lines square to the street. Each cut runs along the back or the side of the
    # houses, the longest free one first: that is the wall down the middle of a block, which two rows have in common.
    turn=bearing([h for home in homes for h in home])
    def level(g): return sh.affinity.rotate(g,-turn,origin=(0,0),use_radians=True)
    def back(g): return sh.affinity.rotate(g,turn,origin=(0,0),use_radians=True)
    cell=level(ground)
    if len(homes)==1:
        # Nobody walls in more open ground than he uses.
        x0,y0,x1,y1=level(sh.union_all(homes[0])).bounds
        for part in polygons(back(cell.intersection(box(x0-YARD,y0-YARD,x1+YARD,y1+YARD)))):
            if part.intersects(homes[0][0]): yield part,homes[0]
        return
    flat=[level(sh.union_all(home)) for home in homes]
    walls=sh.STRtree([b for g in flat for b in polygons(g.buffer(-.3))])
    x0,y0,x1,y1=cell.bounds
    best=None
    for axis in (0,1):
        spans=sorted((g.bounds[axis],g.bounds[axis+2]) for g in flat)
        middles=np.array([(g.bounds[axis]+g.bounds[axis+2])/2 for g in flat])
        places={v for span in spans for v in span}
        far=spans[0][1]
        for a,b in spans[1:]:
            if a-far>3: places.add((a+far)/2)
            far=max(far,b)
        for at in places:
            left=int((middles<at).sum())
            if left in (0,len(homes)): continue
            line=LineString([(at,y0-1),(at,y1+1)] if axis==0 else [(x0-1,at),(x1+1,at)])
            length=line.intersection(cell).length
            through=sum(line.intersection(walls.geometries[k]).length for k in walls.query(line,predicate="intersects"))
            score=3*through-.12*length+6*abs(2*left-len(homes))/len(homes)
            if best is None or (score,at)<best[:2]: best=score,at,axis,middles<at
    if best is None: # One above the other: leave them the plot together.
        yield from plots(ground,[[h for home in homes for h in home]])
        return
    _,at,axis,side=best
    big=1e4
    for low in (True,False):
        half=box(*((-big,-big,at,big) if low else (at,-big,big,big)) if axis==0 else ((-big,-big,big,at) if low else (-big,at,big,big)))
        yield from plots(back(cell.intersection(half)),[h for h,s in zip(homes,side) if bool(s)==low])


def yards(frame,kept,roads,water,houses,tree,doors,flat):
    blocks=list(polygons(frame.buffer(250,join_style="mitre").difference(roads).difference(water)))
    index=sh.STRtree(blocks)
    owners={}
    for i,b in enumerate(houses):
        for j in index.query(b.representative_point(),predicate="within"):
            owners.setdefault(j,[]).append(i)
    for j,ids in owners.items():
        # Leave the two rows of paving and the kerb in AmberGround.Paving outside the yard.
        block=blocks[j].buffer(-1.4).simplify(.4)
        if block.is_empty: continue
        # A shed belongs to the house beside it.
        homes={i:[houses[i]] for i in ids if houses[i].area>=SHED}
        if not homes: homes={i:[houses[i]] for i in ids}
        large=sh.STRtree([houses[i] for i in homes])
        for i in ids:
            if i in homes: continue
            near=list(homes)[large.nearest(houses[i])]
            if houses[near].distance(houses[i])<6: homes[near].append(houses[i])
            else: homes[i]=[houses[i]]
        built=unary_union([houses[k] for k in tree.query(block)]).buffer(.05)
        along=unary_union([houses[k].buffer(1.5,join_style="mitre") for k in tree.query(block)])
        rim=block.boundary
        lots=[p for p,_ in plots(block,list(homes.values()))]
        runs={}
        # Neighbours share a wall, and it is one wall from corner to corner.
        edges=sh.line_merge(sh.unary_union([p.exterior for p in lots],grid_size=.01))
        for line in sh.get_parts(edges):
            for part in sh.get_parts(line.simplify(.05).difference(built).difference(kept).intersection(frame)):
                if part.geom_type!="LineString" or part.length<=1.2 or part.within(along): continue
                part=sh.remove_repeated_points(part,.05)
                path=flat(part.coords)
                vertices=tuple(zip(path[::2],path[1::2]))
                runs[min(vertices,vertices[::-1])]=(part,part.centroid.distance(rim)<.3)
        if not runs: continue
        runs,streetside=zip(*runs.values())
        lines=sh.STRtree(runs)
        gates={}
        for i in ids:
            # The gate faces the street reached from the front door.
            own=[k for k in lines.query(houses[i],predicate="dwithin",distance=14) if streetside[k] and runs[k].length>4.2 and k not in gates]
            if own: gates[min(own,key=lambda k:runs[k].distance(doors[i])+runs[k].distance(houses[i]))]=i
        near=sh.STRtree([houses[i] for i in ids])
        for k,line in enumerate(runs):
            path=flat(line.coords)
            i=gates.get(k)
            owner=i if i is not None else ids[near.nearest(line.centroid)]
            gate=-1
            if i is not None:
                # Even at a corner both gate posts belong on this run.
                length=LineString(list(zip(path[::2],path[1::2]))).length
                if length>=4.2:
                    gate=max(2.1,min(math.floor((length-2.1)*100)/100,round(line.project(doors[i]),2)))
            yield dict(path=path,gate=gate,house=owner)


def fronts(survey):
    # The middle of every front door, and the way out of it.
    doors=[]
    for b in survey["houses"]:
        ring=np.reshape(b["ring"],(-1,2))
        a,z=ring[b["door"]],ring[(b["door"]+1)%len(ring)]
        doors.append(((a+z)/2,np.array((z[1]-a[1],a[0]-z[0]))/math.dist(a,z)))
    return doors


def ways_out(doors,inside,shut,built):
    found=[]
    for door,out in doors:
        x,z=door+out*1.2
        path=way_out(int(x),int(z),inside,shut,built)
        if path is not None: found.append(LineString(path) if len(path)>1 else Point(path[0]))
    return found


def open_pockets(survey):
    # Whoever lives behind a wall has a way out. Ground that houses and walls close off gets a gate towards the street, or
    # towards ground that already has one. The clearances are those of Routes.Wall, the opening that of YardSurvey.
    WALL,WAY,LEG=.82,1.55,3.8
    frame=0,0,survey["width"],survey["height"]
    # The game fits rooms into every outline, so its houses close slightly other ground than the outline does. This picture
    # holds what they and the river close to a man on foot, a pixel a metre, as the route grid has it without any yard wall or prop.
    # Make it again when the houses change. The Fallujah field check fails when a front door has no way out.
    built=np.asarray(Image.open(CLOSED).convert("L"))>0
    if built.shape!=(frame[3],frame[2]): raise ValueError(f"{CLOSED.name} belongs to another frame")
    doors=fronts(survey)
    def places(y,close):
        # Where a gate can stand: both posts on one straight piece, and ground for a man on each side.
        path=np.reshape(y["path"],(-1,2))
        found=[]
        along=0
        for a,b in zip(path,path[1:]):
            length=math.dist(a,b)
            if length>=LEG:
                way=(b-a)/length
                side=np.array((-way[1],way[0]))
                for at in np.linspace(LEG/2,length-LEG/2,max(1,int(length-LEG)+1)):
                    p=a+way*at
                    sides=[]
                    for sign in (-1,1):
                        for off in (1.2,1.7,2.2):
                            x,z=p+side*(sign*off)
                            if not (0<=x<frame[2] and 0<=z<frame[3]) or built[int(z),int(x)]: break
                            if not close[int(z),int(x)]:
                                sides.append((int(z),int(x)))
                                break
                    if len(sides)==2: found.append((round(along+at,2),p,sides))
            along+=length
        return found
    def survey_places():
        close=built|raster(unary_union([l.buffer(WALL) for l in lines]),frame)
        return [places(y,close) for y in yards]
    opened=0
    yards=survey["yards"]
    lines=[LineString(np.reshape(y["path"],(-1,2))) for y in yards]
    spots=survey_places()
    for y,found in zip(yards,spots):
        if y["gate"]>=0: y["gate"]=min((at for at,_,_ in found),key=lambda at:abs(at-y["gate"]),default=-1)
    for _ in range(24):
        standing=[]
        for y,line in zip(yards,lines):
            if y["gate"]<0: standing.append(line)
            else:
                standing.append(substring(line,0,max(0,y["gate"]-WAY)))
                standing.append(substring(line,min(line.length,y["gate"]+WAY),line.length))
        shut=built|raster(unary_union([l.buffer(WALL) for l in standing if l.length>0]),frame)
        region,_=label(~shut)
        size=np.bincount(region.ravel())
        size[0]=0
        street=int(size.argmax())
        ways={}
        for i,(y,line) in enumerate(zip(yards,lines)):
            if y["gate"]>=0: continue
            for at,p,sides in spots[i]:
                u,v=(int(region[c]) for c in sides)
                if u and v and u!=v:
                    far=math.dist(p,doors[y["house"]][0])
                    ways.setdefault(u,[]).append((far,v,i,at))
                    ways.setdefault(v,[]).append((far,u,i,at))
        # Grow from the street, a pocket at a time, by the gate nearest to a front door.
        reached={street}
        cut=set()
        queue=[(far,v,i,at) for far,v,i,at in ways.get(street,())]
        heapq.heapify(queue)
        while queue:
            _,v,i,at=heapq.heappop(queue)
            if v in reached or i in cut or size[v]<6: continue
            reached.add(v)
            cut.add(i)
            yards[i]["gate"]=at
            for w in ways.get(v,()): heapq.heappush(queue,w)
        left=sum(1 for v,n in enumerate(size) if n>=6 and v not in reached)
        print(len(cut),"gates added,",left,"pockets still closed",flush=True)
        if cut: continue
        # Short bits of wall in an alley leave no room for a gate. The nearest way out of every front door stays open.
        inside=np.isin(region,[*reached])
        ways=ways_out(doors,inside,shut,built)
        if opened==3 or not ways: return shut
        opened+=1
        clear=unary_union([way.buffer(WAY) for way in ways])
        rest=[]
        for y,line in zip(yards,lines):
            parts=sh.get_parts(line.difference(clear)) if line.intersects(clear) else [line]
            gate=line.interpolate(y["gate"]) if y["gate"]>=0 else None
            for part in parts:
                if part.length<=1.2: continue
                kept=gate is not None and part.distance(gate)<.01 and part.length>=LEG
                rest.append(dict(path=[round(c,2) for q in part.coords for c in q],
                                 gate=round(part.project(gate),2) if kept else -1,house=y["house"]))
        print(len(ways),"doors freed,",len(yards),"walls to",len(rest),flush=True)
        yards[:]=rest
        lines=[LineString(np.reshape(y["path"],(-1,2))) for y in yards]
        spots=survey_places()


def clear_ways(survey,props,shut):
    # A tree, a pole or a stall never stands in the only way out of a front door. Reach as in Battlefield.MarkGrowth and SiteRoutes.
    def reach(p): return 1.1 if p["radius"]==0 else p["radius"]+.55 if p["radius"]>0 else 0
    frame=0,0,survey["width"],survey["height"]
    while True:
        closed=shut|raster(unary_union([Point(p["x"],p["z"]).buffer(reach(p)) for p in props if reach(p)]),frame)
        region,_=label(~closed)
        size=np.bincount(region.ravel())
        size[0]=0
        ways=ways_out(fronts(survey),region==size.argmax(),closed,shut)
        if not ways: return props
        lines=sh.STRtree(ways)
        kept=[p for p in props if not reach(p) or not lines.query(Point(p["x"],p["z"]),predicate="dwithin",distance=reach(p)).size]
        print(len(ways),"doors behind props,",len(props)-len(kept),"props taken away",flush=True)
        if len(kept)==len(props): return props
        props=kept


def way_out(x,z,inside,shut,built,reach=48):
    # The way from a door that crosses the fewest walls, None where it is open already or houses close it off.
    h,w=built.shape
    near=slice(max(0,z-1),z+2),slice(max(0,x-1),x+2)
    if inside[near].any(): return None
    queue,came,done=[],{},set()
    for j in range(max(0,z-1),min(h,z+2)):
        for i in range(max(0,x-1),min(w,x+2)):
            if not built[j,i]: heapq.heappush(queue,(abs(i-x)+abs(j-z),i,j,()))
    while queue:
        cost,i,j,back=heapq.heappop(queue)
        if (i,j) in done: continue
        done.add((i,j))
        came[i,j]=back
        if inside[j,i]:
            path=[]
            at=i,j
            while at:
                path.append((at[0]+.5,at[1]+.5))
                at=came[at]
            return path
        for u,v in ((i+1,j),(i-1,j),(i,j+1),(i,j-1)):
            if not (0<=u<w and 0<=v<h) or (u,v) in done or built[v,u] or max(abs(u-x),abs(v-z))>reach: continue
            heapq.heappush(queue,(cost+(8 if shut[v,u] else 1),u,v,(i,j)))
    return None


def relief(data,country,channel):
    # GLO-30 posts are points, one arcsecond apart, north first. Keep a halo
    # for the opening (two posts) and Gaussian (four) beyond the far scenery.
    with Image.open(data/DEM) as tile:
        dx,dy,_=tile.tag_v2[33550]
        _,_,_,lon,lat,_=tile.tag_v2[33922]
        x,y=metres(lon,lat)
        east=x+np.arange(tile.width)*dx*EAST
        north=y-np.arange(tile.height)*dy*110900
        w,s,e,n=country
        i,j=np.searchsorted(east,[w,e])+[-6,7]
        k,l=np.searchsorted(-north,[-n,-s])+[-6,7]
        z=np.asarray(tile.crop((i,k,j,l)))
    wet=sh.intersects_xy(channel,east[None,i:j],north[k:l,None])
    datum=np.median(z[wet])
    print("GLO-30 river",datum,"m",flush=True)
    # This is a surface model. Remove isolated roof/tree peaks, and keep
    # water out of the land estimate. RiverCrossings cuts the bed itself.
    missing=wet|(z<=datum)
    nearest=distance_transform_edt(missing,return_distances=False,return_indices=True)
    land=gaussian_filter(grey_opening(z[tuple(nearest)],size=3),1)+WATER-datum

    def sample(bounds,step):
        w,s,e,n=bounds
        rows=(north[k]-np.arange(s,n+1,step))/(dy*110900)
        cols=(np.arange(w,e+1,step)-east[i])/(dx*EAST)
        return map_coordinates(land,np.broadcast_arrays(rows[:,None],cols),order=1)
    return sample


def grade(z,pads,props,sites,bank):
    # Give each connected foundation one elevation. Pads touching a
    # deck or bank share its datum.
    pads|=bank
    for patch,_ in ground.parking(pads,props): patch[:]=True
    for x,y in sites: ground.inset(pads,round(x),round(y),8)[0][:]=True
    groups,n=label(pads)
    ids=groups[pads]
    count=np.maximum(1,np.bincount(ids))
    anchored=np.unique(groups[bank])
    # Blend the shoulders, then cut and fill the remaining steps. Across
    # each metre the street grade applies, across a foundation the rise is zero.
    for sigma in (8,4,2,1,0):
        levels=np.bincount(ids,z[pads])/count
        levels[anchored]=0
        z[pads]=levels[ids]
        if sigma: z=gaussian_filter(z,sigma)
    cm=np.rint(z*100).astype(np.int32)
    rise=round(ground.STREET_GRADE*100)
    fixed=np.isin(groups,anchored)

    def cut(surface):
        surface=surface.copy()
        surface[fixed]=0
        while True:
            limit=minimum_filter(surface,3)+rise
            if (surface<=limit).all(): return surface
            np.minimum(surface,limit,out=surface)
            floor=np.full(n+1,surface.max(),surface.dtype)
            np.minimum.at(floor,ids,surface[pads])
            surface[pads]=floor[ids]

    # Apply both orders of cut and fill to keep the bank fixed without
    # systematically lowering every street to its lowest neighbour.
    def fill(surface): return -cut(-surface)
    low=fill(cut(cm))
    high=cut(fill(cm))
    heights=np.rint((low+high)/2)/100
    if heights[bank].any() or heights.min()<=WATER: raise ValueError("Broken river datum")
    return heights


def beyond_heights(sample,country,channel,step):
    west,south,east,north=country
    x,y=np.arange(west,east+1,step),np.arange(south,north+1,step)
    wet=sh.intersects_xy(channel,x[None,:],y[:,None])
    far=WATER+(sample(country,step)-WATER)*ground.ease(distance_transform_edt(~wet)*step/30)
    # Continue River.Slope from the actual banks and islands, not the clipped map edge.
    rows,cols=np.nonzero(wet)
    distance=sh.distance(sh.points(x[cols],y[rows]),channel.boundary)
    far[wet]=WATER-np.minimum(DEPTH,distance/3)
    return far


def bake(data,frame,out):
    left,bottom,right,top=frame
    w,h=right-left,top-bottom
    area=box(*frame)
    size=w+2*ground.reach(h)
    x=(left+right-size)//2
    y=(bottom+top-size)//2
    country=(x,y,x+size,y+size)
    vista=box(*country)
    def xy(p): return round(p[0]-left,2),round(p[1]-bottom,2)
    def flat(path): return [v for p in path for v in xy(p)]
    def points(path): return [dict(zip(("x","y"),xy(p))) for p in path]
    def read(name): return json.loads((data/name).read_text())
    channel=banks(read("water.json")["elements"])
    water=channel.intersection(area)
    river=dict(water=[dict(bank=points(p.exterior.coords[:-1]),level=WATER,depth=DEPTH,
                            islands=[dict(bank=points(r.coords[:-1])) for r in p.interiors])
                      for p in polygons(water)],decks=[])
    ways=[]
    drives=[]
    frontage_roads=[]
    crossings=[]
    worship=[]
    for e in read("osm.json")["elements"]:
        tags=e.get("tags",{})
        if tags.get("amenity")=="place_of_worship":
            worship.append(point(e if "lat" in e else e["geometry"][0]))
        if e["type"]!="way" or "highway" not in tags or not e.get("geometry"): continue
        line=LineString([point(p) for p in e["geometry"]])
        if line.distance(area)>ground.reach(h)+(w-h)//2: continue
        kind=tags["highway"].removesuffix("_link")
        width=WIDTH.get(kind,2.2)
        # A shop on a major street stays a shop where its carriageways split.
        if width>=4: frontage_roads.append((line,width))
        # The widths cover both directions. A divided street has a way for each carriageway.
        if tags.get("oneway")=="yes": width/=2
        if tags.get("bridge")=="yes" and line.intersects(water):
            crossings.append(line.buffer(width/2))
            n=math.ceil(line.length/18)
            river["decks"].append(dict(course=points(line.coords),width=width,height=0,
                truss=tags.get("name:en")=="Old Fallujah Bridge",spans=[round(line.length*j/n,2) for j in range(1,n)]))
        hard=tags.get("surface") not in ("dirt","unpaved","earth","sand","gravel") and kind in WIDTH
        ways.append((line,width,hard))
        if hard: drives.append((line,width,CARS[kind],tags.get("oneway")=="yes"))
    roads=unary_union([l.buffer(width/2) for l,width,_ in ways])
    main=unary_union([l.buffer(width/2) for l,width in frontage_roads if width>=10])
    streets=sh.STRtree([l for l,_ in frontage_roads])
    houses=[]
    beyond=[]
    for coords,_ in read("fal.json"):
        for p in polygons(sh.make_valid(Polygon([metres(*v) for v in coords]))):
            if p.area>6:
                b=sh.orient_polygons(p.simplify(.25))
                if area.contains(b.centroid): houses.append(b)
                elif vista.intersects(b): beyond.append(b)
    # Expanding the rectangle about the same centre appends new addresses.
    cx,cy=area.centroid.coords[0]
    houses.sort(key=lambda p:max(abs(p.centroid.x-cx)/w,abs(p.centroid.y-cy)/h))
    tree=sh.STRtree(houses)
    mosques={i for q in map(Point,worship) if houses[i:=tree.nearest(q)].distance(q)<25}
    rng=Random(5)
    buildings=[]
    doors=[]
    forecourts=[]
    for i,b in enumerate(houses):
        door,edge=frontage(b,streets,tree)
        street=streets.geometries[streets.nearest(edge.centroid)]
        doors.append(street.interpolate(street.project(edge.centroid)))
        kind,floors=storeys(rng,b,edge,main,i in mosques)
        buildings.append(dict(ring=flat(b.exterior.coords[:-1]),floors=floors,door=door,kind=kind))
        # A shop opens onto its street: no yard wall between the front and the kerb.
        if kind=="shop":
            mid=edge.centroid
            forecourts.append(sh.union(edge,sh.affinity.translate(edge,doors[-1].x-mid.x,doors[-1].y-mid.y)).convex_hull)
    # Two assembly areas behind each crossing, west then east. Keep the same ground as the frame grows.
    homes=[xy(p) for p in [(-954,-697),(-32,-517),(-954,-1193),(-258,-1273)]]
    towns=[xy(p) for p in [(-806,-453),(-542,-415),(-108,-369),(-728,-1088),(-303,-983)]]
    sites=[xy(p) for p in [(-914,-785),(-414,-612),(-284,-826)]]
    # A yard wall leaves the ground of a base, a town and a relay open.
    clear=[(towns,22),(sites,9),(homes,28)]
    kept=unary_union([Point(x+left,y+bottom).buffer(radius+1) for group,radius in clear for x,y in group]+forecourts)
    walls=list(yards(area,kept,roads,water,houses,tree,doors,flat))
    city_around.write(out,frame,beyond,houses,doors,streets,main,roads,water,worship)
    # Use the same centimetre corners as the game where a facade meets the kerb.
    roofs=unary_union([Polygon(np.reshape(b["ring"],(-1,2))+(left,bottom)) for b in buildings])
    built=raster(roofs,frame)
    street=raster(roads,frame)&~built
    paved=street&raster(unary_union([l.buffer(width/2) for l,width,hard in ways if hard]),frame)
    soft=street&~paved
    # A clearing on an island cannot supply an army.
    dry=~raster(water.difference(unary_union(crossings)),frame)
    region,_=label(dry&~built)
    main=region==np.bincount(region.ravel())[1:].argmax()+1
    fences=[]
    boundaries=set()
    for wall in walls:
        path=wall["path"]
        line=LineString([(x+left,y+bottom) for x,y in zip(path[::2],path[1::2])])
        for a,b in zip(line.coords,line.coords[1:]):
            edge=min(a,b),max(a,b)
            if a==b or edge in boundaries: raise ValueError(f"Duplicate yard edge {edge}")
            boundaries.add(edge)
        fences.append(line)
    obstacles=sh.STRtree(houses+list(polygons(water))+fences)
    for group,radius in clear:
        for x,y in group:
            p=Point(x+left,y+bottom)
            if not area.contains(p) or not main[int(y),int(x)] or obstacles.query(p,predicate="dwithin",distance=radius).size:
                raise ValueError(f"Obstructed or isolated site at {p}")
    if any(street[int(y),int(x)] for x,y in homes):
        raise ValueError("Assembly area on a street")
    print(w,h,"homes",homes,"towns",towns,"relays",sites,flush=True)
    print(len(buildings),"houses",len(walls),"walls",len(mosques),"mosques",len(river["decks"]),"decks",flush=True)
    survey=dict(width=w,height=h,houses=buildings,yards=walls,river=river)
    shut=open_pockets(survey)
    roads=[(width,[xy(p) for p in line.coords],hard) for line,width,hard in ways if line.intersects(area)]
    props=city_streets.props({**survey,**ground.locations(homes,towns,sites,[])},roads)
    props=clear_ways(survey,props,shut)
    sample=relief(data,country,channel)
    # River.Slope cuts a 1:3 bank from street level, including on islands.
    apron=channel.buffer(-3*WATER).union(unary_union(crossings))
    sh.prepare(apron)
    u,v=np.arange(left,right+1)[None,:],np.arange(bottom,top+1)[:,None]
    bank=sh.intersects_xy(apron,u,v)
    # The furthest bilinear support of a wall is a cell diagonal away.
    # Bed clamps outlying corners of a house on the map edge to the rim.
    rim=[LineString(np.clip(b.exterior.coords,frame[:2],frame[2:])) for b in houses if not area.covers(b)]
    foundations=sh.GeometryCollection([roofs,*rim]).buffer(math.sqrt(2))
    sh.prepare(foundations)
    pads=sh.intersects_xy(foundations,u,v)
    heights=sample(frame,1)
    heights*=ground.ease(distance_transform_edt(~bank)/30)
    heights=grade(heights,pads,props,sites,bank)
    corners=np.concatenate([np.reshape(b["ring"],(-1,2)) for b in buildings])
    levels=map_coordinates(heights,corners.T[::-1],order=1,mode="nearest")
    starts=np.cumsum([0]+[len(b["ring"])//2 for b in buildings[:-1]])
    if (np.maximum.reduceat(levels,starts)-np.minimum.reduceat(levels,starts)>.001).any():
        raise ValueError("Uneven house foundation")
    ground.export("Fallujah",homes,towns,props,sites,heights,out,
                  survey=survey,roads=street,soft=soft,paved=paved)
    far=beyond_heights(sample,country,channel,ground.step(h))
    with output(out/"FallujahBeyondHeights.bytes") as samples:
        samples.write_bytes(np.rint(far*100).astype("<i2").tobytes())

    ground.wear(out)
    surfaces(frame,out,ways,drives,channel,roofs,homes,props,country)


def surfaces(frame,out,ways,drives,banks,roofs,homes,props,country):
    """One metre per texel, north up. The surface shader supplies the close scans."""
    west,south,east,north=frame
    w,h=east-west,north-south
    span=w+64
    margin=(span-h)//2
    bounds=(west-32,south-margin,east+32,north+margin)
    def mask(g): return raster(g,bounds)[::-1]
    def street(line):
        # Use the survey vertices including corners, then subdivide in straight lines.
        return np.asarray(line.segmentize(.2).coords)-(west,south)
    lanes=ground.street_map(((breadth,street(line)) for line,breadth,hard in ways if hard and
                             line.length>0 and line.intersects(box(*bounds))),survey=(w,h))
    built=mask(roofs)
    lanes[:,:,0][built]=0
    save(image(lanes*255+.5),out/"FallujahStreets.png")
    near=box(*frame).buffer(30)
    swept=ground.traffic([([(x-west,y-south) for x,y in line.coords],*rest) for line,*rest in drives if line.intersects(near)],(w,h))
    save(image(swept*255+.5),out/"FallujahTraffic.png")
    water=mask(banks)
    roads=sh.union_all([line.buffer(breadth/2) for line,breadth,_ in ways])
    road=mask(roads)&~built
    tar=road&(lanes[:,:,0]>=3/8)
    rng=np.random.default_rng(433535)
    def grain(m): return noise(rng,span,span,round(span/m))
    # Warm alluvium, darker along the banks. Near the houses it is trampled hard, over concrete that keeps its dust.
    bank=np.exp(-distance_transform_edt(~water).astype("f")/18)
    yard=np.maximum(0,1-distance_transform_edt(~built).astype("f")/7)
    wash=grain(65)+.58*grain(19)+.29*grain(6)+.17*grain(1)
    colour=np.broadcast_to(rgb("d4bd97"),(span,span,3)).copy()
    def lay(tone,weight): colour[:]+=(rgb(tone)-colour)*weight[...,None]
    lay("928d68",bank)
    lay("c3ad8a",yard)
    lay("dbc69e",road)
    wide=sh.union_all([line.buffer(width/2) for line,width,hard in ways if hard and width>=8])
    lay("ab9c85",tar)
    lay("8a8175",tar&mask(wide))
    colour*=1+(.087*wash+.035*grain(2))[...,None]
    ground_map=image(np.dstack((colour,255*np.maximum(yard,tar))))
    ground.camp_wear(ground_map,homes,False,(w,h))
    save(ground_map,out/"FallujahGround.png")
    save(image(255*(.26+.17*wash+.18*bank)*(1-yard)),out/"FallujahCover.png")
    ground.far_cover(props,"FallujahCanopy.png",folder=out,size=(w,h))
    light=linear(np.asarray(ground_map,dtype="f")[:,:,:3]/255)
    print("median ground reflectance",np.median(light@np.array([.2126,.7152,.0722],"f")),flush=True)

    # A square beyond the playable edges. Preserve the river and the roads going out of town.
    size=country[2]-country[0]
    wet=raster(banks,country)[::-1]
    run=raster(sh.union_all([line.buffer(width/2) for line,width,hard in ways if hard]),country)[::-1]
    distance=distance_transform_edt(run)-distance_transform_edt(~run)
    far=np.broadcast_to(rgb("d4bd97"),(size,size,3)).copy()
    far[raster(roads,country)[::-1]]=rgb("dbc69e")
    far[wet]=rgb("597e76")
    far[run]=rgb("ab9c85")
    far[raster(wide,country)[::-1]]=rgb("8a8175")
    far*=1+.085*noise(rng,size,size,size//30)[...,None]
    # Road distance is data. An RGBA resize would premultiply the ground by it.
    atlas=image(far).resize((3072,3072),Image.Resampling.LANCZOS)
    atlas.putalpha(image((distance+8)*255/16).resize(atlas.size,Image.Resampling.LANCZOS))
    save(atlas,out/"FallujahBeyond.png")

    # The overview keeps the blue channel visible between both decks. Its mask distinguishes
    # roofs and streets for the shader that paints territory over the map.
    lay("47746e",water)
    lay("6d9082",bank*water)
    lay("645344",np.clip(gaussian_filter(road.astype("f"),1.2)*2,0,1))
    lay("eddbb9",road)
    shadow=gaussian_filter(np.roll(built,(2,2),axis=(0,1)).astype("f"),.8)
    colour*=1-.36*shadow[...,None]
    lay("f0e2c7",built)
    colour*=1+.037*wash[...,None]
    face=image(colour[margin:margin+h,32:32+w])
    streets=image(255*road[margin:margin+h,32:32+w])
    blocks=image(255*built[margin:margin+h,32:32+w])
    def level(i):
        shape=tuple(d>>i for d in land.SHEET)
        def scale(layer): return np.asarray(layer.resize(shape,Image.Resampling.LANCZOS),dtype="f")
        lanes=scale(streets)*land.SIZES[i][1]
        return np.uint8(np.dstack((scale(face),128+.5*(scale(blocks)-lanes))).clip(0,255))
    land.pack("Fallujah",level,out)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("data",type=Path)
    parser.add_argument("--frame",type=int,nargs=4,default=FRAME)
    parser.add_argument("--out",type=Path,default=FIELD)
    args=parser.parse_args()
    args.out.mkdir(parents=True,exist_ok=True)
    bake(args.data,args.frame,args.out)
