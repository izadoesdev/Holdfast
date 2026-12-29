"""What each army wears: its cloth, helmet, armour, webbing and packs.

Every item is a sculpt in metres on the straight-standing body (Y up, -Z
forward), or round its own origin when people.py hangs several of it. Sizes
come from issued equipment; the notes name the item each one follows.
"""
from functools import cached_property, lru_cache
from math import asin, cos, pi, sin

import numpy as np

import arms
import controllers
import gunteams
import launchers
import marksmen
import missiles
import rockets
from machines import AID_INK, AID_TRACE
from wardrobe import option
from soldier import (Cloth, Look, Piece, along, boot, capsule, ease, ellipsoid, eyelids, fatigues, features,
                     fist, footprint, frame, glove, head, join, lacing, noise, open_hand, path, plate, polygon, rod, slab, strap, turned)
from uniform import Sheet, camouflage, tone

prints = lru_cache(None)(camouflage)


# ----------------------------------------------------------------- fittings

def band(v,centre,half):
    return np.abs(v-centre)-half


def cable(p,points,r,n=12,ends=None):
    """A lead or hose hanging in a smooth curve through points."""
    from scipy.interpolate import CubicSpline
    q = np.asarray(points,float)
    t = np.r_[0,np.cumsum(np.linalg.norm(np.diff(q,axis=0),axis=1))]
    radii = np.interp(np.linspace(0,1,n+1),np.linspace(0,1,len(np.atleast_1d(r))) if np.ndim(r) else (0,1),r if np.ndim(r) else (r,r))
    return path(p,CubicSpline(t,q)(np.linspace(0,t[-1],n+1)),radii,.0008)


def buckle(c,at,turn=None,size=1.,material="polymer"):
    """A side-release buckle, 25 mm webbing."""
    p = (c.p-np.asarray(at,float))
    if turn is not None:
        p = p@np.asarray(turn)
    p = p/size
    d = slab(p,(0,0,0),(.0165,.0215,.0052),.0028)
    if not c.plain:
        d = np.maximum(d,-slab(p,(0,-.0150,0),(.0118,.0022,.02),.0008))
        d = np.maximum(d,-slab(p,(0,.0165,0),(.0118,.0018,.02),.0008))
        for s in (-1,1):
            d = np.maximum(d,-slab(p,(s*.0108,.003,-.004),(.0011,.0085,.004),.0005))
    return c.add(d*size,material)


def ladder(c,base,across,rows,half,lift=.0021,material="web",gap=.038,phase=0):
    """PALS webbing: 25 mm rows, tacked every 38 mm so a clip can pass."""
    if c.plain:
        return c
    tack = np.abs(((across+phase)/gap+.5)%1-.5)*gap
    bow = lift*np.clip(.45+tack/.012,0,1)
    for y in rows:
        c.coat(np.maximum(np.maximum(band(c.y,y,.0122),np.abs(across)-half),np.abs(c.d)-.012),bow,material)
        c.cut(np.maximum(np.maximum(np.abs(tack)-.0007,band(c.y,y,.0095)),np.abs(c.d)-.0014)+.0002)
    return c


def pouch(c,half,at=(0,0,0),turn=None,material="gear",bulge=.004,r=.012,lumps=.0016,seed=3,flap=None,flap_material=None,sag=.0):
    """A sewn bag: full in the middle, pinched at its seams."""
    p = c.p-np.asarray(at,float)
    if turn is not None:
        p = p@np.asarray(turn)
    h = np.asarray(half,float)
    u = np.clip(np.abs(p)/h,0,1.2)
    full = bulge*np.clip(1-u[:,0]**2,0,1)*np.clip(1-u[:,1]**2,0,1)
    d = slab(p,(0,0,0),h,r)-full
    if sag:
        d -= sag*np.clip(-p[:,1]/h[1],0,1)*np.clip(1-u[:,0]**2,0,1)
    if not c.plain:
        d = d-lumps*noise(p,34,seed,2)-.0006*noise(p,95,seed+1,2)
        # Bound seams stand out along the front edges.
        ridge = np.abs(np.maximum(u[:,0]*h[0]-h[0],u[:,1]*h[1]-h[1])+.0035)
        front = (p[:,2]<-h[2]+r*1.2)
        d = d-.0011*np.exp(-(ridge/.0016)**2)*front
    c.add(d,material)
    if flap:
        # A lid folded over the mouth with a pull tab.
        low = h[1]-flap
        lid = slab(p,(0,h[1]-flap/2+.002,-.0015),(h[0]+.0022,flap/2+.0035,h[2]+.0028),r*.8)-full*.8
        if not c.plain:
            lid = lid-.0009*noise(p,40,seed+5,2)
        c.add(np.maximum(lid,low-p[:,1]-.0012*np.cos(p[:,0]*90)),flap_material or material)
    return p


# ------------------------------------------------------------------- cloth

def limb_sheet(kind,cloth,seed,girth,y0,y1):
    s = Sheet(girth,y1-y0,cloth,seed)
    s.y,s.low = s.v+y0,y0
    s.at = lambda y:y-y0
    s.kind = kind
    return s


def combat_trousers(cloth,seed,spec):
    """Army Combat Uniform trousers: cargo and calf pockets, double knee."""
    s = limb_sheet("leg",cloth,seed,.60,.158,.985)
    side,front = .5*s.width,.75*s.width
    s.seam(s.around(side))
    s.seam(s.around(0),double=False)
    s.patch(s.box(front+.004,s.at(.515),.205,.235,.03),.0010,turn=.05,stitched="double")
    s.patch(s.box(side+.022,s.at(.705),.170,.205,.012,-4),.0012,.013,turn=.08,stitched="double")
    s.seam(s.box(side+.022,s.at(.705),.10,.30,.001,-4),double=False,depth=.0008,where=s.box(side+.022,s.at(.690),.16,.16,.01,-4))
    s.patch(s.box(side+.022,s.at(.795),.178,.066,.008,-4),.0016,.004,turn=-.06)
    s.patch(s.box(side-.010,s.at(.345),.108,.128,.010,3),.0011,.006,turn=.1)
    s.patch(s.box(side-.010,s.at(.402),.114,.046,.007,3),.0014,.003,turn=-.1)
    s.stitch(s.y-.190)
    s.stitch(s.y-.197)
    knee = np.exp(-(s.around(front)/.075)**2-((s.y-.51)/.085)**2)
    s.dust(.30*np.exp(-(s.y-.158)/.10)+.26*knee+.06)
    return s


def combat_sleeve(cloth,seed,spec):
    """A shoulder pocket behind hook-and-loop, doubled elbow, tabbed cuff."""
    s = limb_sheet("sleeve",cloth,seed,.43,.838,1.439)
    out,back = .5*s.width,.25*s.width
    s.seam(s.around(back+.02),where=.90-s.y)
    s.seam(s.around(0),double=False)
    s.patch(s.box(back,s.at(1.095),.135,.205,.028),.0010,stitched="double")
    s.patch(s.box(out,s.at(1.255),.128,.152,.010),.0013,.006,stitched="double")
    s.patch(s.box(out,s.at(1.322),.134,.040,.007),.0016,.003)
    s.patch(s.box(out,s.at(1.275),.092,.050,.005),.0009,cloth=spec["pile"],rough=.98)
    s.patch(s.box(out,s.at(1.213),.080,.052,.005),.0009,cloth=spec["pile"],rough=.98)
    s.seam(s.y-.886,double=False,depth=.0012)
    s.patch(s.box(out-.02,s.at(.862),.095,.034,.006),.0014,.002)
    elbow = np.exp(-(s.around(back)/.06)**2-((s.y-1.10)/.07)**2)
    s.dust(.05+.24*elbow+.16*np.exp(-(s.y-.838)/.06))
    return s


def combat_coat(cloth,seed,spec):
    """Fly front, slanted chest pockets, yoke and a stitched hem."""
    s = limb_sheet("coat",cloth,seed,1.08,.842,1.496)
    front,back = .25*s.width,.75*s.width
    for side in (0,.5):
        s.seam(s.around(side*s.width))
    s.patch(s.box(front+.012,s.at(1.15),.058,.70,.002),.0014,stitched="double")
    s.seam(s.around(front-.017),double=False)
    for e in (-1,1):
        s.patch(s.box(front+e*.105,s.at(1.300),.135,.150,.008,e*9),.0012,.004,turn=.1*e)
        s.patch(s.box(front+e*.105,s.at(1.362),.142,.046,.007,e*9),.0014,.002,turn=-.1*e)
        s.patch(s.box(front+e*.105,s.at(1.392),.125,.026,.003,e*3),.0008,cloth=spec["pile"],rough=.98)
        s.seam(s.around(back+e*.145)+.04*(s.y-1.1)*e,double=False,where=1.0-s.y)
    s.seam(s.y-1.355-.02*np.cos(s.around(back)*9),where=np.abs(s.around(back))-.25)
    s.stitch(s.y-.862)
    s.stitch(s.y-.869)
    s.dust(.06+.14*np.exp(-(s.y-.842)/.05))
    return s


def eased(sleeve):
    """A draped sleeve without the short, tight gathers at the armhole. The
    folds at the elbow stay."""
    from scipy.ndimage import gaussian_filter
    shoulder = ease((np.linspace(.838,1.439,len(sleeve))-1.215)/.076)
    smooth = gaussian_filter(sleeve,(3.1,2.8,0),mode=("nearest","wrap","nearest"))
    return sleeve+(smooth-sleeve)*shoulder[:,None,None]


def suit(army,spec,cut="",garments=("leg","sleeve","coat")):
    """The five cloth tubes of one uniform, or one cut of some of them where
    the men of an army dress differently."""
    shape = fatigues(army+cut.replace(" ","-"),spec["seed"],garments,**spec.get("cut",{}))
    cloth = lambda part:spec[part] if isinstance(spec[part],(str,np.ndarray)) else prints(*spec[part])
    out = []
    # Close enough rings for the folds to break the outline, closest where a
    # joint creases.
    many = spec.get("rings",1.)
    ring = lambda n:round(n*many)
    knee = np.sort(np.concatenate((np.linspace(0,1,ring(36)),np.linspace(.36,.52,8))))
    elbow = np.sort(np.concatenate((np.linspace(0,1,ring(33)),np.linspace(.37,.52,7))))
    hem = np.concatenate((np.linspace(0,.40,ring(10))[:-1],np.linspace(.40,1,ring(18))))
    finish = dict(crease=spec.get("crease",.5),density=spec.get("density",1.))
    for side in "RL":
        for name,part,draw,near,far in (
                ("Leg","leg",spec.get("trousers",combat_trousers),(knee,ring(32)),(9,9)),
                ("Sleeve","sleeve",spec.get("sleeves",combat_sleeve),(elbow,ring(28)),(8,8))):
            if part in garments:
                s = draw(cloth(part),spec["seed"]*7+len(out),{**spec,"side":side})
                grid = eased(shape[part+side]) if part=="sleeve" else shape[part+side]
                out.append(Cloth(f"{army} {name}{cut} {side}",grid,s.flip() if side=="L" else s,near,far,**finish))
    if "coat" in garments:
        s = spec.get("coats",combat_coat)(cloth("coat"),spec["seed"]*7+9,spec)
        out.append(Cloth(f"{army} Coat{cut}",shape["coat"],s,(hem,ring(48)),(8,14),**finish))
    return out


# ------------------------------------------------------ boots, hands, heads

def boots(c):
    d = boot(c.p,None if c.plain else LACES())
    c.add(d,"suede")
    x,y,z = c.x,c.y,c.z
    if c.plain:
        # The same last on a plain slab. The bake draws the lugs.
        slab = np.maximum(np.maximum(footprint(c.p)*.8-.0040,y-.0265),np.maximum(z-.086,-.2-z))
        c.d = np.maximum(np.minimum(d,slab),.0012-y)
        return
    shell = boot(c.p)
    c.stain(np.maximum(y-.0275,-(shell-.0005)),"sole")
    c.stain(np.maximum(np.maximum(np.abs(z-.0)-.05,.055-y),y-.19),"canvas")
    c.stain(.1935-y,"canvas")
    lace = np.min([path(c.p,q,[r]*len(q),.0008) for q,r in LACES()],axis=0)
    c.stain(lace-.0006,"lace")


LACES = lru_cache(None)(lacing)


def gloves(c):
    c.add(glove(c.p,c.plain,c.skin),"glove")
    if c.plain:
        return
    x,y,z = c.x,c.y,c.z
    bare = fist(c.p)
    reach = np.stack([along(c.p,i) for i in range(4)])
    near = (reach[:,4]-reach[:,3]).argmin(0)
    s,up,_,r,_ = np.take_along_axis(reach,near[None,None],0)[0]
    beyond_ = s>.004
    # Leather on the palm and the inside of every finger, the padded bar over
    # the knuckles, webbing on the wrist.
    c.stain(np.maximum(np.where(beyond_,up+.12*r,x-.0095-.10*(y-.75)),y-.824),"palm")
    c.stain(np.maximum(.0012-(bare-c.d),np.maximum(np.abs(s)-.0125,-up)),"guard")
    c.stain(np.maximum(np.abs(y-.850)-.0118,.0374-np.hypot(x-.002,z*.93)),"guard")


def mask_edge(p,style):
    """Distance from the turned hem, negative on the fabric."""
    x,y,z = np.abs(p[:,0]),p[:,1],p[:,2]
    # Drape just below the glasses, close round the bridge, then up over the ears.
    top = 1.589+.011*np.exp(-(x/.021)**2)+.052*ease((z+.104)/.085)
    if style in ("hood","mesh"):
        slit = np.hypot(np.maximum(x-.035,0),y-1.614)-.018
        return np.minimum(y-top,-np.maximum(slit,z+.065))
    return y-top


def face_wrap(c,skull,style):
    """A doubled hem, a pulled panel over the nose and gathered folds beneath.
    The fabric is part of the head, so its fit follows every jaw and neck pose."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    hem = mask_edge(p,style)
    loose = style in ("gaiter","scarf")
    front = ease((-z-.042)/.056)
    # Tension from the tip of the nose down to the chin. A looser wrap
    # bridges the hollow below the jaw rather than tracing the airway.
    drape = join(skull,ellipsoid(p,(0,1.557,-.109),(.035,.041,.031)),.016)
    if loose:
        drape = join(drape,ellipsoid(p,(0,1.506,-.066),(.046,.030,.043)),.021)
    pull = y-1.546+.38*x+.12*c.x-.16*(z+.105)
    # Compress the slack at the chin cup and where the straps cross the jaw.
    held = ease((1.547-y)/.03)*front+ease((x-.038)/.02)*ease((1.581-y)/.04)
    slack = ease(-hem/.014)*ease((y-1.477)/.025)*(1-np.minimum(held,1))
    fold = (.0034 if loose else .0019)*slack*(.38+.62*front)
    wave = np.sin(228*pull+1.8*np.sin(63*z))+.48*np.sin(414*pull+3.4*np.sin(52*c.x))
    lift = .0024+fold*(.74+.52*wave)
    if not c.plain:
        lift += .0008*noise(p,60,51,2)+.0008*np.exp(-((hem+.006)/.0015)**2)
        if not loose:
            lift += front*.0012*np.exp(-(x/.0017)**2)
    c.add(np.maximum(drape-lift,hem),"mask",.0012)
    c.add(np.hypot(hem+.0018,drape-.0024)-.0019,"mask",.0012)
    # Tuck the folds under the jaw. Carry the same pressure into the skin
    # beneath them so it cannot poke through the cloth on the lighter mesh.
    c.d += .0055*np.exp(-((x-.049)/.018)**2-((y-1.520)/.024)**2-((z+.097)/.029)**2)
    c.d += .0011*np.exp(-((x-.061)/.012)**2-((y-1.543)/.012)**2-((z+.076)/.018)**2)
    c.d += .0037*np.exp(-((x-.020)/.014)**2-((y-1.520)/.010)**2-((z+.126)/.018)**2)


def maned(q):
    """Where hair grows on a bare head: back from the temples, round the ear
    and down to the nape."""
    x,y,z = np.abs(q[:,0]),q[:,1],q[:,2]
    line = np.interp(z,(-.130,-.112,-.092,-.070,-.045,-.022,-.004,.012,.050,.085),(1.6790,1.6775,1.6750,1.6640,1.6540,1.6380,1.6170,1.6080,1.5760,1.5700))
    # Recede on either side of the forelock and roll into the sideburns.
    part = q[:,0]-.005
    line += .014*ease((np.abs(part)-.009)/.043)*ease((-z-.055)/.041)
    line += .0035*np.sin(156*part+84*z)+.0016*np.sin(317*part-191*z)
    ear = np.hypot((y-1.6120)/.034,(z-.0010)/.0190)
    return ease((y-line+.006)/.025)*ease((ear-.92)/.25)


def mane(c,q,skull,full):
    """Short hair on a bare head, pushed back off the forehead."""
    where = maned(q)
    lift = full*where**2*(.0035+.0060*ease((c.y-1.668)/.055))
    if not c.plain:
        # Combed back over the top and down at the sides.
        top = ease((c.y-1.690)/.030)
        over,down = np.stack((c.x,c.y*.6,c.z*.12),1),c.p*np.array((1,.17,.50))
        lift += where*full*(.0016*(noise(over,190,63,2)*top+noise(down,190,64,2)*(1-top))+.0008*(noise(over,520,65,1)*top+noise(down,520,66,1)*(1-top)))
    c.add(skull-lift+.0011,"hair")


def masked_head(style,locks=0.,**build):
    def sculpt(c):
        q = features(c.p,**build)
        skull = head(q,c.plain)
        c.add(skull,"skin")
        if locks:
            mane(c,q,skull,locks)
        face_wrap(c,skull,style)
        if not c.plain:
            u,v,upper,lower = eyelids(q)
            c.stain(np.maximum.reduce((v-upper,lower-v,.01*(np.abs(u)-1),q[:,2]+.098)),"eye")
    return sculpt


def complexion(style,skin,hair,iris,locks=0.,**build):
    """The fabric takes the army's own dyes. Only the eye opening and any
    uncovered hair need a complexion."""
    def detail(v,n,bend,label,rgb,rough,metal):
        from soldier import STUFF
        q = features(v,**build)
        x,y,z = np.abs(q[:,0]),q[:,1],q[:,2]
        eye = label==STUFF.index("eye")
        skin_ = label==STUFF.index("skin")
        cloth = label==STUFF.index("mask")
        hem = mask_edge(v,style)
        if np.any(skin_ & (hem<-.002)) or not cloth.any():
            raise ValueError(f"{style} leaves exposed skin under the wrap")
        damp = np.exp(-(x/.025)**2-((y-1.548)/.019)**2)*ease((-z-.09)/.03)
        shade = 1-.19*damp-.22*np.exp(-((hem+.004)/.0014)**2)
        if style=="mesh":
            vents = np.cos(x*1020)*np.cos(y*1110)
            shade -= .36*ease((vents-.32)/.5)*ease((1.588-y)/.018)
        elif style=="scarf":
            # A diamond check, wound diagonally like the matching neck scarf.
            u = .087*np.arctan2(v[:,0],.025-z)
            w = y+.36*np.hypot(x,z)
            lines = np.minimum(np.abs(((u+w)/.013)%1-.5),np.abs(((u-w)/.013)%1-.5))
            shade *= .67+.33*ease((lines-.085)/.10)
        rgb[cloth] *= shade[cloth,None]
        rough[cloth] -= .08*damp[cloth]
        pores = noise(v,620,5,2)
        orbit = np.exp(-((x-.0315)/.025)**2-((y-1.613)/.013)**2)
        c = tone(skin)*(1+.07*pores+.06*noise(v,60,3,3)-.18*orbit-.2*np.clip(-bend,0,1))[:,None]
        t = np.clip((x-.0125)/.036,0,1)
        line = 1.629+.0038*np.sin(t*2.6)-.0032*t*t
        brow = np.exp(-((y-line)/(.0047-.0025*t))**2)*ease((x-.0075)/.0075)*ease((.0535-x)/.014)*(z<-.085)
        scalp = 0 if locks else ease((y-1.669+.50*np.maximum(z+.055,0))/.007)
        hairline = np.clip((brow+scalp)*(.86+.7*pores),0,1)[:,None]
        c = c*(1-hairline)+tone(hair)*.80*hairline
        u,lid,upper,_ = eyelids(q)
        lash = np.exp(-((lid-upper-.00045)/.00115)**2)*ease((1.10-np.abs(u))/.24)*(z<-.098)
        c *= (1-.72*lash)[:,None]
        rgb[skin_] = np.clip(c[skin_],0,1)
        rough[skin_] = .64+.07*pores[skin_]
        r = np.hypot(x-.0309,y-1.6129)
        white = tone("a99b90")*(1-.47*np.clip(np.abs(u),0,1)-.32*ease(lid/.004))[:,None]
        ring = ease((.0064-r)/.0007)[:,None]
        ball = white*(1-ring)+tone(iris)*(1-.56*ease((r-.0040)/.0018))[:,None]*ring
        pupil = ease((.0029-r)/.0005)[:,None]
        ball = ball*(1-pupil)+tone("0b0a09")*pupil
        rgb[eye],rough[eye] = ball[eye],.32
        if locks:
            grown = label==STUFF.index("hair")
            lock = noise(v*np.array((1,.16,.5)),210,67,2)
            fine = noise(v*np.array((1,.07,.4)),760,68,1)
            # Fade the roots across both materials so the mesh boundary
            # cannot print a hard line into the colour map.
            coverage = maned(q)
            coverage += coverage*(1-coverage)*(1.5*lock+.8*fine)
            blend = np.clip(coverage,0,1)[:,None]
            grey = tone(hair)*(.99+.30*lock+.24*fine+.16*np.clip(bend,-1,1))[:,None]
            scalp = grown | skin_
            rgb[scalp] = np.clip(c+(grey-c)*blend,0,1)[scalp]
            rough[grown] = np.clip(.66+.10*lock,.4,.9)[grown]
        return rgb,rough,metal
    return detail


# --------------------------------------------------------------------- U.S.

def us_shell(p,grow=0):
    return ellipsoid(p,(0,1.6525,-.0265),(.1045+grow,.1055+grow,.1285+grow))


def us_brim(z):
    from scipy.interpolate import PchipInterpolator
    k = PchipInterpolator((-.2,-.150,-.105,-.068,-.040,.028,.058,.085,.2),(1.660,1.658,1.650,1.643,1.652,1.652,1.622,1.606,1.602))
    return k(np.clip(z,-.2,.2))


# Field fits: US Army 236891, DVIDS 8916994 and 8944954, CNR 20221205/526084963.
def shroud_lock(c):
    """The shoe stays on the brow when the optic is off. Two hinge pins
    cross the sliding arm, the release lever lies beside the right pin."""
    p = c.p
    c.add(slab(p,(0,1.708,-.147),(.017,.023,.012),.004,turned("x",-24)),"black")
    c.add(slab(p,(0,1.710,-.158),(.012,.017,.009),.003),"hardware")
    c.add(rod(p,(-.022,1.723,-.164),(.022,1.723,-.164),.009),"polymer")
    c.add(slab(p,(.019,1.706,-.163),(.004,.016,.005),.003,turned("x",15)),"black")
    if not c.plain:
        c.cut(slab(p,(0,1.705,-.168),(.006,.009,.004),.001))
        for x in (-.021,.021):
            c.add(rod(p,(x,1.723,-.164),(1.13*x,1.723,-.164),.004),"steel")


def helmet_camera(c):
    """A wide-angle camera clamped to the shroud, with a recessed port."""
    shroud_lock(c)
    p = c.p
    c.add(slab(p,(0,1.738,-.164),(.016,.017,.008),.003),"black")
    c.add(slab(p,(0,1.754,-.165),(.031,.021,.015),.005),"polymer")
    c.add(slab(p,(.014,1.757,-.181),(.014,.014,.004),.004),"black")
    c.add(rod(p,(.014,1.757,-.183),(.014,1.757,-.190),.0115),"rubber")
    c.add(slab(p,(-.014,1.754,-.180),(.010,.009,.0018),.001),"glass")
    if not c.plain:
        c.cut(rod(p,(.014,1.757,-.194),(.014,1.757,-.187),.009),material="glass")
        c.add(ellipsoid(p,(.014,1.757,-.187),(.0075,.0075,.002)),"glass")
        c.add(rod(p,(-.016,1.773,-.165),(-.016,1.777,-.165),.006),"black")


def helmet_light(c):
    """Offset clamp, swivel, torch and crenellated bezel on the side rail."""
    p = c.p
    c.add(slab(p,(-.101,1.677,-.071),(.012,.010,.021),.003,turned("y",-18)),"black")
    c.add(rod(p,(-.100,1.678,-.072),(-.121,1.678,-.072),.012),"hardware")
    c.add(rod(p,(-.116,1.690,-.040),(-.116,1.690,-.118),.0115),"polymer")
    c.add(rod(p,(-.116,1.690,-.101),(-.116,1.690,-.134),.013,.016),"black")
    c.add(rod(p,(-.116,1.690,-.126),(-.116,1.690,-.136),.0168),"hardware")
    if c.plain:
        return
    for z in (-.053,-.081,-.098,-.115):
        c.add(rod(p,(-.116,1.690,z),(-.116,1.690,z-.003),.0135),"rubber")
    c.cut(rod(p,(-.116,1.690,-.140),(-.116,1.690,-.1325),.013),material="steel")
    c.add(rod(p,(-.116,1.690,-.132),(-.116,1.690,-.1335),.009),"glass")


def crown_beacon(c):
    """Low-profile unlit strobe under two crossed retention cords."""
    p = c.p
    c.add(slab(p,(0,1.757,-.018),(.025,.007,.040),.005),"black")
    c.add(slab(p,(0,1.766,-.018),(.022,.009,.034),.007),"hardware")
    c.add(slab(p,(0,1.774,-.026),(.017,.007,.021),.005),"pads")
    for s in (-1,1):
        c.add(path(p,((s*.032,1.747,-.060),(s*.020,1.771,-.050),(-s*.017,1.776,-.005),(-s*.031,1.748,.020)),
                   (.003,.0025,.0025,.003),.001),"black")
    if not c.plain:
        c.add(slab(p,(0,1.775,.001),(.010,.0025,.0045),.002),"rubber")
        c.add(slab(p,(0,1.780,-.026),(.014,.0018,.018),.0015),"polymer")


def helmet_scrim(c,woodland):
    """Staggered strips of cut cloth threaded through a crown net. Each
    strip curls out from its fastening and splits into uneven fingers."""
    p,x,y,z = c.p,c.x,c.y,c.z
    a = np.arctan2(x,-z-.0265)
    t = np.arctan2(y-1.653,np.hypot(x,(z+.0265)*.82))
    # Keep the shroud free and the nape clear of the pack in prone poses.
    shell = ru_shell(p) if woodland else us_shell(p)
    if woodland:
        a += .48
    edge = np.maximum.reduce((1.659-y+.012*np.cos(5*a)+.008*np.sin(11*a),
                               np.minimum(.037-np.abs(x),-z-.104),z-.089))
    row = t*.106+.008*np.sin(4*a)+.005*np.cos(7*a)
    # The close mesh follows the folds underneath the cut ends. Thinning all
    # the individual fingers collapses whole rows of cloth into the crown.
    fade = ease((1.46-t)/.57)
    if c.plain:
        ripple = np.sin(a*(18 if woodland else 14)+row*44)*np.cos(row*(145 if woodland else 175))
        surface = .009+(.005+.0018*ripple)*fade
        c.add(np.maximum.reduce((shell-surface,-.001-shell,edge)),"web")
        return
    c.add(np.maximum(np.abs(shell-.004)-.005,edge),"web")
    for layer in (0,1):
        across = a*((9 if woodland else 7)+layer)/pi+.45*layer+.33*np.sin(51*row+layer)
        down = row/(.043 if woodland else .036)+.48*layer+.13*np.sin(a*8+layer)
        phase = np.floor(across)*4.32+np.floor(down)*7.77+layer*5
        u,v = (across%1-.5)*.034,down%1
        split = .003*np.sin(380*u+phase)
        leaf = np.maximum(np.abs(u)-.012-.002*np.cos(phase)-split,np.abs(v-.53)*.036-.013+split)
        # Taper the gathered cloth where the rows meet over the crown.
        curl = (.008+.002*np.cos(phase)+.004*layer)*(1-.80*v)*fade
        rise = (.002+curl)*ease((.002-leaf)/.0045)
        cover = np.maximum.reduce((shell-.008-rise,.002-shell,edge))
        c.add(cover,"cover" if layer else "trim",.0006)
    c.d += .0013*noise(p,110,117,2)
    c.stain(np.maximum(.53-noise(p,46,54,1),.008-shell),"pile")


def cap_light(c):
    """An elastic headlamp around a knitted or billed cap."""
    p = c.p
    shell = dome(p,(0,1.652,-.0255),(.084,.0905,.112))
    c.add(np.maximum(np.abs(shell-.006)-.003,band(c.y+.18*c.z,1.650,.011)),"strap")
    c.add(slab(p,(0,1.674,-.142),(.034,.017,.007),.005),"rubber")
    c.add(slab(p,(0,1.674,-.153),(.026,.015,.011),.005),"lemon")
    c.add(rod(p,(0,1.674,-.158),(0,1.674,-.172),.014),"black")
    c.cut(rod(p,(0,1.674,-.175),(0,1.674,-.168),.010),material="steel")
    c.add(rod(p,(0,1.674,-.167),(0,1.674,-.169),.006),"glass")


def us_helmet(c):
    """High-cut combat helmet under a fabric cover, with side rails, a night
    vision shroud and a counterweight pouch at the back (NG-IHPS pattern)."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    brim = us_brim(z)
    d = us_shell(p)
    if not c.plain:
        # The cover pulls into soft creases towards its drawn hem.
        low = np.clip(1-(y-brim)/.05,0,1)
        d = d-.0011*noise(p*np.array((1,.45,1)),62,8,2)*(.35+.9*low)-.0007*noise(p,28,4,2)
        for seam in (np.abs(x-.045-.05*np.clip(z+.10,0,.05)),):
            d = d+.0013*np.exp(-(seam/.0012)**2)-.0008*np.exp(-((seam-.004)/.002)**2)
    d = np.maximum(d,brim-y)
    c.add(d,"cover")
    c.cut(us_shell(p,-.0125),material="pads")
    # Rolled rubber edge.
    edge = np.maximum(np.abs(us_shell(p,-.0045))-.0072,np.abs(y-brim-.001)-.0042)
    c.add(edge,"rubber",.002)
    shell = us_shell(p)
    # Side rail: a long casting with accessory slots.
    rail = np.maximum(np.maximum(shell-.0085,-(shell+.004)),polygon(z,y,((-.112,1.664),(-.104,1.685),(-.060,1.694),(-.020,1.690),(.030,1.680),(.052,1.662),(.040,1.655),(-.030,1.6605),(-.060,1.653))))
    c.add(rail,"hardware",.002)
    if not c.plain:
        for a,b,w in ((-.098,1.6755,.0085),(-.070,1.6795,.0125),(-.036,1.6785,.0125),(-.002,1.6745,.0125),(.028,1.6695,.0085)):
            slot = np.maximum(np.maximum(np.abs(z-a)-w,np.abs(y-b)-.0032),.0045-shell)
            c.cut(slot-.0006)
        for a,b in ((-.084,1.678),(-.019,1.6865),(.013,1.6665)):
            c.add(np.maximum(np.hypot(z-a,y-b)-.0034,band(shell,.004,.006)),"black")
    # Shroud on the brow, with its lanyard.
    shroud = np.maximum(np.maximum(shell-.0072,-(shell+.004)),np.maximum(polygon(x,y,((0,1.742),(.012,1.742),(.0215,1.722),(.0215,1.690),(.014,1.678),(0,1.678))),z+.05))
    c.add(shroud,"hardware",.0015)
    if not c.plain:
        c.cut(np.maximum(np.maximum(x-.0105,np.abs(y-1.708)-.0175),.0035-shell)-.0006)
        for a,b in ((0,1.7345),(.0155,1.6875)):
            c.add(np.maximum(np.maximum(np.hypot(x-a,y-b)-.0032,band(shell,.0034,.0054)),z+.05),"black")
        for a in (-.6,.6):
            cord = np.maximum(np.abs(us_shell(p,.0016))-.0014,np.abs((y-1.700)-a*(c.x-np.sign(a)*.018))-.0016)
            c.add(np.maximum.reduce((cord,z+.03,.02-x,brim+.003-y)),"black")
        # Loop panels for lights and markers, left blank.
        for region in (np.maximum(np.hypot(z+.018,x-.020)-.030,1.72-y),np.maximum(np.maximum(np.abs(z-.045)-.022,np.abs(y-1.705)-.017),.03-x)):
            c.coat(np.maximum(region,np.abs(shell)-.01),.0010,"pile")
    # Counterweight pouch.
    n = pouch(c,(.040,.026,.013),(0,1.668,.1075),turned("x",-14),"gear",.003,.009,.0008,5,.018)
    return n


