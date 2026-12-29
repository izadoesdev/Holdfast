"""A single earthworks finish. Paint, relief and occlusion/roughness/metal share each island."""
from functools import cache
from math import pi

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

from machines import FleetAtlas
from mesh import MODELS, UV_INSET, UV_SPAN
from paint import image, noise, rgb

SACKS = ("baa17b", "ae9773", "a09068", "b29f7f", "b5a27c", "9c8c69")
SURFACES = {**dict(enumerate(SACKS)), "zinc":"838888", "rust":"545651",
            "liner":"c5ad84", "spill":"d9d6ce", "earth":"766958", "wood":"675c4d",
            "plank":"b0875a", "coal":"292922", "olive":"696546", "steel":"484a46"}
SOIL_GUTTER = 1/16


class WorksAtlas(FleetAtlas):
    def region(self,tile):
        x,y = self.tiles["wood"]
        if tile=="beam":
            return x,y,1,.6
        if tile=="endgrain":
            return x+.636,y+.632,.27,.27
        return super().region(tile)

    def side(self,tile,verts,ids):
        return super().side("wood" if tile=="beam" else tile,verts,ids)


FINISH = WorksAtlas("FinishEarthworks", SURFACES, 4)
# The staked pad and supply crates use the same names as the rest of works.site.
for key,source in dict(soil="earth",gravel="earth",rope="plank",amber="plank",crate="wood",web="olive",cargo="earth").items():
    FINISH.tiles[key] = FINISH.tiles[source]


def fade(x):
    return np.clip(x,0,1)


