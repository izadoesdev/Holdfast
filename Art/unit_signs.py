"""Orthographic unit signs. Run in Blender with the bake dependencies and OpenCV.

blender -b --factory-startup --python-exit-code 1 -P Art/unit_signs.py -- OUT
Writes standalone white-on-transparent art. Nothing is packed into the HUD.
"""
import csv
from pathlib import Path
import sys

import bpy
import cv2 as cv
import numpy as np
from PIL import Image, ImageDraw
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components

sys.path.insert(0, str(Path(__file__).resolve().parent))
from bake import deploy_battery
from machines import AID_TRACE, GUN_CARRIERS, HELICOPTERS, TUBES, district, models
from mesh import MODELS
from marks import FACTIONS

cv.setNumThreads(1)
CREW = ("Line", "Guard", "GuardHeavy", "GuardLight", "Sniper", "AntiArmor", "AirDefense", "Specialist", "SpecialistHeavy")
LAND = ("Tank", "IFV", "AFV", "Warden", "Mole", "FieldBus", "Hauler", "Ambulance")
LIGHT = "AntiArmorLight"


def import_model(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(MODELS/(name+".fbx")), use_anim=False)
    bpy.context.view_layer.update()
    group = bpy.context.scene.collection
    if name in GUN_CARRIERS and not name.endswith("SPG9"):
        # The portrait builder expects flat world-space pivots, not FBX parents.
        group = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(group)
        for obj in list(bpy.context.scene.objects):
            m = obj.matrix_world.copy()
            obj.parent = None
            obj.matrix_world = m
            group.objects.link(obj)
        deploy_battery(group)
        bpy.context.view_layer.update()
    return group.objects


def points(verts):
    xyz = np.empty((len(verts),3), np.float32)
    verts.foreach_get("co", xyz.ravel())
    return xyz


def geometry(name):
    """Keep semantic layers until print size is known. Y points to the muzzle, Z up."""
    data = {}
    for obj in import_model(name):
        tag = obj.name.removeprefix(name+"_")
        if obj.name.endswith(("_LOD1","_Breach","_Debris","_Site","_Frame")):
            continue
        matrix = np.array(obj.matrix_world, np.float32)
        if tag.endswith(("Cradle","Emitter")) or tag in ("Rotor","TailRotor","RotorUpper"):
            data["@"+tag] = matrix[:3,3]
        if obj.type != 'MESH':
            continue
        # A light launcher is a file of its own. Draw it unfolded, with its grenade.
        if name.endswith(LIGHT) and tag.split(".")[0] not in ("Ready","Round"):
            continue
        mesh = obj.data
        xyz = points(mesh.vertices)
        mesh.calc_loop_triangles()
        indices = np.empty((len(mesh.loop_triangles),3),np.int32)
        mesh.loop_triangles.foreach_get("vertices",indices.ravel())
        if name.endswith(CREW):
            prop = obj.vertex_groups["Prop"].index
            on_gun = np.array([any(g.group==prop and g.weight>.9 for g in v.groups) for v in mesh.vertices])
            indices = indices[on_gun[indices].all(1)]
            keys = mesh.shape_keys.key_blocks
            if "MagazineOut" in keys:
                moving = np.linalg.norm(points(keys["MagazineOut"].data)-xyz, axis=1)>.0001
                data["Magazine"] = xyz[indices[moving[indices].any(1)]] @ matrix[:3,:3].T + matrix[:3,3]
                indices = indices[~moving[indices].any(1)]
            if "BipodOut" in keys:
                xyz = points(keys["BipodOut"].data)
        triangles = xyz[indices] @ matrix[:3,:3].T + matrix[:3,3]
        if name.endswith("MortarTube"):
            # The three ammunition cans are beside the weapon in the deployed mesh.
            triangles = triangles[triangles[:,:,0].mean(1)<.418]
        if len(triangles):
            data[tag] = triangles
    return data


