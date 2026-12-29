"""PLA ZBL-08, two-man turret with the optional pair of exposed missile rails.

The roster and the garrison placard give 8 x 3 m and 3 + 7 places.
The roof is 2.10 m above the road. Axle stations, tyre size, rail angles,
seating and hinge locations are estimates from photographs in that envelope.
The garrison's later 08A shows the side profile, rear door and wheel centres.
The parade photos show the earlier turret and the loaded launchers.

Dimensions and general arrangement
https://weaponsystems.net/system/1199-ZBL08
https://commons.wikimedia.org/wiki/File:ZBL08A_fact_sheet_01.jpg
https://odin.t2com.army.mil/WEG/Asset/007e482d9ba53f0e2829dd1d01f1f0a7
https://warwheels.net/images/ChinesePLA_WheeledPersonnelCarriersMorgan.pdf#page=7
Front quarter, profile, rear and roof
https://commons.wikimedia.org/wiki/File:ZBL-08.jpg
https://commons.wikimedia.org/wiki/File:Xibu_zbl08_5.jpg
https://commons.wikimedia.org/wiki/File:Xibu_zbl08_4.jpg
https://commons.wikimedia.org/wiki/File:ZBL08A_4131_02.jpg
https://commons.wikimedia.org/wiki/File:ZBL08A_4131_03.jpg
https://www.sinaimg.cn/dy/slidenews/1_img/2009_40/493_489_226974.jpg
https://commons.wikimedia.org/wiki/File:ZPT-99_ZBL-08A_4131.jpg
"""
from math import cos, sin, pi

from mathutils import Vector
from armour import Assembly, SIDES, across, breach, circle, debris, rotation
from machines import studs


AXLES = (-2.57,-1.12,1.05,2.59)
HALF_TRACK = 1.22
RADIUS = .625
SECTION = .448
PIVOT = (0,2.155,.96)
GUN = (0,2.39,.182)
TIP = (0,GUN[1],-1.54)
DOOR = (.435,1.35,3.942)
DECK = rotation(x=-7.3)
FLANKS = tuple(zip(SIDES,"LR"))


def hollow(p,loops,tile):
    """Join both outside rims and the two inside rims around an opening."""
    n = len(loops[0])
    start = len(p.verts)
    for loop in loops:
        p.verts.extend(loop)
    for k in range(4):
        a,b = start+k*n,start+(k+1)%4*n
        for i in range(n):
            j = (i+1)%n
            p.face((a+i,a+j,b+j,b+i),tile)


def tread(p):
    """Broken centre ribs and interlocking shoulder blocks on the crown."""
    x,y,z = p.pivot
    centre = [(.004,-.027),(.046,-.053),(.081,-.022),(.08,.017),(.036,.044),(.004,.023)]
    shoulder = [(.089,-.023),(.13,-.035),(.179,-.024),(.185,.023),(.133,.041),(.09,.029)]
    for i in range(34):
        for side in SIDES:
            for strip,stagger in ((centre,0.),(shoulder,.48)):
                theta = 2*pi*(i+stagger+side*.22)/34
                def point(u,v,h):
                    r = RADIUS+h-max(u-.144,0)*.91
                    a = theta+v/RADIUS
                    return x+side*u,y+r*cos(a),z+r*sin(a)
                p.sweep([[point(u,v,h) for u,v in strip[::side]] for h in (-.033,0)],"rubber")


def wheel(p,s):
    x,y,z = p.pivot
    def axle(offset):
        return x+s*offset,y,z
    side = rotation(z=90)
    p.lathe(axle(-SECTION/2),axle(SECTION/2),
            [(0,.335),(.014,.47),(.053,.557),(.114,.591),(.179,.603),
             (.821,.603),(.886,.591),(.947,.557),(.986,.47),(1,.335)],"rubber",48)
    tread(p)
    for radius in (.353,.396,.521):
        p.ring(axle(.224 if radius<.5 else .208),radius,.005,"rubber",side,40)
    # Six scallops around a pressed dish. The dark barrel is visible behind it.
    p.lathe(axle(.198),axle(.242),[(0,.346),(.784,.346),(1,.335),(.963,.315),
            (.77,.298),(.65,.293),(.61,.228)],"coal",48)
    p.ring(axle(.238),.329,.008,"hub",side,48)
    outline = [(.00,.241),(.09,.249),(.151,.269),(.195,.312),(.5,.318),
               (.805,.312),(.849,.269),(.91,.249)]
    lip = [((i+u)*pi/3,r) for i in range(6) for u,r in outline]
    p.sweep([[(x+s*t,y+r*cos(a),z+r*sin(a)) for a,r in lip[::-s]] for t in (.219,.24)],"hub")
    p.lathe(axle(.236),axle(.271),[(0,.133),(.3,.137),(.58,.129),(.74,.11),(1,.101)],"hub",28)
    p.ring(axle(.267),.097,.007,"hub",side,24)
    p.pipe(axle(.267),axle(.279),.049,"hub",n=12)
    for a,b in circle(10,pi/10):
        q = (x+s*.241,y+.187*a,z+.187*b)
        p.pipe(q,(q[0]+s*.006,q[1],q[2]),.023,"alloy",n=10)
        p.stud((q[0]+s*.006,q[1],q[2]),(s,0,0),.017,"hub")
    for a,b in circle(6):
        p.stud((x+s*.27,y+.078*a,z+.078*b),(s,0,0),.01,"alloy")


