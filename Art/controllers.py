"""What the drone operators fly with: the controller that belongs to each army's
drone on the national roster, at its real size.

Each is a sculpt in the space of the Prop bone, like the weapons in arms.py,
but measured on the thing itself: y runs up its face, z along it to his right
and x out of its back, so its outlines read like a gun's. `Grasp` lays it into
the hands the clips hold out for it: the right one pinches a corner, the left
one is a tray under the other.
"""
from collections import namedtuple

import numpy as np

from arms import WEAPON_LOOKS
from soldier import STUFF, Look, Piece, capsule, ellipsoid, noise, plate, rod, slab, tone, turned


class Grasp(namedtuple("Grasp","at lean roll yaw")):
    """Where the middle of its lower edge lies, how far its face is raised from
    lying flat, how much higher the left hand carries its end, and how far it
    is turned towards his eyes."""
    def own(self,p):
        return (p-np.array(self.at))@turned("y",self.yaw)@turned("x",self.roll)@turned("z",self.lean-90)

    def take(self,c):
        c.p = self.own(c.p)
        c.x,c.y,c.z = c.p.T
        return c

    @property
    def upright(self):
        """Turns a part of it so that it stands straight up in his hands."""
        return turned("z",90-self.lean)


SKYDIO = Grasp((-.0280,.0345,-.1410),55,10,12)
RC_PRO = Grasp((-.0190,.0040,-.1320),58,9.5,9)
AUTEL = Grasp((-.0270,.0330,-.1470),55,9.5,11)
TX16S = Grasp((-.0190,.0080,-.1290),52,9.5,9)


def both(*corners):
    """An outline that is the same on both sides, from the corners on his right
    in millimetres, bottom to top."""
    half = [(z*.001,y*.001) for z,y in corners]
    return half+[(-z,y) for z,y in reversed(half)]


def mirrored(c):
    """Whatever is added at +z in this space appears at both ends."""
    return np.column_stack((c.x,c.y,np.abs(c.z)))


def oblong(c,y,z,high,wide,r=.002):
    """Distance to a rounded rectangle on its face."""
    a,b = np.abs(c.y-y)-high/2+r,np.abs(c.z-z)-wide/2+r
    return np.hypot(np.maximum(a,0),np.maximum(b,0))+np.minimum(np.maximum(a,b),0)-r


def glass(c,y,high,wide,lit,front=0.,picture="screen"):
    """A screen under flush glass, `lit` as high and wide as its picture."""
    edge,near = oblong(c,y,0,high,wide,.004),c.x-front-.0016
    c.stain(np.maximum(edge,near),"glass")
    if not c.plain:
        c.cut(np.maximum(np.abs(edge)-.0005,near+.0008))
    return c.stain(np.maximum(oblong(c,y,0,*lit,.0005),near),picture)


def key(c,y,z,high,wide,material="key",proud=.0012,front=0.,sign=None):
    """A button on its face, in the groove around it, with its white sign."""
    if c.plain:
        return c
    edge = oblong(c,y,z,high,wide,min(high,wide)*.45)
    c.cut(np.maximum(np.abs(edge-.0004)-.0005,c.x-front-.0012))
    c.add(np.maximum(edge,np.abs(c.x-front-.001)-.001-proud),material,.0004)
    if sign:
        a,b = np.abs(c.y-y),np.abs(c.z-z)
        region = {"bar":np.maximum(a-.0022,np.abs(b-.0016)-.0007),"ring":np.abs(np.hypot(a,b)-.0021)-.0007,"dot":np.maximum(a,b)-.0017}[sign]
        c.stain(np.maximum(region,c.x-front),"print")
    return c


