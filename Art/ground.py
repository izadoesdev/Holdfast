"""Red Salt terrain, survey export and shared field textures."""
import base64
import json
import sys
from math import cos, sin, hypot, radians
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import CubicSpline
from scipy.ndimage import gaussian_filter

if sys.flags.isolated:
    sys.path.append(str(Path(__file__).resolve().parent))

import hud
from paint import image, noise

W, H = 1280, 1024
SPAN = W+64
NORTH = (SPAN+H)//2


def path(nodes):
    a = np.asarray(nodes)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(a,axis=0),axis=1))]
    return CubicSpline(t,a,axis=0,bc_type="natural")(np.arange(0,t[-1],.2))


def roadmask(n, roads, verge=False):
    unit=n/SPAN
    road=Image.new("L",(n,n))
    lanes=ImageDraw.Draw(road)
    # Only the painted atlas needs tyre tracks. Height grading and the survey use solid roads.
    rut=Image.new("L",(n,n)) if verge else None
    if verge:
        tracks=ImageDraw.Draw(rut)
    def xy(v):
        points=(v*(1,-1)+(32,NORTH))*unit
        return list(zip(*points.T.tolist()))
    for width,route in roads:
        p=path(route)
        line=xy(p)
        lanes.line(line,255,max(1,round(unit*width)),"curve")
        if not verge:
            continue
        lanes.line(line,61 if width<=3.3 else 202,
                   max(1,round(unit*width*(.34 if width<=3.3 else .21))),"curve")
        tangent=np.gradient(p,axis=0)
        tangent/=np.maximum(np.linalg.norm(tangent,axis=1)[:,None],.0001)
        right=tangent[:,::-1]*(1,-1)
        drift=.09*np.sin(np.arange(len(p))*.083)
        for s in (-1,1):
            distance=min(width*.23,1.06)*s+drift
            tracks.line(xy(p+right*distance[:,None]),190,max(1,round(unit*.287)),"curve")
    return road,rut


def frontages(roads,sites,bases,towns,props,keep_clear):
    """Walk both sides of the street, setting doors square to the kerb.
    Leave breaks at side roads, protected courts and the ends of each row."""
    from scipy.spatial import cKDTree
    lanes=[(w/2,path(nodes)) for w,nodes in roads]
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
                    if any(tree.query((x,z))[0]<r+half+.6 for half,tree in streets): continue
                    occupied.append((x,z,r))
                    count-=1
                    yield name,x,z,round(np.degrees(np.arctan2(*normal))),r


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


def farmyards(props,n,home,routes):
    """Paint in building space, with swept approaches to nearby roads."""
    yards=Image.new("L",(n,n))
    tracks=Image.new("L",(n,n))
    pad,ruts=ImageDraw.Draw(yards),ImageDraw.Draw(tracks)
    roads=np.concatenate([path(route) for _,route in routes])
    unit=n/SPAN
    def pixels(points):
        return list(map(tuple,((np.asarray(points)*(1,-1)+(32,NORTH))*unit).round().astype(int)))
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
            drive(path([local(*p) for p in nodes]),wear)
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
        drive(route,172)
    return yards,tracks


def project(data,n):
    """Sample the metre grid at atlas texel centres, including the mist border."""
    padded=np.pad(data[::-1],((NORTH-H,NORTH-H),(32,32)),mode="edge")
    return np.asarray(Image.fromarray(padded.astype("f")).resize(
        (n,n),Image.Resampling.BILINEAR,box=(.5,.5,SPAN+.5,SPAN+.5)))


def landform(heights,n):
    basin=gaussian_filter(heights,10,mode="nearest")-heights
    return project(heights,n),project(np.hypot(*np.gradient(heights)),n),project(np.tanh(basin*1.85),n)


def far_cover(props,filename,folder):
    # Real trees remain visible at full zoom. Only the local sky occlusion
    # remains under the crown, within the area erased when a tree falls.
    n=2048
    unit=n/SPAN
    shade=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(shade)
    for prop in props:
        name=prop["model"]
        if not name.startswith("Aspen"): continue
        x,y=unit*(prop["x"]+32),unit*(NORTH-prop["z"])
        radius=2.26 if prop.get("variety")=="Copper" else 2.04
        r=unit*prop["size"]*radius
        stamp.ellipse((x-r,y-r,x+r,y+r),235)
    shade.filter(ImageFilter.GaussianBlur(.52*unit)).save(folder/filename)


def export(name,home,props,sites,roads,heights,folder):
    levels=np.rint(heights*100)
    if levels.shape!=(H+1,W+1) or not ((levels>=-32768)&(levels<=32767)).all():
        raise ValueError(f"{name} needs a {W+1} by {H+1} grid of signed 16-bit centimetres")
    # One bit per metre cell, south row first. Sample the same splines and
    # widths as the painted surface, before adding gravel or grassy verges.
    lanes,_=roadmask(2*SPAN,roads)
    road=np.asarray(lanes)[2*(NORTH-H):2*NORTH,64:64+2*W][::-1]
    cells=road.reshape(H,2,W,2).sum(axis=(1,3),dtype=np.uint16)>=4*128
    layout={"home":dict(x=home[0],y=home[1]),"props":props,"relays":[dict(x=x,y=z) for x,z in sites],
            "roads":base64.b64encode(np.packbits(cells,bitorder="little")).decode("ascii"),
            "bridges":[],"middle":[],"halfWidth":[]}
    # Finish both staged files before replacing either half of the survey.
    with hud.output(folder/(name+".json")) as survey, hud.output(folder/(name+"Heights.bytes")) as samples:
        survey.write_text(json.dumps(layout,separators=(",",":")),encoding="utf8")
        samples.write_bytes(levels.astype("<i2").tobytes())
    print(name,len(props),"objects,",levels.size,"height samples")


def bake():
    # Preserve the Grit and Vapour noise stream after removing the old terrain pass.
    rng=np.random.default_rng(2757)
    rng.bit_generator.advance(sum(n*n for n in (9,25,658,358,139,12,36,88,264,1670)))
    if len(sys.argv)>1:
        materials(Path(sys.argv[1]))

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
