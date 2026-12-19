"""Foundry flats. The entire non-playable stack belongs to the removable roof."""
from random import Random

from district import porch_light
from interior import Room, UPPER, solid
from mesh import rotation


def _podium(m,p,damaged,base,head):
    slab=p.name=="Slab"
    for side in (-1,1):
        loss=1.58 if damaged and side<0 else 0
        # Align the expansion joints with the upper bays. Leave the blown corner open.
        m.block((-loss/2,head-.11,side*p.z),(2*p.x-loss,.22,.21),"plaster")
        m.block((-side*p.x,head-.11,loss/2),(.21,.22,2*p.z-loss),"plaster")
        for x in (-8.24,-3.52,-1.45,1.45,3.52,8.24):
            if x>7 and loss: continue
            m.block((x,(base+head)/2,side*p.z),(.41,head-base,.19),"plaster" if slab else "clay")
        # Service panels away from the window stations.
        for x in (-2.48,2.48):
            if damaged and base<UPPER and side==-1 and x<0: continue
            m.block((x,base+1.33,side*p.z),(1.46,1.94,.07),"brick" if slab else "crete")
            m.block((x,base+1.46,side*(p.z+.04)),(1.21,.67,.05),"vent")
        for z in (-2.62,2.62):
            m.block((side*p.x,(base+head)/2,z),(.14,head-base,.27),"plaster")
        if not damaged:
            m.pipe((side*(p.x+.08),base,-2.62),(side*(p.x+.08),head,-2.62),.071,"zinc",n=7)


def trim(m,p,damaged):
    _podium(m,p,damaged,p.floor,p.split)
    solid(m,(0,2.75,-p.z-.51),(3.58,.18,1.18),"crete")
    m.block((0,2.68,-p.z-1.08),(3.62,.13,.09),"red" if p.name=="Slab" else "trim")
    for s in (-1,1):
        m.bar((s*1.35,2.32,-p.z),(s*1.35,2.68,-p.z-.94),.07,.075,"steel")


def upper(m,p,damaged):
    _podium(m,p,damaged,p.split,p.top)


def detail(m,p):
    porch_light(m,-.91,2.25,-p.z-.11)
    for row in range(4):
        for x in (.94,1.21):
            y=1.41+.17*row
            m.block((x,y,-p.z-.07),(.255,.153,.15),"cargo")
            m.block((x,y+.03,-p.z-.15),(.16,.026,.018),"night")
    for s in (-1,1):
        for side in (-1,1):
            _planter(m,3.46*s,.45,side*(p.z+.18),Random(33+s))


def furnish(m,p,level):
    # Leave the stair hall, both cross-passages and the perimeter route clear.
    a,b=p.x-1.45,p.z-1.46
    room=Room(m,(),level,UPPER if level else p.floor,(-a,-b,a,b),(0,-p.z),[((-.86,-b,.86,b),"hall")])
    for side in (-1,1):
        x=4*side
        cloth="rug" if (p.name=="Slab") == (side<0) else "fabric"
        room.rug((x-1.74,-3.25,x+1.74,-.48),cloth)
        if cloth=="rug":
            room.sofa((x-1.24,-3.21,x+1.24,-2.43),"+z",cloth)
            room.table((x-.82,-1.87,x+.82,-1.16),height=.48)
        else:
            room.sofa((x-1.59,-2.89,x-.81,-.78),"+x",cloth)
            room.table((x-.36,-2.61,x+.43,-1.08),height=.48)
            room.chair(x+1.12,-1.84,"-x")
        room.cabinet((x-1.98,.16,x+1.98,.74),.91,"wood","plank")
        room.box(x-.75,.95,.25,x+.07,.99,.65,"zinc")
        room.box(x-.7,.99,.29,x+.02,1,.61,"alloy")
        for j in range(3):
            room.box(x+.7+j*.29,.95,.32,x+.92+j*.29,1.15+j*.05,.58,("clay","cream","fabric")[j])
        if level:
            if cloth=="rug":
                room.bed((x-.94,1.34,x+.94,3.47),"+z",cloth)
                room.cabinet((x+1.15,2.83,x+1.79,3.47),.52)
            else:
                room.bed((x-1.81,1.34,x-.46,3.47),"+z",cloth)
                room.bed((x+.46,1.34,x+1.81,3.47),"+z","canvas")
        else:
            room.table((x-.52,1.56,x+.52,3.21),top="plank")
            for s in (-1,1):
                for z in (1.99,2.78):
                    room.chair(x+s*.86,z,"+x" if s<0 else "-x")
        u=x+side*2.51
        room.shelves((u-.29,.23,u+.29,2.41),1.86,Random(int(u*10)+level))


