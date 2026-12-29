"""Bake world-space pose targets to the local rotations of one Unity Legacy take.

Here X is lateral, Y forward, Z up. Targets are in metres. Both limb chains
start slightly bent in bind space, so skinning shares the cost of flexion
and extension instead of collapsing a straight cylinder at full flexion.
"""
import json
import re
from collections import namedtuple
from math import acos, atan2, cos, degrees, pi, radians, sin, sqrt

import bpy
import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector

from mesh import AUTHORING_ONLY, MODELS, ROOT, Part, blender
from arms import SLINGS, SLING_SHOWS
from people import ARMIES, DIGITS, PASSENGER_GRIP, SIDES
import rockets
import sights
import wardrobe

FPS = 30
CLIPS = {"Stand":108,"Walk":26,"Run":18,"Limp":33,"Crouch":53,"Help":36,
         "Carry":32,"Down":49,"Work":27,"Scramble":17,"Signal":40,"Vault":24,
         "Sprint":16,"CrouchWalk":32,"Prone":64,"Crawl":48,"Aim":36,"KneelAim":36,
         "ProneAim":36,"Throw":32,"Dive":25,"Drag":38,"Dig":48,"Build":31,"Dead":39,
         "Lower":36,"Rise":39}
LEVEL = ("Lower","Rise")
ONCE = {"Vault","Throw","Dive","Dead",*LEVEL}
# Signed velocity, stance fraction, sole clearance, midline hip height.
GAIT = {"Walk":(1.36,.58,.076,.902),"Run":(3.01,.34,.224,.841),
        "Limp":(1.21,.60,.071,.844),"Scramble":(3.41,.32,.195,.701),
        "Sprint":(5.15,.27,.318,.801),"CrouchWalk":(1.06,.61,.088,.642),
        "Carry":(1.12,.63,.072,.804),"Drag":(-.77,.64,.055,.677)}
CRAWL_SPEED = .58
KNEEL = ("Crouch","KneelAim","Help","Work","Build")
KNEE = Vector((.179,-.014,.13))
# Allow room for the front pouches at the low point of the breathing cycle.
PRONE_HEIGHT = .204
FAST = ("Run","Sprint","Scramble")
# How each role carries himself. `hold`: how far the grip is below the shoulders, and
# two resting angles of the shared glove frame. `pack`: how high his chest rests over his
# folded pack on level ground, metres. `held`: clearance round what he holds, where it
# is not the weapon the game gives him.
Bearing = namedtuple("Bearing","hold pack held",defaults=(None,))
BEARINGS = {
    "Line":Bearing((.205,-23,38),.378), "Medic":Bearing((.253,-19,55),.486),
    "Guard":Bearing((.19,-15,34),.459), "AntiArmor":Bearing((.178,-15,38),.48),
    "Sniper":Bearing((.214,-19,33),.405), "Drone":Bearing((.25,-4,74),.435,held=.092),
}


def clearances():
    """The game's clearance round each role's weapon, `KitRadius`. The poses keep the same."""
    source = (ROOT/"Assets/Scripts/View/InfantryMotion.cs").read_text()
    body = re.search(r"float KitRadius\(Role role\)[^{]*\{(.*?)\};",source,re.S)[1]
    given = {role or "Line":float(r) for role,r in re.findall(r"(?:Role\.(\w+)|_)\s*=>\s*([\d.]+)f",body)}
    return {role:own.held or given[role] for role,own in BEARINGS.items()}


RADIUS = clearances()
PARENT = {"Hips":None,"Spine":"Hips","Chest":"Spine","Neck":"Chest","Head":"Neck"}
for side,_ in SIDES:
    for root,chain in (("Hips",("Leg","Shin","Foot","Toe")),
                       ("Chest",("Clavicle","Arm","Forearm","Hand"))):
        for link in chain:
            PARENT[link+side] = root
            root = link+side
    PARENT["Pad"+side] = "Shin"+side
    for name,(parent,*_) in DIGITS.items():
        PARENT[name+side] = parent+side
PROPS = ("Prop","Spade","Mallet","Passenger")
PARENT.update(dict.fromkeys(PROPS,"Chest"))
PALM = .0455            # From the wrist to the middle of the palm.
TILT = 25               # Degrees a magazine tips about its front lug before it comes away.
UP = Vector((0,0,1))
DOWN = -UP
FORWARD = Vector((0,1,0))
IDENTITY = Quaternion()


def rot(pitch=0,roll=0,yaw=0):
    return Euler(tuple(map(radians,(pitch,roll,yaw)))).to_quaternion()


def ease(x):
    x = min(max(x,0),1)
    return x*x*(3-2*x)


def stroke(t,start,peak,release,end):
    """Cubic approach, dwell and recovery. Timing is shared by the body and hands."""
    return ease((t-start)/(peak-start)) * ease((end-t)/(end-release))


def level(clip,t):
    # Both takes pass through the grounded knee at 1/3. The view can join
    # or leave there, or reverse a partial movement without swapping poses.
    return 1-t if clip=="Rise" else t


def brace(p):
    return stroke(p,1/3,.564,.758,.978)


def fall_time(clip,t):
    # The view maps its loss-of-support clock to .09 .. .74 of Dead. Speed
    # builds into contact rather than easing to a stop above the ground.
    if clip=="Down":
        return 1
    t = max(0,min(1,(t-.09)/.65))
    return t*t*(1.86-.86*t)


def effort(clip,t):
    if clip=="Build":
        return stroke(t,.04,.48,.54,.746)
    if clip=="Dig":
        return stroke(t,.1,.316,.44,.74)
    if clip=="Work":
        return stroke(t,.07,.48,.6,.95)
    # Check, apply pressure, briefly check again.
    return stroke(t,.12,.35,.51,.69)+.49*stroke(t,.69,.78,.81,.955)


def arc(a,b,c,d,t):
    """Continuous reach through two control points without stopping at either."""
    ab,bc,cd = a.lerp(b,t),b.lerp(c,t),c.lerp(d,t)
    return ab.lerp(bc,t).lerp(bc.lerp(cd,t),t)


def blend(key,p):
    """Blend across successive rings, including wrists, ankles, toes and collar."""
    _,f,z = p
    side = key[-1]
    if key=="Hips":
        chain = [("Hips",1.037,.094),("Spine",1.224,.134),("Chest",2,0)]
    elif key.startswith(("Leg","Shin","Foot")):
        chain = [("Foot"+side,.173,.073),("Shin"+side,.52,.122),
                 ("Leg"+side,.933,.121),("Hips",2,0)]
        if z<.122 and f>.068:
            toe = ease((f-.068)/.093)
            return {"Foot"+side:1-toe,"Toe"+side:toe}
    elif key[:-1] in ("Index","Fingers"):
        tip = "IndexTip" if key.startswith("Index") else "FingerTips"
        joint = .837+DIGITS[tip][2]
        weight = ease(.5+(joint-z)/.022)
        return {key:1-weight,tip+side:weight}
    elif key.startswith(("Arm","Hand")):
        chain = [("Hand"+side,.837,.046),("Forearm"+side,1.107,.107),
                 ("Arm"+side,2,0)]
    elif key=="Neck":
        chain = [("Chest",1.457,.058),("Neck",1.532,.048),("Head",2,0)]
    else:
        return {key:1}
    for i,(bone,pivot,radius) in enumerate(chain):
        if z < pivot+radius:
            if z <= pivot-radius:
                return {bone:1}
            w = ease(.5+.5*(z-pivot)/radius)
            if bone[:-1]=="Shin":
                # The kneecap's bone turns half as far as the shin. Hand over
                # through it, so the cloth stays round on a knee bent double.
                return {bone:1-2*w,"Pad"+side:2*w} if w<.5 else {"Pad"+side:2-2*w,"Leg"+side:2*w-1}
            return {bone:1-w,chain[i+1][0]:w}
    raise ValueError(key)


