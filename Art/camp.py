"""What lies about where an army rests. Rebuild it, with --sculpt for the shared finish of the boxes and tins too:

    .art-env/bin/python Art/bake.py camp

The packs are the soldiers' own pieces from Soldiers.blend, taken off and set down, two kinds to an army.
The rest is common issue: a boarded ammunition box, 620 x 350 x 280 mm, the steel tin of the belted
half-inch round, 295 x 155 x 190 mm, the 20 litre can, 470 x 345 x 165 mm, a manpack radio with its
handset, and a flask with a mug. Metres, Y up, -Z is the face a thing shows.
"""
from math import cos, pi, sin, tau

import bpy
import numpy as np
from mathutils import Vector
from PIL import Image

from armour import SIDES, Assembly, stencil
from machines import FieldModel
from mesh import Atlas, MODELS, Model, ROOT, rotation
from people import ARMIES, store
from soldier import turned
from uniform import SHEETS

NAME = "CampKit"
SIZE = 1024     # 600 pixels to the metre, finer than the screen where these things stand.

def on(name,at=(0,0,0),turn=np.eye(3)):
    """A piece, where it hangs on the man's back and how it is turned."""
    return name,at,turn


PACKS = {
    "us":     ((on("Pack"),on("Bottle",(-.196,1.205,.243),turned("y",90))),
               (on("Pack"),on("Bedroll",(0,1.530,.246)))),
    "russia": ((on("Pack"),on("Entrenching tool",(-.180,1.210,.255),turned("y",90)@turned("z",-6))),
               (on("Pack"),on("Bedroll",(0,1.005,.270)))),
    "china":  ((on("Pack"),),
               (on("Pack"),on("Bedroll",(0,1.520,.250)))),
    "rebels": ((on("Rucksack"),on("Bedroll",(0,.990,.265))),
               (on("Pack"),on("Bottle",(.198,1.165,.243),turned("y",-90)))),
}


def down(p,back=.156):
    """Off his back and onto the ground, its outside to the front, leaning a little on whatever is behind
    it. The straps lie slack on the side that was the man's."""
    p = np.column_stack((p[:,0],p[:,1],np.where(p[:,2]<back,back+(p[:,2]-back)*.16,p[:,2])))
    return (p-(0,1,back))*(-1,1,-1)@turned("x",9).T


def packs():
    for army,kinds in PACKS.items():
        tag,prefix = ARMIES[army]
        for kind,pieces in enumerate(kinds):
            fitted = [(store()[f"{tag} {name}"],at,turn) for name,at,turn in pieces]
            corners = [down(piece.points@turn.T+at) for piece,at,turn in fitted]
            floor = min(p[:,1].min() for p in corners)+.012
            m = Model(f"{prefix}LinePack{kind}",SHEETS[army])
            for (piece,_,_),p in zip(fitted,corners):
                m.fit(piece._replace(verts=(p-(0,floor,0)).tolist()),(0,0,0),(1,1,1))
            yield m


# --------------------------------------------------------------- boxes and tins