def headset(c):
    """Electronic ear cups hung from the rails, with a boom microphone."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    k = turned("z",7)
    cup = slab(q,(.0985,1.611,-.002),(.0165,.0400,.0315),.0150,k)
    c.add(cup,"cups")
    c.add(slab(q,(.0830,1.611,-.002),(.0090,.0420,.0340),.0085,k),"rubber")
    if not c.plain:
        c.cut(np.maximum(np.abs(slab(q,(.1005,1.611,-.002),(.0165,.0335,.0250),.0140,k))-.0009,.114-x))
    # Keep the swivel, fork and microphone joined even on the distance mesh.
    c.add(slab(q,(.111,1.667,-.004),(.009,.012,.019),.004),"polymer")
    for side in (-1,1):
        c.add(capsule(q,(.115,1.666,side*.008-.004),(.114,1.617,side*.020-.004),.0032),"black")
        c.add(rod(q,(.109,1.617,side*.020-.004),(.120,1.617,side*.020-.004),.006),"polymer")
    c.add(path(p,((-.108,1.585,-.012),(-.103,1.570,-.045),(-.082,1.556,-.095),(-.058,1.549,-.134)),(.0032,.003,.0028,.003)),"black")
    c.add(ellipsoid(p,(-.050,1.549,-.142),(.013,.0075,.0085)),"foam")
    c.add(path(p,((.108,1.592,.019),(.113,1.588,.042),(.079,1.609,.069),(.037,1.657,.102)),(.0035,.003,.003,.003)),"black")
    if c.plain:
        return
    c.add(slab(q,(.1140,1.617,-.004),(.0030,.0170,.0120),.0028,k),"hardware",.001)
    for a in (-.008,.0,.008):
        c.cut(slab(q,(.1175,1.590,a-.003),(.004,.0045,.0014),.0006,k))


def chin_strap(c,cup=True):
    """Four-point harness in webbing, with a chin cup or a plain band."""
    p = c.p.copy()
    p[:,0] = np.abs(p[:,0])
    t = .0026 if not c.plain else .0036
    front = ((.0925,1.656,-.066),(.0805,1.612,-.066),(.0690,1.568,-.062))
    rear = ((.0915,1.650,.042),(.0835,1.612,.014),(.0690,1.568,-.050))
    lower = ((.0695,1.568,-.0605),(.0580,1.5310,-.0840),(.0350,1.5030,-.1140),(.0180,1.4990,-.1222),(.0,1.4975,-.1272))
    out = (1,.12,-.15)
    c.add(strap(p,front,.0165,t,out),"strap")
    c.add(strap(p,rear,.0165,t,(1,0,.1)),"strap")
    c.add(strap(p,lower,.0165,t,((.8,-.3,-.5),(.62,-.45,-.65),(.3,-.65,-.70),(.1,-.70,-.72))),"strap")
    if cup:
        cup = np.abs(ellipsoid(p,(0,1.5140,-.1130),(.0245,.0185,.0215)))-.0020
        cup = np.maximum(np.maximum(cup,p[:,2]+.1105),p[:,1]-1.5215)
        c.add(cup,"pads",.002)
    if not c.plain:
        buckle_at = p-np.array((.0700,1.5700,-.0640))
        c.add(slab(buckle_at@turned("y",0),(0,0,0),(.0042,.0105,.0115),.0018),"polymer")


def eyewear(lens="lens",frame="black"):
    """Ballistic spectacles: one wrapped lens in a half frame."""
    def glasses(c):
        p,x,y,z = c.p,np.abs(c.x),c.y,c.z
        wrap = ellipsoid(np.stack((x,y,z),1),(0,1.6100,-.0560),(.0740,.1050,.0895))
        outline = polygon(x,y,((0,1.6290),(.030,1.6330),(.058,1.6300),(.068,1.6215),(.066,1.6050),(.050,1.5935),(.026,1.5925),(.0125,1.6030),(.0065,1.6100),(0,1.6120)))
        front = z+.030
        c.add(np.maximum(np.maximum(np.abs(wrap)-.0013,outline),front)-.0003,lens)
        rim = np.maximum(np.maximum(np.maximum(np.abs(wrap-.0004)-.0026,np.abs(outline+.0008)-.0021),front),1.6165-y)
        c.add(rim,frame)
        # Meet the wrapped rim at the hinge, then clear the scarf on the way to the ear.
        arm = path(np.stack((x,y,z),1),((.0675,1.623,-.093),(.075,1.625,-.076),
                   (.080,1.627,-.052),(.081,1.628,-.022),(.079,1.624,.002)),(.0036,.003,.0027,.0026,.0022))
        c.add(arm,frame)
        c.add(path(np.stack((x,y,z),1),((.0055,1.6090,-.1425),(.0095,1.5990,-.1385)),(.0022,.0026)),"rubber")
    return glasses


def torso_ring(p,w,d,e=2.3):
    """Distance outside the coat's own cross section (roughly)."""
    k = (np.abs(p[:,0]/w)**e+np.abs(p[:,2]/d)**e)**(1/e)
    return (k-1)*np.minimum(w,d)*1.12


PLATE = ((-.128,1.100),(.128,1.100),(.137,1.112),(.137,1.335),(.092,1.425),(-.092,1.425),(-.137,1.335),(-.137,1.112))


def us_vest(c):
    """Modular Scalable Vest worn as a plate carrier."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    # Plates curve round the ribs, and their tops lean in with the chest.
    lean = np.clip((y-1.24)/.19,0,1.2)**2
    zf,zb = z-.62*x*x-.020*lean,z+.58*x*x+.014*lean
    outline = polygon(c.x,y,PLATE)
    soft = 0 if c.plain else .0012*noise(p,30,2,2)+.0006*noise(p,90,3,2)
    def panel(zz,centre,half,grow=0):
        u,v = outline-grow+.012,np.abs(zz-centre)-half-.004*np.clip(1-(outline/.09)**2,0,1)*(outline<0)+.012
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.012-soft
    c.add(panel(zf,-.1435,.0205),"gear")
    c.add(panel(zb,.1455,.0195),"gear")
    # Cummerbund round both sides.
    ring = torso_ring(p,.1865,.130)
    band_ = np.maximum(np.maximum(np.abs(ring-.0085)-.0068,np.abs(y-1.165)-.066),.085-x)
    c.add(band_-soft,"gear",.006)
    # Shoulder straps over the collarbone, padded.
    line = np.array(((.097,1.398,-.128),(.101,1.432,-.104),(.105,1.455,-.067),(.107,1.468,-.022),(.107,1.468,.026),(.105,1.453,.076),(.101,1.430,.110),(.097,1.396,.136)))
    way = [(0,.6,-1),(0,.9,-.6),(0,1,-.3),(0,1,0),(0,1,.3),(0,.9,.6),(0,.6,1)]
    c.add(strap(q,line,.062,.0175,way,.007)-soft,"gear",.008)
    if c.plain:
        c.add(slab(q,(0,1.432,.1555),(.040,.010,.006),.004),"web")
        return
    c.coat(np.maximum(np.maximum(np.abs(x-.104)-.0128,1.415-y),np.abs(z)-.118),.0022,"web")
    # Webbing. The front rows stop short of the zip-on panel's edge.
    c.stain(np.maximum(np.abs(outline+.0045)-.0045,np.minimum(zf+.1555,.1560-zb)),"trim")
    ladder(c,None,c.x,[1.128+.0508*i for i in range(4)],.126)
    ladder(c,None,c.x,[1.3315],.120)
    ladder(c,None,np.arctan2(z,x)*.17,[1.125,1.1650,1.2050],.09,phase=.01)
    # Blank loop panel across the chest and one on the back.
    for sign,at,w in ((-1,1.372,.080),(1,1.385,.075)):
        region = np.maximum(np.maximum(x-w,np.abs(y-at)-.0200),-sign*z)
        c.coat(np.maximum(region,np.abs(c.d)-.01),.0013,"pile")
    # Drag handle and the quick-release cable housing.
    c.add(strap(p,((-.050,1.412,.152),(-.040,1.436,.158),(.040,1.436,.158),(.050,1.412,.152)),.026,.0050,(0,.3,1),.002),"web")
    for s in (-1,1):
        buckle(c,(s*.101,1.424,-.128),turned("x",-42),1.0)
        c.add(strap(p,((s*.101,1.408,-.144),(s*.098,1.345,-.158)),.0245,.0024,(0,.2,-1)),"web")
        c.add(strap(p,((s*.188,1.228,-.050),(s*.146,1.228,-.140)),.020,.0024,(s*.6,0,-1)),"web")


def mag_pouch(material="gear",flap="gear"):
    """One twenty-round magazine behind a bungee, its flap tucked down."""
    def sculpt(c):
        pouch(c,(.0410,.0780,.0205),(0,0,0),None,material,.0030,.0085,.0011,7)
        c.add(slab(c.p,(0,.040,-.0005),(.0425,.0400,.0225),.0085)-(0 if c.plain else .0009*noise(c.p,44,9,2)),flap)
        if c.plain:
            return
        ladder(c,None,c.x,[-.052,-.012],.040,phase=.019)
        c.add(strap(c.p,((0,.030,-.0245),(0,-.012,-.0270),(0,-.030,-.0245)),.0250,.0024,(0,0,-1)),"web")
        c.add(slab(c.p,(0,-.034,-.0250),(.0132,.0085,.0022),.0015),"polymer")
        c.coat(np.maximum(np.abs(np.abs(c.x)-.0385)-.0026,c.z+.010),.0012,"trim")
    return sculpt


def utility_pouch(half,rows=2,material="gear",flap=.055):
    """A flapped general-purpose bag with a buckle strap."""
    hx,hy,hz = half
    def sculpt(c):
        pouch(c,half,(0,0,0),None,material,.006,.014,.0018,11,flap,material,.004)
        if c.plain:
            return
        ladder(c,None,c.x,[-hy+.030+.0508*i for i in range(rows)],hx-.004,phase=.019)
        c.add(strap(c.p,((0,hy+.0045,0),(0,hy-.004,-hz-.0060),(0,hy-flap-.030,-hz-.0095)),.0250,.0024,((0,1,-.3),(0,.1,-1))),"web")
        buckle(c,(0,hy-flap-.022,-hz-.0125))
    return sculpt


def belt_pouch(half,material="gear",clasp="polymer",straps=(0,)):
    """A stiff square pouch for a hundred linked rounds, or the steel box they
    come in, its lid held down by wide straps."""
    hx,hy,hz = half
    def sculpt(c):
        pouch(c,half,(0,0,0),None,material,.0035,.0090,.0012,29,hy*.62,material)
        if c.plain:
            return
        ladder(c,None,c.x,[-hy+.0240,-hy+.0580],hx-.0050,phase=.019)
        for x in straps:
            front = [(x,hy+.0040,-hz*.3),(x,hy-.0050,-hz-.0055),(x,hy*.38-.0060,-hz-.0085),(x,hy*.38-.0320,-hz-.0065)]
            c.add(strap(c.p,front,.0380,.0024,((0,1,-.3),(0,.2,-1),(0,.1,-1))),"web")
            buckle(c,(x,hy*.38-.0150,-hz-.0110),size=1.12,material=clasp)
        for s in (-1,1):
            c.coat(np.maximum(np.abs(c.x-s*(hx-.0030))-.0026,np.maximum(c.y-hy*.36,c.z+hz*.4)),.0011,"trim")
    return sculpt


def radio(c):
    """A two-channel team radio in an open pouch, whip folded back."""
    pouch(c,(.0370,.0610,.0240),(0,-.014,0),None,"gear",.002,.009,.0010,13)
    c.add(slab(c.p,(0,.022,.0015),(.0330,.0650,.0195),.005),"radio")
    c.add(rod(c.p,(-.018,.082,.004),(-.018,.110,.004),.0078),"black")
    c.add(cable(c.p,((-.018,.105,.004),(-.021,.190,.016),(-.030,.270,.055)),(.0036,.0024),10),"black")
    if c.plain:
        return
    c.add(rod(c.p,(.004,.084,.002),(.004,.099,.002),.0072),"black")
    c.add(rod(c.p,(.021,.084,.002),(.021,.095,.002),.0062),"black")
    c.cut(slab(c.p,(0,.062,-.019),(.0225,.0100,.0030),.001))
    c.stain(slab(c.p,(0,.062,-.019),(.0225,.0100,.0045),.001),"glass")
    c.add(strap(c.p,((-.040,.020,-.010),(-.030,.022,-.0265),(.030,.022,-.0265),(.040,.020,-.010)),.020,.0024,((-1,0,-.6),(0,0,-1),(1,0,-.6))),"web")
    ladder(c,None,c.x,[-.050],.034,phase=.019)


def knee_pad(c):
    """The pad combat trousers carry over the knee: a cloth pocket round a
    moulded cap that flexes in three."""
    c.add(ellipsoid(c.p,(0,-.008,-.050),(.058,.086,.050)),"gear")
    if c.plain:
        return
    x,y = np.abs(c.x),c.y+.008
    cap = np.hypot(np.maximum(x-.022,0),np.maximum(np.abs(y)-.044,0))-.018
    c.coat(cap,.0030,"polymer")
    c.cut(np.maximum(np.maximum(np.abs(np.abs(y)-.023-.9*x*x)-.0013,cap+.005),np.abs(c.d)-.0016))


def war_belt(c):
    """Padded belt over the coat, with its front buckle."""
    ring = torso_ring(c.p,.1935,.1375)
    wave = 0 if c.plain else .0008*noise(c.p,40,5,2)
    c.add(np.maximum(np.abs(ring-.0060)-.0060,np.abs(c.y-.985)-.0235)-wave-.001,"gear")
    if c.plain:
        c.add(slab(c.p,(0,.985,-.1530),(.030,.0215,.0070),.004),"black")
        return
    c.coat(np.maximum(np.abs(c.y-.985)-.0215,np.abs(c.d)-.012),.0024,"web")
    for a in np.arange(-pi,pi,.225):
        c.cut(np.maximum(np.maximum(np.abs(np.arctan2(c.z,c.x)-a)*.16-.0008,np.abs(c.y-.985)-.018),np.abs(c.d)-.0016))
    c.add(slab(c.p,(0,.985,-.1530),(.0300,.0215,.0055),.003),"black")
    c.cut(np.abs(slab(c.p,(0,.985,-.158),(.0190,.0135,.0060),.003))-.0010)


def assault_pack(c):
    """MOLLE II assault pack: main bag, front pocket, compression straps."""
    p = c.p
    pouch(c,(.150,.205,.066),(0,1.275,.247),None,"gear",.016,.040,.0045,17,sag=.010)
    pouch(c,(.122,.122,.034),(0,1.205,.330),turned("y",180),"gear",.012,.026,.0035,19,sag=.006)
    c.add(cable(p,((.045,1.452,.205),(.076,1.474,.132),(.093,1.483,.060),(.096,1.484,-.026),(.100,1.446,-.112),(.112,1.378,-.158),(.113,1.300,-.168)),.0056 if not c.plain else .0064,18),"tube")
    if c.plain:
        for s in (-1,1):
            c.add(slab(p,(s*.152,1.275,.250),(.010,.150,.030),.008),"gear",.01)
        c.add(slab(p,(0,1.487,.205),(.040,.012,.008),.005),"web",.004)
        return
    # Zips, webbing, straps and the grab handle.
    c.add(np.maximum(np.maximum(np.abs(c.z-.268)-.0042,np.abs(c.d)-.0022),1.20-c.y),"trim")
    back = np.maximum(.300-c.z,np.abs(c.d)-.012)
    for y in (1.120,1.171,1.222,1.273):
        tack = np.abs((c.x/.038+.5)%1-.5)*.038
        region = np.maximum(np.maximum(band(c.y,y,.0122),np.abs(c.x)-.105),back)
        c.coat(region,.0024*np.clip(.4+tack/.012,0,1),"web")
        c.cut(np.maximum(np.maximum(tack-.0007,band(c.y,y,.0095)),np.maximum(back,np.abs(c.d)-.0014))+.0002)
    c.coat(np.maximum(np.maximum(np.abs(c.x)-.070,np.abs(c.y-1.415)-.024),.28-c.z),.0014,"pile")
    for s in (-1,1):
        for y in (1.150,1.370):
            c.add(strap(p,((s*.150,y,.190),(s*.165,y,.250),(s*.148,y,.312),(s*.118,y+(.0 if y>1.2 else .01),.350)),.0250,.0026,((s,0,-.3),(s,0,.3),(s*.7,0,1))),"web")
            buckle(c,(s*.158,y,.286),turned("y",-62*s)@turned("z",90))
        c.add(strap(p,((s*.030,1.470,.196),(s*.030,1.500,.206)),.024,.004,(0,0,1)),"web")
    c.add(strap(p,((-.036,1.497,.206),(.036,1.497,.206)),.026,.006,(0,.4,1),.002),"web")


def us_aid_bag(c):
    """The medic's M9 bag: a clamshell with a round top that opens on a zip to
    its foot, webbing and a loop panel behind, a pocket strapped down below them
    and a lidded pouch on each flank. Its left is kept clear for a stretcher."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    r = .0360
    foot = np.hypot(np.maximum(q[:,0]-.1600+r,0),np.maximum(1.0320-c.y+r,0))+np.minimum(np.maximum(q[:,0]-.1600,1.0320-c.y)+r,0)-r
    side = np.where(c.y>1.3850,np.hypot(np.maximum(q[:,0]-.0500,0),c.y-1.3850)-.1100,foot)
    crown = .0110*np.clip(1-(c.x/.155)**2,0,1)*np.clip(1-((c.y-1.2500)/.23)**2,0,1)
    deep,e = np.abs(c.z-.2380)-.0700-crown,.0240
    shell = np.hypot(np.maximum(side+e,0),np.maximum(deep+e,0))+np.minimum(np.maximum(side,deep)+e,0)-e
    c.add(shell-(0 if c.plain else .0030*noise(p,24,221,2)+.0007*noise(p,90,222,2)),"gear")
    for s in (-1,1):
        pouch(c,(.0350,.0900,.0520),(s*.1920,1.1500,.2360),turned("y",5*s),"gear",.007,.018,.0026,223+s)
        lid = slab(p,(s*.1930,1.2280,.2360),(.0385,.0200,.0560),.012,turned("y",5*s)@turned("z",7*s))
        c.add(lid-(0 if c.plain else .0014*noise(p,34,225+s,2)),"gear",.002)
    pouch(c,(.0900,.0820,.0230),(.0480,1.1280,.3310),turned("y",180),"gear",.011,.024,.0028,226,sag=.005)
    c.add(cable(p,((-.0420,1.4860,.2280),(-.0280,1.5030,.2280),(.0280,1.5030,.2280),(.0420,1.4860,.2280)),.0080,12),"web",.002)
    if c.plain:
        return
    # The zip round its edge under a flap of tape, and pulls of cord.
    rim = np.maximum(np.abs(side)-.0060,1.0700-c.y)
    c.add(np.maximum(np.maximum(np.abs(c.z-.2520)-.0046,np.abs(c.d)-.0024),rim),"trim")
    for s,y in ((-1,1.3300),(1,1.3600),(1,1.3440)):
        c.add(cable(p,((s*.1620,y,.2550),(s*.1680,y-.0230,.2590),(s*.1650,y-.0460,.2560)),.0021),"trim")
    back = np.maximum(.2900-c.z,np.abs(c.d)-.012)
    for y in (1.2450,1.2860,1.3270):
        tack = np.abs((c.x/.038+.5)%1-.5)*.038
        c.coat(np.maximum(np.maximum(band(c.y,y,.0122),q[:,0]-.1160),back),.0024*np.clip(.4+tack/.012,0,1),"web")
        c.cut(np.maximum(np.maximum(tack-.0007,band(c.y,y,.0095)),np.maximum(np.maximum(q[:,0]-.1160,back),np.abs(c.d)-.0014))+.0002)
    c.coat(np.maximum(np.maximum(np.abs(c.x-.0100)-.0800,np.abs(c.y-1.3980)-.0330),back),.0014,"pile")
    c.coat(np.maximum(np.maximum(np.abs(c.x-.0420)-.0360,np.abs(c.y-1.3980)-.0270),back),.0028,"white")
    c.stain(np.maximum(pulse(c.x-.0420,c.y-1.3980,.0580),np.maximum(back,np.abs(c.x-.0420)-.0330)),"sign")
    # The pocket's own zip, and two straps pulled down over it.
    c.add(np.maximum(np.maximum(np.abs(c.z-.3270)-.0030,np.abs(c.d)-.0020),np.maximum(np.abs(c.x-.0480)-.0950,np.abs(c.y-1.1650)-.0480)),"trim")
    for x in (-.0050,.1010):
        c.add(strap(p,((x,1.2200,.3180),(x,1.2060,.3480),(x,1.1700,.3640),(x,1.1000,.3680),(x,1.0500,.3520),(x,1.0380,.3260)),.0250,.0030,((0,.8,1),(0,.4,1),(0,0,1),(0,-.3,1),(0,-1,.4))),"web")
        buckle(c,(x,1.1400,.3700),turned("x",-3),1.05)
    for s in (-1,1):
        c.add(strap(p,((s*.1580,1.3300,.1960),(s*.1680,1.3300,.2380),(s*.1580,1.3300,.2820),(s*.1200,1.3300,.3120)),.0245,.0028,((s,0,-.2),(s,0,.2),(s*.7,0,1))),"web")
        a = np.array((s*.2320,0,0))
        c.add(strap(p,(a+(0,1.2360,.2380),a+(0,1.1900,.2380),a+(0,1.1350,.2380)),.0245,.0028,(s,.1,0)),"web")
        buckle(c,(s*.2350,1.1850,.2380),turned("y",-90*s),.95)


# ------------------------------------------------------------------- Russia

def field_trousers(cloth,seed,spec):
    """VKPO field trousers: a cargo pocket under a pointed flap, a doubled knee
    and seat, and a hem gathered over the boot."""
    s = limb_sheet("leg",cloth,seed,.62,.164,.985)
    side,front,back = .5*s.width,.75*s.width,.25*s.width
    s.seam(s.around(side))
    s.seam(s.around(0),double=False)
    s.patch(s.box(front,s.at(.520),.180,.290,.05),.0012,stitched="double")
    s.patch(s.box(back,s.at(.905),.230,.150,.05),.0010,stitched="double")
    s.patch(s.box(side+.006,s.at(.680),.180,.200,.010),.0012,.015,turn=.06,stitched="double")
    for e in (-1,1):
        s.seam(s.around(side+.006+e*.052),double=False,depth=.0010,where=np.abs(s.y-.672)-.088)
    # The flap comes to a blunt point and shuts on a hidden button.
    flap = np.maximum(s.box(side+.006,s.at(.768),.190,.070,.006),.742-.10*np.abs(s.around(side+.006))-s.y+.0)
    s.patch(flap,.0017,.005,turn=-.05)
    s.stitch(s.y-.178)
    s.stitch(s.y-.200)
    knee = np.exp(-(s.around(front)/.08)**2-((s.y-.52)/.10)**2)
    s.dust(.36*np.exp(-(s.y-.164)/.11)+.24*knee+.07,"85745a")
    return s


def field_sleeve(cloth,seed,spec):
    """A buttoned shoulder pocket, an oval elbow and a strapped cuff."""
    s = limb_sheet("sleeve",cloth,seed,.44,.838,1.439)
    out,back = .5*s.width,.25*s.width
    s.seam(s.around(back+.03),where=.90-s.y)
    s.seam(s.around(0),double=False)
    s.patch(np.hypot(s.around(back)/.070,(s.y-1.095)/.125)*.07-.07,.0011,stitched="double")
    s.patch(s.box(out,s.at(1.225),.120,.165,.008),.0013,.008,stitched="double")
    s.patch(s.box(out,s.at(1.300),.128,.050,.006),.0016,.004)
    s.patch(s.box(out,s.at(1.352),.074,.040,.004),.0009,cloth=spec["pile"],rough=.98)
    s.patch(s.box(out,s.at(.866),.110,.036,.010),.0015,.003)
    s.seam(s.y-.895,double=False,depth=.0010)
    elbow = np.exp(-(s.around(back)/.06)**2-((s.y-1.10)/.08)**2)
    s.dust(.06+.24*elbow+.18*np.exp(-(s.y-.838)/.06),"85745a")
    return s


def field_coat(cloth,seed,spec):
    """VKPO jacket worn outside the trousers: four flapped pockets, a fly front
    and a stand collar."""
    s = limb_sheet("coat",cloth,seed,1.10,.806,1.512)
    front,back = .25*s.width,.75*s.width
    for side in (0,.5):
        s.seam(s.around(side*s.width))
    s.patch(s.box(front+.012,s.at(1.15),.062,.74,.002),.0014,stitched="double")
    for e in (-1,1):
        s.patch(s.box(front+e*.108,s.at(1.300),.132,.150,.008),.0012,.004)
        s.patch(s.box(front+e*.108,s.at(1.366),.140,.052,.006),.0015,.003)
        s.patch(s.box(front+e*.118,s.at(.868),.150,.120,.010,e*4),.0012,.007,stitched="double")
        s.patch(s.box(front+e*.118,s.at(.926),.160,.054,.006,e*4),.0016,.004)
        s.seam(s.around(back+e*.150)+.05*(s.y-1.1)*e,double=False,where=.95-s.y)
    s.seam(s.y-1.350-.02*np.cos(s.around(back)*9),where=np.abs(s.around(back))-.25)
    s.seam(s.y-1.462,double=False,depth=.0014)
    s.stitch(s.y-.826)
    s.stitch(s.y-.834)
    s.dust(.07+.16*np.exp(-(s.y-.806)/.06),"85745a")
    return s


def ru_shell(p,grow=0):
    """6B47: a full cut that drops straight past the ears to the nape."""
    q = p-np.array((0,1.6540,-.0265))
    q[:,1] = np.where(q[:,1]<0,q[:,1]*.50,q[:,1])
    return ellipsoid(q,(0,0,0),(.1080+grow,.1085+grow,.1315+grow))


def ru_brim(z):
    from scipy.interpolate import PchipInterpolator
    k = PchipInterpolator((-.2,-.155,-.115,-.078,-.050,-.024,.030,.080,.2),(1.660,1.658,1.652,1.643,1.627,1.609,1.599,1.594,1.592))
    return k(np.clip(z,-.2,.2))


def ru_helmet(c):
    """6B47 under its printed cover, with the elastic band for foliage and the
    night sight plate showing through at the brow."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    brim = ru_brim(z)
    shell = ru_shell(p)
    d = shell
    if not c.plain:
        low = np.clip(1-(y-brim)/.055,0,1)
        d = d-.0014*noise(p*np.array((1,.40,1)),54,61,2)*(.35+1.1*low)-.0008*noise(p,26,62,2)
        for seam in (np.abs(x-.052-.10*np.clip(z+.02,-.06,.06)),np.abs(z-.030)):
            d = d+.0012*np.exp(-(seam/.0012)**2)-.0009*np.exp(-((seam-.0045)/.0022)**2)
    c.add(np.maximum(d,brim-y),"cover")
    c.cut(ru_shell(p,-.0125),material="pads")
    # The hem folds under the rim on a drawn cord.
    c.add(np.hypot(np.maximum(np.abs(ru_shell(p,-.0060))-.0050,0),y-brim-.0010)-.0052,"cover",.003)
    boss = np.maximum(np.maximum(shell-.0085,-(shell+.004)),np.maximum(polygon(x,y,((0,1.750),(.023,1.748),(.029,1.738),(.029,1.692),(.023,1.683),(0,1.682))),z+.05))
    c.add(boss,"cover",.007)
    c.add(capsule(p,(0,1.6035,.1035),(0,1.5900,.1060),.0040),"black",.001)
    if c.plain:
        return
    c.add(np.maximum(np.maximum(band(shell,.005,.0054),polygon(x,y,((0,1.740),(.018,1.740),(.0215,1.734),(.0215,1.697),(.018,1.692),(0,1.692)))),z+.05),"hardware",.001)
    c.cut(np.maximum(np.maximum(np.hypot(x,(y-1.713)*.72)-.0105,.0062-shell),z+.05))
    for a,b in ((.0150,1.7345),(.0150,1.6975)):
        c.add(np.maximum(np.maximum(np.hypot(x-a,y-b)-.0026,band(shell,.005,.0062)),z+.05),"black")
    # Elastic round the crown, tacked down into loops.
    line = y-1.682-.10*np.clip(-z-.02,0,.12)+.05*np.clip(z,0,.12)
    around = np.arctan2(c.x,-c.z-.0265)*.118
    tack = np.abs((around/.040+.5)%1-.5)*.040
    plate_ = np.maximum(x-.034,z+.10)
    c.coat(np.maximum(np.maximum(np.abs(line)-.0098,np.abs(shell)-.012),-plate_),.0020*np.clip(.4+tack/.010,0,1),"web")
    # A bolt head beneath the cover.
    c.add(np.maximum(np.hypot(z+.078,y-1.663)-.0075,band(shell,0,.0022)),"cover",.004)


def ru_chin_strap(c):
    """The 6B47 harness: the same four webs under a plain leather band."""
    chin_strap(c,False)


def goggles(c,shell):
    """Ballistic goggles parked on the brow, with elastic fitted to the shell."""
    p,x = c.p,np.abs(c.x)
    tilt = turned("x",-17)
    q = (p-np.array((0,1.7020,-.1605)))@tilt
    bow = q[:,2]-4.6*q[:,0]**2-30*q[:,0]**4
    face = polygon(np.abs(q[:,0]),q[:,1],((-.014,.0380),(.044,.0385),(.070,.0330),(.0830,.0180),(.0830,-.0110),(.0700,-.0310),(.0440,-.0380),(.0200,-.0350),(.0110,-.0200),(-.014,-.0150)))
    frame = np.hypot(np.maximum(face+.005,0),np.maximum(np.abs(bow-.004)-.0135,0))+np.minimum(np.maximum(face+.005,np.abs(bow-.004)-.0135),0)-.005
    c.add(frame,"black")
    c.cut(np.maximum(face+.0085,bow+.0085),.002)
    c.add(np.maximum(face+.0070,np.abs(bow+.0065)-.0028),"visor")
    if not c.plain:
        c.cut(np.maximum(np.abs(bow-.0030)-.0011,-(face+.0018)))
        for a in (-.030,0,.030):
            c.cut(np.maximum(np.abs(q[:,0]-a)-.0090,np.maximum(np.abs(bow-.0085)-.0022,-(face+.0030))))
    # Strap: from the frame's ends round the shell, dropping to the nape.
    fabric = shell(p,.005)
    line = c.y-1.700+.30*np.clip(c.z+.11,0,.06)+.10*np.clip(c.z+.05,0,.16)
    c.add(np.maximum(np.maximum(np.abs(fabric)-.0030,np.abs(line)-.0165),np.maximum(-.115-c.z,.055-x-np.clip(c.z,0,1)*9)),"strap")
    q = np.stack((x,c.y,c.z),1)
    c.add(strap(q,((.078,1.698,-.125),(.091,1.691,-.106),(.101,1.686,-.082)),.032,.006,(1,0,-.46)),"strap")
    for s in (-1,1):
        c.add(slab(p,(s*.0860,1.6960,-.1180),(.0040,.0170,.0120),.003,turned("y",-38*s)),"black",.002)


RU_PLATE = ((-.134,1.064),(.134,1.064),(.148,1.080),(.148,1.322),(.116,1.396),(.106,1.430),(.070,1.424),(-.070,1.424),(-.106,1.430),(-.116,1.396),(-.148,1.322),(-.148,1.080))


def ru_vest(c):
    """6B45 body armour: one broad front, side panels, wide shoulders and the
    stand collar that keeps splinters off the neck."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    lean = np.clip((y-1.22)/.20,0,1.2)**2
    zf,zb = z-.66*x*x-.024*lean,z+.60*x*x+.016*lean
    outline = polygon(c.x,y,RU_PLATE)
    soft = 0 if c.plain else .0014*noise(p,28,71,2)+.0006*noise(p,88,72,2)
    def panel(zz,centre,half,grow=0):
        u,v = outline-grow+.013,np.abs(zz-centre)-half-.007*np.clip(1-(outline/.10)**2,0,1)*(outline<0)+.013
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.013-soft
    c.add(panel(zf,-.1445,.0200),"gear")
    c.add(panel(zb,.1465,.0190),"gear")
    ring = torso_ring(p,.1865,.130)
    c.add(np.maximum(np.maximum(np.abs(ring-.0100)-.0085,np.abs(y-1.158)-.076),.088-x)-soft,"gear",.008)
    line = np.array(((.100,1.392,-.134),(.104,1.430,-.108),(.109,1.456,-.068),(.112,1.470,-.022),(.112,1.470,.026),(.109,1.455,.076),(.104,1.430,.112),(.100,1.392,.138)))
    way = [(0,.6,-1),(0,.9,-.6),(0,1,-.3),(0,1,0),(0,1,.3),(0,.9,.6),(0,.6,1)]
    c.add(strap(q,line,.074,.0190,way,.008)-soft,"gear",.010)
    # Collar: open under the chin, highest at the nape.
    flare = 1+1.1*(y-1.47)
    out = (np.hypot(c.x/.0985,(z-.004)/.0965)-flare)*.0970
    top = 1.5230-.42*np.clip(-z-.010,0,.09)
    wall = np.hypot(np.maximum(np.abs(out)-.0030,0),np.maximum(np.maximum(y-top+.004,1.428-y),0))-.0045
    c.add(np.maximum(wall-soft*.5,np.maximum(.030-x,z)),"gear",.004)
    if c.plain:
        return
    c.stain(np.maximum(np.abs(np.maximum(y-top,-1))-.0062,np.abs(out)-.012),"trim")
    c.coat(np.maximum(np.maximum(np.abs(x-.110)-.0128,1.415-y),np.abs(z)-.118),.0022,"web")
    c.stain(np.maximum(np.abs(outline+.0045)-.0050,np.minimum(zf+.1560,.1565-zb)),"trim")
    ladder(c,None,c.x,[1.092+.0455*i for i in range(6)],.136,gap=.041)
    ladder(c,None,np.arctan2(z,x)*.17,[1.108,1.1540,1.2000],.09,phase=.01)
    region = np.maximum(np.maximum(x-.085,np.abs(y-1.388)-.0190),-z)
    c.coat(np.maximum(region,np.abs(c.d)-.01),.0013,"pile")
    c.coat(np.maximum(np.maximum(x-.052,np.abs(y-1.406)-.0135),.10-z),.0038,"web")
    for s in (-1,1):
        buckle(c,(s*.106,1.418,-.134),turned("x",-42),1.05)
        c.add(strap(p,((s*.106,1.402,-.150),(s*.104,1.336,-.166)),.0245,.0026,(0,.2,-1)),"web")


