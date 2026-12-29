"""K-53949 Typhoon-K, four-door Arbalet-DM carrier as shown at Army 2016.

Base envelope, running gear and crew
https://www.army-guide.com/eng/product.php?printmode=1&prodID=5126
https://roe.ru/pdfs/pdf_4453.pdf#page=2
https://business.michelin.co.uk/tyres/michelin-x-force-z-zl-xzl-xzl-plus
https://trucksreview.ru/kamaz/kamaz-53949-tajfun-k.html
Axle and wheel spacing from the dimensioned drawing of the reconnaissance fit
https://www.gruzovikpress.ru/article/2555-razvedyvatelnaya-mashina-tayfun-k-4h4-kamaz-53949-importozameshchenie-gotovo-k-marshu/Images/17.jpg
https://www.zr.ru/content/articles/978328-sravnenie-broneavtomobiley/
Front, quarter, profile, rear and cabin photographs, Vitaly V. Kuzmin et al.
https://commons.wikimedia.org/wiki/File:Army2016-437.jpg
https://commons.wikimedia.org/wiki/File:Army2016-438.jpg
https://commons.wikimedia.org/wiki/File:Army2016-439.jpg
https://commons.wikimedia.org/wiki/File:Army2016-440.jpg
https://commons.wikimedia.org/wiki/File:KamAZ_53949_Typhoon-K_inside_Army-2018.jpg
Station. No smoke bank is visible on the four matching pictures above.
https://commons.wikimedia.org/wiki/File:БМДУ_Арбалет-ДМ.jpg
https://commons.wikimedia.org/wiki/File:VDayRehearsal05052016-03.jpg
https://www.armyrecognition.com/focus-analysis-conflicts/army/defence-security-industry-technology/victory-parade-rehearsal-in-alabino-unveils-new-russian-army-equipment
"""
from math import cos, sin, pi, radians

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs

# Metres, x to vehicle right, y up, -z forward. Stowed stair and front fairlead
# are included in the road length. Mirrors and station lie outside the box.
FRONT,REAR = -3.322,3.438
AXLES = (-1.9,1.9)
GAUGE = 1.032
RADIUS = .629
ROOF = 2.84
PIVOT = (0,2.911,.48)
GUN = (0,3.435,.397)
TIP = (0,GUN[1],-.814)
DOORS = (("CabDoor",-1.181,-.227),("SideDoor",-.167,.752))
PASSENGERS = (.322,1.038,1.688,2.364)


def slab(p,x,width,profile,tile):
    p.sweep([[(u,y,z) for y,z in profile] for u in (x-width/2,x+width/2)],tile)


def tread(p,s,x,z):
    # XZL shoulder blocks stagger against the centre chevrons. The tread,
    # including its corners, sets the rolling radius on the suspension rig.
    for i in range(32):
        for j in SIDES:
            for u,angle,w,d,shift in ((.127,13,.087,.078,.12),(.043,26,.082,.065,.36)):
                t = (i+j*shift)*2*pi/32
                rot = rotation(x=t*180/pi) @ rotation(y=j*angle)
                corner = (w/2-.009)*sin(radians(angle))+d/2*cos(radians(angle))
                r = (RADIUS**2-corner**2)**.5-.024
                p.block((x+s*u*j,RADIUS+r*cos(t),z+r*sin(t)),(w,.048,d),"rubber",.009,rot)


def tyres(m):
    for s,side in zip(SIDES,"LR"):
        x = s*GAUGE
        for i,z in enumerate(AXLES):
            p = m.joint(f"Wheel{int(s>0)}{i}",(x,RADIUS,z))
            def at(u):
                return (x+s*u,RADIUS,z)
            p.lathe(at(-.194),at(.194),[(0,.292),(.025,.489),(.06,.564),(.104,.597),
                    (.4,.602),(.6,.602),(.896,.597),(.94,.564),(.975,.489),
                    (1,.412),(.996,.342),(.979,.319),(.98,.286)],"rubber",48)
            tread(p,s,x,z)
            p.lathe(at(-.205),at(.204),[(0,.303),(.942,.318),(.993,.315),(1,.305),
                    (1,.292),(.97,.28),(.91,.253),(.9,.223),(.925,.191),
                    (.941,.169)],"hub",40)
            for r,u,d in ((.332,.193,.006),(.355,.192,.005),(.513,.18,.005),(.541,.173,.004)):
                p.ring(at(u),r,d,"rubber",rotation(z=90),40)
            p.lathe(at(.172),at(.216),[(0,.191),(.23,.188),(.37,.158),(.9,.149),
                    (1,.145),(1,.129),(.86,.115)],"alloy",24,top="hub")
            p.pipe(at(.204),at(.225),.031,"hub",n=12)
            for n,r,u,d in ((16,.216,.167,.014),(10,.159,.184,.019),(10,.121,.207,.011)):
                for a,b in circle(n,pi/n):
                    q = (x+s*u,RADIUS+a*r,z+b*r)
                    p.pipe(q,(q[0]+s*d*.48,q[1],q[2]),d*1.3,"ink",n=9)
                    p.stud((q[0]+s*d*.39,q[1],q[2]),(s,0,0),d,"hub")
            p.tube([(x+s*.162,RADIUS+.235,z),(x+s*.199,RADIUS+.217,z),
                    (x+s*.223,RADIUS+.113,z),(x+s*.216,RADIUS+.019,z)],.008,"ink")
            m.body.pipe((s*.433,.631,z),(s*.861,.629,z),.095,"alloy",n=12)
        m.hit("Track"+side,(x,RADIUS,0),(.388,RADIUS*2,AXLES[1]-AXLES[0]+RADIUS*2))


