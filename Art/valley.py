"""Open windbreaks, orchard trees and river scrub at Alder Reach."""
from functools import cache
from math import sin, cos, pi
from random import Random

import numpy as np
from PIL import Image, ImageDraw
from mathutils import Vector

from mesh import Atlas, Model, MODELS, Part, rotation
from paint import image, noise, rgb

COLORS = {
    "pine0": "384635", "pine1": "45583c", "pine2": "61734a", "bark": "524736",
    "leaf0": "535f32", "leaf1": "697941", "leaf2": "88904e", "birch": "aba590",
    "ochre0": "635f33", "ochre1": "80783d", "ochre2": "a69b51", "grass": "a19c5d",
    "rock0": "736f61", "rock1": "817f71", "rock2": "968d7e", "rush": "81804a"
}
GROVE = Atlas("Grove", COLORS, 4)


def spray(name, base, rnd):
    """A stem, pairs of side shoots and clusters of individual leaves, in a 442px UV inset."""
    tile = Image.new("RGBA",(512,512))
    d = ImageDraw.Draw(tile)
    uniform = rnd.uniform

    def tint(amount):
        return tuple(int(v*amount) for v in base)

    if name in ("grass","rush"):
        for _ in range(48):
            x = uniform(198,314)
            dx = uniform(-126,126)
            y = uniform(47,330)+abs(dx)*.72
            d.polygon([(x-4,480),(x+dx*.4,y+74),(x+dx,y),(x+dx*.4+4,y+75),(x+4,480)],
                      tint(uniform(.62,1.29)))
        return tile

    fir = name.startswith("pine")
    d.line((256,480,256,67),"#504432",5)
    for j in range(17):
        t = j/17
        a = (1 if j%2 else -1)*uniform(.78,1.43)
        length = uniform(143,201)*(1-t**2*.81)
        y = 441-t*349
        dx,dy = length*sin(a),-length*cos(a)
        d.line((256,y,256+dx,y+dy),"#5b4d36",3)
        for k in range(10):
            u = (k+1)/11
            cx,cy = 256+u*dx,y+u*dy
            b = a+(-1 if k%2 else 1)*uniform(.38,1.29)
            reach = uniform(37,79)*(1-u*.43)
            ex,ey = reach*sin(b),-reach*cos(b)
            d.line((cx,cy,cx+ex,cy+ey),"#685436",2)
            tone = uniform(.71,1.16)*(.85+t*.27)
            for _ in range(21 if fir else 8):
                v = rnd.random()
                x,z = cx+v*ex,cy+v*ey
                yaw = b+uniform(-1.42,1.42)
                size = uniform(9,21)
                vx,vz = size*sin(yaw),-size*cos(yaw)
                color = tint(tone*uniform(.71,1.33))
                if fir:
                    d.line((x,z,x+vx,z+vz),color,rnd.randint(2,4))
                else:
                    px,pz = x+vx*.54,z+vz*.54
                    d.polygon([(x,z),(px-vz*.39,pz+vx*.39),(x+vx,z+vz),
                               (px+vz*.39,pz-vx*.39)],color)
    return tile


@cache
def grove_sheet():
    rng, rnd = np.random.default_rng(489), Random(383)
    sheet = Image.new("RGBA",(2048,2048))
    for tile,(i,j) in GROVE.tiles.items():
        base = rgb(COLORS[tile])
        if tile in ("bark","birch") or tile.startswith("rock"):
            def grain(x,y=None):
                return noise(rng,512,512,x,y)
            value = grain(6)*14+grain(31)*9+grain(128)*9+rng.normal(0,6,(512,512))
            if tile=="birch":
                value -= (grain(8,66)>.57)*78
            elif tile=="bark":
                value += grain(19,4)*29
            art = image(base+value[:,:,None])
        else:
            art = spray(tile,base,rnd)
        sheet.paste(art,(i*512,j*512))
    sheet.save(MODELS/"Grove.png")


