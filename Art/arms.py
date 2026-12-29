"""The small arms on the national roster, each at its real size.

Every weapon is a sculpt in the space of the Prop bone: metres, muzzle to -Z.
The fist closes on the pistol grip at SEAT, whatever the gun, and the muzzle
falls where its real length puts it. Side outlines were measured from level
photographs with the published length as the scale.
"""
from collections import namedtuple
from math import cos, pi, radians, sin

import bmesh
import numpy as np

from sights import BARS, CIRCLE, CROSS, POSTS, Sight
from soldier import Look, Piece, beyond, capsule, ellipsoid, join, noise, path, plate, polygon, positions, put, rod, slab, turned

# Middle of the closed fist, from the Prop joint (rig.GRIP in game axes).
SEAT = -.031,-.018
BORE = .058


def shift(p,x=0,y=0,z=0):
    return p-np.array((x,y,z),float)


def muzzle(tip,r,back=.030):
    """The game fires from the middle of the muzzle face. Square it off to the
    exact length after thinning, whatever corners are left. A thin barrel is
    pinched shut in the distance version: cut it back and draw it out again."""
    _,bore,z = tip
    def trim(obj):
        p = positions(obj)
        front = lambda p:(p[:,2]<z+.002)&(np.hypot(p[:,0],p[:,1]-bore)<r+.002)
        if front(p).sum()<6:
            mesh = bmesh.new()
            mesh.from_mesh(obj.data)
            bmesh.ops.bisect_plane(mesh,geom=[*mesh.verts,*mesh.edges,*mesh.faces],plane_co=(0,-z-back,0),plane_no=(0,1,0),clear_outer=True)
            rim = [e for e in mesh.edges if e.is_boundary]
            end = [mesh.verts.new((r*sin(a*pi/3),-z,bore+r*cos(a*pi/3))) for a in range(6)]
            loop = [mesh.edges.new((end[a-1],end[a])) for a in range(6)]
            bmesh.ops.bridge_loops(mesh,edges=rim+loop)
            mesh.faces.new(end)
            bmesh.ops.triangulate(mesh,faces=[f for f in mesh.faces if len(f.verts)>3])
            bmesh.ops.recalc_face_normals(mesh,faces=mesh.faces)
            mesh.to_mesh(obj.data)
            mesh.free()
            p = positions(obj)
        at = front(p)
        p[at,2] = z
        p[at,:2] += np.array((0,bore))-(p[at,:2].min(0)+p[at,:2].max(0))/2
        put(obj,p)
    return trim


def ring(p,at,r,thick,half):
    """A band round the bore line."""
    q = p-np.asarray(at,float)
    out = np.hypot(q[:,0],q[:,1])
    return np.maximum(np.abs(out-r)-thick,np.abs(q[:,2])-half)


def rail(c,y,z0,z1,material,half=.0106,x=0,turn=None):
    """Picatinny rail: 5.2 mm slots every 10 mm across a dovetail."""
    p = shift(c.p,x)
    if turn is not None:
        p = p@turn
    section = np.maximum(np.abs(p[:,0])-half+np.maximum(0,(y-.0032)-p[:,1])*.75,np.abs(p[:,1]-y+.0045)-.0045)
    d = np.maximum(section,np.maximum(z0-p[:,2],p[:,2]-z1))
    if not c.plain:
        tooth = np.abs(((p[:,2]-z0)/.010+.5)%1-.5)*.010
        d = np.maximum(d,-np.maximum(tooth-.0026,y-.0030-p[:,1]))
    return c.add(d,material,.0006)


def slots(c,y,z0,z1,x,length=.032,gap=.040,half=.0035,slant=0,deep=.006):
    """A row of attachment slots cut through both sides of a fore-end."""
    if c.plain:
        return c
    n = max(1,round((z1-z0)/gap))
    k = np.clip(np.floor((c.z-z0)/gap),0,n-1)
    u = c.z-z0-(k+.5)*gap-slant*(c.y-y)
    d = np.hypot(np.maximum(np.abs(u)-length/2+half,0),c.y-y)-half
    return c.cut(np.maximum(d,x-deep-np.abs(c.x)))


def pin(c,z,y,r,x,material="steel",proud=.0009):
    return c.add(rod(c.p,(-x-proud,y,z),(x+proud,y,z),r,edge=.0004),material)


def trigger(c,z,y,material="steel",guard=None,low=.030,length=.060,back=.40):
    c.add(path(c.p,((0,y,z),(0,y-.010,z-.003),(0,y-.021,z-.0075)),(.0036,.0032,.0026)),"steel")
    if guard:
        g = path(c.p*np.array((.62,1,1)),((0,y+.002,z-length*.55),(0,y-low*.8,z-length*.50),(0,y-low,z-length*.32),(0,y-low,z+length*.22),(0,y-low*.80,z+length*back)),[.0026]*5,.002)
        c.add(g,guard)
    return c


def pistol_grip(c,outline,half,material,panel=True):
    d = plate(c.p,outline,half,.0065)
    if not c.plain and panel:
        d = d-.00022*noise(c.p,640,6,1)
    return c.add(d,material)


def cartridge(c,x,y,tip,bullet,case,r,material="brass"):
    """One round lying along the bore, its bullet forward from `tip`."""
    long = bullet+case
    far = beyond(c.p,np.array((x-r,y-r,tip)),np.array((x+r,y+r,tip+long)))
    if far is not None:
        return c.add(far,material)
    back = c.z-tip
    girth = np.interp(back,(0,bullet*.22,bullet*.55,bullet,bullet+.005,bullet+.010,long-.0036,long-.0032,long-.0018,long-.0014),
                      (.0006,r*.36,r*.58,r*.64,r*.67,r*.94,r,r*.84,r*.84,r))
    d = np.maximum((np.hypot(c.x-x,c.y-y)-girth)*.85,np.abs(back-long/2)-long/2)
    c.add(np.maximum(d,back-bullet),"copper")
    return c.add(np.maximum(d,bullet-back),material)


def lips(c,front,back,top,load,open_=.0074):
    """The mouth of a box magazine: a trough between two lips, open in front,
    with the next round lying in it. `load` is the round's bullet, case and
    radius, and what the case is made of."""
    bullet,case,r,material = load
    y,tip = top-.0040,front+max(.0005,(back-front-bullet-case)*.6)
    if c.plain:
        return c.add(rod(c.p,(.0015,y,tip+bullet*.5),(.0015,y,tip+bullet+case),r),material)
    trough = np.maximum(np.abs(c.x)-open_,np.maximum(top-.0100-c.y,np.maximum(front-.002-c.z,c.z-back+.0035)))
    c.cut(trough,.0008,"soot")
    return cartridge(c,.0015,y,tip,bullet,case,r,material)


def well(c,front,back,low,top,half,room=.0040):
    """The mouth a magazine goes into, dark inside. It fits closely at its lower
    edge and leaves room for the lugs above that."""
    box = lambda a,b,y0,y1:np.maximum(np.maximum(np.abs(c.z-(a+b)/2)-(b-a)/2,np.abs(c.x)-half),np.abs(c.y-(y0+y1)/2)-(y1-y0)/2)
    return c.cut(np.minimum(box(front,back,low-.030,low+.0045),box(front-room,back+room,low+.0035,top)),material="soot")


def rounds(c,line,pitch,tip,bullet,case,r):
    """A belt of linked rounds. They lie along the bore, bullets forward from
    `tip`, and hang on a line drawn across it from the feed tray down."""
    from kit import strap
    q = np.asarray(line,float)
    long = bullet+case
    flat = lambda back,width,thick:strap(c.p,[(x,y,tip+back) for x,y in q],width,thick,[(y0-y1,x1-x0,0) for (x0,y0),(x1,y1) in zip(q,q[1:])])
    if c.plain:
        return c.add(flat(long*.54,long*.92,r*1.75),"brass")
    run = np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]
    along = np.arange(0,run[-1],pitch)
    back = c.z-tip
    c.add(flat(bullet+case*.46,.0120,r*.55),"link")
    for x,y in zip(np.interp(along,run,q[:,0]),np.interp(along,run,q[:,1])):
        cartridge(c,x,y,tip,bullet,case,r)
        c.add(np.maximum(np.abs(np.hypot(c.x-x,c.y-y)-r-.0004)-.0006,np.abs(back-bullet-case*.46)-.0062),"link")
    return c


# --------------------------------------------------------------- M7 / M250

def _spear(px,py,push=0):
    # The reference photograph is within a hair of 1 mm to the pixel.
    return -.700+(px-14)*.00099+push,BORE+(121-py)*.00099


M7_WELL = -.1986,-.1154,-.0270,.0420,.0133,0.


def m7_optic(c,z=-.0900,y=.1050):
    """M157 fire control: a 1-8x sight in one housing with its rangefinder."""
    b = y+.0360
    p = c.p
    tube = np.minimum(rod(p,(0,b,z-.118),(0,b,z+.108),.0172),rod(p,(0,b,z-.152),(0,b,z-.098),.0212,.0212))
    tube = join(tube,rod(p,(0,b,z+.070),(0,b,z+.128),.0205,.0216),.004)
    c.add(tube,"sight")
    c.add(slab(p,(0,b+.001,z-.022),(.0250,.0255,.0440),.0070),"sight",.003)
    c.add(slab(p,(0,b+.0215,z-.080),(.0225,.0140,.0290),.0050),"sight",.003)
    c.add(rod(p,(0,b+.018,z-.014),(0,b+.0465,z-.014),.0168),"sight")
    c.add(rod(p,(-.018,b,z-.014),(-.0385,b,z-.014),.0150),"sight")
    c.add(slab(p,(.0275,b+.004,z-.062),(.0095,.0150,.0330),.0045),"sight",.002)
    c.add(slab(p,(0,(y+b)/2-.004,z-.004),(.0130,.0160,.0480),.0030),"sight",.004)
    c.add(slab(p,(0,y+.0050,z-.004),(.0175,.0070,.0520),.0020),"sight")
    if c.plain:
        return c
    for at,r in ((z-.150,.0186),(z+.1275,.0170)):
        c.cut(rod(p,(0,b,at-.008),(0,b,at+.008),r),material="lens")
    for lens in ((-.0085,-.108),(.0095,-.108)):
        c.cut(rod(p,(lens[0],b+.0225,z+lens[1]-.006),(lens[0],b+.0225,z+lens[1]+.004),.0068),material="lens")
    a = np.arctan2(c.x,c.z-z+.014)
    c.cut(np.maximum(np.maximum(np.abs(np.hypot(c.x,c.z-z+.014)-.0172)-.0009,np.abs((a*7)%1-.5)*.5-.12),b+.030-c.y))
    knurl = np.arctan2(c.x,c.y-b)
    c.cut(np.maximum(np.maximum(np.abs(np.hypot(c.x,c.y-b)-.0228)-.0020,np.abs((knurl*5)%1-.5)*.2-.05),np.abs(c.z-z-.096)-.010))
    for s in (z-.036,z+.026):
        c.add(rod(p,(-.0225,y+.006,s),(.0225,y+.006,s),.0052),"steel")
    c.add(slab(p,(.0375,b+.004,z-.050),(.0012,.0052,.0110),.0008),"black")
    return c


# The sling along the left side of each army's rifle, from its rear swivel to the front one.
SLINGS = {
    "CNteam Rifle":((-.021,.041,.208),(-.027,.033,.147),(-.028,.024,.024),(-.027,.026,-.107),(-.022,.051,-.219)),
    "FTteam Rifle":((-.020,.064,-.405),(-.026,.067,-.353),(-.025,.058,-.265),
             (-.021,.047,-.178),(-.020,.041,-.080),(-.019,.049,-.023)),
    "RUteam Rifle":((-.0190,.0470,.0080),(-.0212,.0390,-.0520),(-.0240,.0210,-.1350),(-.0290,.0280,-.2100),(-.0262,.0500,-.2780)),
    "USteam Rifle":((-.0230,.0480,.0040),(-.0235,.0420,-.0620),(-.0290,.0360,-.1300),(-.0265,.0400,-.2300),(-.0255,.0470,-.3240)),
    "US Rifle":[(-.0275,_spear(0,118)[1],_spear(772,0)[0]),(-.030,.030,-.052),(-.031,.014,-.142),(-.031,.018,-.242),(-.0285,.046,-.342)],
    "RU Rifle":[(-.0225,.056,.030),(-.0275,.040,-.040),(-.0290,.028,-.140),(-.0290,.022,-.250),(-.0255,.031,-.370),(-.0100,.036,-.466)],
    "CN Rifle":[(-.0215,.048,.026),(-.0275,.022,-.030),(-.0290,.004,-.130),(-.0290,.008,-.240),(-.0270,.026,-.350),(-.0090,.036,-.4480)],
    "FT Rifle":[(-.0215,.050,.120),(-.0230,.032,.060),(-.0245,.016,.000),(-.0255,.018,-.070),(-.0262,.026,-.150),(-.0268,.028,-.240),(-.0262,.030,-.330),(-.0225,.036,-.400),(-.0095,.044,-.476)]}
# A spot, height and length, where that webbing shows on the finished rifle.
SLING_SHOWS = {"US Rifle":(.0243,-.016), "RU Rifle":(.0400,-.370), "CN Rifle":(.0190,-.045), "FT Rifle":(.0473,.111)}


def m7(c,optic=True):
    """M7 rifle: SIG MCX-SPEAR, 6.8 x 51 mm, 13 in barrel with its suppressor.
    The stock sits two notches in, for armour."""
    P,p = _spear,c.p
    ax = np.abs(c.x)
    # Suppressor, its collar and the barrel.
    z0,z1 = P(14,0)[0],P(145,0)[0]
    c.add(rod(p,(0,BORE,z0),(0,BORE,z1),.0213,edge=.0015),"can")
    c.add(rod(p,(0,BORE,z1-.001),(0,BORE,P(197,0)[0]),.0205,.0165),"black")
    c.add(rod(p,(0,BORE,P(190,0)[0]),(0,BORE,P(505,0)[0]),.0088),"steel")
    if not c.plain:
        c.cut(rod(p,(0,BORE,z0-.004),(0,BORE,z0+.012),.0058),material="soot")
        spin = np.arctan2(c.x,c.y-BORE)
        c.cut(np.maximum(np.maximum(.0185-np.hypot(c.x,c.y-BORE),np.abs((spin*12/2/pi)%1-.5)*.105-.030),np.abs(c.z-P(170,0)[0])-.0165))
        c.cut(np.maximum(np.abs(c.z-P(140,0)[0])-.0008,.0200-np.hypot(c.x,c.y-BORE)))
    # Handguard.
    guard = [P(213,83),P(493,83),P(493,143),P(463,152),P(434,151),P(356,144),P(213,144)]
    d = plate(p,guard,.0236,.0035)
    hug = np.maximum(d,(ax+np.abs(c.y-P(0,114)[1])*.62)-.0375)
    c.add(hug,"receiver")
    if not c.plain:
        inner = plate(p,[(a+(.002 if a<-.3 else -.002),b+(-.0036 if b>.09 else .0036)) for a,b in guard],.0202,.003)
        hollow = np.maximum(np.maximum(inner,(ax+np.abs(c.y-P(0,114)[1])*.62)-.0340),P(222,0)[0]-c.z)
        c.cut(np.maximum(hollow,-(np.hypot(c.x,c.y-BORE)-.0090)),material="soot")
        c.add(rod(p,(0,BORE+.0215,P(212,0)[0]),(0,BORE+.0215,P(490,0)[0]),.0062),"steel")
        # Three short rows at the muzzle, one long M-LOK row, then vents that
        # lean with the gas block.
        for row in (85,94,103):
            slots(c,P(0,row)[1],P(228,0)[0],P(338,0)[0],.0236,.0250,.0360,.0020)
        slots(c,P(0,120)[1],P(204,0)[0],P(450,0)[0],.0236,.0325,.0410)
        for first,last,step,row,tall,lean in ((300,420,21,135.5,.0044,.9),(376,474,20,104,.0080,.75)):
            for px in range(first,last,step):
                q = c.z-P(px,0)[0]+(c.y-P(0,row)[1])*lean
                c.cut(np.hypot(np.maximum(np.abs(q)-.0042,0),np.maximum(np.abs(c.y-P(0,row)[1])-tall+.0016,0))-.0016+np.maximum(0,.0165-ax)*9)
    # Upper and lower receivers.
    upper = [P(486,83),P(742,83),P(757,98),P(757,150),P(700,153),P(560,153),P(500,152),P(486,140)]
    c.add(plate(p,upper,.0190,.0030),"receiver",.001)
    lower = [P(505,150),P(745,148),P(752,160),P(728,170),P(668,178),P(655,186),P(610,186),P(603,209),P(518,207),P(514,190)]
    c.add(plate(p,lower,.0172,.0030),"receiver",.001)
    rail(c,P(0,75.5)[1],P(215,0)[0],P(724,0)[0],"receiver")
    # Grip, trigger, controls.
    pistol_grip(c,[P(668,176),P(706,168),P(716,184),P(734,264),P(731,274),P(686,279),P(681,272),P(690,236),P(684,206),P(672,192)],.0148,"grip")
    trigger(c,P(637,0)[0],P(0,184)[1],guard="receiver",low=.0245,length=.058,back=.78)
    # Folding hinge, then the stock run out until the butt meets the shoulder
    # over a plate carrier.
    k = .026
    S = lambda px,py,k_=0:P(790+(px-790)*.9,py,k)
    c.add(plate(p,[P(752,100),P(792,96),P(792,155),P(752,152)],.0125,.002),"black",.001)
    if not c.plain:
        for row in (104,127,148):
            c.add(rod(p,(-.0150,P(0,row)[1],P(766,0)[0]),(.0150,P(0,row)[1],P(766,0)[0]),.0052),"steel")
        c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,116)[1])-.0009,.0105-ax),np.abs(c.z-P(770,0)[0])-.013))
    c.add(rod(p,(0,P(0,121)[1],P(752,0)[0]),(0,P(0,121)[1],P(850,0)[0]),.0150),"receiver")
    stock = [S(790,95,k),S(800,93,k),S(934,95,k),S(937,99,k),S(936,196,k),S(932,203,k),S(908,203,k),S(884,168,k),S(850,160,k),S(794,155,k),S(790,150,k)]
    c.add(plate(p,stock,.0195,.0060),"polymer")
    c.add(slab(p,(0,S(0,149)[1],S(934,0,k)[0]),(.0185,.0535,.0062),.0050),"rubber",.001)
    if optic:
        m7_optic(c)
    def handles():
        # The charging handle and the ends of the bolt stand clear of the receiver.
        c.add(slab(p,(0,P(0,110)[1],P(512,0)[0]),(.0245,.0052,.0060),.0018),"brass")
        c.add(slab(p,(-.0225,P(0,111)[1],P(515,0)[0]),(.0075,.0048,.0065),.0018),"brass")
        c.add(plate(p,[P(480,108),P(500,106),P(528,111),P(528,121),P(496,122),P(480,118)],.0032,.0010,-.0215),"receiver")
    if c.plain:
        handles()
        return well(c,*M7_WELL)
    c.cut(np.maximum(plate(p,[S(826,136,k),S(890,152,k),S(898,184,k),S(906,192,k),S(912,150,k),S(900,138,k)],.05,.002),.0100-ax)-.0005)
    for px in (836,860):
        c.cut(slab(p,(0,S(0,112)[1],S(px+20,0,k)[0]),(.05,.0030,.0085),.0025))
    c.add(plate(p,[S(816,136,k),S(868,146,k),S(866,152,k),S(822,146,k)],.0212,.001),"polymer")
    # Ejection port with its brass deflector, charging handles, selector.
    port = plate(p,[P(524,99),P(598,99),P(598,112),P(524,112)],.03,.0015)
    c.cut(np.maximum(port,.0150-c.x)-.0004,material="steel")
    c.add(np.maximum(plate(p,[P(604,98),P(622,104),P(620,120),P(604,116)],.0262,.002),-c.x),"receiver")
    c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,118)[1])-.0016,np.abs(c.z-P(600,0)[0])-.075),.0180-ax))
    for px,py,r in ((735,146,.0062),(524,167,.0040),(672,158,.0050),(609,160,.0042),(494,99,.0036),(362,104,.0040),(748,111,.0030)):
        pin(c,P(px,0)[0],P(0,py)[1],r,.0178 if px>500 else .0225,"black" if px in (735,672) else "steel")
    c.add(slab(p,(0,P(0,160)[1],P(684,0)[0]),(.0215,.0026,.0095),.0014),"black")
    c.add(slab(p,(0,P(0,160)[1],P(588,0)[0]),(.0208,.0100,.0044),.0016,turned("x",12)),"black")
    c.add(slab(p,(0,P(0,134)[1],P(608,0)[0]),(.0212,.0040,.0060),.0016),"black")
    # Left side: charging handle in its slot, bolt catch, magazine button.
    left = np.maximum(0,c.x+.0165)*9
    for a,b,row,h in ((520,592,108,.0020),(540,640,117,.0016)):
        c.cut(np.maximum(np.abs(c.z-(P(a,0)[0]+P(b,0)[0])/2)-(b-a)*.000495,np.abs(c.y-P(0,row)[1])-h)+left,material="steel")
    handles()
    c.add(plate(p,[P(592,126),P(602,126),P(606,158),P(610,164),P(588,166),P(586,160),P(594,154)],.0026,.0010,-.0185),"black")
    c.add(plate(p,[P(566,156),P(590,156),P(590,163),P(566,163)],.0030,.0012,-.0185),"black")
    # The magazine well flares and is relieved in front of its number plate.
    c.add(plate(p,[P(514,186),P(606,196),P(604,207),P(518,204)],.0190,.0025),"receiver",.002)
    well(c,*M7_WELL)
    # Folding iron sights, down.
    for px in (248,668):
        c.add(slab(p,(0,P(0,73)[1],P(px,0)[0]),(.0110,.0046,.0100),.0016),"black")
    # Fine casting texture on the flats of the receivers.
    for px,py,a,b in ((548,167,.022,.0075),):
        c.cut(np.maximum(slab(p,(0,P(0,py)[1],P(px,0)[0]),(.05,b,a),.003),.0168-ax))
    # Sling: plate at the hinge, webbing to the fore-end along the left side.
    line = SLINGS["US Rifle"]
    from kit import strap
    c.add(strap(p,line,.0245,.0024,(-1,0,0)),"sling")
    return c


