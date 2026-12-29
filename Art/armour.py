"""Metre-scale assemblies. Run a vehicle script with Blender to rebuild its master and finish."""
from collections import namedtuple
from math import asin, atan2, cos, hypot, pi, sin, sqrt, tau
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Vector
from mesh import Atlas, MODELS, Part, ROOT, blender, circle, rotation
from machines import AID_INK, AID_TRACE, AIRCRAFT, COLORS, SIDES, breach, debris


# Shared faded paint on upward-facing Russian armour, including launcher cases.
OLIVE_DECK = dict(hull="494932",turret="44472e",panel="505334",armor="3f412c",grip="494a32")


# One vehicle as a loss. Its row stands in the script that breaks it, in Blender metres, +Y forward.
#   points    where the main fire leaves, then the second, then the magazine
#   mount     ring and trunnion of the live gun, the traverse and elevation it comes to rest at
#   roll      tilt of that ring in degrees
#   vent      the joint that carries the magazine fire
#   limit     half width and half length, only where the game's own footprint of the wreck doesn't hold
#   unburnt   keeps its tyres and lettering
#   seats     driver, then the two cupolas. Radius is the clear opening inside the rim
#   lid       slope of the driver's plate
#   roof      roof slab centre and dimensions, opening centre and dimensions, passenger floor
#   sheared   fracture distance from the trunnions, tube landing, ground angle
#   pane      centre of the struck pane, width, slant height, rake, local impact
#   crown     how far the pane curves
#   fallen    the leaf that comes off, where it lies and its bearing
#   bed       first and last hoop, bed height, number of bays, side the canvas fell towards, angle of the gate
#   bay       where the roof skin tore, rear header, half width and height of the gutter
#   pickup    stands on the HZJ79, which barely fills its lane
#   cab       the driver's cab turns on the hull, and both fires with it
#   fold      first buckling frame aft of the cabin and the side the tail folds to
Loss = namedtuple("Loss","points mount roll vent limit unburnt seats lid roof sheared pane crown fallen bed bay pickup cab fold",
                  defaults=(None,0,None,None,False,None,0,None,None,None,0,None,None,None,False,False,None))


class Plate(Part):
    def __init__(self, name, pivot, atlas):
        super().__init__(name, pivot, atlas)
        self.finishes = []

    def face(self, ids, tile, uv=None):
        self.faces.append(ids)
        self.finishes.append(tile)
        self.uvs.extend([(0, 0)]*len(ids))

    def stud(self, p, axis=(0, 1, 0), r=.014, tile="armor"):
        self.pipe(p, Vector(p)+Vector(axis)*r*.9, r, tile, n=6)

    def handle(self, p, width=.16, height=.056, r=.01, tile="hull", rot=rotation()):
        self.tube([Vector(p)+rot @ Vector((x,y,0)) for x,y in (
            (-width/2,0),(-width/2,height-r),(r-width/2,height),
            (width/2-r,height),(width/2,height-r),(width/2,0))], r, tile, 6)

    def ring(self, p, radius, r, tile, rot=rotation(), n=32):
        rim = [Vector(p)+rot @ Vector((x*radius,0,z*radius)) for x,z in circle(n)]
        self.tube(rim+rim[:1], r, tile, 6)

    def aid(self, centre, normal, width, height=None, roundel=False):
        """Holdfast medical emblem, on the panel or door that carries it."""
        n = Vector(normal).normalized()
        up = Vector((0,0,-1) if abs(n.y)>.9 else (0,1,0))
        right = up.cross(n).normalized()
        up = n.cross(right)
        height = height or width
        centre = Vector(centre)
        if roundel:
            self.pipe(centre,centre+n*.006,width/2,"aid",n=40)
        else:
            self.sweep([[centre+right*(x*width)+up*(y*height)+n*t for x,y in
                         ((-.5,-.5),(-.5,.5),(.5,.5),(.5,-.5))] for t in (0,.006)],"aid")
        # One continuous face strip keeps the narrow trace sharp between mip levels.
        path = [centre+n*.01+right*((x-128)*width/256)+up*((128-y)*height/256) for x,y in AID_TRACE]
        edges = [n.cross(b-a).normalized() for a,b in zip(path,path[1:])]
        for i,p in enumerate(path):
            a,b = edges[max(0,i-1)],edges[min(i,len(edges)-1)]
            offset = (a+b)*(.037*min(width,height)/(1+a.dot(b)))
            k = len(self.verts)
            self.verts.extend((p-offset,p+offset))
            if i:
                self.face((k-2,k,k+1,k-1),"pulse")


