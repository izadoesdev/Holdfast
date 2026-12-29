"""Dongfeng Mengshi CSK181. Long-wheelbase 4x4 with the protected 12.7 mm fit.

The ten-seat carrier is listed at 5.65 x 2.38 x 2.125 m with a 4 m wheelbase.
These are the body dimensions, excluding aerials, mirrors and the optional
spare. Gauge, tyre section, crew positions and hinge offsets are estimates.
The garrison photo shows the bare mount. The roster specifies a shielded
gunner, so the shield is interpreted from a plated Mengshi installation.

Long-wheelbase specification and fielded armament
https://chejiahao.m.autohome.com.cn/info/2037554?from=pc&isfrom=m
https://www.janes.com/defence-intelligence-insights/defence-news/land/pla-hong-kong-garrison-receives-new-armoured-vehicles
Garrison front quarter, bow, side, rear and elevated view
https://www.litenews.hk/news/nuclear/PLAARMY/OPEN/20250622_171309.jpg
https://wx2.sinaimg.cn/mw690/008nGJ3Kly1hlxw83a8njj30u00kzq6h.jpg
https://wx1.sinaimg.cn/mw690/008nGJ3Kly1hlxw87sc3hj31400u0452.jpg
https://wx2.sinaimg.cn/mw690/008nGJ3Kly1hlxw88afa1j30m80godhd.jpg
https://commons.wikimedia.org/wiki/File:CSK181.jpg
https://wx4.sinaimg.cn/mw690/008nGJ3Kly1hlxw7pm2g5j31400u07cs.jpg
https://wx2.sinaimg.cn/mw690/008nGJ3Kly1hlxw81wmejj30u014042a.jpg
https://wx1.sinaimg.cn/mw690/008nGJ3Kly1hlxw7s1x7mj31hc0u0al1.jpg
https://www.sohu.com/a/433334804_120823584
Gun and shield references
https://k.sina.cn/article_7255901011_1b07c435300100mmll.html
https://weibo.com/ttarticle/p/show?id=2309405089320166883783
https://wx4.sinaimg.cn/mw690/008nGJ3Kly1hlxw7qnleoj30u00yijtt.jpg
"""
from math import cos, sin, pi

from mathutils import Vector
from armour import Assembly, SIDES, across, breach, circle, debris, rotation
from machines import studs


TRACK = .973
RADIUS = .525
HALF_WIDTH = .176
AXLES = (-2.,2.)
PIVOT = (0,2.185,-.231)
GUN = (0,2.617,-.574)
TIP = (0,GUN[1],-1.804)
FLANKS = tuple(zip(SIDES,"LR"))


def flank(p,s,rows,tile,thickness=.086,offset=0):
    """Horizontal sections of an armour plate wrapping the waist of the cab."""
    layers = []
    for y,a,b in rows:
        outer = 1.12+offset-(1.524-y)*.134 if y<1.524 else 1.12+offset-(y-1.524)*.271
        layers.append([(s*x,y,z) for x,z in ((outer-thickness,a),(outer,a),
                      (outer,b),(outer-thickness,b))][::s])
    p.sweep(layers,tile)


