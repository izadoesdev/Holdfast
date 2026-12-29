"""M1064A3 Badger, M121 rear-firing mortar and exposed M2HB cupola.

The Army shipping envelope is 210 x 106 x 80 inches. The installed .50
raises the height to 99.25 inches. The AFV data sheet gives the more
precise 105.75-inch width over shrouds and 209.4-inch hull length.
https://www.sas.usace.army.mil/Portals/61/docs/RE/RPXGreensboro/Illustrated_Equipment_Data.pdf#page=17
https://afvdatabase.com/usa/120mmspmm1064.html
https://www.inetres.com/gp/military/cv/arty/M1064.html
https://www.globalsecurity.org/military/library/policy/army/fm/23-90/ch7.htm (FM 23-90 table 7-2)

TM 9-2350-277-10, four crew, hull, back, interior cutaway, hatch sequence
https://operatormanuals.tpub.com/TM-9-2350-277-10/TM-9-2350-277-100078.htm
https://afvdatabase.com/usa/pics/120mmspmm1064/120mmspmm1064.html
https://afvdatabase.com/usa/pics/120mmspmm1064/m1064a3cross.jpg
https://afvdatabase.com/usa/pics/120mmspmm1064/m1064a3rear.jpg
https://afvdatabase.com/usa/pics/120mmspmm1064/m1064a3front.jpg
https://afvdatabase.com/usa/pics/120mmspmm1064/m1064a3int.jpg

Sand finish and glacis, running gear, roof opening, deployed ramp
https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/1505/1920070/500w_q95.jpg
https://afvdatabase.com/usa/pics/120mmspmm1064/m10642.jpg
https://afvdatabase.com/usa/pics/120mmspmm1064/m10643.jpg
https://man.fas.org/dod-101/sys/land/m1064-mortar2.jpg
https://www.bidlink.net/news/2019/06/

Original shapes. Positions of the road wheel stations, mortar carriage,
seats, hatch pivots and fittings estimated from the drawings and photographs.
The flat game bind pose keeps the tube directed aft, under the closed lids.
"""
from functools import partial
from math import cos, sin, pi, sqrt

from armour import Assembly, SIDES, Vector, belt_gun, breach, circle, debris, rotation, stencil
from machines import studs

INCH = .0254
HALF = 105.75*INCH/2
NOSE = -2.54
END = NOSE+210*INCH
DECK = 1.805
SILL = .514
GATE = (0,SILL,2.246)
PAN = (0,.538,.98)
MORTAR = (0,.73,.398)
TIP = (0,MORTAR[1],MORTAR[2]+69*INCH)
CUPOLA = (-.051,1.868,-.561)
GUN = (CUPOLA[0],2.405,-1.211)
RAMP = rotation(x=-8)
SIDES_LR = tuple(zip(SIDES,"LR"))


def slab(p,x,width,profile,tile):
    """Extrude a side profile in field (z, height) coordinates."""
    area = sum(z*h-y*d for (z,y),(d,h) in zip(profile,profile[1:]+profile[:1]))
    boundary = profile if area>0 else profile[::-1]
    p.sweep([[(u,y,z) for z,y in boundary] for u in (x-width/2,x+width/2)],tile)


def collar(p,x,z,lo,hi,inside,outside,tile,bounds=None):
    """Open annulus, optionally with a rectangular outer deck perimeter."""
    first = len(p.verts)
    n = 40
    for r,y in ((inside,lo),(outside,lo),(outside,hi),(inside,hi)):
        for a,b in circle(n):
            if bounds and r==outside:
                left,right,front,rear = bounds
                d = max(abs(a),abs(b))
                u = x+abs(a)*(left-x if a<0 else right-x)/d
                v = z+abs(b)*(front-z if b<0 else rear-z)/d
                p.verts.append((u,y,v))
            else:
                p.verts.append((x+r*a,y,z+r*b))
    for j in range(4):
        a,b = first+j*n,first+(j+1)%4*n
        for i in range(n):
            k = (i+1)%n
            p.face((a+i,b+i,b+k,a+k),tile)


def t130(p,sign,width,pitch,*,game=False):
    # T130E1, one removable central rubber block and one centre guide.
    x = p.pivot.x
    p.block((x,.065,0),(width-.037,.063,pitch*.884),"alloy",0 if game else .011)
    p.block((x,.022,0),(width-.116,.044,pitch*.693),"rubber",0 if game else .013)
    p.pipe((x-width/2,.063,pitch*.389),(x+width/2,.063,pitch*.389),
           .021,"steel",n=6 if game else 10)
    p.hull([(.092,.055,.084,0,x,0),(.171,.021,.043,0,x,-.007)],"steel")
    if not game:
        for s in SIDES:
            u = x+s*(width/2-.022)
            p.block((u,.052,-.015),(.041,.062,.105),"alloy",.008)
            p.block((u,.036,.042),(.038,.037,.048),"steel",.008)
            p.pipe((u,.053,-.017),(u+s*.026,.053,-.017),.014,"steel",cap="trim",n=8)