class Assembly:
    def __init__(self, name, paint, *, camo=(), screen=None, spray=1.42, deck=None):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.name = name
        self.airborne = name.endswith(AIRCRAFT)
        self.camo = camo
        self.deck = deck or {}
        self.screen = screen
        self.spray = spray
        self.drains = []
        self.well = None
        self.paint = dict(ink="282720",night="10100f", rubber="282622", coal="383833", steel="66635b",
                          alloy="474640", silver="9d998e", trim="48443c", glass="10101b", optic="10101b", grip="98825f", weld="8a7353",
                          lamp="d8ceb0", amber="cf7426", red="922e1c", olive="656345",
                          rust="815139", web="574e38", canvas="97815e", hub=paint["hull"]) | paint
        if name.endswith("Ambulance"):
            self.paint.update(aid=COLORS["aid"],pulse=AID_INK)
        self.atlas = Atlas("Finish"+name, self.paint)
        self.group = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(self.group)
        self.parts, self.copies = {}, []
        self.running_parts = []
        self.body = self.joint("", (0,0,0))

    def joint(self, tag, pivot=(0,0,0)):
        if tag in self.parts:
            raise ValueError(f"Duplicate joint {tag}")
        part = Plate(self.name+("_"+tag if tag else ""),pivot,self.atlas)
        self.parts[tag] = part
        return part

    def hit(self, zone, center, size):
        obj = bpy.data.objects.new("Hit"+zone,None)
        self.group.objects.link(obj)
        obj.empty_display_type = 'CUBE'
        obj.empty_display_size = .5
        obj.location = blender(center)
        obj.scale = tuple(abs(q) for q in blender(size))
        obj.hide_set(True)

    def tracks(self, *, gauge, stations, roller, pitch, teeth, links, lift, stroke, width, rear_drive,
               steel=False, wheel_builder=None, pad_builder=None, running_wheel=None, running_pad=None, pad_depth=None):
        """Close the loop at the specified pitch. The tensioner takes up travel in play."""
        drive_r = pitch*teeth/tau
        def build_wheel(part,sign,radius,teeth=0):
            (wheel_builder or wheel)(part,sign,radius,width,teeth,steel=steel)
            if running_wheel:
                proxy = Plate(part.name,part.pivot,self.atlas)
                running_wheel(proxy,sign,radius,width,teeth,steel=steel)
                self.running_parts.append(proxy)

        r = max(roller+.047,drive_r)
        y = r+.052
        span = stations[-1]
        assert abs(stations[0]+span)<1e-6 and 0<stroke<.32 and lift>r-drive_r
        # Solve the half run on the common tangent from the last road wheel
        # to the drive. The opposite half is its reflection, even for odd counts.
        delta = r-drive_r
        for key,value in dict(radius=roller, pitch=pitch, stroke=stroke, teeth=teeth).items():
            self.group[key] = value
        counts = (links,links) if isinstance(links,int) else links
        for sign,side,links in zip(SIDES,"LR",counts,strict=True):
            end = (pitch*links/2-pi*drive_r)/2
            for _ in range(6):
                centres = hypot(end-span,lift)
                incline = sqrt(centres*centres-delta*delta)
                angle = atan2(lift,end-span)+asin(delta/centres)
                length = span+r*angle+incline+(pi-angle)*drive_r+end
                if abs(length-pitch*links/2)<1e-8:
                    break
                end += (pitch*links/2-length)/(1+cos(angle))
            assert abs(length-pitch*links/2)<1e-6 and centres>roller+drive_r-.047
            print(side,"drive centre",round(end,4),"track centre radius",round(r,4),flush=True)
            x = sign*gauge
            for i,z in enumerate(stations):
                tag = ("Roll" if sign<0 else "RollR")+str(i)+"_Detail"
                if i:
                    self.copies.append((tag, first, (x,y,z), 0))
                else:
                    first = tag
                    build_wheel(self.joint(tag,(x,y,z)),sign,roller)
                arm = self.joint(f"Arm{side}{i}_Detail",(x,y,z-.32))
                arm.bar((x-sign*.34,y,z-.32),(x-sign*.29,y,z),.114,.11,"alloy")
                arm.pipe((x-sign*.39,y,z),(x,y,z),.095,"steel")
            for forward in (True,False):
                drive = forward != rear_drive
                tag = ("Drive" if drive else "Idler")+side+"_Detail"
                build_wheel(self.joint(tag,(x,y+lift,-end if forward else end)),sign,
                            drive_r if drive else drive_r-(r-roller),teeth if drive else 0)
            belt = "Belt"+side+"_Detail"
            pad = self.joint(belt,(x,.052,0))
            if pad_builder:
                pad_builder(pad,sign,width,pitch)
            else:
                shoe(pad,width,pitch,steel,pad_depth)
            # Both moving strips use a centred link in the same orientation.
            link = Plate(pad.name,(0,.052,0),None)
            if running_pad:
                running_pad(link,1,width,pitch)
            else:
                running_link(link,width,pitch,steel,pad_depth,twin=self.name in ("FreeIFV","RivalSokol"))
            self.running_parts.append(link)
            for i in range(1,links):
                u = pitch*min(i,links-i)
                direction = 1 if i<=links/2 else -1
                if u<=span:
                    z,h,a = u,.052,0
                elif u<=span+r*angle:
                    a = (u-span)/r
                    z,h = span+r*sin(a),y-r*cos(a)
                elif u<=span+r*angle+incline:
                    a = angle
                    d = u-span-r*a
                    z,h = span+r*sin(a)+d*cos(a),y-r*cos(a)+d*sin(a)
                elif u<=pitch*links/2-end:
                    a = angle+(u-span-incline-r*angle)/drive_r
                    z,h = end+drive_r*sin(a),y+lift-drive_r*cos(a)
                else:
                    z,h,a = pitch*links/2-u,y+lift+drive_r,pi
                self.copies.append((f"Pad{side}{i:02}_Detail",belt,(x,h,z*direction),-a*direction))
            self.hit("Track"+side,(x,(y+lift+drive_r)/2,0),(width,y+lift+drive_r,2*(end+drive_r)))

    def assemble(self):
        mats = {key:material(key,colour) for key,colour in self.paint.items()}
        for p in self.parts.values():
            if not p.verts:
                obj = bpy.data.objects.new(p.name,None)
                obj.location = blender(p.pivot)
                self.group.objects.link(obj)
                continue
            keys = list(dict.fromkeys(p.finishes))
            obj = p.object(mats[keys[0]],self.group)
            for key in keys[1:]:
                obj.data.materials.append(mats[key])
            obj.data.polygons.foreach_set('material_index',[keys.index(k) for k in p.finishes])
            obj.data.set_sharp_from_angle(angle=.75)
        for tag,source,pivot,angle in self.copies:
            obj = bpy.data.objects.new(self.name+"_"+tag,self.group.objects[self.name+"_"+source].data)
            self.group.objects.link(obj)
            obj.location = blender(pivot)
            obj.rotation_euler.x = angle
        bpy.context.view_layer.update()
        meshes = [o for o in self.group.objects if o.type=='MESH']
        for o in meshes:
            o.hide_render = o.name.endswith(("_Debris","_Breach"))
        print("Triangles",sum(len(o.data.loops)-2*len(o.data.polygons) for o in meshes),flush=True)
        return meshes

    def build(self, *, wear=(), fuel=(), exhaust=None, muzzle=None, dust=1., service=0., broken=0.):
        self.broken = broken
        meshes = self.assemble()
        scene = bpy.context.scene
        scene.render.engine = 'CYCLES'
        finishes = {m for o in meshes for m in o.data.materials}
        if self.well:
            finishes.add(bpy.data.materials["night"])
        mats = [weather(m,self.group.objects[self.name],wear,fuel,exhaust,muzzle,self,dust,service,broken)
                for m in finishes]
        # Keep a renderable source with rolled edges, then retain real silhouette
        # bevels on the armour and bake the smaller edge highlights into normals.
        for o in meshes:
            mod = o.modifiers.new("Foundry edge","BEVEL")
            mod.width = .013 if o.name in (self.name,self.name+"_Turret") else .0027
            if self.airborne:
                mod.width = .0006 if self.name.endswith("ScoutDrone") else .002
            mod.segments = 4
            mod.angle_limit = .68
            mod.harden_normals = True
        graph = bpy.context.evaluated_depsgraph_get()
        def triangles(o):
            mesh = o.evaluated_get(graph).data
            return len(mesh.loops)-2*len(mesh.polygons)
        print("Detailed triangles",sum(map(triangles,meshes)),"intact",
              sum(triangles(o) for o in meshes if not o.hide_render),flush=True)
        if '--shape' in sys.argv:
            proof(scene,self.group)
            return
        file = ROOT/"Art"/"Vehicles"/(self.name+".blend")
        file.parent.mkdir(parents=True,exist_ok=True)
        repaint = '--repaint' in sys.argv
        if not repaint:
            bpy.ops.wm.save_as_mainfile(filepath=str(file.with_stem(self.name+"Hi")),copy=True,compress=True)
        # Replace linked castings once, keeping every suspension and shoe pivot.
        for part in self.running_parts:
            install_casting(self.group.objects[part.name].data,part)
        for o in meshes:
            if o.name in (self.name,self.name+"_Turret"):
                o.modifiers[0].segments = 1
                bpy.context.view_layer.objects.active = o
                bpy.ops.object.modifier_apply(modifier=o.modifiers[0].name)
            else:
                o.modifiers.clear()
        if self.well:
            crew_well(self.group,*self.well,bpy.data.materials["night"])
        bake(self,meshes,mats,file if repaint else None)
        if repaint:
            return
        if "pitch" in self.group:
            distant(self,meshes)
        for image in bpy.data.images:
            if image.name.startswith(self.atlas.name):
                image.filepath = "//../../Assets/Resources/Field/Models/"+image.name+".png"
        bpy.ops.wm.save_as_mainfile(filepath=str(file),compress=True,relative_remap=False)


