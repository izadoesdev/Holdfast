"""Black Hawk running gear, controls and rotors. Sources and datums in blackhawk.py."""
from math import cos, hypot, radians, sin, sqrt, tan

from armour import SIDES, Vector, circle, rotation
from apacherig import INCH, SECTION, wheel

RADIUS = 322*INCH
LENGTH = 64.80*12*INCH
# Chord, tip angles (29.75 degrees of sweep, drawn as 30), stations and taper:
# NPS UH-60L wide-chord modification, table 1.
# https://upload.wikimedia.org/wikipedia/commons/b/b1/Time_domain_validation_of_the_Sikorsky_General_Helicopter_%28GenHel%29_Flight_Dynamics_Simulation_Model_for_the_UH-60L_Wide_Chord_Blade_modification_%28IA_timedomainvalida1094513406%29.pdf#page=22
# The area-equivalent chord from solidity is narrower than the physical blade.
CHORD = 24.25*INCH
# Blade length and the 16.3 degree twist: assumption, no open source found.
SPAN = (24*12+4)*INCH
SWEEP_START = .92*RADIUS
DROOP_START = .96*RADIUS
TIP_DROP = (RADIUS-DROOP_START)*tan(radians(20))
HUB = 148*INCH
MAIN = Vector((0,3.60,0))
TAIL_RADIUS = 66*INCH
CANT = rotation(z=20)
TAIL = Vector((.389,202*INCH-TAIL_RADIUS*cos(radians(20)),LENGTH-RADIUS-TAIL_RADIUS))
TREAD = 106.6*INCH
WHEEL = -1.13
TAIL_WHEEL = WHEEL+348*INCH
HINGE = .649
# A/L static clearance is a proxy for the wide-chord blade at rest.
SAG = MAIN.y-105*INCH
AZIMUTHS = (45,135,225,315)


def gear(m):
    p,d = m.body,m.parts["Detail"]
    for s,tag in zip(SIDES,("Wheel00","Wheel10")):
        x = s*TREAD/2
        height = 13*INCH
        wheel(m,tag,Vector((x,height,WHEEL)),height,10*INCH,s)
        foot = Vector((x-s*.162,height,WHEEL))
        leg = Vector((x-s*.154,1.362,WHEEL+.028))
        p.lathe(foot,leg,[(0,.075),(.172,.065),(.214,.083),(.28,.088),(.291,.054),
                         (.544,.054),(.566,.088),(.733,.108),(.811,.099),(1,.084)],"armor",16)
        d.pipe(foot.lerp(leg,.285),foot.lerp(leg,.557),.056,"silver",n=16)
        p.pipe(foot,(x,height,WHEEL),.084,"alloy")
        p.bar((s*.812,.711,-2.464),foot,.087,.114,"panel",.018)
        p.bar((s*.911,.638,-.308),foot,.079,.091,"armor",.015)
        d.tube([(s*1.088,1.198,WHEEL),(s*1.291,.883,WHEEL+.088),
                (s*1.278,.475,WHEEL+.091),foot],.014,"seal")
        d.rounded(leg,(.294,.198,.413),"armor",.073)
        # Streamlined step near the pilot's feet, with a recessed position light.
        d.rounded((s*1.203,.981,-2.418),(.542,.218,.364),"hull",.064)
        d.pipe((s*1.409,.983,-2.574),(s*1.409,.983,-2.635),.051,"trim",
               cap="red" if s<0 else "nav",n=16)
        d.tube([(s*.917,.873,-2.826),(s*1.205,.725,-2.782),
                (s*1.205,.721,-2.496),(s*1.093,.928,-2.452)],.021,"trim",8)
    y = 7.5*INCH
    wheel(m,"TailWheel",Vector((0,y,TAIL_WHEEL)),y,6*INCH,1)
    for s in SIDES:
        a,b = (s*.174,.79,TAIL_WHEEL-.532),(s*.091,y,TAIL_WHEEL)
        p.pipe(a,b,.047,"trim",tip=.031,n=12)
        p.pipe(b,(0,y,TAIL_WHEEL),.047,"alloy")
        d.pipe((s*.103,.763,TAIL_WHEEL-.152),(s*.092,.34,TAIL_WHEEL-.112),.03,"steel")
    p.lathe((0,.828,TAIL_WHEEL-.26),(0,.333,TAIL_WHEEL-.104),
            [(0,.078),(.53,.061),(.57,.041),(1,.037)],"alloy",12)


