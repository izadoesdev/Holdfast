"""Faction flags. Run directly to update them on the HUD, or via hud.py for a full sheet."""
from math import atan2, cos, pi, sin

import numpy as np
from PIL import Image, ImageDraw

TOP = 576
FACTIONS = ("", "_Rival", "_Free", "_China")  # Faction order.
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


def cells():
    # Repeated edge pixels beside the map keep the cloth opaque down to the small HUD icons.
    for i,suffix in enumerate(FACTIONS):
        cloth = flag(suffix,(152,80) if i==0 else (150,100))
        tile = np.pad(np.asarray(cloth),((12,12),(12,12),(0,0)),mode="edge")
        yield f"flag {i}", (1696+i%2*176,820+i//2*176), Image.fromarray(tile)


if __name__ == "__main__":
    import sys
    from hud import main
    main(["--marks", *sys.argv[1:]])
