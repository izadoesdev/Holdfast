"""Sikorsky UH-60M Black Hawk. Metres, +Y up, -Z forward, mast datum.

Sikorsky turning length and disc, 4 crew and 11 troops, cockpit and exhaust:
https://www.lockheedmartin.com/content/dam/lockheed-martin/rms/documents/black-hawk/26-09010_UH-60M_Brochure_10.6.26.pdf#page=8
https://sustainability.lockheedmartin.com/content/dam/lockheed-martin/rms/documents/black-hawk/sikorsky-UH60M-brochure.pdf#page=4
Army FM 3-04 (2020) table 5-2 for the clear door, floor, hub and stabilator:
https://rdl.train.army.mil/catalog-ws/view/100.ATSC/6896A0EF-5829-402C-A74D-4A2077812A09-1438345011901/fm3_04.pdf#page=125
Earlier A/L proxies: FM 3-21.38 fig C-5 for body, gear, wheelbase and parked
clearance, FM 3-04.113 for tail height, Goodyear for nominal tyre sizes:
https://www.benning.army.mil/infantry/artb/1-507th/Pathfinder/content/PDF/FM%203-21%2038.pdf#page=193
https://irp.fas.org/doddir/army/fm3-04-113.pdf#page=181
https://www.aircraftspruce.com.au/catalog/pdf/GOODYEAR-APPLICATION.pdf#page=7
Rotor solidity (wide chord), tail orientation and speed:
https://rotorcraft.arc.nasa.gov/Publications/files/Shinoda.AHS04%20SpecConf.pdf#page=7
https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/68
Stations, profiles, fittings, poses and wear estimated from the Army three-view
and the following photographs, with no external geometry or texture sources:
https://s.newtalk.tw/album/news/349/5e0d6da1019b5.png
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2403/8288186/1000w_q95.jpg
https://cdn.defence24.pl/2018/08/05/originals/vt6FmlD8koxMGxQNFGPJu4Dk4cvXL5xLrlU073O8.jpg
https://imageio.forbes.com/blogs-images/lorenthompson/files/2019/01/1280px-US_Army_UH-60M_cropped-1200x810.jpg
"""
import math
import numpy as np

from armour import Assembly, Loss, Plate, SIDES, Vector, breach, circle, debris, rotation, stencil
from apache import airman, flight_suit, foil, letter, seam, shell
from hawkrig import AZIMUTHS, HINGE, INCH, MAIN, TAIL_RADIUS, gear, rotors
from mesh import blender, octagon

SHIFT = Vector((0,0,-3.255))
NOSE = -4.64
END = NOSE+607.5*INCH
STAB = 172*INCH
BEAM = 93*INCH
FLOOR = .73
WIDTH,DEPTH = 72*INCH,151*INCH
DOOR = .105
OPENING = 68*INCH
LINTEL = FLOOR+53.5*INCH
FRONT,REAR = DOOR-OPENING/2,DOOR+OPENING/2


def panel(p,points,normal,tile="panel",depth=.023):
    rim = list(map(Vector,points))
    n = Vector(normal).normalized()
    if (rim[1]-rim[0]).cross(rim[2]-rim[0]).dot(n)<0:
        rim.reverse()
    p.sweep([rim,[v-n*depth for v in rim]],tile)


def pane(p,g,points,normal):
    rim = list(map(Vector,points))
    panel(g,rim,normal,"glass",.009)
    p.tube(rim+rim[:1],.026,"hull",9)
    n = Vector(normal).normalized()*.021
    p.tube([v+n for v in rim+rim[:1]],.009,"seal",7)


class BlackHawk(Assembly):
    def assemble(self):
        meshes = super().assemble()
        # The chin sits below the windshield's height-based reflection and
        # wiper mask. Give it its own coated tint within the same Glass joint.
        chin = self.group.objects[self.name+"_Glass"].data.materials["chin"]
        surface = chin.node_tree.nodes["Principled BSDF"].inputs
        surface["Alpha"].default_value = .32
        surface["Roughness"].default_value = .124
        surface["Metallic"].default_value = .18
        surface["Coat Weight"].default_value = .41
        surface["Coat Roughness"].default_value = .11
        return meshes


