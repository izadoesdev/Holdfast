"""Foundry flats. The entire non-playable stack belongs to the removable roof."""
from math import cos, pi, sin
from random import Random

from district import canvas, porch_light
from interior import Room, UPPER, solid
from mesh import rotation


def _podium(m,p,damaged,base,head):
    slab=p.name=="Slab"
    # Stop inside the stone band. Coplanar pier caps left black slots on its top.
    pier=head-base-.2
    for side in (-1,1):
        loss=1.58 if damaged and side<0 else 0
        # Align the expansion joints with the upper bays. Leave the blown corner open.
        m.block((-loss/2,head-.11,side*p.z),(2*p.x-loss,.22,.21),"plaster")
        m.block((-side*p.x,head-.11,loss/2),(.21,.22,2*p.z-loss),"plaster")
        for x in (-8.24,-3.52,-1.45,1.45,3.52,8.24):
            if x>7 and loss: continue
            m.block((x,base+pier/2,side*p.z),(.41,pier,.19),"plaster" if slab else "crete")
        # Service panels away from the window stations.
        for x in (-2.48,2.48):
            if damaged and base<UPPER and side==-1 and x<0: continue
            m.block((x,base+1.33,side*p.z),(1.46,1.94,.07),"brick" if slab else "crete")
            m.block((x,base+1.46,side*(p.z+.04)),(1.21,.67,.05),"vent")
        for z in (-2.62,2.62):
            m.block((side*p.x,base+pier/2,z),(.14,pier,.27),"plaster")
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


def _cycle(m,x,z):
    for s in (-1,1):
        u=x+s*.56
        m.tube([(u+.32*cos(i*pi/7),.32+.32*sin(i*pi/7),z) for i in range(15)],.033,"night",n=5)
        for i in range(3):
            a=i*pi/3
            m.bar((u-.31*cos(a),.32-.31*sin(a),z),(u+.31*cos(a),.32+.31*sin(a),z),.012,.012,"zinc")
    for a,b in [((-.56,.32),(-.22,.84)),((-.56,.32),(-.08,.29)),((-.08,.29),(-.23,.91)),
                ((-.08,.29),(.35,.68)),((-.19,.76),(.32,.76)),((.56,.32),(.28,.99))]:
        m.bar((x+a[0],a[1],z),(x+b[0],b[1],z),.045,.045,"rust")
    m.block((x-.23,.92,z),(.25,.069,.15),"night",.03)
    m.block((x+.28,.99,z),(.04,.044,.51),"alloy")


