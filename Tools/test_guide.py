"""Check the two player references against live input bindings, without Unity."""
from pathlib import Path
import re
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
    }
    return aliases.get(name, name.capitalize())


def bound_keys():
    game = (SCRIPTS / "FieldGame.cs").read_text()
    camera = (SCRIPTS / "View/FieldCamera.cs").read_text()
    orders = game.split("void KeyboardOrders(", 1)[1].split("\n        }", 1)[0]
    orders = re.sub(r"//.*", "", orders)
    names = re.findall(r"\bk\.(\w+)Key\.(?:wasPressedThisFrame|wasReleasedThisFrame|isPressed)", orders)
    # Camera motion and the modifiers on pointer orders live outside KeyboardOrders.
    names += re.findall(r"Held\(key,\s*Key\.(\w+)\)", camera)
    mouse = game.split("void MouseOrders(", 1)[1].split("\n        }", 1)[0]
    names += re.findall(r"\bk\.(\w+)Key\.isPressed", mouse)
    keys = {display_name(name) for name in names}
    for digit, index in re.findall(r"k\[Key\.Digit(\d)(?:\s*\+\s*(\w+))?\]\.wasPressedThisFrame", orders):
        # The roster loop uses Digit1 + i. Read its upper bound so a shorter
        # or longer range changes what the reference must cover.
        count = 1
        if index:
            count = int(re.search(rf"\b{index}\s*<\s*(\d+)", orders)[1])
        keys.update(str(int(digit) + i) for i in range(count))
    return keys


def documented_keys(inputs):
    keys = set()
    groups = {
        "WASD": "WASD", "1-9": "123456789",
        "Arrows": ("Up Arrow", "Down Arrow", "Left Arrow", "Right Arrow"),
    }
    gestures = {"Click", "Drag", "Double-click", "Middle-drag", "Right-click", "Right-drag", "Wheel"}
    for label in inputs:
        for option in label.split(" / "):
            # Split Shift+N, but keep the plus in Num+.
            for key in re.split(r"\+(?=.)", option):
                if key not in gestures:
                    keys.update(groups.get(key, (key,)))
    return keys


def controls_section(path):
    return (ROOT / path).read_text().split("\n## Controls\n", 1)[1].split("\n## ", 1)[0]


class GuideTests(unittest.TestCase):
    def test_field_guide(self):
        source = (SCRIPTS / "View/Briefing.cs").read_text()
        table = source.split("[] controls =", 1)[1].split("};", 1)[0]
        inputs = re.findall(r'\(\s*"([^"]+)"\s*,\s*"[^"]+"\s*\)', table)
        self.assertSetEqual(bound_keys(), documented_keys(inputs))

    def test_manual(self):
        rows = [line.split("|") for line in controls_section("MANUAL.md").splitlines() if line.startswith("|")]
        inputs = [row[1].strip() for row in rows[2:]]
        self.assertSetEqual(bound_keys(), documented_keys(inputs))

    def test_readme_links_to_the_only_table(self):
        section = controls_section("README.md")
        self.assertIn("(MANUAL.md#controls)", section)
        self.assertNotRegex(section, r"(?m)^\s*\|")
        self.assertNotRegex((ROOT / "README.md").read_text(), r"(?im)^\|\s*(input|keys?|shortcut)\s*\|")


if __name__ == "__main__":
    unittest.main()
