"""Solid role pictograms for unit counters, labels and rosters.

They sit in the strip between the type and the icons, one 64 px cell each
from x = 64 (FieldHud.Icon, 80 and up). Each is a filled silhouette of the
thing itself, drawn to stay readable at 14 px: no part is thinner than 5 units
of the 64. hud.py paints them into every sheet; run this file to repaint only
the strip of an existing Print.png.
"""
from pathlib import Path

from PIL import Image, ImageDraw

FIRST, TOP, CELL, OVER = 80, 576, 64, 4


class Pen:
    def __init__(self):
        self.image = Image.new("L",(CELL*OVER,CELL*OVER),0)
        self.draw = ImageDraw.Draw(self.image)

    def poly(self, *points, fill=255):
        self.draw.polygon([(x*OVER,y*OVER) for x,y in points],fill=fill)

    def box(self, x0, y0, x1, y1, r=0, fill=255):
        self.draw.rounded_rectangle((x0*OVER,y0*OVER,x1*OVER,y1*OVER),r*OVER,fill=fill)

    def disc(self, x, y, r, fill=255):
        self.draw.ellipse(((x-r)*OVER,(y-r)*OVER,(x+r)*OVER,(y+r)*OVER),fill=fill)

    def line(self, x0, y0, x1, y1, width, fill=255, cap=True):
        self.draw.line((x0*OVER,y0*OVER,x1*OVER,y1*OVER),fill,round(width*OVER))
        if cap:
            self.disc(x0,y0,width/2,fill)
            self.disc(x1,y1,width/2,fill)

    def wheels(self, y, r, *xs):
        for x in xs:
            self.disc(x,y,r+2,0)
            self.disc(x,y,r)


def rifles(p):      # a helmeted soldier, head and shoulders
    p.disc(32,27,12)
    p.draw.pieslice((15*OVER,6*OVER,49*OVER,40*OVER),180,360,fill=255)
    p.box(11,21,53,28,3)
    p.poly((7,58),(9,49),(20,42),(44,42),(55,49),(57,58))


def engineers(p):   # a hammer
    p.line(13,53,38,28,8)
    p.poly((34.6,7.8),(58.3,31.4),(47.4,42.3),(23.8,18.7))


def gunners(p):     # a heavy gun on its bipod
    p.box(12,22,42,34,3)
    p.poly((6,22),(14,22),(18,34),(12,44),(6,44))
    p.box(40,25,59,31,2)
    p.box(22,34,33,46,2)
    p.line(46,32,39,53,5)
    p.line(46,32,55,53,5)


def carrier(p):     # a wheeled armoured carrier
    p.poly((5,42),(9,27),(22,18),(45,18),(59,31),(59,42))
    p.wheels(46,7,15,32,49)


def ambulance(p):   # a van with a cross
    p.box(5,18,45,45,3)
    p.poly((45,27),(52,27),(59,36),(59,45),(45,45))
    p.wheels(47,7,17,46)
    p.box(22,22,28,40,fill=0)
    p.box(16,28,34,34,fill=0)


def workshop(p):    # a wrench
    p.line(15,51,40,26,10)
    p.disc(44,20,14)
    p.poly((42,15),(49,22),(63,8),(56,1),fill=0)


def antiarmor(p):   # a rocket
    p.line(22,42,40,24,12,cap=False)
    p.poly((34.3,18.3),(45.7,29.7),(56,8))
    p.poly((26,30),(8,34),(18,46))
    p.poly((34,38),(30,56),(18,46))
    p.poly((14,44),(20,50),(9,55))


def tank(p):        # tracks, a broad turret and a long gun
    p.box(4,40,56,55,7)
    p.box(9,31,51,42,2)
    p.poly((16,32),(21,18),(40,18),(45,32))
    p.box(40,20,61,27,2)


def ifv(p):         # tracks under a tall hull with a small turret
    p.box(4,45,60,56,5.5)
    p.poly((5,41),(8,25),(46,25),(60,36),(60,41))
    p.box(15,14,32,26,2)
    p.box(31,17,52,22,1)


def afv(p):         # four wheels and a small turret
    p.poly((5,41),(11,27),(47,27),(59,35),(59,41))
    p.box(24,16,40,28,2)
    p.box(39,19,56,24,1)
    p.wheels(46,6,12,26,40,54)


def sniper(p):      # a scope reticle
    p.disc(32,32,21)
    p.disc(32,32,14,0)
    p.box(29,5,35,21)
    p.box(29,43,35,59)
    p.box(5,29,21,35)
    p.box(43,29,59,35)
    p.disc(32,32,4.5)


def specialists(p): # a spade
    p.box(21,5,43,13,3)
    p.box(28.5,9,35.5,38)
    p.poly((19,33),(45,33),(45,46),(32,59),(19,46))


def mortar(p):      # a tube on its baseplate and bipod
    p.line(21,47,41,10,10)
    p.box(8,49,34,56,2)
    p.line(36,22,40,54,5)
    p.line(36,22,56,54,5)


def drone(p):       # a quadcopter from above
    p.line(15,15,49,49,6)
    p.line(15,49,49,15,6)
    for x in (15,49):
        for y in (15,49):
            p.disc(x,y,10)
            p.disc(x,y,4,0)
    p.box(23,23,41,41,5)


# In FieldHud.Icon order from 80; CommandPanels.Insignia picks by role.
MARKS = [rifles,engineers,gunners,carrier,ambulance,workshop,antiarmor,
         tank,ifv,afv,sniper,specialists,mortar,drone]


def paint(sheet):
    assert (len(MARKS)+1)*CELL <= sheet.width
    for n,mark in enumerate(MARKS):
        pen = Pen()
        mark(pen)
        alpha = pen.image.resize((CELL,CELL),Image.Resampling.LANCZOS)
        cell = Image.new("RGBA",(CELL,CELL),(255,255,255,0))
        cell.putalpha(alpha)
        sheet.paste(cell,((n+1)*CELL,TOP))


if __name__ == "__main__":
    path = Path(__file__).resolve().parents[1]/"Assets"/"Resources"/"Field"/"Print.png"
    sheet = Image.open(path).convert("RGBA")
    paint(sheet)
    sheet.save(path)
