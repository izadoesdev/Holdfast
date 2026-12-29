"""QW-2 and FN-6, on the same shoulder and gloves as the other launchers.

Side profiles and the FN's square nose from Air Power Australia:
https://www.ausairpower.net/APA-PLA-Div-ADS.html
The QW's harness, bottle, face of the cover and sight on the display gun:
https://commons.wikimedia.org/wiki/File:QW-2_MANPADS_of_Bangladesh_Army.jpg
"""
import numpy as np

from arms import mm, pin
from launchers import band, handset
from missiles import AXIS, Missile, sling
from sights import NONE, Sight
from soldier import Look, ellipsoid, plate, rod, slab, turned


def casing(c,front,back,r,collars):
    """The same open end has to read as a dark hole when the tube is discarded."""
    band(c,AXIS,front,back,.045,"tube")
    band(c,AXIS,front,front+.044,r,"receiver")
    band(c,AXIS,back-.043,back,.051,"receiver")
    for z in collars:
        band(c,AXIS,z-.009,z+.009,.048,"receiver")
    for z,d in ((front,1),(back,-1)):
        c.cut(rod(c.p,(0,AXIS,z-d*.009),(0,AXIS,z+d*.019),.037),material="soot")
        if not c.plain:
            band(c,AXIS,z+d*.004,z+d*.008,r+.001 if d>0 else .052,"park")


def covers(c,front,back,square):
    """Padded covers, including a handle to pull the front one off."""
    p = c.p
    band(c,AXIS,back-.021,back+.016,.056,"cap")
    band(c,AXIS,back-.017,back-.009,.059,"black")
    if square:
        c.add(slab(p,(0,AXIS,front),(.073,.073,.025),.011),"cap")
        c.add(slab(p,(0,AXIS,front-.021),(.067,.067,.007),.005),"receiver")
    else:
        band(c,AXIS,front-.019,front+.018,.063,"cap")
        band(c,AXIS,front-.008,front+.004,.066,"black")
        band(c,AXIS,front-.026,front-.014,.054,"receiver")
    for side in (-1,1):
        c.add(slab(p,(.040*side,AXIS,front-.034),(.007,.012,.014),.003),"black")
    c.add(slab(p,(0,AXIS,front-.047),(.047,.012,.005),.003),"black")


def stock(c):
    handset(c,"grip")
    # Smooth underside of the fore-end where the open palm supports it.
    c.add(slab(c.p,(0,.053,-.129),(.027,.016,.154),.008),"receiver")
    c.add(slab(c.p,(-.006,.047,-.240),(.028,.009,.045),.006),"grip")
    c.add(slab(c.p,(0,.030,-.033),(.022,.022,.060),.005),"park")
    if not c.plain:
        for z in (-.067,-.013,.016):
            pin(c,z,.036,.004,.023,"steel")


# QW-2, 1.645 m overall, 18.4 kg in the complete system.
# https://en.wikipedia.org/wiki/QW-2_(missile)#Specifications
Q_FRONT,Q_BACK = -.439,1.139
Q_EYE = (-.082,.159,.058)


def qw_grip(c):
    p = c.p
    stock(c)
    # The roughly trapezoidal electronics box behind the pistol grip.
    c.add(plate(p,mm((16,58),(202,58),(168,-28),(66,-28),(24,6)),.032,.006),"receiver")
    c.add(slab(p,(0,.052,.110),(.029,.010,.092),.004),"park")
    # Round reservoir under the forward end with its narrower metal jacket.
    c.add(rod(p,(0,.018,-.334),(0,.044,-.272),.017,.020),"receiver")
    c.add(ellipsoid(p,(0,.012,-.334),(.047,.047,.049)),"black")
    band(c,.012,-.434,-.361,.030,"tube")
    band(c,.012,-.381,-.367,.034,"park")
    band(c,.012,-.434,-.425,.031,"receiver")
    band(c,.012,-.338,-.332,.048,"park")
    # Short telescope above the clamp and a small upright backup sight.
    c.add(slab(p,(-.048,.091,-.059),(.014,.051,.024),.005),"receiver")
    c.add(rod(p,(-.046,.126,-.060),(-.082,.148,-.060),.018),"park")
    x,y,z = Q_EYE
    band(c,y,-.178,z,.015,"sight",x=x)
    for lo,hi,r,mat in ((-.181,-.155,.019,"park"),(-.110,-.085,.018,"black"),
                        (-.068,-.036,.020,"receiver"),(.025,z,.020,"rubber")):
        band(c,y,lo,hi,r,mat,x=x)
    c.add(slab(p,(x,.188,-.003),(.005,.021,.007),.003),"steel")
    band(c,.211,-.010,.004,.014,"park",x=x)
    c.cut(rod(p,(x,.211,-.014),(x,.211,.010),.008))
    if not c.plain:
        for at in (-.181,z):
            c.cut(rod(p,(x,y,at-.004),(x,y,at+.004),.013),material="window")
        pin(c,.157,.025,.010,.034,"black")
        for z in (.117,.129,.141):
            for y in (.011,.022,.033):
                pin(c,z,y,.0026,.032,"soot")
        c.add(rod(p,(-.053,.091,-.059),(-.073,.091,-.059),.012),"steel")


def qw_tube(c):
    casing(c,Q_FRONT,Q_BACK,.058,(-.333,-.177,-.025,.114,.389,.835,1.026))
    sling(c,.389,.835,True)
    band(c,AXIS,-.426,-.365,.057,"tube")
    c.add(slab(c.p,(-.046,.100,-.234),(.009,.021,.018),.004),"park")
    if not c.plain:
        for s in (-1,1):
            c.add(slab(c.p,(s*.044,.098,.183),(.002,.013,.033),.001),"receiver")
            c.add(slab(c.p,(s*.044,.126,-.054),(.004,.007,.068),.002),"receiver")


