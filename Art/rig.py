"""Bake world-space pose targets to the local rotations of one Unity Legacy take.

Here X is lateral, Y forward, Z up. Targets are in metres. Both limb chains
start slightly bent in bind space, so skinning shares the cost of flexion
and extension instead of collapsing a straight cylinder at full flexion.
"""
import json
from math import cos, exp, pi, radians, sin, sqrt

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

from mesh import MODELS, ROOT, Part, blender
from people import SIDES, paint_uniform

FPS = 30
CLIPS = {"Stand":108,"Walk":26,"Run":18,"Limp":33,"Crouch":53,"Help":36,
         "Carry":32,"Down":49,"Work":27,"Scramble":17,"Signal":40,"Vault":24,
         "Sprint":16,"CrouchWalk":32,"Prone":64,"Crawl":48,"Aim":36,"KneelAim":36,
         "ProneAim":36,"Throw":32,"Dive":25,"Drag":38,"Dig":48,"Build":31,"Dead":39}
ONCE = {"Vault","Throw","Dive","Dead"}
# Signed velocity, stance fraction, sole clearance, hip height.
GAIT = {"Walk":(1.36,.58,.126,.876),"Run":(3.01,.34,.289,.858),
        "Limp":(1.21,.60,.093,.827),"Scramble":(3.41,.32,.249,.701),
        "Sprint":(5.15,.27,.399,.827),"CrouchWalk":(1.06,.61,.139,.636),
        "Carry":(1.12,.63,.124,.811),"Drag":(-.77,.64,.092,.702)}
CRAWL_SPEED = .58
PARENT = {"Hips":None,"Spine":"Hips","Chest":"Spine","Neck":"Chest","Head":"Neck"}
for side,_ in SIDES:
    for root,chain in (("Hips",("Leg","Shin","Foot","Toe")),
                       ("Chest",("Clavicle","Arm","Forearm","Hand"))):
        for link in chain:
            PARENT[link+side] = root
            root = link+side
PROPS = ("Prop","Spade","Mallet","Passenger")
PARENT.update(dict.fromkeys(PROPS,"Chest"))
UP = Vector((0,0,1))
DOWN = -UP
FORWARD = Vector((0,1,0))
IDENTITY = Quaternion()


def rot(pitch=0,roll=0,yaw=0):
    return Euler(tuple(map(radians,(pitch,roll,yaw)))).to_quaternion()


def ease(x):
    x = min(max(x,0),1)
    return x*x*(3-2*x)


def arc(a,b,c,d,t):
    """Continuous reach through two control points without stopping at either."""
    ab,bc,cd = a.lerp(b,t),b.lerp(c,t),c.lerp(d,t)
    return ab.lerp(bc,t).lerp(bc.lerp(cd,t),t)


def blend(key,p):
    """Blend across successive rings, including wrists, ankles, toes and collar."""
    x,f,z = p
    side = key[-1]
    if key=="Hips" and z>1:
        chain = [("Hips",1.037,.094),("Spine",1.224,.134),("Chest",2,0)]
    elif key.startswith(("Leg","Shin","Foot")):
        chain = [("Foot"+side,.173,.073),("Shin"+side,.52,.122),
                 ("Leg"+side,.933,.121),("Hips",2,0)]
        if z<.122 and f>.068:
            toe = ease((f-.068)/.093)
            return {"Foot"+side:1-toe,"Toe"+side:toe}
    elif key.startswith(("Arm","Hand")):
        chain = [("Hand"+side,.837,.046),("Forearm"+side,1.107,.107),
                 ("Arm"+side,1.443,.093),("Clavicle"+side,2,0)]
        if z>1.373:
            z += (.222-abs(x))*.55
    elif key=="Neck":
        chain = [("Chest",1.457,.058),("Neck",1.532,.048),("Head",2,0)]
    else:
        return {key:1}
    for i,(bone,pivot,radius) in enumerate(chain):
        if z < pivot+radius:
            if z <= pivot-radius:
                return {bone:1}
            w = ease(.5+.5*(z-pivot)/radius)
            return {bone:1-w,chain[i+1][0]:w}
    raise ValueError(key)


