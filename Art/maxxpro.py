"""M1224 MaxxPro with an open Objective Gunner Protection Kit.

Dimensions, axle layout and tyres
https://militaryvehiclesdata.com/wp-content/uploads/2025/01/navistar-maxxpro-technical-specifications-100510141121-rev1.01.pdf
https://afvdatabase.com/usa/m1224maxxpro.html
Original front and right (MRAP Vehicles Handbook), TM 9-2355-106-10 rear and
ramp. The A1 walkaround supplies common hood, wheel and OGPK details.
https://afvdatabase.com/usa/pics/m1224maxxpro/m1224maxxpro.html
https://www.dvidshub.net/image/201974/2-300th-field-artillery-mine-resistant-ambush-protected-vehicle-training
https://www.dvidshub.net/image/8726087/coalition-forces-conduct-base-defense-exercise
"""
from math import cos, sin, pi

from armour import Assembly, SIDES, Vector, belt_gun, breach, circle, debris, rotation, stencil

# The maker measures overhang beyond the tyre. Crew, mount and hinge offsets
# are estimates from the handbook photographs, with z=0 midway between axles.
AXLE = 1.943
TRACK = 1.075
RADIUS = .59
ROOF = 3.048
GATE = (0,1.395,3.025)
PIVOT = (.208,3.257,.532)
GUN = (.208,3.826,-.378)
TIP = (.208,GUN[1],GUN[2]-1.192)


def plate(p,a,b,zy,finish):
    p.sweep([[Vector((x,y,z)) for z,y in zy] for x in sorted((a,b))],finish)


def running_gear(m):
    p = m.body
    d = m.parts["Detail"]
    for z in (-AXLE,AXLE):
        p.pipe((-TRACK,RADIUS,z),(TRACK,RADIUS,z),.094,"axle",n=18)
        p.bulb((-.329,.561,z),(.234,.229,.24),"axle",18,10)
        d.pipe((-.329,.56,z-.208),(-.329,.56,z+.208),.147,"axle",n=16)
        for s in SIDES:
            for i in range(4):
                for a in SIDES:
                    d.bar((s*.48,.716+i*.027,z),(s*.48,.807+i*.027,z+a*(.617-.091*i)),
                          .104,.024,"steel",.003)
            for a in SIDES:
                d.block((s*.479,.656,z+a*.107),(.163,.253,.036),"axle",.008)
            d.pipe((s*.57,.557,z+.113),(s*.501,.958,z+.361),.043,"axle",n=10)
    d.pipe((-.329,.561,-AXLE),(-.329,.561,AXLE),.067,"axle",n=12)
    p.rounded((.02,.635,.246),(.729,.346,.82),"axle",.042)
    for k,s in enumerate(SIDES):
        x = s*TRACK
        p.block((s*.479,.869,-.067),(.104,.28,5.991),"axle",.023)
        tag = f"Wheel{k}0"
        w = m.joint(tag,(x,RADIUS,-AXLE))
        def at(u):
            return (x+s*u,RADIUS,-AXLE)
        w.lathe(at(-.1975),at(.1975),[(0,.288),(.018,.422),(.076,.536),(.159,.564),
                                     (.841,.564),(.924,.536),(.982,.422),(.936,.304),
                                     (.881,.282),(.54,.279)],"rubber",48)
        w.lathe(at(-.152),at(.194),[(0,.286),(.94,.307),(.97,.294),(.959,.273),(.823,.256),
                                    (.806,.201),(.966,.172),(1,.103)],"hub",40)
        w.pipe(at(.183),at(.219),.091,"hub",tip=.082,n=20)
        for radius,depth,count,size in ((.229,.128,20,.016),(.14,.183,10,.019),(.059,.216,8,.011)):
            for a,b in circle(count):
                w.stud((x+s*depth,RADIUS+a*radius,-AXLE+b*radius),(s,0,0),size,"hub")
        for r,h in ((.46,.181),(.344,.18),(.283,.181)):
            w.ring(at(h),r,.005,"hub" if r<.3 else "rubber",rotation(z=90),48)
        for i in range(32):
            for side in SIDES:
                for dx,yaw,offset in ((.042,32,0),(.125,-17,.35)):
                    a = (i+side*(.105+offset))*2*pi/32
                    w.block((x+side*dx,.59+.568*cos(a),-AXLE+.568*sin(a)),(.094,.037,.067),"rubber",
                            .013,rotation(x=a*180/pi) @ rotation(y=side*yaw))
        m.copies.append((f"Wheel{k}1",tag,(x,RADIUS,AXLE),0))
        m.hit("Track"+"LR"[k],(x,RADIUS,0),(.395,2*RADIUS,2*(AXLE+RADIUS)))


