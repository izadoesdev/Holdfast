"""T-90M (188M), early production vehicle with deployed rear screens.

Dimensions, 4.29 m of track on the ground and 12 drive teeth:
assumption, no open source found.
580 mm track, 2.79 m between centres, 81 links of 164 mm per side
https://web.archive.org/web/2020id_/http://nnre.ru/transport_i_aviacija/t_90_pervyi_seriinyi_rossiiskii_tank/p19.php
https://web.archive.org/web/2023id_/https://www.lstrackshoe.com/en/product/mbt/t90
Front, roof, flank and rear photographs used as proportion references
https://defence-ua.com/media/contentimages/d7d6569beb0bf0af.jpg
https://pbs.twimg.com/media/EErpo5kWsAIf1tD.jpg
https://avatars.dzeninfra.ru/get-zen_doc/271828/pub_6636904b31eace3a594b867c_663694fff97b6651cb8f67d1/scale_1200
https://commons.wikimedia.org/wiki/File:Army-2020-065.JPG
https://commons.wikimedia.org/wiki/File:Army-2020-061.JPG
https://commons.wikimedia.org/wiki/File:Army-2020-066.JPG
https://commons.wikimedia.org/wiki/File:T-90M_01.jpg
https://commons.wikimedia.org/wiki/File:T-90M_10.jpg
https://commons.wikimedia.org/wiki/File:Army-2023_vehicle_showcase_02.jpg
https://commons.wikimedia.org/wiki/File:Военная_парадная_техника_8.05.25_на_Пискарёвском_проспекте_34.jpg
https://www.valka.cz/attachments/3583/t-90-info-2-scaled.jpg
Wheel diameter from the earlier Object 188 family
https://tanks-encyclopedia.com/modern/russia/t-90-obr-1992-object-188/
"""
from math import cos, sin, pi

from armour import Assembly, OLIVE_DECK, SIDES, breach, circle, debris, rotation
from machines import studs
from mathutils import Vector

# Field coordinates. The front mudguard strap and the generator enclosure are
# the two points used for the hull length. Omit optional fuel drums.
STERN = 3.54
STRAP = STERN-7.075
PIVOT = (0,1.462,-.032)
GUN = (0,1.842,-1.027)
TIP = (0,GUN[1],STERN-9.83)
STATION = (.49,2.29,1.305)
FOLD = [(1.394,-2.027),(1.376,-2.612),(1.272,-3.087),(1.073,-3.42),(.947,STRAP)]


def side_plate(p,x,width,profile,tile):
    p.sweep([[(a,y,z) for y,z in profile] for a in (x-width/2,x+width/2)],tile)


def hull(m):
    p = m.body
    p.hull([(.404,2.04,5.89,.06,0,.222),(.835,2.182,6.612,.07,0,-.021),
            (1.378,2.191,5.279,.063,0,.64)],"hull")
    p.hull([(1.137,3.349,5.798,.094,0,.406),
            (1.37,3.456,5.33,.097,0,.666)],"armor")
    p.pipe((0,1.365,PIVOT[2]),PIVOT,1.151,"alloy",n=48)
    p.rounded((0,1.09,-2.628),(2.163,.126,1.462),"armor",.019,rotation(x=-18))
    for s in SIDES:
        # Fenders roll down in front of the idler. The extension is rubber.
        side_plate(p,s*1.437,.71,FOLD+[(y-.042,z+.012) for y,z in reversed(FOLD)],"hull")
        for u in (1.098,1.775):
            side_plate(p,s*u,.037,[(1.272,-3.087),(1.073,-3.42),(.92,STRAP),
                                     (.747,STRAP-.028),(.713,-3.003),(1.16,-2.937)],"panel")
        p.block((s*1.437,.859,STRAP-.028),(.713,.218,.048),"rubber",.019,rotation(x=19))
        p.block((s*1.437,.95,STRAP),(.729,.044,.043),"armor",.009,rotation(x=19))
        p.rounded((s*1.415,1.225,2.672),(.669,.329,1.544),"armor",.042)
        p.rounded((s*1.432,1.269,-.288),(.681,.245,4.367),"hull",.02)
        for i in range(6):
            z = -2.626+.771*i
            x = s*1.781
            # A replacement section uses the hull paint. Its two halves match.
            finish = "hull" if (s,i)==(-1,1) else "skirt"
            p.rounded((x,.846,z),(.149,.355,.761),finish,.007)
            side_plate(p,x,.149,[(1.26 if i==0 else 1.383,z-.381),(1.031,z-.381),
                                  (1.031,z+.381),(1.383,z+.381)],finish)
            if i:
                side_plate(p,x,.048,[(.681,z-.38),(.54,z-.38),(.418,z),(.54,z+.38),(.681,z+.38)],"armor")
        # Deployed slat screens stand clear of the last road wheel and sprocket.
        for i in range(9):
            p.block((s*1.954,.727+.079*i,2.41),(.052,.017,2.26),"hull")
        for z in (1.307,2.04,2.81,3.52):
            p.block((s*1.929,1.045,z),(.05,.69,.031),"armor")
            p.block((s*1.797,1.282,z),(.292,.043,.039),"armor")
    m.hit("Hull",(0,.943,-.872),(3.593,1.035,5.12))
    m.hit("Engine",(0,.943,2.574),(3.42,1.014,1.764))
    # 4.29 m support length includes half a shoe at either end.
    pitch = .164
    m.tracks(gauge=1.395,stations=[(i/5-.5)*(4.29-pitch) for i in range(6)],
             roller=.375,pitch=pitch,teeth=12,links=81,lift=.30,stroke=.09,
             width=.58,rear_drive=True,steel=True)


