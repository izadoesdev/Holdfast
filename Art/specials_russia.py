"""Spetsnaz in the dark digital print: covered helmets with a night device for one
eye, small packs and the silenced AS Val. The fourth man has the VSS with its
wooden stock and scope, and a hood of cut leaves over his helmet."""
from math import pi

import numpy as np

import arms
import kit
import marksmen
import specials as teams
from arms import BORE, mm, muzzle, pin, pistol_grip, well
from kit import band, buckle, cable, frame, prints, strap
from sights import CHEVRONS, Sight
from soldier import Look, Piece, capsule, ease, ellipsoid, join, noise, path, plate, polygon, rod, slab, turned
from wardrobe import option

# The field jacket under a carrier: close round the ribs, ending a hand below the belt.
SHORT = ((.858,0,.012,.196,.146,2.3),(.900,0,.012,.193,.141,2.3),(.965,0,.007,.185,.131,2.3),(1.04,0,.002,.173,.123,2.3),(1.09,0,.001,.166,.120,2.3),
         (1.15,0,.001,.169,.122,2.3),(1.24,0,.001,.178,.128,2.3),(1.33,0,.001,.184,.127,2.3),(1.385,0,.002,.182,.115,2.2),(1.415,0,.003,.172,.104,2.1),
         (1.438,0,.004,.150,.092,2),(1.455,0,.003,.119,.083,2),(1.470,0,.001,.094,.079,2),(1.486,0,-.002,.082,.077,2),(1.512,0,-.004,.080,.078,2))


