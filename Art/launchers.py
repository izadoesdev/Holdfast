"""I4 silhouettes on the Prop joint. Fittings use the same glove and reload
coordinates as arms.py. A sealed tube travels as one item with its end pads.
"""
import numpy as np

import arms
from arms import Bipod, Feed, RIGHT, UP, Weapon, mm
from sights import NONE, Sight
from soldier import Look, Piece, capsule, rod, slab, turned

# Heights above the fist and the visible forward end of each loaded prop.
JAVELIN, KORNET, PF98, RPG = .130, .157, .105, .074


class Tripod:
    """The same three telescoping legs support both the prone and kneeling poses."""
    sides = (-1,1,0)
    rest = (0,KORNET-.387,-.202)
    high_rest = (0,KORNET-1.020,-.202)

    def folded(self,side):
        return side*.052,-.105,-.232 if side else -.142

    def down(self,points,side,high=False):
        pivot = self.folded(side)
        floor = (self.high_rest if high else self.rest)[1]
        x,y,z = np.array(points,float).T
        # Extend the inner tube only. Solve the swing at first shoe contact,
        # including the thickness of the foot on each simplified mesh.
        z += .36*np.clip((z-.456)/.064,0,1)
        drop = pivot[1]-floor
        r = np.hypot(y,z)
        end = z>drop
        pitch = np.min(np.arctan2(y[end],z[end])+np.arcsin(drop/r[end]))
        c,s = np.cos(pitch),np.sin(pitch)
        run = y*s+z*c
        a,b = (np.sqrt(.75),-.5) if side else (0,1)
        q = np.column_stack((x*b+run*a,y*c-z*s,run*b-x*a))
        if side<0:
            q[:,0] *= -1
        q += pivot
        assert abs(q[:,1].min()-floor)<1e-5
        return q


WEAPONS = {
    "US Launcher":Weapon(Feed((0,JAVELIN,-.23),0,(0,.045,-.23),UP,(0,0,-1),(0,.031,-.12),(-.075,.078,-.133),pull=(0,1,0)),
                         eye=(-.1200,.1720,.0940), sight=Sight(.0230,.3700,.1250,NONE,.0055,case=0), muzzle=(0,JAVELIN,-.686)),
    "RU Launcher":Weapon(Feed((0,KORNET,-.22),0,(0,.073,-.22),UP,(0,0,-1),(0,.047,-.145),(-.081,.088,-.162),pull=(0,1,0)),
                         eye=(-.117,.138,.072), sight=Sight(.0230,.4300,.0850,NONE,.0055,case=-.0800), muzzle=(0,KORNET,-.795),
                         bipod=Tripod()),
    "CN Launcher":Weapon(Feed((0,PF98,.475),0,(-.073,PF98,.475),RIGHT,(0,0,-1),(0,PF98,.38),(-.058,.068,.366),pull=(0,0,1)),
                         eye=(-.0830,.1670,.0810), sight=Sight(.0230,.3400,.1200,NONE,.0055), muzzle=(0,PF98,-.652),
                         bipod=Bipod((.034,.032,-.532),(.159,-.230,-.548),(.03,.206))),
    "FT Launcher":Weapon(Feed((0,RPG,-.50),0,(-.039,RPG,-.50),RIGHT,(0,0,-1),(0,RPG,-.255),(-.024,.075,-.289),pull=(0,0,-1)),
                         eye=(-.0350,.1570,.0740), sight=Sight(.0230,.2100,.1200,NONE,.0055), muzzle=(0,RPG,-.724)),
}


def band(c,y,start,end,r,tile,r2=None,x=0):
    c.add(rod(c.p,(x,y,start),(x,y,end),r,r2),tile)


def handset(c, grip="black"):
    arms.pistol_grip(c,mm((-49,19),(-6,19),(9,-74),(-30,-77)),.015,grip)
    c.add(slab(c.p,(0,-.073,-.011),(.017,.006,.023),.004),"rubber")
    arms.trigger(c,-.059,.014,guard="steel",low=.031,length=.056)
    if not c.plain:
        for y in (-.061,-.052,-.043):
            c.add(slab(c.p,(0,y,-.022-y*.15),(.016,.002,.021),.001),grip)


def sight(c,x,y,front,back,r):
    """Recessed objective, rubber surround and stepped eye cup."""
    band(c,y,front,back,r,"park",x=x)
    band(c,y,front-.014,front+.022,r+.005,"black",x=x)
    band(c,y,back-.012,back+.021,.019,"steel",x=x)
    band(c,y,back+.018,back+.056,.019,"rubber",.029,x)
    if not c.plain:
        band(c,y,front-.016,front-.013,r*.82,"lens",x=x)
        band(c,y,back+.055,back+.058,.023,"soot",x=x)
        for i in range(4):
            band(c,y,back+.015+i*.006,back+.018+i*.006,.022+i*.0012,"rubber",x=x)


