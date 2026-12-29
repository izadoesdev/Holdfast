"""The light anti-tank launcher that one man of a rifle squad has on his back. He
is his army's rifleman and keeps the rifle in his hands. He takes the tube to his
shoulder only to fire, and then throws it away: all but the Rebels' RPG-7, which
is loaded again.

It is no part of his skin but a file of its own, `...AntiArmorLight.fbx`, in the
paint of the ordinary soldiers of his army. Its meshes lie in the axes of a Prop
joint that this launcher has to itself:

Carried    as it hangs on his back, sights and grip folded
Ready      as he fires it, and as it lies on the ground afterwards
Far        in place of both from 48 m
Round      the grenade in the RPG-7, until it flies
Strap0..5  the sling round him while it is on his back, over his left shoulder
           and across his chest, one for each cut of pack (wardrobe.PACKS).
           StrapBare is for the man without a pack, Strap0Shirt and so on for the
           one with a pack but no vest. He takes it off with the tube

The points are those of missiles.py: `Prop/Muzzle`, `Prop/Tail`, `Prop/EyeCup`,
`Prop/Cheek`, `Prop/Shoulder`, `Prop/Grip`, `Prop/Support` and `Prop/SupportShift`.
`Chest/Rifle` is where his own rifle hangs meanwhile, `RifleShirt` without a vest,
with the swivels `Rear` and `Front` (`...Shirt`) of its sling. `Chest/SlingRear` and `SlingFront`
(and `...Shirt`) hold the two halves of that sling, each with its origin at the nape
and its z axis to the swivel.
`Chest/Slung0` to `5` and `SlungBare` are its places on the same men's backs: it
lies against the pack, as every bake works out from the two shapes. The RPG-7 is loaded as in `FreeAntiArmorMagazine.fbx`.

On the American and the Russian one the right hand lies over the top of the tube
from the right, thumb behind, where the trigger is. `Grip` then stands there,
turned as that hand is against one round a pistol grip.

Metres from that joint, his right +x, up +y, forward -z. The tube's axis runs
along z at the height AXIS. He rolls the tube in his hands until its sights stand
TILT degrees left of the top, clear of his cheek."""
from collections import namedtuple

import numpy as np

import arms
from arms import mm
from launchers import WEAPONS, band
from missiles import ACROSS, AXIS, FIST, HOLD, LOOKS, MIDDLE, SHOULDER
from soldier import Look, Piece, path, rod, slab, strap, turned

TILT = 32
LEAN = turned("z",TILT)


Carried = namedtuple("Carried","front back axis tube nose",defaults=(None,None))


class Rocket(namedtuple("Rocket","tube ready carried front back radius eye grip support boxes looks cheek far axis nose",defaults=((0,0,0),(300,90,0),AXIS,None))):
    """One launcher: the sculptors of what it always has, of what stands up from
    it to fire and of that folded away. Where it begins and ends and its radius at
    his shoulder, the eyepiece's or peep's rear face, the middle of the right fist
    and its turn in degrees about x, then z, the palm of the left hand, the
    corners of the box round each sculpt, its own paints, how his head is turned
    at the sights as in missiles.py, the triangles each sculpt keeps at 48 m (0: not
    drawn there), how high the axis is, and where a grenade ahead of the tube ends."""
    def spots(self):
        """Its points: the joint each belongs to, its place and its turn."""
        at,(x,z) = self.grip
        plain = np.eye(3)
        return {"Muzzle":("Prop",(0,self.axis,self.front),plain),"Tail":("Prop",(0,self.axis,self.back),plain),
                "EyeCup":("Prop",self.eye,plain),"Shoulder":("Prop",(0,self.axis-self.radius,.240),plain),
                "Grip":("Prop",at,turned("z",z)@turned("x",x)),"Support":("Prop",self.support,plain),
                "SupportShift":("Prop",np.subtract(self.support,HOLD),plain)}


HANGER,ROUND = .026,.10                # The rifle's sling: its width, and how wide it goes round his neck.
BROAD,THICK,WAIST = .034,.004,1.03     # The webbing, and how low it may lie: under that he bends.


def webbing_paint(own,piece):
    """Three corners of plain webbing on the army's sheet, close together in the
    largest face of `piece` that belongs to the strap along the tube. The RPG-7
    has none, so there it is a strap of his own pack."""
    def size(uv):
        (a,b),(c,d),(e,f) = uv[:3]
        return abs((c-a)*(f-b)-(e-a)*(d-b))
    way = np.array((np.sin(np.radians(140)),np.cos(np.radians(140)),0))
    def lies(ids):
        x,y,z = np.mean([piece.points[i] for i in ids],axis=0)
        out = (x,y-own.axis,0)@way
        return out-own.radius>.0025 and np.hypot(x,y-own.axis)-out<.0008 and own.front+.15<z<own.back-.2
    faces = piece.faces if own.tube is None else [f for f in piece.faces if lies(f[0])]
    uv = np.array(max((uv for _,uv in faces),key=size)[:3])
    return [tuple(q) for q in uv.mean(0)+.3*(uv-uv.mean(0))]


