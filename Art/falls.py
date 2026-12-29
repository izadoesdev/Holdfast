"""Detached house pieces. Run Art/bake.py falls for all, or name a model like FarmFalls."""
from collections import defaultdict
from functools import cached_property
from itertools import chain
from random import Random

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from manifold3d import CrossSection, Manifold, Mesh64, triangulate

import district
import streets
from mesh import Model, Part


WALLS, PIECES = 220, 560  # At most, of the walls and of the whole house.


def solids(part,full=False,*,cut=False):
    """Follow the author's original vertex islands, before UV and hard-edge splits."""
    parent = list(range(len(part.verts)))

    def root(i):
        while i!=parent[i]:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    faces = part.faces if full else part.faces[:getattr(part,"standing",None)]
    for face in faces:
        first = root(face[0])
        for i in face[1:]:
            parent[root(i)] = first
    smooth = set(part.smooth)
    chunks = defaultdict(list)
    offset = 0
    for i,face in enumerate(faces):
        chunks[root(face[0])].append((face,part.uvs[offset:offset+len(face)],i in smooth))
        offset += len(face)
    for group in chunks.values():
        index = {i:j for j,i in enumerate(sorted({i for face,_,_ in group for i in face}))}
        points = [part.verts[i] for i in index]
        # Blender 4 widens Vectors to doubles, unlike 5. Keep their authored precision
        # through the cutter's rounding step. Tuple coordinates already use doubles.
        single = cut and all(isinstance(v,Vector) for v in points)
        vertices = np.array(points,dtype=np.float32 if single else np.float64)
        faces = [(tuple(index[i] for i in face),uv,soft) for face,uv,soft in group]
        yield Solid(vertices,faces,part)


class Solid:
    def __init__(self,v,faces,part):
        self.v,self.faces,self.part = v,faces,part
        self.lo,self.hi = v.min(0),v.max(0)
        self.key = tuple(sorted(map(tuple,v.round(4))))
        self.block = len(v)==8 and len(faces) in (5,6) and all(len(f)==4 for f,_,_ in faces)
        x,y = np.mean(faces[0][1],axis=0)
        cell = int(x*part.atlas.columns),int((1-y)*part.atlas.rows)
        self.tile = next((k for k,t in part.atlas.tiles.items() if t==cell),"crete")

    @cached_property
    def surface(self):
        return BVHTree.FromPolygons(self.v.tolist(),[f for f,_,_ in self.faces])

    def gap(self,other):
        return min(self.surface.find_nearest(v)[3] for v in other.v)

    def touches(self,other):
        if self.surface.overlap(other.surface):
            return True
        # Include flush seams and fasteners sunk in a thicker member.
        for a,b in ((self,other),(other,self)):
            for v in a.v[((a.v>b.lo-.03)&(a.v<b.hi+.03)).all(1)]:
                point,normal,_,gap = b.surface.find_nearest(v)
                if point is not None and (gap<.03 or np.dot(np.asarray(point)-v,normal)>0 and (v>b.lo).all() and (v<b.hi).all()):
                    return True
        return False

    @cached_property
    def profile(self):
        # Library extrusions put the two caps first. Sweeps end with the second cap.
        n = len(self.faces[0][0])
        return (len(self.v)>8 and n>=4 and len(self.faces)==len(self.v)-n+2
                and n in (len(self.faces[1][0]),len(self.faces[-1][0])))

    def matches(self,other):
        if not other.profile or len(self.v)!=len(other.v):
            return False
        # Narrow tapered stacks and ridges can change pitch above a common foot.
        n = len(self.faces[0][0])
        if n!=len(self.faces[-1][0]):
            return len(set(self.key).intersection(other.key))>=3
        return (sorted(self.hi-self.lo)[1]>1.5 or n==8 and len(self.v)==16
                or np.max(abs(self.v[:n]-other.v[:n]))<.00003)

    @cached_property
    def body(self):
        """Keep the original UV islands while cutting a single closed solid."""
        verts,triangles,weld,first = [],[],[],{}
        for face,uv,smooth in self.faces:
            start = len(verts)
            for i,paint in zip(face,uv):
                if i in first:
                    weld.append((len(verts),first[i]))
                first.setdefault(i,len(verts))
                verts.append((*self.v[i],*paint,float(smooth)))
            if len(face)>4 and len(self.faces[-1][0])==4:
                # The return on folded flashing makes the end polygon concave.
                p = self.v[list(face)]
                normal = np.cross(p,np.roll(p,-1,axis=0)).sum(0)
                axis = abs(normal).argmax()
                xy = p[:,[(axis+1)%3,(axis+2)%3]].copy()
                xy[:,1] *= np.sign(normal[axis])
                triangles.extend(triangulate([xy])+start)
            else:
                triangles.extend((start,start+j,start+j+1) for j in range(1,len(face)-1))
        return Manifold(Mesh64(np.array(verts),np.array(triangles,'Q'),*np.array(weld,'Q').T))

    @property
    def pipe(self):
        n = len(self.v)//2
        return n>=5 and len(self.faces)==n+2 and len(self.faces[0][0])==len(self.faces[-1][0])==n

    def shorten(self,pipes):
        """Clip only the matching length of a continuous ridge or drain."""
        n = len(self.v)//2
        for other in pipes:
            if len(other.v)!=2*n:
                continue
            for i in (0,n):
                if np.max(abs(self.v[i:i+n]-other.v[i:i+n]))>.00003:
                    continue
                a = self.v[i:i+n].copy()
                b = self.v[n-i:n-i+n]
                mid = other.v[n-i:n-i+n]
                length = np.linalg.norm(b-a,axis=1).mean()
                t = np.linalg.norm(mid-a,axis=1).mean()/length
                if np.max(abs((b-a)*t+a-mid))>.00005:
                    continue
                if t>.99999:
                    return False
                self.v[i:i+n] = mid
                for face,uv,_ in self.faces[1:-1]:
                    for j,k in enumerate(face):
                        if i<=k<i+n:
                            end = face.index((k+n)%(2*n))
                            uv[j] = (1-t)*np.asarray(uv[j])+t*np.asarray(uv[end])
                return True
        return True

    def copy(self,m):
        start = len(m.verts)
        m.verts.extend(self.v)
        for face,uv,soft in self.faces:
            if soft:
                m.smooth.append(len(m.faces))
            m.faces.append(tuple(start+i for i in face))
            m.uvs.extend(uv)


