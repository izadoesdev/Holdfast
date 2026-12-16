"""Build the model library, Unity FBXs, team paint and in-game portraits in one pass."""
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

import bpy
import numpy as np
from mathutils import Vector
from PIL import Image

from mesh import MODELS, RESOURCES, ROOT, paint
from rig import export_character, key_motion, make_skin
from wardrobe import FACES
import district
import landmarks
import machines
import people
import streets
import valley
import works
import free_people
import free_light
import free_fleet
import free_freight
import free_works
import free_cars
import free_air, free_municipal, free_rail, free_reserve, free_river, free_rural


def free_aid():
    for family in (free_cars,free_municipal,free_rural,free_reserve,free_river,free_rail,free_air):
        for model in family.models():
            if model.name!="FreeFieldBus":
                yield model

def free_machines():
    for family in (free_light, free_freight, free_fleet, free_works):
        yield from family.models()
    yield free_cars.field_bus()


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
    if "--only" not in sys.argv:
        return None
    return set(sys.argv[sys.argv.index("--only")+1].split(","))


def catalogue(chosen):
    for key, generate in SOURCES.items():
        if chosen and chosen.issubset(SOURCES) and key not in chosen:
            continue
        for model in generate():
            if chosen is None or key in chosen or model.name in chosen:
                yield model


def materials(refresh=True):
    source = MODELS / "kit.png"
    if refresh or not source.exists() or not (RESOURCES / "Wear.png").exists():
        paint.paint_kit(MODELS)

    return atlas_material("Field colors",source,RESOURCES / "Wear.png",.6)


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
    def __init__(self, kit):
        self.cache = {"Field colors": kit}

    def __call__(self, atlas, suffix=""):
        name = getattr(atlas, "name", atlas)
        key = name+suffix
        if key not in self.cache:
            self.cache[key] = atlas_material(key,MODELS / f"{key}.png",MODELS / f"{name}_Normal.png")
        return self.cache[key]


def studio(scene):
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 10
    scene.cycles.max_bounces = 3
    # Rays cross many transparent cutouts before reaching the far leaves.
    scene.cycles.transparent_max_bounces = 64
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 384
    scene.render.resolution_y = 384
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.color = (.73, .85, 1.037)
    for position, power, tint in (((-5, 6, 9), 3.6, (1, .912, .771)),
                                  ((3, -4, 2), 3, (.987, .94, .803))):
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


