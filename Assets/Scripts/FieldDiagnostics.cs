using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using JsonUtility = UnityEngine.JsonUtility;

namespace Siltline
{
    internal enum DiagKind : byte
    {
        MatchStart, MatchEnd, MatchStall, UnitStuck, ObjectiveEmpty, ObjectiveRegained,
        OrderFailed, TruckOrderFailed, TruckRetry, RadioBurst, LanStage, LanBehind,
        LanFailed, UiRepeatFailure, UiBacktrack, PlayerMark, SlowFrame, PerfRegression, RadioTraffic
    }

    internal enum LanFailure : byte { None, Timeout, Unreachable, Version, Desync, MapMismatch, Lost, Other }

    // Seconds uses the game clock except for RadioBurst (unscaled time) and
    // SlowFrame (focused wall time). A and B never contain player identities.
    // Kind                              A                       B              X                  Code
    // MatchStart, MatchEnd, PlayerMark  -
    // MatchStall                        -                                      stalled s
    // UnitStuck                         unit index                             no progress s
    // ObjectiveEmpty, ObjectiveRegained town index                             vacant s
    // OrderFailed, TruckOrderFailed     request                                                   error
    // TruckRetry                        truck or site index
    // RadioBurst                        heard per real minute
    // RadioTraffic                      peak per game minute    total sent
    // LanStage, LanFailed               stage or LanFailure
    // LanBehind                         -                                      behind s
    // UiRepeatFailure                   repeats                                                   error
    // UiBacktrack                       panel
    // SlowFrame                         ticks                   view ms x 10   wall ms
    // PerfRegression                    baseline p95 ms x 10                   current p95 ms
    internal struct DiagEvent
    {
        public DiagKind Kind;
        public bool Warn;
        public float Seconds;
        public int Frame;
        public int A, B;
        public float X;
        public ushort Code;
    }

    internal struct MatchFacts
    {
        public string Build, Platform, Session, District, BattleMode, Difficulty;
    }

    // The entire export contract. Dates, events and error text stay on this machine.
    [Serializable]
    internal struct MatchReport
    {
        public string build, platform, session, district, battle_mode, difficulty, outcome;
        public int minutes, stalls, objective_empty_minutes, order_failures, truck_order_failures, radio_peak_per_minute;
        public string lan_failure;
        public int ui_repeat_failures, frame_p95_ms, frame_p99_ms, slow_frame_pct;
        public float sim_frame_p99_ms;
        public int heap_peak_mb;
    }

    internal sealed class FieldDiagnostics : IDisposable
    {
        [Serializable]
        sealed class EventLine
        {
            public float t;
            public int f;
            public string k;
            public bool w;
            public int a, b;
            public float x;
            public ushort c;

            internal string Serialize(in DiagEvent e)
            {
                t=(float)Math.Round(e.Seconds,1);
                f=e.Frame;
                k=Names[(int)e.Kind];
                w=e.Warn;
                a=e.A;
                b=e.B;
                x=(float)Math.Round(e.X,1);
                c=e.Code;
                return JsonUtility.ToJson(this);
            }
        }

        [Serializable]
        struct DropLine
        {
            public string k;
            public int dropped;
        }

        [Serializable]
        struct CodeLine
        {
            public string k;
            public ushort c;
            public string m;
        }

        // A flat local record keeps the retention date out of MatchClosed.
        [Serializable]
        struct MatchLine
        {
            public string day, build, platform, session, district, battle_mode, difficulty, outcome;
            public int minutes, stalls, objective_empty_minutes, order_failures, truck_order_failures, radio_peak_per_minute;
            public string lan_failure;
            public int ui_repeat_failures, frame_p95_ms, frame_p99_ms, slow_frame_pct;
            public float sim_frame_p99_ms;
            public int heap_peak_mb;

