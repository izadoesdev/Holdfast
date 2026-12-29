"""Russian 2B5 BM-21 Grad on the petrol Ural-375D. Field metres, nose -Z.

Roster dimensions 7.35 x 2.69 x 2.85 m and 40 launch tubes.
https://weaponsystems.net/system/806-BM-21%2BGrad
3 m tubes. The cab sets the height at 2.68 m with the pack level.
Travel height is 3.09 m, raised 4.35 m.
https://ria.ru/20080813/150330804.html
https://web.archive.org/web/2020id_/http://army.lv/ru/bm-21/harakteristiki/741/193
Front, rear, side and plan. Wheelbase, gauge, bumper overhang, shorter
bonnet, trunnion below the pack, spare, steps and rear platform.
https://modelist-konstruktor.com/img/2387/2.jpg
https://missilery.info/files/m/grad/bm-21.gif
https://aviaros.narod.ru/ural-375d.htm
Common 14.00-20 Ural service tyre and wheel hardware.
https://www.sibtyre.ru/catalog/product/1426/
Walkaround photos for the wing, cab, tube collars and folded sight.
https://commons.wikimedia.org/wiki/File:Rocket_launcher_BM-21_%22Grad%22_on_Ural-375D_chassis.jpg
https://commons.wikimedia.org/wiki/File:Wyrzutnia_rakietowa_BM-21_Grad_na_podwoziu_Ural-375D.jpg
https://commons.wikimedia.org/wiki/File:Wyrzutnia_rakiet_BM-21_Grad_na_podwoziu_Ural-375D,_widok_z_ty%C5%82u_(2).jpg
https://www.kskdivniy.ru/upload/photos/1432633058.jpg
https://photo.weaponsystems.net/image/s-carousel/n-ar_mrl_bm21_p07.jpg/--/img/ws/ar_mrl_bm21_p07.jpg

The chassis is centred between the bumper and the towing eye. Width
includes the mirrors. The rack is level in bind pose. Trunnion position,
spacing, seat positions and offsets are estimated from the projections.
With these offsets the roster height is near +6 degrees, travel +11.5.
Tube order is for game animation, upper left to lower right by rows.
"""
from math import cos, radians, sin

from armour import Assembly, OLIVE_DECK, SIDES, Vector, breach, circle, debris, rotation
from mesh import octagon
from ural4320 import RADIUS, side_plate, tyre


FRONT,REAR = -3.675,3.675
AXLES = (FRONT+1.276,FRONT+1.276+3.525,FRONT+1.276+3.525+1.4)
GAUGE = 1.
PAN = (0,1.495,2.02)
PIVOT = (0,1.735,2.91)
TIP = (0,2.3,.318)
BACK = TIP[2]+3.
PITCH = .146


