"""ChinaReaper. In-flight GJ-2 using the Wing Loong II exhibition dimensions.

The three-view and specification card give 11 m length, 20.5 m span and
4.1 m standing height. The last includes extended gear. The airframe is
centred near the wing quarter chord with -Z forward, Y up, in metres.

https://www.armyrecognition.com/military-products/army/unmanned-systems/unmanned-aerial-vehicles/wing-loong-ii-2-uav-male-armed-drone-data-pictures-video-11906174
https://www.armyrecognition.com/images/stories/asia/china/unmanned_systems/wing_loong_2/Wing-Loong_2_II_UAV_MALE_armed_Unmanned_Aerial_Vehicle_Medium-Altitude_Long_Endurance_line_drawing_blueprint_001.jpg
https://commons.wikimedia.org/wiki/File:2025-02-26_PLA_GJ-2_%28Chengdu_Wing_Loong_2%29.jpg
https://commons.wikimedia.org/wiki/File:Wing_Loong_II_side_view.jpg
https://commons.wikimedia.org/wiki/File:Wing_Loong_II_fron_view.jpg
https://commons.wikimedia.org/wiki/File:GJ-1%26GJ-2_at_Changchun_Airshow_20250921.jpg

See Logs/gj2/SOURCES.md for each local reference. Stations, sections, gear
doors, camera and blade dimensions are estimates from the views. Length
includes the air-data probe seen in flight. The lone exhibition-style
guided store is a visual proxy for the roster strike, not a known PLA fit.
"""
from math import cos, pi, radians, sin, sqrt, tau

from armour import Assembly, SIDES, Vector, circle, rotation


PROBE = (0, .008, -5.40)
SHAFT = (0, .142, 5.028)
CAMERA = (0, -.696, -3.73)
RACKS = (1.296, 2.32, 3.34)
RELEASE = (RACKS[0], -.397, -.028)

# Longitudinal station, half beam, chine, crown and keel. The radome swells
# ahead of the wing. A single crease runs into the tapered engine fairing.
BODY = (
    (-5.06, .041, -.039, .031, -.070),
    (-5.01, .124, -.040, .077, -.116),
    (-4.91, .219, -.042, .153, -.203),
    (-4.75, .329, -.044, .269, -.341),
    (-4.56, .416, -.045, .389, -.423),
    (-4.32, .489, -.046, .503, -.442),
    (-4.03, .535, -.047, .598, -.447),
    (-3.73, .560, -.048, .655, -.449),
    (-3.47, .572, -.048, .670, -.449),
    (-3.23, .575, -.048, .656, -.449),
    (-2.95, .575, -.048, .603, -.449),
    (-2.63, .575, -.048, .510, -.449),
    (-2.32, .575, -.048, .431, -.449),
    (-2.02, .575, -.048, .378, -.449),
    (-1.65, .575, -.048, .350, -.449),
    (-1.10, .575, -.048, .346, -.449),
    ( -.48, .575, -.048, .346, -.449),
    (  .39, .570, -.047, .345, -.449),
    ( 1.04, .551, -.044, .343, -.444),
    ( 1.47, .521, -.036, .341, -.420),
    ( 1.97, .486, -.022, .339, -.380),
    ( 2.44, .460, -.004, .335, -.330),
    ( 2.91, .434,  .018, .326, -.280),
    ( 3.33, .404,  .043, .314, -.231),
    ( 3.86, .351,  .072, .300, -.169),
    ( 4.27, .295,  .104, .280, -.122),
    ( 4.62, .246,  .129, .263, -.067),
    ( 4.84, .192,  .142, .248, -.011),
    ( 4.91, .161,  .142, .239,  .013),
)


def skin(p, rings, tile, side=None):
    first = len(p.faces)
    p.sweep(rings, tile, side=side, wrap=True)
    p.smooth.extend(range(first+1, len(p.faces)-1))


def section(row):
    z, r, chine, crown, keel = row
    depth = chine-keel
    lower = ((1, 0), (.975, .104), (.566, .898), (.492, .979),
             (.397, 1), (-.397, 1), (-.492, .979), (-.566, .898),
             (-.975, .104), (-1, 0))
    bottom = [Vector((x*r, chine-t*depth, z)) for x, t in lower]
    arc = (pi*i/28 for i in range(27, 0, -1))
    return bottom+[Vector((r*cos(a), chine+(crown-chine)*sin(a)**.83, z)) for a in arc]