def tyre(p,centre,axis,spare=False):
    """The two axles and the spare share the same alternating off-road tread."""
    centre,axis = Vector(centre),Vector(axis)
    up = Vector((0,0,-1) if axis.y else (0,1,0))
    tangent = axis.cross(up)
    def at(x,y=0,z=0):
        return centre+axis*x+up*y+tangent*z
    def ring(x,r,t,tile):
        p.ring(at(x),r,t,tile,rotation() if axis.y else rotation(x=90) if spare else rotation(z=90),44)
    p.lathe(at(-HALF_WIDTH),at(HALF_WIDTH),[(0,.259),(.01,.381),(.067,.455),(.135,.493),
            (.2,.506),(.8,.506),(.865,.493),(.933,.455),(.99,.381),(1,.259)],"rubber",48)
    inner = [(.003,-.026),(.031,-.052),(.066,-.027),(.065,.024),(.029,.043),(.003,.025)]
    outer = [(.07,-.027),(.119,-.046),(.154,-.03),(.158,.028),(.112,.04),(.07,.022)]
    for i in range(30):
        for s in SIDES:
            for profile,shift in ((inner,0),(outer,.52)):
                angle = (i+s*.23+shift)*2*pi/30
                def lug(u,v,h):
                    r = RADIUS+h-max(0,u-.112)*.93
                    a = angle+v/RADIUS
                    return at(u*s,r*cos(a),r*sin(a))
                p.sweep([[lug(u,v,h) for u,v in profile[::s]] for h in (-.032,0)],"rubber")
    ring(.17,.393,.004,"rubber")
    ring(.176,.305,.006,"rubber")
    ring(.179,.27,.009,"hub")
    p.lathe(at(.109),at(.19),[(0,.268),(.765,.268),(.871,.247),(.844,.219),
            (.91,.158),(1,.123)],"hub",40)
    if spare:
        p.pipe(at(.188),at(.206),.123,"alloy",cap="coal",n=28)
        p.pipe(at(.199),at(.224),.042,"hub",n=8)
    else:
        p.pipe(at(.183),at(.202),.114,"hub",n=26)
        ring(.202,.09,.006,"hub")
        p.pipe(at(.201),at(.215),.052,"hub",n=12)
    for a,b in circle(6,pi/6):
        p.pipe(at(.172,.211*a,.211*b),at(.185,.211*a,.211*b),.039,"alloy",tip=.034,cap="night",n=12)
        p.stud(at(.202,.078*a,.078*b),axis,.012,"hub")
    for a,b in circle(10):
        p.pipe(at(.181,.148*a,.148*b),at(.192,.148*a,.148*b),.021,"alloy",n=10)
        p.stud(at(.19,.148*a,.148*b),axis,.015,"hub")


def running_gear(m,axles=AXLES):
    for k,s in enumerate(SIDES):
        x = s*TRACK
        tag = f"Wheel{k}0"
        wheel = m.joint(tag,(x,RADIUS,axles[0]))
        tyre(wheel,wheel.pivot,(s,0,0))
        for i,z in enumerate(axles[1:],1):
            m.copies.append((f"Wheel{k}{i}",tag,(x,RADIUS,z),0))
        for z in axles:
            m.body.pipe((s*.265,.582,z),(x,RADIUS,z),.084,"coal",n=12)
            for dz in SIDES:
                m.body.bar((s*.313,.436,z+dz*.23),(s*.9,.443,z),.069,.091,"hub",.014)
                m.body.bar((s*.373,.802,z+dz*.166),(s*.844,.681,z),.054,.067,"hub",.011)
            m.body.pipe((s*.704,.483,z),(s*.493,1.139,z),.055,"alloy",n=12)
            m.body.pipe((s*.607,.784,z),(s*.501,1.131,z),.08,"hub",n=16)
            m.body.pipe((s*.842,.42,z),(s*.843,.688,z),.062,"alloy",n=10)
            m.body.bar((s*.464,.612,z-.165),(s*.817,.573,z-.118),.04,.044,"alloy")
        m.hit("Track"+"LR"[k],(x,RADIUS,(axles[0]+axles[-1])/2),
              (2*HALF_WIDTH,RADIUS*2,axles[-1]-axles[0]+2*RADIUS))


def side_window(p,s,z,width,front=False,fixed=False):
    """Recessed side glazing with an angled front corner and sliding tracks."""
    def pane(tile,stand,margin):
        a,b = z-width/2+margin,z+width/2-margin
        low,high = 1.557+margin,1.979-margin
        sweep = .128 if front else .013
        flank(p,s,[(low,a+.013,b-.014),(low+.033,a,b),
                   (high-.027,a+sweep,b),(high,a+sweep+.025,b-.023)],tile,
              thickness=.035,offset=stand+(0 if fixed else .012))
    pane("hub",.039,0)
    pane("rubber",.047,.028)
    pane("glass",.055,.057)
    for y in (1.548,1.983):
        x = 1.12-(y-1.524)*.271+.067
        p.rounded((s*x,y,z),(.048,.039,width+.079),"trim",.008,rotation(z=s*15.16))
        for sign in SIDES:
            p.stud((s*(x+.019),y,z+sign*(width/2+.007)),(s,.2,0),.009,"alloy")
    p.bar((s*1.173,1.6,z+.127),(s*1.09,1.941,z+.127),.015,.014,"trim")


