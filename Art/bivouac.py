"""The movable kit around a starting command post. Metres, doors towards -Z."""
from math import cos, pi, sin
from random import Random

from machines import ATLAS, FieldModel, SIDES
from mesh import Part, rotation
import works


def shelter(m,far):
    if not far:
        works.tent(m,Part("Frame",atlas=ATLAS),0,0,4.3,5.4,3)
        return
    profile=[(-2.15,0),(-2.08,2.07),(-1.86,2.31),(0,3),(1.86,2.31),(2.08,2.07),(2.15,0)]
    m.sweep([[(x,y,z) for x,y in profile] for z in (-2.7,2.7)],"canvas")
    m.block((0,1,-2.78),(1.5,2,.16),"night")
    for s in SIDES:
        for z in (-2,-.67,.67,2):
            m.block((2.12*s,1.37,z),(.15,.6,.8),"visor")
        for z in (-1.35,0,1.35):
            m.bar((0,3,z),(s*1.88,2.31,z),.07,.07,"web")
    m.pipe((1.2,2.48,1.78),(1.2,3.8,1.78),.083,"coal",n=5)


def fly(m,far,net,plain=False,small=False):
    # Two high spreaders hold the ridge up. The hems dip between corner pickets.
    rng=Random(649)
    def at(u,v):
        y=3.36-.94*abs(u)**1.35-.33*(1-v*v)+.12*sin(4*u+v)
        return (2.04*u,y*.83,1.28*v) if small else (3.1*u,y,2.5*v)
    for v in SIDES:
        for u in (-1,0,1):
            x,y,z=at(u,v)
            m.pipe((x,-.05,z),(x,y+.06,z),.044,"alloy" if net else "wood",n=6)
            if not far:
                peg=(x+.43*u,.06,z+.46*v)
                m.pipe((x,y,z),peg,.013,"rope",n=4)
                m.pipe(peg,(peg[0],-.02,peg[2]),.042,"steel",n=5)
                m.bulb((x,y,z),(.14,.08,.14),"web",7,3)
    n=(12 if far else 30 if small else 48) if net else (10 if far else 20)
    first=len(m.faces)
    for i in range(n+1):
        for j in range(n+1):
            u,v=2*i/n-1,2*j/n-1
            x,y,z=at(u,v)
            wave=.035*sin(22*u-2*v)+.02*cos(28*v+4*u)
            if net: wave+=rng.uniform(-.05,.05)
            k=len(m.verts)
            m.verts.append((x,y+wave,z))
            if not i or not j: continue
            ids=(k-n-2,k-n-1,k,k-1)
            if net:
                # Open mesh between torn leaf-shaped scrim. Sunlight reaches the stores beneath.
                t=sin(9*u+4*v)+sin(11*v-5*u)+rng.uniform(-1,1)
                tile="tarp" if t<-.6 else "web" if t<.5 else "olive" if t<1.45 else "bag"
                if not far and rng.random()<.39: ids=ids[:3] if i%2 else ids[1:]
            else:
                tile="canvas" if plain else ("coal","web","rope","web","coal")[j%5]
            m.face(ids,tile)
    # The lining needs separate vertices for its inward normals.
    for ids in m.faces[first:]:
        k=len(m.verts)
        m.verts.extend((m.verts[a][0],m.verts[a][1]-.008,m.verts[a][2]) for a in reversed(ids))
        m.face(tuple(range(k,len(m.verts))),"tarp" if net else "web")
    for u in SIDES:
        for v in SIDES:
            m.bar(at(u,v),at(0,v),.041,.038,"web")
        if not net and not plain:
            # Side skirts. Roll up the front, leave the windward side down.
            for j in range(10):
                a,b=[at(u,j/5+t) for t in (-1,-.8)]
                k=len(m.verts)
                m.verts.extend([a,b,(b[0],.12,b[2]),(a[0],.12,a[2])])
                tile="rope" if j%5==2 else "web"
                m.face((k,k+1,k+2,k+3),tile)
                m.verts.extend((x-u*.008,y,z) for x,y,z in m.verts[k:k+4])
                m.face((k+7,k+6,k+5,k+4),tile)


