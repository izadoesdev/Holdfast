"""Alder Reach infantry. Metres, Y up, -Z forward, before conversion to Blender."""
from math import cos, pi, radians, sin
from random import Random

from mesh import Model, authored, rotation
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from uniform import UNIFORM
from wardrobe import FACES, alternatives, mounted, omit, option

SIDES = (("L",-1), ("R",1))
# Name, parent and pivot measured from the wrist with fingers extended.
# Adjacent fingers share a curl, but the index and thumb can open separately.
DIGITS = {
    "Index":    ("Hand",.02,-.083,-.033),
    "IndexTip": ("Index",.02,-.119,-.033),
    "Fingers":  ("Hand",.02,-.083,.011),
    "FingerTips":("Fingers",.02,-.119,.011),
    "Thumb":    ("Hand",-.008,-.03,-.029),
}
# Tunic, sleeves, trim. The tape tile changes with the company, never the role.
LIVERY = {
    "Line": ("cloth","sleeve","tape"), "Scout": ("leaf","smock","leaf"),
    "Medic": ("dust","linen","patch"), "Engineer": ("canvas","canvas","wood"),
    "Guard": ("pad","sleeve","edge"), "AntiArmor": ("web","smock","wood"),
    "Drone": ("leaf","smock","leaf"),
    "Sniper": ("scarf","leaf","dust"), "Specialist": ("radio","trim","tape"),
    "Mortar": ("cloth","sleeve","tape"),
}


class Kit:
    """One description of a soldier at two levels of detail on the same rig. The fine
    mesh doubles garment sections and ring segments, bevels hard kit and adds small
    fittings; the coarse mesh is the cheap version the game draws from further out."""
    def __init__(self, fine, rival=False, workwear=None):
        self.fine = fine
        self.rival = rival
        self.workwear = workwear
        self.volunteer = workwear is not None and workwear.role=="Line"
        self.work_hat = workwear is not None and workwear.work_hat

    def n(self, count):
        return count+round(count*.5) if self.fine else count

    def rows(self, rows):
        return resample(rows, 2) if self.fine else list(rows)

    def box(self, part, p, size, tile, r=.01, rot=None, top=None):
        rot = rot or rotation()
        if self.fine:
            part.rounded(p, size, tile, r, rot, top)
        else:
            part.block(p, size, tile, min(r, *size[::2])*.9 if r>=.016 else 0, rot, top)


def resample(rows, k):
    """Catmull-Rom between garment sections, so the fine mesh bends smoothly at joints."""
    if k <= 1 or len(rows) < 3:
        return list(rows)
    out = []
    for i in range(len(rows)-1):
        p0, p1, p2, p3 = (rows[min(max(j, 0), len(rows)-1)] for j in (i-1, i, i+1, i+2))
        for j in range(k):
            t = j/k
            out.append(tuple(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3)
                             for a, b, c, d in zip(p0, p1, p2, p3)))
    out.append(rows[-1])
    return out


def garment(part, rows, tile, count=10, rumple=0, kit=None, bands=()):
    rows = kit.rows(rows) if kit else rows
    count = kit.n(count) if kit else count
    start = len(part.verts)
    uv = len(part.uvs)+count
    part.cloth(rows,tile,count)
    # Cut the opposite sleeve/trouser leg from a different part of the print.
    # Keep the density even through the densely sampled knees and elbows.
    if rumple:
        height = rows[-1][1]-rows[0][1]
        x0 = .068+(.142 if rows[0][0]<0 else 0)
        step = 5.1*len(rows)**-.5
        for j in range(1,len(rows)):
            col,row = UNIFORM.tiles["elastic" if j in bands else tile]
            for i in range(count):
                for u,k in ((i,j-1),(i,j),(i+1,j),(i+1,j-1)):
                    v = (rows[k][1]-rows[0][1])/height
                    part.uvs[uv] = ((col+x0+u*.722/count)/UNIFORM.columns,
                                    1-(row+.932-v*.864)/UNIFORM.rows)
                    uv += 1
        for j in range(1,len(rows)-1):
            fold = rumple*.25 if j in bands or j+1 in bands else rumple
            for i in range(count):
                k = start + count*j+i
                x,y,z = part.verts[k]
                # Diagonal compression ridges, smallest on the extended side.
                theta = 2*pi*i/count+pi/2
                a = theta + j*step + rows[j][0]*9
                r = fold*(.6*sin(3*a)+.7*cos(2*theta-j*2.1))
                part.verts[k] = x+r*cos(theta), y+fold*sin(a), z+r*sin(theta)


def panel(part,p,w,h,tile,rot=None,rim="elastic"):
    """One front UV island. A badge on a bevelled box would repeat on every bevel."""
    rot = rot or rotation()
    part.block(p,(w+.008,h+.008,.009),rim,.003,rot)
    k = len(part.verts)
    for x,y in ((-1,-1),(-1,1),(1,1),(1,-1)):
        part.verts.append(Vector(p)+rot @ Vector((x*w/2,y*h/2,-.0055)))
    part.face((k,k+1,k+2,k+3),tile,[(0,1),(0,0),(1,0),(1,1)])


def crown(part,role):
    # Conform the patch to the shell instead of balancing a flat plate on top.
    start = len(part.verts)
    for j in range(5):
        for i in range(5):
            x,z = (i-2)*.024,(j-2)*.026
            y = 1.811-.014*((x/.063)**2+(z/.09)**2)
            part.verts.append((x,y,z-.014))
            if i and j:
                k = start+j*5+i
                # Same orientation as a flat panel rotated onto the crown.
                u,v = i/4,1-j/4
                part.face((k-6,k-1,k,k-5),role,[(u-.25,v+.25),(u-.25,v),(u,v),(u,v+.25)])
                part.smooth.append(len(part.faces)-1)


def tuft(part,p,tip,side,tile):
    # Folded, tapered strips of scrim with two visible sides.
    p,tip,side=map(Vector,(p,tip,side))
    bend=p.lerp(tip,.59)+Vector((0,.012,0))
    for winding in (-1,1):
        k=len(part.verts)
        part.verts.extend((p-side*.6,p+side*.6,bend+side,bend-side,tip+side*.16))
        part.face((k,k+1,k+2,k+3)[::winding],tile)
        part.face((k+3,k+2,k+4)[::winding],tile)


def specials(thigh,kit):
    # Use the outer face of the existing cargo pocket. Its centre travels
    # with the thigh, clear of both knee and hip blends, even without a belt.
    x,y,z=.245,.72,.014
    n=kit.n(6)
    with option(thigh,"Special",range(1,6)):
        thigh.block((.213,y,z),(.034,.097,.079),"web",.006)
        if kit.fine:
            for h in (-.04,.04):
                thigh.block((.218,y+h,z),(.028,.017,.107),"strap")
    with option(thigh,"Special",(1,)):
        # A smoke capsule in a short, bound canvas sleeve.
        thigh.lathe((x,y-.063,z),(x,y+.071,z),
                    [(0,.023),(.1,.033),(.87,.033),(1,.024)],"radio",n,top="steel")
        thigh.pipe((x,y+.021,z),(x,y+.046,z),.034,"binding",n=n)
        kit.box(thigh,(x,y-.026,z),(.071,.079,.077),"bag",.016)
        if kit.fine:
            thigh.pipe((x,y+.046,z),(x,y+.052,z),.034,"linen",n=n)
            thigh.block((x+.035,y-.014,z),(.009,.055,.022),"web")
            thigh.block((x+.041,y+.002,z),(.005,.009,.014),"brass")
    with option(thigh,"Special",(2,)):
        # Rolled dressing, linen ends visible outside the ties.
        thigh.lathe((x,y,z-.065),(x,y,z+.065),
                    [(0,.034),(.11,.042),(.89,.042),(1,.034)],"linen",n)
        for d in (-.04,.04):
            thigh.pipe((x,y,z+d-.008),(x,y,z+d+.008),.043,"strap",n=n)
        panel(thigh,(x+.041,y,z),.043,.043,"Medic",rotation(0,-90),"linen")
    with option(thigh,"Special",(3,)):
        # Brushed flask, insulated cup and a canvas retaining band.
        thigh.lathe((x,y-.073,z),(x,y+.055,z),
                    [(0,.026),(.05,.034),(.82,.034),(1,.023)],"steel",n)
        thigh.pipe((x,y+.047,z),(x,y+.079,z),.03,"carbon",n=n)
        thigh.pipe((x,y-.024,z),(x,y+.009,z),.036,"leather",n=n)
        if kit.fine:
            thigh.pipe((x,y+.043,z),(x,y+.048,z),.03,"brass",n=n)
            thigh.tube([(x,y+.065,z+.024),(x,y+.064,z+.043),
                        (x,y+.047,z+.043),(x,y+.05,z+.026)],.003,"metal",4)
    with option(thigh,"Special",(4,)):
        # Folded paper peeking out from under the folio flap.
        kit.box(thigh,(x,y,z),(.046,.134,.119),"leather",.009)
        thigh.block((x,y+.067,z),(.028,.013,.103),"linen")
        kit.box(thigh,(x+.015,y+.048,z),(.033,.056,.122),"umber",.006)
        thigh.block((x+.032,y+.013,z),(.009,.048,.022),"leather")
        if kit.fine:
            thigh.pipe((x+.036,y+.007,z),(x+.039,y+.007,z),.006,"brass",n=7)
            thigh.block((x+.024,y-.055,z),(.004,.004,.104),"seam")
    with option(thigh,"Special",(5,)):
        turns=3 if kit.fine else 1
        count=12 if kit.fine else 8
        for j in range(turns):
            thigh.tube([(x+.013*(j-1),y+.067*cos(2*pi*i/count),z+.043*sin(2*pi*i/count))
                        for i in range(count+1)],.008 if kit.fine else .014,"trim",5 if kit.fine else 4)
        thigh.block((x,y,z),(.05,.032,.104),"web",.009)
        if kit.fine:
            thigh.tube([(x+.018,y+.06,z-.01),(x+.028,y+.019,z+.005),
                        (x+.029,y-.035,z+.014),(x+.025,y-.055,z+.045)],.006,"strap",5)


