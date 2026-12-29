"""Road vehicle losses, in the Blender frame of the painted masters."""
from math import atan2, cos, radians, sin, tau

import numpy as np

import csk181, hzj79, maxxpro, spg9, type63, typhoon
from armour import Loss, Plate
from mesh import blender, rotation


# The first fire is the fuel in the load or fighting compartment, the second the cab or the engine.
# The leaf that falls comes out of the live assembly, with its own paint, hinges, handles and upholstery.
LOSSES = {
    "Hauler": Loss(((-.4,-1.02,1.72),(.43,3.83,2.04),None),
        pane=((0,4.223,2.299),2.03,.849,20,(-.51,-.038,.158)),
        fallen=("CabDoorR",2.41,3.28,23),bed=(1.787,-4.303,1.374,6,-1,31)),
    "RivalHauler": Loss(((.23,-2.46,1.79),(-.34,3.24,2.11),None),
        pane=((.467,2.899,2.298),.888,.59,13,(.07,.092,.107)),
        fallen=("Gate",-.52,-5.29,-12),bed=(.976,-4.64,1.5,5,1,0)),
    "ChinaHauler": Loss(((.29,-.55,1.61),(-.42,3.04,1.99),None),
        pane=((0,3.39,2.242),2.04,.811,19,(.32,.126,.167)),
        fallen=("SideDoorL",-2.14,1.54,41),bed=(.63,-3.589,1.36,5,-1,97)),
    "FreeHauler": Loss(((-.17,-1.91,1.87),(.41,3.73,2.24),None),
        pane=((0,4.052,2.492),2.108,.777,13,(-.74,-.114,.139)),
        fallen=("CabDoorL",-2.37,3.14,-33),bed=(1.878,-4.17,1.515,6,1,43)),
    "AFV": Loss(((-.42,-2.04,3.05),(.28,2.16,2.09),None),mount=(maxxpro.PIVOT,maxxpro.GUN,-28,-33),
        pane=((-.475,1.409,2.579),.934,.856,33,(.16,.014,.12)),
        fallen=("Gate",.45,-4.17,16)),
    "RivalAFV": Loss(((.11,-1.46,2.87),(-.48,1.52,2.33),None),mount=(typhoon.PIVOT,typhoon.GUN,51,-23),
        pane=((.501,1.501,2.37),.986,.523,26,(-.185,-.071,.091)),
        fallen=("Gate",-.68,-3.87,-27)),
    "ChinaAFV": Loss(((0,.23,2.16),(.26,2.09,1.46),None),mount=(csk181.PIVOT,csk181.GUN,-46,-19),
        pane=((-.5,1.22,1.795),.965,.559,24.5,(-.07,.086,.108)),
        fallen=("DoorL",.44,-3.83,-21)),
    "FreeWarden": Loss(((-.21,-1.15,1.01),(-.16,.57,1.44),None),mount=(hzj79.RING,hzj79.GUN,49,-51),
        pane=((0,.708,1.582),1.478,.722,31,(.36,.031,.144)),
        fallen=("CabDoorL",-1.83,-.16,-24),pickup=True),
    "FreeSPG9": Loss(((.26,-1.82,1.19),(.33,1.49,1.25),None),mount=(spg9.PAN,spg9.PIVOT,-28,-37),
        pane=((0,.708,1.582),1.478,.722,31,(-.48,.107,.098)),
        fallen=("CabDoorR",1.86,.21,43),pickup=True),
    "FreeBranik": Loss(((-.12,-1.84,1.43),(.31,.13,1.41),None),mount=(type63.PAN,type63.PIVOT,23,29),roll=-17,
        pane=((0,.708,1.582),1.478,.722,31,(-.19,-.063,.178)),
        fallen=("Gate",.46,-3.22,22),pickup=True),
    "Ambulance": Loss(((.15,-1.66,1.8),(.36,1.76,1.32),None),
        pane=((.464,1.225,1.679),.921,.558,11,(-.094,.036,.126)),
        fallen=("CabDoorL",-1.86,.99,18),bay=(-.53,-2.43,1.024,2.344)),
    "RivalAmbulance": Loss(((-.37,-.98,1.36),(.13,1.61,1.42),None),
        pane=((0,1.803,1.59),1.634,.551,25,(.544,-.075,.114)),
        fallen=("SideDoorR",1.91,-.15,34),bay=(.07,-1.945,.836,1.855)),
    "ChinaAmbulance": Loss(((.34,-1.94,2.19),(-.5,1.83,1.61),None),
        pane=((.5,1.8965,1.795),.965,.559,24.5,(.153,-.016,.102)),
        fallen=("DoorL",-.92,-4.51,12),bay=(-.88,-3.397,.783,2.737)),
    "FreeAmbulance": Loss(((-.39,-1.28,1.12),(.45,2.04,1.43),None),
        pane=((0,2.232,1.571),1.672,1.029,41.5,(-.34,.202,.169)),crown=.132,
        fallen=("Gate",-.27,-3.84,-16),bay=(.48,-2.489,.85,1.957)),
    "FreeFieldBus": Loss(((-.34,-2.17,1.64),(.36,-4.07,2.01),None),
        pane=((0,4.469,1.719),2.43,1.082,7,(.59,.155,.208)),crown=.216,
        bay=(-.16,-2.713,1.19,2.558)),
}


