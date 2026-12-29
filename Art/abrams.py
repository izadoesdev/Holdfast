"""M1A2 SEPv3 with the roster's optional Trophy fit. Blender +Y is the bow."""
from math import cos, sin, pi

from mathutils import Vector
from armour import Assembly, SIDES, breach, belt_gun, circle, debris, rotation, stencil

# Author in Field coordinates, from the ground halfway along the track contact.
PIVOT = (0,1.58,-.35)
PANORAMA = -1.584
GUN = (0,1.893,-1.62)
TIP = (0,1.893,-5.985)


def chassis(m):
    p = m.body
    # The lower glacis is a single deep face, with a projecting welded lip.
    p.hull([(.43,2.18,6.53,.1,0,.139),(.581,2.312,6.756,.082,0,.121),
            (1.095,2.378,7.50,.071,0,-.01)],"armor")
    p.hull([(1.067,2.358,7.416,.066,0,-.038),(1.19,2.39,7.17,.06,0,.096),
            (1.448,2.39,5.72,.085,0,.85)],"hull",top="grip")
    p.hull([(1.075,3.54,6.53,.07,0,.431),(1.28,3.57,6.49,.065,0,.454),
            (1.45,3.46,5.72,.085,0,.85)],"hull")
    p.rounded((0,1.093,-3.757),(2.34,.046,.069),"hull",.008)
    p.hull([(1.416,3.36,2.22,.15,0,2.61),(1.58,3.29,1.91,.13,0,2.735)],"armor")
    p.pipe((0,1.41,-.35),PIVOT,1.145,"alloy",n=48)
    for s in SIDES:
        for i in range(6):
            z = -2.985+i*1.105
            h = 1.396
            if i==0:
                p.hull([(.628,.136,.793,.02,s*1.76,z+.149),(.648,.15,.819,.015,s*1.76,z+.136),
                        (1.165,.15,1.086,.015,s*1.76,z),(1.265,.14,.983,.009,s*1.76,z+.05)],"hull")
                p.rounded((s*1.742,1.288,z+.108),(.124,.116,.847),"armor",.013,rotation(x=-4))
            elif i==5:
                # Expose the return sprocket below the cutaway rear guard.
                p.hull([(.628,.15,.495,.012,s*1.76,z-.294),(.982,.15,.495,.012,s*1.76,z-.294),
                        (1.154,.15,.719,.011,s*1.76,z-.183),(1.186,.15,1.09,.009,s*1.76,z),
                        (h,.147,1.09,.009,s*1.76,z)],"hull")
            else:
                paint = "panel" if s<0 and i==3 else "hull"
                p.rounded((s*1.76,(h+.626)/2,z),(.15,h-.626,1.092),paint,.011)
        # Rolled steel fender with a flanged outside edge and bolted rubber extension.
        crown = [(1.025,-3.77),(1.119,-3.718),(1.2,-3.628),(1.262,-3.502),
                 (1.303,-3.362),(1.332,-3.063),(1.341,-2.682),(1.385,-2.405)]
        section = crown+[(y-.045,z+.009) for y,z in reversed(crown)]
        p.sweep([[(x,y,z) for y,z in reversed(section)] for x in sorted((s*1.109,s*1.82))],"hull")
        p.tube([(s*1.813,y,z) for y,z in crown],.015,"armor")
        p.rounded((s*1.471,.938,-3.795),(.719,.193,.036),"rubber",.008,rotation(x=19))
        p.rounded((s*1.471,1.034,-3.776),(.718,.049,.043),"armor",.008,rotation(x=19))
        for j in range(7):
            p.stud((s*(1.171+.101*j),1.032,-3.797),(0,.3,-1),.012,"steel")
        p.rounded((s*1.483,1.25,3.53),(.71,.61,.27),"armor",.036)
    m.hit("Hull",(0,.977,-.825),(3.54,1.04,5.76))
    m.hit("Engine",(0,1.009,2.875),(3.41,1.12,1.69))
    m.tracks(gauge=1.49,stations=[i*.758 for i in range(-3,4)],roller=.338,pitch=.1937,
             teeth=13,links=78,lift=.362,stroke=.085,width=.635,rear_drive=True,pad_depth=.051)