def chin(p,d,g):
    # The two windows wrap around the cheek. Route their actual shell faces
    # to the glazing mesh so there is no solid backing behind the glass.
    skin = Plate("Chin",(0,0,0),None)
    panes = {(i,(axis+j)%24):"chin" for axis in (0,12) for i in range(3,8) for j in range(-3,3)}
    rings = shell(skin,[(NOSE,0,.119,.866,1.002),(-4.583,0,.355,.732,1.126),
        (-4.451,0,.541,.644,1.236),(-4.301,0,.666,.579,1.333),(-4.193,0,.745,.548,1.392),
        (-4.076,0,.811,.518,1.447),(-3.865,0,.913,.486,1.471),(-3.633,0,.988,.467,1.462),
        (-3.534,0,1.007,.458,1.452),(-3.414,0,1.021,.452,1.431),
        (-2.756,0,1.061,.413,1.363),(-2.03,0,1.091,.398,1.387)],"hull",.827,panes)
    for axis in (0,12):
        for i,dz in ((3,.086),(8,-.046)):
            for j in range(-3,4):
                rings[i][(axis+j)%24].z += dz*(j/3)**4
        rim = [rings[i][(axis+j)%24] for i,j in (
            *((3,j) for j in range(-3,3)),*((i,3) for i in range(3,8)),
            *((8,j) for j in range(3,-3,-1)),*((i,-3) for i in range(8,2,-1)))]
        normals = [(v-Vector((0,.96,-3.49))).normalized() for v in rim]
        p.tube([v+n*.009 for v,n in zip(rim,normals)],.026,"panel",10)
        p.tube([v+n*.034 for v,n in zip(rim,normals)],.009,"seal",8)
        for v,n in zip(rim[1::3],normals[1::3]):
            d.stud(v+n*.038,n,.009,"alloy")
    for part,key in ((p,"hull"),(g,"chin")):
        remap = {}
        for i,(ids,finish) in enumerate(zip(skin.faces,skin.finishes)):
            if finish!=key:
                continue
            for j in ids:
                if j not in remap:
                    remap[j] = len(part.verts)
                    part.verts.append(skin.verts[j])
            if 0<i<len(skin.faces)-1:
                part.smooth.append(len(part.faces))
            part.face(tuple(remap[j] for j in ids),key)
    # The service lid splits below the lamps, ahead of the window seals.
    d.tube([rings[i][1] for i in (3,2,1,0)]+[rings[0][11]]+
           [rings[i][11] for i in (1,2,3)],.008,"join")
    d.tube(rings[5][15:22],.008,"join")
    d.rounded((0,.698,-3.732),(1.204,.044,.715),"trim",.017)
    return rings