def hull(m):
    p = m.body
    # The protected floor narrows under the cabin, between the independent
    # suspension units. Full-height apertures are cut between the pillars.
    p.hull([(.433,.622,5.384,.078,0,-.077),(.752,.932,5.741,.121,0,-.118),
            (.957,.944,5.684,.119,0,-.104)],"armor")
    p.rounded((0,1.091,-.073),(2.258,.293,2.336),"armor",.036)
    p.rounded((0,1.177,1.973),(1.398,.554,2.174),"armor",.028)
    p.rounded((0,1.225,1.934),(1.47,.126,2.294),"trim",.019)
    p.rounded((0,2.678,.96),(2.25,.126,4.274),"hull",.028)
    p.hull([(2.715,2.255,4.332,.096,0,.941),(2.803,1.986,4.169,.059,0,.941)],"hull")
    p.rounded((0,ROOF-.028,.976),(1.98,.056,4.06),"panel",.018)
    for s in SIDES:
        p.rounded((s*1.044,1.94,-.173),(.139,1.418,.088),"armor",.009)
        p.rounded((s*.975,2.068,1.969),(.312,1.167,2.385),"hull",.017)
        p.rounded((s*1.025,1.351,.897),(.204,.349,.268),"hull",.013)
        p.rounded((s*1.112,1.033,-.027),(.216,.11,2.412),"skirt",.015)
        p.rounded((s*1.14,.704,-.044),(.166,.044,2.119),"armor",.008)
        # Sloped rear shoulders carry two separate tanks below the lockers.
        p.hull([(1.247,.482,.455,.031,s*.679,2.913),(1.682,.658,.724,.025,s*.79,2.844),
                (2.665,.658,.726,.025,s*.79,2.844)],"hull")
        p.hull([(.64,.616,.271,.038,s*.776,3.003),(.998,.738,.424,.047,s*.822,2.956),
                (1.262,.754,.509,.047,s*.828,2.945),(1.302,.706,.457,.041,s*.832,2.945)],"panel")
        # Faceted wheel houses, each open to the bottom.
        slab(p,s*.971,.597,[(1.539,-1.548),(1.507,-2.337),(1.419,-2.581),
             (1.108,-2.734),(1.111,-2.935),(1.587,-2.831),(1.814,-2.521),
             (1.923,-1.397),(.974,-1.121),(.963,-1.214)][::-1],"skirt")
        slab(p,s*1.006,.522,[(1.542,1.366),(.953,.994),(.96,.611),
             (1.698,1.117),(1.795,1.224),(1.835,1.38),
             (1.852,2.727),(1.536,2.731)][::-1],"skirt")
    m.hit("Hull",(0,1.758,.831),(2.279,2.137,4.582))
    m.hit("Engine",(0,1.313,-2.225),(1.716,1.244,1.794))


def nose(m):
    p = m.body
    # The hood shoulders sweep down to a clipped grille above the winch.
    p.hull([(.86,.929,1.816,.151,0,-2.125),(1.45,.978,1.796,.047,0,-2.111),
            (1.516,1.8,1.809,.098,0,-2.111),
            (1.82,1.606,1.804,.154,0,-2.106)],"armor")
    def section(z,w,y):
        return [(x,h,z) for x,h in ((-w,1.588),(-w,y-.134),(.166-w,y),
                 (w-.166,y),(w,y-.134),(w,1.588))]
    p.sweep([section(-3.04,1.126,1.804),section(-2.913,1.165,1.889),
             section(-1.417,1.107,2.046),section(-1.24,1.099,2.046)],"hull")
    p.hull([(.721,1.967,.414,.058,0,-2.892),(1.018,2.54,.497,.103,0,-2.896),
            (1.264,2.54,.489,.108,0,-2.889)],"armor")
    p.rounded((0,1.114,-3.154),(.547,.277,.149),"alloy",.025)
    p.hull([(1.203,1.397,.062,.015,0,-3.056),(1.679,1.565,.058,.015,0,-3.056),
            (1.753,1.411,.058,.018,0,-3.056)],"trim",top="alloy")
    # Armoured split windscreen leans back towards the driver's hatch.
    slab(p,0,2.181,[(2.032,-1.59),(1.226,-1.267),(1.226,-1.131),
                     (2.622,-1.131),(2.688,-1.262)],"hull")
    for s in SIDES:
        p.rounded((s*.501,2.357,-1.453),(.986,.523,.121),"armor",.021,rotation(x=26))
        p.rounded((s*.501,2.365,-1.484),(.945,.465,.093),"ink",.015,rotation(x=26))
        p.rounded((s*.501,2.37,-1.501),(.908,.419,.069),"glass",.017,rotation(x=26))
        p.rounded((s*.978,1.464,-2.957),(.363,.264,.17),"trim",.028)
    p.rounded((0,2.697,-1.381),(2.159,.05,.398),"armor",.012,rotation(x=7))


