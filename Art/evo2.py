"""ChinaScoutDrone. Unarmed EVO II Pro Enterprise in flight, top port capped.

https://shop.autelrobotics.com/pages/evo-ii-pro-enterprise-specifications-aircraft
https://shop.autelrobotics.com/products/evo-ii-pro-6k-enterprise-bundle-v3
https://www.autelrobotics.com/wp-content/uploads/2025/01/EN_EVO-II-Enterprise-V3-Multi-rotor-Drone-User-Manual_V2.1.pdf
https://shop.autelrobotics.com/pages/evo-ii-enterprise-specification
https://geobauen.com/wp-content/uploads/2023/07/EVOIIEnterpriseV3Grey.pdf#page=2

The V3 manual, pp. 5 and 35-39, shows the 266.5 mm 1042 propellers, sensing
arrays, airframe and ports. Autel lists a 427 mm diagonal and 506 x 620 x
111 mm unfolded including props. The split between the front and rear spans,
height stagger, body sections and optical sizes are estimated from the photos
in Logs/evo2/SOURCES.md. Use the full swept width, with the oblique blades
at rest giving the nominal length. The fore-aft sweep during rotation is
longer. The grey Pro is a commercial proxy. PLA issue is unconfirmed.
All working dimensions in mm. Origin between the four motors. -Z forward.
"""
from math import acos, sqrt

from armour import Assembly, SIDES, Vector, circle, rotation
from mavic3e import beam, lens, loft, metres, rotor


RADIUS = 266.5/2
FRONT, REAR = 620/2-RADIUS, 156.
Z = .5*sqrt(427**2-(FRONT+REAR)**2)
PHASE = acos((506/2-Z)/RADIUS)
GIMBAL = (0,-28,-102)
BLADE = (
    (8.5,4.4,1.55,0,6),(15.8,4.75,1.48,.15,10),(21.3,6.8,1.38,.25,16),
    (28,10.6,1.32,.4,19),(40,12.3,1.24,.43,20),(55,12.6,1.12,.28,18),
    (77,11.65,.94,-.23,15),(99,10.1,.86,-.47,14),(118,8.55,.72,.38,11),
    (128,6.5,.59,1.78,10),(132.2,4.1,.54,2.5,9),(133.18,1.8,.44,2.6,8))


def shell(p,d):
    # Long pill-shaped brow carried above the open gimbal. The lower
    # moulding steps away from it at the hinge and down to the rear arms.
    rings = []
    for z,w,base,top in ((-121,31,5,18),(-120,37,3,21),(-117,41,1,24),
                         (-112,43,0,29),(-104,43,0,33),(-90,43,0,36),
                         (-59,43,0,37),(-39,42,0,36),(-17,41,-1,34),
                         (-6,38,-2,32),(4,35,-3,30)):
        section = ((1,.41),(.995,.29),(.96,.13),(.91,.047),(.83,0),
                   (-.83,0),(-.91,.047),(-.96,.13),(-.995,.29),(-1,.41),
                   (-.986,.68),(-.93,.86),(-.82,.955),(-.62,.995),
                   (0,1),(.62,.995),(.82,.955),(.93,.86),(.986,.68))
        rings.append([Vector((u*w, base+v*(top-base), z)) for u,v in section])
    loft(p,rings,"hull")
    for i in (1,8):
        d.tube([r[i] for r in rings[2:]],.38,"joint")
    p.hull([(-41.5,64,125,13,0,-3),(-39,73,135,15,0,-3),
            (-33,77,142,13,0,-4),(-9,78,147,12,0,-5),
            (-3,81,155,10,0,-6),(11,80,147,11,0,-6),(19,76,133,12,0,-4)],"panel")
    # A pushed-in scallop linking the two front obstacle cameras.
    p.hull([(5.6,38,5.6,2,0,-119.6),(9.4,69,6.1,2,0,-119.6),
            (13.1,70,6,2,0,-119.6),(15.9,50,5.8,2,0,-119.6),
            (16.6,41,5.1,2,0,-119.6)],"trim")
    for s in SIDES:
        p.pipe((s*31,11.5,-115),(s*31,11.5,-121.9),8.6,"panel",n=24)
        lens(p,(s*31,11.5,-122.2),(0,0,-1),6.55)
        for z,y in ((-99,24.6),(-61,27.3)):
            d.pipe((s*34,y,z),(s*41.2,y,z),6.45,"hull",n=20)
            lens(d,(s*41.5,y,z),(s,0,0),5.15)
    battery(p,d)
    vents(d)


