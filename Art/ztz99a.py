"""PLA ZTZ-99A, woodland digital finish with the twin long-range drums.

The roster uses 7.8 m from bow to stern, about 10 m gun forward, 3.70 m
over the skirts and a 2.35 m turret roof. The detachable drums overhang it.
Published dimensions differ on endpoints. Wheel stations, pitch and fittings
are visual estimates in the chosen envelope.

Dimensions, crew and running gear
https://www.themodellingnews.com/2022/02/preview-border-models-new-135th-scale.html
https://www.xinhuanet.com/mil/2016-02/29/c_128761263.htm
https://www.mod.gov.cn/gfbw/spbb_214126/mtbd/4870795.html
https://weibo.com/ttarticle/p/show?id=2309404145835955902352
https://www.moxing.net/BBS/forum.php?mod=viewthread&tid=73216
Front, profile, rear and roof
https://commons.wikimedia.org/wiki/File:ZTZ-99A_tank_front_20170902.jpg
https://commons.wikimedia.org/wiki/File:ZTZ-99A_MBT_20170716.jpg
https://www.mnd.gov.tw/File/41319#page=8
https://wx2.sinaimg.cn/mw690/890c263dly1fizojlwcikj21kw11yu0z.jpg
https://wx4.sinaimg.cn/mw690/890c263dly1fiu1pxrf6mj21kw11yqv7.jpg
https://n.sinaimg.cn/mil/transform/20160804/ff7a-fxutsmu9842908.jpg
Cupola, sights and cheek panels
https://wx4.sinaimg.cn/mw690/890c263dly1fiu1x5kr0lj21kw11y7wk.jpg
https://wx1.sinaimg.cn/mw690/890c263dly1fiu4v1zw24j21kw11yu0z.jpg
https://wx4.sinaimg.cn/mw690/890c263dly1fiu4wh0rtzj21kw11yu0z.jpg
https://www.gunsandammo.com/editorial/12-7mm-russian-and-chinese-50-caliber-machine-guns/247703
"""
from math import cos, sin, pi

from mathutils import Vector
from armour import Assembly, SIDES, across, breach, circle, debris, rotation, wheel


PIVOT = (0,1.595,-.32)
GUN = (0,1.926,-1.47)
TIP = (0,GUN[1],-6.1)
STATIONS = (-2.44,-1.56,-.52,.52,1.56,2.44)
GUARD = [(-3.9,.997),(-3.862,1.089),(-3.784,1.177),(-3.676,1.247),
         (-3.55,1.291),(-3.399,1.312),(-3.247,1.314)]
BINS = ((-3.29,-2.047,1.388),(-2.037,-.432,1.485),(-.422,1.715,1.526),
        (1.725,2.978,1.564),(2.988,3.9,1.564))


def skirt(p,s,a,b):
    # Five hanging bays between six wheels. Carry a real opening through each
    # bay, including the return on the inside of the skirt.
    mid = (a+b)/2
    rim = [(a,.52),(mid,.411),(b,.52),(b,1.238),(a,1.238)]
    hole = [(mid-.069,.731),(mid,.731),(mid+.069,.731),(mid+.069,.839),(mid-.069,.839)]
    for x,step in ((s*1.801,s),(s*1.837,-s)):
        base = len(p.verts)
        p.verts.extend((x,y,z) for z,y in rim+hole)
        for i in range(5):
            u,v = base+i,base+(i+1)%5
            p.face((u,v,v+5,u+5)[::step],"panel")
            if step==-s:
                p.face((u-10,u,v,v-10)[::s],"armor")
                p.face((u-5,u+5,v+5,v-5)[::-s],"armor")


def cast_wheel(p,s,r,w,teeth=0,*,steel=False):
    wheel(p,s,r,w,teeth,steel=steel)
    if teeth:
        return
    x,y,z = p.pivot
    # The cast ribs terminate at the dished rim, inside the rubber tyre.
    for a,b in circle(8,pi/8):
        p.bar((x+s*.383*w,y+a*r*.257,z+b*r*.257),
              (x+s*.363*w,y+a*r*.669,z+b*r*.669),.034,.029,"hub",.006)
    p.ring((x+s*.382*w,y,z),r*.715,.009,"hub",rotation(z=90),24)
    p.pipe((x+s*.456*w,y,z),(x+s*.48*w,y,z),r*.114,"hub",cap="armor",n=14)


