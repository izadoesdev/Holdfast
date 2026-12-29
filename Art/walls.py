"""Bake the shared scan arrays from 1k Poly Haven JPGs. See DEVELOPMENT.md."""
import json
from pathlib import Path
import sys

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, map_coordinates

from paint import encoded, image, linear, noise

FIELD = Path(__file__).resolve().parents[1]/"Assets/Resources/Field"
# Layer order in Glazing.shader. Match the colour of the corresponding dry paint in linear light.
SCANS = (("red_brick_03", "Village", 3), ("plastered_wall", "Bazaar", 7),
         ("concrete_wall_006", "Village", 10), ("clay_roof_tiles_02", "Village", 33),
         ("corrugated_iron_03", "Village", 19), ("old_planks_02", "Bazaar", 26),
         ("peeling_painted_wall", "Bazaar", 7), ("green_metal_rust", None, None))
Y = np.array([.2126, .7152, .0722], "f")


def pixels(photo):
    return linear(np.asarray(photo, "f")/255)


def swatch(atlas, slot):
    # Finish numbers even the six-column atlas in rows of eight.
    with Image.open(FIELD/"Models"/f"{atlas}.png") as sheet:
        n = sheet.width//(6 if atlas == "Village" else 8)
        x, y, pad = slot%8*n, slot//8*n, round(n*.068)
        return pixels(sheet.crop((x+pad, y+pad, x+n-pad, y+n-pad)).convert("RGB"))


def courses(photo):
    # Red Brick 03 has 14 beds per metre. Narrow the 15 mm recessed joint to
    # a nominal 10 mm, sharing the remaining height between the two brick faces.
    y = np.arange(photo.height)/photo.height
    pitch = 1/14
    joint = .010  # centre below the top edge of this scan, in metres
    offset = (y-joint+pitch/2)%pitch-pitch/2
    source = np.interp(abs(offset), [0, .005, pitch/2], [0, .0075, pitch/2])
    row = (y+np.sign(offset)*source-offset)*photo.height
    a = np.asarray(photo, "f")
    return image(a[np.floor(row).astype(int)%len(a)]*(1-row%1)[:, None, None] +
                 a[np.ceil(row).astype(int)%len(a)]*(row%1)[:, None, None]+.5)


