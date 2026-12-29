"""Rebels' high-roof Hiace ambulance. Wide, super-long H200, LHD.

Toyota's wide-body van drawing, tyre and window options
https://www.toyotazambia.co.zm/sajt/pdf/brochure/brochure_hiace.pdf#page=5
Toyota MO-38, 1.190 and 1.080 m overhangs, 1.655 m gauge
https://www.jdmfsm.info/Auto/Japan/Toyota/Hiace/H200%20Hiace%20%282004-%29/2014-2019%20Hiace%20TRH20%20TRH21%20TRH22%20KDH20%20KDH21%20KDH22%20Service%20Manual%20General%20%28RM26T6E%29/rm26t6e/ncf/pdf/ncf286e/m_mo_0038.pdf
Medical conversion and loading arrangement
https://www.toyota-gib.com/en/ambulances/hiace.html
H200 side pressings, rail, wheel cut-outs, glass and rear hatch
https://www.dubicars.com/images/260758/w_1300x760/perfect-motors-fzco/73e71be5-b834-40ec-8c18-6e58e7b91afe.jpg
https://image-cdn.beforward.jp/large/202603/14438638/CC413652_0368c7.JPG
https://stat.ameba.jp/user_images/20200628/19/tp254/a9/45/j/o1080144014781135800.jpg
Aftermarket litter, storage, sliding step and roof lamp fit are estimated.
https://hiaceambulance.com/portfolio/old-shape-exterior/
"""
from math import cos, sin, pi

from armour import Assembly, SIDES, Vector, breach, circle, debris, rotation


FRONT, REAR = -1.50, 1.61
RADIUS = .3465
TRACK = .8275
FLOOR = .635


def flank(p,s,section,tile,x=.94,depth=.062):
    """Side sections in length and height. Inset the glazing under the gutter."""
    p.sweep([[(s*(x-offset-max(0,y-1.305)*.099),y,z) for z,y in section]
             for offset in ((0,depth) if s<0 else (depth,0))],tile)


def wheelhouse(z):
    return [(z-.414,.302)]+[(z-.414*cos(i*pi/16),.369+.408*sin(i*pi/16))
                            for i in range(17)]+[(z+.414,.302)]


def tyres(p,s):
    x,y,z=p.pivot
    def axle(t):
        return x+s*t,y,z
    p.lathe(axle(-.0975),axle(.0975),[(0,.202),(.015,.253),(.06,.301),(.146,.331),
            (.21,.34),(.79,.34),(.854,.331),(.94,.301),(.985,.253),(1,.202),
            (.92,.194),(.53,.19)],"rubber",48)
    for t,r in ((.096,.225),(.094,.264),(.09,.293)):
        p.ring(axle(t),r,.003,"rubber",rotation(z=90),48)
    for i in range(52):
        for side in SIDES:
            angle=(i+side*.175)*2*pi/52
            for line in (0,1):
                layers=[]
                for u in sorted((side*(.004+.034*line),side*(.034+.034*line))):
                    a=angle+.41*abs(u)
                    r=RADIUS-.009*(abs(u)>.066)
                    layers.append([(x+u,y+w*cos(a+b),z+w*sin(a+b))
                        for b,w in ((-.056,.323),(.056,.323),(.048,r),(-.048,r))])
                p.sweep(layers,"rubber")
    p.lathe(axle(.01),axle(.099),[(0,.191),(.65,.203),(.923,.2),(1,.195),(.887,.18),
            (.556,.15),(.627,.134),(.926,.106),(.928,.073)],"rim",48)
    p.ring(axle(.094),.193,.005,"silver",rotation(z=90),48)
    p.pipe(axle(.075),axle(.116),.066,"alloy",tip=.061,cap="rim",n=18)
    p.pipe(axle(.103),axle(.124),.047,"steel",tip=.041,cap="silver",n=18)
    for a,b in circle(6):
        p.pipe((x+s*.083,y+.088*a,z+.088*b),(x+s*.112,y+.088*a,z+.088*b),.014,"silver",n=6)
        p.pipe((x+s*.052,y+.149*a,z+.149*b),(x+s*.078,y+.149*a,z+.149*b),
               .038,"alloy",tip=.036,cap="seal",n=12)


