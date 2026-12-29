"""Infantry of four armies. Metres, Y up, -Z forward, before conversion to Blender.

The clothes, kit and weapons are finished meshes from Soldiers.blend and
Crews.blend, which soldier.py sculpts and bakes. This file hangs them on the
shared skeleton, says which bones move them and which soldiers wear them.
"""
from collections import namedtuple
from contextlib import contextmanager, nullcontext
from functools import lru_cache
from math import radians

import bpy
import numpy as np
from mathutils import Matrix, Vector

from mesh import Model, ROOT, blender
from uniform import CREWS, INFANTRY, SHEETS, TEAMS
import missiles
import sights
from arms import Weapon
from wardrobe import SIZES, alternatives, lining, mounted, omit, option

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
# The roles with a model of their own. Scouts, engineers and mortar crews are
# riflemen: Profile.Rig in the game points them at the same files. GuardHeavy is
# a gunner with the gun team's machine gun instead of the rifle squad's. The
# Rebels' Guard has a gun team's belt gun too, so their squad gunner with his
# magazines is a GuardLight.
FIGURES = ("Line","Guard","GuardHeavy","Medic","AntiArmor","AirDefense","Drone","Sniper")
# All that have a card or a model in some army.
ROLES = (*FIGURES,"GuardLight","Specialist","SpecialistHeavy","Mortar")
# Each army: the tag on its pieces, and what its model names start with.
ARMIES = {"us":("US",""), "russia":("RU","Rival"), "rebels":("FT","Free"), "china":("CN","China")}

# Place the gloves on the outside of the passenger's sleeve and the
# underside of the knee, not through the centres of the limbs.
WRIST = Vector((-.358,-.336,-.171))
BENT_KNEE = Vector((.366,-.264,-.096))
PASSENGER_GRIP = {"L": WRIST+Vector((.009,-.006,-.042)),
                  "R": BENT_KNEE+Vector((-.022,-.053,-.059))}


# ----------------------------------------------------------- finished pieces

Garment = namedtuple("Garment","verts faces smooth points height joints",defaults=(None,))


@lru_cache
def store():
    """Every finished piece, in authoring space with its own paint."""
    pieces = []
    art = ROOT/"Art"
    for library in (art/"Soldiers.blend",art/"Crews.blend",*sorted(art.glob("Teams_*.blend"))):
        with bpy.data.libraries.load(str(library),link=True) as (found,wanted):
            wanted.objects = list(found.objects)
        pieces += wanted.objects
    out = {}
    for obj in pieces:
        mesh = obj.data
        p = np.empty(len(mesh.vertices)*3,"f")
        mesh.vertices.foreach_get("co",p)
        p = p.reshape(-1,3)
        p = np.column_stack((p[:,0],p[:,2],-p[:,1])).astype(float)
        uv = np.empty(len(mesh.loops)*2,"f")
        mesh.uv_layers["Paint"].data.foreach_get("uv",uv)
        uv = [tuple(q) for q in uv.reshape(-1,2).tolist()]
        height = None
        if "Height" in mesh.attributes:
            height = np.empty(len(p),"f")
            mesh.attributes["Height"].data.foreach_get("value",height)
        joints = None
        if "Share" in mesh.attributes:
            joints = [np.empty(len(p),kind) for kind in "iif"]
            for name,value in zip(("First","Second","Share"),joints):
                mesh.attributes[name].data.foreach_get("value",value)
        # A thinned strap can end up as one sheet with two sides. Give the
        # second side its own corners, or the two would share one normal.
        faces,seen,extra = [],set(),[]
        for f in mesh.polygons:
            ids = tuple(f.vertices)
            key = tuple(sorted(ids))
            if key in seen:
                extra.extend(ids)
                ids = tuple(range(len(p)+len(extra)-len(ids),len(p)+len(extra)))
            seen.add(key)
            faces.append((ids,tuple(uv[f.loop_start:f.loop_start+f.loop_total])))
        if extra:
            p = np.concatenate((p,p[extra]))
            joints = joints and [np.concatenate((j,j[extra])) for j in joints]
        out[obj.name] = Garment(None,faces,range(len(faces)),p,height,joints)
    for library in {obj.library for obj in pieces}:
        bpy.data.libraries.remove(library)
    return out


# -------------------------------------------------------- what moves with what