def hinge(q,pin,**angles):
    pin = np.asarray(pin)
    q[:] = pin+(q-pin)@np.asarray(rotation(**angles)).T


def fallen(q,east,north,yaw,**tilt):
    """Lay a whole leaf down, bearing on the thickest fitting."""
    q[:] = q@np.asarray(rotation(z=yaw,**tilt)).T
    q[:,:2] += (east,north)-(q[:,:2].min(0)+q[:,:2].max(0))*.5
    q[:,2] -= q[:,2].min()
    q[:,2] *= min(1,.35/max(.01,q[:,2].max()))
    q[:,2] += .006


def screen(p,center,width,height,rake,hit,far,crown=0):
    """Glazing held at the edges, with a through hole and fractured laminate."""
    w,h = width*.5,height*.5
    a = radians(rake)

    def at(x,v,depth=0):
        return (center[0]+x,center[1]-v*sin(a)-crown*(x/w)**2+depth,center[2]+v*cos(a))

    perimeter = [(w,h),(w,-h),(-w,-h),(-w,h),(w,h)]
    frame = []
    for (x,z),(u,v) in zip(perimeter,perimeter[1:]):
        frame.append(at(x,z))
        if crown and x!=u:
            frame.extend(at(x+(u-x)*i/8,z) for i in range(1,8))
    p.tube(frame+frame[:1],.026 if width<1.1 else .017,.042,n=5)
    if hit is None:
        return
    x,z,r = hit
    assert abs(x)+r<w and abs(z)+r<h
    # Include the corner rays exactly, so the replacement reaches its seal.
    angles = sorted({atan2(v-z,u-x) for u,v in perimeter} |
                    set(np.linspace(-tau/2,tau/2,16 if far else 36,endpoint=False)),reverse=True)
    n = len(angles)
    start = len(p.verts)
    for a1 in angles:
        u,v = cos(a1),sin(a1)
        edge = min((w-x*np.sign(u))/max(abs(u),1e-8),(h-z*np.sign(v))/max(abs(v),1e-8))
        d = r*(1+.18*sin(a1*7+z*16)+.12*cos(a1*13+x*11))
        p.verts.extend(at(x+u*t,z+v*t,b) for t,b in
                       ((edge,0),(d+.023,.002),(d,-.007),(d*.93,-.029)))
    for i in range(n):
        j,k = start+i*4,start+((i+1)%n)*4
        for l,tone in enumerate((.014,.115+.063*sin(i*19+x),.043)):
            p.face((j+l,k+l,k+l+1,j+l+1),tone)
        if not far and i%4==2:
            a1,b1 = np.array(p.verts[j]),np.array(p.verts[j+1])
            p.tube([b1,b1+.13*(a1-b1)+(.012,.009,.006),
                    b1+(.25+.12*sin(i*13))*(a1-b1)+(0,.005,0)],.003,.205,n=4)