def cabin(m):
    p = m.body
    p.hull([(.695,.558,4.075,.119,0,.717),(1.324,1.501,4.362,.123,0,.679),
            (1.386,2.248,4.362,.123,0,.679)],"hull")
    plate(p,-1.086,1.086,[(-1.53,1.371),(-1.274,1.371),(-1.267,2.149),
                          (-.805,2.996),(-1.043,2.996),(-1.546,2.183)],"hull")
    p.block((0,1.392,.712),(2.193,.056,4.314),"trim",.075)
    p.block((0,3.013,.931),(2.084,.07,3.955),"panel",.086)
    for s,side in zip(SIDES,"LR"):
        p.block((s*1.089,1.789,1.347),(.178,.834,3.08),"hull",.022)
        p.block((s*.824,2.182,2.778),(.362,1.61,.208),"panel",.042)
        p.block((s*1.139,1.81,-.157),(.166,.875,.153),"panel",.02)
        p.block((s*1.114,1.804,-1.338),(.172,.824,.263),"hull",.04)
        # A step above the forward tank, and the dogleg over the rear axle.
        plate(p,s*.614,s*1.267,[(-1.159,.736),(.06,.736),(-.203,1.419),(-1.219,1.416)],"armor")
        plate(p,s*.745,s*1.295,[(-.236,1.421),(.081,.853),(1.206,.853),(1.551,1.422),
                              (2.411,1.422),(2.579,1.107),(2.86,1.107),(2.86,1.973),(.031,1.973)],"panel")
        p.block((s*1.167,.522,-.376),(.246,.066,1.133),"armor",.023)
        for z in (-.823,.031):
            p.bar((s*1.167,.539,z),(s*1.113,.816,z-.097),.057,.05,"steel")
        p.block((s*.943,1.248,2.786),(.446,.442,.343),"panel",.026)
        d = m.joint("CabDoor"+side,(s*1.237,1.419,-1.302))
        plate(d,s*1.146,s*1.228,[(-1.275,1.435),(-.202,1.435),(-.061,1.658),(-.15,2.231),
                                 (-1.286,2.231)],"armor")
        # Upper panels lean towards the roof.
        for part,z0,z1 in ((d,-1.292,-.148),(p,-.136,2.897)):
            part.hull([(2.17,.148,z1-z0,.021,s*1.155,(z1+z0)/2),
                       (2.967,.148,z1-z0-(.359 if part is d else 0),.021,
                        s*.977,(z1+z0)/2+(.18 if part is d else 0))],"panel")
        for i,z in enumerate((-.644,.573,1.767)):
            part = d if i==0 else p
            r = rotation(z=s*12.6)
            part.rounded((s*1.176,2.63,z),(.117,.439,.778),"armor",.032,r)
            part.rounded((s*1.241,2.645,z),(.058,.367,.704),"glass",.024,r)
        r = rotation(x=33.04)
        p.rounded((s*.475,2.557,-1.354),(.934,.856,.159),"armor",.04,r)
        p.rounded((s*.475,2.579,-1.409),(.833,.714,.089),"glass",.028,r)
        p.tube([(s*1.012,2.333,-1.466),(s*1.486,2.333,-1.516),
                (s*1.504,2.358,-1.497),(s*1.504,2.532,-1.478)],.021,"panel")
        p.rounded((s*1.504,2.571,-1.481),(.2,.431,.125),"panel",.047)
    g = m.joint("Gate",GATE)
    g.rounded((0,2.164,2.942),(1.296,1.546,.148),"armor",.037)
    g.block((0,2.874,3.087),(1.097,.087,.182),"panel",.018)
    p.block((0,2.955,2.795),(1.516,.103,.174),"armor",.017)
    m.hit("Hull",(0,1.954,.686),(2.351,2.156,4.434))
    m.joint("TailLight",(.961,1.317,2.955))