def ease(x):
    x = min(1,max(0,x))
    return x*x*(3-2*x)


def skirt(p):
    """The coat hangs below the hips. Its front and back follow the nearest
    thigh, so a raised knee lifts the cloth instead of cutting through it."""
    x,y,_ = p
    share = .62*ease((.945-y)/.085)*ease((abs(x)-.012)/.075)
    return {"Hips":1-share,"LegR" if x>0 else "LegL":share} if share>0 else None


def nape(p):
    """The jaw and skull are rigid. The neck bends below them."""
    _,y,z = p
    head = ease((y+.8*min(.1,max(0,-z-.02))-1.5)/.055)
    if head>0:
        return {"Neck":1-head,"Head":head}
    neck = ease((y-1.405)/.06)
    return {"Chest":1-neck,"Neck":neck}


def mantle(p):
    """A hood goes with the helmet above the jaw and lies on the chest below the
    neck. Its front rolls back with each shoulder when the arms reach out, its
    back stays put. When he lies down head and shoulders both turn far against
    the chest, so the cloth in front passes straight from one to the other."""
    x,y,z = p
    head = ease((y-1.515)/.085)
    if head>0:
        return {"Neck":1-head,"Head":head}
    neck,side = ease((y-1.455)/.06),"R" if x>0 else "L"
    roll = ease((abs(x)-.105)/.06)*ease((.10-z)/.10)
    if neck>0:
        return {"Clavicle"+side if roll>.5 else "Chest":1-neck,"Neck":neck}
    lift = .45*ease((abs(x)-.185)/.06)*ease((1.455-y)/.04)*ease(-z/.03)
    if lift>0:
        return {"Clavicle"+side:1-lift,"Arm"+side:lift}
    return {"Chest":1-roll,"Clavicle"+side:roll}


DIGIT = ("Hand","Index","IndexTip","Fingers","FingerTips","Thumb")


# ------------------------------------------------------------------- dressing

