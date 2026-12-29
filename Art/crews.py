"""Vehicle crews of four armies: the man behind an open gun, the driver behind
the windscreen and the mechanic beside his truck.

He has a rifleman's body, joints and building blocks (kit.py). What he leaves
off tells the two apart: one plain dark colour instead of a print, no armour,
nothing on his back, at most a pistol, and a crew helmet that stands out round
at the ears. All of it is drawn on a small sheet of its own.
"""
from functools import lru_cache

import numpy as np

import arms
from kit import (CHINA_LOOKS, COMMON_LOOKS, FREE_LOOKS, RUSSIA_LOOKS, US_LOOKS, boots, cable, dome, frame, gloves,
                 goggles, heads, jeans, leather_belt, limb_sheet, strap, suit, torso_ring, web_belt, work_coat, work_gloves, work_sleeve)
from soldier import (STUFF, Clay, Look, Piece, capsule, ease, ellipsoid, head, join, noise, onto, open_hand, path, polygon,
                     rod, slab, turned)
from uniform import tone


# ------------------------------------------------------------------ clothes

def zip_line(s,d,where,colour="6f6650"):
    """A zip along d = 0: two folds of cloth meeting over a row of teeth."""
    on = np.clip(.5-where/.002,0,1)
    s.relief += .0014*np.exp(-((np.abs(d)-.0052)/.0026)**2)*on
    s.tint(np.exp(-(d/.0019)**2)*on,colour,.45)
    s.relief += .0005*np.sin((s.u+s.v)*2*np.pi/.0044)*np.exp(-(d/.0021)**2)*on


def oily(s,amount):
    """Old grease where he wipes his hands and leans on the deck."""
    from scipy.ndimage import gaussian_filter
    n = gaussian_filter(s.rng.normal(size=s.u.shape),(17,11),mode=("nearest","wrap"))
    s.tint(np.clip(amount*(n/n.std()-.45),0,.62),"1b1916",.66)


def coverall_coat(cloth,seed,spec):
    """The top of a one-piece suit: a zip from crotch to collar, slanted chest
    pockets, pleats behind the shoulders and a waist drawn in by two tabs."""
    rows = spec["cut"]["coat"]
    s = limb_sheet("coat",cloth,seed,1.08,rows[0][0],rows[-1][0])
    front,back = .25*s.width,.75*s.width
    for side in (0,.5):
        s.seam(s.around(side*s.width))
    s.patch(s.box(front+.006,s.at(1.15),.052,.66,.002),.0012,stitched="double")
    zip_line(s,s.around(front),np.abs(s.y-1.155)-.315,spec["zip"])
    s.patch(np.abs(s.y-1.050)-.0190,.0011,stitched=True)
    for e in (-1,1):
        slant = s.box(front+e*.100,s.at(1.335),.128,.0001,.0001,e*34)
        s.patch(s.box(front+e*.104,s.at(1.300),.150,.150,.012,e*6),.0007,stitched=True)
        zip_line(s,slant,slant-.009,spec["zip"])
        s.patch(s.box(front+e*.168,s.at(1.050),.092,.032,.006),.0018,.0015)
        s.patch(s.box(front+e*.205,s.at(1.050),.026,.028,.003),.0006,cloth=spec["pile"],rough=.98)
        s.seam(s.around(back+e*.150)+.03*(s.y-1.1)*e,double=False,where=1.075-s.y)
        # Below the waist it is trousers: the fly, the crease of the thigh, the hip pockets.
        s.seam(s.around(front+e*.165)+e*.55*(s.y-.92),double=False,where=np.maximum(s.y-.985,.86-s.y))
        s.patch(s.box(back+e*.110,s.at(.905),.125,.110,.008),.0012,.002,stitched="double")
    s.patch(s.box(front-.104,s.at(1.392),.118,.024,.002),.0008,cloth=spec["tape"])
    s.seam(s.y-1.362-.014*np.cos(s.around(back)*9),where=np.abs(s.around(back))-.25)
    s.seam(s.around(back),where=s.y-1.035)
    if spec.get("handle"):
        # What a wounded man is pulled out of the hatch by.
        s.patch(s.box(back,s.at(1.400),.200,.050,.005),.0016,.002,stitched="double")
        s.patch(s.box(back,s.at(1.400),.130,.026,.003),.0020,.004,cloth=spec["tape"])
    s.seam(s.y-1.462,double=False,depth=.0014)
    s.dust(.06+.10*np.exp(-(s.y-rows[0][0])/.05))
    oily(s,.34*np.exp(-((s.y-1.16)/.12)**2-(s.around(front)/.17)**2)+.05)
    return s


def coverall_sleeve(cloth,seed,spec):
    """A pen pocket on the upper arm and a cuff shut by a tab."""
    s = limb_sheet("sleeve",cloth,seed,.43,.838,1.439)
    out,back = .5*s.width,.25*s.width
    s.seam(s.around(back+.02),where=.90-s.y)
    s.seam(s.around(0),double=False)
    s.patch(s.box(out,s.at(1.262),.096,.138,.008),.0011,.003,stitched="double")
    zip_line(s,s.around(out-.030),np.abs(s.y-1.262)-.052,spec["zip"])
    s.patch(s.box(back,s.at(1.095),.118,.190,.030),.0009,stitched="double")
    s.seam(s.y-.890,double=False,depth=.0012)
    s.patch(s.box(out-.02,s.at(.864),.095,.032,.006),.0014,.002)
    elbow = np.exp(-(s.around(back)/.06)**2-((s.y-1.10)/.07)**2)
    s.dust(.05+.20*elbow+.12*np.exp(-(s.y-.838)/.06))
    oily(s,.42*np.exp(-((s.y-.90)/.10)**2)+.05)
    return s