def battery(p,d):
    # The cap has a relieved waist at the plug-in battery and a thumb
    # recess ahead of the power key. The two upward cameras run fore-aft.
    p.hull([(-19,63,80,11,0,38),(-15,72,85,15,0,38),
            (8,76,88,14,0,38),(20,75,86,14,0,38),
            (25,71,80,13,0,38),(27,60,74,12,0,38)],"hull")
    p.hull([(21,69,25,8,0,5),(27,66,15,5,0,5),
            (29,61,12,4,0,5)],"seal")
    d.tube([(-29,27.2,11),(-24,28.8,11),(24,28.8,11),(29,27.2,11)],.76,"trim")
    for z in (29,68):
        lens(d,(0,27.2,z),(0,1,0),5.88)
    d.pipe((0,26.8,51),(0,27.8,51),6.1,"joint",n=20)
    d.pipe((0,27.8,51),(0,28.46,51),5.35,"panel",n=20)
    for i in range(4):
        d.rounded((-5.25+3.5*i,27.2,41.2),(2.1,.79,1.6),"lamp",.31)
    # Capped accessory socket on the foredeck. No speaker, beacon or RTK.
    d.rounded((0,36.5,-64),(24,2.6,37),"panel",1.22,cut=5.5)
    d.rounded((0,37.9,-64),(21,1.35,34),"hull",.64,cut=4.1)
    for s in SIDES:
        for z in (-80,-48):
            d.pipe((s*20,35,z),(s*20,37.1,z),2.32,"joint",n=16)
            d.pipe((s*20,37.1,z),(s*20,37.5,z),1.45,"steel",n=10)
        d.rounded((s*37.7,4.6,48),(4.2,17.7,28),"joint",1.9,cut=3.6)
        d.rounded((s*39.5,4.6,48),(3.1,15,24),"hull",1.4,cut=3.7)
        for i in range(6):
            d.bar((s*41.1,-.5,39.9+i*3.2),(s*41.1,9.4,39.9+i*3.2),.85,1.2,"panel")
        p.pipe((s*24,1,73),(s*24,1,81.6),8.15,"trim",n=20)
        lens(p,(s*24,1,81.7),(0,0,1),6.5)
    d.rounded((0,1,81.4),(43,10.3,3.4),"trim",1.5,cut=4.8)
    d.rounded((0,-10,80.6),(26,5.1,2.2),"joint",1)


def vents(d):
    # Paired swept slits on the cooling shroud. The left flank has the
    # card bay, the right has the shorter USB cover and a recessed button.
    for s in SIDES:
        for z in (-51,-43,-35,-20,-12,-4,11,19):
            d.bar((s*39,-24,z-3.9),(s*39.6,-13,z+1.2),1.35,3.66,"seal",.55)
        d.rounded((s*40,-5.8,-21),(2.2,8.9,30 if s<0 else 22),"joint",1.02)
        d.rounded((s*41,-5.8,-21),(1.64,7.2,27 if s<0 else 19),"panel",.76)
        d.rounded((s*40.2,-3.5,28),(1.8,10.2,23),"joint",.81)
        for z in (21,25,29,33):
            d.bar((s*41,-7,z),(s*41,.1,z+2.7),1.1,1.55,"hull",.5)
    d.pipe((38.5,-4,-4),(40.9,-4,-4),2.1,"trim",n=14)
    # Belly camera pair, two ultrasonic transducers and landing illuminator.
    d.rounded((0,-41.5,-8),(56,3.1,98),"panel",1.41,cut=8.5)
    for s in SIDES:
        lens(d,(s*15,-43,-35),(0,-1,0),6.6)
        d.lathe((s*14,-42,12),(s*14,-44.2,12),
                [(0,10.4),(.7,10.4),(1,9.8),(1,8.3),(.6,8.3)],"trim",n=20,top="steel")
        for i in range(-2,3):
            d.bar((s*14+i*2.5,-43.9,6.1),(s*14+i*2.5,-43.9,17.9),.54,.41,"seal")
        for z in (-18,-13,-8,-3):
            d.block((s*17,-43.02,z),(9.5,.8,2.7),"joint",.35)
    d.pipe((0,-42.8,-24),(0,-44,-24),5.5,"lamp",n=18)


def gimbal(m,d):
    # Vibration isolator, carbon cradle and exposed harness on the left.
    p = m.body
    x,y,z = GIMBAL
    p.rounded((0,1,z+3),(47,8,36),"panel",3.6,cut=7)
    p.lathe((0,-1,z+1),(0,-11,z+1),[(0,15.5),(.29,14.8),(.4,11.9),
            (.65,11.9),(.69,15.7),(1,15.7)],"seal",n=24)
    p.rounded((0,-11,z+5),(49,7,23),"carbon",3.1,cut=6.3)
    for s in SIDES:
        p.rounded((s*21.4,-19.8,z+4),(6.6,23,21),"silver",3.1,cut=5.6)
        p.pipe((s*20.3,y,z),(s*25.8,y,z),11.5,"silver",tip=10.9,n=24)
        d.pipe((s*25.7,y,z),(s*26.4,y,z),8.9,"steel",n=20)
        d.pipe((s*26.3,y,z),(s*26.5,y,z),8.1,"silver",n=20)
    for i in range(4):
        d.tube([(-25+i*1.9,-3,-94),(-27+i*1.9,-9,-94),(-26+i*1.9,-15,-94),
                (-24+i*1.9,-18,-90),(-23+i*1.9,-20,-87)],.82,"wire",n=8)
    # Single 6K camera with an octagonal platinum shell and a circular
    # filter. The gimbal axis goes through the two side journals.
    g = m.joint("Gimbal",GIMBAL)
    g.rounded((x,y,z+.7),(35.9,36.8,37.8),"silver",5.1,rot=rotation(x=90),cut=8.1)
    for s in SIDES:
        g.pipe((s*16.3,y,z),(s*20.9,y,z),10.65,"trim",n=20)
    g.lathe((x,y,z-15.7),(x,y,z-21.5),
            [(0,15.4),(.2,16.2),(.84,16.2),(1,15.5),(1,14.4),(.91,14.4)],"trim",n=36)
    g.pipe((x,y,z-21),(x,y,z-21.7),14.35,"seal",n=28)
    g.ring((x,y,z-21.7),12.23,.45,"steel",rot=rotation(x=90),n=28)
    lens(g,(x,y,z-21.2),(0,0,-1),10.7)
    for u,v in circle(24):
        g.pipe((u*16.17,y+v*16.17,z-17.1),(u*16.17,y+v*16.17,z-20.3),
               .29,"seal",n=5)
    for s in SIDES:
        g.stud((s*11,y-17.8,z+11),(0,-1,0),1.1,"trim")