def surface(key, base, n):
    rng = np.random.default_rng(4152+list(SURFACES).index(key))
    def grain(cells, rows=None):
        return noise(rng,n,n,cells,rows)
    y,x = np.mgrid[:n,:n].astype("f")
    u,v = ((p+.5-n*UV_INSET)/(n*UV_SPAN) for p in (x,y))
    cloud = grain(5)+.54*grain(13)+.29*grain(32)
    grit = grain(131)+.65*grain(247)
    fibre = rng.normal(size=u.shape).astype("f")
    colour = rgb(base)
    tone = 9*cloud+6*grit+4*fibre
    rough = .83+.04*grit
    metal = np.zeros_like(u)
    height = .14*grit+.06*fibre
    if isinstance(key,int):
        # Wrap around the bag from the underside. The two yarns trade places at every crossing.
        warp = (u+.009*cloud+.003*grain(6,30))*(82+3*(key%3))
        weft = (v+.005*grain(26,4)+.014*np.sin(5*u+key))*(92-key%3*4)
        a,b = np.sin(pi*warp),np.sin(pi*weft)
        weave = a*b+.28*(a*a+b*b)
        down = abs(v-.5)*2
        damp = fade(2.25*down-1.12+.31*cloud+.09*grit+.09*(key-3))
        dirt = fade(1.1*grain(8)+.6*grain(38)+.25*grit-.37+.43*damp)
        bleach = fade(.43-.78*down+.37*cloud)
        tone += 14*weave-37*damp-35*dirt+17*bleach+6*grain(75,5)
        rough -= .17*damp
        # Fold ridges converge at the pulled ends. Keep the relief low on the bed.
        edge = np.minimum(u,1-u)
        folds = (v+.018*cloud+.18*edge*np.sin(15*v+key)+.11*edge)*pi
        tuck = (np.sin(folds*28+key)+.46*np.cos(folds*57))*fade(1-3.9*edge)
        seam = np.minimum(abs(v-.25),abs(v-.75))+.005*cloud
        hem = np.minimum(seam,abs(edge-.02))
        thread = (abs(hem-.006)<.0023)&(np.sin(246*(u+v))>-.34)
        tone += 12*tuck+37*thread-32*(hem<.003)+11*(hem<.009)
        height += .26*weave+.86*tuck+.69*(hem<.009)+.51*thread-.55*(hem<.003)+.26*dirt
    elif key=="liner":
        # Compression pockets between wires, and doubled fabric at the binding.
        pleat = grain(28,3)+.52*grain(56,6)
        pockets = (np.sin(u*pi*14)*np.sin(v*pi*16))**2
        seam = abs(v-.036+.002*cloud)
        damp = fade(4*v-3+.51*cloud+.11*grit)
        tone += 10*pleat+13*pockets-52*damp-28*(seam<.004)-15*(v<.035)
        height += .65*pleat+1.25*pockets+.87*(v<.036)
        rough -= .14*damp
    elif key in ("earth","spill"):
        crumbs = grain(35)+.7*grain(68)+.37*grit
        stone = fade(3*(crumbs-.61))
        tone += 15*cloud+16*crumbs+24*stone+8*fibre
        height += 1.84*crumbs+1.7*stone+.34*grit
        rough += .08-.1*stone
    elif key=="wood":
        bark = grain(5,61)+.6*grain(12,155)
        split = fade(4*(-bark-.72))
        tone += 15*bark-34*split+9*grain(6,18)
        height += .64*bark-1.26*split
        # Weather checks radiate from the pith on the cut ends of the stringers.
        a,b = u-.814,v-.809
        radius = np.hypot(a,b)+.0034*cloud+.0015*grit
        ring = np.sin(540*radius+1.45*grain(19))
        checks = fade(1-abs(np.sin(8*np.arctan2(b,a)+.09*grit))*18)*fade(16*radius-.7)
        end = fade((.163-radius)*100)
        tone += end*(-27+12*ring-43*checks-11*bark)
        height += end*(.4*ring-1.42*checks-.5*bark)
    elif key=="plank":
        radius = np.hypot(u-.42+.02*cloud,v-.51+.014*cloud)
        ring = np.sin(187*radius+1.1*grain(9))
        crack = fade(2*(grain(3,117)-.64))
        tone += 13*ring-34*crack
        height += .23*ring-.47*crack
    else:
        # Mottled zinc on the wire, mill scale and exposed, oxidised steel on the angles.
        edge = np.minimum.reduce((u,v,1-u,1-v))
        polished = fade(1-65*edge+.24*grit)
        oxide = fade(1.7*cloud+.76*grit+.45*grain(59)-(.13 if key=="rust" else 1.97))
        if key=="zinc":
            tone += 8*np.round(2*grain(47))
            oxide = fade(oxide+.42*fade(grain(17)+.64*grit-.57))
        if key in ("olive","coal"):
            oxide *= .2
        colour = colour+(rgb("935331")-colour)*oxide[:,:,None]
        height += .24*oxide+.14*grain(4,121)
        tone += 41*polished+9*grain(4,96)
        metal = fade(.73+.25*polished-.68*oxide-.13*grit)
        rough = fade(.52-.17*polished+.27*oxide+.09*grit)
        if key=="zinc":
            # Matte zinc oxide diffuses the sky reflection on the wire and mesh.
            metal *= .57
            rough = fade(rough+.15)
    dy,dx = np.gradient(height)
    normal = np.stack((-dx,dy,np.ones_like(dx)),axis=2)
    normal /= np.linalg.norm(normal,axis=2,keepdims=True)
    ao = 1-.35*np.maximum(0,gaussian_filter(height,3)-height)
    maps = colour+tone[:,:,None], 127.5*(1+normal), 255*np.stack((ao,rough,metal),axis=2)
    if key=="earth":
        # Crossfade the unused margins. The bank repeats from the midpoint of
        # one gutter to the next, leaving the original soil crop intact.
        pad = int(n*SOIL_GUTTER)
        blend = (.5-.5*np.cos(np.linspace(0,pi,pad)))[:,None,None]
        for pixels in maps:
            for axis in (0,1):
                p = pixels.swapaxes(0,axis)
                p[:pad] = p[-pad:] = p[-pad:]*(1-blend)+p[:pad]*blend
    return maps


@cache
def paint_earthworks():
    n = 512
    sheets = {suffix:Image.new("RGB",(4*n,4*n)) for suffix in ("","_Normal","_Mask")}
    for key,base in SURFACES.items():
        x,y = FINISH.tiles[key]
        for sheet,pixels in zip(sheets.values(),surface(key,base,n)):
            sheet.paste(image(pixels),(n*x,n*y))
    for suffix,sheet in sheets.items():
        sheet.save(MODELS/f"{FINISH.name}{suffix}.png")