def doors(m,s,side,*,medical=False):
    p = m.parts["Detail"]
    rear_end = 1.016 if medical else 1.193
    for name,a,b in (("CabDoor",-1.084,-.122),("SideDoor",.212,rear_end)):
        front = name=="CabDoor"
        door = m.joint(name+side,(s*1.152,1.174,a))
        c = a+.208 if front else a
        flank(door,s,[(.729,a+.046,b-.061),(.803,a,b),(1.524,a,b),(2.026,c,b)],
              "panel",offset=.012)
        mid = (a+b)/2+(.038 if front else 0)
        if front or not medical:
            side_window(door,s,mid,.669 if front else .595,front=front)
        # Both hinges share a vertical axis despite the taper of the sill.
        for y in (.887,1.415):
            x = 1.132-(1.524-y)*.134
            door.rounded((s*(x+.015),y,a+.097),(.048,.088,.175),"armor",.009)
            door.bar((s*x,y,a+.145),(s*1.151,y,a),.043,.061,"hub",.01)
            door.pipe((s*1.152,y-.038,a),(s*1.152,y+.038,a),.031,"hub",n=12)
            for t in SIDES:
                h = y+t*.053
                p.bar((s*(x-.039),h,a-.052),(s*1.152,h,a),.031,.041,"armor",.006)
                p.pipe((s*1.152,h-.014,a),(s*1.152,h+.014,a),.026,"hub",n=12)
                door.stud((s*(x+.037),y,a+.11+t*.039),(s,0,0),.012,"hub")
        door.rounded((s*1.109,1.332,b-.208),(.036,.061,.165),"rubber",.012)
        door.handle((s*1.12,1.331,b-.207),.158,.038,.013,"trim",rotation(y=90,z=-s*90))
        door.pipe((s*1.091,1.266,b-.143),(s*1.124,1.266,b-.143),.021,"alloy",n=10)
        door.rounded((s*.978,1.113,mid),(.108,.441,.618),"canvas",.027)
        door.bar((s*.965,1.237,mid-.125),(s*.965,1.237,mid+.126),.05,.056,"hub")
        # Individual serrated boarding steps below the doors.
        for dz in SIDES:
            p.bar((s*.954,.655,mid+dz*.269),(s*1.154,.536,mid+dz*.269),.034,.039,"hub",.007)
        p.rounded((s*1.116,.536,mid),(.141,.039,.585),"hub",.009)
        for i in range(18):
            p.block((s*1.116,.559,mid+(i-8.5)*.031),(.128,.012,.014),"grip",.004)
        if front:
            door.rounded((s*1.141,1.443,a+.098),(.052,.131,.102),"hub",.013)
            door.tube([(s*x,y,a+.099) for x,y in ((1.126,1.451),(1.258,1.451),
                       (1.337,1.502),(1.337,1.767))],.017,"hub",9)
            door.rounded((s*1.335,1.746,a+.099),(.156,.292,.082),"trim",.028,rotation(y=-s*8))
            door.rounded((s*1.329,1.748,a+.143),(.131,.261,.016),"glass",.007,rotation(y=-s*8))
    if not medical:
        side_window(p,s,1.562,.498,fixed=True)
    for z in (.021,rear_end+.101):
        for y in (1.219,1.433):
            x = 1.12-(1.524-y)*.134
            p.rounded((s*x,y,z),(.051,.05,.044),"hub",.007)
            p.stud((s*(x+.025),y,z),(s,0,0),.011,"alloy")
        p.tube([(s*1.079,1.219,z),(s*1.14,1.219,z),(s*1.164,1.238,z),
                (s*1.185,1.412,z),(s*1.168,1.433,z),(s*1.109,1.433,z)],.013,"hub",8)


