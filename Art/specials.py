"""The special teams: four men, one charge between them, and weapons of their own.

They have a rifleman's body, joints and building blocks (kit.py). What a raid
asks for tells the two apart by the outline alone: a bare high-cut helmet with
night vision that folds up, big ear cups, a carrier hardly wider than its
plates, a pistol on the thigh, a short weapon with a suppressor, and nothing on
the back but the charge one of them carries. All of it is drawn on a sheet of
its own. docs/ROSTER.md names the units and what they are issued.
"""
from importlib import import_module
from importlib.util import find_spec
from math import cos, pi, radians, sin

import numpy as np

import arms
from arms import BORE, Weapon, mm, muzzle, pin, pistol_grip, rail, trigger, well
from kit import (COMMON_LOOKS, LACES, US_LOOKS, Wear, band, buckle, cable, chin_strap, cn_mag, combat_shirt, combat_sleeve, common, crown_beacon,
                 eyewear, frame, gloves, heads, knee_pad, ladder, limb_sheet, pouch, prints, radio, spade, strap, suit, torso_ring, us_brim, us_shell,
                 utility_pouch, war_belt)
from sights import HOLOGRAM, Sight
from soldier import (Cloth, Look, Piece, boot, ease, ellipsoid, fatigues, footprint, noise, onto, open_hand, path, plate, polygon, rod, slab, spline,
                     turned)

box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
CROP = ((0,1.690,-.130),(0,1,.174))


# ------------------------------------------------------------------ clothes

def holster_straps(s,spec):
    """The two bands that hold a holster to the thigh, on its side alone."""
    if spec["side"]==spec.get("strapped"):
        for y in (.806,.768):
            s.patch(band(s.y,y,.0118),.0020,.0022,cloth=spec["rig"],stitched=False)
            s.seam(s.y-y,double=False,depth=.0006)


def assault_trousers(cloth,seed,spec):
    """Trousers cut for kneeling: brown stretch cloth above and behind the knee,
    the print let in over the cap, close pockets on thigh and calf. The strap of
    the holster goes round the right thigh."""
    s = limb_sheet("leg",cloth,seed,.60,.122,.985)
    back,side,front = (k*s.width for k in (.25,.5,.75))
    stretch = spec["stretch"]
    s.seam(s.around(side))
    s.seam(s.around(0),double=False)
    s.patch(s.box(front-.004,s.at(.640),.250,.092,.016,6),.0006,cloth=stretch,stitched="double",rough=.97)
    s.patch(s.box(back,s.at(.522),.150,.120,.022),.0006,cloth=stretch,stitched="double",rough=.97)
    s.patch(s.box(front+.004,s.at(.502),.214,.196,.030),.0012,turn=.05,stitched="double")
    s.patch(s.box(side+.016,s.at(.742),.150,.170,.012,-4),.0011,.007,turn=.08,stitched="double")
    s.patch(s.box(side+.016,s.at(.822),.158,.052,.008,-4),.0015,.003,turn=-.06)
    s.patch(s.box(front-.028,s.at(.752),.062,.140,.010,-3),.0010,.004,turn=-.08,stitched="double")
    s.patch(s.box(side-.008,s.at(.335),.098,.120,.010,3),.0010,.005,turn=.1)
    s.patch(s.box(side-.008,s.at(.390),.104,.040,.007,3),.0013,.002,turn=-.1)
    holster_straps(s,spec)
    s.stitch(s.y-.146)
    s.stitch(s.y-.152)
    knee = np.exp(-(s.around(front)/.075)**2-((s.y-.51)/.085)**2)
    s.dust(.30*np.exp(-(s.y-.122)/.10)+.22*knee+.05)
    return s


# A bare arm: height, half its width and half its depth. 19 cm round the wrist,
# 30 below the elbow, which is a strong man's.
ARM = ((.838,.0285,.0320),(.888,.0290,.0325),(.915,.0310,.0345),(.950,.0355,.0390),(1.000,.0430,.0465),(1.040,.0465,.0495),(1.075,.0460,.0490),
       (1.107,.0435,.0475),(1.140,.0440,.0490),(1.200,.0455,.0510),(1.439,.0460,.0520))
ROLL = 1.139,1.186


def rolled_sleeves(tag,spec,skin):
    """The same shirt with its sleeves turned up twice, to above the elbow. The
    left wrist has a watch on it."""
    drape = fatigues(tag,spec["seed"],("sleeve",),**spec["cut"])
    out = []
    for k,side in enumerate("RL"):
        grid = drape["sleeve"+side]
        rows,cols = grid.shape[:2]
        y = np.linspace(.838,1.439,rows)[:,None]
        turn = np.arange(cols) if side=="R" else cols-1-np.arange(cols)
        # From the inner seam round the back. Outward is 0, forward 90 degrees.
        a = (pi+2*pi*turn/cols)[None]
        slant = y-.0045*np.cos(a+.6)-.0015*np.sin(3*a)
        rings = spline(ARM,rows*4)
        wide,deep = (np.interp(y,rings[:,0],rings[:,i]) for i in (1,2))
        near = lambda b:(a-b+pi)%(2*pi)-pi
        bump = lambda b,at,across,along,high:high*np.exp(-(near(b)/across)**2-((y-at)/along)**2)
        # The two muscles of the forearm, and the point of the elbow.
        r = 1/np.hypot(np.cos(a)/wide,np.sin(a)/deep)+bump(.75,1.045,.6,.045,.0030)+bump(2.7,1.020,.7,.050,.0022)+bump(-pi/2,1.106,.42,.016,.0036)
        # Two turns of cloth stand off the arm, the lower edge a little wider.
        low,high = ROLL
        mid = (low+high)/2
        cloth = 1/np.hypot(np.cos(a)/.0565,np.sin(a)/.0630)+.0022*np.sin(4*a+1.1+90*slant)*np.sin(a*2+k)+.0010*np.sin(11*a+2*k)
        cloth = cloth+.0035*np.sqrt(np.clip(1-((slant-mid)/((high-low)/2+.002))**2,0,1))-.0012*np.exp(-((slant-mid-.002)/.0022)**2)
        r = r+(cloth-r)*ease((slant-low)/.0045)
        arm = np.stack(((.223+r*np.cos(a))*(1 if side=="R" else -1),np.broadcast_to(y,r.shape),-r*np.sin(a)),-1)
        above = ease((slant-high)/.020)[...,None]
        sheet = rolled_sheet(prints(*spec["sleeve"]),spec["seed"]*7+31+k,spec,skin,side=="L")
        out.append(Cloth(f"{tag} Sleeve B {side}",arm+(grid-arm)*above,sheet.flip() if side=="L" else sheet,
                         (np.array((0,.09,.17,.24,.30,.35,.39,.42,.445,.47,.488,.497,.505,.52,.535,.55,.565,.578,.59,.61,.635,.665,.70,.74,.78,.82,.86,.90,.935,.97,1)),28),
                         (np.array((0,.2,.42,.492,.508,.572,.60,.78,1)),8),crease=spec["crease"]))
    return out


