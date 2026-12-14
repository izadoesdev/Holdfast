"""Personal shape selections on each of the two infantry skins.

Index zero is the role portrait. Each channel adds at most one active
shape, with no extra armature, draw, material or animation track.
"""
from contextlib import contextmanager

import numpy as np
from mathutils import Vector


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


def omit(part,first,load):
    """Fold a complete item including any attachments already on it."""
    island(part,first,"Load",[i for i in range(SIZES["Load"]) if i!=load])


def island(part,first,channel,wearers):
    if len(part.verts)==first:
        return
    if not hasattr(part,"options"):
        part.options = []
    part.options.append((slice(first,len(part.verts)),channel,tuple(wearers)))


def lining(bone,part,p):
    # Make unused islands small inside the body, never degenerate triangles.
    # Sleeves/legs fold onto their own centreline *before* bind rotation,
    # so even at full flex the hidden surface follows the same joint weights.
    if bone=="Head":
        center = Vector((0,.046,1.612))
    elif bone=="Chest":
        center = Vector((0,0,1.245))
    else:
        center = Vector((part.pivot.x,0,p.z))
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
            head = vertices
        elif name in ("Chest","Hips"):
            # Keep the pack, hands and the fit of the collar independent.
            width[vertices] = x*np.clip((.22+y)*9,0,1)
            if hasattr(part,"soft_pack"):
                pack = slice(offset+part.soft_pack.start,offset+part.soft_pack.stop)
                width[pack] = 0
        elif name.startswith("Arm"):
            width[vertices] = (x-.59*part.pivot.x)*np.clip((z-1.03)*4,0,1)
        elif name.startswith("Leg"):
            width[vertices] = (x-part.pivot.x)*np.clip((z-.26)*3,0,1)
        for span,kind,wearers in getattr(part,"options",()):
            indices = slice(offset+span.start,offset+span.stop)
            panels[kind].append((indices,wearers))
            if kind not in ("Dress","Load"):
                width[indices] = 0
        offset += len(part.verts)

    def select(points,kind,index):
        for span,wearers in panels[kind]:
            # Keep the base cut of retained equipment. Restoring the raw
            # vertices would unfold every Pack option on a retained bag.
            if index not in wearers:
                points[span] = folded[span]
            elif 0 not in wearers:
                points[span] = full[span]

    base = full.copy()
    for kind in panels:
        select(base,kind,0)
    mesh.data.vertices.foreach_set("co",base.ravel())
    mesh.data.update()
    mesh.shape_key_add(name="Basis",from_mix=False)
    for kind,count in SIZES.items():
        for index in range(1,count):
            points = base.copy()
            select(points,kind,index)
            if kind=="Face":
                jaw,nose,crown = FACES[index]
                x,y,z = points[head].T
                x *= 1+(jaw-1)*np.clip((1.633-z)*10,0,1)
                y += nose*np.clip((y-.128)*40,0,1)*np.clip(1-abs(z-1.586)*26,0,1)
                z += (crown-1)*np.maximum(0,z-1.658)
            elif kind=="Dress":
                points[:,0] += width*(CUTS[index]-1)
            elif kind=="Pack" and pack is not None:
                # Vary the cut of a canvas pack around its lower anchor.
                # Leave rigid role cases and anything in front of the
                # shoulder blades alone, including straps and the collar.
                w,h = PACKS[index]
                x,y,z = points[pack].T
                back = np.clip((-y-.095)*10,0,1)
                x *= 1+back*(w-1)
                z += back*(z-1.085)*(h-1)
            assert not np.array_equal(base,points),(mesh.name,kind,index)
            shape = mesh.shape_key_add(name=f"{kind}{index}",from_mix=False)
            shape.data.foreach_set("co",points.ravel())