def cab(name,q):
    """The hot corner of the roof drops with its doors, posts and glazing."""
    if name.endswith("AFV"):
        return
    loss = LOSSES[name]
    (cx,cy,cz),_,_,_,(hx,_,_) = loss.pane
    x,y,z = q.T
    side = np.sign(cx+hx)
    load = np.clip(.55+.5*x*side,.12,1)*np.clip(y-cy+(1.35 if loss.bay else 2.23),0,1)
    z -= .46*np.maximum(0,z-cz+.19)*load
    x -= side*.093*np.maximum(0,z-cz+.17)*load


def shell(name,tag,obj,q,keep,stopped):
    from wrecks import islands
    loss = LOSSES[name]
    (cx,cy,cz),w,h,rake,_ = loss.pane
    for ids in islands(obj.data):
        group = q[ids]
        lo,hi = group.min(0),group.max(0)
        x,y,z = (lo+hi)*.5
        dx,dy,dz = hi-lo
        if abs(y-cy)<.21 and abs(z-cz)<.11 and abs(abs(x)-abs(cx))<.09 and dx>.74*w and dz>.4*h:
            if not stopped or abs(x-cx)<.09:
                keep[ids] = False
        elif abs(y-cy)<.29 and dx>1.45 and dy<.94 and lo[2]<cz<hi[2] and hi[2]>cz+.17:
            # Several armoured cabs have a single solid sloping wall behind both panes.
            sill = cz-.5*h*cos(radians(rake))
            q[ids,2] = group[:,2]-.96*np.maximum(group[:,2]-sill,0)
        if name=="AFV" and tag=="Detail" and -.78<x<0 and -2.69<y<-1.39 and z>3.04:
            hinge(group,(-.814,-2.047,3.07),y=-69 if stopped else -104)
            q[ids] = group
        if stopped:
            if tag=="Glass" and name=="FreeFieldBus" and x>1.1 and y>1.7:
                keep[ids] = False
            continue
        if loss.bay:
            cut,tail,width,roof = loss.bay
            if dx>width*1.75 and dy>2.4 and lo[2]>=roof-.052 and tag!="Detail":
                # The retained crown still meets the windscreen header.
                q[ids,1] = hi[1]-(hi[1]-group[:,1])*(hi[1]-cut)/dy
            elif name=="ChinaAmbulance" and tag=="Detail" and abs(x)<.62 and -2.3<y<-.86 and z>2.78:
                # The central hatch is pinned to the left roof rail.
                hinge(group,(-.574,-1.58,2.839),y=-81)
                q[ids] = group
            elif tag=="Detail":
                # Clear the interior lining and overhead lamps too. Keep the
                # original litter rails, wheel boxes and seat frames underneath.
                if z>roof-.11 and (y<cut+.12 or dy>1.7):
                    keep[ids] = False
                elif tail<y<cut+.18 and abs(x)<width+.045:
                    if name=="Ambulance" and dx>.42 and dy>1.8 and z>1:
                        keep[ids] = False
                    elif name=="ChinaAmbulance" and dx>.32 and dy>.8 and 1.42<z<1.66:
                        keep[ids] = False
                    elif name in ("RivalAmbulance","FreeAmbulance") and dx>.35 and .91<z<1.14:
                        # The UAZ wheel boxes keep their horizontal steel covers.
                        keep[ids] = name=="RivalAmbulance" and dz<.03 and .55<dy<.67 and z<.98
        elif name=="RivalAFV" and z>3.05 and y<-2.8:
            keep[ids] = False


