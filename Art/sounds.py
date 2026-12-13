"""Field sounds, synthesised: gunfire, grenades, rounds landing close, the
machines of the field and the radio.

A shot is a short blast at the muzzle played into the valley: a few echoes off
tree lines and buildings, then a rolling decay that loses its top as it fades.
Near takes keep the blast; far takes are mostly echo, the way gunfire sounds
from across the river. Every take is seeded, so a rebuild writes the same files.

Engines, tracks, tyres, rotors and fire are loops the runtime plays for as long
as the thing runs, pitched with its speed. Each is built around the circle, its
noise filtered as a loop and its knocks wrapping past the end, so the last
sample runs into the first and a loop never clicks or bumps where it repeats.

    .art-env/bin/python Art/sounds.py

Writes 16-bit mono WAVs to Assets/Resources/Field/Sounds. FieldAudio.cs plays
them; the name before the take number is the sound, `Far` marks the far take,
and a name without a take number is a loop.
"""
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


def blast(rng, n, body_tau, top, wash_tau, low):
    """The report at the muzzle: an instant crack, a bright roar that dies in
    a few hundredths of a second, a fainter wash of near reflections, and the
    push of the blast as low noise. No tone anywhere: a tuned thump is a drum."""
    t = times(n)
    crack = filtered(rng.standard_normal(n), "highpass", 800)*fade(n, .0015)
    roar = filtered(rng.standard_normal(n), "lowpass", top)*(fade(n, body_tau)+.25*fade(n, wash_tau))
    push = low*filtered(rng.standard_normal(n), "lowpass", 250, 4)*fade(n, .06)
    return (crack+roar+push)*np.clip(t/.00015, 0, 1)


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


def gunshot(seed, far, body_tau, top, wash_tau, low, tail, tail_db, echo_db, drive, thump=0, roll=0):
    """`thump`: the weight of a heavy gun's pressure pulse on the near take;
    `roll`: the level of its far rumble, which also lengthens the far take."""
    rng = np.random.default_rng(seed)
    jitter = lambda v: v*rng.uniform(.88, 1.12)
    dry = blast(rng, int(.45*RATE), jitter(body_tau), jitter(top), jitter(wash_tau), low*(.45 if far else 1))
    if far:
        # Over a few hundred metres the air takes the top off gently and the
        # ground the low end: what is left is a crack and its echoes.
        dry = filtered(filtered(dry, "lowpass", 3500, 1), "highpass", 400)
        tail_db, echo_db, drive = tail_db+10, echo_db+5, 1.2
    if thump and not far:
        dry = dry+thump*np.max(np.abs(dry))*pressure(len(dry))
    length = tail*1.35 if far and roll else tail
    dry, wet = place(rng, dry, length, tail*1.05, tail*.62, tail*.34, tail_db, echo_db, .09, min(.9, tail*.6))
    if far and roll:
        far_off = rumble(np.random.default_rng(seed+77), len(wet))
        wet = wet+roll*np.max(np.abs(dry))*far_off/np.max(np.abs(far_off))
    # A loud report saturates the ear and any microphone: round the peaks off.
    mix = np.tanh(drive*(dry+wet)/np.max(np.abs(dry+wet)))
    if thump or roll:
        # Keep the weight a heavy gun carries below the usual cut.
        return finish(filtered(mix, "highpass", 32 if far else 26))
    return finish(filtered(mix, "highpass", 400 if far else 45))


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


def snap(seed):
    """A round passing a metre away: the crack of its shock wave and a short
    ring from the valley. No ground slap: a fixed echo that close rings like a spring."""
    rng = np.random.default_rng(seed)
    n = int(.55*RATE)
    x = np.zeros(n)
    width = int(rng.uniform(.0003, .00045)*RATE)
    x[:width] = np.linspace(1, -1, width)
    x += .5*filtered(rng.standard_normal(n), "highpass", 3000)*fade(n, .002)
    # The crack is a few samples long: its short ring is set well below that peak.
    dry, wet = place(rng, x, .55, .8, .5, .2, -40, -30, .06, .3, (.03, .08))
    return finish(filtered(dry+wet, "highpass", 350), .8)


