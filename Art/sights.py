"""Sights a man can look through. Metres, in the space of the Prop bone: Y up,
-Z to the muzzle.

A drawn sight is a closed housing with a painted lens at either end. A real one
bends the light round its own tube: whoever looks in sees neither the tube nor
the lens in front, only a ring with the world in it. A hollow tube would not
show that. From 7.5 cm behind the eyepiece of an M157 its front end would fill
a fifth of the ring's width. So the shape SightOpen takes away what stands
between the eye and the world and leaves the eyepiece's rim. The game sets it
only for the man whose eyes the player borrows, and only while his eye is behind
the sight. For anybody else the glass stays the dark glass that is painted there.
"""
from collections import namedtuple

import numpy as np

# `glass` is the clear radius of the rear lens, or half its width and height where
# it is a window. `mark` is the number of the aiming mark in SightGlass.shader.
# `exit` is the radius of the disc of light that leaves the eyepiece, the front
# lens over the power: an eye beside it sees black. A collimator has none.
# `length` runs from the glass to the front, and `at` is how far the glass lies
# from EyeCup when that is only a spot on the line of sight.
# A telescope loses its whole housing above `foot`, where its mount begins, up to
# the last `ring` of the eyepiece. Without a foot the sight is short or stands far
# from the eye, where its hood shows round the ring: then only what lies in the
# window's own cone goes. A launcher's sight sits on a wide case. Below the foot
# that keeps only its back, which ends at `case`.
Sight = namedtuple("Sight","glass length foot mark exit ring at case",defaults=(None,0,None,.0140,0,None))
CIRCLE,HOLOGRAM,BARS,CROSS,CHEVRONS,NONE,POSTS,DOT,TUBE = range(9)
RELIEF = .077       # From the eye to EyeCup, as SoldierHands.cs sets the cheek.
SIDES = 24


class Cut:
    """A piece's faces, split along planes. Neighbours share the new corners and
    the paint runs on, so nothing shows until a shape moves one side."""
    def __init__(self,piece):
        self.points = [np.asarray(p,float) for p in piece.points]
        self.faces = [(list(ids),[np.asarray(q,float) for q in uv]) for ids,uv in piece.faces]

    def halve(self,chosen,way,at):
        """Split the chosen faces where way.p = at. Those on the far side."""
        way = np.asarray(way,float)
        d = lambda i:float(self.points[i]@way)-at
        new,beyond = {},set()
        for n in sorted(chosen):
            ids,uv = self.faces[n]
            side = [d(i) for i in ids]
            if max(side)<1e-7:
                continue
            if min(side)>-1e-7:
                beyond.add(n)
                continue
            halves = ([],[]),([],[])
            for k,(i,a) in enumerate(zip(ids,side)):
                j,b = ids[k-1],side[k-1]
                if a*b<0 and min(abs(a),abs(b))>1e-7:
                    # Counted from the lower corner, so both neighbours agree.
                    low,high = min(i,j),max(i,j)
                    if (low,high) not in new:
                        share = d(low)/(d(low)-d(high))
                        new[low,high] = len(self.points),share
                        self.points.append(self.points[low]+(self.points[high]-self.points[low])*share)
                    corner,share = new[low,high]
                    first,last = (uv[k],uv[k-1]) if low==i else (uv[k-1],uv[k])
                    for half in halves:
                        half[0].append(corner)
                        half[1].append(first+(last-first)*share)
                for half,mine in zip(halves,(a<1e-7,a>-1e-7)):
                    if mine:
                        half[0].append(i)
                        half[1].append(uv[k])
            self.faces[n] = halves[0]
            beyond.add(len(self.faces))
            self.faces.append(halves[1])
        # A neighbour that is not split takes the corner into its edge.
        for ids,uv in self.faces:
            k = 0
            while k<len(ids):
                i,j = ids[k-1],ids[k]
                corner,share = new.get((min(i,j),max(i,j)),(None,0))
                if corner is not None:
                    share = share if i<j else 1-share
                    ids.insert(k,corner)
                    uv.insert(k,uv[k-1]+(uv[k]-uv[k-1])*share)
                    k += 1
                k += 1
        return beyond

    def part(self,chosen,rest):
        """Give the chosen faces corners of their own where they meet the rest."""
        shared = {i for n in rest for i in self.faces[n][0]}
        own = {}
        for n in chosen:
            ids = self.faces[n][0]
            for k,i in enumerate(ids):
                if i in shared:
                    if i not in own:
                        own[i] = len(self.points)
                        self.points.append(self.points[i])
                    ids[k] = own[i]

    def corners(self,chosen):
        return {i for n in chosen for i in self.faces[n][0]}

    def normal(self,n):
        p = np.array([self.points[i] for i in self.faces[n][0]])
        way = sum(np.cross(p[k]-p[0],p[k+1]-p[0]) for k in range(1,len(p)-1))
        return way/max(np.linalg.norm(way),1e-12)


