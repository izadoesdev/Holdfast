"""Blade loss and forced landing poses. Blender coordinates, +Y forward, Z up."""
from math import radians

import numpy as np
from mathutils import Matrix, Vector

from armour import Loss, Plate
import wrecks

# Engine opening and upper cabin of the collapsed fuselage, for the shared burn finish.
# The limit is the standing airframe including tail cuffs and wing fittings.
LOSSES = {
    "Ka52": Loss(((1.04,.92,2.31),(-.21,3.68,2.16),None),limit=(3.66,7.11),unburnt=True,fold=(2.54,1)),
    "Mi8": Loss(((.62,4.70,3.21),(-.36,6.25,2.48),None),limit=(2.43,9.58),unburnt=True,fold=(2.57,-1)),
    "Z10": Loss(((.98,-.36,2.29),(-.14,2.08,2.54),None),limit=(2.59,7.26),unburnt=True,fold=(2.63,1)),
    "Z8L": Loss(((1.02,3.02,3.12),(-.39,5.98,2.67),None),limit=(2.65,9.91),unburnt=True,fold=(3.21,-1)),
}


def skin(obj,q,centre):
    """Remove only complete long airfoil shells. Keep the spindles, links and pins."""
    reach = np.linalg.norm(q-centre,axis=1)
    keep = np.ones(len(q),bool)
    limit = reach.max()/2
    for ids in wrecks.islands(obj.data):
        if reach[ids].max()>limit:
            keep[ids] = False
    assert keep.any() and not keep.all(),obj.name
    return keep


class RotorLoss:
    LOSSES = LOSSES

    def __init__(self):
        self.stopped = None

    def bind(self,name,obj,stopped):
        self.stopped = stopped
        self.roots = {}
        prefix = name+"_"
        self.pins = {o.name[len(prefix):]:np.array(o.matrix_world.translation)
                     for o in obj.users_collection[0].objects if o.name.startswith(prefix)}
        # These guns have no inspection rotation baked into the master. The
        # retained-mount path restores the live bearing without moving the vents.
        if "Turret" in self.pins:
            def station(tag):
                x,y,z = self.pins[tag]
                return (x,z,-y)
            LOSSES[name] = LOSSES[name]._replace(mount=(station("Turret"),station("Cradle"),0,0))

    def buckle(self,name,q):
        # The hub, cuffs, spar ends and the roof beneath them share one deformation.
        # The tail kinks at its own narrow frame. Let the skid or tailwheel bear on the ground.
        frame,side = LOSSES[name].fold
        _,mast,height = self.pins["Rotor"]
        x,y,z = q.T
        load = np.maximum(0,z-height*.51)*np.clip(1-abs(y-mast)/3,0,1)*np.clip(2-abs(x),0,1)
        boom = np.maximum(0,-y-frame)
        x += side*(.18*boom-.27*load)
        y += .038*boom
        z -= .32*load+np.minimum(np.maximum(0,z-.015),.18*boom)

    def damage(self,name,tag,obj,q,stopped):
        if stopped!=self.stopped:
            self.bind(name,obj,stopped)
        pins = self.pins
        crew = tag.endswith("_Detail") and tag.startswith(("Pilot","Gunner","Copilot","Chief"))
        if (crew or tag.startswith(("Store","Rocket")) or
                not stopped and (tag.endswith("Glass") or tag in ("DoorGunner","SliderR"))):
            return np.zeros(len(q),bool)

        if tag.startswith(("Blade","UpperBlade")):
            pin = pins[tag]
            hub = pins["RotorUpper" if tag.startswith("Upper") else "Rotor"]
            axis = pin-hub
            axis /= np.linalg.norm(axis)
            keep = skin(obj,q,pin)
            # Use the actual end of the feather spindle rather than the shorter flap pivot.
            reach = (q-pin)@axis
            root = pin+axis*(reach[keep].max()-.064)
            across = np.cross(axis,(0,0,1))
            chord = np.ptp((q[~keep]-pin)@across)
            self.roots[tag] = (root,axis,across,chord)
        elif tag=="TailRotor":
            keep = skin(obj,q,pins[tag])
        else:
            keep = np.ones(len(q),bool)
        if tag in ("SliderL","SliderL_Glass"):
            q += pins["SliderLEnd"]-pins["SliderL"]
        elif tag in ("DoorPilot","Pilot_Glass"):
            hinge = pins["DoorPilot"]
            axis = Vector(pins["DoorPilotEnd"]-hinge).normalized()
            angle = radians(58 if stopped else 23)
            turn = Matrix.Rotation(-angle*np.sign(hinge[0]*axis.y),3,axis)
            q[:] = (q-hinge)@np.array(turn).T+hinge
        if not stopped:
            self.buckle(name,q)
        return keep

    def deck(self,name,far,stopped):
        # Each cuff carries a folded sandwich section, with split spars exposed at its end.
        part = Plate("Torn",(0,0,0),None)
        up = np.array((0.,0.,1.))
        for i,(tag,(root,axis,across,chord)) in enumerate(sorted(self.roots.items())):
            length = chord*((1.36+.47*(i%3)) if stopped else (.42+.23*(i%3)))
            drop = length*(.28 if stopped else .52)
            twist = -.084 if i%2 else .084
            def at(t,u,h):
                return Vector(root+axis*(length*t)+across*(chord*u)+up*(h+twist*t*u-drop*t*t))
            rings = []
            for t,w in ((0,.16),(.36,.257),(1,.37)):
                rings.append([at(t+split*t*t,u*w,h) for u,h,split in
                    ((-1,-.016,0),(.24,-.023,-.13),(1,-.013,.088),
                     (1,.014,.088),(.24,.024,-.13),(-1,.016,0))])
            part.sweep(rings,.061 if stopped else .025,.103)
            if not far:
                for sign in (-1,1):
                    part.tube([at(.71,.169*sign,0),at(1,.204*sign,0),
                               at(1.25+.089*sign,.233*sign,.052*sign)],.013,.094,5)
        q = np.array(part.verts)
        if not stopped:
            self.buckle(name,q)
            part.verts = list(q)
        expected = {tag for tag in self.pins if tag.startswith(("Blade","UpperBlade")) and tag[-1].isdigit()}
        assert self.roots and self.roots.keys()==expected and np.max(abs(q))<32767/4096,name
        print("ROTOR LOSS",name,"stopped" if stopped else "wreck",len(self.roots),
              "broken main blades, extra reach",round(float(np.max(abs(q))),3),flush=True)
        return part