def thud(seed):
    """A round into soil: a dull knock and a few grains of dirt."""
    rng = np.random.default_rng(seed)
    n = int(.3*RATE)
    t = times(n)
    x = 2*filtered(rng.standard_normal(n), "lowpass", rng.uniform(700, 1100))*fade(n, .011)
    x += .4*filtered(rng.standard_normal(n), "bandpass", (2000, 6000))*fade(n, .002)
    for _ in range(12):
        at = int(rng.uniform(.02, .2)*RATE)
        x[at:at+40] += filtered(rng.standard_normal(40), "highpass", 2500)*rng.uniform(.03, .1)
    return finish(x*np.clip(t/.0004, 0, 1), .7)


def launch(seed, far):
    """An anti-tank or anti-air rocket leaving its tube: the thump of the
    launch, then the motor's hissing roar falling in pitch as it flies off."""
    rng = np.random.default_rng(seed)
    n = int(1.1*RATE)
    t = times(n)
    pop = filtered(rng.standard_normal(n), "highpass", 1200)*fade(n, .002)
    thump = 1.2*pressure(n, rng.uniform(58, 70), .012)+.9*filtered(rng.standard_normal(n), "lowpass", 300, 4)*fade(n, .03)
    # The motor: a rough band of noise with a roaring core, whose pitch falls
    # as the rocket goes away.
    rate = 1.18-.34*np.clip(t/.85, 0, 1)
    raw = rng.standard_normal(2*n)
    band = filtered(raw, "bandpass", (700, 4200), 2)
    core = ring(raw, 1500, 160)
    source = .6*band/np.std(band)+core/np.std(core)
    motor = np.interp(np.cumsum(rate), np.arange(2*n), source)
    sputter = np.clip(1+.35*wander(rng, n, 40), .3, 1.8)
    burn = np.clip((t-.015)/.02, 0, 1)*np.exp(-np.clip(t-.18, 0, None)/.3)
    dry = (pop+thump+.55*motor*sputter*burn)*np.clip(t/.0003, 0, 1)
    if far:
        dry = filtered(filtered(dry, "lowpass", 2400, 1), "highpass", 120)
    dry, wet = place(rng, dry, 1.1, 1.3, .8, .35, -12 if far else -19, -10 if far else -15, .1, .7)
    mix = np.tanh(2*(dry+wet)/np.max(np.abs(dry+wet)))
    return finish(filtered(mix, "highpass", 40))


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
# the report saturates, and for heavy guns the pressure pulse felt near them and
# the rumble heard far off.
WEAPONS = {
    "Rifle": dict(body_tau=.035, top=9000, wash_tau=.12, low=.8, tail=1.6, tail_db=-22, echo_db=-14, drive=3),
    "Marksman": dict(body_tau=.045, top=8000, wash_tau=.16, low=1.1, tail=2.0, tail_db=-20, echo_db=-12, drive=3.5),
    "Machinegun": dict(body_tau=.03, top=8500, wash_tau=.1, low=.9, tail=1.2, tail_db=-24, echo_db=-16, drive=3),
    "Cannon": dict(body_tau=.06, top=6000, wash_tau=.2, low=1.8, tail=2.4, tail_db=-18, echo_db=-12, drive=2.5,
                   thump=.9, roll=.7),
    # A 25-30 mm gun: sharper, shorter and lighter than the tank's, still far
    # heavier than a machine gun.
    "Autocannon": dict(body_tau=.038, top=7200, wash_tau=.14, low=1.35, tail=1.8, tail_db=-20, echo_db=-13, drive=2.8,
                       thump=.4, roll=.35),
}


# Three takes of each, picked from 24 rendered per voice: noise is noise, and
# some draws of it, repeated in a burst, roll like a snare drum instead of fire.
TAKES = {
    "Rifle": [6, 21, 1], "RifleFar": [521, 506, 513],
    "Marksman": [1023, 1000, 1006], "MarksmanFar": [1513, 1506, 1516],
    "Machinegun": [2013, 2015, 2011], "MachinegunFar": [2500, 2507, 2510],
    "Cannon": [3013, 3000, 3006], "CannonFar": [3521, 3511, 3505],
    # The autocannon's and launcher's: the most noise-like three of 12 each.
    "Autocannon": [4002, 4001, 4004], "AutocannonFar": [4510, 4502, 4501],
}
LAUNCHES = {"Launcher": [5004, 5010, 5005], "LauncherFar": [5504, 5510, 5508]}


