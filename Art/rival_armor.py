"""Bodywork, markings and stowage for the resident fleet."""
from math import hypot, isfinite, tau

import bpy
from mathutils import Vector

import machines
from machines import FieldModel, SIDES, grab, roof_hatch, slide, studs, tracks, wheels
from mesh import ROOT, blender, circle, rotation


def bars(m, center, width, length, tilt=0, bank=0):
    """Two interrupted ivory bars on a vermilion field, visible from above."""
    plane=rotation(tilt,0,bank)
    m.block(center,(width,.038,length),"team",.024,plane)
    for s in SIDES:
        for end in SIDES:
            offset=plane @ Vector((s*width*.184,.022,end*length*.246))
            m.block(Vector(center)+offset,(width*.119,.015,length*.359),"white",rot=plane)


def rail(part, a, b, lift):
    a,b,d=Vector(a),Vector(b),Vector(lift)
    part.tube([a,a+d*.79,a.lerp(b,.089)+d,b.lerp(a,.089)+d,b+d*.79,b],.024,"alloy")
    part.pipe(a.lerp(b,.5),a.lerp(b,.5)+d,.02,"steel",n=6)


def roll(m, a, b, radius, tile="canvasroll"):
    a,b=Vector(a),Vector(b)
    m.lathe(a,b,[(0,radius*.78),(.045,radius),(.21,radius*.957),(.52,radius),
                 (.81,radius*.972),(.955,radius),(1,radius*.8)],tile,12,top="rim")
    for t in (.167,.775):
        m.pipe(a.lerp(b,t),a.lerp(b,t+.062),radius+.01,"alloy" if tile=="hull" else "web",n=12)
        m.detail.block(a.lerp(b,t+.032)+Vector((0,radius+.008,0)),(.088,.028,.078),"steel",.01)


def lamps(m, front, rear):
    # Keep the tail lenses under the existing brake and service effects.
    x,y,z=front
    machines.lights(m,x,y,z)
    for s in SIDES:
        machines.cage(m.detail,s*x,y,z-.051,.412,.207)
        u,h,w=rear
        m.rounded((s*u,h,w-.147),(.356,.197,.175),"trim",.022)
        m.pipe((s*u,h,w-.083),(s*u,h,w-.013),.077,"steel",cap="red",n=12)
        m.detail.pipe((s*(u+.116),h,w-.083),(s*(u+.116),h,w-.039),.04,"amber",n=8)


