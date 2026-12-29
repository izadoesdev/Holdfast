"""The market street. All dimensions use the same wall planes as district.Shell."""
from math import atan2, cos, degrees, hypot, pi, sin

from mathutils import Vector

import landmarks
from district import canvas, chimney_soot, flowers, roof_shade, salt_flue
from interior import UPPER
from mesh import rotation
from parish import cross_walls


def _flues(m, p, y, peak, count):
    # The smoke point is the middle pot (right of centre for an even count).
    pitch = .27
    first = p.flue["x"]-pitch*(count//2)
    x = first+pitch*(count-1)/2
    z, top = p.flue["y"], peak-.35
    width = pitch*count+.13
    m.block((x, (y+top)/2, z), (width, top-y, .43), "brick")
    m.block((x, top-.18, z), (width+.06, .08, .49), "brick")
    tenement=p.name=="Tenement"
    m.block((x, top, z), (width+.115, .12, .55), "alloy" if tenement else "crete")
    if tenement:
        chimney_soot(m,x,z,width,.43,top-.06)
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
    if damaged and low[0]-high[0]<1:
        # The high hip overhangs the wall. Seat its rafters on the remaining wall plates.
        x,y,z = low
        m.block((-x+.21,y+.09,0),(.33,.26,2*z-.39),"timber")
        m.block((0,y+.09,z-.21),(2*x-.36,.26,.33),"timber")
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


def pier(p, s, t):
    if p.name=="TownHall":
        return s*(p.x-.128), t*(p.z-.128), .405
    return s*(p.x-.115), t*(p.z-.115), .37


def _tenement(m, p, damaged, upstairs):
    lo,hi = (p.split,p.top) if upstairs else (.32,p.split)
    _cornice(m,p,hi-.135,"crete",damaged)
    if upstairs and not p.salt:
        # Tooth the infill of a former landing window into the painted end.
        w,h=m.atlas.sizes["brick"]
        x=p.x+.006
        for row in range(16):
            y=3.82+row*h/36
            a=(9+row%2*.5+(row in (0,1,13,15)))/26
            b=(15+row%2*.5-(row in (0,2,3,4,14,15)))/26
            v=(27-row)/36
            k=len(m.verts)
            uv=[(a,v),(a,v-1/36),(b,v-1/36),(b,v)]
            m.verts.extend((x,y+(v-t)*h,(u-.5)*w) for u,t in uv)
            m.face((k,k+1,k+2,k+3),"brick",uv)
        m.block((x,5.32,-.165),(.09,.116,1.69),"crete")
    for s in (-1,1):
        for t in (-1,1):
            if damaged and s>0 and t<0:
                continue
            x,z,w = pier(p,s,t)
            m.block((x,(lo+hi)/2,z),(w,hi-lo,w),"cream" if p.salt else "brick")
            m.block((x,hi-.33,z),(.42,.2,.42),"crete")
        if damaged and s>0:
            continue
        x = s*p.front
        if not upstairs:
            # Segmental soldier course over the street windows.
            for j in range(-4,5):
                a = j*.157
                m.block((x+sin(a)*1.08,1.62+cos(a)*1.08,-p.z-.047),
                        (.159,.195,.14),"cream" if j==0 else "lime" if p.salt else "brick",rot=rotation(z=-degrees(a)))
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
            m.block((.26*i,4.432,-p.z-.046),(.167,2.19,.151),"cream" if p.salt else "crete")


def _drapers(m, p, damaged, upstairs):
    f = -p.z
    salt = p.salt
    for side in (-1,1):
        if damaged and side>0:
            continue
        for bay in p.front_bays[1:]:
            u = side*bay
            if upstairs:
                m.block((u,5.463,f-.111),(1.594,.127,.36),"timber" if salt else "cream")
                for dx in (-.762,.762):
                    m.block((u+dx,4.705,f-.058),(.294,1.29,.102),"plank" if salt else "fabric")
            else:
                # Panelled stall risers. Only the shop has striped awnings.
                m.block((u,.814,f-.072),(1.81,.794,.155),"timber" if salt else "web")
                m.block((u,1.195,f-.137),(1.885,.101,.301),"wood")
                for dx in (-.897,.897):
                    m.block((u+dx,1.64,f-.051),(.113,2.435,.156),"log" if salt else "web")
                m.block((u,2.72,f-.069),(1.925,.227,.172),"log" if salt else "web")
    if salt and upstairs:
        landmarks.upper(m,p,damaged)
        return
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
        hung = not damaged or landmarks.sockets(m,(x-.903,x+.903),1.98,f,-.164)
        for j in (-1,1):
            cx = x+j*.903
            m.block((cx,1.667,f-.077),(.182,2.444,.196),"log" if salt else "web")
            m.block((cx,.723,f-.095),(.233,.54,.239),"timber")
            m.block((cx,2.54,f-.095),(.256,.159,.255),"wood")
            if hung:
                m.bar((cx,1.98,f-.142),(cx,2.497 if salt else 2.294,f-.96),.04,.043,"trim")
        m.block((x,.883,f-.091),(1.67,.866,.19),"brick" if salt else "web")
        m.block((x,1.209,f-.214),(1.707,.089,.456),"wood")
        if not hung:
            continue
        if salt:
            landmarks.shade(m,x,2.897,f-.097,1.96,.933,"straw" if s<0 else "fabric",.4)
            continue
        # Each stripe follows the same pitch and turns down over the roller.
        for i in range(-4,5):
            tile = "red" if i%2==0 else "cream"
            m.block((x+i*.211,2.607,f-.541),(.211,.053,1.125),tile,rot=rotation(-28))
            m.block((x+i*.211,2.277,f-1.026),(.211,.158,.047),tile)
        m.pipe((x-1,2.331,f-1.03),(x+1,2.331,f-1.03),.04,"alloy",n=6)
    if not upstairs:
        m.block((0,2.781,f-.114),(1.894,.346,.26),"timber" if salt else "web",.047,top="zinc")


def _drying_roof(m,p,damaged):
    # Keep ShotPath's sloping sides and torn corner below the flat drying court.
    x,z=p.x-.514,p.z-.504
    y=7.402
    _hip(m,(p.x+.24,p.top-.02,p.z+.25),(x,y-.122,z),"plaster",damaged)
    m.block((0,y-.062,0),(2*x+.11,.124,2*z+.11),"cream")
    for s in (-1,1):
        gap=1.96 if damaged and s<0 else 0
        for lift,depth,height,tile in ((.133,.182,.266,"plaster"),(.298,.219,.069,"cream")):
            m.block((-gap/2,y+lift,s*(z-.07)),(2*x-gap,height,depth),tile)
            m.block((-s*(x-.07),y+lift,gap/2),(depth,height,2*z-.34-gap),tile)
    _flues(m,p,y,p.height,3)
    # Four-way wind scoop. Each intake is recessed between the dividing fins.
    cx,cz=1.69,1.4
    m.block((cx,y+.19,cz),(1.03,.38,1.03),"brick",.044)
    m.block((cx,y+.581,cz),(.85,.426,.85),"trim")
    for side in (-1,1):
        for i in (-1,0,1):
            m.block((cx+.44*i,y+.579,cz+side*.446),(.087,.45,.11),"cream")
        m.block((cx+side*.446,y+.579,cz),(.11,.45,.087),"cream")
    m.block((cx,y+.835,cz),(1.12,.102,1.12),"plaster",.043,top="cream")
    if damaged:
        for i in range(9):
            m.block((1.42+.78*sin(5*i),y+.08,-1.58+.46*cos(7*i)),(.31,.16,.19),
                    "brick" if i%3 else "cream",.036,rotation(6,37*i,9))
        return
    # Dyed cloth hangs between wooden rails beside the dye pots.
    for t in (-1.71,.19):
        for a in (-1.98,.73):
            m.pipe((a,y,t),(a,y+.74,t),.047,"log",n=7)
        m.bar((-2.07,y+.705,t),(.82,y+.705,t),.067,.075,"wood")
    for i in range(3):
        canvas(m,[[(-1.83+.84*i+.676*u,y+.745-.155*sin(pi*j/10)+.014*cos(14*u+j*.25),
                    -1.71+.19*j) for u in (0,.25,.5,.75,1)] for j in range(11)],"fabric")
        landmarks.jar(m,1.35+.53*(i%2),y,-1.51+.52*i,.68-.078*i,"clay" if i else "bag")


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
    span = .62 if damaged else p.x+.12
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


def _gallery(m,p,damaged,upstairs):
    """A two-storey roadside khan. The right-hand bay falls with its wall."""
    z = -p.z-.814
    foot,head = (3.218,5.75) if upstairs else (.01,3.09)
    end = 1.25 if damaged else p.x
    for x in (-3.06,-1.139,1.139,3.06):
        if x>end:
            break
        m.block((x,(foot+head)/2,z),(.235,head-foot,.254),"plaster",.026)
        m.block((x,foot+.179,z),(.323,.36,.346),"brick" if x<0 else "crete",.028)
        m.block((x,head-.645,z),(.336,.118,.36),"cream",.021)
    for x,width in ((-2.1,1.72),(0,2.068),(2.1,1.72)):
        if x<=end:
            landmarks.arch(m,x,head-.683,z,width,.512,"plaster")
    cx,span = (end-p.x)/2,end+p.x
    m.block((cx,head-.041,z),(span,.116,.34),"cream")
    if upstairs:
        for x in (-3.06,-1.139,1.139,3.06):
            if x<=end:
                m.block((x,head-.056,z+.402),(.115,.115,.903),"log")
        m.block((cx,3.178,-p.z-.429),(span,.152,1),"crete")
        m.block((cx,3.167,z-.165),(span,.159,.064),"mosaic")
        m.block((cx,3.581,z),(span,.621,.139),"plaster")
        m.block((cx,3.907,z),(span,.087,.206),"timber")
    _cornice(m,p,head-.131,"plaster",damaged)


def rooftop(m,p,y):
    # The guest terrace keeps a clear path to the stair-head door.
    roof_shade(m,1.163,y,-.347,3.186,3.474,"fabric")
    m.block((1.189,y+.016,-.381),(2.671,.044,2.115),"rug")
    for i in range(3):
        landmarks.jar(m,-2.354+i*.55,y-.02,-1.957,.844-i*.113,"rust" if i<2 else "cream")


def _inn(m,p,damaged,upstairs):
    # Support the outer gallery on wall brackets, leaving the pavement clear.
    f = -p.z
    for side in (-1,1):
        if damaged and side>0:
            continue
        mid = (p.front_bays[1]+p.front_bays[2])/2
        for station in ((mid,p.x-.264) if p.salt else (mid,)):
            x=side*station
            if upstairs:
                m.block((x,4.455,f-.814),(.157,2.432,.17),"timber" if p.salt else "log")
                m.block((x,5.589,f-.44),(.14,.148,.927),"log")
                m.bar((x,5.112,f-.816),(x-side*.461,5.583,f-.816),.097,.121,"wood")
            else:
                m.block((x,2.636,f-.061),(.184,.817,.166),"timber")
                m.bar((x,2.329,f-.101),(x,2.979,f-.813),.144,.167,"log")
                m.block((x,2.947,f-.438),(.179,.153,.95),"timber")
        if not p.salt:
            a,b = p.back_bays
            low,high = (p.split,p.top) if upstairs else (.39,p.split)
            for d in (a+.71,b-.71,b+.71):
                m.block((side*d,(low+high)/2,p.z),(.136,high-low,.156),"timber")
            m.bar((side*(a+.71),low+.106,p.z),(side*(b-.71),high-.093,p.z),.124,.134,"log")
    if p.salt:
        return _gallery(m,p,damaged,upstairs)
    y0,y1 = (p.split,p.top) if upstairs else (.39,p.split)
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
    # Each row laps the next. Longer ones would stand up at the edge and throw a line of shade.
    rows = round(hypot(rise,x)/.57)
    # The braces lean from the foot of the king post up to the rafters, however long the house is.
    foot,lean = p.top+.12,.673
    reach = (ridge-.214-foot+lean*.139)/(lean+rise/x)
    for s in (-1,1):
        end = -.221 if damaged and s==1 else f
        for j in range(rows):
            t = (j+.5)/rows
            m.block((s*t*x,ridge-t*rise+.033,(b+end)/2),
                    (hypot(rise,x)/rows+.058,.117,b-end),"clay",rot=rotation(z=-s*(pitch+3)))
        m.block((s*(x-.029),p.top-.034,(b+end)/2),(.135,.176,b-end),"timber")
        # Thin gable ends keep the torn portion hollow.
        for z in (f+.099,b-.099):
            if damaged and s>0 and z<0:
                m.bar((0,ridge,z),(1.135,ridge-.9,z),.15,.15,"wood")
                continue
            m.hull([(p.top-.09,p.x,.145,0,s*p.x*.5,z),(ridge-.062,.02,.145,0,s*.01,z)],"plaster")
            m.bar((0,ridge,z),(s*x,p.top,z),.17,.266,"timber")
            m.bar((s*.139,foot,z),(s*reach,foot+lean*(reach-.139),z),.131,.21,"log")
        if damaged and s>0:
            for j,reach in enumerate((.45,.7,.28,.94)):
                z = f+.942+j*.79
                m.bar((0,ridge-.134,z),(s*reach*x,ridge-.134-reach*rise,z),.162,.146,"timber")
    for z in (f+.095,b-.095):
        m.block((0,7.041,z),(.177,2.675,.213),"timber")
        edge = 0 if damaged and z<0 else p.x
        m.block(((edge-p.x)/2,5.768,z),(edge+p.x,.166,.209),"wood")
    if damaged:
        m.block((0,ridge-.116,(f+b)/2),(.177,.225,b-f),"wood")
    m.pipe((0,ridge+.095,f-.056),(0,ridge+.095,b+.056),.136,"clay",n=8)
    _flues(m,p,6.622,p.height,2)


def trim(m,p,damaged):
    _FACADES[p.name](m,p,damaged,False)


def upper(m,p,damaged):
    _FACADES[p.name](m,p,damaged,True)


_FACADES = {"Tenement": _tenement, "Drapers": _drapers, "TownHall": _hall, "Inn": _inn}


def roof(m,p,damaged):
    if p.name=="Tenement":
        peak=7.187 if damaged else p.height
        if p.salt:
            x,z=p.flue["x"],p.flue["y"]
            salt_flue(m,x,z,p.deck,peak,True)
            # Bundled starter bars on the unfinished rear corner of the roof.
            m.block((-3.48,p.deck+.458,2.99),(.435,.916,.435),"crete",.037)
            for dx in (-.086,.086):
                for dz in (-.086,.086):
                    m.pipe((-3.48+dx,p.deck+.79,2.99+dz),(-3.48+dx*1.16,p.deck+1.48+dx,2.99+dz),.024,"rust",n=6)
            for h in (1.01,1.29):
                m.tube([(-3.48+u,p.deck+h,2.99+v) for u,v in
                        ((-.12,-.12),(.12,-.12),(.12,.12),(-.12,.12),(-.12,-.12))],.012,"alloy",5)
        else:
            x,z = _flues(m,p,6.037,peak,4)
        m.block((x,6.104,z),(1.45,.134,.694),"zinc")
        if not damaged:
            # Header tank above the corner closet, outside the four roof posts.
            x,z=2.39,-1.93
            for dx in (-.49,.49):
                m.block((x+dx,p.deck+.137,z),(.15,.274,1.51),"steel")
            m.lathe((x,p.deck+.26,z),(x,p.deck+1.499,z),
                    [(0,.584),(.06,.673),(.86,.673),(.98,.35),(1,.35)],"trim",16)
            for h in (.4,.71,1.024,1.288):
                m.pipe((x,p.deck+h,z),(x,p.deck+h+.049,z),.692,"steel",n=16)
            m.pipe((x,p.deck+1.494,z),(x,p.deck+1.57,z),.376,"zinc",n=14)
            m.tube([(x,p.deck+.47,z+.62),(x,p.deck+.47,z+.81),
                    (x+.13,p.deck+.47,z+.92),(x+.45,p.deck+.47,z+.92),
                    (x+.58,p.deck+.36,z+.92),(x+.58,p.deck,z+.92)],.045,"rust")
    elif p.name=="Drapers":
        if p.salt:
            _drying_roof(m,p,damaged)
            assert abs(max(v[1] for v in m.verts)-p.height)<.04
        else:
            _mansard(m,p,damaged)
    elif p.name=="TownHall":
        _clock(m,p,damaged)
    else:
        _inn_roof(m,p,damaged)


def balconies(m,p):
    """Near-only dressings move with the upper storey and leave with its railings."""
    f=-p.z
    if p.name=="Drapers":
        if p.salt:
            landmarks.fittings(m,p,p.split,p.top,True)
            return
        for s in (-1,1):
            flowers(m,s*p.front,4.032,f-.147,1.22)
    elif p.name=="Inn":
        if p.salt:
            landmarks.fittings(m,p,p.split,p.top+.129,False)
            # A newly fitted awning protects just one end of the guest gallery.
            landmarks.shade(m,-2.083,5.615,f-1.007,2.08,.763,"red",.23,.032)
            for x in (-3.064,-1.145):
                m.bar((x,4.885,f-.863),(x,5.383,f-1.774),.05,.047,"trim")
            return
        for x in (-2.11,2.11):
            m.block((x,3.879,f-1.004),(1.47,.233,.287),"wood",.024,top="log")
            for dx in (-.48,.48):
                m.block((x+dx,3.883,f-.987),(.064,.261,.355),"trim")
            flowers(m,x,3.996,f-1.027,1.398)
    elif p.name=="Tenement":
        if p.salt:
            landmarks.fittings(m,p,p.split,p.top,True)
        for s in (-1,1):
            x=s*p.front
            # Split shades over the street balconies. Leave a line of sight under the valance.
            if p.salt:
                landmarks.shade(m,x,5.654,f-.03,2.032,.943,"fabric" if s<0 else "straw",.275,.082 if s<0 else 0)
            else:
                for i in range(7):
                    u=x+(i-3)*.286
                    tile="cream" if i%2 else "fabric" if s<0 else "rug"
                    m.block((u,5.482,f-.485),(.285,.048,1.024),tile,rot=rotation(-13))
                    m.block((u,5.293,f-.973),(.284,.168,.038),tile)
            for dx in (-.951,.951):
                m.bar((x+dx,4.951,f-.08),(x+dx,5.35,f-.961),.043,.038,"steel")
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


def washhouse(m,fine,p):
    # The rear stair and meter banks occupy the blind strip between flats.
    z=p.z
    for s in (-1,1):
        x=s*.86
        m.block((x,1.12,z+.129),(.634,.927,.254),"trim",.042)
        for j in range(3):
            u=x+(j-1)*.201
            fine.pipe((u,1.15,z+.252),(u,1.15,z+.31),.079,"steel",cap="cream",n=9)
            fine.tube([(u,1.58,z+.171),(u,1.74,z+.171),(u-s*.271,2,z+.171),
                       (u-s*.271,2.68,z+.171),(u-s*.271,2.77,z)],.021,"rust")
        for j in range(2):
            a=s*(1.72+j*.732)
            m.hull([(.118,.549,.585,.046,a,z+.486),(.912,.668,.648,.061,a,z+.486)],"trim")
            m.block((a,.934,z+.486),(.709,.076,.69),"steel" if j else "zinc",.037)
            for d in (-.241,.241):
                fine.pipe((a+d-.046,.112,z+.651),(a+d+.046,.112,z+.651),.113,"night",n=8)
                fine.block((a+d,.744,z+.817),(.071,.061,.099),"steel")
    m.block((0,2.876,z+.572),(5.93,.105,1.29),"roof",rot=rotation(11))
    for a in (-2.82,-1.26,1.26,2.82):
        m.bar((a,2.22,z+.02),(a,2.708,z+1.12),.071,.067,"steel")
    for j in range(-9,10):
        fine.block((j*.302,2.946,z+.572),(.038,.041,1.29),"zinc",rot=rotation(11))


def detail(m,p):
    f = -p.z
    if p.name=="Tenement":
        if p.salt:
            landmarks.fittings(m,p,p.floor,p.split,False)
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
        salt=p.salt
        if salt:
            landmarks.fittings(m,p,p.floor,p.split,False)
        for s in (-1,1):
            x=s*p.front
            for i,tile in enumerate(("fabric","rug","cream","straw","red" if salt else "web")):
                a = x+(i-2)*.27
                m.block((a,.81,f-.193),(.215,.54,.053),"timber")
                m.pipe((a-.102,1.346,f-.283),(a+.102,1.346,f-.283),.099,tile,cap="wood",n=8)
        # Lengths of cloth hang from a sample rail below the workroom glass.
        for bay,count in zip(p.front_bays[1:],(4,3)):
            m.pipe((bay-.796,1.151,f-.289),(bay+.796,1.151,f-.289),.033,"wood",n=6)
            for i in range(count):
                u=bay+(i-1.5)*.375
                h=.531+.097*((i+count)%3)
                tile=("fabric","bag","rug","straw")[(i+count)%4]
                canvas(m,[[(u+dx,y,z) for dx in (-.163,.163)]
                          for y,z in ((1.012,f-.239),(1.196,f-.268),(1.166,f-.343),
                                      (h+.066,f-.316),(h,f-.332))],tile)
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
    elif p.salt:
        landmarks.fittings(m,p,p.floor,p.split,False)
        for s in (-1,1):
            landmarks.jar(m,s*2.682,.01,f-.364,.94,"rust")
            # Lanterns hang to either side of the door, clear of the glazing.
            x,z=s*1.139,f-1.091
            m.pipe((x,2.65,f-.891),(x,2.65,z),.035,"trim",n=6)
            m.lathe((x,1.965,z),(x,2.65,z),[(0,.063),(.18,.184),(.69,.162),(.836,.055),(1,.026)],"trim",6)
            m.pipe((x,2.124,z),(x,2.403,z),.188,"lamp",n=6)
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


def upstairs_flat(room,p,variant):
    """Bedroom and family table off the landing of the two shops."""
    cross_walls(room,p,-2.925,2.844)
    room.rug((-5.61,-1.322,-3.137,1.332),"rug" if p.salt else "fabric")
    room.bed((-5.41,-1.114,-4.094,.941),"+z" if variant else "-z","bag" if variant else "rug")
    room.cabinet((-3.642,.161,-3.065,1.221),1.784,"timber","wood")
    room.cabinet((-3.703,-1.074,-3.084,-.636),.54,"wood","plank")
    room.rug((3.143,-1.303,5.566,1.281),"fabric" if variant else "bag")
    room.sofa((4.683,-1.063,5.395,.87),"-x","rug" if variant else "fabric")
    room.table((3.523,-.562,4.296,.591),"timber","wood")
    for end in (-1,1):
        room.chair(3.88,end*.882,"-z" if end>0 else "+z")
    room.finish((3.741,-.593,4.061,.61),.766,"rug" if p.salt else "cream")
    for z in (-.307,.336):
        room.m.pipe((3.891,room.floor+.77,z),(3.891,room.floor+.803,z),.123,"cream",cap="bag",n=7)


def draper(room,p,level,variant):
    side = 1 if variant else -1
    x = side*1.29 if level else (1.559 if side>0 else -1.278)
    cloth = ("fabric","cream","rug","straw","canvas","rug")
    room.finish((x-.61,-1.46,x+.61,1.36),.018,"mosaic" if p.salt else cloth[variant*2])
    if level:
        upstairs_flat(room,p,variant)
        room.table((x-.225,-.16,x+.225,.824),"wood","plank")
        for j,tile in enumerate(cloth):
            z = -.071+.16*j
            room.m.pipe((x-.224,room.floor+.838,z),(x+.224,room.floor+.838,z),.078,tile,cap="wood",n=9)
        room.bed((-x-.428,-.84,-x+.428,1.10),"+z" if variant else "-z",cloth[2-variant*2])
        room.cabinet((-1.51,-1.34,-.92,-.927),.76,"wood","plank")
        return
    # Open the left return onto the diagonal approach to the counter.
    cross_walls(room,p,-2.924,front=-.44)
    cross_walls(room,p,3.022)
    # Folded stock on two ranks of open shelves facing a packing bench.
    room.cabinet((-3.614,-.574,-3.067,1.097),.566,"timber","plank")
    for v in (-.566,1.06):
        room.box(-3.61,.605,v,-3.08,1.63,v+.041,"wood")
    for row,h in enumerate((.606,1.117)):
        room.box(-3.598,h+.471,-.541,-3.091,h+.51,1.066,"plank")
        for i in range(4):
            v=-.502+.389*i
            room.box(-3.606,h,v,-3.114,h+.178+.073*((i+row)%3),v+.361,cloth[(i+variant+row)%6])
    room.table((-5.671,-.805,-4.913,1.018),"wood","plank")
    for i in range(4):
        v=-.61+i*.403
        room.m.pipe((-5.633,p.floor+.883,v),(-4.932,p.floor+.883,v),.122,cloth[i+variant],n=7,cap="bag")
    # A treadle machine and a separate cloth layout table.
    room.table((3.164,-.928,3.811,.465),"log","plank")
    room.chair(4.149,-.183,"-x")
    room.finish((3.171,-.27,3.806,.241),.766,cloth[variant+2])
    room.box(3.319,.77,-.634,3.619,.805,.053,"steel")
    room.box(3.38,.805,-.586,3.558,1.107,-.421,"trim")
    room.box(3.39,1.022,-.582,3.548,1.141,.016,"trim")
    room.box(3.423,.818,-.076,3.505,1.034,.017,"steel")
    room.table((5.061,-1.114,5.812,1.141),"timber","wood")
    room.finish((5.092,-.943,5.771,.79),.764,cloth[variant*2])
    room.m.pipe((5.092,p.floor+.853,.79),(5.771,p.floor+.853,.79),.091,cloth[variant*2],n=7,cap="bag")
    # Cutting bench with a length of unrolled cloth and a brass straightedge.
    room.table((x-.208,-.15,x+.208,.978),"wood","plank")
    room.finish((x-.197,-.095,x+.187,.478),.768,cloth[variant*2])
    room.box(x-.213,.769,.37,x+.213,.789,.412,"straw")
    for j,tile in enumerate(cloth[1:3]):
        v=.605+j*.21
        room.m.pipe((x-.201,room.floor+.853,v),(x+.201,room.floor+.853,v),.092,tile,n=7,cap="bag")
    x=-1.278 if side>0 else 1.559
    room.cabinet((x-.208,-.15,x+.208,.978),.469,"timber","wood")
    for i,tile in enumerate(cloth):
        z=-.055+i*.184
        room.m.pipe((x,room.floor+.509,z),(x+.046,room.floor+1.64+.12*(i%3),z),.092,tile,n=7,cap="cream")
        room.m.pipe((x+.021,room.floor+1.102,z),(x+.022,room.floor+1.153,z),.094,"bag",n=5)


def inn(room,p,level,variant):
    side = 1 if variant else -1
    if level:
        # A twin room for travellers and a double with a writing desk.
        cross_walls(room,p,-2.868,3.017)
        room.rug((-5.79,-1.276,-3.084,1.283),"mosaic" if p.salt else "fabric")
        for u in (-5.776,-3.967):
            room.bed((u,-1.013,u+.883,1.012),"+z" if variant else "-z","rug" if p.salt else "bag")
        room.cabinet((-4.77,.577,-4.128,1.053),.534,"wood","plank")
        room.rug((3.305,-1.375,5.976,1.31),"bag" if p.salt else "rug")
        room.bed((4.493,-.991,5.78,1.059),"-z" if variant else "+z","fabric")
        room.desk(3.449,-.549,variant)
        room.chair(3.974,-.51,"-x")
        room.cabinet((3.196,.398,3.759,1.25),1.657,"timber","wood")
        for s in (-1,1):
            x=s*1.38
            room.finish((x-.66,-1.3,x+.66,1.47),.019,"mosaic" if p.salt else "bag")
            if s<0 and variant:
                room.desk(x,.19,variant)
                room.chair(x,1.03,"-z")
            else:
                room.bed((x-.45,-.855,x+.45,1.19),"+z" if variant else "-z","rug" if side==s else "fabric")
                room.finish((x-.438,-.17,x+.438,.028),.556,"cream")
        room.cabinet((-1.51,-1.34,-.94,-.97),1.56,"timber","wood")
        return
    cross_walls(room,p,-2.948,front=-.44)
    cross_walls(room,p,2.854)
    # Cast-iron range with two lidded pots and a scrubbed prep bench.
    room.cabinet((-3.758,-.357,-3.113,1.131),.824,"brick","steel",False)
    for z,r in ((-.058,.183),(.434,.226),(.896,.149)):
        m,y = room.m,room.floor+.864
        m.pipe((-3.44,y,z),(-3.44,y+.024,z),r,"night",n=8)
        if z<.8:
            m.pipe((-3.44,y+.024,z),(-3.44,y+.224,z),r-.018,"alloy",cap="zinc",n=8)
            m.pipe((-3.44,y+.224,z),(-3.44,y+.279,z),.046,"log",n=5)
    room.table((-5.711,-.769,-4.969,1.12),"log","plank")
    room.finish((-5.649,-.69,-5.03,-.057),.766,"cream")
    for v in (.321,.79):
        room.m.pipe((-5.339,p.floor+.76,v),(-5.339,p.floor+.847,v),.183,"clay",cap="straw",n=7)
    # Long refectory table between two plank benches.
    room.table((3.984,-1.103,4.812,1.104),"log","wood")
    room.finish((4.241,-1.093,4.536,1.094),.766,"rug" if variant else "fabric")
    for s in (-1,1):
        u = 4.398+s*.764
        room.claim((u-.171,-.985,u+.171,.985),"bench")
        room.box(u-.17,.389,-.984,u+.17,.453,.984,"plank")
        for v in (-.849,.779):
            room.box(u-.138,0,v,u+.138,.389,v+.068,"log")
        for v in (-.694,0,.694):
            x = 4.398+s*.239
            room.m.pipe((x,p.floor+.768,v),(x,p.floor+.801,v),.134,"cream",n=7)
    x=side*1.65
    for z in (.302,.962):
        room.table((x-.225,z-.219,x+.225,z+.219),"wood","cream")
        room.m.pipe((x,room.floor+.76,z),(x,room.floor+.797,z),.127,"cream",cap="bag",n=7)
        room.claim((x-.287,z-.438,x+.287,z-.23),"bench")
        room.box(x-.287,0,z-.438,x+.287,.447,z-.23,"timber")
    x=-x
    room.cabinet((x-.225,-.15,x+.225,1.19),.947,"straw","cream",False)
    room.finish((x-.42,-1.43,x+.5,1.58),.018,"rug" if variant else "fabric")
    room.finish((x-.14,-.11,x+.158,1.156),.992,"rug")
    for i,tile in enumerate(("clay","glass","straw")):
        z=.148+i*.319
        room.m.lathe((x,room.floor+.994,z),(x,room.floor+1.334-.046*i,z),
                     [(0,.069),(.659,.071),(.771,.031),(1,.031)],tile,5,top="wood")


def furnish(m,p,level,room,variant):
    if p.name in ("Drapers","Inn"):
        room.strongpoint(level,variant,"heater" if level and not p.salt else "counter")
        return (inn if p.name=="Inn" else draper)(room,p,level,variant)
    if p.name=="TownHall":
        room.strongpoint(level,variant,"heater" if level else "counter")
        side = 1 if variant else -1
        x = side*1.74
        room.finish((x-.77,-1.47,x+.77,1.73),.018,"rug" if variant else "fabric")
        room.table((x-.38,-.65 if level or x>0 else -.12,x+.38,1.493),"wood","straw")
        for i in range(3):
            z=.03+i*.38
            room.finish((x-.18,z,x+.16,z+.23),.767,"cream")
        room.finish((x-.049,-.089,x+.05,1.464),.763,"fabric")
        for z in (.105,.571):
            room.chair(x+.64*side,z,"-x" if x>0 else "+x")
        room.files(-x,.72,variant)
        if level:
            room.desk(-x,-.38,variant)
            room.chair(-x-.55*side,-.42,"+x" if x>0 else "-x")
        else:
            room.table((-x-.38,-.104,-x+.38,.176),"timber",height=.442)
            room.box(-x-.38,.442,.132,-x+.38,.78,.176,"wood")
        return
    shift = .11*variant
    if level:
        room.masonry((.89,-1.77+shift,1.81,-1.24+shift),"heater")
        if p.salt:
            landmarks.flat(room,variant,level)
            return
        for side,tile in ((-1,"fabric" if variant else "rug"),(1,"bag" if variant else "fabric")):
            x=side*1.38
            if variant and side<0:
                room.table((-2.02,-1.51,-1.16,-.72),"wood","fabric")
                room.chair(-1.5,-.43,"-z")
                room.cabinet((-1.42,.31,-.87,1.57),1.74,"timber","wood")
                room.finish((-2.45,-.29,-1.48,1.82),.019,"rug")
                continue
            room.bed((x-.49,-.98,x+.49,1.14),"-z" if variant else "+z",tile)
            room.finish((x-.47,.39,x+.47,.53),.556,"rug" if variant else "bag")
            room.cabinet((x-.28,1.21,x+.28,1.68),.61,"wood","plank")
            m.pipe((x,UPPER+.65,1.43),(x,UPPER+.9,1.43),.04,"log",n=6)
            m.pipe((x,UPPER+.86,1.43),(x,UPPER+1.04,1.43),.146,"cream",tip=.079,n=8)
            room.finish((side*2.21-.30,-1.65,side*2.21+.30,1.72),.017,"fabric" if variant else "rug")
        if not variant:
            room.cabinet((-2.07,-1.7,-.91,-1.11),1.82,"wood","log")
            for x in (-1.58,-1.4):
                room.box(x,.81,-1.124,x+.028,1.12,-1.074,"straw")
    else:
        room.masonry((1.36,-1.24+shift,2.22,-.65+shift),"counter" if p.salt else "stove")
        if p.salt:
            landmarks.flat(room,variant,level)
            return
        if variant:
            room.sofa((-1.55,-1.2,-.84,.73),"-x","rug")
            room.finish((-2.39,-1.6,-.8,1.59),.018,"fabric")
            room.cabinet((-2.08,1.01,-.9,1.59),.75,"wood","plank")
            room.table((1.4,.16,2.21,1.33),"wood","cream")
            room.chair(1.83,1.62,"-z")
            for z in (.41,1.02):
                m.pipe((1.8,p.floor+.76,z),(1.8,p.floor+.789,z),.143,"fabric",n=9)
            return
        room.sofa((1.4,-.025,2.17,1.53),"-x","fabric")
        room.finish((.94,-.52,2.56,1.86),.018,"rug")
        m.block((1.9,p.floor+.56,1.13),(.22,.33,.37),"rug",.073,rotation(z=12))
        room.table((-2.08,-.84,-1.19,.54),"timber","fabric")
        room.chair(-1.61,-1.16,"+z")
        room.finish((-2.06,-.24,-1.21,-.025),.764,"plaster")
        for z in (-.49,.22):
            m.pipe((-1.65,p.floor+.76,z),(-1.65,p.floor+.787,z),.148,"cream",n=9)
            m.pipe((-1.37,p.floor+.76,z),(-1.37,p.floor+.9,z),.061,"bag",n=7,cap="log")
        room.cabinet((-2.14,.95,-.9,1.56),.86,"wood","cream")
        room.box(-1.89,.90,1.04,-1.24,.915,1.46,"alloy")
        room.box(-1.81,.915,1.1,-1.31,.924,1.41,"zinc")
        m.tube([(-1.56,p.floor+h,z) for h,z in ((.91,1.45),(1.14,1.45),(1.14,1.27),(1.1,1.27))],
               .025,"alloy",n=5)
        # The crockery shelf is against the partition, beyond the edge of the table.
        room.claim((-1.07,-.68,-.8,.61),"plate rack")
        for z in (-.68,.57):
            room.box(-1.07,.58,z,-.787,1.146,z+.04,"wood")
        for h in (.73,1.10):
            room.box(-1.07,h,-.68,-.79,h+.044,.61,"wood")
            for i,tile in enumerate(("cream","rust","cream","fabric")):
                z=-.49+i*.272
                m.pipe((-.938,p.floor+h+.044,z),(-.938,p.floor+h+.207,z),.081,tile,n=6,cap="log")
    return