def airframe(m, d):
    p = m.body
    rings = [section(row) for row in BODY]
    colours = {}
    for j, row in enumerate(BODY[:-1]):
        for i in range(len(rings[0])):
            if i < 9:
                colours[j,i] = "belly"
            elif row[0] < -2.02 and 10 <= i <= 35:
                colours[j,i] = "radome"
            elif row[0] >= 3.86:
                colours[j,i] = "panel"
    skin(p, rings, "hull", colours)
    # Radome joint and flush fasteners, then the lower chine rivet row.
    for index in (10, -1):
        d.tube([ring[index] for ring in rings[:14]], .005, "edge")
        for a,b in zip(rings[:13], rings[1:14]):
            for t in (.24, .76):
                pt = a[index].lerp(b[index], t)
                d.stud(pt, (-1 if pt.x < 0 else 1, .10, 0), .007, "panel")
    for index in (1, 8):
        d.tube([ring[index] for ring in rings[2:-2]], .004, "edge")
        for a,b in zip(rings[2:16], rings[3:17]):
            for t in (.15, .5, .85):
                pt = a[index].lerp(b[index], t)
                d.stud(pt, (-1 if pt.x < 0 else 1, -.45, 0), .006, "panel")
    for j in (13, 15, 18, 20, 23, 25, 27):
        ring = rings[j]
        d.tube(ring[9:]+ring[:1], .0045, "edge")
        if j in (15, 20, 25):
            d.tube(ring[:10], .004, "edge")
    # The two static ports sit below the chine. Probe and its tip use the
    # actual nose station so the total length stays independent of detail.
    for s in SIDES:
        p.pipe((s*.39,-.161,-3.97), (s*.489,-.161,-3.97), .025, "steel",
               tip=.020, cap="night", n=14)
    p.lathe((0, .008, -5.016), PROBE,
            [(0,.040),(.10,.034),(.24,.019),(.39,.014),(.92,.011),(1,.008)],
            "steel", n=16)
    d.pipe((0,.008,-5.28), (0,.008,-5.29), .016, "alloy", n=12)
    gear_doors(p, d)
    engine(p, d)


def gear_doors(p, d):
    # Closed gear. Narrow nose well followed by broader trapezoidal doors
    # on the sloping faces of the lower hull. No deployed wheel geometry.
    for s in SIDES:
        d.rounded((s*.092, -.450, -2.376), (.174,.011,1.317), "panel", .005, cut=.054)
        for z in (-2.85, -1.94):
            d.pipe((s*.18,-.453,z-.068), (s*.18,-.453,z+.068), .009, "edge")
        # Follow the flat between the two chine radii at each station.
        outline = []
        for z,r,y,_,bottom in BODY[16:20]:
            a = Vector((s*.975*r, y-.104*(y-bottom), z))
            b = Vector((s*.566*r, y-.898*(y-bottom), z))
            outline.append([a.lerp(b,t) + Vector((s*.003,-.002,0)) for t in (.13,.86)])
        track = [v[0] for v in outline]+[v[1] for v in reversed(outline)]
        d.tube(track+track[:1], .004, "edge")
        for i in range(3):
            a,b = outline[i][0], outline[i+1][0]
            d.pipe(a.lerp(b,.3), a.lerp(b,.54), .009, "panel")
    p.rounded((0,-.448,.247), (.406,.018,1.375), "belly", .008, cut=.084)
    d.tube([(0,-.458,-.438), (0,-.458,.931)], .004, "edge")
    for z in (-1.42, -.81):
        d.pipe((0,-.445,z), (0,-.456,z), .103, "edge", n=24)
        d.pipe((0,-.453,z), (0,-.458,z), .096, "belly", n=24)
        for x,t in circle(6):
            d.stud((.081*x, -.458, z+.081*t), (0,-1,0), .007, "edge")