def axles(m):
    for k,s in enumerate(SIDES):
        x = s*HALF_TRACK
        first = f"Wheel{k}0"
        wheel(m.joint(first,(x,RADIUS,AXLES[0])),s)
        for i,z in enumerate(AXLES):
            if i:
                m.copies.append((f"Wheel{k}{i}",first,(x,RADIUS,z),0))
            m.body.pipe((s*.589,.72,z),(x,RADIUS,z),.105,"coal",n=12)
            for dz in SIDES:
                m.body.bar((s*.597,.552,z+dz*.243),(s*1.092,.529,z),.046,.072,"alloy",.008)
            m.body.pipe((s*.942,.835,z),(s*.9,1.373,z+.151),.067,"coal",n=10)
        m.hit("Track"+"LR"[k],(x,RADIUS,(AXLES[-1]+AXLES[0])/2),
              (SECTION,2*RADIUS,AXLES[-1]-AXLES[0]+2*RADIUS))


def hull(m):
    p = m.body
    # Narrow keel, swimming bow and a real recess behind the troop door.
    # Keep the belly narrow behind the first two wheels for full steering lock.
    p.sweep([[(-r,.484,z),(-r,1.463,z),(r,1.463,z),(r,.484,z)] for z,r in
             ((-3.294,.638),(-.39,.638),(.188,.888),(1.72,.888))],"armor")
    across(p,-.888,.888,[(1.712,.484),(3.48,.484),(3.89,.735),(3.89,.768),(1.712,.768)],"armor")
    p.hull([(.484,2.08,.063,.024,0,-3.265),(1.285,2.813,.659,.055,0,-3.67),
            (1.422,2.887,.64,.068,0,-3.654)],"armor")
    p.hull([(1.387,2.918,5.668,.072,0,-1.115),(1.55,2.971,5.663,.067,0,-1.11),
            (1.93,2.807,4.545,.043,0,-.55),(2.10,2.736,3.219,.04,0,.114)],"hull")
    p.block((0,2.047,2.804),(2.733,.106,2.168),"hull",.026)
    p.block((0,1.992,3.825),(1.835,.049,.125),"armor",.009)
    for s in SIDES:
        # Deep central bay between the steering and fixed axle pairs.
        arch = []
        for i,z in enumerate(AXLES):
            if i==2:
                arch.extend([(-.286,.625),(.235,.625),(.235,1.033)])
            arch.extend([(z-.692,1.092),(z-.325,1.416),(z+.305,1.416),(z+.696,1.092)])
        arch.extend([(3.889,1.092),(3.889,1.589),(-3.262,1.549)])
        p.sweep([[(s*x,y,z) for z,y in arch[::s]] for x in (.886,1.5)],"hull")
        # Behind the turret the hull sides lean in toward the roof.
        p.hull([(1.57,.57,5.54,.014,s*1.215,1.12),
                (2.094,.44,5.363,.017,s*1.146,1.205)],"hull")
        across(p,s*.849,s*.991,[(1.72,.6),(3.534,.6),(3.89,.822),(3.89,2.034),(1.72,2.034)],"armor")
        p.block((s*.648,1.37,3.836),(.486,1.252,.106),"armor")
    # Tuck the lower chine inwards ahead of the first wheel.
    p.hull([(.742,2.29,.061,.022,0,-3.287),(1.275,2.975,.704,.038,0,-3.61),
            (1.56,2.995,.68,.044,0,-3.588)],"hull")
    p.pipe((0,2.086,.96),PIVOT,.822,"alloy",n=48)
    m.hit("Hull",(0,1.286,-.05),(2.985,1.608,7.88))
    m.hit("Engine",(.588,1.424,-2.015),(1.395,1.284,2.279))
    m.joint("Detail")