def _bank(m,x,y,z,side,width,rng,*,end=False,door=False,broken=False):
    """Dark reveal, then individual panes, curtains and partly drawn roller blinds."""
    sill=.22 if door else .81
    height=2.36-sill
    def strip(u,h,d,w,t,material):
        vertices=[]
        for a,b in ((u,h),(u+w,h),(u+w,h+t),(u,h+t)):
            vertices.append((x+side*d,y+b,z+a) if end else (x+a,y+b,z+side*d))
        n=len(m.verts)
        m.verts.extend(vertices)
        m.face(tuple(range(n,n+4))[::-side if end else side],material)
    strip(-width/2,sill,.009,width,height,"night")
    count=2 if end else 3
    for j in range(count):
        u=-width/2+j*width/count+.053
        w=width/count-.106
        if broken and rng.random()<.65: continue
        strip(u,sill+.057,.017,w,height-.114,rng.choice(("glass","glass","glass","alloy","vent")))
        strip(u,2.02,.021,w,.047,"trim")
        if rng.random()<.36:
            drop=rng.choice((.32,.58,.96,height-.13))
            strip(u,2.3-drop,.025,w,drop,rng.choice(("fabric","canvas","plaster","bag","timber")))
    for h in (sill-.04,2.41):
        pos=(x+side*.065,y+h,z) if end else (x,y+h,z+side*.065)
        m.block(pos,(.23,.093,width+.16) if end else (width+.16,.093,.23),"crete")
    if not end and not door:
        for s in (-1,1):
            m.block((x+s*(width+.084)/2,y+sill+height/2,z+side*.043),
                    (.084,height,.16),"alloy" if broken else "crete")


def _planter(m,x,y,z,rng):
    m.block((x,y+.127,z),(.98,.254,.32),"clay",top="bark")
    for u in (-.31,0,.31):
        m.bulb((x+u,y+.34,z),(.25,rng.uniform(.21,.45),.225),rng.choice(("trim","fabric","cargo")),n=5,rows=3)


def _balcony(m,x,y,z,side,w,rng,slab,broken):
    rail=z+side*.94
    solid(m,(x,y+.095,z+side*.48),(w,.19,1.14),"crete")
    for s in (-1,1):
        u=x+s*(w/2-.08)
        m.block((u,y+.69,z+side*.47),(.065,1.05,.97),"alloy" if broken else "plaster")
    if broken:
        m.bar((x-w/2,y+1.19,rail),(x+.43,y+.3,rail+side*.09),.077,.064,"steel")
        return
    for j in range(5):
        m.block((x+(j-2)*(w-.19)/4,y+.7,rail),(.049,1.03,.051),"trim")
    for h in (.74,1.21):
        m.block((x,y+h,rail),(w,.06,.072),"alloy")
    m.block((x,y+.439,rail), (w-.14,.46,.061),"rust" if slab else "cargo")
    choice=rng.randrange(6)
    if choice<2:
        _planter(m,x+.45,y+.762,rail-side*.077,rng)
    elif choice==2:
        for s in (-1,1):
            m.bar((x+s*(w/2-.08),y+1.18,rail),(x+s*(w/2-.08),y+2.39,rail),.044,.044,"alloy")
        m.bar((x-w/2,y+2.38,rail),(x+w/2,y+2.31,rail),.027,.027,"web")
        for j in (-1,0,1):
            h=rng.uniform(.47,.93)
            m.block((x+j*.71,y+2.35-h/2-j*.015,rail),(.59,h,.044),
                    rng.choice(("cream","lamp","rug","fabric","canvas")),rot=rotation(z=-1.2))


def _fracture(m,x,y,front,back,w,rng):
    """Exposed floor, ribs and a torn return at the edge of a lost stack."""
    d=back-front
    z=(back+front)/2
    m.block((x,y+.023,z),(w,.056,d),"vent")
    for j in range(7):
        h=rng.uniform(.16,1.38)
        u=x-w/2+w*(j+.5)/7
        t=front+.14
        solid(m,(u,y+h/2,t),(w/7,h,.28),rng.choice(("crete","vent","brick")))
        m.bar((u,y+h,t),(u+.13,y+h+.5,t+rng.uniform(-.31,.36)),.036,.037,"rust")
    for _ in range(14):
        u=x+rng.uniform(-.33,.33)*w
        t=z+rng.uniform(-.38,.38)*d
        m.block((u,y+.16,t),(rng.uniform(.35,1.1),.29,rng.uniform(.25,1.32)),
                rng.choice(("crete","brick","vent","alloy")),rot=rotation(rng.uniform(-18,18),rng.uniform(-55,55),16))


