"""The Amber Vale treeline, brush, rocks and grass tufts."""
from math import sin, cos, radians, tan
from random import Random

from mesh import Model, rotation


def pine(k):
    rnd = Random(3412+k)
    m = Model("Fir"+str(k))
    h = (10.47, 14.61, 7.19)[k]
    m.pipe((0,-.38,0),(.107,h,-.13),.277,"bark",.037,n=10)
    for j in range(78):
        t = j/78
        a = 2.4*j+rnd.uniform(-.47,.47)
        r = (2.84-.21*k)*(1-t*.86)*rnd.uniform(.79,1.23)
        x, z = r*cos(a),r*sin(a)
        y = h*(.14+.86*t)
        center = (.1*t,y,-.13*t)
        tip = (x,y+rnd.uniform(-.95,.18)+1.17*t,z)
        color = "pine"+str(min(2,int(t*2+rnd.random())))
        if j%3 == 0:
            m.pipe(center,(x*.7,y*.4+tip[1]*.6,z*.7),.044,"bark",.012,n=4)
        m.frond(center,tip,(-.513*z,.47,.513*x),color)
        m.frond(center,tip,(-.389*z,-.723,.389*x),color)
    return m


def aspen(k):
    rnd = Random(8932+k)
    m = Model("Aspen"+str(k))
    h = 4.7+k*.49
    m.pipe((0,-.27,0),(.23,h+2.28,.1),.243,"bark",.081,n=10)
    for i in range(14):
        a = i*2.42
        r = 2.16*(1-i/18)
        x, y, z = r*cos(a), h+.318*i, r*sin(a)
        m.pipe((0,h*.4+i*.268,0),(x,y,z),.112,"bark",.034,n=6)
        for j in range(9):
            t = j*2.4
            dx,dz = cos(t),sin(t)
            base = (x*.741,y-.74,z*.741)
            top = (x+dx*1.58,y+rnd.uniform(-.94,1.923),z+dz*1.58)
            tint = ("gold" if k and i%2==1 else "leaf")+str(rnd.randrange(3))
            if j%3==0: m.pipe(base,top,.042,"bark",.01,n=4)
            m.frond(base,top,(dz*.95,rnd.uniform(-.43,.43),-dx*.95),tint)
            m.frond(base,top,(dx*.35,.86,dz*.35),tint)
    return m


def boulders():
    m, rnd = Model("Stone"), Random(11)
    for i in range(8):
        s = 1.52/(1+i*.41)
        x, z = (0, 0) if i == 0 else (rnd.uniform(-1.85, 1.85), rnd.uniform(-1.44, 1.44))
        m.bulb((x, .28*s, z), (1.05*s, s, 1.153*s), "rock"+str(i % 3), 7, 4,
               rotation(13, i*64, 12), lambda: rnd.uniform(.66, 1.22))
    return m


def tuft():
    m, rnd = Model("Tuft"), Random(67)
    for i in range(19):
        x, z = rnd.uniform(-.75, .75), rnd.uniform(-.45, .45)
        h = rnd.uniform(.189, .437)
        a = rnd.uniform(-.196, .196)
        blade = [(x-.013, -.024, z), (x+a, h, z+.079), (x+.019, -.024, z+.016)]
        j = len(m.verts)
        m.verts.extend(blade)
        color = rnd.choice(["straw", "grass", "pine3"])
        m.face((j, j+1, j+2), color)
        m.verts.extend(blade)
        m.face((j+5, j+4, j+3), color)
    return m


def models():
    for k in range(3):
        yield pine(k)
    for k in range(2):
        yield aspen(k)
    yield boulders()
    yield tuft()
