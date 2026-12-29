"""Losses of the four road-going excavators. Coordinates in Blender metres, bow along +Y."""
from collections import namedtuple

import numpy as np

from armour import Loss, Plate, SIDES
from roadwreck import fallen, hinge, screen


# One cab: its middle, width, floor and roof, windscreen, back wall, and where the seat stands.
Cabin = namedtuple("Cabin","x w floor roof front rear seat")
# How one machine breaks: its cabs, and the sheet metal over its engine as (middle, back, front, sill, top, half width).
Break = namedtuple("Break","cabins cover")

# Engine cover, cab, no ammunition vent. The house of the E195A and the SY155W turns on the slew ring, and both fires
# with it. On the two JCBs only the arm swings, on its post at the tail, and the driver's seat turns round to it.
LOSSES = {
    "Mole": Loss(((0,.75,1.98),(-.3,-1.6,2.15),None),limit=(1.26,5.07)),
    "RivalMole": Loss(((.45,-3.3,2.62),(-.765,-1.5,2.75),None),vent="Cab",cab=True,limit=(1.29,4.31)),
    "ChinaMole": Loss(((0,-1.2,2.3),(-.755,.35,2.35),None),vent="Cab",cab=True,limit=(1.27,3.42)),
    "FreeMole": Loss(((0,.7,1.86),(0,-.9,1.95),None),limit=(1.24,2.88)),
}
BREAKS = {
    "Mole": Break((Cabin(0,1.8,1.19,2.72,-.56,-2.69,(-.3,-1.78)),),(0,-.45,1.84,1.04,2.04,.62)),
    "RivalMole": Break((Cabin(-.765,.96,1.95,3.56,-.54,-2.38,(-.765,-1.72)),Cabin(0,2.28,1.31,3.0,4.2,2.6,None)),
                       (0,-4.24,-2.4,2.03,2.69,1.25)),
    "ChinaMole": Break((Cabin(-.755,.96,1.48,3.19,1.2,-.56,(-.755,.1)),),(0,-1.66,-.64,1.46,2.45,1.24)),
    "FreeMole": Break((Cabin(0,1.74,.98,3.02,.04,-1.94,(0,-.88)),),(0,.03,1.45,1.1,1.95,.42)),
}
ARM = ("Boom","Stick","Bucket","Lift","Reach","Curl")


def joint(tag):
    """What the last stroke can have moved. Each stays as it stood when the machine was hit."""
    head = tag.partition("_")[0]
    if head in ("Cab","Boom","Stick","Bucket"):
        return head
    return tag if tag.startswith(ARM) or tag=="Swivel_Detail" else ""


def swings(name,tag):
    """The arm, with its post on a machine whose cab stands still."""
    return tag.startswith(ARM) or not LOSSES[name].cab and joint(tag)=="Cab"


# The windscreen of the truck cab: centre, width, height, rake and where it was hit.
SCREEN = ((0,4.052,2.492),2.108,.777,13,(.62,.05,.15))


def crush(name,q,sheet=True):
    """Roofs come down over the fire and the engine cover sags to one corner. Straight in height, so that a
    long post and the short pieces bolted to it stay together."""
    x,y,z = q.T
    cabins,(cx,back,front,sill,top,half) = BREAKS[name]
    for i,c in enumerate(cabins):
        side = 1 if i else -1
        inside = (np.clip((c.w*.5+.16-abs(x-c.x))*7,0,1)*np.clip((y-c.rear+.2)*7,0,1)*
                  np.clip((c.front+.2-y)*7,0,1))
        load = np.clip((z-c.floor)/(c.roof-c.floor),0,1.1)*inside
        deep = np.clip((y-c.rear)/(c.front-c.rear),0,1)
        z -= load*(.13+.17*deep+.12*side*np.clip((x-c.x)/c.w*2,-1,1))
        x += side*.085*load
        y -= .13*load*deep
    if sheet:
        over = (np.clip((z-sill)/(top-sill),0,1.1)*np.clip((half+.06-abs(x-cx))*9,0,1)*
                np.clip((y-back+.08)*9,0,1)*np.clip((front+.08-y)*9,0,1))
        z -= over*(.07+.11*np.clip((y-back)/(front-back),0,1)+.05*np.clip((x-cx)/half,-1,1))


