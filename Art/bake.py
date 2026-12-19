"""Build the model library, Unity FBXs, team paint and in-game portraits in one pass."""
import argparse
import re
from contextlib import contextmanager, nullcontext
from itertools import chain, tee
from math import radians, sqrt
from pathlib import Path
from tempfile import TemporaryDirectory

import bpy
import numpy as np
from mathutils import Vector
from PIL import Image

from mesh import AUTHORING_ONLY, KIT, MODELS, RESOURCES, ROOT, paint
from rig import export_character, key_motion, make_skin
from uniform import UNIFORM, paint_uniform
from wardrobe import FACES
import district
import hud
import landmarks
import machines
import people
import streets
import valley
import works
import free_people
import free_works
import free_cars
import free_municipal
import free_rail


def free_aid():
    for model in machines.aid():
        if model.name!="FreeShunter":
            model.portrait_folder = hud.FREE_PREVIEWS/machines.AID[model.name]
        yield model


def free_machines():
    yield from machines.district()
    yield from free_works.models()


def rival_people():
    for role in people.LIVERY:
        model = people.trooper(role, rival=True)
        model.name = "Rival"+role
        yield model


# Each generator owns one family of models. `--only people,machines` (family names) or
# `--only Line,Warden` (model names) rebuilds just those FBX files and portraits and
# leaves the packed Siltline.blend alone; a full bake rewrites everything.
SOURCES = {"people": people.models, "machines": machines.models, "works": works.models,
           "valley": valley.models, "district": district.models, "landmarks": landmarks.models,
           "streets": streets.models, "rival_people": rival_people,
           "rival_machines": lambda: machines.models(rival=True),
           "free_people": free_people.models, "free_machines": free_machines, "free_aid": free_aid}


def selection():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    target = parser.add_mutually_exclusive_group()
    target.add_argument("--batteries", action="store_true", help="Render the four deployed fire support portraits only")
    target.add_argument("--squads", action="store_true", help="Render the recruitment teams for all three factions")
    target.add_argument("--free-towns", action="store_true", help="Pack the separate Free Towns collection")
    target.add_argument("--only", action="append", metavar="NAME[,NAME...]",
                        help="Model names or families: " + ", ".join(SOURCES))
    parser.add_argument("--skip-portraits", action="store_true")
    args = parser.parse_args()
    if (args.batteries or args.squads) and args.skip_portraits:
        parser.error("--batteries and --squads require portraits")
    if args.only is not None:
        args.only = {name.strip() for group in args.only for name in group.split(",")}
        if "" in args.only:
            parser.error("--only requires non-empty names")
    return args


def catalogue(chosen):
    # Resolve individual names before the first export. Keep whole families
    # streaming so a full bake never holds the entire Python mesh library.
    if chosen is None:
        chosen = SOURCES.keys()
    pending = chosen - SOURCES.keys()
    groups = {key: generate() for key, generate in SOURCES.items() if key in chosen}
    # Look up roster roles first for infantry, otherwise try the fleets
    # together. Only an actual generator result can satisfy a name.
    first = "people" if any(n.removeprefix("Rival").removeprefix("Free") in people.LIVERY for n in pending) else "machines"
    for key in sorted(SOURCES, key=lambda k: (k not in chosen, k.removeprefix("rival_").removeprefix("free_") != first)):
        names = {n for n in pending if n.startswith("Rival")==key.startswith("rival_")
                 and n.startswith("Free")==key.startswith("free_")}
        if not names:
            continue
        if key in chosen:
            # Overlapping selectors (works,Depot) must build the family only once.
            groups[key], models = tee(groups[key])
        else:
            models = SOURCES[key]()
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
        raise SystemExit("Unknown --only names: " + ", ".join(sorted(pending)))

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
                self.cache[key] = atlas_material(key, MODELS/"kit.png", RESOURCES/"Wear.png", .6)
            else:
                self.cache[key] = atlas_material(key,MODELS / f"{key}.png",MODELS / f"{name}_Normal.png")
        return self.cache[key]


