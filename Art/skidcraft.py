"""Common shop operations on the two skid-equipped light helicopters."""
from math import cos, hypot, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, breach, debris, rotation
from apache import airman
from apacherig import SECTION


def aircraft(name,paint,screen,deck):
    metals = dict(ink="191e1b",night="0c1011",seal="202524",join="33322b",rubber="292827",
                  steel="757973",alloy="4f5552",silver="a8a99e",carbon="292d29",soot="292824",
                  skin="986b53",helmet="777357",scarf="454634",flight="686748",web="53573d",
                  display="232725",glass="435459",nav="38846c",ivory="dbd5b8")
    m = Assembly(name,metals | paint,screen=screen,deck=deck)
    m.airborne = True
    m.joint("Detail")
    m.joint("Glass")
    return m


def pilots(m,x,y,z,second):
    """Keep the flight-suit and headset joints. Fit two analogue instrument groups."""
    d = m.parts["Detail"]
    # One instrument panel across both seats, just behind the two banks of dials.
    d.rounded((0,y+.372,z-.481),(2*x+.483,.262,.097),"coal",.019,rotation(x=-9))
    d.rounded((0,y+.155,z-.491),(.216,.295,.156),"trim",.012)
    for s,role in ((1,"Pilot"),(-1,second)):
        airman(m,role,(s*x,y,z),console=False)
        for r in range(2):
            for col in range(4):
                a = s*x+(col-1.5)*.113
                b = y+.318+r*.108
                c = z-.415-.017*r
                d.pipe((a,b,c-.05),(a,b,c),.048,"trim",cap="night",n=16)
                d.ring((a,b,c+.002),.043,.003,"alloy",rotation(x=90),14)
                angle = radians((col*83+r*59+32)*s)
                d.pipe((a,b,c+.004),(a+.033*cos(angle),b+.033*sin(angle),c+.004),.0025,"ivory",n=5)
    if second=="Copilot":
        seat = m.parts.pop("SeatGunner")
        seat.name = m.name+"_SeatCopilot"
        m.parts["SeatCopilot"] = seat


def skids(m,track,thickness,fore,aft,legs,waist,height,paint):
    """Track and end stations at the tube centres. Contact markers stay on the ground."""
    p,d = m.body,m.parts["Detail"]
    r = thickness*.5
    for s,side in zip(SIDES,"LR"):
        x = s*track*.5
        m.joint("Skid"+side,(x,0,(legs[0]+legs[1])*.5))
        p.tube([(x,h,u) for h,u in ((r+.235,fore),(r+.147,fore+.057),(r+.069,fore+.137),
                (r+.021,fore+.218),(r,fore+.323),(r,legs[0]),(r,legs[1]),(r,aft-.16),
                (r+.013,aft-.079),(r+.044,aft))],r,paint,16)
        for i,z in enumerate(legs):
            p.pipe((x,r,z-.109),(x,r,z+.109),r+.004,"alloy",n=16)
            p.tube([(x,r,z),(x,.188,z),(.945*x,height*.621,z),
                    (.889*x,height*.804,z),(.795*x,height*.929,z),(waist*s,height,z),
                    (waist*.72*s,height+.023,z)],[r*.79,r*.83,r*.82,r*.86,r*.94,r,r],paint,14)
            d.rounded((x,r*1.84,z),(thickness,.039,.168),"trim",.013)
            for v in (-.065,.065):
                d.stud((x,r*1.84+.018,z+v),r=.009,tile="alloy")
            if i==0:
                d.pipe((x,.155,z),(x,.155,z+.426),r*.34,"trim")
                d.tube([(x,.155,z+.426),(x*.992,.245,z+.431),(s*waist,height,z+.427)],.012,paint)
        for u in (legs[1]+.201,legs[1]+.34):
            d.pipe((x-s*.065,r+.033,u),(x+s*.065,r+.033,u),.019,"alloy",cap="steel",n=8)