def weights(part,bone):
    seam,own = getattr(part,"seam",{}),getattr(part,"own",{})
    for i,v in enumerate(part.verts):
        if i in own:
            yield own[i]
        elif i in seam:
            # The deltoid turns with the arm and the armhole stays sewn to the
            # shirt. No ring is shared evenly: across an overhead reach it
            # would collapse, and the change between them is under the strap.
            held = ease((seam[i]-.4)/.55)
            yield {bone:1-held,"Clavicle"+bone[-1]:held}
        else:
            yield blend(bone,blender(v))


def bind_pose(joints):
    rest = {}
    for name,parent in PARENT.items():
        limb = "Hand" if name[:-1] in DIGITS else name[:-1]
        q = rot({"Leg":17,"Shin":-17,"Arm":-21,"Forearm":36,"Hand":36}.get(limb,0))
        head = joints[name]
        if parent:
            base,turn = rest[parent]
            head = base + turn @ (head-joints[parent])
        rest[name] = head,q
    return rest


def make_skin(model,group,material):
    joints = {part.name.split("_",1)[1]:Vector(blender(part.pivot)) for part in model.parts[1:]}
    joints["Hips"] = Vector((0,0,.95))
    rest = bind_pose(joints)
    data = bpy.data.armatures.new(model.name+" skeleton")
    rig = bpy.data.objects.new(model.name+"_Rig",data)
    group.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for name,parent in PARENT.items():
        bone = data.edit_bones.new(name)
        bone.head = rest[name][0]
        children = [k for k,v in PARENT.items() if v==name and k not in PROPS]
        # Unity uses wrist.up as the middle of the palm when bracing. Keep
        # that axis even though the index is now the hand's first child.
        if name.startswith("Hand") or name[:-1] in DIGITS:
            bone.tail = bone.head+rest[name][1] @ (DOWN*(.108 if name.startswith("Hand") else .036))
        elif children:
            bone.tail = rest[children[0]][0]
        else:
            tip = FORWARD if name.startswith("Toe") else UP
            bone.tail = bone.head+rest[name][1] @ (tip*.108)
        if parent:
            bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    # The close-up mesh and its cheaper level share one skeleton, so one set of
    # takes drives both and the game only switches which one is drawn.
    for level in [model]+([model.lod1] if hasattr(model,"lod1") else []):
        skin_mesh(level,model.name if level is model else model.name+"_LOD1",joints,rest,rig,group,material)
    rig.show_in_front = True
    return rig,rest


def skin_mesh(model,name,joints,rest,rig,group,material):
    skin = Part(name,atlas=model.atlas)
    skinning = []
    lining = []
    for part in model.parts:
        bone = "Hips" if part is model else part.name.split("_",1)[1]
        offset = len(skin.verts)
        skin.smooth.extend(len(skin.faces)+i for i in part.smooth)
        skin.faces.extend(tuple(offset+j for j in f) for f in part.faces)
        skin.uvs.extend(part.uvs)
        for v,w in zip(part.verts,weights(part,bone)):
            p = Vector(blender(v))
            skinning.append(w)
            # Interpolate the tangent frame at a joint to retain its cross section.
            a,b = next(iter(w)),next(reversed(w))
            pivot = joints[b] if PARENT[b]==a else joints[a]
            target = rest[a][0]+rest[a][1] @ (pivot-joints[a])
            q = rest[a][1].slerp(rest[b][1],w[b])
            x,y,z = target + q @ (p-pivot)
            skin.verts.append((x,z,-y))
            lining.append(target + q @ (wardrobe.lining(bone,part,p,w.get("Clavicle"+bone[-1],0))-pivot)
                          if hasattr(part,"options") else (x,y,z))
    mesh = skin.object(material,group)
    wardrobe.dress(mesh,model,lining)
    mesh.parent = rig
    slots = {key:mesh.vertex_groups.new(name=key) for key in PARENT}
    for i,shares in enumerate(skinning):
        for key,w in shares.items():
            if w>0:
                slots[key].add([i],w,"REPLACE")
    mesh.modifiers.new("Uniform","ARMATURE").object = rig
    mesh.select_set(True)
    return mesh


def chain(origin,goal,pole,a,b):
    """Two-link IK with a stable bend plane. Return rotations from vertical."""
    ray = goal-origin
    d = min(a+b-.00005,max(abs(a-b)+.001,ray.length))
    axis = ray.normalized()
    across = axis.cross(pole).normalized()
    along = (a*a+d*d-b*b)/(2*d)
    upper = axis*along + across.cross(axis)*sqrt(max(0,a*a-along*along))
    lower = axis*d-upper
    def frame(v):
        z = -v.normalized()
        return Matrix((across,z.cross(across),z)).transposed().to_quaternion()
    return frame(upper),frame(lower)


def step(clip,t,s):
    speed,stance,clearance,_ = GAIT[clip]
    phase = (t+(.5 if s>0 else 0))%1
    fast = clip in FAST
    land,release = (5,-32) if fast else (10,-21)
    if clip in ("CrouchWalk","Carry"):
        land,release = 6,-16
    if clip=="Drag":
        land,release = -11,7
    if clip=="Limp":
        stance += -.092*s
        if s>0:
            clearance *= .45
            land,release = 3,-8
    stride = speed*CLIPS[clip]/FPS
    u = max(0,(phase-stance)/(1-stance))
    # Hermite recovery matches the root speed at both ends of the swing.
    forward = stride*(stance*.5-phase+ease(u))
    if phase<=stance:
        v = phase/stance
        pitch = land*ease(1-v/.23)+release*ease((v-.61)/.39)
    else:
        pitch = release+(land-release)*ease((u-.25)/.55)
        pitch += release*(.83 if fast else .48)*stroke(u,0,.22,.26,.55)
        pitch += land*.5*stroke(u,.53,.81,.82,1)
    # Pivot around the heel on arrival and the ball of the foot on push-off.
    # The second arc is the flexible sole past the Toe joint. Include the
    # horizontal component so the contact patch stays put during the roll.
    a = radians(pitch)
    if pitch>0:
        rock = -.084*(1-cos(a))-.095*sin(a)
        up = .084*sin(a)+.095*(cos(a)-1)
    else:
        b = a*.36
        rock = .112*(1-cos(a))-.059*sin(a)+.084*(1-cos(b))-.036*sin(b)
        up = -.112*sin(a)+.059*(cos(a)-1)-.084*sin(b)+.036*(cos(b)-1)
    # Tuck the heel early, then let the shin open out before contact. Keep
    # zero clearance and zero vertical velocity at each end of the swing.
    fold = 0 if clip=="Sprint" else .105 if fast else .048
    lift = sin(pi*(u+fold*sin(pi*u)))**2
    return forward+rock, up+clearance*lift, pitch


def knee_height(side,fwd,hips):
    hip = Vector((side,fwd,0))+hips @ Vector((.098,0,0))
    return KNEE.z-hip.z+sqrt(.43**2-(hip.x-KNEE.x)**2-(hip.y-KNEE.y)**2)


def level_body(clip,p):
    """Transfer weight from the lead foot to the rear knee, then the palm.
    On the way up the shoulders drive first and the pelvis follows them."""
    kneel = ease((p-.024)/.309)
    settle = ease((p-.543)/.392)
    step = stroke(p,.012,.144,.186,.333)
    plant = brace(p)
    push = plant if clip=="Rise" else 0
    side = -.019+.041*kneel-.041*settle-.056*step+.046*plant-.061*push
    fwd = -.082*kneel-.148*settle+.089*plant+.044*push+.036*step
    roll = -1+2.3*settle-6*step-9*plant+4*push
    twist = -8+8*settle-5*step+16*plant-6*push
    fold = ease((p-.323)/.264)
    lean = -5-14*kneel-59*fold-11*step-10*plant+9*push
    hips = rot(-1.5-4.2*kneel-72.3*ease((p-.362)/.49)-13*plant,
               .45*roll,.45*twist)
    spine = rot(-3.95-11.06*kneel-62.99*fold-8*step-11*plant+4*push,.75*roll,.48*twist)
    chest = rot(lean,roll,twist)
    z = .914+(knee_height(side,fwd,hips)-.914)*kneel
    z += (PRONE_HEIGHT-z)*settle+.006*stroke(p,.72,.852,.857,1)
    # Look for the contact point, then lift the eyes before the shoulders.
    look = -3-10*settle-35*stroke(p,1/3,.528,.55,.89)+7*push
    head = rot(look,roll*.21,twist*.28*plant)
    return Vector((side,fwd,z)),hips,spine,chest,head