def m7_magazine(c):
    """Twenty rounds of 6.8 x 51 mm in a box ribbed down its sides."""
    P,ax = _spear,np.abs(c.x)
    box = [P(521,200),(-.1978,.0385),(-.1165,.0385),P(604,202),P(606,286),P(602,293),P(523,291),P(518,286)]
    c.add(plate(c.p,box,.0128,.0030),"magazine")
    lips(c,-.1978,-.1165,.0385,(.0205,.0500,.0059,"brass"))
    if c.plain:
        return c
    for px in (540,562,584):
        c.cut(np.maximum(np.maximum(np.abs(c.z-P(px,0)[0])-.0036,np.abs(c.y-P(0,248)[1])-.0320),.0117-ax))
    c.cut(np.maximum(np.abs(c.y-P(0,283)[1])-.0007,.0118-ax))
    # The notch that the catch drops into, on the left.
    c.cut(slab(c.p,(-.0128,.0060,-.1420),(.0022,.0032,.0060),.0008))
    return c


def m7_outline(part):
    """The same rifle in a few blocks, for the overview."""
    part.pipe((0,BORE,-.480),(0,BORE,-.700),.0200,"glove",n=6)     # The silencer is matt.
    for y0,y1,z0,z1,half in ((.020,.093,-.500,.045,.0230),(-.048,.082,.045,.245,.0180),(-.112,.022,-.200,-.112,.0130),(.112,.166,-.240,.036,.0220)):
        part.block((0,(y0+y1)/2,(z0+z1)/2),(half*2,y1-y0,z1-z0),"weapon")


# A belt-fed gun stands taller over the hand than a rifle.
GUN = .078


def _mmg(px,py,back=.060):
    """A level photograph at 1.48 px to the millimetre. The receiver is closed
    up by 60 mm between trigger and feed tray: the hand in front of the pouch
    then falls where the soldier's clips put it, at the published length."""
    return .2217+back-px/1480,GUN+(331-(1180-px)*.0088-py)/1480


def m250(c):
    """M250 automatic rifle: SIG's belt-fed 6.8 x 51 mm gun, 17.5 in barrel and
    suppressor."""
    P,p,B = _mmg,c.p,GUN
    ax = np.abs(c.x)
    at = lambda px:P(px,0)[0]
    # Suppressor on its collar, barrel, gas block and gas tube.
    z0 = -.830
    c.add(rod(p,(0,B,z0),(0,B,z0+.130),.0213,edge=.0015),"can")
    c.add(rod(p,(0,B,z0+.129),(0,B,z0+.181),.0212,.0178),"black")
    c.add(rod(p,(0,B,z0+.170),(0,B,-.250),.0088),"steel")
    c.add(rod(p,(0,B,at(1268)),(0,B,at(1225)),.0142),"black")
    c.add(slab(p,(0,B-.018,at(1246)),(.0085,.0170,.0130),.0025),"black",.002)
    c.add(rod(p,(0,B-.0315,at(1315)),(0,B-.0315,at(1284)),.0104),"black")
    c.add(rod(p,(0,B-.0315,at(1290)),(0,B-.0315,at(1060)),.0068),"steel")
    if not c.plain:
        c.cut(rod(p,(0,B,z0-.004),(0,B,z0+.012),.0060),material="soot")
        spin = np.arctan2(c.x,c.y-B)
        c.cut(np.maximum(np.maximum(.0190-np.hypot(c.x,c.y-B),np.abs((spin*12/2/pi)%1-.5)*.105-.030),np.abs(c.z-z0-.150)-.0140))
        c.cut(np.maximum(np.abs(c.z-z0-.126)-.0008,.0200-np.hypot(c.x,c.y-B)))
        rail(c,B+.0215,at(1268),at(1225),"black",.0098)
        turn = np.arctan2(c.x,c.y-B+.0315)
        c.cut(np.maximum(np.maximum(.0096-np.hypot(c.x,c.y-B+.0315),np.abs((turn*9/2/pi)%1-.5)*.07-.017),np.abs(c.z-at(1300))-.0075))
        c.cut(rod(p,(0,B-.0315,at(1320)),(0,B-.0315,at(1308)),.0062),material="soot")
    # Fore-end: a vented shell over the barrel on a deep bolted rail.
    shell = lambda grow:(ax+np.maximum(0,c.y-B-.013)*.60+np.maximum(0,B-.001-c.y)*.22)-.0268-grow
    guard = [P(790,250),P(1040,257),P(1122,300),P(1122,346),P(1086,357),P(790,360)]
    c.add(np.maximum(plate(p,guard,.0268,.0025),shell(0)),"receiver")
    c.add(plate(p,[P(600,350),P(1076,352),P(1076,398),P(1066,410),P(600,410)],.0200,.0030),"receiver",.001)
    if not c.plain:
        inner = [P(836,266),P(1036,270),P(1140,322),P(1140,340),P(1080,349),P(836,349)]
        c.cut(np.maximum(np.maximum(plate(p,inner,.0236,.002),shell(-.0034)),.0092-np.hypot(c.x,c.y-B)),material="soot")
        through = lambda d,deep=.0130:c.cut(np.maximum(d,deep-ax))
        def windows(row,first,last,step_,long,tall,lean=0.,r=.0014):
            for px in np.arange(first,last,step_):
                z,y = P(px,row)
                u,v = c.z-z+(c.y-y)*lean,c.y-y
                through(np.hypot(np.maximum(np.abs(u)-long/2+r,0),np.maximum(np.abs(v)-tall/2+r,0))-r)
        windows(268,856,1046,26.5,.0118,.0078,.35)
        windows(289,858,1078,31,.0150,.0062,.35)
        windows(322,872,1100,58,.0300,.0068)
        windows(349,846,1050,22,.0066,.0118,.95)
        # The deep rail is relieved between its rows of bright bolts.
        c.cut(np.maximum(plate(p,[P(812,374),P(1052,374),P(1060,390),P(812,390)],.05,.002),.0191-ax))
        for px in (828,890,951,1013,1060):
            z,y = P(px,399)
            pin(c,z,y,.0033,.0200,"bright",.0006)
    # Receiver, closed at the back by a bolted plate.
    body = [(.0270,B-.0500),(.0270,B+.0210),(.0090,B+.0380),(-.0110,B+.0462),(-.2620,B+.0462),(-.2620,B-.0545),(-.1200,B-.0545)]
    c.add(np.maximum(plate(p,body,.0245,.0025),(ax+np.maximum(0,c.y-B-.027)*.72)-.0245),"receiver")
    c.add(slab(p,(0,B+.0500,-.1560),(.0148,.0080,.1000),.0020),"receiver",.001)
    rail(c,B+.0495,at(1040),-.2590,"receiver")
    rail(c,B+.0495,-.0550,-.0120,"receiver")
    rail(c,B+.0600,-.2560,-.0560,"receiver")
    housing = [(.0200,B-.0480),(.0150,.0130),(.0030,.0045),(-.0120,.0015),(-.1000,.0005),(-.1190,.0060),(-.1370,.0225),(-.1370,.0300)]
    c.add(plate(p,housing,.0172,.0028),"receiver",.001)
    # The dovetail block that the pouch hangs on.
    c.add(plate(p,[(-.2160,.0260),(-.2160,.0110),(-.2060,.0000),(-.1420,.0000),(-.1360,.0110),(-.1360,.0260)],.0215,.0020),"receiver")
    c.add(slab(p,(-.0290,B+.0030,-.1790),(.0085,.0040,.0400),.0015),"black")
    # Pistol grip, trigger and controls, as on the rifle.
    pistol_grip(c,[_spear(*q) for q in ((668,176),(706,168),(716,184),(734,264),(731,274),(686,279),(681,272),(690,236),(684,206),(672,192))],.0152,"grip")
    trigger(c,_spear(637,0)[0],_spear(0,184)[1],guard="receiver",low=.0245,length=.058,back=.78)
    # Stock run out on its tube until the butt meets the shoulder.
    c.add(rod(p,(0,B+.0190,.0240),(0,B+.0190,.1200),.0168),"polymer")
    stock = [(.0940,B+.0365),(.1020,B+.0380),(.2370,B+.0375),(.2440,B+.0320),(.2450,B-.0660),(.2400,B-.0740),(.2160,B-.0740),(.1890,B-.0360),(.1600,B-.0190),(.0940,B-.0150)]
    c.add(plate(p,stock,.0200,.0060),"polymer")
    c.add(slab(p,(0,B-.0170,.2400),(.0188,.0540,.0062),.0050),"rubber",.001)
    # The bipod's yoke on the gas tube. Its legs are a piece of their own.
    c.add(rod(p,(0,B-.0315,-.4680),(0,B-.0315,-.4500),.0135),"black")
    c.add(slab(p,(0,B-.0540,-.4590),(.0205,.0110,.0085),.0025),"black",.002)
    m7_optic(c,-.1650,B+.0615)
    if c.plain:
        return c
    # Laser box with its lead on the front of the top rail.
    c.add(slab(p,(0,B+.0590,-.3480),(.0170,.0095,.0330),.0030),"sight")
    c.cut(rod(p,(-.0075,B+.0600,-.3830),(-.0075,B+.0600,-.3790),.0042),material="lens")
    c.cut(rod(p,(.0065,B+.0600,-.3830),(.0065,B+.0600,-.3790),.0052),material="lens")
    c.add(slab(p,(0,B+.0545,-.4060),(.0110,.0045,.0095),.0016),"black")
    # Rear plate, side panel and the track of the charging handle.
    c.cut(np.maximum(np.abs(c.z-.0135)-.0007,.0236-ax))
    for y in (.0290,.0150,-.0060,-.0220):
        pin(c,.0205,B+y,.0029,.0240,"black")
    panel = plate(p,[(.0060,B-.0040),(.0060,B+.0290),(-.0980,B+.0290),(-.1050,B+.0230),(-.1050,B-.0040)],.05,.002)
    c.cut(np.maximum(np.abs(panel)-.0005,.0237-ax))
    for y,h in ((-.0130,.0007),(-.0355,.0007)):
        c.cut(np.maximum(np.maximum(np.abs(c.y-B-y)-h,np.abs(c.z+.0460)-.0740),.0236-ax))
    c.cut(np.maximum(np.maximum(np.abs(c.y-B+.0245)-.0034,np.abs(c.z+.0460)-.0740),.0212-ax),material="black")
    for z in np.arange(-.0060,-.0560,-.0165):
        pin(c,z,B+.0405,.0026,.0146,"bright",.0010)
    # Right side: ejection port, its deflector and the black bolt track.
    right = np.maximum(0,.0170-c.x)*9
    c.cut(np.maximum(np.abs(c.z+.1760)-.0250,np.abs(c.y-B-.0280)-.0135)+right,material="steel")
    c.add(np.maximum(plate(p,[(-.1180,B+.0080),(-.1320,B+.0080),(-.1470,B+.0130),(-.1470,B+.0400),(-.1320,B+.0400),(-.1180,B+.0270)],.0288,.002),-c.x),"receiver",.002)
    c.add(np.maximum(slab(p,(0,B-.0148,-.1910),(.0272,.0165,.0520),.0025),-c.x),"black")
    c.cut(np.maximum(np.abs(c.y-B+.0100)-.0045,np.abs(c.z+.1950)-.0400)+np.maximum(0,.0245-c.x)*9,material="soot")
    c.add(slab(p,(.0320,B-.0190,-.1520),(.0068,.0050,.0062),.0018),"black")
    # Left side: feed tray lip, cover latch and the slide's own track.
    c.add(np.maximum(slab(p,(0,B+.0225,-.1790),(.0290,.0045,.0410),.0016),c.x),"black")
    c.add(slab(p,(-.0275,B+.0340,-.1180),(.0040,.0070,.0120),.0016),"black")
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1790)-.0365,np.abs(c.y-B-.0125)-.0055),c.x+.0110),material="soot")
    c.add(np.maximum(slab(p,(0,B-.0245,-.2300),(.0262,.0052,.0260),.0016),c.x),"black")
    c.add(rod(p,(-.0245,B+.0330,-.2560),(.0245,B+.0330,-.2560),.0052),"black")
    for z,y,r in ((-.0290,.0150,.0056),(.0060,.0180,.0036),(-.1040,.0130,.0040),(-.1260,.0215,.0034),(-.0620,.0120,.0020),(-.0730,.0170,.0020)):
        pin(c,z,y,r,.0172,"black" if r>.005 else "steel")
    c.add(slab(p,(0,.0150,-.0390),(.0215,.0024,.0085),.0014),"black")
    # Stock: cheek line, the triangular opening and the length catch.
    c.cut(np.maximum(plate(p,[(.1280,B+.0010),(.1960,B-.0080),(.2060,B-.0380),(.2120,B-.0460),(.2180,B+.0020)],.05,.002),.0110-ax))
    c.add(plate(p,[(.1180,B+.0040),(.1720,B-.0040),(.1700,B-.0110),(.1240,B-.0060)],.0216,.001),"polymer")
    c.cut(np.maximum(np.abs(c.y-B-.0140)-.0008,.0192-ax)+np.maximum(0,np.abs(c.z-.1700)-.0600))
    # Grip ribs.
    q = (c.y+.0180)*.97+(c.z+.0150)*.22
    ribs = np.maximum(np.abs((q/.0058)%1-.5)*.0058-.0009,np.maximum(np.abs(c.y+.0480)-.0270,np.abs(c.z+.0150)-.0400))
    c.cut(np.maximum(ribs,.0146-ax))
    return c


def m250_leg(c):
    """The right leg of its bipod folded back from the yoke: a tube that slides
    out over a rod, on a spiked rubber foot."""
    p = c.p
    c.add(slab(p,(0,0,0),(.0052,.0085,.0095),.0022),"black")
    c.add(rod(p,(0,0,0),(-.0008,-.0005,.1500),.0058),"black")
    c.add(rod(p,(-.0006,-.0005,.0560),(-.0015,-.0010,.2200),.0080),"receiver",.0006)
    c.add(slab(p,(-.0015,-.0010,.2230),(.0088,.0088,.0100),.0030),"rubber",.001)
    if c.plain:
        return c
    c.add(rod(p,(-.0006,-.0005,.0540),(-.0006,-.0005,.0680),.0094,edge=.0015),"black")
    c.add(slab(p,(.0072,-.0005,.0610),(.0040,.0030,.0050),.0012),"steel")
    for z in np.arange(.0880,.2060,.0210):
        c.cut(np.maximum(np.maximum(np.abs(c.z-z)-.0018,np.abs(c.x)-.0040),np.abs(np.hypot(c.x,c.y)-.0080)-.0010),material="black")
    c.cut(np.maximum(np.maximum(np.abs((c.z/.0040)%1-.5)*.0040-.0008,.2165-c.z),np.abs(c.d)-.0010))
    return c


def soft_pouch(c,line):
    """A hundred linked rounds in their soft pouch: the stiff lid that hangs on
    the gun, and the end of the belt climbing out along `line` to the feed tray."""
    from kit import buckle, pouch
    c.add(slab(c.p,(.0060,-.0010,-.1755),(.0300,.0045,.0385),.0020),"black")
    sack = pouch(c,(.0600,.0620,.0400),(.0220,-.0660,-.1755),None,"cordura",.0045,.0120,.0012,21)
    rounds(c,line,.0145,-.2140,.0205,.0500,.0059)
    if c.plain:
        return c
    # Bound seams, the carrying strap, a buckled band and the open black end.
    x,y,z = sack.T
    inside = np.maximum(np.maximum(np.abs(x)-.0680,np.abs(y)-.0690),np.abs(z)-.0480)
    c.coat(np.maximum(np.abs(np.abs(z)-.0290)-.0028,inside),.0010,"cordura")
    c.coat(np.maximum(np.abs(y-.0360)-.0018,inside),.0010,"cordura")
    c.coat(np.maximum(np.maximum(np.abs(x-.0270)-.0115,np.abs(y)-.0520),np.maximum(inside,z)),.0024,"sling")
    c.coat(np.maximum(np.maximum(np.abs(y-.0180)-.0120,inside),-z),.0022,"sling")
    buckle(c,(.0180,-.0480,-.1315),np.array(((0,1,0),(1,0,0),(0,0,-1)),float),.82,"black")
    c.coat(np.maximum(np.maximum(x+.0400,.0120-y),inside),.0018,"black")
    return c


def m250_pouch(c):
    B = GUN
    return soft_pouch(c,[(-.0240,B+.0135),(-.0385,B+.0115),(-.0475,B+.0010),(-.0500,B-.0230),(-.0490,B-.0530),(-.0440,B-.0800),(-.0340,B-.0930)])


# ------------------------------------------------------- Kalashnikov family

def mm(*points):
    """Outline corners in millimetres, z from the Prop joint and y up."""
    return [(z*.001,y*.001) for z,y in points]


def curved_magazine(c,front,back,load,half=.0118,top=56,material="magazine"):
    """A curved box magazine between two edges, each a list of corners from the
    mouth of the rifle down in millimetres. Its lips reach `top` inside."""
    head = (front[0][0]+1,top),(back[0][0]-1,top)
    c.add(plate(c.p,mm(*front[::-1],*head,*back),half,.0022),material)
    lips(c,head[0][0]*.001,head[1][0]*.001,top*.001,load)
    if c.plain:
        return c
    f,b = np.array(mm(*front)),np.array(mm(*back))
    # A coordinate that runs down the curve, from the mouth to the floor.
    middle = np.array([(np.array((np.interp(t,np.linspace(0,1,len(f)),f[:,k]),))+np.interp(t,np.linspace(0,1,len(b)),b[:,k]))/2 for t in np.linspace(0,1,25) for k in (0,1)]).reshape(25,2)
    step = np.r_[0,np.cumsum(np.linalg.norm(np.diff(middle,axis=0),axis=1))]
    from scipy.spatial import cKDTree
    fine = np.linspace(0,1,400)
    line = np.column_stack([np.interp(fine,step/step[-1],middle[:,k]) for k in (0,1)])
    k = cKDTree(line).query(np.column_stack((c.z,c.y)))[1]
    way = np.gradient(line,axis=0)
    way /= np.linalg.norm(way,axis=1,keepdims=True)
    q = np.column_stack((c.z,c.y))-line[k]
    down = fine[k]*step[-1]+(q*way[k]).sum(1)
    across = q[:,0]*way[k][:,1]-q[:,1]*way[k][:,0]             # Positive towards the front.
    c.down,c.across,c.reach = down,across,step[-1]
    return c


