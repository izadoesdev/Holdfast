"""I6 rifles in the shared glove pose. Y up, -Z forward, in Prop metres.

Overall lengths set the scale of the side views. Keep the butt on the same
shoulder as the line rifle and the rear of the fore-end in the supporting palm.
The shorter span between hands on the two wooden rifles goes into the fore-end.
"""
from math import pi

import numpy as np

import arms
from arms import BORE, Feed, RIGHT, Weapon, mm, pin, pistol_grip, rail, slots, trigger, well
from sights import CHEVRONS, CROSS, Sight
from soldier import Clay, Look, Piece, capsule, plate, rod, slab, turned

M110, SVD, QBU, M76 = -.784, -.980, -.743, -.890
WEAPONS = {
    "US Marksman rifle":Weapon(arms.WEAPONS["US Rifle"].feed._replace(bolt=(-.026,.079,.002)),
                               eye=(0,.1300,.0220), sight=Sight(.0185,.3550,.1000,CROSS,.0050), muzzle=(0,BORE,M110)),
    # PSO-1: 24 mm at 4x.
    "RU Marksman rifle":Weapon(Feed((0,-.026,-.180),7,(-.0135,-.026,-.179),RIGHT,(0,.38,-.93),(0,.052,-.094),(.034,.074,-.202),hinge=(0,.035,-.218)),
                               eye=(-.0080,.1260,.0550), sight=Sight(.0220,.3350,.1040,CHEVRONS,.0030), muzzle=(0,BORE,SVD)),
    "CN Marksman rifle":Weapon(arms.WEAPONS["CN Rifle"].feed,
                               eye=(0,.1350,.0100), sight=Sight(.0185,.2690,.1020,CROSS,.0050), muzzle=(0,BORE,QBU)),
    "FT Marksman rifle":Weapon(Feed((0,-.013,-.178),3,(-.0135,-.013,-.177),RIGHT,(0,.38,-.93),(0,.064,-.094),(.035,.0862,-.2262),hinge=(0,.048,-.221)),
                               eye=(-.0050,.1410,.0910), sight=Sight(.0220,.3100,.1190,CHEVRONS,.0030), muzzle=(0,BORE,M76)),
}


def glass(c,x,y,front,back,objective,eyepiece):
    """Recessed glass and the dark lip that catches the light at either end."""
    if not c.plain:
        for z,r,d in ((front,objective,1),(back,eyepiece,-1)):
            c.cut(rod(c.p,(x,y,z-d*.005),(x,y,z+d*.006),r-.0030),material="lens")


def turrets(c,x,y,z,r):
    p = c.p
    c.add(rod(p,(x,y,z),(x,y+.034,z),r,edge=.0014),"sight")
    c.add(rod(p,(x,y,z),(x+.032,y,z),r*.92,edge=.0014),"sight")
    if c.plain:
        return
    # Fluted cap above a fine silver index ring.
    spin = np.arctan2(c.x-x,c.z-z)
    out = np.hypot(c.x-x,c.z-z)
    c.cut(np.maximum(np.maximum(np.abs((spin*22/(2*pi))%1-.5)*.004-.0008,np.abs(out-r)-.0014),y+.025-c.y))
    c.stain(np.maximum(np.abs(c.y-y-.021)-.0011,np.abs(out-r)-.0020),"bright")