def bow(m):
    p = m.parts["Detail"]
    # Trim vane folded over the break in the glacis, with external links.
    vane = rotation(x=-18.7)
    p.rounded((0,1.732,-3.426),(2.117,.05,1.079),"panel",.015,vane,cut=.048)
    p.block((0,1.588,-3.924),(2.17,.055,.054),"armor",.01,vane)
    p.block((0,1.854,-3.151),(1.305,.03,.551),"grip",.015,vane)
    studs(p,(-.971,1.592,-3.959),(.971,1.592,-3.959),14,.012,"hub",(0,0,-1))
    p.rounded((0,1.423,-3.973),(1.632,.232,.054),"armor",.013)
    for s in SIDES:
        p.rounded((s*1.142,1.417,-3.961),(.47,.243,.059),"night",.018)
        for i in range(3):
            x = s*(.998+.143*i)
            p.pipe((x,1.417,-3.968),(x,1.417,-3.993),.068,"alloy",n=16)
            p.pipe((x,1.417,-3.992),(x,1.417,-4),.052,"silver",n=16)
            p.pipe((x,1.417,-3.999),(x,1.417,-4.006),.042,"amber" if i==2 else "lamp",n=16)
            p.ring((x,1.417,-4.004),.048,.006,"alloy",rotation(x=90),18)
        for i in range(8):
            x = s*(.919+.064*i)
            p.tube([(x,y,z) for y,z in ((1.302,-3.956),(1.338,-4.022),
                    (1.507,-4.022),(1.538,-3.957))],.009,"hub",6)
        p.bar((s*.361,1.532,-4.005),(s*.627,1.298,-4.005),.027,.023,"weld")
        p.handle((s*.626,.823,-3.524),.14,.087,.025,"alloy",rotation(x=-48))
        p.bar((s*.891,1.8,-3.252),(s*1.245,1.788,-3.151),.056,.045,"hub")
        p.pipe((s*1.3,1.814,-3.161),(s*1.457,1.675,-3.137),.026,"hub",n=10)
        p.pipe((s*1.451,1.675,-3.137),(s*1.526,1.415,-3.739),.022,"alloy",n=10)
        p.pipe((s*1.483,1.55,-3.431),(s*1.526,1.415,-3.739),.034,"hub",n=10)
        for z,y in ((-3.739,1.415),(-3.137,1.675)):
            p.pipe((s*1.395,y,z),(s*1.549,y,z),.055,"hub",cap="alloy",n=12)
        p.handle((s*1.228,1.796,-3.15),.19,.084,.013,"armor",vane)
        # Rear-view mirror and its two spring arms.
        for z in (-3.453,-3.289):
            p.tube([(s*1.312,1.657,z),(s*1.455,1.696,z),(s*1.633,1.706,-3.418),
                    (s*1.668,1.89,-3.418)],.015,"hub",7)
        mirror = rotation(-9,s*10)
        p.rounded((s*1.668,1.936,-3.432),(.159,.345,.098),"trim",.027,mirror)
        p.rounded((s*1.676,1.946,-3.388),(.13,.3,.018),"glass",.007,mirror)
        p.rounded((s*1.665,2.128,-3.485),(.158,.129,.114),"trim",.024,rotation(x=-33))
        p.rounded((s*1.665,2.155,-3.439),(.137,.101,.017),"glass",.007,rotation(x=-33))
    # Front right engine, long louvres and service hinge just ahead of the turret.
    p.rounded((.324,2.04,-2.054),(1.164,.062,1.203),"armor",.018,DECK)
    for j in range(2):
        x = .049+j*.55
        p.block((x,2.065,-2.057),(.51,.037,1.112),"night",.01,DECK)
        for i in range(20):
            z = -2.569+i*.054
            p.block((x,2.093+.128*(z+2.057),z),(.504,.021,.043),"hub",.005,rotation(x=22))
    for x in (-.22,.325,.869):
        p.block((x,2.093,-2.052),(.024,.022,1.156),"panel",.005,DECK)
    for x in (-.159,.788):
        p.handle((x,2.156,-1.631),.137,.041,.009,"hub",DECK)
        p.pipe((x-.086,2.029,-2.63),(x+.086,2.029,-2.63),.023,"hub",n=10)
    p.pipe((.845,2.097,-1.291),(.845,2.146,-1.291),.101,"armor",n=18)
    p.bar((.792,2.153,-1.291),(.898,2.153,-1.291),.019,.018,"hub")
    p.rounded((-.708,2.043,-1.978),(.681,.057,.69),"alloy",.016,DECK,cut=.113)
    lid = m.joint("DriverHatch",(-.708,2.102,-1.659))
    lid.rounded((-.708,2.071,-1.978),(.622,.086,.649),"panel",.022,DECK,cut=.094)
    lid.rounded((-.708,2.117,-1.974),(.536,.014,.532),"grip",.006,DECK,cut=.079)
    lid.handle((-.759,2.098,-2.162),.15,.048,.01,"hub",DECK)
    for s in SIDES:
        x = -.708+s*.196
        lid.pipe((x-.071,2.14,-1.669),(x+.071,2.14,-1.669),.034,"hub",n=10)
    for i in (-1,0,1):
        x,z = -.708+.222*i,-2.402+abs(i)*.047
        p.block((x,2.046,z),(.202,.112,.129),"armor",.012,rotation(0,-i*14),front="glass")
        p.block((x,2.105,z-.013),(.211,.018,.167),"panel",.008,rotation(0,-i*14))


