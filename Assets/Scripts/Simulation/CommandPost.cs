using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Changes known to headquarters, independent of caption and speech cooldowns.
    internal enum DeskUpdate : byte
    {
        None, Built, TownTaken, UnderFire, ManDown, TownLost, Received, Refused,
        SiteOverrun, SiteLost, HeadquartersLost,
        Info, Order, Arrived, Incoming, Pinned, DoorClash, EnemyInfantry, EnemyVehicle, EnemySite,
        EnemySurrender, Surrender, LowAmmo, EmptyAmmo, Killed, Destroyed, Hull, Abandoned, Restored,
        FireMission, Smoke, AttackStopped, HoldingBack, TruckLost, LineLost, Evacuate,
        Contested, Losing, NeedBlock, Unoccupied, Neutral, Retaken, Taken, Collapsed, Damaged,
        RoadBlocked, NeedRunner, RunnerLost, CrewDown, Unmanned, ExitBlocked,
        PhoneCut, Wired, Mine, Hazard, Interrupted, Delivery,
        Disabled, SquadLost, EnemyDestroyed, EnemyAbandoned, EnemyDisabled, Impact,
        Missile, Duel, EnemyAirDefence, EnemyAircraft, DroneUnderFire, DroneLost, EnemyDroneDown, Decoyed, DustWall, Intercepted, CrewHome, EnemyWork, EngineHeard, EnemyDown, Course
    }
    internal delegate void DeskReport(DeskUpdate kind,Vector2 at,int unit=-1);

    // The radio and HUD share the same words. Cache ticking labels while they are on screen.
    internal static class TimeLabel
    {
        static readonly string[] seconds=new string[600];
        internal static string Seconds(int count)
        {
            if ((uint)count<seconds.Length && seconds[count]!=null) return seconds[count];
            string value=count.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+"\u00a0s";
            if ((uint)count<seconds.Length) seconds[count]=value;
            return value;
        }
    }

    public readonly struct Dispatch
    {
        // At is receipt time. Keep the reported fix even if its source moves
        // and identify the line independently of its index in the rolling log.
        public readonly int Serial, At, ObservedAt;
        public readonly Vector2? Position;
        public readonly string Text;
        public readonly bool Urgent;
        internal readonly (string Depot,int Supplies,int People)? Load;
        internal readonly DeskUpdate Kind;
        internal bool Heard => Kind is DeskUpdate.Hazard or DeskUpdate.EngineHeard && !Position.HasValue;
        internal readonly int Unit;
        readonly int? hits;
        internal (int Unit,int Count)? Damage => hits.HasValue ? (Unit,hits.Value) : null;
        internal readonly LossReport? Cause;
        // What a headline names: enemy armour or aircraft seen by our own people, an army's headquarters, a group or an exit.
        internal readonly string Subject;
        // Gone for good, or standing where the enemy can take it. Such news waits until somebody has seen it.
        internal bool Critical => Kind is DeskUpdate.Destroyed or DeskUpdate.Abandoned or DeskUpdate.Disabled or DeskUpdate.SquadLost ?
            Unit>=0 : Kind is DeskUpdate.SiteLost or DeskUpdate.HeadquartersLost or DeskUpdate.TownLost;

        internal Dispatch(int tick,DeskUpdate kind,string text,bool urgent,int serial,Vector2? position,int observedAt,
            (string Depot,int Supplies,int People)? load=null,int unit=-1,int? damage=null,LossReport? cause=null,string subject=null)
        {
            (Cause,Subject)=(cause,subject);
            (Serial,At,ObservedAt)=(serial,tick,observedAt);
            (Kind,Text,Urgent)=(kind,text,urgent);
            (Unit,Position,Load,hits)=(unit,position,load,damage);
        }
    }

    public sealed class CommandPost
    {
        readonly FieldSize size;
        public CommandPost(FieldSize size=default) => this.size=size;

        public const int Expiry = 740;
        static bool InHistory(int observed,int now) => now-observed<Expiry;
        public readonly List<Group> Units=new();
        [LanLocal("Last drawn pose of an unrecovered soldier whose slot has been refilled. No longer an actor.")]
        internal readonly List<(Group group,int slot,int key,Motion pose)> LeftBehind=new();
        // Enemy bases as last reported. Every army has one headquarters among its own.
        internal readonly Dictionary<int,(Vector2 at,bool main)> KnownBases=new();
        // The other headquarters of a pair. The two share what they are told.
        internal CommandPost Ally;
        // Armies that went home for good, one bit a seat. Everybody hears of it.
        internal int WentHome;
        internal bool Gone(int seat) => (WentHome>>seat&1)!=0;
        internal readonly Dictionary<int,(int observed,bool taken)> SiteUpdates=new();
        readonly Dictionary<Vector2,int> siteByPosition=new();
        internal int OutpostRevision { get; private set; }
        internal bool ReviewPending;
        // Only players need a voice channel.
        internal Action<string> Notice;
        internal DeskReport Reported;
        internal RadioNet Net;

        internal bool SiteTaken(int index) => SiteUpdates.TryGetValue(index,out var report) && report.taken;

        // The scout and capture reports use the fixed site centre, not the door.
        internal int OccupiedAt(Vector2 location)
        {
            if (!siteByPosition.TryGetValue(location,out int index)) return -1;
            var report=SiteUpdates[index];
            return report.taken ? -1 : report.observed;
        }

        internal void BaseReport(int index,Vector2 location,bool occupied,int observed,bool main=false) =>
            SiteReport(index,Works.ForwardBase,location,occupied,observed,main);

        // A capture can reach the desk before an older sighting still on the radio.
        // Only FOBs belong in the commander's objectives and supply route planning.
        internal bool SiteReport(int index,Works type,Vector2 location,bool occupied,int observed,bool main=false)
        {
            if (SiteUpdates.TryGetValue(index,out var previous) && previous.observed>=observed) return false;
            SiteUpdates[index]=(observed,!occupied);
            siteByPosition[location]=index;
            if (Blueprint.Of(type).Ring)
            {
                ++OutpostRevision;
                ReviewPending=true;
            }
            if (!Blueprint.Of(type).Base) return true;
            if (!occupied) ReviewPending |= KnownBases.Remove(index);
            else if (!KnownBases.TryGetValue(index,out var old) || old.at!=location)
            {
                KnownBases[index]=(location,main);
                ReviewPending=true;
            }
            return true;
        }
        public int Fatalities { get; private set; }
        // The newest lines only: the screen and the voices walk them every frame, and the alert clocks are kept by serial
        // within this many.
        const int LogLimit=24;
        public readonly List<Dispatch> Log = new(LogLimit);
        // Every line of the battle, oldest first: the log panel, its losses and the report after. A line stands at its serial
        // less one.
        [LanLocal("Radio captions, which a replayed battle writes again")] internal readonly List<Dispatch> History=new();
        public readonly Dictionary<int,Sighting> Contacts=new();
        // Keep only the timestamp once a marker fades. A slower packet must not restore it.
        internal readonly Dictionary<int,int> RetiredFixes=new();
        internal bool Withdrawn(in Sighting seen) => Surrendered(seen.Key) || RetiredFixes.TryGetValue(seen.Key,out int at) && at>=seen.At;
        // What somebody saw destroyed. A marker that faded or was found empty says nothing of the kind: it is still about.
        readonly HashSet<int> destroyed=new();
        internal bool Lost(int key) => Surrendered(key) || destroyed.Contains(key);
        // Person keys are never reused, so surrender cancels every packet still in flight.
        readonly HashSet<int> surrendered=new();
        internal readonly List<(int key,Vector2 point,int until)> WhiteFlags=new();
        internal bool Surrendered(int key) => surrendered.Contains(key);

        // A live warning can precede the map fix and goes quiet independently of it.
        internal bool IsContact(in Sighting seen,int now) => Sighting.Recent(seen.At,-1,now) && !Withdrawn(seen);

        internal bool IsContact(in Sighting? report,int now,out Sighting seen)
        {
            seen=report.GetValueOrDefault();
            return report.HasValue && IsContact(seen,now);
        }

        // One live witness per group keeps its flag up until that sighting
        // ages out. A surrender forces a fresh check regardless of age.
        int oldestWitness=int.MaxValue;
        bool TrackContact(ReadOnlySpan<PersonReport> people,int now)
        {
            foreach (ref readonly var p in people)
                if (p.CanReport && (Track(p.Direct) || Track(p.Shared))) return true;
            return false;

            bool Track(Sighting? sight)
            {
                if (!IsContact(sight,now,out var seen)) return false;
                oldestWitness=Mathf.Min(oldestWitness,seen.At);
                return true;
            }
        }

        // The last roll call stays on file even when its contact goes quiet.
        void RefreshContacts(int now)
        {
            oldestWitness=int.MaxValue;
            foreach (var g in Units)
                if (g.Contact && !TrackContact(g.Reports,now))
                {
                    g.Contact=false;
                    ReviewPending=true;
                }
        }

        internal void Discount(List<int> keys,int now)
        {
            foreach (int key in keys)
            {
                surrendered.Add(key);
                Contacts.Remove(key);
                announced.Remove(key);
                RetiredFixes.Remove(key);
            }
            RefreshContacts(now);
            ReviewPending=true;
        }

        // Enemy tanks our own people have seen knocked out.
        internal int TanksDown { get; private set; }

        internal void ConfirmLoss(int key,int at,int now,bool tank=false)
        {
            if (destroyed.Add(key) && tank) ++TanksDown;
            // Also retire fixes still travelling in slower roll calls.
            Retire(Contacts,key,at);
            RefreshContacts(now);
            ReviewPending=true;
        }

        internal void ConfirmSurrender(List<int> keys,Vector2 point,int now,int observedAt,bool crew=false)
        {
            if (Surrendered(keys[0])) return;
            Discount(keys,now);
            WhiteFlags.Add((keys[0],point,now+8*Production.TicksPerSecond));
            LogAt(now,DeskUpdate.EnemySurrender,(crew ? LastOut.Prisoner : "Enemy surrendered / ")+size.Grid(point),true,point,observedAt);
        }
        // Overlapping cameras share a frame. A newer frame can travel while the last is in flight.
        internal readonly Dictionary<int,int> PendingDroneReports=new();
        // Marked spots a scout drone has looked into and found nobody: when, and whether the word is in.
        internal readonly Dictionary<Vector2,(int seen,bool heard)> EmptyLooks=new();
        internal bool SeenEmpty(Vector2 at,int since)
        {
            foreach (var pair in EmptyLooks)
                if (pair.Value.heard && pair.Value.seen>since && (pair.Key-at).sqrMagnitude<Look.CloseSquared) return true;
            return false;
        }
        [LanLocal("Scratch for one report")] readonly List<Vector2> oldLooks=new();
        internal void LookedEmpty(Vector2 at,int seen,Battlefield map)
        {
            // A look this much older has done its work: every mark it could clear has been gone over since.
            oldLooks.Clear();
            foreach (var pair in EmptyLooks) if (seen-pair.Value.seen>=Expiry) oldLooks.Add(pair.Key);
            foreach (var old in oldLooks) EmptyLooks.Remove(old);
            EmptyLooks[at]=(seen,true);
            // Nor does a marker there that nobody has confirmed since stand any longer.
            expired.Clear();
            foreach (var report in Contacts.Values)
                if (report.At<seen && !Sighting.Recent(report.At,-1,seen) && report.Post<0 && report.Action!=Sighting.Activity.DugIn &&
                    !report.ByEar && (report.Position-at).sqrMagnitude<Look.CloseSquared && HeavyWeapons.OpenToAir(map,report.Position))
                    expired.Add(report.Key);
            foreach (int key in expired) ReviewPending|=Retire(Contacts,key,Contacts[key].At);
        }
        readonly List<int> expired=new();
        // Compare a moving contact with the last place called out, not each tiny step.
        [LanLocal("Contact calls")] readonly Dictionary<int,(Vector2 at,bool flew)> announced=new();
        int dispatchSerial;

        internal void LogAt(int tick,DeskUpdate kind,string text,bool urgent=false,Vector2? position=null,int? observedAt=null,
            (string Depot,int Supplies,int People)? load=null,int unit=-1,int? damage=null,LossReport? cause=null,string subject=null)
        {
            if (Log.Count==LogLimit) Log.RemoveAt(LogLimit-1);
            var line=new Dispatch(tick,kind,text,urgent,++dispatchSerial,position,observedAt ?? tick,load,unit,damage,cause,subject);
            Log.Insert(0,line);
            History.Add(line);
            if (position.HasValue && kind is (DeskUpdate.SiteOverrun or DeskUpdate.SiteLost or DeskUpdate.HeadquartersLost or
                DeskUpdate.DroneLost or DeskUpdate.EnemyDroneDown or DeskUpdate.EnemySurrender))
                Reported?.Invoke(kind,position.Value);
        }

        // A busy log can roll over before the mark fades. Keep only the last call per town.
        internal const int InterceptLife=20*Production.TicksPerSecond;
        [LanLocal("Temporary town marks")] internal readonly List<(int at,int town,int side,string text)> Intercepts=new();

        internal void Overheard(int now,string text,Town town,int side)
        {
            foreach (var line in Log)
                if (InHistory(line.At,now) && line.Text==text) return;
            LogAt(now,DeskUpdate.Info,text);
            if (town==null) return;
            for (int i=0;i<Intercepts.Count;i++)
                if (Intercepts[i].town==town.Index) { Intercepts.RemoveAt(i); break; }
            Intercepts.Add((now,town.Index,side,text));
            Reported?.Invoke(DeskUpdate.Intercepted,town.Center);
        }

        void LogReport(int now,in RollCall report,DeskUpdate kind,string text,bool urgent,int? damage=null)
        {
            // A crew sent out of its vehicle long after the last hit did not leave because of it.
            int since=kind==DeskUpdate.Abandoned ? report.At-FightQuiet : 0;
            var cause=damage>0 && kind!=DeskUpdate.Hull ? CauseOf(report.Id,report.At,since) : null;
            LogAt(now,kind,cause is { } known ? text+" / "+known.Text : text,urgent,report.AtPoint,report.At,unit:report.Id,damage:damage,cause:cause);
        }

        // What the side saw of the hits on its own units. The desk hears it with the report that tells of the loss.
        [LanLocal("Wording of loss reports")] readonly List<(int unit,LossReport cause)> causes=new();
        internal void Explain(int unit,in LossReport cause) => causes.Add((unit,cause));

        LossReport? CauseOf(int unit,int reported,int since)
        {
            LossReport? last=null;
            for (int i=causes.Count-1;i>=0;i--)
            {
                if (causes[i].unit!=unit || causes[i].cause.Tick>reported) continue;
                last??=causes[i].cause;
                causes.RemoveAt(i);
            }
            return last?.Tick>=since ? last : null;
        }

        // How bad a piece of news is: for the tone, for what the desk calls first and for the order of the alerts.
        internal static int Severity(DeskUpdate kind) => kind switch
        {
            DeskUpdate.UnderFire or DeskUpdate.Incoming => 1,
            DeskUpdate.Pinned or DeskUpdate.Hull => 2,
            DeskUpdate.SiteOverrun => 3,
            DeskUpdate.ManDown or DeskUpdate.Killed or DeskUpdate.Missile or DeskUpdate.Duel => 4,
            DeskUpdate.Destroyed or DeskUpdate.Abandoned or DeskUpdate.Disabled or DeskUpdate.SquadLost => 5,
            DeskUpdate.SiteLost => 6,
            DeskUpdate.TownLost => 7,
            DeskUpdate.HeadquartersLost => 8,
            _ => 0
        };

        // Units this many metres apart are in one fight, and a fight is over when nobody has reported fire for this long.
        internal const float FightReach=150;
        internal const int FightQuiet=30*Production.TicksPerSecond;
        [LanLocal("Radio tones")] readonly List<(Vector2 at,int heard,int rank,int hurt,int told)> engagements=new();

        internal int FightAt(Vector2 at)
        {
            for (int i=0;i<engagements.Count;i++)
                if ((engagements[i].at-at).sqrMagnitude<FightReach*FightReach) return i;
            return -1;
        }

        // One alarm for one fight. It sounds again when the fight gets worse: worse news than before, twice the casualties
        // of the last alarm, or another vehicle or squad gone. After a lull it is a new fight.
        void Alarm(DeskUpdate kind,Vector2 at,int now,int unit,int hurt=0)
        {
            int rank=Severity(kind), i=Engaged(at,now);
            if (i<0) engagements.Add((at,now,rank,hurt,hurt));
            else
            {
                var fight=engagements[i];
                fight.hurt+=hurt;
                bool worse=rank>fight.rank || rank==Severity(DeskUpdate.Destroyed) || hurt>0 && fight.hurt>=2*fight.told;
                engagements[i]=worse ? (at,now,Mathf.Max(rank,fight.rank),fight.hurt,fight.hurt) : fight;
                if (!worse) return;
            }
            Reported?.Invoke(kind,at,unit);
        }

        int Engaged(Vector2 at,int now)
        {
            for (int i=engagements.Count-1;i>=0;i--)
                if (now-engagements[i].heard>=FightQuiet) engagements.RemoveAt(i);
            int found=FightAt(at);
            if (found>=0)
            {
                var fight=engagements[found];
                fight.heard=now;
                engagements[found]=fight;
            }
            return found;
        }

        // What our own people saw happen to the enemy, or where our own shells fell.
        internal void Witness(int now,DeskUpdate kind,string text,Vector2 at,int unit=-1,LossReport? cause=null,string subject=null)
        {
            LogAt(now,kind,text,kind==DeskUpdate.EnemyWork,at,unit:unit,cause:cause,subject:subject);
            Reported?.Invoke(kind,at,unit);
        }

        // A line from a unit, unless it spoke less than `gap` ticks ago.
        bool Caption(Group g,int now,in RollCall report,DeskUpdate kind,string text,bool urgent,int gap)
        {
            if (now - g.CaptionAt < gap) return false;
            g.CaptionAt = now;
            LogReport(now,report,kind,$"{g.Call} / {text}",urgent);
            return true;
        }

        // Rounds heard coming in close: one warning per bombardment, whatever
        // else the unit has just said. It uses up none of the unit's other lines.
        internal void Incoming(Section s,int now,int impact=0)
        {
            var g=Units[s.Id];
            bool warned=now-g.IncomingAt<200;
            g.IncomingAt=now;
            if (warned) return;
            bool known=g.ReportedAt>=0;
            LogAt(now,DeskUpdate.Incoming,$"{g.Call} / Incoming",true,known ? g.Position : null,known ? g.ReportedAt : now,unit:g.Id);
            Net?.Incoming(g,now,impact);
        }

        // Every missile at an aircraft is called: the pilot has seconds, and each one costs him flares.
        internal void MissileAt(Section s,int now,int impact)
        {
            var g=Units[s.Id];
            bool known=g.ReportedAt>=0;
            LogAt(now,DeskUpdate.Missile,g.Call+" / Incoming missile",true,known ? g.Position : null,known ? g.ReportedAt : now,unit:g.Id);
            if (known) Reported?.Invoke(DeskUpdate.Missile,g.Position,g.Id);
            Net?.Incoming(g,now,impact);
        }

        // When enemy fire on each of our hulls, and a missile among it, was last seen by the crew.
        [LanLocal("Radio tones")] readonly Dictionary<int,(int fire,int missile)> duels=new();

        // The crew sees who has just fired at its hull and says so before the round is there. Once a fight, and once more
        // when the first missile comes. `toward` leads from the hull to the enemy.
        internal void Duel(Section s,int now,in Sighting seen,Vector2 toward,bool missile,int impact)
        {
            var g=Units[s.Id];
            if (!duels.TryGetValue(s.Id,out var last)) last=(-FightQuiet,-FightQuiet);
            duels[s.Id]=(now,missile ? now : last.missile);
            if (now-(missile ? last.missile : last.fire)<FightQuiet) return;
            // A launcher on foot was called when the crew saw it being aimed.
            bool armour=seen.Armored && !seen.Airborne;
            if (!armour && now-g.IncomingAt<200) return;
            var kind=missile ? DeskUpdate.Missile : DeskUpdate.Duel;
            bool known=g.ReportedAt>=0;
            LogAt(now,kind,g.Call+(missile ? " / Incoming missile" : " / Armor duel"),true,known ? g.Position : null,known ? g.ReportedAt : now,unit:g.Id);
            if (known) Reported?.Invoke(kind,g.Position,g.Id);
            if (armour) Net?.Duel(g,now,seen,toward);
            else Net?.Incoming(g,now,impact);
        }

        // The log and voice only know the delayed roll call. A pinned squad can interrupt a fire report.
        readonly Dictionary<int,(bool pinned,int lastFire)> fireCalls=new();
        void Chatter(Group g, in RollCall report, int now,bool announce)
        {
            if (report.Safe || report.Present==0)
            {
                g.PinnedDown=g.UnderFire=false;
                fireCalls.Remove(g.Id);
                return;
            }
            RollCall.Pressure pressure=default;
            foreach (ref readonly var p in report.People.AsSpan())
                if (p.CanReport && p.At>=0 && InHistory(p.At,now)) pressure.Add(p);
            bool fire=pressure.FireReported;
            if (fire) g.LastFireReport=now;
            // Acknowledgements and radio cooldowns silence the caption only.
            bool pinnedDown=pressure.PinnedDown;
            bool underFire=pressure.Fighting || g.UnderFire && g.RecentFire(now);
            if (pinnedDown && !g.PinnedDown) Alarm(DeskUpdate.Pinned,report.AtPoint,now,g.Id);
            else if (underFire && !g.UnderFire) Alarm(DeskUpdate.UnderFire,report.AtPoint,now,g.Id);
            else if (fire) Engaged(report.AtPoint,now);
            ReviewPending|=g.PinnedDown!=pinnedDown || g.UnderFire!=underFire;
            g.PinnedDown=pinnedDown;
            g.UnderFire=underFire;
            // Radio delays vary. Require eight seconds of observed quiet before repeating a call. While they still fire
            // themselves it is the same fight.
            bool called=fireCalls.TryGetValue(g.Id,out var prior);
            if (called && (fire || pressure.Firing)) fireCalls[g.Id]=(prior.pinned,report.At);
            else if (called && !underFire && report.At-prior.lastFire>=Group.FireQuietTicks) fireCalls.Remove(g.Id);
            if (!announce) return;
            if (underFire && (!called || pinnedDown && !prior.pinned) &&
                Caption(g,now,report,pinnedDown ? DeskUpdate.Pinned : DeskUpdate.UnderFire,pinnedDown ? "Pinned down" : "Taking fire",true,Group.FireQuietTicks))
            {
                fireCalls[g.Id]=(pinnedDown,report.At);
                return;
            }
            if (report.Entry.Active)
            {
                if (!g.Entry.Active) Caption(g,now,report,DeskUpdate.DoorClash,"Entrance contested",true,60);
                return;
            }
            // Helping a casualty or moving to cover can put the squad back in motion on the same order.
            if (report.Number==g.Issued && report.Number>g.ArrivalReported &&
                !g.UnderFire && g.EnRoute && !report.Moving && !report.Working && !report.Unable &&
                g.Boarding==null && report.Posted &&
                (report.AtPoint - report.Destination).sqrMagnitude < 64 &&
                Caption(g,now,report,DeskUpdate.Arrived,"In position",false,60))
            {
                g.ArrivalReported=report.Number;
                Net?.Arrived(g, now);
            }
        }

        internal void Register(Section s,int rosterNumber=0) =>
            Units.Add(new Group(s.Id,s.Call,s.Stats,s.Party,rosterNumber,s.Side) { Equipment=s.Equipment,CrewName=s.CrewName });

        // Only the desk owns the retirement clock. A review can forget a fix without withdrawing it from the map.
        int nextMarkerReview;
        bool KeepMarker(Dictionary<int,Sighting> book,in Sighting report,int now)
        {
            if (!report.Located(now)) return false;
            if (book==Contacts) nextMarkerReview=Mathf.Min(nextMarkerReview,Laws.MarkerReview(report));
            return true;
        }

        // An accepted report can be too old for a fix but still worth a call.
        bool Merge(Dictionary<int,Sighting> book,in Sighting report,int now)
        {
            if (report.At<0 || report.At>now || Withdrawn(report) ||
                book.TryGetValue(report.Key,out var old) && !report.Supersedes(old,now)) return false;
            // A late departure still disproves an older parked fix.
            if (!KeepMarker(book,report,now))
            {
                if (Retire(book,report.Key,report.At) && book==Contacts) ReviewPending=true;
                return true;
            }
            book[report.Key]=report;
            return true;
        }

        bool Plot(in Sighting report,int now)
        {
            bool known=Contacts.TryGetValue(report.Key,out var prior);
            if (!Merge(Contacts,report,now)) return false;
            if (!Contacts.ContainsKey(report.Key)) return true;
            RetiredFixes.Remove(report.Key);
            ReviewPending|=!known || report.Armored && IsContact(report,now) &&
                (!IsContact(prior,now) || prior.Position!=report.Position);
            return true;
        }

        internal void Receive(Sighting report,int now,int unit=-1)
        {
            bool continuous=Continuous(report);
            if (Plot(report,now)) Announce(report,now,unit,continuous);
        }

        bool Continuous(in Sighting report) => Contacts.TryGetValue(report.Key,out var old) ? report.At-old.At<FightQuiet :
            RetiredFixes.TryGetValue(report.Key,out int last) && report.At-last<FightQuiet;

        // One witness per engine. Different windows and the error in a bearing can put
        // a steady sound in neighbouring compass sectors. Wait for a clear turn.
        [LanLocal("Contact calls")] readonly Dictionary<int,(int at,int unit,int direction,bool air)> engines=new();
        internal void HearEngine(in Sighting report,Vector2 listener,int unit,bool air)
        {
            if (Continuous(report) || report.Position==listener) return;
            int direction=Group.Octant(report.Position-listener);
            bool known=engines.TryGetValue(report.Key,out var last) && report.At-last.at<FightQuiet && last.air==air;
            if (known)
            {
                if (last.unit!=unit || last.at==report.At) return;
                int turn=Mathf.Abs(direction-last.direction);
                if (turn<=1 || turn==Group.Octants-1)
                {
                    last.at=report.At;
                    engines[report.Key]=last;
                    return;
                }
            }
            engines[report.Key]=(report.At,unit,direction,air);
            if (!known) Reported?.Invoke(air ? DeskUpdate.EnemyAircraft : DeskUpdate.EngineHeard,listener,unit);
            string sound=air ? "Rotors" : "Engine";
            LogAt(report.At,air ? DeskUpdate.Hazard : DeskUpdate.EngineHeard,$"{report.Source} / {sound} to the {Group.Compass[direction]}",true,unit:unit);
        }

        // The hostile hulls whose dust is in sight this second.
        [LanLocal("Shown only")] internal readonly List<Section> Plumes=new();
        [LanLocal("Contact calls")] readonly Dictionary<int,int> trails=new();
        [LanLocal("Contact calls")] readonly int[] dustCalled=new int[Group.Octants];

        // A column is one call: a new trail is called only where none has been for a while.
        internal void SeeDust(Section hull,Person witness,Vector2 at,int now)
        {
            Plumes.Add(hull);
            bool old=trails.TryGetValue(hull.Leader.Key,out int last) && now-last<FightQuiet;
            trails[hull.Leader.Key]=now;
            if (old || at==witness.Position) return;
            int direction=Group.Octant(at-witness.Position);
            bool called=dustCalled[direction]>now-FightQuiet && dustCalled[direction]>0;
            dustCalled[direction]=now;
            if (!called) LogAt(now,DeskUpdate.Info,$"{witness.ReportName} / Dust to the {Group.Compass[direction]}",true,unit:witness.Team.Id);
        }

        // One line in the log for a contact that is new here.
        void Announce(in Sighting report,int now,int unit,bool continuous)
        {
            if (!InHistory(report.At,now)) return;
            bool located=Contacts.ContainsKey(report.Key);
            ReviewPending|=located;
            float reach=Skirmish.ContestRadius;
            // One seen on the ground is called again when it takes off, once.
            // Nobody takes the sound of a rotor for a car.
            bool flies=report.Airborne || report.ByEar && report.Stats.Helicopter;
            bool told=announced.TryGetValue(report.Key,out var last) && continuous;
            if (told && (last.flew || !flies) && (report.Position-last.at).sqrMagnitude<reach*reach) return;
            announced[report.Key]=(report.Position,flies || told && last.flew);

            // Several men stepping into sight together make one call. Armour has its own, and so has a team with air defence
            // missiles, also after somebody else was called there.
            bool foot=report.Stats.Human;
            var (kind,what)=flies ? (DeskUpdate.EnemyAircraft," / Enemy helicopter") : !foot ? (DeskUpdate.EnemyVehicle," / Enemy vehicle") : report.Stats.AirLauncher ?
                (DeskUpdate.EnemyAirDefence," / Enemy air defence") : (DeskUpdate.EnemyInfantry," / Enemy infantry");
            if (foot)
                foreach (var item in Log)
                {
                    if (!Sighting.Recent(item.At,-1,now)) break;
                    if (item.Kind==kind && item.Position is { } at && (report.Position-at).sqrMagnitude<reach*reach) return;
                }
            if (flies && (!told || !last.flew) && (!engines.TryGetValue(report.Key,out var heard) || !heard.air || report.At-heard.at>=FightQuiet))
                Reported?.Invoke(kind,report.Position,unit);
            LogAt(now,kind,report.Source+(report.Stats==Profile.Crewman ? LastOut.Enemy : what),true,
                located ? report.Position : null,report.At,unit:unit);
        }

        internal void Expire(int now)
        {
            if (Net!=null && now%Production.TicksPerSecond==0)
                foreach (var g in Units) Net.CheckIn(g,now);
            if (oldestWitness!=int.MaxValue && !Sighting.Recent(oldestWitness,-1,now)) RefreshContacts(now);
            for (int i=WhiteFlags.Count-1;i>=0;i--)
                if (WhiteFlags[i].until<=now) WhiteFlags.RemoveAt(i);
            while (Intercepts.Count>0 && now-Intercepts[0].at>=InterceptLife) Intercepts.RemoveAt(0);
            if (Contacts.Count==0 || now<nextMarkerReview) return;
            nextMarkerReview=int.MaxValue;
            ExpireMarkers(Contacts,now);
        }

        void ExpireMarkers(Dictionary<int,Sighting> book,int now)
        {
            expired.Clear();
            foreach (var seen in book.Values)
                if (!KeepMarker(book,seen,now) || book!=Contacts && Withdrawn(seen)) expired.Add(seen.Key);
            foreach (int key in expired) Retire(book,key,book[key].At);
        }

        // The map shows the desk or one member's history. His own sight wins a tie with word from a neighbour.
        internal void CopyContacts(Dictionary<int,Sighting> picture,int now,Group group,int slot)
        {
            if (slot<0)
            {
                foreach (var pair in Contacts) picture.Add(pair.Key,pair.Value);
                return;
            }
            ref readonly var member=ref group.Reports[slot];
            Remember(member.Shared);
            Remember(member.Direct);

            void Remember(Sighting? message)
            {
                if (message is not Sighting seen || !InHistory(seen.At,now) || Withdrawn(seen)) return;
                if (!picture.TryGetValue(seen.Key,out var old) || old.At<=seen.At) picture[seen.Key]=seen;
            }
        }

        // Preserve the commander's insertion order between reviews. It breaks ties in the plan.
        internal void ReadContacts(Dictionary<int,Sighting> book,int now)
        {
            ExpireMarkers(book,now);
            foreach (var seen in Contacts.Values) Merge(book,seen,now);
        }

        bool Retire(Dictionary<int,Sighting> book,int key,int at)
        {
            if (book==Contacts) RetiredFixes[key]=at;
            return book.Remove(key);
        }

        internal void State(ref Skirmish.LanHash h,Skirmish.LanHash seed)
        {
            h.Add(Fatalities); h.Add(ReviewPending); h.Add(Units.Count); h.Add(WentHome);
            // Fold entries independently so dictionary iteration order is immaterial.
            uint contacts=0, bases=0, sites=0;
            foreach (var pair in Contacts)
            {
                var entry=seed;
                entry.Contact(pair.Value);
                contacts=unchecked(contacts+entry.Value);
            }
            uint Dates(Dictionary<int,int> reports)
            {
                uint sum=0;
                foreach (var pair in reports)
                {
                    var entry=seed;
                    entry.Add(pair.Key); entry.Add(pair.Value);
                    sum=unchecked(sum+entry.Value);
                }
                return sum;
            }
            foreach (var pair in KnownBases)
            {
                var entry=seed;
                entry.Add(pair.Key); entry.Add(pair.Value.at); entry.Add(pair.Value.main);
                bases=unchecked(bases+entry.Value);
            }
            // Economy hashes the fixed site centres. The last report can still differ.
            foreach (var pair in SiteUpdates)
            {
                var entry=seed;
                entry.Add(pair.Key); entry.Add(pair.Value.observed); entry.Add(pair.Value.taken);
                sites=unchecked(sites+entry.Value);
            }
            h.Add(Contacts.Count); h.Add(contacts); h.Add(KnownBases.Count); h.Add(bases);
            h.Add(RetiredFixes.Count); h.Add(Dates(RetiredFixes));
            uint lost=0;
            foreach (int key in destroyed) { var entry=seed; entry.Add(key); lost=unchecked(lost+entry.Value); }
            h.Add(destroyed.Count); h.Add(lost); h.Add(TanksDown);
            h.Add(PendingDroneReports.Count); h.Add(Dates(PendingDroneReports));
            uint looks=0;
            foreach (var pair in EmptyLooks)
            {
                var entry=seed;
                entry.Point(pair.Key); entry.Add(pair.Value.seen); entry.Add(pair.Value.heard);
                looks=unchecked(looks+entry.Value);
            }
            h.Add(EmptyLooks.Count); h.Add(looks);
            h.Add(OutpostRevision); h.Add(SiteUpdates.Count); h.Add(sites);
        }

        void UpdateMap(in PersonReport member,int now)
        {
            if (!member.CanReport) return;
            if (member.Empty is var (key,at) && Contacts.TryGetValue(key,out var marker) && marker.At==at)
                ReviewPending|=Retire(Contacts,key,at);
            if (member.Direct is Sighting direct) Share(direct);
            if (member.Shared is Sighting shared) Share(shared);

            // The roll call already paid for this transmission. No extra voice line, only air defence teams and aircraft go into the log.
            void Share(in Sighting seen)
            {
                Mark(this,seen);
                if (Ally!=null) Mark(Ally,seen);
            }
            void Mark(CommandPost desk,in Sighting seen)
            {
                bool continuous=desk.Continuous(seen);
                if (desk.Plot(seen,now) && (seen.Stats.AirLauncher || seen.Airborne)) desk.Announce(seen,now,-1,continuous);
            }
        }

        internal void Receive(in RollCall report, int now, bool fromRadio=false)
        {
            Group g = Units[report.Id];
            // A final arrival, a loss or a seat can follow a routine packet from the same tick.
            if (g.Safe || report.At < g.ReportedAt || report.Number < g.Acknowledged ||
                report.At==g.ReportedAt && report.Number==g.Acknowledged && !report.Safe && (report.Riding<0 || g.Riding!=null) &&
                (report.Dead!=report.People.Length || g.LostAt>=0))
            {
                if (fromRadio) g.SpareReports.Push(report.People);
                return;
            }
            bool first = g.ReportedAt < 0;
            bool contact = !report.Safe && TrackContact(report.People,now);
            foreach (ref readonly var p in report.People.AsSpan())
                UpdateMap(p,now);
            // Strength and movement follow from member conditions and duties below.
            ReviewPending = ReviewPending || first || report.Safe || report.At-g.ReportedAt>=240 ||
                report.Number!=g.Acknowledged || report.LeaderSlot!=g.LeaderSlot || report.AtPoint!=g.Position || contact!=g.Contact ||
                report.Working!=g.Busy || report.Paused!=g.WorkPaused || report.Reply!=g.Reply ||
                report.ChargeSpent!=g.ChargeSpent || report.OnMission!=g.OnMission || report.OnMission &&
                    (report.MissionTarget!=g.MissionTarget || report.MissionAim!=g.MissionAim) ||
                report.Garrison!=g.Garrison || report.Held!=g.Held || report.Entry.Active!=g.Entry.Active ||
                report.Number>=g.Issued && report.Destination!=g.Destination;
            // A crew can discover a blocked approach after acknowledging the order.
            // Whatever stops it later is told too, each reason once per order and never for a superseded trip.
            // A short halt in traffic or under fire shows on the unit itself.
            if (report.Number>g.Acknowledged) g.ToldWhy.Clear();
            bool failed=report.Number>0 && report.Number==g.Issued && report.Unable &&
                report.Accepted.Pause==OrderPause.None && report.Response is not (null or RollCall.NoWayThrough) && !g.ToldWhy.Contains(report.Response);
            if (failed) g.ToldWhy.Add(report.Response);
            bool answer=report.Number==g.Issued && report.Number>g.Acknowledged || failed;
            if (answer)
            {
                var kind=report.Unable ? DeskUpdate.Refused :
                    report.Reply==OrderReply.Acknowledged || report.Response==null ? DeskUpdate.Received : DeskUpdate.Info;
                Caption(g,now,report,kind,report.Response ?? "Copy",false,0);
                Reported?.Invoke(report.Unable ? DeskUpdate.Refused : DeskUpdate.Received,report.AtPoint,g.Id);
                Net?.Answer(g, now, report);
            }
            Chatter(g,report,now,!first && !answer);
            if (!first) Net?.Observe(this,g,report,now,contact);
            // Once when a unit starts taking casualties; after that its card
            // and counter keep the count while medics and mates see to them.
            if (report.Wounded > 0 && g.Wounded == 0 && !first)
                Caption(g,now,report,DeskUpdate.ManDown,report.Wounded==1 ? "1 needs assistance" : $"{report.Wounded} need assistance",true,0);
            // Keep a survivor’s record even without a numbered formation.
            if (g.Number!=null && g.Stats.Human || g.Stats==Profile.Crewman)
            {
                g.Service ??= new ServiceRecord[report.People.Length];
                for (int i=0;i<report.People.Length;i++)
                    g.Service[i].Receive(report.People[i],report.At,report.Safe && !report.Surrendered);
            }
            if (g.HasReports)
            {
                // Losses are told once a report, for the unit; who is down and
                // who is being carried is on its card, not a line per soldier.
                string killed = null, pulled = null;
                int deaths = 0, down = 0, back = 0;
                for (int i=0; i<report.People.Length; ++i)
                {
                    ref readonly var member=ref report.People[i];
                    ref readonly var prior=ref g.Reports[i];
                    if (member.Condition is Condition.Unable or Condition.Dead && prior.Condition is not (Condition.Unable or Condition.Dead)) ++down;
                    if (g.Stats.Human && member.Key==prior.Key && prior.Condition==Condition.Unable &&
                        member.Condition is Condition.Injured or Condition.Fit) { pulled=member.Name; ++back; }
                    // Stacked windows share a map point but cover different approaches.
                    if (!ReviewPending)
                        ReviewPending = member.Post!=prior.Post || member.Building!=prior.Building ||
                            (member.Key,member.Condition,member.Duty,member.Recovered,member.Ammo,member.BlastAmmo,member.Reserve)
                            != (prior.Key,prior.Condition,prior.Duty,prior.Recovered,prior.Ammo,prior.BlastAmmo,prior.Reserve);
                    // A cab hit can stop a truck without damaging the hull.
                    bool stopped=member.Crew.Disabled && !prior.Crew.Disabled;
                    bool hit=member.Injuries>prior.Injuries;
                    bool crew=member.Crew.Wounds!=prior.Crew.Wounds;
                    if (!g.Stats.Human && member.CanReport && (hit || stopped || crew))
                    {
                        ReviewPending|=hit || crew;
                        int strength=g.Durability;
                        string change=stopped || crew ? " / "+member.Crew.Report(g.Stats,g.CrewName) : null;
                        var kind=stopped ? DeskUpdate.Disabled : DeskUpdate.Hull;
                        LogReport(now,report,kind,$"{g.Call} / hull {strength-member.Injuries}/{strength}{change}",
                            hit || stopped,damage:hit?1:0);
                        if (hit || stopped) Alarm(kind,report.AtPoint,now,g.Id);
                    }
                    if (member.Condition==Condition.Dead && !(member.Recovered && prior.Recovered && prior.Condition==Condition.Dead) && (g.Stats.Human
                        ? g.RecordDeath(member) : prior.Condition!=Condition.Dead))
                    {
                        if (g.Stats.Human) ++Fatalities;
                        killed = member.Name;
                        ++deaths;
                    }
                }
                bool wiped=deaths>0 && report.Dead==report.People.Length;
                if (wiped && !report.Safe) Alarm(g.Stats.Human ? DeskUpdate.SquadLost : DeskUpdate.Destroyed,report.AtPoint,now,g.Id,down);
                else if (g.Stats.Human && !report.Safe && down>0) Alarm(DeskUpdate.ManDown,report.AtPoint,now,g.Id,down);
                if (back > 0 && !report.Safe)
                    LogReport(now,report,DeskUpdate.Info,back==1 ? $"{g.Call} / {pulled} will live" : $"{g.Call} / {back} will live",false);
                if (deaths > 0)
                {
                    string loss=!g.Stats.Human ? g.Call+" destroyed" :
                        deaths==1 ? $"{g.Call} / {killed} killed" : $"{g.Call} / {deaths} killed";
                    LogReport(now,report,!g.Stats.Human ? DeskUpdate.Destroyed : wiped ? DeskUpdate.SquadLost : DeskUpdate.Killed,loss,true,damage:deaths);
                    g.CaptionAt = now;
                }
            }
            if (report.Surrendered) LogReport(now,report,DeskUpdate.Surrender,g.Call+" / Surrendered",true);
            else if (report.Safe)
            {
                LogReport(now,report,DeskUpdate.Info,$"{g.Call} / Everybody is home",false);
                if (g.Stats==Profile.Crewman) Reported?.Invoke(DeskUpdate.CrewHome,report.AtPoint,g.Id);
                Net?.Home(g, now);
            }
            if (first && g.Party >= 0)
            {
                LogReport(now,report,DeskUpdate.Restored,$"{g.Call} / Contact restored",true);
                Net?.Restored(g, now);
            }
            var riding=report.Riding<0 ? null : Units[report.Riding];
            if (g.Riding!=riding)
            {
                LogReport(now,report,DeskUpdate.Info,riding!=null ? $"{g.Call} aboard {riding.Call}" : $"{g.Call} dismounted",false);
                g.Riding=riding;
            }
            if (riding!=null || report.Safe || report.Number==g.Issued && report.Reply is (OrderReply.Refused or OrderReply.Unreachable))
                g.Boarding=null;
            g.SetReports(report.People,fromRadio);
            (g.LeaderSlot,g.Position,g.Present)=(report.LeaderSlot,report.AtPoint,report.Present);
            (g.Trench,g.ReportedPosts)=(report.Trench,report.Accepted.TrenchPosts);
            // A roll call after replacement also rules out an order that never reached the squad.
            while (g.SupersededPosts!=null && g.SupersededPosts.TryPeek(out var priorOrder) &&
                (report.Number>=priorOrder.order || report.At>priorOrder.replacedAt))
                g.SupersededPosts.Dequeue();
            (g.ReportedAt,g.ReceivedAt)=(report.At,now);
            (g.Wounded,g.Dead)=(report.Wounded,report.Dead);
            if (g.LostAt<0 && g.Dead==report.People.Length)
            {
                g.LostAt=now;
                if (!g.Stats.Human && report.People[0].Condition==Condition.Unable)
                {
                    LogReport(now,report,DeskUpdate.Abandoned,$"{g.Call} / Crew abandoned vehicle",true,damage:1);
                    Alarm(DeskUpdate.Abandoned,report.AtPoint,now,g.Id);
                }
            }
            (g.Contact,g.EnRoute)=(contact,report.Moving);
            (g.OnMission,g.ChargeSpent)=(report.OnMission,report.ChargeSpent);
            (g.MissionTarget,g.MissionAim)=(report.MissionTarget,report.MissionAim);
            (g.Acknowledged,g.Feedback,g.Reply)=(report.Number,report.Response,report.Reply);
            (g.Safe,g.Surrendered)=(report.Safe,report.Surrendered);
            (g.FieldStation,g.SuppliesNearby)=(report.FieldStation,report.SuppliesNearby);
            (g.Busy,g.WorkPaused)=(report.Working,report.Paused);
            (g.Garrison,g.Held,g.GarrisonName)=(report.Garrison,report.Held,report.GarrisonName);
            (g.Entry,g.FireFrom)=(report.Entry,report.FireFrom);
            if (!g.Pending) g.ApplyOrder(report.Accepted,report.Destination);
        }
    }

    internal readonly struct RollCall
    {
        public readonly int Id, Number, At, Wounded, Present, Garrison, Held, Dead, LeaderSlot, Riding;
        public readonly OrderDetails Accepted;
        internal readonly EntryReport Entry;
        internal readonly byte FireFrom;
        public readonly OrderReply Reply;
        internal const string NoWayThrough="Held up: no way through";
        public bool Unable => Reply is OrderReply.Refused or OrderReply.Unreachable or OrderReply.Short or OrderReply.HeldUp;
        public readonly bool Safe, Surrendered, Moving, Working, Paused, OnMission, ChargeSpent, FieldStation, SuppliesNearby;
        internal readonly Vector2 MissionTarget, MissionAim;
        public readonly Vector2 AtPoint, Destination;
        public readonly string Response, GarrisonName;
        public readonly PersonReport[] People;
        public readonly (int posted,int unassigned,int watch,bool alert,bool pending) Trench;

        // The desk filters old samples. The voice call describes the packet as sent.
        internal struct Pressure
        {
            internal int Present, Pinned;
            internal bool Firing;
            float worst;
            bool incoming;
            internal bool PinnedDown => Present>0 && Pinned*2>=Present;
            internal bool Fighting => incoming || worst>=Laws.Pressure;
            internal bool FireReported => incoming || worst>=Laws.Startle;

            internal void Add(in PersonReport p)
            {
                ++Present;
                if (p.Pinned) ++Pinned;
                incoming|=p.UnderFire;
                Firing|=p.Firing;
                worst=Mathf.Max(worst,p.Strain);
            }
        }

        // Everyone who is up stands where the order sends them: in the house, in the trench, or anywhere else at its end.
        internal bool Posted => Present>0 && (Accepted.TrenchPosts==null || Trench.posted==Present) &&
            (Accepted.Building is int house ? Garrison==house && Held>=Present : Accepted.Kind!=Intent.Garrison);

        internal static bool ReportsTogether(Section s) => s.Safe || s.Wiped || s.Riding!=null;

        public RollCall(Section s, int tick, bool fieldStation=false, PersonReport[] buffer=null, bool engineering=false)
        {
            (FieldStation,SuppliesNearby)=(fieldStation,s.SuppliesNearby);
            Riding=s.Riding?.Id ?? -1;
            (At,Id)=(tick,s.Id);
            var leader=s.Leader;
            (AtPoint,LeaderSlot)=(leader.Position,leader.Slot);
            (Number,Accepted)=(s.LastReceived,s.Accepted);
            // A temporary obstruction clears on recovery without overwriting the last reply.
            bool blocked=leader.HeldUp && (s.Reply is OrderReply.Update or OrderReply.Acknowledged);
            Reply=blocked ? OrderReply.HeldUp : s.Reply;
            (Safe,Surrendered)=(s.Safe,s.Surrendered);
            Destination = s.Destination;
            Working = s.Work != null || s.Bridging || engineering;
            // Corrections can change again while this roll call is in transit.
            var mission=s.Mission;
            OnMission=mission!=null;
            ChargeSpent=s.ChargeSpent;
            MissionTarget=mission?.Target ?? default;
            MissionAim=OnMission ? MissionTarget+mission.Offset : default;
            Paused=s.Bridging ? s.BridgeWork.ResumeAt>tick || s.BridgeWork.Stalled>0 && leader.UnderFire(tick) :
                s.Work!=null && (s.Work.Stalled || s.Work.ResumeAt>tick);
            Response = blocked ? NoWayThrough :
                OnMission && s.Reply==OrderReply.Acknowledged ? s.MissionPause ?? s.Response : s.Response;
            People = buffer ?? new PersonReport[s.People.Length];
            Debug.Assert(People.Length==s.People.Length && People!=s.LocalReports);
            GarrisonName = null;
            Wounded = Present = Held = Dead = 0;
            int posted=0,unassigned=0,watch=0;
            bool alert=false,pending=false;
            Moving = false;
            Garrison = -1;
            Entry=default;
            bool direct=ReportsTogether(s);
            for (int i = 0; i < People.Length; ++i)
            {
                var member = s.People[i];
                if (GarrisonName==null && member.Inside && member.Health!=Condition.Dead) GarrisonName=member.Building.Name;
                People[i] = member==leader || direct ? new PersonReport(member,tick) : s.LocalReports[i];
                ref readonly var p=ref People[i];
                if (p.Entry.Active && p.Entry.Building==s.Garrison?.Id && (!Entry.Active || p.Entry.At>Entry.At))
                    Entry=p.Entry;
                // A crewless vehicle vacates its roster slot, but the hull survives.
                if (p.Condition==Condition.Dead || !s.Stats.Human && p.Condition==Condition.Unable) ++Dead;
                else if (p.Condition != Condition.Unable) ++Present;
                if (Accepted.TrenchPosts!=null && p.Condition!=Condition.Dead)
                {
                    if (p.PostOrder!=s.LastOrder) pending=true;
                    else if (p.CanReport)
                    {
                        if (p.TrenchPost==default) ++unassigned;
                        else if (p.AtTrench) ++posted;
                    }
                    if (p.CanReport && p.InTrench)
                    {
                        if (p.Vigil==Vigil.Watching) ++watch;
                        alert|=p.Vigil==Vigil.Alert;
                    }
                }
                if (p.Condition==Condition.Injured || s.Stats.Human && p.Condition==Condition.Unable) ++Wounded;
                if (s.Party >= 0 && (p.Position-Destination).sqrMagnitude > (AtPoint-Destination).sqrMagnitude)
                    AtPoint = p.Position;
                if (p.EnRoute) Moving=true;
                if (p.Building >= 0 && (Garrison < 0 || Garrison == p.Building))
                {
                    Garrison = p.Building;
                    ++Held;
                }
            }
            Trench=(posted,unassigned,watch,alert,pending);
            FireFrom=Sides(People,out _);
        }

        // Where most of the fire comes from. A second side counts once it is at least a quarter turn away:
        // one enemy squad seen from different corners is still one direction.
        internal static byte Sides(PersonReport[] people,out int main)
        {
            System.Span<int> hits=stackalloc int[Group.Octants];
            hits.Clear();
            foreach (ref readonly var p in people.AsSpan()) if (p.FireFrom!=0 && p.CanReport) ++hits[p.FireFrom-1];
            int first=-1, second=-1;
            for (int i=0;i<hits.Length;i++) if (hits[i]>0 && (first<0 || hits[i]>hits[first])) first=i;
            main=first;
            if (first<0) return 0;
            for (int i=0;i<hits.Length;i++)
                if (((i-first+1)&(Group.Octants-1))>2 && hits[i]>0 && (second<0 || hits[i]>hits[second])) second=i;
            return (byte)((1<<first) | (second<0 ? 0 : 1<<second));
        }
    }

    // Each army has its own queue. Only immutable observations travel upstream.
    internal sealed partial class Radio
    {
        // Only move references when compacting the queue. A member update
        // or roll call stays in its own envelope until delivery.
        sealed class Message
        {
            public int Due, Slot, Reporter;
            public System.Action Callback;
            public uint CallbackHash;
            public (Person recipient,int serial) Local;
            // Who will drive where on it, so that somebody can look for the road beforehand.
            [LanLocal("Only looks for the road early; the order itself is in the callback hash")] public (Section who,Vector2 to)? Drive;
            public Section Team;
            public PersonReport Status;
            public RollCall Packet;
            // Local reports keep the observer until the relay.
            public Sighting.Snapshot Contact;
            public Person Observer;
            public bool Spotter, Supported;

            public void DeliverReport(Radio radio)
            {
                var desk=radio.desk;
                if (Contact!=null)
                {
                    if (Observer!=null) radio.Relay(Observer,Contact,Spotter,Supported);
                    else radio.DeliverContact(Contact.Value,Reporter);
                    Observer=null;
                    Team=null;
                    Contact=null;
                }
                else if (Team != null)
                {
                    if (Slot<0) desk.Units[Team.Id].ConfirmRecovery(Status);
                    else if (Status.Key==Team.People[Slot].Key && Status.At > Team.LocalReports[Slot].At)
                        Team.LocalReports[Slot] = Status;
                    Team = null;
                    Status = default;
                }
                else
                {
                    desk.Receive(Packet,radio.now,fromRadio:true);
                    radio.Recycle(desk.Units[Packet.Id]);
                    Packet = default;
                }
            }
        }

        readonly List<Message> messages = new(256);
        readonly Stack<Message> arrived = new(64), spare;
        readonly Dictionary<int,Stack<PersonReport[]>> reportBuffers;
        readonly CommandPost desk;
        readonly Skirmish game;
        readonly Vector2 camp;
        int now,nextDue=int.MaxValue;

        // Messages still on the air, for the checks' growth bounds.
        internal int Backlog => messages.Count;

        public Radio(CommandPost desk, Vector2 camp, Skirmish game=null)
        {
            (this.game,this.desk,this.camp)=(game,desk,camp);
            // Share only released storage with the first radio in this match.
            var first=game?.RadioFor(1);
            spare=first?.spare ?? new();
            reportBuffers=first?.reportBuffers ?? new();
        }

        Message Enqueue(int due)
        {
            if (!spare.TryPop(out var entry)) entry=new Message();
            entry.Due = due;
            nextDue=Mathf.Min(nextDue,due);
            messages.Add(entry);
            return entry;
        }

        // Freeze the callback's inputs before a new order or observation replaces them.
        Message Enqueue(int due,Section team,Skirmish.LanHash payload,System.Action deliver)
        {
            payload.Add(team.Side); payload.Add(team.Id);
            var entry=Enqueue(due);
            entry.Callback=deliver;
            entry.CallbackHash=payload.Value;
            return entry;
        }

        public void Advance(int tick)
        {
            now = tick;
            if (now>=nextDue) DeliverDue();
            long expiry=Timings.Now;
            desk.Expire(now);
            Timings.Lap(Timings.Part.RadioExpiry,expiry);
        }

        // Compact before callbacks so replies always wait for another batch.
        // The stack delivers simultaneous messages newest first.
        void DeliverDue()
        {
            nextDue=int.MaxValue;
            int kept = 0;
            for (int i = 0; i < messages.Count; ++i)
            {
                var entry = messages[i];
                if (entry.Due > now)
                {
                    nextDue=Mathf.Min(nextDue,entry.Due);
                    if (i != kept) messages[kept] = entry;
                    ++kept;
                }
                else arrived.Push(entry);
            }
            messages.RemoveRange(kept,messages.Count-kept);
            while (arrived.TryPop(out var entry))
            {
                if (entry.Callback is { } deliver)
                {
                    long order=Timings.Now;
                    // The order can reuse this envelope for local instructions or a reply.
                    var (p,serial)=entry.Local;
                    entry.Local=default;
                    entry.Drive=null;
                    entry.Callback=null;
                    spare.Push(entry);
                    if (p==null || p.Team.LastOrder==serial && p.LastOrder<serial && !p.Team.Wiped && !p.Team.Safe)
                        deliver();
                    Timings.Lap(Timings.Part.RadioOrders,order);
                    continue;
                }
                var part=entry.Contact!=null ? Timings.Part.RadioContacts : Timings.Part.RadioReports;
                long start=Timings.Now;
                entry.DeliverReport(this);
                Timings.Lap(part,start);
                spare.Push(entry);
            }
        }

        enum Phrase { Report, Order, Answer }
        internal const int VeteranReduction=10;
        public static int Delay(Section s, Vector2 camp, bool supported) => Delay(s.Leader,camp,supported);
        internal int Delay(Section s,bool supported) => Delay(s.Leader,camp,supported,Phrase.Order);

        // The player keys the leader directly. Masts improve reports, but a weak signal still carries the click.
        internal static string LinkProblem(Force force,Vector2 at) => force.Battle?.RadioOverride(force.Side,at) switch
        {
            true => null,
            false => "Radio jammed",
            _ => force.SupplyRoot==null ? "Out of radio reach" : null
        };

        static bool Direct(Force force,Vector2 at) => force?.Battle is { } battle && battle.Planner(force)==null &&
            LinkProblem(force,at)==null;

        internal int ChannelTicks(Section s,bool supported) => Mathf.Max(0,s.FreeChannel-now)+Delay(s,supported);
        internal int OrderTicks(Section s,bool supported) => Direct(s.Company,s.Position) ? Laws.MessageTicks(0) :
            ChannelTicks(s,supported)+1;

        static int Delay(Person operatorState,Vector2 camp,bool supported,Phrase phrase=Phrase.Report)
        {
            var team=operatorState.Team;
            return Delay((operatorState.Position-camp).sqrMagnitude,team.Company,team.Radio,supported,phrase,
                operatorState.Shaken,operatorState.Mobile && operatorState.Experience>=ServiceRecord.VeteranXP);
        }

        internal static int OrderDelay(Force force,Vector2 at,Group crew,bool report=false,bool mission=false)
        {
            if (!report && !mission && Direct(force,at)) return Laws.MessageTicks(0);
            var leader=crew!=null && crew.LeaderSlot>=0 && crew.LeaderSlot<crew.Reports.Length ?
                crew.Reports[crew.LeaderSlot] : default;
            return Delay((at-force.Yard).sqrMagnitude,force,crew?.Radio ?? force.NetworkTier,force.InRadioReach(at),report ? Phrase.Report : Phrase.Order,
                leader.Condition is Condition.Injured or Condition.Exhausted || leader.Pinned,leader.Experience>=ServiceRecord.VeteranXP);
        }

        static int Delay(float squared,Force company,int radio,bool supported,Phrase phrase,bool shaken,bool veteran)
        {
            int words=Words(squared,company,radio,supported,phrase);
            if (words>0 && shaken) ++words; // Repeat the key word.
            int ticks=Laws.MessageTicks(words);
            return veteran ? Mathf.RoundToInt(ticks*(1-VeteranReduction*.01f)) : ticks;
        }

        internal int OrderWords(Section s,bool supported) =>
            Words((s.Leader.Position-camp).sqrMagnitude,s.Company,s.Radio,supported,Phrase.Order);

        static int Words(float squared,Force company,int radio,bool supported,Phrase phrase)
        {
            // A signal on the yard net, “Three, move!” locally. Farther out
            // “Squad three, move to Delta” or “Squad three, contact north two hundred”.
            float yard=company is { } f ? f.RadioReach(f.Sites[0]) : VoiceReach;
            bool remote=squared>Laws.Eye.Clear*Laws.Eye.Clear;
            bool signal=supported && squared<yard*yard || !remote && radio==2;
            int words=signal ? 0 : 1;
            if (phrase!=Phrase.Answer) // “Copy” needs neither address nor fix.
            {
                if (radio==0) words+=remote ? 2 : supported ? 0 : 1;
                if (remote && !supported && radio<2) words+=phrase==Phrase.Order ? 2 : 3;
            }
            return words;
        }

        public void Send(Section s,bool supported,Skirmish.LanHash payload,System.Action deliver,Vector2? drive=null,bool command=false)
        {
            int due=command && Direct(s.Company,s.Position) ? now+Laws.MessageTicks(0) : ReserveChannel(s.Leader,supported,Phrase.Order);
            desk.Units[s.Id].OrderDue=due;
            Enqueue(due,s,payload,deliver).Drive=drive is { } to ? (s,to) : null;
        }

        // The roads for the orders that arrive with the next tick.
        internal void Foresee(Routes roads)
        {
            if (nextDue>now+1) return;
            foreach (var entry in messages)
                if (entry.Due<=now+1 && entry.Drive is var (team,to) && team.Leader is { Driver: { } driver, Mobile:true } leader && team.Carrier==null)
                    roads.Ask(driver,leader.Position,to,Routes.WreckSize(team));
        }

        // A witness reporting a site or a surrender must not move the countdown on a pending order.
        internal void Report(Section s,bool supported,Skirmish.LanHash payload,System.Action deliver) =>
            Enqueue(ReserveChannel(s.Leader,supported),s,payload,deliver);

        // It has arrived, but whoever it is for cannot start on it yet.
        internal void Wait(Section s,Skirmish.LanHash payload,System.Action deliver) => Enqueue(now+1,s,payload,deliver);

#if UNITY_EDITOR
        // RadioChecks injects a callback just to observe delivery order.
        public void Send(Section s,bool supported,System.Action deliver) => Send(s,supported,default,deliver);
#endif

        int ReserveChannel(Person leader,bool supported,Phrase phrase=Phrase.Report)
        {
            var s=leader.Team;
            int first = Mathf.Max(now, s.FreeChannel);
            // Serialise keying. Status samples can travel in the same exchange.
            s.FreeChannel = first + Laws.MessageTicks(0);
            return first + Delay(leader,camp,supported,phrase);
        }

        internal int ReportsSent, FreshArrays, FreshSlots;

        internal void ReportRecovery(Section medic,Person passenger,bool supported)
        {
            int due=ReserveChannel(medic.Leader,supported);
            // The medic's channel can be faster than the last roll call.
            // Equal deadlines are delivered newest first, so wait one tick more.
            foreach (var pending in messages)
                if (pending.Packet.People!=null && pending.Packet.Id==passenger.Team.Id &&
                    pending.Packet.Dead==pending.Packet.People.Length)
                    due=Mathf.Max(due,pending.Due+1);
            var entry=Enqueue(due);
            entry.Team=passenger.Team;
            entry.Slot=-1; // Desk update by identity, never a local slot report.
            entry.Status=new PersonReport(passenger,now);
        }

        // Only rejected or superseded private packets can be reused by another unit.
        void Recycle(Group group)
        {
            if (!group.SpareReports.TryPop(out var buffer)) return;
            Debug.Assert(group.Reports!=buffer);
            if (!reportBuffers.TryGetValue(buffer.Length,out var pool)) reportBuffers.Add(buffer.Length,pool=new());
            pool.Push(buffer);
        }

        public void Report(Section s, bool supported)
        {
            var leader=s.Leader;
            int slots=RollCall.ReportsTogether(s) ? 0 : s.People.Length;
            for (int i = 0; i < slots; ++i)
            {
                var person = s.People[i];
                if (person == leader) continue;
                // Budget a repeated status check when a direct call cannot be heard.
                int words=s.Radio>0 ? 0 : HearsCall(leader,person.Position,now) ? 1 : 2;
                var entry = Enqueue(now+Laws.MessageTicks(words));
                entry.Team = s;
                entry.Slot = i;
                entry.Status = new PersonReport(person,now);
            }
            var group=desk.Units[s.Id];
            ++ReportsSent;
            if (!group.SpareReports.TryPop(out var buffer) && reportBuffers.TryGetValue(s.People.Length,out var pool))
                pool.TryPop(out buffer);
            if (buffer==null) { ++FreshArrays; FreshSlots+=s.People.Length; }
            else Debug.Assert(group.Reports!=buffer);
            var packet = new RollCall(s,now,game!=null && game.FieldStation(s),buffer,
                leader.Duty==Duty.Working && game!=null && game.Engineering.Working(group));
            // The leader reports directly. Preserve that sample locally so a
            // successor's first roll call cannot rewind the previous leader.
            s.LocalReports[packet.LeaderSlot]=packet.People[packet.LeaderSlot];
            var phrase=packet.Number>group.Acknowledged ? Phrase.Answer : Phrase.Report;
            if (phrase==Phrase.Answer && packet.Number==group.Issued && packet.Reply==OrderReply.Acknowledged &&
                !packet.Paused && Direct(s.Company,s.Position))
                desk.Net?.Answer(group,now,packet);
            Enqueue(ReserveChannel(leader,supported,phrase)).Packet = packet;
            s.NextReport = now + s.ReportInterval;
        }

        public void Share(Person observer,Sighting.Snapshot contact,bool supported)
        {
            bool spotter=observer.Spotter;
            // A dedicated observer keys the net directly. Others call “Contact!” first.
            int localDelay=Laws.MessageTicks(spotter ? 0 : observer.Shaken ? 2 : 1);
            observer.NextBroadcast=now+localDelay;
            var entry=Enqueue(observer.NextBroadcast);
            (entry.Contact,entry.Observer)=(contact,observer);
            (entry.Spotter,entry.Supported)=(spotter,supported);
        }

        internal static readonly float VoiceReach=Laws.HearingRange(Laws.VoiceDb,Laws.QuietDb,Laws.SpeechDb);

        internal static bool HearsCall(Person listener,Vector2 from,int tick) =>
            Laws.Hears(listener,tick,(listener.Position-from).sqrMagnitude,Laws.VoiceDb,Laws.SpeechDb);

        void Relay(Person observer,Sighting.Snapshot contact,bool spotter,bool supported)
        {
            var s=observer.Team;
            var sighting=contact.Value;
            if (s.Safe || desk.Withdrawn(sighting)) return;
            var leader=s.Leader;
            bool reachedLeader=leader==observer && leader.Mobile;
            foreach (var p in s.People)
            {
                if (p==observer || !p.Mobile) continue;
                if (s.Radio<=0 && !HearsCall(p,observer.Position,now)) continue;
                p.Hear(contact);
                if (p==leader) reachedLeader=true;
            }
            if (s.Isolated) return;
            bool forward=spotter || reachedLeader;
            if (forward) CreditContact(observer,sighting);
            if (s.Stats.Human && s.Party<0 && observer.Mobile && !observer.Inside &&
                sighting.CloseTo(observer.Position,now) && desk.IsContact(sighting,now))
                game?.CallAcross(observer,contact);
            // The leader can hear two calls in one tick but remembers only one.
            if (!forward) return;
            // A missed shout only costs the time it took to call out.
            observer.NextBroadcast=sighting.At+(spotter ? 16 : 64+observer.ScanTurn%17);
            var entry=Enqueue(spotter ? now+Laws.MessageTicks(1) : ReserveChannel(leader,supported));
            entry.Contact=contact;
            entry.Reporter=s.Id;
        }

        internal void ReportDrone(Section team,List<Sighting> frame,bool supported)
        {
            var payload=new Skirmish.LanHash(RadioEvent.Drone);
            foreach (var seen in frame)
            {
                desk.PendingDroneReports[seen.Key]=seen.At;
                payload.Contact(seen);
            }
            CreditContact(team.Leader,frame[0]);
            Report(team,supported,payload,()=>
            {
                foreach (var seen in frame)
                {
                    if (desk.PendingDroneReports.TryGetValue(seen.Key,out int pending) && pending==seen.At)
                        desk.PendingDroneReports.Remove(seen.Key);
                    if (team.Safe || desk.Withdrawn(seen)) continue;
                    int lines=desk.History.Count;
                    DeliverContact(seen,team.Id);
                    if (!seen.Airborne && (seen.Armored || seen.Stats.AirLauncher))
                        desk.Net?.Found(desk.Units[team.Id],now,seen,desk.History.Count!=lines);
                    if (!team.LastDroneReport.HasValue || seen.At>team.LastDroneReport.Value.At)
                        team.LastDroneReport=seen;
                }
            });
        }

        internal void ReportEmpty(Section team,List<Vector2> places,int seen,bool supported)
        {
            var payload=new Skirmish.LanHash(RadioEvent.Drone);
            foreach (var at in places)
            {
                desk.EmptyLooks[at]=(seen,false);
                payload.Point(at);
            }
            payload.Add(seen);
            Report(team,supported,payload,()=>
            {
                if (team.Safe) return;
                foreach (var at in places)
                {
                    desk.LookedEmpty(at,seen,game.Map);
                    desk.Ally?.LookedEmpty(at,seen,game.Map);
                }
            });
        }

        void DeliverContact(Sighting report,int reporter)
        {
            desk.Receive(report,now,reporter);
            desk.Ally?.Receive(report,now);
        }

        public void Local(Person p,int slot,int serial,System.Action order,Structure post=null,Vector2? point=null)
        {
            var payload=new Skirmish.LanHash(RadioEvent.Local);
            payload.Add(p.Key); payload.Add(slot); payload.Add(serial);
            payload.Add(post?.Id ?? -1); payload.Point(point);
            Enqueue(now+Reaction(p,slot,serial),p.Team,payload,order).Local=(p,serial);
        }

        // Shuffle one reaction band per person. Preview reconstructs just this
        // slot's place in the shuffle without advancing any combat stream.
        internal static int Reaction(Person p,int slot,int serial)
        {
            uint draw=PersonalKit.MixKey(p.Team.SquadSeed^(uint)serial);
            int count=p.Team.People.Length;
            for (int i=count;i>1;--i)
            {
                int next=(int)(Dice.Next(ref draw)%(uint)i);
                if (slot==next) { slot=i-1; break; }
                if (slot==i-1) slot=next;
            }
            return Laws.OrderReaction(p.Team.Radio>0,(slot+Dice.Roll(ref draw))/count);
        }
    }
}