def body(clip,t,role):
    if clip in LEVEL:
        return level_body(clip,level(clip,t))
    wave = sin(2*pi*t)
    beat = cos(2*pi*t)
    # Shift, rest on one leg, then unload. Long glances and head turns are
    # independent of this short, baked breathing cycle in the view.
    rest = stroke(t,.03,.32,.55,.93)
    side,fwd,z = -.019+.045*rest,.006*wave,.91+.004*beat-.006*rest
    lean,roll,twist = -5+1.2*wave,-1+2.4*rest,-8+4*rest
    look,pan = -3+1.1*wave,7*stroke(t,.12,.23,.44,.61)-5*stroke(t,.65,.77,.82,.97)
    stride_yaw = 0
    if clip in GAIT:
        _,stance,_,z = GAIT[clip]
        fast = clip in FAST
        support = cos(2*pi*(t-.46*stance))
        step_beat = cos(4*pi*(t-.46*stance))
        # Compression follows touchdown. The pack lags behind the hips;
        # a light uneven cadence avoids a perfectly repeating piston stroke.
        load = RADIUS[role]/.087
        catch = sin(4*pi*t-.27)*cos(4*pi*t-.27)
        if fast:
            z -= .039*step_beat+.012*catch
        else:
            z += (.014 if clip in ("Carry","Drag") else .023)*step_beat-.007*catch
        # Left stance begins at t=0. Move mass over that foot, while the free
        # side of the pelvis drops and its opposite shoulder comes through.
        side = -(.017 if fast else .037)*support
        hip_roll = (2.8 if fast else 4.4)*support
        stride_yaw = -(9 if fast else 6)*beat
        fwd = .009*sin(4*pi*(t-.46*stance))
        lean = {"Sprint":-27,"Run":-17,"Scramble":-41,"Limp":-19,"Carry":-24,
                "CrouchWalk":-32,"Drag":13}.get(clip,-10)
        lean += (2.3 if fast else 1.6)*sin(4*pi*t-.63)-load*2.8
        twist = (13 if fast else 9.2)*(1-.29*load)*cos(2*pi*t-.27)-4
        roll = -2.1*support+1.6*cos(2*pi*t-.68)
        look,pan = -5+1.17*cos(4*pi*t-.85),1.3*wave
        if clip=="Limp":
            buckle = stroke(t,.5,.644,.71,.94)
            z -= .059*buckle
            side -= .018
            roll += 4+7*buckle
            lean -= 5*buckle
            look -= 8*buckle
        if clip=="Carry":
            twist *= .45
            roll += 5
            look,pan = -14+beat,9+3*wave
        if clip=="Drag":
            twist *= .37
            look,pan = -22+beat,4*wave
    if clip in KNEEL:
        side,fwd = .022-.021*rest,-.082+.021*rest
        lean,pan,look = -19+1.7*wave,6*wave,-3+wave
        if clip in ("Help","Work","Build"):
            push = effort(clip,t)
            if clip=="Build":
                lean,twist,fwd = -51+19*push,6-22*push,.056-.094*push
            elif clip=="Help":
                lean,twist,fwd = -53-11*push,-6+6*push,.047+.065*push
            else:
                lean,twist,fwd = -43-16*push,-13+19*push,-.011+.079*push
            side = .024-.013*push
            look,pan = -56+3*wave,-4+5*beat
    if clip=="Dig":
        push,heave = effort(clip,t),stroke(t,.43,.67,.71,.99)
        z,fwd = .768-.154*push+.015*heave,.012+.098*push-.046*heave
        side,roll = .052*heave-.049*push,6*heave-4*push
        lean,look,twist = -31-26*push-6*heave,-42-7*push,-11+25*heave+6*push
        pan = twist*.74
    if clip in ("Aim","KneelAim"):
        lean,pan,twist,look = -13+.7*wave,0,-12,0
    if clip in ("Prone","Crawl","ProneAim"):
        z,fwd = PRONE_HEIGHT+.003*wave,-.23
        lean,look,pan,roll,twist = -78+.7*wave,-13,3*wave,1.3*beat,0
        if clip=="Crawl":
            z += .037-.019*cos(4*pi*t-.56)
            side,fwd = .047*wave,-.23+.032*sin(4*pi*t-.3)
            roll,twist = 8*cos(2*pi*t-.47),11*wave
            look,pan = -19+4*sin(4*pi*t-.8),-3*wave
    if clip in ("Down","Dead"):
        fall = fall_time(clip,t)
        pain = wave if clip=="Down" else 0
        buckle = sin(pi*fall)
        shoulder = 1 if clip=="Down" else ease((t-.156)/.621)
        # The taller packs carry more of the shoulders. Raise the pelvis
        # only as much as the available spine length requires.
        clearance = BEARINGS[role].pack
        seat = max(.208,clearance-.264)
        support = degrees(acos((clearance-seat-.07)/.202))
        z += (seat+.003*pain-z)*fall
        side = side*(1-fall)-.047*buckle
        lean,roll,twist = -5+104*shoulder+1.5*pain,9*shoulder+4*buckle,7*shoulder
        look = 107 if clip=="Down" else -4+111*ease((t-.197)/.601)
        pan = shoulder*(23+6*pain)
        fwd = .15*fall-.105*buckle
        if clip=="Dead":
            z += .017*stroke(t,.74,.81,.815,.93)
    if clip=="Vault":
        lift = sin(pi*t)**2
        z = .856+.554*lift
        lean,roll,twist = -17-51*lift,21*lift,-24*lift
        fwd,pan = .094*wave,0
    if clip=="Signal":
        attend = stroke(t,0,.23,.65,.93)
        if role=="Sniper":
            look += 4*attend
            pan += 17*attend
        else:
            twist -= 9*attend
            pan += 19*attend
    if clip=="Throw":
        twist = -41*sin(2*pi*t)*sin(pi*t)
        lean = -8+17*wave
        pan = 0
    if clip=="Dive":
        # The emergency leap has a short compression and a one-foot launch.
        # Turn onto the supporting side before the palm meets the floor.
        dive = ease((t-.09)/.81)
        drive = stroke(t,0,.112,.136,.354)
        catch = stroke(t,.129,.553,.692,.955)
        z = .841+(PRONE_HEIGHT-.841)*dive+.149*sin(pi*dive)-.052*drive
        side = -.019-.036*drive-.024*catch
        lean = -18-60*ease(t/.76)-7*catch
        fwd = -.23*dive+.042*drive
        roll,twist = -1+2.3*dive-7*catch,12*catch
        look,pan = -13-15*catch,0
    prone = clip in ("Down","Dead","Prone","ProneAim","Crawl","Dive")
    yaw = stride_yaw if clip in GAIT else twist*.45
    hips = rot(lean if prone else lean*.3,hip_roll if clip in GAIT else roll*.45,yaw)
    if clip in KNEEL:
        # Solve pelvis height from the planted right knee. Weight shifts and
        # reaches now pivot over the pad, instead of lifting it off the dirt.
        z = knee_height(side,fwd,hips)
    # The waist turns with the step. Let the chest take the counterturn.
    spine = rot(lean if prone else lean*.79,roll*.75,stride_yaw+twist*.48)
    if clip in ("Down","Dead"):
        # Let the hips hit first, then settle the shoulders over the pack.
        hips = rot(36*fall,roll*.45,yaw)
        spine = rot(support*fall-9*buckle,roll*.75,twist*.48)
    chest = rot(lean,roll,twist)
    head = rot(look,roll*.21,pan)
    return Vector((side,fwd,z)),hips,spine,chest,head