class Grom(FieldModel):
    """The editable assembly lives outside the generated fleet collection."""
    def __init__(self):
        super().__init__("Tank")

    def assemble(self, material, group):
        with bpy.data.libraries.load(str(ROOT/"Art"/"Grom.blend")) as (_, source):
            source.collections = ["Grom"]
        rig = source.collections[0]
        if not rig or rig.children:
            raise ValueError("Grom.blend needs a single flat Grom collection")
        pitch, radius, stroke = (rig[k] for k in ("pitch","radius","stroke"))
        if not (0 < pitch < radius and 0 < stroke < radius and isfinite(radius) and rig["teeth"]>0):
            raise ValueError("Grom: invalid track pitch, wheel radius or suspension stroke")
        parts = {obj.name:obj for obj in rig.objects}

        def take(name, kind="MESH"):
            obj = parts.pop(name, None)
            if not obj or obj.type!=kind or obj.parent or obj.constraints or obj.hide_viewport:
                raise ValueError(f"Grom: missing or invalid free joint {name}")
            if not all(isfinite(x) for row in obj.matrix_basis for x in row) or min(obj.scale)<=0:
                raise ValueError(f"Grom: invalid transform on {name}")
            return obj

        def mesh(tag=""):
            obj = take(self.name+("_"+tag if tag else ""))
            if (obj.scale-Vector((1,1,1))).length>.0001 or not obj.data.uv_layers.get("Paint"):
                raise ValueError(f"{obj.name}: apply scale and provide Paint UVs")
            if tag.startswith("Roll") and abs(max(hypot(v.co.y,v.co.z) for v in obj.data.vertices)-radius)>.001:
                raise ValueError(f"{obj.name}: rolling radius differs from the tyre")
            if not tag.startswith("Pad") and obj.matrix_basis.to_quaternion().angle>.0001:
                raise ValueError(f"{obj.name}: apply bind rotation")
            obj.data.materials.clear()
            obj.data.materials.append(material(self.atlas))
            group.objects.link(obj)
            x,y,z = obj.location
            return Vector((x,z,-y))

        def marker(tag, point):
            obj = bpy.data.objects.new(self.name+"_"+tag, None)
            obj.location = blender(point)
            group.objects.link(obj)

        anchors = {"HitTurret":mesh("Turret"), "HitEngine":next(p.pivot for p in self.parts if p.name.endswith("_Breach"))}
        for tag in ("","Detail","Turret_Detail","Cradle","Emitter","Running_LOD1"):
            mesh(tag)
        for side, sign in zip("LR",SIDES):
            front = mesh("Drive"+side+"_Detail")
            rear = mesh("Idler"+side+"_Detail")
            wheels = []
            for i in range(6):
                wheel = mesh(f"Roll{'' if side=='L' else side}{i}_Detail")
                pin = mesh(f"Arm{side}{i}_Detail")
                if (abs(wheel.x-front.x)+abs(pin.x-wheel.x)+abs(pin.y-wheel.y)>.001 or
                        wheel.z-pin.z<=stroke or wheels and abs(wheel.y-wheels[0].y)>.001):
                    raise ValueError(f"Grom: misaligned swing arm {side}{i} or impossible travel")
                wheels.append(wheel)
            shoes = [mesh(f"Belt{side}_Detail")]+[mesh(f"Pad{side}{i:02}_Detail") for i in range(1,64)]
            anchors["HitTrack"+side] = (front+rear)*.5
            anchors["HitHull"] = Vector((0,front.y,0))
            r = wheels[0].y-shoes[0].y
            hubs = [front,*wheels,rear]
            perimeter = (rear-front).length + tau*r
            for a,b in zip(hubs,hubs[1:]):
                if b.z<=a.z or (b-a).length<=2*radius:
                    raise ValueError(f"Grom: overlapping or reversed wheels on {side}")
                perimeter += (b-a).length
            if (sign*front.x<=0 or abs(front.y-rear.y)+abs(front.x-rear.x)>.001 or
                    abs(front.z+rear.z)+abs(shoes[0].z)+abs(wheels[0].z+wheels[-1].z)>.001 or
                    abs(tau*r-pitch*rig["teeth"])>.001 or abs(perimeter-len(shoes)*pitch)>.001):
                raise ValueError(f"Grom: {side} track length or drive pitch mismatch")
            for i,shoe in enumerate(shoes):
                if abs(shoe.x-front.x)>.001 or abs((shoe-shoes[i-1]).length-pitch)>.004:
                    raise ValueError(f"Grom: disconnected shoe {side}{i}")
        marker("TrackSpec", (pitch,radius,stroke))
        for zone, anchor in anchors.items():
            box = take(zone,"EMPTY")
            if box.empty_display_type!="CUBE" or box.matrix_basis.to_quaternion().angle>.0001:
                raise ValueError(f"Grom: {zone} must be an axis-aligned box in its part's bind pose")
            size = box.scale * box.empty_display_size
            delta = Vector(blender(anchor))-box.location
            if min(size)<=0 or any(abs(d)>s+.025 for d,s in zip(delta,size)):
                raise ValueError(f"Grom: {zone} detached from its assembly")
            for suffix, sign in (("Min",-1),("Max",1)):
                x,y,z = box.location+Vector((size.x,-size.y,size.z))*sign
                marker(zone+suffix, (x,z,-y))
        if parts:
            raise ValueError(f"Grom: unbound parts {sorted(parts)}")
        bpy.data.collections.remove(rig)
        for part in self.parts[1:]:
            part.object(material,group)


