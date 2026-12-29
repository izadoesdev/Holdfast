"""Field landing mat, in metres. Landing.PadWidth uses the Mi-17's 25.35 m design D.

ICAO Doc 9261 II §§3.2–3.3, 5.1.2, 5.2.1, 5.2.7–8 and 5.3.9.6.3.
https://www.bazl.admin.ch/dam/en/sd-web/OoMn9cGIEUCc/icao_doc_9261_heliportmanual.pdf
Transport H height from FAA AC 150/5390-2C §314, proportions from ICAO Fig II-5-2.
https://www.icao.int/SAM/Documents/H-SAFETY-EFF/AC1505390-2C%20Heliports.pdf#page=96
AM2 full and half panels, staggered joints, and 8-inch inset light fittings.
https://usace.contentdm.oclc.org/digital/api/collection/p266001coll1/id/3830/download#page=11
https://www.airfieldlightingsystems.com/?jet_download=11335
TXTB-500 full dimensions, SEI portable 50 USGPM skid and Amerex flight-line cart.
https://texasboom.com/bladders-tanks/collapsible-fuel-bladder
https://www.sei-ind.com/products/aviation-refueling-pump/
https://amerex-defense.com/upl/downloads/amerex-defense/english-flight-line-emergency-catalog-1b3c406a.pdf
Routing, joints, field wear and the shape of the cloth under load are visual approximations.
"""
from math import ceil, copysign, cos, hypot, pi, sin
from random import Random

import numpy as np
from mathutils import Vector
from PIL import Image

from bivouac import desk
from earthpaint import fade
from machines import AID_TRACE, ATLAS, COLORS, SIDES, paint_fleet
from mesh import MODELS, UV_INSET, UV_SPAN, Atlas, circle, rotation
from paint import image, noise, rgb
from works import SiteModel, scorch, skin, stage_site, stores, topple


D = 25.35
WIDTH = .83*D
LENGTH, ROW, THICKNESS = 12*.3048, 2*.3048, 1.5*.0254
BED = .052  # ConstructionKit.Grade
TOP = BED+THICKNESS
HALVES = int(WIDTH/(LENGTH/2))
FIELD = HALVES*LENGTH/2
SEAM = .026


# The first row fits in the unused UV margin of the deck projection. Reuse
# the small works swatches here so the wreck remains a single rigid mesh.
FINISH = Atlas("FinishHelipad", ("earth","gravel","alloy","steel","coal","trim","night","rust","wood"), 16)
FINISH.rows = FINISH.columns
assert 1/FINISH.rows < UV_INSET


