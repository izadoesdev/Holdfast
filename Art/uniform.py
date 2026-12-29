"""Infantry textiles. After baking the regular clothes, run .art-env/bin/python Art/uniform.py for winter."""
import numpy as np

from mesh import Atlas


# A rebuilt soldier is baked, each army onto a sheet of its own. The strip along
# its top keeps flat samples in the same places for every army: the overview
# body and a lost limb take their paint from there.
FABRICS = ("cloth","sleeve","cover","rail","gear","pack","web","roll",
           "glove","sling","boot","shaft","weapon","sole","skin","wound")
# The vehicle crews' few pieces fill a smaller sheet and the special teams have
# one too, all laid out the same way.
SHEETS,CREWS,TEAMS = ({army: Atlas(name+suffix, FABRICS, columns=len(FABRICS))
                       for army,suffix in (("us",""),("russia","_Rival"),("rebels","_Free"),("china","_China"))}
                      for name in ("FinishInfantry","FinishCrew","FinishTeam"))
for sheet in (*SHEETS.values(),*CREWS.values(),*TEAMS.values()):
    sheet.rows = len(FABRICS)
INFANTRY = SHEETS["us"]     # Every army's samples lie where these do.


# Cut the winter clothes from the same panels. Keep hard fittings and the faces
# inside the hoods by asking the finish map which surface is fabric.
def winter_panels(pieces,tag,size):
    from PIL import Image, ImageDraw
    from scipy.ndimage import distance_transform_edt
    sheet = Image.new("I",(size,size),-1)
    draw = ImageDraw.Draw(sheet)
    panels = [""]
    for name,piece in pieces.items():
        if not name.startswith(tag+" ") or name.endswith("_LOD1"):
            continue
        panels.append(name.partition(" ")[2])
        for _,uv in piece.faces:
            draw.polygon([(u*size,(1-v)*size) for u,v in uv],fill=len(panels)-1)
    # Fill the bleed outside the seams too, or the summer pattern returns in the mipmaps.
    ids = np.asarray(sheet)
    ids = ids[tuple(distance_transform_edt(ids<0,return_distances=False,return_indices=True))]
    n = size//len(FABRICS)
    ids[:n] = 0
    for tile,panel in (("cloth","Leg"),("sleeve","Sleeve"),("cover","Helmet"),("glove","Glove"),("boot","Boot"),("shaft","Boot")):
        x = FABRICS.index(tile)*n
        panels.append(panel)
        ids[:n,x:x+n] = len(panels)-1
    return panels,ids


def winter_colour(army,panel,dye):
    # Winter references, for colour and coverage only. White shells leave the
    # chest rig and pack showing. The wet river valley gets dark rubber boots.
    # US Army Alaska, DVIDS 8265508 and api.army.mil/e2/c/downloads/440621.pdf p52.
    # Russian Northern Fleet, thebarentsobserver.com/security/shoigu-vows-more-troops-near-nordic-countries/163082.
    # Xinjiang patrol, k.sina.com.cn/article_6622175245_18ab6600d00100o9b0.html.
    # Civilian layers, Haj Omran, 964media.com/498973/.
    kind,_,cut = panel.partition(" ")
    if kind=="Boot":
        return "44433f" if army=="us" else "383733"
    if kind=="Glove":
        return dict(us="8e7a59",russia="696c61",china="464538",rebels="47443d")[army]
    if army=="rebels":
        # A wool cap and a borrowed coat, with different trousers. Keep the scarf print.
        if kind in ("Sleeve","Coat","Leg","Hood","Watch"):
            cut = cut.split(" ")[0]
            index = {"B":1,"C":2,"D":3,"work":1}.get(cut,0)
            cloth = ("434343","514b41","393d45") if kind=="Leg" else ("393e49","756352","4c5045","565253")
            return cloth[(index+dye)%len(cloth)]
        return None
    if panel=="Helmet" or panel=="Helmet scrim" or kind=="Head":
        if army=="china":
            return "343534"
    elif kind not in ("Leg","Sleeve","Coat") and panel!="Marksman hood":
        return None
    return dict(us="dbdbd3",russia="d0d1ca",china="dcdddf")[army]