def windscreen(p,s):
    # Split laminated screen with a clipped outside corner and three rubbers.
    for inset,stand,tile in ((0,.011,"hub"),(.022,.022,"rubber"),(.04,.03,"glass")):
        a,b = .026+inset,.991-inset
        low,high = 1.55+inset,2.038-inset
        profile = [(a+.035,low),(a,low+.033),(a,high-.022),(a+.025,high),(b-.158,high),
                   (b-.054,high-.111),(b,low+.07),(b-.036,low)]
        p.sweep([[(s*x,y,-1.292+(y-1.522)*.456-d) for x,y in profile[::s]]
                 for d in (stand+.026,stand)],tile)
    x = s*.466
    p.pipe((x,1.584,-1.31),(x,1.584,-1.366),.027,"trim",n=10)
    p.bar((x,1.584,-1.36),(s*.552,1.746,-1.253),.014,.019,"trim")
    p.bar((s*.274,1.674,-1.283),(s*.816,1.817,-1.214),.019,.023,"rubber")
    p.bar((s*.332,1.696,-1.281),(s*.773,1.806,-1.224),.012,.018,"trim")
    p.pipe((s*.055,2.054,-1.054),(s*.842,2.054,-1.054),.022,"hub",n=12)
    p.rounded((s*.459,2.081,-1.157),(.834,.032,.268),"panel",.012,rotation(x=4),cut=.041)
    studs(p,(s*.067,2.07,-1.283),(s*.835,2.07,-1.283),6,.009,"hub")


def cab(m):
    p = m.body
    d = m.joint("Detail")
    p.hull([(.391,.689,5.117,.106,0,.007),(.621,.88,5.375,.057,0,.008)],"coal")
    p.hull([(.573,1.688,2.48,.102,0,-.02),(.708,2.021,2.549,.031,0,-.01)],"armor")
    p.block((0,.728,1.974),(1.546,.141,1.55),"armor",.071)
    p.hull([(.673,1.931,.181,.022,0,-1.245),(1.544,2.211,.189,.04,0,-1.248)],"hull")
    p.hull([(1.522,2.197,.156,.037,0,-1.214),(2.098,1.876,.146,.037,0,-.956)],"armor")
    # Leave a through-opening inside the roof ring.
    for start,end in ((-.958,-.606),(.144,2.765)):
        p.hull([(2.038,1.956,end-start,.024,0,(end+start)/2),
                (2.125,1.889,end-start,.041,0,(end+start)/2)],"hull")
    for s,side in FLANKS:
        p.block((s*.67,2.081,-.231),(.577,.087,.753),"hull",.006)
        flank(p,s,[(.662,-1.336,-1.095),(1.524,-1.335,-1.095),(2.082,-.98,-.879)],"hull")
        flank(p,s,[(.664,-.113,.202),(1.524,-.113,.202),(2.091,-.113,.202)],"hull")
        flank(p,s,[(.616,1.203,1.385),(1.226,1.203,1.473)],"hull")
        flank(p,s,[(1.226,1.203,2.735),(1.524,1.203,2.776),(2.069,1.203,2.718)],"hull")
        flank(p,s,[(.619,2.611,2.725),(1.226,2.516,2.735)],"hull")
        p.block((s*.932,.658,.011),(.19,.109,2.472),"armor",.018)
        p.block((s*.719,1.021,2.009),(.119,.531,1.293),"armor",.042)
        p.hull([(.65,.521,.19,.036,s*.716,2.661),(1.524,.665,.19,.021,s*.781,2.665),
                (2.076,.51,.154,.021,s*.699,2.634)],"armor")
        windscreen(d,s)
        doors(m,s,side)
        across(p,s*.776,s*1.19,[(1.382,.664),(1.432,.897),(1.648,1.143),
               (2.348,1.143),(2.584,.894),(2.668,.643),(2.718,1.255),(1.31,1.255)],"hull")
    p.block((0,2.008,2.653),(.963,.096,.177),"armor",.017)
    m.hit("Hull",(0,1.326,.024),(2.236,1.589,5.504))
    m.hit("Engine",(0,1.078,-2.033),(1.547,.947,1.246))


