"""Check the generated field bank and make a stereo listening reel.

    .art-env/bin/python Art/audition.py

An offline arrangement of the WAVs, not a Unity capture. The first few
seconds isolate the short sounds that are hardest to hear under a volley.
"""
from pathlib import Path
import sys
from zipfile import ZipFile, ZIP_DEFLATED

import numpy as np
from scipy.io import wavfile

from sounds import LOOPS, MATERIALS, MUZZLES, OUT, RANGE, RATE, REPORTS, SMALL_ARMS, filtered, range_takes, sample_rate, times

ROOT = OUT.parents[3]
BUILDS = ROOT/"Builds"
VOICES = OUT.parent/"Voices"


def db(amplitude):
    return 20*np.log10(max(amplitude, 1e-9))


def centroid(x):
    power = np.abs(np.fft.rfft(x))**2
    return np.sum(power*np.fft.rfftfreq(len(x), 1/RATE))/power.sum()


def check_whistle(name, x):
    """The approach should get louder, dive in pitch and stay pitched to impact."""
    assert len(x) == round(1.6*RATE), name
    pitches, levels = [], []
    for at in (.3, .84, 1.42):
        frame = x[round(at*RATE):round((at+.12)*RATE)]
        power = np.abs(np.fft.rfft(frame*np.hanning(len(frame))))**2
        hz = np.fft.rfftfreq(len(frame), 1/RATE)
        pitch = hz[power.argmax()]
        # A loud wash can have a spectral peak but no clear whistling tone.
        assert power[np.abs(hz-pitch) < 90].sum() > .5*power.sum(), (name, at, pitch)
        pitches.append(pitch)
        levels.append(np.std(frame))
    first, middle, last = pitches
    assert first > middle > last > 400 and first > 1.5*last, (name, pitches)
    assert levels[-1] > 2*levels[0], (name, levels)
    print(f"{name}: whistle {first:.0f} to {last:.0f} Hz, rising {db(levels[-1]/levels[0]):.1f} dB")


def check_pressure(name, x):
    # The sub band must survive playback pitch without losing the body on smaller speakers.
    family = name.rstrip("0123456789")
    pitches = {
        "Burst": (.82, 1),
        "MortarBlast": (.72, .77, .92, 1),
        "RocketHit": (.68, .83, .91),
    }.get(family, ())
    if family.startswith("Cannon") and not family.endswith("Far"):
        pitches = (.85, 1.02, 1.11)
    for pitch in pitches:
        head = x[:round(.4*RATE*pitch)]
        power = abs(np.fft.rfft(head))**2
        hz = np.fft.rfftfreq(len(head), 1/(RATE*pitch))
        def band(lo, hi):
            return np.sum(power[(hz>=lo) & (hz<hi)])*2/len(head)**2
        assert band(40, 120) >= band(150, 500), (name, pitch, "no pressure wave")
        assert band(150, 300) > .001, (name, pitch, "missing midrange body")


