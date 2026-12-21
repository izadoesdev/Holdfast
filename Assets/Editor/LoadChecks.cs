using System;
using System.Collections.Generic;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using Part = Siltline.Timings.Part;

namespace Siltline.Editor
{
    public static class LoadChecks
    {
        const int Minutes = 4;

        public static string Run()
        {
            var vale = Vale.Load();
            ReportSnapshots(vale);
            // Warm the trench index and commanders before measuring a fresh battle.
            var warm = new Skirmish(vale);
            warm.StageWorst(12);
            for (int i = 0; i < 2*60*Production.TicksPerSecond; ++i) warm.Tick();
            var game = new Skirmish(vale);
            var focus=game.StageWorst(12);
            Require(focus==game.Map.Size.Center,"Red Salt load missed Salt Market");
            return Measure(game,Minutes*60*Production.TicksPerSecond,vale.Name+" worst case");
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
                if (MeasureTick(game,out long growth)) { bytes+=growth; ++measured; }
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

        // Unity Mono's Boehm collector returns zero for per-thread allocations.
        // Used heap grows in blocks across the editor. Omit ticks with a collection.
        static bool MeasureTick(Skirmish game,out long bytes)
        {
            int collections = GC.CollectionCount(0);
            long heap = GC.GetTotalMemory(false);
            game.Tick();
            bytes = Math.Max(0,GC.GetTotalMemory(false)-heap);
            return GC.CollectionCount(0)==collections;
        }

        internal static string Measure(Skirmish game,int ticks,string name)
        {
            using var measurements = new Measurements(name);
            // Let the lists reach their working sizes before measuring growth.
            const int baseline = 60*Production.TicksPerSecond;
            long heapStart = 0;
            int ran = 0;
            while (ran < ticks && game.Winner == 0)
            {
                measurements.Tick(game);
                if (++ran == baseline) heapStart = GC.GetTotalMemory(true);
            }
            long growth = GC.GetTotalMemory(true)-heapStart;
            measurements.Report(game);
            Require(ran > baseline,$"{name}: stopped after {ran}/{ticks} ticks, no heap window after tick {baseline}");
            return $"{name} {game.People.Count} people: {measurements.Summary}, heap {growth/1048576.0:+0.0;-0.0} MB";
        }

        // Peak and percentile timings exclude warm-up and editor collections.
        // The full breakdown includes every tick and identifies the clock used.
        internal sealed class Measurements : IDisposable
        {
            const double SpikeMs = 1.5;
            const int Warm = 5*Production.TicksPerSecond;

            readonly string name;
            readonly bool was;
            readonly ulong slice;
            readonly Timings.Distribution ticks = new();
            // Snapshot values only. Formatting here would add strings to the heap window.
            sealed class Peak
            {
                internal readonly double[] Times = new double[(int)Part.Routes+1];
                internal double Ms => Times[(int)Part.Tick];
                internal int Tick, Battle, Searches;
                internal long Cells;
                internal (int cells, Vector2 from, Vector2 to, Travel mode, bool found, bool around, int cost, int estimate) Largest;
#if UNITY_EDITOR
                internal Skirmish.StepSample Walk;
#endif
            }
            const int Slowest = 3;
            readonly Peak[] peaks = new Peak[12];
            string slowTicks;
            int spikeCount;
            readonly Progress vehicles;
            long growth, worstGrowth;
            int warm, collected;
            // FieldGame caps elapsed time at one simulation step before speed
            // scaling. Try every alignment of the longest possible catch-up.
            readonly long[] frame = new long[FieldGame.MaxSpeed];
            int frameTicks, frameBattle, frameEnd;
            long worstFrame;
            double WorstFrame => worstFrame*Timings.ToMs;
#if UNITY_EDITOR
            (int battle, int tick, double total, Skirmish.StepSample sample) peakWalk;
#endif

            internal Measurements(string name)
            {
                FieldWarmup.Compile();
                this.name = name;
                vehicles = new Progress(name);
                for (int i=0;i<peaks.Length;i++) peaks[i]=new Peak();
                // The incremental collector works in 3 ms slices whenever
                // allocation calls for one, which would land in whatever system
                // allocated. Keep slices short and report heap growth separately.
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
                bool valid = MeasureTick(game,out long bytes);
                bool newBattle = vehicles.Watch(game);
                bool warming = game.Ticks <= Warm;
                if (newBattle || warming || !valid) frameTicks = 0;
                if (warming) { ++warm; return; }
                if (!valid) { ++collected; return; }

                long ns = Timings.LastNanoseconds(Part.Tick);
                ticks.Record(ns);
                RecordFrame(game.Ticks,ns);
                growth += bytes;
                worstGrowth = Math.Max(worstGrowth,bytes);
#if UNITY_EDITOR
                double walking = Timings.Last(Part.Walking);
                if (walking>peakWalk.total) peakWalk=(vehicles.Battle,game.Ticks,walking,game.WalkingSample);
#endif
                double cpu = ns*Timings.ToMs;
                // Even when there are no spikes, keep the three slowest eligible ticks.
                int at=Slowest-1;
                if (cpu>SpikeMs) { ++spikeCount; at=peaks.Length-1; }
                var peak=peaks[at];
                if (cpu<=peak.Ms) return;
                while (at>0 && peaks[at-1].Ms<cpu)
                {
                    peaks[at]=peaks[at-1];
                    --at;
                }
                peaks[at]=peak;
                peak.Tick=game.Ticks;
                peak.Battle=vehicles.Battle;
                peak.Searches=routes.Searches-searches;
                peak.Cells=routes.Expanded-cells;
                peak.Largest=routes.Largest;
                for (var p=Part.Tick;p<=Part.Routes;p++) peak.Times[(int)p]=Timings.Last(p);
#if UNITY_EDITOR
                peak.Walk=game.WalkingSample;
#endif
            }

            void RecordFrame(int tick,long ns)
            {
                frame[frameTicks%frame.Length] = ns;
                if (++frameTicks < frame.Length) return;
                long sum = 0;
                foreach (long spent in frame) sum += spent;
                if (frameEnd != 0 && sum <= worstFrame) return;
                worstFrame = sum;
                frameBattle = vehicles.Battle;
                frameEnd = tick;
            }

            internal void ReportBattle(Skirmish game,uint playerSeed) =>
                Debug.Log($"LOAD {name} battle={vehicles.Battle} playerSeed={playerSeed} {DuelChecks.Outcome(game)} {vehicles.BattleFreight}");

            internal void Report(Skirmish game)
            {
#if UNITY_EDITOR
                if (peakWalk.total>0)
                {
                    double single=peakWalk.sample.Milliseconds;
                    LoadChecks.Require(single>0 && single<=peakWalk.total,"invalid movement timing breakdown");
                    Debug.Log($"LOAD {name} peak walking {peakWalk.total:F3} ms at tick {peakWalk.tick}, battle {peakWalk.battle}, {peakWalk.sample}");
                }
#endif
                LoadChecks.Require(ticks.Max>0,$"{name}: no timed collection-free ticks after warm-up");
                LoadChecks.Require(peaks[0].Ms==ticks.Max && peaks[0].Tick==ticks.MaxAt,"lost the slowest tick breakdown");
                LoadChecks.Require(frameEnd > 0,$"{name}: no window of {frame.Length} consecutive measured ticks");
                vehicles.Require();
                slowTicks="slowest ticks (ms, includes nested parts)";
                for (int i=0;i<peaks.Length;i++)
                {
                    var peak=peaks[i];
                    if (peak.Ms==0 || i>=Slowest && peak.Ms<=SpikeMs) break;
                    string parts=Heaviest(peak.Times);
                    if (i<Slowest) slowTicks+=$" battle {peak.Battle} @{peak.Tick} {peak.Ms:F3} [{parts}]";
                    if (peak.Ms<=SpikeMs) continue;
                    string what=$"tick {peak.Tick} {peak.Ms:F2} ms: {parts}; {peak.Searches} route searches over {peak.Cells} cells, largest {peak.Largest}, battle {peak.Battle}";
#if UNITY_EDITOR
                    if (peak.Times[(int)Part.Walking]>0) what+=", "+peak.Walk;
#endif
                    Debug.Log($"LOAD {name} spike {what}");
                }
                Debug.Log($"LOAD {name}: {game.People.Count} people, {ticks.Count} ticks measured ({collected} with a collection left out), "+
                    $"{spikeCount} over {SpikeMs:F1} ms; {Summary}; longest vehicle stall {vehicles.Longest*Skirmish.Step:F2} s ({vehicles.Worst}); "+
                    vehicles.FreightDetail+
                    $"all ticks including {warm} warm-up and {collected} collected ({(Timings.MeasuresCpu ? "thread CPU" : "wall clock")}): "+
                    Timings.Report(Part.Tick,Part.Routes));
            }

            string FrameWindow => $"estimate, battle {frameBattle}, ticks {frameEnd-frame.Length+1}-{frameEnd}";

            internal string Summary =>
                $"worst tick {ticks.Max:F2} ms, tick p99 {ticks.Percentile(.99):F2} ms, worst {frame.Length}x frame {WorstFrame:F2} ms ({FrameWindow}), "+
                $"{growth/ticks.Count} bytes of managed heap growth per tick (most {worstGrowth}), "+
                $"vehicle stall {vehicles.Longest*Skirmish.Step:F2} s, {vehicles.FreightSummary}, {slowTicks}";
        }

        // Every vehicle under orders keeps getting nearer along its route. A new,
        // longer route is not progress, and neither is standing behind another
        // driver, waiting on a shoulder or holding a stalled order.
        internal sealed class Progress
        {
            const int TraceInterval = 30*Production.TicksPerSecond;
            readonly string name;
            readonly Dictionary<Person,(Vector2 goal,float best,int since)> tracks = new();
            // A detour or a pull-over can increase remaining distance. Keep the
            // route high-water mark and check time stopped independently.
            readonly Dictionary<SupplyRun,(Vector2 goal,float best,int since)> freight = new();
            struct FreightStats
            {
                internal int ActiveTicks, BattleStart, Longest, Still;
                static string Coverage(int ticks) => ticks == 0 ? "no active trips observed" : $"{ticks} active truck-ticks";
                internal string BattleCoverage => Coverage(ActiveTicks-BattleStart);
                internal string Summary => Coverage(ActiveTicks) + (ActiveTicks == 0 ? "" :
                    $", freight stall {Longest*Skirmish.Step:F2} s, stationary on route {Still*Skirmish.Step:F2} s");
            }

            FreightStats company, rival;
            internal bool BothSidesHauled => company.ActiveTicks>company.BattleStart && rival.ActiveTicks>rival.BattleStart;
            internal string BattleFreight => $"Company: {company.BattleCoverage}; Rival: {rival.BattleCoverage}";
            int FreightStill => Math.Max(company.Still,rival.Still);
            int FreightLongest => Math.Max(company.Longest,rival.Longest);
            string freightWorst;
            internal string FreightSummary => $"Company: {company.Summary}; Rival: {rival.Summary}";
            internal string FreightDetail => freightWorst == null ? "" :
                $"longest freight stall {FreightLongest*Skirmish.Step:F2} s ({freightWorst}); ";
            string stoppedFreight;
            RoadUser stoppedDriver;
            int stoppedAt;
            bool stoppedWithBlocker;
            Person worstVehicle;
            internal int Battle { get; private set; }
            internal int Longest;
            internal string Worst = "none";

            internal Progress(string name) => this.name = name;

            Skirmish current;
            // Returns true on the first observation of each battle.
            internal bool Watch(Skirmish game)
            {
                // A long soak can play several matches. Keep their worst
                // delays, but not the drivers and maps of finished matches.
                bool newBattle = current!=game;
                if (newBattle)
                {
                    ++Battle;
                    company.BattleStart=company.ActiveTicks;
                    rival.BattleStart=rival.ActiveTicks;
                    worstVehicle=null;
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
                        if (p.Walking || worstVehicle!=p)
                            Worst = $"battle {Battle}, {p.ReportName} ({p.Team.Role}): {p.Trace(game.Map.Routes)}";
                        worstVehicle=p;
                        Longest = held;
                    }
                    if (held == TraceInterval || held == 2*TraceInterval)
                    {
                        var nav=game.Map.Routes;
                        string nearby="";
                        foreach (var road in nav.Traffic)
                            if (road!=p.Driver && road.Parked && (road.At-p.Position).sqrMagnitude<32*32)
                                nearby+=$", {road.Name} at {road.At} facing {road.Facing} bay {road.DeliveryBay}";
                        foreach (var cab in nav.Deliveries)
                            if ((p.Position-cab.Position).sqrMagnitude<20*20)
                            {
                                float gap=Routes.Gap(Routes.WreckSize(p.Team.Role),p.Facing,Routes.WreckSize(Role.Hauler),cab.Direction,p.Position-cab.Position);
                                nearby+=$", delivery {cab.State} at {cab.Position}, blocked {cab.Blocked}, gap {gap:F3}";
                            }
                        Debug.Log($"{name}: no progress for {held*Skirmish.Step:F0} s: {p.ReportName} ({p.Team.Role}): {p.Trace(nav)}, facing {p.Facing}, backing {p.Backing}{nearby}");
                    }
                }
                WatchFreight(game,game.Company,ref company);
                WatchFreight(game,game.Rival,ref rival);
                return newBattle;
            }

            void WatchFreight(Skirmish game,Force side,ref FreightStats stats)
            {
                int now=game.Ticks;
                foreach (var site in side.Sites)
                {
                    var run = site.Run;
                    if (run == null) continue;
                    // Both the dispatcher and the driver suspend this route
                    // when either the site or headquarters is lost.
                    if (!run.Moving || site.Lost || side.Sites[0].Lost)
                    {
                        freight.Remove(run);
                        continue;
                    }
                    ++stats.ActiveTicks;
                    var driver=run.Driver;
                    if (driver.Still>TraceInterval && driver.Still>FreightStill)
                    {
                        // A driver can release the brake on the last tick of a
                        // long standstill. Keep the cause seen during that stop.
                        int start=now-driver.Still;
                        bool blocked=driver.HeldBy!=null || driver.Behind!=null || driver.YieldingTo!=null;
                        if (driver!=stoppedDriver || stoppedAt!=start || !stoppedWithBlocker && blocked)
                        {
                            stoppedDriver=driver;
                            stoppedAt=start;
                            stoppedWithBlocker=blocked;
                            string cause=driver.HeldBy!=null ? $"held by {driver.HeldBy.ReportName}" :
                                driver.Behind is RoadUser lead ? $"behind {lead.Name} at {lead.At}"+(lead.Behind==driver ? " (waiting on each other)" : "") :
                                driver.YieldingTo is RoadUser other ? $"yielding to {other.Name} at {other.At}" : "no blocker recorded";
                            stoppedFreight=$"battle {Battle}, side {side.Side}, {site.Name} {run.State} at {game.Seconds:F1}s, {run.Position} to {run.LegEnd}, "+
                                $"next {run.RoadTarget}, {cause}";
                        }
                    }
                    if (driver.Still==TraceInterval || driver.Still==2*TraceInterval)
                    {
                        foreach (var near in game.Map.Routes.Traffic)
                            if (near!=driver && ((near.At-run.Position).sqrMagnitude<RoadUser.MeetingRange*RoadUser.MeetingRange || near==driver.YieldingTo))
                                Debug.Log($"{name} nearby {near.Name} at {near.At}, heading {near.Facing} to {near.Target}, moving {near.Moving}, still {near.Still}, pace {near.Pace}, " +
                                    $"behind {near.Behind?.At}, yielding to {near.YieldingTo?.At}, waits {near.Waiting}, bay {near.DeliveryBay}, wreck {near.Wreck}");
                        Debug.Log($"{name} at {game.Seconds:F1}s: {site.Name} {run.State} at {run.Position} to {run.LegEnd}, next {run.RoadTarget}, "+
                            $"speed {run.Speed:F2}, heading {run.Facing}, waiting {driver.Waiting}, yielding to {driver.YieldingTo?.Name} at {driver.YieldingTo?.At}, "+
                            $"held by {driver.HeldBy?.ReportName} at {driver.HeldBy?.Position}, behind {driver.Behind?.Name} at {driver.Behind?.At}, pace {driver.Pace}");
                    }
                    stats.Still = Math.Max(stats.Still,driver.Still);
                    float left = run.RouteLeft;
                    if (!freight.TryGetValue(run,out var t) ||
                        (t.goal-run.LegEnd).sqrMagnitude > 1 || now < t.since)
                        t = (run.LegEnd,left,now);
                    else if (left < t.best-1) { t.best = left; t.since = now; }
                    freight[run] = t;
                    int held = now-t.since;
                    if (held > FreightLongest)
                    {
                        freightWorst = $"battle {Battle}, side {side.Side}, supply truck of {site.Name} ({run.State}) at {run.Position} to {run.LegEnd}, {left:F0} m left, speed {run.Speed:F2}, throttle {run.Throttle:F2}, "+
                            $"next {run.RoadTarget}, waiting {driver.Waiting}, yielding to {driver.YieldingTo?.Name ?? "nobody"}, still {driver.Still}"+
                            (driver.HeldBy != null ? $", held by {driver.HeldBy.ReportName} ({driver.HeldBy.Team.Role}, {driver.HeldBy.Duty}) {(driver.HeldBy.Position-run.Position).magnitude:F1} m away" : "")+
                            (driver.Behind != null ? $", behind {driver.Behind.Name}{(driver.Behind.Moving ? "" : " (parked)")} {(driver.Behind.At-run.Position).magnitude:F1} m away" : "");
                    }
                    stats.Longest = Math.Max(stats.Longest,held);
                }
            }

            internal void Require()
            {
                LoadChecks.Require(current!=null,$"{name}: no progress observations");
                if (Longest>TraceInterval)
                    Debug.Log($"{name}: a vehicle made no progress for {Longest*Skirmish.Step:F2} s: {Worst}");
                if (stoppedFreight!=null)
                    Debug.Log($"{name}: a supply truck stopped on its route for {FreightStill*Skirmish.Step:F2} s. {stoppedFreight}");
            }
        }

        static string Heaviest(double[] times)
        {
            var parts = new List<(double ms,Part part)>();
            for (var p = Part.Motion; p <= Part.Routes; ++p)
                if (times[(int)p]>0) parts.Add((times[(int)p],p));
            parts.Sort((a,b) => b.ms.CompareTo(a.ms));
            // Include the three busiest systems on fast ticks and every part over 0.2 ms.
            while (parts.Count>3 && parts[^1].ms<=.2) parts.RemoveAt(parts.Count-1);
            return string.Join(", ",parts.ConvertAll(x => $"{x.part} {x.ms:F3}"));
        }

        internal static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Load check failed: "+detail);
        }
    }
}