def scatter(points,faces,step=.006):
    """Spots all over a mesh, no further apart than `step`."""
    out = []
    corners = np.array([[ids[0],ids[i],ids[i+1]] for ids in faces for i in range(1,len(ids)-1)])
    a,b,c = (np.asarray(points)[corners[:,k]] for k in range(3))
    size = np.maximum.reduce([np.linalg.norm(q,axis=1) for q in (b-a,c-b,a-c)])
    count = np.clip(np.ceil(size/step),1,40).astype(int)
    for n in np.unique(count):
        k = count==n
        for i in range(n+1):
            for j in range(n+1-i):
                out.append(a[k]+(b[k]-a[k])*(i/n)+(c[k]-a[k])*(j/n))
    return np.concatenate(out)


SLANT = np.radians(ACROSS)
UPWARD,ASIDE,REAR = np.array((-np.sin(SLANT),np.cos(SLANT),0)),np.array((np.cos(SLANT),np.sin(SLANT),0)),np.array((0,0,1.))


def stowed(pitch,roll):
    """The tube's axes on his back: muzzle up over his left shoulder, `pitch`
    degrees nearer to him at the top, rolled about its own length."""
    q = np.radians(pitch)
    z = REAR*np.sin(q)-UPWARD*np.cos(q)
    x = np.cross(ASIDE,z)
    r = np.radians(roll)
    return np.column_stack((x*np.cos(r)+ASIDE*np.sin(r),ASIDE*np.cos(r)-x*np.sin(r),z))


def lying(own,tube,back,rolls):
    """With both ends cinched down, bring the middle of the tube as close as
    the two outlines allow. Pulling only at the shoulder levers the tail out."""
    cell = .006
    grid = lambda p:(np.round(p@UPWARD/cell).astype(int)+200,np.round(p@ASIDE/cell).astype(int)+200)
    half = ((own.front if own.nose is None else own.nose)+own.back)/2
    seen = np.full((400,400),-9.)
    np.maximum.at(seen,grid(back-(0,MIDDLE,0)),back[:,2])
    centred = tube-(0,own.axis,half)
    best = None
    for roll in rolls:
        for pitch in range(-6,22):
            turn = stowed(pitch,roll)
            p = centred@turn.T
            deep = (seen[grid(p)]-p[:,2]).max()
            if best is None or deep<best[0]-1e-4:
                best = deep,roll,turn
    deep,roll,turn = best
    return np.array((0,MIDDLE,deep))-turn@(0,own.axis,half),turn,roll


# While he works the launcher his own rifle hangs across his belly, muzzle to his
# left and a little down. There it is clear of the tube, both arms and a raised
# thigh on all four armies, standing and kneeling. From the chest joint.
HANGS,DIPS = -.20,np.radians(10)


def hanging(rifle,back,body,chest):
    """Where the rifle's Prop joint comes when it lies against his front, and its
    turn. `rifle` are spots all over it in that joint's axes."""
    cell = .008
    away = np.array((0,0,-1.))
    ahead = np.array((-np.cos(DIPS),-np.sin(DIPS),0))
    turn = np.column_stack((away,np.cross(away,ahead),-ahead))
    middle = np.array((0,chest+HANGS,0))
    centre = (rifle.min(0)+rifle.max(0))/2
    grid = lambda p:tuple(np.round(p[:,:2]/cell).astype(int).T+200)
    front = np.concatenate((back,body))
    front = front[np.abs(front[:,1]-middle[1])<.4]-middle
    seen,under = np.full((400,400),9.),np.full((400,400),-9.)
    np.minimum.at(seen,grid(front),front[:,2])
    p = (rifle-centre)@turn.T
    np.maximum.at(under,grid(p),p[:,2])
    both = (seen<8)&(under>-8)
    return middle+(0,0,(seen-under)[both].min()-.002)-turn@centre,turn


def strap_round(own,seat,body,webbing):
    """Wrap the sling around the dressed trunk in the plane of the tube.
    Use the whole outline even when the only removable load is a small pouch."""
    at,turn = seat
    aside = (at+turn@(0,own.axis,0))@ASIDE
    axis = lambda up:next(q for q in [at+turn@(0,own.axis,0)] for q in [q+turn[:,2]*((up-q@UPWARD)/(turn[:,2]@UPWARD))])
    flat = lambda p:np.column_stack((np.atleast_2d(p)@REAR,np.atleast_2d(p)@UPWARD))
    trunk = flat(body[np.abs(body@ASIDE-aside)<BROAD/2+THICK])
    front = (at+turn@(0,own.axis,own.front+.09))@UPWARD
    rear = (at+turn@(0,own.axis,own.back-.15))@UPWARD
    middle = np.array((0,MIDDLE,0))@UPWARD
    waist = middle+(WAIST-MIDDLE)/np.cos(SLANT)
    # Equal pulls either side of the bearing, halfway out to shoulder and waist.
    span = min(min(front,trunk[:,1].max())-middle,middle-max(rear,waist))
    assert span>=BROAD,"no room for the two sling attachments"
    a,b = (tuple(np.round(flat(axis(up))[0],4)) for up in (middle+span/2,middle-span/2))
    points = sorted({a,b,*map(tuple,np.round(trunk[trunk[:,1]>waist-.03],4).tolist())})
    def chain(points):
        out = []
        for q in points:
            while len(out)>1 and (out[-1][0]-out[-2][0])*(q[1]-out[-2][1])-(out[-1][1]-out[-2][1])*(q[0]-out[-2][0])<=0:
                out.pop()
            out.append(q)
        return out[:-1]
    ring = chain(points)+chain(points[::-1])
    for q in (a,b):
        assert q in ring,"the pack hides an end of the sling"
    i,j = ring.index(a),ring.index(b)
    ways = [(ring[i:]+ring[:i])[:(j-i)%len(ring)+1] for i,j in ((i,j),(j,i))]
    # One way goes round him, the other straight along the tube.
    way = np.array(min(ways,key=lambda w:min(x for x,_ in w)))
    # Its inner face is never seen.
    return ribbon(way,(REAR,UPWARD,ASIDE),ASIDE*aside,(at,turn),BROAD,webbing_paint(own,webbing))


