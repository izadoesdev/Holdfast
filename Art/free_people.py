"""Free Towns volunteers in patched work coats and municipal surplus."""
from mesh import rotation
from people import LIVERY, garment, panel, trooper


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


def models():
    for role in LIVERY:
        model = trooper(role,workwear=Workwear(role))
        model.name = "Free"+role
        model.rival = True  # Export bind pose only, sharing the regular role's clips.
        yield model