def trousers(thigh,shin,pad,x,s,kit):
    # One uninterrupted trouser surface across the knee and boot cuff.
    rings = 11 if kit.fine else 7
    upper = [(.81,.009,.106,.123),(.922,.002,.101,.113),(.976,0,.081,.102)]
    if kit.rival:
        # Field trousers blouse over a high boot, narrowing again behind the pad.
        calf = [(.254,.005,.069,.079),(.285,.01,.089,.099),
                (.31,.01,.091,.106),(.385,.014,.084,.094)]
        garment(shin,[(x,.16,.002,.069,.084),(x,.25,.005,.074,.085),
                      (x,.273,.005,.079,.088)],"leather",kit.n(8))
        shin.pipe((x,.237,.005),(x,.26,.005),.086,"web",n=kit.n(8))
        if kit.fine:
            shin.block((x+s*.086,.248,-.011),(.012,.021,.033),"buckle",.004)
    elif kit.workwear:
        # Straight legs break over the boots instead of tucking into gaiters.
        calf = [(.205,.002,.091,.103),(.237,.009,.087,.099),
                (.27,.004,.094,.102),(.364,.011,.088,.095)]
    else:
        calf = [(.216,.002,.078,.084),(.236,.006,.072,.075),
                (.269,.009,.078,.085),(.35,.018,.083,.091)]
    if kit.fine:
        # The elastic is sewn into the leg. Pinch both hems of each band
        # so the cloth can bunch above and below, even at full knee flex.
        knee = [(.432,.007,.073,.079),(.462,.004,.079,.086),(.487,.002,.081,.089),
                (.52,0,.085,.094),(.563,0,.082,.09),(.588,-.003,.086,.095),
                (.608,-.005,.094,.104),(.686,.004,.097,.106)]
        bands = () if kit.workwear else (7,10)
    else:
        calf = [calf[0],calf[2 if kit.rival else 3]]
        knee = [(.473,.002,.08,.087),(.52,0,.082,.091),(.593,-.005,.093,.104)]
        upper = upper[::2]
        bands = ()
    rows = [(.179,.003,.063,.071),*calf,*knee,*upper]
    trouser = [(x,y,z,w,d) for y,z,w,d in rows]
    for tile,cut in (("cloth",(0,2,5)),("leaf",(1,3,4))):
        with option(thigh,"Dress",cut):
            garment(thigh,trouser,tile,rings,.006,bands=bands)
        if kit.workwear:
            # A double knee follows the original pad joint through a kneel.
            # One leg has been mended with a different scrap of cloth.
            patch = "sleeve" if s<0 else "canvas"
            repair_side = -1 if tile=="cloth" else 1
            with option(pad,"Dress",cut):
                garment(pad,[(x,.435,-.057,.056,.027),(x,.49,-.077,.071,.04),
                             (x,.535,-.079,.073,.045),(x,.607,-.061,.064,.034)],
                        patch if s==repair_side else tile,rings,.003)
    if kit.workwear:
        with option(shin,"Dress",(2,4)):
            garment(shin,[(x,.188,.002,.094,.105),(x,.218,.004,.099,.109),
                          (x,.246,.006,.095,.107)],"roll",rings,.003)
        return
    with option(shin,"Dress",(2,4)):
        # Canvas gaiters: bound mouth, shaped instep, seam down the outside.
        ease=.012 if kit.rival else 0
        garment(shin,[(x,.174,0,.075,.089),(x,.222,.004,.086,.095),
                      (x,.31,.01,.089+ease,.102+ease),(x,.369,.01,.093,.108)],"web",rings,.002)
        if kit.fine:
            garment(shin,[(x,.352,.01,.096,.111),(x,.376,.01,.095,.11)],"strap",rings)
            shin.bar((x+s*.079,.189,0),(x+s*.093,.362,.013),.011,.013,"strap")


def legs(m,side,s,kit):
    x = .098*s
    thigh = m.joint("Leg"+side,(x,.95,0))
    shin = m.joint("Shin"+side,(x,.52,0))
    foot = m.joint("Foot"+side,(x,.095,0))
    m.joint("Toe"+side,(x,.036,-.112))
    pad = m.joint("Pad"+side,shin.pivot)
    trousers(thigh,shin,pad,x,s,kit)
    boot(foot,x,kit)
    if kit.workwear and side=="L":
        return
    # Bellowed cargo pocket with a buttoned flap.
    pocket = (s*.181,.728,.019)
    size = (.062,.162,.143)
    kit.box(thigh,pocket,size,"pocket",.018,rotation(-6))
    kit.box(thigh,(s*.188,.795,.012),(.072,.044,.153),"flap",.012,rotation(-6))
    if kit.fine:
        thigh.lathe((s*.213,.79,-.03),(s*.222,.79,-.03),[(0,.011),(1,.009)],"buckle",6,smooth=False)
        for z in (-.05,.09):
            thigh.rounded((s*.155,.73,z),(.012,.17,.014),"web",.004,rotation(-6))
    if side=="R":
        with mounted(thigh,(pocket[0]+size[0]/2,*pocket[1:])):
            specials(thigh,kit)
    if kit.workwear:
        return
    # A firm shell floats over the flexible straps as the knee folds.
    pad.bulb((x,.519,-.08),(.075,.1,.039),"pad",kit.n(7),5 if kit.fine else 4)
    if kit.fine:
        # Roll the lower edge and the ribs around the knee. Flat corners
        # used to stick through the ground as the wearer leaned forward.
        pad.hull([(.451,.064,.022,.01,x,-.093),(.486,.11,.033,.028,x,-.103),
                   (.54,.123,.041,.027,x,-.106),(.578,.084,.033,.015,x,-.095)],"shell")
        for y,d in ((.491,.121),(.515,.125),(.539,.127)):
            pad.tube([(x+a*.042,y,a*a*.012-d) for a in (-1,-.5,0,.5,1)],.0035,"elastic",5)
    else:
        pad.block((x,.516,-.117),(.091,.043,.009),"web")


def boot(foot,x,kit):
    if not kit.fine:
        garment(foot,[(x,y,z,w,d) for y,z,w,d in (
            (.022,-.053,.064,.135),(.033,-.055,.069,.14),(.073,-.054,.069,.139),
            (.101,-.025,.064,.107),(.146,.004,.058,.078),(.226,.006,.065,.077))],"boot",8)
        foot.block((x,.018,-.05),(.14,.036,.268),"sole",.04)
        foot.block((x,.128,-.085),(.087,.089,.018),"molle",rot=rotation(28))
        foot.block((x,.183,-.056),(.114,.026,.054),"web")
        return

    # One last for the leather and sole. Each station gives depth, half
    # width, tread height and instep height. Flex at the toe pivot.
    contour = [(-.196,.036,.016,.063),(-.178,.059,.009,.086),(-.14,.07,.009,.095),
               (-.112,.073,.009,.103),(-.079,.072,.009,.125),(-.045,.066,.012,.157),
               (-.009,.057,.023,.17),(.014,.063,.009,.168),(.068,.065,.009,.149),
               (.084,.047,.012,.119)]
    sole,upper = [],[]
    for z,w,y,h in contour:
        sole.append([Vector((x+u,v,z)) for u,v in
                     ((-w+.006,y),(-w,y+.005),(-w,.035),(-w+.005,.04),
                      (w-.005,.04),(w,.035),(w,y+.005),(w-.006,y))])
        # Carry the sides up from the welt, then round over the toe box.
        edge = [(w-.005,.036),(w-.004,.049),(w*.87,.049+(h-.049)*.45),
                (w*.64,h-.006),(w*.32,h)]
        upper.append([Vector((x+s*u,v,z)) for s in (-1,1)
                      for u,v in (edge if s<0 else reversed(edge))])
    foot.sweep(sole,"sole",wrap=True)
    start = len(foot.faces)
    leather = {(j,i):"leather" for j in (0,1,2,8) for i in range(10)}
    foot.sweep(upper,"boot",top="leather",side=leather,wrap=True)
    foot.smooth.extend(range(start+1,len(foot.faces)-1))
    garment(foot,[(x,.108,.002,.052,.073),(x,.146,.004,.058,.078),
                  (x,.226,.006,.065,.077)],"boot",kit.n(8))
    for sign in (-1,1):
        for z,w in ((-.166,.052),(-.14,.066),(-.108,.069),(-.076,.068),(-.045,.06),(.026,.058),(.066,.059)):
            foot.block((x+sign*.49*w,.008,z),(w*.9,.016,.019),"tread",.004,rotation(0,sign*16))
        foot.tube([(x+sign*(w-.002),.036,z) for z,w,_,_ in contour[1:-1]],.002,"leather",4)
    foot.rounded((x,.13,-.084),(.077,.108,.024),"elastic",.008,rotation(25))
    # Each lace crosses the tongue through a pair of brass eyelets.
    for sign in (-1,1):
        for i in range(4):
            eye = Vector((x+.034*sign,.098+i*.023,-.11+i*.01))
            foot.pipe(eye+Vector((0,-.005,.012)),eye,.006,"brass",.005,"lining",n=6)
            if i<3:
                foot.tube([eye,(x,eye.y+.011,eye.z-.003*sign),
                           (x-.034*sign,eye.y+.023,eye.z+.01)],.003,"strap",4)
    garment(foot,[(x,.168,.004,.067,.079),(x,.21,.006,.072,.078),(x,.232,.006,.068,.077)],"pad",8,0,kit)


def arms(m,side,s,role,kit):
    x = s*.223
    m.joint("Clavicle"+side,(s*.042,1.404,0))
    sleeve = m.joint("Arm"+side,(x,1.422,0))
    forearm = m.joint("Forearm"+side,(x,1.107,0))
    hand = m.joint("Hand"+side,(x,.837,0))
    blouse = [(x,y,z,w,d) for y,z,w,d in (
        (.84,0,.046,.049),(.89,0,.059,.061),(.914,0,.055,.056),
        (.97,0,.064,.071),(1.043,0,.072,.076),(1.083,.005,.064,.069),
        (1.113,.004,.07,.077),(1.152,0,.069,.071),
        (1.237,0,.072,.08),(1.336,0,.082,.092),(1.404,0,.091,.104),
        (1.461,0,.071,.078),(1.487,0,.035,.045))]
    if kit.rival:
        # A loose overshirt with a gathered cuff. Leave room under the armband.
        blouse[1:5]=[(x,.903,0,.061,.063),(x,.94,.003,.075,.079),
                     (x,.981,.006,.081,.086),(x,1.045,.005,.078,.084)]
        blouse[-2:]=[(x,1.462,.001,.086,.091),(x,1.496,.003,.043,.064)]
        garment(forearm,[(x,.865,0,.059,.062),(x,.886,0,.064,.067)],"strap",kit.n(8))
    elif kit.workwear:
        # A dropped shoulder and loose work sleeves gathered at the wrist.
        blouse[1:5]=[(x,.902,0,.061,.064),(x,.925,0,.076,.08),
                     (x,.981,.003,.078,.086),(x,1.043,.004,.082,.092)]
        blouse[-3:]=[(s*.21,1.393,0,.08,.091),(s*.194,1.434,0,.067,.076),
                      (s*.167,1.458,0,.036,.049)]
        if kit.volunteer and side=="L":
            # Set the turned sleeve lower at the shoulder.
            blouse[-3:]=[(-.22,1.367,0,.079,.09),(-.198,1.417,0,.072,.082),
                          (-.167,1.445,0,.047,.064)]
    # The turned sleeve exposes a thinner knit undershirt at the elbow.
    if not kit.fine:
        blouse=[blouse[i] for i in (0,1,4,6,8,10,12)]
    rings=11 if kit.fine else 7
    with option(sleeve,"Dress",(0,3)):
        garment(sleeve,blouse,LIVERY[role][1],rings,.005)
    with option(sleeve,"Dress",(1,5)):
        garment(sleeve,blouse,"leaf" if role!="Scout" else "sleeve",rings,.004)
    with option(sleeve,"Dress",(2,4)):
        elbow=6 if kit.fine else 3
        garment(sleeve,[(x,y,z,w*.92,d*.92) for x,y,z,w,d in blouse[:elbow+2]],"pad",rings,.002)
        garment(sleeve,blouse[elbow:],"linen" if role=="Medic" else "dust",rings,.006)
        garment(sleeve,[(x,1.086,.002,.07,.078),(x,1.103,0,.082,.089),
                        (x,1.128,0,.083,.09),(x,1.151,0,.072,.079)],"canvas",rings,.003)
        if kit.fine:
            sleeve.block((x+s*.079,1.136,0),(.012,.066,.028),"strap")
    if kit.workwear:
        kit.workwear.sleeve(sleeve,s,kit,rings)
    else:
        with option(sleeve,"Dress",(3,5)):
            ease=.015 if kit.rival else 0
            garment(sleeve,[(x,.968,0,.07+ease,.079+ease),(x,1.012,0,.077+ease,.082+ease)],"strap",rings)
            if kit.fine:
                sleeve.block((x+s*(.071+ease),.992,0),(.024,.032,.046),"buckle",.004)
        if kit.fine:
            garment(sleeve,[(x,.846,0,.052,.056),(x,.866,0,.058,.062),(x,.886,0,.062,.064)],"elastic",8,0,kit)
            if s<0:
                garment(forearm,[(x,.894,0,.064,.066),(x,.924,0,.061,.064)],"buckle",10)
                forearm.pipe((x-.057,.91,0),(x-.073,.91,0),.026,"steel",.023,"lens",n=12)
            # Elbow pad behind the joint, and a sleeve pocket under the ID band.
            sleeve.bulb((x,1.1,.055),(.052,.058,.026),"pad",10,4)
            sleeve.rounded((x+s*.078,1.205,-.004),(.022,.075,.07),"pocket",.008)
            sleeve.rounded((x+s*.09,1.232,-.004),(.01,.022,.072),"flap",.004)
        else:
            sleeve.pipe((x,.844,0),(x,.884,0),.061,"web",n=8)
        garment(sleeve,[(x,1.269,0,.085,.094),(x,1.341,0,.093,.102)],"binding",10,0,kit)
        garment(sleeve,[(x,1.277,0,.087,.096),(x,1.333,0,.094,.104)],"tape",10,0,kit)
        if kit.rival:
            garment(sleeve,[(x,1.239,0,.082,.091),(x,1.254,0,.085,.094)],"tape",10,0,kit)
        if kit.fine or role=="Medic":
            panel(sleeve,(s*.315,1.305,0),.073,.069,role,rotation(0,-s*90))
    if role=="Guard" and (not kit.workwear or side=="L"):
        sleeve.bulb((s*.242,1.406,0),(.105,.101,.122),"pad",kit.n(6),4 if kit.fine else 3)
    elif not kit.workwear:
        with option(sleeve,"Dress",(4,5)):
            garment(sleeve,[(s*.234,1.353,0,.087,.097),(s*.238,1.395,0,.102,.115),
                            (s*.236,1.468,.006,.09,.101),(s*.227,1.501,.009,.048,.064)],"web",rings,.002)
    glove(m,hand,side,s,kit)


