"""FreeReaper, a visual proxy for the Shaheen fixed-wing family.

Lawfare identifies a family of aircraft. Its lead still and the larger
crop show the same small flying wing with raised tips and a dark centre
pod. Both reproduce one oblique view.
https://www.lawfaremedia.org/article/hayat-tahrir-al-sham-s-drone-force
Logs/shaheen/launch.png
https://lawfare-assets-new.azureedge.net/assets/images/default-source/article-images/screenshot-2024-12-13-at-9-36-04-am.png
Logs/shaheen/ref.jpg
https://i.rawii.app/images/38/01/480138.jpg

Every dimension and proportion is an estimate for the game. The apparent
scale beside the person in the frame suggests a span around 1.74 m and
length around .94 m. Depth, underside, lens, propeller, panel breaks and
the hidden side of the tips are inferred. The nose camera uses the fleet
Gimbal joint for the view. The aircraft itself leaves on commitment.
Field coordinates in metres, +Y up, -Z forward, origin near wing centre.
"""
from math import copysign, cos, radians, sin

from armour import Assembly, SIDES, Vector, circle, rotation
from orion import ellipse, loft


CAMERA = (0,.024,-.439)
SHAFT = (0,.003,.431)

# The pod narrows towards the motor and has rounded facets across its
# shoulders. Each row is depth station, centre height and two half extents.
POD = ((-.429,.013,.039,.039),(-.416,.017,.057,.057),
       (-.374,.021,.071,.069),(-.299,.024,.084,.078),
       (-.186,.025,.096,.089),(-.056,.022,.102,.094),
       (.036,.015,.099,.091),(.121,.008,.091,.079),
       (.216,.005,.079,.069),(.292,.004,.064,.058),
       (.357,.003,.049,.047),(.385,.003,.041,.039))


def pod(p):
    def shell(z,y,w,h):
        return [Vector((w*copysign(abs(a)**.81,a),y+h*copysign(abs(b)**.83,b),z))
                for a,b in circle(32)[::-1]]
    rings = [shell(*row) for row in POD]
    panels = {(i,j):"cap" for i in (0,1,2,9,10) for j in range(32)}
    loft(p,rings,"hull",side=panels,cap="frame")
    for i in (3,9,11):
        p.tube(rings[i]+rings[i][:1],.0017,"joint",6)
    # The upper lid is a thin shell over the faceted spine. Its seam
    # follows the crown and the two long returns.
    lid = []
    for z,y,w,h in POD[3:9]:
        base = shell(z,y,w,h)[18:29]
        lid.append([v+Vector((0,.004,0)) for v in base]+
                   [v-Vector((0,.002,0)) for v in reversed(base)])
    loft(p,lid,"cover")
    for edge in (0,10):
        p.tube([row[edge] for row in lid],.0018,"joint")
        for i in (1,4):
            p.stud(lid[i][edge],r=.0033,tile="steel")
    p.rounded((0,.114,-.103),(.037,.008,.053),"frame",.003,rotation(x=-1))
    p.rounded((0,.118,-.106),(.018,.006,.029),"trim",.002)
    # A small double-ended tab stands proud of the forward cap in the still.
    p.pipe((0,.081,-.376),(0,.111,-.379),.005,"frame",n=10)
    p.pipe((-.023,.109,-.379),(.023,.109,-.379),.006,"rubber",n=10)
    p.rounded((0,-.067,.137),(.052,.019,.065),"frame",.004)
    p.pipe((0,-.068,.139),(0,-.171,.164),.005,"rubber",tip=.002,n=9)
    # Worn landing skid and narrow vents under the afterbody.
    p.sweep([[(x,y+dy,z) for x,dy in ellipse(w,h,12)[::-1]] for z,y,w,h in
             ((-.311,-.05,.013,.005),(-.188,-.066,.021,.008),
              (-.041,-.074,.022,.009),(.09,-.071,.013,.005))],"skid")
    for s in SIDES:
        for i in range(4):
            z = .22+.016*i
            p.bar((s*(.056-.0027*i),-.042+.002*i,z),
                  (s*(.03-.0013*i),-.06+.0023*i,z+.004),.006,.005,"joint")


