"""Red Salt terrain, survey export and shared field textures."""
import base64
import json
import sys
from collections import Counter
from math import atan2, ceil, cos, degrees, hypot, pi, radians, sin, sqrt
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import CubicSpline
from scipy.ndimage import distance_transform_edt, gaussian_filter, gaussian_filter1d, map_coordinates
from scipy.signal import fftconvolve
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from scipy.spatial import cKDTree

if sys.flags.isolated:
    sys.path.append(str(Path(__file__).resolve().parent))

import hud
from paint import image, linear, noise
from plates import H, SHRUBS, SPAN, TREES, W

X,Z = np.arange(W+1,dtype="f")[None,:],np.arange(H+1,dtype="f")[:,None]
NORTH = (SPAN+H)//2
# The view alone draws the country this far past the border.
def reach(h): return 6*(h//4) # six rings of tiles, four tiles from south to north
def step(h): return h//256 # 64 samples per tile
REACH = reach(H)
VISTA = W+2*REACH
STREET_PROPS = dict(StreetLamp=.24,BusShelter=1.75,Saloon=1.98,PanelVan=2.14)


def path(nodes):
    a = np.asarray(nodes)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(a,axis=0),axis=1))]
    return CubicSpline(t,a,axis=0,bc_type="natural")(np.arange(0,t[-1],.2))


def camp_wear(atlas,homes,urban,size=(W,H)):
    """Only touch the small apron crops. Tyre pairs share a centreline, not a fixed compass direction."""
    w,h=size
    span=w+64
    unit=atlas.width/span
    r=round(40*unit)
    rng=np.random.default_rng(703)
    for x,z in homes:
        u,v=round((x+32)*unit),round(((span+h)/2-z)*unit)
        patch=np.array(atlas.crop((u-r,v-r,u+r,v+r)),dtype="f")
        sx,sz=1 if x<w/2 else -1,1 if z<h/2 else -1
        flank=sx!=sz
        row=7 if flank else 0
        walks,tyres=(Image.new("L",(8*r,8*r)) for _ in range(2))
        def trail(nodes,width,weight,wheels=False):
            p=path(nodes)
            tangent=np.gradient(p,axis=0)
            normal=tangent[:,::-1]*(1,-1)/np.maximum(np.linalg.norm(tangent,axis=1)[:,None],.001)
            pen=ImageDraw.Draw(tyres if wheels else walks)
            for offset in (-.97,.97) if wheels else (0,):
                line=(p+offset*normal)*(sx,-sz)*unit*4+4*r
                pen.line(list(map(tuple,line)),weight,round(width*unit*4),"curve")

        # Vehicles peel off the freight spur, swing round the post or turn out to the road.
        road=(-11,-8) if flank else (16,-15) if urban else (12,-4)
        for route in ([(-10,-13),(-10,-5),(-12,6),(-6,13),(row+4,16)],
                      [road,(5,-9),(15,-7),(23,-3),(29,-1)],
                      [road,(11,1),(9,10),(10,16),(row+6,21)],
                      [(-10,-13),(-5,-9),(8,-8),(16,-2),(13,7),(4,10),(-7,8)],
                      [(27,-3),(22,-2),(16,6),(5,13),(-4,16),(-9,10),(-10,1)]):
            trail(route,4,148)
            for width,weight,drift in ((.4,125,.75),(.48,237,.17)):
                trail(np.array(route)+rng.normal(0,drift,(len(route),2)),width,weight,True)
        # Foot traffic between the doors, the generator and the stores.
        trail([(row-4,22),(row+2,23),(row+8,22)],9,162)
        trail([(24,-4),(28,-4),(31,-4)],9,176)
        trail([(row-4,18),(row+3,17),(row+8,18)],1.8,240)
        trail([(2,-5),(-5,-5),(-7,6),(row-3,14),(row,20)],1.35,224)
        trail([(row+5,20),(5,14),(7,5),(5,-3),(2,-5)],1.5,230)
        trail([(1,-5),(8,-5),(18,-2),(27,-2)],1.55,214)

        def wear(mask,blur):
            return np.asarray(mask.filter(ImageFilter.GaussianBlur(blur*unit*4)).reduce(4),dtype="f")/255
        grit=rng.standard_normal(patch.shape[:2]).astype("f")
        churn=gaussian_filter(grit,2)*.77+gaussian_filter(grit,8)*2.1+grit*.06
        j,i=np.mgrid[-r:r,-r:r]/unit
        # One apron runs right out to the road, with narrower necks to the two work areas.
        east,north=sx*i,-sz*j
        edge=np.minimum(np.hypot((east-6)/23,(north-5)/21),
                        np.hypot((east-17)/16,(north+3)/7))
        steps=wear(walks,.28)
        rut=wear(tyres,.06)*saturate(.91+.16*grit+churn*.3)
        # Keep the slab, turf and crust masks intact. Compacted sand is pale and flat.
        colour=patch[:,:,:3]
        if urban:
            soil=1-patch[:,:,3]/255
            colour+=((123,102,78)-colour)*(soil*(.58*wear(walks,.46)+.22*steps))[:,:,None]
            colour*=(1-.13*rut*soil)[:,:,None]
        else:
            press=np.maximum(ease((1-edge+churn*.28)*7),wear(walks,1.1))
            colour+=((222,204,175)-colour)*(.73*press+.17*steps)[:,:,None]
            colour*=(1+.055*churn*press-.17*rut)[:,:,None]
            oil=((9.9,-4.78),(3.75,18.67),(2.5,-6.8)) if flank else ((12,6.8),(-9.4,-5.3),(-4.75,18.67),(2.5,6.8))
            for a,b in oil:
                spot=np.hypot((east-a)/.79,(north-b)/.52)
                colour*=(1-.61*ease((1-spot+.23*grit)*5))[:,:,None]
        atlas.paste(image(patch),(u-r,v-r))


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