def ribbon(way,axes,origin,seat,broad,paint,back=False):
    """Webbing along `way`, corners in the plane of the first two `axes` through
    `origin`, bulging away from what it goes round. Drawn in the axes of `seat`,
    a place and a turn. `back` also draws the side that lies on him."""
    from people import Garment
    # Corners a few millimetres apart would only crumple it.
    keep = [0]
    for i in range(1,len(way)-1):
        if np.linalg.norm(way[i]-way[keep[-1]])>.022 and np.linalg.norm(way[i]-way[-1])>.022:
            keep.append(i)
    way = way[[*keep,len(way)-1]]
    along = np.gradient(way,axis=0)
    out = np.column_stack((along[:,1],-along[:,0]))
    out /= np.linalg.norm(out,axis=1)[:,None]
    if (out*(way-way.mean(0))).sum()<0:
        out = -out
    at,turn = seat
    world = lambda q:q[:,:1]*axes[0]+q[:,1:]*axes[1]
    way,out,side = world(way)+origin,world(out),axes[2]*broad/2
    # The edges lean inwards, so they catch the light.
    rows = [way+out*.0005-side,way+out*THICK-side*.94,way+out*THICK+side*.94,way+out*.0005+side]
    points = (np.stack(rows,1).reshape(-1,3)-at)@turn
    out,across = out@turn,axes[2]@turn
    faces = []
    for i in range(len(way)-1):
        for k in range(4 if back else 3):
            q = 4*i+k,4*i+(k+1)%4,4*i+4+(k+1)%4,4*i+4+k
            facing = np.cross(points[q[1]]-points[q[0]],points[q[3]]-points[q[0]])@(-out[i] if k==3 else out[i]+(k-1)*across)
            q = q if facing>0 else q[::-1]
            faces += [((q[0],q[1],q[2]),paint),((q[0],q[2],q[3]),paint)]
    return Garment(None,faces,range(len(faces)),points,None)


def sling_paint(rifle,seen):
    """Three corners of plain webbing from the sling on his own rifle. That one is
    painted on, `seen` best at this height and length on his left side."""
    corners = np.array([[rifle.points[i] for i in ids[:3]] for ids,_ in rifle.faces])
    flat = corners[:,:,1:]
    a,u,v = flat[:,0],flat[:,1]-flat[:,0],flat[:,2]-flat[:,0]
    q = seen-a
    with np.errstate(divide="ignore",invalid="ignore"):
        area = u[:,0]*v[:,1]-u[:,1]*v[:,0]
        s,t = (q[:,0]*v[:,1]-q[:,1]*v[:,0])/area,(u[:,0]*q[:,1]-u[:,1]*q[:,0])/area
    within = np.column_stack((1-s-t,s,t))
    hit = np.nan_to_num(within,nan=-1,posinf=-1,neginf=-1).min(1)>=0
    # Of the faces behind one another there, the leftmost is the one seen.
    face = min(np.flatnonzero(hit),key=lambda i:within[i]@corners[i,:,0])
    uv = np.array(rifle.faces[face][1][:3])
    return [tuple(q) for q in within[face]@uv+.03*(uv-uv.mean(0))]


def nape_of(trunk):
    """Where the sling of the rifle in front of him crosses his collar behind."""
    behind = trunk[(np.abs(trunk[:,0])<.03)&(np.abs(trunk[:,2]-ROUND)<.012)]
    return np.array((0,behind[:,1].max()+.002,ROUND))


def strand(end,nape,trunk,paint):
    """Half of the sling he hangs his rifle from: from its swivel at `end` up the
    chest, over the shoulder beside his neck and onto his collar at the nape, drawn
    taut over the corners of `trunk`. Its seat, at the nape with the z axis to the
    swivel, and the webbing in those axes. The game turns and stretches it about
    the nape to follow the rifle."""
    shoulder = np.array((np.copysign(ROUND,end[0]),nape[1]+.03,0))
    along = nape-end
    length = np.linalg.norm(along)
    along = along/length
    side = np.cross(along,shoulder-end)
    side /= np.linalg.norm(side)
    out = np.cross(side,along)
    q = trunk-end
    near = q[(np.abs(q@side)<HANGER/2+.004)&(q@along>.01)&(q@along<length-.004)&(trunk[:,2]<ROUND+.01)]
    points = sorted({(0.,0.),(round(float(length),4),0.),*map(tuple,np.round(np.column_stack((near@along,near@out)),4).tolist())})
    way = []
    for p in points:
        while len(way)>1 and (way[-1][0]-way[-2][0])*(p[1]-way[-2][1])-(way[-1][1]-way[-2][1])*(p[0]-way[-2][0])>=0:
            way.pop()
        way.append(p)
    turn = np.column_stack((np.cross(out,-along),out,-along))
    return (nape,turn),ribbon(np.array(way),(along,out,side),end,(nape,turn),HANGER,paint,True)


