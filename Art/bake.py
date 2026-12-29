"""Build anything the game draws: one model, a family or everything.

    .art-env/bin/python Art/bake.py Tank              its FBX, its wreck and its card
    .art-env/bin/python Art/bake.py Tank --sculpt     all of that from its script, with new paint
    .art-env/bin/python Art/bake.py RivalLine Medic   soldiers, with cards and faces
    .art-env/bin/python Art/bake.py squads            the recruitment teams of all armies
    .art-env/bin/python Art/bake.py all               every model, with a copy to look at in Builds/
"""
import argparse
from importlib import import_module
from contextlib import contextmanager, nullcontext
from itertools import chain, tee
from math import atan2, radians, sqrt
from pathlib import Path
from tempfile import TemporaryDirectory

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector
from PIL import Image

from marks import FACTIONS
from mesh import AUTHORING_ONLY, EDITOR_MODELS, KIT, MODELS, ROOT, Part, paint
from rig import as_worn, export_character, frame, key_motion, make_skin, pack_of, rot, sample
from wardrobe import FACES
import camp
import bivouac
import district
import earthworks
import hud
import landmarks
import machines
import missiles
import people
import rockets
import streets
import tools
import valley
import works
import mortars
import free_works


def free_machines():
    yield from machines.district()
    yield from free_works.models()


# Each generator owns one family of models, and its name builds the family.
SOURCES = {"people": people.models, "machines": machines.models, "works": works.models, "mortars": mortars.models,
           "tools": tools.models, "valley": valley.models, "district": district.models, "landmarks": landmarks.models,
           "streets": streets.models, "rival_people": lambda: people.models("russia"),
           "rival_machines": lambda: machines.models(rival=True),
           "free_people": lambda: people.models("rebels"), "china_people": lambda: people.models("china"),
           "free_machines": free_machines, "free_aid": machines.aid, "camp": camp.models, "bivouac": bivouac.models,
           "flat_growth": lambda: import_module("flat_growth").models(),
           "falls": lambda names=None: import_module("falls").models(names)}


def selection():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter, allow_abbrev=False)
    parser.add_argument("names", nargs="+", metavar="NAME", help="models, squads, all, or a family: "+", ".join(SOURCES))
    parser.add_argument("--sculpt", action="store_true", help="start from the scripts: shape, unwrap and paint. Slow")
    how = parser.add_mutually_exclusive_group()
    how.add_argument("--shape", action="store_true", help="with --sculpt: only draw a vehicle from four sides")
    how.add_argument("--repaint", action="store_true", help="with --sculpt: only a vehicle's paint, relief and wear, on the shape it has")
    how.add_argument("--draft", type=Path, help="with --sculpt: write the soldiers' sheets to this folder and stop")
    parser.add_argument("--size", type=int, help="side of the soldiers' sheets, 2048 or for crews 1024: 500 pixels a metre, finer than the closest zoom")
    parser.add_argument("--skip-portraits", action="store_true")
    args = parser.parse_args()
    args.names = set(args.names)
    if not args.sculpt and (args.shape or args.repaint or args.draft or args.size):
        parser.error("--shape, --repaint, --draft and --size need --sculpt")
    if args.skip_portraits and "squads" in args.names:
        parser.error("squads is a sheet of portraits")
    return args


def vehicles(names):
    """The vehicles among the names, families taken apart."""
    return [m.name for m in catalogue({n for n in names if n in machines.VEHICLES or n.endswith("machines") or n=="free_aid"})
            if m.name in machines.VEHICLES]


def sculpt(args):
    """Vehicles into Art/Vehicles, soldiers into Art/*.blend, each with its sheets."""
    armies = {tag:army for army,(_,tag) in people.ARMIES.items()}
    sheets = {}
    for name in sorted(args.names):
        tag,role = army_of(name)
        if name.endswith("people"):
            tag = name.removesuffix("people").rstrip("_").title()
            sheets.update(dict.fromkeys((armies[tag],who) for who in ("kit","crews","specials")))
        elif role in (*people.ROLES,"Crew"):
            sheets[armies[tag],"crews" if role=="Crew" else "specials" if role.startswith("Specialist") else "kit"] = None
    scripts = [machines.VEHICLES[name].script for name in vehicles(args.names)]+["camp"]*("camp" in args.names)
    if not any(scripts) and not sheets:
        raise SystemExit("Nothing to sculpt: name vehicles, soldiers or camp.")
    for script in filter(None,scripts):
        import_module(script).master()
    for army,who in sheets:
        import soldier
        soldier.make(army,args.size or (1024 if who=="crews" else 2048),args.draft or MODELS,who)


def army_of(name):
    """The prefix of a model's army, and its name without it."""
    prefix = next((suffix[1:] for suffix in FACTIONS[1:] if name.startswith(suffix[1:])),"")
    return prefix,name.removeprefix(prefix)


def catalogue(chosen):
    # Resolve individual names before the first export. Keep whole families
    # streaming so a full bake never holds the entire Python mesh library.
    if chosen is None:
        chosen = SOURCES.keys()
    pending = chosen - SOURCES.keys()
    groups = {key: generate() for key, generate in SOURCES.items() if key in chosen}
    # Keep debris lookups out of the fleets and avoid fracturing houses for unrelated names.
    def pool(name):
        if name=="falls" or name.endswith("Falls"):
            return "falls"
        if name=="flat_growth" or name.endswith(("_Flat","_Torn")):
            return "flat_growth"
        return next((i for i,n in enumerate(("Rival","Free","China")) if name.startswith((n,n.lower()+"_"))),None)
    first = "people" if any(n.endswith((*people.ROLES,"DistantPerson","Crew")) for n in pending-machines.VEHICLES.keys()) else "machines"
    for key in sorted(SOURCES, key=lambda k: (k not in chosen, not k.endswith(first))):
        # Mortars cover every army. Machines include China's vehicles.
        names = {n for n in pending if pool(n)==pool(key) or (key=="mortars" and "Mortar" in n) or
                 (key=="machines" and n.startswith("China"))}
        if not names:
            continue
        if key in chosen:
            # Overlapping selectors (works,Depot) must build the family only once.
            groups[key], models = tee(groups[key])
        else:
            models = SOURCES[key](names) if key=="falls" else SOURCES[key]()
        for model in models:
            if model.name not in names:
                continue
            names.remove(model.name)
            pending.remove(model.name)
            if key not in chosen:
                groups.setdefault(key, []).append(model)
            if not names:
                break
    if pending:
        raise SystemExit("Unknown names: " + ", ".join(sorted(pending)))

    return chain.from_iterable(groups[key] for key in SOURCES if key in groups)


