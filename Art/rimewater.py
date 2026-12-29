"""Bake Rimewater. Coordinates in metres, north up. No imported terrain or real locations."""
import math, random
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, zoom, label

import ground
from ground import W, H, SPAN, NORTH, X, Z, ease, distance
from foundry import HALF, track_map
from hud import FIELD, save
from land import pack, SHEET
from paint import image, linear

A=(95,470);B=(1185,554)
towns=[(300,395),(444,780),(640,512),(836,244),(980,629)]
a,b,c,d,e=towns
roads=[
 [(-30,506),A,(171,422),a,(381,438),(449,430),(540,512),(580,512),c,(700,512),(740,512),(831,594),(899,586),e,(1109,602),B,(1310,518)],
 [A,(196,547),(222,672),(304,765),b,(507,784),(612,784),(632,786),(704,829),(805,798),(895,702),e],
 [a,(385,322),(475,226),(576,195),(648,238),(675,240),(767,240),d,(976,259),(1058,352),(1084,477),B],
 [a,(254,493),(305,576),(374,605),(407,711),b],
 [d,(873,313),(906,419),(975,448),(1026,531),e],
 [b,(362,850),(324,1048)], [d,(918,174),(956,-24)],
 [(558,512),(520,581),(514,655),(445,724),b],[(722,512),(760,443),(766,369),(835,300),d],
 [(222,672),(117,766),(65,902)],[(1058,352),(1163,258),(1215,122)]]
rails=[(976,-5),(906,152),(845,219),(809,325),(825,443),(871,472),(921,551),(976,608),(1059,738),(1079,852),(1163,1034)]
homes=[A,B,(117,766),(1163,258)]
sites=[(374,629),(792,594),(480,752)]
# Keep the approaches tangent to each deck. The southern walk has room for two files.
decks=[(559,784,92,8),(640,512,106,13),(721,240,80,3)]
routes=[(8 if i<2 else 5,line) for i,line in enumerate(roads)]
railway=[(3.2,rails)]
name="Rimewater"


def river():
    # Survey both banks once. The game cuts the slopes and the channel from these same edges.
    z=np.arange(H+1)
    line=np.array([664,700,786,758,721,698,709,665,649,640,631,615,571,582,559,522,494,580,616])
    mid=np.interp(z,[-1,70,138,188,240,288,362,414,479,512,545,610,662,736,784,836,886,954,1025],line)-4*np.sin(z/15)
    half=22+6*np.sin(z/34)+6*np.cos(z/22)
    for x,y,length,width in decks:
        blend=ease(1-(abs(z-y)-width)/22)
        mid+=(x-mid)*blend
        half+=(min(22,length/2-18)-half)*blend
    left,right=np.round(mid-half,2),np.round(mid+half,2)
    bank=np.maximum(left[:,None]-X,X-right[:,None])
    points=[dict(x=float(edge[j]),y=j) for edge,indices in [(left,range(H+1)),(right,range(H,-1,-1))] for j in indices]
    spans=[dict(course=[dict(x=x+s*length/2,y=y) for s in (-1,1)],width=w,height=0,
                truss=w>8,spans=[round(t,2) for t in np.linspace(0,length,int(np.ceil(length/18))+1)[1:-1]])
           for x,y,length,w in decks]
    return bank,dict(water=[dict(bank=points,level=-3,depth=5,islands=[])],decks=spans)


def village(verge,bank):
    props=[]
    for i,(x,z) in enumerate(towns):
        for side in (-1,1):
            for j in range(-4,5):
                u,v=x+20*j,z+side*(28+((j+i)%3)*5)
                # Move the halt's clock and semaphore up to the inside of the rail bend.
                halt=(x,z)==d and side>0 and j==-2
                if halt: u+=10
                if any((u-sx)**2+(v-sz)**2<21**2 for sx,sz in sites): continue
                if min(verge[v,u],bank[v,u]-10)<10: continue
                building="Farm" if (j+side+i)%3 else "Lodge"
                if (x,z)==b and j%2==0: building="Hangar"
                if halt: building="SignalBox"
                radius,_=ground.house_clearance(*HALF[building])
                props.append(dict(model=building,x=u,z=v,yaw=0 if side>0 else 180,size=1,radius=radius))
    assert sum(p["model"]=="SignalBox" for p in props)==1
    assert any(p["model"]=="Hangar" for p in props)
    return props


