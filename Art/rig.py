"""Build the deform rig and author root-relative motion in Blender.

X = lateral, Y = forward, Z = vertical after mesh.blender(). Each clip has
an identical first/last frame and a two-frame pad before the following take.
"""
from math import acos, atan2, cos, degrees, hypot, pi, radians, sin
import json

import bpy
from mathutils import Euler, Vector

from mesh import MODELS, ROOT, Part, blender

CLIPS = {"Stand": 108, "Walk": 26, "Run": 18, "Limp": 33, "Crouch": 53, "Help": 36,
         "Carry": 32, "Down": 49, "Work": 27, "Scramble": 17, "Signal": 40, "Vault": 24}
PARENT = {"Hips": None, "Spine": "Hips", "Head": "Spine"}
for s in ("L","R"):
    PARENT.update({"Leg"+s: "Hips", "Shin"+s: "Leg"+s, "Foot"+s: "Shin"+s,
                   "Arm"+s: "Spine", "Forearm"+s: "Arm"+s})


def make_skin(model, group, material):
    """One skinned surface, with a small weight feather at each fabric joint."""
    data = bpy.data.armatures.new(model.name+" skeleton")
    rig = bpy.data.objects.new(model.name+"_Rig",data)
    group.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    pivots = {"Hips": Vector((0,0,.895))}
    skin = Part(model.name)
    weights = []
    for part in model.parts:
        key = "Hips" if part is model else part.name.split("_",1)[1]
        if key != "Hips":
            pivots[key] = Vector(blender(part.pivot))
        base = len(skin.verts)
        skin.smooth.extend(len(skin.faces)+i for i in part.smooth)
        skin.verts.extend(part.verts)
        skin.faces.extend(tuple(base+idx for idx in face) for face in part.faces)
        skin.uvs.extend(part.uvs)
        for i,v in enumerate(part.verts):
            distance = (Vector(blender(v))-pivots[key]).length
            blend = .34*max(0,1-distance/.134) if key != "Hips" else 0
            weights.append((base+i,key,blend))

    ends = {"Head": (0,.06,1.86), "Spine": pivots["Head"], "Hips": pivots["Spine"]}
    for side,sign in (("L",-1),("R",1)):
        ends.update({"Leg"+side:pivots["Shin"+side], "Shin"+side:pivots["Foot"+side],
                     "Foot"+side:(sign*.15,.174,.055), "Arm"+side:pivots["Forearm"+side],
                     "Forearm"+side:(sign*.254,.085,.777)})
    bpy.ops.object.mode_set(mode="EDIT")
    for key,parent in PARENT.items():
        bone = data.edit_bones.new(key)
        bone.head, bone.tail = pivots[key], ends[key]
        if parent:
            bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    mesh = skin.object(material,group)
    mesh.parent = rig
    slots = {name:mesh.vertex_groups.new(name=name) for name in PARENT}
    for index,key,blend in weights:
        slots[key].add([index],1-blend,"REPLACE")
        if blend:
            slots[PARENT[key]].add([index],blend,"REPLACE")
    mod = mesh.modifiers.new("Uniform · skin","ARMATURE")
    mod.object = rig
    mesh.select_set(True)
    data.display_type = "OCTAHEDRAL"
    rig.show_in_front = True
    return rig


def solve_leg(forward, fall, pitch):
    # Hip and ankle targets in the sagittal plane. Lock the sole through
    # stance, then roll off the toe and lift the foot on the return arc.
    a,b = .428,.362
    length = min(a+b-.0001, max(abs(a-b)+.001,hypot(forward,fall)))
    upper = degrees(atan2(forward,fall)+acos((length*length+a*a-b*b)/(2*a*length)))
    bend = degrees(acos((a*a+b*b-length*length)/(2*a*b)))-180
    return upper-6, bend+18, pitch-(upper+bend+12)


