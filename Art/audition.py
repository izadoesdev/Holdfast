"""Check the generated field bank and make a stereo listening reel.

    .art-env/bin/python Art/audition.py

An offline arrangement of the WAVs, not a Unity capture. The first few
seconds isolate the short sounds that are hardest to hear under a volley.
"""
import numpy as np
from scipy.io import wavfile

from sounds import LOOPS, OUT, RATE, band, bend, finish, scatter, times


def db(amplitude):
    return 20*np.log10(max(amplitude, 1e-9))


def centroid(x):
    power = np.abs(np.fft.rfft(x))**2
    return np.sum(power*np.fft.rfftfreq(len(x), 1/RATE))/power.sum()


def check():
    bank = {}
    guids = set()
    for path in sorted(OUT.glob("*.wav")):
        name = path.stem
        rate, pcm = wavfile.read(path)
        assert (rate, pcm.ndim, pcm.dtype) == (RATE, 1, np.int16), path
        x = pcm/32768.
        assert .1 < np.max(np.abs(x)) < .96 and np.std(x) > .001, path
        if name in LOOPS:
            assert abs(x[-1]-x[0]) < 4*np.std(np.diff(x)), path
        else:
            assert x[-1] == 0, path
        bank[name] = x
        meta = path.with_suffix(".wav.meta").read_text().splitlines()
        guid = next(line for line in meta if line.startswith("guid: "))
        assert guid not in guids, path
        guids.add(guid)
    assert len(bank) == len(list(OUT.glob("*.wav.meta")))
    assert LOOPS.keys() <= bank.keys()
    for name in sorted(k[:-1] for k in bank if k.endswith("0") and k[:-1]+"Far0" in bank):
        near = [centroid(bank[f"{name}{i}"]) for i in range(3)]
        far = [centroid(bank[f"{name}Far{i}"]) for i in range(3)]
        assert max(far) < min(near), name
        print(f"{name}: near/far mean power centroid {np.mean(near):.0f}/{np.mean(far):.0f} Hz")
    peak = max(np.max(np.abs(x)) for x in bank.values())
    print(f"{len(bank)} mono WAVs, {len(guids)} unique importers, max peak {db(peak):.2f} dBFS")
    return bank


def mortar_study():
    """Offline sound design only. The game has no mortar event to bind to."""
    rng = np.random.default_rng(482)
    n = round(.84*RATE)
    t = times(n)/.84
    # An uneven wash with a narrow resonance, not a clean slide whistle.
    hiss = band(rng, n, 290, 2400)
    wind = bend(rng, 1.23-.52*t**3, 810, 96)
    approach = finish((.45*hiss+wind)*t**3*np.clip((1-t)*35, 0, 1))
    grit = np.zeros(round(1.5*RATE))
    scatter(rng, grit, 112, 1.34, 670, 4900, .38)
    return approach, finish(grit)


def montage(bank):
    mix = np.zeros((24*RATE, 2))

    def add(at, name, gain, pan=0, end=None, duration=.119):
        x = bank[name]
        if end is not None:
            u = np.clip(times(len(x))/duration, 0, 1)
            pan = pan+(end-pan)*u*u*(3-2*u)
        angle = (pan+1)*np.pi/4
        start = round(at*RATE)
        mix[start:start+len(x)] += (x*gain)[:, None]*np.stack((np.cos(angle), np.sin(angle)), axis=-1)

    # Passes both ways, then dirt, masonry, metal and a single skipping ring.
    add(.25, "Snap0", .2, -.63, .87, .077)
    add(.85, "Snap2", .2, .63, -.87, .077)
    add(1.45, "Rush1", .24, -.63, .87)
    add(2.2, "Trail1", .19, .63, -.87)
    add(3, "Thud0", .12, -.35)
    add(3.6, "Chip1", .14, .35)
    add(4.2, "Plate2", .16, -.27)
    add(4.217, "Ricochet1", .12, -.27, .52, .19)

    # Rolling past, a nearby report and landing, then the distant perspective.
    for name, gain in (("EngineTrack", .146), ("Tracks", .102)):
        t = times(len(bank[name]))
        bank[name] *= np.interp(t, [0, .35, 2.5, 2.68, 4], [0, 1, 1, .35, 0])
        add(5, name, gain, -.65, .65, 4)
    add(7.5, "Cannon0", .4, -.5)
    add(7.52, "Rush0", .17, -.5, .69)
    add(7.6, "Burst0", .28, .61)
    add(10.6, "CannonFar1", .14, .39)
    add(10.73, "CrushFar2", .09, -.29)
    add(13.8, "Launcher2", .28, .63)
    add(13.818, "Trail0", .14, .57, -.71)
    add(13.9, "Crush2", .26, -.52)
    add(16.5, "LauncherFar1", .11, -.31)
    add(16.66, "BurstFar1", .09, .4)
    # Keep this preview outside Resources and out of the runtime bank.
    bank["Approach"], bank["Grit"] = mortar_study()
    add(19.85, "Approach", .11, -.44, -.12, .84)
    add(20.68, "Burst2", .31, -.12)
    add(20.77, "Grit", .046, -.25)
    add(20.95, "BurstFar0", .052, .56)
    peak = np.max(np.abs(mix))
    assert peak < .5, peak
    out = OUT.parents[3]/"Builds"/"GroundSoundscape.wav"
    out.parent.mkdir(exist_ok=True)
    wavfile.write(out, RATE, np.round(mix*32767).astype(np.int16))
    print(f"{out}: {len(mix)/RATE:g} s stereo, peak {db(peak):.2f} dBFS, RMS {db(np.sqrt(np.mean(mix**2))):.2f} dBFS")


if __name__ == "__main__":
    montage(check())
