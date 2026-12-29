"""Raiders. A canvas chest rig over whatever each man came in wearing."""
import numpy as np

import arms
import kit
import marksmen
import specials as teams
from sights import CROSS, Sight
from soldier import Clay, Look, Piece, ease, ellipsoid, join, noise, open_hand, rod, slab, tube, turned
from uniform import PRINT, tone
from wardrobe import option


FLEECE = "625a47"


def flannel():
    """Wide and narrow bands of dyed yarn across a faded oxblood shirt."""
    u = np.arange(PRINT)%64
    yarn = np.where(u<24,.75,np.where((u>=31)&(u<35),.30,0))
    check = (yarn[:,None]+yarn[None,:])*.5
    cloth = tone("744d48")+(tone("303036")-tone("744d48"))*check[...,None]
    stripe = (u>=45)&(u<47)
    cloth[stripe,:] = cloth[:,stripe] = tone("aa9082")
    return cloth


def streetwear(tag):
    # Leave the hem out below the web belt. The shoulder still fits under
    # the crossed canvas straps, even with the extra ease in the fleece.
    coat = ((.852,0,.010,.199,.151,2.3),(.890,0,.010,.202,.148,2.3),
            (.94,0,.008,.193,.137,2.3),(.986,0,.004,.184,.128,2.3),*teams.CLOSE[5:])
    # The fitted waist meets the web belt. Flare below it to
    # leave room for the trouser leg as the knee lifts.
    hem = ((.852,0,.001,.215,.163,2.3),(.900,0,.001,.210,.155,2.3),
           (.960,0,0,.187,.131,2.3),(.990,0,0,.187,.131,2.3),*coat[4:8])
    # Run the yoke out to the shoulder bone, sloping from the collar.
    yoke = ((1.33,0,.001,.187,.127,2.3),(1.37,0,.002,.202,.116,2.3),
            (1.394,0,.002,.212,.107,2.3),(1.415,0,.002,.201,.098,2.2),
            (1.435,0,.003,.170,.092,2.2),(1.453,0,.003,.119,.082,2))
    pieces = []
    for cut,colour,fleece,seed in (("","232e40",False,82),(" B",FLEECE,True,83),
                                   (" C",flannel(),False,84),(" D","55595b",True,85)):
        spec = dict(seed=seed,density=.78,rings=.63,crease=.40,sleeve=colour,coat=colour,
                    sleeves=kit.hooded_sleeve if fleece else kit.work_sleeve,
                    coats=kit.hooded_coat if fleece else kit.work_coat,
                    worn=("756758","79726a") if cut else ("5e6872","565e6a"),
                    cut=dict(coat=coat,sleeve=teams.SET,length=(1.04,1.10 if fleece else 1.06,1),
                             girth=(1.03,1.08 if fleece else 1.04,1),bend=(12,10 if fleece else 23,14)))
        top = kit.suit(tag,spec,cut,("sleeve","coat"))
        for sleeve in top[:2]:
            sleeve.distant_rows = (7,7)
            sleeve.grid[...,1] += .029*ease((sleeve.grid[...,1]-1.295)/.096)
            sheet = sleeve.sheet
            sheet.dust(.07+.35*np.exp(-((sheet.y-1.09)/.072)**2)+.31*np.exp(-(sheet.y-.838)/.055),"908065")
        # Keep the armhole on its cut line. The torso drape alone folds
        # the fabric back over the sleeve where it meets the deltoid.
        body = top[-1]
        # Spend two extra rings on the change of slope above the arm.
        rings,segments = body.rows
        body.rows = (np.sort(np.r_[rings,.852,.910]),segments)
        body.distant_rows = (7,11)
        cutline = tube((*hem,*yoke,*coat[-3:]),*body.grid.shape[:2])
        armhole = ease((np.abs(cutline[...,0])-.095)/.040)*ease((cutline[...,1]-1.245)/.075)
        waist = ease((1.065-cutline[...,1])/.065)*(.76+.24*ease((cutline[...,1]-.90)/.06))
        body.grid += (cutline-body.grid)*(armhole+waist)[...,None]
        sheet = body.sheet
        # Compress the pocket where the web belt runs over it.
        sheet.raised *= ease((np.abs(np.linspace(coat[0][0],coat[-1][0],sheet.h)[:,None]-.985)-.032)/.035)
        sheet.dust(.05+.33*np.exp(-(sheet.y-sheet.low)/.075)+.15*np.exp(-((sheet.y-1.36)/.09)**2),"89785f")
        pieces += top
    leg = ((.124,.098,-.002,.067,.086),(.150,.098,.001,.068,.086),(.20,.098,.006,.070,.086),*teams.OPEN[3:])
    for cut,cloth,draw,seed in (("","404e61",kit.jeans,86),(" B","776b50",kit.combat_trousers,87)):
        spec = dict(seed=seed,density=.80,rings=.72,leg=cloth,trousers=draw,
                    cut=dict(leg=leg,length=(1,1,1.06),girth=(1,1,1.03),bend=(12,14,18),loose=True))
        for trouser in kit.suit(tag,spec,cut,("leg",)):
            trouser.distant_rows = (8,8)
            grid = trouser.grid
            # The cuff narrows to about 40 cm round where it meets the shoe.
            cuff = ease((.38-grid[...,1])/.22)
            grid[...,0] -= .17*cuff*(grid[...,0]-.098*np.sign(grid[...,0]))
            grid[...,2] *= 1-.14*cuff
            if cut:
                sheet = trouser.sheet
                sheet.dust(.04+.55*np.exp(-(sheet.y-sheet.low)/.095)+.24*np.exp(-((sheet.y-.51)/.088)**2),"a39170")
            pieces.append(trouser)
    return pieces