def ak12(c):
    """AK-12, 6P70M: 5.45 x 39 mm, 415 mm barrel, folding stock two notches in,
    with the 1P87 sight on its full-length rail."""
    p,ax = c.p,np.abs(c.x)
    ak_action(c,False,AK12_LEVER,.0090)
    rail(c,.1080,-.399,-.233,"receiver")
    rail(c,.1080,-.226,-.043,"receiver")
    c.add(plate(p,mm((-228,97),(-228,103),(-6,103),(-2,97)),.0098,.0010),"receiver",.001)
    c.add(plate(p,mm((-252,60),(-222,60),(-222,99),(-252,99)),.0132,.0015),"steel")
    # Barrel, gas tube and the block that joins them under the front sight.
    c.add(rod(p,(0,BORE,-.560),(0,BORE,-.246),.0074),"steel")
    c.add(rod(p,(0,.0868,-.482),(0,.0868,-.396),.0074),"steel")
    c.add(rod(p,(0,.0868,-.452),(0,.0868,-.436),.0088,edge=.002),"steel")
    c.add(plate(p,mm((-503,52),(-470,52),(-470,76),(-479,94),(-503,94)),.0078,.0015),"black")
    c.add(rod(p,(0,BORE,-.503),(0,BORE,-.469),.0108,edge=.001),"black",.002)
    c.add(rod(p,(0,.0868,-.504),(0,.0868,-.478),.0104,edge=.001),"black",.002)
    tower = plate(p,mm((-499,92),(-478,92),(-479,119),(-482,124.5),(-495,124.5),(-499,118)),.0084,.0015)
    c.add(tower,"black",.001)
    c.add(plate(p,mm((-500,40),(-486,40),(-484,52),(-502,52)),.0060,.0010),"black")
    ring_ = np.hypot(np.hypot((c.y-.0385)/1.25,c.z+.4685)-.0062,c.x)-.0018
    c.add(ring_,"steel")
    c.add(np.hypot(np.hypot(c.y-.0873,c.z+.5095)-.0060,c.x)-.0019,"steel")
    # Muzzle brake on its lugs, crowned to break glass.
    c.add(rod(p,(0,BORE,-.576),(0,BORE,-.546),.0100),"black")
    c.add(rod(p,(0,BORE,-.637),(0,BORE,-.574),.0116,edge=.0012),"black")
    c.add(rod(p,(0,BORE,-.661),(0,BORE,-.635),.0104,edge=.0008),"black")
    c.add(plate(p,mm((-558,41),(-546,41),(-545,54),(-560,54)),.0048,.0010),"black")
    if not c.plain:
        c.cut(np.maximum(tower-.001,np.maximum(ax-.0048,.1045-c.y)))
        c.add(rod(p,(0,.100,-.4885),(0,.1195,-.4885),.0017),"steel")
        for z in (-.5535,-.5615,-.5695):
            c.cut(np.maximum(np.abs(c.z-z)-.0012,.0088-np.hypot(c.x,c.y-BORE)))
        out = np.hypot(c.x,c.y-BORE)
        for a in (0,1):
            q = np.abs(c.y-BORE) if a else ax
            c.cut(np.maximum(np.maximum(np.abs(c.z+.6455)-.0050,q-.0058),.0040-out),material="soot")
        spin = np.arctan2(c.x,c.y-BORE)
        c.cut(np.maximum(np.abs((spin*8/2/pi)%1-.5)*.0082-.0021,c.z+.6575))
        c.cut(rod(p,(0,BORE,-.67),(0,BORE,-.632),.0052),material="soot")
    # Fore-end: a waisted lower half with a rail below, a vented upper.
    waist = .0238-.0045*np.exp(-((c.y-.0540)/.0045)**2) if not c.plain else .0232
    lower = plate(p,mm((-400,33),(-400,67),(-250,67),(-250,37),(-264,37),(-300,35),(-392,31)),.0250,.0040)
    c.add(np.maximum(np.maximum(lower,ax-waist),(ax+np.abs(c.y-.050)*.75)-.0330),"polymer",.001)
    rail(c,-.0285,.306,.390,"polymer",.0100,turn=turned("x",180))
    upper = plate(p,mm((-400,70),(-400,101),(-232,101),(-232,64),(-250,64),(-250,70)),.0212,.0030)
    c.add(np.maximum(upper,(ax+np.maximum(c.y-.087,0)*1.0)-.0245),"receiver",.001)
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0688)-.0014,np.abs(c.z+.324)-.066),.0165-ax),material="soot")
    slots(c,.0865,-.396,-.264,.0212,.0310,.0330,.0044,deep=.007)
    if not c.plain:
        for z in (-.398,-.236):
            pin(c,z+.004,.0950,.0030,.0195,"steel")
        c.add(slab(p,(0,.0845,-.2405),(.0228,.0085,.0042),.0015),"receiver")
    # Rear sight block with its drum, pushed to the end of the rail.
    c.add(slab(p,(0,.1060,-.0210),(.0135,.0065,.0200),.0015),"black")
    c.add(rod(p,(-.0165,.1075,-.0300),(.0165,.1075,-.0300),.0052),"steel")
    c.add(slab(p,(0,.1155,-.0085),(.0050,.0070,.0032),.0010),"black")
    # Grip.
    pistol_grip(c,mm((-62,40),(-62,16),(-54,8),(-46,-6),(-36,-36),(-31,-62),(-22,-72),(6,-67),(12,-56),(2,-24),(-9,2),(-8,18),(-2,30),(0,40)),.0154,"polymer")
    if not c.plain:
        # Ribs run up and back across the sides of the grip.
        back = c.z-.32*(-.030-c.y)
        rib = np.abs(((c.y-.55*c.z)/.0052)%1-.5)*.0052-.0008
        c.cut(np.maximum(np.maximum(rib,.0142-ax),np.maximum(np.abs(c.y+.033)-.026,np.abs(back+.016)-.013)))
    # Folding stock: hinge, tube, cheek piece and the butt with its two windows.
    c.add(plate(p,mm((2,38),(42,36),(42,78),(2,79)),.0150,.0020),"polymer")
    c.add(plate(p,mm((36,38),(214,38),(214,75),(36,75)),.0118,.0035),"polymer")
    c.add(plate(p,mm((10,83),(167,81),(171,72),(158,56),(129,30),(106,34),(66,50),(38,64),(9,73)),.0178,.0050),"polymer")
    butt = plate(p,mm((193,77),(243,78),(245,69),(231,-42),(196,-44),(184,30),(186,40)),.0150,.0035)
    c.add(butt,"polymer")
    c.add(plate(p,mm((232,79),(243,79),(245.5,69),(231.5,-44),(219,-44),(232,66)),.0170,.0030),"rubber")
    if not c.plain:
        c.cut(plate(p,mm((203,64),(226,64),(222,24),(208,22),(202,38)),.05,.0040))
        c.cut(plate(p,mm((203,-9),(212,1),(212,-32),(204,-34)),.05,.0020))
        for y in (.0475,.0655):
            c.cut(np.maximum(np.maximum(np.abs(c.y-y)-.0010,.0108-ax),.165-c.z))
        for k in range(8):
            c.cut(np.maximum(np.maximum(np.abs(c.y-.062+k*.0042)-.0008,.0170-ax),np.abs(c.z-.122)-.026+k*.0030))
        for k in range(9):
            c.cut(np.maximum(np.maximum(np.abs(c.y-.064+k*.0118)-.0030,.0150-ax),np.abs(c.z-.2385+(.064-c.y)*.13)-.0050))
        pin(c,.0145,.0675,.0036,.0160,"steel")
        pin(c,.0100,.0800,.0040,.0172,"steel")
    ak_optic(c)
    well(c,-.1996,-.1254,.0400,.0610,.0123)
    if c.plain:
        return c
    from kit import strap
    line = SLINGS["RU Rifle"]
    c.add(strap(p,line,.0245,.0024,(-1,0,0)),"sling")
    return c


AK12_MAGAZINE = ((-199,40),(-199,30),(-204,0),(-212,-32),(-226,-62),(-247,-92)),((-126,40),(-128,20),(-137,-12),(-151,-48),(-167,-84),(-184,-117))
SEVEN,FIVE = (.0175,.0385,.0056,"lacquer"),(.0175,.0398,.0050,"lacquer")     # 7.62 and 5.45 x 39 mm.


def ak12_magazine(c):
    """Thirty rounds, with windows down the back edge and a floor plate."""
    curved_magazine(c,*AK12_MAGAZINE,FIVE)
    ak_lugs(c,-.1980,-.1270,.0560)
    if c.plain:
        return c
    ax = np.abs(c.x)
    d,a = c.down,c.across
    for at in (.030,.052,.074,.096,.118):
        c.cut(np.maximum(np.maximum(np.abs(d-at)-.0009,np.abs(a+.004)-.024),.0111-ax))
        c.cut(np.maximum(np.maximum(np.abs(d-at-.010)-.0040,np.abs(a-.0285)-.0032),.0095-ax),material="rounds")
    for x_ in (-.022,-.008,.006):
        c.cut(np.maximum(np.maximum(np.abs(a-x_)-.0008,np.abs((d/.022-.36)%1-.5)*.022-.0055),np.maximum(.0112-ax,np.abs(d-.078)-.058)))
    c.add(np.maximum(np.maximum(np.abs(d-c.reach+.004)-.0052,np.abs(a)-.0385),ax-.0134),"magazine",.001)
    return c


def ak_optic(c,z=-.1080,y=.1080):
    """1P87: an open collimator in a square hood, its battery drum on the right."""
    p,ax = c.p,np.abs(c.x)
    c.add(slab(p,(0,y+.0085,z),(.0185,.0085,.0440),.0025),"sight")
    c.add(slab(p,(0,y+.0190,z+.0040),(.0215,.0085,.0480),.0040),"sight",.002)
    hood = slab(p,(0,y+.0400,z-.0230),(.0255,.0215,.0210),.0065)
    c.add(hood,"sight",.002)
    c.add(rod(p,(.0190,y+.0180,z+.0220),(.0310,y+.0180,z+.0220),.0110),"sight")
    c.add(slab(p,(-.0225,y+.0080,z-.0050),(.0035,.0060,.0190),.0015),"black")
    if c.plain:
        c.cut(slab(p,(0,y+.0420,z-.0230),(.0180,.0140,.05),.0030))
        c.add(slab(p,(0,y+.0420,z-.0260),(.0190,.0150,.0012),.0008),"lens")
        return c
    c.cut(slab(p,(0,y+.0420,z-.0230),(.0185,.0145,.05),.0035))
    c.add(slab(p,(0,y+.0420,z-.0260),(.0195,.0155,.0009),.0006),"lens")
    turn_ = np.arctan2(c.z-z-.0220,c.y-y-.0180)
    c.cut(np.maximum(np.maximum(np.abs((turn_*9/2/pi)%1-.5)*.0070-.0016,.0098-np.hypot(c.z-z-.0220,c.y-y-.0180)),.0215-c.x))
    for a in (-.0140,.0140):
        c.add(rod(p,(a,y+.0250,z+.0330),(a,y+.0292,z+.0330),.0042),"black")
    c.cut(np.maximum(np.abs(c.y-y-.0170)-.0006,np.abs(slab(p,(0,y+.0190,z+.0040),(.0215,.0085,.0480),.0040))-.0008))
    return c


def ak12_outline(part):
    """The same rifle in a few blocks: thin in front, with its curved magazine."""
    part.pipe((0,BORE,-.400),(0,BORE,-.661),.0125,"weapon",n=6)
    for y0,y1,z0,z1,half in ((.034,.108,-.400,.004,.0200),(.004,.080,.004,.245,.0150),(.108,.170,-.156,-.060,.0240)):
        part.block((0,(y0+y1)/2,(z0+z1)/2),(half*2,y1-y0,z1-z0),"weapon")
    part.bar((0,.042,-.162),(0,-.106,-.214),.024,.070,"weapon")


# ------------------------------------------------------------------- AKM

def slant_brake(z=-.640,long=.030,r=.0077,rise=.013):
    """The AKM's brake is cut on a slant, so its lower lip ends in front. Draw
    it again after thinning: the lip's corners all lie at the exact length."""
    def trim(obj):
        n,turn = (16,0) if len(obj.data.polygons)>1200 else (8,.5)
        mesh = bmesh.new()
        mesh.from_mesh(obj.data)
        bmesh.ops.bisect_plane(mesh,geom=[*mesh.verts,*mesh.edges,*mesh.faces],plane_co=(0,-z-long,0),plane_no=(0,1,0),clear_outer=True)
        rim = [e for e in mesh.edges if e.is_boundary]
        rings = []
        for front in (False,True):
            ring_ = []
            for k in range(n):
                a = 2*pi*(k+turn)/n
                x,y = r*sin(a),BORE-r*cos(a)
                at = z+brake_face(y,r,rise) if front else z+long-.0004
                ring_.append(mesh.verts.new((x,-at,y)))
            rings.append(ring_)
        loop = [mesh.edges.new((rings[0][k-1],rings[0][k])) for k in range(n)]
        bmesh.ops.bridge_loops(mesh,edges=rim+loop)
        for k in range(n):
            mesh.faces.new((rings[0][k-1],rings[0][k],rings[1][k],rings[1][k-1]))
        mesh.faces.new(rings[1])
        bmesh.ops.triangulate(mesh,faces=[f for f in mesh.faces if len(f.verts)>3])
        bmesh.ops.recalc_face_normals(mesh,faces=mesh.faces)
        mesh.to_mesh(obj.data)
        mesh.free()
    return trim


def brake_face(y,r=.0077,rise=.013):
    """How far behind the lip the slanted end lies at a height."""
    return rise*np.clip(((y-BORE+r)/(2*r)-.309)/.691,0,1)


def bent(points,n=15):
    """A smooth edge through a few measured corners."""
    from scipy.interpolate import CubicSpline
    q = np.asarray(points,float)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(q,axis=0),axis=1))]
    return tuple(map(tuple,CubicSpline(t,q)(np.linspace(0,t[-1],n)).tolist()))


AKM_MAGAZINE = bent(((-202,40),(-204,21),(-212,-2),(-231,-35),(-251,-61),(-279,-84))),bent(((-143,39),(-148,8),(-155,-20),(-173,-60),(-205,-106),(-247,-133)))


def akm_magazine(c,edges=AKM_MAGAZINE):
    """The ribbed steel magazine: long pressed ribs, a spine and a floor plate."""
    curved_magazine(c,*edges,SEVEN,.0128)
    ak_lugs(c,-.2010,-.1440,.0560)
    if c.plain:
        return c
    ax = np.abs(c.x)
    d,a = c.down,c.across
    low,high = .026,c.reach-.016
    for at in (-.0195,-.0105,-.0015,.0075,.0165):
        c.coat(np.maximum(np.hypot(np.maximum(np.maximum(low-d,d-high),0),a-at)-.0021,np.abs(c.d)-.003),.0011,"magazine",.0008)
    c.cut(np.maximum(np.maximum(np.abs(a+.0262)-.0007,np.abs(d-c.reach/2)-c.reach/2+.012),.0116-ax))
    c.add(np.maximum(np.maximum(np.abs(d-c.reach+.0030)-.0034,np.abs(a)-.0365),ax-.0140),"magazine",.0008)
    c.cut(np.maximum(np.maximum(np.abs(d-c.reach+.0085)-.0005,np.abs(a)-.0340),.0120-ax))
    return c


def lacquered(dark,light,worn,ply):
    """Birch under a coat that has gone darker in the hollows and thin on the
    corners: fine lines along the gun, crossed by glued sheets where `ply`."""
    def detail(v,n,bend,label,rgb,rough,metal):
        from soldier import STUFF, tone
        at = label==STUFF.index("wood")
        q = v[at]
        sheets = np.sin((q[:,1]+.0016*noise(q*np.array((1,1,.16)),70,5,2))*2*pi/.0036)
        line = noise(q*np.array((1,1,.045)),520,7,2)
        cloud = noise(q*np.array((1,1,.30)),34,9,2)
        t = np.clip(.50+ply*sheets*(.5+.5*np.abs(n[at,0]))+.55*line+.45*cloud,0,1)[:,None]
        c = tone(dark)*(1-t)+tone(light)*t
        bare = np.clip(bend[at]*1.6-.25,0,1)[:,None]*.55
        c = c*(1-bare)+tone(worn)*bare
        c *= (1-.45*np.clip(-bend[at]*1.2,0,1))[:,None]
        rgb[at] = c
        rough[at] = np.clip(.33+.07*line+.20*bare[:,0],.2,.7)
        return rgb,rough,metal
    return detail


varnish = lacquered("452312","864c25","a5835a",.20)       # The AKM's red-brown laminate.
shellac = lacquered("55290f","99582a","b58d5a",.03)       # Solid birch, honey brown.


AK_LEVER = mm((-159,45),(-157,52.5),(-140,55),(-112,61),(-84,69.5),(-66,73),(-53,72.5),(-47,65),(-51,57.5),(-63,56.5),(-84,59.5),(-112,52),(-142,45.5))
# The AK-12's selector ends in a shelf for the finger.
AK12_LEVER = mm((-150,45),(-148,52),(-128,55),(-108,62),(-86,70),(-73,72),(-58,64),(-48,63),(-37,63),(-35,56),(-39,50),(-60,50),(-84,58),(-112,50),(-142,43))


def ak_lugs(c,front,back,top):
    """The hook that a Kalashnikov's magazine turns on, and the lug the catch
    holds."""
    c.add(slab(c.p,(0,top-.0080,front-.0012),(.0060,.0050,.0024),.0010),"magazine")
    return c.add(slab(c.p,(0,top-.0095,back+.0014),(.0046,.0032,.0024),.0010),"magazine")


def ak_action(c,ribbed=True,lever=AK_LEVER,catch=0.):
    """What every rifle of the family shares: the stamped receiver, 18 mm of it
    below the bore, its cover, the port, the long selector and the trigger
    group. The older cover has pressed ribs, the later one is smooth."""
    p,ax = c.p,np.abs(c.x)
    c.add(plate(p,mm((-252,40),(4,40),(4,77),(-252,77)),.0158,.0012),"receiver")
    r = .0142
    arch = np.maximum(np.hypot(np.maximum(ax-.0154+r,0),np.maximum(c.y-.1020+r,0))-r,.0760-c.y)
    side = polygon(c.z,c.y,mm((-224,70),(-224,102.5),(-32,102.5),(-7,90),(-1,79),(-1,70)))
    cover = np.maximum(arch,side)
    c.add(cover,"receiver",.0006)
    if not c.plain:
        # Pressed ribs across the cover and one along each shoulder.
        if ribbed:
            rib = np.min([np.abs(c.z-z) for z in (-.200,-.158,-.150,-.108,-.100,-.052)],0)-.0021
            c.coat(np.maximum(np.maximum(rib,.0815-c.y),np.abs(cover)-.004),.0006,"receiver",.0010)
        c.coat(np.maximum(np.maximum(np.abs(c.y-.0905)-.0016,np.abs(c.z+.118)-.082),np.maximum(np.abs(cover)-.004,.008-ax)),.0008,"receiver",.0010)
        # Port on the right, with the bolt carrier shut inside it.
        c.cut(np.maximum(plate(p,mm((-222,79),(-146,79),(-146,88),(-153,95.5),(-222,95.5)),.05,.0015),.0098-c.x),material="steel")
        c.cut(np.maximum(np.maximum(np.abs(c.y-.0872)-.0005,.0090-c.x),np.abs(c.z+.184)-.036))
        # The gap under the cover, the pressed oval over the magazine, rivets.
        c.cut(np.maximum(np.maximum(np.abs(c.y-.0768)-.0006,np.abs(ax-.0158)-.0014),np.abs(c.z+.112)-.112))
        for s in (-1,1):
            c.cut(capsule(p,(s*.0193,.0512,-.182),(s*.0193,.0512,-.164),.0050),.0010)
        for z,y,q in ((-241,67,2.6),(-241,47,2.6),(-224,67,2.6),(-193,46,2.2),(-126,44,2.0),(-37,59.5,2.4),(-12,72,2.6),(-6,48,2.6),(-98,55,2.2),(-85,51,2.0)):
            pin(c,z*.001,y*.001,q*.001,.0158,"steel",.0008)
    c.add(capsule(p,(.009,.0845,-.2195),(.0330,.0855,-.2255),.0040),"steel")
    c.add(ellipsoid(p,(.0350,.0862,-.2262),(.0062,.0060,.0058)),"steel",.002)
    # Selector, down on single fire.
    c.add(plate(p,lever,.0012,.0006,.0174),"black")
    if not c.plain:
        c.cut(plate(p,mm((-134,49.5),(-111,56),(-84,64),(-70,66),(-70,62),(-84,60.5),(-111,53)),.0012,.0005,.0189)-.0002)
        c.add(capsule(p,(.0176,.0485,-.1520),(.0215,.0485,-.1520),.0028),"black",.001)
    pin(c,-.057,.0650,.0052,.0164,"steel",.0014)
    # Trigger, the bent strip that guards it and the magazine catch.
    c.add(path(p,((0,.041,-.0840),(0,.032,-.0848),(0,.022,-.0820),(0,.011,-.0905)),(.0034,.0032,.0028,.0023)),"steel")
    guard = path(p*np.array((.42,1,1)),((0,.0400,-.1205),(0,.0080,-.1195),(0,.0020,-.1130),(0,.0015,-.0730),(0,.0070,-.0665),(0,.0390,-.0665)),[.0022]*6,.002)
    c.add(guard,"receiver")
    c.add(plate(shift(p,z=catch),mm((-139,40),(-121,40),(-121,26),(-127,-1),(-132,-2),(-133,14),(-139,30)),.0052,.0010),"steel")
    return c