class Dresser:
    """One soldier being dressed at one level of detail. `kind` names a wardrobe
    of the army's other than its infantry's."""
    def __init__(self,model,army,fine,kind=""):
        self.m,self.fine,self.army,self.kind = model,fine,army,kind
        self.tag = ARMIES[army][0]+kind
        self.bones = {"Hips":model}

    def joint(self,name,pivot):
        self.bones[name] = self.m.joint(name,pivot)
        return self.bones[name]

    def piece(self,name,needed=True):
        """This army's own piece. Small things have no distance version."""
        found = store().get(f"{self.tag} {name}"+("" if self.fine else "_LOD1"))
        if found:
            return found
        if self.fine and needed:
            raise ValueError(f"The library has no {self.tag} {name}")

    def hang(self,bone,name,at=(0,0,0),turn=None,flip=False,skin=None,scale=1.,snug=False,piece=None):
        """Put a finished piece on a bone. `turn` is a soldier.turned matrix,
        `flip` mirrors it and `skin` shares its corners between two bones. A
        glove brings its own shares, worked out where it was sculpted. What is
        `snug` on a head follows each face as the skin does. `piece` is given
        when the finished one was cut first."""
        piece = piece or self.piece(name)
        if not piece:
            return
        part = self.bones[bone]
        p = piece.points*scale
        if turn is not None:
            p = p@np.asarray(turn).T
        first = len(part.verts)
        part.fit(piece._replace(verts=p.tolist()),at,(-1 if flip else 1,1,1))
        if not hasattr(part,"made"):
            part.made = []
        part.made += [name]*(len(part.verts)-first)
        if snug:
            part.snug = [*getattr(part,"snug",()),slice(first,len(part.verts))]
        if skin or piece.joints:
            if not hasattr(part,"own"):
                part.own = {}
        if skin:
            for i in range(first,len(part.verts)):
                shares = skin(part.verts[i])
                if shares:
                    part.own[i] = shares
        if piece.joints:
            side = bone[-1]
            for i,(a,b,w) in enumerate(zip(*(j.tolist() for j in piece.joints)),first):
                if a or w>0:
                    part.own[i] = {DIGIT[a]+side:1-w,DIGIT[b]+side:w}
        return first,piece

    @contextmanager
    def load(self,kind):
        """The pack, belt or vest: each can be left behind as a whole."""
        part = self.bones["Hips" if kind=="belt" else "Chest"]
        first = len(part.verts)
        yield
        omit(part,first,{"pack":1,"belt":2,"vest":3}[kind])
        if kind=="pack":
            part.bag = part.soft_pack = slice(first,len(part.verts))

    @contextmanager
    def on_pack(self,anchor,wearers=None):
        """A hard item that rides on the canvas without stretching with it."""
        chest = self.bones["Chest"]
        with mounted(chest,anchor):
            if wearers is None:
                yield
            else:
                with option(chest,"Pack",wearers):
                    yield

    def aerial(self,role,at):
        """The long one on the squad's radio. Only a rifleman carries that, on
        the two packs the game keeps for him: see Profile.RadioSlot. A marksman
        or gunner with one would give the squad's weapon away."""
        if role=="Line":
            with self.on_pack((.12,1.45,.22),(2,5)):
                self.hang("Chest","Whip",at)

    def stretcher(self,at):
        """Folded and upright at the left of the bag behind him, its grips above
        his shoulder: what tells a medic from the others at a distance."""
        x,y,z = at
        with self.on_pack((x,y-.09,z-.04)):
            self.hang("Chest","Litter",at)

    def skull(self,name,wearers=None):
        """A head and neck. Call these first: the jaw, nose and crown controls
        work on everything hung before the helmet."""
        head = self.bones["Head"]
        if wearers is None:
            self.hang("Head",name,skin=nape)
        else:
            with option(head,"Face",wearers):
                self.hang("Head",name,skin=nape)
        head.anatomy_end = len(head.verts)

    def face(self,name,wearers,**place):
        with option(self.bones["Head"],"Face",wearers):
            self.hang("Head",name,**place)

    def hood(self,glasses):
        """The marksman's, with nothing standing up from the helmet or cap under
        it. It is as wide as that above the neck and as his coat below."""
        self.face("Glasses",glasses)
        chest = self.bones["Chest"]
        first = len(chest.verts)
        self.hang("Chest","Marksman hood",skin=mantle)
        chest.hood = slice(first,len(chest.verts))

    def flips(self,name,hinge,raised,wearers=range(SIZES["Face"]),lead=None):
        """Night vision on its hinge at the brow, swung up `raised` degrees by
        day. The shape GogglesDown brings it down in front of the eyes. Another
        make than the first man's has one for each face that wears it:
        GogglesDown3. Where the leader has a make of his own, his is `lead`
        True and theirs False: the shape Lead puts it on him in place of
        theirs, and GogglesDownLead brings it down."""
        from soldier import turned
        head = self.bones["Head"]
        turn,hinge = turned("x",raised),np.array(hinge)
        first = len(head.verts)
        some = option(head,"Face",wearers) if len(wearers)<SIZES["Face"] else nullcontext()
        with some, nullcontext() if lead is None else option(head,"Lead",(int(lead),)):
            _,piece = self.hang("Head",name,hinge-turn@hinge,turn)
        down = [(slice(first,len(head.verts)),piece.points.tolist())]
        if not hasattr(head,"legs"):
            head.legs = {}
        for shape in ["GogglesDownLead"] if lead else ["GogglesDown"] if 0 in wearers else [f"GogglesDown{face}" for face in wearers]:
            head.legs[shape] = down

    def sighted(self,name,eye,sight):
        """A weapon, or what is mounted on one, with the sight he looks through."""
        prop = self.bones["Prop"]
        if not sight or not self.fine:
            self.hang("Prop",name)
            return
        self.m.sight = sight
        piece,clear = sights.opened(self.piece(name),eye,sight)
        first = len(prop.verts)
        self.hang("Prop",name,piece=piece)
        prop.legs["SightOpen"] = [(slice(first,len(prop.verts)),clear.tolist())]

    def arm(self,name,pouch,turn,weapon=None):
        """What he holds in both hands. A bipod folds down. A magazine baked as
        a piece of its own can be taken out in a reload: the drawn one folds
        away, and its double comes from a pouch on the chest. The tube of an air
        defence team is gone at any distance, and its caps come off by themselves."""
        from kit import WEAPONS
        prop = self.bones["Prop"]
        own = self.m.missile = missiles.launchers()[self.army] if name=="Missile" else None
        weapon = own or weapon or WEAPONS.get(f"{self.tag} {name}",Weapon())
        prop.legs = {}
        self.sighted(name,weapon.eye,weapon.sight)
        leg = self.piece(name+" leg",needed=False)
        if leg:
            bipod = weapon.bipod
            prop.legs["BipodOut"] = []
            for s in getattr(bipod,"sides",(-1,1)):
                first = len(prop.verts)
                self.hang("Prop",name+" leg",bipod.folded(s),flip=s<0)
                span = slice(first,len(prop.verts))
                prop.legs["BipodOut"].append((span,bipod.down(leg.points,s)))
                if hasattr(bipod,"high_rest"):
                    prop.legs.setdefault("TripodHigh",[]).append((span,bipod.down(leg.points,s,high=True)))
        magazine = f"{self.tag} {name} magazine"
        if magazine not in store():
            return
        first = len(prop.verts)
        self.sighted(name+" magazine",weapon.eye,own and own.tube_sight)
        if own:
            tube = len(prop.verts)
            self.hang("Prop",name+" caps")
            prop.covers = slice(tube,len(prop.verts))
            self.m.loose_covers = store()[f"{self.tag} {name} caps"]
        if self.fine or own:
            prop.magazine = slice(first,len(prop.verts)),weapon.feed.inside
        if self.fine:
            self.m.reload = store()[magazine],weapon,pouch,turn


