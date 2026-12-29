"""Army Z-8L wide-body transport. Drawn unloaded, tricycle gear down.

Z-8L shape, continuous sponsons, lowered floor and broad loading ramp
https://www.janes.com/defence-intelligence-insights/defence-news/update-images-show-wide-body-variant-of-z-8g-helicopter-undergoing-load-carrying-trials
https://www.sohu.com/a/604023442_121451128  (LH982675 in profile)
https://defensemirror.com/news/27716/China_Unveils_Z_8L_Heavy_lift_Helicopter_Comparable_to_Russian_Mi_17
Approximately 2.4 m clear width between the ribs, previously 1.8 m.
https://bj.people.com.cn/n2/2021/0702/c82840-34803325.html
Family proxies: Z-8 23.05 m turning length and rotor diameters 18.90 and 4 m.
https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/438
Z-8-family 27 passengers and two flight crew, plus two rope chiefs for play.
https://mags.shephardmedia.com/legacy-handbooks/MA2022.pdf#page=106
Z-8G twin tyres and upper service panels inform the shared details.
https://www.aereo.jor.br/2020/08/25/china-revela-o-z-8l-novo-helicoptero-de-15-toneladas/
Seat layout, access hardware, rotor chords and offsets are estimates.
"""

from armour import SIDES, Vector, breach, circle, debris, rotation
from apache import airman, foil, seam, shell
from blackhawk import door_crew, pane, panel
from cnhub import airframe, centre, rotors

SHIFT = Vector((0,0,-2.7))
RADIUS, TAIL_RADIUS = 18.90/2, 4/2
# Scale the side views by the 11.60 m shaft separation. Roof to belly
# measures about 2.33 m on the ground and 2.40 m in the LH982675 view.
MAIN = Vector((0,4.65,0))
TAIL = Vector((-.62,4.45,23.05-RADIUS-TAIL_RADIUS))
HALF = 1.413
BAY_WIDTH = 2.4
FLOOR = 1.0
WINDOW = 2.075
LINTEL = 2.74
SHOULDER = 2.875
OPENING = 1.178
DOOR = -3.276
FRONT, REAR = DOOR-OPENING/2,DOOR+OPENING/2
WHEEL = 2.504
FRAMES = (-2.62,-1.667,-.706,.256,1.217,2.178,3.124)


def lap(p,line,s,offset=(0,.039,0)):
    """A sheet overlap with fasteners along one edge, following the skin."""
    line = list(map(Vector,line))
    p.tube(line,.008,"join",5)
    offset = Vector(offset)-Vector((s*.005,0,0))
    for a,b in zip(line,line[1:]):
        count = max(1,round((b-a).length/.134))
        for i in range(count):
            p.stud(a.lerp(b,(i+.5)/count)+offset,(s,0,0),.01,"steel")


