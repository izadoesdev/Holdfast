"""Enterable town buildings. Architecture.json also supplies the simulation's window positions."""
import json
from types import SimpleNamespace

from district import BAZAAR, VILLAGE, Building, Damage, INTACT, ORIGIN, Shell, box, salt_deck
from interior import GROUND, STAIRS, UPPER, cutaway, landing_rail, solid, stairs
from mesh import RESOURCES
import apartments
import exchange
import highstreet
import industry
import landmarks
import parish
import rime

DESIGNS = {"highstreet": highstreet, "industry": industry, "parish": parish, "exchange": exchange,
           "bazaar": landmarks, "apartments": apartments}

# Regional wall finish, optional deck cut and stair head, and gutter drop/reach in metres.
FINISHES = {
    "Drapers": dict(salt_wall="plaster"),
    "Tenement": dict(salt_wall="plaster"),
    "GoodsHall": dict(salt_wall="cream", eaves=(.075,.23)),
    "Printworks": dict(salt_wall="cream"),
    "LoomWorks": dict(salt_wall="plaster", cut=(0,-(6.25+.12)/3)),
    "Schoolhouse": dict(salt_wall="cream", cut=(.22,0), eaves=(.125,.4)),
    "Creamery": dict(salt_wall="plaster", cut=(0,-.23)),
    "PostOffice": dict(salt_wall="cream"),
    "Lodge": dict(salt_wall="plaster", cut=(.46,.42), head=(.48,.73,2.54,2.47,5.17), eaves=(.55,.66)),
    "Bakery": dict(salt_wall="cream", cut=(.52,0)),
    "Smithy": dict(salt_wall="plaster", cut=(.73,.74)),
    "Inn": dict(salt_wall="cream", cut=(0,-.221), head=(-2.84,.41,-.68,2.45,7.94), eaves=(.105,.45)),
    "Chapel": dict(eaves=(.28,.38)),
    "TownHall": dict(eaves=(.08,.32)),
}


def tear(p):
    """A long front loses as large a share of its length as a short one, 3.6 m from the door to the corner."""
    return max(1,p.x/3.6) if hasattr(p,"frontBays") else 1


