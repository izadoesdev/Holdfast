"""RivalScoutDrone. Mavic 3 Enterprise with the two-window 3E camera.

https://enterprise.dji.com/mavic-3-enterprise/specs
https://dl.djicdn.com/downloads/DJI_Mavic_3_Enterprise/20240606/DJI_Mavic_3E_3T_User_Manual_EN.pdf
https://www.bhphotovideo.com/c/product/1730106-REG/dji_cp_en_00000430_01_propellers_for_mavic_3.html/overview
https://store.ired.co.uk/products/dji-mavic-3e-drone-enterprise-series
https://droneworksireland.ie/products/dji-mavic-3e

The plan and the manual's propeller-on dimensions put the larger bare
dimension across the forward motors. DJI labels the unpropped measurements
347.5 x 283 x 107.7 mm L x W x H. Use 347.5 across, 283 fore-aft, 380.1
diagonal in plan and the Enterprise 9453F's 239 mm disc. Motor stagger,
shell sections, sockets and optics estimated from Logs/mavic3e/SOURCES.md.
Origin at the centre of the four arms. +Y up, -Z forward. Millimetres
throughout construction, converted once for the metre-scale assembly.
"""
from math import cos, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, circle, rotation


def metres(model, diagonal):
    centres = [model.parts["Rotor"+tag].pivot for tag in ("FL","FR","RL","RR")]
    for a,b in ((centres[0], centres[3]), (centres[1], centres[2])):
        assert abs(sqrt((a.x-b.x)**2+(a.z-b.z)**2)-diagonal) < .01
    for part in model.parts.values():
        part.pivot *= .001
        part.verts = [Vector(v)*.001 for v in part.verts]
    return model


def loft(p, rows, tile, side=None):
    start = len(p.faces)
    p.sweep(rows, tile, side=side, wrap=True)
    p.smooth.extend(range(start+1, len(p.faces)-1))


def lens(p, centre, normal, radius, tile="optic"):
    """Recessed aperture, retaining bezel and a shallow convex cover."""
    c, n = Vector(centre), Vector(normal).normalized()
    p.lathe(c-n*(radius*.64), c+n*(radius*.21),
            [(0,.92*radius),(.45,radius),(.89,radius),(1,.91*radius),
             (1,.77*radius),(.81,.73*radius)], "seal", n=20, top="night")
    p.pipe(c+n*(radius*.02), c+n*(radius*.088), radius*.726, "night", n=20)
    rot = Vector((0,1,0)).rotation_difference(n).to_matrix()
    p.bulb(c+n*(radius*.087), (.609*radius,.129*radius,.609*radius),
           tile, n=18, rows=8, rot=rot)


def beam(p, a, b, profile, tile):
    """Filleted rectangular arm with a stepped root, in the local arm frame."""
    a,b = Vector(a),Vector(b)
    axis = (b-a).normalized()
    side = Vector((axis.z,0,-axis.x)).normalized()
    up = axis.cross(side)
    rows = []
    for t,w,h,r in profile:
        ring = []
        for s,f,angle in ((1,-1,-90),(-1,-1,-180),(-1,1,-270),(1,1,-360)):
            # Clockwise around the arm axis. The first cap faces the root.
            for j in range(4):
                v = radians(angle+90-j*30)
                ring.append(a.lerp(b,t) + side*((w/2-r)*s+r*cos(v)) + up*((h/2-r)*f+r*sin(v)))
        rows.append(ring)
    loft(p,rows,tile)


