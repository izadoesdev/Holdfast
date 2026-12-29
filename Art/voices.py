"""The company net, from the script to the recordings the game plays.

    voices.py list                  write each army's Lines.txt from the recordings in the bank
    voices.py list --planned OUT    the same as OUT/<Army>.txt, with the recordings still to be made
    voices.py jobs OUT.jsonl [--log NET.jsonl ...] [--army US ...] [--takes 1]
                                    what is still to be performed, the calls heard most in these matches first
    voices.py perform OUT.jsonl [--server http://127.0.0.1:8090]
                                    have the speech model perform it
    voices.py bank TAKES --ears WHISPER --prints WESPEAKER.onnx --radio 'dotnet exec OnAir.dll'
                                    listen to finished takes on the game's own radio, keep the best of each
                                    and put it in the bank

Art/radio_script.tsv has every line, how it is acted and which men record it (of
a team's name: which teams, or all). Art/radio_words.tsv has the names, places,
bearings and distances as each army says them, Art/radio_cast.tsv the men.
docs/RADIO.md says why the words are what they are.

A recording is one breath: man/Key<variant>_<burst>[_<values>].ogg, for example
SquadA/TakingFire13_0_NE.ogg. SquadVoices.cs offers a line only if its man has
recorded every burst of it with those values. The planned list has a guess at the
length of what is still to be recorded, so a dry run of a match already keeps the
time and picks the lines of the real one.

The men are invented: ZONOS3-Small (Apache-2.0) designed each from a written
description, and none is a recording or an imitation of a real person.
"""
from collections import Counter, defaultdict
from functools import cache
from itertools import groupby, product
from pathlib import Path
import argparse
import csv
import json
import re
import subprocess
import tempfile
import uuid

ROOT = Path(__file__).resolve().parents[1]
VOICES = ROOT/"Assets"/"Resources"/"Field"/"Voices"
CLIPS = ROOT/"Art"/"radio_cast"
ARMIES = {"US": "Union", "RU": "Frontier", "CN": "China", "FT": "FreeTowns"}
SLOT = re.compile(r"\{(\w+)(?::(\w+))?\}")
VALUES = {"dir": "N NE E SE S SW W NW".split(), "range": "50 100 150 200 250".split(), "count": "2 3 4 5 6".split(),
          "target": "infantry tank armour truck".split()}
# The highest number a team of each kind is likely to carry in a match.
NUMBERS = defaultdict(lambda: 2, Squad=9, Rifles=9, Volunteers=9, Gunners=4, Townguard=4, AT=5, ATteam=5, Truck=7,
                      **dict.fromkeys(("Abrams", "Bradley", "T-90M", "BMP-3", "Type99", "ZBL-08", "T-62", "MT-LB"), 4))
# Whose man answers to which name, as in SquadVoices.Post. Everyone else on foot borrows a squad's.
POSTS = {"Gunner": {"Gunners", "Townguard"}, "Medic": {"Medic", "Aid", "Rescuecrew", "Ambulance"},
         "Tank": {"Abrams", "T-90M", "Type99", "T-62"}, "Truck": {"Truck", "Bus", "Digger"},
         "Vehicle": {"Bradley", "MaxxPro", "MortarTrack", "HIMARS", "BMP-3", "Typhoon", "Gvozdika", "Grad", "TOS",
                     "ZBL-08", "Mengshi", "MortarAPC", "GunTruck", "MissileAPC", "MT-LB", "Technical", "RocketTruck", "SPG-9"},
         "Pilot": {"Apache", "BlackHawk", "Ka-52", "Mi-8", "Z-10", "Z-8", "Gazelle", "Huey"},
         "Special": {"SEALs", "Spetsnaz", "SeaDragons", "Raiders"}}


def table(name):
    with open(ROOT/"Art"/f"{name}.tsv", encoding="utf-8", newline="") as file:
        return list(csv.DictReader(file, delimiter="\t", quoting=csv.QUOTE_NONE))


def in_use():
    """The keys the game can ask for: named in its source, or a report's own name."""
    source = (ROOT/"Assets"/"Scripts"/"View"/"SquadVoices.cs").read_text(encoding="utf-8")
    reports = (ROOT/"Assets"/"Scripts"/"Simulation"/"RadioNet.cs").read_text(encoding="utf-8")
    says, tasks = (re.findall(r"\w+", re.search(rf"enum {kind} : byte\s*\{{(.*?)\}}", reports, re.S)[1]) for kind in ("Say", "Tasking"))
    return set(re.findall(r'"(\w+)"', source)) | set(says) | {"Ack"+task for task in tasks}


SCRIPT, WORDS, CAST = table("radio_script"), table("radio_words"), table("radio_cast")
SPOKEN = {(w["voice"], w["slot"], w["value"], w["form"]): w["spoken"] for w in WORDS}


def named(burst):
    return burst.startswith("{unit}")


def bursts(line, column="parts"):
    """A name is a recording of its own, since every team answers to one. All
    the rest of a line is performed in one go, breaths included."""
    joined = []
    for part in (part.strip() for part in line[column].split("|")):
        if joined and not named(part) and not named(joined[-1]):
            joined[-1] += " | "+part
        else:
            joined.append(part)
    return joined


def slots(burst):
    return list(dict.fromkeys(slot for slot, _ in SLOT.findall(burst)))


def places():
    return [w["value"] for w in WORDS if w["voice"] == "US" and w["slot"] == "place" and w["value"] != "Base"]


def teams(army, desk):
    """Each team's name and the man who answers to it, or headquarters, which calls them all."""
    men = defaultdict(list)
    for man in CAST:
        if man["army"] == army:
            men[man["post"]].append(man["man"])
    for kind in (w["value"] for w in WORDS if w["voice"] == army and w["slot"] == "unit"):
        its = men["Command" if desk else next((post for post, kinds in POSTS.items() if kind in kinds), "Squad")]
        # Until an army has a pilot or a raider of its own, only headquarters says their names.
        for number in range(1, NUMBERS[kind]+1 if its else 1):
            yield its[(number-1) % len(its)], f"{kind}{number:02}"