def crate(p,x):
    w,h,d,t = .60,.252,.35,.019
    p.block((x,h/2,0),(w-2.4*t,h-.012,d-2.4*t),"night")
    for s in SIDES:
        for j in (0,1):
            y,tall = (j+.5)*h/2,h/2-.0035
            p.rounded((x,y,s*(d-t)/2),(w-.003,tall,t),"board",.0025)
            p.rounded((x+s*(w-t)/2,y,0),(t-.001,tall,d-2*t-.002),"board",.0025)
        # The ends are cleated. The rope runs through the upper cleat.
        for z in SIDES:
            p.rounded((x+s*(w/2+.010),h/2,z*(d/2-.034)),(.021,h-.004,.056),"board",.003)
            p.stud((x+s*(w/2+.020),h*.22,z*(d/2-.034)),(s,0,0),.006,"steel")
            p.stud((x+s*(w/2+.020),h*.78,z*(d/2-.034)),(s,0,0),.006,"steel")
        p.rounded((x+s*(w/2+.010),h*.63,0),(.021,.056,d-.128),"board",.003)
        rope = [(x+s*(w/2+.026+.022*sin(pi*i/10)),h*.63-.074*sin(pi*i/10)**.8,(i/10-.5)*.172) for i in range(11)]
        p.tube([(x+s*(w/2+.012),h*.63,-.086),*rope,(x+s*(w/2+.012),h*.63,.086)],.0085,"rope",8)
        for z in SIDES:
            p.bulb((x+s*(w/2+.027),h*.63,z*.086),(.013,.014,.014),"rope")
    for j in (-1,0,1):
        p.rounded((x,h+t/2,j*(d+.012)/3),(w+.040,t,(d+.012)/3-.0035),"board",.0025)
    for s in SIDES:
        p.rounded((x+s*w*.335,h+t+.0095,0),(.062,.019,d-.006),"board",.003)
        for z in (-.13,0,.13):
            p.stud((x+s*w*.335+z*.10,h+t+.018,z),(0,1,0),.0048,"steel")
        # Hasps before, strap hinges behind, tin round the foot of each corner.
        p.rounded((x+s*w*.30,h-.012,-d/2-.0035),(.040,.090,.006),"steel",.002)
        p.pipe((x+s*w*.30-.024,h+.004,-d/2-.010),(x+s*w*.30+.024,h+.004,-d/2-.010),.0055,"steel",n=8)
        p.tube([(x+s*w*.30-.017,h+.004,-d/2-.012),(x+s*w*.30-.017,h-.046,-d/2-.013),
                (x+s*w*.30+.017,h-.046,-d/2-.013),(x+s*w*.30+.017,h+.004,-d/2-.012)],.0028,"steel",6)
        p.rounded((x+s*w*.30,h-.010,d/2+.003),(.034,.11,.005),"steel",.002)
    stencil(p,(x+.080,h*.70,-d/2-.0012),.052,"A41",180)
    stencil(p,(x+.110,h*.27,-d/2-.0012),.040,"01440",180)


def tin(p,x):
    w,h,l = .152,.166,.290
    p.rounded((x,h/2,0),(w,h,l),"olive",.010,cut=.013)
    for s in SIDES:
        p.rounded((x+s*w/2,h*.47,0),(.0055,h*.60,l*.70),"olive",.0025,cut=.022)
        p.pipe((x+s*(w/2+.001),h*.86,-l*.30),(x+s*(w/2+.001),h*.86,l*.30),.0032,"olive",n=8)
    p.rounded((x,h*.47,l/2),(w*.62,h*.55,.005),"olive",.0025,cut=.016)
    p.rounded((x,h+.006,0),(w+.009,.021,l+.008),"olive",.005,cut=.013)
    p.rounded((x,h+.018,0),(w-.026,.0055,l-.044),"olive",.0025,cut=.016)
    # The handle lies folded on the lid, the latch hangs before it.
    p.tube([(x,h+.020,-.060),(x,h+.032,-.052),(x,h+.034,.052),(x,h+.020,.060)],.0052,"steel",8)
    for z in SIDES:
        p.rounded((x,h+.021,z*.062),(.024,.007,.016),"olive",.002)
    p.rounded((x,h-.024,-l/2-.006),(.052,.064,.006),"olive",.0025)
    p.pipe((x-.032,h+.010,-l/2-.011),(x+.032,h+.010,-l/2-.011),.0048,"steel",n=8)
    p.tube([(x-.024,h+.010,-l/2-.012),(x-.021,h-.055,-l/2-.015),(x+.021,h-.055,-l/2-.015),(x+.024,h+.010,-l/2-.012)],.0033,"steel",7)
    stencil(p,(x+w/2+.0042,h*.44,-.075),.040,"A410",-90)


def pressed(p,x,widths,h,l,r,tile):
    """A flat can seen from its side, round at the corners, with its edges drawn in at both faces."""
    def outline(grow):
        a,b,c = l/2+grow,h/2+grow,r+grow
        return [(u*(a-c)+c*cos(tau*(k/20+q/4)),h/2+v*(b-c)+c*sin(tau*(k/20+q/4)))
                for q,(u,v) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))) for k in range(6)]
    first = len(p.faces)
    p.sweep([[(x+u,y,z) for z,y in outline(grow)] for u,grow in widths],tile)
    p.smooth.extend(range(first+1,len(p.faces)-1))


