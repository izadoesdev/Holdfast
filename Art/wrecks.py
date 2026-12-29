"""Vehicle loss poses, in Blender metres (+Y forward).

Reference for posture only, an inverted T-72 turret on its hull:
https://cdn.defence24.pl/2022/03/12/1920xpx/t-72-rosja-ukraina.sx8e.jpeg
"""
from math import cos, sin, tau
from importlib import import_module
from io import BytesIO
import re
from struct import pack
import zlib

import bpy
import numpy as np
from mathutils import Matrix, Vector
from PIL import Image

from armour import Plate, islands, lettering
from machines import VEHICLES
from mesh import ROOT, MODELS, Model, blender, rotation
import burnout, diggerwreck, ordwreck, roadwreck, thrown
from proryv import GUN, PIVOT, TIP

PINTLE = np.array(blender(PIVOT))
SEAT = np.array((.02,-.13,2.49))
TURN = np.asarray(rotation(x=5,y=10,z=13)) @ np.diag((-1,1,-1))
HATCH = (0,1.889,1.402)
# Vacated cells on the glacis and where those cassettes landed.
LOST = ((-.622,-.461,-.77,4.13,19),(0,-.461,.39,3.89,-34),(.311,.107,2.34,2.91,32))


def bearing(far):
    """Open race on the inverted turret. Colour values are linear, before lighting."""
    p = Plate("Race",(0,0,0),None)
    oil,iron,steel,scale = .009,.065,.19,.034
    n = 32 if far else 64
    rim = np.arange(n)*tau/n
    # Run from the torn armour across both seating shoulders and down into the well.
    profile = [(1.10,.16),(1.10,-.026),(1.02,-.046),(.985,-.15),(.94,-.15),
               (.935,-.114),(.877,-.119),(.865,-.04),(.865,.398)]
    if far:
        profile = [profile[i] for i in (0,1,3,4,7,8)]
    for j,(r,z) in enumerate(profile):
        p.verts.extend((r*cos(a),r*sin(a),z) for a in rim)
        if j:
            for i in range(n):
                k,l = j*n+i,j*n+(i+1)%n
                p.face((k-n,k,l,l-n),steel if z==-.15 and r==.94 else oil if z>0 else iron)
    p.pipe((0,0,.44),(0,0,.387),.88,oil,n=n)
    count = 12 if far else 32
    for i in range(count):
        a = i*tau/count
        x,y = cos(a),sin(a)
        p.pipe((x*1.061,y*1.061,-.032),(x*1.061,y*1.061,-.057),.021,scale,n=6)
        if not far:
            p.bar((.78*x,.78*y,.355),(.869*x,.869*y,.04),.043,.062,scale)
            if i%7:
                p.bar((.91*x,.91*y,-.107),(.91*x,.91*y,-.142),.033,.034,steel)
    # Breech block, broken runners and two loose looms inside the well.
    for sign in (-1,1):
        p.bar((sign*.296,.794,.209),(sign*.26,-.521,.086),.092,.118,iron)
        p.bar((sign*.30,-.293,.115),(sign*.637,-.452,.083),.052,.059,scale)
    p.rounded((0,.334,.148),(.44,.739,.347),iron,.037)
    p.block((0,.028,-.044),(.34,.12,.045),scale,.018)
    p.pipe((0,.651,.105),(0,.84,.105),.174,scale,n=16)
    if not far:
        for i in range(6):
            p.block((0,.18+.081*i,-.022),(.357,.032,.015),steel,.006)
        for s in (-1,1):
            p.tube([(.105*s,-.092,.249),(.351*s,-.431,-.024),(.438*s,-.58,-.162),
                    (.76*s,-.81,-.245),(.88*s,-.842,-.204),(.978*s,-.883,.076)],.017,scale)
        p.tube([(-.75,.397,.21),(-.84,.462,-.197),(-.97,.591,-.283),
                (-1.16,.615,-.16),(-1.369,.55,-.262)],.014,iron)
    return p