def rotor(m, tag, pivot, phase, hand, blade, tip=None):
    """One rotating pair including its quick-lock cap and folding pins.

    Each model supplies its own blade stations in mm from the motor axis.
    At a station specify half chord, thickness radius, sweep and pitch.
    """
    p = m.joint("Rotor"+tag, pivot)
    c = Vector(pivot)
    y = Vector((0,1,0))
    p.lathe(c-3.1*y, c+3.7*y, [(0,8.7),(.32,9.4),(.63,9.4),(.91,7.9),(1,6.8)],
            "blade", n=20)
    p.pipe(c+3.5*y,c+4.1*y,3.6,"seal",n=16)
    p.stud(c+4*y,r=1.7,tile="steel")
    for s in SIDES:
        axis = Vector((s*sin(phase),0,s*cos(phase)))
        across = Vector((axis.z,0,-axis.x))
        pin = c+axis*8.5
        p.pipe(pin-2.3*y,pin+2.3*y,4.7,"blade",n=14)
        p.pipe(pin+2.3*y,pin+3*y,1.55,"silver",n=12)
        p.pipe(pin+3*y,pin+3.2*y,.77,"seal",n=6)
        rows = []
        for r,w,h,offset,angle in blade:
            ca,sa = cos(radians(angle)), hand*sin(radians(angle))
            centre = c+axis*r+across*(hand*offset)
            rows.append([centre+across*(u*w*ca+v*h*sa)+y*(u*w*sa-v*h*ca)
                         for u,v in circle(12)])
        # Moulded elastomer end of the commercial low-noise blade.
        ends = {(len(rows)-2,i):tip for i in range(12)} if tip else None
        loft(p,rows,"blade",ends)


FRONT, REAR = 159., 129.
Z = .5*sqrt(380.1**2-(FRONT+REAR)**2)
GIMBAL = (0,-19,-128.5)
BLADE = (
    (8.5,4.0,1.33,0,8),(14,4.1,1.18,.1,13),(19,5.2,1.13,-.8,17),
    (28,9.7,1.09,-1.6,20),(38,10.2,.97,-1.7,18),(61,9.1,.86,-1.1,15),
    (82,7.8,.79,.1,13),(96,6.7,.71,1.9,10),(108,5.6,.68,3.6,9),
    (119.3,2.6,.54,4.15,8))


def fuselage(p, d):
    # The shoulder over the camera is hollow underneath. The battery slides
    # between the narrower rear arm bosses and leaves the sensor deck exposed.
    shell = []
    for z,w,base,top,lid in (
            (-153,20,12,29,13),(-151,26,10,31,16),(-146,34,7,34,22),
            (-138,39,6,36,25),(-125,41,5,37,27),(-101,41,4,37.5,26),
            (-83,41,3,38,26),(-73,41,1,38,24),(-56,39,-1,37,23),
            (-28,36,-3,35,21),(1,33,-4,34,20),(7,32,-4,32,19)):
        points = ((w,base+4),(w-2,base+1),(w-5,base),(5-w,base),
                  (2-w,base+1),(-w,base+4),(-w,top-12),(2-w,top-8),
                  (-lid-2,top-1),(-lid,top),(lid,top),(lid+2,top-1),
                  (w-2,top-8),(w,top-12))
        # Keep a shallow bevel even where the shoulders roll down at the nose.
        shell.append([Vector((x,y,z)) for x,y in points])
    loft(p,shell,"hull")
    for i in (0,5):
        d.tube([row[i] for row in shell[1:]],.45,"seam")
    d.tube(shell[3][5:]+shell[3][:1],.40,"seam")
    p.hull([(-42,49,110,9,0,-30),(-37,57,125,12,0,-31),
            (-18,65,128,11,0,-31),(4,72,128,11,0,-31),
            (11,67,127,10,0,-31)],"armor")
    p.hull([(-39,48,56,8,0,32),(-35,55,65,12,0,29),
            (-12,64,69,14,0,27),(12,66,69,15,0,27),
            (27,62,67,14,0,27),(30,53,64,12,0,27)],"panel")
    p.rounded((0,31.1,31),(61,5.4,49),"seam",2.2,cut=10)
    # Wide hood intake with discrete vertical dividers visible from above.
    d.rounded((0,37.3,-128),(39,2.5,7.1),"night",1,cut=2)
    for i in range(-6,7):
        d.bar((i*2.75,38,-131),(i*2.75,39.3,-125.7),.81,1.15,"trim")
    d.rounded((0,39.4,-124.9),(42,2.95,3.8),"hull",1.23)
    d.rounded((0,38,-86),(13.5,4.3,21),"armor",1.9,cut=4)
    d.rounded((0,39.6,-86),(11.2,3.6,17),"hull",1.6,cut=3)
    for s in SIDES:
        d.pipe((s*28,33,-79),(s*28,37,-79),3.24,"silver",n=14)
        d.pipe((s*28,37,-79),(s*28,37.2,-79),1.95,"night",n=8)
        # Corner sensors look outwards through the outer edges of the brow.
        lens(p,(s*32.3,20.3,-146),(s*.55,.04,-.84),8.25)
        lens(p,(s*28.4,16.6,56.2),(s*.59,.06,.81),7.78)
        lens(d,(s*20.8,33.65,29),(0,1,0),6.4)
        for i in range(2):
            d.rounded((s*(27-i*.9),30,-6+10*i),(8.5,1.7,5),"seal",.62,
                      rot=rotation(z=-s*33),cut=1.1)
        d.rounded((s*32,-9,27),(4.2,21,24),"trim",1.52,cut=2.1)
        for i in range(-2,3):
            d.block((s*34.1,-8+i*3.25,28),(1.1,1.1,15),"armor",.36)
    d.rounded((0,33.7,14),(20,3.2,18),"night",1.37)
    for i in range(-2,3):
        d.rounded((i*3.3,35.4,14),(1.65,1.15,14),"trim",.54)
    d.pipe((0,33.5,41),(0,35.6,41),8.35,"seal",n=18)
    d.bulb((0,35.8,41),(5.8,3.12,5.8),"lamp",n=18,rows=7)
    d.rounded((0,1.5,61.1),(36,15,2.8),"seam",1.28)
    d.rounded((0,2,62.4),(32,11,1.5),"armor",.73)
    for i in range(4):
        d.block((-8.1+5.4*i,1.6,63.3),(3.3,1.6,.73),"lamp",.22)
    # Recessed underside optics with moulded lattice flanking each window.
    d.rounded((0,-42.1,-26),(42,3.6,88),"panel",1.49,cut=7)
    for z in (-51,-9):
        lens(d,(0,-44,z),(0,-1,0),9.3)
        for s in SIDES:
            for j in range(7):
                d.rounded((s*14.3,-43.78,z+4.1*j-12),(6,.93,2.02),"seam",.41)
    d.pipe((0,-44,-30),(0,-45.1,-30),5.5,"lamp",n=18)