def registration(p,side):
    """2101 from the exercise photo, on the sloped flank or flat door."""
    glyphs = {
        "2":[(-6,-11),(6,-11),(6,-7),(-1,-7),(6,2),(6,8),(3,11),
             (-3,11),(-6,8),(-6,4),(-2,4),(-2,7),(2,7),(2,4),(-6,-7)],
        "1":[(-2,-11),(3,-11),(3,11),(-1,11),(-5,7),(-5,2),(-2,5)],
        "0":[(-6,-8),(-3,-11),(3,-11),(6,-8),(6,8),(3,11),(-3,11),(-6,8)],
    }
    for i,digit in enumerate("2101"):
        def place(u,v,h):
            u += 16*(i-1.5)+v*.115
            if not side:
                return .0067*u,1.256+.0067*v,3.998+h
            y = 1.821+.011*v
            return side*(1.515-(y-1.57)*.252+h),y,1.27-side*.011*u
        if digit!="0":
            p.sweep([[place(u,v,h) for u,v in reversed(glyphs[digit])] for h in (0,.002)],"ink")
            continue
        # A true hole in the number leaves the camouflaged plate visible.
        hollow(p,[[place(u*w,v*h,depth) for u,v in glyphs[digit]] for w,h,depth in
                  ((1,1,0),(1,1,.002),(.4,.676,.002),(.4,.676,0))],"ink")


def flanks(m):
    p = m.parts["Detail"]
    # The long belt of appliqué leans in above the line of the arches.
    for s in SIDES:
        angle = rotation(z=s*14.15)
        def surface(y,z,stand=.0):
            return (s*(1.498-(y-1.57)*.252+stand),y,z)
        for a,b in ((-1.452,-.482),(-.473,.665),(.674,1.876),(1.885,2.836),(2.845,3.876)):
            z = (a+b)/2
            p.block(surface(1.829,z),(.028,.518,b-a),"panel",.006,angle)
            for h in (1.632,2.019):
                studs(p,surface(h,a,.015),surface(h,b,.015),3,.014,"hub",(s,.24,0))
            for end in (a+.051,b-.051):
                p.stud((s*1.5,1.464,end),(s,0,0),.014,"hub")
        registration(p,s)
        for i,z in enumerate((-1.218,.324,2.343)):
            if s>0 and i==0:
                continue
            p.rounded(surface(1.864,z,.016),(.037,.278,.537),"armor",.015,angle)
            for dz in SIDES:
                p.pipe((s*1.408,2.037,z+dz*.208),(s*1.499,2.037,z+dz*.208),.037,"hub",n=10)
            p.tube([(s*x,y,z+dz) for x,y,dz in ((1.461,2.039,-.208),(1.516,1.785,-.208),
                    (1.525,1.759,-.189),(1.525,1.759,.189),(1.516,1.785,.208),
                    (1.461,2.039,.208))],.014,"hub",7)
        for z in (-1.843,1.817):
            p.rounded((s*1.503,1.16,z),(.025,.051,.109),"alloy",.008)
            p.block((s*1.518,1.16,z),(.013,.029,.084),"amber",.005)
        for z in (-2.67,-2.16,-1.69):
            p.stud((s*1.501,1.485,z),(s,0,0),.014,"hub")
        for z in (-.193,.148):
            studs(p,(s*1.501,.647,z),(s*1.501,1.394,z),4,.014,"hub",(s,0,0))
        p.rounded((s*1.501,.744,-.02),(.028,.071,.395),"grip",.01)
        p.handle((s*1.496,.866,-.025),.283,.048,.013,"hub",rotation(y=90,z=-s*90))
        for z in (-1.132,2.28,3.482):
            p.handle((s*1.213,2.097,z),.182,.046,.012,"hub",rotation(y=90))
    # Only the powerpack side has the paired cooling grilles.
    for z,span,y in ((-1.659,.957,1.782),(-.874,.557,1.862)):
        base = 1.516-(y-1.57)*.252
        p.block((base,y,z),(.027,.222,span),"coal",.008,rotation(z=14.15))
        for i in range(5):
            dy = (i-2)*.044
            p.block((base+.013-.252*dy,y+dy,z),(.024,.022,span),"hub",.006,rotation(z=29))
        for i in range(9):
            p.block((base+.024,y,z+(i-4)*span*.113),(.015,.214,.015),"armor",.005,rotation(z=14.15))
    p.block((1.413,1.857,3.444),(.028,.326,.816),"coal",.006,rotation(z=14.15))
    for i in range(16):
        p.block((1.436,1.857,3.444+(i-7.5)*.05),(.039,.327,.023),"hub",.005,rotation(z=14.15))


