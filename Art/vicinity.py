"""Rebel FreeFieldBus, 30 ft Vicinity B30A diesel with a folding relay aerial.

BC Transit fleet sheet, pp. 1–3 and 5, and the on-street guide, table 2.1.
The drawing gives 9144 overall, 4862 wheelbase, 1905 / 1704 tracks, 2756 roof,
3000 with HVAC, 356 entrance height and 2500 width without mirrors, in mm.
Split the 2 mm discrepancy in the two overhang callouts between the ends.
https://www.bctransit.com/wp-content/uploads/69/249/30-Vicinity-Specifications.pdf#page=3
https://www.bctransit.com/wp-content/uploads/2024/10/BCT-Infrastructure-Design-Guide-2024.pdf#page=10

Fleet photos of the diesel 30, front elevation and driver's side
https://i.machinio.com/medium/9cex1m/915335691_3/ddf6/2016-grande-west-vicinity-25-passenger-diesel-kneeling-bus-with-wheelchair-ramp-serial-2g9b30aa5ga098048.jpg
https://i.machinio.com/medium/9cex1m/915335691_6/ddf6/2016-grande-west-vicinity-25-passenger-diesel-kneeling-bus-with-wheelchair-ramp-serial-2g9b30aa5ga098048.jpg
Passenger side and front step well, rear maintenance door and cooling grilles
https://www.repo.com/assets/photo/im/BhXjmIYJngjVdXGamPu9im__h600.jpg
https://www.repo.com/assets/photo/ZN/4iZ21F7KsuCcjWoD6eAJZN__h600.jpg
https://www.repo.com/assets/photo/sK/OXmd2MKDQRfQLO1jdOGtsK__h600.jpg
https://www.repo.com/assets/photo/Mb/354p7NkcceH9DUuc9JHTMb__h600.jpg

Window spacing, body curves, doors, equipment covers and vents are estimates.
The 18-seat conversion, radio operator and rooftop relay are for Holdfast.
The bus is repainted without the operator's livery, badges or route numbers.
"""
from math import cos, sin, pi

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from machines import studs


NOSE,TAIL = -4.572,4.572
AXLES = ((-2.426,.9525),(2.436,.852))
RADIUS = 22.5*.0254/2+.275*.70    # 275/70R22.5, paired at the rear
SILL,FLOOR,BELT,EAVES,ROOF = .23,.356,1.203,2.537,2.756
ENTRY = (-4.139,-3.176)
EXIT = (.646,1.671)
MAST = (0,2.875,3.126)


def panel(p,s,x0,x1,outline,tile):
    """Side outline along the bottom edge towards the rear, then the top."""
    p.sweep([[(x,y,z) for z,y in outline] for x in sorted((s*x0,s*x1))],tile)


def tyre(p,s,centre,rear):
    """One rolling joint carries both rear casings and their dished wheels."""
    x,y,z = centre
    axis = Vector((s,0,0))
    def at(offset,h=0,d=0):
        return Vector((x+s*offset,y+h,z+d))
    for offset in ((-.149,.149) if rear else (0,)):
        # Narrow longitudinal grooves, continuous shoulders and a shallow
        # sidewall mould line distinguish these road tyres from the trucks.
        profile = [(0,.31),(.008,.388),(.05,.439),(.134,.469),(.171,RADIUS)]
        for t in (.282,.5,.718):
            profile.extend(((t-.018,RADIUS),(t-.013,.466),(t+.013,.466),(t+.018,RADIUS)))
        profile.extend(((.829,RADIUS),(.866,.469),(.95,.439),(.992,.388),(1,.312),(.971,.287)))
        p.lathe(at(offset-.1375),at(offset+.1375),profile,"rubber",48)
        for r,t in ((.321,.137),(.381,.135),(.426,.125)):
            p.ring(at(offset+t),r,.004,"rubber",rotation(z=90),40)
        p.pipe(at(offset-.124),at(offset+.022),.301,"hub",cap="trim",n=36)
    rim = .149 if rear else 0
    p.lathe(at(rim-.073),at(rim+.15),[(0,.267),(.96,.293),(1,.299),(.986,.281),
            (.925,.276),(.774,.255),(.547 if rear else .857,.205),
            (.326 if rear else .871,.166),(.302 if rear else .933,.112)],"hub",40)
    for a,b in circle(10,pi/10):
        u = rim+(.055 if rear else .12)
        p.pipe(at(u-.027,.234*a,.234*b),at(u,.234*a,.234*b),.026,"alloy",cap="ink",n=10)
    depth = rim+(.003 if rear else .136)
    p.pipe(at(depth-.049),at(depth+.025),.113,"trim",tip=.091,cap="axle",n=20)
    p.pipe(at(depth+.02),at(depth+.048),.073,"steel",cap="grip",n=18)
    for a,b in circle(10):
        p.stud(at(depth-.009,.144*a,.144*b),axis,.018,"silver")
    for a,b in circle(8):
        p.stud(at(depth+.044,.06*a,.06*b),axis,.008,"alloy")


