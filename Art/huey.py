"""Bell UH-1H utility fit, skids, no door guns. Dimensions in metres.

Army FM 3-21.38 table C-4 (envelope and track).
https://www.benning.army.mil/infantry/artb/1-507th/Pathfinder/content/PDF/FM%203-21%2038.pdf#page=190
UH-1H operational characteristics, Appendix I (blade chords, twist, diameter).
https://dspace-erf.nlr.nl/server/api/core/bitstreams/fc7a5d02-cce3-40a1-a0a6-b4566256fa88/content#page=16
NASA Bell 204B figure 1 (mast and tail shaft stations as family proxies).
https://ntrs.nasa.gov/api/citations/19930013465/downloads/19930013465.pdf#page=14
TM 55-1520-210-10 chap. 2, eleven canvas seats behind the two pilots.
Two side-facing places assigned to crew here, leaving nine troop seats.
https://rdl.train.army.mil/catalog-ws/view/100.ATSC/F6F201FE-78E6-481C-9DE4-C7617F09579F-1275122645994/uh-1/cap2.pdf
MIL-STD-1366D table 26 (opening, sliding leaf alone versus both doors).
https://quicksearch.dla.mil/Transient/825B232B83964E0DBC91B0C8514DE62B.pdf#page=77
Reference photographs, door travel, roof, cowling and chin windows:
https://www.vietnamhelicopters.org/wordpress/wp-content/uploads/2015/01/huey4x.jpg
https://live.staticflickr.com/65535/52015358992_997641410c_b.jpg
"""
from math import pi, sin, cos

from armour import Loss, SIDES, Vector, rotation
from apache import foil, seam, shell
from apacherig import INCH, SECTION
from blackhawk import door_crew, pane, panel
from mesh import octagon
from skidcraft import aircraft, broken_roots, damage, finish, pilots, skids, spar  # wrecks.py takes damage from here

FOOT = 12*INCH
RADIUS = 24*FOOT
TAIL_RADIUS = 4.25*FOOT
NOSE = -11.59*FOOT
END = NOSE+502.75*INCH
TRACK = 102.5*INCH
MAIN = Vector((0,3.493,0))
TAIL = Vector((-1.83*FOOT,174*INCH-TAIL_RADIUS,685*INCH-RADIUS-TAIL_RADIUS))
SHIFT = Vector((0,0,-(NOSE+TAIL.z+TAIL_RADIUS)/2))
ANGLES = (24,204)
HINGE = .547
FLOOR = 24*INCH
LINTEL = FLOOR+49*INCH
# Keep the 18-inch forward filler panel shut. Only the 74-inch leaf slides.
FRONT = -1.613
JAMB = FRONT+18*INCH
AFT = FRONT+92*INCH
MID = (JAMB+AFT)/2
TRAVEL = AFT-JAMB+.041