            public MatchLine(DateTime now, in MatchReport r)
            {
                day=now.ToString(Day,Invariant);
                build=r.build; platform=r.platform; session=r.session; district=r.district;
                battle_mode=r.battle_mode; difficulty=r.difficulty; outcome=r.outcome;
                minutes=r.minutes; stalls=r.stalls; objective_empty_minutes=r.objective_empty_minutes;
                order_failures=r.order_failures; truck_order_failures=r.truck_order_failures;
                radio_peak_per_minute=r.radio_peak_per_minute; lan_failure=r.lan_failure;
                ui_repeat_failures=r.ui_repeat_failures; frame_p95_ms=r.frame_p95_ms;
                frame_p99_ms=r.frame_p99_ms; slow_frame_pct=r.slow_frame_pct;
                sim_frame_p99_ms=r.sim_frame_p99_ms; heap_peak_mb=r.heap_peak_mb;
            }
        }

        const string Day = "yyyy-MM-dd", Stamp = "yyyyMMdd-HHmmss";
        const int HistoryLimit = 200;
        // Real seconds, compared with file times: a crashed player's lock, and how
        // recently another player must have written its event file to count as open.
        const double StaleLock = 30, ActiveFile = 600;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly string[] Names = {
            "match_start", "match_end", "match_stall", "unit_stuck", "objective_empty", "objective_regained",
            "order_failed", "truck_order_failed", "truck_retry", "radio_burst", "lan_stage", "lan_behind",
            "lan_failed", "ui_repeat_failure", "ui_backtrack", "player_mark", "slow_frame", "perf_regression", "radio_traffic"
        };
        static readonly string[] Reasons = {"none","timeout","unreachable","version","desync","map_mismatch","lost","other"};
        static readonly Dictionary<ushort,string> Templates = new();
        readonly string folder;
        readonly Func<DateTime> clock;
        readonly long maxFileBytes;
        readonly int maxFiles, maxDays;
        readonly DiagEvent[] ring = new DiagEvent[1024];
        readonly EventLine eventLine = new();
        readonly int[] counts = new int[Names.Length], wall = new int[1001], sim = new int[1001];
        readonly HashSet<(DiagKind,int)> warned = new();
        readonly StringBuilder text = new(1024);
        readonly HashSet<ushort> written = new();
        readonly List<MatchLine> history = new(HistoryLimit);
        readonly Queue<(DateTime day,string json)> unsaved = new(4);
        readonly string suffix = unchecked((uint)Guid.NewGuid().GetHashCode()).ToString("D10",Invariant);
        readonly Dictionary<ushort,int> truckErrors = new();
        readonly RadioMinute heard = new(1000), traffic = new(20);
        int emptyObjectives;
        double emptySeconds, focusedSeconds, nextSlow;
        int pending, dropped, next, sequence, frames, slow, previousGc, collections, failure;
        long heapPeak;
        float lastBurst;
        DateTime lastWarning;
        MatchFacts setup;
        StreamWriter events;
        long bytes, historyBytes;
        int historyLines;
        DateTime historyDay, eventDay;
        bool warnedBusy, startupError;

        internal bool Enabled { get; private set; }
        internal bool InMatch { get; private set; }
        internal string Summary { get; private set; } = "";
        internal event System.Action<MatchReport> MatchClosed;
        const string StorageWarning = "Local diagnostics disabled. Could not access the diagnostics folder.";
        System.Action<string> warning;
        internal event System.Action<string> Warning
        {
            add
            {
                warning += value;
                if (!startupError) return;
                startupError = false;
                Notify(StorageWarning);
            }
            remove => warning -= value;
        }

