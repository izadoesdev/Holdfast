"""Rebel HZJ79 with a field-mounted Type 63. Metres, facing aft in the bind pose.

The pickup body, mirrors, running gear and door dimensions are in hzj79.py.
Field examples vary. The pedestal, orientation, finish and tube spacing are
visual estimates, and the order of the twelve exits is for the game's animation.
https://i.imgur.com/KU8uBzh.jpg
https://missilery.info/files/g/s.gurov/19/10/20/03sayt.jpg
https://weaponsystems.net/system/1452-Type%2063
Front lips, separate tiers, top frames and the circular side gear cover
https://commons.wikimedia.org/wiki/File:Type1963_107mm_Rocket_Launcher.jpg
https://commons.wikimedia.org/wiki/File:H12_Type_63_multiple_rocket_launcher.JPG
Rear angle, collars, handwheels and trunnions
https://s3-ap-southeast-2.amazonaws.com/awm-media/collection/REL36049/screen/3800580.JPG
"""

from armour import SIDES, circle, rotation
from hzj79 import pickup, section


PAN = (0,1.087,1.828)
PIVOT = (0,1.706,PAN[2])
TIP = (0,PIVOT[1],2.518)
BACK = 1.382


def bed(m):
    p=m.body
    d=m.parts["Detail"]
    for s in SIDES:
        p.rounded((s*.371,.855,1.635),(.082,.083,1.928),"alloy",.008)
        for z in (.704,1.186,2.218,2.478):
            d.block((s*.371,.907,z),(.11,.024,.094),"steel",.006)
            d.stud((s*.371,.92,z),r=.017,tile="alloy")
        for z in (1.375,2.284):
            p.bar((s*.398,.90,z),(s*.187,1.024,PAN[2]),.072,.09,"stand")
        # A worn cover secured forward of the turntable.
        d.rounded((s*.233,.992,.886),(.346,.195,.493),"canvas",.048,cut=.055)
        for z in (.753,1.025):
            d.rounded((s*.232,.99,z),(.361,.217,.037),"web",.013)
            d.rounded((s*.2,1.104,z),(.074,.016,.045),"alloy",.005)
    for z in (1.454,1.828,2.206):
        p.rounded((0,.944,z),(.948,.095,.102),"stand",.009)
    p.lathe((0,.964,PAN[2]),PAN,[(0,.314),(.33,.314),(.41,.241),(.82,.234),(1,.255)],"stand",40)
    for a,b in circle(12):
        d.stud((.274*a,1.006,PAN[2]+.274*b),r=.015,tile="steel")


def yoke(m):
    z=PAN[2]
    h=PIVOT[1]
    p=m.joint("Turret",PAN)
    d=m.joint("Turret_Detail",PAN)
    p.pipe(PAN,(0,1.164,z),.262,"mount",n=40)
    p.rounded((0,1.176,z),(.762,.081,.357),"mount",.018)
    for s in SIDES:
        section(p,s,.318,.368,[(z-.24,1.184),(z+.228,1.184),(z+.173,1.298),
                (z+.091,h+.029),(z+.046,h+.088),(z-.058,h+.088),(z-.098,h+.048),
                (z-.174,1.288)],"mount")
        d.bar((s*.373,1.235,z-.177),(s*.373,h,z-.049),.024,.029,"edge")
        d.bar((s*.373,1.235,z+.195),(s*.373,h,z+.043),.024,.029,"edge")
        p.pipe((s*.292,h,z),(s*.397,h,z),.096,"stand",cap="mount",n=24)
        p.pipe((s*.393,h,z),(s*.415,h,z),.051,"steel",cap="edge",n=18)
        for a,b in circle(8):
            d.stud((s*.397,h+.073*a,z+.073*b),(s,0,0),.009,"weld")
        for i in range(-2,3):
            d.stud((s*.381,1.243,z+.061*i),(s,0,0),.011,"steel")
    # Scalloped gear housing and two distinct manual controls.
    d.pipe((-.364,1.488,z),(-.406,1.488,z),.153,"stand",n=32)
    d.pipe((-.406,1.488,z),(-.414,1.488,z),.121,"mount",n=32)
    for s,y,offset,r in ((-1,1.483,.01,.131),(1,1.284,-.085,.095)):
        x=s*.502
        d.pipe((s*.345,y,z+offset),(x,y,z+offset),.028,"alloy",n=16)
        d.ring((x,y,z+offset),r,.012,"steel",rotation(z=90),24)
        for a,b in circle(3):
            d.pipe((x,y,z+offset),(x,y+r*a,z+offset+r*b),.008,"mount",n=7)
        d.pipe((x,y+r,z+offset),(x+s*.083,y+r,z+offset),.013,"rubber",n=10)
    d.rounded((-.406,1.594,z-.172),(.096,.158,.104),"mount",.012)
    d.pipe((-.415,1.584,z-.171),(-.415,1.803,z-.171),.033,"alloy",n=14)
    d.pipe((-.415,1.79,z-.205),(-.415,1.79,z-.131),.04,"mount",cap="optic",n=14)
    m.hit("Turret",(0,1.553,z+.085),(.793,.869,1.173))


