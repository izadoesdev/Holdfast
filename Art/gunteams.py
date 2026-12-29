"""The gun teams' belt-fed machine guns, each at its real size.

The space of arms.py: Prop metres, muzzle to -Z, the fist closed at SEAT. All
outlines were read off level side photographs with the published length as the
scale. These receivers are longer than the reach between the soldier's hands.
A gun is drawn that much shorter between trigger and feed, and longer in front
of the feed, so that its overall length stays the real one.
"""
from math import pi, radians

import numpy as np

import arms
from arms import Bipod, Feed, UP, Weapon, muzzle, pin, pistol_grip, rail, rounds, shift
from sights import CROSS, POSTS, Sight
from soldier import Clay, Look, Piece, capsule, ellipsoid, noise, path, plate, polygon, rod, slab, turned

# How high each bore lies over the hand.
M240,PK,QJY = .074,.060,.070


def photo(fist,bore,scale,way,height,*spans):
    """Reads points off a level side photograph. `fist` and `bore` are the pixels
    where the fist closes and where the bore runs, `scale` pixels to the metre,
    and `way` is 1 when the muzzle points right. `spans` pairs true distances
    along the gun with the place each one gets here."""
    true,drawn = np.transpose(spans)
    def at(px,py):
        return float(np.interp(arms.SEAT[1]-way*(px-fist)/scale,true,drawn)),height+(bore-py)/scale
    return at


def rounded(u,v,e):
    """The solid inside two distances, its edge rounded to `e`."""
    u,v = u+e,v+e
    return np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-e


def rivets(c,x,r,points,material="steel"):
    """Round heads on both sides of a receiver."""
    if c.plain:
        return
    side = np.stack((np.abs(c.x),c.y,c.z),1)
    for z,y in points:
        c.add(ellipsoid(side,(x,y,z),(.0017,r,r)),material)


def row(z,first,pitch,count):
    """Distance along the gun to the nearest of a row of holes or teeth."""
    return z-first-np.clip(np.round((z-first)/pitch),0,count-1)*pitch


# ------------------------------------------------------------------- M240B

MAG = photo(2680,458,2736,-1,M240,(-.9467,-.9800),(-.2739,-.2206),(-.1832,-.1300),(-.0527,-.0527),(.0405,.0400),(.2861,.2520))


def m145(c,z,y):
    """The M145 sight: 3.4 power in ribbed rubber armour, hinged on a deep mount
    that carries its range drum."""
    p,b = c.p,y+.0400
    out = np.hypot(c.x,c.y-b)
    c.add(rod(p,(0,b,z-.0760),(0,b,z-.0420),.0262,edge=.0024),"rubber")
    c.add(rod(p,(0,b,z-.0440),(0,b,z+.0060),.0240,.0218),"rubber",.001)
    c.add(slab(p,(0,b+.0015,z+.0160),(.0225,.0238,.0190),.0080),"rubber",.003)
    c.add(rod(p,(0,b,z+.0300),(0,b,z+.0640),.0192),"rubber",.002)
    c.add(rod(p,(0,b,z+.0600),(0,b,z+.0840),.0200,.0232,.0018),"rubber")
    c.add(rod(p,(.0190,b,z+.0160),(.0335,b,z+.0160),.0122,edge=.0014),"sight")
    # The hinge block under the objective, the arm, and the drum behind it.
    c.add(slab(p,(0,y+.0105,z-.0360),(.0232,.0128,.0185),.0022),"sight")
    c.add(slab(p,(0,y+.0075,z+.0080),(.0168,.0085,.0500),.0020),"sight",.001)
    c.add(slab(p,(0,b-.0230,z+.0160),(.0110,.0110,.0130),.0030),"sight",.003)
    c.add(rod(p,(-.0235,y+.0135,z+.0420),(.0235,y+.0135,z+.0420),.0098,edge=.0012),"sight")
    if c.plain:
        return c
    c.cut(rod(p,(0,b,z-.0840),(0,b,z-.0640),.0205),.0010,"lens")
    c.cut(rod(p,(0,b,z+.0760),(0,b,z+.0920),.0168),.0008,"lens")
    # Ribs along the armour, broad grooves round it.
    spin = np.arctan2(c.x,c.y-b)
    c.cut(np.maximum(np.maximum(np.abs((spin*18/2/pi)%1-.5)*.0078-.0014,np.abs(c.z-z+.0180)-.0180),np.maximum(np.abs(c.d)-.0014,out-.0275)))
    for at in (z-.0412,z+.0330,z+.0600):
        c.cut(np.maximum(np.maximum(np.abs(c.z-at)-.0009,np.abs(c.d)-.0012),np.abs(out-.0220)-.0055))
    for q,t,r in ((np.hypot(c.y-b,c.z-z-.0160),np.arctan2(c.z-z-.0160,c.y-b),.0122),(np.hypot(c.y-y-.0135,c.z-z-.0420),np.arctan2(c.z-z-.0420,c.y-y-.0135),.0098)):
        c.cut(np.maximum(np.maximum(np.abs((t*14/2/pi)%1-.5)*.0050-.0010,np.abs(q-r)-.0010),.0245-np.abs(c.x) if r>.01 else .0175-np.abs(c.x)))
    # Bolts through the mount and the notch on top for a quick look.
    for at in (z-.0360,z-.0080):
        pin(c,at,y+.0045,.0042,.0232 if at<z-.02 else .0168,"steel",.0022)
    c.add(slab(p,(0,b+.0255,z+.0160),(.0040,.0028,.0120),.0010),"rubber",.001)
    return c