def level_leg(clip,p,hip,s):
    # The forward boot steps out, stays put through the knee bend, then
    # sweeps *around* the planted hand. The rear knee unloads last.
    if s<0:
        step = ease(p/.147)
        slide = ease((p-(.459 if clip=="Lower" else .421))/.411)
        clear = sin(pi*slide)
        width = .157+.056*step-.021*slide+.192*clear
        reach = (.139+.147*step)*(1-slide)+(hip.y-.836+.04*clear)*slide
        roll = ease(slide/.68)
        up = .041*sin(pi*step)+.112*roll+.104*clear
        pitch = -71*roll
        pole = Vector((-.213-.177*step-.5*slide-1.2*clear,1,.03-.44*slide))
    else:
        step = ease((p-.097)/.207)
        slide = ease((p-.617)/.319)
        planted = KNEE.y-sqrt(.425**2-(.204-KNEE.z)**2)
        width = .157+.022*step+.069*slide+.073*sin(pi*slide)
        reach = -.139+(planted+.139)*step+(-1.028-planted)*slide
        up = .109*step+.003*slide+.075*sin(pi*step)
        pitch = -71*step
        pole = Vector((.213,1,.03)).lerp((KNEE-hip).normalized(),step)
        pole = pole.lerp(Vector((.89,1,-.41)),ease((p-.514)/.217))
    return width,reach,up,pitch,14*s*slide,pole


def legs(pose,clip,t):
    root,hips = pose["Hips"]
    for side,s in SIDES:
        hip = root + hips @ Vector((s*.098,0,0))
        reach,up,pitch = -.139*s,0,0
        width,bank,yaw = .157,0,-s*7
        pole = Vector((s*.213,1,.03))
        if clip in GAIT:
            reach,up,pitch = step(clip,t,s)
            width = .092 if clip!="Drag" else .141
            yaw = -s*(3 if clip in FAST else 6)
        if clip in KNEEL:
            width,reach = .213,.286
            if s>0:
                width,up,pitch = KNEE.x,.109,-71
                reach = KNEE.y-sqrt(.425**2-(.095+up-KNEE.z)**2)
                pole = KNEE-hip
            else:
                pole.x = -.39
        if clip in LEVEL:
            width,reach,up,pitch,bank,pole = level_leg(clip,level(clip,t),hip,s)
        if clip=="Vault":
            lift = sin(pi*max(0,min(1,t-.065*s)))**2
            reach += s*.334*lift
            up = 1.085*lift
            width += .236*lift
            pitch -= 39*lift
        if clip in ("Prone","Crawl","ProneAim","Dive"):
            crawl = clip=="Crawl"
            phase = (t+(.5 if s>0 else 0))%1
            bend = 0
            if crawl:
                # Pull the planted boot through at .58 m/s, recover on the alternate elbow.
                stride = CRAWL_SPEED*CLIPS[clip]/FPS
                bend = 1.125+stride*(ease((phase-.36)/.64)-phase)/.36
            dive = 1
            if clip=="Dive":
                dive = ease((t-.115)/.775) if s<0 else ease(t/.864)
            width += (.063+.028*s+.128*int(crawl))*dive
            reach = reach*(1-dive)+(-1.047+.019*s+.36*bend)*dive
            up = (.112+.066*sin(pi*max(0,(phase-.36)/.64))**2*int(crawl))*dive
            pitch = -71*dive
            bank = 14*s*dive
            pole = pole.lerp(Vector((s*.89,1,-.41)),dive)
            if clip=="Dive":
                up += (.165 if s<0 else .252)*sin(pi*dive)
        if clip in ("Down","Dead"):
            # The heels let go separately after the knees give, then stay in
            # place. Breathing is not an excuse for the feet to skate.
            release = 1 if clip=="Down" else ease((t-(.194 if s<0 else .254))/.494)
            reach += ((.963 if s<0 else .819)-reach)*release
            pitch = (59 if s<0 else 32)*release
            up = .087*sin(radians(pitch))+.095*(cos(radians(pitch))-1)+.004*release
            width += (.048 if s<0 else .126)*release
            bank = s*11*release
            yaw -= s*(13 if s<0 else 22)*release
            pole = pole.lerp(Vector((s*.56,1,.8)),release)
        goal = Vector((width*s,reach,.095+up))
        leg,shin = chain(hip,goal,pole,.43,.425)
        foot = rot(pitch,bank,yaw)
        pose["Leg"+side] = hip,leg
        knee = hip+leg @ (DOWN*.43)
        pose["Shin"+side] = knee,shin
        # Let the curved hard shell roll between shin and thigh without
        # being crushed by the two bones' opposing skin weights.
        pose["Pad"+side] = knee,leg.slerp(shin,.5)
        ankle = knee+shin @ (DOWN*.425)
        pose["Foot"+side] = ankle,foot
        toe = pitch * (.36 if pitch<0 else 1) if clip in GAIT else pitch*.68
        pose["Toe"+side] = ankle+foot @ Vector((0,.112,-.059)),rot(toe,bank,yaw)


# Where the fist closes on every weapon, from the Prop joint, and the underside
# of its fore-end where the other palm lies. arms.py seats each gun on these.
GRIP,FOREND = Vector((0,.018,-.031)),Vector((0,.266,.036))
RAKE = Vector((0,.19,.98))              # Up a pistol grip.
# Bend of the knuckle and the middle joint: straight finger, on the trigger,
# round the grip, round the fore-end.
STRAIGHT,TRIGGER,CLOSED,CRADLE = (17,9),(37,47),(59,60),(38,54)


def hold(frame,wrist,side,s,prop):
    """Turn a hand about its wrist until it closes on the weapon. The arm has
    already put the wrist where the grip can be reached."""
    at,turn = prop
    if s>0:
        # The middle of the closed fist lies ahead of the palm.
        ahead = (at+turn @ GRIP-wrist).normalized()
        thumb = turn @ RAKE
        thumb = (thumb-ahead*thumb.dot(ahead)).normalized()
        across = thumb.cross(ahead)
        a = radians(15)
        fingers_,palm = ahead*cos(a)-across*sin(a),ahead*sin(a)+across*cos(a)
        axes = -palm,thumb,-fingers_
    else:
        fingers_ = (at+turn @ FOREND-wrist).normalized()
        palm = turn @ UP
        palm = (palm-fingers_*palm.dot(fingers_)).normalized()
        axes = palm,palm.cross(fingers_),-fingers_
    return Matrix(axes).transposed().to_quaternion()


def fingers(pose,side,s,spread,point,grasp=0,trigger=False):
    """Uncurl first at the fingertips and open the thumb across the palm. A
    hand on a weapon closes as far as the weapon lets it."""
    wrist,frame = pose["Hand"+side]
    for key,(parent,x,y,z) in DIGITS.items():
        offset = Vector((s*x,-z,y))
        if parent=="Hand":
            pivot = wrist+frame @ offset
        else:
            _,dx,dy,dz = DIGITS[parent]
            origin,turn = pose[parent+side]
            pivot = origin+turn @ (offset-Vector((s*dx,-dz,dy)))
        if key=="Thumb":
            turn = frame @ rot(48*spread) @ rot(0,-s*32*spread)
            if grasp and s<0:
                # Lie along the near side of the fore-end, not through it.
                at,gun = pose["Prop"]
                base = gun.inverted() @ (pivot-at)
                rest_ = frame @ Vector((.563,.281,-.777))
                goal = gun @ (Vector((-.036,base.y+.016,FOREND.z+.036))-base)
                turn = turn.slerp(rest_.rotation_difference(goal) @ frame,grasp)
        else:
            index = key.startswith("Index")
            opening = point if index else spread
            knuckle,middle = 60*(1-opening),68*(1-ease(opening*1.2))
            held = CRADLE if s<0 else (TRIGGER if trigger else STRAIGHT) if index else CLOSED
            bend = knuckle+(held[0]-knuckle)*grasp
            if parent!="Hand":
                bend += middle+(held[1]-middle)*grasp
            turn = frame @ rot(0,s*bend)
        pose[key+side] = pivot,turn


