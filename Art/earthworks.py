"""Metre-scale, Y-up construction pieces shared by the drawn walls and crew positions."""
from functools import cache
from math import copysign, cos, floor, pi, sin, tau
from random import Random

import bmesh
import numpy as np
from mathutils import Vector

from earthpaint import FINISH, SOIL_GUTTER, paint_earthworks
from machines import FieldModel, SIDES
from mesh import Part, Piece, UV_INSET, UV_SPAN, circle, rotation

ORIGIN = (0,0,0)
BAG = (.48,.155,.235)
HEIGHT = 1.22


class Earthwork(FieldModel):
    # The FBX triangulator copies every mesh as "name.001". Instancing looks up
    # the mesh itself, so triangulate in place before handing it to the exporter.
    triangulate_on_export = False

    def __init__(self, name):
        super().__init__(name,FINISH)

    def assemble(self, material, group):
        super().assemble(material,group)
        for obj in group.objects:
            mesh = bmesh.new()
            mesh.from_mesh(obj.data)
            bmesh.ops.triangulate(mesh,faces=mesh.faces)
            mesh.to_mesh(obj.data)
            mesh.free()

    def export(self, material):
        paint_earthworks()
        group = super().export(material)
        for obj in group.objects:
            if obj.name.endswith("_Far"):
                obj.hide_render = True
        return group


@cache
def sack(index, far, burst=False):
    """Run the cloth around the short axis, pinching it flat at the selvage.
    The floor and crown have broad bearing faces. Only the shoulders can sag freely."""
    m = Part("Bag"+str(index),atlas=FINISH)
    tied = index in (1,3,4)
    width,drop,skew,belly = (
        (.85,-.16, .04, .02), (.22,-.25,-.36,-.08), (.76,.22,-.21,.09),
        (.19, .19, .33, .11), (.28,-.32, .13,-.13), (.94,.06,.09,-.06))[index]
    # Longitudinal station, height and breadth. Pull the tied end back against the fill.
    stations = [(-1,.08,.85),(-.963,.64,.91),(-.79,.96,.98),(-.43,1,1),
                (-.06,1,1),(.38,1,1),(.76,.97,.98),(.919,.75,.86),
                (.972,.13 if tied else .09,width*.76),(1,.27 if tied else .07,width)]
    if far:
        stations = [(-1,.58,.85),(-.72,1,1),(.72,1,1),(1,.55,.79)]
    elif burst:
        # Once pressed flat, spend the two belly rings on the torn lips.
        stations = stations[:3]+stations[4:7]+stations[8:]
    n = 6 if far else 12
    for j,(x,h,w) in enumerate(stations):
        for i,(a,b) in enumerate(circle(n,pi/n if far else 0)):
            phase = i*tau/n
            corner = abs(x)**6
            gather = max(0,x)**9
            ripple = sin(phase*3+index+5*x)
            y = -copysign(abs(a)**.44,a)
            z = copysign(abs(b)**.55,b)
            if far:
                y,z = round(y),z if abs(z)>.9 else copysign(.73,z)
            # The edge of the folded hem lifts at one ear and rolls down at the other.
            px = x+corner*(.023*ripple+.032*z*skew)
            py = y*h*(1-.035*abs(x)+.045*belly*x)+corner*(.076*z+.043*ripple)
            py += drop*gather+.09*skew*sin(4*x+index)+.055*ripple*(1-abs(y))
            pz = z*w*(1+belly*x+.044*ripple)+skew*gather+.035*cos(4*x+index)
            m.verts.append((px,py,pz))
        if j:
            start = j*n
            u0,u1 = (.5+.5*s[0] for s in stations[j-1:j+1])
            for i in range(n):
                a,b = start+i,start+(i+1)%n
                v0,v1 = i/n,(i+1)/n
                m.smooth.append(len(m.faces))
                m.face((a-n,a,b,b-n),index,[(u0,v0),(u1,v0),(u1,v1),(u0,v1)])
    for ids in (range(n),range(len(m.verts)-1,len(m.verts)-n-1,-1)):
        m.face(tuple(ids),index,[(.5+.24*m.verts[i][2],.5+.18*m.verts[i][1]) for i in ids])
    if tied and not far:
        m.pipe((.952,drop*.78,skew*.78),(.989,drop*.78,skew*.78),.179,"plank",n=6)
    # Keep the contact planes and centre exact for both levels, including the ties.
    points = np.array(m.verts)
    points = ((points-points.min(axis=0))/np.ptp(points,axis=0)-.5)*BAG
    uv = iter(m.uvs)
    return Piece(points,[(f,[next(uv) for _ in f]) for f in m.faces],m.smooth)