def deck(far):
    p = Plate("Deck",(0,0,0),None)
    p.pipe((0,1.889,1.36),HATCH,.305,.004,n=24)
    rim = [(.314*cos(t),1.889+.314*sin(t),1.399) for t in np.linspace(0,tau,33)]
    p.tube(rim,.027,.069,n=4)
    # The broken edge of the remaining wing still carries the latch and cables.
    for i in range(5):
        x = 1.13+i*.136
        p.bar((x,2.323,1.32+i*.027),(x+.017,2.51+.093*sin(i*9),1.28+i*.055),.129,.036,.055)
    p.tube([(1.544,2.128,1.293),(1.596,2.512,1.427),(1.751,2.656,1.44),
            (1.857,2.728,1.08),(1.806,2.579,.881),(1.65,2.378,1.201)],.021,.014)
    # The broken axle stays in its suspension arm.
    p.pipe((1.055,1.238,.474),(1.359,1.238,.474),.088,.039,n=10)
    p.pipe((1.356,1.238,.474),(1.386,1.238,.474),.139,.074,n=10)
    tilt = rotation(x=-18)
    for x,d,u,v,yaw in LOST:
        depth = .458 if d<0 else .64
        cell = Vector((x,2.628,1.09))+tilt@Vector((0,-d,.065))
        p.block(cell,(.291,depth,.024),.011,rot=tilt)
        for s in (-1,1):
            p.block(cell+tilt@Vector((.138*s,0,.024)),(.022,depth,.054),.144,rot=tilt)
            p.block(cell+tilt@Vector((0,(depth/2-.01)*s,.022)),(.258,.025,.047),.083,rot=tilt)
        p.block((u,v,.036),(.303,depth,.069),.081,rot=rotation(z=yaw))
        if not far:
            for s in (-1,1):
                for t in (-1,1):
                    q = cell+tilt@Vector((.089*s,.156*t,.008))
                    p.pipe(q,q+tilt@Vector((0,0,.048)),.018,.143,n=6)
            p.block((u,v,.074),(.26,depth-.035,.012),.038,rot=rotation(z=yaw))
    # Fallen side panel, two hinge plates and the grille peeled off the shelf.
    p.block((2.745,.036,.055),(.451,.753,.101),.048,rot=rotation(z=24))
    for x,y,yaw in ((-2.212,1.98,48),(2.33,-1.03,27)):
        p.block((x,y,.022),(.19,.275,.042),.11,rot=rotation(z=yaw))
    p.block((2.36,-2.04,.028),(.428,.657,.053),.034,rot=rotation(z=-11))
    if not far:
        for j in range(-3,4):
            p.block((2.36+j*.048,-2.04-j*.009,.065),(.023,.609,.026),.093,rot=rotation(z=-11))
        for u in (-.143,.143):
            p.block((2.745+u,.036+u*.45,.105),(.045,.753,.063),.083,rot=rotation(z=24))
        for i in range(16):
            x,y,z = rim[i*2]
            p.pipe((x,y,z+.013),(x,y,z+.037),.012,.14,n=6)
        for i in range(7):
            y = -1.17+i*.523
            p.bar((1.676,y,1.258),(1.829,y-.052,.98+.123*sin(i*7)),.092,.046,.039)
            p.pipe((1.748,y-.035,1.155),(1.851,y-.035,1.155),.032,.148,n=8)
        p.tube([(-1.168,1.109,1.336),(-1.68,1.516,1.316),(-1.734,1.923,1.096),
                (-1.761,2.422,.734),(-1.705,2.514,.748)],.014,.016)
    return p


def damage(tag,obj,q):
    keep = np.ones(len(q),bool)
    if tag in ("RivalTank","Detail","Turret_Detail","Turret"):
        for ids in islands(obj.data):
            x,y,z = q[ids].mean(0)
            if tag=="Turret_Detail":
                # Roof station crushed under the turret. The light net tears free.
                if z>2.25 or z<1.85 or (abs(x)>1.21 and y<-.82):
                    keep[ids] = False
            elif tag=="Turret":
                if x>.9 and y>.96:
                    keep[ids] = False
            elif tag=="Detail" and any(abs(x-u)<.01 and abs(y-(2.647-.951*d))<.02 for u,d,*_ in LOST):
                keep[ids] = False
            elif (x>1.68 and y>-.96) or (x< -1.68 and y>.58) or (abs(x)>1.07 and y>2.43 and z>.8) or (x< -.86 and y>1.95):
                keep[ids] = False
            elif 1.7<x<1.89 and -1.54<y<-.99:
                hinge = np.array((1.781,-1.235,1.34))
                q[ids] = hinge+(q[ids]-hinge)@np.asarray(rotation(y=-12)).T
    if tag in ("RivalTank","Detail"):
        x,y,z = q.T
        y -= np.maximum(y-1.34,0)*np.clip((-x-1.06)*10,0,1)
        z += .48*np.clip((x-1.08)*1.8,0,1)*np.clip((y-1.12)*.7,0,1)
    if tag=="RollR1_Detail":
        # The inboard tyre burned away. The outer disc lies hub upwards.
        for ids in islands(obj.data):
            if q[ids,0].max()<1.395:
                keep[ids] = False
        q -= np.array(obj.matrix_world.translation)
        q[:,0] = np.maximum(q[:,0],q[:,0]*.31)
        q[:] = q@np.asarray(rotation(y=-90,z=23)).T+(2.52,1.25,.063)
    if tag.startswith("Pad"):
        side,i = tag[3],int(tag[4:6])
        if side=="R":
            if 35<=i<=52:
                keep[:] = False
            elif 53<=i<=68:
                # Lower run unspools onto the ground in front of the exposed idler.
                j = 68-i
                q[:] = (np.array([v.co[:] for v in obj.data.vertices]) @
                        np.asarray(rotation(z=-min(j*1.8,19))).T +
                        (1.395+.021*j,.164*(13+j),.055+.007*sin(j)))
            elif 26<=i<35:
                q[:,2] -= .24*((i-25)/10)**2
        elif 54<=i<=67:
            q[:,2] -= min(max(0,q[:,2].min()),.34*np.clip((q[:,1].mean()-1.86)*1.07,0,1))
    if tag.startswith("IdlerL"):
        q[:,2] -= .303
    if tag=="DriverHatch":
        pin = np.array((.344,1.889,1.385))
        q[:] = pin+(q-pin)@np.asarray(rotation(z=-117)).T
    if tag.startswith(("Turret","Cradle","Coax","Emitter","Smoke")):
        q[:] = SEAT+(q-PINTLE)@TURN.T
        if tag in ("Emitter","Cradle","CoaxEmitter"):
            # The trunnions have sheared. The tube slides back through the boot,
            # resting across the missing fender with its muzzle in the dirt.
            joint = SEAT+TURN@(np.asarray(blender(GUN))-PINTLE)
            start = joint+(-.427,.08,.036)
            tip = np.array((-1.958,4.34,.094))
            axis = Vector(tip-start)
            aim = np.asarray(Vector(TURN[:,1]).rotation_difference(axis).to_matrix())
            q[:] = start+(q-joint)@aim.T
            if tag=="Emitter":
                q += (axis.length-GUN[2]+TIP[2])*np.array(axis.normalized())
    return keep


