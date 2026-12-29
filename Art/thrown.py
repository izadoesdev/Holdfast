"""Ammunition losses in Blender metres (+Y forward). Keep the live castings and paint."""
from collections import namedtuple
from math import atan2, degrees, sin

import numpy as np
from mathutils import Vector

import bmp3
import t62
import ztz99a
from armour import Plate
from burnout import LOSSES, aperture
from mesh import blender, rotation


# A turret blown off its ring.
#   pivot, seat, turn   the ring it left, where it lands and how it lies there
#   hatch               the driver's, where the second fire leaves
#   race                radius and height of its bearing beside the T-90M's, and the plane it is cut at
#   landing             a second landing of the same rigid turret: position, and XYZ rotation relative to the first
#   track               side, link count, hanging end, first and last loose links, drift, lost wheel, landing
#   arm                 end of the trailing arm that lost its wheel
Throw = namedtuple("Throw","pivot seat turn hatch race landing track arm",defaults=(None,None))


def overturned(name,model,seat,angles,**rest):
    turn = np.asarray(rotation(*angles))@np.diag((-1,1,-1))
    return Throw(np.array(blender(model.PIVOT)),np.array(seat),turn,np.array(LOSSES[name].seats[0][:3]),**rest)


THROWS = {
    "FreeTank": overturned("FreeTank",t62,(.256,-.242,2.436),(8,-11,-26),
        race=(1.035,1,-.005),landing=((.2517,-.1222,2.436),(0,0,40.7)),
        track=("R",97,55,82,65,.016,1,(2.382,1.34)),arm=(1.32,1.152,.504)),
    "ChinaTank": overturned("ChinaTank",ztz99a,(-.291,.102,2.682),(4,7,14.5),
        race=(1.015,1,-.013),landing=((.15751,-.64877,3.02939),(12,-8,-31)),
        track=("L",85,49,72,61,.017,1,(-2.572,.942)),arm=(-1.49,1.56,.464)),
    "RivalIFV": overturned("RivalIFV",bmp3,(.438,.261,2.411),(10,-11,-24),
        race=(.79,.77,0),landing=((-.2749,.6697,2.411),(0,0,39.2)),
        track=("L",87,49,74,57,-.029,2,(-2.096,.377)),arm=(-1.33,.294,.385)),
}


def turret(name,tag):
    return tag.startswith(("Turret","Smoke","Cradle","Emitter","Coax","AuxEmitter"))


def topple(name,tag,obj,q,keep):
    from wrecks import islands
    pivot,seat,turn,*_ = THROWS[name]
    if tag=="Turret_Detail":
        for ids in islands(obj.data):
            x,y,z = q[ids].mean(0)
            # The crown takes the impact. Strip the tall optics, aerials and soft stowage.
            if name=="FreeTank":
                lost = z>2.19 or (x>.54 and y<-.18 and z<2.09) or (x>.22 and y>1.08 and z>1.9)
            elif name=="ChinaTank":
                lost = z>2.338 or (y< -1.963 and z>1.714 and abs(x)<1.22)
            else:
                lost = z>2.225
            if lost:
                keep[ids] = False
    if (name,tag) in (("ChinaTank","SmokeR"),("RivalIFV","SmokeL")):
        keep[:] = False
    q[:] = seat+(q-pivot)@turn.T
    if tag not in ("Cradle","Emitter","CoaxEmitter","AuxEmitter"):
        return
    # The tank tubes slide back inside the broken trunnions. On the BMP both
    # barrels and their two cross-braces stay rigid, propped on the bent guard.
    if name=="FreeTank":
        model,tip,offset,target = t62,t62.TIP,(.119,.09,-.039),(1.988,4.31,.082)
    elif name=="ChinaTank":
        model,tip,offset,target = ztz99a,ztz99a.TIP,(-.331,-.014,-.016),(-2.005,4.29,.124)
    else:
        model,tip,offset,target = bmp3,bmp3.AUX,(.026,-.024,.014),(1.493,3.374,1.29)
    joint = seat+turn@(np.array(blender((tip[0],*model.GUN[1:])))-pivot)
    start = joint+offset
    axis = Vector(target-start)
    aim = np.asarray(Vector(turn[:,1]).rotation_difference(axis).to_matrix())
    q[:] = start+(q-joint)@aim.T
    if tag=="Emitter" and name!="RivalIFV":
        q += (axis.length-model.GUN[2]+tip[2])*np.array(axis.normalized())


