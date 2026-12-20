"""Field radio voices. The default library uses a local open-weight speech model.

For a private performance outside Assets, use --pack takes.tsv --out LocalRadio.silt.
Each tab-separated row is speaker, phrase key, caption, source audio path relative
to the table, start seconds, end seconds. Use the in-game speaker ("Squad 01"),
"Command" or "Command@Squad 01" for an addressed order. A plain "Command"
order is a complete, unnamed take for any unit without its own recording.
Repeated keys rotate.
Set SILTLINE_RADIO_PACK to the result or put LocalRadio.silt in the game's
persistentDataPath. Keep third-party recordings outside distributable builds.

A call sign is spoken in one breath by Command and the unit's own voice.
A second, urgent field take keeps pace with a distress call. Dialogue
variants keep a long fight from sounding like a loop.

The model is Kokoro-82M (Apache-2.0), run on this machine through kokoro-onnx;
its voices are synthetic and none imitates a real person. Nothing is sent
anywhere. Set up once:

    python3 -m venv ~/.cache/siltline-voice/env
    ~/.cache/siltline-voice/env/bin/pip install kokoro-onnx soundfile scipy numpy
    # kokoro-v1.0.onnx and voices-v1.0.bin from the kokoro-onnx model-files-v1.0 release
    ~/.cache/siltline-voice/env/bin/python Art/voices.py [--model-dir ~/.cache/siltline-voice]

Writes Assets/Resources/Field/Voices/<Voice>/<line><variant>.ogg (with importer
metas) and Lines.txt, the captions (`line|variant|text`) and call signs
(`call|field voice|text|unit name`) used by SquadVoices.cs.
"""
from pathlib import Path
import argparse
import struct
import uuid

import numpy as np
import soundfile
from scipy import signal