def atop(out,z,x=0,lean=LEAN):
    """A spot `out` from the tube's axis on the side its sights are on."""
    return np.array((0,AXIS,z))+lean@(x,out,0)


def octagon(c,z0,z1,r,material,r1=None,edge=.003):
    """An eight-sided collar round the tube, `r` from the axis to a flat."""
    x,y = np.abs(c.x),np.abs(c.y-AXIS)
    flat = r+((r if r1 is None else r1)-r)*np.clip((c.z-z0)/(z1-z0),0,1)
    u = np.maximum(np.maximum(x,y),(x+y)*np.sqrt(.5))-flat+edge
    v = np.abs(c.z-(z0+z1)/2)-(z1-z0)/2+edge
    c.add(np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-edge,material)


def around(c):
    """How far each point lies from the tube's axis, and its degrees from the
    top, left counted positive."""
    return np.hypot(c.x,c.y-AXIS),np.degrees(np.arctan2(-c.x,c.y-AXIS))


def webbing(c,z,end,r,loop):
    """The sling lies along the tube, low on the right where neither hand is, and
    hangs slack behind his shoulder. `loop` are the ends of that slack part."""
    way = np.array((np.sin(np.radians(140)),np.cos(np.radians(140)),0))
    t = np.linspace(0,1,5 if c.plain else 11)
    lying = [np.array((0,AXIS,at))+way*(r+.002) for at in np.linspace(z,loop[0],3 if c.plain else 9)]
    slack = [np.array((0,AXIS,loop[0]+(loop[1]-loop[0])*k))+way*(r+.002+.052*np.sin(np.pi*k)**1.3) for k in t[1:]]
    last = np.array((0,AXIS,end))+way*(r+.002)
    c.add(strap(c.p,lying+slack+[last],.030,.007 if c.plain else .003,way),"sling")
    if c.plain:
        # Nor may a crevice stay open under it.
        for a,b in ((lying[0],lying[-1]),(slack[-1],last)):
            c.add(strap(c.p,(a-way*.0045,b-way*.0045),.029,.009,way),"sling")
    for at in (z,end):
        c.add(slab(c.p,np.array((0,AXIS,at))+way*(r+.002),(.019,.0045,.007),.002,turned("z",-140)),"park")


def leaf(c,at,half,holes,material="black"):
    """A sight standing up from the tube, with openings of (height above its
    middle, half width, half height)."""
    c.add(slab(c.p,at,half,.0008 if half[2]<.003 else .002),material)
    for y,x_,y_ in holes:
        if y_>.004 or not c.plain:
            c.cut(slab(c.p,np.add(at,(0,y,0)),(x_,y_,.02),min(x_,y_)*.6),material=material)


# M136 AT4, 1,020 mm. Lengths from a level photograph with that as the scale, the
# hands and the eight-sided guards from the men who fire it:
# https://commons.wikimedia.org/wiki/File:Pansarskott_m1986_AM.126306_(1).jpg
# https://commons.wikimedia.org/wiki/File:AT4_2.jpg
# https://commons.wikimedia.org/wiki/File:M136A1_AT4CS-RS.jpg
A_FRONT,A_BACK = -.350,.670
A_EYE = tuple(atop(.0475,.050)+(0,.044,0))