def freight(props,verge):
    # Freight runs parallel to the siding or across the loading face of a shed.
    # Keep a drive between stacks and leave every entrance, rail and road clear.
    houses=props.copy()
    rng=random.Random(118)
    # People set these down one after the other: logs and planks side by side across the row and nearly true, the rest as it came.
    laid=dict(Logs=(90,4),Timber=(90,6),Pallet=(0,11),Stack=(0,9))
    def row(x,z,yaw,goods):
        along=math.radians(yaw)
        steps=[0]
        for _ in goods[1:]: steps.append(steps[-1]+2.25+rng.choice((0,.1,.3,1.4))+rng.uniform(0,.3))
        for shift,kind in zip(steps,goods):
            shift,aside=shift-steps[-1]/2,rng.gauss(0,.4)
            u=round(x+shift*math.cos(along)+aside*math.sin(along),2)
            v=round(z-shift*math.sin(along)+aside*math.cos(along),2)
            turn,loose=laid.get(kind,(0,35))
            if verge[round(v),round(u)]<4: continue
            if any(abs(u-p['x'])<HALF[p['model']][0]+2 and abs(v-p['z'])<HALF[p['model']][1]+2 for p in houses): continue
            if any((u-p['x'])**2+(v-p['z'])**2<2.2**2 for p in props if p['radius']<0): continue
            props.append(dict(model="Tuft",variety="Yard"+kind,x=u,z=v,yaw=round((yaw+turn+rng.gauss(0,loose))%360,1),size=1,radius=-1))
    for p in houses:
        x,z=p['x'],p['z']
        if p['model']=='Hangar':
            sign=1 if p['yaw']==0 else -1
            row(x-6,z-sign*10,0,['Logs']*4)
            row(x-6,z-sign*11.4,0,['Logs']*3)
            row(x+6,z-sign*10,0,['Timber','Timber','Cart'])
            row(x+6,z-sign*15,0,['Pallet','Timber','Timber','Drums'])
        if p['model']=='SignalBox':
            row(x,z-6,0,['Bench','Bench','Cart'])
            row(x+6,z-4,90,['Stack','Drums','Pallet','Sacks'])
    rail=ground.path(rails)
    for y in (232,258,271,284):
        x,siding,u=np.interp([y-1,y,y+1],rail[:,1],rail[:,0])
        yaw=math.degrees(math.atan2(-2,u-x))
        row(siding-7,y,yaw,['Pallet','Stack','Sacks','Cart'])
        row(siding-10,y,yaw,['Drums','Pallet','Stack'])
    assert any(p.get('variety')=='YardStack' for p in props)
    assert all(verge[round(p['z']),round(p['x'])]>=4 for p in props if p['radius']<0)


