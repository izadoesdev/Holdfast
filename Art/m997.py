"""M997A3 HMMWV, enclosed four-litter ambulance.

AM General's shipping envelope, running gear, load height and tan exterior
https://amgeneral.com/wp-content/uploads/2019/12/M997A3-Ambulance.pdf
Assembly line, front quarter, over-cab air equipment and side cut-outs
https://www.defensedaily.com/wp-content/uploads/2015/09/M997A3-Ambulance-Chassis-Vehicle-1024x680.jpg
https://api.army.mil/e2/c/images/2017/07/28/487112/size0.jpg
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2308/7966842/500w_q95.jpg
https://www.fotoref.com/products/modern-us-army-ambulance-vehicle
Army TB 43-0209, figure 39 for the roof plan of the base M997. Roof
hardware placement on the A3 is estimated from the elevated photographs.
https://radionerds.com/images/6/6b/TB_43-0209.pdf#page=57
Rear sill, twin hinges, upper rails and centre step on the full-height body
https://cdn11.bigcommerce.com/s-yzfmq32nb8/images/stencil/500x500/products/6508/14942/IMG_6983__81791.1567096253.jpg?c=2
"""
from math import cos, sin, pi, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs

# Field coordinates, metres. Axle spacing and gauge use the inch figures.
TRACK = 71.6*.0254/2
RADIUS = 37*.0254/2
AXLES = (-1.815, -1.815+130*.0254)
DECK = 36.8*.0254
PEAK = 2.616
TAIL = 2.517
STRETCHERS = (.0, .665)


def side_plate(p,x,w,profile,tile):
    """Extrude a side elevation in (z, y)."""
    area = sum(z*h-y*d for (z,y),(d,h) in zip(profile,profile[1:]+profile[:1]))
    ring = profile if area>0 else profile[::-1]
    p.sweep([[(a,y,z) for z,y in ring] for a in (x-w/2,x+w/2)],tile)


def tyre(w,s):
    """Split rim, exposed hub drive, and alternating 37-inch off-road tread."""
    axis = Vector((s,0,0))
    def at(u,y=0,z=0):
        return w.pivot+Vector((s*u,y,s*z))
    w.lathe(at(-.15875),at(.15875),
            [(0,.224),(.022,.352),(.094,.408),(.174,.449),(.826,.449),
             (.906,.408),(.978,.352),(1,.266),(.98,.221)],"rubber",44)
    for i in range(32):
        for half in SIDES:
            angle = (i+.21*half)*tau/32
            for a,b,skew in ((.002,.068,.025),(.074,.141,-.015)):
                def tooth(u,t,r):
                    theta = angle+(t+skew*(u-a)/(b-a))/RADIUS
                    r -= max(0,u-.105)*.89
                    return at(half*u,r*cos(theta),r*sin(theta))
                edge = [(a,-.022),(a+.01,-.032),(b,-.032),(b,.027),(b-.014,.033),(a,.026)]
                w.sweep([[tooth(u,t,r) for u,t in edge[::half]] for r in (.432,RADIUS)],"rubber")
    for r,u in ((.365,.152),(.287,.159),(.245,.159)):
        w.ring(at(u),r,.004,"rubber",rotation(z=90),40)
    w.lathe(at(-.145),at(.161),[(0,.208),(.925,.216),(.976,.232),(1,.228),
            (1,.193),(.926,.188),(.814,.15),(.902,.097)],"hub",40)
    w.pipe(at(.123),at(.174),.093,"axle",tip=.08,n=20)
    w.pipe(at(.17),at(.181),.057,"hub",n=18)
    for count,r,u,d in ((12,.209,.161,.009),(8,.12,.124,.014),(6,.069,.174,.008)):
        for a,b in circle(count,pi/count):
            w.stud(at(u,r*a,r*b),axis,d,"steel" if count==8 else "axle")
    for a,b in circle(8):
        w.pipe(at(.112,a*.159,b*.159),at(.123,a*.159,b*.159),.023,"ink",n=9)
    w.tube([at(.181),at(.188,.038,.006),at(.154,.127,.032),at(.166,.196,.035)],.008,"trim",7)
    w.stud(at(.161,.198,.035),axis,.012,"alloy")


