"""M1085A1 long cargo FMTV. Dimensions and A1 R cab from the BAE sheet.
https://generalstaff.org/CDA/Veh/FMTV/FMTV_M1085.pdf
Frame plan, spare carrier, rear crossmember, dropsides and ladder, figures 1-12/13
https://combatindex.com/store/tech_man/Sample/M1083/TM_9-2320-366-10-1.pdf#page=22
Side, front, rear and three-quarter photographs of the long bed and cab
https://www.akerush.com/fmtv-m1085
https://midwestmilitaryequipment.com/1996-stewart-stevenson-m1085-lwd-long-wheel-base-mtv-6x6-cargo-truck/
https://man.fas.org/dod-101/sys/land/m1085.gif
The removable cover and two facing benches are the Holdfast supply fit.
"""
from math import cos, sin, pi, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation

AXLES = (-3.036,1.464,2.927)
TRACK = 1.0225
RADIUS = .605
HEAD,TAIL,DECK = -1.822,4.38,1.374
CENTER = (HEAD+TAIL)/2
FMTV_PAINT = dict(hull="a89069",panel="ac9773",armor="89775a",axle="302f2a",
                  hub="8f805f",web="675e48",grip="665f49")
FMTV_WEATHER = dict(dust=.37,service=.78)


def plate(p,x,w,points,paint):
    p.sweep([[Vector((u,y,z)) for z,y in points] for u in (x-w/2,x+w/2)],paint)


def tyre(p,center,axis):
    along = Vector(axis)
    up = Vector((0,1,0))
    tangent = along.cross(up)
    def at(u,y=0,z=0):
        return Vector(center)+along*u+up*y+tangent*z
    p.lathe(at(-.1975),at(.1975),[(0,.274),(.006,.437),(.065,.529),(.151,.58),
            (.849,.58),(.935,.529),(.994,.437),(1,.314),(.912,.276)],"rubber",48)
    # Stagger the XZL shoulder blocks across the centre groove. Project the
    # two tread layers onto their own radii so the contact radius stays true.
    for i in range(29):
        for s in SIDES:
            base = (i+(s+1)*.25)*tau/29
            for lo,hi,skew in ((.004,.081,-.039),(.085,.177,.027)):
                def lug(x,t,r):
                    a=base+(t+skew*(x-lo)/(hi-lo))/.605
                    r-=max(0,x-.136)*.89
                    return at(s*x,r*cos(a),r*sin(a))
                outline=[(lo,-.029),(lo+.013,-.037),(hi,-.037),(hi,.022),(hi-.02,.034),(lo,.034)]
                p.sweep([[lug(x,t,r) for x,t in outline[::s]] for r in (.553,RADIUS)],"rubber")
    def bead(r,u,d,tile):
        line=[at(u,r*a,r*b) for a,b in circle(40)]
        p.tube(line+line[:1],d,tile,6)
    for r,u,d in ((.467,.19,.006),(.352,.195,.005),(.306,.193,.008)):
        bead(r,u,d,"rubber")
    p.lathe(at(-.127),at(.19),[(0,.261),(.958,.302),(1,.296),(.996,.272),(.71,.262),
                              (.65,.21),(.898,.175),(.897,.088)],"hub",36)
    p.pipe(at(.121),at(.196),.112,"axle",tip=.083,n=20)
    p.pipe(at(.194),at(.208),.06,"hub",n=16)
    for n,r,u,d in ((20,.279,.185,.011),(10,.145,.157,.02),(8,.081,.193,.009)):
        for a,b in circle(n,pi/n):
            p.stud(at(u,r*a,r*b),along,d,"steel")
    for a,b in circle(10):
        p.pipe(at(.096,a*.222,b*.222),at(.108,a*.222,b*.222),.031,"ink",n=9)
    p.tube([at(.207),at(.211,.05,.011),at(.155,.155,.049),at(.163,.238,.057)],.011,"trim",8)
    p.block(at(.158,.232,.057),(.042,.038,.046),"alloy",.007)


