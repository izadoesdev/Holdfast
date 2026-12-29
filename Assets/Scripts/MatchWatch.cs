using System;
using System.IO;
using UnityEngine;

namespace Siltline
{
    // The game clock measures progress. The real clock measures player input,
    // memory and disk cadence, even when a menu or the network stops the game.
    internal sealed class MatchWatch : IDisposable
    {
        const int Hz=Production.TicksPerSecond;
        readonly string redirect;
        readonly bool optedOut, useDefault;
        string Folder => useDefault ? Path.Combine(Application.persistentDataPath,"Diagnostics") : redirect;
        readonly LanSession lan;
        FieldDiagnostics core;
        Skirmish game;
        SquadVoices voices;
        int spoken;
        bool skipped, behind;
        LanStage stage;
        double nextFlush, nextHeap, pushedAt;
        long heap;
        Panel pushed;
        readonly (ushort code,double at)[] errors=new (ushort,double)[32];
        int nextError;

        struct UnitTrack
        {
            internal Vector2 Position;
            internal int Order, Since, RetryAt;
            internal bool Moving, Stuck, Blocked;
            internal SupplyLine Line;
        }

        struct FlagTrack
        {
            internal int Owner, Claim;
            internal int? EmptyAt;
        }

        UnitTrack[] units=Array.Empty<UnitTrack>();
        bool[] blockedRuns=Array.Empty<bool>();
        FlagTrack[] flags=Array.Empty<FlagTrack>();
        int sampled, changed, score, deaths, wounded;
        bool stalled;

        internal event System.Action<MatchReport> MatchClosed;
        internal bool Enabled => core?.Enabled==true;
        internal bool CanShare => Enabled && useDefault;
        internal bool DisabledByFlag => optedOut;

        internal MatchWatch(LanSession lan,bool enabled,string[] args=null)
        {
            this.lan=lan;
            args??=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-siltline-diagnostics");
            if (at>=0 && at+1<args.Length && !string.IsNullOrWhiteSpace(args[at+1]) &&
                !args[at+1].StartsWith("-",StringComparison.Ordinal)) redirect=args[at+1];
            useDefault=redirect==null && !Application.isBatchMode && !SavedOptions.Check &&
                !Array.Exists(args,arg=>arg.StartsWith("-check-",StringComparison.Ordinal));
            optedOut=Array.IndexOf(args,"-siltline-no-diagnostics")>=0;
            SetEnabled(enabled);
            if (Array.IndexOf(args,"-siltline-clear-diagnostics")>=0) Clear();
        }

        internal void SetEnabled(bool enabled)
        {
            if (optedOut || enabled==(core!=null)) return;
            if (!enabled)
            {
                // Withdrawing consent drops the open report. Dispose flushes only
                // events already observed, without synthesizing a match result.
                skipped|=game!=null;
                Detach();
                core.Warning-=Log;
                core.MatchClosed-=Relay;
                // No first write on opt-out when the entire match is still buffered.
                if (!Directory.Exists(Folder)) core.Clear();
                core.Dispose();
                core=null;
                return;
            }
            if (Folder is not string folder) return;
            core=new FieldDiagnostics(folder);
            core.Warning+=Log;
            core.MatchClosed+=Relay;
            nextFlush=Time.realtimeSinceStartupAsDouble+5;
            stage=LanStage.Idle;
            behind=false;
            pushed=Panel.Field;
        }

        static void Log(string line) => Debug.Log("Siltline diagnostics: "+line);
        void Relay(MatchReport report) => MatchClosed?.Invoke(report);
        public void Dispose() => SetEnabled(false);

        internal void Clear()
        {
            if (core!=null)
            {
                core.Clear();
                if (!core.InMatch && game!=null) { skipped=true; Detach(); }
                return;
            }
            if (Folder is not string folder) return;
            using var files=new FieldDiagnostics(folder);
            files.Warning+=Log;
            files.Clear();
        }

        internal void BeginMatch(Skirmish match,SquadVoices current=null)
        {
            if (match==game) return;
            if (game!=null) EndMatch("left");
            skipped=!Enabled;
            if (skipped) return;
            core.BeginMatch(new MatchReport {
                build=Application.version, platform=Application.platform.ToString(),
                session=lan.Guest ? "lan_guest" : lan.Hosting ? "lan_host" : "solo",
                district=match.Map.Layout.Id.ToString(), battle_mode=match.Rules.Mode.ToString(),
                difficulty=match.Rules.Rival.ToString()
            });
            if (!core.InMatch) return;
            game=match;
            game.OwnDesk.Net.Sent+=Call;
            ResetVoices(current);
            if (flags.Length!=game.Towns.Count) flags=new FlagTrack[game.Towns.Count];
            Array.Clear(errors,0,errors.Length);
            nextError=0;
            pushed=Panel.Field;
            sampled=-1;
            nextHeap=0; // the previous match's heap sample is not this match's peak
            nextFlush=Time.realtimeSinceStartupAsDouble+5;
            Progress();
            Sample();
        }

