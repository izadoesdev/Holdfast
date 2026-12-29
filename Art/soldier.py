"""Detailed soldiers: the sculpted and simulated source behind every game skin.

Cloth is draped by Blender's cloth solver over a mannequin in the rig's bind
pose, then carried back to the straight authoring pose people.py uses. Heads,
hands and boots are sculpted as distance fields. Everything here is metres,
Y up, -Z forward, like the rest of the art.
"""
import hashlib
import inspect
import time
from functools import lru_cache
from concurrent.futures import ThreadPoolExecutor
from math import cos, radians, sin
from os import environ, getpid
from pathlib import Path
from threading import local

import bmesh
import bpy
import numpy as np

from paint import encoded, linear
from uniform import FABRICS, INFANTRY, PRINT, REPEAT, SHEETS, tone

# Bend of each limb in bind space, and where one bone hands over to the next:
# the joint, half the length of the change, the bend below and above it, and
# the middle of the change where that is not the joint itself. These are
# rig.bind_pose and rig.blend for whole arrays of points.
PITCH = {"Leg":17,"Shin":-17,"Arm":-21,"Forearm":36}
LIMBS = {
    "Arm": dict(x=.223, joints=((.837,.046,36,36),(1.107,.107,36,-21),(1.422,.001,-21,-21))),
    "Leg": dict(x=.098, joints=((.095,.073,0,-17,.173),(.52,.122,-17,17),(.95,.121,17,0))),
}


def ease(x):
    x = np.clip(x,0,1)
    return x*x*(3-2*x)


def noise(points,scale,seed=0,octaves=3,gain=.5):
    """Smooth value noise, -1 to 1, on an array of points of any dimension."""
    p = np.asarray(points,float)*scale
    total,weight,out = 0,1,np.zeros(p.shape[:-1])
    dims = p.shape[-1]
    corners = np.array(np.meshgrid(*[[0,1]]*dims,indexing="ij")).reshape(dims,-1).T
    for octave in range(octaves):
        base = np.floor(p).astype(np.int64)
        f = p-base
        f = f*f*f*(f*(f*6-15)+10)
        value = np.zeros(p.shape[:-1])
        for c in corners:
            cell = base+c
            h = np.full(cell.shape[:-1],seed*7919+octave*104729+17,np.int64)
            for d in range(dims):
                h = (h^(cell[...,d]*(374761393+d*668265263)))*1274126177
                h &= 0x7fffffffffff
                h ^= h>>13
            w = np.prod(np.where(c,f,1-f),axis=-1)
            value += w*((h&0xffff)/32767.5-1)
        out += weight*value
        total += weight
        weight *= gain
        p = p*2.03+11.7
    return out/total


# ------------------------------------------------------------------ meshes

def blend_object(name,verts,faces,smooth=True,uv=None):
    """Numpy arrays in game axes to a Blender mesh object."""
    v = np.asarray(verts,"f")
    mesh = bpy.data.meshes.new(name)
    faces = [np.asarray(f,"i") for f in (faces if isinstance(faces,(list,tuple)) else [faces])]
    faces = [f for f in faces if len(f)]
    mesh.vertices.add(len(v))
    mesh.vertices.foreach_set("co",np.column_stack((v[:,0],-v[:,2],v[:,1])).ravel())
    sizes = np.concatenate([np.full(len(f),f.shape[1],"i") for f in faces])
    mesh.loops.add(int(sizes.sum()))
    mesh.loops.foreach_set("vertex_index",np.concatenate([f.ravel() for f in faces]))
    mesh.polygons.add(len(sizes))
    mesh.polygons.foreach_set("loop_start",np.concatenate(([0],np.cumsum(sizes)[:-1])).astype("i"))
    mesh.polygons.foreach_set("use_smooth",np.full(len(sizes),smooth,bool))
    if uv is not None:
        mesh.uv_layers.new(name="Paint").data.foreach_set("uv",np.asarray(uv,"f").ravel())
    mesh.update(calc_edges=True)
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def positions(obj,evaluated=False):
    mesh = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data if evaluated else obj.data
    p = np.empty(len(mesh.vertices)*3,"f")
    mesh.vertices.foreach_get("co",p)
    p = p.reshape(-1,3)
    return np.column_stack((p[:,0],p[:,2],-p[:,1])).astype(float)


def tube_faces(rings,segments,first=0):
    """Quads of a tube stored ring by ring, facing out when the rings run
    clockwise seen from their far end (see `ring`)."""
    i,j = np.meshgrid(np.arange(rings-1),np.arange(segments),indexing="ij")
    a = i*segments+j
    b = i*segments+(j+1)%segments
    return first+np.stack((a,b,b+segments,a+segments),-1).reshape(-1,4)


def nets(field,lo,hi,step,block=8):
    """Surface nets: one vertex in each cell the surface crosses, quads
    between them. `field` takes an (n,3) array and is negative inside. Only
    blocks near the surface are sampled finely."""
    lo,hi = np.asarray(lo,float),np.asarray(hi,float)
    blocks = np.ceil((hi-lo)/step/block).astype(int)+1
    n = blocks*block
    value = np.empty(n,"f")
    near = np.stack(np.meshgrid(*[np.arange(k) for k in blocks],indexing="ij"),-1).reshape(-1,3)*block
    size = block
    # Halve the blocks the surface may pass through, then sample the last ones.
    while size>=block//2:
        middle = lo+step*(near+(size-1)/2)
        rough = np.concatenate([field(middle[i:i+400000]) for i in range(0,len(middle),400000)])
        cell = np.stack(np.meshgrid(*[np.arange(size)]*3,indexing="ij"),-1).reshape(-1,3)
        for c in cell:
            value[tuple((near+c).T)] = np.where(rough<0,-1,1)
        near = near[np.abs(rough)<step*size*1.2+.0012]
        size //= 2
        if size>=block//2:
            half = np.stack(np.meshgrid(*[(0,size)]*3,indexing="ij"),-1).reshape(-1,3)
            near = (near[:,None]+half).reshape(-1,3)
    # Work along the longest side, so each batch meets only the parts near it.
    near = near[np.argsort(near[:,np.argmax(hi-lo)],kind="stable")]
    def fill(i):
        at = (near[i:i+1500,None]+cell[None]).reshape(-1,3)
        value[tuple(at.T)] = field((lo+step*at).astype("f"))
    with ThreadPoolExecutor(HANDS) as pool:
        list(pool.map(fill,range(0,len(near),1500)))
    inside = value<0
    keys,points,quads = [],[],[]
    stride = np.array((n[1]*n[2],n[2],1))
    for d in range(3):
        u,v = (d+1)%3,(d+2)%3
        near,far = [slice(None)]*3,[slice(None)]*3
        near[d],far[d] = slice(None,-1),slice(1,None)
        at = np.argwhere(inside[tuple(near)]!=inside[tuple(far)])
        at = at[(at[:,u]>0)&(at[:,v]>0)&(at[:,u]<n[u]-1)&(at[:,v]<n[v]-1)]
        next_ = at.copy()
        next_[:,d] += 1
        p,q = value[tuple(at.T)].astype(float),value[tuple(next_.T)].astype(float)
        cross = at.astype(float)
        cross[:,d] += p/(p-q)
        corner = []
        for du,dv in ((1,1),(0,1),(0,0),(1,0)):
            c = at.copy()
            c[:,u] -= du
            c[:,v] -= dv
            corner.append(c@stride)
            keys.append(corner[-1])
            points.append(cross)
        quad = np.stack(corner,-1)
        flip = p>=0
        quad[flip] = quad[flip][:,::-1]
        quads.append(quad)
    cells,index = np.unique(np.concatenate(keys),return_inverse=True)
    points = np.concatenate(points)
    count = np.bincount(index)
    verts = np.stack([np.bincount(index,points[:,k])/count for k in range(3)],-1)
    return lo+step*verts,np.searchsorted(cells,np.concatenate(quads))


# --------------------------------------------------------- distance fields

def survey(field,v,batch=60000):
    """Read a field at scattered points, a stretch of the object at a time."""
    order = np.argsort(v[:,np.argmax(np.ptp(v,0))],kind="stable")
    with ThreadPoolExecutor(HANDS) as pool:
        out = list(pool.map(lambda i:field(v[order[i:i+batch]]),range(0,len(v),batch)))
    back = np.empty(len(v),out[0].dtype)
    back[order] = np.concatenate(out)
    return back


HANDS = int(environ.get("THREADS",4))   # Threads that sculpt and bake at once: four beside the player, all of them on a build machine.
EXTENT = local()


def beyond(p,lo,hi,reach=.032):
    """A part that is nowhere near these points only needs a rough distance.
    Returns it, or None when the part has to be measured."""
    if getattr(EXTENT,"p",None) is not p:
        EXTENT.p,EXTENT.lo,EXTENT.hi = p,p.min(0),p.max(0)
    gap = np.maximum(np.maximum(np.asarray(lo,float)-EXTENT.hi,EXTENT.lo-np.asarray(hi,float)),0)
    gap = np.linalg.norm(gap)
    return np.full(len(p),gap) if gap>reach else None


def capsule(p,a,b,ra,rb=None):
    """A limb between two balls of different size."""
    a,b = np.asarray(a,float),np.asarray(b,float)
    rb = ra if rb is None else rb
    far = beyond(p,np.minimum(a,b)-max(ra,rb),np.maximum(a,b)+max(ra,rb))
    if far is not None:
        return far
    ab = b-a
    t = np.clip(((p-a)@ab)/(ab@ab),0,1)
    return np.linalg.norm(p-a-t[:,None]*ab,axis=1)-(ra+(rb-ra)*t)


def ellipsoid(p,c,r,turn=None):
    q = p-np.asarray(c,float)
    if turn is not None:
        q = q@np.asarray(turn)
    r = np.asarray(r,float)
    k = np.linalg.norm(q/r,axis=1)
    g = np.linalg.norm(q/(r*r),axis=1)
    return np.where(g>1e-9,k*(k-1)/np.maximum(g,1e-9),-r.min())


def join(a,b,k):
    """Smooth union over a fillet of size k."""
    h = np.maximum(k-np.abs(a-b),0)/k
    return np.minimum(a,b)-h*h*k*.25


def carve(a,b,k):
    return -join(-a,b,k)


# -------------------------------------------------------------- bind space

def limb_frame(limb,y,held=None):
    """Pivot height, target and bend for points at authoring height y."""
    spec = LIMBS[limb]
    joints = spec["joints"]
    # Walk the chain from the hip or shoulder, exactly as rig.bind_pose does.
    heads = [None]*len(joints)
    f,z = 0.,joints[-1][0]
    heads[-1] = f,z
    for i in range(len(joints)-1,0,-1):
        a = radians(joints[i][2])
        drop = joints[i][0]-joints[i-1][0]
        f,z = f+drop*sin(a),z-drop*cos(a)
        heads[i-1] = f,z
    pivot = np.full(y.shape,joints[-1][0])
    target = np.empty((*y.shape,2))
    target[...] = heads[-1]
    angle = np.full(y.shape,float(joints[-1][3]))
    for i in range(len(joints)-1,-1,-1):
        level,radius,below,above,*middle = joints[i]
        middle = middle[0] if middle else level
        near = y<middle+radius
        w = ease(.5+.5*(y-middle)/radius)
        pivot = np.where(near,level,pivot)
        target[near] = heads[i]
        angle = np.where(near,below+(above-below)*w,angle)
    if held is not None:
        angle = angle*(1-held)
    return pivot,target,np.radians(angle)


def to_bind(p,limb,held=None):
    pivot,target,a = limb_frame(limb,p[...,1],held)
    y,z = p[...,1]-pivot,p[...,2]
    # Pitch turns up towards the back: forward is -Z.
    return np.stack((p[...,0],target[...,1]+y*np.cos(a)-z*np.sin(a),
                     -target[...,0]+y*np.sin(a)+z*np.cos(a)),-1)


def from_bind(q,limb,guess,held=None):
    """Undo the bend. The bend depends on the straight height, so iterate."""
    p = guess.copy()
    for _ in range(24):
        pivot,target,a = limb_frame(limb,p[...,1],held)
        y,z = q[...,1]-target[...,1],q[...,2]+target[...,0]
        new = np.stack((q[...,0],pivot+y*np.cos(a)+z*np.sin(a),-y*np.sin(a)+z*np.cos(a)),-1)
        p += .7*(new-p)
    return p


# ------------------------------------------------------------------- cloth

def spline(rows,count):
    """Resample (key, value...) rows with a monotone-friendly cubic."""
    from scipy.interpolate import PchipInterpolator
    rows = np.asarray(rows,float)
    s = np.linspace(rows[0,0],rows[-1,0],count)
    return np.column_stack((s,PchipInterpolator(rows[:,0],rows[:,1:])(s)))


