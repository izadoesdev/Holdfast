"""RivalAmbulance. UAZ-396295 medical van, dimensions in field metres.

Ulyanovsk factory manual, diagram 1.4 and tyres on page 24
https://www.uaz.ru/data/uploads/uaz/originals/manual-sgr-2024-okt01.pdf#page=8
https://www.uaz.ru/uploads/docs/en/manual_uaz_commercial_en.pdf#page=45
Older 3962 projections for curves, window openings and door positions only.
Use the current vehicle's 4363 overall and 1465 track.
https://getoutlines.com/blueprints/car/uaz/uaz-3962-2005.gif
Asino ambulance for the bullnose, paired beacons, search lamp and wheel covers.
https://commons.wikimedia.org/wiki/File:UAZ-3962_ambulance_in_Asino.JPG
Later conversions have a blank final quarter panel. Check both sides, the rear
door hinges, side access, roof gutter and the sliding passenger windows here.
https://commons.wikimedia.org/wiki/File:UAZ-452_Medical_(EMS)_2006_G1.jpg
https://commons.wikimedia.org/wiki/File:UAZ-452_Medical_(EMS)_2006_G2.jpg
https://commons.wikimedia.org/wiki/File:UAZ-452_Medical_(EMS)_2006_G3.jpg
https://commons.wikimedia.org/wiki/File:UAZ-452_Medical_(EMS)_2006_G4.jpg
"""
from math import cos, hypot, sin, tau

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation
from mesh import octagon

END = 4.363/2
FRONT = .993-END
REAR = FRONT+2.3
TRACK = 1.465/2
RADIUS = .2032+.225*.75
FLOOR = .77
BELT = 1.341
PAINT = dict(hull="dddcd1",panel="cbc9bb",armor="aaa89a",hub="88867b",
             seal="20211e",sill="44443e",vinyl="4d5959",linen="b4beaf",blue="22568a",
             frame="43423b",grip="56544c",pad="627c73",reflector="d2cdbc",piping="82897e",
             seat="52504b",lens="bdb9ac")


def section(p,s,inner,outer,zy,tile):
    p.sweep([[(x,y,z) for z,y in zy] for x in sorted((s*inner,s*outer))],tile)


def wheel(p,s):
    x,y,z = p.pivot
    def axis(t):
        return x+s*t,y,z
    p.lathe(axis(-.1125),axis(.1125),[(0,.204),(.015,.297),(.14,.352),
            (.232,.36),(.768,.36),(.86,.352),(.985,.297),(1,.223),(.933,.201)],"rubber",48)
    for radius,t in ((.233,.112),(.281,.111),(.296,.108)):
        p.ring(axis(t),radius,.0035,"rubber",rotation(z=90),48)
    # Stagger the shoulder blocks and keep the rolling circle on the crown.
    for j in range(48):
        for half in SIDES:
            turn = tau*(j+(.47 if half<0 else 0))/48
            for lo,hi,bias in ((.003,.045,0),(.049,.091,.022)):
                layers = []
                for d in sorted((half*lo,half*hi)):
                    a = turn+bias+.29*abs(d)
                    r = RADIUS-(.018 if abs(d)>.08 else 0)
                    layers.append([(x+d,y+u*cos(a+b),z+u*sin(a+b))
                                   for b,u in ((-.058,.319),(.058,.319),(.049,r),(-.048,r))])
                p.sweep(layers,"rubber")
    p.lathe(axis(.044),axis(.118),[(0,.211),(.8,.218),(.945,.211),(.88,.193),
            (.49,.166),(.433,.156),(.639,.127),(.876,.104),(1,.075)],"hub",40)
    p.ring(axis(.108),.211,.006,"silver",rotation(z=90),40)
    for a,b in circle(5):
        u,v = y+.152*a,z+.152*b
        p.pipe((x+s*.068,u,v),(x+s*.095,u,v),.028,"alloy",tip=.024,cap="seal",n=14)
    # Domed pressed hubcap with the thin bright edge seen on the Asino van.
    p.lathe(axis(.094),axis(.158),[(0,.118),(.18,.127),(.3,.121),(.63,.11),
            (.886,.083),(.992,.051),(1,.034)],"silver",32)
    p.ring(axis(.118),.115,.005,"steel",rotation(z=90),32)
    p.pipe(axis(.154),axis(.162),.029,"steel",cap="hub",n=16)