        void Call(RadioCall _) => core.RadioTraffic(game.Seconds);

        void ResetVoices(SquadVoices current)
        {
            voices=current;
            spoken=current?.Spoken ?? 0;
        }

        // Many reports can be superseded in the queue before one is heard.
        void Heard(SquadVoices current)
        {
            if (current!=voices) { ResetVoices(current); return; }
            int count=current?.Spoken ?? 0;
            if (count>spoken)
            {
                float now=Time.unscaledTime;
                for (int i=spoken;i<count;++i) core.RadioCall(now);
            }
            spoken=count;
        }

        void Detach()
        {
            if (game==null) return;
            game.OwnDesk.Net.Sent-=Call;
            game=null;
            ResetVoices(null);
            // Keep the buffers, but release supply lines and all observations of this match.
            Array.Clear(flags,0,flags.Length);
            Array.Clear(units,0,units.Length);
            Array.Clear(blockedRuns,0,blockedRuns.Length);
        }

        internal void EndMatch(string outcome)
        {
            if (skipped) { skipped=false; return; }
            if (core==null) return;
            ObserveLan();
            if (game==null) return;
            Heard(voices);
            Sample();
            float seconds=game.Seconds;
            Detach();
            core.EndMatch(outcome,seconds);
            nextFlush=Time.realtimeSinceStartupAsDouble+5;
        }

        void Record(DiagKind kind,int a=0,float x=0,ushort code=0,bool warn=false) =>
            core.Record(new DiagEvent { Kind=kind, A=a, X=x, Code=code, Warn=warn,
                Seconds=game?.Seconds ?? 0, Frame=Time.frameCount });

        internal void Frame(double now,float wall,bool gap,double simulation,double view,int ticks,int gc,SquadVoices current)
        {
            if (!Enabled || skipped) return;
            ObserveLan();
            if (game!=null)
            {
                Heard(current);
                if (now>=nextHeap)
                {
                    heap=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                    nextHeap=now+1;
                }
                core.Frame(wall,gap,(float)simulation,(float)view,ticks,gc,heap);
                Sample();
            }
            if (now<nextFlush) return;
            core.Flush();
            nextFlush=now+5;
        }

        internal void Mark()
        {
            if (!Enabled || skipped) return;
            Record(DiagKind.PlayerMark);
            core.Flush();
            nextFlush=Time.realtimeSinceStartupAsDouble+5;
        }

        internal void Order(Request kind,string error)
        {
            if (game==null || !Enabled) return;
            Progress();
            if (error==null) return;
            bool truck=kind is Request.Fleet or Request.Priority or Request.Deliver or Request.Assign or Request.Detach;
            // A failed LAN submission can return the connection status as its receipt.
            ushort code=lan.Stage==LanStage.Failed ? (ushort)0 : FieldDiagnostics.Code(error);
            Record(truck ? DiagKind.TruckOrderFailed : DiagKind.OrderFailed,(int)kind,code:code);
        }

        internal void Result(string error)
        {
            if (game==null || !Enabled || string.IsNullOrEmpty(error) || lan.Stage==LanStage.Failed) return;
            ushort code=FieldDiagnostics.Code(error);
            double now=Time.realtimeSinceStartupAsDouble;
            int count=1;
            for (int i=0;i<errors.Length;++i)
                if (errors[i].code==code && now-errors[i].at<=10) ++count;
            errors[nextError]=(code,now);
            nextError=(nextError+1)%errors.Length;
            if (count==3) Record(DiagKind.UiRepeatFailure,count,code:code);
        }

        internal void Push(Panel panel)
        {
            if (core==null || skipped) return;
            pushed=panel;
            pushedAt=Time.realtimeSinceStartupAsDouble;
        }

        internal void Back(Panel panel)
        {
            if (core==null || skipped || panel==Panel.Field) return;
            if (panel==pushed && Time.realtimeSinceStartupAsDouble-pushedAt<=1.5)
                Record(DiagKind.UiBacktrack,(int)panel);
            pushed=Panel.Field;
        }

        void Progress()
        {
            changed=game.Ticks;
            stalled=false;
        }