def chassis(m):
    p=m.parts["Detail"]
    for s in SIDES:
        p.bar((s*.502,.381,-2.496),(s*.502,.385,2.526),.082,.141,"alloy")
        p.pipe((s*.594,.361,REAR),(s*.552,.591,REAR-.26),.035,"trim",tip=.032)
        for i in range(4):
            h=.267+i*.014
            p.bar((s*.533,h+.081,REAR-.636+i*.082),(s*.533,h,REAR),.075,.013,"alloy")
            p.bar((s*.533,h+.081,REAR+.636-i*.082),(s*.533,h,REAR),.075,.013,"alloy")
        for z in (FRONT,REAR):
            p.bar((s*.424,.308,z),(s*.777,.316,z),.083,.076,"alloy")
            p.rounded((s*.814,.281,z+.428),(.214,.262,.031),"rubber",.009,rotation(x=-7))
            for z0,z1 in zip(wheelhouse(z)[1:17],wheelhouse(z)[2:18]):
                p.bar((s*.935,z0[1],z0[0]),(s*.935,z1[1],z1[0]),.022,.025,"panel")
        p.rounded((s*.915,.344,.051),(.055,.067,2.225),"panel",.016)
        p.block((s*.911,.319,.051),(.024,.022,2.229),"trim",.008)
    p.pipe((0,.355,FRONT),(0,.369,REAR),.052,"trim",n=12)
    p.pipe((0,.345,REAR-.147),(0,.345,REAR+.119),.14,"coal",tip=.132,n=18)
    p.pipe((.322,.349,-.432),(.322,.349,.667),.103,"steel",n=20)
    p.tube([(.322,.344,.614),(.367,.328,1.04),(.38,.487,1.584),(.4,.324,2.222),
            (.511,.254,2.649)],.033,"steel",14)
    p.pipe((.51,.255,2.639),(.513,.251,2.657),.03,"coal",cap="night",n=14)


def glazing(p):
    for inset,tile in ((0,"seal"),(.031,"glass")):
        layers=[]
        for t in (inset,1-inset):
            y=1.186+.77*t
            arc=[((.87-.081*t-inset)*u,y,-2.558+.682*t+.132*u*u-inset*.54)
                 for u in (i/10 for i in range(-10,11))]
            layers.append(arc+[(x,y,z+.042) for x,y,z in reversed(arc)])
        p.sweep(layers,tile)


