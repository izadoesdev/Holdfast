"""PLA PCL-181, truck-mounted 155 mm howitzer, parade fit without a cab gun.

The roster uses 8 m of chassis, about 10 m overall, 3 m across the cab and
3 m to its roof. The 52-calibre tube, front steering axle and two outboard
spades follow the vehicle described here. Six riding positions follow ODIN
as cited in the roster. The secondary source gives a crew of five.
https://weaponsystems.net/system/978-PCL181
https://www.janes.com/defence-intelligence-insights/defence-news/norincos-pcl-181-sph-shown-in-service-with-plagfs-72nd-group-army
https://odin.t2com.army.mil/WEG/Asset/PCL-181_
https://www.globalsecurity.org/military/world/china/pcl-181.htm

Left profile and front three-quarter. The axle stations and travel slope
are scaled from the parade photo using the bumper and frame end as datums.
https://photo.weaponsystems.net/image/s-carousel/n-ar_sph_pcl181_p09.jpg/--/img/ws/ar_sph_pcl181_p09.jpg
https://photo.weaponsystems.net/image/s-carousel/n-ar_sph_pcl181_p08.jpg/--/img/ws/ar_sph_pcl181_p08.jpg
https://p1-tt.byteimg.com/origin/tos-cn-i-qvj2lq49k0/29d49da6c67f4ee8bbf544142ecb1af3.jpg
Split screens, right cab roof hatch, deck, right flank and stowed blades.
https://photo.weaponsystems.net/image/s-carousel/n-ar_sph_pcl181_p07.jpg/--/img/ws/ar_sph_pcl181_p07.jpg
https://photo.weaponsystems.net/image/s-carousel/n-ar_sph_pcl181_p06.jpg/--/img/ws/ar_sph_pcl181_p06.jpg
Rear controls, deployed feet and vented cover on the elevating mass.
https://photo.weaponsystems.net/image/s-carousel/n-ar_sph_pcl181_p02.jpg/--/img/ws/ar_sph_pcl181_p02.jpg
https://photo.weaponsystems.net/image/s-carousel/n-ar_sph_pcl181_p03.jpg/--/img/ws/ar_sph_pcl181_p03.jpg

Wheel section, track, jack linkage, trunnions, seats, underside and hidden
starboard lockers are estimates. The jacks are single rotating assemblies.
The level bind is for FleetView.
"""
from math import cos, radians, sin, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs

BOW, STERN = -4.,4.
AXLES = (-2.20,1.72,3.27)
GAUGE, RADIUS, HALF_TYRE = 1.227,.658,.212
RING = (0,1.561,3.415)
GUN = (0,2.035,RING[2])
TIP = (0,GUN[1],GUN[2]-(.155*52+.631))
ROAD, SWING = 8.,80.


def plate(p,x,w,outline,tile):
    """Side outline in (z, height) pairs, counterclockwise from the left."""
    p.sweep([[Vector((u,h,z)) for z,h in outline] for u in (x-w/2,x+w/2)],tile)


def wheel(p,s):
    def at(offset,y=0,z=0):
        return p.pivot+Vector((s*offset,y,s*z))

    p.lathe(at(-HALF_TYRE),at(HALF_TYRE),[
        (0,.345),(.006,.449),(.039,.543),(.106,.617),(.19,.637),(.81,.637),
        (.894,.617),(.961,.543),(.994,.449),(1,.386),(.991,.351),(.934,.328)],"rubber",48)
    # Interlocking tread with a shallow centre channel and folded shoulder blocks.
    for i in range(34):
        for side in SIDES:
            angle = tau*(i+.175*side)/34
            def lug(u,t,r):
                a = angle+(t-.31*u)/RADIUS
                r -= max(0,u-.139)*.944
                return at(u*side,r*cos(a),r*sin(a))
            outline = [(.004,-.046),(.051,-.046),(.069,-.025),(.125,-.025),
                       (.139,-.04),(.187,-.04),(.187,.039),(.108,.039),
                       (.094,.023),(.053,.023),(.032,.046),(.004,.046)]
            p.sweep([[lug(u,t,r) for u,t in outline[::side]] for r in (.613,RADIUS)],"rubber")
    for r,u in ((.493,.205),(.464,.21),(.397,.211),(.37,.211)):
        p.ring(at(u),r,.004,"rubber",rotation(z=90),44)
    p.lathe(at(-.143),at(.216),[(0,.33),(.974,.349),(1,.341),(.996,.32),
            (.964,.31),(.773,.278),(.759,.235),(.837,.191),(.862,.119)],"hub",40)
    p.ring(at(.199),.313,.008,"hub",rotation(z=90),40)
    p.pipe(at(.129),at(.189),.169,"hub",tip=.155,n=28)
    p.pipe(at(.188),at(.198),.129,"hub",tip=.116,n=28)
    p.pipe(at(.197),at(.209),.026,"hub",n=8)
    for a,b in circle(10):
        p.pipe(at(.13,.209*a,.209*b),at(.166,.209*a,.209*b),.026,"alloy",n=10)
        p.stud(at(.166,.209*a,.209*b),(s,0,0),.019,"hub")
        p.stud(at(.19,.142*a,.142*b),(s,0,0),.011,"hub")
    p.tube([at(.173,.193,-.06),at(.22,.193,-.06),at(.219,.265,-.025),
            at(.194,.302,0)],.008,"axle",7)