def undercarriage(p):
    for s in SIDES:
        for z in AXLES:
            for t in SIDES:
                p.bar((s*.298,.532,z+t*.26),(s*.678,.554,z+t*.047),.061,.047,"alloy")
                p.tube([(s*.332,.592,z+t*.196),(s*.461,.761,z+t*.176),
                        (s*.556,.82,z+t*.202)],.026,"ink")
            p.pipe((s*.449,.732,z),(s*.662,.559,z),.057,"alloy",n=10)
            for i in range(6):
                x = s*(.469+.033*i)
                p.pipe((x,.63,z),(x+s*.019,.63,z),.116-i*.003,"rubber",n=10)
        for z in (-1.03,-.05,.955):
            p.tube([(s*1.102,1.025,z),(s*1.094,.807,z),(s*1.122,.731,z),
                    (s*1.189,.709,z)],.023,"alloy",8)
        for i in range(35):
            p.block((s*1.145,.727,i*.059-.994),(.137,.009,.014),"grip")
        p.rounded((s*1.182,1.036,-.046),(.101,.054,2.335),"hull",.009)
        p.rounded((s*1.129,1.148,-.08),(.027,.183,2.048),"panel",.011)
        studs(p,(s*1.138,1.166,-1.067),(s*1.138,1.166,.913),12,.013,"hub",(s,0,0))
        p.rounded((s*1.106,1.239,-.119),(.102,.023,2.094),"ink",.005)
        # Pressed-in ribs in the mudguards, with the return bent under the lip.
        for path in (((1.198,-2.831),(1.514,-2.719),(1.67,-2.535),
                      (1.796,-1.596),(1.75,-1.501),(1.614,-1.432),(1.056,-1.195)),
                     ((1.007,.819),(1.604,1.22),(1.692,1.305),(1.719,1.447),
                      (1.731,2.454),(1.691,2.54),(1.603,2.631),(1.542,2.663))):
            p.tube([(s*(1.238 if i in (0,len(path)-1) else 1.259),y,z)
                    for i,(y,z) in enumerate(path)],.027,"skirt",8)
        p.rounded((s*1.03,1.381,2.698),(.411,.453,.044),"rubber",.014)
        studs(p,(s*.827,1.55,2.723),(s*1.229,1.55,2.723),5,.013,"hub")
        p.rounded((s*1.112,1.142,-1.239),(.313,.394,.046),"rubber",.012,rotation(x=-11))
    p.rounded((0,.836,-.312),(.749,.301,1.255),"ink",.045)
    p.pipe((-.437,.789,.705),(-.909,.789,.705),.091,"steel",n=16)
    p.lathe((-.888,.789,.705),(-1.012,.789,.705),
            [(0,.081),(.972,.081),(1,.076),(1,.062),(.32,.062)],"alloy",16,top="night")


def grille(p):
    # Two sets of stamped diagonals, clipped to the tapered radiator aperture.
    low,high = 1.253,1.696
    slope = .072/(high-low)
    p.hull([(low-.009,1.307,.035,.008,0,-3.086),
            (high+.009,1.456,.035,.008,0,-3.086)],"night")
    for s in SIDES:
        depth = -3.108+s*.003
        for i in range(-12,9):
            # x in metres = s * (offset + rise * .74)
            offset = i*.09
            a = max(0,(-.641-offset)/(.74+slope))
            b = min(high-low,(.641-offset)/(.74-slope))
            if b-a>.008:
                p.bar((s*(offset+a*.74),low+a,depth),(s*(offset+b*.74),low+b,depth),
                      .013,.017,"alloy",.002)
        p.bar((s*.664,1.217,-3.101),(s*.755,1.702,-3.101),.061,.057,"hub",.009)
        p.bar((s*.751,1.697,-3.1),(s*.694,1.739,-3.1),.053,.05,"hub",.007)
        studs(p,(s*.667,1.243,-3.129),(s*.747,1.689,-3.129),4,.012,"ink",(0,0,-1))
    for y,w in ((1.234,1.342),(1.718,1.416)):
        p.rounded((0,y,-3.104),(w,.052,.052),"hub",.009)
        studs(p,(-w/2,y,-3.128),(w/2,y,-3.128),8,.012,"ink",(0,0,-1))


def headlamp(p,x,y,z,r):
    # The bulb sits behind a pressed reflector and recessed outer bezel.
    p.lathe((x,y,z+r*.33),(x,y,z-r*.18),[(0,r),(.77,r),(.98,r*.955),
            (1,r*.885),(.68,r*.846),(.49,r*.592),(.43,r*.37)],"alloy",20,top="silver")
    p.ring((x,y,z-r*.053),r*.81,r*.054,"silver",rotation(x=90),20)
    p.bulb((x,y,z+r*.112),(r*.346,r*.346,r*.163),"lamp",12,5,rotation(x=90))


def face(p):
    grille(p)
    for s in SIDES:
        # Twin circular lights in a single recessed black pod.
        p.rounded((s*.975,1.421,-2.984),(.399,.318,.105),"ink",.034)
        p.rounded((s*.971,1.44,-3.038),(.344,.283,.053),"hub",.026)
        p.rounded((s*.966,1.347,-3.068),(.052,.066,.016),"amber",.006)
        for d in SIDES:
            x = s*(.976+d*.086)
            headlamp(p,x,1.486,-3.075,.074)
            p.rounded((x,1.348,-3.067),(.062,.022,.016),"lamp",.006)
        p.hull([(1.216,.104,.42,.029,s*1.192,-2.856),(1.434,.094,.344,.027,s*1.19,-2.861),
                (1.674,.088,.277,.021,s*1.131,-2.882)],"skirt")
        p.rounded((s*1.27,1.148,-2.849),(.026,.073,.166),"hub",.009)
        p.rounded((s*1.284,1.148,-2.849),(.011,.048,.133),"amber",.004)
        p.pipe((s*.932,.897,-3.053),(s*.932,.897,-3.136),.074,"ink",n=16)
        headlamp(p,s*.932,.897,-3.147,.054)
        p.rounded((s*.764,1.006,-3.139),(.115,.073,.027),"ink",.009)
        p.stud((s*.764,1.006,-3.148),(0,0,-1),.016,"steel")
        p.rounded((s*.636,.84,-3.101),(.216,.101,.057),"night",.014)
        for d in SIDES:
            p.pipe((s*(.636+d*.046),.844,-3.124),(s*(.636+d*.046),.844,-3.152),
                   .033,"alloy",cap="red" if d==1 else "steel",n=12)
        p.rounded((s*.385,.977,-3.161),(.089,.215,.12),"hub",.014)
        p.ring((s*.385,.963,-3.216),.079,.025,"alloy",rotation(y=20,z=90),16)
        # Long bonnet shut line, the front hinge and pressed return along the wing.
        p.tube([(s*1.13,1.628,-3.026),(s*1.163,1.691,-2.911),
                (s*1.131,1.78,-2.21),(s*1.104,1.872,-1.435)],.007,"ink")
        p.rounded((s*1.268,1.308,-2.802),(.022,.124,.051),"alloy",.005,rotation(x=-17))
        p.stud((s*1.275,1.339,-2.817),(s,0,0),.014,"steel")
    # Winch with recessed drum, fairlead rollers, cable and captive hook.
    p.rounded((0,1.128,-3.222),(.462,.279,.054),"ink",.019)
    for s in SIDES:
        p.rounded((s*.225,1.134,-3.246),(.047,.342,.121),"hub",.013)
        p.pipe((s*.174,1.026,FRONT+.023),(s*.174,1.243,FRONT+.023),.023,"alloy",n=12)
        p.pipe((-.204,1.134+s*.092,-3.278),(.204,1.134+s*.092,-3.278),.028,"alloy",n=12)
        p.stud((s*.226,1.263,-3.303),(0,0,-1),.017,"steel")
        p.stud((s*.226,1.004,-3.303),(0,0,-1),.017,"steel")
    p.pipe((-.163,1.135,-3.242),(.163,1.135,-3.242),.066,"ink",n=16)
    for i in range(15):
        x = -.144+.02*i
        p.pipe((x-.008,1.135,-3.24),(x+.008,1.135,-3.24),.071,"alloy",n=16)
    p.tube([(-.032,1.14,-3.298),(-.079,1.05,-3.308),(-.187,.991,-3.309),
            (-.249,.893,-3.295),(-.287,.899,-3.271)],.012,"silver",8)
    for x,y in ((-.167,1.004),(-.202,.963)):
        p.pipe((x-.026,y+.019,-3.302),(x+.018,y-.016,-3.302),.019,"steel",n=8)
    p.tube([(-.256,.911,-3.278),(-.232,.862,-3.256),(-.246,.818,-3.209),
            (-.298,.821,-3.192),(-.325,.864,-3.191),(-.322,.903,-3.199)],.019,"red",9)