def cargo(name,tag,q,stopped):
    first,last,floor,_,s,_ = LOSSES[name].bed
    x,y,z = q.T
    t = np.clip((first-y)/(first-last),0,1)
    if tag in ("Canopy","Bow_Detail"):
        # Half drawn on a stopped truck, the sheet is gone on burnt ones.
        y += (first-y)*(.48+.14*s*x+.1*np.sin(4*t))
        z -= np.maximum(z-floor-.6,0)*(.09+.39*t*t)*np.clip(.6-s*x*.45,0,1)
    elif tag=="Freight":
        z[:] = floor+(z-floor)*(.52 if stopped else .33+.12*s*x+.09*np.sin(11*t))
        if not stopped:
            x *= .77
            x += .14*s*np.sin(10*t)
            y += .171*x*np.sin(13*t)
    elif not stopped:
        # Fold a drop side into the bed. Keep the catches on the same fold.
        kink = np.maximum(z-floor,0)*np.clip(2.3*(s*x-.62),0,1)*np.clip((first-y)*2,0,1)
        x -= s*kink*(.53+.34*np.sin(11*t))
        z -= kink*(.44+.13*np.cos(8*t))


def mount_angles(loss,stopped):
    _,_,yaw,dip = loss.mount
    if stopped:
        return yaw*.45,0,dip*.48
    return yaw,loss.roll,dip


def mount(name,loss,tag,obj,q,stopped):
    from wrecks import islands
    ring,gun,_,_ = loss.mount
    yaw,roll,dip = mount_angles(loss,stopped)
    ring,gun = blender(ring),blender(gun)
    if name=="FreeBranik" and tag=="Emitter" and not stopped:
        # A cooked-off pair of upper tubes took their bands with them.
        for ids in islands(obj.data):
            group = q[ids]
            x,_,z = group.mean(0)
            if x<0 and z>1.8:
                offset = .068 if x>-.136 else .204
                hinge(group,(-offset,-1.946,1.876),z=27 if offset<.1 else -19)
                q[ids] = group+(-1.73 if offset<.1 else 1.85,-1.44,-1.804)
            else:
                hinge(group,gun,x=dip)
                hinge(group,ring,z=yaw,y=roll)
                q[ids] = group
    else:
        if tag in ("Cradle","Emitter","Sight"):
            hinge(q,gun,x=dip)
        hinge(q,ring,z=yaw,y=roll)


def opening(name,tag,pin,q,stopped):
    s = -1 if tag.endswith("L") else 1
    if name=="FreeFieldBus":
        if tag=="Mast":
            hinge(q,pin,x=-76 if stopped else -98,z=9 if stopped else 30)
        elif "Door" in tag:
            # Front leaves swing into the well. Rear leaves open outwards.
            angle = 37 if tag.startswith("Side") else (56 if stopped else 77)
            hinge(q,pin,z=-s*angle)
    elif tag.startswith("CabDoor"):
        side = 1 if name in ("FreeHauler","RivalAFV","FreeSPG9","ChinaAmbulance") else -1
        if s==side:
            angle = 23 if name in ("RivalHauler","ChinaAFV","RivalAFV") else 13
            hinge(q,pin,z=s*angle)
    elif tag.startswith("SideDoor") and not stopped:
        hinge(q,pin,z=s*(11 if name.endswith("Ambulance") else 19))
    elif tag=="Slider":
        q += (.111,-.93 if stopped else -1.29,0)
    elif tag.startswith("Door") and name.endswith("Ambulance"):
        angle = 6 if name=="ChinaAmbulance" else (76 if s<0 else 39)
        hinge(q,pin,z=s*angle*(.71 if stopped else 1))
    elif tag=="Hatch0":
        hinge(q,pin,x=73 if stopped else 107)
    elif tag=="Gate" and (bed:=LOSSES[name].bed):
        *_,tilt = bed
        hinge(q,pin,x=tilt*(.64 if stopped else 1))
    elif tag=="Gate" and name=="FreeAmbulance":
        hinge(q,pin,x=-31)


