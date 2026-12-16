"""Free Towns volunteers in patched work coats and municipal surplus."""
from mesh import rotation
from people import LIVERY, garment, panel, trooper
from wardrobe import option


class Workwear:
    def __init__(self, role):
        self.role = role
        self.soft_hat = role in ("Line","Scout","Drone","Medic")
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

    def hat(self, h, kit):
        # Short dockworker knit or a peaked utility cap, both over the shared headset.
        knit = self.role in ("Line","Drone")
        color = "linen" if self.role=="Medic" else self.fabric
        garment(h,[(0,1.657,-.012,.111,.132),(0,1.722,-.013,.12,.141),
                   (0,1.771,-.009,.107,.119),(0,1.793,.006,.052 if knit else .089,.078)],
                color,12,.003,kit)
        if knit:
            garment(h,[(0,1.65,-.009,.115,.139),(0,1.666,-.009,.125,.145),
                       (0,1.709,-.01,.124,.147)],"elastic",kit.n(12))
        else:
            h.hull([(1.657,.182,.123,.043,0,-.157),(1.669,.199,.144,.046,0,-.15),
                    (1.68,.183,.102,.04,0,-.134)],color)
        garment(h,[(0,1.703,-.012,.127,.149),(0,1.744,-.011,.121,.142)],"tape",kit.n(12))
        panel(h,(0,1.795,.006),.081,.076,"Scout" if self.role=="Drone" else self.role,rotation(90))


class Volunteer(Workwear):
    def __init__(self):
        super().__init__("Line")
        self.fabric = "cloth"

    def hem(self, hips, kit):
        # The skirt flares over the hips and turns up just above the thigh pockets.
        garment(hips,[(0,.841,.012,.221,.161),(0,.882,.013,.22,.163),
                      (0,.961,.007,.197,.142),(0,1.055,0,.177,.119)],self.fabric,12,.005,kit)
        garment(hips,[(0,.835,.012,.223,.164),(0,.854,.012,.226,.169)],"sleeve",kit.n(12))
        hips.bar((-.007,.836,-.152),(-.007,.976,-.132),.036,.017,self.fabric)
        if kit.fine:
            hips.pipe((-.007,.883,-.15),(-.007,.883,-.16),.009,"brass",n=8)

    def jacket(self, chest, kit):
        # Box-cut denim chore coat. Keep the shared breast patch on its backing.
        front = -.17 if kit.fine else -.15
        chest.hull([(1.034,.371,.267,.068,0,0),(1.106,.426,-2*front,.072,0,0),
                    (1.369,.435,-2*front,.078,0,0),(1.449,.329,.219,.069,0,0)],self.fabric)
        kit.box(chest,(.047,1.343,front+.004),(.09,.072,.031),"sleeve",.006)
        chest.block((-.007,1.238,front),(.036,.277,.022),self.fabric)
        for y in (1.132,1.207,1.282,1.357):
            chest.pipe((-.007,y,front-.008),(-.007,y,front-.017),.01,"brass",n=kit.n(6))
        # Wide turn-down collar and one open patch pocket with a rolled lip.
        for s in (-1,1):
            chest.hull([(1.38,.014,.024,.005,s*.073,front-.006),
                        (1.425,.105,.038,.012,s*.065,-.126),
                        (1.461,.059,.037,.01,s*.085,-.082)],"collar")
        chest.hull([(1.107,.104,.019,.006,.084,front-.005),
                    (1.13,.132,.035,.008,.084,front-.012),
                    (1.263,.136,.054,.012,.084,front-.021)],"sleeve")
        kit.box(chest,(.084,1.257,front-.048),(.139,.022,.012),self.fabric,.004)

    def hat(self, h, kit):
        # Keep the band and badge on the same Face island as their crown.
        def crown(rows, tile, band):
            garment(h,rows,tile,12,.002,kit)
            garment(h,band,"tape",kit.n(12))
            x,y,z,_,_ = rows[-1]
            panel(h,(x,y-.003,z),.092,.086,self.role,rotation(90))

        with option(h,"Face",(0,1,6,7)):
            # Low, full flat cap pulled forward over a worn leather peak.
            h.bulb((0,1.668,-.157),(.112,.012,.095),"leather",kit.n(12),5,rotation(-7))
            crown([(0,1.656,-.014,.112,.131),(0,1.693,-.042,.148,.181),
                   (0,1.734,-.019,.131,.15),(0,1.767,.006,.088,.093)],"sleeve",
                  [(0,1.697,-.041,.155,.187),(0,1.73,-.021,.141,.16)])
        with option(h,"Face",(2,3,8,9)):
            # A fisherman's canvas hat with a soft, downturned brim.
            garment(h,[(0,1.65,-.014,.174,.193),(0,1.66,-.014,.178,.197),
                       (0,1.697,-.014,.122,.142)],"canvas",14,.004,kit)
            crown([(0,1.675,-.014,.119,.14),(0,1.699,-.014,.127,.15),
                   (0,1.743,-.012,.108,.127),(0,1.788,-.008,.093,.106)],"canvas",
                  [(0,1.696,-.014,.134,.157),(0,1.74,-.012,.115,.134)])
        with option(h,"Face",(4,5,10,11)):
            # A tall watch cap slouches back above a doubled, ribbed cuff.
            garment(h,[(0,1.655,-.011,.111,.137),(0,1.668,-.011,.122,.146),
                       (0,1.71,-.011,.12,.143)],"elastic",kit.n(12))
            crown([(0,1.675,-.011,.112,.133),(0,1.705,-.011,.12,.142),
                   (0,1.75,-.005,.104,.121),(0,1.79,.008,.097,.111),
                   (.009,1.818,.021,.072,.081)],"roll",
                  [(0,1.706,-.011,.127,.151),(0,1.746,-.005,.111,.129)])


def models():
    for role in LIVERY:
        model = trooper(role,workwear=Volunteer() if role=="Line" else Workwear(role))
        model.name = "Free"+role
        model.rival = True  # Export bind pose only, sharing the regular role's clips.
        yield model