def bonnet(m):
    p = m.body
    p.hull([(1.182,1.161,1.581,.117,0,-2.16),(1.827,1.46,1.285,.138,0,-2.042),
            (2.097,1.335,1.132,.122,0,-1.994),(2.205,1.236,.356,.071,0,-1.632)],"hull")
    p.rounded((0,1.657,-2.732),(1.366,.969,.154),"panel",.063,rotation(x=21.5))
    p.rounded((0,1.645,-2.819),(1.257,.787,.068),"coal",.032,rotation(x=21.5))
    p.block((0,1.126,-3.012),(2.493,.317,.208),"armor",.04)
    for s in SIDES:
        plate(p,s*.547,s*1.247,[(-2.87,1.335),(-2.468,1.335),(-2.288,1.528),(-2.099,1.613),
                               (-1.873,1.632),(-1.632,1.569),(-1.469,1.434),(-1.24,1.091),
                               (-1.174,1.457),(-1.397,1.924),(-2.436,1.791),(-2.684,1.751)],"panel")
        p.pipe((s*.962,1.484,-2.73),(s*.962,1.484,-2.867),.104,"armor",cap="lamp",n=18)
    m.hit("Engine",(0,1.571,-2.218),(1.662,1.113,1.405))


def grille(m):
    p = m.parts["Detail"]
    rake = rotation(x=21.5)
    def face(x,y,z):
        return Vector((0,1.645,-2.819))+rake @ Vector((x,y,z))
    # The centre notch in the radiator follows the lower tip of the diamond.
    for s in SIDES:
        for i in range(11):
            x = .039+i*.052
            p.bar(face(s*x,-.354,-.044),face(s*(x+.043),min(.352,.218+x),-.044),
                  .026,.046,"panel",.007)
        p.tube([face(s*x,y,-.061) for x,y in ((0,-.354),(.531,-.354),(.569,-.327),
                (.631,.31),(.592,.363),(.158,.363),(0,.236))],.022,"armor",8)
        p.bar(face(0,.248,-.049),face(s*.151,.372,-.049),.036,.052,"hull")
        p.tube([(s*.672,1.279,-3.101),(s*.673,1.301,-3.074),(s*.681,1.847,-2.742)],
               .016,"hull")
        # Split headlamp recesses with the small indicator on the outside.
        for x,y,z,r,lens in ((.962,1.484,-2.868,.103,"lamp"),(1.153,1.581,-2.813,.064,"amber")):
            p.pipe((s*x,y,-2.629),(s*x,y,z),r*1.22,"panel",n=24)
            p.pipe((s*x,y,z+.007),(s*x,y,z-.016),r,"trim",cap=lens,n=24)
            p.ring((s*x,y,z-.013),r*.977,.009,"silver",rotation(x=90),24)
            p.bulb((s*x,y,z-.014),(r*.823,r*.823,.018),lens,16,6)
        p.pipe((s*.946,1.126,-3.107),(s*.946,1.126,-3.134),.101,"panel",cap="amber",n=22)
        for i in (-1,0,1):
            p.bar((s*.801,1.126+i*.059,-3.145),(s*1.089,1.126+i*.059,-3.145),
                  .011,.012,"panel")
        for x in (.804,1.086):
            p.rounded((s*x,1.126,-3.13),(.018,.245,.043),"panel",.006)
        p.rounded((s*.413,1.126,-3.112),(.29,.291,.044),"hull",.014)
        for x in (.303,.529):
            for y in (1.021,1.232):
                p.stud((s*x,y,-3.131),(0,0,-1),.017)
        p.block((s*.413,1.132,-3.149),(.116,.176,.096),"armor",.013)
        p.ring((s*.413,1.074,-3.207),.050,.016,"alloy",rotation(z=90),18)
        p.rounded((s*.937,1.816,-2.432),(.103,.042,.171),"amber",.02)
        for i in range(4):
            p.rounded((s*.701,1.904+i*.033,-1.913),(.124,.019,.403-i*.027),"trim",
                      .006,rotation(y=s*2))
        # Convex corner mirrors on the hood.
        p.pipe((s*.66,1.831,-2.369),(s*.844,2.228,-2.44),.017,"armor")
        p.rounded((s*.844,2.238,-2.437),(.168,.188,.092),"panel",.037,rotation(y=-s*19))
        p.rounded((s*.831,2.239,-2.398),(.139,.154,.041),"steel",.018,rotation(y=-s*19))
    p.block(face(0,.019,-.04),(.056,.51,.062),"hull",.01,rake)
    p.rounded((0,1.13,-3.115),(.429,.194,.034),"trim",.015)
    for y in (1.061,1.191):
        p.pipe((-.207,y,-3.14),(.207,y,-3.14),.036,"steel",n=14)
    for s in SIDES:
        p.pipe((s*.168,1.054,-3.157),(s*.168,1.21,-3.157),.028,"hull",n=14)
    p.tube([(0,1.121,-3.119),(0,1.123,-3.197),(.033,1.077,-3.227),
            (0,1.026,-3.228),(-.036,1.063,-3.217)],.019,"steel",9)


