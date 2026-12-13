using System.Diagnostics;

namespace Siltline
{
    // Wall-clock cost of each simulation and view system per tick or frame, kept
    // as the worst sample and a fixed histogram for the 99th percentile, so
    // measuring allocates nothing. Off unless a check turns it on or the game is
    // launched with -siltline-timings (then the game logs it every 30 seconds).
    public static class Timings
    {
        public enum Part
        {
            // One sample per simulation tick. Sight and Walking are inside the
            // two sides' sections; Planning and Siting inside Commander; Routes
            // is every route search wherever it runs.
            Tick, Motion, Radios, Commander, Planning, Siting, Company, Resident, Sight, Walking, Bodies,
            Combat, Siege, Dispatch, Sites, Deliveries, Bastions, Reap, Scout, Routes,
            // One sample per drawn frame. View is the game's own drawing work
            // (Display, Marks and Hud); Earthworks (terrain rebuilt after
            // digging) and Trenches (trench meshes) are inside Ground; Raising
            // (a new building's model) and Fracturing (a damaged building's
            // meshes bent) inside Buildings; Counters inside Hud.
            Frame, View, Simulation, Display, Ground, Earthworks, Trenches, Buildings, Raising, Fracturing, Figures, Contacts, Effects, Marks, Hud, Counters,
        }
        public const Part FirstView = Part.Frame;
        const int Parts = (int)Part.Counters+1;

        public static bool On = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-siltline-timings") >= 0;

        // 10 µs steps to 1 ms, 0.1 ms steps to 10 ms, 1 ms steps to 100 ms, then one overflow.
        const int Buckets = 100+90+90+1;
        static readonly long[] pending = new long[Parts], worst = new long[Parts], latest = new long[Parts];
        static readonly int[] samples = new int[Parts], worstAt = new int[Parts];
        static readonly double[] total = new double[Parts];
        static readonly int[] histogram = new int[Parts*Buckets];
        static readonly double toMs = 1000.0/Stopwatch.Frequency;
        // The tick or frame being measured, to say when the worst sample happened.
        public static int Clock;

        public static long Now => On ? Stopwatch.GetTimestamp() : 0;

        // Adds the time since `since` to a part and returns now, so stages chain.
        public static long Lap(Part part,long since)
        {
            if (!On) return 0;
            long now = Stopwatch.GetTimestamp();
            pending[(int)part] += now-since;
            return now;
        }

        // Adds a cost measured elsewhere, in milliseconds.
        public static void Add(Part part,double ms)
        {
            if (On) pending[(int)part] += (long)(ms/toMs);
        }

        // Ends the current tick (Tick..Routes) or frame (Frame..Counters): every
        // part in the range records one sample, zero if it did no work.
        public static void Close(Part first,Part last)
        {
            if (!On) return;
            for (int p = (int)first; p <= (int)last; ++p)
            {
                long spent = pending[p];
                pending[p] = 0;
                latest[p] = spent;
                ++samples[p];
                total[p] += spent*toMs;
                if (spent > worst[p]) { worst[p] = spent; worstAt[p] = Clock; }
                ++histogram[p*Buckets+Bucket(spent*toMs)];
            }
        }

        static int Bucket(double ms)
        {
            if (ms < 1) return (int)(ms*100);
            if (ms < 10) return 100+(int)((ms-1)*10);
            if (ms < 100) return 190+(int)(ms-10);
            return Buckets-1;
        }

        static double Upper(int bucket) =>
            bucket < 100 ? (bucket+1)*.01 : bucket < 190 ? 1+(bucket-99)*.1 : bucket < 280 ? 10+(bucket-189) : double.PositiveInfinity;

        public static void Reset()
        {
            System.Array.Clear(pending,0,Parts);
            System.Array.Clear(worst,0,Parts);
            System.Array.Clear(samples,0,Parts);
            System.Array.Clear(total,0,Parts);
            System.Array.Clear(histogram,0,histogram.Length);
        }

        // The part's cost in the tick or frame closed last.
        public static double Last(Part part) => latest[(int)part]*toMs;
        public static int Samples(Part part) => samples[(int)part];
        public static double Max(Part part) => worst[(int)part]*toMs;
        public static int MaxAt(Part part) => worstAt[(int)part];
        public static double Mean(Part part) => samples[(int)part] == 0 ? 0 : total[(int)part]/samples[(int)part];

        // The upper edge of the bucket holding the given fraction of samples.
        public static double Percentile(Part part,double fraction)
        {
            int n = samples[(int)part];
            if (n == 0) return 0;
            int need = (int)System.Math.Ceiling(n*fraction), seen = 0;
            for (int b = 0; b < Buckets; ++b)
            {
                seen += histogram[(int)part*Buckets+b];
                if (seen >= need) return System.Math.Min(Upper(b),Max(part));
            }
            return Max(part);
        }

        // "part mean/p99/max(at)" for every part in the range that did any work.
        public static string Report(Part first,Part last)
        {
            var text = new System.Text.StringBuilder();
            for (var p = first; p <= last; ++p)
            {
                if (samples[(int)p] == 0 || worst[(int)p] == 0) continue;
                if (text.Length > 0) text.Append(", ");
                text.Append($"{p} {Mean(p):F3}/{Percentile(p,.99):F2}/{Max(p):F2}@{MaxAt(p)}");
            }
            return text.Length == 0 ? "nothing measured" : "mean/p99/max ms (at): "+text;
        }
    }
}