def opened(piece,eye,sight):
    """The piece with its sight cut free, and where every corner goes in the
    shape SightOpen."""
    x,y,z = eye
    cut = Cut(piece)
    everything = lambda:set(range(len(cut.faces)))
    span = lambda n,k:(min(cut.points[i][k] for i in cut.faces[n][0]),max(cut.points[i][k] for i in cut.faces[n][0]))
    def sides(chosen,apex):
        """What of these faces shows in the glass, from a point behind it or
        straight on."""
        wide = isinstance(sight.glass,tuple)
        planes = []
        for k in range(4 if wide else SIDES):
            a = 2*np.pi*(k+.5*(not wide))/(4 if wide else SIDES)
            way = np.array((np.cos(a),np.sin(a),0))
            r = abs(way[:2]@sight.glass) if wide else sight.glass
            way[2] = r/apex if apex else 0
            planes.append((way,way@(x,y,z+sight.at)+r))
        # Leave whole what lies outside altogether, before any plane splits it.
        chosen = {n for n in chosen if all(min(way@cut.points[i] for i in cut.faces[n][0])<at-1e-7 for way,at in planes)}
        for way,at in planes:
            chosen = chosen-cut.halve(chosen,way,at)
        return chosen
    if sight.foot is None:
        near = {n for n in everything() if span(n,2)[1]>z+sight.at-sight.length-.001 and span(n,2)[0]<z+sight.at+.001}
        body,lens = sides(near,RELIEF-sight.at),set()
        target = x,y,z+sight.at-sight.length/2
    else:
        # The housing: above its foot, ahead of the ring.
        front,ring = z-sight.length-.004,z-sight.ring
        near = {n for n in everything() if span(n,1)[1]>sight.foot and span(n,2)[1]>front and span(n,2)[0]<z+.002}
        # Its drums reach 5 cm to the side. A launcher's has a case too, on the far side of the tube.
        beside = lambda some:{n for n in some if abs(sum(span(n,0))/2-x)<.05 or abs(x)>.03 and sum(span(n,0))/2*np.sign(x)>abs(x)}
        near = beside(near)
        above = cut.halve(near,(0,1,0),sight.foot)
        ahead = cut.halve(above,(0,0,-1),-ring)
        if sight.case is not None:
            ahead |= cut.halve(beside({n for n in everything()-above if span(n,2)[1]>front}),(0,0,-1),-sight.case)
        body = {n for n in ahead if span(n,2)[0]>front}
        rim = {n for n in everything()-body if span(n,2)[0]>ring-1e-6 and span(n,2)[1]<z+.004
               and all(np.hypot(cut.points[i][0]-x,cut.points[i][1]-y)<.04 for i in cut.faces[n][0])}
        # The mount below keeps its corners. The rim shares its own with the body:
        # what is left between them closes the ring from ahead, and its back is never drawn.
        cut.part(body,everything()-body-rim)
        lens = sides({n for n in rim if cut.normal(n)[2]>.3},0)
        target = x,y,ring-.002
    cut.part(lens or body,everything()-(lens or body))
    if not body or sight.foot is not None and not lens:
        raise ValueError(f"No sight at {eye}: {len(body)} faces of housing, {len(lens)} of glass")
    down = np.array(cut.points)
    gone = cut.corners(body)|cut.corners(lens)
    down[list(gone-cut.corners(everything()-body-lens))] = target
    faces = [(tuple(ids),tuple(tuple(q) for q in uv)) for ids,uv in cut.faces]
    return piece._replace(faces=faces,smooth=range(len(faces)),points=np.array(cut.points)),down


def spot(eye,sight):
    """The point that tells the game about the glass: a corner of it, or the top
    of a round one, named after its mark and its exit pupil in tenths of a
    millimetre."""
    w,h = sight.glass if isinstance(sight.glass,tuple) else (0,sight.glass)
    return f"Sight{sight.mark}_{round(1e4*(sight.exit or 0))}",(eye[0]+w,eye[1]+h,eye[2]+sight.at)
