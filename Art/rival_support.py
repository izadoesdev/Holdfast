"""The resident fleet shares animation joints and cargo with the company fleet."""
import machines
from machines import FieldModel, SIDES, aid_roof, wheels
from mesh import rotation
from rival_armor import arch, bars, rail


def truck():
    m=FieldModel("Hauler")
    wheels(m,(-2.736,1.556,3.019),1.035,.57,.437,centre="Pressed")
    d=m.detail
    m.block((0,.776,0),(1.473,.409,7.988),"coal",.087)
    m.rounded((0,.908,-4.114),(2.499,.284,.263),"steel",.052)
    m.hull([(1.072,2.041,1.588,.152,0,-2.216),(1.899,2.189,1.622,.162,0,-2.221),
            (1.951,2.068,1.507,.15,0,-2.221),(2.709,1.98,1.329,.145,0,-2.139),
            (2.78,2.11,1.431,.154,0,-2.139)],"hull","armor",
           {(2,i):"glass" if i in (0,2,6) else "trim" for i in range(8)})
    m.rounded((0,2.838,-2.134),(2.237,.166,1.681),"armor",.065,cut=.165)
    m.bar((0,1.895,-3.009),(0,2.779,-2.817),.061,.088,"hull")
    for s in SIDES:
        m.bar((s*1.049,1.888,-2.829),(s*1.003,2.776,-2.661),.113,.111,"armor")
        m.bar((s*1.053,1.888,-1.673),(s*1.012,2.776,-1.673),.118,.195,"armor")
        m.block((s*1.074,1.666,-2.194),(.076,.452,1.147),"panel")
        m.block((s*1.118,1.68,-2.194),(.029,.199,1.105),"team")
        d.block((s*1.131,1.829,-1.811),(.052,.051,.212),"trim")
        m.block((s*1.149,.697,-1.657),(.474,.129,.641),"steel",.049,top="vent")
        for z in (-1.883,-1.525):
            m.bar((s*1.145,.692,z),(s*1.05,1.376,z),.068,.074,"alloy")
        m.rounded((s*.967,1.278,-4.056),(.486,.41,.177),"hull",.067)
        m.pipe((s*.962,1.329,-4.123),(s*.962,1.329,-4.212),.153,"rim",cap="lamp",n=14)
        d.bar((s*.107,1.951,-3.002),(s*.764,2.21,-2.936),.029,.026,"alloy")
        m.rounded((s*1.324,2.39,-2.845),(.169,.362,.115),"alloy",.037,side={(1,4):"glass"})
        m.tube([(s*1.019,2.718,-2.683),(s*1.231,2.656,-2.873),
                (s*1.323,2.523,-2.848)],.022,"steel",6)
    # Rounded bonnet with a crown down the spine and a recessed radiator.
    m.hull([(1.365,1.602,1.26,.137,0,-3.436),
            (1.821,1.542,1.264,.131,0,-3.441),
            (1.941,1.394,1.219,.133,0,-3.427),
            (1.99,1.098,1.148,.084,0,-3.407)],"hull","fleck")
    m.rounded((0,1.998,-3.492),(.134,.032,.97),"armor",.014)
    bars(m,(0,2.001,-3.53),1.034,.768)
    m.rounded((0,1.565,-4.141),(1.396,.692,.079),"armor",.032,cut=.087,side={(1,0):"grille"})
    for i in range(-6,7):
        d.block((i*.094,1.557,-4.187),(.028,.571,.036),"alloy")
    m.block((0,1.817,-4.209),(.308,.083,.024),"serial")
    for s in SIDES:
        arch(m,s*1.032,-2.736,.863,.654,.584)
        m.rounded((s*.971,1.376,-3.724),(.58,.188,.731),"armor",.068,cut=.108)
        m.block((s*.977,1.461,-3.837),(.408,.043,.176),"team",.02)
        m.rounded((s*.784,1.711,-3.511),(.07,.227,.763),"trim",.021,
                  side={(1,2 if s>0 else 6):"louver"})
        for z in (-3.772,-3.231):
            d.block((s*.821,1.655,z),(.046,.184,.049),"steel")
        for x in (.828,.99,1.132):
            d.tube([(s*x,1.22,-4.127),(s*x,1.246,-4.222),
                    (s*x,1.43,-4.222),(s*x,1.449,-4.083)],.013,"alloy",5)
        m.rounded((s*1.053,1.383,-2.268),(.336,.113,1.532),"dust",.036)
    # Mushroom air intake beside the driver's post, with a separate filter bowl.
    m.tube([(-.715,1.771,-3.08),(-.981,1.805,-3.12),
            (-1.074,1.928,-3.122),(-1.074,2.907,-3.122)],.068,"rubber",9)
    m.lathe((-1.074,2.815,-3.122),(-1.074,3.062,-3.122),
            [(0,.085),(.12,.128),(.66,.128),(.75,.163),(.9,.16),(1,.11)],"trim",12,top="armor")
    # Low expedition roof basket over the short cab.
    m.rounded((0,3.052,-2.211),(1.871,.06,1.039),"alloy",.029,top="grille")
    for s in SIDES:
        m.rounded((s*.437,3.21,-2.211),(.825,.289,.899),"tarp",.064,top="canvasroll")
        for z in (-2.52,-1.902):
            m.block((s*.437,3.223,z),(.854,.292,.067),"web",.023)
            m.block((s*.895,2.963,z),(.064,.182,.074),"steel")
        d.tube([(s*.918,3.064,-2.664),(s*.918,3.214,-2.593),
                (s*.918,3.214,-1.846),(s*.918,3.064,-1.774)],.023,"steel")

    open_bed(m)
    return m


