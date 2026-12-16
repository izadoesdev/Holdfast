"""Free Towns public works fleet. Forward is -Z, deck height is 1.22 m."""
from free_rural import pressed_wheel
from machines import fender
from mesh import Model, rotation

SIDES = (-1, 1)


def running_gear(m, stations, radius=.53, pressed=False):
    for i,z in enumerate(stations):
        m.block((0,radius,z),(2,.22,.24),"coal")
        for s in SIDES:
            tyre=m.joint(f"Wheel{int(s>0)}{i}",(s*.98,radius,z))
            if pressed:
                pressed_wheel(tyre,.42)
                continue
            tyre.lathe((s*.77,radius,z),(s*1.19,radius,z),
                    [(0,radius*.83),(.12,radius),(.86,radius),(1,radius*.85)],
                    "tire",16)
            tyre.pipe((s*1.18,radius,z),(s*1.21,radius,z),radius*.57,"steel",cap="zinc",n=12)
            tyre.pipe((s*1.2,radius,z),(s*1.24,radius,z),radius*.26,"alloy",cap="steel",n=8)


def cab(m, z, paint, light):
    m.rounded((0,1.52,z),(2.32,.86,2.16),paint,.09)
    m.hull([(1.92,2.29,2.12,.12,0,z),(2.85,2.18,1.91,.12,0,z+.08)],
           "glass",side={(0,i):paint for i in (1,3,5,7)})
    m.rounded((0,2.89,z+.06),(2.32,.16,2.12),paint,.065)
    m.bar((0,1.94,z-1.06),(0,2.85,z-.87),.065,.06,paint)
    m.block((0,1.48,z-1.08),(1.36,.54,.06),"vent")
    m.block((0,2.98,z+.18),(1.16,.04,1.06),"ochre")
    for x in (-.3,0,.3):
        m.block((x,3.006,z+.18),(.14,.02,.74),"cream")
    for s in SIDES:
        m.block((s*.93,1.38,z-1.08),(.31,.17,.07),"lamp")
        m.block((s*1.13,2.39,z+.42),(.075,.95,.095),paint)
        m.block((s*1.16,1.74,z+.28),(.055,.06,.26),"alloy")
        m.bar((s*1.09,2.58,z-.64),(s*1.39,2.53,z-.83),.045,.045,"alloy")
        m.block((s*1.38,2.41,z-.83),(.15,.35,.12),"coal",.04)
        if light:
            m.pipe((s*.84,2.95,z-.61),(s*.84,3.15,z-.61),.112,light,.09,n=8)


def mirror_and_wiper(m, s):
    m.detail.bar((s*.17,1.969,-3.798),(s*.878,2.26,-3.741),.032,.035,"coal")
    m.detail.block((s*1.38,2.41,-3.506),(.12,.301,.022),"silver")


def coachwork(m, paint):
    fender(m,1.19,-.86,3.74,2.32,.55,1.215,.61,paint)
    m.rounded((0,2.819,-3.703),(2.312,.094,.438),"cream",.04,cut=.12)
    m.block((0,1.823,-3.822),(2.044,.074,.07),"cream")
    for y in (1.235,1.725):
        m.block((0,y,-3.857),(1.403,.049,.042),"steel")
    for i in range(5):
        m.detail.block((0,1.313+i*.084,-3.855),(1.31,.025,.027),"alloy")
    for s in SIDES:
        m.block((s*.925,1.407,-3.814),(.403,.323,.066),"alloy",.03)
        m.block((s*.93,1.548,-3.849),(.272,.065,.041),"yellow")
        mirror_and_wiper(m,s)
        m.block((s*1.212,.801,-1.301),(.157,.083,.853),"steel",top="vent")
        m.block((s*.989,.509,2.978),(.452,.468,.063),"tire")
        m.detail.block((s*.989,.682,3.016),(.433,.065,.03),"rust")