def char(q,tag):
    """Heat falls away either side of the fighting compartment."""
    x,y,z = q.T
    blast = np.exp(-.31*x*x-.52*(y+.14)**2-.79*(z-1.55)**2)
    heat = np.maximum(blast,.83*np.exp(-.21*x*x-.55*(y+.65)**2-.4*(z-2.28)**2))
    if tag.startswith(("Turret","Smoke","Cradle","Coax")):
        heat = np.maximum(heat,.44+.23*np.clip(z-1.4,0,1))
    if tag=="Emitter":
        heat = .59+.13*np.clip(3-y,0,1)
    if tag in ("RivalTank","Detail","DriverHatch"):
        top = np.clip((z-.61)*1.74,0,1)
        corners = np.clip((abs(x)-.69)*1.36,0,1)*np.clip(-y-2.02,0,1)
        heat = np.maximum(heat,.84*top*(1-.89*corners))
    hatch = np.exp(-2.4*x*x-2*(y-1.89)**2-6*(z-1.4)**2)
    heat = np.maximum(heat,hatch)
    tone = .029+.052*heat
    if tag in ("RivalTank","Detail","DriverHatch"):
        tone *= .45+.57*np.clip(abs(x)*.46-y*.16,0,1)
    return np.column_stack((tone,tone*.94,tone*.88,np.minimum(.994,heat*1.44)))


def footprints():
    """Half width and half length of each vehicle as an obstacle in the game, so an
    overhanging boot, barrel or plate must lie low. Company.cs has them the other way round."""
    source = (ROOT/"Assets/Scripts/Simulation/Company.cs").read_text()
    halves = {}
    for row in re.split(r"new\(Role\.",source)[1:]:
        if half:=re.search(r"WreckHalf=new\(([\d.]+)f?,([\d.]+)f?\)",row):
            model = re.search(r'Model="(\w+)"',row)
            halves[model[1] if model else re.match(r"\w+",row)[0]] = float(half[2]),float(half[1])
    return halves


FOOTPRINTS = footprints()
# The T-90M keeps its own hull and turret in this file.
THROWS = {"RivalTank": thrown.Throw(PINTLE,SEAT,TURN,HATCH,race=(1,1,-.014),landing=((.1097,-.3251,2.49),(0,0,-36.3))),
          **thrown.THROWS}
ART = {name:source for source in (burnout,roadwreck,ordwreck,diggerwreck) for name in source.LOSSES}


def running(tag,obj,q,keep,stopped,belt):
    if tag.startswith("Wheel"):
        # Leave one side on its rims. Only the struck front tyre gives way
        # on an otherwise mobile chassis.
        if tag=="Wheel00" or not stopped and obj.location.x<0:
            radius = obj.location.z
            load = radius*(.27 if stopped else .39)
            q[:,2] = np.maximum(.003,q[:,2]-load)
            q[:,0] -= np.clip(1-q[:,2]/.15,0,1)*.032
    elif tag.startswith("PadR") and obj.location.y>0:
        # Numbering winds from the centre of the lower run, around the back.
        # Lay a continuous strip from the first road wheel, bending outwards.
        pitch,count,last = belt
        j = count-int(tag[4:-7])-last
        if j<=0:
            return
        if j<=min(last,14 if stopped else 11):
            bend = .018 if stopped else .043
            angle = j*bend
            q[:] = np.array([v.co[:] for v in obj.data.vertices])@np.asarray(rotation(z=-angle*360/tau)).T
            q += (obj.location.x+pitch*(1-cos(angle))/bend,pitch*(last+sin(angle)/bend),.003-q[:,2].min())
        elif obj.location.y>1.14 or obj.location.z<.42:
            keep[:] = False
        else:
            q[:,2] -= min(.23*obj.location.y**2,q[:,2].min()-.012)