def underside(p):
    p.rounded((0,.689,-1.194),(.591,.552,.789),"alloy",.055)
    p.pipe((0,.459,-1.324),(0,.386,REAR),.034,"alloy",n=12)
    for z in (FRONT,REAR):
        p.bulb((0,RADIUS,z),(.197,RADIUS-.205,.163),"frame",18,10)
        p.pipe((0,RADIUS,z-.125),(0,RADIUS,z-.162),.105,"frame",cap="alloy",n=16)
        for a,b in circle(8):
            p.stud((.087*a,RADIUS+.087*b,z-.159),(0,0,-1),.01,"steel")
        for s in SIDES:
            p.pipe((s*.332,.368,z),(s*.328,.584,z+.089),.035,"sill")
            for i in range(4):
                length = .591-i*.061
                path = [(s*.333,.395+i*.013+.039*(k/3)**2,z+length*k/3) for k in range(-3,4)]
                for a,b in zip(path,path[1:]):
                    p.bar(a,b,.055,.017,"frame")
            # The wheel openings have steel tubs, not a clear view to the far side.
            wall = [(z+dz,y) for dz,y in ((-.43,.591),(-.43,.801),(-.307,.946),
                    (.307,.946),(.43,.801),(.43,.591))]
            section(p,s,.366,.39,list(reversed(wall)),"frame")
            for a,b in zip(wall,wall[1:]):
                u,v = a
                w,h = b
                thickness = .02/hypot(w-u,h-v)
                dz,dy = (v-h)*thickness,(w-u)*thickness
                section(p,s,.378,.875,[(u,v),(w,h),(w+dz,h+dy),(u+dz,v+dy)],"sill")
            p.rounded((s*TRACK,.419,z+.453),(.266,.386,.033),"rubber",.012,rotation(x=8))
            p.block((s*TRACK,.597,z+.476),(.281,.051,.041),"steel",.006)
            for dx in (-.086,.086):
                p.stud((s*TRACK+dx,.597,z+.491),(0,0,1),.011,"hub")
    for z in (-1.991,-.56,.506,1.986):
        p.block((0,.596,z),(.981,.107,.079),"sill",.007)
    for s in SIDES:
        p.rounded((s*.597,.566,-.02),(.407,.248,.835),"sill",.041)
        for z in (-.312,.272):
            p.block((s*.59,.459,z),(.426,.061,.041),"steel",.006)
    p.tube([(.236,.548,-1.349),(.26,.401,-.604),(.24,.389,.484),
            (.245,.545,REAR),(.279,.44,1.641),(.612,.414,2.079)],.025,"steel",10)
    p.pipe((.58,.415,2.037),(.626,.413,2.098),.028,"alloy",cap="night",n=12)


def running(m):
    p = m.body
    for s,tag in zip(SIDES,"LR"):
        p.block((s*.334,.527,-.015),(.086,.126,3.988),"sill",.01)
        m.hit("Track"+tag,(s*TRACK,RADIUS,FRONT+1.15),(.225,RADIUS*2,2.3+2*RADIUS))
    for j,z in enumerate((FRONT,REAR)):
        p.pipe((-TRACK,RADIUS,z),(TRACK,RADIUS,z),.056,"sill",n=14)
        for s in SIDES:
            wheel(m.joint(f"Wheel{int(s>0)}{j}",(s*TRACK,RADIUS,z)),s)
            p.rounded((s*.636,.932,z),(.533,.052,.916),"panel",.018)
    p.block((0,FLOOR-.045,-.024),(.782,.09,4.048),"sill",.014)
    for z,d in ((-1.837,.426),(-.035,1.411),(1.784,.438)):
        p.block((0,FLOOR-.045,z),(1.87,.09,d),"panel",.019)
    p.rounded((0,.617,-END+.115),(1.801,.123,.23),"trim",.022,cut=.095)
    for s in SIDES:
        p.rounded((s*.654,.595,END-.093),(.547,.116,.186),"trim",.019)
    underside(m.parts["Detail"])
    m.hit("Engine",(0,.787,-1.198),(.774,.819,1.169))