def running_gear(m):
    p,d = m.body,m.parts["Detail"]
    for i,(z,gauge) in enumerate(AXLES):
        p.pipe((-gauge,RADIUS,z),(gauge,RADIUS,z),.086,"axle",n=16)
        for s in SIDES:
            centre = (s*gauge,RADIUS,z)
            tyre(m.joint(f"Wheel{int(s>0)}{i}",centre),s,centre,i==1)
            d.pipe((s*.44,.474,z),(s*.672,.474,z),.151,"axle",n=16)
            d.pipe((s*.601,.44,z-.067),(s*.477,.884,z-.225),.038,"steel")
            d.pipe((s*.544,.682,z-.156),(s*.439,.97,z-.256),.052,"trim")
            for t in SIDES:
                d.lathe((s*.448,.462,z+.222*t),(s*.448,.798,z+.222*t),
                        [(0,.106),(.11,.124),(.34,.129),(.496,.112),
                         (.664,.129),(.919,.116),(1,.11)],"rubber",16)
    d.bulb((0,RADIUS,AXLES[1][0]),(.247,.212,.231),"axle",18,9)
    d.pipe((0,.477,2.52),(0,.663,3.747),.064,"steel",n=12)
    for s,tag in zip(SIDES,"LR"):
        p.block((s*.381,.273,.115),(.125,.093,8.162),"axle",.014)
        m.hit("Track"+tag,(s*.968,RADIUS,.005),(.36,RADIUS*2,4.862+2*RADIUS))
    m.hit("Hull",(0,1.502,-.429),(2.471,2.438,8.004))
    m.hit("Engine",(0,1.013,3.895),(2.359,1.468,1.296))


def wheel_well(m,s,z):
    p,d = m.body,m.parts["Detail"]
    # Follow the full arc with actual thickness through the outer skin.
    # The upper radius clears suspension travel. There is no wall across
    # the wheel opening, or through the passenger compartment above it.
    def arch(r):
        return [(z-r,SILL)]+[(z-r*cos(pi*j/20),RADIUS+r*sin(pi*j/20))
                             for j in range(21)]+[(z+r,SILL)]
    inner,outer = arch(.646),arch(.675)
    # End the cap at the spring line. The straight ends below it belong to
    # the lip alone. Doubling back over them closes the opening on triangulation.
    panel(p,s,1.185,1.245,outer[1:-1]+[(z+.675,BELT),(z-.675,BELT)],"hull")
    panel(p,s,1.169,1.25,inner+outer[::-1],"trim")
    # Wheel box inside, matte black liners and a single moulded lip.
    panel(p,s,.487,1.187,inner[1:-1]+[(z+.646,1.15),(z-.646,1.15)],"liner")
    p.block((s*.479,.741,z),(.031,.842,1.327),"liner",.012)
    d.tube([(s*1.246,y,q) for q,y in outer],.008,"panel")
    d.block((s*.898,.429,z+.653),(.583,.52,.025),"rubber",.007)
    for q in (z-.667,z+.666):
        d.stud((s*1.249,.357,q),(s,0,0),.011,"alloy")