def ladder(m):
    p = m.body
    for s,side in zip(SIDES,"LR"):
        p.rounded((s*.482,.982,-.026),(.136,.291,8.427),"axle",.013)
        tag = f"Wheel{int(s>0)}0"
        center = (s*TRACK,RADIUS,AXLES[0])
        tyre(m.joint(tag,center),center,(s,0,0))
        for i,z in enumerate(AXLES[1:],1):
            m.copies.append((tag[:-1]+str(i),tag,(s*TRACK,RADIUS,z),0))
        m.hit("Track"+side,(s*TRACK,RADIUS,(AXLES[0]+AXLES[-1])/2),
              (.395,2*RADIUS,AXLES[-1]-AXLES[0]+2*RADIUS))
    for z in AXLES:
        p.pipe((-TRACK,RADIUS,z),(TRACK,RADIUS,z),.103,"axle",n=16)
    for s in SIDES:
        p.rounded((s*.857,.868,-.968),(.57,.541,1.336),"panel",.057)
    p.block((0,1.282,-2.193),(2.136,.381,.406),"panel",.032)
    p.block((-.52,1.683,-2.193),(.908,.422,.406),"panel",.02)
    p.block((-.52,2.18,-2.241),(.908,.624,.304),"armor",.028)


def carrier(p):
    # The spare pivots down on the right of the cab, beside the air cleaner.
    tyre(p,(.593,2.087,-2.158),(0,0,1))
    p.pipe((.593,2.087,-2.428),(.593,2.087,-1.92),.071,"steel",n=16)
    p.bar((.593,2.087,-2.411),(1.081,1.425,-2.411),.086,.107,"hub")
    p.bar((.593,2.087,-2.414),(.164,1.425,-2.414),.086,.107,"hub")
    p.pipe((1.096,1.416,-2.436),(1.096,1.416,-1.899),.064,"hub",cap="steel")
    p.tube([(.405,1.444,-1.944),(.526,2.234,-1.937),(.566,2.679,-2.018),
            (.566,2.699,-2.249),(.566,2.589,-2.359),(.566,1.461,-2.376)],.026,"web")
    p.block((.566,2.693,-2.189),(.089,.037,.136),"steel",.014)
    p.rounded((1.124,1.219,-2.182),(.134,.266,.319),"armor",.017)
    for z in (-2.271,-2.186,-2.101):
        p.pipe((1.176,1.24,z),(1.207,1.24,z),.024,"trim",cap="hub")
    p.rounded((.777,1.28,-1.966),(.322,.349,.145),"olive",.029)
    for s in SIDES:
        p.bar((.777+s*.123,1.146,-1.892),(.777-s*.123,1.409,-1.892),.019,.014,"olive")
    p.block((.777,1.29,-1.885),(.336,.052,.014),"web")
    p.pipe((-.776,1.407,-2.167),(-.776,2.699,-2.167),.205,"trim",n=22)
    for y in (1.616,2.05,2.377,2.659):
        p.pipe((-.776,y,-2.167),(-.776,y+.041,-2.167),.222,"hub",n=22)
    p.pipe((-.776,2.693,-2.167),(-.776,2.794,-2.167),.179,"armor",tip=.208,n=22)
    p.pipe((-.776,2.789,-2.167),(-.776,2.835,-2.167),.218,"panel",n=22)
    for i in range(8):
        p.block((-.987,2.051+i*.044,-2.225),(.043,.021,.237),"hub",.005)
    p.tube([(-1.051,1.301,-2.219),(-1.108,1.415,-2.213),
            (-1.108,1.941,-2.232),(-.974,2.088,-2.237)],.026,"steel",9)
    for i in range(6):
        p.rounded((-.334,2.556+i*.034,-2.499),(.469,.019,.029),"trim",.006)


