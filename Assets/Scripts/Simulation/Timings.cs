using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Siltline
{
    // Main-thread CPU cost of each simulation and view system per tick or frame,
    // kept as the worst sample and a fixed histogram for the 99th percentile, so
    // measuring allocates nothing. The desktop game reports every 30 seconds
    // with diagnostics on. Checks can also enable timing for a specific window.
    // CPU time, like the editor's LoadChecks: another process taking the core
    // (a dozen Unity runs on this Mac) doesn't count against our budgets. A tick
    // whose wall time runs well past its CPU time waited on something else; it
    // is counted apart as a stall (freeze candidate), never as over budget.
    public static class Timings
    {
        public enum Part
        {
            // One sample per simulation tick. Sight and Walking are inside the
            // two sides' sections; Planning and Siting inside Commander; Routes
            // is every route search wherever it runs.
            Tick, Motion, Radios, RadioOrders, RadioContacts, RadioReports, RadioExpiry,
            Commander, Planning, Siting, Company, Resident, Sight, Walking, Bodies,
            Combat, Siege, Dispatch, WorkOperate, WorkFinish, Sites, Deliveries, Bastions, Reap, Scout,
            RouteLabel, RouteGuide, RouteFinish, Routes,
            // One sample per drawn frame. View is the game's own drawing work
            // (Display, Marks and Hud); Earthworks (terrain rebuilt after
            // digging) and Trenches (trench meshes) are inside Ground; Raising
            // (a new building's model) and Fracturing (a damaged building's
            // meshes bent, its pieces falling) inside Buildings; Front (who holds the ground, for the
            // haze and both maps) inside Marks; Counters inside Hud. Inside Effects: Lasting (marks, craters, soot, chimneys),
            // Fires (burning houses and hulls), Pieces (new bursts, and all that flies) and Smoke (its sorting and its points).
            Frame, View, Simulation, Display, SelectionCamera, Ambience, PreGround, Ground, GroundSight, Earthworks, Trenches,
            Buildings, Raising, Fracturing, Figures, Contacts, Speech,
            Preview, FinishPoses, Effects, Lasting, Fires, Pieces, Smoke, Shake, FieldAudio, AudioFollow, ContactsFoley, Front, Marks, Hud, Counters,
        }
        public const Part FirstView = Part.Frame;
        static readonly int Parts = System.Enum.GetValues(typeof(Part)).Length;

        public static bool On = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-siltline-timings") >= 0;

        static readonly long[] pending = new long[Parts], latest = new long[Parts];
        static readonly long[] peakTick = new long[(int)FirstView];
        static readonly Distribution[] parts = new Distribution[Parts];
        internal const double ToMs = 1e-6;

        static Timings()
        {
            for (int p = 0; p < Parts; ++p) parts[p] = new Distribution();
        }

        // The tick or frame being measured, to say when the worst sample happened.
        public static int Clock;

#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
        const int ThreadCpu = 16; // Darwin CLOCK_THREAD_CPUTIME_ID
        // Looked up at run time in both runtimes. IL2CPP's "__Internal" would
        // redeclare the function against <time.h> and fail to compile.
#if ENABLE_IL2CPP
        [DllImport("/usr/lib/libSystem.B.dylib")]
#else
        [DllImport("libc")]
#endif
        static extern ulong clock_gettime_nsec_np(int clock);
        static readonly bool threadClock = Probe();
        static bool Probe()
        {
            try { return clock_gettime_nsec_np(ThreadCpu) > 0; }
            catch (System.Exception) { return false; }
        }

        // This thread's CPU time in nanoseconds; the wall clock where the call is missing.
        public static long Cpu => threadClock ? (long)clock_gettime_nsec_np(ThreadCpu) : Wall;
        public static bool MeasuresCpu => threadClock;
#else
        public static long Cpu => Wall;
        public static bool MeasuresCpu => false;
#endif
        static readonly double WallScale = 1e9/Stopwatch.Frequency;
        public static long Wall => (long)(Stopwatch.GetTimestamp()*WallScale);

        public static long Now => On ? Cpu : 0;

        // Starts a tick: returns the CPU stamp for Lap and remembers the wall
        // clock, so Close can tell work from waiting.
        public static long Start()
        {
            if (!On) return 0;
            tickWall = Wall;
            return Cpu;
        }

        // Ticks whose wall time exceeded their CPU time by more than this.
        public const double StallMs = 5;
        static long tickWall;
        static int stalls, worstStallAt;
        static double worstStallWall, worstStallCpu;
        // "N ticks waited ..." or null when none did.
        public static string StallReport() => stalls == 0 ? null :
            $"{stalls} ticks waited over {StallMs:F0} ms beyond their CPU time; worst {worstStallWall:F1} ms wall for " +
            $"{worstStallCpu:F2} ms CPU at tick {worstStallAt}";

        // Adds the time since `since` to a part and returns now, so stages chain.
        public static long Lap(Part part,long since)
        {
            if (!On) return 0;
            long now = Cpu;
            // A lap is never negative: a stamp taken while timings were off is 0,
            // and a bucket index must never go below zero.
            if (now > since) pending[(int)part] += now-since;
            return now;
        }

        // Adds a cost measured elsewhere, in milliseconds.
        public static void Add(Part part,double ms)
        {
            if (On && ms > 0) pending[(int)part] += (long)(ms/ToMs);
        }

        // Ends the current tick (Tick..Routes) or frame (Frame..Counters): every
        // part in the range records one sample, zero if it did no work.
        public static void Close(Part first,Part last)
        {
            if (!On) return;
            // FieldGame brackets all of Display(). Leave only setup outside
            // its four consecutive laps, excluding their nested measurements.
            if (first==Part.Frame)
                pending[(int)Part.PreGround]-=pending[(int)Part.Ground]+pending[(int)Part.Buildings]+
                    pending[(int)Part.Figures]+pending[(int)Part.Contacts];
            for (int p = (int)first; p <= (int)last; ++p)
            {
                long spent = System.Math.Max(0,pending[p]);
                pending[p] = 0;
                latest[p] = spent;
                parts[p].Record(spent);
            }
            if (first == Part.Tick && tickWall != 0)
            {
                double wall = (Wall-tickWall)*ToMs, cpu = latest[(int)Part.Tick]*ToMs;
                tickWall = 0;
                // A frame can run several ticks. Keep the matching costs before the next tick replaces them.
                if (latest[(int)Part.Tick]>peakTick[(int)Part.Tick])
                    System.Array.Copy(latest,peakTick,peakTick.Length);
                if (wall-cpu > StallMs)
                {
                    ++stalls;
                    if (wall > worstStallWall) { worstStallWall = wall; worstStallCpu = cpu; worstStallAt = Clock; }
                }
            }
        }

        // The editor budget can sample a subset of ticks without changing the
        // raw timings used by the soak and by the per-system breakdown.
        internal sealed class Distribution
        {
            // 10 µs steps to 1 ms, 0.1 ms steps to 10 ms, 1 ms steps to 100 ms, then overflow.
            readonly int[] histogram = new int[100+90+90+1];
            long total, worst;
            internal int Count { get; private set; }
            internal int MaxAt { get; private set; }
            internal double Max => worst*ToMs;
            internal double Mean => Count == 0 ? 0 : total*ToMs/Count;

            internal void Record(long ns)
            {
                ++Count;
                if (ns == 0) { ++histogram[0]; return; }
                total += ns;
                if (ns > worst) { worst = ns; MaxAt = Clock; }
                ++histogram[Bucket(ns)];
            }

            // Inclusive upper edges: exactly 1 ms belongs in the 1 ms bucket,
            // even when another sample pushes the maximum over that boundary.
            static int Bucket(long ns)
            {
                --ns;
                if (ns < 1_000_000) return (int)(ns/10_000);
                if (ns < 10_000_000) return 100+(int)((ns-1_000_000)/100_000);
                if (ns < 100_000_000) return 190+(int)((ns-10_000_000)/1_000_000);
                return 280;
            }

            static double Upper(int bucket) =>
                bucket < 100 ? (bucket+1)*.01 : bucket < 190 ? 1+(bucket-99)*.1 : bucket < 280 ? 10+(bucket-189) : double.PositiveInfinity;

            internal double Percentile(double fraction)
            {
                if (Count == 0) return 0;
                int need = (int)System.Math.Ceiling(Count*fraction), seen = 0;
                for (int b = 0; b < histogram.Length; ++b)
                {
                    seen += histogram[b];
                    if (seen >= need) return System.Math.Min(Upper(b),Max);
                }
                return Max;
            }

            internal void Reset()
            {
                System.Array.Clear(histogram,0,histogram.Length);
                total = worst = 0;
                Count = MaxAt = 0;
            }
        }

        public static void Reset()
        {
            System.Array.Clear(pending,0,Parts);
            System.Array.Clear(latest,0,Parts);
            System.Array.Clear(peakTick,0,peakTick.Length);
            foreach (var part in parts) part.Reset();
            tickWall = 0;
            stalls = worstStallAt = 0;
            worstStallWall = worstStallCpu = 0;
        }

        // The part's cost in the tick or frame closed last.
        internal static long LastNanoseconds(Part part) => latest[(int)part];
        public static double Last(Part part) => LastNanoseconds(part)*ToMs;
        internal static double AtPeakTick(Part part) => peakTick[(int)part]*ToMs;
        public static double Max(Part part) => parts[(int)part].Max;
        public static int MaxAt(Part part) => parts[(int)part].MaxAt;

        // The parts of the last tick or frame that took a millisecond or more.
        internal static string Heavy(Part first,Part last)
        {
            var text=new System.Text.StringBuilder();
            for (var p=first;p<=last;++p)
                if (LastNanoseconds(p)*ToMs>=1) text.Append(text.Length>0 ? ", " : "").Append(p).Append(' ').Append(Last(p).ToString("F1"));
            return text.Length>0 ? text.ToString() : "none";
        }

        // "part mean/p99/max(at)" for every part in the range that did any work.
        public static string Report(Part first,Part last)
        {
            System.Text.StringBuilder text = null;
            for (var p = first; p <= last; ++p)
            {
                var stats = parts[(int)p];
                double max = stats.Max;
                if (max == 0) continue;
                if (text == null) text = new System.Text.StringBuilder("mean/p99/max ms (at): ");
                else text.Append(", ");
                text.Append($"{p} {stats.Mean:F3}/{stats.Percentile(.99):F2}/{max:F2}@{stats.MaxAt}");
            }
            return text?.ToString() ?? "nothing measured";
        }
    }
}