def fittings(m):
    p = m.parts["Detail"]
    for s,side in zip(SIDES,"LR"):
        door = m.parts["CabDoor"+side]
        # Two slotted vision guards on each side. The driver can see past
        # the mirror through the unguarded section of the forward window.
        for z in (.573,1.767):
            r = rotation(z=s*12.6)
            for i in range(7):
                y = 2.461+.056*i
                p.rounded((s*(1.277-.22*(y-2.645)),y,z),(.075,.024,.732),
                          "coal",.006,rotation(z=s*23))
            for dz in SIDES:
                p.block((s*1.26,2.637,z+dz*.371),(.092,.433,.031),"armor",.009,r)
                p.pipe((s*1.147,2.422,z+dz*.31),(s*1.254,2.411,z+dz*.31),.032,"alloy",n=12)
        # Short runs from the outer supports of the two slatted guards.
        m.drains.extend([(s*1.15,2.411,.573-.31,.162+s*.022),
                         (s*1.15,2.411,1.767+.31,.207-s*.026)])
        p.rounded((s*1.504,2.574,-1.426),(.177,.392,.031),"steel",.013)
        p.tube([(s*1.029,2.657,-1.165),(s*1.026,2.68,-1.503),
                (s*1.506,2.688,-1.48),(s*1.509,2.73,-1.477)],.014,"armor")
        p.rounded((s*.946,2.684,-1.243),(.109,.767,.113),"panel",.029,rotation(x=33))
        for y in (1.589,2.119):
            p.pipe((s*1.217,y-.082,-1.298),(s*1.217,y+.083,-1.298),.028,"steel")
            door.rounded((s*1.226,y,-1.186),(.035,.103,.267),"armor",.008)
            for z in (-1.116,-1.227):
                door.stud((s*1.243,y,z),(s,0,0),.016)
        door.rounded((s*1.223,1.802,-.481),(.031,.161,.279),"trim",.013)
        door.handle((s*1.231,1.82,-.467),.201,.056,.016,"alloy",rotation(z=-90*s) @ rotation(y=90))
        for z in (-1.158,-.955,-.762,-.569,-.376):
            door.stud((s*1.225,1.509,z),(s,0,0),.017)
        for i in range(3):
            p.rounded((s*1.252,.85+.168*i,-.587),(.039,.067,.987),"panel",.018)
        for i in range(16):
            p.block((s*1.167,.56,-.886+i*.068),(.211,.023,.018),"steel",.004)
        p.pipe((s*1.144,2.192,-.107),(s*1.144,2.192,2.82),.046,"armor",n=12)
        for z in (.196,1.276,2.446):
            p.block((s*1.202,2.21,z),(.105,.122,.067),"armor",.009)
            p.stud((s*1.251,2.218,z),(s,0,0),.019)
        m.drains.extend([(s*1.231,1.802,-.481,.163), (s*1.225,2.119,-1.116,.319),
                         (s*1.295,1.972,.421,.171), (s*1.295,1.972,2.267,.267+s*.056),
                         (s*1.296,1.625,1.129,.348), (s*1.294,1.877,.096+8*.161,.115)])
        for i in range(17):
            p.stud((s*1.293,1.877,.096+i*.161),(s,0,0),.017,"hull")
        for z in (.421,1.145,2.267):
            p.block((s*1.281,1.972,z),(.043,.116,.152),"armor",.009)
            p.pipe((s*1.304,1.981,z-.093),(s*1.304,1.981,z+.093),.019,"steel")
        for y,length in ((1.206,.614),(1.568,.727)):
            p.rounded((s*1.294,y,.506),(.023,.214,length),"grip",.01)
            for j in range(6):
                p.block((s*1.307,y-.085+j*.034,.506),(.014,.012,length-.048),"trim",.002)
        for z in (1.129,2.685):
            p.rounded((s*1.296,1.625,z),(.018,.172,.243),"armor",.008)
            p.handle((s*1.303,1.631,z),.122,.024,.011,"steel",rotation(z=-90*s) @ rotation(y=90))
        p.rounded((s*1.047,.887,2.641),(.386,.516,.048),"rubber",.016,rotation(x=-6))
        p.pipe((s*.49,2.253,-1.641),(s*.348,2.359,-1.614),.017,"steel")
        p.pipe((s*.113,2.362,-1.613),(s*.827,2.362,-1.613),.013,"rubber")
        for x in (.127,.817):
            p.rounded((s*x,2.979,-1.096),(.098,.059,.079),"armor",.014)
            p.rounded((s*x,2.982,-1.132),(.085,.042,.027),"amber",.011)
    p.rounded((0,2.981,-1.104),(.093,.059,.089),"amber",.014)