def atlas_material(name,source,normal_path,strength=1.):
    """Use the same atlas relief in Cycles portraits and the Unity player."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes,mat.node_tree.links
    shader = nodes["Principled BSDF"]
    shader.inputs["Roughness"].default_value = .7
    color = nodes.new("ShaderNodeTexImage")
    color.location = (-600,300)
    if isinstance(source, Image.Image):
        # Pack the preview in the .blend without writing an atlas to Resources.
        with TemporaryDirectory() as folder:
            path = Path(folder)/f"{name}.png"
            source.save(path)
            color.image = bpy.data.images.load(str(path))
            color.image.pack()
    else:
        color.image = bpy.data.images.load(str(source))
    links.new(color.outputs["Color"],shader.inputs["Base Color"])
    links.new(color.outputs["Alpha"],shader.inputs["Alpha"])
    if normal_path.exists():
        relief = nodes.new("ShaderNodeTexImage")
        relief.location = (-900,-120)
        relief.image = bpy.data.images.load(str(normal_path))
        relief.image.colorspace_settings.name = "Non-Color"
        normal = nodes.new("ShaderNodeNormalMap")
        normal.location = (-550,-120)
        normal.inputs["Strength"].default_value = strength
        links.new(relief.outputs["Color"],normal.inputs["Color"])
        links.new(normal.outputs["Normal"],shader.inputs["Normal"])
    if name.startswith("Finish"):
        if not normal_path.is_file():
            raise ValueError(f"{name}: missing normal map")
        mask = nodes.new("ShaderNodeTexImage")
        mask.image = bpy.data.images.load(str(source.with_name(name+"_Mask.png")))
        mask.image.colorspace_settings.name = "Non-Color"
        split = nodes.new("ShaderNodeSeparateColor")
        links.new(mask.outputs[0],split.inputs[0])
        links.new(split.outputs[1],shader.inputs["Roughness"])
        links.new(split.outputs[2],shader.inputs["Metallic"])
    return mat


class Paints:
    """One Blender material per atlas shared by the whole family."""
    def __init__(self):
        self.cache = {}

    def __call__(self, atlas, suffix=""):
        name = getattr(atlas, "name", atlas)
        key = name+suffix
        if key not in self.cache:
            if key == KIT.name:
                self.cache[key] = atlas_material(key, EDITOR_MODELS/"kit.png", EDITOR_MODELS/"Wear.png", .6)
            else:
                source = machines.works_sheet(suffix) if name==machines.ATLAS.name and suffix else MODELS / f"{key}.png"
                self.cache[key] = atlas_material(key,source,MODELS / f"{name}_Normal.png")
        return self.cache[key]


def studio_light(scene,name,position,power,tint,angle=.249):
    lamp = bpy.data.lights.new(name, "SUN")
    lamp.energy = power
    lamp.color = tint
    lamp.angle = angle
    light = bpy.data.objects.new(name, lamp)
    scene.collection.objects.link(light)
    light.rotation_euler = Vector(position).to_track_quat("Z", "Y").to_euler()
    return light


def studio(scene):
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 10
    scene.cycles.max_bounces = 3
    # Rays cross many transparent cutouts before reaching the far leaves.
    scene.cycles.transparent_max_bounces = 64
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = hud.PORTRAIT_SIZE
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    # Set the sky on its node. A plain colour lights the cards in Blender 4.5
    # but not in 5.3, where the vehicles and buildings were drawn.
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (.05,.05,.05,1)
    studio_light(scene,"Sun",(-5,6,9),3.6,(1,.912,.771))
    studio_light(scene,"Fill",(3,-4,2),3,(.987,.94,.803))
    scene.camera = bpy.data.objects.new("Portrait", bpy.data.cameras.new("Portrait"))
    scene.collection.objects.link(scene.camera)
    scene.camera.data.type = "ORTHO"


@contextmanager
def soldier_light(scene):
    """The same sun with a stronger fill. A man standing upright catches less
    of the high sun than a roof or a hull on the card beside him."""
    fill,view = bpy.data.lights["Fill"],scene.view_settings
    before = fill.energy,view.exposure
    fill.energy,view.exposure = 6,.48
    try:
        yield
    finally:
        fill.energy,view.exposure = before


def muster_sheet(chosen):
    """The faces of all armies, each taken from its rifleman."""
    riflemen = {"people":"Line","rival_people":"RivalLine","free_people":"FreeLine","china_people":"ChinaLine"}
    drawn = [name for family,name in riflemen.items() if chosen is None or chosen & {family,name}]
    if not drawn:
        return None
    assert len(FACES)==hud.HEADS and len(riflemen)==len(FACTIONS)
    if len(drawn)==len(riflemen):
        return Image.new("RGBA",hud.MUSTER_SIZE)
    if not hud.MUSTER.exists():
        raise SystemExit(f"Missing {hud.MUSTER.name}. Bake {' '.join(riflemen)} before patching one army.")
    return hud.load(hud.MUSTER,hud.MUSTER_SIZE)


def render_still(scene, path):
    # A cancelled render can leave a partial file at Blender's output path.
    if path.exists():
        raise FileExistsError(path)
    render = scene.render
    original = render.filepath
    try:
        render.filepath = str(path)
        if "FINISHED" not in bpy.ops.render.render(write_still=True):
            raise SystemExit(f"Could not render {path.name}")
    finally:
        render.filepath = original
    return hud.cutout(path,(render.resolution_x,render.resolution_y))


def muster(scene, group, sheet):
    """Patch this army's head choices on the shared HUD sheet."""
    prefix,_ = army_of(group.name)
    first = FACTIONS.index(prefix and "_"+prefix)*len(FACES)
    body = next(o for o in group.objects if o.type=="MESH" and not o.hide_render)
    faces = body.data.shape_keys.key_blocks
    cam = scene.camera
    # From the sunlit side and close, so mask and eyes still read at 38 pixels.
    view = Vector((-.39,1,.16)).normalized()
    cam.rotation_euler = view.to_track_quat("Z","Y").to_euler()
    cam.data.ortho_scale = .44
    cam.location = Vector((0,.057,1.604)) + view*38
    render = scene.render
    original = render.resolution_x,render.resolution_y,scene.cycles.samples
    heads = []
    try:
        render.resolution_x = render.resolution_y = 180
        scene.cycles.samples = 16
        with TemporaryDirectory() as tmp:
            for n in range(len(FACES)):
                if n:
                    face = faces[f"Face{n}"]
                    original_value = face.value
                    face.value = 1
                try:
                    with render_still(scene,Path(tmp)/f"face{n}.png") as image:
                        heads.append(image.resize(hud.FACE_SIZE,Image.Resampling.LANCZOS))
                finally:
                    if n:
                        face.value = original_value
    finally:
        render.resolution_x,render.resolution_y,scene.cycles.samples = original
    for slot,head in enumerate(heads,first):
        sheet.paste(head,hud.face_box(slot))


