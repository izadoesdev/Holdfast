"""Roadside landmarks. All variants use the village atlas and an origin at grade."""
from math import cos, sin, pi
from random import Random

from district import Building, ORIGIN
from mesh import rotation


def windmill(m):
    m.lathe((0,-.45,0),(0,7.99,0),[(0,2.36),(.17,2.31),(.72,1.73),(1,1.54)],
            "plaster",20,smooth=False)
    m.pipe((0,-.47,0),(0,.72,0),2.41,"brick",tip=2.35,n=20)
    m.lathe((0,7.8,0),(0,10.32,0),[(0,1.81),(.17,1.856),(.62,1.22),(.93,.38),(1,.06)],
            "roof",16,smooth=False)
    m.pipe((0,10.25,0),(0,10.72,0),.066,"steel",n=6)
    m.block((0,1.08,-2.27),(1.28,2.19,.28),"log")
    for s in (-1,1):
        m.block((s*.298,1.04,-2.43),(.56,2.06,.091),"plank")
        for y in (.31,1.83):
            m.block((s*.298,y,-2.49),(.56,.094,.057),"trim")
    for i in range(16):
        a=i*pi/8
        x,z=sin(a),cos(a)
        m.block((2.26*x,4.01,2.26*z),(.93,.134,.96),"decking",rot=rotation(0,i*22.5))
        m.bar((1.99*x,3.04,1.99*z),(2.62*x,3.98,2.62*z),.1,.113,"log")
        m.pipe((2.63*x,4,2.63*z),(2.63*x,4.92,2.63*z),.046,"wood",n=5)
        if i%4==0:
            for y,r in ((2.96,2.14),(6.04,1.842)):
                m.block((r*x,y,r*z),(.729,1.08,.164),"trim",rot=rotation(0,i*22.5))
                m.block(((r+.09)*x,y,(r+.09)*z),(.574,.906,.045),"glass",rot=rotation(0,i*22.5))
                m.block(((r+.122)*x,y,(r+.122)*z),(.054,.92,.036),"cream",rot=rotation(0,i*22.5))
    for y in (4.47,4.9):
        m.tube([(2.63*sin(i*pi/8),y,2.63*cos(i*pi/8)) for i in range(17)],.047,"timber",6)
    m.pipe((0,7.93,-1.22),(0,7.93,-3.16),.197,"alloy",n=10)
    sails=m.joint("Sails",ORIGIN)
    sails.pipe((0,0,.13),(0,0,-.267),.338,"wood",cap="steel",n=12)
    for i in range(4):
        a=i*pi/2
        def beam(u,v,z=0):
            return (u*cos(a)-v*sin(a),u*sin(a)+v*cos(a),z)
        sails.bar(beam(0,0),beam(0,6.28),.138,.169,"log")
        sails.bar(beam(1.09,1.56),beam(1.09,6.21),.072,.074,"wood")
        for j in range(11):
            y=1.61+j*.455
            sails.bar(beam(-.134,y,-.05),beam(1.18,y,-.05),.062,.071,"timber")
            if j not in (0,10):
                sails.block(beam(.553,y+.216,.024),(1.027,.447,.045),"cream" if j<9 else "red",
                            rot=rotation(0,0,i*90))


def grain_store(m):
    for x,z,h in ((-1.22,-.96,6.27),(1.22,-.96,5.72),(0,1.19,7.13)):
        m.pipe((x,-.35,z),(x,.39,z),1.2,"crete",n=18)
        m.pipe((x,.36,z),(x,h,z),1.134,"zinc",n=24)
        for j in range(7):
            y=.5+j*(h-.58)/6
            m.pipe((x,y,z),(x,y+.072,z),1.151,"alloy",n=24)
        m.pipe((x,h,z),(x,h+.947,z),1.229,"roof",tip=.16,n=18)
        m.pipe((x,h+.86,z),(x,h+1.13,z),.218,"rust",n=10)
        m.tube([(x,h+.99,z),(x,8.61,z),(.05,8.81,.03)],.105,"alloy",7)
        for s in (-1,1):
            m.pipe((x+s*.218,.18,z-1.19),(x+s*.218,h+.21,z-1.19),.032,"steel",n=5)
        for i in range(int(h/.34)):
            m.bar((x-.23,.283+i*.34,z-1.19),(x+.23,.283+i*.34,z-1.19),.038,.04,"steel")


