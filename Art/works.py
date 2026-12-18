"""Alder Reach construction stages and field installations. Doors face local -Z."""
from hashlib import sha256
from math import atan2, cos, degrees, radians, sin, sqrt, pi
from random import Random

import bpy
from mathutils import Vector

from machines import ATLAS, FieldModel, LIVERIES, SIDES, jerrycan, studs
from mesh import MODELS, ROOT, authored, circle, rotation


def stores(m, x, z, scale=1):
    def box(a, b, c, w, h, d, color):
        m.block((x+a*scale,b*scale,z+c*scale),(w*scale,h*scale,d*scale),color,.017)
    for a in (-1.1,0,1.1):
        box(a,.053,0,.148,.106,1.44,"wood")
    for j in range(5):
        box(0,.13,(j-2)*.29,2.49,.061,.252,"plank")
    for s in SIDES:
        box(s*.59,.514,0,1.143,.711,1.253,"crate")
        for a in (-.41,.41):
            box(s*.59+a,.517,0,.065,.744,1.279,"web")
    box(-.38,1.151,0,1.389,.563,1.118,"cargo")
    for s in SIDES:
        box(-.38+s*.416,1.155,0,.082,.594,1.149,"rope")
    if hasattr(m,"parts"):
        d = m.detail
        # Uneven pallet slats, end cleats and a little paper inventory slip.
        for j in range(5):
            d.block((x+(j-2)*.472*scale,.112*scale,z-.728*scale),
                    (.428*scale,.105*scale,.056*scale),"wood")
        d.block((x-.19*scale,1.139*scale,z-.563*scale),(.251*scale,.161*scale,.014*scale),
                "cream",rot=rotation(0,0,-7))
        for s in SIDES:
            for t in SIDES:
                d.rounded((x+(s*.59+t*.56)*scale,.52*scale,z),(.04*scale,.72*scale,1.27*scale),"crate",.012*scale)
            d.rounded((x+s*.59*scale,.87*scale,z),(1.15*scale,.03*scale,1.26*scale),"wood",.01*scale)
            d.tube([(x+(s*.59+u)*scale,y*scale,z-v*scale)
                    for u,y,v in ((-.12,.62,.62),(-.12,.621,.675),(0,.68,.699),
                                  (.12,.621,.675),(.12,.62,.62))],.012*scale,"rope",5)


def drum(m,x,z):
    m.pipe((x,.018,z),(x,.918,z),.291,"armor",cap="steel",n=14)
    for y in (.035,.312,.605,.898):
        m.pipe((x,y-.018,z),(x,y+.018,z),.309,"trim",cap="armor",n=14)
    m.pipe((x+.144,.913,z),(x+.144,.951,z),.049,"alloy",n=7)
    if hasattr(m,"parts"):
        m.detail.lathe((x,.918,z),(x,.945,z),[(0,.3),(1,.275)],"trim",14,smooth=False)
        m.detail.pipe((x-.15,.918,z+.05),(x-.15,.945,z+.05),.03,"steel",n=6)


def bags(m, a, b, rows, bottom=0, height=.246, length=.737, ears=None):
    """Stagger joints, carry the end courses right up to the segment boundaries."""
    start,end = Vector(a),Vector(b)
    along = (end-start).normalized()
    across = Vector((-along.y,along.x))
    extent = (end-start).length
    count = max(1,round(extent/length))
    first_face = len(m.faces)
    rng = Random(193+int(723*a[0]+238*b[1]))
    for j in range(rows):
        offset = .5*(j%2)
        for i in range(count+int(offset>0)):
            u,v = max(0,i-offset)/count,min(count,i+1-offset)/count
            center = start.lerp(end,(u+v)/2)+across*rng.uniform(-.032,.032)
            w = (v-u)*extent*.5
            y = bottom+(j+.5)*height
            layers = []
            slump = rng.uniform(.9,1.06)
            for dy,k in ((-.5,.8),(-.2,1),(.25,.96),(.5,.7)):
                ring = []
                for dx,dz in ((-.75,-1),(.75,-1),(1.03,-.45),(1.03,.45),(.75,1),(-.75,1),(-1.03,.45),(-1.03,-.45)):
                    point = center + along*(dx*w*k) + across*(dz*.228*k*slump+rng.uniform(-.01,.01))
                    ring.append((point.x,max(bottom,y+height*dy/slump+rng.uniform(-.009,.009)),point.y))
                layers.append(ring)
            first = len(m.faces)
            tile = rng.choice(("bag","bag","bag","canvas"))
            m.sweep(layers,tile)
            m.smooth.extend(range(first,len(m.faces)))
            if ears is not None and (i+j) % 2 == 0:
                tip = center+along*(w*1.02)
                ears.pipe((tip.x,y,tip.y),(tip.x+along.x*.06,y+.015,tip.y+along.y*.06),.035,tile,.012,n=5)
    return start,end,along,across,slice(first_face,len(m.faces))


def generator(m, x, z, turn=0):
    """Skid-mounted generator: housing with louvres, exhaust stack, fuel can and cable."""
    rot = rotation(0, turn)
    def at(a, b, c):
        return Vector((x, 0, z))+rot @ Vector((a, b, c))
    m.rounded(at(0,.06,0),(1.5,.12,.8),"alloy",.03,rot)
    m.rounded(at(0,.55,0),(1.36,.86,.72),"olive",.06,rot)
    m.rounded(at(.12,1.01,0),(1.0,.06,.6),"armor",.03,rot)
    d = m.detail
    for i in range(7):
        d.rounded(at(-.2+i*.1,.55,-.365),(.05,.5,.02),"vent",.008,rot)
    d.rounded(at(.5,.62,-.37),(.24,.3,.02),"coal",.01,rot)
    d.rounded(at(.5,.68,-.385),(.08,.05,.02),"amber",.01,rot)
    d.pipe(at(-.5,.98,.15),at(-.5,1.55,.15),.05,"coal",cap="night",n=8)
    d.lathe(at(-.5,1.42,.15),at(-.5,1.5,.15),[(0,.065),(1,.065)],"rust",8)
    jerrycan(d,at(.95,.23,.1),turn)
    d.tube([at(-.72,.3,0),at(-1.0,.05,.2),at(-1.5,.03,.5)],.02,"coal",5)


class SiteModel(FieldModel):
    def __init__(self,name):
        super().__init__(name,ATLAS)
        self.impact=[]

    def face(self,ids,tile,uv=None):
        super().face(ids,tile,uv)
        # CoverMaterial. The same swatch paints tent markings and the council bus.
        if tile in ("crete","gravel","earth","sod"):
            kind=2
        elif tile in ("canvas","rope","web","bag","tarp","flap","canvasroll","rubber","tire") or (
                tile in ("cream","aid","team") and self.name in ("Command","Clinic")):
            kind=4
        elif tile in ("plank","wood","log","crate"):
            kind=1
        else:
            kind=3
        self.impact.append(kind)


def site(name,w,d,material="wood"):
    m = SiteModel(name)
    pad = m.joint("Site",(0,0,0))
    frame = m.joint("Frame",(0,0,0))
    pad.block((0,.013,0),(w,.026,d),"earth",min(w,d)*.056,top="gravel")
    x,z = w*.46,d*.46
    for s in SIDES:
        for t in SIDES:
            a,b = s*x,t*z
            pad.block((a,.321,b),(.078,.642,.078),"wood")
            pad.block((a,.569,b),(.085,.153,.085),"amber")
            pad.block((a,.403,b),(.083,.12,.083),"team")
        pad.pipe((-x,.34,s*z),(x,.34,s*z),.014,"rope",n=5)
        pad.pipe((s*x,.34,-z),(s*x,.34,z),.014,"rope",n=5)
    k = min(1,w*.159,d*.179)
    stores(pad,-x*.54,z*.584,k)
    # Company stencil on the top case stays visible from above even at the stake stage.
    pad.block((-x*.54-.38*k,1.449*k,z*.584),(.742*k,.035*k,.749*k),"team",top="band")
    for s in SIDES:
        pad.block(((x-.342*k)*s,.411,-z),(.697*k,.214*k,.042),"team")
    for j in range(3):
        for i in range(3-j):
            pad.block((.51*x+(.182*(i-1+j*.5))*k,.026+(.068+j*.136)*k,-.349*z),
                      (.164*k,.136*k,min(.471*d,3.691)),material,.014)
    if material=="bag":
        bags(pad,(-x*.91,-z*.691),(-x*.179,-z*.691),2)
    elif w>6:
        drum(pad,-.78*x,-.681*z)
        drum(pad,-.78*x+.68,-.681*z)
    return m,frame


def flag(m, x, y, z, width):
    m.pipe((x,0,z),(x,y+.11,z),.053,"alloy",.032,n=8)
    m.bulb((x,y+.118,z),(.075,.075,.075),"silver",6,3)
    first=len(m.faces)
    for side in SIDES:
        start = len(m.verts)
        for i in range(13):
            t = i/12
            for j in range(2):
                m.verts.append((x+width*t,y-width*.603*j-.088*t+.05*sin(t*6),
                                z+.147*sin(t*8+j*.47)+side*.006))
            if i:
                a = start+2*i
                face = (a-2,a,a+1,a-1)
                uv = [((i-1)/12,0),(t,0),(t,1),((i-1)/12,1)]
                m.face(face[::side],"flag",uv[::side])
    m.banner=range(first,len(m.faces))


def skeleton(p,x,z,w,d,h,tile="alloy",bays=3):
    for j in range(bays+1):
        b = z+d*(j/bays-.5)
        for s in SIDES:
            a = x+s*w*.5
            p.block((a,h*.363,b),(.108,h*.726,.108),tile)
            p.bar((a,h*.723,b),(x,h,b),.113,.126,tile)
            p.bar((a,h*.565,b),(x+s*w*.362,h*.801,b),.079,.081,tile)
    for a in (-.5,0,.5):
        p.block((x+a*w,h*(1 if a==0 else .723),z),(.121,.113,d+.126),tile)


