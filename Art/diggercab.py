"""Hollow excavator cabs, side plates, pins and rams. Side profiles are (longitudinal, vertical) in field metres, front toward -Z."""
from mathutils.geometry import tessellate_polygon

from armour import SIDES, Vector, rotation
from mesh import align

SHEET = .05
SEAT = .44  # cushion over the floor, so that a seated man's boots reach it


def area(line):
    return sum(z*h-y*d for (z,y),(d,h) in zip(line,line[1:]+line[:1]))


def pierced(p,x,w,outline,holes,tile):
    """A flat sheet across x, with its openings cut through."""
    loops = [line if (area(line)>0)==(i==0) else line[::-1] for i,line in enumerate([outline,*holes])]
    flat = [q for line in loops for q in line]
    n,k = len(flat),len(p.verts)
    p.verts.extend(Vector((u,y,z)) for u in (x-w/2,x+w/2) for z,y in flat)
    for ids in tessellate_polygon([[Vector((z,y,0)) for z,y in line] for line in loops]):
        turn = area([flat[i] for i in ids])
        if abs(turn)<1e-9:
            continue
        ids = tuple(ids) if turn>0 else tuple(ids)[::-1]
        p.face(tuple(k+i for i in ids),tile)
        p.face(tuple(k+n+i for i in ids[::-1]),tile)
    first = k
    for line in loops:
        for i in range(len(line)):
            a,b = first+i,first+(i+1)%len(line)
            p.face((a,a+n,b+n,b),tile)
        first += len(line)


def shell(p,glass,x,w,outline,panes,windows,tile,seal="rubber"):
    """Two pierced sides and a wall along every edge of the profile. A window is (margin from the
    outer side, start, end), measured up from the lower end of its edge."""
    for s in SIDES:
        pierced(p,x+s*(w-SHEET)/2,SHEET,outline,panes,tile)
        for pane in panes:
            pierced(glass,x+s*(w/2-.012),.01,pane,[],"glass")
    turn = 1 if area(outline)>0 else -1
    for i,(a,b) in enumerate(zip(outline,outline[1:]+outline[:1])):
        inward = Vector((0,b[0]-a[0],a[1]-b[1])).normalized()*turn
        if b[1]<a[1]:
            a,b = b,a
        foot,head = Vector((0,a[1],a[0])),Vector((0,b[1],b[0]))
        along,length = (head-foot).normalized(),(head-foot).length
        turned = align(foot,head)

        def slab(part,lo,hi,left,right,tile,depth=SHEET,sunk=SHEET/2):
            if hi-lo>.004 and right-left>.004:
                q = foot+along*(lo+hi)/2+inward*sunk
                part.block((x+(left+right)/2,q.y,q.z),(right-left,hi-lo,depth),tile,0,turned)

        half = w/2-SHEET
        if i not in windows:
            slab(p,0,length,-half,half,tile)
            continue
        side,lo,hi = windows[i]
        hi = min(hi,length)
        edge = min(half,w/2-side)
        slab(p,0,lo,-half,half,tile)
        slab(p,hi,length,-half,half,tile)
        for s in SIDES:
            slab(p,lo,hi,*sorted((s*edge,s*half)),tile)
            u = x+s*(edge-.006)
            p.bar(Vector((u,0,0))+foot+along*lo+inward*.012,
                  Vector((u,0,0))+foot+along*hi+inward*.012,.014,.026,seal)
        slab(glass,lo,hi,-edge,edge,"glass",.01,.012)


