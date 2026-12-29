"""Orion / Inokhodets, RivalReaper. All distances in field metres.

The published Orion-E dimensions are the roster's proxy for the aircraft
in service. 16 m span, 8 m nose to spinner. The 3 m height includes the
extended landing gear. The aircraft here is in flight, gear stowed.
https://kronshtadt.ru/assets/files/productfiles/Orion_eng.pdf#page=2
https://kronshtadt.ru/assets/files/productfiles/Орион_new/Орион-Э%20(eng).pdf#page=3
Two-bladed 1.9 m AV-115 on the early airframe.
https://ckp-vmf.ru/bpla-orion/
https://www.armyrecognition.com/focus-analysis-conflicts/army/conflicts-in-the-world/russia-ukraine-war-2022/russia-uses-kronshtadt-orion-inokhodets-drone-in-ukraine-armed-with-guided-missile

Photos in Logs/orion. Side and bank give the early short radome, camera
position and high aspect ratio wing. The exhibition examples with the
larger fairing inform the sensor apertures and wing fillets only.
https://defence-ua.com/media/illustration/articles/2335f251370c9be0.jpg
https://www.airwar2.ru/image/idop/bpla/orion/orion-4.jpg
https://www.armyrecognition.com/images/stories/news/2021/august/Orion_drone_to_be_tested_with_Vikhr-M_missile_in_end_of_year.jpg
https://tvd.im/uploads/posts/2020/04/kronstadt-orion-e_1.jpg
https://news.store.rambler.ru/img/5f2f69ae4754c0285628c2e253e8fe6e?img-1-resize=height%3A400%2Cfit%3Amax&img-2-filter=sharpen&img-format=auto
https://euro-sd.com/wp-content/uploads/2021/09/ORION-E-UAV-with-VIKHR-ATGM.jpeg
https://hvylya.net/crops/d1802e/834x0/1/0/2025/11/06/N5YwIaAx7PdMZYOJYOt1oeFN2sKU5xVpjJFGI57s.jpeg
Rear view of the cowl, exhausts and two wing stations after a release.
https://defence-ua.com/media/contentimages/67864144d4bd2337.jpg

Origin near the wing quarter chord, -Z forward. Fuselage sections, CG,
tail cant, closed gear panels and control divisions estimated from photos.
One detachable guided store represents the single game strike. Its shape
and station are visual estimates, with both suspension rails on the wing.
"""
from math import copysign, cos, pi, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, circle, rotation


SHAFT = (0,-.009,3.647)
CAMERA = (0,-.448,-2.655)
STATION = 1.684
STORE = (STATION,-.332,-.114)

# Station, half-beam, keel, crown and height of maximum breadth as a
# fraction of section depth. The chin is nearly flat under the radome.
SECTIONS = (
    (-4.,.012,-.164,-.155,.23),(-3.987,.062,-.174,-.137,.24),
    (-3.957,.121,-.185,-.104,.24),(-3.891,.19,-.199,-.031,.24),
    (-3.792,.248,-.217,.071,.243),(-3.67,.293,-.229,.164,.258),
    (-3.531,.324,-.235,.239,.265),(-3.434,.333,-.238,.269,.273),
    (-3.235,.342,-.241,.298,.286),(-3.026,.345,-.244,.303,.302),
    (-2.661,.35,-.248,.294,.315),(-1.971,.346,-.255,.277,.357),
    (-1.257,.337,-.265,.269,.413),(-.635,.325,-.275,.268,.461),
    (-.278,.322,-.277,.27,.478),(.543,.316,-.271,.269,.49),
    (1.328,.308,-.265,.263,.505),(2.147,.299,-.253,.256,.514),
    (2.64,.288,-.246,.247,.526),(2.816,.293,-.251,.242,.535),
    (3.078,.322,-.257,.235,.556),(3.318,.31,-.239,.226,.568),
    (3.438,.271,-.216,.213,.564),(3.53,.198,-.176,.176,.517),
    (3.565,.154,-.159,.142,.5))
RADOME = 7


def skin(i,angle):
    z,r,bottom,top,f = SECTIONS[i]
    a,b = cos(angle),sin(angle)
    broad = bottom+f*(top-bottom)
    y = broad+(top-broad)*b if b>=0 else broad+(broad-bottom)*b
    if i==RADOME:
        z += .073*b
    return Vector((r*copysign(abs(a)**(.96 if b>0 else .69),a),y,z))


def panel_point(z,angle):
    """Interpolate along the same loft as the skin for fitted inspection covers."""
    prev = skin(0,angle)
    for i in range(1,len(SECTIONS)):
        point = skin(i,angle)
        if z<=point.z:
            return prev.lerp(point,(z-prev.z)/(point.z-prev.z))
        prev = point
    return prev