def m240b(c):
    """M240B: FN's MAG with the heat shield, rails and buffered stock of the U.S.
    infantry, 1,232 mm long."""
    P,p,B = MAG,c.p,M240
    ax,gas = np.abs(c.x),B-.0382
    out = np.hypot(c.x,c.y-B)
    at = lambda u:P(u,0)[0]
    # Barrel: flash hider, the band of the front sight, the gas collar, the nut.
    c.add(rod(p,(0,B,-.9800),(0,B,-.8880),.0106,edge=.0016),"black")
    c.add(rod(p,(0,B,-.8900),(0,B,-.8770),.0106,.0132),"black")
    c.add(rod(p,(0,B,-.8780),(0,B,-.8570),.0132),"black")
    c.add(rod(p,(0,B,-.8608),(0,B,-.8298),.0138,edge=.0010),"black")
    c.add(rod(p,(0,B,-.8320),(0,B,-.6990),.0117),"black")
    c.add(rod(p,(0,B,-.7040),(0,B,-.6269),.0154,edge=.0012),"black")
    c.add(rod(p,(0,B,-.6290),(0,B,-.3500),.0141),"black")
    c.add(rod(p,(0,B,at(1637)),(0,B,-.3100),.0177,edge=.0015),"black")
    c.add(plate(p,[(-.8608,B),(-.8608,.1076),(-.8298,.1076),(-.8298,B)],.0112,.0015),"black",.001)
    ears = plate(p,[(-.8579,.1050),(-.8579,.1255),(-.8553,.1300),(-.8500,.1316),(-.8440,.1313),(-.8385,.1290),(-.8352,.1230),(-.8352,.1050)],.0096,.0012)
    c.add(ears,"black")
    c.add(plate(p,[(-.6310,B),(-.6325,.1060),(-.6660,.1130),(-.6800,.0970),(-.6800,B)],.0118,.0018),"black",.001)
    # Gas plug, the block it sits in, and the bipod's head. Its legs are a piece
    # of their own.
    c.add(slab(p,(0,.0560,-.6620),(.0088,.0130,.0140),.0030),"black",.002)
    c.add(rod(p,(0,gas,-.7350),(0,gas,-.7150),.0168,edge=.0015),"black")
    c.add(rod(p,(0,gas,-.7160),(0,gas,-.6460),.0120),"black")
    c.add(rod(p,(0,gas,-.6800),(0,gas,-.6620),.0150,edge=.0010),"black")
    c.add(slab(p,(0,.0367,-.6372),(.0205,.0219,.0146),.0040),"black",.001)
    c.add(plate(p,[P(1000,540),P(1005,470),P(1015,463),P(1055,463),P(1060,475),P(1060,540)],.0165,.0015),"black")
    c.add(plate(p,[P(917,698),P(917,650),P(930,630),P(950,621),P(985,621),P(1005,631),P(1015,652),P(1015,698)],.0200,.0040),"black",.001)
    c.add(rod(p,(0,gas,-.6250),(0,gas,-.4000),.0126),"black")
    # Fore-end: a slotted box round the gas tube with a rail on three sides.
    c.add(plate(p,[(-.5584,.0170),(-.5540,.0140),(-.4103,.0140),(-.4103,.0620),(-.5584,.0620)],.0225,.0030),"receiver")
    fore = Clay(shift(p,y=.0510),c.plain)
    for angle,top in ((-90,.0322),(90,.0322),(180,.0425)):
        rail(fore,top,-.5520,-.4170,"receiver",turn=turned("z",angle))
    c.add(fore.d,"receiver")
    # The heat shield bent over the barrel.
    z0,z1,r = at(1054),at(1678),.0125
    arch = lambda g:rounded(ax-.0228+g,c.y-.1064+g,r)
    c.add(np.maximum(np.maximum(arch(0),.0680-c.y),np.abs(c.z-(z0+z1)/2)-(z1-z0)/2),"black")
    # Receiver: the housing of the gas tube in front, the trunnion, the body.
    c.add(plate(p,[P(1518,503),P(1800,503),P(1830,600),P(1800,618),P(1518,618)],.0232,.0020),"receiver")
    c.add(plate(p,[P(1735,520),P(1735,432),P(1778,424),P(1778,384),P(1840,348),P(1955,346),P(1955,404),P(2838,402),P(2846,412),P(2846,604),P(1800,604)],.0256,.0018),"receiver")
    # Bushing for the tripod. The real one lies where the hand is.
    c.add(rod(p,(-.0300,.0165,-.3420),(.0300,.0165,-.3420),.0146,edge=.0014),"receiver",.001)
    c.add(slab(p,(0,.0220,-.3420),(.0215,.0120,.0170),.0040),"receiver",.003)
    # Feed cover under its rail, the rear sight folded on its base.
    c.add(plate(p,[P(1945,404),P(1945,350),P(2050,339),P(2240,336),P(2295,351),P(2605,345),P(2605,404)],.0232,.0030),"receiver",.0008)
    rail(c,.1262,at(2040),at(2590),"receiver")
    c.add(plate(p,[P(2598,421),P(2598,372),P(2622,362),P(2800,374),P(2806,421)],.0268,.0016),"receiver")
    c.add(plate(p,[P(2590,370),P(2578,340),P(2590,330),P(2738,326),P(2745,300),P(2756,298),P(2786,300),P(2790,312),P(2785,372)],.0120,.0014),"black",.001)
    # Feed tray: a bright lip on the left for the belt.
    c.add(np.maximum(slab(p,(0,.0755,-.1755),(.0345,.0125,.0440),.0024),c.x),"park",.0008)
    # Ammunition hanger under the receiver.
    c.add(plate(p,[(-.2160,.0260),(-.2160,.0110),(-.2060,.0000),(-.1420,.0000),(-.1360,.0110),(-.1360,.0260)],.0215,.0020),"black")
    # Charging handle on its slide along the right side.
    c.add(slab(p,(.0262,.0498,-.1400),(.0034,.0078,.0680),.0018),"black")
    c.add(rod(p,(.0290,.0502,-.1060),(.0500,.0492,-.0700),.0078,edge=.0010),"steel",.001)
    # Carrying handle swung down along the right side of the cover.
    grip = np.interp(c.z,(at(1697),at(1720),at(1760),at(1840),at(1900),at(1948)),(.0150,.0118,.0128,.0152,.0128,.0140))
    a = np.array((.0355,.1160,at(1660)))
    c.add(np.maximum(np.maximum((np.hypot(c.x-a[0],c.y-a[1])-grip)*.9,a[2]-c.z),c.z-at(1948)),"grip",.0010)
    c.add(rod(p,a-(0,0,.0060),a+(0,0,.0060),.0198,edge=.0020),"grip",.0010)
    c.add(plate(p,[(-.3750,.0880),(-.3560,.0860),(-.3420,.1100),(-.3420,.1210),(-.3520,.1230),(-.3620,.1180)],.0030,.0012,.0245),"black")
    # Grip and trigger group.
    c.add(plate(p,[P(2432,598),P(2800,598),P(2800,612),P(2768,640),P(2742,662),P(2700,650),P(2560,650),P(2530,628),P(2492,655),P(2462,640),P(2446,610)],.0150,.0020),"receiver",.001)
    line = [P(*q) for q in ((2560,612),(2700,612),(2722,640),(2728,680),(2726,702),(2790,832),(2792,898),(2784,916),(2768,922),(2692,922),(2679,914),(2676,890),(2684,872),(2620,752),(2612,692),(2600,655),(2566,640))]
    pistol_grip(c,line,.0152,"grip",False)
    c.add(path(p,[(0,*P(*q)[::-1]) for q in ((2562,640),(2566,672),(2562,712),(2546,748))],(.0036,.0033,.0029,.0023)),"steel")
    c.add(path(p*np.array((.45,1,1)),[(0,*P(*q)[::-1]) for q in ((2456,612),(2458,725),(2484,758),(2598,758),(2622,738))],[.0040]*5,.002),"receiver")
    # Stock: a black moulding, slim at the wrist, with a loop at the heel.
    line = [P(*q) for q in ((2838,382),(2862,382),(2900,410),(2960,448),(3040,480),(3120,490),(3200,486),(3290,467),(3360,436),(3410,433),(3436,420),(3452,394),(3470,377),(3490,374),(3510,388),(3512,414),
                            (3498,440),(3480,470),(3464,520),(3452,600),(3442,690),(3434,738),(3426,748),(3390,748),(3300,737),(3122,713),(3096,692),(3086,668),(3074,640),(3050,623),(3010,614),(2960,615),(2900,620),(2838,616))]
    half = np.interp(c.z,(.040,.075,.130,.185,.245),(.0250,.0205,.0165,.0205,.0222))
    half = half-np.clip(c.y-.0830,0,.02)*.55*np.clip((c.z-.20)/.02,0,1)
    butt = rounded(polygon(c.z,c.y,line),ax-half,.0070)
    c.add(butt,"polymer",.0010)
    m145(c,-.1170,.1262)
    if c.plain:
        return c
    # Muzzle: six long slots, the crown, and the post between its ears.
    spin = np.arctan2(c.x,c.y-B)
    c.cut(rod(p,(0,B,-.985),(0,B,-.958),.0062),material="soot")
    c.cut(np.maximum(np.maximum(np.abs((spin*6/2/pi)%1-.5)*.0111-.0021,.0058-out),np.abs(c.z+.9290)-.0400),material="soot")
    c.cut(np.maximum(np.abs(c.z+.8590)-.0007,np.abs(c.d)-.0012))
    c.cut(np.maximum(ears-.004,np.maximum(ax-.0062,.1090-c.y)))
    c.add(rod(p,(0,.1060,-.8465),(0,.1260,-.8465),.0013),"steel")
    pin(c,-.8465,.1006,.0044,.0112,"steel",.0008)
    c.cut(np.maximum(np.hypot(c.z+.8400,c.y-.0915)-.0022,.0088-ax),material="soot")
    # Knurled plug with its clicks, clamp bolt, the split of the bipod's head.
    turn,far = np.arctan2(c.x,c.y-gas),np.hypot(c.x,c.y-gas)
    c.cut(np.maximum(np.maximum(np.abs((turn*20/2/pi)%1-.5)*.0052-.0010,np.abs(far-.0168)-.0012),np.abs(c.z+.7250)-.0075))
    c.cut(rod(p,(0,gas,-.742),(0,gas,-.727),.0070),material="soot")
    for z in (-.7000,-.6890):
        c.cut(np.maximum(np.abs(c.z-z)-.0010,np.abs(far-.0120)-.0010))
    pin(c,*P(1035,515),.0066,.0165,"steel",.0016)
    c.cut(np.maximum(np.maximum(np.abs(c.x)-.0010,np.abs(c.z+.6393)-.0230),np.abs(c.y+.0040)-.0110))
    pin(c,*P(966,660),.0105,.0200,"black",.0010)
    # Fore-end: oblong slots in its sides, bolts through the rails.
    for y,first,count in ((.0345,-.5300,3),(.0250,-.5090,2)):
        c.cut(np.maximum(np.hypot(np.maximum(np.abs(row(c.z,first,.0450,count))-.0130,0),c.y-y)-.0026,.0165-ax),material="soot")
    for z in (-.5380,-.4300):
        pin(c,z,.0510,.0036,.0290,"steel",.0012)
    # Heat shield: hollow, two rows of round holes, a rim at the front.
    c.cut(np.maximum(np.maximum(np.maximum(arch(.0022),.0152-out),z0-.004-c.z),c.z-z1+.0030)+np.maximum(0,.0660-c.y)*9,material="soot")
    c.cut(np.maximum(np.hypot(row(c.z,z0+.0140,.0209,12),c.y-.0885)-.0052,np.abs(ax-.0228)-.0060),material="soot")
    c.cut(np.maximum(np.hypot(row(c.z,z0+.0245,.0209,11),ax-.0088)-.0046,np.abs(c.y-.1064)-.0060),material="soot")
    c.coat(np.maximum(np.maximum(np.abs(c.z-z0-.0018)-.0018,np.abs(arch(0))-.0030),.0680-c.y),.0014,"black",.0008)
    # Barrel latch with its spring button on the left.
    c.add(np.maximum(slab(p,(-.0262,*P(1756,488)[::-1]),(.0030,.0150,.0034),.0012),c.x),"black")
    z,y = P(1764,552)
    c.add(rod(p,(-.0320,y,z),(0,y,z),.0076,edge=.0014),"black")
    c.cut(np.maximum(np.maximum(np.abs(((c.x+.0320)/.0030)%1-.5)*.0030-.0006,np.abs(np.hypot(c.y-y,c.z-z)-.0076)-.0009),c.x+.0262))
    # Seams of the pressed sides and the rows of rivets that hold them.
    c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,562)[1])-.0006,.0244-ax),np.abs(c.z-(at(1800)+at(2800))/2)-(at(2800)-at(1800))/2))
    c.cut(np.maximum(np.maximum(np.abs(c.z-at(2796))-.0008,.0244-ax),np.abs(c.y-.0560)-.0280))
    c.cut(np.maximum(np.maximum(np.abs(np.maximum(np.abs(c.z+.2020)-.0510,np.abs(c.y-.0640)-.0260))-.0006,.0246-ax),c.x))
    rivets(c,.0256,.0031,[P(*q) for q in ((1856,388),(1856,510),(1912,450),(1912,480),(2224,480),(2385,512),(2468,512),(2552,512),(2635,512),(2735,512),(1944,577),(2064,577),(2184,577),(2303,576),(2420,576),(2540,576),(2655,576),(2772,576))])
    rivets(c,.0232,.0031,[P(*q) for q in ((1538,519),(1626,519),(1713,519),(1690,604),(1631,604))])
    rivets(c,.0268,.0031,[P(*q) for q in ((2614,407),(2668,407),(2706,407),(2782,407))])
    pin(c,*P(2302,514),.0084,.0256,"black",.0012)
    c.cut(np.maximum(np.maximum(np.abs(c.z-at(1560))-.0072,np.abs(c.y-P(0,604)[1])-.0012),.0215-ax),material="soot")
    c.cut(rod(p,(-.0310,.0165,-.3420),(.0310,.0165,-.3420),.0072)+np.maximum(0,.0240-ax)*9,material="soot")
    # Feed: the mouth on the left, the link port on the right, the cover's catch.
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1755)-.0370,np.abs(c.y-.0890)-.0080),c.x+.0100),material="soot")
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1755)-.0230,np.abs(c.y-.0900)-.0070),.0160-c.x),material="soot")
    c.add(np.maximum(slab(p,(.0262,.0820,-.1755),(.0040,.0024,.0240),.0010),-c.x),"park")
    c.add(slab(p,(0,.1075,at(1925)),(.0270,.0028,.0060),.0012),"steel")
    c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,372)[1])-.0007,.0222-ax),np.abs(c.z+.1000)-.0550))
    # Sight leaf with its slide, and the two ears it folds between.
    c.cut(np.maximum(np.maximum(np.abs(c.x)-.0062,.1195-c.y),np.abs(c.z-at(2660))-.0220))
    c.add(slab(p,(0,.1200,at(2664)),(.0052,.0020,.0215),.0008),"steel")
    c.add(slab(p,(0,.1210,at(2700)),(.0092,.0032,.0050),.0010),"black")
    # Charging handle: its hollow end, the guide above it and the guide's humps.
    c.cut(rod(p,(.0400,.0497,-.0872),(.0520,.0491,-.0666),.0052),material="soot")
    c.add(slab(p,(.0258,.0612,-.1400),(.0022,.0022,.0700),.0010),"receiver")
    for z in np.linspace(-.2000,-.0800,7):
        c.add(rod(p,(0,.0640,z),(.0276,.0640,z),.0052,edge=.0006)+np.maximum(0,.0590-c.y)*9,"receiver")
        c.add(ellipsoid(p,(.0276,.0640,z),(.0016,.0030,.0030)),"steel")
    # Handle: the slot in its arm and the seam of the grip.
    pin(c,-.3500,.1150,.0052,.0275,"steel",.0008)
    c.cut(np.maximum(np.abs(np.hypot(c.x-a[0],c.y-a[1])-.0150)-.0006,np.abs(c.z-a[2]+.0060)-.0008))
    # Trigger housing: the hollow pin the tripod takes, the safety, two screws.
    z,y = P(2510,630)
    c.add(rod(p,(-.0165,y,z),(.0165,y,z),.0068),"steel")
    c.cut(rod(p,(-.0180,y,z),(.0180,y,z),.0046)+np.maximum(0,.0120-ax)*9,material="soot")
    pin(c,*P(2745,634),.0040,.0155,"steel",.0012)
    pin(c,*P(2690,642),.0070,.0152,"black",.0014)
    for q in ((2680,714),(2748,840)):
        pin(c,*P(*q),.0042,.0150,"steel",.0004)
        c.cut(np.maximum(np.maximum(np.abs(c.y-P(*q)[1]-.4*(c.z-P(*q)[0]))-.0006,np.hypot(c.z-P(*q)[0],c.y-P(*q)[1])-.0040),.0146-ax))
    # Grip: fine ribs across its sides.
    edge = polygon(c.z,c.y,[P(*q) for q in ((2606,625),(2706,625),(2712,700),(2776,834),(2778,908),(2700,908),(2700,880),(2640,752))])
    c.cut(np.maximum(np.maximum(np.abs(((c.y+.12*c.z)/.0036)%1-.5)*.0036-.0007,edge),.0144-ax))
    # Stock: the collar in front, five deep flutes, the hollow over the toe, the
    # serrated pad and the sling's hole.
    c.cut(np.maximum(np.abs(c.z-at(2852))-.0008,np.abs(c.d)-.0014))
    q = c.z+.10*(c.y-.0300)
    for u in (3270,3305,3340,3374,3408):
        c.cut(capsule(np.stack((ax,c.y,q),1),(.0232,.0350,at(u)),(.0232,-.0060,at(u)),.0034),.0010)
    c.cut(plate(p,[P(3106,684),P(3250,632),P(3246,690),P(3130,700)],.05,.003)+np.maximum(0,.0168-ax)*3,.0015)
    pad = np.interp(c.y,(-.032,.022,.070,.085),(at(3426),at(3436),at(3452),at(3476)))
    c.cut(np.maximum(np.abs(c.z-pad+.0040)-.0007,np.abs(c.d)-.0012))
    c.cut(np.maximum(np.maximum(np.abs((c.y/.0070)%1-.5)*.0070-.0012,pad+.0050-c.z),np.maximum(np.abs(c.d)-.0016,c.y-.0820)))
    z,y = P(3480,404)
    c.cut(rod(p,(-.03,y,z),(.03,y,z),.0045),.0010)
    return c