def power(m,far):
    works.generator(m,0,0)
    works.worklight(m,1.4,4.4,.2)
    m.pipe((-1.53,-.06,.5),(-1.53,6.2,.5),.048,"steel",.018,n=7)
    for y in (5.1,5.55,6):
        m.pipe((-2,y,.5),(-1.06,y,.5),.021,"alloy",n=5)
    for s in SIDES:
        m.block((1.4+s*.27,4.44,.2),(.43,.29,.24),"trim",.03,rotation(-21),front="lamp")
        if far: continue
        m.bar((1.4+s*.32,0,.5),(1.4,1.22,.2),.055,.055,"steel")
        m.pipe((-1.53,4.5,.5),(-1.53+s*.81,.02,.93),.009,"web",n=4)
    if far: return
    m.tube([(-.7,.36,-.12),(-.93,.03,-.3),(-.4,.026,-.68),(.9,.026,-.55),
            (1.75,.026,-.78),(1.93,.027,-.21),(1.45,.05,.15),(1.43,4.4,.13)],.023,"rubber")
    for i in range(3):
        m.tube([(.47+.32*cos(j*pi/9),.02+.035*i,-.7+.18*sin(j*pi/9)) for j in range(19)],.018,"coal")


def laundry(m,far):
    def line(x): return 1.6+.14*(x/1.64)**2
    for x in (-1.64,1.64):
        m.pipe((x,-.06,0),(x,1.83,0),.04,"wood",n=6)
    m.tube([(x/10,line(x/10),0) for x in range(-16,17,4)],.012,"rope",4)
    for i,tile in enumerate(("cream","tarp","web","white","olive")):
        for j in range(7):
            x=-1.5+i*.61+j*.077
            y=line(x)+.02
            z=.046*sin(j*2+i)
            k=len(m.verts)
            m.verts.extend([(x,y,0),(x,y-.64-.16*sin(11*i)-.04*sin(j),z+.15),(x,y-.36,z-.06)])
            if j:
                m.face((k-3,k,k+1,k-2),tile)
                m.face((k-3,k-1,k+2,k),tile)
        if not far: m.block((x-.08,y,.01),(.033,.097,.034),"wood")


def trailer(m,far):
    m.block((0,.67,.29),(1.42,.19,2.63),"alloy")
    m.pipe((-.93,.44,.4),(.93,.44,.4),.08,"coal",n=6)
    for s in SIDES:
        x=s*.84
        m.lathe((x-.145,.44,.4),(x+.145,.44,.4),[(0,.35),(.15,.44),(.85,.44),(1,.35)],"tire",12 if far else 20)
        m.pipe((x,.44,.4),(1.02*s,.44,.4),.238,"olive",cap="steel")
        m.block((x,1,.4),(.38,.053,1.1),"alloy")
        m.bar((.63*s,.67,-.61),(0,.59,-2.36),.1,.112,"steel")
        if not far:
            for j in range(20):
                a=j*pi/10
                m.block((x,.44+.44*cos(a),.4+.44*sin(a)),(.22,.032,.062),"rubber",rot=rotation(18*j,0,11*s))
            m.block((.64*s,.68,1.64),(.15,.112,.054),"red")
    m.pipe((0,0,-1.91),(0,.86,-1.91),.052,"alloy",n=6)
    m.pipe((0,0,-1.91),(0,.04,-1.91),.16,"steel",n=8)


def fuel(m,far):
    trailer(m,far)
    m.lathe((0,1.36,-1.12),(0,1.36,1.61),[(0,.38),(.03,.53),(.1,.62),(.9,.62),(.97,.53),(1,.38)],"olive",12 if far else 24)
    for z in (-.54,1.04):
        m.pipe((0,1.36,z),(0,1.36,z+.09),.635,"alloy",n=16)
    m.pipe((0,1.93,.33),(0,2.07,.33),.251,"steel",cap="trim")
    if not far:
        m.block((0,1.09,1.69),(.8,.6,.32),"olive",.056)
        for i in range(3):
            m.tube([(.41*cos(j*pi/10),1.1+.36*sin(j*pi/10),1.88+i*.06) for j in range(21)],.029,"rubber")