def cockpit(m):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    chin = shell(p,[(-7.152,0,.102,1.156,1.248),(-7.079,0,.324,1.067,1.376),
                 (-6.872,0,.617,.917,1.543),(-6.687,0,.795,.841,1.666),
                 (-6.493,0,.955,.796,1.681),
                 (-6.152,0,1.117,.764,1.679),(-5.779,0,1.246,.749,1.674),
                 (-5.177,0,1.356,.727,1.671),(-4.282,0,HALF,.721,1.677)],"hull",.613)
    seam(d,chin[4],.008)
    p.lathe((0,1.25,-6.824),(0,.949,-6.824),[(0,.159),(.54,.193),(.724,.215),
            (1,.189)],"armor",20,top="trim")
    p.bulb((0,.868,-6.838),(.239,.257,.254),"trim",22,11)
    p.pipe((0,.836,-6.989),(0,.836,-7.106),.118,"seal",cap="optic",n=20)
    d.pipe((0,.834,-7.099),(0,.834,-7.116),.061,"trim",cap="glass",n=16)
    d.pipe((0,.81,-6.13),(0,.729,-6.13),.072,"alloy",cap="red")
    # Narrow central windscreen post between the large outer panes. The
    # crew compartment stays open behind the sliding windows.
    p.pipe((0,1.664,-6.682),(0,2.774,-5.481),.047,"armor",n=12)
    roof = shell(p,[(-5.524,0,.408,2.728,2.789),(-5.332,0,.937,2.718,2.863),
                 (-4.993,0,1.238,2.692,2.936),(-4.319,0,1.385,2.684,3.017),
                 (-3.761,0,1.445,2.68,3.066)],"panel",.56)
    seam(d,roof[2])
    for s in SIDES:
        def at(x,y,z):
            return Vector((s*x,y,z))
        a,b = at(.015,1.664,-6.682),at(.026,2.756,-5.477)
        c,e = at(.847,2.755,-5.292),at(.911,1.656,-6.292)
        f,h = at(1.191,2.745,-5.037),at(1.241,1.652,-5.727)
        pane(p,g,[a,b,c,e],(s*.29,1.009,-1))
        pane(p,g,[e,c,f,h],(s*.841,.488,-.66))
        i,j = at(1.369,2.741,-4.319),at(HALF,1.654,-4.337)
        pane(p,g,[h,f,i,j],(s,.073,-.164))
        # Fair the curved chin into the lower seal and carry the last
        # window post out to the face of the cabin at the door jamb.
        sill = [(a,at(.015,1.205,a.z)),(e,at(.957,1.203,e.z)),
                (h,at(1.197,1.189,h.z)),(j,at(HALF,1.184,j.z))]
        for (u,v),(w,t) in zip(sill,sill[1:]):
            panel(p,[u,v,t,w],(s,.04,-.38),"hull")
        post = at(HALF+.054,SHOULDER,FRONT)
        base = at(HALF+.054,FLOOR-.113,FRONT)
        panel(p,[j,i,post,base,at(1.37,.902,j.z)],(s,.04,-.157),"hull",.061)
        # Raised side rails, divider and latch on the crew's sliding window.
        for level in (.277,.672):
            d.pipe(h.lerp(f,level),j.lerp(i,level),.012,"alloy",n=7)
        d.tube([at(1.366,1.534,-4.6),at(1.461,1.516,-4.61),
                at(1.469,1.512,-4.446),at(1.387,1.516,-4.431)],.017,"trim")
        for t in (.22,.49):
            for k in range(7):
                d.stud(j.lerp(i,k/7).lerp(base.lerp(post,k/7),t),(s,0,0),.009,"steel")
        def wiper(u,v):
            return a.lerp(e,u).lerp(b.lerp(c,u),v)+at(.004,.014,-.027)
        d.tube([wiper(.36,0),wiper(.45,.135),wiper(.237,.476)],.015,"seal")
        d.pipe(wiper(.153,.212),wiper(.296,.763),.018,"trim",n=7)
        d.pipe(at(.711,1.517,-6.485),at(.892,1.502,-6.827),.018,"alloy",tip=.009)
        d.tube([at(1.107,1.029,-5.543),at(1.463,.875,-5.547),
                at(1.466,.875,-4.65),at(1.249,1.004,-4.651)],.022,"alloy")
    d.rounded((0,1.938,-5.38),(.279,.351,1.267),"seal",.043,rotation(x=-19))
    for role,x in (("Pilot",.551),("Copilot",-.551)):
        airman(m,role,(x,FLOOR+.711,-4.965))
    seat = m.parts.pop("SeatGunner")
    seat.name = m.name+"_SeatCopilot"
    m.parts["SeatCopilot"] = seat