def rail_scope(c,z,y,front,back,bell,base):
    """The long flared objectives on the M110 and QBU, clear of the top rail."""
    p = c.p
    c.add(rod(p,(0,y,front),(0,y,front+.037),bell,edge=.0012),"sight")
    c.add(rod(p,(0,y,front+.035),(0,y,z-.060),bell,.0155),"sight",.001)
    c.add(rod(p,(0,y,z-.065),(0,y,back-.066),.0155),"sight")
    c.add(rod(p,(0,y,back-.079),(0,y,back-.038),.0170,.0205),"sight")
    c.add(rod(p,(0,y,back-.040),(0,y,back),.0215),"sight")
    c.add(rod(p,(0,y,back-.062),(0,y,back-.046),.0220),"black")
    c.add(slab(p,(0,y,z),(.018,.018,.019),.006),"sight",.002)
    turrets(c,0,y,z,.0132)
    # An open bridge between the two rings.
    c.add(slab(p,(0,base+.004,z),(.0165,.006,.060),.002),"receiver")
    for at in (z-.046,z+.046):
        c.add(rod(p,(0,y,at-.009),(0,y,at+.009),.0195),"receiver")
        c.add(slab(p,(0,(base+y)/2,at),(.010,(y-base)/2,.009),.002),"receiver")
        if not c.plain:
            c.add(slab(p,(0,y,at),(.0230,.0030,.0085),.001),"receiver")
            pin(c,at,base+.005,.0050,.0180,"black")
    if c.plain:
        return
    glass(c,0,y,front,back,bell,.0215)
    spin,out = np.arctan2(c.x,c.y-y),np.hypot(c.x,c.y-y)
    c.cut(np.maximum(np.abs((spin*24/(2*pi))%1-.5)*.006-.0013,
                     np.maximum(np.abs(out-.022)-.0018,np.abs(c.z-back+.054)-.007)))
    for at,r in ((front+.008,bell),(front+.032,bell),(back-.010,.0215)):
        c.cut(np.maximum(np.abs(c.z-at)-.0008,np.abs(out-r)-.0012))


def folded_rest(c,z,reach):
    """Paired legs up against the fore-end in the carried pose."""
    p = c.p
    c.add(slab(p,(0,.019,z),(.018,.014,.024),.004),"black")
    pin(c,z,.015,.007,.023)
    for side in (-1,1):
        x = side*.0170
        c.add(rod(p,(x,.015,z),(x,.015,z+reach),.0062),"steel")
        c.add(rod(p,(x,.015,z+reach*.10),(x,.015,z+reach*.56),.0080),"black")
        c.add(rod(p,(x,.015,z+reach*.93),(x,.015,z+reach),.0100,.0120),"rubber")
        if not c.plain:
            c.add(capsule(p,(x,.010,z),(x,.006,z+reach*.37),.0030),"steel")
            c.add(rod(p,(x,.015,z+reach*.55),(x,.015,z+reach*.62),.0090),"black")