def muster(scene, group):
    """Render the same head choices as the two skins. Patch just this role
    on a selective bake. Only the combined HUD sheet goes into the player."""
    role = group.name.removeprefix("Free")
    path = ROOT/"Art"/("Muster.png" if role==group.name else "FreeMuster.png")
    # Drone operators wear the scout uniform and share their head portraits.
    if role=="Drone":
        return
    faces_by_role = [role for role in people.LIVERY if role!="Drone"]
    rows = (len(faces_by_role)*len(FACES)+15)//16
    sheet = Image.open(path).convert("RGBA") if path.exists() else Image.new("RGBA",(2048,rows*128))
    if sheet.height < rows*128:
        # A new role adds a row. Keep every face already on the sheet where it is.
        grown = Image.new("RGBA",(2048,rows*128))
        grown.paste(sheet,(0,0))
        sheet = grown
    first = faces_by_role.index(role)*len(FACES)
    body = next(o for o in group.objects if o.type=="MESH" and not o.hide_render)
    faces = body.data.shape_keys.key_blocks
    cam = scene.camera
    view = Vector((.39,1,.16)).normalized()
    cam.rotation_euler = view.to_track_quat("Z","Y").to_euler()
    cam.data.ortho_scale = .546
    cam.location = Vector((0,.057,1.598)) + view*38
    render = scene.render
    original = render.resolution_x,render.resolution_y,render.filepath,scene.cycles.samples
    try:
        render.resolution_x = render.resolution_y = 180
        scene.cycles.samples = 16
        with TemporaryDirectory() as tmp:
            render.filepath = str(Path(tmp)/"face.png")
            for n in range(len(FACES)):
                if n:
                    faces[f"Face{n}"].value = 1
                bpy.ops.render.render(write_still=True)
                slot = first+n
                with Image.open(render.filepath) as image:
                    sheet.paste(image.resize((120,120),Image.Resampling.LANCZOS),
                                (4+slot%16*128,4+slot//16*128))
                if n:
                    faces[f"Face{n}"].value = 0
        sheet.save(path)
    finally:
        render.resolution_x,render.resolution_y,render.filepath,scene.cycles.samples = original


def portrait(scene, group, folder=RESOURCES / "Portraits", view=None):
    folder.mkdir(parents=True, exist_ok=True)
    view = view or Vector((1.16, 1, .716))
    if group.name.removeprefix("Free") in people.LIVERY:
        view = Vector((.48, 1, .235))
    if group.name.removeprefix("Free") == "Mole":
        view = Vector((1.52, .844, .739))
    q = view.to_track_quat("Z", "Y")
    cam = scene.camera
    cam.rotation_euler = q.to_euler()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    models = [o.evaluated_get(depsgraph) for o in group.objects if o.type=="MESH" and not o.hide_render]
    points = [q.inverted() @ (obj.matrix_world @ v.co) for obj in models for v in obj.data.vertices]
    bounds = np.array(points)
    center = (bounds.min(0)+bounds.max(0))*.5
    cam.location = q @ Vector(center) + view.normalized()*38
    cam.data.ortho_scale = max(np.ptp(bounds, axis=0)[:2])*1.092
    scene.render.filepath = str(folder / f"{group.name}.png")
    bpy.ops.render.render(write_still=True)
    if folder==RESOURCES / "Portraits" and any(o.type=="ARMATURE" for o in group.objects):
        # Frame the eyes and the chest patch rather than the outstretched hands.
        cam.data.ortho_scale = .806
        cam.location = Vector((0,.056,1.476)) + view.normalized()*38
        scene.render.filepath = str(folder / f"Bust{group.name}.png")
        samples = scene.cycles.samples
        scene.cycles.samples = 32
        bpy.ops.render.render(write_still=True)
        scene.cycles.samples = samples
        if group.name.removeprefix("Free") in people.LIVERY:
            muster(scene,group)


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


def free_collection(scene, mat):
    """Pack the whole art collection without putting display models in the player."""
    import free_civic, free_crews, free_industry, free_props
    families = (free_people, free_light, free_freight, free_fleet, free_works,
                free_crews, free_cars, free_municipal, free_rural, free_reserve,
                free_river, free_rail, free_air, free_civic, free_industry, free_props)
    groups = []
    for family in families:
        label = family.__name__.removeprefix("free_")
        row = bpy.data.collections.new(label.title())
        scene.collection.children.link(row)
        for model in family.models():
            group = bpy.data.collections.new(model.name)
            assert group.name==model.name, model.name
            row.children.link(group)
            paint = mat(model.atlas, "_Free" if model.atlas.name in ("Uniform","VehicleWorks") else "")
            if getattr(model,"articulated",False):
                bpy.ops.object.select_all(action="DESELECT")
                rig,rest = make_skin(model,group,paint)
                key_motion(rig,rest,model.name.removeprefix("Free"),stand_only=True)
            else:
                for part in model.parts:
                    part.object(paint,group)
            for obj in group.objects:
                obj.hide_render = obj.name.endswith(("_Site","_Frame","_Debris","_Breach","_LOD1"))
            bpy.context.view_layer.update()
            if "--skip-portraits" not in sys.argv:
                view = Vector((.39,1,.32)) if family in (free_crews,free_props) else None
                portrait(scene,group,ROOT/"Builds"/"FreeTowns"/label,view)
            group.hide_render = True
            groups.append(group)
            print(triangles(group),flush=True)
    return groups


def bake():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    chosen = selection()
    collection = "--free-towns" in sys.argv
    mat = Paints(materials(refresh=not collection and chosen is None))
    studio(scene)
    if collection:
        groups = free_collection(scene,mat)
        save_collection(scene,groups,"FreeTowns",14,28)
        return
    groups = []
    for m in catalogue(chosen):
        if isinstance(m, machines.FieldModel):
            m.refresh_paint = chosen is None or bool(chosen & {"machines","works","rival_machines","free_machines"})
        group = export_character(m,mat) if getattr(m,"articulated",False) else m.export(mat)
        # Export the common material slot for Unity. Show the faction's own
        # paint in the editable Blender collection.
        if m.name.startswith(("Rival","Free")) and m.atlas.name in ("Uniform","VehicleWorks"):
            for obj in group.objects:
                if obj.type=="MESH":
                    obj.active_material=mat(m.atlas,"_Rival" if m.name.startswith("Rival") else "_Free")
        groups.append(group)
        if (m.name.startswith("Free") or m.name in {*people.LIVERY,"Tank","IFV","AFV","Bradley","Marten","Bowser","Highland","Bunkhouse","Ambulance","Workshop","Mole","Warden",
                      "Command","Clinic","Depot","Cut","Relay","Hauler","Barracks","MotorPool","Watchtower","Bunker","MGNest","Sandbags","Wire","TankTraps","Stores","Frame"}) and "--skip-portraits" not in sys.argv:
            portrait(scene, group)
        group.hide_render = True
        print(triangles(group), flush=True)
    if chosen is not None:
        print(f"Exported {len(groups)} models to {MODELS}; Siltline.blend unchanged.")
        return

    save_collection(scene,groups,"Siltline",8,20)


def save_collection(scene,groups,name,columns,pitch):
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
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "Art" / f"{name}.blend"), compress=True)
    print(f"Packed {len(groups)} textured models in {name}.blend.")


if __name__ == "__main__":
    bake()