def nose(m):
    # The cab is forward of the axle. The windscreen rakes back above a
    # convex steel nose rather than a separate projecting bonnet.
    p = m.body
    p.hull([(.59,1.731,.244,.079,0,-1.931),(.806,1.846,.277,.089,0,-1.967),
            (1.092,1.88,.275,.113,0,-1.972),(1.238,1.883,.222,.098,0,-1.938),
            (1.307,1.877,.187,.079,0,-1.909),(BELT,1.852,.149,.063,0,-1.879)],"hull")
    p.block((0,1.59,-1.803),(1.634,.049,.551),"glass",.049,rotation(x=-65))
    for s in SIDES:
        p.bar((s*.844,1.319,-1.923),(s*.826,1.884,-1.651),.108,.109,"hull",.025)
        # Fold the pillar around to the door reveal. The inner return runs
        # behind the leading edge of the opening leaf up to the roof gutter.
        foot = [(.838,-1.934),(.905,-1.881),(.916,-1.832),(.916,-1.781),
                (.845,-1.781),(.845,-1.751),(.809,-1.751),(.809,-1.898)]
        header = [(.813,-1.681),(.874,-1.633),(.901,-1.571),(.907,-1.525),
                  (.845,-1.525),(.845,-1.495),(.785,-1.495),(.785,-1.627)]
        p.sweep([[(s*x,y,z) for x,z in profile[::s]]
                 for y,profile in ((BELT-.014,foot),(1.867,header))],"hull")
        p.lathe((s*.543,1.018,-2.052),(s*.543,1.018,-2.133),
                [(0,.143),(.47,.136),(.79,.115),(1,.102)],"hull",32)
        p.pipe((s*.638,.796,-2.074),(s*.638,.796,-2.125),.062,"silver",cap="amber",n=18)
    p.hull([(.683,.816,.034,.01,0,-2.094),(.927,.582,.042,.01,0,-2.106)],"seal")
    p.rounded((0,1.04,-2.115),(.446,.119,.024),"seal",.011)
    front_trim(m.parts["Detail"])


def front_trim(p):
    p.rounded((0,1.04,-2.128),(.424,.097,.012),"panel",.005)
    # Sloped shoulders around the radiator, mesh recessed behind the bars.
    border = [(-.395,.68,-2.103),(-.302,.9,-2.124),(-.265,.927,-2.124),
              (.265,.927,-2.124),(.302,.9,-2.124),(.395,.68,-2.103)]
    p.tube(border,.016,"seal",8)
    for i in range(7):
        y = .705+.031*i
        p.block((0,y,-2.116-.002*i),(.759-.026*i,.01,.018),"steel",.003)
    for i in range(-4,5):
        x = i*.067
        p.bar((x,.68,-2.106),(x,.911,-2.12),.009,.013,"trim")
    p.rounded((.056,.647,-2.17),(.479,.095,.019),"lens",.008)
    for s in SIDES:
        for r,z,key in ((.096,-2.129,"seal"),(.087,-2.137,"steel"),(.077,-2.144,"silver")):
            p.ring((s*.543,1.018,z),r,.008,key,rotation(x=90),28)
        p.lathe((s*.543,1.018,-2.129),(s*.543,1.018,-2.157),
                [(0,.086),(.51,.081),(.872,.056),(.99,.034),(1,.016)],"reflector",28,top="lamp")
        for i in range(-3,4):
            x = s*.543+.018*i
            p.block((x,1.018,-2.151+.002*abs(i)),(.003,.101-.009*abs(i),.011),"lens",.001)
        p.ring((s*.638,.796,-2.124),.055,.006,"seal",rotation(x=90),20)
        p.bulb((s*.638,.796,-2.124),(.049,.049,.024),"lens",16,7)
        p.stud((s*.197+.056,.647,-2.175),(0,0,-1),.006,"steel")
        p.rounded((s*.67,.619,-2.159),(.084,.124,.044),"seal",.012)
        p.bar((s*.329,.556,-1.943),(s*.427,.611,-2.091),.066,.062,"frame")
        p.ring((s*.447,.537,-2.097),.043,.014,"alloy",rotation(z=90),16)
        # Turn the stepped corner of the cowl into the narrow front door jamb.
        p.hull([(.557,.118,.151,.018,s*.848,-1.894),
                (.707,.159,.178,.043,s*.862,-1.904),
                (1.102,.141,.182,.047,s*.876,-1.906),
                (1.292,.117,.131,.034,s*.881,-1.877),
                (BELT,.116,.11,.019,s*.871,-1.866)],"hull")
        for y in (.661,1.192):
            p.rounded((s*.93,y,-1.845),(.074,.042,.076),"panel",.008)
            p.pipe((s*.968,y-.034,-1.81),(s*.968,y+.034,-1.81),.015,"steel")
        p.tube([(s*.876,1.314,-1.891),(s*.891,1.406,-1.854),
                (s*.851,1.834,-1.645),(s*.823,1.864,-1.634)],.026,"panel",8)
    # Glass and return share the same 25-degree rake, including the lock strip.
    centre = Vector((0,1.59,-1.803))
    for w,h,r,t,key in ((1.654,.578,.029,.021,"hull"),(1.592,.52,.017,.031,"seal")):
        gasket = [centre+rotation(x=-65)@Vector((x,t,y)) for x,y in octagon(w,h,.048)]
        p.tube(gasket+gasket[:1],r,key,10)
    for x in (-.384,.384):
        p.pipe((x+.161,1.298,-1.956),(x+.161,1.344,-1.988),.022,"seal",n=10)
        p.tube([(x+.161,1.332,-1.985),(x+.145,1.366,-1.979),
                (x-.028,1.452,-1.932)],(.014,.011,.008),"trim",8)
        p.bar((x-.297,1.469,-1.907),(x+.201,1.427,-1.928),.014,.016,"seal")
        p.tube([(x-.21,1.461,-1.914),(x-.157,1.46,-1.921),
                (x-.028,1.452,-1.932),(x+.144,1.433,-1.932)],.006,"trim")