def at4_tube(c):
    p = c.p
    f = lambda z:A_FRONT+z
    band(c,AXIS,f(.020),f(.930),.0455,"tube")
    band(c,AXIS,f(.795),f(.935),.0478,"tube")
    octagon(c,f(0),f(.030),.0600,"rubber")
    band(c,AXIS,f(.026),f(.052),.0500,"rubber")
    octagon(c,f(.924),f(1.004),.0470,"rubber",.0650)
    octagon(c,f(1.000),f(1.020),.0685,"rubber")
    # Boxes that shut over the front and the rear sight.
    c.add(slab(p,atop(.0525,f(.331)),(.0195,.0105,.061),.004,LEAN),"receiver")
    c.add(slab(p,atop(.0500,f(.122)),(.0160,.0085,.045),.003,LEAN),"receiver")
    # The striker's long housing on the right, the trigger ahead of it.
    low = turned("z",-52)
    c.add(slab(p,atop(.0440,f(.758),0,low),(.0240,.0100,.152),.004,low),"receiver")
    c.add(slab(p,atop(.0450,f(.500),0,low),(.0200,.0085,.112),.003,low),"receiver")
    c.add(rod(p,atop(.040,f(.461),-.004,low),atop(.0565,f(.461),-.004,low),.0165),"receiver")
    c.add(path(p,(atop(.052,f(.522),.012,low),atop(.0585,f(.522),-.004,low),atop(.0555,f(.532),-.020,low)),(.0042,.0040,.0050)),"black")
    for z in (.575,.768):
        band(c,AXIS,f(z-.011),f(z+.011),.0472,"park")
    webbing(c,f(.090),f(.870),.0455,(f(.655),f(.850)))
    c.cut(rod(p,(0,AXIS,f(-.002)),(0,AXIS,f(.008)),.0425),material="film")
    c.cut(rod(p,(0,AXIS,f(.950)),(0,AXIS,f(1.022)),.0360,.0570),material="soot")
    if c.plain:
        return
    out,angle = around(c)
    skin = np.maximum(.0440-out,out-.0480)
    # Wound glass fibre: the ridges run round it, never quite level.
    c.d += np.where(skin<0,.00022*np.sin(c.z*1180+1.6*np.sin(c.z*61))*np.clip((f(.79)-c.z)/.004,0,1),0)
    c.stain(np.maximum(np.abs(c.z-f(.232))-.0150,skin),"black")
    for z in (.2145,.2495):
        c.stain(np.maximum(np.abs(c.z-f(z))-.0022,skin),"yellow")
    c.add(rod(p,atop(.056,f(.461),-.004,low),atop(.0600,f(.461),-.004,low),.0062),"red")
    c.add(slab(p,atop(.0560,f(.409),.012,low),(.0085,.0050,.0140),.002,low),"red")
    # Panels between the ribs of the rear guard, louvres on both sight boxes.
    for k in range(8):
        turn = turned("z",45*k)
        c.cut(slab(p,(0,AXIS,f(.968))+turn@(0,.0575,0),(.0165,.0034,.022),.002,turn@turned("x",-13)))
    for z in np.arange(.284,.380,.011):
        c.cut(slab(p,atop(.0635,f(z)),(.0150,.0016,.0022),.0008,LEAN))
    for z in (.815,.915):
        for a in (-96,-20,38,110,170):
            way = turned("z",a)
            c.add(rod(p,atop(.0470,f(z),0,way),atop(.0490,f(z),0,way),.0038),"steel")
    # Three small pictures of the hold at the front, printed rows behind his cheek.
    for z in (.086,.122,.158):
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(z))-.0085,np.abs(angle-92)-10),skin),"label")
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(z))-.0070,np.abs(angle-92)-8.2),skin),"tube")
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(z)-.001)-.0028,np.abs(angle-92)-4),skin),"label")
    for k,a in enumerate((62,71,80,89,98)):
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(.700))-.050+.009*(k%3),np.abs(angle-a)-1.7),skin),"label")


def at4_ready(c):
    f = lambda z:A_FRONT+z
    for z,h,half in ((.397,.044,.0125),(.074,.040,.0100)):
        foot = atop(.0475,f(z))
        c.add(slab(c.p,foot,(half+.001,.0080,.0060),.002),"black")
        leaf(c,foot+(0,h/2+.006,0),(half,h/2+.008,.0022),((.016,.0030,.0030),) if half>.012 else ((.012,.0032,.0100),))


AT4 = Rocket(at4_tube,at4_ready,None,A_FRONT,A_BACK,.0455,A_EYE,((.024,.116,.083),(90,34)),(-.014,.040,-.175),
             (((-.082,.004,-.358),(.082,.180,.678)),((-.050,.120,-.290),(-.006,.206,.062)),None),
             dict(tube=Look("4b5038",.50,.06,.5,.10,.05,"7f8069"),receiver=Look("434a34",.46,.12,.5,.08,.04,"83846f"),
                  rubber=Look("1b1c1d",.72,0,.35,.10,.05),black=Look("191a1b",.46,.05,.3,.06,.03),park=Look("6c7060",.42,.5,.5,.08,.04),
                  film=Look("57503f",.34,.05,.2,.08,.05),yellow=Look("b0932f",.6,0,.4,.1,.05),red=Look("a5352b",.5,0,.3,.06,.04),
                  label=Look("cfcab2",.66,0,.5,.10,.06),sling=Look("45492f",.92)),
             cheek=(-18,-25,-25))


# RPG-26, 770 mm and 72.5 mm calibre. Lengths from a level photograph, sights,
# sling and hands from the men who carry and aim it:
# https://commons.wikimedia.org/wiki/File:Tula_State_Museum_of_Weapons_(79-59)_(cropped)_RPG-26.jpg
# https://commons.wikimedia.org/wiki/File:ReconCompany4thOTBr28.jpg
# https://commons.wikimedia.org/wiki/File:ReconCompany4thOTBr04.jpg
R_FRONT,R_BACK = -.340,.430
R_EYE = tuple(atop(.0390,.053)+(0,.051,0))