        internal FieldDiagnostics(string folder, Func<DateTime> clock = null, long maxFileBytes = 512*1024,
            int maxFiles = 8, int maxDays = 14)
        {
            this.folder = folder;
            this.clock = clock ?? (() => DateTime.UtcNow);
            this.maxFileBytes = maxFileBytes;
            this.maxFiles = Math.Max(1,maxFiles);
            this.maxDays = Math.Max(1,maxDays);
            Enabled = !string.IsNullOrEmpty(folder);
            if (!Enabled) return;
            try
            {
                var now = this.clock();
                historyDay = now.Date;
                if (!Directory.Exists(folder)) return;
                Prune(now);
                if (File.Exists(Matches))
                {
                    using var guard = TryLock();
                    ReadHistory(now,load:true,trim:guard != null);
                }
            }
            catch (FileNotFoundException) { } // Another player cleared history at startup.
            catch (Exception) { Enabled = false; startupError = true; }
        }

        // Only game-authored order errors may reach here. Ignore variable quantities in both
        // the FNV-1a code and the text. Zero is reserved for events without an error.
        internal static ushort Code(string error)
        {
            if (string.IsNullOrEmpty(error)) return 0;
            uint hash = 2166136261;
            foreach (char c in error)
                if (!char.IsDigit(c)) hash = unchecked((hash ^ c)*16777619);
            ushort code = (ushort)(hash & 65535);
            if (code == 0) code = 1;
            if (!Templates.ContainsKey(code))
            {
                var message = new StringBuilder();
                foreach (char c in error) if (!char.IsDigit(c)) message.Append(c);
                Templates.Add(code,message.ToString().Trim());
            }
            return code;
        }

        static string Label(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 32) return "unknown";
            foreach (char c in value)
                if (!char.IsLetterOrDigit(c) && c != '.' && c != '-' && c != '_') return "unknown";
            return value;
        }

        internal void BeginMatch(in MatchFacts facts)
        {
            if (!Enabled) return;
            Flush();
            if (!Enabled) return;
            setup = facts;
            Array.Clear(counts,0,counts.Length);
            Array.Clear(wall,0,wall.Length);
            Array.Clear(sim,0,sim.Length);
            truckErrors.Clear();
            heard.Reset();
            traffic.Reset();
            warned.Clear();
            frames = slow = collections = failure = emptyObjectives = 0;
            previousGc = -1;
            heapPeak = 0;
            emptySeconds = focusedSeconds = nextSlow = 0;
            lastBurst = float.NegativeInfinity;
            InMatch = true;
            Record(new DiagEvent { Kind=DiagKind.MatchStart });
        }

        // The ring keeps the most recent detail between flushes. Counts include even
        // events displaced by a flood. Formatting, deduplication and IO happen at flush.
        internal void Record(in DiagEvent e)
        {
            if (!Enabled || (int)e.Kind >= counts.Length) return;
            ring[next] = e;
            next = (next+1)%ring.Length;
            if (pending == ring.Length) ++dropped;
            else ++pending;
            ++counts[(int)e.Kind];
            if (e.Kind == DiagKind.LanFailed)
                failure = (uint)e.A < Reasons.Length ? e.A : (int)LanFailure.Other;
            if (e.Kind == DiagKind.TruckOrderFailed && e.Code != 0)
            {
                truckErrors.TryGetValue(e.Code,out int failures);
                truckErrors[e.Code] = failures+1;
            }
            // The observer sends one edge per change. Subtract each vacancy's start
            // and add its end, including the initial grace period and overlapping towns.
            if (e.Kind == DiagKind.ObjectiveEmpty)
            {
                ++emptyObjectives;
                emptySeconds += e.X-e.Seconds;
            }
            if (e.Kind == DiagKind.ObjectiveRegained && emptyObjectives > 0)
            {
                --emptyObjectives;
                emptySeconds += e.Seconds;
            }
        }

