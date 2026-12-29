"""Turn simulated moments into the sheets the game plays.

pack.py <folder of raws> <out folder> <Name> [size=448] [first=0] [last=] [count=] [loop=0] [shade=1] [solid=0]
        [columns=8] [keep=1 thin=0 wane=0 foot=1 soft=0 side=0 top=0 rim=0 hem=0 rise=0 flame= cool=0 sheer=0]

count=N keeps only the N moments that say most. A sheet has room for 16, 32 or 64, and one more takes twice the space.
loop=N closes the run on itself: its last N moments melt into the N before its start.
shade=0 is for a cloud that lies on the ground or leaves a barrel, and throws no shadow of its own.
solid=1 is for one that hides as much when it is played small: soot, or a puff made at its own size.
keep is the share of the dust to leave in it, for a puff too small to hide much.
thin is how fast the cloud wears away each second after wane, and foot how many times faster it goes
at the ground than at its crown. From then on it also mixes into the air around it: soft is how many
metres its edges have blurred after one second, and twice that after four. side=.2 lets a cloud that has outgrown the widest window run out to
nothing over a fifth of the picture at either side and as far up from the bottom. top=.3 does the
same under an uneven dome that touches the top, for a column taller than its picture, and rim=.5
thins it all round towards an uneven oval, for dust that spreads over the ground. hem=.05 lets the lower edge of a
cloud that stands on the ground run out in an uneven haze so high, as a share of the picture. rise is how many
seconds the first dust takes to thicken, so a cloud starts as a veil. flame=2.96 enlarges a lasting fire until
its flames stand that many metres high. sheer=4 lets even the
thickest part of a cloud come apart from the first second on, four times as thick at first as what hides two thirds. cool=1 lets a ball of fire only cool, from white through orange and dark red to
soot, whatever the calculation did.

Three sheets, one cell per moment, rows from the top:
  <Name>Light  right, left and upper light (square roots), cover
  <Name>Body   half size: front light and fire (square roots), pale share, and depth, where the
               whole range is twice the width of the picture
  <Name>Drift  an eighth of the size: in red and green how far the dust goes before the next moment,
               in blue and alpha how far it has come since the last, both in widths of the earlier window
and <Name>.json with each moment's time, the width of its window in metres and the part of it that holds
anything, how wide the ball of fire in it grows and when that has burnt out, or for a run that closes on itself
how high its flames stand, and soft and wane if there are any. A ball that cools also says how much of it shines
and how high up, for the light it gives.
"""
import json
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

FIRE = 9.0
SWING = 0.125
FOOT = np.array([0.5, 0.73])
# The fuel leaves its opening this many metres above the ground.
FUEL_MOUTH = 3.2


def shrink(a, size):
    n = a.shape[0]
    if n == size:
        return a
    return np.stack([np.asarray(Image.fromarray(a[..., c]).resize((size, size), Image.LANCZOS if n < 2 * size else Image.BOX)) for c in range(a.shape[2])], -1)


def spread(values, weight):
    """Carry the light at the edge of the cloud outwards, so filtering never mixes in an empty pixel."""
    levels = []
    v, w = values * weight[..., None], weight
    while v.shape[0] > 1:
        levels.append((v, w))
        n = (v.shape[0] + 1) // 2
        pad = ((0, v.shape[0] % 2), (0, v.shape[1] % 2))
        v = np.pad(v, pad + ((0, 0),), mode="edge").reshape(n, 2, n, 2, -1).sum((1, 3))
        w = np.pad(w, pad, mode="edge").reshape(n, 2, n, 2).sum((1, 3))
    fill = v / np.maximum(w, 1e-6)[..., None]
    for v, w in reversed(levels):
        fill = fill.repeat(2, 0).repeat(2, 1)[: v.shape[0], : v.shape[1]]
        k = np.clip(w * 40, 0, 1)[..., None]
        fill = fill * (1 - k) + k * v / np.maximum(w, 1e-6)[..., None]
    return fill