def running_details(p):
    for z in AXLES:
        p.bulb((-.071,.607,z),(.239,.227,.243),"axle",20,10)
        p.pipe((-.071,.61,z-.154),(-.071,.61,z-.273),.151,"steel",tip=.102,n=14)
        for s in SIDES:
            p.pipe((s*.667,.605,z),(s*.885,.605,z),.192,"trim",n=18)
            p.pipe((s*.594,.58,z+.073),(s*.559,.967,z+.302),.041,"steel",n=10)
            p.pipe((s*.559,.966,z+.302),(s*.534,1.18,z+.427),.061,"axle")
            for a in (-.093,.093):
                p.bar((s*.465,.546,z+a),(s*.465,.829,z+a),.044,.033,"steel")
    p.tube([(-.071,.624,-3.036),(-.06,.833,-1.196),(-.06,.833,.493),
            (-.071,.622,1.464),(-.071,.622,2.927)],.067,"axle",12)
    for s in SIDES:
        for i in range(5):
            length=.735-i*.081
            for a in SIDES:
                p.bar((s*.451,.754+i*.021,AXLES[0]),(s*.451,.849+i*.021,AXLES[0]+a*length),
                      .117,.019,"steel")
                p.bar((s*.454,1.036-i*.022,2.196),(s*.454,.876-i*.022,2.196+a*length),
                      .141,.023,"axle")
        p.pipe((s*.437,.938,2.196),(s*.692,.938,2.196),.184,"hub",cap="axle",n=16)
        for z in (-1.491,-.641):
            p.rounded((s*.861,.868,z),(.584,.557,.055),"hub",.022)
            p.bar((s*1.132,.593,z),(s*.54,.593,z),.06,.073,"axle")
        p.pipe((s*1.014,1.113,-1.309),(s*1.08,1.187,-1.309),.071,"steel",cap="trim",n=14)
        p.rounded((s*.926,.847,.262),(.502,.459,.571),"armor",.027)
        p.rounded((s*1.184,.852,.261),(.031,.408,.511),"panel",.014)
        for z in (.107,.406):
            p.block((s*1.21,.877,z),(.045,.119,.056),"hub",.006)
        for z in (1.017,1.397,1.783,2.62,2.973,3.39):
            p.stud((s*.551,.964,z),(s,0,0),.021,"hub")
        p.rounded((s*1.009,.657,3.66),(.425,.938,.039),"rubber",.013,rotation(x=7))
        p.bar((s*1.02,1.285,3.432),(s*1.02,.951,3.663),.408,.042,"axle")
        p.bar((s*.524,1.054,3.692),(s*1.167,1.126,3.595),.053,.068,"hub")
        p.block((s*.938,.797,4.184),(.468,.28,.267),"axle",.028)
        for i,tile in enumerate(("red","red","lamp")):
            x=s*(1.086-i*.149)
            p.pipe((x,.781,4.292),(x,.781,4.332),.071,"trim",cap=tile,n=16)
        p.bar((s*.98,.641,4.237),(s*.55,1.032,4.048),.079,.071,"hub")
    p.rounded((0,.782,4.221),(1.701,.32,.128),"axle",.018)
    p.pipe((0,.797,4.285),(0,.797,4.361),.095,"hub",n=18)
    p.tube([(-.148,.807,4.27),(-.121,.759,4.386),(0,.728,4.401),
            (.121,.759,4.386),(.148,.807,4.27)],.03,"steel",10)
    p.block((0,.521,4.281),(2.318,.081,.103),"armor",.014)
    for s in SIDES:
        p.bar((s*.548,.521,4.281),(s*.548,.755,4.189),.076,.09,"armor")


