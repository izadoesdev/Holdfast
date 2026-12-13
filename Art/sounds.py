"""Field sounds, synthesised: gunfire, grenades and rounds landing close.

A shot is a short blast at the muzzle played into the valley: a few echoes off
tree lines and buildings, then a rolling decay that loses its top as it fades.
Near takes keep the blast; far takes are mostly echo, the way gunfire sounds
from across the river. Every take is seeded, so a rebuild writes the same files.

    .art-env/bin/python Art/sounds.py

Writes 16-bit mono WAVs to Assets/Resources/Field/Sounds. FieldAudio.cs plays
them; the name before the take number is the sound, `Far` marks the far take.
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


def gunshot(seed, far, body_tau, top, wash_tau, low, tail, tail_db, echo_db, drive):
    rng = np.random.default_rng(seed)
    jitter = lambda v: v*rng.uniform(.88, 1.12)
    dry = blast(rng, int(.45*RATE), jitter(body_tau), jitter(top), jitter(wash_tau), low*(.45 if far else 1))
    if far:
        # Over a few hundred metres the air takes the top off gently and the
        # ground the low end: what is left is a crack and its echoes.
        dry = filtered(filtered(dry, "lowpass", 3500, 1), "highpass", 400)
        tail_db, echo_db, drive = tail_db+10, echo_db+5, 1.2
    dry, wet = place(rng, dry, tail, tail*1.05, tail*.62, tail*.34, tail_db, echo_db, .09, min(.9, tail*.6))
    # A loud report saturates the ear and any microphone: round the peaks off.
    mix = np.tanh(drive*(dry+wet)/np.max(np.abs(dry+wet)))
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


# Weapon voices: how fast the roar dies (s) and how bright it is (Hz), the
# wash of near reflections (s), the weight of the blast, the take length (s),
# how far below the peak the valley's tail and its echoes sit (dB), and how hard
# the report saturates.
WEAPONS = {
    "Rifle": dict(body_tau=.035, top=9000, wash_tau=.12, low=.8, tail=1.6, tail_db=-22, echo_db=-14, drive=3),
    "Marksman": dict(body_tau=.045, top=8000, wash_tau=.16, low=1.1, tail=2.0, tail_db=-20, echo_db=-12, drive=3.5),
    "Machinegun": dict(body_tau=.03, top=8500, wash_tau=.1, low=.9, tail=1.2, tail_db=-24, echo_db=-16, drive=3),
    "Cannon": dict(body_tau=.06, top=6000, wash_tau=.2, low=1.8, tail=2.4, tail_db=-18, echo_db=-12, drive=2.5),
}


# Three takes of each, picked from 24 rendered per voice: noise is noise, and
# some draws of it, repeated in a burst, roll like a snare drum instead of fire.
TAKES = {
    "Rifle": [6, 21, 1], "RifleFar": [521, 506, 513],
    "Marksman": [1023, 1000, 1006], "MarksmanFar": [1513, 1506, 1516],
    "Machinegun": [2013, 2015, 2011], "MachinegunFar": [2500, 2507, 2510],
    "Cannon": [3013, 3000, 3006], "CannonFar": [3521, 3511, 3505],
}


def write(name, x):
    wavfile.write(OUT/f"{name}.wav", RATE, (np.clip(x, -1, 1)*32767).astype(np.int16))


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for old in OUT.glob("*.wav"):
        old.unlink()
    for name, voice in WEAPONS.items():
        for take in range(3):
            write(f"{name}{take}", gunshot(TAKES[name][take], False, **voice))
            write(f"{name}Far{take}", gunshot(TAKES[name+"Far"][take], True, **voice))
    for take in range(3):
        write(f"Grenade{take}", grenade(9000+take, False))
        write(f"GrenadeFar{take}", grenade(9500+take, True))
        write(f"Snap{take}", snap(7000+take))
        write(f"Thud{take}", thud(8000+take))
    print("Sounds:", ", ".join(sorted(p.stem for p in OUT.glob("*.wav"))))


if __name__ == "__main__":
    main()