def glove(m,hand,side,s,kit):
    x = hand.pivot.x
    fingers = {name:m.joint(name+side,hand.pivot+Vector((s*dx,dy,dz)))
               for name,(_,dx,dy,dz) in DIGITS.items()}
    # The palm arches behind the knuckle line. Leave room inside the cupped
    # hand for fingertips as they fold back in from an open gesture.
    garment(hand,[(x+s*.014,.745,0,.018,.039),(x+s*.012,.761,0,.025,.05),
                  (x+s*.006,.796,0,.032,.051),(x,.851,0,.038,.042)],"glove",7,0,kit)
    if kit.fine:
        # One moulded guard wraps down the sides of the knuckles.
        guard = []
        for z in (.04,.033,.011,-.011,-.033,-.04):
            arch = (z/.04)**2
            edge = .041-.012*arch
            low = .751+.008*arch
            guard.append([Vector((x+s*u,v,s*z)) for u,v in
                          ((edge-.013,low),(edge-.004,low),(edge,low+.005),
                           (edge,.78),(edge-.005,.796),(edge-.014,.796))])
        hand.sweep(guard,"pad",side={(j,2):"shell" for j in range(len(guard)-1)},wrap=True)
    else:
        kit.box(hand,(x+s*.035,.778,0),(.014,.039,.074),"pad")
    thumb = fingers["Thumb"]
    thumb.tube([thumb.pivot,(x-s*.029,.788,-.051),(x-s*.048,.765,-.052),
                (x-s*.051,.751,-.038)],[.018,.014,.012,.009],"grip",7 if kit.fine else 4)
    for i,(length,r) in enumerate(((.077,.011),(.082,.0115),(.076,.0105),(.061,.009))):
        finger = fingers["Index" if i==0 else "Fingers"]
        u,y,_ = finger.pivot
        z = -.033+i*.022
        if kit.fine:
            # Keep the whole section around the second knuckle. Its three
            # rings carry the weight transfer into the distal phalanx.
            finger.cloth([(u,y-d,z,r*w,r*h) for d,w,h in (
                (length,.43,.61),(length-.008,.77,.84),(.045,.91,.9),
                (.036,1,1),(.027,.92,.9),(.005,1.09,1),(-.008,1,1))],"glove",6)
            finger.pipe((u,y-.048,z),(u,y-.056,z),r*.96,"grip",r*.91,n=6)
        elif i<2:
            # A single tapered mitten for the three coupled fingers at mid zoom.
            middle = z if i==0 else .011
            width = .011 if i==0 else .032
            # Taper at the little finger so the palm can plant on its side.
            garment(finger,[(u,y-length,z if i==0 else .007,.008,.01 if i==0 else .022),
                            (u,y-.036,middle,.013,width),(u,y+.005,middle,.014,width)],"glove",5)


def face(h,role,kit):
    skin = {"Scout":"umber","Medic":"ochre","Engineer":"shade",
            "Specialist":"shade","Guard":"ochre","Mortar":"umber"}.get(role,"face")
    masked_scout = role=="Scout" and not kit.workwear
    mask = masked_scout or role in ("AntiArmor","Sniper")
    visor = role in ("Guard","Specialist")
    goggles = masked_scout or role in ("Engineer","AntiArmor","Mortar")
    # Only the catalogue portrait follows the old role defaults. Shared
    # expression, complexion and eyewear islands are modelled just once.
    cover = "beard" if kit.volunteer else "wrap" if mask else ""
    eyewear = "glasses" if kit.work_hat else "visor"
    looks = ((skin,cover,"visor" if visor else "shades" if goggles else ""),
             ("umber","beard",""), ("ochre","",""), ("shade","tash","shades"),
             ("face","wrap",""), ("shade","",eyewear), ("ochre","beard",""),
             ("umber","","glasses"), ("shade","shemagh","shades"), ("face","grey",""),
             ("ochre","","glasses"), ("umber","","shades"))
    assert len(looks)==len(FACES)
    def who(column,*values):
        return [i for i,look in enumerate(looks) if look[column] in values]
    jaw = .066 if role in ("Guard","Line","Engineer","Mortar") else .061
    # Chin, jaw, nasolabial plane, cheekbones, eye sockets and brow ridge.
    rows = [(1.504,-.067,.04,.052),(1.519,-.05,jaw,.082),
            (1.545,-.043,.073,.092),(1.571,-.037,.078,.101),
            (1.599,-.031,.087,.11),(1.619,-.029,.086,.104),
            (1.639,-.028,.087,.111),(1.675,-.021,.09,.108),(1.735,-.016,.085,.094)]
    if not kit.fine:
        rows=[rows[i] for i in (0,3,6,8)]
    for tone in ("face","shade","ochre","umber"):
        with option(h,"Face",who(0,tone)):
            h.cloth([(0,y,z,w,d) for y,z,w,d in rows],tone,24 if kit.fine else 7)
            if kit.work_hat:
                for s in (-1,1):
                    h.bulb((s*.085,1.597,-.012),(.016,.032,.019),tone,kit.n(6),4)
        if not kit.fine:
            continue
        with option(h,"Face",[i for i in who(0,tone) if looks[i][1] not in ("wrap","shemagh")]):
            h.cloth([(0,1.571,-.132,.012,.009),(0,1.578,-.144,.018,.016),
                     (0,1.586,-.146,.016,.021),(0,1.594,-.145,.011,.018),
                     (0,1.62,-.132,.009,.011),(0,1.635,-.128,.01,.01)],tone,10)
    with option(h,"Face",who(1,"beard")):
        h.cloth([(0,1.486,-.074,.038,.051),(0,1.502,-.061,.069,.08),
                 (0,1.524,-.05,.077,.097),(0,1.543,-.039,.079,.105)],"brow",14 if kit.fine else 6)
        if kit.fine:
            for s in (-1,1):
                h.tube([(s*.079,1.591,-.067),(s*.067,1.545,-.096),(s*.033,1.519,-.126)],
                     [.007,.019,.021],"brow")
    for hair,shade in ((("beard","tash"),"brow"),(("grey",),"steel")):
        with option(h,"Face",who(1,*hair)):
            if not kit.fine:
                h.block((0,1.559,-.14),(.062,.012,.014),shade)
                continue
            for s in (-1,1):
                h.tube([(s*.002,1.563,-.14),(s*.019,1.559,-.14),
                        (s*.031,1.552,-.133),(s*.037,1.543,-.125)],
                     [.005,.008,.007,.002],shade)
    if kit.fine:
        with option(h,"Face",who(1,"","tash","grey","beard")):
            for s in (-1,1):
                h.bulb((s*.011,1.578,-.155),(.004,.002,.004),"brow",6,3)
                h.tube([(0,1.551,-.137),(s*.007,1.552,-.137),(s*.016,1.55,-.135),
                        (s*.025,1.548,-.13)],[.0027,.003,.002,.0008],"lip",5)
                h.pipe((0,1.548,-.14),(s*.024,1.547,-.131),.0013,"brow",.0008,n=5)
            h.bulb((0,1.545,-.135),(.021,.004,.0045),"lip",10,4)
    for s in (-1,1):
        with option(h,"Face",who(2,"")):
            if not kit.fine:
                h.bar((s*.014,1.627,-.137),(s*.051,1.63,-.114),.009,.012,"brow")
                continue
            # Recessed, narrow eyes. The upper lid sits just in front of the iris.
            tilt=rotation(0,-s*23)
            h.bulb((s*.033,1.619,-.126),(.016,.0052,.004),"eye",11,4,tilt)
            h.bulb((s*.032,1.619,-.129),(.005,.005,.0031),"iris",10,4,tilt)
            h.bulb((s*.032-.001,1.62,-.132),(.0012,.0012,.001),"light",5,3)
            h.tube([(s*.018,1.619,-.133),(s*.026,1.623,-.132),(s*.035,1.624,-.13),
                    (s*.044,1.622,-.124),(s*.05,1.62,-.116)],
                   [.0006,.0013,.0016,.0012,.0006],"brow",5)
            y=1.64 if role=="Medic" else 1.635
            h.pipe((s*.012,y,-.139),(s*.039,1.641,-.13),.003,"brow",.004,n=6)
            h.pipe((s*.039,1.641,-.13),(s*.058,1.636,-.112),.0039,"brow",.001,n=5)
    # Only the anatomy follows the jaw, nose and crown controls.
    h.anatomy_end = len(h.verts)
    for scarf,color in (("wrap","smock" if role=="Scout" else "scarf"),("shemagh","dust")):
        with option(h,"Face",who(1,scarf)):
            folds=[(0,1.484,-.039,.087,.099),(0,1.511,-.044,.101,.11),
                   (0,1.531,-.046,.095,.106),(0,1.559,-.046,.097,.116),
                   (0,1.573,-.046,.093,.111),(0,1.599,-.044,.09,.115)]
            garment(h,folds if kit.fine else [folds[i] for i in (0,3,5)],color,14 if kit.fine else 7,.002)
            if kit.fine:
                h.tube([(a*.09,1.596-.032*a*a,-.158+.089*a*a) for a in (-1,-.7,-.4,0,.4,.7,1)],
                     .003,"strap")
    shield = who(2,"visor")
    if shield:
        with option(h,"Face",shield):
            # The brow light is the upper rim of the same curved shield.
            rim = [(i*.117/4,-.164+.091*(i/4)**2) for i in range(-4,5)]
            if kit.fine:
                h.tube([(x,1.589,z) for x,z in rim],.006,"carbon")
            if kit.fine or role=="Specialist":
                tile = "light" if role=="Specialist" else "carbon"
                h.tube([(x,1.661,z) for x,z in rim],.006,tile,6 if kit.fine else 4)
            for i,(x,z) in enumerate(rim):
                k = len(h.verts)
                for y in (1.589,1.661):
                    h.verts.append((x,y,z))
                if i:
                    h.face((k-2,k-1,k+1,k),"visor",[((i-1)/8,1),((i-1)/8,0),(i/8,0),(i/8,1)])
                    h.smooth.append(len(h.faces)-1)
    for s in (-1,1):
        with option(h,"Face",who(2,"shades")):
            tilt=rotation(-5,-s*22)
            if kit.fine:
                kit.box(h,(s*.046,1.624,-.134),(.099,.047,.026),"carbon",.01,tilt)
                panel(h,(s*.047,1.625,-.147),.082,.031,"lens",tilt,"metal")
                h.bar((s*.089,1.627,-.112),(s*.095,1.633,-.036),.01,.012,"carbon")
            else:
                h.block((s*.046,1.624,-.134),(.099,.047,.033),"lens",rot=tilt)
        with option(h,"Face",who(2,"glasses")):
            # Smaller round frames, thin brow bar and temple pieces.
            h.pipe((s*.036,1.619,-.134),(s*.039,1.619,-.146),.027,"grip",.024,"lens",n=12 if kit.fine else 6)
            if kit.fine:
                h.bar((0,1.633,-.149),(s*.025,1.632,-.141),.006,.006,"brass")
                h.bar((s*.063,1.627,-.139),(s*.095,1.632,-.039),.007,.006,"brow")