def hands(pose,clip,t,role,held=None):
    chest,q = pose["Chest"]
    wave,beat = sin(2*pi*t),cos(2*pi*t)
    shoulder = chest+q @ Vector((0,0,.183))
    aiming = clip in ("Aim","KneelAim","ProneAim")
    flat = clip in ("Prone","ProneAim","Crawl")
    drop,angle,cross = held or BEARINGS[role].hold
    radius = RADIUS[role]
    # One shared frame drives both gloves. As the hands readjust their hold
    # the grip never detaches, even for the wide/heavy silhouettes.
    hitch = stroke(t,.47,.59,.64,.88) if clip in ("Stand","Crouch") else 0
    grip = shoulder+Vector((.094-.024*hitch,.297-.018*hitch,-drop+.008*wave+.032*hitch))
    orientation = rot(angle+4*hitch+wave,-8+4*hitch,cross-6*hitch+1.6*beat)
    if clip=="Crouch":
        grip.z += .042
    if clip in GAIT:
        # The shoulder leads the hands; the load follows a little later.
        sweep = cos(2*pi*t-.49)
        swing = cos(2*pi*t-.82)
        slack = 1.27-6.2*radius
        if clip in FAST:
            grip = shoulder+Vector((.113,.286,-drop+.047))
            grip += Vector((-.049*sweep,.052*sweep,.046*swing+.022*sin(4*pi*t)))*slack
            orientation = rot(angle-7+10*swing*slack,-14-5*wave,cross+9+9*sweep*slack)
        else:
            grip += Vector((-.029*sweep,.023*sweep,.018*swing-.01*cos(4*pi*t)))*slack
            orientation = rot(angle+4*swing*slack,-10-3*wave,cross+4+6*sweep*slack)
            if clip=="Limp":
                grip += Vector((-.043,-.016,.052))
                orientation = rot(angle+4*swing,-18,cross+4*beat)
    if flat or aiming:
        # The sighting starts the turn. Only a live gesture in the view may
        # add an impulse; holding this pose must not invent periodic jolts.
        grip = shoulder+Vector((.104,.252 if flat else .284,-.061+.006*wave))
        orientation = rot(0 if aiming else -6,0,0 if aiming else 12)
        if clip=="Crawl":
            # Keep the free elbow working opposite the planted hand.
            grip += Vector((.033-.028*wave,.077*cos(2*pi*t-.23),.017*cos(2*pi*t+.68)))
            orientation = rot(-4+3*wave,-7+6*beat,7-8*wave)
    if clip in LEVEL:
        p = level(clip,t)
        plant = brace(p)
        kneel = ease(3*p)
        settle = ease((p-.322)/.544)
        grip = shoulder+Vector((.094+.01*settle+.164*plant,.297-.045*settle-.025*plant,
                                -drop+.042*kneel+(drop-.103)*settle-.034*plant))
        grip.z = max(grip.z,.164)
        angle += (-6-angle)*settle+9*plant
        orientation = rot(angle,-8*(1-settle)-19*plant,cross+1.6+(10.4-cross)*settle-31*plant)
    if clip=="Dive":
        dive = ease(t/.78)
        plant = stroke(t,.305,.718,.755,.996)
        grip = grip.lerp(shoulder+Vector((.104,.252,-.061)),dive)
        grip.x += .141*plant
        orientation = orientation.slerp(rot(-6,0,12),dive)
    if clip=="Vault":
        lift = sin(pi*t)**2
        grip += Vector((.197,.037,.177))*lift
        orientation = orientation.slerp(rot(-4,0,7),lift)
    if clip in ("Help","Work","Dig","Build","Carry","Drag"):
        grip = chest+q @ Vector((.232,-.294-radius,.228))
        orientation = q @ rot(-96,31,0)
    pose["Prop"] = grip,orientation
    targets = {"R":grip,"L":grip+orientation @ Vector((0,.266,.036))}
    palm_weight = 0
    if clip in LEVEL or clip=="Dive":
        # Clear the knee on the reach out, bend the elbow under load and
        # leave the ground only once the other arm can accept the weight.
        palm_weight = plant
        palm_turn = rot(65,-9,9) @ rot(0,0,-37)
        wrist = Vector((-.298,.556,.056))-palm_turn @ (DOWN*.072)
        if clip=="Dive":
            wrist.y += .16*(1-ease((t-.455)/.237))
        targets["L"] = targets["L"].lerp(wrist,plant)
        targets["L"].x -= .17*sin(pi*plant)
    if clip=="Help":
        press = effort(clip,t)
        targets["L"] = Vector((-.076,.637,.314-.024*press))
        targets["R"] = Vector((.112-.047*press,.557+.12*press,.421-.168*press))
    elif clip=="Work":
        work = effort(clip,t)
        targets["L"] = Vector((-.089,.582,.387))
        targets["R"] = Vector((.179-.112*work,.432+.245*work,.652-.291*work))
    elif clip=="Build":
        lift = effort(clip,t)+.063*stroke(t,.746,.81,.822,.915)
        targets["L"] = Vector((-.079,.543,.419))
        targets["R"] = Vector((.142+.09*lift,.573-.166*lift,.318+.479*lift))
        pose["Mallet"] = targets["R"],rot(-111+101*lift,3,-6)
    if clip=="Dig":
        push,heave = effort(clip,t),stroke(t,.43,.67,.71,.99)
        right = Vector((.164-.052*push+.062*heave,.461+.048*push-.066*heave,1.007-.328*push))
        tool = rot(26-16*push+9*heave,25-7*push-8*heave,6-7*push+28*heave)
        pose["Spade"] = right,tool
        targets["R"],targets["L"] = right,right+tool @ (DOWN*.346)
    if clip=="Signal":
        # Survey, listen, beckon or signal a hold, all returning to the same
        # two-hand contact. The neck starts turning ahead of the glove.
        gesture = stroke(t,.058,.339,.648,.985)
        point = stroke(t,.301,.51,.63,.817)
        head,gaze = pose["Head"]
        # Approach from outside the ear cup or brim. A straight path from
        # the two-hand pose passes through the headset before settling.
        clear = .082*sin(pi*gesture)
        if role=="Sniper":
            raised = head+gaze @ Vector((-.073,.246+clear,.119))
        elif role=="Medic":
            come = stroke(t,.292,.404,.429,.552)+stroke(t,.565,.672,.703,.795)
            raised = shoulder+q @ Vector((-.389,.402-.187*come,.275+.072*come))
        elif role in ("Guard","AntiArmor"):
            raised = shoulder+q @ Vector((-.386,.244+.125*point,.273))
        else:
            raised = shoulder+q @ Vector((-.29-.167*point,.218+.144*point,.394-.19*point))
        targets["L"] = targets["L"].lerp(raised,gesture)
    if clip=="Throw":
        ready = Vector((.18,.34,-.06))
        high = Vector((.25,.19,.32))
        if t<.4:
            right = arc(ready,Vector((.39,.32,0)),Vector((.34,.13,.23)),high,ease(t/.4))
        else:
            right = arc(high,Vector((.18,.61,.29)),Vector((.01,.56,-.21)),ready,ease((t-.4)/.6))
        targets["R"] = shoulder+q @ right
        targets["L"] = shoulder+q @ Vector((-.04,.40,-.02))
        pose["Prop"] = targets["L"],q @ rot(-8,6,8)
    if clip=="Vault":
        # Plant, compress as the hips pass, then push. Stay short of a locked elbow.
        plant = Vector((-.226,.59-.81*(t-.31),1.134))
        targets["L"] = targets["L"].lerp(plant,ease(t/.31)*ease((1-t)/.35))
    if clip=="Carry":
        load = shoulder+Vector((-.009,-.181,.102-.009*cos(4*pi*t-.43)))
        sway = rot(-7+1.3*beat,-4+3*sin(2*pi*t-.64),3.4*sweep)
        pose["Passenger"] = load,sway
        for side,point in PASSENGER_GRIP.items():
            targets[side] = load+sway @ Vector(blender(point))
    if clip=="Drag":
        targets = {side:Vector((s*.168,.344+.011*wave,.678-.012*beat)) for side,s in SIDES}
    if clip=="Crawl":
        phase = (t+.5)%1
        reach = CRAWL_SPEED*CLIPS[clip]/FPS*(ease((phase-.38)/.62)-phase)
        targets["L"] = Vector((-.264,.712+reach,.078+.126*sin(pi*max(0,(phase-.38)/.62))**2))
    if clip in ("Down","Dead"):
        fall = fall_time(clip,t)
        release = 1 if clip=="Down" else ease((t-.106)/.615)
        # Let the prop roll onto its side outside the elbow, instead of
        # travelling upright through the torso as the shoulders settle.
        loose = 1 if clip=="Down" else ease((t-.133)/.541)
        end = Vector((.559,.093,radius+.004))
        pose["Prop"] = grip.lerp(end,loose),orientation.slerp(rot(0,90,-11),loose)
        for side,s in SIDES:
            rest = Vector((-.561,-.087,.077) if s<0 else (.39,.088,.076))
            # Start the reach in the falling frame. A direct line from the
            # grip to the floor would lock the elbow until the last instant.
            rest.z += .85*(1-fall)
            follow = Vector((s*.065,.065,.05))*sin(pi*release)
            targets[side] = targets[side].lerp(rest,release)+follow
        if clip=="Down":
            targets["R"] = Vector((chest.x+.035,chest.y+.263,min(.542,chest.z+.147)+.009*wave))
    # How firmly each hand has the weapon: all of it, or what a gesture leaves.
    busy = clip in ("Help","Work","Dig","Build","Carry","Drag","Throw","Down")
    grasp = {"R":0 if busy else 1,"L":0 if busy or clip=="Crawl" else 1-palm_weight}
    if clip=="Signal":
        grasp["L"] = 1-ease(gesture/.35)
    elif clip=="Vault":
        grasp["L"] = 1-ease(t/.31)*ease((1-t)/.35)
    elif clip=="Dead":
        grasp = dict.fromkeys("RL",1-ease(release/.3))
    for side,s in SIDES:
        base = chest + q @ Vector((s*.042,0,.165))
        target = targets[side]
        reach = ease(((target-shoulder).length-.36)/.29)
        clavicle = q @ rot(0,-s*reach*9,s*reach*16)
        start = base+clavicle @ Vector((s*.181,0,.018))
        pole = Vector((s*.62,-.72,-1))
        if flat or clip=="Dive" or clip in LEVEL:
            tuck = ease((level(clip,t)-.847)/.153) if clip in LEVEL or clip=="Dive" else 1
            prone_pole = Vector((s*1.14,-.2,-.59-(.74*tuck if s<0 and clip!="Crawl" else 0)))
            if s<0 and clip=="Crawl":
                prone_pole.z += .079
            pole = pole.lerp(prone_pole,settle if clip in LEVEL else ease(t/.78) if clip=="Dive" else 1)
            if palm_weight and s<0:
                pole = pole.lerp(Vector((-1,-.52,-.14)),palm_weight)
        if clip in ("Down","Dead"):
            # Lower packs leave less room for a tucked elbow.
            elbow_drop = min(.88,.23+7*(BEARINGS[role].pack-.327)) if s>0 else 1.1
            pole = pole.lerp(Vector((s*.56,-.89,-elbow_drop)),fall)
        if clip=="Carry":
            # Elbows low and tucked behind the limbs they hold. Thrown forward,
            # the forearms fold back under them and roll the shoulder right over.
            pole = Vector((s*.35,-.9,-.5))
        if clip=="Signal" and s<0:
            pole = pole.lerp(Vector((-.71,.25,-.85)),gesture)
        if clip=="Throw" and s>0:
            pole = Vector((.45,-.15,-1))
        if clip=="Vault" and s<0:
            pole = Vector((-1,.1,.25))
        # At ground contact solve to the wrist, not through the glove. This
        # leaves the palm flat while the forearm swivels over it.
        palm = palm_weight if s<0 else 0
        upper,lower = chain(start,target,pole,.315,.342-.072*palm)
        # Elbows point away from the ribs. Reverse the bend plane's lateral
        # axis on arms so that the forearm faces forward in the bind pose.
        upper,lower = upper @ rot(0,0,180),lower @ rot(0,0,180)
        elbow = start + upper @ (DOWN*.315)
        wrist = elbow + lower @ (DOWN*.27)
        # The collarbone rolls through half of the arm's turn. The joint lies on
        # its axis and stays put, while the armhole follows a raised sleeve that
        # would otherwise be wrung between the arm and the shirt.
        along = Vector((.181,0,s*.018)).normalized()
        turn = clavicle.inverted() @ upper @ rot(21)
        swing = (2*atan2(turn.x*along.x+turn.z*along.z,turn.w)+pi/3)%(2*pi)-pi/3
        pose["Clavicle"+side] = base,clavicle @ Quaternion(along,.5*swing)
        pose["Arm"+side] = start,upper
        pose["Forearm"+side] = elbow,lower
        # Pronation about the length of the hand preserves the solved contact.
        wrist_turn = lower @ rot(0,0,-s*(26 if clip in ("Help","Work","Drag","Carry") else 11))
        if palm:
            wrist_turn = wrist_turn.slerp(palm_turn,palm)
        if clip=="Signal" and s<0 and role!="Sniper":
            wrist_turn = wrist_turn.slerp(rot(164,0,26),gesture*.72)
        if grasp[side]:
            wrist_turn = wrist_turn.slerp(hold(lower,wrist,side,s,pose["Prop"]),grasp[side])
        pose["Hand"+side] = wrist,wrist_turn
        spread = index = palm
        if clip=="Signal" and s<0:
            spread = gesture
            if role=="Medic":
                spread *= 1-.64*come
            elif role not in ("Sniper","Guard","AntiArmor"):
                spread *= 1-.9*point
            index = gesture if role!="Medic" else spread
        elif clip=="Help":
            spread = index = .61+.31*press
        elif clip=="Work":
            spread = .33-.2*work if s>0 else .46
            index = .55 if s>0 else .76
        elif clip=="Vault" and s<0:
            spread = index = stroke(t,.07,.29,.56,.89)
        elif clip in ("Down","Dead"):
            spread = index = .32*release
        fingers(pose,side,s,spread,index,grasp[side],aiming)