def hull(m):
    p = m.body
    p.hull([(.456,2.133,6.53,.125,0,.136),(.612,2.296,7.045,.073,0,.138),
            (.985,2.336,7.692,.051,0,.036),(1.256,2.363,7.068,.038,0,.348),
            (1.498,2.364,5.408,.036,0,1.178)],"armor",top="hull")
    p.hull([(1.253,3.575,6.784,.05,0,.488),(1.338,3.586,6.741,.045,0,.51),
            (1.493,3.586,5.697,.047,0,1.036)],"hull")
    p.pipe((0,1.486,-.32),PIVOT,1.199,"alloy",n=48)
    # Two distinct runs of cheek-to-cheek tiles interrupt the glacis slope.
    across(p,-.965,.965,[(-3.268,1.203),(-2.682,1.302),(-2.682,1.375),(-3.211,1.286)],"armor")
    across(p,-.634,.634,[(-3.82,.972),(-3.157,1.208),(-3.157,1.285),(-3.82,1.034)],"armor")
    for z,y,count,depth,tilt in ((-3.51,1.17,6,.709,-23),(-2.992,1.352,9,.528,-11)):
        tilt = rotation(x=tilt)
        for i in range(count):
            x = (i-(count-1)*.5)*.216
            p.rounded((x,y,z),(.211,.108,depth),"panel",.006,tilt)
            for dx in (-.069,.069):
                p.stud(Vector((x,y,z))+tilt @ Vector((dx,.053,.077-depth/2)),tilt @ Vector((0,1,0)),.011)
    for s in SIDES:
        # The stepped sponson bins follow the rising rear deck.
        for a,b,top in BINS:
            p.hull([(1.251,.669,b-a,.018,s*1.472,(a+b)/2),
                    (top,.669,b-a,.018,s*1.472,(a+b)/2)],"hull")
        for a,b in zip(STATIONS,STATIONS[1:]):
            skirt(p,s,a+.005,b-.005)
        across(p,s*1.801,s*1.837,[(-3.78,1.087),(-2.923,.699),(-2.445,.519),
                                   (-2.445,1.238),(-3.573,1.238)],"hull")
        across(p,s*1.801,s*1.837,[(2.445,.519),(3.289,.866),(3.289,1.238),(2.445,1.238)],"hull")
        p.rounded((s*1.819,1.052,3.598),(.036,.372,.604),"panel",.006)
        p.rounded((s*1.479,1.062,3.796),(.658,.397,.208),"armor",.014)
        across(p,s*1.068,s*1.847,[(z+.012,y-.041) for z,y in GUARD]+GUARD[::-1],"hull")
        p.rounded((s*1.458,.91,-3.874),(.778,.191,.031),"hull",.008,rotation(x=-7))
    m.hit("Hull",(0,.986,-.917),(3.64,1.071,5.922))
    m.hit("Engine",(0,1.036,2.967),(3.575,1.057,1.859))
    m.tracks(gauge=1.49,stations=STATIONS,roller=.365,pitch=.186,teeth=13,
             links=85,lift=.337,stroke=.085,width=.58,rear_drive=True,wheel_builder=cast_wheel)


def applique(p, edge, crown, out, cols, rows=1):
    # Subdivide on the real wedge rather than drawing a flat grid through it.
    a,b = map(Vector,edge)
    c,d = map(Vector,crown)
    for i in range(cols):
        for j in range(rows):
            def at(u,v):
                t,h = (i+u)/cols,(j+v)/rows
                return a.lerp(b,t).lerp(c.lerp(d,t),h)
            face = [at(u,v) for u,v in ((.009,.008),(.991,.008),(.991,.992),(.009,.992))]
            axis = (face[1]-face[0]).cross(face[3]-face[0]).normalized()
            if axis.dot(out)>0:
                face.reverse()
            else:
                axis.negate()
            p.sweep([[q+axis*k for q in face] for k in (-.023,.019)],"hull",top="panel")
            for u in (.116,.884):
                p.stud(at(u,.769)+axis*.018,axis,.011,"armor")