SPECIALS = ("Smoke","Dressing","Flask","Folio","Rope")


def worn(part,cuts,channel="Dress",count=SIZES["Dress"]):
    """Each cut of one garment in turn, sewn onto the men who wear it."""
    if len(cuts)==1:
        yield from cuts
        return
    with alternatives(part,channel,count):
        for cut,wearers in cuts.items():
            with option(part,channel,wearers):
                yield cut


def figure(d,wear):
    """The clothed body on its joints: everything that never comes off."""
    tops,trousers = getattr(wear,"tops",{"":None}),getattr(wear,"trousers",{"":None})
    # A crewman's jacket goes with his face, and so does all that the four men
    # of a special team have on. The sleeves need not be the jacket's own.
    by = ("Face",wear.faces) if hasattr(wear,"faces") else ()
    sleeves,shoes = getattr(wear,"sleeves",tops),getattr(wear,"shoes",{"":None})
    d.joint("Spine",(0,1.037,0))
    d.joint("Chest",(0,1.239,0))
    for cut in worn(d.bones["Hips"],tops,*by):
        d.hang("Hips","Coat"+cut,skin=skirt)
    for side,s in SIDES:
        x = .098*s
        d.joint("Leg"+side,(x,.95,0))
        shin = d.joint("Shin"+side,(x,.52,0))
        d.joint("Foot"+side,(x,.095,0))
        d.joint("Toe"+side,(x,.036,-.112))
        d.joint("Pad"+side,shin.pivot)
        for cut in worn(d.bones["Leg"+side],trousers,*by):
            d.hang("Leg"+side,f"Leg{cut} {side}")
        for cut in worn(d.bones["Foot"+side],shoes,*by):
            d.hang("Foot"+side,"Boot"+cut,(x,0,0),flip=s<0)
        x = .223*s
        d.joint("Clavicle"+side,(s*.042,1.404,0))
        arm = d.joint("Arm"+side,(x,1.422,0))
        d.joint("Forearm"+side,(x,1.107,0))
        hand = d.joint("Hand"+side,(x,.837,0))
        for name,(_,dx,dy,dz) in DIGITS.items():
            d.joint(name+side,hand.pivot+Vector((s*dx,dy,dz)))
        arm.seam = {}
        for cut in worn(arm,sleeves,*by):
            first,sleeve = d.hang("Arm"+side,f"Sleeve{cut} {side}")
            # How far each ring has turned over the deltoid onto its armhole,
            # so the skin can hold the armhole still.
            turn = np.clip((sleeve.height-1.335)/.104,0,1)
            arm.seam.update((first+i,float(t)) for i,t in enumerate(turn) if t>0)
        d.hang("Hand"+side,"Glove",(x,0,0),flip=s<0)
    d.joint("Neck",(0,1.462,0))
    d.joint("Head",(0,1.531,-.012))
    if hasattr(wear,"layers"):
        wear.layers()