def nose(m):
    d=m.parts["Detail"]
    for i in range(4):
        y=.752+i*.053
        d.rounded((0,y,-2.672+i*.007),(.925+i*.063,.027,.039),"rim",.009)
    for i in range(3):
        d.block((0,.5+i*.044,-2.699),(1.192,.013,.024),"trim",.005)
    for s,tag in zip(SIDES,"LR"):
        # Swept reflectors turn the corner into the raised marker lens.
        rot=rotation(y=-s*23)
        d.rounded((s*.718,.848,-2.571),(.417,.265,.123),"seal",.019,rot)
        d.rounded((s*.738,.853,-2.619),(.389,.244,.065),"silver",.014,rot)
        for t,r in ((-.087,.077),(.075,.067)):
            centre=Vector((s*.738,.887,-2.619))+rot@Vector((s*t,0,-.038))
            d.pipe(centre+rot@Vector((0,0,.025)),centre,r,"rim",cap="lens",n=24)
            d.ring(centre,r*.93,.005,"silver",rot@rotation(x=90),24)
            d.pipe(centre,centre+rot@Vector((0,0,-.009)),.026,"silver",cap="lamp",n=16)
        d.rounded((s*.754,.774,-2.656),(.311,.047,.021),"lens",.008,rot)
        d.rounded((s*.908,.886,-2.505),(.049,.161,.148),"amber",.018)
        d.rounded((s*.757,.479,-2.681),(.125,.167,.076),"seal",.022,rotation(y=-s*9))
        d.pipe((s*.757,.479,-2.692),(s*.757,.479,-2.727),.046,"steel",cap="lens",n=18)
        d.pipe((s*.372,1.194,-2.532),(s*.372,1.224,-2.574),.022,"seal",n=14)
        wiper=Vector((s*.41-.117,1.316,-2.495+.132*(s*.41-.117)**2))
        d.bar((s*.372,1.225,-2.571),wiper,.018,.024,"trim")
        def blade(x):
            return x,1.313+.07*(x-wiper.x),-2.496+.176*x*x+.06*(x-wiper.x)
        d.tube([blade(wiper.x+t) for t in (-.257,-.13,0,.13,.257)],.014,"seal",8)
        door=m.parts["CabDoor"+tag]
        door.rounded((s*1.065,1.355,-2.154),(.114,.274,.021),"glass",.009)
        door.rounded((s*.94,1.144,-1.12),(.027,.091,.212),"hub",.011)
        door.rounded((s*.961,1.157,-1.12),(.038,.037,.176),"silver",.01)
        door.pipe((s*.937,1.091,-1.17),(s*.955,1.091,-1.17),.014,"silver",n=12)
        door.rounded((s*.854,1.113,-1.56),(.07,.299,1.018),"vinyl",.028)
        door.bar((s*.81,1.164,-1.331),(s*.803,1.081,-1.564),.031,.049,"seal")
        d.bar((s*.901,1.186,-2.414),(s*.815,1.966,-1.739),.046,.043,"panel")
        d.rounded((s*.631,.656,-2.639),(.388,.034,.054),"panel",.012)
    d.rounded((0,.578,-2.716),(.436,.132,.029),"rim",.012)
    d.rounded((0,.578,-2.734),(.392,.089,.009),"steel",.004)
    for x in (-.168,.168): d.stud((x,.602,-2.743),(0,0,-1),.008,"seal")


def underframe(m):
    p=m.body
    p.rounded((0,.441,.014),(1.392,.231,5.074),"coal",.061)
    # Leave the sliding doorway one step below the stretcher floor.
    p.rounded((-.116,.588,.55),(1.543,.094,4.104),"floor",.014)
    for z,length in ((-1.164,.676),(1.603,1.998)):
        p.rounded((.77,.588,z),(.235,.094,length),"floor",.012)
    p.rounded((0,.733,-1.621),(1.136,.349,1.235),"alloy",.053)
    for axle,z in enumerate((FRONT,REAR)):
        p.pipe((-.826,RADIUS,z),(.826,RADIUS,z),.061,"coal",n=18)
        for i,s in enumerate(SIDES):
            hub=(s*TRACK,RADIUS,z)
            wheel=m.joint(f"Wheel{i}{axle}",hub)
            tyres(wheel,s)
            p.rounded((s*.737,.715 if axle else .736,z),(.274,.174,.801),"floor",.049)
    for s,tag in zip(SIDES,"LR"):
        m.hit("Track"+tag,(s*TRACK,RADIUS,.055),(.195,2*RADIUS,3.11+2*RADIUS))
    m.hit("Engine",(0,.642,-1.52),(1.286,.63,1.235))
    m.hit("Hull",(0,1.334,0),(1.827,1.871,5.218))