def lapped_pouch(half,drop=.62,tab=True):
    """A 6Sh117 pouch: its lid ends in a round tongue edged with pale tape,
    held by a strip of webbing."""
    hx,hy,hz = half
    def sculpt(c):
        pouch(c,half,(0,0,0),None,"gear",.006,.012,.0014,73)
        low = hy-2*hy*drop
        lap = np.maximum(low+hy*.62*(np.abs(c.x)/hx)**2.6-c.y,np.abs(c.x)-hx-.0020)
        u = np.clip(np.abs(c.p)/np.array(half),0,1.2)
        full = .006*np.clip(1-u[:,0]**2,0,1)*np.clip(1-u[:,1]**2,0,1)
        lid = slab(c.p,(0,.0020,-.0022),(hx+.0022,hy+.0035,hz+.0030),.010)-full
        c.add(np.maximum(lid-(0 if c.plain else .0009*noise(c.p,42,74,2)),lap),"gear")
        if c.plain:
            return
        c.coat(np.maximum(np.maximum(np.abs(lap+.0042)-.0044,c.z+hz*.55),np.abs(c.d)-.004),.0012,"trim")
        if tab:
            f = -hz-.0100
            c.add(strap(c.p,((0,low+.022,f+.0004),(0,low-.012,f+.0002),(0,low-.052,f+.0040)),.0245,.0026,(0,0,-1)),"web")
        c.coat(np.maximum(np.abs(np.abs(c.x)-hx+.0030)-.0026,c.z+hz*.4),.0011,"trim")
    return sculpt


def azart(c):
    """An R-187P1 handset in its pouch, with its stub of whip antenna."""
    p = c.p
    pouch(c,(.0350,.0600,.0220),(0,-.022,0),None,"gear",.002,.009,.0010,75)
    c.add(slab(p,(0,.020,.0010),(.0300,.0660,.0175),.006),"radio")
    c.add(rod(p,(-.0150,.082,.003),(-.0150,.106,.003),.0082,.0070),"black",.001)
    c.add(cable(p,((-.0150,.100,.003),(-.0170,.165,.006),(-.0240,.232,.026)),(.0048,.0034),10),"black")
    if c.plain:
        return
    c.add(rod(p,(.0120,.084,.002),(.0120,.098,.002),.0080),"black")
    c.cut(slab(p,(0,.060,-.0170),(.0200,.0130,.0025),.001))
    c.stain(slab(p,(0,.060,-.0170),(.0200,.0130,.0040),.001),"glass")
    c.add(strap(p,((-.037,.010,-.010),(-.029,.012,-.0245),(.029,.012,-.0245),(.037,.010,-.010)),.020,.0024,((-1,0,-.6),(0,0,-1),(1,0,-.6))),"web")
    c.coat(np.maximum(np.maximum(np.abs(c.y-.034)-.0040,c.z+.010),np.abs(c.d)-.004),.0011,"trim")


def knee_straps(c,heights,half,material):
    """The bands that hold a pad on. They follow the trouser leg round to its
    side and go under the cloth there, since behind the knee it folds."""
    ring = torso_ring(c.p-np.array((0,0,.0200)),.0680,.0960,2.4)+.45*np.clip(c.z+.024,0,.05)
    for a in heights:
        c.add(np.maximum(np.abs(ring-.0010)-(.0042 if c.plain else .0022),np.maximum(np.abs(c.y-a-.10*c.z)-half,-.075-c.z)),material,.003)


def ru_knee_pad(c):
    """A 6B51 pad: a moulded shell on quilted cloth, strapped on over the
    trousers above and below the joint."""
    x,y,z = np.abs(c.x),c.y,c.z
    c.add(ellipsoid(c.p,(0,-.004,-.052),(.067,.100,.052)),"gear")
    knee_straps(c,(.066,-.070),.0150,"web")
    cap = np.hypot(np.maximum(x-.026,0),np.maximum(np.abs(y+.004)-.036,0))-.027
    shell = np.maximum(ellipsoid(c.p,(0,-.004,-.050),(.066,.096,.0600)),cap)
    c.add(shell,"hardware",.003)
    if c.plain:
        return
    c.coat(np.maximum(np.abs(cap-.004)-.0035,z+.03),.0014,"trim")
    for a in (-.034,-.004,.026):
        c.cut(np.maximum(np.maximum(np.abs(y-a+.05*x)-.0016,x-.034),.0018-np.abs(shell)-.0030))
    for s in (-1,1):
        c.add(slab(c.p,(s*.069,.064,-.062),(.0040,.0130,.0120),.002,turned("y",-40*s)),"polymer")


def leather_belt(c):
    """The brown field belt over the coat, with its steel buckle."""
    ring = torso_ring(c.p,.1945,.1390)
    t = .0050 if c.plain else .0026
    c.add(np.maximum(np.abs(ring-.0040)-t,np.abs(c.y-.985)-.0235)-.0006,"leather")
    c.add(slab(c.p,(0,.985,-.1475),(.0360,.0290,.0060),.004),"hardware",.001)
    if c.plain:
        return
    c.cut(np.maximum(np.abs(np.abs(c.y-.985)-.0190)-.0007,np.abs(c.d)-.0012))
    c.cut(np.abs(slab(c.p,(0,.985,-.1525),(.0290,.0215,.0060),.003))-.0010)
    for a in (-.10,.10):
        c.add(np.maximum(np.abs(c.x-a)-.0085,np.maximum(np.abs(ring-.0046)-.0052,np.abs(c.y-.985)-.0270)),"leather",.001)


def gas_mask_bag(c):
    """The old canvas haversack everyone still carries at the left hip."""
    p,hz = c.p,.0400
    # Half empty: it hangs from the strap, slack at the mouth and full below.
    slack = p*np.array((1,1,1))/np.stack((np.ones(len(p)),np.ones(len(p)),1-.30*np.clip((c.y+.03)/.13,0,1)),1)
    d = slab(slack,(0,0,0),(.0880,.0980,hz),.032)-.010*np.clip(1-(c.x/.09)**2,0,1)*np.clip(-c.y/.098+.4,0,1)
    c.add(d*.8-(0 if c.plain else .0048*noise(p,24,77,2)+.0010*noise(p,80,79,2)),"khaki")
    lid = slab(slack,(0,.030,-.0040),(.0915,.0730,hz+.0050),.030)-.008*np.clip(1-(c.x/.09)**2,0,1)
    c.add(np.maximum(lid*.8-(0 if c.plain else .0040*noise(p,26,78,2)+.0008*noise(p,80,80,2)),-.026+.012*np.cos(c.x*30)-c.y),"khaki",.001)
    if c.plain:
        return
    # Two sewn tabs with a wooden toggle through each.
    for a in (-.042,.042):
        c.coat(np.maximum(np.maximum(np.abs(c.x-a)-.0095,np.abs(c.y+.010)-.044),c.z),.0026,"khaki")
        c.coat(np.maximum(np.hypot(np.maximum(np.abs(c.x-a)-.010,0),c.y+.036)-.0034,c.z),.0042,"wood")
    c.stain(np.maximum(np.abs(np.abs(c.x)-.0860)-.0030,c.z),"trim")


def entrenching_tool(c):
    """MPL-50: a square blade in a canvas case, its ash handle standing up."""
    p = c.p
    c.add(rod(p,(0,-.010,0),(0,.300,0),.0160,.0150,edge=.005),"wood")
    c.add(ellipsoid(p,(0,.300,0),(.0185,.0200,.0185)),"wood",.004)
    c.add(slab(p,(0,-.095,0),(.0780,.1020,.0170),.012)-(0 if c.plain else .0016*noise(p,34,79,2)),"khaki")
    if c.plain:
        return
    c.add(rod(p,(0,-.012,0),(0,.045,0),.0195,.0175),"blade",.002)
    c.add(strap(p,((-.082,-.030,-.004),(-.050,-.026,-.0195),(.050,-.026,-.0195),(.082,-.030,-.004)),.022,.0026,((-1,0,-.5),(0,0,-1),(1,0,-.5))),"khaki")
    c.stain(np.maximum(np.abs(slab(p,(0,-.095,0),(.0780,.1020,.0500),.012)+.0050)-.0040,c.z),"trim")


def ru_pack(c):
    """6Sh117 patrol pack: a tall bag under a lid that two long straps pull
    down, with one pocket on the back."""
    p = c.p
    pouch(c,(.1500,.1980,.0700),(0,1.2450,.2500),None,"gear",.018,.045,.0050,81,sag=.012)
    lid = slab(p,(0,1.4480,.2560),(.1540,.0420,.0860),.030)-.010*np.clip(1-(c.x/.16)**2,0,1)
    c.add(lid-(0 if c.plain else .0030*noise(p,30,82,2)),"gear",.003)
    pouch(c,(.1150,.0980,.0320),(0,1.1650,.3340),turned("y",180),"gear",.012,.026,.0032,83,sag=.006)
    for s in (-1,1):
        web = strap(p,((s*.072,1.486,.200),(s*.072,1.497,.290),(s*.072,1.455,.350),(s*.072,1.330,.3400),(s*.072,1.270,.3560),(s*.072,1.060,.3700)),.0250,.0070 if c.plain else .0030,((0,1,0),(0,.8,1),(0,.1,1),(0,0,1),(0,0,1)))
        c.add(web,"khaki",.001)
    if c.plain:
        for s in (-1,1):
            c.add(slab(p,(s*.1560,1.235,.250),(.012,.130,.032),.009),"gear",.01)
        return
    for s in (-1,1):
        buckle(c,(s*.072,1.392,.3480),None,1.05)
        for y in (1.130,1.330):
            c.add(strap(p,((s*.150,y,.190),(s*.169,y,.250),(s*.150,y,.312),(s*.118,y,.345)),.0250,.0028,((s,0,-.3),(s,0,.3),(s*.7,0,1))),"web")
    back = np.maximum(.330-c.z,np.abs(c.d)-.012)
    for y in (1.110,1.156,1.202):
        tack = np.abs((c.x/.041+.5)%1-.5)*.041
        c.coat(np.maximum(np.maximum(band(c.y,y,.0122),np.abs(c.x)-.100),back),.0024*np.clip(.4+tack/.012,0,1),"web")
        c.cut(np.maximum(np.maximum(tack-.0007,band(c.y,y,.0095)),np.maximum(back,np.abs(c.d)-.0014))+.0002)
    c.coat(np.maximum(np.maximum(np.abs(np.abs(c.y-1.4080)-.0010)-.0048,.17-c.z),np.abs(c.d)-.004),.0012,"trim")
    c.coat(np.maximum(np.maximum(np.abs(c.z-.190)-.0135,np.abs(c.x)-.052),1.46-c.y),.0040,"web")


def ru_aid_bag(c):
    """The medic's rucksack: one deep bag that opens flat round its zip, a
    lidded bag on each flank and a flat pocket behind. Its left is kept clear
    for a stretcher."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    pouch(c,(.1600,.2250,.0740),(0,1.2700,.2520),None,"gear",.014,.054,.0048,111,sag=.008)
    for s in (-1,1):
        pouch(c,(.0390,.1060,.0560),(s*.1950,1.1460,.2480),turned("y",7*s),"gear",.008,.022,.0034,112+s)
        lid = slab(p,(s*.1960,1.2360,.2485),(.0420,.0230,.0600),.016,turned("y",7*s)@turned("z",9*s))
        c.add(lid-(0 if c.plain else .0018*noise(p,34,114+s,2)),"gear",.002)
    pouch(c,(.0900,.1150,.0230),(.0480,1.2050,.3380),turned("y",180),"gear",.010,.024,.0030,116,sag=.004)
    c.add(cable(p,((-.0500,1.4900,.2500),(-.0300,1.5060,.2560),(.0300,1.5060,.2560),(.0500,1.4900,.2500)),.0085,12),"web",.002)
    if c.plain:
        return
    # The zip that opens it flat, pulls of cord, webbing and straps.
    c.add(np.maximum(np.maximum(np.abs(c.z-.2760)-.0044,np.abs(c.d)-.0024),np.maximum(1.075-c.y,q[:,0]-.166)),"trim")
    for s,y in ((-1,1.330),(1,1.360),(1,1.345)):
        c.add(cable(p,((s*.1640,y,.2790),(s*.1690,y-.022,.2830),(s*.1660,y-.044,.2800)),.0021),"trim")
    back = np.maximum(.3400-c.z,np.abs(c.d)-.012)
    for y in (1.1180,1.1640,1.2100):
        tack = np.abs(((c.x-.0480)/.041+.5)%1-.5)*.041
        c.coat(np.maximum(np.maximum(band(c.y,y,.0122),np.abs(c.x-.0480)-.0820),back),.0024*np.clip(.4+tack/.012,0,1),"web")
        c.cut(np.maximum(np.maximum(tack-.0007,band(c.y,y,.0095)),np.maximum(back,np.abs(c.d)-.0014))+.0002)
    c.coat(np.maximum(np.maximum(np.abs(c.x-.0480)-.0330,np.abs(c.y-1.2740)-.0270),back),.0014,"khaki")
    c.stain(np.maximum(np.maximum(pulse(c.x-.0480,c.y-1.2740,.0560),back),np.abs(c.x-.0480)-.0300),"sign")
    c.add(np.maximum(np.maximum(np.abs(c.z-.3300)-.0032,np.abs(c.d)-.0020),np.maximum(np.abs(c.x-.0480)-.0950,np.abs(c.y-1.2650)-.0600)),"trim")
    for y in (1.3150,1.4150):
        c.add(strap(q,((.158,y,.196),(.173,y,.250),(.158,y,.300),(.130,y,.332)),.0245,.0028,((1,0,-.3),(1,0,.3),(.7,0,1))),"web")
        buckle(c,(-.1680,y,.2780),turned("y",68)@turned("z",90))
        buckle(c,(.1680,y,.2780),turned("y",-68)@turned("z",90))
    for s in (-1,1):
        a = s*np.array((.2360,0,0))
        c.add(strap(p,(a+(0,1.2500,.2500),a+(0,1.2000,.2500),a+(0,1.1500,.2490)),.0245,.0028,(s,.1,0)),"web")
        c.add(slab(p,(s*.2400,1.1960,.2500),(.0050,.0200,.0165),.0028),"polymer")
        c.coat(np.maximum(np.maximum(np.abs(np.abs(c.z-.2480)-.0500)-.0028,np.abs(c.y-1.1300)-.0800),.19-q[:,0]),.0011,"trim")


# -------------------------------------------------------------------- China

def combat_shirt(cloth,seed,spec):
    """Type 21 combat shirt: a plain knitted body under the armour, printed at
    the yoke and collar, with a short zip. It is tucked in, so all that hangs
    below the belt is the seat, the fly and the pockets of the trousers."""
    s = limb_sheet("coat",cloth,seed,1.06,.842,1.496)
    front,back,printed = .25*s.width,.75*s.width,prints(*spec["leg"])
    for side in (0,.5):
        for e in (-.035,.035):
            s.seam(s.around(side*s.width+e),double=False,depth=.0010,where=.98-s.y)
    s.relief += .00035*np.sin(s.u*2*np.pi/.0032)*(s.y>.985)
    s.patch(1.428+.020*np.cos(s.around(front)*4*np.pi/s.width)-s.y,.0010,cloth=printed,stitched="double")
    s.seam(s.around(front),double=False,depth=.0020,where=1.330-s.y)
    s.tint(np.exp(-(s.around(front)/.0028)**2)*(s.y>1.330),"33342b")
    s.patch(s.y-.985,.0012,cloth=printed,stitched=False)
    s.seam(s.around(front-.006),where=s.y-.985)
    s.seam(s.around(back),where=s.y-.985)
    s.seam(s.y-.905-.05*np.abs(s.around(back))/.2,where=np.maximum(s.y-.985,np.abs(s.around(back))-.19))
    for e in (-1,1):
        s.seam(s.around(front+e*.165)+e*.55*(s.y-.92),double=False,where=np.maximum(s.y-.985,.86-s.y))
        s.patch(s.box(back+e*.110,s.at(.885),.120,.052,.006),.0014,.003,cloth=printed)
    s.dust(.05+.05*(s.y<.985))
    return s


def cn_shell(p,grow=0):
    return ellipsoid(p,(0,1.6530,-.0265),(.1055+grow,.1060+grow,.1290+grow))


def cn_brim(z):
    from scipy.interpolate import PchipInterpolator
    k = PchipInterpolator((-.2,-.150,-.112,-.075,-.045,.022,.052,.084,.2),(1.663,1.661,1.655,1.653,1.665,1.665,1.630,1.606,1.601))
    return k(np.clip(z,-.2,.2))


def cn_helmet(c):
    """High-cut helmet in a printed cover, patched with olive loop panels. A
    toothed rail runs under the hem and a lamp rides at the right brow."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    brim,shell = cn_brim(z),cn_shell(p)
    d = shell
    if not c.plain:
        low = np.clip(1-(y-brim)/.05,0,1)
        d = d-.0010*noise(p*np.array((1,.45,1)),60,91,2)*(.35+.9*low)-.0007*noise(p,27,92,2)
        seam = np.abs(x-.048-.04*np.clip(z+.10,0,.06))
        d = d+.0013*np.exp(-(seam/.0012)**2)-.0008*np.exp(-((seam-.004)/.002)**2)
    c.add(np.maximum(d,brim-y),"cover")
    c.cut(cn_shell(p,-.0125),material="pads")
    c.add(np.maximum(np.abs(cn_shell(p,-.0045))-.0072,np.abs(y-brim-.001)-.0042),"rubber",.002)
    # The rail: a frame up to the hem, with teeth along its lower front edge.
    frame = polygon(z,y,((-.120,1.651),(-.116,1.676),(-.062,1.693),(-.008,1.696),(.034,1.684),(.058,1.655),(.048,1.641),(.026,1.667),(-.044,1.671),(-.060,1.655)))
    c.add(np.maximum(np.maximum(shell-.0085,-(shell+.004)),frame),"hardware",.002)
    c.add(np.maximum(np.maximum(shell-.0135,-(shell+.002)),polygon(z,y,((-.117,1.655),(-.115,1.671),(-.058,1.681),(-.056,1.664),(-.062,1.659)))),"hardware",.001)
    if not c.plain:
        c.cut(np.maximum(np.maximum(np.abs(((z+.117)/.0082)%1-.5)*.0082-.0015,shell*0+.0100-shell),np.maximum(np.abs(z+.087)-.030,np.abs(y-1.668)-.016)))
        slot = np.hypot(np.maximum(np.abs(z+.052)-.026,0),y-1.6865-.16*(z+.052))-.0026
        c.cut(np.maximum(slot,.0040-shell))
        for a,b in ((-.106,1.6755),(-.012,1.6890),(.030,1.6770),(.047,1.6500)):
            c.add(np.maximum(np.hypot(z-a,y-b)-.0032,band(shell,.004,.0058)),"black")
    # Shroud on the brow.
    shroud = np.maximum(np.maximum(shell-.0075,-(shell+.004)),np.maximum(polygon(x,y,((0,1.744),(.013,1.744),(.0225,1.726),(.0225,1.694),(.015,1.682),(0,1.682))),z+.05))
    c.add(shroud,"hardware",.0015)
    # Lamp, on its arm from the front of the right rail.
    c.add(rod(p,(.1010,1.6830,-.0820),(.1010,1.6830,-.1290),.0105,.0120),"black")
    c.add(slab(p,(.096,1.6760,-.0900),(.011,.0110,.0100),.003),"black",.002)
    c.add(rod(p,(.101,1.683,-.114),(.101,1.683,-.129),.014),"hardware")
    pouch(c,(.036,.024,.012),(0,1.670,.1075),turned("x",-14),"gear",.003,.009,.0008,93,.016)
    if c.plain:
        return
    c.cut(rod(p,(.1010,1.6830,-.1330),(.1010,1.6830,-.1255),.0092),material="lamp")
    c.cut(np.maximum(np.abs(np.abs(c.z+.1160)-.0035)-.0007,.0098-np.hypot(c.x-.1010,c.y-1.6830))+np.maximum(0,.085-c.x)*9)
    c.cut(np.maximum(np.maximum(x-.0110,np.abs(y-1.712)-.0175),np.maximum(.0035-shell,z+.05))-.0006)
    for region in (np.maximum(x-.026,np.maximum(np.abs(z+.018)-.052,1.72-y)),
                   np.maximum(polygon(z,y,((-.104,1.690),(-.092,1.712),(-.034,1.735),(-.026,1.731),(-.022,1.704),(-.060,1.700))),.045-x),
                   np.maximum(polygon(z,y,((.012,1.733),(.050,1.722),(.082,1.688),(.086,1.655),(.070,1.638),(.056,1.668),(.034,1.694),(.010,1.703))),.045-x)):
        c.coat(np.maximum(region,np.abs(shell)-.01),.0012,"pile")
    # The webbing tab between the two side panels.
    c.coat(np.maximum(np.maximum(np.abs(z+.0060)-.0085,np.abs(y-1.7170)-.0170),np.maximum(.045-x,np.abs(shell)-.012)),.0030,"web")
    c.cut(np.maximum(np.maximum(np.abs(np.abs(y-1.7170)-.0125)-.0007,np.abs(z+.0060)-.0085),np.maximum(.045-x,.0020-shell)))


def clamp_headset(c):
    """Big ear cups on sprung arms clamped to the helmet rail."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    k = turned("z",8)
    v = (q-np.array((.1000,1.6080,-.0060)))@k
    a,b,u = np.abs(v[:,2]),np.abs(v[:,1]),v[:,0]
    # Six flat facets fold back from a raised plate, squarer than a U.S. cup.
    cup = np.maximum(np.maximum(np.maximum(a-.0345,b-.0440),(a+b)*.7071-.0450),np.maximum(np.abs(u)-.0190,(u*1.25+np.maximum(a*1.12,b*.92))*.625-.0355))
    c.add(cup,"cups",.002)
    c.add(slab(q,(.0830,1.608,-.006),(.0085,.0440,.0350),.0085,k),"rubber")
    if not c.plain:
        c.cut(np.maximum(np.abs(np.maximum(np.maximum(a-.0215,b-.0300),(a+b)*.7071-.0290))-.0008,.0165-u))
    arm = path(q,((.1090,1.6760,.0060),(.1235,1.6560,.0020),(.1290,1.6330,-.0040),(.1235,1.6090,-.0060)),(.0062,.0066,.0066,.0060))
    c.add(np.maximum(arm-.002,np.abs(z+.001-.12*(1.65-y))-.0120),"clamp",.001)
    c.add(slab(q,(.1100,1.6770,.0060),(.0080,.0125,.0165),.003,k),"clamp")
    c.add(path(p,((-.112,1.580,-.014),(-.105,1.566,-.050),(-.084,1.552,-.100),(-.056,1.547,-.138)),(.003,.0028,.0028,.003)),"black")
    c.add(ellipsoid(p,(-.046,1.5470,-.1450),(.014,.0080,.0090)),"foam")
    c.add(path(q,((.106,1.574,.018),(.104,1.552,.046),(.074,1.560,.078),(.036,1.651,.098)),(.0032,.003,.003,.003)),"black")
    if c.plain:
        return
    c.cut(np.maximum.reduce((np.abs(np.abs(z-.0060)-.0062)-.0014,np.abs(y-1.6780)-.0075,.1155-x)))
    for at in ((.1340,1.6420,-.0010),(.1300,1.6140,-.0060)):
        c.add(rod(q,at,np.array(at)+np.array((.0026,0,0)),.0046),"steel",.0010)
    c.add(np.hypot(np.hypot(y-1.6590,z-.0020)-.0052,x-.1255)-.0016,"steel")


def night_sight(c,tan=False):
    """Twin-tube night vision on its arm, swung up clear of the brow."""
    p,x = c.p,np.abs(c.x)
    q = np.stack((x,c.y,c.z),1)
    shroud_lock(c)
    c.add(rod(p,(-.023,1.754,-.167),(.023,1.754,-.167),.009),"hardware")
    c.add(slab(p,(0,1.744,-.167),(.012,.023,.007),.003),"black")
    # Locking bosses connect the bridge to the two optical channels.
    c.add(slab(q,(.024,1.782,-.146),(.014,.016,.021),.006,turned("x",21)),"nods")
    c.add(path(p,((0,1.720,-.1620),(0,1.752,-.1670),(0,1.777,-.1500)),(.0085,.0075,.0085),.002),"black")
    way = np.array((0,.36,.933))
    eye = np.array((.0320,1.7720,-.1820))
    c.add(slab(p,(0,1.7870,-.1410),(.0330,.0080,.0150),.004,turned("x",21)),"nods",.002)
    c.add(rod(q,eye,eye+way*.078,.017,.0180,edge=.002),"nods",.003)
    if tan:
        # Additional thermal channel of the ENVG-B, just off the left barrel.
        start = np.array((-.056,1.786,-.171))
        c.add(rod(p,start,start+way*.063,.0135),"hardware")
        c.add(rod(p,start-way*.009,start+way*.005,.014),"rubber")
        c.cut(rod(p,start-way*.013,start-way*.005,.009),material="lens")
    for a in (.011,.059):
        c.add(rod(q,eye+way*a,eye+way*(a+.008),.019),"black")
    c.add(rod(q,eye-way*.013,eye+way*.004,.0190,.0165,edge=.002),"rubber")
    c.add(rod(q,eye+way*.072,eye+way*.094,.0188,edge=.0015),"black")
    c.cut(rod(q,eye-way*.020,eye-way*.004,.0130),material="lens")
    c.add(ellipsoid(q,eye-way*.005,(.010,.010,.003),turned("x",-21)),"optic")
    c.add(rod(p,(-.011,1.786,-.154),(-.011,1.804,-.154),.005),"black")
    c.cut(rod(q,eye+way*.087,eye+way*.10,.0155),material="lens")
    if c.plain:
        return
    t = (q-eye)@way
    out = np.linalg.norm(q-eye-t[:,None]*way,axis=1)
    spin = np.arctan2(q[:,0]-eye[0],(q-eye)@np.array((0,.933,-.36)))
    c.cut(np.maximum(np.maximum(np.abs((spin*16/2/pi)%1-.5)*.0070-.0014,np.abs(out-.0192)-.0014),np.abs(t-.0830)-.0070))
    for at in (.018,.052):
        c.stain(np.maximum(np.abs(t-at)-.0007,np.abs(out-.0170)-.0015),"black")
    c.add(rod(p,(-.0200,1.7600,-.1665),(.0200,1.7600,-.1665),.0052),"steel")


def laser(c,rows,half,where,material="web",lift=.0014,gap=.0380,across=None):
    """Laminate cut with rows of slits for the clips, in place of webbing."""
    if c.plain:
        return c
    a = c.x if across is None else across
    skin = np.maximum(where,np.abs(c.d)-.012)
    c.coat(np.maximum(np.maximum(np.abs(c.y-(rows[0]+rows[-1])/2)-(rows[-1]-rows[0])/2-.0130,np.abs(a)-half),skin),lift,material)
    near = np.abs((a/gap+.5)%1-.5)*gap
    for y in rows:
        c.cut(np.maximum(np.maximum(np.hypot(np.maximum(near-.0150,0),c.y-y)-.0010,np.abs(a)-half+.003),np.maximum(where,np.abs(c.d)-.0018)))
    return c


CN_PLATE = ((-.123,1.106),(.123,1.106),(.133,1.118),(.133,1.322),(.086,1.420),(-.086,1.420),(-.133,1.322),(-.133,1.118))


def cn_vest(c):
    """Plate carrier in printed laminate: olive slit panels front and back, a
    broad cummerbund and black buckles on the shoulders."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    lean = np.clip((y-1.24)/.19,0,1.2)**2
    zf,zb = z-.62*x*x-.020*lean,z+.58*x*x+.014*lean
    outline = polygon(c.x,y,CN_PLATE)
    soft = 0 if c.plain else .0009*noise(p,30,95,2)+.0004*noise(p,90,96,2)
    def panel(zz,centre,half):
        u,v = outline+.010,np.abs(zz-centre)-half-.003*np.clip(1-(outline/.09)**2,0,1)*(outline<0)+.010
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.010-soft
    c.add(panel(zf,-.1430,.0195),"gear")
    c.add(panel(zb,.1445,.0185),"gear")
    ring = torso_ring(p,.1865,.130)
    c.add(np.maximum(np.maximum(np.abs(ring-.0080)-.0062,np.abs(y-1.1700)-.0720),.085-x)-soft,"gear",.006)
    line = np.array(((.094,1.396,-.128),(.098,1.432,-.104),(.103,1.455,-.067),(.106,1.468,-.022),(.106,1.468,.026),(.103,1.453,.076),(.098,1.430,.110),(.094,1.394,.134)))
    way = [(0,.6,-1),(0,.9,-.6),(0,1,-.3),(0,1,0),(0,1,.3),(0,.9,.6),(0,.6,1)]
    c.add(strap(q,line,.054,.0150,way,.006)-soft,"gear",.007)
    if c.plain:
        c.add(slab(q,(0,1.424,.1560),(.046,.013,.0060),.004),"web")
        return
    c.stain(np.maximum(np.abs(outline+.0035)-.0035,np.minimum(zf+.1545,.1550-zb)),"trim")
    laser(c,[1.120+.0254*i for i in range(5)],.112,z)
    laser(c,[1.2475+.0254*i for i in range(3)],.112,z,"gear")
    laser(c,[1.120+.0254*i for i in range(4)],.104,-z)
    laser(c,[1.2220+.0254*i for i in range(4)],.112,-z,"gear")
    laser(c,[1.3310+.0254*i for i in range(3)],.080,-z)
    laser(c,[1.1220+.0254*i for i in range(5)],.090,.10-x,"gear",.0010,across=np.arctan2(z,x)*.17)
    c.coat(np.maximum(np.maximum(np.maximum(x-.084,np.abs(y-1.3690)-.0260),z),np.abs(c.d)-.01),.0013,"pile")
    # Shoulder pads are held by black ladder buckles behind and in front.
    c.coat(np.maximum(np.maximum(np.abs(x-.101)-.0128,1.402-y),np.abs(z)-.122),.0022,"web")
    for s in (-1,1):
        for zz,tip in ((-.1300,-40),(.1370,40)):
            buckle(c,(s*.0975,1.4140,zz),turned("x",tip),.95,"black")
    c.coat(np.maximum(np.maximum(np.maximum(x-.050,np.abs(y-1.4080)-.0120),.09-z),np.abs(c.d)-.02),.0050,"web")


def cn_mag(c):
    """A magazine in an open pouch, its floor plate up, held by shock cord."""
    p = c.p
    mag = plate(p,((-.0135,-.040),(.0125,-.040),(.0185,.092),(-.0085,.096)),.0320,.0035)
    # Seen from the front it is the broad side of the magazine that shows.
    c.add(mag,"magazine")
    c.add(np.maximum(plate(p,((-.0125,.086),(.0205,.082),(.0210,.092),(-.0115,.097)),.0345,.0025),0*c.x-1),"magazine",.001)
    pouch(c,(.0385,.0540,.0205),(0,-.018,.0010),None,"gear",.003,.009,.0010,97)
    if c.plain:
        return
    for y in (.052,.068):
        c.cut(np.maximum(np.maximum(np.abs(c.y-y)-.0009,np.abs(c.x)-.028),np.abs(mag)-.0010))
    laser(c,[-.052,-.030,-.008],.036,c.z,"gear",.0010)
    for s in (-1,1):
        c.add(cable(p,((s*.026,.026,-.0215),(s*.022,.070,-.0150),(s*.010,.103,-.0060),(0,.106,-.0020)),.0019),"black")
    c.add(slab(p,(0,.1050,-.0050),(.0110,.0050,.0095),.0025,turned("x",-20)),"web")


def grenade_pouch(c):
    """Two round-lidded pouches side by side, each shut by a press stud."""
    p = c.p
    for s in (-1,1):
        q = p-np.array((s*.0370,0,0))
        body = join(rod(q,(0,-.044,0),(0,.026,0),.0320,edge=.012),ellipsoid(q,(0,.024,0),(.0325,.0330,.0325)),.006)
        if not c.plain:
            body = body-.0013*noise(p,40,98,2)
        c.add(body,"gear",.002)
        lid = np.maximum(ellipsoid(q,(0,.020,-.001),(.0350,.0390,.0355)),np.maximum(.004+.012*(np.abs(q[:,0])/.03)**2-c.y,q[:,2]-.012))
        c.add(lid,"gear")
        if c.plain:
            continue
        c.coat(np.maximum(np.maximum(np.abs(q[:,0])-.0100,np.abs(c.y+.008)-.022),c.z+.010),.0022,"web")
        c.add(rod(p,(s*.0370,-.0150,-.0330),(s*.0370,-.0150,-.0385),.0062,edge=.0015),"black")
    c.add(slab(p,(0,-.004,.0250),(.0660,.0500,.0060),.004),"gear")


def rigid_carrier(c):
    """A moulded magazine holder with shock cord laced down both edges."""
    p = c.p
    c.add(plate(p,((-.0125,-.020),(.0125,-.020),(.0160,.100),(-.0100,.103)),.0310,.0035),"magazine")
    shell = slab(p,(0,-.0140,0),(.0365,.0520,.0175),.006)
    c.add(shell,"black")
    if c.plain:
        return
    for y in (-.048,-.024,.000,.022):
        c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.x)-.0110,0),c.y-y)-.0026,np.abs(shell)-.0022))
    c.cut(np.maximum(np.maximum(np.abs(np.abs(c.x)-.0285)-.0011,np.abs(c.y+.014)-.046),np.abs(shell)-.0014))
    beat = np.abs((c.y/.0130)%1-.5)*.0130
    c.add(np.hypot(np.maximum(np.abs(np.abs(c.x)-.0330)-.0030,0),np.hypot(beat,np.minimum(c.z+.0185,0)))-.0016+np.maximum(0,np.abs(c.y+.014)-.047)*9+np.maximum(0,c.z+.010)*9,"cord")


