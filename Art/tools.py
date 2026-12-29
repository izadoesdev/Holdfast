"""What a man works with beside the spade and mallet every soldier carries.
Rigid files, hung under his Chest: they need no bone and no soldier's bake.
Axes in metres, Y up. The fist that holds a tool closes around the origin."""
from math import cos, pi, radians, sin

from mathutils import Matrix, Vector

from earthworks import ORIGIN, Earthwork, sack
from mesh import circle

NUT = .300              # Middle of the wrench's jaw. The nut turns about Z.
HEAD = .170             # Struck end of a picket.
EDGE = .0014
FIST = .23              # How far each hand holds the wire from its middle.


def forged(p, outline, depth, tile, worn=()):
    """A flat piece, its outline anticlockwise seen from +Z, broken along both edges."""
    n = len(outline)
    corner = [Vector(q) for q in outline]
    inner = []
    for a,b,c in zip(corner[-1:]+corner[:-1],corner,corner[1:]+corner[:1]):
        u,v = (b-a).normalized(),(c-b).normalized()
        inner.append(b+Vector((-u.y-v.y,u.x+v.x))*EDGE/(1+u.dot(v)))
    first = len(p.verts)
    for ring,z in ((inner,depth),(corner,depth-EDGE),(corner,EDGE-depth),(inner,-depth)):
        p.verts.extend((x,y,z) for x,y in ring)
    for ids in (range(first,first+n),range(first+4*n-1,first+3*n-1,-1)):
        p.face(tuple(ids),tile,p.atlas.side(tile,p.verts,ids))
    bend = [abs((b-a).normalized().cross((c-b).normalized()))>.5 for a,b,c in zip(corner[-1:]+corner[:-1],corner,corner[1:]+corner[:1])]
    for k in range(3):
        for i in range(n):
            if not bend[i] and not bend[(i+1)%n]:
                p.smooth.append(len(p.faces))
            a,b = first+k*n+i,first+k*n+(i+1)%n
            ids = (a,a+n,b+n,b)
            skin = "zinc" if i in worn else tile
            p.face(ids,skin,p.atlas.side(skin,p.verts,ids))


def wrench():
    """A forged spanner for track and road wheel nuts, 46 mm: open jaw above, ring below."""
    m = Earthwork("Wrench")
    for far,p in enumerate((m,m.joint("Far",ORIGIN))):
        # The jaw stands fifteen degrees off the handle: turned over, it takes the next bite.
        half = [(.012,-.0265),(.023,-.017),(.023,.034),(.0275,.0445)]
        half += [(.053*cos(radians(a)),.053*sin(radians(a))-.002) for a in range(52,-69,-60 if far else -12)]
        turn = Matrix.Rotation(radians(-15),2)
        jaw = [turn @ Vector(q)+Vector((0,NUT)) for q in half[::-1]+[(-x,y) for x,y in half]]
        last = len(half)
        forged(p,jaw,.0080,"steel",(last-3,last-2,last-1,last,last+1))
        side = [(.0170,-.052),(.0118,-.036),(.0108,.030),(.0132,.180),(.0180,.236),(.0290,.260)]
        forged(p,side+[(-x,y) for x,y in side[::-1]],.0060,"steel")
        if not far:
            # The raised rib that carries the maker's stamp.
            forged(p,[(.0055,-.030),(.0075,.215),(-.0075,.215),(-.0055,-.030)],.0074,"steel")
        ring(p,-.071,8 if far else 18)
    return m


def ring(p, y, n):
    """The closed end, thick enough to hang from a lanyard."""
    rim = circle(n)
    first = len(p.verts)
    profile = ((.0150,.0070),(.0170,.0090),(.0275,.0090),(.0300,.0060),(.0300,-.0060),(.0275,-.0090),(.0170,-.0090),(.0150,-.0070))
    for r,z in profile:
        p.verts.extend((u*r,y+v*r,z) for u,v in rim)
    for k in range(len(profile)):
        for i in range(n):
            a,b,c,d = (first+(k+s)%len(profile)*n+(i+t)%n for s,t in ((0,0),(1,0),(1,1),(0,1)))
            skin = "zinc" if k==len(profile)-1 else "steel"
            p.smooth.append(len(p.faces))
            p.face((a,b,c,d),skin,p.atlas.side(skin,p.verts,(a,b,c,d)))