def coverall_trousers(cloth,seed,spec):
    """A slanted zip pocket on the thigh, another on the calf and a tab that
    closes the hem on the boot."""
    s = limb_sheet("leg",cloth,seed,.60,.158,.985)
    side,front = .5*s.width,.75*s.width
    s.seam(s.around(side))
    s.seam(s.around(0),double=False)
    s.patch(s.box(side+.040,s.at(.715),.150,.215,.012,-5),.0010,.004,stitched="double")
    s.patch(s.box(side+.030,s.at(.350),.118,.165,.010,3),.0010,.003,stitched="double")
    for u,y,length,turn in ((side+.052,.800,.120,-24),(side+.030,.418,.096,6)):
        line = s.box(u,s.at(y),length,.0001,.0001,turn)
        zip_line(s,line,line-.009,spec["zip"])
    s.patch(s.box(front,s.at(.515),.170,.220,.03),.0009,stitched=True)
    s.patch(s.box(side-.030,s.at(.196),.095,.030,.006),.0014,.002)
    s.stitch(s.y-.178)
    knee = np.exp(-(s.around(front)/.075)**2-((s.y-.51)/.085)**2)
    s.dust(.20*np.exp(-(s.y-.158)/.10)+.13*knee+.05)
    oily(s,.40*np.exp(-((s.y-.74)/.13)**2-(s.around(front)/.11)**2)+.06)
    return s


def quilting(s,low,high,pitch=.052,puff=.0042):
    """Cotton wadding, stitched through in upright channels."""
    n = round(s.width/pitch)
    u = (s.u*n/s.width)%1
    d = np.minimum(u,1-u)*s.width/n
    on = ease((s.y-low)/.012)*ease((high-s.y)/.012)
    pull = noise(np.stack((s.u*2.2,s.v*.9),-1),58,231,2)
    s.raised += puff*np.sqrt(np.clip(1-(2*u-1)**2,0,1))*(1+.22*pull)*on
    s.relief += .0007*np.sin(s.v*2*np.pi/.0125+3.1*pull)*np.exp(-(d/.0085)**2)*on
    s.relief -= .0016*np.exp(-(d/.0015)**2)*on
    s.colour *= (1-.18*np.exp(-(d/.0020)**2)*on)[...,None]
    s.stitch(d+.0002,on>.5)


def quilted_coat(cloth,seed,spec):
    """The old padded work jacket: upright quilting, four buttons under a loop
    each, two patch pockets and a stand collar."""
    rows = spec["cut"]["coat"]
    s = limb_sheet("coat",cloth,seed,1.16,rows[0][0],rows[-1][0])
    front = .25*s.width
    quilting(s,rows[0][0]+.022,1.440)
    s.patch(s.box(front+.014,s.at(1.14),.046,.70,.002),.0020,stitched="double")
    for y in (.94,1.08,1.22,1.36):
        button = np.hypot(s.around(front+.012),s.y-y)
        s.raised += .0030*np.sqrt(np.clip(1-(button/.0105)**2,0,1))
        s.tint((button<.0105)*1.,"1d1b19",.42)
        s.relief -= .0010*np.exp(-((button-.0055)/.0014)**2)
    for e in (-1,1):
        s.patch(s.box(front+e*.130,s.at(.925),.150,.140,.012),.0016,.004,stitched="double")
        s.patch(s.box(front+e*.130,s.at(.988),.156,.026,.004),.0014,.002)
    s.stitch(s.y-rows[0][0]-.018)
    s.seam(s.y-1.448,depth=.0020)
    s.tint(.30*np.exp(-((s.y-rows[-1][0])/.006)**2)+.30*np.exp(-((s.y-rows[0][0])/.005)**2),"7d766a")
    s.dust(.09+.16*np.exp(-(s.y-rows[0][0])/.06),"7f7361")
    oily(s,.40*np.exp(-((s.y-1.05)/.14)**2-(s.around(front)/.20)**2)+.07)
    return s


def quilted_sleeve(cloth,seed,spec):
    """The same wadding down the arm, patched at the elbow."""
    s = limb_sheet("sleeve",cloth,seed,.46,.838,1.439)
    back = .25*s.width
    quilting(s,.888,1.470)
    s.seam(s.around(0),double=False)
    s.patch(s.box(back+.004,s.at(1.095),.120,.170,.014),.0018,.002,cloth=spec["tape"],stitched="double")
    s.seam(s.y-.884,double=False,depth=.0014)
    s.tint(.45*np.exp(-((s.y-.8405)/.004)**2),"7d766a")
    elbow = np.exp(-(s.around(back)/.06)**2-((s.y-1.09)/.09)**2)
    s.dust(.08+.18*elbow+.16*np.exp(-(s.y-.838)/.07),"7f7361")
    oily(s,.46*np.exp(-((s.y-.90)/.09)**2)+.06)
    return s


# ------------------------------------------------------------------ helmets

def lying(out,along):
    """Axes of something flat on a surface, for `turn` arguments: its own z
    points out of the surface and its x runs along."""
    z = np.asarray(out,float)/np.linalg.norm(out)
    x = np.asarray(along,float)-z*np.dot(along,z)
    x /= np.linalg.norm(x)
    return np.column_stack((x,np.cross(z,x),z))


def cushion(c,shell,outline,high,material,r=.0055):
    """A felt roll sewn on a cap. `outline` is the distance to its edge, along
    the cap. A row of stitches runs just inside the edge."""
    if not c.plain:
        high = high-.0010*np.exp(-((outline+.0044)/.0013)**2)
    u,v = outline+r,shell-high+r
    d = np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-r
    c.add(np.maximum(d,-(shell+.004)),material,.0016)


def skull(p):
    """`head`, measured everywhere. It only estimates the parts that a batch of
    points lies far from, and a thick cap lies far from the neck: two corners
    that span the lot make every batch near."""
    return head(np.concatenate((p,((0,1.40,-.16),(.12,1.76,.12)))),True)[:-2]


def crown(p,grow=0):
    return dome(p,(0,1.6520,-.0255),(.0930+grow,.0985+grow,.1220+grow))


def padded_shell(p,grow=0):
    """Canvas over felt: a round crown that runs down over cheeks and nape."""
    return join(crown(p),skull(p)-.0115,.030)-grow


def over_rolls(p,grow=0):
    return crown(p,grow+.0150)


# How far the middle of each of the three rolls on a side lies off the middle
# of the cap, on its way from the brow over the crown to the nape.
ROLLS = (((.083,.0185),(.180,.0190),(.300,.0175),(.390,.0160)),
         ((.020,.0590),(.100,.0580),(.180,.0560),(.300,.0520),(.390,.0470)),
         ((-.004,.0840),(.060,.0850),(.180,.0855),(.300,.0810),(.390,.0690)))
NAPE = .3830