def fracture(body,frame,core,rng):
    """Split along the board, in steps on a brick bond, or through a soft earthen edge."""
    for piece in body.decompose():
        if piece.volume()<.0000005:
            continue
        bounds = piece.to_mesh64().vert_properties[:,:3]@frame.T
        lo,hi = bounds.min(0),bounds.max(0)
        i,j = (0,1) if hi[0]-lo[0]>hi[1]-lo[1] else (1,0)
        w,h = hi[i]-lo[i],hi[j]-lo[j]
        if w<rng.uniform(1.4,2.1) or h<.32:
            yield piece
            continue
        x,y = lo[i]+w*rng.uniform(.41,.59),lo[j]
        u,v = frame[i],frame[j]
        if core in ("brick","earth"):
            edge = [(lo[i]-1,y-1),(x,y-1)]
            if core=="brick":
                offset = rng.choice((-.145,.145))
                k = y
                while k<hi[j]-.32:
                    k += rng.choice((.24,.36,.48))
                    edge.extend(((x,k),(x+offset,k)))
                    x += offset
                    offset *= -1
            else:
                for t in range(5):
                    edge.append((x+rng.uniform(-.22,.22),y+h*t/4))
            edge.extend(((x,hi[j]+1),(lo[i]-1,hi[j]+1)))
            n = np.cross(u,v)
            mask = CrossSection([edge]).extrude(100).transform(np.column_stack([u,v,n,-50*n]))
            halves = piece.split(mask)
        else:
            slope = rng.uniform(-.13,.13)
            halves = piece.split_by_plane(u+slope*v,x+slope*(y+h/2))
        for half in halves:
            yield from fracture(half,frame,core,rng)


