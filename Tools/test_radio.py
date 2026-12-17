"""python3 -m unittest discover -s Tools -p test_radio.py (no editor launch)."""
from collections import Counter
import hashlib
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
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Siltline;
using UnityEngine;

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

// Run the real queue and caption clock without a map, audio device or editor.
// Only the resource lookup fails. Its paths tell us which takes were requested.
Debug.unityLogger.logEnabled = false;
var missing = new MissingClips();
ResourcesAPI.overrideAPI = missing;
var game = (Skirmish)RuntimeHelpers.GetUninitializedObject(typeof(Skirmish));
game.Viewer = -1;
var desks = new CommandPost[2];
typeof(Skirmish).GetField("desks", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(game, desks);
CommandPost NewDesk() => desks[MatchRules.IndexOf(game.Viewer)] = new CommandPost { Net = new RadioNet() };
var desk = NewDesk();
var rows = Array.FindAll(File.ReadAllLines(args[0]), row => !row.StartsWith("Number0|"));
var voices = new SquadVoices(game, string.Join(Environment.NewLine, rows));
int heard = 0;
voices.Heard = (_, _, _, _) => heard++;
void Advance(float seconds)
{
    voices.Update(false, seconds);
    voices.Update(false, 0); // Prepare and play on consecutive frames.
}
var calls = new List<object>();
string addressedTake = null;
foreach (var (name, role) in new[] { ("Aid 01", Role.Medic), ("Rifles 01", Role.Line), ("Squad 20", Role.Line) })
{
    var unit = new Group(desk.Units.Count, name, Profile.Roster[(int)role], -1, desk.Units.Count + 1, game.Viewer);
    desk.Units.Add(unit);
    desk.Net.Order(unit, 100 + unit.Id, Tasking.Move);
    Advance(0);
    string order = voices.Caption;
    addressedTake = missing.Last;
    Advance(5);
    desk.Net.Answer(unit, 200 + unit.Id, default);
    Advance(0);
    string answer = missing.Last;
    Advance(10);
    desk.Net.Restored(unit, 300 + unit.Id);
    Advance(0);
    string report = missing.Last, caption = voices.Caption;
    voices.Update(true, 30);
    Advance(1);
    bool held = voices.Speaker == name && caption != null && voices.Caption == caption;
    Advance(10);
    bool replied = voices.Speaker == "Command" && voices.Caption != null;
    Advance(10);
    calls.Add(new { name, order, answer, report, held, replied, cleared = voices.Caption == null });
}
// Request the same connected name again, even after the first load missed.
missing.Last = null;
desk.Net.Order(desk.Units[^1], 500, Tasking.Hold);
Advance(0);
bool retried = missing.Last != null && missing.Last == addressedTake;
voices.Dispose();
var original = voices;

// A report reaches the desk at 190. The surrender reaches it at 195,
// at a different point on the handset clock in each run.
var contacts = new List<object>();
var production = new Production { Role = Role.Hauler, Source = new Site { Side = game.Viewer }, MainApproach = Vector2.right };
Section Reporter(Sighting? witness = null)
{
    int id = desk.Units.Count;
    var team = new Section(id, game.Viewer, production.Stats, $"Truck {id+1:00}", Vector2.zero, -1, null, id+1, production);
    desk.Register(team);
    team.Leader.Seen = witness;
    desk.Receive(new RollCall(team, witness?.At ?? 1), witness?.At ?? 1);
    return team;
}
void Report(Section team, int key, int at, Vector2 offset)
{
    team.Leader.Seen = new Sighting(key, at, team.Call, team.Position + offset, Vector2.up, Role.Line);
    desk.Receive(new RollCall(team, at), at);
}
bool Says(string key) => Array.Exists(rows, row => row.StartsWith(key+"|") && voices.Caption?.Contains(row.Split('|')[2]) == true);
foreach (var phase in new[] { "pending", "queued", "prepared", "playing" })
foreach (bool mixed in new[] { false, true })
{
    desk = NewDesk();
    typeof(Skirmish).GetProperty(nameof(Skirmish.Ticks)).SetValue(game, 190);
    voices = new SquadVoices(game, string.Join(Environment.NewLine, rows));
    var caller = Reporter();
    var seen = new Sighting(41, 175, caller.Call, caller.Position + Vector2.right*12, Vector2.up, Role.Line);
    var other = Reporter(phase == "playing" ? seen : null);
    caller.Leader.Seen = seen;
    if (mixed) caller.Leader.Heard = new Sighting(42, 176, caller.Call, caller.Position + Vector2.up*100, Vector2.up, Role.Hauler);
    desk.Receive(new RollCall(caller, 180), 190);
    desk.Net.Order(desk.Units[other.Id], 190, Tasking.Hold);
    if (phase == "queued") voices.Update(true, 0);
    if (phase == "prepared") voices.Update(false, 0);
    if (phase == "playing") Advance(0);
    string started = voices.Caption;
    // A newer report must never supply a new direction for the original call.
    caller.Leader.Heard = null;
    Report(caller, 43, 192, Vector2.left*60);
    desk.ConfirmSurrender(new List<int> { 41 }, seen.Position, 195, 181);
    Report(other, 44, 196, Vector2.left*60);
    Advance(0);
    string caption = voices.Caption;
    bool correct = phase == "playing" ? started == caption && Says("East")
        : mixed ? voices.Speaker == caller.Call && Says("ContactArmour") && Says("North") && Says("Hundred")
        : voices.Speaker == other.Call && Says("West");
    Advance(6);
    string following = voices.Speaker;
    Advance(14);
    var later = Reporter();
    Report(later, 45, 596, Vector2.right*12);
    Advance(0);
    contacts.Add(new { phase, mixed, started, caption, correct, following, renewed = voices.Speaker == later.Call });
    voices.Dispose();
}
Console.WriteLine(JsonSerializer.Serialize(new { runs, gaps, calls, contacts, retried, heard, original.Spoken, original.Recorded }));

class MissingClips : ResourcesAPI
{
    public string Last;
    protected override UnityEngine.Object Load(string path, Type type) { Last = path; return null; }
}
"""


class CallAudioTests(unittest.TestCase):
    def test_different_call_signs_have_distinct_audio(self):
        try:
            import soundfile
        except ImportError:
            self.skipTest("Run with the Art/voices.py environment to decode the radio bank")

        bank = cli.ROOT/"Assets/Resources/Field/Voices"
        rows = (line.split("|") for line in (bank/"Lines.txt").read_text().splitlines())
        captions = {row[0]: row[2] for row in rows if len(row) == 4}
        heard = {}
        for path in bank.glob("*/Call*.ogg"):
            caption = captions[path.stem[:-1]]  # Last digit is the take variant.
            # Ogg streams can have different serial numbers for identical audio.
            pcm, _ = soundfile.read(path, dtype="float32")
            digest = hashlib.sha256(pcm.tobytes()).digest()
            self.assertEqual(heard.setdefault(digest, caption), caption, path)
        self.assertTrue(heard)


class RadioTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # compile validates the saved assemblies and only rebuilds stale ones.
        subprocess.run([sys.executable, cli.__file__, "compile"], check=True)
        dotnet, csc = cli.compiler()
        packs = Path(dotnet).parent/"packs/Microsoft.NETCore.App.Ref"
        refs = sorted(packs.glob("*/ref/net*"))[-1]
        cls.bank = cli.ROOT/"Assets/Resources/Field/Voices"
        with tempfile.TemporaryDirectory(dir=cli.LOGS) as tmp:
            root = Path(tmp)
            game = root/"Assembly-CSharp.dll"
            compiled = cli.LOGS/"compile/editor"/game.name
            shutil.copyfile(compiled, game)
            options, _ = cli.response_options(compiled.with_suffix(".rsp"))
            for lib in cli.dependencies(options):
                if lib.name in {"Unity.Scripting.dll", "UnityEngine.CoreModule.dll", "UnityEngine.AudioModule.dll"}:
                    shutil.copy(lib, root)
            # The editor assembly is a friend of the game.
            driver = root/"Assembly-CSharp-Editor.dll"
            source = root/"Radio.cs"
            source.write_text(DRIVER)
            subprocess.run(cli.NICE+[dotnet, csc, "-nologo", f"-out:{driver}",
                                     *[f"-r:{lib}" for folder in (refs, root) for lib in folder.glob("*.dll")],
                                     str(source)], check=True)
            shutil.copyfile(Path(csc).with_suffix(".runtimeconfig.json"), driver.with_suffix(".runtimeconfig.json"))
            output = subprocess.check_output(cli.NICE+[dotnet, str(driver), cls.bank/"Lines.txt"], text=True)
        results = json.loads(output)
        cls.runs, cls.gaps = results["runs"], results["gaps"]
        cls.calls = results["calls"]
        cls.contacts = results["contacts"]
        cls.retried = results["retried"]
        cls.playback = results["Spoken"], results["Recorded"], results["heard"]
        print("Radio voiced calls / " + " / ".join(
            f"{mode} {len(run['voiced'])}" for mode, run in cls.runs.items()), flush=True)

    def test_call_signs(self):
        first, second, numbered = self.calls
        for call in (first, second):
            self.assertTrue(call["order"].startswith(f"[{call['name']}] "))
        self.assertNotEqual(Path(first["answer"]).parent, Path(second["answer"]).parent)
        self.assertTrue(numbered["order"].startswith("Squad Two 0, "))
        for call in self.calls:
            answer, report = (Path(call[key]) for key in ("answer", "report"))
            self.assertEqual(answer.parent, report.parent)
            for take in (answer, report):
                self.assertTrue((self.bank.parents[1]/take.with_suffix(".ogg")).is_file(), take)

    def test_missing_clips_keep_the_exchange(self):
        self.assertEqual(self.playback, (0, 0, 0))
        self.assertTrue(self.retried)
        for call in self.calls:
            with self.subTest(name=call["name"]):
                self.assertTrue(call["held"] and call["replied"] and call["cleared"], call)

    def test_surrender_before_playback(self):
        for case in self.contacts:
            with self.subTest(phase=case["phase"], mixed=case["mixed"]):
                self.assertEqual(case["started"] is not None, case["phase"] == "playing")
                self.assertTrue(case["correct"], case)
                self.assertEqual(case["following"], "Command", case)
                self.assertTrue(case["renewed"], case)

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


if __name__ == "__main__":
    unittest.main()
