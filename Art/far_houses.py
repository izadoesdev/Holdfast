"""Blender -b --python Art/far_houses.py -- MerchantHouse. Run after exporting the near house."""
from pathlib import Path
import json
import sys
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree
from mathutils import Vector
from PIL import Image
from PIL.PngImagePlugin import PngInfo

FIELD = Path(__file__).resolve().parents[1] / "Assets/Resources/Field"
MODELS = FIELD / "Models"
# CityPicture.Frames, Reveals and Windows, in metres per pixel.
STEPS = (.05, .114, .4)


def islands(mesh):
    # Each fitting is a loose component. Blender stores the two sides of cloth separately.
    neighbours = [[] for _ in mesh.vertices]
    for edge in mesh.edges:
        a, b = edge.vertices
        neighbours[a].append(b)
        neighbours[b].append(a)
    owners = [None] * len(neighbours)
    for face in mesh.polygons:
        start = face.vertices[0]
        if owners[start] is None:
            stack = [start]
            faces = []
            while stack:
                i = stack.pop()
                if owners[i] is None:
                    owners[i] = faces
                    stack.extend(neighbours[i])
        owners[start].append(face)
    for faces in owners:
        if faces:
            yield faces
            faces.clear()


class Sheet:
    def __init__(self):
        self.points, self.uv, self.faces, self.normals = [], [], [], []

    def add(self, points, uv, normals=None):
        start = len(self.points)
        self.points.extend(points)
        self.uv.extend(uv)
        self.normals.extend(normals if normals is not None else [(0,0,0)]*len(points))
        self.faces.append(tuple(range(start, len(self.points))))

    def exposed(self, walls, pixel, roof=False):
        # Test after removing relief. A smaller fitting cannot hide a larger one.
        tree = BVHTree.FromPolygons(self.points+walls.points, self.faces+[
            tuple(v+len(self.points) for v in f) for f in walls.faces])
        rays = [Vector((np.cos(a),slope,np.sin(a))).normalized()
                for slope in (1,.25,3) for a in np.arange(12)*np.pi/6]
        outer = Sheet()
        for f in self.faces:
            pts = np.array([self.points[i] for i in f])
            a,b,c = map(Vector,pts[:3])
            n = (b-a).cross(c-a).normalized()
            if len(f)==4:
                # Coincident front and back of the canvas. A coarse chord can
                # intersect its reverse, so do not test cloth against itself.
                outer.add(pts,[self.uv[i] for i in f],[self.normals[i] for i in f])
                continue
            if n.y<-.999:
                continue
            mid = Vector(pts.mean(0))
            # A subpixel bevel or the return of a narrow strip, seen edge on.
            length = max((b-a).length,(c-a).length,(b-c).length)
            if (pixel>=STEPS[2] or n.y<.999 and (not roof or length<.5)) and (b-a).cross(c-a).length<pixel*length:
                continue
            for ray in rays:
                if n.dot(ray)>.01 and tree.ray_cast(mid+ray*.001,ray)[0] is None:
                    break
            else:
                # A broad face can have its centre behind a window and its corners under the eaves. Look every half metre.
                steps = min(12,max(1,int(np.ceil(length/.5))))
                spots = [(i,j,steps-i-j) for i in range(steps+1) for j in range(steps+1-i)]
                if not any(tree.ray_cast((sum((w*p for w,p in zip(spot,(a,b,c))),Vector())/steps).lerp(mid,.05)+ray*.001,ray)[0] is None
                           for spot in spots for ray in rays if n.dot(ray)>.01):
                    continue
            outer.add(pts,[self.uv[i] for i in f],[self.normals[i] for i in f])
        return outer

    def close(self, half, bottom, y, atlas):
        # The closed room behind the reveals is dark. A missing subpixel return
        # must not let a ray see daylight through the opposite window.
        x,z = half-.22
        c,r = (8,4) if atlas=="Bazaar" else (6,5)
        uv = [((12%c+u)/c,1-(12//c+v)/r) for u,v in ((.1,.1),(.1,.9),(.9,.9),(.9,.1))]
        edge = [(x,z),(x,-z),(-x,-z),(-x,z)]
        self.add([(a,y,b) for a,b in edge],uv)
        for (a,b),(d,e) in zip(edge,edge[1:]+edge[:1]):
            self.add([(a,bottom,b),(d,bottom,e),(d,y,e),(a,y,b)],uv)

    def make(self, name, material, frame, dye=None):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        assert not mesh.validate(), name
        mesh.uv_layers.new(name="Paint").data.foreach_set("uv", np.asarray(self.uv, 'f').ravel())
        if dye is not None:
            # Keep the primary UV in [0,1] even with half precision vertex compression.
            mesh.uv_layers.new(name="Dye").data.foreach_set("uv", np.repeat(dye,2).astype('f'))
        mesh.normals_split_custom_set(self.normals)
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj.matrix_world = frame
        obj.select_set(True)
        return sum(len(f)-2 for f in self.faces)


def grid_patch(out, faces, verts, uv, normals, pixel):
    # A continuous swatch over a bent grid. Keep the hems and split along either
    # axis until straight chords follow the sag to within half a pixel.
    corners = [loop for f in faces for loop in f.loop_indices]
    points = verts[[v for f in faces for v in f.vertices]]
    tex = uv[corners]
    axes = [np.unique(a, return_inverse=True) for a in tex.T]
    w, h = [len(a) for a, _ in axes]
    if min(w, h)<2 or 2*(w-1)*(h-1)!=len(faces) or w*h!=len(np.unique(tex, axis=0)):
        return False
    grid = np.empty((w,h,3))
    indices = axes[0][1],axes[1][1]
    grid[indices] = points
    light = np.empty_like(grid)
    light[indices] = normals[corners]

    def keep(rows, a, b):
        if b-a<2:
            return [a]
        t = np.linspace(0,1,b-a+1)[:,None,None]
        error = np.linalg.norm(rows[a:b+1] - (rows[a]*(1-t)+rows[b]*t),axis=2).max(axis=1)
        if error.max()<pixel/2:
            return [a]
        k = a+error.argmax()
        return keep(rows,a,k)+keep(rows,k,b)

    us = keep(grid,0,w-1)+[w-1]
    vs = keep(grid.swapaxes(0,1),0,h-1)+[h-1]
    a,b,c = tex[:3]
    reverse = np.linalg.det([b-a,c-a])<0
    for x,i in zip(us,us[1:]):
        for y,j in zip(vs,vs[1:]):
            quad = [(x,y),(i,y),(i,j),(x,j)]
            if reverse:
                quad[1:] = reversed(quad[1:])
            out.add([grid[u,v] for u,v in quad],[(axes[0][0][u],axes[1][0][v]) for u,v in quad],
                    [light[u,v] for u,v in quad])
    return True


def sweep(part, out, walls, half, pixel, bottom, top):
    mesh = part.data
    verts = np.array([v.co for v in mesh.vertices])
    uv = np.array([v.uv for v in mesh.uv_layers.active.data])
    normals = np.array([n.vector for n in mesh.corner_normals])
    roof = walls is None
    glass = part.name.endswith("_Glass")
    for faces in islands(mesh):
        ids = list({i for f in faces for i in f.vertices})
        points = verts[ids]
        low, high = points.min(axis=0), points.max(axis=0)
        if glass:
            # Only the exterior of the pane shines. Its four thickness edges
            # sit inside the frame and must not become four more lit windows.
            axis = int(np.argmin(high-low))
            for face in faces:
                if abs(face.normal[axis])>.5 and np.dot(face.normal,face.center)>0:
                    out.add(verts[list(face.vertices)],uv[list(face.loop_indices)],normals[list(face.loop_indices)])
            continue
        if len(faces)>12 and grid_patch(out, faces, verts, uv, normals, pixel):
            continue
        if roof and len(faces)>12:
            # A turned vessel is a wrapped grid between two flat caps.
            band = [f for f in faces if abs(f.normal.y)<.99999]
            if len(band)>12 and grid_patch(out,band,verts,uv,normals,pixel):
                for f in faces:
                    if f.normal.y>=.99999:
                        out.add(verts[list(f.vertices)],uv[list(f.loop_indices)])
                continue
        # A wire or nail head narrower than a pixel goes into the wall print.
        if pixel>=STEPS[1] and low[1]>=.46 and not roof and np.any(
                np.max(abs(abs(points[:,[0,2]])-half),axis=0)<=STEPS[1]):
            continue
        if sorted(high-low)[1]<pixel and not (roof and pixel<STEPS[2] and max(high-low)>.5):
            continue
        if not roof and high[1]>.46 and np.all(np.abs(points[:,[0,2]])<half-.001):
            continue
        for face in faces:
            xyz = verts[list(face.vertices)]
            normal = np.array(face.normal)
            if normal[1]<-.999 and not roof and low[1]<.46:
                continue
            if not roof:
                # Replace the outside of the standing wall only. Keep real reveals
                # and through openings so the door leaf and lit panes still work.
                axis = int(abs(normal[2])>abs(normal[0]))
                side = 1 if normal[2*axis]>0 else -1
                depth = xyz[:,2*axis]*side-half[axis]
                # An overhang outside the elevation keeps its own UVs.
                if (pixel>=STEPS[1] and abs(normal[2*axis])>.999 and max(abs(depth))<.0001
                        and max(abs(xyz[:,2-2*axis]))<=half[1-axis]+.0001
                        and xyz[:,1].min()>=bottom-.0001 and xyz[:,1].max()<=top+.0001):
                    # The whole part of v carries the original swatch for lot tint.
                    u,v = uv[face.loop_start]
                    cols,rows = (8,4) if part.data.materials[0].name=="Bazaar" else (6,5)
                    swatch = int(u*cols)+8*int((1-v)*rows)
                    walls.add(xyz,projection(xyz,half,axis,side,bottom,top)+[0,swatch])
                    continue
            out.add(xyz, uv[list(face.loop_indices)], normals[list(face.loop_indices)])


def projection(points, half, axis, side, bottom, top):
    u = .5+points[:,2-2*axis]/(2*half[1-axis])
    v = (points[:,1]-bottom)/(top-bottom)
    return (.04+.92*np.stack([u,v],axis=1)+[axis,int(side>0)])/2


def bake(atlas, parts, half, bottom, top):
    # Orthographic transfer. Ray hits keep the original UV, diffuse colour,
    # surface finish and relief. Each of four sides has its own mip gutter.
    points, faces, coords = [], [], []
    for part in parts:
        mesh = part.data
        start = len(points)
        points.extend(v.co[:] for v in mesh.vertices)
        uv = mesh.uv_layers.active.data
        for tri in mesh.loop_triangles:
            faces.append([start+i for i in tri.vertices])
            coords.append([uv[i].uv[:] for i in tri.loops])
    tree = BVHTree.FromPolygons(points, faces, all_triangles=True)
    tri = np.array(points)[faces]
    inverse = np.linalg.pinv(tri[:,1:]-tri[:,:1])
    coords = np.array(coords)
    maps = [np.array(Image.open(MODELS/f"{atlas}{s}.png").convert("RGB")) for s in ("","_Normal","_Mask")]
    size = 128
    outputs = [np.zeros((size*2,size*2,3),np.uint8) for _ in maps]
    for axis in (0,1):
        for side in (-1,1):
            base = np.zeros((size,size,3))
            t = np.clip(((np.arange(size)+.5)/size-.04)/.92,.001,.999)
            base[:,:,2*axis] = side*(half[axis]+STEPS[1])
            base[:,:,1] = bottom+(top-bottom)*t[:,None]
            base[:,:,2-2*axis] = (2*t-1)*half[1-axis]
            direction = np.zeros(3)
            direction[axis*2] = -side
            hits = [tree.ray_cast(p,direction,2*STEPS[1]) for p in base.reshape(-1,3)]
            found = np.array([h[2] is not None for h in hits])
            ids = np.array([h[2] or 0 for h in hits])
            pts = np.array([h[0][:] if h[0] else (0,0,0) for h in hits])
            ab = np.einsum('ij,ijk->ik',pts-tri[ids,0],inverse[ids])
            xy = coords[ids,0]+np.einsum('ij,ijk->ik',ab,coords[ids,1:]-coords[ids,:1])
            xy[~found] = (7.5/8,1-.5/4)
            for k, image in enumerate(maps):
                h,w = image.shape[:2]
                data = image[((1-xy[:,1])*h).astype(int)%h,(xy[:,0]*w).astype(int)%w]
                if k==1:
                    # Transfer surface slopes into the wall tangent plane.
                    n = np.array([hit[1][:] if hit[1] else -direction for hit in hits])
                    n = n[:,[2-2*axis,1,2*axis]]*[1,1,side]
                    n[:,:2] += data[:,:2]/127.5-1
                    data = (127.5+127.5*n/np.maximum(.001,np.linalg.norm(n,axis=1,keepdims=True))).astype('uint8')
                y = int(side<0)*size
                outputs[k][y:y+size,axis*size:(axis+1)*size] = data.reshape(size,size,3)[::-1]
    return outputs


def build(names):
    # The first slab in the masonry survey is the footprint of the standing shell.
    plans = {m["name"]: m["floors"][3:6:2] for m in json.loads((FIELD/"Masonry.json").read_text())["models"]
             if "intact" in m}
    houses = sorted(p.stem[:-5] for p in MODELS.glob("*Falls.fbx"))
    names = sorted(set(names).intersection(houses))
    if not names:
        return
    # Preserve slot numbers on a partial bake, even if a new asset sorts first.
    layout = MODELS/"BazaarWalls.png"
    if layout.exists():
        with Image.open(layout) as image:
            slots = image.info.get("houses","").split()
        houses = slots + sorted(set(houses)-set(slots))
    info = PngInfo()
    info.add_text("houses"," ".join(houses))
    sheets = {}
    for name in names:
        base = name if name in plans else name.removeprefix("Salt").removeprefix("Rime")
        slot = houses.index(name)
        assert slot<64, "Expand the 8 by 8 elevation atlas"
        single(name,np.array(plans[base]),slot,sheets)
    if layout.exists() and layout not in sheets and houses!=slots:
        sheets[layout] = Image.open(layout).copy()
    for path,image in sheets.items():
        image.save(path,pnginfo=info)


def single(name,half,slot,sheets):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(MODELS/f"{name}.fbx"))
    objects = bpy.data.objects
    body = objects[name]
    bottom,top = (float(v[1]) for v in (body.bound_box[0],body.bound_box[6]))
    material = body.data.materials[0]
    atlas = material.name
    assert atlas in ("Village","Bazaar")
    parts = [objects[name+x] for x in ("","_Detail","_Upper_Detail","_Glass","_Upper_Glass") if name+x in objects]
    roofs = [o for o in objects if o.name.endswith("_Roof")]
    fronts = [o for o in objects if o.name.endswith("_Facade")]
    assert roofs and all(p.data.materials[0]==material for p in parts+roofs+fronts)
    paint = bpy.data.materials.new(atlas+"Walls")
    x,y = slot%8,slot//8
    images = bake(atlas,[p for p in parts if not p.name.endswith("_Glass")],half,bottom,top)
    for suffix,image in zip(("","_Normal","_Mask"),images):
        path = MODELS/f"{paint.name}{suffix}.png"
        if path not in sheets:
            sheets[path] = Image.open(path).copy() if path.exists() else Image.new("RGB",(2048,2048))
        sheets[path].paste(Image.fromarray(image),(x*256,(7-y)*256))
    bpy.ops.object.select_all(action='DESELECT')
    ceiling = min(top-.22, min(r.bound_box[0][1] for r in roofs))
    previous = [sum(len(o.data.loop_triangles) for o in parts+[roof]) for roof in roofs]
    for level,pixel in enumerate(STEPS,1):
        walls, house = Sheet(), Sheet()
        for part in parts:
            if not part.name.endswith("_Glass"):
                sweep(part, house, walls, half, pixel, bottom, top)
        house = house.exposed(walls,pixel)
        house.close(half,bottom,ceiling,atlas)
        # A pane still emits light when narrower than a pixel. Keep every outward pane.
        for part in parts:
            if part.name.endswith("_Glass"):
                before = len(house.faces)
                sweep(part, house, walls, half, pixel, bottom, top)
                assert len(house.faces)>before, part.name
        count = house.make(f"{name}_LOD{level}",material,body.matrix_world)
        if walls.faces and level==2:
            tex = np.asarray(walls.uv)
            tile = np.floor(tex[:,1])
            tex[:,1] -= tile
            assert np.min(tex)>=0 and np.max(tex)<=1, name
            tex = (tex+[x,y])/8
            walls.uv = tex
            wall_count = walls.make(name+"_Walls",paint,body.matrix_world,tile)
        assert bool(walls.faces)==(level>=2), name
        if level>=2:
            count += wall_count
        # The frontage stays in place even if play replaces the pitch with a terrace.
        for front in fronts:
            trim = Sheet()
            sweep(front,trim,None,half,pixel,bottom,top)
            trim = trim.exposed(Sheet(),pixel,True)
            if trim.faces:
                trim.make(f"{front.name}_LOD{level}",material,body.matrix_world)
        for index,roof in enumerate(roofs):
            cover = Sheet()
            sweep(roof,cover,None,half,pixel,bottom,top)
            total = count+cover.exposed(Sheet(),pixel,True).make(f"{roof.name}_LOD{level}",material,body.matrix_world)
            near = sum(len(o.data.loop_triangles) for o in parts+[roof])
            assert 0<total<previous[index], (roof.name,level,total)
            previous[index]=total
            print(roof.name,level,near,total,round(total/near,3),len(parts)+1,flush=True)
    bpy.ops.export_scene.fbx(filepath=str(MODELS/f"{name}Far.fbx"),use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",axis_forward="-Z",axis_up="Y",
        bake_space_transform=False,bake_anim=False,path_mode="RELATIVE")


if __name__=="__main__":
    build(sys.argv[sys.argv.index("--")+1:])
