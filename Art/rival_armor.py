"""Bodywork, markings and stowage for the resident fleet."""
from mathutils import Vector

import machines
from mesh import Model, rotation


def bars(m, center, width, length, tilt=0, bank=0):
    """Two interrupted ivory bars on a vermilion field, visible from above."""
    plane=rotation(tilt,0,bank)
    m.block(center,(width,.038,length),"team",.024,plane)
    for s in machines.SIDES:
        for end in machines.SIDES:
            offset=plane @ Vector((s*width*.184,.022,end*length*.246))
            m.block(Vector(center)+offset,(width*.119,.015,length*.359),"white",rot=plane)


def rail(part, a, b, lift):
    a,b,d=Vector(a),Vector(b),Vector(lift)
    part.tube([a,a+d*.79,a.lerp(b,.089)+d,b.lerp(a,.089)+d,b+d*.79,b],.024,"alloy")
    part.pipe(a.lerp(b,.5),a.lerp(b,.5)+d,.02,"steel",n=6)


def roll(m, a, b, radius, tile="canvasroll"):
    a,b=Vector(a),Vector(b)
    m.lathe(a,b,[(0,radius*.78),(.045,radius),(.21,radius*.957),(.52,radius),
                 (.81,radius*.972),(.955,radius),(1,radius*.8)],tile,12,top="rim")
    for t in (.167,.775):
        m.pipe(a.lerp(b,t),a.lerp(b,t+.062),radius+.01,"alloy" if tile=="hull" else "web",n=12)
        m.detail.block(a.lerp(b,t+.032)+Vector((0,radius+.008,0)),(.088,.028,.078),"steel",.01)


def luggage(shelf,detail,heavy=False):
    """A wide, stepped luggage rack with a folded tent and a strapped locker."""
    x,y,z=(0,2.198,1.881) if heavy else (.166,2.754,1.276)
    width=1.448 if heavy else 1.049
    shelf.rounded((x,y,z),(2*width,.109,.753),"alloy",.028,top="grille",cut=.112)
    for s in machines.SIDES:
        # The two struts carry the rack up from the roof's canted rear face.
        shelf.bar((x+s*.51,y+.117,z-.463),(x+s*width*.8,y,z+.257),.104,.108,"steel")
        rail(detail,(x+s*width*.94,y+.018,z-.266),(x+s*width*.94,y+.018,z+.263),(0,.379,0))
    case=x+width*.446
    shelf.rounded((case,y+.269,z),(width*.824,.443,.622),"armor",.056,top="trim")
    shelf.rounded((case,y+.49,z),(width*.85,.086,.648),"panel",.027,top="fleck")
    for s in machines.SIDES:
        at=case+s*width*.286
        shelf.block((at,y+.301,z),(width*.056,.498,.664),"web",.016)
        detail.block((at,y+.344,z+.341),(.09,.118,.023),"steel",.01)
    rail(detail,(case-.125,y+.53,z),(case+.125,y+.53,z),(0,.067,0))
    # Cinched canvas, with the exposed folded end set clear of the rail.
    start=x-width*.866
    end=x+.006
    h=y+.347
    shelf.lathe((start,h,z),(end,h,z),[(0,.257),(.054,.301),(.25,.288),
                (.51,.323),(.81,.291),(.95,.309),(1,.24)],"canvasroll",14,top="bag")
    for f in (.222,.785):
        a=start+(end-start)*f
        shelf.pipe((a-.038,h,z),(a+.038,h,z),.306,"web",n=14)
        detail.block((a,h+.302,z),(.113,.037,.151),"alloy",.01)
    shelf.block((x,y+.203,z+.381),(width*1.893,.218,.052),"hull",.023)
    shelf.block((x,y+.202,z+.412),(.397,.182,.018),"serial")
    for s in machines.SIDES:
        shelf.bar((x+width*.79*s,y,z+.31),(x+width*.79*s,y+.317,z+.402),.053,.055,"steel")
    if heavy:
        bars(shelf,(case,y+.548,z-.152),.459,.227)
    else:
        # One long, swept aerial and a short capped one on the other side.
        for s,length in ((-1,.463),(1,1.103)):
            a=x+s*.71
            shelf.pipe((a,3.062,.582),(a,3.329,.582),.062,"rubber",n=8)
            shelf.pipe((a,3.308,.582),(a+.096*s,3.32+length,.681),.021,"coal",.009,n=7)