def rpg26_tube(c):
    p = c.p
    f = lambda z:R_FRONT+z
    band(c,AXIS,f(.010),f(.750),.0385,"tube")
    c.add(rod(p,(0,AXIS,f(0)),(0,AXIS,f(.014)),.0545,edge=.004),"rubber")
    band(c,AXIS,f(.012),f(.034),.0445,"rubber",.0400)
    band(c,AXIS,f(.032),f(.058),.0400,"receiver")
    band(c,AXIS,f(.303),f(.319),.0412,"receiver")
    band(c,AXIS,f(.688),f(.748),.0404,"receiver")
    c.add(rod(p,(0,AXIS,f(.744)),(0,AXIS,f(.770)),.0480,edge=.004),"rubber")
    # The firing mechanism on top, with the striker's thin tube behind it, let
    # into the big one: two that only touch cannot be thinned.
    c.add(slab(p,atop(.0520,f(.343)),(.0155,.0150,.060),.004,LEAN),"black")
    c.add(slab(p,atop(.0690,f(.322)),(.0085,.0030,.036),.002,LEAN),"black")
    c.add(rod(p,atop(.0452,f(.400)),atop(.0452,f(.742)),.0082),"tube")
    if c.plain:
        c.add(slab(p,atop(.0400,f(.571)),(.0070,.0050,.171),.001,LEAN),"tube")
    c.add(rod(p,atop(.0465,f(.396)),atop(.0465,f(.414)),.0100),"steel")
    c.add(slab(p,atop(.0440,f(.716)),(.0140,.0070,.018),.002,LEAN),"receiver")
    webbing(c,f(.044),f(.716),.0390,(f(.600),f(.700)))
    c.cut(rod(p,(0,AXIS,f(-.002)),(0,AXIS,f(.006)),.0370),material="film")
    if c.plain:
        return
    out,angle = around(c)
    skin = np.maximum(.0370-out,out-.0394)
    c.stain(np.maximum(np.abs(c.z-f(.240))-.0085,skin),"black")
    # The black plate on the left: which way it fires, and six pictures how.
    c.stain(np.maximum(np.maximum(np.abs(c.z-f(.4575))-.1110,np.abs(angle-103)-44),skin),"label")
    c.stain(np.maximum(np.maximum(np.abs(c.z-f(.4575))-.1095,np.abs(angle-103)-41.6),skin),"plate")
    c.stain(np.maximum(np.maximum(np.abs(c.z-f(.386))-.0230,np.abs(angle-83)-3),skin),"label")
    c.stain(np.maximum(np.maximum(np.abs(angle-83)-(c.z-f(.355))*640,f(.355)-c.z),np.maximum(c.z-f(.371),skin)),"label")
    for k in range(6):
        z = f(.434+.0245*k)
        c.stain(np.maximum(np.maximum(np.abs(c.z-z)-.0102,np.abs(angle-88)-14),skin),"label")
        c.stain(np.maximum(np.maximum(np.abs(c.z-z)-.0092,np.abs(angle-88)-12.4),skin),"plate")
        c.stain(np.maximum(np.hypot(c.z-z-.0015*(k%3-1),(angle-88)*.00067)-.0040,skin),"label")
    for a in (112,120,128,136):
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(.492))-.071+.0004*(a%7),np.abs(angle-a)-1.5),skin),"label")
    # The pin's ring, screws round both collars, ribs of the rear cover.
    at = atop(.0585,f(.322),.019)
    ring = [at+(0,.0105*np.cos(t),.0105*np.sin(t)) for t in np.linspace(0,2*np.pi,15)]
    c.add(path(p,ring,(.0016,)*len(ring),.0004),"steel")
    for z in (.044,.700,.736):
        for a in range(-150,181,47):
            way = turned("z",a)
            c.add(rod(p,atop(.0396,f(z),0,way),atop(.0412,f(z),0,way),.0024),"steel")
    for k in range(6):
        c.add(slab(p,(0,AXIS,f(.7705)),(.0420,.0016,.0018),.0008,turned("z",30*k)),"rubber")


def rpg26_ready(c):
    f = lambda z:R_FRONT+z
    foot = atop(.0390,f(.045))
    c.add(slab(c.p,foot,(.0125,.0060,.0080),.002),"black")
    c.add(slab(c.p,foot+(0,.013,0),(.0055,.0120,.0022),.001),"black")
    leaf(c,foot+(0,.052,0),(.0150,.0300,.0022),((-.0195,.0112,.0052),(-.0065,.0112,.0052),(.0065,.0112,.0052),(.0195,.0112,.0052)))
    foot = atop(.0390,f(.391))
    c.add(slab(c.p,foot+(0,.032,0),(.0110,.0340,.0024),.001),"black")
    if not c.plain:
        for y in (.039,.051,.060):
            c.cut(rod(c.p,foot+(0,y,-.01),foot+(0,y,.01),.0020),material="black")


def rpg26_carried(c):
    f = lambda z:R_FRONT+z
    c.add(slab(c.p,atop(.0412,f(.078)),(.0150,.0026,.0360),.001,LEAN),"black")
    c.add(slab(c.p,atop(.0412,f(.422)),(.0110,.0026,.0300),.001,LEAN),"black")
    for k in range(0 if c.plain else 4):
        c.cut(slab(c.p,atop(.0425,f(.062+.0145*k)),(.0112,.0024,.0052),.001,LEAN),material="black")


RPG26 = Rocket(rpg26_tube,rpg26_ready,rpg26_carried,R_FRONT,R_BACK,.0385,R_EYE,((.014,.1165,-.010),(90,50)),(-.014,.046,-.225),
               (((-.064,.006,-.348),(.082,.182,.438)),((-.046,.122,-.310),(.000,.224,.066)),((-.050,.118,-.312),(-.002,.156,.120))),
               dict(tube=Look("4f5a31",.52,.08,.5,.10,.05,"84856a"),receiver=Look("4a5430",.48,.20,.55,.10,.05,"8f8f78"),
                    rubber=Look("1a1b1c",.74,0,.35,.10,.05),black=Look("191a1b",.44,.05,.3,.06,.03),plate=Look("141516",.30,.05,.3,.06,.03),
                    film=Look("2a2b2b",.60,0,.2,.08,.05),label=Look("d2cfc0",.62,0,.5,.10,.05),sling=Look("6f6847",.92)),
               cheek=(-22,-25,-35))