def clock_hall(m):
    m.block((0,.03,0),(4.57,.87,5.49),"crete",.067)
    m.block((0,2.135,.12),(4.24,3.66,5.01),"brick")
    m.hull([(3.91,4.21,4.96,0,0,.12),(5.456,.04,4.96,0,0,.12)],"plaster")
    for s in (-1,1):
        m.block((s*1.15,4.633,.12),(2.92,.158,5.62),"roof",rot=rotation(0,0,-s*36))
        for z in (-1.47,.04,1.55):
            m.block((s*2.137,2.24,z),(.154,2.36,.936),"plaster")
            m.block((s*2.22,2.24,z),(.042,2.11,.769),"glass")
            for y in (1.54,2.22,2.9):
                m.block((s*2.26,y,z),(.045,.057,.787),"wood")
        m.block((s*1.939,2.19,-2.418),(.238,3.714,.207),"plaster")
    m.block((0,4.122,-1.56),(2.244,8.41,2.296),"plaster",.041)
    m.block((0,1.251,-2.731),(1.438,2.58,.139),"plank")
    m.block((0,.177,-2.943),(1.773,.382,.571),"crete")
    for y in (3.24,5.94,8.26):
        m.block((0,y,-1.56),(2.468,.183,2.51),"wood")
    for i in range(4):
        x,z=sin(i*pi/2),cos(i*pi/2)
        def dial(u,v,r):
            return (x*r+z*u,7.097+v,-1.56+z*r-x*u)
        m.pipe(dial(0,0,1.112),dial(0,0,1.211),.87,"alloy",cap="cream",n=16)
        for j in range(12):
            a=j*pi/6
            m.bar(dial(.646*sin(a),.646*cos(a),1.227),dial(.77*sin(a),.77*cos(a),1.227),.044,.045,"trim")
        m.bar(dial(0,0,1.24),dial(-.485,.34,1.24),.065,.063,"night")
        m.bar(dial(0,0,1.24),dial(.323,.284,1.24),.08,.08,"night")
    m.hull([(8.33,2.93,2.93,0,0,-1.56),(10.94,.223,.223,0,0,-1.56)],"roof")
    m.pipe((0,10.9,-1.56),(0,11.88,-1.56),.046,"steel",n=6)
    m.bulb((0,11.02,-1.56),(.185,.185,.185),"straw",8,4)


