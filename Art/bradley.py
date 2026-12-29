"""M2A3 Bradley with spaced side armour, without the optional reactive tiles.

Dimensions, running gear and crew
https://afvdatabase.com/usa/m2bradley.html#M2A3
https://www.stardestroyer.net/Armour/EBooks/BradleyDataSheets.pdf#page=32
M2 layout drawings and M2A3 photo walkaround, including the removable double pads
https://afvdatabase.com/usa/pics/m2bradley/m2bradley.html
https://afvdatabase.com/usa/pics/m2bradley/m2a3bradley.jpg
Elevated port side, deck, louvres and stowage
https://commons.wikimedia.org/wiki/File:Noble_Partner_urban_warfare_training_exercise_(17803640155).jpg
Right flank (tiled), axle stations, ramp hinges, turret and viewer
https://www.dvidshub.net/image/7041613/m2a3-bradley-fighting-vehicles-move-forward-operating-location
https://www.dvidshub.net/image/8800496/coalition-forces-deploy-m2a3-bradley-fighting-vehicles
https://www.dvidshub.net/image/8800549/coalition-forces-secure-perimeter-with-m2a3-bradley-fighting-vehicles
"""
from math import cos, sin, pi

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation, stencil, wheel
from machines import studs

# Ground datum halfway between the front and rear road wheels. The central
# pair straddles the turret basket. Panel breaks and offsets estimated by eye.
RING = (.108,2.128,.228)
GUN = (.108,2.512,-.698)
TIP = (.108,GUN[1],-2.735)
RAMP = (0,.538,3.117)
ROOF = 2.013


def double_pad(p,sign,width,pitch):
    x = p.pivot.x
    p.block((x,.065,0),(width-.059,.057,pitch*.942),"alloy",.014)
    for s in SIDES:
        p.rounded((x+s*.111,.024,0),(.194,.048,.118),"rubber",.008,cut=.023)
        p.block((x+s*.232,.06,.061),(.052,.072,.089),"steel",.013)
        p.pipe((x+s*.202,.059,.054),(x+s*.265,.059,.054),.022,"alloy",cap="steel",n=8)
    p.hull([(.086,.048,.103,.008,x,0),(.174,.014,.052,.005,x,0)],"steel")


def dished_wheel(p,s,r,w,teeth=0,*,steel=False):
    if teeth:
        wheel(p,s,r,w,teeth)
        return
    x,y,z = p.pivot
    for side in SIDES:
        start = x+s*(side*.104-.072)
        p.lathe((start,y,z),(start+s*.144,y,z),
                [(0,r*.946),(.098,r),(.906,r),(1,r*.957)],"rubber",36)
    p.lathe((x-s*.167,y,z),(x+s*.201,y,z),
            [(0,r*.842),(.94,r*.851),(.957,r*.868),(1,r*.856),(1,r*.779),
             (.973,r*.753),(.916,r*.702),(.883,r*.547),(.965,r*.332),(1,r*.275)],"hub",40)
    p.lathe((x+s*.178,y,z),(x+s*.239,y,z),
            [(0,r*.275),(.51,r*.244),(.57,r*.163),(.93,r*.146),(1,r*.129)],"armor",24)
    for a,b in circle(8):
        p.stud((x+s*.199,y+r*.275*a,z+r*.275*b),(s,0,0),.017,"alloy")
    for a,b in circle(6):
        p.stud((x+s*.238,y+r*.105*a,z+r*.105*b),(s,0,0),.009,"steel")