def open_bed(m):
    deck=machines.truck_gate(m)
    _,gaps=machines.freight(m,deck,("plank","olive"))
    net=m.joint("Canopy",(0,2.523,-1.167))
    ties=m.joint("Canopy_Detail",net.pivot)
    bow=m.joint("Bow_Detail",(0,2.527,4.061))
    front,back=net.pivot.z,bow.pivot.z
    for i in range(5):
        m.block((0,deck+.116+i*.231,-1.191),(2.44,.225,.097),"plank")
    for s in SIDES:
        m.pipe((s*.989,.821,-1.02),(s*.989,.821,.756),.324,"armor",cap="alloy",n=14)
        for z in (-.794,.493):
            m.pipe((s*.989,.821,z),(s*.989,.821,z+.108),.339,"steel",n=14)
        for i in range(3):
            m.block((s*1.202,1.493+.256*i,1.476),(.083,.179,5.296),"plank" if i<2 else "hull")
        m.block((s*1.192,2.121,1.476),(.106,.064,5.296),"trim")
        for z in (front,*gaps,back):
            m.block((s*1.267,1.77,z),(.094,.916,.107),"alloy")
            for y in (1.496,1.752,2.008):
                m.detail.pipe((s*1.299,y,z),(s*1.339,y,z),.033,"steel",n=6)
    # The net runs on the top rails even with the small lift skids under it.
    for x in (-.897,0,.897):
        net.block((x,2.49,(front+back)/2),(.082,.026,back-front),"web")
    # Pull each pair of lashings forward to a shared buckle over the spine.
    for z in gaps:
        ties.block((0,2.532,z-.32),(.138,.047,.121),"steel")
        for s in SIDES:
            net.block((s*.56,2.515,z-.16),(1.165,.032,.092),"web",rot=rotation(0,-s*16))
    for z in (*gaps,back):
        for s in SIDES:
            net.bar((s*1.102,2.519,z),(s*1.196,2.129,z),.041,.092,"web")
            ties.block((s*1.174,2.224,z),(.068,.064,.119),"steel")
    y=bow.pivot.y
    bow.pipe((-1.159,y,back),(1.159,y,back),.044,"web",n=10)
    for x in (-1.128,1.128):
        bow.pipe((x-.033,y,back),(x+.033,y,back),.072,"steel",n=8)