def loft(p,layers,paint,*,side=None,cap=None):
    first = len(p.faces)
    p.sweep(layers,paint,side=side,top=cap)
    p.smooth.extend(range(first+1,len(p.faces)-1))


def seam(p,points,half=.0035):
    p.tube(points+[points[0]],half,"seal",6)


def airframe(p):
    n = 48
    rings = [[skin(i,-j*2*pi/n) for j in range(n)] for i in range(len(SECTIONS))]
    finish = {(i,j):"hull" if i<19 else "panel"
              for i in range(RADOME,len(rings)-1) for j in range(n)}
    loft(p,rings,"radome",side=finish,cap="frame")
    for i in (RADOME,12,17,19,22):
        seam(p,rings[i],.004 if i==RADOME else .0027)
    for s in SIDES:
        def at(z,a):
            return panel_point(z,a if s>0 else pi-a)
        # Two flush latches and a small rectangular hatch on each side.
        for z,a in ((-3.163,.339),(-1.478,.335)):
            p.pipe(at(z,a),at(z,a)+Vector((s*.011,0,0)),.023,"seal",cap="steel",n=14)
            p.stud(at(z,a)+Vector((s*.011,0,0)),(s,0,0),.007,"frame")
        seam(p,[at(z,a) for z,a in ((-1.184,.45),(-1.155,.537),(-.958,.537),
             (-.924,.453),(-.924,.31),(-.924,.16),(-.924,.024),(-.924,-.08),
             (-.951,-.173),(-1.151,-.173),(-1.184,-.08),(-1.184,.079),(-1.184,.26))])
        for z in (-1.155,-.955):
            for a in (-.056,.406):
                p.stud(at(z,a),(s,0,0),.007,"steel")
        # Inspection split on the upper nose, curving into the chin.
        joints = [at(-1.546,pi/2-i*.121) for i in range(13)]
        joints += [at(z,a) for z,a in ((-1.613,-.076),(-1.971,-.17),(-2.661,-.17),
                                       (-3.026,-.163),(-3.18,-.118))]
        joints += [at(-3.258,pi/2-i*.128) for i in range(12,-1,-1)]
        p.tube(joints,.0028,"seal",6)
        for z in (-3.119,-2.923,-2.227,-1.771):
            p.stud(at(z,-.149),(s,0,0),.007,"silver")
    # Raised GPS covers on the spine. The rear blade and the ventral
    # aerials have solid bases on the skin.
    for z,r in ((-2.908,.073),(-1.607,.096),(.867,.066)):
        c = panel_point(z,pi/2)
        p.lathe(c-Vector((0,.018,0)),c+Vector((0,.03,0)),
                [(0,r),(.509,r),(.755,r*.83),(1,r*.43)],"radome",24)
    p.rounded((0,.277,-2.272),(.219,.047,.336),"panel",.013,cut=.052)
    p.rounded((0,.299,-2.272),(.173,.029,.293),"hull",.011)
    p.rounded((0,.24,1.696),(.131,.054,.241),"panel",.015)
    p.sweep([[(x,y,z+u) for x,u in ellipse(w,d)] for y,z,w,d in
             ((.254,1.696,.027,.102),(.393,1.743,.019,.064),(.412,1.754,.013,.053))],"panel")
    for x,z,h in ((-.096,-1.006,.166),(.066,-.935,.223),(.0,1.47,.087)):
        p.rounded((x,-.261,z),(.067,.04,.157),"panel",.01)
        p.pipe((x,-.263,z),(x,-.255-h,z+.041),.012,"frame",tip=.005,n=10)


def ellipse(a,b,n=16):
    return [(a*x,b*y) for x,y in circle(n)]


def bays(p):
    # Doors close flush against the underside in the airborne pose.
    for s in SIDES:
        for z0,z1,a,b in ((-2.319,-1.45,.015,.447),(.155,1.385,.224,1.217)):
            def bottom(z,t):
                return panel_point(z,-pi/2+s*t)
            turn = [a+.064+(b-a-.128)*i/7 for i in range(8)]
            path = [(z0+.042,a)]+[(z0,t) for t in turn]
            path += [(z0+.044,b),((z0+z1)*.5,b),(z1-.049,b)]
            path += [(z1,t) for t in reversed(turn)]+[(z1-.045,a),((z0+z1)*.5,a)]
            seam(p,[bottom(z,t) for z,t in path],.0041)
            for z in (z0+.151,z1-.16):
                p.pipe(bottom(z-.053,b),bottom(z+.053,b),.009,"panel",cap="steel",n=8)


