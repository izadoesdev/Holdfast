"""Free Towns co-operative Branik lorries and Dorel public works excavator."""
from machines import (SIDES, FieldModel, breach, cab_detail, debris,
                      fender, freight, lights, mole, truck_gate, wheels)
from mathutils import Vector


def stripes(m, x, y, z, width):
    for offset in (-.137,0,.137):
        m.block((x,y,z+offset),(width,.016,.072),"white")


def branik(name, paint):
    m=FieldModel(name)
    wheels(m,(-2.736,1.556,3.019),1.035,.57,.437,centre="Utility")
    m.block((0,.786,.038),(1.388,.382,7.927),"coal",.096)
    fender(m,1.202,-4.04,-1.477,-2.736,.608,1.414,.741,"dust")
    # Forward-control cab with a pressed waist, wraparound glass and sun peak.
    m.hull([(1.39,2.38,2.544,.205,0,-2.756),(1.927,2.46,2.621,.237,0,-2.762),
            (2.041,2.406,2.608,.214,0,-2.762),(2.799,2.34,2.3,.176,0,-2.653)],
           paint,"cream",{(2,i):"glass" if i in (0,1,2,6,7) else "trim" for i in range(8)})
    m.rounded((0,2.818,-2.668),(2.43,.133,2.367),"cream",.05,cut=.2)
    m.rounded((0,2.792,-3.889),(2.325,.079,.473),paint,.029,cut=.11)
    m.rounded((0,2.906,-2.778),(1.855,.067,1.037),"team",.03)
    stripes(m,0,2.944,-2.778,1.11)
    m.rounded((-.436,2.918,-2.015),(.755,.094,.477),"alloy",.027,top="vent")
    m.rounded((0,1.567,-4.063),(1.437,.685,.153),"silver",.053)
    m.block((0,1.562,-4.139),(1.342,.597,.019),"grille")
    m.block((0,1.64,-4.178),(.287,.116,.044),"cream",.016,front="serial")
    m.block((0,.947,-4.111),(2.493,.31,.278),"alloy",.098)
    lights(m,.956,1.334,-4.081)
    cab_detail(m)
    # Keep the lift's skid paths and suspension clearance on all Branik beds.
    deck=truck_gate(m)
    for s in SIDES:
        m.bar((s*.34,2,-4.084),(s*.34,2.797,-3.804),.049,.057,"trim")
        for z in (-3.56,-2.029,-1.736):
            m.block((s*1.189,2.393,z),(.081,.836,.092),paint)
        m.rounded((s*1.22,1.691,-2.755),(.066,.545,1.723),paint,.023)
        m.block((s*1.262,1.708,-2.761),(.03,.407,1.55),"team")
        for y in (1.6,1.706,1.812):
            m.block((s*1.281,y,-2.968),(.016,.052,.602),"white")
        m.block((s*1.281,1.86,-2.173),(.062,.059,.241),"trim")
        m.bar((s*1.15,2.65,-3.601),(s*1.416,2.552,-3.771),.04,.04,"alloy")
        m.block((s*1.416,2.314,-3.771),(.134,.494,.12),"trim",.03)
        for y in (.524,.799):
            m.block((s*1.105,y,-1.739),(.446,.074,.433),"steel",top="vent")
        m.rounded((s*.972,.815,-.079),(.574,.596,1.811),"steel",.081)
        for z in (-.687,.511):
            m.block((s*.973,.814,z),(.589,.643,.097),"alloy",.042)
        m.block((s*.915,1.327,4.087),(.352,.072,.066),"trim")
    m.pipe((.981,1.119,-1.365),(.981,3.071,-1.365),.087,"rust",cap="night")
    m.pipe((.981,1.463,-1.365),(.981,2.652,-1.365),.129,"alloy")
    return m,deck