def ifv():
    """Shallow boat bow, low hatch deck and two independently hinged doors."""
    m=FieldModel("IFV")
    tracks(m,rival=True)
    bay=2.1
    m.hull([(y,w,bay-bow,cut,0,(bay+bow)/2) for y,w,bow,cut in (
        (.261,1.475,-1.94,.213),(.819,1.866,-2.946,.294),(1.179,3.074,-3.461,.537),
        (1.502,2.898,-2.453,.322),(1.788,2.378,-1.54,.183))],
        "armor","hull",{(1,0):"dust",(2,0):"hull"})
    m.block((0,1.365,-2.979),(1.954,.069,.803),"hull",.057,rotation(-17.5),top="panel")
    bars(m,(0,1.586,-2.362),.712,.986,-17.5)
    m.rounded((.771,1.581,-2.317),(.559,.101,.937),"trim",.034,rotation(-17.5),top="vent")
    m.block((-.741,1.562,-2.302),(.667,.096,.727),"trim",.146,rotation(-12))
    m.rounded((-.741,1.609,-2.319),(.602,.082,.669),"armor",.027,rotation(-12),cut=.133,top="panel")
    m.block((-.741,1.663,-2.509),(.351,.108,.162),"alloy",.022,front="visor")
    grab(m.detail,-.741,1.693,-2.181,.248,.171)
    lamps(m,(1.193,1.287,-2.995),(1.191,1.327,2.903))
    # Carry the sloping shoulders around a narrow aisle. The step folds
    # below the sill, so the doors can swing without sharing its volume.
    gate=m.joint("Gate",(0,.455,3.041))
    _,hinge,stern=gate.pivot
    sill=hinge+.314
    m.hull([(.263,1.477,1.02,.116,0,2.003),(hinge,1.812,1.176,.067,0,2.319),
            (sill,1.753,1.18,.039,0,2.371)],"armor","pad")
    m.block((0,1.215,bay),(1.603,.934,.036),"night")
    m.hull([(1.667,1.849,1.016,.052,0,2.435),(1.752,1.813,.99,.057,0,2.448),
            (1.801,1.715,.701,.071,0,2.326)],"armor","hull",{(0,4):"trim"})
    m.block((0,sill,2.879),(1.501,.024,.11),"steel")
    for s in SIDES:
        m.hull([(.705,.175,1.025,.041,s*.866,2.329),(.824,.191,1.111,.059,s*.873,2.271),
                (1.178,.718,1.356,.327,s*1.129,2.116),(1.499,.68,1.27,.21,s*1.11,2.139),
                (1.787,.404,.924,.158,s*.973,2.178)],"armor","hull")
        m.block((s*.826,1.232,-3.187),(.098,.101,.61),"alloy",rot=rotation(-17.5))
        rail(m.detail,(s*.732,1.234,-3.361),(s*.977,1.241,-3.237),(0,.067,-.119))
        # Continuous folded rail and sealed round windows along the shoulder.
        m.rounded((s*1.451,1.342,.226),(.235,.171,4.941),"hull",.04)
        for j in range(4):
            z=.094+j*.711
            m.lathe((s*1.246,1.602,z),(s*1.408,1.674,z),
                    [(0,.136),(.787,.119),(1,.091)],"alloy",12,top="visor")
        rail(m.detail,(s*1.226,1.702,-.123),(s*1.226,1.702,2.438),(s*.094,.192,0))
        studs(m.detail,(s*1.56,1.313,-2.054),(s*1.56,1.313,2.479),14,.028,"steel",(s,0,0))
        x=s*.641
        m.rounded((x,1.809,1.344),(1.131,.096,2.316),"armor",.035,top="trim")
        for j in range(3):
            z=.609+j*.735
            m.rounded((x,1.882,z),(1.027,.083,.664),"armor",.024,cut=.172 if j==2 else .095,top="panel")
            m.block((x,1.93,z+.223),(.794,.026,.096),"team")
            if j==2:
                m.block((x,1.924,z-.068),(.624,.022,.208),"trim",.01,top="vent")
            else:
                m.detail.tube([(x-.151,1.911,z-.106),(x-.133,1.958,z-.106),
                               (x+.133,1.958,z-.106),(x+.151,1.911,z-.106)],.016,"steel")
            m.detail.pipe((s*1.139,1.891,z-.109),(s*1.139,1.891,z+.109),.036,"alloy",n=7)
        m.block((s*1.064,1.091,2.736),(.443,.517,.235),"armor",.063)
        m.detail.block((s*1.077,1.113,2.868),(.262,.083,.049),"steel")
        m.block((s*.843,1.232,2.798),(.188,1.027,.289),"trim",.027)
        m.block((s*.898,hinge,2.898),(.117,.176,.409),"armor",.026)
        m.pipe((s*.829,hinge,stern),(s*.963,hinge,stern),.068,"steel",cap="rim",n=8)
        m.block((s*.736,1.211,bay+.302),(.097,.911,.604),"coal")
        m.block((s*.593,sill+.052,bay+.321),(.362,.119,.642),"trim",top="steel")
    # Strapped cases on one side, a padded bench on the other.
    for y in (sill+.295,sill+.653):
        m.rounded((-.556,y,bay+.297),(.431,.357,.579),"crate",.021)
        m.block((-.556,y,bay+.309),(.078,.354,.583),"web")
    m.rounded((.528,sill+.213,bay+.323),(.379,.217,.625),"olive",.043,top="canvas")
    m.rounded((.657,sill+.554,bay+.314),(.113,.491,.593),"canvas",.033)

    y=sill+.493
    for s,side in zip(SIDES,"LR"):
        x=s*.421
        door=m.joint("Door"+side,(s*.84,y,stern))
        # Fold the lip back into the door around the recessed inner face.
        door.hull([(-.062,.743,.881,.045,0,0),(-.03,.811,.944,.051,0,0),
                   (.057,.811,.944,.051,0,0),(.089,.746,.878,.047,0,0),
                   (.089,.614,.734,.044,0,0),(.052,.559,.674,.041,0,0)],
                  "hull","armor",{(4,i):"trim" for i in range(8)},rotation(-90),(x,y,stern))
        door.rounded((x,y,stern+.091),(.647,.719,.096),"armor",.037)
        door.block((x,y+.177,stern+.151),(.376,.122,.036),"visor",.015)
        door.block((s*.174,y-.104,stern+.151),(.071,.204,.045),"steel")
        door.block((x,y+.177,stern-.058),(.391,.137,.034),"trim",front="visor")
        door.bar((s*.213,y-.071,stern-.065),(s*.554,y-.177,stern-.065),.042,.049,"steel")
        for h in (y-.323,y+.323):
            m.block((s*.88,h,stern-.121),(.089,.121,.132),"armor")
            door.pipe((s*.84,h-.078,stern),(s*.84,h+.078,stern),.054,"steel",n=9)
    gate.pipe((-.827,hinge,stern),(.827,hinge,stern),.057,"steel",n=8)
    gate.rounded((0,hinge+.152,stern),(1.649,.311,.093),"alloy",.039)
    gate.block((0,hinge+.206,stern+.061),(1.527,.069,.042),"hazard")
    gate.block((0,hinge+.165,stern-.051),(1.51,.19,.021),"trim",front="vent")
    gate.block((0,hinge+.268,stern-.044),(1.574,.048,.063),"steel")
    d=m.joint("Gate_Detail",gate.pivot)
    for x in (-.706,-.353,0,.353,.706):
        d.block((x,hinge+.165,stern-.063),(.037,.19,.024),"alloy")
    # A narrow round cupola sits ahead of the row of roof hatches.
    m.pipe((-.193,1.741,-.791),(-.193,1.858,-.791),.737,"trim",n=20)
    t=m.joint("Turret",(-.193,1.843,-.791))
    t.lathe((-.193,1.825,-.791),(-.193,2.408,-.791),
            [(0,.692),(.133,.774),(.283,.775),(.927,.529),(1,.487)],"hull",20,top="fleck")
    d=m.joint("Turret_Detail",t.pivot)
    roof_hatch(t,d,-.194,2.394,-.734,.319)
    t.block((.372,2.231,-.969),(.216,.301,.311),"armor",.028,front="visor")
    slide(m,(-.193,2.071,-1.368),(-.193,2.071,-4.392),.072,"alloy")
    rail(d,(-.579,2.216,-.321),(.182,2.216,-.321),(0,.041,.293))
    for s in SIDES:
        d.pipe((-.193+s*.544,2.192,-.67),(-.193+s*.562,2.443,-.678),.041,"trim",n=8)
    return m