# Rubber is matt and shows no metal. Dried mud makes steel and paint as matt, but metal shows through it.
MATT,METAL = .95,.04
# The tone that tells the player a point is rubber, which burns away over the fire.
RUBBER = 1/255
# Pale ash heaps. All other bare faces are darker.
ASH = .6


def rubber(name,obj):
    """The islands of one part that are painted as rubber."""
    if name not in sheets:
        sheets.clear()
        _,rough,metal = np.moveaxis(np.asarray(Image.open(MODELS/f"Finish{name}_Mask.png").convert("RGB"))[::-1]/255,2,0)
        sheets[name] = np.where(metal<METAL,rough,0)
    sheet = sheets[name]
    mesh = obj.data
    uv = np.empty(2*len(mesh.loops))
    mesh.uv_layers["Paint"].data.foreach_get("uv",uv)
    corner = np.empty(len(mesh.loops),int)
    mesh.loops.foreach_get("vertex_index",corner)
    size = len(sheet)
    x,y = np.clip((uv.reshape(-1,2)*size).astype(int),0,size-1).T
    matt = np.zeros(len(mesh.vertices))
    matt[corner] = sheet[y,x]
    return [ids for ids in islands(mesh) if matt[ids].mean()>MATT]


sheets = {}


def tyre(name,obj):
    """Radius of the steel under a tyre and the islands on it, or None for a wheel without one."""
    soft = rubber(name,obj)
    if not soft:
        return None
    points = np.array([v.co[:] for v in obj.data.vertices])
    radius = np.hypot(points[:,1],points[:,2])
    bead = radius[max(soft,key=len)].min()
    # Some tread blocks are painted a little smoother. They sit outside the bead all the same.
    outside = [ids for ids in islands(obj.data) if radius[ids].min()>=bead-.004]
    steel = np.ones(len(points),bool)
    steel[np.concatenate(outside)] = False
    return radius[steel].max(),outside


def slump(name,rig):
    """How far the hull comes down once its tyres have burnt off the rims."""
    drops = []
    for obj in rig.objects:
        tag = obj.name.split(".")[0].removeprefix(name+"_")
        if obj.type=="MESH" and tag.startswith("Wheel") and not tag.endswith("_LOD1"):
            found = tyre(name,obj)
            if found:
                drops.append(obj.location.z-found[0])
    return min(drops,default=0)


def burn(name,tag,obj,q,keep):
    """What the fire leaves of tyres and mud flaps. Gives the points that burnt away."""
    gone = np.zeros(len(q),bool)
    if tag.startswith(("Pad","Roll","Belt")):
        return gone
    steel,soft = tag.startswith("Wheel") and tyre(name,obj) or (None,rubber(name,obj))
    for ids in soft:
        part = q[ids]
        if steel is not None:
            # A brittle crust and the steel cords stay on the rim.
            y,z = part[:,1]-obj.location.y,part[:,2]-obj.location.z
            r,turn = np.hypot(y,z),np.arctan2(z,y)
            lumps = .5+.28*np.sin(3*turn+11*obj.location.y)+.22*np.sin(7*turn+5*obj.location.x)
            left = np.where(r>steel,steel-.004+(r-steel)*.13*lumps,r)
            left = np.where(z<-.5*r,np.minimum(left,steel),left)
            q[ids,1] = obj.location.y+left*np.cos(turn)
            q[ids,2] = obj.location.z+left*np.sin(turn)
            q[ids,0] = obj.location.x+(part[:,0]-obj.location.x)*.93
        else:
            low,high = part.min(0),part.max(0)
            size = high-low
            if size[2]<.2 or min(size[0],size[1])>.13 or high[2]>1.7:
                continue
            # A hanging flap shrinks up to its bolts, uneven along the edge, and curls.
            hang = (high[2]-part[:,2])/size[2]
            ragged = .3+.13*np.sin(19*part[:,0]+3*low[1])+.07*np.sin(47*part[:,0])
            q[ids,2] = high[2]-size[2]*hang*ragged
            q[ids,1] += .16*size[2]*hang*hang*np.sign(low[1] or 1)
        gone[ids] = True
    return gone & keep