def tea(m,far):
    for i in range(2):
        x=1.39*i-.695
        m.block((x,.016,0),(1.38,.037,2.25),"rust" if i else "red")
        for s in SIDES:
            m.block((x+s*.53,.039,0),(.069,.014,2.21),"rope")
        if not far:
            for j in range(13):
                for a in (-.3,0,.3):
                    m.block((x+a,.04,.16*j-.96),(.1,.019,.1),"web" if j%2 else "cream",rot=rotation(0,45))
        m.rounded((x,.18,.94),(1.28,.3,.39),"bag",.08)
    for s in SIDES:
        m.rounded((s*1.36,.15,.03),(.41,.29,1.32),"web",.088)
    m.pipe((0,.05,0),(0,.13,0),.41,"steel",cap="silver",n=20)
    m.lathe((0,.13,0),(0,.45,0),[(0,.11),(.44,.135),(.77,.095),(.86,.12),(1,.031)],"alloy")
    m.tube([(.08,.2,0),(.15,.24,0),(.19,.36,0),(.24,.37,0)],.022,"silver")
    m.tube([(-.09,.32,0),(-.19,.37,0),(-.21,.23,0),(-.11,.22,0)],.018,"coal")
    for k in range(4):
        x,z=.296*cos(k*1.62),.296*sin(k*1.62)
        m.pipe((x,.13,z),(x,.226,z),.034,"cream",.044,"earth")


def desk(m,far):
    # A folded survey sheet weighed down with handsets, two cable reels and a field stool.
    m.block((0,.78,0),(1.83,.073,.91),"wood")
    for s in SIDES:
        for t in SIDES:
            m.bar((s*.74,0,t*.38),(s*.74,.75,-t*.26),.052,.055,"alloy")
            m.bar((.48+s*.21,0,.81+t*.16),(.48+s*.21,.46,.81-t*.16),.025,.033,"steel")
    m.block((.48,.45,.81),(.48,.069,.39),"olive")
    m.block((0,.82,0),(1.28,.011,.72),"cream",rot=rotation(y=-5))
    for i in (-1,1):
        m.block((.57*i,.856,.13*i),(.155,.076,.27),"trim")
        m.pipe((.57*i,.88,.13*i),(.57*i,1.19,.13*i),.009,"coal",n=5)
        x,y,z=1.43,.37,.39*i
        m.pipe((x,y,z-.26),(x,y,z+.26),.25,"rubber",n=12)
        for t in SIDES:
            m.pipe((x,y,z+t*.26),(x,y,z+t*.31),.37,"plank",n=16)
            m.pipe((x,y,z+t*.31),(x,y,z+t*.32),.068,"trim",n=8)
        if far: continue
        for j in range(8):
            a=z+.064*j-.25
            m.pipe((x,y,a),(x,y,a+.053),.258,"coal",n=16)
    if far: return
    for j in range(5):
        m.block((-.37+j*.18,.828,0),(.012,.002,.63),"bag",rot=rotation(y=-5))
        a,b=[(k*.176-.41,.831,.16*sin(k*2)) for k in (j,j+1)]
        m.bar(a,b,.022,.006,"web")
    m.tube([(1.67,.31,-.45),(1.8,.035,-.69),(2.32,.03,-.72),(2.76,.03,-.3)],.022,"coal")


def boards(m,far):
    for i in range(12 if not far else 4):
        z=3*((i+.5)/(4 if far else 12)-.5)
        m.block((.028*sin(7*i),.033+.004*cos(i*3),z),(1.09+.064*sin(4*i),.062,.738 if far else .224),"crate",
                rot=rotation(0,1.7*sin(i*9)))
        if not far:
            for s in SIDES:
                m.pipe((s*.39,.063,z),(s*.39,.072,z),.016,"alloy",n=5)
    if far: return
    for s in SIDES:
        m.tube([(.71+.064*s+.066*sin(j*pi/5),.023,j*.3-1.5) for j in range(11)],.022,"coal",5)


def mast(m,far):
    works.worklight(m,0,3.9,0)
    m.block((0,.2,0),(.48,.4,.42),"alloy")
    for s in SIDES:
        m.block((s*.33,3.98,.02),(.46,.29,.23),"trim",.03,rotation(-23),front="lamp")
        m.pipe((0,2.2,0),(s*.83,.03,.47),.012,"steel",n=4)
    if far: return
    for s in SIDES:
        m.tube([(0,.15,0),(-.24,.03,.31),(-.5-.04*s,.024,.8),(-.56-.064*s,.024,1.27)],.022,"coal",5)
    m.tube([(0,.19,0),(-.17,.022,-.5),(-.53,.022,-1.54),(-1.32,.022,-2.28)],.028,"rubber")


def bags(m,far):
    for z in (-.2,.2):
        works.bags(m,(-.99,z),(.99,z),2 if z<0 else 3)
    if not far:
        works.bags(m,(-.64,.2),(.08,.23),1,.73)


