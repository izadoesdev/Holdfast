"""Free Towns volunteers in patched work coats and municipal surplus."""
from mesh import UV_INSET, rotation
from people import LIVERY, garment, panel, trooper
from uniform import UNIFORM
from wardrobe import FACES, option


def town_sash(sleeve,kit):
    # One strip knotted on the outside of the right arm, clear of the elbow.
    x = sleeve.pivot.x
    first = len(sleeve.verts)
    uv = len(sleeve.uvs)
    garment(sleeve,[(x,1.254,0,.082,.092),(x,1.278,0,.092,.098),
                    (x,1.314,0,.083,.095),(x,1.354,0,.09,.103)],"tape",10,.006,kit)
    for i in range(first,len(sleeve.verts)):
        px,y,z = sleeve.verts[i]
        sleeve.verts[i] = (px,y+.22*z,z)
    sleeve.bulb((x+.085,1.3,-.021),(.026,.032,.042),"tape",kit.n(6),4)
    for side,end in ((-1,1.188),(1,1.222)):
        sleeve.hull([(end,.014,.035,.005,x+.097,side*.047-.021),
                     (1.257,.021,.044,.007,x+.092,side*.024-.021),
                     (1.304,.018,.021,.005,x+.085,-.021)],"tape")
    # Use the unprinted cloth above the three bars on the existing tape swatch.
    row = UNIFORM.tiles["tape"][1]
    top = 1-(row+UV_INSET)/UNIFORM.rows
    for i in range(uv,len(sleeve.uvs)):
        u,v = sleeve.uvs[i]
        plain = top-(top-v)/6
        assert 0 < (1-plain)*UNIFORM.rows-row < .25, "Town tie overlaps the printed bars"
        sleeve.uvs[i] = u,plain