def aid_pouch(c):
    """A first aid bag that zips open flat, with a loop square on its face."""
    pouch(c,(.0720,.0780,.0360),(0,0,0),None,"gear",.007,.018,.0022,99)
    if c.plain:
        return
    c.coat(np.maximum(np.maximum(np.abs(c.x+.020)-.0240,np.abs(c.y-.030)-.0240),c.z),.0013,"pile")
    c.add(np.maximum(np.maximum(np.abs(c.z+.004)-.0036,np.abs(c.d)-.0020),-.050-c.y),"trim")
    c.add(strap(c.p,((.030,.070,-.0360),(.032,.010,-.0460),(.032,-.060,-.0400)),.0240,.0026,(0,0,-1)),"web")
    buckle(c,(.032,-.004,-.0470))


def web_belt(c):
    """A stiff tan belt with a steel-tongued buckle."""
    ring = torso_ring(c.p,.1925,.1370)
    c.add(np.maximum(np.abs(ring-.0040)-(.0055 if c.plain else .0034),np.abs(c.y-.985)-.0225)-.0006,"belt")
    c.add(slab(c.p,(0,.985,-.1455),(.0350,.0205,.0070),.004),"black",.001)
    if c.plain:
        return
    c.cut(np.maximum(np.abs(np.abs(c.y-.985)-.0165)-.0006,np.abs(c.d)-.0011))
    c.cut(np.maximum(np.abs(np.abs(c.x)-.0130)-.0010,c.z+.1495))
    for a in np.arange(-pi,pi,.225):
        c.cut(np.maximum(np.maximum(np.abs(np.arctan2(c.z,c.x)-a)*.16-.0008,np.abs(c.y-.985)-.014),np.abs(c.d)-.0012))


def cn_pack(c):
    """Assault pack: a round-topped bag between two full-length side pockets,
    with the sleeping mat strapped across underneath."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    pouch(c,(.1230,.1960,.0640),(0,1.2850,.2430),None,"gear",.015,.052,.0040,101,sag=.006)
    pouch(c,(.0350,.1450,.0480),(.1520,1.2450,.2400),turned("y",12),"gear",.007,.024,.0034,102)
    pouch(c,(.0350,.1450,.0480),(-.1520,1.2450,.2400),turned("y",-12),"gear",.007,.024,.0034,103)
    pouch(c,(.0980,.0880,.0280),(0,1.2050,.3190),turned("y",180),"gear",.010,.024,.0030,104,sag=.004)
    mat = rod(p,(-.2100,1.0440,.2600),(.2100,1.0440,.2600),.0500,edge=.006)
    if c.plain:
        c.add(mat,"mat")
        c.add(strap(q,((.078,1.090,.200),(.078,1.0920,.2920),(.078,1.0440,.3130),(.078,.9935,.2700)),.0250,.0060,((0,1,0),(0,.6,1),(0,0,1))),"web",.002)
        c.add(slab(p,(0,1.4800,.2050),(.038,.010,.007),.004),"web",.003)
        return
    out = np.hypot(c.y-1.0440,c.z-.2600)
    a = np.arctan2(c.z-.2600,c.y-1.0440)
    wound = np.abs(((out/.0110-a/2/pi)%1)-.5)*.0110
    mat = np.maximum(mat-.0016*noise(p*np.array((.5,1,1)),40,105,2),-np.maximum(np.maximum(.0013-wound,.203-q[:,0]),out-.0450))
    c.add(mat,"mat")
    for x in (.078,.165):
        c.add(np.maximum(np.abs(out-.0512)-.0020,np.abs(q[:,0]-x)-.0125),"web")
    c.add(slab(q,(.078,1.0440,.3140),(.0165,.0190,.0045),.0025),"black")
    # Zips, the slit panel, compression straps and the grab handle.
    c.add(np.maximum(np.maximum(np.abs(c.z-.2620)-.0040,np.abs(c.d)-.0022),np.maximum(1.18-c.y,q[:,0]-.121)),"trim")
    laser(c,[1.145+.0254*i for i in range(5)],.090,.335-c.z)
    laser(c,[1.1500+.0254*i for i in range(7)],.036,.165-q[:,0],"gear",.0010,across=c.z-.243)
    c.coat(np.maximum(np.maximum(np.maximum(q[:,0]-.062,np.abs(c.y-1.3850)-.0300),.27-c.z),np.abs(c.d)-.01),.0013,"pile")
    for y in (1.1700,1.3350):
        c.add(strap(q,((.176,y,.205),(.194,y,.250),(.170,y,.296),(.118,y,.320),(.096,y,.326)),.0245,.0028,((1,0,-.3),(1,0,.3),(.7,0,1),(.3,0,1))),"web")
        c.coat(np.maximum(np.maximum(np.abs(q[:,0]-.150)-.0130,np.abs(c.y-y)-.0165),np.maximum(.27-c.z,np.abs(c.d)-.01)),.0040,"black")
    c.coat(np.maximum(np.maximum(np.abs(c.z-.2050)-.0130,q[:,0]-.044),1.462-c.y),.0042,"web")


def cn_aid_case(c):
    """The medic's case: a hard rounded box in the army's print that opens on a
    zip all the way round, with a handle on three sides and the aid sign high on
    its back. Its left is kept clear for a stretcher."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    u,v = q[:,0]-.1150,np.abs(c.y-1.2550)-.1950
    side = np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.0450
    crown = .0070*np.clip(1-(c.x/.16)**2,0,1)*np.clip(1-((c.y-1.2550)/.24)**2,0,1)
    deep,e = np.abs(c.z-.2430)-.0770-crown,.0160
    shell = np.hypot(np.maximum(side+e,0),np.maximum(deep+e,0))+np.minimum(np.maximum(side,deep)+e,0)-e
    c.add(shell-(0 if c.plain else .0014*noise(p,24,181,2)+.0005*noise(p,90,182,2)),"gear")
    c.add(cable(p,((-.0520,1.4870,.2430),(-.0360,1.5050,.2430),(.0360,1.5050,.2430),(.0520,1.4870,.2430)),.0085,12),"black",.002)
    for s in (-1,1):
        c.add(cable(p,((s*.1540,1.2030,.2430),(s*.1720,1.2200,.2430),(s*.1720,1.2900,.2430),(s*.1540,1.3070,.2430)),.0080,12),"black",.002)
    if c.plain:
        return
    # The zip and its bound lips, piping on both rims and pulls of cord.
    rim = np.abs(side)-.0060
    c.add(np.maximum(np.maximum(np.abs(c.z-.2620)-.0050,np.abs(c.d)-.0024),rim),"trim")
    for z in (.2535,.2705):
        c.add(np.maximum(np.maximum(np.abs(c.z-z)-.0016,np.abs(c.d)-.0030),rim),"web")
    for s,y in ((-1,1.3650),(1,1.3950),(1,1.3780)):
        c.add(cable(p,((s*.1610,y,.2650),(s*.1670,y-.0240,.2690),(s*.1640,y-.0480,.2660)),.0021),"black")
    c.coat(np.maximum(np.abs(side+.0085)-.0030,.2900-c.z),.0016,"trim")
    # Slit rows across the lower back, two straps and the sign.
    laser(c,[1.0800+.0254*i for i in range(7)],.0880,.3050-c.z)
    for s in (-1,1):
        c.add(strap(p,((s*.1080,1.4700,.3090),(s*.1080,1.4200,.3240),(s*.1080,1.2550,.3270),(s*.1080,1.0900,.3240),(s*.1080,1.0350,.3080)),.0250,.0030,((0,.5,1),(0,.1,1),(0,-.1,1),(0,-.5,1))),"web")
        buckle(c,(s*.1080,1.3350,.3290),None,1.05,"black")
    disc = np.maximum(np.hypot(c.x-.0350,c.y-1.4000)-.0300,.3000-c.z)
    c.coat(disc,.0014,"white")
    c.stain(np.maximum(pulse(c.x-.0350,c.y-1.4000,.0520),disc+.0015),"sign")


# ------------------------------------------------------- shared small items

def spade(c,straight=False):
    """A long-handled engineer shovel. The hands meet the shaft at y = 0."""
    p,x,y,z = c.p,c.x,c.y,c.z
    if straight:
        c.add(rod(p,(0,-.545,0),(0,.215,0),.0170,.0178,edge=.006),"wood")
    else:
        c.add(rod(p,(0,-.545,0),(0,.148,0),.0165),"wood")
        grip = path(p,((-.052,.150,0),(-.047,.198,0),(0,.226,0),(.047,.198,0),(.052,.150,0)),(.0090,.0105,.0110,.0105,.0090),.004)
        c.add(join(grip,capsule(p,(-.052,.150,0),(.052,.150,0),.0095),.006),"polymer",.004)
    c.add(rod(p,(0,-.610,-.001),(0,-.485,0),.0225,.0185),"blade",.006)
    outline = polygon(x,y,((-.078,-.520),(-.020,-.507),(.020,-.507),(.078,-.520),(.090,-.585),(.080,-.665),(.045,-.712),(0,-.732),(-.045,-.712),(-.080,-.665),(-.090,-.585)))
    dish = z+.012-1.9*x*x-.35*np.clip(-.52-y,0,.05)
    c.add(np.maximum(outline,np.abs(dish)-.0020),"blade",.003)
    if not c.plain:
        c.add(np.maximum(np.maximum(np.abs(y+.518)-.0045,np.abs(x)-.078),np.abs(dish+.004)-.0050),"blade",.002)


def shovel(c):
    """BSL-110: the same digging blade on a plain ash pole."""
    spade(c,True)


def mallet(c):
    """A sledge for stakes and pickets."""
    p = c.p
    c.add(rod(p,(0,-.092,0),(0,.262,0),.0170,.0150),"wood")
    c.add(rod(p,(0,-.094,0),(0,-.010,0),.0200),"rubber",.002)
    q = np.abs(np.stack((c.x,c.y-.278,c.z),1))
    head_ = np.maximum(np.maximum(np.maximum(q[:,0],q[:,1])-.0310,(q[:,0]+q[:,1])*.7071-.0350),q[:,2]-.0790)
    waist = .0025*np.clip(1-q[:,2]/.03,0,1)
    c.add(head_+waist,"blade")


def smoke(c):
    """An M18-pattern smoke grenade in a bound pouch."""
    p = c.p
    c.add(rod(p,(0,-.066,0),(0,.052,0),.0315,edge=.003),"radio")
    c.add(rod(p,(0,.050,0),(0,.076,0),.0135,.0110),"steel",.002)
    c.add(slab(p,(.004,.052,-.017),(.0065,.034,.0022),.0015,turned("x",-12)),"steel")
    pouch(c,(.0355,.0450,.0375),(0,-.032,0),None,"gear",.002,.010,.0010,31)
    if not c.plain:
        c.add(np.maximum(np.abs(np.hypot(c.x,c.z)-.0318)-.0008,np.abs(c.y-.034)-.0060),"pile")
        ring_ = np.abs(np.hypot(c.y-.066,c.z-.026)-.0105)
        c.add(np.hypot(ring_,c.x)-.0014,"steel")
        c.add(strap(p,((.036,-.020,-.010),(.024,.080,-.004),(-.024,.080,-.004),(-.036,-.020,-.010)),.020,.0024,((1,0,0),(0,1,0),(-1,0,0))),"web")


def dressing(c):
    """Two field dressings in sealed wrappers, upright under elastic."""
    p = c.p
    c.add(slab(p,(-.0255,0,0),(.0045,.0600,.0585),.0030),"gear")
    for s in (-1,1):
        q = (p-np.array((-.0050,.0020*s,.0288*s)))@turned("x",3*s)
        v,w = np.clip(np.abs(q[:,1])/.0540,0,1),np.clip(np.abs(q[:,2])/.0272,0,1)
        full = .0022+.0158*np.sqrt((1-v**6)*(1-w**4))
        if not c.plain:
            full = full-.0022*noise(q*np.array((0,.6,1)),62,33+s,2)*(1-v**4)
        c.add(np.maximum((np.abs(q[:,0])-full)*.7,np.maximum(np.abs(q[:,1])-.0590,np.abs(q[:,2])-.0272)),"packet",.0015)
        if c.plain:
            continue
        # Crimped along both ends, with a printed strip to tear along.
        ends = np.maximum(.0520-np.abs(q[:,1]),np.abs(q[:,2])-.0272)
        c.cut(np.maximum(np.maximum(np.abs((q[:,1]/.0034)%1-.5)*.0034-.0008,ends),np.abs(c.d)-.0009))
        c.stain(np.maximum(np.abs(q[:,1]-.0420)-.0036,np.abs(q[:,2])-.0272),"trim")
    if c.plain:
        return
    for y in (-.0260,.0140):
        c.add(strap(p,((-.0230,y,-.0600),(.0040,y,-.0520),(.0140,y,-.0290),(.0132,y,0),(.0140,y,.0290),(.0040,y,.0520),(-.0230,y,.0600)),
                    .0200,.0026,((-.2,0,-1),(.7,0,-.7),(1,0,0),(1,0,0),(.7,0,.7),(-.2,0,1))),"web")


def flask(c):
    """A steel flask with a cup lid in a canvas band."""
    p = c.p
    c.add(rod(p,(0,-.082,0),(0,.045,0),.0335,edge=.004),"steel")
    c.add(rod(p,(0,.040,0),(0,.080,0),.0270,.0245,edge=.003),"black")
    band_ = np.maximum(np.abs(np.hypot(c.x,c.z)-.0355)-.0024,np.abs(c.y+.022)-.030)
    c.add(band_,"web")
    c.add(slab(p,(-.0340,-.015,0),(.0045,.050,.018),.003),"web")
    if not c.plain:
        c.cut(np.maximum(np.abs(c.y-.0415)-.0009,.0255-np.hypot(c.x,c.z)))
        c.add(slab(p,(.0375,-.022,0),(.0020,.0100,.0130),.0015),"polymer")


def folio(c):
    """A map case with its folded sheets showing under the flap."""
    p = c.p
    c.add(slab(p,(0,-.004,0),(.0150,.0660,.0600),.007)-(0 if c.plain else .0010*noise(p,40,35,2)),"gear")
    c.add(slab(p,(0,.0600,-.004),(.0085,.0170,.0490),.0015),"linen")
    lid = slab(p,(.0080,.028,0),(.0125,.0360,.0622),.006)
    c.add(lid,"gear",.002)
    if not c.plain:
        c.add(slab(p,(.0190,.006,0),(.0050,.0260,.0110),.002),"web")
        c.add(slab(p,(.0225,-.010,0),(.0035,.0095,.0130),.0018),"polymer")


def rope(c):
    """Eight millimetre line, coiled and whipped at the middle."""
    t = np.linspace(0,2*pi,17)
    for j in range(3 if not c.plain else 2):
        k = (j-1)*.0125 if not c.plain else (j-.5)*.016
        c.add(path(c.p,np.column_stack((np.full(17,k)+.0015*np.sin(t*2+j),.062*np.cos(t),.041*np.sin(t))),[.0066 if not c.plain else .0095]*17,.0015),"rope")
    c.add(slab(c.p,(0,0,0),(.0205,.0150,.0500),.005),"web")


def bedroll(half=.200,r=.058,cloth="roll"):
    """A rolled mat and poncho liner in two straps, lying along x."""
    def sculpt(c):
        p,x = c.p,np.abs(c.x)
        out = np.hypot(c.y,c.z)
        body = rod(p,(-half,0,0),(half,0,0),r,edge=.010)
        if not c.plain:
            body = body-.0030*noise(p*np.array((.5,1,1)),36,41,2)
            # The ends show how it was wound.
            a = np.arctan2(c.z,c.y)
            turn = np.abs(((out/.0125-a/2/pi)%1)-.5)*.0125
            body = np.maximum(body,-np.maximum(np.maximum(.0012-turn,half-.012-x),out-r+.006))
        c.add(body,cloth)
        for s_ in (half*.52,):
            c.add(np.maximum(np.abs(out-r-.0012)-.0022,np.abs(x-s_)-.0125),"web")
            if not c.plain:
                c.add(slab(np.stack((x,c.y,c.z),1),(s_,-.012,r+.0040),(.0165,.0190,.0045),.0025),"polymer")
    return sculpt


def bottle(c):
    """A litre bottle in an insulated sleeve."""
    p = c.p
    c.add(rod(p,(0,-.105,0),(0,.075,0),.0430,edge=.010)-(0 if c.plain else .0010*noise(p,38,43,2)),"gear")
    c.add(rod(p,(0,.070,0),(0,.110,0),.0330,.0240,edge=.004),"polymer",.003)
    c.add(rod(p,(0,.106,0),(0,.128,0),.0205,edge=.002),"black")
    if not c.plain:
        for y in (-.060,.050):
            c.add(np.maximum(np.abs(np.hypot(c.x,c.z)-.0436)-.0014,np.abs(c.y-y)-.0105),"web")
        c.add(strap(p,((0,.040,-.0440),(0,.112,-.032),(0,.112,.032),(0,.040,.0440)),.018,.0024,((0,0,-1),(0,1,0),(0,0,1))),"web")


def whip(c):
    """A manpack set's blade antenna on its spring base."""
    c.add(rod(c.p,(0,-.020,0),(0,.050,0),.0085,.0060),"black")
    c.add(path(c.p,((0,.045,0),(.004,.180,.004),(.012,.320,.014),(.022,.430,.030)),(.0050,.0042,.0036,.0030),.001),"black")


def pack_straps(c):
    """What holds a pack on when no armour carries it: two padded straps from
    the pack over the shoulders and back under the arms."""
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    line = ((.080,1.395,.155),(.094,1.436,.108),(.101,1.460,.060),(.104,1.468,.010),(.105,1.455,-.052),(.110,1.420,-.092),(.119,1.360,-.112),(.133,1.290,-.108))
    way = [(0,.6,1),(0,.9,.6),(0,1,.2),(0,1,-.2),(0,.8,-.6),(.2,.3,-1),(.3,0,-1)]
    c.add(strap(q,line,.056,.0120,way,.005)-(0 if c.plain else .0008*noise(c.p,46,47,2)),"gear",.004)
    # The game mesh takes a thicker band. Its grid would tear a thin one to scraps.
    c.add(strap(q,((.133,1.300,-.108),(.158,1.225,-.086),(.182,1.160,-.020),(.178,1.125,.070),(.140,1.110,.160)),.0250,.0070 if c.plain else .0030,((.4,0,-1),(.8,0,-.7),(1,0,0),(.9,0,.6))),"web",.002)
    if not c.plain:
        for s_ in (-1,1):
            buckle(c,(s_*.137,1.284,-.116),turned("y",-18*s_)@turned("x",4))
        c.coat(np.maximum(np.maximum(np.abs(q[:,0]-.107)-.0128,1.30-c.y),np.abs(c.d)-.008),.0020,"web")


def small_pack(cloth,old=False):
    """The marksman's: a bag on his hips with his mat slung beneath, so that he
    can lift his head lying down. His back is bare above it, which is how he is
    told from a rifleman. An old one is canvas, shut by leather straps, and has
    straps of its own up to the shoulders."""
    def sculpt(c):
        p = c.p
        q = np.stack((np.abs(c.x),c.y,c.z),1)
        out = turned("y",180)
        pouch(c,(.1300,.0800,.0500),(0,1.1280,.2180),out,cloth,.012,.028,.0034,231,sag=.007)
        for s in (-1,1):
            pouch(c,(.0270,.0580,.0390),(s*.1540,1.1160,.2060),out@turned("y",-13*s),cloth,.006,.016,.0026,233+s)
        if old:
            lid = join(slab(p,(0,1.2020,.2210),(.1310,.0160,.0560),.015),slab(p,(0,1.1650,.2740),(.1260,.0430,.0085),.008,turned("x",4)),.016)
            c.add(lid-(0 if c.plain else .0026*noise(p,24,236,2)+.0007*noise(p,80,237,2)),cloth,.002)
            c.add(strap(q,((.0790,1.4000,.1590),(.0790,1.3200,.1590),(.0780,1.2450,.1670),(.0760,1.1850,.1900)),.0400,.0100 if c.plain else .0056,((0,.1,1),(0,0,1),(0,.3,1)),.002),cloth,.001)
        else:
            pouch(c,(.0900,.0480,.0150),(0,1.1120,.2790),out,cloth,.007,.014,.0022,238)
            c.add(strap(p,((-.0400,1.2020,.2060),(-.0320,1.2240,.2080),(.0320,1.2240,.2080),(.0400,1.2020,.2060)),.0240,.0075 if c.plain else .0048,(0,.3,1),.002),"web",.001)
        if c.plain:
            return
        back = np.maximum(.2500-c.z,np.abs(c.d)-.010)
        for s in (-1,1):
            # What the mat hangs from, drawn tight at the foot of the bag.
            c.add(strap(p,((s*.1100,1.1620,.2700),(s*.1100,1.1000,.2790),(s*.1100,1.0520,.2720)),.0245,.0030,((0,.1,1),(0,-.15,1))),"web")
        if old:
            for s in (-1,1):
                x = np.abs(c.x-s*.0560)-.0095
                c.coat(np.maximum(np.maximum(x,np.abs(c.y-1.1450)-.0560),back),.0032,"leather",.0006)
                c.add(frame(p,(s*.0560,1.1130,.2870),(.0145,.0115,.0030)),"hardware")
            c.cut(np.maximum(np.maximum(np.abs(q[:,0]-.1180)-.0008,np.abs(c.d)-.0014),1.13-c.y),.0006)
            return
        # Webbing across the pocket and either side of it, and a loop panel.
        for y in (1.0920,1.1300):
            tack = np.abs((c.x/.038+.5)%1-.5)*.038
            c.coat(np.maximum(np.maximum(band(c.y,y,.0122),q[:,0]-.0860),back),.0023*np.clip(.4+tack/.012,0,1),"web")
            c.cut(np.maximum(np.maximum(tack-.0007,band(c.y,y,.0095)),np.maximum(np.maximum(q[:,0]-.0840,back),np.abs(c.d)-.0014))+.0002)
        c.coat(np.maximum(np.maximum(q[:,0]-.0480,np.abs(c.y-1.1800)-.0130),back),.0014,"pile")
        # The zip over its top, a pull of cord at each end, and buckles.
        c.add(np.maximum(np.maximum(np.abs(c.z-.2420)-.0040,np.abs(c.d)-.0022),1.1250-c.y),"trim")
        for s in (-1,1):
            c.add(cable(p,((s*.1330,1.1500,.2420),(s*.1390,1.1290,.2470),(s*.1360,1.1080,.2440)),.0021),"trim")
            buckle(c,(s*.1100,1.1150,.2835),turned("x",5))
            # Clipped to the armour by two short straps.
            c.add(strap(p,((s*.0850,1.1960,.2060),(s*.0850,1.2220,.1880),(s*.0850,1.2560,.1790)),.0245,.0030,((0,1,.7),(0,.3,1))),"web")
    return sculpt


# ------------------------------------------------------------- the medic

def pulse(u,v,size):
    """The sign on every ambulance and aid post: one heartbeat drawn as a line,
    `u` to the right and `v` up, in a square of that size."""
    line = np.array(AID_TRACE,float)/256
    line = np.column_stack((line[:,0]-.5,.5-line[:,1]))*size
    q = np.stack((u,v),-1)
    d = np.full(len(q),1e9)
    for a,b in zip(line,line[1:]):
        e = b-a
        t = np.clip((q-a)@e/(e@e),0,1)
        d = np.minimum(d,np.linalg.norm(q-a-t[:,None]*e,axis=1))
    return d-9.5/256*size


BAND = 1.2640       # The middle of the armband: rigid with the arm there, clear of elbow and shoulder.


def armband(x,z,w,d):
    """A white band pinned round the left sleeve with the aid sign on it. (x,z)
    is the middle of the sleeve there and w, d its reach to the side and the
    front, measured on the draped cloth."""
    def sculpt(c):
        q = c.p-np.array((x,BAND,z))
        around = np.arctan2(q[:,2],-q[:,0])
        y = q[:,1]
        # The cloth lies in slack folds that climb round the arm.
        slack = 0 if c.plain else .0011*np.sin(around*5+y*95)*np.clip(1-(y/.034)**2,0,1)+.0010*noise(np.stack((around*.07,y*.6),1),55,121,2)
        ring = torso_ring(q,w,d)-.0024-slack
        c.add(np.maximum(ring,np.abs(y)-.0445-.0014*np.sin(around*3+1)),"white")
        if c.plain:
            return
        # Hems, the overlap at the back of the arm and its safety pin.
        c.cut(np.maximum(np.abs(np.abs(y)-.0385)-.0006,np.abs(c.d)-.0008))
        lap = np.maximum(np.abs(around-1.95)-.24,np.abs(y)-.0430)
        c.coat(lap,.0014,"white",.0006)
        c.add(rod(q,(.0225,-.0160,d+.0052),(.0205,.0160,d+.0056),.0010),"steel")
        c.stain(np.maximum(pulse(around*.5*(w+d),y,.1120),np.abs(around)-1.3),"sign")
    return sculpt


def aid_armband(army,x,z,w,d):
    m = .0800
    return Piece(army+" Armband",armband(x,z,w,d),(x-m,BAND-.054,z-m),(x+m,BAND+.054,z+m),.0009,220,44,1.2,.006)


def litter(c):
    """A stretcher folded for carrying: four poles with black grips laid round
    its canvas and strapped in three places."""
    p = c.p
    q = np.stack((np.abs(c.x),np.abs(c.y),np.abs(c.z)),1)
    roll = slab(q,(0,0,0),(.0560,.2620,.0340),.0200)
    if not c.plain:
        # Folded in leaves that show along its edges, and pinched by the straps.
        roll = roll-.0030*noise(p*np.array((1,.35,1)),42,131,2)+.0050*np.exp(-((q[:,1]-.1700)/.022)**2)+.0050*np.exp(-(c.y/.022)**2)
        leaves = np.abs(((c.z+.0025*np.sin(c.y*17))/.0085)%1-.5)*.0085-.0010
        roll = np.maximum(roll,-np.maximum(np.maximum(leaves,np.minimum(.0440-q[:,0],.2520-q[:,1])),np.abs(roll)-.0026))
    c.add(roll,"litter")
    c.add(rod(q,(.0400,0,.0220),(.0400,.3000,.0220),.0112),"pole",.0008)
    c.add(rod(q,(.0400,.2920,.0220),(.0400,.3790,.0220),.0148,edge=.0035),"grip")
    for y in (-.1700,0,.1700):
        c.add(np.maximum(slab(p,(0,y,0),(.0598,.050,.0393),.0200),np.abs(c.y-y)-.0125),"web")
        if not c.plain:
            buckle(c,(.0180,y,.0405),turned("y",180)@turned("z",90),.92)
    if c.plain:
        return
    for y in (.3080,.3260,.3440,.3620):
        c.cut(np.maximum(np.abs(q[:,1]-y)-.0012,np.abs(c.d)-.0012))
    # The hinge where each pole is folded over.
    c.add(np.maximum(np.hypot(q[:,0]-.0400,q[:,2]-.0220)-.0135,np.abs(q[:,1]-.2780)-.0110),"steel",.0006)


def tourniquet(c):
    """A windlass tourniquet, folded flat under elastic where either hand can
    reach it."""
    p = c.p
    for s in (-1,1):
        c.add(slab(p,(s*.0020,0,-.0035+s*.0035),(.0470,.0195,.0034),.0030)-(0 if c.plain else .0006*noise(p,60,141+s,2)),"black",.001)
    c.add(slab(p,(.0060,0,-.0105),(.0200,.0175,.0030),.0015),"black",.001)
    c.add(rod(p,(-.0330,.0040,-.0145),(.0420,-.0040,-.0145),.0042,edge=.0016),"black",.0008)
    if c.plain:
        return
    c.coat(np.maximum(np.maximum(np.abs(c.x+.0270)-.0085,np.abs(c.y)-.0165),c.z+.004),.0012,"linen")
    c.add(np.abs(slab(p,(.0380,-.0035,-.0120),(.0065,.0110,.0070),.0030))-.0010,"black")
    for x in (-.0410,.0480):
        c.coat(np.maximum(np.abs(c.x-x)-.0060,np.abs(c.d)-.004),.0012,"web")
    for x in np.arange(-.0250,.0300,.0060):
        c.cut(np.maximum(np.abs(c.x-x)-.0007,np.hypot(c.y,c.z+.0145)-.0060)+np.maximum(0,.0036-np.hypot(c.y,c.z+.0145)))


def gauze(c,at,axis,r,half,material="linen",seed=0):
    """One rolled bandage in its wrapper."""
    a,e = np.asarray(at,float),np.asarray(axis,float)
    d = rod(c.p,a-e*half,a+e*half,r,edge=.0050)
    if not c.plain:
        out = np.linalg.norm(np.cross(c.p-a,e),axis=1)
        d = np.maximum(d-.0010*noise(c.p,62,seed,2),-np.maximum(np.maximum(.0010-np.abs((out/.0062)%1-.5)*.0062,half-.0030-np.abs((c.p-a)@e)),out-r+.004))
    c.add(d,material)


def open_bag(c):
    """The aid bag on the ground beside a casualty, opened flat like a book: a
    deep half packed with dressings, a splint and fluids, a lid with two mesh
    pockets, and the shoulder straps lying where they fell. It opens to both
    sides of z and stands on y = 0."""
    p,x,y,z = c.p,c.x,c.y,c.z
    rough = 0 if c.plain else .0034*noise(p,24,151,2)+.0009*noise(p,80,152,2)
    def half(cx,hx,hz,h,wall):
        """One side of the shell: soft walls round a floor."""
        sag = .010*np.clip(1-(z/hz)**2,0,1)*np.clip(y/h,0,1)
        q = np.stack((x-cx-np.sign(x-cx)*sag*np.clip((np.abs(x-cx)-hx*.6)/(hx*.4),0,1),y,z),1)
        return np.maximum(slab(q,(0,h*.5,0),(hx,h*.5,hz),.026)-rough,-slab(q,(0,h*.5+wall+.004,0),(hx-wall,h*.5+.004,hz-wall),.018))
    c.add(np.maximum(half(.1750,.1650,.2350,.0900,.0110),-y),"gear")
    c.add(np.maximum(half(-.1680,.1600,.2300,.0520,.0100),-y),"gear",.004)
    c.add(slab(p,(.0030,.0085,0),(.0220,.0075,.2200),.005),"gear",.006)
    # What is left in the deep half: dressings, rolled bandages, a splint, a drip.
    c.add(slab(p,(.1750,.0230,0),(.1500,.0130,.2180),.006)-rough*.5,"lining")
    for k,(a,b) in enumerate(((.0750,-.1700),(.0750,-.1000),(.1310,-.1740),(.1310,-.1080))):
        gauze(c,(a,.0590,b),(1,0,0) if k%2 else (0,0,1),.0250,.0300,seed=153+k)
    for k in range(5):
        lean = turned("x",-13-k*3)
        c.add(slab(p,(.1010+.0040*(k%2),.0640-.0015*k,-.0320+.0235*k),(.0430,.0330,.0085),.0040,lean)-(0 if c.plain else .0012*noise(p,70,160+k,2)),"packet" if k%3 else "linen")
    c.add(rod(p,(.2280,.0660,-.1880),(.2280,.0660,.0220),.0330,edge=.006)-rough*.3,"splint")
    c.add(slab(p,(.2870,.0660,-.0850),(.0190,.0330,.0950),.014)-rough*.4,"fluid")
    c.add(slab(p,(.1050,.0560,.1540),(.0560,.0300,.0500),.010)-rough*.5,"packet")
    c.add(slab(p,(.2380,.0600,.1370),(.0620,.0330,.0720),.012)-rough*.5,"black")
    # The lid's two pockets, full behind their mesh.
    for k,(b,h) in enumerate(((-.1120,.0950),(.1120,.0930))):
        c.add(slab(p,(-.1680,.0270,b),(.1330,.0240,h),.018)-rough,"mesh" if k else "lining")
    # Padded straps from the far side, lying where they fell.
    flat = p*np.array((1,2.2,1))
    for line in (((.3150,.1000,.1150),(.3560,.0600,.1420),(.4050,.0240,.1480),(.4450,.0230,.1150),(.4520,.0230,.0560),(.4250,.0230,.0120)),
                 ((.3150,.1000,-.1150),(.3480,.0600,-.1500),(.3950,.0240,-.1800),(.4400,.0230,-.1720),(.4580,.0230,-.1200),(.4500,.0230,-.0650))):
        c.add(cable(flat,line,(.0240,.0240,.0225,.0190),14)*.62-rough*.2,"gear",.003)
    if c.plain:
        return
    # Zip tracks along both rims, elastic over the rolls, mesh, labels and tape.
    for cx,hx,hz,h in ((.1750,.1650,.2350,.0900),(-.1680,.1600,.2300,.0520)):
        rim = np.abs(slab(np.stack((x-cx,y*0,z),1),(0,0,0),(hx-.0040,.5,hz-.0040),.026))
        c.coat(np.maximum(rim-.0052,np.abs(y-h+.002)-.0100),.0016,"trim")
    for b in (-.1740,-.1000):
        c.coat(np.maximum(np.maximum(np.abs(z-b)-.0090,np.abs(x-.1030)-.0640),.0550-y),.0016,"web")
    weave = np.minimum(np.abs((x/.0075)%1-.5),np.abs((z/.0075)%1-.5))*.0075-.0012
    c.cut(np.maximum(np.maximum(weave,.0360-y),np.maximum(np.abs(x+.1680)-.1180,np.abs(z-.1120)-.0780))+np.maximum(0,np.abs(c.d)-.0016),material="lining")
    for b in (-.1120,.1120):
        c.coat(np.maximum(np.maximum(np.abs(z-b)-.0980,np.abs(np.abs(x+.1680)-.1300)-.0060),.0300-y),.0016,"trim")
    c.coat(np.maximum(np.maximum(np.abs(x+.1680)-.0500,np.abs(z+.1120)-.0340),.0400-y),.0014,"white")
    c.stain(np.maximum(pulse(x+.1680,-(z+.1120),.0960),.0400-y),"sign")
    c.coat(np.maximum(np.maximum(np.abs(x-.2870)-.0140,np.abs(z+.0700)-.0350),.0850-y),.0008,"white")
    c.coat(np.maximum(np.maximum(np.abs(z+.0830)-.0110,np.abs(x-.2280)-.0400),.0600-y),.0018,"web")
    c.add(path(p,((.1500,.0890,.0900),(.1750,.0930,.1050),(.2050,.0960,.1200)),(.0040,.0034,.0030),.001),"steel")
    for s in (-1,1):
        ring_ = np.hypot(np.hypot(x-.1330-.006*s,z-.0760-.0170*s)-.0125,y-.0890)-.0032
        c.add(ring_,"black")


