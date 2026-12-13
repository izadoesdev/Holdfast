"""Open windbreaks, orchard trees and river scrub at Alder Reach."""
from functools import cache
from math import sin, cos, pi
from random import Random

import numpy as np
from PIL import Image, ImageDraw
from mathutils import Vector

from mesh import Atlas, Model, MODELS, rotation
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


class Plant(Model):
    def __init__(self,name):
        super().__init__(name,GROVE)
        self.cards = set()

    def frond(self,p,tip,side,tile):
        start = len(self.faces)
        super().frond(p,tip,side,tile)
        self.cards.update((start,start+1))

    def object(self,material,collection):
        obj = super().object(material,collection)
        if not self.cards:
            return obj
        # Light leaf clusters like volumes. Opposite faces of one card share
        # the canopy normal, so a spray never turns into a dark flat triangle.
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

    def export(self,material):
        grove_sheet()
        return super().export(material)


def pine(k):
    rnd = Random(3412+k)
    m = Plant("Fir"+str(k))
    h = (12.6,14.5,10.4)[k]
    m.pipe((0,-.38,0),(.107,h,-.13),.181,"bark",.018,n=8)
    for j in range(74):
        t = j/74
        a = 2.4*j+rnd.uniform(-.47,.47)
        # Long mid-level boughs and a short leader; avoid bare spires at the tip.
        r = (2.16-.14*k)*(1-t**1.45*.86)*rnd.uniform(.71,1.23)
        x,z = r*cos(a),r*sin(a)
        y = h*((.19,.31,.16)[k]*(1-t)+t)
        center = (.107*y/h,y,-.13*y/h)
        tip = (x+center[0],y+rnd.uniform(-.91,-.15)*(1-t)+.55*t,z+center[2])
        color = "pine"+str(min(2,int(t*1.7+rnd.random())))
        if j%4 == 0:
            m.pipe(center,(x*.7,y*.4+tip[1]*.6,z*.7),.041,"bark",.012,n=4)
        m.frond(center,tip,(-.49*z,rnd.uniform(-.26,.26),.49*x),color)
        m.frond(center,tip,(-.19*z,-.33*r,.19*x),color)
    return m


def aspen(k):
    rnd = Random(8932+k)
    m = Plant("Aspen"+str(k))
    bark = "birch" if k else "bark"
    h = 10.4+k*1.62
    m.pipe((0,-.31,0),(.23,h,.1),.193,bark,.032,n=9)
    for i in range(19):
        t = i/19
        a = i*2.4+rnd.uniform(-.34,.34)
        # The orchard variety forks into a rounder crown than the upright birch.
        r = (1.94-k*.61)*rnd.uniform(.64,1.21)*sin(pi*(.18+t*.8))**.62
        origin = (.22*t,h*(.29+t*.65),.1*t)
        x,y,z = r*cos(a),origin[1]+rnd.uniform(.91,1.67),r*sin(a)
        m.pipe(origin,(x,y,z),.079*(1-t*.68),bark,.017,n=5)
        for j in range(7):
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
    return m


def brush():
    m, rnd = Plant("Brush"), Random(26)
    for i in range(24):
        a = 2*pi*i/24
        radius = rnd.uniform(.32,1.19)
        x,z = cos(a)*radius,sin(a)*radius
        y = rnd.uniform(.77,2.28)-.48*radius
        if i%3==0:
            m.pipe((.12*x,-.11,.12*z),(x*.78,y*.79,z*.78),.031,"bark",.009,n=4)
        m.frond((0,-.07,0),(x,y,z),(-.53*sin(a),.17,.53*cos(a)),"leaf"+str(i%2))
    return m


def boulders():
    m, rnd = Plant("Stone"), Random(11)
    for i in range(7):
        s = 1.17/(1+i*.52)
        x,z = (0,0) if i==0 else (rnd.uniform(-1.25,1.25),rnd.uniform(-1.1,1.1))
        m.bulb((x,.16*s,z),(1.05*s,.72*s,1.15*s),"rock"+str(i%3),8,5,
               rotation(13,i*64,12),lambda: rnd.uniform(.65,1.17))
    return m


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