def plan(army):
    """Every recording the army's men are to make: (man, line, burst, values)."""
    used, voices = in_use(), {man["man"]: man["voice"] for man in CAST if man["army"] == army}
    for line in SCRIPT:
        if line["army"] != army or line["key"] not in used:
            continue
        who = line["men"].split()
        if line["key"] == "Name":
            for man, team in teams(army, line["state"].startswith("command")):
                # A Rebel says it the way his country would.
                if (not who or team in who) and (army != "FT" or voices[man] == line["source"]):
                    yield man, line, 0, (team,)
            continue
        for man in who:
            if army == "FT" and voices[man] != line["source"]:
                raise SystemExit(f"{man} is not from where {line['key']} {line['variant']} was written")
            for burst, part in enumerate(bursts(line)):
                if not named(part):
                    for values in product(*(VALUES.get(slot) or places() for slot in slots(part))):
                        yield man, line, burst, values


def name_of(man, line, burst, values):
    return f"{man}/{line['key']}{line['variant']}_{burst}"+"".join("_"+value for value in values)


def say(voice, burst, values, marked=False):
    """The words as that army or that man's country says them, with the slots filled. marked: with the marks that say how a word is read, a + before
    a stressed Russian vowel and pinyin in brackets after a Chinese character."""
    filled = dict(zip(slots(burst), values))

    def spoken(slot, value, form=""):
        # In plain English the Rebels have names of their own, the rest is everybody's.
        return SPOKEN.get((voice, slot, value, form)) or SPOKEN["US", slot, value, form]

    def word(match):
        slot, form = match[1], match[2] or ""
        value = filled[slot]
        if slot != "unit":
            return spoken(slot, value, form)
        return spoken("unit", value[:-2]).replace("{n}", spoken("number", str(int(value[-2:]))))
    text = SLOT.sub(word, burst)
    if marked:
        return text
    # Title, because Georgian has no capital at the start of a sentence.
    return re.sub(r"(^|[.!?]\s+)([^\W\d_])", lambda m: m[1]+m[2].title(), re.sub(r"\+|\[\w+\]", "", text))


def guess(text):
    """Seconds, give or take, until there is a recording."""
    han = len(re.findall(r"[\u4e00-\u9fff]", text))
    return round(.3+(han*.19 if han else len(text)*.062), 2)


# How far each mood takes a man from his ordinary voice (0), in semitones, and how it
# is played. The steps are what was measured in others: 1 for a heavy load of work
# (military pilots, Huttunen 2011), 1.7 out of breath after a run (Trouvain & Truong
# 2015), 4.3 when danger comes in sight (a pilot at the first incident), 7.7 when his
# life is at stake (median of seven emergencies) and 10 in his last moments (Van
# Puyvelde 2018, Table 5). Which mood belongs to which step is our own judgement.
# One man reaches it when he is told to shout and overshoots, another when he is told
# how afraid he is, so a shout is played both ways. He always speaks from his clip of
# a quiet day: from a shouted one he becomes somebody else and loses his words on the
# radio.
MOODS = {
    "calm": (0, "low, relaxed, an ordinary day's voice"),
    "relief": (0, "drained, letting out a long shaky breath"),
    "tired": (0, "worn out, slow, little voice left"),
    "grief": (0, "barely above a whisper, throat tight"),
    "command": (0, "quiet authority, unhurried"),
    "command_urgent": (1, "deep raised voice, sharp, controlled"),
    "moving": (1, "walking under a heavy load, breath a little short, voice easy"),
    "driving": (1, "voice raised over a loud engine, jolted by the road"),
    "running": (1.7, "running in heavy gear, low voice, hard breathing between the words"),
    "contact": (4.3, "shouting over gunfire, strained and high, urgent", "alarmed, urgent, voice jumps up high, talking much too fast"),
    "pinned": (7.7, "shouting in terror, strained and high, short of breath", "terrified, voice high and thin, panting"),
    "hit": (7.7, "shouting in panic, strained and high, voice cracking, short of breath", "in panic, voice jumps up high and cracks, panting, words tumbling out"),
    "desperate": (10, "screaming in terror, voice breaking, out of breath", "in blind panic, voice high, breaking and hoarse, panting, words tumbling out"),
}
HOW = "{who} on his headset {where}. Real, unscripted, imperfect speech: uneven rhythm, audible breaths{extra}. " \
      "Not an actor and not a narrator. Close headset microphone, dry, no music, no gunfire, no other sounds."
ACCENT = "{} who speaks broken English with a very heavy {} accent, {}hard stress on every word,"
WHO = {
    "US": ("A man", ""), "RU": ("A man", ""),
    "CN": ("A Chinese soldier, speaking standard Mandarin,", ", every syllable long and open with full, clear tones"),
    "GE": (ACCENT.format("A Georgian villager", "Georgian", "rolled R, V instead of W, "), ""),
    "RS": (ACCENT.format("A Serbian militiaman", "Serbian", "rolled R, V instead of W, "), ""),
    "TR": (ACCENT.format("A Turkish villager", "Turkish", "rolled R, V instead of W, "), ""),
    "DE": (ACCENT.format("A German volunteer", "German", "V instead of W, S and Z instead of TH, "), ""),
}


def calm(man, done):
    """The quiet clip a man's voice is taken from, as the speech server reads it, and the words in it."""
    import soundfile
    wav = Path(done)/"cast"/f"{man['clip']}.wav"
    if not wav.exists():
        wav.parent.mkdir(parents=True, exist_ok=True)
        soundfile.write(wav, *soundfile.read(CLIPS/f"{man['clip']}.flac", dtype="int16"))
    return wav, SPOKEN[man["voice"], "clip", "", ""]