def chassis(m):
    p = m.body
    p.hull([(.381,1.752,3.633,.072,0,-.741),(1.095,1.89,4.267,.067,0,-1.055)],"armor")
    p.hull([(1.078,3.059,4.284,.034,0,-1.068),(1.216,3.056,4.222,.042,0,-1.035),
            (1.786,2.854,3.326,.083,0,-.579),(ROOF,2.584,2.812,.15,0,-.317)],"hull",top="grip")
    # Keep the squad compartment open behind the turret basket.
    p.block((0,.452,2.063),(1.826,.139,2.11),"armor",.034,top="coal")
    p.block((0,1.948,2.068),(2.583,.12,2.129),"hull",.029,top="grip")
    for s in SIDES:
        p.block((s*.901,1.174,2.031),(.142,1.465,2.113),"armor",.02)
        p.hull([(1.066,.684,2.204,.037,s*1.151,2.104),
                (1.848,.611,2.204,.048,s*1.112,2.104),
                (1.989,.476,2.078,.06,s*1.061,2.076)],"hull")
        p.rounded((s*1.196,1.419,3.044),(.658,.713,.348),"hull",.049)
        # Seven low skirts. The front panel tapers away over the final drive.
        p.hull([(.729,.078,.592,.01,s*1.512,-2.275),(1.155,.079,.967,.01,s*1.512,-2.462)],"armor")
        for i in range(6):
            p.rounded((s*1.513,.953,-1.55+i*.848),(.077,.452,.837),"hull",.011)
        p.hull([(1.127,.097,2.707,.023,s*1.559,-1.589),(1.266,.101,2.693,.015,s*1.559,-1.582),
                (1.578,.099,2.261,.013,s*1.559,-1.366)],"hull")
        p.rounded((s*1.476,1.551,1.483),(.094,.818,3.404),"armor",.009)
        for i in range(3):
            p.rounded((s*1.566,1.549,.34+i*1.143),(.138,.858,1.134),"hull",.009)
        p.rounded((s*1.213,1.049,-3.142),(.626,.249,.051),"rubber",.013,rotation(x=-22))
        p.rounded((s*1.206,1.035,3.092),(.642,.231,.031),"rubber",.012,rotation(x=-4))
    p.rounded((.286,1.65,-2.469),(1.682,.09,1.346),"panel",.022,rotation(x=-28))
    p.pipe((RING[0],1.998,RING[2]),(.108,2.14,.228),.769,"coal",n=48)
    m.joint("Gate",RAMP).rounded((0,1.21,3.129),(1.607,1.336,.137),"hull",.034,cut=.091)
    m.joint("DriverHatch",(-.818,2.051,-1.03)).rounded((-.818,2.052,-1.398),(.705,.091,.813),"panel",.029,cut=.186)
    m.joint("TroopHatch",(0,2.037,2.702)).rounded((0,2.035,2.328),(1.58,.075,.786),"hull",.021)
    m.joint("LoadingLight",(1.431,1.784,3.251))
    m.joint("TailLight",(1.207,1.758,3.257))
    m.hit("Hull",(0,1.247,.118),(3.096,1.526,6.094))
    m.hit("Engine",(.428,1.132,-2.242),(1.722,1.246,1.706))
    m.tracks(gauge=1.2192,stations=(-1.956,-1.225,-.494,.494,1.225,1.956),
             roller=.333,pitch=.1524,teeth=11,links=(84,82),lift=.354,
             stroke=.074,width=.5334,rear_drive=False,
             wheel_builder=dished_wheel,pad_builder=double_pad)