def russia():
    tag = "RUteam"
    box = teams.box
    # New cloth: darker than the riflemen's, its greens closer together.
    dark = prints("emr")
    dark = np.clip((dark.mean((0,1))+(dark-dark.mean((0,1)))*.80)*(.70,.70,.76)+.010,0,1)
    spec = dict(seed=77,leg=dark,sleeve=dark,coat=dark,pile="3b422d",rig="20211d",strapped="R",
                trousers=strapped_trousers,sleeves=kit.field_sleeve,coats=kit.field_coat,crease=.46,
                cut=dict(coat=SHORT,sleeve=teams.SET,leg=kit.FIELD_CUT["leg"],length=(1.06,1.09,1.08),girth=(1.07,1.05,1.04)))
    men = {"Head":dict(style="hood",cloth="1c1d1c",skin="bb9175",hair="3a2c20",iris="46545a",jaw=1.02),
           "Head B":dict(style="hood",cloth="474a34",skin="b98d70",hair="5a432f",iris="4a553f",nose=.97,cheeks=1.03),
           "Head C":dict(style="hood",cloth=dark,skin="b38a68",hair="1d1714",iris="2f2118",nose=1.06,cheeks=1.06),
           "Head D":dict(style="mesh",cloth="2a2c25",skin="c29a7f",hair="6b4d31",iris="5b6a70",nose=1.04,jaw=.98)}
    looks = {**teams.HK_LOOKS,**kit.COMMON_LOOKS(),**kit.RUSSIA_LOOKS(),
        "cloth":Look(dark,.93), "cover":Look(dark,.92,dust=.05), "haul":Look(dark,.90,grain=.10,dust=.08), "gear":Look("3d432f",.88,grain=.12,dust=.08),
        "web":Look("4a5036",.88,grain=.14,dust=.08), "trim":Look("33382a",.90,grain=.10), "mesh":Look("2b2f24",.95,grain=.10,dust=.06),
        "pile":Look("3b422d",.98,grain=.16,wear=.1), "strap":Look("33372a",.88,dust=.06),
        "satchel":Look("3a3628",.82,grain=.12,wear=.45,dust=.10), "cord":Look("b08a45",.62,grain=.05,dust=.06),
        "cups":Look("2f312b",.56,wear=.4,dust=.08), "nods":Look("1e1f20",.52,wear=.45,dust=.05,bare="6f6d67",kind=1), "optic":Look("26403f",.10,wear=0,dust=.01,grain=0),
        "foam":Look("151516",1.,dust=0), "grip":Look("222223",.70,grain=.10,dust=.06), "stick":Look("a7b25a",.35,grain=.02,dust=.02),
        "hardware":Look("3d4330",.52,wear=.4,dust=.08), "lens":Look("15181a",.06,wear=0,dust=.02,grain=0)}
    shared = [tag+" "+name for name in ("Beacon","Chin strap","Glasses","Vest","Admin pouch","Belt","Pistol pouch","Aid pouch","Holster")]
    gun = {**arms.RUSSIAN_LOOKS,"can":Look("1f2022",.50,.20,.50,.05,.03,"7a7873"), "knurl":Look("2b2b2a",.80,.10,.55,.08,.03,"6f6d68"),
           "grip":Look("202123",.70,0,.3,.07,.05), "sling":Look("5e5840",.92,0,.2,.12,.10), "lens":Look("241830",.05,0,0,.01,0)}
    scoped = {**gun,"sight":Look("6f7475",.42,.25,.5,.05,.03,"a9aaa9")}
    return teams.outfit(tag,men,spec,kit.boots,kit.shovel)+[p for p in teams.equipment(tag) if p.name in shared]+[
        Piece(tag+" Helmet",covered_helmet,*box(.126,1.575,1.780,-.205,.125),.0013,2100,330,1.3,.007),
        Piece(tag+" Helmet scrim",lambda c:kit.helmet_scrim(c,True),(-.144,1.621,-.196),(.144,1.799,.105),.0016,2400,370,1.25,.010),
        Piece(tag+" Helmet light",kit.helmet_light,(-.145,1.655,-.146),(-.070,1.719,-.034),.0009,430,68,1.25,.005),
        Piece(tag+" Headset",ear_cups,*box(.140,1.485,1.625,-.165,.085),.0011,1200,210,1.3,.005),
        Piece(tag+" Dust goggles",dust_goggles,*box(.128,1.560,1.685,-.170,.125),.0011,1500,300,1.3,.005,looks={"visor":Look("2c2620",.09,dust=.03,grain=0)}),
        Piece(tag+" Goggles",monocular,(-.028,1.575,-.290),(.082,1.718,-.145),.0009,1700,280,1.45,.005),
        Piece(tag+" Mag pouch",kit.lapped_pouch((.0360,.0700,.0240)),(-.048,-.090,-.050),(.048,.084,.038),.0011,280,44,1.05,.007),
        Piece(tag+" Kit pouch",kit.lapped_pouch((.0420,.0560,.0230),.66),(-.055,-.080,-.050),(.055,.070,.038),.0011,240,40,1.,.007),
        Piece(tag+" Radio",kit.azart,(-.05,-.095,-.036),(.05,.245,.040),.0011,400,60,1.,.005),
        Piece(tag+" Knee pad",kit.ru_knee_pad,(-.096,-.112,-.122),(.096,.104,.050),.0011,420,60,1.,.006,crop=((0,0,.010),(0,0,1))),
        Piece(tag+" Laid hood",laid_hood,(-.150,1.375,-.130),(.150,1.545,.175),.0016,900,150,1.,.010),
        Piece(tag+" Patrol pack",patrol_pack,*box(.215,1.020,1.515,-.180,.300),.0017,2100,340,.95,.011),
        Piece(tag+" Pack",strapped_charge,*box(.185,.995,1.390,.185,.385),.0017,4800,900,.95,.009),
        kit.hood_piece(tag,kit.OVER_HELMET,net="2f3623",jute="6b6d49",husk="475231",bark="3d3427"),
        Piece(tag+" Rifle",as_val,(-.036,-.084,-.616),(.040,.102,.262),.0009,3400,470,1.55,.004,looks=gun,trim=muzzle(TIP,.0196)),
        Piece(tag+" Rifle magazine",val_magazine,(-.020,-.128,-.236),(.020,.054,-.122),.0008,420,40,1.5,.004,looks=gun),
        Piece(tag+" Scoped rifle",vss,(-.045,-.092,-.616),(.040,.170,.262),.0009,3800,540,1.55,.004,arms.lacquered("7c5230","c49b66","d9b98a",.10),scoped,trim=muzzle(TIP,.0196)),
        Piece(tag+" Scoped rifle magazine",vss_magazine,(-.020,-.074,-.218),(.020,.054,-.122),.0008,300,36,1.5,.004,looks=scoped),
    ],looks


def strapped_trousers(cloth,seed,spec):
    s = kit.field_trousers(cloth,seed,spec)
    teams.holster_straps(s,spec)
    return s


# ------------------------------------------------------------ on the helmet

def covered_helmet(c):
    """6B47 in its printed cover. The shoe of the night device shows through it
    at the brow, with two ears for the hinge."""
    kit.ru_helmet(c)
    c.add(slab(c.p,(0,1.7110,-.1590),(.0150,.0185,.0205),.0030),"black",.001)
    for s in (-1,1):
        c.add(slab(c.p,(s*.0168,1.7020,-.1810),(.0034,.0100,.0110),.0022),"black",.0015)