def wardrobe_of(kind):
    """How the men of each army dress, or those of its special team."""
    import kit
    import specials
    return (specials if kind=="team" else kit).WEAR


def trooper(role,army="us",fine=True):
    team = role.startswith("Specialist")
    m = Model(role,(TEAMS if team else SHEETS)[army])
    m.articulated = True
    # A special team moves as a rifle squad does, one tube on the shoulder as another.
    m.role = "Line" if team else "AntiArmor" if role=="AirDefense" else role.removesuffix("Heavy").removesuffix("Light")
    # Only the first army's files carry the clips. The others share them, and so
    # does the gunner with the heavier gun.
    m.rival = army!="us" or role!=m.role
    d = Dresser(m,army,fine,"team" if team else "")
    wear = wardrobe_of(d.kind)[army](d,role)
    figure(d,wear)
    wear.head()
    wear.helmet()
    wear.knees()
    if role=="Medic":
        d.hang("ArmL","Armband")
    with d.load("vest"):
        wear.vest()
    with d.load("belt"):
        wear.belt()
    with d.load("pack"):
        wear.pack()
    if not getattr(wear,"strapped",False):
        # Armour carries the pack. Without it the pack needs straps.
        with option(d.bones["Chest"],"Load",(3,)):
            d.hang("Chest","Pack straps")
    if team:
        # A holster is where the others keep a pocket find.
        m.sizes = {kind:n for kind,n in SIZES.items() if kind!="Special"}
    else:
        # One pocket find sits on the outside of the right thigh. It travels as
        # a unit when the trousers are cut wider.
        thigh = d.bones["LegR"]
        with mounted(thigh,(.200,.72,.014)):
            for i,name in enumerate(SPECIALS,1):
                with option(thigh,"Special",(i,)):
                    d.hang("LegR",name,(.226,.72,.014))
    d.joint("Prop",(0,0,0))
    wear.weapon()
    for tool in ("Spade","Mallet"):
        d.joint(tool,(0,0,0))
        d.hang(tool,tool)
    d.joint("Passenger",(0,0,0))
    passenger(d,army)
    if fine:
        if role in ("Line","Specialist"):
            m.launchers = army,team
        # The cheaper mesh for mid zoom shares this rig and all its takes.
        m.lod1 = trooper(role,army,False)
    return m


def crewman(army="us",fine=True):
    """The man in a vehicle or beside it. The game puts his mesh on a rifleman's
    skeleton, so he brings every joint a rifleman has. One that moves nothing
    would be left out of the file and shift all those after it: each of those
    holds a speck inside him."""
    from crews import Crew
    m = Model(ARMIES[army][1]+"Crew",CREWS[army])
    m.articulated = m.rival = True
    m.role = "Line"
    d = Dresser(m,army,fine,"crew")
    wear = Crew(d,army)
    m.sizes = {"Face":wear.faces}
    figure(d,wear)
    wear.head()
    wear.helmet()
    wear.kit()
    for name in ("PadL","PadR","Prop","Spade","Mallet","Passenger"):
        part = d.bones.get(name) or d.joint(name,(0,0,0))
        at = part.pivot
        first = len(part.verts)
        part.verts += [at,at+Vector((.0004,0,0)),at+Vector((0,.0004,0))]
        part.face((first,first+1,first+2),"cloth",((.5,.5),(.52,.5),(.5,.52)))
    if fine:
        m.lod1 = crewman(army,False)
    return m


# ------------------------------------------------------------- the passenger

def frame(right,up):
    """A body frame from its right and up directions, as a rotation."""
    up = Vector(up).normalized()
    right = (Vector(right)-up*Vector(right).dot(up)).normalized()
    return Matrix((right,up,right.cross(up))).transposed()


def reach(a,b,upper,lower,pole):
    """The middle joint of a two-part limb from a to b, bent towards pole."""
    d = b-a
    span = min(d.length,(upper+lower)*.999)
    d.normalize()
    t = (upper*upper-lower*lower+span*span)/(2*span)
    side = (pole-d*pole.dot(d)).normalized()
    return a+d*t+side*max(0,upper*upper-t*t)**.5