# Half span, datum height, leading and trailing stations, thickness.
# The edges sweep by different amounts. The last part of the wing turns
# into a short rounded tip fin without a separate tailplane.
PLAN = ((.037,.002,-.281,.254,.106),(.091,.003,-.251,.258,.096),
        (.138,.003,-.222,.266,.083),(.234,.003,-.163,.277,.071),
        (.447,.006,-.046,.308,.055),(.703,.014,.102,.356,.04),
        (.79,.019,.153,.37,.033),(.811,.023,.167,.37,.027),
        (.824,.034,.179,.37,.022))
FRONT = ((0,0),(.008,.156),(.041,.298),(.118,.44),(.226,.516),
         (.324,.536),(.463,.479),(.607,.357),(.728,.226),
         (.728,-.11),(.58,-.184),(.38,-.28),(.212,-.315),
         (.087,-.272),(.024,-.169),(.006,-.098))
FLAP = ((.742,.211),(.891,.108),(.985,.057),(1,.047),(1,-.038),
        (.93,-.045),(.759,-.1),(.742,-.085))


def wing_point(s,x,u,h=0):
    for a,b in zip(PLAN,PLAN[1:]):
        if x<=b[0]:
            t = (x-a[0])/(b[0]-a[0])
            _,y,lead,trail,depth = (c+t*(d-c) for c,d in zip(a,b))
            return Vector((s*x,y+depth*h,lead+u*(trail-lead)))
    raise ValueError("Outside wing plan")


def flying_wing(p,s):
    def section(x,profile):
        return [wing_point(s,x,u,h) for u,h in profile[::-s]]
    loft(p,[section(row[0],FRONT) for row in PLAN],"wing")
    # Small reveals separate the elevon from the foam skin. Keep the
    # round hinge knuckles in the same draw as the body.
    for start,end,tile in ((.037,.319,"wing"),(.323,.774,"cover"),(.778,.824,"wing")):
        stations = [start]+[x for x,*_ in PLAN if start<x<end]+[end]
        loft(p,[section(x,FLAP) for x in stations],tile)
    for x in (.154,.356,.543,.739,.796):
        p.pipe(wing_point(s,x-.01,.735,.045),wing_point(s,x+.01,.735,.045),
               .0044,"trim",n=8)
    for x in (.136,.778):
        p.tube([wing_point(s,x,u,h) for u,h in FRONT[:9]],.00145,"joint")
    # Low fairing on the outer panel with a short control horn visible
    # against the flat trailing edge.
    servo = wing_point(s,.575,.534,.394)
    p.rounded(servo,(.045,.016,.069),"cap",.004,rotation(x=7))
    p.bulb(servo+Vector((0,.007,.002)),(.018,.011,.026),"hull",14,8)
    p.pipe(servo+Vector((-s*.012,.015,0)),servo+Vector((s*.024,.015,0)),.006,"frame")
    a = servo+Vector((s*.019,.015,.002))
    b = wing_point(s,.594,.833,.156)
    p.bar(a,a+Vector((0,.014,.007)),.005,.009,"alloy")
    p.bar(b,b+Vector((0,.022,-.004)),.005,.014,"frame")
    p.pipe(a+Vector((0,.014,.007)),b+Vector((0,.022,-.004)),.0018,"steel",n=7)
    # Canted tip profiles are narrow at the crown and thicker at the root.
    tip = ((.806,.022,.164,.37,.015),(.82,.038,.175,.372,.013),
           (.841,.082,.211,.386,.009),(.856,.109,.252,.39,.006),
           (.865,.125,.292,.384,.004),(.868,.13,.318,.362,.002))
    layers = []
    for x,y,a,b,w in tip:
        layers.append([(s*x+u,y,(a+b)/2+v) for u,v in ellipse(w,(b-a)/2,24)])
    loft(p,layers,"cap")
    p.tube([wing_point(s,.804,u,h) for u,h in FRONT[:9]],.002,"hull",7)