def ear_cups(c):
    """6M2: faceted cups under the rim of the helmet and a boom microphone at the
    left cheek, with its lead into the collar."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    c.add(plate(q,mm((-30,1601),(24,1601),(35,1589),(35,1560),(22,1543),(-15,1543),(-33,1559),(-35,1590)),.0190,.0060,.1040),"cups")
    c.add(plate(q,mm((-18,1589),(16,1589),(24,1580),(24,1564),(14,1554),(-10,1554),(-21,1564),(-22,1582)),.0225,.0040,.1085),"cups",.002)
    c.add(slab(q,(.0830,1.5740,0),(.0070,.0330,.0340),.0065),"rubber",.001)
    c.add(slab(p,(-.1060,1.5580,-.0330),(.0110,.0095,.0110),.0030),"cups",.002)
    c.add(path(p,((-.1050,1.5570,-.0380),(-.0940,1.5500,-.0800),(-.0700,1.5460,-.1190),(-.0560,1.5455,-.1350)),(.0040,.0034,.0034,.0036)),"black")
    c.add(ellipsoid(p,(-.0450,1.5455,-.1430),(.0145,.0088,.0095)),"foam")
    c.add(path(p,((-.1060,1.5480,.0100),(-.1030,1.5250,.0330),(-.0860,1.5000,.0540)),(.0034,.0032,.0030)),"black")
    if c.plain:
        return
    c.cut(np.maximum(np.abs(plate(q,mm((-18,1589),(16,1589),(24,1580),(24,1564),(14,1554),(-10,1554),(-21,1564),(-22,1582)),.0225,.0040,.1085)+.0045)-.0007,.1290-q[:,0]))
    c.add(rod(q,(.1250,1.5710,.0010),(.1335,1.5710,.0010),.0052),"rubber",.0006)
    for z in (-.0120,.0140):
        c.cut(np.maximum(np.maximum(np.abs(c.z-z)-.0014,np.abs(c.y-1.5710)-.0060),.1285-q[:,0]))


def dust_goggles(c):
    """6B50 goggles worn over the eyes, on elastic round the helmet's cover."""
    p,x = c.p,np.abs(c.x)
    q = p-np.array((0,1.6110,-.1400))
    bow = q[:,2]-4.6*x**2-30*x**4
    face = polygon(x,q[:,1],((-.014,.0375),(.044,.0380),(.069,.0325),(.0810,.0175),(.0810,-.0105),(.0680,-.0300),(.0430,-.0370),(.0200,-.0345),(.0110,-.0200),(-.014,-.0150)))
    # Soft foam from the frame back to the face, and the frame with its lens.
    c.add(np.maximum(face+.0040,np.maximum(-bow,bow-.0420)),"pads",.002)
    a,b = face+.005,np.abs(bow-.003)-.0125
    c.add(np.hypot(np.maximum(a,0),np.maximum(b,0))+np.minimum(np.maximum(a,b),0)-.005,"black",.001)
    c.cut(np.maximum(face+.0085,bow+.0085),.002)
    c.add(np.maximum(face+.0070,np.abs(bow+.0065)-.0028),"visor")
    fabric = kit.ru_shell(p,.0040)
    line = c.y-1.6500+.17*np.clip(c.z+.030,0,.14)
    c.add(np.maximum(np.maximum(np.abs(fabric)-.0030,np.abs(line)-.0140),-.0760-c.z),"strap")
    r = np.stack((x,c.y,c.z),1)
    c.add(strap(r,((.0790,1.6130,-.1100),(.0920,1.6300,-.0920),(.1045,1.6490,-.0700)),.0270,.0062,(1,0,-.5),.002),"strap",.002)
    for s in (-1,1):
        c.add(slab(p,(s*.0830,1.6140,-.1060),(.0045,.0165,.0110),.003,turned("y",-38*s)),"black",.002)
    if c.plain:
        return
    c.cut(np.maximum(np.abs(bow-.0030)-.0011,-(face+.0018)))
    for a in (-.0420,0,.0420):
        c.cut(np.maximum(np.abs(c.x-a)-.0100,np.maximum(np.abs(bow-.0085)-.0022,-(face+.0030))))
    # Adjusted by two sliders on the elastic.
    c.add(np.maximum(np.maximum(np.abs(fabric-.0010)-.0036,np.abs(line)-.0165),np.abs(c.z-.0180)-.0060),"black",.001)


# Where the night device turns at the brow, and how far up it is swung by day.
HINGE,RAISED = (0,1.7000,-.1850),104