def load(path):
    raw = np.fromfile(path, dtype=np.float32)
    n = int(round((raw.size / 10) ** 0.5))
    return raw.reshape(n, n, 10)[::-1]


def melt(a, b, share):
    """Mix two moments. Everything but cover and fire is an average over the dust in it."""
    ka, kb = a[..., 6:7] * (1 - share), b[..., 6:7] * share
    out = (a * ka + b * kb) / np.maximum(ka + kb, 1e-6)
    out[..., 6:7] = ka + kb
    out[..., 7] = a[..., 7] * (1 - share) + b[..., 7] * share
    return out


def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def wear(raw, worn, foot, side, top, oval, bulge, veil, hem, seconds, sheer=0):
    """Let light through a cloud as if it held less dust: less cover, and more light on what is left."""
    n = raw.shape[0]
    at = (np.arange(n, dtype=np.float32) + 0.5) / n
    # The ground is .27 of the way up the picture, and row 0 is its top.
    low = np.clip((0.75 - (1 - at)) / 0.48, 0, 1)
    keep = np.exp(-worn * (1 + (foot - 1) * low * low))[:, None] * np.ones((1, n), np.float32)
    rim = np.ones((n, n), np.float32)
    if side > 0:
        rim *= smooth(np.minimum(at, 1 - at) / side)[None] * smooth((1 - at) / side)[:, None]
    if top > 0 or oval > 0:
        up, across = np.maximum(0, 0.73 - at)[:, None] / 0.73, (at - 0.5)[None] / 0.5
        down = np.maximum(0, at - 0.73)[:, None] / 0.27
        # The angle goes by the rim's own shape, or its waves crowd together below the hit.
        turn = np.arctan2(across, up - down)
        ragged = 0.05 * np.sin(5 * turn + 1.1 * seconds) + 0.035 * np.sin(11 * turn - 1.7 * seconds + 2) + 0.02 * np.sin(23 * turn + 2.3 * seconds + 4)
        if top > 0:
            rim *= smooth((1 - np.sqrt(up * up + 0.6 * across * across) * (1.05 + ragged)) / top)
        if oval > 0:
            rim *= smooth((1 - np.sqrt(up * up + down * down + across * across) * (1.05 + ragged)) / oval)
    if bulge > 0:
        # What bursts out of a plate starts on a flat side, which shows where no plate stands behind it. Round that side
        # off by this share of the picture, with uneven lumps. It blurs as the smoke does.
        aside, up = (at - 0.5)[None], (0.73 - at)[:, None]
        lumps = 0.6 * np.sin(17 * aside + 1.3 * seconds + 0.5) + (0.35 * np.sin(51 * aside + 9 * up + 2) + 0.2 * np.sin(97 * aside - 14 * up + 4)) * np.exp(-5 * seconds)
        belly = smooth((up - bulge * (1 - np.exp(-25 * aside * aside)) + 0.015 + 0.03 * lumps) / (0.05 + 0.1 * np.sqrt(seconds)))
    if hem > 0:
        # Earth that comes down raises a haze where it lands. How much cloud there is below a point in its column says how
        # near the edge that is. Higher up, and in the first instant, an edge may be hard.
        aside, down = (at - 0.5)[None], smooth((at - 0.55) / 0.15)[:, None] * float(smooth(seconds / 0.7))
        deep = cv2.GaussianBlur(np.cumsum(raw[::-1, :, 6], 0)[::-1] / n, (0, 0), n / 90)
        rags = 1 + 0.2 * np.sin(29 * aside + 0.9 * seconds) + 0.15 * np.sin(71 * aside - 1.3 * seconds + 2)
        haze = 1 - down * (1 - smooth(deep / (hem * rags)))
    keep = keep * rim * veil
    depth = -np.log(np.clip(1 - raw[..., 6], 1e-7, 1))
    raw = raw.copy()
    # The thickest parts keep the most dust, and still they come apart in the end.
    depth = depth / (1 + depth * sheer)
    raw[..., 6] = (1 - np.exp(-depth * keep)) * np.clip(4 * rim, 0, 1)
    if hem > 0:
        raw[..., 6] *= haze
    if bulge > 0:
        raw[..., 6] *= belly
        raw[..., 7] *= belly
    raw[..., :6] = np.clip(raw[..., :6], 1e-5, 1) ** (0.45 + 0.55 * keep[..., None])
    raw[..., 7] *= np.clip(keep * 4, 0, 1)
    return raw