def lower_body(m):
    p,d = m.body,m.parts["Detail"]
    p.block((0,FLOOR-.067,0),(.936,.134,8.657),"liner",.022)
    for lo,hi in ((-4.303,-3.084),(-1.772,1.774),(3.093,4.412)):
        p.block((0,FLOOR-.064,(lo+hi)/2),(2.427,.128,hi-lo),"liner",.019)
    p.rounded((0,.688,3.891),(2.364,.805,1.022),"axle",.025)
    p.rounded((0,1.379,4.098),(2.304,.573,.673),"liner",.021)
    for s in SIDES:
        for z,gauge in AXLES:
            wheel_well(m,s,z)
        panels = [(-1.751,-.55),(-.55,.552),(3.111,4.412)]
        if s<0:
            panels += [(-4.305,-3.101),(.552,1.761)]
        else:
            panels += [(-4.305,ENTRY[0]),(ENTRY[1],-3.101),(.552,EXIT[0]),(EXIT[1],1.761)]
        for lo,hi in panels:
            for bottom,top,tile in ((SILL,.738,"panel"),(.739,BELT,"hull")):
                p.rounded((s*1.21,(bottom+top)/2,(lo+hi)/2),(.07,top-bottom,hi-lo),
                          tile,.006)
            if hi-lo>.3:
                for z in (lo+.041,hi-.041):
                    d.stud((s*1.244,.286,z),(s,0,0),.009,"steel")
                    d.stud((s*1.244,.707,z),(s,0,0),.008,"hub")
        for z in (-3.119,.6,4.184):
            y = .987 if z<0 else .779
            d.rounded((s*1.247,y,z),(.021,.069,.151),"steel",.007)
            d.rounded((s*1.258,y,z),(.013,.046,.128),"amber" if z<4 else "red",.006)


def portals(m):
    """Double inward entry at the front. Mid doors open clear of the aisle."""
    p,d = m.body,m.parts["Detail"]
    for (lo,hi),prefix in ((ENTRY,"Door"),(EXIT,"SideDoor")):
        mid = (lo+hi)/2
        for z in (lo,hi):
            p.block((1.196,1.39,z),(.096,2.104,.041),"trim",.007)
            d.pipe((1.167,.389,z),(1.167,2.336,z),.015,"steel")
        p.rounded((1.193,2.464,mid),(.102,.156,hi-lo),"trim",.011)
        p.rounded((1.152,.282,mid),(.194,.134,hi-lo),"grip",.015)
        d.block((1.186,.353,mid),(.108,.009,hi-lo-.084),"alloy",.003)
        for x in (1.157,1.191,1.223):
            d.block((x,.36,mid),(.01,.006,hi-lo-.084),"grip",.002)
        for i,z in enumerate((lo+.034,hi-.034)):
            tag = "RL"[i] if prefix=="Door" else "LR"[i]
            leaf = m.joint(prefix+tag,(1.213,1.369,z))
            c = (mid+z)/2
            width = (hi-lo)/2-.04
            leaf.block((1.222,.419,c),(.05,.113,width),"trim",.008)
            leaf.block((1.222,2.335,c),(.05,.097,width),"trim",.008)
            for q in (c-width/2+.016,c+width/2-.016):
                leaf.rounded((1.222,1.378,q),(.05,1.873,.032),"ink",.006)
            leaf.block((1.222,1.38,c),(.011,1.834,width-.053),"glass",.004)
            for y in (.478,2.301):
                leaf.pipe((1.211,y-.061,z),(1.211,y+.061,z),.019,"alloy",n=12)
            hand = 1 if i==0 else -1
            leaf.tube([(1.207,.749,z+hand*.05),(1.143,.754,z+hand*.087),
                       (1.116,.814,z+hand*.095),(1.116,1.273,z+hand*.095),
                       (1.141,1.316,z+hand*.091),(1.211,1.335,z+hand*.05)],.014,"rail",8)
    # The front fold-over ramp is flush with the floor on this conversion.
    d.rounded((.727,.354,sum(ENTRY)/2),(.82,.019,.841),"alloy",.007)
    d.block((.727,.365,sum(ENTRY)/2),(.769,.008,.771),"grip",.006)
    d.pipe((1.131,.358,ENTRY[0]+.069),(1.131,.358,ENTRY[1]-.069),.014,"steel",n=12)