def jerrycan(p,x):
    w,h,l = .162,.415,.343
    at = lambda u,v,z:(x+u,v,z)
    # Two pressed halves meet in a welded rib that runs right round.
    pressed(p,x,((-w/2,-.012),(-w/2+.004,-.003),(-w/2+.013,0),(w/2-.013,0),(w/2-.004,-.003),(w/2,-.012)),h,l,.050,"can")
    pressed(p,x,((-.005,.001),(-.004,.0045),(.004,.0045),(.005,.001)),h,l,.050,"can")
    for s in SIDES:
        # The crossed channels stand out as four shallow fields.
        for a in SIDES:
            p.hull([(0,.150,.076,.030,0,0),(.0065,.138,.064,.026,0,0)],"can",rot=rotation(z=-90*s)@rotation(y=90),origin=at(s*(w/2-.001),h*.5+a*.092,0))
            p.hull([(0,.066,.140,.028,0,0),(.0065,.054,.128,.024,0,0)],"can",rot=rotation(z=-90*s)@rotation(y=90),origin=at(s*(w/2-.001),h*.5,a*.092))
    # Three bars to carry it by, so two men can take one can.
    for u in (-.047,0,.047):
        p.tube([at(u,h-.008,-.098),at(u,h+.026,-.090),at(u,h+.040,-.066),at(u,h+.040,.030),at(u,h+.026,.054),at(u,h-.008,.060)],.0088,"can",8)
    for z in (-.074,.038):
        p.pipe(at(-.047,h+.034,z),at(.047,h+.034,z),.0066,"can",n=8)
    p.pipe(at(0,h-.010,.112),at(0,h+.026,.121),.029,"can",n=18)
    p.lathe(at(0,h+.022,.120),at(0,h+.047,.126),[(0,.033),(.25,.036),(.8,.036),(1,.030)],"steel",n=20)
    p.tube([at(0,h+.046,.120),at(0,h+.050,.150),at(0,h+.020,.170),at(0,h-.004,.168)],.0045,"steel",7)


def radio(p,x):
    w,h,d = .286,.300,.104
    at = lambda u,v,z:(x+u,v,z)
    p.rounded(at(0,.041,0),(w,.082,d),"case",.007,cut=.010)
    p.rounded(at(0,.089,0),(w-.012,.016,d-.012),"trim",.002)
    p.rounded(at(0,(h+.094)/2,0),(w,h-.094,d),"case",.008,cut=.012)
    for i in range(7):
        p.bar(at(-.105+.035*i,.112,-d/2-.0015),at(-.105+.035*i,h-.022,-d/2-.0015),.010,.007,"case",.002)
    for s in SIDES:
        p.rounded(at(s*(w/2+.004),.090,0),(.009,.046,.026),"steel",.002)
        p.tube([at(s*(w/2-.016),h-.004,-d*.36),at(s*(w/2-.016),h+.046,-d*.36),at(s*(w/2-.016),h+.046,d*.36),at(s*(w/2-.016),h-.004,d*.36)],.0062,"case",8)
    p.rounded(at(0,h+.004,0),(w-.052,.012,d-.022),"trim",.003)
    # Tuning knobs, a volume knob, the sockets and the foot of the aerial.
    for u,r in ((-.088,.0125),(-.052,.0125),(.006,.0155)):
        p.lathe(at(u,h+.008,-.012),at(u,h+.030,-.012),[(0,r+.002),(.18,r+.002),(.22,r),(.9,r*.93),(1,r*.80)],"rubber",n=14)
        p.bar(at(u,h+.0305,-.012-r*.8),at(u,h+.0305,-.012),.0022,.002,"lamp")
    p.rounded(at(-.026,h+.012,.026),(.070,.006,.020),"glass",.002)
    for u,z in ((.052,-.020),(.078,-.020)):
        p.lathe(at(u,h+.008,z),at(u,h+.026,z),[(0,.0105),(.3,.0105),(.34,.0088),(1,.0084)],"steel",n=14)
    p.lathe(at(.092,h+.008,.024),at(.092,h+.125,.024),[(0,.013),(.12,.013),(.16,.0095),(.8,.0085),(1,.0060)],"rubber",n=12)
    p.tube([at(.092,h+.12,.024),at(.094,h+.26,.026),at(.099,h+.40,.029)],.0036,"trim",6)
    # The handset hangs over the front on its hook with the cord looped below.
    hand = [at(-.060,h+.024,-d/2-.020),at(-.063,h-.030,-d/2-.030),at(-.066,h-.110,-d/2-.030),at(-.068,h-.160,-d/2-.022)]
    p.tube(hand,[.0165,.0135,.0135,.0165],"rubber",12)
    for q,ahead in ((hand[0],.014),(hand[-1],.014)):
        p.lathe(q,(q[0],q[1]-.004,q[2]-ahead-.012),[(0,.020),(.7,.0225),(1,.0195)],"rubber",n=16)
    p.rounded(at(-.0815,h-.070,-d/2-.030),(.006,.050,.014),"trim",.002)
    loop = [Vector(q) for q in (hand[-1],at(-.050,h-.212,-d/2-.030),at(.006,h-.236,-d/2-.030),at(.055,h-.170,-d/2-.026),at(.072,h-.040,-d/2-.018),at(.066,h+.020,-d/2-.010),at(.052,h+.034,-.020))]
    coil = []
    for i in range(241):
        t = i/240*(len(loop)-1)
        k = min(int(t),len(loop)-2)
        f = t-k
        a,b,c,e = loop[max(0,k-1)],loop[k],loop[k+1],loop[min(len(loop)-1,k+2)]
        q = .5*((2*b)+(c-a)*f+(2*a-5*b+4*c-e)*f*f+(3*b-a-3*c+e)*f**3)
        slack = .0068*min(1,i/14,(240-i)/14)
        coil.append(q+Vector((cos(tau*i/6)*slack,0,sin(tau*i/6)*slack)))
    p.tube(coil,.0024,"rubber",5)