def fittings(m):
    p = m.joint("Detail")
    for s in SIDES:
        # External final drive case, paired towing eyes and the rubber apron.
        x = .862*s
        z = m.parts["Drive"+("L" if s<0 else "R")+"_Detail"].pivot.z
        p.pipe((x-s*.16,.787,z),(s*.947,.787,z),.348,"armor",cap="hull",n=28)
        p.rounded((x,.771,z-.262),(.25,.528,.281),"hull",.066)
        studs(p,(x-s*.06,.578,z-.399),(x-s*.06,.97,z-.399),6,.021,"armor",(0,0,-1))
        p.rounded((s*1.217,1.128,-3.217),(.652,.076,.085),"panel",.014)
        studs(p,(s*.928,1.134,-3.258),(s*1.51,1.134,-3.258),6,.015,"armor",(0,0,-1))
        p.rounded((s*.526,.974,-3.108),(.211,.192,.086),"armor",.019,rotation(x=-43))
        p.ring((s*.526,.899,-3.183),.089,.024,"hull",rotation(x=90),18)
        p.pipe((s*.526-.114,.991,-3.167),(s*.526+.114,.991,-3.167),.031,"steel",cap="armor")
        for a,b in circle(12):
            p.stud((s*.944,.787+a*.286,z+b*.286),(s,0,0),.02,"armor")
        # Front lamp clusters in bent armoured steel guards.
        x = s*1.123
        p.rounded((x,1.506,-2.678),(.419,.348,.282),"hull",.02)
        p.rounded((x,1.527,-2.832),(.367,.253,.034),"coal",.011)
        for t in SIDES:
            u = x+t*.097
            h = 1.516+t*s*.033
            p.pipe((u,h,-2.829),(u,h,-2.915),.084,"armor",cap="lamp" if s!=t else "amber",n=18)
            p.ring((u,h,-2.915),.071,.009,"steel",rotation(x=90),18)
            p.rounded((x+t*.21,1.521,-2.771),(.023,.361,.336),"hull",.009,rotation(x=-7))
        p.rounded((x,1.705,-2.776),(.444,.032,.384),"hull",.009)
        p.bar((x+s*.201,1.693,-2.727),(x+s*.201,1.702,-2.335),.028,.051,"armor")
        # Skirt latches sit below the stepped side plates.
        for i in range(7):
            z = -2.405+i*.85
            p.tube([(s*1.549,.996,z-.159),(s*1.585,.93,z-.11),
                    (s*1.596,.917,z+.11),(s*1.549,.996,z+.159)],.012,"panel")
            for t in SIDES:
                p.stud((s*1.548,.994,z+t*.165),(s,0,0),.021,"armor")
                p.stud((s*1.548,.783,z+t*(.148 if i==0 else .265)),(s,0,0),.015,"armor")
            if i in (0,3,6):
                p.handle((s*1.531,.755,z+.107),.167,.137,.016,"steel",rotation(y=90,z=180))
        for i in range(3):
            z = .34+i*1.143
            for y in (1.318,1.909):
                for off in (-.473,-.247,.247,.473):
                    p.pipe((s*1.633,y,z+off),(s*1.64,y,z+off),.026,"weld",n=12)
                    p.stud((s*1.639,y,z+off),(s,0,0),.017,"armor")
            for off in (-.36,.36):
                p.rounded((s*1.563,1.984,z+off),(.118,.027,.077),"armor",.005)
                p.stud((s*1.563,1.997,z+off),r=.014)
        for h in (1.21,1.531):
            studs(p,(s*1.604,h,-2.36),(s*1.604,h,-.285),8,.014,"armor",(s,0,0))
        p.block((s*1.516,1.602,-1.257),(.168,.067,2.025),"armor",.017)
        for z in (-2.228,-1.422):
            p.block((s*1.61,1.363,z),(.009,.405,.016),"weld",.003)
            for h in (1.179,1.503):
                p.stud((s*1.61,h,z),(s,0,0),.018,"armor")
        p.rounded((s*1.612,1.248,-2.496),(.036,.168,.132),"armor",.014)
        p.rounded((s*1.631,1.231,-2.496),(.02,.104,.074),"coal",.009)
        p.rounded((s*1.467,1.652,-.941),(.231,.094,.468),"hull",.018)
        for j in range(3):
            a = s*(1.125+.057*j)
            p.rounded((a,1.995,.885+.453*j),(.129,.143,.216),"armor",.017)
            p.block((a+s*.065,2.028,.885+.453*j),(.011,.074,.169),"glass")
        for z in (-1.516,.02,1.563):
            p.pipe((s*.892,.95,z),(s*1.294,.95,z),.104,"rubber",cap="armor",n=18)
    # Separate bolted engine door, lifting lugs and hinges on the glacis.
    rot = rotation(x=-28)
    def plate(x,h,z):
        return Vector((.286,1.65,-2.469))+rot @ Vector((x,h,z))
    for s in SIDES:
        x = s*.779
        p.rounded(plate(x,.066,0),(.103,.061,1.335),"armor",.008,rot)
        for j in range(6):
            p.stud(plate(x,.094,-.578+.222*j),(0,.88,-.47),.019,"hull")
        p.rounded(plate(s*.538,.063,.428),(.096,.054,.191),"armor",.014,rot)
        p.ring(plate(s*.538,.127,.428),.078,.024,"hull",rot @ rotation(z=90),22)
        p.pipe(plate(s*.416-.093,.063,-.651),plate(s*.416+.093,.063,-.651),.033,"hull",cap="alloy")
        p.rounded(plate(s*.415,.062,-.551),(.155,.04,.173),"armor",.011,rot)
        p.rounded(plate(s*.662,.055,.011),(.017,.027,1.145),"weld",.005,rot)
        for i in range(5):
            p.stud(plate(s*.59,.043,-.402+i*.179),(0,.88,-.47),.02,"armor")
    for z in (-.574,.58):
        for i in range(9):
            x = -.608+i*.152
            p.pipe(plate(x,.043,z),plate(x,.053,z),.029,"weld",n=12)
            p.stud(plate(x,.052,z),(0,.88,-.47),.019,"armor")
    p.rounded((-.88,1.634,-2.461),(.526,.082,1.217),"panel",.02,rot)
    p.ring((-.887,1.658,-2.49),.204,.011,"armor",rot,24)
    p.rounded((-.417,2.025,-1.881),(.242,.273,.303),"hull",.019)
    p.pipe((-.417,2.055,-2.009),(-.417,2.055,-2.061),.079,"steel",cap="glass",n=20)
    p.rounded((.506,2.039,-1.248),(1.171,.087,.719),"armor",.023)
    p.block((.506,2.085,-1.248),(1.063,.017,.671),"night",.018)
    for i in range(23):
        x = .011+.045*i
        p.block((x,2.101,-1.248),(.029,.031,.671),"hull",.004,rotation(z=-24))
    for z in (-1.496,-.991):
        p.block((.507,2.114,z),(1.093,.031,.028),"armor")
    p.rounded((1.267,1.855,-1.036),(.362,.291,.613),"armor",.024,rotation(z=-23))
    for i in range(10):
        p.block((1.367,1.928,-1.283+.054*i),(.21,.041,.027),"coal",rot=rotation(z=-23))
    # Segmented armoured vision blocks on the driver's lid.
    lid = m.parts["DriverHatch"]
    for i in range(-2,3):
        a = i*.436
        c = Vector((-.818+.349*sin(a),2.105,-1.394-.349*cos(a)))
        turn = rotation(y=-a*180/pi)
        lid.rounded(c,(.144,.127,.107),"armor",.014,turn)
        lid.block(c+turn @ Vector((0,.01,-.054)),(.122,.064,.016),"glass",rot=turn)
    lid.handle((-.853,2.093,-1.265))
    lid.pipe((-1.091,2.048,-1.041),(-.569,2.048,-1.041),.045,"armor",cap="steel")
    # Roof access and rear ramp. The escape door moves with the ramp.
    deck = m.parts["TroopHatch"]
    gate = m.parts["Gate"]
    for s in SIDES:
        deck.handle((s*.526,2.071,2.131),.203,.048,.013)
        deck.pipe((s*.546-.12,2.053,2.71),(s*.546+.12,2.053,2.71),.038,"armor",cap="steel")
        for j in range(3):
            x = s*(.238+.204*j)
            p.rounded((x,2.034,2.918),(.181,.133,.182),"armor",.015)
            p.block((x,2.056,3.009),(.14,.071,.016),"glass")
        x = s*1.207
        p.rounded((x,1.768,3.116),(.368,.327,.248),"hull",.026)
        p.pipe((x,1.758,3.216),(x,1.758,3.251),.117,"armor",cap="red",n=18)
        p.pipe((x+s*.224,1.784,3.154),(x+s*.224,1.784,3.246),.041,"trim",cap="amber",n=14)
        p.handle((x,1.618,3.206),.329,.055,.015,"panel",rotation(x=90))
        p.ring((s*1.031,1.99,2.728),.061,.017,"armor",rotation(z=90),18)
        p.rounded((s*1.178,1.357,3.232),(.493,.385,.034),"panel",.011)
        p.handle((s*1.173,1.358,3.246),.186,.023,.009,"steel",rotation(x=90))
        gate.pipe((s*.526-.148,.539,3.136),(s*.526+.148,.539,3.136),.07,"armor",cap="steel",n=18)
        for j in range(8):
            gate.block((s*.523,.642+j*.153,3.056),(.505,.042,.022),"grip",.005)
        gate.rounded((s*.612,1.221,3.211),(.319,1.268,.054),"armor",.018)
        gate.ring((s*.61,1.474,3.236),.091,.027,"hull",rotation(x=90),20)
        gate.pipe((s*.61,1.474,3.227),(s*.61,1.474,3.241),.071,"coal",n=20)
        for j in range(3):
            z = 1.43+j*.55
            p.rounded((s*.626,.856,z),(.342,.137,.463),"web",.045)
            p.rounded((s*.768,1.154,z),(.093,.509,.446),"olive",.033)
            p.pipe((s*.626,.51,z),(s*.626,.829,z),.048,"steel")
    gate.rounded((-.037,1.249,3.214),(.769,1.238,.065),"alloy",.02,cut=.092)
    gate.rounded((-.037,1.249,3.243),(.724,1.207,.057),"hull",.019,cut=.079)
    gate.handle((.196,1.239,3.26),.174,.017,.007,"armor",rotation(x=90))
    for y in (.808,1.669):
        gate.pipe((-.396,y-.076,3.258),(-.396,y+.076,3.258),.032,"armor",cap="steel")
    stencil(p,(-1.306,1.273,3.252),.067,"104",0)