def cab(p):
    for s in SIDES:
        # Windscreen, external three-link wiper mechanism and the underside
        # of the sunshade. Keep the mirror brackets ahead of the door swing.
        x = s*.514
        p.pipe((x,2.671,-1.358),(x,2.671,-1.436),.031,"hub",n=10)
        p.bar((x,2.673,-1.421),(s*.169,2.504,-1.536),.018,.012,"hub")
        p.bar((s*.169,2.504,-1.536),(s*.841,2.523,-1.53),.015,.018,"ink")
        p.pipe((x,2.02,-1.637),(x,2.18,-1.628),.009,"alloy",n=7)
        # The driver sits on the left. Both mirrors toe inward, with a
        # greater angle across the cab on the passenger side.
        mirror = rotation(y=-29 if s>0 else 19)
        center = Vector((s*1.439,2.26,-1.309))
        p.tube([(s*1.065,1.846,-1.317),(s*1.366,1.846,-1.316),
                (s*1.43,1.89,-1.316),(s*1.43,2.564,-1.316),
                (s*1.382,2.605,-1.316),(s*.973,2.59,-1.32)],.014,"hub",8)
        p.rounded(center,(.222,.469,.091),"ink",.031,mirror)
        p.rounded(center+mirror@Vector((0,0,.046)),(.183,.427,.023),"glass",.01,mirror)
        for t in SIDES:
            p.pipe((s*1.43,2.26+t*.218,-1.316),(s*1.43,2.26+t*.254,-1.316),
                   .026,"alloy",n=12)
        for y in (1.85,2.584):
            p.rounded((s*1.095,y,-1.31),(.079,.081,.101),"armor",.012)
            p.stud((s*1.133,y,-1.307),(s,0,0),.014,"alloy")
        p.tube([(s*.887,2.035,-1.573),(s*.912,2.091,-1.574),
                (s*.942,2.553,-1.331)],.011,"weld")
        p.rounded((s*.515,2.651,-1.465),(.999,.048,.191),"ink",.009,rotation(x=7))
        studs(p,(s*.077,2.664,-1.556),(s*.972,2.664,-1.556),6,.008,"hub",(0,0,-1))
    p.rounded((0,2.367,-1.496),(.043,.511,.104),"hub",.008,rotation(x=26))
    p.tube([(1.052,1.882,-1.676),(1.105,2.04,-1.639),(1.137,2.261,-1.566),
            (1.137,2.814,-1.31),(1.137,2.843,-1.355),(1.137,2.843,-1.607)],.083,"hub",16)
    p.lathe((1.137,2.843,-1.553),(1.137,2.843,-1.721),
            [(0,.092),(.7,.091),(.78,.103),(1,.103),(1,.089),(.83,.088)],"alloy",20,top="night")
    p.pipe((1.137,2.843,-1.697),(1.137,2.843,-1.728),.023,"hub",n=12)
    for a,b in circle(8):
        p.bar((1.137+.016*a,2.843+.016*b,-1.719),(1.137+.092*a,2.843+.092*b,-1.719),.009,.009,"hub")
    for y,z in ((2.29,-1.55),(2.705,-1.36)):
        p.pipe((1.137,y-.016,z-.009),(1.137,y+.016,z+.009),.089,"alloy",n=16)


def window(p,s,z,width,height,slant=0):
    for x,t,pad,tile in ((1.149,.052,0,"armor"),(1.176,.027,.023,"ink"),
                         (1.19,.014,.043,"glass")):
        a,b = z-width/2+pad,z+width/2-pad
        y,h = 2.53-pad,2.53-height+pad
        slab(p,s*x,t,[(y,a),(h,a),(h+slant,b),(y,b)],tile)
    p.bar((s*1.175,2.53-height,z-width/2+.005),(s*1.175,2.53-height+slant,z+width/2-.005),
          .022,.022,"alloy")