def components(tri):
    """Joined FBX parts still have separate shells. Weld across UV cuts first."""
    _,ids = np.unique(np.rint(tri.reshape(-1,3)*1e4).astype(np.int32),axis=0,return_inverse=True)
    a,b,c = ids.reshape(-1,3).T
    edges = coo_matrix((np.ones(2*len(a)),(np.r_[a,b],np.r_[b,c])),shape=(ids.max()+1,)*2)
    labels = connected_components(edges,directed=False)[1][a]
    order = labels.argsort()
    return np.split(tri[order],np.flatnonzero(np.diff(labels[order]))+1)


def bank(tri):
    """Keep the repeated barrels in front of their backing plate, ordered by depth."""
    # A tube has two equal transverse radii, even when pointing up and out.
    round_parts = []
    for p in components(tri):
        a,b,length = np.linalg.eigvalsh(np.cov(p.reshape(-1,3).T))
        if a>.8*b and length>4*b:
            round_parts.append((length,p))
    longest = max(t for t,_ in round_parts)
    barrels = [p for size,p in round_parts if size>.5*longest]
    barrels.sort(key=lambda p:p[:,:,0].mean(),reverse=True)
    return {"body":tri, **{f"Bank{i}":p for i,p in enumerate(barrels)}}


def missile(tri):
    # Project the fins flat. The cross section is otherwise almost a straight line.
    p = tri.copy()
    low,high = bounds(p.reshape(-1,3))
    dz = p[:,:,2]-(low[2]+high[2])*.5
    r = np.median(abs(dz))
    p[:,:,2] += np.sign(dz)*np.maximum(abs(dz)-r,0)*1.8
    return p


def rocket(tri):
    # The pods model only the covers. Use the exposed store's nose and tail,
    # with the rear fins unfolded and no forward wings, for the rocket symbol.
    p = tri.copy()
    low,high = bounds(p.reshape(-1,3))
    centre = (high[2]+low[2])*.5
    dz = p[:,:,2]-centre
    length = high[1]-low[1]
    r = abs(dz[np.ptp(p[:,:,1],axis=1)>length/2]).max()
    tail = p[:,:,1].max(axis=1,keepdims=True)<low[1]+.3*length
    p[:,:,2] = centre+.55*np.clip(dz,-r,r)+tail*np.sign(dz)*np.maximum(abs(dz)-r,0)*4.5
    return p


def enclosed(feed):
    # Only the shroud shows on the vehicle. Crop the infantry gun to the
    # receiver and barrel, turning its belt box broadside for the shared sign.
    from gunteams import PK, PK_BOX
    tri = next(t for k,t in feed.items() if k!="Magazine")
    body = tri[tri[:,:,1].mean(1)>0].copy()
    body[:,:,2] = np.clip(body[:,:,2],0,PK*1.65)
    barrel = body[:,:,1]>.44
    body[:,:,2][barrel] = np.clip(body[:,:,2][barrel],PK*.72,PK*1.28)
    box = feed["Magazine"][:,:,(1,0,2)].copy()
    box[:,:,1] -= PK_BOX[0]+PK_BOX[2]
    box[:,:,2] = np.minimum(box[:,:,2],0)
    return {"body":body,"Magazine":box}


def stations(name,data,coax,rounds):
    """The rig splits all moving stations, including the paired bow guns and rails."""
    for stem in ("","Roof","Loader","Coax","BowL","BowR","Aux"):
        tip = stem+"Emitter"
        if tip not in data:
            continue
        if stem in ("Coax","BowL","BowR"):
            yield name+"_"+stem,coax
            continue
        gun = {"body":data[tip]}
        pivot = stem+"Cradle"
        if pivot in data:
            gun["Magazine"] = data[pivot]
        yield name+"_"+(stem or "Main"),gun
    if "SmokeL" in data:
        yield name+"_Smoke",bank(data["SmokeL"])
    aircraft = name in HELICOPTERS and "Store0" in data
    if aircraft:
        if "RocketL00" in data:
            yield name+"_Aux",rounds["rocket"]
    elif "MissileL" not in data:
        return
    for side in "LR":
        rail = "Missile"+side
        store = data["Store0" if aircraft else rail]
        _,length,height = np.ptp(store.reshape(-1,3),axis=0)
        # The release joint on a sealed tube holds just its end cap.
        if length<height:
            mark = rounds["missile"]
        elif aircraft:
            mark = {"body":missile(store)}
        else:
            mark = {"body":data[rail+"Cradle"],"Magazine":store}
        yield name+"_"+rail,mark


