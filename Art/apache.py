"""U.S. Army AH-64E Guardian, radar fitted. Metres, Y up, nose along -Z.

Dimensions from MOD Form 701 (AH-64E), drawing on sheet 1 verso, and
US Army FM 3-04, table 5-1. Use the E drawing's 49 ft disk. Other stations,
panels, wear and crew poses are estimates from the following views.
https://assets.publishing.service.gov.uk/media/699dbf47c497bac082bc75a3/701_AH-64E__Army_.pdf#page=2
https://rdl.train.army.mil/catalog-ws/view/100.ATSC/6896A0EF-5829-402C-A74D-4A2077812A09-1438345011901/fm3_04.pdf#page=123
https://doc8643.com/static/img/aircraft/3D/H64.jpg (earlier outline only)
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2504/8989857/1000w_q95.jpg (front)
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2210/7484135/1000w_q95.jpg (markings)
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2211/7505351/1000w_q95.jpg (parked)
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2409/8645703/1000w_q95.jpg (quarter)
https://www.anvilofwar.com/aviation/imgs/1300/ah64/rear-view-apache-helicopter.jpg (rear)
https://www.mjaviation.co.uk/images/LowflyGallery/2012/MJA_7630.jpg (cockpit family)
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2406/8451367/1000w_q95.jpg (underside)
"""
from math import copysign, hypot, sqrt

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation, stencil
from apacherig import INCH, TAIL, SHIFT, NOSE, gun, nose, gear, rotors, stores
from mesh import octagon

LENGTH = 596*INCH
SPAN = 196*INCH
STAB = 134*INCH
END = NOSE+LENGTH


def shell(p, sections, tile, power=.67, sides=None):
    """Rounded rectangle bulkheads, from the nose aft. Sharp edges at access breaks."""
    def curve(t):
        return copysign(abs(t)**power,t)

    loops = [[Vector((x+w*curve(a),(top+bottom-(top-bottom)*curve(b))*.5,z))
              for a,b in circle(24)] for z,x,w,bottom,top in sections]
    first = len(p.faces)
    p.sweep(loops,tile,side=sides)
    p.smooth.extend(range(first+1,len(p.faces)-1))
    return loops


def seam(p,loop,r=.005):
    p.tube(loop+loop[:1],r,"join",5)