def studio(scene, *, squads=False):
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
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.color = (.73, .85, 1.037)
    for position, power, tint in (((-5, 6, 9), 3.6, (1, .912, .771)),
                                  ((3, -4, 2), 6 if squads else 3, (.987, .94, .803))):
        lamp = bpy.data.lights.new("Soft sun", "SUN")
        lamp.energy = power
        lamp.color = tint
        lamp.angle = .249
        light = bpy.data.objects.new(lamp.name, lamp)
        scene.collection.objects.link(light)
        light.rotation_euler = Vector(position).to_track_quat("Z", "Y").to_euler()
    scene.camera = bpy.data.objects.new("Portrait", bpy.data.cameras.new("Portrait"))
    scene.collection.objects.link(scene.camera)
    scene.camera.data.type = "ORTHO"


def muster_sheet(chosen, free=False):
    roles = {"Free"+role if free else role for role in hud.MUSTER_ROLES
             if not free or role in hud.FREE_INFANTRY}
    family = "free_people" if free else "people"
    path = hud.FREE_MUSTER if free else hud.MUSTER
    selected = roles if chosen is None or family in chosen else roles & chosen
    if not selected:
        return None
    assert len(FACES)==hud.FACES_PER_ROLE and set(hud.MUSTER_ROLES)==set(people.LIVERY)-{"Drone"}
    if selected == roles:
        return Image.new("RGBA",hud.MUSTER_SIZE)
    if not path.exists():
        raise SystemExit(f"Missing {path.name}. Bake --only {family} before patching individual portraits.")
    return hud.load(path,hud.MUSTER_SIZE)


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
    """Patch this role's head choices on the shared HUD sheet."""
    first = hud.MUSTER_ROLES.index(group.name.removeprefix("Free"))*len(FACES)
    body = next(o for o in group.objects if o.type=="MESH" and not o.hide_render)
    faces = body.data.shape_keys.key_blocks
    cam = scene.camera
    view = Vector((.39,1,.16)).normalized()
    cam.rotation_euler = view.to_track_quat("Z","Y").to_euler()
    cam.data.ortho_scale = .546
    cam.location = Vector((0,.057,1.598)) + view*38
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


def frame_portrait(scene,group,view):
    q = view.to_track_quat("Z", "Y")
    cam = scene.camera
    cam.rotation_euler = q.to_euler()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    models = [o.evaluated_get(depsgraph) for o in group.objects if o.type=="MESH" and not o.hide_render]
    points = [q.inverted() @ (obj.matrix_world @ v.co) for obj in models for v in obj.data.vertices]
    bounds = np.array(points)
    center = (bounds.min(0)+bounds.max(0))*.5
    cam.location = q @ Vector(center) + view.normalized()*38
    w,h = np.ptp(bounds,axis=0)[:2]
    cam.data.ortho_scale = max(w,h*scene.render.resolution_x/scene.render.resolution_y)*1.092


def portrait(scene, group, sheet=None, folder=hud.PORTRAIT_DIR, view=None, *, stage=None):
    if stage is None:
        with portrait_files() as (output,_):
            return portrait(scene,group,sheet,folder,view,stage=output)
    role = group.name.removeprefix("Free")
    view = view or Vector((1.16, 1, .716))
    if role in people.LIVERY:
        view = Vector((.48, 1, .235))
    if role == "Mole":
        view = Vector((1.52, .844, .739))
    frame_portrait(scene,group,view)
    cam = scene.camera
    render_still(scene,stage(folder / f"{group.name}.png")).close()
    if folder!=hud.PORTRAIT_DIR or role not in people.LIVERY:
        return (group.name,)
    # Frame the eyes and the chest patch rather than the outstretched hands.
    cam.data.ortho_scale = .806
    cam.location = Vector((0,.056,1.476)) + view.normalized()*38
    bust = "Bust"+group.name
    samples = scene.cycles.samples
    scene.cycles.samples = 32
    try:
        render_still(scene,stage(folder / f"{bust}.png")).close()
    finally:
        scene.cycles.samples = samples
    if role in hud.MUSTER_ROLES:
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
        level = next((k for k in ("Site", "Frame", "Detail", "LOD1", "LOD2") if obj.name.endswith("_"+k)), "base")
        count[level] = count.get(level, 0)+sum(len(p.vertices)-2 for p in mesh.polygons)
        obj.evaluated_get(depsgraph).to_mesh_clear()
    return f"{group.name}: " + " ".join(f"{k}={v}" for k, v in count.items()) + " triangles"