def running(name,tag,obj,q,keep):
    from wrecks import islands
    side,links,drop,flat,end,spread,station,landing = THROWS[name].track
    sign = 1 if side=="R" else -1
    if tag.startswith("Pad"+side):
        i = int(tag[4:6])
        if drop<i<end:
            keep[:] = False
        elif end<=i<=flat:
            pitch = obj.users_collection[0]["pitch"]
            j = flat-i
            shoe = np.array([v.co[:] for v in obj.data.vertices])
            q[:] = shoe@np.asarray(rotation(z=-degrees(atan2(spread,pitch)))).T
            q += (obj.matrix_world.translation.x+j*spread,pitch*(links-i),.054+.003*sin(j))
        elif drop-6<i<=drop:
            q[:,2] -= .243*((i-drop+6)/6)**2
    if tag.startswith("Idler"+side) and name!="RivalIFV":
        q[:,2] -= .35 if name=="FreeTank" else .412
    if tag==("RollR" if sign>0 else "Roll")+str(station)+"_Detail":
        # Only the outboard disc comes off. Leave its axle in the trailing arm.
        q -= np.array(obj.matrix_world.translation)
        for ids in islands(obj.data):
            if (q[ids,0]*sign).max()<0:
                keep[ids] = False
        q[:] = q@np.asarray(rotation(y=-90*sign,z=23)).T
        q[:,2] = np.maximum(q[:,2],q[:,2]*.28)
        q += (*landing,.004-q[keep,2].min())
        assert q[keep,2].max()<.4, (name,tag,"disc stands above step height")


def hull(name,tag,obj,q,keep):
    from wrecks import islands
    for ids in islands(obj.data):
        x,y,z = q[ids].mean(0)
        if name=="FreeTank":
            # The forward external fuel tank and the rolled mudguard tore away.
            lost = x>1.036 and y>1.254
        elif name=="ChinaTank":
            # Strip the long-range drums and one run of hanging skirts.
            lost = (q[ids,1].min()< -4.105 or (y<-3.99 and z>1.71) or (x< -1.14 and y>.428) or
                    (x< -1.792 and y> -1.537) or (x>1.799 and np.float32(-.52)<y<1.563))
            for u,v,a,b,angle in ((-.324,3.51,-.784,4.39,23),(.108,3.51,.55,4.675,-17),
                                  (-.432,2.992,-2.654,2.446,61)):
                if abs(x-u)<.096 and v-.01<y<v+.32 and z>1.02:
                    h,tilt = (1.17,23) if v>3 else (1.352,11)
                    q[ids] = (q[ids]-(u,v,h))@np.asarray(rotation(x=tilt,z=angle)).T+(a,b,.055)
        else:
            # The right ball mount is gone. Remove its guard and the opposite
            # outer skirt above the broken suspension, leaving the boat hull.
            lost = (x>1.06 and y>2.442 and z>1.34) or (x< -1.509 and y> -1.43)
        if lost:
            keep[ids] = False
    x,y,z = q.T
    if name=="FreeTank":
        y -= np.maximum(y-1.384,0)*np.clip((x-.997)*8,0,1)
    elif name=="ChinaTank":
        x += np.maximum(-x-1.163,0)*np.clip((y-1.765)*2.4,0,1)*np.clip(z,0,1)
    else:
        sag = np.clip((x-.58)*1.18,0,1)*np.clip((y-1.066)*1.37,0,1)*np.clip((3.787-y)*1.6,0,1)
        z -= .38*sag*np.clip((z-1.147)*1.89,0,1)


def damage(name,tag,obj,q):
    keep = np.ones(len(q),bool)
    if turret(name,tag):
        topple(name,tag,obj,q,keep)
    elif tag in (name,"Detail"):
        hull(name,tag,obj,q,keep)
    elif tag.startswith(("Roll","Pad","Idler")):
        running(name,tag,obj,q,keep)
    elif tag.startswith("BowR"):
        keep[:] = False
    elif tag in ("DriverHatch","BowLHatch","DoorR","RoofDoorL","RoofDoorR"):
        pin = np.array(obj.matrix_world.translation)
        if name=="RivalIFV":
            tilt = {"DriverHatch":rotation(x=71),"BowLHatch":rotation(x=114),
                    "DoorR":rotation(z=67),"RoofDoorL":rotation(y=-111),"RoofDoorR":rotation(y=53)}[tag]
        else:
            tilt = rotation(z=126 if name=="FreeTank" else -127)
        q[:] = pin+(q-pin)@np.asarray(tilt).T
    return keep