def drape(joints):
    """Where every bone of a man carried across the shoulders goes: chest
    down, head to the left of the carrier, legs over the right shoulder."""
    turns,heads = {},{}
    away = Vector((0,0,-1))          # His right side is the carrier's front.
    spine = [("Hips",Vector((.110,.078,0)),(-.98,.18,0)),("Spine",Vector((.025,.094,0)),(-.99,.04,0)),
             ("Chest",Vector((-.176,.100,0)),(-.90,-.43,0)),("Neck",Vector((-.376,.003,0)),(-.76,-.65,0)),
             ("Head",Vector((-.430,-.045,0)),(-.80,-.60,.02))]
    for name,at,up in spine:
        heads[name],turns[name] = at,frame(away,up)
    put = lambda bone,point:heads[bone]+turns[bone]@(Vector(point)-joints[bone])
    for side,s in SIDES:
        hip = put("Hips",joints["Leg"+side])
        knee = BENT_KNEE if s>0 else Vector((.345,-.235,.100))
        knee = hip+(knee-hip).normalized()*.43
        ankle = knee+Vector((.085,-.985,.03 if s<0 else -.03)).normalized()*.425
        hinge = (knee-hip).cross(ankle-knee)
        hinge *= 1 if hinge.dot(away)>0 else -1
        heads["Leg"+side],turns["Leg"+side] = hip,frame(hinge,hip-knee)
        heads["Shin"+side],turns["Shin"+side] = knee,frame(hinge,knee-ankle)
        heads["Pad"+side],turns["Pad"+side] = knee,turns["Leg"+side].to_quaternion().slerp(turns["Shin"+side].to_quaternion(),.5).to_matrix()
        heads["Foot"+side] = ankle
        turns["Foot"+side] = turns["Shin"+side]@Matrix.Rotation(radians(-38),3,"X")
        heads["Toe"+side],turns["Toe"+side] = put("Foot"+side,joints["Toe"+side]),turns["Foot"+side]
        heads["Clavicle"+side],turns["Clavicle"+side] = put("Chest",joints["Clavicle"+side]),turns["Chest"]
        shoulder = put("Clavicle"+side,joints["Arm"+side])
        wrist = WRIST if s>0 else Vector((-.302,-.395,.196))
        elbow = reach(shoulder,wrist,.315,.27,Vector((.5,-.1,-.7*s)))
        hinge = (elbow-shoulder).cross(wrist-elbow)
        hinge *= 1 if hinge.dot(away)>0 else -1
        heads["Arm"+side],turns["Arm"+side] = shoulder,frame(hinge,shoulder-elbow)
        heads["Forearm"+side],turns["Forearm"+side] = elbow,frame(hinge,elbow-wrist)
        heads["Hand"+side],turns["Hand"+side] = wrist,turns["Forearm"+side]
        for digit,(parent,*_) in DIGITS.items():
            heads[digit+side] = put(parent+side,joints[digit+side])
            turns[digit+side] = turns["Hand"+side]
    return heads,turns


def placed(figure_,heads,turns,joints):
    """The corners of a dressed figure once its joints have moved, one part at
    a time, without what the first soldier in the list would not be wearing.
    Everything is in Blender's axes."""
    from rig import weights
    for bone,part in figure_.bones.items():
        spare = {i for span,_,wearers in getattr(part,"options",()) if 0 not in wearers
                 for i in range(span.start,span.stop)}
        shares = list(weights(part,bone))
        move = lambda points:[sum((w*(heads[k]+turns[k]@(v-joints[k])) for k,w in share.items()),Vector())
                              for v,share in zip(points,shares)]
        yield bone,part,spare,move


def upright(v):
    """Back from Blender's axes to the ones the models are drawn in."""
    return Vector((v.x,v.z,-v.y))