def display_model(group, offset):
    """After FBX export, show just the intact, high-resolution variant in Blender."""
    for obj in group.objects:
        if not obj.parent:
            obj.location += offset
        part = obj.name.removeprefix(group.name+"_")
        if part=="Sails":
            obj.location += Vector((0,3.16,7.93))
        if obj.type!="MESH":
            continue
        if obj.active_material.name=="Grove":
            obj.hide_render = obj.name!=group.name
        elif obj.active_material.name=="Village":
            obj.hide_render = obj.name!=group.name and part not in {
                "Glass","Roof","Detail","Rooms0","Upper_Glass","Upper_Detail","Upper_Rooms0","Sails"}
        obj.hide_set(obj.hide_render)


def free_collection(scene, mat, stage):
    """Pack the whole art collection without putting display models in the player."""
    import free_civic, free_crews, free_industry, free_props, free_reserve, free_rural
    families = (free_people, machines, free_works,
                free_crews, free_cars, free_municipal, free_rural, free_reserve,
                free_rail, free_civic, free_industry, free_props)
    groups = []
    for family in families:
        label = family.__name__.removeprefix("free_")
        row = bpy.data.collections.new(label.title())
        scene.collection.children.link(row)
        for model in (machines.district() if family is machines else family.models()):
            if model.name in machines.AID:
                model = machines.Vehicle(model.name,model.atlas)
            group = bpy.data.collections.new(model.name)
            assert group.name==model.name, model.name
            row.children.link(group)
            paint = mat(model.atlas, "_Free" if model.atlas.name in ("Uniform","VehicleWorks") else "")
            if getattr(model,"articulated",False):
                bpy.ops.object.select_all(action="DESELECT")
                rig,rest = make_skin(model,group,paint)
                key_motion(rig,rest,model.name.removeprefix("Free"),still=("Stand",0))
            else:
                model.assemble(paint,group)
            for obj in group.objects:
                obj.hide_render = obj.name.endswith(("_Site","_Frame","_Debris","_Breach","_LOD1"))
            bpy.context.view_layer.update()
            if stage:
                view = Vector((.39,1,.32)) if family in (free_crews,free_props) else None
                portrait(scene,group,folder=hud.FREE_PREVIEWS/label,view=view,stage=stage)
            group.hide_render = True
            groups.append(group)
            print(triangles(group),flush=True)
    return groups


def batteries(scene, mat, stage):
    """Frame the field chassis with the weapon raised, without exporting a second FBX."""
    code = (ROOT/"Assets"/"Scripts"/"Simulation"/"Mortars.cs").read_text()
    poses = dict(re.findall(r"Role\.(\w+)\s*=>\s*\(([.\d,f ]+)\)", code))
    for chassis, suffix, roles in (("IFV", "", ("Badger",)), ("RivalHauler", "_Rival", ("Sokol","Katyusha")),
                                   ("FreeHauler", "_Free", ("Branik",))):
        vehicle = machines.Vehicle(chassis)
        group = bpy.data.collections.new(chassis)
        scene.collection.children.link(group)
        paint = mat(vehicle.atlas, suffix)
        vehicle.assemble(paint, group)
        for obj in group.objects:
            obj.hide_render = obj.name.endswith(("_Breach","_Debris","_LOD1","_Emitter","_Cradle","_Bow_Detail")) or any(
                part in obj.name for part in ("_Turret","_Canopy","_Freight"))
        for role in roles:
            group.name = role
            pose = (float(n.strip().removesuffix("f")) for n in poses[role].split(","))
            mount = machines.weapon_portrait(role, *pose).object(paint, group)
            bpy.context.view_layer.update()
            portrait(scene, group, view=Vector((1.8,1,.85)), stage=stage)
            mount.hide_render = True
        group.hide_render = True