def court(m,fine,p):
    # Flank the live windows with display cases. The centre door and its steps stay clear.
    z=-p.z
    slab=p.name=="Slab"
    for s in (-1,1):
        x=5.54*s
        tile=("fabric" if slab else "red") if s<0 else "cargo"
        for u in (2.55*s,7.06*s):
            m.block((u,1.51,z-.12),(1.56,2.09,.15),"wood",front="glass")
            for i in range(3):
                h=.78+i*.46
                fine.block((u,h,z-.23),(1.52,.057,.18),"timber")
                for j in range(4):
                    fine.block((u-.54+j*.35,h+.14,z-.24),(.28,.21+.07*(j%2),.12),
                               ("bag","crate","canvas","cream")[(i+j)%4])
            for a in (-1,1):
                m.block((u+a*.77,1.51,z-.212),(.085,2.09,.084),"plaster")
        m.block((x,3.11,z-.17),(5.41,.45,.24),tile)
        for i in range(9):
            u=x+(i-4)*.57
            cloth="cream" if i%2 and s<0 else tile
            canvas(m,[[(u+a,h,z-d) for a in (-.285,.285)] for h,d in
                      ((2.94,.14),(2.76,.85),(2.72,1.26),(2.60,1.27))],cloth)
        for a in (-1,1):
            u=x+2.45*a
            fine.bar((u,2.29,z-.13),(u,2.71,z-1.22),.052,.045,"steel")
        # The render stops at the concrete plinth. Knocked corners expose the core.
        u=s*1.41
        m.block((u,1.52,z-.27),(.24,2.37,.54),"plaster" if slab else "cream")
        m.block((u,.135,z-.27),(.26,.42,.56),"crete",.018)
        for side,h in ((s,.45),(-s,1.08+s*.29)):
            edge=u+side*.12
            for i,(dy,w) in enumerate(((-.093,.004),(-.034,.039),(-.018,.029),(.027,.051),(.119,.008))):
                k=len(fine.verts)
                fine.verts.extend([(edge-side*w,h+dy,z-.543),(edge+side*.003,h+dy,z-.543),
                                   (edge+side*.003,h+dy,z-.54+w*.68)])
                if i:
                    for j in (k,k+1):
                        fine.face((j-3,j-2,j+1,j)[::-side],"crete")
    # The blind back bay has a lean-to bicycle shed and a low brick planting bed.
    z=p.z
    x=-1.64 if slab else 1.64
    m.block((x,1.09,z+.52),(2.8,2.18,.92),"timber")
    m.block((x,2.26,z+.68),(3.04,.12,1.64),"roof",rot=rotation(10))
    for i in range(-5,6):
        fine.block((x+i*.27,2.33,z+.68),(.039,.052,1.64),"zinc",rot=rotation(10))
    for s in (-1,1):
        u=x+s*.61
        m.block((u,1.01,z+1.01),(1.18,2.02,.081),"plank")
        fine.bar((u+s*.51,.16,z+1.07),(u-s*.51,1.85,z+1.07),.098,.07,"wood")
        fine.block((u-s*.44,.98,z+1.09),(.106,.17,.042),"steel")
    _cycle(fine,x+.35,z+1.33)
    for i in range(2):
        u=(3.86-.76*i)*(1 if slab else -1)
        m.block((u,.5,z+.45),(.65,.94,.7),"cargo" if i else "trim",.05)
        m.block((u,1,z+.45),(.71,.1,.75),"zinc" if i else "fabric",.056)
        for s in (-1,1):
            fine.pipe((u+s*.27,.1,z+.19),(u+s*.34,.1,z+.19),.1,"night",n=7)
    for s in (-1,1):
        u=7.21*s
        m.block((u,.265,z+.53),(2.12,.57,.91),"brick",top="bark")
        m.block((u,.55,z+.95),(2.18,.105,.17),"cream")
        _planter(m,u,.55,z+.49,Random(11+s))
    # Drying lines strung from the yard wall to the shed.
    u=-x
    for s in (-1,1):
        m.block((u+s*1.24,1.38,z+1.14),(.052,2.76,.052),"steel")
    _washing(m,u,2.71,z+1.14,Random(132+int(slab)))


def _washing(m,x,y,z,rng):
    m.tube([(x+i*.63,y-.15+.038*i*i,z) for i in range(-2,3)],.014,"web",n=4)
    for i in (-1,0,1):
        h=rng.uniform(.46,.94)
        canvas(m,[[(x+i*.74+j*.15,y-.15+.05*i*i-t*h,z+.14*t+.045*sin(4*j+t))
                   for j in range(-2,3)] for t in (0,.4,1)],rng.choice(("cream","lamp","rug","fabric","canvas")))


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
    strip(-width/2-.08,sill-.08,.005,width+.16,height+.16,"alloy" if broken else "crete")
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
    if not door:
        pos=(x+side*.085,y+sill-.04,z) if end else (x,y+sill-.04,z+side*.085)
        m.block(pos,(.23,.093,width+.16) if end else (width+.16,.093,.23),"crete")


def _planter(m,x,y,z,rng):
    m.block((x,y+.127,z),(.98,.254,.32),"clay",top="bark")
    for u in (-.31,0,.31):
        m.bulb((x+u,y+.34,z),(.25,rng.uniform(.21,.45),.225),rng.choice(("trim","fabric","cargo")),n=5,rows=3)