def cab(m):
    p=m.body
    p.hull([(.287,1.805,.492,.112,0,-2.427),(.419,1.872,.534,.142,0,-2.423),
            (.697,1.87,.527,.134,0,-2.422)],"bumper")
    p.hull([(.688,1.85,.523,.115,0,-2.395),(.989,1.862,.501,.119,0,-2.378),
            (1.178,1.842,.44,.116,0,-2.345),(1.209,1.826,.408,.131,0,-2.337)],"hull")
    p.rounded((0,.556,-2.682),(1.232,.189,.031),"seal",.013)
    p.hull([(.696,.893,.047,.019,0,-2.66),(.975,1.152,.054,.021,0,-2.638)],"seal")
    p.rounded((0,.969,-2.671),(1.151,.053,.041),"rim",.013)
    p.rounded((0,1.011,-2.631),(1.561,.014,.026),"trim",.004)
    glazing(p)
    for s,tag in zip(SIDES,"LR"):
        flank(p,s,[(-2.446,.323),(-1.92,.323),(-1.92,.79),(-2.28,1.246),(-2.43,1.176)],"hull",.928)
        p.bar((s*.857,1.197,-2.41),(s*.802,1.956,-1.743),.122,.101,"hull",.023)
        flank(p,s,[(-2.456,1.177),(-2.242,1.177),(-2.242,1.25),(-1.707,1.951),
                   (-1.805,1.951)],"hull",.911,.091)
        door=m.joint("CabDoor"+tag,(s*.936,1.202,-2.247))
        flank(door,s,[(-2.24,.317)]+wheelhouse(FRONT)+[(-.952,.302),(-.952,1.956),
              (-1.691,1.956),(-2.24,1.25)],"hull")
        for a,tile in ((0,"seal"),(.035,"glass")):
            flank(door,s,[(-2.194+a,1.242+a),(-1.106-a,1.331+a),(-1.027-a,1.831-a),
                  (-1.067-a,1.866-a),(-1.67+a,1.866-a),(-2.194+a,1.305+a)],tile,.951+a*.19,.092+a*.4)
        door.rounded((s*1.065,1.354,-2.21),(.13,.317,.113),"seal",.043)
        door.bar((s*.905,1.216,-2.19),(s*1.094,1.247,-2.21),.051,.045,"seal")
        m.joint("SeatDriver" if s<0 else "SeatCabR",(s*.519,1.003,-1.534))


def ward(m):
    p=m.body
    p.hull([(1.94,1.812,4.482,.125,0,.34),(2.028,1.788,4.36,.129,0,.392),
            (2.212,1.702,4.173,.153,0,.439),(2.264,1.594,4.057,.16,0,.469),
            (2.285,1.444,3.917,.179,0,.502)],"hull")
    for s in SIDES:
        flank(p,s,[(-.944,.3),(-.828,.3),(-.828,1.97),(-.944,1.97)],"hull")
        door=m.joint("Slider",(.94,1.178,-.82)) if s>0 else p
        low=.49 if s>0 else .302
        if s>0:
            flank(p,s,[(-.828,.303),(.594,.303),(.594,.48),(-.828,.48)],"hull")
        flank(door,s,[(-.819,low),(.584,low),(.584,1.927),(-.819,1.927)],"hull")
        flank(p,s,[(.596,.302)]+wheelhouse(REAR)+[(2.572,.302),(2.572,1.957),(.596,1.957)],"hull")
        for panel,z,w in ((door,-.12,1.31),(p,1.535,1.781)):
            for margin,tile in ((0,"seal"),(.034,"glass")):
                half=w/2-margin
                a,b=z-half,z+half
                low,high=1.285+margin,1.844-margin
                lead=.16 if z<0 else .024
                flank(panel,s,[(a+lead+.073,low),(b-.04,low),(b,low+.049),
                      (b-.058,high-.044),(b-.105,high),(a+.036,high),(a,high-.042),
                      (a+lead,low+.068)],tile,.953+.21*margin,.027)
        p.rounded((s*.837,1.25,2.553),(.181,1.524,.13),"hull",.039)
        p.rounded((s*.854,1.063,2.624),(.148,.743,.052),"red",.022)
        p.rounded((s*.304,2.342,-1.26),(.084,.124,.194),"seal",.013)
    p.rounded((0,2.418,-1.26),(1.346,.122,.284),"blue",.038,cut=.114)
    m.joint("RoofLight",(.525,2.44,-1.26))
    p.rounded((0,.397,2.521),(1.856,.24,.338),"bumper",.055,cut=.106)
    hatch=m.joint("Gate",(0,2.084,2.534))
    hatch.hull([(.541,1.496,.078,.016,0,2.602),(1.283,1.512,.078,.016,0,2.602),
                (2.065,1.47,.078,.016,0,2.525)],"panel")
    for i,tile in enumerate(("seal","glass")):
        hatch.rounded((0,1.586,2.62+i*.011),(1.443-i*.077,.705-i*.069,.042),
                      tile,.02,rotation(x=-5.6),cut=.038)
    m.joint("TailLight",(.858,1.044,2.652))
    m.joint("LoadingLight",(.858,1.23,2.652))