def tent(m,f,x,z,w,d,h,medical=False,paired=False):
    skeleton(f,x,z,w-.17,d-.175,h-.12)
    cloth = "cream" if medical else "canvas"
    # Sections along the length of the fly. The cloth dips between the hoops.
    contour = [(-.5,.014),(-.484,.69),(-.432,.772),(-.138,.971),(0,1),
               (.138,.971),(.432,.772),(.484,.69),(.5,.014)]
    def fly(u,v,t):
        slack = .057*(1-abs(8*t%2-1))
        return (x+u*(w-slack), max(0,v*h-slack), z+d*t)

    m.sweep([[fly(u,v,j/8) for u,v in contour] for j in range(-4,5)],
            cloth,side={(j,8):"dust" for j in range(8)})

    def patch(points,near,far,tile):
        # Tailor the markings to the same hoops, valleys and ridges as the fly.
        # Keep one UV rectangle across the folds so the emblem reads from above.
        cuts = [near]+[j/8 for j in range(-4,5) if near<j/8<far]+[far]
        n=len(cuts)
        us=[(u-points[0][0])/(points[-1][0]-points[0][0]) for u,_ in points]
        vs=[(t-near)/(far-near) for t in cuts]
        for i,(u,v) in enumerate(points):
            for j,t in enumerate(cuts):
                a,b,c = fly(u,v,t)
                k=len(m.verts)
                m.verts.append((a,b+.012,c))
                if i and j:
                    m.face((k-n-1,k-n,k,k-1),tile,
                           [(us[i-1],vs[j-1]),(us[i-1],vs[j]),(us[i],vs[j]),(us[i],vs[j-1])])

    for flank in (contour[2:4],contour[5:7]):
        patch(flank,-.224,-.043,"team")
    if medical:
        patch([(-.17,.949),*contour[3:6],(.17,.949)],-.029,.303,"aid")
    for j in range(5):
        b = z+d*(j/4-.5)
        for (u,v),(a,c) in zip(contour,contour[1:]):
            m.bar((x+u*w,v*h,b),(x+a*w,c*h,b),.061,.063,"strap" if j in (0,4) else "web")
    front = z-d*.5
    for s in SIDES:
        m.block((x+s*(w*.5-.028),.197,z),(.09,.313,d+.034),"web")
        for j in range(4):
            b = front+d*(j+.5)/4
            a = x+s*.491*w
            m.block((a,1.361,b),(.102,.633,d*.147),"trim")
            m.block((a+s*.041,1.39,b),(.04,.488,d*.128),"visor")
            m.block((a+s*.063,1.725,b),(.161,.106,d*.164),"armor")
            # Rolled weather flap, ties, and stitching over the window.
            roll=a+s*.117
            m.detail.pipe((roll,1.77,b-d*.078),(roll,1.77,b+d*.078),.074,cloth,n=7)
            for side in SIDES:
                strap=b+side*d*.053
                m.detail.pipe((roll,1.77,strap-.028),(roll,1.77,strap+.028),.082,"web",n=7)
            m.detail.block((a+s*.069,1.39,b),(.018,.492,.032),"steel")
            m.detail.block((a+s*.067,1.39,b),(.016,.025,d*.128),"web")
        for j in (0,2,4):
            b = front+j*d/4
            hook = Vector((x+s*w*.479,h*.69,b))
            # Link the inner hoops over the central walk to leave it clear.
            if paired and x*s<0:
                if x<0:
                    m.pipe(hook,(-hook.x,hook.y,b),.023,"rope",n=5)
                continue
            peg = Vector((x+s*(w*.5+.518),.071,b))
            m.pipe(hook,peg,.018,"rope",n=5)
            m.pipe((peg.x,0,b),(peg.x,.215,b),.045,"wood",n=6)
            m.detail.pipe(peg.lerp(hook,.18),peg.lerp(hook,.246),.036,"steel",n=6)
            m.detail.pipe((peg.x,.04,b),(peg.x,.063,b),.101,"earth",n=7)
    m.block((x,1.069,front-.042),(1.744,2.138,.127),"web",.038)
    m.block((x,1.014,front-.107),(1.509,2.028,.049),"night")
    for s in SIDES:
        m.bar((x+s*.689,2.011,front-.147),(x+s*.867,.126,front-.211),.231,.179,cloth,.045)
    m.pipe((x-.974,2.153,front-.113),(x+.974,2.153,front-.113),.118,"team")
    det = m.detail
    # Raised seams stay on the fly even where it dips between hoops.
    for s in SIDES:
        for u,v in ((.138,.971),(.432,.772)):
            det.tube([fly(s*u,v,j/8) for j in range(-4,5)],.019,"rope",5)
    for s in SIDES:
        det.lathe((x+s*.79,.15,front-.16),(x+s*.79,2.05,front-.16),[(0,.07),(.5,.085),(1,.07)],cloth,8)
        for j in range(5):
            b = z+d*(j/4-.5)
            det.rounded((x+s*w*.51,.08,b),(.08,.16,.08),"wood",.015)
    # One stove per tent. The flue emerges through a boot on the sloping canvas.
    a,y,b=fly(.28,.875,.33)
    flue = m.joint("Flue1" if paired and x>0 else "Flue0",(a,h+.68,b))
    m.pipe((a,y-.08,b),flue.pivot,.081,"coal",n=8)
    m.pipe((a,h+.735,b),(a,h+.833,b),.15,"steel",tip=.024,n=8)
    det.block((a,y+.011,b),(.44,.044,.44),"trim",.06,rotation(0,0,-degrees(atan2(.199*h,.294*w))))
    det.lathe((a,y-.035,b),(a,y+.18,b),[(0,.153),(.65,.1),(1,.1)],"alloy",8)
    for s in SIDES:
        m.pipe((a+s*.067,h+.652,b),(a+s*.067,h+.791,b),.014,"steel",n=5)
        det.pipe((x+s*.724,2.153,front-.113),(x+s*.797,2.153,front-.113),.126,"strap",n=10)
        det.tube([(x+s*.76,2.16,front-.219),(x+s*.73,1.26,front-.253),
                  (x+s*.852,.26,front-.283)],.017,"rope",5)
        det.block((x+s*.751,1.09,front-.263),(.243,.089,.063),"web",.011)
    m.block((x,.085,front-.373),(1.904,.169,.792),"plank",.046)
    if medical:
        m.block((x,2.712,front-.041),(.777,.778,.069),"cream",front="aid")


def container(m,x,z,w,d,h,office=False):
    m.block((x,h*.5,z),(w,h,d),"rib",.042,top="roof")
    det = m.detail
    for s in SIDES:
        for t in SIDES:
            for y in (.08,h-.08):
                det.rounded((x+s*(w*.5-.04),y,z+t*(d*.5-.05)),(.17,.17,.17),"trim",.02)
        for i in range(int(d/.5)):
            det.block((x+s*(w*.5+.009),h*.5,z-d*.5+.25+i*.5),(.023,h-.35,.06),"armor")
    det.rounded((x,h+.054,z-d*.2),(.9,.133,.7),"alloy",.03)
    for i in range(4):
        det.block((x-.3+i*.2,h+.13,z-d*.2),(.08,.02,.62),"vent")
    # Bend the service drop down the rear instead of through a side window.
    rear=z+d*.5
    a=x-w*.32
    det.block((a,h*.71,rear+.045),(.34,.418,.12),"panel",.025)
    det.tube([(a,h*.68,rear+.09),(a,h*.54,rear+.17),(a,.22,rear+.17),
              (a+.126,.07,rear+.19),(x,.064,rear+.19)],.032,"coal",6)
    for y in (.35,1.23):
        det.block((a,y,rear+.094),(.126,.044,.233),"steel")
    for s in SIDES:
        for t in SIDES:
            m.block((x+s*w*.487,h*.5,z+t*(d*.5-.055)),(.125,h,.13),"armor")
        m.block((x+s*w*.5,h*.811,z),(.055,.239,d-.137),"team")
        for y in (.081,h-.081):
            m.block((x+s*w*.5,y,z),(.113,.159,d),"armor")
        if office:
            for offset in (-.199,.199):
                m.block((x+s*w*.5,h*.546,z+offset*d),(.126,.915,d*.272),"trim")
                m.block((x+s*(w*.5+.056),h*.546,z+offset*d),(.066,.796,d*.243),"glass")
                m.block((x+s*(w*.5+.081),h*.546,z+offset*d),(.057,.831,.062),"steel")
                # Folded rain hoods with gussets at each jamb.
                a,b=x+s*(w*.5+.122),z+offset*d
                det.block((a,h*.546+.526,b),(.274,.044,d*.306),"alloy",rot=rotation(0,0,-s*16))
                for end in SIDES:
                    at=b+end*d*.131
                    det.bar((a-s*.085,h*.546+.31,at),(a+s*.106,h*.546+.489,at),.033,.033,"trim")
                det.block((a-s*.045,h*.546-.463,b),(.153,.059,d*.286),"steel")
        else:
            m.block((x+s*w*.238,h*.5,z-d*.5),(w*.457,h-.177,.098),"panel")
            for a in (.112,.376):
                m.block((x+s*w*a,h*.5,z-d*.5-.068),(.062,h-.095,.063),"steel")
    if office:
        m.block((x,1.041,z-d*.5),(1.093,2.081,.149),"armor",front="panel")
        m.block((x,1.49,z-d*.5-.086),(.783,.751,.058),"visor")
        m.block((x+.39,.944,z-d*.5-.092),(.157,.068,.086),"steel")
        m.block((x,.067,z-d*.5-.309),(1.38,.134,.561),"alloy")
        # A folded drip cap over the entrance and a caged porch light.
        front=z-d*.5
        det.block((x,2.165,front-.214),(1.39,.055,.465),"steel",rot=rotation(-9))
        det.block((x-.741,1.83,front-.053),(.209,.293,.14),"trim",.025)
        det.block((x-.741,1.83,front-.136),(.152,.232,.053),"lamp",.018)
        for j in (-1,0,1):
            det.block((x-.741,1.83+.07*j,front-.17),(.183,.014,.032),"steel")
    else:
        for s in SIDES:
            for a in (.112,.376):
                dx=x+s*w*a
                det.block((dx,.836,z-d*.5-.115),(.124,.194,.073),"trim")
                det.bar((dx,.83,z-d*.5-.163),(dx-s*.215,.76,z-d*.5-.187),.043,.039,"silver")
    m.block((x,h+.008,z+.177*d),(w,.021,.159*d),"team")


