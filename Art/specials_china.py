"""Sea Dragons in the marine blue digital uniform, with a suppressed QCW-05."""
import numpy as np

import arms
import kit
import specials as teams
from arms import BORE, mm, muzzle, pin, pistol_grip, trigger, well
from sights import DOT, Sight
from soldier import Look, Piece, ease, plate, rod, slab, turned
from uniform import blotch, fade, lay, pixels, tone
from wardrobe import option


def marine():
    """Type 07 ocean print. Scattered square dots break up the pale islands."""
    rng = np.random.default_rng(75)
    blue,ink,white = (blotch(rng,35,46)+.42*blotch(rng,13,18) for _ in range(3))
    cloth = fade("69696b","878787",blotch(rng,44,36))
    cloth = lay(cloth,pixels(blue,5,rng,.35),-.22,tone("4e586a"))
    cloth = lay(cloth,pixels(ink+.24*blue,5,rng,.26),.16,tone("141b25"))
    cloth = lay(cloth,pixels(white-.43*blue,5,rng,.33),1.30,tone("afb0af"))
    return np.clip(cloth*(1+.045*blotch(rng,1,1)[...,None]),0,1)


def china():
    tag = "CNteam"
    sea = marine()
    # Let the hem clear the padded collar of the boot.
    leg = ((.122,.098,.002,.064,.085),(.150,.098,.005,.066,.085),*teams.OPEN[2:])
    spec = dict(seed=75,leg=sea,sleeve=sea,coat=sea,pile="394b60",stretch=sea,rig="24282b",strapped="R",
                trousers=teams.assault_trousers,crease=.44,
                cut=dict(coat=teams.CLOSE,sleeve=teams.SET,leg=leg,length=(1.04,1.07,1.05),girth=(1.03,1.04,1.03),bend=(12,14,18),loose=True))
    men = {"Head":kit.CHINA_MEN["Head"],
           "Head B":dict(kit.CHINA_MEN["Head B"],cloth="25303d"),
           "Head C":dict(kit.CHINA_MEN["Head C"],cloth="191c21"),
           "Head D":dict(style="gaiter",cloth="465467",skin="a67752",hair="181414",iris="241912",nose=1.03,cheeks=1.04,jaw=1.02,fold=.9)}
    looks = {**teams.HK_LOOKS,**kit.COMMON_LOOKS(),**kit.CHINA_LOOKS(),
        "cloth":Look(sea,.93),"cover":Look("333942",.65),"shell":Look("383d43",.58,wear=.45,dust=.08,bare="767d83",kind=1),
        "gear":Look("282e33",.88,grain=.12,dust=.08),"web":Look("373c40",.88,grain=.14,dust=.08),"trim":Look("1c2327",.9,grain=.11),
        "mesh":Look("21282c",.95,grain=.1),"pile":Look("303236",.98,grain=.16),"strap":Look("23272c",.86,dust=.06),
        "satchel":Look("363b3e",.83,grain=.12),"cord":Look("a8723a",.8,wear=0,dust=0,grain=0),"stick":Look("a7b25a",.35,dust=.02),
        "hardware":Look("25262a",.46,.15,.5,.06,.03,"77756f"),"cups":Look("323738",.58,dust=.06),"nods":Look("1e2023",.52,wear=.45,dust=.05,kind=1),
        "optic":Look("273d46",.10,dust=.01,grain=0),"black":Look("1b1d20",.46,dust=.06),"foam":Look("151518",1.,dust=0),
        "polymer":Look("33393e",.60,dust=.07),"radio":Look("292b2f",.58),"pads":Look("272931",.94),
        "suede":Look("302e2b",.89,dust=.18),"canvas":Look("212327",.93,dust=.12),"sole":Look("201f1e",.85,dust=.28),
        "lace":Look("222223",.9),"sock":Look("2d2e31",.98),"glove":Look("282932",.86,grain=.12,dust=.08),
        "palm":Look("222428",.8,dust=.10),"guard":Look("191a1d",.62)}
    pieces = teams.outfit(tag,men,spec)
    for piece in teams.equipment(tag):
        if piece.name==tag+" Mag pouch":
            piece.sculpt = pocket
        if piece.name==tag+" Knee pad":
            piece.looks = {"gear":Look("343b41",.86,grain=.12,dust=.15)}
        pieces.append(piece)
    pieces.append(Piece(tag+" Helmet light",kit.helmet_light,(-.145,1.655,-.146),(-.070,1.719,-.034),.0009,430,68,1.25,.005))
    gun = {**arms.CHINESE_LOOKS,"can":teams.HK_LOOKS["can"],"grip":teams.HK_LOOKS["grip"]}
    pieces += [
        Piece(tag+" Rifle",qcw05,(-.040,-.110,-.490),(.040,.202,.258),.0009,3300,450,1.55,.004,looks=gun,trim=muzzle(TIP,.024)),
        Piece(tag+" Rifle magazine",qcw_magazine,(-.022,-.159,.010),(.022,.065,.135),.0008,420,40,1.5,.004,looks=gun),
    ]
    return pieces,looks