OUT = Path(__file__).resolve().parents[1]/"Assets"/"Resources"/"Field"/"Voices"
RATE = 22050
META = """fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 22050
    compressionFormat: 1
    quality: .5
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: 1
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""

# Field voices by slot: a squad keeps one voice for the whole battle. Command
# is the signaller at the command post who speaks for the player.
FIELD = ["am_eric", "am_fenrir", "bm_fable", "am_liam", "bm_daniel", "am_michael", "bf_emma"]
COMMAND = "Command"

# Pin each first voice so roster edits don't recast the other units.
# In both English accents, eSpeak reads "Eh" as the letter A and "ef" as F.
CALLS = {
    "Squad": (0, "Squad"), "Crew": (2, "Crew"), "Excavator": (3, "Excavator"), "Medic": (4, "Medic"),
    "Carrier": (5, "Carrier"), "Gunners": (6, "Gunners"), "AT": (0, "Eh tee"), "Tank": (1, "Tank"),
    "IFV": (2, "Eye ef vee"), "AFV": (3, "Eh ef vee"), "Sniper": (4, "Sniper"), "Mortar": (6, "Mortar"),
    "Drone": (0, "Drone"), "Freight": (1, "Freight"), "Ambulance": (2, "Ambulance"),
}
NUMBERS = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
           "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen"]

# What a squad says. Urgent lines (the `!` sets) render faster.
SQUAD = {
    # Answers to the player's orders, by kind.
    "AckMove": ["Copy, moving.", "Moving now.", "On our way.", "Copy that, heading out.", "Roger, moving."],
    "AckRun": ["Copy, moving fast.", "Going, double time.", "Running now."],
    "AckHold": ["Copy, holding here.", "Holding.", "Staying put."],
    "AckBuilding": ["Copy, going into the building.", "Moving in, we'll hold it.", "Copy, taking the house."],
    "AckWork": ["Copy, starting work.", "On it.", "Getting to work now."],
    "AckTrench": ["Copy, taking the trench.", "Moving into the trench."],
    "AckFire": ["Copy, fire mission.", "Fire mission, copy. Guns up."],
    "Unable": ["Can't do that, there's no way through.", "Negative, we can't get there.", "We're stuck, no way through."],
    "InPosition": ["In position.", "We're in position.", "Set. In position.", "Here now, in position."],
    "Paused": ["Work's stopped, we're taking cover.", "Downing tools, taking cover."],
    # Contact reports; a bearing and range follow.
    "ContactMen": ["Contact! Enemy infantry.", "Got movement, enemy troops.", "Enemy foot soldiers.", "Contact, infantry."],
    "ContactArmour": ["Enemy vehicle!", "Armour, enemy armour!", "Contact, vehicle!"],
    "North": ["North."], "NorthEast": ["North east."], "East": ["To the east."], "SouthEast": ["South east."],
    "South": ["South."], "SouthWest": ["South west."], "West": ["West."], "NorthWest": ["North west."],
    "Close": ["Close!", "Right on top of us!"], "Fifty": ["About fifty metres."],
    "Hundred": ["About a hundred metres."], "Far": ["Two hundred plus, out."],
    # Under fire, by how bad it is.
    "TakingFire": ["Taking fire!", "We're taking fire!", "Shots coming in, we're under fire!", "Under fire!"],
    "Pinned": ["We're pinned down!", "Pinned! We can't move!", "Can't lift our heads, we're pinned!"],
    "Flanked": ["They're on our flank!", "Enemy on the flank!", "They're coming round the side!"],
    "Surrounded": ["We're surrounded!", "They're all around us!", "They've got us boxed in!"],
    "Swarmed": ["They're all over us!", "There's too many of them!", "We're being overrun!", "They just keep coming!"],
    "NeedHelp": ["We need help now!", "Send anyone you've got!", "We can't hold without help!"],
    "Incoming": ["Incoming!", "Mortars! Get down!", "Rounds coming in!"],
    # Casualties.
    "ManDown": ["Man down! Man down!", "I've got a casualty here!", "I need help here! Someone's hurt!", "We've got wounded!"],
    "Wounded": ["Several wounded, we need medics!", "Multiple wounded, need help with them!", "We've got a lot of hurt here!"],
    "Killed": ["We lost one.", "He's gone. We lost him.", "One of ours is dead."],
    "Losses": ["We're getting torn apart!", "Half of us are down!", "We can't take much more of this!"],
    "Hit": ["We're hit!", "Took a hit, still running.", "Hit! Hull's damaged!"],
    "Burning": ["We're hit bad, we're burning!", "We can't take another one of those!"],
    # Supplies and condition.
    "AmmoLow": ["Running low on ammo.", "We'll need ammo soon.", "Ammo's getting low."],
    "AmmoOut": ["We're nearly out of ammo!", "Last magazines! We need ammo!"],
    "Spent": ["My lot are spent, we need a rest.", "We're exhausted out here."],
    "FallBack": ["Falling back!", "We're pulling back!", "Moving back, moving back!"],
    "Quiet": ["They've pulled back. All quiet.", "Firing's stopped.", "Contact's broken off, we're okay."],
    "Home": ["All home, safe.", "Everyone's back."],
    "Back": ["Back on the net.", "We're back with you, how do you read?"],
    # Answers to another squad's call.
    "Engaged": ["We're in it too, can't help!", "Our hands are full here!", "Negative, we're in contact ourselves!"],
    "SeeThem": ["We see them too.", "Got eyes on them as well.", "We can see them from here."],
    "Near": ["We're close, hang in there!", "Not far from you, hold on!"],
    "Distant": ["We're a long way off. Hang on.", "Too far out to help, sorry."],
    "Steady": ["Hang in there!", "Keep your heads down!", "Stay with it!"],
    "MedicHere": ["We hear you. Get them into cover.", "Copy. Stay with them.", "Hang on, we hear you!", "Got it. Stay on the line."],
    "Gone": ["They're gone! We lost them!", "Did you see that? They're gone!"],
}

# What the command post says for the player.
CHIEF = {
    # Orders, after the call sign.
    "OrderMove": ["let's move.", "move up.", "get moving."],
    "OrderRun": ["pick it up!", "come on, hurry!"],
    "OrderHold": ["hold where you are.", "stop right there."],
    "OrderBuilding": ["get into that building and hold it.", "take the house and hold it."],
    "OrderWork": ["go ahead and start.", "get to work."],
    "OrderTrench": ["occupy the trench.", "get in that trench."],
    "OrderFire": ["fire mission, stand by.", "fire mission, target follows."],
    # Answers to a squad.
    "Copy": ["Copy.", "Understood.", "Copy that."],
    "CopyUrgent": ["I'm here! I can hear you!", "Keep talking to me!", "I hear you. Stay with me!"],
    "CopyWounded": ["Okay, I'm listening.", "I hear you. Stay with them."],
    "CopyContact": ["Copy contact.", "Copy, marking it."],
    "CopyIncoming": ["Copy incoming, stay down."],
    "WellDone": ["Good work. Stay sharp.", "Copy. Stay alert."],
    "Check": ["you still there?", "can you hear me?", "come on, talk to me!"],
    "Lost": ["Nothing. We've lost them.", "Still no answer."],
}

URGENT = {"ContactMen", "ContactArmour", "Close", "TakingFire", "Pinned", "Flanked", "Surrounded", "Swarmed",
          "NeedHelp", "Incoming", "ManDown", "Wounded", "Losses", "Hit", "Burning", "AmmoOut", "FallBack",
          "Engaged", "Near", "Steady", "Gone", "CopyUrgent", "Check"}
# Desperate lines: faster still.
DESPERATE = {"Swarmed", "Surrounded", "Losses", "Burning", "NeedHelp", "ManDown", "Pinned"}


def speed(line, variant):
    if line.startswith("Number"):
        return 1.24
    base = 1.32 if line in DESPERATE else 1.2 if line in URGENT else 1.04
    return base+(variant % 3)*.03


def trim(x, sr):
    """Cut the model's padding to a short natural gap and level the take."""
    env = np.abs(signal.hilbert(x))
    env = signal.sosfiltfilt(signal.butter(2, 30, "low", fs=sr, output="sos"), env)
    voiced = np.flatnonzero(env > env.max()*.04)
    start, end = max(0, voiced[0]-int(.02*sr)), min(len(x), voiced[-1]+int(.06*sr))
    x = x[start:end]
    edge = int(.008*sr)
    x[:edge] *= np.linspace(0, 1, edge)
    x[-edge:] *= np.linspace(1, 0, edge)
    rms = np.sqrt(np.mean(x[np.abs(x) > .01]**2)) if np.any(np.abs(x) > .01) else 1
    return np.clip(x*(.16/rms), -.97, .97)