class Panel:
    """The six original paint planes survive slicing, even on pitched roofs."""
    def __init__(self,solid):
        self.solid = solid
        if not solid.block:
            # Cut across the two broad axes of a curved run, preserving each segment's UVs.
            self.frame = np.eye(3)[np.argsort(solid.hi-solid.lo)[::-1]]
            return
        p = solid.v[[face for face,_,_ in solid.faces]]
        u,v = p[:,1]-p[:,0],p[:,3]-p[:,0]
        n = np.cross(u,v)
        i = np.linalg.norm(n,axis=1).argmax()
        axes = np.array([u[i],np.cross(n[i],u[i]),n[i]])
        self.frame = axes/np.linalg.norm(axes,axis=1)[:,None]
        self.origin = p[:,0]
        self.normals = n/np.linalg.norm(n,axis=1)[:,None]
        self.paint = np.array([uv for _,uv,_ in solid.faces])
        self.map = np.linalg.pinv(np.stack((u,v),axis=1))@(self.paint[:,[1,3]]-self.paint[:,0:1])

    def lost(self,candidates):
        if not self.solid.block:
            body = self.solid.body
            for other in candidates:
                # A shorter section of the same sweep can remain at the end of a hall.
                mask = other.body.set_properties(3,lambda pos,uv: (0.,0.,0.))
                body -= mask.scale([1.00005]*3).translate(-other.v.mean(0)*.00005)
            return body
        body = Manifold.hull_points(self.solid.v.round(5))
        for other in candidates:
            # Only a panel sharing a face plane can replace the drawn skin.
            distance = (other@self.normals.T)-(self.origin*self.normals).sum(1)
            same = abs(distance.max(0))<.00005
            if not same.any():
                continue
            # A moulding bedded in a wall shares a sill height, not the wall's face.
            if (np.ptp(other,axis=0)>np.ptp(self.solid.v,axis=0)*3+.4).any() and same.sum()<2:
                continue
            mask = Manifold.hull_points(other.round(5))
            # Give coplanar slopes clearance against single-precision authoring coordinates.
            mask = mask.scale([1.00005]*3).translate(-other.mean(0)*.00005)
            # Hips may change pitch slightly across a breach. Keep the unshared skin
            # with the old roof down to one board's thickness.
            for n,p,d in zip(self.normals,self.origin,distance.T):
                if .1<n[1]<.98 and .003<d.max()<.025 and np.sum(abs(d)<.025)>=3:
                    mask = mask.trim_by_plane(-n,.045-n@p)
            body -= mask
        return body

    def emit(self,m,piece,core):
        data = piece.to_mesh64()
        points = data.vert_properties[:,:3]
        ids = np.arange(len(points))
        ids[data.merge_from_vert] = data.merge_to_vert
        unique,ids = np.unique(ids,return_inverse=True)
        start = len(m.verts)
        m.verts.extend(points[unique])
        if self.solid.block:
            facing = points@self.normals.T-(self.origin*self.normals).sum(1)
        for tri in data.tri_verts:
            xyz = points[tri]
            indices = tuple(map(int,ids[tri]+start))
            if not self.solid.block:
                material = data.vert_properties[tri,3:]
                if material[0,0]!=0:
                    if material[0,2]>.5:
                        m.smooth.append(len(m.faces))
                    m.faces.append(indices)
                    m.uvs.extend(material[:,:2])
                    continue
            else:
                dist = abs(facing[tri]).max(0)
                i = dist.argmin()
                if dist[i]<.00004:
                    m.faces.append(indices)
                    m.uvs.extend((xyz-self.origin[i])@self.map[i]+self.paint[i,0])
                    continue
            # Give each newly exposed edge the colour of the core.
            n = np.cross(xyz[1]-xyz[0],xyz[2]-xyz[0])
            xy = np.delete(xyz,abs(n).argmax(),axis=1)
            uv = (xy-xy.min(0))/max(2.8,np.ptp(xy,axis=0).max())
            m.face(indices,core,uv)


def exposed_sheet(m,s,others):
    """Gallery windows, blinds and panes are thin decals of varying width after the hit."""
    face,uv,_ = s.faces[0]
    a,b,_,d = s.v[list(face)]
    axes = np.array([b-a,d-a])
    n = np.cross(*axes)
    if np.linalg.norm(n)<1e-8:
        return False
    n /= np.linalg.norm(n)
    local = np.linalg.pinv(axes)
    area = CrossSection.square((1,1))
    changed = False
    for other in others:
        v = other.v-a
        if np.max(abs(v@n))>.00002 or (other.hi<s.lo).any() or (other.lo>s.hi).any():
            continue
        clip = CrossSection.hull_points(v@local)
        if (area^clip).area()>.00001:
            area -= clip
            changed = True
    if not changed:
        return False
    u = np.array(uv)
    for polygon in area.decompose():
        loops = polygon.to_polygons()
        points = np.concatenate(loops)
        mapped = u[0]+points@(u[[1,3]]-u[0])
        start = len(m.verts)
        m.verts.extend(a+points@axes)
        for tri in triangulate(loops):
            m.faces.append(tuple(map(int,tri+start)))
            m.uvs.extend(mapped[tri])
    return True