def propeller(p,s):
    x,y = s*1.196,.878
    front,back = 3.529,3.829
    # An open duct with four stays. Keep the hub and twisted blades visible.
    p.pipe((x,y,front-.01),(x,y,front+.011),.232,"night",n=32)
    # Four closed loops form both walls and the two lips of the nozzle.
    for radius,z in ((.23,front),(.232,back)):
        p.ring((x,y,z),radius,.012,"hub",rotation(x=90),32)
    hollow(p,[[(x+r*a,y+r*b,z) for a,b in circle(32)] for r,z in
              ((.238,front),(.238,back),(.219,back),(.219,front))],"hub")
    p.pipe((x,y,front),(x,y,back+.015),.049,"alloy",tip=.033,n=14)
    for a,b in circle(4):
        p.bar((x,y,back),(x+.227*a,y+.227*b,back),.016,.019,"hub")
    for i,(a,b) in enumerate(circle(5)):
        p.rounded((x+.116*a,y+.116*b,3.693),(.183,.091,.019),"alloy",.008,
                  rotation(29,0,i*72),cut=.024)


def stern(m):
    p = m.parts["Detail"]
    # Single door hinged on the right, with a separate folding stirrup.
    door = m.joint("DoorL",DOOR)
    door.rounded((0,1.381,3.946),(.849,1.273,.102),"panel",.036,cut=.055)
    registration(door,0)
    door.rounded((0,1.377,3.888),(.769,1.154,.028),"armor",.012,cut=.049)
    door.rounded((0,1.707,3.992),(.383,.342,.042),"armor",.017)
    door.block((0,1.801,4.004),(.212,.091,.033),"hub",.01)
    door.block((0,1.804,4.022),(.16,.053,.011),"glass",.004)
    door.pipe((0,1.627,3.983),(0,1.627,4.033),.077,"hub",n=16)
    door.pipe((0,1.627,4.028),(0,1.627,4.04),.056,"alloy",cap="armor",n=16)
    handhold = rotation(z=90) @ rotation(x=90)
    door.handle((-.322,1.291,3.992),.218,.062,.016,"hub",handhold)
    door.handle((-.294,1.267,3.883),.172,.059,.013,"hub",rotation(x=-90))
    for y in (.995,1.35,1.791):
        door.block((.379,y,3.983),(.145,.065,.046),"hub",.011)
        door.pipe((DOOR[0],y-.036,DOOR[2]),(DOOR[0],y+.036,DOOR[2]),.04,"armor",n=12)
        for h in (y-.059,y+.059):
            p.block((.491,h,3.915),(.142,.044,.081),"armor",.008)
            p.pipe((DOOR[0],h-.021,DOOR[2]),(DOOR[0],h+.021,DOOR[2]),.032,"hub",n=12)
    step = m.joint("Step_Detail",(0,.69,3.986))
    step.tube([(x,y,3.986) for x,y in ((-.205,.69),(-.205,.439),(-.177,.412),(.177,.412),
              (.205,.439),(.205,.69))],.018,"hub",8)
    for i in range(5):
        step.block((0,.435+i*.019,3.986),(.397,.012,.026),"grip",.004)
    p.block((0,.779,3.024),(1.694,.024,1.718),"grip",.009)
    for s,tag in FLANKS:
        propeller(p,s)
        p.pipe((s*.173,.69,3.986),(s*.231,.69,3.986),.03,"alloy",n=10)
        p.bar((s*.203,.69,3.986),(s*.203,.728,3.845),.045,.033,"armor")
        p.rounded((s*1.316,1.239,3.893),(.308,.18,.051),"coal",.011)
        for i in range(3):
            x = s*(1.227+.083*i)
            p.pipe((x,1.239,3.908),(x,1.239,3.933),.042,("red","lamp","red")[i],n=12)
        for i in range(6):
            x = s*(1.177+.056*i)
            p.tube([(x,1.135,3.884),(x,1.166,3.95),(x,1.315,3.95),(x,1.335,3.884)],.009,"hub",6)
        p.block((s*.797,.974,3.933),(.138,.126,.112),"armor",.023)
        p.ring((s*.797,.976,4.013),.061,.019,"alloy",rotation(x=90),16)
        p.tube([(s*x,y,3.989) for x,y in ((.797,.984),(.86,1.239),(.898,1.789),
                (.876,2.04),(.78,2.106),(.406,2.095),(0,2.067))],.02,"web",9)
        for x,y in ((.845,1.185),(.818,2.067),(.272,2.087)):
            p.block((s*x,y,3.963),(.053,.085,.134),"hub",.011)
        p.handle((s*.707,1.406,3.889),.222,.063,.017,"hub",handhold)
        p.rounded((s*.558,2.102,3.06),(.789,.029,.949),"alloy",.011,cut=.068)
        hatch = m.joint("DeckHatch"+tag,(s*.926,2.119,3.06))
        hatch.rounded((s*.558,2.129,3.06),(.749,.049,.889),"armor",.017,cut=.068)
        hatch.rounded((s*.558,2.155,3.06),(.635,.012,.759),"grip",.005,cut=.043)
        hatch.handle((s*.327,2.16,2.775),.163,.029,.009,"hub",rotation(y=90))
        for z in (2.79,3.33):
            hatch.pipe((s*.927,2.13,z-.059),(s*.927,2.13,z+.059),.026,"hub",n=10)
            hatch.block((s*.886,2.154,z),(.109,.032,.073),"hub",.008)
        p.handle((s*.574,2.098,3.695),.179,.053,.012,"hub")
    for i in range(7):
        s = SIDES[i%2]
        x,z = s*.633,1.952+(i//2)*.494
        p.rounded((x,1.039,z),(.397,.086,.429),"canvas",.028)
        p.rounded((s*.816,1.328,z),(.075,.534,.417),"canvas",.029)
        p.bar((s*.754,1.023,z),(s*.821,.789,z),.044,.044,"hub")
        m.joint("SeatPassenger"+str(i),(x,1.082,z))


def stations(m,p):
    for s,side in FLANKS:
        tag = "Missile"+side
        x = s*1.036
        p.pipe((s*.802,2.393,1.04),(x,2.393,1.04),.113,"hub",n=16)
        rail = m.joint(tag+"Cradle",(x,2.393,1.04))
        rail.rounded((x,2.424,.987),(.177,.083,1.078),"armor",.012)
        rail.pipe((x,2.393,1.04),(x+s*.111,2.393,1.04),.09,"hub",cap="armor",n=18)
        rail.pipe((x+s*.107,2.393,1.04),(x+s*.123,2.393,1.04),.043,"alloy",n=10)
        for dx in SIDES:
            rail.block((x+dx*.055,2.466,.983),(.026,.048,1.063),"hub",.006)
        for z in (.622,1.376):
            rail.rounded((x,2.473,z),(.177,.067,.088),"alloy",.008)
            for dx in SIDES:
                rail.stud((x+dx*.059,2.505,z),r=.012,tile="hub")
        tip = (x,2.554,.256)
        missile = m.joint(tag,tip)
        missile.lathe((x,2.554,1.43),tip,[(0,.057),(.09,.064),(.645,.064),(.768,.066),
                      (.848,.046),(.9,.021),(.956,.01),(1,.009)],"olive",20,top="trim")
        for z in (.587,1.174,1.383):
            missile.ring((x,2.554,z),.064,.004,"hub",rotation(x=90),18)
        missile.pipe((x,2.554,1.414),(x,2.554,1.447),.044,"alloy",cap="night",n=16)
        for i in range(4):
            rot = rotation(z=i*90+45)
            axis = Vector((x,2.554,1.226))
            missile.rounded(axis+rot @ Vector((0,.091,0)),(.009,.086,.306),"olive",
                            .003,rot,cut=.004)
        bank = m.joint("Smoke"+side,(s*.78,2.556,.025))
        bank.rounded((s*.617,2.341,.282),(.39,.245,.144),"armor",.018,rotation(0,-s*36))
        for h in range(2):
            for i in range(3):
                a = Vector((s*(.488+i*.09),2.269+h*.103,.235+i*.069))
                aim = Vector((s*(.186+i*.018),.179+h*.014,-.301))
                bank.lathe(a,a+aim,[(0,.052),(.168,.052),(.2,.042),(.85,.042),
                           (.87,.049),(.984,.049),(1,.041)],"hub",14,top="alloy")
                bank.pipe(a+aim*.997,a+aim*1.013,.028,"armor",cap="coal",n=14)
                bank.stud(a+aim*1.012,aim.normalized(),.009,"hub")


def basket(p):
    p.rounded((0,2.419,1.93),(1.404,.034,.47),"hub",.008,cut=.133)
    path = [(-.802,1.494),(-.802,1.951),(-.654,2.176),(.654,2.176),(.802,1.951),(.802,1.494)]
    for y in (2.436,2.556,2.706):
        p.tube([(x,y,z) for x,z in path],.013,"hub",7)
    for (x,z),(u,v),steps in zip(path,path[1:],(4,2,12,2,4)):
        for i in range(steps):
            a,b = x+(u-x)*i/steps,z+(v-z)*i/steps
            p.pipe((a,2.435,b),(a,2.705,b),.009,"hub",n=6)
    for s in SIDES:
        p.bar((s*.569,2.24,1.661),(s*.569,2.43,2.147),.031,.031,"hub")
        p.rounded((s*.336,2.532,1.947),(.554,.205,.28),"canvas",.059,rotation(y=s*4))
        for dx in SIDES:
            x = s*.336+dx*.155
            p.tube([(x,y,z) for y,z in ((2.438,2.081),(2.571,2.09),(2.635,2.041),
                    (2.642,1.858),(2.58,1.786),(2.454,1.814))],.014,"web",6)


def cannon(m):
    q = m.joint("Cradle",GUN)
    q.pipe((-.267,GUN[1],GUN[2]),(.267,GUN[1],GUN[2]),.176,"hub",n=24)
    q.rounded((0,2.39,.056),(.375,.269,.508),"armor",.048)
    q.rounded((0,2.39,-.169),(.248,.231,.124),"hub",.017)
    for s in SIDES:
        q.pipe((s*.249,2.39,.182),(s*.299,2.39,.182),.11,"armor",cap="hub",n=20)
        studs(q,(s*.119,2.524,-.133),(s*.119,2.524,.219),4,.012,"hub")
    # The thin 30 mm tube recoils inside the open four-rail support.
    barrel = m.joint("Emitter",TIP)
    barrel.lathe(GUN,TIP,[(0,.061),(.19,.061),(.236,.043),(.275,.041),(.32,.033),
                 (.914,.027),(.94,.037),(.997,.037),(1,.029)],"alloy",24,top="coal")
    barrel.pipe((0,2.39,-1.536),TIP,.015,"night",n=18)
    for z in (-.371,-.693,-1.403):
        barrel.ring((0,2.39,z),.037,.005,"alloy",rotation(x=90),16)
    for a,b in circle(4,pi/4):
        q.pipe((a*.116,2.39+b*.116,-.174),(a*.083,2.39+b*.083,-1.473),.012,"hub",n=8)
    for z in (-.292,-.642,-.947,-1.248,-1.453):
        span = .085+.018*z
        for x,y in circle(4):
            q.block((x*span,2.39+y*span,z),(.019+2*abs(y)*span,.019+2*abs(x)*span,.022),"hub",.005)
    q.pipe((0,2.39,-1.439),(0,2.39,-1.474),.072,"hub",n=8)
    q.pipe((0,2.39,-1.469),(0,2.39,-1.479),.045,"alloy",cap="coal",n=14)
    q.rounded((.176,2.39,-.093),(.114,.129,.229),"armor",.014)
    coax = m.joint("CoaxEmitter",(.188,2.39,-.317))
    coax.lathe((.188,2.39,.025),coax.pivot,[(0,.028),(.65,.028),(.71,.017),
               (.914,.017),(1,.022)],"alloy",12,top="night")


def turret(m):
    p = m.joint("Turret",PIVOT)
    p.hull([(2.154,1.821,1.63,.285,0,.954),(2.222,1.972,1.793,.349,0,.943),
            (2.70,1.568,1.437,.25,0,1.051)],"armor",top="hull")
    m.hit("Turret",(0,2.436,.949),(1.942,.575,1.776))
    d = m.joint("Turret_Detail",PIVOT)
    basket(d)
    for s,tag in zip(SIDES,("Gunner","Commander")):
        x = s*.379
        p.pipe((x,2.691,1.084),(x,2.751,1.084),.31,"panel",n=28)
        d.ring((x,2.755,1.084),.279,.014,"alloy",n=32)
        lid = m.joint(tag+"Hatch",(x,2.757,1.36))
        lid.lathe((x,2.742,1.084),(x,2.805,1.084),[(0,.28),(.73,.279),(1,.249)],"hull",32)
        lid.pipe((x,2.802,1.084),(x,2.811,1.084),.212,"grip",n=30)
        lid.handle((x,2.81,.964),.186,.049,.01,"hub")
        for dx in SIDES:
            u = x+dx*.092
            lid.pipe((u-.043,2.76,1.36),(u+.043,2.76,1.36),.033,"hub",n=12)
            lid.bar((u,2.76,1.355),(u,2.796,1.257),.044,.03,"armor")
        for i in range(4):
            a = s*(46+i*29)
            rot = rotation(y=-a)
            mid = Vector((x,2.734,1.084))+rot @ Vector((0,0,-.335))
            d.block(mid,(.146,.092,.081),"hub",.01,rot,front="glass")
            d.block(mid+Vector((0,.05,0)),(.158,.016,.093),"armor",.007,rot)
        d.rounded((s*.674,2.648,1.545),(.171,.119,.162),"hub",.017)
        d.lathe((s*.674,2.692,1.545),(s*.674,2.882,1.545),
                [(0,.048),(.51,.037),(.61,.022),(.78,.031),(1,.015)],"alloy",12)
        d.pipe((s*.674,2.87,1.545),(s*.674,4.167,1.545),.008,"alloy",tip=.004,n=7)
        d.handle((s*.526,2.692,.626),.162,.07,.017,"hub",rotation(y=90))
        d.rounded((s*.285,2.651,.348),(.164,.079,.094),"armor",.012,rotation(7),side={(1,0):"glass"})
        d.bar((s*.288,2.272,.064),(s*.288,2.634,.299),.031,.037,"weld")
    sight = m.joint("Sight",(-.339,2.694,.623))
    sight.rounded((-.339,2.811,.623),(.269,.24,.247),"hub",.025)
    sight.block((-.339,2.836,.498),(.209,.149,.036),"alloy",.008,rotation(x=8),front="glass")
    sight.rounded((-.339,2.928,.593),(.292,.032,.311),"armor",.009)
    d.pipe((.346,2.693,.614),(.346,2.852,.614),.094,"armor",n=14)
    d.pipe((.346,2.842,.617),(.346,2.842,.496),.079,"hub",cap="glass",n=14)
    cannon(m)
    stations(m,p)


def zbl08():
    m = Assembly("ChinaIFV",dict(hull="585d41",armor="51573d",panel="5c6145",hub="4a503d",
                                 grip="565a40",weld="4e533b",canvas="6a6b50",ink="e3dfc5"),
                 camo=("494634","323629","ba9673"))
    hull(m)
    axles(m)
    bow(m)
    flanks(m)
    stern(m)
    turret(m)
    for name,pivot in dict(Driver=(-.708,1.158,-1.978),Gunner=(-.379,1.846,1.084),
                           Commander=(.379,1.846,1.084)).items():
        m.joint("Seat"+name,pivot)
    m.joint("TailLight",(1.393,1.239,3.933))
    breach(m,(.404,2.08,-1.638),.5)
    debris(m,1.495,3.765)
    return m


def master():
    # Surface fields use Blender +Y toward the bow.
    zbl08().build(broken=.8,service=.70,dust=.41,wear=[((s*.379,-1.084,2.755),(2.37,2.37,6.)) for s in SIDES]+
                  [((-.708,1.978,2.056),(2.58,2.41,6.)),((0,-3.958,.762),(2.5,6.,3.))],
                  fuel=[(.845,1.291,2.112)],exhaust=((1.473,1.585,1.789),(4.,2.,4.)))
