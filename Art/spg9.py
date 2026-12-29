"""Rebel HZJ79 with a bed-mounted SPG-9. Metres, level and facing -Z.

The shared single cab measures 5.27 × 1.82 × 1.99 m before conversion.
See hzj79.py for tyre, chassis and body references. The field photos are
examples of conversions, not drawings of one standard vehicle. The braced
stand, seat positions, stowage, sight fittings and paint are estimates.
https://toyota-gib.com/en/models/land-cruiser-70.html
https://www.ecoi.net/en/file/local/1456479/1226_1547717456_n1839947.pdf#page=34
https://pbs.twimg.com/media/GWju4EMWUAATTkJ.jpg

The Small Arms Survey gives the overall 2.110 m length and 73 mm bore.
Right profile and opposite side, showing the stepped heat shield and vent
https://www.smallarmssurvey.org/sites/default/files/SAS_weapons-recoilless-guns-SPG9.pdf
https://www.imfdb.org/images/3/36/Spg-9.jpg
https://odin.t2com.army.mil/dotcms/dA/959d01af2157edb84ecaaa654d9cdf48/fileAsset/SPG%28B%29b739.jpg
Front quarter, offset optic, top of the carriage and breech
https://commons.wikimedia.org/wiki/File:Grenade_launcher_SPG-9M.jpg
https://photos.smugmug.com/Firearms/Grenade-Launchers/SPG-9/SPG-9/Details/i-7jhBkJB/2/NLpfQKL5VqKCvRzcVkxTTkgTsC9Q3qLwWzB3LrCrF/S/Padikovo-SPG-9-011-S.jpg
Open wooden box and dark olive rounds, CAR figure 20. The two narrow
truck boxes and straps are an estimate for this conversion.
https://www.conflictarm.com/wp-content/uploads/2017/12/Weapons-of-the-Islamic-State.pdf#page=43
"""
from math import pi

from armour import SIDES, Vector, circle, rotation
from hzj79 import FLOOR, pickup, section, wheel


# The standing gunner's eye is 1.616 m above the corrugated floor.
# Raise the post alone and keep the entire carriage rigid above it.
PAN = (0,2.089,1.791)
PIVOT = (0,PAN[1]+.279,1.948)
LENGTH = 2.11
TIP = (0,PIVOT[1],PIVOT[2]-1.472)
VENT = (0,PIVOT[1],TIP[2]+LENGTH)


def tray_kit(m):
    p = m.parts["Detail"]
    # Keep both wheel housings free. The spare sits against the headboard,
    # above the three pressings and with its dished rim facing the crew.
    hub = Vector((.369,1.225,.667))
    p.pipe((hub.x,hub.y,.481),hub,.057,"alloy",n=14)
    start = len(p.verts)
    wheel(p,1,(0,0,0),spare=True)
    turn = rotation(y=-90)
    p.verts[start:] = [hub+turn @ Vector(v) for v in p.verts[start:]]
    p.pipe((hub.x,hub.y,.762),(hub.x,hub.y,.802),.032,"steel",cap="alloy",n=6)
    # A canvas tool roll on the opposite side of the bulkhead.
    p.rounded((-.343,.917,.693),(.581,.219,.254),"canvas",.059,cut=.071)
    p.rounded((-.343,1.005,.732),(.57,.059,.159),"web",.022)
    for x in (-.517,-.178):
        p.rounded((x,.917,.693),(.045,.242,.266),"web",.014)
        p.block((x,1.04,.722),(.068,.015,.057),"alloy",.006)
        p.block((x,1.047,.72),(.039,.008,.036),"web",.004)
    # Crew change places when the gun is deployed. The three travelling
    # positions remain in the cab and the open bed has no passenger benches.
    # Both standing markers turn with the mount. Keep their swept radii
    # below .40 m within the 1.02 m aisle between the wheel housings.
    m.joint("SeatGunner",(-.329,FLOOR+.014,1.934))
    m.joint("SeatLoader",(.325,FLOOR+.014,2.013))