def medic_kit(army,*sleeve):
    """What every army's medic has beside his own aid bag. `sleeve` is the
    middle and reach of his left one, for the issued armband."""
    return ([aid_armband(army,*sleeve)] if sleeve else [])+[
        Piece(army+" Litter",litter,(-.075,-.392,-.055),(.075,.392,.055),.0017,560,280,.6,.006),
        Piece(army+" Tourniquet",tourniquet,(-.060,-.030,-.026),(.060,.030,.012),.0008,180,0,1.1,.005),
        Piece(army+" Open bag",open_bag,(-.345,-.004,-.255),(.470,.122,.255),.0020,2600,0,.62,.007,crop=((0,.0012,0),(0,-1,0))),
    ]


# ------------------------------------------------------- the marksman's hood

# Where the net hangs below the crown: height, half width, reach to the front
# and to the back, and how square it lies. It falls from the helmet to the ends
# of the shoulders like a tent, so no neck shows, and the butt of his rifle
# goes under it.
DRAPE = ((1.545,.164,.150,.180,2.2),(1.515,.180,.146,.184,2.3),(1.495,.192,.138,.188,2.45),(1.477,.204,.130,.192,2.6),
         (1.458,.218,.123,.197,2.8),(1.438,.234,.118,.201,2.9),(1.412,.251,.114,.204,3.),(1.380,.264,.111,.206,3.),(1.320,.273,.108,.207,3.))
# The crown over each head: its middle, half width, rise, front and back. The
# Chinese one swells over the lamp at the right brow, which is this way round,
# this high and stands this far out.
OVER_HELMET = (1.655,-.022,.1460,.150,.172,.190)
OVER_LAMP = (*OVER_HELMET,.77,1.683,.013)
OVER_CAP = (1.652,-.026,.1230,.140,.144,.174)


class Mantle:
    """The form a marksman's hood hangs on, a crown that falls to the shoulders.
    A place on the cloth is the way round from the brow and the way down from
    the top of the head."""
    def __init__(self,crown):
        from scipy.interpolate import PchipInterpolator
        self.y,self.z,self.w,self.rise,front,back,*self.lump = crown
        rows = np.array([(self.y,self.w,front,back,2.),(1.600,self.w*1.03,front*.98,back*.985,2.1),*DRAPE])[::-1]
        self.low = rows[0,0]
        self.cut = PchipInterpolator(rows[:,0],rows[:,1:])
        self.top = pi/2*np.hypot(self.w,self.rise)/2**.5
        y = np.linspace(self.y,self.low,240)
        out = self.cut(y)[:,:3]@np.array((.5,.25,.25))
        down = np.r_[0,np.cumsum(np.hypot(np.diff(y),np.diff(out)))]+self.top
        self.height,self.down,self.out = (down,y),(y[::-1],down[::-1]),(np.r_[0,down],np.r_[0,out])
        self.length = down[-1]

    def ring(self,y,a):
        w,front,back,e = np.moveaxis(self.cut(np.clip(y,self.low,self.y)),-1,0)
        s,c = np.abs(np.sin(a)),np.cos(a)
        return ((s/w)**e+(np.abs(c)/np.where(c>0,front,back))**e+1e-12)**(-1/e)

    def point(self,a,s):
        up = pi/2*(1-np.clip(s/self.top,0,1))
        y = np.where(s<self.top,self.y+self.rise*np.sin(up),np.interp(s,*self.height))
        r = self.ring(y,a)*np.cos(up)
        return np.stack(np.broadcast_arrays(r*np.sin(a),y,self.z-r*np.cos(a)),-1)

    def frame(self,a,s):
        """The ways down the cloth, across it to his right and out of it."""
        unit = lambda v:v/np.linalg.norm(v,axis=-1,keepdims=True)
        k = 1e-3
        s = np.maximum(s,2*k)
        down = unit(self.point(a,s+k)-self.point(a,s-k))
        out = unit(np.cross(self.point(a+k,s)-self.point(a-k,s),down))
        return down,np.cross(down,out),out

    def fold(self,a,y):
        """The loose cloth falls in soft folds below the helmet."""
        out = .0070*np.cos(7*a+1.7*np.sin(2*a+.6)+.9)*ease((1.600-y)/.13)
        if self.lump:
            way,high,far = self.lump
            out = out+far*np.exp(-((np.sin((a-way)/2)*2/.26)**2+((y-high)/.030)**2))
        return out

    def at(self,p):
        """The distance to the cloth and the place on it below each point."""
        x,y,z = p[:,0],p[:,1],p[:,2]-self.z
        a,r = np.arctan2(x,-z),np.hypot(x,z)
        k = .002
        out = self.ring(y,a)
        climb = (self.ring(y+k,a)-self.ring(y-k,a))/(2*k)
        slant = np.sqrt(1+climb**2+((self.ring(y,a+.02)-self.ring(y,a-.02))/(.04*out))**2)
        d = (r-out)/slant
        s = np.interp(y+d*climb/slant,*self.down)
        # Over the head it is a dome, a little longer behind than in front.
        rim = self.ring(np.full_like(y,self.y),a)
        up = np.maximum(y-self.y,0)/self.rise
        k = np.hypot(r/rim,up)
        dome = k*(k-1)/np.maximum(np.hypot(r/rim**2,up/self.rise),1e-9)
        crown = self.top*(1-np.arctan2(up,r/rim)/(pi/2))
        above = y>self.y
        return np.where(above,dome,d)-self.fold(a,y),a,np.where(above,crown,s)

    def spread(self,a,s,lift=0.):
        """Places on the cloth as points in space, this far off it."""
        p = self.point(a,s)
        return p+self.frame(a,s)[2]*(lift+self.fold(a,p[...,1]))[...,None]

    def cheek(self,p):
        """How far behind its front edge, which runs from the brow behind the
        cheek to the front of the shoulder. On his right it stays back to leave
        room for the sight and the butt."""
        x,y,z = p[...,0],p[...,1],p[...,2]
        left,right = (np.interp(y,(1.36,1.42,1.46,1.50,1.56,1.60,1.64,1.67,1.70),at) for at in
                      ((-.080,-.076,-.068,-.062,-.058,-.064,-.086,-.112,-.140),(-.076,-.062,-.042,-.026,-.018,-.026,-.070,-.110,-.140)))
        return z-np.where(x>0,right,left)-.004*np.sin(97*y+2*np.sign(x))

    def face(self,p):
        """How far from the opening for his face, below the brow or beside it."""
        return np.maximum(self.cheek(p),p[...,1]-self.y-.007)

    def hem(self,p):
        """How far above the hem, which hangs lower behind."""
        a = np.arctan2(p[...,0],self.z-p[...,2])
        return p[...,1]-1.392+.020*ease((p[...,2]-.02)/.10)-.010*np.sin(11*a+1)

    @staticmethod
    def shut(y):
        """How far back anybody can look into it from the front."""
        return np.interp(y,(1.54,1.60),(.055,.015))


class Strips:
    """Cut cloth sewn onto a marksman's net in rows. Each strip is fixed at its
    upper end, hangs over the row below and curls out there."""
    def __init__(self,form,start,seed,pitch=.042,width=.036):
        rng = np.random.default_rng(seed)
        a,s = [],[]
        for row in np.arange(start,form.length,pitch):
            n = max(5,round(2*pi*np.interp(row,*form.out)/width))
            a.append((np.arange(n)+rng.random()+.5*rng.random(n))*2*pi/n)
            s.append(row+pitch*.5*(rng.random(n)-.5))
        a,s = np.concatenate(a),np.maximum(np.concatenate(s),.006)
        p = form.point(a,s)
        on = np.minimum(form.face(p),form.hem(p))>.003
        self.form,self.root = form,p[on]
        down,across,_ = form.frame(a[on],s[on])
        n = on.sum()
        # Those round the top of the head lie every way.
        turn = ((rng.random(n)-.5)*(.75+5.2*(1-ease(s[on]/.11))))[:,None]
        self.along,self.across = down*np.cos(turn)+across*np.sin(turn),across*np.cos(turn)-down*np.sin(turn)
        self.length,self.half = pitch*(1.55+.55*rng.random(n)),width*(.40+.15*rng.random(n))
        # None may hang over his eyes: a little way past the opening at most.
        v = np.linspace(0,.10,41)
        past = form.face(form.point(*form.at((self.root[:,None]+self.along[:,None]*v[:,None]).reshape(-1,3))[1:])).reshape(n,-1)<0
        self.length = np.where(past.any(1),np.minimum(self.length,v[past.argmax(1)]+.007+.017*rng.random(n)),self.length)
        self.curl,self.cup = .005+.020*rng.random(n)**1.5,.003*(rng.random(n)-.4)
        self.skew,self.notch = .7*(rng.random(n)-.5),.024*(rng.random(n)<.3)
        self.dye = rng.random(n)

    @cached_property
    def tree(self):
        from scipy.spatial import cKDTree
        return cKDTree(self.root+self.along*self.length[:,None]*.45)

    def outline(self,i,u,v):
        """Half its width there, and its cut end."""
        half = self.half[i]*(.70+.30*ease(v/(.30*self.length[i])))
        return half,self.length[i]-self.skew[i]*u

    def rise(self,i,u,v):
        half,_ = self.outline(i,u,v)
        return .0030+self.curl[i]*np.clip(v/self.length[i],0,1)**1.7+self.cup[i]*np.clip(u/half,-1,1)**2

    def over(self,p):
        """At places on the form: how high the uppermost strip stands, how far
        it is to its edge, and its dye."""
        high,inside,dye = np.zeros(len(p)),np.full(len(p),-1.),np.zeros(len(p))
        for i in self.tree.query(p,k=6,distance_upper_bound=.058)[1].T:
            here = np.flatnonzero(i<len(self.root))
            i = i[here]
            q = p[here]-self.root[i]
            u,v = (q*self.across[i]).sum(1),(q*self.along[i]).sum(1)
            half,end = self.outline(i,u,v)
            end = end-self.notch[i]*np.clip(1-np.abs(u)/(.45*half),0,1)
            edge = np.minimum(np.minimum(half+.0012*np.sin(230*v+40*self.dye[i])-np.abs(u),v+.003),end-v)
            h = self.rise(i,u,v)*ease(edge/.0016)
            top = (edge>0)&(h>high[here])
            here = here[top]
            high[here],inside[here],dye[here] = h[top],edge[top],self.dye[i[top]]
        return high,inside,dye

    def spread(self,steps):
        """The strips themselves as pairs of corners down each one."""
        i = np.arange(len(self.root))[:,None,None]
        v = self.length[i]*np.asarray(steps)[None,:,None]
        u = self.outline(i,0,v)[0]*np.array((-1,1))
        v = np.minimum(v,self.outline(i,u,v)[1])
        i,u,v = np.broadcast_arrays(i,u,v)
        want = np.stack((u,v),-1)
        frame = np.stack((self.across,self.along),1)[i]
        q = self.root[i]+np.einsum("...k,...kd->...d",want,frame)
        for _ in range(4):
            _,a,s = self.form.at(q.reshape(-1,3))
            foot = self.form.point(a,s).reshape(q.shape)
            q = q+np.einsum("...k,...kd->...d",want-np.einsum("...kd,...d->...k",frame,foot-self.root[i]),frame)
        return self.form.spread(a,s,self.rise(i,u,v).ravel()+.002).reshape(*i.shape,3)


@lru_cache(None)
def hood_cut(crown):
    form = Mantle(crown)
    return form,Strips(form,.030,5),Strips(form,.008,9)


def marksman_hood(crown):
    """A scrim hood over helmet and shoulders: camouflage net sewn with two
    layers of cut cloth, open round the face."""
    def sculpt(c):
        form,under,over = hood_cut(crown)
        d,a,s = form.at(c.p)
        low,high,edge,dye = np.zeros(len(d)),np.zeros(len(d)),np.full(len(d),-1.),np.zeros(len(d))
        near = np.flatnonzero(np.abs(d)<.045)
        if len(near):
            foot = form.point(a[near],s[near])
            low[near],_,below = under.over(foot)
            high[near],edge[near],above = over.over(foot)
            dye[near] = np.where(high[near]>0,above,below)
        high = np.where(edge>0,high+.45*low,0)
        cord = np.minimum(np.abs((s/.012)%1-.5),np.abs((a*12)%1-.5))
        lift = np.maximum(np.maximum(low,high),.0014*ease((.16-cord)/.10))+.0005*noise(c.p,170,171,2)
        face,hem = form.face(c.p),form.hem(c.p)
        hollow = np.maximum(d+.0065,np.minimum(c.z-form.shut(c.y),c.y-1.432))
        c.add(np.maximum.reduce((d-lift,-face,-hem,-hollow)),"net")
        # The ends of the outer strips hang free past the edge of the net.
        c.add(np.maximum.reduce((d-high,high-.0038-d,-edge)),"net")
        c.d *= .45
        for name,(first,last) in {"cover":(0,.08),"jute":(.08,.28),"husk":(.28,.70),"bark":(.70,1.1)}.items():
            c.stain(np.where((np.maximum(low,high)>.0016)&(dye>=first)&(dye<last),-1.,1.),name)
    return sculpt


def hood_net(crown):
    """The game's own mesh of it, laid row by row, since thinning a fringe folds
    it over itself. The close one carries every outer strip on top."""
    def lay(fine):
        form,_,over = hood_cut(crown)
        round_,brow,crown_rows,rows,deep,lift = (22,10,(.045,.095,.148),9,2,.003) if fine else (13,5,(.07,.14),5,1,.007)
        # The front edge on each side, the wall behind it and the hem, read off
        # the form as lines down the cloth and round it.
        lip = form.top*(1-asin(.007/form.rise)/(pi/2))
        s,way,turn = np.linspace(lip,form.length,160),np.linspace(.4,3.,500),np.linspace(0,2*pi,361)
        def line(side,behind):
            at = side*way[(behind(form.point(side*way,s[:,None]))>0).argmax(1)]
            return lambda q:np.interp(q,s,at)
        right,left = (line(k,form.cheek) for k in (1,-1))
        hem = s[(form.hem(form.point(turn[:,None],s))<0).argmax(1)]
        def grid(share,first,last):
            """Rows from the lip to the hem, each cut into these shares of the
            way from one line to another."""
            q = np.full((rows+1,len(share)),lip)
            for _ in range(8):
                a = first(q)+share*(last(q)-first(q))
                q = lip+np.linspace(0,1,rows+1)[:,None]*(np.interp(a%(2*pi),turn,hem)-lip)
            return a,q
        points,faces = [],[]
        def add(p):
            first = sum(map(len,points))
            points.append(p.reshape(-1,3))
            return np.arange(first,first+len(points[-1])).reshape(p.shape[:-1])
        def sew(i):
            """Two triangles between each four corners. They face out where the
            columns run round to his right and the rows down."""
            a,b,c,d = i[:-1,:-1].ravel(),i[:-1,1:].ravel(),i[1:,1:].ravel(),i[1:,:-1].ravel()
            faces.extend((np.stack((a,b,c),1),np.stack((a,c,d),1)))
        a,q = grid(np.linspace(0,1,round_+1),right,lambda q:left(q)+2*pi)
        skin,q_hem = add(form.spread(a,q,lift)),q[-1]
        over_brow = np.linspace(left(lip),right(lip),brow+1)
        band = [np.r_[skin[0],add(form.spread(over_brow[1:-1],np.full(brow-1,lip),lift))]]
        ring = np.r_[a[0],over_brow[1:-1]+2*pi]
        for q_ in reversed(crown_rows):
            band.append(add(form.spread(ring,np.full(len(ring),q_),lift)))
        band = np.stack(band[::-1])
        band = np.column_stack((band,band[:,:1]))
        pole = add(form.spread(np.zeros(1),np.zeros(1),lift))
        faces.append(np.column_stack((np.full(len(ring),pole),band[0,1:],band[0,:-1])))
        sew(band)
        sew(skin)
        # The inside, as far back as the wall that closes it round the neck.
        for side,front,edge in ((1,right,skin[:,0]),(-1,left,skin[:,-1])):
            b,q = grid(np.linspace(0,1,deep+1),front,line(side,lambda p:p[...,2]-form.shut(p[...,1])))
            inner = form.spread(b,q,-.0065)
            sew(np.column_stack((edge,add(inner),add(inner[:,-1:]*(.35,1,1))))[:,::-side])
        rim = np.r_[skin[0,-1],band[-1,round_+1:-1],skin[0,0]]
        sew(np.stack((rim,*(add(form.spread(over_brow,np.full(brow+1,lip-k),-.0065)) for k in (0,.045)))))
        if fine:
            sew(np.stack((skin[-1],add(form.spread(a[-1],q_hem,-.0065)))))
            for i in add(over.spread((0,.5,1))):
                sew(i)
        return np.concatenate(points),np.concatenate(faces)
    return lay


def hood_piece(army,crown,**dyes):
    """Four cloths, one cut."""
    return Piece(army+" Marksman hood",marksman_hood(crown),(-.315,1.305,-.240),(.315,1.835,.240),.0017,density=.72,cage=.022,
                 looks={k:Look(v,.97,grain=.22,wear=.15,dust=.10) for k,v in dyes.items()},laid=hood_net(crown))


def water(army):
    """The bottle that hangs on the pack of the Americans and the Rebels."""
    return Piece(army+" Bottle",bottle,(-.052,-.115,-.052),(.052,.135,.052),.0014,220,40,.9,.006)


def common(army,digger=spade):
    """Tools and pocket finds every army carries, on each army's own sheet."""
    box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
    return [
        Piece(army+" Spade",digger,*box(.105,-.745,.245,-.030,.035),.0014,420,70,.8,.005),
        Piece(army+" Mallet",mallet,*box(.045,-.10,.32,-.090,.090),.0014,180,40,.8,.005),
        Piece(army+" Smoke",smoke,*box(.048,-.090,.100,-.050,.050),.0011,260,44,1.,.005),
        Piece(army+" Dressing",dressing,(-.036,-.068,-.068),(.024,.068,.068),.0011,240,44,1.,.005),
        Piece(army+" Flask",flask,(-.045,-.092,-.042),(.045,.090,.042),.0011,200,36,1.,.005),
        Piece(army+" Folio",folio,(-.022,-.080,-.070),(.034,.085,.070),.0012,180,36,1.,.005),
        Piece(army+" Rope",rope,(-.030,-.080,-.060),(.030,.080,.060),.0012,420,60,.8,.004),
        Piece(army+" Bedroll",bedroll(),*box(.215,-.072,.072,-.072,.072),.0018,440,60,.8,.008),
        Piece(army+" Whip",whip,(-.014,-.028,-.014),(.034,.440,.042),.0014,60,16,.7,.004),
        Piece(army+" Pack straps",pack_straps,*box(.215,1.085,1.490,-.140,.180),.0016,460,76,.9,.006),
    ]


COMMON_LOOKS = lambda:{
    "wood":Look("7d6a50",.62,grain=.18,wear=.3,dust=.14), "blade":Look("3d4038",.55,.35,.8,.12,.05,"8b8a84"),
    "steel":Look("7c7e80",.36,.85,.5,.06,.04,"a9aaa9"),
    "linen":Look("b9ad92",.96,grain=.08,dust=.10), "rope":Look("9b8a63",.95,grain=.25,wear=.1),
    "roll":Look("5b5a42",.93,grain=.10,dust=.14),
    # What a medic carries: his armband and sign, a stretcher, an open bag.
    "white":Look("cbc6b7",.93,grain=.05,dust=.10), "sign":Look(AID_INK,.90,grain=.05,dust=.06),
    "litter":Look("4a4e3b",.90,grain=.10,dust=.12), "pole":Look("6b6e66",.45,.55,.5,.10,.04,"a3a49f"), "grip":Look("1d1d1c",.80,dust=.10),
    "packet":Look("7d7a5a",.62,grain=.05,dust=.06), "splint":Look("a8683c",.80,grain=.05,dust=.06), "fluid":Look("b9c4c2",.22,wear=.1,dust=.03,grain=0),
    "lining":Look("3b3d33",.92,grain=.08,dust=.10), "mesh":Look("26282a",.85,grain=.10,dust=.08),
    # The game darkens and reddens this one again where it draws a wound.
    "wound":Look("844a44",.34,grain=.35,wear=0,dust=0,kind=1),
}


US_LOOKS = lambda:{
    "cloth":Look(prints("ocp"),.93), "gear":Look(prints("ocp"),.86,grain=.10,dust=.13),
    "cover":Look(prints("ocp"),.92,dust=.10), "web":Look("8a7e5f",.88,grain=.12), "trim":Look("74694d",.88),
    "pile":Look("857a5c",.98,grain=.16,wear=.1), "strap":Look("85775a",.85,dust=.05), "polymer":Look("5d5140",.52,dust=.08),
    "hardware":Look("83745a",.55,dust=.08), "cups":Look("7a6c52",.55,dust=.08), "black":Look("1e1e1e",.45,dust=.06),
    "rubber":Look("24221f",.75,dust=.08), "pads":Look("3a352c",.95,dust=.05), "foam":Look("18181a",1,dust=0),
    "tube":Look("6e6148",.6), "radio":Look("4a4438",.5), "glass":Look("0c0f11",.12,dust=.02),
    "lens":Look("15181a",.06,wear=0,dust=.02,grain=0), "clear":Look("6f746e",.05,wear=0,dust=.02,grain=0),
    "suede":Look("8b7150",.96,grain=.10,dust=.22), "canvas":Look("85704f",.93,grain=.10,dust=.18),
    "haul":Look("645640",.90,grain=.10,dust=.12),
    "sole":Look("5d4d39",.85,dust=.40), "lace":Look("7b6749",.9), "glove":Look("7e6f55",.9,grain=.10,dust=.10),
    "palm":Look("6a5840",.8,dust=.12), "guard":Look("675a45",.65), "skin":Look("b98a6c",.5,wear=0,dust=0,kind=0), "eye":Look("cfc4b8",.1,wear=0,dust=0,kind=0),
}


# Gaiter and hood under glasses, DVIDS photos 6210274 and 7090791.
US_MEN = {
    "Head":dict(style="gaiter",cloth="877251",skin="b98a6c",hair="4a3626",iris="5a4a35"),
    "Head B":dict(style="hood",cloth="ocp",skin="6b4937",hair="15100d",iris="2c1b12",nose=1.17,jaw=1.02),
    "Head C":dict(style="hood",cloth="343334",skin="a57a57",hair="1d1714",iris="33231a",nose=1.08,cheeks=1.03,jaw=1.03),
}


def helmet_fittings(army):
    """Rigid fittings selected on the same Face channel as the mask."""
    def part(name,sculpt,lo,hi,tris,far,cage=.005,looks=None,step=.0012,version=3):
        return Piece(army+" "+name,sculpt,lo,hi,step,tris,far,1.25,cage,looks=looks,version=version)
    if army=="FT":
        yield part("Helmet headlamp",cap_light,(-.105,1.605,-.182),(.105,1.720,.103),640,100)
    else:
        yield part("Helmet shoe",shroud_lock,(-.032,1.674,-.18),(.032,1.745,-.116),310,48,step=.0009)
        yield part("Helmet camera",helmet_camera,(-.040,1.674,-.20),(.040,1.788,-.116),600,86,step=.0009)
        yield part("Helmet beacon",crown_beacon,(-.044,1.738,-.072),(.044,1.793,.036),460,80,step=.001)
    if army in ("US","RU"):
        yield part("Helmet light",helmet_light,(-.145,1.655,-.146),(-.070,1.719,-.034),430,68,step=.0009)
        yield part("Helmet scrim",lambda c:helmet_scrim(c,army=="RU"),(-.144,1.621,-.196),(.144,1.799,.105),2400,370,.010,step=.0016,version=4)
    if army in ("US","CN"):
        yield part("Night sight",lambda c:night_sight(c,army=="US"),(-.080,1.670,-.217),(.060,1.840,-.067),1200,172,
                   looks={"nods":Look("947956" if army=="US" else "343932",.55),"optic":Look("294143",.11,dust=.01)})
    if army!="FT":
        shell = {"US":us_shell,"RU":ru_shell,"CN":cn_shell}[army]
        yield part("Goggles",lambda c:goggles(c,shell),(-.136,1.600,-.215),(.136,1.755,.125),1050,300,
                   looks={"visor":Look("302c26" if army=="RU" else "252d31",.09,dust=.03,grain=0)})
    if army in ("RU","FT"):
        yield part("Glasses",eyewear("glass"),(-.085,1.585,-.155),(.085,1.640,.012),480,170,.004,step=.0008)


def heads(army,men,crop,tris=2000,far=300):
    """Each soldier wears his own face covering on both skins."""
    out = []
    for name,man in men.items():
        dye = man["cloth"]
        wrap = prints(dye) if isinstance(dye,str) and dye in ("ocp","xingkong","multicam") else dye
        shape = {k:v for k,v in man.items() if k not in ("skin","hair","iris","cloth")}
        bare = bool(man.get("locks"))
        out.append(Piece(f"{army} {name}",masked_head(**shape),
                         (-.100,1.430,-.172),(.100,1.76,.100),.0012,round(tris*1.25) if bare else tris,far,1.4,.004,
                         complexion(**shape,skin=man["skin"],hair=man["hair"],iris=man["iris"]),
                         looks={"mask":Look(wrap,.94,grain=.14,wear=.1,dust=.06)},
                         version=7 if bare else 6,crop=None if bare else crop))
    return out


def us():
    spec = dict(seed=2,leg=("ocp",),sleeve=("ocp",),coat=("ocp",),pile="857a5c")
    pieces = suit("US",spec)
    box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
    pieces += helmet_fittings("US")
    pieces += heads("US",US_MEN,((0,1.690,-.130),(0,1,.174)))
    pieces += [
        Piece("US Boot",boots,(-.075,-.004,-.205),(.075,.242,.095),.0014,1150,190,1.15,.006),
        Piece("US Glove",gloves,(-.075,.705,-.080),(.055,.90,.060),.0008,2600,260,1.5,.0030,unbend=open_hand,version=2),
        Piece("US Helmet",us_helmet,*box(.122,1.59,1.775,-.175,.145),.0013,1900,300,1.3,.007),
        Piece("US Headset",headset,*box(.129,1.530,1.688,-.160,.116),.0011,1150,176,1.3,.005),
        Piece("US Chin strap",chin_strap,*box(.105,1.483,1.67,-.142,.06),.0010,420,90,1.3,.0035,version=2),
        Piece("US Glasses",eyewear(),*box(.085,1.585,1.640,-.155,.012),.0008,480,170,1.6,.004),
        Piece("US Vest",us_vest,*box(.225,1.085,1.515,-.215,.205),.0017,2400,400,1.,.013),
        Piece("US Mag pouch",mag_pouch(),(-.05,-.088,-.034),(.05,.088,.028),.0011,240,40,1.,.006),
        Piece("US Bag",utility_pouch((.066,.072,.034)),(-.08,-.092,-.060),(.08,.088,.045),.0013,300,48,1.,.020),
        Piece("US Belt pouch",belt_pouch((.0600,.0680,.0290)),(-.070,-.084,-.056),(.070,.084,.040),.0012,300,48,1.,.018),
        Piece("US Radio",radio,(-.05,-.085,-.036),(.05,.285,.070),.0012,420,60,1.,.005),
        Piece("US Knee pad",knee_pad,(-.070,-.106,-.112),(.070,.090,-.012),.0011,240,40,1.,.005,crop=((0,0,-.026),(0,0,1))),
        Piece("US Belt",war_belt,*box(.215,.950,1.020,-.170,.160),.0016,560,110,1.,.006),
        Piece("US Pack",assault_pack,*box(.185,1.045,1.525,-.20,.385),.0021,1500,240,.85,.012),
        Piece("US Kit pouch",utility_pouch((.0360,.0560,.0200)),(-.050,-.076,-.046),(.050,.072,.030),.0011,280,44,1.,.012),
        Piece("US Small pack",small_pack("haul"),*box(.200,1.030,1.262,.150,.312),.0018,900,150,.9,.010),
        Piece("US Aid bag",us_aid_bag,*box(.255,1.015,1.530,.145,.390),.0021,2000,320,.85,.013),
    ]+medic_kit("US",-.2134,-.0037,.0653,.0670)+[hood_piece("US",OVER_HELMET,net="3d3b28",jute="6f6140",husk="45482c",bark="3a2e22")]+common("US")+[water("US")]+arms.us()+marksmen.pieces("us")+launchers.pieces("us")+missiles.pieces("us")+rockets.pieces("us")+gunteams.pieces("us")+controllers.us()
    return pieces,{**arms.WEAPON_LOOKS,**COMMON_LOOKS(),**US_LOOKS()}


RUSSIA_LOOKS = lambda:{
    "cloth":Look(prints("emr worn"),.93), "gear":Look(prints("emr"),.87,grain=.10,dust=.07),
    "cover":Look(prints("emr"),.92,dust=.06), "web":Look("53593b",.88,grain=.12,dust=.08), "trim":Look("666a4e",.90,grain=.10),
    "pile":Look("4d5238",.98,grain=.16,wear=.1), "strap":Look("3a3c2d",.88,dust=.05), "polymer":Look("20211f",.50,dust=.08),
    "hardware":Look("454a32",.52,dust=.08), "black":Look("1c1c1c",.45,dust=.06), "rubber":Look("1c1c1b",.78,dust=.08),
    "pads":Look("2b2b26",.95,dust=.05), "radio":Look("33372a",.5), "glass":Look("0c0f11",.12,dust=.02),
    "visor":Look("2b2a26",.07,wear=0,dust=.05,grain=0), "knit":Look("35352a",.98,grain=.20,wear=.15,dust=.06),
    "khaki":Look("776b4a",.95,grain=.12,dust=.10), "haul":Look("3f4531",.90,grain=.10,dust=.08), "leather":Look("4b3424",.54,wear=.6,dust=.14,kind=1),
    "suede":Look("1f1e1d",.52,wear=.35,dust=.14,kind=.5), "canvas":Look("1d1c1b",.80,wear=.3,dust=.10), "sole":Look("1b1a19",.85,dust=.28),
    "lace":Look("181817",.9), "glove":Look("242425",.88,grain=.12,dust=.08), "palm":Look("1d1d1e",.75,dust=.10),
    "guard":Look("29292b",.65), "skin":Look("c29a7f",.5,wear=0,dust=0,kind=0), "eye":Look("cfc4b8",.1,wear=0,dust=0,kind=0),
}


# Olive hood drawn up beneath the chin strap, https://janhusar.com/projects/5256664
RUSSIA_MEN = {
    "Head":dict(style="hood",cloth="454632",skin="bb9175",hair="5d4530",iris="46545a",nose=.98,cheeks=1.02),
    "Head B":dict(style="hood",cloth="252526",skin="bb9175",hair="5a432f",iris="4a553f"),
    "Head C":dict(style="mesh",cloth="594e3c",skin="b38a68",hair="1d1714",iris="2f2118",nose=1.06,cheeks=1.09,jaw=1.02),
}


# VKPO field uniform: the jacket hangs over the belt, the trousers are gathered above the boots.
FIELD_CUT = dict(
    coat=((.806,0,.014,.214,.162,2.3),(.88,0,.013,.206,.150,2.3),(.965,0,.007,.190,.134,2.3),
          (1.04,0,.002,.180,.129,2.3),(1.09,0,.001,.176,.127,2.3),(1.15,0,.001,.181,.130,2.3),
          (1.24,0,.001,.190,.136,2.3),(1.33,0,.001,.189,.132,2.3),(1.385,0,.002,.183,.117,2.2),
          (1.415,0,.003,.173,.105,2.1),(1.438,0,.004,.151,.094,2),(1.455,0,.003,.121,.086,2),(1.470,0,.001,.096,.081,2),(1.486,0,-.002,.083,.078,2),(1.512,0,-.004,.081,.079,2)),
    leg=((.164,.098,.011,.040,.046),(.183,.098,.011,.055,.067),(.214,.098,.011,.082,.096),(.262,.098,.011,.086,.101),
         (.38,.098,.012,.084,.097),(.52,.098,0,.084,.096),(.7,.098,.003,.095,.106),(.83,.098,.004,.100,.113),
         (.92,.092,.002,.087,.109),(.985,.086,.0,.074,.098)))