def rolled_sheet(cloth,seed,spec,skin,watch):
    s = combat_sleeve(cloth,seed,spec)
    out,back = .5*s.width,.25*s.width
    a = pi+2*pi*s.u/s.width
    slant = s.y-.0045*np.cos(a+.6)-.0015*np.sin(3*a)
    low,high = ROLL
    # Nothing of the shirt's seams below the roll.
    for field in (s.relief,s.raised):
        field *= np.clip((slant-high)/.002,0,1)
    s.patch(slant-high,.0014,cloth=cloth,turn=.35,stitched=False)
    s.seam(slant-(low+high)/2-.002,double=False,depth=.0012)
    s.stitch(slant-high+.0040)
    s.patch(slant-low,.0006,cloth=skin,stitched=False,rough=.60)
    bare = np.clip((low-slant)/.002,0,1)
    # Browner and hairier outside than in, red at the elbow.
    s.tint(bare*(.12+.22*np.exp(-(s.around(out)/.085)**2)),"6e4a30")
    s.tint(bare*.16*np.exp(-(s.around(back)/.035)**2-((s.y-1.106)/.022)**2),"94533f")
    from scipy.ndimage import gaussian_filter
    n = gaussian_filter(s.rng.normal(size=s.u.shape),(9,7),mode=("nearest","wrap"))
    s.colour = s.colour*(1+bare*.022*n/n.std())[...,None]
    if watch:
        s.patch(np.abs(s.y-.9080)-.0105,.0010,.0016,cloth="1c1d1e",stitched=False,rough=.66)
        s.patch(s.box(out,s.at(.9080),.042,.036,.011),.0020,.0045,cloth="26282a",stitched=False,rough=.42)
        s.patch(s.box(out,s.at(.9080),.027,.024,.010),.0004,cloth="0d1113",stitched=False,rough=.16)
    return s


def low_boots(c):
    """Mid-height hiking boots, laced to a padded collar at the ankle, with a
    sock in them. The trousers fall open over them."""
    x,y,z = c.x,c.y,c.z
    top = y-.146-.16*np.maximum(z-.02,0)-.10*np.maximum(-z-.03,0)
    shell = boot(c.p)
    c.add(np.maximum(shell+.0045,y-.230),"sock")
    c.add(np.maximum(boot(c.p,None if c.plain else LACES()),top),"suede")
    c.add(np.maximum(np.maximum(shell-.0050,top-.004),.120+.16*np.maximum(z-.02,0)-y),"canvas",.003)
    if c.plain:
        slab_ = np.maximum(np.maximum(footprint(c.p)*.8-.0040,y-.0265),np.maximum(z-.086,-.2-z))
        c.d = np.maximum(np.minimum(c.d,slab_),.0012-y)
        return
    c.stain(np.maximum(y-.0275,-(shell-.0005)),"sole")
    # A rubber rand all round, higher at the toe, and mesh round the ankle.
    c.stain(np.maximum(y-.040-.016*ease((-z-.100)/.05),-(shell-.0004)),"sole")
    c.stain(np.maximum(np.maximum(.078+.35*np.maximum(-z-.02,0)-y,y-.128),np.abs(z-.004)-.044),"canvas")
    c.stain(np.maximum(np.maximum(np.abs(x)-.0150,z+.012),.066-y),"lace")


# ------------------------------------------------------------ on the helmet

def bare_helmet(c):
    """A high-cut helmet without a cover (Ops-Core pattern): painted shell with a
    raised crown, dark rails, loop patches, the shoe of the night vision on the
    brow and its battery pack behind, which balances it."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    brim,shell = us_brim(z),us_shell(p)
    c.add(np.maximum(shell,brim-y),"shell")
    # The crown stands a step above the sides and the brow.
    crown = np.maximum(polygon(x,z,((-.05,-.127),(.021,-.123),(.037,-.088),(.046,-.034),(.043,.028),(.031,.064),(-.05,.078))),1.690-y)
    c.coat(crown,.0024,"shell",.0015)
    c.cut(us_shell(p,-.0125),material="pads")
    c.add(np.maximum(np.abs(us_shell(p,-.0045))-.0070,np.abs(y-brim-.001)-.0038),"rubber",.002)
    rail_ = np.maximum(np.maximum(shell-.0088,-(shell+.004)),polygon(z,y,((-.117,1.664),(-.108,1.687),(-.062,1.6965),(-.014,1.6935),(.034,1.6830),(.060,1.6590),(.050,1.6455),(.030,1.6640),(-.030,1.6640),(-.060,1.6560))))
    c.add(rail_,"hardware",.0015)
    shroud = np.maximum(np.maximum(shell-.0076,-(shell+.004)),np.maximum(polygon(x,y,((-.02,1.745),(.0125,1.745),(.0230,1.726),(.0230,1.692),(.0145,1.679),(-.02,1.679))),z+.05))
    c.add(shroud,"hardware",.0015)
    # The mount in it, with two ears for the arm of the night vision.
    c.add(slab(p,(0,1.7100,-.1590),(.0150,.0185,.0215),.0030),"black",.001)
    for s in (-1,1):
        c.add(slab(p,(s*.0165,1.7010,-.1820),(.0034,.0100,.0110),.0022),"black",.0015)
    # Battery pack in its pouch, and the lead over the crown.
    lean = turned("x",-14)
    pouch(c,(.0410,.0270,.0165),(0,1.6680,.1130),lean,"gear",.003,.008,.0008,301)
    c.add(slab(p,(0,1.7005,.1150),(.0300,.0135,.0135),.004,lean),"black",.001)
    if c.plain:
        return
    c.add(cable(p,onto(us_shell,[(.020,1.6525+.107*sin(a),-.0265+.130*cos(a)) for a in np.radians((22,45,68,90,112,134,146))],.0034),.0020,24),"black")
    c.add(rod(p,(.0190,1.7050,.1130),(.0190,1.7220,.1100),.0045),"black")
    for a,b,w in ((-.100,1.6770,.0080),(-.072,1.6810,.0120),(-.038,1.6800,.0120),(-.004,1.6765,.0120),(.028,1.6705,.0080)):
        c.cut(np.maximum(np.maximum(np.abs(z-a)-w,np.abs(y-b)-.0030),.0046-shell)-.0006)
    for a,b in ((-.086,1.6800),(-.021,1.6875),(.013,1.6680),(.046,1.6580)):
        c.add(np.maximum(np.hypot(z-a,y-b)-.0034,band(shell,.0042,.0060)),"steel")
    c.cut(np.maximum(np.maximum(x-.0105,np.abs(y-1.708)-.0175),np.maximum(.0035-shell,z+.05))-.0006)
    # The lead from each ear cup to the battery pack lies along the rim.
    for s in (-1,1):
        c.add(cable(p,onto(us_shell,[(s*a,b,z_) for a,b,z_ in ((.1060,1.6340,.0220),(.0990,1.6320,.0480),(.0840,1.6330,.0730),(.0620,1.6410,.0930),(.0400,1.6580,.1050))],.0032),.0019,16),"black")
    # Bolts of the harness, and loop patches left blank.
    round_ = np.arctan2(x,y-1.6525)*.10
    for a,b in ((-.066,1.7180),(.056,1.7060)):
        c.add(np.maximum(np.hypot(z-a,y-b)-.0050,band(shell,.0004,.0022)),"shell",.0006)
        c.cut(np.maximum(np.hypot(z-a,y-b)-.0018,np.abs(shell-.0022)-.0016))
    for region in (np.maximum(np.hypot(np.maximum(np.abs(z+.018)-.018,0),np.maximum(x-.012,0))-.016,1.72-y),
                   polygon(z,round_,((.002,.070),(.046,.076),(.072,.092),(.080,.122),(.060,.124),(.034,.108),(.004,.104)))):
        c.coat(np.maximum(region,np.abs(shell)-.012),.0014,"pile")
    # Shock cord from the shroud to the sides holds the night vision down.
    for a in (-.62,.62):
        cord = np.maximum(np.abs(us_shell(p,.0018))-.0015,np.abs((y-1.700)-a*(c.x-np.sign(a)*.018))-.0016)
        c.add(np.maximum.reduce((cord,z+.03,.022-x,brim+.004-y)),"black")


def rail_headset(c):
    """Big ear cups on sprung arms from the helmet's rails and a boom microphone
    at the left cheek."""
    p,z = c.p,c.z
    q = np.stack((np.abs(c.x),c.y,z),1)
    k = turned("z",6)
    v = (q-np.array((.1045,1.6060,-.0040)))@k
    oval = np.hypot(np.maximum(np.abs(v[:,1])-.0130,0),v[:,2])-.0335      # 67 mm wide, 93 mm tall
    def disc(low,high,grow=0,r=.0100):
        a,b = oval-grow+r,np.abs(v[:,0]-(low+high)/2)-(high-low)/2+r
        return np.hypot(np.maximum(a,0),np.maximum(b,0))+np.minimum(np.maximum(a,b),0)-r
    c.add(disc(-.0130,.0190),"cups")
    c.add(disc(-.0290,-.0125,.0010,.0070),"rubber",.001)
    if not c.plain:
        c.cut(np.maximum(np.abs(oval+.0120)-.0009,.0165-v[:,0]))
        c.cut(np.maximum(np.maximum(np.abs(np.abs(v[:,1]+.0150)-.0050)-.0009,np.abs(v[:,2])-.0150),.0172-v[:,0]))
        c.add(rod(q,(.1200,1.5880,.0130),(.1275,1.5890,.0130),.0050),"rubber")
    # The arm: clamped to the rail, sprung over the middle of the cup.
    c.add(slab(q,(.1120,1.6780,.0130),(.0085,.0115,.0155),.003,k),"hardware")
    arm = path(q,((.1130,1.6790,.0130),(.1245,1.6690,.0110),(.1295,1.6480,.0050),(.1265,1.6100,-.0040)),(.0050,.0054,.0054,.0050))
    c.add(np.maximum(arm-.0020,np.abs(z-.002-.13*(c.y-1.645))-.0095),"hardware",.001)
    c.add(path(p,((-.114,1.580,-.016),(-.106,1.566,-.052),(-.086,1.553,-.100),(-.058,1.548,-.137)),(.0032,.0030,.0030,.0032)),"black")
    c.add(ellipsoid(p,(-.047,1.5475,-.1450),(.0145,.0085,.0092)),"foam")
    c.add(path(q,((.1080,1.6120,.0230),(.1080,1.6260,.0260),(.1068,1.6360,.0250)),(.0036,.0032,.0030)),"black")
    if c.plain:
        return
    c.cut(np.maximum.reduce((np.abs(np.abs(z-.0130)-.0070)-.0013,np.abs(c.y-1.6790)-.0070,.1170-np.abs(c.x))))
    for at in ((.1345,1.6500,.0055),(.1330,1.6120,-.0040)):
        c.add(rod(q,np.array(at)-(.004,0,0),at,.0048),"steel",.0010)


# Where the night vision turns on the brow, and how far up it is swung by day.
HINGE,RAISED = (0,1.6980,-.1870),118


def tubes(c,channels,bridge):
    """Night vision as it stands in front of the eyes. Each channel is one tube,
    drawn on the man's right and mirrored: where it starts, how far it looks out
    to the side in degrees and its length. `bridge` is half its width."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    for x,out,long in channels:
        way = np.array((sin(radians(out)),0,-cos(radians(out))))
        eye = np.array((x,1.6130,-.1640))
        c.add(rod(q,eye,eye+way*long,.0155,.0165,edge=.002),"nods",.004)
        # The ring that focuses it, ribbed for a gloved hand.
        c.add(rod(q,eye+way*(long-.0290),eye+way*long,.0190,edge=.0016),"black",.0015)
        front = eye+way*long
        if not c.plain:
            t = (q-front)@way
            off = q-front-t[:,None]*way
            spin = np.arctan2(off[:,1],off@np.array((-way[2],0,way[0])))
            c.cut(np.maximum(np.maximum(np.abs((spin*18/2/pi)%1-.5)*.0066-.0014,np.abs(np.linalg.norm(off,axis=1)-.0192)-.0013),np.abs(t+.0150)-.0085))
            c.stain(np.maximum(np.abs(t+long-.0300)-.0010,np.abs(np.linalg.norm(off,axis=1)-.0160)-.0020),"black")
        c.cut(rod(q,front-way*.0070,front+way*.0100,.0155),material="lens")
        c.add(ellipsoid(q,front-way*.0075,(.0145,.0145,.0040),turned("y",out)),"optic")
        c.add(rod(q,eye-way*.0110,eye+way*.0020,.0172,.0160,edge=.002),"rubber",.002)
        c.cut(rod(q,eye-way*.0200,eye-way*.0070,.0125),material="lens")
    # One bridge over all of them, and the arm up to the hinge.
    c.add(slab(p,(0,1.6440,-.1850),(bridge,.0066,.0130),.0035),"nods",.001)
    for x,out,long in channels:
        c.add(slab(q,(x+sin(radians(out))*.022,1.6345,-.1850),(.0110,.0090,.0150),.004),"nods",.004)
    c.add(path(p,((0,1.6980,-.1870),(0,1.6800,-.1905),(0,1.6480,-.1870)),(.0095,.0092,.0100),.002),"black",.001)
    c.add(rod(p,(-.0125,1.6980,-.1870),(.0125,1.6980,-.1870),.0088),"hardware")
    if c.plain:
        return
    c.cut(np.maximum(np.maximum(np.abs(c.x)-.0030,np.abs(c.y-1.6700)-.0100),-.1925-c.z))
    c.add(rod(p,(.0080,1.6660,-.1880),(.0135,1.6660,-.1880),.0056),"steel")
    c.add(rod(p,(bridge-.0200,1.6480,-.1850),(bridge-.0200,1.6560,-.1850),.0070),"black")
    c.add(cable(p,((-.0300,1.6500,-.1760),(-.0330,1.6760,-.1740),(-.0190,1.6960,-.1780)),.0024),"black")