def fittings(m):
    p=m.body
    d=m.parts["Detail"]
    for s in SIDES:
        z=-1.52
        d.rounded((s*.519,.947,z),(.528,.139,.479),"vinyl",.046)
        d.rounded((s*.519,1.261,z+.205),(.512,.614,.139),"vinyl",.053,rotation(x=9))
        d.rounded((s*.519,1.625,z+.27),(.351,.208,.126),"vinyl",.04)
        d.rounded((s*.525,2.426,-1.26),(.262,.069,.29),"blue",.02)
        d.rounded((s*.223,2.424,-1.26),(.256,.052,.291),"lamp",.01)
        d.rounded((s*.856,1.223,2.654),(.129,.087,.013),"amber",.005)
        d.rounded((s*.856,.929,2.654),(.129,.095,.013),"lamp",.005)
        d.rounded((s*.89,1.955,.395),(.037,.042,4.201),"panel",.013)
        d.block((s*.923,1.122,1.473),(.039,.062,1.722),"panel",.01)
        d.rounded((s*.946,1.122,1.375),(.014,.028,1.513),"trim",.006)
        for z in (.648,2.165):
            d.stud((s*.952,1.124,z),(s,0,0),.009,"steel")
        for z in (-.774,.351,1.566,2.074):
            d.block((s*.833,1.917,z),(.111,.04,.062),"hub",.009)
        for i in range(3):
            x=s*(.218+i*.212)
            d.rounded((x,2.286,.429),(.058,.024,3.407),"panel",.011)
        d.rounded((s*.67,2.092,2.486),(.149,.038,.158),"rim",.012)
        for t in SIDES:
            d.stud((s*.67+t*.042,2.114,2.539),r=.012,tile="steel")
        door=m.parts["Slider"] if s>0 else p
        door.aid((s*.941,.903,-.216),(s,0,0),.491,.406)
        door.bar((s*.959,1.317,-.529),(s*.91,1.825,-.529),.019,.021,"seal")
        d.block((s*.848,1.531,1.519),(.039,.716,1.847),"vinyl",.014)
        d.rounded((s*.828,1.536,1.517),(.041,.509,1.685),"glass",.015)
    d.rounded((0,2.295,.633),(1.037,.031,.938),"hull",.014)
    d.aid((0,2.312,.633),(0,1,0),.905,.841)
    d.rounded((0,1.109,-2.163),(1.718,.174,.379),"trim",.039)
    d.rounded((-.521,1.205,-2.095),(.549,.135,.252),"seal",.029)
    d.pipe((-.519,.977,-2.18),(-.519,1.249,-1.888),.031,"trim")
    d.ring((-.519,1.249,-1.888),.182,.016,"seal",rotation(x=44))
    slide=m.parts["Slider"]
    slide.rounded((.944,1.083,-.695),(.022,.151,.078),"seal",.008)
    slide.handle((.954,1.08,-.693),.126,.041,.013,"rim",rotation(z=-90))
    slide.rounded((.857,.868,-.117),(.063,.699,1.326),"vinyl",.017)
    slide.rounded((.839,1.584,-.116),(.032,.538,1.246),"glass",.013,rotation(z=5.6))
    p.rounded((.789,.485,-.118),(.257,.028,1.379),"grip",.01)
    d.block((.915,.491,-.112),(.024,.037,1.383),"rim",.008)
    hatch=m.parts["Gate"]
    hatch.rounded((0,.93,2.563),(1.44,.656,.049),"vinyl",.016)
    hatch.rounded((0,1.586,2.517),(1.4,.62,.034),"glass",.015,rotation(x=-5.6))
    hatch.rounded((0,.907,2.644),(.596,.231,.031),"hub",.014)
    hatch.rounded((0,.913,2.663),(.479,.136,.021),"rim",.008)
    hatch.rounded((0,1.041,2.687),(.614,.056,.076),"silver",.016)
    hatch.rounded((0,1.996,2.584),(.286,.048,.047),"red",.014)
    hatch.rounded((0,1.952,2.584),(.264,.037,.039),"lamp",.013)
    hatch.aid((.478,.92,2.642),(0,0,1),.341,.251)
    hatch.bar((-.196,1.276,2.696),(.179,1.369,2.688),.026,.018,"seal")
    hatch.bar((-.193,1.368,2.685),(.519,1.368,2.685),.023,.024,"rubber")