def drive(m):
    p = m.body
    d = m.parts["Detail"]
    p.hull([(.4572,.802,4.184,.062,0,-.071),(.644,.907,4.451,.131,0,-.085),
            (.824,.916,4.49,.129,0,-.082)],"axle")
    for s,tag in zip(SIDES,"LR"):
        x = s*TRACK
        key = f"Wheel{int(s>0)}"
        tyre(m.joint(key+"0",(x,RADIUS,AXLES[0])),s)
        m.copies.append((key+"1",key+"0",(x,RADIUS,AXLES[1]),0))
        for i,z in enumerate(AXLES):
            # Keep the inner liners behind the swept envelope of the front tyres.
            side_plate(d,s*(.441 if i==0 else .645),.035,
                       [(z-.542,.777),(z-.463,.601),(z+.447,.601),(z+.549,.788),
                        (z+.549,1.152),(z-.542,1.152)],"trim")
            d.pipe((s*.347,.549,z),(s*.817,RADIUS,z),.049,"alloy",n=12)
            for h in (.427,.706):
                for a in SIDES:
                    d.bar((s*.358,h+.066,z+a*.181),(s*.766,h,z),.061,.066,"axle",.011)
            d.pipe((s*.601,.462,z),(s*.481,.978,z),.037,"steel",n=10)
            d.tube([(s*(.591-.104*j/82+.077*cos(j*.48)),.494+.425*j/82,z+.077*sin(j*.48))
                    for j in range(83)],.015,"axle")
        d.rounded((x,.621,2.081),(.36,.662,.029),"rubber",.009,rotation(x=-5))
        d.block((x,.934,2.064),(.369,.057,.032),"armor",.006)
        studs(d,(s*.75,.934,2.081),(s*1.069,.934,2.081),4,.01)
        m.hit("Track"+tag,(x,RADIUS,sum(AXLES)/2),(.3175,2*RADIUS,AXLES[1]-AXLES[0]+2*RADIUS))


