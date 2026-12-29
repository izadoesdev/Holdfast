"""Alder Reach construction stages and field installations. Doors face local -Z."""
from math import atan2, cos, degrees, radians, sin, pi, tan
from random import Random

from mathutils import Vector

import earthworks
import hzj79
from machines import ATLAS, FieldModel, SIDES, jerrycan, studs
from mesh import Part, Piece, circle, rotation


def stores(m, x, z, scale=1, salt=False):
    def box(a, b, c, w, h, d, color):
        m.block((x+a*scale,b*scale,z+c*scale),(w*scale,h*scale,d*scale),color,.017)
    for a in (-1.1,0,1.1):
        box(a,.053,0,.148,.106,1.44,"wood")
    for j in range(5):
        box(0,.13,(j-2)*.29,2.49,.061,.252,"plank")
    for s in SIDES:
        box(s*.59,.514,0,1.143,.711,1.253,"crate")
        for a in (-.41,.41):
            box(s*.59+a,.517,0,.065,.744,1.279,"timber" if salt else "web")
    box(-.38,1.151,0,1.389,.563,1.118,"fabric" if salt else "cargo")
    for s in SIDES:
        box(-.38+s*.416,1.155,0,.082,.594,1.149,"bag" if salt else "rope")
    if salt:
        return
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
        self.survey_cover()
        self.tent = name in ("Command","Clinic")
        self.backfaces = set()

    def gravel(self,thickness,radius):
        x,z = self.footprint
        self.block((0,thickness/2,0),(2*x,thickness,2*z),"gravel",radius)

    def fallen(self,union=False):
        # Like the houses, a single rigid mesh at every distance, including its fittings.
        part = SiteModel(self.name)
        part.footprint = self.footprint
        part.name = ("Union" if union else "")+self.name+"_Fallen"
        part._detail = part
        self.parts.append(part)
        return part


# Both versions of a work occupy the same ground, including the gravel under a ruin.
SITES = {
    "Command": (12,10,"wood"), "Barracks": (12,9,"wood"), "MotorPool": (14,10,"steel"),
    "Clinic": (9,7,"wood"), "Depot": (10,8,"steel"), "Relay": (6,5,"steel"),
    "Watchtower": (3,3,"wood"), "Bunkhouse": (9,6,"wood"),
    "Bunker": (5,4,"bag"), "MGNest": (3.5,3.5,"bag"),
}


def site(name):
    w,d,material = SITES[name.removeprefix("Free")]
    if name=="FreeWatchtower":
        material="steel"
    m = earthworks.Earthwork(name) if material=="bag" else SiteModel(name)
    return stage_site(m,w,d,material)


def stage_site(m,w,d,material):
    m.footprint = (w/2,d/2)
    pad = m.joint("Site",(0,0,0))
    frame = m.joint("Frame",(0,0,0))
    pad.block((0,.013,0),(w,.026,d),"earth",min(w,d)*.056,top="gravel")
    x,z = w*.46,d*.46
    for s in SIDES:
        for t in SIDES:
            a,b = s*x,t*z
            pad.block((a,.321,b),(.078,.642,.078),"wood")
            pad.block((a,.569,b),(.085,.153,.085),"amber")
        pad.pipe((-x,.34,s*z),(x,.34,s*z),.014,"rope",n=5)
        pad.pipe((s*x,.34,-z),(s*x,.34,z),.014,"rope",n=5)
    k = min(1,w*.159,d*.179)
    stores(pad,-x*.54,z*.584,k)
    if material=="bag":
        rng = Random(17)
        earthworks.bag_run(pad,rng,(-x*.88,-z*.73),(-x*.88+1.36,-z*.73),.099,False,courses="HSH",rise=.142)
        return m,frame
    for j in range(3):
        for i in range(3-j):
            pad.block((.51*x+(.182*(i-1+j*.5))*k,.026+(.068+j*.136)*k,-.349*z),
                      (.164*k,.136*k,min(.471*d,3.691)),material,.014)
    if w>6:
        drum(pad,-.78*x,-.681*z)
        drum(pad,-.78*x+.68,-.681*z)
    return m,frame


def worklight(m,x,y,z):
    # The mast is surveyed cover. Keep the lamp head on the detail mesh.
    if m.name.startswith("Free"):
        m.pipe((x,0,z),(x,y+.08,z),.049,"steel",.029,n=7)
    else:
        m.pipe((x,0,z),(x,y+.11,z),.053,"alloy",.032,n=8)
        m.bulb((x,y+.118,z),(.075,.075,.075),"silver",6,3)
    m.detail.block((x,y-.08,z-.118),(.394,.229,.204),"alloy",.024,rotation(-18),front="lamp")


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

    if not paired:
        # The command and clinic surveys include the sewn reinforcement panels.
        for flank in (contour[2:4],contour[5:7]):
            patch(flank,-.224,-.043,cloth)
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
    m.pipe((x-.974,2.153,front-.113),(x+.974,2.153,front-.113),.118,cloth)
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
    # The command office has canvas weather covers over the same steel ribs.
    lined=m.name=="Command"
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
        m.block((x+s*w*.5,h*.811,z),(.055,.239,d-.137),"canvas" if lined else "rib")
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
    m.block((x,h+.008,z+.177*d),(w,.021,.159*d),"canvas" if lined else "roof")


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
    m.pipe((x,h-.19,z),(x,h+.128,z),.296,"cream",cap="steel",n=10)
    m.pipe((x,h+.105,z),(x,h+1.085,z),.035,"steel",n=6)
    m.bulb((x,h+1.12,z),(.088,.104,.088),"red",8,4)
    for s in SIDES:
        m.bar((x+.227*s,h-.732,z-.25),(x+.227*s,h-.732,z+.25),.08,.074,"steel")
        m.bar((x,h-.732,z),(x+.72*s,h-.732,z),.08,.074,"alloy")
        m.block((x+.713*s,h-.653,z),(.181,1.587,.376),"cream",.061)
        m.block((x+.713*s,h-.381,z),(.191,.266,.39),"cream",.061)


def base():
    m,f = site("Command")
    fly = (-.601,.461,5.351,6.614,3.514)
    office = (4.117,1.419,2.447,5.266,2.563)
    tower = (-4.656,2.691,6.916)
    for part in (m,m.fallen(),m.fallen(union=True)):
        part.gravel(.048,.656)
        if part is not m:
            broken_command(part,fly,office,tower)
    tent(m,f,*fly)
    container(m,*office,True)
    skeleton(f,4.117,1.419,2.379,5.177,2.485)
    mast(m,*tower)
    worklight(m,2.981,5.491,-3.173)
    stores(m,-4.39,-2.05,.565)
    stores(m,4.314,-3.445,.649)
    for s in SIDES:
        bags(m,(s*1.943,-4.514),(s*5.487,-4.514),3)
        bags(m,(s*5.629,-4.291),(s*5.629,4.357),2)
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
    m.block((x,height-.076,front),(width,.149,.071),"alloy")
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
    m,f = site("Barracks")
    m.gravel(.046,.453)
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
    m,f = site("MotorPool")
    m.gravel(.052,.417)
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
        m.block((s*5.463,4.012,.361),(.149,.323,9.199),"hull")
        m.block((s*2.591,2.098,4.639),(5.161,4.134,.133),"rib")
        m.block((s*2.589,4.073,-3.987),(2.679,.169,.23),"trim",front="lamp")
    m.block((0,5.86,.361),(.326,.154,9.192),"hull")
    # A raised louvred roof monitor leaves the skylights clear.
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
    m,f = site("Clinic")
    wreck = m.fallen()
    fly = (-.71,.329,5.544,5.533,3.419)
    for part in (m,wreck):
        part.gravel(.048,.434)
    tent(m,f,*fly,True)
    torn_tent(wreck,*fly,medical=True)
    worklight(m,-3.943,4.369,-2.743)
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
    casualty_bay(wreck,center,(-2.05,.8),3.44,2.84)
    wreck.block((x,.346,z),(1.08,.59,.74),"cream",.055,rotation(0,9,-6))
    wreck.block((x,.66,z),(.42,.06,.12),"web",.028,rotation(0,9,-6))
    return m