def weather_gear(h,role,kit):
    # Folded neck shade and a short sun brim. Keep the recognition band
    # clear, particularly on the broad hat and the engineer's lamp.
    with option(h,"Face",(3,7,11)):
        garment(h,[(0,1.485,.085,.069,.047),(0,1.548,.078,.084,.063),
                   (0,1.631,.054,.115,.091),(0,1.688,.047,.11,.09)],"smock",13 if kit.fine else 7,.004)
        if role not in ("Sniper","Engineer"):
            garment(h,[(0,1.669,-.061,.116,.157),(0,1.675,-.062,.135,.169),
                       (0,1.686,-.032,.117,.139)],"shell",14 if kit.fine else 8)
    with option(h,"Face",(2,6)):
        # Spare goggles pulled up onto the shell. Follow the curve of the
        # crown, leaving the central embroidered patch readable from above.
        for s in (-1,1):
            y=1.778 if role=="Engineer" else 1.766
            tilt=rotation(37,-s*21)
            if not kit.fine:
                h.block((s*.048,y,-.137),(.099,.047,.029),"visor",rot=tilt)
                continue
            h.bar((s*.085,y,-.112),(s*.122,1.731,-.034),.025,.015,"web")
            kit.box(h,(s*.048,y,-.137),(.099,.047,.029),"grip",.009,tilt)
            panel(h,(s*.052,y+.009,-.149),.077,.032,"visor",tilt,"carbon")
    with option(h,"Face",(1,5,9)):
        # Cut scrim: layered strips catch the light and change the outline
        # of the sides and nape instead of recolouring the entire figure.
        count=15 if kit.fine else 6
        for i in range(count):
            a=pi*(i/(count-1)*1.24-.12)
            tuft(h,(.066*cos(a),1.792,.09*sin(a)-.014),
                 ((.166+.016*(i%2))*cos(a),1.673+.024*(i%3),.187*sin(a)-.014),
                 (.029*sin(a),.005,-.029*cos(a)),("smock","leaf","cloth","web")[i%4])
    with option(h,"Face",(4,8,10)):
        # Folded field notes behind the elastic, with an offset pencil loop.
        kit.box(h,(-.121,1.699,.02),(.024,.095,.089),"pocket",.008,rotation(-12,0,6))
        h.block((-.126,1.749,.012),(.012,.057,.065),"linen",rot=rotation(-12,0,7))
        if kit.fine:
            h.bar((-.137,1.677,-.023),(-.137,1.765,-.039),.008,.009,"wood")
            h.block((-.14,1.708,.02),(.01,.022,.105),"strap",rot=rotation(-6))


def headwear(h,kit,name,replace=None):
    part = authored("Headwear", name if kit.fine else name+"_LOD1")
    start = len(h.uvs)
    h.fit(part,h.pivot,(1,1,1))
    if replace:
        # Move only the selected cloth swatch. Leave elastic and webbing in place.
        old,new = replace
        x,y = UNIFORM.tiles[old]
        tx,ty = UNIFORM.tiles[new]
        for i in range(start,len(h.uvs)):
            u,v = h.uvs[i]
            if int(u*UNIFORM.columns)==x and int((1-v)*UNIFORM.rows)==y:
                h.uvs[i] = u+(tx-x)/UNIFORM.columns,v+(y-ty)/UNIFORM.rows


def headgear(m,role,kit):
    neck = m.joint("Neck",(0,1.462,0))
    garment(neck,[(0,1.414,0,.099,.096),(0,1.466,-.006,.093,.084),
                  (0,1.524,-.009,.07,.083),(0,1.565,-.009,.068,.072)],"collar",10,0,kit)
    for styles,color in (((0,1,3,4,7,9,11),"scarf"),((2,5,6,8,10),"dust")):
        with option(neck,"Face",styles):
            garment(neck,[(0,1.446,-.009,.112,.113),(0,1.467,-.009,.115,.115),
                          (0,1.495,-.016,.104,.108),(0,1.511,-.011,.094,.091)],color,14 if kit.fine else 7,.004)
    h = m.joint("Head",(0,1.531,-.012))
    face(h,role,kit)
    if kit.work_hat:
        # Hair at the nape and temples is exposed below the work caps.
        garment(h,[(0,1.543,.042,.058,.045),(0,1.59,.037,.087,.063),
                   (0,1.645,.012,.096,.092),(0,1.686,.004,.093,.091)],"brow",10,.003,kit)
        with alternatives(h,"Face"):
            kit.workwear.hat(h,kit,role)
        return
    weather_gear(h,role,kit)
    for s in (-1,1):
        h.bar((s*.091,1.658,-.046),(s*.068,1.552,-.085),.014,.013,"strap")
        h.bar((s*.068,1.552,-.085),(s*.036,1.507,-.106),.014,.014,"web")
        if kit.fine:
            h.lathe((s*.081,1.607,-.004),(s*.128,1.607,-.004),
                    [(0,.041),(.18,.048),(.75,.046),(1,.034)],"elastic",12)
            h.pipe((s*.12,1.607,-.004),(s*.132,1.607,-.004),.035,"shell",.027,"grille",n=10)
            h.bar((s*.081,1.589,-.069),(s*.066,1.556,-.086),.019,.016,"buckle")
        else:
            h.bulb((s*.102,1.607,-.004),(.028,.052,.047),"buckle",7,4)
        h.bar((s*.118,1.624,.015),(s*.115,1.703,-.014),.014,.018,"metal")
    if kit.fine:
        h.tube([(.119,1.589,-.036),(.111,1.565,-.107),(.07,1.546,-.155),(.05,1.544,-.161)],.0035,"carbon")
        h.bulb((.039,1.544,-.161),(.016,.008,.009),"grille",7,4)
    if role=="Sniper" and not kit.rival:
        garment(h,[(0,1.66,-.009,.12,.137),(0,1.677,-.017,.195,.214),
                   (0,1.69,-.016,.19,.208),(0,1.711,-.012,.126,.143),
                   (0,1.797,-.009,.113,.123),(0,1.809,-.009,.081,.097)],"leaf",12,.003,kit)
        garment(h,[(0,1.71,-.012,.132,.149),(0,1.745,-.011,.128,.143)],
                "leather" if kit.workwear else "tape",kit.n(12))
        panel(h,(0,1.81,-.011),.092,.092,role,rotation(90,45))
        return
    # Shape the nape and raised brow independently. The shell, binding and
    # recognition stripe follow the same curved hem at both resolutions.
    def shell(rows,tile):
        n=kit.n(12)
        start=len(h.verts)
        h.cloth([(0,y,-.014,w,d) for y,w,d in rows],tile,n)
        for j in range(start,len(h.verts)):
            x,y,z=h.verts[j]
            height=max(0,min(1,(1.765-y)/.095))
            drop=.027+.27*z
            if kit.rival:
                # The rolled rim flares above the ear cups and drops at
                # the nape. Keep the brow clear of the goggles and lamp.
                drop=.021+.16*z+.021*(x/.14)**2
            h.verts[j]=(x,y-height*drop,z)
    cover = {"Medic":"linen","Engineer":"shell","Guard":"pad",
             "Specialist":"canvas","AntiArmor":"smock"}.get(role,"lid")
    dome=[(1.671,.116,.147),(1.704,.121,.149),(1.745,.115,.141),
          (1.778,.094,.117),(1.801,.057,.08),(1.808,.025,.037)]
    if kit.rival:
        dome=[(1.662,.146,.158),(1.681,.135,.15),(1.727,.124,.144),
              (1.765,.104,.124),(1.79,.072,.098),(1.803,.041,.054),(1.808,.018,.026)]
    helmet = "Frontier" if kit.rival else "Union"
    fitted = m.name in ("Line","Guard","Scout")
    for styles,color in (((0,2,5,8,9,11),cover),
                         ((1,3,4,6,7,10),"dust" if role=="Medic" else "leaf" if cover!="smock" else "lid")):
        with option(h,"Face",styles):
            first = len(h.faces)
            if fitted:
                headwear(h,kit,helmet,("lid",color))
            else:
                shell(dome,color)
            if kit.fine and 0 in styles:
                surface = BVHTree.FromPolygons(h.verts,h.faces[first:])
    if fitted:
        headwear(h,kit,helmet+" trim",("tape","binding") if kit.workwear else None)
    elif kit.rival:
        shell([(1.65,.149,.163),(1.657,.157,.169),(1.665,.155,.166),(1.678,.139,.153)],"web")
        shell([(1.682,.14,.156),(1.721,.13,.15)],"tape")
        shell([(1.723,.129,.15),(1.735,.125,.146)],"elastic")
    else:
        shell([(1.666,.118,.15),(1.674,.124,.154),(1.685,.122,.151)],"elastic")
        shell([(1.687,.125,.153),(1.725,.124,.15)],"binding" if kit.workwear else "tape")
    if kit.rival:
        for s in (-1,1):
            h.pipe((s*.116,1.718,-.023),(s*.132,1.718,-.023),.012,"web",.01,"steel",n=kit.n(6))
            if kit.fine:
                for z in (-.078,.062):
                    h.bar((s*.116,1.657,z),(s*.107,1.725,z),.022,.023,"strap",.004)
    crown(h,role)
    if kit.fine:
        for s in (-1,1):
            h.bar((s*.105,1.65,.056),(s*.123,1.697,-.044),.014,.013,"strap")
            h.bar((s*.123,1.697,-.044),(s*.105,1.705,-.09),.013,.012,"buckle")
            h.pipe((s*.118,1.688,-.029),(s*.13,1.688,-.029),.008,"steel",n=6)
            # Seat the cord on this company's actual dome, including the nape.
            path = [(s*.077,1.739,-.113),(s*.084,1.773,-.069),(s*.074,1.794,-.009),
                    (s*.087,1.765,.056),(s*.081,1.717,.097)]
            cord = []
            for sample in resample(path,3):
                p,normal,_,_ = surface.find_nearest(sample)
                cord.append(p+normal*.0027)
            h.tube(cord,.0027,"web",4)
        h.rounded((0,1.692,.134),(.097,.053,.026),"pocket",.011,rotation(15))
        h.rounded((0,1.708,.14),(.097,.018,.028),"flap",.005,rotation(15))
    if role=="Engineer":
        h.hull([(1.669,.224,.114,.04,0,-.14),(1.682,.236,.122,.049,0,-.14),
                (1.69,.218,.092,.04,0,-.13)],"shell")
        kit.box(h,(0,1.721,-.16),(.105,.055,.039),"metal",.011)
        panel(h,(0,1.721,-.182),.074,.029,"lamp")
        for s in (-1,1):
            h.block((s*.048,1.721,-.18),(.009,.04,.008),"brass")
    elif role=="Guard":
        for s in (-1,1):
            kit.box(h,(s*.112,1.591,-.056),(.041,.121,.136),"shell",.016,rotation(-9))
            h.block((s*.135,1.606,-.056),(.006,.028,.11),"tape",rot=rotation(-9))
    elif role=="AntiArmor":
        for s in (-1,1):
            h.bar((s*.086,1.743,-.073),(s*.086,1.779,.022),.034,.034,"shell",.009)
            h.block((s*.087,1.762,-.033),(.039,.015,.043),"wood",rot=rotation(-23))
    elif role=="Specialist":
        for s in (-1,1):
            h.pipe((s*.103,1.623,.009),(s*.144,1.623,.009),.054,"carbon",.046,"tape",n=kit.n(8))
            h.pipe((s*.141,1.623,.009),(s*.15,1.623,.009),.029,"steel",.021,"grille",n=kit.n(8))
    elif role=="Mortar":
        # Hearing defenders parked up on the shell between shots. The band
        # crosses behind the crown patch, so the role still reads from above.
        for s in (-1,1):
            h.pipe((s*.108,1.716,.03),(s*.146,1.71,.03),.044,"carbon",.039,"elastic",n=kit.n(8))
        if kit.fine:
            h.tube([(-.13,1.738,.03),(-.098,1.792,.058),(0,1.818,.078),
                    (.098,1.792,.058),(.13,1.738,.03)],.008,"strap")
        panel(h,(0,1.72,-.164),.073,.061,role,rotation(13),"binding")
    elif role in ("Scout","Sniper"):
        rng = Random(47)
        count=25 if kit.fine else 12
        r=.195 if role=="Sniper" else .159
        for i in range(count):
            a = i*2*pi/count
            p = Vector((.079*cos(a),1.782,.102*sin(a)-.018))
            b = Vector((r*cos(a),rng.uniform(1.688,1.75),.179*sin(a)-.014))
            tuft(h,p,b,(.021*sin(a),.006,-.021*cos(a)),rng.choice(("leaf","smock","bag","pad")))
    else:
        panel(h,(0,1.72,-.164),.073,.061,role,rotation(13),"binding")