def chassis(m):
    p,d = m.body,m.parts["Detail"]
    for s,side in zip(SIDES,"LR"):
        first = f"Wheel{int(s>0)}0"
        wheel(m.joint(first,(s*GAUGE,RADIUS,AXLES[0])),s)
        for i,z in enumerate(AXLES[1:],1):
            m.copies.append((first[:-1]+str(i),first,(s*GAUGE,RADIUS,z),0))
        m.hit("Track"+side,(s*GAUGE,RADIUS,(AXLES[0]+AXLES[-1])/2),
              (2*HALF_TYRE,2*RADIUS,AXLES[-1]-AXLES[0]+2*RADIUS))
        p.block((s*.519,1.031,.16),(.169,.294,7.54),"axle",.023)
        for y in (.882,1.178):
            d.block((s*.519,y,.164),(.202,.026,7.545),"alloy",.008)
        for z in AXLES:
            d.pipe((s*.57,.66,z),(s*.974,.66,z),.107,"alloy",n=14)
            d.pipe((s*.926,.658,z),(s*1.114,.658,z),.208,"axle",n=18)
            d.pipe((s*.65,1.215,z-.214),(s*.893,.619,z-.082),.058,"axle")
            d.pipe((s*.72,1.069,z-.185),(s*.871,.673,z-.095),.071,"hub")
            for j in range(4):
                span = .584-j*.091
                y = .775+j*.023
                for t in SIDES:
                    d.bar((s*.707,y,z),(s*.707,y+span*.179,z+t*span),.138,.022,"axle")
            for t in SIDES:
                d.block((s*.707,.777,z+t*.117),(.184,.193,.026),"alloy")
        p.block((s*1.213,.947,3.979),(.526,.783,.037),"rubber",.009)
        d.block((s*1.213,1.266,3.998),(.502,.085,.014),"axle")
        studs(d,(s*1.031,1.266,4.007),(s*1.394,1.266,4.007),4,.012)
    for z in (-3.124,-1.527,-.45,.676,1.217,2.49,3.565):
        d.block((0,1.048,z),(1.057,.211,.104),"axle",.009)
    for z in AXLES:
        p.pipe((-.866,RADIUS,z),(.866,RADIUS,z),.101,"axle",n=14)
        p.lathe((-.276,RADIUS,z),(.276,RADIUS,z),[(0,.104),(.21,.194),
                (.42,.225),(.731,.206),(1,.101)],"axle",16)
        d.pipe((0,.689,z-.183),(0,.689,z-.239),.13,"alloy",n=14)
    for a,b in zip(AXLES,AXLES[1:]):
        d.pipe((0,.731,a),(0,.681,b),.075,"axle",n=12)
    p.block((0,1.276,.371),(1.993,.345,6.99),"axle",.064)
    p.rounded((0,.978,-2.698),(1.233,.851,1.91),"axle",.129)
    p.block((0,1.394,2.461),(2.003,.156,3.078),"armor",.048)
    m.hit("Engine",(0,1.288,-2.951),(1.572,1.241,1.698))
    m.hit("Hull",(0,2.083,-2.429),(2.917,1.757,2.605))
    m.hit("Bed",(0,1.197,.028),(2.775,1.279,2.012))


def cab(m):
    p,d = m.body,m.parts["Detail"]
    # A full-width bonnet and lower shell, with outboard wheel wells and two
    # separate roof halves. The trough falls towards the rear of the cab.
    p.hull([(1.233,2.67,.741,.112,0,-3.3725),
            (1.528,2.757,.914,.127,0,-3.388)],"armor")
    p.hull([(1.512,2.757,2.722,.127,0,-2.484),
            (1.914,2.827,2.762,.163,0,-2.504),
            (2.079,2.827,2.572,.105,0,-2.409),
            (2.303,2.827,2.185,.066,0,-2.2155)],"hull")
    # The centre of the shell stops between the wheels below arch height.
    # Side cheeks mask the upper edge of each wheel box.
    for s,side in zip(SIDES,"LR"):
        plate(p,s*1.336,.16,[(-3.704,1.271),(-2.992,1.271),(-2.62,1.573),
              (-1.805,1.573),(-1.436,1.271),(-1.113,1.271),(-1.113,2.3),
              (-3.283,2.3),(-3.704,2.054)],"hull")
        plate(p,s*.805,1.222,[(-3.333,2.275),(-1.113,2.275),(-1.113,2.947),
              (-2.998,2.947)],"hull")
        p.rounded((s*.82,2.966,-2.122),(1.256,.068,2.078),"panel",.015,cut=.047)
        p.block((s*.82,2.91,-3.047),(1.257,.018,.22),"axle",.008)
        d.bar((s*.21,2.946,-3.019),(s*.21,2.303,-3.34),.043,.044,"armor",.009)
        d.block((s*.207,2.964,-2.139),(.041,.052,1.961),"armor",.008)
        for z in (-2.838,-2.107,-1.367):
            d.handle((s*1.347,2.999,z),.079,.054,.009,"armor",rotation(y=90))
        # Folded fenders run continuously along the angular cutout.
        edge = [(-3.29,1.311),(-3.006,1.311),(-2.609,1.622),
                (-1.812,1.622),(-1.424,1.311),(-1.102,1.311)]
        for (z,y),(v,h) in zip(edge,edge[1:]):
            plate(p,s*1.193,.578,[(z,y-.113),(v,h-.113),(v,h),(z,y)],"armor")
            d.bar((s*1.48,y-.021,z),(s*1.48,h-.021,v),.018,.032,"weld")
        d.pipe((s*1.473,1.56,-2.225),(s*1.503,1.56,-2.225),.039,"trim",cap="amber",n=14)
        for rear in (False,True):
            door(m,s,side,rear)
        d.handle((s*1.436,2.078,-2.245),1.043,.062,.015,"steel",rotation(z=-s*90))
        for y in (1.616,2.6):
            d.block((s*1.434,y,-2.245),(.048,.108,.073),"armor",.007)
        # Hollow stirrup, rather than a painted tread on the bumper.
        for z in (-3.318,-3.008):
            p.block((s*1.293,1.064,z),(.306,.342,.036),"panel",.006)
        p.block((s*1.293,.893,-3.163),(.306,.04,.348),"armor",.007,top="grip")
        d.block((s*1.157,1.074,-3.163),(.026,.277,.289),"axle",.006)
        for i in range(6):
            d.block((s*1.321,.917,-3.27+i*.044),(.209,.009,.017),"alloy",.003)
        windscreen(p,d,s)
    plate(p,0,.411,[(-3.322,2.271),(-1.124,2.271),(-1.124,2.481),(-3.322,2.79)],"armor")
    d.block((0,2.631,-2.22),(.322,.021,2.186),"axle",.01,rotation(x=ROAD))
    # Hatch above the forward right seat, visible in the high rear view.
    x,z = .792,-2.31
    p.pipe((x,2.985,z),(x,3.027,z),.348,"armor",n=36)
    d.ring((x,3.028,z),.319,.008,"rubber",n=32)
    hatch = m.joint("CabHatch",(x,3.042,z+.319))
    hatch.pipe((x,3.029,z),(x,3.062,z),.331,"panel",tip=.32,n=36)
    hatch.handle((x,3.062,z-.196),.15,.048,.012,"armor")
    for s in SIDES:
        hatch.pipe((x+s*.065,3.049,z+.318),(x+s*.176,3.049,z+.318),.032,"hub")
        hatch.block((x+s*.119,3.05,z+.261),(.092,.04,.139),"armor",.011)
    for x in (-1.104,-.466):
        d.block((x,3.002,-2.041),(.025,.013,1.657),"weld",.004)
    d.pipe((-1.216,3.,-3.053),(-1.216,3.069,-3.053),.023,"hub")
    d.pipe((-1.216,3.06,-3.053),(-1.216,3.087,-3.053),.074,"armor",tip=.032,n=16)