# Army overall length without the can, stock in. Level view for the sand
# finish, rail covers, folded rest and stock, omitting the clip-on night optic.
# https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M110-Semi-Automatic-Sniper-System/
# https://usgroundforces.blogspot.com/2014/11/m110-sass.html
def m110(c):
    p,ax = c.p,np.abs(c.x)
    c.add(rod(p,(0,BORE,M110+.051),(0,BORE,-.518),.0100),"can")
    c.add(rod(p,(0,BORE,M110),(0,BORE,M110+.067),.0122,edge=.0011),"park")
    c.add(rod(p,(0,BORE,-.592),(0,BORE,-.539),.0150),"receiver")
    # Four rails. The broad, ribbed covers stop short of the front pair of studs.
    c.add(rod(p,(0,BORE,-.557),(0,BORE,-.205),.0220),"receiver")
    rail(c,.088,-.552,-.014,"receiver")
    rails = Clay(arms.shift(p,y=BORE),c.plain)
    for angle in (-90,90,180):
        rail(rails,.0285,-.539,-.225,"receiver",turn=turned("z",angle))
    c.add(rails.d,"receiver")
    for s in (-1,1):
        c.add(slab(p,(s*.025,BORE,-.314),(.0055,.019,.080),.004),"polymer")
    folded_rest(c,-.456,-.151)
    # Receiver with a stepped magazine housing and its flared lip.
    c.add(plate(p,mm((-220,81),(-25,81),(-11,74),(10,73),(10,41),(-13,31),(-215,31)),.0188,.0030),"receiver",.002)
    c.add(plate(p,mm((-208,36),(-8,36),(-21,7),(-52,4),(-112,4),(-114,-29),(-203,-23)),.0174,.0025),"receiver")
    c.add(plate(p,mm((-205,-17),(-112,-22),(-112,-30),(-205,-24)),.0190,.002),"receiver")
    pistol_grip(c,mm((-55,6),(-15,11),(-13,-11),(27,-79),(23,-86),(-18,-96),(-23,-87),(-19,-82),(-42,-37),(-49,-35),(-47,-28),(-55,-18)),.0147,"grip")
    trigger(c,-.082,.005,guard="receiver",length=.062,low=.032,back=.50)
    c.add(slab(p,(0,.079,.002),(.028,.0045,.008),.002),"black")
    # Fixed stock with its recessed wheel, rear sling eye and rubber pad.
    c.add(plate(p,mm((0,76),(237,76),(244,-45),(229,-51),(36,20),(0,24)),.0196,.008),"polymer")
    c.add(plate(p,mm((234,76),(243,74),(245,-48),(236,-51)),.020,.0035),"rubber")
    pin(c,.207,.013,.018,.020,"black")
    pin(c,.021,.032,.006,.020,"park")
    rail_scope(c,-.132,.130,-.333,.022,.024,.088)
    well(c,*arms.M7_WELL)
    if c.plain:
        return c
    c.cut(rod(p,(0,BORE,M110-.006),(0,BORE,M110+.026),.0058),material="soot")
    c.cut(np.maximum(np.hypot(np.maximum(np.abs(c.z-M110-.021)-.009,0),c.y-BORE)-.0033,.005-ax),material="soot")
    out = np.hypot(c.x,c.y-BORE)
    for at,r in ((M110+.041,.0122),(M110+.047,.0122),(-.583,.0150)):
        c.cut(np.maximum(np.abs(c.z-at)-.0010,np.abs(out-r)-.0014))
    c.cut(np.maximum(np.maximum(np.abs((c.z/.0125)%1-.5)*.0125-.0010,.0285-ax),np.abs(c.z+.314)-.074))
    slots(c,.075,-.546,-.225,.014,.014,.020,.0036,deep=.008)
    for at in (-.459,-.505):
        pin(c,at,BORE,.0045,.029)
    # Dark port seam, raised deflector, takedown pins and lever.
    c.cut(slab(p,(.018,.059,-.153),(.002,.011,.043),.0015),material="park")
    c.add(slab(p,(.017,.056,-.153),(.002,.007,.040),.001),"receiver")
    c.add(plate(p,mm((-112,48),(-112,72),(-97,63),(-97,48)),.005,.001,.019),"receiver")
    for z,y,r in ((-.204,.031,.005),(-.102,.028,.004),(-.033,.020,.006),(-.015,.032,.005)):
        pin(c,z,y,r,.018,"can")
    c.add(slab(p,(0,.019,-.039),(.021,.003,.010),.001),"can")
    c.cut(np.maximum(np.maximum(np.abs(np.hypot(c.z-.207,c.y-.013)-.013)-.0014,.019-ax),ax-.024))
    return c