def side_door(m,body,s,side,name,a,b):
    b -= .042 if name=="CabDoor" else .011
    p = m.joint(name+side,(s*1.153,1.931,a))
    slab(p,s*1.068,.139,[(2.601,a+.057),(1.468,a+.057),(1.252,a+.139),
                          (1.252,b-.277),(1.568,b),(2.601,b)],"hull")
    # The side exit has a raised sill above the wheel well. Its lower
    # corner and the vertical jamb stay with the body when the door opens.
    slab(body,s*1.033,.183,[(1.541,b+.019),(1.224,b-.255),(1.224,b+.046),
                            (1.541,b+.046)],"hull")
    body.rounded((s*1.049,1.914,a+.012),(.16,1.403,.061),"armor",.008)
    front = name=="CabDoor"
    window(p,s,(a+b)/2+.027,b-a-.191,.446 if front else .364,.131 if front else 0)
    for y in (1.528,2.062):
        body.rounded((s*1.135,y,a-.039),(.043,.15,.087),"armor",.012)
        p.rounded((s*1.142,y,a+.058),(.042,.15,.117),"panel",.01)
        body.pipe((s*1.153,y-.079,a),(s*1.153,y+.079,a),.016,"alloy",n=10)
        for d in SIDES:
            p.pipe((s*1.153,y+d*.024,a),(s*1.153,y+d*.072,a),.025,"armor",n=12)
            for part,z in ((p,a+.095),(body,a-.055)):
                part.stud((s*1.154,y+d*.044,z),(s,0,0),.012,"hub")
        body.pipe((s*1.153,y-.022,a),(s*1.153,y+.022,a),.027,"hub",n=12)
    p.rounded((s*1.145,1.446,b-.289),(.021,.117,.081),"armor",.007)
    p.tube([(s*1.139,1.444,b-.285),(s*1.198,1.444,b-.285),
            (s*1.204,1.444,b-.31),(s*1.204,1.444,b-.542)],.018,"ink",10)
    p.pipe((s*1.134,1.692,b-.47),(s*1.164,1.692,b-.47),.032,"armor",cap="alloy",n=10)
    for y,z in ((1.352,b-.344),(1.373,a+.237),(1.614,b-.074),(1.864,b-.074),
                (2.499,b-.052),(2.532,a+.098),(1.798,a+.115)):
        p.stud((s*1.135,y,z),(s,0,0),.014,"panel")
    p.rounded((s*.999,1.852,(a+b)/2),(.056,.445,b-a-.183),"armor",.021)
    p.tube([(s*.99,1.81,b-.118),(s*.926,1.81,b-.135),
            (s*.926,1.71,b-.417),(s*.99,1.71,b-.428)],.014,"ink")


def doors(m,body):
    for s,side in zip(SIDES,"LR"):
        for name,a,b in DOORS:
            side_door(m,body,s,side,name,a,b)
        window(body,s,2.084,.503,.275)
        for z in (1.645,2.681):
            body.rounded((s*1.133,2.227,z),(.015,.903,.011),"armor",.004)
            for y in (1.895,2.272,2.581):
                body.block((s*1.134,y,z),(.021,.082,.127),"panel",.006)
                for d in SIDES:
                    body.stud((s*1.14,y,z+d*.041),(s,0,0),.012,"hub")
        for y,z in ((1.357,.822),(1.721,.907),(2.485,.913),(2.485,1.373)):
            body.pipe((s*1.109,y,z),(s*1.148,y,z),.042,"hull",cap="armor",n=12)
            body.stud((s*1.146,y,z),(s,0,0),.014,"panel")
        body.rounded((s*1.073,2.651,.983),(.146,.068,4.21),"panel",.011)
        studs(body,(s*1.144,2.648,-1.054),(s*1.144,2.648,3.061),19,.01,"armor",(s,0,0))
    door = m.joint("DoorL",(-.456,1.923,3.226))
    door.rounded((0,1.94,3.161),(.857,1.413,.099),"hull",.026)
    door.rounded((0,2.324,3.213),(.507,.355,.055),"armor",.015)
    door.rounded((0,2.324,3.239),(.471,.314,.028),"ink",.012)
    door.rounded((0,2.324,3.253),(.439,.276,.017),"glass",.007)
    for y in (1.486,2.402):
        body.rounded((-.498,y,3.207),(.091,.129,.041),"armor",.01)
        door.rounded((-.387,y,3.215),(.136,.095,.041),"panel",.012)
        body.pipe((-.456,y-.078,3.226),(-.456,y+.078,3.226),.018,"alloy",n=10)
        door.pipe((-.456,y-.052,3.226),(-.456,y+.052,3.226),.024,"armor",n=10)
        door.stud((-.368,y,3.233),(0,0,1),.013,"hub")
    door.tube([(.327,2.526,3.198),(.327,2.518,3.297),
               (.327,2.185,3.297),(.327,2.159,3.194)],.019,"alloy",8)
    door.rounded((0,1.767,3.106),(.654,.628,.064),"armor",.026)
    door.handle((0,1.91,3.087),.316,.083,.018,"ink",rotation(x=-90))
    gate = m.joint("Gate",(0,1.099,3.266))
    body.rounded((0,1.071,3.121),(.869,.169,.246),"armor",.022)
    body.pipe((-.441,1.099,3.266),(.441,1.099,3.266),.043,"alloy",n=16)
    for s in SIDES:
        gate.rounded((s*.345,1.576,3.337),(.036,.987,.183),"armor",.011)
        gate.pipe((s*.301,1.099,3.266),(s*.37,1.099,3.266),.055,"hub",n=16)
        gate.tube([(s*.336,1.243,3.351),(s*.336,1.142,3.27),
                   (s*.336,1.095,3.267)],.036,"armor")
        studs(gate,(s*.345,1.119,3.421),(s*.345,2.056,3.421),7,.011,"hub")
    # Perforated entry steps. Gate pivots down before the rear door swings.
    for i in range(4):
        y = 1.188+i*.268
        for z in (3.252,3.345,REAR-.015):
            gate.block((0,y,z),(.673,.028,.03),"armor",.005)
        for j in range(15):
            gate.block(((j-7)*.043,y+.003,3.332),(.014,.027,.182),"grip",.004)
    for i in range(6):
        gate.block(((i-2.5)*.111,1.313,3.419),(.023,.255,.023),"armor",.004)
    gate.block((0,1.315,3.421),(.671,.029,.025),"armor",.003)