def cinders(p,name,rig,drop,limit):
    """Ash and tyre cords under every wheel that burnt."""
    for obj in rig.objects:
        tag = obj.name.split(".")[0].removeprefix(name+"_")
        if obj.type!="MESH" or not tag.startswith("Wheel") or tag.endswith("_LOD1"):
            continue
        found = tyre(name,obj)
        if not found:
            continue
        steel = found[0]
        x,y,_ = obj.location
        wide = np.ptp([v.co.x for v in obj.data.vertices])*.5
        phase = 7*x+3*y
        rings = []
        for scale,height in ((1,-.012),(.74,.024),(.36,.047)):
            rings.append([(x+(wide+.05)*scale*cos(a)*(1+.17*sin(3*a+phase)),
                           y+steel*1.12*scale*sin(a)*(1+.14*sin(2*a-phase)),drop+height)
                          for a in (tau*i/14 for i in range(14))])
        p.sweep(rings,ASH,ASH)
        # Two bead wires. They lean on the rim or lie slack beside it.
        for side,radius,lean in ((1,steel*1.05,.2),(-1,steel*1.12,.34)):
            loop = []
            for i in range(19):
                a = tau*i/18
                out = np.sign(x)*(wide+.018)*(1 if side>0 else .55)
                h = radius*(1-cos(a))
                loop.append((x+out+np.sign(x)*lean*(radius-.5*h)*.35,y+radius*sin(a)*(1+.05*sin(3*a+phase)),
                             drop+.008+h*(.93 if side>0 else .8)))
            edge = np.asarray(limit)-.012
            p.tube([(*np.clip(point[:2],-edge,edge),point[2]) for point in loop],.0055,.05,n=3)


def grounded(part,skip):
    """Loose pieces among the added faces that lie on the soil."""
    parent = list(range(len(part.verts)))
    def root(i):
        while parent[i]!=i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for i,ids in enumerate(part.faces):
        for v in ids:
            parent[root(v)] = root(ids[0])
    groups = {}
    for i,ids in enumerate(part.faces):
        groups.setdefault(root(ids[0]),[]).append(i)
    height = np.array(part.verts)[:,2] if part.verts else np.empty(0)
    lying = set()
    for faces in groups.values():
        points = {v for i in faces for v in part.faces[i]}
        if height[list(points)].min()<.06 and not skip.intersection(faces):
            lying |= points
    return sorted(lying)


def weather(name,tag,q,stopped,points):
    if stopped:
        return np.zeros((len(q),4))
    if name=="RivalTank" and points[0] is PINTLE:
        return char(q,tag)
    heat = np.zeros(len(q))
    for centre in points:
        if centre is None:
            continue
        delta = (q-centre)*(.51,.53,.64)
        heat = np.maximum(heat,np.exp(-np.sum(delta**2,axis=1)))
    heat = np.clip(heat*1.72+.1*np.clip(q[:,2],0,1),0,1)
    if name=="Tank":
        heat *= np.clip(.5-q[:,1]*.5,.06,1)
    tone = (.041+.024*heat) if name!="RivalIFV" else (.087+.06*heat)
    return np.column_stack((tone,tone*.94,tone*.88,heat))


def unity(q):
    # The live FBX importer reverses the lateral axis.
    return np.asarray(q)[...,[0,2,1]]*(-1,1,-1)


def fixed(q,wide=False):
    scaled = np.rint(unity(q)*4096)
    dtype = '<i4' if wide else '<i2'
    assert np.max(abs(scaled),initial=0)<np.iinfo(dtype).max
    return scaled.astype(dtype)


def patch(obj,source,q,keep,colour,*,subset=False):
    """Key changes by the original point, independent of FBX seam splits and vertex order."""
    # Adjacent pieces can touch at a weld. A shared point belongs to the
    # remaining metal. Triangles with a missing corner are discarded.
    # Long aircraft can extend beyond ±8 m. Preserve the FBX keys at 1/4096 m.
    wide = max(np.max(abs(source),initial=0),np.max(abs(q),initial=0))*4096>=32766.5
    source = fixed(source,wide)
    target = fixed(q,wide)
    missing = np.iinfo(target.dtype).min
    target[~keep] = missing
    order = np.argsort(~keep,kind="stable")
    keys,first,reverse = np.unique(source[order],axis=0,return_index=True,return_inverse=True)
    value = target[order[first]]
    error = value[reverse.reshape(-1)]-target[order]
    assert np.max(abs(error[keep[order]]),initial=0)<=2, obj.name
    styles = np.rint(np.clip(colour[order[first]][:,[0,3]],0,1)*255).astype("u1")
    # Intact surfaces keep the source positions, topology, normals and paint.
    # A small detached piece lists the points it keeps, rather than storing
    # a second copy of every point discarded from the parent casting.
    used = value[:,0]!=missing if subset else np.any(keys!=value,axis=1) | (styles[:,1]>0)
    unique,value,styles = keys[used],value[used],styles[used]
    moved = (unique!=value).any(1)
    name = obj.name.split('.')[0].encode()
    assert len(name)<128
    count = -len(unique) if subset else len(unique)
    header = pack('<ii',-2147483648,count) if wide else pack('<i',count)
    return (pack('<B',len(name))+name+header+unique.tobytes()+
            styles.tobytes()+moved.astype('u1').tobytes()+value[moved].tobytes())


