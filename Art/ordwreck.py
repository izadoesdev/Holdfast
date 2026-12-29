"""Support losses in Blender metres. Retain the live weapon's pivots and castings."""
import numpy as np

import aft10, bm21, gvozdika, himars, m1064, pcl181, pll05, tos1a
from armour import Loss, Plate
from burnout import aperture, traverse
from mesh import blender, rotation
from roadwreck import fallen, hinge, screen


PLL05 = (pll05.PIVOT,pll05.GUN,16,-5)
GVOZDIKA = (gvozdika.RING,gvozdika.GUN,-17,-4)
# The main fire follows the point where the load opened up. The second escapes through a fixed
# crew hatch, broken screen or engine cover. The mortar faces aft.
LOSSES = {
    "Badger": Loss(((.19,-1.2,1.48),(-.749,1.264,1.906),None),(m1064.PAN,m1064.MORTAR,0,-49),vent="Turret"),
    "ChinaBadger": Loss((tuple(traverse(PLL05,(-.491,-1.36,2.79))),(-.601,1.947,2.071),None),PLL05,vent="Turret"),
    "RivalSokol": Loss((tuple(traverse(GVOZDIKA,(.585,-1.339,2.35))),(-.809,1.934,1.626),None),GVOZDIKA,vent="Turret"),
    "ChinaSokol": Loss(((-.54,-2.96,1.91),(.792,2.31,3.04),None),(pcl181.RING,pcl181.GUN,0,pcl181.ROAD),vent="Turret",
        pane=((-.781,3.232,2.64),1.116,.646,26.5,(-.208,.084,.136))),
    "RivalKatyusha": Loss(((-.28,-1.72,2.54),(.25,2.72,1.98),None),(bm21.PAN,bm21.PIVOT,-11,6),vent="Cradle",
        pane=((-.449,2.021,2.261),.854,.527,13,(-.136,.051,.131))),
    "Himars": Loss(((-.2,-1.08,2.25),(.557,2.487,2.98),None),(himars.RING,himars.TRUNNION,0,0),vent="Cradle",
        pane=((.483,3.724,2.524),.871,.482,24.6,(.117,-.049,.104))),
    "RivalTOS1A": Loss(((.2,.82,2.72),(.312,1.732,1.439),None),(tos1a.PAN,tos1a.PIVOT,0,0),vent="Cradle"),
    "ChinaAFT10": Loss(((-1.03,-1.04,2.89),(-.865,1.82,2.061),None),(aft10.RING,aft10.CRADLE,-4,aft10.ROAD),vent="Cradle"),
}


def aim(mount,q):
    _,axis,_,elevation = mount
    hinge(q,blender(axis),x=elevation)
    return traverse(mount,q)


def glazing(name,tag,obj,q,keep,stopped):
    from wrecks import islands
    (cx,cy,cz),w,h,_,_ = LOSSES[name].pane
    for ids in islands(obj.data):
        a = q[ids]
        lo,hi = a.min(0),a.max(0)
        x,y,z = (lo+hi)*.5
        dx,dy,dz = hi-lo
        if abs(abs(x)-abs(cx))<.04 and abs(y-cy)<.09 and abs(z-cz)<.058 and dx>w*.7 and dz>.46*h:
            if not stopped or x*cx>0:
                keep[ids] = False
        elif tag==name and lo[2]<cz<hi[2] and dx>w and abs(x)<.9:
            if name=="ChinaSokol" and 1.9<dy<2.4 and abs(x)>.7:
                # Each half of the cab is solid behind the glass. Recess the
                # firewall behind the front seats, clear of the centre trough.
                q[ids,1] -= .89*np.maximum(0,a[:,1]-2.11)
            elif abs(y-cy)<.32 and dy<.88:
                q[ids,2] -= .96*np.maximum(0,a[:,2]-cz+.51*h)