def coil(m, far):
    # Bisect a straight facet on the join plane. Both open rims then have identical
    # positions and shading, even where a layout bends the next turn around a corner.
    steps,n = (12,3) if far else (24,6)
    # Match the teeth's projected area and the worn edge's glint at gameplay zoom.
    radius = .0088 if far else .0052
    section = circle(n)
    rings = []
    for i in range(steps):
        f = (i+.5)/steps
        angle = tau*f
        radial = Vector((cos(angle),sin(angle),0))
        center = radial*.4+Vector((0,0,.32*(f-.5)))
        rings.append([center+radius*(radial*u+Vector((0,0,v))) for u,v in section])
        if not far:
            # Two swept points on each wing. Ease the twist out where turns meet.
            tangent = Vector((-radial.y,radial.x,.127))
            twist = .63*sin(7*angle)*min(1,(radial.y*2.5)**2)
            wing = radial*cos(twist)+Vector((0,0,sin(twist)))
            for side in SIDES:
                # A solid stamped edge keeps opposing faces from shadowing each other.
                blade = [center+s*tangent+side*t*wing for s,t in
                         ((-.014,.002),(.014,.002),(.033,.024),(0,.009),(-.033,.024))]
                normal = tangent.cross(wing).normalized()*side*.00061
                cut = {(0,1 if side>0 else 4):"rust"} if i%3 else None
                m.sweep([[p+normal for p in blade],[p-normal for p in blade]],"zinc",side=cut)
    step = Vector((0,0,.32))
    seam = [a.lerp(b+step,(.16-a.z)/(b.z+.32-a.z)) for a,b in zip(rings[-1],rings[0])]
    first_rim = len(m.verts)
    for j,ring in enumerate([[v-step for v in seam],*rings,seam]):
        first = len(m.verts)
        m.verts.extend(ring)
        if not j:
            continue
        for i in range(n):
            a,b = first+i,first+(i+1)%n
            m.smooth.append(len(m.faces))
            # Only the underside picks up soil. These turns also run along the top.
            tile = "earth" if i==0 and ring[i].y<-.24 else "zinc"
            m.face((a-n,a,b,b-n),tile,
                   [(i/n,(j-1)/(steps+1)),(i/n,j/(steps+1)),
                    ((i+1)/n,j/(steps+1)),((i+1)/n,(j-1)/(steps+1))])
    assert all(abs(p.z)<=.160001 for p in m.verts)
    assert all((a+step-b).length<.000001 for a,b in zip(m.verts[first_rim:first_rim+n],m.verts[-n:]))


def picket(m, far):
    section = [(-.03,-.03),(.03,-.03),(.03,-.023),(-.023,-.023),(-.023,.03),(-.03,.03)]
    levels = (-.45,1.6) if far else (-.45,.102,.217,1.6)
    mud = {} if far else {(j,i):t for j,t in enumerate(("earth","rust")) for i in range(len(section))}
    m.sweep([[(x,y+(1.28*x-.62*z if 0<y<.3 else 0),z) for x,z in section] for y in levels],
            "olive","steel",mud)
    if not far:
        for y in (.22,.57,.91,1.28,1.55):
            m.tube([(.009,y,-.024),(.009,y-.01,-.06),(.009,y+.024,-.061)],.006,"steel",5)
        m.block((0,1.595,0),(.071,.01,.071),"steel",.005)


def hedgehog(m, far):
    """Sweep the open 100 x 100 x 10 mm angles from the outside heel.
    Keep the heel first so the cover survey's triangle fan stays inside each flange."""
    end = Vector((.758,.648,0))
    normal = Vector((-end.y,end.x,0)).normalized()
    profile = [(0,0),(.1,0),(.1,.01),(.01,.01),(.01,.1),(0,.1)]
    if not far:
        profile[3:4] = [(.019,.01),(.0126,.0126),(.01,.019)]
    # Rotate the angle onto its spine. The low corner of each of the three legs is on grade.
    section = [normal*((u+v-.057)*.707107)+Vector((0,0,(v-u)*.707107)) for u,v in profile]
    center = Vector((0,end.y-min(p.y for p in section),0))
    for i in range(3):
        turn = rotation(0,120*i)
        layers = (-1,1) if far else (-1,-.988,-.56,.01,.52,.989,1)
        rim = [[center+turn @ (end*t+p) for p in section] for t in layers]
        # The rim runs about the beam in the opposite sense to mesh.sweep.
        m.sweep([[ring[0],*ring[:0:-1]] for ring in rim],"rust","steel")
        # Rotate the reversed end cap back to the heel as well.
        m.faces[-1] = m.faces[-1][-1:]+m.faces[-1][:-1]
        m.uvs[-len(profile):] = [m.uvs[-1]]+m.uvs[-len(profile):-1]
        # A web between each pair of arms, with a weld along the bearing edge.
        face = [(-.17,-.128),(.155,-.128),(.22,.102),(-.092,.163)]
        m.sweep([[center+turn @ Vector((x,y,z)) for x,y in reversed(face)] for z in (.033,.047)],"steel")
        if far:
            continue
        def at(x,y,z):
            return center+turn @ Vector((x,y,z))
        for s in SIDES:
            p,q = at(s*.055,s*.047,.049),at(s*.163,s*.139,.049)
            m.pipe(p,q,.009,"rust",n=5)
            for x,y in ((.12,.051),(.082,.023),(.047,-.008)):
                m.pipe(at(x*s,y*s,.043),at(x*s,y*s,.068),.017,"steel",n=6)
    bounds = np.asarray(m.verts)
    assert np.max(np.linalg.norm(bounds[:,::2],axis=1))<=.85
    assert np.count_nonzero(abs(bounds[:,1])<1e-6)==3 and bounds[:,1].min()>-1e-6


