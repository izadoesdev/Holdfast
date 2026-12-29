"""The real houses around the battlefield, for the picture alone. Nothing in the rules reads them.
They follow the same survey as those inside (fallujah.py). Near the frame each has its door, its street and its yard walls;
farther off its outline and its storeys are all that can be seen."""
import struct
from random import Random

import shapely as sh
from shapely.geometry import Point

import fallujah
from hud import output

NEAR=300 # metres past the frame in which a house is planned from the inside, as those on the battlefield are
KINDS=("home","shop","hall","mosque")


def line(path):
    # The first corner in centimetres, then from each corner to the next.
    cm=[(round(x*100),round(y*100)) for x,y in path]
    if len(cm)>255: raise ValueError("Too many corners in one line")
    steps=[v for a,b in zip(cm,cm[1:]) for v in (b[0]-a[0],b[1]-a[1])]
    return struct.pack(f"<Bii{len(steps)}h",len(cm),*cm[0],*steps)


def write(out,frame,beyond,houses,doors,streets,main,roads,water,worship):
    left,bottom=frame[:2]
    area=sh.box(*frame)
    def flat(path): return [v for x,y in path for v in (round(x-left,2),round(y-bottom,2))]
    def pairs(path): return list(zip(path[::2],path[1::2]))
    tree=sh.STRtree(beyond)
    holy={beyond[i] for q in map(Point,worship) if beyond[i:=tree.nearest(q)].distance(q)<25}
    # A mosque is planned in full however far it stands: its dome and minaret show above everything else.
    detailed=lambda b: area.distance(b)<NEAR or b in holy
    beyond=sorted(beyond,key=lambda b: (not detailed(b),area.distance(b)))
    near=sum(map(detailed,beyond))
    tree=sh.STRtree(beyond)
    mosques={i for i,b in enumerate(beyond) if b in holy}
    rng=Random(7)
    entries=[]
    rows=[]
    for i,b in enumerate(beyond):
        door,edge=fallujah.frontage(b,streets,tree)
        street=streets.geometries[streets.nearest(edge.centroid)]
        entries.append(street.interpolate(street.project(edge.centroid)))
        kind,floors=fallujah.storeys(rng,b,edge,main,i in mosques)
        rows.append(struct.pack("<BB",floors|KINDS.index(kind)<<4,door)+line(pairs(flat(b.exterior.coords[:-1]))))
    # The plots along the frame are shared out among the houses on both sides of it.
    all_=beyond[:near]+list(houses)
    ring=area.buffer(NEAR,join_style="mitre").difference(area)
    fences=[]
    for wall in fallujah.yards(ring,sh.Polygon(),roads,water,all_,sh.STRtree(all_),entries[:near]+list(doors),flat):
        path=pairs(wall["path"])
        # A wall of somebody inside belongs to whoever lives next to it out here.
        owner=wall["house"] if wall["house"]<near else int(tree.nearest(Point(path[0][0]+left,path[0][1]+bottom)))
        fences.append(struct.pack("<ii",round(wall["gate"]*100),min(owner,near-1))+line(path))
    with output(out/"FallujahAround.bytes") as file:
        file.write_bytes(struct.pack("<iii",len(rows),near,len(fences))+b"".join(rows+fences))
    print(len(rows),"houses around,",near,"of them near, with",len(fences),"walls",flush=True)