def jobs(out, logs, armies, takes, done):
    """One line of JSON for each take to perform: the warning of shells first, then
    what the net says most in the logged matches, so that a bank can be used before
    it is complete. A man's takes stay together, because the model holds on to his
    clip between them."""
    asked = Counter(file for log in logs for row in map(json.loads, open(log, encoding="utf-8")) for file in row.get("files", ()))
    rows = []
    for army in armies:
        cast = {man["man"]: man for man in CAST if man["army"] == army}
        have = recorded(VOICES/ARMIES[army]) if (VOICES/ARMIES[army]).exists() else {}
        for man, line, burst, values in plan(army):
            clip = name_of(man, line, burst, values)
            if clip in have:
                continue
            step, *ways = MOODS[line["state"]]
            voice = cast[man]["voice"]
            meant = plain = say(army, bursts(line)[burst], values)
            own = line["spoken"] and say(voice, bursts(line, "spoken")[burst], values)
            if army == "FT":
                # The caption is plain English. What a Rebel says his own way may sound like anything.
                caption = words_of(say(army, bursts(line, "english" if line["english"] else "parts")[burst], values), "en")
                meant = " ".join(word if word in caption else "_" for word in words_of(plain, "en"))
            who, extra = WHO[voice]
            ref, ref_text = calm(cast[man], done)
            # Spelled as at home, a Rebel's English has the strongest accent but may lose words, so half his takes are spelled as in English.
            tries = [(way, text) for way in ways for text in ([own, plain] if own and army == "FT" else [own or plain])]
            tries = tries[::3]+tries[1:3]  # The first two takes have nothing in common.
            # Shouting goes wrong more often than talking.
            for take in range(1, takes+1+(step > 2)):
                mood, text = tries[(take-1) % len(tries)]
                if take > len(tries):  # The same words held in: a shout can leave the man, and his vowels, behind.
                    text = text.replace("!", ".").replace("！", "。")
                rows.append((line["key"] != "Incoming", -asked[clip].bit_length(), man, clip, take, {
                    "out": f"{done}/{army}/{clip}~{take}.wav", "text": f"[{mood}. {line['acting'].rstrip('.')}] {text}", "say": meant,
                    "instruction": HOW.format(who=who, where="in a real firefight" if step else "between fights", extra=extra),
                    "seed": take, "ref": str(ref), "ref_text": ref_text, "options": {"max_tokens": int(15*(2+1.8*guess(text)))}}))
    rows.sort(key=lambda row: row[:-1])
    Path(out).write_text("".join(json.dumps(row[-1], ensure_ascii=False)+"\n" for row in rows), encoding="utf-8")
    print(f"{len(rows)} takes to perform")


def perform(list_, server, model):
    """Has a ZONOS3-Small server, such as audio.cpp's, speak every job. What is there
    already with the same words stays, so a run that was stopped carries on."""
    from urllib.request import Request, urlopen
    for job in map(json.loads, open(list_, encoding="utf-8")):
        out = Path(job["out"])
        if out.exists() and json.loads(out.with_suffix(".json").read_text(encoding="utf-8"))["text"] == job["text"]:
            continue
        out.parent.mkdir(parents=True, exist_ok=True)
        order = {"model": model, "input": job["text"], "seed": job["seed"], "response_format": "wav", "voice_ref": str(Path(job["ref"]).resolve()),
                 "reference_text": job["ref_text"], "options": {**job["options"], "instruction": job["instruction"]}}
        with urlopen(Request(server+"/v1/audio/speech", json.dumps(order).encode(), {"Content-Type": "application/json"}), timeout=600) as answer:
            sound = answer.read()
        out.with_suffix(".json").write_text(json.dumps(job, ensure_ascii=False), encoding="utf-8")
        out.with_suffix(".part").write_bytes(sound)
        out.with_suffix(".part").rename(out)
        print(out, flush=True)


# One sound, two spellings. The radio keeps little of an s, so one at the end of a word is no matter.
ALIKE = {"won": "one", "for": "four", "a t": "at", "m t": "mt", "s p g": "spg", "k i a": "kia", "c mon": "come on", "da(mm|mn)it": "damn it", "comb?": "comm", "ok": "okay", "no": "know", "hear": "here", "armou?r(ed)?": r"armor\1", "too?": "two", "track": "truck", "marksman": "marksmen", "j s": "js", r"(\w\w+in)": r"\1g", "eastgate": "east gate", "blackhawk": "black hawk", "wale": "well",
         "hold in": "holding", "pin down": "pinned down", "hundred (and )?fifty": "fifty",
         # Small words a foreigner leaves out, and a listener puts back in: "Is west" comes back as "It's west", and "one fifty" as "150 meters".
         "(an?|the|am|is|are|m|re|it|he|that|their|there|they|met(er|re))": ""}


def han(number):
    """A number below a thousand as a Chinese reads it."""
    ones = "零一二三四五六七八九"
    hundreds, tens, one = number//100 % 10, number//10 % 10, number % 10
    return (ones[hundreds]+"百" if hundreds else "")+("" if number < 10 or not (tens or one) else "零" if not tens else "十" if number < 20 else ones[tens]+"十")+(ones[one] if one or not number else "")


def words_of(text, language):
    """What counts as a word. An uh does not, nor how a sound, a stammer or a compass point is spelled."""
    text = re.sub(r"\[[^\]]*\]|\b(uh|um|m?hm+|mm+|э+|эм|м+)\b|[嗯呃]", " ", text.lower())
    text = re.sub(r"\b(north|south)[ -](?=east|west)", r"\1", text)
    text = re.sub(r"\b(\w{2,}) +(?=\1\w)", "", re.sub(r"[^\w\s]+", " ", text))
    if language == "zh":
        from opencc import OpenCC
        from pypinyin import lazy_pinyin
        # Chinese has many words for one sound, and a listener who does not know the scene writes down any of them.
        text = re.sub(r"\d+", lambda m: han(int(m[0])), OpenCC("t2s").convert(text)).replace("两", "二")
        return lazy_pinyin(re.sub(r"\s", "", text))
    from num2words import num2words
    text = re.sub(r"\d+", lambda m: f" {num2words(int(m[0]), lang=language)} ", text.replace("ё", "е")).replace("-", " ")
    if language == "ru":
        # Unstressed vowels run together, a consonant loses its voice, and a preposition of one letter is part of the next word.
        text = re.sub(r"\b([свк]) +", r"\1", text.replace("бх", "беха"))
        return re.sub(r"(.)\1+", r"\1", text.translate(str.maketrans("оеэяыйюбвгджз", "аиииииупфктшс", "ьъ"))).split()
    if language == "en":
        text = re.sub(r"\b(\w\w+?) ?s+\b", r"\1", text)
        for spelled, word in ALIKE.items():
            text = re.sub(rf"\b{spelled}\b", word, text)
    return text.split()


def mistakes(heard, meant):
    """Words lost, added or changed. An underscore in what was meant stands for up to three of any."""
    row = list(range(len(heard)+1))
    for word in meant:
        if word == "_":
            row = [min(row[max(0, j-3):j+1]) for j in range(len(row))]
            continue
        last, row[0] = row[0], row[0]+1
        for j, other in enumerate(heard, 1):
            last, row[j] = row[j], min(row[j]+1, row[j-1]+1, last+(word != other))
    return row[-1]


def found(word, text):
    """Where a word is in a row of sounds: three in four of its letters are enough."""
    off = len(word)//4
    return [(i, j) for i in range(len(text)) for j in range(max(i+1, i+len(word)-off), min(len(text), i+len(word)+off)+1) if mistakes(text[i:j], word) <= off]