def rear(m,p):
    for s in SIDES:
        # Formed fuel tanks sit below the rear stowage boxes. Follow their
        # taper all the way down to the two strap tensioners.
        for z in (2.928,3.068):
            strap = [(.667,1.278),(1.162,1.296),(1.201,1.248),(1.184,.997),
                     (1.081,.648),(1.034,.625),(.608,.634),(.608,.611),
                     (1.043,.602),(1.102,.629),(1.207,.992),(1.224,1.26),
                     (1.185,1.321),(.667,1.305)]
            p.sweep([[(s*x,y,v) for x,y in strap[::-s]] for v in (z-.0215,z+.0215)],"hub")
            p.rounded((s*1.061,.622,z),(.098,.074,.06),"alloy",.009)
            p.stud((s*1.102,.626,z),(s,0,0),.014,"steel")
        p.pipe((s*1.079,1.28,2.803),(s*1.079,1.334,2.803),.073,"alloy",cap="hub",n=16)
        p.block((s*1.079,1.34,2.803),(.103,.021,.026),"armor",.006)
        p.rounded((s*.79,.609,3.119),(.606,.168,.143),"armor",.016)
        p.rounded((s*.79,.61,3.188),(.58,.135,.036),"ink",.011)
        for i,tile in enumerate(("lamp","lamp","red","red","lamp")):
            x = s*(.581+i*.104)
            p.rounded((x,.611,3.207),(.085,.109,.028),tile,.009)
            for j in range(4):
                p.block((x,.583+j*.019,3.221),(.071,.004,.005),tile)
        p.rounded((s*.848,.534,3.002),(.667,.063,.229),"alloy",.015)
        p.rounded((s*.416,.775,3.074),(.087,.438,.194),"hub",.011)
        p.rounded((s*.295,.753,3.163),(.268,.118,.074),"ink",.011)
        for j,tile in enumerate(("red","steel","silver")):
            x = s*(.212+j*.075)
            p.pipe((x,.755,3.186),(x,.755,3.225),.029,tile,n=10)
        p.tube([(s*.349,.86,3.08),(s*.386,.688,3.156),(s*.426,.677,3.164),
                (s*.486,.697,3.164),(s*.5,.771,3.118)],.017,"ink",8)
        p.rounded((s*.805,2.136,3.21),(.586,.963,.024),"panel",.008)
        for z in (2.706,3.063):
            for y in (1.86,2.489):
                p.stud((s*1.126,y,z),(s,0,0),.021,"armor")
        studs(p,(s*.53,2.565,3.219),(s*1.066,2.565,3.219),5,.014,"armor")
        p.rounded((s*.514,1.732,3.212),(.07,.098,.054),"hub",.008)
    p.rounded((.794,2.364,3.242),(.509,.384,.06),"armor",.012)
    p.rounded((.794,2.364,3.266),(.439,.328,.025),"night",.007)
    for j in range(5):
        p.block((.794,2.224+j*.071,3.309),(.448,.024,.119),"hull",.005,rotation(x=15))
    for x in (.559,1.029):
        p.rounded((x,2.363,3.289),(.026,.371,.107),"panel",.008)
        studs(p,(x,2.199,3.34),(x,2.533,3.34),4,.012,"alloy")
    p.tube([(.555,2.139,3.208),(.555,2.139,3.347),(.555,2.104,3.377),
            (.555,1.754,3.377),(.555,1.719,3.337),(.555,1.719,3.209)],.019,"armor",8)
    p.rounded((0,.827,2.945),(.89,.288,.388),"hub",.031)
    p.pipe((0,.819,3.101),(0,.819,3.248),.079,"alloy",n=14)
    p.ring((0,.836,3.274),.072,.023,"hub",rotation(z=90),18)
    p.rounded((0,.639,3.115),(.31,.111,.135),"armor",.009)
    for x in (-.089,.089):
        p.pipe((x,.618,3.168),(x,.618,3.194),.041,"alloy",cap="steel",n=10)
    m.joint("TailLight",(.789,.611,3.224))


def seats(m,p):
    # Cabin geometry is visible through the opening doors. The rear seats
    # face one another and leave the middle clear for the folding stair.
    p.rounded((0,1.317,-.076),(1.851,.163,2.056),"ink",.015)
    p.rounded((0,1.44,1.806),(1.473,.058,2.492),"grip",.012)
    for j in range(23):
        p.block((0,1.47,.611+j*.107),(.64,.008,.025),"hub")
    p.rounded((0,1.918,-1.081),(1.899,.186,.281),"ink",.028)
    for i in range(5):
        x = -.578+i*.119
        p.pipe((x,1.909,-.98),(x,1.909,-.936),.051,"hub",cap="glass",n=16)
    p.pipe((-.531,1.834,-1.118),(-.531,1.962,-.887),.038,"hub",n=10)
    p.ring((-.531,1.962,-.887),.178,.016,"ink",rotation(x=61),24)
    for a,b in circle(3):
        p.bar((-.531,1.962,-.887),(-.531+.178*a,1.962-.156*b,-.887+.086*b),.022,.025,"hub")
    for s,name in zip(SIDES,("Driver","Commander")):
        x = s*.526
        m.joint("Seat"+name,(x,1.596,-.632))
        p.rounded((x,1.495,-.632),(.431,.208,.387),"hub",.021)
        p.rounded((x,1.583,-.632),(.46,.119,.472),"web",.03)
        p.rounded((x,1.891,-.421),(.476,.632,.123),"web",.034,rotation(x=8))
        p.rounded((x,2.251,-.367),(.274,.191,.129),"ink",.024)
        for i,z in enumerate(PASSENGERS):
            m.joint("SeatPassenger"+str(i*2+int(s>0)),(s*.622,1.58,z))
            p.rounded((s*.63,1.488,z),(.385,.191,.339),"hub",.017)
            p.rounded((s*.622,1.591,z),(.408,.112,.463),"web",.034)
            p.rounded((s*.807,1.899,z),(.097,.664,.453),"web",.027,rotation(z=-s*5))
            p.rounded((s*.843,2.232,z),(.105,.186,.241),"hub",.028)
            for t in SIDES:
                p.tube([(s*.648,1.63,z+t*.179),(s*.723,1.888,z+t*.107),
                        (s*.761,2.191,z+t*.088),(s*.836,2.204,z+t*.093)],.019,"ink")