def weather(model, paint, yaw):
    """Unroll the four facades, starting at the front corner. Follow surveyed openings across both storeys."""
    walls = json.loads((FIELD/"Masonry.json").read_text())["models"]
    shell = next(m for m in walls if m["name"] == model)
    boxes = np.reshape(shell["intact"], (-1, 6))
    x, _, z = shell["floors"][3:6]
    width, height = 1024, 256
    perimeter = 4*(x+z)
    u = (np.arange(width)+.5)*perimeter/width
    y = 8*(1-(np.arange(height)[:, None]+.5)/height)
    rng = np.random.default_rng(round(100*perimeter))
    mottling = noise(rng, width, height, round(perimeter), 8)
    streak = noise(rng, width, height, width//3, 9)
    # Isolate the old dry field before filtering. No atlas borders or painted storey bands.
    old = paint@Y
    dry = old[len(old)//3:2*len(old)//3]
    coarse = gaussian_filter(dry, len(old)/32, mode="reflect")
    tint = map_coordinates(coarse/coarse.mean(), [(len(dry)-1)*(.5+.48*mottling),
                           (len(old)-1)*(.5+.47*noise(rng, width, height, 6, 3))], order=1)
    damp = np.clip((1-y)+.18*mottling+.07*streak, 0, 1)
    value = tint*(1+.16*mottling)*(1-damp*(1-old[-len(old)//10:].mean()/dry.mean()))
    lime = model == "MerchantHouse"
    broad = noise(rng, width, height, round(perimeter/2), 4)
    chips = noise(rng, width, height, round(perimeter*4), 32)
    # Runoff eats into the lime coat at its toe and under the coping.
    runoff = np.clip(1.55-y, 0, 1)+np.exp(-abs(y-5.75)/.53)*np.maximum(0, streak+.45*mottling)
    exposure = runoff.copy()
    value *= 1+(.23 if lime else .75)*broad+.09*chips
    if not lime:
        # Match the scan's running bond and the Kiln house phase in DyeLot.
        phase = (797*.227+447*.319)%1
        beds = np.floor(14*(y+(15*phase)%1+.01)).astype(int)
        units = np.floor(5*(u+phase)+.5*(beds%2)).astype(int)
        stock = rng.uniform(-1,1,(beds.max()+1, units.max()+1))
        value *= 1+.31*stock[beds,units]
    # Blender x is reversed on import. Increasing u goes from -x to +x at the door.
    start = windows = 0
    for side, (axis, sign, half) in enumerate(((2, -1, x), (0, 1, z), (2, 1, x), (0, -1, z))):
        face = boxes[np.isclose(boxes[:, axis+(3 if sign > 0 else 0)], sign*(z if axis == 2 else x))]
        lane = (u >= start) & (u < start+2*half)
        south = max(0, np.cos(np.deg2rad(yaw+90*side)))
        value[:, lane] += .12*south*np.clip(y/6, 0, 1)*(1-damp[:, lane])
        edge = half-abs(u[lane]-start-half)
        exposure[:, lane] += np.exp(-edge/.49)*(1.3+.5*mottling[:, lane])
        if not lime:
            if side == 2:  # stove stack on the rear pitch
                value[:, lane] *= 1-.57*np.exp(-((u[lane]-start-half+1.838)/.84)**2-np.maximum(0,5.75-y)/1.13)
            # Short repairs follow whole courses, with staggered ends.
            for _ in range(5):
                a = start+rng.uniform(.55,2*half-.55)
                h = rng.uniform(.6,5.2)
                course = beds-round(14*(h+(15*phase)%1+.01))
                patch = (abs(course)<rng.integers(2,5)) & (abs(u[lane]-a+.1*(course%2))<rng.uniform(.28,.65))
                value[:, lane] *= 1+patch*rng.choice([-.29,.38])
        for box in face:
            # Two strips with the same ends and a gap between them bound one window.
            a, b = 2-axis, 5-axis
            heads = face[(face[:, a] == box[a]) & (face[:, b] == box[b]) & (face[:, 1] >= box[4])]
            if not len(heads):
                continue
            sill, head = box[4], heads[:, 1].min()
            if head <= sill:
                continue
            windows += 1
            along = start+half+(1 if side < 2 else -1)*box[[a,b]]
            distance = abs(u[None, lane]-along[:, None]).min(axis=0)
            below = np.maximum(sill-y, 0)
            rain = np.exp(-below/.41-(distance/.062)**2)*(y < sill)
            soot = np.exp(-np.maximum(0,y-head)/.34-((u[lane]-along.mean())/.58)**2)*(y > head)
            wash = np.exp(-below/.78-(distance/.26)**2)*(y < sill)
            exposure[:, lane] += 2*wash
            runoff[:, lane] += wash
            value[:, lane] *= 1-.37*rain*(1+streak[:, lane])-(.32 if lime else .49)*soot
            if not lime:
                value[:, lane] += .65*wash*np.maximum(0, .55+streak[:, lane])
        start += 2*half
    assert windows == 16 and np.isclose(start, perimeter) and np.isfinite(value).all(), model
    if lime:
        exposure = np.clip(1.35*exposure+.58*mottling+.42*chips+.24*streak, 0, 1)
        value *= 1-.29*np.minimum(runoff, 1)+.14*chips
        assert exposure.min()==0 and exposure.max()==1 and np.isfinite(exposure).all()
    return image(127.5*value/value.mean()+.5), image(255*exposure+.5)


def bake(folder):
    colour = Image.new("RGB", (1024*len(SCANS), 1024))
    normal = Image.new("RGB", (512*len(SCANS), 512))
    mask = Image.new("RGB", normal.size)
    wear = Image.new("L", (3072, 256))
    for layer, (name, atlas, slot) in enumerate(SCANS):
        def read(channel):
            with Image.open(folder/f"{name}_{channel}.jpg") as photo:
                if photo.format != "JPEG" or photo.size != (1024, 1024):
                    raise ValueError(f"Expected a 1k JPG for {name} {channel}")
                source = photo.convert("RGB")
                return courses(source) if layer == 0 else source

        scan = pixels(read("Diffuse"))
        if atlas:
            paint = swatch(atlas, slot)
            base = paint.mean((0,1), dtype="d")
        else:
            # One metre of painted steel. Keep scratches smaller than a base
            # paint texel, with no change of pigment or large rust stains.
            value = scan@Y
            broad = gaussian_filter(value, len(value)/(2*56.962), mode="wrap")
            grain = (value-broad)/np.maximum(value+broad, 1e-6)
            scan = np.repeat((1+grain)[:, :, None], 3, axis=2)
            base = np.full(3, .5)
        if layer == 6:
            # The red paint has a near-constant red channel. Isolate the darker
            # fissures and exposed render before replacing the pigment with lime.
            pigment = scan[:,:,:1]
            bare = np.clip(1-(pigment-scan[:,:,1:2])/.12, 0, 1)
            scan = (pigment/np.median(pigment))**1.6*(1-bare*np.array([.48,.55,.61], "f"))
        average = scan.mean((0,1), dtype="d")
        dyed = scan*(base/average).astype("f")
        if not atlas:
            assert dyed.min()>=0 and dyed.max()<=1, "steel detail exceeds the colour range"
        tile = image(encoded(dyed)*255+.5)
        baked = pixels(tile).mean((0,1), dtype="d")
        assert np.allclose(baked, base, atol=.002), name
        colour.paste(tile, (1024*layer, 0))
        # The length of the mean vector (including Z) drives TextureNormalFiltering.
        n = np.asarray(read("nor_gl"), "f")/127.5-1
        n /= np.linalg.norm(n, axis=2, keepdims=True)
        normal.paste(image(128+127.5*n).reduce(2), (512*layer, 0))
        finish = read("arm").reduce(2)
        finish = Image.merge("RGB", (*finish.split()[:2], Image.new("L", finish.size)))
        mask.paste(finish, (512*layer, 0))
        print(f"{name}: linear Y before tint {average@Y:.4f}, paint {base@Y:.4f}, baked {baked@Y:.4f}")
        if layer < 2:
            model, yaw = (("Mill", 2), ("MerchantHouse", -90))[layer]
            tone, exposure = weather(model, paint, yaw)
            wear.paste(tone, (1024*layer, 0))
            if layer == 1:
                wear.paste(exposure, (2048, 0))
    for kind, sheet in (("Colour", colour), ("Normal", normal), ("Finish", mask), ("Wear", wear)):
        sheet.save(FIELD/f"Wall{kind}.png")


if __name__ == "__main__":
    bake(Path(sys.argv[1]))