def roof(m):
    p = m.body
    p.hull([(1.853,1.742,3.657,.16,0,.151),(1.893,1.761,3.676,.176,0,.151),
            (1.954,1.662,3.586,.208,0,.15),(2.012,1.399,3.401,.217,0,.152),
            (2.051,1.046,3.214,.239,0,.15),(2.064,.774,3.044,.194,0,.152)],"hull")
    d = m.parts["Detail"]
    lip = [(x,1.869,z+.151) for x,z in octagon(1.783,3.704,.113)]
    d.tube(lip+lip[:1],.017,"panel",10)
    for s in SIDES:
        x = s*.504
        d.rounded((s*.774,1.874,-1.558),(.207,.048,.316),"hull",.018,cut=.092)
        d.pipe((x,2.001,-1.338),(x,2.077,-1.338),.096,"seal",n=24)
        d.pipe((x,2.061,-1.338),(x,2.088,-1.338),.092,"steel",n=24)
        d.lathe((x,2.082,-1.338),(x,2.194,-1.338),[(0,.077),(.78,.069),(.952,.064),(1,.057)],"blue",24)
        d.ring((x,2.104,-1.338),.075,.005,"blue",n=24)
        for i in range(6):
            z = -.747+.454*i
            d.tube([(s*.876,1.886,z),(s*.812,1.957,z),(s*.704,2.002,z),
                    (s*.54,2.04,z)],.013,"panel",8)
        d.tube([(s*.298,2.056,-.971),(s*.298,2.069,-.857),
                (s*.298,2.069,1.27),(s*.298,2.055,1.357)],.009,"panel",8)
    # Swivelling roof inspection lamp between the paired beacon bases.
    d.pipe((0,1.949,-1.537),(0,2.113,-1.537),.034,"alloy",n=12)
    d.lathe((0,2.136,-1.46),(0,2.136,-1.603),[(0,.04),(.24,.075),
            (.64,.087),(1,.085)],"hull",24,top="lamp")
    d.ring((0,2.136,-1.604),.081,.008,"steel",rotation(x=90),24)
    d.aid((0,2.063,.327),(0,1,0),.55,.47)
    m.joint("RoofLight",(.504,2.168,-1.338))