def street_map(roads, crossings=(), *, survey=None):
    """Local metres at each texel, so a lane stripe is independent of the map resolution."""
    # One sample per metre. The signed coordinates interpolate through bends.
    span,north=SPAN,NORTH
    if survey:
        w,h=survey
        span,north=w+64,(w+64+h)//2
    marked=bool(crossings or survey)
    field=np.zeros((span,span,4),dtype="f")
    edge=field[:,:,0]
    edge.fill(-3)
    runner_up=edge.copy()
    parting=np.zeros_like(edge)
    owner=np.full(edge.shape,-1)
    laid=[]
    # How wide the streets are that meet at each crossing, and which way each leaves it.
    arms={}
    for width,nodes in roads if len(crossings) else ():
        p=nodes if survey else path(nodes)
        ds=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]
        for centre in crossings:
            gap=np.linalg.norm(p-centre,axis=1)
            k=gap.argmin()
            for step in np.searchsorted(ds,(ds[k]-12,ds[k]+12)):
                if gap[k]<=2 and 0<step<len(p): arms.setdefault(tuple(centre),[]).append((width,(p[step]-p[k])/np.linalg.norm(p[step]-p[k])))
    for width,nodes in roads:
        # Surveyed roads are already sampled along the original polyline.
        p=nodes if survey else path(nodes)
        ds=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]
        tangent=np.gradient(p,axis=0)
        tangent/=np.maximum(np.linalg.norm(tangent,axis=1)[:,None],1e-9)
        # Keep the search local even with thousands of separate street segments.
        pixels=p*(1,-1)+(32,north)
        pad=ceil(width/2)+6
        lo=np.maximum(np.floor(pixels.min(0)).astype(int)-pad,0)
        hi=np.minimum(np.ceil(pixels.max(0)).astype(int)+pad,span)
        if (lo>=hi).any(): continue
        strip=Image.new("L",tuple(hi-lo))
        ImageDraw.Draw(strip).line(list(map(tuple,pixels-lo)),1,ceil(width)+10,"curve")
        y,x=np.nonzero(strip)
        x+=lo[0]
        y+=lo[1]
        points=np.c_[x-31.5,north-y-.5]
        curve=cKDTree(p)
        dist,j=curve.query(points)
        inside=width*.5-dist
        # Where two roads run together there is one street between the outer kerbs, with the
        # lanes of the first. The paint fades as they part.
        shared=np.zeros(len(points),dtype=bool)
        for first in np.unique(owner[y,x]):
            if first<0: continue
            other,heading=laid[first]
            gap,k=other.query(p)
            dx,dz=(p-other.data[k]).T
            offset=(dz*heading[k,0]-dx*heading[k,1])[j]
            beside=(gap<3)&(abs((tangent*heading[k]).sum(axis=1))>.98)
            beside=beside[j]&(owner[y,x]==first)&(edge[y,x]>-2.9)
            shared|=beside
            at,offset=(y[beside],x[beside]),offset[beside]
            half=edge[at]+abs(field[(*at,1)])
            shift=np.maximum(abs(offset)+width*.5-half,0)*.5
            field[(*at,1)]-=np.sign(offset)*shift
            edge[at]=np.maximum(half+shift-abs(field[(*at,1)]),-3)
            parting[at]=np.maximum(parting[at],saturate((abs(offset)-.6)/.7))
        laid.append((curve,tangent))
        x,y,j,inside,points=(v[~shared] for v in (x,y,j,inside,points))
        take=inside>edge[y,x]
        runner_up[y,x]=np.maximum(runner_up[y,x],np.minimum(inside,edge[y,x]))
        x,y,j=x[take],y[take],j[take]
        dx,dz=(points[take]-p[j]).T
        tx,tz=tangent[j].T
        side=dz*tx-dx*tz
        along=ds[j]+dx*tx+dz*tz
        # Desert tracks lay a picture along the road. Between two metres the sampler can cross
        # zero but not turn round, so their sign alternates and only the ends at 8 m remain folds.
        phase=abs(along%16-8) if marked else 8-abs(along%32-16)
        # Last channel: approach distance, 21 m for ordinary paint, 23 m for
        # unmarked streets. In a surveyed town the street's width says that, and 23 m
        # means only that streets meet. Fold the phase back at zero to keep both
        # coordinates continuous where traffic reverses relative to a crossing.
        approach=np.full(len(x),21 if survey or width>=5 else 23,dtype="f")
        for centre in crossings:
            gap,k=curve.query(centre)
            if gap>2: continue
            delta=along-ds[k]
            # Two streets that part at a sharp angle still share their tarmac 8 m out. Each crosses further on, clear of the other.
            beyond=np.zeros(len(x),dtype="f")
            for way in (-1,1):
                step=np.searchsorted(ds,ds[k]+way*12)
                if not 0<step<len(p): continue
                arm=(p[step]-p[k])/np.linalg.norm(p[step]-p[k])
                for other,heading in arms.get(tuple(centre),()):
                    turn=arm@heading
                    if turn>.999: continue
                    beyond[delta*way>0]=max(beyond[delta*way>0].max(initial=0),((width+other)/2+1)/sqrt(2-2*turn)-8)
            approach=np.minimum(approach,np.maximum(0,abs(delta)-beyond))
            phase[(delta>0)&(delta<21+(8-ds[k]-21)%16)]*=-1
        field[y,x]=np.column_stack((inside[take],side,phase,approach))
        owner[y,x]=len(laid)-1
    # Round off the shared kerb. Stop paint or wheel grooves where two splines meet.
    fork=saturate(1-(edge-runner_up)/3)
    edge+=.75*fork*fork*saturate(1-abs(edge)/1.9)
    if marked:
        field[:,:,3]+=2*np.maximum(saturate((runner_up+1.9)/1.2),parting)*(field[:,:,3]==21)
    else:
        field[:,:,3]=25*saturate((-runner_up-.42)/1.6)
    field[:,:,:3]+=(3,8,8)
    field/=(8,16,16,25)
    # Very wide arterial roads exceed the texture's signed range away from the kerb.
    if survey: np.clip(field,0,1,out=field)
    assert np.isfinite(field).all() and field.min()>=0 and field.max()<=1
    return field


def wear(out,n=1024):
    """How a street of the dry city is worn, as one tile: cracks and patches in red, the bands wheels polish in green.

    Both photographs carry wide clouds and bands of their own light. Only what is finer than a metre is wear.
    """
    side=1/hypot(.048,.019)  # metres to a repeat of _Asphalt in AmberGround
    def fine(a,metre):
        y,x=(np.fft.fftfreq(n)*metre for n in a.shape)
        return a-np.fft.ifft2(np.fft.fft2(a)*np.exp(-.5*pi*pi*(y[:,None]**2+x**2))).real
    cracks=fine(np.asarray(Image.open(out/"FoundryAsphalt.png").convert("L"))/255,n/side)
    drive=np.asarray(Image.open(out/"Tarmac.png"))[...,2]/127.5-1  # a repeat every 30 m
    drive=fine(drive,len(drive)/30)
    cut=round(side/30*len(drive)); lap=round(.12*cut); t=np.linspace(0,1,lap)
    for _ in range(2):
        drive=drive[:cut+lap].T.copy()
        drive[:,:lap]=drive[:,:lap]*np.sqrt(t)+drive[:,cut:]*np.sqrt(1-t)
        drive=drive[:,:cut]
    drive=np.asarray(Image.fromarray(drive.astype("f4")).resize((n,n),Image.LANCZOS))
    tile=np.stack([.5+1.3*cracks,.5+.625*drive,0*drive],-1)
    Image.fromarray((np.clip(tile,0,1)*255+.5).astype("u1")).save(out/"FallujahWear.png")


def drives(roads):
    """The streets of `street_map` for `traffic`, with one shared corner wherever two of them meet."""
    nodes=np.vstack([way for _,way in roads]).astype(float)
    streets=[]
    for width,way in roads:
        way=np.asarray(way,dtype=float)
        t=np.r_[0,np.cumsum(np.linalg.norm(np.diff(way,axis=0),axis=1))]
        curve=CubicSpline(t,way,axis=0,bc_type="natural")
        fine=np.arange(0,t[-1],.2)
        gap,at=cKDTree(curve(fine)).query(nodes)
        streets.append((width,curve,t[-1],[(fine[k],i) for i,(g,k) in enumerate(zip(gap,at)) if g<1]))
    # A node that lies on two streets or more is a corner, and the first of those within a metre stands for them all.
    first=cKDTree(nodes)
    name=[min(first.query_ball_point(p,1)) for p in nodes]
    met=Counter(i for *_,on in streets for i in {name[i] for _,i in on})
    out=[]
    for width,curve,long,on in streets:
        corners={name[i]:at for at,i in on if met[name[i]]>1}
        stops=[(at,nodes[i]) for i,at in corners.items()]
        stops+=[(at,curve(at)) for at in np.r_[np.arange(0,long,4),long] if all(abs(at-c)>2 for c in corners.values())]
        out.append(([tuple(p) for _,p in sorted(stops,key=lambda stop:stop[0])],width,100 if width>=8 else 50 if width>=5 else 25,False))
    return out