def stowage(chest,role,kit,width,top,z):
    # Stow up or to the sides, never deeper than the pack that supports
    # the supine pose. The large role-specific cases have their own tops.
    rack,center = {"Specialist":(1.498,.22),"Sniper":(1.512,z)}.get(role,(top,z))
    # Lay the coil and the blanket side by side. On a case pack use
    # the depth of the narrow centre lid and cant the bottle with its side.
    if role=="AntiArmor":
        length,coil,fold = .29,(-.029,z-.073),(.031,z+.045)
        x,d,lean = .312,z,.04
    else:
        length = .516 if role=="Guard" else max(.36,width+.075)
        coil,fold = (-.105,center),(.086,center)
        x = .158 if role in ("Specialist","Mortar") else .199
        d,lean = .133,.031
    if not kit.volunteer:
        rolls=(0,4) if role in ("Line","Guard") else (4,)
        with option(chest,"Pack",rolls), mounted(chest,(0,rack,center)):
            r=.091 if role=="Guard" else .061
            y=rack+r*.68
            chest.lathe((-length/2,y,center),(length/2,y,center),
                        [(0,r*.68),(.04,r),(.96,r),(1,r*.68)],"roll",kit.n(8),top="web")
            for s in (-1,1):
                chest.pipe((s*length*.265,y,center),(s*length*.335,y,center),r+.004,"web",n=kit.n(8))
                if kit.fine:
                    chest.pipe((s*length*.49,y,center),(s*length*.506,y,center),r*.58,"strap",r*.26,"web",n=9)
    u,v = coil
    with option(chest,"Pack",(1,3)), mounted(chest,(u,rack,v)):
        # A tied coil over the top corner, with the two returning straps.
        y=rack+.008
        n=12 if kit.fine else 7
        for j in range(2 if kit.fine else 1):
            chest.tube([(u+.025*j+.108*cos(2*pi*i/n),y+.064*sin(2*pi*i/n),v-.023+.034*j)
                        for i in range(n+1)],.019 if kit.fine else .026,"strap",5 if kit.fine else 4)
        for s in (-1,1):
            chest.bar((u+s*.068,y+.068,v-.043),(u+s*.068,y-.032,v+.042),.027,.018,"web")
    u,v = fold
    # The paired cases on Mortar Pack5 need the right corner clear.
    blankets = (3,) if role=="Mortar" else (3,5)
    with option(chest,"Pack",blankets), mounted(chest,(u,rack,v)):
        # Folded blanket, cinched down off-centre.
        kit.box(chest,(u,rack+.033,v),(.227,.108,.148),"canvas",.024,rotation(-7,0,-5))
        for strap in (u-.064,u+.069):
            chest.block((strap,rack+.037,v),(.023,.116,.157),"web",.008,rotation(-7,0,-5))
    with option(chest,"Pack",(2,3,4)), mounted(chest,(width*.5,1.25,z)):
        bottle=(x,1.14,d)
        if kit.fine:
            chest.lathe(bottle,(x+lean,1.365,d+.01),
                        [(0,.038),(.06,.052),(.78,.052),(.87,.027),(1,.026)],"shell",9,top="steel")
            chest.pipe((x+lean*.41,1.232,d+.005),(x+lean*.56,1.265,d+.006),.054,"strap",n=9)
        else:
            chest.pipe(bottle,(x+lean,1.355,d+.01),.052,"shell",n=6)


def outerwear(chest,role,kit):
    # Worn over the shoulders, independently of the bag shell.
    with option(chest,"Pack",(2,5)):
        # A rolled waterproof over one shoulder, seen even from the front.
        path=[(.16,1.363,-.14),(.18,1.474,-.074),(.189,1.49,.029),(.17,1.435,.104)]
        chest.tube(path,[.033,.052,.052,.042],"smock",kit.n(7))
        chest.pipe((.181,1.476,-.064),(.183,1.48,-.038),.056,"strap",n=kit.n(8))
        kit.box(chest,(.169,1.412,-.137),(.056,.042,.054),"web",.007,rotation(15))
    with option(chest,"Pack",(1,4)):
        # Loose storm collar over the shoulders. Let it drop further over
        # one side, but keep the chest and sleeve emblems visible.
        k=len(chest.verts)
        garment(chest,[(.009,1.408,-.017,.174,.154),(.014,1.439,-.019,.194,.15),
                       (0,1.476,-.012,.163,.138),(0,1.507,-.007,.12,.123)],"smock",15 if kit.fine else 8,.005)
        for i in range(k,len(chest.verts)):
            x,y,z=chest.verts[i]
            chest.verts[i]=(x,y-(1.51-y)*x*1.5,z)
    if kit.workwear:
        # With no coat the existing shirt straps follow the thinner torso.
        # With no bag both the straps and the shoulder returns disappear.
        with option(chest,"Load",(0,2)):
            front = -.17 if kit.fine else -.15
            for s in (-1,1):
                path = [(s*.13,1.462,-.074),(s*.126,1.394,front+.009),
                        (s*.129,1.306,front-.008),(s*.206,1.205,front*.61),
                        (s*.215,1.162,.061),(s*.119,1.146,.187)]
                for a,b in zip(path,path[1:]):
                    chest.bar(a,b,.036,.015,"leather")
    else:
        with option(chest,"Pack",(3,5)):
            # Canvas crossbody strap following the bag around the front pockets.
            path=[(-.129,1.452,-.119),(-.067,1.353,-.192),(.018,1.259,-.208),
                  (.069,1.206,-.249),(.157,1.099,-.242),(.19,1.051,-.104)]
            for a,b in zip(path,path[1:]):
                chest.bar(a,b,.043,.012,"web")
            if kit.fine:
                chest.rounded((-.046,1.332,-.199),(.055,.031,.018),"steel",.006,rotation(-8,0,42))
    # Keep the Ranger and Warden outlines even when the bag is left behind.
    if role=="Scout" and not (kit.workwear and kit.workwear.role=="Drone"):
        # Break up the shoulder line without obscuring the sleeve colours.
        for s in (-1,1):
            for i in range(6):
                z2 = .048*i-.113
                tuft(chest,(s*.132,1.484,z2),(s*(.321-.005*i),1.389+.018*(i%3),z2+.028),
                     (0,.008,.034),("leaf","dust","bag")[i%3])
    if role=="Sniper":
        count=17 if kit.fine else 11
        for i in range(count):
            a=pi*i/(count-1)
            tuft(chest,(.14*cos(a),1.483,.13*sin(a)),
                 (.355*cos(a),1.17+.048*(i%3),.404*sin(a)),
                 (.068*sin(a),.012,-.068*cos(a)),("leaf","bag","scarf")[i%3])
        chest.pipe((-.234,1.488,.119),(.234,1.488,.119),.066,"scarf",
                   cap="leather" if kit.workwear else "tape",n=kit.n(7))


def fitted_vest(chest,role,kit):
    if kit.fine:
        chest.hull([(1.062,.349,.275,.07,0,0),(1.085,.372,.292,.088,0,0),(1.2,.392,.312,.095,0,0),
                    (1.316,.397,.317,.092,0,0),(1.39,.34,.284,.08,0,0),(1.422,.294,.258,.062,0,0)],"web")
        chest.rounded((0,1.25,-.152),(.29,.3,.034),"canvas",.016)
        panel(chest,(0,1.248,-.169),.263,.273,"molle",rim="web")
        # One row of raised webbing, a zip and an offset woven name strip.
        chest.block((0,1.304,-.177),(.254,.025,.01),"strap")
        chest.block((.037,1.379,-.176),(.145,.016,.012),"zip")
        chest.block((-.041,1.379,-.183),(.012,.021,.012),"steel")
        chest.block((-.048,1.34,-.178),(.069,.024,.01),"trim")
        for i in range(4):
            chest.block((-.065+.011*i,1.341,-.184),(.005,.01,.004),"web")
        for s in (-1,1):
            chest.rounded((s*.193,1.17,0),(.02,.11,.2),"web",.006)
            for y in (1.13,1.2):
                chest.rounded((s*.2,y,0),(.008,.016,.21),"buckle",.003)
    else:
        chest.hull([(1.062,.349,.275,.056,0,0),(1.316,.397,.317,.07,0,0),
                    (1.422,.294,.258,.049,0,0)],"molle")
    front = -.19 if kit.fine else -.17
    for i in range(3 if role=="Scout" else 4):
        x = (i-1.5)*.078
        top = 1.244-.009*((i+len(role))%3)
        kit.box(chest,(x,top-.071,front),(.074,.15,.066),"pocket",.012)
        kit.box(chest,(x,top-.028,front-.031),(.068,.05,.017),"flap",.006)
        chest.block((x,top-.058,front-.044),(.019,.049,.008),"web")
        if kit.fine:
            chest.block((x,top-.063,front-.049),(.025,.018,.007),"buckle")
            chest.block((x,top+.002,front),(.055,.017,.064),"flap",.006)


def field_harness(chest,kit):
    # Two broad canvas bags hung from a V of contrasting leather braces.
    # Keep the front within the existing prone and cross-body strap clearance.
    chest.hull([(1.063,.336,.269,.081,0,0),(1.21,.399,.323,.095,0,0),
                (1.363,.37,.304,.087,0,0),(1.41,.298,.26,.083,0,0)],"smock")
    for s in (-1,1):
        x=s*.087
        chest.bar((s*.13,1.402,-.14),(s*.015,1.251,-.18),.041,.019,"leather")
        chest.bar((s*.015,1.251,-.18),(s*.155,1.18,-.134),.034,.021,"strap")
        kit.box(chest,(x,1.16,-.182),(.164,.151,.081),"canvas",.022)
        kit.box(chest,(x,1.211,-.216),(.158,.067,.027),"flap",.012)
        chest.block((x,1.172,-.23),(.03,.093,.01),"leather")
        chest.pipe((x,1.145,-.231),(x,1.145,-.24),.012,"buckle",.009,"brass",n=kit.n(6))
        if kit.fine:
            for y in (1.192,1.203):
                chest.block((x,y,-.236),(.043,.004,.005),"seam")
            for j in (-1,1):
                chest.bar((x+j*.056,1.107,-.218),(x+j*.056,1.18,-.221),.01,.008,"web")
            chest.bar((s*.169,1.138,-.117),(s*.201,1.163,.064),.042,.016,"web")
    kit.box(chest,(0,1.27,-.186),(.062,.048,.017),"buckle",.006)
    chest.block((0,1.27,-.197),(.037,.02,.009),"brass")
    kit.box(chest,(.047,1.343,-.164),(.089,.072,.039),"web",.006)