def roof(m,p):
    for s,side in zip(SIDES,"LR"):
        for z in (-.999,.014,1.346,2.587):
            p.block((s*.926,2.839,z),(.168,.023,.129),"armor",.009)
            p.handle((s*.923,2.84,z),.113,.053,.013,"armor",rotation(y=90))
        for z in (-.873,-.137,1.136,2.147,2.889):
            p.rounded((s*.998,2.788,z),(.192,.034,.086),"panel",.007,rotation(z=-s*29))
            p.stud((s*.978,2.811,z),r=.019)
        p.rounded((s*.913,2.839,.88),(.023,.022,3.78),"weld",.006)
        studs(p,(s*.891,2.839,-.979),(s*.891,2.839,2.987),18,.012,"armor",(0,1,0))
        p.rounded((s*.746,2.843,1.875),(.199,.018,1.785),"grip",.008)
        p.rounded((s*.451,2.841,-.544),(.673,.021,.804),"armor",.009,cut=.042)
        p.rounded((s*.451,2.853,-.544),(.634,.022,.762),"panel",.007,cut=.038)
        p.rounded((s*.446,2.865,-.511),(.571,.01,.549),"grip",.004)
        p.handle((s*.442,2.855,-.216),.149,.041,.009,"hub")
        for x in (.243,.649):
            p.pipe((s*(x-.061),2.865,-.917),(s*(x+.061),2.865,-.917),.021,"armor",n=12)
    p.rounded((0,2.846,1.911),(1.108,.039,1.912),"hull",.017,cut=.061)
    for i,z in enumerate((1.463,2.362)):
        p.rounded((0,2.863,z),(.91,.036,.825),"hub",.012,cut=.072)
        hatch = m.joint("Hatch"+str(i),(0,2.895,z+.398))
        hatch.rounded((0,2.886,z),(.886,.047,.794),"panel",.019,cut=.063)
        hatch.rounded((0,2.909,z),(.721,.019,.524),"grip",.007,cut=.047)
        hatch.handle((0,2.894,z-.324),.173,.059,.012,"armor")
        for x in (-.293,.293):
            hatch.pipe((x-.067,2.895,z+.398),(x+.067,2.895,z+.398),.029,"armor",n=12)
            hatch.rounded((x,2.909,z+.314),(.084,.028,.147),"hull",.007)
            hatch.stud((x,2.917,z+.271),r=.014)
            p.rounded((x,2.873,z+.411),(.179,.052,.072),"armor",.011)
    p.pipe((.622,2.819,2.853),(.622,2.897,2.853),.095,"hub",n=16)
    p.lathe((.622,2.881,2.853),(.622,3.012,2.853),[(0,.068),(.27,.042),
            (.44,.042),(.53,.026),(.72,.033),(1,.019)],"rubber",12)
    p.tube([(.622,3.,2.853),(.604,3.414,2.866),(.587,3.751,2.896),
            (.561,4.193,2.946)],(.008,.007,.005,.003),"ink",6)


