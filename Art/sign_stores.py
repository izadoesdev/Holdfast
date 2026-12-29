"""Loose stores, in the same +Y-forward space as the unit signs."""
import re

import bpy
import numpy as np

import arms
import kit
import mtlb
import specials
from armour import Plate
from mesh import ROOT
from soldier import Clay, nets


def piece(library,name):
    with bpy.data.libraries.load(str(ROOT/"Art"/(library+".blend")),link=True) as (_,load):
        load.objects = [name]
    obj, = load.objects
    assert obj is not None, (library,name)
    mesh = obj.data
    mesh.calc_loop_triangles()
    xyz = np.array([v.co for v in mesh.vertices],np.float32)
    return xyz[[tuple(t.vertices) for t in mesh.loop_triangles]]


def equipment(tri,sculpt,material):
    # Ask the same sculpt which visible faces belong to the pouch or cord.
    clay = Clay(tri.mean(1)[:,(0,2,1)]*(1,1,-1),plain=True)
    sculpt(clay)
    front = clay.m==clay.id(material)
    assert front.any() and not front.all(), material
    return {"body":tri[~front],"Magazine":tri[front]}


def triangles(vertices,faces):
    # Convex caps and quads in the vehicle and soldier tools use game axes.
    ids = [(f[0],f[i],f[i+1]) for f in faces for i in range(1,len(f)-1)]
    return np.asarray(vertices,np.float32)[:,(0,2,1)][ids] * (1,-1,1)


def autocannon():
    # The MT-LB's exposed feed models the case and nose as two tapered pipes.
    parts = {}
    class Feed(Plate):
        def pipe(self,a,b,r,tile,tip=None,**kwargs):
            if tip is None or tile in parts:
                return
            part = Plate(tile,a,None)
            part.pipe(a,b,r,tile,tip,**kwargs)
            parts[tile] = triangles(part.verts,part.faces)
    mtlb.ammunition(Feed("Feed",(0,0,0),None),1)
    return {"body":parts["steel"],"Magazine":parts["alloy"]}


def tank():
    # The T-62 only ejects a case. Fit the shared cartridge sculpt to its envelope.
    source = (ROOT/"Assets/Scripts/Simulation/VehicleLibrary.cs").read_text()
    case = re.search(r'"FreeTank"\s*=>\s*\([^\n]*?\)\s*,\s*([.\d]+)f\s*,\s*([.\d]+)f\s*\)',source)
    assert case, "Missing FreeTank case dimensions"
    length,diameter = map(float,case.groups())
    nose,sleeve,radius,metal = arms.SEVEN
    def field(p):
        return arms.cartridge(Clay(p),0,0,0,nose,sleeve,radius,metal).d
    margin = 2*radius
    v,f = nets(field,(-margin,)*3,(margin,margin,nose+sleeve+margin),radius/12)
    tip = v[f,2].mean(1)<nose
    v *= (diameter/(2*radius),diameter/(2*radius),length/sleeve)
    return {"body":triangles(v,f[~tip]),"Magazine":triangles(v,f[tip])}


def stores():
    yield "TankRound",tank()
    yield "AutocannonRound",autocannon()
    yield "SmokeGrenade",equipment(piece("Soldiers","US Smoke"),kit.smoke,"gear")
    # Face the special team's pack outwards to show its coil.
    pack = equipment(piece("Teams_us","USteam Pack"),specials.charge_pack,"cord")
    yield "Charge",{key:tri[:,:,(1,0,2)]*(-1,1,1) for key,tri in pack.items()}


def air_defence():
    # Use the artists' source pieces even before a new infantry sheet has been baked.
    import missiles
    from people import ARMIES

    def sculpt(item):
        def field(points):
            c = Clay(points,plain=True)
            item.sculpt(c)
            return c.d
        return triangles(*nets(field,item.lo,item.hi,item.step*1.5))

    for army in ARMIES:
        grip,tube,_ = missiles.pieces(army)
        yield ARMIES[army][1]+"AirDefense",{"body":sculpt(grip),"Magazine":sculpt(tube)}