@contextmanager
def portrait_files():
    # A later face or a failed HUD pack must leave the previous set intact.
    with TemporaryDirectory(dir=ROOT, prefix=".") as tmp:
        files = {}

        def stage(path):
            path.parent.mkdir(parents=True,exist_ok=True)
            files[path] = Path(tmp)/path.name
            return files[path]

        yield stage,Path(tmp)
        for path,ready in files.items():
            ready.replace(path)


def portrait_bounds(objects,q):
    """World centre and projected width and height of the visible meshes."""
    camera = q.inverted()
    points = [camera @ (pose @ v.co) for obj,pose in objects for v in obj.data.vertices]
    bounds = np.array(points)
    low,high = bounds.min(0),bounds.max(0)
    return q @ Vector((low+high)*.5),high[0]-low[0],high[1]-low[1]


def frame_portrait(scene,group,view):
    q = view.to_track_quat("Z", "Y")
    cam = scene.camera
    cam.rotation_euler = q.to_euler()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    models = (o.evaluated_get(depsgraph) for o in group.objects if o.type=="MESH" and not o.hide_render)
    center,w,h = portrait_bounds(((obj,obj.matrix_world) for obj in models),q)
    cam.location = center + view.normalized()*38
    cam.data.ortho_scale = max(w,h*scene.render.resolution_x/scene.render.resolution_y)*1.092
    name = group.name.removesuffix("Card")
    if name in (*hud.WALL_CARDS,"Bunker","MGNest"):
        _,_,width,height = hud.CARD_RECTS[name]
        cam.data.ortho_scale = max(cam.data.ortho_scale,h*width/(height-8))


def wall_portraits(scene,mat,stage,names):
    earthworks.paint_earthworks()
    for name in names:
        group = bpy.data.collections.new(name+"Card")
        scene.collection.children.link(group)
        obj = earthworks.card(name).object(mat,group)
        view = {"TankTraps":(1.16,1,.716),"Wire":(1.54,1,.69)}.get(name,(1.8,.71,.83))
        frame_portrait(scene,group,Vector(view))
        # Thin dark steel loses its highlights when the card shrinks. Each is lit until it is as bright as the trench beside it.
        exposure = scene.view_settings.exposure
        scene.view_settings.exposure += {"TankTraps":2.7,"Wire":2.7,"Barrier":.6,"Sandbags":.3,"Lookout":1.5,"Mines":1,"TankMines":1,"Net":.7}.get(name,0)
        render_still(scene,stage(hud.PORTRAIT_DIR/(name+".png"))).close()
        scene.view_settings.exposure = exposure
        mesh = obj.data
        bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.meshes.remove(mesh)
        bpy.data.collections.remove(group)
        yield name


def hover(group,mat,prefix,view,size,place):
    """The army's own aircraft beside its operator, its whole silhouette fitted
    into size. The compact FPV and the much wider X2D should both read."""
    crew = set(group.objects)
    machines.Vehicle(prefix+"ScoutDrone").assemble(mat,group)
    tilt = Matrix.Rotation(radians(19),4,"Z") @ Matrix.Rotation(radians(-21),4,"X")
    parts = [(obj,tilt @ obj.matrix_basis) for obj in group.objects if obj not in crew]
    center,w,h = portrait_bounds(parts,view.to_track_quat("Z","Y"))
    scale = min(size[0]/w,size[1]/h)
    fit = Matrix.Translation(Vector(place)-center*scale) @ Matrix.Scale(scale,4)
    for obj,pose in parts:
        obj.matrix_basis = fit @ pose


def shoulder_tube(group,mat,prefix):
    """The barrel his army's crew carries, on the back of the mortar man as the
    game hangs it: in the space of his chest, whose axes are the game's."""
    rig = next(o for o in group.objects if o.type=="ARMATURE")
    bpy.context.view_layer.update()
    chest = rig.matrix_world @ rig.pose.bones["Chest"].matrix @ rot(90).to_matrix().to_4x4().inverted()
    model = mortars.model(prefix,"Barrel")
    for part in model.parts:
        if part.verts:
            obj = part.object(mat(model.atlas,prefix and "_"+prefix),group)
            obj.matrix_world = chest @ obj.matrix_basis


# Standing with their weapons at the ready these two are riflemen at the size of
# a button. The gunner lies behind his gun, where its ammunition and its open legs
# show. The marksman holds the long rifle upright beside his hood. Clip, how he
# holds the weapon if not as usual (see rig.Bearing) and the shapes he wears.
POSES = {"Guard":("ProneAim",None,("BipodOut","Load1")),
         "Sniper":("Stand",(.40,66,50),()),
         "AirDefense":("Aim",None,("CapsOff",))}
SKYWARD = 25    # degrees his missile points up