def m113_wheel(p,s,r,w,teeth=0,*,steel=False,game=False):
    x,y,z = p.pivot
    def at(offset):
        return (x+s*offset*w,y,z)
    n = 24 if game else 40
    if teeth:
        p.pipe(at(-.371),at(.37),r*.48,"alloy",n=n)
        for sign in SIDES:
            c = sign*.407
            p.pipe(at(c-.046),at(c+.046),r*.87,"hub",n=teeth*2)
            for a,b in circle(teeth):
                u = at(c)[0]
                p.bar((u,y+a*r*.802,z+b*r*.802),(u,y+a*r*1.043,z+b*r*1.043),
                      .043,.053,"steel",0 if game else .01)
        p.pipe(at(.445),at(.469),r*.667,"armor",cap="hub",n=n)
        for a,b in circle(8):
            p.pipe((at(.462)[0],y+r*.538*a,z+r*.538*b),
                   (at(.474)[0],y+r*.538*a,z+r*.538*b),.023,"armor",cap="coal",n=9)
    else:
        for half in SIDES:
            c = half*.22
            p.lathe(at(c-.142),at(c+.142),[(0,r*.958),(.085,r),(.915,r),(1,r*.957)],"rubber",n)
            p.lathe(at(c-.155),at(c+.154),[(0,r*.758),(.91,r*.784),(1,r*.823),
                    (1,r*.72),(.847,r*.643),(.777,r*.386),(.956,r*.282)],"hub",n)
        if not game:
            p.ring(at(.375),r*.763,.006,"panel",rotation(z=90),40)
            p.ring(at(.362),r*.917,.004,"rubber",rotation(z=90),40)
        p.pipe(at(-.35),at(.37),r*.225,"hub",n=18)
    lip = .466 if teeth else .365
    p.lathe(at(lip-.026),at(lip+.088),[(0,r*.285),(.304,r*.27),(.51,r*.18),
            (.823,r*.167),(1,r*.136)],"hub",n=16 if game else 26,top="grip")
    for a,b in circle(8):
        p.stud((at(lip+.003)[0],y+r*.219*a,z+r*.219*b),(s,0,0),r*.042,"alloy")
    if not game:
        for a,b in circle(6):
            p.stud((at(lip+.085)[0],y+r*.111*a,z+r*.111*b),(s,0,0),.006,"steel")


def tracks(m):
    pitch,width = 6*INCH,15*INCH
    m.tracks(gauge=42.5*INCH,stations=[i*105*INCH/4 for i in range(-2,3)],
             roller=12*INCH,pitch=pitch,teeth=10,links=(63,64),lift=.254,
             stroke=4.5*INCH,width=width,rear_drive=False,wheel_builder=m113_wheel,
             running_wheel=partial(m113_wheel,game=True),
             pad_builder=t130,running_pad=partial(t130,game=True))


def hull(m):
    p = m.body
    # Bent bow and vertical aluminium sides over the shallow sponsons.
    # The rear floor and both sides surround a real open mortar well.
    slab(p,0,1.704,[(-2.187,17.1*INCH),(-1.653,17.1*INCH),(-1.653,1.022),
                   (-2.505,1.022),(-2.505,.985)],"armor")
    slab(p,0,2.561,[(-2.505,.985),(-1.685,.985),(-1.685,DECK)],"hull")
    p.block((0,(SILL+17.1*INCH)/2,.28),(1.707,SILL-17.1*INCH,3.927),"armor",.024,top="grip")
    # The driver's well and the cupola are open through the front deck.
    collar(p,-.749,-1.264,DECK-.055,DECK,.247,.351,"hull",(-1.281,-.382,-1.685,-.926))
    collar(p,CUPOLA[0],CUPOLA[2],DECK-.055,DECK,.257,.397,"hull",(-.457,.357,-.926,-.056))
    p.block((.449,1.395,-1.3055),(1.662,.82,.759),"hull")
    p.block((.819,1.395,-.491),(.924,.82,.87),"hull")
    p.block((-.869,1.395,-.491),(.824,.82,.87),"hull")
    p.block((-.059,.918,-1.307),(.663,.813,.772),"armor")
    p.block((-.749,1.396,-1.552),(.824,.284,.239),"coal",.012)
    p.block((-1.249,1.39,-1.306),(.062,.81,.76),"hull")
    p.block((0,1.113,-.061),(.851,1.197,.045),"armor",.01)
    for x,z,h in ((-.749,-1.24,.899),(CUPOLA[0],CUPOLA[2],1.164)):
        p.rounded((x,h-.044,z),(.41,.084,.397),"web",.023)
        p.rounded((x,h+.219,z+.184),(.391,.426,.089),"web",.029,rotation(x=6))
        p.pipe((x,SILL,z),(x,h-.055,z),.045,"alloy")
    for s,tag in SIDES_LR:
        slab(p,s*.822,.062,[(-1.682,.493),(2.243,.493),(2.164,1.045),(-1.682,1.045)],"armor")
        slab(p,s*1.048,.511,[(-.072,.989),(2.169,.989),(2.154,1.054),(-.072,1.054)],"armor")
        slab(p,s*1.251,.06,[(-.056,.995),(2.175,.995),(2.048,DECK),(-.056,DECK)],"hull")
        slab(p,s*.805,.077,[(2.164,.509),(2.283,.509),(2.083,DECK),(1.973,DECK)],"hull")
        p.block((s*1.022,1.282,2.074),(.413,.903,.142),"hull",.015,rotation(x=-9))
        # Separate fuel cells flank the rear ramp, with the water cans
        # carried on their lower faces. Neither one swings with the gate.
        p.hull([(.566,.413,.363,.055,s*1.031,2.406),(.793,.454,.49,.032,s*1.031,2.423),
                (1.402,.459,.495,.04,s*1.031,2.362),(1.751,.43,.374,.035,s*1.031,2.233)],"hull")
        p.rounded((s*1.043,1.021,END-.166),(.343,.467,.237),"armor",.032,rotation(x=-7))
        p.block((s*1.036,.791,END-.153),(.387,.041,.305),"panel",.017)
        # Narrow removable track shrouds, with the wheels and return exposed.
        p.block((s*(HALF-.259),1.004,-.163),(.518,.052,4.624),"panel",.014)
        p.block((s*(HALF-.017),.94,-.156),(.034,.12,4.594),"armor",.008)
        p.block((s*1.088,.975,NOSE+.056),(.497,.106,.112),"panel",.011)
    m.hit("Hull",(0,1.122,.086),(2.56,1.37,5.156))
    m.hit("Engine",(.394,1.171,-1.47),(1.299,1.177,1.825))
    tracks(m)