def saloon_window(p,s,z,w,blind=False):
    # Stepped profiles keep the gasket and sliding pane on the inward rake
    # of the upper body, including around all four radiused corners.
    def point(a,h,offset):
        return (s*(.911-.16*h+offset),1.59+h,z+a)
    window = octagon(w,.404,.048)
    p.sweep([[point(a,h,t) for a,h in window] for t in ((-.099,.014) if s>0 else (.014,-.099))],
            "panel" if blind else "glass")
    for offset in (.012,-.098):
        edge = [point(a,h,offset) for a,h in window]
        p.tube(edge+edge[:1],.017,"hull" if blind else "seal",8)
    if not blind:
        p.bar(point(w*.163,-.193,.018),point(w*.163,.193,.018),.019,.021,"trim",.003)
        p.bar(point(-w*.397,-.183,.016),point(w*.406,-.183,.016),.016,.016,"seal")


def handle(p,s,z):
    p.rounded((s*.962,1.219,z),(.028,.057,.146),"seal",.011)
    p.rounded((s*.982,1.221,z),(.027,.027,.154),"steel",.009)
    p.pipe((s*.951,1.172,z+.042),(s*.976,1.172,z+.042),.012,"steel",cap="ink")


def cab_door(p,s):
    edge = [(s*.927,y,z) for z,y in ((-1.651,1.389),(-.994,1.389),(-.953,1.426),
            (-.953,1.754),(-.992,1.792),(-1.456,1.792),(-1.503,1.77),(-1.683,1.425))]
    p.tube(edge+edge[:1],.017,"seal",8)
    p.block((s*.932,1.588,-1.384),(.021,.412,.018),"trim",.005)
    p.bar((s*.939,1.391,-1.579),(s*.939,1.391,-1.034),.018,.021,"steel")
    handle(p,s,-1.017)
    p.block((s*.948,1.338,-1.327),(.023,.026,.833),"panel",.006)
    p.rounded((s*.852,1.134,-1.324),(.054,.346,.73),"vinyl",.018)
    p.rounded((s*.801,1.183,-1.349),(.111,.046,.202),"seat",.014)
    for y in (.661,1.192):
        p.block((s*.953,y,-1.777),(.039,.042,.071),"panel",.007)
        p.stud((s*.971,y,-1.773),(s,0,0),.009,"steel")
    p.rounded((s*.951,1.349,-1.522),(.044,.109,.066),"seal",.012)
    p.pipe((s*.958,1.349,-1.526),(s*1.107,1.383,-1.631),.016,"steel")
    p.rounded((s*1.101,1.48,-1.608),(.126,.19,.012),"glass",.005)
    p.tube([(s*.952,y,z) for z,y in ((-1.782,.581),(-1.629,.582),(-1.555,.803),
            (-1.401,.924),(-.919,.924))],.012,"panel",8)