def depot():
    m,f = site("Depot")
    wreck = m.fallen()
    grade=.052
    bay=-.845
    for x in (-3.491,bay):
        module = (x,1.077,2.392,5.073,2.479-grade)
        container(m,*module)
        crushed_box(wreck,*module,reverse=x==bay)
        skeleton(f,x,1.077,2.373,4.976,2.497)
    # A single corrugated loading hood, braced outside the door swing.
    m.block((bay,2.56,-2.26),(2.64,.1,2.04),"alloy",rot=rotation(-4),top="rib")
    m.block((bay,2.5,-1.4),(2.32,.16,.14),"alloy")
    m.block((bay,2.44,-3.29),(2.1,.21,.24),"alloy")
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
    worklight(m,3.239,3.951-grade,3.411)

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
    broken_stores(wreck,False)
    for part in (m,wreck):
        part.gravel(grade,.307)
    return m


def relay():
    m,f = site("Relay")
    wreck = m.fallen()
    gravel=.054
    for part in (m,wreck):
        part.gravel(gravel,.312)
    cx,cz,length=-1.374,.239,3.526
    container(m,cx,cz,2.423,length,2.478,True)
    crushed_box(wreck,cx,cz,2.423,length,2.478,office=True)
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
    broken_relay(wreck,x,z,height,gx,gz)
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
    m,f = site("Watchtower")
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
        m.block((0,4.294,s*1.357),(2.743,.30,.126),"wood")
    bags(m,(-.907,1.151),(.907,1.151),3,4.602)
    for j in range(15):
        m.block((0,.32+j*.283,-1.414),(.647,.048,.054),"steel")
    m.hull([(6.681,3,3,.063,0,0),(6.769,3,3,.063,0,0),(7.245,.536,2.712,.081,0,0)],
           "roof","armor")
    m.block((0,7.266,0),(.523,.061,2.753),"steel")
    det = m.detail
    for x in (-1.2,-.4,.4,1.2):
        det.rounded((x,6.78,0),(.08,.06,3.05),"wood",.015,rotation(0,0,0))
    det.rounded((1.2,6.4,-1.25),(.28,.2,.25),"coal",.04,top="lamp")
    det.pipe((-1.1,6.8,1.1),(-1.1,8.1,1.1),.015,"coal",.008,n=5)
    for s in SIDES:
        det.rounded((s*.3,2.3,-1.44),(.02,4.6,.05),"steel",.008)
    return m


def bunker():
    def cross_log(m,half,y,z,r,n):
        # Rotate the end grain by whole facets to keep the same bearing surfaces.
        ring = circle(n,round(16*z)*2*pi/n)
        m.sweep([[(x,y-r*u,z+r*v) for u,v in ring] for x in (-half,half)],
                "endgrain",side={(0,i):"beam" for i in range(n)})

    model,f = site("Bunker")
    for s in SIDES:
        f.block((s*1.809,.503,0),(.168,1.006,3.187),"beam")
        for z in (-1.355,0,1.355):
            f.block((s*1.688,.568,z),(.176,1.136,.173),"beam")
            f.bar((s*1.688,.472,z),(s*1.147,1.026,z),.126,.128,"beam")
    for j in range(10):
        cross_log(f,1.888,1.04,-1.564+j*.347,.166,8)

    # Rear lintel, stringers and the three recessed ports coincide with ShotPath.
    soffit,back,face = .923,1.68,1.795
    for far,m in enumerate((model,model.joint("Far",(0,0,0)))):
        rng = Random(752)
        m.block((0,.018,.096),(3.236,.036,2.462),"coal")
        m.block((0,.04,-1.5),(1.12,.08,.90),"beam",.04)
        for s in SIDES:
            m.block((s*.62,soffit/2,-1.56),(.16,soffit,.46),"beam")
            m.block((s*1.207,soffit/2,-1.36),(1.241,soffit,.36),"earth")
            earthworks.bag_run(m,rng,(s*.708,-1.71),(s*1.835,-1.71),.08,far,courses="HSHSHS")
            earthworks.foot(m,far,(s*1.267+.552,-1.923),(s*1.267-.552,-1.923),seed=s)
            earthworks.soil_bank(m,s,far)
            m.block((s*1.71,.996,0),(.176,.146,3.672),"beam",.012)
        # Round cross logs, their sawn ends exposed at the shoulders.
        m.block((0,1.011,.012),(3.72,.176,3.422),"beam")
        for j in range(11):
            cross_log(m,rng.uniform(2.05,2.131),1.034,-1.69+j*.337,.111,7 if far else 12)
        earthworks.soil_roof(m,far)
        for s in SIDES:
            earthworks.bag_run(m,rng,(-1.94,s*1.557),(1.94,s*1.557),1.219,far,courses="H" if s>0 else "S")
            earthworks.bag_run(m,rng,(s*1.764,-1.346),(s*1.764,1.346),1.216,far)
        # Keep the soil under cover behind the sill. The only dark faces at
        # port height are at the back of each aperture, 115 mm below the lip.
        m.block((0,.44,(back+1.245)/2),(3.5,.88,back-1.245),"coal")
        earthworks.bag_run(m,rng,(-1.73,1.567),(1.73,1.567),.08,far,courses="HSHS",rise=.149,depth=.428)
        earthworks.foot(m,far,(-1.78,1.77),(1.78,1.77))
        for y,h in ((.639,.082),(.9015,.043)):
            m.block((0,y,face-.073),(3.5,h,.146),"beam")
        for x in (1.05,0,-1.05):
            for s in SIDES:
                m.block((x+s*.365,.78,face-.0575),(.09,.2,.115),"beam")
        for s in SIDES:
            for x,w in ((.525,.23),(1.59,.26)):
                m.block((s*x,.78,face-.066),(w,.2,.098),"earth")
        m.lathe((1.2,1.203,.6),(1.2,1.95,.6),[(0,.13),(.08,.07),(.86,.07),(.86,.14),(.95,.14),(1,.02)],
                "steel",6 if far else 10,smooth=False)

    det = model.detail
    for s in SIDES:
        for j in range(9):
            det.block((s*.622,.048+j*.098,-1.796),(.149,.093,.026),"beam")
        for z in (-1.355,0,1.355):
            det.block((s*1.688,.568,z),(.176,1.136,.173),"beam")
        for x in (1.05,0,-1.05):
            for y in (.642,.902):
                det.pipe((x+s*.355,y,face-.005),(x+s*.355,y,face+.008),.012,"steel",n=6)
    earthworks.roof_stones(det)
    for s in SIDES:
        earthworks.bank_stones(det,s)

    m = model.joint("Fallen",(0,0,0))
    m.block((0,.018,.096),(3.236,.036,2.462),"coal")
    m.block((0,.04,-1.5),(1.12,.08,.90),"beam",.04)
    for s in SIDES:
        first = len(m.verts)
        earthworks.soil_bank(m,s,False)
        for i in range(first,len(m.verts)):
            x,y,z = m.verts[i]
            m.verts[i] = (.89*x,y*(.59+.13*s+.13*sin(z*3+s)),.98*z)
        m.bar((s*1.56,.53,-1.63),(s*1.64,.54+.18*s,1.64),.176,.146,"beam")
        earthworks.bag_run(m,rng,(s*.72,-1.71),(s*1.69,-1.71),.073,False,
                           courses="HSH" if s>0 else "SH",rise=.132,thickness=.135)
        earthworks.bag_run(m,rng,(s*.41,1.58),(s*1.64,1.58),.071,False,
                           courses="HS" if s>0 else "SHS",rise=.132,thickness=.136)
    # Split the cross logs at different lengths. The heavy ends drop through the roof,
    # leaving bright fingers of timber and torn soil along the exposed end grain.
    for j in range(11):
        z = -1.69+j*.337
        split = .37*sin(j*1.2)-.16
        for s in SIDES:
            shoulder = 1.97+rng.uniform(-.14,.08)
            end = split+s*rng.uniform(.08,.46)
            high = .62+.12*s+.14*cos(j*1.14)
            low = rng.uniform(.114,.27)
            first=len(m.verts)
            cross_log(m,(shoulder-s*end)*.5,0,z,.116,10)
            for k in range(first,len(m.verts)):
                x,y,b=m.verts[k]
                outside = s*x>0
                a = s*shoulder if outside else end+rng.uniform(-.16,.16)
                m.verts[k] = (a,y+(high if outside else low),b if outside else b+.101*sin(j*2+s))
            if j%3!=1:
                m.bar((end+s*.16,low,z),(end-s*.27,low+.104,z-.04),.043,.07,"plank")
            if j%4!=1:
                m.bulb((s*1.39,high-.069,z),(.56,.17,.26),"earth",8,5,
                       rotation(0,0,s*14),rough=lambda:rng.uniform(.79,1.19))
    m.bar((-1.73,.49,1.47),(.41,.16,1.49),.134,.142,"beam")
    m.tube([(1.31,.57,.54),(1.13,.97,.58),(.61,.64,.63)],.07,"steel",7)
    earthworks.torn_sack(m,1,(-.21,.064,1.43),172)
    earthworks.torn_sack(m,0,(.36,.039,-1.37),-12)
    return model


