"""Debris after tracked vehicles pass. Run Art/bake.py flat_growth or name a model like Hedge_Torn.

Y up, +Z travel. Unity mirrors X. The renderer lays the local XZ plane on the bed.
"""
from math import atan2, cos, sin
from random import Random

import numpy as np
from mathutils import Vector

import autumn
import district
import valley
from falls import Debris, solids


def splinters(m,rng,p,direction,radius,count):
    """Strips of exposed heartwood still attached at one end."""
    for _ in range(count):
        a = Vector(p)+Vector((rng.uniform(-radius,radius),0,rng.uniform(-radius,radius)))
        b = a+Vector(direction)*rng.uniform(.5,1.4)+Vector((rng.uniform(-.08,.08),rng.uniform(.01,.07),0))
        if a.y<.15:
            b.y = min(b.y,.184)
        m.pipe(a,b,radius*rng.uniform(.21,.46),"birch" if m.atlas==valley.GROVE else "plank",.001,n=3)


def strip(m,a,b,r,tile):
    # Only the upper face of a crushed shoot is visible. Keep the stem at
    # the foot of its swatch, even when the branch is lying across the run.
    side = Vector((a.z-b.z,0,b.x-a.x)).normalized()*r
    i = len(m.verts)
    m.verts.extend((a-side,a+side,b+side,b-side))
    m.face((i,i+1,i+2,i+3),tile,[(0,1),(1,1),(1,0),(0,0)])


def press(p,hedge):
    x,y,z = p
    # Back branches splay sideways. The leading branches drag farther down the lane.
    x = x*(1 if hedge else .83)+.26*z
    if hedge:
        x = max(-1.94,min(1.94,x))
    return Vector((x,.083+.024*sin(3*x+4*y+z),.97*max(y,0)+.45*z))


def timber(m,s,hedge,lod,rng):
    # Recover the actual joints and tapers before rolling the stems onto the soil.
    sides = len(s.faces[0][0])
    rings = s.v.reshape(-1,sides,3)
    line = rings.mean(axis=1)
    radii = np.linalg.norm(rings-line[:,None],axis=2).mean(axis=1)
    path = [press(p,hedge) for p in line]
    root = line[0,1]<0 and len(line)>3
    if root and m.name.startswith("Sapling"):
        # The knife edge left at knee height has been driven forward too.
        cut = .45
        j = np.searchsorted(line[:,1],cut)
        lip = press(np.array([np.interp(cut,line[:,1],axis) for axis in line.T]),False)
        r = min(.07,radii[j])
        if lod==2:
            strip(m,Vector((0,.06,0)),path[-1],r,"bark")
            return
        m.tube([(0,-.04,0),(0,.09,.095),lip],[r*1.3,r,r*.78],"bark",6)
        path = [lip+Vector((.067,-.024,.1))]+path[j:]
        radii = np.r_[r,radii[j:]]
        splinters(m,rng,lip,(.02,.015,.21),r,2 if lod else 7)
        if not lod:
            splinters(m,rng,path[0],(-.09,0,-.13),r,4)
    elif root:
        if lod==2:
            return
        if lod==1:
            if hedge:
                # Broken lengths criss-cross below the leaves.
                path[0].y = .031
                path[-1] = path[0].lerp(path[-1],rng.uniform(.43,.88))
                path[-1].x = max(-1.94,min(1.94,path[-1].x+rng.uniform(-.43,.43)))
            strip(m,path[0],path[-1],.043,"bark")
            return
        path[0].y = -.04
        if rng.random()<.6:
            splinters(m,rng,path[1],(.02,.02,.19),.034,2)
    elif lod:
        if sides<7:
            return
        path,radii = path[::2]+path[-1:],np.r_[radii[::2],radii[-1]]
    m.tube(path,radii.tolist(),s.tile,3 if lod else min(6,sides))


def foliage(m,leaves,hedge,lod,rng):
    # Thin the same fallen sprays for both distance meshes. Preserve their
    # order along the hedge so each stool contributes at play height.
    distant = 4 if hedge else 10 if m.name.startswith("Sapling") else 6
    mat = hedge and lod==1
    count = (len(leaves),38 if mat else 32,distant)[lod]
    for i in range(count):
        s = leaves[int((i+.5)*len(leaves)/count)]
        a,b = (press(p,hedge) for p in s.v.reshape(2,2,3).mean(axis=1))
        yaw = atan2(b.x-a.x,b.z-a.z)
        length = np.linalg.norm(s.v[3]-s.v[0])
        if mat:
            # Small cutouts lose their leaves at play height. Lay broader
            # clumps back over the stems instead of scattering their tips.
            length = max(.92,length*2.4)
        elif lod==2:
            length = 1.87 if hedge else 1.26
        else:
            length *= .79 if not lod else 1.58
        center = a.lerp(b,.5)
        # Some tips tear free and skid beyond the crown. Keep the torn leaves
        # low and tilt every card clear of the ground and its neighbours.
        drag = .5+.5*sin(6*center.x+.8*center.z)
        center.z += (.45*drag-.28) if mat else .1+.43*drag
        if not mat and lod<2 and rng.random()<.37:
            center += Vector((rng.uniform(-.31,.31),0,rng.uniform(-.15,1.12)))
            length *= rng.uniform(.43,.85)
            yaw = rng.uniform(-.74,.74)
        center.y = rng.uniform(.052,.13)
        d = Vector((sin(yaw)*length,rng.uniform(-.054,.054),cos(yaw)*length))*.5
        if hedge:
            bound = 2.08-abs(d.x)-.88*abs(d.z)
            center.x = max(-bound,min(bound,center.x))
        strip(m,center-d,center+d,length*.44,s.tile)


