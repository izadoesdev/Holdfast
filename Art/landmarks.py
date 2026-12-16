"""Roadside landmarks. All variants use the village atlas and an origin at grade."""
from math import cos, sin, pi, tan
from random import Random

import numpy as np

from district import Building, ORIGIN, box, canvas, porch_light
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
                       ("Swan",swan)):
        build(m.joint(name,ORIGIN))
    yield m