def turret(m):
    p = m.joint("Turret",PIVOT)
    p.hull([(1.582,2.307,3.041,.576,0,.049),(1.852,2.539,3.475,.626,0,.052),
            (2.315,2.463,3.316,.477,0,.085)],"hull")
    p.rounded((0,2.318,.165),(2.275,.064,2.686),"panel",.019,cut=.23)
    for s in SIDES:
        # The shoulder extends diagonally aft from a broad, blunt three-tile nose.
        def shoulder(y,front,width,outer,back):
            points = [(.335,front),(width,front+.045),(outer,back),(outer,.192),(.335,.192)]
            return [(s*x,y,z) for x,z in points]
        foot = shoulder(1.626,-1.903,1.103,1.372,-.781)
        edge = shoulder(1.728,-2.004,1.149,1.475,-.858)
        brow = shoulder(2.082,-2.119,1.232,1.548,-.901)
        crown = shoulder(2.336,-1.252,1.121,1.434,-.633)
        p.sweep([row[::s] for row in (foot,edge,brow,crown)],"armor")
        applique(p,edge[:2],brow[:2],(0,0,-1),3)
        applique(p,brow[:2],crown[:2],(0,1,0),3,3)
        applique(p,edge[1:3],brow[1:3],(s,0,0),3)
        applique(p,brow[1:3],crown[1:3],(s,0,0),3)
        # Two rows of bolt-on flank panels enclose the open bustle.
        p.rounded((s*1.417,1.995,1.041),(.361,.713,2.577),"armor",.009)
        for j in range(7):
            z = -.058+.366*j
            for h in (1.825,2.183):
                p.rounded((s*1.601,h,z),(.054,.352,.361),"panel",.005)
                for d in SIDES:
                    p.stud((s*1.628,h+d*.139,z+.147),(s,0,0),.009)
    p.rounded((0,1.682,1.961),(2.664,.069,.76),"armor",.019)
    p.rounded((0,1.951,1.812),(2.487,.5,.236),"hull",.033)
    m.hit("Turret",(0,1.981,.106),(3.142,.759,4.367))
    cradle = m.joint("Cradle",GUN)
    cradle.rounded((0,1.964,-1.811),(.664,.68,.542),"armor",.081)
    cradle.lathe(GUN,(0,GUN[1],-2.214),[(.58,.27),(.743,.306),(.907,.24),(1,.159)],"canvas",24)
    for j in range(4):
        z = -2.046-j*.046
        cradle.ring((0,GUN[1],z),.284-j*.035,.015,"canvas",rotation(x=90),24)
    # Paired rectangular housings above the canvas mantlet follow elevation.
    cradle.rounded((0,2.267,-2.043),(.268,.269,.318),"armor",.022)
    cradle.rounded((0,2.286,-2.207),(.189,.155,.095),"hull",.019)
    for j in range(4):
        cradle.block((0,2.241+j*.029,-2.256),(.133,.008,.008),"trim")
    cradle.rounded((0,2.424,-2.041),(.331,.113,.276),"panel",.012)
    for s in SIDES:
        cradle.tube([(s*.176,2.278,-2.079),(s*.194,2.329,-1.994),
                      (s*.218,2.316,-1.848),(s*.213,2.264,-1.694)],.018,"rubber")
    barrel = m.joint("Emitter",TIP)
    barrel.lathe(GUN,TIP,[(0,.138),(.218,.138),(.236,.114),(.425,.109),(.434,.145),
                         (.579,.145),(.598,.101),(.965,.089),(.968,.093),(1,.09),
                         (1,.0625),(.952,.0625)],"hull",36,top="night")
    for z,r in ((-2.448,.142),(-2.772,.119),(-3.365,.116),(-3.514,.151),(-4.113,.151),
                (-4.272,.107),(-4.973,.105),(-5.628,.097),(-5.971,.096)):
        barrel.pipe((0,GUN[1],z+.012),(0,GUN[1],z-.012),r,"armor",n=28)
    barrel.rounded((0,GUN[1]+.109,-6.022),(.071,.061,.123),"armor",.009)
    barrel.pipe((0,GUN[1]+.116,-5.959),(0,GUN[1]+.116,-5.949),.021,"trim",cap="glass",n=14)
    barrel.ring((0,GUN[1],-6.092),.074,.008,"alloy",rotation(x=90),32)
    gun = m.joint("CoaxEmitter",(.377,1.948,-2.226))
    gun.rounded((.377,1.948,-2.11),(.123,.233,.123),"armor",.021)
    gun.pipe((.377,1.948,-2.052),gun.pivot,.026,"alloy",cap="night",n=14)