def round_cap(y,z):
    """How far along a point lies: 0 straight ahead, over the crown, .36 at
    the level of the ears behind."""
    return (np.mod(np.arctan2(y-1.6250,-(z+.0255))+.6,2*np.pi)-.6)*.115


@lru_cache(None)
def rolls():
    """The middles of those rolls as close rows of points on the cap."""
    from scipy.interpolate import PchipInterpolator
    from scipy.spatial import cKDTree
    lines = []
    for roll in ROLLS:
        way,off = np.transpose(roll)
        along = np.linspace(way[0]-.02,way[-1]+.02,700)
        side,turn = PchipInterpolator(way,off)(np.clip(along,way[0],way[-1])),along/.115
        start = np.stack((side,0*side+1.6250,0*side-.0255),1)
        ray = np.stack((0*turn,np.sin(turn),-np.cos(turn)),1)
        near,far = 0*turn,0*turn+.2
        for _ in range(22):
            half = (near+far)/2
            inside = padded_shell(start+half[:,None]*ray)<0
            near,far = np.where(inside,half,near),np.where(inside,far,half)
        lines.append((way[0],cKDTree(start+near[:,None]*ray)))
    return lines


PADDED_FACE = ((-.02,1.6690),(.0400,1.6680),(.0600,1.6550),(.0665,1.6250),(.0645,1.5920),(.0520,1.5620),(.0280,1.5440),(0,1.5380),(-.02,1.5380))


def padded_helmet(c):
    """TSh-4: a flat cushion on the brow, six rolls side by side from there over
    the crown to the flap at the nape, a round pocket for each earphone, and
    cheeks that close under the chin with a strap."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    smooth = shell = padded_shell(p)
    if not c.plain:
        shell = shell-.0011*noise(p*np.array((1,.6,1)),44,201,2)-.0004*noise(p,130,202,1)
    c.add(np.maximum(shell,1.4985-.06*np.clip(z,0,.1)-y),"padding")
    face = polygon(x,y,PADDED_FACE)
    c.cut(np.maximum(face,z+.045),.003)
    c.stain(np.maximum.reduce((face-.004,shell+.0035,z+.045)),"fleece")
    c.add(np.maximum(np.hypot(face-.0022,shell-.0006)-.0032,z+.045),"padding",.001)
    # An apron keeps rain and dust out of the collar.
    flare = .022*ease((1.552-y)/.06)
    flap = polygon(x,y,((-.02,1.606),(.058,1.606),(.066,1.560),(.071,1.500),(.060,1.483),(-.02,1.478)))
    c.add(np.maximum.reduce((np.abs(smooth-.0035-flare)-.0028,flap,.020-z)),"padding",.002)
    along = round_cap(y,z)
    cushion(c,smooth,np.maximum(x-.0415,np.maximum(.0445-along,along-.0800)),.0125,"padding")
    # A roll ends at the cushion, at the edge round the face or at the temple.
    edge = np.where(z<-.030,.0050-face,-1.)
    for start,middle in rolls():
        off = np.sqrt(np.maximum(middle.query(q)[0]**2-smooth**2,0))
        cushion(c,smooth,np.maximum.reduce((off-.0130,edge,start-along,along-NAPE)),.0150,"padding",.0065)
    c.add(rod(q,(.0760,1.6100,.0020),(.1220,1.6060,.0040),.0430,.0390,.0140),"padding",.012)
    line = 1.5210+.031*(x/.060)**1.6
    c.coat(np.maximum(np.abs(y-line)-.0085,z+.0450),.0032,"thong")
    if c.plain:
        return
    # Seams round and across each pocket.
    disc = np.hypot(y-1.6070,z-.0035)
    c.cut(np.maximum(np.maximum(np.minimum(np.abs(np.abs(y-1.6065)-.0165),np.abs(disc-.0335))-.0007,.112-x),np.abs(c.d)-.0012))
    at = onto(padded_shell,[(.0260,1.5290,-.1350)],.0052)[0]
    axes = lying((.28,-.40,-.87),(.92,.16,.24))
    c.add(frame(p,at,(.0125,.0130,.0021),.0025,axes),"steel")
    c.add(slab(p,at,(.0125,.0011,.0014),.0010,axes),"steel")
    c.add(slab(p,at+axes[:,0]*.0230,(.0045,.0108,.0030),.0012,axes),"thong")


def cvc_shell(p,grow=0):
    return ellipsoid(p,(0,1.6560,-.0265),(.1100+grow,.1090+grow,.1340+grow))


def cvc_brim(z):
    from scipy.interpolate import PchipInterpolator
    k = PchipInterpolator((-.2,-.160,-.115,-.075,-.045,.030,.060,.095,.2),(1.6620,1.6610,1.6560,1.6520,1.6600,1.6640,1.6480,1.6280,1.6250))
    return k(np.clip(z,-.2,.2))


LINER = ((-.066,1.690),(-.071,1.640),(-.063,1.590),(-.042,1.553),(-.006,1.538),(.040,1.545),(.076,1.565),(.112,1.600),(.125,1.690))


def cvc_helmet(c):
    """DH-132: a hard shell cut high over the ears, on a padded liner that comes
    down to the jaw and carries two big earphone domes."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    brim = cvc_brim(z)
    kick = .0070*np.clip(1-(y-brim)/.020,0,1)**2
    shell = cvc_shell(p)-kick
    c.add(np.maximum(shell,brim-y),"helm")
    c.cut(np.maximum(cvc_shell(p,-.0080)-kick,y-brim-.014),.002,"pads")
    c.add(np.hypot(np.maximum(np.abs(shell+.0030)-.0022,0),y-brim-.0008)-.0026,"helm",.002)
    fit = join(dome(p,(0,1.6520,-.0255),(.0900,.0960,.1180)),skull(p)-.0095,.024)
    edge = polygon(z,y,LINER)
    if not c.plain:
        fit = fit-.0010*noise(p*np.array((1,.6,1)),46,205,2)-.0004*noise(p,140,206,1)
    c.add(np.maximum(fit,edge),"liner",.002)
    c.add(np.maximum(np.hypot(edge+.0010,fit-.0008)-.0034,y-brim),"trim",.001)
    # Each cup is a deep dish on a ring of padding, a little taller than wide.
    tall = np.stack((x,1.6075+(y-1.6075)*.93,z),1)
    c.add(rod(tall,(.0790,1.6075,.0010),(.1010,1.6075,.0010),.0440,.0440,.0085),"rubber",.001)
    c.add(rod(tall,(.0950,1.6075,.0010),(.1260,1.6095,.0010),.0435,.0350,.0120),"dome",.001)
    c.add(rod(tall,(.1200,1.6090,.0010),(.1310,1.6100,.0010),.0265,.0235,.0036),"dome",.002)
    c.add(slab(q,(.1210,1.5740,-.0200),(.0085,.0110,.0100),.0030),"black",.001)
    # Webbing from the shell holds the liner, with a snap on each tab.
    for line,w in ((((.1010,1.6700,-.0500),(.0970,1.6430,-.0565),(.0900,1.6230,-.0600)),.0240),(((.0950,1.6700,.0560),(.0890,1.6300,.0600)),.0240)):
        c.add(strap(q,line,w,.0030,(1,0,-.45 if line[0][2]<0 else .45)),"webbing")
    if c.plain:
        return
    c.add(rod(q,(.0960,1.6345,-.0585),(.0995,1.6345,-.0602),.0056),"steel",.0004)
    c.cut(np.maximum(np.abs(np.hypot(tall[:,1]-1.6095,z-.0010)-.0325)-.0008,.112-x))
    for a,b in ((-.0145,1.6190),(.0165,1.6010)):
        c.add(rod(q,(.1290,b,a),(.1328,b,a),.0040),"steel",.0004)
        c.cut(slab(q,(.1330,b,a),(.0012,.0034,.0006),.0004))
    for a,b in ((-.0760,1.6720),(.0420,1.6820)):
        c.add(ellipsoid(q,onto(cvc_shell,[(.105,b,a)],.0004)[0],(.0046,.0046,.0046)),"steel",.0006)