def gunner(army):
    """The first man of a gun team, whom its card shows. InfantryKit leaves the
    Rebels' one the gun of a rifle squad."""
    return "Guard" if army=="rebels" else "GuardHeavy"


def posed(group,mat,army,role):
    """The man again, in the pose of his card."""
    clip,hold,worn = POSES[role]
    member = gunner(army) if role=="Guard" else role
    rig,rest,_ = squad_member(group,mat,army,member,group.name+"Posed")
    if role=="AirDefense":
        key_motion(rig,rest,"AntiArmor",still=(clip,0))
        shoulder_missile(rig,missiles.launchers()[army])
    else:
        key_motion(rig,rest,role,still=(clip,0),held=hold)
    shapes = rig.children[0].data.shape_keys.key_blocks
    for shape in worn:
        shapes[shape].value = 1


def still_pose(rig):
    bones,update = rig.pose.bones,bpy.context.view_layer.update
    update()
    # What he does now, without the clip that would put him back at each render.
    still = {b.name:b.matrix_basis.copy() for b in bones}
    rig.animation_data_clear()
    for b in bones:
        b.matrix_basis = still[b.name]
    update()

    def put(name,at,axes):
        bones[name].matrix = frame(at,axes)
        update()

    return bones,lambda name:bones[name].matrix.translation.copy(),put


def reach_for(bones,place,put,goals):
    """Keep the elbow bend and bone lengths as both hands take the new grip."""
    for side,goal in goals.items():
        arm,elbow,wrist = (place(name+side) for name in ("Arm","Forearm","Hand"))
        axes = [bones[name+side].matrix.to_3x3() for name in ("Arm","Forearm")]
        upper,lower = (elbow-arm).length,(wrist-elbow).length
        way = goal.translation-arm
        reach = min(way.length,upper+lower-.002)
        way.normalize()
        along = (upper*upper-lower*lower+reach*reach)/(2*reach)
        out = (elbow-arm)-way*way.dot(elbow-arm)
        bent = arm+way*along+out.normalized()*sqrt(max(0,upper*upper-along*along))
        hand = arm+way*reach
        put("Arm"+side,arm,(elbow-arm).rotation_difference(bent-arm).to_matrix() @ axes[0])
        put("Forearm"+side,bent,(wrist-elbow).rotation_difference(hand-bent).to_matrix() @ axes[1])
        put("Hand"+side,hand,goal.to_3x3())


def binoculars(group,mat,rig):
    """A scout looks through both barrels, with his rifle slung as for work."""
    bones,place,put = still_pose(rig)
    def axes(name):
        return bones[name].matrix @ rig.data.bones[name].matrix_local.to_3x3().inverted().to_4x4()

    at = axes("Head") @ Matrix.Translation((0,.135,.0815))
    glass = Part(rig.name+" binoculars")
    glass.block((0,0,-.068),(.112,.044,.059),"coal",cut=.008)
    glass.pipe((0,.020,-.045),(0,.020,-.083),.014,"alloy")
    goals = {}
    for side,s in people.SIDES:
        x = s*.032
        glass.pipe((x,0,0),(x,0,-.034),.021,"night")
        glass.pipe((x,0,-.028),(s*.045,0,-.113),.022,"field",tip=.034)
        glass.pipe((s*.045,0,-.104),(s*.045,0,-.149),.033,"coal")
        glass.pipe((s*.045,0,-.149),(s*.045,0,-.151),.026,"visor",cap="glass")
        wrist = Matrix.Translation((s*.095,.035,-.075)) @ Matrix.Rotation(radians(106),4,"X")
        goals[side] = at @ wrist @ rig.data.bones["Hand"+side].matrix_local.to_3x3().to_4x4()
    reach_for(bones,place,put,goals)
    work = sample("Work",0,"Line")
    chest,prop = (frame(work[j][0],work[j][1].to_matrix()) for j in ("Chest","Prop"))
    relative = chest.inverted() @ prop
    bones["Prop"].matrix = axes("Chest") @ relative @ rig.data.bones["Prop"].matrix_local.to_3x3().to_4x4()
    glass.object(mat,group).matrix_world = rig.matrix_world @ at


def shoulder_missile(rig,own):
    """From the anti-tank man's aim to a missile at his eye and shoulder, by its
    own points (see missiles.py). In play the animation does this."""
    bones,place,put = still_pose(rig)
    turn = lambda *angles:Euler([radians(a) for a in angles],"ZXY").to_matrix()

    prop = bones["Prop"].matrix.copy()
    aim = prop.to_3x3()
    rest = lambda name:rig.data.bones[name].matrix_local.to_3x3()
    upright = rest("Prop").transposed()
    hands = {side:prop.inverted() @ bones["Hand"+side].matrix for side in "LR"}
    # Head on a neck bent forward, pupil 77 mm behind the eyepiece.
    neck,head = turn(-14,0,-8),turn(*own.cheek)
    skull = neck @ Vector((0,.069,-.012))
    offset = skull+head @ Vector((.0315,.0815,-.1098))-Vector(own.eye)-Vector((0,0,.077))
    # The firing shoulder goes down until its sleeve is under the tube.
    for _ in range(3):
        span = aim.transposed() @ (place("Neck")-place("ArmR"))
        over = .086-missiles.SHOULDER[1]-offset.y-span.y
        if over<=.0005:
            break
        lean = Matrix.Rotation(atan2(over,-span.x),3,aim @ Vector((0,0,-1)))
        put("Spine",place("Spine"),lean @ bones["Spine"].matrix.to_3x3())
    base = place("Neck")
    tube = Matrix.Translation(base+aim @ offset) @ aim.to_4x4()
    put("Neck",base,aim @ neck @ upright @ rest("Neck"))
    put("Head",base+aim @ skull,aim @ head @ upright @ rest("Head"))
    fist = Vector(missiles.FIST)
    bend = Matrix.Translation(fist) @ turn(own.wrist,0,0).to_4x4() @ Matrix.Translation(-fist)
    goals = {"R":tube @ bend @ hands["R"],"L":tube @ Matrix.Translation(own.support) @ hands["L"]}
    reach_for(bones,place,put,goals)
    put("Prop",tube.translation,aim)
    # Lean from the waist so both boots stay on the ground.
    put("Spine",place("Spine"),Matrix.Rotation(radians(SKYWARD),3,"X") @ bones["Spine"].matrix.to_3x3())