def truck(name, paint, tandem=False, light="yellow"):
    m = Model("Free"+name)
    coach = name in ("DistrictBus","FireEngine")
    pressed = coach or name in ("WaterTender","TowTruck","CraneTruck","Kitchen","MobileHospital")
    stations = (-2.55,1.55,2.79) if tandem else (-2.55,2.32)
    running_gear(m,stations,pressed=pressed)
    m.block((0,.84,0),(1.49,.56,7.5),"alloy",.1)
    m.block((0,1.15,1.1),(2.4,.14,5.4),"steel",.06)
    cab(m,-2.74,paint,light)
    if pressed:
        fender(m,1.19,-3.78,-1.69,stations[0],.55,1.225,.61,paint)
    if coach:
        coachwork(m,paint)
    elif pressed:
        m.rounded((0,2.824,-3.707),(2.293,.112,.39),paint,.039,cut=.13)
        for i in range(4):
            m.detail.block((0,1.32+i*.108,-3.854),(1.3,.034,.026),"steel")
        for s in SIDES:
            mirror_and_wiper(m,s)
            m.block((s*.98,.69,stations[-1]+.61),(.45,.82,.052),"tire")
            m.detail.block((s*.98,1.01,stations[-1]+.64),(.43,.083,.032),"rust")
    for s in SIDES:
        m.block((s*.99,.79,-1.29),(.53,.52,.96),"steel",.06)
        m.block((s*1.1,.56,-1.32),(.31,.09,.91),"coal")
        m.block((s*.98,1,3.77 if coach else 3.74),(.36,.14,.09),"red")
    for z in (-3.82,3.77):
        m.block((0,.8,z),(2.38,.27,.21),"alloy",.08)
        m.block((0,.82,z+.11*(1 if z>0 else -1)),(.57,.15,.03),"hazard")
    return m


def ladder(m, x, y, z, length):
    for s in SIDES:
        m.block((x+s*.28,y,z),(.065,.115,length),"silver")
    for i in range(int(length/.36)):
        m.block((x,y,z-length/2+.2+i*.36),(.56,.052,.065),"steel")


def fire_engine():
    m = truck("FireEngine","red",light="red")
    m.rounded((0,2.05,1.07),(2.36,1.66,5.22),"red",.08)
    m.rounded((0,3.022,-3.338),(1.833,.12,.286),"alloy",.042)
    m.block((0,3.107,-3.338),(.853,.091,.192),"lamp",.04)
    m.block((0,1.975,3.683),(1.812,1.236,.068),"alloy",.032)
    m.block((0,1.143,3.828),(2.24,.106,.335),"steel",.047,top="vent")
    for s in SIDES:
        for z in (-.68,.86,2.4):
            m.block((s*1.18,2.13,z),(.046,1.25,1.435),"alloy")
            m.block((s*1.206,2.13,z),(.032,1.329,1.146),"zinc",rot=rotation(x=90))
            m.block((s*1.235,1.621,z),(.045,.065,.53),"alloy")
        m.block((s*1.18,1.39,1.06),(.04,.105,4.94),"cream")
        m.block((s*1.196,1.091,.391),(.036,.098,2.391),"cream")
        m.tube([(s*.998,2.85,-1.355),(s*.998,3.096,-1.355),
                (s*.998,3.096,3.476),(s*.998,2.85,3.476)],.046,"steel")
        for z in (-.971,1.09,3.169):
            m.pipe((s*.69,2.99,z-.052),(s*.69,2.99,z+.052),.135,"rust",n=10)
            m.detail.pipe((s*.998,2.855,z),(s*.998,3.099,z),.031,"alloy",n=6)
        m.detail.tube([(s*1.027,1.297,3.657),(s*1.027,1.389,3.82),
                       (s*1.027,2.603,3.82),(s*1.027,2.684,3.657)],.032,"silver")
        for y in (1.64,2.06):
            m.pipe((s*.65,y,3.65),(s*.65,y,3.84),.146,"steel",cap="coal")
            m.detail.pipe((s*.65,y,3.768),(s*.65,y,3.813),.174,"silver",n=8)
        m.pipe((s*.69,2.99,-1.33),(s*.69,2.99,3.47),.116,"coal",cap="silver")
    ladder(m,0,2.935,1.08,4.98)
    ladder(m,0,3.046,.786,4.391)
    return m