# PF-89, 80 mm calibre. No maker's figure for its length was found: 900 mm and
# every length on it are taken from the two level photographs here,
# the hold from the drawing on its own plate:
# https://defenseupdates.blogspot.com/2013/02/pf89-type-89-law-rocket-launcher-from.html
# https://commons.wikimedia.org/wiki/File:Rocket-propelled_Grenade_(9884856836)_(cropped).jpg
# He leaves the foam rings on: they carry the seals of both ends.
P_FRONT,P_BACK = -.350,.550
P_EYE = tuple(atop(.0850,.084))


def foam(c,z0,z1,way):
    """A thick ring of hard foam, cut away on two sides so that it can't roll."""
    x,y = c.x,c.y-AXIS
    d = np.hypot(x,y)-.0790
    for a in (0,180):
        q = np.radians(way+a)
        d = np.maximum(d,x*np.sin(q)+y*np.cos(q)-.0640)
        q = np.radians(way+a+52)
        d = np.maximum(d,x*np.sin(q)+y*np.cos(q)-.0700)
    v = np.abs(c.z-(z0+z1)/2)-(z1-z0)/2
    u,v = d+.005,v+.005
    c.add(np.hypot(np.maximum(u,0),np.maximum(v,0))+np.minimum(np.maximum(u,v),0)-.005,"foam")


def pf89_tube(c):
    p = c.p
    f = lambda z:P_FRONT+z
    band(c,AXIS,f(.010),f(.892),.0450,"tube")
    band(c,AXIS,f(0),f(.022),.0560,"black")
    foam(c,f(.020),f(.058),14)
    foam(c,f(.838),f(.878),-20)
    band(c,AXIS,f(.876),f(.900),.0610,"foam")
    for z in (.236,.396):
        band(c,AXIS,f(z-.006),f(z+.006),.0474,"tube")
    # Housing of the trigger under it, with the lugs of both clamps.
    c.add(slab(p,(0,.0500,f(.310)),(.0150,.0150,.074),.003),"black")
    # The rail the sight locks onto.
    c.add(slab(p,atop(.0490,f(.337)),(.0180,.0050,.049),.002,LEAN),"park")
    # Carrying handle.
    c.add(path(p,((0,.142,f(.455)),(0,.186,f(.470)),(0,.192,f(.488)),(0,.192,f(.586)),(0,.186,f(.604)),(0,.142,f(.620))),(.0105,.0092,.0088,.0088,.0092,.0105),.004),"black")
    c.add(slab(p,(0,.148,f(.537)),(.0110,.0050,.092),.002),"black")
    webbing(c,f(.262),f(.826),.0450,(f(.640),f(.800)))
    c.cut(rod(p,(0,AXIS,f(-.002)),(0,AXIS,f(.007)),.0440),material="film")
    c.cut(rod(p,(0,AXIS,f(.892)),(0,AXIS,f(.902)),.0450),material="film")
    if c.plain:
        return
    out,angle = around(c)
    skin = np.maximum(.0434-out,out-.0458)
    c.d += np.where(skin<0,.00016*np.sin(c.z*1360+1.2*np.sin(c.z*47)),0)
    # Two stencilled rows ahead of the sight, the plate with its drawing behind.
    rng = np.random.default_rng(89)
    for a,z0,n in ((44,.092,10),(58,.104,8)):
        for k in range(n):
            wide = .0026+.0014*rng.random()
            c.stain(np.maximum(np.maximum(np.abs(c.z-f(z0+.0098*k))-wide,np.abs(angle-a)-4.6),skin),"plate")
            c.stain(np.maximum(np.maximum(np.abs(c.z-f(z0+.0098*k)-.0006)-wide*.35,np.abs(angle-a-2+4*rng.random())-2.2),skin),"tube")
    c.stain(np.maximum(np.maximum(np.abs(c.z-f(.449))-.0420,np.abs(angle-66)-38),skin),"plate")
    for a in (50,82):
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(.449))-.0300,np.abs(np.abs(angle-a)-5)-.8),skin),"label")
        c.stain(np.maximum(np.maximum(np.abs(np.abs(c.z-f(.449))-.0300)-.0014,np.abs(angle-a)-8),skin),"label")
    for a in (37,66,96):
        c.stain(np.maximum(np.maximum(np.abs(c.z-f(.446))-.0240,np.abs(angle-a)-1.4),skin),"label")
    for z in (.300,.374):
        c.add(slab(p,atop(.0545,f(z)),(.0195,.0035,.0085),.002,LEAN),"steel")
        c.add(rod(p,atop(.0560,f(z)-.010,.0195),atop(.0560,f(z)+.010,.0195),.0024),"steel")
    for z in (.252,.366):
        arms.pin(c,f(z),.0480,.0034,.0150,"steel",.0008)
    for z in (.4575,.6165):
        c.add(rod(p,(0,.150,f(z)),(0,.1545,f(z)),.0034),"steel")


