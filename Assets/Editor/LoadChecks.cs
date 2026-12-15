using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using Part = Siltline.Timings.Part;

namespace Siltline.Editor
{
    // Main-thread budgets for the simulation under the heaviest load the checks
    // know (Skirmish.StageWorst) and in the long soak: no tick over 2 ms, a 4x
    // frame's ticks within 6 ms, a low 99th percentile, memory that stops
    // growing, and every vehicle making progress. Fails instead of letting a
    // spike or a creep in, and says which system and which search it was.
    public static class LoadChecks
    {
        const int Minutes = 4;

        public static string Run()
        {
            var vale = Vale.Load();
            ReportSnapshots(vale);
            // Mono first compiles the trench index dictionaries about 90 seconds
            // into this battle. Exercise them and the commanders on a separate
            // map before measuring the same four minutes from a fresh start.
            var warm = new Skirmish(vale);
            warm.StageWorst(12);
            for (int i = 0; i < 2*60*Production.TicksPerSecond; ++i) warm.Tick();
            var game = new Skirmish(vale);
            game.StageWorst(12);
            return Measure(game,Minutes*60*20,"worst case");
        }

        // At home in Versus neither crew receives orders or sees the other.
        // Send two fixes for the same contact through the normal report delays.
        static void ReportSnapshots(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true),seed:20967);
            var groups=new[]{game.Groups[0],game.ResidentDesk.Units[0]};
            void Observe(Vector2 offset)
            {
                foreach (var group in groups)
                {
                    var crew=game.Teams(group.Side)[group.Id];
                    var other=game.Teams(-group.Side)[0].Leader;
                    var point=game.Of(-group.Side).Yard+offset;
                    var fix=new Sighting(other.Key,game.Ticks,crew.Call,point,other.Facing,other.Team.Role);
                    crew.Leader.See(fix);
                    crew.People[1].Hear(fix);
                }
            }
            Observe(Vector2.zero);
            const int change=64, ticks=256;
            for (int i=0;i<change;i++) game.Tick();
            var held=Array.ConvertAll(groups,g=>(group:g,people:g.People,at:g.ReportedAt));
            var shift=Vector2.right*5;
            Observe(shift);
            var units=new List<Group>(game.Groups);
            units.AddRange(game.ResidentDesk.Units);
            var start=game.RollCallCounts;
            int measured=0, expected=0;
            foreach (var g in units) expected+=ticks/game.Teams(g.Side)[g.Id].ReportInterval;
            long bytes=0;
            for (int i=0;i<ticks;i++)
            {
                if (MeasureTick(game,out _,out long growth)) { bytes+=growth; ++measured; }
                // Reading live cards must not pin reports. A retained snapshot above must.
                foreach (var g in groups)
                    Require(g.Reports[0].At==g.ReportedAt,"stale member in the current report");
            }
            var end=game.RollCallCounts;
            int packets=end.sent-start.sent, fresh=end.fresh-start.fresh;
            // Mono array header: object, bounds and length (four words).
            long arrayBytes=4*IntPtr.Size*fresh+UnsafeUtility.SizeOf<PersonReport>()*(end.slots-start.slots);
            foreach (var (group,people,at) in held)
            {
                var point=game.Of(-group.Side).Yard;
                Require(people[0].At==at && people[0].SawAt==0 && people[0].Direct?.Position==point &&
                    people[1].HeardAt==0 && people[1].Shared?.Position==point,"a later roll call changed a held report");
                var latest=group.People;
                Require(group.ReportedAt>at && group.ReceivedAt>group.ReportedAt && latest[0].At==group.ReportedAt &&
                    latest[0].SawAt==change && latest[0].Direct?.Position==point+shift && latest[1].At<group.ReportedAt &&
                    latest[1].HeardAt==change && latest[1].Shared?.Position==point+shift,"lost an observation or its radio delay");
            }
            Require(measured>0,"no collection-free Versus ticks");
            Debug.Log($"LOAD roll calls: {arrayBytes/(double)ticks:F1} array bytes per tick ({fresh} fresh arrays for {packets} packets), "+
                $"{bytes/(double)measured:F1} bytes of managed heap growth per tick over {measured}/{ticks} Versus ticks");
            // The warmed radio needs one replacement for each snapshot we kept.
            // Each unit's report phase can add or drop one packet in the window.
            Require(Math.Abs(packets-expected)<=units.Count,$"expected about {expected} idle roll calls, got {packets}");
            Require(fresh<=held.Length,$"roll calls needed {fresh} fresh arrays for {packets} packets with {held.Length} held");
        }

        const int ThreadCpu = 16;
        [DllImport("libc")] static extern ulong clock_gettime_nsec_np(int clock);

        // Unity Mono's Boehm collector returns zero for per-thread allocations.
        // Used heap grows in blocks across the editor. Omit ticks with a collection.
        static bool MeasureTick(Skirmish game,out double cpu,out long bytes)
        {
            int collections = GC.CollectionCount(0);
            long heap = GC.GetTotalMemory(false);
            ulong start = clock_gettime_nsec_np(ThreadCpu);
            game.Tick();
            cpu = (clock_gettime_nsec_np(ThreadCpu)-start)/1e6;
            bytes = Math.Max(0,GC.GetTotalMemory(false)-heap);
            return GC.CollectionCount(0)==collections;
        }

        // Ticks a staged battle with the timings on and checks it against the budgets.
        internal static string Measure(Skirmish game,int ticks,string name)
        {
            var budget = new Budget(name);
            long heapStart = 0, heapEnd = 0;
            try
            {
                for (int i = 0; i < ticks && game.Winner == 0; ++i)
                {
                    budget.Tick(game);
                    // Memory from the second minute, once the battle is joined
                    // and every list has grown to its working size.
                    if (i == 1200 || i == ticks-1)
                    {
                        long heap = GC.GetTotalMemory(true);
                        if (i == 1200) heapStart = heap; else heapEnd = heap;
                    }
                }
                budget.Report(game);
                Require(heapEnd-heapStart < Budget.Heap,$"{name}: managed heap grew {(heapEnd-heapStart)/1048576.0:F1} MB");
                budget.Require();
                return $"{name} {game.People.Count} people: {budget.Summary}, heap {(heapEnd-heapStart)/1048576.0:+0.0;-0.0} MB";
            }
            finally { budget.Dispose(); }
        }

        // What each tick costs the main thread, measured in the thread's own CPU
        // time so another process taking the core doesn't count, and leaving out
        // the first five seconds of each battle (the editor compiles each method
        // on first use, which an IL2CPP player never does) and any tick in which
        // the editor's garbage collector ran (its heap is the whole editor's).
        // The compiled methods stay warm for the lifetime of the assembly.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal sealed class Budget : IDisposable
        {
            internal const double TickMax = 2, FrameMax = 6, TickP99 = 1;
            internal const long Heap = 8L<<20;
            const int Warm = 100;

            readonly string name;
            readonly bool was;
            readonly ulong slice;
            long allocated, worstAllocation;
            readonly List<(double ms,string what)> spikes = new();
            internal readonly Progress Vehicles;
            internal double Worst, WorstFrame;
            int frameTicks, measured, collected;
            double frame;
#if UNITY_EDITOR
            (int tick, double total, Skirmish.StepSample sample) peakWalk;
#endif
            string worstWhat = "none";

            // The editor compiles each method the first time it runs, which can
            // take milliseconds in whatever tick first takes a rare path; the
            // player has every method compiled ahead. Unity Mono's PrepareMethod
            // is a no-op. Resolving a managed entry point compiles it without
            // invoking it. Generic instantiations still need the scripted warm-up.
            static bool compiled;

            static void Compile()
            {
                if (compiled) return;
                compiled = true;
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
                foreach (var type in typeof(Skirmish).Assembly.GetTypes())
                {
                    if (type.ContainsGenericParameters) continue;
                    foreach (var method in type.GetMethods(all))
                        if (!method.IsAbstract && !method.ContainsGenericParameters && method.GetMethodBody() != null)
                            method.MethodHandle.GetFunctionPointer();
                    foreach (var constructor in type.GetConstructors(all))
                        if (constructor.GetMethodBody() != null)
                            constructor.MethodHandle.GetFunctionPointer();
                }
            }

            internal Budget(string name)
            {
                Compile();
                this.name = name;
                Vehicles = new Progress(name);
                // The incremental collector works in 3 ms slices whenever
                // allocation calls for one, which would land in whatever system
                // allocated. Keep slices short here and count the allocation itself.
                slice = UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds;
                UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds = 100_000;
                was = Timings.On;
                Timings.On = true;
                Timings.Reset();
            }

            public void Dispose()
            {
                UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds = slice;
                Timings.Reset();
                Timings.On = was;
            }

            internal void Tick(Skirmish game)
            {
                var routes = game.Map.Routes;
                int searches = routes.Searches;
                long cells = routes.Expanded;
                bool valid = MeasureTick(game,out double cpu,out long bytes);
                Vehicles.Watch(game);
                if (game.Ticks <= Warm) return;
                if (!valid) { ++collected; frameTicks = 0; frame = 0; return; }
                ++measured;
#if UNITY_EDITOR
                double walking = Timings.Last(Part.Walking);
                if (walking>peakWalk.total) peakWalk=(game.Ticks,walking,game.WalkingSample);
#endif
                allocated += bytes;
                worstAllocation = Math.Max(worstAllocation,bytes);
                frame += cpu;
                if (++frameTicks == 3)
                {
                    WorstFrame = Math.Max(WorstFrame,frame);
                    frame = 0;
                    frameTicks = 0;
                }
                if (cpu <= TickMax*.75) { Worst = Math.Max(Worst,cpu); return; }
                string what = $"tick {game.Ticks} {cpu:F2} ms: {Heaviest()}; {routes.Searches-searches} route searches over {routes.Expanded-cells} cells, largest {routes.Largest}";
#if UNITY_EDITOR
                // Format only after the measured tick and only for spikes.
                // Walking includes drivers, medics and other non-travel duties.
                if (walking>0) what += ", "+game.WalkingSample;
#endif
                spikes.Add((cpu,what));
                if (cpu > Worst) { Worst = cpu; worstWhat = what; }
            }

            internal void Report(Skirmish game)
            {
#if UNITY_EDITOR
                if (peakWalk.total>0)
                {
                    double single=peakWalk.sample.Milliseconds;
                    LoadChecks.Require(single>0 && single<=peakWalk.total,"invalid movement timing breakdown");
                    Debug.Log($"LOAD {name} peak walking {peakWalk.total:F3} ms at tick {peakWalk.tick}, {peakWalk.sample}");
                }
#endif
                spikes.Sort((a,b) => b.ms.CompareTo(a.ms));
                for (int i = 0; i < Math.Min(12,spikes.Count); ++i) Debug.Log($"LOAD {name} spike {spikes[i].what}");
                Debug.Log($"LOAD {name}: {game.People.Count} people, {measured} ticks measured ({collected} with a collection left out), "+
                    $"{spikes.Count} over {TickMax*.75:F1} ms; {Summary}; longest vehicle stall {Vehicles.Longest*Skirmish.Step:F2} s ({Vehicles.Worst}); "+
                    $"longest freight stall {Vehicles.FreightLongest*Skirmish.Step:F2} s ({Vehicles.FreightWorst}); "+
                    Timings.Report(Part.Tick,Part.Routes));
            }

            internal string Summary =>
                $"worst tick {Worst:F2} ms, tick p99 {Timings.Percentile(Part.Tick,.99):F2} ms, worst 4x frame {WorstFrame:F2} ms, "+
                $"{(measured == 0 ? 0 : allocated/measured)} bytes allocated per tick (most {worstAllocation}), vehicle stall {Vehicles.Longest*Skirmish.Step:F2} s, freight stall {Vehicles.FreightLongest*Skirmish.Step:F2} s, stationary on route {Vehicles.FreightStill*Skirmish.Step:F2} s";

            internal void Require()
            {
                LoadChecks.Require(Worst <= TickMax,$"{name}: worst tick over {TickMax} ms: {worstWhat}");
                LoadChecks.Require(WorstFrame <= FrameMax,$"{name}: worst 4x frame's ticks took {WorstFrame:F2} ms, over {FrameMax} ms");
                double p99 = Timings.Percentile(Part.Tick,.99);
                LoadChecks.Require(p99 <= TickP99,$"{name}: tick p99 {p99:F2} ms over {TickP99} ms; {Timings.Report(Part.Tick,Part.Routes)}");
                Vehicles.Require();
            }
        }

        // Every vehicle under orders keeps getting nearer along its route. A new,
        // longer route is not progress, and neither is standing behind another
        // driver, waiting on a shoulder or holding a stalled order.
        internal sealed class Progress
        {
            const int Limit = 30*20;
            readonly string name;
            readonly Dictionary<Person,(Vector2 goal,float best,int since)> tracks = new();
            // A detour or a pull-over can increase remaining distance. Keep the
            // route high-water mark and check time stopped independently.
            readonly Dictionary<SupplyRun,(Vector2 goal,float best,int since)> freight = new();
            internal int FreightLongest, FreightStill;
            internal string FreightWorst = "none";
            string stoppedFreight;
            RoadUser stoppedDriver;
            int stoppedAt;
            bool stoppedWithBlocker;
            internal int Longest;
            internal string Worst = "none";

            internal Progress(string name) => this.name = name;

            Skirmish current;
            internal void Watch(Skirmish game)
            {
                // A long soak can play several matches. Keep their worst
                // delays, but not the drivers and maps of finished matches.
                if (current!=game)
                {
                    tracks.Clear();
                    freight.Clear();
                    stoppedDriver=null;
                    current=game;
                }
                int now = game.Ticks;
                var people=game.People;
                for (int i=0;i<people.Count;i++)
                {
                    var p=people[i];
                    if (p.Team.Stats.Travel != Travel.Wheel) continue;
                    bool underway = p.Mobile && !p.Team.Safe &&
                        (p.Walking ? p.Duty == Duty.Moving || p.Duty == Duty.Returning : p.Stalled);
                    float left = p.Walking ? p.RouteLeft : float.MaxValue;
                    if (!tracks.TryGetValue(p,out var t) || !underway || (t.goal-p.Goal).sqrMagnitude > 1 || now < t.since) t = (p.Goal,left,now);
                    else if (t.best == float.MaxValue || left > t.best+3) t.best = left;
                    else if (left < t.best-1) { t.best = left; t.since = now; }
                    tracks[p] = t;
                    int held = now-t.since;
                    // A stalled order has no route or driver state to show; keep
                    // what held the vehicle while it still had one.
                    if (held > Longest)
                    {
                        if (Longest == 0 || p.Walking || !Worst.StartsWith(p.ReportName)) Worst = $"{p.ReportName} ({p.Team.Role}): {p.Trace(game.Map.Routes)}";
                        Longest = held;
                    }
                    if (held == Limit || held == 2*Limit) Debug.Log($"{name}: no progress for {held*Skirmish.Step:F0} s: {p.ReportName} ({p.Team.Role}): {p.Trace(game.Map.Routes)}");
                }
                WatchFreight(game,game.Company);
                WatchFreight(game,game.Rival);
            }

            void WatchFreight(Skirmish game,Force side)
            {
                int now=game.Ticks;
                foreach (var site in side.Sites)
                {
                    var run = site.Run;
                    if (run == null) continue;
                    if (run.Moving && !site.Lost)
                    {
                        var driver=run.Driver;
                        if (driver.Still>FreightStill)
                        {
                            FreightStill=driver.Still;
                            // A driver can release the brake on the last tick of a
                            // long standstill. Keep the cause seen during that stop.
                            int start=now-driver.Still;
                            bool blocked=driver.HeldBy!=null || driver.Behind!=null || driver.YieldingTo!=null;
                            if (FreightStill>Limit && (driver!=stoppedDriver || stoppedAt!=start || !stoppedWithBlocker && blocked))
                            {
                                stoppedDriver=driver;
                                stoppedAt=start;
                                stoppedWithBlocker=blocked;
                                string cause=driver.HeldBy!=null ? $"held by {driver.HeldBy.ReportName}" :
                                    driver.Behind is RoadUser lead ? $"behind {lead.Name} at {lead.At}"+(lead.Behind==driver ? " (waiting on each other)" : "") :
                                    driver.YieldingTo is RoadUser other ? $"yielding to {other.Name} at {other.At}" : "no blocker recorded";
                                stoppedFreight=$"{site.Name} {run.State} at {game.Seconds:F1}s, {run.Position} to {run.LegEnd}, "+
                                    $"next {run.RoadTarget}, {cause}";
                            }
                        }
                        if (driver.Still==Limit || driver.Still==2*Limit)
                        {
                            foreach (var near in game.Map.Routes.Traffic)
                                if (near!=driver && ((near.At-run.Position).sqrMagnitude<RoadUser.MeetingRange*RoadUser.MeetingRange || near==driver.YieldingTo))
                                    Debug.Log($"{name} nearby {near.Name} at {near.At}, heading {near.Facing} to {near.Target}, moving {near.Moving}, still {near.Still}, pace {near.Pace}, " +
                                        $"behind {near.Behind?.At}, yielding to {near.YieldingTo?.At}, waits {near.Waiting}, bay {near.DeliveryBay}, wreck {near.Wreck}");
                            Debug.Log($"{name} at {game.Seconds:F1}s: {site.Name} {run.State} at {run.Position} to {run.LegEnd}, next {run.RoadTarget}, "+
                                $"speed {run.Speed:F2}, heading {run.Facing}, waiting {driver.Waiting}, yielding to {driver.YieldingTo?.Name} at {driver.YieldingTo?.At}, "+
                                $"held by {driver.HeldBy?.ReportName} at {driver.HeldBy?.Position}, behind {driver.Behind?.Name} at {driver.Behind?.At}, pace {driver.Pace}");
                        }
                    }
                    float left = run.RouteLeft;
                    // The dispatcher suspends freight while headquarters is lost.
                    // Count only active trips in the route-length diagnostic.
                    if (!freight.TryGetValue(run,out var t) || !run.Moving || site.Lost || side.Sites[0].Lost ||
                        (t.goal-run.LegEnd).sqrMagnitude > 1 || now < t.since)
                        t = (run.LegEnd,left,now);
                    else if (left < t.best-1) { t.best = left; t.since = now; }
                    freight[run] = t;
                    int held = now-t.since;
                    if (held > FreightLongest)
                    {
                        FreightLongest = held;
                        var d = run.Driver;
                        FreightWorst = $"supply truck of {site.Name} ({run.State}) at {run.Position} to {run.LegEnd}, {left:F0} m left, speed {run.Speed:F2}, throttle {run.Throttle:F2}, "+
                            $"next {run.RoadTarget}, waiting {d.Waiting}, yielding to {d.YieldingTo?.Name ?? "nobody"}, still {d.Still}"+
                            (d.HeldBy != null ? $", held by {d.HeldBy.ReportName} ({d.HeldBy.Team.Role}, {d.HeldBy.Duty}) {(d.HeldBy.Position-run.Position).magnitude:F1} m away" : "")+
                            (d.Behind != null ? $", behind {d.Behind.Name}{(d.Behind.Moving ? "" : " (parked)")} {(d.Behind.At-run.Position).magnitude:F1} m away" : "");
                    }
                }
            }

            internal void Require()
            {
                LoadChecks.Require(Longest <= Limit,$"{name}: a vehicle made no progress for {Longest*Skirmish.Step:F2} s: {Worst}");
                LoadChecks.Require(FreightStill <= Limit,$"{name}: a supply truck stopped on its route for {FreightStill*Skirmish.Step:F2} s. {stoppedFreight}");
            }
        }

        // The systems that took most of the last tick.
        static string Heaviest()
        {
            var parts = new List<(double ms,Part part)>();
            for (var p = Part.Motion; p <= Part.Routes; ++p)
                if (Timings.Last(p) > .2) parts.Add((Timings.Last(p),p));
            parts.Sort((a,b) => b.ms.CompareTo(a.ms));
            return string.Join(", ",parts.ConvertAll(x => $"{x.part} {x.ms:F2}"));
        }

        internal static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Load check failed: "+detail);
        }
    }
}