MAST_BAYS = 8


def mast_tier(h,i):
    """Height and leg offset at a fractional bay index."""
    t = i/MAST_BAYS
    return .04+t*(h-.04),.529-.336*t


def mast(m,x,z,h,partial=False):
    bottom,foot = mast_tier(h,0)
    top,tip = mast_tier(h,MAST_BAYS)
    for s in SIDES:
        for t in SIDES:
            m.pipe((x+s*foot,bottom,z+t*foot),(x+s*tip,top,z+t*tip),.071,"alloy",.039,n=6)
    for j in range(MAST_BAYS):
        y,a = mast_tier(h,j)
        upper,b = mast_tier(h,j+1)
        for s in SIDES:
            t = (-1)**j*s
            m.bar((x+s*a,y,z-t*a),(x+s*b,upper,z+t*b),.049,.051,"steel")
            m.bar((x+t*a,y,z+s*a),(x-t*b,upper,z+s*b),.049,.051,"steel")
            m.block((x+s*a,y,z),(.065,.061,2*a),"alloy")
            m.block((x,y,z+s*a),(2*a,.061,.065),"alloy")
    if partial:
        return
    # Feed cable is lashed to a tapered leg, with a service loop at the foot.
    def leg(t):
        y,r = mast_tier(h,t*MAST_BAYS)
        return Vector((x-r,y,z-r-.083))
    m.detail.tube([(x-.32,.076,z-.64),leg(.03),leg(.92),(x,h-.36,z)],.036,"coal",6)
    for i in range(1,MAST_BAYS):
        t = i/MAST_BAYS
        m.detail.pipe(leg(t-.006),leg(t+.006),.059,"alloy",n=6)
    for s in SIDES:
        for t in SIDES:
            m.detail.block((x+s*foot,.093,z+t*foot),(.271,.159,.271),"crete",.03)
    m.pipe((x,h-.19,z),(x,h+.128,z),.296,"team",cap="steel",n=10)
    m.pipe((x,h+.105,z),(x,h+1.085,z),.035,"steel",n=6)
    m.bulb((x,h+1.12,z),(.088,.104,.088),"red",8,4)
    for s in SIDES:
        m.bar((x+.227*s,h-.732,z-.25),(x+.227*s,h-.732,z+.25),.08,.074,"steel")
        m.bar((x,h-.732,z),(x+.72*s,h-.732,z),.08,.074,"alloy")
        m.block((x+.713*s,h-.653,z),(.181,1.587,.376),"cream",.061)
        m.block((x+.713*s,h-.381,z),(.191,.266,.39),"team",.061)


def base():
    m,f = site("Command",12,10)
    m.block((0,.024,0),(12,.048,10),"gravel",.656)
    tent(m,f,-.601,.461,5.351,6.614,3.514)
    container(m,4.117,1.419,2.447,5.266,2.563,True)
    skeleton(f,4.117,1.419,2.379,5.177,2.485)
    mast(m,-4.656,2.691,6.916)
    flag(m,2.981,5.491,-3.173,2.249)
    stores(m,-4.39,-2.05,.565)
    stores(m,4.314,-3.445,.649)
    for s in SIDES:
        bags(m,(s*1.943,-4.514),(s*5.487,-4.514),3)
        bags(m,(s*5.629,-4.291),(s*5.629,4.357),2)
    bags(m,(-5.423,4.471),(5.423,4.471),2)
    for i in range(6):
        m.block((-.603,.071,-3.701-.224*i),(1.862,.091,.202),"wood")
    generator(m,-4.9,.4,90)
    # A field noticeboard just outside the tent. Tilt the sheets independently.
    for x in (-2.97,-1.86):
        m.detail.block((x,.916,-3.123),(.086,1.85,.085),"wood")
    m.detail.block((-2.414,1.34,-3.2),(1.41,.896,.087),"plank")
    m.detail.block((-2.414,1.815,-3.24),(1.53,.069,.31),"armor",rot=rotation(-9))
    for i in range(3):
        x=-2.83+i*.414
        m.detail.block((x,1.37,-3.25),(.329,.466,.022),"cream" if i!=1 else "bag",rot=rotation(0,0,i*5-4))
        m.detail.pipe((x,1.563,-3.255),(x,1.563,-3.277),.023,"red",n=6)
        for j in range(4):
            m.detail.block((x,1.46-.068*j,-3.265),(.231-.019*j,.017,.011),"web")
    m.detail.lathe((1.3,.02,-3.6),(1.3,.55,-3.6),[(0,.3),(.1,.3),(.12,.12),(.88,.12),(.9,.3),(1,.3)],"wood",12)
    for s in SIDES:
        a=-.603+s*1.075
        m.detail.pipe((a,0,-4.0),(a,2.3,-4.0),.035,"alloy",n=6)
        m.detail.pipe((a,.03,-4),(a,.18,-4),.122,"trim",tip=.061,n=7)
        m.detail.rounded((a,2.35,-4.08),(.334,.195,.195),"coal",.03)
        m.detail.block((a,2.326,-4.181),(.273,.123,.036),"lamp",.016,rotation(-16))
        m.detail.block((a,2.446,-4.137),(.368,.036,.222),"armor",.016)
        m.detail.tube([(a,2.315,-4.019),(a,2.153,-3.614),(-.601+s*.952,2.184,-2.97)],.018,"coal",5)
    return m


def flysheet(m,x,wall,width,depth,height,posts=False):
    """A shallow ridge between the high wall rail and a lower front beam."""
    front=wall-depth
    half=width*.5
    rise=.253 if posts else .107
    # The middle of each panel sags between the three sloping supports.
    def section(t):
        y=height+rise*t
        dip=.104*4*t*(1-t)
        seam=[(x+u*half,y+h,front+t*(depth+.018))
              for u,h in ((-1,0),(-.5,.085-dip),(0,.214),(.5,.085-dip),(1,0))]
        return seam+[(a,b-.044,c) for a,b,c in reversed(seam)]
    m.sweep([section(t) for t in (0,.25,.5,.75,1)],"canvas")
    m.block((x,height-.076,front),(width,.149,.071),"team")
    m.detail.bar((x,height+.16,front),(x,height+.16+rise,wall),.084,.072,"wood")
    for side in SIDES:
        a=x+side*(half-.042)
        m.bar((a,height-.059,front),(a,height-.059+rise,wall),.086,.085,"alloy")
        m.detail.block((a,height-.079+rise,wall),(.148,.122,.105),"trim")
        m.detail.bar((a,height-.032,front),(x,height+.171,front),.064,.052,"web")
        if posts:
            m.pipe((a,.03,front),(a,height-.093,front),.041,"alloy",n=6)
            m.detail.block((a,.092,front),(.185,.098,.185),"wood")
            m.detail.bar((a,height-.442,front),(a,height+.076,front+.47),.057,.053,"steel")
        else:
            m.bar((a,height-.528,wall),(a,height-.033,front+.379),.069,.061,"steel")


def barracks():
    m,f = site("Barracks",12,9)
    m.block((0,.023,0),(12,.046,9),"gravel",.453)
    for s in SIDES:
        tent(m,f,s*2.942,.511,4.632,7.018,3.311,paired=True)
        flysheet(m,s*2.942,-2.998,2.057,1.065,2.236,posts=True)
        # One or two white dashes distinguish the entrances from the lane.
        for j in ((0,) if s<0 else (-.11,.11)):
            m.detail.block((s*2.942+j,2.16,-4.106),(.121,.105,.021),"white")
        bags(m,(s*.221,-3.792),(s*1.767,-3.792),3)
        bags(m,(s*4.276,-3.792),(s*5.593,-3.792),3)
        drum(m,s*5.594,3.278)
    stores(m,0,3.534,.409)
    for i in range(4):
        m.block((0,.11,i*1.281-1.156),(.931,.164,1.233),"plank")
    return m