def turret(m):
    p = m.joint("Turret",PIVOT)
    # A recessed central mantlet between two asymmetric compound cheeks.
    p.hull([(1.55,2.42,3.72,.46,0,.455),(1.77,2.86,4.05,.67,0,.46),
            (2.31,2.62,3.82,.614,0,.48)],"hull",top="grip")
    for s in SIDES:
        def cheek(y,front,outer,back,width):
            points = [(.329,front),(width*.77,outer),(width,back),(width,.21),(.329,.25)]
            return [(s*x,y,z) for x,z in points[::s]]
        edge = cheek(1.73,-2.423,-2.042 if s>0 else -1.91,-1.07,1.51)
        crown = cheek(2.317,-2.08,-1.714 if s>0 else -1.59,-.938,1.336)
        p.sweep([cheek(1.562,-2.121,-1.73,-.84,1.25),edge,crown],"hull",top="grip")
        # Follow the cheek planes, including the offset on the gunner's side.
        top = [Vector(q) for q in crown[::s]]
        bottom = [Vector(q) for q in edge[::s]]
        p.tube(top[:4],.009,"weld")
        p.tube(bottom[:4],.006,"weld")
        p.tube([bottom[0],top[0],top[4]],.01,"armor")
        for k in range(4):
            q = top[0].lerp(top[1],.18+.23*k)
            q.z += .048
            p.stud(q,r=.014,tile="armor")
        pad = (s*1.168,2.323,-1.025)
        p.rounded(pad,(.175,.031,.196),"hull",.008)
        p.ring((pad[0],2.377,pad[2]),.053,.02,"armor",rotation(z=90),16)
        p.pipe((s*1.12,2.386,-1.025),(s*1.212,2.386,-1.025),.018,"steel",n=9)
        p.block((s*1.464,2.004,1.12),(.39,.629,2.766),"panel",.06)
        p.rounded((s*1.703,1.928,.74),(.246,.556,1.572),"armor",.035)
        p.block((s*1.548,1.732,1.588),(.141,.081,1.83),"alloy",.014)

    p.block((0,1.816,2.772),(2.84,.086,.693),"armor",.057)
    m.hit("Turret",(0,1.95,.11),(2.986,.767,4.592))
    cradle = m.joint("Cradle",GUN)
    cradle.rounded((0,1.92,-1.943),(.649,.691,.865),"armor",.062)
    cradle.pipe((0,1.893,-2.29),(0,1.893,-2.508),.257,"hull",tip=.212,n=32)
    for a,b in circle(12):
        cradle.stud((a*.228,1.893+b*.228,-2.441),(0,0,-1),.015,"steel")
    for s in SIDES:
        cradle.rounded((s*.193,1.666,-2.375),(.155,.052,.054),"trim",.012)
        cradle.tube([(s*.282,1.646,-2.329),(s*.302,1.853,-2.33),(s*.304,2.174,-2.33),
                     (s*.219,2.239,-2.325),(0,2.25,-2.325)],.014,"weld")
    barrel = m.joint("Emitter",TIP)
    barrel.lathe(GUN,TIP,[(0,.152),(.241,.152),(.254,.119),(.474,.112),(.49,.151),
                          (.66,.151),(.68,.1),(.945,.084),(.95,.091),(.978,.09),(.978,.061),(.945,.06)],"panel",36,top="night")