def misheard(heard, meant):
    """Mistakes by ear, for one who writes "podognyom" for "pod ognyom" and "91" for "ninetieth, one", wherever he leaves a
    space. Four letters too many are a word added."""
    text = "".join(heard)
    row = [j/4 for j in range(len(text)+1)]
    for word in meant:
        last, row = row, [cost+1 for cost in row]
        for i, j in found(word, text):
            row[j] = min(row[j], last[i])
        for j in range(1, len(row)):
            row[j] = min(row[j], row[j-1]+1/4)
    return row[-1]


@cache
def news(army):
    """The words a call is made for: which side, how far, how many. A listener can guess the rest."""
    language, rest = LANGUAGES[army], {"en": "meters", "ru": "на метров", "zh": "米边正个"}
    told = [w["spoken"].replace("+", "") for w in WORDS if w["voice"] == ("US" if army == "FT" else army) and w["slot"] in ("dir", "range", "count")]
    return {word for spoken in told for word in words_of(spoken, language)}-set(words_of(rest[language], language))


def understood(heard, meant, army):
    """How much of a line a listener got. Without its news a call is half of one at best."""
    if LANGUAGES[army] == "ru":
        wrong, got = misheard(heard, meant), lambda word: found(word, "".join(heard))
    else:
        wrong, got = mistakes(heard, meant), lambda word: word in heard
    return min(max(0, 1-wrong/max(1, len(meant)-meant.count("_"))), 1 if all(map(got, news(army).intersection(meant))) else .5)