def gimbal(m):
    p = m.body
    g = m.joint("Gimbal", GIMBAL)
    x,y,z = GIMBAL
    p.rounded((x,4,z+5),(48,8,37),"seal",3.2,cut=7.1)
    for s in SIDES:
        p.rounded((s*24,-8.5,z+2.8),(6.8,28,15),"trim",2.6)
        p.pipe((s*20.3,y,z),(s*28.5,y,z),10.3,"seal",tip=9.2,n=24)
        g.pipe((s*16.8,y,z),(s*21.1,y,z),10.6,"trim",n=24)
    # The 3E has a chamfered lower-left corner. A narrow telephoto
    # aperture sits above a much taller wide-angle window in the same tray.
    g.rounded((x,y,z+1.3),(37,37,39),"trim",4.1,cut=4.5)
    def bezel(outline, front, back, tile, inset):
        rings = []
        for depth,k in ((front,inset),(front+.72,1),(back,1)):
            rings.append([Vector((u*k,y+v*k,z+depth)) for u,v in outline])
        loft(g,rings,tile)
    bezel(((-16.7,15.6),(-14.2,17.1),(14.7,17.1),(17.1,14.7),(17.1,-14.7),
           (14.8,-17.1),(-8.3,-17.1),(-17.1,-8.2),(-17.1,14.9)), -20.1,-16.8,"silver",.939)
    bezel(((-9.2,12.5),(-7,14.7),(12.7,14.7),(14.3,13.1),(14.3,6.5),
           (13.4,5.7),(-8.3,5.7),(-9.2,6.6)), -21.3,-19.8,"glass",.951)
    bezel(((-14.7,2.9),(-13.2,4.2),(13.2,4.2),(14.7,2.8),(14.7,-12.9),
           (13.3,-14.7),(-7.6,-14.7),(-14.7,-7.5)), -21.3,-19.8,"glass",.960)
    for u,v,r in ((1.4,10.3,3.73),(.4,-5.2,7.7)):
        g.pipe((u,y+v,z-21.1),(u,y+v,z-21.55),r,"night",n=22)
        g.bulb((u,y+v,z-21.46),(r*.82,r*.82,.55),"optic",n=22,rows=9)
    for s in SIDES:
        g.stud((s*11,y-18.35,z+9),(0,-1,0),1.08,"seal")