def fuselage(m):
    p,d = m.body,m.parts["Detail"]
    # Carry the keel under the open tandem tub. The rear gearbox fairing
    # narrows first at the shoulder, then underneath the exhausts.
    shell(p,[
        (-4.58,0,.26,1.29,1.82),(-4.28,0,.39,1.11,1.95),(-3.78,0,.48,1.01,1.98),
        (-3.58,0,.50,.97,1.49),(-2.95,0,.53,.91,1.31),(-1.66,0,.55,.84,1.32),
        (-.85,0,.559,.79,1.41),(-.64,0,.585,.77,2.72),(-.42,0,.615,.75,2.867),
        (.36,0,.635,.71,2.84),(1.35,0,.62,.64,2.59),(2.25,0,.56,.566,2.07),
        (2.86,0,.528,.535,1.744),(3.56,0,.455,.46,1.53),(3.91,0,.416,.46,1.42)
    ],"hull",.56)
    # Front decking and shaped side sills under the windows.
    shell(p,[(-4.6,0,.312,1.51,1.93),(-4.4,0,.398,1.52,2.033),
             (-3.83,0,.47,1.57,2.072),(-3.6,0,.476,1.55,2.025)],"panel")
    for s in SIDES:
        p.sweep([[Vector((s*x,h,z)) for x,h in
                  ((.414,1.24),(.54,1.24),(.532,y-.086),(.49,y),(.414,y))]
                 [::-s] for z,y in ((-3.79,1.978),(-3.15,1.916),(-2.21,1.926),
                                   (-1.11,1.951),(-.68,2.033))],"hull")
        d.tube([(s*.504,1.924,-3.60),(s*.513,1.882,-3.13),
                (s*.518,1.892,-1.48),(s*.522,1.941,-.78)],.011,"seal")
        for z in (-3.36,-1.82,-.91):
            d.pipe((s*.50,1.85,z),(s*.545,1.85,z),.046,"armor",cap="trim")
        # Long faceted extended avionics bays are not symmetrical fore and aft.
        rows = [(-4.35,.59,1.317,1.66),(-4.23,.79,1.18,1.733),(-3.87,.964,1.06,1.758),
                (-3.13,1.0414,.993,1.772),(-2.44,1.0414,.945,1.766),
                (-1.57,1.026,.874,1.706),(-.56,.99,.811,1.629),(.74,.962,.74,1.532),
                (1.39,.928,.709,1.484),(1.85,.817,.697,1.329),(1.923,.711,.753,1.229)]
        bays = [[Vector((s*x,y,z)) for x,y in (
            (.361,t-.076),(.481,t),(.81*w,t+.011),(w-.07,t-.018),(w,t-.105),
            (w,b+.082),(w-.055,b),(.493,b-.008),(.361,b+.09))][::s] for z,w,b,t in rows]
        p.sweep(bays,"hull",side={(i,j):"panel" for i in (2,5,8) for j in range(9)})
        for ring in bays[1:-1]:
            seam(d,ring)
        for a,b in zip(rows[2:-2],rows[3:-1]):
            for j in range(1,7):
                u = j/7
                z,w,base,t = (v+(v2-v)*u for v,v2 in zip(a,b))
                for y in (base+.11,t-.128):
                    d.stud((s*w,y,z),(s,0,0),.007,"armor")
            for y in (a[2]+.171,a[3]-.205):
                d.rounded((s*(a[1]+.006),y,a[0]+.057),(.022,.045,.063),"armor",.005)
                d.stud((s*(a[1]+.018),y,a[0]+.057),(s,0,0),.009,"steel")
            for u in (.21,.79):
                z,w,_,t = (v+(v2-v)*u for v,v2 in zip(a,b))
                d.block((s*(w+.002),t-.139,z),(.012,.052,.107),"armor",.004)
                d.pipe((s*w,t-.107,z-.058),(s*w,t-.107,z+.058),.012,"alloy",cap="steel")
        # Flush step cutouts below the tandem doors and the exterior stirrup.
        for z,w,y in ((-2.769,1.041,1.223),(-1.615,1.027,1.148)):
            d.rounded((s*w,y,z),(.029,.117,.286),"armor",.012,cut=.035)
            d.block((s*(w+.014),y,z),(.009,.076,.237),"night")
            d.block((s*(w+.029),y-.038,z),(.063,.014,.261),"alloy",.005)
        if s>0:
            d.tube([(.981,.929,-1.874),(1.124,.866,-1.859),(1.141,.717,-1.844),
                    (1.141,.717,-1.591),(1.116,.871,-1.577),(.98,.924,-1.568)],.015,"trim",8)
            d.block((1.143,.72,-1.718),(.092,.021,.246),"alloy",.008)
        d.rounded((s*1.037,1.55,-2.811),(.087,.162,.493),"panel",.038)
        d.pipe((s*.924,1.349,-3.819),(s*.984,1.349,-3.819),.068,"trim",cap="night",n=20)
        d.ring((s*.986,1.349,-3.819),.065,.007,"steel",rotation(z=90),20)
        d.rounded((s*.945,1.108,1.106),(.036,.407,.305),"trim",.014)
        for j in range(12):
            d.block((s*.966,.941+.03*j,1.106),(.013,.014,.268),"armor",rot=rotation(z=22*s))
        for z in (-2.66,-1.34):
            d.tube([(s*.511,1.794,z-.18),(s*.653,1.806,z-.15),
                    (s*.668,1.808,z+.14),(s*.511,1.797,z+.18)],.016,"trim",8)
        d.bulb((s*.53,1.906,-3.741),(.104,.077,.127),"armor",16,8)
        d.pipe((s*.532,1.914,-3.817),(s*.54,1.922,-3.881),.056,"steel",cap="optic",n=16)
        d.ring((s*.54,1.922,-3.883),.043,.006,"trim",rotation(x=90),16)
        d.bulb((s*.54,1.922,-3.881),(.022,.022,.009),"amber",12,6)
        # Lower cutters flank the chin turret.
        d.hull([(.731,.026,.051,.006,s*.542,-3.403),(.948,.053,.132,.013,s*.542,-3.279),
                (1.059,.086,.264,.018,s*.542,-3.198)],"trim")
        d.bar((s*.542,1.016,-3.439),(s*.542,.881,-3.334),.022,.034,"alloy")
    # Transmission and spine, with two rails bounding the walkway.
    shell(p,[(-.91,0,.292,2.641,2.87),(-.54,0,.425,2.645,2.972),(.43,0,.449,2.642,3.005),
             (1.47,0,.409,2.39,2.656),(2.4,0,.317,1.88,2.121),(3.31,0,.208,1.437,1.77)],"panel")
    for s in SIDES:
        d.tube([(s*.347,y,z) for y,z in ((2.883,-.61),(2.965,.05),(2.954,.43),
                (2.612,1.46),(2.039,2.4),(1.689,3.08))],.021,"armor",7)
        d.rounded((s*.487,2.839,.254),(.107,.31,.414),"armor",.018)
        for j in range(7):
            d.block((s*.546,2.849,.11+.045*j),(.019,.188,.022),"trim",rot=rotation(x=-12))
        d.pipe((s*.332,2.947,-.446),(s*.332,3.034,-.446),.042,"trim",cap="optic")
        m.drains.append((s*.523,2.741,.392+SHIFT.z,.445))
    # The upper cutter sits on the solid canopy bow, clear of the opening doors.
    d.hull([(2.793,.069,.233,.012,0,-.932),(2.883,.052,.131,.007,0,-.993),
            (3.106,.024,.056,.004,0,-1.117)],"trim")
    d.bar((0,2.841,-1.158),(0,2.978,-1.069),.021,.037,"alloy")
    d.bar((0,2.821,-.801),(0,3.047,-1.075),.028,.021,"armor")
    p.hull([(.343,.644,.77,.097,0,2.347),(.448,.744,1.317,.091,0,2.24),
            (.706,.813,1.624,.128,0,2.193)],"armor")
    for z in (1.27,2.62,4.69,6.15):
        y = .39 if z<3 else .492
        d.hull([(y-.254,.027,.139,.008,0,z+.117),(y+.168,.063,.293,.023,0,z)],"trim")


