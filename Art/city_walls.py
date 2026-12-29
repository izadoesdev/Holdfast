# The surfaces of Fallujah's houses, drawn from numbers alone. A colour sheet and a relief sheet of 8 x 2 tiles each.
#   python3 Art/city_walls.py <tiles folder> : CityColour.png (linear, half brightness) and CityRelief.png (slope x, y, hollow, open)
# The tiles come from city_tiles.py: a square of so many metres each, in the order of City.shader.
import os,sys
import numpy as np
from PIL import Image

HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,"..","Assets","Resources","Field")
# Name, metres across and up, and how deep the relief is from its lowest to its highest place, in metres.
LAYERS=[("Brick",2,2.04,.012),("Block",3.2,3.2,.012),("Plaster",4,4,.008),("Stone",3.6,3.6,.005),("Concrete",2,2,.006),
        ("Roof",4,4,.01),("Shutter",2,2,.02),("Sheet",2,2.1,.015),("Zinc",1.5,1.5,.004),("Plastic",2,2,0),("Cloth",1,1,0),
        ("Inside",4,4,.002),("Bars",1.1,1.1,0),("Lattice",.9,.9,0),("Rubble",4,4,.09),("Plain",1,1,0)]

def rubble(n):
    """Broken brick and mortar with dust between: the pieces of a wall that fell, from half a brick down to a pebble."""
    rng=np.random.default_rng(7)
    base=np.asarray(Image.fromarray(rng.random((24,24)).astype(np.float32)).resize((n,n),Image.BICUBIC))
    base=(base+np.roll(base,n//2,0)+np.roll(base,n//2,1))/3
    height=.05+.10*base.astype(np.float32)
    colour=np.full((n,n,3),(.44,.405,.34),np.float32)
    kinds=np.array([(.37,.32,.25),(.43,.39,.32),(.37,.36,.335),(.35,.28,.21),(.47,.44,.385)],np.float32)
    # Large pieces last, so they lie on top. Each is what a few straight breaks left over.
    for count,size in ((9000,.004),(3800,.0075),(1100,.014),(260,.024)):
        for _ in range(count):
            cx,cy=rng.random(2); long=size*(.7+.6*rng.random())
            r=int(np.ceil(1.6*long*n)); ix,iy=int(cx*n),int(cy*n)
            rows=np.arange(iy-r,iy+r+1); cols=np.arange(ix-r,ix+r+1)
            dy,dx=np.meshgrid(rows/n-cy,cols/n-cx,indexing="ij")
            breaks=rng.integers(4,7); turn=rng.random()*2*np.pi
            edge=np.full(dx.shape,-9,np.float32)
            for k in range(breaks):
                way=turn+2*np.pi*(k+.35*(rng.random()-.5))/breaks
                edge=np.maximum(edge,(dx*np.cos(way)+dy*np.sin(way))/(long*(.6+.45*rng.random())))
            lean=(rng.random(2)-.5)*1.1
            at=np.ix_(rows%n,cols%n); h=height[at]
            top=h[r,r]+long*8*(.5+.5*rng.random())+(dx*lean[0]+dy*lean[1])*8-np.clip((edge-.86)/.14,0,1)*long*2.5
            over=(edge<1)&(top>h)
            height[at]=np.where(over,top,h)
            tone=kinds[rng.integers(len(kinds))]*(.86+.28*rng.random())
            colour[at]=np.where(over[...,None],tone,colour[at])
    colour*=(.93+.14*rng.random((n,n)).astype(np.float32))[...,None]
    height=np.clip((height-height.min())/(np.percentile(height,99.7)-height.min()),0,1)
    # Dust lies in the hollows and thinly on everything, and little light gets down between the pieces.
    around=np.zeros_like(height)
    for dx,dy in ((-1,0),(1,0),(0,-1),(0,1),(-1,-1),(1,1),(-1,1),(1,-1)):
        for far in (n//256,n//96): around+=np.roll(height,(dy*far,dx*far),(0,1))/16
    dust=np.clip(.75-1.6*height,.22,.8)[...,None]
    colour=colour*(1-dust)+np.array((.45,.415,.345),np.float32)*dust
    colour*=np.clip(1-2.6*(around-height),.45,1.12)[...,None]
    return colour/colour.mean()*.5,height

def mottle(n):
    """Even noise of eight units to a side, half of them light. City.shader takes its stains and drifts from it."""
    rng=np.random.default_rng(23)
    total=np.zeros((n,n),np.float32)
    for k,share in enumerate((.60,.27,.13)):
        side=8*2**k
        grid=np.pad(rng.random((side,side)).astype(np.float32),2,mode="wrap")
        whole=n//side
        total+=share*np.asarray(Image.fromarray(grid).resize((n+4*whole,)*2,Image.BICUBIC))[2*whole:-2*whole,2*whole:-2*whole]
    return np.clip(.5+(total-total.mean())*.17/total.std(),0,1)

def slopes(height,wide,tall,deep):
    """The steepness of the surface to either side, which a normal map holds."""
    n=height.shape[0]
    dx=(np.roll(height,-1,1)-np.roll(height,1,1))*deep*n/(2*wide)
    dy=(np.roll(height,1,0)-np.roll(height,-1,0))*deep*n/(2*tall)  # Rows run down, metres run up.
    long=np.sqrt(1+dx*dx+dy*dy)
    return -dx/long,-dy/long

def shrink(a,n):
    k=a.shape[0]//n
    return a.reshape(n,k,n,k,-1).mean((1,3)).squeeze()

def main(tiles):
    fine,coarse=1024,512
    colour=np.zeros((2*fine,8*fine,3),np.uint8); relief=np.zeros((2*coarse,8*coarse,4),np.uint8)
    for i,(name,wide,tall,deep) in enumerate(LAYERS):
        read=lambda kind,mode: np.asarray(Image.open(os.path.join(tiles,name+kind+".png")).convert(mode),np.float32)/255
        flat=np.full((2*fine,2*fine,3),.5,np.float32)
        height=np.ones((2*fine,2*fine),np.float32); opening=np.ones((2*fine,2*fine),np.float32)
        if name=="Rubble": flat,height=rubble(2*fine)
        elif name in("Bars","Lattice"):
            hole=Image.open(os.path.join(tiles,name+"_a.png")).convert("L").resize((2*fine,2*fine),Image.BICUBIC)
            opening=np.asarray(hole,np.float32)/255
        elif name=="Plain": height=mottle(2*fine)
        else: flat=read("","RGB"); height=read("_h","L")
        y,x=divmod(i,8)
        colour[y*fine:(y+1)*fine,x*fine:(x+1)*fine]=np.clip(shrink(flat,fine)*255+.5,0,255)
        sx,sy=slopes(height,wide,tall,deep)
        # A hollow sees less of the sky than what stands out round it.
        span=np.percentile(height,95)-np.percentile(height,2)
        hollow=np.clip((height-np.percentile(height,2))/max(span,1e-3),0,1) if deep else height
        sheet=np.stack([sx*.5+.5,sy*.5+.5,hollow,opening],-1)
        relief[y*coarse:(y+1)*coarse,x*coarse:(x+1)*coarse]=np.clip(shrink(sheet,coarse)*255+.5,0,255)
    Image.fromarray(colour).save(os.path.join(OUT,"CityColour.png"),optimize=True)
    Image.fromarray(relief,"RGBA").save(os.path.join(OUT,"CityRelief.png"),optimize=True)

main(sys.argv[1])