def qw_caps(c):
    covers(c,Q_FRONT,Q_BACK,False)


QW2 = Missile(qw_grip,qw_tube,qw_caps,Q_FRONT,Q_BACK,.058,
              (0,AXIS,0),(0,.055,-.137),Q_EYE,
              (((-.111,-.086,-.444),(.061,.232,.210)),
               ((-.070,-.104,-.451),(.108,.170,1.150)),
               ((-.074,.026,-.499),(.074,.174,1.163))),
              dict(tube=Look("535637",.54,.15),receiver=Look("45452c",.50,.21),
                   grip=Look("383727",.74),sight=Look("353427",.47,.36),
                   sling=Look("44482b",.9),cordura=Look("505437",.91)),cheek=(-14,-14,8),wrist=8,
              sight=Sight(.0125,.2420,mark=NONE))


# The FN-6 round is 1.495 m. Allow the nose and end collars of the
# 17 kg system another 80 mm, estimated from the side photograph.
F_FRONT,F_BACK = -.357,1.218
F_EYE = (-.092,.149,.046)


def fn_grip(c):
    p = c.p
    stock(c)
    # Broad triangular grip stock. The power unit hangs down in front of the hand.
    c.add(plate(p,mm((-188,54),(69,54),(49,-1),(19,-8),(-61,8),(-94,21),(-173,30)),.032,.006),"receiver")
    c.add(slab(p,(0,.049,-.294),(.028,.013,.038),.005),"receiver")
    c.add(rod(p,(0,-.047,-.311),(0,.047,-.311),.039,edge=.004),"bottle")
    c.add(rod(p,(0,-.049,-.311),(0,-.039,-.311),.037),"park")
    c.add(rod(p,(0,-.102,-.311),(0,-.045,-.311),.009),"steel")
    c.add(rod(p,(0,-.092,-.311),(0,-.075,-.311),.014),"black")
    c.add(slab(p,(0,.008,.059),(.015,.025,.008),.003,turned("x",-10)),"park")
    # Offset sight runs down the left side, between two flat open frames.
    x,y,z = F_EYE
    c.add(slab(p,(-.049,.067,-.095),(.022,.019,.078),.005),"receiver")
    c.add(slab(p,(-.071,.105,-.091),(.012,.043,.030),.004),"sight")
    band(c,y,-.237,z,.016,"sight",x=x)
    band(c,y,-.244,-.206,.021,"park",x=x)
    band(c,y,.013,z,.022,"black",x=x)
    for at in (-.206,.006):
        rim = slab(p,(x,y,at),(.034,.035,.006),.004)
        c.add(np.maximum(rim,-slab(p,(x,y,at),(.028,.029,.012),.003)),"receiver")
        c.add(slab(p,(x,y-.024,at),(.007,.011,.006),.002),"park")
    if not c.plain:
        for at in (-.244,z):
            c.cut(rod(p,(x,y,at-.005),(x,y,at+.005),.014),material="window")
        for at in (-.115,.034):
            pin(c,at,.032,.006,.032)
        for n in range(5):
            c.add(slab(p,(0,.035,-.083+n*.012),(.033,.007,.0018),.001),"park")
        c.add(rod(p,(-.015,-.078,-.311),(.025,-.078,-.311),.005),"steel")


def fn_tube(c):
    p = c.p
    casing(c,F_FRONT,F_BACK,.053,(-.218,.059,.389,.929,1.14))
    # Square front collar, circular dark opening, four diagonal stiffeners.
    c.add(slab(p,(0,AXIS,F_FRONT+.065),(.059,.060,.034),.005),"receiver")
    c.add(slab(p,(0,AXIS,F_FRONT+.032),(.068,.068,.009),.004),"bottle")
    c.cut(rod(p,(0,AXIS,F_FRONT-.010),(0,AXIS,F_FRONT+.035),.038),material="soot")
    for s in (-1,1):
        for t in (-1,1):
            c.add(rod(p,(s*.032,AXIS+t*.032,F_FRONT+.020),(s*.061,AXIS+t*.061,F_FRONT+.021),.005),"receiver")
    # A shallow raised seam along the top of the tube.
    c.add(slab(p,(0,.144,.431),(.010,.005,.606),.003),"receiver")
    sling(c,.389,.929)
    if not c.plain:
        for at in (.105,.119,.133):
            c.add(slab(p,(-.044,.106,at),(.0018,.009,.003),.001),"label")


def fn_caps(c):
    covers(c,F_FRONT,F_BACK,True)


FN6 = Missile(fn_grip,fn_tube,fn_caps,F_FRONT,F_BACK,.053,
              (0,AXIS,0),(0,.055,-.137),F_EYE,
              (((-.134,-.112,-.361),(.050,.192,.092)),
               ((-.078,-.104,-.369),(.108,.178,1.229)),
               ((-.081,.019,-.418),(.081,.181,1.244))),
              dict(tube=Look("626044",.56,.13),receiver=Look("46472f",.55,.20),
                   bottle=Look("827e61",.48,.25),grip=Look("454632",.74),
                   sight=Look("554f38",.54,.28),sling=Look("4b4831",.92),
                   cordura=Look("544e3b",.92)),cheek=(-2,-14,-5),
              sight=Sight(.0135,.3000,mark=NONE))