def chassis(m):
    p = m.body
    d = m.parts["Detail"]
    bogie = (AXLES[1]+AXLES[2])/2
    for s,tag in zip(SIDES,"LR"):
        p.rounded((s*.371,1.006,-.04),(.114,.242,6.972),"hub",.014)
        for i,z in enumerate(AXLES):
            part = m.joint(f"Wheel{int(s>0)}{i}",(s*GAUGE,RADIUS,z))
            tyre(part,part.pivot,rotation(y=180 if s<0 else 0),s)
        m.hit("Track"+tag,(s*GAUGE,RADIUS,(AXLES[0]+AXLES[-1])/2),
              (.39,2*RADIUS,AXLES[-1]-AXLES[0]+2*RADIUS))
        # Front leaf springs and the equaliser suspended between the two
        # rear axles. The 375 frame ends just behind the second mudguard.
        for z,span,sign in ((AXLES[0],.785,1),(bogie,.749,-1)):
            for i in range(5):
                length = span-.061*i
                y = .816-i*.016
                curve = [(y+sign*.083*(j/3)**2,z+length*j/3) for j in range(-3,4)]
                side_plate(d,s*.437,.084,curve+[(h+.016,u) for h,u in curve[::-1]],"alloy")
        for z in (AXLES[0]-.782,AXLES[0]+.782,bogie):
            d.rounded((s*.426,.929,z),(.14,.28,.13),"armor",.017)
            d.stud((s*.493,.846,z),(s,0,0),.033,"steel")
        d.pipe((s*.357,.769,bogie),(s*.598,.769,bogie),.125,"frame",cap="alloy",n=18)
        for i,z in enumerate(AXLES):
            d.pipe((s*.636,RADIUS,z),(s*.769,RADIUS,z),.136,"hub",n=16)
            d.bar((s*.398,.983,z+(.248 if i!=2 else -.248)),(s*.48,RADIUS,z),
                  .064,.066,"alloy")
            for j in SIDES:
                d.tube([(s*.445,.813,z+j*.119),(s*.445,.558,z+j*.105),
                        (s*.445,.519,z+j*.059)],.013,"steel")
    for z in AXLES:
        p.pipe((-.859,RADIUS,z),(.859,RADIUS,z),.101,"frame",n=14)
        p.bulb((0,RADIUS,z),(.245,.224,.251),"hub",16,8)
        d.rounded((0,.989,z),(.848,.133,.16),"frame",.013)
    p.rounded((0,.815,-.739),(.515,.473,.447),"frame",.049)
    for a,b in (((0,.649,AXLES[0]),(0,.813,-.893)),((0,.804,-.542),(0,.64,AXLES[1])),
                ((0,.641,AXLES[1]),(0,.64,AXLES[2]))):
        d.pipe(a,b,.071,"alloy",n=12)
    # Port tank and its steel slings, starboard battery box and bracing.
    p.rounded((-.802,.919,-.237),(.61,.519,1.035),"armor",.058)
    p.rounded((.811,.914,.109),(.666,.553,.761),"armor",.026)
    for z in (-.68,.176):
        d.rounded((-.795,.914,z),(.666,.568,.068),"frame",.019)
        d.bar((-.414,.982,z),(-.881,.625,z),.057,.069,"alloy")
        d.rounded((-.799,.627,z),(.64,.046,.069),"hub",.01)
    d.pipe((-.941,1.156,-.497),(-.941,1.224,-.497),.071,"armor",cap="hub",n=16)
    for j in SIDES:
        d.bar((1.148,.701,.11+j*.294),(1.148,1.125,.11-j*.294),.032,.023,"panel")
        d.rounded((1.145,1.137,.109+j*.246),(.024,.073,.064),"steel",.005)
    # Exhaust exits alongside the front bumper under the right wing.
    d.pipe((.451,.765,-2.576),(.451,.765,-3.32),.127,"frame",n=16)
    d.tube([(.438,.754,-3.291),(.509,.644,-3.382),(.841,.642,-3.38),
            (1.087,.686,-3.338)],.066,"alloy",10)
    d.lathe((1.062,.686,-3.338),(1.207,.697,-3.319),[(0,.066),(.95,.071),
            (1,.071),(1,.06),(.321,.06)],"steel",16,top="night")