def rear(m):
    p = m.parts["Detail"]
    # Keep the centre of the roof free for the shield's sweep. Low tubular
    # rails and lashing eyes sit over the two inward-facing rows at the back.
    for s in SIDES:
        x=s*.741
        p.tube([(x,2.118,1.172),(x,2.226,1.197),(x,2.274,1.258),
                (x,2.274,2.495),(x,2.225,2.537),(x,2.113,2.537)],.018,"hub",10)
        for z in (1.197,1.628,2.08,2.537):
            p.rounded((x,2.132,z),(.113,.034,.106),"armor",.008)
            p.pipe((x,2.138,z),(x,2.272,z),.015,"hub",n=8)
            p.stud((s*.704,2.144,z),r=.012,tile="alloy")
        p.bar((x,2.199,1.199),(x,2.199,2.534),.022,.023,"hub")
    for z in (1.201,2.529):
        p.pipe((-.741,2.216,z),(.741,2.216,z),.017,"hub",n=10)
    for i in range(8):
        z=1.205+i*.189
        p.rounded((0,2.153,z),(1.491,.031,.061),"armor",.008)
    door = m.joint("DoorL",(.461,1.37,2.823))
    door.rounded((0,1.386,2.779),(.889,1.144,.086),"panel",.024,cut=.047)
    door.rounded((0,1.389,2.73),(.801,1.058,.027),"hub",.011,cut=.038)
    door.handle((-.353,.982,2.816),.164,.062,.013,"trim",rotation(z=90) @ rotation(x=90))
    # The tyre and its retaining spider travel with the single rear door.
    tyre(door,(-.067,1.595,3.035),(0,0,1),spare=True)
    door.pipe((-.067,1.595,2.819),(-.067,1.595,3.075),.11,"hub",n=20)
    for a,b in circle(3):
        door.bar((-.067,1.595,2.859),(-.067+.301*a,1.595+.301*b,2.821),.053,.046,"hub",.008)
    for y in (1.006,1.747):
        door.block((.382,y,2.835),(.164,.086,.048),"hub",.009)
        door.pipe((.461,y-.055,2.823),(.461,y+.055,2.823),.036,"armor",n=12)
        for t in SIDES:
            h = y+t*.076
            p.bar((.461,h,2.823),(.574,h,2.717),.039,.048,"hub",.009)
            p.pipe((.461,h-.018,2.823),(.461,h+.018,2.823),.031,"hub",n=12)
    for s in SIDES:
        p.rounded((s*.885,.949,2.754),(.263,.18,.055),"coal",.012)
        for i in range(3):
            x = s*(.802+i*.084)
            p.block((x,.949,2.789),(.074,.148,.029),("red","red","amber")[i],.008)
        for i in range(6):
            x = s*(.749+i*.054)
            p.tube([(x,y,z) for y,z in ((.837,2.742),(.876,2.826),(1.023,2.826),(1.059,2.743))],.009,"hub")
        p.rounded((s*.547,.834,2.759),(.129,.104,.104),"hub",.012)
        p.ring((s*.547,.823,2.84),.054,.014,"alloy",rotation(x=90),16)
        p.bar((s*.307,.669,2.616),(s*.307,.539,2.922),.042,.048,"hub")
        p.handle((s*.882,2.036,2.621),.153,.077,.015,"hub",rotation(x=36))
        p.rounded((s*.717,1.801,2.738),(.299,.301,.074),"hub",.014)
        p.block((s*.717,1.81,2.778),(.241,.235,.026),"rubber",.01)
        p.block((s*.717,1.813,2.795),(.206,.199,.013),"glass",.006)
    p.rounded((0,.54,2.886),(.715,.046,.176),"hub",.012)
    for i in range(19):
        p.block(((i-9)*.035,.565,2.886),(.019,.012,.147),"grip",.004)
    m.joint("TailLight",(.885,.949,2.809))
    m.joint("LoadingLight",(.97,.949,2.809))