def farm():
    m,deck=branik("Hauler","rust")
    rows,gaps=freight(m,deck,("plank","cargo"))
    for s in SIDES:
        for i in range(3):
            m.block((s*1.185,1.464+i*.193,1.445),(.083,.176,5.293),"plank" if i!=1 else "wood")
        for z in (-1.143,*gaps,4.042):
            m.block((s*1.24,1.627,z),(.081,.799,.098),"rust")
            m.detail.block((s*1.25,1.328,z),(.109,.157,.143),"steel")
            for y in (1.464,1.85):
                m.detail.pipe((s*1.276,y,z),(s*1.311,y,z),.029,"alloy",n=6)
        m.bar((s*1.16,1.37,-1.145),(s*1.16,3.237,-1.145),.107,.093,"alloy")
    for y in (2.038,2.382,2.726,3.104):
        m.block((0,y,-1.145),(2.294,.165,.079),"wood")
    sheet=m.joint("Canopy",(0,1.96,-1.174))
    ties=m.joint("Canopy_Detail",sheet.pivot)
    bow=m.joint("Bow_Detail",(0,2.904,4.123))
    # The cloth sags between seams, flattening where it meets the roller.
    _,y,end=bow.pivot
    layers=[]
    stations=[(sheet.pivot.z,.154)]
    for row,seam in zip(rows,(*gaps,end)):
        stations.extend(((row,.052),(seam,.154 if seam!=end else 0)))
    for z,rise in stations:
        crown=[(-.946,y),(-.51,y+rise*.78),(0,y+rise),(.51,y+rise*.78),(.946,y)]
        layers.append([Vector((x,h,z)) for x,h in crown]+
                      [Vector((x,h-.032,z)) for x,h in reversed(crown)])
    sheet.sweep(layers,"canvas",wrap=True)
    bow.pipe((-.988,y,end),(.988,y,end),.086,"canvasroll",n=12)
    for s in SIDES:
        bow.pipe((s*.881,y,end),(s*1.016,y,end),.096,"alloy",cap="steel",n=12)
        m.block((s*.964,2.854,1.485),(.061,.074,5.325),"steel")
        m.bar((s*1.19,1.93,4.036),(s*.964,2.86,4.036),.068,.071,"alloy")
        for z in gaps:
            sheet.bar((s*.964,y,z),(s*.782,y+.048,z),.031,.097,"web")
            ties.block((s*.956,y,z),(.094,.055,.138),"steel")
            m.bar((s*1.194,1.933,z),(s*.964,2.853,z),.066,.069,"rust")
    return m


def deck_cover(m, half, y, start, end):
    """A narrow retracting sheet. Stock, side runners and the roller stay rigid."""
    sheet=m.joint("Canopy",(0,y,start))
    roll=m.joint("Bow_Detail",(0,y,end))
    mid=(start+end)*.5
    sheet.rounded((0,y,mid),(2*half,.039,end-start),"canvasroll",.014)
    roll.pipe((-half,y,end),(half,y,end),.066,"tarp",n=12)
    for s in SIDES:
        x=s*half
        m.block((x+s*.028,y-.037,mid),(.049,.088,end-start+.17),"steel")
        sheet.block((x-s*.045,y+.021,mid),(.046,.011,end-start),"web")
        roll.pipe((x-s*.04,y,end),(x+s*.001,y,end),.071,"alloy",cap="steel",n=10)


def dairy():
    m,deck=branik("Bowser","cream")
    load=m.joint("Freight",(0,deck,1.494))
    m.lathe((0,2.303,-1.124),(0,2.303,3.724),
            [(0,.541),(.016,.751),(.044,.847),(.079,.892),(.921,.892),
             (.956,.847),(.984,.751),(1,.541)],"cream",24,top="silver")
    for z in (-.61,1.3,3.15):
        m.block((0,1.458,z),(1.917,.187,.213),"alloy",.053)
        m.pipe((0,2.303,z-.073),(0,2.303,z+.073),.911,"steel",n=24)
        for s in SIDES:
            m.bar((s*.86,1.51,z),(s*.636,1.724,z),.149,.133,"rust")
    deck_cover(m,.354,3.278,-.793,3.27)
    for z in (.287,2.232):
        m.pipe((0,3.128,z),(0,3.248,z),.291,"steel",cap="vent",n=16)
    for s in SIDES:
        for z in (-.563,1.3,3.085):
            m.block((s*.382,3.156,z),(.068,.212,.078),"alloy")
        x=s*.975
        m.rounded((x,2.321,1.272),(.117,.526,3.96),"team",.052)
        for y in (2.189,2.321,2.453):
            m.block((s*1.038,y,1.272),(.021,.073,1.176),"white")
        m.rounded((s*1.1,1.591,1.332),(.296,.453,4.871),"silver",.048,top="grille")
        m.pipe((s*1.109,1.909,-.972),(s*1.109,1.909,3.685),.084,"rubber",cap="steel")
        for z in (-.61,1.3,3.15):
            m.block((x,2.204,z),(.154,.816,.092),"alloy")
            m.detail.pipe((s*1.109,1.909,z-.061),(s*1.109,1.909,z+.061),.096,"silver")
        m.block((s*1.047,2.294,2.717),(.073,.819,.142),"trim")
        load.block((s*1.088,2.27,2.717),(.016,.717,.084),"amber")
        for i in range(5):
            m.detail.block((s*1.1,2+i*.14,2.674),(.015,.017,.069),"cream")
        m.tube([(s*.334,1.365,3.932),(s*.334,3.211,3.932),
                (s*.334,3.316,3.733),(s*.334,3.176,3.168)],.033,"steel")
    for i in range(6):
        m.detail.block((0,1.618+i*.289,3.932),(.688,.047,.058),"alloy")
    m.pipe((0,2.203,3.687),(0,2.203,3.876),.137,"steel",cap="night")
    return m