def motor_pool():
    m,f = site("MotorPool",14,10,"steel")
    m.block((0,.026,0),(14,.052,10),"gravel",.417)
    for s in SIDES:
        m.block((s*2.538,.063,0),(4.728,.087,9.579),"crete",.122,top="pad")
        m.block((s*4.823,.118,0),(.108,.028,9.344),"amber")
        for x in (1.05,4.026):
            for i in range(4):
                m.detail.block((s*x,.114,-3.68+i*2.06),(.107,.019,1.133),"cream")
        drum(m,5.876*s,-2.135)
        drum(m,6.307*s,-1.613)
        drum(m,5.619*s,-1.426)
        stores(m,5.883*s,3.068,.702)
    for p in (m,f):
        skeleton(p,0,.361,10.311,8.518,5.773,"alloy",3)
        for z in (-3.903,-1.061,1.786,4.615):
            p.block((0,4.147,z),(10.414,.169,.152),"steel")
            p.block((0,4.934,z),(.093,1.59,.104),"alloy")
            for s in SIDES:
                p.bar((s*2.769,4.182,z),(0,5.771,z),.091,.083,"alloy")
                p.block((s*5.156,1.024,z),(.217,2.024,.217),"hazard")
    for s in SIDES:
        rot = rotation(0,0,-s*17.28)
        m.block((s*2.718,5.036,.361),(5.746,.193,9.166),"armor",rot=rot,top="roof")
        m.block((s*2.731,5.144,-2.646),(5.739,.028,1.028),"team",rot=rot)
        m.block((s*5.463,4.012,.361),(.149,.323,9.199),"hull")
        m.block((s*2.591,2.098,4.639),(5.161,4.134,.133),"rib")
        m.block((s*2.589,4.073,-3.987),(2.679,.169,.23),"trim",front="lamp")
    m.block((0,5.86,.361),(.326,.154,9.192),"hull")
    # A raised louvred roof monitor leaves the skylights and team band clear.
    m.block((0,6.007,.946),(1.612,.663,4.445),"rib",front="vent")
    for s in SIDES:
        m.block((s*.808,6.065,.946),(.049,.399,4.28),"vent")
        m.block((s*.456,6.399,.946),(.958,.109,4.746),"armor",rot=rotation(0,0,-s*12),top="roof")
        for i in range(6):
            m.detail.block((s*.845,6.074,-1.188+i*.853),(.078,.463,.072),"steel")
        for i in range(3):
            m.detail.block((s*.852,5.95+i*.122,.946),(.142,.035,4.277),"alloy",rot=rotation(0,0,-s*24))
        m.detail.tube([(s*5.48,4.105,4.69),(s*5.552,3.96,4.69),(s*5.552,.292,4.69),
                       (s*5.70,.141,4.69),(s*5.971,.141,4.69)],.076,"alloy",7)
        m.detail.block((s*5.553,4.145,.361),(.12,.114,9.158),"steel")
    m.detail.block((0,6.501,.946),(.113,.074,4.788),"steel")
    m.block((5.811,.581,.931),(1.132,1.087,2.973),"panel",.036,top="steel")
    for z in (.134,1.02,1.927):
        m.block((5.827,1.277,z),(.694,.372,.562),"cargo",.037)
    m.block((-5.897,1.043,.796),(1.159,2.086,2.576),"armor",.062,top="vent")
    generator(m,5.9,-3.6,0)
    det = m.detail
    # A two-part fall around the travelling sheave, with a forged hook below.
    det.rounded((0,4.0,-1.061),(.436,.3,.25),"hazard",.05)
    det.pipe((0,2.63,-1.16),(0,2.63,-.96),.139,"trim",cap="steel",n=10)
    det.tube([(-.151,3.904,-1.061),(-.151,2.63,-1.061),(-.107,2.523,-1.061),
              (0,2.479,-1.061),(.107,2.523,-1.061),(.151,2.63,-1.061),(.151,3.904,-1.061)],.021,"steel",6)
    det.tube([(0,2.51,-1.061),(0,2.35,-1.061),(-.09,2.29,-1.061),(-.068,2.195,-1.061),
              (.04,2.169,-1.061),(.106,2.222,-1.061),(.117,2.288,-1.061)],
             [.045,.04,.04,.045,.04,.025,.008],"steel",7)
    for s in SIDES:
        det.block((0,2.539,-1.061+s*.118),(.133,.356,.04),"amber",.018)
        det.rounded((s*5.6,1.801,3.6),(.05,1.2,1.8),"plank",.02)
        for z in (2.81,4.409):
            det.bar((s*5.16,4.14,z),(s*5.55,2.32,z),.074,.083,"steel")
            det.block((s*5.55,1.748,z),(.072,1.181,.083),"steel")
        for i in range(5):
            z=3.02+.29*i
            det.block((s*5.65,1.942,z),(.062,.43+i*.067,.043),"alloy")
            det.block((s*5.67,1.579-i*.023,z),(.086,.303,.087),"red" if i<2 else "wood",.021)
        det.block((s*5.714,1.838,3.6),(.072,.107,1.496),"trim")
        for z in (-3.903,-1.061,1.786,4.615):
            det.block((s*5.156,2.05,z),(.25,.05,.25),"steel",.01)
            det.block((s*5.156,4.15,z-.095),(.427,.381,.066),"alloy",.013)
            for y in (4.041,4.26):
                studs(det,(s*5.156-.192,y,z-.124),(s*5.156+.192,y,z-.124),2,.036,axis=(0,0,-1))
        tilt=rotation(0,0,-s*17.28)
        det.block((s*2.75,5.142,1.44),(1.21,.092,3.541),"alloy",rot=tilt)
        for i in range(6):
            det.block((s*2.766,5.189,-.02+i*.584),(1.068,.046,.518),"glass",rot=tilt)
    for j in range(3):
        m.pipe((-5.889,2.078,.299+j*.472),(-5.889,2.327,.299+j*.472),.176,"alloy",cap="night")
    return m


def clinic():
    m,f = site("Clinic",9,7)
    m.block((0,.024,0),(9,.048,7),"gravel",.434)
    tent(m,f,-.71,.329,5.544,5.533,3.419,True)
    flag(m,-3.943,4.369,-2.743,1.506)
    # 1.87 m at ground scale. Keep the linen with the bed at every zoom.
    center = 3.23
    for z in (-2.05,.8):
        m.block((center,.755,z),(.84,.09,2.4),"tarp")
        m.block((center,.812,z+.285),(.83,.046,1.79),"cream",.045)
        m.hull([(.79,.67,.42,.08,center,z-.9),(.86,.75,.51,.1,center,z-.9),
                (1,.58,.33,.08,center,z-.95)],"white")
        for s in SIDES:
            x = center+s*.42
            m.pipe((x,.78,z-1.36),(x,.78,z+1.36),.042,"steel",n=6)
            for end in SIDES:
                m.bar((x,.046,z+end*.81),(x,.76,z-end*.81),.047,.056,"alloy")
                m.detail.pipe((x,.78,z+end*1.19),(x,.78,z+end*1.37),.05,"trim",n=6)
            m.detail.pipe((x-.057,.403,z),(x+.057,.403,z),.057,"alloy",n=6)
            m.detail.block((center,.84,z+.23+s*.55),(.89,.039,.08),"web",.017)
    # A latched carry case beside the step. Leave the markings on the tent.
    x,z = -2.969,-2.974
    m.block((x,.34,z),(1.08,.59,.74),"cream",.055)
    m.detail.block((x,.49,z),(1.1,.04,.76),"trim",.055)
    m.detail.block((x,.66,z),(.42,.06,.12),"web",.028)
    for s in SIDES:
        m.detail.block((x+s*.33,.49,z-.38),(.092,.148,.04),"steel")
    generator(m,3.44,2.84)
    return m


def depot():
    m,f = site("Depot",10,8,"steel")
    grade=.052
    bay=-.845
    for x in (-3.491,bay):
        container(m,x,1.077,2.392,5.073,2.479-grade)
        skeleton(f,x,1.077,2.373,4.976,2.497)
    # A single corrugated loading hood, braced outside the door swing.
    m.block((bay,2.56,-2.26),(2.64,.1,2.04),"alloy",rot=rotation(-4),top="rib")
    m.block((bay,2.5,-1.4),(2.32,.16,.14),"alloy")
    m.block((bay,2.44,-3.29),(2.1,.21,.24),"team")
    for s in SIDES:
        a=bay+s*1.19
        m.block((a,2.44,-3.29),(.28,.21,.24),"alloy",front="hazard")
        m.bar((a,2.506,-1.33),(a,2.37,-3.27),.105,.16,"alloy")
        m.bar((a,1.63,-1.46),(a,2.41,-2.74),.084,.087,"steel")

    # Keep the two strapped loads beside the bay, clear of both doors.
    for z in (-1.126,-2.649):
        stores(m,1.911,z,.901)
    # The bottom hoops sit on a steel tray between two raised lips.
    x,z=3.8,-3.59
    m.block((x,.0085,z),(1.42,.017,.66),"steel")
    for s in SIDES:
        m.block((x,.06,z+s*.345),(1.42,.12,.03),"alloy")
        drum(m,x+s*.34,z)

    # Each tie follows the fabric bladder's actual shoulders. Anchor the tails
    # on the pad, with clearance for the pallets and the inspection cap.
    x,z=2.667,1.477
    bladder=[(0,3.799,3.731,.337),(.35,3.733,3.69,.469),
             (.85,3.089,2.93,.613),(1.045,2.293,2.186,.529)]
    m.hull([(*ring,x,z) for ring in bladder],"tarp")
    top,_,depth,_=bladder[-1]
    for s in SIDES:
        a=x+s*.39
        for end in SIDES:
            path=[(a,y+.016,z+end*(d*.5+.015)) for y,_,d,_ in bladder]
            for low,high in zip(path,path[1:]):
                m.bar(low,high,.107,.044,"web")
            m.block((a,.061,path[0][2]),(.213,.122,.105),"steel")
        m.block((a,top+.016,z),(.107,.044,depth+.06),"web")
    m.pipe((x,top-.025,z),(x,top+.115,z),.259,"alloy",cap="steel")
    m.detail.block((x,top+.139,z),(.31,.063,.064),"trim")
    flag(m,3.239,3.951-grade,3.411,1.592)

    # The skid cable and the short return hose meet at the pump cabinet.
    generator(m,4,-2.16,90)
    m.block((4.5,.41,-.66),(.59,.82,.46),"alloy",.04,top="steel",front="vent")
    m.detail.pipe((4,.3,-1.5),(4,.3,-1.4),.058,"trim",n=8)
    m.detail.pipe((4.47,.32,1.21),(4.714,.32,1.21),.136,"steel",n=9)
    m.detail.pipe((4.5,.32,-.45),(4.5,.32,-.32),.108,"steel",n=8)
    r=.063
    m.detail.tube([(4.68,.32,1.21),(4.82,.32,1.21),(4.89,.32,1.14),(4.89,.32,1.01),
                   (4.89,.32,.88),(4.89,.16,.71),(4.89,r,.51),(4.89,r,.33),(4.89,r,.17),
                   (4.7,r,-.04),(4.5,.24,-.2),(4.5,.32,-.36)],r,"rubber",8)

    # Author the finished installation from its floor. Site and Frame stay
    # at the terrain origin, and the slab meets ConstructionKit.Grade.
    for part in (m,m.detail):
        part.verts=[(x,y+grade,z) for x,y,z in part.verts]
    m.block((0,grade*.5,0),(10,grade,8),"gravel",.307)
    return m


