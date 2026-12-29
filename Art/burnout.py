"""Disabled armour with the turret still seated. All wreck geometry uses Blender metres."""
from math import sin

import numpy as np

import abrams, bmp3, bradley, mtlb, proryv, t62, zbl08, ztz99a
from armour import Loss, Plate, SIDES
from mesh import blender, circle, octagon, rotation


def traverse(mount,q):
    """Points on the resting hull carried round with the turret."""
    ring,_,yaw,_ = mount
    pin = np.array(blender(ring))
    return pin+(q-pin)@np.asarray(rotation(z=yaw)).T


def armour(mount,seats,roof=None,magazine=None,**rest):
    # Flames leave the open cupola or troop bay. The Abrams vents separately through the bustle.
    main = (0,-roof[5],roof[1]) if roof else tuple(traverse(mount,seats[1][:3]))
    return Loss((main,seats[0][:3],magazine and tuple(traverse(mount,magazine))),mount,
                vent=None if roof else "Turret",seats=seats,roof=roof,**rest)


LOSSES = {
    "Tank": armour((abrams.PIVOT,abrams.GUN,-1,-6),
        ((0,2.389,1.398,.331),(.598,.046,2.443,.31),(-.598,.046,2.443,.31)),lid=-10,magazine=(0,-1.365,2.31)),
    "RivalTank": armour((proryv.PIVOT,proryv.GUN,12,-5),
        ((0,1.889,1.402,.305),(.587,-.136,2.364,.29),(-.577,-.419,2.291,.29)),sheared=(1.04,(-2.12,-.87),8)),
    "ChinaTank": armour((ztz99a.PIVOT,ztz99a.GUN,-8,-5),
        ((0,2.217,1.493,.3),(.644,-.034,2.435,.31),(-.644,-.034,2.435,.31))),
    "FreeTank": armour((t62.PIVOT,t62.GUN,-21,-4),
        ((-.603,1.769,1.471,.244),(-.566,-.016,2.294,.272),(.562,-.056,2.294,.272)),sheared=(.868,(2.08,-1.64),-12)),
    "IFV": armour((bradley.RING,bradley.GUN,-14,-9),
        ((-.818,1.398,2.021,.316),(.485,-.391,2.801,.29),(-.269,-.391,2.801,.29)),
        roof=(2.068,1.948,2.583,2.129,.12,2.328,1.485,.728,.522)),
    "RivalIFV": armour((bmp3.PIVOT,bmp3.GUN,21,-5),
        ((0,1.968,1.785,.228),(.397,.334,2.302,.242),(-.419,.334,2.248,.242)),lid=-6.85),
    "ChinaIFV": armour((zbl08.PIVOT,zbl08.GUN,-29,-7),
        ((-.708,1.978,2.082,.281),(.379,-1.084,2.76,.25),(-.379,-1.084,2.76,.25)),
        roof=(2.804,2.047,2.733,2.168,.106,3.06,1.76,.82,.79),lid=-7.3),
    "FreeIFV": armour((mtlb.RING,mtlb.GUN,32,-10),
        ((-.634,1.407,1.601,.246),),
        roof=(1.651,1.532,2.338,2.698,.064,.809,1.362,.577,.497)),
}