def launcher(name,tag,obj,q,keep):
    """Split along the clamps so each loose tube retains both ends."""
    from wrecks import islands
    for ids in islands(obj.data):
        a = q[ids]
        x,y,z = a.mean(0)
        if name=="RivalKatyusha":
            if tag=="Emitter" and z>2.448 and x<-.29:
                col = round(x/bm21.PITCH+4.5)
                pivot = ((col-4.5)*bm21.PITCH,-1.818,2.519)
                hinge(a,pivot,z=(-7,11,-18)[col])
                a += ((-2.63,2.42,-1.86)[col]-pivot[0],(.49,-.58,-.26)[col],.078-pivot[2])
            elif tag=="Emitter" and x<-.14 and z>2.3:
                hinge(a,(-.214,-3.084,2.38),x=3.1-9*x,z=2-7*x)
            elif tag=="Cradle" and z>2.55:
                a[:,2] += .54*np.maximum(-a[:,0],0)
        elif name=="ChinaAFT10":
            if tag=="Emitter" and x<-.968 and z>aft10.TIP[1]:
                # Upper outboard case, complete with its end plates and handles.
                pivot = (-1.176,-1.504,3.1095)
                a -= pivot
                a[:,2] *= .84
                a[:] = a@np.asarray(rotation(z=23)).T+(-2.57,-1.61,.175)
            elif tag=="Cradle_Detail" and x<-.5 and z>3.23:
                hinge(a,(-.553,y,3.316),y=52)
        elif name=="Himars":
            if tag=="Emitter" and 2.12<z<2.25 and -.46<x<.13:
                if x<-.16:
                    hinge(a,(-.329,-1.695,2.199),z=11)
                    a += (-1.747,1.16,-2.032)
                else:
                    keep[ids] = False
            elif tag=="Cradle" and z>2.43 and abs(x)<.64:
                # The top of the hoist peels off with the cassette lid.
                keep[ids] = False
            elif tag=="Emitter" and z>2.34:
                a[:,2] += .43*np.maximum(.33-a[:,0],0)
        elif name=="RivalTOS1A":
            if tag=="Emitter" and z>2.7 and x<.5:
                keep[ids] = False
            elif tag=="Cradle":
                if z>2.93:
                    keep[ids] = False
                elif np.ptp(a[:,0])>2 and np.ptp(a[:,1])>3:
                    a[:,2] -= .91*np.maximum(a[:,2]-2.671,0)
        q[ids] = a


def weapon(name,tag,obj,q,keep,stopped):
    if not stopped and name in ("Himars","ChinaAFT10","RivalKatyusha","RivalTOS1A"):
        if tag.startswith("Tube"):
            keep[:] = False
            return
        if tag in ("Cradle","Cradle_Detail","Emitter"):
            launcher(name,tag,obj,q,keep)
    if name=="ChinaSokol" and tag=="Emitter":
        tube = q[:,1]>-2
        if not stopped:
            # The visible tube starts beyond the slide. The breech is still
            # in the carriage while the ported muzzle brake lies in the dirt.
            loose = q[tube]
            fallen(loose,2.312,.378,-6)
            q[tube] = loose
        else:
            # Shorten the exposed tube inside its sleeve. Sliding the breech
            # as well would drive it through the load bed at firing elevation.
            q[tube,1] -= .64
    # Released cases are already on the ground, clear of the rocking cradle.
    moving = q[:,2]>.4
    q[moving] = aim(LOSSES[name].mount,q[moving])