def cabin_side(m,s,side):
    p,d,g = m.body,m.parts["Detail"],m.parts["Glass"]
    x = s*HALF
    # LH982675 has five cabin panes and a solid panel over the sponson.
    z0,z1 = REAR,3.346
    def skin(lo,hi,bottom,top):
        p.block((x,(bottom+top)/2,(lo+hi)/2),(.107,top-bottom,hi-lo),"hull")
    bottom,top = WINDOW-.3095,WINDOW+.3095
    skin(z0,z1,FLOOR-.113,bottom)
    skin(z0,z1,top,SHOULDER)
    skin(FRONT,REAR,LINTEL,SHOULDER)
    prev = z0
    for i,z in enumerate((-2.091,-1.129,-.168,.793,1.754)):
        r = .243
        skin(prev,z-r,bottom,top)
        prev = z+r
        pts = circle(24)
        outer,cut = [],[]
        for a,b in pts:
            k = max(abs(a),abs(b))
            u,v = a/k,b/k
            outer.append(Vector((x+.054*s,WINDOW+.3095*u,z+r*v)))
            scale = .35+.65/k
            cut.append(Vector((x+.059*s,WINDOW+.266*a*scale,z+(r-.035)*b*scale)))
        for j,corner in enumerate(outer):
            panel(p,[corner,cut[j],cut[j-1],outer[j-1]],(s,0,0),"hull",.105)
        panel(g,cut,(s,0,0),"glass",.012)
        seam(p,cut,.026)
        d.rounded((x+s*.082,bottom+.031,z-.147),(.036,.038,.106),"red",.014)
        if i in (1,3,4):
            d.stud((x+s*.061,top+.146,z),(s,0,0),.028,"alloy")
            d.bar((x+s*.053,top+.059,z-.034),(x+s*.053,top+.059,z+.034),.012,.012,"ink")
    skin(prev,z1,bottom,top)
    # Skin joints land on the cabin frames between openings. Recessed
    # access plates occupy the narrow strip above the sponson.
    face = x+s*.054
    for z in FRAMES[1:]:
        lap(d,[(face,1.35,z),(face,SHOULDER-.048,z)],s,(0,0,.037))
    for y in (bottom-.062,top+.275):
        lap(d,[(face,y,z0),(face,y,z1)],s)
    for z in (-1.152,-.196,1.733):
        centre = bottom-.188
        rim = [(face+s*.009,centre+u,z+v) for u,v in (
            (-.091,-.153),(-.091,.153),(-.067,.186),(.069,.186),
            (.091,.161),(.091,-.161),(.069,-.186),(-.067,-.186))]
        panel(d,rim,(s,0,0),"panel",.016)
        seam(d,rim,.007)
        d.block((face+s*.019,centre+.042,z),(.012,.026,.085),"trim")
        for t in SIDES:
            d.stud((face+s*.009,centre-.047,z+t*.134),(s,0,0),.011,"steel")
    # Sliding leaf and glass share one pivot. The floor outside it remains
    # clear of the long sponson and forward wheel for the two rope exits.
    home = Vector((x+s*.127,FLOOR,DOOR))
    m.joint("Door"+side,(x,FLOOR,DOOR))
    q = m.joint("Slider"+side,home)
    window = m.joint("Slider"+side+"_Glass",home)
    m.joint("Slider"+side+"End",home+Vector((s*.032,0,OPENING+.056)))
    for y in (FLOOR-.044,LINTEL+.047):
        p.bar((x+.068*s,y,FRONT-.114),(x+.068*s,y,REAR+OPENING+.173),.074,.064,"trim",.017)
        d.pipe((x+.106*s,y,FRONT-.114),(x+.106*s,y,REAR+OPENING+.173),.017,"steel")
    sill,header = WINDOW-.344,WINDOW+.437
    q.block((home.x,(FLOOR+sill)/2,DOOR),(.084,sill-FLOOR,OPENING+.043),"panel")
    q.block((home.x,(header+LINTEL)/2,DOOR),(.084,LINTEL-header,OPENING+.043),"panel")
    for t in SIDES:
        q.block((home.x,(sill+header)/2,DOOR+.463*t),(.084,header-sill,.297),"panel")
    corners = [(home.x,y,DOOR+u*.316) for u,y in ((-1,sill),(1,sill),(1,header),(-1,header))]
    pane(q,window,corners,(s,0,0))
    q.tube([(home.x+s*.025,sill-.14,FRONT+.141),(home.x+s*.099,sill-.132,FRONT+.141),
            (home.x+s*.101,sill-.132,FRONT+.33),(home.x+s*.024,sill-.14,FRONT+.33)],.017,"alloy")
    q.block((home.x+.044*s,header+.128,DOOR),(.012,.057,.245),"ink")
    for y in (FLOOR+.07,header+.033):
        lap(q,[(home.x+s*.042,y,FRONT+.034),(home.x+s*.042,y,REAR-.034)],s)
    rope = (x+s*.582,LINTEL+.017,DOOR)
    m.joint("Rope"+side,rope)
    p.bar((x-s*.314,LINTEL+.078,DOOR),(rope[0],LINTEL+.078,DOOR),.089,.108,"armor",.018)
    d.bar((x-s*.089,SHOULDER+.1,DOOR),(rope[0],LINTEL+.086,DOOR),.051,.05,"steel")
    d.ring(rope,.043,.012,"alloy",rotation(x=90),18)
    d.tube([(x,FLOOR-.06,FRONT),(x+s*.178,FLOOR-.412,FRONT),
            (x+s*.178,FLOOR-.412,REAR),(x,FLOOR-.06,REAR)],.023,"steel",8)