# Member, field clip, screen right, depth toward camera, heading.
FORMATIONS = {
    "Line": (("Line","Aim",-1.02,-.52,-40), ("Line","Walk",-.34,-.7,-3),
             ("Line","Stand",.39,-.68,13), ("Line","Aim",1.05,-.52,42),
             ("Line","Crouch",-.53,.38,19), ("Line","KneelAim",.37,.48,54)),
    "Medic": (("Medic","Walk",-1,-.29,10), ("Medic","Carry",.03,.31,26),
              ("Medic","Crouch",1.06,-.22,-145)),
    "Guard": (("Line","Stand",-1.01,-.39,14), ("Line","Signal",-.31,-.62,6),
              ("Line","Crouch",-.94,.47,13), ("Guard","Aim",.51,-.36,66),
              ("Guard","KneelAim",.04,.49,81)),
    "AntiArmor": (("Line","Stand",-.82,-.35,6), ("Guard","KneelAim",-.43,.49,-58),
                  ("AntiArmor","Aim",.46,.19,76)),
    "Mortar": (("Mortar","Stand",-1.01,-.45,8), ("Mortar","Signal",-.29,-.34,6),
               ("Mortar","Work",-.82,.62,79)),
    "Sniper": (("Line","Crouch",-.8,-.44,36), ("Sniper","ProneAim",-.1,.42,69)),
    "Drone": (("Drone","Stand",-.79,-.15,35), ("Drone","Crouch",-.07,.39,49)),
}


def quadcopter():
    # FieldEffects.Drone draws the aircraft procedurally, so it has no FBX.
    code = (ROOT/"Assets"/"Scripts"/"Simulation"/"VehicleLibrary.cs").read_text()
    d = {k:float(v) for k,v in re.findall(r"Drone(\w+)=([.\d]+)f",code)}
    m = machines.FieldModel("Quad",machines.ATLAS)
    span = d["UnfoldedWidth"]/2-d["MotorRadius"]
    reach = sqrt((d["MotorDiagonal"]/2)**2-span**2)
    nose = -d["FoldedLength"]/2
    m.rounded((0,0,0),(d["FoldedWidth"],.068,-2*nose),"alloy",.016,top="steel")
    m.bulb((0,-.037,nose),(.031,.032,.03),"coal")
    m.pipe((0,-.037,nose-.026),(0,-.037,nose-.037),.017,"silver",cap="glass")
    m.block((0,.015,nose),(.062,.018,.006),"lamp")
    for x in (-span,span):
        for z in (-reach,reach):
            m.bar((0,0,z*.37),(x,0,z),.028,.026,"steel")
            m.pipe((x,-.02,z),(x,.042,z),d["MotorRadius"],"coal",cap="silver")
            m.block((x,.04,z),(d["RotorDiameter"],.008,.02),"steel",.005,
                    rot=machines.rotation(0,29 if x*z>0 else -29))
    return m


def squads(scene,mat,folder):
    w,h = hud.SQUAD_SIZE
    scene.render.resolution_x,scene.render.resolution_y = w*3,h*3
    scene.view_settings.exposure = .48
    sheet = Image.new("RGBA",hud.SQUAD_SHEET)
    for row,suffix in enumerate(("","_Rival","_Free")):
        for column,role in enumerate(hud.SQUAD_ROLES):
            name = role+suffix
            group = bpy.data.collections.new(name)
            scene.collection.children.link(group)
            for i,(member,clip,x,y,yaw) in enumerate(FORMATIONS[role]):
                workwear = free_people.Workwear(member) if suffix=="_Free" and member in hud.FREE_INFANTRY else None
                model = people.trooper(member,rival=suffix=="_Rival",workwear=workwear)
                model.name = name+str(i)
                del model.lod1
                bpy.ops.object.select_all(action="DESELECT")
                rig,rest = make_skin(model,group,mat(UNIFORM,suffix))
                key_motion(rig,rest,member,still=(clip,.12+i*.14))
                rig.location = (-x,y,0)
                rig.rotation_euler.z = radians(yaw)
                shapes = rig.children[0].data.shape_keys.key_blocks
                if i:
                    shapes[f"Face{i}"].value = 1
                if role=="Mortar":
                    # The tube and plate are on the ground. Keep the ammunition pack.
                    shapes["Pack2" if i==1 else "Load1"].value = 1
            if role in ("Drone","Mortar"):
                mortar = role=="Mortar"
                model = works.mortar() if mortar else quadcopter()
                for part in model.parts:
                    part.name += suffix
                    obj = part.object(mat(model.atlas,suffix),group)
                    obj.location = (-.29,.53,0) if mortar else (-.9,.8,1.49)
                    obj.rotation_euler = (0,0,radians(62)) if mortar else (radians(-21),0,radians(19))
                    obj.scale = (1.65 if mortar else 3.25,)*3
            bpy.context.view_layer.update()
            frame_portrait(scene,group,Vector((0,1,.22)))
            image = render_still(scene,folder/(name+".png"))
            sheet.paste(image.resize((w,h),Image.Resampling.LANCZOS),(column*w,row*h))
            group.hide_render = True
    return sheet