def trodden_pad(m,far):
    """Packed under the bags, breaking up into low scuffs at the entrance."""
    rng = Random(155)
    n = 80
    rim = []
    for i,(x,z) in enumerate(circle(n)):
        # Feet and wind leave shallow lobes, full at the four sides that give the pad its size.
        turn = 2*pi*i/n
        r = .967+.019*cos(4*turn)+.014*cos(12*turn)+.011*sin(4*turn)*sin(7*turn+.9)
        rim.append((1.7105*r*x,1.708*r*z))
    if far:
        rim = rim[::4]
        n = len(rim)
    def face(*ids):
        m.smooth.append(len(m.faces))
        m.face(ids,"earth",[(.5+m.verts[i][0]/3.44,.5+m.verts[i][2]/3.44) for i in ids])
    c = len(m.verts)
    m.verts.append((0,.035,0))
    for radius,height in ((.61,.04),(.9,.045),(.961,.023),(1,0)):
        start = len(m.verts)
        for x,z in rim:
            y = height*rng.uniform(.73,1.16)
            m.verts.append((x*radius,y,z*radius))
        for i in range(n):
            a,b = start+i,start+(i+1)%n
            if start==c+1:
                face(c,b,a)
            else:
                face(a-n,b-n,b,a)
    if not far:
        entrance = [(x,z) for x,z in rim if z< -1.26]
        for i in range(56):
            x,z = rng.choice(entrance)
            t,r = rng.uniform(.93,1.09),rng.uniform(.014,.048)
            m.bulb((x*t,.46*r,max(-1.65,z*t)),(r,.4*r,r*.8),"earth" if i%3 else "soil",5,3,
                   rough=lambda:rng.uniform(.7,1.25))


class NestGun(hzj79.Plate):
    """Bake the pickup's moving DShK parts together on the field finish."""
    paint = dict(alloy="steel",night="coal",grip="wood",salvage="olive",
                 web="coal",armor="plank",trim="coal",steel="zinc")

    def __init__(self,m,far):
        super().__init__("DShK",hzj79.TIP,m.atlas)
        self.far = far
        hzj79.dshk(self)
        # Face +Z and spread only the two brackets to the gunner's hand sockets.
        def seat(x,y,z):
            back = min(1,max(0,(z-1.955)/.02))
            return (-x+(.025 if x<0 else -.025)*back,
                    1.295+y-hzj79.GUN[1]-.0295*back,1.85-(z-hzj79.TIP[2]))
        assert (Vector(seat(*hzj79.TIP))-Vector((0,1.295,1.85))).length<1e-5
        for s in SIDES:
            assert (Vector(seat(-s*.096,2.1955,2.001))-Vector((s*.121,1.264,.247))).length<1e-5
        uv = iter(self.uvs)
        m.fit(Piece([seat(*v) for v in self.verts],
                    [(f,[next(uv) for _ in f]) for f in self.faces],self.smooth),(0,0,0),(1,1,1))

    def joint(self,name,pivot):
        self.pivot = Vector(pivot)
        return self

    def face(self,ids,tile,uv=None):
        Part.face(self,ids,self.paint.get(tile,tile),uv)

    def lathe(self,a,b,profile,tile,n=12,**kwargs):
        super().lathe(a,b,profile,tile,8 if self.far else n,**kwargs)

    def pipe(self,a,b,r,tile,tip=None,cap=None,n=10,phase=0):
        if self.far and (r<.01 or (Vector(a)-Vector(b)).length<.01):
            return
        super().pipe(a,b,r,tile,tip,cap,6 if self.far else n,phase)

    def rounded(self,p,size,tile,r=.03):
        if self.far:
            self.block(p,size,tile)
        else:
            super().rounded(p,size,tile,r)


def nest_tripod(m,far):
    # Kolesnikov mount with the trail unfolded between the gunner's knees.
    hub = Vector((0,.926,.71))
    for s in (-1,0,1):
        shoe = Vector((s*.693,.065,1.017 if s else -.307))
        pivot = hub+Vector((s*.066,0,.03 if s else -.068))
        leg = pivot-shoe
        m.pipe(shoe,pivot,.034 if s else .046,"olive",n=6 if far else 12)
        m.block(shoe,(.134,.032,.17),"steel",.032,rotation(-8 if s else 8,52*s))
        if far:
            continue
        for t,d,r in ((.018,.077,.045),(.71,.045,.041),(.856,.15,.052)):
            m.pipe(shoe+t*leg,shoe+(t+d)*leg,r if s else r+.014,"olive",cap="steel")
        m.pipe(pivot-Vector((.069,0,0)),pivot+Vector((.069,0,0)),.024,"steel",cap="zinc",n=8)
        m.bar(shoe,shoe+Vector((s*.09,-.028,.039 if s else -.086)),.023,.052,"steel")
        if s==0:
            m.tube([shoe+leg*t+Vector((0,h,-h)) for t,h in
                    ((.12,0),(.12,.092),(.148,.108),(.305,.108),(.331,.092),(.331,0))],.014,"olive")
    m.lathe((0,.885,.71),(0,1.064,.71),[(0,.08),(.4,.14),(.65,.14),(.66,.11),(1,.094)],
            "olive",8 if far else 18)
    m.pipe((0,.986,.71),(0,1.012,.71),.144,"steel",n=8 if far else 18)
    for s in SIDES:
        m.bar((s*.079,1.031,.71),(s*.088,1.223,.78),.041,.096,"olive",.01)
        m.bar((s*.078,1.21,.837),(s*.078,1.295,.78),.032,.056,"steel",.007)
        m.pipe((s*.068,1.216,.78),(s*.11,1.216,.78),.048,"olive",cap="steel",n=10)
        m.bar((s*.059,1.204,.37),(s*.059,1.204,.919),.044,.043,"steel")
    if far:
        return
    # Elevation sector, handwheel and traverse clamp.
    m.pipe((-.07,1.216,.78),(.07,1.216,.78),.11,"coal",n=24)
    for i in range(12):
        a = radians(i*9)
        m.block((0,1.216-.112*sin(a),.78-.112*cos(a)),(.095,.009,.014),"steel",rot=rotation(-i*9))
    m.bar((-.057,1.042,.69),(-.057,1.104,.696),.06,.064,"olive",.011)
    m.pipe((-.198,1.103,.707),(0,1.103,.707),.022,"steel",cap="zinc")
    centre = Vector((-.181,1.103,.707))
    wheel = [centre+Vector((0,y*.073,z*.09)) for y,z in circle(18)]
    m.tube(wheel+wheel[:1],.009,"steel")
    for p in wheel[::6]:
        m.pipe(centre,p,.006,"olive",n=6)
    m.pipe(wheel[0],wheel[0]-Vector((.068,0,0)),.011,"coal")
    m.tube([(.088,.973,.709),(.18,.973,.709),(.233,.88,.694)],.017,"steel")