def cockpit(p,x,floor,z,front):
    """Sprung seat between two joystick consoles, travel levers with pedals, and the monitor by the right pillar."""
    top = floor+SEAT
    p.rounded((x,floor+.008,(z+front)/2+.12),(.84,.016,abs(z-front)+.2),"rubber",.004)
    p.rounded((x,floor+.07,z),(.4,.14,.42),"coal",.02)
    for i in range(4):
        p.rounded((x,floor+.165+i*.036,z),(.35-.02*(i%2),.03,.37-.02*(i%2)),"rubber",.008)
    p.rounded((x,top-.055,z-.02),(.5,.11,.5),"trim",.04)
    p.rounded((x,top+.3,z+.25),(.47,.6,.12),"trim",.045,rotation(x=9))
    p.rounded((x,top+.71,z+.32),(.27,.19,.1),"trim",.035,rotation(x=9))
    for s in SIDES:
        p.rounded((x+s*.2,top+.27,z+.215),(.075,.46,.1),"coal",.03,rotation(x=9))
        p.rounded((x+s*.2,top-.015,z-.04),(.08,.07,.42),"coal",.025)
        p.pipe((x+s*.07,top+.55,z+.29),(x+s*.07,top+.67,z+.31),.007,"steel")
        # Console with switches, gaiter and grip. The grip is where CrewView puts his hand.
        u = x+s*.33
        p.rounded((u,top+.07,z-.08),(.13,.2,.46),"hub",.025)
        p.rounded((u,top+.2,z+.07),(.1,.045,.26),"coal",.018)
        for i in range(3):
            p.block((u+s*.035,top+.174,z-.09-i*.03),(.022,.012,.018),"alloy",.003)
        p.lathe((u,top+.17,z-.25),(u,top+.25,z-.29),[(0,.05),(.3,.043),(.35,.036),(.65,.03),(.7,.022),(1,.014)],"rubber",14)
        p.lathe((u,top+.24,z-.285),(u,top+.42,z-.325),[(0,.013),(.12,.021),(.55,.019),(.8,.026),(1,.018)],"coal",12)
        p.block((u,top+.415,z-.335),(.018,.014,.016),"red",.003)
        # Travel control: a pedal and a bent lever on one shaft.
        v,a = x+s*.085,front+.3
        p.rounded((v,floor+.06,a),(.12,.016,.24),"alloy",.005,rotation(x=14))
        for i in range(5):
            p.block((v,floor+.072-(i-2)*.0105,a+(i-2)*.042),(.1,.008,.012),"rubber",.002,rotation(x=14))
        p.tube([(v+s*.03,floor+.07,a-.05),(v+s*.03,floor+.4,a-.02),(v+s*.05,floor+.56,a+.06)],.009,"steel",8)
        p.bulb((v+s*.05,floor+.575,a+.07),(.021,.03,.021),"rubber")
    m = (x+.33,floor+.98,front+.25)
    p.bar((x+.4,floor+.62,front+.17),m,.028,.028,"hub",.006)
    p.rounded(m,(.24,.17,.04),"coal",.012,rotation(x=-10,y=-24))
    p.rounded((m[0]-.009,m[1],m[2]+.02),(.2,.13,.008),"optic",.004,rotation(x=-10,y=-24))


def plate(p,x,w,profile,tile):
    """Extrude a side profile in longitudinal and vertical metres."""
    area = sum(z*h-y*d for (z,y),(d,h) in zip(profile,profile[1:]+profile[:1]))
    edge = profile if area>0 else profile[::-1]
    p.sweep([[(u,y,z) for z,y in edge] for u in (x-w/2,x+w/2)],tile)


def hinge(p,x,y,z,w,r,tile="hub"):
    p.pipe((x-w/2,y,z),(x+w/2,y,z),r,tile,n=24)
    for s in SIDES:
        p.pipe((x+s*(w/2-.021),y,z),(x+s*(w/2+.011),y,z),r*.78,"steel",n=18)
        p.stud((x+s*(w/2+.011),y,z),(s,0,0),r*.375,"hub")


def cylinder(m,name,pins,bore,length,rod_length,spacing=0.):
    # In FleetView the barrel is parented to the preceding link, the chrome
    # half to the following one. Both meshes are already on the line between
    # their pins. Lift uses the same axis twice, offset along the hinge pin.
    base,end = map(Vector,pins)
    ram = m.joint(name+"Ram_Detail",base)
    rod = m.joint(name+"Rod_Detail",end)
    axis = (end-base).normalized()
    normal = Vector((0,-axis.z,axis.y))
    r = bore*.5+.016
    assert max(length,rod_length)<(end-base).length<length+rod_length
    for offset in ((-spacing,spacing) if spacing else (0.,)):
        a = base+Vector((offset,0,0))
        b = end+Vector((offset,0,0))
        hinge(ram,*a,.126,r*1.14,"axle")
        ram.lathe(a+axis*.035,a+axis*length,[
            (0,.71*r),(.039,r),(.063,r),(.073,.964*r),(.873,.964*r),
            (.884,1.093*r),(.942,1.093*r),(.968,1.042*r),(1,1.042*r)],"axle",20)
        for t in (.11,.464,.832):
            ram.pipe(a+axis*(length*t),a+axis*(length*t+.021),r*1.03,"hub",n=16)
        ram.pipe(a+axis*(length-.044),a+axis*(length-.023),r*1.071,"alloy",n=20)
        ram.pipe(a+axis*length,a+axis*(length+.018),r*.829,"rubber",n=20)
        # A rigid return line and the two short elbow fittings stay on the
        # cylinder, leaving the polished extension free to slide.
        side = Vector((1 if offset>=0 else -1,0,0))
        start,finish = a+axis*.169,a+axis*(length-.202)
        ram.tube([start+side*r*.877,start+side*(r+.031),start+axis*.038+side*(r+.047),
                  finish-axis*.038+side*(r+.047),finish+side*(r+.031),finish+side*r*.88],
                 .009,"alloy",7)
        for v in (start,finish):
            ram.pipe(v+side*(r-.006),v+side*(r+.026),.019,"steel",n=7)
        for i in (-1,1):
            u = a+axis*(length-.141)+normal*(i*r*.957)
            ram.stud(u,normal*i,.014,"steel")
        rod.pipe(b-axis*rod_length,b-axis*.082,bore*.372,"silver",n=20)
        rod.pipe(b-axis*.163,b-axis*.058,r*.658,"steel",tip=r*.784,n=18)
        hinge(rod,*b,.126,r*.975,"axle")