WELL_SIDES = 24


def crew_well(group,centre,radius,layers,liner):
    """Open all the overlapping roof plates, with one recessed liner on the collar."""
    count = WELL_SIDES
    rim = [Vector((cos(tau*i/count),sin(tau*i/count),0)) for i in range(count)]
    for layer in layers:
        obj = group.objects[group.name+layer]
        origin = Vector(blender(centre))-obj.location
        mesh = bmesh.new()
        mesh.from_mesh(obj.data)
        # Only split the part still inside the previous planes. The bevelled
        # roof, welded details and hatch collar are independent solids.
        lo = origin-Vector((radius,radius,.5))
        hi = origin+Vector((radius,radius,.0005))
        inside = [f for f in mesh.faces if all(any(v.co[i]>=lo[i] for v in f.verts) and
                  any(v.co[i]<=hi[i] for v in f.verts) for i in range(3))]
        planes = [(Vector((0,0,1)),.0005),(Vector((0,0,-1)),.5)]
        planes += [((a+b).normalized(),radius*cos(pi/count)) for a,b in zip(rim,rim[1:]+rim[:1])]
        for normal,offset in planes:
            point = origin+normal*offset
            edges = {e for f in inside for e in f.edges}
            verts = {v for e in edges for v in e.verts}
            cut = bmesh.ops.bisect_plane(mesh,geom=inside+list(edges)+list(verts),
                plane_co=point,plane_no=normal,dist=.00001)
            inside = [f for f in cut["geom"] if isinstance(f,bmesh.types.BMFace) and
                      (f.calc_center_median()-point).dot(normal)<=0]
        if not inside:
            raise ValueError(f"{obj.name} does not cross the hatch opening")
        bmesh.ops.delete(mesh,geom=inside,context='FACES')
        if layer==layers[-1]:
            obj.data.materials.append(liner)
            top = [mesh.verts.new(origin+d*radius) for d in rim]
            bottom = [mesh.verts.new(v.co-Vector((0,0,.5))) for v in top]
            faces = [mesh.faces.new(bottom)]
            for i in range(count):
                faces.append(mesh.faces.new((bottom[i-1],top[i-1],top[i],bottom[i])))
            for face in faces:
                face.material_index = len(obj.data.materials)-1
        mesh.to_mesh(obj.data)
        mesh.free()
        obj.data.update()


def across(p,a,b,profile,tile):
    """Extrude a side elevation in (longitudinal, height) pairs."""
    p.sweep([[(x,y,z) for z,y in profile] for x in sorted((a,b))],tile)


def belt_gun(gun,pivot,heavy=True):
    x,height,z = pivot
    # Receiver with charging handle, spade grips or stock, stepped muzzle.
    k = 1 if heavy else .712
    gun.rounded((x,height,z+.069*k),(.122*k,.152*k,.623*k),"alloy",.008)
    gun.block((x,height+.093*k,z+.083*k),(.096*k,.046*k,.359*k),"coal",.007)
    for s in SIDES:
        gun.bar((x+s*.052*k,height,z+.315*k),(x+s*.105*k,height,z+.446*k),.029*k,.026*k,"steel")
        gun.pipe((x+s*.105*k,height-.084*k,z+.446*k),(x+s*.105*k,height+.068*k,z+.446*k),.025*k,"rubber")
    if not heavy:
        gun.block((x,height-.024,z+.355),(.061,.098,.25),"rubber",.019)
        gun.handle((x,height+.068,z+.005),.162,.052,.009,"trim",rotation(y=90))
    gun.pipe((x,height,z-.226*k),gun.pivot,.026*k,"steel",tip=.018*k,cap="night",n=14)
    gun.pipe((x,height,z-.226*k),(x,height,z-.472*k),.047*k,"coal",n=16)
    for j in range(6):
        gun.pipe((x,height,z-(.238+.038*j)*k),(x,height,z-(.249+.038*j)*k),.049*k,"alloy",n=12)
    gun.pipe((x,height,gun.pivot.z+.077*k),gun.pivot,.027*k,"alloy",cap="night",n=12)


def shoe(pad,width,pitch,steel,pad_depth):
    x = pad.pivot.x
    base = pad_depth or .0325
    pad.block((x,(.0995+base)/2,0),(width-.056,.0995-base,pitch*.92),"alloy",.014)
    for s in SIDES:
        if steel:
            pad.bar((x+s*.013,.017,-pitch*.24),(x+s*width*.422,.017,pitch*.148),.034,.036,"steel")
        else:
            h = base+.0115
            pad.block((x+s*width*.225,h/2,0),(width*.394,h,pitch*.73),"rubber",.016)
        pad.block((x+s*(width*.5-.017),.064,pitch*.44),(.047,.063,pitch*.59),"steel",.008)
        pad.pipe((x+s*(width*.5-.018),.068,0),(x+s*(width*.5+.016),.068,0),.026,"rust",n=6)
    pad.hull([(.096,.065,.091,0,x,0),(.18,.022,.047,0,x,0)],"steel")


def running_link(link,width,pitch,steel,pad_depth,*,twin):
    """Keep the outer tread, axle ends and guide horns on the moving strip."""
    base = pad_depth or .0335
    link.block((0,(.0985+base)/2,0),(width-.032,.0985-base,pitch*.89),"alloy")
    for s in SIDES:
        if steel:
            link.bar((s*.008,.018,-pitch*.23),(s*width*.431,.018,pitch*.157),.036,.036,"steel")
        else:
            h = base+.0085
            link.block((s*width*.223,h/2,0),(width*.402,h,pitch*.761),"rubber")
    # A single pin through the web replaces separate bolts and bevel strips.
    link.pipe((-width/2,.063,pitch*.36),(width/2,.063,pitch*.36),min(.028,pitch*.18),"steel",n=6)
    for x in (-.105,.105) if twin else (0.,):
        link.hull([(.095,.054,pitch*.51,0,x,0),(.174,.021,pitch*.29,0,x,0)],"steel")


def install_casting(data,part):
    slots = [data.materials.find(key) for key in part.finishes]
    if min(slots)<0:
        raise ValueError(f"{data.name}: missing casting material")
    data.clear_geometry()
    data.from_pydata([blender(Vector(v)-part.pivot) for v in part.verts],[],part.faces)
    if data.validate():
        raise ValueError(f"{data.name}: invalid running gear")
    if not data.uv_layers.get("Paint"):
        data.uv_layers.new(name="Paint")
    data.polygons.foreach_set("material_index",slots)
    for i in part.smooth:
        data.polygons[i].use_smooth = True
    data.update()
    if part.smooth:
        data.set_sharp_from_angle(angle=.75)