def cab(m):
    p = m.body
    p.rounded((0,.998,-4.255),(2.432,.353,.254),"panel",.022)
    p.hull([(1.086,2.173,.504,.061,0,-4.046),(1.345,2.184,.702,.057,0,-3.974)],"hull")
    # Keep the doorway open all the way to the footwell when the doors swing.
    p.hull([(1.345,2.184,.159,.047,0,-4.2455),(1.904,2.182,.159,.047,0,-4.2455),
            (2.727,2.151,.159,.047,0,-3.9295)],"hull")
    p.rounded((0,2.019,-2.551),(2.136,1.396,.1),"hull",.024)
    p.rounded((0,1.359,-3.273),(2.144,.109,1.471),"trim",.018)
    p.rounded((0,1.762,-4.096),(2.09,.266,.309),"coal",.032)
    p.block((0,1.367,-4.034),(2.164,.139,.459),"axle",.011)
    p.hull([(2.711,2.167,1.558,.068,0,-3.257),(2.822,2.122,1.512,.073,0,-3.245),
            (2.845,1.965,1.386,.074,0,-3.241)],"panel")
    p.rounded((0,2.294,-4.203),(2.031,.849,.061),"trim",.021,rotation(x=20))
    p.rounded((0,2.299,-4.223),(1.991,.798,.041),"glass",.018,rotation(x=20))
    for s,side in zip(SIDES,"LR"):
        door=m.joint("CabDoor"+side,(s*1.108,1.766,-4.257))
        p.rounded((s*1.039,2.032,-2.814),(.105,1.386,.619),"hull",.018)
        p.bar((s*1.051,1.935,-4.217),(s*1.044,2.696,-3.907),.09,.094,"trim",.013)
        p.bar((s*1.063,1.363,-3.116),(s*1.063,2.705,-3.116),.092,.045,"trim")
        p.rounded((s*.562,1.487,-3.499),(.552,.206,.551),"coal",.043)
        p.rounded((s*.562,1.806,-3.204),(.558,.748,.126),"trim",.036,rotation(x=8))
        p.rounded((s*.562,2.203,-3.161),(.367,.181,.152),"coal",.04)
        plate(door,s*1.09,.058,[(-4.256,1.113),(-3.738,1.113),(-3.553,1.41),
                 (-3.119,1.41),(-3.119,2.717),(-3.985,2.717),(-4.256,1.937)],"hull")
        for height,w,tile in ((0,.036,"trim"),(.027,.053,"glass")):
            plate(door,s*1.118,w,[(-4.178+height,1.956+height),(-3.182-height,2.028+height),
                  (-3.182-height,2.639-height),(-3.949+height,2.639-height)],tile)
        p.rounded((s*1.087,2.326,-2.806),(.037,.625,.439),"trim",.015)
        p.rounded((s*1.103,2.326,-2.806),(.024,.579,.398),"glass",.009)
        door.rounded((s*1.348,2.273,-3.953),(.178,.496,.089),"panel",.023)
        door.tube([(s*1.096,1.921,-4.217),(s*1.352,1.996,-3.979),
                (s*1.352,2.594,-3.979),(s*1.088,2.678,-3.99)],.019,"hub",8)
        p.block((s*.958,1.357,-3.075),(.474,.098,1.131),"axle",.027)
        p.bar((s*.965,1.353,-3.618),(s*.965,.896,-3.795),.477,.076,"axle")
        p.bar((s*.958,1.349,-2.528),(s*.958,.637,-2.365),.471,.077,"axle")
        p.block((s*.97,.846,-4.007),(.405,.07,.371),"grip")
    m.joint("SeatDriver",(-.562,1.594,-3.499))
    m.joint("SeatCabR",(.562,1.594,-3.499))
    m.hit("Hull",(0,1.832,-3.388),(2.187,1.969,1.882))
    m.hit("Engine",(0,1.159,-2.71),(1.296,1.198,1.799))


