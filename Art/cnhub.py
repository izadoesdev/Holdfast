"""Shared PLA aircraft finishes and articulated rotor hardware, in metres."""
from math import cos, hypot, radians, sin, sqrt

from armour import Assembly, SIDES, Vector, rotation
from apacherig import SECTION


def airframe(name,hull,panel,deck,screen):
    m = Assembly(name,dict(hull=hull,panel=panel,armor="30353a",trim="262b2c",carbon="282b2b",
        seal="141719",join="1d2123",ink="bcbcb0",night="0c1011",rubber="242324",tyre="1d1f20",soot="161718",
        steel="717472",alloy="4b5053",silver="a6a9a8",store="474e49",amber="bc9238",
        helmet="606463",skin="bf8f6a",scarf="464533",flight="465447",web="363e34",
        display="113e37",nav="268567",glass="355155",canvas="303c37"),screen=screen,
        deck=dict(hull=deck,panel=deck,armor="383c3e"))
    m.airborne = True
    m.joint("Detail")
    m.joint("Glass")
    return m


def rotors(m,hub,tail,radius,chord,blades,hinge,sag,tail_radius,tail_chord,tail_blades):
    """The hub carries the dampers. Each pitch cuff and spar hinges at its own pin."""
    p,d = m.body,m.parts["Detail"]
    h = m.joint("Rotor",hub)
    links = m.joint("Rotor_Detail",hub)
    def shaft(y):
        return hub+Vector((0,y,0))
    p.lathe(shaft(-.53),shaft(-.08),[(0,.228),(.26,.22),(.33,.155),(.79,.124),(.86,.165),
            (.93,.165),(1,.143)],"alloy",20)
    p.pipe(shaft(-.235),shaft(-.196),.302,"trim",cap="steel",n=30)
    h.pipe(shaft(-.193),shaft(-.155),.298,"alloy",cap="steel",n=30)
    h.lathe(shaft(-.162),shaft(.119),[(0,.137),(.18,.141),(.25,.261),(.71,.257),
            (.77,.292),(.93,.292),(1,.237)],"alloy",28,top="steel")
    if blades==5:
        h.bulb(shaft(.184),(.346,.096,.346),"panel",32,9)
    else:
        h.pipe(shaft(.107),shaft(.184),.154,"armor",cap="alloy",n=24)
        # Shallow overhanging cap above the six cuffs on LH953828.
        h.bulb(shaft(.203),(.423,.072,.423),"panel",32,9)
    for i in range(blades):
        angle = 90/blades+i*360/blades
        turn = rotation(y=angle)
        def at(radius,y=0,z=0):
            return hub+turn@Vector((radius,y,z))
        b = m.joint(f"Blade{i}",at(hinge))
        if not i:
            m.joint("BladeRest",at(radius,-sag))
        h.pipe(at(.166),at(hinge),.085,"trim",n=14)
        h.pipe(at(hinge,0,-.123),at(hinge,0,.123),.069,"alloy",cap="steel",n=12)
        for s in SIDES:
            h.bar(at(.193,.073*s),at(hinge,.073*s),.147,.045,"steel",.017)
            links.pipe(at(hinge-.118,-.104,.051*s),at(hinge-.118,.117,.051*s),.018,"trim",cap="silver")
            links.pipe(at(.197,-.162,.053*s),at(.197,.133,.053*s),.020,"steel")
        links.pipe(at(.239,-.176,.101),at(hinge-.097,.01,.232),.016,"silver")
        links.bar(at(hinge-.097,.01,.232),at(hinge-.111),.041,.043,"alloy")
        links.tube([at(.254,.092),at(.351,.151,-.057),at(hinge+.051,.134,-.086),
                    at(hinge+.124,.043,-.075)],.009,"seal")
        d.pipe(at(.223,-.222),at(.305,-.424),.021,"steel")
        # Feather spindle, paired attachment bolts and a twisted closed airfoil.
        b.lathe(at(hinge-.016),at(hinge+.416),[(0,.063),(.16,.086),(.43,.089),
                (.52,.108),(.76,.093),(1,.059)],"trim",16)
        b.pipe(at(hinge+.124),at(hinge+.162),.098,"steel",n=16)
        for s in SIDES:
            b.pipe(at(hinge+.44,-.059,.073*s),at(hinge+.44,.063,.073*s),.023,"alloy",cap="silver")
        rings = []
        for t,k in ((.049,.39),(.071,.62),(.101,.95),(.135,1),(.22,1),(.35,1),(.51,1),
                    (.68,1),(.79,1),(.91,1),(.971,1),(.988,.98),(1,.83)):
            r = hinge+t*(radius-hinge)
            pitch = radians(9-11*t)
            sweep = chord*(.074*min(1,t/.126)+max(0,t-.971)*(9 if blades==5 else 2))
            bend = -sag*t*(.42+.58*t)
            rim = []
            for u,v in SECTION:
                thick = chord*(.056+.073*max(0,1-t/.15))
                q = sweep+cos(pitch)*u*chord*k+sin(pitch)*v*thick
                rim.append(at(sqrt(r*r-q*q),bend-sin(pitch)*u*chord*k+cos(pitch)*v*thick,q))
            rings.append(rim)
        first = len(b.faces)
        b.sweep(rings,"carbon","alloy",side={(j,k):"alloy" for j in range(2,len(rings)-1)
                                            for k in (0,len(SECTION)-1)})
        b.smooth.extend(range(first+1,len(b.faces)-1))
        assert abs(max(hypot(v.x-hub.x,v.z-hub.z) for v in b.verts)-radius)<.001
    # Separate shaft reference for the tail disc and its exposure arc.
    out = 1 if tail.x>0 else -1
    def axle(x):
        return tail+Vector((out*x,0,0))
    m.joint("TailAxis",axle(-.2))
    p.lathe(axle(-abs(tail.x)),axle(-.075),[(0,.182),(.26,.172),(.43,.133),
            (.59,.144),(.71,.094),(1,.081)],"armor",16,top="steel")
    t = m.joint("TailRotor",tail)
    t.pipe(axle(-.093),axle(.133),.094,"alloy",cap="steel",n=20)
    # LH96101 in profile shows two opposed pairs about 48 degrees apart.
    # The absolute parked phase is arbitrary. The Z-8 retains even spacing.
    for i in range(tail_blades):
        angle = 180*(i//2)+48*(i%2) if tail_blades==4 else i*360/tail_blades
        turn = rotation(x=18+angle)
        def link(x,r,z=0):
            return tail+turn@Vector((x,r,z))
        t.pipe(link(0,.048),link(0,.334),.049,"alloy",tip=.035)
        t.pipe(link(-.062,.178),link(.058,.178),.023,"steel")
        t.pipe(link(.093*out,.066,.027),link(.054*out,.194,.083),.012,"steel")
        t.sweep([[link(-v*h,sqrt(r*r-(u*c)**2),u*c) for u,v in SECTION]
                 for r,c,h in ((.24,.088,.029),(.315,.133,.026),(.421,tail_chord,.019),
                    (tail_radius-.064,tail_chord,.014),(tail_radius,tail_chord*.93,.012))],
                "carbon","alloy",side={(j,0):"steel" for j in range(4)})


def centre(m,shift):
    """The drawing datum is the mast. The vehicle datum is the body midpoint."""
    for tag,part in m.parts.items():
        if tag:
            part.pivot += shift
        part.verts = [Vector(v)+shift for v in part.verts]
        if tag.startswith("Wheel") or tag in ("TailWheel","NoseWheel"):
            # Isolate the tyre and bead from the height-based sand pass on
            # rubber flooring and lower trim. Keep the cast metal hub.
            wheel = {"rubber":"tyre","trim":"seal"}
            part.finishes = [wheel.get(k,k) for k in part.finishes]
            assert abs(min(v.y for v in part.verts))<.001,tag
        assert not set(part.finishes)-m.paint.keys(),part.name
    m.copies = [(tag,source,Vector(pivot)+shift,angle) for tag,source,pivot,angle in m.copies]