def wheel(part,s,r,w,teeth=0,*,steel=False):
    x,y,z = part.pivot
    def axle(t):
        return x+s*t,y,z
    if teeth:
        # Two toothed rings at the edges of the shoe. Leave the web visible
        # between the bolt circle and the tips, outside the return run.
        part.pipe(axle(-w*.39),axle(w*.39),r*.41,"alloy",n=24)
        for half in SIDES:
            dx = half*w*.442
            part.pipe(axle(dx-.027),axle(dx+.027),r*.883,"hub",n=2*teeth)
            for a,b in circle(teeth):
                part.block((axle(dx)[0],y+a*r*.947,z+b*r*.947),(.052,r*.204,r*.18),"hub",
                           .013,rotation(x=atan2(b,a)*180/pi))
        for a,b in circle(7):
            cy,cz = y+.598*r*a,z+.598*r*b
            part.pipe((x+s*w*.475,cy,cz),(x+s*w*.492,cy,cz),r*.154,"armor",tip=r*.132,cap="coal",n=12)
        part.ring(axle(w*.49),r*.793,.011,"hub",rotation(z=90),32)
        part.pipe(axle(w*.464),axle(w*.534),r*.32,"hub",cap="alloy",n=24)
    else:
        for half in SIDES:
            left,right = half*w*.21-w*.14,half*w*.21+w*.14
            part.lathe(axle(left),axle(right),[(0,r*.95),(.08,r),(.9,r),(1,r*.95)],"rubber",32)
        start,end = axle(-w*.343),axle(w*.39)
        part.lathe(start,end,[(0,r*.73),(.93,r*.76),(.97,r*.781),(1,r*.777),
                              (1,r*.715),(.967,r*.657),(.961,r*.54),(.986,r*.42),(1,r*.24)],"hub",32)
        part.lathe(end,axle(w*.46),[(0,r*.27),(.84,r*.26),(1,r*.21)],"hub",20)
        if steel:
            for a,b in circle(12):
                part.bar((axle(.379*w)[0],y+r*.284*a,z+r*.284*b),
                         (axle(.381*w)[0],y+r*.676*a,z+r*.676*b),.038,.033,"hub",.007)
    for a,b in circle(8):
        part.stud((x+s*w*(.483 if teeth else .38),y+r*.355*a,z+r*.355*b),(s,0,0),r*.049,"armor")
    for a,b in circle(6):
        part.stud((x+s*w*(.529 if teeth else .457),y+r*.165*a,z+r*.165*b),(s,0,0),r*.029,"armor")


def stencil(p,position,h,text,angle):
    # Solid ink strokes run across UV seams. The tiny bridges are intentional.
    glyphs = {
        "0":[[(-.21,.04),(-.21,.32),(-.133,.425),(.133,.425),(.21,.32),(.21,.04)],
             [(-.21,-.04),(-.21,-.32),(-.133,-.425),(.133,-.425),(.21,-.32),(.21,-.04)]],
        "1":[[(-.16,.286),(.025,.43),(.025,-.43)],[(-.16,-.43),(.206,-.43)]],
        "4":[[(.123,.43),(-.246,-.15),(.276,-.15)],[(.123,.28),(.123,-.44)]],
        "A":[[(-.246,-.459),(-.06,.43),(.06,.43),(.246,-.459)],[(-.18,-.116),(.18,-.116)]],
    }
    rot = rotation(y=angle)
    for i,c in enumerate(text):
        for stroke in glyphs[c]:
            for (x,y),(u,v) in zip(stroke,stroke[1:]):
                a = (x+i*.723)*h
                b = (u+i*.723)*h
                d = Vector((v-y,x-u,0)).normalized()*(h*.069)
                q = Vector((a,y*h,0))
                r = Vector((b,v*h,0))
                t = (r-q).normalized()*(h*.031)
                pts = (q-t-d,r+t-d,r+t+d,q-t+d)
                start = len(p.verts)
                p.verts.extend(Vector(position)+rot @ k for k in pts)
                p.face(tuple(range(start+3,start-1,-1)),"ink")


def pigment(colour):
    return tuple((v/255)**2.2 for v in bytes.fromhex(colour))


def material(name,colour):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bs = mat.node_tree.nodes.get("Principled BSDF")
    bs.inputs['Base Color'].default_value = (*pigment(colour),1)
    bs.inputs['Roughness'].default_value = dict(glass=.085,lamp=.23,red=.28,silver=.32,steel=.46,
                                              rubber=.88,canvas=.92,alloy=.54).get(name,.69)
    bs.inputs['Metallic'].default_value = dict(silver=.82,steel=.68,alloy=.55,glass=.63).get(name,.035)
    return mat


def proof(scene,group):
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.color = (1.14,1.15,1.19)
    scene.view_settings.exposure = 1.
    scene.cycles.samples = 4
    scene.render.resolution_x,scene.render.resolution_y = 760,465
    scene.render.image_settings.file_format = 'JPEG'
    for angle,energy in (((-.45,.66,-.34),3.2),((.63,-.75,-.15),1.7)):
        bpy.ops.object.light_add(type='SUN',rotation=angle)
        bpy.context.object.data.energy = energy
        bpy.context.object.data.angle = .23
    bpy.ops.object.camera_add()
    cam = scene.camera = bpy.context.object
    cam.data.type = 'ORTHO'
    bounds = [obj.matrix_world @ Vector(p) for obj in group.objects
              if obj.type=='MESH' and not obj.hide_render for p in obj.bound_box]
    lo,hi = (Vector(f(axis) for axis in zip(*bounds)) for f in (min,max))
    width,length,height = hi-lo
    aspect = scene.render.resolution_x/scene.render.resolution_y
    for name,direction,w,h in [('front',(0,1,0),width,height),('rear',(0,-1,0),width,height),
                               ('side',(-1,0,0),length,height),('roof',(0,0,1),length,width)]:
        cam.location = (lo+hi)/2+Vector(direction)*22
        cam.rotation_euler = Vector(direction).to_track_quat('Z','Y').to_euler()
        if name=='roof':
            cam.rotation_euler.z = pi/2
        cam.data.ortho_scale = 1.08*max(w,h*aspect)
        scene.render.filepath = str(ROOT/(group.name+"_"+name+".jpg"))
        bpy.ops.render.render(write_still=True)