def cab_fittings(m):
    p=m.parts["Detail"]
    p.rounded((0,1.398,-4.331),(1.767,.394,.028),"ink",.012)
    for i in range(4):
        y=1.222+i*.108
        p.block((0,y,-4.364),(1.779,.051,.062),"panel",.013,rotation(x=13))
        p.block((0,y+.019,-4.399),(1.723,.009,.013),"hull")
    p.rounded((0,.876,-4.337),(.749,.197,.121),"axle",.022)
    for j in range(13):
        p.block(((j-6)*.053,.873,-4.401),(.018,.113,.012),"grip")
    for s,tag in zip(SIDES,"LR"):
        door=m.parts["CabDoor"+tag]
        for x in (.327,.865):
            p.block((s*x,1.401,-4.381),(.058,.396,.029),"hull",.008)
        p.rounded((s*.891,.98,-4.384),(.572,.29,.047),"trim",.016)
        for x,r,tile in ((.767,.108,"lamp"),(1.027,.089,"amber")):
            p.pipe((s*x,.99,-4.384),(s*x,.99,-4.421),r+.024,"steel",n=20)
            p.pipe((s*x,.99,-4.419),(s*x,.99,-4.431),r,"silver",cap=tile,n=22)
            for i in range(-2,3):
                h=(r*r-(i*.025)**2)**.5
                p.bar((s*x+i*.025,.99-h,-4.429),(s*x+i*.025,.99+h,-4.429),.005,.006,tile)
        p.pipe((s*1.211,.966,-4.279),(s*1.223,.966,-4.279),.061,"trim",cap="red",n=14)
        p.rounded((s*.452,1.011,-4.383),(.186,.235,.092),"armor",.017)
        p.pipe((s*.452,.991,-4.415),(s*.452,.991,-4.429),.067,"steel",cap="coal",n=15)
        p.tube([(s*.396,1.033,-4.389),(s*.39,.913,-4.403),(s*.448,.866,-4.405),
                (s*.514,.906,-4.403),(s*.508,1.033,-4.387)],.022,"hub",9)
        for y in (.871,1.115):
            for x in (.281,.589,1.171):
                p.stud((s*x,y,-4.42),(0,0,-1),.011,"hub")
        p.rounded((s*.992,1.731,-4.335),(.103,.068,.032),"hub",.013)
        p.block((s*.991,1.732,-4.353),(.074,.046,.011),"amber",.004)
        m.drains.append((s*.992,1.701,-4.317,.136+s*.024))
        p.block((s*1.079,1.392,-3.022),(.099,.045,.979),"trim",.015)
        door.rounded((s*1.105,1.642,-3.31),(.046,.085,.183),"trim",.011)
        door.bar((s*1.145,1.661,-3.364),(s*1.145,1.661,-3.254),.024,.021,"silver")
        door.bar((s*1.152,2.002,-3.797),(s*1.152,2.643,-3.797),.032,.026,"hub")
        door.block((s*1.126,1.709,-4.105),(.031,.059,.151),"armor",.007)
        door.block((s*1.149,1.706,-4.105),(.026,.042,.112),"amber",.007)
        for y in (1.32,1.818):
            door.pipe((s*1.121,y-.061,-4.235),(s*1.121,y+.061,-4.235),.019,"hub")
            door.rounded((s*1.123,y,-4.171),(.029,.067,.129),"panel",.009)
            door.stud((s*1.144,y,-4.138),(s,0,0),.012)
        m.drains.extend([(s*1.117,1.8,-4.138,.165),(s*1.117,1.64,-3.335,.214)])
        door.bar((s*1.12,1.974,-4.179),(s*1.12,2.038,-3.13),.014,.022,"panel")
        door.rounded((s*1.347,2.273,-3.905),(.143,.459,.021),"steel",.01)
        door.tube([(s*1.125,1.815,-3.856),(s*1.356,1.898,-3.928),
                (s*1.352,2.089,-3.934)],.015,"hub")
        p.bar((s*1.016,1.931,-4.33),(s*1.007,2.705,-4.051),.028,.038,"panel")
        p.block((s*.91,2.747,-4.038),(.132,.074,.085),"armor",.013)
        p.block((s*.91,2.748,-4.084),(.099,.041,.016),"amber",.005)
        for x in (.796,1.169):
            p.bar((s*x,.621,-4.053),(s*x,.873,-4.053),.038,.041,"trim")
            p.bar((s*x,.621,-4.07),(s*x,.621,-3.889),.033,.041,"trim")
        for i in range(4):
            p.block((s*.982,.615,-4.042+i*.043),(.419,.031,.022),"steel")
        for i in range(8):
            p.block((s*.976,.886,-4.152+i*.041),(.38,.023,.016),"grip")
    p.pipe((-.562,1.707,-4.059),(-.562,1.856,-3.849),.037,"trim")
    p.ring((-.562,1.856,-3.849),.196,.016,"rubber",rotation(x=34))
    for x,z in circle(3):
        p.bar((-.562,1.856,-3.849),(-.562+.19*x,1.856-.106*z,-3.849+.159*z),.031,.026,"trim")
    for i in (-1,0,1):
        p.block((i*.184,2.752,-4.054),(.111,.069,.038),"hub",.014)
        p.block((i*.184,2.752,-4.08),(.084,.037,.019),"amber",.005)
        x=i*.599
        p.pipe((x+.21,1.862,-4.352),(x+.21,1.862,-4.416),.031,"trim",n=12)
        # Feather the runoff at the cab face, just below the three spindle seals.
        m.drains.append((x+.21,1.839,-4.316,(.147,.206,.118)[i+1]))
        p.bar((x+.21,1.87,-4.406),(x-.012,2.032,-4.386),.016,.021,"alloy")
        p.bar((x-.269,1.987,-4.377),(x+.227,2.047,-4.355),.019,.019,"rubber")
    for x in (-.713,-.492,.492,.713):
        p.rounded((x,2.846,-3.256),(.058,.014,1.242),"panel",.005)
    p.rounded((0,2.847,-3.161),(.772,.021,.838),"armor",.008,cut=.09)
    p.rounded((0,2.86,-3.161),(.704,.013,.782),"grip",.005,cut=.072)
    for s in SIDES:
        p.handle((s*.228,2.867,-2.878),.121,.029,.009,"hub")
        p.pipe((s*.236-.059,2.865,-3.538),(s*.236+.059,2.865,-3.538),.018,"armor",n=10)