def cockpit(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    rings = chin(p,d,g)
    # Two sloping outer windscreens and the narrow central pane.
    pane(p,g,[(-.207,1.437,-4.076),(.207,1.437,-4.076),
              (.178,2.176,-3.494),(-.178,2.176,-3.494)],(0,.58,-.74))
    for s in SIDES:
        def side(x,y,z):
            return Vector((s*x,y,z))
        a,b,c,e = side(.207,1.437,-4.076),side(.936,1.401,-3.563),side(.833,2.127,-3.102),side(.178,2.176,-3.494)
        pane(p,g,[a,b,c,e],(.53*s,.61,-.81))
        d.tube([a.lerp(b,.38)+side(0,0,-.042),a.lerp(b,.84)+side(0,.029,-.047),
                b.lerp(c,.728)+side(-.091,.01,-.095)],.012,"trim")
        d.bar(b.lerp(c,.64)+side(-.074,0,-.093),b.lerp(c,.89)+side(-.105,0,-.103),.021,.021,"seal")
        lip = [ring[-3 if s>0 else 15] for ring in rings[5:9]]
        panel(p,[a,*lip,b],(s,.74,-.33),"hull")
        panel(p,[side(.924,.633,-3.514),side(1.014,1.008,-3.514),b,
                 side(1.072,1.355,-2.067),side(1.026,.611,-2.067)],(s,0,0))
        pane(p,g,[b,c,side(.912,2.128,-2.316),side(.972,2.042,-2.145),
                  side(1.037,1.374,-2.121)],(s,.18,0))
        panel(p,[side(.912,2.128,-2.316),side(.931,2.198,-2.014),
                 side(1.091,1.323,-2.014),side(1.037,1.374,-2.121),side(.972,2.042,-2.145)],(s,0,0))
        pane(p,g,[e,c,side(.919,2.157,-2.187),side(.198,2.283,-2.143)],(0,1,0))
        d.pipe(side(.983,1.582,-2.443),side(1.019,1.582,-2.443),.063,"trim",cap="seal",n=16)
        d.tube([side(1.032,1.226,-2.409),side(1.091,1.226,-2.39),
                side(1.091,1.226,-2.246),side(1.044,1.226,-2.228)],.013,"alloy")
        d.tube([b,side(1.024,1.051,-3.47),side(.986,.758,-3.47),
                side(1.038,.762,-2.102),side(1.095,1.374,-2.102)],.009,"join")
        for y,x in ((.82,1.013),(1.223,.974)):
            d.pipe(side(x,y,-3.47),side(x,y+.098,-3.47),.02,"alloy")
        d.lathe(side(.337,.962,-4.472),side(.384,.976,-4.615),
                [(0,.092),(.68,.088),(.83,.066),(1,.062)],"armor",18,top="trim")
        d.rounded(side(.191,.879,-4.622),(.047,.134,.038),"trim",.012,rotation(y=-s*15))
        d.pipe(side(.503,.958,-4.439),side(.543,.962,-4.496),.029,"trim",cap="seal")
        d.pipe(side(.363,.636,-4.035),side(.363,.528,-4.035),.082,"trim",cap="lamp",n=20)
        d.pipe(side(.824,2.169,-2.796),side(1.073,2.281,-2.969),.016,"trim")
        d.pipe(side(1.073,2.281,-2.969),side(1.073,2.281,-3.146),.013,"steel",tip=.006)
    panel(p,[(-.183,2.176,-3.494),(.183,2.176,-3.494),(.205,2.282,-2.134),
             (-.205,2.282,-2.134)],(0,1,0),"armor")
    d.rounded((0,1.389,-4.229),(.367,.028,.192),"trim",.011,rotation(x=-25))
    for i in range(-4,5):
        d.block((i*.035,1.406,-4.229),(.014,.008,.145),"seal",rot=rotation(x=-25))
    for role,x in (("Pilot",.458),("Copilot",-.458)):
        airman(m,role,(x,1.096,-2.726))
    # The common tandem cockpit names the second seat for a gunner.
    second = m.parts.pop("SeatGunner")
    second.name = m.name+"_SeatCopilot"
    m.parts["SeatCopilot"] = second


def door_crew(m,side,s,seat,floor):
    turn = rotation(y=-s*90)
    body,head = flight_suit(m,"Chief"+side,seat,floor)
    assert abs(min(v.y for v in body.verts)-floor)<.001, "Chief boots off deck"
    for part in (body,head):
        part.verts = [seat+turn@(v-seat) for v in part.verts]


def cabin(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    shell(p,[(-2.084,0,1.067,.407,FLOOR),(-1.714,0,1.097,.381,FLOOR),
             (1.826,0,1.096,.394,FLOOR),(2.147,0,1.044,.44,FLOOR)],"hull",.38)
    p.block((0,FLOOR-.018,0),(WIDTH,.036,DEPTH),"trim",.018)
    shell(p,[(-2.225,0,.954,2.117,2.326),(-1.881,0,1.068,LINTEL,2.414),
             (.947,0,1.089,LINTEL,2.491),(2.634,0,1.006,2.082,2.37)],"hull",.42)
    shell(p,[(1.852,0,1.093,.412,2.167),(2.58,0,1.05,.437,2.193),
             (3.104,0,.948,.463,2.122),(3.734,0,.832,.509,2.014),
             (4.119,0,.754,.531,1.982)],"hull",.59)
    d.block((0,1.413,1.842),(1.879,1.367,.056),"seal")
    for z in (-1.88,FRONT,REAR,1.806):
        d.rounded((0,2.083,z),(2.058,.086,.076),"trim",.021)
    for s,side in zip(SIDES,"LR"):
        x = 1.069*s
        wall = len(p.verts)
        fittings = len(d.verts)
        glazing = len(g.verts)
        p.rounded((x,1.018,-1.421),(.114,.716,1.329),"panel",.053)
        d.tube([(s*1.13,y,-1.688) for y in (.708,1.04,1.364)],.009,"join")
        for z in (-1.568,-1.45):
            for j in range(6):
                d.block((s*1.129,.876+j*.036,z),(.018,.015,.086),"trim",rot=rotation(z=26*s))
        m.drains.append((s*1.127,1.325,-1.696+SHIFT.z,.417))
        for z in (-2.047,-1.696,FRONT-.059):
            p.rounded((x,1.741,z),(.115,.818,.077),"hull",.022)
        for a,b in ((-2.025,-1.711),(-1.675,FRONT-.073)):
            pane(p,g,[(s*1.093,1.364,a),(s*1.007,LINTEL,a),
                      (s*1.007,LINTEL,b),(s*1.093,1.364,b)],(s,.092,0))
        # Recess the rear service panel inside the path of the open slider.
        p.hull([(y,.116,.934,.024,s*1.021,1.436)
                for y in (.664,.931,1.166,1.43,1.716,1.942,2.14)],"hull")
        d.rounded((s*1.078,1.294,1.469),(.018,.501,.533),"join",.007,cut=.053)
        d.rounded((s*1.087,1.294,1.469),(.015,.479,.508),"panel",.006,cut=.047)
        for z in (1.283,1.655):
            d.rounded((s*1.099,1.438,z),(.017,.083,.043),"trim",.007)
            for y in (1.116,1.495):
                d.stud((s*1.095,y,z),(s,0,0),.01,"alloy")
            m.drains.append((s*1.09,1.409,z+SHIFT.z,.46))
        for z in (FRONT-.029,REAR+.029):
            p.block((x,1.412,z),(.106,1.409,.058),"trim",.017)
        # The skin turns under at the sill and the cantrail. Carry its arc
        # into the glass, seals and hardware, leaving all motion pivots alone.
        def bow(vertices):
            for v in vertices:
                v.x -= s*.103*(v.y-1.43)**2
        bow(p.verts[wall:])
        bow(d.verts[fittings:])
        bow(g.verts[glazing:])
        # The sill stays fixed as the two-window door runs aft on its tracks.
        m.joint("Door"+side,(s*1.10,FLOOR,DOOR))
        home = Vector((s*1.137,FLOOR,DOOR))
        q = m.joint("Slider"+side,home)
        window = m.joint("Slider"+side+"_Glass",home)
        m.joint("Slider"+side+"End",home+Vector((s*.024,0,OPENING+.077)))
        for y in (FLOOR-.024,LINTEL+.028):
            p.bar((s*1.045,y,FRONT-.059),(s*1.045,y,REAR+OPENING+.157),.087,.048,"armor")
            d.pipe((s*1.092,y,FRONT-.059),(s*1.092,y,REAR+OPENING+.157),.013,"alloy")
        q.rounded((home.x,1.009,DOOR),(.082,.607,OPENING+.045),"panel",.038)
        q.rounded((home.x,LINTEL-.06,DOOR),(.081,.168,OPENING+.045),"hull",.028)
        for z in (FRONT+.057,DOOR,REAR-.057):
            q.rounded((home.x,1.638,z),(.082,.809,.147),"hull",.027)
        for z in (DOOR-OPENING*.234,DOOR+OPENING*.234):
            loop = [(s*1.166,1.637+v,z+u) for u,v in octagon(.694,.681,.053)]
            pane(q,window,loop,(s,0,0))
        q.tube([(s*x,y,FRONT+.079) for x,y in ((1.17,.898),(1.222,.934),
                (1.222,1.121),(1.17,1.143))],.017,"trim")
        q.rounded((s*1.185,1.073,REAR-.114),(.038,.162,.078),"trim",.012)
        q.rounded((s*1.203,1.073,REAR-.114),(.014,.099,.046),"alloy",.006)
        for y in (.786,1.246):
            for j in range(9):
                q.stud((s*1.178,y,FRONT+.112+j*.188),(s,0,0),.009,"steel")
        bow(q.verts)
        bow(window.verts)
        rope = (s*1.52,2.18,DOOR)
        m.joint("Rope"+side,rope)
        p.bar((s*.874,2.229,DOOR),(s*1.551,2.229,DOOR),.094,.088,"armor",.011)
        d.bar((s*.975,2.358,DOOR-.119),(s*1.457,2.24,DOOR),.05,.05,"trim")
        d.ring(rope,.041,.012,"steel",rotation(x=90),16)
        # Reuse the pilot's posed flight suit and headset, facing the side window.
        seat = Vector((s*.374,1.095,-1.296))
        m.joint("SeatChief"+side,seat)
        d.rounded(seat-Vector((0,.048,0)),(.478,.106,.442),"trim",.032)
        d.rounded(seat+Vector((-s*.19,.316,0)),(.083,.719,.446),"seal",.03)
        door_crew(m,side,s,seat,FLOOR)
    i = 0
    for z,count in ((-.565,3),(.512,4),(1.483,4)):
        for j in range(count):
            x = (j-(count-1)/2)*WIDTH/4
            m.joint(f"SeatPassenger{i}",(x,1.067,z))
            d.rounded((x,1.031,z),(.427,.073,.392),"web",.028)
            d.rounded((x,1.394,z+.176),(.409,.654,.061),"flight",.026,rotation(x=6))
            for s in SIDES:
                d.pipe((x+s*.189,FLOOR,z+.18),(x+s*.189,2.078,z+.19),.014,"trim")
                d.bar((x+s*.151,1.684,z+.172),(x+s*.038,1.096,z+.11),.036,.012,"scarf")
            i+=1
    assert i==11


def instruments(m):
    """What the crew reads and reaches. Layout after the photographs of the M model's four-screen panel."""
    d = m.parts["Detail"]
    tilt = rotation(x=-9)
    for side in (.458,-.458):
        seat = Vector((side,1.096,-2.726))
        for s in SIDES:
            # The glass of one screen, in metres from its middle.
            centre = seat+Vector((.171*s,.362,-.4375))
            def on(x,y,z=.0012):
                return centre+tilt@Vector((x,y,z))
            def line(points,tile,r=.0012):
                d.tube([on(x,y) for x,y in points],r,tile,4)
            for i in range(6):
                for y in (-.0975,.0975):
                    d.block(on(-.075+i*.03,y,.017),(.014,.009,.008),"steel",rot=tilt)
            for i in range(4):
                for x in (-.1165,.1165):
                    d.block(on(x,-.05+i*.033,.017),(.009,.014,.008),"steel",rot=tilt)
            if s*side>0:
                # Attitude above the heading rose, between speed and height tapes.
                line([(-.05,.031),(.05,.031)],"silver",.0016)
                for y,w in ((.047,.016),(.062,.026),(.016,.016),(.001,.026)):
                    line([(-w,y),(w,y)],"nav")
                line([(-.03,.031),(-.012,.031),(0,.022),(.012,.031),(.03,.031)],"scarf",.002)
                for x in (-.082,.082):
                    line([(x,-.02),(x,.074)],"nav")
                    for i in range(7):
                        line([(x,-.016+i*.0145),(x-math.copysign(.009,x),-.016+i*.0145)],"nav")
                line([(.034*math.cos(t),-.047+.026*math.sin(t)) for t in np.linspace(0,math.tau,25)],"silver")
                line([(0,-.062),(0,-.026)],"nav",.0016)
            else:
                # Moving map: the route over contour lines, and the engine columns below.
                line([(-.07,-.012),(-.036,.021),(.004,.027),(.037,.062),(.078,.071)],"silver",.0018)
                for k in range(3):
                    line([(x,.008+.021*k+.009*math.sin(x*47+k)) for x in np.linspace(-.086,.086,15)],"nav",.0009)
                d.bulb(on(.004,.027),(.004,.004,.002),"silver",8,4)
                for i,h in enumerate((.031,.028,.036,.022,.026)):
                    line([(-.066+i*.033,-.071),(-.066+i*.033,-.071+h)],"nav",.0034)
        # Radio heads and switches on the consoles beside the seat.
        for s in SIDES:
            for row in range(3):
                z = -.351+row*.145
                top = seat+Vector((.327*s,.194,z))
                d.rounded(top,(.142,.009,.127),"trim",.003)
                d.block(top+Vector((0,.006,-.038)),(.082,.003,.024),"display")
                for i in range(3):
                    d.pipe(top+Vector((-.043+i*.043,.004,.004)),top+Vector((-.043+i*.043,.017,.004)),.009,"seal",cap="steel",n=10)
                for i in range(5):
                    d.block(top+Vector((-.048+i*.024,.007,.038)),(.012,.006,.012),"alloy")
    # Standby horizon and compass between the two glareshields.
    d.rounded((0,1.603,-3.311),(.118,.108,.078),"trim",.016)
    d.pipe((0,1.603,-3.274),(0,1.603,-3.267),.043,"steel",cap="display",n=24)
    d.tube([(-.029,1.602,-3.2655),(.029,1.602,-3.2655)],.0016,"silver",4)
    # Overhead panel, two power levers and the fuel levers outside them.
    slope = rotation(x=4)
    d.rounded((0,2.139,-2.713),(.349,.052,.774),"trim",.014,slope)
    for row in range(5):
        for i in range(7):
            p = Vector((-.129+i*.043,2.108,-2.546+row*.074))
            d.pipe(p,p-Vector((0,.014,0)),.0045,"steel",n=6)
        d.block((0,2.112,-2.583+row*.074),(.301,.004,.004),"alloy")
    for x,r in ((-.083,.015),(-.035,.019),(.035,.019),(.083,.015)):
        d.bar((x,2.114,-2.876),(x,2.041,-2.931),.013,.022,"steel")
        d.bulb((x,2.036,-2.934),(r,r,r),"seal",10,6)


def furnish(m):
    """The passengers' side of the cabin: padded roof, seat frames, tie-down rings, lamps and hand straps."""
    d = m.parts["Detail"]
    frames = (-1.88,FRONT,REAR,1.806)
    for a,b in zip(frames,frames[1:]):
        depth = b-a-.105
        columns = 4
        rows = max(2,round(depth/.29))
        for i in range(columns):
            x = (i-(columns-1)/2)*.391
            middle = Vector((x,2.079,(a+b)/2))
            d.rounded(middle,(.378,.044,depth),"web",.021)
            for u in (-.094,.094):
                d.tube([middle+Vector((u,-.0225,v*depth)) for v in (-.47,.47)],.0028,"scarf",4)
            for k in range(rows):
                z = -depth/2+depth*(k+.5)/rows
                d.tube([middle+Vector((v,-.0225,z)) for v in (-.177,.177)],.0028,"scarf",4)
                for u in (-.094,.094):
                    d.stud(middle+Vector((u,-.024,z)),(0,-1,0),.009,"trim")
    for s in SIDES:
        # Wiring and hydraulic lines run aft along both cantrails.
        for x,y,r,tile in ((.873,2.071,.013,"alloy"),(.841,2.083,.009,"steel"),(.812,2.089,.016,"seal")):
            d.tube([(s*x,y,z) for z in np.linspace(-1.83,1.79,9)],r,tile,7)
        for z in np.linspace(-1.61,1.58,8):
            d.rounded((s*.843,2.079,z),(.098,.034,.019),"trim",.005)
        for z in (FRONT+.13,DOOR+.31,REAR-.16):
            d.tube([(s*.746,2.105,z-.047),(s*.746,1.936,z-.017),(s*.746,1.901,z),(s*.746,1.936,z+.017),(s*.746,2.105,z+.047)],
                   .0095,"scarf",6)
        for z in (-.31,1.02):
            d.rounded((s*.196,2.053,z),(.121,.031,.121),"trim",.011)
            d.pipe((s*.196,2.039,z),(s*.196,2.033,z),.041,"alloy",cap="silver",n=20)
    for x in (-.746,-.249,.249,.746):
        for z in np.arange(-.93,1.74,.508):
            d.lathe((x,FLOOR-.004,z),(x,FLOOR+.005,z),[(0,.037),(.6,.035),(1,.026)],"alloy",16)
            d.ring((x,FLOOR+.006,z),.019,.0035,"steel",n=14)
    for z,count in ((-.565,3),(.512,4),(1.483,4)):
        for j in range(count):
            x = (j-(count-1)/2)*WIDTH/4
            # Tubes carry the cloth. It is laced behind, and stitched across the lap and back.
            for s in SIDES:
                d.tube([(x+s*.211,1.049,z-.201),(x+s*.211,1.051,z+.142),(x+s*.209,1.127,z+.185),(x+s*.201,1.711,z+.221)],
                       .0125,"alloy",8)
                d.pipe((x+s*.205,1.041,z-.186),(x+s*.205,FLOOR,z-.171),.0115,"alloy")
            d.pipe((x-.217,1.047,z-.201),(x+.217,1.047,z-.201),.0125,"alloy")
            d.pipe((x-.207,1.713,z+.222),(x+.207,1.713,z+.222),.0125,"alloy")
            for y in (1.214,1.373,1.531,1.684):
                back = z+.176-(y-1.394)*math.tan(math.radians(-6))
                d.tube([(x-.196,y,back+.0315),(x+.196,y,back+.0315)],.0042,"scarf",5)
                d.tube([(x-.196,y,back-.0315),(x+.196,y,back-.0315)],.0026,"scarf",4)
            d.rounded((x,1.071,z-.093),(.047,.013,.036),"steel",.004)
            for s in SIDES:
                d.bar((x+s*.187,1.071,z+.093),(x+s*.021,1.074,z-.091),.041,.006,"scarf")


def engines(m):
    p,d = m.body,m.parts["Detail"]
    shell(p,[(-2.242,0,.561,2.191,2.334),(-1.929,0,.769,2.221,2.571),
             (-1.146,0,.829,2.273,2.803),(.021,0,.726,2.37,2.924),
             (1.313,0,.609,2.37,2.841),(2.581,0,.534,2.191,2.531),
             (3.652,0,.281,1.908,2.124)],"panel",.64)
    for s in SIDES:
        x = .811*s
        y = 2.608
        cowling = shell(p,[(-1.043,x,.292,2.374,2.836),(-.912,x,.359,2.292,2.949),
                  (-.463,x,.37,2.243,2.954),(.441,x,.37,2.225,2.916),
                  (1.478,x,.343,2.229,2.848),(1.882,x,.327,2.224,2.799)],"hull",.79)
        for ring in cowling[1:]:
            seam(d,ring)
        p.lathe((x,y,-.944),(x,y,-1.248),[(0,.319),(.778,.329),(.953,.305),
                (1,.268),(.913,.233),(.453,.211)],"armor",28,top="night",
                side={(i,j):"seal" for i in (3,4) for j in range(28)})
        p.lathe((x,y,-1.089),(x,y,-1.199),[(0,.093),(.625,.071),(1,.026)],"trim",20)
        for a,b in circle(8):
            d.pipe((x+a*.081,y+b*.081,-1.127),(x+a*.24,y+b*.24,-1.146),.008,"alloy")
        # The painted lip flares outboard. Keep its inboard edge at the
        # original height and lower the outer edge towards the recessed outlet.
        duct = [[Vector((x+u+s*out,h-drop*(.5+s*u/w),z+v)) for u,v in octagon(w,l,cut)]
                for h,z,w,l,cut,out,drop in (
                (2.241,1.897,.437,.594,.109,0,0),(2.316,1.959,.621,.807,.12,0,0),
                (2.541,2.092,.751,.881,.132,.018,.037),(2.892,2.208,.738,.718,.091,.064,.125),
                (2.924,2.214,.826,.759,.091,.078,.14),(2.936,2.214,.811,.741,.087,.079,.137),
                (2.904,2.229,.548,.484,.077,.129,.093),(2.546,2.124,.477,.459,.076,.044,.055))]
        p.sweep(duct,"hull","night",side={(i,j):t for i,t in ((3,"trim"),(4,"panel"),
                (5,"panel"),(6,"soot")) for j in range(8)})
        seam(d,duct[3])
        for z in (-.486,.447,1.443):
            d.rounded((s*1.17,2.603,z),(.044,.13,.127),"trim",.013)
            d.rounded((s*1.194,2.603,z),(.018,.047,.095),"alloy",.006)
            m.drains.append((s*1.169,2.559,z+SHIFT.z,.318))
        for j in range(8):
            d.block((s*1.151,2.736,.919+.046*j),(.026,.114,.023),"join",rot=rotation(x=-18))
        d.tube([(s*.49,2.746,-.99),(s*.514,2.879,-.57),
                (s*.532,2.943,.111),(s*.422,2.796,1.695)],.019,"alloy")
        d.handle((s*.733,2.928,-.477),.203,.051,.012,"armor",rotation(y=90))
    p.hull([(2.688,.063,.343,.013,0,1.778),(3.074,.033,.198,.012,0,1.88)],"trim")
    d.bar((0,2.61,-1.588),(0,3.002,-1.823),.039,.069,"armor")
    d.bar((0,2.526,-1.922),(0,2.831,-1.73),.028,.029,"steel")


def title(d,s,rings):
    """Project the shared Army stencil onto the upper faces of the tapered boom."""
    start = len(d.verts)
    letter(d,s)
    ink = d.verts[start:]
    front,back = min(v.z for v in ink),max(v.z for v in ink)
    for v in ink:
        v.z = 4.348+2.056*(v.z-front)/(back-front)
        v.y += .226
        left,right = next((a,b) for a,b in zip(rings,rings[1:]) if a[0].z<=v.z<=b[0].z)
        t = (v.z-left[0].z)/(right[0].z-left[0].z)
        section = [left[-i].lerp(right[-i],t) for i in range(7)]
        a,b = next((a,b) for a,b in zip(section,section[1:]) if a.y<=v.y<=b.y)
        v.x = s*(a.lerp(b,(v.y-a.y)/(b.y-a.y)).x+.005)


def tail(m):
    p,d = m.body,m.parts["Detail"]
    rings = shell(p,[(3.782,0,.79,.569,1.978),(4.25,0,.716,.587,1.917),
                    (5.061,0,.609,.629,1.81),(5.87,0,.529,.659,1.712),
                    (6.68,0,.442,.696,1.612),(7.633,0,.363,.734,1.512),
                    (8.118,0,.316,.756,1.454),(8.904,0,.271,.832,1.374),
                    (9.483,0,.182,.947,1.259)],"hull",.827)
    for ring in rings[1:-1]:
        seam(d,ring)
    shell(p,[(3.417,0,.218,1.861,2.173),(5.134,0,.18,1.642,1.916),
             (7.891,0,.133,1.36,1.538)],"panel",.55)
    # Swept fin, bevelled trailing edge and gearbox fairing.
    p.hull([(.908,.448,1.348,.107,0,8.708),(1.411,.45,1.479,.113,0,8.641),
            (2.792,.328,1.156,.094,0,9.589),(3.599,.247,1.035,.081,0,END-.518),
            (3.78,.198,.618,.063,0,10.179)],"hull")
    p.bulb((.003,3.417,9.998),(.333,.341,.529),"armor",24,12)
    for s in SIDES:
        title(d,s,rings)
        d.tube([(s*.224,1.461,8.256),(s*.171,2.683,9.239),
                (s*.12,3.48,9.869)],.01,"join")
        for j in range(6):
            d.block((s*.198,1.636+j*.038,8.482),(.062,.018,.183),"trim")
        for z,w,y in ((4.191,.713,1.229),(6.547,.448,1.099),(7.503,.36,1.132)):
            d.pipe((s*(w-.041),y,z),(s*(w+.022),y,z),.13,"panel",cap="armor",n=18)
            for a,b in circle(6):
                d.stud((s*(w+.021),y+.09*a,z+.09*b),(s,0,0),.007,"steel")
        stencil(d,(s*.179,2.691,9.501+.191*s),.162,"1041",90*s)
    d.pipe((0,3.627,10.215),(0,3.893,10.215),.032,"trim",cap="red")
    d.pipe((0,3.672,10.342),(0,4.854,10.673),.012,"seal",tip=.005)
    m.joint("TailLight",(0,3.568,END))
    d.pipe((0,3.568,END-.106),(0,3.568,END),.041,"trim",cap="lamp")
    for z,y in ((3.721,.535),(6.39,.716)):
        d.hull([(y-.242,.036,.133,.009,0,z+.092),(y+.062,.058,.264,.013,0,z)],"armor")
    d.pipe((0,1.864,5.441),(0,2.012,5.441),.026,"trim")
    d.ring((0,2.081,5.441),.089,.011,"seal",rotation(x=90),16)
    q = m.joint("Stabilator",(0,1.411,9.388))
    q.pipe((-.472,1.411,9.388),(.472,1.411,9.388),.078,"alloy",n=16)
    for s in SIDES:
        ribs = foil(q,[(.156,1.408,8.846,10.129,.167),(.489,1.411,8.883,10.139,.159),
                       (1.225,1.414,8.921,10.089,.132),
                       (STAB/2,1.418,8.985,10.011,.079)],s,"panel")
        seam(q,ribs[1])
        q.pipe((s*(STAB/2-.046),1.416,9.012),(s*(STAB/2-.046),1.416,10.001),.038,"armor",tip=.018)


def blackhawk():
    m = BlackHawk("BlackHawk",dict(hull="313329",panel="3a3b30",armor="2c2e25",trim="262b24",
            seal="212425",join="292d2a",ink="1b1e1c",night="0c1010",rubber="292928",
            steel="737573",alloy="555956",silver="a5a69c",carbon="242725",canvas="1d2120",soot="191817",
            helmet="818069",skin="936d56",scarf="38382a",flight="68684e",web="52533b",
            display="143334",nav="3e8570",glass="35494c",chin="57717b"),screen=(.91,1.337,2.189,2),
            deck=dict(hull="404237",armor="373a31",panel="46473b",chin="93acb2"))
    m.airborne = True
    m.joint("Detail")
    m.joint("Glass")
    cockpit(m)
    cabin(m)
    instruments(m)
    furnish(m)
    engines(m)
    tail(m)
    gear(m)
    rotors(m)
    for tag,part in m.parts.items():
        if tag:
            part.pivot += SHIFT
        part.verts = [Vector(v)+SHIFT for v in part.verts]
        assert not set(part.finishes)-m.paint.keys(),tag
        if not tag.startswith("Blade"):
            assert all(max(map(abs,v))<32767/4096 for v in part.verts),tag
    for tag in ("Wheel00","Wheel10","TailWheel"):
        assert abs(min(v.y for v in m.parts[tag].verts))<.001
    for side in "LR":
        sill = m.parts["Door"+side].pivot
        rope = m.parts["Rope"+side].pivot
        assert abs(rope.z-sill.z)<.001 and rope.y>sill.y+LINTEL-FLOOR and abs(rope.x)>abs(sill.x)
        assert m.parts["Slider"+side+"End"].pivot.z-m.parts["Slider"+side].pivot.z>OPENING
    m.hit("Hull",Vector((0,1.369,-.326))+SHIFT,(BEAM,1.894,7.886))
    m.hit("Engine",Vector((0,2.572,.61))+SHIFT,(BEAM,.714,3.44))
    breach(m,Vector((.811,2.854,.667))+SHIFT,.246)
    debris(m,1.506,4.817)
    return m


# Both loss poses use the same signed position keys as the other vehicles.
# Long composite blades leave broken roots on the mast, without intact spars.
LOSSES = {"BlackHawk": Loss(((.811,-SHIFT.z-.67,2.678),(-.284,-SHIFT.z+1.044,1.696),None),
    limit=(STAB/2+.224*(END-5.69),max(-NOSE-SHIFT.z,END+SHIFT.z)+.059))}


def buckle(q):
    x,y,h = q.T
    bend = np.maximum(0,-y-SHIFT.z-5.69)
    x -= .224*bend
    h -= np.minimum(.379,.17*bend)*np.clip(h/.869,0,1)
    h -= .354*np.clip(1.24-.48*abs(y+SHIFT.z),0,1)*np.maximum(0,h-1.539)


def damage(name,tag,obj,q,stopped):
    keep = np.ones(len(q),bool)
    if tag.startswith(("Blade","Pilot","Copilot","Chief")) or not stopped and tag.endswith("Glass"):
        return ~keep
    if tag=="TailRotor":
        # The tail cuffs and four spars share a mesh. Break off the spars as
        # whole shells, keeping the shaft, links and short closed cuffs.
        from wrecks import islands
        reach = np.linalg.norm(q-np.asarray(obj.matrix_world.translation),axis=1)
        for ids in islands(obj.data):
            if reach[ids].max()>TAIL_RADIUS/2:
                keep[ids] = False
    if tag in ("SliderL","SliderL_Glass"):
        q[:,1] -= OPENING+.077
        q[:,0] -= .024
    if not stopped:
        buckle(q)
    return keep


def deck(name,far,stopped):
    torn = Plate("Torn",(0,0,0),None)
    for i,a in enumerate(AZIMUTHS):
        frame = rotation(y=a)
        root = MAIN+SHIFT+frame@Vector((HINGE,0,0))
        for s in SIDES:
            torn.tube([blender(root+frame@Vector((r,h,s*w))) for r,h,w in
                       ((-.046,0,.039),(.195,-.025,.076),(.334+.053*i,-.103*s,.114))],.023,.064,6)
    if not stopped:
        points = np.array(torn.verts)
        buckle(points)
        torn.verts = list(points)
    return torn


def master():
    blackhawk().build(dust=.243,service=.81,
        wear=[((s*.892,-(DOOR+SHIFT.z),FLOOR),(3.47,1.136,10.61)) for s in SIDES],
        exhaust=((0,-(2.22+SHIFT.z),2.687),(.57,1.751,2.183)))