def nose(m):
    p = m.body
    p.hull([(.616,.786,1.356,.095,0,-1.945),(1.135,1.025,1.457,.036,0,-1.986),
            (1.411,1.395,1.485,.052,0,-1.989)],"armor")
    p.hull([(1.246,1.973,1.488,.153,0,-1.943),(1.398,1.967,1.449,.145,0,-1.94),
            (1.562,1.934,.378,.057,0,-1.391)],"hull")
    p.hull([(.638,1.202,.157,.041,0,-2.714),(.706,1.665,.223,.037,0,-2.712),
            (.925,1.639,.226,.041,0,-2.71)],"armor")
    p.hull([(.934,1.666,.201,.019,0,-2.647),(1.416,1.34,.234,.017,0,-2.621)],"panel")
    d = m.parts["Detail"]
    d.hull([(.961,1.526,.072,.013,0,-2.728),(1.351,1.259,.072,.016,0,-2.727)],"coal")
    # The long trapezoidal inlet narrows towards the bonnet.
    for i in range(11):
        d.block((0,.977+i*.035,-2.765),(1.513-.024*i,.019,.044),"hub",.004,rotation(x=-18))
    bonnet = rotation(x=-8.55)
    d.rounded((0,1.494,-2.018),(1.438,.042,1.105),"panel",.013,bonnet,cut=.122)
    studs(d,(-.669,1.398,-2.729),(.669,1.398,-2.729),7,.015,"hub",(0,0,-1))
    d.rounded((0,.782,-2.822),(.581,.203,.145),"trim",.021)
    d.pipe((-.186,.78,-2.892),(.186,.78,-2.892),.071,"alloy",n=16)
    for i in range(17):
        d.ring(((i-8)*.018,.78,-2.892),.073,.008,"steel",rotation(z=90),14)
    for h in (.714,.846):
        d.pipe((-.199,h,-2.951),(.199,h,-2.951),.017,"silver",n=12)
    d.tube([(.039,.774,-2.964),(.216,.751,-2.983),(.403,.763,-2.969),
            (.498,.812,-2.877)],.012,"steel",8)
    for s in SIDES:
        across(p,s*.631,s*1.185,[(-2.488,.941),(-2.327,1.136),(-1.688,1.211),(-1.439,.973),
               (-1.353,.669),(-1.274,.669),(-1.26,1.532),(-2.479,1.352)],"hull")
        p.hull([(.96,.338,.299,.051,s*.958,-2.505),(1.36,.51,.359,.081,s*.934,-2.498)],"armor")
        d.rounded((s*.957,1.185,-2.663),(.335,.161,.076),"coal",.024,rotation(y=s*-18))
        d.bar((s*.804,.939,-2.764),(s*.668,1.384,-2.752),.055,.048,"armor",.008)
        for j in range(2):
            x,z = s*(.89+j*.144),-2.729+j*.042
            d.pipe((x,1.188,z+.079),(x,1.188,z),.068,"hub",cap="silver",n=20)
            d.pipe((x,1.188,z+.001),(x,1.188,z-.009),.049,"lamp",n=18)
            d.ring((x,1.188,z-.009),.049,.005,"steel",rotation(x=90),16)
        for y in (1.126,1.185,1.244):
            d.tube([(s*x,y,z) for x,z in ((.781,-2.671),(.801,-2.79),(1.128,-2.685),
                    (1.141,-2.571))],.011,"hub",7)
        d.block((s*.496,.781,-2.838),(.138,.118,.089),"hub",.019)
        d.ring((s*.496,.778,-2.911),.057,.014,"alloy",rotation(x=90),16)
        d.pipe((s*.219,.686,-2.95),(s*.219,.877,-2.95),.025,"steel",n=12)
        d.handle((s*.547,1.425,-2.492),.123,.05,.009,"hub",bonnet)
        d.pipe((s*.405,1.578,-1.457),(s*.595,1.578,-1.457),.025,"hub",n=10)
        d.rounded((s*.858,1.489,-1.766),(.111,.067,.183),"hub",.013,bonnet)
        d.bar((s*.811,1.419,-2.41),(s*.829,1.544,-1.434),.023,.019,"weld")
        for z in (-2.34,-1.634):
            y=1.352+(z+2.479)*.148
            d.rounded((s*1.187,y-.028,z),(.026,.105,.074),"armor",.008)
            d.pipe((s*1.193,y-.047,z-.044),(s*1.193,y-.047,z+.044),.015,"alloy")
            d.bar((s*1.203,y-.049,z),(s*1.212,y+.023,z-.047),.023,.027,"hub")
            d.stud((s*1.195,y+.007,z),(s,0,0),.012,"steel")
        d.rounded((s*1.186,1.332,-1.482),(.028,.068,.155),"hub",.008)
        d.block((s*1.203,1.332,-1.482),(.014,.043,.105),"amber",.005)
        d.pipe((s*1.083,1.377,-2.325),(s*1.189,1.628,-2.315),.018,"hub",n=8)
        d.rounded((s*1.184,1.647,-2.317),(.137,.142,.073),"hub",.019)
        d.rounded((s*1.184,1.649,-2.281),(.11,.113,.015),"glass",.006)
        d.pipe((s*1.081,1.354,-2.325),(s*1.081,1.398,-2.325),.048,"hub",n=12)


