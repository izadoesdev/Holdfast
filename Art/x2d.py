"""Army RQ-28A, Skydio X2D. Unfolded, nose towards -Z, right +X, up +Y.

The manufacturer gives the same 66 x 56 x 20 cm flight envelope for the
Color and Color/Thermal versions. The plan shows the long side across
the rotors. Use the metric figures in the roster, with spinning disks.
https://pages.skydio.com/rs/784-TUF-591/images/skydio-x2d-color-datasheet.pdf#page=2
https://www.skydio.com/en-ca/resources/datasheets/skydio-x2d-colorthermal#page=2
https://web.archive.org/web/2022id_/https://fccid.io/2ATQRSMO5GV1/User-Manual/Combo-Manual-5302035.pdf#page=11

Logs/x2d/ref.jpg, field.jpg, flight.jpg, back.jpg. The Army fit has
one blade antenna, a two-window camera, inverted front motors and a
deep battery. The maker's X2 plan drawing establishes arm and camera
locations. Use the folded X2 photographs only for the shared mechanical
details. Motor stations, blade profiles, joints and shell sections are
estimates. This is an unmarked, unarmed flight model.
https://api.army.mil/e2/c/images/2025/05/13/41ebc718/size0-full.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2507/9172206/650w_q95.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2512/9452739/700w_q95.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2411/8772598/680w_q95.jpg
https://www.adorama.com/col/productManuals/SKYX2EK12MEX.pdf#page=6
https://cms.dragonflyuas.com.tw/uploads/0109b6_59b8027d66604cb1a6fed886b689098f_mv2_e6e065ef10.jpg
https://i.ebayimg.com/images/g/E4AAAeSw9aBpg~bI/s-l640.jpg
https://i.ebayimg.com/images/g/9sgAAeSw8WBpg~a8/s-l640.jpg
"""
from math import cos, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, circle, rotation


# Work in millimetres to retain submillimetre lip and corner radii in
# the plate helpers. Convert the flat assembly and all pivots together.
EYE = (0, -4, -137)
RADIUS = 132
FRONT = (198, -19, -148)
REAR = (178, 36, 148)
UP = Vector((0,1,0))


def screw(p, pos, axis=UP, radius=1.45):
    a = Vector(pos)
    n = Vector(axis)
    p.pipe(a-n*.16,a+n*.49,radius,"steel",tip=radius*.86,n=10)
    p.pipe(a+n*.46,a+n*.55,radius*.47,"ink",n=6)


def navigation(p, pos, side):
    """One of the six fixed fisheyes. Each hemisphere sees three."""
    c = Vector(pos)
    n = UP*side
    p.lathe(c-n*2.4,c+n*2.9,[(0,9.5),(.37,9.1),(.66,7.5),(.91,6.9),(1,6.4)],"ink",28)
    p.ring(c+n*2.82,6.1,.42,"graphite",n=24)
    p.lathe(c+n*2.55,c+n*5.69,[(0,5.78),(.35,5.29),(.66,4.33),(.9,2.55),(1,.75)],"optic",28)
    for sign in SIDES:
        p.hull([(0,3.8,6.8,1.1,0,0),(5.7,2.2,4.1,.6,0,0)],"panel",
               rot=rotation(x=180 if side<0 else 0),origin=c+Vector((sign*9.4,-side,0)))