def lamps(m, front, rear):
    # Keep the tail lenses under the existing brake and service effects.
    x,y,z=front
    machines.lights(m,x,y,z)
    for s in machines.SIDES:
        machines.cage(m.detail,s*x,y,z-.051,.412,.207)
        u,h,w=rear
        m.rounded((s*u,h,w-.147),(.356,.197,.175),"trim",.022)
        m.pipe((s*u,h,w-.083),(s*u,h,w-.013),.077,"steel",cap="red",n=12)
        m.detail.pipe((s*(u+.116),h,w-.083),(s*(u+.116),h,w-.039),.04,"amber",n=8)


def heavy(m):
    machines.tracks(m,8,1.49,.84)
    m.hull([(.37,2.012,6.093,.26,0,.054),(1.047,2.259,7.081,.32,0,.036),
            (1.235,3.782,7.381,.367,0,-.019),(1.481,3.577,6.239,.401,0,.487),
            (1.596,3.201,5.417,.438,0,.616)],"armor","fleck",{(0,0):"dust",(2,0):"fleck"})
    m.pipe((0,1.563,-.18),(0,1.86,-.18),1.459,"trim",1.386,"armor",20)
    lamps(m,(1.176,1.267,-3.617),(1.27,1.355,3.7))
    bars(m,(0,1.367,-3.177),1.406,.836,-12.86)
    for s in machines.SIDES:
        # The outboard tool lockers are continuous fore and aft of the ring.
        for z,length in ((-2.387,1.262),(-.52,2.379),(1.97,2.478)):
            m.rounded((s*1.699,1.531,z),(.563,.222,length),"hull",.048,top="panel")
            rail(m.detail,(s*1.831,1.627,z-length*.415),(s*1.831,1.627,z+length*.415),(0,.095,0))
            for end in machines.SIDES:
                m.detail.block((s*1.982,1.533,z+end*length*.317),(.024,.116,.106),"steel",.011)
        m.rounded((s*.773,1.615,2.397),(1.462,.093,1.607),"alloy",.039,top="louver")
        for z in (1.889,2.405,2.929):
            m.block((s*.772,1.674,z),(1.409,.056,.052),"armor")
        # Twin round-ended travelling drums hang in saddles beyond the deck.
        m.block((s*.619,1.245,3.589),(1.064,.522,.278),"armor",.053)
        roll(m,(s*.077,1.277,3.806),(s*1.148,1.277,3.806),.31,"hull")
        m.detail.pipe((s*1.143,1.277,3.806),(s*1.174,1.277,3.806),.072,"rim",cap="steel")
        rail(m.detail,(s*.547,1.004,-3.387),(s*.818,1.004,-3.387),(0,-.049,-.277))
    m.block((0,1.057,-3.486),(.592,.198,.092),"serial",.024)