def flask(p,x):
    p.lathe((x,0,0),(x,.232,0),[(0,.040),(.018,.0435),(.90,.0435),(.94,.041),(.965,.034),(1,.033)],"enamel",n=28)
    for y in (.012,.205):
        p.ring((x,y,0),.0437,.0014,"steel",n=28)
    p.lathe((x,.226,0),(x,.300,0),[(0,.0385),(.06,.040),(.80,.0372),(.95,.035),(1,.031)],"steel",n=26)
    # An enamelled mug beside it, still half full.
    mx,mz = x+.118,-.034
    p.lathe((mx,0,mz),(mx,.082,mz),[(0,.037),(.05,.0405),(.94,.0425),(.98,.0445),(1,.0435),(1,.040),(.94,.0395),(.62,.0390)],"mug",n=28,top="tea")
    p.ring((mx,.0812,mz),.0432,.0021,"rim",n=28)
    p.tube([(mx+.040,.066,mz),(mx+.064,.066,mz),(mx+.071,.050,mz),(mx+.064,.026,mz),(mx+.040,.020,mz)],.0042,"mug",8)


KIT = {"Crate":crate, "Tin":tin, "Jerrycan":jerrycan, "Radio":radio, "Flask":flask}


def kit():
    """Every piece at its own spot on one floor, so the light that reaches a corner is baked per piece."""
    m = Assembly(NAME,dict(hull="4d5136",ink="1b1b17",board="565739",rope="8b7a55",olive="474b31",can="52553a",
                           case="454a36",trim="2b2c27",steel="6d6b63",enamel="3f5a4a",mug="d9d6cb",rim="27395a",tea="2a1509"),
                 spray=.075)
    for i,(name,make) in enumerate(KIT.items()):
        make(m.joint(name,(1.5*i,0,0)),1.5*i)
    return m


class Thing(FieldModel):
    """One piece of the kit as a model of its own, from the master the finish was baked on."""
    def __init__(self,name):
        super().__init__(name,Atlas("Finish"+NAME,{}))

    def assemble(self,material,group):
        with bpy.data.libraries.load(str(ROOT/"Art"/"Vehicles"/(NAME+".blend"))) as (_,source):
            source.objects = [NAME+"_"+self.name]
        obj, = source.objects
        obj.name = obj.data.name = self.name
        obj.location = 0,0,0
        obj.data.materials.clear()
        obj.data.materials.append(material(self.atlas) if callable(material) else material)
        group.objects.link(obj)


def models():
    yield from packs()
    # The radio and the flask lie in the shared finish, but nothing in the game sets them down.
    for name in ("Crate","Tin","Jerrycan"):
        yield Thing(name)


def master():
    # Boots, hands and lorries have been at all of it.
    kit().build(wear=[((0,0,0),(.05,.05,.05))])
    for suffix in ("","_Mask","_Normal"):
        path = MODELS/f"Finish{NAME}{suffix}.png"
        Image.open(path).resize((SIZE,SIZE),Image.LANCZOS).save(path)