def damage(name,tag,obj,q,stopped):
    from wrecks import islands
    loss = LOSSES[name]
    keep = np.ones(len(q),bool)
    if tag.startswith("Wheel"):
        return keep
    if tag.startswith(("Turret","Cradle","Emitter","Sight")):
        mount(name,loss,tag,obj,q,stopped)
        return keep
    if not stopped and tag in ("Glass","Canopy","Bow_Detail"):
        return ~keep
    if not stopped and loss.fallen and tag==loss.fallen[0]:
        _,u,v,yaw = loss.fallen
        if tag.startswith(("CabDoor","SideDoor")):
            fallen(q,u,v,yaw,y=90 if tag.endswith("L") else -90)
        else:
            fallen(q,u,v,yaw,x=-90)
        return keep
    if tag in (name,"Detail","Glass"):
        shell(name,tag,obj,q,keep,stopped)
    else:
        opening(name,tag,obj.matrix_world.translation,q,stopped)
    if loss.bed:
        cargo(name,tag,q,stopped)
    if not stopped:
        cab(name,q)
    x,y,z = q.T
    if loss.pickup:
        # Shear off the mirrors. The HZJ79 barely fills its lane.
        if tag.startswith("CabDoor"):
            for ids in islands(obj.data):
                if np.max(abs(x[ids]))>.929 and y[ids].mean()>.42:
                    keep[ids] = False
        if not stopped:
            fold = np.clip((-y-.41)*.86,0,1)*np.clip((x-.53)*3.1,0,1)*np.maximum(z-.74,0)
            x -= .65*fold
            z -= .37*fold
        x -= np.sign(x)*np.maximum(abs(x)-.875,0)*.92
        y += np.maximum(-y-2.79,0)*.2
    elif name.endswith("Ambulance"):
        # The CTL shares the CSK cab, but the outer wing mirrors are wider
        # than the ambulance body and must fold against it.
        x -= np.sign(x)*np.maximum(abs(x)-1.148,0)*.93
        y -= np.maximum(y-3.6,0)*.19
    elif loss.bed:
        x -= np.sign(x)*np.maximum(abs(x)-1.39,0)*.81
        y -= np.sign(y)*np.maximum(abs(y)-4.72,0)*.1
    elif name.endswith("AFV"):
        # Bumper irons, boarding ladder and spare wheel take up the overhang.
        y -= np.sign(y)*np.maximum(abs(y)-3.01,0)*.51
        x -= np.sign(x)*np.maximum(abs(x)-1.54,0)*.78
    elif name=="FreeFieldBus":
        y -= np.sign(y)*np.maximum(abs(y)-4.54,0)*.14
        x -= np.sign(x)*np.maximum(abs(x)-1.51,0)*.6
        if not stopped and "Door" in tag:
            for ids in islands(obj.data):
                if np.ptp(z[ids])>1.7 and np.hypot(np.ptp(x[ids]),np.ptp(y[ids]))>.3:
                    keep[ids] = False
    return keep