def _balcony(m,fine,x,y,z,side,w,rng,slab,broken,gallery):
    rail=z+side*.94
    solid(m,(x,y+.095,z+side*.48),(w,.19,1.14),"crete")
    for s in (-1,1):
        u=x+s*(w/2-.08)
        m.block((u,y+.69,z+side*.47),(.065,1.05,.97),"alloy" if broken else "plaster")
    if broken:
        m.bar((x-w/2,y+1.19,rail),(x+.43,y+.3,rail+side*.09),.077,.064,"steel")
        return
    m.block((x,y+1.21,rail),(w,.073,.091),"alloy")
    m.block((x,y+.56,rail),(w-.14,.74,.081),"cream" if gallery else "rust" if slab else "cargo")
    for j in (-1,0,1):
        fine.block((x+j*.96,y+.7,rail),(.051,1.03,.101),"trim")
    if gallery:
        # A sliding louvred screen pulled across part of the loggia.
        u=x+(-1 if rng.random()<.5 else 1)*.94
        for j in range(6):
            fine.block((u+(j-2.5)*.196,y+1.51,rail+side*.07),(.121,2.58,.142),"wood",rot=rotation(y=27))
    choice=rng.randrange(6)
    if choice<2:
        _planter(fine,x+.45,y+.94,rail-side*.077,rng)
    elif choice==2:
        for s in (-1,1):
            fine.bar((x+s*1.26,y+1.18,rail),(x+s*1.26,y+2.39,rail),.044,.044,"alloy")
        _washing(fine,x,y+2.39,rail,rng)


def _stair(m,fine,x,y,z,side,w,step,gallery,floor,levels):
    if gallery:
        # The brick gallery keeps its external steel sun screen.
        width=2.52
        m.block((x,y+step/2,z+side*.04),(width,step,.095),"night")
        for s in (-1,1):
            u=x+s*width/2
            m.block((u,y+step/2,z+side*.15),(.21,step,.33),"brick")
            fine.block((x+s*.41,y+step/2,z+side*.238),(.049,step,.056),"zinc")
        for i in range(2):
            h=y+step*i/2
            m.block((x,h+.08,z+side*.14),(width,.16,.29),"crete")
            fine.bar((x-.77,h+.2,z+side*.11),(x+.77,h+1.39,z+side*.11),.12,.09,"steel")
            fine.block((x,h+.85,z+side*.173),(width-.26,.83,.043),"glass")
        for j in range(4):
            fine.block((x,y+.32+j*.71,z+side*.27),(w-.27,.192,.136),"steel")
        return
    # Keep the glazing on the main mesh so it survives the detail cut at play height.
    width=1.84
    m.block((x,y+step/2,z+side*.024),(width,step,.056),"night")
    # One reflected skyline across the full height of this stairwell.
    n=len(m.verts)
    uv=[]
    for u,v in ((0,0),(1,0),(1,1),(0,1)):
        m.verts.append((x+(u-.5)*(width-.12),y+.11+v*(step-.14),z+side*.06))
        uv.append((.21+.58*u,.84-.71*(floor+v)/levels))
    m.face(tuple(range(n,n+4))[::side],"glass",uv[::side])
    m.block((x,y+.044,z+side*.064),(width,.088,.144),"steel")
    fine.block((x,y+step/2+.04,z+side*.069),(.049,step-.096,.038),"alloy")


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


def _outlet(m,fine,x,y,z,seed):
    # Water evaporates in shallow, ragged tide lines around the strainers.
    rng=Random(seed)
    rim=[rng.uniform(.83,1.09) for _ in range(24)]
    for scale,dy,tile in ((1,.003,"steel"),(.38,.005,"alloy")):
        n=len(m.verts)
        m.verts.append((x,y+dy,z))
        for i,r in enumerate(rim):
            a=i*pi/12
            m.verts.append((x+scale*(.31+r*cos(a)*.86),y+dy,z+r*scale*sin(a)*.44))
        for i in range(24):
            face=(n,n+1+(i+1)%24,n+1+i)
            m.face(face,tile,[(.44+(m.verts[j][0]-x)*.36,.5+(m.verts[j][2]-z)*.6) for j in face])
    m.pipe((x,y,z),(x,y+.026,z),.207,"alloy",cap="night",n=12)
    for j in range(6):
        a=j*pi/6
        fine.tube([(x+r*cos(a),y+h,z+r*sin(a)) for r,h in
                   ((-.17,.02),(-.098,.156),(0,.178),(.098,.156),(.17,.02))],.014,"steel",5)