def relay():
    m,f = site("Relay",6,5,"steel")
    gravel=.054
    m.block((0,gravel/2,0),(6,gravel,5),"gravel",.312)
    cx,cz,length=-1.374,.239,3.526
    container(m,cx,cz,2.423,length,2.478,True)
    skeleton(f,cx,cz,2.379,3.427,2.448)
    flysheet(m,cx,cz-length/2,2.08,.83,2.22)

    x,z,height=1.437,.456,8.893
    mast(f,x,z,3.346,partial=True)
    mast(m,x,z,height)
    d=m.detail
    base,w,h,depth=.17,1.942,.337,1.948
    m.block((x,base,z),(w,h,depth),"crete",.187)
    top,left,front=base+h/2,x-w/2,z-depth/2
    cabinet=(1.466,1.766,.767)
    m.block((x,gravel+cabinet[1]/2,front-cabinet[2]/2),cabinet,"panel",.056,front="vent")
    gx,gz=1.49,-1.779
    generator(m,gx,gz)
    d.tube([(left,top-.08,front+.25),(left-.14,gravel+.03,front),
            (left-.14,gravel+.03,gz+.38),(gx-.72,.3,gz),(gx-.64,.3,gz)],.03,"coal",5)

    foot,reach=mast_tier(height,3)
    deck,r=mast_tier(height,4)
    rail,rim=mast_tier(height,4.85)
    span,run,stile=.86,1.18,.24
    mid,outer=x+r+span/2,x+r+span
    ladder=z-run/2-.04
    m.block((mid,deck+.056,z),(span+.1,.112,run),"alloy",.036,top="pad")
    m.block((outer+.03,deck+.08,z),(.067,.152,run-.02),"hazard")
    d.block((x+w/2+.1,(top+gravel)/2,ladder),(.2,top-gravel,.24),"crete",.03)
    # Return each stile to its own corner. Only the back and side have rails.
    for s,end in ((-1,x+rim),(1,outer)):
        edge=z+s*rim
        m.bar((x+reach,foot,z+s*reach),(outer,deck+.04,edge),.08,.08,"steel")
        m.bar((outer,deck,edge),(outer,rail,edge),.068,.068,"steel")
        a=mid+s*stile
        d.tube([(a,top,ladder),(a,rail-.17,ladder),(a,rail,ladder+.1),
                (end,rail,z-rim)],.037,"steel",6)
    for y in (deck+.52,rail):
        m.bar((x+rim,y,z+rim),(outer,y,z+rim),.054,.054,"steel")
        m.bar((outer,y,z-rim),(outer,y,z+rim),.054,.054,"steel")
    for i in range(1,15):
        d.block((mid,top+(deck-top)*i/15,ladder),(2*stile,.051,.067),"steel")

    mount,arm=mast_tier(height,5)
    high,radius=mast_tier(height,6)
    for s in SIDES:
        anchor=(x+s*1.35,gravel+.08,-s*2.16)
        m.block(anchor,(.24,.16,.24),"crete",.04)
        m.pipe((x+s*radius,high,z-s*radius),anchor,.021,"steel",n=5)
        def dish(a=0,b=0,c=0):
            return (x+a,mount+b,z+s*c)
        m.pipe(dish(c=arm),dish(c=.65),.104,"alloy",n=8)
        m.lathe(dish(c=.51),dish(c=.951),[(0,.148),(.47,.428),(.88,.545),
                (.94,.54),(.58,.396),(.34,.063)],"cream",16,top="steel")
        for dx,dy in ((0,.49),(.425,-.245),(-.425,-.245)):
            d.pipe(dish(dx,dy,.855),dish(c=1.222),.017,"steel",n=5)
        d.pipe(dish(c=1.174),dish(c=1.279),.063,"trim",n=7)
    return m


def watchtower():
    # Walking surface is the top of the deck planks, 4.60 m, with headroom under the eave.
    m,f = site("Watchtower",3,3)
    for p in (m,f):
        for s in SIDES:
            for t in SIDES:
                x,z = s*1.134,t*1.134
                p.block((x,.193,z),(.414,.386,.417),"crete",.039)
                p.block((x,2.287,z),(.214,4.314,.214),"wood")
            for y,rise in ((.35,1.90),(2.25,2.15)):
                p.bar((s*1.123,y,-1.124),(s*1.123,y+rise,1.124),.119,.146,"log")
                p.bar((-1.124,y,s*1.123),(1.124,y+rise,s*1.123),.119,.138,"log")
                p.block((s*1.148,y+rise,0),(.202,.192,2.777),"wood")
                p.block((0,y+rise,s*1.148),(2.777,.192,.202),"wood")
        for i in range(10):
            p.block((i*.278-1.251,4.522,0),(.266,.156,2.797),"plank")
    for s in SIDES:
        for t in SIDES:
            m.block((s*1.164,5.710,t*1.164),(.116,2.219,.116),"log")
        bags(m,(s*1.151,-1.138),(s*1.151,1.161),3,4.602)
        bags(m,(s*.414,-1.151),(s*.907,-1.151),3,4.602)
        m.block((s*.291,2.30,-1.378),(.064,4.60,.097),"steel")
        m.block((0,4.294,s*1.357),(2.743,.30,.126),"team")
    bags(m,(-.907,1.151),(.907,1.151),3,4.602)
    for j in range(15):
        m.block((0,.32+j*.283,-1.414),(.647,.048,.054),"steel")
    m.hull([(6.681,3,3,.063,0,0),(6.769,3,3,.063,0,0),(7.245,.536,2.712,.081,0,0)],
           "roof","armor")
    m.block((0,7.266,0),(.523,.061,2.753),"team")
    det = m.detail
    for x in (-1.2,-.4,.4,1.2):
        det.rounded((x,6.78,0),(.08,.06,3.05),"wood",.015,rotation(0,0,0))
    det.rounded((1.2,6.4,-1.25),(.28,.2,.25),"coal",.04,top="lamp")
    det.pipe((-1.1,6.8,1.1),(-1.1,8.1,1.1),.015,"coal",.008,n=5)
    for s in SIDES:
        det.rounded((s*.3,2.3,-1.44),(.02,4.6,.05),"steel",.008)
    return m


def bunker():
    m,f = site("Bunker",5,4,"bag")
    soffit,slab,roof = .923,1.09,1.217
    for s in SIDES:
        f.block((s*1.809,.503,0),(.168,1.006,3.187),"wood")
        for z in (-1.355,0,1.355):
            f.block((s*1.688,.568,z),(.176,1.136,.173),"log")
            f.bar((s*1.688,.472,z),(s*1.147,1.026,z),.126,.128,"wood")
        # The inner posts frame the open doorway all the way down to the sill.
        m.block((s*.62,soffit/2,-1.56),(.16,soffit,.46),"log")
        m.block((s*1.779,.789,-1.478),(.161,.30,.421),"log")
        m.block((s*1.207,.789,-1.356),(1.241,.271,.441),"night")
        m.hull([(0,1.24,.62,.05,s*1.2,-1.44),
                (.664,1.24,.62,.28 if s>0 else .05,s*1.2,-1.44)],"crete")
        m.hull([(0,1.239,3.717,.281,s*1.853,.03),(1.121,.527,3.222,.188,s*1.885,.03)],"earth","sod")
        bags(m,(s*.7,-1.71),(s*1.781,-1.71),2,length=.68)
    for j in range(10):
        z = -1.564+j*.347
        f.pipe((-1.888,1.04,z),(1.888,1.04,z),.166,"log",n=8)
    m.block((0,.018,.096),(3.236,.036,2.462),"night")
    m.block((0,.04,-1.5),(1.12,.08,.90),"wood",.04,top="plank")

    # Only the exposed lintel remains once the frame gives way to the slab.
    m.pipe((-1.95,1.04,-1.70),(1.95,1.04,-1.70),.14,"log",cap="plank",n=10)
    m.block((0,(soffit+slab)/2,.09),(4.058,slab-soffit,3.42),"crete",.104)
    # Pull back the turf and expose the earth above the worn concrete shoulder.
    m.hull([(slab-.02,4.2,3.38,.28,0,.1),(1.15,3.99,3.23,.33,0,.1),
            (roof,3.15,2.63,.48,-.12,.1)],"earth","sod",side={(1,i):"sod" for i in range(2,8)})
    bags(m,(-1.91,-1.61),(.44,-1.66),1,1.16,.14)
    bags(m,(-1.95,1.61),(1.94,1.66),1,1.12,.17)
    for s in SIDES:
        bags(m,(s*1.82,-1.32),(s*1.91,1.34),1,1.13,.15)
    m.block((0,roof+.01,0),(1.021,.036,.772),"team",.027,top="band")

    # Return the field wall behind each frame. The dark face is part of the wall.
    half,back,face = 1.75,1.245,1.795
    slit,jamb,recess = .78,.32,1.68
    low,high = slit-.10,slit+.10
    for bottom,top in ((0,low),(high,soffit)):
        m.block((0,(bottom+top)/2,(back+face)/2),(2*half,top-bottom,face-back),"earth")
    rim = [(-half,back),(half,back),(half,face)]
    shade = {}
    for x in (1.05,0,-1.05):
        shade[0,len(rim)+1] = "night"
        rim.extend([(x+jamb,face),(x+jamb,recess),(x-jamb,recess),(x-jamb,face)])
        m.block((x,slit+.12,1.75),(.70,.055,.18),"log")
        m.block((x,slit-.12,1.75),(.70,.055,.18),"wood")
        for s in SIDES:
            m.block((x+s*jamb,slit,1.75),(.055,high-low,.15),"log")
    rim.append((-half,face))
    m.sweep([[(x,y,z) for x,z in rim] for y in (low,high)],"earth",side=shade)
    m.block((0,.99,1.80),(2.2,.07,.06),"team")
    m.detail.lathe((1.2,roof-.01,.6),(1.2,1.95,.6),
                   [(0,.13),(.08,.07),(.86,.07),(.86,.14),(.95,.14),(1,.02)],
                   "steel",8,side={(1,i):"alloy" for i in range(8)},smooth=False)
    return m