        void Sample()
        {
            int second=game.Ticks/Hz;
            if (sampled==second) return;
            sampled=second;
            for (int i=0;i<flags.Length;++i)
            {
                var town=game.Towns[i];
                ref var flag=ref flags[i];
                if (flag.Owner!=town.Owner || flag.Claim!=town.Claim) Progress();
                flag.Owner=town.Owner;
                flag.Claim=town.Claim;
                // Count from the start of grace until either side holds the flag again.
                DiagKind kind;
                if (flag.EmptyAt is int start)
                {
                    if (town.Owner==0 || town.VacantSeconds!=0) continue;
                    flag.EmptyAt=null;
                    kind=DiagKind.ObjectiveRegained;
                }
                else
                {
                    if (town.VacantSeconds<Town.Grace && !town.Abandoned) continue;
                    start=second-Town.Grace;
                    flag.EmptyAt=start;
                    kind=DiagKind.ObjectiveEmpty;
                }
                // The change belongs to the scoring second, even if observed several ticks later.
                core.Record(new DiagEvent { Kind=kind, A=i, X=second-start, Seconds=second, Frame=Time.frameCount });
            }

            int injuries=0;
            var groups=game.OwnGroups;
            if (groups.Count>units.Length) Array.Resize(ref units,Math.Max(groups.Count,units.Length*2));
            for (int i=0;i<groups.Count;++i) ObserveUnit(i,groups[i]);
            if (game.Sites.Count>blockedRuns.Length) Array.Resize(ref blockedRuns,Math.Max(game.Sites.Count,blockedRuns.Length*2));
            for (int i=0;i<game.Sites.Count;++i)
            {
                bool blocked=game.Sites[i].Truck?.Supply?.Blocked==true;
                if (blocked && !blockedRuns[i]) Record(DiagKind.TruckRetry,i);
                blockedRuns[i]=blocked;
            }

            int points=0,losses=0;
            for (int i=0;i<game.Armies.Count;i++)
            {
                int side=game.Armies[i].Side;
                points+=game.Score(side);
                var desk=game.Desk(side);
                losses+=desk.Fatalities;
                foreach (var group in desk.Units) injuries+=group.Wounded;
            }
            if (points!=score || losses!=deaths || injuries!=wounded) Progress();
            score=points;
            deaths=losses;
            wounded=injuries;
            if (!stalled && game.Ticks-changed>=180*Hz)
            {
                stalled=true;
                Record(DiagKind.MatchStall,x:(game.Ticks-changed)*Skirmish.Step,warn:true);
            }
        }

        void ObserveUnit(int index,Group group)
        {
            ref var track=ref units[index];
            // RetryAt also advances on a normal departure and on resume.
            // Count blocked attempts and retries of a missed bay only.
            var line=group.Supply;
            if (line!=track.Line)
            {
                track.Line=line;
                track.RetryAt=0;
                track.Blocked=false;
            }
            if (line!=null && line.RetryAt!=track.RetryAt)
            {
                if (line.Blocked || line.RetryAt>game.Ticks && (track.Blocked || line.Balked.Count>0))
                    Record(DiagKind.TruckRetry,index);
                track.RetryAt=line.RetryAt;
                track.Blocked=line.Blocked;
            }

            // Use the last reports available to the player, never live positions.
            if (!group.Ready || !group.ActiveOrder || group.Order!=Intent.Move)
            {
                track.Moving=false;
                return;
            }
            if (!track.Moving || track.Order!=group.Issued || (group.Position-track.Position).sqrMagnitude>=4)
            {
                track.Moving=true;
                track.Stuck=false;
                track.Order=group.Issued;
                track.Position=group.Position;
                track.Since=game.Ticks;
            }
            else if (!track.Stuck && game.Ticks-track.Since>=30*Hz)
            {
                track.Stuck=true;
                Record(DiagKind.UnitStuck,index,(game.Ticks-track.Since)*Skirmish.Step,warn:true);
            }
        }

        // Inspect network changes even in the lobby or during a voted pause.
        void ObserveLan()
        {
            if (stage!=lan.Stage)
            {
                stage=lan.Stage;
                Record(DiagKind.LanStage,(int)stage);
                if (stage==LanStage.Failed)
                    Record(DiagKind.LanFailed,(int)Failure(lan.Status),warn:true);
            }
            bool lagging=lan.GuestBehind;
            if (lagging && !behind && game!=null)
                Record(DiagKind.LanBehind,x:(game.Ticks-lan.Confirmed)*Skirmish.Step);
            behind=lagging;
        }

        // Only Failed has a safe reason to classify. Connecting status contains
        // an address, and even a failure can be an arbitrary OS socket message.
        static LanFailure Failure(string message) => message switch
        {
            "Connection timed out" or LanSession.StoodStill or "The host did not answer." or
            "The other computer stopped taking data." or "Nothing has come from the other computer for too long." => LanFailure.Timeout,
            "Cannot reach the other player" or "LAN play needs IPv4 and a valid port." or
            "Enter an IPv4 address on this network." => LanFailure.Unreachable,
            "Use the same game version on every computer" => LanFailure.Version,
            "The battle is no longer the same on both computers / Use the same game version" or "The battle could not be rebuilt the way it was" => LanFailure.Desync,
            "The maps differ / Use the same game version on every computer" => LanFailure.MapMismatch,
            "The host left the battle" or "The other player disconnected." or
            "The other player's connection is too slow." or "The other computer sent too much data." => LanFailure.Lost,
            _ => LanFailure.Other
        };
    }
}