def door(m,s,side,rear):
    a,b = (-2.088,-1.251) if rear else (-3.251,-2.394)
    p = m.joint(("SideDoor" if rear else "CabDoor")+side,(s*1.438,2.014,a))
    edge = ([(a,1.666),(a+.36,1.666),(a+.522,1.493),(b-.043,1.493),(b,1.536)] if rear
            else [(a,1.521),(a+.039,1.482),(a+.399,1.482),(a+.587,1.666),(b,1.666)])
    outline = edge+[(b,2.841),(b-.058,2.899),(a+(.051 if rear else .289),2.899),
                    (a,2.842 if rear else 2.326)]
    plate(p,s*1.422,.018,outline,"trim")
    plate(p,s*1.43,.037,[((v-(a+b)/2)*.977+(a+b)/2,(h-2.2)*.984+2.2)
                        for v,h in outline],"panel")
    # Small armoured windows in thick stepped reveals. Front pane follows
    # the rake of the windscreen, the rear one has a square leading edge.
    z = a+(.386 if rear else .489)
    corners = [(-.274,-.109),(-.234,-.172),(.218,-.172),(.274,-.053),
               (.274,.132),(.232,.173),(-.237 if rear else -.144,.173),
               (-.274 if rear else -.162,.137)]
    for off,width,scale,tile in ((.458,.032,1.04,"axle"),(.479,.04,1.,"armor"),
                                 (.497,.015,.864,"rubber"),(.503,.009,.795,"glass")):
        plate(p,s*(1+off),width,[(z+v*scale,2.634+y*scale) for v,y in corners],tile)
    for t,h in ((-.202,-.143),(-.111,.145),(.216,.145),(.181,-.145),(0,-.145),(0,.145)):
        p.stud((s*1.501,2.634+h,z+t),(s,0,0),.011,"hub")
    for v in (z-.139,z+.137):
        p.block((s*1.468,2.428,v),(.036,.054,.046),"armor",.005)
    p.pipe((s*1.491,2.42,z-.16),(s*1.491,2.42,z+.16),.012,"steel")
    for y in (1.712,2.181):
        p.block((s*1.462,y,a+.006),(.031,.084,.162),"armor",.015)
        p.pipe((s*1.48,y-.057,a),(s*1.48,y+.057,a),.022,"hub",n=10)
        for v in (a-.051,a+.064):
            p.stud((s*1.481,y,v),(s,0,0),.011,"hub")
    p.rounded((s*1.453,1.937,b-.142),(.025,.253,.139),"hub",.009)
    p.block((s*1.467,1.929,b-.142),(.009,.17,.086),"axle",.004)
    p.handle((s*1.47,1.929,b-.142),.15,.036,.012,"steel",rotation(z=-s*90))
    p.block((s*1.472,2.042,b-.142),(.035,.044,.123),"armor",.008)