def anchor(model,tag):
    """Surviving joints only. Detached tubes and plates stay with the hull."""
    name = model.vehicle
    if model.art is diggerwreck:
        return diggerwreck.joint(tag)
    for gun in ("BowL","BowR","Roof","Loader"):
        if tag in (gun+"Turret",gun+"Cradle",gun+"Emitter"):
            return gun+"Turret"
    if model.thrown:
        return ""
    if tag=="CommanderHatch" and name=="Badger":
        return "RoofTurret"
    if tag=="Sight" and name in ("RivalAFV","ChinaAFV"):
        return "Cradle"
    if tag=="Sight" and name in ("Tank","RivalTank","ChinaTank","ChinaBadger","ChinaAFT10"):
        return "Sight"
    if model.art is ordwreck and tag.startswith(("Lift","Blade","Leg","Jack")):
        # Rams and supports stay as far out as they were when it was hit.
        return tag
    if tag.startswith(("Emitter","Cradle","Coax","Aux","Tube")):
        # The mortar's rebuilt legs hold it at one angle on its ring.
        if name=="Badger":
            return "Turret"
        return "Cradle"
    if tag.startswith("Smoke") and name=="RivalTOS1A":
        return ""
    if tag.startswith(("Turret","Sight","CommanderHatch","LoaderHatch","GunnerHatch",
                       "Missile","Smoke","Lift")):
        return "Turret"
    return ""


def reference(model,rig,joint):
    # Remove the inspection pose at export. Final bearings come from this
    # vehicle's visible joints, including a secondary ring on a turning parent.
    name = model.vehicle
    if joint=="Stand":
        return np.array(blender(model.loss.mount[0])),np.eye(3)
    pin = np.array(rig.objects[name+"_"+joint].matrix_world.translation)
    roll = 0
    if model.art is diggerwreck or joint in ("BowLTurret","BowRTurret") or (joint=="RoofTurret" and name in ("Badger","FreeIFV")):
        return pin,np.eye(3)
    ring,_,yaw,dip = model.loss.mount
    if model.art is roadwreck:
        yaw,roll,dip = roadwreck.mount_angles(model.loss,model.stopped)
    centre = np.asarray(blender(ring))
    pin = centre+np.asarray(rotation(y=roll,z=yaw))@(pin-centre)
    return pin,np.asarray(rotation(x=dip if joint=="Cradle" else 0,y=roll,z=yaw))


def surface(stream,pieces,part,q,extra,plane):
    stream.write(pack('<if',len(pieces),plane))
    for piece in pieces:
        stream.write(piece)
    stream.write(pack('<i',len(extra)))
    for i in extra:
        ids,tone = part.faces[i],part.finishes[i]
        stream.write(pack('<BB',len(ids),round(255*tone)))
        stream.write(fixed(q[list(ids)]).tobytes())