def tyre_marks(roads,size):
    """Where wheels polish the tar of Foundry's and Rimewater's streets and press or throw off the snow, half a metre to a pixel.
    There everybody keeps to the ruts. A rut is finer than a pixel, so draw it twice as fine and take the mean."""
    w,h=size
    marks=traffic(drives(roads),size,unit=4,settled=6,narrow=0,sway=.24,draught=.05).reshape(h*2,2,w*2,2).mean((1,3))
    # Keep the southwest origin. Resizing to power-of-two BC4 dimensions blurs single-pixel ruts.
    north,east=((1 << (n-1).bit_length())-n for n in marks.shape)
    return np.pad(marks,((north,0),(0,east)),mode="edge")


def traffic(drives,size,unit=2,settled=10,narrow=5,sway=.5,draught=.08):
    """How bare wheels keep each half metre of a surveyed town's streets, 0 to 1, north up.

    drives: (points in metres, width, cars an hour each way, one way) with the survey's own corners, which streets share where
    they meet. Cars keep right. They cross a junction straight on or along an arc from lane to lane, shared out by how busy
    the ways out are. Dust that `settled` wheels an hour halve lies on the rest. Up to so `narrow` a street has one lane for
    both ways. Cars wander so many metres (`sway`) beside their line, and the wind of a body sweeps as well as so much of a wheel (`draught`).
    """
    w,h=size
    passes=np.zeros((h*unit,w*unit),dtype="f")
    key=lambda p: (round(p[0],1),round(p[1],1))
    seen=Counter()
    for points,*_ in drives:
        for i,p in enumerate(points): seen[key(p)]+=1 if 0<i<len(points)-1 else .5
    # Streets from one junction to the next, and what leaves each junction.
    links,arms=[],{}
    for way,(points,width,cars,single) in enumerate(drives):
        cut=[0]+[i for i in range(1,len(points)-1) if seen[key(points[i])]>1]+[len(points)-1]
        for a,b in zip(cut,cut[1:]):
            p=np.asarray(points[a:b+1],dtype=float)
            if np.linalg.norm(np.diff(p,axis=0),axis=1).sum()<.5: continue
            links.append(dict(p=p,width=width,cars=cars,single=single,way=way,trim=[0,0],on=[None,None]))
            for end in (0,1): arms.setdefault(key(p[-end]),[]).append((len(links)-1,end))

    def lanes(link):
        """How far right of the middle its lanes lie, in the way they are driven, the innermost first."""
        if link["single"]:
            n=max(1,round(link["width"]/3.5))
            return [(k+.5)*link["width"]/n-link["width"]/2 for k in range(n)]
        if link["width"]<=narrow: return [0]
        n=max(1,round(link["width"]/7))
        return [(k+.5)*link["width"]/2/n for k in range(n)]

    # What runs straight on goes through a junction. A street that keeps its name does so sooner.
    for here in arms.values():
        out=[]
        for l,end in here:
            p=links[l]["p"][::-1 if end else 1]
            far=np.linalg.norm(p-p[0],axis=1)
            d=p[np.argmax(far>=4) if far.max()>=4 else -1]-p[0]
            out.append(d/np.linalg.norm(d))
        for bend,i,j in sorted((float(out[i]@out[j])-.1*(links[here[i][0]]["way"]==links[here[j][0]]["way"]),i,j)
                               for i in range(len(here)) for j in range(i)):
            (a,s),(b,t)=here[i],here[j]
            if bend<-.75 and links[a]["single"]==links[b]["single"] and links[a]["on"][s] is None and links[b]["on"][t] is None and a!=b:
                links[a]["on"][s],links[b]["on"][t]=(b,t),(a,s)

    # Nobody drives round a corner of the survey: ease the whole way through all junctions, but keep where it ends.
    done=set()
    for first in range(len(links)):
        if first in done: continue
        l,end=first,0 # walk back to where this way begins
        while links[l]["on"][end] is not None:
            l,t=links[l]["on"][end]
            end=1-t
            if l==first: break
        chain,start,closed=[],l,links[l]["on"][end] is not None
        while True:
            chain.append((l,end))
            done.add(l)
            step=links[l]["on"][1-end]
            if step is None or step[0]==start: break
            l,end=step
        parts=[links[l]["p"][::-1 if end else 1] for l,end in chain]
        p=np.vstack([parts[0]]+[q[1:] for q in parts[1:]])
        along=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]
        n=max(2,int(along[-1]*2))
        at=np.linspace(0,along[-1],n+1)
        q=np.c_[np.interp(at,along,p[:,0]),np.interp(at,along,p[:,1])]
        pad=min(n,24)
        if closed: q=np.vstack([q[-pad-1:-1],q,q[1:pad+1]])
        else: q=np.vstack([2*q[0]-q[pad:0:-1],q,2*q[-1]-q[-2:-pad-2:-1]])
        q=gaussian_filter1d(q,6,axis=0)[pad:pad+n+1]
        to=0
        for (l,end),part in zip(chain,parts):
            a=to
            to+=np.linalg.norm(np.diff(part,axis=0),axis=1).sum()
            i=max(0,round(a/along[-1]*n)),min(n,round(to/along[-1]*n))
            piece=q[i[0]:max(i[0]+2,i[1]+1)]
            links[l]["q"]=piece[::-1] if end else piece

    def spot(arm,by):
        """The middle of a street this far from the junction, and the way out along it there."""
        q=links[arm[0]]["q"][::-1 if arm[1] else 1]
        i=min(len(q)-2,round(by*2))
        u=q[min(len(q)-1,i+2)]-q[max(0,i-2)]
        return q[i],u/max(1e-9,np.linalg.norm(u))

    def drive(q,cars):
        """Two wheels 1.5 m apart, each with a tread .2 m wide, and the wind of the body between them."""
        # Each piece fades into the next over two metres.
        cars=np.pad(np.broadcast_to(cars,len(q)),2,mode="edge")
        fade=np.minimum(1,np.arange(len(cars))/4)
        cars=cars*fade*fade[::-1]
        ahead=np.arange(1,3)[:,None]
        q=np.vstack([(q[0]-ahead*(q[1]-q[0]))[::-1],q,q[-1]+ahead*(q[-1]-q[-2])])
        # No two take a bend alike.
        ways=np.diff(q,axis=0)
        long=np.maximum(np.linalg.norm(ways,axis=1),1e-9)
        ways/=long[:,None]
        bend=np.r_[0,np.abs(ways[:-1,0]*ways[1:,1]-ways[:-1,1]*ways[1:,0])/long[1:],0]
        drift=np.minimum(max(.7,sway),sway+2.5*gaussian_filter1d(bend,5,mode="constant"))
        for k in range(0,len(q)-1,120):
            a,b=max(0,k-8),min(len(q),k+129)
            part=q[a:b]
            lo=np.maximum(np.floor((part.min(0)-3.6)*unit).astype(int),0)
            hi=np.minimum(np.ceil((part.max(0)+3.6)*unit).astype(int),(w*unit,h*unit))
            if (lo>=hi).any(): continue
            x,y=np.meshgrid((np.arange(lo[0],hi[0])+.5)/unit,(np.arange(lo[1],hi[1])+.5)/unit)
            at=np.c_[x.ravel(),y.ravel()]
            off,j=cKDTree(part).query(at,distance_upper_bound=3.6)
            near=j<len(part)
            j=np.minimum(j,len(part)-1)
            u=np.gradient(part,axis=0)[j]
            u/=np.maximum(np.linalg.norm(u,axis=1)[:,None],1e-9)
            d=at-part[j]
            ahead=(d*u).sum(1)
            # Each place belongs to one piece, and beyond the ends there is no more track.
            i=a+j+(ahead>=0)
            near&=(i>k)&(i<=min(k+120,len(q)-1))
            side=d[:,0]*u[:,1]-d[:,1]*u[:,0]
            wide=drift[a+j]
            worn=.2/(wide*2.507)*(np.exp(-.5*((side-.75)/wide)**2)+np.exp(-.5*((side+.75)/wide)**2))+draught*np.exp(-.5*(side/1.4)**2)
            passes[lo[1]:hi[1],lo[0]:hi[0]]+=(cars[a+j]*worn*near).reshape(x.shape)

    def beside(q,off):
        u=np.gradient(q,axis=0)
        u/=np.maximum(np.linalg.norm(u,axis=1)[:,None],1e-9)
        return q+np.c_[u[:,1],-u[:,0]]*off

    turns=[]
    for here in arms.values():
        if len(here)<3 and all(links[l]["on"][end] is not None for l,end in here) or len(here)<2: continue
        out=[spot(arm,3)[1] for arm in here]
        # What doesn't go through stops short of the lanes it meets, where its cars begin to turn.
        short=[]
        for i,(l,end) in enumerate(here):
            cross=max(links[o]["width"]/2/max(.5,abs(out[i][0]*out[k][1]-out[i][1]*out[k][0])) for k,(o,_) in enumerate(here) if k!=i)
            short.append(min(cross+4,len(links[l]["q"])*.5*.45))
            if links[l]["on"][end] is None: links[l]["trim"][end]=short[i]
        # A one-way street runs from its first end to its last.
        comes=[not links[l]["single"] or end==1 for l,end in here]
        goes=[not links[l]["single"] or end==0 for l,end in here]
        ways_in,ways_out=(sum(links[o]["cars"]*may for (o,_),may in zip(here,open_)) for open_ in (comes,goes))
        for i,(a,s) in enumerate(here):
            for k,(b,t) in enumerate(here):
                if k==i or links[a]["on"][s]==(b,t) or not (comes[i] and goes[k]): continue
                (start,inward),(stop,away)=spot(here[i],short[i]),spot(here[k],short[k])
                inward=-inward
                bend=float(np.arccos(np.clip(inward@away,-1,1)))
                if bend>2.6: continue # nobody turns back here
                ins,outs=lanes(links[a]),lanes(links[b])
                if inward[0]*away[1]-inward[1]*away[0]<0: ins,outs=ins[::-1],outs[::-1] # to the right, from the outer lane
                used=min(len(ins),len(outs))
                for near,far in zip(ins[:used],outs[:used]):
                    p,q=start+np.array([inward[1],-inward[0]])*near,stop+np.array([away[1],-away[0]])*far
                    hold=np.linalg.norm(q-p)*(4/3*np.tan(bend/4)/(2*np.sin(bend/2)) if bend>.05 else 1/3)
                    v=np.linspace(0,1,max(8,int(np.linalg.norm(q-p)*2.5)))[:,None]
                    # Its share of what comes from there or of what goes there, whichever is more. On a street that runs
                    # through, the turning cars are counted until they have left its lanes.
                    cars=links[a]["cars"]*links[b]["cars"]/used/max(1,min(ways_out-links[a]["cars"]*goes[i],ways_in-links[b]["cars"]*comes[k]))
                    ramp=np.ones(len(v))
                    if links[a]["on"][s] is not None: ramp*=saturate(2.5*v[:,0])
                    if links[b]["on"][t] is not None: ramp*=saturate(2.5*(1-v[:,0]))
                    turns.append(((1-v)**3*p+3*(1-v)**2*v*(p+inward*hold)+3*(1-v)*v*v*(q-away*hold)+v**3*q,cars*ramp))
    for link in links:
        a,b=(round(2*t) for t in link["trim"])
        q=link["q"][a:len(link["q"])-b]
        if len(q)<3: continue
        share=link["cars"]/len(lanes(link))
        for lane in lanes(link):
            both=not link["single"]
            drive(beside(q,lane),share*(2 if both and not lane else 1))
            if both and lane: drive(beside(q,-lane),share)
    for curve,cars in turns: drive(curve,cars)
    return (passes/(passes+settled))[::-1]