def stick(c,y,z,cup,tall=.019,front=0.,rim=None):
    """A thumb stick on its ball in a round well."""
    q = np.array((0,y,z))
    c.cut(rod(c.p,q-(.02,0,0)+(front,0,0),q+(front+.0065,0,0),cup),.0008,"black")
    if rim and not c.plain:
        out = np.hypot(c.y-y,c.z-z)-cup
        c.add(np.maximum(np.abs(out-.0008)-.0013,np.abs(c.x-front)-.0008),rim)
    c.add(ellipsoid(c.p,q+(front+.0075,0,0),(.0075,cup*.62,cup*.62)),"black")
    c.add(rod(c.p,q+(front+.004,0,0),q+(front-tall*.5,0,0),.0024),"steel")
    top = rod(c.p,q+(front-tall*.42,0,0),q+(front-tall,0,0),.0044,.0050)
    if not c.plain:
        top = top+.0005*np.cos(np.arctan2(c.y-y,c.z-z)*12)
    return c.add(top,"steel")


def slits(c,y,z,high,count,gap,back,wide=.0024):
    """Upright vents side by side in its back."""
    if c.plain:
        return c
    k = np.clip(np.round((c.z-z)/gap),-(count-1)/2,(count-1)/2) if count%2 else np.clip(np.floor((c.z-z)/gap)+.5,-count/2+.5,count/2-.5)
    return c.cut(np.maximum(np.maximum(np.abs(c.z-z-k*gap)-wide/2,np.abs(c.y-y)-high/2),back-.004-c.x),material="black")


# --------------------------------------------------- the picture on the screen

def lit(*screens):
    """Light each screen: its material, how to lay points of the hand's space
    flat on it, the height of its middle, its size and its view. A view colours
    points from how far right and up they are, both in picture heights."""
    def detail(v,n,bend,label,rgb,rough,metal):
        for material,flat,y,high,wide,view in screens:
            at = label==STUFF.index(material)
            q = flat(v[at])
            rgb[at] = np.clip(view(q[:,2]/high,(q[:,1]-y)/high,wide/high),0,1)
            rough[at],metal[at] = .16,0
        return rgb,rough,metal
    return detail


def mix(a,b,t):
    t = np.clip(t,0,1)[:,None]
    return a*(1-t)+b*t


def marks(c,u,w,wide,ink="f4f5f0"):
    """The lines every one of them lays over the picture: a frame round the
    aim point, the bars of figures above and below, and a map in the corner."""
    ink = tone(ink)
    a,b = np.abs(u),np.abs(w)
    box = np.abs(np.maximum(a-.15,b-.11))<.009
    c[box&(a>.07)&(b>.045)] = ink
    c[(np.hypot(u,w)<.016)] = ink
    c[w>.41] *= .32
    text = (np.abs(w-.455)<.014)&(np.sin(u*47)>-.1)&(a<wide/2-.05)&(a>.12)
    c[text|((np.abs(w+.43)<.014)&(np.sin(u*61)>.1)&(u>-.05)&(u<wide/2-.08))] = ink
    corner = np.maximum(np.abs(u+wide/2-.17),np.abs(w+.32))-.12
    c[corner<0] = tone("33413a")
    c[np.abs(corner)<.009] = ink
    c[np.hypot(u+wide/2-.17,w+.32)<.022] = tone("e8b13c")
    return c


def from_above(seed):
    """Straight down on a road, a wood, a farm and what drives there."""
    def view(u,w,wide):
        p = np.column_stack((u,w,np.zeros(len(u))))
        broad,fine = noise(p,3.1,seed,2),noise(p,16,seed+1,2)
        side = u*.62+w*.78+.10*broad
        c = mix(np.tile(tone("7f9150"),(len(u),1)),np.tile(tone("b9a56c"),(len(u),1)),(side-.02)*60)
        rows = (np.sin((u*.78-w*.62)*105)*.5+.5)*(side>.02)
        c *= (1-.16*rows+.10*fine)[:,None]
        wood = u*.9-w*.5-.42+.16*broad+.10*fine
        c = mix(c,np.tile(tone("36482b"),(len(u),1))*(1+.5*fine)[:,None],wood*40)
        way = np.abs(w+.34*u-.06*np.sin(u*4+seed))
        c = mix(c,np.tile(tone("d2c6a4"),(len(u),1)),(.036-way)*90)
        for x,y,a,b in ((-.42,.16,.10,.06),(-.25,.24,.05,.05),(-.50,.02,.045,.07)):
            r = np.maximum(np.abs(u-x)/a,np.abs(w-y)/b)
            shade = np.maximum(np.abs(u-x-.03)/a,np.abs(w-y+.03)/b)
            c[shade<1] *= .5
            c[r<1] = tone("a4583f" if a>.08 else "9c9a94")*(1.12 if x<-.45 else 1)
        for x in (.17,.31):
            y = -.34*x+.06*np.sin(x*4+seed)
            c[np.maximum(np.abs(u-x)/.034,np.abs(w-y+.012)/.024)<1] *= .45
            c[np.maximum(np.abs(u-x)/.030,np.abs(w-y)/.017)<1] = tone("4c5238")
        return marks(c*1.08,u,w,wide)
    return view