def clamp(c,y,z,r):
    band(c,y,z-.011,z+.011,r,"steel")
    c.add(slab(c.p,(-r,y,z),(.009,.021,.015),.004),"park")
    if not c.plain:
        for dy in (-.011,.011):
            c.add(rod(c.p,(-r-.012,y+dy,z),(-r-.006,y+dy,z),.0045),"bright")


# Javelin, standard CLU with two front windows. 22.1 kg complete.
# https://missilethreat.csis.org/missile/fgm-148-javelin/
def javelin(c):
    p = c.p
    handset(c)
    c.add(slab(p,(-.042,.025,-.111),(.077,.022,.127),.011),"park")
    c.add(slab(p,(-.125,.118,-.113),(.056,.101,.129),.024),"receiver")
    c.add(slab(p,(-.143,.141,-.111),(.045,.074,.101),.012),"sight")
    for y,z in ((.170,-.234),(.076,-.23)):
        r = .048 if y>.1 else .032
        band(c,y,z-.036,z+.033,r,"black",x=-.135)
        band(c,y,z-.038,z-.034,r-.009,"lens",x=-.135)
    for y in (.056,.196):
        c.add(slab(p,(-.126,y,-.227),(.071,.037,.029),.016),"rubber")
    sight(c,-.12,.172,-.068,.036,.031)
    c.add(slab(p,(-.119,.084,.019),(.061,.047,.032),.011),"black")
    c.add(rod(p,(-.056,-.046,-.245),(-.056,.051,-.202),.018),"grip")
    c.add(slab(p,(-.081,.023,-.221),(.048,.021,.024),.008),"park")
    for i in range(9):
        c.add(slab(p,(-.185,.108,-.183+i*.014),(.007,.050,.003),.002),"sight")
    for z in (-.184,-.06):
        for y in (.065,.181):
            c.add(rod(p,(-.190,y,z),(-.176,y,z),.006),"steel")
    c.add(capsule(p,(-.108,.201,-.196),(-.108,.224,-.049),.006),"sling")
    c.add(slab(p,(-.023,.025,-.037),(.008,.012,.018),.005),"black")


def javelin_tube(c):
    y = JAVELIN
    band(c,y,-.665,.498,.083,"tube")
    for z in (-.596,.448):
        band(c,y,z-.051,z+.051,.096,"park")
        c.add(slab(c.p,(0,y,z),(.118,.118,.047),.040),"rubber")
        if not c.plain:
            for i in (-1,0,1):
                groove = np.abs(c.z-z-i*.021)
                c.d += np.maximum(.0025-groove,0)
                c.stain(groove-.0025,"black")
    band(c,y,-.686,-.639,.105,"black")
    band(c,y,.491,.514,.098,"black")
    c.stain(c.z+.685,"soot")
    for z in (-.471,-.303,.121,.359):
        clamp(c,y,z,.089)
    c.add(slab(c.p,(0,.054,.11),(.057,.018,.128),.012),"rubber")
    c.add(slab(c.p,(0,.211,-.028),(.023,.007,.39),.004),"tube")
    c.add(slab(c.p,(-.075,.164,.268),(.006,.022,.052),.002,turned("z",-25)),"label")
    if not c.plain:
        for z in (-.535,-.52,.391):
            band(c,y,z,z+.008,.084,"black")


# 9K135, long green transport canister on the 9P163 stand. The thermal unit
# sits beside the tube. The tripod and loaded container are separate loads.
# https://weaponsystems.net/system/1062-9K135%20Kornet
# https://roe.ru/pdfs/pdf_1899.pdf
def kornet(c):
    p = c.p
    handset(c)
    c.add(slab(p,(0,.04,-.131),(.054,.03,.16),.008),"park")
    c.add(slab(p,(-.101,.083,-.177),(.057,.062,.147),.011),"tube")
    c.add(slab(p,(-.112,.157,-.171),(.045,.048,.108),.012),"sight")
    x,y,eye = Tripod.eye
    sight(c,x,y,-.328,eye-.058,.032)
    band(c,.073,-.359,-.277,.046,"park",x=-.108)
    band(c,.073,-.363,-.357,.04,"lens",x=-.108)
    c.add(slab(p,(-.05,.017,-.219),(.035,.029,.042),.013),"rubber")
    c.add(rod(p,(0,.038,-.202),(0,-.062,-.202),.041),"tube")
    c.add(rod(p,(0,-.038,-.202),(0,-.061,-.202),.062),"steel")
    c.add(slab(p,(0,-.078,-.202),(.065,.023,.044),.007),"park")
    tripod = WEAPONS["RU Launcher"].bipod
    for side in tripod.sides:
        x,y,z = tripod.folded(side)
        c.add(slab(p,(x,y+.012,z),(.021,.022,.021),.005),"park")
    for z in (-.264,-.091):
        c.add(slab(p,(-.157,.084,z),(.006,.053,.009),.004),"steel")
    for i in range(7):
        c.add(slab(p,(-.158,.157,-.217+i*.017),(.006,.035,.004),.002),"tube")
    c.add(capsule(p,(-.146,.037,-.244),(-.11,-.04,-.184),.005),"black")
    c.add(capsule(p,(-.11,-.04,-.184),(-.057,.006,-.043),.005),"black")