class Readings:
    """Hears a word read the wrong way, which no spelling shows: a Russian one stressed on another syllable, where
    an unstressed o sounds like a and ya or ye like i, and a Chinese character with another of its readings. The
    line read that way is another row of sounds, and a recording fits one of the two better. A sound is the set of
    symbols a phoneme recogniser may write for it, and whether fast speech may drop it."""
    A, O, E, I, U = (set(sounds.split()) for sounds in ("a aː ɑ ɑː ʌ ɐ ə æ aɪ ɜː ɚ", "o oː ɔ ɔː oɪ oʊ ɒ", "e eː ɛ ɛː eɪ æ", "i iː ɪ y ɨ ᵻ iə", "u uː ʊ ʉ"))
    CONSONANTS = {letter: set(sounds.split()) for letter, sounds in {
        "б": "b bʲ p pʲ", "в": "v vʲ f fʲ w", "г": "ɡ ɡʲ k v x", "д": "d dʲ t tʲ dʒ", "ж": "ʒ ʃ ʐ ʂ", "з": "z zʲ s sʲ", "й": "j ɪ i aɪ oɪ", "к": "k kʲ ɡ kh",
        "л": "l lʲ ɭ ʎ", "м": "m mʲ", "н": "n nʲ ɲ ŋ", "п": "p pʲ b ph", "р": "r rʲ ɾ ɹ ʁ", "с": "s sʲ z ʃ", "т": "t tʲ d dʲ th ts", "ф": "f fʲ v", "х": "x h ç χ",
        "ц": "ts s dz", "ч": "tʃ tɕ ʃ", "ш": "ʃ ʂ s", "щ": "ʃ ɕ ɕː tʃ",
        "b": "p b", "p": "ph pʰ p", "m": "m", "f": "f", "d": "t d", "t": "th tʰ t", "n": "n", "l": "l", "g": "k ɡ", "k": "kh kʰ k x", "h": "x h χ", "j": "tɕ dʑ",
        "q": "tɕh tɕ", "x": "ɕ s. ʃ", "zh": "ts. ts tɕ", "ch": "ts.h tsh tʃ ts. s.", "sh": "s. ʃ s", "r": "ʐ ʒ ɻ ɹ", "z": "ts dz", "c": "tsh ts s", "s": "s"}.items()}
    VOWELS = "аеёиоуыэюя"
    # A Chinese final as the sounds it is made of. The recogniser puts a tone after a vowel, which says little, so any will do.
    FINALS = {final: sounds.split() for final, sounds in {
        "a": "A", "o": "O", "e": "E", "ai": "AI", "ei": "EI", "ao": "AO", "ou": "OU", "an": "A N", "en": "E N", "ang": "A N", "eng": "E N", "ong": "ONG", "er": "ER", "i": "I", "ia": "j A",
        "ie": "IE", "iao": "j AO", "iu": "j OU", "ian": "IE N", "in": "I N", "iang": "j A N", "ing": "I N", "iong": "j ONG", "u": "U", "ua": "w A", "uo": "w O", "uai": "w AI", "ui": "w EI",
        "uan": "w A N", "un": "w E N", "uang": "w A N", "v": "Y", "ve": "Y IE", "van": "Y A N", "vn": "Y N"}.items()}
    PARTS = {"A": "a a. ɑ ɐ ʌ æ iɑ ua yæ", "O": "o uo ɔ u", "E": "ə o ɯ", "AI": "ai aɪ uai", "EI": "ei eɪ iɛ e ɛ uei", "AO": "ɑu au aʊ iɑ", "OU": "ou oʊ u iou", "ONG": "onɡ o u", "ER": "ər ə ɑ ɚ a", "I": "i i. y",
             "IE": "iɛ yɛ ɛ e", "U": "u o", "Y": "y yu i j", "N": "n ŋ", "j": "j i", "w": "w u"}

    def __init__(self, folder, threads):
        import onnxruntime
        options = onnxruntime.SessionOptions()
        options.intra_op_num_threads = threads
        self.model = onnxruntime.InferenceSession(Path(folder)/"model.onnx", options, providers=["CPUExecutionProvider"])
        self.symbols = json.loads((Path(folder)/"vocab.json").read_text(encoding="utf-8"))
        self.parts = {part: {symbol for symbol in self.symbols if re.sub("(?<=.)[1-5ɜː]$", "", symbol) in some.split()} for part, some in self.PARTS.items()}

    # What gives an American away in any word he says, and what others put in its place.
    NATIVE, FOREIGN = (set(sounds.split()) for sounds in ("θ ð ɹ ɚ ɜː ʌ oʊ ə ᵻ ɐ ɑː ɾ æ", "r rʲ ʁ a aː e eː o oː u ɔ v x ts y ɨ"))

    def sounds(self, sound):
        """What a recogniser makes of a recording: for each fiftieth of a second how likely every symbol is."""
        import numpy as np
        heard = self.model.run(None, {"sound": ((sound-sound.mean())/(sound.std()+1e-7))[None]})[0][0].astype(float)
        return heard-np.logaddexp.reduce(heard, axis=1, keepdims=True)

    def native(self, sound):
        """How American a man's English is: .9 for the U.S. cast, .1 for a Serb who learned it from films."""
        said = [key for key, _ in groupby(self.sounds(sound).argmax(1))]
        names = {i: symbol for symbol, i in self.symbols.items()}
        native, foreign = (sum(names[key] in some for key in said) for some in (self.NATIVE, self.FOREIGN))
        return native/max(1, native+foreign)

    def stressed(self, word, on):
        """Each sound of a Russian word with the stress on its on-th vowel."""
        row, vowel = [], 0
        for i, letter in enumerate(word):
            if letter not in self.VOWELS:
                if letter not in "ъь" and word[i-1:i] != letter:
                    row.append((self.CONSONANTS["в" if word.endswith(("ого", "его")) and i == len(word)-2 else letter], letter in "вйдтл"))
                continue
            strong, last, vowel = vowel == on, i == len(word)-1, vowel+1
            if letter in "еёюя" and (i == 0 or word[i-1] in self.VOWELS+"ъь"):
                row.append((self.CONSONANTS["й"], True))
            weak = self.I | self.E | (self.A if last else set())
            row.append(({"а": self.A, "о": self.O if strong else self.A, "я": self.A if strong else weak, "е": self.E if strong else weak, "ё": self.O | self.E,
                         "и": self.I | {"e"}, "ы": self.I | {"e"}, "э": self.E if strong else weak}.get(letter, self.U), False))
        return row

    def syllable(self, pinyin):
        """Each sound of a Chinese syllable, and none of an uh."""
        pinyin = re.sub(r"\d", "", pinyin).replace("ü", "v")
        initial, final = re.fullmatch(r"([zcs]h|[bpmfdtnlgkhjqxrzcs]|)(.+)", pinyin).groups()
        if initial in ("j", "q", "x"):
            final = re.sub("^u", "v", final)
        # A y or a w only says that a syllable starts with its glide.
        final = {"yi": "i", "yin": "in", "ying": "ing", "you": "iu", "wu": "u", "wei": "ui", "wen": "un", "yu": "v", "yue": "ve", "yuan": "van", "yun": "vn"}.get(final) or \
            re.sub("^w", "u", re.sub("^y", "i", final))
        return ([(self.CONSONANTS[initial], False)] if initial else [])+[(self.parts[part], part in "jwN") for part in self.FINALS[final]] if final in self.FINALS else []

    def words(self, marked):
        """The words of a line: each as it is written, the sounds it should have, and those of its other readings."""
        if re.search("[а-яё]", marked):
            for word in re.findall(r"[а-яё+]+", marked.lower()):
                plain = word.replace("+", "")
                at = word.find("+") if "+" in word else plain.find("ё")
                many = sum(letter in self.VOWELS for letter in plain)
                on = sum(letter in self.VOWELS for letter in plain[:at]) if at >= 0 else 0 if many == 1 else -1
                yield plain, self.stressed(plain, on), [self.stressed(plain, other) for other in range(many) if other != on] if on >= 0 and "ё" not in word else []
            return
        from pypinyin import Style, lazy_pinyin, pinyin
        found = re.findall(r"([\u4e00-\u9fff])(?:\[(\w+)\])?", marked)
        for (character, mark), usual in zip(found, lazy_pinyin("".join(character for character, _ in found))):
            right = self.syllable(mark or usual)
            yield character, right, list(filter(None, map(self.syllable, pinyin(character, style=Style.NORMAL, heteronym=True)[0]))) if mark else []

    def fit(self, heard, row):
        """How well a row of sounds explains a recording, each in its turn with silence between: the CTC forward pass."""
        import numpy as np
        join, never = np.logaddexp, -np.inf
        sound = np.stack([join.reduce(heard[:, [self.symbols[s] for s in some if s in self.symbols]], axis=1) for some, _ in row], 1)
        silence, dropped = heard[:, 0], np.array([-2.5 if may else never for _, may in row])
        on, off = np.full(len(row), never), np.full(len(row)+1, never)
        on[0], off[0] = sound[0, 0], silence[0]
        for now, quiet in zip(sound[1:], silence[1:]):
            start = join(off[:-1], np.append(never, on[:-1]))
            start[1:] = join(start[1:], start[:-1]+dropped[:-1])
            on, off = join(on, start)+now, join(off, np.append(never, on))+quiet
        return join(on[-1], off[-1])

    def wrong(self, sound, marked):
        """The words of a line, a + before each stressed Russian vowel and pinyin after a Chinese character, that a recording reads otherwise."""
        heard, words = self.sounds(sound), list(self.words(marked))
        rows = [row for _, row, _ in words]
        whole, right = lambda i, row: sum(rows[:i]+[row]+rows[i+1:], []), self.fit(heard, sum(rows, []))
        return [word for i, (word, row, others) in enumerate(words) if any(other != row and self.fit(heard, whole(i, other)) > right+3 for other in others)]