def station(m):
    p = m.joint("Turret",PIVOT)
    d = m.joint("Turret_Detail",PIVOT)
    # The lower flange covers the square roof cutout without capping the station.
    loops = ((.544,2.112),(.544,2.151),(.435,2.155),(.435,2.214),
             (.409,2.227),(.34,2.227),(.34,2.112))
    for r,y in loops:
        p.verts.extend((a*r,y,PIVOT[2]+b*r) for a,b in circle(48))
    for k in range(len(loops)):
        a,b = k*48,(k+1)%len(loops)*48
        for i in range(48):
            j = (i+1)%48
            p.face((a+i,b+i,b+j,a+j),"hub")
    for a,b in circle(20):
        d.stud((a*.481,2.15,PIVOT[2]+b*.481),r=.013,tile="hub")
    d.ring((0,2.186,PIVOT[2]),.437,.009,"alloy",n=40)
    d.rounded((0,2.333,-.622),(.789,.236,.038),"armor",.013)
    for s in SIDES:
        # Angled paired gun shields, shoulder returns and a central elevation slot.
        p.rounded((s*.249,2.576,-.628),(.274,.332,.029),"armor",.009,rotation(y=-s*7))
        across(p,s*.375,s*.404,[(-.617,2.239),(-.183,2.241),(.046,2.352),(.041,2.55),
               (-.149,2.71),(-.594,2.74)],"armor")
        d.bar((s*.143,2.197,-.538),(s*.344,2.317,-.608),.045,.041,"hub",.007)
        d.bar((s*.388,2.249,-.394),(s*.388,2.668,-.547),.038,.036,"hub",.006)
        d.bar((s*.237,2.197,-.23),(s*.39,2.355,-.117),.053,.043,"hub",.008)
        for y in (2.307,2.487,2.684):
            studs(d,(s*.415,y,-.601),(s*.415,y,-.143),4,.012,"hub",(s,0,0))
        for x in (.153,.338):
            for y in (2.465,2.695):
                d.stud((s*x,y,-.643+(x-.249)*.123),(0,0,-1),.012,"hub")
        d.handle((s*.401,2.488,-.178),.145,.044,.011,"hub",rotation(y=90,z=-s*90))
        d.bar((s*.087,2.261,-.607),(s*.09,GUN[1],GUN[2]),.029,.054,"alloy",.006)
    c = m.joint("Cradle",GUN)
    c.pipe((-.093,GUN[1],GUN[2]),(.093,GUN[1],GUN[2]),.052,"alloy",n=16)
    c.rounded((0,2.524,-.531),(.167,.046,.488),"alloy",.009)
    c.rounded((-.22,2.544,-.388),(.182,.198,.229),"olive",.019)
    c.rounded((-.22,2.644,-.388),(.193,.024,.25),"hub",.007)
    c.bar((-.079,2.522,-.423),(-.232,2.465,-.383),.031,.034,"alloy")
    for z in (-.459,-.326):
        c.block((-.316,2.54,z),(.011,.148,.012),"hub",.003)
    for i in range(7):
        x = -.22+i*.025
        y = 2.658+.022*sin(i*pi/6)
        c.pipe((x,y,-.383),(x,y,-.491),.01,"steel",tip=.005,n=8)
        c.pipe((x,y,-.42),(x,y,-.449),.012,"alloy",n=8)
    e = m.joint("Emitter",TIP)
    e.rounded((0,2.617,-.537),(.119,.141,.621),"alloy",.012)
    e.rounded((0,2.688,-.483),(.14,.035,.345),"coal",.009)
    e.lathe((0,GUN[1],-.78),TIP,[(0,.051),(.134,.046),(.143,.032),(.33,.029),(.39,.023),
            (.92,.018),(.935,.029),(.971,.03),(1,.026)],"alloy",20,top="night")
    e.pipe((0,2.58,-.792),(0,2.58,-1.294),.015,"trim",n=12)
    for z in (-.914,-1.279,-1.694):
        e.ring((0,2.617,z),.028,.008,"coal",rotation(x=90),16)
    e.block((0,2.663,-1.693),(.015,.078,.023),"alloy",.004)
    e.ring((0,2.712,-1.693),.021,.005,"alloy",rotation(x=90),14)
    e.handle((0,2.68,-.744),.118,.055,.009,"trim",rotation(y=90))
    for s in SIDES:
        e.bar((s*.042,2.619,-.238),(s*.082,2.615,-.18),.021,.025,"alloy")
        e.pipe((s*.082,2.555,-.18),(s*.082,2.679,-.18),.015,"rubber",n=10)
        studs(e,(s*.059,2.636,-.788),(s*.059,2.636,-.337),6,.009,"trim",(s,0,0))
    sight = m.joint("Sight",(.063,2.702,-.481))
    sight.pipe((.063,2.717,-.407),(.063,2.717,-.598),.028,"trim",cap="optic",n=16)
    sight.block((.063,2.682,-.471),(.051,.043,.112),"alloy",.007)
    m.hit("Turret",(0,2.445,-.228),(.898,.584,.82))