def boxes(m):
    # One long box on each wheel arch. Keep their main silhouettes on
    # the body at field zoom and reserve the hardware for Detail.
    p,d = m.body,m.parts["Detail"]
    for s in SIDES:
        x = s*.671
        for z in (1.328,1.853):
            p.block((x,1.011,z),(.242,.022,.088),"web",.004)
        p.rounded((x,1.098,1.63),(.225,.155,1.056),"box",.007)
        for side in SIDES:
            p.rounded((x+side*.105,1.191,1.63),(.018,.063,1.056),"slat",.003)
            p.rounded((x,1.19,1.63+side*.519),(.2,.064,.018),"slat",.003)
            d.pipe((x-.051,1.129,1.63+side*.532),(x+.051,1.129,1.63+side*.532),
                   .012,"coal",n=8)
        # A pair of cleats over each arch pressing, with exposed clasps
        # towards the crew rather than the outer wall of the tray.
        for z in (1.328,1.853):
            for side in SIDES:
                d.block((x+side*.119,1.115,z),(.015,.207,.047),"slat",.004)
            d.rounded((x-s*.13,1.146,z),(.016,.085,.037),"trim",.004)
            d.pipe((x-s*.137,1.164,z-.022),(x-s*.137,1.164,z+.022),.008,"steel",n=8)
            d.stud((x-s*.138,1.122,z),(-s,0,0),.006,"alloy")
    # Closed lid under the gunner's bag. The opposite box is open, with
    # two capped olive rounds visible above the packing and a wood divider.
    p.rounded((-.671,1.23,1.63),(.232,.022,1.063),"box",.004)
    for z in (1.168,1.85,2.081):
        d.block((-.671,1.248,z),(.226,.018,.06),"slat",.005)
        for x in (-.751,-.591):
            d.stud((x,1.256,z),r=.005,tile="steel")
    p.block((.671,1.176,1.63),(.198,.011,1.023),"web")
    p.block((.671,1.197,1.63),(.013,.043,1.025),"slat",.003)
    for x in (.621,.721):
        p.lathe((x,1.217,1.143),(x,1.217,2.117),
                [(0,.014),(.046,.017),(.131,.0365),(.276,.0365),
                 (.33,.027),(.472,.025),(.504,.032),(.96,.032),(1,.029)],
                "shell",14,top="trim")
        for z,r in ((1.169,.017),(1.367,.0375),(1.652,.033),(2.092,.033)):
            d.pipe((x,1.217,z-.011),(x,1.217,z+.011),r,"trim",n=14)
    for z in (1.328,1.853):
        p.rounded((.671,1.258,z),(.239,.014,.038),"web",.005)
        for x in (.558,.784):
            d.block((x,1.236,z),(.014,.049,.038),"web",.004)


def gunner_kit(m):
    p,d = m.body,m.parts["Detail"]
    x = -.671
    # Soft field bag with a rolled top, two flapped pockets and a grab loop.
    p.rounded((x,1.325,1.493),(.222,.178,.408),"kit",.046,cut=.049)
    p.rounded((x,1.394,1.503),(.231,.072,.359),"canvas",.029,cut=.052)
    for z in (1.399,1.584):
        d.rounded((x+.107,1.315,z),(.063,.118,.144),"kit",.022)
        d.rounded((x+.119,1.352,z),(.059,.057,.151),"canvas",.018)
        d.stud((x+.148,1.348,z),(1,0,0),.008,"alloy")
    for z in (1.357,1.637):
        p.rounded((x,1.334,z),(.238,.205,.032),"web",.012)
        d.block((x+.055,1.437,z),(.046,.012,.046),"steel",.005)
        d.block((x+.055,1.443,z),(.025,.007,.03),"web",.003)
    d.handle((x,1.421,1.496),.122,.048,.01,"web",rotation(y=90))


