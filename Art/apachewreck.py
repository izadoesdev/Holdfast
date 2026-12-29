"""Stopped and burnt Apache deltas.
"""
from math import radians

import numpy as np
from mathutils import Matrix

from apacherig import CRADLE, MAIN, RADIUS, RING, SHIFT, TAIL, TAIL_RADIUS
from armour import Loss, Plate, blender, circle
import roadwreck


# Blender frame, +Y forward. Smoke follows the buckled engine shroud
# and the torn canopy. The wing stations stay with the fixed hull.
mast = np.array(blender(MAIN+SHIFT))
LOSSES = {"Apache": Loss(((.921,mast[1]-.61,2.23),(-.12,mast[1]+1.89,2.524),None),(RING+SHIFT,CRADLE+SHIFT,0,0),
                         limit=(RADIUS,TAIL.z+TAIL_RADIUS+SHIFT.z),unburnt=True)}


def buckle(q):
    """Settle the keel on its gear, fold the tail and collapse the hot shoulder."""
    x,y,z = q.T
    aft = mast[1]-y
    bend = np.maximum(aft-5.32,0)
    x -= .31*bend
    y += .051*bend
    z -= np.minimum(.372,bend*.172)*np.clip(z/.42,0,1)
    # Crease the cowl, its attached latches and the exposed rim together.
    crush = np.clip(x+.19,0,1)*np.clip(1.42-.61*abs(aft-.71),0,1)
    z -= .432*crush*np.maximum(0,z-1.611)
    x -= .122*crush*np.maximum(0,z-1.738)


def damage(name,tag,obj,q,stopped):
    keep = np.ones(len(q),bool)
    if tag.startswith(("Store","Rocket")) or tag in ("Pilot_Detail","Gunner_Detail","PilotHead_Detail","GunnerHead_Detail"):
        # A shared loss has no ammunition or crew state. Leave the rails bare.
        return ~keep
    if tag in ("Turret","Turret_Detail","Cradle","Emitter"):
        roadwreck.mount(name,LOSSES[name],tag,obj,q,stopped)
        return keep
    if stopped:
        if tag in ("DoorPilot","Pilot_Glass"):
            pin = obj.matrix_world.translation
            end = obj.users_collection[0].objects[name+"_DoorPilotEnd"].matrix_world.translation
            q[:] = (q-np.asarray(pin))@np.asarray(Matrix.Rotation(radians(58),3,end-pin)).T+np.asarray(pin)
        if tag=="Blade2":
            # Fold the damaged outer panel down from the first break.
            r = np.linalg.norm(q[:,:2]-mast[:2],axis=1)
            q[:,2] -= np.maximum(0,r-3.37)*.582
        return keep
    if tag.endswith("Glass"):
        return ~keep
    if tag=="DoorGunner":
        roadwreck.fallen(q,2.36,4.812,29,y=90)
    elif tag in ("Blade0","Blade2"):
        s = 1 if tag=="Blade0" else -1
        roadwreck.fallen(q,s*3.91,mast[1]-.36*s,42,y=4)
    elif tag.startswith("Blade"):
        r = np.linalg.norm(q[:,:2]-mast[:2],axis=1)
        q[:,2] -= np.maximum(0,r-2.051)*.545
    elif tag=="TailRotor":
        roadwreck.fallen(q,-2.31,-4.695,12,y=90)
    else:
        buckle(q)
    return keep


def deck(name,far,stopped):
    p = Plate("Torn",(0,0,0),None)
    # Frayed bonding straps at the root of the damaged blade, visible
    # against the sky even on a recoverable hard landing.
    for i in range(2 if far else 5):
        x,y,z = mast
        p.tube([(x-.508,y-.515,z+.041),(x-.611,y-.593,z+.12+i*.014),
                (x-.684-i*.022,y-.782,z+.047),(x-.703,y-.839-i*.018,z-.113)],.009,.136,5)
    if stopped:
        return p
    rim = []
    for i,(a,b) in enumerate(circle(15)):
        rim.append((1.076+a*.29,mast[1]-.61+b*.421,2.636+.016*(i%3)))
    p.tube(rim+rim[:1],.024,.045,6)
    for i,tip in enumerate(rim):
        a,b = np.array(rim[i-1]),np.array(tip)
        lip = (a+b)*.5+np.array((.031*(i%3-1),.051,.096+.065*(i%4)))
        p.sweep([[a,b,lip],[a-(0,0,.018),b-(0,0,.018),lip-(0,0,.018)]],.092 if i%2 else .038)
    p.pipe((1.076,mast[1]-.61,2.604),(1.076,mast[1]-.61,2.665),.283,.019,cap=.012,n=20)
    q = np.array(p.verts)
    buckle(q)
    p.verts = list(q)
    return p
