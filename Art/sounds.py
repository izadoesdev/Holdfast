"""Field sounds, recorded and synthesised: gunfire, grenades, mortars, rounds landing close,
the machines of the field and the radio.

A shot is a short blast at the muzzle played into the valley: a few echoes off
tree lines and buildings, then a rolling decay that loses its top as it fades.
Near takes keep the blast; far takes are mostly echo, the way gunfire sounds
from across the river. Every take is seeded, so a rebuild writes the same files.

Engines, tracks, tyres and fire are loops the runtime plays for as long
as the thing runs. Idle and load passages crossfade under acceleration.
All field edits and their sources are indexed with the sound credits.

    .art-env/bin/python Art/sounds.py

Writes 16-bit mono WAVs to Assets/Resources/Field/Sounds. FieldAudio.cs plays
them; the name before the take number is the sound, `Far` marks the far take,
and unnumbered sounds are loops except for the Radio interface keys.
"""
import csv
from functools import lru_cache
from pathlib import Path

import numpy as np
from scipy import signal
from scipy.io import wavfile

RATE = 44100
OUT = Path(__file__).resolve().parents[1]/"Assets"/"Resources"/"Field"/"Sounds"


def filtered(x, kind, cutoff, order=2):
    return signal.sosfilt(signal.butter(order, cutoff, kind, fs=RATE, output="sos"), x)


def times(n):
    return np.arange(n)/RATE


def fade(n, tau):
    return np.exp(-times(n)/tau)


def wander(rng, n, rate):
    """A smooth random curve around zero that turns about `rate` times a second."""
    knots = rng.standard_normal(int(n/RATE*rate)+4)
    curve = np.interp(np.arange(n), np.linspace(0, n, len(knots)), knots)
    return filtered(curve, "lowpass", rate*1.5)


def valley(rng, length, low, mid, high):
    """The rolling decay of open country, whose bands die away in `low`,
    `mid` and `high` seconds (60 dB). Unit energy; `place` sets its level."""
    n = int(length*RATE)
    t = times(n)
    noise = rng.standard_normal(n)
    diffuse = (filtered(noise, "lowpass", 380, 4)*10**(-3*t/low)
               + .7*filtered(noise, "bandpass", (380, 1900))*10**(-3*t/mid)
               + .35*filtered(noise, "highpass", 1900)*10**(-3*t/high))
    # The valley answers after the first echoes come back, and rolls like thunder.
    swell = np.clip(t/.06, 0, 1)**2
    roll = np.clip(1+.55*wander(rng, n, 5), .12, 2.4)
    ir = diffuse*swell*roll
    return ir/np.sqrt(np.sum(ir**2))


def place(rng, dry, length, low, mid, high, tail_db, echo_db, first, last, window=(.2, .4)):
    """Play a dry event into the valley. The rolling tail sits `tail_db` below
    the event's peak over `window` (seconds after it); each echo off a tree line
    or wall is a darker copy of the event, `echo_db` below it and quieter the
    later it returns."""
    n = int(length*RATE)
    dry = np.pad(dry, (0, max(0, n-len(dry))))[:n]
    peak = np.max(np.abs(dry))
    wet = signal.fftconvolve(dry, valley(rng, length, low, mid, high))[:n]
    level = wet[int(window[0]*RATE):int(window[1]*RATE)]
    wet *= peak*10**(tail_db/20)/np.sqrt(np.mean(level**2))
    for delay in np.sort(rng.uniform(first, last, rng.integers(3, 7))):
        at = int(delay*RATE)
        level = 10**((echo_db-14*(delay-first)/(last-first)+rng.uniform(-3, 3))/20)
        wet[at:] += level*filtered(dry[:n-at], "lowpass", 4200/(1+3*delay))
    return dry, wet


def finish(x, peak=.89):
    """End on silence and set the peak; the transient stays the loudest moment."""
    end = min(len(x), int(.04*RATE))
    x = x.copy()
    x[-end:] *= np.linspace(1, 0, end)
    return x/np.max(np.abs(x))*peak


# Recording indices, playback speed, high shelf, outdoor decay in seconds.
REPORTS = {
    "Marksman":   ((26, 27, 28, *range(9)),  .98, 1.18, 2.12),
    "Sniper":     ((29, 30, 31, 9, 10, 11, 13, 18, *range(14, 18)),  .94, 1.52, 2.85),
}


@lru_cache(maxsize=1)
def outdoor():
    """One clean attack per performance, followed by eight longer field returns."""
    rate, pcm = wavfile.read(Path(__file__).with_name("Outdoor takes.wav"))
    assert rate == RATE
    size = round(.08*RATE)
    count = 32  # Original tape layout. Only marksman and sniper attacks remain in use.
    x = pcm/32768.
    return x[:count*size].reshape(count, size), x[count*size:].reshape(-1, round(1.2*RATE))


# Seconds, playback speed, low-end weight, lower and upper cutoff (Hz).
RANGE = {
    "Rifle":        (1.57, 1.00, 0,    88, 15400),
    "RifleAK":      (1.61,  .94, 0,    84, 13800),
    "Machinegun":   (1.64, 1.00, 0,    78, 14600),
    "Coax":         (1.64, 1.00, 0,   162, 14600),
    "HeavyMG":      (1.73, 1.00, 0,   154, 14100),
    "Howitzer":     (2.40, 1.00, .28,  60, 12800),
    "Cannon":       (2.35,  .89, .53,  33, 11800),
    "Autocannon":   (1.25,  .86, .34,  58,  9800),
    "MortarLaunch": (1.35,  .90, .31,  48,  5800),
    "Grenade":      (1.83, 1.00, .14,  47, 12600),
    "Burst":        (1.98,  .97, .19,  40, 10900),
    "MortarBlast":  (2.35,  .87, .29,  30,  8800),
}

SMALL_ARMS = ("Rifle", "RifleAK", "Machinegun", "Coax", "HeavyMG")
MUZZLES = (*SMALL_ARMS, "Cannon", "Autocannon", "Launcher", "MortarLaunch", *REPORTS)


def range_takes():
    """Each cue owns one interval in the source. No part of a burst plays twice."""
    rate, samples = wavfile.read(Path(__file__).with_name("Range.wav"))
    assert rate == RATE
    used, start = {}, 0
    with Path(__file__).with_name("Range.tsv").open() as table:
        for row in csv.DictReader(table, delimiter="\t"):
            key = row["cue"]
            stop = start+int(row["frames"])
            a, b = float(row["from_s"]), float(row["to_s"])
            spans = used.setdefault(row["source"], [])
            assert abs((b-a)*rate-(stop-start)) <= 1 and stop > start, key
            assert all(min(b, end)-max(a, begin) <= 1/rate for begin, end in spans), key
            spans.append((a, b))
            yield key, samples[start:stop]/32768.
            start = stop
    assert start == len(samples)


def field_response(x, far):
    """Reduce recorder colour while retaining differences between takes."""
    # Limit correction on narrow-band distant takes to keep tape noise down.
    edges = (65, 250, 1000, 3000, 6000, 12000)
    target = (-11, -8, -4.5, -10, -23) if far else (-8.2, -8.0, -4.1, -2.6, -15)
    size = 2**(len(x)+1023).bit_length()
    f = np.fft.rfftfreq(size, 1/RATE)
    src = np.fft.rfft(x, size)
    power = abs(src)**2
    levels = [power[(f>=a)&(f<b)].sum() for a,b in zip(edges, edges[1:])]
    delta = target-10*np.log10(np.maximum(levels/power.sum(), 1e-9))
    response = np.interp(f, (150, 610, 1800, 4260, 8500), np.clip(delta, -8, 15))
    return np.fft.irfft(src*10**(response/20))[:len(x)]