def fence(m,parts,rng):
    rails = [s for s in parts if s.hi[0]-s.lo[0]>3]
    for s in parts:
        x,y,z = (s.hi+s.lo)*.5
        w,h,d = s.hi-s.lo
        if s.lo[1]<-.12:
            # Only the sheared foot stays on the fence line.
            foot = Vector((x,.083,0))
            m.pipe((foot.x,-.12,0),foot,.076,s.tile,.07,"plank",n=5)
            for v in m.verts[-5:]:
                v.y += .015*sin(14*v.x+21*v.z)
            skid = rng.uniform(.34,1.2)
            m.pipe((x*.9,.062,skid),(x*rng.uniform(.5,.91),.055,skid+s.hi[1]),.062,s.tile,.05,n=5)
            splinters(m,rng,foot,(-.048*x,.024,.24),.056,3)
        elif s in rails:
            # Pull each broken half along a track. The centre pair cross,
            # while the extra paddock boards slide along their outer edges.
            offset = (rails.index(s)+.5)/len(rails)-.5
            split = rng.uniform(.24,.63)*(1 if offset<0 else -1)
            for side in (-1,1):
                lane = .76*side+1.44*offset
                a = Vector((lane+rng.uniform(-.18,.18),.054,rng.uniform(.34,1.46)))
                angle = (.43 if offset<0 else -.36) if side<0 else rng.uniform(-.37,.12)
                angle += rng.uniform(-.16,.16)
                if abs(offset)>.3:
                    angle *= .2
                b = a+Vector((sin(angle),0,cos(angle)))*(w*.5-side*split)
                b.y = .054 if offset<0 else .116
                start = len(m.verts)
                m.bar(a,b,min(.135,h),min(.081,d),s.tile)
                for v in m.verts[start+4:]:
                    v += (b-a).normalized()*rng.uniform(-.11,.055)
                splinters(m,rng,b,(b-a).normalized()*.28,.042,1 if s.tile=="plank" else 2)
        elif h>.78:
            # Loose clumps keep the palings’ pointed tops and grain.
            pile = -1 if x<-.66 else 1 if x>.31 else 0
            heel = .43*x+.61*pile+rng.uniform(-.19,.19)
            drift = -.24*pile+rng.uniform(-.36,.36)
            skid = (.55 if not pile else 1.18+.14*pile)+rng.uniform(-.24,.24)
            s.faces = [f for f in s.faces[1:-1] if np.mean(s.v[list(f[0]),2])<z+.001]
            s.v = np.array([(u-x+heel+v*drift,.026+v*(.065+.084*drift)-t+z,skid+v) for u,v,t in s.v])
            s.copy(m)
        elif s.tile=="rust":
            m.block((x*rng.uniform(.51,.96),.018,y+rng.uniform(-.12,.3)),(.066,.021,.158),"rust")


def torn(hedge):
    """Pivot on the seam, Unity +X into the opening. Only the standing side carries tall wood."""
    m = Debris("Hedge_Torn",hedge.atlas)
    rng = Random(m.name)
    for s in solids(hedge):
        if s.lo[1]>=-.12 or s.lo[0]>-1.34:
            continue
        roots = s.v.reshape(-1,5,3).mean(axis=1)
        p = Vector((.072,.143,roots[2,2]))
        q = Vector((.205,roots[-1,1]*.72,roots[-1,2]))
        m.tube([(.18,-.08,roots[0,2]),p,q],[.045,.036,.019],"bark",4)
        splinters(m,rng,q,(-.06,.17,.03),.029,3)
        m.pipe(p,(-.35,.045,p.z+.09),.024,"bark",.005,n=4)
    if not m.faces or any(v.y>.2 and v.x<0 for v in m.verts):
        raise ValueError("Torn hedge projects into the crossing")
    return m


def seam(m,roots):
    # The laid bottom branches meet at the survey joint even when the
    # neighbouring bay was hit in the opposite direction.
    for sign in (-1,1):
        root = max(roots,key=lambda p: sign*p.x)
        strip(m,root,Vector((sign*2.025,.037,0)),.036,"bark")


def flatten(source):
    rail = source.atlas==district.VILLAGE
    hedge = source.name.startswith("Hedge")
    out = Debris(source.name+"_Flat",source.atlas)
    islands = list(solids(source))
    leaves = [s for s in islands if len(s.faces)==1 and s.faces[0][0][0]==0]
    wood = [s for s in islands if s.tile=="bark"]
    roots = [s for s in wood if s.lo[1]<-.12]
    for lod,original in enumerate([source] if rail else source.parts):
        m = out if not lod else out.joint("LOD"+str(lod),(0,0,0))
        rng = Random(source.name)
        if rail:
            fence(m,islands,rng)
        else:
            stems = roots if lod==2 else wood
            if hedge and lod==1:
                stems = rng.sample(roots,4)
            for s in stems:
                timber(m,s,hedge,lod,rng)
            if hedge:
                seam(m,[press(s.v[:5].mean(axis=0),True) for s in roots])
            foliage(m,leaves,hedge,lod,rng)
        triangles = sum(len(f)-2 for f in m.faces)
        if not 0<triangles<=sum(len(f)-2 for f in original.faces) or max(v[1] for v in m.verts)>.2:
            raise ValueError(f"{m.name}: {triangles} triangles, top {max(v[1] for v in m.verts):.3f}")
    return out


def models():
    for kind,k in autumn.SHAPES:
        if kind in ("Hawthorn","Hedge","Sapling"):
            source = valley.deciduous(kind,k)
            yield flatten(source)
            if kind=="Hedge" and k==0:
                yield torn(source)
    for source in district.rail().parts:
        yield flatten(source)
