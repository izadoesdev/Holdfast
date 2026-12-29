"""Timber cladding and settled snow on the same bearing shells used in summer."""
from copy import deepcopy
from math import cos, pi, sin

from mathutils import Vector
from mathutils.geometry import normal
import numpy as np

from mesh import rotation
from paint import image, noise, rgb


def snow_strip(sheet,atlas):
    # Like the foot of the plaster wall, this fits between two swatches' UV insets.
    n = sheet.width//atlas.columns
    i,j = atlas.tiles["cream"]
    rng = np.random.default_rng(430)
    drift = noise(rng,n,24,7,3)*6+rng.normal(0,2,(24,n))
    sheet.paste(image(rgb("e1e9ef")+drift[:,:,None]),(i*n,j*n-12))


def cover(part,face,depth):
    # Follow the surviving course, including the jagged corner of a broken roof.
    centre = sum(face,Vector())/4
    rings = []
    for lift,shrink in ((-.018,1),(depth*.74,1),(depth,.975)):
        rim = []
        for v in face:
            p = centre.lerp(v,shrink)
            p.y += lift*(1+.12*sin(2*p.x+p.z)+.08*cos(3*p.z-p.x))
            rim.append(p)
        rings.append(rim[::-1])
    part.sweep(rings,"snow")


def mill(part):
    # Peeled ends project from the log rack on either side of the sliding doors.
    for side in (-1,1):
        x = 3.68*side
        for z in (-6.43,-6.92):
            part.block((x,.06,z),(.87,.18,.17),"timber")
            for edge in (-1,1):
                part.block((x+edge*.36,.46,z),(.08,1.04,.08),"steel")
        for j in range(3):
            for i in range(2):
                u = x+(i-.5)*.32
                y = .31+j*.305
                z = -7.12+.09*sin(i+j*7+side)
                part.pipe((u,y,-6.36),(u,y,z),.157,"bark",cap="wood",n=12)
                part.pipe((u,y,z),(u,y,z-.012),.132,"wood",cap="straw",n=12)
                if j==2:
                    part.rounded((u,y+.15,(z-6.36)/2),(.29,.106,-z-6.36),"snow",.05)
    # The blade comes down with its gable when the roof is torn off.
    part = next(p for p in part.parts if p.name.endswith("_Roof"))
    part.pipe((0,4.43,-6.30),(0,4.43,-6.44),.59,"steel",cap="alloy",n=32)
    for j in range(32):
        angle = j*360/32
        a = angle*pi/180
        part.block((.61*cos(a),4.43+.61*sin(a),-6.41),(.167,.077,.047),"alloy",rot=rotation(z=angle+36))
    part.pipe((0,4.43,-6.43),(0,4.43,-6.51),.12,"rust",n=12)


def halt(part):
    # Hang the platform clock from the signal box's existing pressed steel visor.
    part.block((0,2.69,-3.83),(6.44,.14,.112),"log")
    part.pipe((0,2.398,-3.82),(0,2.398,-3.954),.29,"steel",cap="cream",n=32)
    for i in range(12):
        a = i*pi/6
        part.block((.24*sin(a),2.398+.24*cos(a),-3.963),(.018,.051,.022),"night",rot=rotation(z=-i*30))
    for x,y in ((-.155,.115),(.108,.068)):
        part.bar((0,2.398,-3.98),(x,2.398+y,-3.98),.032,.026,"night")


def planters(part):
    # Replace each connected planting before copying the detail into the collapse pieces.
    for (v,f,u),(end,last,stop),x,y,z,width in reversed(part.planters):
        del part.verts[v:end]
        del part.uvs[u:stop]
        del part.faces[f:last]
        part.faces[f:] = [tuple(i-(end-v) for i in face) for face in part.faces[f:]]
        part.smooth = [i if i<f else i-(last-f) for i in part.smooth if not f<=i<last]
        part.rounded((x,y+.046,z),(width+.06,.132,.302),"snow",.056)


def winter(original):
    atlas = original.atlas
    model = deepcopy(original,{id(atlas):atlas})
    name = original.name
    timber = "timber" if name!="Lodge" else "red"
    tiles = {v:k for k,v in atlas.tiles.items()}
    for part in model.parts:
        part.name = "Rime"+part.name
        if hasattr(part,"planters"):
            planters(part)
        roof = part.name.endswith(("_Roof","_RoofDamaged"))
        shell = part is model or part.name.endswith(("_Upper","_Ground","_ShellDamaged","_Fallen"))
        if not roof and not shell:
            continue
        offset = 0
        for face in part.faces[:]:
            start = offset
            offset += len(face)
            u,v = part.uvs[start]
            cell = int(u*atlas.columns),int((1-v)*atlas.rows)
            tile = tiles.get(cell)
            points = [Vector(part.verts[i]) for i in face]
            n = normal(points)
            if (shell or roof and tile=="plaster") and abs(n.y)<.02 and tile in ("brick","plaster","cargo","timber"):
                x,y = atlas.tiles[timber]
                part.uvs[start:offset] = [(a+(x-cell[0])/atlas.columns,b-(y-cell[1])/atlas.rows)
                                          for a,b in part.uvs[start:offset]]
            if len(points)!=4 or n.y<.8:
                continue
            a,b,c,d = points
            short,long = sorted(((a-b).length,(b-c).length))
            if roof and tile in ("roof","clay","zinc","alloy") and short>.49 and long>1 and min(p.y for p in points)>2:
                cover(part,points,.14)
            elif shell and tile in ("roof","alloy","crete") and short>.17 and long>.79 and min(p.y for p in points)>1:
                if min(p.z for p in points)<-2.99 and max(p.z for p in points)<-2.5:
                    cover(part,points,.066)
    if name=="Hangar":
        mill(model)
    elif name=="SignalBox":
        halt(model)
    assert model.masonry()==original.masonry() and model.stands==original.stands
    del model.shell
    return model