def cage(m, far):
    """Reversible liner with a cuff over the welded mesh, open at both ends."""
    for side in range(4):
        turn = rotation(0,90*side)
        def at(x,y,z):
            return turn @ Vector((x,y,z))
        # Four folded returns stop the inside disappearing through a back face.
        n = 2 if far else 14
        for i in range(n+1):
            u = i/n
            x = (u-.5)*1.01
            y = HEIGHT-.014*abs(sin(5*pi*u))-.009*sin(pi*u)
            fold = [(0,.502),(y-.065,.504),(y-.062,.523),(y,.523),(y,.496),(0,.496)]
            first = len(m.verts)
            m.verts.extend(at(x,h,d) for h,d in fold)
            if i:
                for j in range(5):
                    a = first+j
                    v,w = 1-fold[j][0]/HEIGHT,1-fold[j+1][0]/HEIGHT
                    if v==w:
                        w += .017
                    m.face((a-6,a,a+1,a-5),"liner",[(u-1/n,v),(u,v),(u,w),(u-1/n,w)])
        if far:
            m.block(at(.512,HEIGHT/2,.512),(.036,HEIGHT,.036),"steel")
            continue
        for i in range(15):
            x = (i-7)*.073
            m.pipe(at(x,.004,.516),at(x,HEIGHT-.022,.516),.0035,"zinc",n=4)
        for i in range(17):
            y = .005+i*.074
            m.pipe(at(-.516,y,.51),at(.516,y,.51),.0035,"steel",n=4)
        m.tube([at(.511+.016*cos(tau*i/7),.01+i*.074/7,.511+.016*sin(tau*i/7))
                for i in range(113)],.003,"zinc",4)


def fill(m, far):
    rng = Random(769)
    n = 4 if far else 16
    for i in range(n+1):
        for j in range(n+1):
            u,v = i/n,j/n
            mound = sin(pi*u)*sin(pi*v)
            y = HEIGHT-.017+.055*mound+rng.uniform(-.018,.011)
            a = len(m.verts)
            m.verts.append((u-.5,y,v-.5))
            if j and i:
                m.face((a-n-2,a-n-1,a,a-1),"soil",
                       [(u-1/n,v-1/n),(u-1/n,v),(u,v),(u,v-1/n)])
    edge = [i*(n+1) for i in range(n)]+[n*(n+1)+i for i in range(n)]
    edge += [len(m.verts)-1-i*(n+1) for i in range(n)]+list(range(n,0,-1))
    bottom = len(m.verts)
    m.verts.extend((m.verts[i][0],0,m.verts[i][2]) for i in edge)
    for i,a in enumerate(edge):
        j = (i+1)%len(edge)
        m.face((bottom+i,a,edge[j],bottom+j),"earth",
               [(i%n/n,1),(i%n/n,0),((i%n+1)/n,0),((i%n+1)/n,1)])
    centre = len(m.verts)
    m.verts.append(ORIGIN)
    for i in range(len(edge)):
        face = (centre,bottom+i,bottom+(i+1)%len(edge))
        m.face(face,"soil",[(m.verts[k][0]+.5,m.verts[k][2]+.5) for k in face])
    if not far:
        for i in range(48):
            x,y,z = m.verts[rng.randrange(1,n)*(n+1)+rng.randrange(1,n)]
            r = rng.uniform(.011,.044)
            m.bulb((x,min(y-.004,HEIGHT+.05-.49*r),z),(r,.42*r,.79*r),"earth" if i%3 else "soil",5,3,
                   rough=lambda:rng.uniform(.74,1.14))