def birch_front(c):
    """What the 7.62 mm rifle and its squad gun share ahead of the magazine: gas
    block, sights' block, birch fore-end, and the bakelite grip."""
    p,ax = c.p,np.abs(c.x)
    # Gas block, its tube back to the rear sight and the band on the fore-end.
    c.add(plate(p,mm((-513,49),(-489,49),(-488,67),(-482,79),(-461,79),(-461,92.5),(-486,92.5),(-513,68)),.0086,.0022),"black",.001)
    c.add(rod(p,(0,BORE,-.513),(0,BORE,-.484),.0108,edge=.0010),"black",.001)
    c.add(rod(p,(0,.0860,-.4640),(0,.0860,-.298),.0070),"steel")
    c.add(rod(p,(0,.0860,-.4640),(0,.0860,-.4560),.0092,edge=.0008),"black")
    band_ = plate(p,mm((-409,41),(-409,96),(-402,96),(-402,41)),.0196,.0010)
    c.add(np.maximum(band_,np.minimum(np.hypot(c.x,c.y-.0600)-.0212,np.hypot(c.x,c.y-.0830)-.0178)),"black")
    # Rear sight block and leaf.
    c.add(plate(p,mm((-294,79),(-294,97),(-285,107),(-262,110),(-238,109),(-229,101),(-229,79)),.0108,.0015),"black",.0008)
    c.add(plate(p,mm((-284,108),(-284,112),(-224,113.5),(-222,110),(-226,107)),.0068,.0008),"steel")
    c.add(slab(p,(0,.1118,-.2600),(.0096,.0030,.0062),.0010),"steel")
    # Fore-end: the lower half swells at the sides to fill the hand.
    swell = .0193+.0046*np.exp(-((c.z+.338)/.040)**2)
    lower = plate(p,mm((-402,40),(-402,75),(-330,78),(-252,79),(-252,34),(-262,30.5),(-275,32),(-290,37),(-330,37)),.0250,.0040)
    # Rounded below, flat at the seam.
    belly = np.hypot(np.maximum(ax-swell+.0130,0),np.maximum(.0510-c.y,0)*.78)-.0130
    c.add(np.maximum(lower,belly),"wood",.0006)
    c.add(slab(p,(0,.0780,-.3520),(.0135,.0080,.0480),.003),"soot")
    upper = np.maximum(np.hypot(c.x,(c.y-.0820)*.97)-.0186,np.maximum(np.abs(c.z+.3525)-.0495,.0802-c.y))
    c.add(upper,"wood")
    c.add(np.maximum(np.hypot(c.x,(c.y-.0820)*.97)-.0192,np.maximum(np.abs(c.z+.3005)-.0030,.0780-c.y)),"steel")
    pistol_grip(c,mm((-65,40),(-65,37),(-64,15),(-53,11),(-46,0),(-34,-35),(-34,-60),(-25,-66),(2,-57),(6,-45),(-15,10),(-16,20),(-10,32),(-9,40)),.0148,"bakelite",False)


def birch_details(c):
    """The small work on those same parts."""
    p,ax = c.p,np.abs(c.x)
    for z in (-.4925,-.5065):
        pin(c,z,BORE,.0022,.0100,"steel",.0008)
    # Four flutes along the bare end of the gas tube and vents behind the block.
    spin = np.arctan2(c.x,c.y-.0860)
    tube = np.hypot(c.x,c.y-.0860)
    c.cut(np.maximum(np.maximum(np.abs((spin*8/2/pi)%1-.5)*.0055-.0011,np.abs(tube-.0070)-.0011),np.abs(c.z+.4330)-.0210))
    c.add(np.hypot(np.hypot((c.y-.0470)/1.2,c.z+.4800)-.0062,c.x+.0060)-.0016,"steel")
    # Leaf graduations, the notch and the lever that locks the tube.
    c.cut(np.maximum(np.maximum(np.abs(((c.z+.284)/.0055)%1-.5)*.0055-.0005,.1115-c.y),np.maximum(np.abs(c.z+.250)-.026,ax-.0052)))
    c.cut(slab(p,(0,.1140,-.2235),(.0011,.0022,.0040),.0004))
    c.add(plate(p,mm((-292,86),(-292,92),(-262,95),(-256,90),(-262,86)),.0014,.0006,.0120),"steel")
    pin(c,-.2870,.0890,.0040,.0108,"steel",.0022)
    # Checkering moulded into the grip and its screw.
    a,b = (c.y+.62*c.z)/.0028,(c.y-.95*c.z)/.0034
    check = np.minimum(np.abs(a%1-.5)*.0028,np.abs(b%1-.5)*.0034)-.0004
    c.cut(np.maximum(np.maximum(check,.0137-ax),polygon(c.z,c.y,mm((-51,6),(-22,6),(-3,-44),(-28,-56),(-29,-34)))+.001))
    c.cut(np.maximum(np.abs(c.x)-.0005,np.hypot(c.z+.0120,c.y+.0600)-.0040))


def akm(c):
    """AKM: 7.62 x 39 mm, 415 mm barrel under a slanted brake, 880 mm long, with
    birch furniture, a bakelite grip and the ribbed steel magazine."""
    p,ax = c.p,np.abs(c.x)
    ak_action(c)
    # Barrel, brake and the cleaning rod below them.
    c.add(rod(p,(0,BORE,-.612),(0,BORE,-.250),.0072),"steel")
    out = np.hypot(c.x,c.y-BORE)
    brake = np.maximum(rod(p,(0,BORE,-.645),(0,BORE,-.610),.0077,edge=.0004),-.640+brake_face(c.y)-c.z)
    c.add(brake,"black")
    c.add(rod(p,(0,.0440,-.594),(0,.0440,-.405),.0018 if not c.plain else .0026),"steel")
    # Front sight: a collar, a narrow neck and two round ears about the post.
    c.add(rod(p,(0,BORE,-.608),(0,BORE,-.585),.0112,edge=.0010),"black")
    c.add(plate(p,mm((-608,40),(-586,40),(-584,64),(-589,84),(-591,102),(-606,102),(-608,84),(-609,66)),.0066,.0014),"black",.001)
    ears = plate(p,mm((-608,84),(-589,84),(-590.5,100),(-594,105),(-600,107),(-605,105),(-607.5,100)),.0094,.0020)
    c.add(ears,"black",.0014)
    birch_front(c)
    # Stock.
    line = polygon(c.z,c.y,mm((2,76),(40,69.5),(67,65),(92,68),(237,71.5),(237,-22),(190,-14),(142,-3),(67,20),(34,31),(2,38)))
    wide = np.interp(c.z,(0,.045,.10,.237),(.0152,.0158,.0166,.0194))
    mid = np.interp(c.z,(0,.067,.142,.237),(.0570,.0425,.0330,.0247))
    tall = np.interp(c.z,(0,.067,.142,.237),(.0190,.0225,.0365,.0468))
    oval = (np.abs(ax/wide)**2.6+np.abs((c.y-mid)/(tall*1.04))**2.6)**(1/2.6)
    c.add(np.maximum(np.maximum(line,(oval-1)*.0150),.0015-c.z),"wood",.0008)
    # Its canvas sling is wound round the stock and tied off.
    turns = np.maximum(np.abs(c.z-.1220+.10*(c.y-.030))-.0265,-(oval-1)*.0150-.006)
    if c.plain:
        c.coat(turns,.0030,"sling",.001)
    else:
        lap = ((c.z-.0955+.10*(c.y-.030)+.0040*np.sign(c.x)*np.clip(np.abs(c.x)/.012,0,1))/.0133)%1
        c.coat(turns,.0016+.0022*lap,"sling")
        c.add(slab(p,(-.0192,.0180,.1230),(.0036,.0100,.0115),.0030,turned("x",24)),"sling",.002)
    c.add(np.maximum(np.maximum(polygon(c.z,c.y,mm((235.5,72.5),(240,72),(243.5,62),(243,-14),(240.5,-23),(235.5,-23))),(oval-1.03)*.0150),.2350-c.z),"steel")
    well(c,-.2026,-.1424,.0400,.0610,.0133)
    if c.plain:
        return c
    # The bore, and the post between the ears.
    c.cut(rod(p,(0,BORE,-.66),(0,BORE,-.612),.0046),material="soot")
    c.cut(np.maximum(np.abs(c.z+.6115)-.0007,.0064-out))
    c.cut(np.maximum(ears-.004,np.maximum(ax-.0062,.0900-c.y)))
    c.add(rod(p,(0,.090,-.6000),(0,.1040,-.6000),.0011),"steel")
    c.cut(rod(p,(-.02,.0765,-.5970),(.02,.0765,-.5970),.0046))
    birch_details(c)
    # Butt plate door and screws, the sling loop let into the wood.
    c.cut(np.maximum(np.maximum(np.abs(np.hypot(c.x,np.maximum(np.abs(c.y-.032)-.012,0))-.0098)-.0005,.2415-c.z),np.abs(c.y-.032)-.03))
    for y in (.0610,-.0120):
        c.cut(np.maximum(np.abs(np.hypot(c.x,c.y-y)-.0036)-.0006,.2405-c.z))
    c.add(slab(p,(-.0165,-.0010,.1780),(.0032,.0085,.0210),.0015),"steel")
    c.add(np.hypot(np.hypot((c.y+.0075)/.8,c.z-.1780)-.0120,c.x+.0195)-.0019,"steel")
    return c


# The same curve as the thirty round one, a third longer.
RPK40_MAGAZINE = (bent(((-202,40),(-204,21),(-212,-2),(-231,-35),(-251,-61),(-279,-84),(-312,-104))),
                  bent(((-143,39),(-148,8),(-155,-20),(-173,-60),(-205,-106),(-247,-138),(-296,-162))))


RPK_MUZZLE = -.797


def rpk(c):
    """RPK squad machine gun: 7.62 x 39 mm, a heavy barrel of 590 mm on the AKM's
    action and 1,040 mm in all, with a deep birch butt for a man lying down."""
    # Length, barrel and weight: https://weaponsystems.net/system/607-Kalashnikov%20RPK
    # Outline: https://commons.wikimedia.org/wiki/File:7.62mm_light_machine_gun_RPK.png
    p = c.p
    ak_action(c,False)
    # The thicker receiver bulges where it holds the barrel.
    c.add(plate(p,mm((-252,42),(-214,42),(-214,75),(-252,75)),.0185,.0030),"receiver",.003)
    # Heavy barrel, the ribbed nut on its thread, the rod and the ring that guides it.
    c.add(rod(p,(0,BORE,-.790),(0,BORE,-.250),.0084),"steel")
    c.add(rod(p,(0,BORE,RPK_MUZZLE),(0,BORE,-.776),.0100,edge=.0008),"black")
    c.add(rod(p,(0,.0440,-.764),(0,.0440,-.400),.0018 if not c.plain else .0026),"steel")
    c.add(rod(p,(0,BORE,-.6035),(0,BORE,-.5945),.0114,edge=.0008),"black",.001)
    c.add(slab(p,(0,.0450,-.5990),(.0042,.0052,.0045),.0014),"black",.001)
    # Front sight.
    c.add(rod(p,(0,BORE,-.779),(0,BORE,-.751),.0118,edge=.0010),"black")
    c.add(plate(p,mm((-777,44),(-753,44),(-751,64),(-757,84),(-759,102),(-775,102),(-777,84),(-779,66)),.0068,.0014),"black",.001)
    ears = plate(p,mm((-777,84),(-757,84),(-758.5,101),(-762,106),(-768,108),(-773.5,106),(-776.5,101)),.0096,.0020)
    c.add(ears,"black",.0014)
    # The bipod's swivel behind it. Its legs are a piece of their own.
    c.add(rod(p,(0,BORE,-.7480),(0,BORE,-.7320),.0128,edge=.0010),"black")
    c.add(slab(p,(0,.0400,-.7400),(.0165,.0068,.0085),.0025),"black",.003)
    birch_front(c)
    # Its rear sight also moves sideways, on a drum at each end.
    c.add(rod(p,(-.0185,.1135,-.2290),(.0185,.1135,-.2290),.0046),"steel")
    c.add(slab(p,(0,.1150,-.2290),(.0085,.0062,.0038),.0010),"steel")
    # The butt: a narrow wrist for the left hand, then a deep heel and toe.
    wide = np.interp(c.z,(0,.060,.115,.237),(.0152,.0160,.0182,.0196))
    line = plate(p,mm((2,77),(60,72),(150,66),(236,60),(236,-46),(224,-49),(134,-41),(120,-36),(114,-22),(112,-2),(104,12),(84,21),(44,28),(12,33),(2,37)),.05,.0090)
    round_ = np.hypot(np.maximum(np.abs(c.x)-wide+.0110,0),np.maximum(line+.0110,0))-.0110
    butt = np.maximum(np.maximum(line,round_),np.maximum(np.abs(c.x)-wide,.0015-c.z))
    c.add(butt,"wood",.0008)
    c.add(np.maximum(plate(p,mm((234,61),(239,60),(243,50),(243,-36),(239,-47),(234,-48)),.0188,.0030),.2340-c.z),"steel")
    well(c,-.2026,-.1424,.0400,.0610,.0133)
    if c.plain:
        return c
    from kit import strap
    # The bore, and the post between the ears.
    out = np.hypot(c.x,c.y-BORE)
    c.cut(rod(p,(0,BORE,-.81),(0,BORE,-.7780),.0046),material="soot")
    for z in (-.7930,-.7885,-.7840):
        c.cut(np.maximum(np.abs(c.z-z)-.0008,.0090-out))
    c.cut(np.maximum(ears-.004,np.maximum(np.abs(c.x)-.0062,.0905-c.y)))
    c.add(rod(p,(0,.090,-.7680),(0,.1045,-.7680),.0011),"steel")
    for z in (-.7580,-.7720):
        pin(c,z,BORE-.006,.0022,.0100,"steel",.0016)
    birch_details(c)
    c.cut(slab(p,(0,.1210,-.2290),(.0011,.0030,.0050),.0004))
    # Two screws through the wrist, the pins of the butt plate, the sling's loop.
    for z,y in ((.0140,.0640),(.0140,.0470),(.2180,.0480),(.2180,-.0330)):
        pin(c,z,y,.0026,float(np.interp(z,(0,.060,.115,.237),(.0152,.0160,.0182,.0196)))-.0004,"steel",.0006)
    c.add(slab(p,(-.0196,-.0180,.1720),(.0020,.0075,.0190),.0014),"steel")
    c.add(np.hypot(np.hypot((c.y+.0180)/1.5,c.z-.1720)-.0100,c.x+.0222)-.0017,"steel")
    way = [(-.0235,-.014,.176),(-.0270,.000,.120),(-.0275,.008,.050),(-.0280,.012,-.030),(-.0290,.020,-.120),(-.0300,.022,-.220),(-.0290,.026,-.330),(-.0235,.034,-.410),(-.0095,.044,-.476)]
    c.add(strap(p,way,.0250,.0026,(-1,0,0)),"sling")
    return c


def rpk40_magazine(c):
    return akm_magazine(c,RPK40_MAGAZINE)


def akm_outline(part):
    """The same rifle in a few blocks: wood at both ends of a dark receiver."""
    part.pipe((0,BORE,-.402),(0,BORE,-.640),.0110,"weapon",n=6)
    part.block((0,.0665,-.327),(.042,.066,.150),"roll")
    part.block((0,.0710,-.124),(.036,.064,.256),"weapon")
    part.bar((0,.054,.004),(0,.025,.243),.034,.074,"roll")
    part.bar((0,.030,-.172),(0,-.110,-.262),.026,.066,"weapon")


RPK_MAGAZINE = (bent(((-202,45),(-203,22),(-209,-14),(-221,-54),(-239,-95),(-264,-137),(-280,-160)),22),
                bent(((-131,45),(-134,14),(-142,-22),(-156,-64),(-175,-107),(-200,-148),(-221,-177)),22))


def kashtan(c,z=-.1050,y=.1390):
    """1P78 prism sight on the rail riveted to the left of the receiver."""
    p = c.p
    c.add(slab(p,(-.0205,.0640,z+.004),(.0042,.0110,.0480),.0012),"steel")
    c.add(slab(p,(-.0245,.0830,z),(.0045,.0270,.0230),.0022),"sight",.001)
    c.add(slab(p,(-.0120,y-.0290,z),(.0165,.0055,.0230),.0022),"sight",.002)
    c.add(slab(p,(0,y+.0010,z),(.0225,.0265,.0400),.0080),"sight",.003)
    c.add(rod(p,(0,y+.0030,z-.0380),(0,y+.0030,z-.0720),.0190,.0212),"sight",.002)
    c.add(rod(p,(0,y-.0010,z+.0360),(0,y-.0010,z+.0640),.0165,.0178),"sight",.002)
    c.add(rod(p,(0,y-.0010,z+.0620),(0,y-.0010,z+.0920),.0205,.0220,.0020),"rubber")
    c.add(rod(p,(.0200,y+.0020,z+.0020),(.0330,y+.0020,z+.0020),.0098),"sight")
    c.add(rod(p,(0,y+.0240,z+.0060),(0,y+.0350,z+.0060),.0092),"sight")
    if c.plain:
        return c
    c.cut(rod(p,(0,y+.0030,z-.0800),(0,y+.0030,z-.0640),.0178),material="lens")
    c.cut(rod(p,(0,y-.0010,z+.0800),(0,y-.0010,z+.1000),.0165),material="lens")
    c.cut(np.maximum(np.abs(np.abs(c.z-z)-.0260)-.0007,np.abs(slab(p,(0,y+.0010,z),(.0225,.0265,.0400),.0080))-.0010))
    turn = np.arctan2(c.z-z-.0020,c.y-y-.0020)
    c.cut(np.maximum(np.maximum(np.abs((turn*10/2/pi)%1-.5)*.0058-.0013,np.abs(np.hypot(c.z-z-.0020,c.y-y-.0020)-.0104)-.0018),.0250-c.x))
    c.cut(np.maximum(np.abs(((c.z-z)/.0062)%1-.5)*.0062-.0010,np.maximum(np.abs(c.z-z-.0760)-.0110,np.abs(np.hypot(c.x,c.y-y+.0010)-.0215)-.0015)))
    c.add(capsule(p,(-.0290,.0820,z-.0100),(-.0290,.0700,z+.0160),.0032),"black")
    return c


def rpk_magazine(c):
    """Forty-five rounds: three files of short slanted ribs and a floor plate."""
    curved_magazine(c,*RPK_MAGAZINE,FIVE,.0124)
    ak_lugs(c,-.2010,-.1320,.0560)
    if c.plain:
        return c
    ax = np.abs(c.x)
    d,a = c.down,c.across
    slant = np.abs(((d+.30*a)/.0074)%1-.5)*.0074-.0016
    file_ = np.abs(((a+.0010)/.0180)%1-.5)*.0180-.0068
    c.cut(np.maximum(np.maximum(np.maximum(slant,file_),.0112-ax),np.maximum(np.abs(a+.0010)-.0262,np.abs(d-c.reach/2-.010)-c.reach/2+.026)))
    c.add(np.maximum(np.maximum(np.abs(d-c.reach+.0040)-.0046,np.abs(a)-.0365),ax-.0140),"magazine",.0008)
    return c