def spar(m,main,index,angle,hinge,radius,chord,drop,twist,clockwise):
    """Pitch varies along the span. Keep the blade tip on the measured disc."""
    frame = rotation(y=angle)
    def at(r,h=0,q=0):
        return main+frame@Vector((r,h,q))

    b = m.joint(f"Blade{index}",at(hinge))
    b.pipe(at(hinge-.018),at(hinge+.198),chord*.145,"alloy",tip=chord*.189,n=16)
    layers = []
    for t,w in ((.015,.324),(.049,.564),(.076,.904),(.095,1),(.23,1),(.43,1),
                (.62,1),(.78,1),(.91,1),(.985,1),(1,.963)):
        station = hinge+(radius-hinge)*t
        bend = -drop*t*(.42+.58*t)
        pitch = radians(twist*(1-t))
        half = (.13-.07*min(1,t/.095))*chord
        rim = []
        for u,v in SECTION:
            q = cos(pitch)*u*chord*w+sin(pitch)*v*half
            h = -sin(pitch)*u*chord*w+cos(pitch)*v*half
            rim.append(at(sqrt(station**2-q**2),bend+h,q if clockwise else -q))
        layers.append(rim if clockwise else rim[::-1])
    edge = (0,len(SECTION)-1) if clockwise else (len(SECTION)-2,len(SECTION)-1)
    start = len(b.faces)
    b.sweep(layers,"carbon","trim",side={(j,k):"alloy" if j>1 else "trim"
                                        for j in range(len(layers)-1) for k in edge})
    b.smooth.extend(range(start+1,len(b.faces)-1))
    assert abs(max(hypot(v.x,v.z) for v in b.verts)-radius)<.001
    if not index:
        m.joint("BladeRest",at(radius,bend))


def finish(m,shift,hull,engine,hole,spread):
    for tag,part in m.parts.items():
        if tag:
            part.pivot += shift
        part.verts = [Vector(v)+shift for v in part.verts]
        assert not set(part.finishes)-m.paint.keys(),tag
        if not tag.startswith("Blade"):
            assert all(max(map(abs,v))<32767/4096 for v in part.verts),tag
    assert abs(min(v.y for v in m.body.verts))<.008
    for label,(at,size) in (("Hull",hull),("Engine",engine)):
        m.hit(label,Vector(at)+shift,size)
    breach(m,Vector(hole[0])+shift,hole[1])
    debris(m,*spread)
    return m


def damage(name,tag,obj,q,stopped):
    import numpy as np
    # Packed wreck geometry cannot retain complete spans. The engine
    # mount settles into the cabin and the unloaded tail boom buckles down.
    keep = np.ones(len(q),bool)
    if tag.startswith(("Blade","Pilot","Copilot","Gunner","Chief","Store")) or not stopped and tag.endswith("Glass"):
        return ~keep
    if tag=="TailRotor" and name=="Huey":
        return ~keep
    if not stopped:
        settle(q)
    return keep


def settle(q):
    import numpy as np
    x,y,h = q.T
    bend = np.clip((-y-1.6)*.096,0,.365)
    x += bend*.68
    h -= np.minimum(h*.44,bend+.276*np.maximum(0,h-1.14)*np.clip(.81+.154*y,0,1))


def broken_roots(main,angles,hinge,stopped):
    import numpy as np
    from armour import Plate
    from mesh import blender
    roots = Plate("Torn",(0,0,0),None)
    for i,a in enumerate(angles):
        frame = rotation(y=a)
        for s in SIDES:
            roots.tube([blender(main+frame@Vector((hinge+r,y,s*z))) for r,y,z in
                        ((-.052,0,.019),(.126,-.019,.042),(.217+i*.045,-.102,.064))],.018,.072,7)
    if not stopped:
        q = np.array(roots.verts)
        settle(q)
        roots.verts = list(q)
    return roots