@cache
def spill(index,far,tile="spill"):
    """A 48 cm pitch with 6 cm of lap at each end. Sink the toe into the dirt."""
    m = Part("Spill"+str(index),atlas=FINISH)
    rng = Random(312+index)
    # Depth of runout and height at the wall, in millimetres.
    depths,heights = (
        ((142,171,221,249,208,173,193,162,141),(-6,21,50,67,54,40,36,24,-6)),
        ((141,169,183,155,189,232,257,207,142),(-6,25,41,34,44,59,63,32,-6)))[index]
    steps = 4 if far else 24
    ragged = [rng.uniform(.6,1.16) for _ in range(steps+2)]
    for i in range(steps+1):
        t = 8*i/steps
        k = min(7,int(t))
        x = (t-4)*.075
        d,h = ((row[k]+(row[k+1]-row[k])*(t-k))*.001 for row in (depths,heights))
        # The last grains run out unevenly over the dirt and thin to nothing.
        if not far and 0<i<steps: d *= (ragged[i-1]+2*ragged[i]+ragged[i+1])/4
        profile = ((-.03,h),(.46*d,.42*h),(d,-.02)) if far else (
            (-.03,.92*h),(.009,h),(.33*d,.5*h),(.62*d,.17*h),(.86*d,.035*h),(d,-.012))
        n = len(profile)
        for j,(z,y) in enumerate(profile):
            u = x if far or i in (0,steps) else x+rng.uniform(-.009,.009)
            a = len(m.verts)
            m.verts.append((u,y,z))
            if i and j:
                ids = (a-n-1,a-n,a,a-1)
                m.smooth.append(len(m.faces))
                m.face(ids,tile,[(.5+m.verts[k][0]/.6,(m.verts[k][2]+.03)/.34) for k in ids])
    if not far:
        for i in rng.sample(range(2,steps-1),4):
            x,y,z = m.verts[i*n+3]
            r = rng.uniform(.014,.034)
            m.bulb((x,y,z+r*.24),(r,.55*r,.76*r),tile,4,3,rough=lambda:rng.uniform(.68,1.16))
        # Crumbs lie past the toe, fewer and smaller with distance.
        for i in range(16):
            x,_,z = m.verts[rng.randrange(1,steps)*n+5]
            out = rng.random()**1.7
            r = rng.uniform(.004,.015)*(1-.45*out)
            m.bulb((x,.2*r,z+.1*out),(r,.6*r,.8*r),tile,4,3,rough=lambda:rng.uniform(.7,1.2))
    uv = iter(m.uvs)
    return Piece(m.verts,[(f,[next(uv) for _ in f]) for f in m.faces],m.smooth)


def foot(m,far,a,b,offset=0,seed=0):
    """Set the same drifts in the fixed model's brown soil, just under the face."""
    start = Vector(a)
    line = Vector(b)-start
    count = max(1,round(line.length/.48))
    along = line.normalized()
    normal = Vector((-along.y,along.x))
    rng = Random(221+seed)
    for i in range(count):
        centre = start+line*((i+.5)/count)+normal*offset
        first = len(m.verts)
        m.fit(spill((i+seed)%2,far,"soil"),ORIGIN,
              (rng.choice(SIDES)*line.length/(.48*count),rng.uniform(.82,1.04),rng.uniform(.78,1)))
        for k in range(first,len(m.verts)):
            x,y,z = m.verts[k]
            p = centre+along*x+normal*z
            m.verts[k] = (p.x,y,p.y)


def soil_grid(m,across,down,sample,reverse):
    """Continuous soil courses. Offset each crop inside its edges so the
    same stone never recurs directly above or beside itself."""
    def uv(u,v,du,dv):
        a = du+.079*sin(pi*du)*sin(4.3*v+2.17*u)
        b = dv+.081*sin(pi*dv)*cos(3.7*u-2.62*v)
        return tuple((SOIL_GUTTER/2+t*(1-SOIL_GUTTER)-UV_INSET)/UV_SPAN for t in (a,b))

    width = 4*across+1
    for j in range(down+1):
        for i in range(width):
            m.verts.append(sample(i/across,j/down))
            if not i or not j:
                continue
            a = len(m.verts)-1
            ids = (a-width-1,a-width,a,a-1)
            coords = [uv((i+x)/across,(j+y)/8,((i-1)%across+1+x)/across,
                         ((j-1)%8+1+y)/8) for x,y in ((-1,-1),(0,-1),(0,0),(-1,0))]
            m.smooth.append(len(m.faces))
            m.face(ids[::-1] if reverse else ids,"earth",coords[::-1] if reverse else coords)


BANK = ((1.54,1.107,1.47),(1.82,1.118,1.51),(2.026,1.094,1.56),
        (2.12,1.021,1.59),(2.166,.916,1.62),(2.2,.795,1.659),
        (2.228,.68,1.696),(2.25,.567,1.738),(2.273,.466,1.769),
        (2.299,.369,1.831),(2.331,.286,1.91),(2.365,.213,1.99),
        (2.41,.144,2.076),(2.467,.083,2.133),(2.529,.036,2.21),
        (2.599,.01,2.264),(2.68,-.026,2.311))


@cache
def corner_lump(i,j,seed):
    return Random(i*7919+j*104729+seed*1299709).uniform(-1,1)