def deck(m):
    p = m.joint("Detail")
    for s in SIDES:
        # Rounded front corners, splash lips and cast towing eyes.
        x = s*.957
        p.rounded((x,1.171,-3.55),(.326,.156,.272),"hull",.027)
        p.rounded((x,1.184,-3.687),(.289,.137,.018),"trim",.008)
        p.rounded((x,1.271,-3.583),(.344,.043,.39),"hull",.011)
        for hand in SIDES:
            p.bar((x+hand*.167,1.092,-3.755),(x+hand*.167,1.263,-3.741),.027,.058,"hull")
            p.stud((x+hand*.127,1.29,-3.677),r=.013,tile="alloy")
        p.bar((x+s*.161,1.263,-3.741),(x+s*.163,1.176,-3.345),.028,.042,"armor")
        for d,r,colour in ((-.043,.065,"lamp"),(.091,.035,"amber")):
            a = x+s*d
            p.pipe((a,1.192,-3.684),(a,1.192,-3.72),r,"steel",cap=colour,n=18)
            p.ring((a,1.192,-3.72),r,.008,"alloy",rotation(x=90),18)
        p.handle((x,1.118,-3.741),.354,.16,.014,rot=rotation(x=7))
        p.rounded((x,1.037,-3.749),(.286,.103,.071),"armor",.017)
        for a in SIDES:
            p.stud((x+.101*a,1.038,-3.783),(0,0,-1),.018,"steel")
        p.ring((s*.946,.532,-3.176),.068,.022,"armor",rotation(z=90),18)
        p.pipe((s*.875,.505,-3.201),(s*1.018,.505,-3.201),.019,"steel")
        p.tube([(s*1.125,1.094,-3.712),(s*1.128,1.291,-3.399),(s*1.128,1.413,-2.577),
                (s*1.128,1.452,-2.412)],.018,"hull",8)
        p.bar((x,1.078,-3.65),(x,.91,-3.8),.085,.106,"hull")
        p.ring((x,.903,-3.827),.065,.032,"armor",rotation(z=90),16)
        p.pipe((x-.093,.902,-3.821),(x+.093,.902,-3.821),.027,"steel")
        p.tube([(x-.076,.902,-3.821),(x-.079,.771,-3.865),(x,.742,-3.885),
                (x+.079,.771,-3.865),(x+.076,.902,-3.821)],.022,"steel",8)
        for i in range(6):
            z = -2.985+i*1.105
            y = 1.282 if i==0 else 1.4
            # Separate skirt hinges and recessed catches.
            for d in (-.335,.335):
                p.block((s*1.835,y-.036,z+d),(.027,.091,.143),"armor",.008)
                p.pipe((s*1.848,y,z+d-.088),(s*1.848,y,z+d+.088),.025,"hull",cap="steel")
                for u in (-.044,.044):
                    p.stud((s*1.847,y-.052,z+d+u),(s,0,0),.012)
            latch = z+(.283 if i<5 else -.228)
            p.rounded((s*1.838,.811,latch),(.012,.127,.089),"trim",.005)
            p.rounded((s*1.848,.802,latch),(.022,.069,.045),"armor",.006)
            p.pipe((s*1.855,.829,latch-.036),(s*1.855,.829,latch+.036),.011,"steel",n=8)
            for d in (-.413,.414):
                p.stud((s*1.834,y-.142,z+d),(s,0,0),.012,"weld")
                if i<5 and (i or d>0):
                    p.stud((s*1.834,.692,z+d),(s,0,0),.012,"armor")
            if i>0:
                for h in (.776,1.223):
                    p.pipe((s*1.838,h-.055,z-.544),(s*1.838,h+.055,z-.544),.014,"armor",n=8)
                    p.block((s*1.84,h,z-.507),(.017,.041,.067),"hull",.004)
            if i:
                p.rounded((s*1.531,1.45,z),(.395,.036,1.076),"hull",.008,top="grip")
                for d in (-.362,.362):
                    p.handle((s*1.542,1.46,z+d),.128,.041,.009)
        # Rear track guard, tail lamp and fuel filler.
        p.block((s*1.487,.825,3.546),(.662,.463,.041),"rubber",rot=rotation(x=8))
        for j in range(11):
            a = s*(1.212+.055*j)
            p.bar((a,1.03,3.596),(a,.608,3.536),.014,.016,"coal")
        p.rounded((s*1.45,1.346,3.705),(.472,.364,.13),"hull",.022)
        p.pipe((s*1.45,1.346,3.748),(s*1.45,1.346,3.809),.104,"alloy",cap="red",n=20)
        p.ring((s*1.45,1.346,3.816),.131,.013,"armor",rotation(x=90))
        for k in (-1,0,1):
            p.block((s*1.45,1.346+.056*k,3.823),(.223,.011,.014),"hull")
        p.pipe((s*1.418,1.567,3.216),(s*1.418,1.624,3.216),.145,"alloy",cap="panel",n=18)
        p.handle((s*1.418,1.619,3.216),.114,.042)
        p.ring((s*.985,.643,3.531),.075,.026,"steel",rotation(x=90),18)
    # Rear hull registration, copied from the placement of the maintenance stencil.
    p.rounded((-.761,1.508,3.701),(.469,.121,.046),"hull",.006)
    stencil(p,(-.909,1.508,3.725),.082,"00A014",0)
    stencil(p,(-1.838,1.104,-2.218),.115,"014",-90)
    for s in SIDES:
        p.rounded((s*1.479,1.332,-2.954),(.601,.035,.337),"hull",.008,rotation(x=-2),top="grip")
        p.pipe((s*1.14,1.346,-3.135),(s*1.789,1.346,-3.135),.021,"armor",n=9)
        for k in range(3):
            p.pipe((s*(1.161+k*.246),1.346,-3.135),(s*(1.268+k*.246),1.346,-3.135),.029,"hull",n=10)
        p.handle((s*1.453,1.333,-2.69),.189,.079,.023)
        p.tube([(s*1.096,1.306,-3.27),(s*1.096,1.388,-2.59),(s*1.235,1.463,-2.07),
                (s*1.28,1.463,-.386)],.012,"weld")
        p.bar((s*1.245,1.368,-2.432),(s*1.256,1.463,-1.996),.061,.027,"armor")
        for j in range(5):
            p.stud((s*1.25,1.453,-1.982+.335*j),r=.013,tile="armor")
        p.block((s*1.072,1.297,-2.825),(.035,.058,.872),"armor",rot=rotation(x=-9))
        # Inspection ports and their retaining tabs.
        for j in range(4):
            z = -3.423+j*.242
            p.stud((s*1.046,1.201+j*.037,z),r=.02)
        p.pipe((s*.735,1.247,-2.607),(s*.735,1.375,-2.607),.143,"armor",cap="panel",n=20)
        p.handle((s*.735,1.366,-2.607),.139,.034,.009)
        p.block((s*.918,1.459,1.729),(.421,.076,.325),"trim",.034)
        for j in range(9):
            p.block((s*.918,1.497,1.603+j*.031),(.397,.032,.016),"alloy")
    # Driver's low hatch with three periscopes.
    hatch = m.joint("DriverHatch",(0,1.36,-2.055))
    hatch.hull([(1.29,.94,.731,.237,0,-2.4),(1.428,.842,.689,.19,0,-2.4)],"armor")
    hatch.pipe((0,1.422,-2.389),(0,1.47,-2.389),.337,"hull",n=28)
    for i in (-1,0,1):
        turn = rotation(y=-i*33)
        hatch.block((.184*i,1.421,-2.694+.058*abs(i)),(.183,.093,.076),"alloy",rot=turn,front="glass")
    hatch.handle((.089,1.465,-2.218))
    hatch.ring((0,1.469,-2.389),.319,.008,"weld")
    hatch.pipe((-.246,1.453,-2.063),(.246,1.453,-2.063),.041,"armor",cap="steel")
    for a,b in circle(10):
        hatch.stud((a*.285,1.467,-2.389+b*.285),r=.012,tile="armor")
    for s in SIDES:
        for i in range(5):
            x = s*(.461+.101*i)
            p.stud((x,1.126,-3.644),r=.013,tile="weld")
        p.tube([(s*.537,1.308,-2.811),(s*.56,1.378,-2.414),(s*.59,1.441,-2.065),
                (s*.777,1.452,-2.033)],.013,"armor")
        p.ring((s*.735,1.376,-2.607),.126,.008,"weld",n=20)
        p.ring((s*1.418,1.621,3.216),.143,.009,"weld",n=22)
        p.tube([(s*1.631,1.577,3.419),(s*1.619,1.577,3.081),(s*1.597,1.579,2.939),
                (s*1.294,1.585,2.906),(s*1.232,1.585,2.633)],.017,"coal")
    # Turbine exhaust between grilles, deflector, horizontal cooling slots.
    for i in (-1,0,1):
        x = .787*i
        p.rounded((x,1.166,3.721),(.779,.512,.132),"armor",.017)
        p.block((x,1.166,3.792),(.732,.466,.022),"night")
        depth = 3.849 if i else 3.964
        for j in range(8):
            p.block((x,.967+j*.058,3.817),(.732,.019,.082),"alloy" if not i else "armor",
                    rot=rotation(x=27))
            p.pipe((x-.365,.965+j*.058,depth),(x+.365,.965+j*.058,depth),
                   .009,"steel" if not i else "hull",n=7)
        for k in SIDES:
            p.rounded((x+.369*k,1.166,depth-.069),(.039,.491,.161),"steel" if not i else "panel",.006)
            if i:
                for t in (0,.157,.295):
                    if t or k<0:
                        p.pipe((x+k*t,.943,depth),(x+k*t,1.386,depth),.005,"armor",n=6)
            for y in (.976,1.36):
                p.stud((x+.371*k,y,depth+.011),(0,0,1),.014,"alloy")
        p.rounded((x,1.405,depth-.071),(.781,.037,.184),"armor" if i else "steel",.008)
    p.rounded((0,1.462,3.858),(.874,.091,.304),"alloy",.012,rotation(x=12))
    p.rounded((0,.761,3.603),(.174,.278,.301),"hull",.032)
    p.ring((0,.744,3.77),.068,.022,"steel",rotation(z=90),16)
    for s in SIDES:
        p.tube([(s*.953,.833,3.612),(s*.941,.691,3.746),(s*1.039,.632,3.75),
                (s*1.123,.677,3.739),(s*1.127,.84,3.624)],.023,"steel",8)
        p.rounded((s*1.321,1.093,3.787),(.207,.132,.066),"armor",.011)
        p.handle((s*1.321,1.093,3.817),.097,.039,.009,"steel",rotation(x=90))
        p.ring((s*1.45,1.346,3.825),.089,.011,"hull",rotation(x=90),20)
        p.bar((s*1.45,1.239,3.834),(s*1.45,1.449,3.834),.013,.018,"hull")
    for i in range(4):
        x = (i-1.5)*.615
        p.rounded((x,1.582,2.833),(.598,.037,1.441),"hull",.007,top="grip")
        for d in (-.166,.166):
            p.pipe((x+d-.076,1.607,3.517),(x+d+.076,1.607,3.517),.024,"armor",cap="steel")
            p.rounded((x+d,1.611,3.477),(.083,.027,.11),"armor",.006)
        p.block((x,1.602,3.082),(.506,.016,.746),"night")
        for j in range(19):
            p.block((x,1.616,2.741+j*.038),(.507,.016,.014),"alloy",rot=rotation(x=21))
        for s in SIDES:
            for d in (-.611,.611):
                p.stud((x+s*.246,1.601,2.833+d))
        p.handle((x,1.593,2.372),.184,.057,.012)
    breach(m,(.427,1.626,3.017),.624)
    debris(m,1.752,3.537)


