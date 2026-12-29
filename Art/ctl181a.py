"""Mengshi CTL-181A protected medical vehicle, Chinese S2.

The 7.00 by 2.38 m envelope and 3.60 + 1.20 m axle spacing describe the
related six-wheel carrier. The medical box, roof, crew and litter positions
are estimates from the CCTV footage. The forward armour, windows, tyres and
independent suspension are from the same family as the CSK181. The shorter
rear cab doors clear the first trailing axle. No gun ring on this roof.

https://www.armyrecognition.com/archives/archives-land-defense/land-defense-2023/china-adds-new-mengshi-based-recon-vehicle-and-armored-ambulance-to-its-arsenal
https://www.armyrecognition.com/archives/archives-land-defense/land-defense-2023/china-unified-6x6-platform-enhances-pla-s-latest-rocketry-arsenal
https://en.wikipedia.org/wiki/Dongfeng_Mengshi
Six-wheel rescue chassis, front, side and rear orthogonal photographs
https://www.ynwarrior.com/Vehicle-And-Chassis-Gallery-10-Dongfeng-Mengshi-6x6-Off-road-Combat-Rescue-Vehicle-id47533726.html
Army ambulance front, rear, high quarter, right flank and open compartment
https://www.sohu.com/a/801858033_121406300
https://q2.itc.cn/images01/20240819/50918a5eb4324e9b8d8f513a98444a82.jpeg
https://q4.itc.cn/images01/20240819/19257df0b2cc4440843e36a92068e213.jpeg
https://q6.itc.cn/images01/20240819/bb9f8da080ef4f96b7843f0655b0922d.jpeg
https://q0.itc.cn/images01/20240819/580bf1e24acc4d54b905a74227932db3.jpeg
https://q1.itc.cn/images01/20240819/61dcdfc135ac473d94a3bdf91ab69a04.jpeg
"""

from armour import Assembly, SIDES, Vector, across, breach, debris, rotation
from csk181 import FLANKS, doors, flank, nose, running_gear, tyre, windscreen
from machines import studs


CAB = -.6765
FRONT = CAB-2
AXLES = FRONT,FRONT+3.6,FRONT+4.8
FLOOR = 1.159
END = 3.5


def forward(m):
    # Build matching cab parts in the CSK cab frame, before the chassis and axles.
    p = m.body
    d = m.joint("Detail")
    nose(m)
    p.hull([(.573,1.688,2.48,.102,0,-.02),(.708,2.021,2.549,.031,0,-.01)],"armor")
    p.hull([(.673,1.931,.181,.022,0,-1.245),(1.544,2.211,.189,.04,0,-1.248)],"hull")
    p.hull([(1.522,2.197,.156,.037,0,-1.214),(2.098,1.876,.146,.037,0,-.956)],"armor")
    p.hull([(2.035,1.966,2.122,.034,0,.102),(2.125,1.891,2.106,.048,0,.102)],"hull")
    for s,side in FLANKS:
        windscreen(d,s)
        doors(m,s,side,medical=True)
        flank(p,s,[(.662,-1.336,-1.095),(1.524,-1.335,-1.095),(2.082,-.98,-.879)],"hull")
        flank(p,s,[(.664,-.113,.202),(1.524,-.113,.202),(2.091,-.113,.202)],"hull")
        flank(p,s,[(.661,1.022,1.21),(1.524,1.022,1.22),(2.094,1.022,1.159)],"hull")
        p.block((s*.939,.66,-.071),(.185,.114,2.358),"armor",.018)
        # Door seals on the frame, so that no light passes at the hinges or over the doors.
        for a,rake in ((-1.12,.208),(-.157,0),(.177,0),(.981,0)):
            flank(p,s,[(.7,a,a+.07),(1.524,a,a+.07),(2.026,a+rake,a+rake+.07)],"rubber",.012,-.078)
        flank(p,s,[(1.985,-.912,1.051),(2.06,-.912,1.051)],"rubber",.012,-.078)
    origin = Vector((0,0,CAB))
    for name,part in m.parts.items():
        part.verts = [Vector(v)+origin for v in part.verts]
        if name.startswith(("CabDoor","SideDoor")):
            part.pivot += origin
    # Spare carried horizontally above the windscreen.
    for s in SIDES:
        d.rounded((s*.212,2.148,-1.166),(.065,.049,.951),"hub",.009)
        d.rounded((s*.568,1.006,-1.226),(.447,.169,.426),"vinyl",.033)
        d.rounded((s*.568,1.373,-1.028),(.453,.587,.093),"vinyl",.029,rotation(x=8))
        d.rounded((s*.568,1.715,-.974),(.27,.161,.091),"vinyl",.021)
        m.joint("SeatDriver" if s<0 else "SeatCabR",(s*.568,1.091,-1.226))
    p.pipe((0,2.12,-1.187),(0,2.393,-1.187),.135,"hub",n=20)
    tyre(d,(0,2.341,-1.187),(0,1,0),spare=True)
    d.bar((-.167,2.557,-1.187),(.167,2.557,-1.187),.026,.055,"alloy")
    d.block((0,1.32,-1.78),(1.929,.271,.243),"trim",.038)
    d.pipe((-.568,1.215,-1.761),(-.568,1.375,-1.535),.028,"trim")
    d.ring((-.568,1.375,-1.535),.184,.013,"rubber",rotation(x=53))
    d.rounded((.543,.958,-.041),(.524,.171,.497),"vinyl",.024)
    d.rounded((.543,1.342,.187),(.504,.642,.084),"vinyl",.025)
    m.joint("SeatMedic",(.543,1.044,-.041))