def lump(a,b,seed):
    """Smooth random heaps, one per unit in both directions."""
    i,j = floor(a),floor(b)
    u,v = (t*t*(3-2*t) for t in (a-i,b-j))
    low,high = ((1-u)*corner_lump(i,j+k,seed)+u*corner_lump(i+1,j+k,seed) for k in (0,1))
    return low+(high-low)*v


def bank_point(side,u,t):
    """A point on the bank thrown against one side: u runs round it, t down it."""
    # Keep the steep bank inside the revetment until the rounded toe at ground level.
    x,y,d = BANK[round(t*16)]
    distance = abs(u-2)
    theta = max(0,distance-1)*pi/2
    corner = sin(theta)
    # Shovelfuls land in heaps about as tall as they are wide, never in folds down the face.
    a,b = u+9*side,1.3*t
    slump = .8*lump(1.9*a,1.9*b,0)+.55*lump(4.4*a,4.6*b,1)+.34*lump(9.3*a,8.7*b,2)
    slip = max(0,lump(2.7*a,3.1*b,3)-.15)
    x += (.055+.081*t**4)*slump-.05*slip*sin(pi*t)
    x = 1.54+(x-1.54)*cos(theta)
    z = min(1,distance)+(d-1+.058*slump)*corner-(d-1.48)*corner**12
    y += (.03*slump-.024*slip)*sin(pi*t)
    y += .018*lump(11*a,9*b,4)*t**5
    if y>=.45:
        assert x<=2.4725 and z<=1.8585 and x+z<=4.05
    z = .03+copysign(z,u-2)
    # BuildingChecks.Footprints includes buried vertices at 0.8 scale.
    assert .8*x<=2+.4 and .8*abs(z)<=1.6+.4
    return (side*x,y,z)


def soil_bank(m,side,far):
    soil_grid(m,7 if far else 20,16,lambda u,t:bank_point(side,u,t),side<0)
    m.block((side*1.56,.54,.03),(.12,1.08,2.97),"earth")


def bank_stones(m,side):
    """Clods, stones and torn roots left in the thrown earth."""
    rng = Random(887+side)
    for i in range(17):
        u,t = rng.uniform(.35,3.65),rng.choice((5,7,9,10,11,12,13,14))/16
        for k in range(rng.randint(1,4)):
            p = bank_point(side,min(3.9,max(.1,u+rng.uniform(-.13,.13))),t)
            r = rng.uniform(.042,.078) if k==0 else rng.uniform(.016,.034)
            m.bulb(p,(r,r*rng.uniform(.5,.8),r*rng.uniform(.7,1.1)),"earth",7,4,
                   rotation(rng.uniform(-24,24),rng.uniform(0,180)),rough=lambda:rng.uniform(.74,1.18))
    for i in range(4):
        u,t = .9+i*.74+rng.uniform(-.2,.2),rng.choice((4,5,6,7))/16
        x,y,z = bank_point(side,u,t)
        reach,drop,along = rng.uniform(.05,.11),rng.uniform(.13,.3),rng.uniform(-.14,.14)
        m.tube([(x-side*.05,y+.02,z),(x+side*reach*.6,y+.01,z+along*.3),
                (x+side*reach,y-drop*.5,z+along*.7),(x+side*(reach+.02),y-drop,z+along)],
               [.013,.011,.008,.004],"beam",5)


def roof_height(x,z):
    edge = max(abs(x)/2.035,abs(z)/1.786)
    return 1.224-.176*edge**13+.008*sin(5*x+z)*cos(6*z)+.004*sin(13*z-4*x)


def soil_roof(m,far):
    def sample(u,t):
        a,b = u*.5-1,2*t-1
        corner = (a*b)**4
        x = 2.035*a*(1-.079*corner)
        z = 1.786*b*(1-.091*corner)
        y = roof_height(x,z)-.128*(a*b)**12
        return (x,y,z)
    soil_grid(m,6 if far else 14,32,sample,True)


def roof_stones(m):
    rng = Random(531)
    for x,z in ((-1.11,-.77),(-.89,.83),(.03,.41),(.94,-.26),(.69,-1.03)):
        for i in range(rng.randint(4,9)):
            a,b = x+rng.uniform(-.31,.31),z+rng.uniform(-.23,.23)
            r = rng.uniform(.019,.054) if i else rng.uniform(.068,.104)
            m.bulb((a,roof_height(a,b),b),(r,rng.uniform(.19,.4)*r,r*rng.uniform(.47,.86)),
                   "earth",7,4,rotation(rng.uniform(-7,7),rng.uniform(0,180)),
                   rough=lambda:rng.uniform(.71,1.16))


def kit():
    model = Earthwork("WorksKit")
    # The FBX container has no drawable root. Address each part by its bare mesh name.
    model.parts.clear()
    for far in (False,True):
        def part(name):
            p = Part(name+("_Far" if far else ""),atlas=FINISH)
            model.parts.append(p)
            return p
        for i in range(6):
            part(f"Bag{i}").fit(sack(i,far),ORIGIN,(1,1,1))
        for make in (coil,picket,hedgehog,cage,fill):
            make(part(make.__name__.capitalize()),far)
        for i in range(2):
            part(f"Spill{i}").fit(spill(i,far),ORIGIN,(1,1,1))
    return model