def bake():
    bank,stream=river()
    verge=distance(routes+railway)
    street=ground.road_cells(routes)
    props=village(verge,bank)
    freight(props,verge)
    def noise(k):
        return zoom(np.random.default_rng(k).normal(size=(k,k)),(W+1)/k).astype('f')[:H+1]
    v,u,n,q=map(noise,(128,48,17,8))
    plaza=np.ones_like(bank)*1e4
    for x,z in towns+homes:
        plaza=np.minimum(plaza,np.hypot((X-x)/(105 if (x,z) in towns else 70),(Z-z)/70))
    flat=np.minimum.reduce([verge-11,70*(plaza-1),bank-16]+[np.hypot(X-x,Z-z)-12 for x,z in sites])
    hills=16*np.maximum(0,.34+.62*q+.47*n+.25*u+.05*v)
    h=gaussian_filter(hills,5)*ease(flat/34)
    # Open rides and clearings, with gaps in the canopy rather than a regular plantation.
    woods=(q*.37+n*.6+u*.43+.14*v+.23>0)&(bank>10)&(plaza+.035*v+.105*u>1)&(verge>10)
    for x,z in sites: woods[(X-x)**2+(Z-z)**2<16**2]=False
    rng=random.Random(303)
    occupied=np.zeros_like(woods)
    stand=[]
    for _ in range(18000):
        x,z=rng.randrange(4,W-4),rng.randrange(4,H-4)
        if not woods[z,x] or occupied[z,x]: continue
        occupied[z-1:z+2,x-1:x+2]=True
        stand.append(dict(model=ground.shape(rng,"Fir"),x=x,z=z,yaw=rng.randrange(360),
                          size=round(rng.uniform(.82,1.14),2),radius=0))
    # Keep the same stand. Move crowded trunks into the nearest opening wide
    # enough for both crowns. Radii include the outermost winter sprays on all LODs.
    radii=(3.02,3.32,2.90,2.57)
    room=np.full_like(h,np.inf)
    occupied.fill(False)
    for p in stand:
        x,z=p['x'],p['z']
        r=radii[int(p['model'][-1])]*p['size']
        if room[z,x]<r:
            for reach in (8,16,32):
                near=np.s_[max(4,z-reach):min(H-4,z+reach+1),max(4,x-reach):min(W-4,x+reach+1)]
                dz,dx=np.nonzero(woods[near] & (room[near]>=r))
                if len(dx):
                    dx+=near[1].start
                    dz+=near[0].start
                    j=np.argmin((dx-x)**2+(dz-z)**2)
                    p['x']=x=int(dx[j])
                    p['z']=z=int(dz[j])
                    break
        assert room[z,x]>=r
        near=np.s_[max(0,z-8):z+9,max(0,x-8):x+9]
        room[near]=np.minimum(room[near],np.hypot(X[:,near[1]]-x,Z[near[0],:]-z)-r)
        occupied[z-1:z+2,x-1:x+2]=True
    props.extend(stand)
    # Every flag and starting yard has a route by land or bridge. No wading across the ice.
    clear=bank[:-1,:-1]>0
    for x,z,length,width in decks: clear[z-1:z+1,x-length//2:x+length//2]=True
    groups,_=label(clear)
    assert len({groups[z,x] for x,z in towns+homes})==1 and groups[c[1],c[0]]
    assert all(h[p['z'],p['x']]==0 for p in props if p["radius"]>0)
    ground.export(name,homes,towns,props,sites,h,FIELD,survey=dict(river=stream),
                  roads=street,soft=np.zeros_like(street),paved=street)
    ground.far_cover(props,name+"Canopy.png",FIELD)
    save(image(255*ground.street_map(routes,[a,b,d,e])),FIELD/(name+"Streets.png"))
    save(image(255*ground.tyre_marks(routes,(W,H))+.5),FIELD/(name+"Traffic.png"))
    save(track_map(np.full((SPAN//2,SPAN//2,3),.5),[rails]),FIELD/(name+"Tracks.png"))
    cover=gaussian_filter(occupied.astype('f'),3)
    snow=np.array([227,235,240])+((4*u+2*v-170*cover)[:,:,None])
    snow[:-1,:-1][street]=[112,111,106]
    def extend(data):
        return np.pad(data[:-1,:-1][::-1],((NORTH-H,NORTH-H),(32,32))+(data.ndim-2)*((0,0),),mode='edge')
    atlas=image(extend(snow))
    paving=image(255*extend(np.pad(street.astype('f'),((0,1),(0,1)))))
    atlas.putalpha(paving)
    save(atlas,FIELD/(name+"Ground.png"))
    save(paving,FIELD/(name+"Cover.png"))
    def hills_out(x,z,past):
        ridge=ground.rolling(np.random.default_rng(70),x,z)
        return 20+18*ridge(6)+8*ridge(25)
    def country(alt,slope,basin,past,lane,rail,patch):
        return np.array([227,235,240])+(6*patch(97)-25*slope-105*ease(lane+1))[...,None]
    ground.beyond(name,h,hills_out,country,routes,railway,homes,FIELD)
    # The map roof and road channels feed the same control overlay as the other districts.
    # Ink stores the roof and road masks in alpha. Resize them separately so roads at
    # zero alpha keep their colour and do not bleed into the forest in the small maps.
    crown=1-np.exp(-55*gaussian_filter(occupied.astype('f'),2.6))
    canopy=np.array([71,94,94])+np.clip(14*v+7*u,-22,24)[...,None]
    chart=snow+(canopy-snow)*crown[...,None]
    chart+=(np.gradient(h,axis=0)-np.gradient(h,axis=1))[...,None]*28
    chart[bank<0]=[53,63,70]
    chart[(bank<0)&(bank+2*v>-6)]=[165,177,184]
    chart[distance(railway)<1.5]=[97,85,71]
    chart[:-1,:-1][street]=[151,128,104]
    paper=image(chart[:-1,:-1][::-1])
    mask=image(128*(~street)[::-1])
    ink,roof=ImageDraw.Draw(paper),ImageDraw.Draw(mask)
    for p in props:
        if p['radius']<=0: continue
        x,z=p['x'],H-p['z']
        a1,a2=HALF[p['model']]
        box=(x-a1,z-a2,x+a1,z+a2)
        ink.rectangle(box,(110,81,72))
        ink.line((x-a1,z,x+a1,z),(206,185,163))
        roof.rectangle(box,255)
    def survey(i):
        shape=tuple(n>>i for n in SHEET)
        return np.dstack([layer.resize(shape,Image.Resampling.LANCZOS) for layer in (paper,mask)])
    pack(name,survey,FIELD)
    light=linear(snow[:-1,:-1].clip(0,255)/255)
    mean=light.mean((0,1))
    print("Land",np.median(light@[.2126,.7152,.0722]),mean/(mean@[.2126,.7152,.0722]))


if __name__=="__main__":
    bake()