def rpk74m(c):
    """RPK-74M squad machine gun: 5.45 x 39 mm, 590 mm heavy barrel, 1,060 mm
    long."""
    p,ax = c.p,np.abs(c.x)
    ak_action(c,False,catch=.0050)
    c.add(plate(p,mm((-252,42),(-214,42),(-214,75),(-252,75)),.0185,.0030),"receiver",.003)
    # Heavy barrel, slotted flash hider, the rod and the front sight.
    c.add(rod(p,(0,BORE,-.780),(0,BORE,-.250),.0082),"steel")
    c.add(rod(p,(0,BORE,-.815),(0,BORE,-.7710),.0104,edge=.0010),"black")
    c.add(rod(p,(0,.0445,-.752),(0,.0445,-.400),.0018 if not c.plain else .0026),"steel")
    c.add(rod(p,(0,BORE,-.766),(0,BORE,-.738),.0118,edge=.0010),"black")
    c.add(plate(p,mm((-764,44),(-740,44),(-738,64),(-744,84),(-746,102),(-762,102),(-764,84),(-766,66)),.0068,.0014),"black",.001)
    ears = plate(p,mm((-764,84),(-744,84),(-745.5,101),(-749,106),(-755,108),(-760.5,106),(-763.5,101)),.0096,.0020)
    c.add(ears,"black",.0014)
    # The bipod's swivel behind the sight. Its legs are a piece of their own.
    c.add(rod(p,(0,BORE,-.7280),(0,BORE,-.7120),.0128,edge=.0010),"black")
    c.add(slab(p,(0,.0400,-.7200),(.0165,.0068,.0085),.0025),"black",.003)
    # Gas block, tube and the band on the fore-end.
    c.add(plate(p,mm((-511,49),(-487,49),(-487,79),(-462,79),(-462,93.5),(-511,93.5)),.0088,.0022),"black",.001)
    c.add(rod(p,(0,BORE,-.511),(0,BORE,-.486),.0114,edge=.0010),"black",.001)
    c.add(rod(p,(0,.0860,-.4640),(0,.0860,-.298),.0072),"steel")
    band_ = plate(p,mm((-411,39),(-411,97),(-402,97),(-402,39)),.0200,.0010)
    c.add(np.maximum(band_,np.minimum(np.hypot(c.x,c.y-.0600)-.0222,np.hypot(c.x,c.y-.0830)-.0186)),"black")
    # Rear sight with its two windage drums.
    c.add(plate(p,mm((-294,79),(-294,97),(-285,107),(-262,110),(-238,109),(-229,101),(-229,79)),.0112,.0015),"black",.0008)
    c.add(plate(p,mm((-284,108),(-284,112.5),(-226,114),(-222,110),(-226,107)),.0070,.0008),"steel")
    c.add(rod(p,(-.0185,.1135,-.2290),(.0185,.1135,-.2290),.0046),"steel")
    c.add(slab(p,(0,.1150,-.2290),(.0085,.0062,.0038),.0010),"steel")
    # Black fore-end: fins along the lower half, rings round the upper.
    lower = plate(p,mm((-402,38),(-402,76),(-330,78),(-252,79),(-252,36),(-262,31.5),(-276,31.5),(-300,34),(-390,35)),.0250,.0040)
    belly = np.hypot(np.maximum(ax-.0232+.0130,0),np.maximum(.0500-c.y,0)*.80)-.0130
    c.add(np.maximum(lower,belly),"polymer",.0006)
    upper = np.maximum(np.hypot(c.x,(c.y-.0825)*.97)-.0200,np.maximum(np.abs(c.z+.3500)-.0520,.0800-c.y))
    c.add(upper,"polymer")
    if not c.plain:
        fins = np.maximum(np.abs((c.y/.0072)%1-.5)*.0072-.0014,np.maximum(np.abs(c.z+.3270)-.0650,np.abs(c.y-.0560)-.0190))
        c.cut(np.maximum(fins,np.abs(np.maximum(lower,belly))-.0024))
        rings = np.maximum(np.abs((c.z/.0066)%1-.5)*.0066-.0015,np.maximum(np.abs(c.z+.3500)-.0470,.0820-c.y))
        c.cut(np.maximum(rings,np.abs(np.hypot(c.x,(c.y-.0825)*.97)-.0200)-.0024))
    # Grip and the solid plastic stock on its hinge.
    pistol_grip(c,mm((-65,40),(-65,37),(-64,15),(-53,11),(-46,0),(-34,-35),(-34,-60),(-25,-66),(2,-57),(6,-45),(-15,10),(-16,20),(-10,32),(-9,40)),.0150,"polymer",False)
    c.add(plate(p,mm((0,40),(22,40),(22,77),(0,77)),.0162,.0016),"black")
    side = plate(p,mm((12,78),(40,77),(64,71),(236,70),(242,63),(240,-32),(233,-39),(208,-36),(152,2),(62,27),(26,36),(12,40)),.0190,.0075)
    c.add(side,"polymer",.001)
    c.add(plate(p,mm((236,71),(243,68),(245,60),(243,-32),(239,-40),(234,-40)),.0180,.0025),"black")
    kashtan(c)
    well(c,-.2026,-.1304,.0400,.0610,.0129)
    if c.plain:
        return c
    from kit import strap
    # Muzzle slots, the post between its ears and pins through the blocks.
    out = np.hypot(c.x,c.y-BORE)
    spin = np.arctan2(c.x,c.y-BORE)
    c.cut(rod(p,(0,BORE,-.83),(0,BORE,-.7760),.0050),material="soot")
    c.cut(np.maximum(np.maximum(np.abs((spin*5/2/pi)%1-.5)*.0126-.0019,np.abs(c.z+.7930)-.0125),.0040-out),material="soot")
    c.cut(np.maximum(ears-.004,np.maximum(ax-.0062,.0905-c.y)))
    c.add(rod(p,(0,.090,-.7550),(0,.1045,-.7550),.0011),"steel")
    for z in (-.4925,-.5055,-.7450,-.7590):
        pin(c,z,BORE-.006,.0022,.0100,"steel",.0016)
    c.add(np.hypot(np.hypot((c.y-.0470)/1.2,c.z+.4780)-.0062,c.x+.0070)-.0016,"steel")
    # Leaf graduations and the notch.
    c.cut(np.maximum(np.maximum(np.abs(((c.z+.284)/.0055)%1-.5)*.0055-.0005,.1118-c.y),np.maximum(np.abs(c.z+.255)-.022,ax-.0052)))
    c.cut(slab(p,(0,.1210,-.2290),(.0011,.0030,.0050),.0004))
    pin(c,-.2870,.0890,.0040,.0112,"steel",.0022)
    # Checkering on the grip, the long hollow and the lugs of the stock.
    a,b = (c.y+.62*c.z)/.0028,(c.y-.95*c.z)/.0034
    check = np.minimum(np.abs(a%1-.5)*.0028,np.abs(b%1-.5)*.0034)-.0004
    c.cut(np.maximum(np.maximum(check,.0139-ax),polygon(c.z,c.y,mm((-51,6),(-22,6),(-3,-44),(-28,-56),(-29,-34)))+.001))
    c.cut(np.maximum(plate(p,mm((70,57),(200,54),(212,46),(212,30),(196,26),(150,30),(72,44)),.05,.004),.0170-ax),.0008)
    for z in (.2160,.2210,.2260):
        c.cut(np.maximum(np.maximum(np.abs(c.z-z)-.0008,.0182-ax),np.abs(c.y-.016)-.046))
    pin(c,.0100,.0690,.0042,.0162,"steel")
    pin(c,.0100,.0470,.0030,.0162,"steel")
    # Canvas sling from the wrist of the stock to the gas block.
    line = SLINGS["FT Rifle"]
    c.add(strap(p,line,.0250,.0026,(-1,0,0)),"sling")
    c.add(slab(p,(-.0220,.0440,.1000),(.0030,.0140,.0050),.0014,turned("x",16)),"steel")
    return c


def rpk_leg(c):
    """The right leg of its bipod folded back along the barrel: a pressed steel
    channel on a shoe that is turned up in front, its half of the clip that
    keeps the pair together."""
    p = c.p
    c.add(slab(p,(0,0,.0010),(.0048,.0066,.0080),.0020),"black")
    c.add(rod(p,(0,0,0),(-.0014,0,.2860),.0056),"black",.001)
    c.add(slab(p,(-.0012,-.0010,.2905),(.0082,.0086,.0080),.0024),"black",.002)
    c.add(slab(p,(-.0010,-.0075,.2850),(.0080,.0022,.0135),.0014,turned("x",-12)),"black",.0015)
    if c.plain:
        return c
    c.cut(np.maximum(np.maximum(np.abs(c.y)-.0024,np.abs(c.z-.1420)-.1200),.0010-c.x),material="soot")
    c.add(slab(p,(-.0020,0,.2500),(.0088,.0070,.0045),.0016),"steel")
    c.add(rod(p,(-.0070,0,.0010),(.0066,0,.0010),.0030),"steel")
    return c


# ------------------------------------------------------------ QBZ-191 family

def qbz_optic(c,z=-.0830,y=.0900):
    """The 3x prism sight issued with the rifle: a boxed body between a toothed
    objective and a ribbed eyepiece, clamped to the receiver rail."""
    p,ax,b = c.p,np.abs(c.x),y+.0385
    out = np.hypot(c.x,c.y-b)
    c.add(rod(p,(0,b,z-.074),(0,b,z-.030),.0212,.0200,edge=.0012),"sight")
    c.add(rod(p,(0,b,z+.022),(0,b,z+.073),.0180,edge=.0012),"sight")
    c.add(rod(p,(0,b,z+.046),(0,b,z+.063),.0196,edge=.0010),"sight")
    section = np.maximum(np.maximum(ax-.0205,np.abs(c.y-b)-.0198),(ax+np.abs(c.y-b))*.7071-.0222)
    c.add(np.maximum(section,np.abs(c.z-z+.006)-.0400),"sight",.0025)
    c.add(slab(p,(0,y+.0135,z-.004),(.0105,.0110,.0300),.0025),"sight",.002)
    c.add(slab(p,(0,y+.0045,z-.006),(.0168,.0085,.0330),.0020),"sight")
    c.add(rod(p,(0,b+.015,z),(0,b+.0285,z),.0118,edge=.0010),"black")
    c.add(rod(p,(.015,b,z),(.0320,b,z),.0118,edge=.0010),"black")
    c.add(rod(p,(-.015,b,z),(-.0275,b,z),.0108,edge=.0010),"black")
    if c.plain:
        return c
    c.cut(rod(p,(0,b,z-.080),(0,b,z-.064),.0182),material="lens")
    c.cut(rod(p,(0,b,z+.068),(0,b,z+.080),.0148),material="lens")
    a = np.arctan2(c.x,c.y-b)
    c.cut(np.maximum(np.maximum(np.abs((a*14/2/pi)%1-.5)*.0090-.0017,np.abs(out-.0215)-.0025),np.abs(c.z-z+.0730)-.0030))
    c.cut(np.maximum(np.maximum(np.abs((a*30/2/pi)%1-.5)*.0040-.0008,np.abs(out-.0202)-.0014),np.abs(c.z-z-.0545)-.0070))
    for at in (z-.0560,z-.0480,z+.0400):
        c.cut(np.maximum(np.abs(c.z-at)-.0006,np.abs(out-.0210)-.0038))
    for q,t,top in ((np.hypot(c.x,c.z-z),np.arctan2(c.z-z,c.x),.0195+b-c.y),(np.hypot(c.y-b,c.z-z),np.arctan2(c.z-z,c.y-b),.0215-c.x)):
        c.cut(np.maximum(np.maximum(np.abs((t*18/2/pi)%1-.5)*.0042-.0008,np.abs(q-.0122)-.0010),top))
    for at in (z-.026,z+.014):
        c.add(rod(p,(-.0205,y+.0040,at),(.0190,y+.0040,at),.0042),"steel")
    c.add(slab(p,(-.0200,y+.0040,z-.006),(.0022,.0060,.0130),.0012),"black")
    return c


def qbz_receiver(c):
    """What the QBZ-191 and its light machine gun share: both receivers, the
    port, the controls, the pistol grip and the trigger group."""
    p,ax = c.p,np.abs(c.x)
    # Upper receiver, with the shoulder of the rear sight and charging handle.
    c.add(plate(p,mm((-213,52),(-213,82),(-206,87),(-40,87),(-30,70),(-30,52)),.0172,.0030),"receiver",.001)
    c.add(plate(p,mm((-48,52),(-42,84),(-35,98),(-28,102),(-19,102),(-14,91),(2,90),(12,78),(12,52)),.0188,.0030),"receiver",.001)
    # Lower receiver: the magazine well stands proud behind a slanted edge.
    c.add(plate(p,mm((-218,46),(-220,28),(-214,22),(-206,18),(10,18),(12,54),(-216,54)),.0158,.0025),"receiver",.001)
    c.add(plate(p,mm((-219,45),(-221,28),(-212,14),(-131,14),(-124,20),(-107,44)),.0182,.0025),"receiver",.001)
    c.add(plate(p,mm((-2,91),(8,89),(24,73),(24,44),(10,20),(-4,20)),.0168,.0030),"receiver",.001)
    # Trigger, guard and the long magazine catch.
    c.add(path(p,((0,.020,-.0775),(0,.009,-.0765),(0,-.002,-.0790),(0,-.010,-.0835)),(.0036,.0033,.0029,.0023)),"steel")
    c.add(path(p*np.array((.45,1,1)),((0,.017,-.1165),(0,-.006,-.1125),(0,-.0155,-.1010),(0,-.0170,-.0720),(0,-.0130,-.0560),(0,-.0040,-.0520)),[.0025]*6,.002),"receiver")
    c.add(plate(p,mm((-127,17),(-117,17),(-109,-6),(-107,-26),(-111,-34),(-116,-30),(-119,-10)),.0050,.0015),"black")
    pistol_grip(c,mm((-58,20),(-8,20),(-5,-8),(5,-31),(20,-61),(28,-76),(26,-82),(-13,-96),(-19,-94),(-21,-83),(-36,-53),(-45,-22),(-57,2)),.0145,"polymer",False)
    if c.plain:
        return c
    # Finger ribs down both edges of the grip and a rough panel on each side.
    run = c.y+.40*(c.z+.010)
    edge = polygon(c.z,c.y,mm((-58,20),(-8,20),(-5,-8),(5,-31),(20,-61),(28,-76),(26,-82),(-13,-96),(-19,-94),(-21,-83),(-36,-53),(-45,-22),(-57,2)))
    c.cut(np.maximum(np.maximum(np.abs((run/.0052)%1-.5)*.0052-.0012,np.abs(edge)-.0024),np.abs(c.y+.049)-.031))
    pad = polygon(c.z,c.y,mm((-33,-12),(-17,-10),(13,-65),(-4,-74)))+.0020
    c.cut(np.maximum(np.abs(pad-.0020)-.0006,.0136-ax))
    c.add(np.maximum(np.maximum(pad,ax-.0152-.00035*noise(p,900,8,1)),.010-ax),"polymer")
    # Ejection port with the bolt inside it, the deflector and the handle.
    c.cut(np.maximum(plate(p,mm((-197,60),(-133,60),(-133,77),(-190,77),(-197,72)),.05,.0020),.0122-c.x),material="steel")
    c.add(np.maximum(plate(p,mm((-141,60),(-124,60),(-124,72),(-133,79),(-141,79)),.0218,.0020),-c.x),"receiver")
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0570)-.0018,np.abs(c.z+.155)-.047),.0148-ax))
    c.add(slab(p,(.0260,.0600,-.1880),(.0110,.0048,.0085),.0025),"black",.001)
    c.add(slab(p,(-.0200,.0600,-.1880),(.0060,.0040,.0075),.0020),"black")
    # Pins, the selector and its marks, the bolt catch on the left.
    for z,y,r in ((-213,33,4.2),(-29,30,4.0),(-84,26,2.0),(-98,30,2.0),(-5,30,3.2)):
        pin(c,z*.001,y*.001,r*.001,.0182 if z<-130 else .0162,"black" if r>3 else "steel")
    pin(c,-.0160,.0830,.0056,.0190,"black",.0010)
    for s in (-1,1):
        c.add(rod(p,(s*.015,.0345,-.0500),(s*.0195,.0345,-.0500),.0068),"black")
        c.add(slab(p,(s*.0205,.0365,-.0435),(.0020,.0030,.0115),.0014,turned("x",16)),"black",.001)
    c.add(plate(p,mm((-150,42),(-128,42),(-124,34),(-128,24),(-136,24),(-138,34),(-150,36)),.0030,.0010,-.0200),"black")
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0520)-.0005,.0150-ax),np.abs(c.z+.100)-.112))
    # The number plate, a round proof mark and a milled line under the rail.
    c.cut(np.maximum(np.abs(polygon(c.z,c.y,mm((-206,40),(-124,40),(-134,20),(-206,20)))+.0018)-.0005,.0176-ax))
    c.cut(np.maximum(np.abs(np.hypot(c.z+.143,c.y-.0305)-.0052)-.0006,.0176-ax))
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0820)-.0010,np.abs(c.z+.128)-.080),.0164-ax))
    # Rear sight leaf behind its ears.
    c.cut(slab(p,(0,.1020,-.0080),(.0125,.0100,.0110),.0010))
    c.add(slab(p,(0,.0960,-.0060),(.0050,.0070,.0030),.0010),"black")
    return c


def qbz_stock(c,out=.050):
    """The butt drawn out along its guide."""
    p,ax = c.p,np.abs(c.x)
    S = lambda *points:[(z*.001+out,y*.001) for z,y in points]
    c.add(plate(p,mm((8,24),(22,73),(160,73),(160,24)),.0142,.0040),"polymer")
    body = plate(p,S((26,76),(150,76),(176,78),(190,77),(195,70),(186,2),(177,-35),(170,-40),(136,-40),(128,-31),(71,13),(58,20),(12,20),(16,40),(24,58)),.0180,.0045)
    c.add(body,"polymer")
    pad = S((172,79),(189,78),(195.5,70),(187,0),(178,-38),(170,-42),(162,-40))
    c.add(plate(p,pad,.0196,.0040),"rubber")
    if c.plain:
        return c
    c.cut(plate(p,S((108,14),(115,22),(149,22),(153,-12),(149,-17),(119,-3)),.05,.0040))
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0420)-.0016,.0128-ax),np.abs(c.z-.034-out/2)-.012-out/2))
    c.cut(np.maximum(np.maximum(np.abs((c.y/.0085)%1-.5)*.0085-.0012,-polygon(c.z,c.y,pad)-.0020),out+.176-c.z))
    c.cut(np.maximum(np.abs(body+.0060)-.0005,.0172-ax))
    c.add(rod(p,(-.0190,.0150,out+.137),(.0190,.0150,out+.137),.0042),"black")
    c.add(slab(p,(0,.0150,out+.126),(.0060,.0040,.0120),.0015),"black")
    return c


def qbz_handguard(c,front=-.418,back=-.213):
    """The polymer fore-end: a round belly with cooling ribs under a rail."""
    p,ax = c.p,np.abs(c.x)
    section = polygon(ax,c.y,((0,.0305),(.0110,.0305),(.0185,.0350),(.0222,.0430),(.0232,.0560),(.0222,.0700),(.0188,.0790),(.0118,.0880),(0,.0880)))+.0025
    side = polygon(c.z,c.y,[(front+.018,.0880),(front,.0700),(front,.0570),(front+.006,.0280),(back-.018,.0280),(back-.012,.0240),(back,.0240),(back,.0880)])+.0025
    c.add(np.hypot(np.maximum(section,0),np.maximum(side,0))+np.minimum(np.maximum(section,side),0)-.0025,"polymer")
    if c.plain:
        return c
    n = round((back-front-.085)/.0138)
    k = (c.z-front-.068)/.0138
    rib = np.maximum(np.maximum(np.abs((k+.5)%1-.5)*.0138-.0013,np.maximum(-.5-k,k-n+.5)),np.abs(c.y-.0560)-.0215)
    c.coat(np.maximum(rib,-section-.006),.0014,"polymer",.0010)
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0430)-.0005,.0190-ax),np.abs(c.z-(front+back)/2)-.090))
    for a,b in ((front+.050,front+.076),(front+.084,front+.110)):
        c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.z-(a+b)/2)-(b-a)/2+.0024,0),c.y-.0765)-.0024,.0130-ax),material="soot")
    for a in (front+.022,front+.040,front+.058):
        c.cut(np.maximum(np.hypot(c.z-a,c.y-.0360)-.0026,.0130-ax),material="soot")
    for a in (front+.018,front+.040):
        pin(c,a,.0640,.0030,.0222,"black",.0010)
    return c