def nose(m):
    p = m.joint("Detail")
    # Driver's sliding lid and the two low vision blocks in front of it.
    p.hull([(1.341,.922,1.169,.107,0,-2.25),(1.485,.855,.918,.123,0,-2.179)],"armor")
    lid = m.joint("DriverHatch",(.29,1.503,-2.033))
    lid.pipe((0,1.47,-2.217),(0,1.529,-2.217),.334,"hull",n=32)
    lid.ring((0,1.521,-2.217),.33,.012,"weld")
    lid.rounded((.286,1.521,-2.034),(.144,.057,.293),"armor",.009)
    lid.handle((-.158,1.523,-2.143),.139,.038,.009)
    for x,w in ((-.139,.244),(.109,.201)):
        p.rounded((x,1.498,-2.599),(w,.122,.138),"hull",.009)
        p.block((x,1.502,-2.672),(w-.035,.072,.016),"glass",rot=rotation(x=8))
        p.block((x,1.56,-2.609),(w+.009,.016,.169),"armor",.008)
    for s in SIDES:
        # Different lenses on the white and blackout lamps.
        x = s*.839
        p.rounded((x,1.095,-3.501),(.408,.063,.563),"hull",.009,rotation(x=-7))
        p.rounded((x,1.198,-3.573),(.242,.201,.237),"armor",.024)
        p.rounded((x,1.207,-3.692),(.221,.176,.049),"trim",.019)
        if s>0:
            p.rounded((x,1.211,-3.721),(.191,.132,.029),"lamp",.023)
            for dx in (-.06,-.03,0,.03,.06):
                p.block((x+dx,1.211,-3.736),(.004,.104,.003),"silver")
        else:
            p.rounded((x,1.205,-3.744),(.226,.131,.079),"hull",.015)
            p.block((x,1.211,-3.786),(.128,.018,.009),"night")
            p.block((x,1.278,-3.761),(.239,.022,.129),"armor",.012,rotation(x=-11))
        p.handle((x,1.071,-3.691),.297,.257,.012,"hull",rotation(x=9))
        p.tube([(x,1.231,-3.475),(x,1.293,-3.414),(s*1.126,1.316,-3.381),
                (s*1.159,1.33,-3.245)],.013,"rubber")
        p.rounded((s*1.265,1.364,-3.308),(.227,.089,.129),"armor",.021)
        p.rounded((s*.779,1.413,-2.496),(.541,.05,.472),"hull",.011,rotation(x=-8))
        p.handle((s*.789,1.442,-2.392),.198,.053,.011)
        p.tube([(s*1.076,1.338,-3.181),(s*1.077,1.401,-2.719),
                (s*1.078,1.516,-1.689),(s*1.217,1.527,-1.264)],.013,"armor")
        for z,y in ((-2.799,1.414),(-2.053,1.483)):
            p.rounded((s*1.097,y,z),(.119,.047,.044),"hub",.006)
            p.stud((s*1.133,y+.019,z),r=.011)
        for offset,tile in ((-.043,"amber"),(.043,"glass")):
            a = s*(1.265+offset)
            p.pipe((a,1.365,-3.375),(a,1.365,-3.39),.035,"trim",cap=tile,n=16)
        for dx in (1.267,1.457,1.647):
            p.tube([(s*dx,y,z) for z,y in GUARD[1:-1]],.013,"panel")
        p.pipe((s*1.091,1.009,-3.893),(s*1.848,1.009,-3.893),.014,"armor")
        p.tube([(s*1.835,y,z) for z,y in GUARD],.012,"armor")
        for i in range(5):
            p.stud((s*(1.155+i*.149),1.009,-3.897),(0,.2,-1),.012)
        # Two lift points and the four broad spare shoes across the bow.
        a = s*.836
        p.bar((a,.948,-3.739),(a,.843,-3.796),.077,.072,"armor")
        p.ring((a,.839,-3.794),.064,.024,"armor",rotation(z=90),18)
        p.pipe((a-.061,.858,-3.769),(a+.061,.858,-3.769),.023,"steel")
        for i in range(2):
            a = s*(.166+.309*i)
            p.rounded((a,.854,-3.743),(.291,.194,.074),"alloy",.008,rotation(x=19))
            p.block((a,.852,-3.784),(.251,.148,.029),"rubber",.016,rotation(x=19))
            p.pipe((a-.158,.945,-3.788),(a+.158,.945,-3.788),.025,"steel",n=8)
            for d in SIDES:
                p.stud((a+d*.135,.929,-3.792),(0,0,-1),.013,"steel")
        for a,b,top in BINS:
            z = (a+b)/2
            p.rounded((s*1.478,top+.009,z),(.589,.023,b-a-.052),"panel",.007)
            for d in SIDES:
                q = z+d*(b-a-.222)/2
                p.pipe((s*1.766,top+.017,q-.056),(s*1.766,top+.017,q+.056),.018,"armor",n=8)
                p.rounded((s*1.779,top-.036,q),(.076,.108,.061),"armor",.007)
                p.stud((s*1.816,top-.061,q),(s,0,0),.012,"steel")
            p.handle((s*1.303,top+.014,z),.135,.038,.009,"armor",rotation(y=90))
        for z in (*STATIONS,3.297):
            p.pipe((s*1.818,1.246,z-.079),(s*1.818,1.246,z+.079),.016,"steel",n=9)
            for d in SIDES:
                q = z+d*.034
                p.block((s*1.841,1.159,q),(.017,.183,.043),"hull")
                for y in (1.092,1.205):
                    p.stud((s*1.849,y,q),(s,0,0),.01)
        for a,b in zip(STATIONS,STATIONS[1:]):
            p.block((s*1.842,1.206,(a+b)/2),(.01,.055,b-a-.121),"hull")
            for t in (.11,.42,.67,.89):
                p.stud((s*1.847,1.208,a+(b-a)*t),(s,0,0),.009,"armor")