def _felt(m,fine,x,y,w,front,back,i,gallery):
    # Rolled lengths run across the roof. Stagger the end laps between courses.
    left=x-w/2
    # The next bay can project farther out. Keep the rolls aligned across the join.
    cuts=[front]+[j*.92 for j in range(-5,6) if front+.12<j*.92<back-.12]+[back]
    for j,(a,b) in enumerate(zip(cuts,cuts[1:])):
        n=len(m.verts)
        m.verts.extend([(left,y,a),(left,y+.008,b),(left+w,y+.008,b),(left+w,y,a)])
        u=((i*17+j*37)%41)/100
        v=((i*37+j*11)%73)/100
        m.face((n,n+1,n+2,n+3),"crete",[(u,v),(u,v+.21),(u+.58,v+.21),(u+.58,v)])
        if j:
            m.block((x,y+.007,a),(w,.008,.036),"alloy")
        if (j+2*i+gallery)%6==1:
            m.block((x-.71+.29*(j%5),y+.008,(a+b)/2),(.041,.008,b-a),"alloy")
    if i in (0,3):
        _outlet(m,fine,x-.78,y+.011,back-.88 if i==3 else front+.88,54+i+gallery)
    if i in (1,4):
        z=front+1.01 if i==4 else back-.97
        u=x+(.67 if gallery else .21)
        turn=rotation(y=-5 if gallery else 4)
        d=.72 if i==4 else 1.28
        m.block((u,y+.014,z),(1.07,.012,d),"trim",.066,rot=turn)
        m.block((u,y+.022,z),(.98,.008,d-.08),"alloy",.038,rot=turn)