def qbz_flash_hider(c,z0,z1,bore=BORE):
    """A cage of long slots with two rings turned behind it."""
    p,out = c.p,np.hypot(c.x,c.y-bore)
    c.add(rod(p,(0,bore,z0),(0,bore,z1),.0109,edge=.0008),"black")
    if c.plain:
        return c
    spin = np.arctan2(c.x,c.y-bore)
    beat = np.abs((spin*5/2/pi)%1-.5)*2*pi/5*.0085
    c.cut(np.maximum(beat-.0021,np.abs(c.z-z0-.0185)-.0125))
    c.cut(np.maximum(np.abs(((spin*5/2/pi)+.5)%1-.5)*2*pi/5*.0100-.0016,c.z-z0-.0024))
    c.cut(rod(p,(0,bore,z0-.01),(0,bore,z0+.036),.0056),material="soot")
    for at in (.044,.054):
        c.cut(np.maximum(np.abs(c.z-z0-at)-.0014,.0094-out))
    return c


def qbz_magazine(c,ribs=(.024,.048,.072,.096,.120)):
    """Thirty rounds of 5.8 x 42 mm: moulded bands, a raised spine and the
    witness windows."""
    curved_magazine(c,*QBZ_MAGAZINE,(.0158,.0422,.0052,"brass"),top=48)
    if c.plain:
        return c
    ax,d,a = np.abs(c.x),c.down,c.across
    for at in ribs:
        c.cut(np.maximum(np.maximum(np.abs(d-at)-.0007,np.abs(a)-.0340),.0113-ax))
    for at in (-.0165,.0090):
        c.cut(np.maximum(np.maximum(np.abs(a-at)-.0006,.0113-ax),np.abs(d-.075)-.060))
    for k in range(5):
        frame = np.hypot(np.maximum(np.abs(d-.032-.024*k)-.0075,0),np.maximum(np.abs(a+.0245)-.0040,0))-.0022
        c.cut(np.maximum(np.abs(frame)-.0005,.0110-ax))
    c.cut(np.maximum(np.maximum(np.abs((d/.0060)%1-.5)*.0060-.0009,.0345-a),np.maximum(a-.046,c.y-.010)))
    c.add(np.maximum(np.maximum(np.abs(d-c.reach+.004)-.0055,np.abs(a)-.0385),ax-.0138),"magazine",.001)
    return c


QBZ_MAGAZINE = ((-200,24),(-202,2),(-207,-26),(-217,-52),(-232,-78),(-258,-101)),((-126,24),(-127,-10),(-136,-42),(-152,-74),(-171,-106),(-193,-141))


def qbz191(c):
    """QBZ-191: 5.8 x 42 mm, 368 mm barrel, its stock drawn out over a plate
    carrier, with the 3x prism sight."""
    p,ax = c.p,np.abs(c.x)
    qbz_receiver(c)
    rail(c,.0900,-.400,-.050,"receiver")
    qbz_handguard(c)
    # Barrel, the bayonet lug, and the gas block with its regulator.
    c.add(rod(p,(0,BORE,-.545),(0,BORE,-.400),.0078),"steel")
    c.add(rod(p,(0,BORE,-.440),(0,BORE,-.410),.0115,edge=.001),"black")
    c.add(plate(p,mm((-456,70),(-440,70),(-440,46),(-444,39),(-452,39),(-456,46)),.0078,.0015),"black",.001)
    c.add(plate(p,mm((-442,57),(-412,57),(-412,85),(-438,85),(-442,81)),.0100,.0025),"black",.001)
    c.add(rod(p,(0,.0790,-.449),(0,.0790,-.410),.0082,edge=.001),"black")
    c.add(np.hypot(np.hypot((c.y-.0800)/1.35,c.z+.4470)-.0062,c.x*.55)-.0018,"steel")
    qbz_flash_hider(c,-.611,-.540)
    qbz_stock(c)
    # Folding front sight, down on the rail.
    c.add(slab(p,(0,.0945,-.3800),(.0112,.0055,.0170),.0018),"black")
    if not c.plain:
        c.add(rod(p,(-.0145,.0950,-.3690),(.0145,.0950,-.3690),.0042),"steel")
        c.add(slab(p,(0,.1010,-.3830),(.0040,.0030,.0110),.0010),"black")
        c.cut(np.maximum(np.abs(ax-.0062)-.0008,np.maximum(.0965-c.y,np.abs(c.z+.3830)-.012)))
        c.add(np.hypot(np.hypot((c.y-.0360)/1.2,c.z+.4490)-.0050,c.x)-.0015,"steel")
    qbz_optic(c)
    well(c,-.2006,-.1254,.0130,.0520,.0123,0.)
    if c.plain:
        return c
    from kit import strap
    c.add(np.hypot(np.hypot((c.y-.0500)/2.2,c.z-.0230)-.0060,c.x+.0195)-.0017,"steel")
    line = SLINGS["CN Rifle"]
    c.add(strap(p,line,.0300,.0024,(-1,0,0)),"sling")
    return c


def qbz_outline(part):
    """The same rifle in a few blocks: short, with its boxed sight standing up."""
    part.pipe((0,BORE,-.418),(0,BORE,-.611),.0115,"weapon",n=6)
    for y0,y1,z0,z1,half in ((.024,.094,-.418,.012,.0215),(-.020,.076,.012,.245,.0165),(.100,.150,-.156,-.010,.0215)):
        part.block((0,(y0+y1)/2,(z0+z1)/2),(half*2,y1-y0,z1-z0),"weapon")


# ---------------------------------------------------------------- QJB-201

QJB = .074          # Its bore over the hand.


def _qjb(px,py):
    """A level photograph at 3.03 px to the millimetre."""
    return .0304-(px-100)/3030,QJB+(192-py)/3030


def qjb_optic(c):
    """The gun's own prism scope: a round body on a tall clamp between a plain
    objective and a wide eyecup, with a capped drum on top and one beside it."""
    p,b = c.p,QJB+.0600
    out = np.hypot(c.x,c.y-b)
    c.add(rod(p,(0,b,-.0980),(0,b,-.0280),.0195,edge=.0012),"sight")
    c.add(rod(p,(0,b,-.0420),(0,b,-.0060),.0180,.0225),"sight",.002)
    c.add(ellipsoid(p,(0,b,.0080),(.0240,.0240,.0260)),"sight",.003)
    c.add(rod(p,(0,b,.0200),(0,b,.0560),.0200,.0185),"sight",.002)
    c.add(rod(p,(0,b,.0520),(0,b,.0740),.0225,.0262,.0020),"rubber")
    c.add(rod(p,(0,b+.0180,.0080),(0,b+.0470,.0080),.0150,edge=.0012),"black")
    c.add(rod(p,(.0180,b,.0080),(.0370,b,.0080),.0145,edge=.0012),"black")
    c.add(rod(p,(-.0180,b,.0080),(-.0290,b,.0080),.0125,edge=.0012),"black")
    # Its clamp on the receiver's rail and the foot under the objective.
    c.add(slab(p,(0,b-.0290,-.0220),(.0120,.0160,.0270),.0030),"sight",.003)
    c.add(slab(p,(0,QJB+.0200,-.0220),(.0178,.0065,.0300),.0020),"sight",.001)
    c.add(slab(p,(0,b-.0270,-.0760),(.0085,.0165,.0110),.0030,turned("x",-16)),"sight",.002)
    if c.plain:
        return c
    c.cut(rod(p,(0,b,-.1040),(0,b,-.0880),.0170),material="lens")
    c.cut(rod(p,(0,b,.0680),(0,b,.0820),.0190),material="lens")
    for z in (-.0860,-.0340,.0420,.0480):
        c.cut(np.maximum(np.abs(c.z-z)-.0007,np.abs(c.d)-.0009)+np.maximum(0,.0150-out))
    for q,t,top in ((np.hypot(c.x,c.z-.0080),np.arctan2(c.z-.0080,c.x),b+.0300-c.y),(np.hypot(c.y-b,c.z-.0080),np.arctan2(c.z-.0080,c.y-b),.0260-c.x)):
        c.cut(np.maximum(np.maximum(np.abs((t*16/2/pi)%1-.5)*.0056-.0011,np.abs(q-.0148)-.0012),top))
    # The range table engraved on the right and two throw levers.
    c.cut(np.maximum(np.abs(slab(p,(.0200,b+.0010,-.0360),(.0100,.0062,.0105),.0012))-.0005,.0150-c.x))
    for z in (-.0400,-.0060):
        c.add(slab(p,(.0205,QJB+.0190,z),(.0032,.0045,.0085),.0015),"black")
        pin(c,z,QJB+.0190,.0036,.0195,"steel")
    return c


def qjb201(c):
    """QJB-201 squad machine gun: 5.8 x 42 mm from a belt or from the rifle's own
    magazine, its skeleton butt drawn out on two bars, 970 mm long."""
    P,p,B = _qjb,c.p,QJB
    ax = np.abs(c.x)
    # Barrel and flash hider over the gas cylinder, and the block that joins them.
    c.add(rod(p,(0,B,-.672),(0,B,-.2600),.0088),"steel")
    qbz_flash_hider(c,-.725,-.667,B)
    y = B-.0307
    c.add(rod(p,(0,y,-.5560),(0,y,-.4300),.0098),"steel")
    c.add(rod(p,(0,y,-.5740),(0,y,-.5540),.0066,edge=.001),"black")
    c.add(rod(p,(0,y,-.5580),(0,y,-.5440),.0122,edge=.001),"black",.001)
    c.add(rod(p,(0,B,-.5540),(0,B,-.5180),.0132,edge=.001),"black",.001)
    c.add(slab(p,(0,B-.0160,-.5380),(.0078,.0180,.0130),.0022),"black",.002)
    # The front sight is folded down along the barrel.
    c.add(slab(p,(0,B+.0150,-.5340),(.0100,.0060,.0150),.0018),"black",.001)
    c.add(slab(p,(0,B+.0150,-.4960),(.0080,.0040,.0260),.0014),"black",.0006)
    # The bipod's collar. Its legs are a piece of their own.
    c.add(rod(p,(0,y,-.4790),(0,y,-.4610),.0132,edge=.001),"black")
    c.add(slab(p,(0,.0245,-.4700),(.0140,.0110,.0085),.0025),"black",.002)
    # Sheet steel round the cylinder, ribbed fore-end, vented shield above both.
    c.add(plate(p,[P(1290,203),P(1540,206),P(1578,252),P(1574,330),P(1480,338),P(1290,338)],.0200,.0030),"receiver")
    fore = np.maximum(plate(p,[P(1036,204),P(1302,204),P(1302,341),P(1036,344)],.0232,.0030),
                      np.hypot(np.maximum(ax-.0102,0),np.maximum(.0405-c.y,0)*.80)-.0130)
    c.add(fore,"polymer",.0006)
    z0,z1 = P(1545,0)[0],P(1030,0)[0]
    over = np.hypot(c.x,(c.y-B+.0040)*1.04)
    c.add(np.maximum(np.maximum(over-.0190,B-.0050-c.y),np.abs(c.z-(z0+z1)/2)-(z1-z0)/2),"receiver")
    # Receiver, trigger housing, and the feed cover with its deep front.
    body = [P(96,262),P(140,202),P(212,153),P(985,153),P(1030,186),P(1030,342),P(700,354),P(96,354)]
    c.add(np.maximum(plate(p,body,.0232,.0025),ax+np.maximum(0,c.y-B-.0060)*.5-.0232),"receiver")
    c.add(plate(p,[P(96,330),P(770,330),P(770,372),P(740,386),P(180,386),P(120,374),P(92,346)],.0170,.0025),"receiver",.001)
    c.add(plate(p,[P(760,330),P(1030,330),P(1030,352),P(1010,361),P(790,361),P(760,350)],.0215,.0030),"receiver",.001)
    cover = [P(528,214),P(528,160),P(533,124),P(575,106),P(872,105),P(906,124),P(960,166),P(905,262),P(893,290),P(752,290),P(752,214)]
    c.add(np.maximum(plate(p,cover,.0258,.0030),ax+np.maximum(0,c.y-B-.0120)*.75-.0258),"receiver",.0008)
    c.add(slab(p,(0,.0125,-.1745),(.0208,.0060,.0340),.0020),"receiver",.001)
    c.add(np.maximum(slab(p,(0,B-.0045,-.1745),(.0310,.0032,.0340),.0014),c.x),"black")
    rail(c,B+.0180,P(528,0)[0],-.0060,"receiver")
    c.add(slab(p,(.0290,.0280,-.1630),(.0085,.0052,.0075),.0022),"black",.001)
    # Grip and trigger.
    grip = mm((-58,16),(-8,16),(-6,-8),(3,-34),(12,-62),(19,-84),(24,-90),(22,-96),(-27,-104),(-33,-100),(-32,-92),(-40,-56),(-47,-22),(-58,2))
    pistol_grip(c,grip,.0150,"polymer",False)
    c.add(path(p,((0,.014,-.0775),(0,.006,-.0768),(0,-.003,-.0790),(0,-.011,-.0835)),(.0036,.0033,.0029,.0023)),"steel")
    c.add(path(p*np.array((.45,1,1)),((0,.012,-.1165),(0,-.006,-.1135),(0,-.0165,-.1020),(0,-.0185,-.0720),(0,-.0145,-.0560),(0,-.0040,-.0500)),[.0025]*6,.002),"receiver")
    c.add(plate(p,mm((-131,12),(-121,12),(-117,-6),(-116,-22),(-120,-27),(-125,-23),(-128,-6)),.0055,.0015),"black")
    # Two bars out of the back plate into a skeleton butt.
    c.add(slab(p,(0,B-.0215,.0200),(.0196,.0240,.0110),.0045),"black",.002)
    c.add(rod(p,(0,B-.0115,.0100),(0,B-.0115,.1400),.0108),"receiver")
    c.add(slab(p,(0,B-.0340,.0750),(.0078,.0085,.0650),.0022),"receiver")
    c.add(slab(p,(0,B-.0240,.0750),(.0040,.0060,.0650),.0010),"receiver")
    butt = [(.1200,.0735),(.2360,.0750),(.2440,.0715),(.2470,.0630),(.2395,.0180),(.2295,-.0225),(.2245,-.0300),(.2065,-.0310),(.1990,-.0255),(.1180,.0275),(.1130,.0340),(.1190,.0410)]
    c.add(plate(p,butt,.0168,.0050),"polymer")
    c.add(plate(p,[(.2290,.0745),(.2440,.0725),(.2475,.0640),(.2400,.0180),(.2300,-.0230),(.2250,-.0305),(.2130,-.0310),(.2240,.0180)],.0180,.0040),"rubber")
    c.cut(plate(p,[(.2100,.0320),(.1610,.0300),(.1560,.0230),(.2030,-.0130),(.2100,-.0110),(.2160,.0180)],.05,.0040))
    qjb_optic(c)
    if c.plain:
        return c
    # Three rows of slots on each side of the shield.
    spin = np.abs(np.arctan2(c.x,c.y-B+.0040))
    for k,angle in enumerate((24,50,76)):
        dash = np.abs(((c.z-z0)/.0165+.5*(k%2))%1-.5)*.0165-.0047
        c.cut(np.maximum(np.maximum(dash,np.abs(spin-radians(angle))*.0190-.0016),np.maximum(.0150-over,np.abs(c.z-(z0+z1)/2)-(z1-z0)/2+.0080)),material="soot")
    # Slanted ribs, the clamp round the joint, the housing's bent ribs and hook.
    slant = np.abs(((c.z+.35*c.y)/.0056)%1-.5)*.0056-.0012
    c.cut(np.maximum(np.maximum(slant,np.abs(fore)-.0018),np.maximum(np.abs(c.z-P(1155,0)[0])-.0330,np.abs(c.y-.0400)-.0110)))
    c.coat(np.maximum(np.maximum(np.abs(c.z-P(1031,0)[0])-.0026,B-.0040-c.y+.002),np.abs(c.d)-.004),.0016,"black")
    c.coat(np.maximum(np.maximum(np.abs(c.z-P(1031,0)[0])-.0026,c.y-B+.0040),np.abs(c.d)-.004),.0016,"black")
    side = np.stack((ax,c.y,c.z),1)
    for a,b in ((P(1325,284),P(1392,240)),(P(1400,284),P(1505,262))):
        c.add(capsule(side,(.0196,a[1],a[0]),(.0196,b[1],b[0]),.0017),"receiver",.0010)
    for q in ((1345,226),(1470,222),(1330,300),(1550,300)):
        pin(c,*P(*q),.0018,.0200,"steel",.0007)
    pin(c,*P(1278,226),.0042,.0232,"black",.0010)
    c.add(plate(p,[P(1425,334),P(1480,334),P(1474,362),P(1455,352)],.0050,.0010),"black")
    # Sight block: the ears of the hinge and the leaf's own post.
    pin(c,-.5230,B+.0180,.0030,.0108,"steel",.0012)
    c.cut(np.maximum(np.abs(ax-.0050)-.0008,np.maximum(B+.0165-c.y,np.abs(c.z+.4960)-.0230)))
    c.add(np.hypot(np.hypot((c.y-y-.0010)/1.2,c.z+.5650)-.0052,c.x)-.0015,"steel")
    # Receiver: pressed panels, the long rib, seams, rivets and the port.
    for a,b in ((228,340),(365,492)):
        face = plate(p,[P(a,186),P(b,186),P(b,226),P(a,226)],.05,.0020)
        c.coat(np.maximum(face,.0180-ax),.0010,"receiver",.0010)
    c.coat(np.maximum(plate(p,[P(142,262),P(530,262),P(530,300),P(142,300)],.05,.0015),.0200-ax),.0018,"receiver",.0010)
    for py,a,b in ((240,142,526),(320,110,750)):
        c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,py)[1])-.0007,.0218-ax),np.abs(c.z-(P(a,0)[0]+P(b,0)[0])/2)-(b-a)/6060))
    c.cut(np.maximum(np.abs(c.z-P(752,0)[0])-.0006,np.maximum(.0240-ax,np.abs(c.y-B-.0050)-.0330)))
    for q,r in (((786,214),.0044),((870,210),.0044)):
        pin(c,*P(*q),r,.0258,"bright",.0008)
        c.cut(rod(p,(-.0270,P(*q)[1],P(*q)[0]),(.0270,P(*q)[1],P(*q)[0]),.0020)+np.maximum(0,.0256-ax)*9,material="soot")
    right = np.maximum(0,.0150-c.x)*9
    c.cut(np.maximum(np.abs(c.z-P(646,0)[0])-.0250,np.abs(c.y-P(0,231)[1])-.0062)+right,material="soot")
    c.cut(np.maximum(np.abs(c.z-P(590,0)[0])-.0160,np.abs(c.y-P(0,180)[1])-.0058)+np.maximum(0,.0170-c.x)*9,material="steel")
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0280)-.0030,np.abs(c.z+.1900)-.0340),.0212-c.x),material="soot")
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1745)-.0310,np.abs(c.y-B-.0050)-.0070),c.x+.0110),material="soot")
    # Housing: pins, the selector and the number plate.
    for z,y_,r in ((.0170,.0290,.0044),(-.0300,.0210,.0034),(-.1010,.0220,.0034)):
        pin(c,z,y_,r,.0172,"black" if r>.004 else "steel")
    for s in (-1,1):
        c.add(rod(p,(s*.015,.0245,-.0560),(s*.0200,.0245,-.0560),.0066),"black")
        c.add(slab(p,(s*.0210,.0262,-.0495),(.0020,.0030,.0110),.0014,turned("x",14)),"black",.001)
    c.cut(np.maximum(np.abs(polygon(c.z,c.y,mm((-128,16),(-112,16),(-112,28),(-128,28)))+.0010)-.0004,.0162-ax))
    # Grip: ribs down its front half and a rolled foot.
    edge = polygon(c.z,c.y,grip)
    run = c.y+.18*(c.z+.010)
    c.cut(np.maximum(np.maximum(np.abs((run/.0052)%1-.5)*.0052-.0011,np.abs(edge)-.0060),np.maximum(np.abs(c.y+.0400)-.0360,c.z+.0180-.24*(-c.y-.0300))))
    c.cut(np.maximum(np.maximum(np.abs(c.y+.0880-.12*c.z)-.0008,np.abs(c.d)-.0010),c.y+.05))
    # Butt: the sleeve's seam, ribs across the pad and the catch under the bar.
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0440)-.0007,.0150-ax),np.abs(c.z-.1720)-.0500))
    c.cut(np.maximum(np.maximum(np.abs((c.y/.0090)%1-.5)*.0090-.0012,.2320-.14*np.maximum(0,.0600-c.y)-c.z),np.abs(c.d)-.0012))
    c.add(slab(p,(0,.0290,.1500),(.0070,.0045,.0120),.0015),"black")
    return c