def windscreen(p,d,s):
    rake = rotation(x=26.5)
    def at(x,h,t):
        return Vector((s*.781,2.611,-3.173))+rake @ Vector((s*x,h,t))
    for t,w,h,depth,tile in ((-.018,1.116,.646,.062,"armor"),(-.055,1.055,.588,.022,"rubber"),
                             (-.069,1.015,.549,.012,"glass")):
        p.rounded(at(0,0,t),(w,h,depth),tile,.006,rake)
    for u in (-.48,0,.48):
        for v in (-.306,.306):
            d.stud(at(u,v,-.049),rake @ Vector((0,0,-1)),.012,"hub")
    d.pipe(at(.192,-.328,-.036),at(.192,-.328,-.117),.023,"axle")
    d.bar(at(.192,-.328,-.11),at(-.079,-.193,-.111),.023,.014,"coal")
    d.bar(at(-.391,-.226,-.093),at(.198,-.175,-.093),.019,.02,"rubber")
    # Main side mirror and small wide-angle head carried by the A pillar.
    d.tube([(s*1.324,2.896,-3.03),(s*1.621,2.896,-3.203),(s*1.673,2.845,-3.238),
            (s*1.673,2.241,-3.238),(s*1.618,2.191,-3.238),(s*1.408,2.191,-3.231)],.014,"hub")
    for y,h in ((2.469,.283),(2.696,.133)):
        d.rounded((s*1.664,y,-3.233),(.154,h,.074),"armor",.022,rotation(y=s*-17))
        d.rounded((s*1.65,y,-3.195),(.132,h-.028,.015),"steel",.006,rotation(y=s*-17))


def bow(m):
    p,d = m.body,m.parts["Detail"]
    p.hull([(.867,2.637,.471,.1,0,-3.7015),
            (1.166,2.778,.534,.126,0,-3.733),
            (1.209,2.779,.534,.126,0,-3.733)],"armor")
    p.block((0,1.256,-3.704),(2.523,.109,.398),"axle",.062)
    p.block((0,.806,-3.615),(1.796,.108,.83),"axle",.029,rotation(x=-33))
    for i in range(-5,6):
        x = i*.143
        d.bar((x,.955,-3.898),(x,.545,-3.236),.041,.033,"alloy")
    for i in range(5):
        d.block((0,.577+i*.084,-3.277-i*.134),(1.711,.04,.066),"armor",.009,rotation(x=-33))
    p.rounded((0,1.66,-3.86),(1.328,.697,.166),"armor",.022)
    p.block((0,1.662,-3.947),(1.251,.617,.022),"night",.005)
    for i in range(7):
        y = 1.409+i*.085
        p.block((0,y,-3.963),(1.29,.033,.066),"panel",.006,rotation(x=-21))
    for x in (-.596,-.183,.183,.596):
        p.block((x,1.662,-3.98),(.039,.649,.041),"armor",.005)
        for y in (1.381,1.933):
            d.stud((x,y,-4.),(0,0,-1),.01,"steel")
    d.rounded((0,1.065,-3.997),(.517,.11,.015),"axle",.007)
    d.block((0,.903,-3.978),(.229,.134,.152),"hub",.032)
    d.pipe((-.116,.914,-4.019),(.116,.914,-4.019),.048,"steel",n=14)
    d.tube([(0,.922,-4.056),(0,.826,-4.052),(0,.749,-4.12),(0,.666,-4.124),
            (0,.621,-4.058),(0,.63,-3.974),(0,.703,-3.964)],.039,"hub",9)
    for s in SIDES:
        x = s*1.008
        p.rounded((x,1.663,-3.812),(.494,.363,.245),"armor",.04)
        p.rounded((x,1.667,-3.935),(.445,.309,.031),"axle",.014)
        for t in SIDES:
            u = x+t*.099
            d.lathe((u,1.67,-3.942),(u,1.67,-3.99),[(0,.092),(.87,.094),
                    (1,.081),(.96,.074),(.55,.067)],"steel",22,top="lamp")
            d.pipe((u,1.67,-3.969),(u,1.67,-3.985),.043,"lamp",tip=.031,n=16)
        for y in (1.555,1.781):
            studs(d,(x-.184,y,-3.953),(x+.184,y,-3.953),3,.009,"hub",(0,0,-1))
        d.pipe((s*.833,1.047,-3.978),(s*.833,1.047,-4.005),.052,"hub",cap="silver",n=16)
        d.bar((s*.687,2.033,-3.76),(s*.687,2.295,-3.31),.027,.023,"weld")
        for z,y in ((-3.618,2.141),(-3.44,2.244)):
            d.handle((s*.836,y,z),.126,.031,.009,"armor",rotation(x=-29))
    p.block((0,2.194,-3.543),(1.283,.044,.496),"panel",.026,rotation(x=-29))
    for i in range(4):
        d.block((0,2.119+.034*i,-3.724+.061*i),(.666,.018,.036),"hub",.007,rotation(x=-29))


def tube_caps(d,s,z0,y,count):
    # Each recessed canister has a hinged circular lid and diagonal toggle.
    for i in range(count):
        z = z0+i*.231
        d.pipe((s*1.339,y,z),(s*1.396,y,z),.11,"axle",n=18)
        d.pipe((s*1.389,y,z),(s*1.418,y,z),.104,"hub",tip=.098,cap="armor",n=18)
        d.block((s*1.42,y+.081,z-.054),(.04,.038,.057),"alloy",.005)
        d.pipe((s*1.433,y+.069,z-.044),(s*1.44,y-.069,z+.038),.012,"steel",n=7)
        d.block((s*1.438,y-.052,z+.038),(.018,.056,.037),"silver",.005,rotation(x=-32))
        d.pipe((s*1.411,y-.079,z+.05),(s*1.446,y-.079,z+.05),.014,"hub",n=8)
        if i%3==0:
            d.tube([(s*1.42,y-.072,z+.071),(s*1.452,y-.129,z+.053),
                    (s*1.446,y-.134,z-.019),(s*1.414,y-.063,z-.072)],.004,"steel")