def bow(m):
    p = m.joint("Detail")
    # Mounts on the sloping glacis share one local plane.
    tilt = rotation(x=-18)
    def at(x,d):
        return Vector((0,1.09,-2.628))+tilt @ Vector((x,.063,d))

    p.bar(at(-1.04,-.718),at(1.04,-.718),.052,.053,"armor")
    p.rounded((0,.829,-3.292),(2.15,.095,.106),"armor",.009)
    for j in range(5):
        x = (j-2)*.311
        p.rounded(at(x,-.461),(.303,.032,.458),"grip",.005,tilt)
        p.rounded(at(x,.107),(.303,.026,.64),"hull",.005,tilt)
        for u in (-.086,.086):
            p.stud(at(x+u,-.162),r=.019)
    for j in range(5):
        p.block(at(0,-.045+.109*j),(1.541,.042,.022),"armor",rot=tilt)
    for s in SIDES:
        x = s*1.436
        for j in (1,2,3):
            y,z = FOLD[j]
            p.pipe((x-.347,y,z),(x+.347,y,z),.014,"panel",n=8)
            for d in (-.224,0,.224):
                p.pipe((x+d-.076,y,z),(x+d+.076,y,z),.02,"armor",cap="steel",n=10)
        for u in (1.093,1.778):
            p.tube([(s*u,y,z) for y,z in FOLD],.012,"panel")
        for d in (-.184,0,.184):
            p.rounded((x+d,1.391,-2.195),(.046,.027,.576),"panel",.009)
        p.rounded((x,1.173,-3.252),(.62,.024,.371),"grip",.005,rotation(x=-31))
        p.rounded((x,1.326,-2.842),(.618,.023,.439),"grip",.006,rotation(x=-12))
        studs(p,(x-.344,.955,STRAP-.022),(x+.344,.955,STRAP-.022),8,.011,axis=(0,0,-1))
        p.handle((s*1.109,1.39,-2.258),.173,.046,.012,rot=rotation(y=90))
        # A hooded driving lamp and a dark filter behind the opposite guard.
        x = s*.941
        p.rounded(at(x,.203),(.266,.168,.806),"hull",.021,tilt,top="grip")
        p.pipe((x,1.128,-2.817),(x,1.128,-3.042),.121,"armor",cap="alloy",n=20)
        p.pipe((x,1.128,-3.04),(x,1.128,-3.057),.088,"trim",cap="lamp" if s<0 else "night",n=18)
        p.ring((x,1.128,-3.056),.093,.009,"steel",rotation(x=90),18)
        if s<0:
            p.block((x,1.159,-3.076),(.187,.089,.059),"armor",.009)
        for d in (.0,.14):
            p.handle((x,1.012+d*.4,-3.058+d),.257,.255-d*.38,.013,"armor")
        for u in (-.125,.125):
            p.bar((x+u,1.254,-3.058),(x+u,1.259,-2.895),.016,.016,"armor")
        p.pipe((s*.986,1.342,-2.089),(s*.986,1.342,-2.286),.067,"panel",cap="glass",n=16)
        p.rounded((s*.946,.822,-3.309),(.192,.128,.179),"armor",.027)
        p.ring((s*.932,.747,-3.373),.065,.024,"alloy",rotation(z=90),18)
        p.pipe((s*.819,.781,-3.372),(s*1.042,.781,-3.372),.029,"steel",n=9)
        for j in range(6):
            p.stud((s*(.093+j*.157),.828,-3.344),(0,0,-1),.023)
        p.block((s*.677,.633,-3.083),(.093,.193,.111),"armor",.016,rotation(x=37))
    # Low driver's periscope and the lid that swings to the right.
    p.rounded((0,1.281,-2.277),(.541,.111,.202),"hull",.019,tilt)
    p.rounded((0,1.34,-2.288),(.448,.083,.162),"armor",.012,tilt)
    p.block((0,1.347,-2.37),(.311,.065,.037),"glass",rot=tilt)
    p.rounded((0,1.392,-2.341),(.402,.018,.12),"hull",.007)
    lid = m.joint("DriverHatch",(.344,1.385,-1.889))
    lid.pipe((.344,1.34,-1.889),(.344,1.431,-1.889),.089,"armor",n=16)
    lid.pipe((0,1.361,-1.889),(0,1.425,-1.889),.315,"hull",n=32)
    lid.ring((0,1.423,-1.889),.291,.008,"weld")
    lid.handle((-.133,1.418,-1.922),.142,.028,.009,rot=rotation(y=90))