def front(m):
    p = m.body
    d = m.parts["Detail"]
    p.rounded((0,.805,-2.496),(1.126,.196,.258),"axle",.017)
    for x in (-.211,0,.211):
        d.pipe((x,.802,-2.618),(x,.802,-2.631),.06,"trim",cap="night",n=18)
    p.rounded((0,.978,-1.899),(.721,.513,1.238),"armor",.037)
    def station(z,w,h):
        return [(x,y,z) for x,y in ((-w,1.129),(-w,h-.06),(-w+.06,h),
                                     (w-.06,h),(w,h-.06),(w,1.129))]
    p.sweep([station(-2.483,.606,1.286),station(-2.281,.645,1.36),
             station(-1.284,.682,1.445),station(-1.092,.711,1.425)],"hull")
    p.rounded((0,1.074,-2.458),(1.202,.39,.123),"panel",.03)
    for i in range(-3,4):
        x = i*.106
        d.rounded((x,1.079,-2.517),(.072,.253,.023),"ink",.007)
        for y in (.953,1.205):
            d.pipe((x,y,-2.512),(x,y,-2.529),.036,"ink",n=16)
        for j in range(10):
            d.block((x,.959+.026*j,-2.53),(.072,.009,.009),"trim",.002)
    # Recessed upper cooling grille follows the slope of the bonnet.
    rake = rotation(x=-4.874)
    def top(x,z,rise=0):
        return (x,1.36+(z+2.281)*.08525+rise,z)
    d.rounded(top(0,-1.891),(.774,.029,.763),"panel",.011,rake)
    d.rounded(top(0,-1.891,.014),(.71,.012,.712),"ink",.005,rake)
    for j in range(13):
        d.block(top(0,-2.224+j*.055,.027),(.719,.015,.039),"armor",.005,rotation(x=-17))
    for x in (-.178,.178):
        d.block(top(x,-1.889,.039),(.011,.009,.701),"panel",.003,rake)
    for s in SIDES:
        x = s*.481
        d.lathe((x,1.077,-2.495),(x,1.077,-2.545),[(0,.118),(.73,.112),
                (1,.097),(.91,.088)],"trim",28,top="lamp")
        d.ring((x,1.077,-2.543),.092,.007,"silver",rotation(x=90),24)
        for i in range(-4,5):
            h = (.086**2-(i*.018)**2)**.5
            d.block((x+i*.018,1.077,-2.543),(.004,h*2,.004),"silver")
        for a,b in circle(4,pi/4):
            d.stud((x+.114*a,1.077+.114*b,-2.527),(0,0,-1),.01,"steel")
        d.rounded((s*.416,.803,-2.619),(.133,.158,.028),"hub",.009)
        d.ring((s*.416,.732,-2.623),.058,.014,"alloy",rotation(x=90),16)
        studs(d,(s*.342,.843,-2.635),(s*.49,.843,-2.635),2,.014,"steel",(0,0,-1))
        d.block(top(s*.469,-1.617,.008),(.09,.022,.209),"armor",.008,rake)
        d.handle(top(s*.469,-1.617,.01),.132,.086,.016,"panel",rotation(y=90))
        for z in (-1.708,-1.522):
            d.stud(top(s*.47,z,.02),r=.012)
        d.tube([top(s*x,z,-.002) for x,z in ((.522,-2.282),(.572,-2.184),
                (.611,-1.574),(.602,-1.309))],.011,"panel")
        side_plate(p,s*.828,.536,[(-2.458,.982),(-2.262,.977),(-2.207,1.068),
                   (-2.122,1.122),(-1.977,1.154),(-1.607,1.165),(-1.493,1.152),
                   (-1.373,1.066),(-1.133,.581),(-1.003,.586),(-1.059,1.36),
                   (-1.312,1.391),(-2.093,1.302),(-2.315,1.262),(-2.456,1.206)],"hull")
        d.tube([(s*1.094,y,z) for z,y in ((-2.441,.998),(-2.268,.994),(-2.204,1.091),
                (-2.102,1.141),(-1.983,1.169),(-1.619,1.183),(-1.49,1.17),(-1.386,1.097))],
                .013,"panel")
        # Front composite marker and side blackout light, in their raised castings.
        d.pipe((s*.948,1.135,-2.373),(s*.948,1.135,-2.464),.091,"armor",n=20)
        d.pipe((s*.948,1.135,-2.461),(s*.948,1.135,-2.477),.069,"amber",n=20)
        d.block((s*.948,1.102,-2.479),(.104,.029,.012),"grip",.005)
        d.rounded((s*1.097,1.163,-2.306),(.024,.077,.157),"armor",.009)
        d.rounded((s*1.112,1.163,-2.306),(.012,.036,.095),"amber",.005)
        # Hood clamp and battery access panel on the scuttle.
        d.bar((s*1.097,1.362,-1.53),(s*1.097,1.109,-1.371),.029,.064,"trim",.008)
        for y,z in ((1.337,-1.515),(1.137,-1.388)):
            d.rounded((s*1.108,y,z),(.038,.085,.081),"armor",.008,rotation(x=-30))
            d.stud((s*1.127,y,z),(s,0,0),.011,"steel")
        d.rounded((s*1.099,1.035,-1.205),(.023,.16,.207),"panel",.008,rotation(x=30))
        studs(d,(s*1.096,.609,-1.114),(s*1.096,1.088,-1.357),7,.011,"armor",(s,0,0))
    m.hit("Engine",(0,1.005,-1.837),(1.326,.768,1.437))