def pocket(c):
    """Four narrow pockets fit where three rifle magazines would normally go."""
    kit.pouch(c,(.027,.058,.020),(0,-.014,0),bulge=.002,r=.008,lumps=.001)
    c.add(slab(c.p,(0,.057,0),(.021,.041,.016),.004),"magazine")
    c.add(slab(c.p,(0,.096,0),(.023,.004,.017),.002),"black")
    if not c.plain:
        kit.ladder(c,None,c.x,(-.044,-.006,.032),.025)
        c.add(kit.strap(c.p,((0,.018,-.023),(0,.094,-.018),(0,.103,-.012),(0,.103,.015),(0,.032,.022)),.018,.003,
                        ((0,0,-1),(0,1,-1),(0,1,0),(0,0,1))),"web")


class SeaDragon(teams.SEAL):
    sleeves = {"":None}

    def helmet(self):
        self.d.hang("Head","Helmet")
        self.d.hang("Head","Chin strap",snug=True)
        self.d.hang("Head","Headset")
        self.d.face("Glasses",(1,3,5,7,9,11))
        self.d.face("Beacon",(0,3,4,7,8,11))
        self.d.face("Helmet light",(0,2,4,6,8,10))
        self.d.flips("Twin goggles",teams.HINGE,teams.RAISED,lead=False)
        self.d.flips("Goggles",teams.HINGE,teams.RAISED,lead=True)
        # With his cheek on the high stock, tip the tubes up to the line
        # of sight. The bracket follows the bridge up to the fixed hinge.
        for down in self.d.bones["Head"].legs.values():
            for _,points in down:
                p = np.asarray(points)
                eye = (0,1.613,-.122)
                tip = (p-eye)@turned("x",15).T+eye
                points[:] = (p+(tip-p)*ease((1.689-p[:,1:2])/.039)).tolist()

    def vest(self):
        hang = self.d.hang
        hang("Chest","Vest")
        for x in (-.087,-.029,.029,.087):
            hang("Chest","Mag pouch",*self.pouch(x))
        hang("Chest","Radio",(-.183,1.188,-.026),turned("y",83),scale=.95)
        with option(self.d.bones["Chest"],"Face",(0,1,4,6,8,11)):
            hang("Chest","Admin pouch",(.022,1.335,-.160),turned("x",7))
        with option(self.d.bones["Chest"],"Face",(0,2,5,6,9,11)):
            hang("Chest","Side pouch",(.158,1.172,-.123),turned("y",-58))

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        hang("Hips","Pistol pouch",(-.148,.979,-.118),turned("y",50))
        hang("Hips","Kit pouch",(-.181,.966,.101),turned("y",125))
        hang("Hips","Aid pouch",(0,.976,.170),turned("y",180))

    def weapon(self):
        self.d.arm("Rifle",*self.pouch(-.087),QCW05)

    @staticmethod
    def outline(part):
        part.pipe((0,BORE,-.251),TIP,.024,"glove",n=6)
        part.block((0,.042,0),(.044,.067,.49),"weapon")
        part.block((0,.107,-.038),(.029,.041,.184),"weapon")
        part.bar((0,.005,.096),(0,-.137,.043),.031,.046,"weapon")


# 500 mm body (weaponsystems.net/system/1668-QCW05). Profile and optic from
# the two side views of the display gun in Small Arms Defense Journal.
TIP = (0,BORE,-.480)
# The reflex sight has free eye relief: the eye is a point on its axis, like that of iron sights.
QCW05 = arms.Weapon(arms.Feed((0,-.067,.073),19,(-.016,-.068,.074),arms.RIGHT,(0,.36,-.93),(0,.033,.100),(0,.090,-.079),pull=(0,-.9903,-.1392)),
                    eye=(0,.1515,.078), sight=Sight(.0135,.1270,mark=DOT,at=-.1000), muzzle=TIP, support=(0,-.009,.071))