def nacelle(m,s):
    p,d = m.body,m.parts["Detail"]
    x = s*1.022
    # The rounded intake projects from a squared cowling. The return
    # profile on the lip leaves a deep black annulus around the centrebody.
    rings = shell(p,[(-.903,x,.321,1.995,2.587),(-.843,x,.404,1.896,2.654),
                     (-.749,x,.461,1.821,2.693),(-.531,x,.489,1.788,2.699),
                     (.184,x,.489,1.772,2.677),(.797,x,.478,1.754,2.623),
                     (1.41,x,.454,1.744,2.554),(1.598,x,.431,1.768,2.517)],"hull",.63)
    for ring in rings[2:7]:
        seam(d,ring,.006)
    p.lathe((x,2.348,-.89),(x,2.348,-1.079),
            [(0,.311),(.53,.304),(.876,.283),(1,.245),(.972,.202),(.83,.175),(.39,.15)],
            "armor",32,top="night",side={(j,i):"seal" for j in (4,5) for i in range(32)})
    p.lathe((x,2.348,-1.013),(x,2.348,-1.233),
            [(0,.123),(.55,.145),(.76,.132),(.914,.107),(1,.087)],"panel",28,top="trim")
    d.pipe((x,2.348,-1.23),(x,2.348,-1.241),.067,"seal",cap="night",n=20)
    for i in range(-2,3):
        d.bar((x-.052,2.348+i*.02,-1.242),(x+.052,2.348+i*.02,-1.242),.007,.009,"trim")
    p.tube([(x,2.349,-1.115),(x-s*.216,2.286,-1.099),(s*.551,2.233,-.875)],
           [.092,.116,.139],"armor",14)
    # Carry the shroud up and out from the engine. Roll the lip back down
    # inside the opening so the rear view sees the vanes against a deep duct.
    def port(u,v,h=0):
        return Vector((x+s*.103+u,2.507-.261*s*u-.369*v+h,2.046+v-.161*s*u))

    rim = [[Vector((x+offset*s+u,y,z+v)) for u,v in octagon(w,l,cut)]
           for y,z,offset,w,l,cut in ((1.77,1.672,0,.524,.479,.11),
                                      (1.845,1.732,.03,.763,.636,.143),
                                      (2.045,1.813,.055,.851,.801,.106))]
    rim.extend([[port(u,v,h) for u,v in octagon(w,l,cut)]
                for h,w,l,cut in ((-.046,.89,.708,.086),(0,.904,.722,.084),
                                  (.013,.88,.698,.082),(.008,.806,.618,.076),
                                  (-.036,.791,.604,.074))])
    rim.append([Vector((x+s*.084+u,2.103,1.945+v)) for u,v in octagon(.665,.511,.072)])
    p.sweep(rim,"armor","night",side={(j,i):tile for j,tile in
            ((3,"trim"),(4,"alloy"),(5,"trim"),(6,"seal"),(7,"soot")) for i in range(8)})
    for i in range(-2,3):
        u = i*.131
        d.bar(port(u,-.298,-.094),port(u,.298,-.094),.018,.116,"trim")
    for z in (-.513,.13,.751,1.384):
        w = x+s*(.486 if z<1 else .452)
        for y in (2.192,2.336):
            d.rounded((w,y,z),(.038,.065,.132),"armor",.009)
            d.block((w+s*.021,y,z),(.009,.033,.094),"join")
            d.rounded((w+s*.026,y,z-.011),(.012,.02,.064),"alloy",.005)
            d.pipe((w+s*.031,y-.022,z+.029),(w+s*.031,y+.022,z+.029),.01,"steel")
        m.drains.append((w,2.164,z+SHIFT.z,.196+.113*(z+.513)))
    d.tube([(x+s*.394,2.116,-.661),(x+s*.464,2.081,.431),(x+s*.415,2.042,1.415)],.014,"trim")
    for i in range(7):
        d.block((x+s*.439,2.448,1.068+.047*i),(.028,.13,.022),"join",rot=rotation(x=-16))
    d.rounded((x+s*.523,2.183,1.766),(.095,.144,.189),"trim",.023)
    d.rounded((x+s*.568,2.183,1.766),(.052,.101,.144),"steel",.017)
    d.bulb((x+s*.591,2.183,1.766),(.033,.041,.06),"red" if s<0 else "nav",12,6)
    d.bulb((x+s*.52,2.287,1.769),(.036,.032,.043),"red",12,6)
    d.tube([(x+s*.282,2.562,-.483),(x+s*.311,2.641,-.551),
            (x+s*.712,2.654,-.757),(x+s*.841,2.654,-.843)],.022,"armor",8)
    d.pipe((s*1.733,2.654,-.757),(s*1.805,2.654,-.984),.018,"steel",tip=.009)
    d.ring((s*1.876,2.654,-.843),.051,.008,"trim",rotation(x=90),14)
    if s<0:
        d.hull([(2.564,.092,.201,.029,x,1.053),(2.842,.033,.085,.012,x,1.121)],"armor")
        d.pipe((x,2.839,1.12),(x,3.128,1.142),.01,"seal",tip=.005)


