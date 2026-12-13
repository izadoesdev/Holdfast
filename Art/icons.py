"""Monochrome 24-unit insignia drawn on an oversampled sheet for the field HUD."""
from pathlib import Path
from PIL import Image, ImageDraw

N = 288
sheet = Image.new("RGBA", (8*N, 4*N))
d = ImageDraw.Draw(sheet)
ink = "white"


def xy(points):
    return [((i%8)*N+x*12, (i//8)*N+y*12) for x,y in zip(points[::2], points[1::2])]


def line(*points, w=2):
    d.line(xy(points), ink, width=int(w*12), joint="curve")


def shape(*points):
    d.polygon(xy(points), ink)


def box(x,y,a,b):
    d.rectangle(xy((x,y,a,b)), ink)


def dot(x, y, r, ring=0):
    d.ellipse(xy((x-r,y-r,x+r,y+r)), None if ring else ink, outline=ink, width=int(ring*12))


for i in range(32):
    if i == 0:
        # Open prow on the carried token, with a second chevron below.
        line(2,9,12,3,22,9,12,15,2,9,w=2.6)
        line(3,15,12,21,21,15,w=2.6)
    elif i == 1:
        for x,y in ((4,8),(12,4),(20,8)):
            line(12,21,x,y,w=2.4)
            dot(x,y,2.8)
    elif i == 2:
        box(9,3,15,21)
        box(3,9,21,15)
    elif i == 3:
        dot(12,12,9,2.6)
        line(12,4,12,20, w=2.4)
        line(5,16,19,8, w=2.4)
        line(5,8,19,16, w=2.4)
    elif i == 4:
        line(3,6,12,2,21,6,20,15,12,22,4,15,3,6,w=2.6)
        shape(6,8,18,8,17,13,12,17,7,13)
    elif i == 5:
        line(2,12,6,7,18,7,22,12,18,17,6,17,2,12,w=2.3)
        dot(9,12,1.7)
        dot(15,12,1.7)
    elif i == 6:
        line(2,18,15,18,15,15,4,15,4,18,4,10,9,10,10,14,14,4,18,4,21,12)
        shape(17,11,23,11,22,16,16,16)
    elif i == 7:
        line(5,5,19,19, w=2.3)
        line(5,19,19,5, w=2.3)
        for x in (5,19):
            for y in (5,19):
                dot(x,y,3,1.7)
    elif i == 8:
        shape(12,1,14,4,14,9,23,12,23,15,14,13,13,18,17,20,17,22,12,21,
              7,22,7,20,11,18,10,13,1,15,1,12,10,9,10,4)
    elif i == 9:
        box(2,5,14,15)
        shape(16,9,19,9,22,13,22,16,16,16)
        dot(6,18,2.5)
        dot(18,18,2.5)
    elif i == 10:
        line(2,11,12,5,22,11,w=2.6)
        shape(4,12,12,8,20,12,20,21,15,21,15,14,9,14,9,21,4,21)
        line(12,5,12,1)
        shape(13,1,20,1,18,4,13,4)
    elif i == 11:
        line(3,7,12,2,21,7,21,17,12,22,3,17,3,7,12,12,21,7)
        line(12,12,12,22)
        line(8,5,16,9)
    elif i == 12:
        for x,y,r in [(7,10,3.1),(16,8,3.7)]:
            dot(x,y,r)
            shape(x-5,20,x-5,y+7,x-3,y+5,x+3,y+5,x+5,y+7,x+5,20)
    elif i == 13:
        shape(6,3,21,12,6,21)
    elif i == 14:
        box(5,4,10,20)
        box(14,4,19,20)
    elif i == 15:
        line(5,5,19,19, w=2.4)
        line(19,5,5,19, w=2.4)
    elif i in (16,17):
        shape(2,9,6,9,12,4,12,20,6,15,2,15)
        if i == 16:
            line(15,8,17,10,17,14,15,16)
            line(18,4,21,8,22,12,21,16,18,20)
        else:
            line(15,9,21,15)
            line(15,15,21,9)
    elif i == 18:
        dot(12,12,7,1.9)
        dot(12,12,2)
        line(12,1,12,7)
        line(12,17,12,23)
        line(1,12,7,12)
        line(17,12,23,12)
    elif i == 19:
        box(5,5,19,19)
    elif i == 20:
        box(4,2,6,22)
        shape(6,3,22,3,18,8,22,14,6,14)
    elif i == 21:
        line(12,2,12,22,w=3)
        line(2,12,22,12,w=3)
    elif i == 22:
        line(7,8,7,6,10,3,15,3,18,6,18,9,12,14,12,16,w=2.5)
        dot(12,20,1.65)
    elif i == 23:
        dot(12,12,9,2)
        line(12,6,12,12,16,15)
    elif i == 24:
        shape(12,2,22,21,12,16,2,21)
    elif i == 25:
        line(5,11,12,18,19,11)
        line(12,3,12,17)
        line(4,20,20,20)

folder = Path(__file__).resolve().parents[1] / "Assets" / "Resources" / "Field"
sheet.resize((1024, 512), Image.Resampling.LANCZOS).save(folder / "Icons.png")