# QBU-191. The barrel reference is 500 mm. Estimate the overall reach by
# adding the difference from the 368 mm QBZ in arms.py at the same stock setting.
# https://www.mnd.gov.tw/en/File/46617#page=48
# https://k.sina.cn/article_1658898823_62e0c98700101cp8b.html (side illustration)
# https://pbs.twimg.com/media/FweWTysakAAhe00.jpg (CCTV field photograph)
def qbu191(c):
    p,ax = c.p,np.abs(c.x)
    arms.qbz_receiver(c)
    arms.qbz_stock(c)
    c.cut(plate(p,mm((154,16),(161,23),(202,23),(204,-15),(197,-20),(167,-6)),.05,.005))
    rail(c,.090,-.526,-.050,"receiver")
    # Long faceted shroud with two ranks of slots and a raised rear ferrule.
    shroud = plate(p,mm((-538,36),(-538,79),(-528,85),(-218,85),(-212,80),(-212,30),(-524,30)),.023,.0035)
    c.add(np.maximum(shroud,ax+.60*np.abs(c.y-BORE)-.034),"receiver")
    c.add(slab(p,(0,BORE,-.226),(.024,.028,.013),.005),"black")
    c.add(rod(p,(0,BORE,QBU+.060),(0,BORE,-.526),.0092),"steel")
    c.add(rod(p,(0,BORE,-.562),(0,BORE,-.530),.0125),"black")
    c.add(slab(p,(0,.069,-.541),(.012,.014,.013),.003),"black")
    arms.qbz_flash_hider(c,QBU,QBU+.071)
    folded_rest(c,-.514,.169)
    c.add(slab(p,(0,.094,-.491),(.012,.006,.032),.002),"black")
    pin(c,-.512,.096,.006,.014)
    rail_scope(c,-.118,.135,-.259,.010,.0265,.090)
    well(c,-.2006,-.1254,.0130,.0520,.0123,0.)
    if c.plain:
        return c
    slots(c,.072,-.507,-.251,.023,.029,.036,.0030,deep=.011)
    slots(c,.052,-.485,-.259,.023,.040,.046,.0042,deep=.011)
    c.cut(np.maximum(np.maximum(np.abs(c.y-.040)-.001,.0185-ax),np.abs(c.z+.384)-.129))
    for at in (-.515,-.503,-.232):
        pin(c,at,BORE,.0038,.022)
    c.add(slab(p,(0,.101,-.483),(.005,.003,.021),.001),"steel")
    return c


def side_scope(c,z,y,x,front,back):
    """Offset side mount, short objective and ribbed rubber eyecup."""
    p = c.p
    c.add(slab(p,(-.019,.059,z),(.004,.012,.066),.002),"steel")
    c.add(slab(p,(-.024,.068,z),(.004,.015,.052),.002),"sight")
    for at in (z-.038,z+.038):
        c.add(slab(p,(-.024,(y+.064)/2,at),(.0045,(y-.064)/2,.009),.002),"sight")
        c.add(slab(p,(-.013,y-.013,at),(.015,.006,.010),.002),"sight")
    c.add(rod(p,(x,y,front),(x,y,back-.086),.0145),"sight")
    c.add(rod(p,(x,y,front),(x,y,front+.065),.0175),"sight")
    c.add(slab(p,(x,y,z),(.019,.020,.027),.005),"sight",.002)
    turrets(c,x,y,z,.0122)
    c.add(rod(p,(x,y,back-.126),(x,y,back-.083),.0145,.021),"sight")
    c.add(rod(p,(x,y,back-.089),(x,y,back-.019),.021,.019),"rubber")
    c.add(rod(p,(x,y,back-.023),(x,y,back),.017,.025),"rubber")
    if c.plain:
        return
    glass(c,x,y,front,back,.0175,.025)
    out = np.hypot(c.x-x,c.y-y)
    for a in (.009,.015):
        c.cut(np.maximum(np.abs(c.z-back+a)-.0018,np.abs(out-.021)-.0045))
    for at in (front+.007,front+.017,front+.057,back-.092):
        c.cut(np.maximum(np.abs(c.z-at)-.0012,np.abs(out-.019)-.0032))
    spin = np.arctan2(c.x-x,c.y-y)
    c.cut(np.maximum(np.abs((spin*15/(2*pi))%1-.5)*.008-.0010,
                     np.maximum(np.abs(out-.020)-.0015,np.abs(c.z-back+.054)-.025)))
    c.add(capsule(p,(-.029,.064,z-.032),(-.029,.056,z+.010),.003),"black")