def cabin(m):
    p,d = m.body,m.parts["Detail"]
    shell(p,[(-4.45,0,1.335,.731,FLOOR-.012),(-4.162,0,1.462,.723,FLOOR),
             (2.954,0,1.459,.74,FLOOR),(3.589,0,1.348,.902,FLOOR)],"armor",.413)
    shell(p,[(-4.284,0,1.373,2.71,3.018),(-2.842,0,1.465,2.735,3.078),
             (2.928,0,1.46,2.735,3.041),(3.487,0,1.405,2.747,3.027)],"hull",.429)
    d.block((0,FLOOR,0),(BAY_WIDTH,.032,6.704),"rubber")
    for x in (-1.039,-.483,.483,1.039):
        d.block((x,FLOOR+.021,.029),(.042,.013,6.583),"alloy")
        for i in range(10):
            d.stud((x,FLOOR+.028,-3.074+.631*i),r=.016,tile="steel")
    r = .044
    rib = BAY_WIDTH/2+r
    for z in FRAMES:
        d.tube([(-rib,FLOOR,z),(-rib,LINTEL-.181,z),(-1.149,LINTEL,z),
                (1.149,LINTEL,z),(rib,LINTEL-.181,z),(rib,FLOOR,z)],r,"alloy",8)
        for x in (-.99,.99):
            d.rounded((x,LINTEL-.051,z),(.152,.045,.145),"seal",.021,top="lamp")
    for s,side in zip(SIDES,"LR"):
        cabin_side(m,s,side)
        # The two chiefs wear the pilots' kit, braced by the forward jambs.
        seat = Vector((s*.652,FLOOR+.38,DOOR-.279))
        m.joint("SeatChief"+side,seat)
        d.rounded(seat-Vector((0,.047,0)),(.477,.105,.479),"canvas",.035)
        d.rounded(seat+Vector((-s*.21,.327,0)),(.083,.769,.481),"seal",.036)
        door_crew(m,side,s,seat,FLOOR)
    # Seven transverse troop rows. Keep the first row's aisle wider by the doors.
    n = 0
    for row in range(7):
        z = -1.953+.776*row
        seats = 3 if row==0 else 4
        for j in range(seats):
            x = (j-(seats-1)/2)*BAY_WIDTH/seats
            m.joint(f"SeatPassenger{n}",(x,FLOOR+.376,z))
            d.rounded((x,FLOOR+.338,z),(.473,.074,.438),"web",.023)
            d.rounded((x,FLOOR+.706,z+.2),(.468,.679,.059),"flight",.019,rotation(x=6))
            d.bar((x,FLOOR+.283,z+.198),(x,FLOOR+.986,z+.183),.037,.032,"canvas")
            for s in SIDES:
                d.pipe((x+s*.195,FLOOR,z+.174),(x+s*.195,LINTEL+.016,z+.206),.016,"trim",n=6)
                d.pipe((x+s*.173,FLOOR+.349,z+.118),(x+s*.089,FLOOR+.383,z-.055),.018,"scarf")
            n += 1
    assert n==27