class Workwear:
    def __init__(self, role):
        self.role = role
        self.work_hat = role in ("Line","Scout","Drone","Medic","Engineer")
        self.fabric = "sleeve" if role in ("Scout","Engineer","Mortar","Specialist") else "smock"
        self.long = role in ("Medic","Engineer","Sniper","Guard")

    def hem(self, hips, kit):
        # A carpenter's coat hangs below the belt, a driver's jacket gathers at it.
        low = .799 if self.long else .894
        width = .218 if self.long else .195
        garment(hips,[(0,low,.014,width,.152),(0,low+.03,.013,width+.005,.157),
                      (0,.966,.006,.194,.139),(0,.99,0,.181,.12)],self.fabric,12,.004,kit)
        garment(hips,[(0,low,.014,width+.003,.155),(0,low+.018,.014,width+.008,.161)],
                self.fabric if self.long else "elastic",kit.n(12))
        if kit.fine:
            hips.block((.012,(low+.97)/2,-.144),(.034,.97-low,.013),self.fabric)
            hips.pipe((.012,low+.035,-.15),(.012,low+.035,-.155),.007,"brass",n=6)

    def jacket(self, chest, kit):
        # Boxy storm yoke, offset closure and bellows pockets under the pack straps.
        front = -.17 if kit.fine else -.15
        chest.hull([(1.036,.365,.268,.072,0,0),(1.087,.403,.303,.083,0,0),
                    (1.316,.409,-2*front,.091,0,0),(1.403,.37,.286,.079,0,0),
                    (1.446,.295,.213,.064,0,0)],self.fabric)
        kit.box(chest,(.047,1.343,front+.004),(.09,.072,.031),"web",.006)
        chest.block((.012,1.232,front+.009),(.034,.314,.042),self.fabric)
        chest.block((-.007,1.228,front-.012),(.008,.304,.009),"zip")
        for s in (-1,1):
            chest.bar((s*.089,1.458,-.076),(s*.026,1.372,-.16),.06,.028,"collar")
            y = 1.156 if s<0 else 1.184
            kit.box(chest,(s*.093,y,-.165),(.142,.151,.064),"canvas",.016)
            kit.box(chest,(s*.093,y+.047,-.197),(.148,.054,.019),self.fabric,.008)
            if kit.fine:
                chest.pipe((s*.093,y+.035,-.206),(s*.093,y+.035,-.212),.009,"brass",n=8)
                chest.block((s*.093,y-.026,-.199),(.024,.077,.008),"strap")
        if self.role in ("Engineer","Medic","Guard"):
            for s in (-1,1):
                chest.bar((s*.145,1.425,-.121),(s*.104,1.26,front-.005),.034,.016,"light")

    def sleeve(self, sleeve, s, kit, rings):
        x = sleeve.pivot.x
        with option(sleeve,"Dress",(0,1,3,5)):
            garment(sleeve,[(x,.849,0,.055,.06),(x,.905,0,.068,.072)],"collar",rings)
            if kit.fine:
                sleeve.pipe((x+s*.057,.872,0),(x+s*.065,.872,0),.008,"brass",n=6)
        turned = (0,1,3,5) if self.role=="Line" and s<0 else (3,5)
        with option(sleeve,"Dress",turned):
            garment(sleeve,[(x,.891,0,.073,.079),(x,.914,0,.084,.088),
                            (x,.956,0,.085,.093)],"canvas",rings,.004)

        if s>0:
            town_sash(sleeve,kit)
        elif self.role=="Medic":
            panel(sleeve,(s*.302,1.305,0),.074,.074,self.role,rotation(0,-s*90),"linen")

        # Follow the arm above the town band, even with the jacket off.
        # The survey crew share Ranger faces but wear pale survey smocks.
        shoulder = {"Medic":"linen","Engineer":"light","Specialist":"leather",
                    "Drone":"dust"}.get(self.role)
        if shoulder:
            garment(sleeve,[(x,1.357,0,.085,.098),(s*.21,1.393,0,.086,.098),
                            (s*.194,1.434,0,.074,.084),(s*.167,1.463,0,.04,.056)],
                    shoulder,rings,.004)

    def hat(self, h, kit, role):
        # Survey crews share the Rangers' face sheet, including the hat.
        def crown(rows, tile):
            garment(h,rows,tile,12,.002 if role=="Scout" else 0,kit)
            band = [(x,y,z,w+.006,d+.006) for x,y,z,w,d in rows[1:3]]
            garment(h,band,"strap" if role=="Scout" else "binding",kit.n(12))
            x,y,z,_,_ = rows[-1]
            panel(h,(x,y-.003,z),.096,.092,role,rotation(90))

        if role=="Medic":
            with option(h,"Face",range(len(FACES))):
                # Close-fitting rescue helmet with a rubber lip and a brow cross.
                garment(h,[(0,1.66,.002,.12,.147),(0,1.673,.001,.127,.153),
                           (0,1.68,-.004,.122,.146)],"elastic",kit.n(12))
                crown([(0,1.675,-.005,.124,.149),(0,1.688,-.008,.125,.148),
                       (0,1.729,-.008,.12,.143),(0,1.772,-.006,.105,.124),
                       (0,1.796,-.004,.08,.092)],"linen")
                panel(h,(0,1.709,-.159),.064,.06,role,rotation(7),"linen")
        elif role=="Engineer":
            with option(h,"Face",range(len(FACES))):
                # Pressed ribs flank the patch. The hard hat peaks only at the front.
                garment(h,[(0,1.67,-.034,.131,.166),(0,1.678,-.034,.137,.173),
                           (0,1.689,-.012,.123,.149)],"trim",kit.n(12))
                crown([(0,1.682,-.012,.121,.147),(0,1.695,-.012,.123,.148),
                       (0,1.736,-.012,.119,.141),(0,1.78,-.012,.104,.12),
                       (0,1.806,-.012,.08,.089)],"trim")
                kit.box(h,(0,1.72,-.169),(.105,.055,.039),"metal",.011)
                panel(h,(0,1.72,-.191),.074,.029,"lamp")
                for s in (-1,1):
                    h.block((s*.048,1.72,-.189),(.009,.04,.008),"brass")
                    h.hull([(1.762,.028,.178,.01,s*.065,-.012),
                            (1.806,.022,.12,.009,s*.065,-.012),
                            (1.818,.016,.093,.007,s*.065,-.012)],"trim")
        else:
            with option(h,"Face",(0,2,5,7,9,11)):
                # Short peak for the raised hand, with a sun flap behind the ears.
                garment(h,[(0,1.521,.093,.104,.039),(0,1.605,.073,.117,.06),
                           (0,1.687,.053,.109,.077)],"dust",12,.004,kit)
                h.bulb((0,1.684,-.149),(.109,.011,.073),"roll",kit.n(12),5,rotation(-5))
                crown([(0,1.661,-.012,.113,.134),(0,1.689,-.013,.12,.143),
                       (0,1.731,-.013,.117,.138),(0,1.766,-.015,.106,.124),
                       (0,1.784,-.009,.081,.092)],"sleeve")
            with option(h,"Face",(1,3,4,6,8,10)):
                # A broad, level sun brim under a pinched canvas crown.
                garment(h,[(0,1.671,-.012,.178,.194),(0,1.682,-.012,.183,.199),
                           (0,1.691,-.012,.118,.14)],"roll",kit.n(14))
                crown([(0,1.682,-.012,.116,.14),(0,1.695,-.012,.122,.145),
                       (0,1.734,-.01,.111,.134),(0,1.792,-.006,.089,.117),
                       (0,1.805,0,.078,.105)],"roll")