def from_the_cockpit(u,w,wide):
    """Low over the fields, banking, through a small camera's cheap picture."""
    p = np.column_stack((u,w,np.zeros(len(u))))
    level = w-.24*u-.07
    sky = mix(np.tile(tone("e6ebec"),(len(u),1)),np.tile(tone("86a9c4"),(len(u),1)),level*1.9)
    far = .13/np.maximum(-level,.013)
    rows = np.sin((u*far*2.6)*9+noise(p,4,3,2)*2)
    land = mix(np.tile(tone("8e8a55"),(len(u),1)),np.tile(tone("5f7040"),(len(u),1)),rows*.5+.5)*(1+.16*noise(p*(1,3,1),14,5,2))[:,None]
    c = np.where((level>0)[:,None],sky,land)
    trees = level-.030*(1+noise(p*(1,0,0),17,8,3))
    c[(trees<0)&(level>-.008)] = tone("3f4c35")
    c *= (1-.07*(np.sin(w*150)>0))[:,None]
    a,b = np.abs(u),np.abs(w)
    ink = tone("f7f7f2")
    c[((a<.10)&(a>.035)&(b<.010))|((a<.010)&(b<.012))] = ink
    for x,y,long in ((-.62,.40,.24),(.60,.40,.20),(-.62,-.40,.20),(0,-.40,.30),(.60,-.40,.24)):
        c[(np.abs(u-x)<long/2)&(np.abs(w-y)<.030)&(np.sin(u*85)>-.35)] = ink
    return c


def radio_page(u,w,wide):
    """The radio's own page: its name and battery, what it flies, the timers."""
    c = np.tile(tone("1b3a55"),(len(u),1))*(1+.25*w)[:,None]
    ink = tone("e4e9ea")
    c[w>.34] = tone("0e1b28")
    for x,y,long,high in ((-.55,.42,.40,.034),(.60,.42,.22,.034),(-.48,.17,.56,.066),(-.56,-.03,.40,.036),(-.52,-.16,.48,.036)):
        c[(np.abs(u-x)<long/2)&(np.abs(w-y)<high)&(np.sin(u*70)>-.45)] = ink
    a,b = np.abs(u-.42),np.abs(w-.02)
    c[np.maximum(a-.34,b-.23)<0] = tone("3f8fb0")
    c[(np.abs(a-b)<.018)&(a<.16)] = ink
    c[np.abs(np.hypot(a-.15,b-.15)-.050)<.012] = ink
    c[(np.abs(w+.36)<.020)&(np.abs(np.abs(u)-.42)<.30)] = tone("0e1b28")
    c[(np.abs(w+.36)<.040)&((np.abs(u+.36)<.022)|(np.abs(u-.50)<.022))] = tone("e8b13c")
    return c


# ---------------------------------------------------------------- controllers