def airman(m,role,seat,*,console=True):
    """Keep each pilot removable independently of his seat and instrument panel."""
    d = m.parts["Detail"]
    m.joint("SeatDriver" if role=="Pilot" else "SeatGunner",seat)

    def at(x,y,z):
        return Vector(seat)+Vector((x,y,z))

    d.rounded(at(0,-.048,0),(.466,.115,.449),"trim",.032)
    d.rounded(at(0,.339,.188),(.449,.793,.093),"seal",.041,rotation(x=8))
    d.rounded(at(0,.693,.218),(.303,.25,.107),"rubber",.039)
    if console:
        d.rounded(at(0,.334,-.578),(.75,.378,.194),"coal",.037,rotation(x=-9))
        d.rounded(at(0,.545,-.591),(.771,.062,.327),"seal",.022)
    flight_suit(m,role,seat)
    for s in SIDES:
        if console:
            d.rounded(at(.171*s,.358,-.466),(.267,.245,.038),"seal",.01,rotation(x=-9))
            d.block(at(.171*s,.362,-.444),(.204,.172,.011),"display",rot=rotation(x=-9))
            for i in range(6):
                d.block(at(s*(.086+.034*i),.247,-.427),(.019,.018,.016),"steel")
            d.rounded(at(.327*s,.099,-.118),(.167,.183,.673),"coal",.014)
            for i in range(4):
                d.stud(at(.327*s,.191,.041-i*.09),r=.017,tile="steel")
        hand = at(*control(s))
        d.pipe(at(.075*s if s>0 else -.249,.027,-.267),hand,.017,"trim")
        d.pipe(hand,hand+Vector((0,.063,0)),.026,"seal",cap="steel")


def control(s):
    return (.095*s,.292,-.284) if s>0 else (-.247,.228,-.229)