def nose(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    # The two curved chin windows are part of the lower loft. Transfer the
    # skin between the sills to Glass so the pilots can see their landing area.
    stations = [(NOSE,0,.172,.853,.994),(-3.463,0,.389,.678,1.15),
                (-3.365,0,.573,.578,1.29),(-3.226,0,.714,.501,1.41),
                (-3.066,0,.821,.466,1.48),(-2.886,0,.893,.447,1.50),
                (-2.718,0,.946,.423,1.259),(-2.582,0,.978,.409,1.247)]
    start = len(p.faces)
    rings = shell(p,stations,"hull",.787)
    # The nose cap rises above the chin lights. Keep their lower arc and
    # sill on the pedal wells, then roll the crown into the windshield foot.
    for row,chin in zip(rings[1:6],(1.041,1.106,1.168,1.221,1.246)):
        low,high = row[6].y,row[18].y
        for j in range(-1,14):
            row[j].y = low+(row[j].y-low)*(chin-low)/(high-low)
    shoulder = abs(rings[5][22].x)
    for j in range(-4,5):
        v = rings[5][18+j]
        v.x *= .84/shoulder
        t = (v.x/.84)**2
        v.y,v.z = 1.50-.24*t,-2.96+.12*t
    rear = len(p.faces)-1
    ids = set()
    for axis in (0,12):
        step = 1 if axis==0 else -1
        for i in range(2,7):
            for j in range(-1,4):
                ids.add(start+1+i*24+(axis+step*j-(step<0))%24)
        rim = [rings[i][(axis+step*j)%24] for i,j in (
            *((2,j) for j in range(-1,4)),*((i,4) for i in range(2,7)),
            *((7,j) for j in range(4,-1,-1)),*((i,-1) for i in range(7,2,-1)))]
        p.tube(rim+rim[:1],.022,"hull",9)
        for v in rim[::3]:
            d.stud(v,(step,0,0),.009,"alloy")
    glass = {}
    for i in sorted(ids):
        face = p.faces[i]
        for v in face:
            if v not in glass:
                glass[v] = len(g.verts)
                g.verts.append(p.verts[v])
        g.smooth.append(len(g.faces))
        g.face(tuple(glass[v] for v in face),"glass")
    ids.add(rear)
    p.faces = [f for i,f in enumerate(p.faces) if i not in ids]
    p.finishes = [k for i,k in enumerate(p.finishes) if i not in ids]
    p.uvs = [(0,0)]*sum(map(len,p.faces))
    p.smooth = list(range(start+1,len(p.faces)-1))
    # The nose bay separates the two open pedal wells.
    shell(p,[(-3.391,0,.108,.733,1.022),(-3.178,0,.156,.588,1.139),
             (-2.862,0,.182,.531,1.175),(-2.492,0,.184,.578,1.213)],"trim",.47)
    d.rounded((0,FLOOR-.027,-2.609),(1.416,.054,.267),"trim",.018)
    for s in SIDES:
        for x in (.291,.563):
            d.bar((s*x,FLOOR,-2.611),(s*x,.781,-2.766),.023,.027,"steel")
            d.rounded((s*x,.751,-2.722),(.148,.126,.024),"alloy",.011,rotation(x=-22))
            d.pipe((s*x-.071,.803,-2.739),(s*x+.071,.803,-2.739),.016,"rubber")
    # Sheet-metal glare shield and two independent windshield wipers.
    d.tube([rings[i][18] for i in range(1,6)],.006,"join")
    d.rounded((0,.465,-2.877),(.41,.046,.387),"armor",.014)
    d.pipe((.197,.483,-2.808),(.197,.404,-2.808),.078,"trim",cap="lamp",n=18)
    d.bar((0,.486,-2.884),(0,.229,-3.084),.033,.061,"alloy",.008)
    d.pipe((0,.229,-3.084),(0,.18,-3.226),.009,"steel",tip=.004)
    for s in SIDES:
        def at(x,y,z):
            return Vector((s*x,y,z))
        def strip(part,front,back,tile):
            n = len(front)
            base = len(part.verts)
            part.verts.extend(front+back)
            for i in range(base,base+n-1):
                part.smooth.append(len(part.faces))
                part.face((i,i+n,i+n+1,i+1)[::s],tile)

        # Each side is one bowed pane from the centre post to the A pillar.
        bottom = [rings[5][18+s*j] for j in range(5)]
        top = [at(0,1.98,-2.52),at(.297,1.977,-2.501),at(.515,1.965,-2.462),
               at(.709,1.942,-2.409),at(.813,1.913,-2.362)]
        strip(g,bottom,top,"glass")
        rim = bottom+top[::-1]
        p.tube(rim,.027,"hull",10)
        p.tube([v+at(.006,.012,-.018) for v in rim],.009,"seal",7)
        if s>0:
            p.bar(bottom[0],top[0],.064,.049,"hull",.008)
            p.bar(top[0],at(0,2.057,-1.798),.061,.049,"hull",.008)
        blade = [bottom[1].lerp(top[1],f)+at(0,.014,-.015) for f in (.119,.843)]
        mount = top[0].lerp(top[1],.57)
        d.tube([mount,mount+at(.012,.012,-.045),blade[0].lerp(blade[1],.54)],.011,"alloy",7)
        d.bar(*blade,.021,.016,"seal")
        # Inset the green eyebrow in the painted roof, retaining the centre
        # spine, outboard rail and metal crosspieces at both ends of the glass.
        rear = [at(0,2.057,-1.798),at(.332,2.049,-1.798),at(.556,2.034,-1.798),
                at(.803,1.991,-1.798),at(.91,1.927,-1.798)]
        fore = [a.lerp(b,.146) for a,b in zip(top,rear)]
        aft = [a.lerp(b,.799) for a,b in zip(top,rear)]
        strip(p,top,fore,"hull")
        strip(p,aft,rear,"hull")
        strip(p,fore[:2],aft[:2],"hull")
        strip(p,fore[-2:],aft[-2:],"hull")
        strip(g,fore[1:4],aft[1:4],"skylight")
        eyebrow = fore[1:4]+aft[3:0:-1]
        p.tube(eyebrow+eyebrow[:1],.014,"seal",8)
        # Pilot door. Lower door edge and flared bottom follow the keel.
        lower = [at(.984,.601,-2.604),at(1.002,.607,-1.64),at(1.021,1.128,-1.64),
                 at(.957,1.094,-2.709)]
        panel(p,lower,(s,0,0),"hull",.047)
        seam(d,lower,.008)
        door = [lower[3],lower[2],at(.951,1.817,-1.637),at(.908,1.824,-2.244)]
        pane(p,g,door,(s,.151,0))
        p.pipe(door[0].lerp(door[1],.49),door[3].lerp(door[2],.099),.021,"hull")
        panel(p,[bottom[-1],rings[5][18+s*5],rings[6][18+s*5],door[0]],(s,0,-.2),"hull")
        panel(p,[bottom[-1],door[0],door[3],top[-1]],(s,.09,-.3),"hull",.049)
        panel(p,[top[-1],door[3],door[2],at(.917,1.947,-1.654),rear[-1]],(s,.36,0),"hull")
        d.rounded(at(1.018,1.014,-1.708),(.027,.046,.135),"trim",.007)
        d.pipe(at(1.024,1.022,-1.681),at(1.071,1.022,-1.681),.019,"alloy",n=12)
        d.pipe(at(1.071,1.022,-1.681),at(1.078,1.022,-1.783),.012,"steel")
        for h in (.681,1.063):
            d.pipe(at(.986,h,-2.607),at(.986,h+.071,-2.607),.018,"alloy")
    pilots(m,.427,.979,-2.032,"Copilot")


def seats(m):
    d = m.parts["Detail"]
    # The two sideways seats allow the chiefs to look out through the opening.
    for s,side in zip(SIDES,"LR"):
        # Keep boots inboard when the door slides shut.
        seat = Vector((s*.338,.997,.529))
        m.joint("SeatChief"+side,seat)
        door_crew(m,side,s,seat,FLOOR)
        d.rounded(seat-Vector((0,.042,0)),(.411,.082,.411),"web",.013)
        d.rounded(seat+Vector((-s*.186,.307,0)),(.054,.61,.45),"flight",.014)
        for z in (.343,.711):
            d.pipe((seat.x-s*.188,FLOOR,z),(seat.x-s*.188,1.717,z),.016,"alloy")
            d.pipe((seat.x+s*.168,FLOOR,z),(seat.x+s*.168,.979,z),.016,"steel")
    # Lightweight removable seat tubes, slightly dished canvas and crossed belts.
    index = 0
    for z,count,back in ((-1.356,4,-1),(-.012,3,1),(1.176,2,1)):
        for i in range(count):
            x = (i-.5*(count-1))*.446
            m.joint(f"SeatPassenger{index}",(x,.976,z))
            index += 1
            d.rounded((x,.936,z),(.435,.043,.379),"canvas",.016)
            d.rounded((x,1.223,z+back*.18),(.427,.583,.027),"flight",.012,rotation(x=back*6))
            for s in SIDES:
                u = x+s*.198
                d.pipe((u,FLOOR,z-back*.157),(u,.927,z-back*.157),.012,"alloy")
                d.pipe((u,FLOOR,z+back*.179),(u,1.548,z+back*.211),.014,"steel")
                d.bar((x+s*.186,1.458,z+back*.176),(x-s*.034,.974,z+back*.151),
                      .041,.011,"web",.004)
                d.rounded((x-s*.034,.986,z+back*.124),(.059,.027,.036),"alloy",.005)
    assert index==9


def cabin(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    shell(p,[(-2.664,0,.952,.42,FLOOR),(-2.433,0,.998,.387,FLOOR),
             (-1.35,0,1.016,.356,FLOOR),(-.16,0,1.041,.337,FLOOR),
             (.666,0,1.018,.373,FLOOR),(1.512,0,.912,.447,FLOOR)],"armor",.479)
    p.rounded((0,FLOOR-.037,-.482),(2.034,.081,4.116),"trim",.029)
    shell(p,[(-1.868,0,.84,LINTEL,2.056),(-1.517,0,.997,LINTEL,2.077),
             (.512,0,1.039,LINTEL,2.073),(1.152,0,.983,LINTEL,2.047),
             (1.637,0,.856,LINTEL,2.017)],"hull",.458)
    shell(p,[(1.436,0,.927,.451,1.942),(1.917,0,.813,.559,1.93),
             (2.341,0,.666,.706,1.851),(2.708,0,.493,.873,1.766)],"hull",.788)
    d.rounded((0,1.24,1.433),(1.739,1.227,.063),"canvas",.028)
    for k in range(-4,5):
        d.pipe((k*.192,FLOOR,1.393),(k*.192,LINTEL,1.393),.012,"alloy")
        d.pipe((k*.19,FLOOR,-1.343),(k*.19,FLOOR,1.334),.009,"steel")
    for s,side in zip(SIDES,"LR"):
        def at(x,y,z):
            return Vector((s*x,y,z))
        # Hinged forward filler, aft wall and the two-window sliding leaf.
        frame = [at(1.02,1.117,FRONT),at(1.031,1.117,JAMB),at(1.018,LINTEL,JAMB),
                 at(.968,LINTEL,FRONT)]
        panel(p,[at(1.01,FLOOR,FRONT),at(1.03,FLOOR,JAMB),frame[1],frame[0]],
              (s,0,0),"hull",.053)
        # The fixed light is narrower and lower than the pilot's window.
        # A solid pillar separates them even when the sliding door is open.
        window = [at(1.021,1.165,FRONT+.137),at(1.029,1.165,JAMB-.054),
                  at(1.016,1.724,JAMB-.054),at(.989,1.724,FRONT+.137)]
        for i in range(4):
            panel(p,[frame[i-1],frame[i],window[i],window[i-1]],(s,.03,0),"hull",.037)
        pane(p,g,window,(s,.03,0))
        for z in (FRONT,JAMB,AFT):
            p.bar(at(1.026,FLOOR,z),at(1.004,LINTEL,z),.047,.054,"hull",.009)
        panel(p,[at(1.018,FLOOR,AFT),at(.944,FLOOR,1.534),at(.89,LINTEL,1.532),
                 at(1.027,LINTEL,AFT)],(s,.036,.084),"hull",.048)
        d.tube([at(.986,.829,.399),at(.983,1.592,.399),at(.935,1.612,1.223),
                at(.968,.815,1.233),at(.986,.829,.399)],.006,"join")
        d.pipe(at(.966,1.313,1.099),at(1.007,1.313,1.102),.079,"alloy",cap="seal",n=18)
        d.pipe(at(1.006,1.313,1.102),at(1.019,1.313,1.102),.06,"armor",cap="trim",n=18)
        for h in (FLOOR-.006,LINTEL+.013):
            p.bar(at(1.048,h,JAMB-.028),at(1.048,h,1.844),.053,.066,"armor",.007)
            d.pipe(at(1.073,h,JAMB-.03),at(1.073,h,1.841),.011,"steel")
        m.joint("Door"+side,at(1.039,FLOOR,MID))
        origin = at(1.079,FLOOR,MID)
        q = m.joint("Slider"+side,origin)
        glass = m.joint("Slider"+side+"_Glass",origin)
        m.joint("Slider"+side+"End",origin+at(.021,0,TRAVEL))
        q.rounded(at(1.079,.862,MID),(.067,.526,TRAVEL),"panel",.019)
        q.rounded(at(1.079,LINTEL-.046,MID),(.068,.107,TRAVEL),"hull",.017)
        for z in (JAMB+.033,MID,AFT-.033):
            q.rounded(at(1.079,1.416,z),(.068,.683,.107),"hull",.018)
        for z in (MID-.456,MID+.456):
            loop = [at(1.105,1.437+v,z+u) for u,v in octagon(.797,.637,.059)]
            pane(q,glass,loop,(s,0,0))
        q.tube([at(1.105,1.106,JAMB+.062),at(1.159,1.116,JAMB+.079),
                at(1.159,1.116,JAMB+.169),at(1.105,1.106,JAMB+.175)],.016,"alloy")
        for z in (JAMB+.061,AFT-.061):
            for i in range(7):
                q.stud(at(1.116,.643+i*.064,z),(s,0,0),.006,"steel")
        # Each eye is outboard of the open door and skid.
        eye = at(TRACK*.5+.202,LINTEL+.147,MID)
        m.joint("Rope"+side,eye)
        p.bar(at(.811,2.003,MID),eye+at(.036,.041,0),.081,.077,"hull",.011)
        d.bar(at(.882,2.032,MID-.331),eye+at(-.083,.046,0),.034,.034,"hull")
        d.ring(eye,.04,.013,"steel",rotation(x=90),16)
    seats(m)


def powerplant(m):
    p,d = m.body,m.parts["Detail"]
    # Slotted ram intake and the sheet-metal T53 enclosure above the cabin.
    shell(p,[(-.913,0,.121,2.031,2.093),(-.741,0,.262,2.029,2.182),
             (-.512,0,.363,2.025,2.296),(-.237,0,.406,2.023,2.338),
             (.517,0,.448,2.005,2.342),(.767,0,.451,2.012,2.37)],"armor",.702)
    rings = shell(p,[(.691,0,.451,1.977,2.386),(.77,0,.486,1.967,2.429),
                 (1.207,0,.488,1.933,2.446),(1.823,0,.466,1.857,2.378),
                 (2.057,0,.406,1.816,2.316),(2.257,0,.321,1.787,2.242)],"hull",.72)
    for i in (1,3,4):
        seam(d,rings[i],.007)
    for s in SIDES:
        def at(x,y,z):
            return Vector((s*x,y,z))
        d.rounded(at(.427,2.203,.515),(.059,.227,.347),"night",.013)
        for j in range(5):
            d.block(at(.464,2.111+j*.047,.513),(.037,.022,.33),"trim",.005,rotation(z=s*19))
            d.block(at(.197,2.325,.358+j*.071),(.33,.047,.036),"trim",.009)
        for z in (1.035,1.533):
            d.rounded(at(.476,2.164,z),(.031,.213,.417),"armor",.014)
            d.rounded(at(.496,2.165,z),(.013,.154,.363),"trim",.006)
            for j in range(12):
                d.pipe(at(.504,2.094,z-.159+j*.029),at(.497,2.231,z-.157+j*.029),
                       .006,"alloy",n=5)
        for z in (.839,1.264,1.74):
            d.rounded(at(.271,2.374,z),(.049,.029,.063),"alloy",.006)
        d.tube([at(.934,1.857,-.81),at(1.066,1.893,-.791),at(1.096,1.915,-.676)],.012,"alloy")
        d.bulb(at(1.095,1.915,-.664),(.032,.028,.061),"red" if s<0 else "nav",12,7)
        d.tube([at(.761,1.443,1.99),at(.747,1.693,1.966),
                at(.629,1.663,2.194),at(.656,1.444,2.223)],.006,"join")
    p.lathe((0,2.009,2.099),(0,2.025,2.422),
            [(0,.267),(.267,.246),(.737,.221),(.911,.224),(1,.219)],"alloy",28,top="soot")
    p.pipe((0,2.025,2.418),(0,2.025,2.432),.197,"trim",cap="night",n=32)
    d.ring((0,2.025,2.43),.211,.008,"steel",rotation(x=90),32)
    p.pipe((0,2.282,1.911),(0,2.405,1.911),.088,"armor",tip=.073,n=16)
    d.bulb((0,2.415,1.911),(.059,.059,.059),"red",14,7)
    p.hull([(2.009,.048,.293,.014,0,-2.18),(2.283,.026,.18,.009,0,-2.14)],"trim")
    d.pipe((0,2.057,-1.807),(0,2.496,-1.628),.009,"steel",tip=.004)
    d.tube([(-.188,2.042,-2.074),(-.191,2.215,-2.131),(-.191,2.283,-2.618)],.012,"alloy",8)


def empennage(m):
    p,d = m.body,m.parts["Detail"]
    # Keep the upper drive fairing continuous from the doghouse to the
    # 42-degree box. The small synchronized elevators are fixed at neutral.
    rings = shell(p,[(2.051,0,.648,.704,1.835),(2.349,0,.612,.76,1.829),
             (2.681,0,.518,.826,1.809),(3.115,0,.487,.885,1.806),
             (3.958,0,.438,.986,1.802),(4.792,0,.385,1.071,1.804),
             (5.649,0,.349,1.158,1.808),(6.537,0,.291,1.251,1.814),
             (7.199,0,.249,1.311,1.822),(7.805,0,.207,1.369,1.836),
             (8.069,0,.156,1.462,1.84)],"hull",.925)
    for i in range(2,len(rings)-1):
        seam(d,rings[i],.0038)
        for j in range(1,24,2):
            d.stud(rings[i][j],(cos(j*pi/12),-sin(j*pi/12),0),.006,"alloy")
    for j in (0,1,11,12,18):
        d.tube([row[j] for row in rings[2:]],.005,"panel",6)
    shell(p,[(2.229,0,.126,1.717,1.926),(2.572,0,.113,1.729,1.924),
             (6.822,0,.081,1.797,1.913),(7.407,0,.106,1.773,1.923)],"panel",.586)
    for s in SIDES:
        foil(p,[(.131,1.47,5.537,6.401,.098),(.462,1.472,5.556,6.399,.084),
                (1.332,1.479,5.624,6.322,.064),(56*INCH,1.473,5.693,6.29,.046)],s,"panel")
        for z in (5.684,6.227):
            d.stud((s*.311,1.504,z),r=.012,tile="steel")
        # Flat inspection covers, latches and the three slipstream louvers.
        for i in range(3):
            d.bar((s*.183,1.833,7.237+i*.101),(s*.246,1.743,7.288+i*.101),
                  .022,.022,"armor",.004)
        d.rounded((s*.229,1.592,7.518),(.041,.138,.218),"armor",.015)
        # Aerial standoffs sit on the taper, following the skin at each frame.
        wire = []
        for i in (3,5,7,8):
            root = rings[i][2 if s>0 else 10]
            tip = root+Vector((s*.088,-.136,.023))
            d.pipe(root,tip,.009,"steel",n=7)
            wire.append(tip)
        d.tube(wire,.004,"alloy",6)
    # A swept pylon carries the exposed port-side gearbox and two-bladed fan.
    p.hull([(1.483,.319,.723,.104,0,7.613),(1.797,.359,1.05,.141,0,7.668),
            (2.146,.269,1.013,.106,0,8.021),(2.978,.171,.576,.056,0,8.749),
            (3.182,.11,.298,.04,0,8.871)],"hull",top="armor")
    d.pipe((0,2.123,8.462),(0,3.13,8.957),.024,"panel")
    d.tube([(0,1.493,7.716),(0,1.28,8.326),(0,1.14,END-.087),(0,1.181,END)],.016,"steel",9)
    d.pipe((0,1.415,7.89),(0,1.161,8.937),.006,"alloy")
    d.bulb((0,3.176,8.956),(.037,.036,.049),"lamp",12,7)
    m.joint("TailLight",(0,3.176,8.956))
    def shaft(x):
        return Vector((x,TAIL.y,TAIL.z))
    p.lathe(shaft(.077),TAIL,[(0,.091),(.253,.114),(.586,.098),(.7,.069),(1,.064)],"armor",22)
    fan = m.joint("TailRotor",TAIL)
    m.joint("TailAxis",TAIL-Vector((1,0,0)))
    fan.pipe(shaft(TAIL.x+.052),shaft(TAIL.x-.129),.069,"alloy",cap="steel",n=20)
    for a in (0,180):
        orient = rotation(x=a)
        def local(x,r,z):
            return TAIL+orient@Vector((x,r,z))
        fan.pipe(local(0,.02,0),local(0,.281,0),.046,"alloy",tip=.032,n=14)
        fan.pipe(local(-.055,.164,0),local(.063,.164,0),.024,"trim",cap="steel")
        fan.bar(local(-.101,.036,.037),local(-.051,.187,.052),.022,.021,"alloy")
        fan.sweep([[local(-v*h,r,w*c) for w,v in SECTION]
                   for r,c,h in ((.239,.095,.023),(.307,.175,.019),(.356,8.41*INCH,.016),
                                 (TAIL_RADIUS-.127,8.41*INCH,.016),(TAIL_RADIUS,8.41*INCH,.016))],
                  "carbon","alloy",side={(j,0):"steel" for j in range(4)} |
                  {(3,j):"ivory" for j in range(len(SECTION))})


def rotor(m):
    p = m.body
    q = m.joint("Rotor",MAIN)
    d = m.joint("Rotor_Detail",MAIN)
    p.lathe((0,2.291,0),(0,3.511,0),[(0,.213),(.13,.16),(.179,.14),
            (.322,.071),(.831,.071),(.864,.109),(1,.1)],"steel",26)
    for y,r in ((2.449,.223),(2.547,.178),(2.992,.083),(3.25,.118)):
        p.pipe((0,y,0),(0,y+.056,0),r,"alloy",tip=r*.919,n=22)
    # Teetering head and weighted stabilizer bar at right angles to the blades.
    q.lathe((0,3.226,0),(0,3.682,0),[(0,.123),(.132,.159),(.414,.191),
            (.739,.173),(.829,.112),(1,.116)],"trim",24,top="steel")
    for i,a in enumerate(ANGLES):
        frame = rotation(y=a)
        def at(x,y=0,z=0):
            return MAIN+frame@Vector((x,y,z))
        q.lathe(at(.08),at(.577),[(0,.101),(.316,.12),(.502,.094),
                (.709,.098),(.736,.117),(1,.095)],"alloy",18,top="trim")
        for t in SIDES:
            q.bar(at(.162,t*.074),at(.647,t*.068),.121,.044,"steel",.01)
            d.pipe(at(.117,-.965,t*.092),at(.326,-.082,t*.112),.014,"alloy",tip=.019,n=9)
        for r in (.428,.526):
            q.pipe(at(r,-.11,0),at(r,.11,0),.032,"trim",cap="alloy")
        d.pipe(at(.213,-.052,.147),at(.432,.075,.136),.016,"alloy")
        d.tube([at(.115,.111),at(.287,.14),at(.546,.127),at(.683,.042)],.008,"seal")
        q.pipe(at(0,.182),at(0,.182,1.208),.028,"alloy",n=12)
        q.lathe(at(0,.182,.926),at(0,.182,1.252),[(0,.047),(.11,.061),(.916,.061),(1,.047)],
                "steel",12,top="trim")
        for sign in SIDES:
            d.pipe(at(sign*.061,.175,.217),at(sign*.063,-.217,.176),.012,"alloy",n=8)
        spar(m,MAIN,i,a,HINGE,RADIUS,21*INCH,.479,10.9,False)


def huey():
    m = aircraft("Huey",dict(hull="464c34",armor="33382c",panel="4d513d",trim="303329",
                 canvas="75694a",web="5a573a",flight="626248",helmet="686950",skylight="1e6049"),
                 (.84,1.26,1.98,2),dict(hull="53593e",armor="424538",panel="575e44"))
    nose(m)
    cabin(m)
    powerplant(m)
    empennage(m)
    rotor(m)
    skids(m,TRACK,.097,-2.684,1.223,(-1.751,.71),.944,.504,"hull")
    assert abs(max(v.y for v in m.parts["TailRotor"].verts)-174*INCH)<.001
    for side in "LR":
        rope = m.parts["Rope"+side].pivot
        door = m.parts["Door"+side].pivot
        assert abs(rope.z-door.z)<.001 and rope.y>LINTEL and abs(rope.x)>TRACK/2
    return finish(m,SHIFT,((0,1.191,-.515),(2.067,1.596,5.585)),
                  ((0,2.19,1.419),(.963,.536,1.812)),((.236,2.376,1.493),.22),(1.46,3.56))


LOSSES = {"Huey": Loss(((.216,-SHIFT.z-1.482,2.297),(0,1.897-SHIFT.z,1.317),None),
    limit=(1.58,6.86))}


def deck(name,far,stopped):
    return broken_roots(MAIN+SHIFT,ANGLES,HINGE,stopped)


def master():
    huey().build(dust=.252,service=.826,
        wear=[((s*.967,-(MID+SHIFT.z),FLOOR),(3.37,1.157,9.93)) for s in SIDES],
        exhaust=((0,-(2.443+SHIFT.z),2.033),(.558,1.74,2.161)))