def winter():
    from PIL import Image
    from scipy.ndimage import gaussian_filter
    from mesh import MODELS
    from people import ARMIES, store
    from kit import DYES
    pieces = store()
    for army,(tag,_) in ARMIES.items():
        for sheets,suffix in ((SHEETS,""),(TEAMS,"team"),(CREWS,"crew")):
            name = sheets[army].name
            finish = np.asarray(Image.open(MODELS/(name+"_Mask.png")))
            size = len(finish)
            panels,ids = winter_panels(pieces,tag+suffix,size)
            # At UV seams the nearest panel can be a pixel over the edge. The
            # material classes of soldier.Look are skin 0, cloth .5 and hard 1.
            kind = np.rint(finish[...,3]/127.5)
            protected = (kind==0)|(finish[...,2]>=128)
            ids[protected] = 0
            for garment in ("Leg","Sleeve","Coat","Glove","Boot"):
                assert any(p.split(" ")[0]==garment and (ids==i).any() for i,p in enumerate(panels)), (name,garment)
            wash = .72+.28*finish[...,0].astype("f")/255
            if army=="us":
                rng = np.random.default_rng(802)
                fleck = pixels(blotch(rng,12,10,size),3,rng,.45)
                wash *= (1-.11*(fleck>1.08)-.11*(fleck>1.85))*(1+.018*blotch(rng,23,19,size))
            for dye in range(DYES.get(army,1) if not suffix else 1):
                base = name+("ABC"[dye] if dye else "")
                original = np.asarray(Image.open(MODELS/(base+".png")).convert("RGB"))
                rgb = original.copy()
                # Retain stitching and the shadows in the folds, without reprinting the old camouflage.
                lum = rgb.mean(2,dtype="f")+3
                detail = np.sqrt(np.clip(lum/gaussian_filter(lum,2),.58,1.17))
                for i,panel in enumerate(panels):
                    ink = winter_colour(army,panel,dye)
                    if not ink:
                        continue
                    pick = ids==i
                    if panel.startswith(("Helmet","Head")):
                        pick &= kind==1
                    rgb[pick] = np.minimum(255,detail[pick,None]*wash[pick,None]*tone(ink)*255)
                assert np.array_equal(rgb[protected],original[protected]), base
                Image.fromarray(rgb).save(MODELS/(base+"Winter.png"))


# ---------------------------------------------------------- printed cloth

REPEAT = 1.024       # metres of cloth in one printed repeat
PRINT = 1024        # texels across it


def tone(code):
    return np.array([int(code[i:i+2],16)/255 for i in (0,2,4)])


def blotch(rng,tall,wide,size=PRINT):
    """Smooth unit-variance noise that repeats at the edge of the cloth."""
    from scipy.ndimage import gaussian_filter
    n = gaussian_filter(rng.normal(size=(size,size)),(tall,wide),mode="wrap")
    return (n-n.mean())/n.std()


def lay(cloth,field,level,ink,soft=.05):
    a = np.clip((field-level)/soft+.5,0,1)[...,None]
    return cloth*(1-a)+(ink if np.ndim(ink)>1 else np.asarray(ink))*a


def fade(a,b,t):
    t = np.clip(t*.5+.5,0,1)[...,None]
    return tone(a)*(1-t)+tone(b)*t


def pixels(field,cell,rng=None,scatter=0):
    """Snap a field to square dots, with loose dots along its borders."""
    k = field.shape[0]//cell
    f = field[:k*cell,:k*cell].reshape(k,cell,k,cell).mean((1,3))
    f /= f.std()
    if scatter:
        f = f+rng.normal(size=f.shape)*scatter
    f = np.repeat(np.repeat(f,cell,0),cell,1)
    return np.pad(f,((0,field.shape[0]-k*cell),(0,field.shape[1]-k*cell)),mode="wrap")