def nose(x,y):
    a = x/1.245
    return NOSE+.197*a*a+.046*a**8+.034*abs(y-.58)+.089*max(0,y-1.056)


def skin(p,half,levels,depth,tile,offset=0):
    """Concentric front skins follow the same rake, crown and corner radius."""
    xs = [i*half/16 for i in range(-16,17)]
    rings = []
    for y in levels:
        rings.append([(x,y,nose(x,y)+offset+d) for d,row in ((0,xs),(depth,reversed(xs))) for x in row])
    p.sweep(rings,tile)


def windscreen(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    skin(p,1.245,(SILL,.271,.52),.084,"panel")
    skin(p,1.245,(.519,.58,1.056,1.088),.082,"hull")
    skin(d,1.243,(.512,.526),.018,"weld",-.004)
    skin(p,1.245,(1.085,1.187),.036,"ink")
    skin(g,1.215,(1.182,2.256),.009,"glass",.007)
    skin(p,1.245,(2.25,2.609),.051,"ink")
    skin(d,.847,(2.309,2.536),.014,"matrix",-.01)
    skin(p,1.245,(2.606,2.687,2.71),.092,"hull")
    p.rounded((0,.499,-4.251),(2.21,.357,.33),"liner",.029)
    for s in SIDES:
        # A-pillars taper into the top corners of the split-height saloon.
        q = s*1.217
        p.bar((q,1.066,nose(q,1.066)+.026),(q,2.275,nose(q,2.275)+.026),.059,.063,"ink",.011)
        panel(p,s,1.201,1.245,[(nose(1.245,1.055),1.055),(-4.124,1.055),
              (-4.124,2.568),(nose(1.245,2.568),2.568)],"hull")
        # The two teardrop lamp recesses follow the curve at the outer corners.
        x = s*1.035
        gaze = rotation(y=-s*17)
        for h,r,tile in ((.667,.095,"lamp"),(.404,.064,"amber")):
            c = Vector((x,h,nose(x,h)))
            n = gaze @ Vector((0,0,-1))
            d.pipe(c-n*.021,c+n*.03,r+.018,"hub",cap="trim",n=24)
            d.pipe(c+n*.024,c+n*.034,r,"steel",cap=tile,n=24)
            d.ring(c+n*.031,r+.004,.007,"silver",rotation(x=90,y=-s*17),28)
        for i in range(3):
            h=.359+.039*i
            d.bar((s*(.829+.018*i),h,nose(.821,h)-.016),(s*.951,h,nose(.951,h)-.013),
                  .014,.014,"hub")
        for line in (((.701,.254),(.737,.491),(.773,.667),(.842,.748),(.958,.793),
                     (1.102,.863),(1.213,.928)),((.744,.526),(.921,.53),(1.097,.553),(1.196,.646))):
            d.tube([(s*u,h,nose(u,h)-.009) for u,h in line],.014,"hub",8)
        d.rounded((s*.378,.354,nose(.378,.354)-.004),(.081,.051,.014),"ink",.005)
        for x,h in ((1.068,2.641),(.182,2.651)):
            d.rounded((s*x,h,nose(x,h)-.006),(.126,.051,.027),"amber",.009,rotation(y=-s*15*x))
        # Low black arms and a shallow overlapping wipe on the curved glass.
        x = s*.855
        a = Vector((x,1.02,nose(x,1.02)-.031))
        b = Vector((s*.529,1.228,nose(.529,1.228)-.036))
        d.pipe(a+Vector((0,0,.048)),a,.027,"trim",cap="ink",n=12)
        for u in (-.014,.014):
            v=Vector((u,0,0))
            d.bar(a+v,b+v,.014,.014,"ink")
        d.tube([(s*u,h,nose(u,h)-.022) for u,h in
                ((.091,1.273),(.324,1.257),(.519,1.232),(.774,1.203),(.913,1.164))],.012,"rubber")
        # Long high curb mirror, short low mirror on the driver's side.
        h = 2.163 if s>0 else 1.471
        x = s*(1.473 if s>0 else 1.437)
        z = -4.286 if s>0 else -4.024
        y = 2.574 if s>0 else 1.204
        d.rounded((s*1.245,y,-4.176),(.061,.149,.143),"trim",.013)
        d.tube([(s*1.228,y,-4.176),(s*1.31,y,z),(x,y,z),(x,h,z)],.018,"trim",9)
        if s>0:
            d.bar((1.242,2.489,-4.169),(1.451,2.555,z),.026,.018,"ink")
        p.rounded((x,h,z),(.216,.389,.122),"trim",.028,rotation(y=-s*14))
        d.rounded((x-s*.015,h,z+.057),(.19,.349,.022),"optic",.009,rotation(y=-s*14))
        d.rounded((x+s*.094,h,z+.015),(.021,.116,.032),"amber",.009)
    d.rounded((0,2.65,nose(0,2.65)-.01),(.127,.049,.026),"amber",.008)


def saloon(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    for s in SIDES:
        # Front entry and rear exit each occupy a full bay on the right.
        runs = ((-4.138,-3.246,-2.678,-1.874,-.492,.318,1.572,2.356,3.924),) if s<0 else (
                (ENTRY[1],-1.765,-.369,EXIT[0]),(EXIT[1],2.996,3.924))
        for run in runs:
            for h in (BELT+.036,EAVES-.034):
                p.block((s*1.22,h,(run[0]+run[-1])/2),(.052,.073,run[-1]-run[0]),"ink",.008)
            for z in run:
                p.block((s*1.216,1.879,z),(.055,1.282,.039),"trim",.006)
            for lo,hi in zip(run,run[1:]):
                z = (lo+hi)/2
                top = 2.092 if s<0 and hi<-2.6 else EAVES-.067
                g.block((s*1.236,(top+BELT+.07)/2,z),(.009,top-BELT-.067,hi-lo-.028),"glass",.003)
                if top<2.1:
                    p.block((s*1.219,2.306,z),(.053,.43,hi-lo-.024),"ink",.007)
                if hi-lo>1.038:
                    d.block((s*1.233,2.249,z),(.02,.022,hi-lo-.019),"trim",.005)
                    for t in SIDES:
                        d.block((s*1.235,2.425,z+t*.31),(.021,.074,.042),"ink",.004)
        p.rounded((s*1.196,1.873,4.172),(.102,1.347,.512),"trim",.011)
        for j in range(24):
            d.block((s*1.247,1.258+j*.051,4.172),(.014,.019,.437),"ink",.004,rotation(z=s*17))
        for z in (-3.848,-.267,2.557,4.319):
            d.rounded((s*1.241,2.617,z),(.023,.037,.113),"amber" if z<4 else "red",.008)
        m.drains.extend([(s*1.216,BELT,z,.291) for z in (-2.681,-.493,2.347)])
    # Service panels ahead of the rear corners. The driver side is perforated
    # over most of its height. On the right there is a smaller louvre bank.
    d.rounded((-1.247,.705,3.78),(.014,.813,.963),"trim",.006)
    for j in range(29):
        z = 3.324+j*.0325
        d.block((-1.253,.705,z),(.013,.806,.011),"panel",.003)
    for j in range(21):
        d.block((-1.254,.327+j*.038,3.78),(.013,.01,.944),"armor",.003)
    d.block((-1.258,.702,3.78),(.016,.054,.966),"panel",.003)
    d.rounded((1.245,.922,3.832),(.016,.321,.931),"trim",.005)
    for j in range(7):
        d.block((1.251,.786+j*.045,3.832),(.022,.02,.913),"panel",.004,rotation(z=19))


def tail(m):
    p,d = m.body,m.parts["Detail"]
    p.rounded((0,1.404,4.432),(2.444,2.321,.174),"liner",.059)
    p.rounded((0,.441,4.471),(1.945,.421,.202),"panel",.038)
    p.rounded((0,1.207,4.523),(1.939,1.103,.083),"hull",.013)
    p.rounded((0,2.171,4.5),(1.939,.741,.121),"hull",.014)
    p.rounded((0,2.344,4.56),(.647,.31,.023),"ink",.011,cut=.029)
    d.block((0,2.345,TAIL-.004),(.564,.228,.008),"matrix",.003)
    d.pipe((0,1.932,4.553),(0,1.932,TAIL),.065,"steel",cap="red",n=18)
    d.block((0,.876,4.56),(.303,.123,.016),"trim",.007)
    for j in range(4):
        d.block((0,.831+j*.029,4.568),(.289,.011,.007),"armor",.002)
    d.rounded((0,.987,4.555),(.083,.066,.028),"alloy",.008)
    for s in SIDES:
        p.rounded((s*1.107,1.399,4.454),(.275,2.33,.217),"hull",.041,cut=.053)
        # Side-by-side cooling banks above the top-hinged engine cover.
        d.rounded((s*.621,2.314,4.559),(.514,.326,.012),"grip",.004)
        for i in range(12):
            d.block((s*.621,2.165+i*.027,4.565),(.514,.008,.009),"hull",.002)
        for i in range(8):
            d.block((s*(.387+i*.067),2.314,4.566),(.012,.322,.009),"hull",.002)
        for h,tile in ((.683,"lamp"),(.859,"amber"),(1.031,"red"),(1.207,"amber")):
            d.pipe((s*1.098,h,4.548),(s*1.098,h,4.568),.076,"hub",n=24)
            d.pipe((s*1.098,h,4.566),(s*1.098,h,TAIL),.062,"steel",cap=tile,n=24)
        for x in (.249,1.011):
            d.rounded((s*x,2.652,4.529),(.128,.047,.03),"red",.011)
        for z in (4.382,4.465):
            d.stud((s*1.245,.505,z),(s,0,0),.009,"steel")
        m.drains.append((s*1.238,1.154,4.382,.279))
    d.rounded((0,2.652,4.529),(.128,.047,.03),"red",.011)
    m.joint("TailLight",(1.098,1.031,TAIL+.009))


def roof(m):
    p,d = m.body,m.parts["Detail"]
    p.hull([(EAVES,2.49,8.861,.133,0,.114),(2.643,2.49,8.847,.148,0,.116),
            (2.711,2.429,8.789,.159,0,.12),(2.745,2.327,8.713,.158,0,.12),
            (ROOF,2.182,8.594,.129,0,.12)],"hull")
    for s in SIDES:
        d.rounded((s*1.162,2.74,.184),(.039,.032,8.247),"panel",.008)
        for z in (-3.844,-2.61,.038,2.617,4.159):
            d.block((s*.938,ROOF,z),(.278,.012,.021),"weld",.003)
    # Spheros roof pack over the front axle. Its fairing reaches the
    # published three metre height and the fans sit inside raised collars.
    p.hull([(2.741,1.857,2.356,.155,0,-1.386),(2.841,1.855,2.304,.153,0,-1.397),
            (2.955,1.711,2.138,.118,0,-1.427),(2.986,1.623,2.011,.086,0,-1.437)],"hull")
    for s in SIDES:
        for j in range(26):
            d.block((s*.913,2.856,-2.246+j*.066),(.023,.096,.037),"trim",.005,rotation(z=s*27))
        centre = s*.379
        z = -1.834
        d.pipe((centre,2.98,z),(centre,2.991,z),.295,"trim",cap="ink",n=32)
        d.ring((centre,2.99,z),.295,.009,"panel",n=36)
        for a,b in circle(12):
            d.bar((centre+.03*a,2.996,z+.03*b),(centre+.285*a,2.995,z+.285*b),
                  .008,.008,"alloy")
        for r in (.101,.174,.241):
            d.ring((centre,2.996,z),r,.004,"steel",n=28)
        d.pipe((centre,2.987,z),(centre,3.,z),.061,"hub",n=16)
        d.rounded((centre,2.986,-.962),(.658,.021,.685),"panel",.008)
        studs(d,(s*.715,2.994,-1.259),(s*.715,2.994,-.662),5,.008,"hub",(0,1,0))
    d.rounded((0,2.765,.429),(.807,.051,.747),"trim",.017)
    d.rounded((0,2.801,.429),(.774,.074,.705),"hull",.022)
    d.handle((0,2.835,.193),.147,.021,.009,"hub")
    d.rounded((-.92,2.765,4.187),(.242,.047,.269),"hub",.014)
    d.tube([(-.92,2.75,4.198),(-.92,2.873,4.198),(-.92,2.914,4.222),
            (-.92,2.942,4.289),(-.92,2.944,4.414)],.049,"alloy",14)
    d.pipe((-.92,2.944,4.402),(-.92,2.944,4.429),.05,"steel",cap="night",n=16)


def relay(m):
    """FleetView folds the entire upper mast 76 degrees towards the nose."""
    p,d = m.body,m.parts["Detail"]
    x,h,z = MAST
    p.rounded((x,2.775,z),(.598,.063,.549),"armor",.018)
    for s in SIDES:
        p.rounded((s*.091,2.851,z),(.048,.132,.179),"salvage",.009)
        d.stud((s*.114,h,z),(s,0,0),.028,"alloy")
        for t in SIDES:
            d.stud((s*.245,2.806,z+t*.216),r=.014,tile="steel")
    d.rounded((.559,2.826,z),(.346,.157,.483),"salvage",.021)
    d.rounded((.559,2.915,z),(.358,.04,.496),"armor",.011)
    d.tube([(.409,2.858,z),(.323,2.858,z),(.263,2.838,z+.059),(.201,2.838,z+.059),
            (.136,2.855,z)],.013,"rubber")
    a = m.joint("Mast",MAST)
    a.pipe((-.099,h,z),(.099,h,z),.046,"alloy",n=16)
    a.lathe(MAST,(x,h+2.07,z),[(0,.045),(.061,.045),(.068,.035),(.34,.035),
            (.346,.028),(.639,.028),(.643,.021),(.71,.021),(.717,.027),(.972,.025),
            (.996,.019),(1,.013)],"salvage",16,top="trim")
    for length,r in ((.117,.047),(.708,.042),(1.329,.033),(1.471,.034),(2.002,.027)):
        a.pipe((x,h+length-.022,z),(x,h+length+.016,z),r,"alloy",cap="hub",n=16)
    a.tube([(.033,h+.069,z),(.064,h+.131,z),(.057,h+.256,z),(.037,h+.291,z),
            (.034,h+.683,z)],.008,"rubber")


def seat(m,name,x,floor,z,yaw=0):
    p = m.parts["Detail"]
    centre = Vector((x,floor+.443,z))
    turn = rotation(y=yaw)
    def at(u,y,v):
        return centre+turn @ Vector((u,y,v))
    m.joint("Seat"+name,centre)
    p.pipe(at(0,-.444,.021),at(0,-.073,.021),.046,"trim",n=10)
    p.block(at(0,-.078,.019),(.354,.045,.367),"liner",.012,turn)
    p.rounded(at(0,-.033,0),(.422,.076,.412),"fabric",.026,turn)
    p.rounded(at(0,.271,.194),(.417,.648,.075),"liner",.023,turn @ rotation(x=7))
    p.rounded(at(0,.273,.157),(.394,.543,.061),"fabric",.019,turn @ rotation(x=7))
    p.handle(at(0,.568,.225),.246,.092,.013,"trim",turn)


def cabin(m):
    p,d = m.body,m.parts["Detail"]
    # Driver's plinth and bulkhead behind the low step well.
    p.rounded((-.521,.467,-3.664),(1.296,.242,1.221),"liner",.029)
    seat(m,"Driver",-.672,.587,-3.528)
    d.rounded((-.578,.904,-4.133),(1.206,.499,.426),"grip",.056)
    d.rounded((-.68,1.18,-4.068),(.536,.157,.247),"trim",.046,rotation(x=-16))
    d.pipe((-.664,.874,-4.054),(-.664,1.22,-3.888),.038,"axle",n=12)
    d.ring((-.664,1.22,-3.888),.228,.018,"rubber",rotation(x=29),28)
    for a,b in circle(3,pi/2):
        d.pipe((-.664,1.22,-3.888),(-.664+.226*a,1.22-.109*b,-3.888+.198*b),.014,"trim")
    d.rounded((.013,.766,-3.747),(.073,.383,.97),"liner",.022)
    d.rounded((-.716,1.172,-3.176),(.902,1.352,.068),"liner",.017)
    d.handle((.435,1.024,-4.304),.288,.216,.017,"rail")
    for s in SIDES:
        # A low aisle through the front axle, then steps to the raised saloon.
        # The contoured wheel boxes already close the saloon. Keep the
        # seat plinth above them so neither axle runs through a solid slab.
        p.block((s*.843,1.14,2.727),(.724,.016,1.916),"liner",.003)
        d.pipe((s*.51,1.189,-3.054),(s*.51,1.189,-1.827),.014,"rail")
        for z in (-3.071,-1.817):
            d.pipe((s*.51,1.129,z),(s*.51,2.55,z),.016,"rail")
        d.pipe((s*.542,2.244,-1.742),(s*.542,2.244,1.783),.016,"rail",n=10)
        for z in (-1.71,.391,1.742):
            d.pipe((s*.542,2.228,z),(s*.542,2.552,z),.016,"rail")
        d.rounded((s*.327,2.514,-.579),(.133,.047,6.566),"lamp",.018)
    for i in range(4):
        y = FLOOR+.198*(i+1)
        z = 1.497+.192*i
        p.block((0,y-.105,z),(.957,.21,.203),"liner",.008)
        d.block((0,y,z-.077),(.915,.008,.035),"hub",.003)
    p.block((0,1.086,3.001),(1.173,.124,1.699),"liner",.011)
    for z in (-1.687,1.636):
        d.pipe((-.611,.357,z),(-.611,2.547,z),.016,"rail",n=10)
    d.tube([(.97,.356,1.702),(.97,1.281,1.702),(.964,1.309,1.716),
            (.502,1.418,1.936),(.479,1.508,2.053),(.479,2.556,2.053)],.017,"rail",9)
    # Six inward-facing seats on the long side and three pairs opposite.
    for i in range(6):
        seat(m,"Passenger"+str(i),-.941,FLOOR,-1.394+.54*i,-90)
        seat(m,"Passenger"+str(i+6),.493+.452*(i%2),FLOOR,-1.436+.797*(i//2))
    for i in range(6):
        row = i//2
        x = (.542+.447*(i%2))*(-1 if row==1 else 1)
        seat(m,"Passenger"+str(12+i),x,1.148,2.488 if row<2 else 3.277)
    # Rear-facing operator, desk and radio boxes below the mast feedthrough.
    seat(m,"CabR",-.701,1.148,3.259,180)
    d.rounded((-.679,1.703,3.879),(.891,.066,.428),"panel",.018)
    for x in (-.984,-.574):
        d.rounded((x,1.842,3.902),(.253,.21,.314),"salvage",.017)
        d.block((x,1.871,3.742),(.187,.071,.015),"matrix",.003)
        for q in (-.068,0,.068):
            d.pipe((x+q,1.783,3.751),(x+q,1.783,3.713),.018,"trim",cap="hub",n=10)
    d.tube([(-.667,1.842,4.031),(-.743,1.964,4.162),(-.743,2.47,4.162),
            (-.732,2.515,4.16),(-.461,2.528,3.224)],.018,"rubber",8)


def vicinity():
    m = Assembly("FreeFieldBus",dict(hull="cec6ad",panel="c0b59b",armor="988f7e",
                 weld="817665",hub="a8aaa4",axle="383936",grip="4c4940",liner="625e54",
                 matrix="333b36",fabric="495559",salvage="5c614d",rail="c69f46"),
                 screen=(1.174,1.147,2.277),spray=.87)
    m.joint("Detail")
    m.joint("Glass")
    running_gear(m)
    lower_body(m)
    windscreen(m)
    saloon(m)
    portals(m)
    cabin(m)
    tail(m)
    roof(m)
    relay(m)
    breach(m,(.404,2.754,1.527),.441)
    debris(m,1.166,4.311)
    return m


def master():
    vicinity().build(service=.78,dust=.38,
                     wear=[((1.182,-sum(opening)/2,.344),(7.,1.85,7.)) for opening in (ENTRY,EXIT)]
                          +[((0,-4.535,.987),(3.4,8.,6.)),((0,-3.126,2.771),(2.,2.,8.))],
                     exhaust=((- .92,-4.217,2.89),(3.4,2.81,5.)))
