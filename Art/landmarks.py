"""Roadside landmarks. All variants have an origin at grade."""
from math import cos, sin, pi
from random import Random

from mathutils import Vector

from district import BAZAAR, VILLAGE, Building, ORIGIN, Wall, canvas, porch_light, spall
from interior import Room, UPPER, solid
from mesh import Model, Part, circle, octagon, rotation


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


def clock_hall(m,salt=False):
    if salt:
        m.atlas=BAZAAR
    m.block((0,.03,0),(4.57,.87,5.49),"crete",.067)
    m.block((0,2.135,.12),(4.24,3.66,5.01),"plaster" if salt else "brick")
    # The nave roof ends against the back of the front pair of tower pilasters.
    tower, offset, depth = -1.56, 1.092, .241
    front, rear = tower-offset+depth/2, 2.93
    if salt:
        # Pointed earthen vault with a lime wash over the ribs.
        section=((3.73,2.23),(4.025,2.103),(4.34,1.83),(4.72,1.385),
                 (5.066,.916),(5.353,.426),(5.48,.092))
        m.hull([(h,2*r,rear-front,0,0,(front+rear)/2) for h,r in section],"lime",top="cream")
        for z in (-2.47,-.736,.789,2.23,2.88):
            m.tube([(-r,h,z) for h,r in section]+[(r,h,z) for h,r in reversed(section)],.061,"cream",6)
    else:
        m.hull([(3.91,4.21,4.96,0,0,.12),(5.456,.04,4.96,0,0,.12)],"plaster")
    for s in (-1,1):
        if salt:
            m.block((s*2.19,3.668,.17),(.335,.211,5.36),"cream")
            m.block((s*2.135,3.493,.17),(.136,.129,5.15),"mosaic")
            for j in range(10):
                m.pipe((s*2.11,3.625,-2.24+j*.524),(s*2.403,3.625,-2.24+j*.524),.074,"log",n=7)
        else:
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
    if salt:
        arch(m,0,2.493,-2.745,1.66,.503,"cream")
    else:
        m.block((0,2.647,-2.771),(1.817,.171,.318),"wood")
    porch_light(m,0,2.99,-2.711)
    for y in (3.24,5.94,8.26):
        m.block((0,y,tower),(2.468,.183,2.51),"cream" if salt else "wood")
        if salt:
            m.block((0,y-.148,tower),(2.347,.117,2.381),"mosaic")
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
    if salt:
        # Setbacks keep the ventilated lantern within the taper of the old spire.
        for i in range(3):
            y=8.33+.548*i
            w=2.715-.572*i
            m.hull([(y,w,w,.065,0,tower),(y+.548,w-.146,w-.146,.047,0,tower)],
                   "plaster",top="cream")
            m.block((0,y+.52,tower),(w,.124,w),"cream",.046)
            for s in (-1,1):
                for j in range(3-i):
                    a=.584*(j-(2-i)*.5)
                    m.block((a,y+.267,tower+s*(w/2-.026)),(.307,.273,.055),"vent")
                    m.block((s*(w/2-.026),y+.267,tower+a),(.055,.273,.307),"vent")
        m.lathe((0,9.983,tower),(0,10.94,tower),[(0,.624),(.29,.519),(.62,.391),
                (.86,.254),(1,.115)],"mosaic",16)
    else:
        m.hull([(8.33,2.93,2.93,0,0,tower),(10.94,.223,.223,0,0,tower)],"roof")
    for s in (-1,1):
        for t in (-1,1):
            if not salt:
                m.bar((s*1.469,8.336,tower+t*1.469),(s*.11,10.951,tower+t*.11),.079,.081,"zinc")
            m.block((s*1.077,4.585,tower+t*offset),(.225,2.564,depth),"cream",.025)
            m.block((s*1.091,7.08,tower+t*1.115),(.166,2.214,.177),"cream",.014)
        # The loft's louvred vent has a dark recess behind angled boards.
        m.block((s*.405,4.624,-2.739),(.077,1.51,.14),"wood")
    m.block((0,4.638,-2.714),(.764,1.378,.056),"night")
    for j in range(8):
        m.block((0,4.039+.171*j,-2.781),(.726,.089,.197),"mosaic" if salt else "timber",rot=rotation(-26))
    m.block((0,3.898,-2.775),(.989,.115,.272),"crete")
    m.block((0,5.401,-2.772),(.986,.091,.302),"zinc")
    m.pipe((0,10.9,tower),(0,11.88,tower),.046,"steel",n=6)
    m.bulb((0,11.02,tower),(.185,.185,.185),"straw",8,4)
    if salt:
        m.bulb((0,11.46,tower),(.114,.151,.114),"straw",8,4)
        return
    m.bar((-.814,11.59,tower),(.851,11.59,tower),.058,.054,"trim")
    for s in (-1,1):
        m.bar((.586,11.59+s*.141,tower),(.866,11.59,tower),.059,.062,"straw")
        m.bar((-.747,11.59+s*.184,tower),(-.48,11.59,tower),.144,.049,"rust")


def shade(m,x,y,z,w,d,tile,fall,slack=0):
    start=len(m.faces)
    phase=x*.71+y*5.7+d
    def row(t,drop=0):
        points=[]
        bow=4*t*(1-t)
        for i in range(25):
            u=i/24
            tension=4*u*(1-u)
            # The rails keep the two ends taut. Most of the weight hangs
            # between them, with small diagonal creases near the ties.
            fold=.014*sin(u*19+phase-4*t)*(1-tension)
            sag=bow*((.07+.038*abs(d)+slack)*(.36+.64*tension)+fold)
            if slack:
                # The sides sit on the sloping stays. Leave a broad pocket
                # between them and pull a diagonal from the higher tie.
                bias=slack*(2*u-1)*(2*t-1)
                sag+=bow*tension*(.058*abs(d)+bias+.035*sin(8*u-3*t+phase))
            hem=drop*(1+.61*tension+.036*sin(i*7+phase))
            points.append((x+w*(u-.5),y-fall*t-sag-hem,z-d*t+drop*fold))
        return points
    end=row(1,.18)
    bend=abs(d)/(abs(d)+.18)
    canvas(m,[row(i/12) for i in range(13)],tile,v_range=(0,bend))
    canvas(m,[row(1),end],tile,v_range=(bend,1))
    for i,(u,v,a) in enumerate(end):
        if sin(i*8+phase)<.16: continue
        m.pipe((u,v,a),(u+.009*cos(i),v-.032-.018*sin(i),a+.011),.005,"bag",tip=.002,n=4)
    cloth=set(range(start,len(m.faces)))
    m.bar((x-w/2,y-fall,z-d),(x+w/2,y-fall,z-d),.075,.085,"log")
    for i in range(-3,4):
        u=x+i*w/7
        v=y-fall-.18-.11*(1-(i/3.5)**2)
        m.pipe((u,v,z-d),(u,v-.105,z-d),.016,"straw",tip=.046,n=5)
    return cloth


_JAR_PROFILE=((0,.19),(.22,.32),(.61,.37),(.79,.28),(.9,.15),(.95,.19),(1,.19),(1,.12),(.84,.11))


def jar(m,x,y,z,h,tile):
    m.lathe((x,y,z),(x,y+h,z),[(t,h*r) for t,r in _JAR_PROFILE],tile,9,top="night")