def monocular(c):
    """1PN138: one tube before the right eye, its battery beside it, on a steel
    rod from the shoe at the brow."""
    p = c.p
    x,y = .0330,1.6130
    off = c.x-x,c.y-y
    c.add(rod(p,(x,y,-.1720),(x,y,-.1560),.0165,.0212,edge=.0014),"rubber")
    c.add(rod(p,(x,y,-.1900),(x,y,-.1690),.0168,edge=.0012),"black")
    c.add(slab(p,(x,y+.0010,-.2060),(.0200,.0212,.0195),.0050),"nods",.002)
    c.add(rod(p,(x,y,-.2420),(x,y,-.2200),.0152),"nods",.001)
    c.add(rod(p,(x,y,-.2640),(x,y,-.2400),.0200,edge=.0016),"black",.001)
    c.add(rod(p,(x,y,-.2810),(x,y,-.2620),.0206,.0186,edge=.0012),"nods",.001)
    c.cut(rod(p,(x,y,-.2900),(x,y,-.2740),.0168),material="lens")
    c.add(ellipsoid(p,(x,y,-.2745),(.0160,.0160,.0040)),"optic")
    # The battery lies along its outer side under a ribbed cap.
    b = (x+.0225,y+.0130)
    c.add(rod(p,(*b,-.2380),(*b,-.1890),.0108,edge=.0020),"nods",.004)
    c.add(rod(p,(*b,-.2500),(*b,-.2360),.0126,edge=.0014),"black",.001)
    # The hinge across the brow, its rod and the joint that holds the tube.
    c.add(rod(p,(-.0128,*HINGE[1:]),(.0128,*HINGE[1:]),.0092),"black")
    c.add(rod(p,(0,1.6970,-.1860),(0,1.6470,-.1950),.0058),"steel",.001)
    c.add(slab(p,(.0070,1.6430,-.1965),(.0145,.0085,.0105),.0030),"black",.0015)
    c.add(slab(p,(.0200,1.6350,-.2010),(.0085,.0080,.0120),.0030),"black",.003)
    c.add(capsule(p,(.0205,1.6990,-.1870),(.0270,1.6790,-.1930),.0040),"black",.001)
    c.add(rod(p,(.0110,1.7000,-.1850),(.0230,1.7000,-.1850),.0058),"steel")
    if c.plain:
        return
    out,spin = np.hypot(*off),np.arctan2(*off)
    c.cut(np.maximum(np.maximum(np.abs((spin*22/2/pi)%1-.5)*.0057-.0012,.0189-out),np.abs(c.z+.2520)-.0090))
    c.cut(np.maximum(np.maximum(np.abs(np.arctan2(c.x-b[0],c.y-b[1])*14/2/pi%1-.5)*.0056-.0012,.0117-np.hypot(c.x-b[0],c.y-b[1])),np.abs(c.z+.2430)-.0050))
    c.cut(rod(p,(x,y,-.1640),(x,y,-.1500),.0125),material="lens")
    c.cut(np.maximum(np.abs(c.z+.1795)-.0007,.0160-out))
    c.add(rod(p,(x+.0060,y+.0190,-.2060),(x+.0060,y+.0250,-.2060),.0062),"black",.0006)
    c.add(rod(p,(x-.0100,y-.0180,-.2100),(x-.0100,y-.0236,-.2100),.0044),"rubber",.0006)
    for s in (-1,1):
        c.cut(slab(p,(x+s*.0150,y+.0212,-.1930),(.0016,.0012,.0016),.0005))


# --------------------------------------------------------- on neck and back

def laid_hood(c):
    """The hood of his jacket thrown back: a thick roll of cloth round the neck,
    open at the throat, that hangs as a bag behind."""
    p = c.p
    a = np.arctan2(c.x,.010-c.z)
    back = (1-np.cos(a))/2
    round_ = 1/np.hypot(np.sin(a)/.1030,np.cos(a)/(.0840+.0220*back))
    high = 1.4560+.0400*ease(back/.55)-.0090*ease((back-.75)/.25)
    thick = .0125+.0100*ease(back/.6)
    # It lies in folds that run round the neck and gather towards the throat.
    fold = 0 if c.plain else .0026*np.sin((c.y-high)*330+3.2*np.sin(2*a+.5))*(.4+.6*back)+.0030*noise(p,26,381,2)+.0011*noise(p,80,382,2)
    ring = np.hypot((np.hypot(c.x,c.z-.010)-round_)/1.45,c.y-high)-thick
    bag = ellipsoid(p,(0,1.4500,.1120),(.0880,.0540,.0300))
    d = join(ring,bag,.026)-fold
    # Each end of the roll tapers off either side of the zip.
    c.add(np.maximum(d,.0100-np.abs(c.x)-np.clip(c.z+.03,0,1)*9),"cloth")
    if not c.plain:
        for s in (-1,1):
            c.add(cable(p,((s*.0210,1.4540,-.0890),(s*.0235,1.4400,-.1000),(s*.0225,1.4220,-.1090)),.0020,8),"strap")
            c.add(ellipsoid(p,(s*.0224,1.4190,-.1100),(.0040,.0062,.0040)),"black")