def turret(m):
    p = m.joint("Turret",RING)
    p.hull([(2.132,1.706,1.862,.395,.108,.292),(2.324,2.024,2.373,.391,.108,.242),
            (2.751,1.756,1.952,.344,.108,.276)],"hull",top="grip")
    p.rounded((.062,2.489,1.403),(1.639,.491,.482),"armor",.042,rotation(x=16))
    for s,seat in zip(SIDES,("Gunner","Commander")):
        x = .108+s*.377
        p.pipe((x,2.713,.391),(x,2.794,.391),.348,"armor",n=28)
        m.joint(seat+"Hatch",(x,2.796,.704)).pipe((x,2.788,.391),(x,2.843,.391),.32,"hull",n=28)
    p.rounded((.999,2.556,.852),(.508,.518,.581),"hull",.047)
    optic = m.joint("Sight",(.999,2.799,.852))
    optic.pipe(optic.pivot,(.999,2.955,.852),.271,"armor",n=28)
    optic.rounded((.999,3.121,.852),(.422,.359,.447),"hull",.021)
    optic.block((.999,3.137,.621),(.346,.221,.03),"glass")
    p.rounded((-.346,2.776,-.251),(.52,.589,.532),"hull",.025)
    p.rounded((-.346,2.837,-.524),(.41,.288,.035),"glass",.015)
    crank = m.joint("Cradle",GUN)
    crank.pipe((-.117,GUN[1],GUN[2]),(.351,GUN[1],GUN[2]),.258,"armor",n=32)
    crank.pipe(GUN,(GUN[0],GUN[1],-1.071),.142,"alloy",tip=.084,n=24)
    tube = m.joint("Emitter",TIP)
    tube.lathe(GUN,TIP,[(0,.063),(.283,.065),(.297,.047),(.77,.029),(.937,.025),
                        (.943,.046),(.986,.046),(1,.038),(1,.014),(.943,.014)],"steel",20,top="night")
    coax = m.joint("CoaxEmitter",(.426,2.513,-1.026))
    coax.pipe((.426,2.513,-.65),coax.pivot,.026,"steel",cap="night",n=12)
    hinge = (-1.077,2.526,.194)
    p.pipe((-.596,hinge[1],hinge[2]),(-1.103,hinge[1],hinge[2]),.139,"armor",n=20)
    for s,side in zip(SIDES,"LR"):
        # Two exit markers on one transverse elevating box to port.
        rail = m.joint("Missile"+side+"Cradle",hinge)
        x = -1.08+s*.139
        rail.rounded((x,2.609,.183),(.277,.461,1.505),"hull",.025)
        tip = m.joint("Missile"+side,(x,2.624,-.582))
        tip.pipe((x,2.624,-.536),tip.pivot,.122,"armor",cap="night",n=24)
        bank = m.joint("Smoke"+side,(.108+s*.704,2.355,-.981))
        for i in range(4):
            a = Vector((.108+s*(.556+.095*i),2.234,-.897+.057*i))
            bank.pipe(a,a+Vector((s*.047,.112,-.154)),.044,"coal",cap="night",n=12)
    m.hit("Turret",(.028,2.411,.293),(2.354,.736,2.305))