def cab(m):
    p = m.body
    d = m.parts["Detail"]
    p.rounded((0,.642,-.302),(2.058,.204,1.604),"armor",.029)
    p.rounded((0,1.01,-1.071),(2.013,.528,.208),"hull",.016)
    side_plate(p,0,1.936,[(-1.249,1.228),(-.942,1.228),(-.942,2.088),(-1.08,2.088)],"hull")
    p.rounded((0,2.006,-.551),(2.041,.121,1.092),"hull",.019)
    p.rounded((0,1.406,-.015),(2.072,1.403,.144),"armor",.019)
    d.rounded((0,1.229,-.884),(1.803,.258,.212),"grip",.025)
    d.rounded((0,.879,-.502),(.555,.294,.917),"armor",.045)
    d.rounded((0,1.031,-.563),(.498,.027,.689),"web",.01)
    d.bar((.16,.986,-.666),(.184,1.164,-.592),.026,.027,"axle",.004)
    d.rounded((.184,1.165,-.592),(.049,.04,.067),"ink",.016)
    d.pipe((-.589,1.199,-.864),(-.589,1.367,-.669),.03,"axle")
    d.ring((-.589,1.367,-.669),.17,.014,"ink",rotation(x=49),24)
    for a,b in circle(3,pi/2):
        d.bar((-.589,1.367,-.669),(-.589+.171*a,1.367-.129*b,-.669+.112*b),.021,.026,"trim")
    # A thin dark seal and a separate blade leave the split windscreen legible.
    d.block((0,1.68,-1.243),(.032,.548,.027),"panel",.007,rotation(x=11))
    for s,tag in zip(SIDES,"LR"):
        x = s*.464
        p.rounded((x,1.677,-1.197),(.921,.558,.073),"armor",.013,rotation(x=11))
        d.rounded((x,1.679,-1.218),(.89,.516,.055),"trim",.012,rotation(x=11))
        p.rounded((x,1.679,-1.225),(.858,.488,.049),"glass",.011,rotation(x=11))
        d.pipe((x-.069,1.953,-1.095),(x-.069,1.953,-1.231),.026,"trim")
        d.tube([(x-.069,1.953,-1.23),(x-.031,1.905,-1.242),(x+.063,1.626,-1.308)],.01,"axle")
        d.bar((x-.017,1.814,-1.255),(x+.142,1.473,-1.32),.018,.016,"ink")
        d.rounded((s*.588,.809,-.393),(.429,.139,.388),"trim",.033)
        d.rounded((s*.588,.875,-.411),(.45,.097,.438),"web",.038)
        d.rounded((s*.588,1.172,-.164),(.456,.572,.108),"web",.039,rotation(x=5))
        d.rounded((s*.588,1.51,-.14),(.284,.168,.117),"web",.042)
        d.tube([(s*.81,.843,-.303),(s*.738,.928,-.239),(s*.468,1.392,-.23),
                (s*.438,1.483,-.157)],.018,"trim")
        p.rounded((s*.999,1.354,-.971),(.093,1.262,.124),"hull",.009)
        d.rounded((s*1.01,1.343,-.07),(.087,1.211,.057),"hull",.008)
        p.rounded((s*.994,1.973,-.498),(.094,.108,.858),"hull",.008)
        d.rounded((s*1.019,.749,-.494),(.083,.048,.826),"grip",.009)
        door = m.joint("CabDoor"+tag,(s*1.065,1.335,-.906))
        door.rounded((s*1.008,1.335,-.494),(.083,1.152,.782),"hull",.017)
        door.rounded((s*1.049,1.643,-.493),(.022,.446,.666),"armor",.008)
        door.rounded((s*1.061,1.641,-.493),(.024,.382,.613),"glass",.009)
        door.rounded((s*.965,1.641,-.493),(.015,.38,.611),"glass",.006)
        # Pressed X and the raised vertical return on the stock hard door.
        for x,start,end in ((1.047,-.826,-.163),(1.043,-.163,-.826)):
            door.bar((s*x,.835,start),(s*x,1.367,end),.027,.049,"panel",.008)
        door.tube([(s*1.049,y,z) for z,y in ((-.846,1.386),(-.136,1.386),(-.136,.81),
                   (-.813,.81),(-.846,.842),(-.846,1.386))],.012,"panel")
        for y in (.924,1.365):
            d.block((s*1.049,y,-.954),(.044,.075,.103),"armor",.006)
            door.rounded((s*1.066,y,-.848),(.033,.073,.131),"panel",.008)
            door.pipe((s*1.065,y-.068,-.906),(s*1.065,y+.068,-.906),.019,"armor")
            for z in (-.81,-.854):
                door.stud((s*1.081,y,z),(s,0,0),.009,"weld")
        door.block((s*1.052,1.189,-.151),(.022,.158,.085),"panel",.006)
        door.tube([(s*1.06,1.244,-.149),(s*1.091,1.239,-.149),(s*1.091,1.161,-.149),
                   (s*1.091,1.161,-.222)],.012,"armor")
        door.bar((s*.953,1.291,-.255),(s*.953,1.291,-.495),.053,.045,"trim",.008)
        # The mirror brackets stay on the A-pillar when the door swings out.
        for y in (1.523,1.873):
            d.pipe((s*.999,y,-1.032),(s*1.237,y,-1.081),.013,"trim")
            d.rounded((s*1.041,y,-1.015),(.038,.062,.088),"armor",.006)
        d.pipe((s*1.235,1.501,-1.081),(s*1.235,1.901,-1.081),.013,"alloy")
        d.rounded((s*1.231,1.703,-1.083),(.177,.327,.072),"ink",.024,rotation(y=s*18))
        d.rounded((s*1.242,1.703,-1.049),(.149,.296,.014),"optic",.005,rotation(y=s*18))
        studs(d,(s*1.027,.604,-.994),(s*1.027,.604,-.014),9,.012,"armor",(s,0,0))
        m.drains.extend([(s*1.051,1.14,-.152,.147),(s*1.036,.742,-.833,.127)])
        m.joint("Seat"+("Driver" if s<0 else "CabR"),(s*.589,.924,-.386))
    p.pipe((.887,1.298,-1.365),(.887,2.007,-1.365),.074,"hull",n=20)
    d.pipe((.887,1.349,-1.365),(.887,1.449,-1.365),.085,"ink",n=18)
    for h in (1.372,1.425):
        d.pipe((.887,h,-1.365),(.887,h+.012,-1.365),.089,"steel",n=18)
    d.lathe((.887,1.931,-1.365),(.887,2.051,-1.365),
            [(0,.077),(.4,.12),(.59,.12),(.8,.137),(1,.127)],"panel",24)