def nose(m):
    p = m.parts["Detail"]
    tilt = rotation(x=45)
    normal = tilt @ Vector((0,0,-1))
    def at(x,h,t=0):
        return Vector((0,1.391,-2.099))+tilt @ Vector((x,h,-t))
    # Recessed engine door, heavy rounded lower corners, top piano hinge
    # and access latch. The carry tools lie above the door on clips.
    p.rounded(at(.147,-.026,.006),(1.149,.907,.025),"trim",.009,tilt,cut=.092)
    p.rounded(at(.147,-.026,.019),(1.115,.884,.047),"panel",.018,tilt,cut=.098)
    for i in range(7):
        a = -.354+i*.147
        p.pipe(at(a,.414,.034),at(a+.138,.414,.034),.026,"armor",n=12)
    p.pipe(at(.147,-.243,.041),at(.147,-.243,.081),.042,"alloy",n=14)
    p.bar(at(.147,-.243,.078),at(.192,-.363,.079),.031,.02,"trim",.005)
    p.pipe(at(-.329,.492,.043),at(.618,.492,.043),.02,"grip")
    p.rounded(at(.584,.477,.055),(.148,.093,.041),"steel",.013,tilt)
    for x in (-.287,.361):
        p.rounded(at(x,.486,.036),(.051,.095,.082),"armor",.008,tilt)
    p.pipe(at(-.641,-.204),at(-.641,-.204,.016),.166,"armor",cap="hull",n=28)
    for a,b in circle(6):
        p.stud(at(-.641+.143*a,-.204+.143*b,.016),normal,.009)
    # Two spare track shoes, fitted above the left drive.
    for h in (-.297,-.137):
        p.rounded(at(-.985,h,.036),(.36,.138,.059),"alloy",.008,tilt)
        p.block(at(-.985,h,.072),(.251,.099,.042),"rubber",.012,tilt)
        for x in (-1.133,-.835):
            p.stud(at(x,h,.06),normal,.014,"steel")
    p.pipe((-.826,.985,-2.507),(.826,.985,-2.507),.013,"weld")
    for s,tag in SIDES_LR:
        # Blackout lamp under a tubular brush guard and two protected lenses.
        x = s*1.075
        p.rounded((x,1.742,-1.816),(.331,.152,.213),"armor",.017)
        for j,r in enumerate((.066,.045)):
            u = x+s*(.13*j-.066)
            p.pipe((u,1.801,-1.862),(u,1.801,-1.969),r+.011,"grip",n=20)
            p.pipe((u,1.801,-1.964),(u,1.801,-1.98),r,"steel",cap="lamp" if j==0 else "amber",n=20)
            if j:
                p.block((u,1.816,-1.982),(.09,.038,.015),"trim",.004)
            else:
                p.ring((u,1.801,-1.978),r,.005,"silver",rotation(x=90),20)
        for z in (-1.947,-1.797):
            p.tube([(x+s*u,y,z) for u,y in ((-.165,1.64),(-.165,1.879),(-.112,1.923),
                    (.123,1.923),(.173,1.865),(.173,1.692))],.012,"panel",8)
        for u in (-.129,.129):
            p.pipe((x+u,1.908,-1.976),(x+u,1.908,-1.766),.012,"hull")
        # Front hoist eye and towing fork set into the lower sloping bow.
        p.rounded(at(s*.769,.37,.017),(.11,.193,.041),"armor",.008,tilt)
        p.ring(at(s*.769,.37,.092),.069,.017,"hull",rotation(z=90),18)
        p.rounded((s*.624,.737,-2.36),(.146,.239,.196),"armor",.017,rotation(x=-30))
        p.ring((s*.624,.748,-2.451),.061,.021,"armor",rotation(z=90),18)
        p.pipe((s*.526,.728,-2.46),(s*.721,.728,-2.46),.023,"steel")
        for key in ("Drive","Idler"):
            center = m.parts[key+tag+"_Detail"].pivot
            p.pipe((s*.751,center.y,center.z),(s*.971,center.y,center.z),.14,"armor",n=20)
        for z in (-1.3335,-.66675,1.3335):
            p.pipe((s*.861,.484,z),(s*.853,.918,z-.235),.037,"alloy")
        for z in (-2.093,-1.129,-.165,.799,1.763):
            p.block((s*(HALF-.014),.966,z),(.028,.114,.064),"hull",.006)
            p.stud((s*HALF,.976,z),(s,0,0),.012,"steel")
        for z in (-1.437,-.92,-.136,.547,1.102,1.746):
            p.rounded((s*1.282,1.676,z),(.024,.068,.107),"panel",.007)
            p.pipe((s*1.297,1.672,z-.032),(s*1.297,1.672,z+.032),.011,"armor")
        p.tube([(s*1.281,1.042,-2.422),(s*1.281,1.774,-1.683),
                (s*1.281,1.779,2.018)],.009,"weld")
        p.rounded((s*1.083,.98,NOSE+.009),(.282,.072,.022),"hull",.005)
    stencil(p,(-1.019,.983,NOSE-.004),.059,"A014",180)