def front_post(c,tip):
    """The tall post behind the slotted muzzle. Its window survives thinning."""
    p = c.p
    q = arms.shift(p,z=tip)
    c.add(rod(p,(0,BORE,tip+.063),(0,BORE,-.244),.0082),"steel")
    c.add(rod(p,(0,BORE,tip),(0,BORE,tip+.077),.0109,edge=.001),"black")
    c.add(rod(p,(0,BORE,tip+.067),(0,BORE,tip+.113),.0120),"black")
    c.add(plate(q,mm((71,51),(74,104),(80,108),(89,108),(93,95),(112,67),(112,42),(104,42),(101,55)),.0075,.002),"black")
    c.cut(plate(q,mm((78,71),(78,88),(87,88),(98,71)),.024,.0030))
    c.add(slab(q,(0,.102,.083),(.010,.007,.010),.002),"black")
    if c.plain:
        return
    c.cut(slab(q,(0,.106,.083),(.006,.009,.014),.001))
    c.add(rod(q,(0,.096,.083),(0,.105,.083),.0013),"steel")
    pin(c,tip+.082,.091,.003,.008)
    c.cut(rod(q,(0,BORE,-.006),(0,BORE,.049),.0054),material="soot")
    spin = np.arctan2(c.x,c.y-BORE)
    c.cut(np.maximum(np.abs((spin*5/(2*pi))%1-.5)*.012-.0021,np.abs(q[:,2]-.027)-.020),material="soot")
    out = np.hypot(c.x,c.y-BORE)
    for a in (.057,.063):
        c.cut(np.maximum(np.abs(q[:,2]-a)-.0013,.0091-out))


# SVD and PSO-1, early laminated stock with a strapped cheek pad.
# https://weaponsystems.net/system/486-Dragunov%20SVD
# https://photo.weaponsystems.net/image/s-carousel/n-fa_sr_svd_p01.jpg/--/img/ws/fa_sr_svd_p01.jpg
def svd(c):
    p = c.p
    front_post(c,SVD)
    # Two openings in the stock, the long lower spar and a swelling heel.
    stock = plate(p,mm((-62,33),(-8,49),(245,48),(239,-65),(77,-40),(43,-40),(30,-52),(-25,-65),(-32,-60),(-37,-16),(-58,-4)),.0186,.006)
    c.add(stock,"wood")
    c.cut(plate(p,mm((-7,1),(-11,25),(121,25),(131,14),(130,-24),(39,-30),(17,-29)),.040,.008),.003)
    c.cut(plate(p,mm((178,25),(221,25),(220,-17),(212,-22),(177,-21)),.040,.007),.002)
    c.add(plate(p,mm((237,48),(245,48),(240,-65),(232,-64)),.0186,.002),"black")
    c.add(slab(p,(0,.060,.111),(.024,.014,.060),.010),"leather")
    c.add(slab(p,(0,.035,.121),(.021,.017,.009),.002),"black")
    # Low arched cover, the shallow right-hand recess and the rear sight.
    c.add(plate(p,mm((-254,77),(-10,77),(0,70),(1,40),(-42,32),(-61,17),(-230,17),(-254,29)),.017,.002),"receiver")
    c.add(slab(p,(0,.072,-.124),(.016,.011,.119),.008),"black")
    c.add(plate(p,mm((-318,74),(-312,93),(-254,92),(-236,77)),.011,.002),"black")
    c.add(slab(p,(0,.093,-.277),(.008,.003,.035),.001,turned("x",3)),"steel")
    c.add(capsule(p,(.012,.074,-.195),(.034,.074,-.202),.0048),"steel")
    trigger(c,-.090,.019,guard="black",low=.037,length=.073,back=.56)
    c.add(plate(p,mm((-132,20),(-119,20),(-122,1),(-128,-10),(-132,-8)),.006,.002),"steel")
    # Slightly tapered laminated cheeks around the long cylinder.
    c.add(rod(p,(0,.077,-.672),(0,.077,-.537),.0083),"steel")
    c.add(slab(p,(0,.069,-.656),(.011,.018,.015),.003),"black")
    c.add(rod(p,(0,BORE,-.673),(0,BORE,-.637),.012),"black")
    wood = plate(p,mm((-592,87),(-322,90),(-310,80),(-247,78),(-247,32),(-288,30),(-394,38),(-587,38)),.022,.006)
    c.add(np.maximum(wood,np.hypot(c.x,np.maximum(np.abs(c.y-.063)-.009,0))-.0225),"wood")
    for z in (-.587,-.250):
        c.add(slab(p,(0,.061,z),(.023,.028,.006),.005),"black")
    side_scope(c,-.146,.126,-.008,-.280,.055)
    well(c,-.220,-.131,.017,.046,.014)
    if c.plain:
        return c
    # Two staggered rows of broad black vents through the reddish laminate.
    for y,start,count in ((.055,-.560,3),(.070,-.586,3)):
        slots(c,y,start,start+.055*count,.022,.026,.055,.0043,deep=.011)
    c.cut(np.maximum(np.abs(c.x)-.0006,np.maximum(np.abs(wood)-.002,.083-c.y)))
    c.cut(slab(p,(.017,.070,-.167),(.0035,.0065,.041),.002),material="steel")
    c.cut(slab(p,(.017,.041,-.136),(.0016,.005,.059),.002))
    c.add(plate(p,mm((-111,35),(-114,42),(-48,57),(-45,46)),.002,.001,.017),"black")
    for z,y in ((-.236,.046),(-.050,.051),(-.029,.047),(.121,.028)):
        pin(c,z,y,.004,.021 if z>0 else .017)
    return c