def bind_pose(joints):
    rest = {}
    for name,parent in PARENT.items():
        q = rot({"Leg":17,"Shin":-17,"Arm":-21,"Forearm":36,"Hand":36}.get(name[:-1],0))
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
        tip = FORWARD if name.startswith("Toe") else DOWN if name.startswith("Hand") else UP
        bone.tail = rest[children[0]][0] if children else bone.head+rest[name][1] @ (tip*.108)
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
    weights = []
    for part in model.parts:
        bone = "Hips" if part is model else part.name.split("_",1)[1]
        offset = len(skin.verts)
        skin.smooth.extend(len(skin.faces)+i for i in part.smooth)
        skin.faces.extend(tuple(offset+j for j in f) for f in part.faces)
        skin.uvs.extend(part.uvs)
        for v in part.verts:
            p = Vector(blender(v))
            w = blend(bone,p)
            weights.append(w)
            # Interpolate the tangent frame at a joint to retain its cross section.
            a,b = next(iter(w)),next(reversed(w))
            pivot = joints[b] if PARENT[b]==a else joints[a]
            target = rest[a][0]+rest[a][1] @ (pivot-joints[a])
            q = rest[a][1].slerp(rest[b][1],w[b])
            x,y,z = target + q @ (p-pivot)
            skin.verts.append((x,z,-y))
    mesh = skin.object(material,group)
    mesh.parent = rig
    slots = {key:mesh.vertex_groups.new(name=key) for key in PARENT}
    for i,weights_at_vertex in enumerate(weights):
        for key,w in weights_at_vertex.items():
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
    if clip=="Limp":
        stance += -.092*s
        if s>0:
            clearance *= .4
    stride = speed*CLIPS[clip]/FPS
    if phase<=stance:
        return stride*(stance*.5-phase),0,0
    u = (phase-stance)/(1-stance)
    lift = sin(pi*u)**2
    # Hermite return with matched landing and takeoff velocity.
    forward = stride*(stance*.5-phase+ease(u))
    pitch = (-52 if clearance>.18 else -27)*sin(2*pi*u)*sin(pi*u)
    # Roll off the ground early enough to avoid snapping to full extension.
    if clip in ("Run","Sprint"):
        lift += (.15/clearance)*(1-exp(-11*lift))*(1-lift)**3
    # Make room for the descending toe or heel while rotating in the air.
    toe = .195 if pitch<0 else .087
    up = max(clearance*lift,toe*abs(sin(radians(pitch)))+.095*(cos(radians(pitch))-1))
    return forward,up,pitch


