"""On a farm, rebuild every model in an empty tree and compare it with the checkout."""
from collections import Counter
from pathlib import Path
from struct import unpack_from
from shutil import copyfile, copytree, ignore_patterns
from subprocess import run
import sys
from tempfile import TemporaryDirectory
from zlib import decompress

from mesh import EDITOR_MODELS, MODELS, RESOURCES, ROOT
from io_scene_fbx import parse_fbx
import numpy as np


def bake(target):
    # Never seed the output with an FBX. A missing generator must leave a missing file.
    for source in ("Art","Assets/Scripts"):
        copytree(ROOT/source,target/source,ignore=ignore_patterns("__pycache__","*.blend1"))
    for folder in (EDITOR_MODELS,MODELS,RESOURCES):
        out = target/folder.relative_to(ROOT)
        out.mkdir(parents=True,exist_ok=True)
        for source in folder.iterdir():
            if source.suffix in (".png",".json"):
                copyfile(source,out/source.name)
    run([sys.executable,"Art/bake.py","all","--skip-portraits"],cwd=target,check=True)


def geometry(path):
    root,_ = parse_fbx.parse(str(path))
    objects = next(n for n in root.elems if n.id==b"Objects")
    parts = {}
    copies = Counter()
    for obj in objects.elems:
        if obj.id!=b"Geometry":
            continue
        name = obj.props[1].split(b"\0")[0].decode()
        data = {n.id:n.props[0] for n in obj.elems if n.props}
        vertices = np.asarray(data[b"Vertices"]).reshape(-1,3)
        faces = np.count_nonzero(np.asarray(data[b"PolygonVertexIndex"])<0) if obj.props[2]==b"Mesh" else 0
        if not np.isfinite(vertices).all():
            raise ValueError(f"{path}: invalid geometry {name}")
        # Near and far meshes can have shape keys with the same name.
        copies[name] += 1
        key = name if copies[name]==1 else f"{name} #{copies[name]}"
        parts[key] = (vertices,faces)
    if not parts:
        raise ValueError(f"{path}: no geometry")
    return parts


def moved_points(data):
    """Locate only displaced coordinates in wrecks.surface, including mounted parts."""
    kind = data[0]
    surfaces = 2 if kind&7==2 else 1
    pos = 1+36+(4 if kind&8 else 0)+72*(surfaces-1)
    while surfaces or pos<len(data):
        if surfaces:
            surfaces -= 1
        else:
            pos += 1+data[pos]+37  # joint name, fire flag and pose
        pieces, = unpack_from("<i",data,pos)
        pos += 8  # count and cutting plane
        for _ in range(pieces):
            pos += 1+data[pos]
            count, = unpack_from("<i",data,pos)
            pos += 4
            wide = count==-2147483648
            if wide:
                count, = unpack_from("<i",data,pos)
                pos += 4
            n = abs(count)
            size = 12 if wide else 6
            pos += n*(size+2)  # original keys and paint
            moved = data.count(b"\x01",pos,pos+n)
            pos += n
            if moved:
                yield pos,pos+size*moved,"<i4" if wide else "<i2"
                pos += size*moved
        faces, = unpack_from("<i",data,pos)
        pos += 4
        for _ in range(faces):
            pos += 2+6*data[pos]
    if pos!=len(data):
        raise ValueError("Unexpected wreck layout")


def same_wreck(old,new):
    if old==new:
        return True
    a,b = decompress(old,-15),decompress(new,-15)
    if len(a)!=len(b):
        return False
    last = 0
    for start,end,dtype in moved_points(b):
        if a[last:start]!=b[last:start]:
            return False
        x,y = (np.frombuffer(data[start:end],dtype) for data in (a,b))
        # A missing point drops its faces. Never round it back into the mesh.
        missing = np.iinfo(dtype).min
        if np.any((x==missing)!=(y==missing)) or np.any(abs(x.astype("i8")-y)>1):
            return False
        last = end
    return a[last:]==b[last:]


def differences(reference,built):
    def files(root):
        models = root/MODELS.relative_to(ROOT)
        return {p.relative_to(root) for p in (root/"Assets").rglob("*.fbx")} | {
            p.relative_to(root) for p in models.glob("*.bytes")}

    old,new = files(reference),files(built)
    if not old:
        raise ValueError("No reference models")
    for path in sorted(old-new):
        yield f"{path}: missing from bake"
    for path in sorted(new-old):
        yield f"{path}: missing from checkout"
    for path in sorted(old & new):
        if path.suffix==".bytes":
            if not same_wreck((reference/path).read_bytes(),(built/path).read_bytes()):
                yield f"{path}: wreck changed"
            continue
        a,b = geometry(reference/path),geometry(built/path)
        for part in sorted(a.keys() ^ b.keys()):
            yield f"{path}: {part} only in {'checkout' if part in a else 'bake'}"
        for part in sorted(a.keys() & b.keys()):
            v,f = a[part]
            w,g = b[part]
            if len(v)!=len(w) or f!=g:
                yield f"{path}: {part} vertices {len(v)} -> {len(w)}, faces {f} -> {g}"
            elif len(v):
                # Use the same precision as the house survey. An interior fitting can
                # move without changing either extreme of its enclosing mesh.
                bounds = max(abs(v.min(0)-w.min(0)).max(),abs(v.max(0)-w.max(0)).max())
                if bounds>1e-5:
                    yield f"{path}: {part} bounds changed by {bounds:g}"
                elif (distance:=abs(v-w).max())>1e-5:
                    yield f"{path}: {part} vertices moved by up to {distance:g}"


if __name__=="__main__":
    with TemporaryDirectory() as folder:
        fresh = Path(folder)
        bake(fresh)
        errors = list(differences(ROOT,fresh))
        if errors:
            raise SystemExit("\n".join(errors))
        print("All model exports match.")