def flight_suit(m,role,seat,floor=None):
    p = m.joint(role+"_Detail",seat)

    def at(x,y,z):
        return Vector(seat)+Vector((x,y,z))

    p.hull([(-.017,.36,.29,.086,0,.044),(.198,.328,.251,.076,0,.051),
            (.448,.412,.281,.092,0,.046),(.543,.392,.239,.079,0,.056),
            (.595,.202,.201,.068,0,.047)],"flight",origin=seat)
    p.rounded(at(0,.365,-.068),(.306,.324,.114),"web",.042)
    p.pipe(at(0,.508,.019),at(0,.708,-.01),.081,"scarf",n=12)
    h = m.joint(role+"Head_Detail",at(0,.61,0))
    h.bulb(at(0,.716,-.032),(.098,.123,.102),"skin",16,9)
    h.bulb(at(0,.766,-.017),(.132,.132,.151),"helmet",22,11)
    h.bulb(at(0,.733,-.098),(.129,.071,.083),"optic",22,9)
    h.tube([at(.108,.752,-.112),at(.132,.675,-.101),at(.046,.683,-.17)],.012,"coal")
    h.rounded(at(.041,.688,-.17),(.063,.054,.037),"seal",.013)
    h.tube([at(-.113,.716,.021),at(-.143,.633,-.064),at(-.029,.631,-.135)],.006,"seal")
    h.bulb(at(-.023,.628,-.129),(.025,.017,.022),"coal")
    p.rounded(at(0,.206,-.135),(.09,.062,.024),"steel",.007)
    knee,ankle = (.089,-.31),(-.247,-.533)
    if floor is not None:
        # Cabin crew have a flat deck instead of pedals. Keep both leg
        # lengths and put the ankle vertically under the knee.
        y = floor-seat.y+.063-.010
        bend = y+hypot(ankle[0]-knee[0],ankle[1]-knee[1])
        reach = sqrt((knee[0]-.082)**2+(knee[1]-.062)**2-(bend-.082)**2)
        knee,ankle = (bend,.062-reach),(y,.062-reach)
    for s in SIDES:
        h.bulb(at(.114*s,.725,-.006),(.036,.071,.069),"trim",12,6)
        h.pipe(at(.119*s,.737,-.007),at(.151*s,.737,-.007),.047,"helmet",cap="web",n=16)
        h.tube([at(.121*s,.787,-.029),at(.096*s,.802,-.131),
                at(0,.803,-.168)],.009,"seal",7)
        p.tube([at(.14*s,.524,.13),at(.136*s,.574,-.018),at(.107*s,.488,-.138),
                at(.073*s,.283,-.142),at(.012*s,.214,-.14)],.026,"scarf",7)
        p.rounded(at(.084*s,.367,-.164),(.061,.075,.021),"alloy",.007)
        p.tube([at(.11*s,.082,.062),at(.154*s,*knee),at(.134*s,*ankle)],
               [.092,.082,.056],"flight",10)
        boot = at(.136*s,-.237,-.571) if floor is None else at(.136*s,ankle[0]+.010,ankle[1]-.038)
        p.bulb(boot,(.066,.063,.115),"coal")
        hand = at(*control(s))
        p.tube([at(.175*s,.476,.02),at(.216*s,.394,.012),at(.229*s,.217,-.031),hand],
               [.072,.08,.061,.049],"flight",10)
        p.bulb(hand,(.055,.062,.057),"scarf",12,6)
    return p,h