def scans(folder,*only):
    """Refresh the ground scans from a folder of Poly Haven sources, all of them or the tiles named.
    Red and green tilt the surface, blue is its value against the mean and alpha
    the height, so a moving sun lights each stone. Sources are the CC0 JPG pairs
    <id>_{Diffuse,nor_gl}.jpg, 2k except dry_ground_rocks at 1k.
    """
    # Tile, source, metres across, relief kept (wavelength in metres), height
    # range (+- metres) and the width over which its light is evened out. The
    # ledges are drawn at two thirds of their real size to suit low escarpments.
    # The grass is close-up detail: 2.4 mm to a texel, finer than the nearest view.
    # The grit is the 8 to 16 mm stone chips rolled into tarmac, 2 mm to a texel.
    for tile,source,metres,reach,span,even in (
            ("Pan","aerial_ground_rock",20,1.4,.05,2.2), ("Crust","coast_sand_02",15,1.6,.05,2.2),
            ("Tracks","aerial_sand",15,1.4,.05,2.6), ("Scree","dry_ground_rocks",4,.5,.03,1),
            ("Steppe","aerial_grass_rock",15,1.2,.05,2.6), ("Ledges","rocky_terrain",60,5,.6,9),
            ("Tarmac","aerial_asphalt_01",30,.5,.02,7), ("Grit","asphalt_04",4,.1,.01,.5),
            ("Grass","grass_ground",2.5,.3,.02,.5), ("Till","farm_soil",2,.07,.015,.035)):
        if only and tile not in only: continue
        def read(kind):
            with Image.open(folder/f"{source}_{kind}.jpg") as photo:
                photo=photo.convert("RGB")
                if tile in ("Grass","Till"): photo=photo.resize((1024,1024),Image.Resampling.BOX)
                return np.asarray(photo,dtype="f")/255
        normal=read("nor_gl")*2-1
        n=len(normal)
        tilt=normal[:,:,:2]/np.maximum(.2,normal[:,:,2:])
        # The displacement scans are too coarse for small stones. Integrate the
        # tilt instead: image rows run down, while the texture's v runs up.
        f=np.fft.fftfreq(n,metres/n)*2*np.pi
        u,v=f[None,:],-f[:,None]
        colour=read("Diffuse")**2.2
        value=colour@np.array([.2126,.7152,.0722],dtype="f")
        if tile=="Till":
            # The field in the picture has drill rows of its own, which would show as a straight seam in every tile.
            # The game draws the rows (AmberGround.shader, Tilth). Drop what runs on along them for more than half a metre.
            def level(a):
                return a.mean()+np.fft.ifft2(np.fft.fft2(a)*(1-np.exp(-(v*.5/(2*np.pi))**2))).real
            value=level(value).clip(.01)
            tilt=np.dstack([level(tilt[:,:,i]) for i in (0,1)])
        k=u*u+v*v
        k[0,0]=1
        dx,dy=(np.fft.fft2(-tilt[:,:,i]) for i in (0,1))
        height=(-1j*u*dx-1j*v*dy)/k
        # Drop slow swells, which would only lean whole tiles.
        height*=1-np.exp(-k*(reach/(2*np.pi))**2)
        height=np.fft.ifft2(height).real
        # Even out the light across each patch, which would show the repeat.
        value/=gaussian_filter(value,n/metres*even,mode="wrap")**.8
        value/=value.mean()
        # Shade the pits a little, so gaps stay dark under an overcast sky too.
        value*=1+np.clip((height-gaussian_filter(height,n/metres*.05,mode="wrap"))/span*1.5,-.35,.12)
        depth=height/span*.5+.5
        if tile=="Steppe":
            # Turf has no useful height of its own. Keep where it gives way to gravel.
            green=(colour[:,:,1]-colour[:,:,2])/colour.sum(axis=2)
            depth=ease((green-.1)/.24)
        elif tile=="Grass":
            # Live blades against straw, evened out so no part of the tile is greener than the rest.
            green=(colour[:,:,1]-colour[:,:,0])/colour.sum(axis=2)
            green-=gaussian_filter(green,n/metres*.5,mode="wrap")
            depth=ease(.5+green/(5*green.std()))
        elif tile=="Ledges":
            # Keep the pale sandstone and drop the dark turf around it. Sand fills the gaps in game.
            depth=ease((gaussian_filter(value,1.4,mode="wrap")-.86)/.34)
            value/=(value*depth).sum()/depth.sum()
            # Then the broad slabs stand higher than the small stones, so rising sand covers those first.
            depth=.4*depth+.6*gaussian_filter(depth,n/metres*.4,mode="wrap")
        layers=np.dstack((tilt.clip(-1,1)*.5+.5,value/value.mean()*.5,depth))
        hud.save(image(np.rint(layers*255)),hud.FIELD/f"{tile}.png")
        print(tile,n,f"{metres} m, height {height.std()*1000:.0f} mm, value {value.std():.2f}, alpha {depth.mean():.2f}")