        internal void Frame(float wallMs, bool gap, float simMs, float viewMs, int ticks, int gcCount, long heapBytes)
        {
            if (!InMatch) return;
            if (gap) { previousGc = gcCount; return; }
            ++frames;
            ++wall[Math.Clamp((int)(wallMs+.5f),0,wall.Length-1)];
            ++sim[Math.Clamp((int)(simMs*10+.5f),0,sim.Length-1)];
            focusedSeconds += wallMs*.001;
            if (wallMs > 25)
            {
                ++slow;
                // Keep one detailed frame per two seconds during a sustained slowdown.
                if (focusedSeconds >= nextSlow)
                {
                    nextSlow = focusedSeconds+2;
                    Record(new DiagEvent { Kind=DiagKind.SlowFrame, Seconds=(float)focusedSeconds, Frame=frames,
                        A=ticks, B=(int)(viewMs*10+.5f), X=wallMs });
                }
            }
            if (previousGc >= 0) collections += Math.Max(0,gcCount-previousGc);
            previousGc = gcCount;
            heapPeak = Math.Max(heapPeak,heapBytes);
        }

        int Percentile(int[] bins, int percent)
        {
            long need = (frames*(long)percent+99)/100;
            for (int i=0;i<bins.Length;i++) if ((need -= bins[i]) <= 0) return i;
            return 0;
        }

        // Keep only occupied ticks in (now - 60 s, now]. Voice and network
        // clocks keep their original millisecond and game-tick precision.
        sealed class RadioMinute
        {
            readonly Queue<(int tick,int calls)> earlier = new(64);
            readonly int frequency;
            int tick, current, count;
            internal int Peak, Total;

            internal RadioMinute(int frequency) => this.frequency = frequency;

            internal void Reset()
            {
                earlier.Clear();
                tick = current = count = Peak = Total = 0;
            }

            internal int Add(float seconds)
            {
                int now = (int)(seconds*frequency+.5f);
                if (now > tick)
                {
                    int cutoff = now-60*frequency;
                    if (tick <= cutoff)
                    {
                        earlier.Clear();
                        count = 0;
                    }
                    else
                    {
                        while (earlier.Count > 0 && earlier.Peek().tick <= cutoff)
                            count -= earlier.Dequeue().calls;
                        if (current > 0) earlier.Enqueue((tick,current));
                    }
                    tick = now;
                    current = 0;
                }
                ++current;
                ++Total;
                Peak = Math.Max(Peak,++count);
                return count;
            }
        }

        internal void RadioTraffic(float gameSeconds)
        {
            if (InMatch) traffic.Add(gameSeconds);
        }

        internal void RadioCall(float unscaledSeconds)
        {
            if (!InMatch) return;
            // More than 30 lines leaves under two seconds per line on the single voice channel.
            int count = heard.Add(unscaledSeconds);
            if (count <= 30 || unscaledSeconds-lastBurst < 60) return;
            lastBurst = unscaledSeconds;
            Record(new DiagEvent { Kind=DiagKind.RadioBurst, Seconds=unscaledSeconds, Frame=frames, Warn=true, A=count });
        }

        int Count(DiagKind kind) => counts[(int)kind];