def tail(m):
    p = m.parts["Detail"]
    p.rounded((0,.842,3.805),(2.102,.184,.076),"armor",.018,rotation(x=32))
    p.pipe((-.889,.705,3.728),(.889,.705,3.728),.028,"alloy",n=10)
    # The long centre grille and shorter outboard grilles have a perforated
    # metal guard over recessed slats. Both side bins carry an exhaust port.
    for s in SIDES:
        for x,w in ((.554,1.092),(1.407,.467)):
            p.rounded((s*x,1.132,3.93),(w,.328,.128),"armor",.009)
            p.block((s*x,1.132,3.998),(w-.039,.286,.012),"night")
            for j in range(6):
                p.block((s*x,1.02+j*.045,4.007),(w-.045,.021,.036),"alloy",rot=rotation(x=29))
            for j in range(1,int((w-.08)/.043)+1):
                u = s*(x-w*.5+.023+j*.043)
                for d in SIDES:
                    p.bar((u-.031*d,1.001,4.028),(u+.031*d,1.264,4.028),.005,.006,"armor")
        p.rounded((s*1.801,1.345,2.793),(.073,.193,.263),"alloy",.027)
        p.rounded((s*1.835,1.345,2.793),(.028,.149,.213),"night",.018)
        p.rounded((s*1.531,1.465,3.9),(.281,.105,.051),"armor",.016)
        for j,tile in enumerate(("red","amber","red")):
            a = s*(1.449+.082*j)
            p.pipe((a,1.465,3.912),(a,1.465,3.946),.035,"trim",cap=tile,n=16)
        a = s*.988
        p.bar((a,.679,3.638),(a,.762,3.824),.079,.114,"hull")
        p.ring((a,.76,3.875),.066,.029,"hull",rotation(z=90),16)
        p.pipe((a-.08,.766,3.868),(a+.08,.766,3.868),.026,"steel")
        p.tube([(a-.069,.766,3.868),(a-.074,.663,3.903),(a,.641,3.908),
                (a+.074,.663,3.903),(a+.069,.766,3.868)],.018,"alloy",8)
        p.rounded((s*.527,.858,3.884),(.119,.076,.133),"hub",.011)
        p.pipe((s*.527,.859,3.93),(s*.527,.859,3.973),.037,"armor",cap="coal",n=14)
        for j in range(6):
            p.stud((s*(.064+j*.144),.863,3.846),(0,-.17,1),.012)
        p.bar((s*.891,.587,3.561),(s*.893,.894,3.846),.051,.07,"armor")
        for j in range(2):
            x = s*(.291+.58*j)
            p.rounded((x,1.521,3.196),(.559,.056,1.289),"armor",.013)
            p.block((x,1.553,3.195),(.5,.015,1.207),"night")
            for i in range(23):
                p.block((x,1.57,2.63+i*.051),(.5,.016,.031),"alloy",rot=rotation(x=24))
            for d in SIDES:
                p.pipe((x+d*.126,1.591,2.601),(x+d*.126,1.591,3.787),.007,"steel",n=6)
            p.rounded((x,1.513,2.252),(.548,.042,.549),"panel",.009,top="grip")
            for d in SIDES:
                p.stud((x+.227*d,1.535,2.468),r=.012)
        p.pipe((s*1.481,1.559,3.415),(s*1.481,1.61,3.415),.132,"armor",cap="hub",n=18)
        p.handle((s*1.481,1.604,3.415),.129,.032,.01)
        # Keep detachable drums outside VehicleLayout's fixed chassis bounds.
        p.pipe((s*.106,1.724,4.217),(s*1.02,1.724,4.217),.297,"hull",n=36)
        for x in (.202,.433,.731,.931):
            p.ring((s*x,1.724,4.217),.298,.012,"armor",rotation(z=90))
        for x in (.219,.911):
            a = s*x
            p.bar((a,1.36,3.858),(a,1.441,4.314),.059,.064,"armor")
            p.bar((a,1.542,3.875),(a,1.421,4.068),.059,.061,"hull")
            p.lathe((a-.017,1.724,4.217),(a+.017,1.724,4.217),
                    [(0,.299),(.25,.306),(1,.306)],"hub",32)
            p.stud((a,1.411,4.301),(0,-1,0),.014,"steel")
        p.ring((s*1.018,1.724,4.217),.287,.014,"armor",rotation(z=90))
        p.pipe((s*1.016,1.809,4.047),(s*1.044,1.809,4.047),.041,"hub",cap="alloy",n=12)
        p.tube([(s*.093,1.75,4.014),(s*.058,1.721,3.976),(s*.065,1.639,3.818),
                (s*.137,1.592,3.744)],.017,"rubber")