class Cards:
    """Leaf cards lit like volumes. Opposite faces of one card share the canopy
    normal, so a spray never turns into a dark flat triangle."""
    def frond(self,p,tip,side,tile):
        if not hasattr(self,"cards"):
            self.cards = set()
        start = len(self.faces)
        Part.frond(self,p,tip,side,tile)
        self.cards.update((start,start+1))

    def object(self,material,collection):
        obj = Part.object(self,material,collection)
        if not getattr(self,"cards",None):
            return obj
        data = obj.data
        normals = [Vector((0,0,0)) for _ in data.loops]
        for index in self.cards:
            face = data.polygons[index]
            face.use_smooth = True
            for corner in face.loop_indices:
                p = data.vertices[data.loops[corner].vertex_index].co
                normals[corner] = Vector((p.x,p.y,1.45)).normalized()
        data.normals_split_custom_set(normals)
        return obj


class Foliage(Cards,Part):
    pass


class Plant(Cards,Model):
    """A plant drawn close up, with `<name>_LOD1` as the cheaper mesh the landscape
    instances once the view is wide."""
    def __init__(self,name,build=None):
        Model.__init__(self,name,GROVE)
        if build:
            build(self,True)
            far = Foliage(name+"_LOD1",(0,0,0),GROVE)
            self.parts.append(far)
            build(far,False)

    def export(self,material):
        grove_sheet()
        return super().export(material)


def trunk(m,base,top,r,tip,tile,fine,lean=(0,0)):
    """Tapered trunk with a root flare; close up it is rounder and slightly sinuous."""
    if not fine:
        m.pipe(base,top,r,tile,tip,n=8)
        return
    a,b = Vector(base),Vector(top)
    points = [a.lerp(b,t)+Vector((lean[0]*sin(t*5.1),0,lean[1]*sin(t*3.7)))*t for t in (0,.04,.12,.3,.55,.8,1)]
    radii = [r*1.55,r*1.2,r,r*.85,r*.62,(r*.4+tip),tip]
    m.tube(points,radii,tile,12)


def pine(k):
    def build(m,fine):
        rnd = Random(3412+k)
        h = (12.6,14.5,10.4)[k]
        trunk(m,(0,-.38,0),(.107,h,-.13),.181,.018,"bark",fine,(.05,.04))
        count = 110 if fine else 74
        for j in range(count):
            t = j/count
            a = 2.4*j+rnd.uniform(-.47,.47)
            # Long mid-level boughs and a short leader; avoid bare spires at the tip.
            r = (2.16-.14*k)*(1-t**1.45*.86)*rnd.uniform(.71,1.23)
            x,z = r*cos(a),r*sin(a)
            y = h*((.19,.31,.16)[k]*(1-t)+t)
            center = (.107*y/h,y,-.13*y/h)
            droop = rnd.uniform(-.91,-.15)*(1-t)+.55*t
            tip = (x+center[0],y+droop,z+center[2])
            color = "pine"+str(min(2,int(t*1.7+rnd.random())))
            if fine and j%2 == 0 and t < .85:
                # A drooping bough under each layered spray.
                mid = (x*.55+center[0],y+droop*.35+.12,z*.55+center[2])
                m.tube([center,mid,(x*.85+center[0],y+droop*.8,z*.85+center[2])],[.05*(1-t)+.012,.025,.008],"bark",4)
            elif j%4 == 0:
                m.pipe(center,(x*.7,y*.4+tip[1]*.6,z*.7),.041,"bark",.012,n=4)
            m.frond(center,tip,(-.49*z,rnd.uniform(-.26,.26),.49*x),color)
            m.frond(center,tip,(-.19*z,-.33*r,.19*x),color)
            if fine and j%3 == 0:
                # A second, shorter layer under the bough thickens the tier.
                under = (x*.8+center[0],y+droop-.25,z*.8+center[2])
                m.frond((center[0],y-.15,center[2]),under,(-.4*z,.1,.4*x),"pine"+str(max(0,int(t*1.7)-1)))
    return Plant("Fir"+str(k),build)