def wreck(model,rig,material,group,turret,far,stream,mounted):
    """Only attached rotating parts need a separate surface in the player."""
    vehicle = model.vehicle
    pieces = {"":[]}
    name = model.name+("_Turret" if turret else "")+("_LOD1" if far else "")
    vertices,faces,uv,colour,smooth,arm = [],[],[],[],[],[]
    if model.thrown:
        _,seat,turn,_,(radius,height,plane),*_ = THROWS[vehicle]
    drop = model.drop
    belt = None
    if not model.thrown and "pitch" in rig:
        pitch = rig["pitch"]
        count = 1+sum("_PadR" in o.name for o in rig.objects)
        last = max(o.location.y for o in rig.objects if "_RollR" in o.name)
        belt = (pitch,count,round(last/pitch))
    for obj in rig.objects:
        tag = obj.name.split(".")[0].removeprefix(vehicle+"_")
        if obj.type!="MESH" or tag in ("Breach","Debris","FreightRow","Running_LOD1"):
            continue
        if model.thrown:
            if tag in ("Sight","CommanderHatch","GunnerHatch") or tag.startswith(("Loader","RoofTurret","RoofCradle","RoofEmitter")):
                continue
            if turret!=thrown.turret(vehicle,tag):
                continue
        if far and tag in ("Detail","Turret_Detail"):
            continue
        mesh = obj.data
        # Single precision whichever Blender and NumPy bake, or points near a cut fall on either side of it.
        q = np.array([obj.matrix_world@v.co for v in mesh.vertices],np.float32)
        source = q.copy()
        if model.thrown:
            keep = damage(tag,obj,q) if vehicle=="RivalTank" else thrown.damage(vehicle,tag,obj,q)
        else:
            keep = model.art.damage(vehicle,tag,obj,q,model.stopped)
            if not drop or not tag.startswith("Wheel"):
                running(tag,obj,q,keep,model.stopped,belt)
        if not keep.any():
            continue
        if drop and not tag.startswith("Wheel") and tag not in (vehicle,"Detail") and q[keep,2].min()<.08:
            # It already lies on the soil and the hull comes down to it.
            q[:,2] += drop
        if model.stopped or model.loss.unburnt:
            burnt = np.zeros(len(q),bool)
        else:
            burnt = burn(vehicle,tag,obj,q,keep)
            for ids in lettering(obj):
                keep[ids] = False
            if drop:
                # Steps, tanks and lockers that hang lower than the rims bend up where they meet the soil.
                q[:,2] = np.maximum(q[:,2],drop+.004)
        paint = weather(vehicle,tag,q,model.stopped,model.points)
        paint[burnt] = (RUBBER,0,0,1)
        if stream is not None:
            joint = "" if turret else anchor(model,tag)
            attached = keep
            if vehicle=="FreeWarden" and not model.stopped and tag=="Detail":
                # The post and three stays span the bed and fork. Their four
                # sockets stay bolted to the bed when the stand breaks free.
                stand = np.zeros_like(keep)
                floor = roadwreck.hzj79.FLOOR
                neck = roadwreck.hzj79.RING[1]
                legs = 0
                for ids in islands(mesh):
                    _,y,z = source[ids].T
                    if y.max()<-.7 and floor-.001<=z.min()<floor+.04 and z.max()>neck-.15:
                        stand[ids] = True
                        legs += 1
                assert legs==4 and keep[stand].all(), "pickup pedestal"
                pieces["Stand"] = [patch(obj,source,q,stand,paint,subset=True)]
                attached = keep & ~stand
            # One casting can contain both fallen and attached rocket cases.
            if joint and tag.startswith(("Emitter","Smoke")):
                down = keep & (q[:,2]<.4+drop)
                if down.any():
                    pieces[""].append(patch(obj,source,q,down,paint))
                    attached = keep & ~down
            if attached.any():
                pieces.setdefault(joint,[]).append(patch(obj,source,q,attached,paint))
        remap = np.cumsum(keep)-1+len(vertices)
        vertices.extend(q[keep])
        arm.extend([model.art is diggerwreck and diggerwreck.swings(vehicle,tag)]*int(keep.sum()))
        colour.extend(paint[keep])
        source_uv = mesh.uv_layers["Paint"].data
        for poly in mesh.polygons:
            ids = list(poly.vertices)
            if not keep[ids[0]]:
                continue
            if turret and tag=="Turret" and all(abs(mesh.vertices[i].co.z-plane)<.001 for i in ids):
                continue
            if poly.use_smooth:
                smooth.append(len(faces))
            faces.append(remap[ids].tolist())
            uv.extend(source_uv[i].uv[:] for i in poly.loop_indices)

    if turret:
        part = bearing(far)
    elif model.thrown:
        part = deck(far) if vehicle=="RivalTank" else thrown.deck(vehicle,far)
    else:
        part = model.art.deck(vehicle,far,model.stopped)
    if drop and not turret:
        lying = grounded(part,set(getattr(part,"turning",()))|set(getattr(part,"raised",())))
        for i in lying:
            part.verts[i] = (*part.verts[i][:2],part.verts[i][2]+drop)
        cinders(part,vehicle,rig,drop,model.limit)
    extra = len(part.uvs)-2*len(part.faces)
    q = np.array(part.verts)
    if turret:
        q = seat+(q*(radius,radius,height))@turn.T
    if stream is not None:
        moving = getattr(part,"turning",range(len(part.faces)) if model.loss.cab else range(0))
        top = getattr(part,"top","Cab" if model.loss.cab else "Turret")
        raised = getattr(part,"raised",range(0))
        extras = {joint:[] for joint in pieces}
        for i in range(len(part.faces)):
            extras["Cradle" if i in raised else top if i in moving else ""].append(i)
        for joint,changes in pieces.items():
            if joint:
                pin,turn = reference(model,rig,joint)
                key = joint.encode()
                # Passenger and truck fires stay on the chassis. An excavator's
                # cab carries both vents, a retained turret just the magazine.
                fire = joint==model.loss.vent
                mounted.write(pack('<B',len(key))+key)
                mounted.write(pack('<?9f',fire,*unity(pin),*unity(-turn[:,1]),*unity(turn[:,2])))
            surface(mounted if joint else stream,changes,part,q,extras[joint],plane if turret else 0)
    for ids,value in zip(part.faces,part.finishes,strict=True):
        faces.append(range(len(vertices),len(vertices)+len(ids)))
        vertices.extend(q[list(ids)])
        uv.extend([(.5,.5)]*len(ids))
        colour.extend([(value,value*.93,value*.83,1.)]*len(ids))
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices,[],faces)
    assert not data.validate(verbose=True)
    for i in smooth:
        data.polygons[i].use_smooth = True
    data.uv_layers.new(name="Paint").data.foreach_set("uv",np.array(uv,'f').ravel())
    data.color_attributes.new(name="Scorch",type="FLOAT_COLOR",domain="POINT").data.foreach_set("color",np.array(colour,'f').ravel())
    obj = bpy.data.objects.new(name,data)
    group.objects.link(obj)
    data.materials.append(material)
    q = np.array([v.co[:] for v in obj.data.vertices])
    # The arm reaches past the hull wherever its last stroke ended, as it did while it dug.
    arm = np.array(arm+[False]*(len(q)-len(arm)))
    high = clearance(model,q,obj.data.edges,~arm)
    if turret:
        other,angles = THROWS[vehicle].landing
        clearance(model,np.asarray(other)+(q-seat)@np.asarray(rotation(*angles)).T,obj.data.edges)
        # Store the shape in turret space. The object transform is its landing
        # pose. Both landings rotate this same shape without reflecting the hull.
        pose = Matrix.Translation(seat)@Matrix(turn).to_4x4()
        obj.data.transform(pose.inverted())
        obj.matrix_world = pose
    if far:
        bpy.context.view_layer.objects.active = obj
        m = obj.modifiers.new("Distant","DECIMATE")
        m.ratio = .36
        bpy.ops.object.modifier_apply(modifier=m.name)
    print("WRECK",name,len(obj.data.loop_triangles),"added",extra,"extents",high,flush=True)
    return obj,extra