def skydio(c):
    """Skydio Enterprise Controller, 273 by 133 mm: a hard case with grips at
    its flared lower corners. The aerials are in the lid, which stands straight
    up on two hinges and shades the screen."""
    SKYDIO.take(c)
    q = mirrored(c)
    c.add(plate(c.p,both((114,0),(131,6),(136,18),(121,106),(108,123)),.0140,.0055,.0140),"case")
    c.add(capsule(q,(.027,.022,.111),(.028,.090,.101),.0215,.0165),"case",.014)
    c.add(slab(c.p,(.028,.066,0),(.0120,.050,.033),.005),"case",.008)
    # Two shoulder buttons a side, and the wheel between them.
    c.add(slab(q,(.020,.112,.092),(.0110,.0085,.0200),.004,turned("x",-14)),"key",.002)
    c.add(rod(q,(.0330,.094,.080),(.0330,.094,.092),.0075),"rubber")
    glass(c,.0785,.086,.174,(.0745,.1595))
    for s in (-1,1):
        stick(c,.0960,s*.1035,.0125)
        key(c,.0650,s*.1000,.011,.011,sign="ring")
        for z,sign in ((.031,"dot" if s<0 else "ring"),(.052,"dot"),(.073,"dot" if s<0 else "bar")):
            key(c,.0235,s*z,.0085,.0155,sign=sign)
    slits(c,.074,0,.062,8,.0062,.040)
    if not c.plain:
        # Charge lights, the battery hatch, and screws round the fan.
        for z in (-.006,-.002,.002,.006):
            c.stain(np.maximum(np.hypot(c.y-.0120,c.z-z)-.0011,c.x-.002),"light")
        c.cut(np.maximum(np.abs(oblong(c,.074,.0600,.040,.030,.003))-.0005,.0268-c.x))
        for y in (.022,.110):
            for s in (-1,1):
                c.cut(rod(c.p,(.038,y,s*.0265),(.050,y,s*.0265),.0021),material="steel")
    lid = c.p-np.array((.0150,.1290,0))
    lid = lid@SKYDIO.upright
    x,y,z = lid.T
    out = plate(lid,both((57,3),(68,5),(116,24),(121,34),(107,104),(98,113)),.0050,.0030)
    if c.plain:
        c.add(out,"case")
    else:
        lip = plate(lid,both((52,8),(66,11),(111,29),(115,36),(102,100),(95,107)),.004,.002,-.0055)
        way = (y+np.abs(z)*.42)/.0085
        rib = np.maximum(np.abs(way%1-.5)*.0085-.0021,np.maximum(np.abs(z)-.088,np.abs(y-.062)-.040))
        out = np.maximum(np.maximum(out,-lip),-np.maximum(rib,.0043-x))
        # A thumb's room in the far edge, and inside it the line of print that
        # says which way the aerials point.
        c.add(np.maximum(out,-slab(lid,(-.004,.115,0),(.006,.007,.026),.003)),"case")
        words = np.maximum(np.abs((y-.080)/.0042-np.clip(np.round((y-.080)/.0042),0,2))*.0042-.0008,np.abs(z)-.021+.02*(np.sin(z*2600)>.2))
        arrow = np.minimum(np.maximum(np.abs(z)-.0008,np.abs(y-.066)-.005),np.maximum(np.abs(np.abs(z)-(.0712-y))-.0010,np.abs(y-.0690)-.0022))
        c.stain(np.maximum(np.minimum(words,arrow),np.maximum(x+.0005,-.0060-x)),"print")
    for s in (-1,1):
        c.add(rod(c.p,(.0150,.1290,s*.050-.0155),(.0150,.1290,s*.050+.0155),.0068),"black")
        c.add(slab(c.p,(.0150,.1215,s*.050),(.0070,.0090,.0150),.002),"black")
        c.add(slab(lid,(-.0010,.0130,s*.050),(.0062,.0130,.0150),.002),"black")
        if not c.plain:
            for a in (-.0075,.0075):
                for b in (.009,.020):
                    c.add(rod(lid,(-.0085,b,s*.050+a),(.0063,b,s*.050+a),.0021),"steel")
    return c