def kornet_tube(c):
    y = KORNET
    band(c,y,-.793,.421,.084,"tube")
    for z in (-.766,.393):
        band(c,y,z-.028,z+.028,.093,"park")
        band(c,y,z-.021,z+.021,.097,"rubber")
    band(c,y,-.795,-.786,.087,"black")
    for z in (-.62,-.346,-.05,.244):
        clamp(c,y,z,.089)
    c.add(slab(c.p,(0,.077,-.203),(.039,.015,.185),.006),"steel")
    c.add(slab(c.p,(0,.240,-.117),(.016,.006,.46),.004),"tube")
    if not c.plain:
        for z in (-.48,.073):
            c.add(slab(c.p,(-.082,y,z),(.004,.021,.05),.002),"label")
            for h in (-.012,-.004,.004,.012):
                c.add(slab(c.p,(-.086,y+h,z),(.001,.001,.033),.0005),"park")


# PF-98 company weapon with the compact day optic and folding bipod.
# https://www.militaryfactory.com/smallarms/detail.php?smallarms_id=1090
# https://www.xinhuanet.com/mil/2016-04/27/128935297_14617122873331n.jpg
def pf98(c):
    y = PF98
    p = c.p
    band(c,y,-.652,.383,.067,"tube")
    band(c,y,-.651,-.606,.073,"black")
    band(c,y,-.54,-.333,.074,"sight")
    c.stain(c.z+.651,"soot")
    for z in (-.575,-.331,-.096,.174,.336):
        clamp(c,y,z,.077)
    c.add(slab(p,(0,.027,-.091),(.027,.019,.134),.008),"park")
    handset(c,"polymer")
    c.add(slab(p,(-.023,.032,-.227),(.039,.024,.077),.014),"grip")
    c.add(slab(p,(-.069,.121,-.126),(.025,.059,.084),.011),"park")
    sight(c,-.083,.167,-.241,.023,.027)
    c.add(slab(p,(-.087,.113,-.14),(.031,.03,.042),.007),"tube")
    c.add(slab(p,(0,.043,.134),(.048,.017,.107),.01),"rubber")
    c.add(slab(p,(0,.039,-.532),(.049,.019,.024),.007),"park")
    if not c.plain:
        for i in range(9):
            z = -.505+i*.018
            band(c,y,z,z+.006,.076,"tube")
    c.add(rod(p,(-.098,.167,-.11),(-.130,.167,-.11),.016),"black")
    for z in (-.174,-.092):
        c.add(rod(p,(-.123,.11,z),(-.103,.11,z),.006),"steel")


def pf98_round(c):
    band(c,PF98,.38,.421,.077,"steel")
    band(c,PF98,.407,.536,.072,"tube",.094)
    band(c,PF98,.513,.539,.098,"rubber")
    c.stain(.537-c.z,"soot")
    if not c.plain:
        band(c,PF98,.481,.487,.09,"black")


def leg(c,length,r):
    p = c.p
    band(c,0,-.008,length*.63,r,"tube")
    band(c,0,length*.6,length,r*.73,"steel")
    band(c,0,length*.58,length*.64,r+.002,"black")
    c.add(slab(p,(0,0,length),(.025,.014,.009),.004),"park")
    c.add(rod(p,(-.019,0,0),(.019,0,0),.013),"steel")


def kornet_leg(c):
    band(c,0,-.008,.453,.017,"tube")
    band(c,0,.432,.540,.012,"steel")
    for z in (.031,.414,.442):
        band(c,0,z,z+.013,.020,"black")
    c.add(rod(c.p,(-.023,0,0),(.023,0,0),.014),"steel")
    c.add(slab(c.p,(0,0,.540),(.024,.013,.010),.003),"park")


def pf98_leg(c):
    leg(c,.225,.012)