def engine_deck(m):
    p = m.parts["Detail"]
    for s in SIDES:
        # Broad twin cooling grilles with steel ribs and cross members.
        x = s*.528
        p.rounded((x,1.387,2.883),(1.041,.051,.837),"armor",.014)
        p.block((x,1.413,2.883),(.944,.014,.696),"night")
        for j in range(18):
            p.block((x,1.428,2.558+.038*j),(.941,.014,.022),"trim",rot=rotation(x=19))
        for d in (-.468,0,.468):
            p.block((x+d,1.431,2.883),(.017,.024,.742),"panel")
        for d in (-.383,.383):
            studs(p,(x-.444,1.412,2.883+d),(x+.444,1.412,2.883+d),6,.013)
        p.rounded((x,1.381,1.972),(1.018,.032,.843),"hull",.009)
        p.handle((x,1.389,2.31),.186,.042,.014)
        for i in range(3):
            p.pipe((x-.441+.35*i,1.414,2.484),(x-.272+.35*i,1.414,2.484),.025,"hull",cap="steel")
        # Side latch carriers, mudguard bins and external pipe runs.
        for i in range(6):
            z = -2.626+.771*i
            x = s*1.854
            p.block((x,.669,z+.336),(.018,.064,.083),"hull",.004)
            p.pipe((x,.659,z+.282),(x,.659,z+.418),.023,"panel",cap="alloy",n=8)
            for d in (-.341,.341):
                p.stud((x,1.144,z+d),(s,0,0),.018)
                p.stud((x,.717,z+d),(s,0,0),.011)
            p.block((s*1.806,1.013,z+.385),(.018,.686,.027),"trim")
        for z in (-1.428,-.403,.622,1.534,2.88):
            x = s*1.43
            length = .981 if z<1 else .813
            p.rounded((x,1.394,z),(.596,.043,length),"hull",.013)
            for u in (-.18,0,.18):
                p.rounded((x+u,1.417,z),(.038,.02,length-.224),"panel",.007)
            for d in (-1,1):
                p.pipe((x+s*.286,1.417,z+.258*d-.106),(x+s*.286,1.417,z+.258*d+.106),.018,"armor",n=8)
                p.block((x-s*.262,1.398,z+.241*d),(.119,.06,.07),"alloy",.008)
                p.handle((x-s*.262,1.412,z+.241*d),.072,.021,.008)
        p.tube([(s*1.095,1.393,z) for z in (-1.984,-.944,.55,1.88,2.393)],.017,"alloy")
        p.ring((s*.828,.763,3.257),.066,.022,"steel",rotation(z=90),16)
        # Four rear screen sections sit below the fuel drum attachment points.
        for u in (.288,.862):
            for j in range(6):
                p.block((s*u,.527+j*.08,3.511),(.555,.016,.051),"hull")
            for d in (-.263,.263):
                p.block((s*(u+d),.727,3.514),(.019,.442,.039),"armor")
                for y in (.524,.932):
                    p.stud((s*(u+d),y,3.531),(0,0,1),.01,"steel")
        for u in (.066,.574,1.088):
            p.block((s*u,.731,3.481),(.024,.457,.047),"panel")
            p.bar((s*u,1.064,3.287),(s*u,.915,3.482),.041,.031,"armor")
        p.rounded((s*.731,1.149,3.328),(.223,.201,.16),"hull",.019)
        p.tube([(s*.915,1.237,3.329),(s*.716,1.092,3.402),(s*.169,1.051,3.367),
                (s*.109,1.156,3.321)],.023,"alloy",8)
        p.block((s*1.437,.941,3.381),(.62,.424,.028),"rubber",rot=rotation(x=-9))
        p.block((s*1.437,1.134,3.363),(.627,.052,.086),"hull",.01)
        p.rounded((s*1.518,1.22,3.454),(.195,.183,.068),"armor",.016)
        p.pipe((s*1.518,1.22,3.455),(s*1.518,1.22,3.526),.063,"alloy",cap="red",n=18)
        p.ring((s*1.518,1.22,3.528),.067,.01,"armor",rotation(x=90),16)
    # The generator and the angled exhaust shield are on the left shelf.
    p.rounded((-1.43,1.395,2.189),(.589,.079,.423),"armor",.017)
    for j in range(8):
        p.block((-1.43,1.435,2.036+j*.044),(.468,.018,.026),"trim",rot=rotation(x=-31))
    p.rounded((-1.77,1.138,2.04),(.249,.395,.527),"armor",.034)
    p.block((-1.896,1.15,2.04),(.019,.288,.42),"night")
    p.block((-1.923,1.225,2.04),(.036,.265,.494),"hull",.009,rotation(z=-13))
    p.rounded((-1.31,1.194,3.468),(.269,.195,.134),"armor",.013)
    p.pipe((-1.318,1.207,3.512),(-1.318,1.207,3.54),.054,"trim",cap="night",n=16)
    for z in (-1.467,2.176):
        p.pipe((1.433,1.383,z),(1.433,1.429,z),.124,"armor",cap="panel",n=18)
        p.handle((1.433,1.426,z),.122,.027,.008)