def lid_bounds(x):
    # The opening is straight across the forward end and round at the rear.
    return .117+.058*(x/.75)**8,1.148+sqrt(.788**2-x*x)


def roof(m):
    p = m.body
    d = m.parts["Detail"]
    for s in SIDES:
        p.block((s*1.013,DECK-.02,.987),(.535,.046,2.118),"hull",.01,top="grip")
    for forward in (True,False):
        sections = []
        for i in range(37):
            x = -.75+i/24
            a,b = lid_bounds(x)
            low,high = (-.056,a) if forward else (b,2.05)
            sections.append([(x,y,z) for z,y in ((low,DECK-.048),(high,DECK-.048),
                                                 (high,DECK),(low,DECK))])
        p.sweep(sections,"hull")
    # Continuous sill around the curved cutout. The middle leaf rolls over
    # the starboard one first, both then pivot on the higher outer hinge.
    arc = [(x,lid_bounds(x)) for x in (i/24 for i in range(-18,19))]
    rim = [(x,a-.011) for x,(a,b) in arc]+[(x,b+.011) for x,(a,b) in arc[::-1]]
    for y,r,tile in ((1.811,.022,"armor"),(1.825,.009,"trim")):
        d.tube([(x,y,z) for x,z in rim+rim[:1]],r,tile,8)
    for key,left,right,axis in (("L",-.751,-.252,-.759),("C",-.248,.248,.25),("R",.252,.751,.759)):
        cover = m.joint("RoofDoor"+key,(axis,1.891 if key=="C" else 1.914,1.002))
        sections = []
        for i in range(13):
            x = left+(right-left)*i/12
            a,b = lid_bounds(x)
            sections.append([(x,y,z) for z,y in ((a-.019,1.828),(b+.02,1.828),
                                                 (b+.02,1.865),(a-.019,1.865))])
        cover.sweep(sections,"panel")
        center = (left+right)*.5
        edge = [(left+.022+(right-left-.044)*j/10) for j in range(11)]
        for i in (0,1):
            cover.tube([(x,1.864,lid_bounds(x)[i]) for x in edge],.007,"weld")
        for x in (edge[0],edge[-1]):
            a,b = lid_bounds(x)
            cover.pipe((x,1.863,a),(x,1.863,b),.007,"weld")
        # Inside straps and latch rods remain visible when the lids open.
        cover.tube([(center,1.835,.272),(center,1.797,.32),(center,1.785,.51),
                    (center,1.812,.652),(center,1.831,.662)],.012,"web")
        cover.bar((center,1.825,.761),(center,1.825,1.265),.055,.019,"armor",.004)
        cover.pipe((center,1.823,.781),(center,1.792,.781),.038,"alloy",n=12)
        for z in (.342,1.163):
            y = cover.pivot.y
            cover.pipe((axis,y,z-.076),(axis,y,z+.077),.024,"panel",n=12)
            # The centre hinge's fixed half travels with the right leaf.
            if key!="C":
                d.block((axis*1.065,1.858,z),(.076,.097,.171),"armor",.009)
            u = axis+(.056 if key=="L" else -.056)
            cover.bar((u,1.858,z),(axis,y,z),.084,.053,"hull",.006)
            for h in (-.039,.039):
                cover.stud((u,1.866,z+h),r=.012)
        if key=="R":
            for z in (.342,1.163):
                cover.bar((.25,1.891,z),(.326,1.857,z),.063,.044,"hull",.007)
                for dz in (-.099,.099):
                    cover.pipe((.25,1.891,z+dz-.019),(.25,1.891,z+dz+.019),.025,"armor")
    for s in SIDES:
        for z in (.21,1.797):
            d.block((s*.986,1.829,z),(.173,.046,.09),"armor",.008)
            d.handle((s*.986,1.848,z),.107,.046,.011,"hull")
        for i in range(3):
            x = s*(1.111+i*.054)
            d.pipe((x,1.871,.217),(x,1.871,1.632),.017,"olive",n=10)
        for z in (.373,1.432):
            d.block((s*1.165,1.837,z),(.201,.066,.062),"hull",.008)
            d.block((s*1.165,1.889,z),(.19,.012,.048),"web",.004)
    hatch = m.joint("DriverHatch",(-.749,1.921,-.972))
    collar(p,-.749,-1.264,DECK,1.908,.247,.349,"hull")
    hatch.pipe((-.749,1.902,-1.264),(-.749,1.947,-1.264),.283,"panel",n=36)
    hatch.ring((-.749,1.947,-1.264),.251,.009,"weld",n=32)
    hatch.handle((-.75,1.946,-1.416),.135,.038,.011,"armor")
    hatch.pipe((-.886,1.923,-.972),(-.612,1.923,-.972),.026,"armor",n=12)
    hatch.rounded((-.75,1.965,-1.185),(.256,.058,.111),"armor",.012)
    for i in range(-2,3):
        a = i*.532
        r = rotation(y=-a*180/pi)
        x,z = -.749+.325*sin(a),-1.264-.325*cos(a)
        d.block((x,1.878,z),(.157,.081,.069),"trim",.008,r,front="glass")
        d.block((x,1.925,z),(.173,.019,.082),"panel",.004,r)
    d.pipe((-.748,1.526,-1.476),(-.748,1.603,-1.377),.022,"alloy")
    d.bar((-.883,1.625,-1.364),(-.613,1.625,-1.364),.028,.027,"trim")