@lru_cache(maxsize=1)
def responses():
    """Two streets, brick court, room, open field. See Sound credits.txt."""
    rate, pcm = wavfile.read(Path(__file__).with_name("Field responses.wav"))
    assert rate == RATE and pcm.shape == (5*RATE*3//2,)
    return np.split(pcm/32768., 5)


def small_arm(rng, x, n, far, family):
    # A broad early reflection, followed by the slower outdoor decay.
    # Take the texture from an actual field return.
    t = times(n)
    # A few downrange edits have up to 40 ms of air before the pulse.
    mounted = family in ("Coax", "HeavyMG")
    onset = np.argmax(abs(x) > (.18 if mounted else .04)*np.max(abs(x)))
    x = x[max(0, onset-12):]
    body = field_response(x, far)
    # Preserve the lower, hollow bark of the unsuppressed rifle.
    if family == "RifleAK":
        body += .82*filtered(x, "bandpass", (360, 1520))
    if mounted:
        # A short receiver bark between the cracks, without the main gun's sub-bass.
        body += filtered(x, "bandpass", (165, 490) if family=="HeavyMG" else (900, 2500))
        body = filtered(body, "highpass", 155, 4)
    x = body
    x *= np.exp(-times(len(x))*(19 if far else 36 if mounted else 25))
    direct = np.pad(x, (0, n-len(x)))
    attack = np.max(np.sqrt(np.mean(direct[:RATE//50].reshape(6, -1)**2, axis=1)))
    returns = outdoor()[1]
    room = returns[rng.integers(len(returns))]
    offset = rng.uniform(.011, .019)
    # Vary the path within one landscape. Never move the firing instant.
    start = rng.uniform(0, .026)
    pos = (t-offset)*rng.uniform(.96, 1.08)+start
    tail = np.interp(pos*RATE, np.arange(len(room)), room, left=0, right=0)
    tail *= np.clip((len(room)/RATE-pos)/.1, 0, 1)
    tail = filtered(tail, "bandpass", (60, 5100 if far else 11600))
    tail = field_response(tail, far)
    # Preserve local detail while evening out the eight response levels.
    window = round(.030*RATE)
    rms = np.sqrt(np.maximum(signal.fftconvolve(tail**2, np.ones(window)/window, mode="same"), 0))
    tail /= np.maximum(rms, rms.max()*.05)
    tail *= np.clip((t-offset)/.009, 0, 1)
    # After the first ground and wall returns the upper band dies away.
    late = np.clip((t-.115)/.19, 0, 1)
    tail += late*(filtered(tail, "lowpass", 1850)-tail)
    fall = rng.uniform(.070, .09) if far else rng.uniform(.083, .105)
    tail *= np.exp(-np.maximum(0, t-.020)/fall)+.148*np.exp(-t/.59)
    direct += tail*attack*rng.uniform(.108, .168)*(1.27 if far else 1)
    # The distant hillside answers the first wave. Only the decay of the
    # field recording is on the tape, so this cannot add another gunshot.
    delay = rng.uniform(.094, .213)
    u = (t-delay)*rng.uniform(.83, 1.14)
    field = responses()[4]
    hill = np.interp(u*RATE, np.arange(len(field)), field, left=0, right=0)
    hill = filtered(hill, "bandpass", (155, 1850 if far else rng.uniform(2350, 4100)))
    hill += late*(filtered(hill, "lowpass", 1650)-hill)
    hill *= np.clip(u/.009, 0, 1)*np.clip((1.36-u)/.5, 0, 1)
    hill *= attack*rng.uniform(.046, .105)/np.std(hill[(u>0)&(u<.13)])
    # Preserve the first ground return. Let the distant roll die away
    # before many quiet tails accumulate under a sustained volley.
    direct += hill
    direct *= .19+.81*np.exp(-np.maximum(0, t-.083)/.092)
    direct[:14] *= np.linspace(0, 1, 14)
    return finish(direct)


def range_report(key, samples):
    name = key.rstrip("0123456789")
    far = name.endswith("Far")
    family = name.removesuffix("Far")
    if family == "Bolt":
        return finish(filtered(samples, "bandpass", (260, 11700)))
    if family == "Vent":
        # The valve opening gives way to the steady rush of escaping gas.
        t = times(len(samples))
        jet = filtered(samples, "bandpass", (700, 8900))
        return finish(jet*np.minimum(t/.018, 1)*np.exp(-t/.98))
    if family == "Snap":
        # Align the ballistic crack with the arrival scheduled by FieldAudio.
        x = filtered(samples, "highpass", 870)
        peak = np.argmax(abs(x))
        lead = round(.023*RATE)-peak
        return finish(np.pad(x[max(0, -lead):], (max(0, lead), round(.04*RATE))))
    length, base, weight, lo, hi = RANGE[family]
    if far and family in ("Cannon", "Autocannon", "MortarBlast", "Burst"):
        length += .38
    n = round(RATE*length)
    rng = np.random.default_rng(1001+sum((i+1)*ord(c) for i, c in enumerate(key)))
    speed = base*rng.uniform(.96, 1.04)*(.95 if far else 1)
    y = np.interp(np.arange(n)*speed, np.arange(len(samples)), samples, right=0)
    y = filtered(y, "bandpass", (lo, hi))
    y /= np.max(abs(y))
    if family in SMALL_ARMS:
        return small_arm(rng, y[:round(len(samples)/speed)+192], n, far, family)
    y += filtered(y, "bandpass", (max(lo, 85), 420))*(.5 if far else .24)
    y[:14] *= np.linspace(0, 1, 14)
    if weight:
        # Stretch this recording's own low end for the body of the impulse.
        slow = np.interp(np.arange(n)*.61, np.arange(n), y, right=0)
        y += weight*filtered(slow, "lowpass", 360)
    if far:
        # The remote mortar microphone picked up an unusually bright crack.
        cutoff = 980 if family == "MortarLaunch" else 1780
        y = filtered(y, "lowpass", cutoff, 3)
    if family in ("Grenade", "Burst", "MortarBlast"):
        # Carry the uneven outdoor decay of a real shot beyond the next
        # trigger pull. Only the short direct impulse excites the terrain.
        t = times(n)
        y *= np.exp(-3.8*np.maximum(0, t-.086))
        room = outdoor()[1][rng.integers(len(outdoor()[1]))]
        offset = rng.uniform(.017, .035)
        tail = np.interp((t-offset)*len(room)/length, np.arange(len(room)), room, left=0)
        tail = filtered(tail, "bandpass", (75, 2650 if far else 6800))
        tail *= np.exp(-2.5*(t/length)**2)
        tail *= .061*np.max(abs(y))/np.std(tail[:RATE//4])
        return finish(y+tail)
    dry, wet = place(rng, y, length, length*.96, length*.69, length*.38,
                     -22 if far else -31, -11 if far else -15, .038, min(.55, .54*length), (.15, .225))
    total = dry+wet
    return finish(np.tanh(1.44*total/np.max(abs(total))))


def air_rip(rng, n, cross, decay):
    """A broad rush, a ragged upper edge and a scatter of short dry ticks."""
    t = times(n)
    u = t-cross
    speed = 1-.56*np.tanh(u/.042)+.04*wander(rng, n, 51)
    air = bend(rng, speed, rng.uniform(820, 1080), 340)
    air += .68*bend(rng, speed, rng.uniform(2450, 3050), 530)
    air += .47*band(rng, n, 160, 940)
    air *= np.clip(1+.37*wander(rng, n, 83), .18, 1.85)
    air *= np.clip(t/cross, 0, 1)**1.4*np.exp(-np.maximum(0, u)/decay)
    scatter(rng, air[int(cross*RATE):], 24, decay*3, 2450, 11200, 1.25)
    return air


def report(name, take, far):
    edits, speed, shelf, length = REPORTS[name]
    index = edits[take]
    rng = np.random.default_rng(34700+index)
    attacks, returns = outdoor()
    n = round(length*RATE)
    t = times(n)
    speed *= rng.uniform(.976, 1.024)
    source = attacks[index]
    dry = np.interp(np.arange(n)*speed, np.arange(len(source)), source, right=0)
    dry = filtered(dry, "highpass", 165)
    dry += shelf*filtered(dry, "highpass", 1800)
    dry /= np.max(np.abs(dry))

    # Keep the original air and uneven outdoor reflections. Change the
    # balance at distance while retaining exactly the same timing.
    room = returns[index%len(returns)]
    onset = rng.uniform(.016, .032)
    stretch = rng.uniform(.94, 1.08)*1.2/length
    field = np.interp((t-onset)*stretch*RATE, np.arange(len(room)), room, left=0, right=0)
    field = filtered(field, "highpass", 105)
    field *= .028/np.std(field[:RATE//4])
    # Let the early reflections breathe, then fade the recording bed away
    # before it can accumulate under the next group of sounds.
    field *= np.exp(-3.6*np.maximum(0, (t-.25)/(length-.25))**1.35)
    direct = dry[:round(.09*RATE)].copy()
    for delay, level in ((.041, .25), (.119, .13), (.28, .058)):
        at = int(RATE*delay*rng.uniform(.78, 1.26))
        dry[at:at+len(direct)] += level*filtered(direct, "lowpass", 4700/(1+delay*6))

    # A frayed air tail belongs to the sound at its source. The separate
    # moving pass is only audible where it crosses the listener.
    if name == "Sniper":
        dry += .104*air_rip(rng, n, .032, .123)
        scatter(rng, dry[round(.085*RATE):], 30, .39, 2600, 12000, .12)
    else:
        scatter(rng, dry, 18, .12, 2100, 10700, .093)
        dry += .065*band(rng, n, 1700, 6900)*np.clip(t/.012, 0, 1)*fade(n, .064)
    if far:
        mix = dry+3.4*field
        mix = signal.sosfiltfilt(signal.butter(3, 1650, fs=RATE, output="sos"), mix)
    else:
        mix = dry+field
    # The bidirectional distance filter can smear a little sound into
    # the preroll. Start on silence without rounding off the attack.
    mix[:16] *= np.linspace(0, 1, 16)
    return finish(mix)


def sniper_pass(take):
    """The mono source for a moving pass. The mixer controls direction and gain."""
    rng = np.random.default_rng(35300+take)
    n = round(.84*RATE)
    cross = .065
    x = air_rip(rng, n, cross, .115)
    at = round(cross*RATE)
    attack = outdoor()[0][29+take]
    rip = filtered(attack, "highpass", 1350)
    rip *= 6/np.max(np.abs(rip))
    x[at:at+len(rip)] += rip
    return finish(filtered(x, "highpass", 115), .84)


def band(rng, n, lo, hi):
    x = filtered(rng.standard_normal(n), "bandpass", (lo, hi))
    return x/np.std(x)


def bend(rng, rate, centre, width):
    """Move a noisy resonance without turning it into a pitched sine sweep."""
    n = len(rate)
    raw = rng.standard_normal(2*n)
    core = ring(raw, centre, width)
    return np.interp(np.cumsum(rate), np.arange(2*n), core/np.std(core))


def scatter(rng, x, count, span, lo, hi, gain):
    """A few hard pieces bounce late, smaller grains come down in a cluster."""
    for _ in range(count):
        delay = .018+span*rng.random()**1.6
        size = int(min(len(x)-int(delay*RATE), RATE*rng.uniform(.005, .026)))
        at = int(delay*RATE)
        tick = band(rng, size, lo*rng.uniform(.5, 1), hi)*fade(size, size/RATE/5)
        x[at:at+size] += gain*rng.uniform(.2, 1)*tick*np.exp(-delay/span)


def passing(seed, name):
    """Approach, close crossing and a descending air wake. Keep the change
    of pitch in the clip so it survives a fast camera or a slow frame."""
    rng = np.random.default_rng(seed)
    n = int(.59*RATE)
    t = times(n)
    centre, width, cross, decay = {
        "Rush": (720, 92, .038, .081),
        "Trail": (1390, 240, .045, .115),
    }[name]
    u = t-cross
    rate = 1-.43*np.tanh(u/(cross*.73))+.035*wander(rng, n, 62)
    wake = bend(rng, rate, centre*rng.uniform(.84, 1.16), width)
    wake += .7*band(rng, n, centre*.36, centre*2.6)
    if name == "Rush":
        wake += 1.25*band(rng, n, 85, 425)
    if name == "Trail":
        wake += bend(rng, rate, 365, 135)*np.clip(1+.4*wander(rng, n, 41), .2, 2)
    x = wake*np.clip(t/cross, 0, 1)**1.55*np.exp(-np.maximum(0, u)/decay)
    if name != "Trail":
        at = int(cross*RATE)
        x[at:] += 2*band(rng, n-at, 850, 8500)*fade(n-at, .0028)
    dry, wet = place(rng, x, .59, .71, .49, .28, -36, -21, .047, .19, (.09, .16))
    return finish(np.tanh(2*(dry+wet)/np.max(np.abs(x))), .84)


def mortar_incoming(seed):
    """A distant, unsteady whistle that dives into the burst in the last 1.6 s."""
    rng = np.random.default_rng(seed)
    n = int(1.6*RATE)
    u = times(n)/1.6
    # Start thin and high. The pitch bends down faster as the sound swells.
    # Keep a continuous core even when the noisy resonances die away.
    high = rng.uniform(1410, 1860)
    dive = .43*u+.57*u**rng.uniform(1.7, 3.3)
    low = rng.uniform(410, 830)
    pitch = high+(low-high)*dive
    pitch *= 1+.016*wander(rng, n, 9)+.011*wander(rng, n, 62)
    phase = 2*np.pi*np.cumsum(pitch)/RATE
    cry = np.sin(phase)+.18*np.sin(2*phase)
    # A fraying edge and a lower growl move with the whistle. Leave the
    # bottom open for the impact, even in the muffled distant mix.
    rate = pitch/high
    edge = bend(rng, rate, high*1.42, 79)
    growl = bend(rng, rate, high*.55, 112)
    grit = band(rng, n, 1800, 6600)
    flutter = np.clip(1+.16*wander(rng, n, 22)+.09*wander(rng, n, 84), .52, 1.48)
    scream = cry*flutter+.32*bend(rng, rate, high, 42)+.4*edge
    x = np.tanh(.83*u**1.14*(scream+u**1.5*(.26*growl+.15*grit)))
    # A faint answer from the valley, so the approach doesn't sit in a void.
    space = signal.fftconvolve(x, valley(rng, .9, .8, .5, .25))[:n]
    tail = slice(int(.7*n), n)
    x += space*.14*np.sqrt(np.mean(x[tail]**2)/np.mean(space[tail]**2))
    return finish(filtered(x, "highpass", 60), .84)


def radio(seed):
    """The radio as a unit answers: the key clicks on, a breath of squelch, the
    key clicks off. Kept in the voice band and short."""
    rng = np.random.default_rng(seed)
    length = rng.uniform(.13, .17)
    n = int((length+.06)*RATE)
    t = times(n)
    x = np.zeros(n)
    def click(at, weight):
        size = int(.0015*RATE)
        a = int(at*RATE)
        x[a:a+size] += weight*filtered(rng.standard_normal(size), "bandpass", (700, 3200))*np.exp(-np.arange(size)/(size/3))
    click(0, 1)
    gate = np.clip((t-.006)/.006, 0, 1)*np.clip((length-t)/.008, 0, 1)
    hiss = filtered(rng.standard_normal(n), "bandpass", (300, 3000), 4)*gate*(.8+.2*np.clip(wander(rng, n, 30), -1, 1))
    x += .32*hiss
    click(length+.004, .6)
    return finish(x, .5)


def desk():
    """Four different hand movements per control. Match the loudest A-weighted 100 ms of each gesture."""
    out = OUT.parent/"Desk"
    out.mkdir(exist_ok=True)
    mechanisms = [wavfile.read(OUT/f"Bolt{i}.wav")[1]/32768. for i in range(3)]
    # Each row describes a gesture on the board, in milliseconds. A negative speed lifts the page.
    gestures = {
        "Press": (-35, [(0,"switch",.8,1.34),(14,"stop",.32,1.3)]),
        "Open": (-30, [(0,"paper",.78,-1.15),(80,"tap",.54,1.12)]),
        "Close": (-30, [(0,"paper",.64,.91),(124,"stop",1,.88)]),
        "Select": (-30, [(0,"switch",1,1.1),(26,"key",.45,1.6)]),
        "Sent": (-30, [(0,"key",1,1.19),(9,"air",.48,1),(62,"switch",.64,1.31)]),
        "Refused": (-27, [(0,"stop",1,.84),(66,"stop",.86,.68),(76,"key",.3,.75)]),
        "Bought": (-30, [(0,"tap",.5,1.9),(35,"slide",.47,1.6),(73,"latch",1,1)]),
        "Queued": (-30, [(0,"pencil",.65,1.6),(87,"pencil",.6,2.7),(142,"tap",1,1.7)]),
        "Placed": (-30, [(0,"slide",.47,1.8),(42,"tap",1,.76),(65,"key",.36,.92)]),
        "Blocked": (-27, [(0,"slide",.76,1.2),(36,"stop",1,.59),(83,"tap",.35,.72)]),
        "Bind": (-30, [(0,"latch",.77,1.4),(62,"key",1,.84),(84,"stop",.56,1.2)]),
        "Recall": (-30, [(0,"key",1,1.45),(32,"latch",.63,1.5)]),
        "MapIn": (-30, [(0,"tap",.82,.89),(19,"paper",.9,-.66),(109,"paper",.67,-.92),(234,"tap",.57,1.19)]),
        "MapOut": (-30, [(0,"paper",.7,.88),(63,"paper",.8,.79),(167,"stop",1,.81)]),
        "Mark": (-30, [(0,"tap",.55,1.72),(13,"pencil",.8,1.04)]),
        "Step": (-35, [(0,"switch",1,1.85)]),
        "Joined": (-30, [(0,"slide",.51,.91),(78,"key",.86,1.05),(119,"switch",1,1.4)]),
        "Left": (-30, [(0,"key",1,.72),(32,"slide",.48,.82),(138,"stop",.6,.7)]),
        "Ready": (-30, [(0,"switch",.81,.88),(51,"switch",1,1.28),(66,"key",.48,1.27)]),
        "Count": (-35, [(0,"latch",.81,1.3),(16,"tap",.61,1.15)]),
        "Begin": (-30, [(0,"latch",1,.77),(74,"slide",.66,.75),(163,"key",1,.75),(180,"air",.38,.5)]),
        "Won": (-30, [(0,"paper",.62,-.64),(180,"slide",.6,.91),(285,"tap",1,.79),(328,"key",.53,1.11)]),
        "Lost": (-30, [(0,"key",.6,.72),(31,"air",.45,.61),(164,"paper",.64,.58),(401,"stop",1,.58)]),
    }
    # A weighting at the source rate. Measure both playback channels,
    # leaving 10 dB for the single fader on the desk.
    w = 2*np.pi*np.array([20.598997,107.65265,737.86223,12194.217])
    a_weight = signal.bilinear([w[3]**2*10**.1,0,0,0,0],np.poly(-w[[0,0,1,2,3,3]]),fs=48000)
    for index,(name,(target,parts)) in enumerate(gestures.items()):
        for take in range(4):
            rng = np.random.default_rng(4170+10*index+take)
            y = np.zeros(RATE)
            end = 0
            for at,material,weight,speed in parts:
                speed *= rng.uniform(.91,1.1)
                ms = dict(tap=70, stop=61, switch=29, latch=58, key=46, air=64, slide=101, paper=134, pencil=113)
                n = round(RATE*.001*ms[material]/abs(speed))
                t = np.linspace(0, 1, n)
                noise = rng.standard_normal(n)
                if material == "key":
                    wave = mechanisms[(take+at)%3]
                    x = np.interp(t*.046*RATE+rng.uniform(0, .002)*RATE, np.arange(len(wave)), wave)
                    x = filtered(x, "bandpass", (380, 7650))
                elif material in ("tap","stop","switch","latch"):
                    # Excite a wood board or a switch housing with the stop and its tiny rebounds.
                    body = {"tap":(236,509,963), "stop":(154,325,605), "switch":(582,1310,2370), "latch":(420,857,1671)}
                    x = filtered(noise, "bandpass", (310, 5300))*np.exp(-27*t)
                    for f in body[material]:
                        x += .38*np.sin(2*np.pi*f*rng.uniform(.88,1.12)*abs(speed)*times(n))*np.exp(-rng.uniform(6,14)*t)
                    x[round(n*.16):] += .28*x[:-round(n*.16)].copy()
                else:
                    # A sheet snaps at uneven folds. A pencil judders across the grain.
                    band = {"paper":(300,7300), "pencil":(1100,6600), "air":(630,3700), "slide":(160,2400)}
                    x = filtered(noise,"bandpass",band[material])
                    if material!="air":
                        count = {"paper":19,"slide":10,"pencil":47}[material]
                        texture = np.interp(t,np.linspace(0,1,count),rng.random(count)**2)
                        x *= (.11+texture)*np.sin(np.pi*t)**.57
                        if material=="paper":
                            for pos in rng.uniform(.05,.83,7):
                                x += noise*.64*np.exp(-np.abs(t-pos)*190)
                            if speed<0: x = x[::-1]
                edge = np.minimum(1, times(n)/.0009)*np.minimum(1, times(n)[::-1]/.007)
                start = round(at*.001*RATE*rng.uniform(.93,1.07))
                y[start:start+n] += x*edge*weight*rng.uniform(.86,1.1)/np.max(np.abs(x*edge))
                end = max(end,start+n)
            rate = RATE//2
            y = signal.resample_poly(filtered(y[:end],"highpass",115),1,2)
            weighted = signal.lfilter(*a_weight,signal.resample_poly(y,48000,rate))
            energy = np.cumsum(np.r_[np.zeros(4800),weighted**2])
            rms = np.sqrt(2*np.max(energy[4800:]-energy[:-4800])/4800)
            y *= min(.88/np.max(np.abs(y)), 10**(target/20)/rms)
            y[0] = y[-1] = 0
            wavfile.write(out/f"{name}{take}.wav", rate, (32767*y).astype(np.int16))


def signals():
    """Edit the handset carrier and three recorded mechanism strokes into short signals."""
    carrier = radio(9900)
    keys = [wavfile.read(OUT/f"Bolt{i}.wav")[1]/32768. for i in range(3)]

    def cut(source, start, ms, speed, band):
        n = round(ms*RATE/1000)
        pos = start*RATE/1000+speed*np.arange(n)
        x = np.interp(pos, np.arange(len(source)), source, right=0)
        x = filtered(x, "bandpass", band)
        x *= np.minimum(1, times(n)/.001)*np.minimum(1, times(n)[::-1]/.006)
        return x/np.std(x)

    def key(i, ms, speed=1):
        return cut(keys[i], 0, ms, speed, (460, 8400))

    def air(start, ms, speed=1):
        return cut(carrier, start, ms, speed, (590, 4400))

    def pip(hz, ms, lift=0):
        # Ring out a short piece of the recorded switch. Resampling the
        # filtered stroke bends its pitch without speeding up the squelch.
        n = round(ms*RATE/1000)
        t = np.arange(n)
        x = np.zeros(n*2)
        x[:88] = keys[0][:88]
        ring = signal.lfilter(*signal.iirpeak(hz, hz*ms/700, fs=RATE), x)
        y = np.interp(t*(1+.5*lift*t/n), np.arange(len(x)), ring)
        y *= np.minimum(1, times(n)/.003)*np.minimum(1, times(n)[::-1]/.010)
        y /= np.std(y)
        return filtered(np.tanh(.86*y+.16)-.16, "bandpass", (340, 3600))

    def edit(name, *parts):
        end = max(round(at*RATE/1000)+len(x) for at, x, gain in parts)
        y = np.zeros(end)
        for at, x, gain in parts:
            first = round(at*RATE/1000)
            y[first:first+len(x)] += gain*x
        y = level(np.tanh(y*.48), rms=.125, peak=.62)
        y[:20] *= np.linspace(0, 1, 20)
        y[-80:] *= np.linspace(1, 0, 80)
        write("Radio"+name, y)

    edit("Received", (0, pip(1580, 77, .19), 1), (7, air(16, 122), .14))
    edit("Refused", (0, key(0, 57, .72), .22), (1, pip(514, 210), 1), (14, air(8, 197, .61), .065))
    # A short triple warning or a falling pair. Loss of a town drops
    # another register and ends with a separate key release.
    edit("UnderFire", (0, pip(1840, 55), .84), (84, pip(2050, 55), .91),
         (168, pip(2290, 70), 1), (0, air(14, 135), .056))
    edit("ManDown", (0, pip(1640, 102), 1), (146, pip(1090, 118), .9), (12, air(8, 115), .08))
    # Keep the upper resonance of the low pair audible over a running engine.
    edit("TownLost", (0, pip(795, 220, -.09), 1), (0, pip(1590, 220, -.09), .79),
         (280, pip(550, 282, -.12), 1), (280, pip(1100, 282, -.12), .79),
         (275, air(10, 256, .55), .11), (590, key(0, 62, .74), .52))
    edit("TownTaken", (0, pip(1280, 154), .81), (204, pip(1980, 218), 1), (200, air(40, 130), .06))
    edit("Built", (0, key(0, 26, .84), .68), (43, key(2, 27), .6), (93, key(1, 48, .9), 1))


def sample_rate(name):
    if name.startswith(("Armour", "Clank", "Collapse", "Masonry", "Beam", "SheetSlide", "SheetScatter", "Eject")):
        return RATE//3
    # Save the full rate for gear and the direct attack.
    if name.startswith("Engine") and DRIVES[name][1] < 10000:
        return RATE//2
    return RATE//2 if name.startswith(("RotorSlap", "RotorBlades", "RocketHitFar", "RocketFar", "CrushFar", "LauncherFar", "Pressure",
                                      "Shutter", "Sheet", "Bark")) else RATE


def write(name, x):
    rate = sample_rate(name)
    if rate != RATE:
        x = signal.resample_poly(x, rate, RATE, padtype="wrap" if name in LOOPS else "constant")
        if name not in LOOPS:
            x[-1] = 0
    if not np.isfinite(x).all() or not .1 < np.max(np.abs(x)) < 1:
        raise ValueError(f"Invalid level: {name}")
    wavfile.write(OUT/f"{name}.wav", rate, (np.clip(x, -1, 1)*32767).astype(np.int16))


# Loops. Everything below is built on a circle of `n` samples: noise is
# filtered around it, knocks that run past the end land at the start, and any
# steady tone or wobble makes a whole number of cycles in the loop.

def circular(x, kind, cutoff, order=2):
    """The Butterworth magnitude of `filtered`, applied around the loop."""
    f = np.fft.rfftfreq(len(x), 1/RATE)
    low = lambda fc: 1/np.sqrt(1+(f/fc)**(2*order))
    high = lambda fc: np.where(f > 0, 1/np.sqrt(1+(fc/np.maximum(f, 1e-9))**(2*order)), 0)
    gain = low(cutoff) if kind == "lowpass" else high(cutoff) if kind == "highpass" else high(cutoff[0])*low(cutoff[1])
    return np.fft.irfft(np.fft.rfft(x)*gain, len(x))


def ring(x, centre, width):
    """A narrow resonance around the loop: noise through it whistles or squeals."""
    f = np.fft.rfftfreq(len(x), 1/RATE)
    return np.fft.irfft(np.fft.rfft(x)/(1+((f-centre)/width)**2), len(x))


def drift(rng, n, rate):
    """`wander` for a loop: a smooth unit curve that turns about `rate` times a
    second and joins up end to start."""
    x = circular(rng.standard_normal(n), "lowpass", rate)
    return x/np.std(x)


def strike(loop, at, burst):
    """Add `burst` into the loop at sample `at`, wrapping past the end."""
    np.add.at(loop, (at+np.arange(len(burst))) % len(loop), burst)


def tone(n, freq, cycles=0, depth=0):
    """A steady partial, wobbling `depth` (fraction) `cycles` times per loop.
    `freq` times the loop's length must be whole for the loop to close."""
    t = times(n)
    wobble = depth*freq*n/RATE/(2*np.pi*cycles)*np.sin(2*np.pi*cycles*t*RATE/n) if cycles else 0
    return np.sin(2*np.pi*freq*t+2*np.pi*wobble)


def knock(rng, size, low, high, tau):
    """A short knock: noise through a band, dying in `tau` seconds. Causal, so it
    starts sharp and rings out, never before."""
    burst = filtered(rng.standard_normal(size), "bandpass", (low, high))
    return burst*np.exp(-np.arange(size)/(tau*RATE))


def level(x, rms=10**(-16/20), peak=10**(-2/20)):
    """Set the loop to `rms`; round off any peak that would pass `peak` there."""
    x = x-np.mean(x)
    for _ in range(6):
        x = x*rms/np.sqrt(np.mean(x**2))
        if np.max(np.abs(x)) <= peak:
            return x
        x = peak*np.tanh(x/peak)
    return x*min(1, peak/np.max(np.abs(x)))


def turret(seed, seconds=1.5):
    """A turret traversing: the electric drive's whine, the hum of its motor and
    the gears grinding at the mesh."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    t = times(n)
    whine = tone(n, 840, 3, .006)+.4*tone(n, 1680, 3, .006)+.2*tone(n, 2520, 3, .006)
    hum = tone(n, 100)+.5*tone(n, 200)
    gears = circular(rng.standard_normal(n), "bandpass", (1200, 5000))*(.5+.5*np.cos(2*np.pi*120*t))**2
    x = whine/np.std(whine)+.35*hum/np.std(hum)+.55*gears/np.std(gears)
    return level(circular(x, "lowpass", 6000))


def hydraulic(seed, seconds=3.0):
    """An excavator's hydraulics: the pump's whine, oil hissing through the
    valves, and the arm's joints creaking now and then under load."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    pump = tone(n, 400, 1, .005)+.5*tone(n, 800, 1, .005)+.25*tone(n, 1200, 1, .005)
    hiss = circular(rng.standard_normal(n), "bandpass", (1500, 7000))*(.7+.3*np.clip(drift(rng, n, 3), -1, 1))
    creaks = np.zeros(n)
    for start in rng.uniform(0, seconds, 3):
        span = rng.uniform(.15, .3)
        rate = rng.uniform(40, 70)
        moment = 0.0
        while moment < span:
            size = int(.012*RATE)
            strike(creaks, int((start+moment)*RATE), (1-moment/span)*knock(rng, size, 300, 1500, .003))
            moment += 1/(rate*(1-.5*moment/span))
    x = pump/np.std(pump)+.6*hiss/np.std(hiss)+.7*creaks/np.std(creaks)
    return level(x)


def fire(seed, seconds=4.0):
    """A burning wreck: the low roar of the flames breathing, their hiss, and
    the pops and snaps of things catching."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    roar = circular(rng.standard_normal(n), "lowpass", 250, 4)*np.clip(1+.5*drift(rng, n, 1.2), .2, 2)
    hiss = circular(rng.standard_normal(n), "bandpass", (600, 3500))*np.clip(.5+.5*drift(rng, n, 2), 0, 1.5)
    pops = np.zeros(n)
    for _ in range(int(12*seconds)):
        size = int(rng.uniform(.001, .006)*RATE)
        strike(pops, int(rng.uniform(0, n)), rng.lognormal(0, .7)*knock(rng, size, 1000, 7000, size/RATE/4))
    x = roar/np.std(roar)+.35*hiss/np.std(hiss)+.8*pops/np.std(pops)
    return level(x)


@lru_cache(maxsize=1)
def street():
    """Mono, 44.1 kHz licensed location edits. See Sound credits.txt."""
    rate, pcm = wavfile.read(Path(__file__).with_name("Street.wav"))
    assert rate == RATE
    start, clips = 0, {}
    with Path(__file__).with_name("Street.tsv").open() as table:
        for row in csv.DictReader(table, delimiter="\t"):
            key = row["cue"]
            end = start+int(row["frames"])
            assert end > start and key not in clips, key
            clips[key] = pcm[start:end]/32768.
            start = end
    assert len(pcm) == start
    return clips


def drive(name, low, high):
    x = filtered(street()[name], "bandpass", (low, high), 3)
    n = RATE//2
    phase = np.linspace(0, np.pi/2, n)
    loop = x[n:].copy()
    loop[-n:] = x[-n:]*np.cos(phase)+x[:n]*np.sin(phase)
    return level(loop)


def held(x, low, high):
    """The same sound with its colour held still. A camera that moves lets echoes sweep
    through a recording. Every sixth of an octave is brought to its own usual level."""
    size, hop = 4096, 512
    f, _, z = signal.stft(x, RATE, nperseg=size, noverlap=size-hop)
    centres = np.geomspace(low, high, round(6*np.log2(high/low)))
    power = np.abs(z)**2
    bands = np.array([power[(f >= c/1.07) & (f <= c*1.07)].mean(0) for c in centres])
    smooth = np.hanning(round(.7*RATE/hop))
    bands = np.array([np.convolve(np.pad(b, len(smooth)//2, "reflect"), smooth, "valid")[:z.shape[1]] for b in bands])
    gain = np.clip(np.sqrt(np.median(bands, 1, keepdims=True)/bands), .25, 4)
    grid = np.log(np.maximum(f, 1))
    z = z*np.array([np.interp(grid, np.log(centres), g) for g in gain.T]).T
    return signal.istft(z, RATE, nperseg=size, noverlap=size-hop)[1][:len(x)]


def rotor(name, beats, seen, hz, seed):
    """A filmed rotor that goes on turning. Nobody films one standing still for ten
    seconds, so runs of its blade passages follow one another in an order that never comes
    round, each joined in the quiet between two slaps, then brought from the beat `seen` to
    `hz`. A camera leaves out what lies under 100 Hz, where a blade thumps. Each slap gives
    its own pulse back."""
    rng = np.random.default_rng(seed)
    x = held(filtered(street()[name], "bandpass", (90, 6000), 4), 100, 5000)
    beat = RATE/seen
    slaps = filtered(np.abs(signal.hilbert(filtered(x, "bandpass", (150, 1500)))), "lowpass", 45)
    phase = np.angle(np.sum(slaps*np.exp(-2j*np.pi*np.arange(len(x))/beat)))
    first = (-phase/(2*np.pi) % 1)*beat
    seenbeats = np.arange(first, len(x)-beat/2, beat)
    marks = np.array([m+np.argmax(slaps[max(0, int(m-.2*beat)):int(m+.2*beat)])-min(m, .2*beat) for m in seenbeats])
    n = round(beats*beat)
    loop = np.zeros(n)
    last = np.full(len(marks), -10**6)
    done = 0
    while done < beats:
        run = min(int(rng.integers(6, 12)), beats-done)
        run = beats-done if beats-done-run < 5 else run
        starts = np.arange(1, len(marks)-run-1)
        rest = np.array([(done-last[k:k+run]).min() for k in starts])
        start = rng.choice(starts[rest >= np.quantile(rest, .75)])
        last[start:start+run] = np.arange(done, done+run)
        shift = np.mean(marks[start:start+run]-beat*np.arange(run))
        fade = int(.3*beat)
        length = round(run*beat)+fade
        begin = round(shift-beat/2-fade/2)
        part = x[begin:begin+length].copy() if begin >= 0 else np.pad(x[:begin+length], (-begin, 0))
        slope = np.sin(np.linspace(0, np.pi/2, fade))
        part[:fade] *= slope
        part[-fade:] *= slope[::-1]
        strike(loop, round(done*beat-beat/2-fade/2) % n, part)
        done += run
    slap = circular(np.abs(signal.hilbert(circular(loop, "bandpass", (180, 1200)))), "lowpass", 160)
    pulse = circular(np.gradient(np.maximum(slap-np.percentile(slap, 35), 0)), "bandpass", (38, 150))
    loop += pulse*np.std(circular(loop, "bandpass", (200, 1000), 4))/np.std(pulse)
    return level(signal.resample(loop, round(beats/hz*RATE)))


def steady(name, low, high, begin, end, seed, seconds=14):
    """An engine that holds one speed for longer than anyone filmed it. Takes the spectrum
    of the stretch where its whine stands still. Tones go on as tones and the rest as noise
    of the same colour, so nothing slides at the seam and nothing comes round to be noticed."""
    rng = np.random.default_rng(seed)
    x = filtered(street()[name], "bandpass", (low, high), 3)[int(begin*RATE):int(end*RATE)]
    f, power = signal.welch(x, RATE, "hann", 8192, 7168)
    floor = 10**(signal.medfilt(np.log10(power), 61))
    n = int(seconds*RATE)
    tones = np.zeros(n)
    for peak in signal.find_peaks(power/floor, 8, distance=8)[0]:
        if f[peak] < 800:
            continue
        line = slice(peak-4, peak+5)
        loud = np.sqrt(2*np.sum(power[line]-floor[line])*f[1])
        tones += loud*(1+.15*drift(rng, n, .8))*tone(n, round(f[peak]*seconds)/seconds, 9, .0015)
        power[line] = floor[line]
    noise = np.sqrt(np.interp(np.fft.rfftfreq(n, 1/RATE), f, power))*np.exp(2j*np.pi*rng.random(n//2+1))
    noise = np.fft.irfft(noise, n)*n*np.sqrt(RATE/n/2)
    return level(noise*(1+.1*drift(rng, n, .8))+tones)


DRIVES = {
    "EngineTrack": (42, 670), "EngineTrackPull": (56, 1700),
    "EngineTurbine": (70, 2650), "EngineTurbinePull": (95, 6150),
    # The blades have their own loops, so a helicopter's engine starts above their thump.
    "EngineHawk": (200, 9500), "EngineHip": (200, 9500), "EngineGazelle": (200, 9500), "EngineHuey": (200, 9500),
    "EnginePetrol": (75, 2400),
    "EngineBlower": (65, 1430), "EngineBlowerPull": (95, 3300),
    "EngineTruck": (40, 750), "EngineTruckPull": (42, 1830),
    "EngineWheels": (65, 1490), "EngineWheelsPull": (58, 2700),
    "Tracks": (620, 9300), "Tyres": (335, 6100),
    "RollingRoad": (580, 7300), "RollingStone": (360, 9600),
    "Rotor": (145, 9600)
}

LOOPS = {
    **{name: lambda k=name: drive(k, *DRIVES[k]) for name in DRIVES},
    "EngineTurbinePull": lambda: steady("EngineTurbinePull", *DRIVES["EngineTurbinePull"], 1.2, 3, 6900),
    "EngineHawk": lambda: steady("EngineHawk", *DRIVES["EngineHawk"], .1, 4.2, 6910),
    "EngineHip": lambda: steady("EngineHip", *DRIVES["EngineHip"], .1, 6.4, 6920),
    "EngineGazelle": lambda: steady("EngineGazelle", *DRIVES["EngineGazelle"], .1, 4.5, 6930),
    "EngineHuey": lambda: steady("EngineHuey", *DRIVES["EngineHuey"], .1, 4.6, 6940),
    "Turret": lambda: turret(6600),
    "Hydraulic": lambda: hydraulic(6700),
    "Fire": lambda: fire(6800),
    # FieldAudio plays both by the real beat, from 10.8 and 19 blade passages a second.
    "RotorSlap": lambda: rotor("RotorSlap", 120, 10.643, 10.8, 7000),
    "RotorBlades": lambda: rotor("RotorBlades", 292, 19.12, 19, 7100),
}


def body(x, duration, source, rate, weight, delay, band):
    """Return an independent recorded pressure wave behind the direct sound."""
    n = max(len(x), round(duration*RATE))
    t = times(n)-delay
    take = street()[source]
    y = np.interp(t*RATE*rate, np.arange(len(take)), take, left=0, right=0)
    y = filtered(y, "bandpass", band)
    end = min(duration-delay, len(take)/(rate*RATE))
    y *= np.clip(t/.015, 0, 1)*np.clip((end-t)/min(.37, end*.25), 0, 1)
    return finish(np.pad(x, (0, n-len(x)))+y*weight/np.max(abs(y)))


def report_roll(x, family, i, far=False):
    # The recorded source carries changes of pressure and terrain well past
    # the first reflection. Use only the bottom of the autocannon return.
    auto = family == "Autocannon"
    # The Bradley source ends before the next round in its burst.
    source = "Bushmaster" if auto else "Valley" if far else "AP"
    speed = (.94+.033*(i%5))*(.82 if far else 1)
    duration = 1.52 if auto else 3.14
    y = body(x, duration, source, speed, .39 if auto else .55, .025,
             (43, 143) if auto else (28, 255))
    return body(y, duration, "AP" if auto or far else "Valley", .78+.04*(i%7),
                .081 if auto else .195, .16+.037*(i%6), (35, 740 if far else 1450))


MATERIALS = ("Thud", "Chip", "Plate", "Brick", "Timber", "Pane", "Loose")


def contact(name, i):
    x = street()[name+str(i)]
    # Keep the actual strike and trim the pre-roll ahead of each impact.
    t = np.flatnonzero(abs(x)>.21*np.max(abs(x)))[0]
    x = filtered(x[max(0, t-9):], "highpass", 67)
    x[:8] *= np.linspace(0, 1, 8)
    return finish(x*fade(len(x), .112 if name in ("Plate", "Pane") else .052), .84)


def smoke_tubes():
    # The propelling charge alone, without the motor that follows on the range tape.
    for i in range(6):
        pop = filtered(street()[f"Tube{i}"][:RATE//6], "bandpass", (92, 1250))
        first = np.flatnonzero(abs(pop)>.2*np.max(abs(pop)))[0]
        pop = pop[max(0, first-32):][:RATE//8]
        write(f"Eject{i}", finish(pop*np.minimum(1, times(len(pop))/.001)*fade(len(pop), .02)))


def rockets():
    for i in range(12):
        for far, key in enumerate(("Rocket", "RocketFar")):
            x = street()[key+str(i)]
            y = filtered(x, "bandpass", (35, 2100 if far else 9500))
            y *= np.clip(times(len(y))/.001, 0, 1)
            y = body(finish(y), 2.05, "Motor", .92+i*.019, .47, .026, (44, 1600 if far else 5200))
            write(key+str(i), body(y, 2.51, "Valley", .7+i*.03, .14, .158+.012*i, (30, 700)))
            # Direct fire has a short launch charge and a second motor catching.
            # Pair different tube recordings at opposite ends of the blend.
            tube = street()["Tube"+str((i+3*far)%6)]
            opening = filtered(x, "highpass", 220)*fade(len(x), .035)
            charge = np.pad(opening, (0, len(tube)-len(opening)))+.86*tube
            charge = filtered(charge, "bandpass", (65, 1460 if far else 11500))
            charge *= np.clip(times(len(charge))/.001, 0, 1)*fade(len(charge), .56+.08*(i%4))
            shot = body(finish(charge), 1.92, "Valley", .89+.012*i, .18, .085+.017*i, (55, 780))
            write(("LauncherFar" if far else "Launcher")+str(i), shot)
        # Build the blast from a distinct witnessed explosive impact and
        # return. The warning still ends exactly at the simulation contact.
        for far, key in enumerate(("RocketHit", "RocketHitFar")):
            family = "MortarBlast" if i < 6 else "Burst"
            _, raw = wavfile.read(OUT/f"{family}{'Far' if far else ''}{i%6}.wav")
            wave = body(raw/32768., 3.1, "GroundFall" if far else "Clods",
                        .75+.035*i, .29, .061, (32, 475))
            write(key+str(i), finish(filtered(wave, "lowpass", 710, 4)) if far else wave)
            if i < 6:
                # Hull contact supplies its own metal onset before this blast.
                hit = body(raw/32768., 2.3, "Brash", .63+.03*i, .34, .042, (70, 1870))
                write(("CrushFar" if far else "Crush")+str(i),
                      finish(filtered(hit, "lowpass", 920 if far else 3800)))


def plate_ring(i, rapid):
    """Free vibration after the recorded strike. Thin local modes die before the whole plate."""
    rng = np.random.default_rng(24711+i)
    t = times(round(RATE*(.46 if rapid else 1.52)))
    wave = np.zeros_like(t)
    for hz, level, decay in ((374, 1, .61), (537, .79, .55), (813, .70, .45),
                             (1095, .64, .39), (1513, .56, .32), (1859, .48, .27), (2393, .38, .23)):
        frequency = hz*rng.uniform(.958, 1.042)
        phase = rng.uniform(0, 2*np.pi)
        fall = decay*rng.uniform(.96, 1.04)*(.22 if rapid else 1)
        wave += level*rng.uniform(.87, 1.13)*np.sin(2*np.pi*frequency*t+phase)*10**(-t/fall)
    return finish(wave*(1-np.exp(-t/.002))*np.clip((t[-1]-t)/.3, 0, 1))


def falling_houses():
    """A sliding front and separate loose pieces. The view times the heavy landings."""
    def add(x, source, at, speed, strength):
        start = round(at*RATE)
        n = min(len(x)-start, int(len(source)/speed))
        if n>0:
            x[start:start+n] += strength*np.interp(np.arange(n)*speed, np.arange(len(source)), source)

    def contour(x, marks, levels):
        window = signal.windows.hann(round(.16*RATE))
        power = signal.fftconvolve(x*x, window/window.sum(), mode="same")
        t = times(len(x))
        gain = 10**(np.interp(t, marks, levels)/20)
        return finish(x*gain*np.clip(t/.025, 0, 1)/np.sqrt(np.maximum(power, .003*power.max())))

    def bending(wave, material, i):
        rng = np.random.default_rng(5914+i)
        if material=="Beam":
            for k, (start, length) in enumerate(((.025, .31), (.43, .22), (.74, .42))):
                at = start
                while at<start+length:
                    t = times(round(.074*RATE))
                    hz = rng.uniform(200, 410)
                    knock = np.sin(2*np.pi*hz*t)+.51*np.sin(2*np.pi*rng.uniform(630, 960)*t)
                    knock *= (1-np.exp(-t/.0007))*np.exp(-t/rng.uniform(.007, .015))
                    add(wave, knock, at, 1, rng.uniform(4, 8))
                    add(wave, contact("Timber", rng.integers(8)), at, rng.uniform(.74, 1.3), 3)
                    u = (at-start)/length
                    at += rng.uniform(.013, .021)+.039*(2*u-1)**2
                add(wave, contact("Timber", i+k), start+length, .79, 17)
        else:
            for k, hz in enumerate((425, 775, 312, 512)):
                at = .285*k+rng.uniform(0, .06)
                t = times(round(RATE*rng.uniform(.26, .53)))
                bend = hz*(1+.034*wander(rng, len(t), 21))
                strain = np.sin(2*np.pi*np.cumsum(bend)/RATE)
                strain *= np.clip(.65+.55*wander(rng, len(t), 53), 0, 1.4)
                strain *= np.clip(np.minimum(t, t[-1]-t)/.024, 0, 1)
                add(wave, strain, at, rng.uniform(.94, 1.06), 3)
                add(wave, contact("Plate", i+k), at+len(t)/RATE, rng.uniform(.58, 1.16), 12)

    for i, source in enumerate(("GroundFall", "Slip", "Clods")):
        # The field recording contains a second distant fall. Give the first
        # one the descending pressure of the pile as it comes to rest.
        fall = filtered(street()[source], "lowpass", 490)
        # Stretch only the settling earth, keeping the slab and first aftershocks intact.
        t = times(round(5.35*RATE))
        samples = np.interp(t, [0, 2.5, t[-1]], [0, 2.5*RATE, len(fall)-1])
        fall = np.interp(samples, np.arange(len(fall)), fall)
        write(f"Collapse{i}", contour(fall, [0, .1, .5, 1.5, 2.34, 5.15, 5.35], [0, 0, -5, -12.5, -16.25, -43.5, -51]))

        for j, (material, hit) in enumerate((("Masonry", "Brick"), ("Beam", "Timber"), ("Sheet", "Plate"))):
            rng = np.random.default_rng(31103+i*3+j)
            t = times(round(RATE*1.64))
            rub = filtered(street()[source][:len(t)], "bandpass", (80, 1350))
            wave = rub/np.std(rub)
            if material=="Masonry":
                for k in range(52):
                    add(wave, contact("Loose", k%8), rng.uniform(.02, 1.28), rng.uniform(.56, 1.34), 4)
            else:
                bending(wave, material, i)
            for k, at in enumerate((.12, .43, .64, .91)):
                add(wave, contact(hit, (i+k)%8), at+rng.uniform(-.04, .04), rng.uniform(.48, .83), 9+k)
            write(f"{material}Slide{i}", contour(wave, [0, 1.13, 1.25, 1.64], [-14.8, 0, 0, -36]))

            debris = np.zeros(round(RATE*3.86))
            count = 23+i
            for k in range(count):
                u = k/(count-1)
                at = .04+3.46*(.34*u+.66*u*u)+rng.uniform(-.013, .013)
                kind = "Loose" if material=="Masonry" and k%3 else hit
                add(debris, contact(kind, k%8), at, rng.uniform(.76, 1.26), (1-.76*u)*rng.uniform(.69, 1))
            if material=="Sheet":
                sheet = street()["Sheet"+str(i)]
                add(debris, finish(sheet*fade(len(sheet), .47)), 0, .78, .46)
            write(f"{material}Scatter{i}", finish(debris))


def street_effects():
    smoke_tubes()
    for name in ("Shutter", "Sheet", "Bark"):
        for i in range(3):
            key = name+str(i)
            x = filtered(street()[key], "bandpass", (110, 3100 if name=="Bark" else 7800))
            if name=="Bark":
                # The pair by the fence gets a single, more distant answer.
                other = street()[f"Bark{(i+1)%3}"][int(.49*RATE):int(.75*RATE)]
                answer = filtered(signal.resample_poly(other, 8, 7), "lowpass", 1380)
                answer *= signal.windows.tukey(len(answer), .32)
                x = np.r_[finish(x), np.zeros(i*RATE//10), finish(answer, .38)]
            write(key, finish(x*np.clip(times(len(x))/.025, 0, 1)))
    rockets()
    for i in range(8):
        write(f"Armour{i}", plate_ring(i, False))
        write(f"Clank{i}", plate_ring(i, True))
    for i in range(12):
        # Reuse the tank's recorded low pulse under the observed blast.
        _, raw = wavfile.read(OUT/f"Cannon{i}.wav")
        pulse = filtered(raw[:RATE//2]/32768., "bandpass", (34, 258))
        write(f"Pressure{i}", finish(pulse*fade(len(pulse), .134)))
    for name in MATERIALS:
        for i in range(12 if name=="Plate" else 8):
            write(name+str(i), contact(name, i))
    for i in range(8):
        # A short metal strike followed by the recorded downrange pass.
        snap = wavfile.read(OUT/f"Snap{i}.wav")[1]/32768.
        at = round((.01+i*.003)*RATE)
        y = np.pad(contact("Plate", i), (0, len(snap)))
        y[at:at+len(snap)] += snap*.52
        write(f"Ricochet{i}", finish(y))
    falling_houses()
    for i in range(3):
        for name, key in (("Crash", "Brash"), ("Shatter", "Shards"), ("Brake", "DriveBrake")):
            take = street()[key]
            part = take[i*len(take)//3:(i+1)*len(take)//3]
            x = filtered(part, "bandpass", (94, 3200 if name=="Brake" else 8900))
            write(name+str(i), finish(x*np.clip(times(len(x))/.003, 0, 1)))


def building_reports(names=MUZZLES):
    """Bake the muzzle and its surroundings together, one mixer voice per launch."""
    for name in names:
        # Keep the take number through changes of scenery or microphone.
        for path in sorted(OUT.glob(name+"[0-9]*.wav")):
            i = int(path.stem[len(name):])
            _, pcm = wavfile.read(path)
            shot = pcm/32767.
            attack = shot[:RATE//25]*fade(RATE//25, .013)
            rng = np.random.default_rng(514+i+sum(map(ord, name)))
            for space, index, onset, length in (("Street", i%2, .069, 1.95),
                                                 ("Court", 2, .036, 1.24),
                                                 ("Room", 3, .012, .87)):
                t = times(round(RATE*length))
                ir = responses()[index]
                # Remove the measurement's direct impulse. Preserve the alley's
                # individual reflections as the pressure wave travels up the block.
                u = t/rng.uniform(1.32, 1.7)
                wet = np.interp(u*RATE, np.arange(len(ir)), ir, right=0)
                wet *= np.clip((u-onset)/.004, 0, 1)
                wet = signal.fftconvolve(wet, attack)[:len(t)]
                wet = filtered(wet, "bandpass", (125, 8200))
                # Recover the later returns without lifting the recording floor.
                wet *= np.exp(np.minimum(t*(1.17 if space=="Street" else 3.2), 2.3))
                wet *= np.clip((length-t)/(.36*length), 0, 1)
                dry = np.pad(shot, (0, max(0, len(t)-len(shot))))[:len(t)]
                if space == "Room":
                    wet *= rng.uniform(.47, .64)/np.max(abs(wet))
                    dry *= np.exp(-np.maximum(0, t-.042)*16)
                    result = finish(dry+wet)
                else:
                    # Isolate the strongest facade. Leave the direct sound
                    # intact and let the rest of the block answer quietly.
                    start, end = round(.08*RATE), round(.205*RATE)
                    slap = start+np.argmax(abs(wet[start:end]))
                    wet *= .055+.945*np.exp(-((t-t[slap])/.009)**2)
                    wet *= np.clip((t-.060)/.014, 0, 1)
                    wet *= rng.uniform(.105, .168)/np.max(abs(wet))
                    dry *= np.exp(-np.maximum(0, t-.060)*24)
                    result = dry+wet
                    result[-round(.04*RATE):] *= np.linspace(1, 0, round(.04*RATE))
                if name in ("Cannon", "Autocannon", "Launcher") and space != "Room":
                    # Keep the low roll behind the street slap, not the room.
                    after = np.clip((times(len(shot))-.08)/.095, 0, 1)
                    roll = filtered(shot, "lowpass", 435)*after
                    result = np.pad(result, (0, max(0, len(shot)-len(result))))
                    result[:len(roll)] += .81*roll
                write(f"{name}{space}{i}", result)


def heavy_reports():
    # Balance the first pressure wave against the body a small speaker can play.
    # Use the dry take for every street variant so their first 60 ms still agree.
    for family in ("Cannon", "CannonRoom", "MortarBlast", "Burst", "RocketHit"):
        for far in ("", "Far"):
            for path in OUT.glob(f"{family}{far}[0-9]*.wav"):
                rate, raw = wavfile.read(path)
                direct = raw[:round(.35*rate)]/32768.
                mid = signal.sosfilt(signal.butter(3, (150, 500), "bandpass", fs=rate, output="sos"), direct)
                bass = signal.butter(2, (65, 95), "bandpass", fs=rate, output="sos")
                pulse = signal.sosfilt(bass, direct)
                gain = 1.25*np.std(mid)/np.std(pulse)
                level = .24/np.std(direct+gain*pulse)
                spaces = ("", "Street", "Court") if family=="Cannon" and not far else ("",)
                for space in spaces:
                    take = path.with_name(path.name.replace(family, family+space))
                    _, raw = wavfile.read(take)
                    x = raw/32768.
                    y = level*(x+gain*signal.sosfilt(bass, x))
                    # Only round overshoots. Preserve the attack and the quiet returns.
                    over = np.maximum(0, np.abs(y)-.67)
                    y -= np.sign(y)*over**2/(.31+over)
                    y[-round(.005*rate):] *= np.linspace(1, 0, round(.005*rate))
                    wavfile.write(take, rate, (32767*y).astype(np.int16))


def report_body(x, rate, bank):
    """Keep the take's spectrum and the outdoor return. The game supplies the wave."""
    from scipy.ndimage import uniform_filter1d, maximum_filter1d
    n = min(len(x), rate//2)
    t = np.arange(n)/rate

    def rms(y):
        return np.sqrt(np.mean(y[:rate//20]**2))

    # Only split off the pressure band. The residual carries the original
    # harmonics, grit and air all the way to the recording's Nyquist limit.
    def settle(y):
        energy = uniform_filter1d(y*y, rate//25)
        return y/np.sqrt(energy+np.max(energy)*.0001)

    # Acoustical sizes of the recording families, not damage or charge data.
    # Inverse bore puts the fundamental at 70 Hz on the field gun. The octave
    # above it retains the size cue on small speakers.
    bore = {"Autocannon": 30, "Cannon": 120, "Howitzer": 155, "Launcher": 85,
            "MortarLaunch": 60, "MortarLight": 82, "Burst": 120, "BurstEarth": 30,
            "BurstArmour": 85, "MortarBlast": 155, "Rocket": 122, "RocketHit": 122}
    centre = 70*155/bore[bank]

    def band(y, lo, hi):
        return signal.sosfiltfilt(signal.butter(2, (lo, hi), fs=rate, btype="bandpass", output="sos"), y)

    # Let the material filter the recording all the way through the tail.
    # Soil absorbs the edge. Plate preserves the bright fracture. A launcher's
    # exhaust outlasts its pressure front.
    if bank == "BurstEarth":
        x = band(x, 125, 1170)
    elif bank == "BurstArmour":
        x = band(x, 80, 12000)+2.4*band(x, 2500, 7600)
    elif bank in ("Launcher", "Rocket"):
        x += 2*band(x, 2000, 8200)*np.clip((np.arange(len(x))/rate-.04)/.18, 0, 1)
    low = settle(band(x[:n], .82*centre, 1.23*centre))
    upper = settle(band(x[:n], 1.8*centre, 3.4*centre))
    colour = settle(x[:n]-signal.sosfiltfilt(signal.butter(2, 560, fs=rate, output="sos"), x[:n]))
    # Weight the pressure band and its overtones separately from the grit.
    if bank == "Cannon":
        upper *= 2.04
        colour = .60*colour+.75*settle(band(x[:n], 2400, 6300))
    elif bank == "Howitzer":
        colour = .82*settle(band(x[:n], 900, 1890))+.40*colour
        upper *= .64
    elif bank == "Burst":
        colour = .55*colour+.76*settle(band(x[:n], 840, 1630))
    elif bank == "MortarBlast":
        upper *= .54
        colour = .72*colour+.54*settle(band(x[:n], 2150, 4700))
    if centre>120:
        # Pressure below the bore resonance, quieter on the smaller rounds. Laws.Loudness
        # puts a mortar bomb's burst 3 dB under the field gun's down here, not 11.
        low += (.9 if bank=="MortarLight" else .28)*settle(band(x[:n], 50, 92))
    body = (low+.56*upper+colour)*np.clip((t-.003)/.004, 0, 1)
    for _ in range(5):
        height = maximum_filter1d(abs(body), rate//750)
        body /= uniform_filter1d(np.maximum(1, height/(1.36*rms(body))), rate//1300)
    # Tame isolated recorded peaks before they can mask the leading wave.
    for _ in range(3):
        peak = maximum_filter1d(abs(body), rate//2400)
        body /= uniform_filter1d(np.maximum(1, peak/(1.35*rms(body))), rate//3000)
    body *= np.exp(-6.91*np.maximum(0, t-.008))
    # Keep the recorded spectrum. Carry the same RMS reference through the
    # handoff so a late reflection in a take cannot become a second attack.
    head = .27
    if bank in ("MortarBlast", "MortarLight", "MortarLaunch"):
        head = .07
    if bank.startswith("Burst"):
        head = .118
    # After the initial crack, only the lighter fragments and exhaust
    # carry much treble. Keep a field gun's long push below the tank's bark.
    top = {"Howitzer": 1500, "MortarBlast": 325, "Cannon": 5350,
           "Burst": 765, "MortarLight": 3100, "Autocannon": 6000}.get(bank)
    if top:
        def roll_off(y):
            soft = band(y, centre*.62, top)
            return y+(soft-y)*np.clip((np.arange(len(y))/rate-.06)/.16, 0, .98)
        body = roll_off(body)
        x = roll_off(x)
        if bank in ("Autocannon", "Burst"):
            x += (band(x, 2.25*centre, top)-x)*np.clip((np.arange(len(x))/rate-.19)/.12, 0, .98)
    elif bank in ("Launcher", "Rocket", "BurstArmour", "BurstEarth"):
        bottom = 1950 if bank=="BurstArmour" else 350 if bank=="BurstEarth" else 750
        x += (band(x, bottom, min(9800, rate*.45))-x)*np.clip((np.arange(len(x))/rate-.16)/.15, 0, .98)
    power = uniform_filter1d(body*body, rate//20)
    roll = rms(body)*np.exp(-6.91*(t-.025))/np.sqrt(np.maximum(power, 1e-10))
    body *= 1+(np.clip(roll, .5, 2)-1)*np.clip((t-.038)/.042, 0, 1)
    if bank == "Howitzer":
        # Wind buffeting the range microphone would otherwise set the level
        # of the whole return, leaving a gap when the gust subsides.
        roll = signal.sosfilt(signal.butter(3, 65, "highpass", fs=rate, output="sos"), x)
        x += (roll-x)*np.clip((np.arange(len(x))/rate-.20)/.08, 0, 1)
    # First quarter-second carries the measured pressure envelope. Beyond
    # that, store the return at 1/t so ordinary playback also decays.
    time = np.arange(len(x))/rate
    x[:n] += (body*(head/rms(body))-x[:n])*np.clip((.32-t)/.07, 0, 1)
    for _ in range(2):
        energy = uniform_filter1d(x*x, rate//30)
        level = np.sqrt(np.maximum(energy, 1e-10))
        target = head/np.maximum(1, 20*time)
        x *= 1 + (np.minimum(target/level, 8)-1)*np.clip((time-.25)/.025, 0, 1)
    x *= np.clip((time[-1]-time)/.16, 0, 1)
    return x


def match_attacks():
    """Keep the report's colour and decay. Match its leading edge and pressure separately."""
    def peak(x, length):
        energy = np.cumsum(np.pad(x*x, [(0, 0)]*(x.ndim-1)+[(1, 0)]), axis=-1)
        return np.sqrt(np.max(energy[..., length:]-energy[..., :-length], axis=-1)/length)

    # Match in the mixer's half-second reference level. This is done on
    # the original WAVs, before they are imported and compressed by Unity.
    reports = ("Autocannon", "Cannon", "Howitzer", "Rocket", "Launcher", "MortarLaunch",
               "MortarBlast", "Burst", "RocketHit")
    variants = {"Burst": ("BurstEarth", "BurstArmour"), "MortarBlast": ("MortarLight",)}
    for bank in (*reports, "Pressure", "Collapse", "Thud", "Chip"):
        for space in ("", "Street", "Court", "Room", "Far"):
            files = sorted(OUT.glob(bank+space+"[0-9]*.wav"))
            if not files:
                continue
            takes = []
            for path in files:
                rate, pcm = wavfile.read(path)
                assert rate == sample_rate(path.stem) and pcm.ndim == 1
                y = pcm/32768.
                y *= min(3.6, .15/peak(y, min(len(y), rate//2)))
                takes.append(y)

            # Choose bands from other recordings of this same action if a
            # correction would cost more than six decibels. Keep the original tail.
            n = min(rate//4, min(map(len, takes)))
            t = np.arange(n)/rate
            onset = np.stack([x[:n] for x in takes])
            cuts = [np.zeros_like(onset)]
            for hz in (145, 380, 930, 2300):
                sos = signal.butter(3, hz, fs=rate, output="sos")
                cuts.append(signal.sosfiltfilt(sos, onset, padtype="even"))
            bands = np.diff(np.stack(cuts+[onset]), axis=0)
            level = peak(bands, min(n, rate//20))
            target = np.median(level, axis=1)
            db = 20*np.log10(target[:, None]/np.maximum(level, 1e-9))
            for j, band in enumerate(bands):
                good = np.flatnonzero(abs(db[j]) <= 6)
                if len(good) == 0:
                    raise ValueError(f"No usable recording for {bank}{space}, band {j}")
                for i in np.flatnonzero(abs(db[j]) > 6):
                    donor = good[(i+j)%len(good)]
                    band[i] = band[donor]
                    db[j, i] = db[j, donor]
            # The mixer supplies the common pressure front. Keep the phase
            # of each gun recording instead of printing one shot onto every take.
            mixed = bands*10**(db[:, :, None]/20)
            if bank not in reports:
                centre = np.argmin(np.sum(abs(db), axis=0))
                anchor = mixed[:, centre:centre+1]
                mixed = anchor+np.array([.07, .12, .20, .38, .75])[:, None,None]*(mixed-anchor)
            levels = peak(mixed, min(n, rate//20))
            fixed = np.sum(mixed*(target[:, None]/levels)[:, :, None], axis=0)
            end = min(.226, t[-1])
            fade = np.clip((end-t)/(.48*end), 0, 1)
            for i, (x, path) in enumerate(zip(takes, files)):
                # The launcher has a separate backblast. Keep its bass out of
                # the return so the two pressure waves cannot cancel each other.
                tail = x.copy()
                tail[:n] *= 1-fade
                if bank == "Launcher":
                    cut = signal.butter(3, 175, "highpass", fs=rate, output="sos")
                    tail = signal.sosfilt(cut, tail)
                    if peak(tail, min(len(x), rate//2)) < .052:
                        other = takes[(i+1)%len(files)]
                        tail = np.interp(np.arange(len(x)), np.arange(len(other)), other, right=0)
                        tail[:n] *= 1-fade
                        tail = signal.sosfilt(cut, tail)
                wave = np.zeros_like(tail)
                wave[:n] = fixed[i]*fade
                # Fit the return to the available energy without shifting the attack.
                x = tail+wave
                gain = 1
                for _ in range(3):
                    level = peak(x, min(len(x), rate//2))
                    gain = np.clip(gain*(.15/level)**1.5, .502, 1.995)
                    x = wave+gain*tail
                # Reuse the source, never a second runtime voice or filter.
                for name in (bank, *variants.get(bank, ())):
                    y = report_body(x.copy(), rate, name) if bank in reports else x
                    dest = path.with_name(name+path.name[len(bank):])
                    y[:8] *= np.linspace(0, 1, 8)
                    y[-128:] *= np.linspace(1, 0, 128)
                    if not np.isfinite(y).all() or not np.any(y):
                        raise ValueError(f"Invalid pressure wave in {dest.name}")
                    y *= .94/np.max(abs(y))
                    wavfile.write(dest, rate, np.round(y*32767).astype(np.int16))


def flare():
    """The low rush of a wreck catching fire, before the sustained burn."""
    x = filtered(fire(6800, 3), "bandpass", (43, 235), 5)
    blocks = x.reshape(30, -1)
    rms = np.sqrt(np.mean(blocks**2, axis=1))
    t = times(len(x))
    x /= np.interp(t, .05+.1*np.arange(len(rms)), rms)
    # Wind the fuel roar up beneath the initial impact, then let it die away.
    envelope = np.minimum(1, t/.50)**.62 * np.exp(-np.maximum(0, t-.56)*.78)
    x *= envelope * np.clip((3-t)*3, 0, 1)
    return .8*x/np.max(np.abs(x))


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for key, samples in range_takes():
        x = range_report(key, samples)
        prefix = key.rstrip("0123456789")
        family = prefix.removesuffix("Far")
        if family in ("Cannon", "Autocannon"):
            x = report_roll(x, family, int(key[len(prefix):]), prefix.endswith("Far"))
        write(key, x)
    for name, (edits, *_) in REPORTS.items():
        for take in range(len(edits)):
            write(f"{name}{take}", report(name, take, False))
            write(f"{name}Far{take}", report(name, take, True))
    for take in range(3):
        write(f"SniperPass{take}", sniper_pass(take))
        for i, name in enumerate(("Rush", "Trail"), start=1):
            write(f"{name}{take}", passing(7000+i*100+take, name))
    signals()
    desk()
    for take in range(2):
        write(f"MortarIncoming{take}", mortar_incoming(10500+take))
    street_effects()
    building_reports()
    heavy_reports()
    write("Flare0", flare())
    match_attacks()
    for name, make in LOOPS.items():
        write(name, make())
    print("Sounds:", ", ".join(sorted(p.stem for p in OUT.glob("*.wav"))))


if __name__ == "__main__":
    main()