def passage(m):
    p = m.parts["Detail"]
    g = m.parts["Gate"]
    # Five tread plates on the inside of the ramp. Their noses end up level
    # after the gate swings down. The tubes down the edges act as handrails.
    for i in range(5):
        y = 1.543+.274*i
        g.rounded((0,y,2.793),(1.084,.046,.207),"grip",.009,rotation(x=-44))
        for x in range(-5,6):
            g.block((x*.091,y+.023,2.788),(.048,.01,.163),"trim",.004,rotation(x=-44))
    g.rounded((0,2.742,3.016),(.478,.196,.022),"panel",.009)
    g.rounded((0,2.755,3.029),(.261,.085,.012),"trim",.005)
    stencil(g,(.093,2.755,3.0353),.081,"014",180)
    g.handle((0,2.342,3.011),.251,.043,.015,"alloy",rotation(x=90))
    for x in (-.557,-.182,.182,.557):
        p.block((x,1.368,2.919),(.122,.073,.229),"panel",.012)
        g.pipe((x-.066,GATE[1],GATE[2]),(x+.066,GATE[1],GATE[2]),.052,"armor",n=14)
        g.rounded((x,1.552,3.014),(.104,.272,.043),"panel",.011)
        for h in (1.487,1.628):
            g.stud((x,h,3.033),(0,0,1),.017)
    for s in SIDES:
        g.tube([(s*.587,1.451,2.908),(s*.587,1.605,2.682),
                (s*.587,2.726,2.682),(s*.587,2.883,2.908)],.022,"panel",9)
        g.block((s*.431,2.233,3.024),(.103,1.193,.059),"panel",.014)
        p.rounded((s*.871,2.576,2.911),(.335,.482,.126),"armor",.032)
        for i in range(7):
            p.block((s*.871,2.42+i*.052,2.979),(.29,.032,.043),"trim",.005,rotation(x=-13))
        p.rounded((s*.881,1.942,2.985),(.309,.526,.164),"canvas",.02)
        p.handle((s*.881,2.197,2.996),.164,.055,.016,"canvas")
        p.block((s*.881,2.056,3.049),(.32,.067,.05),"web",.008)
        p.tube([(s*.692,1.636,2.814),(s*.692,1.639,3.099),
                (s*1.083,1.639,3.099),(s*1.083,1.639,2.794)],.019,"armor")
        p.rounded((s*.881,1.657,2.972),(.385,.051,.267),"armor",.006)
        p.tube([(s*.694,2.201,2.823),(s*.694,2.237,3.073),
                (s*.694,2.694,3.073),(s*.694,2.727,2.817)],.019,"panel")
        for x,r,lens in ((.854,.05,"lamp"),(1.087,.036,"amber"),(.961,.074,"red")):
            p.pipe((s*x,1.317,2.93),(s*x,1.317,2.961),r,"alloy",cap=lens,n=18)
        p.block((s*.697,1.097,2.904),(.144,.116,.199),"armor",.013)
        p.ring((s*.697,1.04,3.019),.081,.021,"steel",rotation(z=90),18)
        p.handle((s*.687,2.924,2.853),.216,.128,.017,"panel",rotation(y=90))
        for z in (.756,1.423,2.103):
            p.bar((s*.844,1.399,z),(s*.684,1.551,z),.053,.079,"alloy")
            p.rounded((s*.707,1.557,z),(.461,.113,.482),"web",.038)
            p.rounded((s*.894,1.891,z),(.123,.638,.477),"canvas",.034,rotation(z=-s*8))
            for dz in SIDES:
                p.bar((s*.795,2.166,z+dz*.094),(s*.852,1.597,z+dz*.16),.018,.054,"web")
        p.rounded((s*.562,1.539,-.583),(.477,.27,.51),"canvas",.034)
        p.rounded((s*.562,1.932,-.358),(.477,.73,.131),"web",.035,rotation(x=9))
        p.rounded((s*.562,2.329,-.286),(.319,.194,.151),"web",.035)
        p.rounded((s*.484,2.093,-1.25),(.945,.216,.223),"coal",.024)
    p.pipe((-.53,1.86,-1.258),(-.53,2.038,-.973),.042,"alloy")
    for j in (-1,0,1):
        p.bar((-.53,2.038,-.973),(-.53+j*.183,2.038-(0 if j else .089),-.973-(0 if j else .16)),.027,.027,"coal")
    p.ring((-.53,2.038,-.973),.183,.018,"coal",rotation(x=61),24)