def id_band(m,run,position=.5):
    """Drape one strip over the crown and both shoulders of this run."""
    import bmesh  # Available once mesh.py has loaded bpy.

    start,end,along,across,face_range = run
    center = start.lerp(end,position)
    width,drop = .369,.371
    gap,thickness = .004,.024
    half = along*(width/2)

    # Cut a copy of the export triangles. A bulge can cross a ribbon edge
    # even when none of its vertices lie inside the strip.
    cloth = bmesh.new()
    faces = m.faces[face_range]
    verts = {i:cloth.verts.new(m.verts[i]) for i in set().union(*faces)}
    for face in faces:
        cloth.faces.new([verts[i] for i in face])
    cloth.normal_update()  # Match the exporter's triangulation of the uneven caps.
    bmesh.ops.triangulate(cloth,faces=cloth.faces)

    def trim(point,normal):
        bmesh.ops.bisect_plane(cloth,geom=[*cloth.verts,*cloth.edges,*cloth.faces],
                               plane_co=point,plane_no=normal,clear_outer=True,dist=0)
    for s in SIDES:
        p = center+half*s
        trim((p.x,0,p.y),(s*along.x,0,s*along.y))
    crown = max(v.co.y for v in cloth.verts)
    hem = crown+gap+thickness-drop
    trim((0,hem,0),(0,-1,0))
    support = [((v.co.xz-center).dot(across),v.co.y) for v in cloth.verts]
    cloth.free()

    def edge(x,y):
        p = center+across*x
        return [(p.x-half.x,y,p.y-half.y),(p.x+half.x,y,p.y+half.y)]

    def flap(s):
        side = max(s*x for x,y in support)
        shoulder = max(s*x+y for x,y in support)
        # Offset the three tangent planes equally, including the 45° fold.
        def profile(offset):
            x,y = side+offset,crown+offset
            diagonal = shoulder+sqrt(2)*offset
            return [edge(s*x,hem),edge(s*x,diagonal-x),edge(s*(diagonal-y),y)]
        return [outer+inner[::-1] for outer,inner in zip(profile(gap+thickness),profile(gap))]
    m.sweep(flap(-1)+flap(1)[::-1],"team")


def nest():
    m,f = site("MGNest",3.5,3.5,"bag")
    m.block((0,.024,0),(3.421,.048,3.416),"earth",.879)
    def rim(i):
        angle = (i-4)*.599
        return (1.491*sin(angle),1.491*cos(angle))
    runs = []
    for j in range(8):
        a,b = rim(j),rim(j+1)
        runs.append(bags(m,a,b,4,height=.271))
        f.block((a[0],.452,a[1]),(.074,.904,.074),"log")
        f.bar((a[0],.643,a[1]),(b[0],.643,b[1]),.079,.071,"wood")
    f.block((b[0],.452,b[1]),(.074,.904,.074),"log")
    # Tripod and barrel face the closed parapet (+Z). The horseshoe stays open at -Z.
    for x,z in ((-.597,-.338),(.597,-.338),(0,.938)):
        m.pipe((x,.06,z),(0,.998,.229),.061,"alloy",n=7)
    m.pipe((0,.944,.229),(0,1.228,.229),.115,"alloy",cap="armor")
    m.block((0,1.296,.257),(.211,.253,.83),"trim",.027,top="steel")
    m.block((-.256,1.233,.272),(.284,.337,.426),"armor",.026,top="team")
    m.pipe((0,1.295,.627),(0,1.295,1.109),.088,"alloy",.065,n=8)
    m.pipe((0,1.295,1.103),(0,1.295,1.749),.043,"coal",n=8)
    for s in SIDES:
        m.block((s*.151,1.264,-.188),(.062,.262,.069),"wood")
    for run in (runs[0],runs[-1]):
        id_band(m,run)
    # The firing point stays at the muzzle when detail disappears.
    m.lathe((0,1.295,1.749),(0,1.295,1.85),[(0,.05),(.2,.058),(1,.058)],"coal",8,smooth=False)
    det = m.detail
    det.tube([(0,1.33,1.1),(0,1.42,1.2),(0,1.42,1.5),(0,1.32,1.6)],.012,"coal",5)
    for i in range(3):
        det.rounded((.6+i*.12,.17,-.3+i*.05),(.1,.18,.28),"olive",.02,rotation(0,i*12))
    det.rounded((-.55,.12,-.45),(.3,.12,.2),"crate",.02,rotation(0,25))
    return m


SANDBAGS = ROOT / "Art" / "Sandbags.blend"


class SandbagWall(FieldModel):
    def export(self, material):
        # Keep the reviewed diagonal splits. Blender retriangulates the compressed bags on export.
        source = SANDBAGS.read_bytes()
        revision = sha256(source).digest()
        for part in self.parts:
            if part.library_digest != revision:
                raise ValueError(f"{SANDBAGS} changed while loading {part.name}. Restart the bake.")
        target = MODELS / f"{self.name}.fbx"
        reviewed = "de5a4ff0a0883e2121ff884764bc7da345e90d2e8c6de656eb241b4e166d83d0"
        if (not target.is_file() or sha256(source+target.read_bytes()).hexdigest() != reviewed
                or not all((MODELS / f"{self.atlas.name}{s}.png").is_file() for s in (*LIVERIES, "_Normal"))):
            return super().export(material)

        group = bpy.data.collections.new(self.name)
        bpy.context.scene.collection.children.link(group)
        for part in self.parts:
            part.object(material,group)
        bpy.context.view_layer.update()
        return group


def sandbags():
    m = SandbagWall(SANDBAGS.stem,ATLAS)
    for part in (m,m.detail):
        # Wall and ties can be queued across a save. Read each without the name-only cache.
        part.library_digest = sha256(SANDBAGS.read_bytes()).digest()
        part.fit(authored.__wrapped__(m.name,part.name),(0,0,0),(1,1,1))
        if not all(abs(x)<=.228 and 0<=y<=1.15 and abs(z)<=1 for x,y,z in part.verts):
            raise ValueError(f"{part.name} exceeds the wall segment used by ShotPath")
    return m


# Light mortar laid for firing: elevation, the tube's length and the
# height of the breech ball in the baseplate socket.
MORTAR_ELEVATION, MORTAR_LENGTH, MORTAR_BREECH = 65, 1.0, .072


def mortar():
    """A light 60 mm mortar in action, muzzle toward -Z. The origin is the
    ground under the baseplate centre, where the breech ball sits."""
    m = FieldModel("MortarTube",ATLAS)
    det = m.detail
    a = radians(MORTAR_ELEVATION)
    breech = Vector((0, MORTAR_BREECH, 0))
    axis = Vector((0, sin(a), -cos(a)))
    def at(t):
        return breech+axis*(MORTAR_LENGTH*t)

    # Round baseplate, its rim and the raised socket for the breech ball.
    m.lathe((0,0,0),(0,.046,0),[(0,.235),(.35,.235),(.7,.215),(1,.196)],"armor",18,top="hull",smooth=False)
    m.lathe((0,.046,0),(0,.09,0),[(0,.072),(1,.058)],"steel",10,top="coal",smooth=False)
    for i in range(6):
        u = 2*pi*i/6+pi/6
        det.bar((.075*cos(u),.049,.075*sin(u)),(.2*cos(u),.049,.2*sin(u)),.024,.022,"armor")
    det.tube([(-.07,.05,.2),(-.06,.1,.236),(.06,.1,.236),(.07,.05,.2)],.011,"alloy",5)

    # Tube: breech cap, finned breech third, plain barrel, muzzle ring and bore.
    m.lathe(at(0),at(1),[(0,.044),(.045,.05),(.065,.043),(.34,.043),(.36,.037),
                         (.95,.037),(.962,.042),(1,.041)],"armor",12,top="night")
    m.bulb(breech,(.046,.046,.046),"steel",8,4)
    for i in range(9):
        t = .085+i*.029
        det.pipe(at(t),at(t+.011),.052,"alloy",n=12)
    m.pipe(at(.71),at(.75),.039,"team",n=12)
    # Collar on the tube and the carrying handle above it.
    collar = at(.6)
    m.pipe(at(.57),at(.63),.051,"hull",n=12)
    det.tube([at(.47)+Vector((0,.032,.068)),at(.5)+Vector((0,.06,.112)),
              at(.6)+Vector((0,.06,.112)),at(.63)+Vector((0,.032,.068))],.011,"coal",5)

    # Bipod: yoke and traverse under the collar, two shock absorbers back to
    # the collar, the elevating column and two splayed legs.
    traverse = collar+Vector((0,-.084,-.09))
    m.pipe(traverse+Vector((-.135,0,0)),traverse+Vector((.135,0,0)),.024,"alloy",n=8)
    for s in SIDES:
        m.pipe(traverse+Vector((s*.058,.01,.012)),collar+Vector((s*.05,-.012,.04)),.019,"hull",n=8)
    foot = traverse+Vector((0,-.25,-.07))
    m.pipe(traverse,foot,.026,"hull",n=8)
    m.pipe(traverse+Vector((0,-.04,-.011)),traverse+Vector((0,-.17,-.048)),.034,"alloy",n=8)
    for s in SIDES:
        end = Vector((s*.34,.012,-.68))
        m.pipe(foot,end,.019,"hull",n=7)
        m.block(end+Vector((0,.002,0)),(.075,.024,.075),"coal",.012)
        det.lathe(foot.lerp(end,.08),foot.lerp(end,.22),[(0,.026),(1,.024)],"alloy",8)
    det.tube([foot.lerp(Vector((-.34,.012,-.68)),.47),Vector((0,foot.y*.45,foot.z-.115)),
              foot.lerp(Vector((.34,.012,-.68)),.47)],.007,"coal",4)
    # Hand cranks: elevation under the column head, traverse on the right.
    crank = traverse+Vector((0,-.17,-.048))
    det.bar(crank,crank+Vector((.1,-.01,.035)),.012,.012,"steel")
    det.pipe(crank+Vector((.1,-.01,.035)),crank+Vector((.1,.045,.035)),.011,"coal",n=6)
    det.bar(traverse+Vector((.135,0,0)),traverse+Vector((.16,-.05,.03)),.012,.012,"steel")
    det.pipe(traverse+Vector((.16,-.05,.03)),traverse+Vector((.2,-.05,.03)),.011,"coal",n=6)
    # Optical sight on the left of the yoke, eyepiece toward the crew.
    sight = traverse+Vector((-.165,.085,.028))
    m.bar(traverse+Vector((-.135,0,0)),sight,.026,.02,"alloy")
    m.rounded(sight,(.05,.085,.1),"coal",.012)
    m.pipe(sight+Vector((0,.025,.04)),sight+Vector((0,.05,.1)),.019,"coal",cap="glass",n=8)
    det.pipe(sight+Vector((0,.025,-.05)),sight+Vector((0,.025,-.07)),.022,"coal",cap="glass",n=8)
    det.block(sight+Vector((.028,.02,0)),(.006,.022,.04),"glass")

    # Closed round containers laid beside the weapon, two down and one on top.
    for x,y,z,turn in ((.47,.047,.06,3),(.575,.047,.09,-2),(.522,.134,.07,1)):
        u = Vector((sin(radians(turn)),0,cos(radians(turn))))*.22
        c = Vector((x,y,z))
        m.lathe(c-u,c+u,[(0,.043),(.04,.047),(.96,.047),(1,.043)],"coal",8,top="olive")
        m.pipe(c-u*.18,c+u*.18,.049,"olive",n=8)
        det.pipe(c-u*1.02,c-u,.036,"steel",cap="olive",n=8)
    return m