def canopy(m):
    p,d,glass = m.body,m.parts["Detail"],m.joint("Glass")

    def pane(part,loop,normal,tile="glass",depth=.009):
        loop = list(map(Vector,loop))
        axis = Vector(normal).normalized()
        if (loop[1]-loop[0]).cross(loop[2]-loop[0]).dot(axis)<0:
            loop.reverse()
        part.sweep([loop,[v-axis*depth for v in loop]],tile)

    # Four overhead frames, measured at the upper corners of the two
    # windscreens. Each starboard door carries its own moving pane.
    roof = ((.422,2.048,-3.71),(.385,2.433,-3.266),(.353,2.729,-2.124),
            (.298,2.839,-1.19),(.313,2.82,-.752))
    for a,b in zip(roof,roof[1:]):
        w,y,z = a
        w1,y1,z1 = b
        loop = [(-w,y,z),(w,y,z),(w1,y1,z1),(-w1,y1,z1)]
        if a==roof[-2]:
            pane(p,loop,(0,1,0),"armor",.045)
        else:
            pane(glass,loop,(0,z1-z,y-y1))
        p.pipe((-w,y,z),(w,y,z),.037,"hull",n=10)
        for i in range(-5,6):
            d.stud((w*i/6,y+.029,z-.006),r=.006,tile="steel")
    d.pipe((-.291,2.089,-3.69),(.299,2.093,-3.688),.012,"seal")
    d.tube([(.374,2.052,-3.73),(.309,2.096,-3.711),(-.063,2.107,-3.691)],.009,"alloy")
    for s in SIDES:
        rail = [Vector((w*s,y,z)) for w,y,z in roof]
        p.tube(rail,.038,"hull",10)
        # The bottom of the pilot's opening is higher than the gunner's.
        division = Vector((s*.497,1.928,-2.279))
        front = Vector((s*.489,1.941,-3.71))
        rear = Vector((s*.503,1.935,-1.191))
        p.pipe(division,rail[2],.039,"hull",n=10)
        p.pipe(rail[4],rear,.052,"armor",n=10)
        pane(p,[rear,rail[4],(s*.522,2.768,-.655),(s*.531,1.851,-.653)],(s,0,0),"panel",.036)
        for role,outline,hinge in (
            ("Gunner",[front,rail[0],rail[1],rail[2],division],rail[1:3]),
            ("Pilot",[division,rail[2],rail[3],rail[4],rear],rail[2:4])):
            frame,window = p,glass
            if s>0:
                frame = m.joint("Door"+role,hinge[0])
                window = m.joint(role+"_Glass",hinge[0])
                m.joint("Door"+role+"End",hinge[1])
                for t in (.16,.83):
                    frame.pipe(hinge[0].lerp(hinge[1],t-.065),
                               hinge[0].lerp(hinge[1],t+.065),.045,"trim",n=12)
                handle = outline[0].lerp(outline[-1],.703)
                frame.tube([handle+Vector(v) for v in
                            ((0,.041,-.108),(.059,.047,-.074),(.059,.047,.073),(0,.041,.106))],
                           .013,"alloy",8)
            # Thick lower apron and a continuous narrow gasket around the cutout.
            mid = sum(outline,Vector((0,0,0)))/len(outline)
            inner = [v.lerp(mid,.13) for v in outline]
            inner[0].y += .054 if role=="Gunner" else .171
            inner[-1].y += .124
            for i,a in enumerate(outline):
                pane(frame,[outline[i-1],a,inner[i],inner[i-1]],(s,0,0),"panel",.027)
            frame.tube(inner+inner[:1],.014,"seal",7)
            pane(window,inner,(s,.198,0))
    airman(m,"Gunner",(0,1.438,-2.711))
    airman(m,"Pilot",(0,1.778,-1.534))


def letter(p,s):
    """Low-contrast service title cut into solid strokes on the tapered boom."""
    paths = dict(U="060111304146",N="00064640",I="062646 2620 002040",T="0646 2620",
                 E="46060040 0333",D="00063645413000",S="46160504133241403000",
                 A="00163640 0333",R="00063645443303 2340",M="0006234640",Y="062346 2320")
    # Pairs are columns and rows on a 4 x 6 signwriter's grid.
    title = "UNITED STATES ARMY"
    for i,ch in enumerate(title):
        for run in paths.get(ch,"").split():
            for k in range(0,len(run)-2,2):
                u,v,a,b = map(int,run[k:k+4])
                along = Vector((a-u,b-v)).normalized()
                side = Vector((-along.y,along.x))*.43
                base = len(p.verts)
                for j,sign in ((0,-1),(1,-1),(1,1),(0,1)):
                    x,y = Vector((u+(a-u)*j,v+(b-v)*j))+side*sign
                    z = 3.009-s*((i-(len(title)-1)*.5)*6+x-2)*.018
                    h = 1.193+.019*y-.083*(z-3)
                    width = .56-.068*(z-2.25) if z<2.86 else .528-.104*(z-2.86)
                    p.verts.append(Vector((s*(width+.006),h,z)))
                p.face(tuple(range(base,base+4)),"ink")


def foil(p,stations,s,tile):
    """Half-span stations, height, nose, trailing edge and section depth."""
    profile = ((0,0),(.012,-.184),(.06,-.359),(.16,-.457),(.34,-.47),(.6,-.367),
               (.85,-.16),(1,-.031),(1,.03),(.74,.329),(.38,.528),(.15,.457),(.034,.268))
    rings = [[Vector((s*x,y+h*v,a+u*(b-a))) for u,v in profile][::s]
             for x,y,a,b,h in stations]
    start = len(p.faces)
    p.sweep(rings,tile,side={(i,4 if s<0 else 7):"trim" for i in range(len(rings)-1)})
    p.smooth.extend(range(start+1,len(p.faces)-1))
    return rings


