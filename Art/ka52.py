"""Kamov Ka-52. Metres, +Y up, -Z forward, origin midway between radome and rudder.

Overall length turning, length and width fixed, height, rotor diameter and engine layout:
https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/161
Wheel sizes, 400 x 150 and 700 x 250 mm:
http://www.id-bedretdinov.ru/journals/articles/russkiy-alligator-ka-52
Rotation sense and .53 m chord use the parent Ka-50:
https://ru.wikipedia.org/wiki/Ка-50
Profile, stations, head spacing, effective flap pin, spar droop, stores, paint
and panel details are visual estimates from the following, not a maintenance drawing:
https://russianplanes.net/images/to263000/262808.jpg
https://russianplanes.net/images/to113000/112234.jpg
https://commons.wikimedia.org/wiki/File:Kamov_Ka-52_‘RF-90392_-_80_red’_(36581837323).jpg
"""
from math import cos, pi, sin

from armour import SIDES, Vector, breach, circle, debris, rotation
from apache import airman, foil, seam, shell
from blackhawk import panel, pane
from ruair import air_force, airframe, landing, number, on_skin, rotor, star

LENGTH,SPAN,HEIGHT = 14.20,7.30,4.93
RADIUS = 14.5/2
NOSE,END = -LENGTH/2,LENGTH/2
MAST = END+RADIUS-16
MAIN = Vector((0,3.245,MAST))
UPPER = Vector((0,4.58,MAST))
HINGE = .29
RING = Vector((.916,1.059,-2.944))
CRADLE = Vector((.997,1.023,-3.008))
TIP = Vector((CRADLE.x,CRADLE.y,-4.922))


def fuselage(m):
    p,d = m.body,m.parts["Detail"]
    # The radar fairing becomes a broad almost rectangular cross section at the latches.
    nose = shell(p,[(NOSE,0,.043,1.117,1.191),(-7.052,0,.229,1.032,1.268),
        (-6.919,0,.419,.942,1.371),(-6.684,0,.557,.874,1.487),
        (-6.383,0,.635,.833,1.564),(-6.064,0,.683,.804,1.613),
        (-5.912,0,.694,.795,1.63)],"radome",.775)
    seam(d,nose[-1],.012)
    hull = shell(p,[(-5.922,0,.698,.792,1.632),(-5.663,0,.775,.686,1.677),
        (-5.358,0,.814,.639,1.716),(-4.963,0,.841,.609,1.698),
        (-4.586,0,.866,.593,1.672),(-3.455,0,.891,.559,1.657),
        (-2.881,0,.887,.551,1.784),(-1.83,0,.87,.525,1.826),
        (-.415,0,.86,.574,1.893),(.693,0,.843,.703,1.962),
        (1.519,0,.771,.882,1.958),(2.544,0,.632,1.104,1.974),
        (3.859,0,.479,1.392,1.983),(5.26,0,.311,1.624,2.017),
        (6.33,0,.17,1.808,2.05),(6.743,0,.072,1.875,2.021)],"hull",.51,
        {(j,i):"belly" for j in range(15) for i in range(2,10)})
    for i in (1,3,5,7,9,10,12,14):
        seam(d,hull[i])
    # The second shell starts behind the cabin. It falls into the narrow tail cone.
    spine = shell(p,[(-3.506,0,.739,1.489,2.429),(-3.318,0,.817,1.383,2.497),
        (-3.027,0,.862,1.35,2.597),(-2.508,0,.889,1.362,2.666),
        (-1.735,0,.91,1.443,2.684),(-.923,0,.916,1.485,2.661),
        (.386,0,.864,1.556,2.562),(1.518,0,.741,1.724,2.494),
        (2.785,0,.587,1.766,2.376),(4.459,0,.366,1.815,2.226),
        (5.413,0,.244,1.859,2.193),(6.465,0,.083,1.914,2.069)],"panel",.61)
    for i in (1,3,5,7,8,9):
        seam(d,spine[i])
    for s in SIDES:
        d.tube([q[1 if s>0 else 11] for q in hull[1:14]],.009,"armor",6)
        # Recessed steps, tiedowns, drains and cable runs.
        for z,x in ((-3.61,.89),(-4.34,.873)):
            d.tube([(s*x,.917,z-.143),(s*(x+.047),.814,z-.139),
                    (s*(x+.058),.798,z+.111),(s*x,.908,z+.119)],.016,"steel",8)
        for i in range(2,11):
            for j in ((1,2,3) if s>0 else (9,10,11)):
                pt = hull[i][j]
                d.stud(pt,(s,0,0),.009,"alloy")
        for y,z in ((1.24,-5.638),(1.417,-4.906),(1.463,-3.592)):
            at = on_skin(hull,s,y,z)
            d.rounded(at(0,0,.006),(.018,.064,.119),"panel",.008)
            d.pipe(at(0,0,0),at(0,0,.022),.017,"steel",cap="trim")
        d.tube([q[1 if s>0 else 11] for q in hull[10:]],.023,"belly",8)
        d.bar((s*.39,.819,.97),(s*.424,.516,.994),.055,.087,"alloy")
        d.pipe((s*.557,.824,-5.206),(s*.557,.742,-5.248),.086,"trim",cap="lamp",n=16)
        m.drains.append((s*.832,1.414,-4.928,.292))
    for z,y,h in ((-2.754,.576,.182),(-1.297,.53,.198),(.628,.725,.371),(2.421,1.114,.352)):
        d.bar((0,y,z),(0,y-h,z+.056),.054,.136,"belly",.015)
    for z,y in ((1.143,2.502),(2.342,2.419),(4.843,2.177)):
        d.bar((0,y-.027,z),(0,y+.185,z+.042),.041,.121,"armor",.01)
    d.pipe((0,2.47,1.719),(0,2.564,1.719),.052,"trim",cap="red",n=16)
    return spine