def log_stack(m, floor, front, rear, ties, colour):
    # District loads stay lashed in transit. Only the depot trucks use a moving Freight joint.
    radius=.26
    pitch=radius*3**.5
    for row,count in enumerate((4,3,2)):
        y=floor+radius+row*pitch
        for i in range(count):
            x=(2*i-count+1)*radius
            start=front+.057*((i+row)%4)
            end=rear-.081*((2*i+row)%5)
            m.pipe((x,y,start),(x,y,end),radius,"log" if (i+row)%3 else "wood",cap="plank",n=12)
            m.detail.pipe((x,y,end-.02),(x,y,end+.014),.173,"wood",cap="rope",n=12)
    # Follow the outside tangents of the stack around both shoulders.
    low=floor+radius
    top=low+2*pitch
    edge=[(4*radius,floor),(4*radius,low),(3*radius+pitch/2,low+radius/2),
          (radius+pitch/2,top+radius/2),(1.5*radius,top+pitch/2),(radius,top+radius)]
    for z in ties:
        m.block((0,top+radius,z),(2*radius,.047,.113),colour)
        for s in SIDES:
            for (x,y),(u,v) in zip(edge,edge[1:]):
                m.bar((s*x,y,z),(s*u,v,z),.047,.113,colour)
            m.block((s*4*radius,floor,z),(.115,.29,.15),"alloy")


def logging():
    m,deck=branik("Highland","olive")
    load=m.joint("Freight",(0,deck,1.494))
    for s in SIDES:
        m.tube([(s*.79,.951,-4.207),(s*.79,1.208,-4.334),
                (s*.79,1.907,-4.334),(s*.79,1.964,-4.019)],.044,"rust",8)
    for y in (1.199,1.796):
        m.pipe((-.79,y,-4.334),(.79,y,-4.334),.043,"steel",n=8)
    for z in (-.833,1.37,3.627):
        m.block((0,1.433,z),(2.454,.139,.163),"rust")
        for s in SIDES:
            m.block((s*1.15,2.353,z),(.156,1.946,.152),"team",.026)
            m.block((s*1.15,3.194,z),(.164,.129,.16),"cream")
            m.bar((s*1.253,1.395,z),(s*1.209,1.996,z),.074,.118,"alloy")
            m.detail.block((s*1.243,1.612,z),(.101,.208,.223),"steel")
    for i in range(5):
        m.block((0,1.682+i*.334,-1.109),(2.289,.147,.099),"wood")
    for s in SIDES:
        m.block((s*.921,2.318,-1.187),(.102,1.918,.082),"alloy")
        for z in (-.833,3.627):
            m.bar((s*1.15,3.281,z),(s*.548,3.344,z),.064,.065,"steel")
    deck_cover(m,.508,3.381,-1.037,3.85)
    for row in range(4):
        count=5-row%2
        for i in range(count):
            x=(i-(count-1)*.5)*.417
            y=1.708+row*.356
            end=3.997-.052*((row+2*i)%4)
            load.pipe((x,y,-.984),(x,y,end),.207,"log",tip=.201,cap="plank",n=11)
            load.pipe((x,y,end-.007),(x,y,end+.006),.131,"wood",cap="crate",n=11)
    return m


def dorel():
    m=mole()
    cab=next(p for p in m.parts if p.name=="Mole_Cab")
    d=next(p for p in m.parts if p.name=="Mole_Cab_Detail")
    # Municipal sun canopy, roof air cooler and a rear identification panel on the slew ring.
    cab.rounded((-.76,3.501,-.81),(1.566,.104,2.209),"cream",.047,cut=.162)
    cab.rounded((-.711,3.635,-.513),(.858,.206,.708),"team",.064,top="vent")
    stripes(cab,-.76,3.559,-1.454,1.033)
    cab.rounded((0,2.031,2.354),(1.676,.591,.059),"team",.024)
    for y in (1.889,2.031,2.173):
        cab.block((0,y,2.388),(.995,.072,.015),"white")
    for s in SIDES:
        cab.rounded((s*1.472,1.876,1.185),(.132,.465,1.39),"rust",.045)
        cab.block((s*1.541,1.941,1.185),(.023,.198,1.284),"hazard")
        cab.tube([(s*1.276,2.403,.497),(s*1.276,2.801,.571),
                  (s*1.276,2.801,1.783),(s*1.215,2.413,1.96)],.031,"team")
        d.bar((s*1.276,2.463,1.213),(s*1.276,2.801,1.213),.039,.042,"alloy")
        d.rounded((-.76+s*.524,3.414,-1.881),(.257,.119,.094),"trim",.024)
        d.block((-.76+s*.524,3.414,-1.933),(.206,.076,.021),"lamp")
    return m


def models():
    for make in (farm,dairy,logging,dorel):
        m=make()
        if m.name=="Mole":
            debris(m,1.48,2.24)
            breach(m,(.38,2.48,1.25),.68)
        else:
            debris(m,1.25,4.16)
            breach(m,(.29,2.89,-2.56),.66)
        for part in m.parts:
            part.name="Free"+part.name
        yield m