def shelter(m):
    p = m.body
    d = m.parts["Detail"]
    # Keep the centre aisle open down to the actual 36.8-inch load floor.
    p.rounded((0,DECK-.074,1.234),(1.267,.148,2.492),"armor",.017)
    p.rounded((0,2.12,.016),(2.047,.445,.087),"hull",.009)
    for s in SIDES:
        p.rounded((s*.862,1.121,1.263),(.441,.049,2.426),"armor",.009)
        side_plate(p,s*1.022,.146,[(.012,.653),(.544,.687),(.825,1.038),
                  (.889,1.111),(.994,1.127),(1.92,1.132),(2.012,1.084),
                  (2.109,.877),(2.289,.877),(2.47,1.117),(2.47,2.201),(.012,2.201)],"hull")
        side_plate(p,s*.852,.406,[(.019,.611),(.642,.702),(.902,1.1),(.874,1.129),(.019,1.129)],"armor")
        side_plate(p,s*.862,.435,[(2.091,1.126),(2.114,.664),(2.474,.735),(2.474,1.133)],"armor")
        p.rounded((s*.862,.772,2.455),(.446,.32,.092),"hull",.012)
        # A pressed wheel box lip and the exposed loom that bends up behind
        # the cab, independently of the marker-light recess in the skirt.
        d.rounded((s*1.096,1.205,1.489),(.018,.138,1.04),"panel",.007)
        studs(d,(s*1.105,1.224,.964),(s*1.105,1.224,2.006),7,.008,"armor",(s,0,0))
        d.tube([(s*1.106,y,z) for z,y in ((.055,1.047),(.055,.833),(.068,.795),(.097,.777),
                (.452,.777),(.5,.787),(.547,.827),(.788,1.304),(2.17,1.304),
                (2.196,1.274),(2.196,.986))],.011,"trim")
        for z,y in ((.153,.78),(.423,.78),(.991,1.304),(1.849,1.304)):
            d.block((s*1.108,y,z),(.028,.057,.024),"armor",.004)
            d.stud((s*1.122,y+.02,z),(s,0,0),.006,"steel")
        d.rounded((s*1.099,.963,2.192),(.027,.088,.128),"armor",.008)
        d.rounded((s*1.115,.963,2.192),(.013,.039,.088),"red",.004)
        d.pipe((s*1.083,1.218,2.32),(s*1.109,1.218,2.32),.041,"weld",cap="red",n=18)
        d.aid((s*1.095,1.794,.544),(s,0,0),.9,.933)
        d.block((s*1.095,1.317,.389),(.016,.017,.737),"weld",.003)
        for z in (.032,2.427):
            d.block((s*1.096,1.802,z),(.017,1.018,.046),"panel",.004)
            studs(d,(s*1.104,1.307,z),(s*1.104,2.311,z),8,.011,"armor",(s,0,0))
        for y in (1.462,2.186):
            d.stud((s*1.094,y,2.231),(s,0,0),.018,"grip")
            m.drains.append((s*1.095,y,2.231,.207))
    d.pipe((1.087,1.111,.719),(1.103,1.111,.719),.102,"grip",n=20)
    d.pipe((1.104,1.111,.719),(1.131,1.111,.719),.067,"panel",n=18)
    d.bar((1.135,1.083,.682),(1.135,1.139,.756),.02,.024,"armor")
    d.tube([(.278,.574,1.91),(.315,.557,2.154),(.571,.542,2.197),(.971,.521,2.197)],.04,"alloy",10)
    d.pipe((.964,.521,2.197),(.982,.521,2.197),.038,"steel",cap="night",n=16)
    # Air handling unit projects over the cab. The upper shoulders taper
    # inward as one continuous outline from the brow to the rear doors.
    p.rounded((0,2.19,-.62),(2.196,.328,1.342),"hull",.022)
    p.hull([(2.344,2.197,3.789,.04,0,.593),(2.547,1.955,3.742,.044,0,.597),
            (PEAK,1.745,3.707,.039,0,.604)],"panel")
    side_plate(p,.65,.598,[(-1.535,2.083),(-1.276,2.083),(-1.276,2.34),(-1.376,2.34),
               (-1.442,2.325),(-1.496,2.284),(-1.527,2.23)],"panel")
    d.block((.651,2.083,-1.405),(.535,.019,.197),"ink",.006)
    for i in range(14):
        d.block((.401+i*.038,2.072,-1.404),(.009,.021,.205),"armor",.004)
    d.aid((0,2.19,-1.291),(0,0,-1),.264)
    # One low roof seam, fastened perimeter, tie-down loops and a central
    # ambulance emblem leave the broad pitched shoulders uninterrupted.
    d.rounded((0,PEAK,.731),(1.506,.013,2.987),"hull",.005)
    d.aid((0,PEAK+.006,.759),(0,1,0),1.229)
    for s in SIDES:
        p.rounded((s*1.016,2.264,1.244),(.15,.196,2.461),"hull",.011)
        d.tube([(s*.871,2.609,z) for z in (-1.193,2.393)],.011,"weld")
        studs(d,(s*.729,PEAK+.006,-.728),(s*.729,PEAK+.006,2.201),13,.009,"armor",(0,1,0))
        for z in (-.984,2.287):
            d.block((s*.998,2.509,z),(.119,.037,.068),"armor",.009,rotation(z=-s*57))
            d.handle((s*.998,2.511,z),.106,.047,.011,"hull",rotation(z=-s*57))
        for z in (-1.103,-.042):
            d.block((s*1.098,2.184,z),(.013,.29,.023),"weld",.003)
        d.rounded((s*1.091,2.186,-.663),(.034,.256,.765),"armor",.008)
        d.block((s*1.109,2.185,-.663),(.014,.211,.707),"ink",.005)
        for j in range(10):
            d.block((s*1.117,2.09+j*.021,-.663),(.018,.009,.708),"grip",.002,rotation(z=s*29))
        for j in range(19):
            d.block((s*1.129,2.185,-1.005+j*.038),(.005,.219,.004),"armor")
        for h in (2.071,2.301):
            studs(d,(s*1.109,h,-1.033),(s*1.109,h,-.296),7,.008,"steel",(s,0,0))
        # Paired clear beacon lenses sit above the vent, clear of the lower intake.
        d.rounded((s*.87,2.409,-1.283),(.162,.091,.051),"grip",.013)
        d.rounded((s*.87,2.409,-1.311),(.129,.067,.028),"lamp",.011)
    m.hit("Hull",(0,1.56,.694),(2.178,2.09,3.618))
    m.joint("RoofLight",(.87,2.409,-1.326))