def strip(name,tag,obj,q,keep,stopped):
    """Release whole fittings, including the thin lids over the hollow passenger bays."""
    from wrecks import islands
    bay = LOSSES[name].roof
    roof = wall = False
    for ids in islands(obj.data):
        part = q[ids]
        x,y,z = part.mean(0)
        if name=="ChinaTank" and tag=="Detail" and (part[:,1].min()<-4.10 or y<-3.99 and z>1.71):
            # Optional ferry drums and their long brackets sit beyond the rear armour.
            keep[ids] = False
        if bay:
            centre,height,*_ = bay
            if tag==name and abs(x)<.01 and abs(y+centre)<.01 and abs(z-height)<.01:
                roof = True
                keep[ids] = False
            if tag=="Detail":
                # Static hatch backings and the upholstery that burns off the seat frames.
                if name=="ChinaIFV":
                    plate = abs(y+3.06)<.01 and abs(z-2.102)<.01
                    seat = -.84<x<.84 and -3.6<y<-1.8 and .98<z<1.5
                elif name=="FreeIFV":
                    plate = abs(y+.809)<.01 and abs(z-1.562)<.01
                    seat = abs(x)<.95 and -2.35<y<-.83 and .7<z<1.22
                else:
                    plate = False
                    seat = abs(x)<.8 and -2.7<y<-1.3 and .8<z<1.19
                if plate or (seat and not stopped):
                    keep[ids] = False
        if stopped:
            continue
        if tag=="Turret_Detail":
            if part[:,2].max()>3.1 or (name=="RivalTank" and z>2.71) or (name=="FreeTank" and z>2.6):
                keep[ids] = False
            if name=="Tank":
                if (abs(x)<1.1 and -2.27<y<-.473 and z>2.30) or (-3.05<y<-2.52 and abs(x)<1.25 and z>1.87):
                    keep[ids] = False
            elif name=="ChinaTank" and abs(x)<1.2 and -2.33<y<-2.06 and z<2.1:
                keep[ids] = False
            elif name=="RivalTank" and z<1.81 and x>1.1:
                keep[ids] = False
        elif name=="Tank" and tag=="Turret":
            # The closed turret casting runs under both covers. Terminate it at the firewall.
            if part[:,0].min()<-1.3 and part[:,0].max()>1.3 and part[:,1].max()>1:
                wall = True
                q[ids,1] = np.maximum(part[:,1],-.51+.024*part[:,1])
        elif tag in (name,"Detail"):
            if name in ("Tank","ChinaTank","RivalTank") and x>1.68 and -.92<y<2.45:
                keep[ids] = False
            elif name=="FreeTank" and ((x>1 and y>1.34 and z>1.245) or (x>0 and y<-3.29)):
                keep[ids] = False
            elif name=="IFV" and x>1.50 and -.71<y<2.12 and z<1.21:
                keep[ids] = False
            elif name=="RivalIFV" and x>1.53 and z<1.33:
                keep[ids] = False
    if tag==name and bay:
        assert roof, (name,"passenger roof no longer matches its opening")
    if name=="Tank" and tag=="Turret":
        assert wall, "Abrams turret no longer matches the bustle firewall"