def arch(m,x,z,radius,width,base):
    """A rolled wing over a free-standing wheel, with an outboard lip."""
    arc=circle(24)[:13]
    # Sweep a rectangular section round the wheel instead of overlapping bars.
    first=len(m.faces)
    m.sweep([[Vector((x+dx*width,base+v*(radius+dr),z+u*(radius+dr)))
              for dx,dr in ((-.5,-.051),(.5,-.051),(.5,.051),(-.5,.051))]
             for u,v in arc],"armor",wrap=True)
    m.smooth.extend(first+1+4*i+2 for i in range(len(arc)-1))
    side=x+(.5 if x>0 else -.5)*width
    m.detail.tube([(side,base+v*radius,z+u*radius) for u,v in arc],.036,"steel",7)
    m.block((x,base-.11,z+radius),(width,.282,.075),"rubber")


def warden():
    """A narrow scout with a long radiator bonnet and swept front wings."""
    m=FieldModel("Warden")
    d=m.detail
    front, rear = -1.7, 1.58
    wheels(m,(front,rear),1.069,.646,.462,centre="Pressed")
    # Only the nose and footwell are full width below the wings. Leave the
    # steering sweep open all the way back to the narrow dark frame.
    m.hull([(.548,.766,3.823,.156,0,-.69),(.927,.824,4.472,.108,0,-.99),
            (1.234,.824,4.086,.108,0,-.81)],"night")
    m.hull([(.548,1.236,1.466,.126,0,rear),(.927,1.392,1.786,.098,0,rear+.05),
            (1.51,1.392,1.662,.098,0,rear)],"night","armor",
           {(j,i):"armor" for j in (0,1) for i in (3,4,5)})
    m.hull([(.561,1.73,1.617,.103,0,-.069),(1.514,2.133,1.641,.093,0,-.069)],"armor")
    m.block((0,1.114,-2.844),(1.39,.549,.795),"hull",.12)
    m.hull([(1.176,.814,2.871,.132,0,-1.826),(1.399,1.366,2.831,.164,0,-1.846),
            (1.753,1.359,2.172,.167,0,-1.493)],"hull","panel",{(1,0):"grille"})
    m.rounded((0,1.122,-3.226),(1.159,.561,.163),"alloy",.038,rotation(-11),side={(1,0):"grille"})
    m.rounded((0,.829,-3.267),(2.146,.183,.261),"steel",.057)
    for i in range(-5,6):
        d.block((i*.088,1.143,-3.319),(.026,.374,.027),"steel",rot=rotation(-11))
    bars(m,(0,1.761,-1.623),.961,.862)
    m.rounded((0,1.776,-.879),(1.121,.047,.396),"trim",.021,top="louver")
    # The enclosed driving compartment starts behind the front axle.
    sill, eave = 1.563, 2.048
    lower, upper = 1.109, .842
    m.hull([(1.491,1.754,3.414,.196,0,.793),(sill,2*lower,3.078,.211,0,.869),
            (eave,2*upper,2.217,.213,0,.912)],"hull","panel",{(1,0):"glass"})
    m.rounded((0,2.069,.913),(1.822,.087,2.267),"armor",.031,cut=.239)
    m.bar((0,1.551,-.688),(0,2.069,-.204),.077,.071,"armor")
    m.rounded((0,1.48,2.39),(1.597,.641,.233),"armor",.061,rotation(23))
    m.block((0,1.319,2.419),(2.054,.169,.227),"armor",.044)
    m.block((0,1.322,2.552),(.527,.132,.046),"serial")
    door, door_width = -.254, .967
    # Sweep from left glass to right glass. The painted rims follow the
    # cabin rake, with a dark return to each pane and a solid rear quarter.
    jamb=door+door_width/2
    post=jamb+.421
    frame = ((.018,.082),(.079,.064),(.05,.013))
    finish = {(j,i):tile for j,tile in enumerate(("night","hull","armor","hull","night"))
              for i in range(4)}
    for fore,aft in (((-.449,.017),(jamb,post)),((jamb+.062,post+.062),(1.556,1.362))):
        layers=[]
        for s,profile in ((-1,frame),(1,reversed(frame))):
            for depth,edge in profile:
                rake=(lower-upper)*edge/(eave-sill)
                foot,head=s*(lower-rake+depth),s*(upper+rake+depth)
                layers.append([(foot,sill+edge,aft[0]-edge),(head,eave-edge,aft[1]-edge),
                               (head,eave-edge,fore[1]+edge),(foot,sill+edge,fore[0]+edge)])
        m.sweep(layers,"glass",side=finish)
    board_z = -.083
    for s in SIDES:
        for z in (front,rear):
            arch(m,s*1.027,z,.906,.674,.648)
            m.bar((s*.38,.923,z-.766),(s*1.269,1.146,z-.751),.081,.094,"alloy")
        m.block((s*1.079,.704,board_z),(.568,.133,1.462),"alloy",.056,top="vent")
        m.block((s*.698,1.526,-1.522),(1.556,.227,.086),"alloy",.031,
                rotation(0,-90*s),front="louver")
        for i in range(6):
            d.block((s*.744,1.526,-2.054+.22*i),(.052,.18,.049),"hull",rot=rotation(-16))
        m.block((s*(upper+.032),eave,.693),(.118,.081,1.362),"night",.036)
        d.tube([(s*.935,1.731,-.408),(s*1.116,1.832,-.619),(s*1.167,2.046,-.629),
                (s*.741,2.051,-.088)],.029,"steel",7)
        d.rounded((s*1.163,1.973,-.625),(.145,.204,.072),"trim",.031,side={(1,4):"glass"})
        d.bar((s*.222,1.674,-.561),(s*.657,1.951,-.304),.026,.031,"trim")
        machines.jerrycan(d,(s*.824,1.8,2.184),90)
        x, y = s*.879, 1.129
        m.rounded((x,y,-2.761),(.454,.386,.313),"hull",.045)
        m.pipe((x,y,-2.886),(x,y,-2.951),.158,"steel",cap="lamp",n=14)
        machines.cage(d,x,y,-2.901,.314,.316)
        m.rounded((s*.97,1.319,2.513),(.247,.161,.134),"trim",.022,side={(1,4):"red"})
        rail(d,(s*.848,1.72,2.191),(s*.521,1.72,2.191),(0,.041,.162))
    # Carry the spare on its centre boss, clear of both sill and board.
    x, hub = -1.617, 1.433
    m.lathe((x+.457,hub,board_z),(x,hub,board_z),
            [(0,.469),(.185,.599),(.762,.599),(.927,.559),(1,.369),(.847,.317)],"tire",24,top="hub")
    m.pipe((-1.01,hub,board_z),(x-.042,hub,board_z),.106,"armor",.179,"steel",14)
    for u,v in circle(6):
        y,z=hub+.246*u,board_z+.246*v
        d.pipe((x+.077,y,z),(x-.002,y,z),.033,"alloy",cap="steel",n=6)
    for u,v in circle(20):
        y,z=hub+.601*u,board_z+.601*v
        d.bar((x+.359,y,z),(x+.133,y,z),.051,.044,"rubber")
    rail(d,(-1.051,1.003,.65),(-1.051,1.421,.65),(-.117,0,0))
    # Stack the cases aft of the opposite door to leave a clear step.
    for y in (.952,1.323):
        m.rounded((1.157,y,.462),(.388,.353,.418),"olive",.043)
        m.block((1.158,y,.462),(.409,.371,.081),"web",.03)
    m.block((1.057,1.156,door),(.141,.803,door_width),"night",.026)
    m.block((1.126,1.155,door),(.734,.072,.894),"panel",.094,rotation(0,0,-90))
    m.block((1.337,.745,door),(.052,.066,.927),"steel")
    d.block((1.163,1.054,door),(.039,.316,.678),"armor",.022)
    for y in (.929,1.387):
        d.block((1.157,y,door-.408),(.078,.114,.182),"alloy")
        d.pipe((1.198,y-.087,door-.432),(1.198,y+.087,door-.432),.034,"steel",n=7)
    d.block((1.161,1.396,door+.234),(.025,.117,.288),"trim")
    rail(d,(1.161,1.396,door+.102),(1.161,1.396,door+.366),(.104,0,0))
    for z in (door-.322,door+.322):
        d.bar((1.186,.66,z),(1.365,.457,z),.062,.078,"alloy")
    d.block((1.343,.468,door),(.201,.062,.758),"steel",.03,top="vent")
    roll(m,(-.666,1.929,1.955),(.666,1.929,1.955),.173)
    m.pipe((0,2.089,.915),(0,2.211,.915),.674,"trim",n=16)
    t=m.joint("Turret",(0,2.188,.915))
    t.hull([(2.176,1.573,1.503,.409,0,.915),(2.391,1.49,1.489,.366,0,.952),
            (2.763,1.048,1.108,.266,0,1.038)],"armor","hull",
           {(1,2):"team",(1,6):"team",(1,0):"panel"})
    trim=m.joint("Turret_Detail",t.pivot)
    roof_hatch(t,trim,0,2.759,1.119,.354)
    t.rounded((0,2.481,.247),(.529,.368,.306),"hull",.045)
    slide(m,(0,2.484,.236),(0,2.484,-1.69),.071,"alloy")
    for s in SIDES:
        rail(trim,(s*.664,2.436,.722),(s*.659,2.436,1.306),(s*.143,.052,0))
        trim.block((s*.477,2.584,.617),(.242,.099,.095),"visor",rot=rotation(0,-s*43))
    t.pipe((.412,2.622,1.419),(.487,3.482,1.676),.023,"trim",.008,n=6)
    return m