def turret_fittings(m):
    p = m.joint("Turret_Detail",RING)
    crank = m.parts["Cradle"]
    tube = m.parts["Emitter"]
    for s,seat,side in zip(SIDES,("Gunner","Commander"),"LR"):
        x = .108+s*.377
        lid = m.parts[seat+"Hatch"]
        lid.ring((x,2.836,.391),.296,.014,"armor")
        lid.handle((x,2.84,.49),.164,.041,.013)
        lid.pipe((x-.183,2.825,.698),(x+.183,2.825,.698),.049,"armor",cap="steel")
        for a,b in circle(12):
            p.stud((x+.317*a,2.787,.391+.317*b),r=.012)
        for i in range(4):
            a = s*(.164+.417*i)
            q = Vector((x+.385*sin(a),2.794,.391-.385*cos(a)))
            rot = rotation(y=-a*180/pi)
            if s<0 and i<2: continue
            p.rounded(q,(.153,.191,.116),"panel",.015,rot)
            p.block(q+rot @ Vector((0,.047,-.059)),(.129,.063,.01),"glass",rot=rot)
        # Angled turret cheeks, with paired smoke canisters underneath.
        rot = rotation(x=-36,y=-s*17)
        origin = Vector((.108+s*.511,2.526,-.745))
        p.rounded(origin,(.573,.126,.623),"panel",.017,rot,cut=.05)
        for u in (-.216,0,.216):
            for v in (-.227,0,.227):
                p.stud(origin+rot @ Vector((u,.059,v)),rot @ Vector((0,1,0)),.019)
        p.rounded((.108+s*.687,2.259,-.735),(.455,.139,.31),"armor",.023,rotation(y=-s*22))
        bank = m.parts["Smoke"+side]
        for j in range(4):
            q = Vector((.108+s*(.556+.095*j),2.234,-.897+.057*j))
            d = Vector((s*.047,.112,-.154))
            bank.pipe(q+d*.84,q+d*1.04,.048,"alloy",cap="night",n=14)
        # Turret back stowage locker, tie rails and the sprung aerial bases.
        x = .066+s*.411
        p.rounded((x,2.536,1.633),(.765,.313,.047),"panel",.016,rotation(x=16))
        for t in SIDES:
            p.block((x+t*.279,2.574,1.681),(.037,.193,.041),"armor",.007,rotation(x=16))
        p.handle((x,2.529,1.645),.159,.062,.015,"steel",rotation(x=90))
        p.pipe((x,2.697,1.126),(x,2.889,1.126),.062,"armor",cap="rubber",n=14)
        p.pipe((x,2.864,1.126),(x,3.015,1.126),.033,"rubber",tip=.011)
        for j in range(4):
            p.ring((x,2.886+.023*j,1.126),.029-.003*j,.006,"coal",n=12)
        p.tube([(x,3.003,1.126),(x+s*.004,3.532,1.135),(x+s*.018,4.173,1.174)],
               [.009,.007,.004],"coal")
        for y in (2.766,2.898):
            p.tube([(x+s*.312,y,1.097),(x+s*.361,y,1.488),
                    (x+s*.326,y,1.568),(x-s*.408,y,1.568)],.014,"armor")
        for k in range(4):
            u = x+s*(.313-k*.222)
            p.pipe((u,2.701,1.545),(u,2.902,1.568),.012,"armor")
        rail = m.parts["Missile"+side+"Cradle"]
        x = -1.08+s*.139
        for z in (-.548,.201,.91):
            rail.rounded((x,2.841,z),(.273,.034,.054),"armor",.008)
        for z in (-.56,.932):
            rail.ring((x,2.624,z),.126,.013,"armor",rotation(x=90),24)
        rail.pipe((x,2.624,.902),(x,2.624,.958),.104,"armor",cap="coal",n=22)
    rail = m.parts["MissileLCradle"]
    for i in range(3):
        z = -.302+i*.489
        rail.rounded((-1.362,2.606,z),(.041,.413,.446),"panel",.011)
        rail.rounded((-1.382,2.655,z-.102),(.021,.12,.038),"coal",.005)
        rail.pipe((-1.389,2.558,z+.209),(-1.389,2.736,z+.209),.016,"armor",n=8)
        for y in (2.437,2.762):
            rail.stud((-1.378,y,z+.161),(-1,0,0),.014)
    rail.handle((-1.381,2.61,-.467),.132,.039,.011,"hull",rotation(z=90))
    p.rounded((.784,2.537,-.122),(.521,.391,.347),"hull",.018)
    p.tube([(.983,2.337,.412),(1.146,2.386,.377),(1.158,2.817,.377),
            (1.123,2.868,.377),(.854,2.868,.377),(.841,2.741,.377)],.017,"armor")
    sight = m.parts["Sight"]
    sight.pipe((.985,3.116,.657),(.985,3.116,.593),.122,"armor",cap="glass",n=28)
    sight.ring((.985,3.116,.591),.102,.008,"coal",rotation(x=90))
    sight.rounded((1.002,3.288,.811),(.458,.032,.539),"panel",.009)
    for s in SIDES:
        sight.pipe((.999+s*.203,3.07,.635),(.999+s*.203,3.284,.635),.017,"armor")
        p.pipe((-.346+s*.23,2.701,-.53),(-.346+s*.23,3.073,-.53),.021,"armor")
        p.rounded((-.346+s*.099,2.845,-.549),(.18,.244,.019),"glass",.007,rotation(x=9))
    p.rounded((-.346,3.077,-.284),(.566,.037,.637),"panel",.011)
    p.bar((-.346,2.71,-.553),(-.346,2.996,-.553),.016,.031,"armor")
    p.pipe((.415,2.584,-.823),(.415,2.906,-.823),.012,"alloy")
    p.ring((.415,2.943,-.823),.054,.009,"alloy",rotation(x=90),24)
    crank.rounded((.114,2.689,-.841),(.356,.106,.301),"hull",.022)
    crank.pipe((.108,2.512,-.979),(.108,2.512,-1.056),.11,"panel",cap="alloy",n=24)
    for a,b in circle(10):
        tube.pipe((.108+a*.061,2.512+b*.061,-1.105),
                  (.108+a*.029,2.512+b*.029,-2.16),.008,"alloy",tip=.004,n=6)
    for z in (-2.637,-2.677,-2.707):
        tube.ring((.108,2.512,z),.045,.004,"ink",rotation(x=90),20)
    tube.pipe((.108,2.512,-2.684),(.108,2.512,-2.732),.016,"coal",cap="night",n=18)