def treatment(m):
    p = m.parts["Detail"]
    p.rounded((0,1.057,.211),(.384,.238,.267),"armor",.018)
    p.rounded((0,1.215,.264),(.432,.107,.345),"web",.028)
    p.rounded((0,1.505,.094),(.418,.461,.076),"web",.023)
    m.joint("SeatMedic",(0,1.269,.268))
    for s in SIDES:
        p.block((s*.602,1.555,.107),(.55,.522,.127),"panel",.015)
        for j in range(3):
            p.rounded((s*.603,1.398+j*.16,.178),(.505,.145,.031),"weld",.008)
            p.handle((s*.603,1.398+j*.16,.193),.133,.042,.009,"steel",rotation(x=90))
        p.rounded((s*.188,2.331,1.484),(.139,.033,1.226),"trim",.012)
        p.rounded((s*.188,2.31,1.484),(.104,.012,1.166),"lamp",.005)
        p.block((s*.287,DECK+.006,1.447),(.024,.012,1.964),"alloy")
        for z in (.414,2.249):
            p.pipe((s*.336,DECK,z),(s*.336,2.354,z),.016,"steel")
            for h in STRETCHERS:
                p.pipe((s*.335,1.123+h,z),(s*.938,1.123+h,z),.021,"alloy")
                p.block((s*.336,1.123+h,z),(.071,.064,.083),"trim",.011)
                p.stud((s*.336,1.124+h,z+.042),(0,0,1),.017,"silver")
        for j in range(6):
            p.block((s*.168,DECK+.004,.817+j*.284),(.173,.009,.048),"grip",.004)
    # A pair of guide rails and grip sleeves for each of the four litters.
    for i,h in enumerate(STRETCHERS):
        for j,s in enumerate(SIDES):
            y = 1.179+h
            x = s*.628
            m.joint("SeatPassenger"+str(i*2+j),(x,y,1.327))
            p.rounded((x,y-.017,1.327),(.552,.034,1.962),"web",.014)
            for u in (-.282,.282):
                p.pipe((x+u,y-.017,.216),(x+u,y-.017,2.421),.02,"silver")
                for z in (.258,2.389):
                    p.pipe((x+u,y-.017,z-.055),(x+u,y-.017,z+.055),.023,"trim")
            for z in (.734,1.736):
                p.block((x,y+.006,z),(.595,.012,.057),"trim",.005)
                p.block((x-s*.081,y+.011,z),(.06,.018,.076),"alloy",.005)