def locker(p,d,s,z,y,w,h,x):
    p.rounded((s*(x-.173),y,z),(.346,h,w),"armor",.015)
    d.block((s*(x+.004),y,z),(.014,h-.028,w-.028),"hub",.006)
    d.rounded((s*(x+.017),y,z),(.028,h-.055,w-.059),"panel",.006)
    for t in SIDES:
        u = z+t*w*.279
        d.pipe((s*(x+.03),y-h*.425,u-.041),(s*(x+.03),y-h*.425,u+.041),.012,"hub")
        d.block((s*(x+.035),y+h*.343,u),(.025,.081,.037),"steel",.005)
        d.stud((s*(x+.047),y+h*.32,u),(s,0,0),.009,"alloy")


def equipment(m):
    p,d = m.body,m.parts["Detail"]
    p.rounded((0,1.596,-.108),(2.566,.439,2.202),"panel",.042,top="grip")
    for s in SIDES:
        p.rounded((s*1.059,1.566,.083),(.598,.558,1.899),"armor",.021)
        p.rounded((s*1.025,.861,.233),(.654,.765,1.205),"armor",.02)
        for y,n in ((1.447,8),(1.682,7)):
            tube_caps(d,s,-.724,y,n)
        for y in (.63,.86,1.09):
            tube_caps(d,s,-.227,y,5)
        locker(p,d,s,.901,1.693,.233,.237,1.389)
        for y in (.477,1.229,1.303,1.835):
            d.block((s*1.337,y,.232 if y<1.3 else .083),
                    (.084,.041,1.22 if y<1.3 else 1.91),"hub",.009)
        for z in (-.386,.85):
            d.block((s*1.32,.865,z),(.085,.783,.047),"hub",.009)
        # Two recessed treads and a cylindrical canister below each upper rack.
        p.rounded((s*1.028,.858,-.95),(.513,.821,.427),"axle",.035)
        for z in (-1.174,-.739):
            p.block((s*1.245,.861,z),(.332,.834,.053),"armor",.009)
        for y in (.461,.753,1.056):
            p.block((s*1.281,y,-.954),(.307,.045,.434),"grip",.007)
            for i in range(5):
                d.block((s*1.336,y+.024,-1.099+i*.069),(.168,.009,.023),"steel",.004)
        d.pipe((s*1.242,.736,-.553),(s*1.242,1.229,-.553),.071,"trim",n=14)
        d.pipe((s*1.242,.884,-.553),(s*1.242,1.175,-.553),.074,"silver",n=14)
        for y in (.843,1.203):
            d.pipe((s*1.242,y,-.553),(s*1.242,y+.031,-.553),.079,"axle",n=14)
        d.handle((s*1.353,1.955,-1.108),.514,.067,.013,"armor",rotation(z=-s*90))
        d.bar((s*1.124,1.868,-1.107),(s*1.124,1.868,-.812),.046,.075,"armor")
        locker(p,d,s,.36,2.016,.428,.396,1.094)
        d.handle((s*.91,2.211,.36),.158,.032,.009,"hub",rotation(y=90))
    # Exposed air cleaner and swan-neck pipe behind the driver's door.
    p.lathe((-1.092,2.168,-.848),(-1.092,2.168,-.178),[
            (0,.149),(.049,.188),(.119,.197),(.902,.197),(.986,.171),(1,.133)],"hull",28)
    for z in (-.691,-.465,-.323):
        d.pipe((-1.092,2.168,z-.014),(-1.092,2.168,z+.014),.205,"hub",n=28)
        d.block((-1.092,1.921,z),(.25,.189,.044),"hub",.01)
    d.tube([(-1.092,2.168,-.844),(-1.092,2.168,-.938),(-1.092,2.119,-1.002),
            (-1.092,1.973,-1.031),(-1.092,1.697,-1.031)],.081,"hub",12)
    d.pipe((-1.092,2.322,-.715),(-1.092,2.418,-.715),.103,"axle",n=18)
    d.pipe((-1.092,2.404,-.715),(-1.092,2.459,-.715),.181,"armor",tip=.158,n=20)
    p.rounded((1.012,2.005,-.614),(.531,.39,.668),"armor",.043)
    for i in range(8):
        d.block((1.285,2.045,-.876+i*.072),(.039,.201,.043),"hub",.005,rotation(y=24))
    d.pipe((.831,2.185,-.732),(.831,2.224,-.732),.085,"hub",n=18)
    d.handle((.831,2.212,-.732),.107,.023,.009,"steel")
    for x in (-.494,.494):
        for i in range(6):
            d.block((x,1.82,-.69+.112*i),(.298,.029,.061),"hub",.006)