def ambulance():
    """Bonneted field truck with a tall, detached insulated module."""
    m=FieldModel("Ambulance")
    wheels(m,*machines.AMBULANCE_AXLES,.511,.343,centre="Pressed")
    d=m.detail
    m.block((0,.754,-.013),(1.429,.369,5.193),"coal",.058)
    m.rounded((0,.844,-2.783),(2.214,.197,.227),"steel",.042)
    m.hull([(.862,1.297,1.417,.128,0,-2.132),(1.348,1.347,1.397,.108,0,-2.117),
            (1.489,1.205,1.354,.104,0,-2.057)],"hull","panel")
    m.rounded((0,1.183,-2.823),(1.163,.492,.117),"armor",.037,side={(1,0):"grille"})
    bars(m,(0,1.498,-2.223),.973,.747)
    m.hull([(.941,1.79,1.337,.102,0,-1.214),(1.673,1.931,1.367,.093,0,-1.233),
            (2.414,1.803,1.156,.082,0,-1.152)],"hull","hull",
           {(1,i):"glass" for i in (0,2,6)})
    m.rounded((0,2.466,-1.182),(2.002,.133,1.41),"hull",.054)
    m.bar((0,1.676,-1.936),(0,2.416,-1.746),.077,.06,"hull")
    m.block((0,2.561,-1.352),(1.672,.129,.281),"alloy",.033)
    # Relieve the underside of the deck over the rear tyres at full travel.
    m.sweep([[(-1.184,y,z),(-1.184,1.2,z),(1.184,1.2,z),(1.184,y,z)] for z,y in
             ((-.488,1.033),(1.058,1.033),(1.282,1.19),(1.654,1.19),(1.878,1.033),(2.753,1.033))],"armor")
    machines.treatment_bay(m)
    m.hull([(2.741,2.32,3.163,.132,0,1.128),(3.08,2.271,3.127,.194,0,1.132),
            (3.187,1.766,3.031,.224,0,1.134)],"cream","cream")
    aid_roof(m,3.187)
    for s in SIDES:
        m.block((s*.619,2.681,-1.352),(.473,.177,.287),"team",.078)
        m.rounded((s*.915,1.233,-2.218),(.529,.176,1.121),"armor",.059)
        m.pipe((s*.905,1.131,-2.664),(s*.905,1.131,-2.838),.179,"rim",cap="lamp",n=14)
        m.block((s*.948,1.626,-1.127),(.078,.111,.987),"team")
        m.block((s*.921,1.992,-.681),(.084,.937,.136),"hull")
        m.rounded((s*.946,.712,-.568),(.478,.166,.546),"alloy",.045,top="vent")
        m.block((s*.929,.69,2.117),(.439,.713,.055),"rubber")
        m.rounded((s*.891,.787,.189),(.507,.474,1.093),"armor",.041)
        m.block((s*.91,.98,2.744),(.29,.129,.084),"red")
        m.rounded((s*1.133,2.664,1.117),(.119,.219,2.803),"trim",.032)
        for z in (.213,1.117,2.021):
            m.block((s*1.194,2.664,z),(.025,.142,.737),"glass")
        for z in (-.314,2.554):
            m.block((s*1.151,2.031,z),(.081,1.821,.117),"alloy",.022)
            d.block((s*1.194,2.738,z),(.026,.159,.089),"amber" if z<0 else "red")
            rail(d,(s*1.164,1.414,z),(s*1.164,2.411,z),(s*.092,0,0))
        d.tube([(s*.928,2.233,-1.623),(s*1.203,2.181,-1.748),
                (s*1.204,1.958,-1.748),(s*.937,1.817,-1.626)],.028,"alloy")
        d.rounded((s*1.204,2.064,-1.748),(.166,.27,.086),"steel",.023,side={(1,4):"glass"})
    return m