def shell(m):
    p = m.body
    p.hull([(.398,.726,6.297,.101,0,-.01),(.653,.908,6.612,.055,0,-.012)],"coal")
    p.hull([(.568,1.483,3.469,.067,0,1.638),(1.16,1.566,3.498,.043,0,1.652)],"armor")
    # Flush lockers over the tandem wheel wells, folded upper shoulders.
    for s in SIDES:
        across(p,s*.764,s*1.186,[(.355,.681),(.549,1.022),(.684,1.15),
               (1.165,1.15),(1.465,.809),(1.58,.809),(1.865,1.15),
               (2.372,1.15),(2.761,.699),(3.398,.699),(3.398,1.267),(.355,1.267)],"hull")
        p.block((s*.852,1.111,1.902),(.355,.144,3.078),"armor",.015)
        p.block((s*1.105,1.861,1.92),(.117,1.34,3.042),"hull",.017)
        for z in (1.178,2.679):
            for y in (1.555,2.185):
                p.rounded((s*1.168,y,z),(.038,.604,1.479),"panel",.008)
        p.sweep([[(s*x,y,z) for x,y in ((1.163,2.478),(1.163,2.544),(.812,2.788),
                  (.768,2.698),(1.058,2.467))][::-s] for z in (.405,3.442)],"armor")
        p.block((s*.987,1.79,3.388),(.355,1.424,.109),"armor",.013)
        p.hull([(2.391,.267,.104,.006,s*1.031,3.391),
                (2.529,.388,.104,.006,s*.966,3.391),
                (2.69,.294,.104,.006,s*.797,3.391)],"armor")
    p.block((0,2.741,1.925),(1.625,.093,3.047),"hull",.018)
    p.hull([(1.093,2.217,.09,.028,0,.411),(2.49,2.316,.119,.027,0,.401),
            (2.782,1.606,.121,.032,0,.366)],"armor")
    p.block((0,1.108,1.927),(1.976,.102,3.018),"grip",.008)
    for side,s in zip("LR",SIDES):
        door = m.joint("Door"+side,(s*.965,1.787,3.458))
        door.hull([(1.169,.932,.071,.006,s*.472,3.451),
                   (2.427,.932,.071,.006,s*.472,3.451),
                   (2.614,.675,.071,.006,s*.3435,3.451)],"panel")
    p.block((0,2.691,3.392),(1.515,.146,.104),"armor",.018)
    p.block((0,.974,3.37),(2.291,.36,.114),"armor",.015)
    step=m.joint("Step_Detail",(0,.798,3.423))
    step.rounded((0,.65,3.426),(.824,.296,.045),"grip",.012)
    m.hit("Hull",(0,1.587,-.003),(2.344,2.347,6.901))
    m.hit("Engine",(0,1.078,CAB-2.033),(1.547,.947,1.246))