def bed(m):
    p,d = m.body,m.parts["Detail"]
    # Two distinct wheel openings, recess for the inter-axle box and a
    # raised, open runway on each side of the turntable.
    edge = [(1.025,1.396),(1.12,1.396),(1.231,1.525),(2.088,1.525),
            (2.211,1.396),(2.791,1.396),(2.906,1.525),(3.666,1.525),
            (3.861,1.314),(3.911,1.314),(3.972,1.669),(2.753,1.669),
            (2.753,1.833),(1.025,1.833)]
    for s in SIDES:
        plate(p,s*1.178,.581,edge,"hull")
        for (z,y),(v,h) in zip(edge[:9],edge[1:10]):
            d.bar((s*1.468,y+.029,z),(s*1.468,h+.029,v),.019,.046,"weld")
        locker(p,d,s,2.502,1.641,.534,.417,1.466)
        for i in range(3):
            z = 1.238+i*.339
            d.rounded((s*1.197,1.836,z),(.485,.021,.329),"grip",.006)
            d.block((s*1.469,1.732,z),(.039,.115,.049),"hub",.007)
            d.stud((s*1.49,1.711,z),(s,0,0),.012,"steel")
        for i in range(11):
            d.block((s*1.183,1.673,2.858+i*.091),(.442,.017,.031),"grip",.004)
        d.pipe((s*1.46,1.59,3.588),(s*1.491,1.59,3.588),.033,"hub",cap="amber",n=16)
        d.tube([(s*.978,1.712,2.782),(s*.978,1.768,2.85),(s*.978,1.768,3.567),
                (s*.978,1.661,3.624)],.013,"armor")
        d.rounded((s*1.175,1.516,3.968),(.482,.224,.069),"hub",.018)
        for i,tile in enumerate(("red","red","silver","amber")):
            d.rounded((s*(1.025+i*.099),1.509,4.006),(.09,.116,.031),tile,.009)
        for i in range(9):
            d.pipe((s*(.973+i*.05),1.439,4.026),(s*(.973+i*.05),1.593,4.026),.006,"axle")
        d.bar((s*.956,1.444,4.023),(s*1.397,1.444,4.023),.012,.013,"axle")
        # The operator's small hooded control panel is on the left rear corner.
        if s<0:
            d.rounded((-1.207,1.718,3.729),(.421,.146,.328),"panel",.019)
            d.block((-1.207,1.795,3.747),(.369,.039,.259),"axle",.012,rotation(x=13))
            for u in (-1.343,-1.297,-1.246,-1.188,-1.132):
                d.pipe((u,1.797,3.824),(u,1.821,3.824),.015,"steel",n=9)
            d.block((-1.208,1.833,3.619),(.414,.024,.307),"armor",.012,rotation(x=-29))
    p.block((0,1.11,3.806),(1.885,.693,.388),"armor",.06)
    p.rounded((0,.776,3.807),(1.339,.52,.339),"axle",.064)
    d.block((0,.797,3.988),(.419,.355,.061),"hub",.023)
    d.pipe((0,.789,4.003),(0,.789,4.109),.127,"armor",tip=.117,cap="alloy",n=20)
    m.joint("TailLight",(1.177,1.508,4.02))


def turn(part,origin,rot):
    base = Vector(origin)
    part.verts[:] = [base+rot @ (Vector(v)-base) for v in part.verts]
    part.pivot = base+rot @ (part.pivot-base)


def stabilizers(m):
    # Construct at ground contact first, then fold up for the flat road rig.
    # With the cab facing -Z, +80 degrees around Z opens the left support.
    p,d = m.body,m.parts["Detail"]
    for s,side in zip(SIDES,"LR"):
        root = (s*.335,.736,4.195)
        p.rounded((s*.335,.745,3.821),(.408,.482,.343),"armor",.04)
        d.pipe((s*.335,.736,3.937),(s*.335,.736,4.224),.197,"hub",n=18)
        d.pipe(root,(s*.335,.736,4.356),.086,"alloy",n=18)
        d.stud((s*.335,.736,4.354),(0,0,1),.064,"hub")
        arm = m.joint("Jack"+side,root)
        tip = Vector((s*2.08,.157,4.215))
        def at(t):
            return arm.pivot.lerp(tip,t)
        arm.pipe(at(-.02),at(.09),.136,"hub",tip=.155,n=16)
        arm.pipe(at(.065),at(.454),.115,"armor",n=18)
        for t in (.075,.398):
            arm.pipe(at(t),at(t+.041),.13,"hub",n=18)
        arm.pipe(at(.427),at(.959),.077,"steel",n=16)
        arm.pipe(at(.592),at(.882),.091,"axle",n=16)
        for i in range(11):
            arm.pipe(at(.602+i*.024),at(.614+i*.024),.101,"rubber",tip=.096,n=12)
        arm.pipe(at(.86),at(.994),.109,"hub",n=16)
        arm.pipe((s*2.08,.157,4.071),(s*2.08,.157,4.349),.087,"alloy",n=16)
        arm.tube([at(.048)+Vector((0,.026,.097)),at(.104)+Vector((0,.067,.117)),
                  at(.318)+Vector((0,.067,.123)),at(.395)+Vector((0,.015,.096))],.012,"axle")
        # A thick tapered blade with a steel scraper and two triangular ribs.
        plate(arm,s*2.104,.666,[(4.043,.035),(4.791,0),(4.806,.042),
              (4.356,.107),(4.172,.221),(4.043,.185)],"armor")
        arm.block((s*2.104,.022,4.768),(.666,.044,.074),"alloy",.008)
        for x in (1.871,2.321):
            plate(arm,s*x,.035,[(4.124,.164),(4.725,.038),(4.253,.219),(4.126,.285)],"hub")
            arm.block((s*x,.158,4.217),(.053,.184,.198),"armor",.017)
        for i in range(5):
            arm.stud((s*(1.843+i*.128),.05,4.737),(0,1,0),.014,"hub")
        assert abs(min(v[1] for v in arm.verts))<.001
        turn(arm,root,rotation(z=s*SWING))