def weather(mat,frame,wear,fuel,exhaust,muzzle,model,deposit,service,broken=0.):
    """Sample wear in metres, before splitting the paint at UV seams."""
    tree = mat.node_tree
    def node(kind):
        return tree.nodes.new("ShaderNode"+kind)

    def wire(value,target):
        if isinstance(value,bpy.types.NodeSocket):
            tree.links.new(value,target)
        else:
            target.default_value = value

    def math(op,a,b):
        n = node("Math")
        n.operation = op
        wire(a,n.inputs[0])
        wire(b,n.inputs[1])
        return n.outputs[0]

    def mix(a,b,factor,mode="MIX"):
        n = node("MixRGB")
        n.blend_type = mode
        for i,k in enumerate((factor,a,b)):
            wire(k,n.inputs[i])
        return n.outputs[0]

    def noise(scale,stretch=None,coords=None):
        tex = node("TexNoise")
        pos = position if coords is None else coords
        if stretch:
            v = node("VectorMath")
            v.operation = "MULTIPLY"
            wire(pos,v.inputs[0])
            wire(stretch,v.inputs[1])
            pos = v.outputs[0]
        wire(pos,tex.inputs['Vector'])
        wire(scale,tex.inputs['Scale'])
        wire(3.,tex.inputs['Detail'])
        return tex.outputs[0]

    def times(a,b):
        return math("MULTIPLY",a,b)

    def add(a,b):
        return math("ADD",a,b)

    def ramp(v,lo,hi):
        n = node("MapRange")
        for i,k in enumerate((v,lo,hi)):
            wire(k,n.inputs[i])
        n.clamp = True
        return n.outputs[0]

    def distance(point,scale):
        delta = node("VectorMath")
        delta.operation = "SUBTRACT"
        wire(position,delta.inputs[0])
        wire(point,delta.inputs[1])
        vec = node("VectorMath")
        vec.operation = "MULTIPLY"
        wire(delta.outputs[0],vec.inputs[0])
        wire(scale,vec.inputs[1])
        n = node("VectorMath")
        n.operation = "LENGTH"
        wire(vec.outputs[0],n.inputs[0])
        return n.outputs["Value"]

    def drips(fleck):
        # Runs start at the fasteners and drains, in the vehicle frame.
        stain = 0.
        for px,py,pz,length in model.drains:
            reach = ramp(z,py,py-length)
            radius = distance((px,-pz,py),(9.,54.,0.))
            drop = times(ramp(radius,1.,.16),ramp(z,py+.014,py))
            stain = math("MAXIMUM",stain,times(drop,add(1.,times(-1.,reach))))
        return times(stain,times(ramp(up,.33,.02),add(.45,fleck)))

    bs = tree.nodes["Principled BSDF"]
    geom = node("NewGeometry")
    coords = node("TexCoord")
    coords.object = frame
    position = coords.outputs["Object"]
    xyz = node("SeparateXYZ")
    wire(position,xyz.inputs[0])
    x,y,z = xyz.outputs
    x = add(x,times(-APART,math("ROUND",times(x,1/APART),0)))
    place = node("CombineXYZ")
    for i,value in enumerate((x,y,z)):
        wire(value,place.inputs[i])
    position = place.outputs[0]
    normal = node("SeparateXYZ")
    wire(geom.outputs["Normal"],normal.inputs[0])
    up = ramp(normal.outputs[2],.1,.9)
    colour = tuple(bs.inputs['Base Color'].default_value)
    if mat.name in model.deck:
        colour = mix(colour,(*pigment(model.deck[mat.name]),1),ramp(normal.outputs[2],.72,.96))
    camo = model.camo
    if camo and mat.name in ("panel","hull","armor","weld","grip"):
        # Snap a single 3D pattern to the PLA camouflage grid before applying
        # dust. Adjacent plates and the gun share continuous colour boundaries.
        grid = node("VectorMath")
        grid.operation = 'SNAP'
        wire(position,grid.inputs[0])
        wire((.095,)*3,grid.inputs[1])
        for tint,scale,threshold in zip(camo,(1.27,1.85,1.61),(.523,.602,.623),strict=True):
            if model.airborne:
                # The aircraft photos show broad sprayed patches about 2.5 times the ground pattern.
                field = noise(scale/2.5,(1.,.72,1.2),position)
                mask = ramp(field,threshold-.01,threshold+.01)
            else:
                field = noise(scale,(1.,.72,1.2),grid.outputs[0])
                mask = math("GREATER_THAN",field,threshold)
            colour = mix(colour,(*pigment(tint),1),mask)
    rough = bs.inputs['Roughness'].default_value
    metal = bs.inputs['Metallic'].default_value
    ambient = 1.
    if mat.name=="glass" and model.screen:
        span,bottom,top = model.screen[:3]
        blades = model.screen[3] if len(model.screen)>3 else 2
        height = ramp(z,bottom,top)
        sky = ramp(add(height,times(x,.08)),.59,.99)
        colour = mix((*pigment("182523"),1),(*pigment("789091"),1),times(sky,.65))
        # Dust outside each blade sweep and against the lower seal.
        lateral = math("ABSOLUTE",x,0)
        lane = times(add(x,span),blades/(2*span))
        across = add(times(math("FRACT",lane,0),2),-1)
        # The blade arcs end at the pillars. Side windows only collect rim dust.
        arc = add(height,times(.31,times(ramp(lateral,span+.045,span),times(across,across))))
        grit = math("MAXIMUM",ramp(arc,.937,1.04),ramp(height,.096,.01))
        if model.airborne:
            # The lower seal belongs to the windscreen. Chin panes continue below it.
            grit = times(grit,ramp(z,bottom-.096*(top-bottom),bottom))
        dirt = times(grit,times(.205,noise(51.)))
        colour = mix(colour,(*pigment("977b5d"),1),dirt)
        rough = add(.124,times(.83,dirt))
        metal = .18
        wire(.41,bs.inputs["Coat Weight"])
        wire(.11,bs.inputs["Coat Roughness"])
        if "Glass" in model.parts:
            wire(.32,bs.inputs["Alpha"])
    elif mat.name in ("glass","optic"):
        # A violet coating over a darker interior. Tilted glass also catches the sky.
        reflection = ramp(add(z,times(x,.17)),1.56,2.59)
        tone = mix((.004,.012,.014,1),(.033,.007,.034,1),reflection)
        gleam = ramp(add(z,times(x,.195)),2.491,2.61)
        colour = mix(tone,(.029,.066,.071,1),gleam)
        rough,metal = .085,.63
        wire(.72,bs.inputs["Coat Weight"])
        wire(.07,bs.inputs["Coat Roughness"])
    elif model.airborne and mat.name not in ("lamp","red","night","ink"):
        # Thin composite skins pick up grime at joins and behind the engine.
        # The elevation in the aircraft's local frame has no relation to soil.
        small = model.name.endswith("ScoutDrone")
        scale = 26 if small else 1.6
        grain = noise(scale*21)
        broad = noise(scale)
        bevel = node("Bevel")
        bevel.samples = 5
        wire(.00045 if small else .002,bevel.inputs["Radius"])
        wire(bevel.outputs[0],bs.inputs["Normal"])
        ao = node("AmbientOcclusion")
        ao.samples = 8
        wire(.014 if small else .15,ao.inputs["Distance"])
        ambient = ao.outputs["AO"]
        colour = mix(colour,add(.86,times(.26,broad)),1.,"MULTIPLY")
        colour = mix(colour,ambient,.36,"MULTIPLY")
        rough = add(rough,add(times(.22,grain),-.11))
        if exhaust:
            soot = ramp(add(distance(*exhaust),times(.56,broad)),1.46,.59)
            ash = (*pigment(model.paint["soot"]),1) if "soot" in model.paint else (.034,.029,.025,1)
            colour = mix(colour,ash,times(.55,soot))
        if wear and service and mat.name in ("hull","armor","panel","rubber","trim"):
            # Parked gear picks up dry grit. Keep the airborne finish clear of road mud.
            grit = add(times(.43,grain),times(.57,broad))
            dust = times(ramp(add(z,times(.48,broad)),1.47,.85),times(deposit,ramp(grit,.29,.71)))
            colour = mix(colour,(*pigment("94795b"),1),dust)
            if mat.name in model.deck:
                rough = add(.81,times(.18,add(grain,-.5)))
                oil = drips(grain)
                colour = mix(colour,(*pigment("241e17"),1),times(.78,oil))
                rough = add(rough,times(-.39,oil))
                for center,scale in wear:
                    contact = ramp(add(distance(center,scale),times(.66,grain)),1.53,1.19)
                    rub = times(service,times(up,contact))
                    tint = mix((*pigment("272823"),1),(*pigment("82765e"),1),ramp(grit,.48,.68))
                    colour = mix(colour,tint,rub)
                    rough = add(rough,times(-.27,rub))
    elif mat.name not in ("lamp","red","night","ink"):
        grain = noise(88.)
        broad = noise(1.13)
        fleck = noise(32.)
        runs = noise(21.,(1.,1.,.68 if model.screen else .076))
        mottled = add(times(broad,.54),times(fleck,.46))
        bevel = node('Bevel')
        bevel.samples = 6
        wire(.007,bevel.inputs['Radius'])
        bump = node("Bump")
        wire(bevel.outputs[0],bump.inputs["Normal"])
        wire(grain,bump.inputs["Height"])
        wire(.006 if mat.name=="grip" else .0022,bump.inputs["Distance"])
        wire(.85 if mat.name=="grip" else .42,bump.inputs["Strength"])
        wire(bump.outputs[0],bs.inputs["Normal"])
        ao = node("AmbientOcclusion")
        ao.samples = 8
        wire(.17,ao.inputs["Distance"])
        ambient = ao.outputs["AO"]
        # Runs in the vertical paint, worn sand on flat surfaces and dirt
        # washed off the road wheels. Use hull space so islands cannot shift them.
        streak = add(times(runs,.72),times(broad,.28))
        stain = 0. if model.screen else times(ramp(streak,.51,.72),ramp(up,.91,.32))
        colour = mix(colour,add(.15,add(times(1.31,broad),times(.35,fleck))),
                     add(1.,times(-.66,up)) if service else 1.,"MULTIPLY")
        grit = add(times(grain,.39),times(mottled,.61))
        rubber = mat.name=="rubber"
        hub = mat.name=="hub"
        paint = mat.name in ("panel","hull","armor","weld","grip","hub","turret","skirt","relikt","salvage","repaint")
        scuff = 0.
        if paint:
            for center,scale in wear:
                scuff = math("MAXIMUM",scuff,ramp(add(distance(center,scale),times(fleck,.76)),1.61,.98))
        if service:
            if mat.name=="rust":
                colour = (*pigment("393937"),1)
                metal = .58
            if mat.name not in ("rubber","rust"):
                # Dust settles at the feet of bolts and hatch coamings. Limit
                # the search to a few centimetres so it cannot span a deck.
                recess = node("AmbientOcclusion")
                recess.samples = 12
                wire(.064,recess.inputs["Distance"])
                shelter = ramp(recess.outputs["AO"],.97,.41)
                film = add(.032,times(up,add(.047,times(.56,shelter))))
                dust = times(times(film,deposit),add(.51,grit))
                dust = times(dust,add(1.,times(-.85,scuff)))
                colour = mix(colour,(*pigment("a47e59"),1),dust)
                if model.screen:
                    if mat.name in ("hull","panel","armor"):
                        stain = drips(fleck)
                else:
                    overhead = node("AmbientOcclusion")
                    overhead.samples = 8
                    wire(.36,overhead.inputs["Distance"])
                    wire((0,0,1),overhead.inputs["Normal"])
                    runoff = times(ramp(overhead.outputs["AO"],.98,.54),ramp(runs,.429,.612))
                    stain = add(stain,times(times(runoff,ramp(up,.6,.1)),service*1.52))
        if not rubber:
            if not service:
                dust = times(add(.116*deposit,times(.57*deposit,up)),ramp(add(times(.77,broad),times(.23,grit)),.33,.68))
                colour = mix(colour,(.612,.464,.297,1),dust)
            grime = (.026,.019,.012,1) if service else (.117,.076,.044,1)
            colour = mix(colour,grime,times(stain,.37))
        if paint:
            dot = node("VectorMath")
            dot.operation = "DOT_PRODUCT"
            wire(bevel.outputs[0],dot.inputs[0])
            wire(geom.outputs["Normal"],dot.inputs[1])
            edge = ramp(dot.outputs["Value"],.991,.918)
            skirt = times(ramp(math("ABSOLUTE",x,0),1.69,1.79),ramp(z,.97,.66))
            contact = math("MAXIMUM",scuff,skirt)
            abrasion = add(times(.69,fleck),times(.31,grain))
            chips = times(times(contact,edge),ramp(abrasion,.559,.676))
            colour = mix(colour,(.093,.071,.047,1),times(scuff,.23))
            colour = mix(colour,(.071,.058,.043,1),chips)
            metal = add(metal,times(.52,chips))
            if service:
                # Crew boots polish a broad patch but break paint only on the lip.
                rub = times(times(scuff,ramp(mottled,.34,.61)),service)
                colour = mix(colour,(.026,.028,.022,1),times(.74,rub))
                bare = times(times(contact,edge),times(service,ramp(abrasion,.456,.607)))
                colour = mix(colour,(.216,.177,.125,1),bare)
                rough = add(rough,times(-.31,rub))
                metal = math("MAXIMUM",metal,times(.73,bare))
        # A van on road tyres throws a lower spray than a heavy off-road truck.
        height = z if model.spray==1.42 else times(z,1.42/model.spray)
        dustline = add(height,times(add(mottled,-.5),1.48))
        mud = times(ramp(dustline,1.24,.66),ramp(add(times(grain,.23),streak),.38,.712))
        splash = times(ramp(height,1.42,.78),ramp(add(times(grain,.63),times(fleck,.37)),.562,.661))
        torn = lambda v: v
        if broken and paint:
            # Dried mud lets go in flakes from the size of a hand down to a
            # thumb, and rain cuts runs in it. The amount stays, its edge breaks.
            flakes = add(times(noise(3.4),.3),add(times(noise(11.),.27),add(times(noise(46.),.27),times(runs,.16))))
            def torn(v):
                edge = ramp(add(v,times(4.2,add(flakes,-.5))),.45,.55)
                return add(times(v,1-broken),times(edge,broken))
        # Rubber holds a film of pale road dust. Opaque mud is concentrated
        # on the lower hull, behind the wheels and along the skirt bottoms.
        if not (rubber or hub):
            colour = mix(colour,(.109,.071,.041,1),times(torn(ramp(height,1.22,.56)),.48))
        colour = mix(colour,(.134,.099,.063,1),times(mud,.08 if rubber else .32 if hub else .75))
        colour = mix(colour,(.321,.233,.141,1),times(splash,.24 if rubber else .72))
        if service:
            # Damp clumps around the suspension, with lighter dried splatter
            # reaching the skirts. Keep the tread and pin shoulders legible.
            clumps = ramp(add(times(noise(6.7),.65),times(grit,.35)),.364,.615)
            depth = times(torn(ramp(dustline,1.42,.51)),service)
            dirt = mix((.021,.016,.012,1),(.146,.096,.057,1),clumps)
            colour = mix(colour,dirt,times(depth,.4 if rubber else .52 if hub else .81))
            crust = times(ramp(add(grain,times(clumps,.32)),.762,.92),depth)
            colour = mix(colour,(.288,.191,.116,1),times(.79,crust))
            rough = add(rough,times(.19,depth))
        if broken and paint:
            # The tracks and wheels throw clods up the sides, fewer the higher they fly.
            thrown = add(times(noise(6.1),.36),times(noise(33.),.64))
            clod = ramp(add(thrown,times(-.15,ramp(height,.75,2.05))),.505,.525)
            colour = mix(colour,mix((.105,.072,.042,1),(.21,.15,.091,1),noise(19.)),times(times(clod,ramp(up,.9,.5)),.85*broken))
            rough = add(rough,times(.2,clod))
            # Knocks take the paint off every exposed corner down to primer, the hardest to steel.
            corner = node('Bevel')
            corner.samples = 8
            wire(.014,corner.inputs['Radius'])
            turn = node("VectorMath")
            turn.operation = "DOT_PRODUCT"
            wire(corner.outputs[0],turn.inputs[0])
            wire(geom.outputs["Normal"],turn.inputs[1])
            knock = times(ramp(turn.outputs["Value"],.997,.965),ramp(add(times(noise(13.),.5),times(noise(71.),.5)),.475,.505))
            colour = mix(colour,(.052,.035,.025,1),times(knock,broken))
            steel = times(knock,ramp(noise(46.),.5,.54))
            colour = mix(colour,(.2,.19,.17,1),times(steel,broken))
            metal = math("MAXIMUM",metal,times(.7*broken,steel))
        rough = add(rough,add(times(grit,1.1),-.51))
        if mat.name in ("hull","panel","armor","grip","alloy","steel","trim"):
            oil = 0.
            for point in fuel:
                spot = distance(point,(2.3,1.96,4.6))
                oil = add(oil,ramp(add(spot,times(fleck,1.2)),1.53,.81))
            colour = mix(colour,(.058,.039,.023,1),times(oil,.85))
            rough = add(rough,times(-.42,oil))
            soot = ramp(add(distance(*exhaust),times(broad,.74)),1.45,.63) if exhaust else 0.
            powder = 0.
            if muzzle:
                # On a short barrel the bow can project beyond the muzzle.
                tip = model.parts["Emitter"].pivot
                cloud = distance((tip.x,muzzle,tip.y),(5.7,2.71,5.7))
                powder = ramp(add(cloud,times(fleck,.43)),1.32,.38)
            colour = mix(colour,(.023,.019,.016,1),math("MAXIMUM",soot,powder))
        colour = mix(colour,ambient,.51,"MULTIPLY")
    for slot,value in (("Base Color",colour),("Roughness",rough),("Metallic",metal)):
        wire(value,bs.inputs[slot])
    channels = node("CombineColor")
    for i,value in enumerate((ambient,rough,metal)):
        wire(value,channels.inputs[i])
    target = node("TexImage")
    tree.nodes.active = target
    return tree,target,colour,channels.outputs[0]