        internal MatchReport EndMatch(string outcome, float seconds)
        {
            if (!InMatch) return default;
            emptySeconds += emptyObjectives*seconds;
            if (traffic.Total > 0)
                Record(new DiagEvent { Kind=DiagKind.RadioTraffic, Seconds=seconds, Frame=frames, A=traffic.Peak, B=traffic.Total });
            var report = new MatchReport {
                build=Label(setup.Build), platform=Label(setup.Platform), session=Label(setup.Session),
                district=Label(setup.District), battle_mode=Label(setup.BattleMode), difficulty=Label(setup.Difficulty),
                outcome=outcome is "won" or "lost" or "draw" ? outcome : "left", minutes=(int)(seconds/60+.5f),
                stalls=Count(DiagKind.MatchStall), objective_empty_minutes=(int)(emptySeconds/60+.5f),
                order_failures=Count(DiagKind.OrderFailed), truck_order_failures=Count(DiagKind.TruckOrderFailed),
                radio_peak_per_minute=heard.Peak, lan_failure=Reasons[failure], ui_repeat_failures=Count(DiagKind.UiRepeatFailure),
                frame_p95_ms=Percentile(wall,95), frame_p99_ms=Percentile(wall,99),
                slow_frame_pct=frames == 0 ? 0 : (int)((100L*slow+frames/2)/frames),
                sim_frame_p99_ms=Percentile(sim,99)/10f, heap_peak_mb=(int)(heapPeak >> 20)
            };
            DateTime now = clock();
            var line = new MatchLine(now,report);
            float baseline = Baseline(line,now);
            bool regression = baseline > 0 && report.frame_p95_ms > baseline*1.25f && report.frame_p95_ms >= baseline+2;
            if (regression)
                Record(new DiagEvent { Kind=DiagKind.PerfRegression, Seconds=seconds, Frame=frames,
                    A=(int)(baseline*10), X=report.frame_p95_ms, Warn=true });
            Record(new DiagEvent { Kind=DiagKind.MatchEnd, Seconds=seconds, Frame=frames });
            InMatch = false;
            Summarize(report,regression ? baseline : 0);
            if (history.Count == HistoryLimit) history.RemoveAt(0);
            history.Add(line);
            try
            {
                // Serialize before taking the shared file lock, including on first use.
                string json = JsonUtility.ToJson(line);
                if (unsaved.Count == 4)
                {
                    unsaved.Dequeue();
                    Busy();
                }
                unsaved.Enqueue((now.Date,json));
                Flush();
                if (Enabled) Replace(Path.Combine(folder,"summary.txt"),Summary,now);
            }
            catch (Exception) { Disable(); }
            try { MatchClosed?.Invoke(report); }
            catch (Exception) { Notify("A diagnostics listener could not read the match report."); }
            return report;
        }

        void Summarize(in MatchReport report, float regression)
        {
            text.Clear().AppendLine($"{report.outcome}, {report.minutes} min, {report.session}, {report.district}, {report.battle_mode}, {report.difficulty}");
            if (report.stalls > 0) text.AppendLine($"Stalls: {report.stalls}");
            if (Count(DiagKind.UnitStuck) > 0) text.AppendLine($"Units stopped moving: {Count(DiagKind.UnitStuck)} times");
            if (emptySeconds > 0) text.AppendLine($"Empty objectives: {emptySeconds:F0} s");
            if (report.order_failures > 0) text.AppendLine($"Failed orders: {report.order_failures}");
            if (report.truck_order_failures > 0)
            {
                text.AppendLine($"Failed truck orders: {report.truck_order_failures}");
                for (int i=0;i<3;i++)
                {
                    ushort top = 0;
                    foreach (var code in Templates.Keys)
                        if (truckErrors.TryGetValue(code,out int failures) && (top == 0 || failures > truckErrors[top])) top = code;
                    if (top == 0) break;
                    text.AppendLine($"  {truckErrors[top]} × {Templates[top]}");
                    truckErrors.Remove(top);
                }
            }
            if (Count(DiagKind.TruckRetry) > 0) text.AppendLine($"Truck retries: {Count(DiagKind.TruckRetry)}");
            if (heard.Total > 0 || traffic.Total > 0)
                text.AppendLine($"Radio: heard peak {heard.Peak}/min, network peak {traffic.Peak}/game-min, {traffic.Total} sent");
            if (failure != 0) text.AppendLine($"LAN failures: {Count(DiagKind.LanFailed)}, last {report.lan_failure}");
            if (Count(DiagKind.LanBehind) > 0) text.AppendLine($"Guest lag events: {Count(DiagKind.LanBehind)}");
            if (report.ui_repeat_failures > 0) text.AppendLine($"Repeated failures: {report.ui_repeat_failures}");
            if (Count(DiagKind.UiBacktrack) > 0) text.AppendLine($"Quick menu returns: {Count(DiagKind.UiBacktrack)}");
            if (frames > 0) text.AppendLine($"Frame p50/p95/p99: {Percentile(wall,50)}/{report.frame_p95_ms}/{report.frame_p99_ms} ms, {report.slow_frame_pct}% over 25 ms, GC {collections}");
            if (regression > 0) text.AppendLine($"Performance regression: p95 {report.frame_p95_ms} ms vs {regression:0.#} ms");
            Summary = text.ToString();
        }