def rooftop(m):
    p = m.parts["Detail"]
    for s in SIDES:
        p.rounded((s*.418,3.058,2.047),(.816,.038,1.322),"grip",.012)
        p.rounded((s*.418,3.082,2.047),(.758,.032,1.255),"panel",.011)
        for side in SIDES:
            for z in (1.497,2.607):
                p.stud((s*.418+side*.306,3.094,z),r=.022)
        for z in (1.618,2.491):
            p.block((s*.814,3.077,z),(.126,.055,.174),"armor",.01)
            p.pipe((s*.839,3.093,z-.125),(s*.839,3.093,z+.125),.032,"panel")
        for z in (-.675,2.287):
            p.block((s*.918,ROOF,z),(.184,.066,.314),"panel",.017)
            p.ring((s*.918,3.139,z),.088,.032,"armor",rotation(z=90),22)
            for dz in SIDES:
                p.stud((s*.918,3.079,z+dz*.124),r=.021)
        p.tube([(s*.702,3.041,-.823),(s*.687,3.073,-.598),(s*.545,3.073,-.491),
                (s*.565,3.075,-.336),(s*.42,3.075,-.221),(s*.421,3.132,-.156)],.017,"trim",9)
        p.pipe((s*.852,2.918,2.719),(s*.852,3.222,2.719),.047,"armor",n=14)
        p.pipe((s*.852,3.186,2.719),(s*.852,3.318,2.719),.039,"rubber",tip=.018,n=12)
    p.block((-.622,3.082,.539),(.272,.082,1.159),"armor",.021)
    for i in range(15):
        p.block((-.631,3.132,.037+.071*i),(.213,.029,.054),"trim",.006,rotation(x=16))
    p.rounded((0,3.113,-.731),(.381,.156,.289),"panel",.018)
    p.rounded((0,3.111,-.875),(.317,.092,.031),"trim",.012)
    for x in (-.081,.081):
        p.rounded((x,3.111,-.892),(.13,.069,.015),"lamp",.006)