def lockers(m):
    d = m.parts["Detail"]
    for s in SIDES:
        # Four locker doors. The upper rear pair carry the observation ports.
        for z in (1.178,2.679):
            for h in (1.827,2.464):
                for t in SIDES:
                    a = z+t*.503
                    d.rounded((s*1.19,h,a),(.016,.096,.084),"hub",.005)
                    d.pipe((s*1.204,h,a-.047),(s*1.204,h,a+.047),.018,"armor",n=10)
                    for y in (h-.033,h+.033):
                        d.stud((s*1.201,y,a),(s,0,0),.009)
            for t in SIDES:
                a = z+t*.559
                d.rounded((s*1.19,1.369,a),(.019,.124,.084),"hub",.008)
                d.rounded((s*1.2,1.369,a),(.009,.093,.064),"coal",.004)
                d.pipe((s*1.208,1.342,a),(s*1.208,1.392,a),.011,"alloy",n=8)
        d.rounded((s*1.192,2.22,2.591),(.042,.312,.387),"armor",.014)
        d.rounded((s*1.214,2.22,2.591),(.016,.254,.324),"rubber",.006)
        d.block((s*1.224,2.22,2.591),(.009,.219,.282),"glass")
        d.block((s*1.183,1.206,1.916),(.038,.052,2.993),"hub",.007)
        for y in (1.215,2.526):
            studs(d,(s*1.196,y,.451),(s*1.196,y,3.341),14,.009,"armor",(s,0,0))
        d.aid((s*1.187,1.847,1.174),(s,0,0),.892,roundel=True)
        # The roof has a low central hatch, two lifting rails and a rear light bar.
        d.tube([(s*.733,y,z) for y,z in ((2.77,.498),(2.854,.552),(2.857,3.175),
                (2.791,3.302))],.018,"hub",10)
        for z in (.544,1.454,2.334,3.19):
            d.block((s*.732,2.797,z),(.117,.029,.106),"panel",.006)
            d.pipe((s*.733,2.797,z),(s*.733,2.856,z),.017,"hub")
            d.stud((s*.697,2.809,z),r=.012)
        d.rounded((s*.612,2.805,3.315),(.177,.051,.196),"hub",.013)
        d.rounded((s*.612,2.854,3.324),(.137,.083,.139),"blue",.014)
        d.rounded((s*.612,2.843,3.34),(.14,.015,.132),"silver",.004)
        d.rounded((s*.644,2.159,-1.33),(.137,.083,.265),"hub",.013)
        d.block((s*.644,2.203,-1.339),(.128,.044,.212),"light",.009)
        d.pipe((s*.426,2.613,.369),(s*.426,2.613,.277),.047,"hub",cap="lamp",n=16)
    d.rounded((0,2.798,1.576),(1.101,.04,1.44),"hub",.013,cut=.083)
    d.rounded((0,2.826,1.576),(1.071,.038,1.39),"panel",.011,cut=.08)
    d.aid((0,2.845,1.58),(0,1,0),.94,roundel=True)
    for z in (1.049,2.09):
        d.pipe((-.574,2.839,z-.074),(-.574,2.839,z+.074),.022,"hub")
        d.handle((.479,2.842,z),.147,.043,.01,"hub",rotation(y=90))
    d.rounded((0,2.797,.588),(.726,.074,.269),"armor",.018)
    for i in range(13):
        d.block(((i-6)*.048,2.842,.598),(.026,.026,.211),"trim",.005,rotation(z=12))
    d.rounded((0,2.826,3.326),(.598,.093,.207),"trim",.016)
    for i in range(6):
        d.block(((i-2.5)*.086,2.831,3.431),(.074,.043,.016),"lamp",.004)
    m.joint("RoofLight",(.612,2.899,3.327))