def crew(m):
    p=m.parts["Detail"]
    m.joint("SeatGunner",(0,1.853,-.061))
    seats = [(-.568,1.034,-.602),(.568,1.053,-.602),
             (-.614,1.053,.742),(0,1.053,.742),(.614,1.053,.742),
             (-.504,1.053,1.48),(.504,1.053,1.48),(-.504,1.053,2.122),(.504,1.053,2.122)]
    for i,(x,y,z) in enumerate(seats):
        m.joint("SeatDriver" if not i else "SeatPassenger"+str(i-1),(x,y,z))
        # In the rear the wheel housings support side-facing seats. Leave
        # the aisle and threshold of the single rear door unobstructed.
        turn=rotation(y=(90 if x>0 else -90) if i>=5 else 0)
        def point(u,v,w):
            return Vector((x,y,z))+turn@Vector((u,v,w))
        if i<5:
            p.block(point(0,-.212,0),(.391,.279,.353),"hub",.028)
        p.rounded(point(0,-.049,0),(.459,.098,.414),"web",.032,turn)
        p.rounded(point(0,.254,.186),(.438,.583,.09),"web",.037,turn@rotation(x=5))
        p.rounded(point(0,.612,.222),(.263,.165,.101),"coal",.032,turn)
        p.bar(point(-.16,.51,.153),point(.094,.02,.119),.052,.014,"trim")
        p.block(point(.117,.018,.085),(.066,.057,.05),"alloy",.007,turn)
    p.block((0,1.321,-1.103),(1.967,.282,.228),"coal",.041)
    p.pipe((-.568,1.212,-1.079),(-.568,1.371,-.858),.034,"trim")
    p.ring((-.568,1.371,-.858),.174,.014,"rubber",rotation(x=53),24)


def csk181():
    m = Assembly("ChinaAFV",dict(hull="585d41",armor="51573d",panel="5c6145",hub="4a503d",
                                 grip="565a40",weld="4e533b",canvas="6a6b50",ink="e3dfc5"),
                 camo=("494634","323629","ba9673"),screen=(.951,1.59,1.998))
    cab(m)
    rear(m)
    nose(m)
    running_gear(m)
    station(m)
    crew(m)
    breach(m,(.114,1.497,-1.861),.399)
    debris(m,1.164,2.724)
    return m


def master():
    # Finish fields use Blender +Y toward the grille.
    csk181().build(broken=.8,service=.68,dust=.403,
                   wear=[((s*1.067,-z,.665),(5.,2.85,4.)) for s in SIDES for z in (-.624,.701)]+
                        [((0,.231,2.183),(2.023,2.023,6.))],
                   fuel=[(-1.117,-2.359,1.421)],exhaust=((.909,-2.324,.565),(4.,3.,5.)))