def _plant(m,p,y,slab):
    # Lift room and a bank of extractor louvres above the surviving stair core.
    x=-1.78 if slab else -5.03
    h=p.height-y
    solid(m,(x,y+(h-.18)/2,.64),(4.31,h-.18,3.11),"brick" if slab else "crete")
    solid(m,(x,p.height-.09,.64),(4.64,.18,3.41),"zinc")
    for i in (-1,0,1):
        m.block((x+i*1.2,y+h*.48,-.93),(.94,h*.54,.09),"vent")
        for j in (-1,0,1):
            m.block((x+i*1.2,y+h*.48+j*.25,-1),(.98,.065,.13),"steel")
    for i in (-1,1):
        u=x+i*1.36
        m.block((u,y+h*.52,2.24),(.86,h*.79,.08),"cargo")
    for z in (-2.59,3.32):
        solid(m,(x,y+.21,z),(3.94,.42,.76),"zinc")
        for u in (-1.5,-.52,.52,1.5):
            m.pipe((x+u,y+.42,z),(x+u,y+.49,z),.31,"trim",cap="vent",n=8)


def _terrace(m,y,w,slab):
    if slab:
        # Paired header tanks strapped to a raised service bed.
        solid(m,(5.28,y+.23,1.6),(3.24,.46,2.02),"crete")
        for x in (4.52,6.04):
            m.pipe((x,y+.46,1.6),(x,y+2.04,1.6),.68,"cargo",cap="alloy",n=14)
            for h in (.57,1.26,1.94):
                m.pipe((x,y+h,1.6),(x,y+h+.07,1.6),.701,"zinc",n=14)
            m.pipe((x,y+2.04,1.6),(x,y+2.15,1.6),.27,"trim")
            m.tube([(x,y+.69,.98),(x,y+.69,.16),(x,y+.23,-.18),(x,y+.23,-3.67),(x,y+.09,-3.67)],.065,"steel")
        for x in (-6.74,-5.54):
            for i in range(5):
                z=i*1.18-2.43
                m.block((x,y+.21,z),(1.09,.24,1.13),"steel",top="glass")
            for i in (-1,1):
                m.block((x+i*.51,y+.32,0),(.058,.1,5.96),"zinc")
    else:
        # Shared terrace under a slatted pergola on the lower wing.
        x=1.5*w
        for u in (x-2,x+2):
            for z in (-1.2,1.6):
                m.block((u,y+1.23,z),(.13,2.46,.13),"timber")
            m.block((u,y+2.46,.2),(.18,.18,3.54),"wood")
        for j in range(11):
            m.block((x,y+2.61,.2+(j-5)*.32),(4.74,.122,.213),"wood")
        for j in range(4):
            _planter(m,x-2.01+j*1.34,y+.117,-2.88,Random(15+j))
        for j in (-1,1):
            m.block((x+1.5*j,y+.39,.19),(.54,.54,2.48),"timber",top="plank")