def damage(name,tag,obj,q,stopped):
    from wrecks import islands
    keep = np.ones(len(q),bool)
    if tag.startswith("Wheel"):
        return keep
    cabins = BREAKS[name].cabins
    if tag.endswith("Glass"):
        # A burnt cab has none left. A shot one lost the panes on the side it was hit from.
        for ids in islands(obj.data):
            x,_,_ = q[ids].mean(0)
            if not stopped or x<cabins[0].x-.4*cabins[0].w:
                keep[ids] = False
        return keep
    if swings(name,tag):
        return keep
    truck = name=="RivalMole" and not joint(tag)
    if truck:
        (_,cy,cz),w,h,*_ = SCREEN
        for ids in islands(obj.data):
            lo,hi = q[ids].min(0),q[ids].max(0)
            x,y,z = (lo+hi)*.5
            dx,dy,dz = hi-lo
            pane = tag.startswith("CabDoor") and dx<.08 and dy>.8 and .5<dz<.75
            front = abs(y-cy)<.21 and abs(z-cz)<.11 and dx>.74*w and dz>.4*h
            if front or pane and not (stopped and tag.endswith("R")):
                keep[ids] = False
        if tag=="CabDoorR" and not stopped:
            fallen(q,2.31,2.74,-31,y=-90)
            return keep
        if tag=="CabDoorL" and stopped:
            hinge(q,obj.matrix_world.translation,z=-4)
    if not stopped:
        for c in cabins:
            if not c.seat:
                continue
            # Cushions burn off the seat. deck() puts the bare frame in their place.
            for ids in islands(obj.data):
                lo,hi = q[ids].min(0),q[ids].max(0)
                x,y,z = (lo+hi)*.5
                if (abs(x-c.seat[0])<.12 and abs(y-c.seat[1]+.12)<.33 and .27<z-c.floor<1.3 and
                        np.sort(hi-lo)[1]>.17):
                    keep[ids] = False
        crush(name,q)
    # Mirrors fold in to the width of the machine.
    wide,_ = LOSSES[name].limit
    x,y,z = q.T
    x -= np.sign(x)*np.maximum(abs(x)-wide+.02,0)*.97
    np.maximum(z,0,out=z)
    return keep


def seat(p,c):
    """The bare tube frame of a burnt seat on its springs."""
    u,v = c.seat
    base = c.floor+.3
    for s in SIDES:
        a = u+s*.2
        p.tube([(a,v+.22,base),(a,v-.18,base+.01),(a+s*.01,v-.27,base+.13),(a,v-.36,base+.61),(u+s*.12,v-.39,base+.75)],.014,.07,n=6)
    for t in (.2,.07,-.06,-.19):
        p.tube([(u-.2,v+t,base),(u,v+t,base-.035),(u+.2,v+t,base)],.006,.1,n=4)
    for t in (.2,.36,.52):
        p.tube([(u-.2,v-.28-.17*t,base+t),(u,v-.31-.17*t,base+t-.02),(u+.2,v-.28-.17*t,base+t)],.006,.1,n=4)
    p.tube([(u-.12,v-.39,base+.75),(u,v-.395,base+.77),(u+.12,v-.39,base+.75)],.014,.07,n=6)


def deck(name,far,stopped):
    p = Plate("Cabin",(0,0,0),None)
    turns = LOSSES[name].cab
    if not stopped:
        for c in BREAKS[name].cabins:
            if c.seat and not far:
                seat(p,c)
            if c.seat and not turns:
                p.top,p.turning = "Swivel_Detail",range(len(p.faces))
            # Wiring hangs from the header rail of the empty windscreen.
            for u,l in ((-.31,.5),(-.12,.29),(.27,.62)):
                a,b = c.x+u*c.w,c.front-.13*(c.front-c.rear)
                p.tube([(a,b,c.roof-.1),(a+.03,b+.02,c.roof-.1-.4*l),(a-.02,b-.03,c.roof-.1-.8*l),(a+.05,b,c.roof-.1-l)],.008,.04,n=4)
            if c.seat and turns:
                p.turning = range(len(p.faces))
        q = np.asarray(p.verts)
        crush(name,q,sheet=False)
        p.verts[:] = q.tolist()
    if name=="RivalMole":
        centre,w,h,rake,hit = SCREEN
        first = len(p.verts)
        screen(p,centre,w,h,rake,hit if stopped else None,far)
        if stopped:
            p.turning = range(0)
        else:
            q = np.array(p.verts[first:])
            crush(name,q,sheet=False)
            p.verts[first:] = q.tolist()
    return p