def wrap(c):
    """Wound cotton with a knot over the ear and a wide end at the nape."""
    p,x,y,z = c.p,c.x,c.y,c.z
    a = np.arctan2(x,-z-.022)
    edge = y-1.656+.30*(z+.135)+.065*x
    crown = kit.dome(p,(0,1.653,-.022),(.090,.092,.119))
    folds = edge+.005*np.sin(3*a)+.11*x
    if not c.plain:
        crown -= .0022*noise(p,29,228,2)+.0014*np.sin(178*folds)
    c.add(np.maximum(crown, -edge),"scarf")
    for i in range(3):
        c.add(np.hypot(crown+.002,folds-.010-.020*i)-.011,"scarf",.004)
    c.add(ellipsoid(p,(.061,1.615,.070),(.030,.027,.026)),"scarf",.005)
    # The wide end hangs behind both ears, caught beneath the neck roll.
    radius = np.hypot(x,(z+.006)*.92)
    fall = radius-.083-.006*ease((y-1.522)/.060)
    if not c.plain:
        fall -= .0028*np.sin(10*a+23*y)+.0015*noise(p,38,229,2)
    edge = -.039-z+.32*(y-1.55)+.008*np.sin(3*a)
    c.add(np.maximum.reduce((fall,edge,1.480-y,y-1.649)),"scarf",.006)
    if not c.plain:
        u = a*.083
        weave = np.minimum(np.abs(((u+folds)/.014)%1-.5),np.abs(((u-folds)/.014)%1-.5))
        c.stain(weave-.135,"check")


def hood_up(c):
    """Loose double jersey. The rolled opening runs from brow to drawstring."""
    p,x,y,z = c.p,np.abs(c.x),c.y,c.z
    # A sewn point at the back, flattened at the brow.
    q = p.copy()
    q[:,1] -= .038*ease((y-1.67)/.10)*ease((z+.05)/.13)
    crown = kit.dome(q,(0,1.653,-.021),(.102,.105,.136))
    bag = ellipsoid(p,(0,1.552,.009),(.104,.128,.106))
    shell = join(crown,bag,.038)
    if not c.plain:
        shell -= .0035*noise(p,18,94,2)+.0028*np.sin(104*y+32*z+1.6*np.sin(x*51))*ease((1.68-y)/.12)
    # Cut a window across both cheeks and the forehead.
    edge = ellipsoid(p,(0,1.566,-.139),(.085,.115,.096))
    if not c.plain:
        shell -= .0015*np.exp(-(x/.002)**2)
    c.add(np.maximum(shell,-edge),"jersey")
    c.add(np.hypot(shell,edge)-.008,"jersey",.003)
    c.add(ellipsoid(p,(0,1.467,-.007),(.101,.035,.104)),"jersey",.014)
    if c.plain:
        return
    q = np.stack((x,y,z),1)
    c.add(kit.cable(q,((.035,1.473,-.096),(.036,1.428,-.108),(.033,1.391,-.123),(.031,1.350,-.134)),.0026),"cordage")
    c.add(rod(q,(.031,1.352,-.134),(.031,1.337,-.136),.0033),"black")