def body(clip,t,role):
    wave = sin(2*pi*t)
    beat = cos(2*pi*t)
    side,fwd,z = .024*wave,0,.907+.006*beat
    lean,roll,twist = -6,1.8*beat,-8+3*wave
    look,pan = -4,17*sin(2*pi*t+.46)+6*sin(6*pi*t)
    if clip in GAIT:
        _,stance,clearance,z = GAIT[clip]
        fast = clearance>.18
        if fast:
            z -= .044*cos(4*pi*(t-stance*.5))
        else:
            z += .021*cos(4*pi*(t-.26))
        side = (.019 if fast else .034)*sin(2*pi*(t+.02))
        lean = {"Sprint":-27,"Run":-17,"Scramble":-41,"Limp":-19,"Carry":-24,
                "CrouchWalk":-32,"Drag":18}.get(clip,-10) + 2*sin(4*pi*t)
        pan,twist,roll = 4*wave, (12 if fast else 7)*beat-6,3*wave
        if clip=="Limp":
            z -= .053*max(0,-wave)
            roll += 12-6*wave
        if clip=="Carry":
            roll += 8
            pan = 11
    if clip in ("Crouch","KneelAim","Help","Work","Build","Dig"):
        z,fwd = .512+.008*beat,-.063
        lean,pan = -24,8*wave
        if clip in ("Help","Work","Build"):
            lean = -54+ (16 if clip=="Work" else 8)*wave
            look,twist = -42,9*wave
            fwd += .082*(1-wave)
        if clip=="Dig":
            z,fwd = .721+.091*wave,.057-.093*wave
            lean,look,twist = -39+21*wave,-36,-16*beat
    if clip in ("Aim","KneelAim"):
        lean,pan,twist,look = -13,0,-12,0
    if clip in ("Prone","Crawl","ProneAim"):
        z,fwd = .175+.009*wave,-.23
        lean,look,pan,roll,twist = -78,-13,5*wave,3*beat,0
        if clip=="Crawl":
            z += .05
            roll,twist = 11*beat,8*wave
    if clip in ("Down","Dead"):
        fall = 1 if clip=="Down" else ease((t-.09)/.65)
        pain = wave if clip=="Down" else 0
        z += (.199+.007*pain-z)*fall
        side *= 1-fall
        lean,roll,twist = 99*fall+1.5*pain,9*fall,7*fall
        look,pan = lean+8*fall,fall*(23+9*pain)
        fwd = .15*fall
        if clip=="Dead":
            z += .029*sin(pi*ease((t-.74)/.19))
    if clip=="Vault":
        lift = sin(pi*t)**2
        z = .856+.554*lift
        lean,roll,twist = -17-51*lift,21*lift,-24*lift
        fwd,pan = .094*wave,0
    if clip=="Throw":
        twist = -41*sin(2*pi*t)*sin(pi*t)
        lean = -8+17*wave
        pan = 0
    if clip=="Dive":
        dive = ease((t-.09)/.81)
        z = .841-.666*dive+.165*sin(pi*dive)
        lean = -18-60*ease(t/.76)
        look,pan,fwd,twist = -13,0,-.23*dive,0
    prone = clip in ("Down","Dead","Prone","ProneAim","Crawl","Dive")
    yaw = -twist*.67 if clip in GAIT else twist*.45
    hips = rot(lean if prone else lean*.3,roll*.45,yaw)
    spine = rot(lean if prone else lean*.79,roll*.75,twist*.48)
    if clip in ("Down","Dead"):
        # Let the hips hit first, then settle the shoulders over the pack.
        support = {"Medic":16,"Engineer":27,"Guard":34,"Scout":74}.get(role,60)
        hips = rot(36*fall,roll*.45,yaw)
        spine = rot(support*fall,roll*.75,twist*.48)
    chest = rot(lean,roll,twist)
    head = rot(look,roll*.21,pan)
    return Vector((side,fwd,z)),hips,spine,chest,head


def legs(pose,clip,t):
    root,hips = pose["Hips"]
    for side,s in SIDES:
        hip = root + hips @ Vector((s*.098,0,0))
        reach,up,pitch = -.139*s,0,0
        width = .164
        if clip in GAIT:
            reach,up,pitch = step(clip,t,s)
            width = .092 if clip!="Drag" else .141
        if clip in ("Crouch","KneelAim","Help","Work","Build"):
            reach,up,pitch = (.276,0,0) if s<0 else (-.438,.12,-71)
            width = .199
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
            dive = ease(t/.845) if clip=="Dive" else 1
            width += (.071+.153*int(crawl))*dive
            reach = reach*(1-dive)+(-1.058+.36*bend)*dive
            up = (.12+.054*sin(pi*max(0,(phase-.36)/.64))**2*int(crawl))*dive
            pitch = -71*dive
            if clip=="Dive":
                up += .274*sin(pi*dive)
        if clip in ("Down","Dead"):
            fall = 1 if clip=="Down" else ease((t-.09)/.65)
            shift = .07*sin(2*pi*t) if clip=="Down" else 0
            reach += ((.934 if s<0 else .728+shift)-reach)*fall
            pitch = (51 if s<0 else 17)*fall
            up = .087*sin(radians(pitch))+.095*(cos(radians(pitch))-1)
            width += .09*fall
        goal = Vector((width*s,reach,.095+up))
        pole = Vector((s*.213,1,.03))
        if clip in ("Prone","Crawl","ProneAim","Dive"):
            pole = Vector((s*.89,1,-.41))
        if clip in ("Down","Dead"):
            pole.z = .8
        leg,shin = chain(hip,goal,pole,.43,.425)
        foot = rot(pitch,0,-s*6)
        pose["Leg"+side] = hip,leg
        knee = hip+leg @ (DOWN*.43)
        pose["Shin"+side] = knee,shin
        ankle = knee+shin @ (DOWN*.425)
        pose["Foot"+side] = ankle,foot
        pose["Toe"+side] = ankle+foot @ Vector((0,.112,-.059)),rot(pitch*.68,0,-s*6)