def svd_magazine(c):
    """A slight curve and a slanted floor under the stamped grid."""
    c.add(plate(c.p,mm((-218,43),(-133,43),(-134,-23),(-139,-70),(-226,-52),(-220,-17)),.013,.0025),"magazine")
    arms.lips(c,-.218,-.133,.043,(.022,.054,.0062,"brass"))
    floor = mm((-226,-46),(-138,-64),(-138,-71),(-228,-53))
    c.add(plate(c.p,floor,.014,.001),"black")
    if c.plain:
        return c
    for i in range(4):
        z = -.147-i*.019
        for y,h in ((.001,.009),(-.032+i*.002,.018-i*.002)):
            c.cut(np.maximum(slab(c.p,(0,y,z+.065*y),(.02,h,.007),.002),.0115-np.abs(c.x)),material="black")
    return c


# Zastava M76 with the ZRAK sight, solid pale furniture and a short straight box.
# https://www.smallarmssurvey.org/sites/default/files/SAS_weapons-sniper-rifles-M76.pdf
# https://www.rockislandauction.com/detail/85/3390/zastava-m76-designated-marksman-rifle-with-zrak-onm76b-scope
# https://weaponsystems.net/system/971-AA05%20-%20M76
def m76(c):
    p,ax = c.p,np.abs(c.x)
    front_post(c,M76)
    arms.ak_action(c,False,catch=.005)
    # Heavy slab sides with the swept lower edge and a recessed panel.
    c.add(plate(p,mm((-250,77),(-137,77),(-128,44),(-132,22),(-247,31)),.0178,.002),"receiver")
    c.add(plate(p,mm((-131,40),(-131,23),(0,21),(2,41)),.0158,.0015),"receiver")
    c.add(slab(p,(0,.015,-.033),(.017,.008,.033),.003),"black")
    pistol_grip(c,mm((-64,11),(-3,12),(-10,-9),(-6,-24),(23,-55),(24,-61),(-25,-79),(-30,-64),(-41,-33),(-53,-9),(-65,0)),.016,"wood",False)
    # A narrow wrist running into the sloping comb and broad rubber heel.
    stock = plate(p,mm((0,66),(48,65),(229,67),(237,62),(233,-46),(222,-48),(72,-4),(45,-9),(24,13),(0,22)),.021,.009)
    broad = np.interp(c.z,(0,.052,.163,.234),(.015,.016,.019,.021))
    c.add(np.maximum(stock,ax-broad),"wood")
    c.add(plate(p,mm((230,67),(245,66),(240,-52),(225,-49)),.021,.005),"rubber")
    # Paired wood covers. The three characteristic windows straddle the seam.
    c.add(rod(p,(0,.081,-.564),(0,.081,-.266),.0085),"steel")
    c.add(rod(p,(0,BORE,-.594),(0,BORE,-.542),.0125),"black")
    c.add(plate(p,mm((-596,64),(-561,88),(-542,88),(-542,57)),.010,.002),"black")
    c.add(plate(p,mm((-435,36),(-250,32),(-250,78),(-435,76)),.023,.007),"wood")
    c.add(slab(p,(0,.083,-.361),(.0185,.016,.074),.008),"wood")
    for at in (-.437,-.248):
        c.add(slab(p,(0,.064,at),(.022,.030,.005),.004),"black")
    c.add(plate(p,mm((-290,76),(-290,100),(-271,104),(-232,96),(-225,82)),.012,.0016),"receiver")
    c.add(slab(p,(0,.104,-.258),(.007,.003,.035),.001,turned("x",4)),"steel")
    pin(c,-.280,.096,.004,.013)
    side_scope(c,-.103,.141,-.005,-.219,.091)
    well(c,-.223,-.133,.022,.060,.014)
    if c.plain:
        return c
    c.cut(np.maximum(slab(p,(0,.047,-.202),(.024,.006,.037),.002,turned("x",5)),.0155-ax))
    slots(c,.071,-.429,-.297,.021,.028,.044,.004,deep=.013)
    c.cut(np.maximum(np.abs(c.y-.071)-.0007,np.maximum(.015-ax,np.abs(c.z+.361)-.070)))
    c.cut(np.maximum(np.maximum(np.abs((c.z/.006)%1-.5)*.006-.0006,.105-c.y),np.abs(c.z+.257)-.023))
    c.add(np.hypot(np.hypot(c.z-.125,c.y+.021)-.011,c.x)-.002,"steel")
    c.add(slab(p,(0,-.016,.125),(.005,.006,.015),.002),"black")
    c.add(slab(p,(-.022,.139,-.103),(.003,.007,.012),.001),"park")
    return c


