using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Siltline
{
    internal enum DiagKind : byte
    {
        MatchStart, MatchEnd, MatchStall, UnitStuck, ObjectiveEmpty, ObjectiveRegained,
        OrderFailed, TruckOrderFailed, TruckRetry, RadioBurst, LanStage, LanBehind,
        LanFailed, UiRepeatFailure, UiBacktrack, PlayerMark, SlowFrame, PerfRegression
    }

    internal enum LanFailure : byte { None, Timeout, Unreachable, Version, Desync, MapMismatch, Lost, Other }

    // Local events only. A and B hold game indices or counts, never network or player identities.
    // Kind                              A                       B              X                  Code
    // MatchStart, MatchEnd, PlayerMark  -
    // MatchStall                        -                                      stalled s
    // UnitStuck                         unit index                             no progress s
    // ObjectiveEmpty, ObjectiveRegained town index                             vacant s
    // OrderFailed, TruckOrderFailed     request                                                   error
    // TruckRetry                        truck index             retries
    // RadioBurst                        calls in last minute
    // LanStage, LanFailed               stage or LanFailure
    // LanBehind                         -                                      behind s
    // UiRepeatFailure                   request                 repeats                           error
    // UiBacktrack                       action                  previous
    // SlowFrame                         ticks                                  wall ms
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
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly string[] Names = {
            "match_start", "match_end", "match_stall", "unit_stuck", "objective_empty", "objective_regained",
            "order_failed", "truck_order_failed", "truck_retry", "radio_burst", "lan_stage", "lan_behind",
            "lan_failed", "ui_repeat_failure", "ui_backtrack", "player_mark", "slow_frame", "perf_regression"
        };
        static readonly string[] Reasons = {"none","timeout","unreachable","version","desync","map_mismatch","lost","other"};
        static readonly Dictionary<ushort,string> Templates = new();
        readonly string folder;
        readonly Func<DateTime> clock;
        readonly long maxFileBytes;
        readonly int maxFiles, maxDays;
        readonly DiagEvent[] ring = new DiagEvent[1024];
        readonly int[] counts = new int[Names.Length], wall = new int[1001], sim = new int[1001];
        readonly HashSet<(DiagKind,int)> warned = new();
        readonly StringBuilder text = new(1024);
        readonly HashSet<ushort> written = new();
        int pending, next, sequence, frames, slow, previousGc, collections, failure;
        long heapPeak;
        float emptySeconds, lastWarning, lastBurst;
        MatchFacts setup;
        string eventFile;
        long bytes;

        internal bool Enabled { get; private set; }
        internal bool InMatch { get; private set; }
        internal string Summary { get; private set; } = "";
        internal event System.Action<MatchReport> MatchClosed;
        internal event System.Action<string> Warning;

        internal FieldDiagnostics(string folder, Func<DateTime> clock = null, long maxFileBytes = 512*1024,
            int maxFiles = 8, int maxDays = 14)
        {
            this.folder = folder;
            this.clock = clock ?? (() => DateTime.UtcNow);
            this.maxFileBytes = maxFileBytes;
            this.maxFiles = Math.Max(1,maxFiles);
            this.maxDays = Math.Max(1,maxDays);
            Enabled = !string.IsNullOrEmpty(folder);
            lastWarning = float.NegativeInfinity;
            if (!Enabled || !Directory.Exists(folder)) return;
            try { Prune(clock: this.clock()); }
            catch (Exception) { Disable(); }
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
            warned.Clear();
            frames = slow = collections = failure = radioPeak = radioCount = radioTick = 0;
            Array.Clear(calls,0,calls.Length);
            previousGc = -1;
            heapPeak = 0;
            emptySeconds = 0;
            lastWarning = lastBurst = float.NegativeInfinity;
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
            pending = Math.Min(pending+1,ring.Length);
            ++counts[(int)e.Kind];
            if (e.Kind == DiagKind.LanFailed)
                failure = (uint)e.A < Reasons.Length ? e.A : (int)LanFailure.Other;
            if (e.Kind == DiagKind.ObjectiveEmpty) emptySeconds += e.X;
        }

        internal void Frame(float wallMs, bool gap, float simMs, float viewMs, int ticks, int gcCount, long heapBytes)
        {
            if (!InMatch || gap) return;
            ++frames;
            ++wall[Math.Clamp((int)(wallMs+.5f),0,wall.Length-1)];
            ++sim[Math.Clamp((int)(simMs*10+.5f),0,sim.Length-1)];
            if (wallMs > 25) ++slow;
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

        // One bucket per simulation tick (20 Hz) in (now - 60 s, now]. More than
        // 30 calls leaves under two seconds per exchange on the single voice channel.
        readonly int[] calls = new int[60*20];
        int radioTick, radioCount, radioPeak;

        internal void RadioCall(float seconds)
        {
            if (!InMatch) return;
            int tick = Math.Max(radioTick,(int)(seconds*20+.5f));
            if (tick-radioTick >= calls.Length)
            {
                Array.Clear(calls,0,calls.Length);
                radioCount = 0;
                radioTick = tick;
            }
            while (radioTick < tick)
            {
                int slot = ++radioTick%calls.Length;
                radioCount -= calls[slot];
                calls[slot] = 0;
            }
            ++calls[tick%calls.Length];
            radioPeak = Math.Max(radioPeak,++radioCount);
            if (radioCount <= 30 || seconds-lastBurst < 60) return;
            lastBurst = seconds;
            Record(new DiagEvent { Kind=DiagKind.RadioBurst, Seconds=seconds, Frame=frames, Warn=true, A=radioCount });
        }

        int Count(DiagKind kind) => counts[(int)kind];

        internal MatchReport EndMatch(string outcome, float seconds)
        {
            if (!InMatch) return default;
            var report = new MatchReport {
                build=Label(setup.Build), platform=Label(setup.Platform), session=Label(setup.Session),
                district=Label(setup.District), battle_mode=Label(setup.BattleMode), difficulty=Label(setup.Difficulty),
                outcome=outcome is "won" or "lost" or "draw" ? outcome : "left", minutes=(int)(seconds/60+.5f),
                stalls=Count(DiagKind.MatchStall), objective_empty_minutes=(int)(emptySeconds/60+.5f),
                order_failures=Count(DiagKind.OrderFailed), truck_order_failures=Count(DiagKind.TruckOrderFailed),
                radio_peak_per_minute=radioPeak, lan_failure=Reasons[failure], ui_repeat_failures=Count(DiagKind.UiRepeatFailure),
                frame_p95_ms=Percentile(wall,95), frame_p99_ms=Percentile(wall,99),
                slow_frame_pct=frames == 0 ? 0 : (int)((100L*slow+frames/2)/frames),
                sim_frame_p99_ms=Percentile(sim,99)/10f, heap_peak_mb=(int)(heapPeak >> 20)
            };
            Record(new DiagEvent { Kind=DiagKind.MatchEnd, Seconds=seconds, Frame=frames });
            InMatch = false;
            Flush();
            text.Clear().AppendLine($"{report.outcome}, {report.minutes} min, {report.district}, {report.battle_mode}, {report.difficulty}");
            if (report.stalls > 0) text.AppendLine($"Stalls: {report.stalls}");
            if (emptySeconds > 0) text.AppendLine($"Empty objectives: {emptySeconds:F0} s");
            if (report.order_failures > 0) text.AppendLine($"Failed orders: {report.order_failures}");
            if (report.truck_order_failures > 0) text.AppendLine($"Failed truck orders: {report.truck_order_failures}");
            if (radioPeak > 0) text.AppendLine($"Radio peak: {radioPeak}/min");
            if (failure != 0) text.AppendLine($"LAN failures: {Count(DiagKind.LanFailed)}, last {report.lan_failure}");
            if (report.ui_repeat_failures > 0) text.AppendLine($"Repeated failures: {report.ui_repeat_failures}");
            if (frames > 0) text.AppendLine($"Frame p50/p95/p99: {Percentile(wall,50)}/{report.frame_p95_ms}/{report.frame_p99_ms} ms, {report.slow_frame_pct}% over 25 ms, GC {collections}");
            Summary = text.ToString();
            if (Enabled)
            {
                try { File.WriteAllText(Path.Combine(folder,"summary.txt"),Summary); }
                catch (Exception) { Disable(); }
            }
            MatchClosed?.Invoke(report);
            return report;
        }

        void Notify(string message)
        {
            try { Warning?.Invoke(message); }
            catch (Exception) { } // A log listener must not bring down the game.
        }

        void Disable()
        {
            if (!Enabled) return;
            Enabled = InMatch = false;
            pending = 0;
            Notify("Local diagnostics disabled. Could not access the diagnostics folder.");
        }

        const string Stamp = "yyyyMMdd-HHmmss";

        static bool EventDate(string path, out DateTime date)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            date = default;
            return name.Length > 23 && name.StartsWith("events-",StringComparison.Ordinal) && name[22]=='-' &&
                int.TryParse(name.Substring(23),NumberStyles.None,Invariant,out _) &&
                DateTime.TryParseExact(name.Substring(7,15),Stamp,Invariant,DateTimeStyles.None,out date);
        }

        void Prune(DateTime clock, bool clear = false)
        {
            var paths = new List<string>();
            foreach (string path in Directory.GetFiles(folder,"events-*.ndjson"))
            {
                if (!EventDate(path,out var date)) continue;
                if (clear || date < clock.AddDays(-maxDays)) File.Delete(path);
                else paths.Add(path);
            }
            paths.Sort(StringComparer.Ordinal);
            for (int i=0;i<paths.Count-maxFiles;i++) File.Delete(paths[i]);
            string summary = Path.Combine(folder,"summary.txt");
            if (clear || File.GetLastWriteTimeUtc(summary) < clock.AddDays(-maxDays)) File.Delete(summary);
        }

        internal void Clear()
        {
            pending = 0;
            eventFile = null;
            Summary = "";
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            try
            {
                Prune(clock(),true);
                File.Delete(Path.Combine(folder,"matches.ndjson"));
            }
            catch (Exception) { Disable(); }
        }

        string EventLine(in DiagEvent e)
        {
            text.Clear().Append("{\"t\":").Append(e.Seconds.ToString("F1",Invariant)).Append(",\"f\":").Append(e.Frame)
                .Append(",\"k\":\"").Append(Names[(int)e.Kind]).Append('"');
            if (e.Warn) text.Append(",\"w\":true");
            if (e.A != 0 || e.Kind is DiagKind.UnitStuck or DiagKind.ObjectiveEmpty or DiagKind.ObjectiveRegained
                or DiagKind.OrderFailed or DiagKind.TruckOrderFailed or DiagKind.LanStage or DiagKind.SlowFrame)
                text.Append(",\"a\":").Append(e.A);
            if (e.B != 0) text.Append(",\"b\":").Append(e.B);
            if (e.X != 0) text.Append(",\"x\":").Append(e.X.ToString("F1",Invariant));
            if (e.Code != 0) text.Append(",\"c\":").Append(e.Code);
            return text.Append("}\n").ToString();
        }

        internal void Flush()
        {
            if (!Enabled || pending == 0) return;
            try
            {
                Directory.CreateDirectory(folder);
                using var buffer = new MemoryStream();
                while (pending > 0)
                {
                    var e = ring[(next+ring.Length-pending--)%ring.Length];
                    string line = EventLine(e);
                    if (e.Warn && e.Seconds-lastWarning >= 10 && warned.Add((e.Kind,e.A)))
                    {
                        lastWarning = e.Seconds;
                        Notify("Siltline " + Names[(int)e.Kind] + " at " + e.Seconds.ToString("F1",Invariant) + " s");
                    }
                    int size = Encoding.UTF8.GetByteCount(line);
                    if (size > maxFileBytes) continue;
                    if (eventFile == null || bytes+size > maxFileBytes)
                    {
                        Append(buffer);
                        var now = clock();
                        do eventFile = Path.Combine(folder,"events-"+now.ToString(Stamp,Invariant)+"-"+(++sequence).ToString("D6",Invariant)+".ndjson");
                        while (File.Exists(eventFile));
                        bytes = 0;
                        written.Clear();
                    }
                    buffer.Write(Encoding.UTF8.GetBytes(line));
                    bytes += size;
                }
                Append(buffer);
                Prune(clock());
            }
            catch (Exception) { Disable(); }
        }

        void Append(MemoryStream buffer)
        {
            if (buffer.Length == 0) return;
            using var file = new FileStream(eventFile,FileMode.Append,FileAccess.Write,FileShare.Read);
            buffer.WriteTo(file);
            buffer.SetLength(0);
        }

        public void Dispose()
        {
            Flush();
            Enabled = InMatch = false;
        }
    }
}
