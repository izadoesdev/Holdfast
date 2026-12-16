"""Personal shape selections on each of the two infantry skins.

Index zero is the role portrait. Each channel adds at most one active
shape, with no extra armature, draw, material or animation track.
"""
from contextlib import contextmanager

import numpy as np
from mathutils import Vector
from mesh import blender


# Jaw width, nose projection, crown height. Keep the eyes, lids and brows
# together, and the base of the jaw inside the collar.
FACES = ((1,0,1), (1.09,.003,1.02), (.92,-.004,.95), (1.04,.005,1.07),
         (.96,0,1.05), (.91,.002,.99), (1.11,-.003,.97), (1.02,.004,1.03),
         (.95,0,1), (1.07,-.001,.95), (.93,.003,1.06), (1.03,-.002,1))
CUTS = (1,.913,1.114,.966,1.053,.939)
PACKS = ((1,1),(.85,.78),(.94,.91),(1.06,1.07),(1.145,1.058),(.9,1.12))
SIZES = {"Face":len(FACES), "Dress":len(CUTS), "Pack":len(PACKS), "Load":4, "Special":6}


@contextmanager
def option(part,channel,wearers):
    """Mark a whole island, including its own UVs and edge normals."""
    first = len(part.verts)
    yield
    island(part,first,channel,wearers)


@contextmanager
def alternatives(part,channel):
    """Every wearer needs exactly one of these complete pieces on each skin."""
    first = len(part.verts)
    yield
    choices = sorted(i for span,kind,wearers in part.options
                     if span.start>=first and kind==channel for i in wearers)
    assert choices==list(range(SIZES[channel])), (part.name,channel,choices)


def omit(part,first,load):
    """Fold a complete item including any attachments already on it."""
    island(part,first,"Load",[i for i in range(SIZES["Load"]) if i!=load])


def island(part,first,channel,wearers):
    if len(part.verts)==first:
        return
    if not hasattr(part,"options"):
        part.options = []
    part.options.append((slice(first,len(part.verts)),channel,tuple(wearers)))


@contextmanager
def mounted(part,anchor):
    """A complete fitting travels with one stitch on the fabric."""
    first = len(part.verts)
    yield
    if not hasattr(part,"mounts"):
        part.mounts = []
    part.mounts.append((slice(first,len(part.verts)),blender(anchor)))


def attachment_points(part,points):
    if not hasattr(part,"mounts"):
        return points
    anchors = points.copy()
    for span,anchor in part.mounts:
        anchors[span] = anchor
    return anchors


def pack_travel(part,points):
    # Canvas follows each vertex. A buckle, patch or tool follows its
    # attachment as a unit. Fade to zero at the shoulder end of the straps.
    anchors = np.zeros_like(points)
    anchors[part.soft_pack] = points[part.soft_pack]
    x,y,z = attachment_points(part,anchors).T
    back = np.clip((-y-.095)*10,0,1)
    return x*back,(z-1.085)*back


def lining(bone,part,p):
    # Make unused islands small inside the body, never degenerate triangles.
    # Sleeves/legs fold onto their own centreline *before* bind rotation,
    # so even at full flex the hidden surface follows the same joint weights.
    if bone=="Head":
        center = Vector((0,.046,1.612))
    elif bone=="Chest":
        center = Vector((0,0,1.245))
    else:
        # Pull the top of an unworn cap down inside the shoulder.
        height = min(p.z,part.pivot.y) if bone.startswith("Arm") else p.z
        center = Vector((part.pivot.x,0,height))
    return center.lerp(p,.084)


def dress(mesh,model,lining_points):
    """Author the selections in Blender bind space, on the original rig."""
    full = np.empty((len(mesh.data.vertices),3),dtype="f")
    mesh.data.vertices.foreach_get("co",full.ravel())
    folded = np.asarray(lining_points,dtype="f")
    panels = {kind:[] for kind in SIZES}
    offset = 0
    pack = None
    width = np.zeros(len(full),dtype="f")
    for part in model.parts:
        name = "Hips" if part is model else part.name.split("_",1)[1]
        vertices = slice(offset,offset+len(part.verts))
        x,y,z = full[vertices].T
        if name=="Head":
            anatomy = slice(offset,offset+part.anatomy_end)
        elif name in ("Chest","Hips"):
            # Keep the pack, hands and the fit of the collar independent.
            width[vertices] = x*np.clip((.22+y)*9,0,1)
            if hasattr(part,"bag"):
                width[vertices][part.bag] = 0
            if hasattr(part,"soft_pack"):
                pack = vertices
                lateral,vertical = pack_travel(part,full[vertices])
        elif name.startswith("Arm"):
            width[vertices] = (x-.59*part.pivot.x)*np.clip((z-1.03)*4,0,1)
        elif name.startswith(("Leg","Shin","Foot")):
            # The cuff and gaiter span the same joints as the trousers.
            x,_,z = attachment_points(part,full[vertices]).T
            width[vertices] = (x-part.pivot.x)*np.clip((z-.26)*3,0,1)
        for span,kind,wearers in getattr(part,"options",()):
            indices = slice(offset+span.start,offset+span.stop)
            panels[kind].append((indices,wearers))
        offset += len(part.verts)

    def fold(points,kind=None,index=0):
        # Fold after fitting. A hidden option stays in the lining even when
        # nested inside a retained item, such as stowage on a pack.
        for channel,items in panels.items():
            choice = index if channel==kind else 0
            for span,wearers in items:
                if choice not in wearers:
                    points[span] = folded[span]
        return points

    base = fold(full.copy())
    mesh.data.vertices.foreach_set("co",base.ravel())
    mesh.data.update()
    mesh.shape_key_add(name="Basis",from_mix=False)
    for kind,count in SIZES.items():
        for index in range(1,count):
            points = full.copy()
            if kind=="Face":
                jaw,nose,crown = FACES[index]
                x,y,z = points[anatomy].T
                x *= 1+(jaw-1)*np.clip((1.633-z)*10,0,1)
                y += nose*np.clip((y-.128)*40,0,1)*np.clip(1-abs(z-1.586)*26,0,1)
                z += (crown-1)*np.maximum(0,z-1.658)
            elif kind=="Pack" and pack is not None:
                w,h = PACKS[index]
                points[pack,0] += lateral*(w-1)
                points[pack,2] += vertical*(h-1)
            fold(points,kind,index)
            if kind=="Dress":
                # Load, Pack and Special can independently reveal fittings.
                points[:,0] += width*(CUTS[index]-1)
            assert not np.array_equal(base,points),(mesh.name,kind,index)
            shape = mesh.shape_key_add(name=f"{kind}{index}",from_mix=False)
            shape.data.foreach_set("co",points.ravel())