def nose(m):
    p = m.body
    d = m.parts["Detail"]
    # Short petrol bonnet and vertical grille. The 4320's long diesel
    # bonnet and cylindrical air cleaner do not fit this cowl.
    p.hull([(.988,.775,1.596,.058,0,-2.674),(1.469,.913,1.724,.061,0,-2.686),
            (1.623,1.062,1.653,.042,0,-2.689)],"armor")
    def profile(z,w,h):
        return [(x,y,z) for x,y in ((-w,1.492),(-w,h-.105),(-w*.941,h-.056),
                (-w*.814,h-.023),(-w*.526,h-.006),(0,h),(w*.526,h-.006),
                (w*.814,h-.023),(w*.941,h-.056),(w,h-.105),(w,1.492))]
    p.sweep([profile(-3.531,.476,1.763),profile(-3.466,.511,1.826),
             profile(-3.162,.568,1.898),profile(-2.732,.617,1.966),
             profile(-2.216,.672,2.004),profile(-1.997,.683,2.006)],"hull")
    p.rounded((0,1.416,-3.476),(1.008,.722,.168),"hull",.056)
    p.rounded((0,1.408,-3.556),(.892,.632,.059),"night",.018)
    for i in range(-8,9):
        d.block((i*.048,1.404,-3.594),(.009,.588,.019),"frame")
    for i in range(-3,4):
        side_plate(p,i*.117,.026,[(1.096,-3.575),(1.096,-3.627),(1.619,-3.627),
                   (1.68,-3.612),(1.738,-3.561),(1.69,-3.55),(1.624,-3.576)],"hull")
    d.rounded((0,1.699,-3.585),(.887,.045,.049),"hull",.008,rotation(x=32))
    for y in (1.169,1.406,1.635):
        d.bar((-.427,y,-3.607),(.427,y,-3.607),.021,.02,"frame")
    d.tube([(0,1.761,-3.531),(0,1.831,-3.466),(0,1.902,-3.162),
            (0,1.97,-2.732),(0,2.008,-2.216),(0,2.01,-1.997)],.007,"panel",8)
    p.rounded((0,.993,FRONT+.085),(2.216,.215,.17),"frame",.012)
    for s in SIDES:
        # Rolled wing over each lamp and the swept inner skirt. The outer
        # tread stays visible inside the wheel opening.
        wing = [(1.45,-3.475),(1.461,-2.24),(1.436,-2.124),(1.349,-2.033),
                (.757,-1.644),(.805,-1.592),(1.424,-1.974),
                (1.494,-2.078),(1.524,-2.212),(1.521,-3.475)]
        side_plate(p,s*.883,.632,wing,"hull")
        side_plate(p,s*.602,.13,[(1.028,-3.4),(1.077,-2.939),(1.279,-2.482),
                   (1.303,-2.18),(1.135,-1.938),(1.439,-2.087),(1.496,-3.398)],"armor")
        d.tube([(s*1.193,y,z) for y,z in wing[5:]],.014,"panel",8)
        p.rounded((s*.861,1.279,-3.293),(.539,.411,.205),"armor",.053)
        d.pipe((s*.816,1.271,-3.352),(s*.816,1.271,-3.431),.121,"hub",cap="silver",n=24)
        d.bulb((s*.816,1.271,-3.435),(.096,.096,.029),"lamp",20,7)
        d.ring((s*.816,1.271,-3.441),.106,.013,"armor",rotation(x=90),24)
        d.pipe((s*1.027,1.349,-3.357),(s*1.027,1.349,-3.426),.052,"hub",cap="amber",n=16)
        for i in (-1,0,1):
            x = s*(.816+.095*i)
            d.tube([(x,1.087,-3.412),(x,1.135,-3.486),
                    (x,1.396,-3.486),(x,1.455,-3.441)],.009,"frame",7)
        for y in (1.179,1.323):
            d.pipe((s*.66,y,-3.485),(s*.961,y,-3.485),.008,"frame",n=6)
        # Lifting hooks and the grille over the leading skid.
        d.tube([(s*.516,1.094,-3.539),(s*.516,1.186,-3.556),
                (s*.516,1.192,-3.631),(s*.516,1.151,-3.641)],.025,"frame",8)
        d.block((s*.408,.893,-3.451),(.183,.091,.231),"hub",.014)
        d.rounded((s*.591,1.077,-3.47),(.243,.042,.267),"armor",.011)
        for z,w in ((-3.266,.552),(-2.171,.674)):
            d.rounded((s*w,1.703,z),(.042,.083,.05),"armor",.007)
            d.pipe((s*(w+.021),1.588,z),(s*(w+.027),1.753,z),.011,"alloy",n=8)
        for i in range(7):
            z = -2.985+.11*i
            x = .592+.013*i
            d.rounded((s*x,1.638,z),(.028,.114,.081),"coal",.007,rotation(y=s*7))
            d.rounded((s*(x+.013),1.641,z+.015),(.023,.126,.069),"hull",.006,rotation(y=-s*13))
        d.tube([(s*.519,1.724,-3.442),(s*.572,1.752,-3.161),
                (s*.62,1.774,-2.731),(s*.681,1.802,-2.062)],.009,"armor",6)
    for i in range(-5,6):
        x = i*.124
        d.bar((x,.938,-3.552),(x,.615,-3.198),.037,.035,"armor",.005)
    for y,z in ((.751,-3.345),(.627,-3.215)):
        d.pipe((-.656,y,z),(.656,y,z),.018,"hub",n=10)
    m.hit("Engine",(0,1.442,-2.817),(1.212,1.041,1.623))