# Span station, height, leading and trailing Z, thickness/chord, local bank.
# Nearly constant root chord out to the third hardpoint. The outer panels
# taper towards both edges, then turn up continuously into the winglets.
WING = (
    (.34,  .008, -.486, 1.042, .157, 0),
    (.78,  .010, -.476, 1.039, .148, 0),
    (1.06, .011, -.470, 1.038, .143, 0),
    (3.55, .026, -.437, 1.023, .131, 0),
    (4.24, .033, -.408, 1.002, .127, 0),
    (6.32, .067, -.306,  .849, .119, 1),
    (8.00, .095, -.218,  .729, .112, 1),
    (9.55, .121, -.137,  .621, .108, 1),
    (9.95, .134, -.109,  .596, .106, 7),
    (10.047,.164,-.081,  .587, .104, 31),
    (10.110,.231,-.038,  .575, .090, 58),
    (10.140,.322, .012,  .564, .084, 75),
    (10.226,.641, .178,  .549, .073, 75),
    (10.243,.686, .217,  .537, .066, 75),
)
TAIL = (
    (.145, .164, 2.637, 4.168, .109, 34),
    (.496, .400, 2.724, 4.162, .102, 34),
    (1.91, 1.354,3.066, 4.135, .093, 34),
    (3.19, 2.218,3.379, 4.110, .085, 34),
    (3.28, 2.279,3.425, 4.104, .085, 34),
    (3.307,2.297,3.473, 4.063, .080, 34),
)


def surface(s, row, q, face):
    """Sample a rounded leading edge and a slightly cambered mean line."""
    x,y,lead,trail,ratio,bank = row
    chord = trail-lead
    thickness = 5*ratio*(.2969*sqrt(q)-.126*q-.3516*q*q+.2843*q**3-.1015*q**4)
    h = chord*(.046*q*(1-q)+face*max(.0025, thickness))
    return Vector((s*(x-sin(radians(bank))*h), y+cos(radians(bank))*h, lead+chord*q))


def wing_panel(p, s, rows, fractions, tile):
    # Lower skin runs nose to tail on the right panel. Reverse winding on
    # the mirrored side so both upper surfaces catch the same highlights.
    loop = [(q,-1) for q in fractions]+[(q,1) for q in reversed(fractions)]
    skin(p, [[surface(s,row,q,face) for q,face in loop[::s]] for row in rows], tile)


def flying_surfaces(m, d, s, rows, joints):
    # The hinge channel is open all the way through to the underside.
    # Keep the small vertical tip integral with its final outer panel.
    wing_panel(m.body, s, rows,
               (0,.002,.008,.02,.04,.07,.11,.17,.24,.32,.42,.54,.64,.724), "hull")
    for i,(start,end) in enumerate(zip(joints, joints[1:])):
        bay = list(rows[start:end+1])
        if start:
            bay[0] = tuple(a+.007*(b-a) for a,b in zip(bay[0], bay[1]))
        if end != len(rows)-1:
            bay[-1] = tuple(a+.007*(b-a) for a,b in zip(bay[-1], bay[-2]))
        movable = i > 0 and end < len(rows)-1
        wing_panel(m.body, s, bay, (.731,.748,.805,.9,.971,1), "panel" if movable else "hull")
        if movable:
            # Fairings run with the chord. Each projects through the hinge
            # line by a few centimetres to seat the flap in the parent skin.
            for t in (.12,.84):
                row = tuple(a+t*(b-a) for a,b in zip(bay[0],bay[-1]))
                a,b = surface(s,row,.644,-1), surface(s,row,.796,-1)
                d.lathe(a,b,[(0,.006),(.26,.024),(.67,.025),(.92,.014),(1,.006)],
                        "armor", n=12)
                d.pipe(a.lerp(b,.507), a.lerp(b,.553), .026, "edge", n=10)
    for j in joints[1:-1]:
        # Narrow butt joints follow the curved skins around each rib.
        for face in SIDES:
            d.tube([surface(s,rows[j],q,face) for q in
                    (.002,.008,.02,.04,.07,.11,.17,.24,.32,.42,.54,.64,.724)], .0038,"edge")
    for face in SIDES:
        d.tube([surface(s,row,.17,face) for row in rows[1:]], .003, "panel")


