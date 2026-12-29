"""Missiles against aircraft, fired from the shoulder. Each is three sculpts on
the Prop joint, in the paint of the ordinary soldiers of its army:

grip   stays in his hands for good: grip, trigger and battery, on the Chinese
       makes the sight as well
tube   the sealed tube as it is fired, without its caps, and what is fixed to
       it: on the American and the Russian one that is the sight. Its ends are
       dark, so the same piece is the empty tube on the ground
caps   the covers of both ends, on until the launcher comes to the shoulder

In the game's files the caps fold away with the shape `CapsOff`, tube and caps
together with `MagazineOut`, on the near and the distant mesh. Never both at
once: a tube that is gone has no caps to take off. The loose tube and its caps
are the meshes `Magazine` and `Caps` of `...AirDefenseMagazine.fbx`, both on for
a spare and the tube alone for a spent one. That file also holds the points:
`Prop/MagazineSeat`, `HandL/MagazineGrip`, `Chest/MagazinePouch`, `Prop/LoadPull`
and `Prop/BoltHandle` as for every launcher, `Prop/Muzzle` and `Prop/Tail` for
the two ends, `Prop/EyeCup`, `Prop/Cheek` for how his head is turned at it,
`Prop/Shoulder` where the tube lies on him, `Prop/Grip` and `Prop/Support` for the
palms of the right and the left hand (a turn of `Grip` is how far the wrist bends
round the closed fist), `Prop/SupportShift` for a left hand that holds elsewhere
than on a rifle, `Chest/SpareTube` for the tube on the second
man's back and `Chest/Slung` for the Prop joint when the gunner carries the whole
launcher on his.

Metres from the Prop joint, his right +x, up +y, forward -z:

right fist   round the grip at the joint itself, as on every weapon (arms.SEAT)
left palm    HOLD, facing up: something 45 to 60 mm wide lies in it, its
             underside 10 to 20 mm above the spot
tube         its axis runs along z at the height AXIS and rests on SHOULDER
eye          7 to 8 cm behind the eyepiece, which stands left of the tube"""
from collections import namedtuple

import numpy as np

import arms
from arms import UP, Feed, mm, pin
from launchers import band
from sights import TUBE, Sight
from soldier import Look, Piece, capsule, ellipsoid, frame, path, plate, rod, slab, strap, turned

AXIS = .100
HOLD = -.014,.024,-.247
FIST = 0,-.031,-.018        # The middle of the closed right hand.
SHOULDER = 0,.055,.240
# On a man's back it lies across his pack, muzzle up behind his left shoulder:
# degrees from upright, how high its middle is, and the room its widest part needs.
ACROSS,MIDDLE,ROOM = 35,1.22,.066


def on_back(pack):
    """What he carries slung across his pack: the middle of it, from the chest's
    rest place on the ground, and its turn, right side to the pack. `pack` are the
    corners of what he has on his back. It touches the one that stands out
    furthest under it."""
    a = np.radians(ACROSS)
    up,rear = np.array((np.cos(a),np.sin(a),0)),np.array((np.sin(a),-np.cos(a),0))
    off = (pack-(0,MIDDLE,0))@up
    under = np.abs(off)<ROOM
    return (np.array((0,MIDDLE,(pack[under,2]+np.sqrt(ROOM**2-off[under]**2)).max())),
            np.column_stack(((0,0,-1),up,rear)))


class Missile(namedtuple("Missile","grip tube caps front back radius seat palm eye boxes looks support cheek wrist far sight tube_sight",defaults=((0,0,0),(0,0,0),0,(380,240,110),None,None))):
    """One launcher: its three sculptors, where its tube begins and ends without
    caps and its radius there, the spot where the tube locks onto the grip, the
    spot where a left hand takes the tube from below, the eyepiece's rear ring,
    the corners of the box round each sculpt, its own paints, how far the left
    hand holds from HOLD, how his head is turned at the eyepiece so that helmet,
    hood and brim clear it (degrees, rolled first, then nodded, then turned
    aside), how far the right wrist bends to keep the cuff out of the box behind
    the grip (degrees), the triangles each sculpt keeps at 48 m, and its sight,
    on the grip or on the tube that goes with it. Beside that it is what
    arms.Weapon is for the others."""
    bipod = None

    @property
    def muzzle(self):
        return 0,AXIS,self.front

    @property
    def feed(self):
        """A new tube comes from above and drops onto the grip."""
        return Feed(self.seat,0,self.palm,UP,(0,0,-1),(0,self.seat[1]-.055,self.seat[2]),(-.075,.078,-.133),pull=UP)

    def spots(self,pack):
        """The points no other weapon has: the joint each belongs to, its place
        and its turn."""
        middle,turn = on_back(pack)
        half = (self.front+self.back)/2
        plain = np.eye(3)
        return {"Tail":("Prop",(0,AXIS,self.back),plain),"Shoulder":("Prop",SHOULDER,plain),"Grip":("Prop",FIST,turned("x",self.wrist)),
                "Support":("Prop",tuple(np.add(HOLD,self.support)),plain),
                "SpareTube":("Chest",middle-turn@(0,0,half-self.seat[2]),turn),"Slung":("Chest",middle-turn@(0,AXIS,half),turn)}


