"""Small modelling vocabulary for the Siltline miniatures. Coordinates are metres, Y up."""
from collections import namedtuple
from math import cos, sin, pi, radians
from pathlib import Path
from tempfile import NamedTemporaryFile

import bpy
import bmesh
from mathutils import Euler, Matrix, Vector
from mathutils.geometry import normal
import paint

ROOT = Path(__file__).resolve().parents[1]
RESOURCES = ROOT / "Assets" / "Resources" / "Field"
MODELS = RESOURCES / "Models"
EDITOR_MODELS = ROOT / "Assets" / "Editor" / "Models"

# Keep these in the editable libraries and portrait sheets without writing Unity FBXs.
AUTHORING_ONLY = {"Scout", "RivalScout", "FreeScout",
                  "Engineer", "RivalEngineer", "FreeEngineer", "Workshop", "RivalWorkshop",
                  "Bridge", "Landing", "Utility",
                  # Trench, wire and tank traps are drawn from earthworks.kit().
                  "Cut", "Wire", "TankTraps"}

IDENTITY = Matrix.Identity(3)
Piece = namedtuple("Piece", "verts faces smooth")

# Leave a gutter on each edge of a swatch for texture filtering.
UV_INSET = .068
UV_SPAN = 1-2*UV_INSET


class Atlas:
    """Square swatches on one sheet. Each atlas becomes one FBX material named after it;
    Unity paints that slot with Models/<name>.png, or <name>_Rival.png, <name>_Free.png
    and <name>_China.png on another army's models when those files exist."""
    def __init__(self, name, swatches, columns=8):
        self.name = name
        self.columns = columns
        self.rows = max(1, -(-len(swatches) // columns))
        self.tiles = {key: (index % columns, index // columns) for index, key in enumerate(swatches)}

    def quad(self, tile, verts, ids):
        return [(1, 1), (1, 0), (0, 0), (0, 1)]

    def side(self, tile, verts, ids):
        """Unwrapped sweep wall. Keep the caps on their own projection."""
        return self.quad(tile, verts, ids)

    def region(self, tile):
        x, y = self.tiles[tile]
        return x, y, 1, 1


KIT = Atlas("Field colors", paint.SWATCHES)
TILES = KIT.tiles


def rotation(x=0, y=0, z=0):
    return Euler(tuple(map(radians, (x, y, z))), "XYZ").to_matrix()


def align(start, end):
    return Vector((0, 1, 0)).rotation_difference(Vector(end) - Vector(start)).to_matrix()


def octagon(w, d, cut):
    a, b = w * .5, d * .5
    c = min(a * .96, b * .96, cut)
    if not c:
        return [(-a, -b), (a, -b), (a, b), (-a, b)]
    return [(-a+c, -b), (a-c, -b), (a, -b+c), (a, b-c),
            (a-c, b), (-a+c, b), (-a, b-c), (-a, -b+c)]


def circle(n, phase=0):
    return [(cos(2*pi*i/n+phase), sin(2*pi*i/n+phase)) for i in range(n)]


def blender(point):
    x, y, z = point
    return x, -z, y


def free(name, collection):
    """Blender keeps a name once for all models. An earlier one is written and can give up its own."""
    if name not in collection.objects:
        for held in (bpy.data.objects.get(name),bpy.data.meshes.get(name)):
            if held:
                held.name = "Earlier "+name


class Part:
    """One rigid mesh per moving part; face corners share a single paint sheet."""
    def __init__(self, name, pivot=(0, 0, 0), atlas=None):
        self.name = name
        self.atlas = atlas or KIT
        self.pivot = Vector(pivot)
        self.verts, self.faces, self.uvs = [], [], []
        self.smooth = []

    def fit(self, piece, origin, scale):
        """Keep authored corners and shading when fitting a piece to a moving part."""
        x,y,z = origin
        sx,sy,sz = scale
        start = len(self.verts)
        self.verts.extend((x+sx*u,y+sy*v,z+sz*w) for u,v,w in piece.verts)
        self.smooth.extend(len(self.faces)+i for i in piece.smooth)
        # Reverse corners and their UVs together on the opposite side.
        step = -1 if sx*sy*sz<0 else 1
        for ids,uv in piece.faces:
            self.faces.append(tuple(start+i for i in ids[::step]))
            self.uvs.extend(uv[::step])

    def face(self, ids, tile, uv=None):
        if uv is None:
            if len(ids) == 4:
                uv = self.atlas.quad(tile, self.verts, ids)
            else:
                uv = [(.5 + .5*x, .5 + .5*y) for x, y in circle(len(ids))]
        if len(uv) != len(ids):
            raise ValueError(f"{self.name}: {len(ids)} corners but {len(uv)} UVs")
        tx, ty, w, h = self.atlas.region(tile)
        columns, rows = self.atlas.columns, self.atlas.rows
        self.faces.append(ids)
        self.uvs.extend([((tx+UV_INSET*w+u*UV_SPAN*w)/columns,
                          1-(ty+UV_INSET*h+v*UV_SPAN*h)/rows) for u, v in uv])

        if hasattr(self,"impact"):
            self.impact.append(self.cover_material(tile))

    def survey_cover(self,**materials):
        """Paint swatches can stand for another material, e.g. a black tyre."""
        self.impact=[]
        self.materials=materials

    def cover_material(self,tile):
        # CoverMaterial, shared by the model survey for works and loose objects.
        tile=self.materials.get(tile,tile)
        if tile in ("crete","gravel","earth","sod","brick","lime"):
            return 2
        if tile in ("canvas","rope","web","bag","tarp","flap","canvasroll","rubber","tire") or (
                tile in ("cream","aid") and getattr(self,"tent",False)):
            return 4
        if tile in ("plank","wood","log","crate"):
            return 1
        return 3

    def sweep(self, layers, tile, top=None, side=None, wrap=False):
        n = len(layers[0])
        start = len(self.verts)
        # Round surfaces share a single island. A tile per quad turns wood
        # grain into stripes and repeats every scratch around a wheel.
        if wrap:
            distance = [0.]
            for a, b in zip(layers, layers[1:]):
                distance.append(distance[-1]+sum((v-u).length for u,v in zip(a,b)))
            along = [1-d/distance[-1] for d in distance]
        for j, layer in enumerate(layers):
            if len(layer) != n:
                raise ValueError(f"{self.name}: mismatched sweep layers")
            index = len(self.verts)
            self.verts.extend(layer)
            if j==0:
                self.face(tuple(range(start, start+n)), tile)
            else:
                for i in range(n):
                    a, b = index+i, index+(i+1) % n
                    color = side.get((j-1, i), tile) if side else tile
                    ids = (a-n, a, b, b-n)
                    if wrap:
                        uv = ((i/n,along[j-1]),(i/n,along[j]),
                              ((i+1)/n,along[j]),((i+1)/n,along[j-1]))
                    else:
                        uv = self.atlas.side(color, self.verts, ids)
                    self.face(ids, color, uv)
        uv = None
        if wrap:
            uv = [(.5+.5*x,.5+.5*y) for x,y in circle(n)][::-1]
        elif top:
            # Project cap graphics across the entire polygon, including bevels.
            xs, zs = zip(*[(v[0], v[2]) for v in layers[-1]])
            w, d = max(xs)-min(xs), max(zs)-min(zs)
            # An edge-on cap can span both axes but project to a line
            # (rotor tips). Keep the face's own UVs in that case.
            if min(w, d) > .0001 and abs(normal(layers[-1]).y) > .0001:
                uv = [((max(xs)-x)/w, (max(zs)-z)/d) for x, z in zip(xs, zs)][::-1]
        self.face(tuple(reversed(range(index, index+n))), top or tile, uv)

    def hull(self, layers, tile, top=None, side=None, rot=IDENTITY, origin=(0, 0, 0)):
        rings = []
        for y, w, d, cut, x, z in layers:
            rings.append([Vector(origin)+rot @ Vector((x+u, y, z+v))
                          for u, v in octagon(w, d, cut)])
        self.sweep(rings, tile, top, side)

    def block(self, p, size, tile, cut=0, rot=IDENTITY, top=None, front=None):
        w, h, d = size
        layers = [(y, w, d, cut, 0, 0) for y in (-h/2, h/2)]
        self.hull(layers, tile, top, {(0, 0): front} if front else None, rot, p)

    def bar(self, a, b, width, depth, tile, cut=0):
        self.block((Vector(a)+Vector(b))/2, (width, (Vector(a)-Vector(b)).length, depth),
                   tile, cut, align(a, b))

    def pipe(self, a, b, r, tile, tip=None, cap=None, n=10, phase=0):
        rot = align(a, b)
        rim = circle(n, phase)
        self.sweep([[Vector(p)+rot @ Vector((x*radius, 0, z*radius)) for x, z in rim]
                    for p, radius in ((a, r), (b, tip or r))], tile, cap, wrap=True)

    def bulb(self, p, radii, tile, n=9, rows=5, rot=IDENTITY, rough=None):
        x, y, z = radii
        rings = []
        for j in range(rows):
            angle = pi*((j+.17)/(rows-.66)-.5)
            ring = []
            for a, b in circle(n, .18*(j % 2)):
                k = rough() if rough else 1.0
                v = Vector((x*a*cos(angle), y*sin(angle), z*b*cos(angle)))
                ring.append(Vector(p) + rot @ (v*k))
            rings.append(ring)
        start = len(self.faces)
        self.sweep(rings, tile, wrap=True)
        self.smooth.extend(range(start+1,len(self.faces)-1))

    def rounded(self, p, size, tile, r=.03, rot=IDENTITY, top=None, cut=None, side=None):
        """A box bevelled on every edge: chamfered corners in plan and a sloped lip
        top and bottom, so plates, crates and pouches catch a highlight."""
        w, h, d = size
        r = max(.001, min(r, w*.45, h*.45, d*.45))
        c = r if cut is None else max(cut, .001)
        inner = max(.001, c-r*.6)
        layers = [(-h/2, w-2*r, d-2*r, inner, 0, 0), (-h/2+r, w, d, c, 0, 0),
                  (h/2-r, w, d, c, 0, 0), (h/2, w-2*r, d-2*r, inner, 0, 0)]
        self.hull(layers, tile, top, side, rot, p)

    def lathe(self, a, b, profile, tile, n=12, top=None, side=None, smooth=True, phase=0, *, wrap=False):
        """Revolve (fraction along a->b, radius) pairs around the a->b axis."""
        rot = align(a, b)
        start, end = Vector(a), Vector(b)
        rim = circle(n, phase)
        rings = [[start.lerp(end, t)+rot @ Vector((x*max(r, .0008), 0, z*max(r, .0008))) for x, z in rim]
                 for t, r in profile]
        first = len(self.faces)
        self.sweep(rings, tile, top, side, wrap=wrap or not side)
        if smooth:
            self.smooth.extend(range(first+1, len(self.faces)-1))

    def tube(self, points, r, tile, n=6, smooth=True):
        """A round section carried along a polyline (cables, hoses, coils, branches).
        `r` is one radius or one per point."""
        points = [Vector(q) for q in points]
        radii = r if isinstance(r, (list, tuple)) else [r]*len(points)
        normal = None
        rings = []
        for i, q in enumerate(points):
            ahead = points[min(i+1, len(points)-1)]-points[max(i-1, 0)]
            ahead.normalize()
            # Transport the rim around bends without collapsing at right
            # angles. sweep expects X,Z around +Y, including on the caps.
            if normal is None:
                normal = ahead.orthogonal().normalized()
            else:
                normal = previous.rotation_difference(ahead) @ normal
            previous = ahead
            binormal = normal.cross(ahead)
            rings.append([q+(normal*x+binormal*z)*radii[i] for x, z in circle(n)])
        first = len(self.faces)
        self.sweep(rings, tile, wrap=True)
        if smooth:
            self.smooth.extend(range(first+1, len(self.faces)-1))

    def cloth(self, rows, tile, count=14):
        """Continuous UVs around a succession of elliptical garment sections."""
        base = len(self.verts)
        for i,(x,y,z,w,d) in enumerate(rows):
            for a,b in circle(count,pi/2):
                self.verts.append((x+a*w,y,z+b*d))
            if not i:
                self.face(tuple(range(base,base+count)),tile)
                continue
            for j in range(count):
                a = base+i*count+j
                b = base+i*count+(j+1)%count
                top = 1-i/(len(rows)-1)
                bot = 1-(i-1)/(len(rows)-1)
                self.smooth.append(len(self.faces))
                self.face((a-count,a,b,b-count),tile,
                          [(j/count,bot),(j/count,top),((j+1)/count,top),((j+1)/count,bot)])
        self.face(tuple(range(len(self.verts)-1,len(self.verts)-count-1,-1)),tile)

    def frond(self, p, tip, side, tile):
        """A two-sided bent branch card, with its stem at the bottom of the swatch."""
        a, b, v = Vector(p), Vector(tip), Vector(side)
        for sign in (-1,1):
            k = len(self.verts)
            self.verts.extend((a-v,a+v,b+v,b-v))
            self.face((k,k+1,k+2,k+3)[::sign],tile,[(0,1),(1,1),(1,0),(0,0)][::sign])

    def object(self, material, collection):
        """`material` is a Blender material or a callable that returns one for an Atlas."""
        if callable(material):
            material = material(self.atlas)
        free(self.name,collection)
        data = bpy.data.meshes.new(self.name)
        data.from_pydata([blender(Vector(v)-self.pivot) for v in self.verts], [], self.faces)
        if data.validate(verbose=False):
            raise ValueError(f"Invalid geometry in {self.name}")
        for i in self.smooth:
            data.polygons[i].use_smooth = True
        uv = data.uv_layers.new(name="Paint")
        for item, xy in zip(uv.data, self.uvs, strict=True):
            item.uv = xy
        data.materials.append(material)
        data.update()
        obj = bpy.data.objects.new(self.name, data)
        # Unity binds moving parts and detail layers by exact FBX names.
        if obj.name != self.name or data.name != self.name:
            raise ValueError(f"Blender renamed {self.name}: object {obj.name}, mesh {data.name}")
        obj.location = blender(self.pivot)
        collection.objects.link(obj)
        return obj


def authored(library, *pieces):
    """Read editable Blender parts in local space, including their live modifiers."""
    with bpy.data.libraries.load(str(ROOT/"Art"/f"{library}.blend"),link=True) as (available, source):
        missing = set(pieces).difference(available.objects)
        if missing:
            raise ValueError(f"{library}: missing {sorted(missing)}")
        source.objects = list(pieces)
    mesh = bmesh.new()
    try:
        for obj in source.objects:
            bpy.context.scene.collection.objects.link(obj)
        graph = bpy.context.evaluated_depsgraph_get()
        for obj in source.objects:
            mesh.from_mesh(obj.evaluated_get(graph).data)
        # Merge shared boundaries, including the seam between a tyre and rim.
        bmesh.ops.remove_doubles(mesh, verts=mesh.verts[:], dist=.00001)
        mesh.verts.index_update()
        uv = mesh.loops.layers.uv["Paint"]
        if not mesh.faces or any(not e.is_contiguous for e in mesh.edges) or mesh.calc_volume(signed=True)<=0:
            raise ValueError(f"{library} {pieces}: open seam or reversed mesh")
        for triangle in mesh.calc_loop_triangles():
            a,b,c = (loop[uv].uv for loop in triangle)
            if abs((b-a).cross(c-a))<1e-10:
                raise ValueError(f"{library} {pieces}: collapsed Paint UVs")
        verts = [(v.co.x, v.co.z, -v.co.y) for v in mesh.verts]
        faces = [(tuple(v.index for v in f.verts), tuple(tuple(l[uv].uv) for l in f.loops)) for f in mesh.faces]
        return Piece(verts, faces, [i for i,f in enumerate(mesh.faces) if f.smooth])
    finally:
        mesh.free()
        bpy.data.libraries.remove(source.objects[0].library)


class Model(Part):
    triangulate_on_export = True

    def __init__(self, name, atlas=None):
        super().__init__(name, atlas=atlas)
        self.parts = [self]
        self.editor_only = name.removeprefix("Free") in ("Barracks", "MotorPool", "Watchtower")

    def joint(self, name, pivot):
        part = Part(f"{self.name}_{name}", pivot, self.atlas)
        if any(existing.name == part.name for existing in self.parts):
            raise ValueError(f"Duplicate joint {part.name}")
        self.parts.append(part)
        return part

    @property
    def detail(self):
        """Close-up geometry. The game draws `<Model>_Detail` only when zoomed in,
        so the far view costs what the base mesh costs."""
        if not hasattr(self, "_detail"):
            self._detail = self.joint("Detail", (0, 0, 0))
        return self._detail

    def assemble(self, material, group):
        for part in self.parts:
            if part.verts:
                part.object(material, group)
            else:
                # Export a bare joint as a named FBX transform without a mesh.
                free(part.name,group)
                obj = bpy.data.objects.new(part.name, None)
                obj.location = blender(part.pivot)
                group.objects.link(obj)

    def export(self, material):
        folder = EDITOR_MODELS if self.editor_only else MODELS
        folder.mkdir(parents=True, exist_ok=True)
        group = bpy.data.collections.new(self.name)
        bpy.context.scene.collection.children.link(group)
        bpy.ops.object.select_all(action="DESELECT")
        self.assemble(material, group)
        for obj in group.objects:
            obj.hide_set(False)
            obj.select_set(True)
        bpy.context.view_layer.update()
        if self.name in AUTHORING_ONLY:
            return group
        path = folder / f"{self.name}.fbx"
        # Keep the last good export and resolve texture paths relative to its directory.
        with NamedTemporaryFile(dir=folder, prefix=".", suffix=".fbx", delete=False) as tmp:
            stage = Path(tmp.name)
        try:
            result = bpy.ops.export_scene.fbx(
                filepath=str(stage), use_selection=True,
                apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                object_types={"MESH","EMPTY"}, use_triangles=self.triangulate_on_export, bake_anim=False,
                bake_space_transform=True, path_mode="RELATIVE", add_leaf_bones=False)
            if "FINISHED" not in result or not stage.stat().st_size:
                raise RuntimeError(f"FBX export failed for {self.name}")
            stage.chmod(0o644)
            stage.replace(path)
        finally:
            stage.unlink(missing_ok=True)
        return group