def sample(clip,t,role,held=None):
    root,hips,spine,chest,head = body(clip,t,role)
    waist = root+hips @ (UP*.087)
    ribs = waist+spine @ (UP*.202)
    neck = ribs+chest @ (UP*.223)
    neck_q = chest.slerp(head,.56)
    pose = {"Hips":(root,hips),"Spine":(waist,spine),"Chest":(ribs,chest),
            "Neck":(neck,neck_q),"Head":(neck+neck_q @ Vector((0,.012,.069)),head)}
    legs(pose,clip,t)
    hands(pose,clip,t,role,held)
    return pose


def key_motion(rig,rest,role,still=None,held=None):
    """All clips of a role, or one `still` pose of one, his weapon as usual or as `held` says."""
    scene = bpy.context.scene
    scene.render.fps = FPS
    scene.frame_start = 0
    rig.animation_data_create()
    action = bpy.data.actions.new(rig.name+" | field motion")
    rig.animation_data.action = action
    bases = {b.name:b.matrix_local.to_quaternion() for b in rig.data.bones}
    takes,frame = [],0
    last = {}
    clips = {still[0]:CLIPS[still[0]]} if still else CLIPS
    for name,length in clips.items():
        take = dict(name=name,start=frame,end=frame+length)
        if name in ONCE:
            take["once"] = True
        takes.append(take)
        action.pose_markers.new(name).frame = frame
        for j in range(length+1):
            pose = sample(name,still[1] if still else j/length,role,held)
            turns = {}
            for key,parent in PARENT.items():
                bone = rig.pose.bones[key]
                base = bases[key]
                visible = key in pose
                point,q = pose.get(key,pose["Chest"])
                turns[key] = q @ rest[key][1].inverted()
                inv = turns[parent].inverted() if parent else IDENTITY
                local = base.inverted() @ inv @ turns[key] @ base
                if key in last and local.dot(last[key])<0:
                    local.negate()
                last[key] = local
                bone.rotation_quaternion = local
                bone.keyframe_insert("rotation_quaternion",frame=frame+j,group=key)
                if key=="Hips" or key in PROPS:
                    offset = point-rest[key][0]
                    if parent:
                        offset = inv @ (point-pose[parent][0])+rest[parent][0]-rest[key][0]
                    bone.location = base.inverted() @ offset
                    bone.keyframe_insert("location",frame=frame+j,group=key)
                if key in PROPS:
                    bone.scale = (1,)*3 if visible else (.0001,)*3
                    bone.keyframe_insert("scale",frame=frame+j,group=key)
            if still:
                scene.frame_set(0)
                return
        frame += length+3
    scene.frame_end = frame-3
    scene.frame_set(0)
    (ROOT/"Assets"/"Editor"/"Motions.json").write_text(json.dumps({"clips":takes},indent=2))