def saturate(a):
    return np.clip(a,0,1)


def ease(t):
    t=saturate(t)
    return t*t*(3-2*t)


def dice(*key):
    """Random numbers for one plant alone, so a new house or lane never moves the plants elsewhere on the map."""
    return Random(repr(key))


def shape(rng,kind):
    return f"{kind}{rng.randrange(4)}"


def half_sizes(plans):
    half={p["name"]:(p["x"],p["z"]) for p in plans}
    half.update(Farm=(2.845,2.85),Mill=(3.1,2.85),Barn=(3.9,3.37),Hangar=(4.1,6.35))
    return half


def house_clearance(w,h):
    r=round(max(h+.38,min(w,h)+.82),1)
    return r,max(hypot(w,h)+.4,r)


def inset(field,x,z,r):
    area=np.s_[max(0,z-r):min(field.shape[0],z+r+1),max(0,x-r):min(field.shape[1],x+r+1)]
    return field[area],X[:,area[1]]-x,Z[area[0]]-z


def reserve(clear,x,z,r):
    # Only update cells within reach of the largest candidate footprint.
    a,u,v=inset(clear,x,z,int(r)+15)
    np.minimum(a,np.hypot(u,v)-r,out=a)


def distance(routes):
    # Keep all four height samples of each road cell on the graded bed.
    mask,_=roadmask(2*SPAN,routes)
    cropped=np.asarray(mask)[2*(NORTH-H):2*NORTH,64:64+2*W][::-1]
    bed=np.pad(cropped.reshape(H,2,W,2).any(axis=(1,3)),1)
    return distance_transform_edt(~(bed[:-1,:-1]|bed[1:,:-1]|bed[:-1,1:]|bed[1:,1:])).astype("f")


# SNiP 2.07.01-89, table 8, for a works or warehouse district.
STREET_GRADE=.06


def street_nodes(roads,step=10):
    """Points every two metres along each street inside the map, with the grade it is built for."""
    for width,route in roads:
        p=path(route)[::step]
        yield p[(p>0).all(1)&(p<(W,H)).all(1)],STREET_GRADE if width>=6 else .08


def graded(h,roads,verge,held):
    """Lay every street no steeper than that. A bed takes the middle between the lowest and the highest line that keeps to
    the grade and touches the old ground, and the ground beside it follows. `held` is how far it is to ground that stays."""
    beds=list(street_nodes(roads))
    p=np.concatenate([bed for bed,_ in beds])
    steep=np.concatenate([np.full(len(bed),g) for bed,g in beds])
    street=np.concatenate([np.full(len(bed),i) for i,(bed,_) in enumerate(beds)])
    a,b=cKDTree(p).query_pairs(3,output_type="ndarray").T
    joined=(street[a]!=street[b])|(abs(a-b)==1)
    a,b=a[joined],b[joined]
    rise=np.maximum(np.hypot(*(p[a]-p[b]).T),.01)*np.minimum(steep[a],steep[b])
    n=len(p)
    x,z=p.T.astype(int)

    def least(level,starts):
        """The lowest line from these starts that climbs as fast as the streets may."""
        base=level[starts].min()-1
        ends=np.r_[a,np.full(len(starts),n)],np.r_[b,starts]
        return dijkstra(coo_matrix((np.r_[rise,level[starts]-base],ends),(n+1,n+1)).tocsr(),directed=False,indices=n)[:n]+base

    still=np.flatnonzero(held[z,x]<6)
    beside=ease((60-verge)/46)*ease(held/10)
    # The nearer a bed the more it sets the ground beside it, by the fourth power of the distance (Shepard 1968). No
    # width at which the next beds take over, which would be a ledge in the fields.
    away=np.arange(-60,61.)
    near=(36+away**2+away[:,None]**2)**-2.
    for _ in range(6):
        level=h[z,x]
        low,high=-least(-level,still),least(level,still)
        assert (low<high+.01).all(), "Ground that stays lies too far up for the streets to it"
        wanted=np.clip(level,low,high)
        wanted=.5*(least(wanted,np.arange(n))-least(-wanted,np.arange(n)))
        move,count=np.zeros((2,*h.shape))
        np.add.at(move,(z,x),wanted-level)
        np.add.at(count,(z,x),1)
        move,count=(fftconvolve(a,near,"same") for a in (move,count))
        h=h+np.where(beside>0,move/np.maximum(count,1e-9),0)*beside
    return h


def steepest(h,roads,over=15):
    """How far any street goes over its grade, measured along it over the length of a lorry and its trailer."""
    worst=0,None
    for p,g in street_nodes(roads,5):
        level=map_coordinates(h,p.T[::-1],order=1)
        rise=abs(level[over:]-level[:-over])/over-g
        if len(rise) and rise.max()>worst[0]: worst=rise.max(),p[rise.argmax()]
    return worst