def deck(name,far):
    p = Plate("Deck",(0,0,0),None)
    driver = LOSSES[name].seats[0]
    aperture(p,driver,far,LOSSES[name].lid)
    # The exposed end of the trailing arm and its retaining plate.
    x,y,z = THROWS[name].arm
    p.pipe((x,y,z),(x*1.038,y,z),.108,.043,n=12)
    p.pipe((x*1.038,y,z),(x*1.047,y,z),.062,.133,n=8)
    if name=="FreeTank":
        # Pressed fuel cell lid, its filler and the feed broken off at the wing.
        yaw = rotation(z=28)
        p.block((2.375,2.657,.026),(.567,1.246,.046),.067,.026,yaw)
        p.pipe((2.375,2.657,.046),(2.375,2.657,.079),.082,.037,n=14)
        p.tube([(1.61,.862,1.244),(1.605,1.391,1.295),(1.732,1.611,1.109),
                (1.678,1.845,.828),(1.741,1.962,.784)],.022,.056)
        for j in range(5):
            x = 1.064+.129*j
            p.bar((x,1.336,1.197),(x+.015,1.546+.063*sin(j*6.8),1.33-.079*j),.126,.026,.088)
        if not far:
            for s in (-1,1):
                c = Vector((2.375,2.657,.058))+yaw@Vector((0,s*.36,0))
                p.block(c,(.555,.048,.019),.117,rot=yaw)
            p.tube([(1.129,1.364,1.205),(1.318,1.61,1.42),(1.432,1.682,1.401),
                    (1.621,1.598,1.064)],.013,.128)
    elif name=="ChinaTank":
        # Bare studs in the vacated glacis cells, a shed skirt and its bent supports.
        p.block((2.613,.433,.029),(.773,.959,.051),.048,.077,rotation(z=-29))
        for j in range(5):
            y = .578+j*.284
            p.bar((-1.682,y,1.273),(-1.925,y+.074,.95+.147*sin(j*5)),.091,.043,.079)
        if not far:
            for u,v,h,angle,depth in ((-.324,3.51,1.17,-23,.683),(.108,3.51,1.17,-23,.683),
                                     (-.432,2.992,1.352,-11,.509)):
                tilt = rotation(x=angle)
                c = Vector((u,v,h))+tilt@Vector((0,0,-.043))
                p.block(c,(.193,depth,.024),.026,rot=tilt)
                for s in (-1,1):
                    a = c+tilt@Vector((s*.069,depth/2-.064,.009))
                    p.pipe(a,a+tilt@Vector((0,0,.049)),.013,.164,n=6)
            p.tube([(-1.425,1.879,1.393),(-1.242,2.252,1.208),(-1.254,2.593,.939),
                    (-1.309,2.742,.982)],.023,.039)
    else:
        aperture(p,(-.747,*driver[1:]),far,-6.85)
        # Folded aluminium around the missing ball mount and the severed deflector.
        for i in range(6):
            y = 2.455+.129*i
            p.bar((1.091,y,1.449-.022*i),(1.29+.069*sin(i*5),y+.029,1.29+.11*sin(i*4)),
                  .069,.117,.153)
        p.tube([(1.119,2.471,1.344),(1.478,2.66,1.225),(1.601,2.99,1.191),
                (1.509,3.336,1.216),(1.23,3.566,1.27)],.024,.121)
        p.block((-2.203,1.879,.032),(.237,1.277,.058),.102,rot=rotation(z=-18))
        if not far:
            for j in range(6):
                y = 1.376+j*.197
                p.bar((-2.093+(y-1.87)*.325,y-.028,.062),(-2.308+(y-1.87)*.325,y+.045,.062),
                      .021,.019,.162)
            p.tube([(-.672,-1.134,1.683),(-.532,-1.302,1.777),(-.331,-1.411,1.395),
                    (-.268,-1.328,1.22),(-.071,-1.393,1.117)],.018,.027)
    return p