def stand(m):
    p = m.body
    detail = m.parts["Detail"]
    z = PAN[2]
    p.lathe((0,FLOOR,z),PAN,[(0,.111),(.043,.108),(.054,.071),(.064,.061),
            (.756,.061),(.765,.066),(.922,.066),(.931,.091),(.991,.091),(1,.084)],
            "stand",24)
    for x,d in ((0,.952),(-.384,2.478),(.384,2.478)):
        p.rounded((x,.841,d),(.162,.048,.164),"alloy",.008)
        for s in SIDES:
            detail.stud((x+s*.056,.861,d),r=.012,tile="steel")
        # The three struts stop at the socket below the rotating head.
        p.lathe((x,.855,d),(0,PAN[1]-.16,z),[(0,.031),(.047,.031),(.049,.024),
                (.457,.024),(.46,.031),(.522,.031),(.528,.027),(.968,.027),(1,.034)],
                "mount",12)
        detail.pipe((x-.036,.888,d),(x+.036,.888,d),.014,"steel",n=8)
    for a,b in circle(8,pi/8):
        detail.stud((.089*a,.866,z+.089*b),r=.012,tile="steel")
    for y in (1.19,PAN[1]-.307,PAN[1]-.19):
        detail.pipe((0,y,z),(0,y+.021,z),.069,"alloy",n=16)


def carriage(m):
    y,z = PAN[1:]
    h = PIVOT[1]
    p = m.joint("Turret",PAN)
    d = m.joint("Turret_Detail",PAN)
    p.pipe(PAN,(0,y+.047,z),.096,"mount",n=24)
    p.rounded((0,y+.058,z),(.194,.041,.356),"stand",.011)
    p.pipe((-.123,y+.077,z-.133),(.118,y+.077,z-.133),.026,"alloy",n=14)
    p.pipe((-.112,y+.083,z+.143),(.112,y+.083,z+.143),.023,"mount",n=12)
    # Shallow tapering cheeks below the shield, with transverse bearing caps.
    for s in SIDES:
        section(p,s,.052,.077,[(1.61,y+.082),(1.927,y+.082),(1.982,y+.159),
                (1.982,h+.012),(1.959,h+.033),(1.932,h+.03),(1.905,y+.189),
                (1.859,y+.167),(1.633,y+.118)],"mount")
        p.pipe((s*.062,h,PIVOT[2]),(s*.087,h,PIVOT[2]),.034,"stand",cap="mount",n=16)
        d.stud((s*.087,h,PIVOT[2]),(s,0,0),.017,"steel")
        d.bar((s*.081,y+.133,1.721),(s*.081,y+.174,1.88),.008,.014,"edge")
        for offset in (-.13,-.049,.082,.14):
            d.stud((s*.078,y+.103,z+offset),(s,0,0),.01,"steel")
        d.pipe((s*.098,y+.064,z-.123),(s*.098,y+.064,z+.149),.012,"mount")
    d.rounded((0,y+.118,1.812),(.122,.091,.119),"grip",.015)
    d.pipe((0,y+.043,1.649),(0,y+.14,1.649),.022,"alloy",n=12)
    d.pipe((0,y+.125,1.649),(0,y+.209,1.649),.014,"steel",n=12)
    d.pipe((-.111,y+.096,1.681),(-.063,y+.096,1.681),.023,"alloy",n=12)
    d.ring((-.121,y+.096,1.681),.059,.007,"mount",rotation(z=90),22)
    for a,b in circle(3):
        d.pipe((-.121,y+.096,1.681),(-.121,y+.096+a*.059,1.681+b*.059),.005,"steel")
    d.pipe((-.121,y+.155,1.681),(-.189,y+.155,1.681),.01,"grip")
    d.tube([(.071,y+.148,1.827),(.099,y+.153,1.831),(.109,y+.134,1.858),
            (.11,y+.119,1.917),(.097,y+.135,1.943),(.079,y+.146,1.944)],.006,"trim")
    # The right hand stays on the carriage while the left turns the elevation wheel.
    d.rounded((-.097,2.129,1.89),(.054,.018,.069),"mount",.004)
    d.bar((-.108,2.030,1.920),(-.108,2.126,1.898),.030,.036,"bakelite",.006)
    d.rounded((-.108,2.032,1.920),(.033,.009,.039),"knob",.003)
    d.tube([(-.108,2.124,1.874),(-.108,2.108,1.869),(-.108,2.096,1.873)],.003,"steel")
    d.tube([(-.108,2.126,1.855),(-.108,2.091,1.853),(-.108,2.084,1.861),
            (-.108,2.084,1.895)],.003,"mount")
    m.hit("Turret",(-.039,h-.087,1.941),(.399,.428,1.288))