def chassis(p,d):
    # Narrow spine, chamfered rear and the shallow saddle over the pack.
    p.hull([(-13,51,177,7,0,8),(-10,61,186,6,0,7),(-4,63,191,6,0,6),
            (16,63,191,6,0,6),(22,60,187,5,0,6),(24,55,181,5,0,7)],"hull")
    p.rounded((0,8,101),(52,22,3),"panel",1.4)
    p.rounded((0,8,102.45),(21,8,1.8),"ink",.62)
    p.rounded((0,8,103.44),(12.4,4.3,.56),"steel",.24)
    p.rounded((0,8,103.78),(10,2.7,.34),"night",.14)
    p.rounded((0,-9,-77),(57,10,39),"panel",2)
    navigation(p,(0,-14,-82),-1)
    p.rounded((0,24,48),(60.8,8,104),"panel",1.8)
    p.rounded((0,28.1,49),(58,1.5,100),"case",.48,cut=4.2)
    navigation(p,(0,28.6,81),1)
    # Hexagonal covers and captive screws around the upper payload bay.
    for z in (12,41):
        p.rounded((0,28.96,z),(30,1.1,23),"ink",.34,cut=8)
        p.rounded((0,29.5,z),(28,.8,21),"panel",.31,cut=7)
    p.rounded((0,29,26),(7,1,12),"panel",.4)
    for s in SIDES:
        for z in (3,32,64,91):
            screw(d,(s*23.2,28.9,z))
        for z in (-64,-48,-31,-7,18,86):
            screw(d,(s*31.53,6,z),(s,0,0),1.15)
        # Side cooling slots and ribbed battery-release tabs.
        d.rounded((31.37*s,5,49),(1.16,13,46),"ink",.47)
        for j in range(12):
            d.rounded((s*32.12,5,28+j*3.8),(1.1,12.8,1.51),"graphite",.47,rotation(x=-11))
        p.rounded((31.4*s,-7,1),(3.8,12,27),"panel",1.65)
        for j in range(5):
            d.rounded((33.33*s,-7,-7+j*3.5),(.73,8,1.4),"trim",.33)
        d.rounded((s*30,2,-22),(4,5,9),"ink",.9)
        d.rounded((s*32.14,2,-22),(.7,2.2,6.4),"steel",.3)
    # The flat pack is the landing surface. An inset seam follows its
    # removable top and short rails protect the bottom corners.
    p.rounded((0,-13,20),(61,6,144),"ink",1.8)
    p.hull([(-65,54,132,4,0,21),(-62.7,60,138,4,0,20),(-19,61,142,3,0,20),
            (-15.1,59,141,3,0,20)],"battery")
    p.rounded((0,-60,89.2),(51,6,3),"panel",1.2)
    p.rounded((0,-38,90),(53,36,2.4),"case",1.1)
    p.pipe((0,-35,90),(0,-35,92.1),7.1,"ink",cap="graphite",n=24)
    for i in range(4):
        d.rounded(((i-1.5)*4,-47,91.1),(2.2,1.5,.8),"lamp",.3)
    for s in SIDES:
        p.rounded((22*s,-65.5,21),(6.4,3,116),"rubber",1.28)
        d.block((30.3*s,-20,20),(.8,1.25,133),"graphite",.23)
        for z in (-33,76):
            screw(d,(s*20,-65,z),(0,-1,0))
    # One hinged vertical aerial on the Army version.
    p.rounded((17,30.4,57),(16.3,5.4,21),"ink",1.1)
    p.pipe((8,35,56),(26,35,56),5.5,"panel",cap="steel",n=20)
    p.hull([(34,10.8,16,2.1,17,56),(46,10.1,14,1.8,17,56.6),
            (53,5.9,11,1.4,17,57),(130,5.8,10.7,1.5,17,61),
            (133,4.7,8.6,1.1,17,61.2)],"aerial")
    d.rounded((17,87,58.8),(7.4,3.4,12.9),"trim",.6)
    for s in SIDES:
        screw(d,(17+s*9,35,56),(s,0,0),1.63)