def engines(m):
    p,d = m.body,m.parts["Detail"]
    # Wide forward paired engines feeding the common gearbox. The third
    # unit sits aft and exhausts on the opposite side to the tail rotor.
    # The aft heat shield wraps the starboard shoulder only.
    shields = {(4,(axis+i)%24):"hull" for axis in (0,12) for i in range(-2,2)}
    for row in (8,9):
        for i in range(-3,1):
            shields[row,i%24] = "armor" if row==8 and i in (-2,-1) else "hull"
    fairing = shell(p,[(-5.163,0,.467,2.75,2.888),(-4.519,0,.863,2.768,3.277),
                  (-3.922,0,1.017,2.804,3.608),(-3.496,0,1.163,2.82,3.756),
                  (-2.977,0,1.186,2.842,3.864),(-1.053,0,1.151,2.856,4.022),
                  (-.303,0,1.081,2.861,4.119),(.622,0,1.01,2.853,4.066),
                  (2.148,0,.842,2.823,3.851),(2.884,0,.81,2.81,3.575),
                  (3.53,0,.697,2.792,3.252),(4.222,0,.661,2.796,3.112)],"panel",.632,shields)
    for i in (2,3,4,5,7,8,9):
        seam(d,fairing[i],.008)
    p.lathe((0,3.898,0),(0,4.197,0),[(0,.774),(.63,.701),(.95,.62),(1,.567)],
            "armor",32,top="trim")
    d.ring((0,4.127,0),.667,.016,"alloy",n=36)
    for s in SIDES:
        axis = 0 if s>0 else 12
        for j in (-1,2):
            d.tube([r[axis-j*s] for r in fairing[4:10]],.009,"join",6)
        # Longitudinal cowling hinges and quick-release catches.
        for a,b in zip(fairing[4:9],fairing[5:10]):
            u,v = a[axis-2*s],b[axis-2*s]
            half = (v-u).normalized()*.048
            for t in (.136,.867):
                c = u.lerp(v,t)
                d.bar(c-half,c+half,.031,.032,"alloy",.005)
            catch = a[axis+s].lerp(b[axis+s],.849)
            d.rounded(catch,(.036,.051,.142),"trim",.009)
            d.rounded(catch+Vector((.017*s,0,0)),(.017,.021,.084),"steel",.006)
        # Recessed dark screen on the front shoulder of the hump.
        a,b = Vector((s*.86,3.354,-3.469)),Vector((s*.976,3.356,-3.951))
        p.lathe(a,b,[(0,.307),(.389,.345),(.857,.328),(.919,.346),(1,.336),
                (1,.298),(.945,.295)],"alloy",26,top="night")
        for j in range(-5,6):
            t = j*.049
            z = b.z+s*.24*t-.008
            h = (.295**2-t*t)**.5
            d.pipe((b.x+t,b.y-h,z),(b.x+t,b.y+h,z),.007,"steel",n=5)
        for j in range(8):
            d.block((s*1.177,3.218,-2.661+.047*j),(.027,.27,.026),"trim",.006,rotation(x=17))
        d.rounded((s*.977,3.718,-1.61),(.062,.089,.362),"alloy",.019,rotation(z=-s*26))
        for z in (-3.012,-1.31,.32,1.939):
            d.handle((s*.36,3.989-.022*(z+.183)**2,z),.186,.052,.011,"alloy",rotation(y=90))
        d.pipe((s*.817,3.42,1.642),(s*1.032,3.431,1.657),.093,"alloy",cap="night",n=18)
        exhaust(m,s,-2.79,3.522,fairing[4:6])
    exhaust(m,1,2.367,3.412,fairing[8:10])


def exhaust(m,s,z,y,cover):
    p,d = m.body,m.parts["Detail"]
    x = 1.073 if z<0 else .725
    a = Vector((x*s,y,z))
    b = a+Vector((.395*s,.072,.357))
    p.lathe(a,b,[(0,.248),(.364,.265),(.727,.243),(.941,.242),(.966,.251),(1,.246),
                 (1,.223),(.871,.222),(.533,.198)],"alloy",24,top="soot",
                 side={(i,j):"trim" if i<5 else "soot" for i in (2,3,5,6,7) for j in range(24)})
    d.pipe(a.lerp(b,.618),a.lerp(b,.633),.205,"soot",n=22)
    d.pipe(a.lerp(b,.425),a.lerp(b,.447),.267,"steel",n=24)
    # Streaks start on the actual cowling behind the pipe. Its centreline
    # is inside the shell, too far inboard to leave a stain on the paint.
    lo,hi = [ring[0 if s>0 else 12] for ring in cover]
    for aft,length in ((.305,.374),(.336,.281),(.417,.198)):
        point = lo.lerp(hi,(z+aft-lo.z)/(hi.z-lo.z))
        m.drains.append((point.x,point.y+.079,point.z+SHIFT.z,length))