def clearance(model,q,edges,part=slice(None)):
    # A long barrel can cross the footprint between two rings. Check the cut
    # through the edges at step height as well as every vertex above it.
    ends = np.array([e.vertices[:] for e in edges])
    a,b = q[ends[np.isin(ends[:,0],np.arange(len(q))[part])]].transpose(1,0,2)
    q = q[part]-(0,0,model.drop)
    a,b = a-(0,0,model.drop),b-(0,0,model.drop)
    cut = (a[:,2]>.4)!=(b[:,2]>.4)
    a,b = a[cut],b[cut]
    rim = a+(b-a)*((.4-a[:,2])/(b[:,2]-a[:,2]))[:,None]
    high = abs(np.vstack((q[q[:,2]>.4],rim))[:,:2]).max(0)
    assert (high<=model.limit).all() and q[:,2].min()>-.019,(model.name,high,model.limit,q[:,2].min())
    return high


class Wreck(Model):
    def __init__(self,vehicle,kind):
        super().__init__(vehicle+kind)
        self.vehicle = vehicle
        self.art = ART[vehicle]
        self.limit = np.asarray(self.loss.limit or next(half for name,half in FOOTPRINTS.items() if vehicle.endswith(name)))
        self.thrown = vehicle in THROWS and kind=="Wreck"
        self.stopped = kind=="Stopped"
        self.drop = 0
        self.points = (THROWS[vehicle].pivot,THROWS[vehicle].hatch,None) if self.thrown else self.loss.points

    @property
    def loss(self):
        return self.art.LOSSES[self.vehicle]

    def assemble(self,paint,group,stream=None):
        with bpy.data.libraries.load(str(ROOT/"Art/Vehicles"/(self.vehicle+".blend"))) as (_,source):
            source.collections = [self.vehicle]
        rig = source.collections[0]
        scene = bpy.context.scene
        scene.collection.children.link(rig)
        bpy.context.view_layer.update()
        if not (self.stopped or self.thrown or self.loss.unburnt):
            self.drop = slump(self.vehicle,rig)
        if stream is not None:
            # Eight marks a hull that comes down, followed by how far in metres.
            kind = 0 if self.stopped else 2 if self.thrown else 1
            stream.write(pack('<Bf',kind+8,self.drop) if self.drop else pack('<B',kind))
            for point in self.points:
                stream.write(pack('<3f',*unity((0,0,0) if point is None else point)))
            if self.thrown:
                _,seat,turn,_,_,(other,angles),*_ = THROWS[self.vehicle]
                for position,matrix in ((seat,turn),(other,np.asarray(rotation(*angles))@turn)):
                    stream.write(pack('<9f',*unity(position),*unity(-matrix[:,1]),*unity(matrix[:,2])))
        material = paint("Finish"+self.vehicle)
        mounted = BytesIO()
        for far in ((False,True) if stream is None else (False,)):
            total = 0
            for turret in range(1+int(self.thrown)):
                obj,added = wreck(self,rig,material,group,bool(turret),far,stream,mounted)
                total += added
                obj.hide_render = far
            print(self.name,"far" if far else "near","extra",total,flush=True)
        if stream is not None:
            stream.write(mounted.getvalue())
        scene.collection.children.unlink(rig)
        if not self.stopped:
            for key,point in zip(("Ring","Hatch","Vent"),self.points,strict=True):
                if point is not None:
                    mark = bpy.data.objects.new(self.name+"_"+key,None)
                    mark.location = point
                    group.objects.link(mark)


def breaks(vehicle):
    """Whether it leaves a wreck. An aircraft's row names the script that breaks it."""
    if loss:=VEHICLES[vehicle].loss:
        module = import_module(loss)
        ART[vehicle] = getattr(module,"RotorLoss",lambda:module)()
    return vehicle in ART


def export(vehicle,folder=MODELS):
    from bake import Paints
    assert breaks(vehicle),vehicle
    for kind in (("Stopped","Burnt","Wreck") if vehicle in THROWS else ("Stopped","Wreck")):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        model = Wreck(vehicle,kind)
        stream = BytesIO()
        group = bpy.data.collections.new(model.name)
        bpy.context.scene.collection.children.link(group)
        model.assemble(Paints(),group,stream)
        data = zlib.compress(stream.getvalue(),6,wbits=-15)
        (folder/(model.name+".bytes")).write_bytes(data)
        print("PATCH",model.name,len(data),flush=True)