def damage(name,tag,obj,q,stopped):
    from wrecks import islands
    loss = LOSSES[name]
    keep = np.ones(len(q),bool)
    pin = obj.matrix_world.translation
    if tag in (name,"Detail") and loss.pane:
        glazing(name,tag,obj,q,keep,stopped)
    elif tag.startswith(("Emitter","Cradle","Tube")):
        weapon(name,tag,obj,q,keep,stopped)
        if tag=="Emitter":
            return keep
    elif tag.startswith("RoofDoor"):
        # M1064 centre panel folds onto the right leaf before the pair opens.
        if tag=="RoofDoorC":
            if not stopped:
                fallen(q,1.98,-1.55,24)
                return keep
            hinge(q,pin,y=169)
        if tag=="RoofDoorL":
            hinge(q,pin,y=-123)
        else:
            hinge(q,(.759,-1.002,1.914),y=101 if stopped else 146)
    elif tag.startswith("MortarLeg"):
        # Rebuild to meet the elevated mortar collar.
        keep[:] = False
    elif tag.startswith("Roof"):
        if tag!="RoofTurret":
            hinge(q,blender(m1064.GUN if name=="Badger" else pll05.PINTLE),x=-19)
        if name=="ChinaBadger":
            q[:] = traverse(loss.mount,q)
    elif tag in ("CommanderHatch","GunnerHatch","LoaderHatch"):
        if name=="RivalTOS1A":
            angle = 34
        elif name=="RivalSokol":
            angle = -78 if stopped else -121
        else:
            angle = 101 if stopped else 119
        hinge(q,pin,x=angle)
        q[:] = traverse(loss.mount,q)
    elif tag=="DriverHatch" and name=="RivalTOS1A":
        hinge(q,pin,z=-123)
    elif tag in ("DriverHatch","CabHatch","HullDriverHatch","Hatch0"):
        hinge(q,pin,x=83 if stopped else 113)
    elif tag.startswith(("Turret","Sight","Lift")) or (tag.startswith("Smoke") and name=="ChinaBadger"):
        if tag=="Turret_Detail" and not stopped:
            for ids in islands(obj.data):
                if q[ids,2].max()>3.9:
                    keep[ids] = False
        if name=="ChinaBadger" and tag=="SmokeL" and not stopped:
            fallen(q,-2.16,.49,-31,y=87)
        else:
            q[:] = traverse(loss.mount,q)
    elif tag=="Gate":
        if stopped:
            hinge(q,pin,x=59)
        else:
            fallen(q,.35,-3.44,12,x=-90)
    elif tag=="DoorL":
        if name=="ChinaBadger":
            if not stopped:
                fallen(q,.37,-4.02,34,x=-90)
            else:
                hinge(q,pin,z=11)
        else:
            hinge(q,pin,z=34 if name=="ChinaAFT10" else -76)
    elif tag=="CabDoorL":
        if not stopped and name in ("Himars","RivalKatyusha"):
            fallen(q,-2.036,2.85 if name=="Himars" else 1.78,23,y=90)
            return keep
        hinge(q,pin,z={"Himars":-3,"RivalKatyusha":-23,"ChinaSokol":-14,"ChinaBadger":-26}[name])
    elif tag=="JackL" and not stopped:
        hinge(q,pin,y=-8)

    x,y,_ = q.T
    if name=="Himars":
        x -= np.sign(x)*np.maximum(abs(x)-1.147,0)*.62
        y -= np.sign(y)*np.maximum(abs(y)-3.8,0)*.18
    elif name=="ChinaAFT10":
        x -= np.sign(x)*np.maximum(abs(x)-1.538,0)*.42
        y -= .19*np.maximum(y-3.75,0)
    elif name=="RivalTOS1A":
        y += .08*np.maximum(-y-3.6,0)
        x -= np.sign(x)*np.maximum(abs(x)-1.735,0)*.14
    elif name=="ChinaSokol":
        y += .12*np.maximum(-y-4.74,0)
        x -= np.sign(x)*np.maximum(abs(x)-1.698,0)*.39
    elif name=="RivalSokol":
        x -= np.sign(x)*np.maximum(abs(x)-1.52,0)*.57
    return keep