def fittings(m):
    p = m.joint("Turret_Detail",PIVOT)
    for s in SIDES:
        # Side stowage bins, rail brackets, radar panels and armoured conduits.
        for j in range(3):
            z = .233+j*.905
            p.rounded((s*1.456,2.332,z),(.419,.041,.888),"hull",.009,top="grip")
            p.handle((s*1.475,2.351,z),.141,.053,.011)
            for d in (-.329,.329):
                p.rounded((s*1.651,2.267,z+d),(.043,.16,.057),"armor",.008)
                p.pipe((s*1.673,2.311,z+d-.051),(s*1.673,2.311,z+d+.051),.015,"steel",n=8)
                p.handle((s*1.667,2.273,z+d),.062,.037,.008,"steel",rotation(y=90,z=-s*90))
                p.stud((s*1.673,2.264,z+d),(s,0,0),.016,"steel")
        for y in (1.763,2.041,2.298):
            p.pipe((s*1.708,y,1.558),(s*1.708,y,2.518),.014,"armor",n=7)
        for z in (1.586,1.998,2.501):
            p.block((s*1.685,2.04,z),(.072,.564,.035),"hull")
            for y in (1.807,2.242):
                p.stud((s*1.721,y,z),(s,0,0))
        for z,angle in ((-.16,28),(1.58,-32)):
            rot = rotation(y=s*angle)
            p.rounded((s*1.759,2.05,z),(.197,.414,.491),"armor",.021,rot)
            p.block((s*1.85,2.05,z-.055*angle/28),(.022,.311,.38),"trim",.004,rot)
            center = Vector((s*1.85,2.05,z-.055*angle/28))
            for a in SIDES:
                for b in SIDES:
                    p.stud(center+rot @ Vector((s*.011,.142*a,.171*b)),rot @ Vector((s,0,0)),.011,"alloy")
        for j in range(2):
            z = .341+.557*j
            p.rounded((s*1.834,1.941,z),(.043,.473,.487),"armor",.017)
            for k in (-1,1):
                for a in (-1,1):
                    p.stud((s*1.857,1.941+.184*k,z+.186*a),(s,0,0),.012)
        p.pipe((s*1.536,2.33,.647),(s*1.536,2.433,.647),.169,"steel",n=20)
        p.rounded((s*1.536,2.487,.647),(.356,.162,.425),"armor",.015,rotation(z=s*17))
        for k in (-1,1):
            p.block((s*1.536,2.566,.647+.169*k),(.378,.034,.024),"alloy",rot=rotation(z=s*17))
        p.block((s*1.536,2.566,.647),(.284,.012,.287),"trim",rot=rotation(z=s*17))
        for k in range(6):
            p.block((s*1.536,2.578,.535+.045*k),(.262,.017,.024),"steel",rot=rotation(z=s*17))
        p.tube([(s*1.809,1.676,1.575),(s*1.716,1.608,1.717),(s*1.663,1.665,2.466),
                (s*1.321,1.793,2.61)],.021,"coal")
        for y in (1.72,2.135):
            p.tube([(s*1.76,y,1.638),(s*1.815,y,1.467),(s*1.816,y,1.224),
                    (s*1.821,y,.134),(s*1.776,y,-.132),(s*1.512,y+.038,-.417)],.015,"rubber")
        for z in (.341,.898):
            p.handle((s*1.858,2.068,z),.149,.033,.009,"armor",rotation(y=90,z=-s*90))
            p.rounded((s*1.856,1.807,z),(.011,.074,.134),"armor",.005)
            p.stud((s*1.862,1.811,z),(s,0,0),.014,"steel")
        # Six capped dischargers arranged in a fan on each cheek.
        bank = m.joint("Smoke"+("L" if s<0 else "R"),(s*1.624,2.281,-.789))
        bank.rounded((s*1.443,1.996,-.668),(.185,.299,.594),"armor",.029,rotation(y=s*18))
        for i in range(6):
            z = -.89+i*.089
            a = (s*1.451,1.977,z)
            b = (s*(1.579+i*.021),2.217+.028*(i%2),z-.168+.022*i)
            bank.pipe(a,b,.055,"panel",cap="coal",n=12)
            bank.pipe(b,(b[0]+s*.012,b[1]+.016,b[2]-.01),.059,"rubber",cap="trim",n=12)
            bank.tube([(b[0]+s*.029,b[1]-.031,b[2]+.031),(b[0]+s*.037,b[1]-.124,b[2]+.052),
                       (s*1.571,1.967,z+.032)],.006,"web",5)
            bank.stud((s*1.538,1.901,z),(s,0,0),.012,"steel")
        bank.tube([(s*1.418,1.972,-.53),(s*1.465,1.847,-.396),(s*1.525,1.815,-.312),
                   (s*1.698,1.824,-.15)],.019,"rubber",7)
        # Antenna spring and tapered whip.
        x = s*1.133
        p.pipe((x,2.27,2.137),(x,2.41,2.137),.063,"alloy",n=12)
        for j in range(6):
            p.pipe((x,2.409+j*.017,2.137),(x,2.42+j*.017,2.137),.038,"coal",n=10)
        p.pipe((x,2.471,2.137),(x+s*.073,3.979,2.312),.011,"trim",tip=.005,n=7)
        # Bustle rack.
        for i in range(4):
            y = 1.844+.134*i
            p.tube([(s*1.439,y,2.332),(s*1.439,y,3.014),(s*1.366,y,3.115),
                    (0,y,3.115)],.015,"armor",7)
        for i in range(4):
            p.block((s*(.164+i*.383),2.049,3.12),(.039,.482,.032),"hull")
        for i in range(17):
            x = s*(.052+.078*i)
            p.bar((x,1.859,3.093),(x-.07*s,2.232,3.093),.009,.008,"trim")
            p.bar((x-.07*s,1.859,3.093),(x,2.232,3.093),.009,.008,"trim")
        for j in range(2):
            x,z = s*(.384+.629*j),2.783
            p.rounded((x,2.012,z),(.537,.342,.427),"olive" if j else "canvas",.074,rotation(y=7*s))
            for a in (-.154,.154):
                p.block((x+a,2.023,z),(.033,.355,.454),"web",.008,rotation(y=7*s))
                p.rounded((x+a,2.205,z+.035),(.059,.017,.065),"steel",.006)
                p.block((x+a,2.215,z+.038),(.037,.009,.039),"web")
            p.handle((x,2.186,z),.166,.036,.014,"web")
            p.tube([(x-.209,2.083,z+.196),(x-.21,2.171,z+.111),(x+.193,2.171,z+.108),
                    (x+.213,2.084,z+.184)],.008,"web",5)
        # Two long covers behind the hatches on the Aberdeen SEPv3.
        x,z = s*.553,1.365
        p.rounded((x,2.32,z),(1.089,.046,1.744),"hull",.006,top="grip")
        for dx,dz in ((0,-.685),(-.236,.343),(.236,.343)):
            p.pipe((x+dx,2.341,z+dz),(x+dx,2.349,z+dz),.113,"panel",cap="grip",n=24)
        for a in SIDES:
            for dz in (-.834,0,.834):
                p.stud((x+.487*a,2.343,z+dz),r=.015,tile="armor")
            p.stud((x,2.343,z+a*.831),r=.012,tile="armor")
    for s in SIDES:
        # External tiedowns, bolted inspection plates and a conduit across the roof.
        p.tube([(s*.941,2.367,2.156),(s*.868,2.425,2.189),(s*.34,2.408,2.194),
                (s*.225,2.391,2.055)],.014,"rubber")
        for z in (.504,1.396,2.186):
            p.block((s*1.157,2.334,z),(.124,.041,.201),"armor",.011)
            p.handle((s*1.159,2.353,z),.134,.05,.01,"alloy",rotation(y=90))
        for i in range(8):
            p.stud((s*(.147+i*.125),2.325,2.309),r=.018)
        p.handle((s*1.016,2.312,-1.276),.194,.064,.017)
        p.block((s*1.11,2.324,-.823),(.215,.023,.442),"panel",.021)
        for j in range(4):
            p.stud((s*(1.042+.136*(j%2)),2.337,-.999+.352*(j//2)))
    # Barrel bands and thermal sleeve. Detail recoils with the tube.
    barrel = m.parts["Emitter"]
    for z,r in ((-2.603,.158),(-2.717,.132),(-3.611,.158),(-3.74,.158),(-4.463,.157),
                (-4.545,.117),(-5.272,.098),(-5.782,.094)):
        barrel.pipe((0,GUN[1],z+.011),(0,GUN[1],z-.011),r,"hull",n=28)
    barrel.lathe((0,GUN[1],-5.895),TIP,[(0,.089),(.75,.091),(.94,.089),(1,.083),(1,.063),
                                         (.91,.06),(-1.3,.06)],"alloy",36,top="night",smooth=False)
    barrel.rounded((0,1.997,-5.875),(.081,.051,.157),"hull",.009)
    barrel.pipe((0,1.998,-5.929),(0,1.998,-5.961),.023,"trim",cap="glass",n=14)
    for s in SIDES:
        barrel.stud((s*.04,1.999,-5.895),(s,0,0),.011,"steel")
    for z in (-2.82,-3.327,-4.615,-5.277):
        barrel.block((.045,2.001 if z>-4 else 1.981,z),(.066,.028,.064),"armor",.005)
        barrel.stud((.044,2.014 if z>-4 else 1.994,z),r=.012,tile="steel")

    coax = m.joint("CoaxEmitter",(.268,2.046,-2.552))
    coax.pipe((.268,2.046,-2.305),coax.pivot,.038,"alloy",cap="night",n=16)
    coax.pipe((.268,2.046,-2.311),(.268,2.046,-2.415),.062,"hull",n=16)


def station(m,tag,x,y,z):
    heavy = tag=="Roof"
    base = m.joint(tag+"Turret",(x,y,z))
    if not heavy:
        z -= .472  # The loader's post rides the skate rail about the hatch.
    height = y+(.326 if heavy else .323)
    cradle = m.joint(tag+"Cradle",(x,height,z))
    gun = m.joint(tag+"Emitter",(x,height,z-(1.192 if heavy else .776)))
    if heavy:
        base.lathe((x,y-.061,z),(x,y+.132,z),[(0,.237),(.42,.251),(.56,.195),(1,.19)],"hull",28)
        base.rounded((x,y+.128,z),(.659,.131,.547),"panel",.018)
        for s in SIDES:
            base.rounded((x+s*.131,y+.214,z),(.056,.297,.36),"hull",.013)
            base.pipe((x+s*.143,height,z),(x+s*.186,height,z),.075,"alloy",cap="hull",n=18)
        cradle.rounded((x+.278,height,z-.109),(.202,.28,.466),"hull",.019)
        for i in (-1,1):
            a = (x+.278,height+i*.061,z-.343)
            cradle.pipe(a,(a[0],a[1],a[2]-.051),.054,"alloy",cap="glass",n=16)
        cradle.rounded((x-.278,height,z+.037),(.202,.311,.444),"olive",.018)
        cradle.rounded((x-.278,height+.15,z+.037),(.216,.04,.453),"web",.009)
        for k in (-.109,.164):
            cradle.rounded((x-.379,height,z+k),(.018,.276,.031),"web",.006)
        cradle.handle((x-.278,height+.167,z+.071),.18,.026,.008,"alloy",rotation(y=90))
        cradle.tube([(x+.359,height+.043,z+.091),(x+.37,height-.029,z+.16),
                     (x+.291,height-.185,z+.208),(x+.104,height-.217,z+.18)],.014,"rubber")
        for j in range(8):
            cradle.pipe((x-.218+.022*j,height+.077,z-.092),(x-.218+.022*j,height+.077,z+.025),.01,"steel",n=6)
    else:
        base.pipe((x,y-.087,z),(x,height-.043,z),.036,"steel",n=14)
        for s in SIDES:
            base.bar((x,height-.088,z),(x+s*.065,height+.022,z),.028,.039,"alloy")
        cradle.rounded((x-.139,height-.084,z+.059),(.149,.198,.278),"olive",.009)
        cradle.block((x-.139,height+.023,z+.059),(.159,.019,.296),"web")
    belt_gun(gun,(x,height,z),heavy)


def roof(m):
    p = m.parts["Turret_Detail"]
    for s,label in zip(SIDES,("Loader","Commander")):
        x = s*.598
        p.lathe((x,2.299,-.046),(x,2.437,-.046),[(0,.46),(.27,.456),(.49,.411),(1,.402)],"armor",36)
        p.ring((x,2.434,-.046),.39,.018,"alloy")
        for a,b in circle(12):
            p.stud((x+.427*a,2.338,-.046+.427*b),r=.012)
        for j in range(7 if s>0 else 2):
            angle = (j-3 if s>0 else j-1)*.566
            rot = rotation(y=-angle*180/pi)
            a,b = x+.407*sin(angle),-.046-.407*cos(angle)
            p.block((a,2.391,b),(.176,.081,.065),"alloy",.009,rot,front="glass")
            p.block((a,2.439,b),(.191,.018,.104),"hull",.008,rot)
        lid = m.joint(label+"Hatch",(x,2.451,.27))
        lid.pipe((x,2.421,-.046),(x,2.468,-.046),.34,"hull",cap="grip",n=36)
        lid.pipe((x-.151,2.47,.263),(x+.151,2.47,.263),.037,"armor",cap="steel")
        lid.handle((x-.085,2.461,-.183),.171,.053,.013,"armor")
        lid.ring((x,2.469,-.046),.298,.009,"weld",n=26)
        lid.pipe((x+.105,2.461,-.086),(x+.105,2.489,-.086),.069,"armor",cap="panel",n=16)
        for a,b in circle(8):
            lid.stud((x+.259*a,2.468,-.046+.259*b),r=.011,tile="armor")
        p.tube([(x+s*.431,2.365,.044),(x+s*.472,2.377,.212),(x+s*.546,2.375,.355),
                (x+s*.58,2.37,1.114),(x+s*.586,2.359,1.789)],.012,"rubber",7)
        for a in SIDES:
            lid.block((x+a*.093,2.478,.145),(.053,.038,.238),"panel",.009)
    p.ring((-.598,2.5,-.046),.472,.018,"alloy",n=36)
    for a,b in circle(6):
        p.bar((-.598+.419*a,2.347,-.046+.419*b),(-.598+.472*a,2.494,-.046+.472*b),.026,.03,"armor")
    z = PANORAMA  # Keep the panorama outside the loader's depressed arc.
    p.lathe((-.801,2.31,z),(-.801,2.5,z),[(0,.311),(.29,.312),(.4,.285),(1,.268)],"alloy",32)
    sight = m.joint("Sight",(-.801,2.5,z))
    sight.pipe((-.801,2.48,z),(-.801,2.79,z),.201,"hull",n=32)
    sight.rounded((-.801,2.666,z-.185),(.309,.239,.133),"panel",.016)
    sight.rounded((-.801,2.668,z-.256),(.269,.187,.024),"trim",.007)
    sight.block((-.801,2.668,z-.281),(.233,.149,.015),"glass",rot=rotation(x=11))
    for x in (-.937,-.665):
        for h in (2.567,2.758):
            sight.stud((x,h,z-.268),(0,0,-1),.012,"steel")
    sight.ring((-.801,2.775,z),.199,.011,"armor")
    for a,b in circle(12):
        sight.stud((-.801+.169*a,2.789,z+.169*b),r=.011,tile="alloy")
    for s in SIDES:
        sight.pipe((-.801+.149*s,2.551,z-.249),(-.801+.149*s,2.776,z-.249),.018,"armor",cap="steel")
    sight.block((-.801,2.798,z-.179),(.344,.024,.195),"hull",.01)
    p.rounded((.708,2.436,-1.239),(.688,.316,.661),"hull",.015)
    p.block((.708,2.447,-1.577),(.583,.219,.026),"coal")
    for x in (.648,.771):
        p.block((x,2.447,-1.608),(.116,.186,.018),"glass",rot=rotation(x=10))
        p.pipe((x,2.447,-1.616),(x,2.447,-1.633),.047,"trim",cap="glass",n=18)
    p.bar((.708,2.352,-1.619),(.708,2.546,-1.619),.019,.026,"armor")
    for s in SIDES:
        p.block((.708+s*.207,2.448,-1.596),(.132,.222,.026),"armor")
    for a in SIDES:
        p.pipe((.708+.29*a,2.342,-1.611),(.708+.29*a,2.563,-1.611),.026,"armor",cap="steel")
        for j in range(3):
            p.stud((.708+.308*a,2.58,-1.491+.183*j),r=.013)
    p.block((.708,2.608,-1.29),(.735,.035,.614),"panel",.009)
    p.block((.725,2.483,-.768),(.577,.321,.404),"armor",.061)
    # Leave the loader's sweep clear of the inboard ammunition box.
    station(m,"Roof",.824,2.629,-1.093)
    station(m,"Loader",-.598,2.507,-.046)
    m.well = ((-.598,2.437,-.046),.306,("_Turret","_Turret_Detail"))


def master():
    m = Assembly("Tank",dict(hull="b49f7d",panel="ad9676",armor="a28b68",hub="ac9774",
                             grip="9e8868",weld="a28e6b",rubber="1c1c1b"))
    chassis(m)
    turret(m)
    deck(m)
    fittings(m)
    roof(m)
    for name,pivot in dict(Driver=(0,.88,-2.358),Commander=(.598,1.73,-.046),
                           Loader=(-.598,1.73,-.046),Gunner=(.588,1.37,-.928)).items():
        m.joint("Seat"+name,pivot)
    m.joint("TailLight",(1.45,1.346,3.842))
    # Texture coordinates are in metres in Blender space, +Y towards the bow.
    # Short, offset boot scuffs where crew step off the rear covers onto the rings.
    m.build(dust=.69,service=.73,wear=[((s*.598,.046,2.422),(1.78,1.82,5.)) for s in SIDES]+
                 [((0,2.389,1.454),(2.4,2.6,6.)),((-.801,-PANORAMA,2.32),(2.75,2.75,6.)),
                  ((-.843,-.651,2.344),(6.1,4.2,12.)),((.731,-.572,2.344),(6.8,4.7,12.))],
            fuel=[(s*1.418,-3.216,1.594) for s in SIDES],
            exhaust=((0,-3.85,1.25),(1.2,2.5,1.18)),muzzle=-TIP[2])