def hands(pose,clip,t,role):
    chest,q = pose["Chest"]
    wave,beat = sin(2*pi*t),cos(2*pi*t)
    shoulder = chest+q @ Vector((0,0,.183))
    fast = clip in ("Run","Sprint","Scramble")
    aiming = clip in ("Aim","KneelAim","ProneAim")
    flat = clip in ("Prone","ProneAim","Crawl")
    firing = 0
    if aiming:
        for start in (.09,.245,.4):
            dt = t-start
            if 0<dt<.17:
                firing += ease(dt/.035)*(1-ease((dt-.035)/.135))
    grip = shoulder + Vector((.094,.292,-.23+.012*wave))
    orientation = rot(-21+2*wave,-8,39+3*beat)
    if clip in GAIT and not fast:
        grip += Vector((.048*beat,.02*wave,.035*cos(4*pi*t+.33)))
        orientation = rot(-22+6*wave,-14,52+9*beat)
    if fast:
        # Keep a single smooth arm swing per stride, slightly behind the chest.
        pump = sin(2*pi*t-.19)
        grip = shoulder + Vector((.10+.05*beat,.28+.075*pump,-.14+.09*pump))
        orientation = rot(-30+16*pump,-12,50+9*beat)
    if flat or aiming:
        grip = shoulder+Vector((.109,.281-.048*firing,-.069+.007*wave))
        orientation = rot(5*firing if aiming else -7,0,0 if aiming else 12)
    if clip=="Dive":
        dive = ease(t/.78)
        grip = grip.lerp(shoulder+Vector((.109,.281,-.069)),dive)
        orientation = orientation.slerp(rot(-7,0,12),dive)
    if clip=="Vault":
        lift = sin(pi*t)**2
        grip += Vector((.197,.037,.177))*lift
        orientation = orientation.slerp(rot(-4,0,7),lift)
    if clip in ("Help","Work","Dig","Build","Carry","Drag","Down","Dead"):
        grip = chest+q @ Vector((.271,-.113,.012))
        orientation = q @ rot(-72,69,-14)
    pose["Prop"] = grip,orientation
    targets = {"R":grip,"L":grip+orientation @ Vector((0,.266,.036))}
    if clip in ("Help","Work","Build"):
        for side,s in SIDES:
            targets[side] = shoulder+Vector((s*.116,.233+.066*s*beat,-.516+.059*s*wave))
    if clip=="Build":
        lift = (.5+.5*wave)**1.6
        targets["R"] += Vector((.071,-.132,.408))*lift
        pose["Mallet"] = targets["R"],rot(-82+95*lift)
    if clip=="Dig":
        right = shoulder+Vector((.172,.277,-.196+.126*wave))
        tool = rot(23+17*wave,12+17*beat,12*beat)
        pose["Spade"] = right,tool
        targets["R"],targets["L"] = right,right+tool @ (DOWN*.365)
    elif role=="Engineer":
        pose["Spade"] = chest+q @ Vector((-.035,-.367,-.048)),q @ rot(177,-32,0)
    if clip=="Signal":
        # Wide arc, clear of the shoulder, so the elbow does not whip as it folds.
        raised = shoulder+q @ Vector((-.34,.26,.40))
        targets["L"] = targets["L"].lerp(raised,ease(sin(pi*t)))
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
        pose["Passenger"] = shoulder+Vector((0,-.178,.097)),rot(-7,-5+3*wave,5*beat)
        targets = {"L":shoulder+Vector((-.342,.01,-.268)),"R":shoulder+Vector((.368,-.022,-.314))}
    if clip=="Drag":
        targets = {side:shoulder+Vector((s*.169,.489,-.371)) for side,s in SIDES}
    if clip=="Crawl":
        phase = (t+.5)%1
        reach = CRAWL_SPEED*CLIPS[clip]/FPS*(ease((phase-.38)/.62)-phase)
        targets["L"] = Vector((-.289,.739+reach,.071+.111*sin(pi*max(0,(phase-.38)/.62))**2))
    if clip in ("Down","Dead"):
        fall = 1 if clip=="Down" else ease((t-.09)/.65)
        for side,s in SIDES:
            reach = shoulder+Vector((s*(.55 if s<0 else .36),.28,-.15))
            reach.z += (.078-reach.z)*fall
            targets[side] = reach
        if clip=="Down":
            targets["R"] = chest+Vector((-.037,.266,.176+.025*wave))
    for side,s in SIDES:
        base = chest + q @ Vector((s*.042,0,.165))
        target = targets[side]
        reach = ease(((target-shoulder).length-.36)/.29)
        clavicle = q @ rot(0,-s*reach*9,s*reach*16)
        start = base+clavicle @ Vector((s*.181,0,.018))
        pose["Clavicle"+side] = base,clavicle
        pole = Vector((s*.62,-.72,-1))
        if flat or clip=="Dive":
            prone_pole = Vector((s*1.14,-.2,-.59))
            pole = pole.lerp(prone_pole,ease(t/.78) if clip=="Dive" else 1)
        if clip in ("Down","Dead"):
            pole = pole.lerp(Vector((s*.85,-.86,-.29)),fall)
        if clip=="Signal" and s<0:
            pole = Vector((-.7,.35,-.8))
        if clip=="Throw" and s>0:
            pole = Vector((.45,-.15,-1))
        if clip=="Vault" and s<0:
            pole = Vector((-1,.1,.25))
        upper,lower = chain(start,target,pole,.315,.342)
        # Elbows point away from the ribs. Reverse the bend plane's lateral
        # axis on arms so that the forearm faces forward in the bind pose.
        upper,lower = upper @ rot(0,0,180),lower @ rot(0,0,180)
        elbow = start + upper @ (DOWN*.315)
        wrist = elbow + lower @ (DOWN*.27)
        pose["Arm"+side] = start,upper
        pose["Forearm"+side] = elbow,lower
        wrist_turn = lower
        if clip=="Signal" and s<0:
            wrist_turn = lower.slerp(rot(164,0,26),ease(sin(pi*t)*1.15)*.72)
        pose["Hand"+side] = wrist,wrist_turn