def chest_rig(c):
    """Take up the slack in the rifleman's straps over these thinner shirts."""
    q = c.p.copy()
    q[:,2] += .009*ease(c.z/.12)*ease((1.42-c.y)/.080)-.011*ease(-c.z/.12)
    q[:,1] += .002*ease((c.y-1.39)/.065)
    fitted = Clay(q,c.plain)
    kit.rebel_rig(fitted)
    c.d,c.m = fitted.d,fitted.m


def shoe(c):
    """A slimmer collar and sock inside the straight trouser cuff."""
    q = c.p.copy()
    ankle = ease((c.y-.073)/.050)
    q[:,0] *= 1+.14*ankle
    q[:,2] += (.006+.30*c.z)*ankle
    fitted = Clay(q,c.plain)
    teams.low_boots(fitted)
    c.d,c.m = fitted.d,fitted.m


def runner(c):
    """Low suede trainers, with a foam midsole and a darker tread."""
    shoe(c)
    if not c.plain:
        c.stain(np.maximum(c.y-.040-.011*ease((-c.z-.112)/.039),.013-c.y),"lace")
        c.stain(np.maximum(np.abs(c.y-.062-.35*(c.z+.044))-.009,np.abs(c.z+.018)-.058),"canvas")


def rebels():
    tag = "FTteam"
    men = {"Head":dict(kit.FREE_MEN["Head"],style="scarf",cloth="a79a7e"),
           "Head B":dict(kit.FREE_MEN["Head B"],style="hood",cloth="302d2a"),
           "Head C":dict(kit.FREE_MEN["Head C"],style="hood",cloth="212124"),
           "Head D":dict(kit.FREE_MEN["Head D"],style="gaiter",cloth="494538",locks=0)}
    looks = {**teams.HK_LOOKS,**arms.REBEL_LOOKS,**kit.COMMON_LOOKS(),**kit.FREE_LOOKS(),
             "gear":Look("847550",.92,grain=.14,dust=.15),"web":Look("58563b",.91,grain=.12,dust=.12),
             "belt":Look("3b332a",.88),"satchel":Look("4d5039",.84,grain=.12,dust=.14),
             "cord":Look("a8723a",.8,wear=0,dust=0,grain=0),"knit":Look("343033",.98,grain=.16),
             "jersey":Look(FLEECE,.96,grain=.16,dust=.14),"scarf":Look("afa384",.97,grain=.14),
             "check":Look("423e36",.97),"sock":Look("333339",.97),"guard":Look("222024",.66),
             "palm":Look("292421",.85),"glove":Look("403b37",.89,grain=.13,dust=.15)}
    trainers = {"canvas":Look("3b4146",.90),"suede":Look("8d887d",.92,dust=.48),
                "lace":Look("c0b9a6",.90,dust=.49),"sole":Look("302e2b",.90,dust=.34)}
    box = teams.box
    pieces = streetwear(tag)+kit.heads(tag,men,None,1600,215)
    pieces += [p for p in kit.common(tag) if p.name.split(" ",1)[1] in ("Spade","Mallet")]
    pieces += [p for p in teams.equipment(tag) if p.name.split(" ",1)[1] in ("Pack","Kit pouch","Aid pouch")]
    pieces += [
        Piece(tag+" Glove",kit.work_gloves,(-.075,.705,-.080),(.060,.905,.060),.0008,2180,230,1.35,.003,unbend=open_hand,version=2),
        Piece(tag+" Boot",runner,(-.075,-.004,-.205),(.075,.242,.095),.0014,960,120,1.05,.006,looks=trainers),
        Piece(tag+" Boot B",shoe,(-.075,-.004,-.205),(.075,.242,.095),.0014,960,120,1.05,.006),
        Piece(tag+" Wrap",wrap,*box(.116,1.475,1.77,-.16,.12),.0013,1100,155,1.3,.006),
        Piece(tag+" Raised hood",hood_up,*box(.125,1.31,1.82,-.18,.15),.0014,1220,180,1.2,.007),
        Piece(tag+" Hood",kit.hood,*box(.130,1.310,1.530,-.160,.190),.0016,800,120,1.1,.008,looks={"jersey":Look("55595b",.96,grain=.14,dust=.16)}),
        Piece(tag+" Watch cap",kit.watch_cap,*box(.105,1.59,1.765,-.150,.100),.0012,680,110,1.2,.005),
        Piece(tag+" Scarf",kit.scarf,*box(.125,1.330,1.535,-.155,.120),.0014,780,110,1.2,.007),
        Piece(tag+" Rig",chest_rig,*box(.240,1.050,1.49,-.215,.170),.0016,2280,338,1.05,.011,version=2),
        Piece(tag+" Field rig",chest_rig,*box(.240,1.050,1.49,-.215,.170),.0016,2080,310,1.,.011,
              looks={"gear":Look(kit.prints("woodland"),.92,grain=.14,dust=.13)}),
        Piece(tag+" Carrier",kit.rebel_carrier,*box(.225,1.085,1.51,-.215,.21),.0017,1950,290,1.,.012),
        Piece(tag+" AK pouch",kit.ak_pouch,(-.05,-.095,-.034),(.075,.122,.032),.0011,300,48,1.,.006),
        Piece(tag+" Radio",kit.hand_radio,(-.036,-.070,-.026),(.036,.235,.028),.001,300,44,1.,.005),
        Piece(tag+" Belt",kit.web_belt,*box(.215,.950,1.020,-.165,.160),.0014,440,90,1.,.006),
        Piece(tag+" Knee pad",kit.work_pad,(-.096,-.112,-.122),(.096,.104,.05),.0011,340,50,1.,.006,crop=((0,0,.010),(0,0,1))),
    ]
    gun = {**arms.REBEL_LOOKS,**{k:teams.HK_LOOKS[k] for k in ("can","sight","lens","rubber")}}
    pieces += [
        Piece(tag+" Rifle",rifle,(-.040,-.080,-.652),(.044,.125,.018),.0009,3060,390,1.5,.004,arms.varnish,gun,trim=arms.slant_brake()),
        Piece(tag+" Rifle magazine",arms.akm_magazine,(-.022,-.148,-.294),(.022,.066,-.128),.0008,480,44,1.5,.004,looks=gun),
        Piece(tag+" Wood stock",wood_stock,(-.037,-.035,-.010),(.037,.095,.256),.001,640,92,1.3,.004,arms.varnish,gun),
        Piece(tag+" Folding stock",folding_stock,(-.037,-.035,-.044),(.037,.095,.256),.0009,620,110,1.3,.004,looks=gun),
        Piece(tag+" Suppressor",suppressor,(-.033,.024,-.820),(.033,.093,-.605),.001,480,72,1.35,.004,looks=gun,trim=arms.muzzle(CAN,.023)),
        Piece(tag+" Thermal",thermal,(-.050,.036,-.225),(.050,.201,.089),.0009,1120,160,1.55,.004,looks=gun),
    ]
    return pieces,looks