def russia():
    spec = dict(seed=5,leg=("emr worn",),sleeve=("emr worn",),coat=("emr worn",),pile="4d5238",
                trousers=field_trousers,sleeves=field_sleeve,coats=field_coat,cut=dict(FIELD_CUT,length=(1.06,1.15,1.16),girth=(1.07,1.10,1.06)))
    pieces = suit("RU",spec)
    box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
    pieces += helmet_fittings("RU")
    pieces += heads("RU",RUSSIA_MEN,((0,1.690,-.130),(0,1,.174)))
    pieces += [
        Piece("RU Boot",boots,(-.075,-.004,-.205),(.075,.242,.095),.0014,1150,190,1.15,.006),
        Piece("RU Glove",gloves,(-.075,.705,-.080),(.055,.90,.060),.0008,2600,260,1.5,.0030,unbend=open_hand,version=2),
        Piece("RU Helmet",ru_helmet,*box(.126,1.575,1.780,-.180,.125),.0013,1700,300,1.3,.007),
        Piece("RU Chin strap",ru_chin_strap,*box(.105,1.483,1.67,-.142,.06),.0010,380,80,1.3,.0035,version=2),
        Piece("RU Vest",ru_vest,*box(.235,1.045,1.545,-.215,.210),.0017,2500,420,1.,.013),
        Piece("RU Mag pouch",lapped_pouch((.0385,.0960,.0255)),(-.05,-.112,-.050),(.05,.108,.040),.0011,280,44,1.,.007),
        Piece("RU Kit pouch",lapped_pouch((.0420,.0560,.0230),.66),(-.055,-.080,-.050),(.055,.070,.038),.0011,240,40,1.,.007),
        Piece("RU Radio",azart,(-.05,-.095,-.036),(.05,.245,.040),.0011,400,60,1.,.005),
        Piece("RU Knee pad",ru_knee_pad,(-.096,-.112,-.122),(.096,.104,.050),.0011,420,60,1.,.006,crop=((0,0,.010),(0,0,1))),
        Piece("RU Belt",leather_belt,*box(.215,.945,1.025,-.170,.160),.0014,520,110,1.,.006),
        Piece("RU Haversack",gas_mask_bag,(-.110,-.125,-.085),(.110,.120,.070),.0015,420,60,.95,.008),
        Piece("RU Entrenching tool",entrenching_tool,(-.095,-.210,-.036),(.095,.325,.036),.0013,340,50,.9,.006),
        Piece("RU Pack",ru_pack,*box(.195,1.010,1.520,.150,.400),.0021,1700,260,.85,.013),
        Piece("RU Long pouch",lapped_pouch((.0440,.1060,.0260)),(-.056,-.124,-.052),(.056,.120,.042),.0012,280,44,1.,.012),
        Piece("RU Small pack",small_pack("haul"),*box(.200,1.030,1.262,.150,.312),.0018,900,150,.9,.010),
        Piece("RU Box pouch",belt_pouch((.1290,.0850,.0475),straps=(-.0680,.0680)),(-.142,-.100,-.074),(.142,.100,.058),.0014,420,64,1.,.012),
        Piece("RU Aid bag",ru_aid_bag,*box(.260,1.020,1.530,.155,.390),.0021,2000,320,.85,.013),
    ]+medic_kit("RU",-.2149,-.0057,.0665,.0685)+[hood_piece("RU",OVER_HELMET,net="5f5636",jute="9a8a58",husk="7d7142",bark="4f4530")]+common("RU",shovel)+arms.russia()+marksmen.pieces("russia")+launchers.pieces("russia")+missiles.pieces("russia")+rockets.pieces("russia")+gunteams.pieces("russia")+controllers.russia()
    return pieces,{**arms.WEAPON_LOOKS,**arms.RUSSIAN_LOOKS,**COMMON_LOOKS(),**RUSSIA_LOOKS()}


CHINA_LOOKS = lambda:{
    "cloth":Look(prints("xingkong"),.93), "gear":Look(prints("xingkong"),.84,grain=.08,dust=.08),
    "cover":Look(prints("xingkong"),.92,dust=.07), "web":Look("5f6448",.86,grain=.10,dust=.08), "trim":Look("4b4f3b",.88),
    "pile":Look("666a48",.98,grain=.16,wear=.1), "strap":Look("4a4c3c",.86,dust=.05), "polymer":Look("3d4034",.52,dust=.08),
    "hardware":Look("5b5d58",.50,dust=.07), "cups":Look("585a56",.52,dust=.07), "clamp":Look("74766f",.42,.35,.5,.06,.04,"a9aaa6"),
    "black":Look("1c1d1d",.46,dust=.06), "rubber":Look("1d1d1c",.78,dust=.08), "pads":Look("2f302a",.95,dust=.05), "foam":Look("6b644c",1,dust=0),
    "radio":Look("2f322b",.5), "glass":Look("0c0f11",.12,dust=.02), "lens":Look("15181a",.06,wear=0,dust=.02,grain=0),
    "lamp":Look("a9b2b4",.10,wear=0,dust=.02,grain=0), "nods":Look("3b3e33",.50,dust=.07), "belt":Look("94835d",.86,grain=.12,dust=.08), "mat":Look("4c5342",.93,grain=.08,dust=.12), "cord":Look("3a3c30",.9), "haul":Look("474d37",.90,grain=.10,dust=.08),
    "suede":Look("62533d",.96,grain=.10,dust=.16), "canvas":Look("594d3a",.93,grain=.10,dust=.14), "sole":Look("2c2a26",.85,dust=.30),
    "lace":Look("615540",.9), "glove":Look("6b6a52",.9,grain=.10,dust=.08), "palm":Look("2b2b28",.8,dust=.10), "guard":Look("33342e",.62),
    "skin":Look("bd9270",.5,wear=0,dust=0,kind=0), "eye":Look("cfc4b8",.1,wear=0,dust=0,kind=0),
}


# Dark hood under the helmet, https://military.cnr.cn/zdgz/20240104/t20240104_526547229.shtml
CHINA_MEN = {
    "Head":dict(style="hood",cloth="303335",skin="bd9270",hair="171311",iris="2a1b13",nose=1.03,cheeks=1.06,fold=1.),
    "Head B":dict(style="gaiter",cloth="xingkong",skin="ab7f5c",hair="14110f",iris="261911",nose=1.10,cheeks=1.09,jaw=1.03,fold=.85),
    "Head C":dict(style="hood",cloth="xingkong",skin="c79f7e",hair="1a1614",iris="2d1e15",nose=.98,cheeks=1.02,jaw=.97,fold=1.),
}


def china():
    spec = dict(seed=8,leg=("xingkong",),sleeve=("xingkong",),coat="968a6b",pile="666a48",coats=combat_shirt,crease=.42,cut=dict(
        coat=((.842,0,.010,.200,.136,2.3),(.90,0,.010,.197,.135,2.3),(.98,0,.005,.184,.127,2.3),
              (1.05,0,.002,.173,.122,2.3),(1.09,0,.001,.169,.120,2.3),(1.15,0,.001,.176,.125,2.3),
              (1.24,0,.001,.186,.132,2.3),(1.33,0,.001,.186,.130,2.3),(1.385,0,.002,.181,.115,2.2),
              (1.415,0,.003,.171,.103,2.1),(1.438,0,.004,.149,.091,2),(1.454,0,.003,.117,.081,2),(1.468,0,.001,.089,.075,2),(1.480,0,-.002,.074,.070,2),(1.496,0,-.006,.069,.068,2)),
        leg=((.160,.098,.011,.040,.046),(.179,.098,.011,.055,.067),(.213,.098,.011,.081,.097),(.262,.098,.011,.083,.100),
             (.38,.098,.012,.081,.094),(.52,.098,0,.081,.093),(.7,.098,.003,.091,.102),(.83,.098,.004,.097,.110),
             (.92,.092,.002,.086,.108),(.985,.086,.0,.074,.098)),
        length=(1.045,1.13,1.14),girth=(1.04,1.08,1.04)))
    pieces = suit("CN",spec)
    box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
    pieces += helmet_fittings("CN")
    pieces += heads("CN",CHINA_MEN,((0,1.690,-.130),(0,1,.174)))
    pieces += [
        Piece("CN Boot",boots,(-.075,-.004,-.205),(.075,.242,.095),.0014,1150,190,1.15,.006),
        Piece("CN Glove",gloves,(-.075,.705,-.080),(.055,.90,.060),.0008,2600,260,1.5,.0030,unbend=open_hand,version=2),
        Piece("CN Helmet",cn_helmet,*box(.126,1.585,1.780,-.180,.145),.0013,1900,300,1.3,.007),
        Piece("CN Headset",clamp_headset,*box(.142,1.530,1.700,-.165,.110),.0011,1320,204,1.3,.005),
        Piece("CN Chin strap",chin_strap,*box(.105,1.483,1.67,-.142,.06),.0010,420,90,1.3,.0035,version=2),
        Piece("CN Glasses",eyewear(),*box(.085,1.585,1.640,-.155,.012),.0008,480,170,1.6,.004),
        Piece("CN Vest",cn_vest,*box(.225,1.085,1.510,-.215,.205),.0017,2300,400,1.,.013),
        Piece("CN Mag pouch",cn_mag,(-.048,-.085,-.042),(.048,.122,.036),.0011,300,48,1.,.006),
        Piece("CN Grenade pouch",grenade_pouch,(-.085,-.068,-.050),(.085,.078,.042),.0012,360,56,1.,.007),
        Piece("CN Rigid carrier",rigid_carrier,(-.046,-.078,-.030),(.046,.116,.030),.0011,260,44,1.,.006),
        Piece("CN Aid pouch",aid_pouch,(-.088,-.092,-.062),(.088,.092,.050),.0013,300,48,1.,.007),
        Piece("CN Radio",radio,(-.05,-.085,-.036),(.05,.285,.070),.0012,420,60,1.,.005),
        Piece("CN Knee pad",knee_pad,(-.070,-.106,-.112),(.070,.090,-.012),.0011,240,40,1.,.005,crop=((0,0,-.026),(0,0,1))),
        Piece("CN Belt",web_belt,*box(.215,.950,1.020,-.165,.160),.0014,480,100,1.,.006),
        Piece("CN Small pack",small_pack("haul"),*box(.200,1.030,1.262,.150,.312),.0018,900,150,.9,.010),
        Piece("CN Pack",cn_pack,*box(.225,.985,1.505,.160,.375),.0021,1800,270,.85,.012),
        # The squad gunner's hundred round pouches, and what a medic carries.
        Piece("CN Drum pouch",arms.belt_drum,(-.070,-.068,-.042),(.070,.076,.042),.0011,340,56,1.,.010),
        Piece("CN Belt pouch",belt_pouch((.0830,.0680,.0470)),(-.096,-.084,-.074),(.096,.084,.058),.0012,360,56,1.,.012),
        Piece("CN Kit pouch",utility_pouch((.0360,.0560,.0200)),(-.048,-.068,-.040),(.048,.070,.032),.0011,280,44,1.,.006),
        Piece("CN Aid case",cn_aid_case,*box(.190,1.005,1.522,.155,.345),.0020,1100,190,.9,.009),
    ]+medic_kit("CN",-.2113,-.0065,.0650,.0676)+[hood_piece("CN",OVER_LAMP,net="383c29",jute="6b6038",husk="3f452b",bark="3a2f24")]+common("CN",shovel)+arms.china()+marksmen.pieces("china")+launchers.pieces("china")+missiles.pieces("china")+rockets.pieces("china")+gunteams.pieces("china")+controllers.china()
    return pieces,{**arms.WEAPON_LOOKS,**arms.CHINESE_LOOKS,**COMMON_LOOKS(),**CHINA_LOOKS()}


# ------------------------------------------------------------------ Rebels

# What brown canvas rubs to along its edges and at the elbow, and blue denim on
# the thigh, in its creases and at the hem.
WORN_CANVAS,WORN_DENIM = ("8f7c5e","85704f"),("7f8b99","8995a2","8d959c")


def work_coat(cloth,seed,spec):
    """A builder's duck canvas coat: brass zip under a storm flap, patch
    pockets riveted at the corners and a corduroy neck."""
    pale,_ = spec.get("worn",WORN_CANVAS)
    s = limb_sheet("coat",cloth,seed,1.14,.815,1.500)
    front,back = .25*s.width,.75*s.width
    for side in (0,.5):
        s.seam(s.around(side*s.width))
    s.seam(s.around(back+.125)+.03*(s.y-1.1),where=s.y-1.36)
    s.seam(s.around(back-.125)-.03*(s.y-1.1),where=s.y-1.36)
    s.seam(s.y-1.360,where=np.abs(s.around(back))-.28)
    s.patch(s.box(front+.014,s.at(1.13),.066,.68,.002),.0018,stitched="double")
    s.tint(np.exp(-(s.around(front-.022)/.0022)**2),"8a6f3a",.5)
    for e in (-1,1):
        pocket = s.box(front+e*.120,s.at(.905),.165,.150,.014)
        s.patch(pocket,.0018,.006,stitched="double")
        s.patch(s.box(front+e*.120,s.at(.978),.172,.024,.004),.0014,.002)
        s.tint(.55*np.exp(-((pocket+.003)/.004)**2),pale)
        for k in (-1,1):
            s.tint((np.hypot(s.around(front+e*.120+k*.074),s.y-.972)<.0046)*1.,"8d6c3f",.45)
    s.patch(s.box(front-.112,s.at(1.330),.120,.125,.010),.0015,.004,stitched="double")
    s.patch(s.box(front-.112,s.at(1.386),.128,.040,.005),.0016,.003)
    # The neck: corduroy, cut across.
    cord = np.clip((s.y-1.452)/.004,0,1)
    s.tint(cord,"41301f",.97)
    s.relief += .0008*np.sin(s.u*2*np.pi/.0054)*cord
    for at in (.827,.835):
        s.stitch(s.y-at)
    s.tint(.45*np.exp(-((s.y-.815)/.006)**2),pale)
    s.dust(.10+.22*np.exp(-(s.y-.815)/.07),"8a7a62")
    return s


def work_sleeve(cloth,seed,spec):
    """Two-piece sleeve in the same canvas, doubled at the elbow, with a
    button cuff rubbed pale along its edge."""
    pale,thin = spec.get("worn",WORN_CANVAS)
    s = limb_sheet("sleeve",cloth,seed,.45,.838,1.439)
    back = .25*s.width
    s.seam(s.around(back+.045))
    s.seam(s.around(0),double=False)
    s.patch(s.box(back+.004,s.at(1.095),.138,.215,.012),.0016,stitched="double")
    s.seam(s.y-.892)
    s.tint(.50*np.exp(-((s.y-.8405)/.004)**2),pale)
    s.tint((np.hypot(s.around(back+.012),s.y-.866)<.0070)*1.,"6e5430",.45)
    elbow = np.exp(-(s.around(back)/.06)**2-((s.y-1.09)/.09)**2)
    s.tint(.30*elbow,thin)
    s.dust(.09+.20*elbow+.22*np.exp(-(s.y-.838)/.07),"8a7a62")
    return s


def jersey(s,seed):
    """Brushed cotton knit: a fleck in the yarn. Its rows are finer than the
    baked sheet can show."""
    s.colour *= (1+.11*noise(np.stack((s.u,s.v*.7),-1),380,seed,2))[...,None]


def hooded_coat(cloth,seed,spec):
    """A pullover with a pouch across the belly and a ribbed hem."""
    s = limb_sheet("coat",cloth,seed,1.10,.858,1.480)
    front = .25*s.width
    jersey(s,seed)
    for side in (0,.5):
        s.seam(s.around(side*s.width),double=False)
    pouch_ = np.maximum(s.box(front,s.at(.985),.330,.190,.010),.95*(np.abs(s.around(front))-.110)+.70*(s.y-1.010))
    s.patch(pouch_,.0022,.009,stitched="double")
    s.seam(s.y-1.392-.030*np.cos(s.around(front)*9),double=False,where=np.abs(s.around(front))-.17)
    rib = np.clip((.905-s.y)/.004,0,1)
    s.relief += .0011*np.sin(s.u*2*np.pi/.0062)*rib
    s.colour *= (1-.10*rib)[...,None]
    s.seam(s.y-.906,double=False,depth=.0022)
    s.dust(.07+.16*np.exp(-(s.y-.858)/.05),"7d705c")
    return s


def hooded_sleeve(cloth,seed,spec):
    """Dropped shoulder, no pockets, a ribbed cuff pulled down on the glove."""
    s = limb_sheet("sleeve",cloth,seed,.44,.838,1.439)
    back = .25*s.width
    jersey(s,seed)
    s.seam(s.around(0),double=False)
    rib = np.clip((.895-s.y)/.004,0,1)
    s.relief += .0011*np.sin(s.u*2*np.pi/.0058)*rib
    s.colour *= (1-.10*rib)[...,None]
    s.seam(s.y-.896,double=False,depth=.0022)
    elbow = np.exp(-(s.around(back)/.06)**2-((s.y-1.10)/.09)**2)
    s.dust(.06+.26*elbow+.22*np.exp(-(s.y-.838)/.06),"7d705c")
    return s


def jeans(cloth,seed,spec):
    """Worn denim work trousers, pale over the thigh, with a second layer sewn
    over the knee and a hem trodden and frayed on the boot."""
    pale,crease,hem = spec.get("worn",WORN_DENIM)
    s = limb_sheet("leg",cloth,seed,.60,.128,.985)
    side,front,back = .5*s.width,.75*s.width,.25*s.width
    knee = s.patch(s.box(front+.002,s.at(.535),.172,.300,.016),.0016,.003,stitched="double")
    yarn = noise(np.stack((s.u,s.v*.16),-1),380,seed,2)
    s.colour *= (1+.07*yarn)[...,None]
    worn = .30*np.exp(-(s.around(front)/.066)**2)*np.clip((s.y-.36)/.10,0,1)*np.clip((.93-s.y)/.10,0,1)
    worn += .22*np.exp(-(s.around(front)/.070)**2-((s.y-.520)/.060)**2)
    worn += .17*np.exp(-(s.around(back)/.09)**2-((s.y-.885)/.075)**2)
    worn += .26*np.exp(-((knee+.002)/.0035)**2)
    s.tint(worn*(1+.3*yarn),pale)
    for k,turn in ((0,14),(1,4),(2,-7)):
        # Creases set at the top of the thigh.
        s.tint(.22*np.clip(1-np.abs(s.box(front-.012,s.at(.905-k*.026),.150,.0001,.0001,turn))/.006,0,1),crease)
    s.seam(s.around(side))
    s.seam(s.around(0),double=False)
    s.patch(s.box(back,s.at(.880),.150,.155,.012),.0014,.002,stitched="double")
    s.seam(s.box(front+.030,s.at(.965),.150,.130,.05),double=False,depth=.0012,where=s.box(front+.020,s.at(.925),.16,.10,.01))
    s.seam(s.y-.1445,depth=.0014)
    s.tint(.75*np.clip((.1335-s.y)/.0040+.5*yarn,0,1),hem)
    kneel = np.exp(-(s.around(front)/.075)**2-((s.y-.51)/.085)**2)
    s.dust(.46*np.exp(-(s.y-.128)/.085)+.24*kneel+.09,"7b6c55")
    return s


def work_gloves(c):
    """Cowhide work gloves, creased at the joints, with a loose stitched cuff."""
    hand = fist(c.p,c.plain,c.skin)
    if not c.plain:
        crease = np.exp(-(noise(c.p*np.array((1,1.5,1)),95,112,2)/.09)**2)
        hand = hand-.0007*noise(c.p,48,111,2)+.0005*crease
    c.add(hand-.0010,"glove")
    if c.skin=="index":
        return
    q = c.p*np.array((1,1,.93))
    out = np.hypot(q[:,0]-.002,q[:,2])
    flare = .0385+.10*np.clip(c.y-.846,0,.05)-(0 if c.plain else (.0018*np.cos(np.arctan2(c.x,c.z)*4+1)+.0012*noise(c.p,40,114,2))*np.clip((c.y-.84)/.03,0,1))
    c.add(np.maximum(np.maximum(out-flare,c.y-.892),.836-c.y),"glove",.005)
    if c.plain:
        return
    c.cut(np.maximum(np.maximum(out-flare+.0030,.876-c.y),0*c.x-1),.001)
    c.cut(np.maximum(np.abs(c.y-.8415)-.0007,np.abs(out-flare)-.0014))
    c.cut(np.maximum(np.abs(c.y-.8860)-.0005,np.abs(out-flare)-.0010))
    # Split leather patch on the palm.
    c.stain(np.maximum(np.maximum(c.x-.0095-.10*(c.y-.75),c.y-.826),.735-c.y),"palm")


def watch_cap(c):
    """A knitted cap with its edge turned up, a little slack at the crown."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    shell = dome(p,(0,1.6520,-.0255),(.0840,.0905,.1120))
    shell -= .0055*ease((y-1.676)/.032)
    shell = join(shell,ellipsoid(p,(0,1.7180,.0140),(.054,.0290,.060)),.030)
    brim = np.interp(z,(-.140,-.105,-.050,.0,.040,.085),(1.6520,1.6505,1.6450,1.6340,1.6120,1.6020))
    a = np.arctan2(c.x,-z-.0245)
    if not c.plain:
        # Ribs run to the crown and gather there.
        out = np.clip(np.hypot(c.x,z+.0245)/.08,.05,1.2)
        shell = shell-.0022*noise(p,26,113,2)-.0011*np.cos(a*46)*np.clip(out*1.6-.35,0,1)
    c.add(np.maximum(shell,brim-y),"knit")
    if not c.plain:
        c.cut(dome(p,(0,1.6520,-.0255),(.0780,.0845,.1055)),material="knit")
    fold = np.maximum(np.maximum(shell-.0052-(0 if c.plain else .0010*np.cos(a*46+pi)),-(shell+.004)),np.maximum(brim-.0010-y,y-brim-.0440))
    c.add(fold,"knit",.0030)


def dome(p,centre,radii,power=2.3):
    """An ellipsoid with fuller corners in plan, as a hat has on a head."""
    q = np.abs(p-np.asarray(centre))/np.asarray(radii)
    return (np.hypot((q[:,0]**power+q[:,2]**power)**(1/power),q[:,1])-1)*min(radii)


def steel_shell(p,grow=0):
    q = p-np.array((0,1.6590,-.0260))
    q[:,1] = np.where(q[:,1]<0,q[:,1]*.55,q[:,1])
    return ellipsoid(q,(0,0,0),(.1120+grow,.1070+grow,.1325+grow))


def steel_wall(p):
    """The rim of the SSh-68 and its outside. The wall kicks out over the last
    two centimetres."""
    from scipy.interpolate import PchipInterpolator
    rim = PchipInterpolator((-.2,-.155,-.110,-.060,.0,.060,.105,.2),(1.6640,1.6620,1.6520,1.6360,1.6290,1.6270,1.6270,1.6270))(np.clip(p[:,2],-.2,.2))
    kick = .0085*np.clip(1-(p[:,1]-rim)/.024,0,1)**2
    return rim,kick,steel_shell(p)-kick


def steel_helmet(c):
    """SSh-68: one pressing of steel, its lip rolled out all round, the brow a
    little higher than the ears. Four rivets hold the liner."""
    p,y = c.p,c.y
    rim,kick,shell = steel_wall(p)
    c.add(np.maximum(shell,rim-y),"helm")
    c.cut(np.maximum(steel_shell(p,-.0125 if c.plain else -.0035)-kick,rim-.02-y),material="pads")
    c.add(np.hypot(np.maximum(np.abs(shell+.0012)-.0010,0),y-rim-.0008)-.0017,"helm",.0015)
    if c.plain:
        return
    c.add(np.maximum(np.abs(steel_shell(p,-.0170))-.0022,np.maximum(rim+.012-y,y-rim-.050)),"leather")
    for a in np.radians((-128,-52,52,128)):
        at = np.array((.1120*sin(a),1.6720,-.0260-.1325*cos(a)))
        c.add(ellipsoid(p,at,(.0036,.0036,.0036)),"helm",.0006)
    # Knocks and scrapes.
    c.d = c.d+.0009*np.clip(noise(p,30,115,2)-.32,0,1)


def ticking_cover(c):
    """Striped mattress cloth cut up for a helmet cover: tied round with cord,
    its raw hem hanging over the rim, two holes in it mended."""
    p,x,y,z = c.p,c.x,c.y,c.z
    rim,_,shell = steel_wall(p)
    a = np.arctan2(x,-z-.026)
    tied = rim+.0230+.0025*np.sin(a*2+.6)
    over = y-tied
    # Gathers run from the cord both ways and die out towards the crown.
    gather = np.exp(-np.abs(over)/.026)*np.cos(a*(17 if c.plain else 31)+2.1*np.sin(a*3)+over*30)
    lift = .0062-.0030*np.exp(-(over/.0055)**2)+(.0008 if c.plain else .0017)*gather
    lift += .0040*np.clip(-over/.022,0,1)**1.5
    if not c.plain:
        lift += .0034*noise(p,21,171,2)+.0007*noise(p,95,172,2)
    # The steel never shows through.
    lift = np.maximum(lift,.0048 if c.plain else .0040)
    hem = rim-.0065+.0035*np.sin(a*5+1)-.0030*np.sin(a*11)
    if not c.plain:
        hem += .0030*np.sign(np.sin(a*83+3*np.sin(a*9)))*np.clip(noise(p,40,173,1)+.2,0,1)
    cloth = np.maximum.reduce((shell-lift,(-.0030 if c.plain else -.0008)-shell,hem-y))
    c.add(cloth,"ticking",.0008)
    stripe = np.minimum(np.abs(np.abs(x-.012-.10*(z+.026))-.0150)-.0042,np.abs(x-.012-.10*(z+.026))-.0016)
    c.stain(np.maximum(stripe,.03-np.abs(np.sin(z*9+.7))),"stripe")
    for at,half,turn in (((.066,1.727,-.099),(.026,.021),.35),((-.070,1.737,.028),(.024,.028),-.5)):
        out = np.array(at)-(0,1.659,-.026)
        out /= np.linalg.norm(out)
        along = np.cross((0,1,0),out)
        along /= np.linalg.norm(along)
        up = np.cross(out,along)
        q = p-np.array(at)
        u,v = q@along,q@up
        u,v = u*cos(turn)+v*sin(turn),v*cos(turn)-u*sin(turn)
        edge = np.maximum(np.maximum(np.abs(u)-half[0],np.abs(v)-half[1])+(0 if c.plain else .0022*noise(p,60,174,1)),.020-(p-(0,1.659,-.026))@out)
        c.coat(edge,.0014,"mend",.0004)
        if not c.plain:
            c.coat(np.maximum(np.abs(edge+.0026)-.0021,.55-np.abs(np.sin((u+v)*420))),.0009,"cordage")
    c.add(np.hypot(shell-.0046,over)-(.0034 if c.plain else .0025),"cordage",.0006)
    if c.plain:
        return
    # Tied off behind his left ear.
    c.add(ellipsoid(p,(-.1130,1.6530,.0330),(.0055,.0062,.0070)),"cordage",.002)
    for end,sway in ((.0520,.006),(.0410,-.007)):
        c.add(path(p,((-.1140,1.6520,.0330),(-.1220,1.6340,.0330+sway),(-.1190,1.6050,end)),(.0022,.0020,.0019),.001),"cordage")


def head_shawl(c):
    """A checked cotton shawl twisted and wound twice round the helmet, knotted
    over the left ear with one end hanging."""
    p,x,y,z = c.p,c.x,c.y,c.z
    rim,_,shell = steel_wall(p)
    a = np.arctan2(x,-z-.026)
    for k,(up,r,flat) in enumerate(((.0270,.0170,.62),(.0460,.0140,.66))):
        line = rim+up+(.0070,-.0085)[k]*np.sin(a+(.5,1.1)[k])+.0025*np.sin(a*4+k)
        out = (shell-.0085)/flat
        twist = np.arctan2(y-line,out)
        roll = np.hypot(out,y-line)-r
        if not c.plain:
            roll = roll-.0030*np.cos(twist*3+a*9+k)-.0024*noise(p,48,181+k,2)-.0006*noise(p,150,183+k,2)
        c.add(np.maximum(roll*.62,-.0005-shell),"scarf",.003)
    c.add(np.maximum.reduce((shell-.0095,-.0005-shell,np.abs(y-rim-.0365)-.0150)),"scarf",.004)
    c.add(ellipsoid(p,(-.1260,1.6680,.0120),(.0150,.0170,.0210),turned("x",20)),"scarf",.007)
    tail = path(p*np.array((1.9,1,1)),((-.1290*1.9,1.6620,.0140),(-.1300*1.9,1.6260,.0250),(-.1230*1.9,1.5840,.0330)),(.0110,.0190,.0230),.010)/1.9
    if not c.plain:
        tail = tail-.0016*np.sin(z*330+y*60+2*noise(p,30,185,1))
    c.add(np.maximum(tail,1.5790+.10*(z-.03)-y),"scarf",.004)
    if c.plain:
        return
    u,v = a*.115,y+.5*np.hypot(x,z)
    weave = np.minimum(np.abs(((u+v)/.0125)%1-.5),np.abs(((u-v)/.0125)%1-.5))
    c.stain(np.maximum(weave-.17,.03-np.abs(np.sin(u*61))),"check")


def ball_cap(c):
    """A sun-bleached cotton cap, its bill bent to the brow."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    shell = dome(p,(0,1.6500,-.0280),(.0865,.0920,.1130))
    hem = np.interp(z,(-.140,-.090,.0,.085),(1.6620,1.6580,1.6460,1.6320))
    # The bill drops at its corners and curls across. The crown comes down to it.
    lie = 1.6655-3.6*x*x-.16*np.clip(-z-.128,0,.10)-.9*np.clip(-z-.128,0,.10)**2
    hem = hem-np.maximum(hem-lie,0)*ease((-.050-z)/.040)
    a = np.arctan2(c.x,-z-.0280)
    if not c.plain:
        shell = shell-.0012*noise(p,38,116,2)
        seam = np.abs(((a/(pi/3)+.5)%1)-.5)*(pi/3)*np.hypot(c.x,z+.028)
        shell = shell+.0010*np.exp(-(seam/.0010)**2)-.0007*np.exp(-((seam-.0035)/.0016)**2)
    c.add(np.maximum(shell,hem-y),"cap")
    if not c.plain:
        c.cut(np.maximum(dome(p,(0,1.6500,-.0280),(.0805,.0860,.1065)),hem-.03-y),material="cap")
    c.add(ellipsoid(p,(0,1.7425,-.0280),(.0070,.0036,.0070)),"cap",.001)
    lobe = np.hypot(x/.0765,np.minimum(z+.1170,0)/.0820)-1
    # Rounded along its rim. A sharp one tears when it is thinned.
    thick,r = (.0036,.0028) if c.plain else (.0019,.0012)
    u,v = np.maximum(lobe*.070,z+.0893)+r,np.abs(y-lie)*.88-thick+r
    bill = np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-r
    c.add(bill,"cap",.0015)
    if c.plain:
        return
    for k in range(5):
        c.cut(np.maximum(np.maximum(np.abs(lobe*.075+.0050+.0068*k)-.0005,np.abs(y-lie-.0020)-.0030),z+.118),.0004)
    # Strap and its gap at the back.
    c.cut(np.maximum(np.hypot(x,y-1.6540)-.0230,.02-z),material="knit")
    c.add(np.maximum(np.maximum(np.abs(shell)-.0014,np.abs(y-1.6410)-.0080),np.maximum(x-.034,.02-z)),"cap")


def scarf(c):
    """A square of checked cotton wound twice round the neck, its corner
    tucked in front."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    a = np.arctan2(c.x,-z+.002)
    wool = lambda scale,seed:0 if c.plain else noise(np.stack((a*.10,y,np.hypot(c.x,z)),1)*np.array((.45,1,1)),scale,seed,2)
    for k,(at,r,rx,rz) in enumerate(((1.4660,.0205,.0850,.0840),(1.4950,.0185,.0760,.0755))):
        tilt = at-.0190*np.clip(-z/.08,-.6,1)+.0050*np.sin(a*2+k*2)
        out = (np.hypot(c.x/rx,(z+.0020)/rz)-1)*np.minimum(rx,rz)
        roll = np.hypot(out*1.10,y-tilt)-r-.0030*np.sin(a*3+k)
        c.add(roll*.85-.0044*wool(46,117+k)-.0012*wool(150,119+k),"scarf",.004)
    corner = join(ellipsoid(p,(.004,1.4370,-.0980),(.0720,.0300,.0210)),ellipsoid(p,(.008,1.4000,-.1210),(.0520,.0420,.0145),turned("x",14)),.024)
    corner = join(corner,ellipsoid(p,(.010,1.3640,-.1320),(.0270,.0340,.0105),turned("x",8)),.022)
    swag = 0 if c.plain else .0016*np.sin((y-.9*np.abs(c.x-.008))*2*pi/.030+2.6*noise(p,24,126,2))
    c.add(corner-swag-.0016*wool(60,121),"scarf",.010)
    if c.plain:
        return
    u,v = a*.082,y+.5*np.hypot(c.x,z)
    weave = np.minimum(np.abs(((u+v)/.0125)%1-.5),np.abs(((u-v)/.0125)%1-.5))
    c.stain(np.maximum(weave-.17,.03-np.abs(np.sin(u*61))),"check")


def hood(c):
    """The pullover's hood, fallen back and lying empty on the shoulders: a
    bag of doubled jersey whose hem runs round to the throat."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    rim = path(q,((0,1.4180,-.1090),(.0400,1.4400,-.0960),(.0720,1.4640,-.0600),(.0850,1.4740,-.0080),(.0870,1.4780,.0450),(.0760,1.4820,.0920),(.0440,1.4790,.1290),(0,1.4740,.1420)),(.0100,.0115,.0130,.0145,.0155,.0155,.0150,.0150),.010)
    bag = join(ellipsoid(p,(0,1.4360,.1240),(.1010,.0540,.0350)),ellipsoid(p,(0,1.3880,.1430),(.0800,.0560,.0250)),.034)
    bag = join(bag,ellipsoid(p,(0,1.3480,.1480),(.0480,.0360,.0170)),.030)
    side = path(q,((.0850,1.4500,-.0100),(.0830,1.4450,.0480),(.0680,1.4440,.1000)),(.0120,.0185,.0250),.012)
    d = join(join(bag,side,.026),rim,.016)
    if not c.plain:
        # A few loose swags hang from the sides of the neck to the point.
        swag = np.sin((y-1.05*np.sqrt(x*x+.0009))*2*pi/.052+3.4*noise(p,15,123,2))
        d = d-.0030*swag*ease((z-.040)/.06)*(.6+.8*noise(p,11,128,1))-.0024*noise(p,30,124,2)-.0005*noise(p,95,125,2)
    c.add(d,"jersey")
    c.cut(ellipsoid(p,(0,1.5080,.0840),(.0660,.0400,.0420)),.012)
    if c.plain:
        return
    # The cord comes out of the hem at the throat.
    for s in (-1,1):
        c.add(cable(p,((s*.0300,1.4340,-.1100),(s*.0330,1.4000,-.1300),(s*.0290,1.3500,-.1450)),.0022),"cordage")
        c.add(rod(p,(s*.0290,1.3560,-.1440),(s*.0285,1.3400,-.1455),.0030),"steel")