def cockpit(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    # One shared instrument hood. The outer ends sweep aft under the quarter lights.
    d.rounded((0,1.818,-4.663),(1.278,.378,.194),"coal",.037,rotation(x=-9))
    panel(d,[(-.654,2.061,-4.517),(-.643,2.061,-4.736),(-.505,2.061,-4.854),
             (.505,2.061,-4.854),(.643,2.061,-4.736),(.654,2.061,-4.517)],
          (0,1,0),"seal",.062)
    for s,role in zip(SIDES,("Pilot","Gunner")):
        def at(x,y,z):
            return Vector((s*x,y,z))

        airman(m,role,at(.381,1.485,-4.09),console=False)
        for x in (.159,.466):
            d.rounded(at(x,1.843,-4.552),(.267,.245,.038),"seal",.01,rotation(x=-9))
            d.block(at(x,1.847,-4.53),(.204,.172,.011),"display",rot=rotation(x=-9))
            for i in range(6):
                d.block(at(x-.085+.034*i,1.732,-4.513),(.019,.018,.016),"steel")
        d.rounded(at(.681,1.603,-4.208),(.126,.183,.673),"coal",.014)
        for i in range(4):
            d.stud(at(.681,1.695,-4.049-i*.09),r=.017,tile="steel")
        a,b = at(.035,1.68,-5.43),at(.593,1.651,-5.228)
        c,e = at(.548,2.303,-4.737),at(.039,2.387,-4.801)
        u,v = at(.777,1.585,-4.732),at(.693,2.342,-4.541)
        f,h = at(.764,2.428,-3.512),at(.054,2.534,-3.453)
        outer,inner = c.lerp(b,.164),c.lerp(e,.264)
        bend = outer.lerp(inner,.5).lerp(c,.45)
        n = at(.21,.743,-.74)
        pane(p,g,[a,b,outer,bend,inner,e],n)
        panel(p,[outer,c,inner,bend],n,"armor")
        d.tube([vtx+n*.025 for vtx in (b,outer,bend,inner,e)],.009,"steel",7)
        pane(p,g,[b,u,v,c],(s,.22,-.343))
        pane(p,g,[e,c,v,f,h],(s*.17,1,-.175))
        panel(p,[at(.775,1.438,-5.342),b,u,at(.864,1.44,-4.757)],(s,0,-.18))
        panel(p,[f,at(.859,1.548,-3.391),at(.812,1.853,-3.187),at(.78,2.332,-3.141)],(s,0,0))
        panel(p,[h,f,at(.78,2.332,-3.141),at(0,2.576,-3.109)],(s*.11,1,0),"panel")
        if s>0:
            panel(p,[e,at(-.04,2.387,-4.801),at(-.054,2.534,-3.453),h],(0,1,-.124),"armor")
        d.tube([a+at(.044,0,-.033),a.lerp(e,.29)+at(.053,.014,-.049),
                a.lerp(e,.789)+at(.032,.007,-.041)],.009,"seal",7)
        d.bar(a.lerp(e,.18)+at(.076,.013,-.033),a.lerp(e,.921)+at(.094,.008,-.031),
              .021,.019,"trim",.005)
        # Reverse the hinge on the port canopy so both open out with positive rotation.
        start,end = (v,f) if s<0 else (f,v)
        door = m.joint("Door"+role,start)
        pane(door,m.joint(role+"_Glass",start),[u,v,f,at(.858,1.655,-3.441),
             at(.855,1.578,-3.781)],(s,.131,0))
        m.joint("Door"+role+"End",end)
        panel(door,[at(.84,1.578,-4.304),at(.859,1.937,-3.937),at(.862,1.981,-3.516),
              at(.876,1.609,-3.443)],(s,.08,0),"armor",.042)
        for f0 in (.173,.839):
            door.pipe(start.lerp(end,f0-.061),start.lerp(end,f0+.061),.036,"alloy",n=12)
        door.tube([at(.869,1.647,-3.887),at(.909,1.678,-3.826),
                   at(.906,1.682,-3.676),at(.872,1.659,-3.643)],.014,"steel")
        d.pipe(at(.742,1.459,-5.562),at(.817,1.473,-5.728),.072,"trim",cap="optic",n=18)
        d.pipe(at(.729,1.504,-5.559),at(.862,1.777,-5.63),.02,"armor")
        d.pipe(at(.862,1.779,-5.589),at(.862,1.779,-5.894),.016,"steel",tip=.008)
        d.pipe(at(.453,1.496,-3.619),at(.431,2.297,-3.602),.046,"coal")
    p.bar((0,1.658,-5.431),(0,2.387,-4.801),.074,.081,"armor",.012)
    p.rounded((0,1.625,-4.114),(.113,.204,1.029),"seal",.026)
    # GOES-451 sight with two large coated circular apertures, separate from the radome.
    pivot = Vector((0,.61,-5.828))
    p.pipe((0,.842,pivot.z),(0,.684,pivot.z),.283,"belly",n=28)
    q = m.joint("Gimbal",pivot)
    q.bulb(pivot,(.331,.31,.322),"radome",32,17)
    q.rounded((0,.591,-6.096),(.394,.251,.108),"trim",.044)
    for x,y,r in ((-.079,.594,.089),(.092,.636,.058),(.103,.521,.037)):
        q.pipe((x,y,-6.137),(x,y,-6.166),r,"steel",cap="optic",n=24)
        q.ring((x,y,-6.166),r,.009,"seal",rotation(x=90),24)
    for s in SIDES:
        q.pipe((s*.264,.61,pivot.z),(s*.343,.61,pivot.z),.101,"belly",cap="radome",n=18)


def engines(m,s):
    p,d = m.body,m.parts["Detail"]
    x = .915*s
    # Turn the nacelle skin back through the rim to the recessed dark throat.
    cap = len(p.faces)
    inlet = {(j,i):tile for j,tile in enumerate(("night","seal","alloy")) for i in range(24)}
    pod = shell(p,[(-2.685,x,.303,1.822,2.529),(-2.817,x,.315,1.818,2.538),
        (-2.844,x,.323,1.801,2.553),(-2.834,x,.342,1.779,2.576),(-2.747,x,.385,1.756,2.624),
        (-2.568,x,.405,1.683,2.671),(-2.05,x,.425,1.65,2.683),
        (-1.353,x,.437,1.638,2.68),(-1.052,x,.432,1.641,2.666),
        (-.856,x,.416,1.694,2.612),(-.652,x,.382,1.784,2.589),
        (-.275,x,.339,1.853,2.515),(.063,x,.211,1.923,2.473)],"panel",.717,inlet)[3:]
    p.finishes[cap] = "night"
    for i in (1,2,5,7,8):
        seam(d,pod[i],.007)
    p.bulb((x,2.234,-2.869),(.25,.24,.219),"seal",28,14)
    p.pipe((x,2.234,-2.776),(x,2.234,-2.664),.102,"trim",n=16)
    d.pipe((x+s*.135,2.157,-3.02),(x+s*.334,2.06,-2.822),.017,"alloy")
    d.pipe((x,2.234,-3.061),(x,2.234,-3.096),.02,"steel",n=12)
    number(d,on_skin(pod,s,2.318,-1.887),"80",.337)
    for j in range(4):
        for z in (-1.208,-1.095,-.992):
            d.block((s*(1.344-j*.009),2.275+j*.045,z),(.018,.021,.078),"trim",
                    rot=rotation(z=s*(18+4*j)))
    for i in (2,3,4,6):
        for j in (0,1,-1,-2):
            pt = pod[i][j if s>0 else 12-j]
            d.stud(pt,(s,0,0),.009,"steel")
    # Flared, outward-canted exhaust lip with recessed outlet and overlapping cooling shroud.
    first,last = Vector((s*.955,2.209,-.948)),Vector((s*1.598,2.256,-.632))
    p.lathe(first,last,[(0,.305),(.43,.347),(.64,.37),(.779,.356),(.843,.333),
            (.845,.317),(.97,.313),(1,.293),(.991,.271),(.82,.239)],"alloy",28,top="night",
            side={(j,i):"soot" if j==8 else "armor" for j in (0,1,2,3,8) for i in range(28)})
    for i in range(4):
        z = -.334+i*.074
        d.bar((s*1.184,2.125,z),(s*1.179,2.352,z),.038,.026,"soot",.008)
    m.drains.append((s*1.334,2.072,-1.065,.317))


def wings(m,s):
    p,d = m.body,m.parts["Detail"]
    wing = foil(p,[(.722,1.734,-2.201,-.295,.343),(1.182,1.744,-2.116,-.346,.302),
        (1.609,1.716,-2.041,-.419,.241),(2.511,1.677,-1.932,-.563,.196),
        (3.149,1.626,-1.851,-.664,.163),(3.291,1.62,-1.834,-.681,.139)],s,"hull")
    for i in (1,2,4):
        seam(d,wing[i])
    d.tube([ring[3 if s<0 else -4] for ring in wing[1:]],.009,"join")
    # Stub wing pylons, empty innermost station, and the bulbous tip fairing.
    for a,y,z,l in ((1.534,1.496,-1.258,1.001),(2.266,1.302,-1.263,1.209),
                    (3.163,1.369,-1.273,.933)):
        p.hull([(y,.148,l,.049,s*a,z),(y+.074,.182,l,.043,s*a,z),
                (1.667,.189,l*.896,.059,s*a,z+.027)],"armor")
        for j in SIDES:
            d.pipe((s*a-.124,y,z+j*l*.26),(s*a+.124,y,z+j*l*.26),.039,"alloy",cap="trim")
    x = s*3.172
    tip = shell(p,[(-2.012,x,.119,1.559,1.76),(-1.938,x,.177,1.471,1.837),
                (-1.682,x,.199,1.436,1.872),(-.64,x,.19,1.467,1.863),
                (-.478,x,.164,1.481,1.775),(-.423,x,.127,1.519,1.701)],"panel",.531)
    seam(d,tip[1])
    p.pipe((x,1.716,-1.216),(s*(SPAN/2-.069),2.02,-1.215),.029,"trim")
    p.bulb((s*(SPAN/2-.069),2.02,-1.215),(.069,.071,.078),"seal",16,8)
    d.pipe((s*3.354,1.695,-1.08),(s*3.389,1.695,-1.08),.032,"seal",
           cap="red" if s<0 else "nav")
    d.rounded((s*3.371,1.657,-1.48),(.029,.193,.363),"steel",.012)
    for row in range(4):
        for col in range(8):
            d.pipe((s*3.38,1.589+row*.044,-1.635+col*.043),
                   (s*3.392,1.589+row*.044,-1.635+col*.043),.017,"alloy",cap="seal",n=8)


def tail(m,spine):
    p,d = m.body,m.parts["Detail"]
    # Narrow swept dorsal fillet, fixed end plates, and a separate rudder seam.
    for s in SIDES:
        air_force(d,on_skin(spine,s,2.097,2.573),.158)
        panel(p,[(s*.035,1.966,4.192),(s*.054,2.285,5.027),
                 (s*.065,2.64,5.633),(s*.061,2.012,6.106)],(s,0,0),"panel",.069)
        panel(p,[(s*.072,1.864,5.902),(s*.072,2.52,5.6),(s*.072,3.996,6.161),
                 (s*.072,4.008,6.708),(s*.072,1.917,END)],(s,0,.03),"hull",.073)
        d.tube([(s*.074,1.976,6.562),(s*.074,3.296,6.495),(s*.074,3.995,6.447)],.009,"join")
        star(d,lambda y,z,lift: Vector((s*(.073+lift),3.547+y,6.398+s*z)),.191)
        for y,z in ((2.176,6.55),(2.912,6.513),(3.779,6.458)):
            d.pipe((s*.08,y,z),(s*.08,y+.092,z),.021,"alloy")
        d.pipe((s*.103,3.066,6.878),(s*.103,3.286,6.84),.019,"panel")
        d.pipe((s*.221,1.986,5.343),(s*.391,1.986,5.429),.071,"armor",cap="optic",n=14)
        foil(p,[(.152,2.074,3.544,4.79,.173),(.635,2.073,3.564,4.786,.162),
             (2.404,2.083,3.876,4.754,.077)],s,"panel")
        outline = [(s*2.396,y,z) for z,y in ((3.87,1.887),(3.728,2.314),(3.804,2.526),
                   (4.425,2.529),(4.649,2.302),(4.766,2.086),(4.526,1.711),(4.127,1.714))]
        panel(p,outline,(s,0,0),"hull",.068)
        d.tube(outline+outline[:1],.011,"armor")
        d.pipe((s*.206,1.769,5.758),(s*.185,1.769,6.574),.033,"belly")
        for station in (1.919,2.178,2.437):
            d.stud(on_skin(spine,s,2.078,station)(0,0,.007),(s,0,0),.018,"steel")
    p.bar((0,1.988,5.401),(0,2.71,5.669),.117,.283,"panel",.038)
    d.pipe((0,3.991,6.417),(0,4.042,6.417),.031,"seal",cap="lamp")
    m.joint("TailLight",(0,4.042,6.417))


def undercarriage(m):
    p,d = m.body,m.parts["Detail"]
    landing(m,2.67,-5.033,-.234,(.20,.15),(.35,.25))
    for s in SIDES:
        p.bar((s*.711,1.342,-.417),(s*1.213,.934,-.246),.14,.153,"belly",.024)
        p.pipe((s*1.221,1.033,-.257),(s*1.223,.37,-.234),.052,"silver",n=14)
        p.pipe((s*1.219,1.029,-.257),(s*1.223,.671,-.244),.074,"alloy",n=16)
        p.pipe((s*1.212,.35,-.234),(s*1.337,.35,-.234),.071,"alloy",n=16)
        d.tube([(s*.811,.637,-.052),(s*1.101,.672,-.018),(s*1.209,.364,-.219)],.038,"steel")
        d.tube([(s*.828,.922,-.444),(s*1.267,1.024,-.406),(s*1.275,.786,-.366),
                (s*1.207,.534,-.286),(s*1.231,.382,-.186)],.013,"seal")
        # The lower edge of the wheel hollow opens into the belly fairing.
        lip = [Vector((s*.874,.972+.361*sin(k*pi/16),.694+.361*cos(k*pi/16))) for k in range(17)]
        sill = [Vector((s*.849,.777,.335)),Vector((s*.812,.844,1.055))]
        panel(p,lip+sill,(s,0,.118),"trim",.088)
        d.tube(lip,.016,"panel",8)
        d.tube([lip[-1],*sill,lip[0]],.018,"belly",8)
        panel(d,[lip[0],Vector((s*.887,1.025,.647)),lip[-1],*sill],(s,0,.068),"belly",.027)
        d.pipe((s*.498,.663,-1.116),(s*.498,.493,-1.116),.136,"belly",cap="trim",n=16)
        d.bulb((s*.498,.482,-1.116),(.115,.086,.128),"optic",16,8)


def gun(m):
    # NPPU-80: the cradle lives against the starboard cheek, not under the sight.
    p = m.body
    t = m.joint("Turret",RING)
    d = m.joint("Turret_Detail",RING)
    c = m.joint("Cradle",CRADLE)
    barrel = m.joint("Emitter",TIP)
    p.rounded((.839,1.12,-2.767),(.217,.491,1.131),"armor",.047)
    t.rounded((.951,1.079,-2.854),(.21,.357,.894),"trim",.044)
    t.pipe((.813,1.04,-3.017),(1.136,1.04,-3.017),.129,"alloy",cap="trim",n=20)
    t.pipe((1.017,1.185,-2.757),(1.059,1.19,-3.53),.037,"steel")
    for z in (-2.665,-3.017,-3.412):
        d.stud((1.065,1.186,z),(1,0,0),.027,"alloy")
    d.tube([(.914,.881,-2.365),(1.117,.832,-2.566),(1.11,.904,-3.098),
           (1.031,.994,-3.269)],.029,"seal",8)
    c.rounded((.997,1.023,-3.259),(.179,.226,.663),"alloy",.022)
    c.pipe(CRADLE,(.997,1.023,-3.807),.074,"trim",tip=.062,n=16)
    for z in (-3.597,-3.778):
        c.ring((.997,1.023,z),.068,.009,"steel",rotation(x=90),16)
    barrel.lathe(CRADLE,TIP,[(0,.05),(.423,.05),(.455,.034),(.849,.026),(.86,.043),
                 (.901,.043),(.908,.055),(.924,.055)],"alloy",18,top="night")
    for s in SIDES:
        barrel.block(TIP+Vector((0,s*.045,.088)),(.059,.02,.132),"trim",.005)
    barrel.lathe(CRADLE,TIP,[(.981,.054),(.996,.054),(1,.047),(1,.017),(.982,.017)],
                 "alloy",18,top="night",smooth=False,side={(3,i):"night" for i in range(18)})


def stores(m,s,side):
    p,d = m.body,m.parts["Detail"]
    # The 20 openings form two offset concentric rings of 13 and 7 in the front photograph.
    x,y,z = s*2.266,.991,-2.173
    m.joint("AuxEmitter" if s<0 else "AuxEmitterR",(x,y,z))
    p.lathe((x,y,z+.114),(x,y,-.58),[(0,.264),(.056,.275),(.145,.276),
            (.773,.276),(.928,.268),(1,.247)],"silver",36,top="trim")
    for station in (z+.147,z+.446,-.895,-.687):
        d.ring((x,y,station),.271,.008,"steel",rotation(x=90),32)
    p.pipe((x,y,z+.126),(x,y,z+.099),.258,"trim",n=32)
    for i,(u,v) in enumerate([(r*a,r*b) for n,r in ((13,.207),(7,.107))
                              for a,b in circle(n,pi*.5)]):
        a,b = x+u,y+v
        p.pipe((a,b,z+.108),(a,b,z+.011),.046,"alloy",cap="night",n=12)
        d.pipe((a,b,-.599),(a,b,-.569),.041,"steel",cap="night",n=10)
        tag = f"Rocket{side}{i:02}"
        if i==0 and s<0:
            m.joint(tag,(a,b,z)).lathe((a,b,z+.016),(a,b,z),[(0,.038),(.58,.035),(1,.028)],"steel",12)
        else:
            m.copies.append((tag,"RocketL00",(a,b,z),0))
    # Each expendable cap is linked. The empty launcher tubes, suspension frame and clamps stay.
    x = s*3.163
    m.joint("Missile"+side+"Cradle",(x,1.358,-1.199))
    m.joint("Missile"+side,(x,.886,-2.519))
    p.rounded((x,.905,-1.176),(.089,.962,.812),"rack",.017)
    for j in range(6):
        y = 1.198-.292*(j//2)
        a = x+s*((j%2)*2-1)*.165
        for station in (-1.493,-.838):
            p.bar((x,y-.109,station),(a+.056*s,y-.109,station),.063,.093,"rack",.01)
            d.ring((a,y,station),.097,.011,"alloy",rotation(x=90),14)
        p.lathe((a,y,-2.505),(a,y,.164),[(0,.095),(.039,.101),(.061,.092),
            (.912,.092),(.941,.101),(.969,.101),(1,.084)],"store",16,top="seal")
        p.pipe((a,y,-2.493),(a,y,-2.51),.084,"trim",cap="night",n=16)
        tag = "Store"+str(2*j+(s>0))
        if tag=="Store0":
            m.joint(tag,(a,y,-2.519)).lathe((a,y,-2.505),(a,y,-2.519),
                [(0,.081),(.67,.079),(1,.067)],"olive",16)
        else:
            m.copies.append((tag,"Store0",(a,y,-2.519),0))


def rotors(m):
    p = m.body
    p.lathe((0,2.563,MAST),MAIN,[(0,.311),(.188,.302),(.236,.252),
        (.273,.229),(.433,.186),(.51,.161),(1,.112)],"trim",28)
    p.ring((0,2.711,MAST),.267,.024,"alloy",n=28)
    p.ring((0,2.915,MAST),.187,.026,"steel",n=28)
    for x,z in circle(6):
        m.parts["Detail"].pipe((x*.317,2.634,MAST+z*.317),
                               (x*.181,2.929,MAST+z*.181),.023,"alloy")
    for centre,upper in ((MAIN,False),(UPPER,True)):
        rotor(m,centre,3,RADIUS,.53,HINGE,.98,1.84,.328,10,60 if upper else 0,upper,upper)
    # Concentric drive. The lower barrel and scissors turn independently of
    # the upper shaft, swashplate and control links above the bearing.
    lower = m.parts["Rotor"]
    bearing = MAIN+Vector((0,.557,0))
    lower.lathe(MAIN,bearing,[(0,.136),(.23,.141),(.29,.174),(.34,.177),
                (.387,.151),(.789,.151),(.813,.171),(.916,.171),(.945,.213),(1,.213)],
                "silver",28,top="trim")
    lower.ring(MAIN+Vector((0,.193,0)),.166,.017,"alloy",n=28)
    lower.ring(bearing-Vector((0,.045,0)),.19,.024,"steel",n=28)
    links = m.parts["Rotor_Detail"]
    for i in range(3):
        f = rotation(y=i*120)
        def arm(r,h,q=0):
            return MAIN+f@Vector((r,h,q))
        for s in SIDES:
            links.bar(arm(.157,.073,.081*s),arm(.285,.295,.038*s),.04,.039,"alloy",.007)
            links.bar(arm(.285,.295,.038*s),arm(.183,.511,.046*s),.031,.043,"steel",.007)
        links.pipe(arm(.285,.295,-.074),arm(.285,.295,.074),.037,"steel",cap="trim",n=12)
    shaft = m.parts["RotorUpper"]
    shaft.lathe(bearing,UPPER,[(0,.16),(.023,.209),(.058,.241),(.123,.241),
                (.149,.179),(.183,.121),(.228,.107),(.598,.107),(.646,.137),(1,.111)],
                "steel",28)
    shaft.ring(bearing+Vector((0,.071,0)),.238,.021,"alloy",n=28)
    shaft.ring(bearing+Vector((0,.134,0)),.142,.013,"silver",n=24)
    shaft.lathe(UPPER,(0,HEIGHT,MAST),[(0,.067),(.76,.053),(.82,.082),(.976,.082),(1,.037)],
                "alloy",16)
    links = m.parts["RotorUpper_Detail"]
    for i in range(3):
        f = rotation(y=60+i*120)
        def at(r,h,q=0):
            return UPPER+f@Vector((r,h,q))
        shaft.bar(at(.036,.294),at(.346,.294),.031,.082,"alloy",.006)
        shaft.pipe(at(.322,.298),at(.337,.064),.014,"steel")
        shaft.bar(at(.157,-.705),at(.308,-.705),.06,.082,"alloy",.008)
        shaft.pipe(at(.194,-.226),at(.289,-.697),.023,"silver",n=12)
        links.pipe(at(.289,-.697,-.054),at(.289,-.697,.054),.031,"alloy",cap="steel")
        links.pipe(at(.289,-.697),at(.251,-.517),.034,"alloy",n=12)
        links.bar(at(.108,-.375),at(.215,-.226),.043,.04,"steel",.006)
        links.tube([at(.151,-.701,.118),at(.127,-.49,.083),at(.13,-.262,.092)],.013,"trim")


def ka52():
    m = airframe("Ka52",dict(hull="827957",panel="8b815f",armor="716b4d",radome="54636b",
        belly="58656a",store="484939",rack="495958",tyre="1d1f20"),
        dict(hull="958c68",panel="968d69",armor="888061"),
        ("535944","393f36","697056"),(.596,1.681,2.392,2))
    spine = fuselage(m)
    cockpit(m)
    for s,side in zip(SIDES,"LR"):
        engines(m,s)
        wings(m,s)
        stores(m,s,side)
    tail(m,spine)
    undercarriage(m)
    gun(m)
    rotors(m)
    for tag,part in m.parts.items():
        if tag in ("NoseWheel","Wheel00","Wheel10"):
            wheel = {"rubber":"tyre","trim":"seal"}
            part.finishes = [wheel.get(k,k) for k in part.finishes]
        assert not set(part.finishes)-m.paint.keys(),part.name
    assert abs(max(v.y for v in m.parts["RotorUpper"].verts)-HEIGHT)<.001
    assert abs((max(v.z for v in m.body.verts)-min(v.z for v in m.body.verts))-LENGTH)<.001
    assert abs(min(v.z for v in m.parts["Emitter"].verts)-TIP.z)<.001
    m.hit("Hull",(0,1.472,-1.493),(1.691,1.739,9.344))
    m.hit("Engine",(0,2.183,-1.336),(2.576,.916,3.051))
    m.hit("Turret",RING,(.382,.45,1.158))
    breach(m,(1.041,2.577,-.921),.276)
    debris(m,1.989,4.173)
    return m


def master():
    ka52().build(dust=.25,service=.82,wear=[((s*1.266,1.301,1.86),(3.57,2.168,7.52)) for s in SIDES],
                 exhaust=((0,.114,2.271),(.466,1.551,2.039)))