def m240_leg(c):
    """The right leg of its bipod folded back: a pressed channel with a strip
    riveted down its face, wider towards a curved shoe."""
    p = c.p
    c.add(plate(p,[(-.0080,.0075),(-.0080,-.0075),(.0150,-.0085),(.2160,-.0155),(.2280,-.0155),(.2280,.0155),(.2160,.0155),(.0150,.0085)],.0060,.0018),"black")
    c.add(plate(p,[(.2130,-.0285),(.2180,-.0300),(.2330,-.0240),(.2420,-.0120),(.2450,.0000),(.2420,.0120),(.2330,.0240),(.2180,.0300),(.2130,.0285),(.2210,.0150),(.2230,.0000),(.2210,-.0150)],.0105,.0018),"black",.001)
    if c.plain:
        return c
    c.cut(plate(p,[(.0220,-.0058),(.2080,-.0122),(.2080,.0122),(.0220,.0058)],.0052,.0010,-.0052))
    c.add(slab(p,(.0066,0,.0650),(.0016,.0036,.0540),.0008),"steel")
    for z in np.arange(.0190,.1150,.0225):
        c.add(ellipsoid(p,(.0082,0,z),(.0012,.0024,.0024)),"steel")
    c.add(rod(p,(-.0076,0,0),(.0076,0,0),.0045),"steel")
    pin(c,.2080,0,.0036,.0060,"steel",.0010)
    c.cut(np.maximum(np.abs(c.z-.2160)-.0005,np.maximum(np.abs(c.d)-.0008,np.abs(c.y)-.0150)))
    return c


def m240_belt(c):
    """A hundred rounds in the soft pouch the M250's gunner also carries."""
    return arms.soft_pouch(c,[(-.0230,.0890),(-.0370,.0882),(-.0472,.0790),(-.0508,.0540),(-.0500,.0220),(-.0448,-.0030),(-.0345,-.0150)])


# ------------------------------------------------------------ PKM and Pecheneg

# A Soviet PKM from its right (U.S. Army, DD-ST-85-01257). The Pecheneg is the
# same gun behind a barrel of its own, 37 mm shorter.
REACH = (-.2656,-.2130),(-.1905,-.1380),(-.0794,-.0794),(.0202,.0202),(.2986,.2520)
PKM = photo(162,270.4,3061,1,PK,(-.8932,-.9400),*REACH)
PKP = photo(162,270.4,3061,1,PK,(-.8562,-.9030),*REACH)


def pk_body(c,P,stock,hard):
    """What both share: the riveted receiver with its belt from the right, the
    gas housing, the grip and the skeleton stock."""
    from kit import strap
    p,ax = c.p,np.abs(c.x)
    S = lambda x,y:P(2.2857*x-1120,2.2857*y-400)        # The crop of the stock.
    side = np.stack((ax,c.y,c.z),1)
    line = [S(*q) for q in ((137,266),(141,259),(150,258),(165,277),(405,277),(428,284),(452,293),(522,293),(522,352),(430,353),(412,358),(393,376),(368,427),(358,434),(337,434),
                            (326,427),(308,409),(290,406),(232,406),(212,409),(196,419),(182,434),(172,437),(140,437))]
    half = np.interp(c.z,(.020,.060,.130,.250),(.0166,.0164,.0188,.0200))
    butt = rounded(polygon(c.z,c.y,line),ax-half,.0075)
    c.add(butt,stock)
    c.add(np.maximum(butt-.0009,S(149,0)[0]-c.z),"black")
    c.cut(plate(p,[S(*q) for q in ((203,335),(206,320),(214,309),(232,303),(345,303),(360,309),(365,325),(360,340),(345,356),(322,363),(222,363),(208,354))],.05,.001),.0070)
    # Receiver, wider at the feed, under its pressed cover.
    c.add(plate(p,[P(45,266),P(560,250),P(700,246),P(700,406),P(45,405)],.0192,.0016),"receiver")
    c.add(plate(p,[P(640,246),P(1140,238),P(1140,408),P(640,406)],.0222,.0030),"receiver",.0010)
    line = [P(*q) for q in ((56,272),(59,238),(76,196),(130,163),(480,162),(528,130),(955,122),(985,148),(996,230),(996,272))]
    cover = rounded(polygon(c.z,c.y,line),ax-np.interp(c.z,(P(700,0)[0],P(560,0)[0]),(.0226,.0186)),.0055)
    c.add(cover,"receiver",.0006)
    # The flap over the belt, standing open to the right.
    c.add(strap(p,((.0180,.1035,-.1755),(.0320,.0990,-.1755),(.0440,.0880,-.1755)),.0830,.0034,((.3,1,0),(.7,.75,0)),.0012),"receiver",.0010)
    c.add(capsule(p,(.0442,.0878,-.2160),(.0442,.0878,-.1350),.0025),"receiver",.0010)
    # Tangent sight: base, leaf, and the notch between its ears.
    c.add(plate(p,[P(266,168),P(270,134),P(300,128),P(480,122),P(480,168)],.0105,.0014),"black",.0008)
    c.add(plate(p,[P(486,130),P(489,92),P(498,80),P(521,80),P(527,132)],.0112,.0014),"black",.0008)
    # Trigger group with its grip.
    c.add(plate(p,[P(268,398),P(508,398),P(502,425),P(486,455),P(465,464),P(300,470),P(275,480)],.0140,.0020),"receiver",.0010)
    c.add(path(p,[(0,*P(*q)[::-1]) for q in ((343,468),(345,500),(356,524),(372,541))],(.0036,.0033,.0028,.0022)),"steel")
    c.add(path(p*np.array((.45,1,1)),[(0,*P(*q)[::-1]) for q in ((298,466),(299,520),(318,546),(345,552),(438,537),(461,516),(468,462))],[.0026]*7,.002),"black")
    line = [P(*q) for q in ((110,402),(118,450),(130,465),(128,490),(105,545),(80,605),(66,655),(66,698),(80,710),(128,728),(165,724),(177,712),(176,665),(190,625),(215,565),(243,508),(285,482),(290,402))]
    pistol_grip(c,line,.0150,hard,False)
    # Housing of the gas tube and the bushing a tripod takes it by.
    c.add(plate(p,[P(1100,322),P(1430,322),P(1446,334),P(1446,386),P(1430,398),P(1100,398)],.0152,.0026),"receiver",.0010)
    z,y = P(1234,353)
    c.add(rod(p,(-.0255,y,z),(.0205,y,z),.0062),"steel",.0006)
    # The rail its box hangs on, and the handle of the bolt on the right.
    c.add(plate(p,[P(712,400),P(880,400),P(862,446),P(890,456),P(890,474),P(705,474),P(705,456),P(735,446)],.0165,.0016),"receiver")
    c.add(slab(p,(.0265,.0432,-.1270),(.0062,.0044,.0115),.0022),"black",.001)
    if c.plain:
        return c
    # Cover: the rib pressed along each side, its hinge, rivets and seams.
    for a,b in (((152,216),(480,216)),((480,216),(604,181)),((152,178),(470,178))):
        c.add(capsule(side,(.0182,*P(*a)[::-1]),(.0182 if b[0]<500 else .0216,*P(*b)[::-1]),.0019),"receiver",.0016)
    c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,262)[1])-.0007,.0178-ax),np.abs(c.z+.1100)-.1250))
    c.cut(np.maximum(np.abs(c.z-P(532,0)[0])-.0006,np.maximum(np.abs(cover)-.0010,P(0,240)[1]-c.y)))
    for z in (-.2125,-.2195):
        c.add(ellipsoid(side,(.0100,P(0,126)[1]-.0010,z),(.0028,.0016,.0028)),"steel")
    pin(c,*P(972,210),.0034,.0226,"steel",.0012)
    # Belt mouth on the right, ejection port and its door on the left.
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1755)-.0400,np.abs(c.y-.0740)-.0105),.0060-c.x),material="soot")
    c.add(plate(p,[P(470,280),P(740,276),P(740,352),P(724,366),P(470,366)],.0040,.0016,-.0205),"receiver")
    c.cut(np.maximum(np.abs(polygon(c.z,c.y,[P(486,292),P(722,289),P(722,350),P(486,352)]))-.0006,c.x+.0236))
    c.add(np.maximum(capsule(p,(-.0232,P(0,272)[1],P(470,0)[0]),(-.0232,P(0,270)[1],P(752,0)[0]),.0018),c.x),"steel")
    c.cut(np.maximum(np.maximum(np.abs(np.hypot(np.maximum(np.abs(c.z+.2560)-.0120,0),c.y-P(0,325)[1])-.0062)-.0006,.0214-ax),c.x),.0004)
    c.add(plate(p,[P(560,140),P(880,140),P(880,206),P(868,216),P(572,216),P(560,206)],.0014,.0008,-.0228),"receiver",.0006)
    c.add(np.maximum(capsule(p,(-.0236,P(0,142)[1],P(570,0)[0]),(-.0236,P(0,142)[1],P(870,0)[0]),.0014),c.x),"steel")
    # Track of the bolt handle on the right, under its long rib.
    c.cut(np.maximum(np.maximum(np.abs(c.y-P(0,332)[1])-.0030,np.abs(c.z+.0640)-.0560),.0180-c.x),material="soot")
    c.add(np.maximum(capsule(p,(.0190,P(0,316)[1],P(152,0)[0]),(.0190,P(0,316)[1],P(588,0)[0]),.0014),-c.x),"steel",.0008)
    c.cut(slab(p,(.0300,.0432,-.1265),(.0050,.0016,.0080),.0010))
    rivets(c,.0192,.0033,[P(*q) for q in ((100,300),(100,384),(180,381),(320,381),(487,381),(170,296),(320,296),(487,296))])
    rivets(c,.0222,.0036,[P(*q) for q in ((720,384),(1078,282),(1085,384),(1012,384),(930,384))])
    # Sight leaf with its slide, two small wheels.
    c.add(plate(p,[P(292,130),P(300,125),P(498,108),P(498,116),P(300,133)],.0070,.0008),"steel")
    z,y = P(447,112)
    c.add(slab(p,(0,y,z),(.0098,.0040,.0046),.0010),"black")
    c.add(rod(p,(-.0130,y,z),(.0130,y,z),.0030),"steel")
    c.cut(np.maximum(np.maximum(ax-.0010,P(0,92)[1]-c.y),np.abs(c.z-P(508,0)[0])-.0100))
    for s in (-1,1):
        c.cut(np.maximum(np.abs(s*c.x-.0060)-.0022,np.maximum(P(0,100)[1]-c.y,np.abs(c.z-P(503,0)[0])-.0020)))
    # Trigger group: safety on the left, pins, the catch before the guard.
    c.add(rod(p,(-.0185,*P(318,436)[::-1]),(0,*P(318,436)[::-1]),.0052),"black")
    c.add(slab(p,(-.0180,P(0,436)[1],P(345,0)[0]),(.0016,.0030,.0095),.0012,turned("x",-12)),"black",.001)
    for q in ((420,432),(290,428)):
        pin(c,*P(*q),.0026,.0140,"steel",.0008)
    c.add(slab(p,(0,*P(482,506)[::-1]),(.0045,.0016,.0040),.0008),"black")
    # Grip: a sunk panel with ribs, the screw at its foot.
    edge = polygon(c.z,c.y,[P(*q) for q in ((160,498),(214,508),(196,560),(172,622),(160,672),(158,698),(92,684),(92,655),(106,610),(132,548))])
    c.cut(np.maximum(np.abs(edge)-.0007,.0146-ax))
    c.cut(np.maximum(np.maximum(np.abs(((c.z+.34*c.y)/.0046)%1-.5)*.0046-.0008,edge+.0016),.0144-ax))
    # Bushing, stock screws, the butt's hinged plate and its two bolts.
    z,y = P(1234,353)
    c.cut(rod(p,(-.0270,y,z),(.0220,y,z),.0040)+np.maximum(0,.0160-ax)*9,material="soot")
    c.cut(np.maximum(np.abs(c.z-P(1196,0)[0])-.0040,np.maximum(np.abs(c.y-P(0,345)[1])-.0052,.0144-ax)))
    for q in ((490,308),(490,338),(156,300),(156,405)):
        pin(c,*S(*q),.0034,.0170 if q[0]>400 else .0198,"steel",.0004)
    z,y = S(146,262)
    c.add(rod(p,(-.0130,y,z),(.0130,y,z),.0046),"steel")
    c.add(np.hypot(np.hypot(c.y-S(0,392)[1],c.z-S(232,0)[0])-.0110,c.x+.0215)-.0017,"steel")
    c.cut(np.maximum(np.maximum(np.abs((c.y/.0080)%1-.5)*.0080-.0010,S(141,0)[0]-c.z),np.abs(c.d)-.0010))
    return c