def bake():
    args = selection()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    mat = Paints()
    studio(scene,squads=args.squads)
    batch = nullcontext((None,None)) if args.skip_portraits else portrait_files()
    if args.squads:
        with batch as (_,folder):
            sheets = {hud.SQUADS:squads(scene,mat,folder)}
        hud.main(["--squads"],sheets=sheets)
        for path,image in sheets.items():
            hud.save(image,path)
        return
    if args.batteries:
        with batch as (stage,folder):
            batteries(scene,mat,stage)
            hud.main(["--portraits",*hud.BATTERIES],rendered=folder)
        return
    if args.free_towns:
        with batch as (stage,_):
            groups = free_collection(scene,mat,stage)
            save_library(scene,groups,"FreeTowns",14,28)
        return
    chosen = args.only
    models = catalogue(chosen)
    sheet = None if args.skip_portraits else muster_sheet(chosen)
    free_sheet = None if args.skip_portraits else muster_sheet(chosen,free=True)
    if chosen is None:
        # Runtime fallback materials still use these sheets, even without a kit FBX.
        paint.paint_kit(MODELS)
        machines.paint_fleet()
    groups = []
    rendered = []
    free_rendered = []
    sheets = {}
    with batch as (stage,folder):
        for m in models:
            # Like the cached fleet, village and grove painters, refresh once per
            # selected atlas. The unrigged distance model also needs this sheet.
            if m.atlas is UNIFORM and UNIFORM.name not in mat.cache:
                paint_uniform()
                mat(UNIFORM)
            group = export_character(m,mat) if getattr(m,"articulated",False) else m.export(mat)
            district.scenery_survey(m)
            # Export the common material slot for Unity. Show the faction's own
            # paint in the editable Blender collection.
            if m.name.startswith(("Rival","Free")) and m.atlas.name in ("Uniform","VehicleWorks"):
                for obj in group.objects:
                    if obj.type=="MESH":
                        obj.active_material=mat(m.atlas,"_Rival" if m.name.startswith("Rival") else "_Free")
            groups.append(group)
            if stage and m.name in hud.PORTRAITS:
                rendered.extend(portrait(scene,group,sheet,stage=stage))
            elif stage and m.name in hud.FREE_EDITOR:
                free_rendered.extend(portrait(scene,group,free_sheet,stage=stage))
            elif stage and hasattr(m,"portrait_folder"):
                portrait(scene,group,folder=m.portrait_folder,stage=stage)
            group.hide_render = True
            print(triangles(group), flush=True)
        if chosen is None:
            save_library(scene,groups)
        if sheet is not None:
            sheets[hud.MUSTER] = sheet
        if free_sheet is not None:
            sheets[hud.FREE_MUSTER] = free_sheet
        for names,faces,flags in ((rendered,sheet,[]),(free_rendered,free_sheet,["--free-towns"])):
            if not names:
                continue
            regions = [*flags,"--portraits",*names]
            if faces is not None:
                regions.append("--muster")
            hud.main(regions,rendered=folder,sheets=sheets)
    for path,image in sheets.items():
        hud.save(image,path)
    suffix = "; Siltline.blend unchanged" if chosen is not None else ""
    exported = sum(group.name not in AUTHORING_ONLY for group in groups)
    print(f"Exported {exported} models under {ROOT/'Assets'}{suffix}.")


def save_library(scene, groups, name="Siltline", columns=8, pitch=20):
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
    path = ROOT / "Art" / f"{name}.blend"
    if "FINISHED" not in bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True):
        raise SystemExit(f"Could not save {path.name}")


if __name__ == "__main__":
    bake()