def nest():
    model,f = site("MGNest")
    def rim(i):
        angle = (i-4)*.599
        return (1.491*sin(angle),1.491*cos(angle))
    for j in range(8):
        a,b = rim(j),rim(j+1)
        f.block((a[0],.452,a[1]),(.074,.904,.074),"wood")
        f.bar((a[0],.643,a[1]),(b[0],.643,b[1]),.079,.071,"wood")
    f.block((b[0],.452,b[1]),(.074,.904,.074),"wood")
    for far,m in enumerate((model,model.joint("Far",(0,0,0)))):
        rng = Random(808)
        trodden_pad(m,far)
        # Seven compacted courses on the same eight chords as Fixtures.Rim.
        join = tan(.599/2)
        for j in range(8):
            earthworks.bag_run(m,rng,rim(j),rim(j+1),.092,far,courses="HSHSHSH",rise=.152,
                               thickness=.16,mitre=(join if j else 0,join if j<7 else 0))
            earthworks.foot(m,far,rim(j),rim(j+1),.214,j)
        NestGun(m,far)
        nest_tripod(m,far)
    det = model.detail
    # Thumb paddle between the spades, charging handle, feed tray and cover catches.
    det.rounded((0,1.306,.263),(.073,.056,.023),"steel",.006,rotation(18))
    det.pipe((0,1.295,.325),(0,1.295,.255),.015,"coal")
    det.bar((-.063,1.259,.623),(-.12,1.259,.565),.017,.026,"steel",.004)
    det.pipe((-.12,1.259,.573),(-.12,1.259,.499),.019,"coal",cap="steel")
    det.rounded((.098,1.333,.576),(.148,.017,.19),"steel",.005)
    det.block((.208,1.339,.574),(.082,.006,.197),"coal",.006)
    det.pipe((.246,1.347,.497),(.246,1.347,.651),.008,"steel")
    for z in (.508,.643):
        det.block((.109,1.346,z),(.125,.021,.009),"coal")
        det.rounded((-.069,1.342,z),(.015,.082,.036),"steel",.004)
        det.pipe((-.072,1.369,z),(-.082,1.369,z),.009,"zinc",n=6)
    for x,z in ((-.76,-.44),(.67,-.28),(.925,-.25)):
        det.rounded((x,.136,z),(.213,.222,.386),"olive",.013)
        det.rounded((x,.242,z),(.224,.034,.397),"olive",.007)
        for s in SIDES:
            det.block((x,.217,z+s*.198),(.045,.069,.013),"steel",.004)
            det.block((x,.132,z+s*.115),(.223,.159,.029),"olive",.005)
        det.tube([(x,.253,z-.06),(x,.281,z-.06),(x,.281,z+.06),(x,.253,z+.06)],.008,"steel")
    m = model.joint("Fallen",(0,0,0))
    trodden_pad(m,False)
    # The far cheek still carries a few courses. At the breach the facing falls inwards.
    for j,courses in enumerate(("HS","HSH","HSHS","SH","","H","HSH","HS")):
        if not courses:
            continue
        first=len(m.verts)
        earthworks.bag_run(m,rng,rim(j),rim(j+1),.093,False,courses=courses,
                           rise=.135,thickness=.142,mitre=(join if j else 0,join if j<7 else 0))
        for k in range(first,len(m.verts)):
            x,y,z=m.verts[k]
            slump = 1-.19*y*(1+sin(x*4+z*2))
            m.verts[k]=(x*slump,y*(.91+.11*cos(5*z+3*x)),z*slump)
    for j,(x,z,yaw) in enumerate(((-.68,.51,-154),(.31,1.24,171),(.86,.36,-126),(-.89,-.67,35))):
        earthworks.torn_sack(m,j,(x,.053,z),yaw)
    first=len(m.verts)
    NestGun(m,True)
    topple(m,first,(0,1.295,.71),(-.12,-.18),rotation(0,57) @ rotation(6,0,-83))
    # The tripod has pulled free of the receiver. Two legs fold together at the hub.
    hub=(.22,.236,-.54)
    for end in ((-.77,.066,-.93),(.76,.087,.41),(.94,.07,.18)):
        m.pipe(hub,end,.04,"olive",n=7)
        m.block(end,(.134,.032,.17),"steel",.022)
    m.pipe((.19,.13,-.55),(.27,.33,-.58),.139,"olive",cap="steel",n=9)
    for x,z in ((-.74,-.53),(.79,-.71)):
        m.rounded((x,.161,z),(.24,.22,.386),"olive",.014,rotation(0,27*x,11))
        m.block((x,.27,z),(.238,.033,.394),"olive",.01,rotation(0,27*x,11))
    return model


def sandbags():
    """One outpost bay. Unity mirrors X, putting the centre of the ring at local +X."""
    model = earthworks.Earthwork("Sandbags")
    radius = 5.15
    half = radius*radians(10)
    for far,m in enumerate((model,model.joint("Far",(0,0,0)))):
        rng = Random(154)
        earthworks.bag_run(m,rng,(0,-half),(0,half),.0775,far,courses="HSSH",rise=.147)
        m.verts = [((radius+x)*cos(z/radius)-radius,y,(radius+x)*sin(z/radius))
                   for x,y,z in m.verts]
    return model


def wire():
    """A continuous coil and three evenly spaced pairs of pickets per 4 m repeat."""
    m = FieldModel("Wire",ATLAS)
    det = m.detail
    posts = (-4/3,0,4/3)
    for s in SIDES:
        for z in posts:
            m.bar((s*.47,-.05,z),(s*.45,.96,z),.06,.075,"rust")
            m.block((s*.45,.975,z),(.09,.16,.11),"rust",.012)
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
    paint = {(i,j):"steel" for i in (0,1) for j in (2,5)}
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


