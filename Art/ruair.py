"""Shared fittings of the Kamov and Mil. All stations are in the local airframe."""
from math import cos, hypot, pi, radians, sin, sqrt
from armour import Assembly, SIDES, Vector, rotation
from apacherig import SECTION, wheel


def airframe(name,paint,deck,camo,screen):
    base = dict(trim="303635",seal="222425",join="2a2e2d",ink="1a1d1e",night="0c0f12",
        steel="757a79",alloy="515956",silver="aaa99e",rubber="272726",soot="181914",
        carbon="282b2f",canvas="232629",helmet="b3b6ab",skin="976d59",scarf="393931",
        flight="4e594e",web="474a38",display="1a3939",nav="348971",glass="3e5155",
        white="c1c1b2",insignia="963a32",hub="365947",amber="c48a43")
    m = Assembly(name,base|paint,screen=screen,deck=deck,camo=camo)
    m.airborne = True
    m.joint("Detail")
    m.joint("Glass")
    return m


def star(d,at,radius):
    """Painted five-point star with a narrow light keyline. at(y,z,lift) follows the skin."""
    for r,lift,tile in ((radius,.004,"white"),(radius*.846,.007,"insignia")):
        k = len(d.verts)
        d.verts.append(at(0,0,lift))
        for i in range(10):
            w = r if i%2==0 else r*.381966
            d.verts.append(at(w*cos(i*pi/5),w*sin(i*pi/5),lift))
        for i in range(10):
            d.face((k,k+i+1,k+(i+1)%10+1),tile)


def stroke(d,at,begin,end,width,lift,tile):
    # Project short strips individually so long strokes do not cut through a curved skin.
    start,finish = Vector(begin),Vector(end)
    direction = (finish-start).normalized()
    normal = Vector((direction.y,-direction.x))*width
    start -= direction*(width*.48)
    finish += direction*(width*.48)
    steps = 1+int((finish-start).length/.038)
    for j in range(steps+1):
        k = len(d.verts)
        centre = start.lerp(finish,j/steps)
        for a,b in (centre-normal,centre+normal):
            d.verts.append(at(b,-a,lift))
        if j:
            d.face((k-2,k-1,k+1,k),tile)


def number(d,at,text,height):
    # Apply the two coats independently, wrapping the number around the nacelle or boom.
    paths = {"0":[(-.27,-.34),(-.27,.34),(-.15,.46),(.15,.46),(.27,.34),
                (.27,-.34),(.15,-.46),(-.15,-.46),(-.27,-.34)],
             "8":[(-.16,0),(-.27,.11),(-.27,.34),(-.15,.46),(.15,.46),(.27,.34),
                (.27,.11),(.16,0),(-.16,0),(-.27,-.11),(-.27,-.34),(-.15,-.46),
                (.15,-.46),(.27,-.34),(.27,-.11),(.16,0)]}
    for i,digit in enumerate(text):
        dx = (i-.5)*.812
        for w,lift,tile in ((.104,.004,"white"),(.069,.007,"insignia")):
            for (x,y),(u,v) in zip(paths[digit],paths[digit][1:]):
                stroke(d,at,((x+dx)*height,y*height),((u+dx)*height,v*height),w*height,lift,tile)


def air_force(d,at,height):
    """The small service title on the sides of the boom, on a four by six grid."""
    paths = dict(В="00063645443303 3342413000",С="4536160501103041",
                 Р="00063645443303",О="163645413010010516",И="06004640")
    text = "ВВС РОССИИ"
    h = height/6
    for i,char in enumerate(text):
        dx = (i-(len(text)-1)/2)*6-2
        for run in paths.get(char,"").split():
            for k in range(0,len(run)-2,2):
                u,v,a,b = map(int,run[k:k+4])
                stroke(d,at,((u+dx)*h,(v-3)*h),((a+dx)*h,(b-3)*h),.476*h,.009,"white")


def landing(m,track,nose,main,small,large):
    """Two steering tyres on a common nose fork. Two single main wheels."""
    p,d = m.body,m.parts["Detail"]
    r,w = small
    front = m.joint("NoseWheel",(0,r,nose))
    front.pipe((-.93*w,r,nose),(.93*w,r,nose),r*.22,"steel")
    for s,tag in zip(SIDES,("Wheel00","Wheel10")):
        wheel(m,tag,Vector((s*track/2,large[0],main)),*large,s)
        x = s*.81*w
        front.lathe((x-s*w*.5,r,nose),(x+s*w*.5,r,nose),
            [(0,.48*r),(.046,.74*r),(.22,.965*r),(.35,r),(.65,r),(.78,.965*r),
             (.96,.74*r),(1,.48*r)],"rubber",28,top="hub")
        front.pipe((x+s*w*.495,r,nose),(x+s*w*.536,r,nose),r*.422,"hub",cap="alloy",n=16)
        front.ring((x+s*w*.52,r,nose),r*.396,.009,"steel",rotation(z=90),16)
        for q in (-.16,.16):
            front.ring((x+w*q,r,nose),r*.991,.006*r,"seal",rotation(z=90),28)
        p.bar((s*w*.203,r,nose),(s*.049,.492,nose-.081),.055,.071,"alloy",.009)
        d.tube([(s*w*.177,r,nose),(s*.064,.45,nose-.032),(s*.056,.69,nose-.112)],.011,"seal")
    p.pipe((0,r,nose),(0,.536,nose-.087),.048,"silver",n=16)
    p.lathe((0,.439,nose-.068),(0,.94,nose-.176),
            [(0,.061),(.14,.065),(.16,.048),(.6,.063),(.7,.082),(1,.086)],"alloy",16)
    d.tube([(0,r+.04,nose+.015),(0,.425,nose+.13),(0,.62,nose-.11)],.021,"steel",8)
    for tag in ("NoseWheel","Wheel00","Wheel10"):
        assert abs(min(v.y for v in m.parts[tag].verts))<.001