def turret(m):
    p = m.joint("Turret",PIVOT)
    # The outer cheeks have a sharp chine. The bustle is narrower than the
    # turret ring and extends well past the crew hatches on the centreline.
    def layer(y,outline):
        return [(s*x,y,z) for s in SIDES for x,z in outline[::s]]
    p.sweep([layer(1.448,[(.326,-1.044),(.62,-.979),(1.152,-.383),(1.12,.646),(.704,1.368)]),
             layer(1.781,[(.326,-1.588),(.686,-1.486),(1.805,-.667),(1.428,.746),(.895,1.84)]),
             layer(2.225,[(.326,-.934),(.579,-.832),(1.169,-.245),(1.03,.633),(.679,1.67)])],"turret")
    p.hull([(1.625,1.214,1.102,.081,-.059,2.092),(1.807,1.498,1.416,.111,-.059,2.018),
            (2.219,1.445,1.342,.105,-.059,1.993)],"panel")
    for s in SIDES:
        # The front modules fan out on both sides of the mantlet.
        for j in range(4):
            def points(t):
                return [(s*(.621+u*1.163-t*.216),1.826+t*.243,-1.547+u*.863+t*.309)
                        for u in ((j+.015)/4,(j+.985)/4)]
            face = (points(0)+points(1)[::-1])[::s]
            finish = "armor" if (s,j)==(1,2) else "relikt"
            p.sweep([[(x,y-.134,z) for x,y,z in face],face],"turret",top=finish)
        p.rounded((s*1.225,1.982,1.104),(.482,.397,1.505),"turret",.036,rotation(y=-s*17))
        p.rounded((s*.926,1.966,2.046),(.407,.429,.868),"panel",.031,rotation(y=-s*11))
    m.hit("Turret",(0,1.851,.419),(2.965,.797,4.257))
    p = m.joint("Cradle",GUN)
    p.rounded((0,1.902,-1.324),(.662,.514,.571),"armor",.065,rotation(x=-14))
    p.lathe(GUN,(0,GUN[1],-1.837),[(0,.251),(.63,.239),(.82,.213),(1,.133)],"canvas",24)
    p = m.joint("Emitter",TIP)
    p.lathe(GUN,TIP,[(0,.115),(.255,.108),(.495,.101),(.504,.133),(.655,.132),
                     (.668,.093),(.969,.087),(.976,.096),(1,.096),(1,.0625),
                     (.968,.0625)],"hull",36,top="night")
    p = m.joint("CoaxEmitter",(.301,1.845,-1.704))
    p.pipe((.301,1.845,-1.324),p.pivot,.049,"alloy",cap="night",n=16)