def render(model, voice, text, rate):
    lang = "en-gb" if voice.startswith("b") else "en-us"
    if voice == COMMAND:
        # Keep the same vocal identity from the first syllable to the reply.
        voice = .6*model.get_voice_style("am_puck") + .4*model.get_voice_style("am_michael")
    samples, sr = model.create(text, voice=voice, speed=rate, lang=lang)
    x = trim(np.asarray(samples, dtype=np.float64), sr)
    return signal.resample_poly(x, RATE, sr)


def write(path, x, pronunciation=""):
    path.parent.mkdir(parents=True, exist_ok=True)
    with soundfile.SoundFile(path, "w", RATE, channels=1, format="OGG", subtype="VORBIS") as take:
        if pronunciation:
            take.comment = pronunciation
        take.write(np.clip(x, -1, 1).astype(np.float32))
    meta = path.with_name(path.name+".meta")
    if not meta.exists():
        # A stable importer per clip: decompressed on load, because the game
        # mixes a call's clips into one transmission before it plays.
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "siltline-voice/"+path.parent.name+"/"+path.name).hex
        meta.write_text(META.format(guid=guid))


def folder_meta(path, kind="DefaultImporter", extra=""):
    meta = path.with_name(path.name+".meta")
    if not meta.exists():
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "siltline-voice/"+str(path.relative_to(OUT.parent))).hex
        meta.write_text(f"fileFormatVersion: 2\nguid: {guid}\n{extra}{kind}:\n  externalObjects: {{}}\n"
                        "  userData:\n  assetBundleName:\n  assetBundleVariant:\n")