def cab(m):
    p = m.body
    d = m.parts["Detail"]
    # Steel 375D cab, split windscreen with a narrow centre post, rear
    # corner radii and a shallow crown pressed into the roof.
    p.rounded((0,1.219,-1.378),(1.765,.161,1.321),"armor",.038)
    p.rounded((0,1.866,-.749),(1.81,1.362,.116),"hull",.054)
    p.hull([(2.514,1.852,1.211,.105,0,-1.328),(2.552,1.927,1.318,.116,0,-1.346),
            (2.613,1.847,1.259,.148,0,-1.346),(2.659,1.638,1.048,.181,0,-1.303),
            (2.68,1.281,.71,.203,0,-1.294)],"hull")
    side_plate(p,0,1.781,[(1.201,-1.865),(1.257,-2.009),(1.981,-2.065),
               (2.534,-1.936),(2.534,-1.823),(1.245,-1.823)],"hull")
    p.rounded((0,2.553,-1.941),(1.769,.05,.187),"hull",.014,rotation(x=5))
    d.rounded((0,1.901,-1.822),(1.645,.163,.244),"hub",.032)
    d.rounded((0,1.329,-1.337),(1.616,.068,.984),"rubber",.023)
    d.pipe((-.536,1.297,-1.729),(-.536,1.86,-1.506),.026,"hub",n=14)
    d.ring((-.536,1.86,-1.506),.192,.014,"ink",rotation(x=54),28)
    for a,b in circle(3):
        d.bar((-.536,1.86,-1.506),(-.536+.191*a,1.86+.154*b,-1.506-.112*b),.024,.027,"hub")
    for x,w in ((-.531,.533),(.264,.949)):
        d.rounded((x,1.467,-1.154),(w,.216,.432),"frame",.039)
        d.rounded((x,1.579,-1.162),(w+.045,.113,.461),"web",.044)
        d.rounded((x,1.849,-.899),(w+.023,.556,.119),"web",.04,rotation(x=7))
    glass = rotation(x=-77)
    for s,tag in zip(SIDES,"LR"):
        c = Vector((s*.449,2.261,-2.021))
        p.rounded(c,(.854,.063,.527),"glass",.011,glass,cut=.061)
        path = [c+glass@Vector((u,.032,v)) for u,v in octagon(.841,.522,.056)]
        d.tube(path+path[:1],.017,"ink",8)
        p.bar((s*.893,1.979,-2.069),(s*.9,2.535,-1.944),.084,.091,"hull",.018)
        p.rounded((s*.892,1.891,-.803),(.096,1.294,.112),"hull",.031)
        p.rounded((s*.898,1.866,-1.842),(.099,1.329,.078),"hull",.017)
        d.rounded((s*.467,2.259,-.692),(.566,.025,.401),"ink",.011,rotation(x=90),cut=.068)
        d.rounded((s*.467,2.259,-.678),(.514,.018,.353),"glass",.008,rotation(x=90),cut=.061)
        d.tube([(s*.843,2.552,-1.982),(s*.949,2.553,-1.874),
                (s*.952,2.549,-.799),(s*.845,2.549,-.701)],.014,"panel",8)
        d.pipe((s*.173,1.978,-2.086),(s*.173,1.981,-2.133),.023,"hub")
        d.bar((s*.173,1.988,-2.133),(s*.482,2.084,-2.111),.016,.016,"hub")
        d.bar((s*.268,2.115,-2.103),(s*.786,2.047,-2.121),.013,.018,"ink")
        # Round mirrors and the distinctive external triangular stays.
        d.tube([(s*.926,1.963,-1.866),(s*1.169,1.937,-1.877),
                (s*1.239,1.979,-1.886),(s*1.244,2.185,-1.891)],.013,"frame",8)
        d.pipe((s*1.244,2.21,-1.927),(s*1.244,2.21,-1.868),.101,"armor",cap="glass",n=28)
        d.ring((s*1.244,2.21,-1.869),.094,.007,"hub",rotation(x=90),28)
        # Steps are on the body. Entire lower shell, vent pane, latch,
        # inner lining and both handles move with the forward hinge.
        p.rounded((s*.914,.816,-1.264),(.479,.072,.898),"armor",.015)
        p.rounded((s*.788,1.004,-1.249),(.105,.373,1.017),"hub",.013)
        d.rounded((s*.966,.866,-1.229),(.318,.034,.72),"grip",.009)
        for i in range(13):
            d.block((s*.943,.889,-1.55+i*.052),(.272,.011,.014),"alloy")
        d.block((s*.966,.669,-1.638),(.451,.34,.028),"rubber",.009,rotation(x=9))
        door = m.joint("CabDoor"+tag,(s*.968,1.81,-1.813))
        side_plate(door,s*.895,.112,[(1.164,-1.761),(1.164,-.934),(1.207,-.872),
                   (1.281,-.861),(2.526,-.861),(2.526,-1.757),(2.467,-1.793),(1.229,-1.793)],"hull")
        door.rounded((s*.958,2.265,-1.318),(.467,.031,.801),"ink",.013,rotation(z=90),cut=.062)
        for face in (-1,1):
            u = s*(.895+.069*face)
            door.rounded((u,2.265,-1.318),(.425,.029,.774),"glass",.011,rotation(z=90),cut=.054)
        door.bar((s*.979,2.048,-1.513),(s*.979,2.479,-1.513),.023,.024,"hull",.005)
        door.rounded((s*.956,2.004,-1.333),(.021,.03,.881),"panel",.007)
        door.tube([(s*.956,1.854,-1.788),(s*.956,1.854,-1.454),
                   (s*.956,1.904,-1.428),(s*.956,1.904,-.873)],.011,"panel",7)
        door.pipe((s*.949,1.902,-1.047),(s*.964,1.902,-1.047),.071,"armor",n=18)
        door.tube([(s*.954,1.904,-1.039),(s*1.008,1.904,-1.039),
                   (s*1.01,1.904,-1.192),(s*.955,1.904,-1.201)],.012,"steel")
        door.rounded((s*.836,1.668,-1.333),(.027,.565,.82),"web",.012)
        door.rounded((s*.79,1.803,-1.348),(.09,.039,.266),"hub",.013)
        for h in (1.409,1.866):
            d.block((s*.949,h,-1.832),(.043,.092,.073),"armor",.007)
            door.block((s*.953,h,-1.756),(.052,.073,.107),"panel",.009)
            d.pipe((s*.968,h-.055,-1.813),(s*.968,h+.055,-1.813),.017,"hub",n=12)
        m.drains.extend([(s*.952,1.843,-1.047,.212),(s*.952,1.819,-1.74,.242)])
    d.bar((0,1.999,-2.104),(0,2.538,-1.974),.043,.056,"hull",.009)
    d.pipe((-.83,1.941,-1.973),(-.83,2.056,-1.998),.031,"hub")
    d.pipe((-.83,2.098,-1.935),(-.83,2.098,-2.117),.102,"armor",cap="lamp",n=24)
    d.ring((-.83,2.098,-2.117),.096,.009,"hub",rotation(x=90),24)
    # Narrow air intake against the passenger pillar.
    d.pipe((.886,1.538,-1.997),(.886,2.21,-1.997),.083,"armor",n=20)
    d.lathe((.886,2.139,-1.997),(.886,2.288,-1.997),
            [(0,.089),(.422,.113),(.646,.111),(.703,.132),(1,.106)],"hull",22)
    for h in (1.771,2.086):
        d.ring((.886,h,-1.997),.084,.009,"steel",n=18)
    for tag,x in (("Driver",-.531),("CabC",.027),("CabR",.521)):
        m.joint("Seat"+tag,(x,1.591,-1.155))
    # Cover the cab, transverse spare and equipment tray up to the pack.
    m.hit("Hull",(0,1.836,-.877),(1.902,1.661,2.351))
    m.hit("Bed",(0,1.154,1.747),(1.431,.548,2.969))