def cord_collar(c):
    """The work coat's collar, turned down."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    out = (np.hypot(c.x/.0880,(z+.0030)/.0850)-1)*.0860
    front = np.clip((-z-.030)/.055,0,1)
    w = np.stack((out,y),1)
    base,top = np.array((.0010,1.4680)),np.array((.0120,1.4985))
    tip = np.stack((.0330+.0100*front,1.4520-.0440*front**1.5),1)
    if c.plain:
        # One solid wedge: the gap under the fall is too narrow to keep.
        d,within = None,True
        for a,b in ((base,top),(top,tip),(tip,base)):
            e = b-a
            t = np.clip(((w-a)*e).sum(-1)/(e*e).sum(-1),0,1)
            edge = np.linalg.norm(w-a-t[:,None]*e,axis=1)
            d = edge if d is None else np.minimum(d,edge)
            within = within&(((w-a)*np.stack((-e[...,1],e[...,0]),-1)).sum(-1)<0)
        d = np.where(within,-d,d)-.0030
    else:
        def leaf(a,b):
            e = b-a
            t = np.clip(((w-a)*e).sum(-1)/(e*e).sum(-1),0,1)
            return np.linalg.norm(w-a-t[:,None]*e,axis=1)-.0026
        d = join(leaf(top,tip),leaf(base,top),.004)-.0006*np.cos(np.arctan2(c.x,-z)*128)-.0010*noise(p,40,127,2)
    # Open at the throat, wider at the bottom.
    d = np.maximum(d,np.where(z<0,.0140+.42*np.clip(1.500-y,0,.10)-x,-1))
    c.add(d,"cord")


def rebel_rig(c,drums=False):
    """Type 56 chest rig: three long canvas pouches shut with wooden toggles,
    two small ones each side, and straps that cross between the shoulders. A
    gunner's leaves the front free for his bags."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    ring = torso_ring(p,.1880,.1330,2.35)
    soft = 0 if c.plain else .0012*noise(p,40,131,2)+.0006*noise(p,110,132,2)
    t = .0052 if c.plain else .0036
    c.add(np.maximum(np.maximum(np.abs(ring-.0040)-t,np.abs(y-1.1720)-.0980-.012*np.cos(x*16)),np.maximum(z+.012-.10*0,x-.186))-soft,"gear",.003)
    c.add(np.maximum(np.maximum(np.abs(ring-.0040)-t,np.abs(y-1.1550)-.0230),-z-.030)-soft,"gear",.003)
    pockets = [((s*.0980,1.1640,-.1535),turned("y",-s*22),(.0445,.1000,.0205)) for s in (-1,1)]+[((0,1.1640,-.1615),turned("y",0),(.0445,.1000,.0205))]
    small = [((s*a,1.1500,b),turned("y",-s*d),(.0275,.0560,.0190)) for s in (-1,1) for a,b,d in ((.1700,-.0890,56),(.1985,-.0300,82))]
    if drums:
        pockets,small = [],[q for q in small if abs(q[0][0])>.18]
    for k,(at,turn,half) in enumerate(pockets+small):
        big = k<len(pockets)
        v = pouch(c,half,at,turn,"gear",.0075 if big else .005,.012,.0026,133+k,.070 if big else .038,sag=.005 if big else .002)
        if c.plain:
            continue
        low = half[1]-(.070 if big else .038)
        face = np.maximum(v[:,2]+half[2]-.004,np.abs(c.d)-.012)
        for a in ((-.0190,.0190) if big else (0,)):
            c.coat(np.maximum(np.maximum(np.abs(v[:,0]-a)-.0058,np.abs(v[:,1]-low+.006)-.017),face),.0022,"gear")
            c.add(capsule(v,(a-.0125,low-.0110,-half[2]-(.0125 if big else .0085)),(a+.0125,low-.0110,-half[2]-(.0125 if big else .0085)),.0038),"wood")
    # Straps over the shoulders, sewn to the panel and crossed behind.
    line = np.array(((.0900,1.2550,-.1480),(.0905,1.3300,-.1460),(.0935,1.3920,-.1330),(.0975,1.4320,-.1060),(.1000,1.4560,-.0640),(.1005,1.4670,-.0150),(.0980,1.4660,.0300),(.0900,1.4500,.0740),(.0740,1.4180,.1080),(.0440,1.3480,.1370),(.0,1.2700,.1440),(-.0620,1.1640,.1370)))
    way = [(0,0,-1),(0,.3,-1),(0,.7,-1),(0,1,-.7),(0,1,-.2),(0,1,.1),(0,1,.4),(0,.8,.9),(0,.4,1),(0,.1,1),(0,0,1)]
    for s in (-1,1):
        c.add(strap(p*np.array((s,1,1)),line,.0330,.0095 if c.plain else .0050,way,.002)-soft*.6,"gear",.002)
    if c.plain:
        return
    for s in (-1,1):
        c.add(slab(p,(s*.0920,1.3180,-.1510),(.0195,.0130,.0032),.002,turned("x",-6)),"hardware")
        c.cut(np.abs(slab(p,(s*.0920,1.3180,-.1540),(.0130,.0070,.0040),.002,turned("x",-6)))-.0010)
    c.cut(np.maximum(np.abs(np.abs(y-1.1550)-.0190)-.0006,np.abs(ring-.0040-t)-.0010)+np.maximum(0,-z)*9)


def drum_bag(c):
    """A canvas bag for one RPD drum, round below, its flap drawn to a point and
    shut with a wooden toggle."""
    p,x,y,z = c.p,c.x,c.y,c.z
    W,e = .0850,.0170
    out = np.where(y>0,np.abs(x),np.hypot(x,y))
    round_ = np.clip(1-(x*x+(y+.002)**2)/.0052,0,1)
    soft = .0060*round_-(0 if c.plain else .0022*noise(p,26,191,2)+.0007*noise(p,85,192,2))
    def shell(grow):
        u,v = np.maximum(out-W-.0040*(y>0)*np.clip(y/.08,0,1),y-.0800)-grow+e,np.abs(z)-.0360-soft-grow+e
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-e
    c.add(shell(0),"khaki")
    # The flap comes over the top and down the front.
    low = -.0260+.62*np.abs(x)+2.2*x*x
    flap = np.maximum(shell(.0044 if c.plain else .0034),np.maximum(low-y,np.where(y>.0560,-1,z)))
    c.add(flap,"khaki",.001)
    c.add(rod(p,(-.0150,-.0170,-.0480),(.0150,-.0170,-.0480),.0052,edge=.002),"wood",.0008)
    if c.plain:
        return
    near = np.abs(c.d)-.008
    c.coat(np.maximum(np.maximum(np.abs(flap+.0018)-.0032,np.abs(low-y+.0042)-.0040),np.maximum(near,z)),.0014,"belt")
    for s in (-1,1):
        c.coat(np.maximum(np.maximum(np.abs(s*z-.0310)-.0030,W-.0140-out),np.maximum(near,y-.0720)),.0016,"belt")
    c.coat(np.maximum(np.maximum(np.abs(x)-.0090,np.abs(y+.0220)-.0200),np.maximum(near,z)),.0024,"leather")
    c.add(np.hypot(np.hypot(x/1.1,y+.0170)-.0092,z+.0470)-.0018,"cordage")
    c.cut(np.maximum(np.maximum(np.abs(np.abs(x)-.0060)-.0005,np.abs(y+.0220)-.0170),np.maximum(np.abs(c.d)-.0010,z)))
    # Its loop of webbing lies folded on top, sewn down at the sides.
    for s in (-1,1):
        c.coat(np.maximum(np.maximum(np.abs(z)-.0130,np.abs(s*x-.0890)-.0140),np.maximum(np.abs(y-.0350)-.0300,near)),.0026,"web")
        c.add(frame(p,(s*.0935,.0600,0),(.0170,.0120,.0030),.0026,turned("y",90)),"hardware")


def box_bag(c):
    """A canvas cover for the machine gun's steel box: a deep flap bound with
    tape, held by two leather tongues on brass studs, and a loop at each end for
    the strap that is long gone."""
    p,x,y,z = c.p,c.x,c.y,c.z
    half = X,Y,Z = .1290,.0850,.0475
    full = .0045*np.clip(1-(x/X)**2,0,1)*np.clip(1-(y/Y)**2,0,1)
    soft = 0 if c.plain else .0020*noise(p,28,195,2)+.0007*noise(p,88,196,2)
    c.add(slab(p,(0,0,0),half,.0110)-full-soft,"khaki")
    # The flap comes over the top and most of the way down the front.
    low = -.0180+.0300*np.clip((np.abs(x)-.0980)/.0310,0,1)**2
    lid = np.maximum(slab(p,(0,.0010,-.0005),(X+.0022,Y+.0032,Z+.0030),.0100)-full-soft*.6,np.maximum(low-y,np.where(y>Y-.0140,-1,z)))
    c.add(lid,"khaki",.0010)
    if c.plain:
        return
    near = np.maximum(np.abs(c.d)-.008,z+Z*.2)
    c.coat(np.maximum(np.abs(low-y+.0044)-.0044,near),.0013,"belt")
    c.coat(np.maximum(np.maximum(np.abs(np.abs(x)-X+.0042)-.0040,low-y),near),.0013,"belt")
    for s in (-1,1):
        at = s*.0700
        c.add(strap(p,((at,.0300,-Z-.0075),(at,-.0180,-Z-.0085),(at,-.0460,-Z-.0060)),.0190,.0030,(0,0,-1),.0012),"leather")
        c.add(ellipsoid(p,(at,-.0370,-Z-.0085),(.0042,.0042,.0030)),"hardware")
        c.cut(np.maximum(np.abs(np.abs(x-at)-.0070)-.0004,np.maximum(np.abs(y+.0040)-.0400,np.maximum(np.abs(c.d)-.0009,z))))
        c.coat(np.maximum(np.maximum(np.abs(z)-.0125,Y*.1-y),np.maximum(X-.0040-s*x,np.abs(c.d)-.008)),.0026,"web")
        c.add(frame(p,(s*(X+.0050),.0680,0),(.0170,.0120,.0030),.0026,turned("y",90)),"hardware")
    # Seams down the ends and across the foot.
    c.cut(np.maximum(np.abs(np.abs(z)-Z+.0110)-.0005,np.maximum(np.abs(c.d)-.0009,X-.0060-np.abs(x))))


REBEL_PLATE = ((-.120,1.105),(.120,1.105),(.131,1.120),(.131,1.318),(.082,1.418),(-.082,1.418),(-.131,1.318),(-.131,1.120))


def rebel_carrier(c):
    """A cheap black plate carrier: thick, square and sagging at the straps,
    with webbing sewn all across it."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    q = np.stack((x,y,z),1)
    lean = np.clip((y-1.24)/.19,0,1.2)**2
    zf,zb = z-.58*x*x-.020*lean,z+.55*x*x+.014*lean
    outline = polygon(c.x,y,REBEL_PLATE)
    soft = 0 if c.plain else .0015*noise(p,28,141,2)+.0006*noise(p,95,142,2)
    def panel(zz,centre,half):
        u,v = outline+.009,np.abs(zz-centre)-half-.002*np.clip(1-(outline/.09)**2,0,1)*(outline<0)+.009
        return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.009-soft
    c.add(panel(zf,-.1455,.0215),"nylon")
    c.add(panel(zb,.1475,.0200),"nylon")
    ring = torso_ring(p,.1865,.1310)
    for at in (1.1350,1.2050):
        c.add(np.maximum(np.maximum(np.abs(ring-.0070)-.0046,np.abs(y-at)-.0240),.090-x)-soft,"nylon",.004)
    line = np.array(((.092,1.392,-.132),(.098,1.430,-.106),(.103,1.455,-.068),(.106,1.468,-.022),(.106,1.468,.026),(.103,1.453,.076),(.098,1.428,.112),(.092,1.392,.138)))
    way = [(0,.6,-1),(0,.9,-.6),(0,1,-.3),(0,1,0),(0,1,.3),(0,.9,.6),(0,.6,1)]
    c.add(strap(q,line,.050,.0130,way,.005)-soft,"nylon",.006)
    if c.plain:
        return
    c.stain(np.maximum(np.abs(outline+.0040)-.0040,np.minimum(zf+.1580,.1580-zb)),"tape")
    ladder(c,None,c.x,[1.128+.0485*i for i in range(4)],.118,material="tape")
    ladder(c,None,c.x,[1.322],.112,material="tape")
    c.coat(np.maximum(np.maximum(np.maximum(x-.070,np.abs(y-1.3700)-.0215),-z*np.sign(z)*0+z),np.abs(c.d)-.01),.0013,"pile")
    c.coat(np.maximum(np.maximum(np.abs(x-.099)-.0125,1.400-y),np.abs(z)-.122),.0024,"tape")
    for s in (-1,1):
        buckle(c,(s*.0960,1.4100,-.1360),turned("x",-40),1.0,"black")
        buckle(c,(s*.1560,1.1350,-.1080),turned("y",-s*52)@turned("z",90),1.0,"black")
    c.add(strap(p,((-.046,1.402,.160),(-.038,1.428,.166),(.038,1.428,.166),(.046,1.402,.160)),.026,.0052,(0,.3,1),.002),"tape")


def ak_pouch(c):
    """One steel magazine standing in an open nylon pouch, seen broadside: it
    leans the way it curves."""
    p,x,y,z = c.p,c.x,c.y,c.z
    # Down the middle of the magazine, floor plate up.
    bow = lambda y:.0045+.62*np.clip(y+.060,0,.3)**2*2.2
    across = x-bow(y)
    half = .0318
    body = np.maximum(np.maximum(np.abs(across)-half,np.abs(z)-.0128),np.maximum(-.060-y,y-.104-.22*across))
    c.add(body-.0008,"magazine")
    c.add(np.maximum(np.maximum(np.abs(across)-half-.0024,np.abs(z)-.0142),np.abs(y-.1040-.22*across)-.0034),"magazine",.0008)
    if not c.plain:
        for a in (-.0200,-.0068,.0064,.0196):
            c.coat(np.maximum(np.hypot(np.maximum(np.maximum(-.05-y,y-.086),0),across-a)-.0021,np.abs(c.d)-.003),.0011,"magazine",.0008)
    pouch(c,(.0410,.0640,.0205),(0,-.0220,0),None,"nylon",.003,.009,.0012,145)
    if c.plain:
        return
    ladder(c,None,c.x,[-.060,-.018],.038,phase=.019,material="tape")
    c.coat(np.maximum(np.abs(np.abs(c.x)-.0385)-.0026,c.z+.010),.0012,"tape")
    c.coat(np.maximum(np.abs(y-.0390)-.0036,np.abs(c.d)-.004),.0012,"tape")
    c.add(cable(p,((-.030,.024,-.0215),(-.012,.062,-.0165),(.016,.112,-.0080),(.020,.114,.006)),.0021),"black")


def hand_radio(c):
    """A cheap civilian handset clipped in a loop, stub keys and a long whip."""
    p = c.p
    c.add(slab(p,(0,-.004,0),(.0275,.0560,.0160),.005),"radio")
    c.add(rod(p,(-.0150,.050,.001),(-.0150,.074,.001),.0072,.0060),"black",.001)
    c.add(path(p,((-.0150,.070,.001),(-.0160,.150,.004),(-.0200,.222,.014)),(.0044,.0036,.0028),.001),"black")
    c.add(rod(p,(.0130,.050,.0),(.0130,.0660,.0),.0074),"black")
    band_ = np.maximum(slab(p,(0,-.026,0),(.0305,.0110,.0190),.005),-.0)
    c.add(band_,"nylon")
    if c.plain:
        return
    c.cut(slab(p,(0,.0340,-.0165),(.0190,.0100,.0016),.001))
    c.stain(slab(p,(0,.0340,-.0165),(.0190,.0100,.0030),.001),"glass")
    for a in (-.0150,-.0050,.0050,.0150):
        for b in (.0130,.0040,-.0050):
            c.add(slab(p,(a,b,-.0162),(.0036,.0028,.0014),.001),"black")
    c.add(slab(p,(-.0290,.0160,0),(.0016,.0140,.0070),.001),"black")


def lemons(c):
    """Two F-1 grenades nose up in an open canvas pouch."""
    p = c.p
    for s in (-1,1):
        q = p-np.array((s*.0330,0,0))
        x,y,z = q.T
        body = ellipsoid(q,(0,.0120,0),(.0275,.0385,.0275))
        if not c.plain:
            a = np.arctan2(x,z)
            cutx = np.abs(((a*8/2/pi)+.5)%1-.5)*2*pi/8*.0260
            cuty = np.abs(((y-.0120)/.0128+.5)%1-.5)*.0128
            body = np.maximum(body,-np.maximum(np.minimum(cutx,cuty)-.0011,-body-.0030))
        c.add(body,"lemon")
        c.add(rod(q,(0,.0480,0),(0,.0660,0),.0092,.0078),"steel",.001)
        c.add(rod(q,(0,.0650,0),(0,.0800,0),.0062),"steel",.001)
        lever = path(q*np.array((.42,1,1)),((0,.0770,-.0040),(0,.0740,-.0170),(0,.0420,-.0290),(0,.0080,-.0320)),[.0020 if c.plain else .0012]*4,.001)
        c.add(lever,"steel")
        if not c.plain:
            c.add(np.hypot(np.hypot(x-.0125,y-.0760)-.0098,z-.004)-.0010,"steel")
    pouch(c,(.0670,.0400,.0330),(0,-.0230,0),None,"gear",.004,.014,.0020,147)
    if c.plain:
        return
    c.coat(np.maximum(np.abs(c.y-.0110)-.0042,np.abs(c.d)-.004),.0013,"web")
    c.cut(np.maximum(np.abs(c.x)-.0008,np.maximum(c.y-.010,c.z+.01)),.001)
    c.add(strap(p,((0,.016,-.0370),(0,-.020,-.0400),(0,-.060,-.0330)),.0250,.0024,(0,0,-1)),"web")


def canteen(c):
    """A flat aluminium flask in a canvas cover that buttons over its neck."""
    p = c.p
    q = p*np.array((1,1,1.55))
    body = join(ellipsoid(q,(0,-.030,0),(.0660,.0700,.0560)),ellipsoid(q,(0,.026,0),(.0560,.0540,.0490)),.030)
    c.add(body*.75-(0 if c.plain else .0022*noise(p,40,151,2)),"canvas_cover")
    c.add(rod(p,(0,.066,0),(0,.092,0),.0150,.0135),"steel",.004)
    c.add(rod(p,(0,.088,0),(0,.104,0),.0165,edge=.002),"black")
    if c.plain:
        return
    c.coat(np.maximum(np.abs(c.x)-.0110,np.abs(c.d)-.01),.0024,"web")
    c.cut(np.maximum(np.maximum(np.abs(np.abs(c.x)-.0560)-.0007,np.abs(c.d)-.0014),c.y-.05))
    c.coat(np.maximum(np.maximum(np.abs(c.y-.0300-.35*c.x*c.x*20)-.0060,np.abs(c.d)-.01),np.abs(c.x)-.06),.0018,"canvas_cover")
    c.add(rod(p,(.0190,.0240,-.0420),(.0190,.0240,-.0350),.0052,edge=.001),"hardware")


def work_pad(c):
    """A tiler's knee pad: ribbed black rubber on two elastic straps."""
    x,y,z = np.abs(c.x),c.y,c.z
    knee_straps(c,(.056,-.060),.0130,"tape")
    cap = np.hypot(np.maximum(x-.030,0),np.maximum(np.abs(y+.006)-.045,0))-.028
    shell = np.maximum(ellipsoid(c.p,(0,-.006,-.050),(.068,.098,.0555)),cap)
    c.add(shell,"rubber",.003)
    if c.plain:
        return
    for k in range(8):
        c.cut(np.maximum(np.maximum(np.abs(y+.006-(k-3.5)*.0125)-.0018,cap+.010),np.abs(shell)-.0030))
    c.coat(np.maximum(np.abs(cap+.0035)-.0030,z+.03),.0016,"rubber")


def trail_pack(c):
    """A walker's rucksack in dark slate: tall and rounded, a floating lid, a
    stretch pocket down the back and straps drawn in at the sides."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    pouch(c,(.1420,.2000,.0680),(0,1.2500,.2480),None,"pack",.018,.054,.0046,161,sag=.010)
    lid = slab(p,(0,1.4660,.2520),(.1300,.0350,.0800),.031,turned("x",-7))-.012*np.clip(1-(c.x/.14)**2,0,1)*np.clip(1-((c.z-.252)/.085)**2,0,1)
    c.add(lid-(0 if c.plain else .0026*noise(p,32,162,2)),"pack",.003)
    pouch(c,(.0960,.1180,.0240),(0,1.1950,.3270),turned("y",180),"mesh",.013,.026,.0036,163,sag=.008)
    if c.plain:
        for s in (-1,1):
            c.add(slab(p,(s*.1500,1.1500,.2450),(.0160,.0800,.0420),.014),"mesh",.012)
        return
    for s in (-1,1):
        pouch(c,(.0200,.0780,.0440),(s*.1470,1.1480,.2450),None,"mesh",.006,.014,.0030,164)
    mesh_ = np.minimum(np.abs(((c.x+c.y)/.0072)%1-.5),np.abs(((c.x-c.y)/.0072)%1-.5))
    c.stain(np.maximum(np.maximum(np.abs(c.x)-.088,np.abs(c.y-1.185)-.095),np.maximum(.335-c.z,.10-mesh_)),"trim")
    c.coat(np.maximum(np.maximum(np.abs(c.y-1.3080)-.0050,np.abs(c.x)-.098),np.maximum(.325-c.z,np.abs(c.d)-.01)),.0022,"trim")
    # Straps drawn in round the sides, and two from the lid.
    for y0,y1 in ((1.3650,1.3500),(1.2560,1.2400)):
        run = np.abs(c.y-y0-(y1-y0)*np.clip((c.z-.19)/.12,0,1))
        c.coat(np.maximum(run-.0095,.106-q[:,0]),.0026,"tape",.0006)
        c.add(slab(q,(.1420,(y0+y1)/2,.2820),(.0042,.0135,.0125),.002,turned("y",22)),"black")
    for s in (-1,1):
        x = np.abs(c.x-s*.066)-.0095
        c.coat(np.maximum(np.maximum(x,np.abs(c.y-1.4050)-.0960),.285-c.z),.0026,"tape",.0006)
        buckle(c,(s*.066,1.3700,.3290),None,.86,"black")
    c.add(np.maximum(np.maximum(np.abs(c.y-1.4540)-.0036,np.abs(c.d)-.0020),.20-c.z),"trim")
    c.add(strap(p,((-.034,1.4980,.196),(-.026,1.5140,.198),(.026,1.5140,.198),(.034,1.4980,.196)),.018,.0060,(0,0,-1),.002),"tape")
    # A pale cord laced over the back.
    v,lace = p[:,:2],None
    for a,b in (((.050,1.318),(-.046,1.372)),((-.050,1.318),(.046,1.372)),((-.046,1.372),(.046,1.372))):
        a,e = np.array(a),np.array(b)-np.array(a)
        t = np.clip(((v-a)@e)/(e@e),0,1)
        gap = np.linalg.norm(v-a-t[:,None]*e,axis=1)
        lace = gap if lace is None else np.minimum(lace,gap)
    c.coat(np.maximum(lace-.0021,.285-c.z),.0032,"cordage",.0006)


def canvas_rucksack(c):
    """An old khaki canvas rucksack: slack, its mouth gathered under a flap
    that two leather straps pull down over a pair of bellows pockets."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    pouch(c,(.1500,.1780,.0740),(0,1.2280,.2540),None,"khaki",.022,.058,.0046,171,sag=.020)
    lid = slab(p,(0,1.4020,.2660),(.1460,.0300,.0900),.028,turned("x",9))-.010*np.clip(1-(c.x/.15)**2,0,1)
    drop = slab(p,(0,1.3500,.3490),(.1380,.0540,.0100),.009,turned("x",9))
    wrinkle = 0 if c.plain else .0034*noise(p,20,172,2)+.0008*noise(p,75,173,2)
    c.add(join(lid,drop,.022)-wrinkle,"khaki",.003)
    for s in (-1,1):
        pouch(c,(.0610,.0700,.0270),(s*.0720,1.1500,.3420),turned("y",180),"khaki",.010,.022,.0026,174+s,.046,sag=.006)
    if c.plain:
        return
    for s in (-1,1):
        x = np.abs(c.x-s*.072)-.0105
        c.coat(np.maximum(np.maximum(x,np.abs(c.y-1.3000)-.0850),.300-c.z),.0036,"leather",.0006)
        c.add(frame(p,(s*.072,1.2640,.3480),(.0155,.0120,.0030)),"hardware")
        # Each pocket shuts with a strap of its own.
        x = np.abs(c.x-s*.072)-.0085
        c.coat(np.maximum(np.maximum(x,np.abs(c.y-1.1680)-.0360),.352-c.z),.0030,"leather",.0006)
        c.add(frame(p,(s*.072,1.1560,.3850),(.0125,.0100,.0032)),"hardware")
    c.cut(np.maximum(np.maximum(np.abs(q[:,0]-.1360)-.0008,np.abs(c.d)-.0014),1.39-c.y),.0006)
    c.coat(np.maximum(np.maximum(np.abs(c.y-1.0850)-.0110,np.abs(c.d)-.006),q[:,0]-.155),.0022,"leather")
    c.coat(np.maximum(np.maximum(np.abs(c.z-.2020)-.0110,q[:,0]-.040),1.40-c.y),.0042,"leather")


def hiking_pack(c):
    """The medic's own rucksack from some mountain holiday: a tall pear-shaped
    bag, a lid with a pocket, a daisy chain and laced cord, and a foam mat rolled
    under it. Its left is kept clear for a stretcher."""
    p = c.p
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    wide = .0170*np.clip((1.30-c.y)/.22,0,1)
    body = slab(np.stack((np.maximum(q[:,0]-wide,0),c.y,c.z),1),(0,1.2450,.2360),(.1390,.1950,.0800),.052)
    full = .016*np.clip(1-(c.x/.15)**2,0,1)*np.clip(1-((c.y-1.215)/.19)**2,0,1)
    c.add(body-full*(c.z>.24)-(0 if c.plain else .0044*noise(p,19,201,2)+.0010*noise(p,70,202,2)),"hike",0)
    lid = slab(p,(0,1.4560,.2420),(.1360,.0370,.0880),.032,turned("x",-6))-.010*np.clip(1-(c.x/.14)**2,0,1)*np.clip(1-((c.z-.24)/.09)**2,0,1)
    c.add(lid-(0 if c.plain else .0030*noise(p,28,203,2)),"panel",.003)
    for s in (-1,1):
        pouch(c,(.0260,.0920,.0520),(s*.1640,1.1420,.2320),turned("y",5*s),"panel",.008,.020,.0034,204+s,sag=.004)
    pouch(c,(.0660,.1080,.0220),(.0470,1.1800,.3310),turned("y",180),"panel",.011,.026,.0032,207,sag=.006)
    mat = np.hypot(c.y-1.0060,c.z-.2560)
    c.add(np.maximum(mat-.0530,q[:,0]-.1950),"mat",.002)
    if c.plain:
        return
    # The mat's rolled ends, and the two straps that hold it.
    turn = np.arctan2(c.y-1.0060,c.z-.2560)
    c.cut(np.maximum(np.maximum(np.abs(((mat/.0098+turn/2/pi)%1)-.5)*.0098-.0010,.1920-q[:,0]),mat-.0500),material="black")
    c.cut(np.maximum(np.maximum(np.abs(turn-.5)*.053-.0010,np.abs(mat-.0530)-.0020),q[:,0]-.1950))
    for s in (-1,1):
        c.add(np.maximum(np.maximum(np.abs(mat-.0542)-.0016,np.abs(c.x-s*.1050)-.0100),-1),"tape")
        buckle(c,(s*.1050,.9980,.3100),turned("x",8),.86,"black")
    # Zips and piping.
    c.add(np.maximum(np.maximum(np.abs(c.y-1.4520+.10*(c.z-.24))-.0034,np.abs(c.d)-.0022),np.maximum(.2500-c.z,q[:,0]-.120)),"trim")
    c.add(np.maximum(np.maximum(np.abs(c.z-.3260)-.0030,np.abs(c.d)-.0020),np.maximum(np.abs(c.x-.0470)-.0700,np.abs(c.y-1.2450)-.0480)),"trim")
    c.coat(np.maximum(np.maximum(np.abs(q[:,0]-.1220-.4*wide)-.0022,.2700-c.z),np.maximum(np.abs(c.d)-.008,np.abs(c.y-1.2450)-.17)),.0016,"piping")
    back = np.maximum(.2700-c.z,np.abs(c.d)-.010)
    # Straps that draw it in at the sides, and two from the lid.
    for y0,y1 in ((1.3480,1.3360),(1.2640,1.2520)):
        run = np.abs(c.y-y0-(y1-y0)*np.clip((c.z-.19)/.12,0,1))
        c.coat(np.maximum(run-.0090,.118-q[:,0]),.0026,"tape",.0006)
        c.add(slab(q,(.1470,(y0+y1)/2,.2800),(.0042,.0130,.0120),.002,turned("y",22)),"black")
    for s in (-1,1):
        c.coat(np.maximum(np.maximum(np.abs(c.x-s*.0760)-.0095,np.abs(c.y-1.3950)-.0900),back),.0026,"tape",.0006)
        buckle(c,(s*.0760,1.3650,.3230),None,.86,"black")
    # A pale cord laced over the pocket.
    v,lace = p[:,:2],None
    for a,b in (((.012,1.100),(.082,1.160)),((.012,1.160),(.082,1.100)),((.012,1.220),(.082,1.160)),((.012,1.160),(.082,1.220)),((.012,1.220),(.082,1.220))):
        a,e = np.array(a),np.array(b)-np.array(a)
        t = np.clip(((v-a)@e)/(e@e),0,1)
        gap = np.linalg.norm(v-a-t[:,None]*e,axis=1)
        lace = gap if lace is None else np.minimum(lace,gap)
    c.coat(np.maximum(lace-.0021,np.maximum(.3400-c.z,np.abs(c.d)-.010)),.0032,"cordage",.0006)
    c.add(strap(p,((-.034,1.4860,.172),(-.026,1.5000,.170),(.026,1.5000,.170),(.034,1.4860,.172)),.018,.0060,(0,0,-1),.002),"tape")


def rag(x,z,w,d):
    """The volunteer medic's sign: a strip torn from a sheet, wound twice round
    the left sleeve and knotted outside, its ends hanging."""
    def sculpt(c):
        q = c.p-np.array((x,BAND,z))
        around = np.arctan2(q[:,2],-q[:,0])
        y = q[:,1]
        turn = .0070*np.sin(around+.4)
        slack = 0 if c.plain else .0015*np.sin((y-.35*q[:,2])*300+2.2*np.sin(around*2)+3*noise(q*np.array((1,.4,1)),24,211,2))+.0012*noise(q,60,212,2)
        ring = torso_ring(q,w,d)-.0034-slack-.0030*np.exp(-(around/.35)**2)
        pinch = .0350-.0120*np.exp(-(around/.42)**2)+.0030*np.sin(around*3+1)
        c.add(np.maximum(ring,np.abs(y-turn)-pinch),"rag")
        # The knot, and two torn ends below it.
        out = -w-.0085
        knot = join(ellipsoid(q,(out,.0050,-.0010),(.0100,.0125,.0150)),ellipsoid(q,(out-.0030,-.0040,.0060),(.0085,.0085,.0105)),.007)
        c.add(knot-slack*.8,"rag",.004)
        for k,end in enumerate((((out,.0010,.0030),(out-.0040,-.0230,.0110),(out-.0015,-.0480,.0200),(out-.0030,-.0760,.0240),(out,-.0880,.0300)),
                                ((out,.0010,-.0060),(out-.0050,-.0200,-.0150),(out-.0010,-.0420,-.0230),(out-.0030,-.0600,-.0230)))):
            wave = .0022*np.sin(y*95+k*2)
            tail = strap(q-np.stack((wave,wave*0,wave*.8),1),end,.0230,.0068 if c.plain else .0042,((-1,.1,.15-.3*k),(-1,0,.2-.3*k),(-1,0,-.1),(-1,0,.2)),.0014)
            # Torn, not cut: threads of uneven length along the bottom edge.
            torn = end[-1][1]+.0050+(0 if c.plain else .0030*np.sin(q[:,2]*900+k)+.0020*np.sin(q[:,2]*2100))
            c.add(np.maximum(tail,torn-y),"rag",.002)
        if c.plain:
            return
        c.cut(np.maximum(np.abs(np.abs(y-turn-.0020)-.0006)-.0004,np.maximum(np.abs(c.d)-.0010,np.exp(-(around/.42)**2)-.5)))
    return sculpt