def wire():
    """A continuous coil and three evenly spaced pairs of pickets per 4 m repeat."""
    m = FieldModel("Wire",ATLAS)
    det = m.detail
    posts = (-4/3,0,4/3)
    for s in SIDES:
        for z in posts:
            m.bar((s*.47,-.05,z),(s*.45,.96,z),.06,.075,"rust")
            m.block((s*.45,.975,z),(.09,.16,.11),"team",.012)
        x = s*.405
        for y in (.32,.6):
            m.tube([(x,y,-2),(x,y,2)],.014,"steel",5)
            for z in posts:
                det.lathe((x,y,z-.045),(x,y,z+.045),[(0,.043),(1,.043)],"alloy",6)

    # Centre a straight facet across the join. A radial rim keeps the same
    # orientation every turn, including where the next copy starts.
    loops, samples = 12, 16
    rim = [(.02*u,.02*v) for u,v in circle(5)]
    rings = []
    for i in range(loops*samples):
        a = 2*pi*(i+.5)/samples
        radial = Vector((cos(a),sin(a),0))
        z = -2+4*(i+.5)/(loops*samples)+.06*sin(a)
        center = Vector((0,.46,z))+radial*(.44*(1-.06*cos(2*a)))
        rings.append([center+radial*u+Vector((0,0,v)) for u,v in rim])
        if i % samples == 3:
            for t in SIDES:
                offset = radial*.04+Vector((0,0,t*.04))
                det.pipe(center-offset,center+offset,.011,"alloy",n=3)

    # Cut the shared facet once at the repeat plane so both rims meet exactly.
    step = Vector((0,0,4))
    seam = [a.lerp(b+step,(2-a.z)/(b.z+4-a.z)) for a,b in zip(rings[-1],rings[0])]
    first = len(m.faces)
    m.sweep([[v-step for v in seam],*rings,seam],"steel",wrap=True)
    m.smooth.extend(range(first+1,len(m.faces)-1))
    return m


def tank_traps():
    """Two silhouettes per segment, each resting on three points at both zoom levels."""
    m = FieldModel("TankTraps",ATLAS)
    det = m.detail
    # Sweep one folded profile. Rotating it about Y preserves the lowest corner.
    end = Vector((.61,.72,0))
    normal = Vector((-end.y,end.x,0)).normalized()
    profile = [Vector((0,0,w))+normal*h for w,h in (
        (-.09,.045),(0,-.045),(.09,.045),(.075,.06),(0,-.015),(-.075,.06))]
    rings = [[end*t+p for p in profile] for t in (-1,.8,1)]
    height = -min(p.y for p in rings[0])
    paint = {(1,i):"team" for i in range(len(profile))}
    paint[0,2] = paint[0,5] = "steel"
    radius = .21
    flat = radius*cos(pi/6)
    for z in SIDES:
        center = Vector((0,height,z))
        yaw = z*15
        for i in range(3):
            turn = rotation(0,yaw+120*i)
            m.sweep([[center+turn @ p for p in ring] for ring in rings],"alloy","rust",paint)
            # The six highlights sit on the exposed facets between the arms.
            for sign in SIDES:
                side = turn @ Vector((0,0,sign))
                det.pipe(center+side*(flat-.003),center+side*(flat+.023),.038,"steel",n=6)
        rim = Vector((0,.13,0))
        det.lathe(center-rim,center+rim,[(0,.18),(.11,radius),(.89,radius),(1,.18)],
                  "alloy",6,top="steel",smooth=False,phase=radians(-yaw))
    return m


def trench():
    # Unit length, laid end to end. The deck and wall panels sit below grade.
    m = FieldModel("Cut",ATLAS)
    for i in range(5):
        m.block((0, -1.012+(i % 2)*.011, i*.2-.4), (1.277, .132, .185), "wood" if i % 2 else "plank")
    for side in (-1, 1):
        for i in range(4):
            m.block((side*(.681+i*.082), -.892+i*.269, 0), (.115, .25, 1), "log" if i % 2 else "wood")
        m.block((side*.707, -.459, -.186), (.101, 1.233, .11), "alloy", 0, rotation(0, 0, -side*16))
        for z in (-.238, .24):
            m.bulb((side*1.395, .206, z), (.411, .171, .32), "bag" if z > 0 else "canvas",
                   7, 4, rotation(0, side*(11 if z < 0 else -11)))
    return m


def supply_yard():
    m = FieldModel("Stores",ATLAS)
    stores(m,0,0)
    # A cinched canvas roll fills the free half of the pallet.
    m.lathe((.738,1.192,-.584),(.738,1.192,.584),
            [(0,.227),(.053,.31),(.231,.286),(.511,.307),(.761,.283),(.951,.302),(1,.239)],
            "canvasroll",12,top="tarp")
    for s in SIDES:
        m.pipe((.738,1.192,s*.311-.041),(.738,1.192,s*.311+.041),.299,"web",n=12)
        m.detail.block((.738,1.488,s*.311),(.119,.054,.108),"silver",.012)
        m.detail.pipe((.738,1.192,s*.58),(.738,1.192,s*.593),.166,"tarp",cap="web",n=10)
        m.detail.pipe((.738,1.192,s*.588),(.738,1.192,s*.612),.119,"canvas",n=10)
    for i in range(3):
        x = 1.59+i*.633
        m.pipe((x,-.04,.16),(x,.946,.16),.301,"armor",cap="alloy",n=18)
        m.pipe((x,.504,.16),(x,.661,.16),.305,"team",cap="armor",n=18)
        for y in (.16,.428,.769):
            m.pipe((x,y,.16),(x,y+.038,.16),.316,"trim",n=18)
        m.detail.pipe((x,.945,.16),(x,.969,.16),.281,"steel",cap="armor",n=14)
        a=.128*cos(i*2.4)
        z=.16+.128*sin(i*2.4)
        m.detail.pipe((x+a,.968,z),(x+a,1.01,z),.052,"alloy",n=6)
    for j in range(2):
        for i in range(6):
            m.bulb((-1.836,.145+j*.243,-1.268+i*.491+j*.161),
                   (.218,.147,.351),"bag",9,4,rotation(0,i*6))
    return m


def works():
    m = FieldModel("Frame",ATLAS)
    for x in (-2.38,2.38):
        for z in (-2.23,0,2.23):
            m.block((x,.183,z),(.46,.481,.46),"crete")
            m.block((x,1.59,z),(.147,2.795,.152),"wood")
            m.bar((x,2.96,z),(0,3.641,z),.141,.142,"log")
            m.bar((x,2.56,z),(0,3.591,z),.08,.09,"wood")
        m.block((x,2.54,0),(.185,.134,4.75),"wood")
        m.block((x,2.54,-1.521),(.19,.143,.849),"team")
        m.bar((x,.41,-2.21),(x,2.47,-.277),.14,.106,"log")
        m.block((x*.62,.387,-1.5),(1.04,.156,.82),"plank")
        m.block((x*.62,.541,-1.5),(1.04,.156,.82),"plank",rot=rotation(0,x*1.7))
    m.block((0,.163,0),(4.72,.301,4.381),"plank")
    m.block((0,3.629,0),(.17,.16,4.75),"wood")
    # Partial decking leaves the roof trusses open at the front.
    for i in range(6):
        m.block((-1.19,3.394,.22+i*.353),(2.606,.085,.329),"plank",rot=rotation(0,0,16))
    for i in range(3):
        m.block((.651+i*.691,3.543-i*.197,1.126),(.116,.097,2.399),"wood",rot=rotation(0,0,-16))
    for x in (-2.29,-1.776):
        m.bar((x,.282,-1.09),(x,3.327,-.026),.067,.083,"wood")
    for i in range(10):
        m.block((-2.033,.59+i*.291,-.982+i*.102),(.587,.057,.087),"log")
    return m