def platform(m):
    p = m.body
    d = m.parts["Detail"]
    # Vertical spare in a transverse cradle. Its slings terminate on the
    # forward tray and stay off the back wall of the cab.
    tyre(p,(0,1.885,-.441),rotation(y=90),1)
    p.rounded((0,1.179,-.447),(1.344,.158,.48),"armor",.019)
    d.pipe((0,1.885,-.436),(0,1.885,-.193),.093,"frame",cap="armor",n=18)
    d.pipe((-.653,1.845,-.221),(.653,1.845,-.221),.027,"armor")
    for s in SIDES:
        d.bar((s*.632,1.246,-.346),(s*.632,1.951,-.267),.053,.052,"armor")
        d.bar((s*.61,1.278,-.258),(s*.114,1.859,-.224),.042,.037,"hull")
        d.pipe((s*.65,1.849,-.316),(s*.65,1.849,-.194),.041,"hub")
        d.tube([(s*.246,1.86,-.224),(s*.246,2.321,-.254),
                (s*.246,2.452,-.301),(s*.246,2.475,-.56),(s*.246,2.331,-.61)],.021,"frame")
    p.rounded((0,1.251,.31),(2.338,.13,1.086),"hull",.015)
    p.rounded((0,1.304,2.01),(1.431,.247,2.442),"armor",.021)
    p.lathe((0,1.395,PAN[2]),PAN,[(0,.701),(.623,.698),(.71,.661),(1,.655)],"frame",48)
    for a,b in circle(24):
        d.stud((.674*a,1.456,PAN[2]+.674*b),r=.012,tile="steel")
    for s in SIDES:
        # Ribbed ready equipment boxes and perforated footing either
        # side of the turntable. No carrier body or cargo canopy.
        p.rounded((s*.885,1.448,.293),(.527,.327,1.005),"hull",.019)
        p.rounded((s*.885,1.625,.293),(.543,.05,1.024),"panel",.012)
        for i in range(-2,3):
            d.rounded((s*.886+i*.083,1.651,.293),(.029,.016,.929),"hull",.006)
        for z in (-.115,.696):
            d.rounded((s*1.153,1.571,z),(.033,.107,.079),"armor",.005)
            d.stud((s*1.165,1.544,z),(s,0,0),.012,"steel")
            d.pipe((s*1.104,1.641,z),(s*1.165,1.641,z),.017,"alloy")
            m.drains.append((s*1.149,1.53,z,.18))
        for h in (1.377,1.44,1.503):
            d.rounded((s*1.148,h,.294),(.018,.024,.668),"panel",.006)
        d.rounded((s*.908,1.463,1.126),(.515,.042,.556),"grip",.009,cut=.077)
        for j in range(10):
            d.block((s*.908,1.489,.901+j*.05),(.394,.016,.018),"panel",.005)
        # Rolled tandem wing with longitudinal pressing, turned lip and flap.
        contour = [(1.372,.791),(1.439,.973),(1.441,2.565),(1.416,2.744),
                   (1.355,2.888),(1.245,3.019),(.971,3.288)]
        side_plate(p,s*.948,.496,contour+[(y-.045,z-.015) for y,z in contour[::-1]],"hull")
        for dx in (-.219,-.11,0,.11,.219):
            d.tube([(s*.948+dx,h,z) for h,z in contour],.009,"panel",6)
        for z in (1.303,2.236):
            d.bar((s*.433,1.062,z-.149),(s*1.092,1.382,z),.05,.049,"frame")
            d.block((s*.829,1.39,z),(.653,.04,.05),"armor")
            d.pipe((s*.89,1.439,z),(s*.89,1.473,z),.018,"hub")
        p.block((s*.969,.815,3.307),(.452,.418,.041),"rubber",.012,rotation(x=9))
        d.rounded((s*.979,.952,3.325),(.299,.106,.091),"frame",.012)
        for dx,tile in ((.074,"red"),(-.055,"amber")):
            d.rounded((s*(.979+dx),.952,3.374),(.114,.077,.023),tile,.006)
        d.pipe((s*1.185,1.352,1.51),(s*1.21,1.352,1.51),.038,"hull",cap="amber",n=16)
        d.bar((s*1.167,1.409,1.51),(s*1.167,1.339,1.51),.039,.068,"armor")
        p.block((s*.448,1.176,3.193),(.147,.141,.656),"frame",.016)
        d.rounded((s*.437,1.276,3.387),(.377,.041,.378),"grip",.011)
        for i in range(6):
            d.bar((s*.437-.156,1.299,3.238+i*.058),(s*.437+.156,1.299,3.238+i*.058),
                  .014,.018,"alloy")
    p.rounded((0,1.453,.066),(.484,.295,.46),"armor",.026)
    d.rounded((0,1.604,.066),(.507,.056,.478),"canvas",.022)
    for x in (-.155,.155):
        d.rounded((x,1.573,.066),(.041,.135,.496),"web",.013)
        d.rounded((x,1.568,.318),(.073,.073,.018),"alloy",.005)
    p.rounded((0,.965,3.391),(1.354,.264,.14),"frame",.018)
    d.pipe((0,.802,3.29),(0,.802,3.543),.091,"hub",n=16)
    d.ring((0,.802,REAR-.123),.094,.029,"alloy",rotation(z=90),20)
    for x in (-.571,-.384,.384,.571):
        for y in (.893,1.031):
            d.stud((x,y,3.465),(0,0,1),.018,"steel")
    m.joint("TailLight",(.993,.952,3.389))