def tube(rows,rings,segments):
    """Cloth rings from (y, x, z, half width, half depth, squareness) rows.
    Segment zero is at +X and they run towards the front."""
    r = spline(rows,rings)
    a = np.arange(segments)*2*np.pi/segments
    c,s = np.cos(a),np.sin(a)
    e = 2/r[:,5:6] if r.shape[1]>5 else 1
    x = r[:,1:2]+r[:,3:4]*np.sign(c)*np.abs(c)**e
    z = r[:,2:3]-r[:,4:5]*np.sign(s)*np.abs(s)**e
    y = np.repeat(r[:,:1],segments,1)
    return np.stack((x,y,z),-1)


def refine(grid,rings,segments):
    """Resample a ring grid smoothly. Rings are open, segments wrap."""
    from scipy.interpolate import CubicSpline
    r,n = grid.shape[:2]
    if (r,n)==(rings,segments):
        return grid.copy()
    around = CubicSpline(np.arange(n+1)/n,np.concatenate((grid,grid[:,:1]),1),axis=1,bc_type="periodic")
    grid = around(np.arange(segments)/segments)
    return CubicSpline(np.linspace(0,1,r),grid,axis=0)(np.linspace(0,1,rings))


def drape(name,start,pattern,pins,bodies,passes,seed=1,stir=.004,**fabric):
    """Let a ring grid of cloth settle. `pattern` holds the size it was cut to,
    so extra length and girth have to buckle into folds.

    The first pass is coarse: its cells are too big for anything but the main
    folds. Each pass is (rings, segments, frames), with a fourth number for
    the finer ones: how much slack they add to the shape they were handed, so
    they crease between the folds instead of crumpling them."""
    from scipy.interpolate import interp1d
    shape = start
    for level,(rings,segments,frames,*slack) in enumerate(passes):
        p = refine(shape,rings,segments)
        if level==0:
            # Push the cloth about so it never buckles evenly.
            p += stir*np.stack([noise(p,11,seed*5+k) for k in range(3)],-1)
        held = interp1d(np.linspace(0,1,len(pins)),pins,axis=0)(np.linspace(0,1,rings))
        held = np.where(held>.98,1,held)
        cut = p*(1+slack[0]) if slack else refine(pattern,rings,segments)
        exact = held>=1
        p[exact] = refine(start,rings,segments)[exact]
        shape = settle(name,p,cut,np.repeat(held[:,None],segments,1),bodies,frames,**fabric)
    return shape


def settle(name,start,pattern,pins,bodies,frames,bend=3.,stiff=18,gap=.004,
           mass=.3,gravity=1.,self_gap=.004,quality=6):
    rings,segments = start.shape[:2]
    cloth = blend_object(name,start.reshape(-1,3),tube_faces(rings,segments))
    cloth.shape_key_add(name="Basis",from_mix=False)
    cut = cloth.shape_key_add(name="Pattern",from_mix=False)
    q = pattern.reshape(-1,3)
    cut.data.foreach_set("co",np.column_stack((q[:,0],-q[:,2],q[:,1])).astype("f").ravel())
    cut.value = 0
    group = cloth.vertex_groups.new(name="pin")
    flat = np.round(pins.ravel(),2)
    for w in np.unique(flat):
        if w>0:
            group.add(np.flatnonzero(flat==w).tolist(),float(w),"REPLACE")
    mod = cloth.modifiers.new("Cloth","CLOTH")
    s = mod.settings
    s.quality = quality
    s.mass = mass
    s.air_damping = 2.5
    s.bending_model = "ANGULAR"
    s.tension_stiffness = s.compression_stiffness = stiff
    s.shear_stiffness = stiff*.3
    s.bending_stiffness = bend
    s.tension_damping = s.compression_damping = 10
    s.shear_damping = 6
    s.bending_damping = .6
    s.vertex_group_mass = "pin"
    s.pin_stiffness = 1
    s.rest_shape_key = cut
    s.effector_weights.gravity = gravity
    c = mod.collision_settings
    c.collision_quality = 2
    c.distance_min = gap
    c.use_self_collision = self_gap>0
    c.self_distance_min = max(self_gap,.001)
    c.self_friction = 3
    for body in bodies:
        if "Collision" not in body.modifiers:
            body.modifiers.new("Collision","COLLISION")
            body.collision.thickness_outer = .002
            body.collision.cloth_friction = 8
    scene = bpy.context.scene
    mod.point_cache.frame_start,mod.point_cache.frame_end = 1,frames
    for frame in range(1,frames+1):
        scene.frame_set(frame)
    out = positions(cloth,True).reshape(start.shape)
    bpy.data.objects.remove(cloth)
    scene.frame_set(1)
    return out


# ---------------------------------------------------------------- uniforms

CACHE = Path(__file__).resolve().parents[1]/"Logs"/"soldier"


def cached(name,make,*key):
    """Keep slow drapes and sculpts between runs. The key is everything the
    result depends on; edit `make` itself and bump its number."""
    CACHE.mkdir(parents=True,exist_ok=True)
    tag = hashlib.sha1(repr(key).encode()).hexdigest()[:10]
    path = CACHE/f"{name}-{tag}.npz"
    if not path.exists():
        for old in CACHE.glob(f"{name}-??????????.npz"):
            old.unlink(missing_ok=True)
        # Whole or not at all: another run may be waiting for the same file.
        part = path.with_suffix(f".{getpid()}.npz")
        np.savez_compressed(part,**make())
        part.replace(path)
    with np.load(path) as data:
        return dict(data)


def torso(p):
    """The body under the coat, without its limbs."""
    d = ellipsoid(p,(0,1.27,.004),(.156,.205,.108))
    d = join(d,capsule(p,(-.15,1.392,.004),(.15,1.392,.004),.058),.06)
    d = join(d,capsule(p,(0,1.40,.01),(0,1.53,-.008),.07,.055),.05)
    q = p*np.array((-1,1,1))
    for side in (p,q):
        d = join(d,ellipsoid(side,(.07,1.325,-.062),(.076,.058,.044)),.03)
        d = join(d,ellipsoid(side,(.068,.925,.058),(.085,.092,.07)),.04)
        d = join(d,capsule(side,(.13,1.40,.0),(.21,1.395,.0),.052,.05),.03)
        # The coat hangs over the trousers, not over bare thighs.
        d = join(d,capsule(side,(.094,.93,.004),(.098,.72,.0),.094,.094),.03)
    d = join(d,ellipsoid(p,(0,1.09,.0),(.146,.15,.106)),.05)
    return join(d,ellipsoid(p,(0,.955,.006),(.166,.115,.112)),.05)


def limb(kind,shod=False):
    at = lambda y,x,z=0:to_bind(np.array([[x,y,z]]),kind)[0]
    def leg(p):
        d = capsule(p,at(.93,.098),at(.56,.098,-.004),.084,.057)
        d = join(d,capsule(p,at(.52,.098,-.008),at(.4,.098,.014),.057,.055),.03)
        d = join(d,capsule(p,at(.4,.098,.014),at(.13,.098),.055,.04),.03)
        shaft = capsule(p,at(.250,.098,.013),at(.150,.098,.011),.0600,.0560)
        if shod:
            # Trousers that hang loose come to rest on the boot.
            d = join(d,shaft,.02)
            return join(d,capsule(p,at(.075,.098,.030),at(.055,.098,-.130),.044,.038),.02)
        # The others are gathered just inside its top.
        return join(d,np.maximum(shaft,at(.196,.098)[1]-p[:,1]),.012)
    def arm(p):
        d = capsule(p,at(1.335,.206),at(1.13,.222),.043,.040)
        d = join(d,ellipsoid(p,(.176,1.342,.002),(.060,.044,.054)),.03)
        d = join(d,capsule(p,at(1.107,.223,.004),at(1.03,.223),.039,.043),.03)
        return join(d,capsule(p,at(1.03,.223),at(.85,.223),.046,.031),.03)
    return leg if kind=="Leg" else arm


ARMPIT,LEVEL = .140,1.335


def set_in(p):
    """People.set_in for arrays: turn a straight sleeve head onto its armhole."""
    turn = np.clip((p[...,1]-LEVEL)/.104,0,1)
    reach = p[...,0]-ARMPIT
    a = turn*np.pi/2
    return np.where((turn>0)[...,None],np.stack((
        ARMPIT+reach*np.cos(a),LEVEL+.72*reach*np.sin(a),p[...,2]),-1),p),turn


def swivel(grid,degrees,cx):
    """Turn the last rings of a leg or sleeve against the first."""
    a = np.radians(np.linspace(degrees,0,len(grid)))[:,None]
    x,z = grid[...,0]-cx,grid[...,2]
    out = grid.copy()
    out[...,0] = cx+x*np.cos(a)-z*np.sin(a)
    out[...,2] = x*np.sin(a)+z*np.cos(a)
    return out


FATIGUES = {
    # Rows run from hem to waist: height, centre x and z, half width, half depth.
    "coat": ((.842,0,.012,.203,.150,2.3),(.90,0,.012,.199,.143,2.3),(.98,0,.006,.186,.130,2.3),
             (1.05,0,.002,.174,.124,2.3),(1.09,0,.001,.170,.122,2.3),(1.15,0,.001,.177,.127,2.3),
             (1.24,0,.001,.187,.134,2.3),(1.33,0,.001,.187,.131,2.3),(1.385,0,.002,.182,.116,2.2),
             (1.415,0,.003,.172,.104,2.1),(1.438,0,.004,.150,.092,2),(1.454,0,.003,.118,.082,2),(1.468,0,.001,.090,.076,2),(1.480,0,-.002,.075,.071,2),(1.496,0,-.006,.070,.069,2)),
    "sleeve": ((.838,.223,0,.040,.043),(.856,.223,0,.042,.045),(.885,.223,0,.052,.055),(.93,.223,0,.053,.056),
               (1.0,.223,.002,.054,.058),(1.107,.222,.004,.053,.060),(1.237,.219,0,.054,.063),
               (1.336,.209,0,.057,.070),(1.388,.199,0,.061,.077),(1.422,.192,0,.071,.082),(1.439,.187,0,.079,.079)),
    # The hem is gathered inside the shaft of the boot and the leg falls over it.
    "leg": ((.158,.098,.011,.040,.046),(.178,.098,.011,.055,.067),(.215,.098,.010,.074,.087),(.26,.098,.010,.076,.090),
            (.38,.098,.012,.079,.091),(.52,.098,0,.080,.092),(.7,.098,.003,.090,.101),(.83,.098,.004,.097,.110),
            (.92,.092,.002,.086,.108),(.985,.086,.0,.074,.098)),
    # How much longer each is cut than the limb it covers, and its girth.
    "length": (1.06,1.14,1.14), "girth": (1.06,1.09,1.04), "twist": (0,14,14), "bend": (12,14,12),
}


def fatigues(name,seed=1,garments=("coat","sleeve","leg"),**changes):
    """Drape one suit, or some garments of it. Returns ring grids in the
    straight pose, hem first. Coat, sleeves and trousers are kept apart, so a
    new cut of one leaves the others alone."""
    cut = {**FATIGUES,**changes}
    out = {}
    for k,label in enumerate(("coat","sleeve","leg")):
        if label not in garments:
            continue
        spec = [cut[label]]+[cut[key][k] for key in ("length","girth","twist","bend")]
        if label=="leg" and cut.get("loose"):
            spec.append(True)
        out.update(cached(f"drape-{name}-{label}",lambda:sew(label,seed,*spec),label,seed,spec,{"coat":8,"sleeve":10,"leg":10}[label]))
    return out