def chipped(v,n,bend,label,rgb,rough,metal):
    """Sand paint over the green it left the factory in, knocked off along the
    rim and wherever it met a hatch."""
    low = np.clip(1-(v[:,1]-cvc_brim(v[:,2]))/.020,0,1)
    spots = .8*noise(v,120,211,3)+.9*noise(v,22,212,2)+.35*noise(v,330,215,2)+.8*low
    worn = (ease((spots-.80)/.14)*(label==STUFF.index("helm")))[:,None]
    fine = noise(v,420,213,1)[:,None]
    return rgb*(1-worn)+tone("3b4232")*(1+.10*fine)*worn,rough+.06*worn[:,0],metal


def parked(shell,back,up,line):
    """Dust goggles pushed up on a helmet: kit.goggles, slid `up` degrees round
    the shell and `back` metres out, with their elastic along `line`: its height
    from the frame round to the nape."""
    from scipy.interpolate import PchipInterpolator
    middle,turn,out = np.array((0,1.6560,-.0265)),turned("x",up),np.array((0,0,back))
    height = PchipInterpolator((-.118,-.080,-.045,0,.060,.125),line)
    def sculpt(c):
        part = Clay((c.p-middle)@turn+middle+out,c.plain)
        goggles(part,lambda p,grow=0:np.full(len(p),1.))
        c.d,c.m = part.d,part.m
        z = c.z
        band = np.abs(shell(c.p,.0045))-(.0030 if c.plain else .0022)
        c.add(np.maximum(np.maximum(band,np.abs(c.y-height(np.clip(z,-.118,.125)))-.0160),-.086-z),"strap")
    return sculpt


def boom(side,reach=1.):
    """The microphone on its arm in front of the mouth."""
    def arm(c):
        q = c.p*np.array((side,1,1))
        c.add(path(q,((.1220,1.5830,-.0280),(.1160,1.5640,-.0680),(.0860,1.5510,-.1160),(.0540,1.5470,-.1480)),(.0034,.0030,.0028,.0030)),"black")
        c.add(capsule(q,(.0530,1.5470,-.1500),(.0530-.036*reach,1.5450,-.1500-.016*reach),.0085+.0050*reach),"foam")
        if not c.plain:
            c.d = c.d-.0006*noise(c.p,420,214,1)*(c.m==Clay.id("foam"))
            c.add(rod(q,(.1200,1.5830,-.0210),(.1260,1.5830,-.0210),.0070),"black")
    return arm


def lead(side,coil=False):
    """The cord from the ear to the vehicle's intercom, its plug hanging on the
    chest. A coiled one is shorter and stays clear of what he wears there."""
    way = ((.1040,1.5660,.0050),(.1070,1.5260,-.0060),(.1010,1.4640,-.0700))+(((.0905,1.4080,-.1220),(.0860,1.3560,-.1430)) if coil else ((.0880,1.3900,-.1320),(.0820,1.3000,-.1530),(.0820,1.2160,-.1520)))
    end = np.array(way[-1])-(0,.0200,.0010)
    def cord(c):
        q = c.p*np.array((side,1,1))
        line = cable(q,way,.0046 if coil else .0040,22)
        if coil and not c.plain:
            line = line+.0013*np.cos((c.y*1.05+c.z*.35)*2*np.pi/.0072)
        c.add(line,"rubber")
        c.add(slab(q,end,(.0130,.0230,.0080),.0030),"black")
        if not c.plain:
            for y in (-.010,-.002,.006):
                c.cut(slab(q,end+(0,y,-.0085),(.0140,.0013,.0016),.0005))
    return cord


def cvc_strap(c):
    """A sleeve of padding on webbing, snapped under the jaw."""
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    c.add(path(q,((.0800,1.5600,-.0370),(.0700,1.5330,-.0700),(.0460,1.5060,-.1010),(.0190,1.4950,-.1220),(0,1.4930,-.1250)),(.0060,.0088,.0098,.0098,.0098)),"liner")
    c.add(strap(q,((.1000,1.5760,-.0120),(.0880,1.5570,-.0360),(.0720,1.5290,-.0740)),.0190,.0032,(1,-.2,-.5)),"webbing")
    if not c.plain:
        c.d = c.d-.0008*noise(c.p,120,215,2)*(c.m==Clay.id("liner"))
        c.add(ellipsoid(q,(.0925,1.5560,-.0370),(.0052,.0052,.0052)),"steel",.0004)


def ribbed_shell(p,grow=0):
    return join(dome(p,(0,1.6520,-.0255),(.0900,.0950,.1180)),skull(p)-.0085,.025)-grow