def bridge(p,d):
    # Broad V at the nose narrows into an open web around the two dampers.
    p.hull([(21,59,70,4,0,-36),(23,64,74,4,0,-36),(25.5,63,73,4,0,-36)],"case")
    p.hull([(20,65,43,6,0,-78),(22.5,78,45,6,0,-78),(25.5,76,44,6,0,-78)],"case")
    p.lathe((0,24.9,-98),(0,31.2,-98),[(0,5.8),(.74,5.2),(1,4.4)],"ink",18,top="steel")
    for s in SIDES:
        for z in range(-53,-3,5):
            d.tube([(0,25.64,z),(s*24,25.64,z-11)],.37,"graphite",5)
        for z in (-89,-71,-50,-6):
            screw(d,(24*s,25.6,z))
        for a,b in (((25,24,-66),(49,24,-104)),((49,24,-104),(46,9,-136)),
                    ((10,24,-96),(49,24,-104)),((12,24,-91),(46,16,-119)),
                    ((0,23,-98),(46,9,-136)),((29,24,-92),(48,24,-99)),
                    ((31,24,-93),(38,24,-82)),((45,23,-102),(44,16,-119))):
            p.bar((s*a[0],a[1],a[2]),(s*b[0],b[1],b[2]),4.3,3.7,"case",.74)
        # Oval guards protect the isolation bushings on a nose-first landing.
        p.tube([(47*s,16,-111),(54*s,15,-116),(55*s,12,-128),
                (53*s,10,-135),(46*s,9,-138)],1.18,"trim",7)
        x = s*46
        p.lathe((x,-10,-136),(x,12,-136),
                [(0,4.9),(.08,6.1),(.19,6.2),(.26,5),(.42,6.5),(.54,6.7),
                 (.64,5.3),(.76,5),(.84,6.6),(.97,6.6),(1,4.8)],"rubber",20)
        screw(d,(x,12,-136),radius=2.5)
        for y in (-5,1,6):
            d.ring((x,y,-136),5.81,.56,"ink",n=18)
        p.tube([(x,-6,-136),(s*43,-7,-121),(s*37,-7,-111),
                (s*28,-7,-106),(s*6,-7,-106)],2.27,"graphite",8)
    p.lathe((0,-4,-93),(0,-4,-123),[(0,10),(.12,12),(.74,11.9),(.82,9.7),(1,8.6)],"ink",24)
    for z in (-105,-109,-113):
        d.ring((0,-4,z),11.92,.49,"trim",rotation(x=90),24)


def camera(m):
    p = m.joint("Gimbal",EYE)
    p.rounded((-3,-4,-137),(52,33,33),"case",3.6,cut=4.5)
    p.rounded((-3,-4,-152.9),(50.2,31.2,4.2),"ink",1.9)
    p.rounded((-3,-4,-154.5),(49,30,2.3),"panel",1.05)
    p.rounded((-2,-20.8,-137),(43,3.2,22),"graphite",1.3)
    p.rounded((25,-4,-137),(7.3,31,26),"trim",2.1)
    p.lathe((27,-4,-137),(36,-4,-137),[(0,14),(.63,13.2),(.77,10.4),(1,9.1)],
            "ink",28,top="graphite")
    p.ring((30,-4,-137),13.47,.62,"steel",rotation(z=90),24)
    for y,z in circle(6):
        screw(p,(36,y*7.2-4,z*7.2-137),(1,0,0),1.13)
    # The small visible-light optic and broader second window have different
    # coatings and are slightly staggered on the flat face of the head.
    for x,y,r,tile in ((-15,-4,7.82,"optic"),(6,-2.7,8.97,"glass")):
        p.lathe((x,y,-154.9),(x,y,-157.7),
                [(0,r),(.51,r*.967),(.88,r*.897),(1,r*.829)],"trim",28,top="ink")
        p.ring((x,y,-157.68),r*.783,.32,"steel",rotation(x=90),28)
        p.lathe((x,y,-157.49),(x,y,-159.23),
                [(0,r*.722),(.59,r*.681),(.87,r*.49),(1,r*.213)],tile,28)
    for x in (-23,17):
        for y in (-15.5,7.4):
            screw(p,(x,y,-155.66),(0,0,-1),.93)
    for j in range(6):
        p.rounded((-16+4.3*j,12.38,-134),(1.7,.96,14),"ink",.44)


def carbon(p, a, b):
    # Low-contrast diagonal tow pattern on the four round tubes.
    along = b-a
    radial = UP.cross(along).normalized()
    rim = [8.8*(UP*x+radial*z) for x,z in circle(20)]
    rings = [[a+along*(j/36)+v for v in rim] for j in range(37)]
    weave = {(j,i):"tow" for j in range(36) for i in range(20) if (i+j)%4<2}
    first = len(p.faces)
    p.sweep(rings,"carbon",side=weave)
    p.smooth.extend(range(first+1,len(p.faces)-1))