def terraces(h,bed,lots,half,sites=()):
    # Blend adjacent shoulders by distance, keeping foundations and road beds level.
    # Houses and parked cars stand level. Walls, stores and cisterns beside a house take its floor.
    grade=np.zeros_like(h)
    weight=np.zeros_like(h)
    pads=[(a,b,8,8,0,.0001) for a,b in sites]
    pads.extend((p["x"],p["z"],*half.get(p["model"],(p["radius"],p["radius"])),p["yaw"],
                 .0001 if p["model"] in half or p.get("variety") in STREET_PROPS else .002) for p in lots)
    for x,z,w,l,yaw,give in pads:
        r=int(hypot(w,l))+11
        pad,dx,dz=inset(grade,x,z,r)
        alpha,_,_=inset(weight,x,z,r)
        c,s=cos(radians(yaw)),sin(radians(yaw))
        dist=np.hypot(np.maximum(abs(dx*c-dz*s)-w,0),np.maximum(abs(dx*s+dz*c)-l,0))
        k=ease((10-dist)/9)
        influence=k/np.maximum(give,1-k)
        pad+=h[z,x]*influence
        alpha+=influence
    return np.round(h+(grade-h*weight)/(1+weight)*ease(bed/2),2)


def wall_lines(lots,folder):
    # Mirror model x before turning the two arms, just as Battlefield does.
    models=json.loads((folder/"Masonry.json").read_text())["models"]
    paths={p["name"]:p["wallPath"] for p in models if "wallPath" in p}
    assert all(len(paths[name])>=2 for name in ("CourtWall","YardWall"))
    walls={}
    for p in lots:
        if line:=paths.get(p.get("variety")):
            x,z,yaw=p["x"],p["z"],radians(p["yaw"])
            c,s=cos(yaw)*p["size"],sin(yaw)*p["size"]
            walls[x,z]=[(x-c*v["x"]+s*v["y"],z+s*v["x"]+c*v["y"]) for v in line]
    return walls


def frontages(props,half,fallen=False):
    for p in props:
        if p["model"] not in half or p.get("fallen",False)!=fallen: continue
        a=radians(p["yaw"])
        yield (np.array([p["x"],p["z"]]),np.array([cos(a),-sin(a)]),
               np.array([-sin(a),-cos(a)]),*half[p["model"]])


def wall_runs(walls):
    return cKDTree(np.concatenate([np.linspace(a,b,40) for wall in walls.values() for a,b in zip(wall,wall[1:])]))