def wings(m, d):
    for s in SIDES:
        flying_surfaces(m, d, s, WING, (0,2,4,5,7,13))
        flying_surfaces(m, d, s, TAIL, (0,1,3,5))
        # The formation light lies at the winglet bend, not at the cap.
        corner = (s*10.094,.176,.013)
        d.bulb(corner, (.044,.041,.093), "edge", n=14, rows=8)
        d.bulb((s*10.107,.185,-.021), (.038,.035,.080), "red" if s<0 else "nav", n=14, rows=7)
        # Tip static dischargers and small vertical fairings on the V-tail.
        for row in (WING[7], WING[10], TAIL[3]):
            pivot = surface(s,row,.963,1)
            d.pipe(pivot, pivot+Vector((0,0,.118)), .006, "alloy", tip=.003)
        d.pipe((s*3.22,2.22,3.68), (s*3.22,2.389,3.68), .015, "radome", tip=.009)
        # Elliptical carry-through and aft wing-root fillet.
        m.body.bulb((s*.50,.005,.278), (.392,.156,.835), "hull", n=28, rows=12)
        m.body.hull([(-.055,.185,.738,.054,s*.559,1.039),
                     (.026,.214,.756,.055,s*.559,1.043),
                     (.100,.132,.481,.039,s*.493,.946)], "hull")
        # Two small upper inspection caps on the flat, thicker root section.
        for x,z in ((1.83,.115),(2.846,.11)):
            row = tuple(a+(x-1.06)/2.49*(b-a) for a,b in zip(WING[2], WING[3]))
            loc = surface(s, row, (z-row[2])/(row[3]-row[2]), 1)
            d.pipe(loc-Vector((0,.012,0)), loc+Vector((0,.005,0)), .071, "edge", n=22)
            d.pipe(loc, loc+Vector((0,.007,0)), .065, "panel", n=22)
            d.block(loc+Vector((0,.008,0)), (.032,.004,.008), "seam")


def engine(p, d):
    # Ventral fin under the rear pod. Narrow the foil at both edges, leave
    # the tip full depth, and keep its trailing edge clear of the prop disc.
    keel = []
    for y,front,back,r in ((-.935,3.216,3.894,.029),(-.901,3.183,3.927,.032),
                           (-.354,3.014,4.018,.052),(-.101,2.962,4.062,.071)):
        keel.append([Vector((u*r,y,front+q*(back-front))) for u,q in
                     ((0,0),(.53,.048),(.91,.175),(1,.315),(.74,.596),(.1,1),
                      (-.1,1),(-.74,.596),(-1,.315),(-.91,.175),(-.53,.048))])
    skin(p,keel,"belly")
    d.tube([row[4] for row in keel], .004,"edge")
    d.tube([row[7] for row in keel], .004,"edge")
    # Raised dorsal scoop with rolled intake lip and an inset black throat.
    scoop = []
    for z,w,h,base in ((2.209,.143,.477,.292),(2.253,.147,.482,.282),
                       (2.535,.159,.478,.271),(2.977,.174,.444,.247),
                       (3.38,.141,.373,.238),(3.728,.085,.303,.226)):
        scoop.append([Vector((w*cos(a),base+(h-base)*sin(a),z))
                      for a in (pi*i/18 for i in range(18,-1,-1))])
    skin(p,scoop,"panel")
    d.tube(scoop[0],.010,"armor")
    d.bulb((0,.387,2.204),(.131,.077,.009),"night",n=24,rows=10)
    for x in (-.061,0,.061):
        d.block((x,.393,2.194),(.007,.120,.010),"alloy")
    for s in SIDES:
        # Outlets are carried by the rear cowling, ahead of the blade plane.
        a = Vector((s*.138,.287,2.827))
        b = Vector((s*.221,.433,3.318))
        d.lathe(a,b,[(0,.114),(.37,.112),(.68,.099),(.94,.091),
                     (1,.093),(1,.079),(.83,.078)], "steel", n=24, top="night")
        d.pipe(a.lerp(b,.812),a.lerp(b,.834),.096,"alloy",n=22)
        # Seat the cooling louvres directly on the actual cowling facets.
        fore, aft = section(BODY[19]), section(BODY[20])
        for j in range(6):
            t = .14+j*.142
            lip = []
            for i in (35,34,33,32):
                pt = fore[i].lerp(aft[i],t)
                lip.append(Vector((s*pt.x,pt.y,pt.z)))
            d.tube(lip,.011,"armor")
            d.tube([pt+Vector((0,0,.024)) for pt in lip], .012, "seam")
        # Quick-release catches along the cowling seam.
        for j in (15,19,20,21,22,23,24,25):
            z,w,y,_,_ = BODY[j]
            d.rounded((s*w,y+.033,z), (.013,.025,.063), "edge", .005)
            d.block((s*(w+.008),y+.034,z), (.005,.013,.042), "armor")
    # Spine aerials and two low fairings. Keep their bases seated over the
    # curved hull rather than building a flat deck across the shoulders.
    for z,y,h,length in ((-1.24,.342,.11,.096),(.66,.340,.094,.083),(1.394,.334,.305,.202)):
        d.bulb((0,y,z), (.054,.025,.82*length), "panel", n=16, rows=8)
        p.hull([(y,.036,length,.013,0,z),
                (y+h*.88,.024,length*.49,.010,0,z+h*.24),
                (y+h,.017,length*.43,.007,0,z+h*.28)],"radome")
    for z in (-1.538, -.178):
        d.bulb((0,.343,z),(.093,.032,.196),"radome",n=22,rows=9)
    p.pipe((0,.142,4.836), (0,.142,4.984),.131,"alloy",tip=.126,n=32)
    d.ring((0,.142,4.926),.129,.008,"steel",rot=rotation(x=90),n=30)


