"""Mil Mi-8AMTSh. Unarmed transport, paired side doors and aft ramp, +Y up, -Z forward.

Mi-8AMT handbook, book 1, section 006 pp 1–2: dolphin nose,
rotors, tail direction, gear, clearance and cabin. Exporter: paired doors and ramp.
https://helisystems.ru/wp-content/uploads/2022/02/RTE-Mi-8AMT-kniga-1.pdf#page=47
https://roe.ru/pdfs/pdf_4681.pdf
Crew of three and 24-place layout per Mi-17 (p.7), below civil AMT maximum (p.8).
https://www.caa.gov.cz/wp-content/uploads/2024/03/ZSLZ-Mi-8_Vydani-6.pdf#page=7
Mil family proxies: hinges and rotor speeds, TV3-117VM wide chord tail:
https://web.archive.org/web/2020id_/http://svvaul.ru/nashi-resursy/knigi-onlajn/konstruktsiya/planer/612-nesushchij-i-rulevoj-vinty
https://ntrs.nasa.gov/api/citations/20100012762/downloads/20100012762.pdf#page=15
https://dspace-erf.nlr.nl/server/api/core/bitstreams/36a067c3-50db-4a8f-a13f-618d40631076/content#page=1
Stations, glass profiles, livery, fittings, rope brackets and seating arrangement
are estimates based on the following photographs and the above dimensions:
https://war-russia.info/images/29/mi-8amtsch.png
https://russianplanes.net/images/to319000/318771.jpg
https://img.onespotter.com/v/ZBzzqZ/VZkzNY/1028mGjYNdxB14rpxen.jpg
"""
from math import atan2, cos, pi, radians, sin, tan

from armour import SIDES, Plate, Vector, breach, circle, debris, rotation
from apache import airman, foil, seam, shell
from blackhawk import panel, pane
from ruair import air_force, airframe, landing, number, on_skin, rotor, star

NOSE,END = -18.99/2,18.99/2
RADIUS = 21.30/2
TAIL_RADIUS = 3.908/2
MAIN = Vector((0,4.49,-3.55))
TAIL = Vector((-.608,5.521-TAIL_RADIUS,MAIN.z+25.352-RADIUS-TAIL_RADIUS))
HINGE = .22
TRACK,BASE = 4.51,4.281
MAIN_WHEEL = -2.667
NOSE_WHEEL = MAIN_WHEEL-BASE
# Parked profile estimated from the two side photographs using the known tyres.
KEEL,FLOOR = .67,.97
BEAM = FLOOR+1.55
WIDTH,DEPTH = 2.34,5.34
DOOR,OPENING = -5.62,1.26
SLIDE = OPENING+.095
FRONT = DOOR-OPENING/2
REAR = FRONT+DEPTH
CEILING = FLOOR+1.80
WALL = 1.26
FORE = KEEL+(.94-KEEL)*(MAIN_WHEEL-FRONT)/BASE


