"""What stands in a surveyed city's streets and yards: poles, palms, cars, stalls, generators and rubbish.

props(survey, roads) places the game's ordinary props by the real streets, houses, yard walls and gates.
Everything solid leaves a tank the carriageway, a car the gate and a soldier the door.
"""
from collections import Counter
from math import atan2, cos, degrees, pi, radians, sin

import numpy as np
import shapely as sh
from shapely.geometry import LineString, Point, Polygon
from shapely.ops import substring

from ground import dice

# Half extents in model x and z, in metres. Cars are long on z, market counters on x.
HALF=dict(PowerPole=(.2,.2),PowerPoleTransformer=(.2,.2),Generator=(1.44,.96),RoadBlock=(1.5,.305),RoadBlockTall=(.76,.815),
          Rubble0=(.67,.41),Rubble1=(1.21,.54),Saloon=(1.10,2.17),PanelVan=(1.18,2.35),RugStall=(1.98,1.73),SpiceStall=(1.98,1.73),
          ProduceStall=(1.6,1.1),ClothStall=(1.6,1.1),Handcart=(.95,.55),FruitUmbrella=(1.2,1.2),Citrus=(.68,.60),VineFrame=(1.26,.64),BottledGas=(.36,.24))
POLE_GAP=30,38        # metres between poles of a low-voltage street line
LANE=3.9              # the widest hull in the roster and .1 m either side of it
GATE=2.1              # clear each way from the middle of a gate
PALMS=(10000/287)**.5 # 287 date palms to the hectare, the mean of Iraq's groves: Laville 1966, Fruits
TAKEN=.85             # of the kerb before a full row of shops (docs/FORMULAS.md, Market streets)
REACH=30              # metres along the street in which a shop draws custom
GOODS=dict(ProduceStall=8,ClothStall=4,RugStall=2,SpiceStall=2,Handcart=2,FruitUmbrella=2)
PLOT=8*PALMS          # a grove is planted plot by plot along its canal or lane


def side_of(line,at,reach=.5):
    """The point `at` metres along a street, and the way it runs there."""
    a,b=(line.interpolate(max(0,min(line.length,at+d))) for d in (-reach,reach))
    u=np.array([b.x-a.x,b.y-a.y])
    p=line.interpolate(at)
    return np.array([p.x,p.y]),u/np.hypot(*u)


def turn(u):
    """The game's yaw that lays a model's length along u."""
    return degrees(atan2(-u[1],u[0]))