def turntable(m):
    p = m.joint("Turret",PAN)
    d = m.joint("Turret_Detail",PAN)
    p.pipe(PAN,(0,1.552,PAN[2]),.643,"armor",n=48)
    p.rounded((0,1.572,2.154),(1.222,.095,1.387),"mount",.021)
    side_plate(p,0,1.014,[(1.551,1.433),(1.551,2.619),(1.674,2.786),
               (1.747,2.699),(1.907,2.043),(1.908,1.761),(1.776,1.424)],"mount")
    for s in SIDES:
        side_plate(p,s*.533,.073,[(1.568,1.429),(1.568,2.655),(1.631,2.932),
                   (1.785,2.994),(1.834,2.898),(1.786,2.626),(1.94,1.959),
                   (1.94,1.721),(1.814,1.433)],"mount")
        d.tube([(s*.573,y,z) for y,z in ((1.821,1.438),(1.941,1.729),
                (1.941,1.964),(1.785,2.628),(1.829,2.886))],.011,"edge",6)
        p.pipe((s*.49,1.752,1.55),(s*.598,1.752,1.55),.096,"armor",cap="mount",n=20)
        for a,b in circle(6):
            d.stud((s*.596,1.752+.07*a,1.55+.07*b),(s,0,0),.011,"steel")
        d.rounded((s*.574,1.733,1.954),(.029,.092,.146),"edge",.006)
        for i in range(7):
            d.stud((s*.579,1.601,1.693+i*.141),(s,0,0),.011,"steel")
        # A long torque tube and the bearing castings carry the offset
        # rear trunnion. Keep the cheeks with the turntable during elevation.
        p.pipe((s*.394,PIVOT[1],PIVOT[2]),(s*.691,PIVOT[1],PIVOT[2]),.132,"mount",n=24)
        d.pipe((s*.687,PIVOT[1],PIVOT[2]),(s*.71,PIVOT[1],PIVOT[2]),.095,"alloy",cap="hub",n=24)
        d.ring((s*.707,PIVOT[1],PIVOT[2]),.084,.012,"panel",rotation(z=90),24)
        d.bar((s*.594,1.646,2.573),(s*.594,1.757,2.893),.058,.081,"edge",.009)
    p.pipe((-.446,1.735,2.91),(.446,1.735,2.91),.104,"armor",n=22)
    d.rounded((.663,1.686,2.741),(.186,.221,.236),"hull",.019)
    d.tube([(.693,1.658,2.668),(.803,1.581,2.47),(.802,1.547,2.286),
            (.571,1.611,2.114)],.018,"rubber",8)
    # Folded optical sight and two spoked control wheels on the left.
    d.pipe((-.569,1.661,2.867),(-.873,1.661,2.867),.061,"frame",n=14)
    d.rounded((-.882,1.706,2.859),(.138,.201,.154),"mount",.017)
    sight = m.joint("Sight",(-.902,1.757,2.866))
    sight.lathe((-.902,1.746,2.866),(-.902,1.967,2.866),[(0,.046),(.41,.049),
                (.61,.03),(1,.026)],"alloy",14)
    sight.pipe((-.902,1.953,2.927),(-.902,1.953,2.808),.061,"mount",cap="optic",n=18)
    sight.ring((-.902,1.953,2.806),.054,.008,"edge",rotation(x=90),16)
    for x,y,z,r in ((-.855,1.663,3.036,.123),(-.779,1.719,2.58,.116)):
        d.pipe((-.564,y,z-.067),(x,y,z),.033,"hub")
        d.ring((x,y,z),r,.012,"steel",rotation(z=90),26)
        for a,b in circle(3):
            d.pipe((x,y,z),(x,y+r*a,z+r*b),.012,"panel",n=7)
        d.pipe((x,y+r,z),(x-.094,y+r,z),.017,"rubber",n=10)
    m.hit("Turret",(0,2.04,1.837),(1.528,1.105,3.022))