def roof(m,p,damaged):
    assert p.upper and not p.terrace, "The roof lifts off above the two accessible floors"
    slab=p.name=="Slab"
    levels=(8,8,8,8,8) if slab else (5,5,3,4,4)
    # Losing the street corner exposes different flats from the back and front.
    street=(8,7,5,3,1) if slab else (4,5,2,1,2)
    rear=(8,8,6,4,5) if slab else (5,5,2,4,3)
    step=2.84
    w=(2*p.x-.36)/5
    solid(m,(0,p.top+.1,0),(2*p.x,.2,2*p.z),"crete")
    base=p.top+.2
    for i,full in enumerate(levels):
        low,high=(street[i],rear[i]) if damaged else (full,full)
        assert 0<low<=high<=full
        x=(i-2)*w
        # Projecting brick wings flank the lower, recessed gallery of the court.
        balcony=i in ((1,3) if slab else (0,2,4))
        front=-p.z+(.28 if not balcony else 1.07)
        if not slab and i==2: front+=2.62
        back=p.z-(1.07 if i in (0,4) else .32)
        seam=(front+back)/2+(.71 if i%2 else -.68)
        tile=("brick" if i==2 else "plaster") if slab else "brick"
        for floor in range(high):
            y=base+floor*step
            rng=Random(145*i+floor+int(slab)*2331)
            torn=floor>=low
            start=seam if torn else front
            d=back-start
            z=(back+start)/2
            broken=damaged and (floor>=low-1 or i>=2 and rng.random()<.37)
            # One course per floor preserves brick scale. Survey exactly the surviving depth.
            solid(m,(x,y+step/2,z),(w,step,d),"vent" if torn else tile)
            if torn:
                s=rng.choice((-1,1))
                depth=rng.uniform(.55,1.47)
                solid(m,(x,y+.08,seam-depth/2),(w,.18,depth),"crete")
                m.block((x+s*.64,y+1.09,seam-.015),(.99,2.17,.04),"night")
                m.block((x-s*.91,y+1.42,seam-.044),(.22,step,.19),"crete")
                m.bar((x-s*.91,y+2.72,seam-.1),(x+s*.18,y+rng.uniform(.42,2.16),seam-depth),.22,.17,"rust")
                for j in range(4):
                    u=x+s*(j*.53-.88)
                    h=rng.uniform(.11,.7)
                    m.block((u,y+.15+h/2,seam-depth+.15),(.53,h,.26),"vent" if j%2 else "crete")
            for side,at,deck in ((-1,front,balcony),(1,back,i in (0,4))):
                if torn and side<0: continue
                width=1.13 if slab and i==2 else w-(.45 if slab else .85)
                _bank(m,x,y,at,side,width,rng,door=deck,broken=broken)
                if deck:
                    _balcony(m,x,y,at,side,w,rng,slab,broken)
                else:
                    m.block((x,y+.095,at+side*.071),(w,.19,.27),"alloy" if broken else "crete")
                    if slab and i!=2:
                        m.block((x,y+.445,at+side*.035),(w-.4,.51,.09),
                                "vent" if broken else rng.choice(("crete","plaster","zinc","plaster")))
                    if not broken and rng.random()<.23:
                        m.block((x+.68,y+.47,at+side*.19),(.79,.49,.39),"cream")
                        m.block((x+.57,y+.47,at+side*.396),(.44,.36,.032),"vent")
            if not slab and i in (1,3) and not torn:
                # Return windows and drainpipes face the open light well.
                side=1 if i==1 else -1
                edge=x+side*w/2
                _bank(m,edge,y,front+1.66,side,1.4,rng,end=True,broken=broken)
                m.pipe((edge+side*.066,y,front+.43),(edge+side*.066,y+step,front+.43),.082,"zinc",n=7)
                m.block((edge,y+.12,front+1.57),(.23,.24,3.14),"clay")
            if i in (0,4):
                side=1 if i else -1
                edge=x+side*w/2
                if not torn:
                    for t in (-1,0,1):
                        _bank(m,edge,y,z+d*t/3,side,1.63,rng,end=True,broken=broken)
                    for s in (-1,1):
                        m.block((edge,y+step/2,z+s*d/6),(.28,step,.28),"plaster" if slab else "clay")
                m.block((edge,y+.11,z),(.31,.22,d),"crete" if slab else "clay")
        top=base+step*high
        if low<high:
            _fracture(m,x,base+step*low,front,seam,w,Random(804+i))
        start=seam if low<high else front
        if high<full:
            _fracture(m,x,top,start,back,w,Random(401+i))
            continue
        m.block((x,top+.058,(start+back)/2),(w,.116,back-start),"roof")
        for side,at,deck in ((-1,start,balcony and low==high),(1,back,i in (0,4))):
            extent=1.03 if deck else .17
            m.block((x,top,at+side*(extent/2-.03)),(w,.23,extent+.1),"crete")
            solid(m,(x,top+.33,at+side*(extent-.12)),(w,.49,.18),tile)
        for s in (-1,1):
            j=i+s
            if 0<=j<len(levels) and levels[j]>=full: continue
            solid(m,(x+s*(w/2-.09),top+.33,(start+back)/2),(.18,.49,back-start),tile)
    if damaged:
        if slab: _fracture(m,-4.54,base+step*8,.2,3.51,3.6,Random(42))
    else:
        _plant(m,p,base+step*levels[0],slab)
        _terrace(m,base+step*levels[-1],w,slab)
        if not slab:
            for s in (-1,1):
                _planter(m,s*.73,base+step*levels[2]+.117,.2,Random(441+s))
    peak=max(v[1] for v in m.verts)
    assert peak<=p.height+.001 and (damaged or abs(peak-p.height)<.001), (p.name,peak)