# How many dyes an army's clothes come in, where it is more than one. The first
# is its sheet. Each other one is a second colour sheet over the same relief: the
# same garments out of other shops, and the game gives neighbours different ones.
DYES = {"rebels":3}

FREE_LOOKS = lambda dye=0:{
    # The flat samples: denim, the captured jacket, knitted wool, canvas.
    "cloth":Look(("48535f","39393c","5c5d5d")[dye],.94,grain=.14,dust=.14), "sleeve":Look((prints("woodland"),"4b4b35","7b6e55")[dye],.93,dust=.10), "cover":Look(("2f2e2c","4d4b39","5a4635")[dye],.98,grain=.16,dust=.05),
    "gear":Look("6f6a47",.94,grain=.14,dust=.14), "pack":Look(("39434c","5f5e5d","2d2d2f")[dye],.82,grain=.08,dust=.10), "web":Look(("645d43","4f4235","474635")[dye],.92,grain=.12,dust=.10),
    "roll":Look(("594835","353d49","6f5d45")[dye],.95,grain=.12,dust=.12), "knit":Look(("2f2e2c","4d4b39","5a4635")[dye],.98,grain=.16,wear=.15,dust=.05),
    "jersey":Look(("4b5761","6a6a69","313133")[dye],.96,grain=.14,dust=.07),
    "cord":Look("41301f",.97,grain=.14,dust=.08), "cap":Look(("77694e","35373b","4f5239")[dye],.95,grain=.12,wear=.45,dust=.12), "scarf":Look(("8c8063","a59f91","5f5c44")[dye],.96,grain=.12,dust=.08), "check":Look(("35302a","2c2b2c","28281f")[dye],.96,grain=.10,dust=.06),
    "helm":Look(("4a5039","6e6348","3a3e3b")[dye],.56,wear=.75,dust=.14,kind=1), "nylon":Look("26272a",.80,grain=.10,dust=.13), "tape":Look("1f2022",.84,grain=.10,dust=.10), "pile":Look("2b2c2f",.98,grain=.16,wear=.1),
    "lemon":Look("434a34",.52,wear=.6,dust=.08,kind=1), "canvas_cover":Look("6a6548",.94,grain=.14,dust=.14), "khaki":Look("7a7050",.95,grain=.07,dust=.12), "belt":Look("5f5a41",.92,grain=.12,dust=.12), "mesh":Look("2e373f",.86,grain=.10,dust=.12), "cordage":Look("a39470",.9,dust=.10),
    "ticking":Look(("6e5042","5f5a4e","7a6348")[dye],.97,grain=.22,wear=.2,dust=.12), "stripe":Look(("ab9f86","a89f88","4c4034")[dye],.97,grain=.24,wear=.3,dust=.12), "mend":Look(("4a5866","7d5239","48535f")[dye],.95,grain=.16,wear=.3,dust=.10),
    "trim":Look("23282d",.86), "strap":Look("4a3826",.70,wear=.5,dust=.08), "leather":Look("553b26",.58,wear=.6,dust=.12,kind=1), "polymer":Look("232425",.52,dust=.08),
    "hardware":Look("6c6d6a",.42,.7,.5,.08,.04,"a3a29d"), "black":Look("1c1c1d",.46,dust=.07), "rubber":Look("202020",.78,dust=.16), "pads":Look("2c2a26",.95,dust=.05),
    "radio":Look("1e1f20",.50,dust=.08), "glass":Look("0c0f11",.12,dust=.02), "magazine":Look("3b4147",.40,.45,.70,.08,.03,"8f9091"),
    "suede":Look(("46372a","2d2a28","75614a")[dye],.74,grain=.10,wear=.55,dust=.20,kind=.5), "canvas":Look(("3c3024","272524","5f4f3c")[dye],.80,grain=.10,wear=.4,dust=.14), "sole":Look("2a2723",.85,dust=.34), "lace":Look("8a7448",.9),
    "glove":Look("5e5647",.80,grain=.12,wear=.5,dust=.12), "palm":Look("47403a",.72,grain=.10,wear=.4,dust=.16),
    "hair":Look("241b14",.7,wear=0,dust=0,kind=0), "skin":Look("b08a6e",.5,wear=0,dust=0,kind=0), "eye":Look("cfc4b8",.1,wear=0,dust=0,kind=0),
    # Their medic: a sun-faded hiking pack, a torn sheet, a blanket on two poles.
    "hike":Look("4f5961",.88,grain=.08,wear=.4,dust=.12), "panel":Look("31363b",.86,grain=.08,dust=.12), "piping":Look("878a86",.80,dust=.10), "mat":Look("5a5d52",.93,grain=.10,dust=.10),
    "rag":Look("c3bcaa",.95,grain=.08,dust=.14), "litter":Look("6f6a60",.96,grain=.16,dust=.12), "pole":Look("77603f",.78,grain=.25,wear=.4,dust=.10), "grip":Look("5d472d",.70,grain=.20,wear=.5,dust=.08),
}


# Plain wrap under steel, https://www.rudaw.net/english/middleeast/syria/120120192
# Woven check over the nose, https://www.cfr.org/articles/syria-and-question-intervention
FREE_MEN = {
    "Head":dict(style="hood",cloth="282727",skin="a9805f",hair="1f1611",iris="38271a",nose=1.10,cheeks=1.03),
    "Head B":dict(style="gaiter",cloth="414141",skin="bd9478",hair="69492e",iris="4b5a55",nose=.97,cheeks=1.02),
    "Head C":dict(style="gaiter",cloth="534e41",skin="7f5640",hair="120e0b",iris="2b1b12",nose=1.14,jaw=.98),
    "Head D":dict(style="scarf",cloth="88785d",skin="b48a6d",hair="6a6660",iris="4c5a62",locks=1.,nose=1.06,cheeks=.96,jaw=1.02),
}


def rebels(dye=0):
    """Volunteers. Nobody was issued anything: a captured camouflage jacket, a
    canvas work coat or a hooded pullover, over jeans or old cargo trousers.
    Each of these comes in three dyes, and so does what they have on their heads."""
    shell = (("woodland",),"4b4b35","7b6e55")[dye]
    duck = ("594835","353d49","6f5d45")[dye]
    fleece = ("4b5761","6a6a69","313133")[dye]
    # The wrap of the grey-haired one is the end of his scarf.
    men = {**FREE_MEN,"Head D":{**FREE_MEN["Head D"],"cloth":("88785d","a19b8d","5e5b45")[dye]}}
    field = dict(seed=5,density=.80,rings=.86,sleeve=shell,coat=shell,pile=("55573c","3d3e2b","655b47")[dye],sleeves=field_sleeve,coats=field_coat,cut=dict(
        coat=((.806,0,.014,.210,.158,2.3),(.88,0,.013,.204,.149,2.3),(.965,0,.007,.190,.134,2.3),(1.04,0,.002,.180,.129,2.3),
              (1.09,0,.001,.176,.127,2.3),(1.15,0,.001,.181,.130,2.3),(1.24,0,.001,.190,.136,2.3),(1.33,0,.001,.189,.132,2.3),
              (1.385,0,.002,.183,.117,2.2),(1.415,0,.003,.173,.105,2.1),(1.438,0,.004,.151,.094,2),(1.455,0,.003,.121,.086,2),
              (1.470,0,.001,.096,.081,2),(1.486,0,-.002,.083,.078,2),(1.512,0,-.004,.081,.079,2)),
        length=(1.07,1.16,1.1),girth=(1.08,1.11,1)))
    canvas = dict(seed=17,density=.80,rings=.86,crease=.38,sleeve=duck,coat=duck,worn=(WORN_CANVAS,("6f7680","666d77"),("a08c6d","948062"))[dye],sleeves=work_sleeve,coats=work_coat,cut=dict(
        coat=((.815,0,.012,.212,.158,2.4),(.88,0,.011,.207,.150,2.4),(.965,0,.006,.193,.136,2.4),(1.04,0,.002,.185,.132,2.4),
              (1.09,0,.001,.183,.131,2.4),(1.15,0,.001,.187,.133,2.4),(1.24,0,.001,.192,.137,2.4),(1.33,0,.001,.190,.133,2.4),
              (1.385,0,.002,.184,.118,2.3),(1.415,0,.003,.174,.106,2.1),(1.438,0,.004,.152,.095,2),(1.455,0,.003,.122,.087,2),
              (1.470,0,.001,.098,.083,2),(1.484,0,-.002,.087,.081,2),(1.500,0,-.004,.085,.081,2)),
        sleeve=((.838,.223,0,.043,.046),(.856,.223,0,.045,.048),(.885,.223,0,.053,.056),(.93,.223,0,.055,.058),(1.0,.223,.002,.056,.060),
                (1.107,.222,.004,.056,.062),(1.237,.219,0,.057,.065),(1.336,.209,0,.059,.072),(1.388,.199,0,.062,.078),(1.422,.192,0,.071,.082),(1.439,.187,0,.079,.079)),
        length=(1.03,1.07,1.1),girth=(1.05,1.06,1),bend=(26,28,12)))
    pullover = dict(seed=23,density=.80,rings=.86,crease=.45,sleeve=fleece,coat=fleece,sleeves=hooded_sleeve,coats=hooded_coat,cut=dict(
        coat=((.858,0,.010,.184,.134,2.3),(.885,0,.010,.189,.140,2.3),(.93,0,.008,.195,.143,2.3),(.985,0,.005,.188,.132,2.3),
              (1.05,0,.002,.178,.128,2.3),(1.09,0,.001,.175,.126,2.3),(1.15,0,.001,.180,.129,2.3),(1.24,0,.001,.189,.135,2.3),
              (1.33,0,.001,.188,.131,2.3),(1.385,0,.002,.182,.116,2.2),(1.415,0,.003,.172,.104,2.1),(1.438,0,.004,.150,.092,2),
              (1.454,0,.003,.118,.082,2),(1.466,0,.001,.091,.076,2),(1.480,0,-.002,.076,.071,2)),
        sleeve=((.838,.223,0,.039,.042),(.868,.223,0,.041,.044),(.892,.223,0,.055,.059),(.93,.223,0,.057,.061),(1.0,.223,.002,.055,.059),
                (1.107,.222,.004,.054,.061),(1.237,.219,0,.056,.065),(1.336,.209,0,.058,.071),(1.388,.199,0,.061,.077),(1.422,.192,0,.071,.082),(1.439,.187,0,.079,.079)),
        length=(1.09,1.17,1.1),girth=(1.09,1.12,1),bend=(7,9,12)))
    denim = dict(seed=29,density=.80,rings=.90,leg=("414b59","333336","58595a")[dye],worn=(WORN_DENIM,("636366","6c6c6f","78787b"),("7f8080","888989","8e8f8f"))[dye],trousers=jeans,cut=dict(
        leg=((.128,.098,-.004,.066,.086),(.150,.098,.000,.068,.086),(.200,.098,.006,.071,.086),(.262,.098,.008,.073,.088),(.38,.098,.012,.075,.089),
             (.52,.098,0,.077,.091),(.7,.098,.003,.088,.100),(.83,.098,.004,.096,.110),(.92,.092,.002,.086,.108),(.985,.086,.0,.074,.098)),
        length=(1,1,1.045),girth=(1,1,1.03),bend=(12,14,20),loose=True))
    cargo = dict(seed=33,density=.80,rings=.90,leg=("645d43","4f4235","474635")[dye],cut=dict(length=(1,1,1.16),girth=(1,1,1.06)))
    pieces = (suit("FT",field,"",("sleeve","coat"))+suit("FT",canvas," B",("sleeve","coat"))+suit("FT",pullover," C",("sleeve","coat"))
              +suit("FT",denim,"",("leg",))+suit("FT",cargo," B",("leg",)))
    box = lambda x,y0,y1,z0,z1:((-x,y0,z0),(x,y1,z1))
    pieces += helmet_fittings("FT")
    pieces += heads("FT",men,((0,1.676,-.130),(0,1,.155)))
    pieces += [
        Piece("FT Boot",boots,(-.075,-.004,-.205),(.075,.242,.095),.0014,1150,190,1.1,.006),
        Piece("FT Glove",work_gloves,(-.075,.705,-.080),(.060,.905,.060),.0008,2200,240,1.4,.0030,unbend=open_hand,version=2),
        Piece("FT Watch cap",watch_cap,*box(.105,1.590,1.765,-.150,.100),.0012,760,130,1.3,.005),
        Piece("FT Steel helmet",steel_helmet,*box(.140,1.605,1.785,-.180,.128),.0013,1300,240,1.3,.006),
        Piece("FT Helmet cover",ticking_cover,*box(.150,1.595,1.795,-.190,.140),.0013,1700,300,1.3,.007),
        Piece("FT Helmet shawl",head_shawl,(-.165,1.565,-.195),(.155,1.735,.145),.0014,1300,230,1.2,.008),
        Piece("FT Chin strap",ru_chin_strap,*box(.105,1.483,1.67,-.142,.06),.0010,380,80,1.2,.0035,version=2),
        Piece("FT Ball cap",ball_cap,*box(.105,1.600,1.760,-.225,.095),.0012,860,150,1.3,.005),
        Piece("FT Scarf",scarf,*box(.125,1.330,1.535,-.155,.120),.0014,900,140,1.2,.007),
        Piece("FT Hood",hood,*box(.130,1.310,1.530,-.160,.190),.0016,900,150,1.1,.008),
        Piece("FT Collar",cord_collar,*box(.150,1.3812,1.515,-.150,.145),.0012,620,110,1.2,.005),
        Piece("FT Rig",rebel_rig,*box(.240,1.050,1.490,-.215,.170),.0016,2600,420,1.1,.011,version=2),
        Piece("FT Gunner rig",lambda c:rebel_rig(c,True),*box(.240,1.050,1.490,-.215,.170),.0016,1300,230,.9,.011),
        Piece("FT Drum bag",drum_bag,(-.105,-.092,-.060),(.105,.092,.050),.0013,420,70,1.1,.010),
        Piece("FT Box bag",box_bag,(-.145,-.100,-.070),(.145,.100,.060),.0014,440,66,1.,.012),
        Piece("FT Carrier",rebel_carrier,*box(.225,1.085,1.510,-.215,.210),.0017,2000,360,1.,.012),
        Piece("FT AK pouch",ak_pouch,(-.050,-.095,-.034),(.075,.122,.032),.0011,300,48,1.,.006),
        Piece("FT Radio",hand_radio,(-.036,-.070,-.026),(.036,.235,.028),.0010,260,44,1.,.005),
        Piece("FT Belt",web_belt,*box(.215,.950,1.020,-.165,.160),.0014,440,90,1.,.006),
        Piece("FT Grenades",lemons,(-.075,-.075,-.050),(.075,.092,.048),.0010,520,70,1.1,.005),
        Piece("FT Canteen",canteen,(-.080,-.112,-.058),(.080,.112,.058),.0014,280,48,1.,.007),
        Piece("FT Knee pad",work_pad,(-.096,-.112,-.122),(.096,.104,.050),.0011,360,56,1.,.006,crop=((0,0,.010),(0,0,1))),
        Piece("FT Pack",trail_pack,*box(.200,1.030,1.535,.150,.385),.0020,1700,260,.85,.012),
        Piece("FT Rucksack",canvas_rucksack,*box(.205,1.020,1.470,.150,.415),.0020,1500,240,.85,.013),
        Piece("FT Small pack",small_pack("khaki",True),*box(.200,1.030,1.412,.140,.312),.0018,960,160,.9,.010),
        Piece("FT Hiking pack",hiking_pack,*box(.215,.940,1.520,.135,.380),.0021,2000,320,.85,.014),
        Piece("FT Armband",rag(-.2128,-.0047,.0655,.0690),(-.305,1.170,-.090),(-.130,1.312,.080),.0009,420,80,1.2,.008),
    ]+medic_kit("FT")+[hood_piece("FT",OVER_CAP,net="5a4c33",jute="958056",husk="7d6843",bark="57462e",cover="6b5a3c")]+common("FT",shovel)+[water("FT")]+arms.rebels()+marksmen.pieces("rebels")+launchers.pieces("rebels")+missiles.pieces("rebels")+gunteams.pieces("rebels")+controllers.rebels()
    return pieces,{**arms.WEAPON_LOOKS,**arms.REBEL_LOOKS,**COMMON_LOOKS(),**FREE_LOOKS(dye)}


# ------------------------------------------------------------ who wears what

WEAPONS = {**arms.WEAPONS,**gunteams.WEAPONS,**marksmen.WEAPONS,**launchers.WEAPONS}

# Every role is his army's one soldier. What he holds and carries says which:
# a rifle, unless he is named here.
HOLDS = {"Guard":"Gun","GuardHeavy":"Heavy gun","GuardLight":"Light gun","AntiArmor":"Launcher","AirDefense":"Missile","Sniper":"Marksman rifle","Drone":"Controller"}


LONGER = 1.22       # A pouch for forty rounds beside one for thirty.
MAT_END = .1510     # How far the middle of each end piece of the marksman's mat is from his spine.


class Wear:
    """What the men of every army share. The gun team's gunner is the squad's,
    but for the gun he fires and the pouches its belts come from."""
    def __init__(self,d,role):
        self.d,self.role = d,role.removesuffix("Heavy").removesuffix("Light")
        self.heavy,self.light,self.held = role.endswith("Heavy"),role.endswith("Light"),HOLDS.get(role,"Rifle")

    def low_pack(self,z=0):
        """The marksman's bag and the mat he shoots from, rolled inside his
        poncho. A mat is 67 cm wide: its ends stand out on both sides of him,
        which is how he is told from a rifleman when both lie down."""
        self.d.hang("Chest","Small pack",(0,0,z))
        self.d.hang("Chest","Bedroll",(0,1.0160,.2200+z),scale=1.06)
        for s in (-1,1):
            self.d.hang("Chest","Bedroll",(s*MAT_END,1.0160,.2200+z),scale=.92)


class RUWear(Wear):
    """6B45 armour with 6Sh117 pouches over field uniform: four magazine
    pouches abreast, the handset high on the left and a canvas haversack. The
    gunner has long ones for his forty-five round magazines, or steel boxes of
    belt across the belly and on the hip. The medic trades two for dressings and
    carries a bigger bag with a stretcher."""
    def pouch(self,x):
        if self.heavy:
            return (x,1.1420,-.2105),turned("y",0)
        return (x,1.1580 if self.role=="Guard" else 1.1500,-.1960+.72*x*x),turned("y",-x*82)

    def head(self):
        self.d.skull("Head",(0,3,7,10))
        self.d.skull("Head B",(1,2,5,6,9,11))
        self.d.skull("Head C",(4,8))

    def helmet(self):
        self.d.hang("Head","Helmet")
        self.d.hang("Head","Chin strap",snug=True)
        if self.role=="Sniper":
            self.d.hood((2,5,9,10,11))
            return
        self.d.face("Goggles",(1,3,5,8,11))
        self.d.face("Helmet scrim",(0,6,7,10))
        self.d.face("Helmet shoe",(2,6))
        self.d.face("Helmet beacon",(2,8))
        self.d.face("Helmet light",(3,7,9,11))
        self.d.face("Helmet camera",(4,9))
        self.d.face("Glasses",(2,5,9,10,11))

    def vest(self):
        hang = self.d.hang
        hang("Chest","Vest")
        medic = self.role=="Medic"
        if self.heavy:
            hang("Chest","Box pouch",*self.pouch(0))
        elif self.role=="Guard":
            for x in (-.0920,0,.0920):
                hang("Chest","Long pouch",*self.pouch(x))
        else:
            for x in (-.1290,-.0455,.0455,.1290):
                hang("Chest","Kit pouch" if medic and abs(x)>.1 else "Mag pouch",*self.pouch(x))
        if medic:
            hang("Chest","Tourniquet",(0,1.3280,-.1760),turned("x",8))
        hang("Chest","Radio",(-.0960,1.3440,-.1740),turned("y",9)@turned("x",9))
        hang("Chest","Kit pouch",(.0960,1.3300,-.1780),turned("y",-9)@turned("x",9))

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        hang("Hips","Haversack",(-.2300,.9150,.0420),turned("y",100))
        if self.heavy:
            hang("Hips","Box pouch",(.2430,.9200,.0560),turned("y",-101))
        elif self.role=="Guard":
            hang("Hips","Long pouch",(.2210,.9300,.0300),turned("y",-96))
        else:
            hang("Hips","Kit pouch",(.2180,.9500,.0300),turned("y",-96))

    def knees(self):
        for side in "LR":
            self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        d = self.d
        if self.role=="Medic":
            d.hang("Chest","Aid bag")
            d.stretcher((-.1080,1.3900,.3720))
            return
        if self.role=="Sniper":
            self.low_pack()
            return
        d.hang("Chest","Pack")
        with d.on_pack((-.14,1.25,.27),(1,2,4)):
            d.hang("Chest","Entrenching tool",(-.1800,1.2100,.2550),turned("y",90)@turned("z",-6))
        with d.on_pack((0,1.07,.27),(3,5)):
            d.hang("Chest","Bedroll",(0,1.0050,.2700))
        d.aerial(self.role,(.128,1.480,.226))

    def weapon(self):
        self.d.arm(self.held,*self.pouch(0 if self.heavy else -.0920 if self.role=="Guard" else -.0455))

    outline = staticmethod(arms.ak12_outline)


class USWear(Wear):
    """The Modular Scalable Vest and NG-IHPS over combat uniform. The rifle
    company carries three magazines across the plate and its radio forward,
    its squad gunner belts of a hundred rounds in the same places. The medic
    trades a magazine for dressings and wears an M9 bag with a stretcher."""
    def pouch(self,x):
        return (x,1.1600 if self.role=="Guard" else 1.1580,-.1897+.60*x*x),turned("y",-x*68)

    def head(self):
        # Each face the wardrobe knows belongs to one of three men.
        self.d.skull("Head",(0,3,4,7,10))
        self.d.skull("Head B",(1,5,9))
        self.d.skull("Head C",(2,6,8,11))

    def helmet(self):
        self.d.hang("Head","Helmet")
        if self.role=="Sniper":
            self.d.hang("Head","Chin strap",snug=True)
            self.d.hood((0,2,3,5,7,8,10,11))
            return
        self.d.hang("Head","Headset")
        self.d.hang("Head","Chin strap",snug=True)
        self.d.face("Glasses",(0,2,3,5,7,8,10,11))
        self.d.face("Night sight",(0,4,7,9))
        self.d.face("Goggles",(2,6))
        self.d.face("Helmet scrim",(1,4,8,11))
        self.d.face("Helmet shoe",(3,11))
        self.d.face("Helmet beacon",(2,5,7))
        self.d.face("Helmet camera",(5,10))
        self.d.face("Helmet light",(0,3,8,9,10))

    def vest(self):
        hang = self.d.hang
        hang("Chest","Vest")
        if self.role=="Guard":
            for x in (-.0660,.0660):
                hang("Chest","Belt pouch",*self.pouch(x))
        else:
            for x in (-.0885,0,.0885):
                hang("Chest","Kit pouch" if self.role=="Medic" and x>0 else "Mag pouch",*self.pouch(x))
        if self.role=="Medic":
            hang("Chest","Tourniquet",(.0420,1.3060,-.1690),turned("y",-3)@turned("x",7))
        hang("Chest","Radio",(-.1655,1.205,-.103),turned("y",50))
        hang("Chest","Bag",(.176,1.166,-.082),turned("y",-58),scale=.86)

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        if self.role=="Guard":
            hang("Hips","Belt pouch",(.218,.948,.040),turned("y",-98))
            hang("Hips","Belt pouch",(-.212,.950,.060),turned("y",108))
        else:
            hang("Hips","Bag",(.222,.950,.052),turned("y",-98))
            hang("Hips","Bag",(-.216,.956,.075),turned("y",112),scale=.9)

    def knees(self):
        # Sewn into the trousers, so it bends with the cloth.
        for side in "LR":
            self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        d = self.d
        if self.role=="Medic":
            d.hang("Chest","Aid bag")
            d.stretcher((-.1080,1.3900,.3600))
            return
        if self.role=="Sniper":
            self.low_pack()
            return
        d.hang("Chest","Pack")
        with d.on_pack((-.15,1.25,.25),(1,2,4)):
            d.hang("Chest","Bottle",(-.196,1.205,.243),turned("y",90))
        with d.on_pack((0,1.47,.25),(3,4)):
            d.hang("Chest","Bedroll",(0,1.530,.246))
        d.aerial(self.role,(.118,1.452,.226))

    def weapon(self):
        self.d.arm(self.held,*self.pouch(-.0660 if self.role=="Guard" else -.0885))

    outline = staticmethod(arms.m7_outline)


class CNWear(Wear):
    """A plate carrier over the combat shirt, magazines standing open in front,
    big clamped headsets and night vision swung up over most helmets. The gunner
    has half-round pouches of a hundred rounds, square ones for the heavier belt.
    The medic has a hard case with a stretcher behind it."""
    def pouch(self,x):
        if self.heavy:
            return (x,1.1360,-.2070+.62*x*x),turned("y",-x*70)
        if self.role=="Guard":
            return (x,1.1500,-.1980+.62*x*x),turned("y",-x*70)
        return (x,1.1760,-.1860+.62*x*x),turned("y",-x*70)

    def head(self):
        self.d.skull("Head",(0,3,7,10))
        self.d.skull("Head B",(1,4,6,9))
        self.d.skull("Head C",(2,5,8,11))

    def helmet(self):
        self.d.hang("Head","Helmet")
        if self.role=="Sniper":
            self.d.hang("Head","Chin strap",snug=True)
            self.d.hood((5,8,10,11))
            return
        self.d.hang("Head","Headset")
        self.d.hang("Head","Chin strap",snug=True)
        self.d.face("Night sight",(0,4,8,11))
        self.d.face("Helmet camera",(1,5,7))
        self.d.face("Goggles",(2,6,10))
        self.d.face("Helmet shoe",(3,9))
        self.d.face("Helmet beacon",(4,6,7,9,11))
        self.d.face("Glasses",(5,8,10,11))

    def vest(self):
        hang = self.d.hang
        hang("Chest","Vest")
        medic = self.role=="Medic"
        if self.heavy:
            for x in (-.0880,.0880):
                hang("Chest","Belt pouch",*self.pouch(x))
        elif self.role=="Guard":
            for x in (-.0660,.0660):
                hang("Chest","Drum pouch",*self.pouch(x))
        else:
            for x in (-.0840,0,.0840):
                hang("Chest","Kit pouch" if medic and x>0 else "Mag pouch",*self.pouch(x))
        if medic:
            hang("Chest","Tourniquet",(-.0420,1.3080,-.1660),turned("y",3)@turned("x",6))
        hang("Chest","Grenade pouch",(.1830,1.1560,-.0400),turned("y",-76))
        hang("Chest","Radio",(-.1880,1.1850,.0360),turned("y",104))

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        if self.role=="Medic":
            hang("Hips","Aid pouch",(-.2200,.9400,.0100),turned("y",94))
        else:
            for z,a in ((-.0560,68),(.0300,97)):
                hang("Hips","Rigid carrier",(-.2130+.20*max(0,-z-.03),.9560,z),turned("y",a))
        if self.heavy:
            hang("Hips","Belt pouch",(.2380,.9240,-.0220),turned("y",-91))
        elif self.role=="Guard":
            hang("Hips","Drum pouch",(.2280,.9300,-.0150),turned("y",-93))
        hang("Hips","Aid pouch",(.2080,.9400,.0760+.02*(self.role=="Guard")),turned("y",-112))

    def knees(self):
        # Sewn into the trousers, so it bends with the cloth.
        for side in "LR":
            self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        d = self.d
        if self.role=="Medic":
            d.hang("Chest","Aid case")
            d.stretcher((-.1080,1.3900,.3610))
            return
        if self.role=="Sniper":
            self.low_pack()
            return
        d.hang("Chest","Pack")
        d.aerial(self.role,(.112,1.450,.222))

    def weapon(self):
        self.d.arm(self.held,*self.pouch(-.0880 if self.heavy else -.0660 if self.role=="Guard" else -.0840))

    outline = staticmethod(arms.qbz_outline)


class FTWear(Wear):
    """No two volunteers dress alike. The jacket and trousers go by cut, the
    face brings its own headgear, and the pack decides between a canvas chest
    rig and an old plate carrier. The gunner's drums, his box of belt or the
    long magazines of the rifle squad's gunner hang on either, the medic has a rag on his arm and his own hiking pack with a
    stretcher."""
    strapped = True
    tops = {"":(0,3)," B":(1,4)," C":(2,5)}
    trousers = {"":(0,2,4)," B":(1,3,5)}
    plain = {"Coat":"sleeve","Watch":"cover","Knee":"cloth"}
    def pouch(self,x):
        if self.heavy:
            return (x,1.1420,-.1950),turned("y",0)
        if self.role=="Guard" and not self.light:
            return (x,1.1480,-.1950+.90*x*x),turned("y",-x*125)
        return (x,1.1720,-.1910+.58*x*x),turned("y",-x*68)

    def layers(self):
        chest = self.d.bones["Chest"]
        with option(chest,"Dress",self.tops[" B"]):
            self.d.hang("Chest","Collar")
        with option(chest,"Dress",self.tops[" C"]):
            self.d.hang("Chest","Hood")

    def head(self):
        for k,name in enumerate(("Head","Head B","Head C","Head D")):
            self.d.skull(name,(k,k+4,k+8))

    def helmet(self):
        from people import nape
        if self.role=="Sniper":
            self.d.face("Watch cap",(0,4,8))
            self.d.face("Ball cap",(1,2,5,6,9,10))
            self.d.face("Scarf",(3,7,11),skin=nape)
            self.d.hood((2,4,7,8,9,10))
            return
        self.d.face("Watch cap",(0,4,8,11))
        self.d.face("Helmet headlamp",(0,8,10))
        self.d.face("Glasses",(2,4,7,8,9,10))
        # Nobody wears the steel bare: that is a regular soldier's head.
        self.d.face("Steel helmet",(1,5,9))
        self.d.face("Helmet cover",(1,9))
        self.d.face("Helmet shawl",(5,9))
        self.d.face("Chin strap",(1,5,9),snug=True)
        self.d.face("Ball cap",(2,6,10))
        self.d.face("Scarf",(1,3,7,11),skin=nape)

    def vest(self):
        hang,chest,gunner = self.d.hang,self.d.bones["Chest"],self.role=="Guard"
        def long_magazines(back):
            for x in (-.0900,0,.0900):
                (a,b,z),turn = self.pouch(x)
                hang("Chest","AK pouch",(a,b,z+back),turn,scale=LONGER)
        def belts(back):
            for x in (0,) if self.heavy else (-.0880,.0880):
                (a,b,z),turn = self.pouch(x)
                hang("Chest","Box bag" if self.heavy else "Drum bag",(a,b,z+back),turn)
        with option(chest,"Pack",(0,1,2,4)):
            hang("Chest","Gunner rig" if gunner else "Rig")
            if self.light:
                long_magazines(.0230)
            elif gunner:
                belts(.0130 if self.heavy else .0100)
        with option(chest,"Pack",(3,5)):
            hang("Chest","Carrier")
            if self.light:
                long_magazines(-.0050)
            elif gunner:
                belts(-.0150 if self.heavy else -.0130)
            else:
                for x in (-.0860,0,.0860):
                    hang("Chest","AK pouch",*self.pouch(x))
        if self.role=="Medic":
            hang("Chest","Tourniquet",(.0900,1.3000,-.1680),turned("y",-6)@turned("x",8)@turned("z",90))
        hang("Chest","Radio",(-.0960,1.3560,-.1580),turned("y",10)@turned("x",12))

    def belt(self):
        hang = self.d.hang
        hang("Hips","Belt")
        hang("Hips","Grenades",(-.1880,.9620,-.0700),turned("y",62))
        if self.heavy:
            hang("Hips","Box bag",(-.2430,.9080,.0800),turned("y",107))
        elif self.light:
            hang("Hips","AK pouch",(-.2080,.9200,.0640),turned("y",104),scale=LONGER)
        elif self.role=="Guard":
            hang("Hips","Drum bag",(-.2230,.9150,.0640),turned("y",104))
        hang("Hips","Canteen",(.2120,.9080,.0620),turned("y",-106))

    def knees(self):
        # Tiler's pads with the cargo trousers. The jeans have a doubled knee.
        for side in "LR":
            with option(self.d.bones["Leg"+side],"Dress",self.trousers[" B"]):
                self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        d,chest = self.d,self.d.bones["Chest"]
        with option(chest,"Pack",(0,1,2,4)):
            d.hang("Chest","Pack straps")
        if self.role=="Medic":
            d.hang("Chest","Hiking pack")
            d.stretcher((-.1080,1.3900,.3640))
            return
        if self.role=="Sniper":
            self.low_pack(-.0120)
            return
        # Up against the ends of the straps, just clear of the rig.
        with option(chest,"Pack",(0,2,4)):
            d.hang("Chest","Pack",(0,0,-.0110))
        with option(chest,"Pack",(1,3,5)):
            d.hang("Chest","Rucksack",(0,0,-.0090))
        with d.on_pack((.15,1.20,.24),(2,4)):
            d.hang("Chest","Bottle",(.1980,1.1650,.2320),turned("y",-90))
        with d.on_pack((0,1.07,.27),(3,4)):
            d.hang("Chest","Bedroll",(0,.9900,.2560))
        d.aerial(self.role,(.112,1.452,.226))

    def weapon(self):
        self.d.arm(self.held,*self.pouch(0 if self.heavy else -.0880 if self.role=="Guard" else -.0860))

    outline = staticmethod(arms.akm_outline)


WEAR = {"us":USWear, "russia":RUWear, "rebels":FTWear, "china":CNWear}