RIBBED_FACE = ((-.02,1.6660),(.0400,1.6650),(.0600,1.6520),(.0665,1.6220),(.0665,1.5800),(.0630,1.5450),(.0600,1.4800),(-.02,1.4800))
RIBBED_SIDE = ((-.18,1.6660),(-.085,1.6400),(-.075,1.6000),(-.061,1.5520),(-.035,1.5400),(.0,1.5470),(.045,1.5640),(.085,1.5820),(.14,1.5950),(.14,1.78),(-.18,1.78))


def ribbed_helmet(c):
    """The Chinese crew helmet: open mesh under three broad arches from front to
    back, a smooth padded edge round the face and glossy round earphones."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    smooth = shell = ribbed_shell(p)
    if not c.plain:
        shell = shell-.0008*noise(p,46,221,2)
        # Knitted mesh, a hole every five millimetres.
        a,b = np.arctan2(c.x,y-1.558)*.130,np.arctan2(-z-.0255,y-1.558)*.140
        shell = shell+.0010*np.sin(a*2*np.pi/.0052)*np.sin(b*2*np.pi/.0052)
    c.add(np.maximum(shell,polygon(z,y,RIBBED_SIDE)),"mesh")
    face = polygon(x,y,RIBBED_FACE)
    c.cut(np.maximum(face,z+.045),.003,"fleece")
    side = polygon(z,y,RIBBED_SIDE)
    along = np.arctan2(y-1.6250,-(z+.0255))*.112
    cushion(c,smooth,np.maximum(np.maximum(np.abs(face-.0165)-.0150,z+.030),side),.0085,"padding")
    cushion(c,smooth,np.maximum(x-.0150,np.maximum(.0800-along,along-.3420)),.0125,"padding")
    cushion(c,smooth,np.maximum(np.abs(x-.0520)-.0115,np.maximum(.0700-along,along-.3420)),.0125,"padding")
    # The hem at the nape, and three short ribs over each ear.
    cushion(c,smooth,np.maximum(np.abs(side+.0110)-.0100,.0300-z),.0075,"padding")
    ear = np.hypot(z-.0010,y-1.6070)
    turn = np.arctan2(z-.0010,y-1.6070)
    for a in (-.62,0,.62):
        cushion(c,smooth,np.maximum(np.maximum(np.abs((turn-a)*.056)-.0058,np.abs(ear-.0560)-.0110),.045-x),.0080,"padding",.004)
    c.add(rod(q,(.0740,1.6050,.0010),(.0930,1.6080,.0010),.0450,.0430,.0060),"padding",.003)
    c.add(ellipsoid(q,(.0960,1.6080,.0010),(.0270,.0400,.0370)),"dome")
    c.add(rod(q,(.0900,1.6070,.0010),(.1010,1.6090,.0010),.0418,None,.0030),"dome",.001)
    if c.plain:
        return
    c.cut(np.maximum(np.abs(np.hypot(z-.0010,y-1.6080)-.0215)-.0008,.114-x))
    c.add(rod(q,(.1210,1.6080,.0010),(.1245,1.6080,.0010),.0060),"dome",.0005)
    c.add(slab(q,(.1080,1.5760,-.0180),(.0070,.0090,.0080),.0025),"black",.001)


def thin_strap(c):
    p = np.stack((np.abs(c.x),c.y,c.z),1)
    line = ((.0755,1.5560,-.0600),(.0690,1.5370,-.0750),(.0590,1.5200,-.0890),(.0440,1.5060,-.1050),(.0250,1.4975,-.1180),(.0,1.4945,-.1240))
    c.add(strap(p,line,.0150,.0030,((.9,-.3,-.4),(.75,-.4,-.5),(.55,-.55,-.62),(.35,-.65,-.68),(.12,-.70,-.70))),"thong")
    if not c.plain:
        c.add(slab(p,(.0648,1.5290,-.0822),(.0085,.0098,.0024),.0014,lying((.70,-.42,-.55),(-.0100,-.0170,-.0140))),"black")


# ------------------------------------------------------------------ pistols

def flap_holster(c):
    """A service pistol under a flap, spare magazine in the front seam."""
    p,x,y,z = c.p,c.x,c.y,c.z
    outline = polygon(x,y,((-.050,.074),(.044,.080),(.054,.060),(.052,.026),(.024,-.018),(.016,-.094),(-.004,-.104),(-.026,-.098),(-.034,-.030),(-.050,.014)))
    full = .0045*np.exp(-(outline+.030)**2/.0004)
    v = np.abs(z)-.0165-full
    body = np.hypot(np.maximum(outline+.007,0),np.maximum(v+.007,0))+np.minimum(np.maximum(outline+.007,v+.007),0)-.007
    c.add(body-(0 if c.plain else .0008*noise(p,52,241,2)),"holster")
    # The flap comes to a blunt point over the stud.
    lid = np.maximum(outline-.0030,-.012+.55*np.abs(x-.004)-y)
    c.add(np.maximum(lid,np.maximum(np.abs(z)-.0205-full,z-.008)),"holster",.002)
    c.add(slab(p,(.0020,.0060,-.0250),(.0085,.0230,.0022),.0016),"holster",.001)
    c.add(slab(p,(0,.0560,.0230),(.0300,.0260,.0050),.003),"holster",.002)
    if c.plain:
        return
    c.add(ellipsoid(p,(.0020,-.0060,-.0278),(.0052,.0052,.0034)),"steel",.0004)
    c.cut(np.maximum(np.abs(outline+.0045)-.0006,np.abs(c.d)-.0010))
    c.cut(np.maximum(np.maximum(np.abs(x+.0310-.10*y)-.0008,y-.020),np.abs(c.d)-.0014))


def over_coat(p):
    """Distance outside the overalls, from the waist over the shoulders to the
    collar."""
    rows = np.array(((.98,.198,.138),(1.09,.183,.131),(1.15,.190,.136),(1.24,.200,.143),(1.33,.200,.141),(1.385,.194,.124),(1.415,.183,.111),
                     (1.438,.160,.099),(1.454,.126,.088),(1.466,.101,.084),(1.478,.088,.080),(1.500,.083,.079)))
    ring = lambda y:torso_ring(p,np.interp(y,rows[:,0],rows[:,1]),np.interp(y,rows[:,0],rows[:,2]))
    level = ring(p[:,1])
    # Measured level, a shoulder lies further off than it is.
    return level/np.hypot(1,(ring(p[:,1]+.002)-level)/.002)


def chest_holster(c):
    """The tanker's rig: a pistol across the left of the chest, clear of every
    hatch rim, on a strap over the right shoulder."""
    p = c.p*np.array((-1,1,1))
    skin = over_coat(p)
    sling = .694*(p[:,0]+.105)+.720*(c.y-1.452)
    c.add(np.maximum(np.maximum(np.abs(skin-.0040)-(.0034 if c.plain else .0022),np.abs(sling)-.0190),1.12-c.y),"rig")
    axes = lying((.30,.02,-.95),(.60,-.80,.17))
    at = np.array((.0860,1.2620,-.1490))
    q = (p-at)@axes
    outline = polygon(q[:,0],q[:,1],((-.066,-.036),(-.066,.030),(-.010,.040),(.040,.030),(.092,.024),(.098,-.006),(.090,-.028),(.020,-.034)))
    v = np.abs(q[:,2])-.0165
    c.add(np.hypot(np.maximum(outline+.006,0),np.maximum(v+.006,0))+np.minimum(np.maximum(outline+.006,v+.006),0)-.006,"rig",.002)
    # The grip stands up towards his right hand.
    c.add(slab(q,(-.0860,.0300,.0010),(.0260,.0150,.0125),.0050,turned("z",-38)),"black",.001)
    c.add(slab(q,(-.0440,.0040,-.0010),(.0110,.0400,.0205),.0030),"webbing",.001)
    if c.plain:
        return
    c.add(ellipsoid(q,(-.0440,.0180,.0200),(.0055,.0055,.0034)),"steel",.0004)
    c.cut(np.maximum(np.abs(outline+.0042)-.0006,np.abs(c.d)-.0010))
    c.cut(np.maximum(np.abs(np.abs(sling)-.0165)-.0005,np.abs(c.d)-.0010))
    for a in np.arange(-.108,-.066,.0070):
        c.cut(np.maximum(np.maximum(np.abs(q[:,0]-a)-.0009,q[:,1]-.055),np.abs(c.d)-.0009)+.0002)


# ------------------------------------------------------------ the four armies

box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
CROP = ((0,1.690,-.130),(0,1,.174))
HIP,SNUG = ((.2010,.9260,.0160),turned("y",-96)),.955
# One-piece overalls fit closer round the hips than a coat worn outside, and
# their hem turns in under the thighs, where a crease runs.
OVERALLS = ((.842,0,.008,.172,.104,2.3),(.868,0,.008,.187,.119,2.3),(.90,0,.008,.194,.128,2.3),(.98,0,.005,.184,.128,2.3),(1.05,0,.002,.173,.123,2.3),(1.09,0,.001,.170,.122,2.3),
            (1.15,0,.001,.177,.127,2.3),(1.24,0,.001,.187,.134,2.3),(1.33,0,.001,.191,.132,2.3),(1.385,0,.002,.193,.119,2.3),(1.415,0,.003,.186,.107,2.2),
            (1.438,0,.004,.163,.095,2.1),(1.456,0,.003,.126,.084,2),(1.470,0,.001,.092,.077,2),(1.482,0,-.002,.077,.073,2),(1.500,0,-.005,.074,.072,2))
# Nothing covers his shoulders, so a sleeve is cut narrow at its head and comes
# out from under the coat.
HEAD_IN = ((1.336,.209,0,.057,.069),(1.388,.198,0,.058,.072),(1.422,.190,0,.064,.074),(1.439,.185,0,.070,.070))
SLEEVE = ((.838,.223,0,.040,.043),(.856,.223,0,.042,.045),(.885,.223,0,.052,.055),(.93,.223,0,.053,.056),(1.0,.223,.002,.054,.058),
          (1.107,.222,.004,.053,.060),(1.237,.219,0,.054,.063))+HEAD_IN


def overalls(tag,seed,colour,**more):
    """One suit in one colour, its legs drawn a little smaller: he mostly stands
    in a hatch."""
    spec = dict(seed=seed,leg=colour,sleeve=colour,coat=colour,trousers=coverall_trousers,sleeves=coverall_sleeve,coats=coverall_coat,crease=.32,
                rings=.88,zip="6f6650",pile=colour,tape=colour,cut=dict(coat=OVERALLS,sleeve=SLEEVE,length=(1.06,1.09,1.12),girth=(1.05,1.05,1.05),bend=(14,30,14)))
    spec.update(more)
    return suit(tag,spec,"",("sleeve","coat"))+suit(tag,{**spec,"density":.75},"",("leg",))


def hands_and_feet(tag,hands):
    """The same lasts and hands as the infantry, in this man's leather."""
    return [Piece(tag+" Boot",boots,(-.075,-.004,-.205),(.075,.242,.095),.0014,1000,170,1.,.006),
            Piece(tag+" Glove",hands,(-.075,.705,-.080),(.060,.905,.060),.0008,2200,240,1.35,.0030,unbend=open_hand,version=2)]