def damage(name,tag,obj,q,stopped):
    loss = LOSSES[name]
    keep = np.ones(len(q),bool)
    pin = np.array(obj.matrix_world.translation)
    if tag in (name,"Detail","Turret","Turret_Detail"):
        if not stopped or (loss.roof and tag in (name,"Detail")) or (name=="ChinaTank" and tag=="Detail"):
            strip(name,tag,obj,q,keep,stopped)
    if name=="IFV" and tag in (name,"Detail"):
        # The return on the armour studs stands proud of the side plate.
        q[:,0] -= np.sign(q[:,0])*np.maximum(abs(q[:,0])-1.49,0)*.15
    if name=="ChinaIFV" and tag in (name,"Detail","DoorL","Step_Detail"):
        # Fold in the wing mirrors and push the light guards back against their housings.
        x,y,z = q.T
        x -= np.sign(x)*np.maximum(abs(x)-1.319,0)*np.clip((z-1.646)*13,0,.48)*np.clip(y-2.33,0,1)
        y -= .29*np.maximum(y-3.875,0)
        q[:,1] += .38*np.maximum(-q[:,1]-3.86,0)
    if tag=="DriverHatch":
        if name=="Tank":
            q += (.837,0,.078)
        elif name=="ChinaTank":
            q += (.66,0,.047)
        elif name in ("RivalTank","FreeTank"):
            q[:] = pin+(q-pin)@np.asarray(rotation(z=-117 if name=="RivalTank" else 106)).T
        else:
            q[:] = pin+(q-pin)@np.asarray(rotation(x=86 if name=="IFV" else 104)).T
    elif tag in ("DoorL","DoorR"):
        if name=="ChinaIFV":
            if not stopped:
                q[:] = (q-(0,-3.946,1.38))@np.asarray(rotation(x=-90,z=-22)).T+(-.44,-4.82,.145)
        else:
            q[:] = pin+(q-pin)@np.asarray(rotation(z=-106 if tag=="DoorL" else 87)).T
    elif tag=="Gate":
        q[:] = pin+(q-pin)@np.asarray(rotation(x=34 if stopped else 105)).T
    elif tag=="TroopHatch":
        q[:] = pin+(q-pin)@np.asarray(rotation(x=99 if stopped else 122)).T
    elif tag.startswith(("DeckHatch","RoofDoor")):
        swing = rotation(x=-124 if tag.endswith("L") else -87) if name=="FreeIFV" else rotation(y=-112 if tag.endswith("L") else 84)
        q[:] = pin+(q-pin)@np.asarray(swing).T
    elif tag.startswith(("Turret","Cradle","Emitter","Coax","Aux","Smoke","Missile","Sight","CommanderHatch","GunnerHatch","Loader")) or (tag.startswith("Roof") and name!="FreeIFV"):
        if not stopped and (tag in ("MissileL","MissileR","RoofCradle","RoofEmitter","LoaderEmitter","LoaderCradle") or
                            (tag=="Sight" and name in ("Tank","IFV","FreeTank"))):
            keep[:] = False
        if tag.endswith("Hatch"):
            angle = 101 if tag=="CommanderHatch" else 117
            if name=="RivalTank":
                angle = -87
            q[:] = pin+(q-pin)@np.asarray(rotation(x=angle)).T
        if tag in ("Emitter","Emitter_Detail","AuxEmitter","CoaxEmitter","Cradle"):
            _,gun,_,pitch = loss.mount
            joint = np.array(blender(gun))
            if name.endswith("Tank") and tag=="Emitter":
                if not stopped and loss.sheared:
                    # Tube pulled out of the mantlet. Its heavy end and evacuator rest on the soil.
                    _,landing,yaw = loss.sheared
                    q[:] = (q-joint)@np.asarray(rotation(x=-.5,z=yaw)).T
                    q += (*landing,.004-q[:,2].min())
                    return keep
                # Slide the whole tube back through its sleeve, preserving the muzzle and bore.
                q[:,1] -= q[:,1].max()-4.075
            q[:] = joint+(q-joint)@np.asarray(rotation(x=pitch)).T
        q[:] = traverse(loss.mount,q)
    return keep


def aperture(p,seat,far,tilt=0):
    x,y,z,r = seat
    n = 12 if far else 32
    base = len(p.verts)
    p.pipe((0,0,-.048),(0,0,0),r+.005,.003,n=n)
    rim = circle(n)
    zbl08.hollow(p,[[(u*a,v*a,h) for u,v in rim] for a,h in (
        (r+.034,-.132),(r+.034,.028),(r,.035),(r,-.012))],.064)
    if not far:
        for a,b in circle(12):
            u,v = (r+.017)*a,(r+.017)*b
            p.pipe((u,v,.028),(u,v,.043),.009,.146,n=6)
    p.verts[base:] = (np.asarray(p.verts[base:])@np.asarray(rotation(x=tilt)).T+(x,y,z)).tolist()


def bustle(p,far):
    # Bare rack frames behind the armoured bulkhead. No intact rounds or panel covers.
    p.block((0,-1.46,1.69),(2.62,1.98,.142),.027,.023)
    p.block((0,-1.444,1.77),(2.25,1.843,.024),.006)
    p.block((0,-2.34,2.017),(2.601,.146,.592),.054,.024)
    p.block((0,-.529,2.019),(2.521,.085,.598),.071)
    for s in SIDES:
        p.block((s*1.203,-1.401,2.014),(.213,1.826,.597),.058,.018)
        p.bar((s*1.081,-.504,2.332),(s*1.114,-2.289,2.304),.031,.038,.128)
        p.bar((s*.054,-.529,2.329),(s*.022,-2.286,2.298),.043,.072,.083)
        for j in range(5):
            x = s*(.194+j*.191)
            p.bar((x,-.564,1.865),(x+.043,-2.293,1.864+.061*sin(j+2*s)),.023,.031,.043)
            if far:
                continue
            p.bar((x,-.567,2.203),(x+.079*s,-.882,2.108+.145*sin(4*j+s)),.025,.025,.079)
            p.pipe((1.145*s,-.765-j*.316,2.307),(1.145*s,-.765-j*.316,2.339),.014,.131,n=6)
        for j in range(3):
            y = -.777-j*.639
            p.bar((s*.032,y,1.81),(s*1.097,y-.094,2.066+.178*sin(j+2*s)),.043,.036,.063)
        if not far:
            p.tube([(1.17*s,-2.24,2.317),(.886*s,-2.223,2.458),(.654*s,-2.041,2.355),
                    (.457*s,-1.877,2.062),(.562*s,-1.62,1.827)],.018,.026)