def wings(m,s):
    p,d = m.body,m.parts["Detail"]
    w = SPAN/2
    rings = foil(p,[(.523,1.671,-.754,.492,.263),(.953,1.684,-.773,.436,.248),
                    (1.249,1.681,-.745,.401,.221),(1.854,1.65,-.678,.323,.198),
                    (w-.071,1.614,-.632,.241,.173),(w,1.614,-.606,.22,.145)],s,"hull")
    for ring in rings[1:-1]:
        seam(d,ring)
    p.lathe((s*(w-.088),1.616,-.654),(s*(w-.088),1.616,.242),
            [(0,.024),(.055,.073),(.19,.088),(.871,.073),(1,.042)],"armor",16,top="lamp")
    d.lathe((s*(w-.088),1.62,-.419),(s*(w-.088),1.62,-.684),
            [(0,.079),(.18,.099),(.89,.098),(1,.086),(.98,.064)],"trim",20,top="night")
    d.pipe((s*(w-.088),1.62,-.68),(s*(w-.088),1.62,-.694),.04,"alloy",cap="optic",n=16)
    d.bulb((s*(w-.088),1.62,-.695),(.023,.023,.012),"amber",12,6)
    d.rounded((s*(w-.187),1.673,.026),(.07,.026,.174),"armor",.009,rotation(x=8),top="lamp")
    d.pipe((s*(w-.142),1.683,-.503),(s*(w-.142),1.826,-.503),.009,"alloy",tip=.005)
    for x,y in ((1.394,1.784),(2.067,1.732)):
        d.pipe((s*x,y-.026,-.313),(s*x,y+.012,-.313),.101,"panel",cap="trim",n=24)
        d.pipe((s*x,y+.011,-.313),(s*x,y+.016,-.313),.079,"armor",n=24)
        for a,b in circle(8):
            d.stud((s*x+a*.089,y+.012,-.313+.089*b),r=.005,tile="steel")


def tail(m):
    p,d = m.body,m.parts["Detail"]
    rings = shell(p,[(3.18,0,.475,.538,1.534),(3.76,0,.436,.496,1.448),
                     (4.314,0,.412,.49,1.385),(5.46,0,.361,.467,1.192),
                     (6.72,0,.324,.452,1.088),(7.683,0,.304,.437,1.057),
                     (8.44,0,.288,.421,1.034),(9.096,0,.264,.432,.988),
                     (9.25,0,.247,.456,.949)],"hull",.9)
    for ring in rings[2:-1]:
        seam(d,ring)
    for s in SIDES:
        letter(d,s)
        d.tube([(s*.292,1.872,2.649),(s*.299,1.423,3.72),(s*.237,1.278,4.38),
                (s*.177,1.116,5.43),(s*.146,1.013,6.79),(s*.135,.991,8.13)],.012,"armor")
        for z,w,y in ((4.10,.417,.896),(5.773,.346,.679),(6.411,.323,.633)):
            d.rounded((s*w,y,z),(.087,.233,.365),"armor",.019)
            d.block((s*(w+.043),y,z),(.012,.177,.298),"trim")
            for j in range(4):
                d.block((s*(w+.053),y-.061+j*.04,z),(.015,.016,.268),"coal")
        for z,w,y in ((4.68,.394,.96),(5.134,.377,.936),(7.53,.303,.78)):
            d.pipe((s*(w-.037),y,z),(s*(w+.007),y,z),.114,"armor",cap="panel",n=20)
            for a,b in circle(8):
                d.stud((s*(w+.006),y+a*.092,z+b*.092),(s,0,0),.006,"alloy")
    # Narrow access spine runs all the way into the swept pylon.
    shell(p,[(2.41,0,.226,1.717,2.128),(3.541,0,.181,1.411,1.639),
             (5.443,0,.144,1.073,1.354),(7.996,0,.125,.908,1.193),
             (8.39,0,.13,.893,1.181)],"panel",.54)
    p.hull([(.78,.407,1.48,.105,0,8.534),(1.167,.357,1.111,.091,0,8.49),
            (1.492,.328,.971,.082,0,8.566),(3.553,.223,.815,.069,0,9.407),
            (4.218,.151,.723,.051,0,9.652),(4.276,.116,.697,.045,0,9.657)],"hull")
    for s in SIDES:
        d.tube([(s*.146,1.341,8.754),(s*.103,3.468,9.529),(s*.064,4.234,9.798)],.011,"join")
        d.pipe((s*.179,1.659,8.636),(s*.154,1.681,8.705),.026,"trim")
        for i in range(7):
            d.stud((s*(.165-.012*i),1.591+.329*i,8.295+.152*i),(s,0,0),.008,"alloy")
        stencil(d,(s*.146,2.391,8.971+s*.192),.171,"1041",90*s)
    p.bulb((-.079,TAIL[1],9.156),(.273,.355,.436),"panel",22,11)
    d.pipe((0,4.225,9.571),(0,4.385,9.571),.033,"trim",tip=.016)
    d.pipe((0,4.383,9.571),(0,210*INCH,9.571),.009,"seal",tip=.005,n=7)
    p.rounded((0,4.208,9.916),(.181,.126,.297),"armor",.043)
    m.joint("TailLight",(0,4.218,10.077))
    d.pipe((0,4.218,10.042),(0,4.218,10.077),.047,"steel",cap="lamp",n=16)
    q = m.joint("Stabilator",(0,1.184,9.36))
    q.pipe((-.265,1.184,9.36),(.265,1.184,9.36),.084,"trim",n=16)
    for s in SIDES:
        foil(q,[(.084,1.184,8.906,END,.153),(.412,1.189,8.93,END-.052,.138),
                (STAB/2-.092,1.178,8.953,END-.221,.115),
                (STAB/2,1.174,8.99,END-.28,.089)],s,"panel")
        q.pipe((s*1.68,1.178,9.01),(s*1.68,1.178,END-.301),.041,"armor",tip=.022)
        d.pipe((s*.134,1.662,8.638),(s*.243,1.684,8.659),.027,"alloy")
    d.pipe((0,1.669,3.391),(0,1.932,3.391),.026,"trim")
    d.ring((0,1.959,3.391),.104,.009,"seal",rotation(x=90),18)