def relay():
    """Square radio shelter, reels and a tilted reflector on a sprung mast."""
    m=FieldModel("AFV")
    wheels(m,(-1.68,.48,1.79),1.052,.567,.444,casing="Relay",centre="Pressed")
    # Step the chassis in at the steering axle. Both sections meet the raised deck.
    m.block((0,.948,-1.845),(.954,.756,1.806),"coal",.079)
    m.hull([(.57,1.409,3.168,.136,0,.584),(1.326,1.61,3.565,.113,0,.782)],"coal")
    # Stop the deck behind the lamp housings, below the shelter's overhang.
    m.rounded((0,1.385,-.037),(2.467,.154,5.499),"armor",.041,cut=.163)
    m.hull([(1.348,2.324,2.157,.138,0,-1.739),(1.783,2.331,2.157,.138,0,-1.739),
            (2.487,2.171,1.661,.163,0,-1.498)],"hull","armor",
           {(1,i):"glass" for i in (0,2,6)})
    m.rounded((0,2.508,-1.517),(2.284,.119,1.799),"hull",.039)
    m.bar((0,1.784,-2.832),(0,2.481,-2.349),.064,.068,"armor")
    m.block((0,1.478,-2.844),(1.184,.457,.079),"grille")
    m.rounded((0,.989,-2.773),(2.449,.196,.292),"alloy",.045)
    lamps(m,(.908,1.531,-2.821),(.932,1.445,2.821))
    m.rounded((0,2.207,1.027),(2.428,1.69,3.092),"armor",.083,top="panel")
    m.rounded((0,3.039,1.027),(2.501,.117,3.181),"hull",.043)
    d=m.detail
    for s in SIDES:
        m.block((s*1.206,1.38,.026),(.209,.144,5.187),"dust",.04)
        m.rounded((s*.996,.939,-.582),(.446,.802,.774),"armor",.064)
        m.block((s*1.095,.563,-.582),(.451,.088,.825),"steel",.034,top="vent")
        # Split the cab side into a narrow quarter light and a full door.
        m.bar((s*1.174,1.761,-2.047),(s*1.088,2.481,-1.93),.074,.089,"hull")
        m.rounded((s*1.17,1.627,-1.431),(.087,.348,1.154),"panel",.019)
        d.block((s*1.222,1.703,-1.041),(.044,.054,.223),"trim",.012)
        d.bar((s*.793,1.807,-2.819),(s*.219,1.956,-2.711),.031,.041,"coal")
        d.tube([(s*1.136,1.824,-2.388),(s*1.384,1.902,-2.407),
                (s*1.384,2.261,-2.407),(s*1.066,2.387,-2.173)],.023,"alloy")
        d.rounded((s*1.384,2.082,-2.412),(.18,.336,.098),"trim",.024,side={(1,4):"glass"})
        for z in (-.338,1.046,2.402):
            m.block((s*1.224,2.205,z),(.091,1.514,.118),"hull",.018)
        m.rounded((s*1.226,2.251,.323),(.121,1.211,1.166),"panel",.029)
        bars(m,(s*1.292,2.34,.323),.54,.912,bank=-s*90)
        d.block((s*1.3,1.879,.323),(.074,.073,.285),"alloy",.014)
        for y in (1.913,2.572):
            d.block((s*1.283,y,-.223),(.066,.138,.106),"steel",.014)
        m.rounded((s*1.219,2.342,1.732),(.068,.785,1.032),"louver",.022)
        for y in (2.071,2.252,2.433,2.614):
            m.block((s*1.267,y,1.732),(.103,.073,1.014),"steel",.021,rotation(0,0,-s*16))
        rail(d,(s*1.133,3.068,-.271),(s*1.133,3.068,2.452),(0,.152,0))
        # One profile from the recessed mounting face to the exposed hub.
        m.lathe((s*.587,2.209,2.541),(s*.587,2.209,3.053),
                [(0,.472),(.18,.502),(.218,.411),(.645,.411),(.672,.502),
                 (.784,.502),(.823,.454),(.823,.165),(1,.142)],"olive",18,top="trim",
                side={(j,i):tile for j,tile in ((2,"rubber"),(7,"steel")) for i in range(18)})
    # Lead the cable over the roof lip and into the stationary dish pedestal.
    m.tube([(.968,2.314,2.759),(.919,2.517,2.759),(.756,2.702,2.759),
            (.609,2.89,2.746),(.556,3.081,2.711),(.529,3.151,2.588),
            (.505,3.155,2.235),(.424,3.155,1.932),(.258,3.155,1.704)],.057,"coal",8)
    d.block((.505,3.151,2.235),(.166,.134,.061),"alloy",.019)
    # Seat the pod at the front of the cab, clear of the taller shelter behind.
    z=-1.94
    m.lathe((-.298,2.531,z),(-.298,2.609,z),[(0,.47),(1,.446)],"trim",16)
    t=m.joint("Turret",(-.298,2.581,z))
    t.lathe((-.298,2.597,z),(-.298,3.042,z),[(0,.428),(.276,.511),(1,.349)],"hull",16)
    slide(m,(-.298,2.844,z-.298),(-.298,2.844,z-1.313),.059,"alloy")
    trim=m.joint("Turret_Detail",t.pivot)
    trim.lathe((-.298,3.039,z),(-.298,3.094,z),[(0,.263),(.64,.263),(1,.228)],"trim",16,top="armor")
    m.lathe((0,3.075,1.435),(0,3.246,1.435),
            [(0,.518),(.457,.518),(.84,.313),(1,.287)],"olive",16,top="alloy",
            side={(0,i):"trim" for i in range(16)})
    mast=m.joint("Mast",(0,3.197,1.435))
    mast.lathe(mast.pivot,(0,3.862,1.435),[(0,.207),(.229,.207),(.342,.128),(1,.128)],"steel",12)
    origin=Vector((0,3.879,1.435))
    axis=Vector((-.147,1,-.695)).normalized()
    # Return the rim to the centre to give the folded dish a visible back.
    mast.lathe(origin-axis*.112,origin+axis*.478,
               [(0,.143),(.112,.464),(.461,.929),(.85,1.25),(.975,1.263),
                (1,1.201),(.697,1.012),(.383,.657),(.236,.183)],"cream",24,top="rim")
    side=axis.cross(Vector((0,0,1))).normalized()
    up=axis.cross(side)
    rim=[origin+axis*.461+1.233*(u*side+v*up) for u,v in circle(24)]
    mast.tube(rim+[rim[0]],.039,"alloy",6)
    for pt in rim[::8]:
        mast.tube([pt,origin+axis*.849],.024,"steel")
    mast.tube([origin,origin+axis*.92],.037,"alloy",8)
    mast.lathe(origin+axis*.756,origin+axis*.969,[(0,.133),(.84,.133),(1,.109)],"team",10)
    return m