def passenger_bay(p,name,far,stopped):
    centre,h,w,d,t,opening,width,length,floor = LOSSES[name].roof
    if not stopped:
        width += .113
        length += .13
    # The outer edge remains on the sponsons while the unsupported inner lip buckles.
    def edge(inside,top):
        a,b,y = (width,length,opening) if inside else (w,d,centre)
        corners = octagon(a,b,.061 if inside else .026)
        count = 1 if far else 5
        for i,(x,v) in enumerate(corners):
            u,r = corners[(i+1)%len(corners)]
            steps = 1 if i%2 else count
            for k in range(steps):
                s = k/steps
                z = h+t*(.5 if top else -.5)
                if inside and not stopped:
                    z -= (.105 if name=="IFV" else .058)*(1.1+sin(x*3+s*5+i)+.28*sin(i+21*s))
                yield x+s*(u-x),v+s*(r-v)-y,z
    zbl08.hollow(p,[list(edge(inner,top)) for inner,top in (
        (False,False),(False,True),(True,True),(True,False))],.078)
    if name!="IFV" and stopped:
        p.block((0,-opening,h),(.087,length+.04,t),.082)
    if stopped:
        return
    p.block((0,-opening,floor+.006),(1.605,1.17,.019),.009)
    # Bare seat runners and bent support hoops inside the open escape route.
    for s in SIDES:
        p.bar((s*.667,-opening+.511,floor+.213),(s*.607,-opening-.524,floor+.197),.041,.039,.044)
        for j in range(3):
            y = -opening+.433-j*.435
            p.bar((s*.763,y,floor),(s*.599,y-.044,floor+.217),.046,.039,.058)
            if not far:
                p.tube([(s*.794,y,floor+.312),(s*.681,y+.053,floor+.242),
                        (s*.367,y+.035,floor+.168),(s*.389,y-.213,floor+.189),
                        (s*.744,y-.249,floor+.251)],.013,.093)
        if not far:
            p.tube([(s*.774,-opening+.036,h),(s*.682,-opening+.201,h-.146),
                    (s*.63,-opening+.183,h-.458),(s*.442,-opening+.271,h-.586),
                    (s*.188,-opening+.28,h-.444)],.014,.021)


def deck(name,far,stopped):
    loss = LOSSES[name]
    p = Plate("Deck",(0,0,0),None)
    for seat in loss.seats[1:]:
        aperture(p,seat,far)
    if not stopped and loss.sheared:
        _,gun,_,pitch = loss.mount
        joint = np.array(blender(gun))
        # Torn steel liner protruding from the canvas boot.
        start = len(p.verts)
        length = loss.sheared[0]
        p.lathe((0,.434,0),(0,length,0),[(0,.128),(.74,.127),(.761,.109),
                (.97,.108),(1,.093),(1,.063),(.65,.062)],.072,12 if far else 24,top=.004)
        p.verts[start:] = (joint+np.asarray(p.verts[start:])@np.asarray(rotation(x=pitch)).T).tolist()
    if not stopped and name=="Tank":
        bustle(p,far)
    p.turning = range(len(p.faces))
    if p.verts:
        p.verts[:] = traverse(loss.mount,p.verts).tolist()
    aperture(p,loss.seats[0],far,loss.lid)
    if loss.roof:
        passenger_bay(p,name,far,stopped)
    return p