def picket(name, point, sunk, hooks=()):
    """The angle iron of the wire's long pickets, in a section a fist can close around.
    `sunk` is how far up it has been in the ground before."""
    m = Earthwork(name)
    a,b,t = -.017,.017,-.012
    section = [(a,a),(b,a),(b,t),(t,t),(t,b),(a,b)]
    for far,p in enumerate((m,m.joint("Far",ORIGIN))):
        # Cut to a point through both legs, so the heel goes in first.
        levels = [(point,.14),(point+.085,1),(HEAD,1)] if far else [
            (point,.14),(point+.012,.26),(point+.085,1),(point+sunk,1),(HEAD-.016,1),(HEAD-.004,1.10),(HEAD,1.04)]
        skin = {} if far else {(j,i):tile for j,tile in ((0,"earth"),(1,"earth"),(2,"earth"),(4,"steel"),(5,"zinc")) for i in range(len(section))}
        p.sweep([[(a+(x-a)*k,y+(1.3*x-.6*z if k==1 and y<0 else 0),a+(z-a)*k) if y<0 else (x*k,y,z*k) for x,z in section]
                 for y,k in levels],"olive","steel" if far else "zinc",skin)
    for y in hooks:
        m.tube([(.004,y,-.013),(.004,y-.008,-.040),(.004,y+.020,-.041)],.0045,"steel",5)
    return m


def bag():
    """One filled bag of the wall, before it is laid."""
    m = Earthwork("Bag")
    for far,p in enumerate((m,m.joint("Far",ORIGIN))):
        p.fit(sack(4,far),ORIGIN,(1,1,1))
    return m


def strand():
    """Three lengths of barbed wire off the coil, gathered in both fists. They sag
    between them and spring apart outside. No barb sits where a palm closes."""
    m = Earthwork("Strand")
    #         in the fist      sag, belly, how the ends rise and turn aside
    lines = (((.0070,.0000),.150,-.020,(-.120,.050),(-.060,-.070)),
             ((-.0040,.0065),.102,.036,(.045,.085),(-.130,.040)),
             ((-.0040,-.0065),.128,-.052,(-.050,-.095),(.030,-.030)))
    def along(line,x):
        (y,z),sag,belly,*ends = line
        t = abs(x)/FIST
        if t<=1:
            # Level where a fist closes round it.
            low = (1+cos(pi*t))/2
            return Vector((x,y-sag*low,z+belly*low))
        up,aside = ends[x>0]
        out = (abs(x)-FIST)/.25
        return Vector((x,y+up*out*out,z+aside*out*out))
    for far,p in enumerate((m,m.joint("Far",ORIGIN))):
        count = 12 if far else 32
        for k,line in enumerate(lines):
            p.tube([along(line,-.48+.96*i/count) for i in range(count+1)],.0050 if far else .0032,"steel",3 if far else 5)
            for i in range(10):
                x = -.445+.0989*i+.024*(k-1)
                if abs(abs(x)-FIST)<.062:
                    continue
                at,ahead = along(line,x),(along(line,x+.004)-along(line,x-.004)).normalized()
                side = ahead.orthogonal().normalized()
                if not far:
                    p.pipe(at-ahead*.0065,at+ahead*.0065,.0056,"zinc",n=6)
                # Two short wires twisted round it, four points.
                for s in (-1,) if far else (-1,1):
                    q = Matrix.Rotation(1.1*i+k+s*.8,3,ahead) @ side
                    p.pipe(at+ahead*.004*s-q*.018-ahead*.004,at+ahead*.004*s+q*.018+ahead*.004,.0030 if far else .0017,"zinc",n=3)
    return m


def models():
    yield from (wrench(),picket("Stake",-.45,.25),picket("Picket",-1.18,.42,(-.13,-.46)),bag(),strand())