def sides(m):
    p = m.body
    for s,tag in zip(SIDES,"LR"):
        # The right-hand saloon door has no matching opening on the left.
        door = m.joint("CabDoor"+tag,(s*.968,1.202,-1.81))
        section(door,s,.874,.957,[(-1.793,.573),(-1.634,.573),(-1.563,.797),
                (-1.409,.923),(-.894,.923),(-.894,BELT),(-1.792,BELT)],"hull")
        section(door,s,.856,.919,[(-1.776,BELT-.014),(-.895,BELT-.014),
                (-.895,1.845),(-1.531,1.845)],"hull")
        section(door,s,.846,.929,[(-1.69,1.387),(-.954,1.387),(-.954,1.792),(-1.494,1.792)],"glass")
        door.rounded((s*1.101,1.48,-1.642),(.145,.213,.063),"trim",.024)
        cab_door(door,s)
        # Seals on the frame close the hinge line and both edges of the saloon door.
        p.block((s*.861,.957,-1.8),(.02,.768,.064),"rubber")
        for z in (-.386,.513):
            p.bar((s*.867,.47,z),(s*.867,1.32,z),.02,.06,"rubber")
            p.bar((s*.846,1.32,z),(s*.781,1.861,z),.02,.06,"rubber")
        section(p,s,.877,.966,[(-.881,.922),(-.749,.899),(-.672,.462),
                (-.396,.462),(-.396,BELT),(-.881,BELT)],"hull")
        panel = m.joint("SideDoorR",(.969,1.174,-.381)) if s>0 else p
        panel.rounded((s*.926,.898,.068),(.088,.88,.888),"hull",.018)
        # The pressed lip follows both rounded shoulders of the opening.
        arch = [(.672,.46),(.743,.824),(.754,.852),(.769,.875),(.79,.889),(.818,.894),
                (1.422,.894),(1.448,.89),(1.469,.876),(1.484,.852),(1.494,.823),(1.554,.491)]
        section(p,s,.878,.966,[(.525,.46),*arch,(1.971,.566),(1.971,BELT),(.525,BELT)],"hull")
        for part,z0,z1 in ((p,-.882,-.396),(panel,-.376,.501),(p,.525,1.951)):
            part.hull([(1.323,.096,z1-z0,.017,s*.906,(z1+z0)/2),
                       (1.861,.076,z1-z0,.015,s*.83,(z1+z0)/2)],"hull")
            part.rounded((s*.96,1.333,(z1+z0)/2),(.018,.035,z1-z0-.01),"panel",.007)
        saloon_window(panel,s,.059,.767)
        saloon_window(p,s,.988,.797)
        saloon_window(p,s,1.692,.376,blind=True)
        d = m.parts["Detail"]
        d.aid((s*.91,1.593,-.642),(s*.988,.158,0),.293,.25)
        d.pipe((s*.892,1.788,-.829),(s*.925,1.788,-.829),.035,"steel",cap="amber",n=14)
        d.rounded((s*.962,.866,-.578),(.023,.169,.109),"panel",.009)
        d.pipe((s*.966,.846,-.578),(s*.99,.846,-.578),.038,"seal",cap="alloy",n=14)
        d.tube([(s*.963,y+.006,z) for z,y in arch],.012,"panel",8)
        if s>0:
            handle(panel,s,.366)
            panel.rounded((.883,1.066,.062),(.038,.389,.812),"vinyl",.014)
            for h in (.678,1.19):
                d.block((.961,h,-.422),(.044,.054,.083),"panel",.007)
                d.pipe((.969,h-.033,-.381),(.969,h+.033,-.381),.015,"steel")
                panel.block((.967,h,-.352),(.029,.053,.061),"panel",.005)
            for i in range(6):
                d.block((.967,1.124+i*.022,-.585),(.013,.01,.126),"trim",.002)
            d.rounded((.815,.434,.073),(.281,.044,.814),"sill",.01)
            for z in (-.193,.339):
                d.block((.738,.568,z),(.081,.283,.053),"frame",.007)
        else:
            d.bar((s*.951,.532,-.623),(s*.951,.532,.561),.04,.018,"panel",.006)