def market(m):
    rnd=Random(133)
    for x in (-1.92,1.92):
        for z in (-1.21,1.21):
            m.pipe((x,-.24,z),(x,2.27,z),.069,"timber",n=6)
    for s in (-1,1):
        m.bar((-2.08,2.206,s*1.21),(2.08,2.206,s*1.21),.113,.112,"wood")
        for i in range(13):
            x=(i-6)*.346
            tile="cream" if i%2 else "red"
            m.block((x,2.549,s*.76),(.346,.057,1.72),tile,rot=rotation(s*25))
            m.block((x,2.043,s*1.536),(.346,.315,.048),tile)
    m.block((0,.472,-.96),(3.63,.887,.807),"plank")
    for i in range(6):
        x=(i-2.5)*.586
        m.block((x,1.012,-.939),(.561,.218,.683),"crate",top="log")
        for j in range(9):
            m.bulb((x+(j%3-1)*.151,1.136+rnd.random()*.065,-.937+(j//3-1)*.179),
                   (.087,.094,.094),("red","straw","canvas")[i%3],6,3)
    for x in (-1.41,.27,1.37):
        m.block((x,.373,.795),(.81,.732,.76),"crate")
    for i in range(3):
        m.lathe((-2.036+i*.43,0,1.617),(-2.036+i*.43,.738,1.617),
                [(0,.19),(.65,.247),(.91,.141),(1,.164)],"bag",8)


def glasshouse(m,panes):
    def pane(*points):
        start=len(panes.verts)
        panes.verts.extend(points)
        panes.face(tuple(range(start,start+len(points))),"glass")

    m.block((0,.091,0),(4.527,.783,5.563),"brick")
    m.block((0,.488,0),(4.31,.04,5.31),"decking")
    rng=Random(28)
    for s in (-1,1):
        for j in range(8):
            a,b=(j-4)*.686,(j-3)*.686
            # Two ridge lights propped open, with a continuous fixed lower run.
            vent=j in ((1,2) if s<0 else (5,6))
            pane((s*.98,2.957,a),(s*.98,2.957,b),(s*2.28,2.35,b),(s*2.28,2.35,a))
            x,y=(s*1.08,3.49) if vent else (s*.98,2.957)
            pane((0,3.414,a),(0,3.414,b),(x,y,b),(x,y,a))
            if vent:
                m.bar((x,y,a),(x,y,b),.055,.065,"zinc")
                for edge in (a+.018,b-.018):
                    m.bar((0,3.414,edge),(x,y,edge),.048,.045,"cream")
                    m.bar((s*.98,2.96,edge),(x,y,edge),.024,.024,"steel")
            pane((s*2.22,.49,a),(s*2.22,2.35,a),(s*2.22,2.35,b),(s*2.22,.49,b))
        m.block((s*.98,2.96,0),(.066,.062,5.55),"cream")
        m.block((s*2.29,2.319,0),(.139,.108,5.684),"zinc")
        m.tube([(s*2.29,2.32,2.62),(s*2.38,2.14,2.62),(s*2.38,.23,2.62),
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
                y=1.12+rng.uniform(0,.21)
                m.bulb((x,y,t),(.216,y-1.01,.205),"fabric" if j%2 else "cargo",6,4)
                if k%3==1:
                    m.bulb((x,y*2-1.03,t),(.084,.063,.087),"straw" if s<0 else "red",6,3)
        for j in range(9):
            z=(j-4)*.686
            m.block((s*2.227,1.414,z),(.096,1.94,.073),"cream")
            m.block((s*1.146,2.906,z),(2.578,.089,.08),"cream",rot=rotation(0,0,-s*25))
        for y in (.49,1.61,2.337):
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
    m.block((0,.553,-2.835),(1.205,.89,.126),"plank")
    for side in (-1,1):
        m.block((side*.544,1.628,-2.835),(.117,1.38,.126),"wood")
    for y in (.98,2.298):
        m.block((0,y,-2.835),(1.2,.098,.126),"wood")
    pane((-.49,.99,-2.835),(-.49,2.3,-2.835),(.49,2.3,-2.835),(.49,.99,-2.835))
    m.block((0,.205,-3.023),(1.34,.415,.47),"crete")
    m.block((.446,1.02,-2.971),(.057,.223,.086),"steel")


def swan(m):
    m.bulb((0,.12,0),(.32,.248,.643),"cream",12,6)
    for s in (-1,1):
        m.bulb((s*.166,.251,-.102),(.176,.213,.499),"cream",10,5,rotation(16))
        m.bulb((s*.083,.889,.484),(.019,.019,.019),"night",6,4)
    m.tube([(0,.18,.341),(0,.428,.477),(0,.647,.349),(0,.843,.362),(0,.869,.444)],.071,"cream",8)
    m.bulb((0,.87,.466),(.093,.092,.134),"cream",10,5)
    m.pipe((0,.85,.55),(0,.806,.71),.057,"clay",tip=.031,n=7)


def models():
    m=Building("Landmark")
    windmill(m)
    glasshouse(m.joint("Glasshouse",ORIGIN),m.joint("Panes",ORIGIN))
    for name,build in (("Granary",grain_store),("Market",market),("ClockHall",clock_hall),
                       ("Swan",swan)):
        build(m.joint(name,ORIGIN))
    yield m