def stance(role):
    """Where the camera stands. Each turns to it what tells him from a rifleman:
    the medic the arm with the band, the operator his screen, the mortar man the
    tube, the gunner the side of his gun, the marksman his barrel clear of the hood,
    the missile man his tube against the sky."""
    return Vector({"Guard":(1,.9,.28), "Sniper":(.7,1,.235), "Medic":(-.48,1,.235),
                   "Drone":(-.48,1,.235), "Mortar":(-.48,1,.235), "AirDefense":(.75,1,-.05)}.get(role,(.48,1,.235)))


def bust_frame(role,view):
    """The metres a bust shows and the spot it looks at. Most frame the eyes and
    the chest rather than the outstretched hands."""
    size,right,up = {"Drone":(.806,0,-.046),        # his controller stays in the picture
                     "Mortar":(.92,.070,.140),      # so does the tube above his head
                     "Sniper":(.90,.040,-.036),     # and the muzzle beside this one's
                     "Guard":(.98,.235,-.020),      # the gunner's whole gun, from box to muzzle and feet
                     "AirDefense":(.98,.04,.03)     # and the missile up to its muzzle
                     }.get(role,(.806,0,0))
    # The gunner's head and hands are close to the ground.
    spot = (.03,.50,.27) if role=="Guard" else (0,.056,1.476)
    return size, Vector(spot) + view.to_track_quat("Z","Y") @ Vector((right,up,0))


def soldier_portraits(scene,group,mat,sheet,stage):
    """The operator's aircraft hovers by his head. The rifleman poses a second
    time as the mortar man, who is one of them until he sets up his weapon."""
    prefix,role = army_of(group.name)
    man = {obj:obj.hide_render for obj in group.objects}
    if role in POSES:
        for obj in man:
            obj.hide_render = True
        posed(group,mat,next(army for army,(_,tag) in people.ARMIES.items() if tag==prefix),role)
    if role=="Drone":
        view = stance(role)
        _,chest = bust_frame(role,view)
        shoulder = chest + view.to_track_quat("Z","Y") @ Vector((-.240,.235,-.350))
        hover(group,mat,prefix,view,(.30,.20),shoulder)
    names = portrait(scene,group,sheet,stage=stage)
    if role=="Line":
        shoulder_tube(group,mat,prefix)
        group.name = prefix+"Mortar"
        names += portrait(scene,group,stage=stage)
        group.name = prefix+role
    for obj in set(group.objects)-set(man):
        bpy.data.objects.remove(obj,do_unlink=True)
    for obj,hidden in man.items():
        obj.hide_render = hidden
    return names


VEHICLE_VIEW = Vector((1.16,1,.716))


def portrait(scene, group, sheet=None, folder=hud.PORTRAIT_DIR, view=None, *, stage=None):
    # Airframes have no individual card. Drone and FreeDrone are the
    # operators and still need their own portraits and busts.
    if group.name.endswith(machines.AIRCRAFT):
        return ()
    if stage is None:
        with portrait_files() as (output,_):
            return portrait(scene,group,sheet,folder,view,stage=output)
    _,role = army_of(group.name)
    view = view or VEHICLE_VIEW
    if role in people.ROLES:
        view = stance(role)
    if role=="Mole":
        view = Vector((1.52, .844, .739))
    soldier = folder==hud.PORTRAIT_DIR and role in people.ROLES
    with soldier_light(scene) if soldier else nullcontext():
        frame_portrait(scene,group,view)
        cam = scene.camera
        if role not in hud.BUSTS:
            render_still(scene,stage(folder / f"{group.name}.png")).close()
        if not soldier:
            return (group.name,)
        cam.data.ortho_scale,chest = bust_frame(role,view)
        cam.location = chest + view.normalized()*38
        bust = "Bust"+group.name
        samples = scene.cycles.samples
        scene.cycles.samples = 32
        try:
            render_still(scene,stage(folder / f"{bust}.png")).close()
        finally:
            scene.cycles.samples = samples
        if role=="Line":
            muster(scene,group,sheet)
        return group.name,bust