def bunkhouse():
    m,frame=site("Bunkhouse",9,6)
    detail=m.detail
    floor,head=.325,2.51
    wall,end,jamb=4.195,2.74,1.19
    bay,entry,landing=2.13,2.12,2.6

    # Inside the same two construction bays, recess one shared entry. The
    # shallower notch in the slab leaves a landing above the first tread.
    def perimeter(x,z,recess,y):
        rim=[(-x,-z),(-jamb,-z),(-jamb,-recess),(jamb,-recess),(jamb,-z),(x,-z),
             (x,0),(x,z),(jamb,z),(-jamb,z),(-x,z),(-x,0)]
        return [(a,y,b) for a,b in rim]

    m.sweep([perimeter(4.35,2.85,landing,y) for y in (-.025,floor)],"crete")
    walls=[perimeter(wall,end,entry,y) for y in (floor,floor+.033,head)]
    m.sweep(walls,"rib",side={(0,i):"trim" for i in range(len(walls[0]))})
    m.block((0,floor/4,-(3+landing)/2),(2*jamb,floor/2,3-landing),"crete")

    # The gables meet the same pitch as the sheet, including over the porch.
    # Paint a course of the roof itself so the band survives at field zoom.
    span,eave,ridge=4.49,2.53,3.01
    pitch=(ridge-eave)/span
    shoulder=ridge-wall*pitch
    gable=[(-wall,head),(-wall,shoulder),(0,ridge),(wall,shoulder),(wall,head)]
    m.sweep([[(x,y,z) for x,y in gable] for z in (-end,end)],"armor")
    fold=[(-span,eave-.07),(-span,eave+.07),(0,ridge+.07),
          (span,eave+.07),(span,eave-.07),(0,ridge-.07)]
    sheets=("steel","roof","team","roof","roof","steel")
    m.sweep([[(x,y,z) for x,y in fold] for z in (-3,-2.9,-1.44,-.74,1.08,2.9,3)],"alloy",
            side={(i,edge):tile for i,tile in enumerate(sheets) for edge in (1,2)})
    m.hull([(ridge+.04,.36,5.98,0,0,0),(ridge+.11,.19,5.98,0,0,0)],"steel")

    # Keep the study's lantern seat free. One low, hooded air outlet
    # stands on flashing cut to the slope of the rear sheet.
    x,z=2.68,1.79
    y=ridge-x*pitch+.07
    m.block((x,y,z),(1.28,.065,.97),"steel",.08,rotation(0,0,-degrees(atan2(pitch,1))))
    m.block((x,y+.105,z),(1.02,.37,.76),"alloy",.05)
    m.block((x,y+.36,z),(.96,.23,.7),"louver")
    m.hull([(y+.46,1.26,.96,.06,x,z),(y+.53,1.26,.96,.06,x,z),
            (y+.62,.98,.7,.04,x,z)],"armor",top="steel")
    for h in (.335,.41):
        detail.block((x,y+h,z),(1.051,.019,.788),"steel",.036)
    for s in SIDES:
        for t in SIDES:
            detail.block((x+s*.47,y+.36,z+t*.34),(.055,.24,.055),"steel")

    def window(x,z,turn,height=1.56):
        # Set the glazing behind the sash and folded rain hood.
        rot=rotation(0,turn)
        def at(u,v,out):
            return Vector((x,height,z))+rot @ Vector((u,v,-out))
        m.block(at(0,0,.026),(1.6,.935,.083),"trim",rot=rot)
        m.block(at(0,0,.071),(1.43,.801,.054),"glass",rot=rot)
        for edge in (-.72,0,.72):
            m.block(at(edge,0,.096),(.062,.79,.078),"cream",rot=rot)
        for edge in (-.399,.399):
            m.block(at(0,edge,.099),(1.51,.058,.091),"cream",rot=rot)
        m.block(at(0,.501,.115),(1.74,.057,.272),"armor",rot=rot @ rotation(-14))
        detail.block(at(0,-.449,.095),(1.68,.065,.21),"steel",rot=rot)
        for edge in (-.743,.743):
            detail.bar(at(edge,.286,.049),at(edge,.442,.212),.032,.032,"alloy")

    for s in SIDES:
        skeleton(frame,s*bay,0,4,5.41,2.52)
        window(s*bay,-end,0)
        window(s*bay,end,180,1.72)
        for t in SIDES:
            window(s*wall,t*end/2,-s*90)
            m.block((s*wall,(floor+head)/2,t*end),(.133,head-floor,.133),"armor")
            m.block((s*jamb,(floor+head)/2,t*end),(.122,head-floor,.126),"armor")
        m.block((s*wall,(floor+head)/2,0),(.108,head-floor,.105),"armor")
        m.block((0,2.677,s*(end+.035)),(1.36,.246,.098),"team" if s>0 else "steel")
        m.block((0,2.678,s*(end+.087)),(.92,.168,.045),"louver")
        # Collect runoff below the edge and drop it at the rear post.
        a=s*(span-.065)
        detail.block((a,eave-.116,0),(.139,.111,5.98),"steel")
        detail.tube([(a,eave-.12,2.61),(s*4.29,2.2,2.61),(s*4.29,.54,2.61),
                     (s*4.445,.43,2.61)],.052,"alloy",7)
        for h in (.71,2.03):
            detail.block((s*4.26,h,2.61),(.191,.045,.126),"steel")

    # A glazed door with one narrow sidelight and a porch lamp.
    m.block((0,floor+1.045,-entry-.031),(2.04,2.09,.091),"trim")
    m.block((.34,floor+1.015,-entry-.089),(1.22,2.03,.072),"wood")
    m.block((.34,1.764,-entry-.133),(.873,.719,.051),"cream")
    m.block((.34,1.764,-entry-.162),(.758,.604,.038),"glass")
    m.block((-.641,1.56,-entry-.094),(.536,1.14,.073),"glass")
    m.block((0,head-.1,-(entry+3)/2),(2*jamb,.2,3-entry),"team")
    detail.block((.34,.499,-entry-.131),(1.16,.25,.03),"alloy")
    detail.block((-.134,1.273,-entry-.16),(.105,.211,.081),"trim")
    detail.block((-.066,1.3,-entry-.215),(.235,.044,.047),"silver")
    for y in (1.36,1.76):
        detail.block((-.641,y,-entry-.143),(.541,.048,.046),"steel")
    detail.block((.05-jamb,2.079,-end-.084),(.215,.326,.114),"trim",.025)
    detail.rounded((.05-jamb,2.079,-end-.154),(.161,.238,.125),"lamp",.028)
    detail.block((0,floor+.013,-landing+.042),(2*jamb,.026,.102),"steel")

    # Run the service drop down the solid bay, clear of the rear sills.
    detail.block((.71,1.43,end+.062),(.43,.563,.16),"alloy",.031)
    detail.block((.71,1.43,end+.15),(.372,.497,.047),"panel")
    detail.tube([(.71,1.23,end+.091),(.71,.574,end+.091),(.71,.493,end-.04)],.037,"trim")

    # A blanket airing over the rear sill, with a woven stripe near the hem.
    for a in (-2.66,-1.76):
        detail.bar((a,1.122,end),(a,1.261,2.927),.048,.048,"steel")
    cloth=[(2.82,1.367),(2.963,1.33),(2.981,1.248),(2.945,.874),(2.943,.801),
           (2.939,.689),(2.898,.689),(2.921,1.238),(2.896,1.286),(2.82,1.305)]
    folds=[(-1.842,.016,0),(-2.006,-.017,.014),(-2.26,-.033,-.021),(-2.576,0,.008)]
    detail.sweep([[(a,h+drop,b+bow) for b,h in cloth] for a,drop,bow in folds],"bag",
                 side={(i,3):"web" for i in range(len(folds)-1)})
    return m


def conversion_mark(name):
    # Keep the loads opposite the broken roof corner. Raise them to the
    # footing tops so they stay visible where the street climbs past the door.
    m=FieldModel(name+"Sign",ATLAS)
    grade=.34
    lift=grade-.014 if name=="Relay" else grade  # Seat the mast's foot plates.
    width,depth={"Relay":(1.4,1.4),"Depot":(1.28,.8)}.get(name,(.9,.8))
    x,z=-1.66-width/2,-1.54-depth/2
    if name=="Clinic":
        for i in range(2):
            m.block((x,.16+i*.4,z),(.77,.32,.62),"cream",.058)
            m.block((x,.36+i*.4,z),(.8,.08,.65),"team")
    elif name=="Relay":
        mast(m,x,z,6.2-lift)
    elif name=="Depot":
        stores(m,x,z,.48)
    else:
        for i in range(3):
            m.block((x,.145+i*.29,z),(.72,.29,.57),"bag",.09)
    for part in m.parts:
        part.verts=[(a,b+lift,c) for a,b,c in part.verts]

    # The ground drops over 3 m at the outer corner on the steepest lots.
    m.block((x,grade-1.8,z),(width,3.6,depth),"crete")
    # Stand beyond the porch and its sandbags, astride the widest hangar door.
    for side in SIDES:
        x=side*1.5
        m.block((x,grade-1.12,-1.7),(.26,2.24,.29),"crete")
        m.pipe((x,grade,-1.7),(x,3.38,-1.7),.064,"steel",n=8)
        m.block((x,3.47,-1.995),(.24,.14,.07),"trim",front="lamp")

    # Fold the sloping sign into a cream lamp rail resting on the post heads.
    section=((3.38,-1.96),(3.38,-1.54),(3.67,-1.54),
             (3.95,-.98),(4.04,-.98),(3.55,-1.96))
    paint={(i,5):"cream" for i in range(3)}
    paint[0,4]=paint[2,4]="team"
    paint[1,4]={"Clinic":"aid","Depot":"hazard"}.get(name,"team")
    m.sweep([[(x,y,z) for y,z in section] for x in (-1.68,-.55,.55,1.68)],"alloy",side=paint)
    return m


def models():
    for build in (base, barracks, motor_pool, clinic, depot, relay, watchtower,
                  bunker, nest, sandbags, mortar, wire, tank_traps, trench, supply_yard, works,bunkhouse):
        yield build()
    for name in ("Clinic","Bunkhouse","Depot","Relay"):
        yield conversion_mark(name)