def framed_pack(chest,role,kit,width,depth,top,z,back):
    if kit.fine:
        chest.hull([(1.069,width*.84,depth*.82,.05,0,z),(1.09,width*.96,depth*.95,.06,0,z),
                    (1.12,width,depth,.065,0,z),(top-.07,width,depth,.065,0,z),
                    (top-.03,width*.95,depth*.93,.06,0,z),(top,width*.84,depth*.8,.05,0,z)],"bag")
        chest.bulb((0,top-.004,z),(width*.42,.03,depth*.42),"bag",12,4)
        for s in (-1,1) if role!="Mortar" else ():
            chest.rounded((s*(width*.5+.024),1.2,z),(.05,.17,depth*.66),"pocket",.016)
            chest.rounded((s*(width*.5+.027),1.29,z),(.054,.03,depth*.68),"flap",.01)
    else:
        chest.hull([(1.069,width*.87,depth*.87,.043,0,z),
                    (1.11,width,depth,.042,0,z),(top-.062,width,depth,.046,0,z),
                    (top,width*.87,depth*.83,.052,0,z)],"bag")
    kit.box(chest,(0,1.245,back),(.84*width,.239,.092),"pocket",.026)
    if kit.fine:
        chest.rounded((0,1.37,back+.004),(.84*width,.03,.1),"flap",.012)
        chest.tube([(-.052,top-.025,z),(-.041,top+.026,z),(.041,top+.026,z),
                    (.052,top-.025,z)],.009,"strap")
        chest.block((0,1.151,back+.047),(.69*width,.009,.009),"zip")
        with mounted(chest,(.21*width,1.151,back)):
            chest.block((.21*width,1.146,back+.054),(.015,.027,.009),"steel")
    for s in (-1,1):
        x=s*width*.32
        chest.bar((x,1.098,back+.041),(x,top-.034,back+.047),.03,.023,"web")
        if kit.fine:
            chest.bar((x,top-.034,back+.047),(x,top,z),.031,.013,"strap")
        with mounted(chest,(x,1.186,back)):
            kit.box(chest,(x,1.186,back+.057),(.038,.045,.016),"buckle",.005)
            if kit.fine:
                chest.block((x,1.187,back+.068),(.03,.009,.008),"steel")


def field_ruck(chest,kit,width,depth,top,z):
    # Gather the neck of a pear-shaped canvas sack under a separate storm flap.
    # Its rear seam and the outside of the two belts line up with the fitted
    # pack, so the loose kit, role panels and resting contacts share anchors.
    w=width*.5
    back=z+depth*.5
    garment(chest,[(0,1.065,z,w*.64,depth*.35),(0,1.11,z+.018,w,depth*.5+.016),
                   (0,1.2,z+.024,w*1.09,depth*.5+.027),(0,top-.09,z+.019,w,depth*.5+.025),
                   (0,top-.026,z,w*.75,depth*.42),(0,top,z,w*.54,depth*.3)],
            "smock",12 if kit.fine else 8,.005)
    kit.box(chest,(0,top-.053,z+.016),(width*.92,.113,depth+.05),"bag",.041)
    kit.box(chest,(0,top-.099,back+.038),(width*.88,.124,.035),"flap",.017)
    for s in (-1,1):
        x=s*w*.56
        path=[(x,1.103,back+.019),(x,1.199,back+.049),(x,top-.144,back+.059),
              (x,top-.035,back+.056),(x,top+.007,back+.019),(x,top+.008,z-.038)]
        for a,b in zip(path,path[1:]):
            chest.bar(a,b,.026,.012,"leather")
        with mounted(chest,(x,top-.139,back)):
            kit.box(chest,(x,top-.139,back+.062),(.036,.043,.014),"buckle",.005)
            if kit.fine:
                chest.block((x,top-.14,back+.071),(.03,.008,.005),"brass")
        if kit.fine:
            chest.tube([(x,top-.131,back+.067),(s*w*.82,top-.081,back+.043),
                        (s*w*.94,top-.073,z-.024)],.006,"strap",5)
    if kit.fine:
        chest.tube([(-.05,top,z),(-.041,top+.029,z),(.041,top+.029,z),
                    (.05,top,z)],.009,"strap")


def shirt_straps(m,kit,shirt,anchor):
    # With the vest off, follow the actual shirt from shoulder to underarm.
    # Use the same spine blend as the fabric underneath the webbing.
    path = [(1.456,-26),(1.418,-36),(1.353,-45),(1.22,-29),
            (1.192,-16),(1.174,0),(1.175,16),(1.175,34)]
    if kit.fine:
        # Only the finer shirt has a fold under the buckle.
        path.insert(3,(1.28,-40))
    x,y,z = anchor
    for s in (-1,1):
        seam = []
        for height,angle in path:
            a = radians(angle)
            p,out,_,_ = shirt.ray_cast((0,height,0),(s*cos(a),0,sin(a)))
            seam.append((p,out))
        seam.append((Vector((s*x,y,z)),Vector((s,0,0))))
        rings = []
        for i,(p,out) in enumerate(seam):
            along = seam[min(i+1,len(seam)-1)][0]-seam[max(0,i-1)][0]
            across = along.cross(out).normalized()
            edge = across*.02
            rings.append([p-edge,p+edge,p+edge+out*.016,p-edge+out*.016])
            if kit.fine and i==3:
                frame = Matrix((across,out.cross(across),out)).transposed()
                m.rounded(p+out*.016,(.049,.036,.018),"buckle",.004,frame)
        m.sweep(rings,"leather" if kit.workwear else "web",wrap=True)


def vest(chest,role,kit):
    vest_start=len(chest.verts)
    if not kit.workwear:
        for s in (-1,1):
            chest.bar((s*.115,1.306,-.154),(s*.138,1.466,-.09),.063,.042,"strap",.012 if kit.fine else 0)
            kit.box(chest,(s*.128,1.415,-.128),(.071,.039,.04),"buckle",.007,rotation(21))
            if kit.fine:
                chest.bar((s*.119,1.319,-.18),(s*.136,1.46,-.121),.037,.011,"web")
                chest.block((s*.128,1.415,-.151),(.058,.009,.01),"steel",rot=rotation(21))
    if kit.workwear:
        kit.workwear.jacket(chest,kit)
    elif kit.rival:
        field_harness(chest,kit)
    else:
        fitted_vest(chest,role,kit)
    if not kit.volunteer:
        panel(chest,(.047,1.343,-.182 if kit.fine or kit.rival else -.161),.074,.057,role)
    if not kit.workwear or kit.workwear.role in ("Medic","Drone"):
        kit.box(chest,(-.123,1.344,-.186),(.055,.075,.041),"radio",.008,rotation(-9,0,12))
        if kit.fine:
            panel(chest,(-.123,1.344,-.208),.035,.046,"grille",rotation(-9,0,12),"buckle")
            chest.tube([(-.123,1.377,-.19),(-.13,1.43,-.16),(-.14,1.47,-.12),(-.16,1.48,-.07)],.005,"carbon")
    if role=="Guard":
        for s in (-1,1):
            kit.box(chest,(s*.197,1.153,-.051),(.111,.208,.154),"pocket",.02)
    omit(chest,vest_start,3)
    with option(chest,"Load",(3,)):
        if not kit.volunteer:
            panel(chest,(.04,1.337,-.137),.065,.049,role,rotation(0,-7),"web")
        chest.block((0,1.236,-.13),(.016,.158,.012),"seam")


def case_pack(chest,kit):
    # The centre case carries the yoke. Keep the space above it clear
    # between the two canted side cases for the optional rolls.
    width,depth,top,z = .36,.22,1.52,.275
    kit.box(chest,(0,top-.2,z),(width,.4,depth),"bag",.04)
    back = z+depth*.5
    for s in (-1,1):
        kit.box(chest,(s*.115,1.32,back+.007),(.038,.39,.012),"web",.004)
        kit.box(chest,(s*.218,1.33,.276),(.151,.447,.247),"metal",.037,rotation(0,0,-s*10))
        kit.box(chest,(s*.24,1.464,.276),(.156,.062,.254),"wood",.01,rotation(0,0,-s*10))
    kit.box(chest,(0,1.42,back+.02),(.28,.05,.014),"tape",.004)
    return width,top,z,back


def work_bag(chest,kit,width,depth,top,z,back):
    # Both cuts share the rear contact surface.
    w = width*.5
    with option(chest,"Pack",(0,1,4)):
        # A faded canvas knapsack, sagging to one side over a leather base.
        garment(chest,[(-.018,1.072,z,w*.7,depth*.37),(-.015,1.134,z+.026,w,depth*.61),
                       (-.008,1.205,z+.025,w*1.08,depth*.64),(0,top-.095,z,w,depth*.52),
                       (0,top,z,w*.65,depth*.39)],"canvas",kit.n(8),.006)
        garment(chest,[(-.018,1.069,z,w*.72,depth*.39),
                       (-.014,1.13,z+.025,w*1.04,depth*.64)],"leather",kit.n(8))
        # A single storm flap narrows to the clasp.
        chest.hull([(1.216,.093,.028,.008,0,back+.035),
                    (1.292,width*.84,.049,.016,-.016,back+.024),
                    (top-.093,width,.066,.019,-.008,back+.016),
                    (top-.03,width,depth+.043,.037,0,z+.018),
                    (top,width*.76,depth*.87,.026,.018,z+.01)],"bag")
    with option(chest,"Pack",(2,3,5)):
        # A broad book bag, with a folded envelope flap and carry handle.
        chest.hull([(1.077,width,.18,.036,.015,z),(1.118,width+.059,depth+.074,.049,.01,z+.022),
                    (top-.064,width+.022,depth+.047,.035,0,z+.018),
                    (top,width*.83,depth,.029,0,z)],"cloth")
        chest.hull([(1.221,.087,.022,.008,-.014,back+.038),
                    (1.283,width,.039,.014,0,back+.029),(top-.031,width,.053,.018,0,back+.022),
                    (top,width*.84,depth+.058,.026,0,z+.013)],"leather")
        chest.tube([(-.069,top-.012,z),(-.051,top+.033,z),(.051,top+.033,z),
                    (.069,top-.012,z)],.012,"strap",kit.n(5))
    with mounted(chest,(0,1.205,back)):
        kit.box(chest,(0,1.216,back+.055),(.042,.109,.017),"strap",.006)
        chest.pipe((0,1.21,back+.058),(0,1.21,back+.07),.013,"brass",n=kit.n(6))