def paint_deck(n):
    from apacherig import INCH, SHIFT

    rng = np.random.default_rng(640)
    pixel = WIDTH/(n*UV_SPAN)
    x = (np.arange(n,dtype="f")+.5-n/2)*pixel
    z = x[:,None]
    edge = WIDTH/2-np.maximum(abs(x),abs(z))
    cloud = noise(rng,n,n,15)+.55*noise(rng,n,n,57)
    grain = noise(rng,n,n,482)+.57*rng.uniform(-1,1,(n,n)).astype("f")
    grain_x = noise(rng,n,n,34,736)

    # AM2 extrusion runs lengthwise. Stagger end locks a half panel every
    # other course. The closure rails have neither those joints nor flutes.
    row = np.floor((z+FIELD/2)/ROW)
    across = (z+FIELD/2)%ROW
    along = x+FIELD/2+row%2*LENGTH/2
    joint = np.minimum(np.minimum(across,ROW-across),np.minimum(along%LENGTH,(-along)%LENGTH))
    inside = edge>(WIDTH-FIELD)/2
    seam = np.where(inside,np.minimum(joint,edge-(WIDTH-FIELD)/2),abs(edge-(WIDTH-FIELD)/2))
    rib = np.cos(2*pi*13*across/ROW)*inside
    shades = rng.uniform(-1,1,(round(FIELD/ROW),(HALVES+1)//2)).astype("f")
    column = np.floor(along/LENGTH)
    batch = shades[row.astype("i").clip(0,len(shades)-1),column.astype("i").clip(0,shades.shape[1]-1)]*inside
    lip = np.exp(-np.maximum(0,seam-SEAM/2)/.035)

    # White H and outer limit, traffic yellow touchdown circle. Worn edges
    # and polishing expose the same substrate in albedo, normal and finish.
    h = .3*D
    stroke = .4*h/3
    arm = np.minimum(stroke/2-abs(abs(x)-(.3*h-stroke/2)),h/2-abs(z))
    bar = np.minimum(.3*h-abs(x),stroke/2-abs(z))
    letter = np.maximum(arm,bar)
    white = np.maximum(letter,.30-edge)
    yellow = .5-abs(np.hypot(x,z)-(D/4+.5))
    # Nominal paint coverage before joints and weathering, to raster accuracy.
    for mark,area,perimeter in ((letter,stroke*(2.6*h-2*stroke),5.2*h-2*stroke),
                                (yellow,pi*(D/2+1),pi*(D+2))):
        assert abs(np.count_nonzero(mark>0)*pixel**2-area) < .5*pixel*perimeter
    line = np.maximum(white,yellow)
    pigment = fade(.5+line/pixel+.56*grain)
    rubbing = fade(.06+.54*lip+.11*rib+.22*grain_x+.10*cloud+.13*grain)
    pigment *= 1-rubbing*(.34+.66*np.exp(-abs(line)/.055))

    # AH-64E gear() main wheel stations after the model's origin shift.
    # Roll marks spread softly along the approach, away from the clear centre.
    axle = -1.115+SHIFT.z
    tread = np.exp(-((abs(x)-40*INCH)/(.218/2))**2-((z-axle)/1.55)**2)
    tread *= fade(.86+.28*cloud+.24*grain_x)
    soot = np.exp(-((abs(x)-1.1)/.62)**2-((z-1.8)/1.24)**2)
    boots = np.exp(-((z+.34*x+3)/.49)**2)*fade(-x-1)
    # Older windblown sand in the lee of the rails. FBX mirrors local X.
    lee = fade(.5+(-x+.36*z)/WIDTH)
    drift = np.exp(-np.maximum(0,edge)/(.24+.72*lee))
    dust = fade((.18*lip+drift*(.21+.52*lee))*(1+.48*cloud+.28*grain_x))
    dust *= 1-.62*boots

    tone = 8*batch+5*cloud+5*grain+4*grain_x+3*rib-16*lip
    colour = rgb(COLORS["pad"])+(tone+34*rubbing)[:,:,None]
    ink = np.where((white>yellow)[:,:,None],rgb("eeeae0"),rgb("ffbf00"))
    colour += (ink+.53*tone[:,:,None]-colour)*pigment[:,:,None]
    colour *= (1-.46*tread-.13*soot-.06*boots)[:,:,None]
    colour += (rgb("bca17a")+tone[:,:,None]-colour)*dust[:,:,None]

    # Extrusion relief and rolled-on pigment, in texels. Dry sand and rubber
    # are matte, rubbed aluminium catches a narrow reflected highlight.
    height = .058*rib+.04*grain_x+.025*grain-.21*lip+.027*pigment
    dy,dx = np.gradient(height)
    normal = np.stack((-dx,dy,np.ones_like(dx)),axis=2)
    normal /= np.linalg.norm(normal,axis=2,keepdims=True)
    rough = fade(.72-.32*rubbing+.07*grain+.13*dust+.11*tread)
    metal = (.25+.65*rubbing)*(1-pigment)*(1-dust)*(1-tread)
    mask = np.stack((1-.28*lip,rough,metal),axis=2)
    return image(colour),image(127.5*(1+normal)),image(255*mask)


class Helipad(SiteModel):
    def export(self,material):
        # Only bake when exporting the mat, never while walking the catalogue.
        colour,normal,mask = paint_deck(2048)
        cell = colour.width//FINISH.columns
        for target,suffix in ((colour,""),(normal,"_Normal"),(mask,"_Mask")):
            source = MODELS/f"{ATLAS.name}{suffix}.png"
            if not source.is_file():
                paint_fleet()
            with Image.open(source) as sheet:
                size = sheet.width//ATLAS.columns
                for key,(column,row) in FINISH.tiles.items():
                    x,y = (i*size for i in ATLAS.tiles[key])
                    tile = sheet.crop((x,y,x+size,y+size))
                    target.paste(tile.resize((cell,cell)),(column*cell,row*cell))
        for suffix,sheet in (("",colour),("_Normal",normal),("_Mask",mask)):
            sheet.save(MODELS/f"{FINISH.name}{suffix}.png")
        return super().export(material)


def project_cap(m):
    # Use undeformed positions so a lifted sheet carries its own paint.
    m.uvs[-4:] = [(.5+m.verts[i][0]*UV_SPAN/WIDTH,.5-m.verts[i][2]*UV_SPAN/WIDTH)
                  for i in m.faces[-1]]


def panels():
    for row in range(round(FIELD/ROW)):
        z = (row+.5)*ROW-FIELD/2
        i = 0
        while i<HALVES:
            count = 1 if i==0 and row%2 else min(2,HALVES-i)
            x = (i+.5*count)*LENGTH/2-FIELD/2
            yield x,z,count*LENGTH/2-SEAM,ROW-SEAM
            i += count


def torn_panel(m,x,z,w,d,rng):
    # Crumpled ends stay attached to their interlocks. Leave the scorched bed
    # visible between the torn lips, with a few hollow ribs sticking through.
    for s in SIDES:
        rows = []
        edge = x+s*w/2
        for j in range(10):
            b = z+d*(j/9-.5)
            length = rng.uniform(.19,.36)*w
            rise = rng.uniform(.12,.58)
            rows.append([(edge,TOP,b),(edge-s*.08*w,TOP+.04,b),
                         (edge-s*.16*w,TOP+rise*.4,b),(edge-s*length,TOP+rise,b)])
            if j%3==1:
                a,h,_ = rows[-1][-1]
                m.bar(rows[-1][2],(a-s*.18,h+.04,b),.027,.019,"steel")
        skin(m,rows,"coal")
        m.tube([row[-1] for row in rows],.009,"steel",5)


def panel(m,rect,index,ruined):
    x,z,w,d = rect
    rng = Random(index)
    # Strip out the missing sheets and hinge loose ones on the surviving end lock.
    damage = 1-hypot(x+.55*z-1,z*1.35)/6+rng.uniform(-.2,.2) if ruined else 0
    if damage>.78:
        torn_panel(m,x,z,w,d,rng)
        return
    start = len(m.verts)
    # All four edges roll off into the dark joint.
    rim = ((-1,-1),(1,-1),(1,1),(-1,1))
    for y,pad in ((BED,.01),(TOP-.005,.01),(TOP,0)):
        m.verts.extend((x+i*(w/2+pad),y,z+j*(d/2+pad)) for i,j in rim)
    m.face(tuple(range(start,start+4)),"alloy")
    for j in range(4):
        p,q = start+j,start+(j+1)%4
        m.face((p,p+4,q+4,q),"trim")
        m.face((p+4,p+8,q+8,q+4),"alloy" if j%2 else "coal")
    finish = "alloy" if damage<=.25 else "trim" if damage<.4 else "coal" if damage<.61 else "night"
    m.face(tuple(reversed(range(start+8,start+12))),finish)
    if damage<=.25:
        project_cap(m)
    if damage>.22:
        side = 1 if x<1 else -1
        pivot = Vector((x-side*w/2,BED,z))
        turn = rotation(0,0,side*damage*rng.uniform(7,24))
        m.verts[start:] = [pivot+turn @ (Vector(p)-pivot) for p in m.verts[start:]]


def lights(m,ruined):
    # Fit each light in the centre of an outside course, including all four corners.
    edge = (FIELD-ROW)/2
    intervals = max(3,ceil(2*edge/5))
    for side in SIDES:
        for i in range(intervals):
            offset = edge*(2*i/intervals-1)
            for x,z in ((side*offset,side*edge),(side*edge,-side*offset)):
                m.pipe((x,BED,z),(x,TOP+.002,z),.1016,"alloy",cap="steel",n=20)
                m.pipe((x,TOP,z),(x,TOP+.004,z),.062,"trim",cap="night",n=16)
                if ruined:
                    continue
                p = m.detail
                for u,v in circle(6):
                    a,b = x+.084*u,z+.084*v
                    p.pipe((a,TOP,b),(a,TOP+.003,b),.009,"alloy",cap="trim",n=6)
                p.pipe((x,TOP+.003,z),(x,TOP+.00635,z),.044,"silver",tip=.035,cap="aid",n=16)
                # Sample the plain teal ink inside the last stroke of the shared atlas.
                u,v = AID_TRACE[-1]
                tx,ty = p.atlas.tiles["aid"]
                p.uvs[-16:] = [((tx+(u-25+a*6)/256)/p.atlas.columns,1-(ty+(v+b*6)/256)/p.atlas.rows)
                               for a,b in circle(16)[::-1]]


def helipad():
    m,frame = stage_site(Helipad("Helipad"),WIDTH,WIDTH,"steel")
    fallen = m.fallen()
    m.detail.atlas = ATLAS
    for part in (m,fallen):
        part.atlas = FINISH
        part.block((0,BED-.25,0),(WIDTH,.5,WIDTH),"earth",top="gravel")
        # Edge closure rails take up the remainder beyond the last whole mat.
        for side in SIDES:
            edge = side*(FIELD+WIDTH)/4
            rail = (WIDTH-FIELD)/2
            y = BED+THICKNESS/2
            part.block((0,y,edge),(WIDTH,THICKNESS,rail),"alloy")
            project_cap(part)
            part.block((edge,y,0),(rail,THICKNESS,FIELD),"alloy")
            project_cap(part)
        lights(part,part is fallen)
    scorch(fallen,1,0,10,8,BED+.002)
    for i,rect in enumerate(panels()):
        panel(m,rect,i,False)
        panel(fallen,rect,i,True)
        x,z,w,d = rect
        if z>=0:
            frame.block((x,BED+THICKNESS/2,z),(w,THICKNESS,d),"alloy",top="pad")
    # The last two strapped stacks disappear when the markings go on.
    for s in SIDES:
        x,z = s*FIELD/3,-FIELD/4
        for i in range(12):
            frame.block((x,BED+(i+.5)*THICKNESS,z),(LENGTH,THICKNESS-.002,ROW),"steel",top="pad")
        for t in SIDES:
            frame.block((x+t*LENGTH/3,BED+6*THICKNESS,z),(.05,12*THICKNESS+.01,ROW+.016),"web")
    return m


def tray(m,x,z,w,d):
    m.block((x,.009,z),(w,.018,d),"alloy",.015,top="trim")
    for s in SIDES:
        m.block((x,.05,z+s*d/2),(w,.10,.023),"olive")
        m.block((x+s*w/2,.05,z),(.023,.10,d),"olive")


def pillow(m,ruined):
    x,z = -1.31,-4.31
    tray(m,x,z,2.76,2.31)
    # The full bag bulges out at the welded flange and gathers under its ends.
    rim = [(copysign(abs(a)**.4,a),copysign(abs(b)**.4,b)) for a,b in circle(32)]
    folds = []
    for h,k in ((0,.76),(.11,.93),(.26,1),(.31,.99),(.47,.90),(.56,.73),(.60,.39)):
        folds.append([(x+1.15*k*a,.019+h*(.14 if ruined else 1)+.012*sin(17*a+9*b)*k,
                       z+.9*k*b) for a,b in rim])
    start = len(m.faces)
    m.sweep(folds,"coal" if ruined else "tarp")
    m.smooth.extend(range(start+1,len(m.faces)-1))
    m.detail.tube(folds[2]+folds[2][:1],.014,"web")
    if ruined:
        return
    for s in SIDES:
        for i in (-1,0,1):
            a = x+i*.74
            m.detail.tube([(a-.085,.30,z+s*.85),(a,.29,z+s*.97),(a+.085,.30,z+s*.85)],.021,"web")
    m.pipe((x,.59,z),(x,.642,z),.153,"alloy",cap="steel",n=16)
    m.pipe((x,.64,z),(x,.724,z),.075,"silver",cap="trim")
    m.detail.block((x,.748,z),(.192,.052,.047),"alloy")
    m.pipe((x+1.08,.284,z),(x+1.36,.284,z),.084,"steel",cap="alloy")
    m.detail.tube([(.02,.284,z),(.18,.284,z),(.38,.145,z),(.56,.22,z),(.7,.33,z),(.93,.33,z)],
                  .042,"rubber",10)


def pump(m,ruined):
    # Framed portable skid with the separator and motor on opposite rails.
    x,z = 1.42,-4.31
    w,d,h = 47.75*.0254,34*.0254,45.5*.0254
    tray(m,x,z,w+.21,d+.25)
    start = len(m.verts)
    m.block((x,.098,z),(w,.154,d),"olive",.042,top="vent")
    for i in SIDES:
        for j in SIDES:
            m.pipe((x+i*(w/2-.023),.13,z+j*(d/2-.023)),
                   (x+i*(w/2-.023),h,z+j*(d/2-.023)),.023,"steel",n=6)
    m.block((x,h,z),(w,.045,d),"steel",.024,top="alloy")
    m.rounded((x+.245,.416,z),(.557,.514,.535),"olive",.052)
    m.lathe((x-.29,.163,z),(x-.29,.98,z),
            [(0,.10),(.08,.174),(.8,.174),(.82,.198),(.86,.198),(.91,.165),(1,.058)],"steel",16)
    if ruined:
        topple(m,start,(x,0,z),(x,z),rotation(-79,-19,8))
        return
    p = m.detail
    m.pipe((.72,.33,z),(1.14,.33,z),.072,"alloy",cap="steel")
    p.rounded((x+.242,.741,z),(.49,.168,.418),"tarp",.028)
    p.pipe((x+.32,.791,z),(x+.32,.88,z),.063,"trim",cap="steel")
    p.block((x+.225,.44,z+.273),(.436,.318,.038),"vent")
    p.tube([(1.13,.967,z),(1.13,1.047,z),(1.25,1.073,z),(1.6,1.073,z),
            (1.63,1.004,z),(1.63,.97,z+.315),(1.63,.87,z+.345)],.034,"silver")
    p.rounded((1.63,.82,z+.35),(.343,.19,.127),"alloy",.02)
    p.block((1.63,.846,z+.423),(.216,.07,.021),"visor")
    p.pipe((1.13,.71,z+.15),(1.13,.71,z+.26),.087,"alloy",cap="cream",n=16)
    p.bar((1.13,.71,z+.266),(1.158,.763,z+.266),.01,.009,"trim")
    for s in SIDES:
        a = x+s*.24
        p.tube([(1.63,.774,z+.35),(a,.67,z+.35),(a,.40,z+.35),(a,.40,z+.61)],.04,"steel")
        p.pipe((a,.40,z+.51),(a,.40,z+.63),.062,"alloy",cap="silver")
        p.block((a,.49,z+.465),(.04,.034,.24),"red")
        # Each line runs continuously from manifold to the resting nozzle.
        u,b = x+s*.72,-2.53
        tray(m,u,-1.76,.67,.44)
        coil = [(u+s*.48*cos(j*pi/10),.04+.067*j/20,b+.39*sin(j*pi/10)) for j in range(61)]
        p.tube([(a,.40,z+.62),(a,.37,-3.53),(a+s*.40,.09,-3.32),(u+s*.38,.04,-3.07),
                (u+s*.48,.04,-2.86),*coil,(u+s*.42,.21,-2.10),(u+s*.30,.15,-1.76),
                (u+s*.14,.12,-1.76)],.031,"rubber",9)
        p.lathe((u+s*.21,.12,-1.76),(u-s*.28,.12,-1.76),
                [(0,.05),(.15,.061),(.18,.042),(.49,.042),(.51,.069),(.7,.069),(.75,.029),(1,.029)],
                "steel",10,top="coal")
        p.tube([(u+s*.13,.16,-1.76),(u+s*.09,.254,-1.76),(u-s*.07,.239,-1.76),
                (u-s*.117,.16,-1.76)],.017,"alloy")
        p.bar((u+s*.065,.2,-1.76),(u-s*.09,.17,-1.76),.018,.023,"red")


def extinguisher(m,ruined):
    x,z = 2.06,-.54
    first = len(m.verts)
    r = 8*.0254
    paint = "trim" if ruined else "amber"
    m.pipe((x-.36,r,z),(x+.36,r,z),.031,"steel")
    for s in SIDES:
        a = x+s*.31
        m.pipe((a-.0508,r,z),(a+.0508,r,z),r,"tire",cap="coal",n=16)
        m.pipe((a,r,z),(a+s*.061,r,z),.094,paint,cap="steel",n=12)
        m.bar((a,.21,z),(x+s*.17,.99,z+.18),.042,.048,paint)
    m.lathe((x,.095,z),(x,1.301,z),[(0,.131),(.06,.205),(.84,.205),(.9,.185),(.969,.117),(1,.052)],
            paint,16)
    m.pipe((x,1.281,z),(x,1.425,z),.051,"steel")
    m.tube([(x-.19,1,z+.12),(x-.2,1.41,z+.294),(x-.13,1.477,z+.31),
            (x+.13,1.477,z+.31),(x+.2,1.41,z+.294),(x+.19,1,z+.12)],.022,paint)
    if ruined:
        topple(m,first,(x,0,z),(x,-.26),rotation(-83,17,0))
        return
    p = m.detail
    p.block((x,.89,z-.197),(.182,.31,.015),"cream")
    p.block((x,.984,z-.208),(.178,.063,.009),"red")
    p.pipe((x,1.34,z),(x,1.34,z-.12),.056,"trim",cap="white")
    p.tube([(x,1.409,z),(x+.227,1.36,z),(x+.236,1.05,z-.253)] +
           [(x+.24*cos(i*pi/12),.824+.235*sin(i*pi/12),z-.26-i*.024/24) for i in range(97)] +
           [(x+.244,.443,z-.389),(x+.205,.385,z-.257)],.012,"rubber")
    p.pipe((x+.205,.385,z-.26),(x+.205,.385,z+.03),.031,"alloy",cap="silver")


SOCK = (0,4.5,2.9)


def windsock(m):
    x,h,z = SOCK
    p = m.joint("Sock",SOCK)
    m.pipe((x,BED,z),(x,h,z),.054,"steel",tip=.031)
    for a,b in circle(3):
        foot = (x+.52*a,BED+.052,z+.52*b)
        m.bar(foot,(x,.84,z),.045,.045,"alloy")
        m.block(foot,(.22,.1,.22),"bag",.023)
    p.pipe((x,h-.084,z),(x,h+.084,z),.061,"alloy",cap="silver")
    for a,b in circle(4):
        p.pipe(SOCK,(x+.3*a,h+.3*b,z+.32),.008,"rope",n=5)
    rim = circle(24)
    p.tube([(x+.3*a,h+.3*b,z+.32) for a,b in rim+rim[:1]],.009,"steel")
    # Two open ends. The inner lining needs its own normals in the player.
    for inside in (False,True):
        for j in range(26):
            t = j/25
            k = len(p.verts)
            for i,(a,b) in enumerate(rim):
                r = .3-.15*t-.003*inside+.02*t*sin(i*1.34-21*t)
                p.verts.append((x+a*r+.06*t*sin(7*t),h+b*r-.41*t*t,z+.32+2.4*t))
            if not j:
                continue
            for i in range(24):
                a,b = k+i,k+(i+1)%24
                p.smooth.append(len(p.faces))
                u,v = i/24,((j-1)%5)/5
                uv = ((u,v),(u+1/24,v),(u+1/24,v+.2),(u,v+.2))
                step = -1 if inside else 1
                p.face((a-24,b-24,b,a)[::step],"white" if (j-1)//5%2 else "red",uv[::step])
    assert max(hypot(a-x,b-z) for a,_,b in p.verts) < m.footprint[0]


def helipad_bay():
    """Independent level bed to the right of the pad, beyond the safety area."""
    m = SiteModel("HelipadBay")
    m.footprint = (3,6)
    fallen = m.fallen()
    for part in (m,fallen):
        ruined = part is fallen
        pillow(part,ruined)
        pump(part,ruined)
        # The overturned skid rests on its drip tray. Everything toppled after
        # this point is already seated at grade by works.topple.
        skid = len(part.verts)
        extinguisher(part,ruined)
        k = len(part.verts)
        desk(part,ruined)
        part.verts[k:] = [(x-1.16,y,z+.91) for x,y,z in part.verts[k:]]
        if ruined:
            topple(part,k,(-1.16,0,.91),(-1.5,.94),rotation(26,-8,4))
        for s in SIDES:
            x,z = s*1.32,4.73
            k = len(part.verts)
            stores(part,x,z)
            if ruined:
                topple(part,k,(x,0,z),(x,4.42),rotation(-64,4*s,0))
                continue
            # Drape a fly over the uneven stacks and cinch it to the pallet.
            rows = []
            for i in range(17):
                u = i/8-1
                y = 1.50-.54*max(0,min(1,(u-.21)*3))
                rows.append([(x+u*1.206,h+.017*sin(17*u+v),z+v) for h,v in
                             ((.48,-.70),(y-.07,-.63),(y,-.49),(y,.47),(y-.054,.61),(.54,.695))])
            skin(part,rows,"tarp" if s>0 else "canvas")
            for i in (3,8,14):
                part.tube([(a,b+.019,c*1.04-z*.04) for a,b,c in rows[i]],.021,"rope")
        for p in (part,) if ruined else (part,part.detail):
            end = skid if ruined else len(p.verts)
            p.verts[:end] = [(x,y+BED,z) for x,y,z in p.verts[:end]]
        part.block((0,BED-.25,0),(6,.5,12),"earth",.19,top="gravel")
    windsock(m)
    fallen.tube([(0,BED,2.9),(0,.37,2.90),(.54,.21,2.65),(2.61,.119,2.77)],.046,"steel")
    scorch(fallen,.1,-3.42,5.53,4.12,BED+.002)
    for part in m.parts:
        assert all(abs(x)<=3.00001 and abs(z)<=6.00001 for x,_,z in part.verts),part.name
    return m