def camera(m):
    p = m.body
    p.hull([(-.521,.340,.315,.075,0,-3.730),(-.496,.433,.387,.089,0,-3.730),
            (-.412,.472,.409,.115,0,-3.754)], "belly")
    p.pipe((0,-.491,-3.73), (0,-.528,-3.73), .222, "seam", n=32)
    g = m.joint("Gimbal", CAMERA)
    centre = Vector(CAMERA)
    g.bulb(centre, (.235,.239,.235), "panel", n=36, rows=18)
    for s in SIDES:
        g.pipe(centre+Vector((s*.212,0,0)),centre+Vector((s*.235,0,0)),
               .095,"edge",n=22)
        g.pipe(centre+Vector((s*.231,0,0)),centre+Vector((s*.24,0,0)),
               .081,"armor",n=22)
        g.rounded(centre+Vector((s*.235,.048,.03)),(.029,.198,.154),"panel",.013,cut=.046)
        g.pipe(centre+Vector((s*.238,0,0)),centre+Vector((s*.251,0,0)),
               .055,"panel",n=20)
        for y,z in circle(5):
            g.stud(centre+Vector((s*.251,y*.041,z*.041)),(s,0,0),.005,"edge")
    # Shallow down-look at bind. All three glazed apertures, seals and
    # lens cups share the ball pivot so the optical axes move together.
    rot = rotation(x=-11)
    def at(x,y,z):
        return centre + rot @ Vector((x,y,z))
    g.rounded(at(0,.009,-.176),(.354,.302,.106),"armor",.045,rot,cut=.073)
    g.rounded(at(-.085,.037,-.220),(.143,.180,.036),"trim",.016,rot,cut=.045)
    g.rounded(at(-.085,.037,-.239),(.126,.163,.012),"night",.005,rot,cut=.039)
    g.rounded(at(-.085,.037,-.245),(.112,.146,.009),"glass",.004,rot,cut=.035)
    for x,y,r in ((.081,-.045,.089),(.083,.088,.055)):
        g.lathe(at(x,y,-.195),at(x,y,-.249),
                [(0,r*.94),(.45,r),(.90,r),(1,r*.94),(1,.86*r),(.86,.85*r)],
                "trim", n=32, top="night")
        g.bulb(at(x,y,-.238),(.797*r,.797*r,.012),"optic",n=24,rows=12,rot=rot)
        g.ring(at(x,y,-.246),.83*r,.003,"alloy",rot=rotation(x=79),n=24)
    for x,y in ((-.137,-.071),(-.047,-.096),(.012,.103),(.143,.049)):
        g.stud(at(x,y,-.228),rot @ Vector((0,0,-1)), .005, "steel")


def propeller(m):
    p = m.joint("Propeller", SHAFT)
    hub = Vector(SHAFT)
    p.lathe((0,.142,4.958), (0,.142,5.60),
            [(0,.148),(.027,.168),(.182,.174),(.294,.163),(.489,.136),
             (.693,.097),(.865,.056),(.965,.023),(1,.005)], "panel", n=36)
    p.ring((0,.142,4.984), .167, .005, "edge", rot=rotation(x=90), n=32)
    # Cross sections twist and sweep aft towards each narrow blade tip.
    # Radius, half-chord, thickness, chordwise shift, axial offset, twist.
    blade = ((.148,.039,.032, .000,.000,47),
             (.229,.043,.027, .002,.000,43),
             (.337,.064,.019, .011,.004,37),
             (.492,.081,.014, .021,.009,31),
             (.703,.087,.011, .023,.016,24),
             (.933,.073,.009, .003,.025,19),
             (1.094,.057,.007,-.032,.039,15),
             (1.151,.047,.006,-.058,.045,14),
             (1.174,.022,.004,-.079,.047,13))
    for i in range(3):
        angle = i*tau/3 + radians(12)
        radial = Vector((sin(angle),cos(angle),0))
        tangent = Vector((cos(angle),-sin(angle),0))
        p.pipe(hub+radial*.122,hub+radial*.201,.054,"alloy",tip=.047,n=16)
        p.pipe(hub+radial*.194,hub+radial*.215,.048,"blade",n=16)
        rings = []
        for radius,w,t,offset,z,twist in blade:
            c,v = cos(radians(twist)), sin(radians(twist))
            base = hub+radial*radius+tangent*offset+Vector((0,0,z))
            rings.append([base+tangent*(u*w*c-b*t*v)+Vector((0,0,u*w*v+b*t*c))
                          for u,b in circle(14)])
        skin(p,rings,"blade")
        p.tube([row[0] for row in rings[2:]], .0035, "trim")