def tyres(m,tag,x,z,r,b):
    """Twin tyres on one axle. Each sidewall has its own rim and hub."""
    axle = Vector((x,r,z))
    q = m.joint(tag,axle)
    q.pipe(axle-Vector((b,0,0)),axle+Vector((b,0,0)),r*.26,"steel")
    for s in SIDES:
        def at(v):
            return axle+Vector((s*b*(.751+v),0,0))
        q.lathe(at(-.5),at(.5),[(0,r*.58),(.046,r*.721),(.141,r*.944),(.246,r*.987),
                (.322,r),(.669,r),(.823,r*.958),(.895,r*.855),(1,r*.562)],"rubber",28,top="trim")
        q.lathe(at(.451),at(.546),[(0,.545*r),(.689,.521*r),(.893,.535*r),
                (1,.455*r),(.512,.421*r),(.576,.272*r),(1,.209*r)],"steel",20,top="alloy")
        for u,v in circle(7):
            q.stud(at(.51)+Vector((0,r*u*.331,r*v*.331)),(s,0,0),r*.044,"alloy")
        for t in (-.127,.122):
            q.ring(at(t),r*.986,.004,"seal",rotation(z=90),28)
    return axle


def gear(m):
    p,d = m.body,m.parts["Detail"]
    for s,tag in zip(SIDES,("Wheel00","Wheel10")):
        # Low continuous sponsons, faired into the lower corners of the
        # broad loading floor. Keep the sliding doors clear of the fore end.
        rails = shell(p,[(-1.296,s*1.363,.135,.938,1.078),
                  (-1.143,s*1.542,.335,.824,1.19),(-.968,s*1.655,.457,.767,1.318),
                  (-.685,s*1.768,.586,.72,1.415),(.123,s*1.804,.636,.731,1.487),
                  (1.488,s*1.817,.648,.733,1.504),(2.544,s*1.799,.671,.743,1.497),
                  (3.161,s*1.737,.633,.848,1.472),(3.893,s*1.559,.509,1.016,1.421),
                  (4.323,s*1.509,.226,1.224,1.366)],"hull",.676)
        for i in (2,5,7):
            seam(d,rails[i],.009)
        lap(d,[ring[0 if s>0 else 12] for ring in rails[1:-1]],s)
        d.pipe((s*2.217,1.333,1.387),(s*2.256,1.408,1.387),.093,"alloy",cap="trim",n=18)
        d.pipe((s*2.258,1.408,1.387),(s*2.27,1.425,1.387),.041,"steel",cap="seal")
        d.pipe((s*2.417,1.243,2.469),(s*2.489,1.243,2.469),.054,"trim",
               cap="red" if s<0 else "nav",n=16)
        x = s*1.998
        foot = tyres(m,tag,x,WHEEL,.354,.179)
        p.rounded((x,.781,WHEEL),(.601,.149,.943),"trim",.066)
        p.lathe(foot,(x,.903,WHEEL),[(0,.092),(.374,.089),(.408,.062),(.712,.062),
                (.766,.108),(1,.119)],"steel",18)
        d.pipe((x,.558,WHEEL),(x,.742,WHEEL),.066,"silver")
        d.pipe((x,.391,WHEEL),(s*1.656,.948,WHEEL+.37),.032,"alloy")
        d.tube([(x,.425,WHEEL-.091),(x,.539,WHEEL-.154),(x,.65,WHEEL-.103),
                (x,.764,WHEEL-.17)],.014,"seal")
    foot = tyres(m,"NoseWheel",0,-4.589,.317,.159)
    p.rounded((0,.734,-4.531),(.685,.158,1.024),"trim",.067)
    p.lathe(foot,(0,.911,-4.462),[(0,.077),(.168,.089),(.23,.061),(.471,.061),
            (.606,.113),(1,.126)],"steel",18)
    d.pipe((0,.459,-4.55),(0,.611,-4.528),.066,"silver")
    for s in SIDES:
        d.pipe((s*.057,.412,-4.583),(s*.249,.824,-4.943),.027,"alloy")
        d.bar((s*.252,.749,-4.849),(s*.224,.709,-4.133),.036,.088,"armor",.009)