def soft_helmet(tag,**dyes):
    return [Piece(tag+" Helmet",padded_helmet,*box(.142,1.470,1.785,-.180,.135),.0013,2800,420,1.25,.007,looks=dyes),
            Piece(tag+" Lead",lead(-1),(-.125,1.165,-.175),(-.060,1.575,.020),.0011,260,60,1.,.004)]


def us():
    looks = {**arms.WEAPON_LOOKS,**COMMON_LOOKS(),**US_LOOKS(),
        "cloth":Look("41463b",.93,dust=.10), "cover":Look("8f7d59",.62,wear=.5,dust=.12), "helm":Look("8f7d59",.62,wear=.35,dust=.14,grain=.08,kind=1),
        "liner":Look("3d4231",.94,grain=.14,dust=.06), "trim":Look("2d3126",.90,grain=.10,dust=.05), "webbing":Look("4c5439",.90,grain=.16,dust=.06),
        "dome":Look("1a1b1d",.36,wear=.45,dust=.06), "rubber":Look("1b1b1a",.66,dust=.07), "foam":Look("3a3d30",1.,grain=.20,dust=.04),
        "rig":Look("6d5c40",.84,grain=.10,wear=.4,dust=.10), "strap":Look("4c5038",.88,dust=.05),
        "visor":Look("252d31",.09,dust=.03,grain=0), "glove":Look("59604a",.92,grain=.12,dust=.10), "palm":Look("6f685a",.78,dust=.12), "guard":Look("4d5340",.80),
        "suede":Look("6f5a40",.96,grain=.10,dust=.20), "canvas":Look("6a573f",.93,grain=.10,dust=.16)}
    men = {"Head":dict(style="gaiter",cloth="6d5a37",skin="b98a6c",hair="4a3626",iris="5a4a35"),
           "Head B":dict(style="hood",cloth="33352f",skin="6b4937",hair="15100d",iris="2c1b12",nose=1.17,jaw=1.02)}
    tag = "UScrew"
    return overalls(tag,41,"41463b",zip="7c7050",pile="31352c",tape="30342a",handle=True)+heads(tag,men,CROP,1700,260)+hands_and_feet(tag,gloves)+[
        Piece(tag+" Helmet",cvc_helmet,*box(.142,1.525,1.775,-.172,.130),.0013,2700,420,1.25,.007,chipped),
        Piece(tag+" Goggles",parked(cvc_shell,.0085,15,(1.7225,1.7015,1.6930,1.6875,1.6800,1.6730)),(-.136,1.610,-.215),(.136,1.800,.140),.0012,1000,280,1.2,.005),
        Piece(tag+" Chin strap",cvc_strap,*box(.112,1.475,1.590,-.142,.005),.0011,420,90,1.2,.004),
        Piece(tag+" Boom",boom(1),(-.010,1.525,-.182),(.135,1.600,.0),.0009,300,70,1.2,.0035),
        Piece(tag+" Lead",lead(-1,True),(-.125,1.300,-.170),(-.060,1.575,.020),.0010,260,56,1.,.0045),
        Piece(tag+" Holster",chest_holster,*box(.225,1.110,1.500,-.190,.175),.0014,900,150,1.,.007,version=2),
    ],looks