def mantlet(m):
    p = m.parts["Cradle"]
    # The moving dust boot gathers under a flat, overhanging steel hood.
    hood = Vector((0,2.139,-1.334))
    tilt = rotation(x=-9)
    p.rounded(hood,(.682,.071,.832),"hull",.013,tilt)
    p.rounded((0,2.213,-1.382),(.164,.111,.272),"panel",.018,rotation(x=-12))
    p.pipe((0,2.203,-1.464),(0,2.203,-1.531),.036,"trim",cap="glass",n=14)
    for s in SIDES:
        for i in range(3):
            p.stud(hood+tilt @ Vector((s*.286,.034,-.269+.237*i)),tilt @ Vector((0,1,0)),.012,"alloy")
    for i in range(4):
        y = 1.565+i*.031
        p.tube([(-.271,y+.109,-1.577),(-.222,y+.037,-1.619),(-.107,y,-1.632),
                (.044,y-.012,-1.653),(.233,y+.033,-1.619),(.274,y+.115,-1.586)],.026,"canvas",8)
    p.ring((0,GUN[1],-1.771),.163,.014,"armor",rotation(x=90),28)
    barrel = m.parts["Emitter"]
    for z,r in ((-1.91,.114),(-2.883,.109),(-3.59,.105),(-3.73,.136),(-4.426,.135),
                (-4.642,.097),(-5.472,.094),(-6.109,.091)):
        barrel.pipe((0,GUN[1],z+.013),(0,GUN[1],z-.013),r,"panel",n=28)
        barrel.block((.022,GUN[1]+r,z),(.041,.019,.053),"armor",.004)
    for z0,z1,h in ((-1.914,-3.589,.109),(-4.641,-6.094,.092)):
        barrel.bar((.026,GUN[1]+h,z0),(.026,GUN[1]+h-.009,z1),.024,.016,"panel")
    barrel.ring((0,GUN[1],TIP[2]+.021),.091,.011,"steel",rotation(x=90),32)


def skirt_net(p,s):
    # Stand-off mesh is suspended from the lip of the turret and wraps the
    # rear basket. The knots and wires stay in a single turret detail batch.
    run = [(.413,1.825,-1.627),(.619,1.825,-1.584),(1.834,1.825,-.681),
           (1.785,1.8,-.443),(1.668,1.8,.438),(1.244,1.8,1.896),
           (1.081,1.8,2.582),(.824,1.837,2.934),(0,1.837,2.934)]
    path = [Vector((s*x,y,z)) for x,y,z in run]
    for a,b in zip(path,path[1:]):
        p.bar(a,b,.042,.049,"hull")
        n = max(2,round((b-a).length/.095))
        def drop(q,j):
            return Vector((q.x*(1-.008*j),q.y-.02-j*.075,q.z*(1-.004*j)))
        for j in range(1,5):
            p.pipe(drop(a,j),drop(b,j),.004,"alloy",n=4)
        for i in range(n):
            q = a.lerp(b,i/n)
            p.pipe(drop(q,0),drop(q,4),.0045,"steel",n=4)
            for j in range(1,5):
                p.block(drop(q,j),(.018,.021,.018),"panel")
            if not i%3:
                p.stud((q.x,q.y+.013,q.z),r=.013,tile="alloy")
    # Two spaced panels at the rear follow the rounded corners of the basket.
    for i in range(5):
        y = 1.876+.076*i
        p.tube([(s*1.229,y,1.824),(s*1.088,y,2.563),(s*.824,y,2.937),(0,y,2.937)],
               .012,"hull",6)
    for x,z in ((1.228,1.824),(1.089,2.563),(.824,2.937),(.354,2.937)):
        p.block((s*x,2.008,z),(.024,.412,.028),"armor")
        p.bar((s*x,1.813,z),(s*x*.84,1.77,z-.29),.032,.035,"panel")