def qjb_leg(c):
    """The right leg of its bipod folded back under the housing: a tube that
    slides out of itself, on a ribbed shoe."""
    p = c.p
    c.add(slab(p,(0,0,.0010),(.0050,.0072,.0085),.0022),"black")
    c.add(rod(p,(0,0,0),(-.0005,-.0003,.1180),.0060),"receiver",.0006)
    c.add(rod(p,(-.0004,-.0002,.0980),(-.0005,-.0003,.1200),.0076,edge=.0010),"black",.0006)
    c.add(rod(p,(-.0005,-.0003,.1180),(-.0005,-.0005,.1300),.0056),"receiver")
    c.add(slab(p,(-.0005,-.0006,.1310),(.0080,.0082,.0085),.0026),"rubber",.001)
    if c.plain:
        return c
    c.add(slab(p,(.0068,0,.1080),(.0030,.0032,.0050),.0012),"steel")
    c.cut(np.maximum(np.maximum(np.abs((c.z/.0042)%1-.5)*.0042-.0008,.1245-c.z),np.abs(c.d)-.0010))
    c.add(rod(p,(-.0066,0,.0010),(.0066,0,.0010),.0030),"steel")
    return c


def belt_drum(c,at=(0,0,0)):
    """A hundred linked 5.8 mm rounds in a half-round pouch: a stiff lid, bound
    rims and a broad band of webbing round its wall. It lies across the bore."""
    p = c.p
    x,y,z = (p-np.asarray(at,float)).T
    out = np.where(y>0,np.abs(x),np.hypot(x,y))
    def shell(r,top,half,e):
        u,v = np.maximum(out-r,y-top)+e,np.abs(z)-half+e
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-e
    soft = 0 if c.plain else .0015*noise(p,30,171,2)+.0005*noise(p,90,172,2)
    c.add(np.maximum(shell(.0600,.0520,.0325,.0110)-.0040*np.clip(1-(x*x+y*y)/.0034,0,1)-soft,y-.0310),"gear")
    c.add(np.maximum(shell(.0615,.0690,.0350,.0080),.0300-y),"black",.001)
    if c.plain:
        return c
    under = np.maximum(np.abs(c.d)-.012,y-.0290)
    c.coat(np.maximum(np.maximum(np.abs(z)-.0125,.0500-out),under),.0018,"web")
    c.coat(np.maximum(np.maximum(np.abs(np.abs(z)-.0290)-.0026,.0520-out),under),.0014,"trim")
    c.coat(np.maximum(np.abs(y-.0230)-.0062,np.abs(c.d)-.012),.0012,"web")
    c.cut(np.maximum(np.abs(y-.0480)-.0007,np.abs(c.d)-.0010))
    for s in (-1,1):
        for k in (-.0150,.0150):
            a = np.asarray(at,float)+(s*.0590,.0230,k)
            c.add(rod(p,a,a+(s*.0045,0,0),.0042,edge=.0012),"black")
    return c


def qjb_belt(c):
    """The pouch hung under the gun, and the end of its belt climbing out of the
    lid to the feed tray on the left."""
    B = QJB
    belt_drum(c,(.0040,-.0600,-.1745))
    c.add(slab(c.p,(0,.0125,-.1745),(.0190,.0060,.0280),.0020),"black",.001)
    line = [(-.0220,B+.0055),(-.0360,B+.0050),(-.0450,B-.0050),(-.0470,B-.0270),(-.0440,B-.0490),(-.0370,B-.0680)]
    return rounds(c,line,.0120,-.2035,.0158,.0422,.0052)


# -------------------------------------------------------------------- RPD

RPD = .066          # Its bore over the hand.


def _rpd(px,py,true=False):
    """A level photograph of its right side, whose scale grows toward the
    muzzle. The receiver is drawn 62 mm short between trigger and feed and the
    barrel as much longer, so that the left hand closes on the wooden grip."""
    t = 1+9.64e-5*px
    z = (.0007484*px-.410984)/t
    if not true:
        z = float(np.interp(z,(-1,.0162,.1777,.4144,.7920),(-1,.0162,.1157,.3524,.7920)))
    return -z,RPD+(214+.0117*(px-1180)-py)*.000788/t**2


def curve(t,line):
    """A smooth run through (position, value) pairs, held at both ends."""
    from scipy.interpolate import PchipInterpolator
    at,value = np.asarray(line,float).T
    return PchipInterpolator(at,value)(np.clip(t,at[0],at[-1]))


def rpd_grip(c):
    """The waisted fore-end: two halves of birch screwed together round the
    gas cylinder, high at both ends, with a long flat let into each side."""
    u = -(c.z+.2249)/.1229
    top = curve(u,((0,.0820),(.07,.0925),(.16,.0953),(.25,.0915),(.36,.0848),(.50,.0815),(.66,.0800),(.78,.0835),(.87,.0905),(.94,.0953),(1,.0880)))
    low = curve(u,((0,.0190),(.06,.0085),(.15,.0040),(.27,.0085),(.40,.0145),(.55,.0157),(.72,.0150),(.84,.0100),(.93,.0050),(1,.0110)))
    half = curve(u,((0,.0252),(.12,.0264),(.50,.0222),(.88,.0264),(1,.0252)))
    r,e = .0135,.0045
    a,b = np.abs(c.x)-half+r,np.maximum(c.y-top,low-c.y)*.92+r
    side = np.hypot(np.maximum(a,0),np.maximum(b,0))+np.minimum(np.maximum(a,b),0)-r
    ends = np.abs(c.z+.28635)-.06145
    wood = np.hypot(np.maximum(side+e,0),np.maximum(ends+e,0))+np.minimum(np.maximum(side,ends)+e,0)-e
    c.add(wood,"wood")
    # Steel plates close both ends.
    c.add(np.maximum(side+.0030,np.abs(ends+.0002)-.0014),"black")
    if c.plain:
        return
    flat = np.hypot(np.maximum(np.abs(c.z+.2814)-.0315,0),c.y-.0542)-.0088
    c.cut(np.maximum(flat,half-.0014-np.abs(c.x)),.0008)
    c.cut(np.maximum(np.maximum(np.abs(c.x)-.0003,np.abs(wood)-.0006),.055-c.y))
    for px,py in ((992,175),(1143,177),(975,270),(1126,272)):
        z,y = _rpd(px,py)
        c.cut(np.maximum(np.hypot(c.z-z,c.y-y)-.0034,np.abs(wood)-.0012),material="steel")
        c.cut(np.maximum(np.maximum(np.abs(c.z-z+.4*(c.y-y))-.0005,np.hypot(c.z-z,c.y-y)-.0032),np.abs(wood)-.0022))


def rpd_sight(c):
    """The tangent sight on the feed cover: a ramp, its long leaf, a slider
    with two catches and the drum that sets it off to a side."""
    p = c.p
    c.add(plate(p,[(-.1960,.0960),(-.1900,.1030),(-.1350,.1065),(-.1225,.1050),(-.1225,.0960)],.0098,.0014),"black",.0008)
    c.add(plate(p,[(-.1885,.1015),(-.1880,.1050),(-.1290,.1112),(-.1235,.1166),(-.1203,.1166),(-.1203,.1070)],.0072,.0009),"steel")
    c.add(rod(p,(-.0145,.1090,-.1272),(.0145,.1090,-.1272),.0050,edge=.0008),"black")
    c.add(slab(p,(0,.1082,-.1530),(.0112,.0040,.0062),.0012),"black")
    c.add(rod(p,(-.0115,.1035,-.1840),(.0115,.1035,-.1840),.0036),"black")
    if c.plain:
        return
    for s in (-1,1):
        c.add(slab(p,(s*.0118,.1085,-.1530),(.0018,.0026,.0040),.0008),"steel")
        spin,out = np.arctan2(c.y-.1090,c.z+.1272),np.hypot(c.y-.1090,c.z+.1272)
        c.cut(np.maximum(np.maximum(np.abs((spin*14/2/pi)%1-.5)*.0022-.0004,np.abs(out-.0050)-.0006),np.abs(s*c.x-.0120)-.0032))
    leaf = np.maximum(np.maximum(np.abs(c.z+.1590)-.0240,np.abs(c.y-.1080-.105*(c.z+.1590))-.0018),np.abs(np.abs(c.x)-.0060)-.0016)
    c.cut(np.maximum(np.maximum(np.abs(((c.z+.1880)/.0055)%1-.5)*.0055-.0004,np.abs(c.d)-.0006),leaf))
    c.cut(plate(p,[(-.13,.1140),(-.11,.1140),(-.11,.1180),(-.13,.1180)],.0009,.0002))


def rpd(c):
    """RPD: 7.62 x 39 mm from a hundred-round drum, a 520 mm barrel over its gas
    cylinder, 1,037 mm long, with butt, grip and waisted fore-end of birch."""
    from kit import strap
    p,B = c.p,RPD
    G = lambda px,py:_rpd(px,py,True)
    ax,y = np.abs(c.x),B-.0195
    # Barrel over gas cylinder, and the three clamps that hold them together.
    c.add(rod(p,(0,B,-.7830),(0,B,-.3400),.0098),"steel")
    c.add(rod(p,(0,B,-.7920),(0,B,-.7806),.0107,edge=.0006),"black")
    c.add(rod(p,(0,y,-.5480),(0,y,-.3400),.0085),"steel")
    both = np.hypot(c.x,c.y-np.clip(c.y,y,B))
    for z,half,r in ((-.3570,.0124,.0126),(-.4643,.0108,.0120),(-.5366,.0184,.0128)):
        c.add(np.maximum(both-r,np.abs(c.z-z)-half),"black",.0006)
        c.add(slab(p,(0,B+r,z),(.0062,.0022,half*.86),.0010),"black")
    c.add(rod(p,(-.0165,y+.0004,-.5359),(.0185,y+.0004,-.5359),.0086,edge=.0010),"black")
    # Front sight on its band: a tall block, two ears bent in over the post.
    c.add(rod(p,(0,B,-.7853),(0,B,-.7551),.0126,edge=.0010),"black")
    c.add(plate(p,mm((-783,70),(-757,70),(-757,98),(-760,103),(-780,103),(-783,96)),.0080,.0016),"black",.001)
    ears = plate(p,mm((-780,98),(-760,98),(-759,113),(-763,122.5),(-777,122.5),(-781,112)),.0100,.0022)
    c.add(ears,"black",.001)
    # The bipod's band under it and the head both legs are bolted to.
    c.add(rod(p,(0,B,-.7540),(0,B,-.7213),.0128,edge=.0010),"black")
    c.add(slab(p,(0,.0480,-.7385),(.0080,.0140,.0140),.0025),"black",.002)
    c.add(slab(p,(0,.0320,-.7385),(.0058,.0100,.0190),.0025),"black",.001)
    rpd_grip(c)
    # Receiver under a rounded cover, the lower half drawn in.
    r = .0150
    arch = np.maximum(np.hypot(np.maximum(ax-.0188+r,0),np.maximum(c.y-.0914+r,0))-r,-1)
    c.add(np.maximum(plate(p,mm((-228,40),(-9,40),(-9,95),(-120,95),(-204,95),(-212,79.5),(-228,79.5)),.0188,.0012),arch),"receiver")
    c.add(plate(p,mm((-228,23.5),(-92,23.5),(-92,43),(-228,43)),.0160,.0020),"receiver",.0008)
    # Feed cover, its catch in front, and the lip the belt climbs over.
    lid = np.maximum(plate(p,mm((-205,68),(-116,68),(-116,94),(-121,99),(-196,99),(-205,92)),.0218,.0016),
                     np.hypot(np.maximum(ax-.0218+.0100,0),np.maximum(c.y-.0990+.0100,0))-.0100)
    c.add(lid,"receiver",.0008)
    c.add(plate(p,mm((-226,76),(-203,76),(-203,92),(-214,96.5),(-221,95),(-226,88)),.0098,.0016),"black",.0008)
    c.add(strap(p,((-.0180,.0615,-.1720),(-.0290,.0585,-.1720),(-.0355,.0480,-.1720),(-.0375,.0300,-.1720),(-.0372,.0085,-.1720)),.0660,.0036,((-.3,1,0),(-.8,.7,0),(-1,.2,0),(-1,0,0)),.0010),"receiver",.0006)
    rpd_sight(c)
    # The rail a drum slides onto.
    c.add(plate(p,mm((-200,25),(-200,7.5),(-129,6),(-124,9.5),(-141,17),(-143,25)),.0135,.0014),"black",.0008)
    c.add(slab(p,(0,.0072,-.1650),(.0178,.0018,.0345),.0008),"black")
    # Charging handle, folded forward along the right side.
    c.add(capsule(p,(.0170,.0600,-.1080),(.0335,.0600,-.1100),.0040),"steel")
    c.add(ellipsoid(p,(.0345,.0600,-.1105),(.0058,.0062,.0062)),"steel",.002)
    # Trigger frame, trigger and guard.
    c.add(plate(p,[G(562,243),G(748,243),G(748,270),G(735,280),G(575,280),G(562,268)],.0156,.0020),"receiver",.0006)
    c.add(path(p,((0,.0190,-.0745),(0,.0105,-.0740),(0,.0020,-.0765),(0,-.0055,-.0828)),(.0036,.0033,.0029,.0023)),"steel")
    c.add(path(p*np.array((.45,1,1)),bent(((0,.0180,-.1180),(0,.0060,-.1168),(0,-.0055,-.1105),(0,-.0108,-.0985),(0,-.0100,-.0700),(0,-.0060,-.0590)),13),[.0026]*13,.002),"receiver")
    # Grip, the steel tang behind the receiver and the deep-bellied butt.
    grip = [G(*q) for q in ((575,262),(624,262),(634,290),(637,307),(620,330),(617,343),(602,377),(600,403),(592,415),(570,417),(533,400),(523,390),(527,377),(550,327))]
    pistol_grip(c,grip,.0152,"wood",False)
    tang = plate(p,[G(*q) for q in ((576,170),(563,179),(548,193),(525,206),(502,212),(482,215),(482,289),(500,285),(530,279),(576,271))],.0176,.0060)
    c.add(tang,"receiver",.0010)
    line = [G(*q) for q in ((486,214.5),(420,217),(340,220),(255,223.5),(245,228),(239,250),(236.7,267),(228.3,317),(218,365),(215,381),(219,392),(232,403),
                            (250,405.5),(300,404.5),(347,403.5),(366,397),(379,386),(387,371),(396.7,352),(414,331),(449,309.5),(486,289.5))]
    half = np.interp(c.z,(.046,.120,.245),(.0172,.0190,.0208))
    u,v,e = polygon(c.z,c.y,line)+.0115,ax-half+.0115,.0115
    butt = np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-e
    c.add(butt,"wood")
    rear = np.interp(c.y,(-.0719,.0487),(.2450,.2231))
    c.add(np.maximum(butt-.0008,rear-.0030-c.z),"steel")
    if c.plain:
        return c
    # The bore, the thread, notches round the regulator and the post.
    c.cut(rod(p,(0,B,-.80),(0,B,-.770),.0044),material="soot")
    c.cut(np.maximum(np.abs(c.z+.7796)-.0007,.0094-np.hypot(c.x,c.y-B)))
    c.cut(np.maximum(ears-.004,np.maximum(ax-.0066,.1040-c.y)))
    c.cut(np.maximum(np.maximum(ears-.004,ax-.0040),np.abs(c.y-.1120)-.0052+.0*c.z)+np.maximum(0,np.abs(c.z+.7700)-.02))
    c.add(rod(p,(0,.0980,-.7700),(0,.1180,-.7700),.0012),"steel")
    pin(c,-.7755,.0870,.0036,.0080,"steel",.0030)
    spin = np.arctan2(c.y-y,c.z+.5359)
    c.cut(np.maximum(np.maximum(np.abs((spin*6/2/pi)%1-.5)*.0088-.0016,.0060-np.hypot(c.y-y,c.z+.5359)),np.maximum(np.abs(c.z+.5359)-.0100,.0142-ax)))
    for z in (-.7455,-.7300):
        pin(c,z,.0520,.0024,.0124,"steel")
    for z,h in ((-.3570,.0124),(-.4643,.0108),(-.5366,.0184)):
        c.cut(np.maximum(np.maximum(np.abs(np.abs(c.z-z)-h*.62)-.0006,B+.0100-c.y),np.abs(c.d)-.0008))
        pin(c,z+h*.5,y+.0100,.0018,.0120,"steel",.0005)
    c.add(np.hypot(np.hypot((c.y-y+.0170)/1.3,c.z+.4643)-.0062,c.x+.0100)-.0016,"steel")
    # The cover stands proud of the body below it, with a plate riveted behind.
    c.coat(np.maximum(np.maximum(.0762-c.y,np.abs(c.z+.0650)-.0520),np.abs(c.d)-.003),.0009,"receiver")
    c.coat(np.maximum(np.maximum(.0752-c.y,np.abs(c.z+.0315)-.0148),np.abs(c.d)-.004),.0021,"receiver")
    for z,x in ((-.0235,.0090),(-.0235,-.0090),(-.0395,.0090),(-.0395,-.0090)):
        c.add(rod(p,(x,.0900,z),(x,.0941,z),.0020,edge=.0006),"steel")
    left = np.maximum(0,c.x+.0120)*9
    c.coat(np.maximum(np.maximum(np.abs(c.y-.0680)-.0032,np.abs(c.z+.0800)-.0360),np.abs(c.d)-.003)+left,.0022,"receiver",.0014)
    right = np.maximum(0,.0130-c.x)*9
    c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.z+.0680)-.0390,0),c.y-.0600)-.0022,.0172-c.x),material="soot")
    c.cut(np.maximum(np.abs(np.hypot(c.z+.1023,c.y-.0705)-.0036)-.0007,.0180-c.x),material="soot")
    c.cut(np.maximum(np.abs(c.z+.1120)-.0005,np.abs(c.d)-.0007)+np.maximum(0,c.y-.0760)*9+right)
    for z,y_,q in ((-.0190,.0685,.0046),(-.0165,.0300,.0036),(-.1030,.0310,.0028),(-.2160,.0600,.0026)):
        pin(c,z,y_,q,.0186 if y_>.04 else .0158,"steel",.0008)
    # Feed cover: ports for links on the right and rounds on the left, seams.
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1621)-.0195,np.abs(c.y-.0832)-.0070),.0130-c.x),material="soot")
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1720)-.0300,np.abs(c.y-.0715)-.0080),c.x+.0120),material="soot")
    c.coat(np.maximum(np.maximum(np.abs(c.z+.1600)-.0290,np.abs(c.y-.0722)-.0024),np.abs(c.d)-.003)+right,.0018,"receiver")
    c.cut(np.maximum(np.maximum(np.abs(c.y-.0690)-.0006,.0170-ax),np.abs(c.z+.1600)-.0440))
    pin(c,-.2125,.0850,.0032,.0100,"steel",.0020)
    c.cut(np.maximum(np.abs(c.z+.2035)-.0006,np.maximum(.0090-ax,.0780-c.y)+np.maximum(0,np.abs(c.d)-.001)))
    # Safety beside the trigger, frame pins.
    c.add(plate(p,[G(633,247),G(645,243),G(650,251),G(681,250),G(681,258),G(648,260),G(636,262)],.0014,.0006,.0166),"black")
    for q in ((590,262),(702,262),(728,258)):
        pin(c,*G(*q),.0026,.0156,"steel",.0007)
    # Furniture: screws, the joint in the grip, the sling's iron and the disc.
    pin(c,*G(572,335),.0032,.0150,"steel",.0003)
    for q in ((385,265),(418,266.7)):
        pin(c,*G(*q),.0030,.0186,"steel",.0002)
    c.cut(np.maximum(np.abs(np.hypot(c.z-G(322,277)[0],c.y-G(322,277)[1])-.0092)-.0005,np.abs(butt)-.0010))
    pin(c,*G(495,275),.0030,.0172,"steel",.0008)
    c.add(slab(p,(-.0190,.0080,.2120),(.0024,.0100,.0190),.0012),"steel")
    c.add(np.hypot(np.hypot((c.y-.0060)/.8,c.z-.2100)-.0125,c.x+.0225)-.0018,"steel")
    c.cut(np.maximum(np.abs(np.hypot(c.x,c.y-.0150)-.0100)-.0005,np.maximum(rear-.0020-c.z,np.abs(c.d)-.0010)))
    for y_ in (.0370,-.0600):
        c.cut(np.maximum(np.abs(np.hypot(c.x,c.y-y_)-.0036)-.0006,np.maximum(rear-.0020-c.z,np.abs(c.d)-.0010)))
    return c