def platform(m):
    p = m.body
    d = m.parts["Detail"]
    p.rounded((0,DECK-.046,CENTER),(2.414,.092,TAIL-HEAD-.092),"armor",.014)
    p.rounded((0,DECK+.293,HEAD),(2.408,.586,.078),"panel",.009)
    for i in range(13):
        d.block((0,1.218,HEAD+.19+i*.473),(2.338,.134,.077),"hub",.011)
    for i in range(15):
        d.block(((i-7)*.149,DECK+.002,CENTER),(.142,.008,6.072),"panel")
    for s,side in zip(SIDES,"LR"):
        d.block((s*1.161,DECK-.093,CENTER),(.092,.159,6.087),"armor",.019)
        for i in range(3):
            z = HEAD+.042+(i+.5)*2.033
            p.block((s*1.164,DECK+.27,z),(.063,.531,2.016),"hull",.012)
            for j in range(4):
                d.rounded((s*1.2,DECK+.051+j*.151,z),(.034,.06,1.986),"panel",.009)
            for a in (-.831,-.317,.327,.835):
                d.pipe((s*1.2,DECK,z+a-.088),(s*1.2,DECK,z+a+.088),.019,"hub",n=12)
                d.block((s*1.201,1.311,z+a),(.034,.105,.081),"hub",.006)
                d.stud((s*1.213,1.288,z+a),(s,0,0),.012,"steel")
                d.handle((s*1.201,1.612,z+a),.067,.024,.008,"alloy",rotation(z=-90*s,y=90))
        for i in range(4):
            z=HEAD+.041+i*2.033
            d.rounded((s*1.19,DECK+.274,z),(.06,.576,.083),"panel",.01)
            for a in (-1,1):
                if 0<=i+a<=3:
                    for y in (1.516,1.809):
                        d.bar((s*1.209,y,z+a*.047),(s*1.211,y+.021,z+a*.172),.022,.026,"hub")
                        d.stud((s*1.208,y+.019,z+a*.178),(s,0,0),.014,"steel")
        for z in (-1.48,-.773,.193,.981,1.642,2.327,3.318,3.943):
            d.handle((s*1.143,1.242,z),.139,.055,.013,"steel",rotation(x=180,y=90))
        bench=m.joint("Bench"+side,(s*1.115,DECK+.39,CENTER))
        for x in (.861,1.041):
            bench.rounded((s*x,DECK+.39,CENTER),(.162,.054,5.36),"web",.013)
        for i in range(5):
            z=CENTER+1.212*(i-2)
            bench.bar((s*.793,1.716,z),(s*1.121,1.716,z),.028,.06,"armor")
            d.block((s*1.114,1.538,z),(.037,.449,.063),"hub",.007)
            d.pipe((s*1.115,1.764,z-.069),(s*1.115,1.764,z+.069),.025,"steel")
        for i in range(6):
            m.joint("SeatPassenger"+str(i*2+int(s>0)),(s*.948,DECK+.419,CENTER+(i-2.5)*.884))
    g=m.joint("Gate",(0,DECK,TAIL))
    g.rounded((0,DECK+.275,TAIL-.016),(2.431,.55,.071),"hull",.013)
    for i in range(4):
        g.rounded((0,DECK+.056+i*.151,TAIL+.032),(2.365,.062,.039),"panel",.008)
    for x in (-1.133,-.596,.596,1.133):
        g.block((x,DECK+.281,TAIL+.034),(.064,.532,.032),"hull",.007)
        for y in (1.426,1.839):
            g.stud((x,y,TAIL+.039),(0,0,1),.012,"hub")
        d.pipe((x-.069,DECK,TAIL),(x+.069,DECK,TAIL),.024,"hub",n=12)
    # The sliding ladder tucks between the frame rails.
    for s in SIDES:
        d.block((s*.288,1.181,3.651),(.061,.072,1.432),"hub",.009)
    for i in range(5):
        d.pipe((-.288,1.182,3.119+i*.287),(.288,1.182,3.119+i*.287),.026,"steel")
    m.joint("TailLight",(.938,.79,4.309))
    m.hit("Cargo",(0,DECK+.587,CENTER),(1.971,1.174,4.8))