def supply_yard(salt=False):
    from district import BAZAAR, Building, canvas
    m = Building("SaltStores",BAZAAR) if salt else FieldModel("Stores",ATLAS)
    stores(m,0,0,salt=salt)
    if salt:
        # The sun cloth hangs from the bale's bindings, tight to the surveyed cover.
        rows=[]
        for h,v,slack in ((1.02,-.579,.092),(1.451,-.573,0),(1.457,0,0),
                          (1.451,.573,0),(1.19,.579,.061)):
            rows.append([(-1.06+.113*i,h+.01*sin(i*2.7)+slack*cos(i*.83),v+.008*sin(i*3))
                         for i in range(13)])
        canvas(m.detail,rows,"fabric")
        for a in (-.796,.036):
            m.detail.tube([(a,h+.016,v*1.026) for h,v in
                           ((.89,-.572),(1.444,-.572),(1.45,0),(1.444,.572),(.89,.572))],.012,"bag",5)
    cover,ends,strap,buckle=("rug","straw","timber","alloy") if salt else ("canvasroll","tarp","web","silver")
    # A cinched canvas roll fills the free half of the pallet.
    m.lathe((.738,1.192,-.584),(.738,1.192,.584),
            [(0,.227),(.053,.31),(.231,.286),(.511,.307),(.761,.283),(.951,.302),(1,.239)],
            cover,12,top=ends)
    for s in SIDES:
        m.pipe((.738,1.192,s*.311-.041),(.738,1.192,s*.311+.041),.299,strap,n=12)
        m.detail.block((.738,1.488,s*.311),(.119,.054,.108),buckle,.012)
        m.detail.pipe((.738,1.192,s*.58),(.738,1.192,s*.593),.166,ends,cap=strap,n=10)
        m.detail.pipe((.738,1.192,s*.588),(.738,1.192,s*.612),.119,"canvas",n=10)
    for i in range(3):
        x = 1.59+i*.633
        body=("clay","lime","clay")[i] if salt else "armor"
        m.pipe((x,-.04,.16),(x,.946,.16),.301,body,cap="alloy",n=18)
        m.pipe((x,.504,.16),(x,.661,.16),.305,body,n=18)
        for y in (.16,.428,.769):
            m.pipe((x,y,.16),(x,y+.038,.16),.316,"trim",n=18)
        m.detail.pipe((x,.945,.16),(x,.969,.16),.281,"steel",cap=body,n=14)
        a=.128*cos(i*2.4)
        z=.16+.128*sin(i*2.4)
        m.detail.pipe((x+a,.968,z),(x+a,.994 if salt else 1.01,z),.052,"alloy",n=6)
    for j in range(2):
        for i in range(6):
            m.bulb((-1.836,.145+j*.243,-1.268+i*.491+j*.161),
                   (.218,.147,.351),"cream" if salt and j else "bag",9,4,rotation(0,i*6))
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
    m,frame=site("Bunkhouse")
    wreck=m.fallen()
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

    slab,edge = 4.35,2.85
    m.sweep([perimeter(slab,edge,landing,y) for y in (-.025,floor)],"crete")
    # Three convex sections keep the survey's triangle fan out of the recessed step.
    wreck.block((0,.15,(edge-landing)/2),(2*slab,.35,edge+landing),"crete")
    for s in SIDES:
        wreck.block((s*(slab+jamb)/2,.15,-(edge+landing)/2),(slab-jamb,.35,edge-landing),"crete")
    broken_hall(wreck,0,0,2*wall,2*end,"rib",floor)
    walls=[perimeter(wall,end,entry,y) for y in (floor,floor+.033,head)]
    m.sweep(walls,"rib",side={(0,i):"trim" for i in range(len(walls[0]))})
    m.block((0,floor/4,-(3+landing)/2),(2*jamb,floor/2,3-landing),"crete")
    wreck.block((0,floor/4,-(3+landing)/2),(2*jamb,floor/2,3-landing),"crete")

    # The gables meet the same pitch as the sheet, including over the porch.
    span,eave,ridge=4.49,2.53,3.01
    pitch=(ridge-eave)/span
    shoulder=ridge-wall*pitch
    gable=[(-wall,head),(-wall,shoulder),(0,ridge),(wall,shoulder),(wall,head)]
    m.sweep([[(x,y,z) for x,y in gable] for z in (-end,end)],"armor")
    fold=[(-span,eave-.07),(-span,eave+.07),(0,ridge+.07),
          (span,eave+.07),(span,eave-.07),(0,ridge-.07)]
    sheets=("steel","roof","roof","roof","roof","steel")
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
        m.block((0,2.677,s*(end+.035)),(1.36,.246,.098),"steel")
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
    m.block((0,head-.1,-(entry+3)/2),(2*jamb,.2,3-entry),"steel")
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
            m.block((x,.36+i*.4,z),(.8,.08,.65),"steel")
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
    paint[1,4]={"Clinic":"aid","Depot":"hazard"}.get(name,"alloy")
    m.sweep([[(x,y,z) for y,z in section] for x in (-1.68,-.55,.55,1.68)],"alloy",side=paint)
    return m


def models():
    from helipad import helipad, helipad_bay
    for build in (earthworks.kit, earthworks.bag_breaks, base, barracks, motor_pool, clinic, depot, relay, watchtower,
                  bunker, nest, outpost, sandbags, wire, tank_traps, trench, supply_yard, works, bunkhouse,
                  helipad, helipad_bay):
        yield build()
    yield supply_yard(salt=True)
    for name in ("Clinic","Bunkhouse","Depot","Relay"):
        yield conversion_mark(name)


def topple(m,start,pivot,at,turn):
    """Lay a whole fitting down around its hinge, keeping its paint and fasteners."""
    points = [turn @ (Vector(p)-Vector(pivot)) for p in m.verts[start:]]
    offset = Vector((at[0],.054-min(p.y for p in points),at[1]))
    m.verts[start:] = [offset+p for p in points]