def scrap(m,far):
    rng=Random(225)
    for i in range(5):
        x,z=rng.uniform(-.8,.8),rng.uniform(-.42,.42)
        m.bulb((x,.14,z),(.26,.23,.25),"trim" if i%2 else "web",6,4)
        m.pipe((x,.31,z),(x+.09,.42,z),.025,"trim",.086,n=5)
    for i in range(4):
        m.block((-.49,.12+.066*i,-.23),(.85,.055,.24),"wood",rot=rotation(i*4,10*i,-13))


def lunch(m,far):
    # A low hearth, blackened pot, plastic water cans, stacking chairs.
    m.pipe((0,.014,0),(0,.052,0),.62,"coal",n=14)
    for j in range(11):
        a=2*pi*j/11
        m.bulb((.49*cos(a),.1,.49*sin(a)),(.155,.14,.13),"gravel",6,3)
    for j in range(4):
        m.pipe((-.36,.13,j*.12-.21),(.35,.13,j*.12-.25),.06,"log",cap="earth",n=6)
        m.bulb((j*.12-.24,.16,.15),(.08,.04,.06),"amber",6,3)
    m.lathe((0,.2,0),(0,.53,0),[(0,.16),(.72,.23),(.8,.245),(1,.09)],"alloy")
    m.tube([(-.2,.4,0),(-.16,.64,0),(.16,.64,0),(.2,.4,0)],.014,"coal")
    for s in SIDES:
        x,z=1.23*s,.26*s
        m.block((x,.42,z),(.46,.046,.46),"cream")
        m.block((x+.23*s,.72,z),(.038,.55,.46),"cream",rot=rotation(z=-9*s))
        for t in SIDES:
            m.block((x,.62,z+.22*t),(.45,.042,.05),"cream")
            for u in SIDES:
                m.bar((x+t*.236,0,z+u*.221),(x+t*.18,.42,z+u*.18),.041,.04,"cream")
        m.rounded((.62*s,.265,1.19),(.35,.52,.25),"white",.04)
        m.block((.62*s,.543,1.19),(.18,.047,.05),"silver")
        m.pipe((.62*s-.102,.51,1.19),(.62*s-.102,.56,1.19),.037,"trim",n=6)


def tarp(m,far):
    fly(m,far,False,True)
    for x,z in ((-1.9,-1.6),(-1.22,-1.62),(-.54,-1.51),(-1.54,-.94),(1.39,.2),(1.88,.77)):
        works.drum(m,x,z)


def drums(m,far):
    for x in (-.59,0,.59):
        m.block((x,.054,0),(.124,.107,1.42),"log")
    for i in range(6):
        m.block((0,.126,(i-2.5)*.234),(1.41,.053,.207),"wood")
    for s in SIDES:
        for t in SIDES:
            first=len(m.verts)
            if far: m.pipe((s*.342,0,t*.34),(s*.342,.92,t*.34),.3,"armor",cap="steel",n=9)
            else: works.drum(m,s*.342,t*.34)
            for j in range(first,len(m.verts)):
                x,y,z=m.verts[j]
                m.verts[j]=(x,y+.14,z)


def spares(m,far):
    for j in range(3):
        x,y,z=.023*sin(j*7),.32*j,.026*cos(j*4)
        m.lathe((x,y,z),(x,y+.32,z),[(0,.428),(.17,.501),(.83,.501),(1,.428)],"tire",10 if far else 20)
        for t in (0,.32):
            m.pipe((x,y+t-.01,z),(x,y+t+.01,z),.263,"olive",cap="steel",n=12)
        if far: continue
        for i in range(24):
            a=i*pi/12
            m.block((x+.501*sin(a),y+.16,z+.501*cos(a)),(.079,.185,.035),"rubber",rot=rotation(0,i*15,18))