def terrace(m, p, damaged):
    """Walkable deck around the second stair. Its front-right pier can be lost."""
    x, z = p.x, p.z
    y = p.deck
    breach = damaged and p.name=="CustomsHouse"
    l, r, a, b = STAIRS
    for x0, z0, x1, z1 in ((-x,-z,l,z), (r,-z,x,z), (l,-z,r,a), (l,b,r,z)):
        # Keep a continuous supporting bed around the stairwell. Only the
        # wearing surface is divided, with the flagstones flush at deck level.
        torn = breach and x0==r
        if not torn:
            box(m, (x0,p.top,z0), (x1,y,z1), "crete",open_top=True)
        cols,rows = max(1,round((x1-x0)/1.18)),max(1,round((z1-z0)/.928))
        def surface(left,near,right,far,tile,uv=None):
            n=len(m.verts)
            m.verts.extend([(left,y,near),(left,y,far),(right,y,far),(right,y,near)])
            m.face((n,n+1,n+2,n+3),tile,uv)
        for j in range(rows):
            near,far = (z0+(z1-z0)*k/rows for k in (j,j+1))
            # Break back to the next run of flags. Leave snapped joists embedded in the slab.
            count = cols-((4,4,4,3,2)[j] if torn and j<5 else 0)
            edge = x0+(x1-x0)*count/cols
            if torn:
                box(m,(x0,p.top,near),(edge,y,far),"crete",open_top=True)
                if count<cols:
                    for t in (.21,.78):
                        u = near+(far-near)*t
                        reach = .36+.91*((j*.73+t)%1)
                        box(m,(edge-.08,y-.24,u-.076),(edge+reach,y-.045,u+.076),"log")
            # Tarred joints around every fourth flag, wide enough to stay a line from the usual height.
            if j and not j%2:
                surface(x0,near,edge,near+.07,"roof")
                near+=.07
            for i in range(count):
                left,right = (x0+(x1-x0)*k/cols for k in (i,i+1))
                if i and not i%2:
                    surface(left,near,left+.07,far,"roof")
                    left+=.07
                u,v = .17*((i+2*j)%4),.13*((2*i+j)%5)
                surface(left,near,right,far,"crete",[(u,v),(u,v+.45),(u+.44,v+.45),(u+.44,v)])
    # Low parapets with independent capstones and scuppers.
    for side in (-1, 1):
        loss = (2.73 if p.name in ("MachineShop","PostOffice") else 1.46) if side == -1 and damaged else 0
        front = (x-r)*4/round((x-r)/1.18) if breach and side<0 else loss*tear(p)
        right = z-.19 if breach and side<0 else loss
        for h, height, width, tile in ((.36,.72,.19,p.wall), (.775,.11,.255,"crete")):
            m.block((-front/2,y+h,side*(z-.093)),(2*x-front,height,width),tile)
            m.block((-side*(x-.093),y+h,right/2),(width,height,2*z-.38-right),tile)
        for i in range(3):
            if breach and side>0 and i<2: continue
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
    m=Building("Salt"+p.name if p.salt else p.name,BAZAAR if p.salt or design is landmarks else VILLAGE)
    p.floor,p.door = (.12,1.1) if p.sliding else (GROUND,.6)
    p.split = 3.095
    p.deck = 2*UPPER-p.floor
    x,z=p.x,p.z
    cottage=p.name=="Lodge" and not p.salt
    if cottage:
        p.wall="brick"
    top = p.split if p.upper else p.top
    shell=Shell(2*x,2*z,p.floor,top,p.wall,((-x,-.4,-z),(x,top,z)),base=-.45,
                construction=p.construction,height=p.height)
    if p.name=="CourtTower":
        for wall in shell.walls.values():
            wall.repeat=True
    elif p.name=="Tenement" and not p.salt:
        shell.walls["right"].finish="plaster"
        shell.beam="crete"
    shell.runoff=not p.salt and p.name in ("Tenement","Bakery")
    shell.open_sashes=p.salt and p.name!="Drapers"
    if p.upper:
        shell.storey=(top,UPPER,p.top)
        shell.upper_trim=lambda part,state: design.upper(part,p,state is not INTACT)
    shell.door("front",0,2*p.door,2.7 if p.sliding else 1.96)
    if not p.terrace and not p.salt and design not in (landmarks, apartments):  # flat roofs drain through the parapets
        if p.eaves:
            drop, reach = p.eaves
            shell.eaves = [(side, p.top-drop, reach, z) for side in ("left","right")]
        else:
            shell.eaves = [(side, p.top-.055, .24, x+.065) for side in ("front","back")]
    metal = p.sliding or (design is exchange and p.name!="PostOffice")
    frame = "steel" if metal else "cream" if cottage else "wood"
    bars = [("h",.66,frame),("v",.5,frame)]
    if p.name=="Chapel":
        bars.extend([("v",.25,"trim"),("v",.75,"trim"),("h",.33,"trim")])
    p.front_bays = getattr(p,"frontBays",[data["front"]*x])
    p.back_bays = getattr(p,"backBays",p.front_bays)
    p.front = p.front_bays[0]
    p.bays = data["longSides" if p.lot=="Hangar" else "shortSides"]
    for level in range(1+p.upper):
        base=shell.floor_of(level)
        low,head=base+.86,base+(2.8 if p.name=="Chapel" else 2.04)
        width = p.display if not level and p.display else 1.04
        for side in (-1,1):
            for at in p.front_bays:
                shell.window("front",side*at,width,low,head,frame,bars)
            for at in p.back_bays:
                shell.window("back",side*at,1.04,low,head,frame,bars)
            for bay in p.bays:
                for direction in (-1,1):
                    shell.window("left" if side<0 else "right",direction*bay*z,1.04,low,head,frame,bars)

    def trim(part, state):
        if not p.sliding:
            box(part,(-p.door-.19,-.12,-z-.48),(p.door+.19,.23,-z-.08),"crete")
        if state is not INTACT:
            part.bearings = m.shell["damaged"]
        design.trim(part,p,state is not INTACT)
        # The cutaway duplicates the intact colonnade.
        if part is m or state is not INTACT:
            m.shell["intact" if state is INTACT else "damaged"].extend(getattr(part,"partitions",()))

    def roof(part, damaged):
        if p.salt and p.cut:
            flue=(p.flue["x"],p.flue["y"],p.height) if hasattr(p,"flue") else None
            y=salt_deck(part,x,z,p.top,p.cut,damaged,flue,p.head)
            if p.name=="LoomWorks":
                industry.loom_lights(part,y,damaged)
            elif not damaged:
                design.rooftop(part,p,y)
            return
        if p.terrace:
            terrace(part,p,damaged)
        if not damaged and (design is apartments or p.name=="Printworks"):
            design.roof(part,p,False,m.joint("Roof_Detail",ORIGIN))
        else:
            design.roof(part,p,damaged)
        m.shell["damaged" if damaged else "intact"].extend(getattr(part,"partitions",()))

    along = tear(p)
    long = along>1
    # How far from the lost corner the front and the side have no wall head to carry a beam.
    stepped = p.name in ("MachineShop","TownHall","Drapers","PostOffice")
    p.headless = (3.28*along,3.33) if stepped else (1.53*along,1.62)
    damage=Damage(
        blasts=[("front",-p.front,.86+.17*(along-1),.92*along,.68*along),("right",.16,1.18,1.05,.86),
                ("back",-.15,1.53,.79,.81)]+([("left",-.08,4.33,2.6,1.9) if long else ("left",-.08,4.48,1.3,.86)] if p.upper else [])
            # A back wall twice as long takes a second hole, and with it goes the pier between two windows.
            +([("back",sum(p.back_bays[:2])/2,4.33 if p.upper else 1.6,3.4,2.1)] if long else []),
        broken={"front":[(x-1.53*along,x-.92*along,2.12),(x-.92*along,x,.96)],
                "right":[(-z,-z+1.2,1.04),(-z+1.2,-z+1.62,2.21)]},
        blown={("front",p.front)},debris=("crete",p.wall,"brick","plank"))
    if p.name=="CustomsHouse":
        # The front warehouse bay has lost its roof. Peel off courses down to the floor beam.
        damage.broken["front"] += [(x-4.67,x-4.23,5.29),(x-4.23,x-3.89,4.69),
                                    (x-3.89,x-3.51,4.84),(x-3.51,x-2.33,3.72),
                                    (x-2.33,x-1.53,3.36)]
        damage.broken["right"] += [(-z+1.62,-z+3.08,3.52),(-z+3.08,-z+3.45,3.91),
                                    (-z+3.45,-z+4.21,4.43),(-z+4.21,-z+5.22,5.06)]
    if p.name=="SignalBox":
        damage.broken["front"] += [(x-2.19,x-1.53,1.24),(x-2.42,x-2.19,2.53)]
        damage.broken["right"] += [(-z+1.62,-z+1.97,1.41),(-z+1.97,-z+2.26,2.63)]
    if stepped:
        # The corner has gone from under the eaves. Courses step up to the wall head on both sides of it.
        # Along a long front the upper storey is down to its floor.
        damage.broken["front"] += [(x-2.19*along,x-1.53*along,2.86),(x-2.71*along,x-2.19*along,3.93-.7*long),
                                    (x-3.28*along,x-2.71*along,4.87-.7*long)]
        damage.broken["right"] += [(-z+1.62,-z+2.14,3.04),(-z+2.14,-z+2.76,3.71-.5*long),(-z+2.76,-z+3.33,4.98-1.3*long)]
        if long: damage.broken["right"] += [(-z+3.33,-z+4.02,3.68),(-z+4.02,-z+4.55,4.61)]
        # How far from the lost corner the front and the side are gone at a height, for all that lies along them.
        p.gap = lambda h: (max(x-a for a,_,top in damage.broken["front"] if top<h),
                           max(b+z for _,b,top in damage.broken["right"] if top<h))
    # The sandbag courses on the two market halls must give identical cover.
    seed_name="GrandBazaar" if p.name=="Caravanserai" else p.name
    shell.assemble(m,trim,lambda part: roof(part,False),lambda part: roof(part,True),damage,
                   [("left",0), ("right",0), ("back",0)],seed=sum(map(ord,seed_name)))
    if p.name in ("SaltArcade","MerchantHouse","Slab"):
        original=next(part for part in m.parts if part.name.endswith("_Roof"))
        for style in range(2 if design is apartments else 3):
            prefix=f"Style{style}_" if style else ""
            if p.name=="SaltArcade":
                landmarks.arcade_front(m.joint(prefix+"Facade",ORIGIN),p,style)
            if not style:
                continue
            variant=m.joint(prefix+"Roof",ORIGIN)
            if p.terrace:
                terrace(variant,p,False)
            if design is apartments:
                apartments.roof(variant,p,False,m.joint(prefix+"Roof_Detail",ORIGIN),gallery=True)
            else:
                landmarks.roof(variant,p,False,style)
            assert getattr(variant,"partitions",())==getattr(original,"partitions",())
            assert abs(max(v[1] for v in variant.verts)-p.height)<.04
    shell.door_frame(m.detail, jamb=.05)
    design.detail(m.detail,p)
    if shell.open_sashes:
        # A fresh lime repair stops below the first sill, even on the low loading docks.
        shell.walls["left"].patch(m.detail,-p.z*.43,p.floor+.385,2.06,.703,"cream")
        shell.walls["right"].patch(m.detail,.33,1.19,1.42,1.67)
    elif p.name=="Bakery":
        shell.walls["right"].patch(m.detail,-.17,1.36,1.24,.92,"plaster")
        shell.walls["back"].patch(m.detail,.58,.88,1.48,.61,"plaster")
        shell.walls["left"].patch(m.detail,.38,1.72,.87,1.16,"plaster")
    if design is apartments:
        apartments.court(m.detail,m.joint("Yard_Detail",ORIGIN),p)
    if p.name in ("MachineShop","WorksOffice","SignalBox","GoodsHall","LoomWorks"):
        industry.loading(m.detail,m.joint("Yard_Detail",ORIGIN),p)
    if p.name=="Printworks":
        exchange.press_yard(m.detail,m.joint("Yard_Detail",ORIGIN),p)
    if p.name=="Tenement":
        highstreet.washhouse(m.detail,m.joint("Yard_Detail",ORIGIN),p)
    if p.upper and design is highstreet:
        highstreet.balconies(m.upper_detail,p)
    if p.upper and design is landmarks:
        landmarks.fittings(m.upper_detail,p,p.split,p.top,True)
    if design is not apartments and p.name not in ("Chapel","DryingHall"):
        pier = highstreet.pier if p.name in ("Tenement","TownHall") else exchange.pier if design is exchange else None
        cutaway(m,p,shell,design.furnish,pier)
    else:
        interior(m.joint("Rooms0",ORIGIN),p,design,0)
        if p.upper:
            interior(m.joint("Upper_Rooms0",ORIGIN),p,design,1)
    return m


def models():
    data=json.loads((RESOURCES/"Architecture.json").read_text())
    market=[]
    for item in data["buildings"]:
        p=SimpleNamespace(sliding=False,upper=False,terrace=False,display=0,salt=False,
                          salt_wall=None,eaves=None,cut=None,head=None)
        vars(p).update(item, **FINISHES.get(item["name"],{}))
        # A regional finish changes the infill and roof covering, never the bearing plan.
        if p.sliding and p.lot=="Hangar":
            p.construction="hall"
        elif p.family=="apartments":
            p.construction="tower"
        elif p.family=="bazaar":
            p.construction="earth"
        else:
            p.construction={"log":"timber","timber":"timber","crete":"concrete"}.get(p.wall,"masonry")
        original=street_building(p,data)
        if p.name in ("Lodge","SignalBox"):
            yield rime.winter(original)
        if p.name in ("GrandBazaar","Caravanserai"):
            market.append({k:v for k,v in original.masonry().items() if k not in ("fallen","screen0","screen1")})
            if len(market)==2:
                assert market[0]==market[1], "Different walls or firing stations across Salt Market"
        if p.salt_wall:
            p.salt=True
            p.wall=p.salt_wall
            yield from street_building(p,data).sharing_plan(original)
        else:
            yield original