def aspen(k):
    def build(m,fine):
        rnd = Random(8932+k)
        bark = "birch" if k else "bark"
        h = 10.4+k*1.62
        trunk(m,(0,-.31,0),(.23,h,.1),.193,.032,bark,fine,(.08,.06))
        for i in range(19):
            t = i/19
            a = i*2.4+rnd.uniform(-.34,.34)
            # The orchard variety forks into a rounder crown than the upright birch.
            r = (1.94-k*.61)*rnd.uniform(.64,1.21)*sin(pi*(.18+t*.8))**.62
            origin = (.22*t,h*(.29+t*.65),.1*t)
            x,y,z = r*cos(a),origin[1]+rnd.uniform(.91,1.67),r*sin(a)
            if fine:
                # A bent limb that thins out into the crown.
                elbow = (origin[0]*.5+x*.5,origin[1]*.4+y*.6+.25,origin[2]*.5+z*.5)
                m.tube([origin,elbow,(x,y,z)],[.085*(1-t*.68),.05*(1-t*.5),.015],bark,6)
            else:
                m.pipe(origin,(x,y,z),.079*(1-t*.68),bark,.017,n=5)
            for j in range(10 if fine else 7):
                b = a+j*2.4
                dx,dz = cos(b),sin(b)
                span = rnd.uniform(.78,1.32)*(1-k*.17)
                base = (x*.81,y-.45,z*.81)
                top = (x+dx*span,y+rnd.uniform(-.61,1.16),z+dz*span)
                hue = "ochre" if k and i%3 else "leaf"
                tint = hue+str(min(2,int(1.56*t+rnd.random()*1.44)))
                m.frond(base,top,(dz*.62,rnd.uniform(-.44,.44),-dx*.62),tint)
                if j%2==0:
                    m.frond(base,top,(-.27*dz,.51,.27*dx),tint)
    return Plant("Aspen"+str(k),build)


def brush():
    def build(m,fine):
        rnd = Random(26)
        count = 40 if fine else 24
        for i in range(count):
            a = 2*pi*i/count
            radius = rnd.uniform(.32,1.19)
            x,z = cos(a)*radius,sin(a)*radius
            y = rnd.uniform(.77,2.28)-.48*radius
            if fine and i%2==0:
                m.tube([(.12*x,-.11,.12*z),(x*.45,y*.5,z*.45),(x*.78,y*.79,z*.78)],[.035,.02,.008],"bark",4)
            elif i%3==0:
                m.pipe((.12*x,-.11,.12*z),(x*.78,y*.79,z*.78),.031,"bark",.009,n=4)
            m.frond((0,-.07,0),(x,y,z),(-.53*sin(a),.17,.53*cos(a)),"leaf"+str(i%2))
    return Plant("Brush",build)


def boulders():
    def build(m,fine):
        rnd = Random(11)
        for i in range(7):
            s = 1.17/(1+i*.52)
            x,z = (0,0) if i==0 else (rnd.uniform(-1.25,1.25),rnd.uniform(-1.1,1.1))
            first = len(m.verts)
            if not fine:
                m.bulb((x,.16*s,z),(1.05*s,.72*s,1.15*s),"rock"+str(i%3),8,5,
                       rotation(13,i*64,12),lambda: rnd.uniform(.65,1.17))
                continue
            # Close up: more facets, broad fractured planes and a flattened bed.
            m.bulb((x,.16*s,z),(1.05*s,.72*s,1.15*s),"rock"+str(i%3),14,8,rotation(13,i*64,12))
            cuts = [(Vector((rnd.uniform(-1,1),rnd.uniform(-.3,1),rnd.uniform(-1,1))).normalized(),
                     rnd.uniform(.55,.85)) for _ in range(6)]
            center = Vector((x,.16*s,z))
            for k in range(first,len(m.verts)):
                v = Vector(m.verts[k])-center
                for normal,depth in cuts:
                    reach = v.dot(normal)-depth*s
                    if reach > 0:
                        v -= normal*reach*.85
                v *= 1+.04*sin(7*v.x/s+3*v.z/s)
                m.verts[k] = tuple(center+v)
    return Plant("Stone",build)


def tuft():
    m, rnd = Plant("Tuft"), Random(67)
    for i in range(7):
        a = i*2.4
        x,z = cos(a)*.05,sin(a)*.05
        m.frond((x,-.036,z),(2.5*x,rnd.uniform(.15,.39),2.5*z),
                (-z*4,.03,x*4),"rush" if i%2 else "grass")
    return m


def models():
    for k in range(3):
        yield pine(k)
    for k in range(2):
        yield aspen(k)
    yield boulders()
    yield tuft()