def rear(m):
    p = m.body
    for s,tag in zip(SIDES,"LR"):
        p.hull([(.609,.19,.207,.04,s*.823,1.987),(1.319,.246,.211,.06,s*.837,2.003),
                (1.852,.179,.149,.049,s*.786,1.909)],"hull")
        door = m.joint("Door"+tag,(s*.726,1.292,2.113))
        door.hull([(.741,.695,.08,.019,s*.356,2.055),(BELT,.696,.092,.019,s*.356,2.058),
                   (1.846,.652,.079,.013,s*.342,1.963)],"hull")
        # Leave space for the bevel at the centre as each leaf turns out.
        rake = rotation(x=-10.5)
        for face in SIDES:
            center = Vector((s*.336,1.611,2.007+face*.045))
            door.block(center,(.544,.029,.319),"glass",.037,rotation(x=79.5))
            gasket = [center+rake@Vector((x,y,face*.011)) for x,y in octagon(.544,.319,.036)]
            door.tube(gasket+gasket[:1],.016,"seal",8)
        door.rounded((s*.354,1.045,2.018),(.589,.486,.03),"vinyl",.014)
        door.rounded((s*.356,1.327,2.103),(.664,.037,.015),"panel",.006)
        for h,z in ((.932,2.091),(1.713,2.008)):
            p.block((s*.749,h,z),(.09,.061,.071),"panel",.009)
            p.pipe((s*.726,h,z),(s*.726,h,2.113),.018,"steel",n=12)
            p.pipe((s*.726,h-.044,2.113),(s*.726,h+.044,2.113),.017,"steel",n=12)
            door.bar((s*.615,h,z),(s*.726,h,2.113),.021,.048,"panel",.004)
        if s<0:
            door.rounded((-.094,1.216,2.109),(.142,.047,.034),"steel",.009)
            door.aid((-.339,1.019,2.098),(0,-.015,1),.286,.236)
        else:
            door.rounded((.353,.829,2.095),(.421,.118,.023),"seal",.009)
            door.block((.353,.829,2.108),(.398,.094,.009),"reflector",.004)
            door.rounded((.353,.923,2.098),(.139,.052,.059),"hull",.013)
        p.rounded((s*.833,.943,2.117),(.109,.251,.041),"trim",.014)
        p.rounded((s*.833,.969,2.141),(.085,.132,.026),"red",.011)
        p.rounded((s*.833,.869,2.143),(.083,.053,.022),"amber",.009)
        p.pipe((s*.831,.759,2.086),(s*.831,.759,2.121),.039,"trim",cap="red",n=16)
        p.block((s*.318,.593,2.048),(.068,.091,.156),"frame",.009)
        p.pipe((s*.29,.571,2.122),(s*.371,.571,2.122),.024,"steel",n=12)
    p.rounded((0,.692,2.046),(1.529,.077,.136),"steel",.009)
    step = m.joint("Step_Detail",(0,.571,2.122))
    step.rounded((0,.444,2.122),(.566,.245,.031),"steel",.009)
    step.pipe((-.313,.571,2.122),(.313,.571,2.122),.018,"frame",n=12)
    for i in range(5):
        step.block((0,.348+.042*i,2.138),(.532,.019,.016),"grip",.005)
    m.joint("TailLight",(.833,.973,2.158))
    m.joint("LoadingLight",(.833,.869,2.158))


def driving_compartment(m,p):
    p.rounded((0,1.267,-.66),(1.755,.998,.053),"panel",.016)
    p.rounded((0,1.773,-.659),(1.665,.201,.06),"panel",.012)
    p.rounded((0,1.542,-.627),(.675,.302,.044),"seal",.018)
    p.rounded((0,1.542,-.606),(.625,.256,.013),"glass",.006)
    p.rounded((0,.975,-1.286),(.601,.437,.845),"seat",.066)
    p.rounded((0,1.189,-1.286),(.528,.082,.782),"vinyl",.038)
    p.rounded((0,1.219,-1.853),(1.694,.172,.209),"panel",.041)
    p.pipe((-.57,1.231,-1.891),(-.57,1.231,-1.728),.108,"trim",cap="ink",n=18)
    center = Vector((-.58,1.331,-1.531))
    p.pipe((-.58,1.17,-1.813),center,.031,"seal",n=12)
    p.ring(center,.193,.016,"seal",rotation(x=46),28)
    for x,z in circle(3):
        p.bar(center,center+rotation(x=46)@Vector((x*.191,0,z*.191)),.026,.018,"trim")
    p.pipe((-.267,1.077,-1.386),(-.301,1.321,-1.282),.014,"steel")
    p.bulb((-.301,1.321,-1.282),(.029,.034,.029),"seal")
    for s,tag in zip(SIDES,("SeatDriver","SeatCabR")):
        p.rounded((s*.57,.937,-1.139),(.376,.115,.407),"sill",.027)
        p.rounded((s*.57,1.041,-1.139),(.462,.145,.454),"vinyl",.045)
        p.rounded((s*.57,1.297,-.919),(.456,.568,.109),"vinyl",.032,rotation(x=6))
        p.rounded((s*.57,1.59,-.889),(.265,.175,.1),"vinyl",.034)
        p.tube([(s*.77,1.333,-1.861),(s*.748,1.386,-1.806),
                (s*.748,1.614,-1.7),(s*.798,1.664,-1.713)],.013,"trim",8)
        m.joint(tag,(s*.57,1.113,-1.139))