def boom(m):
    p,d = m.body,m.parts["Detail"]
    # Closed, upswept cargo ramp below the rear fairing. The boom has a
    # raised drive cover along its spine and a distinct hinge at the pylon.
    ribs = shell(p,[(3.303,0,1.443,.817,3.064),(3.693,0,1.404,.942,3.074),
                 (4.454,0,1.235,1.359,3.079),(5.186,0,.94,1.778,3.048),
                 (5.91,0,.683,1.986,3.002),(6.758,0,.577,2.041,2.977),
                 (8.072,0,.483,2.068,2.948),(9.382,0,.395,2.103,2.93),
                 (9.916,0,.359,2.202,2.987)],"hull",.557)
    for i in (1,3,5,7):
        seam(d,ribs[i],.007)
    ramp = [(-1.14,.793,3.347),(1.14,.793,3.347),(.951,1.814,5.31),(-.951,1.814,5.31)]
    panel(p,ramp,(0,-1,.52),"armor",.107)
    seam(d,ramp,.016)
    for i in range(-4,5):
        d.bar((i*.217,.784,3.379),(i*.198,1.751,5.239),.038,.062,"alloy",.008)
    shell(p,[(4.062,0,.327,2.706,3.179),(5.415,0,.281,2.906,3.172),
             (8.899,0,.191,2.781,3.111),(9.882,0,.187,2.788,3.102)],"panel",.818)
    p.hull([(2.143,.611,.943,.166,0,9.512),(2.926,.58,1.194,.174,0,9.942),
            (3.815,.457,1.16,.134,0,10.948),(4.484,.382,.991,.129,0,11.548),
            (4.704,.283,.557,.083,0,11.741)],"hull")
    p.bulb((0,4.457,11.597),(.29,.286,.417),"armor",20,10)
    m.joint("TailLight",(0,4.762,11.547))
    d.pipe((0,4.671,11.547),(0,4.796,11.547),.056,"trim",cap="red",n=16)
    # Single fixed starboard tailplane, with its external diagonal brace.
    foil(p,[(.034,3.982,10.751,11.507,.127),(.587,3.963,10.822,11.549,.119),
            (2.459,3.847,11.132,11.572,.082),(2.634,3.845,11.232,11.521,.051)],1,"hull")
    p.bar((.168,3.368,10.494),(1.651,3.867,11.228),.063,.049,"alloy",.011)
    for s in SIDES:
        d.pipe((s*.256,2.298,8.831),(s*.078,1.408,9.616),.027,"alloy")
        d.pipe((s*.078,1.408,9.616),(s*.078,2.253,9.478),.018,"steel")
        lap(d,[ring[0 if s>0 else 12] for ring in ribs[1:8]],s)
    d.pipe((-.107,1.409,9.617),(.108,1.409,9.617),.034,"rubber")
    for z in (6.234,8.613):
        d.rounded((0,3.132,z),(.253,.128,.284),"armor",.043)
        d.pipe((0,3.163,z),(0,3.234,z),.043,"trim",cap="alloy")
    d.block((0,1.814,8.552),(.044,.572,.244),"armor",.018)


def z8l():
    m = airframe("Z8L","373e41","40464b","474e52",(.92,1.664,2.756,2))
    cockpit(m)
    cabin(m)
    engines(m)
    gear(m)
    boom(m)
    rotors(m,MAIN,TAIL,RADIUS,.53,6,.972,.597,TAIL_RADIUS,.245,5)
    centre(m,SHIFT)
    hub,tail = m.parts["Rotor"].pivot,m.parts["TailRotor"].pivot
    assert abs(tail.z-hub.z+RADIUS+TAIL_RADIUS-23.05)<.001
    for side in "LR":
        latch = m.parts["Door"+side].pivot
        rope = m.parts["Rope"+side].pivot
        assert abs(latch.z-rope.z)<.001 and abs(rope.x)>abs(latch.x)
        assert m.parts["Slider"+side+"End"].pivot.z-latch.z>OPENING
    m.hit("Hull",Vector((0,1.906,-.778))+SHIFT,(2*HALF,2.344,10.472))
    m.hit("Engine",Vector((0,3.359,-.612))+SHIFT,(2.176,1.187,7.748))
    breach(m,Vector((1.024,3.447,-.319))+SHIFT,.376)
    debris(m,2.334,5.826)
    return m


def master():
    z8l().build(dust=.264,service=.82,
        wear=[((s*1.468,-(DOOR+SHIFT.z),FLOOR),(2.104,1.076,6.415)) for s in SIDES],
        # Centre the paired wash below the crown so it stays on the two
        # flanks. The third outlet has its own darkened shield and runs.
        exhaust=((0,-(-2.108+SHIFT.z),3.452),(.295,1.317,3.393)))