class Pieces(Part):
    def __init__(self,name,source,kept,ruin):
        super().__init__(name,atlas=ruin.atlas)
        self.parts,self.count = [],0
        rng = Random(name)
        old = {s.key for s in kept}
        sheets = [s for s in kept if len(s.faces)==1 and len(s.v)==4]
        pipes = [s for s in kept if s.pipe]
        cutters = [s for s in kept if s.block or s.profile]
        low = np.array([s.lo for s in cutters])
        high = np.array([s.hi for s in cutters])
        for s in source:
            if s.key in old or s.pipe and not s.shorten(pipes):
                continue
            if s.block:
                old.add(s.key)
            tile = s.tile
            wood = tile in {"wood","timber","log","decking","plank"}
            sheet = tile in {"zinc","alloy","cargo","roof","clay","steel"}
            detail = s.part.name.endswith(("_Detail","_Facade"))
            size = sorted(s.hi-s.lo)
            beam = (wood or sheet) and size[2]>1.35 and size[1]<.31 and not detail
            heavy = not detail and (beam or size[1]>.37 and size[2]>.64 and
                                    tile not in {"fabric","rug","canvas","glass","night","straw"})
            if len(s.faces)==1 and len(s.v)==4 and sheets:
                start = len(self.verts)
                if exposed_sheet(self,s,sheets):
                    if len(self.verts)>start:
                        self.mark(start,heavy)
                    continue
            if s.block or s.profile:
                near = np.flatnonzero(((low<s.hi-.0001)&(high>s.lo+.0001)).all(1)) if cutters else ()
                candidates = [cutters[i] for i in near]
                if s.block:
                    candidates = [t.v for t in candidates if t.block or len(t.v)==16]
                else:
                    candidates = [t for t in candidates if s.matches(t)]
                cut = heavy and not beam and size[2]>1.4 and size[1]>.32
                if cut or len(candidates) or len(s.faces)==5:
                    panel = Panel(s)
                    shape = panel.lost(candidates)
                    if shape.is_empty():
                        continue
                    if wood:
                        core = "timber"
                    elif sheet:
                        core = "rust" if tile!="clay" else "clay"
                    elif tile=="crete" or ruin.construction in ("concrete","tower"):
                        core = "crete"
                    else:
                        core = "earth" if self.atlas is district.BAZAAR else "brick"
                    for piece in fracture(shape,panel.frame,core,rng) if cut else shape.decompose():
                        if piece.volume()>.000001:
                            start = len(self.verts)
                            panel.emit(self,piece,core)
                            self.mark(start,heavy)
                    continue
            start = len(self.verts)
            s.copy(self)
            self.mark(start,heavy)

    def mark(self,start,heavy):
        points = np.asarray(self.verts[start:])
        self.parts.append((len(self.uvs),points.min(0),points.max(0),heavy))

    def group(self,limit):
        # A house falls as one body. The heap breaks it into these (HouseFall), about as big as a man can
        # sit on. Surround a major break with its smaller returns. Bundle loose joinery separately.
        ends,lo,hi,heavy = map(np.array,zip(*self.parts))
        center = (lo+hi)*.5
        weight = np.linalg.norm(hi-lo,axis=1)
        labels = np.full(len(ends),-1)
        distance = np.full(len(ends),np.inf)
        reach = np.where(heavy,.85,1.37)
        for i in range(limit):
            seed = np.argmax(np.where(labels<0,1000+weight,distance/reach))
            if distance[seed]<reach[seed]:
                break
            d = np.linalg.norm(center-center[seed],axis=1)
            d[heavy!=heavy[seed]] = np.inf
            labels[d<distance] = i
            distance = np.minimum(distance,d)
        assert min(labels)>=0
        self.tags = np.repeat(np.column_stack([labels,heavy]),np.diff(ends,prepend=0),axis=0)
        self.count = max(labels)+1

    def object(self,material,collection):
        obj = super().object(material,collection)
        data = obj.data.uv_layers.new(name="Piece",do_init=False)
        data.data.foreach_set("uv",self.tags.astype('f').ravel())
        obj.data.update()
        return obj