def tube(m):
    p = m.joint("Emitter",TIP)
    h = TIP[1]
    front,back = TIP[2],VENT[2]
    # The optical axis and emitter follow the live bore. The flared opening
    # is at the other end, beyond the breech and its locking handle.
    p.lathe((0,h,front+1.191),TIP,[(0,.046),(.114,.046),(.934,.04),(.982,.04),
            (.985,.042),(.997,.042),(1,.04),(1,.0365),(.874,.0365)],
            "tube",32,top="night",side={(7,j):"coal" for j in range(32)})
    p.lathe((0,h,front+1.156),(0,h,front+1.687),[(0,.047),(.026,.05),(.506,.05),
            (.554,.054),(.617,.068),(.658,.073),(.977,.073),(1,.069)],"shield",32)
    p.lathe((0,h,front+1.666),(0,h,front+1.957),[(0,.07),(.547,.071),(.608,.067),
            (.648,.057),(.799,.057),(.82,.048),(.941,.048),(1,.039)],"tube",28)
    # Blackened interior, thin rolled edge and the game effect origin on the lip.
    p.lathe((0,h,back-.166),VENT,[(0,.041),(.147,.043),(.872,.071),(.945,.076),
            (.987,.076),(1,.074),(1,.067),(.935,.066),(.171,.034),(.08,.034)],
            "tube",32,top="night",side={(i,j):"coal" for i in (6,7,8) for j in range(32)})
    m.joint("Backblast",VENT)
    for d,r,w in ((.277,.044,.032),(1.167,.054,.021),(1.674,.076,.019),(1.783,.072,.009)):
        p.pipe((0,h,front+d-w/2),(0,h,front+d+w/2),r,"coal" if d>1 else "mount",n=24)
    assert abs(p.pivot.z-min(v[2] for v in p.verts))<1e-5
    assert abs(m.parts["Backblast"].pivot.z-max(v[2] for v in p.verts))<1e-5