# RPG-7V2, 953 mm empty, PG-7VL silhouette and PGO side sight.
# https://roe.ru/pdfs/pdf_4588.pdf
# https://www.smallarmssurvey.org/sites/default/files/SAS_weapons-rocket-launchers-RPG7.pdf
def rpg7(c):
    y = RPG
    band(c,y,-.308,.055,.0235,"steel")
    band(c,y,.037,.463,.038,"park")
    band(c,y,.462,.645,.032,"steel",.075)
    band(c,y,.624,.645,.077,"rubber")
    c.stain(.644-c.z,"soot")
    band(c,y,.071,.443,.042,"wood")
    for z in (.10,.24,.414):
        band(c,y,z,z+.015,.044,"steel")
    band(c,y,-.308,-.28,.028,"black")
    c.add(slab(c.p,(0,.037,-.052),(.019,.023,.067),.006),"park")
    handset(c,"wood")
    c.add(rod(c.p,(0,.048,.154),(0,-.053,.174),.015),"wood")
    c.add(slab(c.p,(0,.051,.157),(.016,.011,.024),.004),"steel")
    c.add(slab(c.p,(-.02,.09,-.038),(.011,.037,.048),.007),"park")
    c.add(slab(c.p,(-.035,.125,-.04),(.023,.032,.039),.009),"sight")
    sight(c,-.035,.157,-.119,.016,.018)
    for z in (-.261,-.093):
        c.add(slab(c.p,(0,.115,z),(.005,.026,.006),.002),"steel")
        c.add(slab(c.p,(0,.138,z),(.012,.005,.005),.002),"park")
    c.add(rod(c.p,(-.035,.126,-.06),(-.066,.126,-.06),.013),"black")
    if not c.plain:
        for s in (-1,1):
            c.add(capsule(c.p,(s*.04,.074,.105),(s*.04,.074,.421),.003),"wood")


def pg7vl(c):
    band(c,RPG,-.724,-.702,.012,"bright")
    band(c,RPG,-.706,-.56,.012,"tube",.0455)
    band(c,RPG,-.562,-.473,.0455,"tube",.043)
    band(c,RPG,-.474,-.392,.043,"tube",.017)
    band(c,RPG,-.393,-.302,.017,"steel")
    for z in (-.392,-.357,-.332):
        band(c,RPG,z,z+.007,.02,"park")
    if not c.plain:
        band(c,RPG,-.561,-.556,.046,"black")
        band(c,RPG,-.483,-.477,.045,"label")


def pieces(army):
    from people import ARMIES
    name = ARMIES[army][0]+" Launcher"
    # The launch unit stays on Prop. Its container or projectile comes away.
    body,load,support,tint,body_box,load_box,r = {
        "us":(javelin,javelin_tube,None,"505639",
              ((-.208,-.089,-.288),(.047,.25,.106)),((-.128,.003,-.696),(.128,.261,.524)),.106),
        "russia":(kornet,kornet_tube,kornet_leg,"505738",
                  ((-.18,-.238,-.374),(.08,.215,.179)),((-.107,.05,-.804),(.107,.264,.432)),.088),
        "china":(pf98,pf98_round,pf98_leg,"454d32",
                 ((-.14,-.088,-.664),(.094,.219,.393)),((-.108,-.001,.368),(.108,.214,.553)),.074),
        "rebels":(rpg7,pg7vl,None,"737043",
                  ((-.081,-.091,-.318),(.084,.202,.656)),((-.057,.02,-.731),(.057,.127,-.291)),.012),
    }[army]
    looks = {**arms.WEAPON_LOOKS, "tube":Look(tint,.54,.27,.52,.13,.05,"898978"),
             "label":Look("aea885",.78,0,.6,.13,.09),"wood":arms.REBEL_LOOKS["wood"],
             "receiver":Look("474a38",.49,.19,.6,.13,.05),"sight":Look("434639",.45,.23,.58,.15,.04)}
    rim = arms.muzzle(WEAPONS[name].muzzle,r)
    out = [
        Piece(name,body,*body_box,.00135,3600,500,.95 if body==pf98 else 1.1,.006,looks=looks,
              detail=arms.varnish if body==rpg7 else None,trim=rim if body==pf98 else None),
        Piece(name+" magazine",load,*load_box,.0016 if body!=rpg7 else .0011,1600,240,.7 if body!=rpg7 else 1.2,.006,
              looks=looks,trim=None if body==pf98 else rim),
    ]
    if support:
        tripod = support==kornet_leg
        out.append(Piece(name+" leg",support,(-.033,-.024,-.021),(.033,.024,.56 if tripod else .300),
                         .001,320 if tripod else 220,60 if tripod else 40,1.3,.004,looks=looks))
    return out