def roof(m,p,damaged,fine=None,gallery=False):
    assert p.upper and not p.terrace, "The roof lifts off above the two accessible floors"
    slab=p.name=="Slab"
    if damaged: fine=m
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
        tile="brick" if not slab or gallery or i==2 else "plaster"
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
                if not damaged and i==2 and (slab or side>0):
                    _stair(m,fine,x,y,at,side,w,step,gallery,floor,full)
                    continue
                width=1.13 if slab and i==2 else w-(.45 if slab else .85)
                if gallery and not deck: width-=.56
                _bank(m,x,y,at,side,width,rng,door=deck,broken=broken)
                if deck:
                    _balcony(m,fine,x,y,at,side,w,rng,slab,broken,gallery)
                else:
                    m.block((x,y+.095,at+side*.071),(w,.19,.27),"alloy" if broken else "crete")
                    if gallery:
                        m.block((x,y+2.48,at+side*.21),(w,.19,.53),"cream")
                    elif slab and i!=2:
                        m.block((x,y+.445,at+side*.035),(w-.4,.51,.09),
                                "vent" if broken else rng.choice(("crete","plaster","zinc","plaster")))
                    if not broken and rng.random()<.23:
                        fine.block((x+.68,y+.47,at+side*.19),(.79,.49,.39),"cream")
                        fine.block((x+.57,y+.47,at+side*.396),(.44,.36,.032),"vent")
                if not damaged and deck and not gallery:
                    # Start the returns on the balcony plate, clear of its exposed edge.
                    sill=.19
                    for s in (-1,1):
                        m.block((x+s*(w/2-.08),y+(step+sill)/2,at+side*.58),(.16,step-sill,.95),
                                "cream" if slab else "brick")
            if not slab and i in (1,3) and not torn:
                # Return windows and drainpipes face the open light well.
                side=1 if i==1 else -1
                edge=x+side*w/2
                _bank(m,edge,y,front+1.66,side,1.4,rng,end=True,broken=broken)
                m.pipe((edge+side*.066,y,front+.43),(edge+side*.066,y+step,front+.43),.082,"zinc",n=7)
                m.block((edge,y+.12,front+1.57),(.23,.24,3.14),"crete")
            if i in (0,4):
                side=1 if i else -1
                edge=x+side*w/2
                if not torn:
                    for t in (-1,0,1):
                        if t==0 and not damaged and (gallery or not slab):
                            m.block((edge+side*.11,y+step/2,z),(.25,step,d/3),"brick" if gallery else "crete")
                            for j in (-1,0,1):
                                u,v=edge+side*.297,z+j*.56
                                m.pipe((u,y,v),(u,y+step,v),.074,"steel",n=8)
                            continue
                        _bank(m,edge,y,z+d*t/3,side,1.63,rng,end=True,broken=broken)
                    for s in (-1,1):
                        m.block((edge,y+step/2,z+s*d/6),(.28,step,.28),"plaster" if slab else "crete")
                m.block((edge,y+.11,z),(.48 if gallery else .31,.22,d),"cream" if gallery else "crete")
                if not damaged and not gallery:
                    fine.pipe((edge+side*.165,y,front+.33),(edge+side*.165,y+step,front+.33),.079,"zinc",n=7)
        top=base+step*high
        if low<high:
            _fracture(m,x,base+step*low,front,seam,w,Random(804+i))
        start=seam if low<high else front
        if high<full:
            _fracture(m,x,top,start,back,w,Random(401+i))
            continue
        m.block((x,top+.058,(start+back)/2),(w,.116,back-start),"crete")
        if not damaged:
            _felt(m,fine,x,top+.12,w,start+(-.82 if balcony else .04),back+(.82 if i in (0,4) else -.04),i,gallery)
        for side,at,deck in ((-1,start,balcony and low==high),(1,back,i in (0,4))):
            extent=1.03 if deck else .17
            m.block((x,top,at+side*(extent/2-.03)),(w,.23,extent+.1),"crete")
            solid(m,(x,top+.33,at+side*(extent-.12)),(w,.49,.18),tile)
            if not damaged:
                m.block((x,top+.573,at+side*(extent-.12)),(w,.039,.223),"zinc")
                m.block((x,top+.193,at+side*(extent-.21)),(w,.157,.046),"alloy")
        for s in (-1,1):
            j=i+s
            if 0<=j<len(levels) and levels[j]>=full: continue
            solid(m,(x+s*(w/2-.09),top+.33,(start+back)/2),(.18,.49,back-start),tile)
            if not damaged:
                m.block((x+s*(w/2-.09),top+.577,(start+back)/2),(.223,.039,back-start),"zinc")
                m.block((x+s*(w/2-.18),top+.191,(start+back)/2),(.046,.157,back-start),"alloy")
    if damaged:
        if slab: _fracture(m,-4.54,base+step*8,.2,3.51,3.6,Random(42))
    else:
        _plant(m,p,base+step*levels[0],slab)
        _terrace(m,base+step*levels[-1],w,slab)
        y=base+step*levels[0]
        if gallery:
            # Screen the tanks behind an open louvred service gallery.
            for s in (-1,1):
                for u in (3.44,7.13):
                    m.block((u,y+1.15,1.6+s*1.31),(.13,2.3,.13),"steel")
                for j in range(7):
                    m.block((5.28,y+.41+j*.29,1.6+s*1.31),(3.83,.19,.11),"wood",rot=rotation(22))
            m.block((5.28,y+2.28,1.6),(4.11,.1,3.02),"zinc")
            for side in (-1,1):
                z=side*4.17
                m.block((0,y+1.05,z),(3.16,2.1,1.45),"brick")
                m.block((0,y+2.15,z),(3.48,.13,1.67),"cream")
                m.block((0,y+1.19,z+side*.74),(2.6,1.31,.07),"vent")
                for j in range(5):
                    fine.block((0,y+.64+j*.271,z+side*.82),(2.73,.113,.18),"steel",rot=rotation(side*25))
        else:
            u=-1.78 if slab else -5.03
            for j in (-1,1):
                fine.tube([(u+j*1.29,y+.53,-.97),(u+j*1.29,y+.53,-1.61),
                           (u+j*1.29,y+.26,-1.88),(u+j*1.29,y+.26,-2.31)],.135,"alloy",n=8)
            for j in range(7):
                fine.block((u-2.24,y+.28+j*.29,.69),(.24,.043,.54),"steel")
            for s in (-1,1):
                fine.block((u-2.34,y+1.11,.69+s*.253),(.048,2.12,.048),"zinc")
        if not slab:
            for s in (-1,1):
                _planter(m,s*.73,base+step*levels[2]+.117,.2,Random(441+s))
    peak=max(v[1] for v in m.verts)
    assert peak<=p.height+.001 and (damaged or abs(peak-p.height)<.001), (p.name,peak)