def bows(p,name,far,stopped):
    first,last,floor,count,s,_ = LOSSES[name].bed
    # Sockets along the drop sides, scorched steel arches over the pallets.
    # The remaining bows on a half-drawn sheet are under the canvas.
    for i,y in enumerate(np.linspace(first,last,count+1)):
        if stopped and i<count-1:
            continue
        fall = .67+.26*sin(4*i+first) if not stopped else .47
        h = floor+1.65-fall
        skew = .45*sin(i*5+last)
        path = [(-s*1.16,y,floor+.42),(-s*1.17,y,h-.15),(-s*.96,y+skew*.24,h+.06),
                (-s*.38,y+skew*.6,h+.18),(.47*s,y+skew,h-.07),(s*1.04,y+skew*.31,h-.15),
                (1.15*s,y,floor+.29)]
        path = [(x,max(last,v),z) for x,v,z in path]
        if i%3==1 and not stopped:
            path = path[:4]+[(s*.14,y+.19,floor+.39)]
        p.tube(path,.026,.062,n=5 if far else 8)
        if not far:
            for x,v,z in (path[0],path[-1]):
                p.pipe((x,v,z-.1),(x,v,z+.043),.041,.035,n=6)
    if not stopped:
        # A steel pallet band has pulled loose across the split corner.
        p.tube([(-s*.95,first-.81,floor),(-s*.82,first-.72,floor+.47),
                (s*.14,first-1.23,floor+.62),(s*.98,first-1.08,floor+.51),
                (s*1.29,first-1.17,floor+.12),(s*1.25,first-1.32,floor-.55)],.017,.11,n=4)


def ward(p,name,far):
    cut,tail,w,h = LOSSES[name].bay
    if name=="FreeFieldBus":
        # Relay foot and engine roof survived at the back of the bus.
        p.block((0,-3.56,2.642),(2.409,1.723,.208),.043,.074)
    # Follow the original cant rails and fold the released skin back over the bow.
    for s in (-1,1):
        p.bar((s*w,cut+.11,h),(s*w,tail-.02,h),.067,.053,.051)
    p.bar((-w,tail,h),(w,tail,h),.081,.081,.055)
    if name=="ChinaAmbulance":
        for s in (-1,1):
            p.bar((s*.575,cut,2.793),(s*.575,tail,2.793),.069,.082,.068)
        p.bar((-.781,-2.32,h),(.781,-2.32,h),.077,.083,.045)
        return
    count = {"Ambulance":2,"RivalAmbulance":3,"FreeAmbulance":4,"FreeFieldBus":5}[name]
    for y in np.linspace(cut-.41,tail+.23,count):
        sag = .12+.21*cos(8*y+h)
        p.tube([(-w,y,h),(-w*.64,y-.086,h+.149),(w*.071,y+.127,h+sag),
                (.57*w,y+.107,h-.076),(w,y,h)],.026,.083,n=5)
    # Keep torn folds connected, with an underside so the edges read from either side.
    start = len(p.verts)
    for i in range(15):
        x = w*(i/7-1)
        arch = (.31 if name=="FreeAmbulance" else .18)*(1-(x/w)**2)
        t = .14*sin(4*x+tail)+.063*cos(11*x-h)
        for v,z in ((cut+.177,h+arch),(cut-.044,h+arch+t),(cut-.232+t,h+arch+1.5*t)):
            p.verts.append((x,v,z))
        if i:
            k = start+i*3
            for j in (k,k+1):
                ids = (j-3,j-2,j+1,j)
                p.face(ids,.047+.017*sin(i*4))
                p.face(ids[::-1],.018)
    if not far:
        p.tube([(-w,cut+.19,h),(-w*.73,cut-.38,h-.09),(-w*.62,cut-.42,h-.61),
                (-w*.76,cut-.56,h-.85),(-w*.66,cut-.61,h-.79)],.014,.023)


def deck(name,far,stopped):
    p = Plate("Cab",(0,0,0),None)
    loss = LOSSES[name]
    (x,y,z),w,h,rake,hit = loss.pane
    screen(p,(x,y,z),w,h,rake,hit if stopped else None,far,loss.crown)
    if not stopped:
        if x:
            screen(p,(-x,y,z),w,h,rake,None,far)
        q = np.array(p.verts)
        cab(name,q)
        p.verts = list(q)
    if loss.bed:
        bows(p,name,far,stopped)
    elif loss.bay and not stopped:
        ward(p,name,far)
    elif name=="AFV":
        p.block((-.414,-2.047,3.053),(.765,1.26,.013),.004,.036)
    elif name=="RivalAFV":
        p.block((0,-1.46,2.884),(.824,.771,.012),.004,.037)
    return p