def skin(m,rows,tile):
    """Triangulate creases explicitly so the shot survey uses the same diagonal as the FBX."""
    n = len(rows[0])
    base = len(m.verts)
    count = n*len(rows)
    m.verts.extend([p for row in rows for p in row]*2)
    for j in range(1,len(rows)):
        for i in range(1,n):
            k = base+j*n+i
            for face in ((k-n-1,k-1,k),(k-n-1,k,k-n)):
                uv = [((v-base)%n/(n-1),(v-base)//n/(len(rows)-1)) for v in face]
                m.face(face,tile,uv)
                m.backfaces.add(len(m.faces))
                m.face(tuple(v+count for v in reversed(face)),tile,uv[::-1])


def scorch(m,x,z,w,d,y):
    # A dark, irregular burn under the hole, with the unburnt substrate showing through.
    rng = Random(int((x+z)*1000))
    rim = [(x+a*w*rng.uniform(.32,.5),y,z+b*d*rng.uniform(.31,.5)) for a,b in circle(27)]
    start = len(m.verts)
    m.verts.extend([*rim,(x,y,z)])
    for i in range(len(rim)):
        m.face((start+len(rim),start+(i+1)%len(rim),start+i),"coal" if i%5 else "trim")
    for i in range(13):
        a,b = rng.uniform(-.36,.36)*w,rng.uniform(-.32,.32)*d
        m.block((x+a,y+.047,z+b),(rng.uniform(.11,.54),.085,rng.uniform(.05,.22)),
                rng.choice(("trim","coal","rust","wood")),rot=rotation(i*19,i*97,i*13))


def torn_tent(m,x,z,w,d,h,medical=False,awning=False):
    """One end hoop is still braced. Two torn leaves follow the buckled purlins into the hollow."""
    cloth = "cream" if medical else "canvas"
    front = z-d/2
    scorch(m,x,z,w,d,.058)
    # Ridge height at the five original hoops, from the door to the rear wall.
    ridge = (.31,.13,.23,.39,.58)
    for side in SIDES:
        rows = []
        for i in range(21):
            j = min(i//5,3)
            t = (i-5*j)/5
            a = ridge[j]*(1-t)+ridge[j+1]*t
            b = front+d*i/20
            tear = sin(pi*i/20)**2
            gap = (.14+.058*sin(i*2.3+side)+.036*side)*tear
            peak = h*a-.18*sin(t*pi)
            edge = max(.16,peak*(.56-.22*side))
            row = []
            for k in range(9):
                u = k/8
                reach = (1-u)*gap+u*.49
                fold = (.094*sin(18*u+1.4*i)+.055*cos(23*u-i))*(.4+tear)
                high = peak*(1-u)+edge*u-fold-(1-u)**3*gap*3.3
                row.append((x+side*w*reach-.31*a*(1-u),max(.111,high),b+.071*sin(16*u+i)))
            if not awning:
                for k in range(1,5):
                    t = k/4
                    row.append((x+side*(.49*w+.087*sin(1.7*i+7*t)),max(.088,edge*(1-t)+.055*sin(i+9*t)),b))
            rows.append(row)
        skin(m,rows,cloth)
        if medical and side<0:
            # The sewn patch has come away with one leaf of the torn roof.
            skin(m,[[(a,y+.019,b) for a,y,b in row[1:6]] for row in rows[12:18]],"aid")
        for k in (0,8):
            m.tube([r[k] for r in rows],.028 if k else .016,"web" if k else "rope",5)
        for j in range(5):
            row = rows[j*5]
            foot = (x+side*w*.49,.059,front+d*j/4)
            # Splintered hoops project through the missing centre panel.
            elbow = (x-.31*ridge[j],h*ridge[j]+.034,foot[2]+.07)
            m.tube([foot,row[8],row[4],elbow],.044,"wood" if awning else "alloy",6)
            m.tube([(u,v+.021,l) for u,v,l in row[:9]],.032,"web",5)
            if j in (1,2,3):
                m.bar(elbow,(elbow[0]-side*.41,elbow[1]+.23,elbow[2]-.27),.046,.05,"steel")
        for j in (6,8,11,13):
            a = Vector(rows[j][0])
            tip = a+Vector((-side*.18,-min(.25,a.y-.08),.09))
            skin(m,[[a,rows[j+1][0]],[tip,tip+Vector((side*.042,.031,.061))]],"tarp")
        if not awning:
            for j in (0,10,20):
                peg = (x+side*(w*.5+.518),.08,front+d*j/20)
                m.pipe(peg,(peg[0],.215,peg[2]),.045,"wood",n=5)
                m.tube([rows[j][8],(peg[0]-side*.17,.066,peg[2]+.16),peg],.016,"rope",4)
    if awning:
        return
    m.block((x,.085,front-.373),(1.904,.169,.792),"plank",.046)
    m.pipe((x-.974,.47,front-.16),(x+.974,.19,front-.22),.118,cloth,n=9)
    for s in SIDES:
        m.pipe((x+s*.91,.09,front-.35),(x+s*.77,.54-s*.19,front+.14),.109,cloth,n=7)
    flue = (x+w*.28,.48,z+d*.33)
    m.tube([flue,(flue[0],1.12,flue[2]),(x+.81,1.36,z+d*.28),(x+.34,1.19,z+d*.22)],.081,"coal")
    if medical:
        m.block((x-.51,.26,front-.46),(.777,.778,.069),"cream",rot=rotation(76,-9,4),front="aid")


def casualty_bay(m,x,rows,gx,gz):
    for i,z in enumerate(rows):
        start=len(m.verts)
        m.block((x,.1,z),(.84,.09,2.05),"tarp")
        m.block((x,.16,z+.17),(.83,.065,1.65),"cream",.045)
        m.rounded((x,.21,z-.77),(.68,.16,.44),"white",.053)
        for s in SIDES:
            m.pipe((x+s*.42,.12,z-1.18),(x+s*.42,.12,z+1.18),.042,"steel",n=6)
            m.bar((x+s*.42,.11,z+.73),(x+s*.34,0,z-.85),.052,.055,"alloy")
            m.block((x,.193,z+.12+s*.49),(.88,.018,.08),"web")
        topple(m,start,(x,0,z),(x,z),rotation(-3,-16 if i else 9,6 if i else -53))
    generator(m,gx,gz)
    m.tube([(-3.94,.05,-2.74),(-3.89,1.08,-2.64),(-3.82,.41,-1.61),(-3.9,.12,.58)],.05,"alloy")
    m.block((-3.9,.146,.58),(.394,.229,.204),"alloy",.024,rotation(52),front="lamp")


def crushed_box(m,x,z,w,d,h,office=False,reverse=False,shutter=False):
    """Corner posts carry the ends. Buckle the ribs and crease the roof into the failed side."""
    front = z-d/2
    m.block((x,.101,z),(w,.123,d),"trim")
    # Offset the folds on adjacent bays, keeping the sill anchored to the pad.
    levels = (.81,.7,.48,.27,.17,.32,.56,.64) if reverse else (.59,.43,.21,.33,.37,.64,.82,.89)
    rows = []
    for i,v in enumerate(levels):
        t = i/7
        b = front+t*d
        crush = 1-v
        row = []
        for j in range(7):
            u = j/3-1
            kink = .07*sin(2*i+j*3)
            high = h*v+.14*u-.32*(1-u*u)+kink
            row.append((x+u*(w*.5-.32*crush)+crush*.13,max(.23,high),b))
        rows.append(row)
    for i in range(7):
        skin(m,rows[i:i+2],"coal" if levels[i]<.3 else "roof")
    for s in SIDES:
        edge = [Vector(row[0 if s<0 else -1]) for row in rows]
        foot = [Vector((x+s*w*.5,.143,a.z)) for a in edge]
        fold = [p.lerp(q,.49)+Vector((-s*(.47-.37*v),.054*sin(j*4),0))
                for j,(p,q,v) in enumerate(zip(foot,edge,levels))]
        skin(m,[foot,fold,edge],"rib")
        for line in (foot,edge):
            for a,b in zip(line,line[1:]):
                m.bar(a,b,.109,.13,"armor")
        for j in range(8):
            r = .113 if j in (0,7) else .045
            m.bar(foot[j],fold[j],r,r,"alloy")
            m.bar(fold[j],edge[j],r,r,"steel")
            if j in (0,7):
                m.block(edge[j],(.17,.17,.17),"trim",.022)
        if office:
            for i in (1,5):
                off = Vector((s*.014,0,0))
                a,b = edge[i]+off,edge[i+1]+off
                skin(m,[[a,b],[fold[i]+off,fold[i+1]+off]],"visor")
                m.bar(a,b,.12,.06,"steel")
    for row in (rows[0],rows[-1]):
        skin(m,[[(a,.12,b) for a,_,b in row],row],"vent" if shutter else "rim")
    if shutter:
        for j in range(6):
            y = .24+j*.164
            m.bar((x-1.02,y,front-.07),(x+.16,y+.11,front-.19),.151,.096,"steel")
            m.bar((x+.16,y+.11,front-.19),(x+1.03,y*.59,front-.08),.151,.096,"alloy")
    else:
        for s in SIDES:
            # Hinge one door down, leaving the other hanging from its bent locking rods.
            height = (1.31 if office else 1.62) if s<0 else .93
            at = Vector((x+s*w*.235,.13,front-.077))
            turn = rotation(-22 if s<0 else -63,s*5,s*4)
            p = at+turn @ Vector((0,height/2,0))
            m.block(p,(w*.438,height,.087),"panel",.028,turn)
            for k in SIDES:
                m.block(p+turn @ Vector((k*.31,0,-.069)),(.054,height,.048),"steel",rot=turn)
            m.block(p+turn @ Vector((0,.23,-.076)),(.69,.39,.052),"visor" if office else "trim",rot=turn)
    m.bar(rows[2][1],rows[3][4],.126,.091,"rust")
    m.tube([rows[1][3],rows[2][3],rows[3][5],rows[4][5]],.047,"coal",6)


def broken_mast(m,x,z,h):
    # The leg spacing and taper survive. Two folds let the snapped upper bays
    # lie alongside the foot instead of sending a tower across the next lot.
    relay = h>8
    if relay:
        run = [(x,.28,z),(x,1.15,z),(x+.12,2.25,z+.13),(1,2.83,.65),
               (.05,2.35,.84),(-.91,1.89,.93),(-1.96,1.96,1.04),(-2.11,1.48,.03),(-2.21,1.09,-.98)]
    else:
        run = [(x,.08,z),(x,.92,z),(x,1.78,z),(x+.08,1.96,1.88),
               (x+.26,1.55,1.14),(x+.38,.88,.68),(x+.46,.38,.03),(x+.45,.33,-.84),(x+.44,.29,-1.69)]
    path = [Vector(p) for p in run]
    rims = []
    for i,centre in enumerate(path):
        along = (path[min(i+1,MAST_BAYS)]-path[max(0,i-1)]).normalized()
        a = along.cross(Vector((0,0,1))).normalized()
        b = a.cross(along)
        _,r = mast_tier(h,i)
        rim = [centre+(a*u+b*v)*r for u,v in ((-1,-1),(1,-1),(1,1),(-1,1))]
        for k,p in enumerate(rim):
            m.bar(p,rim[k-1],.061,.065,"alloy")
            if i:
                m.bar(p,rims[-1][k],.115-.006*i,.115-.006*i,"alloy")
                m.bar(p,rims[-1][(k+(-1)**i)%4],.049,.051,"steel")
        rims.append(rim)
    m.tube([row[0] for row in rims],.036,"coal",5)
    m.pipe(path[-2].lerp(path[-1],.78),path[-1],.29,"cream",cap="steel",n=8)
    for s in SIDES:
        p=path[-2]+Vector((s*.45,.05,0))
        m.bar(path[-2],p,.074,.08,"alloy")
        m.block(p,(.18,.36,1.56),"cream",.052,rotation(s*9,6,s*27))


def broken_relay(m,x,z,h,gx,gz):
    m.block((x,.17,z),(1.942,.337,1.948),"crete",.187)
    broken_mast(m,x,z,h)
    start=len(m.verts)
    generator(m,gx,gz)
    topple(m,start,(gx,0,gz),(gx-.11,gz-.43),rotation(81,0,-5))
    for s in SIDES:
        m.bar((x+.61+s*.21,.09,z-1.56),(x+.61+s*.21,.65,z+1.1),.062,.06,"steel")
    for i in range(9):
        m.block((x+.61,.11+i*.062,z-1.49+i*.3),(.49,.047,.061),"steel")
    m.tube([(x+.22,2.33,z-.31),(x+.67,.26,-.77),(gx,.22,gz),(gx-.85,.07,gz+.52)],.027,"coal",5)
    if not m.name.startswith("Free"):
        for a,b in (((.91,.18,-.79),(.71,.57,-.95)),((-.88,1.84,.64),(-.81,2.05,.26))):
            m.lathe(a,b,[(0,.148),(.47,.428),(.88,.545),(.94,.54),(.58,.396),(.34,.063)],
                    "cream",16,top="steel")
            m.pipe(a,Vector(b)*2-Vector(a),.041,"alloy",cap="trim",n=6)


def broken_command(m,fly,office,tower):
    torn_tent(m,*fly)
    crushed_box(m,*office,office=True)
    broken_mast(m,*tower)
    x = fly[0]
    if m.name.startswith("Union"):
        for s in SIDES:
            for e in SIDES:
                a,b = x+s*2.86,.15+e*3.75
                m.block((a,.15,b),(.36,.3,.36),"crete")
                m.bar((a,.22,b),(a-s*.48,.68+e*.34,b-e*.82),.17,.17,"alloy")
        # The three surviving roof sheets shear away from the front fascia.
        for b,rise in ((-2.92,.95),(-1.03,.94),(2.87,1.73)):
            points = [(x-2.95,rise+.52,b),(x-.96,rise+.37,b),(x+.27,rise-.24,b),(x+2.91,rise-.54,b)]
            for a,c in zip(points,points[1:]):
                skin(m,[[(u,y+e*.18,v+e*.88) for u,y,v in (a,c)] for e in SIDES],"roof")
                m.bar(a,c,.14,.16,"steel")
            m.bar(points[-1],(x+2.86,.14,b+.9),.143,.124,"alloy")
        m.bar((x-2.96,.61,-3.91),(x+2.8,.16,-3.73),.23,.13,"alloy")
    else:
        for s in SIDES:
            for e in SIDES:
                a,b=x+s*2.83,-1.18+e*2.86
                m.bar((a,.06,b),(a-s*.63,.87+e*.37,b+.4),.11,.11,"wood")
            m.bar((x+s*2.83,.09,-4.04),(x+s*1.71,1.22,-3.54),.095,.104,"wood")
        m.bar((x-1.71,1.22,-3.54),(x+.82,.28,-3.11),.11,.12,"log")
        skin(m,[[(x-2.9,.16,-4.1),(x-1.71,1.22,-3.54),(x+.82,.28,-3.11)],
                [(x-2.85,.28,-2.6),(x-1.76,1.57,-2.63),(x+.71,.33,-2.61)],
                [(x-2.91,.12,-.58),(x-1.35,.51,-.7),(x+.12,.15,-2.22)]],"canvas")
    for s in SIDES:
        bags(m,(s*2.68,-4.514),(s*5.487,-4.514),2,height=.18)
        bags(m,(s*5.629,-3.94),(s*5.629,4.357),1,height=.174)
    for i in range(6):
        m.block((x+.078*sin(3*i),.081,-3.701-.224*i),(1.862,.091,.202),"wood",rot=rotation(i*3,i*2-6,0))
    m.tube([(2.98,.054,-3.17),(2.87,1.13,-3.08),(3.2,.17,-1.51)],.052,"alloy")
    stores(m,4.314,-3.445,.649)


def broken_stores(m,free):
    x,z = 2.667,1.477
    scorch(m,1.4,-1.29,4.8,4.1,.059)
    # The two loading hoods have different spans. One brace is still on its hinge.
    left,right = (-4.81,.43) if free else (-2.15,.45)
    for a in (left,right):
        m.bar((a,.83,-1.49),(a,.17,-3.19),.098,.114,"alloy")
    folds = [(left,1.39),(left+.91,.93),(right-.58,.54),(right,.19)]
    skin(m,[[(a,h,-1.49) for a,h in folds],[(a,.12+h*.16,-3.17) for a,h in folds]],"roof" if free else "rib")
    for (a,y),(b,h) in zip(folds,folds[1:]):
        m.bar((a,.12+y*.16,-3.17),(b,.12+h*.16,-3.17),.124,.116,"alloy")
    # Deflated rubber bladder or the exchange's stack of tarp-covered loads.
    high = .87 if free else .31
    m.hull([(.054,3.799,3.731,.337,x,z),(.18,3.71,3.68,.469,x,z),
            (high,2.92,2.69,.516,x+.16,z+.19)],"tarp")
    for s in SIDES:
        a=x+s*(.87 if free else .39)
        m.tube([(a,.058,z-1.88),(a-.19,high,z-1.14),(a+.1,high+.012,z+.75),
                (a-.15,high,z+1.57),(a,.061,z+1.87)],.05,"rope" if free else "web",5)
    if not free:
        m.pipe((x,high-.03,z),(x+.046,high+.11,z),.259,"alloy",cap="steel",n=9)
    else:
        stores(m,-3.57,-2.44,.72)
    for i,b in enumerate((-1.126,-2.649)):
        start=len(m.verts)
        stores(m,1.911,b,.65)
        topple(m,start,(1.911,0,b),(1.83,b),rotation(0,13-i*24,-83*i))
        start=len(m.verts)
        drum(m,0,0)
        topple(m,start,(0,0,0),(3.75,b-.24),rotation(87,34-i*54,0))
    m.bar((3.239,.06,3.411),(4.62,.63,1.28),.085,.083,"alloy")
    m.block((4.62,.59,1.28),(.394,.229,.204),"steel",front="lamp")


def broken_hall(m,x,z,w,d,wall,floor):
    """Leave the rear corner and a sash, with the corrugated roof folded between rafters."""
    left,right = x-w/2,x+w/2
    front,back = z-d/2,z+d/2
    civic = wall!="rib"
    rng=Random(m.name)
    def stump(a,b,width,depth,height):
        # The sheet tears obliquely across the corrugations and exposes a folded edge.
        tilt = rng.uniform(-.21,.21)
        rim = [(a+i*width*.5,b+j*depth*.5,tilt*(i if width>depth else j))
               for i,j in ((-1,-1),(1,-1),(1,1),(-1,1))]
        m.sweep([[(u,floor,v) for u,v,_ in rim],
                 [(u,max(floor+.08,height+drop),v) for u,v,drop in rim]],wall,"trim")
    high = 2.54 if civic else 2.51
    sash = w*.23 if civic else 1.6
    cx = x-w*.32 if civic else x-2.13
    # The wall under the window survives. The frame has lost the glass and one jamb.
    lo,hi = cx-sash/2,cx+sash/2
    for a,b,h in ((left,lo,2.28),(lo,hi,1.01),(hi,hi+.21,1.85),(hi+.21,x-.76,1.34),
                  (x+.73,x+w*.32,.69),(x+w*.32,right,.54)):
        if b-a>.01:
            stump((a+b)*.5,front,b-a,.13,h)
    for a,h in ((lo,2.21),(cx,1.91),(hi,1.73)):
        m.block((a,(h+1)*.5,front-.066),(.066,h-1,.091),"cream")
    m.bar((lo-.05,2.23,front-.08),(hi,1.71,front-.125),.081,.133,"steel")
    m.block((cx,1.02,front-.08),(sash+.12,.081,.15),"cream")
    m.block((x,floor+.083,front+.99),(1.27,.11,2.06),"wood",.02,rotation(-4,14,3))
    for s in SIDES:
        for i in range(6):
            b=front+(i+.5)*d/6
            h=(2.22,1.63,.83,.77,1.89,high)[i] if s<0 else (.57,.74,.59,.85,1.05,1.47)[i]
            a=x+s*w/2
            stump(a,b,.131,d/6,h)
            if i in (1,4):
                m.bar((a,h-.53,b-.28),(a-s*.35,h+.26,b+.17),.054,.071,"steel")
        for i in range(4):
            a=x+s*w*(i+.5)/8
            h=(1.06,1.43,2.12,high)[i] if s<0 else (.82,.69,1.14,1.46)[i]
            stump(a,back,w/8,.143,h)
    scorch(m,x+.26,z,w*.91,d*.86,floor+.008)
    for i in range(24):
        a,b=x+w*rng.uniform(-.38,.4),z+d*rng.uniform(-.38,.4)
        m.block((a,floor+rng.uniform(.09,.36),b),(rng.uniform(.24,1.14),.143,rng.uniform(.16,.48)),
                rng.choice(("wood","trim","crete",wall)),.039,rotation(i*11,i*97,i*17))
    # Sheet edges turn down at the torn ridge. Leave daylight between the halves.
    for side in SIDES:
        for i,h in enumerate((2.25,1.16,.86,1.88,2.58) if side<0 else (.61,.77,.73,1.04,1.52)):
            b=front+i*d/5
            start = x+side*(w/2-.031)
            end = x+side*rng.uniform(.03,.25)*w
            lip = floor+rng.uniform(.25,.57)
            row = [(start,h,b),(start*.62+end*.38,h*.7+lip*.3,b),(end,lip,b+.16)]
            other = [(a,y+rng.uniform(-.19,.11),c+d/5-.116) for a,y,c in row]
            skin(m,[row,other],"roof" if i!=2 else "rim")
            for p,q in zip(row,row[1:]):
                m.bar(p,q,.11,.096,"wood" if civic else "alloy")
            for j in (1,2,3):
                seam=[Vector(p).lerp(Vector(q),j/4) for p,q in zip(row,other)]
                for p,q in zip(seam,seam[1:]):
                    m.bar(p,q,.029,.032,"steel")
    m.bar((left,high,back),(x+.32,.73,front+.69),.14,.15,"log" if civic else "alloy")
    m.bar((x+.48,.52,front+.69),(right,1.46,back),.13,.13,"wood")
    if not civic:
        m.block((2.68,1.39,1.79),(1.02,.43,.76),"louver",.046,rotation(-17,7,13))
        m.block((2.63,1.65,1.73),(1.26,.107,.96),"steel",.046,rotation(-17,7,13))


def outpost():
    # ConstructionKit.Station retains its 20 cm deck and the map retains its trench ring.
    # X is mirrored by the FBX import, putting the whip on the left of the landing.
    model = SiteModel("Outpost")
    model.footprint = (5.5,5.5)
    model.parts.clear()
    for rigid in (False,True):
        m = model.fallen(union=rigid)
        pole = "alloy" if rigid else "log"
        for s in SIDES:
            m.bar((s*1.18,.19,.97),(s*.85,.62+s*.24,.78),.092,.089,pole)
            m.bar((s*1.18,.19,-.27),(s*1.12,.76+s*.32,.28),.09,.09,pole)
            m.block((s*1.17,.257,-.54),(.46,.135,.69),"bag",.057,rotation(0,19*s,7))
            bags(m,(s*.54,1.31),(s*1.65,1.16),1,height=.17,length=.54)
            m.bar((s*.78,.19,.56),(s*.54,.49,.81),.08,.12,"wood")
        m.block((0,.489,.59),(1.82,.08,.61),"plank",rot=rotation(17,5,10))
        m.block((-.26,.325,-.41),(.4,.28,.31),"web",.027,rotation(0,21,-11),front="panel")
        m.bar((-.38,.24,-.81),(.26,.23,-.96),.094,.086,"wood")
        m.tube([(-.33,.36,-.29),(-.71,.24,-.17),(-.74,.26,.36),(-.62,.48,.74)],.016,"coal")
        if rigid:
            m.block((-.59,.59,.28),(1.34,.13,1.67),"roof",rot=rotation(-11,9,17))
            m.block((.67,.89,.29),(1.34,.13,1.67),"roof",rot=rotation(-16,-8,12))
            m.bar((-1.18,.35,-.35),(1.08,1.01,-.24),.128,.13,"steel")
            m.bar((1.08,1.01,-.24),(.42,1.52,.02),.11,.11,"alloy")
            m.bar((.42,1.52,.02),(-1.34,.38,.92),.31,.22,"alloy")
            for j in (-1,1):
                m.block((j*.2,.86,.37),(.09,.08,1.42),"roof",rot=rotation(-13,5,0))
        else:
            for s in SIDES:
                skin(m,[[(-.16,.86,b),(.56*s,.62+.23*s,b+.11),(s*1.33,.59+.32*s,b)]
                        for b in (-.41,.05,.61,1.16)],"canvas")
            m.bar((-.16,.85,-.49),(-.16,.85,1.17),.109,.086,"web")
            m.tube([(1.21,.18,-.78),(1.19,1.25,-.76),(.83,1.51,-.62),
                    (.06,.97,.09),(-.92,.39,.44)],.039,"steel")
            m.block((-.92,.39,.44),(.11,.12,.11),"alloy")
    return model
