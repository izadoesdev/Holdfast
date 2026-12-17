"""Cab and chassis fittings for the civilian art collection."""
from machines import SIDES, fender, wheels
from mesh import rotation
from mathutils import Vector


def stripes(m, center, width, height, bank=0):
    plane = rotation(0,90 if bank else 0,bank)
    m.block(center,(width,.034,height),"team",.022,plane)
    for i in (-1,0,1):
        offset = plane @ Vector((0,.021,i*height*.244))
        m.block(Vector(center)+offset,(width*.76,.014,height*.113),"white",rot=plane)


def chassis(m, stations, track, radius, tyre, half, front, rear, belt, finish, tail):
    wheels(m,stations,track,radius,tyre,centre="Utility")
    d = m.detail
    m.block((0,radius+.19,0),(1.28,.39,rear-front-.28),"coal",.086)
    cuts = [front]+[(a+b)/2 for a,b in zip(stations,stations[1:])]+[rear]
    for a,z,b in zip(cuts,stations,cuts[1:]):
        fender(m,half,a,b,z,radius+.103,belt,radius+.073,finish)
    for s in SIDES:
        d.block((s*track,radius-.06,stations[-1]+radius+.11),(tyre,.46,.04),"rubber")
        x,y,z = tail
        m.rounded((s*x,y,z-.073),(.325,.213,.158),"trim",.025)
        m.block((s*x,y,z),(.262,.136,.044),"red",.012)
        d.block((s*x,y+.047,z+.018),(.244,.036,.019),"amber")
    m.rounded((0,radius+.26,rear+.057),(2*half+.05,.176,.196),"alloy",.038)
    d.block((0,radius+.29,rear+.159),(.445,.123,.024),"serial")


def cab(m, half, front, back, belt, roof, bonnet, finish, mirror):
    d = m.detail
    nose = front+bonnet
    # A curved brow above the raked screen and a recessed rubber window seal.
    def section(y, inset, start):
        return (y,2*(half-inset),back-start,.104,0,(start+back)/2)
    m.hull([section(belt,.04,nose),section(roof-.132,.16,nose+.42)],
           "glass",finish,{(0,i):finish for i in (1,3,4,5,7)})
    m.rounded((0,roof-.084,(nose+.39+back)/2),
              (half*2-.176,.168,back-nose-.25),finish,.063,cut=.136)
    m.rounded((0,belt+.033,(front+nose)/2),(half*2-.09,.118,bonnet+.12),finish,.049)
    m.rounded((0,belt-.173,front-.032),(half*2-.095,.326,.118),"trim",.042)
    m.block((0,belt-.17,front-.099),(half*1.12,.259,.036),"grille")
    for i in range(4):
        d.block((0,belt-.256+i*.059,front-.121),(half*1.08,.019,.023),"silver")
    m.rounded((0,belt-.442,front-.061),(half*2+.082,.147,.211),"steel",.039)
    d.block((0,belt-.435,front-.178),(.438,.116,.028),"serial")
    for s in SIDES:
        x = s*half
        m.bar((x-s*.098,belt,nose+.064),(x-s*.216,roof-.082,nose+.494),.124,.119,finish)
        m.bar((x-s*.054,belt,back-.12),(x-s*.169,roof-.079,back-.12),.109,.245,finish)
        m.pipe((x*.733,belt-.171,front-.06),(x*.733,belt-.171,front-.126),
               .139,"silver",cap="lamp",n=14)
        d.block((x*.913,belt-.178,front-.098),(.092,.162,.049),"amber")
        d.bar((x*.11,belt+.065,nose+.014),(x*.64,belt+.233,nose+.104),.027,.032,"coal")
        d.bar((x*.31,belt+.112,nose+.03),(x*.31,roof-.12,nose+.402),.032,.029,"rubber")
        d.bar((x-s*.109,belt+.28,nose+.51),(s*mirror,belt+.23,nose+.41),.044,.047,"alloy")
        d.rounded((s*mirror,belt+.235,nose+.41),(.115,.254,.101),"coal",.032)
        d.block((s*mirror,belt+.235,nose+.465),(.094,.213,.019),"glass")
        d.block((x,belt-.05,back-.679),(.052,.044,1.33),"steel")
        d.block((x+s*.023,belt-.155,back-.203),(.06,.062,.231),"trim")
        d.block((x,belt-.355,back-.042),(.018,.688,.024),"rust")
        d.block((x*.583,belt+.094,(front+nose)/2),(.057,.026,bonnet*.81),"panel")
        d.block((x*.853,roof-.028,(nose+.42+back)/2),(.042,.053,back-nose-.42),"steel")