def blade(m,i,a):
    turn = rotation(y=a)

    def at(r,h=0,q=0):
        return MAIN+turn@Vector((r,h,q))

    hub,d = m.parts["Rotor"],m.parts["Rotor_Detail"]
    b = m.joint("Blade"+str(i),at(HINGE))
    if i==0:
        m.joint("BladeRest",at(RADIUS,-SAG))
    hub.lathe(at(.146),at(HINGE),[(0,.137),(.44,.132),(.55,.151),(.69,.149),
              (.738,.099),(.935,.118),(1,.106)],"alloy",16)
    for s in SIDES:
        hub.bar(at(.207,s*.079),at(.662,s*.071),.211,.044,"trim",.011)
        d.pipe(at(.572,-.106,s*.075),at(.572,.104,s*.075),.019,"steel")
        d.tube([at(.107,.112),at(.306,.143,s*.081),at(.604,.122,s*.082),
                at(.753,.062,s*.05)],.008,"seal")
    hub.pipe(at(HINGE,0,-.142),at(HINGE,0,.142),.052,"steel",n=12)
    d.bar(at(.385),at(.462,0,-.221),.047,.055,"alloy")
    d.pipe(at(.462,0,-.221),at(.301,-.372,-.162),.023,"steel")
    d.pipe(at(.414,.016,.131),at(.217,-.03,.566),.034,"trim")
    b.lathe(at(.62),at(1.173),[(0,.091),(.15,.097),(.34,.074),(.43,.079),
            (.47,.105),(.79,.085),(1,.061)],"carbon",16)
    # The 30 degree sweep is measured on the quarter-chord line. Centre the
    # section around that line as the outer eight percent tapers to 60% chord.
    layers = []
    for r,c,h in ((.884,.205,.081),(1.035,.364,.06),(1.32,CHORD,.043),
                  (2.64,CHORD,.036),(4.11,CHORD,.033),(5.95,CHORD,.031),
                  (SWEEP_START,CHORD,.027),(DROOP_START,CHORD,.023),(RADIUS,CHORD,.019)):
        swept = max(0,r-SWEEP_START)
        taper = .4*c*swept/(RADIUS-SWEEP_START)
        q = swept*tan(radians(30))-.25*taper
        c -= taper
        t = (r-HINGE)/(RADIUS-HINGE)
        bend = -(SAG-TIP_DROP)*(.42*t+.58*t*t)-max(0,r-DROOP_START)*tan(radians(20))
        angle = radians(16.3*(RADIUS-r)/SPAN-2)
        layer = []
        for u,v in SECTION:
            z = q+cos(angle)*u*c+sin(angle)*v*h
            y = bend+cos(angle)*v*h-sin(angle)*u*c
            layer.append(at(sqrt(r*r-z*z),y,z))
        layers.append(layer)
    first = len(b.faces)
    # Use the matte weave finish on the blade skin. Keep a narrow, slightly
    # smoother erosion strip without the exposed alloy highlight at grazing angles.
    b.sweep(layers,"canvas","trim",side={(j,k):"carbon" for j in range(2,len(layers)-1)
            for k in (0,len(SECTION)-1)})
    b.smooth.extend(range(first+1,len(b.faces)-1))
    assert abs(max(hypot(v.x,v.z) for v in b.verts)-RADIUS)<.001


def rotors(m):
    p = m.body
    hub = m.joint("Rotor",MAIN)
    d = m.joint("Rotor_Detail",MAIN)
    p.lathe((0,2.792,0),MAIN,[(0,.366),(.15,.259),(.21,.233),(.25,.155),
            (.64,.142),(.75,.174),(1,.174)],"alloy",32)
    p.pipe((0,3.128,0),(0,3.337,0),.15,"steel",n=24)
    hub.lathe((0,3.142,0),(0,3.252,0),[(0,.214),(.21,.351),(.8,.365),(1,.322)],"trim",28)
    hub.lathe((0,3.434,0),(0,HUB,0),[(0,.174),(.436,.306),(.674,.308),(.789,.211),
              (.94,.199),(1,.131)],"trim",28,top="alloy")
    for a,b in circle(12):
        d.stud((a*.168,HUB-.017,b*.168),r=.014,tile="steel")
    for i,angle in enumerate(AZIMUTHS):
        blade(m,i,angle)

    def shaft(x):
        return TAIL+CANT@Vector((x,0,0))

    m.joint("TailAxis",shaft(.134))
    p.lathe(shaft(-.542),shaft(-.048),[(0,.252),(.566,.256),(.634,.147),
            (.89,.093),(1,.084)],"armor",24)
    t = m.joint("TailRotor",TAIL)
    t.pipe(shaft(-.073),shaft(.113),.093,"alloy",cap="steel",n=20)
    for angle in AZIMUTHS:
        turn = CANT@rotation(x=angle)
        def at(x,r,w=0):
            return TAIL+turn@Vector((x,r,w))
        t.pipe(at(0,.068),at(0,.38),.054,"trim",tip=.044)
        t.pipe(at(-.051,.237),at(.068,.237),.027,"steel")
        t.pipe(at(.073,.245),at(.124,.073,.065),.014,"steel")
        t.sweep([[at(-v*h,sqrt(r*r-(u*c)**2),u*c) for u,v in SECTION]
                 for r,c,h in ((.276,.091,.036),(.368,.179,.029),(.493,.246,.022),
                               (TAIL_RADIUS-.059,.245,.018),(TAIL_RADIUS,.229,.014))],
                "carbon","alloy",side={(j,0):"steel" for j in range(4)})