def qcw05(c):
    """The handle is open below the sight. The mag hangs behind the fist."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    teams.suppressor(c,TIP[2],-.251,.024)
    c.add(rod(p,(0,BORE,-.306),(0,BORE,-.245),.025,edge=.002),"black")
    c.add(rod(p,(0,BORE,-.257),(0,BORE,-.201),.011),"steel")
    body = mm((-235,66),(-231,74),(-183,74),(-180,70),(232,70),(245,58),(245,2),(145,15),
              (133,-13),(69,-13),(55,7),(-111,7),(-135,15),(-224,30))
    c.add(plate(p,body,.0215,.006),"polymer")
    c.add(plate(p,mm((48,34),(144,35),(139,-9),(132,-18),(65,-18),(57,-9)),.023,.004),"receiver",.003)
    c.add(slab(p,(0,.035,.240),(.005,.034,.006),.004),"rubber")
    c.add(rod(p,(0,.062,-.175),(0,.062,.232),.014,edge=.004),"receiver",.004)
    # Ribbed lower handguard and a raised lip in front of the hand.
    lower = plate(p,mm((-236,56),(-120,48),(-112,9),(-207,23),(-231,27)),.023,.009)
    rib = np.abs(((z-.20*(y-.02))/.010)%1-.5)
    c.add(lower if c.plain else lower+.003*np.exp(-(rib/.21)**2)*(y<.046)*(z<-.123),"polymer",.002)
    c.add(rod(p,(0,BORE,-.240),(0,BORE,-.228),.027,edge=.002),"receiver")
    pistol_grip(c,mm((-51,14),(-4,14),(-13,-14),(11,-82),(9,-92),(-32,-99),(-42,-56),(-41,-26)),.0155,"grip")
    trigger(c,-.074,.009,guard="polymer",low=.035,length=.071,back=.52)
    well(c,.064,.127,-.018,.052,.0169)
    # Arch of the carrying handle, charging lever, front sight with a hood.
    handle = mm((-153,65),(-119,113),(-112,119),(46,119),(54,113),(60,70),(70,63))
    c.add(plate(p,handle,.015,.004),"receiver",.002)
    c.cut(plate(p,mm((-126,78),(-107,106),(36,106),(40,103),(37,80),(33,77)),.040,.004)-.001)
    c.add(plate(p,mm((-94,73),(-83,85),(-86,101),(-80,98),(-69,84),(-68,73)),.008,.002),"black")
    c.add(slab(p,(0,.084,-.149),(.007,.016,.009),.002),"black")
    c.add(rod(p,(0,.111,-.156),(0,.111,-.143),.016,edge=.001),"steel")
    c.cut(rod(p,(0,.111,-.161),(0,.111,-.138),.012),material="soot")
    c.add(rod(p,(0,.098,-.149),(0,.111,-.149),.002),"steel")
    # Keep the sight line and cheek weld. Leave room behind the glass for
    # the longer of the two sets of goggles when swung down at night.
    b = QCW05.eye[1]
    for at in (-.100,-.043):
        c.add(slab(p,(0,.126,at),(.011,.011,.010),.0015),"sight")
        c.add(rod(p,(0,b,at-.006),(0,b,at+.006),.019),"black")
    c.add(rod(p,(0,b,-.139),(0,b,-.027),.015,edge=.002),"sight")
    c.add(rod(p,(0,b,-.147),(0,b,-.129),.018,edge=.001),"black")
    c.add(rod(p,(0,b,-.036),(0,b,-.022),.018,edge=.001),"black")
    c.add(slab(p,(0,b+.016,-.072),(.015,.012,.023),.004),"sight")
    c.add(rod(p,(0,b+.025,-.125),(0,b+.025,-.055),.010),"black")
    c.add(rod(p,(-.022,b+.021,-.072),(.022,b+.021,-.072),.011),"steel")
    # Sling under the left edge, retained at the rear and front swivels.
    sling = arms.SLINGS["CNteam Rifle"]
    c.add(kit.strap(p,teams.curve(sling,10),.021,.004 if c.plain else .0026,(-1,0,0)),"sling")
    if c.plain:
        return
    for at in (sling[0],sling[-1]):
        c.add(kit.frame(p,at,(.005,.014,.005),.002),"steel")
    for at,h,r in ((-.147,b,.014),(-.022,b,.014),(-.125,b+.025,.007)):
        c.cut(rod(p,(0,h,at-.005),(0,h,at+.005),r),material="lens")
    c.cut(slab(p,(.022,.050,.117),(.005,.009,.022),.002),material="steel")
    c.cut(slab(p,(.018,.050,.117),(.003,.005,.018),.001),material="soot")
    c.cut(np.maximum.reduce((np.abs(y-.054)-.0008,.020-x,np.abs(z+.069)-.124)))
    for at,h,r in ((.225,.025,.005),(.056,.023,.007),(-.078,.022,.006),(-.017,.025,.005)):
        pin(c,at,h,r,.0215)
    c.add(slab(p,(-.023,.022,-.014),(.003,.004,.008),.002),"steel")
    rib = np.abs(((y+.010)/.006)%1-.5)*.006
    c.cut(np.maximum.reduce((rib-.0012,.014-x,np.abs(z+.020+.28*(y+.036))-.013,np.abs(y+.044)-.029)))


def qcw_magazine(c):
    front = ((80,35),(70,-16),(57,-53),(43,-87),(22,-126))
    back = ((122,35),(114,-16),(102,-56),(86,-96),(63,-144))
    arms.curved_magazine(c,front,back,(.009,.021,.0042,"brass"),.016,51)
    c.add(plate(c.p,mm((19,-124),(22,-131),(62,-150),(67,-141)),.0175,.002),"black")
    if not c.plain:
        c.cut(np.maximum.reduce((np.abs(np.abs(c.across)-.011)-.0016,.014-np.abs(c.x),.056-c.down,c.down-c.reach+.006)))