def tender():
    m = truck("WaterTender","band",True)
    m.lathe((0,2.36,-1.5),(0,2.36,3.6),
            [(0,.74),(.014,.93),(.042,1.04),(.065,1.065),(.935,1.065),
             (.958,1.04),(.986,.93),(1,.74)],"band",24)
    # Each saddle carries the tank strap and both hose clips down to the deck.
    for z in (-.98,1.02,3.02):
        m.pipe((0,2.36,z-.065),(0,2.36,z+.065),1.092,"steel",n=24)
        m.block((0,1.275,z),(2.34,.15,.19),"alloy",.04)
        for s in SIDES:
            m.bar((s*.33,1.28,z),(s*.83,1.62,z),.19,.18,"alloy")
            m.pipe((s*1.06,1.45,z-.05),(s*1.06,1.45,z+.05),.135,"rust",n=10)
    for z in (0,2.08):
        m.pipe((0,3.32,z),(0,3.52,z),.37,"alloy",n=12)
        m.pipe((0,3.49,z),(0,3.57,z),.405,"steel",cap="silver",n=12)
    for s in SIDES:
        m.pipe((s*1.06,1.45,-1.18),(s*1.06,1.45,-1.39),.14,"steel",cap="coal")
        m.tube([(s*1.06,1.45,-1.23),(s*1.06,1.45,3.47),(s*.84,1.45,3.69),
                (s*.36,1.45,3.69),(s*.36,1.84,3.54)],.108,"coal",8)
        m.tube([(s*.27,2.06,3.56),(s*.27,2.06,3.76),(s*.27,3.45,3.76),
                (s*.27,3.45,3.23),(s*.27,3.31,3.23)],.038,"steel")
    for y in (2.13,2.51,2.89,3.27):
        m.bar((-.27,y,3.76),(.27,y,3.76),.054,.076,"silver")
    m.pipe((0,1.86,3.53),(0,1.86,3.89),.17,"steel",cap="yellow")
    return m


def refuse():
    m = truck("Refuse","olive",True)
    m.hull([(1.22,2.1,4.04,.12,0,.58),(1.69,2.42,4.26,.16,0,.6),
            (3.06,2.42,4.26,.16,0,.6),(3.44,2.04,4,.13,0,.6)],"olive")
    m.rounded((0,2.3,3.06),(2.32,2.19,1.02),"yellow",.12,rotation(-16))
    m.block((0,1.79,3.76),(1.91,1.05,.12),"night",rot=rotation(-16))
    m.block((0,1.27,3.94),(2.31,.19,.38),"hazard")
    for s in SIDES:
        for z in (-1.1,-.05,1,2.05):
            m.bar((s*1.21,1.67,z),(s*1.21,3.07,z+.29),.083,.11,"alloy")
        m.pipe((s*1.14,3.13,2.57),(s*1.14,1.48,3.86),.098,"steel")
    return m


def tipper(name):
    m = truck(name,"yellow")
    for s in SIDES:
        m.block((s*1.12,1.65,1.08),(.13,.86,5.28),"ochre")
        m.block((0,1.65,1.08+s*2.57),(2.18,.86,.14),"yellow")
        for z in (-1.39,-.15,1.09,2.33,3.57):
            m.block((s*1.19,1.66,z),(.07,.89,.092),"yellow")
    m.hull([(1.21,2.1,4.99,.19,0,1.08),(1.91,2.05,4.87,.28,0,1.08),
            (2.35,.79,2.51,.31,0,.78)],"rock1")
    return m


def blade(m, z, width):
    m.hull([(.085,width,.15,.04,0,-.19),(.53,width,.18,.04,0,.02),
            (1.02,width,.14,.04,0,-.11)],"yellow",origin=(0,0,z))
    m.block((0,.115,z-.26),(width,.16,.081),"steel")
    for s in SIDES:
        m.block((s*(width/2-.05),.58,z-.14),(.11,.99,.52),"ochre",.05)


def grader():
    m = Model("FreeGrader")
    running_gear(m,(-3.68,1.92,3.39),.68)
    m.block((0,.94,2.22),(1.42,.64,3.82),"alloy")
    first = len(m.verts)
    cab(m,1.04,"yellow","yellow")
    for vertex in m.verts[first:]:
        vertex.y += .41
    m.block((0,1.34,1.04),(1.37,.39,2.07),"alloy")
    m.rounded((0,1.79,3.13),(1.69,1.13,2.13),"yellow",.14,top="vent")
    m.pipe((-.56,2.28,3.54),(-.56,2.96,3.54),.084,"coal")
    m.bar((0,1.01,-3.68),(0,1.95,-2.96),.51,.46,"yellow")
    m.bar((0,1.95,-2.96),(0,1.43,.3),.51,.46,"yellow")
    m.block((0,.8,-3.68),(.68,.61,.59),"steel")
    m.pipe((0,1.01,-1.44),(0,1.82,-1.44),.27,"alloy")
    m.pipe((0,.91,-1.44),(0,1.12,-1.44),.74,"steel",n=12)
    for s in SIDES:
        m.pipe((s*.22,1.78,-1.74),(s*1.08,.58,-1.46),.088,"steel")
        m.block((s*.99,1.44,2.7),(.69,.11,3.02),"ochre",.12)
    blade(m,-1.44,3.83)
    return m