def fittings(m):
    p = m.joint("Cradle",PIVOT)
    h = PIVOT[1]
    z = TIP[2]
    p.pipe((-.082,h,PIVOT[2]),(.082,h,PIVOT[2]),.019,"steel",n=14)
    # Hooded front post and the transverse folding carry grip underneath.
    a = z+.277
    p.block((0,h+.046,a),(.018,.021,.023),"tube",.003)
    p.ring((0,h+.061,a),.014,.003,"coal",rotation(x=90),18)
    p.pipe((0,h+.047,a),(0,h+.061,a),.002,"alloy",n=7)
    p.rounded((0,h-.049,a),(.044,.026,.037),"mount",.006)
    p.pipe((-.067,h-.062,a),(.076,h-.062,a),.012,"steel",n=12)
    p.lathe((-.046,h-.062,a),(-.186,h-.062,a),[(0,.014),(.052,.019),(.139,.017),
            (.808,.016),(.884,.018),(.976,.018),(1,.014)],"shield",16,top="coal")
    # Short leaf and a separate left-hand optic with a rubber eyecup.
    p.rounded((0,h+.054,z+.968),(.042,.026,.106),"tube",.004)
    for s in SIDES:
        p.bar((s*.016,h+.063,z+.923),(s*.016,h+.072,z+1.015),.007,.008,"coal")
    p.block((0,h+.075,z+.998),(.033,.016,.009),"steel",.002)
    p.rounded((-.064,h-.004,z+1.116),(.057,.067,.142),"stand",.008)
    p.bar((-.077,h-.009,z+1.111),(-.12,h+.06,z+1.111),.046,.049,"mount",.007)
    p.rounded((-.12,h+.064,z+1.126),(.07,.058,.084),"mount",.009)
    p.lathe((-.12,h+.068,z+1.171),(-.12,h+.068,z+1.028),
            [(0,.02),(.521,.019),(.849,.023),(.879,.029),(1,.029),(1,.022),(.951,.022)],
            "tube",20,top="optic")
    p.lathe((-.12,h+.068,z+1.155),(-.12,h+.068,z+1.231),
            [(0,.022),(.28,.023),(.33,.018),(.66,.021),(.937,.031),(1,.029),
             (1,.022),(.622,.016)],"rubber",18,top="optic")
    p.pipe((-.12,h+.082,z+1.115),(-.12,h+.117,z+1.115),.017,"alloy",cap="edge",n=12)
    p.pipe((-.149,h+.064,z+1.127),(-.178,h+.064,z+1.127),.022,"steel",cap="stand",n=16)
    p.ring((-.171,h+.064,z+1.127),.023,.003,"coal",rotation(z=90),18)
    # Hinged breech, retaining strap, shield seam and loop of external cable.
    b = z+1.913
    p.rounded((0,h,b),(.153,.138,.059),"mount",.012)
    p.rounded((0,h+.069,b),(.137,.025,.048),"coal",.006)
    for s in SIDES:
        p.pipe((s*.074,h-.057,b),(s*.074,h+.063,b),.016,"alloy",cap="steel",n=12)
        for dy in (-.037,.041):
            p.rounded((s*.071,h+dy,b),(.041,.024,.085),"stand",.006)
            p.stud((s*.091,h+dy,b),(s,0,0),.009,"steel")
    p.bar((.021,h+.057,b),(.062,h+.077,b-.093),.02,.024,"alloy",.003)
    p.lathe((.061,h+.071,b-.092),(.064,h+.141,b-.095),
            [(0,.014),(.116,.025),(.188,.024),(.317,.017),(.793,.02),(.944,.016),(1,.01)],
            "knob",16)
    p.tube([(0,h+.053,z+1.22),(0,h+.053,z+1.423),(0,h+.071,z+1.476),
            (0,h+.074,z+1.662)],.004,"knob")
    p.tube([(.05,h+.002,z+1.173),(.058,h-.031,z+1.316),(.067,h-.059,z+1.412),
            (.075,h-.018,z+1.531),(.076,h-.009,z+1.693),(.068,h-.005,b-.021)],.003,"rubber")


def spg9():
    m = pickup("FreeSPG9",dict(hull="b8aa8a",panel="af9f7d",armor="89785d",stand="30352a",
               mount="414534",edge="595b4b",shield="302d25",knob="43392d",tube="1d231f",
               box="625538",slat="8a7750",shell="37412b",kit="4c5039",bakelite="703d27"))
    tray_kit(m)
    boxes(m)
    gunner_kit(m)
    stand(m)
    carriage(m)
    tube(m)
    fittings(m)
    return m


def master():
    spg9().build(dust=.52,service=.83,
                 wear=[((s*.818,.147,.647),(5.,1.76,3.8)) for s in SIDES]+
                      [((0,-2.698,1.166),(1.77,8.,5.)),((0,-1.778,1.97),(5.,4.,5.))],
                 fuel=[(.869,-.36,.861)],exhaust=((-.63,-2.752,.433),(4.,4.,4.)))