def rear(m):
    p = m.body
    r = m.parts["Detail"]
    # The inset surround follows both clipped corners and leaves the entire
    # rear opening clear when the doors rotate past ninety degrees.
    p.rounded((0,2.339,2.432),(1.964,.039,.109),"armor",.007)
    p.rounded((0,.761,2.395),(1.341,.34,.178),"hull",.015)
    r.rounded((0,.931,2.452),(1.854,.026,.097),"alloy",.008)
    for s,tag in zip(SIDES,"LR"):
        surround = [(.825,2.321),(.941,2.101),(.941,DECK),(.984,DECK),(.984,2.35),(.825,2.35)]
        r.sweep([[(s*x,y,z) for x,y in surround[::-s]] for z in (2.409,2.473)],"armor")
        r.tube([(s*x,y,2.473) for x,y in ((.01,2.31),(.837,2.31),(.936,2.124),(.936,.949))],
               .012,"trim")
        d = m.joint("Door"+tag,(s*.963,1.72,TAIL))
        outline = [(.008,DECK+.023),(.008,2.315),(.85,2.315),(.935,2.139),(.935,DECK+.023)]
        d.sweep([[(s*x,y,z) for x,y in outline[::s]] for z in (2.475,2.543)],"hull")
        d.rounded((s*.462,1.621,2.474),(.793,1.213,.02),"armor",.008)
        d.tube([(s*x,y,2.543) for x,y in ((.034,.99),(.91,.99),(.91,2.13),(.825,2.285),
                (.034,2.285),(.034,.99))],.009,"panel")
        d.rounded((s*.472,1.273,2.544),(.633,.019,.016),"weld",.006)
        studs(d,(s*.101,1.039,2.543),(s*.867,1.039,2.543),7,.008,"armor")
        for y in (1.14,1.957):
            r.rounded((s*1.015,y,2.481),(.118,.111,.056),"armor",.008)
            d.rounded((s*.878,y,2.553),(.188,.082,.038),"panel",.007)
            d.pipe((s*.963,y-.072,TAIL),(s*.963,y+.072,TAIL),.031,"weld",n=14)
            d.pipe((s*.963,y-.04,TAIL),(s*.963,y+.04,TAIL),.035,"armor",n=14)
            for x in (.817,.891):
                d.stud((s*x,y,2.572),(0,0,1),.012,"steel")
            r.stud((s*1.039,y,2.509),(0,0,1),.013,"steel")
        d.handle((s*.214,1.463,2.47),.143,.057,.014,"trim",rotation(x=-90))
        d.block((s*.094,1.392,2.551),(.086,.162,.026),"armor",.006)
        d.pipe((s*.094,1.405,2.558),(s*.094,1.405,2.604),.023,"alloy")
        d.bar((s*.094,1.405,2.601),(s*.237,1.37,2.601),.027,.023,"trim",.006)
        # Rear combination lamps sit below the sill rather than on a door.
        r.rounded((s*.853,.765,2.502),(.197,.295,.042),"axle",.017,cut=.061)
        for y,tile in ((.836,"red"),(.69,"lamp")):
            r.pipe((s*.853,y,2.518),(s*.853,y,2.54),.061,"trim",n=18)
            r.pipe((s*.853,y,2.537),(s*.853,y,2.552),.047,tile,n=18)
        r.rounded((s*.853,.763,2.526),(.112,.032,.019),"grip",.005)
        for x in (.77,.936):
            studs(r,(s*x,.651,2.523),(s*x,.874,2.523),3,.008,"steel")
        r.rounded((s*.486,.762,2.489),(.278,.233,.021),"armor",.008)
        r.rounded((s*.486,.762,2.501),(.255,.205,.018),"panel",.007)
        r.block((s*.486,.829,2.517),(.051,.055,.018),"grip",.004)
        r.block((s*.522,.55,2.457),(.107,.12,.19),"axle",.014)
        r.ring((s*.522,.501,2.551),.057,.015,"steel",rotation(x=90),18)
    # The door marking must stay on the leaf as it swings away from its mate.
    m.parts["DoorL"].aid((-.473,1.844,2.543),(0,0,1),.711)
    d = m.parts["DoorR"]
    d.pipe((.082,1.014,2.569),(.082,2.27,2.569),.012,"alloy")
    for y in (1.097,1.688,2.207):
        d.rounded((.082,y,2.56),(.082,.043,.059),"armor",.006)
    # The hinged tread stows vertically under the sill. At -90 degrees all
    # tread ribs remain below the door bottoms and the usable run is 35 cm.
    step = m.joint("Step_Detail",(0,.896,2.526))
    step.rounded((0,.709,2.54),(.623,.348,.061),"armor",.011)
    for i in range(7):
        step.block((0,.561+.05*i,2.572),(.538,.015,.012),"grip",.004)
    for s in SIDES:
        step.block((s*.261,.709,2.501),(.053,.342,.033),"weld",.007)
        step.pipe((s*.191,.896,2.526),(s*.329,.896,2.526),.029,"alloy",n=16)
        r.block((s*.335,.894,2.498),(.036,.077,.081),"armor",.007)
    m.joint("TailLight",(.853,.836,2.553))
    m.joint("LoadingLight",(.853,.69,2.553))


def m997():
    m = Assembly("Ambulance",dict(hull="b49c73",armor="9b845f",panel="baa47b",
                 axle="302e27",hub="2e302a",grip="72674f",weld="94825f",web="756c4f"),
                 screen=(.899,1.432,1.918))
    m.joint("Detail")
    drive(m)
    front(m)
    cab(m)
    shelter(m)
    treatment(m)
    rear(m)
    for key in ("Wheel00","Wheel10"):
        wheel = m.parts[key]
        assert abs(max((Vector(v)-wheel.pivot).yz.length for v in wheel.verts)-RADIUS)<.001
    breach(m,(.13,1.403,-1.719),.312)
    debris(m,1.054,2.25)
    return m


def master():
    wear = [((s*1.065,.178,1.195),(8,7,9)) for s in SIDES]
    wear += [((s*.459,1.619,1.464),(9,6,9)) for s in SIDES]
    wear += [((0,-2.564,.784),(3,12,4)),((0,-2.597,1.39),(4,9,7))]
    m997().build(dust=.33,service=.8,wear=wear,fuel=[(1.116,-.719,1.102)],
                 exhaust=((.967,-2.204,.553),(4.1,3.8,5.3)))