def recovery(crane):
    m = truck("CraneTruck" if crane else "TowTruck","yellow" if crane else "red",crane)
    for s in SIDES:
        m.rounded((s*.93,1.48,1.08),(.52,.54,5.24),"alloy",.05)
        for z in (-.83,.46,1.75,3.04):
            m.block((s*1.19,1.49,z),(.04,.39,1.18),"steel")
            m.block((s*1.22,1.56,z),(.04,.07,.31),"coal")
    if crane:
        m.pipe((0,1.21,2.56),(0,1.82,2.56),.81,"steel",n=12)
        m.rounded((0,2.12,2.79),(1.85,.68,1.78),"yellow",.09)
        m.rounded((-.67,2.83,2.41),(.87,1.27,1.42),"glass",.08,top="yellow")
        m.rounded((-.67,3.46,2.41),(.95,.13,1.51),"yellow",.048)
        m.block((-1.104,2.83,2.74),(.065,1.18,.09),"ochre")
        m.pipe((-.04,2.5,3.13),(.86,2.5,3.13),.24,"alloy",cap="rust")
        # Carry the folded boom on a rest behind the cab for the whole road trip.
        m.block((.41,2.25,-1.05),(.26,2.08,.28),"alloy")
        m.block((.41,3.29,-1.05),(.98,.22,.38),"ochre",.04)
        m.bar((.41,2.41,3.13),(.41,3.67,-.97),.77,.74,"yellow")
        m.bar((.41,3.59,-.84),(.41,4.36,-3.35),.51,.48,"alloy")
        m.pipe((.41,2.27,1.97),(.41,3.17,-.46),.14,"silver")
        m.pipe((.11,4.31,-3.32),(.71,4.31,-3.32),.25,"yellow",cap="alloy",n=12)
        m.block((.41,3.94,-3.32),(.39,.34,.25),"hazard")
        for z in (-.19,3.65):
            m.block((0,1.13,z),(2.72,.16,.21),"alloy",.035)
            for s in SIDES:
                m.pipe((s*1.31,1.01,z),(s*1.31,1.68,z),.146,"yellow")
                m.pipe((s*1.31,.955,z),(s*1.31,1.04,z),.2,"steel")
    else:
        m.block((0,1.69,-.87),(1.38,.98,1.02),"red",.08)
        m.pipe((-.55,2.18,-.84),(.55,2.18,-.84),.31,"steel")
        m.pipe((-.71,1.37,.16),(.71,1.37,.16),.19,"alloy")
        m.pipe((-.32,2.92,3.19),(.32,2.92,3.19),.18,"steel",cap="rust",n=12)
        for s in SIDES:
            m.pipe((s*.46,2.18,-.84),(s*.58,2.18,-.84),.365,"alloy",cap="rust")
            m.bar((s*.53,1.37,.16),(s*.14,2.92,3.19),.26,.28,"red")
            m.pipe((s*.42,1.18,1.85),(s*.21,2.67,2.69),.086,"silver")
            m.pipe((s*.42,1.18,1.85),(s*.294,2.074,2.354),.135,"alloy",cap="steel")
            m.block((s*.8,.57,4.34),(.22,.19,.83),"yellow")
        m.tube([(0,2.48,-.88),(0,3.11,3.16),(0,3.07,3.32),
                (0,2.98,3.38),(0,1.58,3.68)],.047,"coal")
        m.block((0,1.39,3.62),(.52,.36,.22),"alloy",.035)
        m.block((0,1.52,3.68),(.29,.29,.22),"yellow")
        m.block((0,.59,3.87),(.39,.24,1.09),"steel")
        m.block((0,.56,4.29),(2.1,.23,.25),"alloy")
    return m


def mixer():
    m = truck("Mixer","cream",True)
    m.lathe((0,2.31,-1.36),(0,3.04,3.22),
            [(0,.51),(.18,1.07),(.44,1.17),(.51,1.17),(.88,.49),(1,.49)],
            "cream",16,top="night",side={(2,i):"ochre" for i in range(16)})
    m.block((0,1.72,-1.06),(1.43,1.01,.72),"alloy",.1)
    for s in SIDES:
        m.bar((s*.85,1.21,2.65),(s*.46,3.22,2.94),.18,.19,"yellow")
        m.bar((s*.26,2.54,3.06),(s*.26,1.32,4.31),.091,.22,"steel")
    m.bar((0,2.46,3.01),(0,1.24,4.26),.54,.095,"alloy")
    m.pipe((0,3.19,3.18),(0,3.98,3.18),.25,"steel",.73,cap="coal")
    return m