class Plan:
    """The free ground of the survey, and what has been put on it."""
    def __init__(self,survey,roads):
        self.w,self.h=survey["width"],survey["height"]
        self.houses=[Polygon(np.reshape(h["ring"],(-1,2))) for h in survey["houses"]]
        self.kinds=[h["kind"] for h in survey["houses"]]
        self.built=sh.STRtree(self.houses)
        self.streets=[(w,LineString(line)) for w,line,_ in roads if len(line)>1 and LineString(line).length>0]
        self.lines=sh.STRtree([line for _,line in self.streets])
        self.widths=np.array([w for w,_ in self.streets])
        self.fences,keep=[],[]
        for yard in survey["yards"]:
            path=LineString(np.reshape(yard["path"],(-1,2)))
            self.fences.append(path)
            if yard["gate"]<0: continue
            p,u=side_of(path,yard["gate"])
            n=np.array([-u[1],u[0]])
            keep.append(Polygon([p+a*GATE*u+b*3*n for a,b in ((-1,-1),(1,-1),(1,1),(-1,1))]))
        self.walls=sh.STRtree(self.fences)
        self.doors=[]
        for house,row in zip(self.houses,survey["houses"]):
            ring=np.reshape(row["ring"],(-1,2))
            a,b=ring[row["door"]],ring[(row["door"]+1)%len(ring)]
            u=(b-a)/max(1e-6,np.hypot(*(b-a)))
            out=np.array([u[1],-u[0]])
            middle=(a+b)/2
            if house.contains(Point(middle+.3*out)): out=-out
            self.doors.append((middle,u,out,np.hypot(*(b-a))))
            keep.append(LineString([middle,middle+2.4*out]).buffer(.9,cap_style="flat"))
        for key,reach in (("homes",26),("towns",9),("relays",9)):
            keep+=[Point(p["x"],p["y"]).buffer(reach) for p in survey[key]]
        for part in survey["river"]["water"]:
            keep.append(Polygon([(p["x"],p["y"]) for p in part["bank"]]).buffer(3))
        for deck in survey["river"]["decks"]:
            course=LineString([(p["x"],p["y"]) for p in deck["course"]])
            keep.append(course.buffer(deck["width"]/2+1))
        self.keep=sh.STRtree(keep)
        self.cells={}
        self.props=[]

    def lane(self,shape):
        """How far a shape stands clear of every carriageway; negative inside one."""
        near=self.lines.query(shape,predicate="dwithin",distance=self.widths.max()/2+1)
        return min((shape.distance(self.streets[i][1])-self.widths[i]/2 for i in near),default=1.)

    def free(self,shape,gap=.15,wall=.3,road=0,avoid=None):
        if avoid is not None and avoid.query(shape,predicate="intersects").size: return False
        x,y,right,top=shape.bounds
        if min(x,y)<4 or right>self.w-4 or top>self.h-4 or self.keep.query(shape,predicate="intersects").size: return False
        if self.built.query(shape,predicate="dwithin",distance=gap).size: return False
        if self.walls.query(shape,predicate="dwithin",distance=wall).size: return False
        if road is not None and self.lane(shape)<road: return False
        return not any(shape.distance(other)<.25 for cell in self.around(shape) for other in self.cells.get(cell,()))

    @staticmethod
    def around(shape):
        x,y,right,top=(int(v//8) for v in shape.buffer(.5).bounds)
        return [(i,j) for i in range(x,right+1) for j in range(y,top+1)]

    def put(self,model,p,yaw,variety=None,size=1.,radius=0.,half=None,**limits):
        """Stand one prop if its own footprint is free there."""
        # Check the exact pose the game will load, including centimetre and angle rounding.
        row=dict(model=model,x=round(float(p[0]),2),z=round(float(p[1]),2),yaw=round(yaw%360,1),size=round(size,2),radius=radius)
        p,yaw=np.array([row["x"],row["z"]]),row["yaw"]
        a,b=(row["size"]*v for v in half or HALF[variety])
        c,s=cos(radians(yaw)),sin(radians(yaw))
        along,across=np.array([c,-s]),np.array([-s,-c])
        shape=Polygon([p+i*a*along+j*b*across for i,j in ((-1,-1),(1,-1),(1,1),(-1,1))])
        if not self.free(shape,**limits): return False
        for cell in self.around(shape): self.cells.setdefault(cell,[]).append(shape)
        if variety: row["variety"]=variety
        self.props.append(row)
        return True

    def solid(self,name,p,yaw,**limits):
        return self.put("Landmark",p,yaw,name,radius=round(float(np.hypot(*HALF[name])),2),**limits)

    def litter(self,kind,p,yaw,rng,**limits):
        size=rng.uniform(.74,1)
        return self.put("Tuft",p,yaw,"Yard"+kind,size,-1,(.55,.45),**limits)


def lines_of(plan,least,most=99):
    """Whole streets, joined where the survey cuts them, in an order that does not follow the file."""
    for width in sorted(set(plan.widths)):
        if not least<=width<most: continue
        joined=sh.line_merge(sh.union_all([line for w,line in plan.streets if w==width]))
        for line in sorted(sh.get_parts(joined),key=lambda l:l.coords[0]):
            if line.length>=18: yield width,line,dice("street",*(round(v) for v in line.coords[0]+line.coords[-1]))


def poles(plan):
    """A line of poles down one side of each street, between the kerb and the yard walls. The view hangs the wires between neighbours."""
    for width,line,rng in lines_of(plan,4):
        side=rng.choice((-1,1))
        at=rng.uniform(5,13)
        count=0
        while at<line.length-3:
            # A blocked spot moves the pole along its own line before the line gives it up.
            for shift in (0,1.5,-1.5,3,-3,5):
                if not 1<at+shift<line.length-1: continue
                p,u=side_of(line,at+shift)
                p=p+side*(width/2+.22)*np.array([-u[1],u[0]])
                name="PowerPoleTransformer" if count%7==3 else "PowerPole"
                yaw=turn((-u[1],u[0]))  # the cross-arm lies across the street
                if plan.solid(name,p,yaw,wall=.05,gap=.05): count+=1; break
            at+=rng.uniform(*POLE_GAP)


def trade(plan):
    """How much of each kerb of the shopping streets, metre by metre, has shops before it: 1 where they stand wall to wall."""
    rows=[(width,line,rng,{s:np.zeros(int(line.length)+1) for s in (-1,1)}) for width,line,rng in lines_of(plan,10)]
    tree=sh.STRtree([row[1] for row in rows])
    for kind,(p,v,_,length) in zip(plan.kinds,plan.doors):
        if kind!="shop": continue
        width,line,_,kerbs=rows[tree.nearest(Point(p))]
        if line.distance(Point(p))>width/2+14: continue
        a,b=sorted(line.project(Point(p+s*length/2*v)) for s in (-1,1))
        q,u=side_of(line,line.project(Point(p)))
        kerbs[1 if (p-q)@(-u[1],u[0])>0 else -1][int(a):int(b)+1]=1
    window=np.ones(2*REACH+1)/(2*REACH+1)
    for width,line,rng,kerbs in rows:
        if any(k.any() for k in kerbs.values()):
            yield width,line,rng,{s:np.convolve(np.pad(k,REACH,mode="edge"),window,"valid") for s,k in kerbs.items()}


def market(plan):
    """Stalls and cars crowd the kerb as densely as shops line the street behind it. Like stands beside like."""
    avoid=lanes(plan)
    for width,line,rng,kerbs in trade(plan):
        for side,share in kerbs.items():
            at=rng.uniform(2,6)
            sells,goods=False,"ProduceStall"
            while at<line.length-3:
                if rng.random()>TAKEN*share[int(at)]:
                    at+=5
                    continue
                if rng.random()<.35: sells=rng.random()<.5
                if not sells:
                    at+=5.6 if park(plan,width,line,rng,at,(side,),avoid) else 2
                    continue
                if rng.random()<.45: goods,=rng.choices(list(GOODS),GOODS.values())
                p,u=side_of(line,at)
                n=side*np.array([-u[1],u[0]])
                half,deep=HALF[goods]
                # The keeper stands behind the goods and serves the street.
                if plan.solid(goods,p+n*(width/2+.45+deep+rng.uniform(0,.35)),turn(-side*u)+rng.uniform(-5,5),gap=.9,wall=.1,avoid=avoid):
                    for _ in range(rng.randrange(3)):
                        plan.litter(rng.choice(("Sacks","Pallet","Paper","Bin","Bottles")),p+n*(width/2+.7+rng.uniform(0,2*deep))+rng.choice((-1,1))*(half+.75)*u,rng.uniform(0,360),rng,wall=.1)
                    at+=2*half+rng.uniform(.4,1.6)
                else: at+=1.5
    # What does not fit at the kerb stands out at the shop's own front, beside its door.
    for kind,(p,u,out,length) in zip(plan.kinds,plan.doors):
        if kind!="shop": continue
        rng=dice("shop",*(round(v) for v in p))
        for side in rng.sample((-1,1),2):
            if rng.random()<.35: continue
            for off in (3.2,3.6,4.6,6,8):
                if off>length/2+1: break
                if plan.solid(rng.choices(list(GOODS),GOODS.values())[0],p+side*off*u+out*3.7,turn(u),gap=.15,wall=.1): break


def lanes(plan):
    """The part of every street that parked cars and stalls leave open, and its junctions."""
    # Node all widths together so a side lane breaks a main street at their junction.
    network=sh.line_merge(sh.union_all([line for _,line in plan.streets]))
    corners=set()
    for run in sh.get_parts(network):
        points=list(run.coords)
        corners.update((points[0],points[-1]))
        for a,b,c in zip(points,points[1:],points[2:]):
            u,v=np.subtract(b,a),np.subtract(c,b)
            if u@v<cos(radians(30))*np.hypot(*u)*np.hypot(*v): corners.add(b)
    # Two hulls pass each other on a wide street, and on a middling one beside its one row of cars.
    clear=[line.buffer(min(w/2,LANE if w>=14 else max(LANE/2,w/2-2.55))+.02) for w,line in plan.streets]
    return sh.STRtree(clear+[Point(p).buffer(9.05) for p in corners])


def park(plan,width,line,rng,at,sides,avoid):
    """One car beside the kerb, or on the street with its wheels along it."""
    name="Saloon" if rng.random()<.72 else "PanelVan"
    wheel,axle=(.896,1.266) if name=="Saloon" else (.978,1.448)
    half,length=HALF[name]
    if not length<at<line.length-length: return False
    p,u=side_of(line,at,length)
    for side in sides:
        n=side*np.array([-u[1],u[0]])
        yaw=turn(u)+90*side  # The bonnet points down local -z, the passenger side towards the kerb.
        if plan.solid(name,p+n*(width/2+half+.22),yaw,road=.02,avoid=avoid,gap=.35): return True
        if 10<=width<14 and side<0: continue
        q=p+n*(width/2-wheel-rng.uniform(.27,.53))
        if any(not .22<width/2-line.distance(Point(q+n*wheel+s*axle*u))<.58 for s in (-1,1)): continue
        if plan.solid(name,q,yaw,road=None,avoid=avoid,gap=.35): return True
    return False


def cars(plan):
    """Elsewhere cars stand along the walls where the street leaves a hull its lane past them."""
    avoid=lanes(plan)
    for width,line,rng in lines_of(plan,4,21):
        at=rng.uniform(6,30)
        while at<line.length-5:
            first=rng.choice((-1,1))
            for shift in (0,6,-6):
                if park(plan,width,line,rng,at+shift,(first,-first),avoid): break
            at+=rng.expovariate(1/(34 if width>=10 else 46))+6


def corners(plan):
    """One set feeds a neighbourhood: about 150 houses, on open ground beside a street."""
    centres=np.array([h.centroid.coords[0] for h in plan.houses])
    sets=[]
    for i in sorted(range(len(centres)),key=lambda i:dice("set",*centres[i].round()).random()):
        p=centres[i]
        if any(np.hypot(*(p-q))<95 for q in sets): continue
        near=plan.streets[plan.lines.nearest(Point(p))]
        s=near[1].project(Point(p))
        rng=dice("mains",*p.round())
        for shift in range(-24,25,3):
            if not 1<s+shift<near[1].length-1: continue
            q,u=side_of(near[1],s+shift)
            for side in (-1,1):
                at=q+side*(near[0]/2+1.3)*np.array([-u[1],u[0]])
                if plan.solid("Generator",at,turn(u)+(0 if side>0 else 180),road=.2): break
            else: continue
            sets.append(p)
            break


def blocks(plan):
    """Concrete barriers stand along the kerb before a public building on a wide street, open at its door."""
    for kind,(p,_,_,_) in zip(plan.kinds,plan.doors):
        near=plan.streets[plan.lines.nearest(Point(p))]
        if kind!="hall" or near[0]<10 or near[1].distance(Point(p))>near[0]/2+30: continue
        s=near[1].project(Point(p))
        rng=dice("barrier",*(round(v) for v in p))
        if rng.random()<.5: continue
        name="RoadBlockTall" if rng.random()<.4 else "RoadBlock"
        step=2*HALF[name][0]+.12
        q,way=side_of(near[1],s)
        side=1 if np.dot(p-q,(-way[1],way[0]))>0 else -1
        for k in range(-6,7):
            if abs(k*step)<3 or not 1<s+k*step<near[1].length-1: continue
            q,way=side_of(near[1],s+k*step)
            for off in (near[0]/2+HALF[name][1]+.1,near[0]/2-HALF[name][1]-.05):
                if plan.solid(name,q+side*off*np.array([-way[1],way[0]]),turn(way)+rng.gauss(0,1.2),gap=.4,road=-2*HALF[name][1]-.1): break


def growth(plan):
    """Date palms and citrus in the yards, dusty shrubs by the street walls."""
    for i,house in enumerate(plan.houses):
        x,y=house.centroid.coords[0]
        rng=dice("yard",round(x),round(y))
        ring=house.exterior
        for _ in range(rng.choice((0,1,1,2,2,3))):
            for _ in range(8):
                p,u=side_of(ring,rng.uniform(0,ring.length))
                out=np.array([u[1],-u[0]])
                if house.contains(Point(p+.3*out)): out=-out
                p=p+out*rng.uniform(1.9,5.5)
                # A crown needs its trunk clear of the wall; a palm holds its crown above the roofs.
                palm=rng.random()<.45
                model=f"Palm{rng.choices(range(4),(3,4,2,1))[0]}" if palm else f"Hawthorn{rng.randrange(4)}"
                size=rng.uniform(.88,1.1) if palm else rng.uniform(.4,.68)
                if plan.put(model,p,rng.uniform(0,360),size=size,half=(.3,.3),gap=1.5,wall=.6,road=.9): break
    for width,line,rng in lines_of(plan,4,10):
        at=rng.uniform(0,20)
        while at<line.length-1:
            p,u=side_of(line,at)
            p=p+rng.choice((-1,1))*(width/2-.1)*np.array([-u[1],u[0]])
            if rng.random()<.35: plan.put(f"Hawthorn{rng.randrange(4)}",p,rng.uniform(0,360),size=rng.uniform(.34,.5),half=(.3,.3),gap=.9,wall=.2,road=-.5)
            else: plan.put("Tuft",p,rng.uniform(0,360),rng.choice(("YardBush","YardThorns","YardBush")),rng.uniform(.74,1),-1,(.4,.4),wall=.1,road=-.6)
            at+=rng.uniform(14,40)


def groves(plan,survey):
    """Date groves on the open bank across the river from the town, in rows with a plot left bare here and there."""
    river=max((Polygon([(p["x"],p["y"]) for p in part["bank"]]) for part in survey["river"]["water"]),key=lambda g:g.area)
    middle=river.centroid.x
    homes=[Point(p["x"],p["y"]) for p in survey["homes"]+survey["towns"]+survey["relays"]]
    for i in range(int(middle//PLOT)+1):
        for j in range(int(plan.h//PLOT)+1):
            rng=dice("grove",i,j)
            corner=np.array([i,j])*PLOT
            centre=Point(corner+PLOT/2)
            reach=centre.distance(river)
            # Water is led to the near bank first.
            if centre.x>middle or reach<PLOT*.6 or rng.random()>1-reach/420: continue
            if any(centre.distance(p)<PLOT*.7+(40 if n<len(survey["homes"]) else 14) for n,p in enumerate(homes)): continue
            line=plan.streets[plan.lines.nearest(centre)][1]
            _,u=side_of(line,line.project(centre),6)
            v=np.array([-u[1],u[0]])
            for a in range(-4,4):
                for b in range(-4,4):
                    if rng.random()<.09: continue
                    p=np.array(centre.coords[0])+((a+.5)*u+(b+.5)*v)*PALMS+(rng.gauss(0,.35),rng.gauss(0,.35))
                    plan.put(f"Palm{rng.choices(range(4),(1,3,4,2))[0]}",p,rng.uniform(0,360),size=rng.uniform(.88,1.1),half=(.3,.3),gap=2,wall=.6,road=1.2)


def scrub(plan):
    """Dry tussocks and thorn on ground nobody keeps, thick in some hollows and absent in others."""
    for i in range(int(plan.w//7)):
        for j in range(int(plan.h//7)):
            rng=dice("scrub",i,j)
            if rng.random()>.9*dice("patch",i//5,j//5).random()**2: continue
            p=np.array([i+rng.random(),j+rng.random()])*7
            if plan.built.query(Point(p),predicate="dwithin",distance=5).size: continue
            thorn=rng.random()<.2
            plan.put("Tuft",p,rng.uniform(0,360),"YardThorns" if thorn else None,rng.uniform(.74,1) if thorn else rng.uniform(.55,.9),-1,(.4,.4),road=.5)


def rubbish(plan):
    """It is thrown and blown to the wall foot and the corner, in heaps with bare street between them."""
    for width,line,rng in lines_of(plan,4):
        at=rng.uniform(2,25)
        while at<line.length-2:
            p,u=side_of(line,at)
            side=rng.choice((-1,1))
            n=side*np.array([-u[1],u[0]])
            for off in (width/2+1.1,width/2+.6,width/2-.25):
                if plan.put("Landmark",p+off*n,turn(u)+rng.uniform(-25,25),f"Rubbish{rng.randrange(3)}",rng.uniform(.8,1.1),-1,
                            (.9,.6),wall=.1,road=-.95): break
            for _ in range(rng.randrange(4)):
                q=p+rng.gauss(0,2.2)*u+(width/2+rng.uniform(-.5,1.1))*n
                plan.litter(rng.choice(("Paper","Bottles","Drift","Tyres","Paper","Bin")),q,rng.uniform(0,360),rng,wall=.1,road=-1.1)
            at+=rng.expovariate(1/(20 if width<10 else 55))+7
    for i,house in enumerate(plan.houses):
        x,y=house.centroid.coords[0]
        rng=dice("goods",round(x),round(y))
        ring=house.exterior
        # What a household keeps out of doors stands along its own wall.
        for kind in rng.sample(("Bricks","Drums","Oven","Sacks","Tyres","Pallet","Bicycle","Timber","Bench","Heap"),rng.choice((1,2,2,3))):
            for _ in range(6):
                p,u=side_of(ring,rng.uniform(0,ring.length))
                out=np.array([u[1],-u[0]])
                if house.contains(Point(p+.3*out)): out=-out
                wide=kind in ("Pallet","Bicycle","Timber","Bench")
                if plan.put("Tuft",p+out*rng.uniform(.75,1.1),turn(u)+(180 if np.dot((-u[1],u[0]),out)>0 else 0)+rng.uniform(-9,9),
                            "Yard"+kind,rng.uniform(.91,1),-1,(1,.45) if wide else (.55,.45),gap=.12,wall=.2,road=.1): break
    # A plot whose house is gone keeps its broken masonry.
    for i,line in enumerate(plan.fences):
        p,u=side_of(line,line.length/2)
        rng=dice("rubble",*p.round())
        if rng.random()>.07: continue
        plan.solid(f"Rubble{rng.randrange(2)}",p+rng.choice((-1,1))*1.7*np.array([-u[1],u[0]]),turn(u)+rng.uniform(-20,20),road=.3)


def courtyards(plan):
    """A vine against a yard wall, a pot or bottles at its foot, scraps caught in lane corners."""
    for line in plan.fences:
        if line.length<2: continue
        p=line.interpolate(.5,normalized=True)
        rng=dice("courtyard",round(p.x),round(p.y))
        if rng.random()<.16:
            kind=rng.choice(("Citrus","Citrus","BottledGas","VineFrame"))
            a,b=HALF[kind]
            for _ in range(4):
                if line.length<2*a: break
                q,v=side_of(line,rng.uniform(a,line.length-a),a)
                n=rng.choice((-1,1))*np.array([-v[1],v[0]])
                if plan.put("Landmark",q+(b+.27)*n,turn(v),kind,rng.uniform(.82,1),-1,wall=.21,road=.4): break
        if rng.random()<.18:
            q,v=side_of(line,.8 if rng.random()<.5 else line.length-.8)
            if plan.widths[plan.lines.nearest(Point(q))]>=10: continue
            for side in (-1,1):
                at=q+.72*side*np.array([-v[1],v[0]])
                if plan.litter(rng.choice(("Paper","Drift","Bottles","Thorns")),at,turn(v),rng,wall=.14): break


def props(survey,roads):
    """The survey is in metres from the south-west corner; roads are (width, [(x, y), ...], paved)."""
    plan=Plan(survey,roads)
    for place in (poles,market,blocks,corners,cars,growth): place(plan)
    groves(plan,survey)
    rubbish(plan)
    courtyards(plan)
    scrub(plan)
    print(len(plan.props),"street props",Counter(p.get("variety") or p["model"] for p in plan.props).most_common(),flush=True)
    return plan.props