class Raider(teams.Raid):
    fourth = True
    tops = {"":(0,4,8)," B":(1,5,9)," C":(2,6,10)," D":(3,7,11)}
    trousers = {"":(0,2,4,6,8,10)," B":(1,3,5,7,9,11)}
    shoes = {"":(0,3,4,7,8,11)," B":(1,2,5,6,9,10)}

    def head(self):
        for cut,men in self.tops.items():
            self.d.skull("Head"+cut,men)

    def helmet(self):
        from people import nape
        self.d.face("Wrap",self.tops[""],skin=nape)
        self.d.face("Raised hood",self.tops[" B"],skin=nape)
        self.d.face("Scarf",(0,2,4,6,8,10),skin=nape)
        self.d.face("Watch cap",self.tops[" D"])

    def layers(self):
        with option(self.d.bones["Chest"],"Face",self.tops[" D"]):
            self.d.hang("Chest","Hood")

    def vest(self):
        chest = self.d.bones["Chest"]
        with option(chest,"Face",(0,2,4,6,8,10)):
            self.d.hang("Chest","Rig")
        with option(chest,"Face",self.tops[" D"]):
            self.d.hang("Chest","Field rig")
        with option(chest,"Face",self.tops[" B"]):
            self.d.hang("Chest","Carrier")
            for x in (-.086,0,.086):
                self.d.hang("Chest","AK pouch",(x,1.172,-.186+.58*x*x),turned("y",-x*68))
        with option(chest,"Face",(0,3,4,7,8,11)):
            self.d.hang("Chest","Radio",(-.096,1.355,-.144),turned("y",10)@turned("x",12))

    def belt(self):
        self.d.hang("Hips","Belt")
        with option(self.d.bones["Hips"],"Face",(0,1,4,5,8,9)):
            self.d.hang("Hips","Aid pouch",(.054,.976,.162),turned("y",193))
        with option(self.d.bones["Hips"],"Face",(1,2,3,5,6,7,9,10,11)):
            self.d.hang("Hips","Kit pouch",(-.161,.958,.119),turned("y",135))

    def knees(self):
        for side in "LR":
            with option(self.d.bones["Leg"+side],"Face",self.trousers[" B"]):
                self.d.hang("Leg"+side,"Knee pad",self.d.bones["Shin"+side].pivot)

    def pack(self):
        self.d.hang("Chest","Pack")

    def weapon(self):
        akm = arms.WEAPONS["FT Rifle"]
        self.d.arm("Rifle",(-.098,1.164,-.1425),turned("y",22),akm._replace(eye=THERMAL) if self.heavy else akm._replace(muzzle=CAN))
        self.d.hang("Prop","Wood stock" if self.heavy else "Folding stock")
        if self.heavy:
            self.d.sighted("Thermal",THERMAL,Sight(.0220,.2920,.1180,CROSS,.0055))
        else:
            self.d.hang("Prop","Suppressor")

    @staticmethod
    def outline(part):
        arms.akm_outline(part)
        part.pipe((0,arms.BORE,-.615),CAN,.023,"weapon",n=6)