def interior(m):
    d=m.parts["Detail"]
    d.rounded((0,1.277,-.968),(1.754,1.285,.058),"panel",.022)
    d.rounded((0,1.584,-.929),(.698,.389,.038),"vinyl",.017)
    d.rounded((0,1.584,-.908),(.627,.318,.017),"glass",.008)
    d.rounded((-.781,1.119,.71),(.19,.869,3.099),"linen",.029)
    for i in range(4):
        z=-.416+i*.76
        d.rounded((-.674,1.105,z),(.049,.748,.731),"panel",.012)
        d.handle((-.642,1.265,z+.157),.165,.046,.017,"rim",rotation(z=-90))
    d.rounded((-.376,.867,1.328),(.511,.097,2.178),"linen",.022)
    d.rounded((-.376,.974,1.328),(.499,.131,2.148),"vinyl",.028)
    d.rounded((-.376,1.086,.452),(.392,.095,.327),"linen",.036)
    for z in (.733,1.673,2.184):
        d.rounded((-.376,1.047,z),(.509,.024,.064),"web",.009)
        for s in SIDES:
            x=-.376+s*.207
            d.bar((x,.644,z-.114),(x,.873,z+.078),.031,.029,"silver")
            d.pipe((x-.022,.692,z-.115),(x+.022,.692,z-.115),.052,"rubber",cap="rim",n=14)
    d.rounded((-.366,.809,-.385),(.473,.326,.533),"floor",.018)
    d.rounded((-.366,1.012,-.385),(.515,.108,.54),"vinyl",.025)
    d.rounded((-.366,1.359,-.673),(.51,.705,.102),"vinyl",.026)
    m.joint("SeatMedic",(-.366,1.066,-.385))
    for j in range(4):
        z=.791+j*.462
        d.rounded((.624,.862,z),(.42,.428,.459),"panel",.014)
        d.rounded((.624,1.099,z),(.444,.094,.456),"vinyl",.023)
        d.rounded((.799,1.384,z),(.086,.524,.456),"vinyl",.025)
        d.bar((.734,1.586,z+.182),(.421,1.135,z-.083),.031,.027,"web")
        m.joint("SeatPassenger"+str(j),(.606,1.146,z))
    for z in (-.224,.719,1.829):
        d.rounded((0,1.941,z),(.436,.04,.167),"lamp",.017)
    for x in (-.223,.022,.267):
        d.block((x,.651,.781),(.015,.016,3.302),"rim",.005)


def hiace():
    m=Assembly("FreeAmbulance",dict(hull="cecac0",panel="d4d0c3",rim="a5a394",blue="214870",
               bumper="76746c",seal="1c211f",floor="807d71",vinyl="6a7569",linen="d3cab5",
               lens="babfbb"),screen=(.88,1.19,1.956),spray=2.4*RADIUS)
    m.joint("Detail")
    underframe(m)
    cab(m)
    ward(m)
    chassis(m)
    nose(m)
    fittings(m)
    interior(m)
    breach(m,(.114,1.053,-2.205),.309)
    debris(m,.909,2.451)
    return m


def master():
    hiace().build(service=.74,dust=.21,wear=[((0,-2.612,.618),(2.3,4.,7.)),
                  ((.945,.118,.537),(7.,1.4,6.)),((.94,.696,1.11),(11.,9.,8.))])