def sew(label,seed,rows,length,girth,twist,bend,loose=False):
    """Cut and drape one garment. A loose trouser leg hangs open over the
    boot, any other is held at its hem."""
    if label=="coat":
        body = blend_object("torso",*nets(torso,(-.3,.78,-.2),(.3,1.55,.2),.014))
        ring = tube(rows,96,120)
        pattern = ring.copy()
        pattern[...,1] = 1.09+(ring[...,1]-1.09)*np.where(ring[...,1]>1.09,length,1.01)
        pattern[...,[0,2]] *= girth
        y = ring[:,0,1]
        pins = np.maximum(np.clip(1-np.abs(y-1.088)/.016,0,1)>.3,y>1.40).astype(float)
        pins = np.maximum(pins,.6*np.clip((y-1.34)/.06,0,1))
        shape = drape("coat",ring,pattern,pins,[body],((56,76,34),(104,140,9,.012)),seed=seed,bend=bend)
        bpy.data.objects.remove(body)
        return {"coat":shape}
    kind = "Arm" if label=="sleeve" else "Leg"
    low,high = ((.05,.75,-.25),(.36,1.52,.3)) if kind=="Arm" else ((-.03,0,-.40),(.24,1.06,.18))
    body = blend_object(kind,*nets(limb(kind,loose),low,high,.012))
    straight = tube(rows,96,72)
    out = {}
    for n,side in enumerate("LR"):
        ring = swivel(straight,twist*(1 if n else -1),rows[0][1])
        pattern = straight.copy()
        pattern[...,1] *= length
        for axis,centre in ((0,rows[0][1]),(2,0)):
            pattern[...,axis] = centre+(straight[...,axis]-centre)*girth
        y = straight[:,0,1]
        held = None
        if kind=="Arm":
            # Cut the head to the armhole it is sewn to, and only the
            # rest of the sleeve long.
            ring,_ = set_in(ring)
            pattern,_ = set_in(straight)
            pattern[...,1] = np.where(pattern[...,1]<LEVEL,LEVEL+(pattern[...,1]-LEVEL)*length,pattern[...,1])
            for axis,centre in ((0,rows[0][1]),(2,0)):
                pattern[...,axis] = np.where(straight[...,1]<LEVEL,centre+(pattern[...,axis]-centre)*girth,pattern[...,axis])
            held = ease((np.clip((straight[...,1]-LEVEL)/.104,0,1)-.4)/.55)
            pins = np.maximum(y<rows[1][0]+.002,y>1.405).astype(float)
            pins = np.maximum(pins,.72*np.clip((y-1.285)/.08,0,1))
        else:
            pins = np.maximum(np.logical_and(y<rows[1][0]+.002,not loose),y>.95).astype(float)
        start = to_bind(ring,kind,held)
        # A sleeve is half as wide as a leg: keep its first folds as broad.
        passes = ((44,32,34),(96,70,9,.010)) if kind=="Arm" else ((66,48,34),(112,84,8,.010))
        shape = drape(label+side,start,pattern,pins,[body],passes,seed=seed*10+(0 if kind=="Arm" else 2)+n,
                      bend=bend,gravity=.7 if kind=="Arm" else 1)
        keep = refine(ring,*shape.shape[:2])
        fold = None if held is None else refine(np.repeat(held[...,None],3,-1),*shape.shape[:2])[...,0].clip(0,1)
        flat = from_bind(shape,kind,keep,fold)
        if not loose:
            # Bunched cloth can jump out from under the cuff that holds it.
            settle_in = np.clip(np.arange(len(flat))/6,0,1)[:,None,None]
            flat = keep+(flat-keep)*ease(settle_in)
        # Start every limb at its inner seam, where nobody looks.
        flat = np.roll(flat,-(flat.shape[1]//2),1)
        if side=="L":
            # Mirror, and run the segments the other way to keep facing out.
            flat = flat[:,::-1]*np.array((-1,1,1))
        out[label+side] = flat
    bpy.data.objects.remove(body)
    return out


# ------------------------------------------------------------------ bodies

def path(p,points,radii,k=.004):
    d = None
    for a,b,ra,rb in zip(points,points[1:],radii,radii[1:]):
        c = capsule(p,a,b,ra,rb)
        d = c if d is None else join(d,c,k)
    return d


@lru_cache(None)
def face_sections():
    """Chin to forehead. Height, half breadth, front and back in the sagittal
    plane. The back of the skull and the soft underside of the jaw close this
    form. Adult proportions follow NIOSH table 8 (stacks.cdc.gov/view/cdc/181482)."""
    return spline((
        (1.486,.047,-.120,-.039),
        (1.506,.051,-.126,-.032),
        (1.517,.056,-.128,-.022),
        (1.534,.059,-.124,-.009),
        (1.551,.061,-.128,-.002),
        (1.569,.063,-.126, .002),
        (1.592,.068,-.126, .005),
        (1.610,.069,-.122, .008),
        (1.629,.068,-.127, .010),
        (1.648,.067,-.126, .012),
        (1.677,.061,-.119, .010),
        (1.700,.030,-.082,-.015),
    ),215).T


def eyelids(q):
    """Both lids meet at the corners. The upper peak is nasal, the lowest
    point of the lower lid is towards the temple. Coordinates are in face space."""
    u = (np.abs(q[:,0])-.0315)/.0144
    v = q[:,1]-1.6125-.0008*u
    arc = np.clip(1-u*u,0,1)
    return u,v,.0039*arc*(1-.34*u),-.0031*arc*(1+.26*u)


def head(p,plain=False):
    """One continuous facial surface. The eye line stays on the rifle sights,
    the ear and chin stay inside the existing headsets and harnesses."""
    q = p.copy()
    q[:,0] = np.abs(q[:,0])
    x,y,z = q.T
    h,*sections = face_sections()
    width,front,back = (np.interp(y,h,s) for s in sections)
    depth = (back-front)*.5
    # Broad planes over the masseter and a softer arc at the chin.
    e = 2+.30*ease((y-1.510)/.038)
    d = ((x/width)**e+(np.abs(z-front-depth)/depth)**e)**(1/e)-1
    d *= width
    floor = 1.499+.33*(z+.110)+.009*(x/.055)**2
    d = -join(-d,y-floor,.017)
    d = np.maximum(d,y-1.704)
    skull = ellipsoid(q,(0,1.649,-.024),(.0755,.0800,.098))
    d = join(d,skull,.022)
    # Cheek pads, hollow under the zygomatic arch and the shallow brow.
    def swell(cx,cy,w,h):
        return np.exp(-((x-cx)/w)**2-((y-cy)/h)**2)
    face = ease((-z-.055)/.042)
    d -= face*(.0050*swell(.038,1.590,.022,.017)-.0025*swell(.052,1.561,.019,.019)
               +.0045*swell(.026,1.628,.027,.009)-.0030*swell(.025,1.614,.022,.009))
    # Blend the corneal dome into both lids. No detached rims or hollow
    # sockets for oblique bake rays to see behind.
    u,v,upper,lower = eyelids(q)
    patch = face*np.exp(-(u/1.36)**4-(v/.0115)**4)
    globe = -.1218+.0058*u*u+.0009*u+.032*(v/.029)**2
    if not plain:
        globe -= .0012*np.exp(-((v-upper-.0010)/.0015)**2)
        globe -= .0007*np.exp(-((v-lower+.0012)/.0017)**2)
        globe += .0011*np.exp(-((v-upper-.0046)/.0015)**2)
    d += patch*(globe-z-d)
    # The bridge supports the fabric. Everything below it is under the wrap.
    d = join(d,path(q,((0,1.621,-.120),(0,1.602,-.127),(0,1.582,-.139)),(.0065,.006,.009)),.011)
    d = join(d,ellipsoid(q,(0,1.588,-.125),(.012,.022,.012)),.012)
    # Neck with its two cords, running down inside the collar.
    d = join(d,path(q*np.array((1,1,.96)),((0,1.575,.004),(0,1.50,-.002),(0,1.44,.004)),(.0475,.0500,.058)),.026)
    d = join(d,path(q,((.054,1.588,.000),(.039,1.52,-.028),(.017,1.455,-.050)),(.010,.0110,.009)),.012)
    d = join(d,ellipsoid(q,(0,1.507,-.045),(.009,.010,.010)),.012)
    # The cloth spans the rim of each ear under the headset.
    return join(d,ellipsoid(q,(.070,1.612,-.001),(.010,.030,.017)),.012)


def features(p,nose=1.,jaw=1.,cheeks=1.,fold=0.):
    """Another man's face over the same skull: points of his face, moved to
    where they lie on the one `head` describes. Widths and fullness are against
    that face, and the eyes stay where every sight picture expects them. `fold`
    fills the upper lid, narrows the eye and lowers the bridge between them."""
    q = p.copy()
    x,y,z = np.abs(p[:,0]),p[:,1],p[:,2]
    front = np.clip((-z-.02)/.05,0,1)
    wide = 1+(nose-1)*np.exp(-((y-1.578)/.017)**2)*ease((.027-x)/.010)*ease((-z-.100)/.018)
    wide *= 1+(jaw-1)*ease((1.592-y)/.045)*ease((y-1.470)/.030)
    wide *= 1+(cheeks-1)*np.exp(-((y-1.583)/.017)**2)*ease((x-.022)/.016)*front
    q[:,0] = p[:,0]/wide
    if fold:
        u,v = x-.0315,y-1.6125
        near = np.exp(-(u/.021)**4-(v/.011)**4)*front
        q[:,1] += fold*near*(.22*v-.11*u)
        q[:,2] += fold*front*(.0030*np.exp(-(u/.020)**2-((y-1.6255)/.0085)**2)-.0032*np.exp(-(x/.0125)**2-((y-1.6120)/.0150)**2))
    return q


def footprint(p):
    """Outline of the sole: a straighter inner edge, a waist and a round heel."""
    from scipy.interpolate import PchipInterpolator
    keys = np.array((-.2,-.1965,-.188,-.170,-.140,-.105,-.060,-.015,.030,.062,.078,.0835,.1))
    wide = PchipInterpolator(keys,(.0,.0,.0215,.0365,.0470,.0490,.0420,.0375,.0375,.0340,.0195,.0,.0))(np.clip(p[:,2],-.2,.1))
    mid = np.interp(p[:,2],(-.2,-.14,-.06,.03),(-.007,.002,.004,0))
    return np.abs(p[:,0]-mid)-wide


def boot(p,laces=None):
    """A right foot, ankle over x = 0. High lace-up boot with a lugged sole."""
    x,y,z = p.T
    out = footprint(p)
    arch = np.interp(z,(-.2,-.17,-.10,-.035,-.005,.002,.09),(.012,.003,.0,.003,.009,.0,.0))
    sole = np.maximum(out*.8-.0040,np.maximum(y-.0265,arch-y))
    sole = np.maximum(sole,np.maximum(z-.086,-.2-z))
    # Tread blocks show along the edge; a groove marks the welt.
    lug = (np.abs(((z+.004)/.0165)%1-.5)-.30)*.0165
    sole = np.maximum(sole,-np.maximum(np.maximum(lug,y-.0095),-.0060-out*.8))
    sole = np.maximum(sole,-np.maximum(np.abs(y-.0185)-.0012,-(out*.8+.0028)))
    d = ellipsoid(p,(.002,.034,-.128),(.0465,.040,.066))
    d = join(d,path(p,((.003,.044,-.105),(.002,.064,-.056),(.0,.084,-.018)),(.040,.0405,.043),.02),.02)
    d = join(d,ellipsoid(p,(0,.050,.034),(.0385,.062,.047)),.02)
    d = join(d,ellipsoid(p,(.003,.026,-.045),(.0395,.030,.075)),.02)
    # The shaft is deeper than it is wide.
    s = p*np.array((1.14,1,1))
    d = join(d,path(s,((0,.085,.004),(0,.150,.010),(0,.248,.014)),(.050,.0525,.0585),.02),.025)
    bare = np.maximum(d,y-.236)
    # Heel cup, toe rand and side panel stand a hair proud.
    rand = np.maximum(d-.0018,y-.040-.004*np.cos(z*40))
    heel = np.maximum(d-.0016,np.maximum(.018-z-.25*(y-.05),y-.096-.25*(z-.03)))
    cap = np.maximum(d-.0012,z+.118+.35*np.abs(x)+.12*(y-.05))
    collar = np.maximum(d-.0042,.196-y)
    d = join(np.minimum(np.minimum(bare,rand),np.minimum(heel,cap)),collar,.004)
    d = np.maximum(d,np.maximum(.018-y,y-.236))
    if laces is None:
        return bare
    # Facings either side of the tongue carry the eyelets.
    facing = np.maximum(np.maximum(bare-.0026,np.abs(np.abs(x)-.0265)-.0125),np.maximum(z+.012,.070-y))
    d = np.minimum(d,facing)
    for points,r in laces:
        d = np.minimum(d,path(p,points,[r]*len(points),.0008))
    return np.minimum(d,sole)


def onto(field,points,lift):
    """Slide points along the field's slope until they stand `lift` off it."""
    p = np.asarray(points,float).copy()
    for _ in range(12):
        e = .0008
        slope = np.stack([(field(p+np.eye(3)[k]*e)-field(p-np.eye(3)[k]*e))/(2*e) for k in range(3)],-1)
        slope /= np.maximum(np.linalg.norm(slope,axis=1,keepdims=True),1e-6)
        p -= (field(p)-lift)[:,None]*slope
    return p


def lacing():
    """Crossed laces, eyelets and a tied bow, laid on the front of the boot."""
    up = np.linspace(0,1,8)
    rows = np.stack((np.zeros(8),.076+.138*up,-.128+.062*up),-1)
    side = np.array((.0195,0,.006))
    lines = []
    for i in range(7):
        for s in (-1,1):
            a,b = rows[i]+side*(s,1,1),rows[i+1]+side*(-s,1,1)
            lines.append((onto(boot,np.linspace(a,b,7),.0014),.0018))
    for r in rows:
        for s in (-1,1):
            c = onto(boot,[r+side*(s*1.08,1,1)],.0012)[0]
            lines.append((np.array((c-(0,.0006,0),c+(0,.0006,0))),.0036))
    knot = rows[-1]+(0,-.006,0)
    for s in (-1,1):
        loop = [knot,knot+(s*.013,.010,0),knot+(s*.027,.002,.006),knot+(s*.022,-.010,.004),knot+(s*.006,-.006,0),knot]
        lines.append((onto(boot,loop,.0032),.0019))
        lines.append((onto(boot,[knot,knot+(s*.012,-.017,0),knot+(s*.019,-.036,0)],.0022),.0018))
    lines.append((onto(boot,[knot+(-.004,0,0),knot+(.004,0,0)],.004),.0042))
    return lines


# The right glove hangs with its palm in and thumb forward, x from the wrist.
# It is sculpted half closed, the way it is nearly always seen, and `open_hand`
# lays the fingers straight again for the skeleton.
KNUCKLE,MIDDLE = (.0200,.754),(.0200,.718)     # The two finger joints of rig.py.
FINGERS = ((-.0325,.0745,.98),(-.0110,.0825,1.),(.0103,.0770,.96),(.0305,.0625,.86))
CURL = ((36,42,24),(50,60,34),(50,60,34),(50,60,34))
STUMP = .008                                    # Of the index finger, on the hand's own skin.
THUMB = ((-.004,.812,-.022),(-.016,.790,-.044),(-.035,.767,-.050),(-.050,.7485,-.045))
DIGIT = ("Hand","Index","IndexTip","Fingers","FingerTips","Thumb")


@lru_cache(None)
def finger_line(i):
    """Centre line of one bent finger: length, points, tangents, back normals."""
    from scipy.interpolate import PchipInterpolator
    z,length,size = FINGERS[i]
    s = np.arange(-.016,length-.0074*size+1e-6,.0012)
    last = length-.036
    a = np.radians(sum(angle*ease((s-at+half)/(2*half)) for angle,at,half in zip(CURL[i],(0,.036,.036+.56*last),(.011,.009,.0075))))
    way = np.column_stack((-np.sin(a),-np.cos(a)))
    p = np.concatenate((np.zeros((1,2)),np.cumsum((way[1:]+way[:-1])*.0006,0)))
    p = p-p[np.argmin(np.abs(s))]+KNUCKLE
    # Closing fingers lean towards the heel of the thumb.
    lean = np.array((.0010,-.0004,-.0022,-.0040))[i]*np.clip(s/.07,0,1)**1.5
    r = PchipInterpolator((-.02,0,.014,.026,.036,.036+.28*last,.036+.56*last,.036+.80*last,length),
                          (.0112,.0114,.0106,.0100,.0107,.0096,.0098,.0092,.0074))(s)*size
    points = np.column_stack((p,z*(1-.02*np.clip(s/.03,0,1))+lean))
    return s,points,np.column_stack((way,np.zeros(len(s)))),np.column_stack((-way[:,1],way[:,0],np.zeros(len(s)))),r


def along(p,i):
    """Finger coordinates of points: how far along, how far to its back, how
    far across, and its radius there."""
    from scipy.spatial import cKDTree
    s,line,way,back,r = finger_line(i)
    k = cKDTree(line).query(p)[1]
    q = p-line[k]
    ds = np.clip((q*way[k]).sum(1),-.0006,.0006)
    q = q-ds[:,None]*way[k]
    return s[k]+ds,(q*back[k]).sum(1),q[:,2],r[k],np.linalg.norm(q,axis=1)


def finger(p,i,plain=True):
    s,line,way,back,r = finger_line(i)
    far = beyond(p,line.min(0)-.012,line.max(0)+.012,.012)
    if far is not None:
        return far
    s,up,side,r,out = along(p,i)
    # A little flatter than round, with a fuller pad under the last joint.
    length = FINGERS[i][1]
    d = out-r*(1-.05*np.clip(up/np.maximum(out,1e-6),0,1)+.07*np.clip(-up/np.maximum(out,1e-6),0,1)*np.exp(-((s-length+.016)/.009)**2))
    if plain:
        return d
    # The back is quilted between its joints, with a seam down either side.
    top = np.clip(up/np.maximum(out,1e-6)*2.2-.5,0,1)
    joints = .036,.036+.56*(length-.036)
    pad = np.min([np.clip((np.abs(s-j)-.0050)/.0016,0,1) for j in joints],0)*np.clip((s-.013)/.002,0,1)*np.clip((length-.013-s)/.002,0,1)
    d = d-.0010*pad*top
    for j in joints:
        for o in (-.0026,0,.0026):
            d = d+.00055*np.exp(-((s-j-o)/.0006)**2)*np.clip(up/np.maximum(out,1e-6)+.5,0,1)
    seam = np.abs(up+.10*r)
    return d-.00045*np.exp(-(seam/.0005)**2)+.0003*np.exp(-((seam-.0016)/.0007)**2)


def fist(p,plain=True,skin=None):
    """Hand and fingers without strap or guard. The index finger curls apart
    from the others, so the game mesh keeps it in a closed skin of its own,
    rooted in the hand: `skin` asks for that one or for the rest."""
    if skin=="index":
        return finger(p,0,plain)+.0012*ease((.0040-along(p,0)[0])/.005)
    wrist = path(p*np.array((1.10,1,1)),((.007,.860,.0),(.0095,.826,.0),(.0135,.800,.001)),(.0285,.0275,.0245),.02)
    q = p-np.array((.0135,.787,-.0005))
    # Thicker at the heel than at the knuckles, slightly cupped.
    thick = .0142+.0022*np.clip((p[:,1]-.775)/.03,0,1)
    q[:,0] += 8.8*np.clip(np.abs(p[:,2])-.012,0,1)**2
    half = np.stack((thick,np.full(len(p),.0350),np.interp(p[:,1],(.754,.80,.83),(.0415,.0385,.0300))),1)
    r = .0135
    u = np.abs(q)-half+r
    d = join(wrist,np.linalg.norm(np.maximum(u,0),axis=1)+np.minimum(u.max(1),0)-r,.014)
    d = join(d,path(p,((-.002,.822,-.017),(-.006,.802,-.026)),(.0150,.0140)),.012)
    d = join(d,ellipsoid(p,(-.0005,.798,.021),(.0135,.029,.0130)),.012)
    line = path(p,THUMB[:2],(.0150,.0124),.004)
    d = join(d,line,.014)
    tip = path(p,THUMB[1:]+((-.0525,.7440,-.0425),),(.0122,.0112,.0098,.0080),.003)
    if not plain:
        a,b = np.array(THUMB[2]),np.array(THUMB[3])
        t = ((p-a)@(b-a))/((b-a)@(b-a))
        for o in (-.10,0,.10):
            tip = tip+.0005*np.exp(-((t-o)/.022)**2)
    d = join(d,tip,.004)
    fingers = [finger(p,i,plain) for i in range(4)]
    if skin=="hand":
        s = along(p,0)[0]
        fingers[0] = np.maximum(fingers[0]+.0012*ease((s-.0025)/.005),s-STUMP)
    for f in fingers:
        d = join(d,f,.0042)
    return d


def guard(p,d):
    """The padded bar across the knuckles, in four soft lobes."""
    out = None
    for i in range(4):
        s,up,side,r,far = along(p,i)
        lobe = np.maximum(np.maximum(np.abs(s+.0005)-.0095,np.abs(side)-.0100*FINGERS[i][2]),-up+.25*r)
        out = lobe if out is None else join(out,lobe,.003)
    return np.maximum(d-.0021,out)


def glove(p,plain=False,skin=None):
    """A close-fitting combat glove: quilted back, padded knuckles, wrist tab."""
    d = fist(p,plain,skin)
    if skin=="index":
        return d
    if not plain:
        d = join(d,guard(p,d),.0012)
    c = p*np.array((1,1,.93))
    out = np.hypot(c[:,0]-.002,c[:,2])
    cuff = np.maximum(np.maximum(out-.0365,p[:,1]-.888),.832-p[:,1])
    d = join(d,cuff,.004)
    tab = np.maximum(np.abs(out-.0378)-.0014,np.maximum(np.abs(p[:,1]-.850)-.0115,-(p[:,0]-.004)))
    return np.minimum(d,tab)


def turn_in(p,pivot,degrees_):
    """Close a finger joint: from hanging down towards the palm."""
    a = radians(degrees_)
    x,y = p[...,0]-pivot[0],p[...,1]-pivot[1]
    return np.stack((pivot[0]+x*cos(a)+y*sin(a),pivot[1]-x*sin(a)+y*cos(a),p[...,2]),-1)


def knuckles(p,index):
    """Which two joints of the hand move each point of the half closed glove.
    `index` marks the skin of that finger. Returns indices into DIGIT and the
    share of the second."""
    first,second,share = (np.zeros(len(p),int) for _ in range(3))
    share = share.astype(float)
    reach = np.stack([along(p,i) for i in range(4)])          # finger, value, point
    gap = reach[:,4]-reach[:,3]
    gap[0] = np.where(index,-1,np.where(reach[0,0]>STUMP+.001,1,gap[0]))
    near = gap.argmin(0)
    s = reach[near,0,np.arange(len(p))]
    gap = gap.min(0)
    root = np.where(near==0,1,3)
    on = (gap<.0045)&(s>-.0115)
    tip = on&(s>.018)
    share[on] = ease(.5+s[on]/.023)
    second[on] = root[on]
    first[tip],second[tip] = root[tip],root[tip]+1
    share[tip] = ease(.5+(s[tip]-.036)/.019)
    # The thumb, where it is nearer than any finger.
    best,far = np.zeros(len(p)),np.full(len(p),1.)
    run = 0
    for a,b,ra,rb in zip(THUMB,THUMB[1:],(.0150,.0124,.0112),(.0124,.0112,.0098)):
        a,b = np.array(a),np.array(b)
        length = np.linalg.norm(b-a)
        t = np.clip(((p-a)@(b-a))/length**2,0,1)
        d = np.linalg.norm(p-a-t[:,None]*(b-a),axis=1)-(ra+(rb-ra)*t)
        best = np.where(d<far,run+t*length,best)
        far = np.minimum(d,far)
        run += length
    # Its skin shades off into the palm on every side, so the web can stretch.
    pull = ease((best-.007)/.030)*(1-ease((far-.0005)/.0105))
    thumb = (far<gap)&(pull>0)
    first[thumb],second[thumb],share[thumb] = 0,5,pull[thumb]
    return first,second,share


def open_hand(p,skin):
    """Lay the sculpted fingers straight, so that closing them by CURL gives
    the sculpt back exactly. Returns the points and their joints."""
    # The index finger's skin is the one that doesn't reach the wrist.
    index = np.array([p[skin==k,1].max()<.80 for k in range(skin.max()+1)])[skin]
    first,second,share = knuckles(p,index)
    eye = np.concatenate((np.zeros((1,3)),np.eye(3)))
    def closed(q,bone):
        if bone in (0,5):
            return q
        a = CURL[0 if bone<3 else 1]
        if bone in (2,4):
            q = turn_in(q,MIDDLE,a[1])
        return turn_in(q,KNUCKLE,a[0])
    move = np.stack([closed(eye,b) for b in range(6)])         # bone, corner, axis
    shift = move[:,0]
    linear = (move[:,1:]-shift[:,None]).transpose(0,2,1)
    w = share[:,None]
    m = linear[first]*(1-w[...,None])+linear[second]*w[...,None]
    t = shift[first]*(1-w)+shift[second]*w
    return np.linalg.solve(m,(p-t)[...,None])[...,0],first,second,share


# ------------------------------------------------------------- kit sculpts

class Clay:
    """A distance field that remembers which material lies nearest.

    `plain` asks for the game mesh's shape: the same bulk without webbing,
    stitches and slots, which the bake supplies. `skin` names one of the
    closed skins that a glove's game mesh is made of."""
    def __init__(self,p,plain=False,skin=None):
        self.p,self.plain,self.skin = p,plain,skin
        self.x,self.y,self.z = p.T
        self.d = np.full(len(p),1.)
        self.m = np.zeros(len(p),np.int16)

    @staticmethod
    def id(material):
        if material not in STUFF:
            STUFF.append(material)
        return STUFF.index(material)

    def add(self,d,material,k=0):
        self.m = np.where(d<self.d,self.id(material),self.m)
        self.d = join(self.d,d,k) if k else np.minimum(self.d,d)
        return self

    def cut(self,d,k=0,material=None):
        if material:
            self.m = np.where(-d>self.d,self.id(material),self.m)
        self.d = carve(self.d,d,k) if k else np.maximum(self.d,-d)
        return self

    def coat(self,region,lift,material,k=0):
        """Raise a layer of webbing or tape over whatever is there."""
        return self.add(np.maximum(self.d-lift,region),material,k)

    def stain(self,region,material):
        """Change the material without changing the shape."""
        self.m = np.where(region<0,self.id(material),self.m)
        return self


STUFF = ["cloth"]


def slab(p,c,half,r=.004,turn=None):
    """A box with rounded edges."""
    reach = np.asarray(half,float) if turn is None else np.linalg.norm(half)
    far = beyond(p,np.asarray(c,float)-reach,np.asarray(c,float)+reach)
    if far is not None:
        return far
    q = p-np.asarray(c,float)
    if turn is not None:
        q = q@np.asarray(turn)
    q = np.abs(q)-(np.asarray(half,float)-r)
    return np.linalg.norm(np.maximum(q,0),axis=1)+np.minimum(q.max(1),0)-r


def rod(p,a,b,r,r2=None,edge=.0008):
    """A turned bar with flat ends."""
    a,b = np.asarray(a,float),np.asarray(b,float)
    wide = max(r,r2 or r)
    far = beyond(p,np.minimum(a,b)-wide,np.maximum(a,b)+wide)
    if far is not None:
        return far
    axis = b-a
    length = np.linalg.norm(axis)
    axis = axis/length
    t = (p-a)@axis
    out = np.linalg.norm(p-a-t[:,None]*axis,axis=1)
    radius = r if r2 is None else r+(r2-r)*np.clip(t/length,0,1)
    u,v = out-radius+edge,np.abs(t-length/2)-length/2+edge
    return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-edge


def polygon(px,py,outline):
    """Signed distance to a closed outline in a plane."""
    q = np.stack((px,py),-1)
    v = np.asarray(outline,float)
    d = np.full(len(q),1e9)
    sign = np.ones(len(q))
    for a,b in zip(v,np.roll(v,1,0)):
        e = b-a
        w = q-a
        t = np.clip((w@e)/(e@e),0,1)
        gap = w-t[:,None]*e
        d = np.minimum(d,(gap*gap).sum(1))
        c = np.stack((q[:,1]>=a[1],q[:,1]<b[1],e[0]*w[:,1]>e[1]*w[:,0]))
        flip = c.all(0)|(~c).all(0)
        sign = np.where(flip,-sign,sign)
    return sign*np.sqrt(d)


def frame(p,at,half,rim=.0024,turn=None):
    """A flat oblong buckle with the strap's slot through it."""
    x,y,z = half
    return np.maximum(slab(p,at,half,.0014,turn),-slab(p,at,(x-rim,y-rim,z*3),.0010,turn))


def strap(p,points,width,thick,out,edge=.0008):
    """Webbing laid along points. `out` gives the way it faces at each one."""
    points = np.asarray(points,float)
    d = None
    for i,(a,b) in enumerate(zip(points,points[1:])):
        along = b-a
        length = np.linalg.norm(along)
        along = along/length
        face = np.asarray(out[i] if np.ndim(out[0]) else out,float)
        face = face-along*(face@along)
        face /= np.linalg.norm(face)
        across = np.cross(along,face)
        q = p-(a+b)/2
        # Overrun each length a little so the joints stay shut on a curve.
        q = np.stack((np.abs(q@along)-length/2-thick*.6,np.abs(q@across)-width/2,np.abs(q@face)-thick/2),1)+edge
        s = np.linalg.norm(np.maximum(q,0),axis=1)+np.minimum(q.max(1),0)-edge
        d = s if d is None else np.minimum(d,s)
    return d


def plate(p,outline,half,r=.0012,cx=0):
    """An outline seen from the side (z forward to back, y up), cut from stock
    `half` thick each way about x = cx."""
    o = np.asarray(outline,float)
    far = beyond(p,(cx-half,o[:,1].min(),o[:,0].min()),(cx+half,o[:,1].max(),o[:,0].max()))
    if far is not None:
        return far
    u = polygon(p[:,2],p[:,1],outline)+r
    v = np.abs(p[:,0]-cx)-half+r
    return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-r


def turned(axis,degrees_):
    """Rows of a rotation, for `turn` arguments: q = (p - c) @ turned(...)."""
    a = radians(degrees_)
    c,s = cos(a),sin(a)
    return np.array({"x":((1,0,0),(0,c,-s),(0,s,c)),"y":((c,0,s),(0,1,0),(-s,0,c)),"z":((c,-s,0),(s,c,0),(0,0,1))}[axis],float)


def shaded(v,f):
    """Area-weighted vertex normals and curvature, -1 in a crease, 1 on an edge."""
    from scipy.sparse import coo_matrix
    a,b,c,d = v[f].transpose(1,0,2)
    face = np.cross(c-a,d-b)
    n = np.zeros_like(v)
    for k in range(4):
        np.add.at(n,f[:,k],face)
    n /= np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-12)
    i = np.concatenate([f[:,k] for k in range(4)]+[f[:,(k+1)%4] for k in range(4)])
    j = np.concatenate([f[:,(k+1)%4] for k in range(4)]+[f[:,k] for k in range(4)])
    link = coo_matrix((np.ones(len(i)),(i,j)),(len(v),len(v))).tocsr()
    link.data[:] = 1
    weight = np.maximum(np.asarray(link.sum(1)).ravel(),1)[:,None]
    q = v.copy()
    for _ in range(3):
        q = .4*q+.6*(link@q)/weight
    size = np.sqrt(np.median(np.linalg.norm(face,axis=1))/2)
    bend = ((v-q)*n).sum(1)/size
    for _ in range(2):
        bend = .5*bend+.5*(link@bend)/weight[:,0]
    return n,np.clip(bend*1.6,-1,1)


class Look:
    """How one material takes light and wear. `cloth` is a colour or a print.
    `kind` tells the game's rain and dirt what they fall on: 0 is skin, .5
    anything that soaks and 1 anything that sheds."""
    def __init__(self,cloth,rough=.9,metal=0,wear=.3,dust=.12,grain=.05,bare="8d8a84",kind=None):
        self.cloth,self.rough,self.metal = cloth,rough,metal
        self.wear,self.dust,self.grain,self.bare = wear,dust,grain,bare
        self.kind = kind if kind is not None else .5 if rough>=.8 and not metal else 1


def paint(p,n,bend,label,looks,seed=0,ground="8f7d62"):
    """Colour, roughness and metal for every point of a sculpt."""
    rgb,rough,metal = np.zeros((len(p),3)),np.zeros(len(p)),np.zeros(len(p))
    broad,fine = noise(p,22,seed,2),noise(p,170,seed+1,2)
    side = np.abs(n).argmax(1)
    for k in np.unique(label):
        at = label==k
        look = looks[STUFF[k]]
        q,s = p[at],side[at]
        if isinstance(look.cloth,str):
            c = np.broadcast_to(tone(look.cloth),(at.sum(),3)).copy()
        else:
            # Cut the print to each face the way a sewn panel would be.
            shift = np.random.default_rng(seed*31+k).uniform(0,REPEAT,(3,2))
            u = np.where(s==0,q[:,2],q[:,0])+shift[s,0]
            w = np.where(s==1,q[:,2],q[:,1])+shift[s,1]
            c = look.cloth[(-w/REPEAT*PRINT).astype(int)%PRINT,(u/REPEAT*PRINT).astype(int)%PRINT].copy()
        c *= (1+look.grain*fine[at]+.07*broad[at])[:,None]
        b = bend[at]
        edge = np.clip(b*1.5-.12+.35*fine[at]*look.wear,0,1)*look.wear
        if look.metal or look.bare!="8d8a84":
            # Finish rubs through on the corners.
            worn = np.clip(edge*1.7-.35,0,1)[:,None]
            c = c*(1+.35*edge[:,None])*(1-worn)+tone(look.bare)*worn
            metal[at] = np.maximum(look.metal,worn[:,0])
        else:
            c = c*(1+.45*edge[:,None])+.03*edge[:,None]
        c *= (1-.42*np.clip(-b*1.2,0,1))[:,None]
        d = np.clip(look.dust*(1+1.3*broad[at]+.6*np.clip(-b,0,1)+.5*np.clip(n[at,1],0,1)),0,.8)[:,None]
        rgb[at] = c*(1-d)+tone(ground)*d
        rough[at] = np.clip(look.rough+.06*fine[at]-.10*edge+.25*d[:,0]*(1-look.rough),.04,1)
    return np.clip(rgb,0,1),rough,metal


class Piece:
    """One item of kit: a detailed source and the game meshes it is baked onto.
    A tube of cloth keeps its own ring grid and sheet, everything else is a
    sculpt that is thinned out and unwrapped here."""
    def __init__(self,name,sculpt=None,lo=None,hi=None,step=.0015,tris=400,far=60,density=1.,cage=.006,detail=None,looks=None,version=1,unbend=None,crop=None,trim=None,laid=None):
        self.name,self.sculpt,self.lo,self.hi,self.step = name,sculpt,lo,hi,step
        # A piece sculpted in a pose: how to lay it back on the skeleton.
        self.unbend = unbend
        # A plane, as a point and the way it faces, beyond which nothing is
        # ever seen, and a last exact touch to each thinned mesh.
        self.crop,self.trim = crop,trim
        # Or both game meshes made by hand, as corners and triangles: called
        # with True for the close one.
        self.laid = laid
        self.tris,self.far,self.density,self.cage = tris,far,density,cage
        # `version` moves on when a helper that a sculpt calls has changed.
        self.detail,self.looks,self.version = detail,looks,version

    def build(self,looks,dye=0):
        looks = {**looks,**(self.looks or {})}
        tag = self.name.replace(" ","-")
        source = inspect.getsource(self.sculpt)
        # A sculpt made by another function depends on what it was given.
        given = [repr(c.cell_contents) for c in self.sculpt.__closure__ or () if not callable(c.cell_contents)]
        def shape(plain,skin=None):
            def field(p):
                c = Clay(p,plain,skin)
                self.sculpt(c)
                return c
            return field
        def make():
            full = shape(False)
            v,f = nets(lambda p:full(p).d,self.lo,self.hi,self.step)
            used,label = np.unique(survey(lambda p:full(p).m,v),return_inverse=True)
            n,bend = shaded(v,f)
            lv,lf = np.empty((0,3)),np.empty((0,4),int)
            for skin in () if self.laid else ("hand","index") if self.unbend else (None,):
                plain = shape(True,skin)
                more,quads = nets(lambda p:plain(p).d,self.lo,self.hi,self.step*1.5)
                lv,lf = np.concatenate((lv,more)),np.concatenate((lf,quads+len(lv)))
            return dict(v=v,f=f,label=label,names=np.array([STUFF[k] for k in used]),n=n,bend=bend,lv=lv,lf=lf)
        d = cached("shape-"+tag,make,source,given,self.lo,self.hi,self.step,self.version)
        names = [str(k) for k in d["names"]]
        def colour():
            label = np.array([Clay.id(k) for k in names])[d["label"]]
            rgb,rough,metal = paint(d["v"],d["n"],d["bend"],label,looks,int(hashlib.sha1(tag.encode()).hexdigest()[:4],16))
            if self.detail:
                rgb,rough,metal = self.detail(d["v"],d["n"],d["bend"],label,rgb,rough,metal)
            return dict(rgb=rgb,rough=rough,metal=metal)
        inks = {k:(looks[k].cloth if isinstance(looks[k].cloth,str) else float(np.sum(looks[k].cloth[::97,::89])),
                   *(getattr(looks[k],a) for a in ("rough","metal","wear","dust","grain","bare"))) for k in names}
        tint = [inspect.getsource(self.detail)]+[repr(c.cell_contents) for c in self.detail.__closure__ or ()
                if not callable(c.cell_contents)] if self.detail else None
        d.update(cached(f"paint{dye or ''}-{tag}",colour,len(d["v"]),float(d["v"].sum()),inks,tint))
        self.data = d
        self.high = blend_object(self.name+" source",d["v"],d["f"])
        kind = np.array([looks[k].kind for k in names],float)[d["label"]]
        for name,value in (("Colour",np.column_stack((linear(d["rgb"]),np.ones(len(d["v"]))))),
                           ("Finish",np.column_stack((d["rough"],d["metal"],kind,np.ones(len(d["v"])))))):
            self.high.data.attributes.new(name,"FLOAT_COLOR","POINT").data.foreach_set("color",value.astype("f").ravel())
        self.high.data.materials.append(source_material())
        self.near = blend_object(self.name,*self.laid(True)) if self.laid else thin(self.cropped(blend_object(self.name,d["lv"],d["lf"])),self.tris)
        self.distant = None
        if self.far:
            name = self.name+"_LOD1"
            if self.laid:
                self.distant = blend_object(name,*self.laid(False))
            elif self.unbend:
                self.distant = thin(copy_object(self.near,name),self.far)
            else:
                kept = cached("far-"+tag,lambda:self.slimmed(lambda p:shape(True)(p).d),source,given,self.lo,self.hi,self.step,self.version,self.tris,self.far,self.crop)
                self.distant = blend_object(name,kept["v"],kept["f"])
        if self.trim:
            for obj in filter(None,(self.near,self.distant)):
                self.trim(obj)
        unwrap(self.near,self.density)
        return self

    def cropped(self,obj):
        if self.crop:
            mesh = bmesh.new()
            mesh.from_mesh(obj.data)
            (x,y,z),(a,b,c) = self.crop
            bmesh.ops.bisect_plane(mesh,geom=[*mesh.verts,*mesh.edges,*mesh.faces],plane_co=(x,-z,y),plane_no=(a,-c,b),clear_outer=True)
            mesh.to_mesh(obj.data)
            mesh.free()
        return obj

    def slimmed(self,field):
        """The mesh for 48 m and beyond. Collapsing the close one can tear a strap
        or a slack bag to scraps. Coarser grids of the same shape hold together,
        so make a few and keep the first unless another follows it much better."""
        close = scatter(self.near,20000)
        ways = [thin(copy_object(self.near,"Far"),self.far),
                thin(self.cropped(blend_object("Far",self.data["lv"],self.data["lf"])),self.far)]
        for k in (3,5,8):
            v,f = nets(field,self.lo,self.hi,self.step*k)
            if len(f):
                ways.append(thin(self.cropped(blend_object("Far",v,f)),self.far))
        # One that would not thin to the budget has to be that much closer.
        strays = [apart(close,scatter(obj,6000))*max(1,len(obj.data.polygons)/self.far)**2 for obj in ways]
        best = int(np.argmin(strays))
        best = best if strays[best]<.75*strays[0] else 0
        kept = dict(v=positions(ways[best]),f=corners(ways[best])[0].reshape(-1,3),stray=np.array(strays))
        for obj in ways:
            bpy.data.objects.remove(obj)
        return kept


def scatter(obj,n):
    """Points spread evenly over a triangle mesh."""
    tri = positions(obj)[corners(obj)[0].reshape(-1,3)]
    area = np.linalg.norm(np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0]),axis=1)
    rng = np.random.default_rng(1)
    pick = rng.choice(len(tri),n,p=area/area.sum())
    return np.einsum("nk,nkd->nd",rng.dirichlet((1,1,1),n),tri[pick])