def stall_curtains(m,y,rugs):
    # Return the backcloth along one stay for shade when the sun is parallel
    # to the rear rail. Draw the hems inside the posts, clear of the goods.
    side=-1 if rugs else 1
    back,flank=[],[]
    for t in (0,.11,.33,.58,.82,1):
        end=1.56-.095*t**3
        rear=1.38-.22*t**3
        def drop(u,rail):
            sag=.18*t*(1-t)*cos(3*pi*u)**2
            return (rail+.045)*(1-t)+(.017+.006*sin(17*u+side))*t-sag
        def fold(u):
            return sin(pi*u)*(.06*sin(24*u+side*t*2)+.032*sin(39*u-3*t))
        back.append([(side*end*(1-2*u),drop(u,y),rear-t**2*(.09*sin(pi*u)+fold(u)))
                     for u in (i/24 for i in range(25))])
        flank.append([(side*(end+t*(1.45-t)*fold(u)),drop(u,y-(y-2.34+.045)*1.61*u/2.74),
                       rear-(rear+.235)*u) for u in (i/14 for i in range(15))])
    canvas(m,back,"straw" if rugs else "fabric")
    canvas(m,flank,"rug" if rugs else "straw")
    for row,step,dx,dz in ((back[0],8,0,.052),(flank[0],6,.05,0)):
        for x,h,z in row[step//2::step]:
            m.tube([(x,h-.104,z),(x-dx,h-.052,z-dz),(x-dx,h+.014,z-dz),
                    (x+dx,h+.014,z+dz),(x+dx,h-.052,z+dz),(x,h-.104,z)],.012,"bag",4)


def stall(m,rugs):
    # Tie two corners high and two low. The trade counter, stock and posts
    # stay inside the foot exclusion even where adjacent canopies meet.
    m.atlas=BAZAAR
    y=2.77 if rugs else 3.06
    for s in (-1,1):
        for z,h in ((1.38,y),(-1.36,2.34)):
            m.pipe((s*1.58,-.16,z),(s*1.58,h+.13,z),.062,"log",n=6)
            m.bar((s*1.58,h-.48,z),(s*1.14,h-.055,z),.057,.068,"timber")
        m.bar((s*1.58,y,1.38),(s*1.58,2.34,-1.36),.066,.078,"log")
    m.block((0,y,1.38),(3.95,.073,.083),"timber")
    m.canopy=shade(m,0,y+.045,1.38,3.94,3.06,"red" if rugs else "straw",y-2.34,.056 if rugs else -.047)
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

    # Keep ties, tassels and loose stock out of the surveyed timber cover.
    start=len(m.faces)
    stall_curtains(m,y,rugs)
    for s in (-1,1):
        x=s*1.58
        for z,h in ((1.38,y),(-1.36,2.34)):
            m.tube([(x+.075*cos(i*pi/4),h-.075+i*.004,z+.075*sin(i*pi/4))
                    for i in range(25)],.012,"bag",5)
        m.tube([(x,2.36,-1.36),(s*1.77,2.35,-1.54),(s*1.965,2.39,-1.68)],.015,"bag")
    if rugs:
        # Samples hang clear of the standing rolls behind the counter.
        for i,tile in enumerate(("fabric","rug","straw","red")):
            x=.24+i*.317
            length=(.91,1.28,1.04,.85)[i]
            canvas(m,[[(x+u,y+.05-t*length,1.319+.034*sin(25*u+2*t+i)-.03*t)
                       for u in (-.14,-.07,0,.07,.14)] for t in (0,.12,.45,.79,1)],tile)
            for dx in (-.109,.109):
                m.tube([(x+dx,y-.067,1.288),(x+dx,y+.061,1.308),
                        (x+dx,y+.061,1.447),(x+dx,y-.047,1.447)],.011,"bag",4)
        # A roll's spiral and the frayed edge of its sample show below the shade.
        for i in range(6):
            x=(i-2.5)*.484
            h=.41+i%3*.106
            for j in range(13):
                u=x+(j-6)*.034
                m.pipe((u,h,-1.27),(u+.009*sin(j),h-.084-.02*cos(j*3),-1.276),.008,"bag",n=4)
            cap=1.293+i%3*.16
            m.tube([(x+(.207-.003*j)*cos(j*.48),cap,.72+(.207-.003*j)*sin(j*.48))
                    for j in range(54)],.011,"trim",4)
    else:
        # Sloped piles in open bins with a scooping cup on the edge.
        for i,tile in enumerate(("straw","red","canvas","bag","rust")):
            x=(i-2)*.603
            m.lathe((x,1.08,-.76),(x,1.32+.045*sin(i*3),-.76),
                    [(0,.255),(.19,.231),(.89,.076),(1,.042)],tile,14)
            for s in (-1,1):
                m.block((x+s*.272,1.066,-.76),(.026,.144,.753),"timber")
            m.lathe((x,1.099,-1.04),(x,1.164,-1.04),[(0,.048),(1,.079),(.96,.066),(.32,.048)],"zinc",10,top="trim")
            m.bar((x,1.124,-1.094),(x+.081,1.178,-1.247),.024,.018,"wood")
        # A scale hangs from the rail. The two pans have different loads.
        m.pipe((-.58,2.38,-1.36),(-.58,2.01,-1.36),.012,"steel")
        m.bar((-.94,2.054,-1.36),(-.22,1.966,-1.36),.026,.028,"rust")
        for side in (-1,1):
            x,h=-.58+side*.36,1.61-side*.044
            m.lathe((x,h,-1.36),(x,h+.067,-1.36),[(0,.066),(1,.174),(.98,.157),(.14,.059)],"alloy")
            for j in range(3):
                m.pipe((x,h+.4,-1.36),(x+.17*cos(j*2*pi/3),h+.064,-1.36+.17*sin(j*2*pi/3)),.007,"steel",n=4)
    m.canopy.update(range(start,len(m.faces)))


def _spill(m,rng,x,z,tiles,near):
    # Half bricks and flakes of render, sunk into the dust at the break.
    start=len(m.verts)
    for i in range(9 if near else 3):
        s=.34 if i<3 else .2
        a=i*2.4
        u=x+cos(a)*rng.uniform(.08,.57)
        v=z+sin(a)*rng.uniform(.08,.44)
        m.block((u,s*.083,v),(s*rng.uniform(.79,1.24),s*.33,s*.59),
                tiles[i%len(tiles)],rot=rotation(rng.uniform(-17,17),rng.uniform(0,180),rng.uniform(-10,10)))
    assert max(v.y for v in m.verts[start:])<.16, "Loose masonry must stay below a boot top"


def _crown(m,rng,x,y,z,length,tile,near,turn=False):
    # Remaining headers above a broken mortar bed.
    n=max(2,round(length/.265))
    pitch=length/n
    for i in range(n):
        u=(i+.5)*pitch-length/2
        v=rng.uniform(-.11,.11)
        h=rng.uniform(.038,.078)
        d=rng.uniform(.29,.54)
        angle=rng.uniform(-9,9)
        if not near and i%3: continue
        width=pitch*.95 if near else min(2,n-i)*pitch
        if not near: u+=(width-pitch)/2
        m.block((x+(v if turn else u),y+h*.09,z+(u if turn else v)),
                (width,h,d),tile,
                rot=rotation(2.5*sin(i),angle+90*turn,2*cos(i)))


def _run(m,wall,height,tile,wash,rng,near):
    a,b=wall.span
    # Leave a gap in the last course at the tumbled end, above the full-height core.
    extent=(b-a)*rng.uniform(.59,.91)
    x,y,z=wall.at(a+extent/2,height)
    _crown(m,rng,x,y,z,extent,tile,near,wall.along==2)
    if not wash: return
    # Exposed courses along the damp line. Leave bare patches where the render split.
    for side in (-1,1):
        phase=rng.uniform(0,6)
        n=max(2,round((b-a)*(8 if near else 3)))
        for i in range(n+1):
            s=a+i*(b-a)/n
            low=.22+height*(.1+.095*sin(s*4+phase))+.09*sin(s*34+phase)
            high=height*(.89+.06*sin(6*s))+.062*cos(s*31+phase)-.023
            k=len(m.verts)
            m.verts.extend(wall.at(s,h,side*(wall.t/2+.007)) for h in (low,high))
            if i:
                ids=(k-2,k,k+1,k-1)[::side*(1-wall.along)]
                m.face(ids,wash,[(.5+m.verts[j][wall.along]/8,.91-m.verts[j].y/3.3) for j in ids])
    if near and b-a>.9 and height>1.5:
        for side in (-1,1):
            face=Wall(wall.along,wall.plane,side,wall.span,wall.t+.018)
            for t in (.23,.29):
                face.stain(m,a+t*(b-a),height*.88,height*(.27+.09*cos(t*77)),
                           "crete" if m.atlas is not BAZAAR else "earth")


def court_wall(m,style,near,flat=None):
    long=style in ("works","yard","lime","adobe")
    end,z,back=(3.6,1.04,-1.66) if long else (1.9,.44,-.94)
    x=.43-end
    tile,wash={
        "mill":("brick","plaster"), "garden":("brick","cream"), "shell":("brick",None),
        "works":("brick","plaster"), "court":("brick","cream"), "clay":("brick","plaster"),
        "stone":("plaster","cream"), "yard":("brick","plaster"), "lime":("plaster","cream"),
        "adobe":("plaster",None)
    }[style]
    rng=Random(style)
    piers=((x,z,2.35),(.27,z,2.31),(x,back,1.86))
    inlays=near and style in ("court","yard")
    # The base meshes supply collision for every finish. Keep all their surveyed faces.
    m.wall_path=[(x,back-.46),(x,z),(end,z)]
    m.block((0,.15,z),(2*end,.74,.72),tile,.06 if near else 0)
    low=m
    if flat:
        # Stop the continuous plinth inside the pier. Keep its bond registered at the return.
        low=Part("Run",atlas=m.atlas)
        offset=0
        for face in m.faces:
            for i,k in enumerate(face):
                if m.verts[k].x<.4: continue
                for j,l in enumerate(face):
                    if m.verts[l].x<0 and m.verts[l].yz==m.verts[k].yz:
                        t=(.29-m.verts[l].x)/(m.verts[k].x-m.verts[l].x)
                        m.uvs[offset+i]=tuple(a+(b-a)*t for a,b in zip(m.uvs[offset+j],m.uvs[offset+i]))
            offset+=len(face)
        for v in m.verts:
            if v.x>0: v.x+=.29-end
    m.block(((x+.27)/2,1.34,z),(.27-x,1.64,.51),tile)
    m.block(((x+.27)/2,2.22,z),(.27-x,.12,.65),tile,.04 if near else 0)
    low.block(((end+.27)/2,.733,z),(end-.27,.426,.52),tile)
    low.block(((end+.27)/2,1.013,z),(end-.27,.134,.64),tile,.04 if near else 0)
    m.block((x,.744,(back+z)/2),(.58,1.86,z-back),tile)
    m.block((x,1.742,(back+z)/2),(.68,.136,z-back),tile)
    for u,v,h in piers:
        foot=len(m.verts)
        if flat and u==.27 and near:
            # Only the foot of the pier loses its outer leaf.
            m.hull([(y,.58,.82,.056,u,v) for y in (-.2,1.09,h)],tile)
            for p in m.verts[foot:]:
                if p.x>.55 and p.y<0: p.x=.254
        else:
            m.block((u,h/2-.1,v),(.58,h+.2,.82),tile,.056 if near else 0)
            if flat and u==.27:
                for p in m.verts[foot:]:
                    if p.x>.55 and p.y<0: p.x=.504
        m.block((u,h+.069,v),(.68,.138,.92),tile,.076 if near else 0)
    if inlays:
        for i in range(-1,2):
            m.block(((x+.27)/2+.34*i,1.83,z),(.14,.14,.56),tile,rot=rotation(z=45))
    if long:
        low.block((end-.32,.52,z),(.61,1.26,.76),tile,.032 if near else 0)
        if inlays:
            for i in range(6):
                m.block((x+.56+i*.47,1.12,z),(.39,.19,.532),tile)

    start=len(m.faces)
    # Clad both faces where the return and its buttresses share a plane.
    m.block((x,.746,(back+z)/2),(.592,1.86,z-back+.45),tile)
    # The low ledge stays open at standing height.
    _run(m,Wall(0,z,1,(x+.29,-.02),.51),2.28,tile,wash,rng,near)
    _run(low,Wall(0,z,1,(.56,end-.61 if long else end),.52),1.08,tile,wash,rng,near)
    if long: _run(low,Wall(0,z,1,(end-.61,end),.76),1.15,tile,wash,rng,near)
    _run(m,Wall(2,x,1,(back+.41,z-.435),.592),1.81,tile,wash,rng,near)
    for u,v,h in piers:
        panel=Wall(0,z,1,(u-.23,u+.23),.82) if v==z else Wall(2,x,1,(back-.354,back+.41),.592)
        _run(m,panel,h+.138,tile,wash,rng,near)
        shoulder=(.58,.903) if v==z else (.667,.82)
        m.hull([(h-.19,.574,.815,0,0,0),(h+.01,*shoulder,0,0,0)],tile,origin=(u,0,v))
    # These fragments sit across the broken ends, below a boot top.
    for u,v in ((end+.05,z-.23),(x+.21,back-.49),(.57,z+.48)):
        _spill(m if u<0 else low,Random(style+str(u)),u,v,(tile,tile,wash or "crete"),near)
    m.canopy=range(start,len(m.faces))
    if flat:
        _breach(m,flat,style,near,end,z,tile,wash,sum(len(f)-2 for f in low.faces)-(16 if near else 0))


def _breach(stub,m,style,near,end,z,tile,wash,budget):
    """The toe stays keyed into the pier. The rest can turn with the tracks."""
    rng=Random(style+" breach")
    clay=style in ("adobe","clay")
    stone=style in ("stone","lime")
    core="earth" if clay else tile
    salt=m.atlas is BAZAAR
    start=len(stub.faces)
    for i in range(3 if near else 2):
        # The facing breaks back to shorter headers on each rise.
        h=.246 if near else .33
        tip=(.559,.504,.467)[i] if near else (.559,.54)[i]
        k=len(stub.verts)
        stub.hull([(h*i-.015,tip-.19,.61-.05*i,0,(tip+.19)/2,z+.034*(-1)**i),
                   (h*(i+1),tip-.217,.49-.021*i,0,(tip+.19)/2,z-.056*(-1)**i)],
                  core,top=wash or tile)
        for p in stub.verts[k+4:]:
            p.x+=rng.uniform(-.055,.012)
            p.y+=rng.uniform(-.053,.022)
    budget-=sum(len(f)-2 for f in stub.faces[start:])

    # Fines bank up between and outside the tracks. Only a few shallow
    # pockets survive in the tread, separated by strips of bare ground.
    half=(end-.56)*.5
    lane,shoe=(1.19,.26) if half>1 else (.534,.158)
    # The iron oxide swatch carries the red of fired clay without a mortar grid.
    powder="lime" if clay else "cream" if stone else "rust"
    dust="plaster" if stone else "earth" if clay else "lime" if salt else "crete"
    brick=core=="brick"
    chips=(core,powder,core) if brick else (core,dust,core,powder)

    rim=[]
    banks=[]
    def pocket(x,v,w,d,h,paint,n):
        k=len(m.verts)
        m.verts.append(Vector((x,h,v)))
        if n>3 and h>.04: banks.append(m.verts[k])
        # Keep the damp course and painted drum rings off the ground.
        u0,v0,scale=.46,.42,.21 if paint in ("cream","lime") else .39
        if paint=="lime" and clay: u0,v0,scale=.88,.44,.115
        uv=[(u0,v0)]
        turn=rng.uniform(0,2*pi)
        for i in range(n):
            a=turn+(i+rng.uniform(-.13,.13))*2*pi/n
            r=rng.uniform(.63,1.33)
            u,t=w*r*cos(a),d*r*sin(a)
            m.verts.append(Vector((x+u,-.009,v+t)))
            if n>3:
                edge=m.verts[-1].lerp(m.verts[k],.009/(h+.009))
                rim.append((edge,m.verts[k]))
            uv.append((u0+scale*u,v0+scale*t))
        for i in range(n):
            if n>3: m.smooth.append(len(m.faces))
            a,b=1+(i+1)%n,1+i
            m.face((k,k+a,k+b),paint,[uv[0],uv[a],uv[b]])

    n=8 if near else 5
    bank=dust if brick else powder
    for sign in (-1,1):
        for i in range(2 if half>1 else 1):
            x=(2*i-1)*.41 if half>1 else 0
            pocket(x+rng.uniform(-.13,.13),.3+sign*.4,.45 if half>1 else .39,.51,rng.uniform(.054,.09),bank,n)
        pocket(sign*(half+.18),rng.uniform(-.19,.62),.33,.53,.076,bank,n)
        pocket(sign*lane,rng.uniform(-.51,.09),shoe*.83,.42,.024,powder,6 if near else 4)
        if near: pocket(sign*(lane+.042),rng.uniform(.69,1.12),shoe,.45,.018,dust,5)
    budget-=len(m.faces)
    rng.shuffle(rim)

    # A few big pieces of the coping pin down each bank. The rest is loose
    # brick, split stone or smaller clods from the same wall.
    blocks=Random(style+" blocks")
    large=8 if half>1 else 5
    # Each broken slab loses a corner. A half block buries its low edge.
    count=large+(budget-large*(13 if near else 5))//11
    for i in range(count):
        thick=near and i<large
        if i<large:
            # Lock the same coping stones to the same places at both levels.
            side=(0,1,-1,0,0,-1,1,0)[i]
            x=side*(half+blocks.uniform(.125,.295)) if side else blocks.uniform(-.77,.77)*(lane-shoe)
            v=(.225,.51,-.18,.927,-.49,.86,-.37,.57)[i]+blocks.uniform(-.175,.175)
            w=blocks.uniform(.41,.65)*(1 if i<6 else .77)
            if stone: w*=1.09
            if clay: w*=.76
            turn=rotation(y=blocks.uniform(-77,77))
            hi=blocks.uniform(.146,.23)
            low=hi*blocks.uniform(.62,.85)
            cut=blocks.uniform(.16,.44)
            paint=wash if wash and i%4==2 else core
        else:
            edge,centre=rim[i-large]
            p=banks[i-large] if i-large<len(banks) else edge.lerp(centre,blocks.uniform(.1,.59))
            x,v=p.x,p.z
            w=blocks.uniform(.17,.37)
            turn=rotation(y=blocks.uniform(0,360))
            hi=p.y+w*(.13 if abs(abs(x)-lane)<shoe else .32)
            paint=core if brick else rng.choice(chips)
        if not thick: low=-.012
        shape=[(-.52,low,-.28),(.43,low*.78,-.34),(.5,hi,.24),(-.47,hi*.88,.28)]
        if stone:
            shape=[(-.38,low,-.47),(.34,low*.88,-.27),(.47,hi,.16),(-.23,hi*.94,.39)]
        if clay:
            shape=[(-.56,low,-.24),(.31,low*.8,-.49),(.38,hi,.26),(-.27,hi*.86,.43)]
        k=len(m.verts)
        for u,y,d in shape:
            m.verts.append(Vector((x,y,v))+turn@Vector((u*w,0,d*w)))
        top=(k+3,k+2,k+1,k)
        if thick:
            uv=m.atlas.quad(paint,m.verts,top)
            m.verts.append(m.verts[k].lerp(m.verts[k+3],cut))
            m.verts[k]=m.verts[k].lerp(m.verts[k+1],cut)
            a,b,c,d=map(Vector,uv)
            m.face((k+4,*top),paint,[d.lerp(a,cut),a,b,c,d.lerp(c,cut)])
            for p in m.verts[k:k+5]:
                m.verts.append(Vector((p.x+.027,-.032,p.z+.018)))
            for a in range(5):
                b=(a+1)%5
                m.face((k+a,k+b,k+b+5,k+a+5),core)
        else:
            m.face(top,paint)
            p=m.verts[k+2].lerp(m.verts[k+3],.5)
            p.y=-.015
            m.verts.append(p)
            for f in ((4,2,3),(0,4,3),(1,2,4)):
                m.face(tuple(k+a for a in f),core)
        budget-=13 if thick else 5

    # Flat chips feather the edges of each pocket, including the far side
    # of the cut where the last shoe kicks some of the fines ahead of it.
    for i in range(budget//3):
        edge,centre=rim[(i+count-large)%len(rim)]
        p=edge.lerp(centre,rng.uniform(-.19,.47))
        x=p.x+rng.uniform(-.075,.075)
        v=p.z+rng.uniform(-.085,.13)
        track=abs(abs(x)-lane)<shoe
        r=rng.uniform(.052,.145)*(.71 if track else 1)
        pocket(x,v,r,r*.81,max(0,p.y)+r*rng.uniform(.19,.39),rng.choice(chips),3)
    assert max(p.y for p in m.verts)<.245 and budget>=0


def _rosette(m,x,y,z,r,seed,near,kind):
    rng=Random(seed)
    base=Vector((x,y,z))
    up=Vector((0,r,0))
    aloe=kind=="aloe"
    dead=kind=="dead"
    green=kind=="green"  # Low evergreen sedge: more and shorter blades, close together.
    for i in range((19 if aloe else 41 if green else 23) if near else 9 if green else 6):
        a=i*2.4+seed
        t=(i%6)/6
        d=Vector((cos(a),0,sin(a)))*r
        w=Vector((-d.z,0,d.x))*(.116 if aloe else .06 if green else .043)*(1 if near else 1.55)
        rise=up*rng.uniform(.78,1.23)*(.42 if dead else .8 if green else 1)
        mid=base+d*(.46-.35*t)+rise*(.48+.44*t)
        tip=base+d*(1-.73*t)+rise*(.04+1.62*t)
        paint=("canvas" if i%4 else "bag") if aloe else ("trim" if i%4 else "canvas") if green else ("straw" if dead or i%3 else "canvas")
        # A folded blade has a ridge catching the sun and a shaded underside.
        k=len(m.verts)
        m.verts.extend((base,mid-w,tip,mid+w))
        if not near:
            m.face((k,k+3,k+2),paint)
            m.face((k,k+2,k+1),paint)
        else:
            m.verts.append(mid+up*(.09 if aloe else .05))
            for a,b in ((k,k+3),(k+3,k+2),(k+2,k+1),(k+1,k)):
                m.face((a,b,k+4),paint)
        m.face((k,k+1,k+3),paint)
        m.face((k+2,k+3,k+1),paint)
    if kind=="sedge":
        rng=Random(seed)
        for i in range(3 if near else 1):
            a=seed+i*2.4
            p=base+Vector((.48*cos(a),rng.uniform(1.37,2.13),.48*sin(a)))*r
            m.lathe(base,p+(p-base)*.24,((0,.005),(.8,.005),(.81,.014),(1,.006)),
                    "straw",4 if near else 3)


def salt_bench(m,style,near):
    # Two end beds, centre trough, then the three pots. A dot leaves soil exposed.
    face,rim,clay,plants={
        "allotment":("brick","crete","rust","gssggdsgsdsgg"),
        "square":("crete","crete","bag","gssggdsgsggds"),
        "court":("plaster","brick","rust","ds.dgs.dsd.s."),
        "well":("plaster","cream","bag","a.d.a...d...."),
        "pots":("brick","plaster","rust","..a...d......"),
        "garden":("cream","earth","bag","ada.aa.ad.aa.")
    }[style]
    city=m.atlas is not BAZAAR
    earth="web" if city else "earth"  # Damp loam is as dark as the webbing.
    rng=Random(style)
    beds=[]
    for s in (-1,1,0):
        x,z,h,w,d=(s*1.23,.02,1.175,.61,1.32) if s else (0,.35,1.034,2.04,.66)
        # Continuous section from the recessed toe over the coping to the earth.
        wall=.03 if s else .024
        layers=[(-.21 if s else -.20,wall+.012,"footing")]
        if near:
            layers.extend([(.082 if s else .073,wall+.012,"footing"),(.11 if s else .102,wall,face)])
        layers.append((h-.106,wall,face))
        if near:
            layers.extend([(h-.086,0,"footing"),(h-.019,0,rim)])
        layers.extend([(h,.017,rim),(h,.091,rim),(h-.114,.102,face)])
        if near:
            layers.append((h-.092,.171,earth))
        start=len(m.verts)
        m.hull([(y,w-2*b,d-2*b,.026 if near else 0,x,z) for y,b,_ in layers],face,earth,
               {(j,i):tile for j,(_,_,tile) in enumerate(layers[1:]) for i in range(8)})
        if near:
            for v in m.verts[-8:]:
                v.y+=rng.uniform(-.018,.017)
            # Knock the outside arris off one corner, keeping the coping intact.
            chip=start+8*(len(layers)-4)+rng.randrange(8)
            m.verts[chip].y-=.026
        beds.extend((x if s else (j-1.5)*.434,h-.118,(j-1)*.414 if s else z)
                    for j in range(3 if s else 4))

    for i in range(3):
        x,h=(i-1)*.62,.83-i*.114
        paint=clay if i!=1 else "bag" if clay=="rust" else "rust"
        if city:
            rings=((0,.19),(.23,.31),(.61,.37),(.86,.26),(.89,.29),(.98,.29),
                   (1,.27),(1,.216),(.87,.212))
            paint="crete" if i!=1 else clay
        else:
            rings=_JAR_PROFILE
        if not near:
            rings=rings[:3]+(rings[3 if city else 4],rings[6],rings[-2],rings[-1])
        n=16 if near else 8
        m.lathe((x,0,-.43),(x,h,-.43),[(t,h*r) for t,r in rings],paint,n,
                top=earth if city or style=="garden" else "night")
        if style=="court" and i==2:
            for j in range(n):
                if sin(2*pi*j/n)<-.64:
                    for row in range(2,6 if near else 4):
                        v=m.verts[j-row*n]
                        v.y=h*.87+(v.y-h*.87)*.17
        beds.append((x,h*.84,-.43))

    start=len(m.faces)
    if near:
        for x,y,z in beds[:10]:
            p=(x+rng.uniform(-.15,.15),y+.021,z+rng.uniform(-.15,.15))
            m.bulb(p,(.057,.033,.045),rng.choice((earth,"bag","canvas")),4,3)
    rng=Random(style)
    for j,((x,y,z),kind) in enumerate(zip(beds,plants,strict=True)):
        if kind==".":
            continue
        r=rng.uniform(.21,.32) if j<10 else .23-.034*(j-10)
        _rosette(m,x,y,z,r,rng.randrange(1000),near,
                 {"g":"green","s":"sedge","d":"dead","a":"aloe"}[kind])
    if style in ("court","pots"):
        _spill(m,Random(style),1.23,-.7,(face,clay,rim),near)
    m.canopy=range(start,len(m.faces))


def kiln_stack(m,style,near):
    # Ten bonded loads on timber bearers, stepped down at the loading end.
    tile="cream" if style=="salt" else "brick"
    loads=[]
    for i in range(4):
        bottom=.55*i
        for j in range(3 if i<2 else 2):
            z=.073*((i+j)%3-1)
            x=1.12*(j-1)+(.043 if i%2 else -.043)
            length=2.17-.14*i
            loads.append((x,bottom+.25,z,length))
            # Loads touch. An open joint of a few millimetres draws as a dashed black line from any height.
            m.block((x,bottom+.25,z),(1.12,.52,length),tile,.042 if near else 0)
        if i==3: break
        for z in (-.62,.62):
            m.block((0 if i==0 else -.56,bottom+.53,z),(3.2 if i==0 else 2.1,.04,.19),"log")
    start=len(m.faces)
    rng=Random(style)
    if style in ("pans","brine"):
        # Strapped pallets of fired brick. The tarp folds over the high
        # end, stopping short of the two exposed loads at the step.
        sections=[]
        for i in range(10):
            x=-1.71+.252*i
            sections.append([(x+.024*sin(i+j),h+.021*cos(2*i+j)-.13*max(0,1-i),
                              v+.023*cos(3*i+j)) for j,(h,v) in enumerate(
                              ((1.38,-1.134),(2.04,-1.031),(2.18,-.984),(2.185,-.731),
                               (2.17,.597),(2.18,.946),(2.01,1.046),(1.594,1.089)))])
        canvas(m,sections,"fabric" if style=="brine" else "canvas")
        for x in (-1.23,-.04,1.09):
            h=1.084 if x>1 else 2.215
            m.tube([(x,.02,-1.169),(x,h-.09,-1.12),(x,h,-.951),
                    (x,h,.979),(x,h-.094,1.107),(x,.02,1.158)],.029,"trim",4)
        if near:
            for z in (-1.168,1.168):
                m.block((0,.043,z),(3.38,.067,.079),"wood")
    else:
        for x,y,z,length in loads:
            for side in (-1,1):
                m.block((x+side*.33,y,z),(.049,.536,length+.013),"trim")
        if style=="salt":
            # Cut bars lie on the step, one across the others.
            for i in range(3):
                m.block((1.1+.05*sin(3*i),1.13,.31*i-.36),(.94,.145,.27),tile,.02 if near else 0,rot=rotation(y=5*cos(2*i)))
            m.block((1.17,1.274,-.09),(.92,.14,.26),tile,.02 if near else 0,rot=rotation(y=31))
        else:
            _crown(m,rng,1.163,1.06,-.073,1.24,tile,near,True)
    _spill(m,rng,1.56,-1.06,(tile,"crete",tile),near)
    m.canopy=range(start,len(m.faces))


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


def arcade_damage(m,p):
    # A hit between the side windows, with smoke carried up the pier.
    # Only the facing has come away. The surveyed wall remains solid.
    rng=Random(sum(map(ord,p.name)))
    middle=-p.z*sum(p.bays)/2 if len(p.bays)==2 else .57
    width=min(abs(middle-s*bay*p.z)-.52 for s in (-1,1) for bay in p.bays)
    assert width>.4
    for k,(tile,h,r) in enumerate((("bag",1.58,.95),("trim",1.49,.78),
                                  ("cream",1.29,.71),("brick",1.27,.64),("night",1.24,.29))):
        x=p.x+.005+.003*k
        n=len(m.verts)
        m.verts.append((x,h,middle))
        for j in range(24):
            angle=j*pi/12
            reach=r*rng.uniform(.57,1)
            lift=cos(angle)*reach
            y=h+lift+.17*max(0,lift)
            z=middle+sin(angle)*width*reach
            m.verts.append((x,y,z))
        uv=[(.5+(z-middle)/6.4,.5+(1.45-y)/3.25) for _,y,z in m.verts[n:]]
        for j in range(24):
            face=(n,n+1+j,n+1+(j+1)%24)
            m.face(face,tile,[uv[i-n] for i in face])
    # Heavy pieces collect against the plinth. The small chips spread farther.
    for i in range(32):
        reach=rng.random()
        size=(1-.74*reach)*rng.uniform(.087,.27)
        x=p.x+.14+.51*reach
        z=middle+rng.uniform(-1,1)*(.73+.59*reach)
        m.hull([(0,size,.71*size,.016,0,0),(.52*size,.67*size,.48*size,.013,.08*size,0)],
               rng.choice(("plaster","brick","brick","crete","trim")),
               rot=rotation(rng.uniform(-19,19),i*137,7),origin=(x,-.008,z))


def arcade_front(m,p,style):
    # Each merchant ties the shade to the same lintel and pier brackets.
    # Leave different bays rolled up, especially beside the damaged pier.
    if style==1:
        arcade_damage(m,p)
    colours=(("red","straw","red"),(None,None,"fabric"),("straw","fabric",None))
    for i,tile in enumerate(colours[style],-1):
        x=i*p.front
        if tile:
            shade(m,x,3.078,-p.z-.33,p.front-.022,1.06,tile,.41,.054*sin(i*1.35+style*2.7))
        else:
            m.pipe((x-1.06,3.04,-p.z-.39),(x+1.06,3.04,-p.z-.39),.104,"bag",n=9)
            for dx in (-.79,.79):
                m.pipe((x+dx-.022,3.04,-p.z-.39),(x+dx+.022,3.04,-p.z-.39),.116,"log",n=9)


def sockets(m, xs, y, face, reach):
    """A canopy goes with its wall unless both braces have sound masonry to bolt into."""
    inside = face-.13 if reach>0 else face+.13
    for x in xs:
        if not any(min(a[0],b[0])<=x-.05 and max(a[0],b[0])>=x+.05 and
                   min(a[1],b[1])<=y<=max(a[1],b[1]) and
                   min(a[2],b[2])<=inside<=max(a[2],b[2]) for a,b in m.bearings):
            return False
    for x in xs:
        m.block((x,y,(inside+face+reach)/2),(.13,.16,.13+abs(reach)),"wood")
    return True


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
        if (i or not hall) and (p.name!="SaltArcade" or damaged):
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
        stays = x-1.12,x+1.12
        if not damaged or sockets(m,stays,2.25,p.z,.064):
            shade(m,x,3.03,p.z,2.39,-1.12,"fabric" if p.sliding else "straw",.28)
            for u in stays:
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
        if p.name=="GrandBazaar":
            arcade_damage(m,p)
        m.block((0,2.77,p.z+.06),(.98,.135,.22),"log")
        for w,h,v,tile in ((.96,1.98,.05,"rug"),(.82,1.8,.069,"straw"),(.68,1.68,.086,"red")):
            m.block((0,1.72,p.z+v),(w,h,.019),tile)


def upper(m,p,damaged):
    if p.name=="Caravanserai":
        # Stack the gallery piers over the street arcade. The rail sits below the sills.
        z=-p.z-.91
        for i in range(-1,1 if damaged else 2):
            x=i*p.front
            m.block((x,3.151,z+.39),(p.front,.174,1.34),"wood",top="decking")
            arch(m,x,4.92,z,p.front-.23,.62,"plaster")
            for h in (3.37,3.91):
                m.block((x,h,z-.04),(p.front,.087,.097),"timber")
            for j in range(-6,7):
                u=x+j*.214
                m.block((u,3.64,z-.04),(.042,.51,.046),"wood")
            for j in (-1,1):
                u=x+j*.86
                m.bar((u,3,z+.68),(u,3.18,z-.17),.123,.133,"log")
        for i in range(-2,1 if damaged else 2):
            x=(i+.5)*p.front
            m.block((x,4.416,z),(.23,2.4,.24),"plaster",.033)
            for y in (3.309,4.853):
                m.block((x,y,z),(.36,.16,.37),"brick",.022)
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
    breach = damaged and p.name=="CustomsHouse"
    beams=max(7,round(p.x/.72))
    for side in (-1,1):
        for i in range(1-beams,beams):
            u=p.x*i/beams
            if damaged and side<0 and (i>(4 if breach else beams-4) or u>p.x-p.headless[0]-.07): continue
            m.block((u,5.6,side*(p.z+.118)),(.14,.166,.584),"log")
        for bay in p.bays:
            for end in (-1,1):
                if damaged and side>0 and end<0 and (breach or .76-bay*p.z<p.headless[1]-p.z): continue
                m.block((side*(p.x+.174),5.466,end*bay*p.z),(.51,.126,1.52),"timber")
    if not damaged:
        # A textile drying on a pole between the two upper shop windows.
        m.pipe((-.84,5.43,-p.z-.15),(.84,5.43,-p.z-.15),.041,"timber")
        for s in (-1,1):
            m.bar((s*.78,5.35,-p.z),(s*.78,5.43,-p.z-.15),.041,.039,"steel")
        canvas(m,[[(.12*i,5.47-.33*j+.019*cos(i),-p.z-.15-.032*sin(i*1.6+j*.4))
                   for i in range(-6,7)] for j in range(7)],"rug" if p.terrace else "fabric")
        for i in range(-16,17):
            m.pipe((i*.044,3.52,-p.z-.15-.032*sin(i*.59+2.4)),
                   (i*.044+.011,3.407+.027*sin(i),-p.z-.15),.008,"bag",n=4)


def roof_well(m,x,y,z,r,h,parapet=.9):
    # All three arcade plans use the same surveyed light wells. Only the
    # narrowing courses above the parapet contribute to cover.
    profile=[(.27,1),(.46,.966),(.63,.82),(.78,.56),(.89,.24),(.91,.065)]
    spans=((.95,.34),(.7,.7),(.34,.95)) if not parapet else ((.9,.46),(.46,.9))
    for (a,b),(c,d) in zip(profile,profile[1:]):
        low=y+parapet if a==profile[0][0] else y+max(a*h,parapet)
        if low>=y+c*h: continue
        radius=r*(b+d)*.5
        for w,l in spans:
            u,v=radius*w,radius*l
            m.partitions.append(((x-u,low,z-v),(x+u,y+c*h,z+v)))
    return profile


def windcatcher(m,x,y,z,r,h):
    # The same narrowing courses as the opposite domes, squared off around
    # a louvred shaft. Use the same cover above the parapet at every height.
    profile=roof_well(m,x,y,z,r,h)
    m.hull([(y,1.8*r,1.8*r,.52*r,x,z)]+[
        (y+t*h,1.8*b*r,1.8*b*r,.52*b*r,x,z) for t,b in profile],"cream",top="lime")
    for side in (-1,1):
        for j in range(-2,3):
            u=j*.226*r
            m.block((x+u,y+.275*h,z+side*.9*r),(.168*r,.366*h,.049),"night")
            m.block((x+side*.9*r,y+.275*h,z+u),(.049,.366*h,.168*r),"night")
        for j in range(4):
            at=y+(.114+.099*j)*h
            m.block((x,at,z+side*.912*r),(1.142*r,.031*h,.063*r),"wood",rot=rotation(side*24))
            m.block((x+side*.912*r,at,z),(.063*r,.031*h,1.142*r),"wood",rot=rotation(z=-side*24))
    for t,b in ((.049,1),(.48,.98),(.53,.935),(.75,.655)):
        m.block((x,y+t*h,z),(1.88*b*r,.042*h,1.88*b*r),"brick" if t<.53 else "lime",.55*b*r)
    m.pipe((x,y+.86*h,z),(x,y+h,z),.082*r,"clay",tip=.067*r,n=8)


def cupola(m,x,y,z,r,h,tile,parapet=.9):
    # Fluted masonry over a ventilated drum, with a finial at the crown.
    segments=48 if r>2 else 24
    m.pipe((x,y,z),(x,y+h*.27,z),r*.96,"brick",n=segments)
    m.lathe((x,y,z),(x,y+h,z),[(.204,r*.956),(.222,r*.992),(.25,r),(.26,r*1.026),
            (.279,r*1.026),(.285,r*.994)],"cream",segments,smooth=False)
    profile=roof_well(m,x,y,z,r,h,parapet)
    m.lathe((x,y,z),(x,y+h,z),[(a,b*r) for a,b in profile],tile,segments)
    for i in range(12):
        u,v=cos(i*pi/6),sin(i*pi/6)
        if r>2:
            m.tube([(x+r*b*u,y+h*a,z+r*b*v) for a,b in profile],.012,"trim",6)
            # Recessed paired shutters between the brick piers of the drum.
            for j in (-1,1):
                a,b=x+r*(.96*u+.049*j*v),z+r*(.96*v-.049*j*u)
                m.block((a,y+.107*h,b),(.032,.15*h,.086*r),"night",rot=rotation(y=-30*i))
                for k in range(4):
                    m.block((a+.026*u,y+(.055+.036*k)*h,b+.026*v),
                            (.055,.029,.08*r),"timber",rot=rotation(y=-30*i))
        else:
            # Glass roof lights bedded in lime, between the spring and the crown.
            a,b=.67*r,.716*h
            length=h*.15
            slope=r*.26/length
            def at(d):
                return (x+(a+d)*u,y+b+d*slope,z+(a+d)*v)
            m.lathe(at(-.026),at(.026),[(0,.111*r),(.77,.12*r),(1,.107*r),(1,.085*r),
                    (.58,.083*r)],"plaster",10,top="glass" if i%3 else "trim")
    m.lathe((x,y+.89*h,z),(x,y+h,z),[(0,.108*r),(.25,.117*r),(.39,.091*r),
            (.46,.043*r),(.62,.061*r),(.85,.03*r),(1,.014*r)],"straw" if r>2 else "cream",16)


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


def arcade_roof(m,p,y,style):
    h=p.height-y
    for i in (-1,0,1):
        x=i*2.15
        if not style or style==2 and i==-1:
            cupola(m,x,y,0,1.024,h,"brick" if style else "cream")
            continue
        roof_well(m,x,y,0,1.024,h)
        if style==1 and i==1:
            # Ribbed cistern, screw cap, supply and overflow. Its shoulder
            # narrows back to the same crown as the old masonry vent.
            m.lathe((x,y,0),(x,p.height,0),[(0,.59),(.06,.68),(.73,.68),(.79,.62),
                    (.88,.35),(.89,.22),(.94,.22),(.95,.254),(1,.254)],"trim",24)
            for level in (.19,.29,.68,.78,.94):
                m.pipe((x,y+level,0),(x,y+level+.033,0),.697,"trim",n=24)
            m.tube([(x,y+h-.14,-.27),(x,y+h-.12,-.64),(x,y+h-.23,-.76),
                    (x,y+.12,-.76),(x+.16,y+.063,-.85),(x+.9,y+.063,-.85)],.032,"zinc")
            continue
        # A stepped monitor over each bay. The taller portion sits directly
        # on the old well, with the service rooms set back from the street.
        m.hull([(0,1.62,1.62,.08,0,0),(.87,1.62,1.62,.08,0,0),
                (1.06,1.21,1.21,.19,0,0),(1.21,.64,.64,.09,0,0)],
               "plaster" if style==1 else "timber",origin=(x,y,0))
        m.block((x,y+1.228,0),(.7,.058,.7),"cream",.07)
        for side in (-1,1):
            if style==1:
                m.block((x,y+.71,side*.816),(1.26,.288,.035),"vent")
                for j in range(4):
                    m.block((x,y+.61+j*.071,side*.842),(1.32,.034,.113),"wood",rot=rotation(side*26))
            else:
                # Dusty skylight panels between the rafters of the hip.
                for turn in (0,90):
                    rot=rotation(side*41,turn)
                    for j in (-1,1):
                        u,v=j*.175,side*.587
                        a,b=(v,-u) if turn else (u,v)
                        m.block((x+a,y+1.078,b),(.312,.044,.52),"glass",rot=rot)
    if style==1:
        # An L-shaped service wing and a lower laundry court. Keep the
        # horizontal return and the line below the surveyed sight margin.
        m.block((-1.07,y+.384,.45),(4.53,.768,2.34),"cream",.045,top="lime")
        m.block((-2.43,y+.38,-1.69),(1.81,.76,1.99),"plaster",.05,top="brick")
        for j in range(3):
            m.block((-2.44,y+.783,-1.42-.4*j),(1.58,.073,.12),"log")
        for x in (-1.35,2.96):
            m.pipe((x,y,-2.14),(x,y+.898,-2.14),.036,"steel")
        def line(t):
            return (-1.35+4.31*t,y+.875-.102*sin(t*pi),-2.14)
        m.tube([line(j/12) for j in range(13)],.012,"bag",4)
        for j,tile in enumerate(("fabric","canvas","rug","straw")):
            width=(.74,.94,.55,1.18)[j]
            seam=[line(.02+j*.225+k*width/(6*4.31)) for k in range(7)]
            canvas(m,[[(a,b-t*(.49+.18*sin(5*j)),c+.077*sin(2*k+j+t)*t+.13*t)
                       for k,(a,b,c) in enumerate(seam)]
                      for t in (0,.23,.7,1)],tile)
    elif style==2:
        for i in range(4):
            x=-2.24+i*1.52
            m.block((x,y+.144,1.87),(1.38,.22,1.19),"timber")
            m.block((x,y+.257,1.87),(1.29,.043,1.09),"straw" if i%2 else "rug")


def roof(m,p,damaged,style=0):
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
        if not damaged and style==1:
            # Split reed roof on the same four poles.
            for x in (1.06,3.13):
                m.block((x,p.height-.096,1.91),(.13,.135,2.1),"log")
            for j in range(17):
                m.block((2.095,p.height-.034,.91+j*.125),(2.32,.066,.102),"wood",
                        rot=rotation(4*sin(j),.8*cos(j)))
        elif not damaged and style==2:
            for z in (1,2.81):
                m.pipe((1.06,p.height-.05,z),(3.13,p.height-.05,z),.053,"log")
            for i in range(3):
                x=1.38+.66*i
                canvas(m,[[(x+dx,p.height-.052-.26*sin(j*pi/8)+.02*sin(6*dx+j),1+1.81*j/8)
                           for dx in (-.276,0,.276)] for j in range(9)],"rug")
        elif not damaged:
            m.block((2.095,p.height-.095,2.81),(2.32,.08,.09),"wood")
            shade(m,2.095,p.height-.05,2.81,2.36,1.81,"fabric",.08)
        for x in (1.44,2.22):
            if style==1:
                m.block((x,p.deck+.34,2.18),(.64,.68,.77),"crate",.02)
            else:
                jar(m,x,p.deck,2.18,.79,"clay" if not style else "bag")
        return
    y=p.top+.24
    m.partitions=[]
    m.block((0,p.top+.12,0),(2*p.x,.24,2*p.z),"plaster",top="lime" if p.name=="GrandBazaar" else "crete")
    for s in (-1,1):
        loss=1.66 if damaged and s<0 else 0
        height=.24 if (style==1 and s<0) or (style==2 and s>0) else .66
        m.block((-loss/2,y+height/2,s*(p.z-.12)),(2*p.x-loss,height,.234),p.wall)
        m.block((-s*(p.x-.12),y+.33,loss/2),(.234,.66,2*p.z-.49-loss),p.wall)
        # Mortared coping stones settle individually on the brick bed.
        for side,length in enumerate((2*p.x-loss,2*p.z-.49-loss)):
            count=round(length/.81)
            for i in range(count):
                t=(i+.5)/count-.5
                at=t*length+(.5 if side else -.5)*loss
                high=y+.703+.011*sin(9*i+s)-.017*(1-4*t*t)
                if not side: high+=height-.66
                pos=(-s*(p.x-.12),high,at) if side else (at,high,s*(p.z-.12))
                m.block(pos,(length/count-.009,.118,.307),"cream",.022+.014*cos(i),
                        rotation(sin(i)*2,90*side,.76*cos(i+s)))
        for t in (-1,1):
            if damaged and s>0 and t<0: continue
            m.block((s*(p.x-.23),y+.472,t*(p.z-.23)),(.53,.947,.53),"plaster",.047,top="cream")
    if damaged:
        rng=Random(sum(map(ord,p.name)))
        if p.name=="GrandBazaar":
            # Broken springing, splintered ribs and tiles from the missing cap.
            m.drum = (2.79,"mosaic")
            for i in range(36):
                if 20<=i<=30: continue
                a=i*pi/18
                h=rng.uniform(.19,.62)
                m.block((m.drum[0]*cos(a),y+h/2,m.drum[0]*sin(a)),(.22,h,.487),"brick",.022,rotation(y=-10*i))
            for i in range(57):
                a,d=rng.random()*2*pi,rng.uniform(.42,3.36)
                m.block((d*cos(a),y+.061,d*sin(a)),(.19,.079,.26),"mosaic",.033,rotation(14,73*i,9))
        if p.name=="SaltExchange":
            for s in (-1,1):
                m.block((s*(p.x-1.89),y+.34,1.86-p.z),(2.42,.68,2.42),"plaster",.14,top="brick")
            # The fallen ribs leave a broken ring below the surviving parapet.
            m.drum = (3.66,"crete")
            for i in range(20):
                if i in (3,4,8,14,15,16): continue
                a=i*pi/10
                h=rng.uniform(.19,.73)
                m.block((m.drum[0]*cos(a),y+h/2,m.drum[0]*sin(a)),(.48,h,1.14),"brick",.06,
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
    elif p.name in ("GrandBazaar","Caravanserai"):
        def lantern(x,z,r,h,tile):
            if p.name=="GrandBazaar":
                cupola(m,x,y,z,r,h,tile)
            else:
                windcatcher(m,x,y,z,r,h)
        lantern(0,0,2.96,p.height-y,"mosaic")
        for s in (-1,1):
            for t in (-1,1):
                lantern(3.81*s,2.66*t,.872,1.44,"cream")
        if p.name=="Caravanserai":
            for s in (-1,1):
                x=s*3.94
                shade(m,x,y+1.23,-1.47,1.6,-2.94,"fabric",.41,.088)
                for u in (-.72,.72):
                    for z,h in ((-1.47,1.23),(1.47,.82)):
                        m.pipe((x+u,y,z),(x+u,y+h,z),.055,"log",n=7)
            return
        for s in (-1,1):
            # Evaporative coolers sit on runners. Each duct turns down into the roof.
            x=4.04*s
            for u in (-.37,.37):
                m.block((x+u,y+.082,0),(.09,.164,1.28),"steel")
            m.rounded((x,y+.573,0),(.96,.82,.99),"zinc",.032)
            m.rounded((x,y+1.013,0),(1.047,.082,1.064),"cream",.024)
            for t in (-1,1):
                m.block((x+t*.479,y+.588,0),(.027,.689,.84),"vent")
                for j in range(9):
                    m.block((x+t*.499,y+.29+j*.075,0),(.06,.029,.794),"zinc",rot=rotation(z=t*28))
            m.rounded((x,y+.59,-.798),(.57,.48,.72),"zinc",.027)
            m.rounded((x,y+.29,-.92),(.57,.58,.47),"zinc",.027)
            for z in (-.71,-1.02):
                m.block((x,y+.59,z),(.606,.516,.031),"steel")
            m.tube([(x,y+.53,.5),(x,y+.49,.7),(x,y+.058,.82),(x-s*.79,y+.04,1.08),
                    (x-s*.91,y+.04,3.32),(x-s*1.45,y+.04,3.73)],.025,"trim")
    else:
        arcade_roof(m,p,y,style)


def detail(m,p):
    for s in (-1,1):
        porch_light(m,s*(p.door+.23),2.19,-p.z-.088)
    if p.upper:
        fittings(m,p,p.floor,p.split,False)
    else:
        fittings(m,p,p.floor,p.top,True)
    # Spalled plaster around old impacts on the pier beside the door.
    # These are surface repairs, separate from the penetrable blast holes.
    rng=Random(sum(map(ord,p.name)))
    def spall(x,y,r,patch=False):
        ring=[(cos(j*pi/7)*rng.uniform(.65,1.22),sin(j*pi/7)*rng.uniform(.63,1.2)) for j in range(14)]
        layers=((1,"lime"),(.86,"crete")) if patch else ((1,"cream"),(.68,"brick"),(.32,"night"))
        for k,(scale,tile) in enumerate(layers):
            depth=-p.z-.004-.002*k
            n=len(m.verts)
            m.verts.append((x,y,depth))
            m.verts.extend((x+u*r*scale,y+v*r*scale,depth) for u,v in ring)
            for j in range(14):
                m.face((n,n+1+(j+1)%14,n+j+1),tile,
                       [(.36+.13*u*r,.42+.28*v*r) for u,v in ((0,0),ring[(j+1)%14],ring[j])])
    sign=rng.choice((-1,1))
    if p.front-p.door-(p.display or 1.04)/2>.94:
        spall(-sign*(p.door+.56),1.08,.385,True)
    for j in range(9 if p.name in ("GrandBazaar","SaltExchange") else 4):
        spall(sign*(p.door+rng.uniform(.31,.75)),rng.uniform(.68,1.32)+.067*j,rng.uniform(.037,.092))


def fittings(m,p,base,top,roof):
    # Separate runs meet on the storey cut and disappear with their own wall.
    for s in (-1,1):
        x=s*(p.x+.119)
        z=p.z-.36
        path=[(x,top,z),(x,max(.36,base),z)]
        if roof:
            path[:1]=[(s*(p.x-.07),top+.31,z),(x,top+.31,z),(x,top+.12,z)]
        if base==p.floor:
            path.append((x+s*.21,.173,z))
        m.tube(path,.056,"zinc",9)
        for h in (base+.51,top-.48):
            m.pipe((x,h-.036,z),(x,h+.036,z),.072,"steel",n=9)
            m.block((s*(p.x+.054),h,z),(.11,.083,.101),"trim")
        # A cable falls in shallow spans between ceramic stand-offs.
        height=top-.29
        for j in (-1,0,1):
            a=j*(p.z-.42)
            m.pipe((s*p.x,height,a),(x+s*.08,height,a),.031,"steel")
            m.pipe((x+s*.08,height-.041,a),(x+s*.08,height+.072,a),.045,"cream")
        m.tube([(x+s*.08,height-.17*abs(sin(i*pi/8)),i*(p.z-.42)/8) for i in range(-8,9)],.018,"trim")
        if base==p.floor:
            m.tube([(x+s*.08,height,0),(x,height-.16,0),(x,1.58,0)],.015,"trim")
            m.rounded((x,1.39,0),(.188,.432,.33),"zinc",.018)
            m.block((x+s*.096,1.46,0),(.014,.108,.174),"trim")
        # Folded timber shutters on the side openings, between the lintel and sill.
        for bay in p.bays:
            for end in (-1,1):
                a=end*(p.z*bay-.718)
                h=(base if base==p.floor else UPPER)+1.45
                m.block((x-s*.063,h,a),(.062,1.22,.303),"timber")
                for j in range(8):
                    m.block((x-s*.024,h-.47+j*.134,a),(.053,.102,.248),"wood",rot=rotation(z=s*13))
                for t in (-1,1):
                    m.block((x-s*.023,h+t*.544,a),(.044,.075,.33),"log")


def flat(room,variant,level):
    """The tenement's desert flats have a low dining setting and a day bed beside the stair."""
    m,y = room.m,room.floor
    side = 1 if variant else -1
    center = 1.52*side
    room.finish((center-.78,-1.08,center+.78,1.75),.02,"mosaic" if variant else "rug")
    if level:
        room.bed((center-.51,-.96,center+.51,1.12),"-z" if variant else "+z","rug" if variant else "fabric")
        room.cabinet((center-.48,1.19,center+.48,1.64),.48,"wood","timber")
        x=-1.35*side
        room.sofa((x-.36,-.89,x+.36,1.13),"-x" if variant else "+x","straw" if variant else "rug")
        room.finish((x-.78,-1.02,x+.78,1.68),.018,"fabric" if variant else "mosaic")
        for i,cloth in enumerate(("cream","fabric","cream")):
            m.block((x+.09*side,y+.56,i*.57-.46),(.25,.27,.36),cloth,.044,rotation(z=12*side))
    else:
        x=1.8*side
        room.table((x-.39,.08,x+.39,1.03),"timber","wood",.365)
        for z in ((1.34,) if variant else (-.25,1.34)):
            room.claim((x-.32,z-.2,x+.32,z+.2),"floor cushion")
            m.block((x,y+.118,z),(.64,.2,.39),"rug" if variant else "fabric",.075)
        m.pipe((x,y+.365,.55),(x,y+.399,.55),.27,"straw",n=11)
        jar(m,x,y+.4,.53,.26,"zinc")
        x=-1.79*side
        room.cabinet((x-.38,.69,x+.38,1.46),.79,"wood","cream")
        room.finish((x-.36,.16,x+.36,.61),.018,"rug")
        for i,cloth in enumerate(("bag","mosaic","rug")):
            m.block((x,y+.866+i*.068,1.06),(.59,.067,.56),cloth,.025)


def trading_floor(m,p,level,room,variant):
    if level:
        room.strongpoint(level,variant,"counter")
    else:
        room.masonry((-1.48,-2.37,-.84,-1.86-variant*.045),"counter")
    side = 1 if variant else -1
    colour = "fabric" if variant else "rug"
    x = (2.781 if level else 2.451)*side
    y = room.floor
    for u in (x,-x):
        room.finish((u-.863,-2.11,u+.863,2.055),.017,colour if x==u else "mosaic")
    if p.name=="Caravanserai":
        if level:
            for u in (x,-x):
                room.bed((u-.565,-.58,u+.565,1.52),"+z" if u==x else "-z",colour if u==x else "straw")
                room.cabinet((u-.54,-1.96,u+.46,-1.15),.66,"wood","plank")
        else:
            # Two stalls with slatted divisions, manger, hay and a tether rail.
            for u in (x-.782,x+.782):
                room.claim((u-.064,-1.97,u+.064,1.944),"stall")
                for v in (-1.91,0,1.88):
                    room.box(u-.063,0,v-.06,u+.063,1.39,v+.06,"log")
                for h in (.19,.51,.83,1.14):
                    room.box(u-.038,h,-1.91,u+.038,h+.144,1.88,"wood")
            room.trough((x-.69,1.32,x+.69,1.86))
            room.bales((-x-.545,-1.88,-x+.545,-.31),3)
            room.barrels((-x-.454,.46,-x+.454,1.71),"wood")
        return
    if p.name=="GrandBazaar":
        # Silk merchant, carpet seller and the dyer's stock.
        room.cabinet((x-.55,-1.77,x+.55,1.69),.75,"timber","wood",False)
        for i in range(6):
            v=-1.47+i*.565
            m.pipe((x-.495,y+.991,v),(x+.495,y+.991,v),.199,
                   ("mosaic",colour,"cream","straw","rug","fabric")[i],n=7,cap="bag")
        room.table((-x-.612,-.561,-x+.612,1.52),"timber","plank")
        for i in range(3):
            v=-.182+i*.67
            room.box(-x-.49,.76,v-.278,-x+.49,.88+i*.097,v+.278,
                     ("rug","straw","fabric")[i] if level else ("cream","fabric","rug")[i])
        return
    # Scales and cargo at the customs desk, lined ledgers at the exchange.
    customs = p.name=="CustomsHouse"
    room.claim((x-.558,-2.86,x+.558,1.58),"inspection desk")
    m.block((x,y+.419,-.64),(1.116,.838,4.44),"timber",top="wood")
    for i in range(4):
        v=i*1.15-2.36
        room.finish((x-.43,v-.32,x+.36,v+.212),.845,"bag" if customs else "cream")
        room.finish((x-.43,v-.207,x+.36,v-.15),.848,colour)
    u=x-.853*side
    room.claim((u-.204,.103,u+.204,.547),"clerk's stool")
    room.box(u-.204,0,.103,u+.204,.44,.547,"log")
    room.claim((-x-.54,-1.97,-x+.54,1.59),"ledger table" if level else "weighing scales")
    m.block((-x,y+.382,-.19),(1.08,.764,3.56),"wood",top="plank")
    if level:
        for i in range(6):
            z=i*.56-1.82
            room.box(-x-.41,.764,z,-x+.42,.82+.068*(i%3),z+.445,"cream" if i%2 else colour)
    else:
        room.box(-x-.049,.764,-.17,-x+.049,1.84,-.072,"steel")
        room.box(-x-.048,1.74,-1.31,-x+.048,1.837,1.07,"wood")
        for v in (-1.23,.99):
            room.box(-x-.014,1.10,v-.014,-x+.014,1.78,v+.014,"steel")
            m.pipe((-x,y+1.04,v),(-x,y+1.137,v),.309,"zinc",tip=.352,n=7)
    if customs:
        # A striped lifting arm crosses the inspection lane, well back from the entrance.
        u = side*2.74
        room.claim((u-.707,-3.802,u+.707,-3.619),"customs barrier")
        room.box(u-.704,0,-3.801,u-.54,1.02,-3.62,"timber")
        room.box(u-.58,.864,-3.758,u+.701,1.008,-3.666,"cream")
        for i in range(3):
            v = u-.477+i*.416
            room.box(v,.857,-3.766,v+.194,1.015,-3.658,"clay")
    # Keep the outer face free for a kneeling man. The higher tier occupies only part of it.
    offset = 5.52 if customs else 6.27
    for s,v,w,d in ((side,-3.59 if variant else -1.85,1.38,1.32 if variant else 1.66),
                    (-side,(-.67 if variant else -.32) if level else (.18 if variant else .66),1.26,1.92)):
        cargo(room,s*offset,v,w,d,customs,s==side if level else s!=side)


def cargo(r,x,z,w,d,customs,high):
    m,y=r.m,r.floor
    a,b,c,e=x-w/2,z-d/2,x+w/2,z+d/2
    r.cover_block((a,b,c,e),.98,"bonded freight")
    m.block((x,y+.071,z),(w,.142,d),"log")
    if customs:
        m.block((x,y+.561,z),(w,.838,d),"crate",top="wood")
        for u in (x-w*.31,x+w*.31):
            m.block((u,y+.566,z),(.074,.864,d+.012),"steel")
        r.finish((x-.26,z-.24,x+.224,z+.16),.991,"cream")
        r.finish((x-.233,z-.169,x-.117,z-.063),.995,"clay")
    else:
        for i in range(2):
            m.block((x,y+.29+i*.291,z),(w-.017,.292,d-.017),"bag" if i else "straw")
        for i in (-1,0,1):
            m.bulb((x,y+.843,z+i*d/3),(w*.537,.166,d*.211),"bag" if i else "cream",5,3)
    if not high:
        return
    # This smaller claim rides on the covered rectangle and only blocks sight.
    r.pieces.append(((a+.084,b+.095,c-.084,z+.077),len(m.verts)))
    if customs:
        m.block((x,y+1.287,z-d*.234),(w-.168,.614,d*.48),"crate",top="plank")
        m.block((x,y+1.291,z-d*.234),(.081,.627,d*.487),"steel")
    else:
        for s in (-1,1):
            m.bulb((x+s*(w-.17)/4,y+1.093,z-d*.205),(w*.279,.169,d*.251),"cream",5,3)


def furnish(m,p,level,room=None,variant=0):
    y=UPPER if level else p.floor
    if p.name=="SaltArcade":
        x = 1.38 if variant else -1.38
        room.cabinet((x-.462,-1.32,x+.462,1.33),.76,"wood","plank",False)
        for i in range(4):
            v=-.957+i*.628
            m.pipe((x-.44,y+.982,v),(x+.44,y+.982,v),.18,"rug" if i%2 else "fabric",n=8,cap="straw")
        room.cabinet((-x-.376,-1.19,-x+.376,1.21),.77,"timber","wood")
        for i in (-1,0,1):
            v=.749*i
            m.pipe((-x,y+.81,v),(-x,y+1.068,v),.245,"clay",tip=.299,cap="straw" if i%2 else "cream",n=8)
        room.finish((x-.675,-1.467,x+.675,1.46),.018,"mosaic" if variant else "rug")
        return
    if room and p.name!="MerchantHouse":
        return trading_floor(m,p,level,room,variant)
    if room:
        if level:
            room.masonry((.89,-1.77+.11*variant,1.81,-1.24+.11*variant),"washstand")
            if variant:
                room.bed((-2.03,-1.42,-.88,.74),"-z","fabric")
                room.cabinet((-1.97,.86,-.9,1.38),.83,"plank","cream")
                room.finish((-2.51,-1.6,-.85,1.79),.017,"mosaic")
                room.sofa((.9,-.92,1.59,1.42),"+x","rug")
                room.finish((.85,-.98,2.5,1.7),.017,"straw")
                room.table((1.72,-.19,2.25,.59),"timber","wood",.385)
                jar(m,1.96,y+.385,.19,.3,"cream")
                return
            room.finish((-2.52,-1.81,-.85,1.91),.016,"rug")
            room.sofa((-1.52,-1.44,-.84,1.39),"-x","fabric")
            for i,cloth in enumerate(("straw","rug","cream","rug","straw")):
                m.block((-1.11,y+.604,-1.04+i*.51),(.21,.35,.4),cloth,.06,rotation(z=12))
            room.table((-2.18,-.61,-1.65,.55),"log","wood",.37)
            m.pipe((-1.92,y+.37,-.06),(-1.92,y+.399,-.06),.218,"straw",n=10)
            jar(m,-1.92,y+.4,-.09,.24,"zinc")
            room.bed((.89,-.84,1.91,1.29),"+z","rug")
            room.finish((1.94,-1.41,2.58,1.56),.016,"mosaic")
        else:
            room.masonry((1.37,-1.26+.11*variant,2.24,-.66+.11*variant),"counter")
            if variant:
                room.table((-2.19,-1.36,-1.18,.28),"log","wood")
                room.finish((-2.22,-1.46,-.84,1.49),.02,"rug")
                for i,tile in enumerate(("straw","fabric","rug","mosaic","cream")):
                    z=-1.18+i*.32
                    m.pipe((-2.17,y+.902,z),(-1.23,y+.902,z),.14,tile,n=8,cap="bag")
                room.cabinet((-2.11,.72,-.89,1.34),1.04,"wood","timber")
                room.claim((1.39,.07,2.17,1.45),"bolts")
                for i,tile in enumerate(("fabric","rug","straw","mosaic"),1):
                    z=i*.33-.081
                    m.pipe((1.63,y,z),(1.67,y+1.41-.14*(i%3),z),.156,tile,n=8,cap="cream")
                room.finish((1.31,-.42,2.42,1.64),.018,"mosaic")
                return
            room.finish((1.4,-1.22,2.18,-.8),.935,"mosaic")
            room.finish((1.29,-.54,2.46,1.83),.016,"rug")
            room.finish((-.64,-2.24,.75,-.71),.018,"rug")
            room.finish((-2.34,-1.8,-1.41,.53),.018,"mosaic")
            # Upright bolts and folded stock on the chest.
            room.claim((-1.37,-1.5,-.83,.29),"rug rolls")
            for i,tile in enumerate(("rug","mosaic","straw","fabric","red","rug")):
                z=-1.345+i*.287
                height=(1.22,1.48,1.35,1.02,1.27,1.54)[i]
                m.pipe((-1.09,y,z),(-1.05,y+height,z+.018),.142,tile,n=8,cap="cream")
                m.pipe((-1.064,y+height*.61,z),(-1.062,y+height*.61+.043,z),.145,"bag",n=8)
            room.cabinet((-2.05,.63,-.86,1.23),.64,"timber","wood")
            for i,tile in enumerate(("rug","fabric","straw","rug")):
                m.block((-1.44+i*.018,y+.718+i*.076,.89),(.89,.075,.462),tile,.034)
            room.table((1.45,.27,2.19,1.37),"wood","timber")
            for i,tile in enumerate(("mosaic","rug","cream")):
                z=.48+i*.33
                m.pipe((1.47,y+.89,z),(2.16,y+.89,z),.128,tile,n=8,cap="bag")
        return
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


def street_lamp(m):
    # Unpowered sodium light with a maintenance hatch and a swept outreach arm.
    m.lathe((0,-.32,0),(0,6.54,0),[(0,.207),(.062,.21),(.075,.144),(.184,.132),
            (.195,.084),(1,.054)],"alloy",8)
    m.block((0,.63,-.123),(.148,.415,.04),"steel",.017)
    for y in (1.13,1.34):
        m.pipe((0,y,0),(0,y+.105,0),.09,"cream",n=8)
    m.tube([(0,6.53,0),(0,6.82,-.05),(0,7.035,-.23),(0,7.16,-.52),
            (0,7.37,-2.16)],.054,"steel",7)
    m.hull([(7.23,.26,.61,.09,0,-2.16),(7.35,.392,.89,.113,0,-2.12)],
           "lamp")
    m.hull([(7.34,.425,.965,.133,0,-2.12),(7.48,.377,.835,.102,0,-2.14),
            (7.51,.241,.565,.078,0,-2.16)],"zinc")


def bus_shelter(m):
    # Open bays between the timetable and two uprights. Keep the bench below the sight line.
    for x in (-1.87,0,1.87):
        m.block((x,1.11,.596),(.089,2.77,.111),"alloy")
        m.bar((x,1.94,.596),(x,2.45,-.29),.061,.063,"steel")
        m.block((x,2.48,-.043),(.073,.123,1.852),"alloy")
    m.block((0,2.572,-.04),(4.27,.086,1.92),"zinc")
    for z in (-.98,.9):
        m.block((0,2.53,z),(4.32,.206,.095),"trim")
        m.block((0,2.503,z-.042), (4.264,.041,.018),"cream")
    for i in range(-9,10):
        m.block((.219*i,2.625,-.038),(.04,.038,1.768),"steel")
    for x in (-1.52,1.52):
        m.block((x,.185,.132),(.171,.561,.48),"crete",.019)
    for z in (-.07,.091,.252):
        m.block((0,.479,z),(3.477,.072,.149),"wood")
    for y in (.735,.898):
        m.block((0,y,.509),(3.84,.142,.077),"timber")
    m.block((-1.87,1.327,-.006),(.123,2.12,1.195),"alloy")
    for sign in (-1,1):
        x=-1.87+sign*.068
        m.block((x,1.41,0),(.025,1.66,1.042),"cream")
        m.block((x+sign*.016,2.064,0),(.016,.253,1.005),"red")
        for i in range(6):
            m.block((x+sign*.016,1.8-i*.158,0),(.016,.058,.696+.09*(i%3)),"steel")
    m.block((1.322,2.297,-.959),(.817,.336,.095),"cream")
    for i in range(3):
        m.block((1.32+(i-1)*.172,2.3,-1.013),(.11,.188,.021),"trim" if i else "red")


def parked_car(m,van,paint,near=True,*,taxi=False,bus=False):
    # Retired civilian vehicles. The sill, window pillars and axles are separate
    # solids, leaving clear paths between wheels and through missing side glass.
    if taxi:
        # Use an unstitched section of the ochre cloth for sun-faded orange enamel.
        m.atlas=BAZAAR
    w,axle,r=(.956,1.448,.347) if van else (.874,1.266,.309)
    end=axle+.81
    m.block((0,.402,0),(2*w-.45,.272,2*end-.27),"trim",.08)
    m.hull([(.563,2*w-.078,2*end-.086,.14,0,0),(.716,2*w,2*end,.112,0,0),
            (.919,2*w-.061,2*end-.114,.146,0,0)],paint)
    for s in (-1,1):
        z=s*(end-.21)
        m.block((0,.455,z),(2*w-.09,.235,.384),paint,.061)
        m.block((0,.427,s*end),(2*w+.035,.174,.179),"alloy",.055,top="steel")
        m.block((0,.56,s*(end+.011)),(.467,.119,.022),"cream")
        for a in (-1,1):
            m.pipe((a*(w-.244),r-.021,s*axle),(a*(w+.022),r-.021,s*axle),r,"night",n=12)
            m.pipe((a*(w+.02),r-.021,s*axle),(a*(w+.039),r-.021,s*axle),
                   r*.595,"steel",cap="zinc",n=10)
            m.pipe((a*(w+.035),r-.021,s*axle),(a*(w+.049),r-.021,s*axle),.073,"alloy",n=8)
            m.block((a*(w-.324),.742,s*(end-.007)),(.371,.161,.057),"red" if s>0 else "lamp",.023)
        m.block((s*(w-.109),.437,0),(.179,.317,2*axle-.73),paint,.017)
        m.block((s*w,.631,0),(.041,.062,2*end-.292),"trim")
        m.block((s*(w-.037),.323,0),(.065,.067,2*axle-.75),"alloy")
        m.block((s*(w-.026),.907,.185),(.046,.036,2.528),"trim")
        for z in ((-.996,.151) if van else (-.864,.161,.918)):
            m.block((s*(w-.017),.735,z),(.047,.326,.022),"trim")
        for z in ((-.654,1.38) if van else (.124,1.02)):
            m.block((s*(w-.01),.835,z),(.047,.04,.176),"alloy")
        m.bar((s*(w-.04),.91,-1.015),(s*(w+.112),1.061,-1.045),.039,.042,"trim")
        m.block((s*(w+.14),1.078,-1.044),(.161,.105,.087),"trim",.016)
    m.block((0,.742,-end),(.84,.186,.036),"vent")
    for y in (.69,.75,.81): m.block((0,y,-end-.025),(.79,.017,.024),"steel")
    height=1.914 if van else 1.394
    bonnet=-1.448 if van else -1.123
    front,back=(-.943,end-.138) if van else (-.543,1.061)
    m.block((0,.922,.033),(w*1.77,.029,2.05),"night")
    m.hull([(.9,2*w-.185,.036,0,0,bonnet),(height-.025,2*w-.311,.036,0,0,front)],"glass")
    for s in (-1,1):
        x=s*w*.42
        m.bar((x-.244,.955,bonnet+.004),(x+.213,1.003,bonnet+.052),.024,.032,"night")
        m.block((s*.378,1.033,-.19),(.497,.281,.216),"fabric",.033)
        for base,top in [(bonnet,front),(.148,.135),
                         ((end-.124 if van else 1.466),back)]:
            m.bar((s*(w-.114),.899,base),(s*(w-.18),height,top),.088,.097,paint)
    if van:
        m.block((0,1.389,(back+.143)*.5),(2*w-.222,.974,back-.08),paint,.081)
        for s in (-1,1):
            if bus:
                # Sliding windows in rubber seals, with a high opening light.
                for z in (.63,1.496):
                    x=s*(w-.109)
                    m.block((x,1.437,z),(.03,.633,.833),"night",.014)
                    m.block((x+s*.016,1.437,z),(.014,.571,.766),"glass")
                    m.block((x+s*.025,1.558,z),(.014,.03,.771),"alloy")
                    if near: m.block((x+s*.025,1.653,z),(.014,.16,.026),"steel")
                m.block((s*(w-.101),1.01,1.062),(.018,.085,1.774),"fabric")
            else:
                m.block((s*(w-.106),1.495,1.07),(.032,.502,1.566),"zinc")
            m.block((s*.416,1.526,back+.049),(.712,.433,.048),"glass")
        m.block((0,1.39,back+.059),(.035,.973,.029),"trim")
    else:
        m.hull([(.907,1.53,.036,0,0,1.466),(height-.03,1.379,.036,0,0,back)],"glass")
        m.block((0,.935,1.669),(1.528,.054,.609),paint,.061)
        m.block((0,1.108,.96),(1.281,.343,.215),"fabric",.051)
    roof="lamp" if taxi or bus else "zinc" if van else paint
    m.hull([(height-.039,2*w-.21,back-front+.222,.126,0,(front+back)*.5),
            (height+.059,2*w-.337,back-front+.084,.136,0,(front+back)*.5)],paint,top=roof)
    if van:
        for x in (-.571,-.277,0,.277,.571):
            m.block((x,height+.069,.626),(.04,.036,2.626),"steel")
    if bus:
        for z in (.342,1.78):
            for x in (-.694,.694): m.block((x,2.02,z),(.054,.12,.073),"alloy")
            m.block((0,2.083,z),(1.523,.048,.058),"steel")
        for x in (-.655,.655): m.block((x,2.127,1.06),(.04,.062,1.68),"steel")
    if taxi:
        for s in (-1,1):
            # White door panels between orange wings, with their rubbing strips left proud.
            for z,d in ((-.349,.973),(.54,.719)):
                m.hull([(.574,.018,d,0,s*(w-.036),z),(.71,.018,d,0,s*(w+.001),z),
                        (.898,.018,d,0,s*(w-.027),z)],"lamp")
        m.block((0,1.463,-.13),(.521,.032,.163),"trim")
        m.hull([(1.477,.486,.145,.026,0,-.13),(1.593,.354,.087,.022,0,-.13)],"lamp")
        x,y,_,_=m.atlas.region(paint)
        for i,(u,v) in enumerate(m.uvs):
            a,b=u*m.atlas.columns-x,(1-v)*m.atlas.rows-y
            if 0<a<1 and 0<b<1:
                m.uvs[i]=((x+.13+.41*a)/m.atlas.columns,1-(y+.51+.34*b)/m.atlas.rows)
    if not near: return
    start=len(m.faces)
    # A folded delivery blanket and tools visible through the missing side panes.
    m.block((0,1.016,-.796),(1.32,.158,.293),"trim",.04)
    m.tube([(-.41+.178*cos(i*pi/6),1.13+.135*sin(i*pi/6),-.532-.082*sin(i*pi/6))
            for i in range(13)],.019,"night",n=5)
    for s in (-1,1):
        m.block((s*.378,1.209,-.13),(.269,.143,.149),"fabric",.044)
    for i in range(3):
        m.block((.125,1.006+.052*i,.512),(.82,.051,.403),"bag" if i==1 else "rug",.044)
    m.canopy=range(start,len(m.faces))


def power_pole(m,transformer,near):
    # Iraqi MoE D-22, 11 m galvanised sections with the lower two metres buried.
    for y,h,d in ((-.3,3,.1652),(3,6,.1397),(6,9,.1143)):
        m.pipe((0,y,0),(0,h,0),d/2,"steel",n=12 if near else 6)
        if near:
            m.pipe((0,h-.054,0),(0,h,0),d/2+.006,"alloy",n=12)
    m.pipe((0,-.16,0),(0,.13,0),.19,"crete",.16,n=8)
    for y in (7.98,8.78):
        m.block((0,y-.18,0),(1.84,.066,.078),"alloy")
        for s in (-1,1):
            x = s*.8
            m.bar((0,y-.56,.053),(s*.62,y-.18,.053),.032,.03,"steel")
            m.pipe((x,y-.17,0),(x,y,0),.016,"alloy",n=5)
            if near:
                # Porcelain skirts below the groove at the wire seat.
                m.lathe((x,y-.115,0),(x,y+.02,0),[(0,.059),(.18,.052),(.26,.033),
                    (.39,.054),(.56,.04),(.72,.038),(.85,.023),(.94,.034),(1,.026)],
                    "log",10,top="trim")
                m.block((0,y-.18,s*.064),(.21,.126,.018),"steel")
                for a in (-.081,.081):
                    m.pipe((a,y-.18,s*.071),(a,y-.18,s*.093),.017,"rust",n=6)
            else:
                m.pipe((x,y-.115,0),(x,y+.02,0),.056,"log",.034,n=6)
    if not transformer:
        m.block((0,1.78,-.164),(.324,.484,.192),"zinc",.018)
        m.block((0,1.78,-.268),(.291,.444,.028),"steel")
        m.block((0,1.856,-.285),(.163,.128,.01),"glass")
        if near:
            m.block((0,2.026,-.189),(.364,.022,.257),"alloy")
            m.block((0,1.867,-.292),(.107,.038,.009),"cream")
            m.block((.119,1.693,-.292),(.024,.073,.022),"trim")
            for s in (-1,1):
                m.tube([(s*.08,1.57,-.198),(s*.12,1.32,-.145),(s*.087,1.28,0),
                        (s*.075,3.04,.02),(s*.066,6,.02),(s*.053,7.46,0),
                        (s*.62,7.78,.042),(s*.8,7.98,0)],.013,"night",5)
        return
    # Paired angle irons carry the tank. Leave daylight under the platform.
    for s in (-1,1):
        m.block((s*.24,4.76,-.47),(.078,.104,1.16),"alloy")
        m.bar((s*.06,3.88,0),(s*.24,4.75,-.88),.067,.062,"steel")
        m.block((0,4.76,s*.077),(.61,.14,.05),"steel")
    m.block((0,5.22,-.55),(1.087,.84,.537),"steel",.066)
    for y in (4.85,5.65):
        m.block((0,y,-.55),(1.31,.057,.755),"alloy",.048)
    for i in (-1,0,1):
        x=i*.34
        m.pipe((x,5.66,-.55),(x,6.055,-.55),.048,"log",.028,n=7)
        if near:
            for j in range(4):
                y=5.735+j*.076
                m.pipe((x,y,-.55),(x,y+.034,-.55),.067,"log",.043,n=8)
        a = .8 if i==1 else -.8
        start = Vector((x,6.055,-.55))
        end = Vector((a,7.98 if i else 8.78,0))
        steps = 12 if near else 4
        lead = []
        for j in range(steps+1):
            t = j/steps
            lead.append(start.lerp(end,t*t*(3-2*t))+Vector((.08*i,.34*(1-2*t),-.082))*sin(pi*t))
        m.tube(lead,.015,"night",5 if near else 3)
    for s in (-1,1):
        for j in range(17 if near else 1):
            m.block(((j-8)*.061 if near else 0,5.24,-.55+s*.316),
                    (.018 if near else .99,.644,.119),"steel" if near else "roof")
    if near:
        m.block((.229,5.21,-.93),(.194,.115,.012),"alloy")
        m.tube([(.29,4.87,-.79),(.41,4.64,-.83),(.354,4.52,-.67),
                (.11,4.49,-.05),(.072,3.95,.01),(.079,.07,.025)],.025,"trim",6)


def generator(m,near):
    # 75–120 kW acoustic enclosure, 2800 x 1200 x 1700 mm. Tank between skid rails.
    for z in (-.48,.48):
        m.block((0,.072,z),(2.8,.15,.13),"alloy",.014)
    m.block((0,.215,0),(2.73,.254,1.14),"trim",.032)
    m.block((0,.342,0),(2.8,.067,1.2),"steel")
    m.block((0,.998,0),(2.742,1.27,1.104),"alloy",.024)
    m.block((0,1.65,0),(2.8,.1,1.2),"cream",.025)
    for s in (-1,1):
        z = s*.57
        for x,w in ((-1.081,.56),(-.357,.847),(.421,.673),(1.07,.58)):
            m.block((x,.989,z),(w,1.212,.045),"cream",.011)
            if abs(x)>1:
                m.block((x,1.046,s*.598),(.446,.906,.022),"vent")
                if near:
                    for j in range(15):
                        m.block((x,.643+j*.058,s*.612),(.449,.024,.053),"steel",rot=rotation(s*27))
            else:
                m.block((x-.185,.94,s*.598),(.063,.164,.02),"trim",.008)
                if near:
                    m.block((x-.185,.955,s*.61),(.018,.113,.019),"steel")
                    for y in (.499,1.449):
                        m.pipe((x+w/2,y,z),(x+w/2,y+.087,z),.021,"alloy",n=6)
        m.block((s*1.375,.989,0),(.04,1.22,1.132),"cream")
        m.block((s*1.397,1.03,0),(.012,.923,.916),"vent")
        if near:
            for j in range(15):
                m.block((s*1.408,.619+j*.058,0),(.049,.028,.923),"steel",rot=rotation(0,0,-s*29))
            for x in (-1.19,-.764,.29,1.19):
                m.pipe((x,.224,s*.567),(x,.224,s*.593),.024,"steel",n=6)
    m.pipe((-.941,.223,-.562),(-.941,.223,-.638),.076,"steel",cap="rust",n=9)
    m.block((.401,1.269,-.616),(.432,.281,.074),"trim",.011)
    m.block((.351,1.292,-.659),(.238,.119,.02),"glass")
    m.pipe((.553,1.228,-.648),(.553,1.228,-.693),.033,"red",n=8)
    m.block((.568,.621,-.626),(.286,.333,.111),"steel")
    m.pipe((-.862,1.68,.16),(-.862,1.796,.16),.094,"alloy",n=8)
    m.tube([(-.862,1.75,.16),(-.862,1.923,.16),(-.902,1.982,.16),(-1.009,2.011,.16)],.059,"rust",9)
    if not near: return
    m.pipe((-1.008,2.011,.16),(-1.012,2.012,.16),.048,"night",n=9)
    for x in (-.713,.052,.81):
        m.block((x,1.707,0),(.027,.019,1.163),"zinc")
    for x in (.288,.339,.39):
        m.block((x,1.188,-.661),(.026,.021,.017),"bag")
    for j in range(3):
        x=.483+.084*j
        m.pipe((x,.63,-.683),(x,.63,-.726),.036,"trim",n=8)
        cable = [(x,.63,-.72),(x,.601,-.78),(x,.484,-.81),(x-.027,.158,-.826),
                 (x-.049,.063,-.83),(x-.12,.017,-.855)]
        for i in range(16):
            t = i/15
            cable.append((x-.21-.826*t,.015,-.86+.027*j-.079*sin(pi*t*1.8+j*.46)))
        m.tube(cable,.013,"night",5)


def road_block(m,tall,near):
    # T-wall and New Jersey mould sections, from the bearing face to the crown.
    width = 1.52 if tall else 3
    section = ((-.04,1.63),(.208,1.63),(.254,1.54),(.254,.48),(.417,.294),
               (3.625,.204),(3.66,.134)) if tall else (
               (-.04,.61),(.076,.61),(.254,.33),(.79,.158),(.81,.118))
    rnd = Random("precast"+str(tall))
    rings = []
    for y,depth in section:
        if near and rings and y-rings[-1][0].y>.31:
            bottom = rings[-1]
            for t in (.13,.17,.21,.72,.76,.79):
                h = bottom[0].y*(1-t)+y*t
                d = abs(bottom[0].z)*2*(1-t)+depth*t
                ring = [Vector((x,h,z)) for x,z in octagon(width,d,.021)]
                if t in (.17,.76):
                    i = 0 if t<.5 else 4
                    ring[i].x *= .915
                    ring[i-1].z *= .44
                rings.append(ring)
        rings.append([Vector((x,y,z)) for x,z in octagon(width,depth,.021)])
    # Project metres of concrete across the slope, including the chipped courses.
    m.atlas = BAZAAR
    m.sweep(rings,"crete")
    if not near: return
    # Oxide leaching from the tie recesses follows the sloping face.
    (lo,d0),(hi,d1) = section[-3:-1]
    def face(y):
        return .5*(d0+(d1-d0)*(y-lo)/(hi-lo))
    for s in (-1,1):
        for x in (-width*.31,width*.31):
            for y in ((.89,2.97) if tall else (.632,)):
                z = face(y)
                m.pipe((x,y,s*(z-.005)),(x,y,s*(z+.005)),.024,"bag",cap="alloy",n=8)
                for j in range(4):
                    a = x+rnd.uniform(-.024,.024)
                    end = y-rnd.uniform(.048,.32)
                    start = len(m.verts)
                    for u,v in ((a-.007,y),(a+.007,y),(a+.002,end)):
                        m.verts.append(Vector((u,v,s*(face(v)+.001))))
                    m.face(tuple(range(start,start+3))[::-s],"bag" if j else "rust")
    if tall:
        for x in (-.45,.45):
            m.tube([(x+.051*cos(j*pi/8),3.636+.085*sin(j*pi/8),0) for j in range(9)],.011,"rust",5)


def refuse_sack(m,x,z,r,h,tile,near,rnd):
    # A 600 mm lay-flat sack has a 1.2 m perimeter before it gathers at the neck.
    n = 24 if near else 7
    tilt = rnd.uniform(-.34,.34)
    rings = []
    for t,radius in ((-.04,.67),(.14,1.07),(.49,.94),(.74,.72),(.9,.16),(.97,.09),(1.09,.27)):
        row = []
        for i in range(n):
            a = i*2*pi/n+.31*t
            size = r*radius*(1+.13*cos(a*4+t)+.11*sin(8*a))*rnd.uniform(.87,1.11)
            row.append(Vector((x+size*cos(a)+tilt*r*t,h*(t+rnd.uniform(-.04,.04)),z+.83*size*sin(a))))
        rings.append(row)
    start = len(m.faces)
    m.sweep(rings,tile,wrap=True)
    if near:
        m.smooth.extend(range(start+1,len(m.faces)-1))
        m.bulb((x+tilt*r*.93,h*.935,z),(.042,.026,.033),tile,7,4,rough=lambda:rnd.uniform(.7,1.15))


def heap(m,k,rubble,near):
    if near and not rubble:
        m.survey_cover(trim="bag",cream="bag",night="bag",fabric="bag",bark="bag",plaster="crete")
    rnd = Random(("brick" if rubble else "waste")+str(k))
    u = rnd.uniform
    w,d = ((.59,.31),(1.11,.45))[k] if rubble else ((.33,.24),(.69,.37),(.91,.44))[k]
    if not rubble:
        for x,z,r,h,tile in ((-.045,.052,.152,.26,"trim"),(-.337,.076,.188,.37,"cream"),
                             (.345,.124,.17,.293,"night"),(-.599,-.124,.141,.184,"fabric"))[:(1,2,4)[k]]:
            refuse_sack(m,x,z,r,h,tile,near,Random(str(x)+str(k)))
        # A sprung cardboard lid, one of its flaps still tucked in.
        turn = rotation(0,(27,-18,39)[k],0)
        origin = Vector(((.185,.27,.095)[k],0,(-.126,-.126,-.237)[k]))
        def panel(p,size,tile="bag",angle=0):
            m.block(origin+turn@Vector(p),size,tile,rot=turn@rotation(angle))
        panel((0,.009,0),(.3,.012,.2),"bark")
        for s in (-1,1):
            panel((.147*s,.078,0),(.007,.15,.20))
            panel((0,.078,.097*s),(.3,.15,.007))
            angle = (24,71,16)[k] if s>0 else (-13,-38,-61)[k]
            fold = rotation(angle)
            corner = Vector((0,.152,.097*s))
            panel(corner+fold@Vector((0,0,-s*.05)),(.298,.005,.1),"bag",angle)
        if near:
            panel((-.124,.082,-.102),(.037,.136,.005),"cream")
    # Loose fragments carry the edge of the pile into the dust without a perimeter.
    h = (.165,.248)[k] if rubble else 0
    if rubble:
        rings = []
        for scale,y in ((.86,-.056),(.49,h*.43),(.18,h)):
            rings.append([Vector((w*x*scale*u(.79,1.1),y*u(.87,1.03),d*z*scale*u(.79,1.1)))
                          for x,z in circle(13)])
        m.sweep(rings,"crete",wrap=True)
    chips = Random("chips"+str(k)).uniform
    blocks = 45+39*k if rubble else 0
    for i in range(blocks+(144 if near else 16)):
        a = u(0,2*pi)
        big = i<blocks
        t = u(.04,.94) if big else u(.47,1.1)
        x,z = w*t*cos(a),d*t*sin(a)
        y = h*max(0,1.08-1.47*t)
        size = u(.11,.25) if big else u(.012,.089)
        if big:
            brick = i%3==0
            tile = rnd.choice(("plaster","bag","straw","rust")) if brick else rnd.choice(("crete","plaster"))
            shape = (.24 if i%2 else .115,.075,.115) if brick else (size,.38*size,.61*size)
            start = len(m.verts)
            m.block((x,y+.014,z),shape,tile,.016 if near else 0,rotation(u(-24,24),u(0,180),u(-24,24)))
            if near and not brick:
                for point in m.verts[start:]:
                    point.x += chips(-.013,.013)
                    point.y += chips(-.017,.017)
        elif not rubble and i%6==0:
            m.block((x,.004,z),(size,.005,size*1.42),rnd.choice(("cream","fabric","red","straw")),
                    rot=rotation(u(-11,11),u(0,180),u(-9,9)))
        else:
            spall(m,Vector((x,y,z)),(x*.41,1,z*.73),size,size*.69,size*.37,.45,
                  rnd.choice(("crete","bag","plaster","cream")),rnd)


def courtyard(m,kind,near):
    """Loose household goods, on the same sheet and distance steps as the street."""
    n=12 if near else 7
    if kind=="BottledGas":
        for x,z,tile in ((-.19,.07,"zinc"),(.19,-.05,"fabric")):
            m.lathe((x,0,z),(x,.52,z),[(0,.116),(.12,.116),(.18,.155),(.82,.155),(.94,.12),(1,.047)],tile,n)
            m.pipe((x,.52,z),(x,.59,z),.026,"bag",n=6)
            for s in (-1,1):
                m.pipe((x+s*.082,.5,z),(x+s*.082,.615,z),.014,tile,n=5)
            m.pipe((x-.096,.616,z),(x+.096,.616,z),.016,tile,n=6)
            if near: m.pipe((x,.259,z),(x,.273,z),.159,tile,n=n)
        return

    def pot(x,z,h):
        m.lathe((x,0,z),(x,h,z),[(0,.34*h),(.82,.46*h),(.85,.5*h),(1,.5*h),(1,.43*h),(.91,.43*h)],"rust",n,top="bark")

    def leaves(at,r,seed):
        # Broad leaves fold along the midrib and hang lower at the outside of each spray.
        rng=Random(seed)
        for i in range(18 if near else 8):
            a=i*2.4
            d=Vector((cos(a),0,sin(a)))*r
            side=Vector((-sin(a),0,cos(a)))*r*(.23 if near else .36)
            middle=Vector(at)+d*.55+Vector((0,r*rng.uniform(.13,.56),0))
            tip=middle+.45*d-Vector((0,r*rng.uniform(.19,.71),0))
            tile=rng.choice(("web","fabric","cargo"))
            for sign in (-1,1):
                k=len(m.verts)
                m.verts.extend([Vector(at),middle-side,tip,middle+side,middle+Vector((0,.035,0))])
                m.face((k,k+1,k+2,k+4)[::sign],tile)
                m.face((k,k+4,k+2,k+3)[::sign],tile)

    if kind=="Citrus":
        pot(0,0,.49)
        m.pipe((0,.42,0),(.04,1.12,0),.032,"bark",tip=.018,n=6)
        for i in range(6):
            x,z=.28*cos(i*2.4),.28*sin(i*2.4)
            tip=(x,.94+.086*i,z)
            m.pipe((.03,.72+i*.063,0),tip,.017,"log",tip=.008,n=5)
            leaves(tip,.295,i)
            if near and i%2: m.bulb((x,.89+.086*i,z),(.047,.05,.047),"straw",6,4)
        pot(-.39,-.21,.26)
        leaves((-.39,.24,-.21),.24,7)
    else:
        for x in (-.91,.91):
            m.pipe((x,0,0),(x,1.94,0),.022,"log",n=6)
            m.bar((x,1.88,-.49),(x,1.88,.49),.043,.043,"timber")
        for z in (-.4,0,.4):
            m.bar((-1,1.91,z),(1,1.91,z),.04,.04,"timber")
        m.tube([(-.85,0,0),(-.79,1,.04),(-.9,1.67,0),(-.65,1.95,0),(.72,1.96,0)],.028,"bark",6)
        for i in range(4): leaves((-.84,.59+.33*i,0),.28,i)
        for i in range(10): leaves((-.86+.178*i,1.96,.2*sin(i*2.4)),.36,i+7)


def produce(m,near,x,y,z,tile,tilt=0):
    """A filled crate. Survey the heap beneath the loose surface fruit."""
    first=len(m.verts)
    crate="trim" if tile in ("red","cream") else "fabric"
    m.block((x,y+.089,z),(.49,.178,.57),crate,.017,top=tile)
    m.hull([(.16,.48,.56,.035,0,0),(.222,.446,.514,.072,0,0),
            (.299,.258,.285,.089,-.024,.026)],tile,origin=(x,y,z))
    start=len(m.faces)
    for h in (.026,.17):
        m.block((x,y+h,z),(.51,.025,.59),crate,top=tile if h>.1 else crate)
    if near:
        for s in (-1,1):
            for i in range(-3,4):
                m.block((x+i*.068,y+.1,z+s*.288),(.014,.14,.012),crate)
            m.block((x,y+.129,z+s*.296),(.14,.034,.008),"night")
        rng=Random(int(100*x+300*z))
        for i in range(6):
            for j in range(7):
                u=(i-2.5)*.076+.014*(j%2-.5)+rng.uniform(-.011,.011)
                v=(j-3)*.078+rng.uniform(-.009,.009)
                h=y+.226+.101*(1-max(abs(u/.25),abs(v/.29))**2)+rng.uniform(-.019,.019)
                r=rng.uniform(.036,.046)
                m.bulb((x+u,h,z+v),(r,r*.94,r),tile,6,4)
                if tile=="cream":
                    m.pipe((x+u,h+.024,z+v),(x+u+.01,h+.054,z+v),.017,"bag",tip=.004,n=4)
    m.canopy.update(range(start,len(m.faces)))
    if tilt:
        for p in m.verts[first:]:
            p.y+=tilt*(p.z-z+.295)


def market_stall(m,near,cloth):
    m.atlas=BAZAAR
    m.canopy=set()
    for s in (-1,1):
        for z in (-.78,-.22):
            m.bar((s*1.01,-.07,z),(s*.91,.75,z),.077,.078,"log")
        m.block((s*.91,.695,-.5),(.084,.091,.76),"timber")
        m.bar((s*.96,.22,-.77),(s*.41,.716,-.77),.051,.042,"wood")
    for i in range(4):
        m.block((0,.756,-.8+.2*i),(2.34-.024*(i%3),.054,.195),"plank" if i%2 else "wood")
    if cloth:
        m.pipe((-1.36,1.83,.48),(1.36,1.83,.48),.026,"alloy",n=6)
        for s in (-1,1):
            m.bar((s*1.36,1.83,.48),(s*1.406,1.83,.9),.053,.055,"timber")
        bolts=("bag","rug","canvas","fabric","cream","trim")
        for i in range(5):
            for j in range((5,3,6,4,3)[i]):
                m.block((.44*i-.88,.818+.068*j,-.55+.018*sin(j)),(.405,.068,.51),
                        bolts[(i+j)%6],.036,rotation(y=5*sin(i+2*j)))
        start=len(m.faces)
        for i in range(6):
            x=-1.09+.427*i
            h=.81+.26*sin(i*4)
            m.tube([(x-.082,1.81,.48),(x,1.87,.48),(x,1.75,.48)],.011,"steel",4)
            canvas(m,[[(x+u*w,1.76-t*h,.47+.046*sin(10*u+i+t)-.053*t)
                       for u in (-1,-.75,-.5,-.25,0,.25,.5,.75,1)]
                      for t,w in ((0,.058),(.09,.212),(.33,.207),(.34,.144),(1,.181))],bolts[i],v_range=(.18,.54))
        m.canopy.update(range(start,len(m.faces)))
    else:
        m.block((-.13,.858,-.35),(2.06,.151,.064),"wood")
        for i,tile in enumerate(("red","straw","cream","fabric")):
            produce(m,near,-.915+i*.514,.784,-.6,tile,.31)
        for s in (-1,1):
            x=s*1.317
            for i in range(3 if s<0 else 2):
                m.block((x,.112+i*.225,.019),(.481,.223,.59),"trim",.026)
                m.block((x,.21+i*.225,.019),(.5,.031,.61),"cargo")
            produce(m,near,x,.675 if s<0 else .45,.019,"straw" if s<0 else "red")
        m.block((1.01,.82,-.6),(.229,.073,.31),"fabric",.032)
        m.pipe((1.01,.84,-.6),(1.01,1.29,-.6),.029,"alloy",n=6)
        m.block((1.01,1.278,-.6),(.376,.034,.042),"steel")
        for x in (.841,1.179):
            m.pipe((x,1.283,-.6),(x,1.337,-.6),.058,"zinc",tip=.129,n=10)

    # Pull the canvas high at the back and let the free edge split at a seam.
    def sheet(u,v):
        fold=sin(pi*u)*sin(23*u+4*v+cloth)
        h=2.16+.28*v+.09*u-.18*sin(pi*u)-.09*sin(pi*v)+.034*fold
        return (3.2*u-1.6,h,2.2*v-1.1)
    for u in (0,1):
        for v in (0,1):
            x,h,z=sheet(u,v)
            m.pipe((x*.84,-.09,z*.77),(x*.891,h+.07,z*.83),.038,"log",tip=.029,n=6)
            m.bulb((x*.93,.068,z*.89),(.108,.094,.115),"crete",6,3)
    start=len(m.faces)
    for u in (0,1):
        for v in (0,1):
            x,h,z=sheet(u,v)
            m.tube([(x*.89,h,z*.83),(x*.991,h,z*.988),(x*.93,.083,z*.89)],.011,"bag",4)
    n=24 if near else 12
    tear=8 if cloth else 16
    for a,b,tile in ((0,tear,"fabric" if cloth else "cream"),(tear,24,"canvas" if cloth else "bag")):
        cols=[i/24 for i in range(a,b+1,24//n)]
        rows=[[sheet(u,j/8) for u in cols] for j in range(9)]
        hem=[(x,h-.12-.072*sin(17*x)-(.19 if i==0 and a else 0),z+.045)
             for i,(x,h,z) in enumerate(rows[0])]
        canvas(m,[hem]+rows,tile,v_range=(.18,.54) if tile=="cream" else (0,1))
    for a,b,c,d in ((tear-1,tear,0,8),(3,7,4,6),(17,21,1,2)):
        canvas(m,[[(x,h+.009,z) for x,h,z in (sheet(i/24,j/8) for i in range(a,b+1))]
                  for j in range(c,d+1)],"bag" if cloth else "canvas" if a==tear-1 else "straw")
    m.canopy.update(range(start,len(m.faces)))


def handcart(m,near):
    m.atlas=BAZAAR
    m.canopy=set()
    m.pipe((-.27,.327,-.55),(-.27,.327,.55),.038,"alloy",n=7)
    for s in (-1,1):
        m.block((-.27,.425,s*.27),(.13,.22,.083),"log")
        z=.485*s
        n=20 if near else 12
        rim=[(-.27+.295*cos(i*2*pi/n),.327+.295*sin(i*2*pi/n),z) for i in range(n)]
        m.tube(rim+[rim[0]],.032,"night",6)
        for p in rim[::2]:
            m.pipe((-.27,.327,z),p,.011,"steel",n=4)
        m.bar((-.928,.47,s*.266),(.944,.603,s*.29),.064,.062,"timber")
        m.bar((.183,0,s*.27),(.19,.558,s*.27),.048,.071,"log")
        for i in range(2):
            m.block((-.326,.652+.112*i,s*.385),(1.238,.097,.043),"plank" if i else "wood")
        m.block((-.326+.584*s,.697,0),(.047,.212,.735),"timber")
    m.block((-.326,.563,0),(1.248,.065,.774),"wood")
    for x in (-.59,-.06):
        produce(m,near,x,.596,0,"straw")


def fruit_umbrella(m,near):
    m.atlas=BAZAAR
    m.canopy=set()
    m.pipe((0,-.12,0),(0,2.51,0),.034,"alloy",n=8)
    for i,(x,z,tile) in enumerate(((-.33,-.611,"red"),(.23,-.613,"cream"),(.64,.06,"straw"),
                                   (.18,.68,"red"),(-.41,.64,"fabric"),(-.757,.01,"straw"))):
        h=.24*(1+i%3)
        m.block((x,h/2,z),(.49,h,.57),"crate",.028)
        produce(m,near,x,h,z,tile)
    start=len(m.faces)
    for i in range(8):
        def panel(u,r,h):
            a=(i+u)*pi/4
            sag=r*sin(pi*u)
            return ((r-.068*sag)*cos(a),h-.073*sag+.055*r*cos(a),r*sin(a)*(1-.068*sin(pi*u)))
        canvas(m,[[panel(j/4,r,h) for j in range(5)]
                  for r,h in ((.03,2.48),(.57,2.36),(1.2,2.04),(1.19,1.93))],
               ("cream","rust","cream","red")[i%4],v_range=(.18,.54))
        if near:
            m.tube([(0,2.45,0),panel(0,.57,2.345),panel(0,1.18,2.029)],.012,"steel",4)
    m.canopy.update(range(start,len(m.faces)))


def models():
    m=Building("Landmark")
    breaks=Model("WallBreaks",VILLAGE)
    breaks.parts.clear()
    for name,build in (("Granary",grain_store),("ClockHall",clock_hall),
                       ("SpiceStall",lambda part: stall(part,False)),("RugStall",lambda part: stall(part,True)),
                       ("StreetLamp",street_lamp),("BusShelter",bus_shelter)):
        build(m.joint(name,ORIGIN))
    for near in (True,False):
        def piece(name):
            return m.joint(name if near else name+"_LOD1",ORIGIN)
        market_stall(piece("ProduceStall"),near,False)
        market_stall(piece("ClothStall"),near,True)
        handcart(piece("Handcart"),near)
        fruit_umbrella(piece("FruitUmbrella"),near)
        # A row of cars at the kerb is never of one colour.
        for name,paints in (("Saloon",("rust","cream","steel","plaster")),("PanelVan",("cream","steel"))):
            for suffix,paint in zip(("","_B","_C","_D"),paints):
                parked_car(piece(name+suffix),name=="PanelVan",paint,near)
        parked_car(piece("Saloon_E"),False,"straw",near,taxi=True)
        parked_car(piece("PanelVan_C"),True,"cream",near,bus=True)
        for kind in ("BottledGas","Citrus","VineFrame"):
            courtyard(piece(kind),kind,near)
        power_pole(piece("PowerPole"),False,near)
        power_pole(piece("PowerPoleTransformer"),True,near)
        generator(piece("Generator"),near)
        road_block(piece("RoadBlock"),False,near)
        road_block(piece("RoadBlockTall"),True,near)
        for name,count in (("Rubbish",3),("Rubble",2)):
            for i in range(count):
                heap(piece(name+str(i)),i,name=="Rubble",near)
    for name,build,styles in (("CitySaltBench",salt_bench,("allotment","square","court")),
                              ("CityCourtWall",court_wall,("mill","garden","shell")),
                              ("CityYardWall",court_wall,("works",)),
                              ("CityKilnStack",kiln_stack,("works",)),
                              ("SaltBench",salt_bench,("well","pots","garden")),
                              ("CourtWall",court_wall,("court","clay","stone")),
                              ("YardWall",court_wall,("yard","lime","adobe")),
                              ("KilnStack",kiln_stack,("pans","salt","brine"))):
        for suffix,style in zip(("","_B","_C"),styles):
            for near in (True,False):
                if not near and not suffix and name=="KilnStack": continue
                level="" if near else "_LOD1"
                part=m.joint(name+suffix+level,ORIGIN)
                if not name.startswith("City") and style!="pans": part.atlas=BAZAAR
                build(part,style,near)
                if build is court_wall:
                    stub,flat=(breaks.joint(name+suffix+stage+level,ORIGIN) for stage in ("_Stub","_Flat"))
                    stub.atlas=flat.atlas=part.atlas
                    court_wall(stub,style,near,flat)
                    assert sum(len(f)-2 for p in (stub,flat) for f in p.faces)<=sum(len(f)-2 for f in part.faces)
    clock_hall(m.joint("SaltClockHall",ORIGIN),salt=True)
    yield m
    yield breaks