def engine_deck(m):
    p = m.parts["Detail"]
    # Aft exhaust grille and the larger intake to its left, with separate
    # interrupted louvres and clamping strips over the engine compartment.
    for x,z,w,length,count in ((.189,-1.332,.941,.631,14),(.923,-.922,.479,1.237,24)):
        p.rounded((x,1.824,z),(w+.059,.063,length+.053),"armor",.013)
        p.rounded((x,1.855,z),(w,.024,length),"trim",.009)
        for i in range(count):
            v = z+length*((i+.5)/count-.5)
            p.block((x,1.879,v),(w-.011,.021,length*.697/count),"panel",.004,rotation(x=-28))
        for s in SIDES:
            p.block((x+w*s*.313,1.895,z),(.018,.014,length),"hull",.004)
            studs(p,(x+s*(w/2+.011),1.857,z-length/2),
                  (x+s*(w/2+.011),1.857,z+length/2),count//4,.009,"armor",(0,1,0))
    p.rounded((.523,1.835,-.688),(.251,.058,.551),"panel",.012)
    p.pipe((.526,1.844,-.734),(.526,1.93,-.734),.108,"trim",n=22)
    p.lathe((.526,1.882,-.734),(.526,1.967,-.734),[(0,.091),(.372,.13),(.67,.128),(1,.076)],"armor",24)
    p.pipe((.526,1.83,-.294),(.526,1.899,-.294),.088,"armor",n=16)
    p.tube([(.527,1.887,-.294),(.527,1.934,-.294),(.545,1.957,-.285),(.625,1.961,-.256)],.063,"alloy",14)
    p.pipe((.612,1.961,-.26),(.646,1.961,-.248),.061,"steel",cap="night",n=16)
    p.rounded((-.921,1.832,-.557),(.598,.043,.584),"grip",.01)
    p.rounded((-.922,1.86,-.633),(.41,.058,.251),"hull",.015)
    p.handle((-.922,1.89,-.641),.154,.047,.012,"armor")
    for s in SIDES:
        p.pipe((s*1.172,1.805,-.139),(s*1.172,1.875,-.139),.057,"armor")
        p.pipe((s*1.172,1.875,-.139),(s*1.172,2.017,-.139),.025,"trim",tip=.011)
    p.pipe((-.063,1.806,-.023),(-.063,1.878,-.023),.091,"armor",n=18)
    p.pipe((-.063,1.879,-.023),(-.063,1.918,-.023),.116,"panel",n=20)


def ramp(m):
    gate = m.joint("Gate",GATE)
    gate.rounded(Vector(GATE)+RAMP @ Vector((0,.63,0)),(1.528,1.272,.077),"hull",.019,RAMP)
    d = m.parts["Detail"]
    def at(x,h,t):
        return Vector(GATE)+RAMP @ Vector((x,h,t))
    d.pipe((-.773,SILL,GATE[2]),(.773,SILL,GATE[2]),.043,"weld",n=16)
    for s in SIDES:
        gate.pipe(at(s*.353,0,0),at(s*.691,0,0),.058,"armor",n=16)
        d.rounded((s*.739,.507,2.238),(.065,.14,.171),"armor",.011)
        gate.tube([at(s*.724,h,-.047) for h in (.06,1.208)],.015,"weld")
        for i in range(5):
            gate.rounded(at(s*.338,.139+i*.239,-.041),(.575,.075,.016),"grip",.006,RAMP)
    # Offset personnel door and its recessed gasket in the armoured ramp.
    gate.rounded(at(-.306,.642,.041),(.748,1.156,.027),"trim",.01,RAMP,cut=.077)
    gate.rounded(at(-.306,.642,.055),(.715,1.125,.023),"panel",.009,RAMP,cut=.064)
    gate.rounded(at(-.306,.642,-.05),(.696,1.112,.024),"armor",.01,RAMP,cut=.064)
    for h in (.218,.983):
        gate.pipe(at(-.673,h-.068,.072),at(-.673,h+.068,.072),.026,"alloy",n=12)
        gate.rounded(at(-.601,h,.072),(.157,.088,.022),"armor",.006,RAMP)
        for x in (-.624,-.554):
            gate.stud(at(x,h,.081),RAMP @ Vector((0,0,1)),.013)
    gate.pipe(at(-.041,.68,.054),at(-.041,.68,.119),.031,"steel",n=12)
    gate.bar(at(-.041,.68,.114),at(-.211,.728,.114),.027,.023,"alloy")
    gate.pipe(at(.012,1.118,.038),at(.012,1.118,.086),.051,"armor",cap="trim",n=14)
    gate.pipe(at(.287,.249,.037),at(.287,.249,.164),.081,"alloy",n=18)
    gate.ring(at(.287,.249,.174),.118,.025,"trim",RAMP @ rotation(x=90),24)
    for x in (-.518,.581):
        gate.rounded(at(x,.123,.068),(.111,.084,.093),"armor",.016,RAMP)
    gate.tube([at(x,h,.116) for x,h in ((-.542,.165),(-.688,.251),(-.715,.376),
               (-.705,.851),(-.65,1.079),(-.535,1.16),(.54,1.16),(.682,1.082),
               (.714,.931),(.71,.397),(.669,.216),(.553,.165))],.012,"steel",8)
    for x in (-.425,.342,.601):
        gate.rounded(at(x,1.162,.097),(.059,.068,.071),"armor",.009,RAMP)
    m.joint("TailLight",(1.043,1.579,2.568))


def stowage(m):
    p = m.parts["Detail"]
    # M9 ground plate in the port-side rack. The clamp and the radiating
    # cast webs sit inside the width of the flexible track shrouds.
    cy,cz = 1.407,1.509
    p.pipe((-1.279,cy,cz),(-1.302,cy,cz),.357,"armor",cap="panel",n=12)
    p.ring((-1.309,cy,cz),.334,.012,"hull",rotation(z=90),12)
    for a,b in circle(6):
        p.bar((-1.315,cy+.066*a,cz+.066*b),(-1.315,cy+.332*a,cz+.332*b),
              .026,.044,"hull",.006)
    p.pipe((-1.301,cy,cz),(-1.339,cy,cz),.113,"grip",tip=.076,cap="coal",n=20)
    for a,b in circle(3,pi):
        p.rounded((-1.31,cy+.324*a,cz+.324*b),(.061,.098,.099),"armor",.008)
        p.stud((-1.338,cy+.324*a,cz+.324*b),(-1,0,0),.009,"steel")
    for s in SIDES:
        x = s*1.043
        # Recessed cap, taillight hood and protected blackout lamp.
        p.rounded((x,1.75,2.239),(.293,.043,.283),"panel",.011)
        p.pipe((x,1.766,2.245),(x,1.811,2.245),.114,"armor",n=18)
        p.pipe((x,1.809,2.245),(x,1.832,2.245),.086,"grip",n=12)
        p.handle((x,1.831,2.245),.097,.034,.009,"armor")
        for a,b in circle(6):
            p.stud((x+.101*a,1.811,2.245+.101*b),r=.007,tile="steel")
        p.rounded((x,1.558,2.469),(.227,.207,.141),"armor",.022,rotation(x=-9))
        p.pipe((x,1.579,2.49),(x,1.579,2.554),.079,"trim",n=20)
        p.pipe((x,1.579,2.547),(x,1.579,2.564),.061,"red",n=20)
        p.block((x,1.574,2.566),(.141,.019,.012),"armor",.005)
        p.rounded((x,1.666,2.519),(.241,.031,.151),"panel",.009)
        # Pressed water can, neck and cross straps. Separate from the fuel cell.
        for u in (-.115,.115):
            p.bar((x+u,.854,2.762),(x-u,1.173,2.727),.023,.022,"panel",.005)
        p.handle((x-.037,1.231,2.6),.128,.089,.012,"armor")
        p.pipe((x+.091,1.224,2.598),(x+.091,1.285,2.603),.041,"grip",n=12)
        p.block((x,1.036,2.756),(.361,.041,.018),"web",.004,rotation(x=-7))
        p.block((x,1.017,2.755),(.043,.467,.015),"web",.004,rotation(x=-7))
        p.block((x,1.039,2.768),(.069,.06,.02),"alloy",.005)
        for side in SIDES:
            p.tube([(x+side*.176,1.036,2.568),(x+side*.176,1.036,2.754),
                    (x+side*.101,1.036,2.754)],.012,"armor")
        p.rounded((x,.643,2.605),(.209,.069,.069),"armor",.011)
        p.block((x,.618,2.306),(.433,.427,.032),"rubber",.008,rotation(x=-9))
        p.block((x,.818,2.308),(.432,.052,.045),"weld",.007)
        studs(p,(x-.184,.818,2.33),(x+.184,.818,2.33),4,.011,"steel")
        p.block((s*1.228,1.793,1.922),(.084,.065,.187),"armor",.011)
        p.ring((s*1.228,1.852,1.922),.054,.016,"panel",rotation(z=90),16)
    # Field telephone spool and its bracket on the right cell.
    p.pipe((.926,1.38,2.613),(1.163,1.38,2.613),.068,"rubber",n=18)
    for x in (.929,1.146):
        p.pipe((x,1.38,2.613),(x+.012,1.38,2.613),.083,"armor",n=16)
        p.bar((x,1.38,2.617),(x,1.432,2.498),.021,.03,"armor")
    for i in range(13):
        p.ring((.951+i*.015,1.38,2.613),.067,.006,"trim",rotation(z=90),16)
    p.rounded((-1.043,1.395,2.6),(.186,.129,.054),"armor",.009)
    p.pipe((-1.043,1.397,2.61),(-1.043,1.397,2.653),.048,"alloy",cap="trim",n=12)


def bay(m):
    p = m.parts["Detail"]
    p.block((0,.507,1.202),(1.546,.027,1.954),"grip",.021)
    p.pipe((0,.518,PAN[2]),(0,.554,PAN[2]),.655,"alloy",n=48)
    p.ring((0,.554,PAN[2]),.638,.012,"steel",n=48)
    for a,b in circle(24):
        p.stud((a*.634,.549,PAN[2]+b*.634),r=.012,tile="armor")
    for s in SIDES:
        # Personnel seats face the turntable. The outboard racks follow the
        # wheel boxes, keeping their doors beyond the rotating platform.
        p.rounded((s*.805,1.069,.418),(.451,.06,.478),"web",.023)
        p.rounded((s*1.091,1.298,.418),(.095,.433,.472),"web",.029,rotation(z=-s*9))
        p.rounded((s*.995,1.402,1.349),(.426,.715,1.254),"armor",.014)
        for z in (.748,1.158,1.575,1.945):
            p.block((s*.775,1.393,z),(.032,.735,.033),"steel",.005)
        for j in range(5):
            y = 1.123+j*.138
            for z in (.95,1.366,1.76):
                p.rounded((s*.779,y,z),(.027,.126,.361),"panel",.006)
                p.block((s*.758,y,z),(.021,.042,.113),"trim",.004)
                p.stud((s*.745,y,z),(s,0,0),.01,"steel")
            p.rounded((s*.996,y,1.976),(.343,.127,.027),"panel",.006)
            for x in (.893,1.104):
                p.stud((s*x,y,1.99),(0,0,1),.012,"steel")
            p.pipe((s*.963,y,1.994),(s*1.033,y,1.994),.012,"trim")
        p.block((s*.741,.741,1.402),(.146,.414,1.188),"armor",.019)
        for j in range(7):
            z = .909+j*.157
            p.pipe((s*.742,.893,z),(s*.742,1.024,z),.066,"olive",cap="trim",n=12)
            p.ring((s*.742,1.014,z),.066,.005,"steel",n=12)
        p.tube([(s*.661,.644,.829),(s*.661,.809,.829),(s*.661,.839,1.918),
                (s*.661,.641,1.974)],.011,"alloy")
    # Radio tray, rack and heater on the forward bulkhead.
    p.rounded((-.482,1.428,.034),(.477,.246,.21),"olive",.018)
    for y in (1.367,1.478):
        p.block((-.482,y,.146),(.441,.088,.027),"trim",.005)
        for i in range(3):
            x = -.632+.06*i
            p.pipe((x,y,.141),(x,y,.181),.019,"steel",cap="coal")
        p.block((-.378,y,.164),(.138,.049,.016),"optic",.004)
    p.tube([(-.704,1.457,.113),(-.742,1.319,.153),(-.702,1.141,.163),
            (-.485,1.12,.154),(-.249,1.349,.148)],.012,"rubber")
    for i in range(4):
        x = -.136+i*.091
        p.rounded((x,1.127,.029),(.062,.878,.081),"trim",.012)
        p.pipe((x,1.275,.088),(x,1.635,.088),.014,"steel")
    p.rounded((.506,1.337,.039),(.446,.442,.206),"armor",.019)
    for j in range(7):
        p.block((.509,1.219+j*.038,.143),(.297,.019,.016),"trim",.003)


def mortar(m):
    pan = m.joint("Turret",PAN)
    fittings = m.joint("Turret_Detail",PAN)
    pan.pipe(PAN,(0,.607,PAN[2]),.621,"grip",n=48)
    fittings.ring((0,.608,PAN[2]),.552,.019,"steel",n=48)
    for a,b in circle(20):
        fittings.stud((a*.507,.606,PAN[2]+b*.507),r=.012,tile="alloy")
    for s in SIDES:
        fittings.bar((s*.25,.614,.517),(s*.302,.614,1.371),.062,.037,"weld",.007)
        pan.rounded((s*.12,.676,MORTAR[2]),(.055,.144,.159),"olive",.018)
        pan.pipe((s*.087,.73,.398),(s*.173,.73,.398),.042,"steel",cap="armor",n=14)
    pan.rounded((0,.643,.446),(.368,.095,.284),"armor",.015)
    cradle = m.joint("Cradle",MORTAR)
    cradle.pipe((0,.73,.359),(0,.73,.561),.094,"coal",n=24)
    cradle.pipe((0,.73,.491),(0,.73,.558),.102,"trim",n=24)
    gun = m.joint("Emitter",TIP)
    gun.pipe(MORTAR,(0,.73,1.937),.079,"alloy",tip=.067,n=32)
    gun.lathe((0,.73,TIP[2]-.229),TIP,[(0,.073),(.18,.075),(.93,.1168),(1,.1168),
              (1,.098),(.23,.06),(.065,.06)],"coal",32,top="night")
    for z in (.592,.847,1.657,1.937):
        gun.pipe((0,.73,z),(0,.73,z+.014),.078,"trim",n=28)
    gun.ring((0,.73,TIP[2]-.02),.113,.005,"alloy",rotation(x=90),32)
    # Collar and sight ride with the tube. Each lower leg aims from its
    # turntable foot to a separate marked attachment on the moving cradle.
    for z in (1.29,1.422):
        cradle.pipe((0,.73,z),(0,.73,z+.061),.089,"olive",n=24)
    cradle.rounded((0,.803,1.384),(.293,.063,.149),"olive",.011)
    cradle.pipe((-.232,.807,1.378),(.223,.807,1.378),.022,"steel",n=14)
    cradle.ring((.218,.807,1.378),.055,.009,"trim",rotation(z=90),20)
    for a,b in circle(3):
        cradle.bar((.218,.807,1.378),(.218,.807+.052*a,1.378+.052*b),.012,.011,"alloy")
    cradle.rounded((-.209,.85,1.386),(.087,.132,.113),"olive",.011)
    cradle.pipe((-.209,.867,1.361),(-.209,.867,1.526),.029,"coal",n=16)
    cradle.pipe((-.209,.867,1.501),(-.209,.867,1.537),.036,"trim",cap="optic",n=16)
    cradle.pipe((-.235,.867,1.398),(-.292,.867,1.398),.029,"alloy",cap="optic",n=14)
    for s,tag in SIDES_LR:
        foot,collar = (s*.367,.663,1.481),(s*.133,.766,1.377)
        pan.rounded(foot,(.097,.099,.111),"armor",.016)
        pan.pipe((s*.332,.663,1.481),(s*.427,.663,1.481),.031,"steel",n=12)
        leg = m.joint("MortarLeg"+tag,foot)
        leg.lathe(foot,collar,[(0,.022),(.056,.026),(.61,.026),(.624,.029),
                  (.666,.029),(.669,.021),(.966,.021),(1,.022)],"olive",12)
        leg.pipe(Vector(foot).lerp(Vector(collar),.673),collar,.022,"steel",n=12)
        m.joint("MortarCollar"+tag,collar)
        cradle.pipe((0,.766,1.377),collar,.029,"alloy",n=12)
        cradle.pipe((s*.133,.748,1.377),(s*.133,.748,1.552),.017,"olive",n=10)
    m.hit("Turret",(0,.768,.98),(1.235,.486,1.235))


def commander(m):
    ring = m.joint("RoofTurret",CUPOLA)
    x,y,z = CUPOLA
    collar(m.body,x,z,DECK,y,.258,.427,"armor")
    collar(ring,x,z,y,1.982,.257,.395,"hull")
    ring.ring((x,1.883,z),.396,.013,"weld",n=40)
    for a,b in circle(16,pi/16):
        ring.stud((x+.411*a,1.868,z+.411*b),r=.012)
    for j in range(5):
        a = (j-2)*.713
        rot = rotation(y=-a*180/pi)
        u,v = x+.39*sin(a),z-.39*cos(a)
        ring.block((u,1.929,v),(.202,.068,.071),"trim",.009,rot,front="glass")
        ring.block((u,1.971,v),(.22,.024,.094),"panel",.006,rot)
    cover = m.joint("CommanderHatch",(x,2.004,z+.271))
    cover.pipe((x,1.979,z),(x,80*INCH,z),.295,"panel",n=40)
    cover.ring((x,2.012,z),.295,.009,"weld",n=32)
    cover.pipe((x-.093,2.004,z+.271),(x+.093,2.004,z+.271),.027,"armor",n=16)
    cover.handle((x,1.981,z-.151),.16,.041,.013,"trim",rotation(x=180))
    for a,b in circle(8):
        cover.stud((x+.218*a,1.983,z+.218*b),(0,-1,0),.011)
    foot = Vector((x,1.955,z-.355))
    x,y,z = GUN
    head = Vector((x,y-.08,z))
    ring.pipe(foot,head,.057,"armor",n=18)
    ring.pipe(foot.lerp(head,.19),foot.lerp(head,.405),.079,"grip",n=18)
    for s in SIDES:
        ring.bar(foot.lerp(head,.76),(x+s*.093,y-.013,z),.034,.046,"alloy",.005)
        ring.pipe((x+s*.067,y,z),(x+s*.127,y,z),.026,"steel",n=14)
    cradle = m.joint("RoofCradle",GUN)
    cradle.rounded((x,y-.078,z),(.21,.068,.271),"hull",.016)
    cradle.rounded((x-.202,y-.08,z-.009),(.164,.231,.34),"olive",.015)
    cradle.rounded((x-.202,y+.04,z-.009),(.177,.024,.355),"web",.009)
    cradle.handle((x-.206,y+.05,z-.001),.145,.031,.009,"alloy",rotation(y=90))
    for i in range(4):
        u = x-.142+i*.024
        cradle.pipe((u,y+.043,z-.063),(u,y+.043,z+.048),.01,"steel",n=7)
    gun = m.joint("RoofEmitter",(x,y,z-1.182))
    belt_gun(gun,GUN)
    gun.pipe((x+.051,y,z+.091),(x+.132,y,z+.091),.014,"steel")
    gun.pipe((x+.134,y,z+.074),(x+.134,y,z+.158),.019,"trim")
    for offset in (.511,.528,.544):
        gun.ring((x,y,z-offset),.026,.004,"trim",rotation(x=90),14)


def m1064():
    m = Assembly("Badger",dict(hull="b49c73",armor="9b845f",panel="bca578",grip="a58e66",
                  hub="af966c",rubber="292722",weld="948262",olive="56583b",canvas="796e50"))
    m.joint("Detail")
    hull(m)
    nose(m)
    roof(m)
    engine_deck(m)
    ramp(m)
    stowage(m)
    bay(m)
    mortar(m)
    commander(m)
    for tag,seat in dict(Driver=(-.749,.899,-1.24),Commander=(CUPOLA[0],1.164,CUPOLA[2]),
                         Gunner=(-.805,1.099,.418),Loader=(.805,1.099,.418)).items():
        m.joint("Seat"+tag,seat)
    breach(m,(.608,1.824,-1.362),.314)
    debris(m,1.247,2.361)
    assert abs(max(v[2] for v in m.parts["Emitter"].verts)-TIP[2])<.0001
    assert abs(min(v[2] for v in m.parts["RoofEmitter"].verts)-(GUN[2]-1.182))<.0001
    assert abs(max(v[1] for v in m.parts["RoofEmitter"].verts)-99.25*INCH)<.001
    assert abs(max(v[0] for v in m.body.verts)-HALF)<.0001
    assert abs(max(v[1] for v in m.parts["CommanderHatch"].verts)-80*INCH)<.001
    return m


def master():
    m1064().build(dust=.59,service=.83,
                  wear=[((-.738,1.179,1.921),(3.1,3.8,7.)),((.021,.535,2.039),(2.8,3.4,8.)),
                        ((-.306,-2.164,.691),(2.9,8.,4.)),((.657,-1.174,1.897),(6.,4.6,8.)),
                        ((-.689,-.374,1.879),(6.,4.,8.))],
                  fuel=[(s*1.043,-2.245,1.719) for s in SIDES],
                  exhaust=((.659,.25,1.901),(3.2,3.7,4.2)))