def carriers(m):
    tall=m.name=="Bradley"
    machines.tracks(m,7,1.255,.684)
    # Two distinct deck lines. The short, high cab has external lockers.
    # The low, long one carries a pair of round hatches behind the roof ring.
    shoulder=2.199 if tall else 1.83
    nose=-1.976 if tall else -1.545
    m.hull([(.377,1.759,5.35,.253,0,.195),(1.198,2.026,6.504,.211,0,-.014),
            (1.411,3.173,6.518,.19,0,-.061),
            (shoulder,2.798,3.202-nose,.247,0,(3.202+nose)/2),
            (2.361,2.467,4.483,.26,0,.909)],"armor","hull",{(2,0):"fleck",(3,0):"panel"})
    m.pipe((.166,2.338,0),(.166,2.595,0),.964,"trim",n=16)
    lamps(m,(1.13,1.428,-3.274),(1.069,1.986,3.346) if tall else (1.115,1.94,3.31))
    angle=-30.38 if tall else -13.28
    bars(m,(0,(shoulder+1.411)*.5+.011,(nose-3.32)*.5),.933,1.137,angle)
    for s in machines.SIDES:
        m.rounded((s*.843,1.516,3.245),(.157,1.767,.357),"armor",.045)
        m.pipe((s*.771,.746,3.487),(s*.906,.746,3.487),.085,"steel",cap="rim",n=10)
        m.block((s*.833,.749,3.367),(.132,.21,.255),"armor",.028)
        for y in (1.112,1.799):
            m.rounded((s*.358,y,3.292),(.683,.611,.236),"crate",.028)
            m.block((s*.358,y,3.405),(.107,.586,.024),"web")
        for y in (1.218,1.569):
            rail(m.detail,(s*.947,y,3.068),(s*1.304,y,3.068),(0,-.047,.378))
        if tall:
            for j in range(4):
                z=-1.012+1.151*j
                m.rounded((s*1.511,1.786,z),(.332,.547,1.108),"hull",.047,top="panel")
                m.block((s*1.678,1.811,z),(.026,.208,.994),"team" if j==1 else "rubber")
                machines.studs(m.detail,(s*1.669,1.621,z-.501),(s*1.669,1.621,z+.501),
                               5,.023,"steel",(s,0,0))
            roll(m,(s*1.362,2.227,-1.426),(s*1.362,2.227,2.752),.188,"tarp")
        else:
            m.block((s*1.478,1.583,.763),(.323,.172,4.708),"hull",.044,top="panel")
            for i in range(3):
                z=-.672+i*1.431
                m.rounded((s*1.403,1.786,z),(.306,.241,1.392),"fleck",.042)
                rail(m.detail,(s*1.477,1.899,z-.602),(s*1.477,1.899,z+.602),(0,.097,0))
            m.pipe((s*.559,2.333,2.222),(s*.559,2.435,2.222),.503,"trim",cap="armor",n=14)
            m.pipe((s*.559,2.417,2.222),(s*.559,2.472,2.222),.445,"hull",cap="panel",n=14)
            rail(m.detail,(s*.427,2.454,2.454),(s*.673,2.454,2.454),(0,.102,0))
        m.rounded((s*.929,(shoulder+1.411)*.5+.018,(nose-3.32)*.5),
                  (.626,.074,.988),"alloy",.022,rotation(angle),top="louver" if s>0 else "panel")
    m.block((0,1.532,3.241),(1.57,1.622,.142),"rubber",.037)
    if tall:
        m.rounded((0,2.421,2.175),(2.136,.183,1.49),"fleck",.051,top="panel",cut=.271)
        bars(m,(0,2.521,2.247),1.687,.624)
        for s in machines.SIDES:
            rail(m.detail,(s*.906,2.493,1.774),(s*.906,2.493,2.659),(0,.101,0))
    else:
        bars(m,(0,2.366,2.896),1.668,.346)