def rc_pro(c):
    """DJI RC Pro Enterprise, 183 by 137 mm: sticks above a 5.5 inch screen,
    grips behind it, and two flat aerials folded up from its back."""
    RC_PRO.take(c)
    q = mirrored(c)
    c.add(plate(c.p,both((69,0),(83,7),(90,24),(91.6,56),(91.6,112),(86,129),(72,137)),.0095,.0050,.0095),"case")
    c.add(capsule(q,(.0190,.030,.0735),(.0205,.112,.0745),.0165,.0175),"grip",.010)
    c.add(slab(c.p,(.0190,.075,0),(.0125,.052,.0500),.005),"case",.006)
    glass(c,.0510,.0790,.1420,(.0685,.1218))
    for s in (-1,1):
        stick(c,.1100,s*.0640,.0165)
        key(c,.1235,s*.0840,.0080,.0080,sign="dot")
        key(c,.1160,s*.0270,.0095,.0095,sign="ring")
        key(c,.1000,s*.0270,.0095,.0095,sign="bar" if s<0 else "dot")
        c.add(rod(q,(.0165,.1330,.060),(.0165,.1330,.075),.0062),"rubber")
    key(c,.1010,0,.0070,.0200,proud=.0025)
    slits(c,.112,0,.0080,14,.0040,.0315)
    slits(c,.022,0,.0080,14,.0040,.0315)
    if not c.plain:
        # Where the sticks are stowed, and ribs across the grips.
        c.cut(slab(c.p,(.0320,.068,0),(.0040,.0060,.0380),.003),.001,"black")
        rib = np.abs(((c.y+np.abs(c.z)*.5)/.0050)%1-.5)*.0050-.0011
        c.cut(np.maximum(np.maximum(rib,-.0007-c.d),np.maximum(.0260-c.x,np.maximum(np.abs(c.y-.070)-.044,.0610-np.abs(c.z)))))
        for k in (-1,1):
            c.stain(np.maximum(np.hypot(c.y-.1130,c.z-k*.0050)-.0010,c.x-.002),"light")
    aerials(c,RC_PRO,(.0240,.1320),.0415)
    return c


def aerials(c,grasp,at,z):
    """DJI's paddles, 17 mm wide, turned up to stand straight."""
    c.add(rod(c.p,(*at,-z-.012),(*at,z+.012),.0062),"case")
    p = (mirrored(c)-np.array((*at,z)))@grasp.upright
    c.add(slab(p,(0,.0390,0),(.0038,.0400,.0086),.0032),"case")
    if not c.plain:
        c.cut(np.maximum(np.abs(p[:,1]-.0125)-.0005,np.abs(p[:,0])-.006))
        c.cut(np.maximum(np.maximum(np.abs(p[:,1]-.046)-.026,np.abs(p[:,2])-.0052),.0034-p[:,0]))


def autel(c):
    """Autel Smart Controller, 303 mm across in its rubber cover: a 7.9 inch
    screen between the sticks, two rod aerials and a carrying handle."""
    AUTEL.take(c)
    q = mirrored(c)
    c.add(plate(c.p,both((122,0),(140,5),(150,20),(151.5,52),(150,138),(141,156),(124,163)),.0125,.0055,.0125),"case")
    c.add(capsule(q,(.0215,.028,.1230),(.0215,.112,.1230),.0205,.0195),"rubber",.008)
    c.add(slab(q,(.0170,.1480,.1290),(.0130,.0120,.0170),.006),"case",.006)
    c.add(slab(c.p,(.0190,.090,0),(.0120,.066,.0960),.006),"case",.005)
    glass(c,.0820,.1480,.2020,(.1204,.1605))
    for s in (-1,1):
        stick(c,.1180,s*.1270,.0095,.022,rim="red")
        key(c,.0850,s*.1270,.0130,.0130,"red",.0006)
        key(c,.0850,s*.1270,.0105,.0105,sign="bar" if s>0 else "dot")
        c.add(rod(q,(.0125,.1410,.1440),(.0125,.1410,.1530),.0080),"rubber")
    if not c.plain:
        # The round grille, the horn's slot, and the seam of the back.
        grille = np.hypot(c.y-.045,c.z+.045)-.0165
        c.cut(np.maximum(np.maximum(grille,np.abs(((c.y)/.0036)%1-.5)*.0036-.0010),.0285-c.x),material="black")
        c.cut(slab(c.p,(.0320,.1220,0),(.0030,.0020,.0520),.001),material="black")
        c.cut(np.maximum(np.abs(oblong(c,.0930,0,.114,.176,.012))-.0006,.0295-c.x))
    # The handle folds out of its back.
    hinge = c.p-np.array((.0290,.1450,0))
    arm = np.column_stack((hinge[:,0],hinge[:,1],np.abs(hinge[:,2])))
    c.add(np.minimum(slab(arm,(.0170,.0060,.1035),(.0220,.0100,.0040),.003),slab(arm,(.0370,.0060,.0480),(.0045,.0100,.0580),.003)),"handle",.004)
    for s in (-1,1):
        foot = np.array((.0125,.1600,s*.0680))
        up = (c.p-foot)@AUTEL.upright
        knurl = rod(up,(0,-.002,0),(0,.0165,0),.0074)
        if not c.plain:
            knurl = knurl+.0005*np.cos(np.arctan2(up[:,0],up[:,2])*14)
        c.add(knurl,"black")
        c.add(slab(up,(0,.0230,0),(.0036,.0090,.0052),.002),"black")
        c.add(slab(up,(0,.0720,0),(.0042,.0440,.0066),.0036),"case")
    return c


