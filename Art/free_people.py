"""Free Towns irregulars in civilian layers and surplus webbing."""
from mesh import UV_INSET, authored, rotation
from people import garment, panel, trooper
from uniform import UNIFORM
from wardrobe import alternatives, option


def town_sash(sleeve,kit):
    # One strip knotted on the outside of the right arm, clear of the elbow.
    x = sleeve.pivot.x
    first = len(sleeve.verts)
    uv = len(sleeve.uvs)
    garment(sleeve,[(x,1.268,0,.086,.096),(x,1.282,0,.09,.098),
                    (x,1.313,0,.086,.097),(x,1.334,0,.09,.103)],"tape",10,.006,kit)
    for i in range(first,len(sleeve.verts)):
        px,y,z = sleeve.verts[i]
        sleeve.verts[i] = (px,y+.22*z,z)
    sleeve.bulb((x+.085,1.3,-.021),(.018,.025,.029),"tape",kit.n(6),4)
    for side,end in ((-1,1.218),(1,1.241)):
        sleeve.hull([(end,.01,.024,.004,x+.097,side*.031-.021),
                     (1.257,.017,.028,.006,x+.092,side*.019-.021),
                     (1.304,.018,.021,.005,x+.085,-.021)],"tape")
    # Use the unprinted cloth above the three bars on the existing tape swatch.
    row = UNIFORM.tiles["tape"][1]
    top = 1-(row+UV_INSET)/UNIFORM.rows
    for i in range(uv,len(sleeve.uvs)):
        u,v = sleeve.uvs[i]
        plain = top-(top-v)/6
        assert 0 < (1-plain)*UNIFORM.rows-row < .25, "Town tie overlaps the printed bars"
        sleeve.uvs[i] = u,plain


def surplus(part, kit, name, origin=(0,0,0)):
    piece = authored("Resistance",name if kit.fine else name+"_LOD1")
    part.fit(piece,origin,(1,1,1))


class Workwear:
    # Coat, trousers and two interchangeable head coverings over the knitted mask.
    outfits = {
        "Line":      ("leather","cloth","Wrap","Hood"),
        "Scout":     ("pad","web","Hood","Beanie"),
        "Guard":     ("smock","pad","Beanie","Beret"),
        "AntiArmor": ("web","smock","Beret","Wrap"),
        "Engineer":  ("canvas","cloth","Beanie","Wrap"),
        "Medic":     ("sleeve","smock","Wrap","Beanie"),
        "Drone":     ("cloth","pad","Hood","Wrap"),
    }

    def __init__(self, role):
        self.role = role
        self.fabric, self.trousers, self.first, self.second = self.outfits[role]
        self.long = role in ("Medic","Engineer","Guard")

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
        # A worn jacket under either a shoulder bag or a full chest rig.
        front = -.17 if kit.fine else -.15
        chest.hull([(1.036,.365,.268,.072,0,0),(1.087,.403,.303,.083,0,0),
                    (1.316,.409,-2*front,.091,0,0),(1.403,.37,.286,.079,0,0),
                    (1.446,.295,.213,.064,0,0)],self.fabric)
        chest.block((.012,1.232,front+.009),(.034,.314,.042),self.fabric)
        chest.block((-.007,1.228,front-.012),(.008,.304,.009),"zip")
        surplus(chest,kit,"Sling" if self.role in ("Scout","Medic","Engineer","Drone") else "Pouches")

    def scarf(self, chest, kit):
        if self.role in ("Line","AntiArmor","Medic"):
            surplus(chest,kit,"Scarf")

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

        if self.role in ("Drone","Scout"):
            # The old running jacket still has piping down each dropped shoulder.
            for z in (-.016,.016):
                sleeve.tube([(s*.205,1.452,z),(s*.276,1.406,z),(s*.304,1.368,z),
                             (s*.31,1.334,z),(s*.309,1.237,z),(s*.302,1.177,z)],
                            .006,"canvas",kit.n(6))
        if s>0:
            town_sash(sleeve,kit)
        elif self.role=="Medic":
            panel(sleeve,(s*.302,1.305,0),.074,.074,self.role,rotation(0,-s*90),"linen")

    def hat(self, h, kit):
        surplus(h,kit,"Knit",h.pivot)
        with alternatives(h,"Face"):
            with option(h,"Face",(0,2,5,7,9,11)):
                surplus(h,kit,self.first,h.pivot)
            with option(h,"Face",(1,3,4,6,8,10)):
                surplus(h,kit,self.second,h.pivot)
        if self.role=="Medic":
            panel(h,(0,1.681,-.155),.063,.047,self.role,rotation(7),"linen")
        elif self.role=="Engineer":
            kit.box(h,(0,1.687,-.154),(.078,.043,.03),"metal",.007)
            panel(h,(0,1.687,-.171),.056,.022,"lamp")


def models():
    from hud import FREE_INFANTRY
    for role in FREE_INFANTRY:
        model = trooper(role,workwear=Workwear(role))
        model.name = "Free"+role
        model.rival = True  # Export bind pose only, sharing the regular role's clips.
        yield model