def warden(m):
    m.hull([(.423,1.568,6.48,.28,0,.093),(1.319,1.779,7.293,.354,0,.048),
            (1.416,2.93,7.79,.317,0,-.012),(1.719,2.712,6.983,.324,0,.362),
            (2.267,2.029,5.245,.372,0,.697)],"armor","hull",{(2,0):"hull",(3,0):"fleck"})
    m.pipe((.268,2.24,-.122),(.268,2.445,-.122),.749,"trim",.659,"armor",16)
    lamps(m,(1.011,1.438,-3.809),(1,1.48,3.98))
    bars(m,(0,2.008,-2.533),1.239,.965,-24.48)
    m.hull([(2.056,1.963,.951,.201,0,-1.784),(2.294,1.733,.688,.154,0,-1.642),
            (2.386,1.664,.644,.141,0,-1.612)],"hull","fleck",{(0,0):"glass",(0,1):"glass",(0,7):"glass"})
    m.bar((0,2.054,-2.276),(0,2.334,-1.943),.073,.057,"armor")
    for s in machines.SIDES:
        m.block((s*1.219,1.382,.038),(.516,.115,6.944),"dust",.045)
        # Faceted side doors interrupt the continuous rail between the two bogies.
        m.rounded((s*1.314,1.563,-.047),(.166,1.532,1.059),"panel",.051,rotation(0,0,s*23))
        m.block((s*1.415,1.597,-.065),(.112,.253,.775),"team",rot=rotation(0,0,s*23))
        m.rounded((s*1.214,.877,-.08),(.855,.111,.635),"steel",.031,top="vent")
        rail(m.detail,(s*1.214,1.841,-.236),(s*1.214,1.841,.177),(s*.17,.031,0))
        for z in (-2.061,2.016):
            m.rounded((s*1.262,1.701,z),(.281,.391,2.711),"hull",.045,rotation(0,0,21*s))
            rail(m.detail,(s*1.364,1.81,z-1.277),(s*1.364,1.81,z+1.277),(.072*s,.081,0))
            for shift in (-.73,0,.73):
                m.detail.block((s*1.396,1.72,z+shift),(.052,.072,.138),"steel",.012)
        for z in (.961,2.193):
            m.pipe((s*.459,2.247,z),(s*.459,2.337,z),.435,"trim",cap="panel",n=12)
            rail(m.detail,(s*.382,2.314,z+.22),(s*.553,2.314,z+.22),(0,.118,0))
        roll(m,(s*1.054,2.102,.837),(s*1.054,2.102,3.079),.199,"olive")
        m.rounded((s*.488,1.41,3.768),(.931,1.257,.268),"armor",.053)
        m.block((s*.491,1.434,3.904),(.729,1.012,.046),"panel",.029)
        m.rounded((s*1.039,1.477,3.729),(.426,.363,.249),"dust",.031)
    bars(m,(0,2.273,2.911),1.408,.419)
    m.rounded((0,1.182,3.575),(1.651,.94,.368),"trim",.03)


