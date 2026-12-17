"""Field sounds, recorded and synthesised: gunfire, grenades, mortars, rounds landing close,
the machines of the field and the radio.

A shot is a short blast at the muzzle played into the valley: a few echoes off
tree lines and buildings, then a rolling decay that loses its top as it fades.
Near takes keep the blast; far takes are mostly echo, the way gunfire sounds
from across the river. Every take is seeded, so a rebuild writes the same files.

Engines, tracks, tyres and fire are loops the runtime plays for as long
as the thing runs, pitched with its speed. Each is built around the circle, its
noise filtered as a loop and its knocks wrapping past the end, so the last
sample runs into the first and a loop never clicks or bumps where it repeats.

    .art-env/bin/python Art/sounds.py

Writes 16-bit mono WAVs to Assets/Resources/Field/Sounds. FieldAudio.cs plays
them; the name before the take number is the sound, `Far` marks the far take,
and a name without a take number is a loop.
"""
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


@lru_cache(maxsize=1)
def recordings():
    """Fourteen edited half-second transients, in source order. Attribution
    and the original notice are in StreamingAssets/Sound credits.txt."""
    rate, pcm = wavfile.read(Path(__file__).with_name("Field takes.wav"))
    return signal.resample_poly(pcm.reshape(-1, rate//2)/32768., RATE, rate, axis=1)


def field_take(index, n, speed, decay):
    # The recorder compressed the first reflection almost to the level of
    # the attack. Pull it back, keeping the small irregularities in the air.
    x = recordings()[index]
    sample = np.interp(np.arange(n)*speed, np.arange(len(x)), x, right=0)
    return filtered(sample, "highpass", 68)*(2.1*fade(n, .006)+fade(n, decay))


def pressure(n, freq=52, tau=.014):
    """One low pressure pulse: a heavy gun's blast felt in the chest. It starts a
    little higher, settles near `freq` and is gone within a tenth of a second,
    too short to ring as a note."""
    t = times(n)
    phase = 2*np.pi*np.cumsum(freq*(1+.3*np.exp(-t/.015)))/RATE
    return np.sin(phase)*fade(n, tau)*np.clip(t/.002, 0, 1)


def rumble(rng, n, swell=.22, decay=1.1):
    """A heavy gun heard from far off: low thunder rolling round the valley."""
    t = times(n)
    shape = np.clip(t/swell, 0, 1)**2*np.exp(-np.clip(t-swell, 0, None)/decay)
    roll = np.clip(1+.6*wander(rng, n, 4), .1, 2.5)
    return filtered(filtered(rng.standard_normal(n), "lowpass", 150, 4)*shape*roll, "highpass", 28)


# Recording indices, playback speed, high shelf, outdoor decay in seconds.
REPORTS = {
    "Rifle":      (range(10),     1.04, 1.45, 1.62),
    "RifleAK":    (range(10, 20),  .95, 1.12, 1.76),
    "Machinegun": (range(20, 26), 1.01, 1.26, 1.24),
    "Marksman":   (range(26, 29),  .98, 1.18, 2.12),
    "Sniper":     (range(29, 32),  .94, 1.52, 2.85),
}


@lru_cache(maxsize=1)
def outdoor():
    """One clean attack per performance, followed by eight longer field returns."""
    rate, pcm = wavfile.read(Path(__file__).with_name("Outdoor takes.wav"))
    assert rate == RATE
    size = round(.08*RATE)
    count = sum(len(edits) for edits, *_ in REPORTS.values())
    x = pcm/32768.
    return x[:count*size].reshape(count, size), x[count*size:].reshape(-1, round(1.2*RATE))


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
    dry = filtered(dry, "highpass", 230 if name=="Rifle" else 165)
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
    elif name == "Machinegun":
        dry += .098*air_rip(rng, n, .012, .052)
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


def flyby(take, sniper):
    """The mono source for a moving pass. The mixer controls direction and gain."""
    rng = np.random.default_rng(35200+take+100*sniper)
    n = round((.84 if sniper else .59)*RATE)
    cross = .065 if sniper else .023
    x = air_rip(rng, n, cross, .115 if sniper else .035)
    at = round(cross*RATE)
    attack = outdoor()[0][(29 if sniper else 20)+take]
    rip = filtered(attack, "highpass", 1350)
    rip *= (6 if sniper else 9)/np.max(np.abs(rip))
    x[at:at+len(rip)] += rip
    return finish(filtered(x, "highpass", 115), .84)


def grenade(seed, far):
    rng = np.random.default_rng(seed)
    n = int(1.3*RATE)
    t = times(n)
    noise = rng.standard_normal(n)
    crack = 1.3*filtered(noise, "highpass", 900)*fade(n, .0025)
    boom = 7*filtered(rng.standard_normal(n), "lowpass", rng.uniform(380, 470), 4)*fade(n, rng.uniform(.14, .19))
    pitch = 26+42*np.exp(-t/.06)
    sub = 2.2*np.sin(2*np.pi*np.cumsum(pitch)/RATE)*fade(n, .3)
    # Earth and fragments coming down: a hiss of dirt and scattered ticks.
    shower = np.clip(t/.07, 0, 1)*np.exp(-np.clip(t-.12, 0, None)/.32)
    debris = .08*filtered(rng.standard_normal(n), "bandpass", (1400, 6000))*shower
    for _ in range(90):
        at = int(rng.uniform(.05, .95)*RATE)
        size = int(rng.uniform(.002, .006)*RATE)
        if at+size >= n:
            continue
        tick = filtered(rng.standard_normal(size), "bandpass", (900, 5000))*np.exp(-np.arange(size)/(size/4))
        debris[at:at+size] += tick*rng.uniform(.1, .45)*np.exp(-at/RATE/.4)
    dry = (crack+boom+sub+debris)*np.clip(t/.0004, 0, 1)
    if far:
        dry = filtered(dry, "lowpass", 900)
    dry, wet = place(rng, dry, 3.4, 3.2, 1.5, .5, -9 if far else -15, -12 if far else -17, .14, 1.3)
    mix = dry+wet
    if far:
        mix = filtered(mix, "lowpass", 2600)
    return finish(filtered(mix, "highpass", 24), .95)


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


def plate(rng, n, scale):
    """A cluster of damped, inharmonic modes rather than a bell note."""
    x = np.zeros(n)
    for freq in (370, 609, 915, 1490, 2070, 3200):
        pitch = freq*scale*rng.uniform(.91, 1.09)
        x += np.sin(2*np.pi*pitch*times(n))*fade(n, rng.uniform(.025, .075)/scale)
    return x+.6*band(rng, n, 700, 5400)*fade(n, .024)


def heavy(seed, far, name):
    """Separate the stationary event and its reflections from the moving pass.
    The far microphone catches a dark first arrival, then a much wider roll."""
    rng = np.random.default_rng(seed)
    n = int(1.2*RATE)
    t = times(n)
    scale = rng.uniform(.92, 1.08)
    punch = pressure(n, 58*scale, .031)
    edge = band(rng, n, 950, 8200)*fade(n, .004)
    bark = band(rng, n, 170, 1900)*fade(n, .036)
    weight = band(rng, n, 45, 225)*np.clip(t/.008, 0, 1)
    if name == "Cannon":
        # Hard initial rip, a broad second shove, two muted chassis knocks.
        x = 1.1*edge+.9*bark+1.55*punch+.85*weight*fade(n, .105)
        x += .45*band(rng, n, 210, 680)*np.clip(t/.021, 0, 1)*fade(n, .092)
        for delay in (.116, .177):
            at = int(delay*scale*RATE)
            x[at:] += .11*plate(rng, n-at, .64)*fade(n-at, .028)
        length = 2.8
    elif name == "Autocannon":
        x = 1.25*edge+bark+.72*punch+.6*weight*fade(n, .051)+.12*plate(rng, n, 1.15)
        length = 1.45
    elif name == "Launcher":
        # Hollow pop opens into a torn, fluttering exhaust wash.
        x = .75*edge+.65*bark+1.4*pressure(n, 94*scale, .019)
        wash = .48*band(rng, n, 330, 4600)+.54*bend(rng, .76+.6*fade(n, .12), 690*scale, 210)
        flutter = np.clip(1+.28*wander(rng, n, 55), .35, 1.65)
        x += (wash*flutter+.4*weight)*np.clip((t-.012)/.028, 0, 1)*fade(n, .143)
        length = 1.75
    else:
        # The landing has a shorter crack than the report. Keep the debris
        # out of the reverb input's first peak.
        x = edge+.7*bark+1.05*punch+.94*weight*fade(n, .142)
        if name == "Crush":
            x += .5*plate(rng, n, .69)
            scatter(rng, x, 38, .62, 1500, 7100, .22)
        else:
            x += .18*band(rng, n, 360, 2200)*fade(n, .16)
            scatter(rng, x, 87, .92, 540, 4200, .16)
        length = 2.25
    # The larger reports keep their own weight and duration, with a
    # recorded first reflection under the designed body.
    if name in ("Cannon", "Autocannon", "Launcher"):
        speed = {"Cannon": .48, "Autocannon": .74, "Launcher": .63}[name]
        x += (2.1 if name=="Launcher" else 3.4)*field_take(6+seed%3, n, speed, .061)
    x *= np.clip(t/.00035, 0, 1)
    if far:
        x = filtered(x, "lowpass", 1600 if name != "Launcher" else 2350)
        length *= 1.18
    dry, wet = place(rng, x, length, length, length*.55, .45, -24 if far else -32,
                     -13 if far else -17, .078, .56)
    if far:
        wet += 1.6*np.max(np.abs(x))*rumble(rng, len(wet), .18, length*.24)
    mix = np.tanh((1.65 if far else 2.1)*(dry+wet)/np.max(np.abs(dry+wet)))
    mix = filtered(mix, "lowpass", 1950 if far else 12200)
    return finish(filtered(mix, "highpass", 56 if far else 31))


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


def impact(seed, name):
    rng = np.random.default_rng(seed)
    n = int(.62*RATE)
    t = times(n)
    if name == "Ricochet":
        # A brief tearing chirr, skipping and losing its edge on the way out.
        rate = .42+1.15*fade(n, .09)+.07*wander(rng, n, 48)
        shiver = 1+.46*np.sin(2*np.pi*np.cumsum(rate)*26/RATE)
        x = bend(rng, rate, rng.uniform(1850, 2900), 38)*shiver
        x += .45*bend(rng, rate, 4200, 130)
        x *= np.clip(t/.016, 0, 1)*fade(n, .094)
    elif name == "Plate":
        x = .6*plate(rng, n, rng.uniform(.95, 1.3))+1.5*band(rng, n, 740, 7200)*fade(n, .006)
        scatter(rng, x, 9, .28, 2400, 7500, .23)
    elif name == "Chip":
        x = band(rng, n, 370, 2100)*fade(n, .014)+.85*band(rng, n, 1800, 7100)*fade(n, .004)
        scatter(rng, x, 27, .38, 1000, 6150, .31)
    else:
        x = band(rng, n, 115, 790)*fade(n, .022)+.52*band(rng, n, 1250, 3900)*fade(n, .007)
        scatter(rng, x, 17, .19, 500, 3300, .17)
    dry, wet = place(rng, x*np.clip(t/.00028, 0, 1), .62, .66, .52, .24, -37, -19, .04, .24, (.08, .15))
    return finish(filtered(np.tanh(1.7*(dry+wet)/np.max(np.abs(x))), "highpass", 82), .81)


def collapse(seed):
    """A building coming down: a crack or two as it gives, a low rumble that
    swells and rolls away, and rubble clattering all through it."""
    rng = np.random.default_rng(seed)
    n = int(3.8*RATE)
    t = times(n)
    swell = np.clip(t/.7, 0, 1)**1.5*np.exp(-np.clip(t-.7, 0, None)/1.15)
    roll = np.clip(1+.5*wander(rng, n, 3), .2, 2)
    body = 2.2*filtered(rng.standard_normal(n), "lowpass", 160, 4)*swell*roll
    x = body+.25*filtered(rng.standard_normal(n), "bandpass", (300, 1800))*swell
    # The first give: a few sharp cracks a fraction of a second apart.
    for at in np.sort(rng.uniform(0, .25, rng.integers(2, 4))):
        size = int(rng.uniform(.003, .007)*RATE)
        a = int(at*RATE)
        x[a:a+size] += 1.4*filtered(rng.standard_normal(size), "highpass", 1500)*np.exp(-np.arange(size)/(size/3))
    # Wall sections landing: heavy dull thuds early on.
    for _ in range(int(rng.integers(7, 12))):
        a = int(rng.uniform(.15, 1.6)*RATE)
        size = int(rng.uniform(.03, .07)*RATE)
        if a+size < n:
            x[a:a+size] += rng.uniform(.6, 1.4)*filtered(rng.standard_normal(size), "lowpass", 260, 2)*np.exp(-np.arange(size)/(size/4))
    # Rubble: many small knocks, thickest while the rumble is.
    for _ in range(420):
        at = rng.uniform(.05, 3.5)
        if rng.uniform() > np.interp(at, t, swell):
            continue
        a = int(at*RATE)
        size = int(rng.uniform(.002, .01)*RATE)
        if a+size < n:
            band = (rng.uniform(250, 900), rng.uniform(1800, 5000))
            x[a:a+size] += rng.uniform(.05, .3)*filtered(rng.standard_normal(size), "bandpass", band)*np.exp(-np.arange(size)/(size/4))
    dry, wet = place(rng, x*np.clip(t/.001, 0, 1), 3.8, 3.4, 1.6, .6, -14, -16, .12, 1.0, (.8, 1.4))
    return finish(filtered(dry+wet, "highpass", 30))


def resonate(x, freq, q):
    """A causal tuned body, such as an air column, ringing after it is struck."""
    b, a = signal.iirpeak(freq, q, fs=RATE)
    return signal.lfilter(b, a, x)


def mortar_launch(seed, far):
    """A round leaving a light mortar. The charge goes off at the bottom of a
    metre of tube, and its air column answers with a hollow pop that settles
    and rings out, its odd overtone giving the pipe its hollowness. Propellant
    gas hisses out after the round. The round leaves below the speed of sound
    and the blast is small, so there is no crack."""
    rng = np.random.default_rng(seed)
    n = int(1.1*RATE)
    t = times(n)
    scale = rng.uniform(.9, 1.1)
    pipe = 122*scale
    strike = band(rng, n, 60, 900)*fade(n, .003)
    column = resonate(strike, pipe, 4.2)+.32*resonate(strike, pipe*3.04, 7)
    column = column/np.max(np.abs(column))
    pop = pressure(n, pipe*.93, .046)
    body = band(rng, n, 160, 760)*fade(n, .028)
    # The gas follows the round out, torn and uneven rather than a steady jet.
    flutter = np.clip(1+.34*wander(rng, n, 38), .3, 1.7)
    hiss = (band(rng, n, 1300, 6800)*fade(n, .05)
            + .7*band(rng, n, 420, 2600)*np.clip((t-.008)/.03, 0, 1)*fade(n, .11))*flutter
    x = 1.45*column+1.2*pop+.5*body+.34*hiss
    x *= np.clip(t/.0028, 0, 1)
    x += 1.05*field_take(11+seed%3, n, .65, .033)
    length = 2.1
    if far:
        x = filtered(x, "lowpass", 700, 4)
        length *= 1.2
    dry, wet = place(rng, x, length, length*.95, length*.5, .4, -23 if far else -30,
                     -12 if far else -17, .09, .62)
    if far:
        wet += .9*np.max(np.abs(x))*rumble(rng, len(wet), .14, length*.2)
    mix = np.tanh((1.5 if far else 1.7)*(dry+wet)/np.max(np.abs(dry+wet)))
    mix = filtered(mix, "lowpass", 1500 if far else 9000)
    return finish(filtered(mix, "highpass", 52 if far else 34))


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


def mortar_blast(seed, far):
    """A mortar round bursting on the ground: a hard crack, a heavier and
    longer boom than a hand grenade, then earth and fragments coming down for
    a second and a half, clods first and fine grit last."""
    rng = np.random.default_rng(seed)
    n = int(2.1*RATE)
    t = times(n)
    scale = rng.uniform(.92, 1.08)
    crack = 1.35*band(rng, n, 950, 9000)*fade(n, .0032)
    boom = 1.25*band(rng, n, 70, 720)*fade(n, rng.uniform(.085, .11))
    punch = 1.7*pressure(n, 46*scale, .042)
    weight = band(rng, n, 32, 190)*np.clip(t/.006, 0, 1)*fade(n, .21)
    # Give the initial snap a short, torn midrange slap before the deep
    # roll. It carries on smaller speakers even when the bass falls away.
    body = np.random.default_rng([seed, 1])
    after = np.maximum(0, t-.018*scale)
    slap = band(body, n, 185, 1540)*np.clip(after/.003, 0, 1)*np.exp(-after/.053)
    slap *= np.clip(1+.46*wander(body, n, 63), .24, 1.8)
    x = crack+boom+punch+weight+.87*slap
    # A shower of soil over the next second and a half, heavier clods first.
    shower = np.clip(t/.08, 0, 1)*np.exp(-np.clip(t-.16, 0, None)/.42)*np.clip((1.72-t)/.25, 0, 1)
    x += .1*band(rng, n, 700, 5200)*shower*np.clip(1+.5*wander(rng, n, 17), .2, 2)
    scatter(rng, x, 26, .7, 140, 1100, .3)
    scatter(rng, x, 150, 1.4, 640, 5600, .21)
    x *= np.clip(t/.0003, 0, 1)
    length = 3.1
    if far:
        x = filtered(x, "lowpass", 1250)
        length *= 1.15
    dry, wet = place(rng, x, length, length, length*.5, .5, -21 if far else -28,
                     -12 if far else -16, .11, 1.0)
    if far:
        wet += 1.5*np.max(np.abs(x))*rumble(rng, len(wet), .2, length*.26)
    mix = np.tanh((1.7 if far else 2.2)*(dry+wet)/np.max(np.abs(dry+wet)))
    mix = filtered(mix, "lowpass", 1900 if far else 11500)
    return finish(filtered(mix, "highpass", 50 if far else 26), .95)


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


# Weapon voices: how fast the roar dies (s) and how bright it is (Hz), the
# wash of near reflections (s), the weight of the blast, the take length (s),
# how far below the peak the valley's tail and its echoes sit (dB), how hard
# the report saturates.
def write(name, x):
    if not np.isfinite(x).all() or not .1 < np.max(np.abs(x)) < 1:
        raise ValueError(f"Invalid level: {name}")
    wavfile.write(OUT/f"{name}.wav", RATE, (np.clip(x, -1, 1)*32767).astype(np.int16))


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


def diesel(seed, seconds, firing, bright, decay, chug, clatter, rumble_cut, whine):
    """A diesel at cruise: a combustion knock per firing, every other one
    stronger and each bank a little different, the exhaust's chugging rumble,
    valve and gear clatter, and a faint whine. Runtime pitch makes it idle or
    labour."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    loop = np.zeros(n)
    count = int(round(firing*seconds))
    size = int(.03*RATE)
    for k in range(count):
        weight = 1+.2*(1 if k % 2 else -1)+.12*np.sin(2*np.pi*k/6)+.08*rng.standard_normal()
        at = int((k/firing+rng.normal(0, .00025))*RATE)
        strike(loop, at, weight*knock(rng, size, 60, bright, decay))
    t = times(n)
    beat = 1+chug*np.cos(2*np.pi*firing/2*t)
    exhaust = circular(rng.standard_normal(n), "lowpass", rumble_cut, 4)*beat
    mechanical = circular(rng.standard_normal(n), "bandpass", (900, 3600))*(.7+.3*np.cos(2*np.pi*firing/2*t))
    for _ in range(int(clatter*seconds)):
        strike(loop, int(rng.uniform(0, n)), rng.uniform(.1, .3)*knock(rng, int(.004*RATE), 1800, 6500, .0008))
    # The turbocharger's whine sits high above the firing rate.
    hum = whine*tone(n, round(firing*15*seconds)/seconds, 1, .004)
    x = loop/np.std(loop)+.55*exhaust/np.std(exhaust)+.12*mechanical/np.std(mechanical)+hum
    return level(circular(x, "lowpass", 4200))


def turbine(seed):
    """Compressor whine over broadband intake and exhaust. Track clatter is independent."""
    rng = np.random.default_rng(seed)
    n = RATE*4
    exhaust = circular(rng.standard_normal(n), "bandpass", (46, 280))
    intake = circular(rng.standard_normal(n), "bandpass", (640, 2300))
    spool = .19*tone(n, 813, 2, .005)+.09*tone(n, 1626, 2, .005)+.11*tone(n, 372, 3, .003)
    return level(exhaust/np.std(exhaust)+(.31*intake/np.std(intake)+spool)*(1+.08*drift(rng,n,3)))


def tracked(seed):
    """Low, uneven paired pulses under the rougher engine and transmission.
    Cyclic pitch drift avoids a stationary buzz when the vehicle is stopped."""
    rng = np.random.default_rng(seed)
    dry = diesel(seed, 4, 94, 860, .005, .62, 16, 155, .026)
    n = len(dry)
    growl = np.zeros(n)
    for k in range(188):
        at = int((k/47+rng.normal(0, .00047))*RATE)
        pulse = pressure(int(.085*RATE), rng.uniform(71, 90), .013)
        strike(growl, at, pulse*(.8 if k % 2 else 1.2))
    throb = .48*tone(n, 47, 3, .013)+.32*tone(n, 94, 3, .013)+.2*tone(n, 141, 3, .013)
    power = growl/np.std(growl)+throb
    return level(dry/np.std(dry)+.77*power*(1+.13*drift(rng, n, 2)))


def tracks(seed, seconds=4.0, links=19):
    """Track links slapping the sprocket and road wheels: a clank per link at a
    not-quite-even rate, a heavier knock as the sprocket takes every fourth, the
    rolling rumble, and every so often a dry metal squeal."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    loop = np.zeros(n)
    count = int(round(links*seconds))
    for k in range(count):
        at = int((k/links+rng.normal(0, .003))*RATE) % n
        size = int(.07*RATE)
        clank = np.zeros(size)
        for partial in (640, 1180, 2050):
            freq = partial*rng.uniform(.85, 1.15)
            clank += rng.uniform(.4, 1)*np.sin(2*np.pi*freq*times(size)+rng.uniform(0, 6.3))*np.exp(-times(size)/rng.uniform(.005, .012))
        clank += 1.5*knock(rng, size, 1000, 7000, .001)
        if k % 4 == 0:
            clank += 2*knock(rng, size, 40, 260, .012)
        strike(loop, at, rng.uniform(.55, 1)*clank)
        # A lower, loose second rattle, never perfectly in step.
        strike(loop, at+int(rng.uniform(.009, .024)*RATE), .55*plate(rng, size, .51)*fade(size, .013))
    rumble = circular(rng.standard_normal(n), "lowpass", 120, 4)
    shriek = np.clip(drift(rng, n, 1.5)-1.1, 0, None)**1.5
    squeal = (ring(rng.standard_normal(n), 1700, 25)+.7*ring(rng.standard_normal(n), 2600, 35))*shriek
    x = loop/np.std(loop)+.8*rumble/np.std(rumble)+.24*squeal/np.std(squeal)
    return level(x)


def rail(seed):
    """Steel tread rumble and paired wheelset impacts at the rail joints."""
    rng = np.random.default_rng(seed)
    n = 4*RATE
    rumble = circular(rng.standard_normal(n), "bandpass", (65, 430))
    impacts = np.zeros(n)
    size = int(.085*RATE)
    for joint in range(5):
        for axle in (0, .09, .36, .45):
            at = int((joint*.8+axle)*RATE)
            hit = knock(rng, size, 110, 500, .017)+.32*plate(rng, size, .51)*fade(size, .022)
            strike(impacts, at, rng.uniform(.7, 1)*hit)
    return level(rumble/np.std(rumble)+.82*impacts/np.std(impacts))


def tyres(seed, seconds=2.0):
    """Heavy tyres on a dirt road: a low rolling rumble, the hiss of the tread
    with its pattern, and gravel crunching now and then."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    t = times(n)
    rumble = circular(rng.standard_normal(n), "lowpass", 220)
    tread = circular(rng.standard_normal(n), "bandpass", (250, 1800))*(1+.25*np.cos(2*np.pi*9*t))
    crunch = np.zeros(n)
    for _ in range(int(14*seconds)):
        size = int(rng.uniform(.002, .005)*RATE)
        crunch_at = int(rng.uniform(0, n))
        strike(crunch, crunch_at, rng.lognormal(0, .5)*knock(rng, size, 1500, 6000, size/RATE/4))
    x = rumble/np.std(rumble)+.45*tread/np.std(tread)+.5*crunch/np.std(crunch)
    return level(x)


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


LOOPS = {
    "EngineTrack": lambda: tracked(6000),
    "EngineTurbine": lambda: turbine(6001),
    "EngineCrawler": lambda: diesel(6002, 4, 54, 1100, .004, .45, 24, 190, .031),
    "EnginePetrol": lambda: diesel(6003, 4, 82, 1020, .002, .17, 9, 300, 0),
    "EngineBlower": lambda: diesel(6004, 4, 132, 1150, .003, .37, 30, 290, .14),
    # A wheeled truck or armoured car: lighter and rattlier, about 70 firings a second.
    "EngineTruck": lambda: diesel(6100, 3.0, 70, 1500, .003, .35, 55, 220, .05),
    "Tracks": lambda: tracks(6200),
    "Rail": lambda: rail(6250),
    "Tyres": lambda: tyres(6300),
    "Turret": lambda: turret(6600),
    "Hydraulic": lambda: hydraulic(6700),
    "Fire": lambda: fire(6800),
}


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for name, (edits, *_) in REPORTS.items():
        for take in range(len(edits)):
            write(f"{name}{take}", report(name, take, False))
            write(f"{name}Far{take}", report(name, take, True))
    for take in range(3):
        for i, name in enumerate(("Cannon", "Autocannon", "Launcher", "Burst", "Crush")):
            seed = 3000+500*i+take
            write(f"{name}{take}", heavy(seed, False, name))
            write(f"{name}Far{take}", heavy(seed if name not in ("Burst", "Crush") else seed+250, True, name))
        write(f"Snap{take}", flyby(take, False))
        write(f"SniperPass{take}", flyby(take, True))
        for i, name in enumerate(("Rush", "Trail"), start=1):
            write(f"{name}{take}", passing(7000+i*100+take, name))
        for i, name in enumerate(("Thud", "Chip", "Plate", "Ricochet")):
            write(f"{name}{take}", impact(8000+i*100+take, name))
        write(f"Collapse{take}", collapse(9800+take))
        write(f"Radio{take}", radio(9900+take))
        write(f"Grenade{take}", grenade(9000+take, False))
        write(f"GrenadeFar{take}", grenade(9500+take, True))
        write(f"MortarLaunch{take}", mortar_launch(10000+take, False))
        write(f"MortarBlast{take}", mortar_blast(11000+take, False))
    for take in range(2):
        write(f"MortarLaunchFar{take}", mortar_launch(10000+take, True))
        write(f"MortarIncoming{take}", mortar_incoming(10500+take))
        write(f"MortarBlastFar{take}", mortar_blast(11250+take, True))
    for name, make in LOOPS.items():
        write(name, make())
    print("Sounds:", ", ".join(sorted(p.stem for p in OUT.glob("*.wav"))))


if __name__ == "__main__":
    main()
