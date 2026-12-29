"""The land on the map: the plates of Art/plates.py in the light of a printed map, with its cliffs and roads drawn in.

    python Art/land.py PLATES               both maps, from the folder plates.py fills (WORK/out)
    python Art/land.py PLATES Foundry       one of them

Writes <Map>Land.land, a JPEG that holds the land at five sizes and a grey mask beside each, roofs above half and roads
below. Each size is painted for its own scale, so a road keeps its weight when the view pulls back. LandImporter.cs makes
one texture of it. Who holds the ground is drawn over it in the game, by Ink.shader."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, map_coordinates

import foundry
from ground import H, W, path
from plates import FIELD, MAPS, MARGIN, METRE, NORTH, WEST, heights
import red_salt

SHEET = (4096,2048)
# Pixels a metre, and how much wider than life a road is drawn there.
SIZES = [(3.2,1),(1.6,1),(.8,1.08),(.4,1.26),(.2,1.41)]
# Light and shade reach in from past the border, as far as the plates go.
PAD = 30
LUMA = np.array([.3,.59,.11],"f")
Image.MAX_IMAGE_PIXELS = None


def ease(a,b,x):
    t=np.clip((x-a)/(b-a),0,1)
    return t*t*(3-2*t)


def tone(colour):
    return np.array([int(colour[i:i+2],16) for i in (0,2,4)],"f")/255


def grey(a):
    return (a*LUMA).sum(-1,keepdims=True)


def cast(land,k,altitude,reach=46):
    """How many metres the hills to the northwest stand above the light that would reach here."""
    over=np.zeros_like(land)
    for i in range(1,int(reach*k)):
        n,part=divmod(i/np.sqrt(2),1)
        n=int(n)
        # Between four pixels, n and one more to the northwest.
        rows=land[1:len(land)-n]*(1-part)+land[:len(land)-n-1]*part
        hill=rows[:,1:rows.shape[1]-n]*(1-part)+rows[:,:rows.shape[1]-n-1]*part
        here=over[n+1:,n+1:]
        np.maximum(here,hill-land[n+1:,n+1:]-np.tan(np.radians(altitude))*i/k,out=here)
    return over


def strokes(east,south,length):
    """Pen strokes down every slope: noise drawn out along the fall of the ground."""
    noise=gaussian_filter(np.random.default_rng(7).random(east.shape).astype("f"),.8 if length>8 else .55)
    noise=(noise-noise.mean())/noise.std()
    fall=np.maximum(np.hypot(east,south),1e-5)
    east,south=east/fall,south/fall
    rows,columns=noise.shape
    total,weight=np.zeros_like(noise),np.zeros_like(noise)
    for way in (-1,1):
        y,x=np.mgrid[0:rows,0:columns].astype("f")
        for i in range(length):
            a,b=np.rint(y).astype("i4").clip(0,rows-1),np.rint(x).astype("i4").clip(0,columns-1)
            total+=noise[a,b]*(1-i/length)
            weight+=1-i/length
            y+=way*south[a,b]
            x+=way*east[a,b]
    total/=weight
    return np.clip(total/total.std(),-2.2,2.2)


def paint(name,plates,k,wide):
    """The bare land at k pixels a metre with a margin of PAD metres, and how much of a pixel is roof or a main road."""
    desert=name=="RedSalt"
    size=round((W+2*PAD)*k),round((H+2*PAD)*k)
    def plate(label,mode="L"):
        left,top=(-PAD-WEST)/METRE,(NORTH-H-PAD)/METRE
        box=left,top,left+size[0]/k/METRE,top+size[1]/k/METRE
        return np.asarray(Image.open(plates/f"{name}_{label}.png").convert(mode).resize(size,Image.Resampling.LANCZOS,box=box),dtype="f")/255
    photo,roof,tree=plate("1_land","RGB"),np.clip(plate("layer_buildings")*1.02,0,1),plate("layer_trees")
    x,z=np.meshgrid((np.arange(size[0],dtype="f")+.5)/k-PAD,H+PAD-(np.arange(size[1],dtype="f")+.5)/k)
    land=map_coordinates(heights(name),[z+MARGIN,x+MARGIN],order=3 if k>1.2 else 1,output="f")

    # The light comes from the northwest, steeper where the ground is flat than where it breaks.
    land=gaussian_filter(land,max(.6,.75*k))
    south,east=np.gradient(land)
    east,south=east*k,south*k
    slope=np.hypot(east,south)
    rolling=gaussian_filter(land,9*k)
    broken=abs(rolling-gaussian_filter(land,34*k))+gaussian_filter(abs(land-rolling),6*k)
    steep=(1.5 if desert else 2.5)*(.62+.38*ease(.5,3,broken))
    def lit(azimuth,altitude):
        a,b=np.radians(azimuth),np.radians(altitude)
        return (1+steep*(south*np.cos(a)-east*np.sin(a))/np.tan(b))/np.sqrt(1+(steep*slope)**2)
    light=.68*lit(315,38)+.2*lit(275,55)+.12*lit(5,60)
    form=np.tanh((land-gaussian_filter(land,16*k))/(5 if desert else 7))
    shadow=gaussian_filter(np.clip(cast(land,k,33 if desert else 30)/4.2,0,1)**.8,.55*k)
    rock=ease(.34,.95,slope) if desert else ease(.42,1,slope)
    hatch=strokes(east,south,max(4,int(5.5*k)))*rock

    # The photograph, evened out and warmer. The salt stays the palest ground there is, but never brighter than our light.
    lum=grey(photo)
    if desert:
        pale=ease(.60,.78,gaussian_filter(lum[...,0],2.2*k))*(1-roof)
        ground=photo*(1-.13*pale[...,None])
        ground=grey(ground)+(ground-grey(ground))*1.04
        ground=np.clip(ground,0,1)**1.18*np.array([1.045,1,.90],"f")*1.05
    else:
        # How light a piece of land is says who holds it, so fields differ in colour more than in brightness.
        # Red is the enemy's, so the woods of autumn turn olive.
        leaf=photo+(lum*np.array([1.14,1,.60],"f")-photo)*(.65*tree)[...,None]
        ground=np.clip(lum+(leaf-lum)*1.10,0,1)*(np.maximum(lum,.05)/.40)**-.45*np.array([1.06,1.01,.93],"f")*1.24
    made=np.clip(roof+tree*.6,0,1)
    bare=1-made
    # Roofs and crowns carry their own light already.
    l=np.clip(light,.36,1.58)
    l=l*(1-.75*made)+.75*made*np.clip(l,.92,1.08)
    col=ground*np.where(l>1,1+(l-1)*.80,l**1.05)[...,None]
    for a,b,tint,share in ((.98,1.35,(1.05,1,.90),1),(1,.55,(.83,.82,.92),.75)):
        col*=1+(np.array(tint,"f")-1)*(ease(a,b,light)*share*bare)[...,None]
    col*=((1+.10*form)*(1-.34*shadow*(1-.5*made))*(1+(.095 if desert else .10)*hatch*bare))[...,None]
    if k>=.9:
        # A hairline every three metres of height, every fourth one stronger.
        off=(land+1.5)%3-1.5
        line=np.clip(1.05-abs(off)*k/np.maximum(slope,.012),0,1)*(1-.6*rock)*bare
        col*=1-(line*(.085+.085*(np.rint((land-off)/3)%4==0))*(1 if desert else .75))[...,None]

    # Roads come from the survey's own curves, so none of them fades away.
    fine=max(4,int(8/k))
    def ways(lines,width):
        """How much of each pixel these lines cover. A line is a row of discs, one every 20 centimetres."""
        sheet=Image.new("L",(size[0]*fine,size[1]*fine))
        pen=ImageDraw.Draw(sheet)
        for w,p in lines:
            r=width(w)*fine/2-.5
            for a,b in (p*(1,-1)+(PAD,H+PAD))*k*fine: pen.ellipse((a-r,b-r,a+r,b+r),255)
        return np.asarray(sheet.resize(size,Image.Resampling.BOX),dtype="f")/255
    roads=[(w,path(nodes)) for w,nodes in (red_salt if desert else foundry).ROADS]
    def breadth(w): return max(1.25,w*(.80 if desert else .74)*k)*wide
    def kind(w): return (w>=4)+(w>5) if desert else (w>=5)+(w>=8)
    clear=1-roof
    beds=[ways([r for r in roads if kind(r[0])==i],breadth)*clear for i in range(3)]
    grain=np.clip(photo.mean(-1)/np.maximum(gaussian_filter(photo.mean(-1),1.6*k),.05),.8,1.2)**.6
    tones=("4a3726","d9c49c","e4d1a8","f3e4bf") if desert else ("2b2c25","b4b2a1","c6c3b0","e8e0c4")
    layers=[(ways(roads,lambda w: breadth(w)+max(1.1,.95*k))*clear*(.55 if desert else .7),tones[0])]
    layers+=[(bed*(1 if desert else .96),colour) for bed,colour in zip(beds,tones[1:])]
    for cover,colour in layers:
        col+=(tone(colour)*(grain*(1-.30*shadow))[...,None]-col)*cover[...,None]
    if desert:
        steps=[(1,path(np.add(nodes,town))) for town,nodes in red_salt.FOOTPATHS]
        col+=(tone("ecd6a6")-col)*(ways(steps,lambda w: max(.9,.62*k))*.62*clear)[...,None]

    # A house stands on the ground: shade at its foot, a short shadow, and its real roof in a clear light.
    foot=np.clip(gaussian_filter(roof,.42*k)*2.2,0,1)
    fall=np.zeros_like(roof)
    reach=int(2.6*k)
    for i in range(1,reach+1): fall=np.maximum(fall,np.roll(roof,(i,i),(0,1))*(1-.35*i/reach))
    col*=(1-np.clip(.40*gaussian_filter(fall,.30*k)+.34*foot,0,.72)*clear)[...,None]
    low,high,hue,warm=(.20,.72,.62,(1,.955,.85)) if desert else (.16,.62,.85,(.98,.965,.92))
    tiles=(.50+.46*np.clip((lum-low)/(high-low),0,1)**.85)*(1+(photo/np.maximum(lum,.04)-1)*hue)*np.array(warm,"f")
    col+=(np.clip(tiles,0,1)-col)*roof[...,None]
    return col,roof,beds[2]


def stored(name,plates,size):
    k,wide=SIZES[size]
    col,roof,road=paint(name,plates,k,wide)
    layers=np.dstack([np.clip(col,0,1),.5+.5*roof-.5*road])
    box=PAD*k,PAD*k,(PAD+W)*k,(PAD+H)*k
    shape=SHEET[0]>>size,SHEET[1]>>size
    layers=[np.asarray(Image.fromarray(layers[...,i]).resize(shape,Image.Resampling.LANCZOS,box=box)) for i in range(4)]
    return np.uint8(np.dstack(layers).clip(0,1)*255+.5)


def pack(name,level_at,folder):
    sheet=np.zeros((SHEET[1]*2+1024+512,SHEET[0],3),"u1")
    # The largest size above its mask, the next beside its own, and the last three with theirs in one row. LandImporter.cs reads them there.
    for size,(x,y,mask_x,mask_y) in enumerate([(0,0,0,2048),(0,4096,2048,4096),(0,5120,1024,5120),(2048,5120,2560,5120),(3072,5120,3328,5120)]):
        level=level_at(size)
        h,w=level.shape[:2]
        sheet[y:y+h,x:x+w]=level[...,:3]
        sheet[mask_y:mask_y+h,mask_x:mask_x+w]=level[...,3:]
        print(name,w,h,flush=True)
    Image.fromarray(sheet).save(folder/f"{name}Land.land","JPEG",quality=95,subsampling=0,optimize=True)


def bake(name,plates):
    pack(name,lambda size: stored(name,plates,size),FIELD)


if __name__=="__main__":
    for name in sys.argv[2:] or MAPS: bake(name,Path(sys.argv[1]))