def sample(clip, t):
    phase = 2*pi*t
    wave = sin(phase)
    low = clip in ("Crouch","Help","Work")
    lifting = clip == "Carry"
    moving = clip in ("Walk","Run","Limp","Carry","Scramble")
    run = clip in ("Run","Scramble")
    limp = clip == "Limp"
    contact = .37 if run else .61
    bounce = .044*cos(2*phase+.61) if run else .019*cos(2*phase+.15)
    forward = 0
    z = -.019+.009*wave
    lean, twist, roll = -3, 4*wave, 1.9*cos(phase)
    side = .017*wave
    if moving:
        z = (-.077 if run else -.068)+bounce
        lean = -15 if run else -5
        twist, roll, side = 9*cos(phase), 3*wave, .028*wave
        if limp:
            z -= max(0,wave)*.085
            roll += 9+7*wave
            lean -= 9
        if lifting:
            lean = -28+2*wave
            z -= .093
        if clip == "Scramble":
            lean = -32+3*wave
            z -= .153
    if low:
        z = -.405+.014*wave
        lean = -22+5*wave
        forward = -.065
        if clip == "Help":
            lean = -48+7*wave
        if clip == "Work":
            lean = -41+16*wave
    if clip == "Down":
        z = -.735+.007*wave
        roll, twist, lean = 0, 0, 0
    if clip == "Vault":
        lift = sin(pi*t)**2
        z = -.055 + lift*.557
        forward = .131*wave
        lean,twist,roll = -13-35*lift, -31*lift, 14*lift

    pose = {"Hips":(0,roll*.4,-twist*.62), "Spine":(lean,roll,twist),
            "Head":(-lean*.72+3*sin(phase*2),-roll*.7,7*wave)}
    if clip == "Stand":
        pose["Head"] = (-4+5*sin(phase*2),2*cos(phase),23*sin(phase+.73)+9*sin(phase*3))
    if clip == "Down":
        pose["Hips"] = (85,6,5)
        pose["Spine"] = (9+wave*2,0,7)
        pose["Head"] = (-10,24,0)
    if clip in ("Help","Work"):
        pose["Head"] = (-7,0,4*wave)
    for suffix,sign in (("L",-1),("R",1)):
        ft = (t + (.5 if sign > 0 else 0))%1
        stride = .355 if run else .318
        if lifting or limp:
            stride = .25 if sign < 0 else .201
        if moving:
            if ft < contact:
                reach = stride*(1-2*ft/contact)
                up = 0
                angle = 9*max(0,1-ft/.12)-18*max(0,1-(contact-ft)/.12)
            else:
                q = (ft-contact)/(1-contact)
                reach = -stride*cos(pi*q)
                up = (.29 if run else .139)*sin(pi*q)**2
                angle = -36*sin(2*pi*q)*sin(pi*q)
                if limp and sign > 0:
                    up *= .23
        elif low:
            reach = .21 if sign < 0 else -.293
            up,angle = 0,0 if sign < 0 else -69
        else:
            reach,up,angle = sign*.096,0,0
        fall = .779+z-up
        leg,shin,foot = solve_leg(reach-forward,fall,angle)
        upper, elbow = -3 + sign*4*wave, 29+9*sign
        spread = sign*3
        if moving:
            upper = -15 - cos(phase)*sign*(37 if run else 26)
            elbow = (65 if run else 33)+10*wave*sign
        if low:
            upper, elbow = 23+sign*13, 57
        if clip in ("Help","Work"):
            upper,elbow,spread = 57+sign*13*wave, 35-18*wave, -sign*7
        if lifting:
            upper,elbow,spread = -31+5*wave, 21, -sign*4
        if clip == "Signal" and sign < 0:
            raised = sin(t*pi)**.65
            upper,elbow,spread = 34*raised,24+116*raised, -16*raised
        if clip == "Down":
            upper,elbow,spread = 14,12+26*(sign+1),sign*36
            leg,shin,foot = 4+sign*6,-7,-31
        if clip == "Vault":
            local = max(0,sin(pi*(t-.11*sign)))**2
            leg,shin,foot = 13+local*103,-33-local*92,8+17*lift
            upper,elbow,spread = (13+(48+sign*33)*lift,32+13*wave,sign*22*lift)
        pose["Leg"+suffix] = (leg,sign*2,0)
        pose["Shin"+suffix] = (shin,0,0)
        pose["Foot"+suffix] = (foot,0,sign*4)
        pose["Arm"+suffix] = (upper,spread,-sign*4)
        pose["Forearm"+suffix] = (elbow,0,sign*13)
    return pose,Vector((side,forward,z))


def key_motion(rig):
    scene = bpy.context.scene
    scene.render.fps = 30
    scene.frame_start = 0
    rig.animation_data_create()
    action = bpy.data.actions.new(rig.name+" | field motion")
    rig.animation_data.action = action
    bases = {b.name:b.matrix_local.to_quaternion() for b in rig.data.bones}
    takes, frame = [], 0
    for name,length in CLIPS.items():
        takes.append(dict(name=name,start=frame,end=frame+length))
        marker = action.pose_markers.new(name)
        marker.frame = frame
        for j in range(length+1):
            pose,offset = sample(name,j/length)
            for key,angles in pose.items():
                bone = rig.pose.bones[key]
                q = Euler(tuple(radians(a) for a in angles)).to_quaternion()
                bone.rotation_quaternion = bases[key].inverted() @ q @ bases[key]
                bone.keyframe_insert("rotation_quaternion",frame=frame+j,group=key)
                if key == "Hips":
                    bone.location = bases[key].inverted() @ offset
                    bone.keyframe_insert("location",frame=frame+j,group=key)
        frame += length+3
    scene.frame_end = frame-3
    scene.frame_set(0)
    (ROOT/"Assets"/"Editor"/"Motions.json").write_text(json.dumps({"clips":takes},indent=2))
    return rig


def export_character(model,material):
    group = bpy.data.collections.new(model.name)
    bpy.context.scene.collection.children.link(group)
    bpy.ops.object.select_all(action="DESELECT")
    rig = key_motion(make_skin(model,group,material))
    bpy.context.view_layer.objects.active = rig
    bpy.context.view_layer.update()
    bpy.ops.export_scene.fbx(filepath=str(MODELS/f"{model.name}.fbx"),use_selection=True,
        axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",
        object_types={"MESH","ARMATURE"},add_leaf_bones=False,use_triangles=True,
        bake_anim=True,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,bake_anim_simplify_factor=.1,path_mode="RELATIVE")
    return group