def sample(clip,t,role):
    root,hips,spine,chest,head = body(clip,t,role)
    waist = root+hips @ (UP*.087)
    ribs = waist+spine @ (UP*.202)
    neck = ribs+chest @ (UP*.223)
    neck_q = chest.slerp(head,.56)
    pose = {"Hips":(root,hips),"Spine":(waist,spine),"Chest":(ribs,chest),
            "Neck":(neck,neck_q),"Head":(neck+neck_q @ Vector((0,.012,.069)),head)}
    legs(pose,clip,t)
    hands(pose,clip,t,role)
    return pose


def key_motion(rig,rest,role):
    scene = bpy.context.scene
    scene.render.fps = FPS
    scene.frame_start = 0
    rig.animation_data_create()
    action = bpy.data.actions.new(rig.name+" | field motion")
    rig.animation_data.action = action
    bases = {b.name:b.matrix_local.to_quaternion() for b in rig.data.bones}
    takes,frame = [],0
    last = {}
    for name,length in CLIPS.items():
        take = dict(name=name,start=frame,end=frame+length)
        if name in ONCE:
            take["once"] = True
        takes.append(take)
        action.pose_markers.new(name).frame = frame
        for j in range(length+1):
            pose = sample(name,j/length,role)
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
        frame += length+3
    scene.frame_end = frame-3
    scene.frame_set(0)
    (ROOT/"Assets"/"Editor"/"Motions.json").write_text(json.dumps({"clips":takes},indent=2))


def export_character(model,material):
    if "Uniform" not in bpy.data.materials:
        paint_uniform()
    group = bpy.data.collections.new(model.name)
    bpy.context.scene.collection.children.link(group)
    bpy.ops.object.select_all(action="DESELECT")
    rig,rest = make_skin(model,group,material)
    key_motion(rig,rest,model.name)
    bpy.context.view_layer.objects.active = rig
    bpy.context.view_layer.update()
    bpy.ops.export_scene.fbx(filepath=str(MODELS/f"{model.name}.fbx"),use_selection=True,
        axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",
        object_types={"MESH","ARMATURE"},add_leaf_bones=False,use_triangles=True,
        bake_anim=True,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,bake_anim_simplify_factor=.1,path_mode="RELATIVE")
    for obj in group.objects:
        obj.hide_render = obj.name.endswith("_LOD1")
    return group