# Semi-span station, centre height, leading edge, chord and thickness
# ratio. The flared saddle buries the wing tube inside the fuselage.
WING = ((.184,.007,-.516,1.572,.207),(.301,.009,-.446,1.468,.166),
        (.388,.009,-.388,1.365,.146),(.553,.009,-.354,1.301,.139),
        (1.32,.017,-.336,1.214,.135),(3.85,.053,-.288,.951,.132),
        (6.66,.114,-.215,.65,.125),(7.81,.142,-.188,.526,.123),
        (7.941,.145,-.175,.504,.119),(7.989,.146,-.149,.464,.097),
        (8.,.146,-.124,.425,.058))
TAIL = ((.169,.032,2.125,1.222,.148),(.301,.136,2.231,1.092,.114),
        (.488,.286,2.354,.947,.102),(1.813,1.405,2.807,.574,.093),
        (2.038,1.595,2.891,.502,.091),(2.07,1.622,2.918,.461,.064))


def station(grid,x):
    for a,b in zip(grid,grid[1:]):
        if x<=b[0]:
            t = (x-a[0])/(b[0]-a[0])
            return tuple(u+t*(v-u) for u,v in zip(a,b))
    return grid[-1]


def foil(grid,s,x,f,surface=1):
    """Cambered main wing, symmetric tail. Rounded nose and finite trailing edge."""
    x,y,leading,chord,ratio = station(grid,x)
    thick = 5*ratio*(.2969*sqrt(f)-.126*f-.3516*f**2+.2843*f**3-.1015*f**4)
    if grid is WING:
        y += chord*(.058*f*(1-f)+thick*surface)
    else:
        x -= .645*thick*chord*surface
        y += .764*thick*chord*surface
    return Vector((s*x,y,leading+chord*f))


def flight_surface(p,grid,s):
    # Opening a physical hinge gap keeps the moving surfaces legible from
    # both sides, without dark lines running along every edge of the wing.
    wing = grid is WING
    hinge = .731 if wing else .705
    front = [0,.003,.011,.023,.046,.076,.12,.181,.257,.339,.448,.556,.65,hinge-.004]
    aft = [hinge+.004,.788,.853,.918,.969,1.]
    def section(x,fs):
        rim = [foil(grid,s,x,f) for f in fs]
        rim += [foil(grid,s,x,f,-1) for f in reversed(fs) if f>0]
        return rim[::-s]
    loft(p,[section(row[0],front) for row in grid],"hull")
    breaks = (.184,.512,2.602,4.873,7.893,8.) if wing else (.169,.372,2.024,2.07)
    for i,(a,b) in enumerate(zip(breaks,breaks[1:])):
        start = a+.004 if i else a
        end = b-.004 if b<breaks[-1] else b
        strips = [start]+[r[0] for r in grid if start<r[0]<end]+[end]
        loft(p,[section(x,aft) for x in strips],"panel" if i in (1,2,3) else "hull")
    # Pins bridge the narrow hinge reveal. Fairings fit to each local
    # underside as the section gets thinner toward the outer station.
    hinges = (.696,1.613,2.44,2.784,3.813,4.67,5.056,6.472,7.653) if wing else (.444,1.142,1.919)
    for x in hinges:
        p.pipe(foil(grid,s,x-.047,hinge,0),foil(grid,s,x+.047,hinge,0),
               .013 if wing else .008,"frame",n=10)
        a,b = foil(grid,s,x,.64,-1),foil(grid,s,x,.844,-1)
        fairing = Vector((0,-.008,0)) if wing else Vector((s*.007,-.008,0))
        p.lathe(a+fairing,b+fairing,[(0,.006),(.21,.018),(.58,.018),
                (.903,.01),(1,.004)],"panel",12)
    for x in ((.569,2.602,4.873,7.815) if wing else (.444,1.888)):
        arc = [foil(grid,s,x,f,-1) for f in reversed(front[1:])]
        arc += [foil(grid,s,x,f) for f in front]
        p.tube(arc,.0025,"seal")
    if not wing:
        return
    for x in (.641,1.938,4.124):
        c = foil(grid,s,x,.445)
        p.lathe(c-Vector((0,.009,0)),c+Vector((0,.005,0)),[(0,.061),(.81,.061),
                (1,.054)],"panel",20)
        for a,b in circle(6):
            p.stud(c+Vector((a*.043,.004,b*.043)),r=.0045,tile="steel")
    p.bulb((s*7.965,.146,-.076),(.035,.024,.064),"red" if s<0 else "nav",16,9)
    p.bulb((s*7.854,.145,.211),(.049,.017,.053),"lamp",14,8)
    for x in (6.892,7.702):
        a = foil(grid,s,x,.977,0)
        p.pipe(a,a+Vector((s*.01,0,.11)),.005,"frame",tip=.002,n=7)


