"""Compare guide controls and web map data with the game, with the game's compiled tables."""
from pathlib import Path
import ast
from collections import defaultdict
import re
import sys
import tempfile
import struct
import unittest


ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / "Assets/Scripts"


def script(name):
    path, = SCRIPTS.rglob(name)
    return path.read_text()


def compiled():
    if COMPILED:
        return COMPILED.read_text().splitlines()
    if __package__:
        from . import siltline
    else:
        import siltline
    with tempfile.TemporaryDirectory() as directory, siltline.StageLock("check"):
        path = Path(directory) / "guide.tsv"
        siltline.prepare()
        siltline.unity("Siltline.Editor.GuideCheck.Export", ["-guideOutput", str(path)],
                       "guide", 900, siltline.CHECK_LINES)
        return path.read_text().splitlines()


def table(text):
    for line in text.splitlines():
        if line.startswith("|") and not line.startswith("|---"):
            yield [cell.strip() for cell in line.strip("|").split("|")]


def display_name(name):
    name = name.lower()
    if name.endswith("arrow"):
        return name[:-5].capitalize() + " Arrow"
    aliases = {
        "escape": "Esc", "period": ".", "leftbracket": "[", "rightbracket": "]",
        "leftmeta": "Cmd", "rightmeta": "Cmd", "backquote": "Backtick",
        "leftshift": "Shift", "rightshift": "Shift", "equals": "=", "minus": "-",
        "numpadplus": "Num+", "numpadminus": "Num-", "numpadenter": "Num Enter",
        "numpadperiod": "Num .", "slash": "/", "leftctrl": "Ctrl",
    }
    return aliases.get(name, name.capitalize())