def rpd_leg(c):
    """The right leg of its bipod folded back along the gas cylinder: a tube
    between a bolted cheek and a flat foot turned up at the toe."""
    p = c.p
    c.add(slab(p,(0,0,.0180),(.0048,.0095,.0260),.0030),"black",.001)
    c.add(rod(p,(0,0,.0300),(-.0010,0,.3740),.0076),"steel",.003)
    c.add(slab(p,(-.0010,-.0200,.3780),(.0098,.0360,.0030),.0018),"black",.002)
    c.add(slab(p,(-.0010,-.0535,.3720),(.0085,.0028,.0085),.0016),"black",.001)
    if c.plain:
        return c
    c.add(rod(p,(-.0068,0,0),(.0068,0,0),.0046),"steel")
    c.add(rod(p,(-.0062,0,.0330),(.0062,0,.0330),.0030),"steel")
    for z in (.0480,.3560):
        c.cut(np.maximum(np.abs(c.z-z)-.0006,np.abs(c.d)-.0008))
    c.cut(np.maximum(np.maximum(np.abs(((c.y+.0200)/.0090)%1-.5)*.0090-.0010,.3795-c.z),np.abs(c.d)-.0010))
    return c


def rpd_drum(c):
    """A hundred rounds in the pressed steel drum hung under it: rings stamped
    in both faces, ribs round the wall, a hinged door with a wire catch, and the
    end of the belt climbing over the lip to the feed."""
    from kit import cable
    p,B = c.p,RPD
    x,y,z = (p-np.array(RPD_DRUM)).T
    out,R,H,e = np.hypot(x,y),.0785,.0340,.0045
    u,v = out-R+e,np.abs(z)-H+e
    c.add(np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-e,"drum")
    c.add(slab(p,(-.0020,.0020,-.1700),(.0165,.0046,.0290),.0014),"drum",.0010)
    line = [(-.0200,B+.0050),(-.0330,B+.0035),(-.0435,B-.0070),(-.0478,B-.0250),(-.0480,B-.0480),(-.0450,B-.0750)]
    rounds(c,line,.0138,-.1995,.0165,.0387,.0057)
    if c.plain:
        return c
    near = np.abs(c.d)-.006
    # The dish of each face lies a little under its rim, with two raised rings.
    for r,w in ((.0620,.0030),(.0345,.0026)):
        c.coat(np.maximum(np.maximum(np.abs(out-r)-w,H-.0040-np.abs(z)),near),.0016,"drum",.0012)
    c.cut(np.maximum(np.maximum(np.abs(out-.0480)-.0082,H-.0008-np.abs(z)),np.abs(c.d)-.003),.0010)
    c.coat(np.maximum(np.maximum(R-.0030-out,H-.0030-np.abs(z)),near),.0010,"drum",.0006)
    spin = np.arctan2(y,x)
    wall = np.maximum(R-.0040-out,near)
    for a in (-.0120,.0120):
        c.coat(np.maximum(np.maximum(np.abs(z-a)-.0024,wall),np.abs(spin+radians(115))-1.05),.0014,"drum",.0010)
    # The door: seams across the wall, the hinge below, the catch at the left.
    for a in (-168,-62):
        c.cut(np.maximum(np.maximum(np.abs(spin-radians(a))*R-.0005,np.abs(z)-H+.0010),np.maximum(R-.0030-out,np.abs(c.d)-.0012)))
    turn = radians(-55)
    hub = np.array(RPD_DRUM)+np.array((cos(turn),sin(turn),0))*(R+.0018)
    c.add(rod(p,hub-(0,0,.0290),hub+(0,0,.0290),.0030),"drum",.0008)
    c.coat(np.maximum(np.maximum(np.abs(spin-radians(-47))*R-.0100,np.abs(z)-.0270),wall),.0014,"drum")
    for a in (-.0190,-.0063,.0063,.0190):
        turn = radians(-43)
        hub = np.array(RPD_DRUM)+np.array((cos(turn)*(R+.0010),sin(turn)*(R+.0010),a))
        c.add(ellipsoid(p,hub,(.0022,.0022,.0022)),"drum",.0004)
    turn = radians(-172)
    hub = np.array(RPD_DRUM)+np.array((cos(turn),sin(turn),0))*(R+.0022)
    c.add(slab(p,hub,(.0024,.0090,.0150),.0012,turned("z",8)),"drum")
    c.add(rod(p,hub+(-.0016,0,-.0230),hub+(-.0016,0,.0230),.0017),"steel")
    # The wire it is lifted by, folded down over the front.
    c.add(cable(p,((.0290,.0000,-.2045),(.0270,-.0250,-.2062),(.0000,-.0330,-.2064),(-.0300,-.0250,-.2062),(-.0330,.0000,-.2045)),.0016,14),"steel")
    return c


RPD_DRUM = -.0060,-.0745,-.1700     # The middle of the drum.


# What the left hand takes out of an empty weapon: a magazine, or the pouch and
# belt of a machine gun. All in the space of the Prop bone, as it sits in the
# weapon: the middle of the part the hand closes on, how many degrees its top
# leans back, where the palm lies, which way the palm and the straight fingers
# point, a spot inside the receiver where the drawn one folds away while its
# loose double is in the hand, the handle that works the bolt, and where a belt
# goes in. A magazine that hooks in at its front edge tilts out about that lug,
# its foot to the muzzle, before it comes away: `hinge`. Everything else leaves
# in one straight line: `pull`.
Feed = namedtuple("Feed","at lean palm faces fingers inside bolt tray hinge pull",defaults=(None,None,(0,-1,0)))
RIGHT,UP = (1,0,0),(0,1,0)


# A squad gun's bipod is one leg hung twice. Where the right leg is hinged on
# the gun, where its foot stands once it is down, and the stretch of the folded
# leg that slides out to reach there. A leg folded `ahead` lies under the barrel
# and points to the muzzle.
class Bipod(namedtuple("Bipod","hinge foot slide ahead",defaults=(False,))):
    @property
    def rest(self):
        """The spot between both feet that lies on whatever the gun is put on."""
        return 0,self.foot[1],self.foot[2]

    def folded(self,side):
        x,y,z = self.hinge
        return side*x,y,z

    def down(self,points,side):
        """The leg swung out and down, in the space of the Prop bone."""
        way = np.subtract(self.foot,self.hinge)
        reach = np.linalg.norm(way)
        q = np.array(points,float)*((1,-1,-1) if self.ahead else (1,1,1))
        a,b = self.slide
        q[:,2] += (reach-q[:,2].max())*np.clip((q[:,2]-a)/(b-a),0,1)
        z = way/reach
        x = np.array((-z[1],z[0],0))/np.hypot(z[0],z[1])
        q = np.asarray(self.hinge)+q@np.array((x,np.cross(z,x),z))
        return q*(side,1,1)


# What the game needs to know of a weapon, in the space of the Prop bone. `eye` is
# where the eye looks in: the middle of the eyepiece's rear rim. An open sight has
# none. There it is a spot on the line of sight as far ahead of the eye, so that an
# eye belongs 7 to 8 cm behind each. `sight` is cut open for the man who looks
# through it, `muzzle` the middle of its face, and `support` how far the left hand
# holds from where a rifleman's does.
Weapon = namedtuple("Weapon","feed eye sight muzzle bipod support",defaults=(None,)*6)
WEAPONS = {
    # M157. The size of its exit pupil at 1x is not published.
    "US Rifle":Weapon(Feed((0,-.0720,-.1570),0,(-.0128,-.0720,-.1600),RIGHT,(0,.42,-.91),(0,.0360,-.0880),(-.0235,.0650,-.2190)),
                      eye=(0,.1410,.0380), sight=Sight(.0170,.2800,.1110,CIRCLE,.0055), muzzle=(0,BORE,-.700)),
    "US Gun":Weapon(Feed((.0220,-.0660,-.1755),0,(.0120,-.1280,-.1755),UP,(.80,0,-.60),(0,.0360,-.1760),(.0360,.0590,-.1520),(-.0240,.0915,-.1755)),
                    eye=(0,.1755,-.0370), sight=Sight(.0170,.2800,.1455,CIRCLE,.0055), muzzle=(0,GUN,-.830),
                    bipod=Bipod((.0215,.0190,-.4640),(.1265,-.2400,-.5050),(.0100,.0520))),
    "RU Rifle":Weapon(Feed((0,-.0520,-.1870),19,(-.0118,-.0535,-.1830),RIGHT,(0,.38,-.93),(0,.0720,-.1650),(.0350,.0862,-.2262),hinge=(0,.0480,-.1992)),
                      eye=(0,.1500,.0450), sight=Sight((.0165,.0125),.0040,mark=BARS,at=-.1778), muzzle=(0,BORE,-.661)),
    # Its 1P78 has a published exit pupil of 6 mm.
    "RU Gun":Weapon(Feed((0,-.0800,-.1980),21,(-.0124,-.0815,-.1940),RIGHT,(0,.40,-.92),(0,.0720,-.1650),(.0350,.0862,-.2262),hinge=(0,.0480,-.2022)),
                    eye=(0,.1380,-.0130), sight=Sight(.0165,.1640,.1160,POSTS,.0030), muzzle=(0,BORE,-.815),
                    bipod=Bipod((.0112,.0385,-.7220),(.1160,-.2400,-.7450),(.0100,.2700))),
    "FT Rifle":Weapon(Feed((0,-.0530,-.2060),31,(-.0128,-.0550,-.2025),RIGHT,(0,.50,-.86),(0,.0720,-.1700),(.0350,.0862,-.2262),hinge=(0,.0480,-.2022)),
                      eye=(0,.1203,.0450), muzzle=(0,BORE,-.640+float(brake_face(BORE)))),
    "FT Light gun":Weapon(Feed((0,-.0780,-.2200),35,(-.0128,-.0800,-.2160),RIGHT,(0,.52,-.85),(0,.0720,-.1700),(.0350,.0862,-.2262),hinge=(0,.0480,-.2022)),
                          eye=(0,.1250,.0450), muzzle=(0,BORE,RPK_MUZZLE),
                          bipod=Bipod((.0112,.0385,-.7420),(.1160,-.2400,-.7650),(.0100,.2700))),
    "CN Rifle":Weapon(Feed((0,-.0560,-.1810),8,(-.0118,-.0575,-.1770),RIGHT,(0,.40,-.92),(0,.0640,-.1600),(.0330,.0600,-.1880),hinge=(0,.0400,-.2000)),
                      eye=(0,.1285,-.0100), sight=Sight(.0148,.1470,.1060,CROSS,.0055), muzzle=(0,BORE,-.611)),
    "CN Gun":Weapon(Feed((.0040,-.0600,-.1745),0,(.0040,-.1205,-.1745),UP,(.80,0,-.60),(0,.0480,-.1745),(.0340,.0280,-.1630),(-.0220,.0795,-.1745)),
                    eye=(0,.1340,.0740), sight=Sight(.0190,.1720,.1020,CROSS,.0055), muzzle=(0,QJB,-.725),
                    bipod=Bipod((.0092,.0185,-.4700),(.1180,-.2400,-.5000),(.0100,.0960))),
    "FT Gun":Weapon(Feed(RPD_DRUM,0,(-.0060,-.1530,-.1700),UP,(.80,0,-.60),(0,.0500,-.1700),(.0345,.0600,-.1105),(-.0200,.0710,-.1700)),
                    eye=(0,.1162,.0600), muzzle=(0,RPD,-.792),
                    bipod=Bipod((.0106,.0300,-.7385),(.1600,-.2400,-.7600),(.0400,.3500))),
}


WEAPON_LOOKS = {
    "receiver":Look("705f4a",.44,.12,.55,.05,.03,"a59b8b"), "can":Look("77634a",.52,.15,.45,.06,.03,"968d7d"),
    "black":Look("202123",.44,0,.40,.07,.03,"77746e"), "steel":Look("35353a",.38,.75,.5,.05,.03,"9a9894"),
    "soot":Look("121212",.85,0,0,.03), "magazine":Look("4f4838",.46,0,.3,.08), "grip":Look("6a523b",.66,0,.25,.07,.05),
    "polymer":Look("685a43",.58,0,.3,.07,.04), "rubber":Look("222120",.85,0,.1,.12), "sight":Look("5e523e",.48,0,.55,.05,.03,"8f8778"),
    "lens":Look("1a1420",.07,0,0,.01,0), "brass":Look("a8854a",.42,.6,.3,.05), "sling":Look("5a5140",.9,0,.2,.12,.1),
    "wood":Look("7d6a50",.62,0,.25,.10,.14), "park":Look("3a3c3a",.55,.25,.6,.08,.04,"8f8d88"),
    # Belts and the soft pouches they are fed from.
    "copper":Look("8f5638",.40,.55,.35,.05,.03,"b98262"), "link":Look("232426",.50,.45,.45,.06,.03,"7d7b76"),
    "bright":Look("9c9a92",.36,.75,.4,.06,.03,"c2c0ba"), "cordura":Look("76664a",.92,0,.3,.13,.10),
}


# Black plastic and phosphated steel, worn bright on the corners.
RUSSIAN_LOOKS = {**WEAPON_LOOKS,
    "receiver":Look("232426",.42,.35,.55,.05,.03,"85847f"), "polymer":Look("26272a",.56,0,.35,.07,.05),
    "magazine":Look("28292a",.50,0,.35,.08,.04), "black":Look("1d1e20",.44,.2,.5,.06,.03,"7c7a75"),
    "steel":Look("2f3033",.36,.75,.55,.05,.03,"9a9894"), "sight":Look("2b2d2a",.50,0,.5,.05,.03,"7d7b74"),
    "lens":Look("2a1c16",.05,0,0,.01,0), "rounds":Look("6e5a36",.42,.4,.2,.08), "sling":Look("4c4a35",.9,0,.2,.12,.1), "rubber":Look("1b1b1b",.85,0,.1,.12),
    "lacquer":Look("4a4e3a",.36,.3,.3,.05,.03,"85847f"),
}

# Black anodised alloy and polymer throughout.
CHINESE_LOOKS = {**WEAPON_LOOKS,
    "receiver":Look("1f2023",.46,.20,.50,.05,.03,"77767a"), "polymer":Look("232426",.58,0,.35,.07,.05),
    "magazine":Look("222325",.54,0,.35,.08,.04), "black":Look("1a1b1d",.46,.15,.45,.06,.03,"74726e"),
    "steel":Look("2c2d30",.38,.7,.5,.05,.03,"96948f"), "sight":Look("1d1e20",.46,0,.5,.05,.03,"74726e"),
    "lens":Look("16222a",.05,0,0,.01,0), "sling":Look("202021",.9,0,.2,.12,.1), "rubber":Look("191919",.85,0,.1,.12),
}


# Blued steel gone grey at the edges, orange-brown varnish and red bakelite.
REBEL_LOOKS = {**WEAPON_LOOKS,
    "receiver":Look("2b2c2f",.40,.45,.75,.06,.03,"8d8b86"), "black":Look("222325",.42,.35,.60,.06,.03,"85837d"),
    "steel":Look("3a3b3e",.34,.8,.6,.05,.03,"a3a19c"), "magazine":Look("3b4147",.40,.45,.70,.08,.03,"8f9091"),
    "wood":Look("6d3d20",.36,0,.45,.07,.16), "bakelite":Look("5e2814",.34,0,.35,.06,.06), "sling":Look("6b6248",.93,0,.2,.12,.12),
    "lacquer":Look("5a5a3e",.36,.3,.3,.05,.03,"85847f"), "drum":Look("26292a",.36,.35,.70,.07,.03,"84847e"),
}


def us():
    return [Piece("US Rifle",m7,(-.049,-.131,-.710),(.049,.199,.252),.0009,3200,440,1.5,.004,
                  looks=WEAPON_LOOKS,trim=muzzle(WEAPONS["US Rifle"].muzzle,.0213)),
            Piece("US Rifle magazine",m7_magazine,(-.022,-.122,-.210),(.022,.050,-.105),.0008,420,40,1.5,.004,looks=WEAPON_LOOKS),
            Piece("US Gun",m250,(-.066,-.080,-.840),(.066,.232,.256),.0010,4100,540,1.4,.004,
                  looks=WEAPON_LOOKS,trim=muzzle(WEAPONS["US Gun"].muzzle,.0213)),
            Piece("US Gun leg",m250_leg,(-.014,-.014,-.014),(.016,.014,.238),.0007,150,20,1.4,.004,looks=WEAPON_LOOKS),
            Piece("US Gun magazine",m250_pouch,(-.066,-.142,-.230),(.094,.104,-.115),.0009,1100,130,1.4,.012,looks=WEAPON_LOOKS)]


def russia():
    canvas = {**RUSSIAN_LOOKS,"sling":Look("77694a",.93,0,.2,.12,.12)}
    return [Piece("RU Rifle",ak12,(-.040,-.135,-.671),(.046,.182,.256),.0009,3400,450,1.5,.004,
                  looks=RUSSIAN_LOOKS,trim=muzzle(WEAPONS["RU Rifle"].muzzle,.0104)),
            Piece("RU Rifle magazine",ak12_magazine,(-.022,-.132,-.262),(.022,.066,-.112),.0008,460,44,1.5,.004,looks=RUSSIAN_LOOKS),
            Piece("RU Gun",rpk74m,(-.040,-.080,-.825),(.044,.184,.256),.0009,4000,520,1.5,.004,
                  looks=canvas,trim=muzzle(WEAPONS["RU Gun"].muzzle,.0104)),
            Piece("RU Gun leg",rpk_leg,(-.016,-.014,-.012),(.014,.014,.304),.0007,150,20,1.4,.004,looks=RUSSIAN_LOOKS),
            Piece("RU Gun magazine",rpk_magazine,(-.022,-.196,-.296),(.022,.066,-.112),.0008,560,52,1.5,.004,looks=RUSSIAN_LOOKS)]


def china():
    return [Piece("CN Rifle",qbz191,(-.040,-.110,-.621),(.044,.172,.256),.0009,3400,450,1.5,.004,
                  looks=CHINESE_LOOKS,trim=muzzle(WEAPONS["CN Rifle"].muzzle,.0109)),
            Piece("CN Rifle magazine",qbz_magazine,(-.022,-.158,-.272),(.022,.058,-.112),.0008,460,44,1.5,.004,looks=CHINESE_LOOKS),
            Piece("CN Gun",qjb201,(-.040,-.112,-.735),(.044,.186,.256),.0010,4100,540,1.5,.004,
                  looks=CHINESE_LOOKS,trim=muzzle(WEAPONS["CN Gun"].muzzle,.0109)),
            Piece("CN Gun leg",qjb_leg,(-.014,-.014,-.014),(.014,.014,.146),.0007,150,20,1.4,.004,looks=CHINESE_LOOKS),
            Piece("CN Gun magazine",qjb_belt,(-.068,-.130,-.222),(.076,.096,-.128),.0009,1000,130,1.4,.012,looks=CHINESE_LOOKS)]


def rebels():
    return [Piece("FT Rifle",akm,(-.040,-.080,-.652),(.044,.125,.256),.0009,3400,450,1.5,.004,
                  varnish,REBEL_LOOKS,trim=slant_brake()),
            Piece("FT Rifle magazine",akm_magazine,(-.022,-.148,-.294),(.022,.066,-.128),.0008,480,44,1.5,.004,looks=REBEL_LOOKS),
            Piece("FT Light gun",rpk,(-.040,-.080,-.807),(.044,.128,.256),.0009,4000,520,1.5,.004,
                  varnish,REBEL_LOOKS,trim=muzzle(WEAPONS["FT Light gun"].muzzle,.0100)),
            Piece("FT Light gun leg",rpk_leg,(-.016,-.014,-.012),(.014,.014,.304),.0007,150,20,1.4,.004,looks=REBEL_LOOKS),
            Piece("FT Light gun magazine",rpk40_magazine,(-.022,-.180,-.330),(.022,.066,-.128),.0008,560,52,1.5,.004,looks=REBEL_LOOKS),
            Piece("FT Gun",rpd,(-.046,-.092,-.802),(.046,.128,.256),.0010,4300,560,1.5,.004,
                  shellac,REBEL_LOOKS,trim=muzzle(WEAPONS["FT Gun"].muzzle,.0107)),
            Piece("FT Gun leg",rpd_leg,(-.014,-.062,-.012),(.014,.018,.388),.0008,170,22,1.4,.004,looks=REBEL_LOOKS),
            Piece("FT Gun magazine",rpd_drum,(-.092,-.160,-.212),(.080,.082,-.130),.0009,1100,140,1.4,.012,looks=REBEL_LOOKS)]