def workshop():
    """Flat-front mobile machine shop. The hatches fold down as side benches."""
    from mathutils import Vector

    m=FieldModel("Workshop")
    stations,track=machines.WORKSHOP_AXLES
    wheels(m,stations,track,.547,.397,centre="Pressed")
    d=m.detail
    m.block((0,.779,-1.776),(.856,.39,1.766),"coal")
    m.block((0,.779,.869),(1.36,.39,3.579),"coal")
    machines.fender(m,1.113,-2.821,-.748,stations[0],.585,1.462,.739,"armor")
    m.hull([(1.379,2.231,2.044,.163,0,-1.791),(1.743,2.219,2.057,.137,0,-1.798),
            (2.346,2.14,1.852,.16,0,-1.696)],"hull","hull",
           {(1,i):"glass" for i in (0,2,6)})
    m.bar((0,1.693,-2.844),(0,2.41,-2.622),.077,.083,"hull")
    m.rounded((0,2.39,-1.736),(2.303,.161,2.069),"armor",.062)
    m.rounded((0,1.234,-2.84),(1.337,.646,.106),"trim",.037,side={(1,0):"vent"})
    m.rounded((0,.763,-2.811),(2.288,.209,.202),"alloy",.035)
    for i in range(5):
        d.block((0,1.039+i*.106,-2.902),(1.216,.034,.019),"steel")
    m.pipe((0,2.448,-1.437),(0,2.546,-1.437),.174,"trim",n=10)
    m.pipe((0,2.531,-1.437),(0,2.709,-1.437),.121,"amber",n=10)
    bars(m,(0,2.483,-2.166),1.54,.473)
    # A narrow spine leaves space for two tool bays ahead of the wheel
    # arches and a deeper power compartment between them at the rear.
    m.block((0,1.347,.715),(1.36,.772,2.818),"night")
    m.hull([(1.686,1.39,3.311,0,0,1.037),(2.09,1.39,3.311,0,0,1.037),
            (2.133,2.208,3.311,0,0,1.037),(2.834,2.208,3.311,0,0,1.037)],"armor")
    m.rounded((0,2.886,1.036),(2.383,.151,3.417),"panel",.043)
    m.block((0,1.004,2.373),(1.36,.09,.52),"steel")
    m.block((0,.824,2.601),(2.225,.184,.157),"alloy")

    # Build all three leaves in the same local frame. The inside face
    # becomes the worktop. The clipped stays travel flat on the outside.
    hinge=1.04
    def bench(name,pivot,hand=0):
        leaf=m.joint(name,pivot)
        turn=rotation(0,90*hand)
        def at(x,y,z):
            return leaf.pivot+turn @ Vector((x,y,z))
        def plate(x,y,z,size,tile):
            leaf.block(at(x,y,z),size,tile,rot=turn)
        if hand:
            # The short end hinges between the wheels. The long outer
            # surface stows above the arch, with the stripe as its stiffener.
            aft=-hand*.762
            plate(0,.231,0,(1.304,.42,.078),"panel")
            plate(0,.261,-.05,(1.227,.36,.028),"plank")
            plate(aft,.753,0,(2.828,.624,.078),"panel")
            plate(aft,.738,-.05,(2.751,.594,.028),"silver")
            plate(aft,.864,.053,(2.777,.157,.034),"team")
        else:
            plate(0,.322,0,(1.304,.602,.078),"panel")
            plate(0,.337,-.05,(1.227,.512,.028),"steel")
            plate(0,.487,.053,(1.253,.137,.034),"hazard")
        leaf.pipe(at(-.659,0,0),at(.659,0,0),.058,"steel",n=8)
        for s in SIDES:
            m.block(at(s*.703,0,-.05),(.084,.179,.227),"alloy",rot=turn)
            plate(s*.339,.241,.059,(.576,.067,.052),"steel")
            plate(s*.585,.241,.066,(.095,.107,.082),"trim")
            plate(s*.065,.241,.066,(.045,.154,.082),"rubber")
        if hand>0:
            # The jaws stow inside the open end of the tool rack.
            plate(.428,.762,-.112,(.216,.204,.104),"red")
            for y in (.696,.828):
                plate(.428,y,-.191,(.246,.055,.071),"steel")
            leaf.pipe(at(.428,.853,-.14),at(.428,.949,-.14),.031,"silver",n=6)
        elif hand<0:
            # A shallow parts channel along the far edge.
            for y in (.93,1.016):
                plate(0,y,-.083,(1.164,.022,.042),"alloy")
            for x in (-.57,.17,.57):
                plate(x,.973,-.083,(.024,.066,.042),"alloy")

    for s,side in zip(SIDES,"LR"):
        m.block((s*.914,1.242,-2.814),(.387,.237,.116),"lamp",.032)
        m.block((s*.906,1.583,-2.819),(.395,.123,.069),"team")
        m.block((s*1.075,2.006,-.957),(.098,.728,.156),"hull")
        d.bar((s*.11,1.809,-2.819),(s*.783,1.99,-2.76),.026,.039,"trim")
        rail(d,(s*1.119,2.386,-2.426),(s*1.119,2.036,-2.426),(s*.227,0,-.073))
        d.rounded((s*1.347,2.195,-2.513),(.159,.329,.107),"trim",.025,side={(1,4):"glass"})
        arch(m,s*.973,stations[1],.755,.449,.58)
        m.block((s*.841,1.741,1.874),(.352,.742,1.63),"dust")
        m.block((s*.909,1.159,2.631),(.488,.508,.237),"armor")
        m.block((s*.91,.98,2.778),(.318,.145,.078),"red")
        # Upper lockers carry the long team stripe even with the benches down.
        for z in (-.555,2.598):
            m.block((s*1.087,2.26,z),(.211,1.127,.217),"hull")
        for z in (.264,1.739):
            m.block((s*1.123,2.467,z),(.061,.645,1.399),"panel")
            d.block((s*1.164,2.218,z),(.048,.063,.31),"alloy")
        m.block((s*1.161,2.409,1.003),(.029,.271,2.904),"team")
        m.block((s*1.16,2.661,1.741),(.033,.178,.99),"louver")
        m.block((s*.487,2.266,2.702),(.934,.986,.058),"panel")
        d.block((s*.129,2.185,2.745),(.056,.26,.053),"steel")
        d.block((s*.876,2.651,2.741),(.092,.081,.039),"red")

        # Jack sleeves double as the front jambs of the side cabinets.
        m.block((s*.85,.792,.262),(.36,.389,1.473),"dust")
        m.block((s*.91,1.573,-.526),(.48,1.126,.211),"armor")
        m.block((s*.843,1.573,1.046),(.346,1.126,.211),"armor")
        m.block((s*1.033,.832,-.566),(.216,.582,.227),"alloy")
        m.pipe((s*1.033,.423,-.566),(s*1.033,.566,-.566),.079,"steel",n=6)
        m.block((s*1.033,.406,-.566),(.282,.085,.286),"hazard")
        m.block((s*.848,1.014,.256),(.34,.082,1.392),"steel")
        m.block((s*.702,1.573,-.083),(.636,.961,.079),"alloy",
                rot=rotation(0,-90*s),front="grille")
        for y,tile in ((1.302,"panel"),(1.726,"red" if s>0 else "olive")):
            m.block((s*.833,y,.586),(.322,.379,.597),tile)
            d.block((s*1.001,y+.034,.586),(.035,.043,.324),"steel")
        bench("Door"+side,(s*1.136,hinge,.26),s)

    # Spanners on the right, restrained bottles on the left.
    d.block((.754,1.685,-.086),(.038,.058,.54),"alloy")
    for i in range(3):
        z=-.285+i*.182
        d.bar((.765,1.24+i*.106,z),(.765,1.773,z),.036,.046,"silver")
        for s in SIDES:
            d.bar((.766,1.757,z),(.766,1.835,z+s*.051),.038,.034,"silver")
    for z,tile in ((-.239,"red"),(.032,"olive")):
        m.lathe((-.883,1.054,z),(-.883,1.597,z),[(0,.112),(.83,.112),(.946,.057),(1,.045)],tile,8)
        d.pipe((-.883,1.593,z),(-.883,1.659,z),.039,"amber",n=6)
    m.block((-.874,1.342,-.105),(.274,.066,.534),"web",.077)

    # The rear leaf uncovers a vented power unit and a cable reel.
    m.block((-.273,1.345,2.338),(.773,.548,.438),"olive",rot=rotation(0,180),front="louver")
    m.block((.174,1.378,2.374),(.043,.669,.517),"steel")
    m.pipe((.44,1.379,2.12),(.44,1.379,2.554),.215,"rubber",cap="amber",n=12)
    d.pipe((.44,1.379,2.552),(.44,1.379,2.596),.091,"alloy",cap="steel",n=8)
    d.block((-.278,1.593,2.568),(.577,.074,.058),"lamp")
    bench("Gate",(0,hinge,2.748))
    # A compact folded jib sits on one roof rail, leaving room for a tool chest.
    m.rounded((.597,3.111,1.769),(.843,.336,1.552),"olive",.058)
    for z in (1.267,2.249):
        m.block((.596,3.127,z),(.862,.352,.109),"web")
    m.pipe((-.553,2.929,1.942),(-.553,3.179,1.942),.454,"alloy",cap="steel",n=11)
    base,elbow,end=(-.553,3.129,1.924),(-.553,3.837,1.422),(-.553,3.581,-.489)
    m.bar(base,elbow,.411,.385,"amber",.046)
    m.bar(elbow,end,.366,.302,"amber",.031)
    m.bar((-.55,3.721,.714),(-.55,3.654,.183),.388,.336,"hazard")
    for x,y,z in (base,elbow,end):
        m.pipe((x-.227,y,z),(x+.227,y,z),.186,"amber",cap="steel",n=10)
    m.pipe((-.553,3.144,1.604),(-.553,3.394,1.116),.092,"alloy",n=8)
    m.pipe((-.553,3.394,1.116),(-.553,3.626,.664),.049,"silver",n=8)
    m.pipe(end,(-.553,3.243,-.489),.039,"trim",n=6)
    m.tube([(-.553,3.25,-.489),(-.553,3.136,-.558),(-.553,3.071,-.506),
            (-.553,3.061,-.412),(-.553,3.154,-.357)],.041,"alloy",7)
    m.block((-.553,2.997,-.446),(.24,.084,.269),"trim")
    return m