def pkm(c):
    """PKM: 7.62 x 54R from a belt on its right, 1,192 mm long, with a laminated
    stock and the handle that lifts out its barrel."""
    p,B = c.p,PK
    ax = np.abs(c.x)
    F = lambda x,y:PKM(1.2308*x+1120,1.2308*y)          # The crop of the barrel.
    at = lambda x:F(x,0)[0]
    gas = F(0,292.5)[1]
    pk_body(c,PKM,"wood","bakelite")
    c.add(rod(p,(0,B,at(1232)),(0,B,-.9400),.0084,edge=.0009),"black")
    c.add(rod(p,(0,B,at(740)),(0,B,at(1250)),.0077),"steel")
    c.add(rod(p,(0,B,at(20)),(0,B,at(705)),.0106),"steel")
    c.add(rod(p,(0,B,at(1172)),(0,B,at(1098)),.0112,edge=.0008),"black")
    c.add(rod(p,(0,B,at(1235)),(0,B,at(1170)),.0099,edge=.0008),"black")
    tower = plate(p,[F(1100,215),F(1104,190),F(1129,120),F(1133,76),F(1142,66),F(1160,66),F(1166,76),F(1169,215)],.0080,.0014)
    c.add(tower,"black",.001)
    c.cut(plate(p,[F(1114,181),F(1117,152),F(1125,138),F(1156,138),F(1161,146),F(1161,181)],.02,.0012),.001)
    # Gas block, plug and tube, and the yoke of the bipod on them.
    c.add(rod(p,(0,B,at(768)),(0,B,at(692)),.0136,edge=.0010),"black")
    c.add(plate(p,[F(588,268),F(690,262),F(702,236),F(768,238),F(752,262),F(736,317),F(588,317)],.0112,.0024),"black",.001)
    c.add(rod(p,(0,gas,at(620)),(0,gas,at(240)),.0072),"steel")
    c.add(slab(p,(0,*F(700,326)[::-1]),(.0040,.0050,.0028),.0010),"black")
    c.add(rod(p,(0,gas,at(607)),(0,gas,at(523)),.0112,edge=.0010),"black",.001)
    c.add(plate(p,[F(546,300),F(600,300),F(602,350),F(590,362),F(556,362),F(544,350)],.0060,.0020),"black",.002)
    # Its handle, two slips of wood on a steel arm, swung aside to the left.
    q = shift(p,y=B)@turned("z",30)
    H = lambda x,y:(PKM(x,0)[0],PKM(0,y)[1]-B)
    c.add(plate(q,[H(835,58),H(843,6),H(851,0),H(1085,38),H(1107,57),H(1100,76),H(1078,106)],.0108,.0042),"wood")
    c.add(plate(q,[H(1078,60),H(1112,66),H(1155,150),H(1218,205),H(1224,236),H(1200,262),H(1130,262),H(1122,215),H(1086,182)],.0042,.0014),"black",.0006)
    c.add(rod(p,(0,B,PKM(1226,0)[0]),(0,B,PKM(1140,0)[0]),.0142,edge=.0012),"black",.001)
    if c.plain:
        return c
    # Muzzle: bore, the long slots, the post and its ears.
    out,spin = np.hypot(c.x,c.y-B),np.arctan2(c.x,c.y-B)
    c.cut(rod(p,(0,B,-.945),(0,B,-.920),.0052),material="soot")
    c.cut(np.maximum(np.maximum(np.abs((spin*5/2/pi)%1-.5)*.0106-.0018,.0046-out),np.abs(c.z-(at(1250)+at(1372))/2)-(at(1250)-at(1372))/2),material="soot")
    c.cut(np.maximum(np.abs(c.z-at(1238))-.0007,np.abs(c.d)-.0012))
    c.cut(np.maximum(np.maximum(tower-.004,ax-.0050),F(0,118)[1]-c.y))
    c.add(rod(p,(0,F(0,125)[1],at(1148)),(0,F(0,78)[1],at(1148)),.0012),"steel")
    pin(c,*F(1150,160),.0030,.0080,"steel",.0008)
    # Barrel: ten shallow flutes. Collars on the gas parts.
    c.cut(np.maximum(np.maximum(np.abs((spin*10/2/pi)%1-.5)*.0066-.0014,np.abs(out-.0110)-.0014),np.abs(c.z-(at(110)+at(650))/2)-(at(110)-at(650))/2),.0006)
    far = np.hypot(c.x,c.y-gas)
    for x in (532,598):
        c.cut(np.maximum(np.abs(c.z-at(x))-.0008,np.abs(far-.0112)-.0010))
    pin(c,*F(655,292),.0036,.0112,"steel",.0010)
    pin(c,*F(572,345),.0044,.0062,"steel",.0010)
    # Handle: two screws through the slips and the line between them.
    side = np.stack((np.abs(q[:,0]),q[:,1],q[:,2]),1)
    for x,y in ((912,14),(1046,40)):
        z,y = H(x,y+16)
        c.add(rod(side,(.0100,y,z),(.0112,y,z),.0036,edge=.0004),"steel")
    c.cut(np.maximum(np.abs(q[:,0])-.0004,np.abs(plate(q,[H(835,58),H(843,6),H(851,0),H(1085,38),H(1107,57),H(1100,76),H(1078,106)],.0108,.0042))-.0008))
    return c


def pkp(c):
    """PKP Pecheneg: the PKM's receiver behind a jacketed barrel that is never
    changed, a fixed handle over it and the bipod at the muzzle; 1,155 mm long,
    in black, with its 1P78 sight."""
    p,B = c.p,PK
    ax = np.abs(c.x)
    # Millimetres back from the muzzle and up from the bore, off a photograph
    # taken at an angle and set right by the parts it shares with the PKM.
    D = lambda d,h:(-.9030+.0011683*d,B+h*.001)
    at = lambda d:D(d,0)[0]
    tube = lambda a,b,r,m="black",e=.0008,h=0:c.add(rod(p,(0,B+h*.001,at(a)),(0,B+h*.001,at(b)),r,edge=e),m)
    pk_body(c,PKP,"polymer","polymer")
    tube(0,41,.0123,"black",.0010)
    tube(39,46,.0152,"black",.0010)
    tube(44,80,.0158,"black",.0012)
    tube(78,230,.0125)
    tube(218,242,.0166,"black",.0014)
    tube(240,290,.0150)
    c.add(rod(p,(0,B,at(284)),(0,B,at(300)),.0150,.0164),"black")
    tube(299,524,.0164)
    tower = plate(p,[D(81,10),D(81,19),D(75,27),D(63,50),D(60.5,60),D(57,62.5),D(48,62.5),D(45.5,60),D(45,10)],.0082,.0014)
    c.add(tower,"black",.001)
    c.cut(plate(p,[D(67,21),D(60,30),D(51.5,30),D(50,28),D(50,21)],.02,.0012),.001)
    # Gas block and its plug, the tube, the yoke of the bipod under the sight.
    c.add(plate(p,[D(219,-8),D(262,-8),D(262,-40),D(246,-46),D(236,-46),D(219,-33)],.0112,.0024),"black",.001)
    c.add(rod(p,(0,B-.0290,at(228)),(0,B-.0290,at(288)),.0108,edge=.0012),"black",.001)
    c.add(rod(p,(0,B-.0290,at(280)),(0,B-.0290,at(440)),.0074),"steel")
    c.add(plate(p,[D(56,-8),D(75,-8),D(75,-24),D(71,-30),D(60,-30),D(56,-24)],.0140,.0030),"black",.001)
    # Handle: a bar on two posts, its strut running down to the gas block.
    c.add(plate(p,[D(552,22),D(552,48),D(545,58),D(532,63),D(403,63),D(403,14),D(536,14)],.0088,.0030),"polymer",.0008)
    c.add(plate(p,[D(266,8),D(266,16.5),D(288,30.5),D(404,63),D(410,63),D(410,53.5),D(294,21),D(282,8)],.0066,.0012),"polymer",.0010)
    c.cut(plate(p,[D(430,26),D(430,49),D(436,52),D(520,52),D(530,48),D(531,31),D(524,25)],.03,.0016),.0030)
    c.add(slab(p,(0,B+.0165,(at(404)+at(540))/2),(.0125,.0042,(at(540)-at(404))/2),.0020),"black",.001)
    arms.kashtan(c,-.1010,.1530)
    c.add(slab(p,(-.0245,.1130,-.1010),(.0045,.0140,.0230),.0022),"sight",.001)
    if c.plain:
        return c
    out,spin = np.hypot(c.x,c.y-B),np.arctan2(c.x,c.y-B)
    c.cut(rod(p,(0,B,-.910),(0,B,at(30)),.0072),material="soot")
    c.cut(np.maximum(np.maximum(np.abs((spin*6/2/pi)%1-.5)*.0129-.0022,.0062-out),np.abs(c.z-at(18.5))-.0165),material="soot")
    for d in (41.5,82,217,243):
        c.cut(np.maximum(np.abs(c.z-at(d))-.0007,np.abs(c.d)-.0012))
    c.cut(np.maximum(np.maximum(tower-.004,ax-.0052),B+.0480-c.y))
    c.add(rod(p,(0,B+.0440,at(53)),(0,B+.0600,at(53)),.0012),"steel")
    for d in (53,68):
        pin(c,*D(d,-1),.0034,.0152,"steel",.0008)
    # The casing: the ribbed barrel shows through long slots on either side of
    # the handle and in front of it.
    for a,b,angle in ((306,396,0),(410,470,52),(330,396,52)):
        slot = np.hypot(np.maximum(np.abs(c.z-(at(a)+at(b))/2)-(at(b)-at(a))/2+.0034,0),(np.abs(spin)-radians(angle))*.0164)-.0036
        c.cut(np.maximum(slot,np.abs(out-.0154)-.0026),material="black")
    c.cut(np.maximum(np.abs(((c.z)/.0040)%1-.5)*.0040-.0009,np.maximum(np.abs(out-.0128)-.0012,np.abs(c.z-at(388))-.1000)))
    # Handle: three hollows for the fingers, screws in both posts.
    for d in (450,475,500):
        c.cut(rod(p,(-.03,B+.0520,at(d)),(.03,B+.0520,at(d)),.0036),.0010)
    for d,h in ((417,20),(541,34)):
        pin(c,*D(d,h),.0036,.0088,"steel",.0004)
    # Gas plug: holes for the cartridge that turns it. Yoke and its bolt.
    far = np.hypot(c.x,c.y-B+.0290)
    for d in (254,278):
        c.cut(np.maximum(np.abs(c.z-at(d))-.0008,np.abs(far-.0108)-.0010))
    c.cut(rod(p,(-.02,B-.0290,at(270)),(.02,B-.0290,at(270)),.0024),material="soot")
    pin(c,*D(65.4,-26),.0040,.0140,"steel",.0012)
    return c