def station(m):
    p = m.body
    p.block((.208,3.146,.532),(1.365,.218,1.446),"armor",.091)
    x,y,z = PIVOT
    t = m.joint("Turret",PIVOT)
    t.pipe((x,y-.025,z),(x,y+.067,z),.66,"steel",n=44)
    trim = m.joint("Turret_Detail",PIVOT)
    for a,b in circle(28):
        trim.stud((x+a*.615,y+.066,z+b*.615),r=.016)
    for s in SIDES:
        t.block((x+s*.646,3.594,.552),(.067,.578,1.189),"panel",.023,rotation(z=-s*13))
        for dz in (-.247,.247):
            t.block((x+s*.713,3.688,.539+dz),(.052,.302,.39),"glass",.018,rotation(z=-s*13))
        t.block((x+s*.542,3.55,-.148),(.069,.561,.424),"panel",.013,rotation(y=s*33))
        t.block((x+s*.368,3.708,-.349),(.457,.575,.047),"panel",.02,rotation(x=-12))
        t.block((x+s*.369,3.743,-.381),(.312,.333,.053),"glass",.016,rotation(x=-12))
        for sign in SIDES:
            trim.block((x+s*.369+sign*.163,3.743,-.394),(.033,.37,.066),"armor",.006,rotation(x=-12))
            trim.block((x+s*.369,3.743+.179*sign,-.397-sign*.038),(.341,.035,.066),"armor",.006,rotation(x=-12))
        trim.tube([(x+s*.472,3.378,-.294),(x+s*.439,3.556,-.328),
                   (x+s*.29,3.564,-.329),(x+s*.217,3.379,-.31)],.013,"armor")
        for dz in (-.247,.247):
            for j in SIDES:
                trim.block((x+s*.722,3.686,.539+dz+j*.212),(.095,.353,.037),"armor",.006,rotation(z=-s*13))
                trim.block((x+s*(.715+j*.038),3.688+j*.159,.539+dz),(.092,.042,.433),"armor",.007,rotation(z=-s*13))
        for i in range(8):
            trim.stud((x+s*.637,3.421,.068+.148*i),(s,0,0),.018)
        t.rounded((x+s*.154,3.584,-.356),(.051,.396,.131),"armor",.013)
        t.pipe((x+s*.159,3.817,-.378),(x+s*.063,3.817,-.378),.064,"steel",n=18)
    t.block((x,3.609,1.166),(1.348,.602,.062),"armor",.023,rotation(x=18))
    t.block((x,3.337,-.182),(.618,.143,.387),"armor",.026)
    t.bar((x-.255,3.379,-.158),(x-.255,3.691,-.077),.064,.071,"armor",.014)
    t.pipe((x,3.384,-.287),(x,3.781,-.378),.058,"alloy",n=14)
    c = m.joint("Cradle",GUN)
    c.block((x,3.734,-.359),(.226,.071,.368),"armor",.024)
    t.rounded((x-.287,3.782,-.061),(.203,.239,.302),"olive",.019)
    t.rounded((x-.287,3.904,-.061),(.218,.028,.32),"web",.007)
    t.handle((x-.287,3.916,-.061),.128,.026,.009,"steel",rotation(y=90))
    for s in SIDES:
        c.rounded((x+s*.094,3.79,-.379),(.038,.119,.205),"alloy",.011)
    t.block((x-.147,3.845,-.153),(.156,.011,.129),"alloy",.004)
    for j in range(7):
        a = x-.216+.024*j
        t.pipe((a,3.854,-.212),(a,3.854,-.093),.012,"steel",n=8)
    e = m.joint("Emitter",TIP)
    belt_gun(e,GUN)
    m.hit("Turret",(x,3.576,z),(1.381,.754,1.447))


def maxxpro():
    m = Assembly("AFV",dict(hull="b6a17c",armor="ac9773",panel="c0aa82",axle="7d6c51",
                             grip="917d58",hub="b39c74",weld="948462"),screen=(.892,2.292,2.897))
    m.joint("Detail")
    running_gear(m)
    cabin(m)
    bonnet(m)
    grille(m)
    fittings(m)
    passage(m)
    rooftop(m)
    station(m)
    m.well = ((PIVOT[0],PIVOT[1]+.067,PIVOT[2]),.337,("","_Turret"))
    m.joint("SeatDriver",(-.512,1.608,-.693))
    m.joint("SeatGunner",(.208,2.932,.532))
    for i,z in enumerate((.756,1.423,2.103)):
        for j,s in enumerate(SIDES):
            m.joint("SeatPassenger"+str(2*i+j),(s*.686,1.542,z))
    visible = [v for part in m.parts.values() for v in part.verts]
    assert abs(max(v[2] for v in visible)-min(v[2] for v in visible)-6.45)<.005
    assert abs(max(v[0] for v in visible)-1.604)<.001
    assert abs(min(v[2] for v in m.parts["Emitter"].verts)-TIP[2])<.001
    breach(m,(.427,2.135,-1.914),.444)
    debris(m,1.237,2.947)
    return m


def master():
    wear = [((0,-2.872,1.52),(1.72,4.,1.4))]
    for s in SIDES:
        wear.extend([((s*1.231,.51,.73),(4.,1.32,2.5)),
                     ((s*1.295,.481,1.802),(12.,6.5,8.))])
    maxxpro().build(dust=.407,service=.83,wear=wear)