def write(name, x):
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


def tracks(seed, seconds=2.0, links=22):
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
    rumble = circular(rng.standard_normal(n), "lowpass", 120, 4)
    shriek = np.clip(drift(rng, n, 1.5)-1.1, 0, None)**1.5
    squeal = (ring(rng.standard_normal(n), 1700, 25)+.7*ring(rng.standard_normal(n), 2600, 35))*shriek
    x = loop/np.std(loop)+.5*rumble/np.std(rumble)+.6*squeal/np.std(squeal)
    return level(x)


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


def rotor(seed, seconds=2.0, blades=12):
    """A tiltrotor overhead: the low beat of the blades slapping the air, the
    turbines' whine and the rush of their exhaust."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    beats = np.zeros(n)
    count = int(round(blades*seconds))
    for k in range(count):
        size = int(.15*RATE)
        wop = knock(rng, size, 60, 500, .028)+.35*knock(rng, size, 400, 1500, .008)
        strike(beats, int(k/blades*RATE), (1+.18*np.cos(2*np.pi*k/3))*wop)
    turbine = tone(n, round(3300*seconds)/seconds, 2, .002)+.3*tone(n, round(6600*seconds)/seconds, 2, .002)
    rush = circular(rng.standard_normal(n), "bandpass", (800, 9000))
    low = circular(rng.standard_normal(n), "lowpass", 90, 4)
    x = beats/np.std(beats)+.12*turbine+.35*rush/np.std(rush)+.3*low/np.std(low)
    return level(x)


def drone(seed, seconds=2.0):
    """A small quadrotor: four motors a few hertz apart, their props' harmonics
    beating against each other, and the air they push."""
    rng = np.random.default_rng(seed)
    n = int(seconds*RATE)
    t = times(n)
    x = np.zeros(n)
    for motor in (184, 188.5, 192, 196.5):
        for k in range(1, 9):
            x += tone(n, motor*k, 1, .003)/k**1.2*rng.uniform(.7, 1)
    air = circular(rng.standard_normal(n), "bandpass", (400, 7000))*(1+.15*np.cos(2*np.pi*4.5*t))
    x = x/np.std(x)+.4*air/np.std(air)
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
    # A heavy tracked diesel (tank, IFV, excavator) at cruise: about 110 firings a second.
    "EngineTrack": lambda: diesel(6000, 3.0, 110, 900, .004, .5, 18, 160, .04),
    # A wheeled truck or armoured car: lighter and rattlier, about 70 firings a second.
    "EngineTruck": lambda: diesel(6100, 3.0, 70, 1500, .003, .35, 55, 220, .05),
    "Tracks": lambda: tracks(6200),
    "Tyres": lambda: tyres(6300),
    "Rotor": lambda: rotor(6400),
    "Drone": lambda: drone(6500),
    "Turret": lambda: turret(6600),
    "Hydraulic": lambda: hydraulic(6700),
    "Fire": lambda: fire(6800),
}


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for old in OUT.glob("*.wav"):
        old.unlink()
    for name, voice in WEAPONS.items():
        for take in range(3):
            write(f"{name}{take}", gunshot(TAKES[name][take], False, **voice))
            write(f"{name}Far{take}", gunshot(TAKES[name+"Far"][take], True, **voice))
    for take in range(3):
        write(f"Launcher{take}", launch(LAUNCHES["Launcher"][take], False))
        write(f"LauncherFar{take}", launch(LAUNCHES["LauncherFar"][take], True))
        write(f"Collapse{take}", collapse(9800+take))
        write(f"Radio{take}", radio(9900+take))
        write(f"Grenade{take}", grenade(9000+take, False))
        write(f"GrenadeFar{take}", grenade(9500+take, True))
        write(f"Snap{take}", snap(7000+take))
        write(f"Thud{take}", thud(8000+take))
    for name, make in LOOPS.items():
        write(name, make())
    print("Sounds:", ", ".join(sorted(p.stem for p in OUT.glob("*.wav"))))


if __name__ == "__main__":
    main()