def pack(m):
    q = m.joint("Cradle",PIVOT)
    p = m.joint("Emitter",TIP)
    h = TIP[1]
    # The launch packs do not recoil. Every muzzle has its own flat
    # marker while all forty tubes share the same moving mesh.
    for i in range(40):
        row,col = divmod(i,10)
        x,y = (col-4.5)*PITCH,h+(1.5-row)*PITCH
        m.joint(f"Tube{i:02}",(x,y,TIP[2]))
        p.lathe((x,y,BACK-.079),(x,y,TIP[2]),[(0,.068),(.971,.067),(.99,.068),
                (.995,.07),(1,.07),(1,.061),(.927,.061)],"tube",20,top="night",
                side={(5,j):"coal" for j in range(20)})
        p.lathe((x,y,BACK-.096),(x,y,BACK),[(0,.068),(.722,.067),(.756,.071),
                (1,.071),(1,.061),(.268,.061)],"armor",20,top="night",
                side={(4,j):"coal" for j in range(20)})
        p.pipe((x,y,1.152),(x,y,1.232),.071,"mount",n=18)
        p.pipe((x,y,3.046),(x,y,3.122),.071,"mount",n=18)
        if row:
            p.stud((x,y+.073,BACK-.009),(0,0,1),.01,"steel")
    # Four stacked banks held by the two collars. The long scalloped
    # side channels begin almost a metre behind the exposed forward tubes.
    for z in (1.193,3.084):
        for sign in SIDES:
            q.rounded((0,h+sign*.297,z),(1.51,.028,.094),"mount",.006)
            q.block((sign*.739,h,z),(.031,.593,.094),"edge",.005)
            for col in range(10):
                q.stud(((col-4.5)*PITCH,h+sign*.309,z),(0,sign,0),.012,"alloy")
        for j in (-1,0,1):
            q.block((0,h+j*PITCH,z),(1.47,.007,.084),"armor")
    for s in SIDES:
        # The tapered carrying rails seat at the rear pivots, below the
        # centre of the pack. Their attachment lugs move with the cradle.
        side_plate(q,s*.446,.077,[(1.968,1.155),(1.995,1.155),(1.995,3.205),
                   (1.889,3.213),(1.691,2.969),(1.68,2.843),(1.911,1.379)],"mount")
        q.bar((s*.497,1.932,1.296),(s*.497,1.709,2.926),.032,.049,"edge",.005)
        q.pipe((s*.36,1.735,2.91),(s*.496,1.735,2.91),.097,"alloy",n=24)
        for z in (1.206,1.972,2.652,3.101):
            q.block((s*.593,1.987,z),(.329,.036,.091),"mount",.006)
        for row in range(4):
            y = h+(.5+row-2)*PITCH
            q.rounded((s*.727,y,2.142),(.037,.129,1.925),"mount",.012)
            q.rounded((s*.748,y-.014,2.109),(.018,.035,1.691),"edge",.006)
            for z in (1.225,3.021):
                q.stud((s*.757,y,z),(s,0,0),.017,"steel")
        # The wrap at the back is made up of two lips around an open
        # rectangular hand slot, visible from the side in travel.
        for z in (3.136,3.272):
            q.rounded((s*.753,h,z),(.026,.611,.098),"mount",.008)
        for a in SIDES:
            q.block((s*.753,h+a*.202,3.205),(.026,.205,.048),"mount",.006)
        q.block((s*.74,h,3.205),(.011,.201,.034),"ink",.004)
        q.tube([(s*.715,1.994,3.075),(s*.716,1.933,3.131),
                (s*.635,1.872,3.143),(s*.593,1.877,3.019)],.018,"rubber",8)
    for z in (3.138,3.276):
        q.rounded((0,h+.297,z),(1.522,.027,.098),"mount",.006)
    for i in range(-2,3):
        q.block((i*.302,h+.297,3.207),(.141,.026,.05),"mount",.006)
    q.block((0,h-.297,3.219),(1.528,.03,.199),"mount",.008)
    q.rounded((0,1.901,1.204),(.157,.195,.129),"mount",.011)
    q.pipe((-.091,1.829,1.203),(.091,1.829,1.203),.043,"alloy",n=14)