def engine(p):
    # Two shoulders around a narrow belly scoop and the exposed exhaust
    # stubs below the pusher. Leave a clear disc behind the tail.
    for s in SIDES:
        rings = []
        for z,x,y,w,h in ((2.656,.211,.019,.041,.091),(2.816,.236,.023,.085,.124),
                          (3.056,.253,.026,.116,.166),(3.259,.244,.031,.124,.167),
                          (3.396,.225,.037,.118,.148),(3.468,.219,.041,.085,.106)):
            rings.append([(s*x+w*a,y+h*b,z) for a,b in circle(24)[::-1]])
        loft(p,rings,"panel",cap="night")
        p.pipe((s*.229,.036,3.458),(s*.229,.036,3.475),.062,"frame",cap="ink",n=20)
        for j in range(4):
            y = .002+.021*j
            p.pipe((s*.18,y,3.477),(s*.276,y,3.477),.006,"alloy",n=7)
        p.pipe((s*.09,-.208,3.182),(s*.09,-.31,3.416),.039,"steel",cap="ink",n=18)
        p.pipe((s*.09,-.299,3.391),(s*.09,-.311,3.42),.031,"coal",cap="night",n=16)
        for i in range(5):
            z = 2.832+i*.061
            a = panel_point(z,1.01 if s>0 else pi-1.01)
            p.bar(a+Vector((s*.036,-.019,.011)),a+Vector((-s*.024,.021,-.016)),
                  .021,.013,"seal",.003)
    p.hull([(-.375,.276,.444,.078,0,3.089),(-.342,.373,.621,.091,0,3.057),
            (-.235,.41,.705,.108,0,3.012),(-.175,.388,.664,.081,0,3.02)],"panel")
    p.rounded((0,-.305,2.762),(.271,.064,.091),"ink",.012)
    p.pipe((0,SHAFT[1],3.528),SHAFT,.115,"alloy",n=28)


def propeller(m):
    p = m.joint("Propeller",SHAFT)
    origin = Vector(SHAFT)
    p.lathe((0,SHAFT[1],3.584),(0,SHAFT[1],4.),
            [(0,.149),(.12,.168),(.472,.157),(.68,.132),(.876,.087),(.981,.038),(1,.012)],
            "panel",36)
    p.ring((0,SHAFT[1],3.718),.162,.004,"seal",rotation(x=90),32)
    # Elliptical blade sections revolve with the spinner about field Z.
    for a in (radians(29),radians(209)):
        radial = Vector((cos(a),sin(a),0))
        tangent = Vector((-sin(a),cos(a),0))
        p.pipe(origin+radial*.137,origin+radial*.205,.045,"alloy",n=18)
        layers = []
        for r,w,t,pitch,sweep in ((.164,.034,.026,49,0),(.243,.061,.018,44,-.003),
                (.358,.078,.012,36,-.011),(.489,.081,.01,29,-.014),(.712,.069,.009,22,-.007),
                (.844,.057,.007,19,.008),(.923,.043,.005,17,.018),(.949,.014,.003,17,.023)):
            angle = radians(pitch)
            chord = tangent*cos(angle)+Vector((0,0,sin(angle)))
            depth = tangent*(-sin(angle))+Vector((0,0,cos(angle)))
            centre = origin+radial*r+tangent*sweep
            layers.append([centre+chord*u+depth*v for u,v in ellipse(w,t)[::-1]])
        loft(p,layers,"carbon",cap="trim")