def registration(p,s):
    # TJ119 on the photographed parade vehicle. Thin, closed stencils use
    # the padded ink sample, including the bridge inside the 9.
    glyphs = {
        "T":[(-8,11),(-8,7),(-2,7),(-2,-11),(2,-11),(2,7),(8,7),(8,11)],
        "J":[(-7,0),(-7,-8),(-4,-11),(4,-11),(7,-8),(7,11),(2,11),(2,-6),(-2,-6),(-2,0)],
        "1":[(-2,-11),(3,-11),(3,11),(-1,11),(-5,7),(-5,2),(-2,5)],
        "9":[(-6,-5),(-7,-8),(-4,-11),(4,-11),(7,-8),(7,8),(4,11),(-4,11),
             (-7,8),(-7,0),(-4,-3),(1,-3),(1,1),(-2,1),(-2,7),(2,7),(2,-7),(-2,-7),(-2,-5)],
    }
    for i,letter in enumerate("TJ119"):
        contour = [(1.237-s*((i-2)*.247+.011*x+.0018*y),2.004+.011*y) for x,y in glyphs[letter]]
        across(p,s*1.629,s*1.632,contour[::-s],"ink")


def basket(p):
    p.rounded((0,2.067,1.951),(.731,.284,.069),"armor",.016)
    p.rounded((0,2.067,1.994),(.634,.21,.022),"hull",.008)
    p.pipe((-.347,1.959,1.999),(-.347,2.179,1.999),.021,"steel",n=8)
    p.handle((.235,2.067,2.003),.091,.028,.009,"armor",rotation(x=90))
    for j in range(6):
        y = 1.736+j*.116
        p.pipe((-1.601,y,2.342),(1.601,y,2.342),.011 if j<5 else .017,"armor",n=7)
    for s in SIDES:
        registration(p,s)
        for u in (.273,.934,1.263,1.582):
            x = s*u
            p.block((x,2.015,2.343),(.034,.642,.028),"armor")
            p.bar((x,1.706,2.344),(x,1.696,1.875),.035,.035,"armor")
            for h in (1.755,2.284):
                p.stud((x,h,2.357),(0,0,1),.012)
        p.rounded((s*.811,1.884,2.132),(.722,.343,.332),"olive",.036)
        for u in (.579,.992):
            x = s*u
            p.rounded((x,1.892,2.132),(.034,.371,.351),"web",.009)
            p.block((x,1.925,2.318),(.048,.053,.022),"steel",.004)
        p.handle((s*.811,2.052,2.128),.189,.042,.011,"web")
        # Rear deck access plates leave a channel for the ejection door.
        p.rounded((s*.535,2.344,1.175),(.893,.034,1.065),"hull",.009,top="grip")
        for x in (.141,.923):
            for z in (.693,1.632):
                p.stud((x*s,2.361,z),r=.012)
            p.pipe((s*x-.069,2.37,1.604),(s*x+.069,2.37,1.604),.016,"armor",n=9)
        p.handle((s*.628,2.349,1.201),.155,.052,.009)
        p.tube([(s*.413,2.36,.246),(s*.423,2.388,.482),(s*.28,2.391,.561),
                (s*.075,2.383,.658),(s*.065,2.386,1.197),(s*.113,2.367,1.485)],.016,"rubber")
        x,z = s*1.347,1.765
        p.lathe((x,2.33,z),(x,2.506,z),[(0,.079),(.4,.072),(.42,.049),(1,.032)],"armor",14)
        for j in range(5):
            p.pipe((x,2.453+j*.017,z),(x,2.463+j*.017,z),.039,"alloy",n=9)
        p.pipe((x,2.51,z),(x+.059*s,3.966,z+.217),.009,"trim",tip=.004,n=6)


def smoke(m,s):
    # Two paired rows and a single upper tube ahead of the stowage boxes.
    bank = m.joint("Smoke"+("L" if s<0 else "R"),(s*1.717,2.093,-.555))
    bank.rounded((s*1.416,1.979,-.534),(.197,.417,.661),"armor",.029)
    for col,row in ((0,0),(1,0),(0,1),(1,1),(0,2)):
        z = -.538+col*.25-row*.056
        a = Vector((s*1.47,1.796+.124*row,z))
        b = Vector((s*(1.747-.03*row),1.964+.129*row,z-.211))
        bank.pipe(a,b,.052,"hub",cap="trim",n=14)
        bank.pipe(a,a.lerp(b,.218),.065,"armor",n=14)
        bank.pipe(a.lerp(b,.885),b,.057,"alloy",cap="hub",n=14)
        bank.tube([b+Vector((s*.005,.005,-.015)),b+Vector((s*.054,-.032,0)),
                   b+Vector((s*.036,-.104,.029)),a.lerp(b,.71)+Vector((s*.05,-.015,.01))],.005,"steel",5)
        bank.stud(a.lerp(b,.204)+Vector((s*.056,0,0)),(s,0,0),.01,"steel")