def apache():
    m = Assembly("Apache",dict(hull="383a2f",panel="414337",armor="33352c",trim="2b3029",
                 seal="212425",join="292d2a",ink="1b1e1c",night="0c1010",rubber="292928",
                 steel="737573",alloy="555956",silver="a5a69c",carbon="282b29",store="3e4336",
                 helmet="818069",skin="936d56",scarf="38382a",flight="68684e",web="52533b",
                 display="143334",nav="3e8570",glass="35494c",amber="a88a54",soot="191817"),
                 screen=(.41,2.046,2.84,1),deck=dict(hull="454739",armor="3d3f35",panel="4b4c40"))
    m.airborne = True
    m.joint("Detail")
    fuselage(m)
    canopy(m)
    for s in SIDES:
        nacelle(m,s)
        wings(m,s)
    tail(m)
    nose(m)
    gun(m)
    gear(m)
    rotors(m)
    stores(m)
    # The drawing datum is the mast. Centre the FBX between nose and tail
    # so the entire parked outline fits the shared signed wreck coordinates.
    for tag,part in m.parts.items():
        if tag:
            part.pivot += SHIFT
        part.verts = [Vector(v)+SHIFT for v in part.verts]
        assert not set(part.finishes)-m.paint.keys(),part.name
    m.copies = [(tag,source,Vector(pivot)+SHIFT,angle) for tag,source,pivot,angle in m.copies]
    points = [v for part in m.parts.values() for v in part.verts]
    assert max(abs(v.z) for v in points)<32767/4096
    assert abs(max(v.y for v in points)-210*INCH)<.001
    assert abs(2*max(abs(v.x) for v in m.body.verts)-SPAN)<.001
    for tag in ("Wheel00","Wheel10","TailWheel"):
        assert abs(min(v.y for v in m.parts[tag].verts))<.001
    assert abs(min(v.z for v in m.parts["Emitter"].verts)-m.parts["Emitter"].pivot.z)<.001
    assert abs(max(v.z for v in m.parts["Stabilator"].verts)-min(v.z for v in m.parts["Gimbal"].verts)-LENGTH)<.002
    m.hit("Hull",Vector((0,1.441,-.43))+SHIFT,(1.17,1.43,7.923))
    m.hit("Engine",Vector((0,2.24,.573))+SHIFT,(3.022,.872,3.214))
    m.hit("Turret",Vector((0,.557,-2.203))+SHIFT,(.514,.506,.817))
    breach(m,Vector((1.018,2.581,.714))+SHIFT,.289)
    debris(m,1.77,4.68)
    return m


def master():
    apache().build(dust=.24,service=.76,
                   wear=[((s*1.844,.223-SHIFT.z,1.736),(2.587,3.058,8.39)) for s in SIDES],
                   exhaust=((0,-(2.038+SHIFT.z),2.384),(.41,1.91,2.53)))