def supplies(m):
    load=m.joint("Freight",(0,DECK,CENTER))
    for i in range(4):
        z=CENTER+(i-1.5)*1.207
        for x in (-.773,0,.773):
            load.block((x,DECK+.042,z),(.106,.084,1.178),"plank")
        load.rounded((0,DECK+.103,z),(1.922,.037,1.169),"plank",.006)
        for s in SIDES:
            x=s*.476
            for j in range(2):
                y=DECK+.388+j*.519
                load.rounded((x,y,z),(.932,.506,1.141),"olive" if (i+j)%3 else "web",.034)
                load.rounded((x,y+.16,z),(.943,.098,1.16),"armor",.018)
                for b in SIDES:
                    load.rounded((x+b*.314,y+.142,z+.582),(.083,.127,.032),"alloy",.008)
            for u in (-.331,.338):
                load.bar((s*.958,DECK+.089,z+u),(s*.958,DECK+1.166,z+u),.013,.041,"grip")
                load.block((x,DECK+1.166,z+u),(.969,.015,.041),"grip")
                load.block((s*.972,DECK+.546,z+u),(.026,.089,.058),"hub")
    first,last=HEAD+.035,TAIL-.077
    cover=m.joint("Canopy",(0,1.813,first))
    def section(t):
        z=first+(last-first)*t
        sag=sin(6*pi*t)**2
        peak=3.139-.055*sag
        def flank(s):
            return [(s*(1.233+.008*sin(67*t+s)),1.816+.014*sin(t*62),z),
                    (s*(1.255-.023*sag),1.963,z),(s*(1.23-.037*sag),2.209+.018*sin(36*t),z),
                    (s*(1.221-.023*sag),2.722,z),(s*.938,peak-.112,z),(s*.32,peak-.016,z)]
        outer=flank(-1)+[(0,peak,z)]+flank(1)[::-1]
        return outer+[(x*.986,y-.013,z) for x,y,z in outer[::-1]]
    cover.sweep([section(i/48) for i in range(49)],"canvas")
    for s in SIDES:
        cover.tube([section(i/48)[0 if s<0 else 12] for i in range(49)],.016,"web")
    for i in range(7):
        z=first+i*(last-first)/6
        cover.tube(section(i/6)[:13],.019,"web",8)
        for s in SIDES:
            cover.bar((s*1.246,1.815,z),(s*1.236,2.727,z),.019,.047,"web")
            cover.block((s*1.249,1.977,z),(.022,.084,.068),"hub",.008)
            cover.stud((s*1.259,1.97,z),(s,0,0),.011)
    bow=m.joint("Bow_Detail",(0,3.024,last))
    bow.pipe((-.951,3.024,last),(.951,3.024,last),.081,"canvas",n=24)
    for x in (-.74,-.349,.349,.74):
        bow.pipe((x-.026,3.024,last),(x+.026,3.024,last),.086,"web",n=18)


def m1085():
    m=Assembly("Hauler",dict(FMTV_PAINT,canvas="887a5c",plank="735f43"),
               screen=(1.001,1.91,2.679,3))
    m.joint("Detail")
    ladder(m)
    carrier(m.parts["Detail"])
    running_details(m.parts["Detail"])
    cab(m)
    cab_fittings(m)
    platform(m)
    supplies(m)
    assert abs(AXLES[1]-AXLES[0]-4.5)<.001 and abs(AXLES[2]-AXLES[1]-1.463)<.001
    for tag in ("Wheel00","Wheel10"):
        w=m.parts[tag]
        assert abs(max((Vector(v)-w.pivot).yz.length for v in w.verts)-RADIUS)<.001
    breach(m,(.062,1.619,-3.289),.42)
    debris(m,1.174,4.249)
    return m


def master():
    # Local rub on the front recovery fittings, leaving the bed and roof alone.
    m1085().build(**FMTV_WEATHER,
                  wear=[((s*.452,4.478,1.009),(7.,11.,8.)) for s in SIDES])