def panoramic(c):
    """Four tubes in two pairs, the outer ones turned out (GPNVG-18)."""
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    c.add(slab(q,(.0465,1.6130,-.1700),(.0300,.0165,.0120),.0100,turned("y",10)),"nods",.004)
    tubes(c,((.0315,0,.0840),(.0615,24,.0780)),.0660)


def binocular(c):
    """Two tubes side by side, each on an arm of its own (AN/PVS-31)."""
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    c.add(slab(q,(.0330,1.6400,-.1780),(.0085,.0110,.0190),.004),"nods",.003)
    if not c.plain:
        c.add(rod(c.p,(-.0105,1.6460,-.2020),(.0105,1.6460,-.2020),.0064),"hardware",.001)
    tubes(c,((.0330,0,.0980),),.0400)


# ------------------------------------------------------------ on the chest

SLIM = ((-.119,1.112),(.119,1.112),(.127,1.124),(.127,1.326),(.084,1.418),(-.084,1.418),(-.127,1.326),(-.127,1.124))


def slim_carrier(c):
    """Two plates and what holds them: thin shoulder straps, a skeleton of three
    bands round the ribs, a flap for the magazines and the push-to-talk of the
    radio (JPC and AVS pattern)."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    lean = np.clip((y-1.24)/.19,0,1.2)**2
    zf,zb = z-.62*x*x-.020*lean,z+.58*x*x+.014*lean
    outline = polygon(c.x,y,SLIM)
    soft = 0 if c.plain else .0007*noise(p,34,311,2)+.0004*noise(p,95,312,2)
    def panel(zz,centre,half):
        u,v = outline+.008,np.abs(zz-centre)-half-.002*np.clip(1-(outline/.09)**2,0,1)*(outline<0)+.008
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.008-soft
    c.add(panel(zf,-.1370,.0150),"gear")
    c.add(panel(zb,.1400,.0145),"gear")
    ring = torso_ring(p,.1800,.1270)
    girdle = lambda at,half,lift,thick:np.maximum(np.maximum(np.abs(ring-lift)-thick,band(y,at,half)),.088-x)
    if c.plain:
        c.add(girdle(1.1600,.0570,.0062,.0052),"gear",.005)
    else:
        c.add(girdle(1.1600,.0550,.0042,.0022),"mesh")
        across = np.arctan2(z,x)*.165
        tack = np.abs((across/.038+.5)%1-.5)*.038
        for at in (1.1180,1.1600,1.2020):
            c.add(girdle(at,.0150,.0074,.0034)-soft,"gear",.0010)
            c.cut(np.maximum(np.maximum(tack-.0008,band(y,at,.0110)),np.maximum(np.abs(c.d)-.0015,.092-x)))
    line = np.array(((.088,1.394,-.122),(.093,1.426,-.097),(.098,1.448,-.063),(.100,1.462,-.022),(.100,1.462,.026),(.098,1.447,.073),(.093,1.424,.104),(.088,1.390,.129)))
    way = [(0,.6,-1),(0,.9,-.6),(0,1,-.3),(0,1,0),(0,1,.3),(0,.9,.6),(0,.6,1)]
    c.add(strap(q,line,.044,.0115,way,.005)-soft,"gear",.006)
    # The flap that holds the magazines.
    c.coat(np.maximum(np.maximum(x-.1150,band(y,1.1680,.0560)),z),.0042,"gear",.001)
    if c.plain:
        return
    c.stain(np.maximum(np.abs(outline+.0035)-.0035,np.minimum(zf+.1470,.1500-zb)),"trim")
    ladder(c,None,np.where(z<0,c.x,1.),[1.2530,1.2910],.110)
    ladder(c,None,np.where(z>0,c.x,1.),[1.130+.0400*i for i in range(6)],.106)
    # A blank loop panel high on the back.
    c.coat(np.maximum(np.maximum(np.maximum(x-.060,band(y,1.3930,.0150)),-z),np.abs(c.d)-.01),.0012,"pile")
    c.add(strap(p,((-.046,1.4080,.1440),(-.036,1.4300,.1500),(.036,1.4300,.1500),(.046,1.4080,.1440)),.024,.0046,(0,.3,1),.002),"web")
    for s in (-1,1):
        buckle(c,(s*.0920,1.4180,-.1230),turned("x",-46),.86)
        c.add(strap(p,((s*.0920,1.4040,-.1400),(s*.0890,1.3560,-.1500)),.020,.0024,(0,.2,-1)),"web")
        # Pulled to open the bands at the side.
        c.add(strap(p,((s*.1180,1.2050,-.1390),(s*.1200,1.1650,-.1410)),.012,.0026,(s*.3,0,-1)),"black")
    # Push-to-talk on the left, its lead down to the radio.
    c.add(slab(p,(-.0800,1.3650,-.1440),(.0155,.0215,.0080),.0035,turned("x",10)),"black")
    c.add(rod(p,(-.0800,1.3690,-.1500),(-.0800,1.3700,-.1560),.0095),"black")
    c.add(cable(p,((-.0800,1.3460,-.1470),(-.0880,1.3120,-.1490),(-.1230,1.2700,-.1340),(-.1600,1.2350,-.0880),(-.1820,1.2350,-.0480)),.0022,18),"black")


def admin_pouch(c):
    """What he reaches for first, high on the chest: a flat zipped pocket with
    light sticks and a marker in its loops and a tourniquet strapped across."""
    p = c.p
    puff = 0 if c.plain else .0009*noise(p,40,341,2)
    c.add(slab(p,(0,0,0),(.0700,.0430,.0130),.007)-puff,"gear")
    c.add(slab(p,(-.0040,-.0230,-.0200),(.0520,.0110,.0095),.006),"black",.001)
    if c.plain:
        c.add(slab(p,(.0300,.0240,-.0150),(.0230,.0220,.0070),.005),"gear",.002)
        return
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0320)-.0007,np.abs(c.x)-.0600),np.abs(c.d)-.0014))
    c.coat(np.maximum(np.maximum(np.abs(c.x+.0230)-.0370,np.abs(c.y-.0110)-.0150),np.maximum(c.z,np.abs(c.d)-.006)),.0014,"pile")
    c.add(strap(p,((-.0560,-.0230,-.0230),(.0480,-.0230,-.0230)),.0140,.0190,(0,0,-1),.004),"black",.001)
    c.add(rod(p,(-.0460,-.0230,-.0320),(.0100,-.0230,-.0320),.0038),"steel")
    for x_,r,stuff in ((.0270,.0058,"stick"),(.0400,.0058,"stick"),(.0530,.0062,"black")):
        c.add(rod(p,(x_,-.0050,-.0160),(x_+.002,.0500,-.0160),r),stuff)
    for y_ in (.0060,.0300):
        c.add(strap(p,((.0170,y_,-.0215),(.0610,y_,-.0215)),.0110,.0026,(0,0,-1)),"web")


def pistol_mags(c):
    """Two pistol magazines side by side in stiff open pockets."""
    p = c.p
    for s in (-1,1):
        c.add(slab(p,(s*.0235,.0090,0),(.0165,.0440,.0100),.004),"black")
        c.add(slab(p,(s*.0235,.0500,-.0005),(.0180,.0050,.0125),.002),"black")
        c.add(slab(p,(s*.0235,-.0120,0),(.0210,.0360,.0145),.005),"gear",.001)
    c.add(slab(p,(0,-.0080,.0140),(.0440,.0300,.0040),.002),"gear")
    if not c.plain:
        for s in (-1,1):
            c.add(strap(p,((s*.0235,.0180,-.0148),(s*.0235,-.0380,-.0158)),.0200,.0022,(0,0,-1)),"web")


def thigh_holster(c):
    """A pistol with a lamp under its barrel in a moulded holster. It hangs from
    the belt to the middle of the thigh and is strapped to the leg."""
    leg = np.hypot(c.x-.098,c.z*.94)
    p = c.p-np.array((.2145,.8300,.0040))
    x,y,z = p.T
    right = .15-c.x
    base = polygon(z,y,((-.036,.046),(.036,.046),(.040,-.044),(.028,-.074),(-.028,-.074),(-.040,-.044)))
    c.add(np.maximum(np.maximum(np.abs(leg-.1080)-.0030,base),right),"black")
    body = plate(p,((-.024,.056),(.020,.056),(.022,-.010),(.017,-.066),(.008,-.082),(-.016,-.082),(-.030,-.058),(-.034,-.004)),.0175,.006,.0175)
    c.add(body,"black",.002)
    c.add(rod(p,(.0175,-.0040,-.0330),(.0175,-.0620,-.0290),.0135),"black",.003)
    # The back of the slide and the grip stand out of its top.
    c.add(slab(p,(.0175,.0700,-.0050),(.0125,.0190,.0160),.003),"steel")
    c.add(slab(p,(.0175,.0640,.0390),(.0140,.0165,.0350),.006,turned("x",-17)),"grip",.002)
    c.add(slab(p,(.0175,.0560,-.0180),(.0205,.0085,.0110),.003),"black")
    c.add(strap(c.p,((.2075,.8640,.0040),(.2110,.9200,.0040),(.2060,.9820,.0040)),.0440,.0052,(1,0,0),.0015),"web",.001)
    if c.plain:
        return
    for a in (-.062,-.034):
        c.add(np.maximum(np.maximum(np.abs(leg-.1090)-.0030,band(y,a+.010,.0125)),np.maximum(np.abs(np.arctan2(c.z,c.x-.098))-.95,right)),"web")
    for s in (-1,1):
        buckle(c,(.1840,.8060,s*.0800),turned("y",-90+s*50),.8)
    c.cut(np.maximum(np.abs(body+.0045)-.0006,np.maximum(np.abs(c.d)-.0010,.0300-x)))
    for a in (.0610,.0670,.0730,.0790):
        c.cut(slab(p,(.0175,a,.0060),(.0140,.0010,.0045),.0005))
    for a in (.0260,.0390,.0520):
        c.cut(np.maximum(np.abs((z-a)+.30*(y-.064))-.0010,np.maximum(.0300-x,np.abs(y-.060)-.014)))
    for a,b in ((-.018,.030),(.010,.030),(-.012,-.052)):
        c.add(rod(p,(.0330,b,a),(.0362,b,a),.0036),"steel",.0004)


def satchel(c,z,low,high):
    """The charge itself: a flat canvas satchel with sheets of explosive in it,
    its middle this far behind him. A few turns of its cord lie loose on the
    outside, held by two straps, and lead to the firing device."""
    p,x = c.p,np.abs(c.x)
    mid,tall = (low+high)/2,(high-low)/2
    soft = 0 if c.plain else .0022*noise(p,22,321,2)+.0007*noise(p,80,322,2)
    # Fullest in the middle, with a flap over its upper third.
    full = .0070*np.clip(1-(x/.153)**2,0,1)*np.clip(1-((c.y-mid)/tall)**2,0,1)
    c.add(slab(p,(0,mid-.004,z),(.1530,tall-.004,.0330),.0200)-full-soft,"satchel")
    c.add(slab(p,(0,high-.0560,z+.0030),(.1590,.0560,.0365),.0170)-full-soft,"satchel",.001)
    back = z+.0400
    # Three turns that nobody laid with care: no two are of one size, and each
    # lies askew over the last. The end hangs slack on its way to the box.
    t = np.linspace(.04,3.02,46 if c.plain else 90)
    wide,tall_,lean = .0800+.0140*np.sin(2.3*t+.4),.0520+.0100*np.sin(2.9*t+1.8),.10+.22*np.sin(1.7*t+.6)
    u,v = wide*np.cos(2*pi*t),tall_*np.sin(2*pi*t)
    turns = np.stack((u*np.cos(lean)-v*np.sin(lean)-.0080+.0100*np.sin(2.6*t+1.),mid-.0200+u*np.sin(lean)+v*np.cos(lean)+.0090*np.cos(2.1*t),
                      back+.0060+.0058*t+.0020*np.sin(5.3*t)),1)
    cord = .0080 if c.plain else .0074
    c.add(path(p,turns,[cord]*len(turns),.0030 if c.plain else .0008),"cord")
    c.add(cable(p,(turns[-1],(.1010,mid-.0420,back+.0130),(.1290,mid-.0120,back+.0080),(.1180,mid+.0440,back+.0060)),cord*.9,8 if c.plain else 16),"cord")
    c.add(slab(p,(.1160,mid+.0620,back+.0040),(.0170,.0240,.0095),.003),"black",.001)
    for s in (-1,1):
        x_ = s*.0480
        c.add(strap(p,((x_,high-.0700,back+.0020),(x_,mid+.0560,back+.0270),(x_,mid+.0080,back+.0200),(x_,mid-.0740,back+.0270),(x_,low+.0340,back+.0010),(x_,low+.0060,back-.0100)),
                    .0230,.0080 if c.plain else .0030,(0,0,1),.001),"strap",.001)
        if not c.plain:
            buckle(c,(x_,high-.0800,back+.0070),turned("y",180),material="black")
    if c.plain:
        return
    c.add(rod(p,(.1160,mid+.0840,back+.0060),(.1160,mid+.0960,back+.0060),.0055),"steel")
    # The seam of the flap.
    c.cut(np.maximum(np.maximum(np.abs(c.y-high+.1040)-.0007,x-.1480),np.maximum(z+.02-c.z,np.abs(c.d)-.0014)))


def charge_pack(c):
    """The charge on two straps over the armour, for a man without a pack."""
    p = c.p
    satchel(c,.2050,1.0750,1.4650)
    shoulder_straps(c,"satchel")
    c.add(strap(p,((-.045,1.450,.200),(-.036,1.486,.202),(.036,1.486,.202),(.045,1.450,.200)),.024,.0070 if c.plain else .0046,(0,.3,1),.002),"strap",.001)


def shoulder_straps(c,cloth):
    """Two straps from the top of a bag over the armour, and the webbing that
    runs from them under the arms back to its foot."""
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    line = ((.088,1.440,.170),(.095,1.462,.110),(.100,1.478,.060),(.102,1.484,.010),(.102,1.480,-.040),(.098,1.452,-.092),(.094,1.418,-.132),(.106,1.350,-.152),(.130,1.290,-.135))
    way = [(0,.5,1),(0,.9,.5),(0,1,.2),(0,1,-.1),(0,.9,-.4),(0,.8,-.7),(.1,.3,-1),(.4,.1,-1)]
    c.add(strap(q,line,.0400,.0090,way,.003),cloth,.003)
    c.add(strap(q,((.130,1.292,-.135),(.158,1.232,-.110),(.186,1.170,-.040),(.188,1.135,.060),(.150,1.110,.180)),.0240,.0072 if c.plain else .0034,((.4,0,-1),(.8,0,-.7),(1,0,0),(.9,0,.6))),"strap",.002)


# ------------------------------------------------------------- the carbines

HK_WELL = -.1765,-.1105,-.0230,.0420,.0118


def holographic(c,z=-.1180,y=.0885):
    """A small holographic sight: one window under a square hood, buttons at its
    left, thrown on and off the rail by a lever (EOTech EXPS pattern)."""
    p,ax = c.p,np.abs(c.x)
    c.add(slab(p,(0,y+.0075,z+.004),(.0195,.0080,.0440),.0022),"sight")
    c.add(slab(p,(0,y+.0180,z+.022),(.0190,.0060,.0250),.0030),"sight",.002)
    hood = plate(p,[(z-.0400,y+.012),(z-.0370,y+.059),(z-.0320,y+.063),(z+.0060,y+.063),(z+.0110,y+.058),(z+.0140,y+.012)],.0262,.004)
    c.add(hood,"sight",.001)
    window = lambda half,grow=0:np.maximum(np.maximum(ax-.0195-grow,np.abs(c.y-y-.0390)-.0165-grow),np.abs(c.z-z+.0130)-half)
    c.cut(window(.05)-.001,material="soot")
    for at in (z-.0330,z+.0060):
        c.add(np.maximum(np.maximum(ax-.0200,np.abs(c.y-y-.0390)-.0170),np.abs(c.z-at)-.0012),"lens")
    if c.plain:
        return
    for a in (z+.010,z+.024):
        c.add(slab(p,(-.0200,y+.0180,a),(.0030,.0034,.0048),.0012),"rubber")
    c.add(slab(p,(-.0225,y+.0045,z-.004),(.0030,.0048,.0170),.0014),"black")
    c.add(rod(p,(-.0245,y+.0045,z-.014),(-.0180,y+.0045,z-.014),.0062),"steel")
    c.cut(np.maximum(np.abs(hood+.0050)-.0005,.0255-ax))
    for a in (z-.030,z+.004):
        c.add(rod(p,(.0255,y+.018,a),(.0275,y+.018,a),.0026),"steel")


def laser_box(c,z=-.3420,y=.0885):
    """Laser and lamp for shooting by night vision, on top of the fore-end
    (AN/PEQ-15)."""
    p = c.p
    c.add(slab(p,(0,y+.0165,z),(.0290,.0135,.0420),.0040),"laser")
    c.add(slab(p,(0,y+.0060,z+.006),(.0170,.0070,.0260),.0020),"laser")
    c.add(slab(p,(.0050,y+.0290,z-.008),(.0140,.0050,.0290),.0030),"laser",.002)
    if c.plain:
        return
    for x_,r in ((-.0185,.0072),(.0040,.0052),(.0190,.0064)):
        c.cut(rod(p,(x_,y+.0170,z-.050),(x_,y+.0170,z-.0360),r),material="lens")
    c.add(rod(p,(-.0130,y+.0290,z+.020),(-.0130,y+.0340,z+.020),.0078),"rubber")
    c.add(rod(p,(.0280,y+.0150,z+.016),(.0325,y+.0150,z+.016),.0060),"black")
    c.add(rod(p,(-.0140,y+.0170,z+.040),(-.0140,y+.0170,z+.0475),.0100),"laser")
    c.cut(np.maximum(np.abs(c.z-z-.022)-.0006,.0270-np.abs(c.x)))


def curve(points,n):
    """The same line in n even steps, bent smoothly through its points."""
    from scipy.interpolate import CubicSpline
    q = np.asarray(points,float)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(q,axis=0),axis=1))]
    return CubicSpline(t,q)(np.linspace(0,t[-1],n+1))


def suppressor(c,z0,z1,r,bore=BORE):
    """The can over the muzzle: capped, with flats for the spanner and a collar."""
    p = c.p
    c.add(rod(p,(0,bore,z0),(0,bore,z1-.014),r,edge=.0016),"can")
    c.add(rod(p,(0,bore,z1-.016),(0,bore,z1),r-.0022,edge=.0012),"black")
    if c.plain:
        return
    out,spin = np.hypot(c.x,c.y-bore),np.arctan2(c.x,c.y-bore)
    c.cut(rod(p,(0,bore,z0-.004),(0,bore,z0+.010),.0050),material="soot")
    for at in (z0+.0065,z0+.0620,z1-.0165):
        c.cut(np.maximum(np.abs(c.z-at)-.0007,r-.0012-out))
    c.cut(np.maximum(np.maximum(r-.0045-out,np.abs((spin*10/2/pi)%1-.5)*r*.62-.0022),np.abs(c.z-z1+.0080)-.0055))
    c.cut(np.maximum(np.maximum(r-.0016-out,np.abs((spin*6/2/pi)%1-.5)*r-.0034),np.abs(c.z-z0-.0030)-.0045))


def hk416(c):
    """HK416 with the 10.4 in barrel: quad rail, holographic sight, laser box,
    lamp and suppressor. The stock is one notch out, for armour."""
    p,ax = c.p,np.abs(c.x)
    suppressor(c,-.5620,-.4020,.0190)
    c.add(rod(p,(0,BORE,-.4120),(0,BORE,-.1900),.0100),"steel")
    # Fore-end: a square tube with a rail on each face.
    square = np.maximum(np.maximum(ax-.0178,np.abs(c.y-BORE)-.0215),(ax+np.abs(c.y-BORE))*.7071-.0232)
    c.add(np.maximum(square,np.abs(c.z+.2980)-.1100)-.0004,"receiver")
    if not c.plain:
        c.cut(np.maximum(np.maximum(square+.0034,.0118-np.hypot(c.x,c.y-BORE)),np.abs(c.z+.3000)-.1130),material="soot")
        for n,at in enumerate(np.arange(-.3880,-.2050,.0240)):
            for s in (-1,1):
                c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.z-at)-.0070,0),(ax-.0135)*.7071-(s*(c.y-BORE)-.0135)*.7071)-.0036,.0170-(ax+s*(c.y-BORE))*.7071),material="soot")
    rail(c,.0885,-.4070,-.0060,"receiver")
    rail(c,-.0305,-.4060,-.2000,"receiver",turn=turned("z",180))
    for s in (-1,1):
        # Rail covers where the hand lies.
        c.add(slab(p,(s*.0205,BORE,-.2560),(.0055,.0125,.0510),.0030),"panel")
        c.add(np.maximum(np.maximum(ax-.0240,band(c.y,BORE,.0104)),np.maximum(np.abs(c.z+.3560)-.0480,-s*c.x)),"receiver")
    c.add(slab(p,(0,.0288,-.2560),(.0125,.0055,.0510),.0030),"panel")
    if not c.plain:
        rib = np.abs(((c.z+.2560)/.0085+.5)%1-.5)*.0085
        c.cut(np.maximum(np.maximum(rib-.0011,np.abs(c.z+.2560)-.0470),np.maximum(.0247-ax,band(c.y,BORE,.0100))))
        tooth = np.abs(((c.z+.4060)/.010+.5)%1-.5)*.010
        c.cut(np.maximum(np.maximum(tooth-.0026,.0212-ax),np.maximum(np.abs(c.z+.3560)-.0480,band(c.y,BORE,.02))))
    # Upper and lower receivers.
    c.add(plate(p,mm((-190,38),(-190,78),(-184,82),(-6,82),(-2,78),(-2,46),(-10,40)),.0165,.0030),"receiver",.001)
    lower = mm((-181,42),(-3,42),(0,52),(6,50),(6,34),(-6,22),(-22,10),(-104,9),(-108,-22),(-178,-20),(-181,10))
    c.add(plate(p,lower,.0135,.0025),"receiver",.001)
    c.add(plate(p,mm((-183,24),(-183,-24),(-104,-25),(-104,20)),.0152,.0030),"receiver",.002)
    pistol_grip(c,mm((-51,10),(-15,12),(-6,-4),(12.5,-84),(9,-94),(-33,-98),(-38,-92),(-30,-56),(-36,-26),(-48,-12)),.0148,"grip")
    trigger(c,-.0830,-.0030,guard="receiver",low=.0235,length=.056,back=.62)
    well(c,*HK_WELL)
    # Buffer tube, castle nut and the stock.
    c.add(rod(p,(0,BORE,-.0040),(0,BORE,.1700),.0148),"receiver")
    c.add(rod(p,(0,BORE,-.0010),(0,BORE,.0090),.0186),"black")
    stock = mm((72,76),(214,80),(222,78),(222,-38),(214,-46),(196,-44),(172,-10),(140,12),(100,24),(76,34))
    c.add(plate(p,stock,.0165,.0060),"polymer")
    c.add(np.maximum(ellipsoid(p,(0,.0560,.1500),(.0265,.0270,.0900)),np.abs(c.z-.1440)-.0720),"polymer",.006)
    c.add(slab(p,(0,.0190,.2230),(.0180,.0590,.0070),.0055),"rubber",.001)
    holographic(c)
    laser_box(c)
    # Lamp on the right of the fore-end, ahead of the hand.
    c.add(rod(p,(.0360,.0620,-.3300),(.0360,.0620,-.4080),.0118),"black")
    c.add(rod(p,(.0360,.0620,-.4000),(.0360,.0620,-.4280),.0128,.0155),"black",.001)
    c.add(slab(p,(.0280,.0600,-.3560),(.0070,.0090,.0170),.0025),"black",.001)
    # Sights folded down, before and behind.
    for z in (-.3920,-.0240):
        c.add(slab(p,(0,.0930,z),(.0135,.0055,.0130),.0020),"black")
    # The bolt's assist and the hump that throws cases clear.
    c.add(rod(p,(.0130,.0560,-.0400),(.0235,.0600,-.0290),.0082),"black")
    c.add(np.maximum(plate(p,mm((-93,48),(-93,72),(-76,68),(-76,50)),.0230,.0030),-c.x),"receiver",.002)
    c.add(slab(p,(0,.0755,.0040),(.0230,.0042,.0070),.0018),"black")
    if c.plain:
        return
    c.cut(rod(p,(.0360,.0620,-.4320),(.0360,.0620,-.4230),.0128),material="lens")
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1240)-.0290,np.abs(c.y-.0590)-.0085),.0142-c.x)-.0004,material="steel")
    c.add(slab(p,(.0172,.0480,-.1240),(.0012,.0030,.0290),.0010),"black")
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0410)-.0006,.0120-ax),np.abs(c.z+.0930)-.0880))
    for z,y,r in ((-.0165,.0300,.0042),(-.1720,.0330,.0042),(-.0560,.0230,.0036),(-.0860,.0210,.0036),(-.1080,.0150,.0030)):
        pin(c,z,y,r,.0135,"black")
    c.add(slab(p,(0,.0240,-.0400),(.0165,.0026,.0095),.0014,turned("x",10)),"black")
    c.add(slab(p,(.0150,.0100,-.1000),(.0030,.0055,.0050),.0014),"black")
    c.add(plate(p,mm((-104,28),(-96,30),(-94,12),(-106,8)),.0024,.0010,-.0150),"black")
    for z in (.1000,.1200,.1400):
        c.cut(slab(p,(0,.0360,z),(.03,.0040,.0060),.0020))
    c.cut(np.maximum(plate(p,mm((168,2),(200,-26),(206,-20),(206,18),(196,26),(178,22)),.05,.003),.0085-ax)-.0004)
    c.add(rod(p,(0,.0160,.0900),(0,.0240,.0900),.0080),"black")
    # Sling: from the plate behind the receiver to the fore-end, on the left.
    c.add(strap(p,curve(arms.SLINGS["USteam Rifle"],12),.0240,.0024,(-1,0,0)),"sling")
    c.add(frame(p,(-.0215,.0500,.0030),(.0030,.0130,.0050),.0020),"steel")


def hk416_magazine(c):
    """Thirty rounds of 5.56 x 45 mm, ribbed below the well."""
    front,back = ((-175,28),(-177,-24),(-181,-60),(-190,-96),(-203,-132)),((-112,28),(-113,-24),(-117,-58),(-125,-92),(-139,-138))
    arms.curved_magazine(c,front,back,(.0127,.0447,.0048,"brass"),.0112,42)
    ax = np.abs(c.x)
    c.add(np.maximum(plate(c.p,mm((-207,-128),(-206,-141),(-140,-147),(-136,-134)),.0128,.0020),-c.y-.2),"magazine")
    if c.plain:
        return
    down = np.maximum(.060-c.down,c.down-c.reach+.022)
    for a in (-.0165,.0,.0165):
        c.cut(np.maximum(np.maximum(np.abs(c.across-a)-.0030,down),.0102-ax))
    c.cut(np.maximum(np.maximum(np.abs(((c.down/.0125)%1)-.5)*.0125-.0010,np.maximum(down,.0106-ax)),.0225-np.abs(c.across)))
    c.cut(slab(c.p,(-.0112,.0060,-.1330),(.0020,.0030,.0055),.0008))


HK_LOOKS = {**arms.WEAPON_LOOKS,
    "receiver":Look("242528",.44,.30,.55,.05,.03,"85837d"), "can":Look("202124",.56,.20,.45,.06,.03,"77756f"),
    "black":Look("1b1c1e",.46,.15,.45,.06,.03,"74726e"), "steel":Look("2e2f32",.38,.75,.5,.05,.03,"96948f"),
    "polymer":Look("6d5d43",.60,0,.40,.09,.05), "grip":Look("252526",.66,0,.30,.08,.05), "magazine":Look("302f2b",.54,0,.35,.09,.04),
    "panel":Look("6a5a41",.62,0,.35,.09,.05), "sight":Look("1c1d1f",.48,0,.5,.05,.03,"74726e"), "laser":Look("75643f",.54,0,.45,.07,.04,"a19678"),
    "lens":Look("241830",.05,0,0,.01,0), "sling":Look("7a6a4b",.90,0,.2,.10,.10), "rubber":Look("1a1a1a",.85,0,.1,.10),
}


# ------------------------------------------------------------ the four teams

# Coat rows of a shirt worn close and tucked in. Under the belt it runs inside
# the trouser legs, where it is only the seat and the fly between them.
CLOSE = ((.842,0,.006,.118,.070,2.3),(.875,0,.006,.146,.090,2.3),(.92,0,.006,.167,.107,2.3),(.952,0,.005,.180,.122,2.3),(.98,0,.005,.183,.126,2.3),(1.05,0,.002,.168,.119,2.3),(1.09,0,.001,.163,.117,2.3),
         (1.15,0,.001,.168,.121,2.3),(1.24,0,.001,.177,.127,2.3),(1.33,0,.001,.183,.127,2.3),(1.385,0,.002,.181,.115,2.2),(1.415,0,.003,.171,.103,2.1),
         (1.438,0,.004,.149,.091,2),(1.454,0,.003,.117,.081,2),(1.468,0,.001,.089,.075,2),(1.480,0,-.002,.074,.070,2),(1.496,0,-.006,.069,.068,2))


# A sleeve set in on the shoulder instead of standing on it.
SET = ((.838,.223,0,.040,.043),(.856,.223,0,.042,.045),(.885,.223,0,.052,.055),(.93,.223,0,.053,.056),
       (1.0,.223,.002,.054,.058),(1.107,.222,.004,.053,.060),(1.237,.219,.001,.054,.062),
       (1.336,.2075,.001,.0525,.0625),(1.388,.192,.001,.0500,.0625),(1.422,.181,.001,.0520,.0620),(1.439,.174,.001,.0560,.0620))
# Trousers that end over a low boot.
OPEN = ((.122,.098,-.002,.060,.078),(.150,.098,.001,.062,.078),(.200,.098,.006,.066,.080),(.262,.098,.008,.071,.085),(.38,.098,.012,.076,.089),
        (.52,.098,0,.079,.092),(.7,.098,.003,.089,.101),(.83,.098,.004,.097,.110),(.92,.092,.002,.086,.108),(.985,.086,.0,.074,.098))


def outfit(tag,men,spec,boots=low_boots,digger=spade):
    """Clothes, heads, boots and gloves on the infantry's own lasts, and the
    tools the army digs with."""
    return suit(tag,spec)+heads(tag,men,CROP,1800,280)+[
        Piece(tag+" Boot",boots,(-.075,-.004,-.205),(.075,.242,.095),.0014,1150,190,1.15,.006),
        Piece(tag+" Glove",gloves,(-.075,.705,-.080),(.055,.90,.060),.0008,2600,260,1.5,.0030,unbend=open_hand,version=2),
    ]+[p for p in common(tag,digger) if p.name.split(" ",1)[1] in ("Spade","Mallet")]


def equipment(tag):
    """What a team wears over its clothes, from the helmet to the charge."""
    return [
        Piece(tag+" Helmet",bare_helmet,*box(.126,1.585,1.780,-.185,.150),.0012,2300,360,1.35,.0075),
        Piece(tag+" Beacon",crown_beacon,(-.044,1.738,-.072),(.044,1.793,.036),.001,420,76,1.2,.005),
        Piece(tag+" Headset",rail_headset,*box(.146,1.525,1.700,-.165,.112),.0011,1500,230,1.3,.005),
        Piece(tag+" Chin strap",chin_strap,*box(.105,1.483,1.67,-.142,.06),.0010,420,90,1.3,.0035,version=2),
        Piece(tag+" Glasses",eyewear(),*box(.085,1.585,1.640,-.155,.012),.0008,480,170,1.6,.004),
        Piece(tag+" Goggles",panoramic,*box(.122,1.585,1.715,-.268,-.142),.0010,2200,320,1.4,.005,version=2),
        Piece(tag+" Twin goggles",binocular,*box(.080,1.585,1.715,-.278,-.142),.0010,1500,240,1.4,.005),
        Piece(tag+" Vest",slim_carrier,*box(.215,1.090,1.490,-.185,.180),.0016,2300,390,1.05,.011),
        Piece(tag+" Mag pouch",cn_mag,(-.048,-.085,-.042),(.048,.122,.036),.0011,300,48,1.05,.006),
        Piece(tag+" Admin pouch",admin_pouch,(-.078,-.050,-.042),(.078,.056,.018),.0010,420,60,1.05,.006),
        Piece(tag+" Side pouch",utility_pouch((.0480,.0620,.0250),flap=.046),(-.062,-.084,-.052),(.062,.080,.036),.0011,280,44,1.,.012),
        Piece(tag+" Radio",radio,(-.05,-.085,-.036),(.05,.285,.070),.0012,420,60,1.,.005),
        Piece(tag+" Belt",war_belt,*box(.215,.950,1.020,-.170,.160),.0016,560,110,1.,.006),
        Piece(tag+" Pistol pouch",pistol_mags,(-.054,-.058,-.026),(.054,.066,.026),.0010,240,40,1.,.005),
        Piece(tag+" Kit pouch",utility_pouch((.0420,.0500,.0230),flap=.040),(-.056,-.070,-.050),(.056,.066,.034),.0011,260,42,1.,.012),
        Piece(tag+" Aid pouch",utility_pouch((.0740,.0420,.0250),1,flap=.036),(-.088,-.062,-.052),(.088,.058,.036),.0012,280,44,1.,.012),
        Piece(tag+" Holster",thigh_holster,(.150,.735,-.105),(.262,.998,.095),.0010,900,140,1.15,.005),
        Piece(tag+" Knee pad",knee_pad,(-.070,-.106,-.112),(.070,.090,-.012),.0011,240,40,1.,.005,crop=((0,0,-.026),(0,0,1)),looks={"gear":Look("8d7a57",.90,grain=.10,dust=.16)}),
        Piece(tag+" Pack",charge_pack,*box(.215,1.045,1.515,-.180,.290),.0017,4800,900,.95,.009,version=4),
    ]


def us():
    tag = "USteam"
    spec = dict(seed=71,leg=("multicam",),sleeve=("multicam",),coat="9c8a66",pile="8d7c59",stretch="80704f",rig="4c4230",strapped="R",
                trousers=assault_trousers,sleeves=combat_sleeve,coats=combat_shirt,crease=.44,
                cut=dict(coat=CLOSE,sleeve=SET,leg=OPEN,length=(1.04,1.07,1.05),girth=(1.03,1.04,1.03),bend=(12,14,18),loose=True))
    men = {"Head":dict(style="gaiter",cloth="5a4932",skin="b98a6c",hair="4a3626",iris="4c5a62"),
           "Head B":dict(style="hood",cloth="33302b",skin="a57a57",hair="1d1714",iris="33231a",nose=1.08,cheeks=1.03,jaw=1.03),
           "Head C":dict(style="gaiter",cloth="51503f",skin="b98a6c",hair="6b4d31",iris="5a4a35",nose=1.02,cheeks=.98),
           "Head D":dict(style="hood",cloth="5a4c36",skin="8a6047",hair="15100d",iris="2c1b12",nose=1.12,jaw=1.02)}
    looks = {**HK_LOOKS,**COMMON_LOOKS(),**US_LOOKS(),
        "cloth":Look(prints("multicam"),.93), "cover":Look("a18c66",.60,wear=.5,dust=.10), "shell":Look("a18c66",.60,wear=.45,dust=.10,grain=.06,bare="6d6656",kind=1),
        "gear":Look("65533a",.88,grain=.12,dust=.10), "web":Look("75624a",.88,grain=.14,dust=.10), "trim":Look("57472f",.90,grain=.10), "mesh":Look("4b3f2d",.95,grain=.10,dust=.08),
        "pile":Look("7c6a4b",.98,grain=.16,wear=.1), "strap":Look("4d4430",.86,dust=.06), "satchel":Look("3b3b2e",.80,grain=.12,wear=.45,dust=.10), "cord":Look("b08a45",.62,grain=.05,dust=.06),
        "hardware":Look("232426",.46,.15,.5,.06,.03,"77756f"), "cups":Look("55452f",.60,wear=.35,dust=.08), "nods":Look("1e1f20",.52,wear=.45,dust=.05,bare="6f6d67",kind=1), "optic":Look("26403f",.10,wear=0,dust=.01,grain=0),
        "black":Look("1b1c1d",.46,dust=.06), "foam":Look("151516",1.,dust=0), "grip":Look("222223",.70,grain=.10,dust=.06), "polymer":Look("8d7a57",.58,wear=.4,dust=.10),
        "suede":Look("54493a",.92,grain=.10,dust=.16), "canvas":Look("3b352d",.93,grain=.10,dust=.12), "sole":Look("26231f",.85,dust=.30), "lace":Look("2f2b26",.9), "sock":Look("3d3a33",.98,grain=.14),
        "stick":Look("a7b25a",.35,grain=.02,dust=.02),
        "glove":Look("3b3730",.88,grain=.12,wear=.4,dust=.10), "palm":Look("2c2925",.80,grain=.08,dust=.10), "guard":Look("1f1f1f",.62)}
    return outfit(tag,men,spec)+rolled_sleeves(tag,spec,"ab7d59")+equipment(tag)+[
        Piece(tag+" Rifle",hk416,(-.044,-.110,-.572),(.056,.170,.240),.0009,3300,450,1.55,.004,looks=HK_LOOKS,trim=muzzle(HK416.muzzle,.0190)),
        Piece(tag+" Rifle magazine",hk416_magazine,(-.020,-.156,-.216),(.020,.050,-.104),.0008,420,40,1.5,.004,looks=HK_LOOKS),
    ],looks


# A hologram has no fixed eye relief. Use the M7 cheek position on the shared rifle hold,
# keeping the actual glass at z = -110.8 mm.
HK416 = Weapon(arms.Feed((0,-.0700,-.1480),8,(-.0124,-.0710,-.1470),(1,0,0),(0,.42,-.91),(0,.0360,-.1440),(-.0230,.0755,.0040)),
               eye=(0,.1275,.0380), sight=Sight((.0178,.0148),.0430,mark=HOLOGRAM,at=-.1488), muzzle=(0,BORE,-.5620))


class Raid(Wear):
    """What all four teams share. Clothes are dealt by the man, not by the day,
    and nobody has a bag at his side: the man with the charge has it on his back."""
    faces = 12
    strapped = True          # The charge brings straps of its own.
    fourth = False           # Whether the fourth man has another weapon, in a file of his own.


class SEAL(Raid):
    # Of the four, one or two have rolled up their sleeves. Their faces are as fair as these arms.
    sleeves = {"":(1,3,5,7,8,9,10,11)," B":(0,2,4,6)}

    def pouch(self,x):
        return (x,1.1720,-.1770+.60*x*x),turned("y",-x*68)

    def head(self):
        for k,name in enumerate(("Head","Head B","Head C","Head D")):
            self.d.skull(name,range(k,12,4))

    def helmet(self):
        hang = self.d.hang
        hang("Head","Helmet")
        # No two of the four have the same head: ear cups or none, glasses or
        # none, four tubes or two, a beacon on the crown or a bare one.
        self.d.face("Headset",(0,1,2,4,5,6,8,9,10))
        hang("Head","Chin strap",snug=True)
        self.d.face("Glasses",(2,5,7,8,11))
        self.d.face("Beacon",(0,3,5,6,9,11))
        self.d.flips("Goggles",HINGE,RAISED,(0,1,2,3,4,5,7,9,11))
        self.d.flips("Twin goggles",HINGE,RAISED,(6,8,10))

    def vest(self):
        hang = self.d.hang
        hang("Chest","Vest")
        for x in (-.0780,0,.0780):
            hang("Chest","Mag pouch",*self.pouch(x))
        hang("Chest","Admin pouch",(.0260,1.3320,-.1620),turned("x",7))
        hang("Chest","Side pouch",(.1500,1.1640,-.1380),turned("y",-52))
        hang("Chest","Radio",(-.1830,1.1880,-.0260),turned("y",83),scale=.95)

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        hang("Hips","Pistol pouch",(-.1480,.9790,-.1180),turned("y",50))
        hang("Hips","Kit pouch",(-.2200,.9660,.0140),turned("y",94))
        hang("Hips","Aid pouch",(0,.9760,.1700),turned("y",180))

    def knees(self):
        self.d.hang("LegR","Holster")
        for side in "LR":
            self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        self.d.hang("Chest","Pack")

    def weapon(self):
        self.d.arm("Rifle",*self.pouch(-.0780),HK416)

    @staticmethod
    def outline(part):
        """The carbine in a few blocks, for the overview."""
        part.pipe((0,BORE,-.400),(0,BORE,-.562),.0190,"glove",n=6)
        for y0,y1,z0,z1,half in ((.028,.090,-.410,.010,.0200),(-.046,.080,.075,.229,.0170),(-.140,.020,-.200,-.112,.0115),(.090,.152,-.158,-.105,.0260)):
            part.block((0,(y0+y1)/2,(z0+z1)/2),(half*2,y1-y0,z1-z0),"weapon")


WEAR = {"us":SEAL}
# The other teams have a file of their own.
for _army,_team in (("russia","Spetsnaz"),("china","SeaDragon"),("rebels","Raider")):
    if find_spec("specials_"+_army):
        _own = import_module("specials_"+_army)
        globals()[_army],WEAR[_army] = getattr(_own,_army),getattr(_own,_team)