def arm(m, d, s, front):
    p = m.body
    tag = ("F" if front else "R")+("L" if s<0 else "R")
    x,y,z = (s*FRONT,17.7,-Z) if front else (s*REAR,-24,Z)
    a = Vector((s*35,13,-82) if front else (s*29,-22,29))
    b = Vector((x,y,z))
    # Front arm folds back in plan. The lower rear link has a transverse
    # hinge, a visible seam in the outer shell and only a stubby landing pad.
    hinge = Vector((0,1,0) if front else (s,0,0))
    p.lathe(a-hinge*11,a+hinge*11,
            [(0,8.9),(.12,11.4),(.78,11.4),(.96,10.1),(1,8.7)],"panel",n=24)
    d.pipe(a+hinge*10.9,a+hinge*11.6,5.4,"seam",n=16)
    d.stud(a+hinge*11.6,hinge,1.86,"steel")
    beam(p,a,b,((0,18,17,3.3),(.08,17.1,16,3.1),(.18,13.5,13.4,2.6),
                (.77,12.9,12.2,2.2),(.9,14.7,13.5,3.1),(1,19.5,14.6,3.8)),"panel")
    beam(d,a,b,((.135,15.3,15.1,2.8),(.144,15.2,15,2.8)),"seam")
    p.lathe((x,y-11,z),(x,y+7,z),[(0,9.1),(.10,11.9),(.23,14.1),
            (.43,14.75),(.84,14.75),(1,13.1)],"panel",n=28)
    p.lathe((x,y+6,z),(x,y+23.7,z),[(0,13),(.11,13.4),(.17,12.6),
            (.85,12.6),(.96,11.3),(1,9.2)],"seal",n=28)
    d.pipe((x,y+8.2,z),(x,y+9.1,z),13.0,"steel",n=24)
    for u,v in circle(8):
        d.pipe((x+u*10,y+16,z+v*10),(x+u*10,y+23.1,z+v*10),1.01,"trim",n=8)
    p.pipe((x,y+23,z),(x,y+26,z),7.9,"trim",n=20)
    if front:
        foot = Vector((x-s*20,-61.3,z-10.1))
        beam(p,b-Vector((0,6,0)),foot,
             ((0,13.6,15,3.8),(.16,12.4,14.6,3.2),(.92,9.3,11.7,2.6),(1,9.1,11.4,2.5)),"panel")
        d.rounded((x,11,z-13.6),(8.2,6.3,2.4),"seam",1.17)
        d.rounded((x,11,z-14.8),(6,3.8,1.2),"lamp",.58)
    else:
        foot = Vector((x-s*4,-61.3,z+10.1))
        p.lathe((x,y-6,z),foot,[(0,11.6),(.2,10.4),(.46,7.3),(1,5.6)],"panel",n=20)
        d.rounded((x,y-2,z+14.4),(8.6,6.2,2.6),"lamp",1.1)
    p.rounded(foot,(10.3,5.4,14.7),"rubber",2.15,cut=3.2)
    hand = s if front else -s
    rotor(m,tag,(x,y+26.2,z),radians(s*(29 if front else -44)),hand,BLADE,"tip")


def mavic3e():
    m = Assembly("RivalScoutDrone",dict(
        hull="686a70", armor="43454c", panel="575960", seam="33353b",
        seal="1a1b20", trim="292b30", blade="27272b", silver="94989e",
        steel="606168", rubber="1c1d20", tip="de9443"))
    d = m.joint("Detail")
    fuselage(m.body,d)
    gimbal(m)
    for s in SIDES:
        for front in (True,False):
            arm(m,d,s,front)
    return metres(m,380.1)


def master():
    mavic3e().build(dust=0., service=0.)