def access(m):
    d = m.parts["Detail"]
    for s,side in FLANKS:
        panel = m.parts["Door"+side]
        for y in (1.444,2.317):
            d.rounded((s*1.017,y,3.459),(.126,.067,.043),"hub",.008)
            panel.rounded((s*.885,y,3.496),(.122,.081,.026),"hub",.006)
            panel.pipe((s*.962,y-.054,3.485),(s*.962,y+.054,3.485),.023,"alloy",n=10)
            for x in (.842,.914):
                panel.stud((s*x,y,3.509),(0,0,1),.011,"alloy")
        panel.rounded((s*.471,1.843,3.414),(.889,1.318,.024),"interior",.008,cut=.084)
        panel.pipe((s*.102,1.897,3.472),(s*.102,1.897,3.527),.031,"hub",n=12)
        panel.bar((s*.102,1.897,3.527),(s*.237,1.897,3.527),.025,.029,"trim",.006)
        panel.handle((s*.134,1.612,3.391),.189,.042,.013,"trim",rotation(x=-90))
        if s<0:
            for z in (3.405,3.489):
                panel.rounded((-.544,2.242,z),(.372,.307,.029),"hub",.012)
                panel.rounded((-.544,2.242,z+(.017 if z>3.45 else -.017)),(.28,.204,.014),"glass",.005)
        else:
            panel.aid((.507,1.633,3.487),(0,0,1),.634,roundel=True)
        d.rounded((s*.911,.97,3.432),(.381,.242,.058),"hub",.011)
        for i,key in enumerate(("red","red","amber","light")):
            d.rounded((s*(.787+i*.082),.984,3.47),(.077,.114,.037),key,.008)
        d.pipe((s*.928,.795,3.387),(s*.928,.795,3.456),.063,"armor",cap="trim",n=16)
        d.ring((s*.928,.785,3.459),.043,.009,"silver",rotation(x=90),16)
        d.block((s*.497,1.154,3.362),(.957,.024,.146),"alloy",.006)
        d.pipe((s*.421,.797,3.424),(s*.529,.797,3.424),.028,"steel",n=14)
        d.bar((s*.482,.799,3.423),(s*.482,.874,3.298),.043,.049,"hub")
        for wheel in AXLES[1:]:
            d.tube([(s*1.184,y,wheel+z) for y,z in ((.827,-.548),(1.039,-.365),
                    (1.151,-.231),(1.151,.227),(1.036,.354),(.82,.547))],.012,"hub")
        d.block((s*.984,.672,2.779),(.393,.423,.028),"rubber",.009,rotation(x=8))
    step=m.parts["Step_Detail"]
    for i in range(12):
        step.block(((i-5.5)*.065,.648,3.452),(.026,.234,.008),"trim",.004)
    m.joint("TailLight",(.842,.984,3.494))
    m.joint("LoadingLight",(.951,.984,3.494))


def ward(m):
    # Four side seats and a clear centre for the extending litter seen in the rear view.
    d=m.parts["Detail"]
    d.block((0,1.865,.492),(1.988,1.393,.027),"interior")
    d.block((0,2.68,1.92),(1.538,.04,2.802),"interior")
    for s in SIDES:
        d.block((s*1.036,1.837,1.902),(.024,1.331,2.903),"interior")
        d.bar((s*.722,2.599,.536),(s*.722,2.599,3.278),.05,.043,"silver")
        for z in (1.234,2.431):
            d.rounded((s*.529,2.652,z),(.095,.022,.683),"light",.008)
            d.rounded((s*.809,1.346,z),(.419,.359,1.095),"interior",.014)
            d.rounded((s*.809,1.565,z),(.43,.094,1.083),"vinyl",.028)
            d.rounded((s*.958,1.895,z),(.091,.579,1.08),"vinyl",.031)
            for t in SIDES:
                d.bar((s*.893,2.126,z+t*.403),(s*.689,1.622,z+t*.212),.037,.019,"trim")
        d.block((s*.295,1.195,2.053),(.036,.071,2.543),"silver")
        d.pipe((s*.274,1.398,.866),(s*.274,1.398,3.245),.021,"alloy")
        for z in (1.144,2.791):
            d.bar((s*.279,1.196,z),(s*.279,1.397,z+.25),.024,.028,"hub")
            d.bar((s*.279,1.196,z+.25),(s*.279,1.397,z),.024,.028,"hub")
    for i in range(4):
        m.joint("SeatPassenger"+str(i),((-.801 if i<2 else .801),1.612,1.234+(i%2)*1.197))
    d.rounded((0,1.41,2.07),(.57,.039,2.097),"alloy",.009)
    d.rounded((0,1.483,2.07),(.532,.117,2.029),"canvas",.026)
    for z in (1.61,2.547):
        d.block((0,1.544,z),(.519,.017,.071),"trim")


def ctl181a():
    m = Assembly("ChinaAmbulance",dict(hull="565a3e",armor="4d523a",panel="575b40",
                 hub="464a37",grip="4b5038",weld="4d5038",canvas="60624b",ink="eee9d1",
                 interior="beb8a6",vinyl="4a524c",light="e6deca",blue="1e4a72"),
                 screen=(.951,1.59,1.998))
    forward(m)
    shell(m)
    lockers(m)
    access(m)
    ward(m)
    running_gear(m,AXLES)
    breach(m,(.114,1.497,CAB-1.861),.399)
    debris(m,1.164,3.4)
    return m


def master():
    ctl181a().build(service=.75,dust=.458,
        wear=[((s*1.067,-z,.665),(5,2.85,4)) for s in SIDES for z in (CAB-.624,CAB+.661)]+
             [((0,-3.418,1.177),(1.5,4,4.5))],fuel=[(-1.148,-.422,1.346)])
