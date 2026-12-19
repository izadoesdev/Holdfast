"""Enterable town buildings. Architecture.json also supplies the simulation's window positions."""
import json
from types import SimpleNamespace

from district import Building, Damage, INTACT, ORIGIN, Shell, box
from interior import GROUND, STAIRS, UPPER, landing_rail, solid, stairs
from mesh import RESOURCES
import apartments
import exchange
import highstreet
import industry
import landmarks
import parish

DESIGNS = {"highstreet": highstreet, "industry": industry, "parish": parish, "exchange": exchange,
           "bazaar": landmarks, "apartments": apartments}

# Gables, barrel vaults and the two pedimented hips drain to the sides.
# Gutter centres measured down and out from the wall head, in metres.
SIDE_EAVES = {"Lodge": (.55,.66), "Chapel": (.28,.38), "Inn": (.105,.45),
              "GoodsHall": (.075,.23), "Schoolhouse": (.125,.4), "TownHall": (.08,.32)}


def terrace(m, p, damaged):
    """Walkable deck around the second stair. Its front-right pier can be lost."""
    x, z = p.x, p.z
    y = p.deck
    l, r, a, b = STAIRS
    for x0, z0, x1, z1 in ((-x,-z,l,z), (r,-z,x,z), (l,-z,r,a), (l,b,r,z)):
        # Keep a continuous supporting bed around the stairwell. Only the
        # wearing surface is divided, with the flagstones flush at deck level.
        box(m, (x0,p.top,z0), (x1,y,z1), "crete",open_top=True)
        cols,rows = max(1,round((x1-x0)/1.18)),max(1,round((z1-z0)/.928))
        def surface(left,near,right,far,tile,uv=None):
            n=len(m.verts)
            m.verts.extend([(left,y,near),(left,y,far),(right,y,far),(right,y,near)])
            m.face((n,n+1,n+2,n+3),tile,uv)
        for j in range(rows):
            near,far = (z0+(z1-z0)*k/rows for k in (j,j+1))
            if j:
                surface(x0,near,x1,near+.018,"trim")
                near+=.018
            for i in range(cols):
                left,right = (x0+(x1-x0)*k/cols for k in (i,i+1))
                if i:
                    surface(left,near,left+.018,far,"trim")
                    left+=.018
                u,v = .17*((i+2*j)%4),.13*((2*i+j)%5)
                surface(left,near,right,far,"crete",[(u,v),(u,v+.45),(u+.44,v+.45),(u+.44,v)])
    # Low parapets with independent capstones and scuppers.
    for side in (-1, 1):
        loss = 1.46 if side == -1 and damaged else 0
        for h, height, width, tile in ((.36,.72,.19,p.wall), (.775,.11,.255,"crete")):
            m.block((-loss/2,y+h,side*(z-.093)),(2*x-loss,height,width),tile)
            m.block((-side*(x-.093),y+h,loss/2),(width,height,2*z-.38-loss),tile)
        for i in range(3):
            at=(i-1)*1.1
            m.block((side*(x-.09),y+.073,at),(.206,.127,.245),"night")
            m.block((side*(x-.295),y+.006,at),(.239,.018,.271),"trim")
            for j in range(-2,3):
                m.block((side*(x-.295),y+.018,at+j*.054),(.241,.02,.021),"steel")
        for t in (0, .48, 1):
            m.block((side*.38-.26,y+.45,a+.08+t*(b-a-.08)),(.047,.9,.047),"steel")
        for h in (.42,.91):
            m.block((side*.38-.26,y+h,(a+b)/2),(.052,.052,b-a),"trim")
    for h in (.42,.91):
        m.block((-.26,y+h,b),(.8,.052,.052),"trim")


def interior(m, p, design, level):
    if p.upper:
        base = UPPER if level else p.floor
        if level:
            landing_rail(m, through=p.terrace)
        else:
            stairs(m)
        # Central stair hall with through passages across each end.
        for side in (-1,1):
            length=2*(p.z-1.49)
            solid(m,(side*.733,base+1.21,0),(.078,2.42,length),"plaster")
            m.block((side*.733,base+.109,0),(.117,.218,length+.06),"wood")
            for end in (-1,1):
                m.block((side*.733,base+1.21,end*length/2),(.114,2.42,.085),"timber")
    design.furnish(m,p,level)


