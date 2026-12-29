"""python3 -m unittest discover -s Tools -p test_assets.py (no Unity needed).

Names every file under Assets/Resources that nothing in the game asks for. Everything in that folder ships, and the
game builds most names from its rows ("Rival" + "Hauler" + "Wreck"), so taking out a row leaves its files behind
without a word. A file is asked for when its name can be put together from the words of the game's code, or when
another file that is asked for points to it. Checks and films don't count: what only they need ships for nothing.
"""
from pathlib import Path
import re
import subprocess
import unittest

ROOT = Path(__file__).resolve().parent.parent
SHIPPED = "Assets/Resources/"
# Files that point to others by Unity's number, and shaders that include others by name.
LINKS = (".mat", ".unity", ".prefab", ".asset")
SHADERS = (".shader", ".hlsl")
TOKEN = re.compile(r'//[^\n]*|"((?:\\.|[^"\\\n])*)"')


def words(sources):
    """Every name the code can say, and every sentence, which may name a unit or a place on the radio."""
    names, spoken = set(), set()
    for source in sources:
        for literal in filter(None, (token[1] for token in TOKEN.finditer(source))):
            spoken.add(plain(literal))
            if " " not in literal:
                names.update(re.findall(r"\w+", re.sub(r"\{[^{}]*\}", " ", literal)))
        code = TOKEN.sub(" ", source)
        for members in re.findall(r"\benum\s+\w+[^{;]*\{([^}]*)\}", code):
            names.update(re.findall(r"[A-Za-z]\w*", members))
        names.update(re.findall(r"\bnameof\((?:\w+\.)*(\w+)\)", code))
    return names, spoken


def plain(text):
    return re.sub(r"[^a-z]", "", text.lower())


def made(name, names, longest):
    """Whether words and the number of a take, set side by side, give this name."""
    reached = {0}
    for end in range(1, len(name) + 1):
        if any(name[start:end] in names or start and name[start:end].isdigit() or name[start:end] == "_"
               for start in range(max(0, end - longest), end) if start in reached):
            reached.add(end)
    return len(name) in reached


def leftovers(without=None):
    files = subprocess.run(["git", "ls-files", "-co", "--exclude-standard", "Assets"], cwd=ROOT, check=True,
                           capture_output=True, text=True).stdout.splitlines()
    files = [name for name in files if (ROOT / name).is_file()]

    def text(name):
        return (ROOT / name).read_text(encoding="utf8", errors="replace")

    names, spoken = words(text(name) for name in files
                          if name.endswith(".cs") and name.startswith("Assets/Scripts/") and "/Checks/" not in name)
    if without:
        names = {word for word in names if without not in word}
        spoken = {sentence for sentence in spoken if without.lower() not in sentence}
    shipped = [name for name in files if name.startswith(SHIPPED) and not name.endswith(".meta")]
    owner = {re.search(r"guid: (\w+)", text(name))[1]: name[:-5] for name in files if name.endswith(".meta")}
    shaders = {Path(name).name: name for name in files if name.endswith(SHADERS)}
    speech = [name for name in shipped if "/Voices/" in name or "/Banter/" in name]
    lists = [name for name in speech if name.endswith(".txt")]
    said = set(re.findall(r"\w+", " ".join(map(text, lists))))

    def asked(name, longest):
        stem = Path(name).stem
        if name not in speech or name in lists:
            return made(stem, names, longest)
        line, _, rest = stem.partition("_")
        called = rest.split("_")[-1] if line.startswith("Name") else ""
        return re.sub(r"\d+$", "", line) in said and any(plain(called) in sentence for sentence in spoken)

    def points(name):
        linked = [other for other in (name + ".meta", name) if other in present and other.endswith((".meta", *LINKS))]
        found = {owner.get(number) for other in linked for number in re.findall(r"guid: (\w{32})", text(other))}
        if name.endswith(SHADERS):
            found |= {shaders.get(Path(other).name) for other in re.findall(r'#include\S*\s+"([^"]+)"', text(name))}
        return found - {None, name}

    present, live = set(files), set()
    maps = {f"{SHIPPED}Field/{word}.json" for word in names if f"{SHIPPED}Field/{word}Land.land" in present}
    waiting = [name for name in files if not name.startswith((SHIPPED, "Assets/Editor")) and
               not name.endswith((".cs", ".meta"))]
    while waiting:
        while waiting:
            name = waiting.pop()
            if name not in live:
                live.add(name)
                waiting += points(name)
                # A map names its houses, and an army's own paint is the paint's name with the army behind it.
                if name in maps:
                    names |= set(re.findall(r'"([A-Za-z]\w*)"', text(name)))
                if name.endswith(".mat"):
                    names.add(Path(name).stem)
        longest = max(map(len, names))
        waiting = [name for name in shipped if name not in live and asked(name, longest)]
    return [name[len(SHIPPED):] for name in shipped if name not in live]


def see_through(picture):
    """Whether a PNG has an alpha channel."""
    with open(picture, "rb") as file:
        return file.read(26)[25] in (4, 6)


class AssetTests(unittest.TestCase):
    def test_everything_shipped_is_asked_for(self):
        left = leftovers()
        self.assertFalse(left, f"{len(left)} files ship and nothing asks for them")

    def test_what_is_taken_out_leaves_its_files_behind(self):
        for gone, some in (("Hauler", ("Models/Hauler.fbx", "Models/RivalHaulerWreck.bytes",
                                       "Models/FinishChinaHauler_Mask.png", "Materials/FinishHauler.mat")),
                           ("Sniper", ("Models/FreeSniper.fbx", "Sounds/SniperCourt0.wav",
                                       "Voices/Frontier/Command/Name14_0_Sniper01.ogg"))):
            with self.subTest(gone):
                left = leftovers(without=gone)
                self.assertFalse({"Field/" + name for name in some} - set(left))
                self.assertFalse([name for name in left if gone not in name])

    def test_only_paint_with_holes_is_cut_out(self):
        # A chip can't leave out what lies behind a cut-out surface. VehicleWorks has the canvas that a hit tears open (Tears.hlsl).
        materials = ROOT / SHIPPED / "Field/Materials"
        paints = list(materials.glob("*.mat"))
        self.assertIn("Grove", [paint.stem for paint in paints])
        for paint in paints:
            sheet = materials.parent / "Models" / (paint.stem + ".png")
            if sheet.exists():
                with self.subTest(paint.stem):
                    self.assertEqual("- _ALPHATEST_ON" in paint.read_text(), paint.stem == "VehicleWorks" or see_through(sheet))


if __name__ == "__main__":
    unittest.main()