def cheek_plates(m):
    p = m.parts["Turret_Detail"]
    for s in SIDES:
        skirt_net(p,s)
        # A second, shallower course behind the four steep outer modules.
        for j in range(3):
            def at(u,t):
                x = (.422+1.147*u)*(1-t)+(.365+.764*u)*t
                z = (-1.229+.852*u)*(1-t)+(-.845+.906*u)*t
                return (s*x,2.073+.173*t,z)
            u,v = (j+.014)/3,(j+.986)/3
            cap = [at(u,0),at(v,0),at(v,1),at(u,1)][::s]
            p.sweep([[(x,y-.084,z) for x,y,z in cap],cap],"armor",top="grip")
            for w in (u+.032,v-.032):
                for d in (.073,.91):
                    p.stud(at(w,d),r=.016,tile="trim")
        # Forward and side camera windows with cast covers.
        x = s*.534
        p.rounded((x,1.931,-1.497),(.224,.211,.234),"panel",.022)
        p.pipe((x,1.943,-1.596),(x,1.943,-1.635),.082,"alloy",cap="glass",n=18)
        p.ring((x,1.943,-1.635),.069,.01,"armor",rotation(x=90),16)
        p.pipe((x,1.943,-1.634),(x,1.943,-1.652),.037,"trim",cap="glass",n=14)
        flank = rotation(y=-s*17)
        for j in range(5):
            x = s*(1.638-.084*j)
            z = .491+.286*j
            p.rounded((x,1.986,z),(.049,.341,.291),"panel",.006,flank)
            for d in (-.123,.123):
                p.stud(Vector((x,1.882,z))+flank @ Vector((s*.022,0,d)),flank @ Vector((s,0,0)),.011)
        x = s*1.521
        p.rounded((x,2.126,.816),(.188,.176,.242),"hull",.018)
        p.pipe((x,2.146,.812),(x+s*.134,2.146,.812),.083,"armor",cap="alloy",n=16)
        p.pipe((x+s*.134,2.146,.812),(x+s*.157,2.146,.812),.058,"trim",cap="glass",n=16)
        p.tube([(x,2.122,.876),(x-s*.06,2.218,.959),(x-s*.116,2.223,1.12),
                (s*1.08,2.189,1.24)],.013,"rubber")
        p.rounded((s*.935,2.169,2.051),(.385,.051,.837),"hull",.009,rotation(y=-s*11))
        p.handle((s*.931,2.188,2.091),.156,.04,.011,rot=rotation(y=-s*11))
        # Rack lid, hinge pins and a whip sprung from the bustle.
        x = -.059+s*.348
        p.rounded((x,2.227,2.14),(.681,.057,1.022),"hull",.009)
        for i in range(4):
            p.stud((x+s*.296,2.255,1.677+i*.302),r=.012,tile="armor")
        for d in (-.166,.166):
            p.pipe((x+d-.087,2.257,1.638),(x+d+.087,2.257,1.638),.022,"armor",cap="alloy")
        p.handle((x,2.243,2.533),.142,.059,.012)
        x = s*.893
        p.pipe((x,2.157,2.343),(x,2.357,2.343),.059,"armor",tip=.046,n=14)
        p.pipe((x,2.341,2.343),(x,2.451,2.343),.028,"alloy",n=10)
        for i in range(5):
            p.pipe((x,2.357+i*.021,2.343),(x,2.369+i*.021,2.343),.041,"trim")
        p.pipe((x,2.412,2.343),(x+s*.036,3.588 if s<0 else 3.164,2.44),.012,"alloy",tip=.005,n=7)
    # Roof plates bridge the gap to the gun hood.
    for i in range(2):
        for j in range(5):
            x,z = (j-2)*.156,-.748+i*.315
            p.rounded((x,2.24,z),(.149,.052,.307),"grip",.006)
            p.stud((x,2.264,z+.113),r=.013)
    for s in SIDES:
        p.tube([(s*.432,2.236,-.63),(s*.465,2.246,-.891),(s*.369,2.223,-.969)],.011,"weld")


def roof(m):
    p = m.joint("Turret_Detail",PIVOT)
    for name,x,z in (("Gunner",-.577,.419),("Commander",.587,.136)):
        commander = name=="Commander"
        h = 2.357 if commander else 2.284
        p.lathe((x,2.184,z),(x,h,z),[(0,.415),(.262,.405),(.76,.379),(1,.356)],"armor",36)
        p.ring((x,h,z),.366,.014,"hull")
        if commander:
            for i in range(-4,5):
                a = i*.505
                p.block((x+.362*sin(a),h-.058,z-.362*cos(a)),(.157,.071,.047),
                        "alloy",.008,rotation(y=-a*180/pi),front="glass")
        for u,v in circle(12):
            p.stud((x+.399*u,2.239,z+.399*v),r=.012)
        lid = m.joint(name+"Hatch",(x,h+.022,z-.304))
        lid.lathe((x,h-.011,z),(x,h+.057,z),[(0,.319),(.75,.314),(1,.287)],"hull",32)
        lid.pipe((x-.173,h+.035,z-.307),(x+.173,h+.035,z-.307),.047,"armor",cap="alloy",n=12)
        for d in (-.122,.122):
            lid.block((x+d,h+.042,z-.242),(.052,.049,.128),"hull",.008)
        lid.ring((x,h+.056,z),.274,.008,"weld")
        lid.handle((x-.054,h+.051,z+.157),.178,.046,.012,"armor")
        lid.pipe((x+.124,h+.05,z+.031),(x+.124,h+.071,z+.031),.067,"panel",n=16)
    # Armoured visor to the left of the gun and a smaller adjacent prism.
    p.rounded((-.788,2.303,-.275),(.424,.332,.422),"hull",.031)
    p.block((-.788,2.347,-.491),(.287,.192,.023),"night")
    p.block((-.788,2.347,-.512),(.232,.173,.018),"glass",rot=rotation(x=9))
    for s in SIDES:
        p.pipe((-.788+s*.181,2.231,-.49),(-.788+s*.181,2.459,-.49),.021,"armor",n=10)
        p.rounded((-.788+s*.182,2.336,-.545),(.026,.191,.129),"hull",.006,rotation(y=-s*17))
    p.rounded((-.788,2.46,-.371),(.434,.035,.327),"panel",.013)
    p.rounded((-.515,2.308,-.682),(.178,.174,.262),"armor",.009,rotation(x=-7))
    p.block((-.515,2.339,-.816),(.128,.07,.019),"glass",rot=rotation(x=7))
    p.rounded((-.515,2.394,-.769),(.202,.018,.154),"panel",.005)
    p.pipe((-.468,2.208,.961),(-.468,2.273,.961),.183,"hull",n=20)
    p.handle((-.468,2.267,.973),.132,.037,.011)
    p.rounded((-.038,2.254,.898),(.431,.067,.256),"armor",.025)
    for s in SIDES:
        p.handle((-.038+s*.121,2.281,.913),.074,.042,.011,"alloy")
    # Wind sensor on a narrow pedestal, behind the gunner.
    p.lathe((-.65,2.181,1.225),(-.65,3.18,1.225),
            [(0,.088),(.12,.079),(.15,.038),(.579,.037),(.603,.059),(.793,.061),(.803,.039),
             (.884,.034),(.906,.052),(.97,.053),(1,.039)],"armor",16,smooth=False)
    for i in range(5):
        y = 2.34+.023*i
        p.pipe((-.65,y,1.225),(-.65,y+.012,1.225),.051,"trim",n=14)
    for y in (2.795,2.945,3.085):
        p.ring((-.65,y,1.225),.057,.008,"alloy",n=16)
    p.rounded((-.706,2.747,1.225),(.268,.06,.212),"hull",.011)
    p.rounded((-.759,2.682,1.207),(.098,.096,.137),"trim",.009)
    p.pipe((-.759,2.68,1.158),(-.759,2.68,1.122),.036,"alloy",cap="glass",n=12)
    p.tube([(-.65,2.469,1.237),(-.736,2.379,1.236),(-.723,2.265,1.441),
            (-.45,2.257,1.532),(-.219,2.252,1.489)],.013,"rubber")
    p.bulb((-.391,2.359,1.265),(.106,.099,.102),"hull",n=14,rows=7)
    p.pipe((-.391,2.216,1.265),(-.391,2.331,1.265),.067,"armor",n=14)