class Volunteer(Workwear):
    def __init__(self):
        super().__init__("Line")
        self.fabric = "canvas"

    def hem(self, hips, kit):
        # The skirt flares over the hips and turns up just above the thigh pockets.
        garment(hips,[(0,.841,.012,.221,.161),(0,.882,.013,.22,.163),
                      (0,.961,.007,.197,.142),(0,1.055,0,.177,.119)],self.fabric,12,.005,kit)
        garment(hips,[(0,.835,.012,.223,.164),(0,.854,.012,.226,.169)],"bag",kit.n(12))
        hips.bar((-.007,.836,-.152),(-.007,.976,-.132),.036,.017,self.fabric)
        if kit.fine:
            hips.pipe((-.007,.883,-.15),(-.007,.883,-.16),.009,"brass",n=8)

    def jacket(self, chest, kit):
        # A canvas coat worn open over a knit shirt. The lapels turn back at
        # different heights and the left breast has been darned with denim.
        front = -.17 if kit.fine else -.15
        chest.hull([(1.034,.371,.267,.068,0,0),(1.106,.426,-2*front,.072,0,0),
                    (1.34,.414,-2*front,.078,0,0),(1.414,.36,.253,.076,0,0),
                    (1.45,.274,.202,.064,0,0)],self.fabric)
        chest.block((-.007,1.207,front),(.036,.227,.022),"bag")
        for y in (1.132,1.207,1.282):
            chest.pipe((-.007,y,front-.008),(-.007,y,front-.017),.01,"brass",n=kit.n(6))
        chest.hull([(1.296,.024,.024,.006,-.007,front),
                    (1.343,.087,.031,.007,-.015,front),
                    (1.416,.17,.043,.009,0,-.133),
                    (1.469,.15,.041,.009,0,-.099)],"scarf")
        for s in (-1,1):
            chest.hull([(1.301,.019,.028,.007,-.007,front-.012),
                        (1.372,.052,.051,.012,s*.064,front-.006),
                        (1.425,.077,.055,.015,s*.092,-.122),
                        (1.47+s*.013,.053,.046,.012,s*.098,-.061)],"dust")
        kit.box(chest,(-.073,1.258,front-.002),(.097,.091,.018),"cloth",.008,rotation(0,0,-9))
        if kit.fine:
            for i in range(4):
                x,y = -.112+i*.021,1.309-i*.003
                chest.bar((x,y-.011,front-.011),(x+.006,y+.007,front),.003,.004,"seam")
        chest.hull([(1.107,.104,.019,.006,.084,front-.005),
                    (1.13,.132,.035,.008,.084,front-.012),
                    (1.263,.136,.054,.012,.084,front-.021)],"bag")
        kit.box(chest,(.084,1.257,front-.048),(.139,.022,.012),self.fabric,.004)

    def hat(self, h, kit, role):
        with option(h,"Face",(0,4,10)):
            # A ribbed watch cap with a doubled cuff and a collapsed crown.
            garment(h,[(0,1.658,-.013,.108,.132),(0,1.709,-.014,.111,.133),
                       (0,1.765,-.007,.109,.123),(.021,1.814,.021,.094,.092),
                       (.054,1.839,.043,.049,.053),(.076,1.845,.048,.022,.026)],
                    "scarf",12,.005,kit)
            garment(h,[(0,1.651,-.012,.107,.134),(0,1.666,-.012,.12,.143),
                       (0,1.719,-.012,.118,.142),(0,1.724,-.012,.111,.133)],
                    "elastic",12,.003,kit)
        with option(h,"Face",(1,6,7)):
            # A low cloth cap pulled forward over a worn leather peak.
            h.bulb((0,1.669,-.157),(.103,.012,.091),"leather",kit.n(12),5,rotation(-7))
            garment(h,[(0,1.656,-.014,.108,.131),(-.009,1.683,-.048,.136,.177),
                       (-.012,1.726,-.019,.127,.148),(0,1.762,.006,.087,.094),
                       (.008,1.77,.017,.047,.056)],"roll",12,.004,kit)
        with option(h,"Face",(2,3,8)):
            garment(h,[(0,1.65,-.014,.174,.193),(0,1.66,-.014,.178,.197),
                       (0,1.697,-.014,.122,.142)],"canvas",14,.004,kit)
            garment(h,[(0,1.675,-.014,.119,.14),(0,1.699,-.014,.127,.15),
                       (0,1.743,-.012,.108,.127),(0,1.788,-.008,.093,.106)],"canvas",12,.003,kit)
        with option(h,"Face",(5,9,11)):
            # Expose the hairline, keeping the jaw and glasses on the shared face.
            garment(h,[(0,1.651,-.019,.09,.114),(0,1.69,-.015,.101,.127),
                       (0,1.739,-.016,.096,.115),(-.014,1.774,-.009,.072,.079),
                       (-.023,1.793,-.022,.031,.039)],"brow",12,.005,kit)
            h.bulb((-.026,1.704,-.116),(.068,.036,.034),"brow",kit.n(8),5,rotation(0,0,14))


def models():
    for role in LIVERY:
        model = trooper(role,workwear=Volunteer() if role=="Line" else Workwear(role))
        model.name = "Free"+role
        model.rival = True  # Export bind pose only, sharing the regular role's clips.
        yield model