def input_members(path, *roots):
    # Follow local methods and properties from the input handlers. An unused
    # helper, a comment or a call on another object shouldn't count as a binding.
    source = script(path)
    source = re.sub(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"', " ", source, flags=re.S)
    members = {}
    for block in re.split(r"(?m)^        (?=\w)", source):
        declaration = re.match(r"(?:\w+ +)+(\w+)\s*(?:\(|=>|\{)", block)
        if declaration:
            name = declaration[1]
            members[name] = members.get(name, "") + block
    pending = set(roots)
    while pending:
        body = members.pop(pending.pop())
        pending.update(members.keys() & set(re.findall(r"(?<!\.)\b(?:this\.)?(\w+)\b", body)))
        yield body


def key_reads(path, *roots):
    keys = set()
    for body in input_members(path, *roots):
        names = re.findall(r"\.(\w+)Key\.(?:wasPressedThisFrame|wasReleasedThisFrame|isPressed)", body)
        # Alt gives no order. It is read so that Alt+Tab out of the game does nothing.
        keys.update(display_name(name) for name in names if name not in ("any", "alt"))
        # Both the roster and the address editor iterate consecutive digits.
        # Start at the first digit in the indexer and use the local loop bound.
        for match in re.finditer(r"\[([^\]\n]*?Key\.(Digit|Numpad)(\d)[^\]\n]*)\]\.wasPressedThisFrame", body):
            expression, row, digit = match.groups()
            prefix = "Num " if row == "Numpad" else ""
            count = 1
            if index := re.search(r"\+\s*(\w+)", expression):
                count = int(re.findall(rf"\b{index[1]}\s*<\s*(\d+)", body[:match.start()])[-1])
            keys.update(prefix + str(int(digit) + i) for i in range(count))
    return keys


def bound_keys(defaults, roots=("KeyboardOrders", "MouseOrders")):
    keys = key_reads("FieldGame.cs", *roots) | defaults
    # Camera release checks suppress stale input. Only Held drives navigation.
    for body in input_members("FieldCamera.cs", "Update"):
        keys.update(display_name(name) for name in re.findall(r"\bHeld\(\w+,\s*Key\.(\w+)\)", body))
    return keys


def documented_keys(inputs, *, gestures_only=False):
    keys = set()
    groups = {
        "WASD": "WASD", "1-9": "123456789", "0-9": "0123456789",
        "1-9, 0": "1234567890", "Slash": ("/",), ";": ("Semicolon",),
        "Pointer at the edge of the screen": (), "Drag the arrow on the small map": (),
        "Num 0-9": tuple(f"Num {i}" for i in range(10)),
        "Arrows": ("Up Arrow", "Down Arrow", "Left Arrow", "Right Arrow"),
    }
    gestures = {"Click", "left-click", "Drag", "Double-click", "Double Right-click", "Middle-drag", "Right-click", "Right-drag", "Hold right-click", "Wheel"}
    for label in inputs:
        for option in re.split(r" / | or |,? then ", label):
            # Split Shift+N, but keep the plus in Num+.
            chord = re.split(r"\+(?=.)", option)
            if gestures_only and gestures.isdisjoint(chord):
                continue
            for key in chord:
                if key not in gestures:
                    keys.update(groups.get(key, (key,)))
    return keys


def controls_section(path):
    return (ROOT / path).read_text().split("\n## Controls\n", 1)[1].split("\n## ", 1)[0]


COMPILED = None
ARMIES = dict(zip(("U.S.", "Russia", "China", "Rebels"), ("Union", "Frontier", "China", "FreeTowns")))


class GuideTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.rows = defaultdict(list)
        for line in compiled():
            kind, *row = line.split("\t")
            cls.rows[kind].append(tuple(row))
        cls.actions = {action for action, *_ in cls.rows["key"]}
        cls.keys = {display_name(k) for _, key, fixed in cls.rows["key"] for k in (key, fixed) if k != "None"}
        cls.prices = {(army, role): int(cost) for army, role, cost in cls.rows["price"]}

    def test_web_map(self):
        points = self.rows["town"]
        guide = (ROOT / "Site/guide.ts").read_text()
        markers = re.findall(r'\["([^"]+)",\s*(\d+),\s*(\d+)\]', guide)
        self.assertTrue(points)
        self.assertEqual(points, markers)
        # The overlay uses world metres on the north-up map, one metre per pixel.
        with (ROOT / "Art/RedSalt.png").open("rb") as image:
            size = struct.unpack(">II", image.read(24)[16:])
        dimensions = re.search(r"width: (\d+), height: (\d+)", guide)
        self.assertEqual(size, tuple(map(int, dimensions.groups())))

    def test_web_shortcuts(self):
        inputs = re.findall(r"<kbd>([^<]+)</kbd>", (ROOT / "Site/guide.ts").read_text())
        self.assertTrue(inputs)
        self.assertFalse(documented_keys(inputs) - bound_keys(self.keys, ("Update",)))

    def test_every_key_has_a_way_by_mouse(self):
        # The view moves at the edge, turns with the map's arrow and zooms with the wheel. A held right-click shows the sight.
        hand = {"PanUp", "PanLeft", "PanDown", "PanRight", "TurnLeft", "TurnRight", "ZoomIn", "ZoomOut", "CheckSight"}
        # One key goes through all of these. The mouse clicks the one it wants.
        buttons = {"CyclePosture": "Posture", "Trench": "Blueprint"}
        view = "\n".join(path.read_text() for path in (SCRIPTS / "View").glob("*.cs"))
        view = re.sub(r"//[^\n]*", "", view)
        # Asking for a key, comparing or listing cases draws nothing to click.
        view = re.sub(r"\b(?:Shortcut|Physical|Caption|Press|Held|Shifted|Label|Obey|Lit|Of|HasKey|Letter|Hint)"
                      r"\((?:\w+, ?)?Action\.\w+|(?:==|!=|\bis|\bis not|\bor|\bcase) ?Action\.\w+", "", view)
        drawn = set(re.findall(r"\bAction\.(\w+)", view))
        self.assertFalse({buttons.get(a, a) for a in self.actions - hand} - drawn)

    def test_manual(self):
        rows = [line.split("|") for line in controls_section("MANUAL.md").splitlines() if line.startswith("|")]
        inputs = [(row[1].strip(), row[2].strip()) for row in rows[2:]]
        # Update also handles global shortcuts. Keep text entry separate so
        # paste can't cover a missing command modifier, or vice versa.
        game = [label for label, where in inputs if where != "LAN address"]
        address = [label for label, where in inputs if where == "LAN address"]
        self.assertSetEqual(bound_keys(self.keys, ("Update",)), documented_keys(game))
        self.assertSetEqual(key_reads("LanSession.cs", "Edit"), documented_keys(address))
        # Check pointer modifiers independently of the same keys' tap actions.
        preview = [label for label, where in inputs if where == "Placement preview"]
        self.assertSetEqual(key_reads("FieldGame.cs", "MouseOrders"), documented_keys(game, gestures_only=True))
        self.assertSetEqual({display_name(key) for key, in self.rows["preview"]}, documented_keys(preview))
        # No order needs Shift held with its key.
        self.assertFalse(re.findall(r"Shift\+([A-Z])\b", " / ".join(game)))

    def test_manual_prices(self):
        section = (ROOT / "MANUAL.md").read_text().split("## Unit prices\n", 1)[1].split("\n## ", 1)[0]
        # The first table has four national prices, the second names the army
        # only for its own vehicles. The bus shares the truck's price.
        roles = {
            "Infantry / Volunteers": "Line", "Gunners / Town guard": "Guard",
            "Infantry with two machine guns": "LinePair", "Gunners with one machine gun": "GuardSingle", "AT team": "AntiArmor",
            "Air defence": "AirDefense", "Air strike": "Flight", "Mortars": "Mortar",
            "Marksmen": "Sniper", "Spec ops": "Specialist", "MRAP / Technical": "AFV",
            "Outpost runner": "Runner", "Medics / Rescue crew": "Medic", "Recon team": "Scout",
            "Truck or Rebel Bus": "Hauler", "Digger": "Mole", "Combat engineers": "Engineer",
            "Drones / Survey crew": "Drone", "Ambulance": "Ambulance", "SPG-9": "SPG9",
            "T-62": "Tank", "Type 99": "Tank", "T-90M": "Tank", "Abrams": "Tank",
            "Mortar Track": "Badger", "Mortar APC": "Badger", "Rocket Truck": "Branik",
            "Gvozdika": "Sokol", "Gun Truck": "Sokol", "Missile APC": "AFT10",
            "TOS": "TOS1A", "Grad": "Katyusha", "HIMARS": "Himars",
            "Attack helicopter": "Apache", "Transport helicopter": "BlackHawk",
        }
        prices = {}
        for name, *costs, people in table(section):
            if name == "Unit":
                if len(costs) > 1:
                    self.assertEqual(costs, list(ARMIES))
                continue
            model, _, detail = name.removesuffix(", alone / with squad").partition(" (")
            armies = [ARMIES[detail.rstrip(")").split(", ")[-1]]] if detail else list(ARMIES.values())
            if name.endswith("with squad"):
                army, = armies
                alone, loaded = map(int, costs[0].split(" / "))
                self.assertEqual(loaded, alone + self.prices[army, "Line"], name)
                prices[army, "IFV"] = alone
                continue
            role = roles[model]
            if len(costs) == 1:
                costs *= len(armies)
            self.assertEqual(len(costs), len(armies), name)
            for army, cost in zip(armies, costs):
                unit = "Warden" if army == "FreeTowns" and role == "AFV" else role
                prices[army, unit] = int(cost.replace(",", ""))
                if army == "FreeTowns" and unit == "Hauler":
                    prices[army, "FieldBus"] = prices[army, unit]
        self.assertDictEqual(self.prices, prices)

    def test_roster_prices(self):
        text = (ROOT / "docs/ROSTER.md").read_text()
        cards = dict(zip("I1 I2 I3 I4 I5 I6 I7 I8 I9 V1 V2 V3 V4 S1 S2 S3".split(),
                         "Line Medic Guard AntiArmor Mortar Sniper Drone Engineer Scout Tank IFV AFV Mole Hauler Ambulance FieldBus".split()))
        cards.update({"I1b": "LinePair", "I3b": "GuardSingle", "Air defence": "AirDefense", "Attack helicopter": "Apache",
                      "Transport helicopter": "BlackHawk", "Air": "Flight"})
        fleet = {"U.S.": ("Badger", "Himars"), "Russia": ("Sokol", "Katyusha", "TOS1A"),
                 "China": ("Badger", "Sokol", "AFT10"), "Rebels": ("Branik", "SPG9")}
        prices = {}
        for row in table(text.split("## Tank handling", 1)[0]):
            nation, label = row[:2]
            if nation == "Army":
                continue
            ids = [label] if label in cards else [s.split()[0] for s in label.split(" / ")]
            values = row[8].split(" / ")
            self.assertEqual(len(ids), len(values), label)
            for name in ARMIES if nation == "All four" else [nation]:
                units = {**cards, **dict(zip(("V5", "V6", "V7"), fleet[name]))}
                if name == "Rebels":
                    units["V3"] = "Warden"
                for card, value in zip(ids, values):
                    prices[ARMIES[name], units[card]] = int(value.split()[0].rstrip("*").replace(",", ""))
        for row in table(text.split("## Special operations", 1)[1]):
            if " · " in row[0]:
                prices[ARMIES[row[0].split(" · ")[0]], "Specialist"] = int(row[4].split()[0])
        self.assertDictEqual({k: v for k, v in self.prices.items() if k[1] != "Runner"}, prices)

    def test_formula_names(self):
        text = (ROOT / "docs/FORMULAS.md").read_text()
        laws = text.split("## Laws in use\n", 1)[1].split("## Thrown by hand", 1)[0]
        types = defaultdict(set)
        for name, *members in self.rows["type"]:
            types[name].update(members)
        symbols = set(types).union(*types.values())
        files = {path.name: path for path in (ROOT / "Assets").rglob("*") if path.suffix in {".cs", ".shader", ".hlsl"}}
        rows = list(table(laws))
        self.assertGreater(len(rows), 2)
        for row in rows[2:]:
            with self.subTest(law=row[0]):
                self.assertEqual(len(row), 6)
                refs = re.findall(r"`([^`]+)`", row[3])
                self.assertTrue(refs)
                for ref in refs:
                    if ref.endswith(".py"):
                        self.assertTrue((ROOT / ref).is_file(), ref)
                    elif ref.endswith((".cs", ".hlsl", ".shader")):
                        self.assertTrue(ref in files, f"Missing file {ref}")
                    elif ".py" in row[3]:
                        path = ROOT / next(f for f in refs if f.endswith(".py"))
                        self.assertIn(ref, {f.name for f in ast.walk(ast.parse(path.read_text())) if isinstance(f, ast.FunctionDef)})
                    elif ref == "Shining":
                        self.assertRegex(files["ReflectedSky.hlsl"].read_text(), r"\bShining\s*\(")
                    elif "." in ref:
                        name, member, *rest = ref.split(".")
                        self.assertTrue(member in types[name], f"Unknown member {ref}")
                        if rest:
                            self.assertEqual((name, member), ("Laws", "Eye"))
                            self.assertEqual(len(rest), 1)
                            self.assertIn(rest[0], types["Optic"])
                    else:
                        self.assertTrue(ref in symbols, f"Unknown member {ref}")

    def test_readme_links_to_the_only_table(self):
        section = controls_section("README.md")
        self.assertIn("(MANUAL.md#controls)", section)
        self.assertNotRegex(section, r"(?m)^\s*\|")
        self.assertNotRegex((ROOT / "README.md").read_text(), r"(?im)^\|\s*(input|keys?|shortcut)\s*\|")


if __name__ == "__main__":
    if sys.argv[1:2] == ["--compiled"]:
        COMPILED = Path(sys.argv[2])
        del sys.argv[1:3]
    unittest.main()