def passenger(d,army):
    """A casualty of the same army folded over the shoulders. He wears the
    lighter pieces on the close skin, a single simple hide on the cheaper one,
    and is still part of the one draw."""
    man = Model("Casualty",INFANTRY)
    c = Dresser(man,army,False,d.kind)
    wear = wardrobe_of(d.kind)[army](c,"Line")
    figure(c,wear)
    wear.head()
    wear.helmet()
    wear.knees()
    wear.vest()
    joints = {name:part.pivot for name,part in c.bones.items()}
    joints["Hips"] = Vector((0,.95,0))
    heads,turns = drape(joints)
    # His pose is worked out in the models' own axes.
    way = Matrix(((1,0,0),(0,0,-1),(0,1,0)))
    joints = {k:way@v for k,v in joints.items()}
    heads = {k:way@v for k,v in heads.items()}
    turns = {k:way@q@way.transposed() for k,q in turns.items()}
    load = d.bones["Passenger"]
    if not d.fine:
        melt(load,placed(c,heads,turns,joints),420,plain=getattr(wear,"plain",{}))
        return
    for bone,part,spare,move in placed(c,heads,turns,joints):
        ids = {}
        for i,v in enumerate(move([Vector(blender(v)) for v in part.verts])):
            if i not in spare:
                ids[i] = len(load.verts)
                load.verts.append(upright(v))
        offset = 0
        for face_ids in part.faces:
            n = len(face_ids)
            if face_ids[0] in ids:
                load.smooth.append(len(load.faces))
                load.faces.append(tuple(ids[i] for i in face_ids))
                load.uvs.extend(part.uvs[offset:offset+n])
            offset += n


# ------------------------------------------------------- seen from far away

# The flat sample on the army's sheet that stands for a piece once only a few
# triangles of it are left.
PLAIN = {"Coat":"cloth","Leg":"cloth","Sleeve":"sleeve","Boot":"boot","Glove":"glove","Head":"glove","Helmet":"cover",
         "Headset":"rail","Chin":"web","Glasses":"sole","Belt":"web","Pack":"pack","Bottle":"pack","Bedroll":"roll"}
SOLID = ("Coat","Leg","Sleeve","Head","Boot","Glove")      # Filled to the bone, so no cloth is a hollow tube.


def melt(out,parts,tris,cell=.017,wanted=lambda name:True,plain={}):
    """One closed skin round many pieces, for a man so small on the screen that
    only his outline and a few colours are left of him."""
    from scipy.ndimage import binary_closing, binary_fill_holes, gaussian_filter, map_coordinates
    from scipy.spatial import cKDTree
    from soldier import blend_object, corners, nets, positions, thin
    plain = {**PLAIN,**plain}
    spots,label,filled = [],[],[]
    for bone,part,spare,move in parts:
        flat = [Vector(blender(v)) for v in part.verts]
        skin = np.array([upright(v) for v in move(flat)])
        core = np.array([upright(v) for v in move([lining(bone,part,v) for v in flat])])
        for ids in part.faces:
            name = part.made[ids[0]].split()[0]
            if ids[0] in spare or not wanted(name):
                continue
            for k in range(1,len(ids)-1):
                tri = [ids[0],ids[k],ids[k+1]]
                a,b,c = skin[tri]
                n = int(np.ceil(max(np.linalg.norm(b-a),np.linalg.norm(c-a),np.linalg.norm(c-b))/(cell*.7)))
                i,j = np.array([(i,j) for i in range(n+1) for j in range(n+1-i)]).T/n
                mix = np.column_stack((1-i-j,i,j))
                on = mix@skin[tri]
                spots.append(on)
                label += [INFANTRY.tiles[plain.get(name,"gear")][0]]*len(on)
                if name in SOLID:
                    inner = mix@core[tri]
                    deep = np.linspace(0,1,2+int(np.linalg.norm(inner-on,axis=1).max()/(cell*.8)))[1:]
                    filled += [on+(inner-on)*t for t in deep]
    spots,label = np.concatenate(spots),np.array(label)
    solid = np.concatenate([spots,*filled])
    lo = solid.min(0)-cell*4
    grid = np.zeros(np.ceil((solid.max(0)-lo)/cell).astype(int)+5,bool)
    grid[tuple(np.round((solid-lo)/cell).astype(int).T)] = True
    grid = gaussian_filter(binary_fill_holes(binary_closing(grid)).astype("f"),.75)
    field = lambda p:(.42-map_coordinates(grid,((p-lo)/cell).T,order=1))*cell
    obj = thin(blend_object("Melted",*nets(field,lo,lo+cell*(np.array(grid.shape)-1),cell)),tris)
    points,faces = positions(obj),corners(obj)[0].reshape(-1,3)
    bpy.data.objects.remove(obj)
    # Thinning can fold a corner flat into two faces back to back. Keep one.
    faces = faces[np.sort(np.unique(np.sort(faces,1),axis=0,return_index=True)[1])]
    mixes = np.array([(1/3,1/3,1/3),(.7,.15,.15),(.15,.7,.15),(.15,.15,.7),(.45,.45,.1),(.45,.1,.45),(.1,.45,.45)])
    votes = label[cKDTree(spots).query(np.einsum("mk,tkd->tmd",mixes,points[faces]).reshape(-1,3))[1]].reshape(-1,len(mixes))
    names = list(INFANTRY.tiles)
    first = len(out.verts)
    out.verts += [tuple(p) for p in points]
    for ids,vote in zip(faces.tolist(),votes):
        out.smooth.append(len(out.faces))
        out.face(tuple(first+i for i in ids),names[np.bincount(vote).argmax()],snippet(*points[ids],len(out.faces)))