def check_support(parts,pile=None):
    """Trace each fitting back to a bearing member, including through braces and ties. A heap bears what lies on it."""
    lo,hi = np.array([(s.lo,s.hi) for s in parts]).transpose(1,0,2)
    held = np.array([s.lo[1]<=(pile(*(s.lo+s.hi)[::2]/2) if pile else 0)+.03 for s in parts])
    stack = list(np.flatnonzero(held))
    while stack:
        i = stack.pop()
        near = ~held & (hi[i]+.03>lo).all(1) & (lo[i]-.03<hi).all(1)
        for j in np.flatnonzero(near):
            if parts[i].touches(parts[j]):
                held[j]=True
                stack.append(j)
    for i in np.flatnonzero(~held):
        # Broken bits lie loosely between larger ones on a heap.
        if pile and max(hi[i]-lo[i])<.6 and any(parts[j].gap(parts[i])<.16 for j in
                np.flatnonzero(held & (hi+.16>lo[i]).all(1) & (lo-.16<hi[i]).all(1))):
            continue
        raise ValueError(f"Unsupported {parts[i].tile} in {parts[i].part.name} at {lo[i].round(2)}")


class Debris(Model):
    def export(self, material):
        # Debris FBXs have black ambient light, independent of the portrait sky.
        scene = bpy.context.scene
        sky = scene.world
        scene.world = None
        try:
            return super().export(material)
        finally:
            scene.world = sky


def falls(model,name):
    parts = {p.name[len(model.name):]:p for p in model.parts}
    ruin = parts["_Fallen"]
    out = Debris(name,model.atlas)
    out.parts.clear()
    seen = {}
    def read(*suffixes):
        for suffix in suffixes:
            if suffix not in parts:
                continue
            if suffix not in seen:
                seen[suffix] = list(solids(parts[suffix],cut=True))
            yield from seen[suffix]

    def add(name,source,kept):
        result = Pieces(model.name+name,source,list(kept),ruin)
        if result.faces:
            out.parts.append(result)
        return result

    damaged = "_ShellDamaged","_Upper_ShellDamaged"
    standing = list(read(*damaged))
    check_support(standing)
    for suffix in parts:
        if suffix.endswith("_RoofDamaged"):
            check_support(standing+list(read(suffix)))
    check_support(list(solids(ruin,full=True)),ruin.pile)
    walls = add("_Break_Walls",read("","_Detail","_Upper_Detail","_Yard_Detail"),read(*damaged))
    last = add("_Fall_Walls",read(*damaged),read("_Fallen"))
    walls.group(WALLS)
    last.group(WALLS)
    for prefix in ("","_Style1","_Style2"):
        if prefix+"_Roof" not in parts:
            continue
        target = prefix+"_RoofDamaged"
        if target not in parts:
            target = "_RoofDamaged"
        # A roof terrace takes the place of the roof, but not of what hangs on the front.
        front = add(prefix+"_Break_Facade",read(prefix+"_Facade"),read(target,*damaged))
        if front.faces:
            front.group(WALLS)
        roof = add(prefix+"_Break_Roof",read(prefix+"_Roof",prefix+"_Roof_Detail"),read(target))
        if roof.faces:
            roof.group(PIECES-walls.count-front.count)
        if prefix and (target=="_RoofDamaged" or
                       (parts[target].verts==parts["_RoofDamaged"].verts and
                        parts[target].uvs==parts["_RoofDamaged"].uvs)):
            continue
        roof = add(prefix+"_Fall_Roof",read(target),())
        if roof.faces:
            roof.group(PIECES-last.count)
    return out


def models(names=None):
    for model in chain(district.models(),streets.models()):
        name = model.name+"Falls"
        if (names is None or name in names) and any(p.name.endswith("_Fallen") for p in model.parts):
            yield falls(model,name)
