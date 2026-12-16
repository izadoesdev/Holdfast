"""The market street. All dimensions use the same wall planes as district.Shell."""
from math import atan2, cos, degrees, hypot, pi, sin
from random import Random

from mathutils import Vector

from district import canvas, flowers
from interior import Room, UPPER
from mesh import rotation


def _flues(m, p, y, peak, count):
    # The smoke point is the middle pot (right of centre for an even count).
    pitch = .27
    first = p.flue["x"]-pitch*(count//2)
    x = first+pitch*(count-1)/2
    z, top = p.flue["y"], peak-.35
    width = pitch*count+.13
    m.block((x, (y+top)/2, z), (width, top-y, .43), "brick")
    m.block((x, top-.18, z), (width+.06, .08, .49), "brick")
    m.block((x, top, z), (width+.115, .12, .55), "crete")
    for i in range(count):
        cx = first+i*pitch
        m.lathe((cx, top+.04, z), (cx, peak, z),
                [(0,.11), (.2,.117), (.28,.087), (.86,.085), (.88,.108), (1,.108), (1,.067), (.65,.067)],
                "clay", n=8, top="night", smooth=False)
    return x,z


def _cornice(m, p, y, tile, damaged, depth=.14, opening=0):
    # Return the moulding around all four corners, stopping at the broken bay.
    for side in (-1, 1):
        left, right = -p.x-depth, .95 if damaged and side < 0 else p.x+depth
        spans = ((left,-opening),(opening,right)) if opening and side < 0 else ((left,right),)
        for a,b in spans:
            m.block(((a+b)/2,y,side*(p.z+.45*depth)), (b-a,.115,1.1*depth),tile)
        start = -.32 if damaged and side > 0 else -p.z
        m.block((side*(p.x+.45*depth),y,(start+p.z)/2),(1.1*depth,.115,p.z-start),tile)


def _hip(m, low, high, tile, damaged):
    """Four separate roof skins. An exposed truss spans the missing corner."""
    def corners(ring):
        x,y,z = ring
        return [Vector((i*x,y,j*z)) for i,j in ((-1,-1),(1,-1),(1,1),(-1,1))]
    bottom, ridge = corners(low), corners(high)
    lip = Vector((0,.122,0))
    for i in range(4):
        a,b = bottom[i-1], bottom[i]
        c,d = ridge[i-1], ridge[i]
        # The front and right slope meet at corner 1.
        start = .4 if damaged and i==2 else 0
        end = .61 if damaged and i==1 else 1
        skin = [a.lerp(b,start), a.lerp(b,end), c.lerp(d,end), c.lerp(d,start)]
        m.sweep([skin, [q+lip for q in skin]],tile)
        if not damaged or i!=1:
            m.pipe(b+lip, d+lip, .065, "zinc", n=6)
        if start or end<1:
            for k,t in enumerate((.7,.84,.96) if i==1 else (.12,.28)):
                foot,head = a.lerp(b,t), c.lerp(d,t)
                m.bar(foot.lerp(head,(.04,.28,.57)[k]),head,.106,.104,"timber")
            m.bar(c,d,.17,.18,"wood")
    x,y,z = high
    m.block((0,y+.055,0),(2*x,.111,2*z),"zinc")


def _tenement(m, p, damaged, upstairs):
    lo,hi = (p.split,p.top) if upstairs else (.32,p.split)
    _cornice(m,p,hi-.135,"crete",damaged)
    for s in (-1,1):
        for t in (-1,1):
            if damaged and s>0 and t<0:
                continue
            x,z = s*(p.x-.115),t*(p.z-.115)
            m.block((x,(lo+hi)/2,z),(.37,hi-lo,.37),"brick")
            m.block((x,hi-.33,z),(.42,.2,.42),"crete")
        if damaged and s>0:
            continue
        x = s*p.front
        if not upstairs:
            # Segmental soldier course over the street windows.
            for j in range(-4,5):
                a = j*.157
                m.block((x+sin(a)*1.08,1.62+cos(a)*1.08,-p.z-.047),
                        (.159,.195,.14),"cream" if j==0 else "clay",rot=rotation(z=-degrees(a)))
            m.block((s*.86,1.46,-p.z-.077),(.25,2.17,.2),"crete")
            continue
        # Cantilevered bays with iron balusters and a weathered timber top rail.
        m.block((x,3.21,-p.z-.37),(2.15,.166,.92),"crete",.035,top="decking")
        m.block((x,4.016,-p.z-.789),(2.03,.072,.069),"wood")
        m.block((x,3.43,-p.z-.789),(2.03,.04,.042),"trim")
        for j in range(-5,6):
            m.block((x+j*.198,3.64,-p.z-.789),(.038,.715,.043),"alloy")
        for j in (-1,1):
            m.block((x+j*.99,4.016,-p.z-.39),(.058,.072,.8),"wood")
            m.block((x+j*.99,3.64,-p.z-.38),(.045,.712,.042),"trim")
    if not upstairs:
        m.block((0,2.671,-p.z-.233),(2.18,.213,.62),"crete",.055,top="zinc")
    else:
        # Vertical ribbing picks out the stair bay from the street.
        for i in (-1,0,1):
            m.block((.26*i,4.432,-p.z-.046),(.167,2.19,.151),"clay")


def _drapers(m, p, damaged, upstairs):
    f = -p.z
    _cornice(m,p,p.top-.07 if upstairs else 2.988,"timber",damaged)
    for s in (-1,1):
        if damaged and s>0:
            continue
        x = s*p.front
        if upstairs:
            m.block((x,5.46,f-.082),(1.445,.115,.268),"cream")
            m.block((x,3.907,f-.118),(1.305,.25,.255),"timber",.04,top="night")
            for j in (-1,1):
                m.block((x+j*.68,4.71,f-.048),(.159,1.327,.164),"cream")
            continue
        for j in (-1,1):
            cx = x+j*.903
            m.block((cx,1.667,f-.077),(.182,2.444,.196),"web")
            m.block((cx,.723,f-.095),(.233,.54,.239),"timber")
            m.block((cx,2.54,f-.095),(.256,.159,.255),"wood")
            m.bar((cx,1.98,f-.142),(cx,2.294,f-.96),.04,.043,"trim")
        m.block((x,.883,f-.091),(1.67,.866,.19),"web")
        m.block((x,1.209,f-.214),(1.707,.089,.456),"wood")
        # Each stripe follows the same pitch and turns down over the roller.
        for i in range(-4,5):
            tile = "red" if i%2==0 else "cream"
            m.block((x+i*.211,2.607,f-.541),(.211,.053,1.125),tile,rot=rotation(-28))
            m.block((x+i*.211,2.277,f-1.026),(.211,.158,.047),tile)
        m.pipe((x-1,2.331,f-1.03),(x+1,2.331,f-1.03),.04,"alloy",n=6)
    if not upstairs:
        m.block((0,2.781,f-.114),(1.894,.346,.26),"web",.047,top="zinc")


def _mansard(m,p,damaged):
    x,z = p.x+.24,p.z+.25
    _hip(m,(x,p.top-.02,z),(x-.754,7.18,z-.754),"roof",damaged)
    m.block((0,7.34,0),(2*x-1.398,.124,2*z-1.398),"zinc",.06)
    for i in range(-3,4):
        m.block((i*.71,7.412,0),(.038,.049,2*z-1.5),"alloy")
    for s in (-1,1):
        if damaged and s>0:
            continue
        cx = s*p.front
        m.block((cx,6.425,-z+.403),(1.117,.971,.916),"zinc")
        m.block((cx,6.462,-z-.069),(.81,.692,.056),"glass")
        m.block((cx,6.462,-z-.102),(.05,.702,.038),"cream")
        m.block((cx,6.462,-z-.102),(.815,.044,.038),"cream")
        m.hull([(6.89,1.128,1,0,cx,-z+.4),(7.245,.046,1,0,cx,-z+.4)],"cream")
        for j in (-1,1):
            m.block((cx+j*.32,7.083,-z+.413),(.771,.109,1.303),"roof",rot=rotation(z=-j*32))
    _flues(m,p,7.335,p.height,3)


def _hall(m,p,damaged,upstairs):
    # Columns sit either side of the sash bays and meet across the floor split.
    y0,y1 = (p.split,5.499) if upstairs else (.6,p.split)
    projection = .205
    for s in (-1,1):
        if not (damaged and s>0):
            for offset in (1.16,p.x-.43):
                x,z = s*offset,-p.z-.536
                m.pipe((x,y0,z),(x,y1,z),.154 if upstairs else .174,"cream",
                       tip=.139 if upstairs else .154,n=10)
                if upstairs:
                    m.lathe((x,5.281,z),(x,5.568,z),[(0,.137),(.18,.164),(.52,.159),(.78,.222),(1,.224)],"plaster",10)
                    m.block((x,5.57,z),(.54,.14,.54),"cream")
                else:
                    m.block((x,.356,z),(.534,.726,.534),"crete",.046,top="cream")
                    m.pipe((x,.711,z),(x,.867,z),.238,"plaster",tip=.174,n=10)
            m.block((s*1.01,(y0+y1)/2,-p.z-.059),(.307,y1-y0,.19),"plaster")
        for corner in (-1,1):
            if damaged and corner<0 and s>0:
                continue
            m.block((s*(p.x-.128),(y0+y1)/2,corner*(p.z-.128)),(.405,y1-y0,.405),"plaster")
    if upstairs:
        _cornice(m,p,5.579,"plaster",damaged,projection)
        end = 1.56 if damaged else p.x+.1
        m.block(((end-p.x-.1)/2,5.659,-p.z-.383),(p.x+.1+end,.19,.998),"plaster")
    else:
        # Stop the plinth one return short of each jamb so the stile can swing past.
        _cornice(m,p,.572,"plaster",damaged,projection,opening=p.door+projection)
        m.block((0,2.717,-p.z-.122),(1.761,.213,.316),"plaster",top="cream")


def _clock(m,p,damaged):
    _hip(m,(p.x+.243,p.top,p.z+.29),(2.46,6.883,.71),"roof",damaged)
    # A projecting stone pediment frames the clock face.
    z = -p.z-.62
    span = 1.43 if damaged else p.x+.12
    left = -p.x-.12
    h = 1.252/(p.x+.12)
    for a,b in ((left,0),(0,span)):
        ya,yb = p.top+1.26-abs(a)*h,p.top+1.26-abs(b)*h
        profile = ((a,p.top),(a,ya),(b,yb),(b,p.top))
        m.sweep([[Vector((x,y,depth)) for x,y in profile] for depth in (z-.153,z+.59)],"cream")
        m.bar((a,ya,z-.167),(b,yb,z-.167),.119,.18,"plaster")
    m.block(((left+span)/2,p.top+.05,z-.162),(span-left,.131,.228),"plaster")
    cy = p.top+.503
    m.pipe((0,cy,z-.13),(0,cy,z-.3),.47,"trim",cap="cream",n=20)
    for j in range(12):
        a = j*pi/6
        m.block((.366*sin(a),cy+.366*cos(a),z-.316),(.032,.098,.035),"night",rot=rotation(z=-j*30))
    for dx,dy in ((-.2,.105),(.096,.268)):
        m.bar((0,cy,z-.332),(dx,cy+dy,z-.332),.048,.045,"night")
    # Open belfry. The bell and arched cap are visible between eight posts.
    m.block((0,6.93,0),(1.88,.37,1.88),"plaster",.38)
    m.pipe((0,7.075,0),(0,7.243,0),1.057,"zinc",n=8,phase=pi/8)
    for j in range(8):
        x,z = .838*cos((j+.5)*pi/4),.838*sin((j+.5)*pi/4)
        m.block((x,7.834,z),(.133,1.213,.133),"cream",rot=rotation(y=-45*j))
    m.lathe((0,7.457,0),(0,8.409,0),[(0,.418),(.055,.424),(.24,.296),(.68,.228),(.85,.075),(1,.07)],"rust",10)
    m.pipe((0,8.38,0),(0,8.531,0),1.078,"plaster",n=8,phase=pi/8)
    m.lathe((0,8.503,0),(0,9.852,0),[(0,1.154),(.1,1.149),(.18,.97),(.48,.789),(.7,.644),(.93,.25),(1,.107)],
            "cargo",n=8,phase=pi/8,smooth=False)
    m.pipe((0,9.79,0),(0,p.height,0),.062,"alloy",tip=.021,n=6)
    m.bulb((0,10,0),(.151,.151,.151),"straw",8,4)


def _inn(m,p,damaged,upstairs):
    y0,y1 = (p.split,p.top) if upstairs else (.39,p.split)
    f = -p.z
    for s in (-1,1):
        # Braces in the blind strips, with a stud on either side of each window.
        for c in (-1,1):
            if damaged and s>0 and c<0:
                continue
            m.block((s*(p.x-.03),(y0+y1)/2,c*(p.z-.03)),(.24,y1-y0,.24),"timber")
            m.block((s*1.235,(y0+y1)/2,c*p.z),(.135,y1-y0,.15),"timber")
            m.block((s*p.x,(y0+y1)/2,c*.789),(.156,y1-y0,.138),"timber")
            m.bar((s*p.x,y0+.12,c*.78),(s*p.x,y1-.14,-c*.78),.122,.13,"log")
            if upstairs or c>0:
                m.bar((s*1.19,y0+.13,c*p.z),(0,y1-.1,c*p.z),.121,.149,"timber")
        if damaged and s>0:
            continue
        for d in (1.139,p.x-.3):
            x = s*d
            if upstairs:
                m.block((x,4.421,f-.814),(.129,2.637,.136),"log")
                m.bar((x,5.06,f-.814),(x+(.491 if d<2 else -.491)*s,5.621,f-.814),.118,.137,"timber")
            else:
                m.lathe((x,.16,f-.814),(x,3.09,f-.814),[(0,.163),(.21,.133),(.25,.09),
                        (.72,.09),(.766,.14),(.807,.105),(1,.126)],"log",8,smooth=False)
                m.block((x,.308,f-.814),(.344,.66,.357),"crete",.04)
                m.bar((x,2.321,f-.814),(x,3.039,f-.13),.117,.151,"timber")
    _cornice(m,p,y0+.393 if upstairs else y1-.218,"timber",damaged,.104)
    end = 1.25 if damaged else p.x
    cx,span = (end-p.x)/2,p.x+end
    if upstairs:
        m.block((cx,3.178,f-.429),(span,.152,1),"log",top="decking")
        m.block((cx,5.681,f-.814),(span,.149,.19),"timber")
        for y in (3.372,3.934):
            m.block((cx,y,f-.817),(span,.084,.107),"wood")
        for j in range(-3,1 if damaged else 3):
            for side in (-1,1):
                x=(j+.5)*p.x/3
                m.bar((x-side*.451,3.38,f-.821),(x+side*.451,3.921,f-.821),.066,.071,"log")
    else:
        m.block((cx,3.004,f-.814),(span,.181,.21),"timber")


def _inn_roof(m,p,damaged):
    # The front gable reaches over the full depth of the timber gallery.
    f,b = -p.z-1.112,p.z+.318
    ridge = 8.397
    x = p.x+.33
    rise = ridge-p.top
    pitch = degrees(atan2(rise,x))
    for s in (-1,1):
        end = -.221 if damaged and s==1 else f
        for j in range(8):
            t = (j+.5)/8
            m.block((s*t*x,ridge-t*rise+.033,(b+end)/2),
                    (hypot(rise,x)/8+.058,.117,b-end),"clay",rot=rotation(z=-s*(pitch+3)))
        m.block((s*(x-.029),p.top-.034,(b+end)/2),(.135,.176,b-end),"timber")
        # Thin gable ends keep the torn portion hollow.
        for z in (f+.099,b-.099):
            if damaged and s>0 and z<0:
                m.bar((0,ridge,z),(1.135,ridge-.9,z),.15,.15,"wood")
                continue
            m.hull([(p.top-.09,p.x,.145,0,s*p.x*.5,z),(ridge-.062,.02,.145,0,s*.01,z)],"plaster")
            m.bar((0,ridge,z),(s*x,p.top,z),.17,.266,"timber")
            m.bar((s*.139,p.top+.12,z),(s*1.731,6.941,z),.131,.21,"log")
        if damaged and s>0:
            for j,reach in enumerate((.45,.7,.28,.94)):
                z = f+.942+j*.79
                m.bar((0,ridge-.134,z),(s*reach*x,ridge-.134-reach*rise,z),.162,.146,"timber")
    for z in (f+.095,b-.095):
        m.block((0,7.041,z),(.177,2.675,.213),"timber")
        edge = 0 if damaged and z<0 else p.x
        m.block(((edge-p.x)/2,5.768,z),(edge+p.x,.166,.209),"wood")
    m.pipe((0,ridge+.095,f-.056),(0,ridge+.095,b+.056),.136,"clay",n=8)
    _flues(m,p,6.622,p.height,2)


def trim(m,p,damaged):
    _FACADES[p.name](m,p,damaged,False)


def upper(m,p,damaged):
    _FACADES[p.name](m,p,damaged,True)


_FACADES = {"Tenement": _tenement, "Drapers": _drapers, "TownHall": _hall, "Inn": _inn}


def roof(m,p,damaged):
    if p.name=="Tenement":
        x,z = _flues(m,p,6.037,7.187 if damaged else p.height,4)
        m.block((x,6.104,z),(1.45,.134,.694),"zinc")
    elif p.name=="Drapers":
        _mansard(m,p,damaged)
    elif p.name=="TownHall":
        _clock(m,p,damaged)
    else:
        _inn_roof(m,p,damaged)


def balconies(m,p):
    """Near-only dressings move with the upper storey and leave with its railings."""
    f=-p.z
    if p.name=="Drapers":
        for s in (-1,1):
            flowers(m,s*p.front,4.032,f-.147,1.22)
    elif p.name=="Inn":
        for x in (-2.11,2.11):
            m.block((x,3.879,f-1.004),(1.47,.233,.287),"wood",.024,top="log")
            for dx in (-.48,.48):
                m.block((x+dx,3.883,f-.987),(.064,.261,.355),"trim")
            flowers(m,x,3.996,f-1.027,1.398)
    elif p.name=="Tenement":
        for s in (-1,1):
            x=s*p.front
            # Laundry folds over the rail. Two drops straddle it, so the
            # cloth stays outside the room when the upper floor is cut away.
            washing = ((-.42,.596,.615,"rug"),(.308,.454,.467,"cream")) if s<0 else ((.4,.701,.536,"fabric"),)
            for dx,w,drop,tile in washing:
                rows=[]
                for i in range(11):
                    u=i/10
                    r=.022*sin(u*17+s)
                    a=x+dx+(u-.5)*w
                    foot=4.02-drop+.041*cos(6*u)+r
                    rows.append([(a,h,-p.z-z) for h,z in (
                        (foot+.14,.648+r),(4.04,.724),(4.058,.782),(4.052,.849),
                        (3.919,.88+.42*r),(foot,.929+r))])
                canvas(m,rows,tile)


def detail(m,p):
    f = -p.z
    if p.name=="Tenement":
        for s in (-1,1):
            for dx in (-.813,.813):
                x=s*p.front+dx
                m.bar((x,2.658,f-.02),(x,3.055,f-.735),.071,.086,"trim")
                m.block((x,2.773,f-.045),(.146,.417,.078),"alloy")
        # Two vertical banks of postboxes by the front step.
        for s in (-1,1):
            for row in range(4):
                x,y=1.344+.148*s,1.136+.177*row
                m.block((x,y,f-.074),(.28,.166,.173),"cargo",.014)
                m.block((x,y+.027,f-.168),(.194,.034,.018),"night")
    elif p.name=="Drapers":
        for s in (-1,1):
            x=s*p.front
            for i,tile in enumerate(("fabric","rug","cream","straw","web")):
                a = x+(i-2)*.27
                m.block((a,.81,f-.193),(.215,.54,.053),"timber")
                m.pipe((a-.102,1.346,f-.283),(a+.102,1.346,f-.283),.099,tile,cap="wood",n=8)
        # A pair of gilt shears on the fascia.
        for s in (-1,1):
            loop = [(-.244+.071*cos(i*pi/5),2.781+s*.058+.059*sin(i*pi/5),f-.269) for i in range(11)]
            m.tube(loop,.017,"straw",4)
            m.bar(loop[0],(.306,2.781-s*.102,f-.265),.046,.029,"straw")
    elif p.name=="TownHall":
        for s in (-1,1):
            x = s*.919
            m.block((x,1.786,f-.176),(.386,.537,.072),"alloy",.022)
            m.block((x,1.786,f-.22),(.337,.466,.026),"straw")
            for n in range(4):
                m.block((x,1.918-.08*n,f-.237),(.228 if n else .154,.029,.014),"timber")
    else:
        # Sign hangs across the pavement, with the same tankard on both faces.
        x,z=-2.88,f-.503
        m.pipe((x,2.61,f),(x,2.61,f-1.02),.041,"trim",n=6)
        m.bar((x,2.959,f),(x,2.61,f-.63),.047,.048,"alloy")
        for s in (-1,1):
            m.pipe((x,2.61,z+s*.265),(x,2.359,z+s*.265),.019,"trim",n=5)
        m.block((x,2.07,z),(.088,.664,.802),"log",.033)
        for s in (-1,1):
            cx=x+s*.063
            m.block((cx,2.08,z),(.044,.553,.689),"rug")
            m.block((cx+s*.026,2.065,z),(.024,.331,.214),"straw")
            m.block((cx+s*.026,2.246,z),(.031,.046,.257),"cream")
            m.tube([(cx+s*.029,2.082+.1*cos(i*pi/6),z+.099+.098*sin(i*pi/6)) for i in range(7)],.022,"straw",5)


def furnish(m,p,level):
    # Keep the outside circulation loop and central stair aisle free on both floors.
    x,z = p.x-1.435,p.z-1.46
    floor = UPPER if level else p.floor
    room = Room(m, [], level, floor, (-x,-z,x,z), (0,0), [((-.84,-z,.84,z),"aisle")])
    if p.name=="TownHall":
        if level:
            for s in (-1,1):
                for row in range(3):
                    cx,cz = s*1.58,(row-1)*.92
                    room.table((cx-.647,cz-.142,cx+.647,cz+.142),"plank",height=.451)
                    room.box(cx-.647,.453,cz+.099,cx+.647,.77,cz+.14,"timber")
        else:
            room.cabinet((.98,-1.28,1.6,1.28),.974,"wood","zinc")
            room.chair(1.98,.414,"-x")
            room.table((-2.19,-1.32,-.96,-.604))
            room.chair(-1.64,-.256,"-z")
            room.shelves((-2.215,1.175,-1.102,1.571),1.74,Random(942))
    elif p.name=="Drapers":
        room.cabinet((.934,-1.19,x-.061,1.19),.918,"timber","wood")
        room.table((-x,-1.17,-.941,.91),"plank")
        for j,tile in enumerate(("cream","rug","cargo","straw","fabric","canvas")):
            at = floor+.864
            m.pipe((-x+.079,at,.719-.312*j),(-1.017,at,.719-.312*j),.098,tile,n=8,cap="wood")
        if level:
            room.box(.932,.959,-.918,x-.066,.99,.946,"fabric")
        else:
            for i,tile in enumerate(("fabric","cream","rug")):
                room.box(1.051,.96+i*.087,-.945,1.602,1.046+i*.087,-.46,tile)
    elif level:
        for s in (-1,1):
            cx = s*1.397
            room.bed((cx-.45,-1.183,cx+.45,.85),"-z","rug" if s==1 else "fabric")
            room.cabinet((cx-.262,.955,cx+.262,1.36),.52,"timber","wood")
    elif p.name=="Inn":
        room.cabinet((.942,-1.292,1.572,1.296),.967,"log","wood")
        room.table((-1.83,-.59,-.967,.545),"plank")
        for s in (-1,1):
            room.chair(-1.403,s*.892,"-z" if s>0 else "+z")
        for i in range(4):
            m.pipe((1.422,floor+1.009,i*.198-.779),(1.422,floor+1.18,i*.198-.779),.055,"clay",cap="night",n=7)
    else:
        room.sofa((-2.12,-1.282,-1.381,.561),"+x")
        room.table((1.09,-.68,2.027,.778))
        room.chair(1.51,-1.024,"+z")
        room.chair(1.51,1.09,"-z")
        room.cabinet((-2.025,1.161,-1.093,1.604),1.324,"wood","plank")
