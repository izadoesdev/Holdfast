"""Roadside landmarks. All variants use the village atlas and an origin at grade."""
from math import cos, sin, pi, tan
from random import Random

import numpy as np

from district import Building, ORIGIN, box, canvas, porch_light
from interior import Room, UPPER, solid
from mesh import rotation


def windmill(m):
    base, head, facets = -.45, 7.99, 20
    profile = [(0,2.36),(.17,2.31),(.72,1.73),(1,1.54)]
    m.lathe((0,base,0),(0,head,0),profile,"plaster",facets,smooth=False)
    stations,radii = zip(*profile)

    def radius(y):
        return np.interp((y-base)/(head-base),stations,radii)

    # Narrow stone coping protects the top of the masonry skirt.
    m.sweep([[(r*sin(a*pi/12),y,-r*cos(a*pi/12)) for a in range(24)]
             for y,r in ((-.47,2.41),(.72,2.35))],"brick")
    coping = [(0,2.345),(.28,2.427),(.76,2.422),(1,2.32)]
    m.lathe((0,.683,0),(0,.864,0),coping,"crete",24)
    m.lathe((0,7.8,0),(0,10.32,0),[(0,1.81),(.17,1.856),(.62,1.22),(.93,.38),(1,.06)],
            "roof",16,smooth=False)
    for i in range(16):
        x,z=sin(i*pi/8),cos(i*pi/8)
        m.tube([(r*x,y,r*z) for y,r in ((7.81,1.817),(8.228,1.863),(9.36,1.233),
                                         (10.146,.385),(10.32,.066))],.031,"zinc",5)
    m.pipe((0,7.754,0),(0,7.871,0),1.833,"timber",cap="wood",n=16)
    m.lathe((0,10.135,0),(0,10.72,0),[(0,.407),(.24,.371),(.32,.152),(.83,.081),(1,.023)],"rust",12)
    # The jamb reaches back to the two facets at the lintel and out to the coping.
    rim = max(r for _,r in coping)
    jamb, lintel = .64, 2.175
    back = radius(lintel)-jamb*tan(pi/facets)
    box(m,(-jamb,-.015,-rim),(jamb,lintel,-back),"log")
    for s in (-1,1):
        m.block((s*.298,1.04,-rim-.091/2),(.56,2.06,.091),"plank")
        for y in (.31,1.83):
            m.block((s*.298,y,-rim-.091-.057/2),(.56,.094,.057),"trim")
    for i in range(16):
        a=i*pi/8
        x,z=sin(a),cos(a)
        # Wedge-shaped planks meet at each post without overlapping flat tops.
        m.sweep([[(r*sin(a+t),y,r*cos(a+t))
                  for r,t in ((1.81,.002),(1.81,pi/8-.002),(2.751,pi/8-.002),(2.751,.002))]
                 for y in (3.944,4.078)],"decking")
        m.pipe((2.63*x,4,2.63*z),(2.63*x,4.92,2.63*z),.046,"wood",n=5)
        if i%2:
            m.bar((x*2.635,4.074,z*2.635),
                  (2.635*sin(a+pi/8),4.875,2.635*cos(a+pi/8)),.046,.06,"wood")
    # Each quarter has four solid masonry corners between its window bays.
    foot = radius(3.04)
    for i in range(4):
        for j in range(1,facets//4):
            a = i*pi/2+j*2*pi/facets
            x,z = sin(a),cos(a)
            m.bar((foot*x,3.04,foot*z),(2.62*x,3.98,2.62*z),.1,.113,"log")

        # Fit each sash to the taper, keeping the sill level and the bars on the glass.
        turn = rotation(y=i*90)

        def panel(lo,hi,width,inside,outside,tile):
            m.hull([(h,width,outside-inside,0,0,radius(h)+(inside+outside)/2)
                    for h in (lo,hi)],tile,rot=turn)

        for y in (2.96,6.04):
            panel(y-.54,y+.54,.729,-.082,.082,"trim")
            panel(y-.453,y+.453,.574,.082,.127,"glass")
            panel(y-.453,y+.064,.054,.127,.163,"cream")
            panel(y+.064,y+.12,.596,.127,.163,"cream")
            panel(y+.12,y+.453,.054,.127,.163,"cream")
            panel(y-.621,y-.54,.827,-.127,.182,"crete")
    for y in (4.47,4.9):
        m.tube([(2.63*sin(i*pi/8),y,2.63*cos(i*pi/8)) for i in range(17)],.047,"timber",6)
    m.pipe((0,7.93,-1.22),(0,7.93,-3.16),.197,"alloy",n=10)
    for z,r in ((-1.93,.304),(-2.753,.238)):
        m.pipe((0,7.93,z+.13),(0,7.93,z-.046),r,"wood",cap="trim",n=10)
    sails=m.joint("Sails",ORIGIN)
    sails.lathe((0,0,.13),(0,0,-.341),[(0,.296),(.14,.338),(.74,.338),(.87,.267),(.88,.109),(1,.109)],
                "wood",12,top="steel",smooth=False)
    sails.pipe((0,0,-.157),(0,0,-.225),.353,"alloy",n=12)
    for i in range(4):
        a=i*pi/2
        def beam(u,v,z=0):
            return (u*cos(a)-v*sin(a),u*sin(a)+v*cos(a),z)
        sails.bar(beam(0,0),beam(0,6.28),.138,.169,"log")
        sails.bar(beam(1.09,1.56),beam(1.09,6.21),.072,.074,"wood")
        sails.bar(beam(0,.97),beam(1.09,1.61),.061,.067,"timber")
        for r in (.46,1.42):
            sails.block(beam(0,r),(.166,.103,.184),"alloy",rot=rotation(0,0,i*90))
        for j in range(11):
            y=1.61+j*.455
            sails.bar(beam(-.134,y,-.05),beam(1.18,y,-.05),.062,.071,"timber")
        # Bellying canvas panels, tied tight at each lath. The existing rotor
        # carries both frame and cloth, clear of the gallery through a full turn.
        for start,end,tile in ((1,9,"cream"),(9,10,"red")):
            cloth=[]
            for j in range(3*start,3*end+1):
                span=1.61+j*.455/3
                lift=.076+.056*sin(pi*(j%3)/3)
                cloth.append([beam(.044+1.046*t,span,-.081-lift*4*t*(1-t))
                              for t in (0,.18,.5,.82,1)])
            canvas(sails,cloth,tile)
        # A light bolt rope follows the outer hem, with short returns
        # looped over the battens. All attached pieces use the same rotor.
        sails.pipe(beam(1.089,2.035,-.082),beam(1.089,6.181,-.082),.022,"bag",n=5)
        for j in (1,4,7,10):
            v=1.61+j*.455
            sails.bar(beam(1.06,v-.059,-.098),beam(1.121,v+.047,-.098),.032,.032,"straw")


def grain_store(m):
    for x,z,h in ((-1.22,-.96,6.27),(1.22,-.96,5.72),(0,1.19,7.13)):
        m.pipe((x,-.35,z),(x,.39,z),1.2,"crete",n=18)
        m.pipe((x,.36,z),(x,h,z),1.134,"zinc",n=24)
        for j in range(7):
            y=.5+j*(h-.58)/6
            m.pipe((x,y,z),(x,y+.072,z),1.162,"alloy",n=16)
        m.pipe((x,h,z),(x,h+.947,z),1.229,"roof",tip=.16,n=18)
        m.pipe((x,h+.86,z),(x,h+1.13,z),.218,"rust",n=10)
        m.tube([(x,h+.99,z),(x,8.39,z),(.87*x,8.635,.87*z),(.05,8.81,.03)],.105,"alloy",7)
        for s in (-1,1):
            a=x+s*.218
            m.tube([(a,.18,z-1.232),(a,h+.19,z-1.232),(a,h+.265,z-1.15),
                    (a,h+.229,z-.938)],.032,"steel",5)
            for y in (.61,h*.5,h-.37):
                m.block((a,y,z-1.153),(.057,.071,.222),"alloy")
        for i in range(int(h/.34)):
            m.bar((x-.23,.283+i*.34,z-1.232),(x+.23,.283+i*.34,z-1.232),.038,.04,"steel")
    m.pipe((.05,8.66,.03),(.05,9.032,.03),.279,"trim",tip=.194,cap="zinc",n=10)


def clock_hall(m):
    m.block((0,.03,0),(4.57,.87,5.49),"crete",.067)
    m.block((0,2.135,.12),(4.24,3.66,5.01),"brick")
    m.hull([(3.91,4.21,4.96,0,0,.12),(5.456,.04,4.96,0,0,.12)],"plaster")
    # The nave roof ends against the back of the front pair of tower pilasters.
    tower, offset, depth = -1.56, 1.092, .241
    front, rear = tower-offset+depth/2, 2.93
    for s in (-1,1):
        m.block((s*1.15,4.633,(front+rear)/2),(2.92,.158,rear-front),"roof",rot=rotation(0,0,-s*36))
        for z in (-1.47,.04,1.55):
            m.block((s*2.137,2.24,z),(.154,2.36,.936),"plaster")
            m.block((s*2.22,2.24,z),(.042,2.11,.769),"glass")
            for y in (1.54,2.22,2.9):
                m.block((s*2.26,y,z),(.045,.057,.787),"wood")
        m.block((s*1.939,2.19,-2.418),(.238,3.714,.207),"plaster")
    m.block((0,4.122,tower),(2.244,8.41,2.296),"plaster",.041)
    m.block((0,1.251,-2.731),(1.438,2.58,.139),"plank")
    m.block((0,.177,-2.943),(1.773,.382,.571),"crete")
    for s in (-1,1):
        m.block((s*.747,1.436,-2.752),(.163,2.483,.187),"wood")
        m.block((s*.119,1.374,-2.825),(.061,.359,.071),"alloy")
        for y in (.661,2.234):
            m.block((s*.531,y,-2.819),(.392,.072,.06),"trim")
    m.block((0,2.647,-2.771),(1.817,.171,.318),"wood")
    porch_light(m,0,2.99,-2.711)
    for y in (3.24,5.94,8.26):
        m.block((0,y,tower),(2.468,.183,2.51),"wood")
    for i in range(4):
        x,z=sin(i*pi/2),cos(i*pi/2)
        def dial(u,v,r):
            return (x*r+z*u,7.097+v,tower+z*r-x*u)
        m.lathe(dial(0,0,1.112),dial(0,0,1.261),[(0,.885),(1,.869),
                (1,.805),(.65,.805)],"alloy",18,top="cream",smooth=False)
        for j in range(12):
            a=j*pi/6
            m.bar(dial(.646*sin(a),.646*cos(a),1.227),dial(.77*sin(a),.77*cos(a),1.227),.044,.045,"trim")
        m.bar(dial(0,0,1.24),dial(-.485,.34,1.24),.065,.063,"night")
        m.bar(dial(0,0,1.289),dial(.323,.284,1.289),.08,.08,"night")
        m.pipe(dial(0,0,1.207),dial(0,0,1.368),.092,"trim",cap="straw",n=8)
    m.hull([(8.33,2.93,2.93,0,0,tower),(10.94,.223,.223,0,0,tower)],"roof")
    for s in (-1,1):
        for t in (-1,1):
            m.bar((s*1.469,8.336,tower+t*1.469),(s*.11,10.951,tower+t*.11),.079,.081,"zinc")
            m.block((s*1.077,4.585,tower+t*offset),(.225,2.564,depth),"cream",.025)
            m.block((s*1.091,7.08,tower+t*1.115),(.166,2.214,.177),"cream",.014)
        # The loft's louvred vent has a dark recess behind angled boards.
        m.block((s*.405,4.624,-2.739),(.077,1.51,.14),"wood")
    m.block((0,4.638,-2.714),(.764,1.378,.056),"night")
    for j in range(8):
        m.block((0,4.039+.171*j,-2.781),(.726,.089,.197),"timber",rot=rotation(-26))
    m.block((0,3.898,-2.775),(.989,.115,.272),"crete")
    m.block((0,5.401,-2.772),(.986,.091,.302),"zinc")
    m.pipe((0,10.9,tower),(0,11.88,tower),.046,"steel",n=6)
    m.bulb((0,11.02,tower),(.185,.185,.185),"straw",8,4)
    m.bar((-.814,11.59,tower),(.851,11.59,tower),.058,.054,"trim")
    for s in (-1,1):
        m.bar((.586,11.59+s*.141,tower),(.866,11.59,tower),.059,.062,"straw")
        m.bar((-.747,11.59+s*.184,tower),(-.48,11.59,tower),.144,.049,"rust")


def market(m):
    rnd=Random(133)
    for x in (-1.92,1.92):
        for z in (-1.21,1.21):
            m.pipe((x,-.24,z),(x,2.27,z),.069,"timber",n=6)
            m.bar((x,2.201,z),(x,2.88,0),.082,.095,"log")
    m.bar((-2.237,2.86,0),(2.237,2.86,0),.082,.095,"log")
    for s in (-1,1):
        m.bar((-2.08,2.206,s*1.21),(2.08,2.206,s*1.21),.113,.112,"wood")
        for i in range(13):
            x=(i-6)*.346
            tile="cream" if i%2 else "red"
            canvas(m,[[(x+.173*j,y-(1-j*j)*sag,s*z) for j in (-1,-.5,0,.5,1)]
                      for z,y,sag in ((0,2.925,0),(.79,2.516,.038),(1.495,2.222,.007),
                                      (1.542,2.175,.014),(1.565,1.972,.109))],tile)
        for end in (-1,1):
            m.bar((end*1.92,1.705,s*1.21),(end*1.428,2.222,s*1.21),.067,.073,"timber")
            m.bar((end*1.92,2.179,s*1.211),(end*1.92,2.166,s*1.539),.057,.05,"log")
        m.pipe((-2.257,2.169,s*1.511),(2.257,2.169,s*1.511),.039,"wood",n=6)
    m.block((0,.472,-.96),(3.63,.887,.807),"plank")
    for x in (-1.748,-.586,.586,1.748):
        m.block((x,.476,-1.382),(.094,.953,.097),"log")
    m.block((0,.932,-.96),(3.793,.087,.937),"decking",.033)
    # A small enamel balance scale, with a raised pan and a round dial.
    m.block((1.34,.826,.795),(.515,.207,.419),"trim",.054)
    m.pipe((1.34,1.004,.79),(1.34,1.004,.506),.225,"red",cap="cream",n=12)
    m.bar((1.34,1.004,.49),(1.237,1.117,.49),.025,.041,"night")
    m.pipe((1.34,1.195,.686),(1.34,1.323,.686),.127,"steel",tip=.35,n=12)
    for i in range(6):
        x=(i-2.5)*.586
        m.block((x,1.012,-.939),(.561,.218,.683),"crate",top="log")
        for end in (-1,1):
            m.block((x,1.114,-.939+end*.334),(.565,.151,.042),"wood")
        if i%2==0:
            m.block((x,1.055,-1.312),(.28,.165,.043),"trim")
            for j in range(3):
                m.block((x+(j-1)*.064,1.058,-1.336),(.032,.067-.013*j,.013),"cream")
        for j in range(9):
            p=(x+(j%3-1)*.165,1.152+rnd.random()*.029,-.937+(j//3-1)*.186)
            shape=((.082,.081,.084),(.065,.067,.113),(.08,.102,.077))[i%3]
            m.bulb(p,shape,("red","straw","canvas")[i%3],6,3,rotation(0,rnd.uniform(-25,25)))
    for x in (-1.41,.27,1.37):
        m.block((x,.373,.795),(.81,.732,.76),"crate")
    for i in range(3):
        m.lathe((-2.036+i*.43,0,1.617),(-2.036+i*.43,.738,1.617),
                [(0,.19),(.65,.247),(.91,.141),(1,.164)],"bag",8)


# The same woven panels hang over shopfronts and stand alone in the courts.
def shade(m,x,y,z,w,d,tile,fall):
    start=len(m.faces)
    def row(t,drop=0):
        return [(x+w*(u-.5),y-fall*t-.19*4*t*(1-t)-.11*4*u*(1-u)-drop,z-d*t)
                for u in (0,.25,.5,.75,1)]
    canvas(m,[row(t) for t in (0,.25,.5,.75,.86)],tile)
    for a,b,color in ((.86,.9,"cream"),(.9,.97,tile),(.97,1,"straw")):
        canvas(m,[row(a),row(b)],color)
    canvas(m,[row(1),row(1,.18)],tile)
    cloth=set(range(start,len(m.faces)))
    m.bar((x-w/2,y-fall,z-d),(x+w/2,y-fall,z-d),.075,.085,"log")
    for i in range(-3,4):
        u=x+i*w/7
        v=y-fall-.18-.11*(1-(i/3.5)**2)
        m.pipe((u,v,z-d),(u,v-.105,z-d),.016,"straw",tip=.046,n=5)
    return cloth


def jar(m,x,y,z,h,tile):
    m.lathe((x,y,z),(x,y+h,z),[(0,h*.19),(.22,h*.32),(.61,h*.37),(.79,h*.28),
            (.9,h*.15),(.95,h*.19),(1,h*.19),(1,h*.12),(.84,h*.11)],tile,9,top="night")


def stall(m,rugs):
    # Tie two corners high and two low. The trade counter, stock and posts
    # stay inside the foot exclusion even where adjacent canopies meet.
    y=2.77 if rugs else 3.06
    for s in (-1,1):
        for z,h in ((1.38,y),(-1.36,2.34)):
            m.pipe((s*1.58,-.16,z),(s*1.58,h+.13,z),.062,"log",n=6)
            m.bar((s*1.58,h-.48,z),(s*1.14,h-.055,z),.057,.068,"timber")
        m.bar((s*1.58,y,1.38),(s*1.58,2.34,-1.36),.066,.078,"log")
    m.block((0,y,1.38),(3.95,.073,.083),"timber")
    m.canopy=shade(m,0,y+.045,1.38,3.94,3.06,"red" if rugs else "straw",y-2.34)
    m.block((0,.364,-.74),(3.03,.898,.83),"plank",.045)
    m.block((0,.84,-.74),(3.22,.085,.97),"timber")
    for x in (-1.41,0,1.41):
        m.block((x,.393,-1.18),(.087,.84,.083),"log")
    if rugs:
        for i,tile in enumerate(("rug","cream","fabric","red","straw","trim")):
            x=(i-2.5)*.484
            m.pipe((x,.99,-.97),(x,.99,-.42),.115,tile,n=8)
            start=len(m.faces)
            canvas(m,[[(x+u,h,z) for u in (-.222,.222)]
                      for h,z in ((.896,-1.06),(.889,-1.24),(.41+i%3*.106,-1.27))],tile)
            m.canopy.update(range(start,len(m.faces)))
            m.pipe((x,.02,.72),(x,1.29+i%3*.16,.72),.218,tile,cap="bag",n=8)
    else:
        for i,tile in enumerate(("straw","red","canvas","bag","rust")):
            x=(i-2)*.603
            m.block((x,.961,-.76),(.565,.158,.768),"crate",top="log")
            m.bulb((x,1.03,-.76),(.259,.159,.347),tile,8,4)
        for i in range(4):
            jar(m,i*.72-1.08,0,.49,.92+.16*(i%2),"clay" if i%2 else "bag")


def salt_bench(m):
    # A waist-high masonry return where two rows of booths meet.
    m.block((0,.36,.35),(1.92,1.14,.58),"plaster")
    m.block((0,.976,.35),(1.94,.116,.66),"brick")
    for s in (-1,1):
        m.block((s*1.23,.442,.02),(.55,1.31,1.24),"plaster")
        m.block((s*1.23,1.13,.02),(.61,.09,1.32),"cream")
    for i in range(3):
        jar(m,(i-1)*.62,0,-.43,.83-i*.114,"clay" if i!=1 else "bag")


def court_wall(m,long=False):
    # The tall return screens the approach. The low end covers a crouched
    # soldier but leaves the lane open at standing rifle height.
    end,z,back=(3.6,1.04,-1.66) if long else (1.9,.44,-.94)
    x=.43-end
    m.wall_path=[(x,back-.46),(x,z),(end,z)]
    m.block((0,.15,z),(2*end,.74,.72),"brick",.06)
    m.block(((x+.27)/2,1.34,z),(.27-x,1.64,.51),"plaster")
    m.block(((x+.27)/2,2.22,z),(.27-x,.12,.65),"brick",.04,top="cream")
    m.block(((end+.27)/2,.733,z),(end-.27,.426,.52),"plaster")
    m.block(((end+.27)/2,1.013,z),(end-.27,.134,.64),"clay",.04)
    m.block((x,.744,(back+z)/2),(.58,1.86,z-back),"plaster")
    m.block((x,1.742,(back+z)/2),(.68,.136,z-back),"brick")
    for u,v,h in ((x,z,2.35),(.27,z,2.31),(x,back,1.86)):
        m.block((u,h/2-.1,v),(.58,h+.2,.82),"cream",.056)
        m.block((u,h+.069,v),(.68,.138,.92),"crete",.076)
    for i in range(-1,2):
        m.block(((x+.27)/2+.34*i,1.83,z),(.14,.14,.56),"brick",rot=rotation(z=45))
    if long:
        m.block((end-.32,.52,z),(.61,1.26,.76),"brick",.032,top="cream")
        for i in range(6):
            m.block((x+.56+i*.47,1.12,z),(.39,.19,.532),"clay")


def kiln_stack(m):
    # Bonded courses of drying brick, stepped down at the loading end.
    for i in range(4):
        bottom=.55*i
        for j in range(3 if i<2 else 2):
            z=.073*((i+j)%3-1)
            x=1.12*(j-1)+(.043 if i%2 else -.043)
            m.block((x,bottom+.25,z),(1.116,.52,2.17-.14*i),"brick",.042,top="clay")
        if i==3: break
        for z in (-.62,.62):
            m.block((0 if i==0 else -.56,bottom+.53,z),(3.46 if i==0 else 2.34,.04,.19),"log")


# Enterable bazaar buildings. streets.py owns the wall openings, stair and
# cutaway meshes. Each arch springs between two adjacent firing positions.
def arch(m,x,y,z,width,rise,tile):
    def point(i):
        t=i/5
        return x+t*width/2,y+rise*(1-abs(t)**1.45)**.5
    for i in range(-5,5):
        left,a=point(i)
        right,b=point(i+1)
        head=y+rise+.17
        m.sweep([[(left,a,v),(left,head,v),(right,head,v),(right,b,v)]
                 for v in (z-.13,z+.13)],tile)
        m.sweep([[(left,a,v),(left,a+.108,v),(right,b+.108,v),(right,b,v)]
                 for v in (z-.166,z-.126)],"brick" if i%2 else "straw")


def trim(m,p,damaged):
    hall=p.lot=="Hangar"
    # Add bays on wide facades. Door, windows and individual arches stay at street scale.
    wings=max(1,round(p.front/3))
    span=p.front/wings
    spring,rise=(2.34,1.11) if p.sliding else (2.05,.71)
    beam=spring+rise+.17
    # Terrace masonry must stay within the narrower 10 cm sight margin.
    z=-p.z+(.07 if p.terrace else -.91 if hall else -.18)
    depth=1.32 if hall else 1.06
    tile="cream" if p.wall=="plaster" else "plaster"
    for i in range(-wings,wings+1):
        if damaged and i==wings: continue
        x=i*span
        arch(m,x,spring,z,span-.31,rise,tile)
        m.block((x,beam+.058,(z-p.z)/2-.09),(span,.116,-p.z-z+.44),"timber",top="brick")
        if i or not hall:
            cloth="fabric" if wings==2 and abs(i)==1 else "red" if i else "straw"
            shade(m,x,beam+.148,z-.15,span-.022,depth,cloth,.41)
    for i in range(-wings-1,wings+1):
        if damaged and i==wings: continue
        x=span*(i+.5)
        solid(m,(x,(beam-.16)/2,z),(.31,beam+.16,.34),tile)
        m.block((x,.188,z),(.423,.46,.433),"brick",.049)
        m.block((x,spring-.099,z),(.435,.198,.426),"plaster",.046)
        m.bar((x,2.1,z),(x,beam-.255,z-depth-.15),.075,.08,"log")
    for s in (-1,1):
        loss=1.62 if damaged and s>0 else 0
        m.block((s*p.x,.54,loss/2),(.086,.27,2*p.z-loss),"brick")
        m.block((s*p.x,p.split-.12 if p.upper else p.top-.18,loss/2),(.119,.165,2*p.z-.36-loss),"timber")
        # A second row of stalls faces the service court. Leave the rear breach clear.
        x=s*p.front
        shade(m,x,3.03,p.z,2.39,-1.12,"fabric" if p.sliding else "straw",.28)
        for j in (-1,1):
            u=x+j*1.12
            m.bar((u,2.25,p.z),(u,2.75,p.z+1.12),.078,.076,"wood")
        m.block((x,.991,p.z+.108),(1.74,.128,.35),"brick")
        for bay in p.bays:
            for end in (-1,1):
                if loss and end<0: continue
                m.block((s*(p.x+.12),2.56,end*bay*p.z),(.39,.14,1.47),"timber")
        if wings>1:
            # Deep returns at the corners and between the four side sashes.
            h=(p.split if p.upper else p.top)-.04
            for i in range(-2,3):
                if loss and i==-2: continue
                at=(s*(p.x-.052),h/2,i*(p.z-.24)/2)
                m.block(at,(.27,h,.42),"plaster")
                m.block((at[0],.48,at[2]),(.303,.96,.53),"crete")
            if p.name=="DryingHall":
                for i in range(-2,3):
                    if damaged and i>0 and s<0: continue
                    m.block((i*span,4.54,s*(p.z+.04)),(1.83,.96,.094),"night")
                    for j in range(-2,3):
                        m.block((i*span,4.54+j*.183,s*(p.z+.14)),(1.98,.085,.23),"wood",rot=rotation(s*22))
    if not damaged:
        m.block((0,2.77,p.z+.06),(.98,.135,.22),"log")
        for w,h,v,tile in ((.96,1.98,.05,"rug"),(.82,1.8,.069,"straw"),(.68,1.68,.086,"red")):
            m.block((0,1.72,p.z+v),(w,h,.019),tile)


def upper(m,p,damaged):
    # Deep shutter reveals and projecting beams throw shade across the upper gallery.
    for s in (-1,1):
        if damaged and s>0: continue
        x=s*p.front
        for j in (-1,1):
            m.block((x+j*.79,4.72,-p.z-.063),(.371,1.41,.126),"wood")
            for h in (4.22,5.15):
                m.block((x+j*.79,h,-p.z-.153),(.396,.067,.058),"log")
        m.block((x,5.468,-p.z-.27),(2.29,.114,.72),"timber")
        m.block((x,4.04,-p.z-.192),(2.19,.144,.49),"brick")
    beams=max(7,round(p.x/.72))
    for side in (-1,1):
        for i in range(1-beams,beams):
            if damaged and side<0 and i>beams-4: continue
            m.block((p.x*i/beams,5.6,side*(p.z+.118)),(.14,.166,.584),"log")
        for bay in p.bays:
            for end in (-1,1):
                m.block((side*(p.x+.174),5.466,end*bay*p.z),(.51,.126,1.52),"timber")
    # A hanging carpet over the unglazed bay between the shop windows.
    for width,height,tile,z in ((1.45,1.93,"rug",.035),(1.27,1.74,"straw",.05),(1.16,1.61,"red",.062)):
        m.block((0,4.44,-p.z-z),(width,height,.016),tile)
    for i in range(-1,2):
        m.block((0,4.44+i*.484,-p.z-.083),(.33,.33,.024),"cream",rot=rotation(z=45))


def cupola(m,x,y,z,r,h,tile,parapet=.9):
    # Fluted masonry over a ventilated drum, with a finial at the crown.
    m.pipe((x,y,z),(x,y+h*.27,z),r*.96,"brick",n=16)
    m.pipe((x,y+h*.21,z),(x,y+h*.28,z),r*1.026,"straw",n=16)
    profile=[(.27,1),(.46,.966),(.63,.82),(.78,.56),(.89,.24),(.91,.065)]
    m.lathe((x,y,z),(x,y+h,z),[(a,b*r) for a,b in profile],tile,24)
    # Only the raised dome needs a course across the exposed drum.
    spans=((.95,.34),(.7,.7),(.34,.95)) if not parapet else ((.9,.46),(.46,.9))
    for (a,b),(c,d) in zip(profile,profile[1:]):
        low=y+parapet if a==profile[0][0] else y+max(a*h,parapet)
        if low>=y+c*h: continue
        radius=r*(b+d)*.5
        for w,l in spans:
            u,v=radius*w,radius*l
            m.partitions.append(((x-u,low,z-v),(x+u,y+c*h,z+v)))
    for i in range(12):
        u,v=cos(i*pi/6),sin(i*pi/6)
        m.tube([(x+r*b*u,y+h*a,z+r*b*v) for a,b in profile],r*.017,"straw",4)
        m.block((x+r*.952*u,y+.113*h,z+r*.952*v),(.048,.14*h,.19*r),"night",rot=rotation(y=-30*i))
    m.pipe((x,y+.9*h,z),(x,y+h,z),r*.098,"straw",tip=.022,n=8)


def exchange_roof(m,p,y):
    # A raised crossing between two wind towers. The drum, shafts and caps
    # go into the same masonry survey as the ribs of the bazaar dome.
    solid(m,(0,y+.93,0),(8.42,1.86,8.42),"plaster")
    solid(m,(0,y+1.95,0),(8.81,.18,8.81),"brick")
    cupola(m,0,y+2.04,0,4.04,p.height-y-2.04,"roof",parapet=0)
    for s in (-1,1):
        x,z=s*(p.x-1.89),1.86-p.z
        top=p.height-1.68
        solid(m,(x,(y+top-.4)/2,z),(2.42,top-y-.4,2.42),"plaster")
        for h,width,tile in ((top-3.23,2.72,"brick"),(top-.3,2.68,"timber"),(top-.1,2.94,"cream")):
            solid(m,(x,h,z),(width,.2,width),tile)
        for t in (-1,1):
            for i in (-1,0,1):
                m.block((x+i*.69,top-1.71,z+t*1.211),(.49,2.39,.035),"night")
                m.block((x+t*1.211,top-1.71,z+i*.69),(.035,2.39,.49),"night")
        for j in range(-4,5):
            m.block((j*.889,y+1.34,s*4.21),(.58,.76,.047),"vent")
            m.block((s*4.21,y+1.34,j*.889),(.047,.76,.58),"vent")
        for at in (0,3.64):
            cupola(m,x,y,at,1.525,2.39,"cream")


def vaults(m,p,y):
    # Three vented drying aisles. Each narrowing course follows the same
    # arch in the roof mesh and the collision survey.
    depth=p.z-.42
    for i in (-1,0,1):
        x=i*(2*p.x-.64)/3
        radius=(p.x-.62)/3
        crown=p.height-.94-abs(i)*.68
        spring=y+.53
        section=[(spring+(crown-spring)*sin(j*pi/16),max(.46,radius*cos(j*pi/16))) for j in range(9)]
        m.hull([(h,2*r,2*depth,0,x,0) for h,r in [(y,radius)]+section],"clay" if i else "plaster")
        for (lo,a),(hi,b) in zip(section,section[1:]):
            r=(a+b)/2
            m.partitions.append(((x-r,lo,-depth),(x+r,hi,depth)))
        for j in range(-3,4):
            z=j*(depth-.07)/3
            arc=[(x-r,h,z) for h,r in section]+[(x+r,h,z) for h,r in reversed(section)]
            m.tube(arc,.067,"cream" if i else "brick",5)
        # Louvred ridge over each steam vent.
        length=depth*1.54
        solid(m,(x,crown+.35,0),(.78,.7,length),"vent")
        solid(m,(x,crown+.82,0),(1.31,.24,length+.45),"roof")
        for j in range(-6,7):
            m.block((x,crown+.38,j*length/12),(.874,.716,.103),"timber")
        for s in (-1,1):
            m.pipe((x,spring+.69,s*depth),(x,spring+.69,s*(depth+.12)),.47,"cream",cap="trim",n=12)
            for j in (-1,0,1):
                m.block((x+j*.21,spring+.69,s*(depth+.137)),(.049,.87,.07),"timber")


def roof(m,p,damaged):
    if p.terrace:
        if p.name=="CustomsHouse":
            # Both shade frames stand well back from the stair and watch posts.
            for s in (-1,1):
                x,z=s*(p.x-2.72),p.z-1.27
                for u in (-1.65,1.65):
                    for v in (0,-2.48):
                        h=p.deck+.46 if damaged else p.height+.13*v
                        m.pipe((x+u,p.deck,z+v),(x+u,h,z+v),.081,"log",n=6)
                if not damaged:
                    m.block((x,p.height-.06,z),(3.68,.12,.13),"wood")
                    shade(m,x,p.height,z,3.64,2.48,"rug" if s>0 else "fabric",.32)
                for j in (-1,0,1):
                    m.block((x+j*.88,p.deck+.355,z-.63),(.81,.71,.89),"crate")
            return
        # Shade the rear service corner, away from the stair and four roof posts.
        for x in (1.06,3.13):
            for z in (1,2.81):
                h=p.deck+.32 if damaged else p.height
                m.pipe((x,p.deck,z),(x,h,z),.07,"log",n=6)
        if not damaged:
            m.block((2.095,p.height-.095,2.81),(2.32,.08,.09),"wood")
            shade(m,2.095,p.height-.05,2.81,2.36,1.81,"fabric",.08)
        for x in (1.44,2.22):
            jar(m,x,p.deck,2.18,.79,"clay")
        return
    y=p.top+.24
    m.partitions=[]
    m.block((0,p.top+.12,0),(2*p.x,.24,2*p.z),"plaster",top="timber")
    for s in (-1,1):
        loss=1.66 if damaged and s<0 else 0
        for h,depth,height,tile in ((.33,.234,.66,p.wall),(.711,.307,.103,"cream")):
            m.block((-loss/2,y+h,s*(p.z-.12)),(2*p.x-loss,height,depth),tile)
            m.block((-s*(p.x-.12),y+h,loss/2),(depth,height,2*p.z-.49-loss),tile)
        for t in (-1,1):
            if damaged and s>0 and t<0: continue
            m.block((s*(p.x-.23),y+.472,t*(p.z-.23)),(.53,.947,.53),"plaster",.047,top="cream")
    if damaged:
        rng=Random(sum(map(ord,p.name)))
        if p.name=="SaltExchange":
            for s in (-1,1):
                m.block((s*(p.x-1.89),y+.34,1.86-p.z),(2.42,.68,2.42),"plaster",.14,top="brick")
            # The fallen ribs leave a broken ring below the surviving parapet.
            for i in range(20):
                if i in (3,4,8,14,15,16): continue
                a=i*pi/10
                h=rng.uniform(.19,.73)
                m.block((3.66*cos(a),y+h/2,3.66*sin(a)),(.48,h,1.14),"brick",.06,
                        rot=rotation(y=-18*i),top="crete")
        elif p.name=="DryingHall":
            for i in (-3,-1,1,3):
                m.block((i*(2*p.x-.64)/6,y+.28,.34*i),(.39,.56,p.z*1.46),"brick",top="plaster")
        for i in (-1,0,1):
            m.block((i*.83,y+.116,.26*i),(.18,.23,p.z*1.38),"log",rot=rotation(y=rng.randrange(-45,45)))
        for i in range(max(19,round(.8*p.x*p.z))):
            m.block((rng.uniform(-p.x+.8,p.x-.8),y+.128,rng.uniform(-p.z+.8,p.z-.8)),
                    (.536,.238,.368),("brick","plaster","cream")[i%3],rot=rotation(14,37*i))
    elif p.name=="SaltExchange":
        exchange_roof(m,p,y)
    elif p.name=="DryingHall":
        vaults(m,p,y)
    elif p.name=="GrandBazaar":
        cupola(m,0,y,0,2.96,p.height-y,"red")
        for s in (-1,1):
            for t in (-1,1):
                cupola(m,3.81*s,y,2.66*t,.872,1.44,"cream")
    elif p.name=="Caravanserai":
        # Paired windcatchers above a shaded strip of high lights.
        for s in (-1,1):
            x,z=s*3.66,s*2.68
            solid(m,(x,(p.height+y-.16)/2,z),(1.64,p.height-y-.16,1.64),"plaster")
            for t in (-1,1):
                for i in (-1,0,1):
                    m.block((x+i*.433,p.height-.88,z+t*.824),(.29,1.19,.022),"trim")
                    m.block((x+t*.824,p.height-.88,z+i*.433),(.022,1.19,.29),"trim")
            solid(m,(x,p.height-.102,z),(1.91,.204,1.91),"cream")
        solid(m,(0,y+.59,0),(6.16,1.18,2.06),"glass")
        for i in range(-5,6):
            m.block((i*.609,y+.573,0),(.112,1.18,2.18),"wood")
        m.block((0,y+1.23,0),(6.81,.133,2.72),"plaster",top="straw")
    else:
        for i in (-1,0,1):
            cupola(m,i*2.15,y,0,1.024,p.height-y,"cream")


def detail(m,p):
    for s in (-1,1):
        porch_light(m,s*(p.door+.23),2.19,-p.z-.088)


def furnish(m,p,level):
    y=UPPER if level else p.floor
    # Keep the perimeter route, stair hall and door clear on both floors.
    a,b=p.x-1.44,p.z-1.46
    room=Room(m,(),level,y,(-a,-b,a,b),(0,-p.z),[((-.84,-b,.84,b),"aisle")])
    rng=Random(sum(map(ord,p.name))+level)
    for s in (-1,1):
        if p.name=="DryingHall":
            x=s*(2*p.x-.64)/6
            for i in range(-2,3):
                z=i*(b-.9)/2
                room.claim((x-.2,z-.2,x+.2,z+.2),"vault pier")
                solid(m,(x,(p.top+y)/2,z),(.39,p.top-y,.39),"plaster")
                if not i: continue
                rack=x+s*1.81
                room.claim((rack-1.03,z-.86,rack+1.03,z+.86),"drying rack")
                for j in range(3):
                    m.block((x+s*(1.19+j*.62),y+.38,z),(.58,.76,1.49),"crate")
                m.block((rack,y+.82,z),(2.06,.12,1.72),"wood")
                for j in (-1,0,1):
                    jar(m,rack+j*.67,y+.88,z,rng.uniform(.6,.88),"bag" if i%2 else "clay")
            room.barrels((rack-1,-.31,rack+1,.31),"wood")
            continue
        if p.name in ("SaltExchange","CustomsHouse"):
            # Counting desks between the pillars, freight below, ledgers above.
            x=s*p.x*.48
            room.rug((x-1.46,-b+.14,x+1.46,b-.14),"fabric" if p.terrace else "rug")
            for i in (-1,0,1):
                z=i*(p.z-2.13)
                head=p.top if level else p.split
                room.claim((x-.32,z-.32,x+.32,z+.32),"column")
                solid(m,(x,(y+head)/2,z),(.44,head-y,.44),"brick")
                m.block((x,y+.15,z),(.64,.3,.64),"crete")
                m.block((x,head-.186,z),(.76,.37,.76),"wood")
            for j in (-1,1):
                z=j*(p.z-2.13)/2
                room.cabinet((x-.48,z-1.26,x+.48,z+1.26),.8,"timber","plank")
                room.chair(x-s*.96,z,"+x" if s>0 else "-x")
                for k,tile in enumerate(("canvas","rug","cream"),-1):
                    m.pipe((x-.36,y+.991,z+k*.71),(x+.36,y+.991,z+k*.71),.15,tile,cap="wood",n=8)
            u=s*(a-.86)
            if level:
                room.shelves((u-.27,-1.2,u+.27,1.2),1.47,rng,3)
            else:
                room.crates((u-.73,-1.28,u+.73,-.43),rng)
                room.sacks((u-.31,.24,u+.31,1.87),rng)
            continue
        x=s*p.x*.425
        m.block((x,y+.421,0),(.92,.842,2.38),"timber",top="plank")
        for i in range(-1,2):
            if level:
                m.pipe((x-.36,y+.99,i*.61),(x+.36,y+.99,i*.61),.149,("cream","rug","fabric")[i])
            else:
                jar(m,x,y+.842,i*.72,.74,"clay" if i else "bag")


def glasshouse(m,panes):
    def pane(*points):
        start=len(panes.verts)
        panes.verts.extend(points)
        panes.face(tuple(range(start,start+len(points))),"glass")

    base, eave = .4825, 2.28
    m.block((0,base-.783/2,0),(4.527,.783,5.563),"brick")
    m.block((0,.488,0),(4.31,.04,5.31),"decking")
    rng=Random(28)
    for s in (-1,1):
        for j in range(8):
            a,b=(j-4)*.686,(j-3)*.686
            # Two ridge lights propped open, with a continuous fixed lower run.
            vent=j in ((1,2) if s<0 else (5,6))
            pane((s*.98,2.957,a),(s*.98,2.957,b),(s*eave,2.35,b),(s*eave,2.35,a))
            x,y=(s*1.08,3.49) if vent else (s*.98,2.957)
            pane((0,3.414,a),(0,3.414,b),(x,y,b),(x,y,a))
            if vent:
                m.bar((x,y,a),(x,y,b),.055,.065,"zinc")
                for edge in (a+.018,b-.018):
                    m.bar((0,3.414,edge),(x,y,edge),.048,.045,"cream")
                    m.bar((s*.98,2.96,edge),(x,y,edge),.024,.024,"steel")
            pane((s*2.22,.49,a),(s*2.22,2.35,a),(s*2.22,2.35,b),(s*2.22,.49,b))
        m.block((s*.98,2.96,0),(.066,.062,5.55),"cream")
        gutter = s*(eave+.139/2)
        m.block((gutter,2.319,0),(.139,.108,5.684),"zinc")
        m.tube([(gutter,2.32,2.62),(s*2.38,2.14,2.62),(s*2.38,.23,2.62),
                (s*2.6,.126,2.62)],.06,"alloy",8)
        z=s*2.74
        pane((-2.22,2.35,z),(0,3.414,z),(2.22,2.35,z))
        for a,b in ((-2.22,-.59),(.59,2.22),(-.59,.59)):
            if s<0 and a==-.59: continue
            pane((a,.49,z),(a,2.35,z),(b,2.35,z),(b,.49,z))
        # Raised seed trays on either side of a narrow boarded walk.
        for j in range(4):
            z=(j-1.5)*1.24
            m.block((s*1.33,.765,z),(1.23,.56,1.18),"plank",top="log")
            for k in range(9):
                x=s*1.33+.36*(k%3-1)
                t=z+.36*(k//3-1)
                y=1.13+rng.uniform(0,.223)
                # Rooted leaf rosettes, each blade folded down its midrib.
                # Replacing the little spheres also opens gaps between plants.
                for leaf in range(6):
                    a=k*2.17+leaf*2.4
                    dx,dz=cos(a),sin(a)
                    w=rng.uniform(.053,.092)
                    r=.196-.021*leaf
                    h=y+.05*leaf
                    blade=[(x,1.028,t),(x+.63*r*dx-w*dz,h-.028,t+.63*r*dz+w*dx),
                           (x+r*dx,h+.047,t+r*dz),(x+.63*r*dx+w*dz,h-.028,t+.63*r*dz-w*dx),
                           (x+.59*r*dx,h+.026,t+.59*r*dz)]
                    for side in (-1,1):
                        n=len(m.verts)
                        m.verts.extend(blade)
                        for edge in range(4):
                            tile="cargo" if side>0 and (edge+leaf)%4 else "fabric"
                            m.face((n+edge,n+(edge+1)%4,n+4)[::side],tile)
                if k%3==1:
                    m.pipe((x,1.044,t),(x,y+.349,t),.016,"web",n=4)
                    m.bulb((x,y+.363,t),(.077,.059,.08),"straw" if s<0 else "red",6,3)
        for j in range(9):
            z=(j-4)*.686
            m.block((s*2.227,1.414,z),(.096,1.94,.073),"cream")
            m.block((s*1.146,2.906,z),(2.578,.089,.08),"cream",rot=rotation(0,0,-s*25))
        for y in (base+.069/2,1.61,2.337):
            m.block((s*2.239,y,0),(.091,.069,5.628),"cream")
            if s<0 and y==1.61:
                for side in (-1,1):
                    m.block((side*1.43,y,-2.738),(1.69,.069,.088),"cream")
            else:
                m.block((0,y,s*2.738),(4.56,.069,.088),"cream")
        for j in range(-3,4):
            if j==0 and s<0: continue
            m.block((j*.583,1.41,s*2.737),(.074,1.931,.084),"cream")
    m.block((0,3.454,0),(.134,.123,5.83),"zinc")
    # Fit the stiles between full-width rails around the door glass.
    step, edge, rail = .4125, .6025, .098
    inner, lo, hi = .49, .99, 2.3
    front, back = -2.898, -2.772
    m.block((0,step-.415/2,-3.023),(1.34,.415,.47),"crete")
    box(m,(-edge,step,front),(edge,lo-rail,back),"plank")
    for bottom in (lo-rail,hi):
        box(m,(-edge,bottom,front),(edge,bottom+rail,back),"wood")
    for side in (-1,1):
        box(m,(side*inner,lo,front),(side*edge,hi,back),"wood")
    z = (front+back)/2
    pane((-inner,lo,z),(-inner,hi,z),(inner,hi,z),(inner,lo,z))
    m.block((.537,1.108,-2.91),(.091,.249,.053),"trim")
    m.tube([(.538,1.152,-2.903),(.538,1.152,-3.009),(.356,1.152,-3.009)],.027,"alloy")


def swan(m):
    m.bulb((0,.12,0),(.32,.248,.643),"cream",12,6)
    for s in (-1,1):
        m.bulb((s*.166,.251,-.102),(.176,.213,.499),"cream",10,5,rotation(16))
        for i in range(4):
            m.bulb((s*(.159+.047*i),.339-.028*i,-.391+.057*i),
                   (.054,.069,.322),"cream",6,3,rotation(25,-s*9))
        m.bulb((s*.067,.879,.526),(.031,.041,.066),"trim",6,3)
        m.bulb((s*.083,.889,.484),(.019,.019,.019),"night",6,4)
    m.tube([(0,.18,.341),(0,.322,.451),(0,.437,.475),(0,.548,.421),(0,.654,.342),
            (0,.753,.318),(0,.827,.357),(0,.869,.444)],
           [.144,.105,.076,.069,.063,.061,.074,.079],"cream",8)
    m.bulb((0,.87,.466),(.093,.092,.134),"cream",10,5)
    m.lathe((0,.85,.55),(0,.806,.71),[(0,.056),(.38,.051),(1,.029)],"clay",8,top="trim")


def models():
    m=Building("Landmark")
    windmill(m)
    glasshouse(m.joint("Glasshouse",ORIGIN),m.joint("Panes",ORIGIN))
    for name,build in (("Granary",grain_store),("Market",market),("ClockHall",clock_hall),
                       ("SpiceStall",lambda part: stall(part,False)),("RugStall",lambda part: stall(part,True)),
                       ("SaltBench",salt_bench),("CourtWall",court_wall),
                       ("YardWall",lambda part: court_wall(part,True)),("KilnStack",kiln_stack),
                       ("Swan",swan)):
        build(m.joint(name,ORIGIN))
    yield m