def russia():
    looks = {**arms.WEAPON_LOOKS,**arms.RUSSIAN_LOOKS,**COMMON_LOOKS(),**RUSSIA_LOOKS(),
        "cloth":Look("26282a",.93,dust=.10), "cover":Look("222427",.92,dust=.08), "padding":Look("222427",.93,grain=.10,wear=.35,dust=.10),
        "fleece":Look("85806f",.98,grain=.20,wear=.1,dust=.10), "thong":Look("1a1816",.56,wear=.35,dust=.08,bare="3b342c",kind=1), "leather":Look("3a281c",.54,wear=.5,dust=.12,kind=1),
        "holster":Look("241d18",.55,wear=.6,dust=.10,kind=1)}
    men = {"Head":dict(style="hood",cloth="2a2b2a",skin="bb9175",hair="5d4530",iris="46545a",nose=.98,cheeks=1.02),
           "Head B":dict(style="gaiter",cloth="3f4333",skin="b38a68",hair="1d1714",iris="2f2118",nose=1.06,cheeks=1.09,jaw=1.02)}
    tag = "RUcrew"
    return overalls(tag,43,"26282a",zip="77746a",pile="1d1f20",tape="2f3133")+heads(tag,men,CROP,1700,260)+hands_and_feet(tag,work_gloves)+soft_helmet(tag)+[
        Piece(tag+" Belt",leather_belt,*box(.215,.945,1.025,-.170,.160),.0014,480,100,1.,.006),
        Piece(tag+" Holster",flap_holster,(-.064,-.116,-.044),(.066,.094,.040),.0011,320,56,1.,.006),
    ],looks


def china():
    looks = {**arms.WEAPON_LOOKS,**arms.CHINESE_LOOKS,**COMMON_LOOKS(),**CHINA_LOOKS(),
        "cloth":Look("3a3b28",.93,dust=.10), "belt":Look("6b6046",.88,grain=.12,dust=.08), "cover":Look("5b563f",.94,dust=.08), "mesh":Look("4d4936",.96,grain=.14,dust=.08), "padding":Look("625c44",.88,grain=.08,wear=.35,dust=.08),
        "fleece":Look("3a382e",.96,grain=.14,dust=.08), "thong":Look("1c1c1a",.60,wear=.4,dust=.08,kind=1), "dome":Look("131415",.20,wear=.35,dust=.05), "foam":Look("1b1b1a",1.,dust=.02),
        "holster":Look("3b4130",.82,grain=.10,wear=.4,dust=.10)}
    men = {"Head":dict(style="gaiter",cloth="3b4032",skin="bd9270",hair="171311",iris="2a1b13",nose=1.03,cheeks=1.06,fold=1.),
           "Head B":dict(style="hood",cloth="2b2d2f",skin="ab7f5c",hair="14110f",iris="261911",nose=1.10,cheeks=1.09,jaw=1.03,fold=.85)}
    tag = "CNcrew"
    return overalls(tag,47,"3a3b28",zip="625f4a",pile="2d2e20",tape="2d2e20")+heads(tag,men,CROP,1700,260)+hands_and_feet(tag,gloves)+[
        Piece(tag+" Helmet",ribbed_helmet,*box(.132,1.530,1.775,-.172,.120),.0013,2700,420,1.25,.006,version=2),
        Piece(tag+" Chin strap",thin_strap,*box(.088,1.480,1.575,-.138,-.040),.0010,240,60,1.2,.0035),
        Piece(tag+" Boom",boom(-1,.45),(-.135,1.525,-.182),(.010,1.600,.0),.0009,240,60,1.2,.0035),
        Piece(tag+" Lead",lead(1),(.060,1.165,-.175),(.125,1.575,.020),.0011,260,60,1.,.004),
        Piece(tag+" Belt",web_belt,*box(.215,.950,1.020,-.165,.160),.0014,440,90,1.,.006),
        Piece(tag+" Holster",flap_holster,(-.064,-.116,-.044),(.066,.094,.040),.0011,320,56,1.,.006),
    ],looks