def triangles(group):
    """Exported triangles per level: what the game draws far out, and what close up adds."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    count = {}
    for obj in group.objects:
        if obj.type != "MESH":
            continue
        mesh = obj.evaluated_get(depsgraph).to_mesh()
        level = next((k for k in ("Site", "Frame", "Detail", "Far", "LOD1", "LOD2", "Fallen") if obj.name.endswith("_"+k)), "base")
        count[level] = count.get(level, 0)+sum(len(p.vertices)-2 for p in mesh.polygons)
        obj.evaluated_get(depsgraph).to_mesh_clear()
    return f"{group.name}: " + " ".join(f"{k}={v}" for k, v in count.items()) + " triangles"


def display_model(group, offset):
    """After FBX export, show just the intact, high-resolution variant in Blender."""
    for i,obj in enumerate(group.objects):
        if not obj.parent:
            obj.location += offset
        part = obj.name.removeprefix(group.name+"_")
        if part=="Sails":
            obj.location += Vector((0,3.16,7.93))
        elif group.name=="WorksKit" and not obj.hide_render:
            # Only spread out the library display. Instanced FBX pivots stay on the origin.
            obj.location += Vector((2*(i%4)-3,2*(i//4)-2,0))
        if obj.type!="MESH":
            continue
        if obj.active_material.name in ("Grove","GroveSheet"):
            obj.hide_render = obj.name!=group.name
        elif obj.active_material.name=="Village":
            obj.hide_render = obj.name!=group.name and part not in {
                "Glass","Roof","Detail","Rooms0","Upper_Glass","Upper_Detail","Upper_Rooms0","Sails"}
        obj.hide_set(obj.hide_render)


def deploy_battery(group):
    """Raise the gun for its card, after the FBX went out in its flat bind pose."""
    name = group.name
    def part(key):
        return group.objects[name+"_"+key]

    def swing(key,angle,axis):
        pivot = part(key).location
        return Matrix.Translation(pivot) @ Matrix.Rotation(radians(angle),4,axis) @ Matrix.Translation(-pivot)

    card = machines.VEHICLES[name].card
    aim = swing("Cradle",card.pitch,"X")
    for obj in group.objects:
        if obj.name.startswith((name+"_Emitter",name+"_Cradle",name+"_Tube")):
            obj.matrix_world = aim @ obj.matrix_world
    if name+"_LiftRam_Detail" in group.objects:
        barrel,rod = part("LiftRam_Detail"),part("LiftRod_Detail")
        pin = aim @ rod.location
        direction = (rod.location-barrel.location).rotation_difference(pin-barrel.location)
        barrel.rotation_euler = rod.rotation_euler = direction.to_euler()
        rod.location = pin
    for key,(angle,axis) in card.turn.items():
        setattr(part(key).rotation_euler,axis,radians(angle))
    for key,way in card.shift.items():
        part(key).location += Vector(way)
    if name!="Badger":
        return
    right = swing("RoofDoorR",159,"Y")
    for tag,move in (("Gate",swing("Gate",117,"X")), ("RoofDoorL",swing("RoofDoorL",-161,"Y")),
                     ("RoofDoorC",right @ swing("RoofDoorC",180,"Y")), ("RoofDoorR",right)):
        obj = part(tag)
        obj.matrix_world = move @ obj.matrix_world
    for side in "LR":
        leg = part("MortarLeg"+side)
        collar = part("MortarCollar"+side)
        before = collar.location-leg.location
        after = aim @ collar.location-leg.location
        leg.data.transform(Matrix.Scale(after.length/before.length,4,before.normalized()))
        leg.rotation_euler = before.rotation_difference(after).to_euler()
        collar.matrix_world = aim @ collar.matrix_world


# Member, field clip, screen right, depth toward camera, heading.
FORMATIONS = {
    "Line": (("Line","Aim",-1.02,-.52,-40), ("Line","Walk",-.34,-.7,-3),
             ("Line","Stand",.39,-.68,13), ("Line","Aim",1.05,-.52,42),
             ("Line","Crouch",-.53,.38,19), ("Line","KneelAim",.37,.48,54)),
    "Medic": (("Medic","Walk",-.93,-.29,-38), ("Medic","Carry",.03,.31,26),
              ("Medic","Crouch",.87,-.22,78)),
    "Guard": (("Line","Stand",-1.01,-.39,14), ("Line","Signal",-.31,-.62,6),
              ("Line","Crouch",-.94,.47,13), ("Guard","Aim",.51,-.36,66),
              ("GuardHeavy","KneelAim",.04,.49,81)),
    "AntiArmor": (("Line","Stand",.83,-.35,12), ("GuardHeavy","KneelAim",.33,.56,55),
                  ("AntiArmor","Aim",-.56,.10,-57)),
    "Mortar": (("Line","Stand",-1.01,-.45,8), ("Line","Signal",-.29,-.34,6),
               ("Line","Work",-.82,.62,79)),
    "Sniper": (("Line","Crouch",-.8,-.44,36), ("Sniper","ProneAim",-.1,.42,69)),
    "Drone": (("Drone","Stand",-.79,-.15,35), ("Drone","Crouch",-.07,.39,49)),
    "Engineer": (("Line","Dig",-.91,-.18,-53), ("Line","Stand",.02,-.65,15),
                 ("Line","Build",.76,.28,73)),
    "Scout": (("Line","Stand",.1,-.64,42), ("Line","KneelAim",.94,.26,42),
              ("Line","Crouch",-.94,.17,-47)),
    "Specialist": (("Specialist","Walk",-.01,-1,21), ("Specialist","Sprint",1.14,-.63,25),
                   ("Specialist","Run",-1.12,-.44,-24), ("Specialist","KneelAim",-.69,.63,-39),
                   ("Specialist","CrouchWalk",.18,.92,32), ("Specialist","Run",-.57,-.86,3),
                   ("Specialist","Run",.54,-.83,17), ("Specialist","CrouchWalk",1.09,.46,48)),
    "AirDefense": (("AirDefense","Aim",-.32,.06,-60), ("Line","Crouch",.90,-.06,37)),
}


SQUAD_VIEW = Vector((0,1,.22))
# Whose pack has the long aerial, as Profile.RadioSlot has it in the game.
RADIO = {"Line":0,"Guard":1,"AntiArmor":0,"Mortar":2,"Specialist":0,"AirDefense":1}


def squad_member(group,mat,army,member,name,weapon=None):
    bpy.ops.object.select_all(action="DESELECT")
    model = people.trooper(member,army)
    model.name = name
    del model.lod1
    # FieldView.RaidWeapon keeps the team uniform when a gun comes from the line.
    if weapon:
        other = people.trooper(weapon,army)
        prop = next(i for i,p in enumerate(model.parts) if p.name.endswith("_Prop"))
        model.parts[prop] = next(p for p in other.parts if p.name.endswith("_Prop"))
    rig,rest = make_skin(model,group,mat(model.atlas))
    if weapon:
        skin = rig.children[0].data
        skin.materials.append(mat(other.atlas))
        first = sum(len(p.faces) for p in model.parts[:prop])
        for face in skin.polygons[first:first+len(model.parts[prop].faces)]:
            face.material_index = 1
    # Blender 5.3 starts new keys at full weight. A portrait wears only the
    # selected face and equipment, just as in the field.
    for key in rig.children[0].data.shape_keys.key_blocks:
        key.value = 0
    return rig,rest,model


def on_pack(group,mat,army,model,rig,air=False,spare=False):
    """Use the field model's stowed meshes and the same fit to the wearer's pack."""
    bpy.context.view_layer.update()
    if spare:
        own = missiles.launchers()[army]
        pieces = [people.store()[people.ARMIES[army][0]+" Missile magazine"]]
        _,at,turn = own.spots(pack_of(model))["SpareTube"]
        at -= turn @ own.seat
    else:
        parts = rockets.meshes(army,air)
        pieces = parts["Carried"] + parts.get("Round",[])
        own = rockets.shoulder_missile(army) if air else rockets.launchers()[army]
        tube = np.concatenate([rockets.scatter(p.points,[f for f,_ in p.faces]) for p in pieces])
        _,back,_ = next(as_worn(rig,model))
        at,turn,_ = rockets.lying(own,tube,back,range(0,360,15))
    part = Part(model.name+" stowed",atlas=people.SHEETS[army])
    for p in pieces:
        part.fit(p._replace(verts=(p.points @ turn.T+at).tolist()),(0,0,0),(1,1,1))
    obj = part.object(mat,group)
    obj.matrix_world = rig.matrix_world @ rig.pose.bones["Chest"].matrix @ rig.data.bones["Chest"].matrix_local.inverted()


@contextmanager
def airframe_light(scene):
    # Two stops more light from the vehicle lamps and a white sky reflected in the dark cabins.
    sun,fill = bpy.data.lights["Sun"],bpy.data.lights["Fill"]
    sky = scene.world.node_tree.nodes["Background"].inputs["Color"]
    before = sun.energy,fill.energy,sky.default_value[:]
    sun.energy *= 4
    fill.energy *= 4
    sky.default_value = (1,1,1,1)
    try:
        yield
    finally:
        sun.energy,fill.energy,sky.default_value = before


def helicopter(scene,mat,name):
    # An all-model bake already has the intact airframe in the library.
    group = scene.collection.children.get(name)
    if group:
        group.hide_render = False
        return group
    group = bpy.data.collections.new(name+"Card")
    scene.collection.children.link(group)
    machines.Vehicle(name).assemble(mat,group)
    for obj in group.objects:
        obj.hide_render = obj.name.endswith(("_Breach","_Debris"))
    return group


def team(group,mat,army,role,suffix):
    name = role+suffix
    pose,role = role,hud.KIT_TEAMS.get(role,role)
    squad_gun = "GuardLight" if army=="rebels" else "Guard"
    for i,(member,clip,x,y,yaw) in enumerate(FORMATIONS[role]):
        weapon = None
        if pose=="GuardSingle" and i==4:
            member = "Line"
        elif role=="Line" and (i==5 or pose=="LinePair" and i==3):
            member = squad_gun
        elif member=="Guard":
            member = gunner(army)
        elif role=="Specialist":
            if (army,i) in (("russia",3),("rebels",7)):
                member = "SpecialistHeavy"
            elif i==3:
                weapon = "Sniper"
            elif i==4:
                weapon = squad_gun
        rig,rest,model = squad_member(group,mat,army,member,name+str(i),weapon)
        phase = .30 if role=="Engineer" else (.12+i*.14)%1
        key_motion(rig,rest,weapon.removesuffix("Light") if weapon else model.role,still=(clip,phase))
        shapes = rig.children[0].data.shape_keys.key_blocks
        if member=="AirDefense":
            shoulder_missile(rig,missiles.launchers()[army])
            shapes["CapsOff"].value = 1
        rig.location = (-x,y,0)
        rig.rotation_euler.z = radians(yaw)
        if i:
            shapes[f"Face{i}"].value = 1
            if army=="rebels" and f"Dress{i}" in shapes:
                shapes[f"Dress{i}"].value = 1
        if i==RADIO.get(role) and "Pack2" in shapes:
            shapes["Pack2"].value = 1
        elif clip=="Carry":
            # He leaves the pack behind to take a man on his shoulders.
            shapes["Load1"].value = 1
        if role=="Scout" and i==0:
            binoculars(group,mat,rig)
        elif role=="Specialist" and i in (2,5,6):
            on_pack(group,mat,army,model,rig,air=i==6)
        elif role=="AirDefense" and i==1:
            on_pack(group,mat,army,model,rig,spare=True)
    if role=="Drone":
        hover(group,mat,suffix.removeprefix("_"),SQUAD_VIEW,(1.62,.94),(-.97,.8,1.49))
    elif role=="Mortar":
        model = mortars.model(suffix.lstrip("_"))
        for part in model.parts:
            if not part.verts:
                continue
            part.name += suffix
            obj = part.object(mat,group)
            obj.location = (-.29,.53,0)
            obj.rotation_euler = (0,0,radians(62))
            obj.scale = (1.65,)*3


def squads(scene,mat,folder):
    w,h = hud.SQUAD_SIZE
    assert (FORMATIONS.keys() | hud.AIRCRAFT.keys() | hud.KIT_TEAMS.keys())==set(hud.SQUAD_ROLES), "Recruit cards and poses disagree"
    for group in scene.collection.children:
        group.hide_render = True
    # A broad bounce at eye level reaches under the helmet rims on the dark recruit panel.
    bounce = studio_light(scene,"Bounce",(2,6,0),.9,(1,.98,.95),radians(60))
    scene.render.resolution_x,scene.render.resolution_y = w*3,h*3
    sheet = Image.new("RGBA",(len(hud.SQUAD_ROLES)*w,len(FACTIONS)*h))
    for row,suffix in enumerate(FACTIONS):
        army = next(key for key,(_,tag) in people.ARMIES.items() if tag==suffix.lstrip("_"))
        for column,role in enumerate(hud.SQUAD_ROLES):
            name = role+suffix
            aircraft = role in hud.AIRCRAFT
            if aircraft:
                group = helicopter(scene,mat,hud.AIRCRAFT[role][row])
                view = VEHICLE_VIEW
            else:
                group = bpy.data.collections.new(name)
                scene.collection.children.link(group)
                team(group,mat,army,role,suffix)
                view = SQUAD_VIEW
            bpy.context.view_layer.update()
            frame_portrait(scene,group,view)
            bounce.hide_render = aircraft
            with airframe_light(scene) if aircraft else soldier_light(scene):
                image = render_still(scene,folder/("Team"+name+".png"))
            bounds = image.getbbox()
            if not bounds or min(bounds[:2])==0 or bounds[2]==image.width or bounds[3]==image.height:
                raise ValueError(f"{name}: empty or clipped team portrait")
            # A shared boot line, with room for the filter on every edge.
            image = image.crop(bounds)
            image.thumbnail((w-12,h-14),Image.Resampling.LANCZOS)
            sheet.paste(image,(column*w+(w-image.width)//2,(row+1)*h-8-image.height))
            group.hide_render = True
    return sheet


def bake():
    args = selection()
    chosen = None if "all" in args.names else args.names
    if args.sculpt:
        if not chosen:
            raise SystemExit("--sculpt takes hours for everything. Name what changed.")
        sculpt(args)
        if args.shape or args.draft:
            return
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    mat = Paints()
    studio(scene)
    batch = nullcontext((None,None)) if args.skip_portraits else portrait_files()
    models = catalogue(None if chosen is None else chosen-{"squads"})
    sheet = None if args.skip_portraits else muster_sheet(chosen)
    if chosen is None:
        paint.paint_kit(EDITOR_MODELS)
    if chosen is None or "mortars" in chosen or any(n.endswith(("MortarTube","MortarBarrel","MortarPlate")) for n in chosen):
        machines.paint_fleet()
    groups,lost,rendered,free_rendered = [],[],[],[]
    sheets = {}
    with batch as (stage,folder):
        for m in models:
            group = export_character(m,mat) if getattr(m,"articulated",False) else m.export(mat)
            district.scenery_survey(m)
            # Only the editable buildings and vehicles use full livery sheets.
            # Mortars have their national swatches in the exported UVs.
            if m.name.startswith(("Rival","Free")) and m.atlas in (machines.ATLAS,machines.FLEET):
                for obj in group.objects:
                    if obj.type=="MESH":
                        obj.active_material=mat(m.atlas,"_Rival" if m.name.startswith("Rival") else "_Free")
            groups.append(group)
            if m.name in machines.VEHICLES:
                lost.append(m.name)
            _,role = army_of(m.name)
            if stage and m.name in machines.BATTERIES:
                deploy_battery(group)
                rendered.extend(portrait(scene,group,view=Vector((1.8,1 if m.row.card.front else -1,.95)),stage=stage))
            elif stage and role in (*hud.SOLDIERS,*hud.BUSTS):
                names = soldier_portraits(scene,group,mat,sheet,stage)
                if role in hud.SOLDIERS:
                    (free_rendered if m.name in hud.FREE_EDITOR else rendered).extend(names)
            elif stage and m.name in hud.FREE_EDITOR:
                free_rendered.extend(portrait(scene,group,stage=stage))
            elif stage and m.name not in hud.WALL_CARDS and (m.name in hud.PORTRAITS or m.name in hud.NATIONAL_PORTRAITS):
                rendered.extend(portrait(scene,group,stage=stage))
            group.hide_render = True
            print(triangles(group), flush=True)
        if stage:
            cards = hud.WALL_CARDS if chosen is None or chosen & {"works","WorksKit"} else chosen.intersection(hud.WALL_CARDS)
            if cards:
                rendered.extend(wall_portraits(scene,mat,stage,cards))
        if chosen is None:
            save_library(scene,groups)
        for names,flags in ((rendered,[]),(free_rendered,["--free-towns"])):
            if names:
                hud.main([*flags,"--portraits",*names],rendered=folder,sheets=sheets)
        if sheet is not None:
            sheets[hud.MUSTER] = sheet
            hud.main(["--muster"],sheets=sheets)
        if stage and (chosen is None or "squads" in chosen):
            sheets[hud.SQUADS] = squads(scene,mat,folder)
            hud.main(["--squads"],sheets=sheets)
    for path,image in sheets.items():
        hud.save(image,path)
    print(f"Exported {sum(group.name not in AUTHORING_ONLY for group in groups)} models under {ROOT/'Assets'}.")
    # These start from an empty scene, after portraits and the editable library.
    import far_houses
    far_houses.build([group.name for group in groups])
    if lost:
        import wrecks
        # Each starts from an empty scene and patches the vehicle just exported.
        for name in filter(wrecks.breaks,lost):
            wrecks.export(name)


def save_library(scene, groups):
    columns,pitch = 8,20
    # Store full-size, fully editable source objects together in a packed .blend.
    rows = -(-len(groups)//columns)
    for i, group in enumerate(groups):
        group.hide_render = False
        display_model(group,Vector(((i%columns-(columns-1)/2)*(pitch-1), (i//columns-(rows-1)/2)*pitch, 0)))
    for path in sorted((ROOT / "Art").glob("*.py")):
        text = bpy.data.texts.load(str(path), internal=True)
        text.use_fake_user = True
    scene.camera.data.ortho_scale = 1.1*np.hypot(columns*(pitch-1),rows*pitch)
    scene.camera.location = Vector((145,190,220))*max(1,scene.camera.data.ortho_scale/320)
    scene.camera.rotation_euler = scene.camera.location.to_track_quat("Z", "Y").to_euler()
    # Start on the whole collection in textured solid mode. Hide the armature
    # overlays in the opening view so the surfaces and poses are visible.
    for area in bpy.context.screen.areas:
        if area.type=="VIEW_3D":
            view = area.spaces.active
            view.shading.color_type = "TEXTURE"
            view.overlay.show_bones = False
            view.overlay.show_extras = False
            view.region_3d.view_rotation = scene.camera.rotation_euler.to_quaternion()
            view.region_3d.view_distance = scene.camera.data.ortho_scale*.78
            view.region_3d.view_perspective = "ORTHO"
    for marker in next(iter(bpy.data.actions)).pose_markers:
        scene.timeline_markers.new(marker.name,frame=marker.frame)
    scene.frame_set(0)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.object.select_all(action="DESELECT")
    # Appending a vehicle also brings its preview materials. Pack only the
    # shared atlas images used by the finished collection.
    bpy.data.orphans_purge(do_recursive=True)
    if "FINISHED" not in bpy.ops.file.pack_all():
        raise SystemExit("Could not pack the model library")
    path = ROOT / "Builds" / "Siltline.blend"
    path.parent.mkdir(exist_ok=True)
    if "FINISHED" not in bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True):
        raise SystemExit(f"Could not save {path.name}")


if __name__ == "__main__":
    bake()