def carriage(m):
    p = m.joint("Turret",RING)
    d = m.joint("Turret_Detail",RING)
    m.body.pipe((0,1.436,RING[2]),(0,1.538,RING[2]),.584,"axle",n=32)
    p.pipe((0,1.526,RING[2]),(0,1.638,RING[2]),.562,"hub",tip=.542,n=32)
    d.ring((0,1.586,RING[2]),.555,.014,"alloy",n=32)
    # The trunnion cheeks are open at the back for the recoiling breech.
    p.block((0,1.648,3.153),(1.142,.155,.527),"armor",.069)
    for s in SIDES:
        plate(p,s*.407,.199,[(2.423,1.6),(3.748,1.6),(3.748,1.842),
              (3.573,2.166),(3.228,2.237),(2.901,1.908)],"hull")
        plate(d,s*.514,.028,[(2.781,1.688),(3.586,1.688),(3.586,1.792),
              (3.452,1.979),(3.214,1.978)],"panel")
        p.pipe((s*.34,GUN[1],GUN[2]),(s*.57,GUN[1],GUN[2]),.174,"armor",n=24)
        d.pipe((s*.567,GUN[1],GUN[2]),(s*.592,GUN[1],GUN[2]),.127,"hub",n=20)
        for a,b in circle(8):
            d.stud((s*.591,GUN[1]+a*.102,GUN[2]+b*.102),(s,0,0),.013,"alloy")
        d.rounded((s*.564,1.864,3.098),(.137,.224,.343),"hub",.024)
        d.pipe((s*.557,1.867,3.084),(s*.697,1.867,3.084),.058,"alloy",n=14)
        d.ring((s*.689,1.867,3.084),.124,.012,"steel",rotation(z=90),24)
        for a,b in circle(3):
            d.pipe((s*.689,1.867,3.084),(s*.689,1.867+a*.122,3.084+b*.122),.009,"hub",n=7)
        d.pipe((s*.679,1.989,3.084),(s*.761,1.989,3.084),.019,"rubber",n=10)
        d.tube([(s*.562,1.87,2.964),(s*.628,1.894,2.83),(s*.588,1.809,2.724),
                (s*.442,1.665,2.736)],.018,"axle")
    # Loading tray alongside the breech, hand lever and rear power box.
    p.rounded((.593,1.84,3.714),(.244,.182,.651),"hub",.019)
    for x in (.524,.676):
        d.bar((x,1.93,3.519),(x,1.93,4.072),.049,.057,"steel",.008)
    d.block((.602,1.844,4.005),(.26,.143,.053),"armor",.01)
    d.rounded((-.588,1.87,3.676),(.18,.258,.25),"panel",.022)
    d.pipe((-.588,1.84,3.791),(-.588,1.992,3.878),.019,"steel")
    d.pipe((-.588,1.968,3.866),(-.588,2.044,3.904),.026,"rubber")
    m.hit("Turret",(0,1.986,2.693),(1.278,.887,2.438))


def cradle(m):
    p = m.joint("Cradle",GUN)
    d = m.joint("Cradle_Detail",GUN)
    y = GUN[1]
    # Open-sided recoil housing with angled shoulders and perforated covers.
    p.pipe((-.417,y,GUN[2]),(.417,y,GUN[2]),.147,"hub",n=22)
    p.hull([(y-.223,.638,2.137,.083,0,2.176),
            (y-.142,.813,2.261,.062,0,2.129),
            (y+.089,.813,2.392,.053,0,2.066),
            (y+.327,.585,2.503,.032,0,2.01)],"hull",top="panel")
    p.rounded((0,y+.34,2.062),(.587,.035,2.294),"panel",.011)
    for s in SIDES:
        for i in range(3):
            z = 1.671+i*.36
            for h in (.145,.206,.267):
                x = .407-(h-.089)*.479
                d.block((s*(x+.004),y+h,z),(.011,.026,.257),"axle",.004,rotation(z=s*25.6))
                d.block((s*(x+.011),y+h+.012,z),(.023,.011,.259),"armor",.004,rotation(z=s*25.6))
        for z in (1.148,2.874):
            d.rounded((s*.415,y-.026,z),(.037,.193,.283),"panel",.008)
            for h in (-.086,.034):
                studs(d,(s*.434,y+h,z-.137),(s*.434,y+h,z+.137),3,.009,"hub",(s,0,0))
        studs(d,(s*.233,y+.357,.957),(s*.233,y+.357,3.122),11,.012,"hub",(0,1,0))
        d.bar((s*.399,y-.113,1.37),(s*.399,y-.113,2.639),.021,.025,"weld")
        # Forward cylinders, sleeves and clevises travel with the housing.
        a = Vector((s*.339,y+.072,.649))
        b = Vector((s*.351,y-.37,2.122))
        p.pipe(a,b,.073,"armor",n=16)
        p.pipe(a,a.lerp(b,.498),.092,"hull",n=18)
        d.pipe(a.lerp(b,.436),a.lerp(b,.504),.1,"hub",n=18)
        d.pipe(a.lerp(b,.486),a.lerp(b,.651),.081,"steel",n=16)
        p.pipe((s*.201,a.y,a.z),(s*.389,a.y,a.z),.094,"armor",n=16)
        d.block((s*.349,y-.251,2.105),(.115,.292,.201),"hub",.023)
        d.pipe(b-Vector((.109,0,0)),b+Vector((.109,0,0)),.065,"alloy",n=12)
    p.pipe((0,y,1.306),(0,y,.647),.214,"hub",tip=.196,n=28)
    d.ring((0,y,.649),.194,.012,"armor",rotation(x=90),28)
    # Shielded sight unit just above the nose of the cradle.
    d.block((-.244,y+.394,1.264),(.142,.134,.127),"hub",.019)
    d.rounded((-.244,y+.496,1.264),(.185,.147,.206),"armor",.018)
    d.pipe((-.244,y+.497,1.168),(-.244,y+.497,1.141),.061,"axle",cap="optic",n=14)
    d.handle((-.244,y+.347,1.26),.226,.267,.015,"panel")
    for t in SIDES:
        d.bar((-.244+t*.109,y+.356,1.435),(-.244+t*.109,y+.612,1.268),.024,.027,"panel")