def pk_leg(long):
    """The right leg of either gun's bipod folded back: a pressed steel channel
    with a collar, on a shoe turned up at both ends. The PKM's shows only as far
    as the hand under it."""
    def leg(c):
        p = c.p
        c.add(slab(p,(0,0,.0040),(.0056,.0088,.0130),.0030),"black")
        c.add(plate(p,[(.0060,-.0076),(long-.0080,-.0094),(long-.0080,.0094),(.0060,.0076)],.0060,.0028),"black",.002)
        c.add(slab(p,(0,0,.0440),(.0072,.0098,.0070),.0025),"black",.001)
        c.add(plate(p,[(long-.0140,-.0096),(long-.0060,-.0240),(long-.0010,-.0250),(long,-.0200),(long,.0200),(long-.0010,.0250),(long-.0060,.0240),(long-.0140,.0096)],.0088,.0016),"black",.002)
        if c.plain:
            return c
        c.cut(plate(p,[(.0600,-.0054),(long-.0220,-.0064),(long-.0220,.0064),(.0600,.0054)],.0052,.0010,-.0052))
        c.add(rod(p,(-.0070,0,0),(.0070,0,0),.0040),"steel")
        for z in (.0300,.0440,.0900,long-.0300):
            c.add(ellipsoid(p,(.0060 if z!=.0440 else .0072,0,z),(.0014,.0026,.0026)),"steel")
        c.cut(np.maximum(np.maximum(np.abs(c.y)-.0014,np.abs(c.z-(long+.09)/2)-(long-.16)/2),.0052-c.x))
        return c
    return leg


PK_BOX = .0635,-.0830,-.1705        # The middle of the box.


def pk_box(c):
    """A hundred rounds in a pressed steel box hung across the gun: three long
    ribs on either broad side, a hinged lid with a mouth from which the belt
    climbs to the right, a strap at that end to carry it by."""
    from kit import strap
    p = c.p
    x,y,z = (p-np.array(PK_BOX)).T
    X,Y,Z = .1215,.0800,.0445
    face = rounded(np.abs(x)-X,np.abs(y)-Y,.0190)
    c.add(rounded(face,np.abs(z)-Z,.0045),"lacquer")
    c.add(np.maximum(rounded(face-.0014,np.abs(z)-Z-.0014,.0050),.0520-y),"lacquer",.0006)
    # Two lips on the lid slide onto the gun's rail.
    for s in (-1,1):
        c.add(rod(p,(s*.0205,-.0010,-.2050),(s*.0205,-.0010,-.1360),.0040),"lacquer",.001)
    rounds(c,[(.0225,.0748),(.0340,.0738),(.0412,.0630),(.0430,.0420),(.0428,.0180),(.0415,-.0100)],.0156,-.2141,.0232,.0537,.0062)
    if c.plain:
        c.add(slab(p,(PK_BOX[0]+X+.0050,-.0830,-.1705),(.0050,.0420,.0105),.0030),"strap",.002)
        return c
    # The mouth in the lid, its little door thrown open.
    c.cut(slab(p,(.0440,-.0020,-.1710),(.0150,.0120,.0400),.0020),material="soot")
    rounds(c,[(.0430,.0060),(.0415,-.0120)],.0156,-.2141,.0232,.0537,.0062)
    c.add(slab(p,(.0800,.0010,-.1705),(.0200,.0010,.0400),.0008,turned("z",-9)),"lacquer")
    c.add(rod(p,(.0610,-.0012,-.2080),(.0610,-.0012,-.1330),.0020),"steel")
    broad = np.maximum(Z-.0030-np.abs(z),np.abs(rounded(face,np.abs(z)-Z,.0045))-.004)
    for h in (.0300,-.0110,-.0520):
        ring = np.abs(rounded(np.abs(x)-.0930,np.abs(y-h)-.0135,.0070))-.0023
        c.coat(np.maximum(ring,broad),.0018,"lacquer",.0014)
    # Lid: its seam, two pressed squares, the hinge at the left with the latch.
    c.cut(np.maximum(np.abs(y-.0520)-.0008,np.abs(c.d)-.0014))
    for at in (-.0820,-.0380):
        ring = np.abs(rounded(np.abs(x-at)-.0150,np.abs(z)-.0270,.0050))-.0016
        c.coat(np.maximum(ring,.0700-y),.0012,"lacquer",.0010)
    left = -X-.0010
    c.add(rod(p,(PK_BOX[0]+left-.0010,-.0320,-.2080),(PK_BOX[0]+left-.0010,-.0320,-.1330),.0021),"lacquer")
    c.add(slab(p,(PK_BOX[0]+left-.0010,-.0860,-.1705),(.0014,.0480,.0190),.0012),"lacquer")
    c.add(slab(p,(PK_BOX[0]+left-.0040,-.1080,-.1705),(.0032,.0050,.0115),.0016),"steel")
    pin_ = lambda h:c.add(ellipsoid(p,(PK_BOX[0]+left-.0024,h,-.1705),(.0014,.0036,.0036)),"steel")
    pin_(-.0470), pin_(-.1280)
    # Right end: webbing through two loops, worn pale.
    right = PK_BOX[0]+X
    c.add(strap(p,((right+.0005,-.0360,-.1705),(right+.0095,-.0480,-.1705),(right+.0130,-.0800,-.1705),(right+.0090,-.1120,-.1705),(right+.0005,-.1240,-.1705)),.0210,.0026,((.6,.8,0),(1,.1,0),(1,-.1,0),(.6,-.8,0)),.0009),"strap")
    for h in (-.0365,-.1235):
        c.add(slab(p,(right+.0014,h,-.1705),(.0022,.0050,.0150),.0010),"steel")
    return c


# ----------------------------------------------------------------- QJY-201

# A level museum photograph with a second one of its front end, 1072 pixels on.
# Its trigger, feed and hand guard already lie where the hands are.
WALL = photo(311,284.4,2851.6,1,QJY,(-2,-2),(2,2))


def honeycomb(u,v,w,wall):
    """Distance inside the nearest of a field of hexagonal holes, `w` apart."""
    near = None
    for k in (0,1):
        a,b = u-k*w/2,v-k*w*.866
        a,b = np.abs(a-np.round(a/w)*w),np.abs(b-np.round(b/w/1.732)*w*1.732)
        h = np.maximum(a,a*.5+b*.866)
        near = h if near is None else np.minimum(near,h)
    return near-(w-wall)/2


def qjy_scope(c):
    """The gun's day scope in its rail clamp: a wide rubber eyecup on bellows, a
    tall drum on top and a broad one with its range dial on the right."""
    P,p = WALL,c.p
    at = lambda x:P(x,0)[0]
    b = P(0,70)[1]
    c.add(plate(p,[P(322,197),P(322,158),P(532,158),P(532,197)],.0150,.0014),"sight")
    c.add(plate(p,[P(325,165),P(332,110),P(446,110),P(450,165)],.0098,.0030),"sight",.002)
    c.add(rod(p,(0,b,at(617)),(0,b,at(380)),.0192,edge=.0014),"sight")
    c.add(rod(p,(0,b,at(617)),(0,b,at(572)),.0201,edge=.0014),"sight")
    c.add(rod(p,(0,b,at(532)),(0,b,at(490)),.0200,edge=.0008),"sight")
    c.add(slab(p,(0,b-.0005,at(312)),(.0212,.0225,.0275),.0110),"sight",.003)
    c.add(rod(p,(0,b,at(250)),(0,b,at(150)),.0204,edge=.0010),"sight",.001)
    c.add(rod(p,(0,b,at(190)),(0,b,at(152)),.0215,edge=.0010),"sight")
    c.add(rod(p,(0,b,at(155)),(0,b,at(80)),.0208,edge=.0010),"rubber")
    c.add(ellipsoid(p,(0,b,at(133)),(.0234,.0234,.0050)),"rubber",.001)
    c.add(ellipsoid(p,(0,b,at(105)),(.0260,.0260,.0058)),"rubber",.001)
    c.add(rod(p,(0,b,at(88)),(0,b,at(44)),.0232,.0306,.0022),"rubber",.001)
    c.add(rod(p,(0,b+.0150,at(325)),(0,P(0,-52)[1],at(325)),.0166,edge=.0008),"sight",.001)
    c.add(rod(p,(0,P(0,-48)[1],at(325)),(0,P(0,-90)[1],at(325)),.0193,edge=.0016),"black")
    z,y = P(290,50)
    c.add(rod(p,(.0150,y,z),(.0350,y,z),.0199,edge=.0014),"sight")
    c.add(rod(p,(-.0290,y-.0060,z),(-.0150,y-.0060,z),.0125,edge=.0012),"black")
    if c.plain:
        return c
    c.cut(rod(p,(0,b,at(630)),(0,b,at(596)),.0172),material="lens")
    c.cut(rod(p,(0,b,at(72)),(0,b,at(30)),.0205,.0275),material="lens")
    out = np.hypot(c.x,c.y-b)
    for x in (380,571,190,152):
        c.cut(np.maximum(np.maximum(np.abs(c.z-at(x))-.0006,np.abs(c.d)-.0009),np.abs(out-.0195)-.0045))
    # Grips on the drums, the dial let into the broad one.
    t,q = np.arctan2(c.z-at(325),c.x),np.hypot(c.x,c.z-at(325))
    c.cut(np.maximum(np.maximum(np.abs((t*6/2/pi)%1-.5)*.0202-.0066,np.abs(q-.0205)-.0022),P(0,-52)[1]-c.y))
    c.cut(np.maximum(np.maximum(np.abs((t*36/2/pi)%1-.5)*.0029-.0006,np.abs(q-.0166)-.0008),np.abs(c.y-P(0,-32)[1])-.0052))
    q = np.hypot(c.y-y,c.z-z)
    c.cut(np.maximum(np.abs(q-.0118)-.0007,.0338-c.x))
    c.cut(np.maximum(np.maximum(np.abs((np.arctan2(c.z-z,c.y-y)*12/2/pi)%1-.5)*.0049-.0005,np.abs(q-.0088)-.0014),.0344-c.x),material="bright")
    # Clamp screws and the loop its cover hangs on.
    for x in (367,486):
        pin(c,*P(x,184),.0042,.0148,"steel",.0008)
    c.add(path(p,[(0,*P(*q)[::-1]) for q in ((540,128),(538,146),(550,162),(570,162),(581,146),(580,126))],[.0019]*6,.001),"black")
    return c