CAN = (0,arms.BORE,-.808)
THERMAL = (-.005,.153,.078)


def rifle(c):
    """The same worn receiver and fore-end on both guns."""
    arms.akm(c)
    c.cut(np.minimum(np.maximum(.003-c.z,.012-c.y),.008-c.z))
    sling = arms.SLINGS["FTteam Rifle"]
    c.add(kit.strap(c.p,teams.curve(sling,12),.024,.004 if c.plain else .0028,(-1,0,0)),"sling")
    for at in (sling[0],sling[-1]):
        c.add(kit.frame(c.p,at,(.006,.015,.005),.002),"steel")


def wood_stock(c):
    arms.akm(c)
    c.cut(c.z-.002)
    c.cut(np.maximum(c.z-.010,c.y-.014))
    # Keep the old wraps as dark grip tape. The sling itself lies on the left.
    c.stain(np.abs(c.z-.122+.10*(c.y-.030))-.027,"rubber")


def folding_stock(c):
    """The open triangle at the shoulder and the large round hinge of the AKMS."""
    q = np.stack((np.abs(c.x),c.y,c.z),1)
    arms.pin(c,-.022,.059,.014,.024,"receiver",.002)
    arms.pin(c,-.022,.059,.0085,.027,"steel",.001)
    c.add(slab(q,(.021,.045,.102),(.0036,.009,.128),.002,turned("x",6.5)),"receiver")
    c.add(slab(q,(.021,.034,.219),(.0045,.014,.016),.004),"black")
    c.add(slab(c.p,(0,.027,.239),(.024,.052,.006),.005,turned("x",-3)),"receiver")
    for y in (-.014,.068):
        c.add(rod(q,(.021,.031,.214),(.021,y,.237),.004),"steel")
    if not c.plain:
        c.cut(slab(q,(.025,.045,.102),(.002,.005,.097),.0018,turned("x",6.5)))
        c.cut(np.maximum(np.abs((c.y/.006)%1-.5)*.006-.001,.243-c.z+.05*(c.y-.027)))


def suppressor(c):
    teams.suppressor(c,CAN[2],-.614,.023)


def thermal(c):
    """A broad, shrouded objective, rubber eye cup and raised keypad."""
    x,y,back = THERMAL
    front = -.214
    marksmen.side_scope(c,-.089,y,x,front,back)
    c.add(slab(c.p,(x,y,-.106),(.029,.029,.060),.009),"sight")
    c.add(rod(c.p,(x,y,front),(x,y,-.154),.031,.028,edge=.003),"black")
    c.add(rod(c.p,(x,y,front+.010),(x,y,front+.022),.032,edge=.001),"sight")
    for at in (-.136,-.114,-.092):
        c.add(slab(c.p,(x,y+.030,at),(.012,.004,.008),.003),"rubber")
    if not c.plain:
        marksmen.glass(c,x,y,front,back,.029,.025)
        c.cut(np.maximum(np.abs((c.z/.008)%1-.5)*.008-.0015,np.maximum(.027-np.abs(c.x-x),np.abs(c.z+.126)-.026)))