def patrol_pack(c):
    """A flat pack for one night's work, on straps of its own."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    out = turned("y",180)
    kit.pouch(c,(.1460,.1560,.0430),(0,1.2050,.2080),out,"haul",.011,.032,.0034,391,sag=.006)
    kit.pouch(c,(.1080,.0640,.0140),(0,1.1280,.2600),out,"haul",.006,.014,.0022,393)
    teams.shoulder_straps(c,"strap")
    c.add(strap(q,((.0790,1.3250,.1760),(.0840,1.3900,.1680),(.0880,1.4420,.1680)),.0400,.0090,(0,.1,1),.003),"strap",.003)
    c.add(strap(p,((-.0400,1.3500,.2000),(-.0320,1.3800,.2020),(.0320,1.3800,.2020),(.0400,1.3500,.2000)),.0240,.0072 if c.plain else .0048,(0,.3,1),.002),"web",.001)
    if c.plain:
        return
    rear = np.maximum(.2400-c.z,np.abs(c.d)-.012)
    for y in (1.0980,1.1380,1.2480,1.2880):
        tack = np.abs((c.x/.038+.5)%1-.5)*.038
        half = .1000 if y<1.2 else .1220
        c.coat(np.maximum(np.maximum(band(c.y,y,.0122),q[:,0]-half),rear),.0023*np.clip(.4+tack/.012,0,1),"web")
        c.cut(np.maximum(np.maximum(tack-.0007,band(c.y,y,.0095)),np.maximum(np.maximum(q[:,0]-half,rear),np.abs(c.d)-.0014))+.0002)
    # The zip over its top and two straps that draw it flat.
    c.add(np.maximum(np.maximum(np.abs(c.z-.2220)-.0042,np.abs(c.d)-.0022),1.1500-c.y),"trim")
    for s in (-1,1):
        c.add(strap(p,((s*.1180,1.3550,.2350),(s*.1180,1.3200,.2620),(s*.1180,1.2100,.2690),(s*.1180,1.0900,.2640),(s*.1180,1.0560,.2400)),.0240,.0030,((0,.6,1),(0,0,1),(0,0,1),(0,-.6,1))),"web")
        buckle(c,(s*.1180,1.2050,.2720),out)


def strapped_charge(c):
    """The charge on the outside of that pack, held by its two side straps."""
    teams.satchel(c,.3050,1.0300,1.3550)
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    for y in (1.0900,1.2980):
        c.add(strap(q,((.1450,y,.2050),(.1610,y,.2500),(.1625,y,.3050),(.1500,y,.3370),(.1250,y,.3460)),.0240,.0072 if c.plain else .0032,
                    ((1,0,-.3),(1,0,0),(.8,0,.6),(.3,0,1)),.001),"strap",.001)


# ------------------------------------------------------- the two silent guns

# One weapon under different furniture, measured on a photograph of the pair
# lying side by side: 875 mm long as the AS Val, 894 as the VSS. The wooden stock
# is 34 mm shorter here, so that its butt meets the same shoulder.
TIP = (0,BORE,-.6080)
CATCH = (.0285,.0640,-.1805)
VAL = arms.Weapon(arms.Feed((0,-.0600,-.1800),11.5,(-.0135,-.0610,-.1790),arms.RIGHT,(0,.40,-.92),(0,.0360,-.1620),CATCH,hinge=(0,.0400,-.1900)),
                  eye=(0,.0975,.0450), muzzle=TIP)
VSS = arms.Weapon(arms.Feed((0,-.0280,-.1720),11.5,(-.0135,-.0300,-.1710),arms.RIGHT,(0,.40,-.92),(0,.0360,-.1620),CATCH,hinge=(0,.0400,-.1900)),
                  eye=(-.0080,.1280,.0790), sight=Sight(.0220,.3350,.1060,CHEVRONS,.0030), muzzle=TIP)


def silenced(c):
    """What the two share: the silencer round the barrel with both sights on it,
    the stippled fore-end, the milled receiver and the handle of its bolt."""
    p,ax = c.p,np.abs(c.x)
    c.add(rod(p,(0,BORE,-.6080),(0,BORE,-.4180),.0196,edge=.0016),"can")
    c.add(rod(p,(0,BORE,-.4240),(0,BORE,-.2860),.0168),"can",.0015)
    c.add(rod(p,(0,BORE,-.3000),(0,BORE,-.2860),.0194,edge=.0010),"black",.001)
    front = plate(p,mm((-597,72),(-597,90),(-593,96),(-577,96),(-573,90),(-571,72)),.0072,.0015)
    c.add(front,"black",.001)
    c.add(plate(p,mm((-354,70),(-354,85),(-346,91),(-333,91),(-330,85),(-286,84),(-286,70)),.0092,.0015),"black",.001)
    c.add(slab(p,(0,.0875,-.3060),(.0060,.0022,.0230),.0008),"steel")
    c.add(slab(p,(0,.0885,-.2890),(.0098,.0062,.0048),.0014),"black")
    fore = np.maximum(plate(p,mm((-188,22),(-188,88),(-284,87),(-287,84),(-287,41),(-284,39),(-238,29),(-214,22)),.0240,.0040),ax+.55*np.maximum(c.y-.0680,0)-.0246)
    c.add(fore-(0 if c.plain else .00016*noise(p,900,401,1)),"polymer",.0006)
    # Receiver with the cheeks of its magazine well, and the arched cover.
    c.add(plate(p,mm((9,27),(9,56),(-2,64),(-191,64),(-191,25),(-127,4),(-113,3),(-113,37),(-61,37),(-61,22),(-10,22)),.0158,.0014),"receiver",.0006)
    c.add(plate(p,mm((-191,25),(-191,58),(-124,58),(-124,6),(-128,4)),.0174,.0016),"receiver",.0010)
    r = .0125
    arch = np.maximum(np.hypot(np.maximum(ax-.0152+r,0),np.maximum(c.y-.0886+r,0))-r,.0550-c.y)
    cover = np.maximum(arch,polygon(c.z,c.y,mm((-191,55),(-191,89.5),(-30,89.5),(-12,84),(-6,72),(-6,55))))
    c.add(cover,"receiver",.0006)
    # Trigger and its guard, the magazine catch, the selector and the bolt.
    c.add(slab(p,(0,.0025,-.0870),(.0062,.0017,.0300),.0012),"receiver")
    c.add(plate(p,mm((-62,.8),(-62,24),(-54,24),(-54,.8)),.0062,.0012),"receiver",.001)
    c.add(path(p,((0,.0400,-.0755),(0,.0270,-.0790),(0,.0150,-.0835),(0,.0065,-.0895)),(.0034,.0032,.0028,.0023)),"steel")
    c.add(plate(p,mm((-126,14),(-117,14),(-116,2),(-121,-12),(-126,-11)),.0050,.0010),"steel")
    c.add(plate(p,mm((-50,44),(-55,57),(-70,62),(-110,65.5),(-120,65),(-120,55.5),(-109,53),(-74,54.5),(-64,40),(-54,39)),.0013,.0006,.0172),"black")
    c.add(capsule(p,(.0100,*CATCH[1:]),(.0270,*CATCH[1:]),.0045),"steel")
    c.add(ellipsoid(p,CATCH,(.0058,.0066,.0066)),"steel",.002)
    well(c,-.1935,-.1290,.0240,.0480,.0128)
    # Sling: from the back of the receiver to the fore-end, on the left.
    c.add(strap(p,teams.curve(arms.SLINGS["RUteam Rifle"],12),.0240,.0026,(-1,0,0)),"sling")
    if c.plain:
        return
    out,spin = np.hypot(c.x,c.y-BORE),np.arctan2(c.x,c.y-BORE)
    c.cut(rod(p,(0,BORE,-.6200),(0,BORE,-.5900),.0070),material="soot")
    c.cut(np.maximum(np.abs(out-.0135)-.0008,c.z+.6070))
    # A stretch of the front tube is roughened for the hand that unscrews it.
    rough = np.abs(c.z+.4935)-.0750
    c.stain(np.maximum(rough,.0170-out),"knurl")
    c.d += .0002*noise(p,900,402,1)*(rough<0)*(out>.018)*(out<.021)
    for at in (-.5700,-.4170,-.3010):
        c.cut(np.maximum(np.abs(c.z-at)-.0007,(.0184 if at<-.4 else .0180)-out))
    c.cut(np.maximum(np.maximum(np.abs((spin*4/2/pi)%1-.5)*.030-.0028,.0180-out),np.abs(c.z+.6045)-.0045))
    # The post between its ears, the notch of the rear sight and its slide.
    c.cut(np.maximum(np.maximum(front+.0030,ax-.0042),.0850-c.y))
    c.add(rod(p,(0,.0800,-.5850),(0,.0945,-.5850),.0011),"steel")
    c.cut(slab(p,(0,.0955,-.2890),(.0011,.0022,.0080),.0004))
    pin(c,-.3400,.0800,.0030,.0092,"steel",.0016)
    c.add(slab(p,(0,.0905,-.3180),(.0085,.0026,.0050),.0010),"black")
    # The bolt behind its port, the gap under the cover, pins and the ribs on it.
    c.cut(np.maximum(plate(p,mm((-189,58),(-189,78.5),(-119,78.5),(-115,74),(-115,58)),.05,.0012),.0136-c.x),material="steel")
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0645)-.0005,np.abs(ax-.0158)-.0014),np.abs(c.z+.0560)-.0560))
    for z in (-.1000,-.0640,-.0420):
        c.coat(np.maximum(np.maximum(np.abs(c.z-z)-.0042,.0700-c.y),np.abs(cover)-.004),.0007,"receiver",.0010)
    c.cut(np.maximum(np.abs(c.z+.1130)-.0006,np.maximum(np.abs(cover)-.0016,.0660-c.y)))
    for z,y,q in ((-.0180,.0420,.0030),(-.0500,.0290,.0024),(-.0980,.0460,.0026),(-.1780,.0420,.0022),(-.0060,.0350,.0026)):
        pin(c,z,y,q,.0158,"steel",.0008)
    c.add(capsule(p,(.0170,.0480,-.0590),(.0205,.0480,-.0590),.0030),"black",.001)
    # Each long edge of the fore-end is a facet, its front a steel cap.
    c.stain(np.maximum(-.2835-c.z,fore-.001),"polymer")
    c.add(frame(p,(-.0230,.0500,-.2840),(.0030,.0130,.0050),.0020),"steel")
    c.add(frame(p,(-.0175,.0470,.0060),(.0030,.0130,.0050),.0020),"steel")


def as_val(c):
    """AS Val, 9 x 39 mm, with its skeleton stock unfolded."""
    p = c.p
    silenced(c)
    pistol_grip(c,mm((-12,26),(-9,23),(-1,-28),(8,-62),(5,-68),(-32,-73),(-40,-68),(-38,-52),(-44,-27),(-51,-4),(-57,2),(-59,22),(-57,26)),.0150,"grip")
    c.add(plate(p,mm((-4,28),(24,30),(27,36),(27,56),(9,59),(-4,58)),.0125,.0020),"black",.001)
    thick = .0072 if not c.plain else .0078
    c.add(path(p,((0,.0445,.0100),(0,.0425,.1200),(0,.0400,.2380)),(thick,)*3,.002),"black",.002)
    c.add(path(p,((0,.0415,.0560),(0,.0270,.0820),(0,-.0040,.1290),(0,-.0350,.1980),(0,-.0470,.2400)),(.0066,)*5,.002),"black",.002)
    c.add(plate(p,mm((131,47),(156,46),(152,-14),(133,-8)),.0050,.0015),"black",.002)
    c.add(plate(p,mm((228,47),(242,48),(246,44),(254,-54),(250,-60),(237,-60)),.0100,.0035),"black",.003)
    if c.plain:
        return
    pin(c,.0150,.0440,.0052,.0125,"steel",.0016)
    c.cut(np.maximum(np.maximum(np.abs(c.z-.0035)-.0008,.0110-np.abs(c.x)),band(c.y,.0440,.0130)))
    c.cut(np.maximum(plate(p,mm((233,38),(241,38),(247,-50),(240,-50)),.05,.002),.0085-np.abs(c.x)))
    # Fine ribs across the back of the butt and a rough panel on the grip.
    c.cut(np.maximum(np.maximum(np.abs((c.y/.0060)%1-.5)*.0060-.0010,.2440-c.z),np.abs(c.d)-.0012))
    c.cut(np.maximum(np.maximum(np.abs(((c.y+.18*c.z)/.0052)%1-.5)*.0052-.0009,.0138-np.abs(c.x)),polygon(c.z,c.y,mm((-46,4),(-20,4),(-10,-44),(-32,-48)))))


def vss(c):
    """VSS: the same action in a wooden stock with two windows, and the PSO-1
    scope on the left of the receiver."""
    p = c.p
    silenced(c)
    wood = plate(p,mm((8,22),(8,54),(20,43),(98,40),(231,36),(232,-79),(47,-73),(-38,-76),(-42,-70),(-35,-60),(-38,-40),(-51,-5),(-55,3),(-55,22)),.0185,.0070)
    for window in (((101.9,12),(15.7,12),(4,-2.7),(5.6,-24.6),(26,-52),(88.6,-54.4),(98,-44)),
                   ((210,6.7),(201,12),(131.6,12),(123.7,2.8),(129.8,-46.5),(137.7,-54.4),(194.7,-56),(208,-24.6))):
        # Sawn with round corners, 9 mm.
        at = np.array(mm(*window))
        reach = at-at.mean(0)
        at -= reach*(.0115/np.linalg.norm(reach,axis=1,keepdims=True))
        hole = polygon(c.z,c.y,at)-.0090
        wood = np.maximum(wood,-np.minimum(hole,(hole+np.maximum(.0185-np.abs(c.x),0)-.0040)*.7071))
    c.add(wood,"wood",.001)
    c.add(plate(p,mm((231,36),(248,37),(252,30),(253,-74),(249,-79),(231,-79)),.0180,.0050),"rubber",.0006)
    marksmen.side_scope(c,-.1220,.1280,-.0080,-.2560,.0790)
    if c.plain:
        return
    c.stain(np.maximum(c.z+.2360,np.abs(np.hypot(c.x+.0080,c.y-.1280)-.0180)-.0022),"black")
    # The pad breathes through staggered holes.
    row = np.floor((c.y+.079)/.0130)
    hole = np.hypot((c.z-.2420-.0055*(row%2-.5))/1.3,(c.y+.079)-(row+.5)*.0130)-.0028
    c.cut(np.maximum(np.maximum(hole,np.abs(c.y+.0210)-.0500),.0130-np.abs(c.x)),material="soot")
    for z,y in ((-.0400,.0100),(.0000,.0380),(.0020,-.0640)):
        pin(c,z,y,.0034,.0185,"steel",.0004)


def fluted(c,front,back,first,floor):
    """A straight-ribbed box for 9 x 39 mm: grooves reach in from either edge in
    turn, from this far below its lips."""
    arms.curved_magazine(c,front,back,(.0175,.0385,.0057,"lacquer"),.0120,46)
    c.add(plate(c.p,mm(*floor),.0136,.0020),"magazine")
    if c.plain:
        return
    n = c.down/.0105
    side = np.where(np.floor(n)%2==0,.0055,-.0055)
    groove = np.maximum(np.abs(n%1-.5)*.0105-.0017,np.abs(c.across-side)-.0190)
    c.cut(np.maximum.reduce((groove,.0108-np.abs(c.x),first-c.down,c.down-c.reach+.0170)))


def val_magazine(c):
    fluted(c,((-190,40),(-192,22),(-199,-11),(-210,-48),(-224,-92)),((-131,40),(-133,5),(-137,-15),(-144,-52),(-156,-113)),.0420,
           ((-222,-88),(-226,-98),(-157,-120),(-152,-108)))


def vss_magazine(c):
    fluted(c,((-190,40),(-192,22),(-200,-10),(-208,-36)),((-131,40),(-133,5),(-138,-25),(-146,-58)),.0420,((-206,-32),(-210,-42),(-147,-64),(-143,-53)))


# ------------------------------------------------------------ the four men

# Four outfits, dealt by the face so that most teams show all of them.
A,B,C,D = (0,2,4),(1,3,5),(6,8,10),(7,9,11)


class Spetsnaz(teams.Raid):
    fourth = True

    def pouch(self,x):
        return (x,1.1650,-.1810+.60*x*x),turned("y",-x*68)

    def head(self):
        for name,wearers in zip(("Head","Head B","Head C","Head D"),(A,B,C,D)):
            self.d.skull(name,wearers)

    def helmet(self):
        d = self.d
        d.hang("Head","Helmet")
        d.hang("Head","Chin strap",snug=True)
        d.flips("Goggles",HINGE,RAISED)
        if self.heavy:
            d.hood(D)
            return
        # Ear cups, goggles over the eyes, strips of cloth or dark glasses.
        d.face("Headset",A+C)
        d.face("Dust goggles",B)
        d.face("Helmet scrim",C)
        d.face("Glasses",D)
        d.face("Beacon",A)
        d.face("Helmet light",D)

    def vest(self):
        hang = self.d.hang
        hang("Chest","Vest")
        for x in (-.0800,0,.0800):
            hang("Chest","Mag pouch",*self.pouch(x))
        hang("Chest","Radio",(-.0930,1.3300,-.1660),turned("y",9)@turned("x",9))
        hang("Chest","Admin pouch",(.0420,1.3280,-.1620),turned("x",7))
        hang("Chest","Patrol pack")
        if not self.heavy:
            with option(self.d.bones["Chest"],"Face",A+B):
                hang("Chest","Laid hood")

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        hang("Hips","Pistol pouch",(-.1480,.9790,-.1180),turned("y",50))
        hang("Hips","Kit pouch",(-.2210,.9480,.0200),turned("y",94))
        hang("Hips","Aid pouch",(0,.9760,.1700),turned("y",180))

    def knees(self):
        self.d.hang("LegR","Holster")
        for side in "LR":
            self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        self.d.hang("Chest","Pack")

    def weapon(self):
        if self.heavy:
            self.d.arm("Scoped rifle",*self.pouch(-.0800),VSS)
        else:
            self.d.arm("Rifle",*self.pouch(-.0800),VAL)