def cupola(m):
    x,y,z = .644,2.920,-.582
    post = m.joint("RoofTurret",(x,2.349,.034))
    # Traverse about the hatch, with the pedestal leaning out from its rim.
    post.lathe((x,2.324,z+.145),(x,y-.071,z),[(0,.092),(.18,.091),(.22,.061),
               (.656,.061),(.736,.046),(1,.046)],"armor",18)
    post.pipe((x,y-.427,z+.010),(x,y-.157,z-.042),.036,"alloy",n=12)
    post.pipe((x,y-.165,z-.040),(x,y-.084,z-.056),.021,"steel",n=10)
    for s in SIDES:
        post.bar((x,y-.173,z),(x+s*.083,y+.022,z),.029,.058,"alloy")
        post.pipe((x+s*.051,y,z),(x+s*.117,y,z),.031,"steel",cap="armor",n=14)
    cradle = m.joint("RoofCradle",(x,y,z))
    cradle.rounded((x,y-.082,z),(.162,.099,.411),"armor",.009)
    cradle.bar((x,y-.088,z+.179),(x+.211,y-.169,z+.164),.023,.038,"steel")
    cradle.rounded((x+.2,y-.057,z+.023),(.181,.227,.332),"olive",.018)
    cradle.rounded((x+.2,y+.065,z+.023),(.196,.031,.346),"web",.007)
    cradle.handle((x+.204,y+.076,z+.029),.113,.032,.009,"alloy",rotation(y=90))
    for dz in (-.082,.124):
        cradle.block((x+.291,y-.06,z+dz),(.014,.232,.021),"web")
    for i in range(6):
        u = x+.059+i*.019
        h = y+.048+.019*sin(i*pi/5)
        cradle.pipe((u,h,z-.077),(u,h,z+.026),.009,"steel",n=6)
    qjc = m.joint("RoofEmitter",(x,y,z-1.106))
    qjc.rounded((x,y,z+.055),(.11,.137,.615),"alloy",.008)
    qjc.block((x,y+.078,z+.004),(.091,.027,.378),"steel",.008)
    qjc.block((x-.065,y+.006,z+.163),(.026,.039,.096),"trim",.008)
    qjc.pipe((x-.067,y+.006,z+.182),(x-.091,y+.079,z+.208),.009,"steel",n=8)
    qjc.pipe((x-.091,y+.079,z+.208),(x-.091,y+.112,z+.208),.014,"rubber",n=9)
    qjc.ring((x,y+.122,z+.098),.039,.009,"trim",rotation(x=90),16)
    qjc.pipe((x,y+.122,z+.089),(x,y+.122,z+.104),.032,"alloy",cap="glass",n=14)
    qjc.pipe((x,y,z-.229),qjc.pivot,.023,"steel",tip=.016,cap="night",n=14)
    qjc.pipe((x,y,z-.24),(x,y,z-.445),.041,"coal",tip=.034,n=14)
    qjc.pipe((x,y-.048,z-.236),(x,y-.048,z-.798),.014,"alloy",n=9)
    qjc.pipe((x,y,z-.767),(x,y,z-.839),.036,"trim",n=12)
    qjc.bar((x,y-.048,z-.787),(x,y+.085,z-.787),.033,.052,"alloy")
    qjc.ring((x,y+.093,z-.787),.022,.006,"alloy",rotation(x=90),12)
    qjc.lathe((x,y,z-.984),qjc.pivot,[(0,.028),(.511,.024),(.939,.036),
              (1,.035),(1,.022),(.71,.015)],"alloy",16,top="night")
    for s in SIDES:
        qjc.bar((x,y,z+.324),(x+s*.091,y,z+.416),.028,.028,"steel")
        qjc.pipe((x+s*.091,y-.063,z+.416),(x+s*.091,y+.059,z+.416),.019,"rubber",n=10)
    qjc.pipe((x+.05,y,z+.365),(x+.078,y,z+.365),.061,"trim",cap="steel",n=18)
    qjc.tube([(x-.091,y+.042,z+.407),(x-.101,y+.022,z+.342),
              (x-.087,y-.04,z+.271),(x-.051,y-.037,z+.228)],.005,"rubber",5)