def cockpit(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    # Use the actual curved cheek panels for the two chin lights. The shell and
    # glazing share a rim, as on the Black Hawk, with no opaque panel behind it.
    skin = Plate("Chin",(0,0,0),None)
    tiles = {(j,i):"belly" for j in range(9) for i in range(2,10)}
    for j in (4,5):
        for i in range(-1,4):
            tiles[j,i%24] = tiles[j,11-i] = "glass"
    rings = shell(skin,[(NOSE,0,.101,1.423,1.501),(-9.456,0,.296,1.352,1.578),
         (-9.321,0,.572,1.248,1.694),(-9.129,0,.761,1.186,1.775),
         (-8.931,0,.914,1.12,1.833),(-8.667,0,1.007,1.068,1.834),
         (-8.36,0,1.123,1.031,1.801),(-7.882,0,1.219,.99,1.758),
         (-7.06,0,1.284,.947,1.695),(FRONT,0,1.263,FORE,1.718)],"hull",.742,tiles)
    for axis,s in ((0,1),(12,-1)):
        for k in range(-1,5):
            rings[4][(axis+s*k)%24].z += .084*((k-1.5)/2.5)**4
            rings[6][(axis+s*k)%24].z -= .059*((k-1.5)/2.5)**4
        rim = [rings[j][(axis+s*k)%24] for j,k in (
            *((4,k) for k in range(-1,5)),(5,4),*((6,k) for k in range(4,-2,-1)),(5,-1),(4,-1))]
        p.tube(rim,.022,"panel",9)
        d.tube([v+(v-Vector((0,1.46,-8.16))).normalized()*.022 for v in rim],.009,"seal",7)
    for part in (p,g):
        remap = {}
        for i,(ids,tile) in enumerate(zip(skin.faces,skin.finishes)):
            if (tile=="glass")!=(part is g):
                continue
            for j in ids:
                if j not in remap:
                    remap[j] = len(part.verts)
                    part.verts.append(skin.verts[j])
            if 0<i<len(skin.faces)-1:
                part.smooth.append(len(part.faces))
            part.face(tuple(remap[j] for j in ids),tile)
    for i in (3,7,8):
        seam(d,rings[i],.006)
    roof = shell(p,[(-8.482,0,.332,2.487,2.598),(-8.356,0,.662,2.494,2.698),
        (-8.031,0,.934,2.477,2.827),(-7.675,0,1.106,2.494,2.905),
        (-7.096,0,1.208,2.479,2.991),(FRONT+.021,0,1.236,2.463,3.019)],"hull",.716)
    for i in (2,4):
        seam(d,roof[i])
    pane(p,g,[(-.239,1.833,-8.94),(.239,1.833,-8.94),
              (.209,2.531,-8.456),(-.209,2.531,-8.456)],(0,.65,-1))
    for s,role in zip(SIDES,("Pilot","Copilot")):
        def at(x,y,z):
            return Vector((x*s,y,z))

        airman(m,role,at(.555,FLOOR+.464,-7.361))
        a,b = at(.239,1.833,-8.94),at(.86,1.711,-8.52)
        c,e = at(.786,2.507,-8.091),at(.209,2.531,-8.456)
        u,v = at(1.151,1.593,-7.942),at(1.043,2.477,-7.675)
        w,k = at(1.222,1.555,-7.091),at(1.137,2.477,-7.09)
        pane(p,g,[a,b,c,e],(s*.46,.494,-.884))
        pane(p,g,[b,u,v,c],(s,.238,-.545))
        pane(p,g,[u,w,k,v],(s,.096,-.04))
        panel(p,[e,c,v,at(1.014,2.639,-7.793),at(.646,2.621,-8.341)],(s*.29,1,-.5),"panel")
        panel(p,[v,k,at(1.163,2.613,-7.054),at(1.05,2.625,-7.747)],(s,.688,0))
        panel(p,[k,w,at(1.256,1.255,FRONT),at(1.254,2.531,FRONT),at(1.182,2.731,-6.718)],(s,.073,0))
        panel(p,[a,b,u,at(1.107,1.483,-8.062),at(.893,1.641,-8.571),
                 at(.47,1.77,-8.944)],(.606*s,.773,-.561),"armor")
        panel(p,[u,w,at(1.245,1.255,-7.118),at(1.177,1.214,-7.941)],(s,.026,0))
        d.tube([a.lerp(b,.63)+at(0,.011,-.036),a.lerp(b,.784)+at(0,.012,-.051),
                b.lerp(c,.472)+at(-.071,0,-.084)],.011,"alloy")
        d.bar(b.lerp(c,.141)+at(-.051,0,-.087),b.lerp(c,.794)+at(-.132,0,-.117),
              .019,.022,"seal")
        d.bar(u,w,.059,.052,"panel",.009)
        # Mirrors, antenna probes, cockpit steps and the two upper window rails.
        d.tube([at(1.044,1.542,-8.343),at(1.196,1.597,-8.567),at(1.192,1.926,-8.547)],.011,"alloy")
        d.pipe(at(1.195,1.915,-8.591),at(1.189,1.915,-8.536),.091,"panel",cap="silver",n=18)
        d.pipe(at(.593,1.278,-9.064),at(.938,.988,-9.254),.023,"panel",n=12)
        d.pipe(at(.937,.99,-9.241),at(.937,.99,-9.417),.015,"steel",tip=.008)
        d.tube([at(1.058,1.159,-7.897),at(1.289,1.069,-7.899),
                at(1.305,1.059,-7.527),at(1.103,1.135,-7.521)],.02,"alloy")
        d.tube([at(1.105,2.508,-7.749),at(1.209,2.545,-7.004),at(1.24,2.53,-6.463)],.018,"trim")
        d.ring(at(1.224,1.84,-7.192),.067,.008,"red",rotation(z=90),16)
        d.rounded(at(1.235,1.257,-7.437),(.032,.183,.302),"armor",.012)
        for i in range(4):
            d.block(at(1.253,1.206+i*.029,-7.434),(.008,.011,.216-.023*(i%2)),"amber")
        d.pipe(at(.431,1.172,-8.747),at(.431,1.038,-8.766),.115,"belly",cap="lamp",n=16)
    seat = m.parts.pop("SeatGunner")
    seat.name = m.name+"_SeatCopilot"
    m.parts["SeatCopilot"] = seat
    # The flight engineer sits centrally, behind the two pilots.
    at = Vector((0,FLOOR+.444,-6.669))
    m.joint("SeatChiefL",at)
    d.rounded(at-Vector((0,.049,0)),(.443,.112,.413),"trim",.031)
    d.rounded(at+Vector((0,.289,.196)),(.429,.69,.084),"seal",.023)
    for suffix in ("_Detail","Head_Detail"):
        src = m.parts["Pilot"+suffix]
        delta = at-m.parts["Pilot_Detail"].pivot
        crew = m.joint("ChiefL"+suffix,src.pivot+delta)
        crew.verts = [Vector(v)+delta for v in src.verts]
        crew.faces,crew.finishes,crew.smooth,crew.uvs = src.faces,src.finishes,src.smooth,src.uvs
    d.rounded((0,1.713,-7.792),(.27,.564,.698),"trim",.031,rotation(x=-14))
    for s in SIDES:
        for j in range(5):
            d.stud((s*.072,1.913+j*.029,-7.459),(0,.5,1),.016,"steel")


def porthole(p,g,s,x,y,z,height,depth,radius):
    """Skin and reveal around an actual round opening, with independently tinted glass."""
    def point(a,b,t):
        return Vector((s*(x+t),y+a,z+s*b))
    # Include each rectangular corner explicitly so the adjoining sheets meet.
    corner = atan2(depth,height)
    rim = sorted(circle(32)+[(cos(a),sin(a)) for a in (corner,pi-corner,pi+corner,-corner)],
                 key=lambda q:atan2(q[1],q[0]))
    inner = 2*len(rim)
    k = len(p.verts)
    for t in (0,-.054):
        for a,b in rim:
            r = .5/max(abs(a)/height,abs(b)/depth)
            p.verts.extend((point(r*a,r*b,t),point(radius*a,radius*b,t)))
    for i in range(len(rim)):
        a,b = k+2*i,k+2*((i+1)%len(rim))
        u,v = a+inner,b+inner
        p.face((a,b,b+1,a+1),"hull")
        p.face((u+1,v+1,v,u),"panel")
        p.face((a+1,b+1,v+1,u+1),"seal")
        p.face((u,v,b,a),"armor")
    p.ring(point(0,0,.008),radius,.02,"seal",rotation(z=90),32)
    p.ring(point(0,0,.001),radius+.028,.01,"panel",rotation(z=90),32)
    g.pipe(point(0,0,-.021),point(0,0,-.012),radius-.006,"glass",n=32)


def cabin(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    shell(p,[(FRONT,0,WALL,FORE,FLOOR),(MAIN_WHEEL,0,WALL,KEEL,FLOOR),
             (REAR,0,WALL,KEEL,FLOOR)],"belly",.493)
    p.rounded((0,FLOOR-.029,(FRONT+REAR)/2),(WIDTH,.058,DEPTH),"trim",.014)
    shell(p,[(FRONT,0,WALL,BEAM,CEILING+.255),(REAR,0,WALL,BEAM,CEILING+.354)],"panel",.535)
    d.rounded((0,CEILING-.022,(FRONT+REAR)/2),(WIDTH,.042,DEPTH),"armor",.013)
    bottom,top = FLOOR+.574,BEAM-.264
    centre = (top+bottom)/2
    back = FRONT+OPENING
    pitch = (REAR-back)/4
    for s,side in zip(SIDES,"LR"):
        x = WALL*s
        # Bridge the radiused roof and keel into the vertical sheets behind the slide rails.
        p.rounded((x-s*.08,BEAM+.061,(FRONT+REAR)*.5),(.172,.147,DEPTH+.023),"panel",.034)
        p.rounded((x-s*.085,FLOOR-.057,(FRONT+REAR)*.5),(.168,.132,DEPTH+.022),"belly",.033)
        for y,h in (((bottom+FLOOR)/2,bottom-FLOOR),((top+BEAM)/2,BEAM-top)):
            p.rounded((x-s*.027,y,(REAR+back)/2),(.078,h+.016,REAR-back+.02),"hull",.008)
        for i in range(4):
            z = back+pitch*(i+.5)
            porthole(p,g,s,WALL,centre,z,top-bottom,pitch,.214)
            d.tube([(x+s*.014,FLOOR+.025,z+pitch*.5),(x+s*.014,BEAM,z+pitch*.5)],.006,"join")
            for j in range(9):
                d.stud((x+s*.018,FLOOR+.166+j*.149,z+pitch*.5-.026),(s,0,0),.007,"steel")
            d.pipe((s*1.186,FLOOR,z+pitch*.5),(s*1.186,CEILING,z+pitch*.5),.026,"panel")
        for z in (FRONT-.026,back+.033):
            p.rounded((x-s*.044,(FLOOR+BEAM)/2,z),(.116,BEAM-FLOOR,.071),"armor",.016)
        home = Vector((x+s*.079,centre,DOOR))
        q = m.joint("Slider"+side,home)
        window = m.joint("Slider"+side+"_Glass",home)
        m.joint("Slider"+side+"End",home+Vector((s*.044,0,SLIDE)))
        m.joint("Door"+side,(x,FLOOR,DOOR))
        porthole(q,window,s,abs(home.x),centre,DOOR,top-bottom,OPENING+.062,.219)
        for y,h in (((bottom+FLOOR)/2,bottom-FLOOR),((top+BEAM)/2,BEAM-top)):
            q.rounded((home.x-s*.024,y,DOOR),(.068,h+.012,OPENING+.062),"panel",.012)
        for y in (FLOOR,BEAM):
            p.bar((x+s*.043,y,FRONT-.113),(x+s*.043,y,back+OPENING+.209),.081,.062,"armor",.012)
            d.pipe((x+s*.076,y,FRONT-.055),(x+s*.076,y,back+OPENING+.147),.017,"alloy")
        for z in (FRONT+.032,back-.032):
            q.bar((home.x,FLOOR,z),(home.x,BEAM,z),.056,.049,"hull",.007)
            for y in (FLOOR+.08,BEAM-.075):
                q.rounded((home.x,y,z),(.079,.103,.091),"trim",.009)
        q.tube([(home.x,bottom,FRONT+.126),(home.x+s*.047,bottom+.022,FRONT+.156),
                (home.x+s*.047,bottom+.022,FRONT+.341),(home.x,bottom,FRONT+.368)],.013,"alloy")
        q.tube([(home.x+s*.013,FLOOR+.189,back-.223),(home.x+s*.013,FLOOR+.429,back-.223),
                (home.x+s*.013,FLOOR+.429,back-.104)],.009,"amber")
        rope = (s*1.72,BEAM,DOOR)
        m.joint("Rope"+side,rope)
        p.bar((s*.917,BEAM+.058,DOOR),(s*1.769,BEAM+.058,DOOR),.104,.109,"panel",.014)
        d.bar((s*1.031,BEAM+.327,DOOR+.077),(s*1.623,BEAM+.076,DOOR),.068,.061,"steel",.006)
        d.ring(rope,.049,.013,"steel",rotation(x=90),18)
        step = FLOOR-.354
        d.tube([(x,FLOOR-.038,FRONT+.142),(x+s*.198,step,FRONT+.227),
                (x+s*.198,step,back-.227),(x,FLOOR-.038,back-.142)],.024,"alloy",8)
        for z in (FRONT+.27,back-.27):
            d.pipe((x,FLOOR-.032,z),(x+s*.201,step-.009,z),.017,"steel")
        m.drains.append((x,FLOOR+.626,back+.237,.394))
    # Six ranks aft of the two doors leave the transverse entrance clear.
    for i in range(24):
        x = WIDTH*((i%4)-1.5)/4
        z = back+(i//4+.5)*(REAR-back)/6
        m.joint(f"SeatPassenger{i}",(x,FLOOR+.381,z))
        d.rounded((x,FLOOR+.337,z),(.471,.088,.414),"web",.025)
        d.rounded((x,FLOOR+.678,z+.19),(.443,.622,.059),"flight",.025,rotation(x=5))
        for s in SIDES:
            d.pipe((x+s*.174,FLOOR,z+.126),(x+s*.174,FLOOR+.386,z+.129),.014,"alloy")
            d.bar((x+s*.153,FLOOR+.946,z+.176),(x+s*.031,FLOOR+.397,z+.134),.031,.013,"scarf")


def powerplant(m):
    p,d = m.body,m.parts["Detail"]
    cowling = shell(p,[(-6.947,0,.461,2.773,3.36),(-6.477,0,.793,2.746,3.651),
        (-5.859,0,.925,2.709,3.747),(-5.209,0,.984,2.652,3.773),
        (-4.561,0,1.018,2.721,3.82),(-3.99,0,1.04,2.736,3.974),
        (-3.48,0,1.026,2.75,3.977),(-2.815,0,1.019,2.8,3.818),
        (-2.094,0,.953,2.807,3.554),(-1.251,0,.778,2.768,3.294),
        (-.607,0,.623,2.633,3.117)],"panel",.63)
    for i in (1,3,4,5,7,8,9):
        seam(d,cowling[i],.008)
    # Raised transmission cooling fan behind and above the paired dust separators.
    shell(p,[(-5.831,0,.294,3.27,3.829),(-5.729,0,.372,3.249,3.946),
             (-5.079,0,.391,3.34,4.027),(-3.879,0,.428,3.477,3.986)],"hull",.906)
    fan = 3.631
    p.pipe((0,fan,-5.754),(0,fan,-5.859),.283,"armor",cap="night",n=28)
    p.ring((0,fan,-5.86),.282,.034,"panel",rotation(x=90),28)
    d.pipe((0,fan,-5.862),(0,fan,-5.894),.116,"alloy",cap="hub",n=20)
    for a,b in circle(20):
        d.bar((a*.099,fan+b*.099,-5.879),(a*.273,fan+b*.273,-5.866),.015,.021,"steel")
    for s in SIDES:
        x,y = s*.442,3.238
        p.lathe((x,y,-5.312),(x,y,-6.964),[(0,.365),(.523,.43),
                (.901,.431),(.96,.403),(1,.371),(.998,.334),(.942,.314)],"hull",32,top="trim")
        p.bulb((x,y+.042,-7.016),(.331,.319,.216),"armor",28,14)
        d.ring((x,y,-6.901),.39,.012,"alloy",rotation(x=90),32)
        d.pipe((x,y+.057,-7.219),(x,y+.057,-7.242),.016,"steel",cap="trim")
        d.pipe((x+s*.251,y-.128,-7.063),(x+s*.401,y-.232,-7.028),.023,"panel")
        for z in (-6.551,-6.083,-5.571):
            d.ring((x,y,z),.428,.007,"join",rotation(x=90),28)
        # Recess the exhaust cone inside the flared oval heat shield.
        first,last = Vector((s*.757,3.269,-4.59)),Vector((s*1.349,3.335,-4.319))
        p.lathe(first,last,[(0,.319),(.184,.392),(.604,.416),(.711,.406),(.759,.375),
               (.956,.366),(1,.344),(.952,.321),(.743,.294)],"alloy",32,top="night",
               side={(j,i):"soot" if j==7 else "panel" for j in (0,1,2,3,7) for i in range(32)})
        for j in range(8):
            z = -2.984+j*.072
            y = 3.364-(z+2.984)*.225
            x = s*(1.015-.006*j)
            d.bar((x,y-.122,z),(x-s*.052,y+.144,z+.063),.031,.047,"trim",.006)
        for i in (4,5,7,8):
            for j in (-2,-1,0,1,2):
                d.stud(cowling[i][j if s>0 else 12-j],(s,0,0),.011,"alloy")
        d.tube([(s*.677,3.827,-3.743),(s*.673,3.904,-3.702),
                (s*.657,3.871,-3.424),(s*.648,3.791,-3.377)],.017,"alloy")
        m.drains.append((s*1.009,3.288,-3.018,.554))
    # Cabin heater sits outboard of the starboard roof, clear of the top slide rail.
    x,y = 1.258,BEAM+.394
    p.lathe((x,y,-4.729),(x,y,-6.729),[(0,.113),(.053,.202),(.117,.231),(.777,.231),
            (.917,.19),(.984,.137),(1,.118),(1,.089),(.954,.083)],"hull",28,top="night",
            side={(7,i):"seal" for i in range(28)})
    for z in (-6.164,-5.143):
        p.bar((1.048,y-.053,z),(x,y,z),.198,.174,"panel",.027)
        d.ring((x,y,z),.231,.012,"armor",rotation(x=90),28)
    d.pipe((x+.117,y-.095,-6.096),(x+.237,y-.271,-6.096),.068,"alloy",cap="soot",n=16)
    p.lathe((0,3.199,-1.584),(0,3.664,-1.535),[(0,.216),(.29,.199),
            (.435,.147),(.92,.138),(1,.123),(.947,.11)],"steel",22,top="soot")
    p.pipe((0,3.835,MAIN.z),(0,4.386,MAIN.z),.153,"alloy",n=24)
    for z,y in ((-5.798,2.921),(-2.784,3.072),(-1.764,3.094)):
        for s in SIDES:
            d.pipe((s*1.099,y-.128,z),(s*1.252,y-.073,z),.047,"trim",
                   cap="red" if s<0 else "nav",n=16)


def undercarriage(m):
    p,d = m.body,m.parts["Detail"]
    landing(m,TRACK,NOSE_WHEEL,MAIN_WHEEL,(.595/2,.185),(.865/2,.28))
    p.lathe((0,.79,NOSE_WHEEL-.144),(0,1.018,NOSE_WHEEL-.193),
            [(0,.087),(.32,.103),(.68,.104),(.79,.167),(1,.173)],"belly",20)
    for s in SIDES:
        d.pipe((s*.048,.675,NOSE_WHEEL-.118),(s*.237,FORE+.047,NOSE_WHEEL+.531),.024,"alloy")
        axle = Vector((s*(TRACK/2-.145),.4325,MAIN_WHEEL))
        p.pipe((s*TRACK/2,.4325,MAIN_WHEEL),axle,.114,"alloy",n=14)
        # Long main oleo, forward and rear braces meet on the inboard axle face.
        upper = Vector((s*1.181,BEAM+.327,MAIN_WHEEL-.058))
        p.lathe(axle,upper,[(0,.098),(.091,.083),(.206,.067),(.742,.069),(.904,.068),(1,.092)],
                "armor",16)
        p.pipe(axle.lerp(upper,.183),axle.lerp(upper,.388),.073,"silver",n=16)
        for t in (.129,.397,.682,.741):
            d.pipe(axle.lerp(upper,t),axle.lerp(upper,t+.029),.09,"alloy",n=16)
        for z in (MAIN_WHEEL-1.497,MAIN_WHEEL+1.537):
            y = KEEL+(FORE-KEEL)*max(0,MAIN_WHEEL-z)/(MAIN_WHEEL-FRONT)
            p.pipe((s*.938,y+.043,z),axle,.047,"belly",n=12)
            d.pipe((s*1.118,y+.068,z),(s*.659,y+.083,z),.053,"trim")
        d.tube([axle,axle.lerp(upper,.226)+Vector((0,0,.199)),
                axle.lerp(upper,.413)],.032,"alloy",8)
        d.tube([axle,axle.lerp(upper,.3)+Vector((s*.077,0,-.098)),
                axle.lerp(upper,.48)+Vector((s*.073,0,-.086)),upper],.013,"seal")
        # Start the external tanks aft of the fully open sliding doors.
        x,y = s*1.313,FLOOR+.183
        start = DOOR+SLIDE+OPENING/2+.092
        p.lathe((x,y,start),(x,y,-1.158),[(0,.056),(.021,.16),(.063,.268),
            (.113,.307),(.18,.321),(.791,.321),(.896,.298),(.955,.226),(1,.061)],"hull",32,
            side={(j,k):"belly" for j in range(8) for k in range(3,13)})
        for z in (-3.078,-2.731,-2.274,-1.901,-1.729):
            p.pipe((x,y,z-.024),(x,y,z+.024),.329,"armor",n=28)
            d.ring((x,y,z),.329,.012,"alloy",rotation(x=90),28)
            d.rounded((x+s*.28,y+.186,z),(.047,.076,.098),"steel",.013)
        d.pipe((x+s*.136,y+.26,-2.985),(x+s*.136,y+.326,-2.985),.063,"alloy",cap="trim",n=18)
        # The powerplant and boom carry no launchers in the lift configuration.
        d.bar((s*.872,FORE+.05,-6.112),(s*.866,FORE-.263,-6.025),.058,.127,"belly",.011)
        for z in (-3.532,-2.283):
            d.pipe((s*.361,.752,z),(s*.361,.624,z),.109,"belly",cap="trim",n=16)
    p.pipe((0,.812,-4.446),(0,.724,-4.446),.199,"alloy",cap="trim",n=20)
    d.ring((0,.673,-4.446),.074,.018,"steel",rotation(x=90),16)


def tail(m):
    p,d = m.body,m.parts["Detail"]
    ramp = shell(p,[(REAR-.008,0,WALL,KEEL,CEILING+.347),(-.484,0,1.219,.794,3.11),
        (.083,0,1.156,1.139,3.084),(.887,0,1.048,1.61,3.036),
        (1.414,0,.898,1.898,2.98),(1.745,0,.683,2.196,2.927),
        (1.988,0,.528,2.353,2.867)],"hull",.559,
        {(j,i):"belly" for j in range(6) for i in range(2,10)})
    for i in (0,1,4):
        seam(d,ramp[i],.009)
    # Continuous ramp edges and transverse hinge at cabin floor height.
    p.pipe((-1.106,FLOOR,REAR),(1.106,FLOOR,REAR),.042,"alloy",n=16)
    for k in range(3,10):
        d.tube([ring[k]-Vector((0,.009,0)) for ring in ramp[1:6]],.018,"belly",7)
    for i in (1,3,4):
        d.tube([v-Vector((0,.017,0)) for v in ramp[i][3:10]],.015,"alloy",7)
        for k in (4,5,7,8):
            d.stud(ramp[i][k]-Vector((0,.028,0)),(0,-1,.65),.017,"steel")
    for s in SIDES:
        star(d,on_skin(ramp,s,2.064,-.233),.366)
        d.tube([ring[3 if s>0 else 9] for ring in ramp[:6]],.014,"seal",7)
        for i in range(1,5):
            pt = ramp[i][3 if s>0 else 9]
            d.rounded(pt,(.086,.046,.153),"alloy",.011,rotation(x=-31))
        p.rounded((s*1.173,BEAM-.104,-1.517),(.253,.261,.602),"armor",.027)
        for j in range(4):
            for k in range(10):
                d.pipe((s*1.291,BEAM-.181+j*.049,-1.758+k*.053),
                       (s*1.311,BEAM-.181+j*.049,-1.758+k*.053),.018,"alloy",cap="trim",n=8)
    boom = shell(p,[(-.612,0,.616,1.986,3.113),(.371,0,.592,2.011,3.097),
        (1.223,0,.537,2.032,3.041),(2.574,0,.472,2.053,2.971),
        (4.043,0,.392,2.101,2.873),(5.876,0,.327,2.141,2.779),
        (7.502,0,.267,2.159,2.691),(8.224,0,.244,2.181,2.671)],"panel",.951,
        {(j,i):"belly" for j in range(7) for i in range(3,9)})
    for ring in boom[1:]:
        seam(d,ring,.008)
    d.tube([ring[18]+Vector((0,.016,0)) for ring in boom],.047,"hull",10)
    for z,y in ((.327,3.089),(1.672,3.028),(3.337,2.933),(4.768,2.841),(5.857,2.786)):
        d.bar((0,y,z),(0,y+.288,z+.081),.047,.136,"panel",.012)
    for s in SIDES:
        number(d,on_skin(boom,s,2.536,2.349),"08",.426)
        air_force(d,on_skin(boom,s,2.491,3.984),.208)
        foil(p,[(.199,2.338,5.882,6.789,.112),(.651,2.328,5.928,6.771,.104),
                (1.623,2.307,6.041,6.706,.054)],s,"hull")
        d.pipe((s*1.559,2.323,6.103),(s*1.637,2.32,6.103),.031,"armor",
               cap="red" if s<0 else "nav")
        d.pipe((s*.228,2.271,6.619),(s*.015,1.189,7.523),.024,"alloy")
        d.pipe((s*.115,2.214,7.739),(s*.015,1.189,7.523),.028,"alloy")
    d.tube([(0,1.217,7.422),(0,1.177,7.536),(0,1.202,7.702)],.027,"trim")
    p.hull([(2.173,.412,.547,.123,0,8.097),(2.411,.487,.819,.172,0,8.177),
            (2.633,.458,1.026,.146,0,8.319),(3.419,.316,.605,.123,0,9.069),
            (3.657,.319,.388,.116,0,END-.194),(3.718,.21,.277,.084,0,9.309)],"hull")
    for s in SIDES:
        d.tube([(s*.239,2.393,8.45),(s*.211,2.776,8.754),(s*.166,3.5,9.365)],.009,"join")
    d.pipe((0,2.964,2.94),(0,3.059,2.94),.066,"seal",cap="red",n=18)
    m.joint("TailLight",(0,3.059,2.94))


def rotors(m):
    # Match the live horizontal rotor plane. Droop is the 4-degree lower stop
    # applied about the flapping pins, with an additional flex bias along the span.
    sag = (RADIUS-HINGE)*tan(radians(4))
    rotor(m,MAIN,5,RADIUS,.52,HINGE,.91,1.30,sag,5.0,54,True)
    hub,d = m.parts["Rotor"],m.parts["Rotor_Detail"]
    hub.lathe(MAIN+Vector((0,.086,0)),(0,4.756,MAIN.z),[(0,.107),(.246,.134),
              (.663,.133),(.765,.124),(.919,.088),(1,.022)],"panel",24,top="alloy")
    for a,b in circle(5,pi/10):
        d.tube([MAIN+Vector((a*r,h,b*r)) for r,h in
               ((.091,.153),(.188,.132),(.349,.139),(.526,.094))],.014,"seal",7)
        d.pipe(MAIN+Vector((a*.222,-.212,b*.222)),MAIN+Vector((a*.18,-.547,b*.18)),.021,"silver")
    # Port-mounted puller. With a normal pointing to port, the forward blade moves up.
    m.joint("TailAxis",(-.31,TAIL.y,TAIL.z))
    m.body.lathe((.158,TAIL.y,TAIL.z),TAIL,[(0,.112),(.219,.169),(.647,.123),(.763,.082),
               (.849,.088),(1,.073)],"panel",22)
    t = m.joint("TailRotor",TAIL)
    t.pipe(TAIL+Vector((.076,0,0)),TAIL-Vector((.153,0,0)),.13,"alloy",cap="silver",n=20)
    for i in range(3):
        frame = rotation(x=i*120+22)

        def at(r,x=0,z=0):
            return TAIL+frame@Vector((x,r,z))

        t.pipe(at(.09),at(.361),.071,"alloy",cap="trim",n=14)
        t.pipe(at(.271,-.076),at(.271,.076),.031,"steel",n=12)
        t.bar(at(.24),at(.302,.032,-.166),.039,.043,"alloy",.007)
        t.pipe(at(.302,.032,-.166),at(.071,-.105,-.123),.016,"steel")
        t.hull([(.327,.067,.127,.024,0,0),(.431,.051,.267,.021,0,-.019),
            (.587,.043,.305,.018,0,-.026),(TAIL_RADIUS-.163,.035,.305,.013,0,-.026),
            (TAIL_RADIUS-.038,.031,.305,.011,0,-.026),(TAIL_RADIUS,.025,.282,.01,0,-.023)],
            "carbon","trim",rot=frame,origin=TAIL,side={(3,j):"white" for j in range(8)})


def mi8():
    m = airframe("Mi8",dict(hull="78795b",panel="828366",armor="666a4d",belly="607889",
        flight="40494a",canvas="373a39",carbon="424746",helmet="a0a69d",tyre="1d1f20"),
        dict(hull="89896b",panel="919075",armor="787b5b"),("404e36","576343","323e2c"),
        (.963,1.689,2.573,2))
    cockpit(m)
    cabin(m)
    powerplant(m)
    undercarriage(m)
    tail(m)
    rotors(m)
    for tag,part in m.parts.items():
        if tag in ("NoseWheel","Wheel00","Wheel10"):
            wheel = {"rubber":"tyre","trim":"seal"}
            part.finishes = [wheel.get(k,k) for k in part.finishes]
        assert not set(part.finishes)-m.paint.keys(),part.name
    assert abs(max(v.z for v in m.body.verts)-min(v.z for v in m.body.verts)-18.99)<.001
    assert abs(TAIL.z+TAIL_RADIUS-(MAIN.z-RADIUS)-25.352)<.001
    for side in "LR":
        rope = m.parts["Rope"+side].pivot
        sill = m.parts["Door"+side].pivot
        assert abs(rope.z-sill.z)<.001 and rope.y>sill.y and abs(rope.x)>abs(sill.x)
        assert m.parts["Slider"+side+"End"].pivot.z-m.parts["Slider"+side].pivot.z>OPENING
    roof = CEILING+.354
    m.hit("Hull",(0,(KEEL+roof)/2,-3.837),(2*WALL,roof-KEEL,9.956))
    m.hit("Engine",(0,3.324,-4.371),(2.104,1.147,4.812))
    breach(m,(.615,3.746,-4.704),.324)
    debris(m,2.036,5.437)
    return m


def master():
    mi8().build(dust=.26,service=.79,wear=[((s*1.094,-DOOR,FLOOR),(3.323,1.853,7.127)) for s in SIDES],
                exhaust=((0,3.585,3.226),(.561,1.031,1.713)))