def pack(table, target):
    if not target or OUT.parents[2] in target.resolve().parents:
        raise ValueError("choose --out outside Assets")
    chunks = [b"SLR1"]
    current = None
    for row in table.read_text().splitlines():
        speaker, key, caption, source, start, end = row.split("\t")
        if key not in (CHIEF if speaker.startswith("Command") else SQUAD):
            raise ValueError(f"unknown line for {speaker}: {key}")
        if source != current:
            audio, rate = soundfile.read(table.parent/source, always_2d=True)
            current = source
        a, b = round(float(start)*rate), round(float(end)*rate)
        if not 0 <= a < b <= len(audio) or b-a > 6*rate:
            raise ValueError(f"invalid cut: {source} {start}-{end}")
        take = trim(audio[a:b].mean(axis=1), rate)
        pcm = np.rint(np.clip(signal.resample_poly(take, RATE, rate), -1, 1)*32767).astype("<i2")
        header = f"{speaker}\t{key}\t{caption}".encode("ascii")
        if not caption or "[" in caption or "]" in caption or len(header)>512 or len(pcm)<RATE//10:
            raise ValueError(f"invalid recording: {speaker} {key}")
        chunks.append(struct.pack("<HI", len(header), len(pcm))+header+pcm.tobytes())
    target.write_bytes(b"".join(chunks))
    print(len(chunks)-1, "radio takes written to", target)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=Path.home()/".cache"/"siltline-voice")
    parser.add_argument("--changes-only", action="store_true", help="reuse unchanged dialogue clips")
    parser.add_argument("--refresh-command", action="store_true", help="also recast unchanged Command lines and names")
    parser.add_argument("--pack", type=Path, help="import a table of whole spoken lines")
    parser.add_argument("--out", type=Path, help="private output file for --pack")
    options = parser.parse_args()
    if options.pack:
        return pack(options.pack, options.out)
    from kokoro_onnx import Kokoro
    model = Kokoro(str(options.model_dir/"kokoro-v1.0.onnx"), str(options.model_dir/"voices-v1.0.bin"))
    table = OUT/"Lines.txt"
    previous_text = table.read_text() if table.exists() else ""
    previous = set(previous_text.splitlines()) if options.changes_only else set()
    written = set()
    captions = []
    def needs_take(path, row, pronunciation=None):
        if ((options.refresh_command and path.parent.name == COMMAND)
                or "|".join(map(str, row)) not in previous or not path.exists()):
            return True
        if pronunciation is None:
            return False
        # Lines.txt carries the displayed name. The Vorbis comment records
        # a spoken override, empty when the name is read as written.
        with soundfile.SoundFile(path) as take:
            return take.comment != pronunciation
    # Adjacent squads get different voices. Only Command and the speaker
    # need these takes. The comma cues the voice to keep speaking.
    for name, (first, pronunciation) in CALLS.items():
        for number, word in enumerate(["", *NUMBERS[1:]]):
            unit = f"{name} {number:02}" if number else name
            key = "Call"+unit.replace(" ", "")
            slot = (first+max(0, number-1)) % len(FIELD)
            caption = (name+" "+word.capitalize()).strip()
            row = (key, slot, caption, unit)
            captions.append(row)
            text = (pronunciation+" "+word).strip()+","
            override = text if pronunciation != name else ""
            for folder, voice, variant, rate in (("Command", COMMAND, 0, 1.16),
                    (f"Field{slot}", FIELD[slot], 0, 1.16), (f"Field{slot}", FIELD[slot], 1, 1.36)):
                path = OUT/folder/f"{key}{variant}.ogg"
                if needs_take(path, row, override):
                    write(path, render(model, voice, text, rate), override)
                written.add(path)
        print(name, "call signs")
    # Longer serials start with a connected name and first digit, then
    # individual digits in the same voice, e.g. "Squad Two" + "Zero".
    digits = {f"Number{n}": [word.capitalize()] for n, word in enumerate(NUMBERS[:10])}
    for slot, voice in enumerate(FIELD+[COMMAND]):
        folder = OUT/("Command" if voice == COMMAND else f"Field{slot}")
        lines = {**digits, **(CHIEF if voice == COMMAND else SQUAD)}
        for line, variants in lines.items():
            for n, text in enumerate(variants):
                path = folder/f"{line}{n}.ogg"
                if needs_take(path, (line, n, text)):
                    write(path, render(model, voice, text, speed(line, n)))
                written.add(path)
                if (line, n, text) not in captions:
                    captions.append((line, n, text))
        print(folder.name, voice, sum(len(v) for v in lines.values()), "clips")
    # Lines that are no longer spoken leave with their importers.
    for old in OUT.glob("*/*.ogg"):
        if old not in written:
            old.unlink()
            old.with_name(old.name+".meta").unlink(missing_ok=True)
    folder_meta(OUT, "folderAsset: yes\nDefaultImporter")
    for folder in OUT.iterdir():
        if folder.is_dir():
            folder_meta(folder, "folderAsset: yes\nDefaultImporter")
    contents = "".join("|".join(map(str, row))+"\n" for row in captions)
    if contents != previous_text:
        table.write_text(contents)
    folder_meta(table, "TextScriptImporter")


if __name__ == "__main__":
    main()