def tx16s(c):
    """RadioMaster TX16S, 184 mm across, and the small screen an FPV pilot
    clamps to its handle when he can't blind himself with goggles."""
    TX16S.take(c)
    q = mirrored(c)
    c.add(plate(c.p,both((78,0),(88,5),(92,18),(92,140),(86,158),(70,170),(36,177),(32,186)),.0230,.0070,.0230),"case")
    c.add(capsule(q,(.0480,.040,.0660),(.0500,.132,.0690),.0150,.0160),"rubber",.008)
    c.add(slab(c.p,(.0400,.140,0),(.0200,.050,.0330),.005),"case",.004)
    glass(c,.0520,.0640,.1120,(.0540,.0950))
    for s in (-1,1):
        stick(c,.1310,s*.0530,.0270,.025)
        # Silver corners beside the screen, and the toggles on its shoulders.
        c.stain(np.maximum(oblong(c,.0880,s*.0745,.0075,.0340,.001),c.x-.002),"silver")
        for y,z,x in ((.1600,.0660,.006),(.1540,.0790,.006),(.1620,.0800,.032)):
            a = np.array((x,y,s*z))
            c.add(rod(c.p,a,a+(-.002,.0080,s*.002),.0042),"steel")
            c.add(rod(c.p,a+(-.002,.0080,s*.002),a+(-.007 if x<.02 else .001,.0230,s*.006),.0016,.0027),"silver")
        c.add(rod(c.p,(.001,.1720,s*.0200),(-.009,.1760,s*.0200),.0058),"black")
    if not c.plain:
        c.stain(np.maximum(oblong(c,.1150,0,.034,.021,.002),c.x-.002),"silver")
        key(c,.1070,0,.0090,.0090,"steel",.003)
        for k in range(6):
            key(c,.0310+k*.0085,-.0660,.0055,.0170,"rubber")
        key(c,.0520,.0690,.0440,.0110,"rubber",.004)
        for k in range(6):
            c.cut(slab(c.p,(.0460,.0600+k*.006,0),(.0025,.0012,.0200),.0008),material="black")
    # Its handle on two bright posts, and its own aerial beside the screen.
    c.add(rod(q,(.0400,.168,.0520),(.0470,.206,.0520),.0036),"silver")
    c.add(capsule(q,(.0480,.210,.0540),(.0480,.214,-.0100),.0080),"rubber")
    root = np.array((.0300,.1840,.0240))
    c.add(rod(c.p,root,root+(0,.014,0),.0064),"black")
    c.add(capsule(c.p,root+(0,.012,0),root+(.040,.094,.044),.0050,.0044),"black")
    small_screen(c)
    return c


def above_the_handle(p):
    """The space of the screen clamped there, turned up to face him."""
    return (p-np.array((.0420,.2280,0)))@turned("z",9)