def reuse_paint(file,name,meshes):
    """Keep the exact UVs used by the shipped FBX, including its stencil strip."""
    def values(items,key,count=1):
        data = np.empty(count*len(items),dtype=np.int32 if count==1 else np.float32)
        items.foreach_get(key,data)
        return data

    def corners(mesh):
        # Blender can number bevel faces differently. Match the same oriented
        # polygon starting at its lowest corner. Never guess at coincident faces.
        points = list(map(tuple,values(mesh.vertices,'co',3).reshape(-1,3)))
        faces = {}
        for face in mesh.polygons:
            ids = tuple(face.loop_indices)
            path = tuple(points[v] for v in face.vertices)
            i = path.index(min(path))
            # A bevel can repeat a corner. Break ties using the whole oriented face.
            if path.count(path[i])>1:
                i = min(range(len(path)),key=lambda j:path[j:]+path[:j])
            faces[path[i:]+path[:i]] = ids[i:]+ids[:i]
        if len(faces)!=len(mesh.polygons):
            raise ValueError(f"{mesh.name}: ambiguous bevel polygons")
        return faces

    with bpy.data.libraries.load(str(file),link=True) as (_,src):
        src.collections = [name]
    master = src.collections[0]
    try:
        expected = {o.name for o in master.objects if o.type=='MESH' and not o.name.endswith('_Running_LOD1')}
        if expected!={o.name for o in meshes}:
            raise ValueError(f"{name}: parts changed, rebuild the complete model")
        for obj in meshes:
            original = master.objects[obj.name]
            mesh, old = obj.data, original.data
            if (obj.matrix_basis!=original.matrix_basis or len(mesh.vertices)!=len(old.vertices) or
                len(mesh.loops)!=len(old.loops) or len(mesh.polygons)!=len(old.polygons)):
                raise ValueError(f"{obj.name}: geometry changed, rebuild and export the complete model")
            coords = values(old.uv_layers["Paint"].data,"uv",2)
            if (not np.array_equal(values(mesh.loops,'vertex_index'),values(old.loops,'vertex_index')) or
                not np.array_equal(values(mesh.polygons,'loop_start'),values(old.polygons,'loop_start')) or
                not np.array_equal(values(mesh.vertices,'co',3),values(old.vertices,'co',3))):
                after, before = corners(mesh), corners(old)
                if after.keys()!=before.keys():
                    raise ValueError(f"{obj.name}: bevel faces changed, rebuild the complete model")
                order = np.empty(len(mesh.loops),dtype=np.int32)
                for face,ids in after.items():
                    order[list(ids)] = before[face]
                coords = coords.reshape(-1,2)[order].ravel()
            mesh.uv_layers["Paint"].data.foreach_set("uv",coords)
    finally:
        bpy.data.libraries.remove(master.library)