def roof(m):
    p = m.joint("Turret_Detail",PIVOT)
    basket(p)
    for s,label in zip(SIDES,("Gunner","Commander")):
        x,z = s*.644,.034
        p.pipe((x,2.335,z),(x,2.429,z),.399,"armor",n=36)
        p.ring((x,2.416,z),.397,.017,"hub")
        for a,b in circle(12):
            p.stud((x+.375*a,2.429,z+.375*b),r=.011)
        for i in range(-2,3):
            angle = i*.573
            a,b = x+.378*sin(angle),z-.378*cos(angle)
            rot = rotation(y=-angle*180/pi)
            p.block((a,2.439,b),(.166,.072,.097),"hub",.006,rot,front="glass")
            p.block((a,2.483,b),(.183,.021,.114),"hull",.006,rot)
        lid = m.joint(label+"Hatch",(x,2.45,z+.308))
        lid.pipe((x,2.419,z),(x,2.465,z),.343,"hull",n=32)
        lid.ring((x,2.464,z),.313,.009,"weld")
        lid.pipe((x-.135,2.451,z+.312),(x+.135,2.451,z+.312),.034,"armor",cap="steel")
        lid.handle((x-.051*s,2.459,z-.165),.164,.041,.013)
        for d in SIDES:
            lid.rounded((x+.103*d,2.471,z+.196),(.045,.037,.239),"panel",.007)
        lid.pipe((x+.161*s,2.457,z),(x+.161*s,2.507,z),.058,"armor",cap="hub",n=16)
        smoke(m,s)
    # Gunner's box sight at left, rotating panorama to the right of the gun.
    p.rounded((-.762,2.424,-.844),(.596,.262,.527),"armor",.018)
    p.block((-.762,2.445,-1.111),(.541,.182,.047),"trim",.01)
    for d in SIDES:
        a = -.762+d*.12
        p.block((a,2.445,-1.131),(.219,.157,.028),"glass",rot=rotation(x=8))
        p.pipe((a,2.433,-1.143),(a,2.433,-1.171),.052,"alloy",cap="glass",n=16)
        p.pipe((-.762+.266*d,2.36,-1.138),(-.762+.266*d,2.533,-1.138),.019,"hub",n=10)
    p.rounded((-.762,2.566,-.855),(.628,.042,.596),"panel",.009)
    sight = m.joint("Sight",(.625,2.353,-.939))
    sight.lathe(sight.pivot,(.625,2.67,-.939),[(0,.214),(.19,.211),(.218,.178),
                 (.931,.178),(1,.166)],"hull",24)
    sight.rounded((.625,2.524,-1.104),(.18,.239,.062),"armor",.009)
    sight.block((.625,2.53,-1.14),(.132,.178,.017),"glass",rot=rotation(x=6))
    for a,b in circle(8):
        sight.stud((.625+.145*a,2.67,-.939+.145*b),r=.009)
    # The tall sensor head aft of the gunner is separate from the panorama.
    x,z = -1.264,.817
    p.lathe((x,2.329,z),(x,2.863,z),
            [(0,.228),(.16,.224),(.36,.162),(.52,.166),(.58,.216),(1,.214)],"armor",24)
    p.rounded((x,2.764,z-.189),(.304,.221,.102),"hull",.014)
    p.ring((x,2.641,z),.218,.014,"hub")
    for i in SIDES:
        for j in SIDES:
            p.block((x+i*.058,2.764+j*.042,z-.244),(.102,.068,.017),"glass",.008)
    p.pipe((1.002,2.343,1.037),(1.002,2.648,1.037),.031,"armor",n=12)
    p.rounded((1.002,2.675,1.037),(.102,.102,.069),"panel",.008)
    cupola(m)


def ztz99a():
    m = Assembly("ChinaTank",dict(hull="4d6044",armor="47593f",panel="526447",hub="3e503b",
                                  grip="495a40",weld="42543c",canvas="6a6b50",ink="e3dfc5"),
                 camo=("33453e","2c3431","ba9673"))
    hull(m)
    turret(m)
    nose(m)
    tail(m)
    roof(m)
    m.well = ((.644,2.429,.034),.301,("_Turret","_Turret_Detail"))
    for name,pivot in dict(Driver=(0,.891,-2.217),Gunner=(-.644,1.669,.034),
                           Commander=(.644,1.669,.034)).items():
        m.joint("Seat"+name,pivot)
    m.joint("TailLight",(1.555,1.465,3.91))
    breach(m,(.196,1.528,3.096),.57)
    debris(m,1.819,3.53)
    return m


def master():
    # Finish coordinates use Blender axes, with +Y towards the bow.
    ztz99a().build(broken=.8,dust=.37,service=.71,wear=[((s*.644,-.034,2.434),(2.1,2.1,6.)) for s in SIDES]+
                        [((0,2.217,1.51),(2.58,2.41,6.)),((-1.58,.65,1.408),(4.1,2.3,5.))],
                   fuel=[(s*1.481,-3.415,1.61) for s in SIDES],
                   exhaust=((1.832,-2.793,1.345),(4.,3.2,5.)),muzzle=-TIP[2])