def camouflage(name):
    """One repeat of an army's cloth, sRGB 0 to 1."""
    rng = np.random.default_rng({"ocp":4,"emr":11,"emr worn":13,"xingkong":23,"flecktarn":31,"woodland":37,"multicam":43}.get(name,5))
    if name=="ocp":
        # Scorpion: khaki running into sage without a border, soft olive, bark
        # that keeps an edge, then small cream flecks and near-black beans.
        c = fade("9a8e6d","7c7c5c",blotch(rng,40,80)*.9)
        green,brown = blotch(rng,16,38),blotch(rng,14,34)
        c = lay(c,green+.12*blotch(rng,3,5),.30,fade("666c48","4f563a",blotch(rng,22,36)),.50)
        c = lay(c,brown-.30*green,.98,fade("5f4a35","4c3a2a",blotch(rng,18,30)),.16)
        c = lay(c,blotch(rng,5,13)+.35*green,1.55,tone("8a8d62"),.20)
        c = lay(c,blotch(rng,5,10)-.25*green+.20*brown,1.86,tone("b4a988"),.10)
        c = lay(c,blotch(rng,5.4,12)+.35*np.abs(green)-.15*brown,1.86,tone("302820"),.06)
    elif name in ("emr","emr worn"):
        # Digital flora: moss ground broken up by dark green, bark and near
        # black in 4 mm dots, dense in the heart of an island and loose round
        # it. A uniform fades and yellows faster than the armour over it.
        moss,green,bark,black = ("6b7048","37472c","483629","232322") if name=="emr" else ("7f7e56","4f5b3b","554534","33312c")
        c = np.broadcast_to(tone(moss),(PRINT,PRINT,3)).copy()
        a,b = blotch(rng,44,30)+.62*blotch(rng,15,11),blotch(rng,30,26)+.70*blotch(rng,11,9)
        c = lay(c,pixels(a,4,rng,.62),.04 if name=="emr" else .22,tone(green))
        c = lay(c,pixels(b,4,rng,.66),1.58,tone(bark))
        c = lay(c,pixels(blotch(rng,20,28)+.8*blotch(rng,7,12)+.35*a,4,rng,.62),1.62 if name=="emr" else 1.76,tone(black))
    elif name=="xingkong":
        # Starry sky, the 2019 pattern: warm sand under clouds of sage, rust
        # and dark violet that dissolve into loose 2 mm dots at their edges.
        c = np.broadcast_to(tone("978c70"),(PRINT,PRINT,3)).copy()
        a,b,d = (blotch(rng,19,23)+.55*blotch(rng,7,9) for _ in range(3))
        c = lay(c,pixels(a,2,rng,.85),-.28,tone("788167"))
        c = lay(c,pixels(a,2,rng,.55),.52,tone("505e47"))
        c = lay(c,pixels(b-.3*a,2,rng,.55),1.16,tone("75513f"))
        c = lay(c,pixels(d,2,rng,.55),1.42,tone("423b41"))
    elif name=="multicam":
        # MultiCam: the same recipe as Scorpion, lighter and sandier. Its cream
        # and dark twigs are longer and there are more of them.
        c = fade("a39372","858060",blotch(rng,40,80)*.9)
        green,brown = blotch(rng,15,36),blotch(rng,12,34)
        c = lay(c,green+.12*blotch(rng,3,5),.52,fade("6d6f50","595e42",blotch(rng,22,36)),.55)
        c = lay(c,brown-.30*green,1.12,fade("6b5742","55442f",blotch(rng,18,30)),.16)
        c = lay(c,blotch(rng,4.6,14)+.35*green,1.50,tone("959571"),.20)
        c = lay(c,blotch(rng,4.4,12)-.25*green+.20*brown,1.68,tone("c3b796"),.09)
        c = lay(c,blotch(rng,4.6,13)+.35*np.abs(green)-.15*brown,1.74,tone("352b22"),.06)
    elif name=="woodland":
        c = np.broadcast_to(tone("8d8258"),(PRINT,PRINT,3)).copy()
        a,b = blotch(rng,20,34),blotch(rng,18,30)
        c = lay(c,a,.05,tone("556041"))
        c = lay(c,b,.45,tone("5b4532"))
        c = lay(c,blotch(rng,9,17)+.4*b,1.18,tone("25241f"))
    else:
        raise KeyError(name)
    # Ink sits unevenly on the yarn and the cloth has been washed.
    c *= 1+.035*blotch(rng,30,30)[...,None]+.05*blotch(rng,.8,.8)[...,None]
    return np.clip(c,0,1)