def tube(m):
    p = m.joint("Emitter",TIP)
    y = GUN[1]
    def at(offset):
        return (0,y,TIP[2]+offset)
    p.lathe(at(6.649),at(.624),[(0,.161),(.115,.161),(.13,.144),
            (.486,.133),(.499,.121),(.842,.107),(1,.102)],"armor",32)
    p.pipe(at(5.888),at(5.11),.154,"alloy",tip=.142,n=32)
    for z,r,w in ((5.942,.165,.062),(5.143,.15,.035),(3.692,.145,.041)):
        p.pipe(at(z),at(z-w),r,"hub",n=32)
    p.pipe(at(.846),at(.505),.116,"coal",tip=.135,n=32)
    p.pipe(at(.687),at(.658),.137,"alloy",n=32)
    # Three actual pairs of open ports. The upper and lower webs bridge
    # annular baffles without a solid core showing through the openings.
    for z in (0,.163,.326,.489):
        # A closed annulus avoids the automatic end caps of a solid lathe.
        n = 32
        start = len(p.verts)
        profile = [(0,.135),(.006,.139),(.055,.139),(.061,.129),
                   (.061,.08),(.056,.0775),(.005,.0775),(0,.08)]
        for t,r in profile:
            p.verts.extend(Vector((a*r,y+b*r,TIP[2]+z+t)) for a,b in circle(n))
        for i in range(len(profile)):
            u,v = start+i*n,start+(i+1)%len(profile)*n
            for j in range(n):
                k = (j+1)%n
                p.face((u+j,u+k,v+k,v+j),"night" if i==5 else "coal")
    for s in SIDES:
        arc = [tau*.25*s+.514-i*.1285 for i in range(9)]
        profile = [(r*cos(a),r*sin(a)) for r,angles in ((.137,arc),(.093,arc[::-1])) for a in angles]
        p.sweep([[Vector((x,y+h,TIP[2]+z)) for x,h in profile] for z in (.032,.531)],"coal")
    # Keep the slide bounds concentric with the bore. FleetView measures the
    # muzzle from the centre of its forward face, including during recoil.
    p.pipe((0,y,3.073),(0,y,3.625),.185,"axle",n=24)
    p.rounded((0,y,3.655),(.487,.464,.496),"armor",.048)
    p.rounded((0,y,3.917),(.429,.419,.072),"hub",.018)
    p.pipe((0,y,3.934),(0,y,3.972),.132,"axle",n=20)
    p.pipe((0,y,3.97),(0,y,3.982),.099,"alloy",cap="coal",n=18)
    for x in (-.174,.174):
        studs(p,(x,y-.169,3.955),(x,y+.169,3.955),4,.012,"steel")
    p.block((0,y+.151,3.968),(.22,.047,.03),"alloy",.008)


def pcl181():
    m = Assembly("ChinaSokol",dict(hull="555a3f",armor="50563c",panel="595e42",
                 hub="4a5038",grip="555941",weld="4f533b",axle="302f2a",wood="795d3e"),
                 camo=("494631","323627","b59670"),screen=(1.295,2.351,2.871),spray=1.53)
    m.joint("Detail")
    chassis(m)
    cab(m)
    bow(m)
    equipment(m)
    bed(m)
    stabilizers(m)
    carriage(m)
    cradle(m)
    tube(m)
    # All six ride in the protected cab. Keep their road positions independent
    # of traverse. The aft crew work from the ground when the gun is laid.
    m.joint("SeatDriver",(-.804,1.893,-2.671))
    m.joint("SeatCabR",(.804,1.893,-2.671))
    for i,x in enumerate((-1.049,-.427,.427,1.049)):
        m.joint(f"SeatPassenger{i}",(x,1.892,-1.62))
    breach(m,(-.816,2.998,-1.859),.412)
    debris(m,1.465,3.916)
    assert abs(min(v[2] for v in m.body.verts)-BOW)<.002
    assert abs(max(v[2] for v in m.body.verts)-STERN)<.002
    for name in ("Wheel00","Wheel10"):
        w = m.parts[name]
        assert abs(max((Vector(v)-w.pivot).yz.length for v in w.verts)-RADIUS)<.001
    slide = m.parts["Emitter"]
    assert abs(min(v[2] for v in slide.verts)-TIP[2])<.001
    for axis in (0,1):
        values = [v[axis] for v in slide.verts]
        assert abs((max(values)+min(values))*.5-GUN[axis])<.001
    road_tip = GUN[2]-(GUN[2]-TIP[2])*cos(radians(ROAD))
    assert abs(max(v[2] for v in m.parts["JackL"].verts)-road_tip-10)<.01
    return m


def master():
    model = pcl181()
    # The shared finish takes Blender coordinates, +Y pointing towards the cab.
    model.build(service=.73,dust=.57,muzzle=-model.parts["Emitter"].pivot.z,
                wear=[((s*1.333,.956,.713),(4.,3.16,2.)) for s in SIDES]+[
                      ((s*1.186,-3.324,1.661),(3.4,1.9,5.)) for s in SIDES]+[
                      ((.792,2.31,3.014),(2.64,2.64,5.))],
                fuel=[(.831,.732,2.206)],exhaust=((.63,.8,.632),(4.,3.24,3.)))
