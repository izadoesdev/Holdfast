"""Compare guide controls and web map data with the game, without Unity."""
from pathlib import Path
import re
import struct
import unittest


ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / "Assets/Scripts"


def display_name(name):
    name = name.lower()
    if name.endswith("arrow"):
        return name[:-5].capitalize() + " Arrow"
    aliases = {
        "escape": "Esc", "period": ".", "leftbracket": "[", "rightbracket": "]",
        "leftmeta": "Cmd", "rightmeta": "Cmd", "backquote": "Backtick",
        "leftshift": "Shift", "rightshift": "Shift", "equals": "=", "minus": "-",
        "numpadplus": "Num+", "numpadminus": "Num-", "numpadenter": "Num Enter",
        "numpadperiod": "Num .", "slash": "/",
    }
    return aliases.get(name, name.capitalize())


def input_members(path, *roots):
    # Follow local methods and properties from the input handlers. An unused
    # helper, a comment or a call on another object shouldn't count as a binding.
    source = (SCRIPTS / path).read_text()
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
        keys.update(display_name(name) for name in names)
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


def bound_keys(roots=("KeyboardOrders", "MouseOrders")):
    keys = key_reads("FieldGame.cs", *roots)
    # Camera release checks suppress stale input. Only Held drives navigation.
    for body in input_members("View/FieldCamera.cs", "Update"):
        keys.update(display_name(name) for name in re.findall(r"\bHeld\(\w+,\s*Key\.(\w+)\)", body))
    return keys


def documented_keys(inputs, *, gestures_only=False):
    keys = set()
    groups = {
        "WASD": "WASD", "1-9": "123456789", "0-9": "0123456789",
        "Num 0-9": tuple(f"Num {i}" for i in range(10)),
        "Arrows": ("Up Arrow", "Down Arrow", "Left Arrow", "Right Arrow"),
    }
    gestures = {"Click", "left-click", "Drag", "Double-click", "Middle-drag", "Right-click", "Right-drag", "Wheel"}
    for label in inputs:
        for option in re.split(r" / |,? then ", label):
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


class GuideTests(unittest.TestCase):
    def test_web_map(self):
        source = (SCRIPTS / "Simulation/Town.cs").read_text()
        survey = re.search(r"\bRedSalt\s*=\s*\{([^}]+)\}", source)
        points = re.findall(r'\("([^"]+)",\s*new(?: Vector2)?\((\d+),\s*(\d+)\)\)',
                            survey[1] if survey else source)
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
        self.assertFalse(documented_keys(inputs) - bound_keys(("Update",)))

    def test_field_guide(self):
        source = (SCRIPTS / "View/Briefing.cs").read_text()
        table = source.split("[] controls =", 1)[1].split("};", 1)[0]
        inputs = re.findall(r'\(\s*"([^"]+)"\s*,\s*"[^"]+"\s*\)', table)
        self.assertSetEqual(bound_keys(), documented_keys(inputs))

    def test_manual(self):
        rows = [line.split("|") for line in controls_section("MANUAL.md").splitlines() if line.startswith("|")]
        inputs = [(row[1].strip(), row[2].strip()) for row in rows[2:]]
        # Update also handles global shortcuts. Keep text entry separate so
        # paste can't cover a missing command modifier, or vice versa.
        game = [label for label, where in inputs if where != "LAN address"]
        address = [label for label, where in inputs if where == "LAN address"]
        self.assertSetEqual(bound_keys(("Update",)), documented_keys(game))
        self.assertSetEqual(key_reads("LanSession.cs", "Edit"), documented_keys(address))
        # Check pointer modifiers independently of the same keys' tap actions.
        preview = [label for label, where in inputs if where == "Placement preview"]
        pointer = documented_keys(game, gestures_only=True) | documented_keys(preview)
        self.assertSetEqual(key_reads("FieldGame.cs", "MouseOrders"), pointer)

    def test_readme_links_to_the_only_table(self):
        section = controls_section("README.md")
        self.assertIn("(MANUAL.md#controls)", section)
        self.assertNotRegex(section, r"(?m)^\s*\|")
        self.assertNotRegex((ROOT / "README.md").read_text(), r"(?im)^\|\s*(input|keys?|shortcut)\s*\|")


if __name__ == "__main__":
    unittest.main()