def arm(m,d,s,front):
    tag = ("F" if front else "R")+("L" if s<0 else "R")
    p = m.body
    x,y,z = (s*FRONT,13.5,-Z) if front else (s*REAR,-32,Z)
    a = Vector((s*41,13.7,-36) if front else (s*34,-31.5,52))
    b = Vector((x,y,z))
    # The lower rear arm emerges from a broad folding knuckle.
    p.lathe(a-Vector((0,13,0)),a+Vector((0,12,0)),
            [(0,10),(.11,12.6),(.86,12.6),(1,10.52)],"trim" if front else "hull",n=22)
    d.pipe(a+Vector((0,11.6,0)),a+Vector((0,12.8,0)),6.65,"joint",n=16)
    d.stud(a+Vector((0,12.8,0)),r=2.3,tile="steel")
    # Carbon spars have a broad fairing, a narrow neck at the hinge and
    # a recessed join where the end bell sits over the spar.
    beam(p,a,b,((0,14,15,2.3),(.09,15,15.3,2.2),(.135,20.3,19.6,4.2),
                (.18,21,20.1,4.6),(.7,18.4,18.6,4),(.89,15.1,15.7,3.1),
                (1,15.5,13,2.8)),"carbon")
    beam(d,a,b,((.124,19.9,19.7,4),(.14,20.9,20.4,4.4)),"seal")
    beam(d,a,b,((.884,15.9,16.2,3.2),(.9,15.8,16.1,3.1)),"trim")
    # Radial hardware and drive bell, separated from the rotating hub.
    p.lathe((x,y-13.6,z),(x,y+10,z),[(0,10.4),(.071,13.1),(.155,14.9),
            (.875,14.9),(1,13.8)],"carbon",n=28)
    p.lathe((x,y+9.3,z),(x,y+24.6,z),[(0,14.8),(.11,15.3),(.72,15.3),
            (.91,14.7),(1,12.7)],"trim",n=28)
    d.ring((x,y+10.6,z),15.1,.48,"seal",n=24)
    d.ring((x,y+21.4,z),15.17,.38,"steel",n=24)
    for u,v in circle(8):
        d.pipe((x+10.7*u,y+23.9,z+10.7*v),(x+10.7*u,y+24.9,z+10.7*v),
               1.4,"seal",n=10)
    p.pipe((x,y+24,z),(x,y+27.6,z),8.85,"seal",n=22)
    # Front legs are tall straight antenna housings, rear feet are short.
    foot = Vector((x-s*(11 if front else 2),-64,z+(7 if front else 2)))
    p.lathe(b-Vector((0,9.5,0)),foot+Vector((0,2,0)),
            [(0,9),(.11,8.4),(.8,6.86),(1,6.54)],"trim",n=18)
    p.pipe(foot+Vector((0,4.3,0)),foot,6.79,"rubber",tip=6.41,n=18)
    sign = -1 if front else 1
    d.rounded((x,y-5,z+sign*14.1),(10.4,7.3,3.7),"seal",1.78)
    d.rounded((x,y-5,z+sign*15.9),(8.6,5.5,1.82),"lamp",.87)
    hand = s if front else -s
    rotor(m,tag,(x,y+27.95,z),hand*PHASE,hand,BLADE)


def evo2():
    m = Assembly("ChinaScoutDrone",dict(
        hull="6a6f72", panel="606467", joint="46494e", wire="a9361e",
        armor="565a5d", seal="18191d", carbon="38393c", trim="292a2d",
        blade="2f3033", silver="bdc0c0", steel="74767b", rubber="1b1c20"))
    d = m.joint("Detail")
    shell(m.body,d)
    gimbal(m,d)
    for s in SIDES:
        for front in (True,False):
            arm(m,d,s,front)
    return metres(m,427.)


def master():
    evo2().build(dust=0., service=0.)