def pylons(m, d):
    # Three shallow racks per wing. The lower latch and empty shoe stay
    # on the aircraft when the one visible store releases.
    p = m.body
    for s in SIDES:
        for i,span in enumerate(RACKS):
            x = s*span
            z = RELEASE[2]+.017*i
            base = RELEASE[1]+.018*i
            p.hull([(base+.039,.101,.693,.034,x,z),
                    (base+.099,.125,.718,.039,x,z+.017),
                    (-.144,.123,.847,.046,x,z+.038),
                    (-.036,.183,.885,.077,x,z+.043)], "panel")
            d.rounded((x,base+.025,z),(.119,.051,.758),"armor",.011,cut=.024)
            d.rounded((x,base+.003,z),(.074,.013,.689),"alloy",.004)
            for f in SIDES:
                d.pipe((x-.072,base+.097,z+f*.233),(x+.072,base+.097,z+f*.233),
                       .017,"edge",cap="steel",n=12)
                d.block((x,base-.005,z+f*.212),(.143,.027,.080),"trim",.009)
                for side in SIDES:
                    d.bar((x+side*.035,base+.067,z+f*.211),
                          (x+side*.081,base-.031,z+f*.211), .019,.037,"armor")
                    d.pipe((x+side*.081,base-.024,z+f*.211),
                           (x+side*.081,base-.040,z+f*.211),.019,"edge",n=10)
            d.rounded((x+s*.064,base+.149,z+.045),(.012,.082,.207),"armor",.005)
            for f in SIDES:
                d.stud((x+s*.071,base+.149,z+.126*f+.045),(s,0,0),.009,"edge")


def payload(m):
    p = m.joint("Payload", RELEASE)
    x, y, z = RELEASE
    y -= .142
    def axis(v):
        return Vector((x,y,z+v))
    p.lathe(axis(-.844),axis(.842),
            [(0,.043),(.012,.061),(.055,.091),(.123,.117),(.191,.122),
             (.694,.122),(.753,.112),(.883,.084),(.968,.074),(1,.068)],
            "store", n=28, top="armor")
    p.bulb(axis(-.839),(.044,.044,.029),"glass",n=18,rows=10)
    for a,r in ((-.631,.117),(-.556,.123),(.312,.123),(.655,.085)):
        p.pipe(axis(a-.008),axis(a+.008),r+.002,"armor",n=28)
    for s in SIDES:
        p.rounded((x,y+.121,z+s*.212),(.091,.035,.071),"steel",.007)
    # Paired sets of thin swept fins, with the larger cruciform at the tail.
    for i in range(4):
        rot = rotation(z=45+90*i)
        for a,b,root,h,cut in ((.445,.816,.069,.224,.155),(-.544,-.382,.107,.156,.075)):
            p.hull([(root,.019,b-a,.007,0,(a+b)/2),
                    (h,.008,b-a-cut,.003,0,(a+b+cut)/2)], "store",rot=rot,origin=axis(0))


def gj2():
    m = Assembly("ChinaReaper",dict(
        hull="79848f", radome="808b94", panel="747f8a", armor="6a747e",
        belly="6f7a85", edge="5d6871", seam="404a54", blade="272a2e",
        nav="387458", red="af4038", trim="373f44", steel="71767b",
        alloy="464e53", store="a3a99f"))
    d = m.joint("Detail")
    airframe(m,d)
    wings(m,d)
    camera(m)
    propeller(m)
    pylons(m,d)
    payload(m)
    # Check the full silhouette including upturned tips and probe. A broad
    # enough tolerance for the rounded winglet foil, independent of the gear.
    verts = [v for part in m.parts.values() for v in part.verts]
    assert abs(max(v[2] for v in verts)-min(v[2] for v in verts)-11.) < .001
    assert abs(max(v[0] for v in verts)-min(v[0] for v in verts)-20.5) < .01
    return m


def master():
    gj2().build(dust=0., service=0.)