def well_shade(pixels):
    # A strip beside the registration ink lets light fall off down the hatch wall.
    size = len(pixels)
    depth = np.linspace(0,1,size//8,dtype=np.float32)[:,None]
    pixels[-size//64:,size//8:size//4,:3] = np.array(pigment("92836f"))*depth**5


def well_uv(mesh):
    # crew_well appends one material slot, even if the roof already uses night.
    uv = mesh.uv_layers.active.data
    walls = [p for p in mesh.polygons if p.material_index==len(mesh.materials)-1 and p.loop_total==4]
    if len(walls)!=WELL_SIDES:
        raise ValueError(f"{mesh.name}: incomplete hatch lining")
    for face in walls:
        for index,point in zip(face.loop_indices,((.13,.989),(.248,.989),(.248,.995),(.13,.995))):
            uv[index].uv = point


def unwrap(meshes,chosen,size):
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = meshes[0]
    for o in chosen.values():
        o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=.91,island_margin=0,correct_aspect=False)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(shape_method='AABB',margin_method='FRACTION',margin=3/size,rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    # The registration is cut as solid letter shapes. Give all those faces
    # a shared ink sample with enough padding to survive compressed mipmaps.
    for data in chosen:
        uv = data.uv_layers.active.data
        a = np.empty((len(uv),2),dtype=np.float32)
        uv.foreach_get("uv",a.ravel())
        a[:,1] *= .984375
        uv.foreach_set("uv",a.ravel())
        ink = data.materials.find("ink")
        for poly in data.polygons:
            if poly.material_index==ink:
                for j in poly.loop_indices:
                    uv[j].uv = (.5,.9921875)
    print("Packed",len(chosen),"meshes",flush=True)


def islands(data):
    """Keep each plate whole when shedding the skirts or crushing the roof fittings."""
    neighbours = [[] for _ in data.vertices]
    for a,b in (e.vertices for e in data.edges):
        neighbours[a].append(b)
        neighbours[b].append(a)
    seen = set()
    for i in range(len(neighbours)):
        if i in seen:
            continue
        part = [i]
        seen.add(i)
        for v in part:
            for other in neighbours[v]:
                if other not in seen:
                    part.append(other)
                    seen.add(other)
        yield part


def lettering(obj):
    """Stencilled numbers: flat loose shapes that take their colour from the ink strip of the sheet."""
    mesh = obj.data
    where = {}
    for loop,texel in zip(mesh.loops,mesh.uv_layers["Paint"].data):
        where[loop.vertex_index] = texel.uv.y
    found = []
    for ids in islands(mesh):
        if min(where.get(i,0) for i in ids)>=.984375:
            points = np.array([mesh.vertices[i].co for i in ids])
            if np.linalg.svd(points-points.mean(0),compute_uv=False)[-1]<.002*len(ids)**.5:
                found.append(ids)
    return found


# What comes off a vehicle in play: a truck's load, and a gun or launcher with its ring. It is painted standing this many metres
# aside, or the bed and the ring keep its shade in their paint, pure black, once it is gone. While it is there the game's own
# contact shade does that work. `weather` takes the way back out, so that the paint itself stays the same.
APART = 64
LOOSE = ("Freight","Turret","Cradle","Emitter")


def bake(model,meshes,mats,master):
    # Unique islands on hull and mounts. Linked wheels and shoes reuse the same paint.
    scene = bpy.context.scene
    scene.cycles.samples = 4
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    size = 1024 if model.name.endswith("ScoutDrone") else 2048
    scene.render.bake.margin = 4
    scene.render.bake.margin_type = 'EXTEND'
    chosen = {}
    for o in meshes:
        chosen.setdefault(o.data,o)
    if master:
        reuse_paint(master,model.name,meshes)
    else:
        unwrap(meshes,chosen,size)
    bpy.ops.object.select_all(action='DESELECT')
    loose = {o for o in meshes if any(tag in o.name.removeprefix(model.name) for tag in LOOSE)}
    shown = {o:o.hide_render for o in loose}
    copies = []
    for o in chosen.values():
        copy = o.copy()
        copy.data = o.data.copy()
        # A stencil casts no shade. It would stay on the paint when a wreck loses its numbers.
        if letters:=lettering(copy):
            mesh = bmesh.new()
            mesh.from_mesh(copy.data)
            points = list(mesh.verts)
            bmesh.ops.delete(mesh,geom=[points[i] for ids in letters for i in ids],context='VERTS')
            mesh.to_mesh(copy.data)
            mesh.free()
        copy.hide_render = False
        if o.hide_render:
            copy.location.x += 9
        elif o in loose:
            copy.location.x += APART
        scene.collection.objects.link(copy)
        copy.select_set(True)
        o.hide_render = True
        copies.append(copy)
    # A linked twin is painted once, but would stand in its own place all the same.
    for o in loose:
        o.hide_render = True
    bpy.context.view_layer.objects.active = copies[0]
    bpy.ops.object.join()
    target = copies[0]
    MODELS.mkdir(parents=True,exist_ok=True)
    images = []
    for i,suffix in enumerate(("_Normal","","_Mask")):
        name = model.atlas.name+suffix
        # The edge of a flake needs a colour sheet twice as fine. Finish and relief stay as they are.
        side = size*2 if model.broken and i==1 else size
        image = bpy.data.images.new(name,side,side,alpha=False)
        image.colorspace_settings.name = 'sRGB' if not suffix else 'Non-Color'
        for tree,node,colour,mask in mats:
            node.image = image
            if i:
                emit = tree.nodes.new("ShaderNodeEmission")
                inp = emit.inputs["Color"]
                value = colour if i==1 else mask
                if isinstance(value,bpy.types.NodeSocket):
                    tree.links.new(value,inp)
                else:
                    inp.default_value = value
                tree.links.new(emit.outputs[0],tree.nodes["Material Output"].inputs["Surface"])
            tree.nodes.active = node
        result = bpy.ops.object.bake(type='EMIT' if i else 'NORMAL')
        if 'FINISHED' not in result:
            raise RuntimeError(f"Bake failed for {name}")
        pixels = np.empty((side,side,4),dtype=np.float32)
        image.pixels.foreach_get(pixels.ravel())
        if not pixels[:,:,:3].any():
            # A full temporary disk leaves the sheet black and still counts as finished.
            raise RuntimeError(f"Bake of {name} is black")
        pixels[-side//64:,:,:] = ((.5,.5,1,1),(*pigment(model.paint["ink"]),1),(1,.81,0,1))[i]
        if model.well and i==1:
            well_shade(pixels)
        image.pixels.foreach_set(pixels.ravel())
        image.filepath_raw = str(MODELS/(name+".png"))
        image.file_format = 'PNG'
        image.save()
        print("Baked",name,flush=True)
        images.append(image)
    bpy.data.objects.remove(target,do_unlink=True)
    for o,hidden in shown.items():
        o.hide_render = hidden
    if master:
        return
    mat = material("Master "+model.name,"ffffff")
    tree = mat.node_tree
    bs = tree.nodes["Principled BSDF"]
    normal,base,mask = [tree.nodes.new('ShaderNodeTexImage') for _ in images]
    for i,(node,img) in enumerate(zip((normal,base,mask),images)):
        node.image = img
        node.location = (-780,450-i*345)
    bump = tree.nodes.new('ShaderNodeNormalMap')
    split = tree.nodes.new('ShaderNodeSeparateColor')
    bump.location = (-399,423)
    split.location = (-399,-240)
    tree.links.new(normal.outputs[0],bump.inputs["Color"])
    tree.links.new(bump.outputs[0],bs.inputs["Normal"])
    tree.links.new(base.outputs[0],bs.inputs["Base Color"])
    tree.links.new(mask.outputs[0],split.inputs[0])
    tree.links.new(split.outputs[1],bs.inputs["Roughness"])
    tree.links.new(split.outputs[2],bs.inputs["Metallic"])
    pane = None
    for mesh,obj in chosen.items():
        if model.well and obj.name==model.name+model.well[2][-1]:
            well_uv(mesh)
        mesh.materials.clear()
        if obj.name.endswith("_Glass"):
            if pane is None:
                pane = mat.copy()
                pane.node_tree.nodes["Principled BSDF"].inputs["Alpha"].default_value = .32
            mesh.materials.append(pane)
        else:
            mesh.materials.append(mat)
        mesh.polygons.foreach_set('material_index',[0]*len(mesh.polygons))
        obj.hide_render = obj.name.endswith(("_Debris","_Breach"))


def distant(model,meshes):
    """Keep the contact contour and wheel faces using the same UVs as the rig."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes:
        if not o.name.startswith(tuple(model.name+'_'+s for s in ("Belt","Pad","Drive","Idler","Roll","Arm"))):
            continue
        copy = o.copy()
        copy.data = o.data.copy()
        model.group.objects.link(copy)
        copy.select_set(True)
        bpy.context.view_layer.objects.active = copy
    bpy.ops.object.join()
    obj = bpy.context.object
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    obj.name = obj.data.name = model.name+"_Running_LOD1"
    dec = obj.modifiers.new("Distant","DECIMATE")
    dec.ratio = .24
    bpy.ops.object.modifier_apply(modifier=dec.name)
    obj.hide_render = True
    print("Distant gear",len(obj.data.loops)-2*len(obj.data.polygons),flush=True)