def imager(m):
    fixed = m.body
    c = Vector(CAMERA)
    # The collar and bearings stay with the airframe. The ball face is
    # perpendicular to field -Z so its bind direction is the optical axis.
    fixed.lathe((0,-.21,c.z),(0,-.297,c.z),[(0,.24),(.48,.245),(.64,.239),
                (.84,.226),(1,.204)],"panel",36,top="frame")
    fixed.ring((0,-.27,c.z),.226,.009,"seal",n=36)
    for s in SIDES:
        fixed.rounded((s*.219,-.355,c.z),(.047,.218,.138),"panel",.012,cut=.035)
        fixed.pipe((s*.201,c.y,c.z),(s*.247,c.y,c.z),.071,"panel",cap="frame",n=24)
        fixed.pipe((s*.245,c.y,c.z),(s*.253,c.y,c.z),.053,"hull",n=24)
        for a,b in circle(6):
            fixed.stud((s*.252,c.y+.041*a,c.z+.041*b),(s,0,0),.005,"steel")
    p = m.joint("Gimbal",c)
    p.lathe(c+Vector((0,0,.212)),c-Vector((0,0,.159)),
            [(0,.022),(.032,.072),(.093,.116),(.171,.151),(.269,.181),(.399,.203),
             (.529,.212),(.615,.212),(.729,.205),(.843,.188),(.957,.158),(1,.138)],
            "panel",40,top="frame")
    p.ring(c-Vector((0,0,.158)),.135,.007,"seal",rotation(x=90),32)
    for x,y,r in ((-.046,.016,.07),(.064,.046,.042),(.06,-.047,.031),
                  (-.009,-.086,.021),(-.004,.104,.016)):
        point = c+Vector((x,y,-.151))
        p.lathe(point,point-Vector((0,0,.026)),
                [(0,r),(.56,r),(.83,r*.926),(1,r*.886),(1,r*.767),(.834,r*.736)],
                "rubber",24,top="ink")
        p.lathe(point-Vector((0,0,.02)),point-Vector((0,0,.026)),
                [(0,r*.751),(.43,r*.723),(.763,r*.54),(1,r*.281)],
                "glass" if r>.035 else "optic",24)
        p.ring(point-Vector((0,0,.022)),.937*r,.034*r,"alloy",rotation(x=90),20)


def pylons(p):
    for s in SIDES:
        x = s*STATION
        p.hull([(-.215,.081,.479,.027,x,-.059),(-.143,.086,.551,.026,x,-.019),
                (-.063,.118,.69,.044,x,.055),(-.009,.158,.788,.045,x,.137)],"panel")
        p.rounded((x,-.207,-.067),(.143,.046,.623),"frame",.008)
        p.rounded((x,-.233,-.067),(.079,.022,.591),"alloy",.004)
        for z in (-.271,.113):
            p.pipe((x-.098,-.196,z),(x+.098,-.196,z),.019,"steel",n=12)
            for a in SIDES:
                p.bar((x+a*.079,-.194,z),(x+a*.045,-.269,z),.023,.026,"frame",.004)
                p.stud((x+a*.045,-.258,z),(0,-1,0),.014,"rubber")
        p.tube([(x,-.164,.176),(x,-.181,.253),(x,-.208,.295),
                (x,-.238,.277),(x,-.235,.189)],.01,"rubber",8)


def payload(m):
    p = m.joint("Payload",STORE)
    x,y,z = STORE
    # A single compact external store on the starboard rack. The two
    # mounting lugs leave with the store, the sway braces remain visible.
    p.lathe((x,y,z-.819),(x,y,z+.762),[(0,.009),(.013,.031),(.047,.056),
            (.096,.078),(.148,.081),(.809,.081),(.887,.078),(.968,.059),
            (1,.055),(1,.043),(.982,.039)],"store",28,top="ink",
            side={(i,j):"frame" for i in (7,8,9) for j in range(28)})
    for a in (-.561,-.392,.308,.533):
        p.ring((x,y,z+a),.081,.0035,"trim",rotation(x=90),22)
    for u in (-.271,.113):
        p.rounded((x,y+.082,u),(.044,.036,.059),"alloy",.006)
    for i in range(4):
        rot = rotation(z=45+i*90)
        for profile in (((.064,-.521),(.137,-.472),(.146,-.381),(.066,-.398)),
                        ((.064,.291),(.188,.444),(.19,.579),(.073,.572))):
            p.sweep([[Vector(STORE)+rot@Vector((v,r,u)) for r,u in profile]
                     for v in (.006,-.006)],"store")


def orion():
    m = Assembly("RivalReaper",dict(hull="87939e",panel="808c96",radome="cbd1d2",
                 seal="515962",frame="424952",carbon="292d31",nav="388c65",store="959a98"))
    airframe(m.body)
    bays(m.body)
    for s in SIDES:
        flight_surface(m.body,WING,s)
        flight_surface(m.body,TAIL,s)
    engine(m.body)
    propeller(m)
    imager(m)
    pylons(m.body)
    payload(m)
    points = [v for part in m.parts.values() for v in part.verts]
    assert abs(max(v[0] for v in points)-min(v[0] for v in points)-16)<.001
    assert abs(max(v[2] for v in points)-min(v[2] for v in points)-8)<.001
    return m


def master():
    orion().build(dust=.025,service=.07,
                  exhaust=((0,-3.356,-.301),(5.9,4.8,7.2)))