def _burst(m,fill,index,far,tile="spill"):
    """Pull the existing cloth flat, splitting the upper seam over the exposed fill."""
    cloth=(0,2,3,5)[index]
    piece=sack(cloth,far,burst=True)
    n=6 if far else 12
    rng=Random(451+index)
    split=3-index%3
    for k,(x,y,z) in enumerate(piece.verts):
        u=x/BAG[0]+.5
        # A little fill still in one ear, the other crumpled under the track.
        fold=sin(u*14+index)
        high=(.88,.49,.76,.62)[index]*(1-.57*u)+.085*fold
        # The lower fold must also reach the ground beside a narrow spill.
        v=(y+BAG[1]/2)*high-.019+min(0,y)
        if not far and split<=k//n<=6 and k%n==6:
            v+=.008*fold
        m.verts.append((x*1.16+z*.38*fold,v,z*(1.22+.34*u)+.033*sin(7*u+index)))
    # The sand takes the map's spill tint. Its rim shares the cloth's exact cut.
    seam={}
    for j,(f,uv) in enumerate(piece.faces):
        torn=(j//n==1 and j%n==2) if far else (split<=j//n<=5 and j%n in (5,6))
        if torn:
            for i in f:
                if i not in seam:
                    seam[i]=len(fill.verts)
                    fill.verts.append(m.verts[i])
            fill.smooth.append(len(fill.faces))
            fill.face(tuple(seam[i] for i in f),tile,[(.5+.78*x,.33+.34*z) for x,_,z in (m.verts[i] for i in f)])
        else:
            if j in piece.smooth: m.smooth.append(len(m.faces))
            m.faces.append(f)
            m.uvs.extend(uv)
    if far: return
    # A loose lip curls back on either side of the split.
    for side in (-1,1):
        lip=[]
        for j in range(split,7):
            x,y,z=m.verts[j*n+6+side]
            lip.extend(((x,y,z),(x+rng.uniform(-.02,.02),y+rng.uniform(.014,.052),z+side*rng.uniform(-.026,.044))))
        for step in (1,-1):
            start=len(m.verts)
            m.verts.extend(lip)
            for k in range(start+2,len(m.verts),2):
                f=(k-2,k,k+1,k-1)[::step]
                m.face(f,cloth,[(.3+.4*m.verts[a][0],.44+1.6*m.verts[a][1]) for a in f])


def _sand_run(m,index,far,tile="spill"):
    """One irregular fan per half metre. Leave a shallow bite where the shoe lifted."""
    rng=Random(762+index)
    width,rows=(4,4) if far else (10,13)
    for j in range(rows+1):
        t=j/rows
        for i in range(width+1):
            s=2*i/width-1
            edge=i in (0,width) or j in (0,rows)
            x=s*(.517+.064*sin(9*t+index)-.17*t*t)+.093*sin(t*6+index)
            z=t*(2.18+.27*index)-.78+.14*sin(5*s+index)*t-.54*s*s*(t-.45)
            crown=sin(pi*t)**1.35*(1-.88*s*s)
            y=crown*(.128+.031*cos(13*t+index+3*s))*(1.3-.76*t)
            k=len(m.verts)
            m.verts.append((x+rng.uniform(-.023,.023),-.03 if edge else y*rng.uniform(.78,1.15),
                            z+rng.uniform(-.049,.049)))
            if i and j:
                ids=(k-width-2,k-1,k,k-width-1)
                m.smooth.append(len(m.faces))
                m.face(ids,tile,[(.5+.78*m.verts[a][0],.33+.34*m.verts[a][2]) for a in ids])
    if not far:
        for i in range(11):
            x=rng.choice((-1,1))*rng.uniform(.3,.51)
            r=rng.uniform(.017,.068)
            m.bulb((x,r*.14,rng.uniform(-.55,1.53)),(r,.43*r,r*.79),tile,5,3,
                   rough=lambda:rng.uniform(.76,1.19))


def bag_breaks():
    model=Earthwork("BagBreaks")
    model.parts.clear()
    for far in (False,True):
        def part(name):
            p=Part(name+("_Far" if far else ""),atlas=FINISH)
            model.parts.append(p)
            return p
        for i in range(4):
            _burst(part(f"BagBurst{i}"),part(f"BagFill{i}"),i,far)
        for i in range(2):
            _sand_run(part(f"SandRun{i}"),i,far)
    return model


def torn_sack(m,index,at,yaw):
    """Bed the ripped cloth and the loose sand together on the floor of a wrecked pit."""
    cloth,fill = Part("Cloth",atlas=FINISH),Part("Fill",atlas=FINISH)
    # Unlike a separately drawn wall spill, fixed works receive no per-instance sand tint.
    _burst(cloth,fill,index,False,"earth")
    drift = Part("Drift",atlas=FINISH)
    _sand_run(drift,index%2,False,"earth")
    turn = rotation(0,yaw)
    for part in (cloth,fill,drift):
        uv = iter(part.uvs)
        piece = Piece(part.verts,[(f,[next(uv) for _ in f]) for f in part.faces],part.smooth)
        start = len(m.verts)
        m.fit(piece,ORIGIN,(.62,.71,.45) if part is drift else (1,1,1))
        m.verts[start:] = [Vector(at)+turn @ Vector(p) for p in m.verts[start:]]


def bag_run(m,rng,a,b,y,far,*,courses="S",rise=.15,depth=.456,thickness=.155,mitre=(0,0)):
    """H = headers with half-width closers. S = two stretcher rows, swapping
    the half-length closers from one face to the other on each stretcher course."""
    start,end = Vector(a),Vector(b)
    line = end-start
    normal = Vector((-line.y,line.x)).normalized()
    along = line.normalized()
    bays = max(1,round(line.length/.456))
    def row_bags(layer,row,headers,offset):
        count = 2*bays if headers else bays
        step = .5*offset
        for i in range(count+offset):
            lo,hi = max(0,i-step)/count,min(count,i+1-step)/count
            flip = rng.choice(SIDES)
            first = len(m.verts)
            m.fit(sack(rng.randrange(6),far),ORIGIN,(1,1,1))
            sway = rng.uniform(-.007,.007)
            for k in range(first,len(m.verts)):
                x,h,z = m.verts[k]
                u,v = x/BAG[0]*flip,z/BAG[2]*flip
                if headers:
                    u,v = -v,u
                t = (lo+hi)/2+u*(hi-lo)*1.064
                cross = depth*(v if headers else (v+row-.5)*.5)
                rake = cross*(mitre[1]*t-mitre[0]*(1-t))
                p = start+line*t+normal*(cross+sway)+along*rake
                # Slide the stretcher joint across an internal corner along the
                # shared tangent. Both chords must meet at the same shifted edge.
                if not headers:
                    shift = .057 if offset else -.057
                    if lo==0 and mitre[0]:
                        p += (along+normal*mitre[0])*shift*(.5-u)
                    if hi==1 and mitre[1]:
                        p += (along-normal*mitre[1])*shift*(.5+u)
                m.verts[k] = (p.x,y+layer*rise+h*thickness/BAG[1],p.y)

    swap = False
    for layer,bond in enumerate(courses):
        if bond=="H":
            row_bags(layer,0,True,True)
        else:
            assert bond=="S"
            row_bags(layer,0,False,swap)
            row_bags(layer,1,False,not swap)
            swap = not swap


def card(name):
    """The order shows an assembled stretch, even though players lay individual pieces."""
    m = Part(name+"Card",atlas=FINISH)
    @cache
    def piece(build):
        part = Part(build.__name__,atlas=FINISH)
        build(part,False)
        uv = iter(part.uvs)
        return Piece(part.verts,[(f,[next(uv) for _ in f]) for f in part.faces],part.smooth)

    def place(build,x,y,z):
        m.fit(piece(build),(x,y,z),(1,1,1))

    if name=="Sandbags":
        rng = Random(53)
        bag_run(m,rng,(0,-1.15),(0,1.15),.0775,False,courses="HSHSHSSH",rise=.14375)
        for s in SIDES:
            foot(m,False,(0,s*1.15),(0,-s*1.15),.215,s)
    elif name=="Barrier":
        for i in SIDES+(0,):
            place(cage,0,0,i*1.06)
            if i<=0:
                place(fill,0,0,i*1.06)
    elif name=="TankTraps":
        for s in SIDES:
            place(hedgehog,0,0,s*.98)
    elif name=="Wire":
        for i in range(8):
            for x,y in ((-.4,.394),(.4,.394),(0,1.081)):
                place(coil,x,y,(i-3.5)*.32)
        for s in SIDES:
            place(picket,0,0,s*1.28)
        # Clip the buried length at grade in the transparent cutout.
        m.verts = [(x,max(0,y),z) for x,y,z in m.verts]
    elif name=="Roadblock":
        for z in SIDES:
            trestle(m,z)
    elif name=="Lookout":
        lookout(m)
    elif name=="Net":
        scrim(m)
    elif name=="Mines":
        for x,z,lean in ((0,0,0),(.05,.135,0),(-.115,.07,0),(.063,.066,58)):
            footmine(m,x,z,lean)
    elif name=="TankMines":
        for x,z,lean in ((0,-.19,0),(-.02,.17,0),(.16,.02,57)):
            hullmine(m,x,z,lean)
    else:
        raise ValueError(name)
    return m


def trestle(m,z):
    """Two metres of the roadblock, as FieldView.Emplace stands it on the road."""
    for s in SIDES:
        end = z+.78*s
        m.rounded((0,.08,end),(.99,.28,.36),"zinc",.03)
        m.block((0,.62,end),(.115,1,.115),"steel")
        for t in SIDES:
            m.bar((.41*t,.17,end),(0,.78,end),.08,.077,"zinc")
        m.block((0,1.17,end),(.135,.11,.135),"rust")
    m.block((0,.42,z),(.18,.13,1.98),"steel")
    low,high = z-.99,z+.99
    for i in range(-1,8):
        a = low+i*.2475
        edge = [(.75,a),(.75,a+.2475),(1.09,a+.4475),(1.09,a+.2)]
        edge = [(y,min(high,max(low,w))) for y,w in edge]
        m.sweep([[(x,y,w) for y,w in edge] for x in (-.095,.095)],"amber" if i%2 else "coal")


def lookout(m):
    """Paired glass on a tripod, a field radio on its box and the whip."""
    for i in range(3):
        a = tau*i/3
        m.bar((.73*cos(a),0,.73*sin(a)),(0,1.48,0),.074,.074,"steel")
    m.rounded((0,.19,-.85),(.66,.39,.51),"plank",.02)
    m.rounded((0,.53,-.85),(.56,.29,.42),"olive",.03)
    m.pipe((0,.6,-1),(0,2.94,-1),.02,"coal",n=6)
    m.block((0,1.53,0),(.21,.16,.44),"steel",.02)
    for s in SIDES:
        m.pipe((-.24,1.7,s*.13),(.24,1.7,s*.13),.085,"olive",tip=.105,n=14)
        m.pipe((.24,1.7,s*.13),(.25,1.7,s*.13),.088,"coal",n=14)


def scrim(m):
    """A corner of the camouflage net. It sags between its poles and leaves gaps."""
    half,top,sag = 1.9,2.4,.34
    def hang(u,v):
        a,b = 1-u*u,1-v*v
        return Vector((half*u*(1-.09*b),top-sag*.5*(a+b),half*v*(1-.09*a)))
    for x in SIDES:
        for z in SIDES:
            m.pipe((x*half,0,z*half),(x*half,top+.05,z*half),.04,"steel",n=6)
            m.pipe(hang(x,z),(x*(half+.5),0,z*(half+.5)),.013,"rope",n=5)
    for s in SIDES:
        for i in range(8):
            a,b = i/4-1,i/4-.75
            m.pipe(hang(a,s),hang(b,s),.03,"olive",n=5)
            m.pipe(hang(s,a),hang(s,b),.03,"olive",n=5)
    rng = Random(649)
    for i in range(27):
        for j in range(27):
            u,v = (min(.98,max(-.98,2*(k+rng.random())/27-1)) for k in (i,j))
            patch = sin(9*u+4*v)+sin(11*v-5*u)+rng.uniform(-1,1)
            tile = "earth" if patch<-.6 else "olive" if patch<.5 else "wood" if patch<1.45 else "liner"
            along = rotation(rng.uniform(-22,22),rng.uniform(0,360)) @ Vector((0,0,1))
            across = Vector((0,1,0)).cross(along).normalized()
            size,wide = rng.uniform(.13,.21),rng.uniform(.07,.13)
            at,k = hang(u,v),len(m.verts)
            m.verts += [at-along*size,at-across*wide,at+along*size,at+across*wide]
            m.face((k,k+1,k+2,k+3),tile)


def disc(m,x,z,lean,radius,tall,tile):
    """A mine on the ground, or leaned against the ones behind it. Returns the way from its foot."""
    turn = rotation(0,0,-lean)
    base = Vector((x,radius*sin(lean*pi/180) if lean else 0,z))
    def up(h,a=0,r=0):
        return base+turn @ Vector((r*cos(a),h,r*sin(a)))
    m.lathe(up(0),up(tall),[(0,radius*.9),(.12,radius),(.72,radius),(.9,radius*.93),(1,radius*.86)],tile,32)
    return up


def footmine(m,x,z,lean):
    up = disc(m,x,z,lean,.056,.04,"olive")
    m.lathe(up(.04),up(.052),[(0,.043),(.6,.043),(1,.037)],"coal",28)
    for i in range(2):
        a = pi/4+i*pi/2
        m.bar(up(.053,a,.034),up(.053,a,-.034),.011,.008,"olive")


def hullmine(m,x,z,lean):
    up = disc(m,x,z,lean,.16,.1,"olive")
    m.lathe(up(.1),up(.112),[(0,.118),(1,.112)],"olive",32)
    m.lathe(up(.112),up(.134),[(0,.05),(.8,.046),(1,.038)],"coal",24)
    for i in range(6):
        a = i*pi/3
        m.bar(up(.113,a,.062),up(.113,a,.106),.012,.008,"steel")