def bm21():
    m = Assembly("RivalKatyusha",dict(hull="555e44",panel="646d51",armor="424b37",
                 hub="30312c",grip="4c4c39",weld="4f583f",web="50513f",canvas="6a654c",
                 frame="32362d",mount="474f39",edge="596147",tube="434b36"),
                 screen=(.885,2.006,2.524),
                 deck=dict(OLIVE_DECK,tube="393c28",mount="43442c",edge="494a31"))
    m.joint("Detail")
    chassis(m)
    nose(m)
    cab(m)
    platform(m)
    turntable(m)
    pack(m)
    breach(m,(.073,1.945,-2.698),.372)
    debris(m,1.201,3.401)
    exits = [m.parts[f"Tube{i:02}"].pivot for i in range(40)]
    assert len({tuple(v) for v in exits})==40 and all(abs(v.z-TIP[2])<.0001 for v in exits)
    assert abs(min(v[2] for v in m.parts["Emitter"].verts)-TIP[2])<.0001
    # The upper row clears the cab in travel. The geometry is left level
    # here so the game can use an absolute elevation about the trunnion.
    angle = radians(11.5)
    height = PIVOT[1]+(TIP[1]+1.5*PITCH+.07-PIVOT[1])*cos(angle)+(PIVOT[2]-TIP[2])*sin(angle)
    assert abs(height-3.09)<.01
    return m


def master():
    bm21().build(dust=.78,service=.89,
                 wear=[((s*.971,1.224,.871),(4.9,2.21,4.2)) for s in SIDES]+
                      [((s*.966,1.059,1.903),(7.7,6.12,8.1)) for s in SIDES]+
                      [((-.891,-1.126,1.484),(4.5,3.6,6.7)),
                       ((-.889,-2.913,1.727),(5.5,3.6,5.2))],
                 fuel=[(-.941,.497,1.222)],exhaust=((1.187,3.326,.697),(4.7,3.73,4.4)))