def rebels():
    """Whoever could drive. The helmet is older than he is, the rest is what he
    wore in the garage."""
    looks = {**arms.WEAPON_LOOKS,**arms.REBEL_LOOKS,**COMMON_LOOKS(),**FREE_LOOKS(),
        "cloth":Look("332e29",.94,dust=.12), "cover":Look("2d221a",.70,dust=.12), "padding":Look("2d221a",.68,grain=.12,wear=.3,dust=.12,bare="5a4e42",kind=.5),
        "fleece":Look("6a604c",.98,grain=.22,wear=.1,dust=.12), "thong":Look("1c1511",.60,wear=.35,dust=.10,bare="43362a",kind=1), "visor":Look("3a352b",.12,dust=.10,grain=0), "strap":Look("3a3329",.90,dust=.10),
        "glove":Look("4d4538",.84,grain=.12,wear=.5,dust=.14), "palm":Look("3c352c",.76,grain=.10,wear=.4,dust=.16)}
    men = {"Head":dict(style="scarf",cloth="7a6d54",skin="a9805f",hair="1f1611",iris="38271a",nose=1.10,cheeks=1.03),
           "Head B":dict(style="gaiter",cloth="2f3033",skin="bd9478",hair="69492e",iris="4b5a55",nose=.97,cheeks=1.02)}
    tag = "FTcrew"
    jacket = dict(seed=53,density=.92,rings=.88,crease=.30,sleeve="332e29",coat="332e29",tape="27231f",pile="332e29",sleeves=quilted_sleeve,coats=quilted_coat,cut=dict(
        coat=((.824,0,.012,.214,.160,2.4),(.88,0,.011,.211,.154,2.4),(.965,0,.006,.199,.142,2.4),(1.04,0,.002,.191,.138,2.4),(1.09,0,.001,.189,.137,2.4),
              (1.15,0,.001,.192,.138,2.4),(1.24,0,.001,.197,.141,2.4),(1.33,0,.001,.198,.138,2.4),(1.385,0,.002,.199,.125,2.4),(1.415,0,.003,.191,.112,2.2),
              (1.438,0,.004,.167,.099,2.1),(1.457,0,.003,.131,.090,2),(1.472,0,.001,.100,.084,2),(1.484,0,-.002,.085,.080,2),(1.504,0,-.004,.083,.080,2)),
        sleeve=((.838,.223,0,.046,.049),(.856,.223,0,.048,.051),(.885,.223,0,.056,.059),(.93,.223,0,.058,.061),(1.0,.223,.002,.059,.063),
                (1.107,.222,.004,.058,.064),(1.237,.219,0,.059,.067))+HEAD_IN,
        length=(1.03,1.06,1.1),girth=(1.04,1.05,1),bend=(30,32,12)))
    canvas = dict(seed=61,density=.85,rings=.86,crease=.34,sleeve="3a3a2c",coat="3a3a2c",sleeves=work_sleeve,coats=work_coat,cut=dict(
        coat=((.815,0,.012,.212,.158,2.4),(.88,0,.011,.207,.150,2.4),(.965,0,.006,.193,.136,2.4),(1.04,0,.002,.185,.132,2.4),(1.09,0,.001,.183,.131,2.4),
              (1.15,0,.001,.187,.133,2.4),(1.24,0,.001,.193,.137,2.4),(1.33,0,.001,.195,.134,2.4),(1.385,0,.002,.196,.122,2.4),(1.415,0,.003,.188,.109,2.2),
              (1.438,0,.004,.165,.097,2.1),(1.456,0,.003,.129,.088,2),(1.471,0,.001,.099,.083,2),(1.484,0,-.002,.087,.081,2),(1.500,0,-.004,.085,.081,2)),
        sleeve=((.838,.223,0,.043,.046),(.856,.223,0,.045,.048),(.885,.223,0,.053,.056),(.93,.223,0,.055,.058),(1.0,.223,.002,.056,.060),
                (1.107,.222,.004,.056,.062),(1.237,.219,0,.057,.065))+HEAD_IN,
        length=(1.03,1.07,1.1),girth=(1.05,1.06,1),bend=(26,28,12)))
    trousers = dict(seed=59,density=.75,rings=.88,leg="26292f",trousers=jeans,cut=dict(
        leg=((.128,.098,-.004,.066,.086),(.150,.098,.000,.068,.086),(.200,.098,.006,.071,.086),(.262,.098,.008,.073,.088),(.38,.098,.012,.075,.089),
             (.52,.098,0,.077,.091),(.7,.098,.003,.088,.100),(.83,.098,.004,.096,.110),(.92,.092,.002,.086,.108),(.985,.086,.0,.074,.098)),
        length=(1,1,1.045),girth=(1,1,1.03),bend=(12,14,20),loose=True))
    return suit(tag,jacket,"",("sleeve","coat"))+suit(tag,canvas," work",("sleeve","coat"))+suit(tag,trousers,"",("leg",))+heads(tag,men,CROP,1700,260)+hands_and_feet(tag,work_gloves)+soft_helmet(tag)+[
        Piece(tag+" Goggles",parked(over_rolls,.0050,6,(1.7050,1.6915,1.6830,1.6780,1.6720,1.6680)),(-.136,1.600,-.215),(.136,1.790,.140),.0012,1000,280,1.2,.005),
    ],looks


class Crew:
    """How one crewman is dressed. His face, what covers it, the goggles and
    a rebel's jacket go by the Face channel, so a gunner and his loader are not
    twins."""
    goggles = {"us":(0,3),"rebels":(1,2)}
    def __init__(self,d,army):
        self.d,self.army = d,army
        self.faces = 4 if army in self.goggles else 2
        if army=="rebels":
            self.tops = {"":(0,1)," work":(2,3)}

    def head(self):
        for k,name in enumerate(("Head","Head B")):
            self.d.skull(name,range(k,self.faces,2))

    def helmet(self):
        self.d.hang("Head","Helmet")
        if self.army in ("us","china"):
            self.d.hang("Head","Chin strap")
            self.d.hang("Head","Boom")
        if self.army in self.goggles:
            self.d.face("Goggles",self.goggles[self.army])

    def kit(self):
        from people import nape
        self.d.hang("Chest","Lead",skin=nape)
        if self.army=="us":
            self.d.hang("Chest","Holster")
        elif self.army!="rebels":
            # A padded jacket hangs loose. Overalls have a belt, drawn tighter
            # than over a coat.
            self.d.hang("Hips","Belt",(0,.985*(1-SNUG),0),scale=SNUG)
            self.d.hang("Hips","Holster",*HIP)