def rotor(m,centre,count,radius,chord,pin,cuff,full,sag,twist,phase,clockwise,upper=False):
    """The hinge and rest marker control live droop. Build the spar in its parked pose."""
    tag = "RotorUpper" if upper else "Rotor"
    blade = "UpperBlade" if upper else "Blade"
    hub = m.joint(tag,centre)
    detail = m.joint(tag+"_Detail",centre)
    hub.lathe(centre-Vector((0,.282,0)),centre+Vector((0,.151,0)),
              [(0,.15),(.08,.16),(.17,.116),(.42,.129),(.49,.211),(.754,.215),
               (.89,.159),(1,.122)],"alloy",28,top="steel")
    hub.ring(centre-Vector((0,.233,0)),.203,.035,"steel",n=24)
    # A clockwise blade running out along art +X leads with its +Z edge.
    direction = -1 if clockwise else 1
    for i in range(count):
        frame = rotation(y=phase+360*i/count)

        def at(r,h=0,q=0):
            return centre+frame@Vector((r,h,q*direction))

        b = m.joint(blade+str(i),at(pin))
        if not i:
            m.joint(blade+"Rest",at(radius,-sag))
        hub.pipe(at(.116),at(pin+.047),.092,"trim",n=16)
        hub.pipe(at(pin,0,-.132),at(pin,0,.132),.057,"alloy",cap="steel",n=14)
        for s in SIDES:
            hub.bar(at(.126,.027,s*.083),at(pin,0,s*.104),.047,.075,"alloy",.006)
            detail.pipe(at(pin,-.046,s*.129),at(pin,.053,s*.129),.019,"steel")
            detail.tube([at(.11,.095),at(.293,.15,s*.09),at(cuff*.68,.108,s*.071),
                         at(cuff,.073,s*.046)],.009,"seal",6)
        detail.bar(at(cuff*.63),at(cuff*.63,.018,-.236),.056,.067,"alloy",.01)
        detail.pipe(at(cuff*.63,.018,-.236),at(.166,-.23,-.114),.019,"silver",n=10)
        detail.pipe(at(.202,.008,.104),at(cuff*.654,.021,.184),.03,"steel")
        b.lathe(at(pin),at(cuff+.06),[(0,.073),(.061,.084),(.23,.077),(.34,.102),
                (.39,.103),(.44,.078),(.8,.067),(.845,.089),(.92,.086),(1,.054)],"alloy",16)
        for r in (pin+.146,cuff-.058):
            b.pipe(at(r,-.091),at(r,.089),.027,"trim",cap="steel",n=10)
        layers = []
        stations = [(cuff,.29*chord),(cuff+.12,.374*chord),(full-.12,.55*chord)]
        stations += [(full+(radius-full)*t,chord) for t in (0,.16,.31,.47,.63,.78,.91,.985,1)]
        for r,c in stations:
            f = (r-pin)/(radius-pin)
            droop = sag*f*(.78+.22*f)
            angle = radians(twist*(1-f))
            layer = []
            for u,v in SECTION[::direction]:
                z = (u+.25)*c*cos(angle)+v*.06*chord*sin(angle)
                h = .06*chord*v*cos(angle)-(u+.25)*c*sin(angle)
                layer.append(at(sqrt(r*r-z*z),h-droop,z))
            layers.append(layer)
        start = len(b.faces)
        nose = (0,len(SECTION)-1) if direction==1 else (len(SECTION)-2,len(SECTION)-1)
        b.sweep(layers,"canvas","trim",side={(j,k):"carbon" for j in range(len(layers)-1) for k in nose})
        b.smooth.extend(range(start+1,len(b.faces)-1))
        assert abs(max(hypot(v.x-centre.x,v.z-centre.z) for v in b.verts)-radius)<.001


def on_skin(rings,s,height,station):
    """Project a marking onto the bilinear side of a shell, including the taper."""
    def project(h,z,lift):
        y = height+h
        z = station+z*s
        a,b = next((a,b) for a,b in zip(rings,rings[1:]) if a[0].z<=z<=b[0].z)
        t = (z-a[0].z)/(b[0].z-a[0].z)
        section = [a[j%24].lerp(b[j%24],t) for j in range(6,6-13*s,-s)]
        p,q = next((p,q) for p,q in zip(section,section[1:]) if p.y<=y<=q.y)
        return Vector((p.lerp(q,(y-p.y)/(q.y-p.y)).x+s*lift,y,z))
    return project