def designs():
    from sign_stores import air_defence, stores
    # Read the complete infantry prop, including its detachable feed.
    for suffix in FACTIONS:
        for role in (*CREW,"MortarTube"):
            name = suffix.removeprefix("_")+role
            if role=="AirDefense" or (role in ("GuardLight","SpecialistHeavy") and not (MODELS/(name+".fbx")).exists()):
                continue
            data = geometry(name)
            yield name,data
            if name=="FreeGuardHeavy":
                coax = enclosed(data)
    for suffix in FACTIONS:
        name = suffix.removeprefix("_")+LIGHT
        yield name,geometry(name)
    apache = geometry("Apache")
    rounds = {"missile":{"body":missile(apache["Store0"])}, "rocket":{"body":rocket(apache["Store0"])}}
    vehicles = (*models(),*models(True),*district())
    for model in vehicles:
        name = model.name
        if not name.endswith(LAND) and name not in HELICOPTERS and name not in GUN_CARRIERS:
            continue
        data = apache if name=="Apache" else geometry(name)
        yield name,data
        yield from stations(name,data,coax,rounds)
        if name=="Apache":
            # No separate exterior part on either gun-launched missile.
            for alias in ("Missile","RivalTank_Tube","RivalIFV_Tube"):
                yield alias,rounds["missile"]
    yield from stores()
    yield from air_defence()


def family(name):
    if name.endswith(("Specialist","SpecialistHeavy")):
        return "Line"
    if name.endswith("GuardLight"):
        return "Guard"
    if name in HELICOPTERS:
        return "Transport" if "Passenger" in HELICOPTERS[name].seats else "Attack"
    if name in GUN_CARRIERS and name not in ("FreeBranik","FreeSPG9"):
        return "Battery"
    if name in ("FreeBranik","FreeSPG9","FreeWarden"):
        return "AFV"
    # The rifle squad's launcher is drawn to the scale of the team's.
    if name.endswith(LIGHT):
        return "AntiArmor"
    return next((k for k in (*LAND,*CREW,"MortarTube") if name.endswith(k)),name)


def bounds(points):
    return points.min(0), points.max(0)


def profile(name,data):
    """Separate parts that overlap in the line of sight before reducing the outline."""
    layers, discs, lines = {}, [], []
    for key,tri in data.items():
        if key.startswith(("@","Arm","Freight","Bench","Mast","Pilot","Chief","Gunner_","Copilot","Rocket","Bow_Detail")):
            continue
        tag = key.removesuffix("_Detail")
        if tag.startswith("Bank"):
            layer = tag
        elif tag.startswith(("Pad","Belt")):
            layer = "track"
        elif tag.startswith(("Roll","Idler","DriveL","DriveR","Wheel","NoseWheel","TailWheel")):
            lo,hi = bounds(tri.reshape(-1,3)[:,1:])
            if tag.endswith("R") or tag.startswith(("RollR","Wheel1")):
                continue
            discs.append(((lo+hi)/2,(hi-lo).mean()/2))
            continue
        elif tag.startswith(("Blade","UpperBlade")) and name in HELICOPTERS:
            continue
        elif tag=="TailRotor":
            layer = "tail"
        elif tag=="Store0" and name in HELICOPTERS:
            # Keep the original stores in the large aircraft silhouette.
            layers["store"] = [tri[:,:,1:]]
            layer = "body"
        elif tag.endswith("Glass"):
            # A digger's cab is mostly glass. Its posts alone would fall apart at row size.
            layer = "glass" if family(name)!="Mole" else "body" if tag=="Glass" else "Cab"
        elif tag=="Cab" and "Glass" in data:
            # The post of a backhoe goes with its arm.
            layer = "Boom"
        elif tag in ("CabDoorL","SideDoorL","Slider","SliderL","DoorGunner","DoorPilot"):
            layer = tag
        elif tag.startswith(("CabDoorR","SideDoorR","SliderR")):
            continue
        elif tag in ("Cab","Boom","Stick","Bucket","Canopy","Magazine"):
            layer = tag
        elif tag.startswith(("RoofEmitter","RoofCradle","RoofTurret","LoaderEmitter","LoaderTurret","LoaderCradle")):
            layer = "roof"
        elif tag.startswith(("Turret","CommanderHatch","GunnerHatch","Smoke","Sight","Missile",
                             "Cradle","Emitter","LoaderHatch","Coax","Aux","Tube")):
            layer = "mount"
        else:
            layer = "body"
        layers.setdefault(layer,[]).append(tri[:,:,1:])
    if name in HELICOPTERS:
        rotor = data["@Rotor"]
        radius = np.linalg.norm(data["Blade0"].reshape(-1,3)[:,:2]-rotor[:2],axis=1).max()
        tip = np.array([radius,0])
        lines.append(("rotor",rotor[1:]-tip,rotor[1:]+tip))
    if name not in TUBES:
        for stem in ("","Roof","Loader","Aux"):
            a = data.get("@"+stem+"Cradle",data.get("@Cradle"))
            b = data.get("@"+stem+"Emitter")
            if stem=="Aux" and name in HELICOPTERS:
                continue
            if a is not None and b is not None and np.linalg.norm(b-a)>.35:
                lines.append(("roof" if stem in ("Loader","Roof") else "mount",a[1:],b[1:]))
    layers = {k:np.concatenate(v) for k,v in layers.items()}
    cloud = [t.reshape(-1,2) for t in layers.values()]
    cloud.extend(np.array([centre-r,centre+r]) for centre,r in discs)
    cloud.extend(np.array([a,b]) for _,a,b in lines)
    lo,hi = bounds(np.concatenate(cloud))
    return layers,discs,lines,lo,hi