def bradley():
    m = Assembly("IFV",dict(hull="ab9471",panel="a88f6d",armor="9b835f",hub="a38c66",
                            rubber="22211e",grip="a48d67",weld="a58a69",rust="524738"))
    chassis(m)
    turret(m)
    fittings(m)
    turret_fittings(m)
    for key,pos in dict(Driver=(-.819,.91,-1.37),Gunner=(-.269,1.542,.375),Commander=(.485,1.542,.375)).items():
        m.joint("Seat"+key,pos)
    for i,(x,z) in enumerate([(-.81,.508)]+[(s*.592,z) for z in (1.438,2.006,2.584) for s in SIDES]):
        m.joint("SeatPassenger"+str(i),(x,.869,z))
    breach(m,(.521,1.971,-1.796),.46)
    debris(m,1.56,2.868)
    fixed = [v for tag in ("","Detail","Gate") for v in m.parts[tag].verts]
    assert abs(max(v[2] for v in fixed)-min(v[2] for v in fixed)-6.55)<.01
    assert abs(max(v[1] for v in m.parts["Sight"].verts)-3.30)<.01
    assert m.parts["MissileLCradle"].pivot==m.parts["MissileRCradle"].pivot
    assert m.parts["MissileL"].pivot.x<m.parts["MissileR"].pivot.x<0
    return m


def master():
    bradley().build(service=.86,dust=.36,
                    wear=[((-.821,1.376,2.071),(2.1,2.1,5.)),((.116,-.42,2.816),(1.58,2.52,5.))],
                    fuel=[(1.09,-2.719,2.022)],exhaust=((1.39,1.051,1.802),(2.61,2.79,3.15)))