def patients(m):
    p = m.parts["Detail"]
    driving_compartment(m,p)
    # Keep a clear central aisle to the deployed step. The second litter
    # stows on the left wall so the right-hand service door remains usable.
    p.rounded((0,.767,.674),(.733,.03,2.638),"piping",.009)
    for i in range(-4,5):
        p.block((i*.075,.782,.677),(.012,.008,2.568),"grip",.002)
    p.rounded((-.591,1.024,.709),(.524,.105,2.107),"linen",.039)
    p.rounded((-.591,1.093,-.159),(.412,.055,.284),"pad",.024)
    p.rounded((.636,1.052,1.274),(.463,.096,1.349),"vinyl",.036)
    p.rounded((.829,1.205,1.277),(.09,.299,1.347),"pad",.032,rotation(z=8))
    for x in (-.844,-.33):
        p.pipe((x,.984,-.446),(x,.984,1.869),.022,"steel",n=12)
        for z in (-.416,1.848):
            p.pipe((x,.984,z-.061),(x,.984,z+.061),.025,"grip",n=12)
    for z in (-.224,.387,1.751):
        p.block((-.59,.958,z),(.542,.05,.058),"steel",.01)
        p.bar((-.58,.778,z),(-.58,.963,z),.062,.051,"steel")
    for z in (.721,1.666):
        p.rounded((.637,.903,z),(.412,.206,.124),"panel",.021)
        p.pipe((.405,.986,z),(.848,.986,z),.031,"steel")
    for z in (.273,1.417):
        p.rounded((-.59,1.077,z),(.511,.014,.061),"web",.005)
        p.rounded((-.401,1.083,z),(.073,.021,.072),"steel",.005)
    p.rounded((-.854,1.413,.712),(.066,.488,2.076),"pad",.023)
    for y in (1.176,1.648):
        p.pipe((-.813,y,-.398),(-.813,y,1.823),.021,"silver",n=12)
    for z in (-.167,1.557):
        p.tube([(-.903,1.141,z),(-.794,1.16,z),(-.794,1.654,z),
                (-.874,1.699,z)],.019,"web")
    # Small medical cabinet, cylinder clamps, overhead lamp and side rail.
    p.rounded((.342,1.197,-.52),(.47,.52,.222),"panel",.024)
    for i in range(3):
        p.rounded((.342,1.038+i*.16,-.407),(.426,.137,.028),"linen",.012)
        p.handle((.341,1.038+i*.16,-.396),.105,.026,.008,"steel",rotation(x=90))
    p.lathe((.696,.774,-.487),(.696,1.371,-.487),[(0,.091),(.881,.091),
            (.936,.07),(.967,.034),(1,.029)],"pad",16)
    for y in (.91,1.26):
        p.pipe((.696,y,-.611),(.696,y,-.514),.046,"trim")
        p.ring((.696,y,-.487),.092,.014,"steel",n=18)
    p.rounded((0,1.861,.644),(.256,.071,.588),"panel",.019)
    p.rounded((0,1.819,.644),(.198,.025,.507),"lamp",.009)
    p.tube([(.699,1.874,-.419),(.699,1.753,-.353),(.699,1.753,1.554),
            (.699,1.873,1.614)],.013,"silver",10)
    m.joint("SeatMedic",(-.594,1.092,-.198))
    for i,(x,z) in enumerate(((-.597,.409),(-.597,1.009),(.623,.917),(.623,1.576))):
        m.joint("SeatPassenger"+str(i),(x,1.109,z))


def uaz396295():
    m = Assembly("RivalAmbulance",PAINT,screen=(.817,1.33,1.851))
    m.joint("Detail")
    running(m)
    nose(m)
    roof(m)
    sides(m)
    rear(m)
    patients(m)
    m.hit("Hull",(0,1.268,.065),(1.885,1.482,3.994))
    breach(m,(.114,1.292,-1.789),.354)
    debris(m,.929,1.954)
    return m


def master():
    uaz396295().build(dust=.29,service=.55,
                 wear=[((0,-1.991,.777),(1.849,4.21,4.35)),
                       ((.917,-.078,.533),(4.78,2.71,4.46))],
                 exhaust=((.616,-2.083,.419),(6.,5.,4.)))