def small_screen(c):
    """A 5 inch screen with a receiver in its back, 138 by 88 by 20 mm, under a
    folding hood, with a mushroom aerial and a flat one."""
    from kit import cable
    p = above_the_handle(c.p)
    x,y,z = p.T
    c.add(slab(p,(.0060,.0060,0),(.0075,.0200,.0150),.003),"black")
    c.add(slab(p,(0,.0640,0),(.0100,.0440,.0690),.005),"shell")
    here = type(c)(p,c.plain)
    here.d,here.m = c.d,c.m
    glass(here,.0650,.0760,.1240,(.0640,.1110),-.0100,"video")
    c.d,c.m = here.d,here.m
    # The hood: a roof and two cheeks cut on a slant.
    slant = np.maximum(-.0560+(.1080-y)*.36-x,x+.0080)
    roof = np.maximum(np.abs(y-.1066)-.0015,np.abs(z)-.0692)
    cheek = np.maximum(np.abs(np.abs(z)-.0677)-.0015,np.abs(y-.0640)-.0440)
    c.add(np.maximum(np.minimum(roof,cheek),slant),"cloth hood")
    if not c.plain:
        k = np.abs((y/.0062)%1-.5)*.0062-.0013
        c.cut(np.maximum(np.maximum(k,oblong(here,.0640,0,.046,.070,.004)),.0078-x),material="black")
    for s in (-1,1):
        c.add(rod(p,(.0020,.105,s*.050),(.0020,.119,s*.050),.0045),"brass")
    c.add(rod(p,(.0020,.118,.050),(.0020,.150,.050),.0022),"black")
    c.add(rod(p,(.0020,.146,.050),(.0020,.159,.050),.0150,edge=.0045),"cap",.001)
    c.add(slab(p,(.0060,.146,-.050),(.0045,.0240,.0240),.003),"cap")
    # Tape round the clamp and the lead between the two.
    c.add(cable(p,((.0090,.030,.030),(.0240,.006,.040),(.0200,-.030,.030),(.0140,-.052,.022)),.0020,10),"black")
    return c


LOOKS = {**WEAPON_LOOKS,
    "case":Look("2c2e31",.55,0,.40,.08,.04), "grip":Look("232426",.70,0,.30,.09,.05), "shell":Look("1c1d1f",.50,0,.45,.08,.04),
    "key":Look("45484c",.50,0,.35,.06,.03), "glass":Look("0a0b0d",.12,0,0,.02,0), "screen":Look("8f9a80",.16,0,0,0,0), "video":Look("8f9a80",.16,0,0,0,0),
    "print":Look("c9cbc8",.55,0,0,.03,0), "light":Look("8fd0ff",.30,0,0,0,0), "red":Look("8c231d",.42,0,.25,.05,.03), "handle":Look("6a6d72",.38,.55,.45,.05,.03,"a9aaa8"),
    "silver":Look("a2a4a6",.34,.6,.35,.05,.03,"c4c4c0"), "cap":Look("26282b",.48,0,.35,.07,.03), "cloth hood":Look("1f2021",.88,0,.2,.12,.08),
    "rubber":Look("1b1c1d",.80,0,.20,.10,.05), "black":Look("1a1b1d",.48,0,.40,.07,.03),
}


def controller(tag,sculpt,grasp,lo,hi,tris,far,*screens,**looks):
    return [Piece(tag+" Controller",sculpt,lo,hi,.0010,tris,far,1.3,.004,lit(*screens),{**LOOKS,**looks},(1,grasp))]


def us():
    return controller("US",skydio,SKYDIO,(-.090,-.040,-.310),(.140,.300,.025),3200,340,
                      ("screen",SKYDIO.own,.0785,.0745,.1595,from_above(3)))


def russia():
    return controller("RU",rc_pro,RC_PRO,(-.070,-.040,-.245),(.130,.240,-.020),3000,320,
                      ("screen",RC_PRO.own,.0510,.0685,.1218,from_above(8)),
                      case=Look("54575a",.52,0,.40,.08,.04),grip=Look("3a3c3f",.72,0,.3,.09,.05))


def china():
    return controller("CN",autel,AUTEL,(-.085,-.035,-.325),(.165,.315,.035),3200,340,
                      ("screen",AUTEL.own,.0820,.1204,.1605,from_above(14)),
                      case=Look("222326",.50,0,.45,.08,.04))


def rebels():
    return controller("FT",tx16s,TX16S,(-.045,-.045,-.245),(.262,.345,-.018),4200,640,
                      ("screen",TX16S.own,.0520,.0540,.0950,radio_page),
                      ("video",lambda p:above_the_handle(TX16S.own(p)),.0650,.0640,.1110,from_the_cockpit))