def rack(m):
    p=m.joint("Cradle",PIVOT)
    barrel=m.joint("Emitter",TIP)
    z=PIVOT[2]
    h=PIVOT[1]
    for i in range(12):
        row,col=divmod(i,4)
        x=(col-1.5)*.136
        y=h+(.17*(1-row))
        m.joint(f"Tube{i:02}",(x,y,TIP[2]))
        barrel.lathe((x,y,BACK),(x,y,TIP[2]),
                     [(0,.063),(.049,.063),(.052,.058),(.96,.058),(.986,.061),(1,.061),
                      (1,.0535),(.846,.0535)],"tube",24,top="night",
                     side={(6,j):"coal" for j in range(24)})
        barrel.pipe((x,y,BACK+.002),(x,y,BACK-.013),.052,"alloy",cap="night",n=20)
        barrel.ring((x,y,TIP[2]-.004),.058,.003,"steel",rotation(x=90),24)
        for band in (BACK+.085,z+.186):
            barrel.pipe((x,y,band-.024),(x,y,band+.024),.063,"mount",n=20)
    for s in SIDES:
        p.pipe((s*.246,h,z),(s*.321,h,z),.063,"steel",n=20)
        for i in (-1,0,1):
            y=h+i*.17
            p.rounded((s*.284,y,z-.067),(.041,.122,.626),"mount",.014)
            for k in range(6):
                a=z-.305+k*.091
                p.pipe((s*.302,y,a),(s*.307,y,a),.031,"edge",cap="alloy",n=14)
                p.pipe((s*.307,y,a),(s*.309,y,a),.025,"coal",n=14)
        for a in (z-.319,z+.185):
            p.block((s*.276,h,a),(.023,.488,.041),"edge",.005)
            for i in (-1,0,1):
                p.stud((s*.289,h+i*.17,a),(s,0,0),.01,"steel")
    for a in (z-.319,z+.185):
        for i in (-1,1):
            p.rounded((0,h+i*.238,a),(.576,.022,.054),"mount",.006)
            p.block((0,h+i*.086,a),(.541,.024,.071),"stand",.004)
            for x in (-.22,.22):
                p.stud((x,h+i*.249,a),(0,i,0),.011,"weld")
    for x in (-.264,.264):
        p.rounded((x,h+.237,z-.065),(.027,.027,.539),"edge",.006)
        p.handle((x,h+.245,z-.213),.134,.05,.009,"stand",rotation(y=90))
    p.tube([(.286,h-.169,z-.37),(.33,h-.21,z-.415),(.348,h-.245,z-.35),
            (.347,h-.181,z-.219),(.338,h-.122,z-.1)],.014,"rubber",8)


def type63():
    m=pickup("FreeBranik",dict(hull="b79b70",panel="ad936e",mount="50563b",
              stand="373e2d",edge="66694c",tube="43482f",canvas="6c624b"))
    bed(m)
    yoke(m)
    rack(m)
    exits=[m.parts[f"Tube{i:02}"].pivot for i in range(12)]
    assert len({tuple(p) for p in exits})==12 and all(abs(p.z-TIP[2])<1e-5 for p in exits)
    return m


def master():
    type63().build(dust=.56,service=.83,
                   wear=[((s*.818,.147,.647),(5.,1.76,3.8)) for s in SIDES]+
                        [((0,-2.698,1.166),(1.77,8.,5.))],
                   fuel=[(.869,-.36,.861)],exhaust=((-.63,-2.752,.433),(4.,4.,4.)))