def check():
    bank = {}
    guids = set()
    for path in sorted(OUT.glob("*.wav")):
        name = path.stem
        rate, pcm = wavfile.read(path)
        assert (rate, pcm.ndim, pcm.dtype) == (sample_rate(name), 1, np.int16), path
        x = pcm/32768.
        assert .1 < np.max(np.abs(x)) < .96 and np.std(x) > .001, path
        if name in LOOPS:
            assert abs(x[-1]-x[0]) < 4*np.std(np.diff(x)), path
        else:
            assert x[-1] == 0, path
        if rate != RATE:
            x = np.interp(np.arange(len(x)*2)/2, np.arange(len(x)), x, period=len(x) if name in LOOPS else None)
        check_pressure(name, x)
        bank[name] = x
        meta = path.with_suffix(".wav.meta").read_text().splitlines()
        preload = name in LOOPS or name.startswith("Radio")
        assert f"    preloadAudioData: {int(preload)}" in meta, path
        guid = next(line for line in meta if line.startswith("guid: "))
        assert guid not in guids, path
        guids.add(guid)
    assert len(bank) == len(list(OUT.glob("*.wav.meta")))
    assert LOOPS.keys() <= bank.keys()
    for take in range(2):
        name = f"MortarIncoming{take}"
        check_whistle(name, bank[name])
    for take in range(3):
        sweep = bank[f"SniperPass{take}"]
        assert .06 < np.argmax(abs(sweep))/RATE < .08, (take, "pass missed the crossing")
        for x in (sweep, bank[f"Sniper{take}"]):
            attack = np.std(x[:RATE//10])
            wake = x[round(.11*RATE):round(.41*RATE)]
            ticks = np.std(filtered(wake, "highpass", 4800).reshape(90, -1), axis=1)
            assert np.std(wake) > .15*attack, (take, "missing rush of air")
            assert ticks.max() > 2*ticks.mean() > .08*attack, (take, "missing crackle")
    for name, (edits, *_) in REPORTS.items():
        for i in range(len(edits)):
            near, far = bank[f"{name}{i}"], bank[f"{name}Far{i}"]
            def arrival(x):
                return np.std(x[:int(.012*RATE)])/np.std(x[int(.15*RATE):int(.4*RATE)])
            assert arrival(near) > 1.5*arrival(far), (name, i, "lost the close attack")
            assert np.argmax(abs(near)) < .025*RATE, (name, i, "late peak")
            for x in (near, far):
                assert np.std(x[-(len(x)//10):]) < .03*np.std(x[:RATE//2]), (name, i, "lingering background")
            # After the direct sound, both ends of the camera blend
            # should carry reflections from the same performance.
            start = round(.125*RATE)
            assert np.corrcoef(near[start:], far[start:])[0, 1] > .25, (name, i, "unrelated echoes")
            # A camera halfway out should soften the rasp gradually.
            # A phase mismatch can hollow it out below the distant take.
            def rasp(x):
                edge = filtered(x, "bandpass", (1800, 5500))[round(.03*RATE):round(.12*RATE)]
                thump = filtered(x, "lowpass", 380)[:round(.025*RATE)]
                return np.std(edge)/np.std(thump)
            blend = near/np.std(near[:RATE//2]) + far/np.std(far[:RATE//2])
            assert rasp(near) > rasp(blend) > rasp(far), (name, i, "hollow report blend")
    # A near and a distant microphone use distinct recordings. Compare
    # the whole family rather than assuming identical waveforms or order.
    tape = [key for key, samples in range_takes()]
    assert len(set(tape)) == len(tape)
    for key in tape:
        family = key.rstrip("0123456789").removesuffix("Far")
        x = bank[key]
        if family == "Snap":
            assert abs(np.argmax(abs(x))/RATE-.023) < .0001, (key, "wrong cone arrival")
        if family in SMALL_ARMS or family in ("Grenade", "Burst", "MortarBlast"):
            assert len(x) > RATE and np.std(x[RATE:RATE+RATE//10]) > .0001, (key, "missing field return")
    for name in RANGE:
        near = {k for k in bank if k.rstrip("0123456789") == name}
        assert len(near) >= 6
        assert near == {k for k in tape if k.rstrip("0123456789") == name}
        for k in near:
            far = name+"Far"+k[len(name):]
            assert far in tape and not np.array_equal(bank[k], bank[far])
            if name in SMALL_ARMS:
                x = bank[k]
                assert np.max(abs(x[:RATE//500])) > .1, (k, "late muzzle attack")
                # The first reflection carries the crack. The rolling return loses it.
                high = filtered(x, "bandpass", (3000, 6000))
                early, late = slice(round(.04*RATE), round(.15*RATE)), slice(round(.3*RATE), round(.6*RATE))
                edge = np.std(high[early])/np.std(x[early])
                assert edge > .25 and edge > 2*np.std(high[late])/np.std(x[late]), (k, "dull early reflection")
                if name in ("Coax", "HeavyMG"):
                    assert np.std(filtered(x, "lowpass", 120, 4)) < .15*np.std(x), (k, "booming gun")
    def numbers(prefix):
        return {k[len(prefix):] for k in bank if k.rstrip("0123456789") == prefix}

    for name in (*MATERIALS, *MUZZLES):
        ids = numbers(name)
        assert len(ids) >= 8 and len({bank[name+i].tobytes() for i in ids}) == len(ids), name
    for name in ("Shutter", "Sheet", "Bark"):
        assert len({bank[name+i].tobytes() for i in numbers(name)}) >= 3, name
    for name in ("Rocket", "RocketHit"):
        assert len(numbers(name)) >= 11, name
    families = {k.rstrip("0123456789") for k in bank}
    n = round(.06*RATE)
    for name in MUZZLES:
        ids = numbers(name)
        assert len(ids) > 10 and all(numbers(name+s) == ids for s in ("Street", "Court", "Room")), name
        for i in ids:
            for space in ("Street", "Court"):
                assert np.array_equal(bank[name+space+i][:n], bank[name+i][:n]), (name, i, "changed attack")
            if name in SMALL_ARMS:
                x = bank[name+"Street"+i]
                slap = x[round(.08*RATE):round(.26*RATE)]
                roll = x[RATE:round(1.2*RATE)]
                assert .09 < np.max(abs(slap)) < .22 and 0 < np.std(roll) < .1*np.std(slap), (name, i, "street decay")
    distant = {k.removesuffix("Far") for k in families if k.endswith("Far")}
    assert {*MUZZLES, *RANGE, "Rocket", "RocketHit", "Crush"} <= distant
    for name in sorted(distant):
        assert numbers(name) == numbers(name+"Far"), (name, "unpaired distance takes")
        near = [centroid(x) for k, x in bank.items() if k.rstrip("0123456789") == name]
        far = [centroid(x) for k, x in bank.items() if k.rstrip("0123456789") == name+"Far"]
        # Independent field recordings overlap in tone. Compare their distributions.
        if name in RANGE or name in ("Rocket", "RocketHit", "Launcher", "Crush"):
            assert np.median(far) < np.median(near), name
        else:
            assert max(far) < min(near), name
        print(f"{name}: near/far mean power centroid {np.mean(near):.0f}/{np.mean(far):.0f} Hz")
    peak = max(np.max(np.abs(x)) for x in bank.values())
    print(f"{len(bank)} mono WAVs, {len(guids)} unique importers, max peak {db(peak):.2f} dBFS")
    return bank


def reports(bank):
    """A/B the source takes. Each six-second slot repeats the same phrase
    across the valley, with one common level adjustment for the whole reel."""
    score = [
        ("Rifle", [0, .4, .75]), ("Machinegun", np.arange(6)*.075),
        ("Coax", np.arange(6)*.08), ("HeavyMG", np.arange(5)*.114),
        ("Marksman", [0]), ("Sniper", [0]), ("Autocannon", [0, .25, .50]),
        ("Cannon", [0]), ("Launcher", [0]), ("MortarLaunch", [0]),
        ("RifleAK", [0, .77, .92]),
    ]
    scene = 6*len(score)
    mix = np.zeros((RATE*(scene+7), 2))
    for i, (name, events) in enumerate(score):
        for delay, suffix, gain, pan in ((0,"",1,-.18), (3,"Far",.43,.26)):
            for take, when in enumerate(events):
                x = bank[f"{name}{suffix}{take}"]
                start = round(RATE*(.23+6*i+delay+when))
                mix[start:start+len(x)] += gain*x[:,None]*np.sqrt([1-pan,1+pan])
    # Keep the isolated takes above, then audition the three audible layers
    # together. Use the same half-second level matching as BattleBus.Sound.
    def layer(name, at, gain, pan):
        x = bank[name]
        energy = np.cumsum(np.r_[0, x*x])
        window = min(len(x), RATE//2)
        peak = np.max(energy[window:]-energy[:-window])
        x = x*(.15*gain/np.sqrt(peak/window))
        start = round(at*RATE)
        mix[start:start+len(x)] += x[:, None]*np.sqrt(np.stack([1-pan, 1+pan], axis=-1))

    for i, side in enumerate((1, -1)):
        at = scene+.23+i*3
        layer(f"Sniper{i}", at, .61, -.5*side)
        u = np.clip(times(len(bank[f"SniperPass{i}"]))/.19, 0, 1)
        layer(f"SniperPass{i}", at+.025, .76, side*(-.63+1.5*u*u*(3-2*u)))
        layer(f"Thud{i}", at+.18, .21, .55*side)
    mix *= .68/np.abs(mix).max()
    BUILDS.mkdir(exist_ok=True)
    wavfile.write(BUILDS/"Reports.wav", RATE, np.round(mix*32767).astype(np.int16))


def montage(bank):
    mix = np.zeros((27*RATE, 2))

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
    # Mortars: our tube fires on the left, theirs answers from far right, a
    # round comes in and bursts on its last sample, then ours lands far off.
    add(18.9, "MortarLaunch1", .3, -.55)
    add(19.5, "MortarLaunchFar0", .12, .6)
    landing = 20.2+len(bank["MortarIncoming0"])/RATE
    add(20.2, "MortarIncoming0", .255, .5, .15, landing-20.2)
    add(landing, "MortarBlast0", .34, .15)
    add(23, "MortarBlastFar1", .1, -.6)
    peak = np.max(np.abs(mix))
    assert peak < .5, peak
    out = BUILDS/"GroundSoundscape.wav"
    out.parent.mkdir(exist_ok=True)
    wavfile.write(out, RATE, np.round(mix*32767).astype(np.int16))
    print(f"{out}: {len(mix)/RATE:g} s stereo, peak {db(peak):.2f} dBFS, RMS {db(np.sqrt(np.mean(mix**2))):.2f} dBFS")


def pack(logs):
    """Bundle only the shipped library and editor-generated sounds."""
    foley = sorted((logs/"Foley").glob("*.wav"))
    assert foley, "Run the Foley editor check first"
    credits = ROOT/"Assets"/"StreamingAssets"/"Sound credits.txt"
    archive = BUILDS/"Siltline-Audio.zip"
    with ZipFile(archive,"w",compression=ZIP_DEFLATED,compresslevel=3) as out:
        for name in ("Reports", "GroundSoundscape"):
            out.write(BUILDS/(name+".wav"), "Listen/"+name+".wav")
        for source in sorted(OUT.glob("*.wav"))+foley:
            out.write(source,source.parent.name+"/"+source.name)
        for source in sorted((*VOICES.rglob("*.ogg"), *VOICES.rglob("Lines.txt"))):
            out.write(source,source.relative_to(VOICES.parent).as_posix())
        out.write(credits,credits.name)
        out.writestr("Start here.txt", """Siltline audio

Start with the two previews in Listen. Set a comfortable volume before playing.
Reports plays each family close first, then distant three seconds later.
00 s   Friendly rifles (M4)
06 s   Machine gunners
12 s   Scouts
18 s   Sniper pair
24 s   Carrier, IFV and AFV
30 s   Tank
36 s   Anti-armor team
42 s   Mortar team
48 s   Visible opposing rifles (AK)
54 s   Sniper with passing air and impact, then mirrored

GroundSoundscape combines passing sounds, impacts, vehicles and explosions.

Sounds contains individual WAVs. Far denotes a distant perspective.
A trailing digit marks a performance. Files without digits are loops.
Foley contains movement, breathing and work sounds generated by the game.
Voices contains each army's cast, before the radio, with captions in Lines.txt.
See Sound credits.txt for the recording credits.
""")
    print(archive)


if __name__ == "__main__":
    bank = check()
    reports(bank)
    montage(bank)
    if len(sys.argv)>1:
        if len(sys.argv)!=3 or sys.argv[1]!="--pack":
            raise SystemExit("Usage: audition.py [--pack <editor logs directory>]")
        pack(Path(sys.argv[2]))
