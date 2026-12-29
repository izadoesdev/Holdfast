"""python3 -m unittest discover -s Tools -p test_diagnostics.py (compiler only, no editor)."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

if __package__:
    from . import siltline as cli
else:
    import siltline as cli


HARNESS = r'''
using System;
using System.IO;
using System.Text.Json;
using Siltline;
using UnityEngine;

namespace UnityEngine
{
    internal static class JsonUtility
    {
        static readonly JsonSerializerOptions Options = new() { IncludeFields=true };
        internal static string ToJson<T>(T value) => JsonSerializer.Serialize(value,Options);
        internal static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json,Options);
    }
}

class Harness
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void Sample(FieldDiagnostics d, int i)
    {
        d.Record(new DiagEvent { Kind=DiagKind.TruckOrderFailed, A=i, Code=73, Warn=true });
        d.Frame(31,false,1.7f,2,3,i,4096);
        d.RadioCall(i*.1f);
        d.RadioTraffic(i*.05f);
    }

    static void Main(string[] args)
    {
        string folder = args[1], mode = args[0];
        DateTime now = new DateTime(2026,12,15,12,30,45,DateTimeKind.Utc);
        var facts = new MatchReport { build="1.2", platform="OSXPlayer", session="solo",
            district="Alder", battle_mode="TownControl", difficulty="Regular" };
        bool flood = mode=="rotate";
        using var d = new FieldDiagnostics(mode=="off" ? null : folder, () => now,
            maxFileBytes:flood ? 512 : 512*1024, maxFiles:flood ? 3 : 8);
        int warnings = 0, closed = 0;
        d.Warning += message => { ++warnings; Console.Error.WriteLine(message); };
        d.MatchClosed += report => { ++closed; Console.WriteLine(JsonUtility.ToJson(report)); };
        void Event(DiagKind k, int a=0, float t=0, float x=0, bool warn=false, ushort code=0) =>
            d.Record(new DiagEvent { Kind=k, A=a, Seconds=t, X=x, Warn=warn, Code=code, Frame=42 });

        if (mode=="startup") { Check(d.Enabled,"startup failed"); return; }
        if (mode=="clear")
        {
            d.BeginMatch(facts);
            Event(DiagKind.PlayerMark);
            d.Flush();
            d.Clear();
            Check(!d.InMatch && d.Summary=="","state survived clear");
            return;
        }
        if (mode=="off" || mode=="idle")
        {
            Check(d.EndMatch("won",10).build==null && closed==0,"spurious report");
            if (mode=="off") { d.BeginMatch(facts); Sample(d,1); d.EndMatch("won",1); d.Clear(); }
            Check(!d.InMatch && closed==0,"unexpected match");
            return;
        }
        if (mode=="blocked")
        {
            using (File.Open(Path.Combine(folder,"matches.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None))
            {
                for (int i=1;i<=6;i++) { d.BeginMatch(facts); d.EndMatch("left",60*i); }
                Check(warnings==1 && d.Enabled && !File.Exists(Path.Combine(folder,"matches.ndjson")),"busy lock");
            }
            // The other player releases its lock by removing the file.
            File.Delete(Path.Combine(folder,"matches.lock"));
            d.Flush();
            d.Flush();
            return;
        }
        if (mode=="writer")
        {
            facts.build=args[2];
            for (int i=1;i<=10;i++)
            {
                d.BeginMatch(facts);
                Event(DiagKind.PlayerMark,i);
                d.EndMatch("draw",i*60);
                Check(d.Enabled,"writer disabled");
            }
            return;
        }
        if (mode=="local")
        {
            for (int i=0;i<4;i++)
            {
                d.BeginMatch(facts);
                d.Frame(i==3 ? 26 : 20,false,1,2,1,0,0);
                d.EndMatch("won",60);
            }
            return;
        }
        if (mode=="private") { facts.build="/home/private"; facts.platform=new string('a',33); facts.session=@"a\b"; }
        d.BeginMatch(facts);
        if (mode=="io")
        {
            Event(DiagKind.PlayerMark);
            d.Flush();
            d.Flush();
            d.Clear();
            d.Dispose();
            Check(!d.Enabled && warnings==1,"IO failure was not isolated");
            return;
        }
        Check(d.InMatch,"no match");
        if (mode=="allocations")
        {
            for (int i=0;i<10000;i++) Sample(d,i);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i=10000;i<110000;i++) Sample(d,i);
            long allocated = GC.GetAllocatedBytesForCurrentThread()-start;
            Check(allocated==0,$"allocated {allocated} bytes");
            d.Clear();
            return;
        }
        if (mode=="stats")
        {
            for (int i=1;i<=100;i++)
                d.Frame(i<=60 ? 10 : i<=95 ? 25 : i<=99 ? 31 : 100,false,
                    i<=98 ? 1 : i==99 ? 3.36f : 8,2,3,i/25,(long)i<<20);
            for (int i=0;i<100;i++) d.Frame(999,true,55,0,0,200,1000L<<20);
            Event(DiagKind.MatchStall);
            Event(DiagKind.ObjectiveEmpty,0,45,45);
            Event(DiagKind.ObjectiveEmpty,1,75,45);
            Event(DiagKind.ObjectiveRegained,0,90,90);
            Event(DiagKind.OrderFailed);
            ushort code=FieldDiagnostics.Code("Route \"Café\" 123 blocked");
            Check(code!=0 && code==FieldDiagnostics.Code("Route \"Café\" 4 blocked"),"unstable code");
            Event(DiagKind.TruckOrderFailed,1,code:code);
            d.Flush();
            Event(DiagKind.TruckOrderFailed,1,code:code);
            Event(DiagKind.LanFailed,(int)LanFailure.Timeout);
            Event(DiagKind.LanFailed,(int)LanFailure.MapMismatch);
            Event(DiagKind.UiRepeatFailure,3,code:code);
            Check(d.EndMatch("won",120).heap_peak_mb==100 && closed==1,"close failed");
            Check(d.Summary.Contains("10/25/31 ms") && d.Summary.Contains("GC 4"),"median or collections");
            d.EndMatch("draw",30);
            Check(d.Summary==File.ReadAllText(Path.Combine(folder,"summary.txt")) && closed==1,"duplicate close");
            d.BeginMatch(facts);
            d.EndMatch("left",1);
            return;
        }
        if (mode=="bursts")
        {
            // More distinct arrivals than the initial queue size. Exactly
            // 60 seconds later the oldest tick must no longer count.
            for (int i=0; i<2; i++)
            {
                for (int j=0;j<120;j++)
                {
                    float at=i*60+j*.5f;
                    d.RadioCall(at);
                    d.RadioTraffic(at);
                    d.RadioTraffic(at);
                }
            }
            for (int j=0;j<100;j++) d.RadioCall(300);
            var error=FieldDiagnostics.Code("Road blocked");
            Event(DiagKind.TruckOrderFailed,code:error);
            Event(DiagKind.TruckOrderFailed,code:error);
            d.EndMatch("left",301);
            Check(d.Summary.Contains("2 × Road blocked"),"missing truck error count");
            d.BeginMatch(facts);
            d.RadioCall(1);
            Event(DiagKind.TruckOrderFailed,code:FieldDiagnostics.Code("No free truck"));
        }
        if (mode=="radio" || mode=="traffic")
        {
            for (int i=0;i<90;i++) d.RadioTraffic(i*.05f);
            d.RadioTraffic(60);
            if (mode=="radio")
            {
                for (int i=0;i<30;i++) d.RadioCall(59.25f);
                d.RadioCall(60.1f);
                d.RadioCall(119.25f);
                for (int i=0;i<45;i++) d.RadioCall(121.7f);
            }
        }
        if (mode=="warning")
        {
            void Warn(int a, int elapsed)
            {
                now = now.AddSeconds(elapsed);
                Event(DiagKind.UnitStuck,a,(float)now.TimeOfDay.TotalSeconds,warn:true);
                d.Flush();
            }
            Warn(1,0); Warn(2,9); Warn(1,10); Warn(2,1);
            Check(warnings==2,"dedupe or cooldown");
            d.EndMatch("left",60);
            d.BeginMatch(facts);
            Warn(1,10);
            Check(warnings==3,"warning not reset");
        }
        if (mode=="clear-baseline") { d.Clear(); d.BeginMatch(facts); }
        if (mode=="baseline" || mode=="clear-baseline")
            d.Frame(int.Parse(args[2]),false,1,2,1,0,0);
        if (mode=="rotate" || mode=="overflow")
        {
            ushort code=FieldDiagnostics.Code("Depot 17 unavailable");
            for (int i=0;i<3000;i++) Event(DiagKind.TruckOrderFailed,i,code:code);
        }
        if (mode=="active")
        {
            d.Flush();
            using (var other=new FieldDiagnostics(folder,()=>now)) other.Clear();
            Check(Directory.GetFiles(folder,"events-*.ndjson").Length==1,"deleted active log");
        }
        d.EndMatch("draw",120);
        Check(d.Enabled && !d.InMatch,"failed to save match");
    }
}
'''


class DiagnosticsTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        try:
            dotnet, csc = cli.compiler()
        except cli.Failure as error:
            raise unittest.SkipTest(str(error)) from error
        if not Path(dotnet).exists():
            raise unittest.SkipTest("Unity's .NET SDK is absent")
        pack = sorted((Path(dotnet).parent/"packs/Microsoft.NETCore.App.Ref").glob("*/ref/net*"))[-1]
        temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(temp.cleanup)
        root = Path(temp.name)
        harness = root/"Harness.cs"
        harness.write_text(HARNESS)
        shutil.copyfile(Path(csc).with_name("csc.runtimeconfig.json"), root/"Harness.runtimeconfig.json")
        cls.app = [dotnet, str(root/"Harness.dll")]
        subprocess.run([dotnet, csc, "-nologo", "-optimize+", "-langversion:9", "-out:"+cls.app[1],
                        *["-r:"+str(ref) for ref in pack.glob("*.dll")],
                        str(cli.ROOT/"Assets/Scripts/FieldDiagnostics.cs"), str(harness)], check=True)

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)/"diagnostics"
        self.matches = self.folder/"matches.ndjson"
        self.summary = self.folder/"summary.txt"

    def run_case(self, mode, *args):
        result = subprocess.run([*self.app, mode, self.folder, *map(str, args)], capture_output=True, text=True, timeout=20)
        self.assertEqual(result.returncode, 0, result.stderr)
        return [json.loads(line) for line in result.stdout.splitlines()], result.stderr.splitlines()

    def events(self):
        return [json.loads(line) for path in self.folder.glob("events-*.ndjson")
                for line in path.read_text().splitlines()]

    def history(self):
        return [json.loads(line) for line in self.matches.read_text().splitlines()]

    def seed(self, values):
        self.folder.mkdir(exist_ok=True)
        self.matches.write_text("".join(json.dumps(dict(day="2026-12-15", platform="OSXPlayer", build="1.2",
                                                       district="Alder", frame_p95_ms=p))+"\n" for p in values))

    def test_disabled_and_no_match_do_not_create_files(self):
        for mode in ("idle", "off"):
            self.assertEqual(self.run_case(mode), ([], []))
        self.assertFalse(self.folder.exists())

    def test_io_failure(self):
        self.folder.write_text("foreign")
        _, warnings = self.run_case("io")
        self.assertEqual(len(warnings), 1)
        self.assertNotIn(str(self.folder), warnings[0])
        self.assertEqual(self.folder.read_text(), "foreign")

    def test_aggregates_gaps_and_reset(self):
        (first, second), _ = self.run_case("stats")
        self.assertEqual(first, dict(build="1.2", platform="OSXPlayer", session="solo", district="Alder",
                                    battle_mode="TownControl", difficulty="Regular", outcome="won", minutes=2,
                                    stalls=1, objective_empty_minutes=3, order_failures=1, truck_order_failures=2,
                                    radio_peak_per_minute=0, lan_failure="map_mismatch", ui_repeat_failures=1,
                                    frame_p95_ms=25, frame_p99_ms=31, slow_frame_pct=5, sim_frame_p99_ms=3.4,
                                    heap_peak_mb=100))
        self.assertEqual(second["lan_failure"], "none")
        self.assertTrue(all(v == 0 for v in second.values() if isinstance(v, (int, float))))
        self.assertEqual(self.history(), [dict(report, day="2026-12-15") for report in (first, second)])
        codes = [e for e in self.events() if e["k"] == "code"]
        self.assertEqual(len(codes), 1)
        self.assertEqual(codes[0]["m"], 'Route "Café"  blocked')
        self.assertTrue(all(e["c"] == codes[0]["c"] for e in self.events() if e["k"] == "truck_order_failed"))

    def test_report_strings_have_no_paths_or_long_values(self):
        (report,), _ = self.run_case("private")
        for value in report.values():
            if isinstance(value, str):
                self.assertLessEqual(len(value), 32)
                self.assertNotRegex(value, r"[/\\]")

    def test_rate_limit_and_deduplication(self):
        _, warnings = self.run_case("warning")
        self.assertEqual(len(warnings), 3)
        self.assertEqual(sum(e["w"] for e in self.events()), 5)

    def test_bursts_expire_and_sparse_counts_reset(self):
        reports, _ = self.run_case("bursts")
        self.assertEqual([r["radio_peak_per_minute"] for r in reports], [120, 1])
        self.assertEqual([(e["a"], e["b"]) for e in self.events() if e["k"] == "radio_traffic"], [(240, 480)])
        self.assertNotIn("Road blocked", self.summary.read_text())
        self.assertIn("1 × No free truck", self.summary.read_text())

    def test_independent_radio_clocks(self):
        (quiet,), warnings = self.run_case("traffic")
        self.assertEqual((quiet["radio_peak_per_minute"], warnings), (0, []))
        (busy,), warnings = self.run_case("radio")
        self.assertEqual((busy["radio_peak_per_minute"], len(warnings)), (46, 1))
        traffic = [e for e in self.events() if e["k"] == "radio_traffic"]
        self.assertEqual([(e["a"], e["b"]) for e in traffic], [(90, 91)]*2)
        self.assertEqual([e["a"] for e in self.events() if e["k"] == "radio_burst"], [31, 31])
        self.assertIn("46/min", self.summary.read_text())
        self.assertIn("90/game-min", self.summary.read_text())

    def test_performance_baseline(self):
        for history, current, expected in [([20]*3, 26, True), ([20]*3, 22, False), ([20]*2, 26, False),
                                           ([20]*3, 25, False), ([2]*3, 3, False), ([40]*6+[18,20,20,21,80], 26, True)]:
            with self.subTest(history=history, current=current):
                self.seed(history)
                _, warnings = self.run_case("baseline", current)
                self.assertEqual(bool(warnings), expected)
                self.assertEqual("regression" in self.summary.read_text().lower(), expected)
                if expected:
                    event = next(e for e in self.events() if e["k"] == "perf_regression")
                    self.assertEqual((event["a"], event["x"], event["w"]), (200, current, True))

    def test_baseline_separates_settings_and_tracks_new_matches(self):
        self.seed([20, 20])
        previous = self.history()[0]
        with self.matches.open("a") as file:
            for key in ("build", "platform", "district"):
                file.write(json.dumps({**previous, key: "other"})+"\n")
        self.assertEqual(self.run_case("baseline", 26)[1], [])
        self.run_case("clear")
        reports, warnings = self.run_case("local")
        self.assertEqual(len(reports), 4)
        self.assertEqual(len(warnings), 1)
        self.assertEqual(sum(e["k"] == "perf_regression" for e in self.events()), 1)

    def test_age_count_and_clear(self):
        self.seed(range(210))
        recent = self.matches.read_text().splitlines()[-1]
        with self.matches.open("a") as file:
            file.write(recent.replace("2026-12-15", "2026-11-01")+'\n{}\nbroken\n')
        self.summary.write_text("old")
        os.utime(self.summary, (1, 1))
        old = self.folder/"events-20261101-152502-1.ndjson"
        old.write_text("{}")
        others = ["events-custom.ndjson", "events-20260101-000001-user.ndjson", "matches.txt", "private.txt"]
        for name in others:
            (self.folder/name).write_text("keep")
        self.run_case("startup")
        self.assertFalse(old.exists() or self.summary.exists())
        self.assertEqual([r["frame_p95_ms"] for r in self.history()], list(range(10, 210)))
        self.run_case("baseline", 10)
        self.assertEqual(len(self.history()), 200)
        self.assertEqual(self.history()[0]["frame_p95_ms"], 11)
        self.run_case("clear")
        self.assertSetEqual({p.name for p in self.folder.iterdir()}-{"matches.lock"}, set(others))
        for name in others:
            self.assertEqual((self.folder/name).read_text(), "keep")
        self.seed([20]*3)
        self.run_case("clear-baseline", 40)
        self.assertNotIn("regression", self.summary.read_text().lower())

    def test_rotation_flood(self):
        (report,), _ = self.run_case("rotate")
        paths = list(self.folder.glob("events-*.ndjson"))
        self.assertEqual(len(paths), 3)
        self.assertLessEqual(sum(p.stat().st_size for p in paths), 3*512)
        for path in paths:
            self.assertLessEqual(path.stat().st_size, 512)
            rows = [json.loads(line) for line in path.read_text().splitlines()]
            if any(e["k"] == "truck_order_failed" for e in rows):
                self.assertEqual(sum(e["k"] == "code" for e in rows), 1)
        self.assertEqual(report["truck_order_failures"], 3000)
        self.assertIn("3000 × Depot", self.summary.read_text())

    def test_ring_overflow_is_visible(self):
        self.run_case("overflow")
        events = self.events()
        dropped = sum(e["dropped"] for e in events if e["k"] == "dropped")
        self.assertGreater(dropped, 0)
        self.assertEqual(dropped+sum(e["k"] not in ("code", "dropped") for e in events), 3002)

    def test_hot_paths_allocate_nothing(self):
        self.run_case("allocations")

    def test_busy_history_retries_and_bounds_queue(self):
        self.folder.mkdir()
        _, warnings = self.run_case("blocked")
        self.assertEqual(len(warnings), 1)
        self.assertEqual([r["minutes"] for r in self.history()], [3, 4, 5, 6])

    def test_stale_lock_is_recovered_and_released(self):
        # A crashed player leaves its lock behind. Unity's runtimes don't enforce
        # FileShare across processes, so the lock is the file itself.
        self.folder.mkdir()
        lock = self.folder/"matches.lock"
        lock.write_text("")
        os.utime(lock, (1, 1))
        _, warnings = self.run_case("writer", 0)
        self.assertEqual(warnings, [])
        self.assertEqual([r["minutes"] for r in self.history()], list(range(1, 11)))
        self.assertFalse(lock.exists())

    def test_clear_skips_open_writer(self):
        self.run_case("active")
        self.assertEqual([e["k"] for e in self.events()], ["match_start", "match_end"])

    def test_four_players_share_history(self):
        self.folder.mkdir()
        writers = [subprocess.Popen([*self.app, "writer", self.folder, str(i)], stdout=subprocess.PIPE,
                                    stderr=subprocess.PIPE, text=True) for i in range(4)]
        lost = set()
        for i, process in enumerate(writers):
            output, errors = process.communicate(timeout=20)
            self.assertEqual(process.returncode, 0, errors)
            self.assertEqual(len(output.splitlines()), 10)
            if errors:
                self.assertIn("history busy", errors)
                lost.add(str(i))
        reports = [(r["build"], r["minutes"]) for r in self.history()]
        self.assertTrue(reports)
        self.assertEqual(len(reports), len(set(reports)))
        self.assertTrue(set(reports) <= {(str(i), n) for i in range(4) for n in range(1, 11)})
        for i in range(4):
            if str(i) not in lost:
                self.assertEqual([n for player, n in reports if player == str(i)], list(range(1, 11)))
        self.assertEqual(sum(e["k"] == "match_end" for e in self.events()), 40)
        self.assertEqual(len(list(self.folder.glob("events-*.ndjson"))), 4)
        self.assertFalse(list(self.folder.glob("*.tmp")))