def snippet(a,b,c,seed):
    """Cut one triangle out of a flat sample near its true size, away from the
    edge of the sample."""
    from soldier import SAMPLE
    x = (b-a)/max(np.linalg.norm(b-a),1e-9)
    n = np.cross(b-a,c-a)
    y = np.cross(n/max(np.linalg.norm(n),1e-12),x)
    q = np.array(((0,0),((b-a)@x,0),((c-a)@x,(c-a)@y)))/SAMPLE
    q -= q.min(0)
    q *= min(1,.62/max(q.max(),1e-9))
    return [tuple(v) for v in q+.16+(.68-q.max(0))*np.random.default_rng(seed).random(2)]


def distant_person(army="us"):
    """The instanced body that stands for a whole army from high up: the dressed
    rifleman in his standing pose, with his pack apart so that it can be left
    out."""
    from kit import WEAR
    from rig import sample
    c = Dresser(Model("Standing",SHEETS[army]),army,False)
    wear = WEAR[army](c,"Line")
    figure(c,wear)
    for put_on in (wear.head,wear.helmet,wear.knees,wear.vest,wear.belt,wear.pack):
        put_on()
    joints = {name:Vector(blender(part.pivot)) for name,part in c.bones.items()}
    joints["Hips"] = Vector((0,0,.95))
    pose = sample("Stand",0,"Line")
    heads,turns = ({name:pose[name][k] for name in joints} for k in (0,1))
    carried = ("Pack","Bottle","Bedroll","Whip")
    m = Model(ARMIES[army][1]+"DistantPerson",SHEETS[army])
    plain = getattr(wear,"plain",{})
    melt(m,placed(c,heads,turns,joints),640,wanted=lambda name:name not in carried,plain=plain)
    melt(m.joint("Pack",(0,0,0)),placed(c,heads,turns,joints),90,wanted=lambda name:name in carried,plain=plain)
    # The rifle would melt away. Draw its five main masses where he holds it.
    at,turn = pose["Prop"]
    first = len(m.verts)
    wear.outline(m)
    # The game fires from the middle of the barrel's end.
    end = [v for v in m.verts[first:] if v[2]<min(p[2] for p in m.verts[first:])+.001]
    tip = [(min(axis)+max(axis))/2 for axis in zip(*end)]
    m.verts[first:] = [upright(at+turn@Vector(blender(v))) for v in m.verts[first:]]
    m.joint("Muzzle",upright(at+turn@Vector(blender(tip))))
    return m


def aid_bag(army):
    """The medic's bag lying open on the ground, in the paint of his army. Few
    are ever out at once, so one mesh serves every distance."""
    tag,prefix = ARMIES[army]
    m = Model(prefix+"MedicBag",SHEETS[army])
    piece = store()[tag+" Open bag"]
    m.fit(piece._replace(verts=piece.points.tolist()),(0,0,0),(1,1,1))
    return m


def models(army="us"):
    """The soldiers of one army and its special team, the figure that stands for
    them from high up, what the medic puts down and the vehicle crews."""
    team = ["Specialist"] if ARMIES[army][0]+"team Coat" in store() else []
    if team and wardrobe_of("team")[army].fourth:
        team.append("SpecialistHeavy")
    light = ["GuardLight"] if ARMIES[army][0]+" Light gun" in store() else []
    for role in (*FIGURES,*light,*team):
        model = trooper(role,army)
        model.name = ARMIES[army][1]+role
        yield model
    yield distant_person(army)
    if ARMIES[army][0]+" Open bag" in store():
        yield aid_bag(army)
    yield crewman(army)