class Sheet:
    """Colour and relief of one flat piece of cloth, drawn in metres.

    u runs round the limb from its inner seam and wraps, v runs up from the
    hem. `raised` is real thickness that shows in the outline (pockets);
    `relief` is seams and stitches that only turn the light."""
    def __init__(self,width,height,cloth,seed=1,texel=.0011):
        self.width,self.height,self.cloth = width,height,cloth
        self.w,self.h = max(8,round(width/texel)),max(8,round(height/texel))
        self.u,self.v = np.meshgrid((np.arange(self.w)+.5)*width/self.w,(np.arange(self.h)+.5)*height/self.h)
        self.rng = np.random.default_rng(seed)
        self.colour = self.sample(cloth)
        self.raised = np.zeros(self.u.shape)
        self.relief = np.zeros(self.u.shape)
        self.rough = np.full(self.u.shape,.93)
        self.metal = np.zeros(self.u.shape)

    def sample(self,cloth,turn=0):
        """Cut a fresh piece from the bolt, so no two panels ever line up."""
        if isinstance(cloth,str):
            return np.broadcast_to(tone(cloth),(self.h,self.w,3)).copy()
        ou,ov = self.rng.uniform(0,REPEAT,2)
        c,s = np.cos(turn),np.sin(turn)
        x = (self.u*c-self.v*s+ou)/REPEAT*PRINT
        y = (self.u*s+self.v*c+ov)/REPEAT*PRINT
        return cloth[(-y).astype(int)%PRINT,x.astype(int)%PRINT]

    def around(self,u):
        return (self.u-u+self.width/2)%self.width-self.width/2

    def box(self,u,v,w,h,r=.008,turn=0,flare=0):
        """Signed distance to a rounded panel, negative inside."""
        x,y = self.around(u),self.v-v
        a = np.radians(turn)
        x,y = x*np.cos(a)+y*np.sin(a),-x*np.sin(a)+y*np.cos(a)
        dx = np.abs(x)-(w/2+flare*(y/h))+r
        dy = np.abs(y)-h/2+r
        return np.hypot(np.maximum(dx,0),np.maximum(dy,0))+np.minimum(np.maximum(dx,dy),0)-r

    def seam(self,d,double=True,depth=.0016,where=None):
        """A felled seam along d = 0: a groove with rows of stitches beside it."""
        keep = np.ones(d.shape) if where is None else (where<0)
        self.relief -= depth*np.exp(-(d/.0014)**2)*keep
        self.relief += depth*.55*np.exp(-((d-.0045)/.0032)**2)*keep
        for at in ((.0022,.0078) if double else (.0024,)):
            self.stitch(d-at,keep)
        self.colour *= (1-.30*np.exp(-(d/.0013)**2)*keep)[...,None]

    def stitch(self,d,keep=1,pitch=.0042):
        run = self.u+self.v
        beat = (np.sin(run*2*np.pi/pitch)>-.35)
        line = np.exp(-(d/.0009)**2)*keep
        self.relief -= .0007*line*beat
        self.colour *= (1-.20*line*beat)[...,None]

    def patch(self,d,thick=.0012,raised=0,cloth=None,turn=0,stitched=True,edge=.0025,shade=1,rough=None):
        """Sew on a panel: a pocket, a flap or a doubled knee."""
        a = np.clip(-d/edge,0,1)
        a = a*a*(3-2*a)
        inside = np.clip(.5-d/.0011,0,1)[...,None]
        fresh = self.sample(self.cloth if cloth is None else cloth,turn)*shade
        self.colour = self.colour*(1-inside)+fresh*inside
        self.relief += thick*a
        if raised:
            b = np.clip(-d/.016,0,1)
            self.raised += raised*np.sqrt(np.clip(1-(1-b)**2,0,1))
        # A shadow gap where the panel meets the cloth below it.
        gap = np.exp(-(np.maximum(d,0)/.0022)**2)*(d>-.0008)
        self.colour *= (1-.38*gap)[...,None]
        self.relief -= .0010*gap
        if stitched:
            self.stitch(d+.0040)
            self.stitch(d+.0100) if stitched=="double" else None
        if rough is not None:
            self.rough = self.rough*(1-inside[...,0])+rough*inside[...,0]
        return d

    def tint(self,mask,colour,rough=None):
        mask = np.clip(mask,0,1)
        self.colour = self.colour*(1-mask[...,None])+tone(colour)*mask[...,None]
        if rough is not None:
            self.rough = self.rough*(1-mask)+rough*mask

    def dust(self,amount,colour="8f7d62"):
        """Ground worked into the cloth: heavier where `amount` says so."""
        from scipy.ndimage import gaussian_filter
        n = gaussian_filter(self.rng.normal(size=self.u.shape),(14,14),mode=("nearest","wrap"))
        n += .6*gaussian_filter(self.rng.normal(size=self.u.shape),(4,4),mode=("nearest","wrap"))/3.4
        n = n/n.std()
        self.tint(np.clip(amount*(1+.6*n),0,.85),colour)

    def flip(self):
        """The same piece for the other side of the body."""
        for name in ("colour","raised","relief","rough","metal"):
            setattr(self,name,getattr(self,name)[:,::-1].copy())
        return self


if __name__=="__main__":
    winter()