        void Notify(string message)
        {
            try { warning?.Invoke(message); }
            catch (Exception) { } // A log listener must not bring down the game.
        }

        void Disable()
        {
            if (!Enabled) return;
            Enabled = InMatch = false;
            pending = 0;
            try { CloseEvents(); } catch (Exception) { }
            Notify(StorageWarning);
        }

        string matches;
        string Matches => matches ??= Path.Combine(folder,"matches.ndjson");

        bool Recent(in MatchLine line, DateTime now) =>
            DateTime.TryParseExact(line.day,Day,Invariant,DateTimeStyles.None,out var date) &&
            date <= now.Date && (now.Date-date).Days < maxDays;

        float Baseline(in MatchLine current, DateTime now)
        {
            int[] samples = new int[5];
            int n = 0;
            for (int i=history.Count-1;i>=0 && n<samples.Length;i--)
            {
                var past = history[i];
                if (past.build == current.build && past.platform == current.platform && past.district == current.district &&
                    past.frame_p95_ms > 0 && Recent(past,now)) samples[n++] = past.frame_p95_ms;
            }
            if (n < 3) return 0;
            Array.Sort(samples,0,n);
            return (samples[(n-1)/2]+samples[n/2])*.5f;
        }

        // Unity's Mono and IL2CPP enforce FileShare only inside one process, so
        // another player is kept out by the lock file's existence: CreateNew is
        // atomic on every platform. A lock left by a crashed player goes stale.
        // No waiting for another player mid-frame.
        sealed class HistoryLock : IDisposable
        {
            readonly string path;
            FileStream file;
            HistoryLock(string path, FileStream file) { this.path = path; this.file = file; }

            internal static HistoryLock Take(string folder)
            {
                string path = Path.Combine(folder,"matches.lock");
                for (int attempt=0;attempt<2;attempt++)
                {
                    try { return new HistoryLock(path,File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)); }
                    catch (IOException)
                    {
                        // A lock released since the attempt reads as long stale: retry once.
                        if (attempt > 0 || (DateTime.UtcNow-File.GetLastWriteTimeUtc(path)).TotalSeconds < StaleLock) return null;
                        try { File.Delete(path); } catch (IOException) { return null; }
                    }
                }
                return null;
            }