def section(m,far):
    # Three by four metre ridge tent. Reinforced gables and rolled window covers.
    outline=[(-1.5,0),(-1.48,1.85),(0,2.67),(1.48,1.85),(1.5,0)]
    m.sweep([[(x,y,z) for x,y in outline] for z in (-2,2)],"tarp")
    for s in SIDES:
        for x in (-1.49,1.49):
            m.bar((x,1.86,s*2),(0,2.69,s*2),.065,.065,"olive")
            m.pipe((x,1.82,s*2),(x*1.38,.02,s*2.4),.016,"rope",n=5)
        for z in (-1,1):
            m.block((s*1.496,1.23,z),(.047,.65,.92),"visor")
            m.pipe((s*1.51,1.6,z-.5),(s*1.51,1.6,z+.5),.067,"olive",n=7)
            if not far:
                for j in range(6):
                    m.block((s*1.53,1.23,z-.43+j*.17),(.013,.64,.018),"web")
        m.block((s*.681,1,-2.04),(.29,2,.147),"olive",rot=rotation(z=s*4))
    m.block((0,.98,-2.02),(1.16,1.96,.034),"night")
    m.pipe((-.79,2.02,-2.06),(.79,2.02,-2.06),.092,"olive",n=8)
    m.pipe((0,2.67,-2.15),(0,2.67,2.15),.053,"web",n=6)
    if far: return
    for z in (-1.6,-.8,0,.8,1.6):
        for s in SIDES:
            m.bar((s*1.51,1.85,z),(0,2.7,z),.046,.048,"web")


def kitchen(m,far):
    trailer(m,far)
    m.block((0,1.14,.59),(1.34,.78,1.87),"tarp",.066)
    m.hull([(.72,1.28,1.09,.04,0,-.86),(1.48,1.26,.86,.04,0,-.74)],"olive")
    for s in SIDES:
        for z in (.02,.64,1.22):
            x=s*.35
            m.pipe((x,1.5,z),(x,1.585,z),.265,"alloy",cap="steel",n=12)
            m.bar((x-.1,1.61,z),(x+.1,1.61,z),.04,.047,"coal")
        for z in (-.37,1.58): m.pipe((s*.661,1.42,z),(s*.661,2.33,z),.018,"steel",n=6)
        m.block((s*.685,1.12,.66),(.045,.44,1.71),"olive")
    m.pipe((0,1.36,-.61),(0,2.95,-.61),.111,"coal")
    m.pipe((0,2.95,-.61),(0,3.06,-.61),.186,"steel",.032)
    m.hull([(2.27,1.6,2.22,.049,0,.64),(2.46,1.44,2.09,.043,0,.64)],"tarp")
    m.pipe((0,1,-1.32),(0,1,-1.12),.39,"rubber",n=16)
    m.pipe((0,1,-1.38),(0,1,-1.31),.19,"olive",n=10)


def logs(m,far):
    rng=Random(57)
    for j in range(3):
        for i in range(5-j):
            y,z=.14+j*.252,(i-2+j*.5)*.29
            m.pipe((-1.7-rng.random()*.24,y,z),(1.7+rng.random()*.24,y,z),.145,"log",.126,"plank",n=7 if far else 12)
            if not far:
                for a in (-1.48,.6):
                    m.pipe((a,y,z),(a+.18,y+.17,z-.1),.061,"wood",.04,"plank",n=5)


def ammo(m,far):
    for i in range(3):
        for j in range(4-i//2):
            z,y=(i-1)*.45,.13+.273*j
            m.block((0,y,z),(1.74,.24,.418),"tarp" if i!=1 else "wood",.018)
            if not far:
                for s in SIDES:
                    m.block((s*.65,y,z),(.086,.269,.451),"web")
                    m.block((s*.875,y,z),(.022,.061,.214),"steel")
    m.block((0,1.1,0),(.52,.021,.23),"cream")


def models():
    kit=FieldModel("Bivouac",ATLAS)
    kit.parts.clear()
    for name,make in (("Shelter",shelter),("Net",lambda m,f:fly(m,f,True)),("Awning",lambda m,f:fly(m,f,False)),
                      ("Briefing",lambda m,f:fly(m,f,True,small=True)),("MapTable",desk),("Boards",boards),("Lamp",mast),("Sacks",bags),("Refuse",scrap),("Hearth",lunch),
                      ("Drums",drums),("Spares",spares),("Tarp",tarp),("Section",section),("Kitchen",kitchen),("Logs",logs),("Ammo",ammo),
                      ("Power",power),("Pallet",lambda m,f:works.stores(m,0,0)),("Tea",tea),("Fuel",fuel),("Laundry",laundry)):
        for far in (False,True):
            m=FieldModel("Bivouac_"+name+("_LOD1" if far else ""),ATLAS)
            if not far: m._detail=m
            make(m,far)
            kit.parts.append(m)
    for close,distant in zip(kit.parts[::2],kit.parts[1::2],strict=True):
        assert distant.name==close.name+"_LOD1" and 0<len(distant.faces)<=len(close.faces)
    yield kit