def kernel(r):
    return cv.getStructuringElement(cv.MORPH_ELLIPSE,(2*r+1,2*r+1))


def smooth(mask,r):
    return cv.morphologyEx(mask,cv.MORPH_CLOSE,kernel(r))


def clean(mask,r):
    return cv.morphologyEx(mask,cv.MORPH_OPEN,kernel(r))


def simplify(mask,tolerance,solid=False):
    result = np.zeros_like(mask)
    contours,_ = cv.findContours(mask,cv.RETR_EXTERNAL if solid else cv.RETR_LIST,cv.CHAIN_APPROX_SIMPLE)
    polys = [cv.approxPolyDP(c,tolerance,True) for c in contours if cv.contourArea(c)>6*tolerance**2]
    if polys:
        cv.drawContours(result,polys,-1,255,cv.FILLED)
    return result


def sign(name,parts,span,size):
    layers,discs,lines,lo,hi = parts
    if name.endswith(LIGHT):
        name = name.removesuffix("Light")
    # Keep the minimum ink and the clear gap in screen pixels, independent of hull length.
    small = size==28
    u = 12 if small else 6
    gap = round(u*(.94 if small else 1.8))
    weight = round(u*(1.5 if small else 2.2))
    scale = (size-2)*u/span
    pad = u*4
    w,h = np.ceil((hi-lo)*scale).astype(int)+pad*2
    blank = np.zeros((h,w),np.uint8)
    def px(p):
        return np.rint((np.asarray(p)-[lo[0],hi[1]])*[scale,-scale]+pad).astype(np.int32)
    def mask(key,faces=None):
        plate = Image.new("L",(w,h))
        draw = ImageDraw.Draw(plate)
        for face in px(layers[key] if faces is None else faces).reshape(-1,6).tolist():
            draw.polygon(face,255)
        return np.array(plate)
    def overlay(back,front):
        return (back & ~cv.dilate(front,kernel(gap))) | front
    def shape(key):
        m = smooth(mask(key),gap//2)
        m = clean(m,max(1,round(gap*.48)))
        return simplify(m,gap*.33,True)
    def stroke(out,a,b,width):
        cv.line(out,tuple(px(a)),tuple(px(b)),255,width-1)
    def centre_circle(out,p,r,fill):
        cv.circle(out,tuple(px(p)),int(round(r)),fill,-1)

    def station():
        if name.endswith("_Smoke"):
            body = shape("body")
            for key in layers:
                if key.startswith("Bank"):
                    body = overlay(body,shape(key))
            return body
        # Gun assemblies already come apart around the moving joint.
        # Thicken the bore before simplifying so the muzzle stays attached.
        gun = small and name.endswith("Tank_Main")
        if gun:
            # Enlarge the sleeve and bore evacuator across the bore only.
            tube = layers["body"].copy()
            height = tube[:,:,1]
            height += height - (height.min()+height.max())/2
            body = mask("body",tube)
        else:
            body = mask("body")
            if small:
                body = cv.dilate(body,kernel(weight//3))
        body = simplify(smooth(body,gap//2),gap*.20,True)
        if "Magazine" in layers:
            cradle = shape("Magazine")
            if gun:
                # Keep both ends of the gun legible after reduction to the weapon row.
                cradle = cv.dilate(cradle, np.ones((2*weight+1,1),np.uint8))
                x,_,width,_ = cv.boundingRect(body)
                muzzle = body[:,x+width-2*weight:]
                muzzle[:] = cv.dilate(muzzle, np.ones((2*gap+1,1),np.uint8))
            body = smooth(body|cradle,gap//2) if small else overlay(cradle,body)
        return body

    def handheld():
        body = mask("body")
        belt = name.endswith(("Guard","GuardHeavy","GuardLight"))
        rifle = weapon and not name.endswith(("AntiArmor","AirDefense"))
        if weapon:
            body = cv.dilate(body,kernel(round(.3*u if small else .22*u)))
            if rifle:
                from arms import BORE
                stroke(body,(0,BORE),(hi[0]-.5*weight/scale,BORE),weight)
                if small and belt:
                    # The two legs coincide in a side view. Keep both feet readable at 40 px.
                    leg = layers["body"].reshape(-1,2)
                    foot = leg[leg[:,1]<lo[1]+weight/scale]
                    pivot = np.array([min(np.median(foot[:,0]),hi[0]-2.4*weight/scale),BORE])
                    body[px([0,0])[1]:,px([pivot[0]-weight/scale,0])[0]:] = 0
                    for s in (-1,1):
                        tip = (pivot[0]+s*1.8*weight/scale,lo[1])
                        stroke(body,pivot,tip,weight)
                elif small and name.endswith("Sniper"):
                    # Give the scope a clear line above the rifle at row size.
                    high = layers["body"].reshape(-1,2)
                    sight = high[high[:,1]>BORE+.6*(hi[1]-BORE)]
                    a,b = bounds(sight)
                    y = max(hi[1],BORE+(2*weight+gap)/scale)
                    stroke(body,((a[0]+b[0])*.5,BORE),((a[0]+b[0])*.5,y),weight)
                    stroke(body,(a[0],y),(b[0],y),weight)
        body = simplify(clean(smooth(body,gap//2),gap//5),gap*.23,small and weapon)
        if "Magazine" in layers:
            mag = layers["Magazine"]
            if small and rifle:
                # Keep the magazine clear of the trigger guard. Box feeds get a broader base.
                seat = mag.reshape(-1,2).max(0)
                mag = seat+(mag-seat)*([1.65,1.27] if belt else [1,1.38])
            mag = smooth(mask("Magazine",mag),gap//2)
            sling = name.endswith("AirDefense")
            if sling:
                # Keep the thin strap, and the daylight between it and the tube.
                mag = cv.dilate(mag,kernel(gap//3))
            mag = simplify(mag,gap*.25,not sling)
            if small and weapon:
                if rifle:
                    mag = cv.dilate(mag,kernel(gap//4))
                    mag[:px([0,0])[1]] = 0
                body = smooth(body|mag,gap//2)
            elif name.endswith(("AntiArmor","AirDefense")):
                body = overlay(mag,body)
            else:
                body = overlay(body,mag)
        return body

    def chassis():
        body = shape("body")
        if small:
            body = cv.dilate(body,kernel(round(u*.2)))
        if "track" in layers:
            track = blank.copy()
            cv.fillConvexPoly(track,cv.convexHull(px(layers["track"]).reshape(-1,2)),255)
            track = simplify(track,.17*gap,True)
            if not small:
                track &= ~cv.erode(track,kernel(round(gap*1.30)))
                for p,r in discs:
                    radius = r*scale
                    centre_circle(track,p,radius,255)
                    if radius>=gap*1.65:
                        centre_circle(track,p,radius*.39,0)
            axles = np.array([p[1] for p,r in discs])
            rim = px([0,np.median(axles)+np.median([r for p,r in discs])*.74])[1]
            body[rim:] = 0
            if small:
                track = np.roll(track,gap,axis=0)
            body = overlay(track,body)
        return body

    def wheels(body):
        tyres = blank.copy()
        for p,r in discs:
            radius = max(r*scale,weight*.65)
            centre_circle(tyres,p,radius,255)
            if radius>1.28*gap and not small:
                centre_circle(tyres,p,radius*.43,0)
                if radius>gap*3:
                    centre_circle(tyres,p,radius*.2,255)
        return body|tyres if air else overlay(body,tyres)

    def doors(body):
        if "Canopy" in layers:
            body = overlay(body,shape("Canopy"))
        for key in ("CabDoorL","SideDoorL","Slider","SliderL","DoorGunner","DoorPilot"):
            if key not in layers:
                continue
            door = shape(key)
            if not air and door.any():
                outline = cv.convexHull(cv.findNonZero(door))
                door = cv.fillConvexPoly(blank.copy(),cv.approxPolyDP(outline,gap*.44,True),255)
            if not door.any():
                continue
            if not small:
                body = overlay(body,door)
            else:
                body |= door
            if not air and key.endswith("DoorL"):
                x,y,dw,dh = cv.boundingRect(door)
                glass = cv.erode(door,kernel(max(round(gap*.75),round(dw*.12))))
                glass[y+round(.52*dh):] = 0
                body &= ~clean(glass,gap//3)
        if "glass" in layers and (air or name.endswith("Bus")):
            glass = simplify(clean(smooth(mask("glass"),gap//2),gap//2),gap*.3)
            body &= ~(glass & cv.erode(body,kernel(gap)))
        if "Cab" in layers:
            body = overlay(body,shape("Cab"))
        arm = [shape(key) for key in ("Boom","Stick","Bucket") if key in layers]
        if arm and small:
            # One bent arm at row size. Gaps at the pins would cut it into crumbs.
            arm = [smooth(np.maximum.reduce(arm),gap//2)]
        for part in arm:
            body = overlay(body,part)
        return body

    def turret(body):
        mount = blank.copy()
        for station in ("mount","roof"):
            if station not in layers:
                continue
            gun = shape(station)
            for key,a,b in lines:
                if key==station:
                    stroke(gun,a,b,weight)
            mount = (mount|gun) if small else overlay(mount,gun)
        if mount.any():
            if small and not air:
                mount = np.roll(mount,-gap,axis=0)
                mount = cv.dilate(mount,kernel(round(.15*u)))
            body = overlay(body,mount)
        return body

    def pulse(body):
        d = layers["CabDoorL"].reshape(-1,2)
        for key in ("SideDoorL","Slider","SliderL"):
            if key in layers:
                d = layers[key].reshape(-1,2)
        centre = (lo[0]+d[:,0].min())/2
        width = (d[:,0].min()-lo[0])*(.72 if small else .45)
        tr = (np.array(AID_TRACE)-128)*width/256
        x = px([centre,0])[0]
        yy = np.where(body[:,x])[0]
        tr[:,0] = x+tr[:,0]*scale
        tr[:,1] = yy[0]+.32*(yy[-1]-yy[0])+tr[:,1]*scale*(.85 if small else .73)
        cv.polylines(body,[tr.round().astype(np.int32)],False,0,max(gap,round(width*scale*.06)))

    def helicopter(body):
        if small and "SliderL" in layers:
            # Read the cabin from the door and windows. Reserve one clear doorway.
            a,b = bounds(layers["SliderL"].reshape(-1,2))
            low,high = bounds(layers["glass"].reshape(-1,2))
            centre = px((a+b)*.5)
            height = max(round((b[1]-a[1])*scale),2*gap)
            x,y = centre
            left = min(px(low)[0],x-3*gap)
            right = px(high)[0]
            cv.rectangle(body,(left,y-height),(right-gap,y+height),255,-1)
            cv.circle(body,(right-gap,y),height,255,-1)
            cv.rectangle(body,(x-gap,y-height//2),(x+gap,y+height//2),0,-1)
            cv.line(body,(left,y-height),(left,y+height),255,gap)
            if right-x>3*gap:
                cv.rectangle(body,(right-2*gap,y-height//2),(right,y),0,-1)
        elif small and "store" in layers:
            # A side-on wing occludes the rack. Drop it just enough to clear the fuselage.
            a,b = bounds(layers["store"].reshape(-1,2))
            x,y = px((a+b)*.5)
            radius = max(2*gap,round((b[0]-a[0])*.65*scale))
            bottom = px(lo)[1]+weight
            cv.line(body,(x,y),(x,bottom),255,weight)
            pod = blank.copy()
            cv.line(pod,(x-radius,bottom),(x+radius,bottom),255,weight)
            body = overlay(body,pod)
            cv.line(body,(x,y),(x,bottom),255,gap)
            body = smooth(body,round(gap*.63))
        if "tail" in layers:
            tail = mask("tail")
            x,y,tw,th = cv.boundingRect(tail)
            if small:
                cv.circle(body,(x+tw//2,y+th//2),max(tw,th)//2,255,-1)
            else:
                body = overlay(body,cv.dilate(tail,kernel(gap//4)))
        for key,a,b in lines:
            if key=="rotor":
                blade = blank.copy()
                a,b = a.copy(),b.copy()
                lift = (2 if small else 1)*gap/scale
                a[1] += lift
                b[1] += lift
                stroke(blade,a,b,gap)
                body = overlay(body,blade)
                p = px((a+b)/2)
                cv.line(body,tuple(p),(p[0],p[1]+round((3.2 if small else 2.2)*gap)),255,gap)
        return body

    weapon = name.endswith(CREW)
    air = name in HELICOPTERS
    if "_" in name or name=="Missile":
        body = station()
    elif weapon or name.endswith("MortarTube") or "Magazine" in layers:
        body = handheld()
    else:
        body = doors(chassis())
        if discs and "track" not in layers:
            body = wheels(body)
        body = turret(body)
        if name.endswith("Ambulance"):
            pulse(body)
        if air:
            body = helicopter(body)

    body = smooth(body,max(1,int(gap*.45)))
    body = clean(body,max(1,int(gap*.28)))
    _,labels,stats,_ = cv.connectedComponentsWithStats(body)
    body[stats[labels,cv.CC_STAT_AREA] < .64*gap*gap] = 0
    x,y,w,h = cv.boundingRect(body)
    assert w and h and w<=size*u and h<=size*u,(name,w,h,size*u)
    side = size*u
    alpha = np.zeros((side,side),np.uint8)
    l,t = (side-w)//2,(side-h)//2
    alpha[t:t+h,l:l+w] = body[y:y+h,x:x+w]
    out = Image.new("RGBA",(size*4,size*4),"white")
    out.putalpha(Image.fromarray(cv.resize(alpha,out.size,interpolation=cv.INTER_AREA)))
    return out


def export(designs,out):
    """Size related models together. Pack pixel-identical cuts once, independently per size."""
    spans = {}
    views = {}
    for name,data in designs:
        assert name not in views,name
        view = profile(name,data)
        views[name] = view
        key = family(name)
        spans[key] = max(spans.get(key,0),max(view[-1]-view[-2]))
    columns = ("small","large")
    rows = {name:[name] for name in views}
    for cut,size in zip(columns,(28,160)):
        folder = out/cut
        folder.mkdir(parents=True,exist_ok=True)
        seen = {}
        for name,parts in views.items():
            icon = sign(name,parts,spans[family(name)],size)
            alpha = icon.getchannel("A")
            left,top,right,bottom = alpha.getbbox()
            assert min(left,top,4*size-right,4*size-bottom)>0, (cut,name,"clipped")
            rows[name].append(seen.setdefault(alpha.tobytes(),name))
            icon.save(folder/(name+".png"))
        print(cut,len(seen),"unique of",len(views),flush=True)
    with (out/"index.csv").open("w",newline="") as file:
        writer = csv.writer(file,lineterminator="\n")
        writer.writerow(("name",*columns))
        writer.writerows(rows.values())


if __name__=="__main__":
    export(designs(),Path(sys.argv[sys.argv.index("--")+1]))