def relays(m):
    long=m.name=="Marten"
    nose,tail,ledge=(-2.728,2.718,1.238) if long else (-2.409,2.422,1.32)
    m.hull([(.466,1.31,tail-nose-.798,.236,0,.079),(ledge,1.473,tail-nose-.204,.272,0,.013),
            (ledge+.072,2.449,tail-nose,.204,0,(tail+nose)/2),
            (1.669,2.226,tail-nose-.609,.229,0,.187)],"armor","fleck",{(0,0):"dust"})
    lamps(m,(.854,1.417,-2.714) if long else (.802,1.313,-2.42),
          (.932,1.445,2.821) if long else (.805,1.32,2.54))
    m.rounded((0,1.35,nose+.062),(1.051,.466,.276),"trim",.028,side={(1,0):"louver"})
    m.rounded((0,1.136,nose-.005),(2.137,.161,.242),"alloy",.029,cut=.071)
    m.block((0,1.139,nose-.13),(.498,.114,.024),"serial")
    if long:
        # A cab-over van with an enclosed ribbed radio shelter aft of the cab.
        m.hull([(1.599,2.192,1.912,.242,0,-1.282),(2.42,1.969,1.469,.259,0,-1.163)],
               "glass","hull",{(0,i):"armor" for i in (1,3,4,5,7)})
        m.rounded((0,2.441,-1.147),(2.071,.111,1.614),"hull",.025,cut=.229)
        m.bar((0,1.649,-2.226),(0,2.439,-1.894),.079,.073,"armor")
        m.rounded((0,2.028,1.126),(2.209,.94,3.048),"armor",.068,top="hull",cut=.157)
        for z in (-.298,1.075,2.521):
            m.block((0,2.451,z),(2.222,.123,.075),"hull",.026)
        bars(m,(0,2.504,-1.294),1.289,.731)
        for z in (1.881,2.108):
            m.pipe((-.778,2.477,z),(-.778,2.588,z),.098,"armor",cap="steel")
        roll(m,(-.528,2.59,2.594),(.82,2.59,2.594),.119)
        for x in (-.669,.669):
            m.detail.bar((x,1.69,-2.223),(x*.262,1.771,-2.177),.032,.041,"trim")
    else:
        # A short bonnet and deep wraparound cabin give the four-wheeler
        # a different outline even when the windows disappear at map scale.
        m.hull([(1.628,2.197,3.362,.363,0,.536),(2.094,2.023,2.782,.321,0,.675),
                (2.435,1.629,2.411,.321,0,.726)],"hull","armor",
               {(1,i):"glass" for i in (0,1,2,6,7)})
        m.rounded((0,2.462,.724),(1.76,.086,2.539),"armor",.033,top="fleck",cut=.336)
        m.bar((0,2.076,-.741),(0,2.45,-.479),.067,.064,"armor")
        bars(m,(0,1.678,-1.48),1.166,.622)
        m.pipe((-.623,2.358,2.291),(-.786,2.623,2.497),.081,"alloy",.051)
        m.pipe((-.786,2.612,2.497),(-.945,3.606,2.61),.024,"coal",.009,n=7)
        for s in machines.SIDES:
            m.rounded((s*.785,1.671,-1.461),(.284,.069,.627),"armor",.019,top="louver")
    m.pipe((0,2.479,.371),(0,2.65,.371),.591,"trim",cap="armor",n=14)
    for s in machines.SIDES:
        y=ledge+.071
        m.rounded((s*1.111,y,0),(.395,.107,tail-nose-.489),"hull",.036)
        machines.studs(m.detail,(s*1.302,y,nose+.382),(s*1.302,y,tail-.382),10,.022,"steel",(s,0,0))
        mirror=-1.694 if long else -.794
        m.detail.tube([(s*.926,1.774,mirror),(s*1.325,1.869,mirror),
                       (s*1.325,2.171,mirror),(s*.862,2.227,mirror+.26)],.024,"alloy")
        m.detail.rounded((s*1.325,2.031,mirror),(.174,.273,.099),"trim",.023,side={(1,4):"glass"})
        z=-.596 if long else -.049
        m.block((s*.872,.973,z),(.456,.664,.673),"armor",.051)
        m.block((s*1.057,.687,z),(.524,.113,.757),"steel",.031,top="vent")
        if long:
            m.rounded((s*1.108,2.041,1.084),(.123,.595,2.417),"fleck",.041)
            for j in range(5):
                m.block((s*1.169,2.037,.138+j*.481),(.068,.568,.049),"steel")
            bars(m,(s*1.214,2.033,1.101),.414,1.661,bank=-s*90)
            rail(m.detail,(s*1.034,1.681,-1.62),(s*1.034,1.681,-.667),(s*.166,.055,0))
        else:
            m.rounded((s*1.062,1.842,.463),(.171,.478,2.352),"hull",.047,rotation(0,0,12*s))
            bars(m,(s*1.146,1.898,.424),.258,1.796,bank=-s*78)
            rail(m.detail,(s*.997,1.602,-.671),(s*.997,1.602,.567),(s*.212,-.02,0))
        m.rounded((s*.415,1.896,tail-.247),(.782,1.135,.497),"panel",.046)
        rail(m.detail,(s*.208,1.692,tail-.026),(s*.208,2.179,tail-.026),(0,0,.119))
    m.rounded((0,1.543,tail-.06),(1.982,.457,.181),"armor",.041)


def dress(m):
    """Keep the rig, including all door, mast and wheel pivots."""
    build={"Tank":heavy,"IFV":carriers,"Bradley":carriers,"Warden":warden,
           "AFV":relays,"Marten":relays}.get(m.name)
    if build is None:
        return m
    body=Model(m.name,m.atlas)
    for part in m.parts:
        if "_Wheel" in part.name:
            _,y,z=part.pivot
            body.pipe((0,y,z),part.pivot,.145,"coal",n=8)
    build(body)
    if m.name=="Tank":
        luggage(next(p for p in m.parts if p.name=="Tank_Turret"),
                next(p for p in m.parts if p.name=="Tank_Turret_Detail"),heavy=True)
    # The stock track generator also produces moving meshes. Keep only its
    # static skin here: the moving meshes already belong to the original rig.
    for target,source in ((m,body),(m.detail,body.detail)):
        target.verts,target.faces=source.verts,source.faces
        target.smooth,target.uvs=source.smooth,source.uvs
    return m