            public void Dispose()
            {
                if (file == null) return;
                file.Dispose();
                file = null;
                try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        HistoryLock TryLock() => HistoryLock.Take(folder);

        void Busy()
        {
            if (warnedBusy) return;
            warnedBusy = true;
            Notify("Match history busy. A local match report could not be saved.");
        }

        // Read once for the baseline. Subsequent scans are for trimming only, or
        // when another player changed the file since we last appended to it.
        void ReadHistory(DateTime now, bool load, bool trim)
        {
            var lines = new Queue<string>(HistoryLimit);
            bool changed = false;
            // Other players append complete lines under this same lock. Between
            // day changes only their line count is needed, never their baseline.
            bool checkDays = load || historyDay != now.Date || historyBytes < 0;
            using (var file = File.Open(Matches,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using (var input = new StreamReader(file))
            {
                historyBytes = file.Length;
                if (file.Length > 0)
                {
                    file.Seek(-1,SeekOrigin.End);
                    changed = file.ReadByte() != '\n';
                    checkDays |= changed;
                    file.Position = 0;
                }
                while (input.ReadLine() is string json)
                {
                    MatchLine line = default;
                    if (checkDays)
                    {
                        try { line = JsonUtility.FromJson<MatchLine>(json); }
                        catch (Exception) { changed = true; continue; }
                        if (!Recent(line,now) || string.IsNullOrEmpty(line.build) ||
                            string.IsNullOrEmpty(line.platform) || string.IsNullOrEmpty(line.district))
                        {
                            changed = true;
                            continue;
                        }
                    }
                    if (lines.Count == HistoryLimit)
                    {
                        lines.Dequeue();
                        if (load) history.RemoveAt(0);
                        changed = true;
                    }
                    lines.Enqueue(json);
                    if (load) history.Add(line);
                }
            }
            historyLines = lines.Count;
            historyDay = now.Date;
            if (!trim) { historyBytes = -1; return; }
            while (lines.Count+unsaved.Count > HistoryLimit)
            {
                lines.Dequeue();
                changed = true;
            }
            if (!changed) return;
            text.Clear();
            foreach (var json in lines) text.Append(json).Append('\n');
            Replace(Matches,text.ToString(),now);
            historyBytes = new FileInfo(Matches).Length;
            historyLines = lines.Count;
        }

        void SaveMatches(DateTime now)
        {
            using var guard = TryLock();
            if (guard == null) return;
            while (unsaved.Count > 0 && (now.Date-unsaved.Peek().day).Days >= maxDays) unsaved.Dequeue();
            var file = new FileInfo(Matches);
            if (!file.Exists) historyLines = 0;
            else if (file.Length != historyBytes || historyDay != now.Date || historyLines+unsaved.Count > HistoryLimit)
                ReadHistory(now,load:false,trim:true);
            using (var output = new StreamWriter(Matches,true))
                foreach (var line in unsaved) output.WriteLine(line.json);
            historyLines += unsaved.Count;
            historyDay = now.Date;
            historyBytes = new FileInfo(Matches).Length;
            unsaved.Clear();
        }

        static void Replace(string path, string content, DateTime now)
        {
            string temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
            using var stream = File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            try
            {
                using (var writer = new StreamWriter(stream)) writer.Write(content);
                File.SetLastWriteTimeUtc(temp,now);
                if (!File.Exists(path))
                {
                    try { File.Move(temp,path); return; }
                    catch (IOException) when (File.Exists(path)) { } // Another player finished first.
                }
                File.Replace(temp,path,null);
            }
            finally { File.Delete(temp); }
        }

        static bool EventDate(string path, out DateTime date)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            date = default;
            return Path.GetExtension(path)==".ndjson" && name.Length > 23 &&
                name.StartsWith("events-",StringComparison.Ordinal) && name[22]=='-' &&
                ulong.TryParse(name.Substring(23),NumberStyles.None,Invariant,out _) &&
                DateTime.TryParseExact(name.Substring(7,15),Stamp,Invariant,DateTimeStyles.None,out date);
        }

        // Another running player may still be writing its newest event file, and
        // Unity's runtimes cannot tell from here whether it is open. Automatic
        // retention leaves another player's recent file alone. Clear, asked for by
        // the player, removes it anyway: on macOS the other writer keeps its
        // unlinked file and loses only what it writes afterwards.
        // Event files rotate daily, so an open one is named today or yesterday.
        bool Active(string path, DateTime named, DateTime now) =>
            !Path.GetFileName(path).Contains("-"+suffix) && named >= now.Date.AddDays(-1) &&
            (DateTime.UtcNow-File.GetLastWriteTimeUtc(path)).TotalSeconds < ActiveFile;

        // Windows refuses to delete a file another player holds open.
        static bool TryDelete(string path)
        {
            try
            {
                using (File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)) { }
                File.Delete(path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void Prune(DateTime now, bool clear = false)
        {
            var paths = new List<string>();
            foreach (string path in Directory.GetFiles(folder,"events-*.ndjson"))
            {
                if (!EventDate(path,out var date) || !clear && Active(path,date,now)) continue;
                if (clear || date < now.AddDays(-maxDays)) TryDelete(path);
                else paths.Add(path);
            }
            paths.Sort(StringComparer.Ordinal);
            int excess = paths.Count-maxFiles;
            foreach (var path in paths)
            {
                if (excess <= 0) break;
                if (TryDelete(path)) --excess;
            }
            string summary = Path.Combine(folder,"summary.txt");
            if (File.Exists(summary) && (clear || File.GetLastWriteTimeUtc(summary) < now.AddDays(-maxDays))) TryDelete(summary);
        }

        internal void Clear()
        {
            pending = dropped = 0;
            InMatch = false;
            history.Clear();
            unsaved.Clear();
            historyLines = 0;
            historyBytes = 0;
            Summary = "";
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                CloseEvents();
                if (!Directory.Exists(folder)) return;
                Prune(clock(),true);
                if (!File.Exists(Matches)) return;
                using var guard = TryLock();
                if (guard == null || !TryDelete(Matches)) Notify("Match history busy. Could not clear it.");
            }
            catch (Exception) { Disable(); }
        }

        void CloseEvents()
        {
            var writer = events;
            events = null;
            writer?.Dispose();
        }

        void Rotate(DateTime now)
        {
            CloseEvents();
            string prefix = "events-"+now.ToString(Stamp,Invariant)+"-"+suffix;
            while (true)
            {
                string path = Path.Combine(folder,prefix+(++sequence).ToString("D8",Invariant)+".ndjson");
                try
                {
                    events = new StreamWriter(File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
                    break;
                }
                catch (IOException) when (File.Exists(path)) { }
            }
            written.Clear();
            bytes = 0;
            eventDay = now.Date;
            Prune(now);
        }

        void WriteEvent(DateTime now, string json, ushort code = 0)
        {
            int size = Encoding.UTF8.GetByteCount(json)+1;
            if (size > maxFileBytes) { ++dropped; return; }
            if (events == null || eventDay != now.Date || bytes+size > maxFileBytes) Rotate(now);
            if (code != 0 && !written.Contains(code) && Templates.TryGetValue(code,out string message))
            {
                string key = JsonUtility.ToJson(new CodeLine { k="code", c=code, m=message });
                int keySize = Encoding.UTF8.GetByteCount(key)+1;
                if (keySize+size <= maxFileBytes)
                {
                    if (bytes+keySize+size > maxFileBytes) Rotate(now);
                    events.Write(key);
                    events.Write('\n');
                    bytes += keySize;
                    written.Add(code);
                }
            }
            events.Write(json);
            events.Write('\n');
            bytes += size;
        }

        internal void Flush()
        {
            if (!Enabled || (pending == 0 && unsaved.Count == 0 && dropped == 0)) return;
            try
            {
                Directory.CreateDirectory(folder);
                var now = clock();
                while (pending > 0)
                {
                    var e = ring[(next+ring.Length-pending--)%ring.Length];
                    WriteEvent(now,eventLine.Serialize(e),e.Code);
                    if (e.Warn && (now-lastWarning).TotalSeconds >= 10 && warned.Add((e.Kind,e.A)))
                    {
                        lastWarning = now;
                        Notify($"{Names[(int)e.Kind]} at {e.Seconds:F1} s");
                    }
                }
                if (dropped > 0)
                {
                    WriteEvent(now,JsonUtility.ToJson(new DropLine { k="dropped", dropped=dropped }));
                    dropped = 0;
                }
                events?.Flush();
                if (unsaved.Count > 0) SaveMatches(now);
            }
            catch (Exception) { Disable(); }
        }

        public void Dispose()
        {
            Flush();
            if (Enabled && unsaved.Count > 0) Busy();
            try { CloseEvents(); }
            catch (Exception) { Disable(); }
            Enabled = InMatch = false;
        }
    }
}