def qjy201(c):
    """QJY-201: 7.62 x 51 mm from a belt on its left, 1,170 mm long with the
    stock drawn out and held here with the stock pushed in."""
    P,p,B = WALL,c.p,QJY
    ax = np.abs(c.x)
    F = lambda x,y:P(x+1072,y)                          # The front end.
    S = lambda x,y:(.2520-(x-75)*.0003153,.0800-(y-197)/2550)       # The stock.
    at,fore = (lambda x:P(x,0)[0]),(lambda x:F(x,0)[0])
    out = np.hypot(c.x,c.y-B)
    # Barrel: slotted flash hider on a ribbed collar, sight block, thick root.
    c.add(rod(p,(0,B,-.8350),(0,B,-.7990),.0118,edge=.0010),"black")
    c.add(rod(p,(0,B,-.8020),(0,B,-.7840),.0142,edge=.0012),"black")
    c.add(rod(p,(0,B,-.7860),(0,B,fore(840)),.0097),"black")
    c.add(rod(p,(0,B,fore(848)),(0,B,fore(768)),.0143,edge=.0014),"black")
    c.add(rod(p,(0,B,fore(772)),(0,B,fore(600)),.0123),"black")
    c.add(rod(p,(0,B,fore(620)),(0,B,at(940)),.0142),"black")
    # Front sight standing on its hinge.
    c.add(plate(p,[F(748,262),F(748,216),F(764,208),F(800,206),F(818,214),F(842,244),F(842,262)],.0085,.0016),"black",.001)
    c.add(plate(p,[F(757,235),F(757,122),F(803,122),F(803,235)],.0052,.0012),"black",.0006)
    z,y = F(779,121)
    c.add(rod(p,(-.0062,y,z),(.0062,y,z),.0085,edge=.0010),"black",.0008)
    # Gas parts under the barrel, the bipod's head between them and the housing.
    gas = F(0,370)[1]
    c.add(rod(p,(0,gas,fore(740)),(0,gas,fore(585)),.0084),"black")
    c.add(rod(p,(0,gas,fore(682)),(0,gas,fore(640)),.0132,edge=.0014),"black")
    c.add(rod(p,(0,gas,fore(830)),(0,gas,fore(725)),.0094,edge=.0010),"black")
    c.add(plate(p,[F(722,334),F(766,334),F(766,404),F(752,415),F(722,415)],.0100,.0024),"black",.001)
    c.add(plate(p,[F(762,300),F(830,300),F(826,360),F(766,360)],.0074,.0016),"black",.002)
    c.add(plate(p,[F(604,400),F(652,400),F(652,448),F(640,458),F(616,458),F(604,448)],.0150,.0030),"black",.001)
    # Hand guard: ribbed plastic behind, a braced alloy frame in front.
    c.add(plate(p,[F(200,322),F(592,330),F(592,410),F(200,410)],.0222,.0022),"receiver")
    guard = plate(p,[P(956,308),P(966,301),F(303,316),F(303,362),F(247,420),F(240,435),P(1044,435),P(1030,416),P(966,397),P(956,386)],.0288,.0050)
    c.add(guard,"polymer")
    # Heat shield: eight-sided, closed at both ends, the root of the handle on it.
    z0,z1 = fore(592),at(1186)
    arch = lambda g:np.maximum(np.maximum(ax-.0244+g,c.y-B-.0258+g),(ax+c.y-B-.0382+g*1.2)*.7071)
    c.add(np.maximum(np.maximum(arch(0),B-.0040-c.y),np.abs(c.z-(z0+z1)/2)-(z1-z0)/2),"receiver")
    c.add(np.maximum(np.maximum(arch(-.0012),F(0,426)[1]-c.y),np.abs(c.z-fore(602))-.0042),"receiver")
    # Receiver: the milled lower half, the slimmer top, the trunnion in front.
    c.add(plate(p,[P(50,262),P(806,262),P(806,430),P(600,430),P(590,418),P(62,418),P(50,408)],.0252,.0022),"receiver")
    c.add(np.maximum(plate(p,[P(86,268),P(95,211),P(606,211),P(640,268)],.0236,.0016),ax+np.maximum(0,c.y-P(0,238)[1])*.62-.0236),"receiver")
    c.add(plate(p,[P(690,224),P(960,224),P(960,404),P(864,407),P(846,428),P(690,430)],.0252,.0024),"receiver")
    c.add(plate(p,[P(52,266),P(728,266),P(728,294),P(52,294)],.0264,.0012),"receiver")
    c.add(plate(p,[P(20,250),P(52,250),P(52,441),P(20,441)],.0262,.0030),"receiver")
    # Feed cover with its front hinge, the rolled lip of the tray on the left and
    # the chute the belt climbs along.
    cover = np.maximum(plate(p,[P(602,224),P(602,186),P(612,176),P(890,176),P(975,196),P(986,206),P(986,224)],.0285,.0026),ax+np.maximum(0,c.y-P(0,194)[1])*1.1-.0285)
    c.add(cover,"receiver",.0004)
    c.add(plate(p,[P(935,268),P(960,200),P(1030,206),P(1058,222),P(1062,248),P(1046,266)],.0225,.0022),"receiver")
    c.add(plate(p,[P(1050,215),P(1130,215),P(1130,300),P(1050,300)],.0178,.0040),"steel",.001)
    c.add(rod(p,(-.0372,.0700,-.2310),(-.0372,.0700,-.1220),.0082,edge=.0016),"receiver")
    c.add(slab(p,(-.0285,.0738,-.1765),(.0110,.0036,.0530),.0014),"receiver",.001)
    c.add(plate(p,[(-.2270,.0720),(-.2230,.0560),(-.2110,.0340),(-.2080,.0100),(-.1430,.0100),(-.1400,.0340),(-.1290,.0560),(-.1260,.0720)],.0062,.0030,-.0290),"receiver",.0015)
    # Trigger housing, guard, grip, and the hook its bag hangs on.
    c.add(plate(p,[P(200,414),P(655,414),P(655,456),P(604,456),P(566,468),P(392,470),P(238,452)],.0152,.0024),"receiver",.001)
    c.add(path(p*np.array((.45,1,1)),[(0,*P(*q)[::-1]) for q in ((592,455),(590,505),(582,542),(558,559),(436,559),(400,548),(380,530))],[.0031]*7,.002),"receiver")
    c.add(path(p,[(0,*P(*q)[::-1]) for q in ((444,466),(443,498),(451,524),(467,545))],(.0036,.0033,.0028,.0022)),"steel")
    hold = [P(*q) for q in ((205,426),(244,452),(268,480),(276,508),(270,530),(252,560),(219,612),(186,672),(154,730),(130,770),(126,785),(142,795),(284,801),(304,792),(312,770),(336,690),(359,610),(381,545),(394,500),(400,468),(402,426))]
    pistol_grip(c,hold,.0162,"polymer",False)
    c.add(plate(p,[P(692,424),P(835,424),P(813,440),P(813,454),P(827,460),P(827,471),P(692,471),P(692,460),P(707,454),P(707,440)],.0142,.0010),"receiver")
    # Cocking handle on the right.
    c.add(slab(p,(.0310,*P(892,277)[::-1]),(.0088,.0080,.0166),.0030),"receiver",.001)
    c.add(slab(p,(.0288,*P(786,279)[::-1]),(.0044,.0046,.0230),.0016),"black",.001)
    # Rail with the rear sight folded down on its end.
    c.add(plate(p,[P(97,214),P(97,199),P(606,199),P(606,214)],.0098,.0008),"receiver")
    rail(c,P(0,185)[1],at(604),at(250),"receiver")
    c.add(plate(p,[P(94,209),P(98,184),P(113,147),P(126,137),P(150,140),P(243,178),P(252,190),P(252,209)],.0134,.0016),"black")
    c.add(plate(p,[P(172,168),P(176,150),P(256,148),P(256,170)],.0086,.0010),"black",.0006)
    # Handle over the root of the barrel, swung aside to the left.
    swung = shift(p,y=B)@turned("z",36)
    H = lambda x,y:(P(x,0)[0],P(0,y)[1]-B)
    grip = plate(swung,[H(940,56),H(956,37),H(1206,62),H(1244,74),H(1246,90),H(1214,128),H(1160,131),H(1060,124),H(960,113),H(942,104)],.0112,.0056)
    c.add(grip,"polymer")
    c.add(plate(swung,[H(1192,116),H(1240,78),H(1248,112),H(1234,250),H(1232,276),H(1190,276),H(1188,250)],.0062,.0016),"black",.0010)
    c.add(plate(swung,[H(1240,112),H(1256,86),H(1268,84),H(1268,112),H(1252,146),H(1240,146)],.0050,.0012),"black",.0006)
    # Stock: a tube out of the back plate into a moulded body, an open window, a
    # braced lower arm and a thick ribbed pad that narrows to the toe.
    z,y = P(0,0)[0],P(0,314)[1]
    c.add(slab(p,(0,y,.0950),(.0178,.0204,.0230),.0110),"receiver")
    c.add(plate(p,[S(566,186),S(554,179),S(420,171),S(355,160),S(290,147),S(255,138),S(240,139),S(224,160),S(203,168),S(200,312),S(535,312),S(566,300)],.0212,.0088),"polymer")
    c.add(plate(p,[S(428,300),S(542,300),S(533,330),S(547,365),S(547,415),S(535,429),S(428,440),S(437,375)],.0152,.0034),"polymer",.002)
    c.add(plate(p,[S(196,399),S(445,373),S(445,438),S(196,476)],.0142,.0022),"polymer",.001)
    c.add(plate(p,[S(196,470),S(382,446),S(382,463),S(196,487)],.0098,.0012),"polymer")
    line = [S(*q) for q in ((203,149),(203,484),(152,487),(128,479),(108,456),(97,428),(86,380),(78,316),(76,262),(84,214),(97,173),(114,154),(140,147))]
    half = np.interp(c.y,(-.0330,.0200,.0700,.0950),(.0118,.0178,.0222,.0205))
    butt = rounded(polygon(c.z,c.y,line),ax-half,.0060)
    c.add(np.maximum(butt,c.z-S(150,0)[0]),"polymer")
    c.add(np.maximum(butt-.0008,S(150,0)[0]-c.z),"rubber")
    qjy_scope(c)
    if c.plain:
        return c
    spin = np.arctan2(c.x,c.y-B)
    # Muzzle: four wide slots with rounded ends, three fins behind them.
    c.cut(rod(p,(0,B,-.8400),(0,B,-.8020),.0074),material="soot")
    c.cut(np.maximum(np.maximum(np.abs((spin*5/2/pi)%1-.5)*.0148-.0032,.0062-out),np.abs(c.z+.8190)-.0118),material="soot")
    for z in (-.7985,-.7935,-.7885):
        c.cut(np.maximum(np.abs(c.z-z)-.0009,.0112-out))
    c.cut(np.maximum(np.maximum(np.abs((spin*22/2/pi)%1-.5)*.0040-.0008,np.abs(out-.0142)-.0010),np.abs(c.z+.7862)-.0016))
    # Sight: the hole through its head, a slot down the arm, the hinge screw.
    z,y = F(779,121)
    c.cut(rod(p,(-.02,y,z),(.02,y,z),.0040),.0004)
    c.cut(np.hypot(np.maximum(np.abs(c.y-F(0,176)[1])-.0070,0),c.z-fore(779))-.0026)
    z,y = F(795,222)
    c.add(rod(p,(-.0102,y,z),(.0102,y,z),.0050,edge=.0008),"steel")
    c.cut(np.maximum(np.abs(c.y-y-.6*(c.z-z))-.0006,np.maximum(.0094-ax,np.hypot(c.y-y,c.z-z)-.0048)))
    c.cut(np.maximum(np.abs(c.z-fore(840))-.0006,np.abs(c.d)-.0010))
    # Regulator: a knurled ring, the holes a cartridge turns it by.
    far,turn = np.hypot(c.x,c.y-gas),np.arctan2(c.x,c.y-gas)
    c.cut(np.maximum(np.maximum(np.abs((turn*18/2/pi)%1-.5)*.0046-.0009,np.abs(far-.0132)-.0011),np.abs(c.z-fore(661))-.0056))
    for x in (690,712,776):
        c.cut(np.maximum(np.abs(c.z-fore(x))-.0008,np.abs(far-(.0084 if x<720 else .0094))-.0010))
    c.cut(rod(p,(-.02,gas,fore(800)),(.02,gas,fore(800)),.0024),material="soot")
    pin(c,*F(752,374),.0026,.0100,"steel",.0004)
    pin(c,*F(630,436),.0048,.0150,"steel",.0014)
    # Heat shield: hollow, a comb of holes all round, a screw on the solid root.
    c.cut(np.maximum(np.maximum(np.maximum(arch(.0020),.0152-out),np.abs(c.z-(fore(560)+fore(176))/2)-(fore(176)-fore(560))/2),B-.0010-c.y),material="soot")
    comb = honeycomb(c.z-fore(560),np.abs(spin)*.0262,.0132,.0026)
    c.cut(np.maximum(np.maximum(comb,np.abs(c.z-(fore(556)+fore(184))/2)-(fore(184)-fore(556))/2),np.maximum(np.abs(arch(0))-.0045,B-.0010-c.y)),material="soot")
    c.add(rod(p,(0,B+.0250,at(1212)),(0,B+.0270,at(1212)),.0042,edge=.0005),"steel")
    # Hand guard: slanted ribs, two socket screws, the braces of the frame.
    slant = np.abs(((c.z-.62*c.y)/.0088)%1-.5)*.0088*.85
    c.cut(np.maximum(np.maximum(.0021-slant,np.abs(guard)-.0021),np.maximum(np.abs(c.z-at(1140))-.0400,np.abs(c.y-P(0,392)[1])-.0125)),.0006)
    for q,r,x in ((P(995,350),.0054,.0288),(F(222,350),.0054,.0288),(F(372,370),.0052,.0222)):
        pin(c,*q,r,x,"black",.0009)
        c.cut(rod(p,(-.04,q[1],q[0]),(.04,q[1],q[0]),.0024)+np.maximum(0,x-.0014-ax)*9,material="soot")
    deep = lambda tri,half,cut:np.maximum(polygon(c.z,c.y,tri)-(ax-half+cut)*1.1,half-cut-ax)*.66
    for tri in ([F(316,352),F(316,398),F(362,398)],[F(338,340),F(560,344),F(424,394)],[F(452,399),F(568,399),F(568,356)]):
        c.cut(deep(tri,.0222,.0026))
    # Receiver: four sunk triangles leave a brace like a W on either side.
    for tri in ([P(138,406),P(163,324),P(272,406)],[P(180,312),P(404,312),P(292,394)],[P(310,406),P(420,326),P(532,406)],[P(440,312),P(556,312),P(556,394)]):
        c.cut(deep(tri,.0252,.0028))
    c.cut(np.maximum(np.maximum(np.abs(((c.z)/.0021)%1-.5)*.0021-.0005,np.abs(c.z-at(460))-.0400),np.maximum(.0256-ax,np.abs(c.y-P(0,280)[1])-.0034)))
    c.cut(np.maximum(plate(p,[P(168,226),P(182,220),P(596,220),P(606,246),P(596,256),P(182,256),P(168,250)],.05,.001),.0216-ax-np.maximum(0,c.y-P(0,238)[1])*.62),.0010)
    for q in ((77,386),(105,247)):
        pin(c,*P(*q),.0052,.0252 if q[1]>300 else .0230,"steel",.0012)
    pin(c,*P(890,362),.0040,.0252,"black",.0012)
    pin(c,*P(921,236),.0042,.0252,"black",.0012)
    c.cut(np.maximum(np.abs(c.z-at(578))-.0006,np.maximum(.0236-ax,np.abs(c.y-P(0,356)[1])-.0220)))
    # Right side: the port's door in its frame, the rod it swings on, the slot
    # empty links leave by.
    right = np.maximum(0,.0170-c.x)*9
    frame = polygon(c.z,c.y,[P(586,318),P(806,318),P(806,380),P(796,394),P(596,394),P(586,382)])
    c.add(np.maximum(frame,np.abs(c.x-.0252)-.0020),"receiver",.0006)
    c.cut(np.maximum(frame+.0042,.0258-c.x),.0006)
    c.add(np.maximum(frame+.0090,np.abs(c.x-.0256)-.0010),"receiver",.0010)
    c.add(rod(p,(.0272,*P(806,408)[::-1]),(.0272,*P(606,408)[::-1]),.0024),"steel")
    c.add(rod(p,(.0272,*P(736,408)[::-1]),(.0272,*P(668,408)[::-1]),.0036,edge=.0006),"bright")
    for x in (622,786):
        z,y = P(x,408)
        c.add(rod(p,(.0230,y,z),(.0308,y,z),.0044,edge=.0008),"steel")
        c.cut(rod(p,(.0296,y,z),(.0330,y,z),.0020),material="soot")
    c.cut(np.maximum(np.abs(c.z-at(685))-.0205,np.abs(c.y-P(0,226)[1])-.0062)+right,material="soot")
    c.add(slab(p,(.0225,*P(700,236)[::-1]),(.0020,.0024,.0130),.0008),"bright")
    # Left side: the mouth over the lip, two bright fingers that hold the belt.
    c.cut(np.maximum(np.maximum(np.abs(c.z+.1765)-.0440,np.abs(c.y-.0905)-.0085),c.x+.0060),material="soot")
    for z in (-.1960,-.1560):
        c.add(np.maximum(slab(p,(-.0250,.0985,z),(.0035,.0034,.0028),.0008),c.x),"bright")
    c.cut(np.maximum(np.abs(np.maximum(np.abs(c.z+.1755)-.0220,np.abs(c.y-.0330)-.0170))-.0005,c.x+.0330))
    # Cover: its long pressed panel, rivets, the ribbed catch, the hinge's pins.
    top = P(0,176)[1]
    c.coat(np.maximum(np.hypot(np.maximum(np.abs(c.z-at(715))-.0210,0),c.x)-.0088,top-.0040-c.y),.0014,"receiver",.0012)
    for x,z in ((-.0140,860),(.0140,860),(0,905)):
        c.add(ellipsoid(p,(x,P(0,176 if z<900 else 180)[1],at(z)),(.0032,.0014,.0032)),"steel")
    catch = slab(p,(-.0250,P(0,194)[1],at(604)),(.0080,.0070,.0090),.0016)
    c.add(catch,"black",.0006)
    c.cut(np.maximum(np.abs((c.y/.0026)%1-.5)*.0026-.0006,np.maximum(np.abs(catch)-.0008,at(596)-c.z)))
    pin(c,*P(972,204),.0040,.0286,"steel",.0008)
    pin(c,*P(1042,228),.0066,.0226,"black",.0012)
    pin(c,*P(1042,228),.0024,.0238,"steel",.0008)
    c.cut(np.maximum(np.abs(c.y-P(0,223)[1])-.0006,np.maximum(.0262-ax,np.abs(c.z-at(800))-.0660)))
    c.cut(np.maximum(np.abs(c.z-at(1092))-.0060,np.maximum(np.abs(c.y-P(0,238)[1])-.0055,.0160-ax)),.0008)
    # Cocking handle: two screws and the split between its halves.
    for x in (762,812):
        z,y = P(x,279)
        c.add(rod(p,(.0300,y,z),(.0338,y,z),.0030,edge=.0004),"steel")
    c.cut(np.maximum(np.abs(c.z-at(846))-.0006,.0262-c.x))
    # Trigger housing: selector on both sides, a long pressed panel, pins.
    z,y = P(377,443)
    for s in (-1,1):
        c.add(rod(p,(s*.0140,y,z),(s*.0186,y,z),.0062,edge=.0008),"black")
        c.add(slab(p,(s*.0196,*P(358,458)[::-1]),(.0022,.0030,.0088),.0014,turned("x",38)),"black",.0008)
    c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.z-at(505))-.0130,0),c.y-P(0,443)[1])-.0036,.0146-ax),.0006)
    c.cut(plate(p,[P(146,190),P(160,162),P(204,180),P(204,190)],.05,.0008),.0004)
    for q in ((133,152),(112,183),(208,181)):
        pin(c,*P(*q),.0042,.0134,"steel",.0008)
    c.cut(np.maximum(ax-.0038,np.maximum(P(0,160)[1]-c.y,np.abs(c.z-at(216))-.0100)))
    # Grip: coarse ribs down front and back, a rolled foot.
    edge = polygon(c.z,c.y,hold)
    run = c.y-.30*c.z
    c.cut(np.maximum(np.maximum(np.abs((run/.0050)%1-.5)*.0050-.0010,np.abs(edge)-.0042),np.abs(c.y+.0480)-.0350),.0003)
    c.cut(np.maximum(np.maximum(np.abs(c.y+.0905+.05*c.z)-.0007,np.abs(c.d)-.0012),c.y+.0700))
    # Carrying handle: five hollows for the fingers and its screws.
    for k in range(5):
        z,y = H(972+48*k,136+2.2*k)
        c.cut(rod(swung,(-.03,y,z),(.03,y,z),.0062),.0014)
    for x,y in ((1214,150),(1212,236)):
        z,y = H(x,y)
        c.add(rod(swung,(-.0072,y,z),(.0072,y,z),.0034,edge=.0004),"steel")
    # Stock: the screw in its slot, the bolt, the sling's loop, the braces.
    z,y = S(498,292)
    c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.y-y)-.0130,0),c.z-z)-.0050,.0190-ax),.0005)
    c.add(rod(p,(-.0226,y,z),(.0226,y,z),.0074,edge=.0010),"steel")
    c.cut(np.maximum(np.abs(c.y-y-.8*(c.z-z))-.0009,np.maximum(.0212-ax,np.hypot(c.y-y,c.z-z)-.0072)))
    z,y = S(270,293)
    c.add(rod(p,(-.0222,y,z),(.0222,y,z),.0050,edge=.0008),"steel")
    pin(c,*S(526,410),.0036,.0152,"steel",.0008)
    c.add(path(p,[(0,*S(*q)[::-1]) for q in ((216,166),(210,134),(190,121),(168,125),(156,150))],[.0024]*5,.001),"steel")
    c.cut(np.maximum(np.abs(polygon(c.z,c.y,[S(*q) for q in ((222,150),(250,300),(330,264),(425,275),(438,312),(200,312),(200,150))]))-.0009,.0200-ax),.0006)
    for tri in ([S(212,428),S(262,446),S(212,454)],[S(222,408),S(346,398),S(286,436)],[S(296,440),S(366,402),S(404,432)],[S(390,394),S(434,389),S(434,424)]):
        c.cut(deep(tri,.0142,.0060))
    for a,b in ((170,206),(212,250),(256,296),(302,342),(348,388),(394,434)):
        tri = [S(158,a),S(190,(a+b)/2),S(158,b)] if (a//40)%2 else [S(190,a),S(158,(a+b)/2),S(190,b)]
        c.cut(np.maximum(polygon(c.z,c.y,tri),half-.0040-ax),.0006)
    c.cut(np.maximum(np.maximum(.0026-np.abs((c.y/.0092)%1-.5)*.0092,S(112,0)[0]-c.z-.20*np.maximum(0,.0350-c.y)),np.abs(butt-.0008)-.0020),.0008)
    c.cut(np.maximum(np.abs(c.z-S(151,0)[0])-.0006,np.abs(c.d)-.0012))
    return c


def qjy_leg(c):
    """The right leg of its bipod folded ahead under the barrel: a slim tube
    that slides out of a stouter one, on a spiked shoe."""
    p = c.p
    c.add(slab(p,(0,0,-.0020),(.0060,.0082,.0120),.0026),"black")
    c.add(rod(p,(0,0,-.0050),(0,0,-.1560),.0070),"black",.001)
    c.add(rod(p,(0,0,-.1440),(0,0,-.1620),.0086,edge=.0012),"black",.0006)
    c.add(rod(p,(0,0,-.1600),(0,0,-.2740),.0056),"receiver")
    c.add(slab(p,(0,.0010,-.2720),(.0078,.0070,.0070),.0024),"black",.001)
    c.add(slab(p,(0,.0020,-.2800),(.0092,.0150,.0024),.0012,turned("x",14)),"black",.001)
    if c.plain:
        return c
    c.add(rod(p,(-.0072,0,0),(.0072,0,0),.0042),"steel")
    for z in (-.0220,-.0390):
        c.add(ellipsoid(p,(.0068,0,z),(.0014,.0030,.0030)),"steel")
    c.add(slab(p,(.0082,0,-.1530),(.0022,.0034,.0050),.0012),"steel")
    for z in np.arange(-.2500,-.1700,.0160):
        c.cut(np.maximum(np.abs(c.z-z)-.0012,np.maximum(np.abs(c.d)-.0008,np.abs(c.y)-.0036)))
    for y in (-.0090,.0130):
        c.add(capsule(p,(0,y,-.2790),(0,y,-.2850),.0030,.0010),"steel",.0006)
    return c


def qjy_bag(c):
    """A hundred rounds in a camouflaged cloth bag: a stiff black frame with a
    lid that slopes away to the right, open on the left where the belt climbs
    out, piped seams and the tabs that button it to the frame."""
    p = c.p
    x,y,az = c.x,c.y,np.abs(c.z+.1755)
    lid = polygon(x,y,[(-.0440,.0035),(.0260,.0035),(.1010,-.0480),(.1120,-.0600),(.1080,-.0660),(-.0440,-.0180)])
    c.add(rounded(lid,az-.0350,.0026),"black")
    # The bag: full in the middle, narrow at the foot, a round end on the right.
    face = polygon(x,y,[(-.0430,-.0080),(-.0445,-.0700),(-.0410,-.0960),(-.0290,-.1140),(-.0100,-.1220),(.0580,-.1240),(.0860,-.1190),(.1050,-.1060),(.1130,-.0880),(.1120,-.0640),(.0980,-.0520),(.0300,-.0060)])
    t = np.where(y<-.0600,(-.0600-y)/.0640,(y+.0600)/.0520)
    wide = .0430-np.where(y<-.0600,.0150,.0085)*np.minimum(t*t,1.4)
    soft = 0 if c.plain else .0018*noise(p,34,181,2)+.0006*noise(p,95,182,2)
    c.add(rounded(face,az-wide,.0170)-soft,"gear",.0010)
    if not c.plain:
        # Piping along both broad edges and under the frame, a band of webbing
        # round the middle, tabs with press studs, the zip's pull.
        near = np.abs(c.d)-.010
        c.coat(np.maximum(np.abs(az-wide+.0085)-.0021,np.maximum(near,-.0010-lid)),.0016,"trim",.0004)
        c.coat(np.maximum(np.abs(lid-.0050)-.0032,near),.0014,"trim",.0004)
        c.coat(np.maximum(np.abs(y+.0790)-.0095,near),.0018,"web",.0004)
        for at in (-.0260,.0220,.0660):
            low = -.0400-.62*max(0,at-.0260)
            c.coat(np.maximum(np.abs(x-at)-.0068,np.maximum(np.abs(y-low)-.0150,.0200-az)),.0020,"gear",.0005)
            for s in (-1,1):
                c.add(rod(p,(at,low-.0060,-.1755+s*.0380),(at,low-.0060,-.1755+s*.0445),.0042,edge=.0010),"black")
        c.add(slab(p,(-.0445,-.0990,-.1755),(.0016,.0120,.0024),.0009),"steel")
        # The mouth in the lid with its spring rod, the plate folded back beside it.
        c.cut(slab(p,(-.0330,.0040,-.1755),(.0105,.0110,.0310),.0016),material="soot")
        c.add(slab(p,(.0010,.0060,-.1755),(.0170,.0018,.0320),.0012,turned("z",6)),"black")
        c.add(rod(p,(-.0180,.0052,-.2080),(-.0180,.0052,-.1430),.0022),"steel")
        c.cut(np.maximum(np.abs((c.z/.0030)%1-.5)*.0030-.0007,np.abs(np.hypot(x+.0180,y-.0052)-.0022)-.0006))
        c.cut(np.maximum(np.maximum(np.abs(lid+.0080)-.0006,.0330-az),.0300-x))
        c.cut(np.maximum(np.abs(x-.0290)-.0007,near+.0090))
    return rounds(c,[(-.0215,.0868),(-.0365,.0868),(-.0482,.0780),(-.0520,.0540),(-.0508,.0270),(-.0455,.0060),(-.0350,-.0130)],.0145,-.2140,.0205,.0500,.0059)


WEAPONS = {
    # The disc of its M145 is set by eye, as for the other scopes without a source.
    "US Heavy gun":Weapon(Feed((.0220,-.0660,-.1755),0,(.0120,-.1280,-.1755),UP,(.80,0,-.60),(0,.0360,-.1760),(.0460,.0494,-.0780),(-.0230,.0890,-.1755)),
                          eye=(0,.1662,-.0330), sight=Sight(.0168,.1600,.1430,CROSS,.0050), muzzle=(0,M240,-.9800),
                          bipod=Bipod((.0150,-.0085,-.6388),(.1200,-.2400,-.6600),(.0200,.2050))),
    "RU Heavy gun":Weapon(Feed(PK_BOX,0,(.0430,-.1635,-.1705),UP,(.80,0,-.60),(0,.0400,-.1700),(.0330,.0432,-.1270),(.0225,.0748,-.1705)),
                          eye=(0,.1520,-.0090), sight=Sight(.0165,.1640,.1300,POSTS,.0030), muzzle=(0,PK,-.9030),
                          bipod=Bipod((.0190,.0335,-.8266),(.1500,-.2400,-.8480),(.0600,.2600))),
    "FT Heavy gun":Weapon(Feed(PK_BOX,0,(.0430,-.1635,-.1705),UP,(.80,0,-.60),(0,.0400,-.1700),(.0330,.0432,-.1270),(.0225,.0748,-.1705)),
                          eye=(0,.1234,.0600), muzzle=(0,PK,-.9400),
                          bipod=Bipod((.0118,.0088,-.5530),(.1500,-.2400,-.5680),(.0600,.1900))),
    "CN Heavy gun":Weapon(Feed((.0300,-.0660,-.1755),0,(.0250,-.1235,-.1755),UP,(.80,0,-.60),(0,.0400,-.1755),(.0400,.0726,-.2217),(-.0215,.0868,-.1755)),
                          eye=(0,.1452,.0756), sight=Sight(.0262,.2050,.1160,CROSS,.0050), muzzle=(0,QJY,-.8350),
                          bipod=Bipod((.0122,.0140,-.5058),(.1450,-.2400,-.5300),(.1640,.2640),True)),
}


def pieces(army):
    from people import ARMIES
    name = ARMIES[army][0]+" Heavy gun"
    tip = WEAPONS[name].muzzle
    if army=="us":
        looks = {**arms.WEAPON_LOOKS,"receiver":Look("26272a",.44,.30,.55,.05,.03,"87857f"),"black":Look("1e1f21",.44,.20,.50,.06,.03,"7c7a75"),
                 "park":Look("4a4b49",.50,.35,.60,.07,.04,"9b9994"),"polymer":Look("232426",.60,0,.35,.08,.05),"grip":Look("212224",.62,0,.30,.08,.05),
                 "rubber":Look("202224",.72,0,.25,.10,.04),"sight":Look("1f2022",.48,0,.45,.05,.03,"74726e"),"lens":Look("2a1a10",.05,0,0,.01,0)}
        return [Piece(name,m240b,(-.066,-.106,-.990),(.066,.206,.256),.0010,4600,600,1.4,.004,looks=looks,trim=muzzle(tip,.0106)),
                Piece(name+" leg",m240_leg,(-.016,-.034,-.012),(.016,.034,.250),.0007,190,26,1.4,.004,looks=looks),
                Piece(name+" magazine",m240_belt,(-.066,-.142,-.230),(.094,.104,-.115),.0009,1100,130,1.4,.012,looks=arms.WEAPON_LOOKS)]
    if army in ("russia","rebels"):
        gun,r,long = (pkp,.0123,.290) if army=="russia" else (pkm,.0084,.215)
        looks = {**(arms.RUSSIAN_LOOKS if army=="russia" else arms.REBEL_LOOKS),"strap":Look("8a7a4c" if army=="russia" else "7b6b45",.93,0,.25,.13,.13)}
        return [Piece(name,gun,(-.066,-.100,tip[2]-.010),(.056,.200,.260),.0010,4600,600,1.4,.004,
                      arms.varnish if army=="rebels" else None,looks,trim=muzzle(tip,r)),
                Piece(name+" leg",pk_leg(long),(-.014,-.030,-.014),(.014,.030,long+.006),.0007,170,24,1.4,.004,looks=looks),
                Piece(name+" magazine",pk_box,(-.070,-.176,-.226),(.208,.090,-.116),.0011,1500,170,1.3,.010,looks=looks)]
    looks = {**arms.CHINESE_LOOKS,"bright":Look("8d8b84",.34,.75,.4,.06,.03,"b9b7b0")}
    return [Piece(name,qjy201,(-.070,-.114,-.845),(.052,.212,.262),.0010,4800,620,1.4,.004,looks=looks,trim=muzzle(tip,.0118)),
            Piece(name+" leg",qjy_leg,(-.014,-.022,-.292),(.014,.024,.014),.0007,170,24,1.4,.004,looks=looks),
            Piece(name+" magazine",qjy_bag,(-.066,-.140,-.232),(.126,.102,-.120),.0009,1300,150,1.4,.012,looks=arms.CHINESE_LOOKS)]