def backpack(chest,role,kit):
    bag_start=len(chest.verts)
    if role=="AntiArmor":
        width,top,z,back = case_pack(chest,kit)
    else:
        depth,width,top = {"Scout":(.109,.25,1.39),"Guard":(.229,.38,1.502),
                           "Medic":(.254,.395,1.518),"Engineer":(.197,.349,1.438)}.get(role,(.16,.318,1.442))
        z = .123+depth*.5
        back = z+depth*.5
        if kit.volunteer:
            with alternatives(chest,"Pack"):
                work_bag(chest,kit,width,depth,top,z,back)
        elif kit.rival:
            field_ruck(chest,kit,width,depth,top,z)
        else:
            framed_pack(chest,role,kit,width,depth,top,z,back)
    # The return runs into the upper seam, sharing both the bag's shape
    # and its omission. Its shoulder end stays forward of the pack blend.
    seam = width*.25
    for s in (-1,1):
        end = (s*.13,1.462,.055)
        chest.bar((s*seam,top-.052,z),end,.041,.023,"leather" if kit.workwear else "web")
        if kit.workwear:
            chest.bar(end,(s*.13,1.462,-.074),.041,.023,"leather")
    if role in ("Line","Scout","Medic","Engineer"):
        chest.soft_pack = slice(bag_start,len(chest.verts))
    if not kit.volunteer and role not in ("Medic","Specialist","Mortar"):
        with mounted(chest,(0,1.312,back)):
            offset = .004 if role=="AntiArmor" else .053
            panel(chest,(0,1.312,back+offset),.101,.081,role,rotation(0,180))
    stowage(chest,role,kit,width,top,z)
    if role in ("Line","Scout"):
        radios = (2,) if kit.volunteer else (0,2,5)
        with option(chest,"Pack",radios), mounted(chest,(-width*.5,1.294,z)):
            kit.box(chest,(-.149,1.294,.182),(.075,.221,.106),"radio",.012)
            chest.pipe((-.147,1.385,.198),(-.217,1.874 if role=="Scout" else 1.713,.254),.007,"carbon",.004,n=5)
    if role=="Medic":
        with mounted(chest,(0,1.28,back)):
            panel(chest,(0,1.28,back+.06),.175,.175,role,rotation(0,180),"linen")
        with mounted(chest,(0,top,z)):
            panel(chest,(0,top+.024,z),.154,.154,role,rotation(90),"linen")
        for s in (-1,1):
            with mounted(chest,(s*width*.5,1.261,z)):
                kit.box(chest,(s*.21,1.261,z),(.101,.235,.171),"pocket",.03)
    if role=="Engineer":
        if kit.fine:
            with mounted(chest,(-.1,1.29,back)):
                chest.lathe((-.1,1.08,back+.03),(-.1,1.5,back+.03),[(0,.012),(1,.012)],"wood",8)
                chest.rounded((-.1,1.49,back+.03),(.2,.03,.03),"metal",.01,rotation(0,0,6))
        with mounted(chest,(.155,1.176,back)):
            kit.box(chest,(.155,1.176,back+.023),(.178,.222,.154),"leather",.03)
            if kit.fine:
                chest.rounded((.155,1.31,back+.11),(.16,.05,.008),"metal",.003)
            for i in range(3):
                x=.112+i*.041
                tile="metal" if i else "wood"
                if kit.fine:
                    chest.lathe((x,1.25,back+.056),(x,1.36,back+.056),[(0,.013),(1,.013)],tile,8)
                else:
                    chest.block((x,1.299,back+.056),(.026,.108,.026),tile)
    if role=="Specialist":
        for s in (-1,1):
            x=s*.156
            chest.lathe((x,1.083,.324),(x,1.59,.324),
                        [(0,.052),(.1,.082),(.86,.082),(1,.054)],"radio",kit.n(8),top="tape")
            for y in (1.192,1.438):
                chest.pipe((x,y,.324),(x,y+.048,.324),.086,"trim",n=kit.n(8))
        kit.box(chest,(0,1.318,.349),(.163,.289,.078),"tape",.018)
        if kit.fine:
            for j in range(5):
                chest.block((0,1.22+j*.043,.391),(.118,.021,.008),"lens")
    if role=="Mortar":
        mortar_load(chest,kit,width,back,z)
    omit(chest,bag_start,1)
    chest.bag = slice(bag_start,len(chest.verts))
    # Sink the underarm return into the bag where the spine meets the chest.
    return width*.18,1.26,z+.018


def carrier(m,role,kit):
    m.joint("Spine",(0,1.037,0))
    chest = m.joint("Chest",(0,1.239,0))
    # The work smock continues under the belt and the removable chest gear.
    cloth = kit.workwear.fabric if kit.workwear else LIVERY[role][0]
    garment(m,[(0,.86,.01,.138,.095),(0,.922,.013,.192,.128),
                (0,.998,0,.176,.112),(0,1.084,0,.158,.111),
                (0,1.22,0,.183,.129),(0,1.35,0,.208,.135),
                (0,1.411,0,.221,.113),(0,1.468,0,.15,.094)],"dust" if kit.volunteer else cloth,12,.004,kit)
    shirt = BVHTree.FromPolygons(m.verts,m.faces)
    if kit.workwear:
        # The lower half of the jacket follows the hips but comes off with the chest.
        with option(m,"Load",(0,1,2)):
            kit.workwear.hem(m,kit)
    if kit.rival:
        # Flared smock hem with a short button fly under the belt.
        garment(m,[(0,.843,.026,.203,.135),(0,.872,.018,.206,.144),
                   (0,.961,.009,.192,.132),(0,1.033,0,.17,.116)],"smock",12,.005,kit)
        m.block((.022,.922,-.126),(.029,.136,.014),"canvas")
        if kit.fine:
            for y in (.89,.939):
                m.pipe((.022,y,-.131),(.022,y,-.14),.008,"leather",n=6)
    # Riggers belt with its buckle and hip pouches.
    belt_start=len(m.verts)
    if kit.fine:
        garment(m,[(0,.972,.001,.186,.13),(0,1.003,0,.19,.134),(0,1.034,0,.185,.128)],"web",12,0,kit)
        m.rounded((0,1.003,-.137),(.078,.045,.02),"buckle",.006)
        m.rounded((0,1.003,-.149),(.04,.02,.008),"metal",.003)
        for s in (-1,1):
            for i in range(2):
                m.block((s*(.061+i*.062),1.003,-.131+i*.026),(.024,.076,.017),"strap",rot=rotation(0,-s*(15+i*19)))
        # Canteen on the back of the left hip.
        m.lathe((-.15,.905,.11),(-.15,1.045,.11),[(0,.035),(.08,.048),(.85,.048),(.95,.04),(1,.018)],"bag",14)
        m.lathe((-.15,1.045,.11),(-.15,1.07,.11),[(0,.017),(1,.017)],"metal",8)
    else:
        m.block((0,1.003,0),(.366,.062,.264),"web",.073)
        m.block((0,1.003,-.135),(.074,.041,.015),"buckle")
    if not kit.workwear:
        for s in (-1,1):
            kit.box(m,(s*.174,.966,.047),(.085,.119,.134),"pocket",.018)
            if kit.fine:
                m.rounded((s*.178,1.022,.047),(.09,.03,.138),"flap",.01)
    omit(m,belt_start,2)
    vest(chest,role,kit)
    anchor = backpack(chest,role,kit)
    with option(m,"Load",(3,)):
        shirt_straps(m,kit,shirt,anchor)
    outerwear(chest,role,kit)
    if kit.workwear:
        return chest
    # The padded yoke and its company tape stay on when the bag comes off.
    for s in (-1,1):
        chest.block((s*.13,1.462,-.006),(.071,.039,.18),"web",.014 if kit.fine else 0)
        chest.bar((s*.111,1.389,.103),(s*.13,1.462,.061),.058,.027,"web")
        chest.block((s*.13,1.483,.012),(.064,.013,.137),"tape",.006)
        chest.block((s*.13,1.49,.042),(.066,.007,.028),LIVERY[role][2])
    return chest


def mortar_load(chest,kit,width,back,z):
    """Pack 0–2 follow crew slots. Pack 3–5 repeat them with different clothing.
    As with stowage, clear Pack to zero when Load1 folds the whole bag."""
    with option(chest,"Pack",(1,4)), mounted(chest,(0,1.24,back)):
        mortar_plate(chest,kit,back)
    with option(chest,"Pack",(0,3)), mounted(chest,(0,1.28,back)):
        mortar_sling(chest,kit,back)
    with option(chest,"Pack",(2,5)), mounted(chest,(0,1.25,z)):
        mortar_cases(chest,kit,width,z)


def mortar_plate(chest,kit,back):
    plate=back+.052
    chest.lathe((0,1.24,plate),(0,1.24,plate+.03),[(0,.19),(.55,.19),(1,.168)],
                "metal",20 if kit.fine else 10,top="steel")
    chest.lathe((0,1.24,plate+.03),(0,1.24,plate+.07),[(0,.056),(1,.042)],"carbon",10 if kit.fine else 6,top="grille")
    for y in (1.128,1.352):
        chest.block((0,y,plate+.034),(.28,.04,.012),"web")
    if kit.fine:
        for i in range(6):
            a=2*pi*i/6+pi/6
            chest.bar((.06*cos(a),1.24+.06*sin(a),plate+.036),(.17*cos(a),1.24+.17*sin(a),plate+.036),
                      .014,.012,"metal")
        for x in (-.12,.12):
            chest.block((x,1.24,plate+.036),(.034,.05,.012),"buckle")


def mortar_sling(chest,kit,back):
    a,b=Vector((-.243,.958,back+.135)),Vector((.19,1.878,back+.135))
    profile=[(0,.042),(.035,.047),(.07,.044),(.36,.044),(.38,.037),(.94,.037),(.955,.041),(1,.04)]
    chest.lathe(a,b,profile if kit.fine else profile[1:3]+profile[-3:],"carbon",
                12 if kit.fine else 7,top="lens")
    if kit.fine:
        # Cooling rings over the breech end and the carrying handle.
        for i in range(8):
            t=.09+i*.034
            chest.pipe(a.lerp(b,t),a.lerp(b,t+.012),.05,"metal",n=10)
        handle=a.lerp(b,.58)
        chest.tube([handle+Vector((.02,-.04,.03)),handle+Vector((.032,-.015,.062)),
                    handle+Vector((.012,.03,.062)),handle+Vector((0,.045,.03))],.008,"metal",5)
    # Both returns land on the bag itself, even without the round plate.
    for t in (.24,.46):
        q=a.lerp(b,t)
        if kit.fine:
            chest.pipe(a.lerp(b,t-.016),a.lerp(b,t+.016),.046,"web",n=10)
        chest.bar((q.x,q.y,back-.04),(q.x,q.y,q.z),.03,.01,"web")


def mortar_cases(chest,kit,width,z):
    for s in (-1,1):
        x=s*(width*.5+.037)
        chest.lathe((x,1.07,z+.037),(x,1.44,z+.037),[(0,.04),(.03,.046),(.97,.046),(1,.04)],
                    "radio",12 if kit.fine else 7,top="metal")
        for y in (1.15,1.36) if kit.fine else (1.25,):
            chest.pipe((x,y,z+.037),(x,y+.026,z+.037),.05,"web",n=10 if kit.fine else 7)
        if kit.fine:
            chest.pipe((x,1.44,z+.037),(x,1.456,z+.037),.034,"metal",n=8)
            chest.bar((x-s*.03,1.17,z+.037),(s*width*.5,1.17,z+.02),.022,.01,"strap")


# Silhouette extent, half width at rest, and worn paint. The two mesh
# resolutions and the ground pose all use the same outer envelope.
FIELD_KIT = {
    "Drone":(.255,.05,"carbon"),
    "Line":(.654,.047,"radio"), "Scout":(.514,.044,"leaf"),
    "Medic":(.453,.044,"web"), "Engineer":(.562,.051,"shell"),
    "Guard":(.73,.068,"metal"), "AntiArmor":(.706,.087,"radio"),
    "Sniper":(.838,.048,"smock"), "Specialist":(.591,.057,"metal"),
    "Mortar":(.612,.047,"radio")
}


