using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class DiagnosticsChecks
    {
        const int Hz=Production.TicksPerSecond, VacancySeconds=90;

        [Serializable]
        sealed class Detail
        {
            public string k;
            public int a,b;
            public float t,x;
        }

        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Diagnostics: "+detail);
        }

        internal static string Run(Vale vale)
        {
            string folder=Path.Combine(Path.GetTempPath(),"siltline-diagnostics-"+Guid.NewGuid().ToString("N"));
            using var lan=new LanSession();
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
            try
            {
                string[] check=Application.isBatchMode ? Array.Empty<string>() : new[]{"-check-diagnostics"};
                using (var batch=new MatchWatch(lan,true,check))
                {
                    Require(!batch.Enabled,"unnamed check output enabled");
                    batch.BeginMatch(game);
                    batch.Mark();
                    batch.EndMatch("left");
                }
                var args=new[]{"-siltline-diagnostics",folder};
                using var watch=new MatchWatch(lan,false,args);
                var reports=new List<MatchReport>();
                watch.MatchClosed+=reports.Add;
                watch.BeginMatch(game);
                watch.Mark();
                watch.EndMatch("left");
                Require(!watch.Enabled && !Directory.Exists(folder) && reports.Count==0,"disabled start wrote a report");

                watch.SetEnabled(true);
                watch.BeginMatch(game);
                watch.SetEnabled(false);
                watch.SetEnabled(false);
                Require(!Directory.Exists(folder),"opting out created storage for a discarded match");
                watch.SetEnabled(true);
                watch.EndMatch("left");
                string matches=Path.Combine(folder,"matches.ndjson"), summary=Path.Combine(folder,"summary.txt");
                Require(reports.Count==0 && !File.Exists(matches) && !File.Exists(summary),"opt-out closed a partial match");
                watch.Clear();

                var host=new GameObject("Diagnostics check");
                var voices=new SquadVoices(game,host.transform);
                long allocations;
                try
                {
                    int sent=game.Headquarters.Net.Serial;
                    watch.BeginMatch(game,voices);
                    watch.SetEnabled(true);
                    var unit=PairedOpening(watch,game,voices);
                    allocations=Stationary(watch,game,voices,unit);
                    sent=game.Headquarters.Net.Serial-sent;
                    watch.Mark();
                    Require(Events(folder).Exists(e=>e.k=="player_mark"),"mark did not flush immediately");
                    watch.EndMatch("left");
                    Require(reports.Count==1 && reports[0].outcome=="left","shutdown did not relay exactly once");
                    VerifyReport(reports[0],voices.Spoken,matches,summary);
                    var events=Events(folder);
                    Require(sent>voices.Spoken && events.Exists(e=>e.k=="radio_traffic" && e.a==sent && e.b==sent),
                        "sent calls missing or counted twice");
                    var empty=events.FindAll(e=>e.k=="objective_empty" && e.a==0);
                    var regained=events.FindAll(e=>e.k=="objective_regained" && e.a==0);
                    Require(empty.Count==1 && regained.Count==1,"missing or duplicate vacancy or recovery");
                    Require(empty[0].x==Town.Grace && regained[0].x==VacancySeconds &&
                        regained[0].t-empty[0].t==VacancySeconds-Town.Grace,"vacancy or recovery timing");
                    Require(events.FindAll(e=>e.k=="unit_stuck" && e.a==unit.Id && e.x>=30).Count==1,"new group's stalled order");
                    Require(events.Exists(e=>e.k=="truck_order_failed" && e.a==(int)Request.Assign),"failed assignment");
                    Require(events.FindAll(e=>e.k=="truck_retry").Count==1,"blocked route missed or counted repeatedly");
                    Require(events.Exists(e=>e.k=="ui_backtrack" && e.a==(int)Panel.Guide),"quick return from guide");
                    Require(events.Exists(e=>e.k=="match_stall" && e.x>=180),"stall threshold");
                }
                finally
                {
                    voices.Dispose();
                    UnityEngine.Object.DestroyImmediate(host);
                }
                watch.SetEnabled(false);
                watch.Clear();
                Require(!File.Exists(matches) && !File.Exists(summary) && Events(folder).Count==0,"clear while disabled");
                using var blocked=new MatchWatch(lan,true,new[]{args[0],folder,"-siltline-no-diagnostics"});
                blocked.SetEnabled(true);
                blocked.BeginMatch(game);
                blocked.Mark();
                blocked.EndMatch("left");
                Require(!blocked.Enabled && !File.Exists(matches) && Events(folder).Count==0,"launch opt-out overridden");
                return $"LAN peers matched, {allocations} GC.Alloc events in frame and progress samples";
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder,true);
            }
        }

        static Group PairedOpening(MatchWatch watch,Skirmish game,SquadVoices voices)
        {
            var peer=new Skirmish(game.Map.Layout,game.Rules,17);
            // Join after observation starts. The two peers take the same orders,
            // but only one receives frame callbacks and plays the radio.
            var team=game.StageCheck(1,Role.Line,game.Map.Yard,"Squad 02");
            peer.StageCheck(1,Role.Line,peer.Map.Yard,"Squad 02");
            var driver=game.StageCheck(1,Role.Hauler,game.Towns[0].Center);
            peer.StageCheck(1,Role.Hauler,peer.Towns[0].Center);
            var unit=game.Groups[team.Id];
            var goal=game.Towns[game.Towns.Count/2].Center;
            Require(game.Move(unit,goal) && peer.Move(peer.Groups[unit.Id],goal),"move refused");
            watch.Order(Request.Move,null);
            for (int i=0;i<8*Hz;++i)
            {
                game.Tick();
                peer.Tick();
                voices.Update(false,Skirmish.Step);
                watch.Frame(0,16,false,.5,1,1,0,voices);
                Require(game.LanFingerprint()==peer.LanFingerprint(),"observation changed LAN state");
            }
            Require(unit.ActiveOrder && voices.Spoken>0,"opening did not exercise movement and speech");

            var truck=game.Groups[driver.Id];
            var invalid=new BattleOrder(Request.Assign,truck){ Source=game.Sites[0], Site=game.Sites[0] };
            for (int i=0;i<3;i++)
            {
                var receipt=invalid.Apply(game);
                Require(!receipt.Ok,"truck accepted its own pickup site as destination");
                watch.Order(invalid.Kind,receipt.Error);
                watch.Result(receipt.Error);
            }
            Require(game.AssignSupply(truck,game.Sites[0],target:unit)==null,"could not assign the new truck");
            truck.Supply.Stage=SupplyStage.Blocked;
            truck.Supply.RetryAt=game.Ticks+2*Hz;
            watch.Push(Panel.Guide);
            watch.Back(Panel.Guide);
            // Leave this traffic queued. A call sent and a line heard are different observations.
            for (int i=0;i<60;++i) game.Headquarters.Net.Order(unit,game.Ticks,Tasking.Move);
            return unit;
        }

        static long Stationary(MatchWatch watch,Skirmish game,SquadVoices voices,Group unit)
        {
            // The replay clock holds the actual move in place. Advance the real
            // flag through capture, abandonment and recapture, then leave it alone.
            var town=game.Towns[0];
            // Both captures take the same time. Start the second one 90 s after the first.
            int capturedAgain=Town.Seconds+VacancySeconds;
            var position=unit.Position;
            using var counter=new AllocationCheck();
            long allocations=0;
            int ticks=0;
            for (int i=1;i<=(capturedAgain+182)*Hz;++i)
            {
                game.AdvancePoseClock();
                if (i%Hz==0 && i/Hz<=capturedAgain)
                    town.Advance(i/Hz<=Town.Seconds || i/Hz>VacancySeconds,false);
                // At 4x the first frame to see grace expire can be three ticks late.
                ++ticks;
                if (town.VacantSeconds==Town.Grace && ticks<FieldGame.MaxSpeed) continue;
                // Keep the real-time interval below one disk flush, including
                // several heap samples. Growth and first calls ran in the opening.
                counter.Start();
                watch.Frame(i*.0005,16,false,.5,1,ticks,0,voices);
                allocations+=counter.Stop();
                ticks=0;
            }
            Require(unit.Position==position && town.Owner==1,"stationary fixture did not recover the flag");
            Require(allocations==0,$"{allocations} GC.Alloc events in frame and progress samples");
            return allocations;
        }

        static List<Detail> Events(string folder)
        {
            var events=new List<Detail>();
            foreach (var path in Directory.GetFiles(folder,"events-*.ndjson"))
                foreach (var line in File.ReadLines(path)) events.Add(JsonUtility.FromJson<Detail>(line));
            return events;
        }

        static void VerifyReport(MatchReport report,int spoken,string matches,string summary)
        {
            Require(report.radio_peak_per_minute==spoken && spoken>0,"queued traffic counted as spoken lines");
            Require(report.stalls==1,"stall count");
            Require(report.objective_empty_minutes==2,"90 s vacant did not round to two minutes");
            Require(report.truck_order_failures==3 && report.ui_repeat_failures==1,"failed order or repeat count");
            Require(report.frame_p95_ms==16 && report.sim_frame_p99_ms==.5f,"frame timing");
            var json=JsonUtility.ToJson(report);
            const string keys="build platform session district battle_mode difficulty outcome minutes stalls "+
                "objective_empty_minutes order_failures truck_order_failures radio_peak_per_minute lan_failure "+
                "ui_repeat_failures frame_p95_ms frame_p99_ms slow_frame_pct sim_frame_p99_ms heap_peak_mb";
            foreach (var key in keys.Split(' ')) Require(json.Contains("\""+key+"\":"),"missing report field "+key);
            var lines=File.ReadAllLines(matches);
            Require(lines.Length==1 && JsonUtility.ToJson(JsonUtility.FromJson<MatchReport>(lines[0]))==json,
                "saved result differs from the relayed report");
            Require(!string.IsNullOrWhiteSpace(File.ReadAllText(summary)),"empty match summary");
        }
    }

    // The editor's Boehm runtime stubs GetAllocatedBytesForCurrentThread.
    // Count GC.Alloc events on this thread as Unity Test Framework does.
    internal sealed class AllocationCheck : IDisposable
    {
        ProfilerRecorder recorder=new(ProfilerCategory.Memory,"GC.Alloc",1,
            ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);

        internal AllocationCheck()
        {
            try
            {
                if (!recorder.Valid) throw new InvalidOperationException("GC.Alloc recorder unavailable");
                // Warm the recording path before testing a real allocation and a clean interval.
                Start();
                Stop();
                Start();
                GC.KeepAlive(new object());
                long positive=Stop();
                Start();
                GC.KeepAlive(this);
                long recovery=Stop();
                if (positive<=0 || recovery!=0)
                    throw new InvalidOperationException($"GC.Alloc controls failed (new object {positive}, "+
                        $"existing object {recovery}, Profiler.enabled={UnityEngine.Profiling.Profiler.enabled})");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Start()
        {
            recorder.Reset();
            recorder.Start();
        }

        internal long Stop()
        {
            recorder.Stop();
            // Stop flushes one aggregate even for an empty interval.
            if (recorder.Count!=1) throw new InvalidOperationException("GC.Alloc recorder missing interval sample");
            return recorder.GetSample(0).Count;
        }

        public void Dispose() => recorder.Dispose();
    }
}