AXES = rot(90).to_matrix().to_4x4()     # Game axes in Blender's.


def frame(at,turned):
    return Matrix.Translation(at) @ turned.to_4x4()


class LooseFile:
    """What comes off a man, in a file of its own. Every man in the field gets a
    copy of his model with all that hangs in it, and the armies trade skins on
    one skeleton, so a loose piece can't live there. Its spots stand under joints
    of the same names as his, each without any turn or offset."""
    def __init__(self,name,model,rig,material):
        self.name,self.atlas,self.material = name,model.atlas,material
        self.bones = {b.name:b.matrix_local for b in rig.data.bones}
        self.joints = {}
        self.group = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(self.group)
        bpy.ops.object.select_all(action="DESELECT")

    def add(self,name,parent,place):
        obj = bpy.data.objects.new(name,None)
        self.group.objects.link(obj)
        obj.parent = parent
        obj.matrix_basis = place
        return obj

    def spot(self,joint,name,place):
        """In the joint's own axes. One on the chest is given where it lies on
        a man at rest."""
        if joint not in self.joints:
            self.joints[joint] = self.add(joint,None,self.bones[joint])
        if joint=="Chest":
            place = self.bones[joint].inverted() @ AXES @ place
        return self.add(name,self.joints[joint],place)

    def point(self,joint,name,at):
        return self.spot(joint,name,Matrix.Translation(at))

    def fittings(self,own,model):
        """What only a tube on the shoulder has: see missiles.py."""
        self.sockets(own,own.spots(pack_of(model)))

    def sockets(self,own,spots):
        self.spot("Prop","Cheek",Euler([radians(a) for a in own.cheek],"ZXY").to_matrix().to_4x4())
        for name,(joint,at,turned) in spots.items():
            self.spot(joint,name,frame(at,Matrix(turned)))

    def mesh(self,name,pieces,seat=None,inside=None):
        """Pieces drawn in the axes of a seat they lie in, or of the weapon itself.
        Those of a piece `inside` a spot are that spot's already."""
        out = np.array(seat.matrix_basis.inverted() if seat else Matrix.Identity(4))
        part = Part(name,atlas=self.atlas)
        for piece in pieces:
            points = np.asarray(piece.points) @ out[:3,:3].T+out[:3,3]
            part.fit(piece._replace(verts=points.tolist()),(0,0,0),(1,1,1))
        obj = part.object(self.material,self.group)
        obj.data.transform(AXES.inverted())
        obj.parent = inside or seat or self.joints["Prop"]

    def save(self):
        for obj in self.group.objects:
            obj.select_set(True)
        bpy.context.view_layer.update()
        bpy.ops.export_scene.fbx(filepath=str(MODELS/f"{self.name}.fbx"),use_selection=True,
            axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",object_types={"MESH","EMPTY"},
            use_triangles=True,bake_anim=False,path_mode="RELATIVE")
        # The next file's spots need the same plain names.
        for obj in list(self.group.objects):
            mesh = obj.data
            bpy.data.objects.remove(obj)
            if mesh:
                bpy.data.meshes.remove(mesh)
        bpy.data.collections.remove(self.group)


def pack_of(model):
    back = next(p for p in model.parts if p.name.endswith("_Chest"))
    return np.array(back.verts[back.bag])


def as_worn(rig,model):
    """What is on him from the hips to the head, for each cut of pack, without a
    pack and without a vest: name, spots all over his back with the head given
    room to turn, corners of the dressed trunk in every width of clothes."""
    skin = next(o for o in rig.children if o.name==model.name)
    keys = {k.name:np.empty(len(skin.data.vertices)*3,"f") for k in skin.data.shape_keys.key_blocks}
    for name,flat in keys.items():
        skin.data.shape_keys.key_blocks[name].data.foreach_get("co",flat)
    # Bind space is Blender's: back to the generators' axes.
    keys = {name:flat.reshape(-1,3)[:,(0,2,1)]*(1,1,-1) for name,flat in keys.items()}
    groups = [g.name for g in skin.vertex_groups]
    of = [groups[max(v.groups,key=lambda g:g.weight).group] for v in skin.data.vertices]
    trunk = np.array([g in ("Hips","Spine","Chest") for g in of])
    head = np.array([g in ("Neck","Head") for g in of])
    basis = keys["Basis"]
    faces = [tuple(p.vertices) for p in skin.data.polygons]
    solid = [f for f in faces if all(trunk[i] for i in f)]
    skull = [f for f in faces if all(head[i] for i in f)]
    cuts = [k for k in keys if k.startswith("Dress")]
    choices = [(str(i),[f"Pack{i}"] if i else []) for i in range(1+sum(k.startswith("Pack") for k in keys))]
    for name,worn in [*choices,("Bare",["Load1"]),*((n+"Shirt",w+["Load3"]) for n,w in choices if n not in "35")]:
        p = basis+sum(keys[w]-basis for w in worn)
        back = rockets.scatter(p,solid)
        crown = rockets.scatter(p,skull,.012)
        room = .03
        back = np.concatenate([back,*(crown+d for d in ((room,0,0),(-room,0,0),(0,0,room),(0,-room,0)))])
        shapes = np.concatenate([p[trunk],*(p[trunk]+(keys[k]-basis)[trunk] for k in cuts)])
        yield name,back,shapes