def field_prop(p,role,kit):
    """Solid costume props, with broad value breaks readable at field zoom.
    Keep the company colour on the person and the two glove centres fixed."""
    if role=="Drone":
        kit.box(p,(0,.057,-.133),(.177,.065,.29),"carbon",.013)
        p.block((0,.093,-.133),(.15,.009,.18),"grille")
        for side in (-1,1):
            p.block((0,.02,-.133+side*.133),(.093,.095,.052),"grip",.01)
        return
    end,r,paint=FIELD_KIT[role]
    heavy=role in ("AntiArmor","Guard")
    # Tapered, chamfered profiles along the local forward axis. The last
    # coordinate of a section is its height above the glove.
    def shape(sections,tile):
        p.hull([(z,w,h,min(w,h)*.21,0,y) for z,w,h,y in sections],
               tile,rot=rotation(-90))

    shape([(-.199,.051,.105,.031),(-.165,.06,.097,.037),
           (-.098,.057,.066,.048),(-.018,.043,.043,.061)],paint)
    kit.box(p,(0,.031,.203),(.061,.122,.023),"carbon",.009,rotation(-6))
    shape([(-.059,.044,.052,.061),(-.026,.069,.085,.066),
           (.158,.069,.085,.066),(.217,.051,.064,.072),(.313,.046,.049,.068)],"carbon")
    kit.box(p,(0,-.017,.007),(.044,.119,.047),"grip",.009,rotation(11))
    width=min(.102,r*1.67)
    depth=.101 if heavy else .074
    shape([(.063,width*.67,.045,.022),(.079,width,depth,.003),
           (.163,width,depth+.044,-.018),(.18,width*.8,.054,.014)],paint)
    kit.box(p,(0,-.056,-.134),(width+.004,.072,.091),"carbon",.009,rotation(-12))
    kit.box(p,(0,.044,-.262),(.058,.056,.135),"grip",.013)
    accent="web" if role in ("Scout","Sniper","Medic") else "metal"
    kit.box(p,(0,.104,-.078),(.054,.023,.211),accent,.006)

    if role=="Medic":
        # Compact profile; the medical patches belong on the uniform.
        shape([(.289,.047,.045,.066),(.308,.069,.072,.063),
               (.357,.069,.072,.063),(.39,.044,.045,.067)],paint)
        kit.box(p,(0,.065,-.386),(.041,.042,end-.32),"carbon",.008)
        kit.box(p,(0,.065,-.347),(.074,.079,.021),"strap",.005)
        kit.box(p,(0,.126,-.031),(.048,.037,.064),"carbon",.008)
    else:
        tip=end-(.079 if heavy else .215 if role=="Sniper" else .126)
        h=.118 if heavy else .065
        w=r*1.83 if heavy else .062
        shape([(.292,.053,.046,.067),(.327,w,h,.071),
               (tip-.024,w,h,.071),(tip,w*.81,h*.8,.073)],paint)
        shape([(tip-.014,w*.68,h*.7,.074),(tip+.017,w*.47,h*.43,.074),
               (end-.042,w*.38,h*.373,.074),(end,w*.41,h*.41,.074)],"carbon")
        kit.box(p,(0,.074,-end+.019),(w*.61,h*.54,.046),"metal",.007)
        if heavy:
            for z in (.354,tip-.067):
                kit.box(p,(0,.071,-z),(r*2,h+.014,.034),"carbon",.009)
            kit.box(p,(0,.137,-.415),(.075,.035,.164),"radio",.01)
        elif role in ("Scout","Sniper"):
            for i in range(3 if role=="Sniper" else 1):
                kit.box(p,(0,.07,-.35-i*.084),(.068,.075,.052),
                        "scarf" if i%2 else "smock",.008,rotation(-8))
        elif role=="Mortar":
            # The crew's short carbine: a stubby fore grip under the handguard.
            kit.box(p,(0,.012,-.4),(.032,.074,.036),"carbon",.008,rotation(8))
        if role in ("Sniper","Specialist","Guard"):
            kit.box(p,(0,.139,-.08),(.067,.065,.17 if role=="Sniper" else .092),"carbon",.014)
            kit.box(p,(0,.151,-.07),(.077,.025,.044),accent,.006)
        else:
            kit.box(p,(0,.126,-.031),(.048,.037,.064),"carbon",.008)
        if kit.fine:
            for s in (-1,1):
                # Short runs of fluting catch the raking light and break up the flats.
                for i in range(int((tip-.35)/.026)):
                    p.block((s*w*.5,.078,-.34-i*.026),(.004,h*.36,.011),"carbon",rot=rotation(14))
                if role=="Specialist":
                    p.block((s*(w*.5+.002),.063,-.431),(.005,.011,.107),"brass")
    if kit.fine:
        for s in (-1,1):
            p.rounded((s*.035,.071,-.079),(.007,.048,.157),paint,.003)
            p.block((s*.039,.078,-.095),(.003,.017,.082),"carbon")
            for z in (-.018,-.143):
                p.pipe((s*.037,.07,z),(s*.042,.07,z),.005,"steel",n=6)
            for j in range(3):
                p.block((s*(width*.5+.001),-.009,-.101-j*.022),(.005,.05,.007),"buckle",rot=rotation(-10))
            # Small chipped stencil and cloth binding, not a coloured end cap.
            p.block((s*.039,.058,-.045),(.003,.007,.028),"edge")
        p.rounded((0,.04,.151),(.063,.097,.027),"elastic",.006,rotation(-8))
        for j in range(6):
            p.block((0,.116,-.085-j*.014),(.046,.006,.007),"buckle")


# Place the gloves on the outside of the passenger's sleeve and the
# underside of the knee, not through the centres of the limbs.
WRIST = Vector((-.358,-.336,-.171))
BENT_KNEE = Vector((.366,-.264,-.096))
PASSENGER_GRIP = {"L": WRIST+Vector((.009,-.006,-.042)),
                  "R": BENT_KNEE+Vector((-.022,-.053,-.059))}


def passenger(m,kit):
    """A folded figure draped over the shoulders, still one skinned draw."""
    load = m.joint("Passenger",(0,0,0))
    n = 8 if kit.fine else 5
    # Broad shoulders, cinched waist, hips. The face points in and down.
    load.bulb((-.112,.059,0),(.203,.129,.18),"sleeve",n,5,rotation(0,0,14))
    load.bulb((.123,.052,0),(.169,.134,.158),"cloth",n,4,rotation(0,0,-23))
    load.bar((.025,.07,0),(.081,.061,0),.27,.31,"web",.065)
    load.bulb((-.322,-.04,.007),(.106,.098,.092),"scarf",n,4)
    load.bulb((-.379,-.137,.016),(.091,.097,.092),"shade",n,4)
    load.lathe((-.346,-.094,.013),(-.497,-.061,.013),
               [(0,.121),(.51,.12),(.91,.089),(1,.044)],"lid",n)
    load.pipe((-.355,-.092,.013),(-.394,-.083,.013),.126,"tape",n=n)
    if kit.fine:
        load.pipe((-.341,-.095,.013),(-.356,-.092,.013),.129,"elastic",n=10)
        load.bulb((-.382,-.158,-.066),(.044,.046,.025),"buckle",8,4)
        load.bar((-.396,-.141,-.073),(-.315,-.206,-.031),.015,.013,"strap")
    for s in (-1,1):
        offset = .036*s
        knee = BENT_KNEE if s<0 else (.333,-.217,.093)
        boot = (.398+offset,-.607+offset,s*.102)
        load.lathe((.172,.048,s*.072),knee,[(0,.1),(.58,.094),(1,.079)],"cloth",n)
        load.lathe(knee,boot,[(0,.08),(.36,.085),(1,.058)],"cloth",n)
        load.bulb(knee,(.083,.09,.08),"pad",n,3)
        load.pipe(boot,(boot[0],boot[1]+.127,boot[2]),.067,"boot",.071,n=n)
        load.block((boot[0]+.033,boot[1],boot[2]),(.216,.091,.124),"leather",.039)
        load.block((boot[0]+.033,boot[1]-.046,boot[2]),(.221,.032,.129),"sole",.037)
        elbow = (-.274,-.161+offset,s*.168)
        wrist = WRIST if s<0 else (-.302,-.395,.196)
        load.lathe((-.196,.062,s*.139),elbow,[(0,.084),(.74,.069),(1,.06)],"sleeve",n)
        load.pipe((-.224,-.013,s*.152),(-.244,-.076,s*.158),.085,"tape",n=n)
        load.pipe(elbow,wrist,.069,"sleeve",.048,n=n)
        load.bulb((wrist[0]-.011,wrist[1]-.063,wrist[2]),(.047,.081,.046),"glove",n,4)
        if kit.fine:
            load.pipe(wrist,(wrist[0],wrist[1]-.029,wrist[2]),.054,"elastic",n=n)
            load.block((.256,-.034,s*.154),(.128,.126,.045),"pocket",.016,rotation(0,0,25))
            load.bar((-.216,.107,s*.092),(-.043,.181,s*.106),.047,.043,"strap")


def props(m,role,kit):
    # Decorative game silhouettes. Their local origin is the right glove.
    field_prop(m.joint("Prop",(0,0,0)),role,kit)
    spade = m.joint("Spade",(0,0,0))
    if kit.fine:
        spade.lathe((0,-.53,0),(0,.13,0),[(0,.017),(.9,.018),(1,.02)],"wood",8)
        spade.tube([(-.05,.13,0),(-.05,.2,0),(0,.235,0),(.05,.2,0),(.05,.13,0),(-.05,.13,0)],.011,"grip",6)
        spade.hull([(-.73,.03,.02,.009,0,-.02),(-.7,.15,.026,.009,0,-.014),(-.62,.18,.032,.009,0,-.006),
                    (-.535,.16,.036,.008,0,0),(-.51,.06,.04,.01,0,.004)],"metal")
        spade.lathe((0,-.56,0),(0,-.49,0),[(0,.026),(1,.02)],"metal",8)
    else:
        spade.pipe((0,-.53,0),(0,.16,0),.018,"wood",n=6)
        spade.block((0,.16,0),(.135,.032,.036),"grip")
        spade.hull([(-.725,.084,.024,.009,0,-.017),(-.679,.173,.029,.009,0,-.009),
                    (-.523,.166,.036,.008,0,0)],"metal")
    hammer = m.joint("Mallet",(0,0,0))
    if kit.fine:
        hammer.lathe((0,-.08,0),(0,.25,0),[(0,.019),(.5,.016),(1,.018)],"wood",8)
        hammer.lathe((0,.278,-.08),(0,.278,.08),[(0,.028),(.06,.033),(.94,.033),(1,.028)],"metal",8)
        hammer.lathe((0,-.09,0),(0,-.02,0),[(0,.02),(1,.02)],"grip",8)
    else:
        hammer.block((0,.105,0),(.03,.379,.031),"wood")
        hammer.block((0,.278,0),(.058,.065,.151),"metal")
    passenger(m,kit)


def trooper(role,fine=True,rival=False,workwear=None):
    m = Model(role,UNIFORM)
    m.articulated = True
    m.rival = rival
    kit = Kit(fine,rival,workwear)
    uniform = "Scout" if role=="Drone" else role
    chest = carrier(m,uniform,kit)
    if role=="Drone":
        first=len(chest.verts)
        kit.box(chest,(0,1.287,.318),(.288,.347,.118),"carbon",.02)
        for side in (-1,1):
            chest.block((side*.091,1.287,.38),(.029,.348,.01),"strap")
        chest.block((0,1.34,.385),(.102,.024,.01),"tape")
        omit(chest,first,1)
    for side,s in SIDES:
        legs(m,side,s,kit)
        arms(m,side,s,uniform,kit)
    headgear(m,uniform,kit)
    props(m,role,kit)
    if fine:
        # The cheaper mesh for mid zoom shares this rig and all its takes.
        m.lod1 = trooper(role,False,rival,workwear)
    return m


def distant_person():
    m = Model("DistantPerson",UNIFORM)
    for _,s in SIDES:
        m.bar((s*.098,.94,0),(s*.153,.083,s*.139),.169,.181,"cloth")
        m.block((s*.153,.083,s*.139-.049),(.15,.166,.289),"sole")
        m.bar((s*.222,1.396,-.037),(s*.284,1.121,-.11),.16,.175,"cloth")
        m.block((s*.253,1.313,-.064),(.185,.104,.188),"tape")
        m.bar((s*.284,1.121,-.11),(s*.069,1.14+s*.056,-.376+s*.085),.117,.139,"web")
    m.block((0,1.161,-.047),(.387,.597,.326),"canvas",.056)
    m.joint("Pack",(0,0,0)).block((0,1.254,.171),(.339,.396,.201),"bag")
    m.pipe((0,1.434,-.116),(0,1.712,-.116),.12,"scarf",n=6)
    m.pipe((0,1.637,-.116),(0,1.735,-.116),.157,"tape",n=8)
    m.pipe((0,1.735,-.116),(0,1.806,-.116),.157,"lid",.103,n=8)
    m.bar((.186,1.324,-.121),(-.269,1.003,-.703),.07,.087,"carbon")
    return m


def models():
    for role in LIVERY:
        yield trooper(role)
    yield distant_person()