def apart(a,b):
    """The mean gap between two sets of points, whichever way it is larger."""
    from scipy.spatial import cKDTree
    return max(np.mean(cKDTree(q).query(p)[0]**2)**.5 for p,q in ((a,b),(b,a)))


def put(obj,p):
    """Move an object's corners, given in game axes."""
    obj.data.vertices.foreach_set("co",np.column_stack((p[:,0],-p[:,2],p[:,1])).astype("f").ravel())
    obj.data.update()


def skins(obj):
    """The number of the closed skin that each corner belongs to."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    edges = np.empty(len(obj.data.edges)*2,"i")
    obj.data.edges.foreach_get("vertices",edges)
    a,b = edges.reshape(-1,2).T
    n = len(obj.data.vertices)
    return connected_components(coo_matrix((np.ones(len(a)),(a,b)),shape=(n,n)),directed=False)[1]


def lay_back(piece):
    """Undo the pose a piece was sculpted in and note which joints made it."""
    for obj in (piece.near,piece.distant):
        p,first,second,share = piece.unbend(positions(obj),skins(obj))
        put(obj,p)
        for name,value,kind in (("First",first,"INT"),("Second",second,"INT"),("Share",share,"FLOAT")):
            obj.data.attributes.new(name,kind,"POINT").data.foreach_set("value",value.astype("i" if kind=="INT" else "f"))


def copy_object(obj,name):
    out = obj.copy()
    out.data = obj.data.copy()
    out.name = out.data.name = name
    bpy.context.scene.collection.objects.link(out)
    return out


def select(*objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]


def thin(obj,tris):
    """Collapse to a triangle budget, keeping the outline."""
    count = sum(len(p.vertices)-2 for p in obj.data.polygons)
    if count>tris:
        mod = obj.modifiers.new("Thin","DECIMATE")
        mod.ratio = tris/count
        mod.use_collapse_triangulate = True
        select(obj)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    elif any(len(p.vertices)>3 for p in obj.data.polygons):
        mod = obj.modifiers.new("Thin","TRIANGULATE")
        select(obj)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    return obj


# ------------------------------------------------------- unwrap and packing

def corner_uv(obj):
    layer = obj.data.uv_layers["Paint"]
    uv = np.empty(len(layer.data)*2,"f")
    layer.data.foreach_get("uv",uv)
    return uv.reshape(-1,2).astype(float)


def set_uv(obj,uv):
    layer = obj.data.uv_layers.get("Paint") or obj.data.uv_layers.new(name="Paint")
    layer.data.foreach_set("uv",np.asarray(uv,"f").ravel())


def corners(obj):
    """Vertex and polygon index of every face corner, for a triangle mesh."""
    loops = np.empty(len(obj.data.loops),"i")
    obj.data.loops.foreach_get("vertex_index",loops)
    return loops,np.repeat(np.arange(len(obj.data.polygons)),[len(p.vertices) for p in obj.data.polygons])


def charts_of(v,tri,wide=.50,widest=.20,small=.0011):
    """Cut a surface into flat charts: grow each over neighbours that face its
    way, then give the scraps to the chart next door that can still see them."""
    n = np.cross(v[tri[:,1]]-v[tri[:,0]],v[tri[:,2]]-v[tri[:,0]])
    area = np.linalg.norm(n,axis=1)/2
    n = n/np.maximum(area[:,None]*2,1e-14)
    edges = {}
    for f,ids in enumerate(tri.tolist()):
        for a,b in ((0,1),(1,2),(2,0)):
            edges.setdefault((min(ids[a],ids[b]),max(ids[a],ids[b])),[]).append(f)
    near = [[] for _ in tri]
    for (a,b),faces in edges.items():
        if len(faces)==2:
            length = float(np.linalg.norm(v[a]-v[b]))
            near[faces[0]].append((faces[1],length))
            near[faces[1]].append((faces[0],length))
    chart = np.full(len(tri),-1)
    total = []
    for seed in np.argsort(-area):
        if chart[seed]>=0:
            continue
        k = len(total)
        mean = n[seed]*area[seed]
        chart[seed] = k
        queue = [int(seed)]
        while queue:
            f = queue.pop(0)
            for g,_ in near[f]:
                if chart[g]<0 and n[g]@mean>wide*np.linalg.norm(mean):
                    chart[g] = k
                    mean = mean+n[g]*area[g]
                    queue.append(g)
        total.append(mean)
    total = np.array(total)
    # Scraps, smallest first.
    size = np.bincount(chart,area,len(total))
    for k in np.argsort(size):
        if size[k]>small:
            break
        mine = np.flatnonzero(chart==k)
        beside = {}
        for f in mine:
            for g,length in near[f]:
                if chart[g]!=k:
                    beside[chart[g]] = beside.get(chart[g],0)+length
        for other in sorted(beside,key=beside.get,reverse=True):
            way = total[other]/max(np.linalg.norm(total[other]),1e-12)
            if (n[mine]@way).min()>widest:
                chart[mine] = other
                total[other] += total[k]
                size[other] += size[k]
                size[k] = 0
                break
    return np.unique(chart,return_inverse=True)[1],total,n,area


def crowded(q,order,cell=.0005):
    """Which triangles of a flat view fall on spots that others took before them."""
    q = (q-q.reshape(-1,2).min(0))/cell
    taken = np.zeros(np.ceil(q.reshape(-1,2).max(0)).astype(int)[::-1]+1,bool)
    out = np.zeros(len(q),bool)
    for i in order:
        a,b = np.floor(q[i].min(0)).astype(int),np.ceil(q[i].max(0)).astype(int)
        x,y = np.arange(a[0],b[0])+.5,np.arange(a[1],b[1])[:,None]+.5
        side = [(v[0]-u[0])*(y-u[1])-(v[1]-u[1])*(x-u[0]) for u,v in zip(q[i],np.roll(q[i],-1,0))]
        inside = (np.minimum.reduce(side)>0)|(np.maximum.reduce(side)<0)
        spot = taken[a[1]:b[1],a[0]:b[0]]
        out[i] = (spot&inside).sum()>2
        if not out[i]:
            spot |= inside
    return out


def unwrap(obj,density):
    """Lay a thinned sculpt out flat, in metres times its density."""
    v = positions(obj)
    tri = corners(obj)[0].reshape(-1,3)
    chart,_,n,area = charts_of(v,tri)
    uv = np.zeros((len(tri),3,2))
    views = [np.flatnonzero(chart==k) for k in range(chart.max()+1)]
    for k,at in enumerate(views):
        way = (n[at]*area[at][:,None]).sum(0)
        if np.linalg.norm(way)<1e-9:
            # A strap thinned to one sheet that faces both ways, or a sliver.
            way = n[at][area[at].argmax()]
        way = way/np.linalg.norm(way) if way.any() else np.array((0,0,1.))
        up = np.eye(3)[np.abs(way).argmin()]
        x = np.cross(up,way)
        x /= np.linalg.norm(x)
        y = np.cross(way,x)
        q = v[tri[at]]
        # Where a surface passes over itself, as a cord does over its bag, two
        # places can't share one spot of paint. The smaller part gets a view of
        # its own, so that the larger keeps no holes for others to be packed in.
        near = np.argsort((q@way).mean(1))
        spare = min((crowded(np.stack((q@x,q@y),-1),order) for order in (near,near[::-1])),key=lambda out:area[at][out].sum())
        if spare.any():
            views.append(at[spare])
            at,q = at[~spare],q[~spare]
        # Stand each chart apart so the packer sees it as an island.
        uv[at] = np.stack((q@x,q@y),-1)*density+(k*10.,0)
    set_uv(obj,uv.reshape(-1,2))
    obj.data.materials.clear()


def islands(obj):
    """Label each triangle with its flat chart."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    loops,face = corners(obj)
    uv = corner_uv(obj)
    key = np.unique(np.column_stack((loops,np.round(uv*2e5).astype(np.int64))),axis=0,return_inverse=True)[1].ravel()
    n = key.max()+1
    tri = key.reshape(-1,3)
    link = coo_matrix((np.ones(len(tri)*2),(np.r_[tri[:,0],tri[:,1]],np.r_[tri[:,1],tri[:,2]])),(n,n))
    return connected_components(link,directed=False)[1][tri[:,0]]