def camera(m):
    # The still does not resolve the lens mount. Keep a small recessed
    # forward-facing optic in the pod, with the aim pivot at the glass.
    fixed = m.body
    c = Vector(CAMERA)
    fixed.lathe((0,.024,-.421),(0,.024,-.441),
                [(0,.037),(.48,.035),(.869,.031),(1,.027)],"frame",24,top="ink")
    for s in SIDES:
        fixed.pipe((s*.021,c.y,c.z),(s*.033,c.y,c.z),.009,"cap",cap="alloy",n=12)
        fixed.stud((s*.032,c.y,c.z),(s,0,0),.0033,"steel")
    p = m.joint("Gimbal",c)
    p.lathe(c+Vector((0,0,.015)),c-Vector((0,0,.024)),
            [(0,.016),(.308,.024),(.602,.023),(.806,.02),(1,.016)],"trim",24)
    p.lathe(c-Vector((0,0,.019)),c-Vector((0,0,.029)),
            [(0,.016),(.52,.018),(.832,.017),(1,.014),(1,.012),(.867,.011)],"frame",22,top="night")
    p.lathe(c-Vector((0,0,.027)),c-Vector((0,0,.031)),
            [(0,.0115),(.454,.011),(.817,.008),(1,.004)],"glass",24)


def propeller(m):
    fixed = m.body
    fixed.lathe((0,.003,.378),(0,.003,.422),
                [(0,.039),(.19,.039),(.24,.033),(.877,.033),(1,.028)],"frame",24,top="alloy")
    for a,b in circle(10):
        fixed.pipe((a*.033,.003+b*.033,.391),(a*.033,.003+b*.033,.411),
                   .002,"steel",n=6)
    fixed.pipe((0,.003,.413),SHAFT,.013,"alloy",n=16)
    p = m.joint("Propeller",SHAFT)
    c = Vector(SHAFT)
    p.lathe(c-Vector((0,0,.012)),(0,.003,.47),
            [(0,.019),(.17,.023),(.55,.022),(.791,.016),(.954,.009),(1,.005)],"cap",24)
    for azimuth in (radians(22),radians(202)):
        out = Vector((cos(azimuth),sin(azimuth),0))
        right = Vector((-sin(azimuth),cos(azimuth),0))
        layers = []
        for radius,w,h,curl,angle in ((.013,.008,.006,0,39),(.035,.015,.004,-.002,36),
                    (.065,.017,.003,-.003,31),(.097,.015,.002,0,22),
                    (.121,.012,.0018,.004,17),(.133,.006,.0016,.009,15),
                    (.135,.002,.001,.009,14)):
            t = radians(angle)
            chord = right*cos(t)+Vector((0,0,sin(t)))
            normal = right*(-sin(t))+Vector((0,0,cos(t)))
            origin = c+out*radius+right*curl
            layers.append([origin+u*chord+v*normal for u,v in ellipse(w,h,12)[::-1]])
        loft(p,layers,"blade")


def shaheen():
    m = Assembly("FreeReaper",dict(hull="41464b",wing="454b51",cap="343a3d",
                 cover="4d5256",frame="222728",joint="2a2f31",skid="56574d",
                 trim="404443",blade="292d31"))
    pod(m.body)
    for s in SIDES:
        flying_wing(m.body,s)
    camera(m)
    propeller(m)
    # Check the chosen game envelope.
    verts = [v for part in m.parts.values() for v in part.verts]
    assert abs(max(v[2] for v in verts)-min(v[2] for v in verts)-.94)<.001
    assert abs(max(v[0] for v in verts)-min(v[0] for v in verts)-1.74)<.001
    return m


def master():
    shaheen().build(dust=0.,service=0.)