def remote_station(m):
    p = m.parts["Turret_Detail"]
    x,y,z = STATION
    p.pipe((x,2.195,z),STATION,.406,"armor",n=36)
    for u,v in circle(12):
        p.stud((x+.367*u,y,z+.367*v),r=.014)
    base = m.joint("RoofTurret",STATION)
    base.lathe(STATION,(x,2.656,z),[(0,.334),(.18,.331),(.222,.304),(.819,.304),
                                    (.844,.279),(.947,.278),(1,.301)],"hull",36)
    base.ring((x,2.581,z),.305,.011,"armor")
    base.rounded((x-.271,2.567,z+.081),(.205,.378,.451),"panel",.021)
    base.pipe((x-.323,2.809,z),(x-.323,2.914,z),.087,"armor",n=16)
    side_plate(base,x-.306,.172,[(2.932,z-.16),(2.81,z-.16),(2.556,z+.072),
                                 (2.564,z+.259),(2.847,z+.267),(2.932,z+.172)],"armor")
    for i in range(5):
        base.stud((x-.372,2.423+i*.059,z+.198),(-1,0,0),.011)
    sight = m.joint("Sight",STATION)
    sight.pipe((x,2.646,z),(x,2.979,z),.228,"panel",n=32)
    sight.ring((x,2.683,z),.231,.012,"armor")
    sight.rounded((x,2.817,z-.188),(.331,.297,.228),"hull",.027)
    sight.block((x,2.814,z-.309),(.291,.243,.023),"trim")
    sight.block((x,2.85,z-.33),(.233,.117,.017),"glass",rot=rotation(x=8))
    for d in (-.069,.069):
        sight.pipe((x+d,2.752,z-.303),(x+d,2.752,z-.335),.047,"alloy",cap="glass",n=16)
    sight.block((x,2.97,z-.219),(.347,.023,.274),"armor",.009)
    sight.rounded((x+.204,2.762,z+.123),(.139,.402,.314),"hull",.014)
    for i in range(2):
        sight.block((x+.271,2.659+i*.181,z+.123),(.014,.028,.228),"armor",.004)
    sight.handle((x+.222,2.884,z+.279),.082,.04,.008,rot=rotation(x=90))
    x -= .37
    cradle = m.joint("RoofCradle",(x,2.95,z))
    cradle.rounded((x,2.946,z+.01),(.195,.146,.659),"hull",.015)
    cradle.pipe((x-.125,2.95,z),(x+.119,2.95,z),.081,"panel",cap="alloy",n=16)
    side_plate(cradle,x,.182,[(3.016,z-.495),(2.934,z-.495),(2.884,z-.182),
                               (2.884,z+.217),(3.031,z+.217)],"panel")
    cradle.rounded((x-.169,2.883,z+.145),(.156,.261,.347),"armor",.017)
    cradle.block((x-.169,3.014,z+.145),(.175,.029,.357),"panel",.009)
    for d in (-.113,.113):
        cradle.block((x-.249,2.885,z+.145+d),(.017,.244,.034),"alloy")
    cradle.tube([(x-.154,2.761,z+.219),(x-.098,2.692,z+.297),
                 (x-.087,2.543,z+.281),(x+.018,2.486,z+.194)],.012,"rubber")
    # The short forward overhang clears the wind mast and radio whips in traverse.
    muzzle = z-.911
    gun = m.joint("RoofEmitter",(x,2.95,muzzle))
    gun.lathe(cradle.pivot,gun.pivot,[(0,.036),(.45,.034),(.469,.021),(.89,.017),
                                     (.907,.034),(.982,.033),(1,.029),(1,.015),(.964,.015)],
              "alloy",16,top="night")
    for j in range(5):
        gun.pipe((x,2.95,z-.491-.019*j),(x,2.95,z-.5-.019*j),.037,"trim",n=12)
    gun.block((x,2.991,z-.687),(.032,.096,.027),"steel")
    gun.ring((x,3.045,z-.687),.026,.007,"alloy",rotation(x=90),12)
    for d in (.024,.053,.082):
        gun.pipe((x-.034,2.95,muzzle+d),(x+.034,2.95,muzzle+d),.011,"trim",cap="night",n=8)