def m76_magazine(c):
    c.add(plate(c.p,mm((-221,56),(-135,56),(-138,-47),(-223,-32)),.013,.002),"magazine")
    arms.lips(c,-.221,-.135,.056,(.024,.057,.0060,"brass"))
    c.add(plate(c.p,mm((-136,-43),(-137,-48),(-225,-33),(-225,-28)),.0145,.001),"steel")
    if not c.plain:
        for z in (-.148,-.179,-.201):
            c.coat(np.maximum(np.abs(c.z-z-.025*c.y)-.002,np.maximum(.010-np.abs(c.x),np.abs(c.y+.005)-.026)),.0014,"magazine",.0008)
    return c


def pieces(army):
    from people import ARMIES
    tag = ARMIES[army][0]
    name = tag+" Marksman rifle"
    tip = WEAPONS[name].muzzle
    # The M110 carries a straight steel box with the M7's silhouette. China
    # shares its actual magazine, grip, receiver and stock with the line rifle.
    if tag=="US":
        body,box,r = m110,arms.m7_magazine,.0122
        looks = {**arms.WEAPON_LOOKS,"magazine":Look("424143",.39,.60,.55,.08,.04,"928d86")}
        detail = None
    elif tag=="RU":
        body,box,r = svd,svd_magazine,.0109
        looks = {**arms.RUSSIAN_LOOKS,"leather":Look("412b22",.56,0,.32,.13,.08),
                 "sight":Look("565449",.42,.28,.55,.06,.04,"aaa193")}
        detail = arms.lacquered("401b13","844124","b19061",.17)
    elif tag=="CN":
        body,box,r = qbu191,arms.qbz_magazine,.0109
        looks,detail = arms.CHINESE_LOOKS,None
    else:
        body,box,r = m76,m76_magazine,.0109
        looks = {**arms.REBEL_LOOKS,"sight":Look("232321",.42,.35,.55,.06,.04,"85847f")}
        detail = arms.shellac
    return [
        Piece(name,body,(-.044,-.107,tip[2]-.010),(.050,.187,.256),.0009,4100,540,1.25,.004,
              detail,looks,version=2,trim=arms.muzzle(tip,r)),
        Piece(name+" magazine",box,(-.022,-.158,-.272),(.022,.068,-.105),.0008,460,44,1.25,.004,looks=looks),
    ]