def digger_cab(frame,m):
    """Right-hand glazed cab with an overhanging guard and semicircular ballast."""
    d=frame.joint("Cab_Detail",m.pivot)
    m.rounded((0,1.501,.258),(3.061,.366,3.946),"armor",.074,cut=.289)
    m.hull([(1.584,3.094,2.337,.501,0,1.454),(2.293,3.257,2.603,.711,0,1.538),
            (2.834,3.193,2.493,.673,0,1.501),(2.915,3.047,2.348,.628,0,1.485)],
           "hull","armor",{(1,i):"panel" for i in (2,4,6)})
    m.block((0,2.457,2.83),(1.752,.279,.075),"team",.028,rotation(-9))
    m.rounded((0,2.932,1.454),(2.237,.105,1.499),"steel",.045,top="vent",cut=.221)
    m.rounded((.843,1.944,-.842),(1.329,.621,2.136),"hull",.091,cut=.143)
    # One reflection per face. The waist rail and projecting guard carry the
    # break in the silhouette, with the glass recessed behind both.
    sill,head,post = 2.209,3.486,.616
    front,back = -1.891,.161
    m.hull([(y,2*post-.054,back-z,.083,.843,(back+z)/2) for y,z in ((sill,front),(head,front-.052))],
           "armor",side={(0,i):"glass" for i in (0,2,6)})
    m.rounded((.843,3.526,-.87),(1.497,.132,2.301),"hull",.05,cut=.171)
    bars(m,(.846,3.605,-1.059),1.253,.92)
    m.pipe((1.19,3.576,.016),(1.19,3.653,.016),.099,"amber",cap="lamp")
    for s in SIDES:
        x=.843+s*post
        m.tube([(x,sill-.13,front+.082),(x,2.797,front-.1),(x,head,front+.051),
                (x,3.644,-1.786),(x,3.644,back-.046),(x,sill-.13,back-.046)],.062,"armor",8)
        m.block((x,(sill+head)/2,-.534),(.103,head-sill,.118),"trim")
        m.block((x,2.797,-.927),(.088,.081,2.153),"armor")
        m.block((x,3.408,-1.902),(.278,.166,.207),"trim",.026,front="lamp")
        for z in (.976,1.645):
            m.rounded((s*1.617,2.402,z),(.061,.532,.551),"alloy",.024,
                      side={(1,2 if s>0 else 6):"louver"})
        m.block((s*.724,1.803,2.728),(.294,.151,.062),"red")
        rail(d,(s*1.219,2.847,.779),(s*1.219,2.847,2.089),(0,.271,0))
        m.rounded((s*1.501,1.603,-.706),(.316,.148,1.441),"steel",.049,top="grille")
        d.tube([(s*1.548,1.543,-1.231),(s*1.548,1.292,-1.231),
                (s*1.548,1.292,-.466),(s*1.548,1.559,-.466)],.039,"alloy",7)
    m.block((.843,2.797,-1.955),(1.262,.081,.116),"armor")
    d.pipe((.373,2.185,-1.837),(.373,2.185,-1.938),.044,"trim")
    d.bar((.373,2.185,-1.919),(1.234,2.673,-1.938),.034,.041,"trim")
    m.rounded((-1.184,2.044,-.497),(.627,.832,1.459),"armor",.088,top="panel")
    m.pipe((-1.089,2.411,-.329),(-1.089,3.201,-.329),.122,"alloy",n=12)
    m.lathe((-1.089,3.132,-.329),(-1.089,3.362,-.329),
            [(0,.194),(.621,.228),(.828,.232),(1,.145)],"steel",12,top="trim")
    for i in range(5):
        m.block((-1.501,2.119,-.934+.202*i),(.053,.436,.107),"louver")
    for z in (-1.168,-.016):
        d.tube([(-1.322,2.316,z),(-1.394,2.963,z),(-1.386,3.022,z)],.031,"alloy")
    d.pipe((-1.386,3.022,-1.168),(-1.386,3.022,-.016),.03,"steel")
    return d


def digger():
    return machines.mole(digger_cab,straight=True)