LOOKS = {**arms.WEAPON_LOOKS,
    "tube":Look("4b5237",.58,.10,.45,.12,.05,"8d8c7c"), "cap":Look("26282a",.82,0,.3,.10,.05), "window":Look("121517",.18,0,.1,.04,.01),
    "label":Look("aea885",.78,0,.6,.13,.09), "soot":Look("0c0c0c",.95,0,0,.05,.02)}


def sling(c,z,end,padded=False):
    """The webbing sags away from the shoulder, outside his upper arm."""
    t = np.linspace(0,1,10 if c.plain else 19)[:,None]
    a,b = np.array((.043,.109,z)),np.array((.045,.087,end))
    low = (.119,-.162 if padded else -.135,z+(end-z)*.68)
    line = (1-t)**2*a+2*t*(1-t)*low+t*t*b
    # The game mesh takes a thicker band. Thinning would tear this one to scraps.
    c.add(strap(c.p,line,.032,.011 if c.plain else .004,(1,0,0)),"sling")
    if padded:
        c.add(strap(c.p,line[len(t)//2:-1],.047,.012,(1,0,0),.003),"cordura",.001)
    for anchor in (a,b):
        c.add(frame(c.p,anchor,(.006,.016,.023),.004),"park")
        if not c.plain:
            c.add(rod(c.p,anchor-(.006,0,0),anchor+(.010,0,0),.006),"steel")


def ridges(c,front,slope,material):
    """Three low ridges between the fingers, along the grip's raked front edge:
    `front` where that edge passes the joint's height."""
    for y in (-.058,-.046,-.034):
        c.add(slab(c.p,(0,y,front-y*slope+.0170),(.0163,.0018,.0178),.001),material)


def mouth(c,z,ahead,r,deep=.018):
    """An open end of the tube: dark, whether the missile is still in or gone."""
    c.cut(rod(c.p,(0,AXIS,z-ahead*.004),(0,AXIS,z+ahead*deep),r),material="soot")


# FIM-92 Stinger, 1,524 mm over all. Every other length was measured on level
# photographs with that as the scale:
# https://commons.wikimedia.org/wiki/Category:FIM-92_Stinger
# The sight is clamped round the tube, so it goes when the tube is thrown away.
# The interrogator's aerial folds out on the right of the grip stock, and his
# left hand is under the front corner of it:
# https://commons.wikimedia.org/wiki/File:Eglin_hosts_Army_Stinger_missile_testing_140314-F-oc707-006.jpg
S_FRONT,S_BACK = -.510,1.014
S_EYE = (-.042,.210,.032)


def stinger_grip(c):
    p = c.p
    arms.pistol_grip(c,mm((-45,24),(0,24),(9,-74),(-29,-78)),.0155,"grip")
    arms.trigger(c,-.060,.014)
    # The flat deep box of the grip stock, rising over the hand.
    c.add(plate(p,mm((-404,60),(-24,60),(-24,24),(-86,15),(-101,-46),(-408,-51)),.0265,.004),"receiver")
    c.add(slab(p,(0,.040,-.012),(.021,.017,.040),.006),"black")
    for s in (-1,1):
        c.add(rod(p,(s*.017,.043,.022),(s*.036,.043,.022),.010),"black")
    c.add(path(p,((-.030,.040,.004),(-.040,.022,.018),(-.040,.010,.031)),(.005,.0045,.0055)),"black")
    # Battery and coolant unit, screwed in from below.
    c.add(rod(p,(0,-.052,-.147),(0,.040,-.147),.0385,edge=.002),"receiver")
    c.add(rod(p,(0,-.074,-.147),(0,-.050,-.147),.0450,edge=.002),"receiver")
    # Connector for the interrogator at the lower front corner, and its lever.
    c.add(slab(p,(0,-.030,-.371),(.033,.021,.037),.005),"black")
    c.add(slab(p,(0,-.026,-.413),(.024,.031,.005),.003),"black")
    c.add(slab(p,(0,.032,-.411),(.015,.024,.008),.004),"black")
    c.add(slab(p,(-.029,.012,-.322),(.006,.011,.019),.003),"black")
    # The aerial: two slotted plates on arms round the tube.
    for z in (-.352,-.132):
        c.add(path(p,((.024,.052,z),(.050,.074,z),(.053,.112,z),(.053,.180,z)),(.0055,.0055,.0055,.005),.002),"black")
    c.add(slab(p,(.053,.247,-.244),(.0030,.082,.142),.0028),"receiver")
    c.add(slab(p,(.064,.254,-.240),(.0026,.080,.138),.0024),"receiver")
    c.add(rod(p,(.058,.170,-.099),(.058,.334,-.099),.0055),"black")
    for k in range(8):
        c.cut(slab(p,(.058,.258,-.368+k*.026),(.020,.037,.0060),.005))
    if not c.plain:
        for y,zs in ((.047,(-.385,-.330,-.270,-.210,-.150,-.060)),(-.012,(-.318,-.262,-.206)),(-.040,(-.318,-.256,-.202))):
            for z in zs:
                pin(c,z,y,.0024,.0262,"bright",.0006)
        for k in range(7):
            c.cut(slab(p,(0,-.030,-.398+k*.009),(.040,.016,.0012),.0008)+.0332-np.abs(c.x)-.0012)
        turn = np.arctan2(c.x,c.z+.147)*12/np.pi
        out = np.hypot(c.x,c.z+.147)
        c.cut(np.maximum(np.maximum(np.abs((turn+.5)%1-.5)*.0118-.0016,.0436-out),np.abs(c.y+.062)-.009))
        for y in (.190,.232,.274,.316):
            c.add(rod(p,(.050,y,-.099),(.067,y,-.099),.0075),"black")
        ridges(c,-.0412,.157,"grip")


def stinger_tube(c):
    p = c.p
    band(c,AXIS,S_FRONT+.060,S_BACK-.050,.0410,"tube")
    # The collar round the window, and the ring that clamps it.
    band(c,AXIS,S_FRONT,S_FRONT+.082,.0475,"receiver")
    band(c,AXIS,S_FRONT+.079,S_FRONT+.092,.0500,"park")
    # Dark wrapping under the sight. The skin's seam runs on along the left side.
    band(c,AXIS,-.345,.060,.0422,"wrap")
    c.add(capsule(p,(-.0400,AXIS-.006,.050),(-.0400,AXIS-.006,.930),.0030),"tube")
    for z in (.842,.878):
        band(c,AXIS,z-.005,z+.005,.0425,"tube")
    c.add(rod(p,(0,AXIS-.053,.872),(0,AXIS+.053,.872),.0065),"black")
    band(c,AXIS,S_BACK-.064,S_BACK-.022,.0425,"tube",.0520)
    band(c,AXIS,S_BACK-.036,S_BACK-.012,.0500,"rubber",.0610)
    band(c,AXIS,S_BACK-.014,S_BACK,.0610,"rubber")
    # The sight on its frame, left of the middle, with the peep hole at the back.
    x,y,z = S_EYE
    c.add(slab(p,(-.009,.145,-.180),(.013,.006,.152),.003),"sight")
    c.add(slab(p,(-.027,.176,-.185),(.0036,.032,.138),.002,turned("z",26)),"sight")
    band(c,y-.006,-.338,-.030,.0165,"sight",x=x)
    c.add(path(p,((-.012,.146,-.330),(-.026,.168,-.362),(x,y-.006,-.334)),(.0070,.0070,.0080),.002),"sight")
    c.add(slab(p,(x+.004,y-.004,-.012),(.020,.027,.022),.006),"sight")
    c.add(slab(p,(-.022,.168,-.010),(.008,.030,.013),.004,turned("z",26)),"sight")
    c.add(rod(p,(x,y,.004),(x,y,z),.0125),"rubber")
    sling(c,.389,.842)
    mouth(c,S_FRONT,1,.0400)
    c.cut(rod(p,(0,AXIS,S_BACK-.024),(0,AXIS,S_BACK+.001),.0360,.0560),material="soot")
    if not c.plain:
        seam = np.abs(((c.z/.058+np.arctan2(c.x,c.y-AXIS)/(2*np.pi))%1)-.5)*.058
        wrapped = np.maximum(np.abs(c.z+.1425)-.200,np.hypot(c.x,c.y-AXIS)-.0432)
        c.cut(np.maximum(np.maximum(seam-.0007,wrapped),.0414-np.hypot(c.x,c.y-AXIS)))
        c.stain(np.maximum(np.abs(c.z-S_FRONT-.018)-.0026,.0450-np.hypot(c.x,c.y-AXIS)),"orange")
        for turn in (150,205,262,330):
            a = np.radians(turn)
            c.stain(slab(p,(.047*np.sin(a),AXIS+.047*np.cos(a),S_FRONT+.046),(.010,.010,.012),.002),"label")
        c.cut(rod(p,(x,y,.026),(x,y,z+.002),.0050),material="window")
        c.cut(rod(p,(x,y-.006,-.342),(x,y-.006,-.330),.0125),material="window")
        for at in (-.300,-.075):
            c.add(rod(p,(-.050,.186,at),(-.022,.176,at),.0050),"steel")


def stinger_caps(c):
    p = c.p
    band(c,AXIS,S_FRONT-.009,S_FRONT+.036,.0530,"cap")
    band(c,AXIS,S_FRONT+.026,S_FRONT+.036,.0555,"cap")
    band(c,AXIS,S_BACK-.017,S_BACK+.009,.0640,"cap")
    # A strap over the front to pull it off by, a tab on the rear one.
    c.add(path(p,((0,AXIS+.052,S_FRONT+.016),(0,AXIS+.046,S_FRONT-.014),(0,AXIS,S_FRONT-.022),(0,AXIS-.046,S_FRONT-.014),(0,AXIS-.052,S_FRONT+.016)),(.0045,)*5,.002),"sling")
    c.add(slab(p,(0,AXIS+.062,S_BACK-.002),(.011,.009,.0035),.002),"sling")
    if not c.plain:
        for r in (.022,.036):
            out = np.hypot(c.x,c.y-AXIS)
            c.cut(np.maximum(np.abs(out-r)-.0012,np.minimum(np.abs(c.z-S_FRONT+.009),np.abs(c.z-S_BACK-.009))-.0014))


STINGER = Missile(stinger_grip,stinger_tube,stinger_caps,S_FRONT,S_BACK,.0475,
                  (0,AXIS,0),(0,.057,-.137),S_EYE,
                  (((-.050,-.086,-.426),(.074,.342,.042)),
                   ((-.072,-.104,-.518),(.108,.248,1.022)),
                   ((-.072,.028,-.540),(.072,.176,1.030))),
                  dict(label=Look("a98f45",.7,0,.6,.10,.06),tube=Look("4a4c33",.46,.12,.45,.10,.05,"86846f"),receiver=Look("45462f",.50,.22,.60,.10,.05,"8f8c78"),
                       wrap=Look("26271f",.34,.05,.3,.08,.04),sight=Look("232422",.46,.20,.5,.06,.03,"7d7b74"),
                       grip=Look("1e1f1e",.62,0,.3,.07,.04),orange=Look("a9542b",.62,0,.5,.10,.05),
                       sling=Look("4d4c37",.92)),
                  (.008,-.088,-.055),(-14,-10,-10),far=(380,460,110),tube_sight=Sight(.0100,.4000,mark=TUBE))


# 9K338 Igla-S. The makers give the missile, not the tube: 1.70 m, from the 72 mm
# missile beside it on level photographs, which also gave all other lengths:
# https://commons.wikimedia.org/wiki/Category:9K338_Igla-S
# Tube, ring sights and the ribbed housing go together. The ground power unit,
# a black ball with its bottle, hangs under the front, where his left hand holds
# it. The box behind the grip is cut short in front of his chest: 271 mm on the
# real one, whose gunner holds it further away from himself.
I_FRONT,I_BACK = -.368,1.322
I_EYE = (-.048,.188,.103)


def igla_grip(c):
    p = c.p
    arms.pistol_grip(c,mm((-43,22),(8,22),(13,-70),(-29,-77)),.0160,"receiver")
    arms.trigger(c,-.057,.013)
    c.add(slab(p,(0,.041,-.024),(.022,.023,.066),.006),"receiver")
    # Box of the launching mechanism, chamfered below.
    c.add(plate(p,mm((40,64),(156,64),(156,-22),(142,-37),(70,-37),(40,-10)),.0335,.006),"receiver")
    c.add(slab(p,(0,.050,.098),(.0360,.010,.053),.004),"receiver")
    # Connector ahead of the trigger and the neck of the power unit.
    c.add(slab(p,(0,.040,-.117),(.021,.027,.046),.009),"receiver")
    c.add(rod(p,(-.031,.024,-.103),(.026,.024,-.103),.0270,edge=.002),"receiver")
    c.add(rod(p,(0,.006,-.206),(0,.016,-.138),.0230,.0270),"receiver")
    c.add(ellipsoid(p,(0,.006,-.239),(.0470,.0470,.0460)),"black")
    band(c,.006,-.313,-.276,.0340,"black",.0300)
    band(c,.006,-.394,-.306,.0305,"tube")
    if not c.plain:
        # The lever that starts it, screw heads, the speaker's slots, two ribs.
        c.add(rod(p,(-.020,.044,-.026),(-.034,.044,-.026),.0110),"receiver")
        c.add(path(p,((-.034,.044,-.026),(-.037,.049,-.050),(-.035,.054,-.066)),(.0034,.0030,.0034)),"bright")
        c.add(rod(p,(-.033,.024,-.103),(-.030,.024,-.103),.0060),"steel")
        for z in (-.128,-.078):
            for y in (.006,.042):
                pin(c,z,y,.0028,.0212,"steel",.0008)
        for z,y in ((.050,-.004),(.050,.046),(.147,-.020),(.147,.046)):
            pin(c,z,y,.0030,.0332,"steel",.0006)
        for k in range(5):
            c.cut(slab(p,(-.0335,.030,.108+k*.0075),(.004,.011,.0017),.0012),material="soot")
        for z in (.074,.096):
            c.add(slab(p,(-.034,.004,z),(.0026,.030,.0028),.0012),"receiver")
        band(c,.006,-.396,-.392,.0270,"receiver")
        out = np.hypot(c.x,c.y-.006)
        c.cut(np.maximum(np.abs(c.z+.300)-.0012,.0305-out))
        ridges(c,-.0399,.141,"receiver")


def igla_tube(c):
    p = c.p
    band(c,AXIS,I_FRONT+.060,I_BACK-.010,.0395,"tube")
    # Ribbed bell, the seeker's housing with its round lid, and the shoulder behind.
    band(c,AXIS,I_FRONT+.002,I_FRONT+.070,.0415,"tube")
    band(c,AXIS,I_FRONT,I_FRONT+.011,.0480,"rim")
    for k in range(8):
        turn = turned("z",22.5+45*k)
        c.add(slab(p,np.array((0,AXIS,I_FRONT+.036))+turn@(0,.0435,0),(.0030,.0045,.034),.0015,turn),"tube")
    band(c,AXIS,I_FRONT+.066,I_FRONT+.137,.0500,"tube")
    band(c,AXIS,I_FRONT+.136,I_FRONT+.196,.0480,"tube",.0400)
    lid = turned("z",24)
    axis,up = np.array((0,AXIS,-.202)),lid@(0,1,0)
    c.add(rod(p,axis+up*.034,axis+up*.0640,.0270,edge=.0015),"tube")
    # The wiring's casing along the left side with the clips below it.
    c.add(slab(p,(-.029,.090,-.028),(.015,.027,.166),.008,turned("z",-16)),"tube")
    for z in (-.156,-.106,-.059,-.011,.041,.095):
        c.add(slab(p,(-.043,.064,z),(.0065,.0095,.0070),.002),"tube")
    # Two ring sights on posts, turned out to the eye.
    x,y,z = I_EYE
    for at in (-.144,z-.004):
        c.add(slab(p,(-.027,.137,at),(.012,.005,.017),.002,turned("z",30)),"black")
        c.add(slab(p,(-.038,.155,at),(.0050,.021,.0065),.002,turned("z",24)),"black")
        c.add(arms.ring(p,(x,y,at),.0135,.0034,.0045),"black")
    c.add(rod(p,(x-.019,y+.004,z-.016),(x-.019,y+.004,z-.001),.0070),"label")
    # Smooth to the rear: a fairing, the sling's ring, the plug and the last collar.
    c.add(slab(p,(-.027,.074,.330),(.013,.014,.056),.010,turned("z",45)),"tube")
    band(c,AXIS,.707,.740,.0425,"tube")
    band(c,AXIS,.590,.596,.0405,"tube")
    c.add(slab(p,(-.006,.054,1.266),(.021,.016,.043),.006),"tube")
    band(c,AXIS,I_BACK-.016,I_BACK,.0450,"tube")
    sling(c,.389,.724)
    mouth(c,I_FRONT,1,.0385)
    mouth(c,I_BACK,-1,.0370,.024)
    if not c.plain:
        for k in range(4):
            c.cut(slab(p,axis+up*.0645,(.0230,.0016,.0013),.0006,lid@turned("y",45*k)))
        c.stain(slab(p,(-.030,.128,.170),(.016,.016,.026),.001),"stencil")
        for z in (.196,.700):
            band(c,AXIS,z,z+.003,.0402,"tube")


def igla_caps(c):
    p = c.p
    band(c,AXIS,I_FRONT-.013,I_FRONT+.035,.0540,"cap")
    band(c,AXIS,I_BACK-.028,I_BACK+.012,.0500,"cap")
    for z,r in ((I_FRONT+.011,.0540),(I_BACK-.008,.0500)):
        # The clamp that holds each and the lever that lets it go.
        band(c,AXIS,z-.006,z+.006,r+.0026,"cap")
        c.add(slab(p,(-.018,AXIS+r+.002,z),(.016,.006,.011),.003,turned("z",18)),"black")
        c.add(path(p,((-.032,AXIS+r-.008,z),(-r-.004,AXIS+.012,z-.004),(-r-.002,AXIS-.018,z-.006)),(.0024,)*3),"steel")
    if not c.plain:
        for k in range(4):
            turn = turned("z",45*k)
            for z in (I_FRONT-.013,I_BACK+.012):
                c.add(slab(p,(0,AXIS,z),(.0400,.0020,.0022),.001,turn),"cap")
        c.add(slab(p,(-.010,AXIS+.061,I_FRONT+.011),(.005,.0025,.005),.001),"yellow")


IGLA = Missile(igla_grip,igla_tube,igla_caps,I_FRONT,I_BACK,.0480,
               (0,AXIS,0),(0,.0585,-.137),I_EYE,
               (((-.050,-.086,-.404),(.050,.076,.166)),
                ((-.084,-.104,-.376),(.108,.224,1.330)),
                ((-.070,.034,-.396),(.070,.176,1.344))),
               dict(tube=Look("565f38",.52,.12,.45,.10,.05,"8f8f78"),receiver=Look("4c5531",.50,.16,.55,.10,.05,"8f8f78"),
                    black=Look("1b1c1d",.40,.05,.3,.06,.03),rim=Look("a39d7e",.60,.2,.4,.12,.05),
                    stencil=Look("3a4028",.60,.08,.4,.10,.05),yellow=Look("b99a2c",.6,0,.4,.1,.05),
                    sling=Look("4a4d45",.92)),
               (.010,-.078,.004),(-14,-10,-15),far=(380,420,110),tube_sight=Sight(.0100,.2200,mark=TUBE))


def launchers():
    """The launcher of each army. The Chinese makes have a file of their own."""
    import missiles_chinese
    return {"us":STINGER,"russia":IGLA,"china":missiles_chinese.QW2,"rebels":missiles_chinese.FN6}


def pieces(army):
    """The three pieces of this army's launcher, for its ordinary sheet."""
    from people import ARMIES
    own = launchers()[army]
    name,looks = ARMIES[army][0]+" Missile",{**LOOKS,**own.looks}
    return [Piece(name,own.grip,*own.boxes[0],.0011,2600,own.far[0],1.15,.005,looks=looks),
            Piece(name+" magazine",own.tube,*own.boxes[1],.0015,1500,own.far[1],.75,.006,looks=looks,trim=arms.muzzle(own.muzzle,own.radius)),
            Piece(name+" caps",own.caps,*own.boxes[2],.0014,700,own.far[2],.9,.006,looks=looks)]