def pack(p,far):
    # The TOS master has a common core behind two short banks of ports.
    # Replace the torn crown with the revealed run of the surviving tubes.
    for i,length in enumerate((1.76,.86,None,1.28,None,1.89,2.13,2.13)):
        if length is None:
            continue
        x = (i-3.5)*.255
        start = (x,-1.55,2.82)
        end = (x,length,2.82+.043*(i<6))
        p.pipe(start,end,.118,.051,n=10 if far else 20,cap=.007)
        if not far:
            p.pipe((x,end[1]-.041,end[2]),end,.125,.108,n=18,cap=.007)
    for y in (-1.26,.37,1.44):
        p.tube([(-1.038,y,2.68),(-.96,y,2.996),(-.511,y+.135,2.977),
                (-.262,y+.21,2.794),(.043,y+.1,2.97),(.937,y,2.988),(1.042,y,2.72)],
               .021,.085,n=5)
    p.tube([(-1.028,-1.37,2.911),(-.943,-.61,2.975),(-1.14,.13,3.057),
            (-1.156,1.25,2.836),(-1.027,1.388,2.137)],.024,.057)


def deck(name,far,stopped):
    loss = LOSSES[name]
    p = Plate("Ordnance",(0,0,0),None)
    if loss.pane:
        (x,y,z),w,h,rake,hit = loss.pane
        screen(p,(x,y,z),w,h,rake,hit if stopped else None,far)
        if not stopped:
            screen(p,(-x,y,z),w,h,rake,None,far)
    if name=="Badger":
        # The split roof and commander ring are through openings on the M1064.
        for s in (-1,1):
            foot = np.array((s*.367,-1.481,.663))
            tip = aim(loss.mount,np.array([[s*.133,-1.377,.766]]))[0]
            p.pipe(foot,tip,.021,.099,n=8)
            p.pipe(foot,foot+.65*(tip-foot),.032,.031,n=8)
        p.turning = range(len(p.faces))
    elif name in ("ChinaBadger","RivalSokol"):
        seats = ((-.491,-1.36,2.787,.282),(.491,-1.36,2.752,.275)) if name=="ChinaBadger" else (
            (-.553,-1.43,2.418,.274),(.585,-1.339,2.35,.227))
        for x,y,z,r in seats:
            aperture(p,(*traverse(loss.mount,(x,y,z)),r),far)
        p.turning = range(len(p.faces))
        aperture(p,(*loss.points[1],.264 if name=="ChinaBadger" else .237),far)
    elif name=="ChinaAFT10":
        p.block((-.865,1.82,2.057),(.672,.641,.012),.004,.052)
        if not stopped:
            start = len(p.faces)
            p.tube([(-.72,-2.42,2.311),(-1.21,-2.68,2.521),(-1.385,-2.74,2.286),
                    (-1.485,-2.58,1.672),(-1.441,-2.477,1.413)],.021,.021)
            p.raised = range(start,len(p.faces))
    elif name=="RivalTOS1A":
        if not stopped:
            pack(p,far)
            p.raised = range(len(p.faces))
        aperture(p,(*loss.points[1],.264),far)
    elif name=="Himars":
        aperture(p,(*loss.points[1],.297),far)
        if not stopped:
            start = len(p.faces)
            p.tube([(-.574,.15,2.433),(-.551,-.755,2.601),(-.31,-1.12,2.774),
                    (-.421,-2.664,2.233),(-.599,-3.39,2.452)],.034,.072)
            p.raised = range(start,len(p.faces))
    elif name=="ChinaSokol":
        aperture(p,(*loss.points[1],.303),far)
        if not stopped:
            start = len(p.faces)
            p.pipe((0,-1.313,2.331),(0,-.491,2.447),.166,.047,n=18,cap=.005)
            p.tube([(.31,-2.461,1.925),(.607,-2.867,1.781),(.743,-3.08,1.724),
                    (.775,-3.172,1.545)],.03,.023)
            p.raised = range(start,len(p.faces))
    return p