def yard_clutter(houses,walls,props,half,h,verge,paths,homes,apron,urban=False,opposites=None,roads=None):
    """Stack things against walls, leaving a swept way from each door."""
    fixed=[p for p in props if p["model"]!="Tuft" and (p["x"],p["z"]) not in walls]
    sites=cKDTree([(p["x"],p["z"]) for p in fixed])
    runs=wall_runs(walls)
    walks=cKDTree(np.concatenate(paths))
    occupied={}
    result=[]
    paired={}
    if opposites: lanes=cKDTree(np.argwhere(roads)[:,::-1]+.5)

    def room(at,owner,kind,large,size,radius):
        x,z=at.round(3)
        i,j=round(x),round(z)
        if verge[j,i]<radius+1.45 or walks.query(at)[0]<radius+1.23: return False
        # Routes.WheelRoom at actual road cell centres on both approaches.
        if other is not None and lanes.query(at)[0]<radius+1.68: return False
        if any(hypot(x-a,z-b)<apron+radius for a,b in homes): return False
        if runs.query(at)[0]<radius+.41: return False
        # A bush has one planted root. A pallet needs a level bed.
        if np.ptp(h[j-1:j+2,i-1:i+2])>(.32 if kind in ("Bush","Thorns") else .05): return False
        cell=(i//3,j//3)
        for a in range(cell[0]-1,cell[0]+2):
            for b in range(cell[1]-1,cell[1]+2):
                for u,v,r in occupied.get((a,b),()):
                    if hypot(x-u,z-v)<radius+r: return False
        for index in sites.query_ball_point(at,14):
            p=fixed[index]
            u,v=x-p["x"],z-p["z"]
            footprint=half.get(p["model"])
            if not footprint:
                if hypot(u,v)<radius+max(p["radius"],1.6*p["size"]): return False
                continue
            w,d=footprint
            c,s=cos(radians(p["yaw"])),sin(radians(p["yaw"]))
            a,b=abs(u*c-v*s),-u*s-v*c
            if a<radius+1.25 and d<b<d+5: return False
            margin=.09
            if b>d or b<-d and p["model"] in ("Mill","Farm"): margin=1.4
            if b<-d and p["model"]=="Barn": margin=.43
            if p["model"]=="Barn" and abs(b)<1.1+radius and u*c-v*s>w: margin=1.34
            if p.get("fallen"): margin=2
            # The cart and stacks run lengthwise along their own wall.
            clearance=radius
            if large and (p["x"],p["z"])==owner: clearance=.76*size
            if hypot(max(0,a-w),max(0,abs(b)-d))<clearance+margin: return False
        return True

    def place(at,along,kind,rng,owner=None):
        litter=kind in ("Drift","Paper","Heap","Leaves")
        large=kind in ("Stack","Cart","Timber","Bicycle","Bench","Pallet")
        size=round(rng.uniform(.74 if litter else .91,1),2)
        radius=(1.12 if large else 1.07 if litter else .68 if kind=="Bush" else .78)*size
        if not room(at,owner,kind,large,size,radius): return False
        # A shared market yard must fit the approaches on both sides.
        if other is not None:
            twin=other+(center-at)
            if not room(twin,other,kind,large,size,radius): return False
        yaw=degrees(atan2(-along[1],along[0]))+rng.choice((0,180))+rng.uniform(-11,11)
        if kind in ("Oven","Bench","Bin") and np.dot((-sin(radians(yaw)),-cos(radians(yaw))),at-owner)<0:
            yaw+=180  # Face the oven or bench into the yard.
        def put(dest,point,angle):
            x,z=point.round(3)
            dest.append(dict(model="Tuft",variety="Yard"+kind,x=x,z=z,yaw=round(angle,1),size=size,radius=-1))
            occupied.setdefault((round(x)//3,round(z)//3),[]).append((x,z,radius))
        put(result,at,yaw)
        if other is not None: put(paired[other],twin,yaw+180)
        return True

    small=("Bin","Bottles","Tyres","Bush","Leaves","Bricks") if urban else (
        "Bush","Logs","Sacks","Bricks","Tyres","Oven","Drums")
    stock=("Bench","Bicycle","Pallet") if urban else ("Stack","Cart","Timber")
    for center,side,front,w,d in houses:
        if tuple(center) in paired:
            result.extend(paired.pop(tuple(center)))
            continue
        other=opposites.get(tuple(center)) if opposites else None
        if other is not None: paired[other]=[]
        rng=dice("sweep",*map(int,center))
        start=len(result)
        things=rng.sample(small,rng.randint(3,5))
        things[-1]=dice("stock",*map(int,center)).choice(stock)
        if "Oven" in things and dice("bread",*map(int,center)).random()<.26:
            things[things.index("Oven")]="Logs" if "Logs" not in things else "Sacks"
        # Work outwards from one sheltered corner, then try the other ends.
        lee=side*(1 if side[0]-.4*side[1]>0 else -1)
        corners=[(lee,-front),(-lee,-front),(lee,front),(-lee,front)]
        if rng.random()<.38: rng.shuffle(corners)
        for outward,end in corners:
            corner=center+w*outward+d*end
            for normal,along,span in ((outward,-end,d),(end,-outward,w)):
                for near in (.36,2.08):
                    at=corner+normal*rng.uniform(.89,1.19)+along*(near+rng.uniform(-.27,.48))
                    if things and near<span and place(at,along,things[-1],rng,tuple(center)): things.pop()
            if not things: break
        # On steep or crowded lots, try the remaining wall length before giving up a corner.
        for outward,end in corners:
            if len(result)-start>=3: break
            for normal,along,distance,span in ((outward,front,w,d),(end,side,d,w)):
                for gap in ((.91,1.16,1.46,2.29) if urban else (.91,1.46,2.29)):
                    for offset in np.linspace(-span,span,19 if urban else 9):
                        if len(result)-start>=3: break
                        at=center+(distance+gap)*normal+offset*along
                        scrub="Thorns" if len(result)==start else "Bush"
                        if place(at,along,things[-1],rng,tuple(center)) or place(at,along,scrub,rng): things.pop()
        assert 3<=len(result)-start<=5, ("Check wall and door clearance",center)
        if not urban and rng.random()<.7:
            corner=center+(w+1.33)*lee-(d+1.28)*front
            place(corner,front,rng.choice(("Heap","Drift","Paper")),rng)

    assert not paired, ("Missing opposite yard",paired.keys())
    other=None
    if urban: return result
    for center,wall in walls.items():
        rng=dice("lee",*center)
        for end in (wall[0],wall[-1]):
            along=np.subtract(end,wall[1])
            along/=np.linalg.norm(along)
            normal=along[::-1]*(-1,1)*rng.choice((-1,1))
            for i in range(rng.randint(1,2)):
                at=wall[1]+normal*rng.uniform(1.52,1.94)+along*(1.21+i*2.14)
                place(at,along,rng.choice(("Heap","Bush","Drift","Paper")),rng)
    return result


def driveway(door,front,roads,on_foot=False):
    delta=roads-door
    # Never cut back through the facade to reach a closer road behind it.
    distance=np.where(delta@front>-.1,np.sum(delta**2,axis=1),np.inf)
    index=distance.argmin()
    if not 1<distance[index]<(np.inf if on_foot else 18**2): return
    if on_foot: return np.linspace(door,roads[index],36)
    t=np.linspace(0,1,36)[:,None]
    return door+front*min(8,distance[index]**.5)*t*(1-t)+delta[index]*t*t


def farmyards(props,n,home,routes):
    """Paint in building space, with swept approaches to nearby roads."""
    yards=Image.new("L",(n,n))
    tracks=Image.new("L",(n,n))
    pad,ruts=ImageDraw.Draw(yards),ImageDraw.Draw(tracks)
    roads=np.concatenate(routes)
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
        if name not in ("Barn","Farm","Mill","Hangar","Cistern","Landmark"): continue
        center=np.array([prop["x"],prop["z"]])
        yaw=radians(prop["yaw"])
        front=np.array([-sin(yaw),-cos(yaw)])
        side=np.array([cos(yaw),-sin(yaw)])
        r=prop["radius"]
        pad.polygon(pixels([center+r*(a*side+b*front) for a,b in
                     [(-1,-1),(1,-1),(1.1,.91),(.48,1.55),(-.61,1.5),(-1.1,.84)]]),215)
        if name=="Cistern" or prop.get("fallen") or prop.get("variety") in ("CourtWall","YardWall","KilnStack"): continue
        door=center+front*r
        route=driveway(door,front,roads)
        if route is not None: drive(route,172)
    return yards,tracks


def project(data,n):
    """Sample the metre grid at atlas texel centres, including the mist border."""
    padded=np.pad(data[::-1],((NORTH-H,NORTH-H),(32,32)),mode="edge")
    return np.asarray(Image.fromarray(padded.astype("f")).resize(
        (n,n),Image.Resampling.BILINEAR,box=(.5,.5,SPAN+.5,SPAN+.5)))


def landform(heights,n):
    basin=gaussian_filter(heights,10,mode="nearest")-heights
    return project(heights,n),project(np.hypot(*np.gradient(heights)),n),project(np.tanh(basin*1.85),n)


def rolling(rng,x,z):
    """The map's smooth noise at any position. Its lattice wraps, so it runs on past the border."""
    def field(k):
        return noise(rng,W+1,H+1,k,round(k*H/W))[np.ix_(z[:,0].astype(int)%(H+1),x[0].astype(int)%(W+1))]
    return field


def onward(routes,rng):
    """Every route, and a new leg for each end that leaves the map."""
    legs=[]
    for width,nodes in routes:
        line=path(nodes)
        for end,back in ((line[0],line[9]),(line[-1],line[-10])):
            if 0<end[0]<W and 0<end[1]<H: continue
            gaps=np.array([end[0],W-end[0],end[1],H-end[1]])
            out=np.array([(-1,0),(1,0),(0,-1),(0,1)])[gaps.argmin()]
            leg,heading=[end],end-back
            while max(abs(leg[-1]-(W/2,H/2)))<VISTA/2:
                heading=heading/np.hypot(*heading)
                leg.append(leg[-1]+90*heading)
                heading=heading+.22*out+rng.normal(0,.17,2)
            legs.append((width,leg))
    return list(routes)+legs


def carriageway(x,z,routes):
    """Metres inside the nearest road's edge, negative beside it."""
    if not routes: return np.full((z.shape[0],x.shape[1]),-40,"f")
    lines=[path(nodes) for _,nodes in routes]
    half=np.concatenate([np.full(len(line),width/2) for (width,_),line in zip(routes,lines)])
    near=cKDTree(np.concatenate(lines))
    points=np.stack(np.broadcast_arrays(x,z),axis=-1).reshape(-1,2)
    gap,j=near.query(points,distance_upper_bound=40)
    return np.where(gap<40,half[np.minimum(j,len(half)-1)]-gap,-40).reshape(z.shape[0],x.shape[1]).astype("f")


def beyond(name,h,hills,soil,roads,rails,homes,folder):
    """Carry the country on past the border, for the view alone: heights every four metres, and its colours.

    `hills` gives the raw landform at any position. `soil` paints it, given the metres past
    the border and inside the nearest road and railway, negative beside them. The first fifty
    metres of each road stay level with the border, and so does the lane behind each of the
    `homes`, with or without a road: arriving trucks still drive on simulated ground."""
    rng=np.random.default_rng(6067)
    roads,rails=onward(roads,rng),onward(rails,rng)
    grid=step(H)
    x=np.arange((W-VISTA)//2,(W+VISTA)//2+1,grid)[None,:]
    z=np.arange((H-VISTA)//2,(H+VISTA)//2+1,grid)[:,None]
    a,b=x.clip(0,W),z.clip(0,H)
    past=np.hypot(x-a,z-b)
    rim=h[b,a]
    land=hills(x,z,past)+(rim-hills(a,b,0*past))*ease(1-past/90)
    gates=[(5,[(a+(10 if a>W/2 else -10),b) for b in ((H,H+80) if b>H/2 else (-80,0))]) for a,b in homes]
    edge=carriageway(x,z,roads+rails+gates)
    land+=(gaussian_filter(land,23/grid)-land)*ease((28+edge)/23)
    land+=(rim-land)*ease((17+edge)/14)*ease((140-past)/90)
    slope=np.hypot(*np.gradient(land,grid))
    basin=np.tanh((gaussian_filter(land,10/grid,mode="nearest")-land)*1.85)

    n=1536
    unit=VISTA/n # 2.8 metres
    def shown(data):
        return np.asarray(Image.fromarray(data[::-1].astype("f")).resize(
            (n,n),Image.Resampling.BILINEAR,box=(.5,.5,data.shape[1]-.5,data.shape[0]-.5)))
    def patch(k):
        return noise(rng,n,n,min(n//2,round(k*VISTA/SPAN)))
    x=(np.arange(n)[None,:]+.5)*unit+(W-VISTA)/2
    z=(H+VISTA)/2-(np.arange(n)[:,None]+.5)*unit
    lane=carriageway(x,z,roads)
    past=np.hypot(x-x.clip(0,W),z-z.clip(0,H))
    atlas=image(soil(shown(land),shown(slope),shown(basin),past,lane,carriageway(x,z,rails),patch))
    # A signed distance stays crisp up close, however coarse the picture is.
    atlas.putalpha(image(255*(.5+lane/16)))
    # The survey already covers the ground inside the border.
    land[(a[0]>=grid) & (a[0]<=W-grid) & (b>=grid) & (b<=H-grid)]=0
    with hud.output(folder/(name+"BeyondHeights.bytes")) as samples:
        samples.write_bytes(np.rint(land*100).astype("<i2").tobytes())
    hud.save(atlas,folder/(name+"Beyond.png"))


def streams(h):
    """Where rain would run: 0 on open ground to 1 in the main channels."""
    # Fill the small pits first, or every channel would stop at the first dimple.
    bed=gaussian_filter(h,1.6)+gaussian_filter(h,9)*.15
    rows,cols=bed.shape
    order=np.argsort(bed,axis=None)[::-1]
    # Each metre passes its rain to the lowest of eight neighbours.
    low=np.full(bed.shape,np.inf,dtype="f")
    down=np.arange(bed.size).reshape(bed.shape)
    for dz,dx in ((0,1),(0,-1),(1,0),(-1,0),(1,1),(1,-1),(-1,1),(-1,-1)):
        a=np.s_[max(0,-dz):rows-max(0,dz),max(0,-dx):cols-max(0,dx)]
        b=np.s_[max(0,dz):rows-max(0,-dz),max(0,dx):cols-max(0,-dx)]
        fall=(bed[b]-bed[a])/hypot(dx,dz)
        better=fall<np.minimum(low[a],0)
        low[a]=np.where(better,fall,low[a])
        down[a]=np.where(better,np.arange(bed.size).reshape(bed.shape)[b],down[a])
    rain=np.ones(bed.size)
    to=down.ravel().tolist()
    water=rain.tolist()
    for i in order.tolist():
        if to[i]!=i: water[to[i]]+=water[i]
    flow=np.log(np.asarray(water).reshape(bed.shape))
    return gaussian_filter(saturate((flow-4.6)/4.2),.8).astype("f")


def far_cover(props,filename,folder,size=(W,H)):
    # Real trees remain visible at full zoom. Only the local sky occlusion
    # remains under the crown, within the area erased when a tree falls.
    n=2048
    w,h=size
    unit=n/(w+64)
    north=(w+64+h)//2
    shade=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(shade)
    for prop in props:
        name=prop["model"]
        if not name.startswith(TREES): continue
        x,y=unit*(prop["x"]+32),unit*(north-prop["z"])
        radius=2.26 if prop.get("variety")=="Copper" else 2.04
        r=unit*prop["size"]*radius
        stamp.ellipse((x-r,y-r,x+r,y+r),235)
    # The game reads a plain number from a single channel, so the edge leaves its picture curve here.
    edge=np.asarray(shade.filter(ImageFilter.GaussianBlur(.52*unit)),dtype="f")/255
    Image.fromarray(np.rint(255*linear(edge)).astype(np.uint8)).save(folder/filename)


def road_cells(roads):
    # One bit per metre cell, south row first. Sample the same splines and
    # widths as the painted surface, before adding gravel or grassy verges.
    lanes,_=roadmask(2*SPAN,roads)
    road=np.asarray(lanes)[2*(NORTH-H):2*NORTH,64:64+2*W][::-1]
    return road.reshape(H,2,W,2).sum(axis=(1,3),dtype=np.uint16)>=4*128


def locations(homes,towns,sites,props):
    def spots(places): return [dict(x=x,y=z) for x,z in places]
    return dict(homes=spots(homes),towns=spots(towns),props=props,relays=spots(sites))


def parking(field,props):
    for prop in props:
        if prop.get("variety") in ("PanelVan","Saloon"):
            yield inset(field,round(prop["x"]),round(prop["z"]),2)[0],prop


def export(name,homes,towns,props,sites,heights,folder,*,survey=None,**masks):
    """The masks hold one bit for each metre of ground: the roads, what is soft underfoot and what is cast or laid."""
    levels=np.rint(heights*100)
    survey=survey or {}
    w,h=survey.get("width",W),survey.get("height",H)
    if levels.shape!=(h+1,w+1) or not ((levels>=-32768)&(levels<=32767)).all():
        raise ValueError(f"{name} needs a {w+1} by {h+1} grid of signed 16-bit centimetres")
    if any(mask.shape!=(h,w) for mask in masks.values()):
        raise ValueError(f"{name} masks must have one cell per square metre")
    for patch,prop in parking(levels,props):
        assert np.ptp(patch)<=1, ("Uneven parking surface",prop)
    layout={**survey,**locations(homes,towns,sites,props),
            **{key:base64.b64encode(np.packbits(mask,bitorder="little")).decode("ascii") for key,mask in masks.items()}}
    # Finish both staged files before replacing either half of the survey.
    with hud.output(folder/(name+".json")) as survey, hud.output(folder/(name+"Heights.bytes")) as samples:
        survey.write_text(json.dumps(layout,separators=(",",":")),encoding="utf8")
        samples.write_bytes(levels.astype("<i2").tobytes())
    print(name,len(props),"objects,",levels.size,"height samples")


def bake():
    if sys.argv[1:2]==["scans"]:
        return scans(Path(sys.argv[2]),*sys.argv[3:])
    if sys.argv[1:]==["wear"]:
        return wear(hud.FIELD)
    # Keep the smoke on its own stretch of the noise stream after removing the old terrain passes.
    rng=np.random.default_rng(2757)
    rng.bit_generator.advance(sum(n*n for n in (9,25,658,358,139,12,36,88,264,1670,5,12))+5*(29*107+21*63))

    n=512
    def patch(cells):
        return noise(rng,n,n,cells)
    y,x = np.mgrid[-1:1:512j,-1:1:512j]
    alpha=.91-np.hypot(x,y)+patch(5)*.27+patch(12)*.16+patch(28)*.11+patch(64)*.06
    alpha*=np.clip((.97-np.hypot(x,y))*5,0,1)
    image(255*np.sqrt(np.clip(alpha,0,1))).save(hud.FIELD/"Vapour.png")


if __name__=="__main__":
    bake()