def smoke(m):
    # Two banks of six, staggered across three rows in their side recesses.
    for sign,side in zip(SIDES,"LR"):
        bank = m.joint("Smoke"+side,(sign*1.417,2.229,.043))
        bank.rounded((sign*1.303,1.965,.381),(.39,.349,.161),"armor",.015,rotation(y=-sign*25))
        bank.bar((sign*1.505,1.891,.053),(sign*1.402,1.923,.487),.068,.092,"hull")
        for count in (1,2,3):
            for j in range(count):
                u = j-.5*(count-1)
                a = Vector((sign*(1.304+u*.121),1.826+count*.102,.368+u*.031))
                b = a+Vector((sign*(.134+.029*u),.112,-.326))
                bank.pipe(a,b,.053,"armor",n=16)
                bank.pipe(a.lerp(b,.86),b,.059,"hull",cap="coal",n=16)
                bank.pipe(b,a.lerp(b,1.034),.039,"trim",cap="alloy",n=12)
                bank.ring(a.lerp(b,.755),.055,.005,"steel",rotation(x=75,y=-sign*21),12)
        bank.tube([(sign*1.55,1.844,.259),(sign*1.517,1.972,.388),
                   (sign*1.437,2.018,.474),(sign*1.196,2.056,.438)],.013,"rubber")


def proryv():
    m = Assembly("RivalTank",dict(hull="49543d",armor="3c4734",panel="526045",
                                 turret="414f39",relikt="373f2e",skirt="565d44",
                                 canvas="39372b",hub="464d37",grip="444d37",weld="49543e"),
                 deck=dict(OLIVE_DECK,relikt="3b3f29",skirt="505236",weld="484a31"))
    hull(m)
    turret(m)
    roof(m)
    bow(m)
    engine_deck(m)
    mantlet(m)
    cheek_plates(m)
    remote_station(m)
    smoke(m)
    for name,pivot in dict(Driver=(0,.891,-1.889),Gunner=(-.577,1.597,.419),
                           Commander=(.587,1.597,.136)).items():
        m.joint("Seat"+name,pivot)
    m.joint("TailLight",(1.519,1.22,3.534))
    breach(m,(.27,1.421,2.939),.548)
    debris(m,1.717,3.34)
    for tag in ("Emitter","CoaxEmitter","RoofEmitter"):
        part = m.parts[tag]
        assert abs(min(v[2] for v in part.verts)-part.pivot.z)<.0001, tag
    assert abs(max(abs(v[0]) for v in m.body.verts)-1.98)<.001
    assert abs(max(v[1] for v in m.parts["Turret"].verts)-2.225)<.001
    return m


def master():
    # Wear and fluids use Blender space, with the bow along +Y.
    proryv().build(broken=.8,dust=.28,service=.83,
                   wear=[((-.577,-.419,2.303),(2.3,2.3,7)),((.587,-.136,2.366),(2.3,2.3,7)),
                         ((0,1.889,1.413),(2.6,2.6,7)),((1.7,-.54,1.373),(4.4,1.73,5.8))],
                   fuel=[(1.433,1.467,1.429),(1.433,-2.176,1.429)],
                   exhaust=((-1.904,-2.04,1.12),(2.8,1.25,2.2)),muzzle=-TIP[2])