def station(m):
    p = m.body
    p.pipe((0,2.816,PIVOT[2]),PIVOT,.452,"armor",n=32)
    base = m.joint("Turret",PIVOT)
    base.lathe(PIVOT,(0,3.02,PIVOT[2]),[(0,.393),(.32,.399),(.38,.359),
               (.66,.359),(.76,.381),(1,.381)],"turret",36)
    base.hull([(2.989,.735,.682,.075,0,.464),(3.116,.721,.558,.043,0,.473)],"turret")
    p = m.joint("Turret_Detail",PIVOT)
    for a,b in circle(28):
        m.parts["Detail"].stud((a*.424,2.91,PIVOT[2]+b*.424),r=.013,tile="hub")
    p.ring((0,2.958,PIVOT[2]),.365,.011,"ink",n=36)
    p.rounded((0,3.069,.757),(.582,.124,.135),"hull",.014)
    p.rounded((-.26,3.127,.444),(.182,.167,.453),"turret",.019)
    for s in SIDES:
        slab(base,s*.19,.067,[(3.043,.099),(3.071,.751),(3.321,.672),(3.563,.466),
                              (3.563,.368),(3.481,.273)],"armor")
        p.bar((s*.19,3.103,.122),(s*.19,3.471,.275),.088,.031,"panel",.008)
        p.pipe((s*.152,GUN[1],GUN[2]),(s*.231,GUN[1],GUN[2]),.104,"hub",n=24)
        p.pipe((s*.164,GUN[1],GUN[2]),(s*.135,GUN[1],GUN[2]),.081,"alloy",n=20)
        for a,b in circle(10):
            p.stud((s*.229,GUN[1]+a*.087,GUN[2]+b*.087),(s,0,0),.011,"armor")
        for z in (.151,.647):
            p.rounded((s*.189,3.109,z),(.095,.061,.069),"turret",.009)
            p.stud((s*.189,3.133,z),r=.012,tile="alloy")
        p.tube([(s*.161,3.082,.751),(s*.161,3.17,.807),(s*.152,3.18,.835),
                (s*.287,3.18,.835),(s*.287,3.085,.746)],.013,"hub",8)
    # Offset belt box with a folded lid and a short curved feed chute.
    p.rounded((.351,3.233,.533),(.226,.409,.536),"turret",.018)
    p.rounded((.351,3.438,.533),(.237,.034,.548),"panel",.01)
    p.rounded((.351,3.277,.27),(.129,.057,.044),"hub",.008)
    p.handle((.351,3.282,.265),.141,.049,.009,"alloy",rotation(x=-90))
    p.handle((.351,3.307,.793),.129,.046,.009,"hub",rotation(x=90))
    for z in (.316,.723):
        p.rounded((.465,3.36,z),(.028,.131,.034),"armor",.008)
        p.stud((.476,3.379,z),(1,0,0),.012,"steel")
    p.tube([(.332,3.407,.418),(.332,3.49,.418),(.293,3.522,.418),
            (.258,3.518,.418),(.213,3.46,.418)],.048,"ink",12)
    for i in range(7):
        t = .32+i*.385
        x,y = .278+.058*cos(t),3.475+.054*sin(t)
        p.pipe((x,y,.358),(x,y,.476),.009,"alloy",n=8)
    p.tube([(-.179,3.056,.728),(-.329,3.078,.719),(-.368,3.126,.627),
            (-.368,3.199,.557),(-.209,3.226,.503),(-.207,3.353,.449)],.022,"ink",8)
    m.hit("Turret",(0,3.265,.439),(.918,.692,.84))
    cradle = m.joint("Cradle",GUN)
    cradle.rounded((0,3.421,.416),(.131,.156,.452),"hub",.014)
    cradle.pipe((-.141,GUN[1],GUN[2]),(.141,GUN[1],GUN[2]),.064,"alloy",n=16)
    cradle.rounded((0,3.496,.452),(.093,.046,.374),"ink",.009)
    cradle.rounded((0,3.376,.276),(.117,.056,.305),"armor",.009)
    for s in SIDES:
        cradle.rounded((s*.067,3.403,.302),(.022,.086,.211),"alloy",.005)
        for z in (.234,.312,.565):
            cradle.stud((s*.063,3.414,z),(s,0,0),.012,"steel")
    sight = m.joint("Sight",(-.357,GUN[1],GUN[2]))
    sight.rounded((-.369,3.476,.327),(.258,.245,.337),"armor",.018)
    sight.pipe((-.261,GUN[1],GUN[2]),(-.225,GUN[1],GUN[2]),.061,"alloy",n=16)
    sight.rounded((-.369,3.475,.159),(.232,.219,.019),"trim",.007)
    for x,y,r in ((-.322,3.519,.054),(-.321,3.423,.044),(-.427,3.514,.028),(-.427,3.441,.026)):
        sight.pipe((x,y,.161),(x,y,.131),r,"ink",cap="optic",n=18)
        sight.ring((x,y,.134),r-.004,.005,"steel",rotation(x=90),16)
    sight.rounded((-.368,3.614,.069),(.255,.027,.212),"turret",.009,rotation(x=13))
    sight.rounded((-.368,3.606,.056),(.226,.018,.17),"ink",.007,rotation(x=13))
    sight.pipe((-.492,3.587,.166),(-.247,3.587,.166),.017,"alloy",n=10)
    for x in (-.473,-.262):
        for y in (3.382,3.567):
            sight.stud((x,y,.15),(0,0,-1),.008,"steel")
    emitter = m.joint("Emitter",TIP)
    emitter.lathe((0,GUN[1],.295),TIP,[(0,.046),(.154,.046),(.17,.034),
                  (.331,.033),(.351,.024),(.692,.021),(.875,.017),(.88,.025),
                  (.923,.024),(.934,.028),(.998,.029),(1,.027),(1,.00635),(.957,.00635)],
                  "ink",20,top="night")
    for i in range(8):
        z = .087-i*.019
        emitter.pipe((0,GUN[1],z),(0,GUN[1],z-.009),.038,"alloy",n=16)
    for z in (-.09,-.417,-.661,-.737):
        r = .031 if z>-.2 or z<-.72 else .026
        emitter.pipe((0,GUN[1],z),(0,GUN[1],z-.02),r,"alloy",n=16)
    emitter.rounded((0,3.472,-.42),(.023,.05,.032),"ink",.004)
    emitter.rounded((0,3.399,-.075),(.033,.064,.127),"alloy",.007)


def typhoon():
    m = Assembly("RivalAFV",dict(hull="595b48",armor="4e503e",panel="5d5e4c",skirt="61624e",
                                turret="515441",grip="454837",hub="2d3026",weld="494c3b",
                                web="414336"),screen=(.955,2.169,2.563))
    tyres(m)
    hull(m)
    nose(m)
    body = m.joint("Detail")
    undercarriage(body)
    face(body)
    cab(body)
    doors(m,body)
    seats(m,body)
    rear(m,body)
    roof(m,body)
    station(m)
    breach(m,(.066,1.971,-2.14),.394)
    debris(m,1.186,3.082)
    fixed = [v for name in ("","Detail","Gate") for v in m.parts[name].verts]
    assert abs(max(v[2] for v in fixed)-min(v[2] for v in fixed)-6.76)<.002
    assert abs(max(abs(v[0]) for v in m.body.verts)*2-2.54)<.002
    assert abs(m.parts["Emitter"].pivot.x-m.parts["Cradle"].pivot.x)<.001
    for tag,wheel in m.parts.items():
        if tag.startswith("Wheel"):
            radius = max((Vector(v)-wheel.pivot).yz.length for v in wheel.verts)
            assert abs(radius-wheel.pivot.y)<.001, tag
    return m


def master():
    wear = [((0,-3.292,1.743),(2.2,5.7,1.28)),((0,3.252,1.068),(3.7,5.3,4.8))]
    for s in SIDES:
        wear.append(((s*1.154,.076,1.067),(5.16,.98,2.84)))
        wear.append(((s*1.171,.516,1.444),(8.54,5.26,8.51)))
        wear.append(((s*1.171,-.416,1.444),(8.54,5.26,8.51)))
    typhoon().build(broken=.8,dust=.259,service=.8,wear=wear,
                    fuel=[(s*1.079,-2.803,1.309) for s in SIDES],
                    exhaust=((-1.012,-.705,.789),(3.9,3.4,3.4)))