def arm(p,d,s,front,shaft):
    n = -UP if front else UP
    zsign = -1 if front else 1
    # A single over-centre catch folds over each tube. The root is
    # triangulated where the pin passes through the narrow spine.
    end = shaft-n*27
    pin = Vector((s*47,end.y,51*zsign))
    axis = (end-pin).normalized()
    outside = Vector((s*abs(axis.z),0,-zsign*abs(axis.x)))
    base = Vector((s*27,end.y,zsign*44))
    p.bar(base,pin+axis*9,19,18,"case",3)
    p.pipe(pin-UP*10,pin+UP*10,9,"ink",n=24)
    for sign in SIDES:
        cover = pin+UP*sign*9.4
        p.pipe(cover,cover+UP*sign*2.2,7.5,"graphite",n=18)
        screw(d,cover+UP*sign*2.22,UP*sign,2.8)
        p.bar(base+UP*sign*8.55,cover,14,2.9,"panel",.7)
    carbon(p,pin+axis*6,end-axis*12)
    for station,length in ((6,11),(18,3),(146,5)):
        a = pin+axis*station
        p.pipe(a,a+axis*length,9.65,"graphite",n=20)
    # Openwork lever on the outside of the hinge with a shallow thumb lip.
    q = pin+outside*9
    for h in (-4.7,4.7):
        p.tube([q+UP*h,q+outside*2+UP*h+axis*12,q+outside*2+UP*h+axis*25,
                q+outside*6+UP*h*.71+axis*34,q+outside*6+UP*h*.58+axis*41],1.65,"trim",7)
    for j in range(4):
        a = q+axis*(j*7.8+2)+outside*2
        p.tube([a-UP*4.55,a+axis*3+UP*4.55],1.2,"trim",6)
    p.bar(q+axis*33+outside*6,q+axis*43+outside*6,6.9,5,"graphite",1.1)
    # Fixed motor bell, cooling fins, the strobe wedge and one of the
    # three top or bottom navigation cameras.
    p.lathe(shaft-n*36,shaft-n*16,
            [(0,12),(.1,14.7),(.47,15.2),(.8,15.2),(.93,13.4),(1,12.9)],"case",28)
    p.pipe(end-axis*29,end,10.45,"panel",tip=12.6,n=24)
    p.lathe(shaft-n*20,shaft-n*6,[(0,13.8),(.31,14.4),(.92,14.4),(1,12.5)],"ink",28)
    for j,(x,z) in enumerate(circle(20)):
        a = shaft+Vector((14.33*x,0,14.33*z))
        d.block(a-n*18,(1.08,5.34,1.21),"graphite",.18,rotation(y=-18*j))
    p.pipe(shaft-n*8,shaft-n*1.6,5.2,"alloy",n=20)
    p.ring(shaft-n*6.5,10.2,.74,"steel",n=22)
    for x,z in circle(6):
        a = shaft+Vector((8*x,0,8*z))-n*6.1
        d.pipe(a,a+n*.31,1.84,"night",n=10)
    lens = end+axis*13
    rot = rotation(y=(s*33 if front else -s*36))
    p.rounded(lens,(11,12,19),"trim",1.9,rot)
    p.rounded(lens+axis*3.66,(7.6,9.6,17.5),"silver",1.6,rot)
    for shift in (-3.8,3.8):
        a = lens+axis*7.28+outside*shift
        p.pipe(a,a+axis*.96,2.44,"lamp",tip=2.28,n=14)
    navigation(p,end-axis*17.8-n*8.8,1 if front else -1)