def loose_magazine(model,rig,material):
    """What a reload takes out of the weapon.

    Magazine is drawn in its own axes: Y runs up to its mouth, -Z to the
    muzzle, and its origin is where the hand holds it. Three spots tell where it
    goes: in the weapon, in the left palm, and in the pouch a fresh one comes
    from. A gun with a bipod also has the spot between its feet once they are
    down, one fed by a belt the spot where that goes in. EyeCup is where the eye
    looks in and Muzzle the middle of the muzzle's face. SupportShift is how far their left hand holds from where a
    rifleman's does. What else an air defence team's launcher has is told in
    missiles.py. LoadPull stands on the piece and its +Y points the way it leaves
    the weapon. One that hooks in at its front edge first tilts about
    MagazineHinge."""
    piece,weapon,pouch,turn = model.reload
    feed = weapon.feed
    upright = lambda *columns:Matrix(columns).transposed()
    # One that drops straight out is drawn along that way, any other along its length.
    pull = Vector(feed.pull)
    lean = feed.lean if feed.hinge or pull.y>=0 else degrees(atan2(-pull.z,-pull.y))
    seat = frame(feed.at,Matrix.Rotation(radians(lean),3,"X"))
    # The hand as it lies on the seated piece: palm, straight fingers, thumb.
    palm,point = Vector(feed.faces).normalized(),Vector(feed.fingers)
    point = (point-palm*point.dot(palm)).normalized()
    wrist = Vector(feed.palm)-point*PALM-palm*.001
    hand = frame(wrist,upright(palm,point,palm.cross(point)))
    # Upright in its pouch, rounds to the man's right, or as it hangs on the gun.
    stowed = Matrix(turn) @ (Matrix.Identity(3) if feed.faces[1] else upright((0,0,1),(0,1,0),(-1,0,0)))
    rise = Matrix.Rotation(radians(lean-feed.lean),3,"X")
    risen = (np.asarray(piece.points)-seat.translation) @ np.array(seat.to_3x3() @ rise.transposed())
    middle = Vector((risen.min(0)+risen.max(0))/2)
    chest = frame(Vector(pouch)-stowed @ middle,stowed @ rise)
    if model.role=="AntiArmor":
        # A round for the launcher comes from his back, nose up, where the left
        # hand reaches it behind the shoulder.
        chest = frame((-.200,1.500,.160),upright((0,0,-1),(1,0,0),(0,-1,0)))
    file = LooseFile(model.name+"Magazine",model,rig,material)
    seated = file.spot("Prop","MagazineSeat",seat)
    file.spot("HandL","MagazineGrip",hand.inverted() @ seat)
    file.spot("Chest","MagazinePouch",chest)
    file.point("Prop","BoltHandle",feed.bolt)
    file.point("Prop","EyeCup",weapon.eye)
    for name,at in (("Muzzle",weapon.muzzle),("SupportShift",weapon.support),("BeltTray",feed.tray)):
        if at:
            file.point("Prop",name,at)
    sight = getattr(model,"sight",None)
    if sight:
        file.point("Prop",*sights.spot(weapon.eye,sight))
    if feed.hinge:
        file.point("Prop","MagazineHinge",feed.hinge)
        pull.rotate(Matrix.Rotation(radians(feed.lean+TILT),3,"X"))
    file.spot("Prop","LoadPull",frame(feed.at,Matrix.Rotation(atan2(pull.z,pull.y),3,"X")))
    if weapon.bipod:
        file.point("Prop","BipodRest",weapon.bipod.rest)
        if hasattr(weapon.bipod,"high_rest"):
            file.point("Prop","TripodHighRest",weapon.bipod.high_rest)
    file.mesh("Magazine",[piece],seated)
    if getattr(model,"missile",None):
        file.fittings(model.missile,model)
        file.mesh("Caps",[model.loose_covers],seated)
    if model.role=="AntiArmor":
        from people import store
        tube = spots_on(rig,model,"Prop",rig.data.bones["Prop"].matrix_local)
        tag = next(tag for tag,prefix in ARMIES.values() if model.name in (prefix+"AntiArmor",prefix+"AirDefense"))
        back = rockets.Carried(tube[:,2].min(),tube[:,2].max(),weapon.muzzle[1])
        if not getattr(model,"missile",None):
            file.point("Prop","Tail",(0,back.axis,back.back))
        sling_on_pack(file,model,rig,back,tube,store()[tag+" Pack straps"])
    file.save()


def spots_on(rig,model,joint,axes):
    """Spots all over what moves with one of his joints, in the given axes."""
    skin = next(o for o in rig.children if o.name==model.name)
    held = skin.vertex_groups[joint].index
    of = [max(v.groups,key=lambda g:g.weight).group==held for v in skin.data.vertices]
    joint = np.array(axes.inverted())
    points = np.array([v.co for v in skin.data.vertices])@joint[:3,:3].T+joint[:3,3]
    return rockets.scatter(points,[tuple(p.vertices) for p in skin.data.polygons if all(of[i] for i in p.vertices)])


def sling_on_pack(file,model,rig,own,tube,webbing):
    """Seat the actual folded weapon, including its sight and stand, on each pack."""
    rolls,seats,fronts = range(0,360,15),{},[]
    for name,back,body in as_worn(rig,model):
        if not name.endswith("Shirt"):
            at,turn,roll = rockets.lying(own,tube,back,rolls)
            # He slings it the same way round whatever he has on his back.
            rolls = roll,
            seats[name] = at,turn
            file.spot("Chest","Slung"+name,frame(at,Matrix(turn)))
        file.mesh("Strap"+name,[rockets.strap_round(own,seats[name.removesuffix("Shirt")],body,webbing)])
        if name in ("0","0Shirt"):
            fronts.append((name,back,body))
    return fronts


def loose_launcher(model,rig,material,army,team,air=False):
    """The light launcher that one man of this army's rifle squad has with him:
    see rockets.py."""
    tag,prefix = ARMIES[army]
    own = rockets.shoulder_missile(army) if air else rockets.launchers()[army]
    meshes = rockets.meshes(army,air)
    name = "AirDefenseLight" if air else "SpecialistAntiArmorLight" if team else "AntiArmorLight"
    file = LooseFile(prefix+name,model,rig,material)
    spots = own.spots()
    if air:
        spots["Shoulder"] = ("Prop",rockets.SHOULDER,np.eye(3))
    file.sockets(own,spots)
    webbing, = meshes.pop("Strap")
    weapon, = meshes.pop("Sling")
    # The tube and webbing keep the army sheet. Its sling ends meet the actual rifle.
    paint = rockets.sling_paint(weapon,SLING_SHOWS[tag+" Rifle"])
    swivels = sorted(SLINGS[tag+("team Rifle" if team else " Rifle")],key=lambda v:-v[2])
    for name,pieces in meshes.items():
        file.mesh(name,pieces)
    tube = np.concatenate([rockets.scatter(p.points,[f for f,_ in p.faces]) for name in ("Carried","Round") for p in meshes.get(name,())])
    fronts = sling_on_pack(file,model,rig,own,tube,webbing)
    rifle,chest = spots_on(rig,model,"Prop",rig.data.bones["Prop"].matrix_local),rig.data.bones["Chest"].head_local.z
    trunk = spots_on(rig,model,"Chest",AXES)
    nape = rockets.nape_of(trunk)
    for name,back,body in fronts:
        at,turn = rockets.hanging(rifle,back,body,chest)
        hung = file.spot("Chest","Rifle"+name[1:],frame(at,Matrix(turn)))
        for end,swivel in (("Rear",swivels[0]),("Front",swivels[-1])):
            file.add(end+name[1:],hung,Matrix.Translation(swivel))
            seat,half = rockets.strand(at+turn@np.array(swivel),nape,np.concatenate((trunk,body)),paint)
            hold = file.spot("Chest","Sling"+end+name[1:],frame(seat[0],Matrix(seat[1])))
            file.mesh("Sling"+end+name[1:]+"Mesh",[half],inside=hold)
    file.save()


def export_character(model,material):
    group = bpy.data.collections.new(model.name)
    bpy.context.scene.collection.children.link(group)
    bpy.ops.object.select_all(action="DESELECT")
    rig,rest = make_skin(model,group,material)
    # The rival uniforms use the existing role's skeleton and all its takes
    # in the player. Export just the weighted meshes and bind pose for them.
    animated = not getattr(model,"rival",False)
    if animated:
        key_motion(rig,rest,model.name)
    bpy.context.view_layer.objects.active = rig
    bpy.context.view_layer.update()
    if model.name not in AUTHORING_ONLY:
        bpy.ops.export_scene.fbx(filepath=str(MODELS/f"{model.name}.fbx"),use_selection=True,
            axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",
            object_types={"MESH","ARMATURE"},add_leaf_bones=False,use_triangles=True,use_mesh_modifiers=False,
            bake_anim=animated,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,
            bake_anim_force_startend_keying=True,bake_anim_simplify_factor=.1,path_mode="RELATIVE")
        if hasattr(model,"reload"):
            loose_magazine(model,rig,material)
        if hasattr(model,"launchers"):
            army,team = model.launchers
            from uniform import SHEETS
            paint = material(SHEETS[army]) if team else material
            loose_launcher(model,rig,paint,army,team)
            if team:
                loose_launcher(model,rig,paint,army,team,air=True)
    # In a full bake also use the shared action for the editable .blend.
    if not animated:
        source = bpy.data.objects.get(model.role+"_Rig")
        if source and source.animation_data:
            motion = rig.animation_data_create()
            motion.action = source.animation_data.action
            motion.action_slot = source.animation_data.action_slot
        else:
            # The FBX shares the base clips. Pose the portrait after export
            # so the tools he isn't using are folded away just as they are in play.
            key_motion(rig,rest,model.role,still=("Stand",0))
    for obj in group.objects:
        obj.hide_render = obj.name.endswith("_LOD1")
    return group