def pf89_ready(c):
    p = c.p
    f = lambda z:P_FRONT+z
    arms.pistol_grip(c,mm((-40,40),(6,40),(13,-70),(-25,-76)),.0148,"black")
    arms.trigger(c,-.054,.036,guard="black",low=.044,length=.058)
    # Its sight: a short body, the objective ahead, a ribbed rubber eyepiece.
    c.add(slab(p,atop(.0660,f(.337)),(.0150,.0140,.034),.004,LEAN),"black")
    c.add(slab(p,atop(.0850,f(.337)),(.0195,.0170,.040),.006,LEAN),"black")
    x,y,_ = atop(.0850,0)
    band(c,y,f(.268),f(.302),.0175,"black",x=x)
    band(c,y,f(.374),f(.396),.0145,"black",x=x)
    band(c,y,f(.392),P_EYE[2],.0150,"rubber",.0200,x)
    if c.plain:
        return
    for k in range(4):
        z = f(.398+.0085*k)
        band(c,y,z,z+.0036,.0176+.0010*k,"rubber",x=x)
    c.cut(rod(p,(x,y,f(.266)),(x,y,f(.272)),.0145),material="window")
    c.cut(rod(p,(x,y,P_EYE[2]-.008),(x,y,P_EYE[2]+.001),.0120,.0165),material="window")
    c.add(rod(p,atop(.100,f(.345)),atop(.108,f(.345)),.0075),"black")
    for k in range(5):
        c.add(slab(p,(0,-.014-.0115*k,-.0290+.0019*k),(.0154,.0016,.0150),.0008),"black")


def pf89_carried(c):
    f = lambda z:P_FRONT+z
    c.add(slab(c.p,(0,.0240,f(.302)),(.0150,.0160,.0560),.006),"black")
    if not c.plain:
        for k in range(6):
            c.cut(slab(c.p,(0,.0140+.0040*k,f(.296)),(.0170,.0009,.0420),.0006)+.0138-np.abs(c.x))
        c.add(rod(c.p,(-.0165,.030,f(.352)),(.0165,.030,f(.352)),.0080),"park")


PF89 = Rocket(pf89_tube,pf89_ready,pf89_carried,P_FRONT,P_BACK,.0450,P_EYE,(FIST,(0,0)),(-.014,.040,-.190),
              (((-.086,.004,-.358),(.086,.206,.558)),((-.078,-.088,-.092),(.026,.214,.092)),((-.024,.002,-.112),(.024,.048,.016))),
              dict(tube=Look("5b5638",.50,.06,.5,.10,.05,"86836a"),foam=Look("57443a",.94,0,.45,.14,.09),
                   black=Look("1a1b1c",.48,.03,.35,.08,.04),park=Look("4d4a36",.46,.3,.5,.08,.04),plate=Look("17181a",.34,.03,.3,.06,.03),
                   film=Look("201f1e",.62,0,.2,.08,.05),label=Look("cdc9b8",.62,0,.5,.10,.05),sling=Look("4c4d31",.92)),
              cheek=(-18,-25,-10))


def launchers():
    """The launcher of each army. The RPG-7 is the anti-tank gunner's, and held
    like his: launchers.py has the sculpt."""
    own = WEAPONS["FT Launcher"]
    _,axis,nose = own.muzzle
    return {"us":AT4,"russia":RPG26,"china":PF89,
            "rebels":Rocket(None,None,None,-.308,.645,.042,own.eye,(FIST,(0,0)),HOLD,None,{},cheek=(-10,-20,-25),axis=axis,nose=nose)}


def shoulder_missile(army):
    """The same grip, shoulder rest and sight as the two-man air defence team."""
    import missiles
    m = missiles.launchers()[army]
    return Rocket(None,None,None,m.front,m.back,m.radius,m.eye,(FIST,(m.wrist,0)),np.add(HOLD,m.support),
                  None,{},cheek=m.cheek)


def meshes(army,air=False):
    """The finished pieces that make up each mesh of its file. Under Strap stands
    the one whose webbing has the paint for strap_round, under Sling his rifle."""
    from people import ARMIES, store
    tag = ARMIES[army][0]
    if air:
        opened = ("Missile","Missile magazine")
        parts = {"Carried":(*opened,"Missile caps"),"Ready":opened,"Far":tuple(p+"_LOD1" for p in opened),
                 "Strap":("Pack straps",)}
    elif army=="rebels":
        parts = {"Carried":("Launcher",),"Ready":("Launcher",),"Far":("Launcher_LOD1","Launcher magazine_LOD1"),"Round":("Launcher magazine",),
                 "Strap":("Pack straps",)}
    else:
        parts = {"Carried":("Rocket","Rocket carried"),"Ready":("Rocket","Rocket ready"),"Far":("Rocket_LOD1","Rocket ready_LOD1"),"Strap":("Rocket",)}
    parts["Sling"] = "Rifle",
    found = store()
    return {mesh:[found[f"{tag} {name}"] for name in names if f"{tag} {name}" in found] for mesh,names in parts.items()}


def pieces(army):
    """This army's launcher, for its ordinary sheet. The Rebels' is there already."""
    from people import ARMIES
    own = launchers()[army]
    name,looks = ARMIES[army][0]+" Rocket",{**LOOKS,**own.looks}
    out = []
    for part,sculpt,box,tris,far,step in zip(("",*(" ready"," carried")),own[:3],own.boxes or (),(1700,700,220),own.far,(.0014,.0010,.0010)):
        if sculpt:
            out.append(Piece(name+part,sculpt,*box,step,tris,far,1. if part else .8,.005,looks=looks))
    return out