def generator():
    m = truck("Generator","olive")
    m.rounded((0,2.05,.56),(2.24,1.66,4.13),"olive",.08,top="vent")
    for s in SIDES:
        m.block((s*1.12,2.08,-.51),(.045,1.26,1.46),"vent")
        for z in (.83,1.91):
            m.block((s*1.12,2.06,z),(.05,1.38,1.01),"alloy")
            m.block((s*1.16,2.07,z-.32),(.05,.36,.07),"silver")
        m.pipe((s*.68,2.86,-1.18),(s*.68,3.56,-1.18),.104,"steel",cap="night")
        m.block((s*.84,1.6,3.17),(.13,.86,.54),"yellow")
        m.pipe((s*.69,1.91,3.17),(s*.79,1.91,3.17),.58,"steel")
    m.pipe((-.71,1.91,3.17),(.71,1.91,3.17),.49,"coal",n=14)
    return m


def utility():
    m = truck("UtilityTruck","band")
    for s in SIDES:
        m.rounded((s*.9,1.68,1.08),(.55,.92,5.18),"cream",.06)
        for z in (-1.21,3.28):
            m.block((s*.93,2.59,z),(.09,1.07,.1),"alloy")
        for z in (-.84,.43,1.7,2.97):
            m.block((s*1.18,1.68,z),(.04,.75,1.18),"band")
            m.block((s*1.21,1.86,z),(.04,.074,.28),"silver")
    for z in (-1.21,3.28):
        m.block((0,3.09,z),(2.11,.1,.1),"steel")
    ladder(m,-.49,3.19,1.04,5.52)
    for x in (.25,.52,.79):
        m.pipe((x,3.23,-1.71),(x,3.23,3.84),.102,"zinc",cap="coal",n=8)
    m.block((0,1.64,-.82),(1.28,.86,1.33),"crate",.05)
    return m


def service(name):
    hospital = name == "MobileHospital"
    m = truck(name,"cream",hospital,"red" if hospital else None)
    m.rounded((0,2.34,1.08),(2.43,2.24,5.26),"cream",.11)
    for s in SIDES:
        m.block((s*1.215,1.58,1.08),(.04,.21,5.02),"badge")
        m.block((s*1.2,3.321,1.08),(.102,.093,5.21),"alloy")
        m.block((s*.53,2.26,3.718),(1.02,1.94,.048),"zinc")
        m.block((s*.53,2.72,3.75),(.77,.53,.04),"glass")
        m.block((s*1.104,2.26,3.715),(.106,1.89,.091),"badge")
        for y in (1.61,2.97):
            m.detail.block((s*1.015,y,3.778),(.23,.095,.066),"alloy")
        m.detail.tube([(s*.17,1.82,3.73),(s*.17,1.89,3.86),
                       (s*.17,2.16,3.86),(s*.17,2.23,3.73)],.029,"steel")
        m.block((s*.94,3.339,3.674),(.22,.09,.094),"red")
    m.block((0,1.16,3.88),(2,.115,.35),"steel",top="vent")
    if hospital:
        m.block((0,3.46,.26),(1.95,.04,1.95),"cream",top="aid")
        m.rounded((0,3.56,2.62),(1.57,.26,1.14),"zinc",.06,top="vent")
        for s in SIDES:
            m.block((s*1.22,2.46,.31),(.055,1.36,1.36),"aid")
            for z in (-1.01,1.95,2.86):
                m.block((s*1.22,2.79,z),(.059,.64,.83),"alloy")
                m.block((s*1.25,2.79,z),(.033,.52,.73),"glass")
                m.detail.block((s*1.27,2.691,z),(.022,.304,.72),"frost")
            m.pipe((s*.54,3.45,2.62),(s*.54,3.775,2.62),.256,"cream",cap="vent",n=12)
            m.block((s*.53,1.83,3.747),(.62,.62,.046),"aid")
    else:
        # This kitchen stays on the road. Latch the counters against the van
        # and wind the awnings onto their rollers above the serving hatches.
        m.rounded((0,3.54,.78),(1.53,.26,3.31),"alloy",.076,top="vent")
        for z in (-.45,.36,1.17,1.98):
            m.block((0,3.671,z),(1.38,.072,.085),"steel")
        for s in SIDES:
            m.block((s*1.22,2.46,.77),(.04,1.11,3.68),"night")
            for z in (-.14,1.68):
                m.block((s*1.24,2.714,z),(.045,.49,1.72),"glass")
                m.block((s*1.25,2.176,z),(.094,.56,1.74),"olive",.025)
                m.detail.block((s*1.303,2.324,z),(.044,.054,.32),"silver")
            x = s*1.286
            m.pipe((x,1.894,-1.12),(x,1.894,2.66),.063,"steel",n=8)
            m.pipe((x,3.075,-1.16),(x,3.075,2.7),.131,"canvas",cap="alloy",n=12)
            for z in (-.91,.77,2.45):
                m.pipe((x,3.075,z-.055),(x,3.075,z+.055),.151,"web",n=12)
                m.detail.block((x,2.147,z),(.089,.57,.08),"steel")
            m.lathe((s*.68,3.42,2.97),(s*.68,4.13,2.97),
                    [(0,.24),(.21,.24),(.24,.14),(.77,.14),(.8,.25),(1,.075)],"alloy",12,top="steel")
    return m