class Ears:
    """What a stranger hears in a take: the words, the man, and how hard he is working."""

    def __init__(self, whisper, prints, threads, phones):
        import onnxruntime
        from faster_whisper import WhisperModel
        self.whisper = WhisperModel(whisper, device="cpu", compute_type="int8", cpu_threads=threads)
        self.prints = onnxruntime.InferenceSession(prints, providers=["CPUExecutionProvider"])
        self.readings = phones and Readings(phones, threads)

    def words(self, sounds, language, apart):
        """Half a minute costs as much to listen to as one word, so short takes share it, some seconds apart."""
        import numpy as np
        heard = [""]*len(sounds)
        window, spans, at = [], [], 0

        def flush():
            nonlocal at
            if spans:
                # One guess, the best one: a listener who tries again until he likes it hears something else every time.
                # And nothing past the half minute, where he would hear words in bare silence.
                segments, _ = self.whisper.transcribe(np.concatenate(window)[:480000], language=language, beam_size=3, temperature=0,
                                                      condition_on_previous_text=False, word_timestamps=True)
                for word in (word for segment in segments for word in segment.words):
                    middle = (word.start+word.end)/2
                    nearest = min(spans, key=lambda span: max(span[0]-middle, middle-span[1], 0))
                    heard[nearest[2]] += word.word
            window.clear()
            spans.clear()
            at = 0
        for i, sound in enumerate(sounds):
            seconds = len(sound)/16000
            if at+seconds > 29:
                flush()
            spans.append((at, at+seconds, i))
            window.extend((sound, np.zeros(int(16000*apart), "float32")))
            at += seconds+int(16000*apart)/16000
        flush()
        return heard

    def man(self, low):
        import kaldi_native_fbank as knf
        import numpy as np
        options = knf.FbankOptions()
        options.frame_opts.dither, options.mel_opts.num_bins, options.energy_floor = 0, 80, 0
        bank = knf.OnlineFbank(options)
        bank.accept_waveform(16000, (low*32768).tolist())
        bank.input_finished()
        mel = np.stack([bank.get_frame(i) for i in range(bank.num_frames_ready)])
        found = self.prints.run(None, {self.prints.get_inputs()[0].name: (mel-mel.mean(0))[None].astype("float32")})[0][0]
        return found/np.linalg.norm(found)

    def voice(self, sound):
        """His pitch, and how bright he sounds: 1 to 4 kHz against .2 to .8. A recording has no loudness of its own, but
        whoever speaks up gets brighter, by .51 dB for each decibel from an ordinary voice to a shout (ANSI S3.5-1997)."""
        import numpy as np
        import parselmouth
        from scipy.signal import butter, sosfiltfilt
        track = parselmouth.Sound(sound.astype("float64"), 16000).to_pitch_ac(time_step=.01, pitch_floor=60, pitch_ceiling=400, octave_cost=.03, voicing_threshold=.5)
        pitch = track.selected_array["frequency"]
        voiced = np.interp(np.arange(len(sound))/16000, track.xs(), (pitch > 0).astype(float)) > .5
        if not voiced.any():
            return 0, 0
        low, high = ((sosfiltfilt(butter(4, band, "band", fs=16000, output="sos"), sound)[voiced]**2).mean() for band in ((200, 800), (1000, 4000)))
        return float(np.median(pitch[pitch > 0])), float(10*np.log10(high/low))

    def alone(self, takes, radio):
        """The words right in each (path, words, army, the clips it is heard with) for somebody who hears nothing else, over
        a poor link. In a crowd he has just heard the same words said clearly, and then gets them mumbled too."""
        import soundfile
        fresh = defaultdict(list)
        for path, meant, army, row in takes:
            if "alone" not in json.loads(path.with_suffix(".heard").read_text()):
                fresh[army].append((path, words_of(meant, LANGUAGES[army]), row))
        for army, rows in fresh.items():
            clips = list(dict.fromkeys(clip for *_, row in rows for clip in row))
            full = [soundfile.read(clip, dtype="float32", always_2d=True) for clip in clips]
            aired = dict(zip(clips, on_air([recording(sound.mean(1), rate) for sound, rate in full], army, radio, LINKS[0])))
            for path, meant, row in rows:
                words = self.words([aired[clip] for clip in row], LANGUAGES[army], .2)[row.index(path)]
                heard = path.with_suffix(".heard")
                heard.write_text(json.dumps({**json.loads(heard.read_text()), "alone": understood(words_of(words, LANGUAGES[army]), meant, army)}, ensure_ascii=False))
        return {path: json.loads(path.with_suffix(".heard").read_text())["alone"] for path, *_ in takes}

    def hear(self, takes, radio):
        """takes: (path, the words he should say, the same with marks for how they are read, army). The words are what comes
        out of the radio, the man, his pitch and how he reads are the take's own. What was heard is kept beside each take."""
        import numpy as np
        import soundfile
        from scipy.signal import resample_poly
        results, fresh = {}, defaultdict(list)
        built = Path(radio.split()[-1]).stat().st_mtime
        for path, meant, marked, army in takes:
            cache = path.with_suffix(".heard")
            if cache.exists() and cache.stat().st_mtime >= max(path.stat().st_mtime, built):
                results[path] = json.loads(cache.read_text())
            else:
                fresh[army].append((path, words_of(meant, LANGUAGES[army]), marked))
        for army, rows in fresh.items():
            language = LANGUAGES[army]
            for first in range(0, len(rows), 60):
                some = rows[first:first+60]
                full = [soundfile.read(path, dtype="float32", always_2d=True) for path, _, _ in some]
                low = [resample_poly(sound.mean(1), 160, rate//100).astype("float32") for sound, rate in full]
                kept = [recording(sound.mean(1), rate) for sound, rate in full]
                said, right, left = [""]*len(some), np.ones((len(LINKS), len(some))), range(len(some))
                mark = lambda i, words: understood(words_of(words, language), some[i][1], army)
                for link, marks in zip(LINKS, right):
                    aired = dict(zip(left, on_air([kept[i] for i in left], army, radio, link)))
                    # In a crowd a word can get lost or go to the next man, so whoever seems wrong is heard once more, among others and with more room.
                    for apart in (1, 3):
                        for i, words in zip(left, self.words([aired[i] for i in left], language, apart)):
                            if apart == 1 or mark(i, words) > marks[i]:
                                said[i], marks[i] = words, mark(i, words)
                        left = [i for i in left if marks[i] < .9]
                    # What gets through a poor link gets through a better one too.
                    if not left:
                        break
                for i in range(len(some)):
                    sound, rate = full[i][0].mean(1), full[i][1]
                    pitch, bright = self.voice(kept[i])
                    frame = rate//50
                    level = 10*np.log10((sound[:len(sound)//frame*frame].reshape(-1, frame)**2).mean(1)+1e-12)
                    top = np.percentile(level, 95)
                    voiced = np.flatnonzero(level > top-25)
                    results[some[i][0]] = take = dict(said=said[i].strip(), right=float(right[:, i].mean()), man=self.man(low[i]).tolist(),
                        misread=self.readings.wrong(low[i], some[i][2]) if re.search(r"[+\[]", some[i][2]) else [],
                        native=self.readings.native(low[i]) if army == "FT" else 0,
                        pitch=pitch, bright=bright,
                        cut=bool(level[0] > top-20 or level[-1] > top-20), hole=float(np.diff(voiced).max(initial=1)-1)/50, seconds=round(len(sound)/rate, 2))
                    some[i][0].with_suffix(".heard").write_text(json.dumps(take, ensure_ascii=False))
        return results


def recording(sound, rate):
    """A take as the game keeps it: one level, a breath before the first word and
    nothing above 4.2 kHz, which no set in the game lets through and which takes a
    third more room. How a man sounds on the net is up to RadioSet.cs."""
    import numpy as np
    from scipy.signal import butter, resample_poly, sosfiltfilt
    y = sosfiltfilt(butter(8, 4200, fs=16000, output="sos"), resample_poly(sound, 160, rate//100))
    level = np.sqrt((y[:len(y)//640*640].reshape(-1, 640)**2).mean(1))
    gain = min(.18/np.sort(level)[int(len(level)*.9)], .98/np.abs(y).max())
    voiced, audible = (np.nonzero(level*gain > least)[0] for least in (.05, .004))
    if not len(voiced):
        return np.zeros(16000, "float32")  # The model kept silent.
    return (y*gain)[max(voiced[0]*640-4800, audible[0]*640-320, 0):(audible[-1]+1)*640+1600].astype("float32")


# Decibels and flutter of a squad's link in SquadVoices.cs: far off behind houses, as a rule, and close to a base.
LINKS = (16, .3), (20, .2), (22, .12)


def on_air(sounds, army, radio, link):
    """The same takes as the commander hears them, through the game's own radio."""
    import numpy as np
    from scipy.signal import resample_poly
    with tempfile.TemporaryDirectory() as folder:
        jobs = Path(folder)/"jobs"
        with open(jobs, "w") as file:
            for i, sound in enumerate(sounds):
                sound.tofile(f"{folder}/{i}.in")
                print(f"{folder}/{i}.in", f"{folder}/{i}.out", ARMIES[army], "Handset", *link, 0, i+1, sep="\t", file=file)
        subprocess.run([*radio.split(), str(jobs)], check=True)
        return [resample_poly(np.fromfile(f"{folder}/{i}.out", "<f4"), 1, 3).astype("float32") for i in range(len(sounds))]


LANGUAGES = {"US": "en", "RU": "ru", "CN": "zh", "FT": "en"}


# Below this another man of the army sounds as much like him as he does himself, and a take shorter than this many seconds says
# less about whose voice it is: .21 in a shout under .8 s, .28 up to one second, .32 up to 1.2, and the same from 1.4 on.
HIMSELF, ENOUGH = .36, 1.4


def bank(takes, whisper, prints, phones, threads, radio, men):
    """Keeps the best take of each line: the words that survive the radio first,
    then the man himself, as high and as loud as the moment asks, no hole of more
    than a second, and a Rebel's accent. Nothing under four words in five stays, nothing
    with a word read wrongly, and nothing that could be somebody else. The one
    chosen then has to be understood once more on its own."""
    import numpy as np
    import soundfile
    takes, clips, jobs_ = Path(takes), defaultdict(list), {}
    # Every first take, then every second one: the same words twice in a row are heard as one.
    for path in sorted(takes.glob("*/*/*~*.wav"), key=lambda path: (path.stem.split("~")[1], path)):
        if men and path.parent.relative_to(takes).as_posix() not in men:
            continue
        clips[path.with_name(path.name.split("~")[0]).relative_to(takes)].append(path)
        jobs_[path] = json.loads(path.with_suffix(".json").read_text())
    quiet = {(man["army"], man["man"]): calm(man, takes) for man in CAST if any(clip.parts[:2] == (man["army"], man["man"]) for clip in clips)}
    script = {(line["army"], line["key"]+line["variant"]): line for line in SCRIPT}

    def marked(clip):
        army, _, name = clip.parts
        line, burst, *values = name.split("_")
        line = script[army, line]
        return say(army, bursts(line, "reading" if line["reading"] else "parts")[int(burst)], values, True) if army in ("RU", "CN") else ""
    ears = Ears(whisper, prints, threads, phones)
    heard = ears.hear(
        [(path, words, "", army) for (army, _), (path, words) in quiet.items()] +
        [(path, jobs_[path]["say"], marked(clip), clip.parts[0]) for clip, paths in clips.items() for path in paths], radio)
    mood = {clip: MOODS[script[clip.parts[0], clip.name.split("_")[0]]["state"]][0] for clip in clips}
    # His ordinary voice is the middle of everything he says on a quiet day.
    own = {(army, man): np.median([(heard[path]["pitch"], heard[path]["bright"]) for path in [path, *(path for clip, paths in clips.items()
           if clip.parts[:2] == (army, man) and not mood[clip] for path in paths)] if heard[path]["pitch"]], 0) for (army, man), (path, _) in quiet.items()}
    part = {clip: re.match("[A-Za-z]+", clip.name)[0] in ("Name", "Where", "WhereClose", "From") for clip in clips}
    clearest = {(army, man): max((path for clip, paths in clips.items() if clip.parts[:2] == (army, man) and not mood[clip] and not part[clip] for path in paths),
                key=lambda path: (heard[path]["right"], min(heard[path]["seconds"], 2)), default=path) for (army, man), (path, _) in quiet.items()}

    def beside(clip, path):
        """Nobody says only a name, or a direction before he has said what is there. What he says clearest on a quiet day stands for the rest."""
        himself = clearest[clip.parts[:2]]
        return [path] if not part[clip] else [path, himself] if clip.name.startswith("Name") else [himself, path]
    left, again = {}, []
    for clip, paths in clips.items():
        army, man, _ = clip.parts
        himself, usable = heard[quiet[army, man][0]], []
        for path in paths:
            take = heard[path]
            same = float(np.dot(himself["man"], take["man"]))
            higher, louder = 12*np.log2(max(take["pitch"], 60)/own[army, man][0]), (take["bright"]-own[army, man][1])/.51
            # Both have to fit: much too high and much too quiet make no frightened man between them. A decibel goes with half a
            # semitone in people (Gramming 1988), but past ten of them a shout begins to sound acted, so those count three times.
            off = (abs(higher-mood[clip])+abs(louder/2-min(mood[clip], 5))+max(0, louder-10))/2
            score = 3*take["right"]+1.5*same-.375*off-1.5*take["native"]-max(0, take["hole"]-1)
            print(f"{path.stem:34} words {take['right']:4.0%} same {same:.2f} higher {higher:+5.1f} louder {louder:+5.1f} of {mood[clip]} native {take['native']:.2f} hole {take['hole']:.1f} {'cut' if take['cut'] else '   '} {score:.2f} {take['said'][:60]} {' '.join(take['misread'])}")
            if not take["cut"] and not take["misread"] and take["right"] >= .8 and same >= HIMSELF*min(1, take["seconds"]/ENOUGH):
                usable.append((score, path))
        left[clip] = [path for _, path in sorted(usable, reverse=True)]
    while left:
        for clip in (clip for clip, paths in left.items() if not paths):
            again.append(str(clip))
            (VOICES/ARMIES[clip.parts[0]]/clip.parts[1]/f"{clip.name}.ogg").unlink(missing_ok=True)  # Chosen once, when less was asked.
        left = {clip: paths for clip, paths in left.items() if paths}
        alone = ears.alone([(paths[0], jobs_[paths[0]]["say"], clip.parts[0], beside(clip, paths[0])) for clip, paths in left.items()], radio)
        for clip, paths in left.items():
            if alone[paths[0]] >= .8:
                army, man, _ = clip.parts
                out = VOICES/ARMIES[army]/man/f"{clip.name}.ogg"
                out.parent.mkdir(parents=True, exist_ok=True)
                sound, rate = soundfile.read(paths[0], dtype="float32", always_2d=True)
                soundfile.write(out, recording(sound.mean(1), rate), 16000, format="OGG", subtype="VORBIS", compression_level=.7)
                print(f"  {paths[0].stem}")
        left = {clip: paths[1:] for clip, paths in left.items() if alone[paths[0]] < .8}
    print(f"{len(clips)-len(again)} recordings in the bank, {len(again)} to perform again", *again, sep="\n  ")


# How Unity packs a recording: about 17 kbit/s, going by the sounds in a built game.
# Whisper gets as many words from that over the radio as from the take itself.
SOUND = """AudioImporter:
  externalObjects: {}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 16000
    compressionFormat: 1
    quality: .3
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 1
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
"""
TEXT, FOLDER = "TextScriptImporter:\n  externalObjects: {}\n", "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n"


def settings(path):
    """Unity's settings beside an asset, with an ID made from its name so that everybody's copy has the same."""
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "siltline-voice/"+path.relative_to(VOICES).as_posix()).hex
    kind = FOLDER if path.is_dir() else SOUND if path.suffix == ".ogg" else TEXT
    path.with_name(path.name+".meta").write_text(f"fileFormatVersion: 2\nguid: {guid}\n{kind}  userData:\n  assetBundleName:\n  assetBundleVariant:\n")


def recorded(home):
    files = sorted(home.glob("*/*.ogg"))
    if files:
        import soundfile
    return {str(path.relative_to(home).with_suffix("")): round(soundfile.info(path).duration, 2) for path in files}


def lists(planned):
    """What each army may say. Captions are English, whatever the language.
    planned: the folder for lists that count what is still to be recorded."""
    for army, folder in ARMIES.items():
        men = [man for man in CAST if man["army"] == army]
        if not men:
            continue
        home = VOICES/folder
        wanted = {name_of(man, line, burst, values): (line, burst, values) for man, line, burst, values in plan(army)}
        there = recorded(home)
        clips = {clip: seconds for clip, seconds in there.items() if clip in wanted}
        done = len(clips)
        if not (done or planned):
            continue
        if planned:
            for clip, (line, burst, values) in wanted.items():
                clips.setdefault(clip, guess(say(army, bursts(line)[burst], values)))
        spoken = {re.match(r"\D+\d+", clip.split("/")[1])[0] for clip in clips}
        # Teams are shared out among the men of the list, so a man is on it once he has recorded something.
        men = [man for man in men if any(clip.startswith(man["man"]+"/") for clip in clips)]
        rows = [("man", man["man"], man["post"]) for man in men]
        # A Rebel's words for a target are plain English too, and his own.
        rows += [("word", w["value"], SPOKEN.get((army, w["slot"], w["value"], ""), w["spoken"]) if army == "FT" else w["spoken"])
                 for w in WORDS if w["voice"] == "US" and w["slot"] in ("place", "target")]
        for line in SCRIPT:
            if line["army"] != army or line["key"]+line["variant"] not in spoken:
                continue
            if line["parts"].count("|") != (line["english"] or line["parts"]).count("|"):
                raise SystemExit(f"{army} {line['key']} {line['variant']}: the caption breaks elsewhere")
            rows.append(("line", line["key"], line["variant"], line["state"], line["marks"],
                         *(" | ".join(part.replace(" | ", " ") for part in bursts(line, column))
                           for column in ("parts", "english" if line["english"] else "parts"))))
        lines = sum(row[0] == "line" for row in rows)
        rows += [("clip", clip, str(clips[clip])) for clip in sorted(clips)]
        out = Path(planned)/f"{folder}.txt" if planned else home/"Lines.txt"
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text("".join("\t".join(row)+"\n" for row in rows), encoding="utf-8")
        if not planned:
            for path in [home, *home.rglob("*")]:
                if path.suffix != ".meta":
                    settings(path)
                elif not path.with_suffix("").exists():
                    path.unlink()
        print(f"{folder}: {len(men)} men, {lines} wordings, {done} recordings, {len(wanted)-done} missing, {len(there)-done} that no line asks for")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("list").add_argument("--planned", metavar="OUT")
    todo = commands.add_parser("jobs")
    todo.add_argument("out")
    todo.add_argument("--log", nargs="+", default=[])
    todo.add_argument("--army", nargs="+", default=list(ARMIES))
    todo.add_argument("--takes", type=int, default=1, help="of what is said quietly, and one more of the rest")
    todo.add_argument("--done", default="bank")
    speak = commands.add_parser("perform")
    speak.add_argument("list")
    speak.add_argument("--server", default="http://127.0.0.1:8090")
    speak.add_argument("--model", default="zonos3-small", help="the name the server gave it")
    keep = commands.add_parser("bank")
    keep.add_argument("takes")
    keep.add_argument("--ears", required=True)
    keep.add_argument("--prints", required=True)
    keep.add_argument("--phones", help="folder with facebook/wav2vec2-xlsr-53-espeak-cv-ft as model.onnx and its vocab.json, for how Russian words are stressed and Chinese characters read")
    keep.add_argument("--radio", required=True, help="command that runs Tools/OnAir.cs, compiled with RadioSet.cs")
    keep.add_argument("--threads", type=int, default=3)
    keep.add_argument("--men", nargs="+", default=(), help="only these, as in US/SquadA, so that a few can be listened to at once")
    options = parser.parse_args()
    if options.command == "list":
        lists(options.planned)
    elif options.command == "jobs":
        jobs(options.out, options.log, options.army, options.takes, options.done)
    elif options.command == "perform":
        perform(options.list, options.server, options.model)
    else:
        bank(options.takes, options.ears, options.prints, options.phones, options.threads, options.radio, options.men)
