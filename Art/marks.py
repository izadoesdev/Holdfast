"""Faction flags and role art. The 16-unit role grid maps to pixels on a report.
Keep the outer unit clear of neighbours when the atlas is mipmapped.
Run directly to update the flags and role strip, or via hud.py for a full sheet.
"""
from math import atan2, cos, pi, sin

import numpy as np
from PIL import Image, ImageDraw

TOP, CELL, SCALE = 576, 64, 16
FACTIONS = ("", "_Rival", "_Free", "_China")  # Faction order, shared with the uniform dyes.
PENNANT = (0,.18,.30,.44,.56,.70,.82,1)


def star(draw, x, y, radius, color, angle=-pi/2):
    points = []
    for i in range(10):
        a = angle+i*pi/5
        r = radius if i%2==0 else radius*cos(2*pi/5)/cos(pi/5)
        points.append((x+r*cos(a),y+r*sin(a)))
    draw.polygon(points,color)


def flag(suffix, size):
    """Draw at the real aspect ratio before packing the HUD or a square cloth UV."""
    h = 1560  # Whole thirds, thirteenths and twentieths.
    w = h*19//10 if suffix=="" else h*3//2
    cloth = Image.new("RGB",(w,h),"white")
    draw = ImageDraw.Draw(cloth)
    if suffix=="":
        stripe = h//13
        for y in range(0,h,2*stripe):
            cloth.paste("#b31942",(0,y,w,y+stripe))
        width,height = w*2//5,7*stripe
        cloth.paste("#0a3161",(0,0,width,height))
        for row in range(1,10):
            for column in range(1 if row%2 else 2,12,2):
                star(draw,column*width/12,row*height/10,.0308*h,"white")
    elif suffix=="_Rival":
        cloth.paste("#0039a6",(0,h//3,w,2*h//3))
        cloth.paste("#d52b1e",(0,2*h//3,w,h))
    elif suffix=="_Free":
        # The three cloth strips sewn into Art/free_works.py's tapered pennant.
        cloth.paste("#d9973e",(0,0,w,h))
        for top,bottom in zip(PENNANT[1::2],PENNANT[2::2]):
            cloth.paste("#dfd9bc",(0,round(h*top),w,round(h*bottom)))
    elif suffix=="_China":
        cloth.paste("#de2910",(0,0,w,h))
        unit = h/20
        star(draw,5*unit,5*unit,3*unit,"#ffde00")
        for x,y in ((10,2),(12,4),(12,7),(10,9)):
            star(draw,x*unit,y*unit,unit,"#ffde00",atan2(5-y,5-x))
    else:
        raise ValueError(f"Unknown flag: {suffix}")
    return cloth.resize(size,Image.Resampling.LANCZOS)


class Pen:
    def __init__(self):
        self.image = Image.new("L", (16*SCALE, 16*SCALE))
        self.draw = ImageDraw.Draw(self.image)

    def poly(self, *points, fill=255):
        self.draw.polygon([(x*SCALE, y*SCALE) for x, y in points], fill=fill)

    def box(self, x, y, right, bottom, radius=0, fill=255):
        self.draw.rounded_rectangle((x*SCALE, y*SCALE, right*SCALE-1, bottom*SCALE-1),
                                    radius*SCALE, fill=fill)

    def disc(self, x, y, r, fill=255):
        self.draw.ellipse(((x-r)*SCALE, (y-r)*SCALE, (x+r)*SCALE-1, (y+r)*SCALE-1), fill=fill)

    def shield(self):
        self.poly((1, 3), (8, 1), (15, 3), (14, 10), (8, 15), (2, 10))

    def wheels(self, *xs):
        for x in xs:
            self.disc(x, 12.75, 1.75)


def rifles(p):
    # Broad helmet rim, open visor and angular cheek guards.
    p.disc(8, 7, 6)
    p.box(1, 8, 15, 14, fill=0)
    p.poly((1, 7), (15, 7), (15, 9), (12, 9), (12, 12), (8, 15), (4, 12), (4, 9), (1, 9))
    p.poly((5.5, 9), (10.5, 9), (10.5, 11), (8, 12.5), (5.5, 11), fill=0)
    p.box(7, 1, 9, 5, fill=0)


def engineers(p):
    p.poly((1, 12.5), (8, 5.5), (10.5, 8), (3.5, 15))
    p.poly((4, 4), (7, 1), (8, 1), (10, 3), (10, 4), (12, 4),
           (15, 7), (15, 8), (12, 11), (11, 11), (4, 5))


def gunners(p):
    # Three bars inside a heavy infantry shield.
    p.shield()
    for x in (4, 7, 10):
        p.poly((x, 5.5), (x+1, 4), (x+2, 5.5), (x+2, 10), (x, 10), fill=0)


def carrier(p):
    # Front view with a split windscreen and wide wheel arches.
    p.poly((1, 6), (4, 2), (12, 2), (15, 6), (15, 10), (12, 12), (4, 12), (1, 10))
    p.poly((3.5, 7), (5, 4), (11, 4), (12.5, 7), fill=0)
    p.box(7, 3, 9, 7)
    for x in (1, 11):
        p.box(x, 10, x+4, 14.5, .5)
        p.box(x+.5, 8.5, x+3.5, 10, fill=0)


def ambulance(p):
    p.box(1, 2, 11, 10, .5)
    p.poly((10, 5), (13, 5), (15, 8), (15, 10), (10, 10))
    p.box(5, 3, 7, 9, fill=0)
    p.box(3, 5, 9, 7, fill=0)
    p.wheels(4, 12)


def workshop(p):
    p.disc(10.5, 5.5, 4.5)
    p.poly((12, 0), (8.75, 3.25), (9, 7), (12.5, 7.25), (16, 4), (16, 0), fill=0)
    p.poly((2, 10), (7, 5), (11, 9), (6, 14))
    p.disc(4, 12, 3)
    p.disc(4, 12, 1.25, 0)


def antiarmor(p):
    # A lightning-shaped split through the shield.
    p.shield()
    p.poly((8, 0), (4, 9), (8, 9), (5, 16), (7, 16), (12, 6), (8, 6), (12, 0), fill=0)


def tank(p):
    p.poly((1, 9), (2, 7), (4, 7), (5, 3), (10, 3), (11, 7), (13, 7), (14, 9))
    p.box(9, 4, 15, 6)
    p.poly((1, 10.5), (14, 10.5), (12, 14), (3, 14))
    for x in (4.5, 7.5, 10.5):
        p.disc(x, 12, .85, 0)


def ifv(p):
    # A high, swept hull with a contrasting infantry chevron.
    p.poly((1, 5), (10, 5), (15, 9), (15, 10.5), (1, 10.5))
    p.poly((2, 5), (3, 2), (7, 2), (8, 5))
    p.box(6, 2, 12, 3.75)
    p.poly((3, 5.5), (6, 7.5), (9, 5.5), (9, 8), (6, 10), (3, 8), fill=0)
    p.poly((1, 12), (15, 12), (13, 14.5), (3, 14.5))


def afv(p):
    # Six-wheel MRAP with a high cab and a roof gun.
    p.box(5, 1.5, 9, 5)
    p.box(8, 2, 14, 3.5)
    p.poly((1, 5.5), (2, 4.5), (10, 4.5), (12, 7.5), (15, 8.5), (15, 10), (1, 10))
    p.poly((7, 6), (9.25, 6), (10.5, 8), (7, 8), fill=0)
    p.box(3, 6, 5.5, 8, fill=0)
    p.wheels(3, 8, 13)


def sniper(p):
    p.disc(8, 8, 6)
    p.disc(8, 8, 4, 0)
    p.box(7, 1, 9, 15, fill=0)
    p.box(1, 7, 15, 9, fill=0)
    p.disc(8, 8, 2)


def specialists(p):
    # Crossed pick and shovel.
    p.poly((2, 4), (4, 2), (13, 11), (11, 13))
    p.poly((1, 3), (3, 1), (5, 1), (6, 2), (2, 6), (1, 5))
    p.poly((1, 13), (10, 4), (12, 6), (3, 15))
    p.poly((7, 1), (11, 1.5), (14.5, 5), (15, 9), (12, 6), (10, 4))
    p.poly((9, 11), (11, 9), (14, 10), (15, 15), (10, 14))


def mortar(p):
    p.poly((3, 11), (7, 4), (10, 6), (6, 13))
    p.poly((6.5, 2.5), (7.5, 1), (13, 4), (12, 5.75))
    p.poly((8, 8), (10, 7), (15, 14.5), (12, 14.5))
    p.box(1, 12, 9, 14.5)


def drone(p):
    p.poly((3, 5), (5, 3), (13, 11), (11, 13))
    p.poly((3, 11), (11, 3), (13, 5), (5, 13))
    for x in (4, 12):
        for y in (4, 12):
            p.disc(x, y, 3)
            p.disc(x, y, 1.25, 0)
    p.box(6, 5, 10, 11, 1)


def medic(p):
    p.box(5.5, 1, 10.5, 15, .5)
    p.box(1, 5.5, 15, 10.5, .5)


def excavator(p):
    p.box(1, 12, 10, 14.5, 1.25)
    p.poly((1, 10.5), (1, 5), (5, 5), (7, 8), (9, 8), (9, 10.5))
    p.poly((5, 8), (9, 1), (12, 1), (15, 9), (13, 9), (10.5, 4), (7, 10))
    p.poly((11, 8), (15, 8), (15, 13), (12, 12))
    p.box(2.5, 6.5, 4.5, 9, fill=0)


def hauler(p):
    p.poly((1, 4), (2, 3), (8, 3), (9, 4), (9, 10), (1, 10))
    p.box(4, 3, 6, 6, fill=0)
    p.poly((10.5, 5), (13, 5), (15, 8), (15, 10), (10.5, 10))
    p.wheels(4, 12)


# FieldHud.Icon starts at x = 64. CommandPanels.Insignia selects slots from 80.
MARKS = [rifles, engineers, gunners, carrier, ambulance, workshop, antiarmor,
         tank, ifv, afv, sniper, specialists, mortar, drone, medic, excavator, hauler]


def cells():
    for n, mark in enumerate(MARKS, 1):
        pen = Pen()
        mark(pen)
        cell = Image.new("RGBA", (CELL, CELL), "white")
        alpha = pen.image.resize(cell.size, Image.Resampling.LANCZOS)
        # Lanczos reaches into the reserved outer grid unit.
        ImageDraw.Draw(alpha).rectangle((0,0,CELL-1,CELL-1), outline=0, width=CELL//16)
        cell.putalpha(alpha)
        yield mark.__name__, (n*CELL, TOP), cell
    # Repeated edge pixels beside the map keep the cloth opaque down to the small HUD icons.
    for i,suffix in enumerate(FACTIONS):
        cloth = flag(suffix,(152,80) if i==0 else (150,100))
        tile = np.pad(np.asarray(cloth),((12,12),(12,12),(0,0)),mode="edge")
        yield f"flag {i}", (1696+i%2*176,820+i//2*176), Image.fromarray(tile)


if __name__ == "__main__":
    import sys
    from hud import main
    main(["--marks", *sys.argv[1:]])