def sheer(time, given):
    """One over the most dust that is left on any line of sight, once the cloud comes apart."""
    most = float(given.get("sheer", 0))
    return float(smooth((time - 0.6) / 0.8)) * np.exp(0.4 * max(0, time - 0.9)) / most if most else 0


def mix(raw, metres, view, pitch):
    """Blur the dust, not the light: what has little of it counts for little. None of it gets under the ground."""
    blur = lambda a: cv2.GaussianBlur(a, (0, 0), metres * raw.shape[0] / view, borderType=cv2.BORDER_REPLICATE)
    depth = -np.log(np.clip(1 - raw[..., 6], 1e-7, 1))
    thick = blur(depth)
    out = np.stack([blur(raw[..., c] * depth) / np.maximum(thick, 1e-6) for c in range(10)], -1)
    out[..., 6], out[..., 7] = 1 - np.exp(-thick), blur(raw[..., 7])
    if pitch > 0:
        ground = (0.73 - (np.arange(raw.shape[0]) + 0.5) / raw.shape[0]) * view / np.tan(np.radians(pitch))
        out[..., 9] = np.minimum(out[..., 9], ground[:, None] - 0.3)
    return out


def moment(job):
    path, size, view, other, share, worn, foot, side, top, oval, bulge, veil, hem, seconds, blurred, pitch, sheer = job
    raw = load(path)
    if share > 0:
        raw = melt(raw, load(other), share)
    if blurred > 0:
        raw = mix(raw, blurred, view, pitch)
    if worn != 0 or side > 0 or top > 0 or oval > 0 or bulge > 0 or hem > 0 or veil < 1 or sheer > 0:
        raw = wear(raw, worn, foot, side, top, oval, bulge, veil, hem, seconds, sheer)
    n = raw.shape[0]
    cover = raw[..., 6]
    # Lights, share and depth mean something only where there is dust.
    body = spread(np.concatenate([raw[..., :6], raw[..., 8:]], -1), cover)
    fire = np.sqrt(np.clip(raw[..., 7], 0, FIRE) / FIRE)
    edge = np.ones((n, n), np.float32)
    rim = max(2, n // 128)
    ramp = np.clip((np.arange(n) + 0.5) / rim, 0, 1)
    ramp = np.minimum(ramp, ramp[::-1])
    edge = np.minimum(ramp[:, None], ramp[None])
    cover = cover * edge
    fire = fire * edge
    light = np.concatenate([np.sqrt(np.clip(body[..., [0, 1, 2]], 0, 1)), cover[..., None]], -1).astype(np.float32)
    rest = np.stack([np.sqrt(np.clip(body[..., 4], 0, 1)), fire, body[..., 6], body[..., 7] / (2 * view) + 0.5], -1).astype(np.float32)
    return [(np.clip(shrink(a, s), 0, 1) * 255 + 0.5).astype(np.uint8) for a, s in ((light, size), (rest, size // 2))]


def look(light, rest):
    """What the eye follows from one moment to the next: the outline, the flames and the folds."""
    front, fire = cv2.resize(rest, light.shape[:2])[..., :2].astype(np.float32).transpose(2, 0, 1)
    cover = light[..., 3].astype(np.float32)
    return 0.35 * cover + 0.45 * fire + 0.4 * cover * front / 255


def motion(pair):
    """How far everything goes between two moments, on the places it leaves and on those it reaches.

    Measured on the pictures. The wind of one moment says little about it, because a blast slows down
    within a fraction of the time between two, and its fastest dust is the thinnest."""
    before, after, ratio = pair
    size = before[0].shape[0]
    at = (np.arange(size) + 0.5) / size
    at = np.stack(np.meshgrid(at, at), -1)
    seen = lambda a, where, border: cv2.remap(a, (where * size - 0.5).astype(np.float32), None, cv2.INTER_LINEAR, borderMode=border)
    # Both through the later window, which is the wider one.
    a = np.clip(seen(look(*before), FOOT + (at - FOOT) / ratio, cv2.BORDER_CONSTANT), 0, 255).astype(np.uint8)
    b = np.clip(look(*after), 0, 255).astype(np.uint8)
    follow = cv2.DISOpticalFlow_create(cv2.DISOPTICAL_FLOW_PRESET_MEDIUM)
    leaves, reaches = follow.calc(a, b, None), -follow.calc(b, a, None)
    leaves = seen(leaves, FOOT + (at - FOOT) * ratio, cv2.BORDER_REPLICATE)
    # Rows run down the picture and heights run up.
    way = np.concatenate([leaves, reaches], -1) * np.array([1, -1, 1, -1]) / (size * ratio)
    return np.clip(np.round(128 + 255 * shrink(way.astype(np.float32), size // 8) / (2 * SWING)), 0, 255).astype(np.uint8)


def motions(cells, spans):
    """The sheet of motion: each moment holds the way to the next and the way from the last."""
    pairs = [(cells[n], cells[n + 1], spans[n] / spans[n + 1]) for n in range(len(cells) - 1)]
    with ProcessPoolExecutor() as pool:
        ways = list(pool.map(motion, pairs))
    still = np.full_like(ways[0], 128)
    return [np.concatenate([on[..., :2], came[..., 2:]], -1) for on, came in zip(ways + [still], [still] + ways)]


def choose(cells, spans, times, count):
    """The moments to keep so that a blend of the two around it comes closest to every one that goes."""
    size, total = 128, len(cells)
    at = (np.arange(size) + 0.5) / size
    at = np.stack(np.meshgrid(at, at), -1)
    # All in the widest window, each against how much of the picture it fills there.
    seen = []
    for (light, body), span in zip(cells, spans):
        where = (FOOT + (at - FOOT) * max(spans) / span) * light.shape[0] - 0.5
        picture = cv2.GaussianBlur(look(light, body), (0, 0), max(0.1, 0.5 * light.shape[0] * max(spans) / span / size))
        seen.append(cv2.remap(picture, where.astype(np.float32), None, cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT))
    best = {0: (0.0, [0])}
    for left in range(count - 1, 0, -1):
        # So many still have to follow, and as many moments have to be left for them.
        step = {}
        for i, (cost, way) in best.items():
            for j in range(i + 1, total - left + 1):
                more = cost
                for k in range(i + 1, j):
                    share = (times[k] - times[i]) / (times[j] - times[i])
                    more += (np.abs(seen[k] - seen[i] * (1 - share) - seen[j] * share).mean() / max(seen[k].mean(), 1e-6)) ** 2
                if (left > 1 or j == total - 1) and more < step.get(j, (np.inf,))[0]:
                    step[j] = (more, way + [j])
        best = step
    return best[total - 1][1]


def lay(path, pictures, columns):
    # Unity only compresses a sheet with smaller copies when both of its sides are powers of two.
    rows, s = 1 << ((len(pictures) + columns - 1) // columns - 1).bit_length(), pictures[0].shape[0]
    sheet = np.zeros((rows * s, columns * s, 4), np.uint8)
    for i, picture in enumerate(pictures):
        y, x = i // columns * s, i % columns * s
        sheet[y : y + s, x : x + s] = picture
    Image.fromarray(sheet).save(path, compress_level=9)
    print(path, sheet.shape, round(os.path.getsize(path) / 1e6, 2), "MB")


def ball_of_fire(cells, spans, times):
    """How many metres across the flame is when there is most of it, and when nine tenths of that have gone out."""
    wide, area = [], []
    for (_, body), span in zip(cells, spans):
        # Weather.shader glows by the third power of this channel. Below a quarter the smoke hides it.
        hot = 17 * (body[..., 1] / 255.0) ** 3 > 0.25
        across = np.nonzero(hot)[1]
        wide.append(np.subtract(*np.percentile(across, (98, 2))) * span / hot.shape[1] if len(across) else 0)
        area.append(hot.mean() * span * span)
    most = int(np.argmax(area))
    # What goes on burning under it does not count. A film that ends dark has none.
    left = min(area[most + 1 :], default=0)
    small = left + 0.1 * (area[most] - left)
    gone = next((n for n in range(most + 1, len(area)) if area[n] <= small), 0)
    if not gone or area[most] <= 0:
        return 0, 0
    before, after = area[gone - 1], area[gone]
    return round(wide[most], 1), round(times[gone - 1] + (before - small) / (before - after) * (times[gone] - times[gone - 1]), 2)


def shines(cells, spans, pitch, ball):
    """How much light a fire that comes and goes gives in each moment: the radius in metres of a disc as big as all that glows, and
    how many metres above the foot of the picture its middle is."""
    out = []
    for (light, body), span in zip(cells, spans):
        n = body.shape[0]
        cover = cv2.resize(light[..., 3], (n, n), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
        around = cv2.GaussianBlur(cover, (0, 0), 0.026 * n / 2)
        # As Weather.shader heats it: by the third power, and below a quarter all soot. A ball of fuel is cooler at the rim.
        fire = body[..., 1] / 255.0
        if ball:
            fire = fire * (0.6 + 0.4 * smooth((around - 0.35) / 0.65))
            fire = fire * np.clip(fire / 0.62, 0, 1) ** 0.833
        hot = 17 * fire**3 > 0.25
        rows = np.nonzero(hot)[0]
        high = (FOOT[1] - (rows.mean() + 0.5) / n) * span / np.cos(np.radians(pitch)) if len(rows) else 0
        out += [round(float(np.sqrt(hot.mean() / np.pi)) * span, 2), round(float(high), 2)]
    return out


def cool(cells, spans, times, ball, burns, pitch, lift=0.8, large=0.7, dark=0.85, white=12, crest=1.08, crack=0.75):
    """Let the ball of fire only cool. The simulation gives its folds; this gives how hot they are.

    Heat here is what Weather.shader makes of the channel: 1 is orange, 3 yellow, .25 the last dull red. It stays at
    white for the first quarter of the time the ball burns, falls by the same factor in equal times from there to dull red
    at dark, and falls sooner at the rim, where the soot meets the air. Folds share their glow with the seams between them,
    and the large ones stand out over the small. What burns in the opening below keeps its own heat."""
    out = []
    for (light, body), span, time in zip(cells, spans, times):
        n, clock = body.shape[0], time / burns
        wide = ball * n / span
        fire = body[..., 1].astype(np.float32) / 255
        cover = cv2.resize(light[..., 3], (n, n), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
        blur = lambda a, share: cv2.GaussianBlur(a, (0, 0), max(0.5, share * wide))
        mean = lambda share: blur(fire * cover, share) / np.maximum(blur(cover, share), 0.02)
        near, far = mean(0.03), mean(0.16)
        glow = (fire + lift * np.maximum(0, near - fire)) * np.clip(near / np.maximum(far, 0.02), 0.3, 2) ** large
        at = (np.arange(n, dtype=np.float32) + 0.5) / n
        up, aside = (FOOT[1] - at)[:, None] * span / np.cos(np.radians(pitch)), np.abs(at - FOOT[0])[None] * span
        top = FUEL_MOUTH + ball * (0.2 + 0.6 * max(0, clock - 0.8))
        jet = (1 - smooth((up - top) / (0.12 * ball))) * (1 - smooth((aside - 0.2 * ball) / (0.1 * ball))) * smooth((clock - 0.6) / 0.25)
        seen = (cover > 0.5) & (jet < 0.5)
        usual = max(0.12, np.percentile(glow[seen], 90)) if seen.any() else 1
        deep = cv2.distanceTransform((cover > 0.5).astype(np.uint8), cv2.DIST_L2, 5) / (0.5 * wide)
        age = clock * (1 + 0.3 * (1 - smooth(deep / 0.7)))
        heat = white * np.exp(-np.maximum(0, age - 0.25) * np.log(white / 0.7) / (dark - 0.25))
        steep = 0.4 + (crack - 0.4) * smooth((age - 0.2) / 0.6)
        # The shader's steps together: heat = 17 (fire (fire / .42)^.833)^3 = 149 fire^5.5.
        cooled = (heat / 149) ** (1 / 5.5) * np.clip(glow / usual, 0, crest) ** steep * np.clip(cover * 4, 0, 1)
        cooled = cooled * (1 - jet) + np.maximum(cooled, fire) * jet
        body = body.copy()
        body[..., 1] = (np.clip(cooled, 0, 1) * 255 + 0.5).astype(np.uint8)
        out.append((light, body))
    return out


def held(cells, ways, spans):
    """The part of each picture that shows anything before the next has taken over: from left to right and from bottom to
    top, so the game can leave out the rest. Carries the dust as Weather.shader does. A wider picture reaches past the edge."""
    size, parts = 256, []
    at = (np.arange(size) + 0.5) / size
    at = np.stack(np.meshgrid(at, at), -1)
    seen = lambda a, where: cv2.remap(a, (where * len(a) - 0.5).astype(np.float32), None, cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT)
    filled = [np.dstack([shrink(light, size)[..., 3], shrink(body, size)[..., 1]]).astype(np.float32) / 255 for light, body in cells]
    drift = [cv2.resize((way.astype(np.float32) - 128) / 255 * 2 * SWING * [1, -1, 1, -1], (size, size)) for way in ways]
    for n in range(len(cells) - 1):
        wider = spans[n + 1] / spans[n]
        here = FOOT + (at - FOOT) * max(1, wider)
        there = FOOT + (here - FOOT) / wider
        some = np.zeros((size, size), bool)
        for blend in (0, 0.25, 0.5, 0.75, 1):
            gone = seen(drift[n], here)[..., :2] * (1 - blend) + seen(drift[n + 1], there)[..., 2:] * blend
            shown = seen(filled[n], here - gone * blend) * (1 - blend) + seen(filled[n + 1], there + gone * (1 - blend) / wider) * blend
            some |= (shown[..., 0] > 0.006) | (shown[..., 1] > 0.06)
        rows, columns = np.nonzero(some.any(1))[0], np.nonzero(some.any(0))[0]
        if len(rows):
            (left, top), (right, bottom) = here[rows[0], columns[0]], here[rows[-1], columns[-1]]
            # The folds sway by a hundredth of the picture.
            part = [left - 0.015, right + 0.015, 0.985 - bottom, 1.015 - top]
        else:
            part = [0.5, 0.5, 0.27, 0.27]
        parts += [round(float(v), 3) for v in part]
    return parts


def flame_height(cells, spans, pitch):
    """How many metres high the flames of a lasting fire stand: up to where they are seen half of the time."""
    seen = 0
    for (_, body), span in zip(cells, spans):
        hot = 17 * (body[..., 1] / 255.0) ** 3 > 0.25
        # A row counts when a hand's breadth of it burns. A lone spark is no flame.
        seen = seen + (hot.sum(1) * span / hot.shape[1] > 0.1)
    rows = np.nonzero(seen > 0.5 * len(cells))[0]
    return round((rows.max() + 1 - rows.min()) * max(spans) / len(seen) / np.cos(np.radians(pitch)), 2) if len(rows) else 0


def main():
    folder, target, name = sys.argv[1:4]
    given = dict(a.split("=", 1) for a in sys.argv[4:])
    size, columns = int(given.get("size", 448)), int(given.get("columns", 8))
    head, *lines = open(f"{folder}/times.txt").read().splitlines()
    pitch = float(head.split()[-1])
    times = [float(l.split()[1]) for l in lines]
    spans = [float(l.split()[2]) for l in lines]
    first, last = int(given.get("first", 0)), int(given.get("last", len(times) - 1))
    fade = int(given.get("loop", 0))
    first += fade
    pick, turn = list(range(first, last + 1)), last - first
    name_of = lambda n: f"{folder}/f{n:03d}.raw"
    thin, wane, foot, soft, side, top, oval, bulge, rise = (float(given.get(k, v)) for k, v in (("thin", 0), ("wane", 0), ("foot", 1), ("soft", 0), ("side", 0), ("top", 0), ("rim", 0), ("belly", 0), ("rise", 0)))
    # Fresh dust is dense, so the veil has to be thin to show at all.
    kept = float(given.get("keep", 1))
    veil = lambda n: kept * (float(smooth(times[n] / rise)) ** 3 if rise > 0 else 1)
    # A window still following its cloud has nothing to cut off.
    wide = lambda n: min(1, max(0, 4 * spans[n] / max(spans) - 3))
    jobs = [(name_of(n), size, spans[n], name_of(n - turn), max(0, i - turn + fade) / max(1, fade), thin * max(0, times[n] - wane), foot, side * wide(n), top * wide(n), oval * wide(n), bulge, veil(n), float(given.get("hem", 0)), times[n], soft * max(0, times[n] - wane) ** 0.5, pitch, sheer(times[n], given)) for i, n in enumerate(pick)]
    with ProcessPoolExecutor() as pool:
        cells = list(pool.map(moment, jobs))
    os.makedirs(target, exist_ok=True)
    if (count := int(given.get("count", 0))) and count < len(pick):
        kept = choose(cells, [spans[n] for n in pick], [times[n] for n in pick], count)
        cells, pick = [cells[i] for i in kept], [pick[i] for i in kept]
    drift = motions(cells, [spans[n] for n in pick])
    ball, burns = (0, 0) if fade else ball_of_fire(cells, [spans[n] for n in pick], [times[n] - times[first] for n in pick])
    if given.get("cool", "0") != "0":
        cells = cool(cells, [spans[n] for n in pick], [times[n] - times[first] for n in pick], ball, burns, pitch)
    light, body = zip(*cells)
    for kind, pictures in (("Light", light), ("Body", body), ("Drift", drift)):
        folder = Path(target)
        if kind == "Light" and (source := folder / "Lights.burstlights").is_file():
            folder = folder / source.read_text().strip()
        lay(str(folder / f"{name}{kind}.png"), pictures, columns)
    entry = {"columns": columns, "loop": fade > 0, "shade": given.get("shade", "1") != "0", "solid": given.get("solid", "0") != "0", "times": [round(times[n] - times[first], 4) for n in pick], "spans": [round(spans[n], 3) for n in pick], "held": held(cells, drift, [spans[n] for n in pick])}
    if fade:
        entry["flame"] = flame_height(cells, entry["spans"], pitch)
        # A fire so many times as big burns the same way, only slower by the square root.
        if entry["flame"] and (grown := float(given.get("flame", 0)) / entry["flame"]):
            entry["spans"] = [round(w * grown, 3) for w in entry["spans"]]
            entry["times"] = [round(t * grown**0.5, 4) for t in entry["times"]]
            entry["flame"] = round(entry["flame"] * grown, 2)
    else:
        entry["ball"], entry["burns"] = ball, burns
        cools = given.get("cool", "0") != "0"
        if cools or given.get("shines", "0") != "0":
            entry["shines"] = shines(cells, entry["spans"], pitch, cools)
    if soft:
        entry["soft"], entry["wane"] = soft, wane
    json.dump(entry, open(f"{target}/{name}.json", "w"), separators=(",", ":"), allow_nan=False)


if __name__ == "__main__":
    main()