def street_building(p, data):
    design=DESIGNS[p.family]
    m=Building(p.name)
    p.floor,p.door = (.12,1.1) if p.sliding else (GROUND,.6)
    p.split = 3.095
    p.deck = 2*UPPER-p.floor
    x,z=p.x,p.z
    top = p.split if p.upper else p.top
    shell=Shell(2*x,2*z,p.floor,top,p.wall,((-x,-.4,-z),(x,top,z)),base=-.45)
    if p.upper:
        shell.storey=(top,UPPER,p.top)
        shell.upper_trim=lambda part,state: design.upper(part,p,state is not INTACT)
    shell.door("front",0,2*p.door,2.7 if p.sliding else 1.96)
    if not p.terrace and design not in (landmarks, apartments):  # flat roofs drain through the parapets
        if p.name in SIDE_EAVES:
            drop, reach = SIDE_EAVES[p.name]
            shell.eaves = [(side, p.top-drop, reach, z) for side in ("left","right")]
        else:
            shell.eaves = [(side, p.top-.055, .24, x+.065) for side in ("front","back")]
    metal = p.sliding or p.name=="Printworks"
    frame = "steel" if metal else "wood"
    bars = [("h",.66,frame),("v",.5,frame)]
    if p.name=="Chapel":
        bars.extend([("v",.25,"trim"),("v",.75,"trim"),("h",.33,"trim")])
    p.front = data["front"]*x
    p.bays = data["longSides" if p.lot=="Hangar" else "shortSides"]
    for level in range(1+p.upper):
        base=shell.floor_of(level)
        low,head=base+.86,base+(2.8 if p.name=="Chapel" else 2.04)
        width = p.display if not level and p.display else 1.04
        for side in (-1,1):
            shell.window("front",side*p.front,width,low,head,frame,bars)
            shell.window("back",side*p.front,1.04,low,head,frame,bars)
            for bay in p.bays:
                for direction in (-1,1):
                    shell.window("left" if side<0 else "right",direction*bay*z,1.04,low,head,frame,bars)

    def trim(part, state):
        if not p.sliding:
            box(part,(-p.door-.19,-.12,-z-.48),(p.door+.19,.23,-z-.08),"crete")
        design.trim(part,p,state is not INTACT)
        # The cutaway duplicates the intact colonnade.
        if part is m or state is not INTACT:
            m.shell["intact" if state is INTACT else "damaged"].extend(getattr(part,"partitions",()))

    def roof(part, damaged):
        if p.terrace:
            terrace(part,p,damaged)
        design.roof(part,p,damaged)
        m.shell["damaged" if damaged else "intact"].extend(getattr(part,"partitions",()))

    damage=Damage(
        blasts=[("front",-p.front,.86,.92,.68),("right",.16,1.18,1.05,.86),
                ("back",-.15,1.53,.79,.81)]+([("left",-.08,4.48,1.3,.86)] if p.upper else []),
        broken={"front":[(x-1.53,x-.92,2.12),(x-.92,x,.96)],
                "right":[(-z,-z+1.2,1.04),(-z+1.2,-z+1.62,2.21)]},
        blown={("front",p.front)},debris=("crete",p.wall,"brick","plank"))
    shell.assemble(m,trim,lambda part: roof(part,False),lambda part: roof(part,True),damage,
                   [("left",0), ("right",0), ("back",0)],seed=sum(map(ord,p.name)))
    shell.door_frame(m.detail, jamb=.05)
    design.detail(m.detail,p)
    if p.upper and design is highstreet:
        highstreet.balconies(m.upper_detail,p)
    interior(m.joint("Rooms0",ORIGIN),p,design,0)
    if p.upper:
        interior(m.joint("Upper_Rooms0",ORIGIN),p,design,1)
    return m


def models():
    data=json.loads((RESOURCES/"Architecture.json").read_text())
    for item in data["buildings"]:
        p=SimpleNamespace(**{"sliding":False,"upper":False,"terrace":False,"display":0,**item})
        yield street_building(p,data)