def rotor(m,s,front,shaft):
    tag = ("F" if front else "R")+("L" if s<0 else "R")
    p = m.joint("Rotor"+tag,shaft)
    n = -UP if front else UP
    # Stagger the blades at rest. Diagonal pairs share the same pitch
    # and can use the same signed Y rotation in play.
    clock = {"FL":178,"FR":4,"RL":-83,"RR":-96}[tag]
    hand = s*(-1 if front else 1)
    p.lathe(shaft-n*4,shaft+n*4.7,[(0,7.2),(.15,10),(.28,10.3),(.59,9.8),
            (.85,7.7),(1,6.3)],"ink",24)
    screw(p,shaft+n*4.76,n,3.16)
    # Hinged roots neck down before widening into thin twisted paddles.
    # The pale end is a short wear strip, matching the reference blades.
    for blade in range(3):
        orient = rotation(y=clock+120*blade)
        pin = shaft+orient@Vector((14,0,0))
        for sign in SIDES:
            offset = UP*(sign*2.35)
            p.bar(shaft+offset,pin+offset,2.1,8.7,"ink",.8)
            p.pipe(pin+offset,pin+offset*1.4,5,"case",n=16)
        screw(p,pin+n*3.3,n,2.55)
        p.pipe(pin-n*3.26,pin+n*3.3,2.32,"steel",n=14)
        rings = []
        for r,sweep,width,pitch,half in (
            (10,0,4,0,1.3),(14,0,8.6,0,1.56),(20,.4,7.7,4,1.52),
            (25,.8,12,9,1.61),(33,1.7,21.9,15,1.72),(47,2.3,27.2,17,1.65),
            (67,2.4,26.9,13,1.41),(88,1.9,23.5,11,1.11),
            (108,1.2,19.1,9,.89),(125,.4,16.1,8,.76),
            (130,.15,15.1,7,.69),(RADIUS,0,13.8,7,.61)):
            ca,sa = cos(radians(pitch)),sin(radians(pitch))*hand
            ring = []
            for u,v in ((-.5,0),(-.45,-.58),(-.31,-.89),(-.05,-.82),(.26,-.46),
                        (.49,-.13),(.5,.11),(.26,.46),(0,.96),(-.23,1),(-.41,.74)):
                y = v*half*ca+u*width*sa
                z = sweep*hand+u*width*ca-v*half*sa
                reach = sqrt(r*r-z*z) if r==RADIUS else r
                ring.append(shaft+orient@Vector((reach,y,z)))
            rings.append(ring)
        start = len(p.faces)
        p.sweep(rings,"blade",top="tip",
                side={(j,i):"tip" for j in (9,10) for i in range(len(rings[0]))})
        p.smooth.extend(range(start+1,len(p.faces)-1))


def x2d():
    m = Assembly("ScoutDrone",dict(hull="292d32",panel="353a41",case="2d3137",
                 battery="20242a",trim="3d4249",graphite="42474e",aerial="20232a",
                 steel="676c73",alloy="4f5256",ink="171a20",night="0d0f12",
                 rubber="232429",carbon="21262d",tow="292f37",silver="8b949b",
                 blade="2b2d35",tip="adafb1",lamp="c9c7bf"))
    d = m.joint("Detail")
    chassis(m.body,d)
    bridge(m.body,d)
    camera(m)
    for s in SIDES:
        for front,(x,y,z) in ((True,FRONT),(False,REAR)):
            shaft = Vector((s*x,y,z))
            arm(m.body,d,s,front,shaft)
            rotor(m,s,front,shaft)
    for part in m.parts.values():
        part.pivot *= .001
        part.verts = [v*.001 for v in part.verts]
    # Three blades cannot reach all four extremes simultaneously. Check
    # their swept circles against the flying envelope independently of phase.
    points = [v for p in m.parts.values() for v in p.verts]
    for tag,p in m.parts.items():
        if tag.startswith("Rotor"):
            r = max(sqrt((v.x-p.pivot.x)**2+(v.z-p.pivot.z)**2) for v in p.verts)
            points.extend(p.pivot+Vector((s*r,0,s*r)) for s in SIDES)
    for i,extent in enumerate((.66,.2,.56)):
        assert abs(max(v[i] for v in points)-min(v[i] for v in points)-extent)<.0001
    return m


def master():
    x2d().build(dust=.01,service=.02)