def carry_uv(near,far,slack=.002):
    """Give the distance version the close version's paint. Every chart is a
    straight projection, so its corners can be recomputed at any detail."""
    from scipy.spatial import cKDTree
    chart = islands(near)
    p,uv = positions(near),corner_uv(near).reshape(-1,3,2)
    tri = p[corners(near)[0]].reshape(-1,3,3)
    across = np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0])
    across /= np.maximum(np.linalg.norm(across,axis=1,keepdims=True),1e-12)
    # Spread sample points over each triangle by size, so a long one is found.
    mixes = np.array([(1/3,1/3,1/3),(.7,.15,.15),(.15,.7,.15),(.15,.15,.7),(.45,.45,.1),(.45,.1,.45),(.1,.45,.45)])
    spots = np.einsum("mk,tkd->tmd",mixes,tri).reshape(-1,3)
    tree = cKDTree(np.column_stack((spots,np.repeat(across,len(mixes),0)*.03)))
    ft = positions(far)[corners(far)[0]].reshape(-1,3,3)
    fn = np.cross(ft[:,1]-ft[:,0],ft[:,2]-ft[:,0])
    fn /= np.maximum(np.linalg.norm(fn,axis=1,keepdims=True),1e-12)
    votes = tree.query(np.column_stack((np.einsum("mk,tkd->tmd",mixes,ft).reshape(-1,3),np.repeat(fn,len(mixes),0)*.03)))[1]
    votes = chart[votes//len(mixes)].reshape(-1,len(mixes))
    pick = np.array([np.bincount(v).argmax() for v in votes])
    out = np.zeros((len(ft),3,2))
    for k in np.unique(pick):
        at = chart==k
        x = np.column_stack((tri[at].reshape(-1,3),np.ones(at.sum()*3)))
        fit = np.linalg.lstsq(x,uv[at].reshape(-1,2),rcond=None)[0]
        q = ft[pick==k].reshape(-1,3)
        got = np.column_stack((q,np.ones(len(q))))@fit
        lo,hi = uv[at].reshape(-1,2).min(0),uv[at].reshape(-1,2).max(0)
        out[pick==k] = np.clip(got,lo-slack,hi+slack).reshape(-1,3,2)
    set_uv(far,out.reshape(-1,2))


STRIP = 1/INFANTRY.rows  # Kept free along the top of every sheet for flat samples.
CELLS = 1024            # The packer's grid across a sheet: two pixels, the least gap between charts.


def lay_out(pieces):
    """Fit every flat chart of every piece onto the army's one sheet, all at
    the scale they were drawn to. Returns the side of the sheet in metres."""
    charts = []
    for i,p in enumerate(pieces):
        uv = corner_uv(p.near)
        cloth = isinstance(p,Cloth)
        label = np.zeros(len(uv),int) if cloth else np.repeat(islands(p.near),3)
        for k in np.unique(label):
            at = np.flatnonzero(label==k)
            charts.append((i,at,level(uv[at]),4 if cloth else 3))
    same = hashlib.sha1(b"".join(np.round(q*1e5).astype("i4").tobytes() for _,_,q,_ in charts)).hexdigest()
    kept = cached("layout-"+pieces[0].name.split()[0],lambda:fill_sheet(charts),same)
    spots,cell = kept["spots"],float(kept["cell"])
    side = cell*CELLS
    new = [np.empty_like(corner_uv(p.near)) for p in pieces]
    for (i,at,q,_),(x,y,quarter) in zip(charts,spots):
        q = spin(q,quarter)
        new[i][at] = (q-q.min(0)+cell*(np.array((x,y))+1.5))/side
    for p,uv in zip(pieces,new):
        old = corner_uv(p.near)
        set_uv(p.near,uv)
        if p.distant and isinstance(p,Cloth):
            fit = np.linalg.lstsq(np.column_stack((old,np.ones(len(old)))),uv,rcond=None)[0]
            far = corner_uv(p.distant)
            set_uv(p.distant,np.column_stack((far,np.ones(len(far))))@fit)
        elif p.distant:
            carry_uv(p.near,p.distant,.002/side)
    return side


def fill_sheet(charts):
    """Shrink or grow the drawing until it just fills the sheet."""
    area = sum(np.prod(np.ptp(q,axis=0)) for _,_,q,_ in charts)
    cell,best = (area/.80)**.5/CELLS,None
    room = CELLS*(1-STRIP)
    for _ in range(5):
        spots,top = settle_charts(charts,cell)
        if top<=room and (best is None or cell<best[1]):
            best = spots,cell
        if best and top>room*.975:
            break
        cell *= max(.9,min(1.2,(top/room)**.5))*(1.004 if top>room else 1.001)
    return dict(spots=np.array(best[0]),cell=best[1])


def level(q):
    """Turn a chart so its tightest box is square to the sheet."""
    from scipy.spatial import ConvexHull, QhullError
    try:
        hull = q[ConvexHull(q).vertices]
    except (QhullError,ValueError):
        return q-q.min(0)
    best = None
    for a,b in zip(hull,np.roll(hull,-1,0)):
        d = (b-a)/max(np.linalg.norm(b-a),1e-12)
        r = q@np.array(((d[0],-d[1]),(d[1],d[0])))
        size = np.prod(np.ptp(r,axis=0))
        if best is None or size<best[0]-1e-12:
            best = size,r
    return best[1]-best[1].min(0)


def spin(q,quarter):
    """Quarter turns, never a mirror, so relief keeps its sense."""
    for _ in range(quarter):
        q = np.column_stack((-q[:,1],q[:,0]))
    return q


def settle_charts(charts,cell):
    """Drop charts, largest first, into the lowest gap that takes them."""
    from PIL import Image, ImageDraw
    from scipy.fft import irfft2, rfft2
    from scipy.ndimage import binary_dilation
    height = int(CELLS*1.5)
    full = np.zeros((height,CELLS),"f")
    spots,top = [None]*len(charts),0
    def mask(q,n):
        q = (q-q.min(0))/cell+1.5
        w,h = (np.ceil(q.max(0))+2).astype(int)
        img = Image.new("1",(int(w),int(h)))
        draw = ImageDraw.Draw(img)
        for face in q.reshape(-1,n,2):
            draw.polygon([(float(x),float(y)) for x,y in face],fill=1,outline=1)
        return np.asarray(img)
    order = sorted(range(len(charts)),key=lambda i:-np.prod(np.ptp(charts[i][2],axis=0)+cell*2))
    for i in order:
        _,_,q,n = charts[i]
        best = None
        size = np.ptp(q,axis=0)/cell
        if size.max()>16:
            now = rfft2(full,workers=HANDS)
            for quarter in range(4 if n==3 else 2):
                m = mask(spin(q,quarter),n)
                h,w = m.shape
                if w>CELLS:
                    continue
                hit = irfft2(now*np.conj(rfft2(m.astype("f"),full.shape,workers=HANDS)),full.shape,workers=HANDS)
                free = hit[:height-h,:CELLS-w+1]<.5
                rows = free.any(1)
                y = int(rows.argmax())
                if rows[y]:
                    x = int(free[y].argmax())
                    if best is None or (y+h,x)<best[0]:
                        best = (y+h,x),x,y,quarter,m
        else:
            total = np.pad(full.cumsum(0).cumsum(1),((1,0),(1,0)))
            for quarter in range(2):
                m = mask(spin(q,quarter),n)
                h,w = m.shape
                hit = total[h:,w:]-total[:-h,w:]-total[h:,:-w]+total[:-h,:-w]
                free = hit<.5
                rows = free.any(1)
                y = int(rows.argmax())
                if rows[y]:
                    x = int(free[y].argmax())
                    if best is None or (y+h,x)<best[0]:
                        best = (y+h,x),x,y,quarter,m
        if best is None:
            return spots,height
        (end,_),x,y,quarter,m = best
        # One spare cell round each chart keeps its neighbours' colour out.
        m = binary_dilation(np.pad(m,1))
        a,b = max(y-1,0),max(x-1,0)
        block = full[a:y-1+m.shape[0],b:x-1+m.shape[1]]
        block[:] = np.maximum(block,m[a-y+1:a-y+1+block.shape[0],b-x+1:b-x+1+block.shape[1]])
        spots[i] = x,y,quarter
        top = max(top,end)
    return spots,top


# ---------------------------------------------------------------- the bake

def source_material():
    mat = bpy.data.materials.get("Source")
    if mat:
        return mat
    mat = bpy.data.materials.new("Source")
    mat.use_nodes = True
    t = mat.node_tree
    t.nodes.clear()
    colour,finish = t.nodes.new("ShaderNodeAttribute"),t.nodes.new("ShaderNodeAttribute")
    colour.attribute_name,finish.attribute_name = "Colour","Finish"
    wire_passes(mat,colour.outputs["Color"],finish.outputs["Color"])
    return mat


def wire_passes(mat,colour,finish,height=None):
    """The three things a bake can ask a source for."""
    t = mat.node_tree
    ao = t.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples,ao.only_local = 12,True
    ao.inputs["Distance"].default_value = .045
    split = t.nodes.new("ShaderNodeSeparateColor")
    t.links.new(finish,split.inputs[0])
    mask = t.nodes.new("ShaderNodeCombineColor")
    t.links.new(ao.outputs["AO"],mask.inputs[0])
    t.links.new(split.outputs[0],mask.inputs[1])
    t.links.new(split.outputs[1],mask.inputs[2])
    glow = t.nodes.new("ShaderNodeEmission")
    glow.name = "colour"
    t.links.new(colour,glow.inputs[0])
    for name,value in (("mask",mask.outputs[0]),("kind",split.outputs[2])):
        other = t.nodes.new("ShaderNodeEmission")
        other.name = name
        t.links.new(value,other.inputs[0])
    body = t.nodes.new("ShaderNodeBsdfPrincipled")
    body.name = "normal"
    t.links.new(colour,body.inputs["Base Color"])
    t.links.new(split.outputs[0],body.inputs["Roughness"])
    t.links.new(split.outputs[1],body.inputs["Metallic"])
    if height:
        bump = t.nodes.new("ShaderNodeBump")
        bump.inputs["Distance"].default_value = 1
        t.links.new(height,bump.inputs["Height"])
        t.links.new(bump.outputs[0],body.inputs["Normal"])
        t.links.new(bump.outputs[0],ao.inputs["Normal"])
    out = t.nodes.new("ShaderNodeOutputMaterial")
    out.name = "out"
    t.links.new(body.outputs[0],out.inputs[0])


def expose(name):
    for mat in bpy.data.materials:
        if mat.use_nodes and "out" in mat.node_tree.nodes and "mask" in mat.node_tree.nodes:
            t = mat.node_tree
            t.links.new(t.nodes[name].outputs[0],t.nodes["out"].inputs[0])


def picture(name,pixels_,data=True,float_=False):
    h,w = pixels_.shape[:2]
    img = bpy.data.images.new(name,w,h,alpha=False,float_buffer=float_,is_data=data)
    rgba = np.ones((h,w,4),"f")
    rgba[...,:pixels_.shape[2]] = pixels_
    img.pixels.foreach_set(rgba.ravel())
    img.update()
    return img


class Cloth:
    """A draped ring grid with its drawn sheet. `density` is its share of the
    army's sheet against its real size: an army with many plain garments
    draws them smaller than its kit."""
    cage = .014
    def __init__(self,name,grid,sheet,near,far,crease=.35,density=1.):
        self.name,self.grid,self.sheet = name,grid,sheet
        self.rows,self.distant_rows,self.crease,self.density = near,far,crease,density

    def build(self,looks=None,dye=0):
        from scipy.ndimage import gaussian_filter, map_coordinates
        sheet = self.sheet
        r,s = self.grid.shape[0]*2,self.grid.shape[1]*2
        p = refine(self.grid,r,s)
        wrap = ("nearest","wrap")
        soft = np.stack([gaussian_filter(p[...,k],(7,7),mode=wrap) for k in range(3)],-1)
        # The solver rounds folds off. Give their crests back.
        p = p+self.crease*(p-np.stack([gaussian_filter(p[...,k],(4,4),mode=wrap) for k in range(3)],-1))
        def normal(q):
            du = np.roll(q,-1,1)-np.roll(q,1,1)
            dv = np.gradient(q,axis=0)
            n = np.cross(du,dv)
            return n/np.maximum(np.linalg.norm(n,axis=-1,keepdims=True),1e-9)
        n = normal(p)
        if ((n*(p-p.mean(1,keepdims=True))).sum(-1)).mean()<0:
            n = -n
        def on_sheet(field,rows,cols):
            v = np.linspace(0,sheet.h-1,rows)[:,None].repeat(cols,1)
            u = (np.arange(cols)*sheet.w/cols)[None].repeat(rows,0)
            return map_coordinates(field,(v,u),order=1,mode="grid-wrap")
        p = p+n*on_sheet(sheet.raised,r,s)[...,None]
        # Crests fade and rub, valleys hold dirt.
        ridge = ((p-soft)*n).sum(-1)
        v = np.linspace(0,r-1,sheet.h)[:,None].repeat(sheet.w,1)
        u = (np.arange(sheet.w)*s/sheet.w)[None].repeat(sheet.h,0)
        ridge = map_coordinates(ridge,(v,u),order=1,mode="grid-wrap")
        colour = sheet.colour*(1+.17*np.tanh(ridge/.0022))[...,None]
        self.size = np.array((sheet.width,sheet.height))
        def ring_mesh(name,q,rings):
            rows,cols = q.shape[:2]
            a,b = np.meshgrid(np.arange(rows-1),np.arange(cols),indexing="ij")
            f = tube_faces(rows,cols)
            quad = np.stack((np.stack((b,a),-1),np.stack((b+1,a),-1),np.stack((b+1,a+1),-1),np.stack((b,a+1),-1)),-2).reshape(-1,2).astype(float)
            uv = np.column_stack((quad[:,0]/cols*sheet.width,rings[quad[:,1].astype(int)]*sheet.height))
            obj = blend_object(name,q.reshape(-1,3),f,uv=uv)
            return obj
        self.high = ring_mesh(self.name+" source",p,np.linspace(0,1,r))
        mat = bpy.data.materials.new(self.name+" cloth")
        mat.use_nodes = True
        t = mat.node_tree
        t.nodes.clear()
        def tex(img):
            node = t.nodes.new("ShaderNodeTexImage")
            node.image,node.interpolation = img,"Cubic" if img.is_float else "Linear"
            return node.outputs[0]
        coords = t.nodes.new("ShaderNodeUVMap")
        coords.uv_map = "Paint"
        scale = t.nodes.new("ShaderNodeVectorMath")
        scale.operation = "MULTIPLY"
        scale.inputs[1].default_value = (1/sheet.width,1/sheet.height,1)
        t.links.new(coords.outputs[0],scale.inputs[0])
        outs = [tex(picture(self.name+" colour",linear(np.clip(colour,0,1)),float_=True)),
                tex(picture(self.name+" finish",np.stack((sheet.rough,sheet.metal,np.full(sheet.rough.shape,.5)),-1))),
                tex(picture(self.name+" relief",np.repeat(sheet.relief[...,None],3,-1),float_=True))]
        for o in outs:
            t.links.new(scale.outputs[0],o.node.inputs[0])
        wire_passes(mat,*outs)
        self.high.data.materials.append(mat)
        def light(name,rows):
            rings,cols = rows
            at = np.asarray(rings) if np.ndim(rings) else np.linspace(0,1,rings)
            smooth = np.stack([gaussian_filter(p[...,k],(r/len(at)*.30,s/cols*.30),mode=wrap) for k in range(3)],-1)
            v = (at*(r-1))[:,None].repeat(cols,1)
            u = (np.arange(cols)*s/cols)[None].repeat(len(at),0)
            q = np.stack([map_coordinates(smooth[...,k],(v,u),order=1,mode="grid-wrap") for k in range(3)],-1)
            # Left and right limbs run opposite ways round. Both have to face out.
            obj = flip_if_inside(ring_mesh(name,q,at))
            height = np.repeat(sheet.low+at*sheet.height,cols)
            obj.data.attributes.new("Height","FLOAT","POINT").data.foreach_set("value",height.astype("f"))
            set_uv(obj,corner_uv(obj)*self.density)
            return obj
        flip_if_inside(self.high)
        self.near = light(self.name,self.rows)
        self.distant = light(self.name+"_LOD1",self.distant_rows)
        return self


def flip_if_inside(obj):
    p = positions(obj)
    quad = np.empty(len(obj.data.loops),"i")
    obj.data.loops.foreach_get("vertex_index",quad)
    a,b,c,d = p[quad.reshape(-1,4)].transpose(1,0,2)
    if (np.cross(c-a,d-b)*((a+c)/2-p.mean(0))).sum()<0:
        obj.data.flip_normals()
    return obj


SAMPLE = .30            # Metres of real cloth in one flat sample.
SAMPLED = {"sleeve":"cloth","rail":"hardware","pack":"gear","boot":"suede","shaft":"canvas","weapon":"receiver"}


def samples(looks,size):
    """The strip along the top of a sheet, one square of each fabric: colour,
    normal and mask, first row uppermost."""
    from scipy.ndimage import gaussian_filter
    n = size//INFANTRY.columns
    at = (np.arange(n)+.5)/n*SAMPLE
    x,y = np.meshgrid(at,at[::-1])
    out = [],[],[]
    for i,name in enumerate(FABRICS):
        key = name if name in looks else SAMPLED[name]
        soaks = looks[key].kind==.5
        p = np.stack((x+i*.71,y+i*.37,np.zeros_like(x)),-1)
        # Slack cloth falls in shallow folds, hard kit only has its casting.
        h = .0050*noise(p*np.array((1,.42,1)),13,i,2)+.0003*noise(p,210,i+5,1) if soaks else .0002*noise(p,70,i,2)
        down,across = np.gradient(h,SAMPLE/n)
        normal = np.stack((-across,down,np.ones_like(h)),-1)
        normal /= np.linalg.norm(normal,axis=-1,keepdims=True)
        bend = (h-gaussian_filter(h,n/9))/.0040
        cut = lambda seed:paint(p.reshape(-1,3),np.tile((0.,0.,-1.),(n*n,1)),bend.ravel(),np.full(n*n,Clay.id(key)),looks,seed)
        seed,cloth = 97+i,looks[key].cloth
        if np.ndim(cloth)>1:
            # A small cut can fall on one ink. Take one as light as the bolt.
            seed = min(range(seed,seed+320,16),key=lambda k:np.abs(cut(k)[0].mean(0)-cloth.mean((0,1))*.88-tone("8f7d62")*.12).sum())
        rgb,rough,metal = cut(seed)
        out[0].append(rgb.reshape(n,n,3))
        out[1].append(normal*.5+.5)
        out[2].append(np.stack((np.clip(1+.35*bend,.6,1),rough.reshape(n,n),metal.reshape(n,n),np.full((n,n),looks[key].kind)),-1))
    return [np.concatenate(row,1) for row in out]


APART = 3.              # Between two pieces while they are baked.


def owners(low,size):
    """The piece that every texel of the sheet belongs to, or -1."""
    from PIL import Image, ImageDraw
    mesh = low.data
    at = np.empty(len(mesh.polygons)*3,"f")
    mesh.polygons.foreach_get("center",at)
    column,row = np.rint((at.reshape(-1,3)[:,:2]+np.array(low.matrix_world.translation)[:2]-(0,20))/APART).astype(int).T
    sheet = Image.new("I",(size,size),-1)
    draw = ImageDraw.Draw(sheet)
    uv = (corner_uv(low)*(1,-1)+(0,1))*size
    for f,k in zip(mesh.polygons,(row*12+column).tolist()):
        draw.polygon([tuple(q) for q in uv[f.loop_start:f.loop_start+f.loop_total].tolist()],fill=k)
    return np.asarray(sheet)


def mend(sheet,owner):
    """A ray that starts inside something standing proud finds nothing, or the
    back of a surface. Those texels take what lies round them on the same
    piece. The bare sheet between the charts takes the nearest one, or it would
    darken a soldier as he gets smaller."""
    from scipy.ndimage import distance_transform_edt
    from scipy.spatial import cKDTree
    kind = sheet["kind"]
    blind = (kind[...,0]-kind[...,1]>.5)|(sheet["normal"][...,2]<.5)
    for k in np.unique(owner[blind&(owner>=0)]):
        good,bad = (np.argwhere((owner==k)&which) for which in (~blind,blind))
        near = good[cKDTree(good).query(bad,k=9)[1]]
        to = tuple(bad.T)
        for name in ("colour","mask","kind"):
            sheet[name][to] = np.median(sheet[name][near[...,0],near[...,1]],1)
        sheet["normal"][to] = .5,.5,1
        blind[to] = False
    from_ = tuple(distance_transform_edt(blind,return_distances=False,return_indices=True))
    for name in sheet:
        sheet[name] = sheet[name][from_]


def bake(pieces,looks,size,path,maps=("colour","normal","mask")):
    """Project every source onto its game mesh, all on one sheet. The pieces
    stand apart so none catches another's rays, and each has its own cage."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.use_denoising = False
    scene.render.use_persistent_data = True
    scene.render.threads_mode = "FIXED"
    scene.render.threads = HANDS
    for obj in bpy.data.objects:
        obj.hide_render = True
    targets,reach = [],[]
    for i,p in enumerate(pieces):
        p.high.location = (i%12)*APART,(i//12)*APART+20,0.
        p.high.hide_render = False
        t = copy_object(p.near,p.name+" target")
        t.location = p.high.location
        targets.append(t)
        reach.append(np.full(len(t.data.vertices),p.cage))
    select(*targets)
    bpy.ops.object.join()
    low = bpy.context.view_layer.objects.active
    low.name = "Low"
    cage = copy_object(low,"Cage")
    n,v = np.empty(len(low.data.vertices)*3,"f"),np.empty(len(low.data.vertices)*3,"f")
    low.data.vertex_normals.foreach_get("vector",n)
    low.data.vertices.foreach_get("co",v)
    cage.data.vertices.foreach_set("co",v+n*np.repeat(np.concatenate(reach),3).astype("f"))
    cage.data.update()
    low.hide_render = False
    for flag in ("visible_diffuse","visible_glossy","visible_shadow","visible_transmission","visible_camera"):
        setattr(low,flag,False)
    mat = bpy.data.materials.new("target")
    mat.use_nodes = True
    node = mat.node_tree.nodes.new("ShaderNodeTexImage")
    mat.node_tree.nodes.active = node
    low.data.materials.clear()
    low.data.materials.append(mat)
    # Blender casts each texel's ray once per source, so make them one source.
    select(*[p.high for p in pieces])
    bpy.ops.object.join()
    select(low,pieces[0].high)
    start = time.time()
    sheet = {}
    for name in ("colour","normal","mask","kind"):
        img = bpy.data.images.new(name,size,size,alpha=False,is_data=name!="colour")
        # No finish is magenta: it marks what no ray reached.
        img.generated_color = {"normal":(.5,.5,1,1),"kind":(1,0,1,1)}.get(name,(0,0,0,1))
        node.image = img
        expose(name)
        scene.cycles.samples = {"mask":4,"kind":1}.get(name,2)
        bpy.ops.object.bake(type="NORMAL" if name=="normal" else "EMIT",use_selected_to_active=True,
                            use_cage=True,cage_object=cage.name,max_ray_distance=.05,use_clear=False,
                            margin=max(2,size//700),margin_type="EXTEND",normal_space="TANGENT")
        value = np.empty(size*size*4,"f")
        img.pixels.foreach_get(value)
        sheet[name] = value.reshape(size,size,4)[::-1,:,:3]
        bpy.data.images.remove(img)
        print("baked",name,round(time.time()-start,1),flush=True)
    mend(sheet,owners(low,size))
    # Dirt and lost light gather where the sky can't reach.
    dim = linear(sheet["colour"])*(1-.45*(1-sheet["mask"][...,:1]))
    sheet["colour"] = encoded(dim)
    sheet["mask"] = np.concatenate((sheet["mask"],sheet.pop("kind")[...,:1]),-1)
    strip = dict(zip(("colour","normal","mask"),samples(looks,size)))
    from PIL import Image
    for name in maps:
        value = sheet[name]
        value[:strip[name].shape[0]] = strip[name][...,:value.shape[2]]
        Image.fromarray((value*255+.5).clip(0,255).astype("u1")).save(
            path.with_name(path.name+{"colour":"","normal":"_Normal","mask":"_Mask"}[name]+".png"))
    for obj in (low,cage,pieces[0].high):
        bpy.data.objects.remove(obj)
    expose("normal")


LIBRARY,CREWS = (Path(__file__).with_name(name+".blend") for name in ("Soldiers","Crews"))


def store(pieces,library=LIBRARY):
    """Keep one army's finished game meshes. Leave the other armies' alone, and
    what is still borrowed from the soldiers before these: its name starts with Old."""
    army = pieces[0].name.split()[0]+" "
    keep = []
    if library.exists():
        with bpy.data.libraries.load(str(library)) as (found,wanted):
            wanted.objects = [name for name in found.objects if not name.startswith(army)]
        keep = list(wanted.objects)
    for p in pieces:
        if getattr(p,"unbend",None):
            lay_back(p)
        for obj in (p.near,p.distant):
            if obj:
                obj.data.materials.clear()
                keep.append(obj)
    bpy.data.libraries.write(str(library),set(keep),fake_user=True,compress=True)


def make(army,size,folder,who="kit"):
    """Everything one army wears and carries, or its vehicle `crews` or special
    teams (`specials`) do: sculpt, lay out, bake and keep. Then its clothes in
    their other dyes, which are only a new colour sheet each, with a B or a C
    after the army's name."""
    import kit
    import uniform
    from importlib import import_module
    sheets,library = {"kit":(SHEETS,LIBRARY),"crews":(uniform.CREWS,CREWS),"specials":(uniform.TEAMS,Path(__file__).with_name(f"Teams_{army}.blend"))}[who]
    path = folder/sheets[army].name
    for dye in range(kit.DYES.get(army,1) if who=="kit" else 1):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        draw = getattr(import_module(who),army)
        pieces,looks = draw(dye) if dye else draw()
        for p in pieces:
            p.build(looks,dye)
        side = lay_out(pieces)
        if dye:
            bake(pieces,looks,size,path.with_name(path.name+"ABC"[dye]),("colour",))
            continue
        count = lambda level:sum(len(f.vertices)-2 for p in pieces if getattr(p,level) for f in getattr(p,level).data.polygons)
        print(f"{army}: {len(pieces)} pieces on {side:.2f} m, {size/side:.0f} pixels a metre; "
              f"{count('near')} triangles close, {count('distant')} far",flush=True)
        bake(pieces,looks,size,path)
        store(pieces,library)