def bus():
    m = truck("DistrictBus","band",light=None)
    m.rounded((0,2.008,1.041),(2.32,1.712,5.493),"band",.108)
    m.hull([(2.806,2.381,5.519,.12,0,1.039),(2.954,2.38,5.52,.12,0,1.039),
            (3.068,2.04,5.316,.164,0,1.018)],"cream")
    m.block((0,2.336,3.788),(2.023,.881,.056),"glass")
    m.block((0,2.336,3.819),(.068,.907,.038),"cream")
    m.block((0,1.55,3.794),(1.514,.449,.048),"vent")
    for s in SIDES:
        m.block((s*1.163,1.613,.035),(.047,.17,7.37),"cream")
        m.block((s*1.162,1.882,1.028),(.059,.069,5.242),"alloy")
        m.block((s*.954,1.501,3.792),(.161,.364,.059),"red",.026)
        m.block((s*.88,3.068,1.018),(.075,.059,5.014),"steel",.028)
        m.detail.block((s*1.195,.926,1.12),(.029,.457,.984),"plate")
        m.detail.block((s*1.221,1.077,1.12),(.038,.055,.311),"alloy")
        for i in range(5):
            z = -1.04+i*1.035
            if s==1 and i==1:
                m.block((1.196,.533,z),(.297,.101,1.054),"steel",.044,top="vent")
                for offset in (-.24,.24):
                    m.block((1.213,1.695,z+offset),(.093,2.246,.47),"coal")
                    m.block((1.261,2.21,z+offset),(.032,1.06,.36),"glass")
                    m.block((1.261,1.163,z+offset),(.032,.827,.36),"visor")
                    m.detail.block((1.273,1.625,z+offset),(.04,.067,.389),"yellow")
            else:
                m.block((s*1.16,2.36,z),(.041,.929,.964),"trim",.015)
                m.block((s*1.182,2.36,z),(.027,.847,.896),"glass")
                m.block((s*1.198,2.565,z),(.025,.044,.931),"cream")
                m.detail.block((s*1.197,2.68,z),(.022,.211,.04),"steel")
    for z in (-.68,2.52):
        m.rounded((0,3.133,z),(1.33,.16,.93),"zinc",.05,top="vent")
    for z in (.164,.588,1.012,1.436,1.86):
        m.detail.block((0,3.072,z),(1.709,.038,.064),"frost")
    m.rounded((0,2.942,-3.759),(1.753,.394,.392),"cream",.083)
    m.block((0,2.94,-3.955),(1.487,.273,.039),"coal")
    m.block((0,2.94,-3.98),(.457,.247,.027),"coal",front="number")
    return m


def models():
    yield fire_engine()
    yield tender()
    yield refuse()
    yield tipper("RoadCrew")
    yield recovery(False)
    yield recovery(True)
    yield mixer()
    plow = tipper("Plow")
    for s in SIDES:
        plow.bar((s*.49,.73,-3.67),(s*.92,.49,-4.62),.14,.18,"steel")
    blade(plow,-4.61,3.36)
    yield plow
    yield grader()
    yield generator()
    yield utility()
    yield service("MobileHospital")
    yield service("Kitchen")
    yield bus()
