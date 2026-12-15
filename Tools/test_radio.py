"""python3 -m unittest discover -s Tools -p test_radio.py (no editor launch)."""
from collections import Counter
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

if __package__:
    from . import siltline as cli
else:
    import siltline as cli


DRIVER = """
using System;
using System.Collections.Generic;
using System.Text.Json;
using Siltline;

var runs = new Dictionary<string, object>();
foreach (var mode in Enum.GetValues<Chatter>())
{
    var radio = new RadioDiscipline { Mode = mode };
    var voiced = new List<string>();
    bool Send(Say say, int unit, int at)
    {
        float now = at * Skirmish.Step;
        if (!radio.Admit(say, unit, at, SquadVoices.Priority(say), now)) return false;
        radio.Aired(say, unit, now);
        voiced.Add(say.ToString());
        return true;
    }

    // One selection, staggered replies and arrivals, then a reported refusal.
    for (int i = 0; i < 10; i++) Send(Say.Order, i, 20);
    for (int i = 0; i < 10; i++) Send(Say.Ack, i, 50 + i);
    for (int i = 0; i < 10; i++) Send(Say.InPosition, i, 300 + i);
    Send(Say.Unable, 6, 340);

    for (int i = 0; i < 6; i++) Send(Say.Contact, i, 500 + i * 3);
    for (int i = 0; i < 6; i++) Send(Say.TakingFire, i, 540 + i * 3);
    Send(Say.Pinned, 1, 570);
    Send(Say.Surrounded, 2, 600);
    Send(Say.Killed, 3, 620);
    Send(Say.AmmoOut, 4, 640);
    var extras = new[] { radio.Extras(39.9f), radio.Extras(40.1f) };
    var cuts = new[] { radio.CutsIn(5, 1), radio.CutsIn(3, 1), radio.CutsIn(5, 4) };
    bool renewed = Send(Say.Contact, 7, 960);
    runs[mode.ToString()] = new { voiced, radio.Held, renewed, extras, cuts };
}

// Measure when the next unit can speak after the first waited to go on air.
var gaps = new Dictionary<string, int>();
foreach (var say in new[] { Say.Contact, Say.TakingFire, Say.Hit, Say.Home, Say.Back,
                            Say.AmmoLow, Say.Spent, Say.Quiet, Say.InPosition })
{
    var radio = new RadioDiscipline();
    int priority = SquadVoices.Priority(say);
    radio.Admit(say, 1, 20, priority, 1);
    radio.Aired(say, 1, 5);
    int gap = 0;
    while (gap <= 20 && !radio.Admit(say, 2, (5 + gap) * Production.TicksPerSecond, priority, 5 + gap))
        gap++;
    gaps[say.ToString()] = gap;
}
Console.WriteLine(JsonSerializer.Serialize(new { runs, gaps }));
"""


class RadioTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # compile validates the saved assemblies and only rebuilds stale ones.
        subprocess.run([sys.executable, cli.__file__, "compile"], check=True)
        dotnet, csc = cli.compiler()
        packs = Path(dotnet).parent/"packs/Microsoft.NETCore.App.Ref"
        refs = sorted(packs.glob("*/ref/net*"))[-1]
        with tempfile.TemporaryDirectory(dir=cli.LOGS) as tmp:
            root = Path(tmp)
            game = root/"Assembly-CSharp.dll"
            shutil.copyfile(cli.LOGS/"compile/editor"/game.name, game)
            # The editor assembly is a friend of the game, so use its real Priority().
            driver = root/"Assembly-CSharp-Editor.dll"
            source = root/"Radio.cs"
            source.write_text(DRIVER)
            subprocess.run(cli.NICE+[dotnet, csc, "-nologo", f"-out:{driver}", f"-r:{game}",
                                     *[f"-r:{lib}" for lib in refs.glob("*.dll")], str(source)], check=True)
            shutil.copyfile(Path(csc).with_suffix(".runtimeconfig.json"), driver.with_suffix(".runtimeconfig.json"))
            output = subprocess.check_output(cli.NICE+[dotnet, str(driver)], text=True)
        results = json.loads(output)
        cls.runs, cls.gaps = results["runs"], results["gaps"]
        print("Radio voiced calls / " + " / ".join(
            f"{mode} {len(run['voiced'])}" for mode, run in cls.runs.items()), flush=True)

    def test_voiced_calls(self):
        full = Counter(Order=10, Ack=10, InPosition=10, Unable=1, Contact=7, TakingFire=6,
                       Pinned=1, Surrounded=1, Killed=1, AmmoOut=1)
        reduced = Counter(Order=1, Ack=1, InPosition=1, Unable=1, Contact=2, TakingFire=1,
                          Pinned=1, Surrounded=1, Killed=1, AmmoOut=1)
        urgent = Counter(Unable=1, Pinned=1, Surrounded=1)
        for mode, expected in (("Full", full), ("Reduced", reduced), ("Urgent", urgent)):
            with self.subTest(mode=mode):
                run = self.runs[mode]
                self.assertEqual(Counter(run["voiced"]), expected)
                self.assertEqual(run["renewed"], mode != "Urgent")
                self.assertEqual(run["Held"] + len(run["voiced"]), sum(full.values()))

    def test_default_cooldowns_from_playback(self):
        self.assertEqual(self.gaps, dict(Contact=20, TakingFire=12, Hit=8, InPosition=15,
                                         Home=20, Back=20, AmmoLow=20, Spent=20, Quiet=20))

    def test_extras_and_interruptions(self):
        for mode in ("Full", "Reduced", "Urgent"):
            with self.subTest(mode=mode):
                run = self.runs[mode]
                self.assertEqual(run["extras"], [mode == "Full", mode != "Urgent"])
                self.assertEqual(run["cuts"], [True, mode == "Full", False])
