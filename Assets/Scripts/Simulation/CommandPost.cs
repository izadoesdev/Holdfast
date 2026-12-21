using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public readonly struct Dispatch
    {
        // At is receipt time. Keep the reported fix even if its source moves
        // and identify the line independently of its index in the rolling log.
        public readonly int Serial, At, ObservedAt;
        public readonly Vector2? Position;
        public readonly string Text;
        public readonly bool Urgent;

        public Dispatch(int tick, string text, bool urgent)
            : this(tick,text,urgent,0,null,tick) {}

        internal Dispatch(int tick,string text,bool urgent,int serial,Vector2? position,int observedAt)
        {
            Serial = serial;
            At = tick;
            ObservedAt = observedAt;
            Position = position;
            Text = text;
            Urgent = urgent;
        }
    }

    public sealed class CommandPost
    {
        readonly FieldSize size;
        public CommandPost(FieldSize size=default) => this.size=size;

        public const int Expiry = 740;
        public readonly List<Group> Units = new List<Group>();
        internal readonly Dictionary<int,Vector2> KnownBases=new();
        internal readonly Dictionary<int,(int observed,bool taken)> SiteUpdates=new();
        readonly Dictionary<Vector2,int> siteByPosition=new();
        internal int OutpostRevision { get; private set; }
        internal bool ReviewPending;
        internal int ReactionDue=-1;
        // Only players need a voice channel.
        internal Action<string> Notice;
        internal RadioNet Net;

        internal bool SiteTaken(int index) => SiteUpdates.TryGetValue(index,out var report) && report.taken;

        // The scout and capture reports use the fixed site centre, not the door.
        internal int OccupiedAt(Vector2 location)
        {
            if (!siteByPosition.TryGetValue(location,out int index)) return -1;
            var report=SiteUpdates[index];
            return report.taken ? -1 : report.observed;
        }

        internal void BaseReport(int index,Vector2 location,bool occupied,int observed) =>
            SiteReport(index,Works.ForwardBase,location,occupied,observed);

        // A capture can reach the desk before an older sighting still on the radio.
        // Only FOBs belong in the commander's objectives and supply route planning.
        internal bool SiteReport(int index,Works type,Vector2 location,bool occupied,int observed)
        {
            if (SiteUpdates.TryGetValue(index,out var previous) && previous.observed>=observed) return false;
            SiteUpdates[index]=(observed,!occupied);
            siteByPosition[location]=index;
            if (type==Works.Outpost)
            {
                ++OutpostRevision;
                ReviewPending=true;
            }
            if (type!=Works.ForwardBase) return true;
            if (!occupied) ReviewPending |= KnownBases.Remove(index);
            else if (!KnownBases.TryGetValue(index,out var old) || old!=location)
            {
                KnownBases[index]=location;
                ReviewPending=true;
            }
            return true;
        }
        public int Fatalities { get; private set; }
        const int LogLimit=24;
        public readonly List<Dispatch> Log = new(LogLimit);
        public readonly Dictionary<int, Sighting> Contacts = new Dictionary<int, Sighting>();
        // Person keys are never reused. Old radio packets cannot turn a
        // confirmed surrender back into a hostile map contact.
        readonly HashSet<int> surrendered=new();
        internal readonly List<(int key,Vector2 point,int until)> WhiteFlags=new();
        internal bool Surrendered(int key) => surrendered.Contains(key);

        // A roll call can arrive before the map marker, or after a surrender.
        internal bool IsContact(in Sighting seen,int now) =>
            Sighting.Recent(seen.At,-1,now) && !Surrendered(seen.Key);

        // One live witness per group keeps its flag up until that sighting
        // ages out. A surrender forces a fresh check regardless of age.
        int oldestWitness=int.MaxValue;
        bool TrackContact(ReadOnlySpan<PersonReport> people,int now)
        {
            foreach (ref readonly var p in people)
            {
                if (!p.CanReport) continue;
                if (p.Direct is { } direct && IsContact(direct,now))
                {
                    oldestWitness=Mathf.Min(oldestWitness,direct.At);
                    return true;
                }
                if (p.Shared is { } shared && IsContact(shared,now))
                {
                    oldestWitness=Mathf.Min(oldestWitness,shared.At);
                    return true;
                }
            }
            return false;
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

        internal void ConfirmSurrender(List<int> keys,Vector2 point,int now,int observedAt)
        {
            if (Surrendered(keys[0])) return;
            foreach (int key in keys)
            {
                surrendered.Add(key);
                Contacts.Remove(key);
            }
            RefreshContacts(now);
            WhiteFlags.Add((keys[0],point,now+8*Production.TicksPerSecond));
            ReviewPending=true;
            LogAt(now,"Enemy surrendered / "+size.Grid(point),true,point,observedAt);
        }
        // A second drone can skip a map marker already on its way to this desk.
        internal readonly HashSet<int> PendingDroneReports=new();
        readonly List<int> expired = new List<int>();
        // When a sighting was last put on the radio log. One every fifteen
        // seconds is news; one from every soldier who sees the same fight is not.
        int lastSighting = -1;
        int dispatchSerial;

        internal void LogAt(int tick,string text,bool urgent=false,Vector2? position=null,int? observedAt=null)
        {
            if (Log.Count==LogLimit) Log.RemoveAt(LogLimit-1);
            Log.Insert(0,new Dispatch(tick,text,urgent,++dispatchSerial,position,observedAt ?? tick));
        }

        // A line from a unit, unless it spoke less than `gap` ticks ago.
        bool Caption(Group g,int now,string text,bool urgent,int gap,Vector2? position,int observedAt)
        {
            if (now - g.CaptionAt < gap) return false;
            g.CaptionAt = now;
            LogAt(now,$"{g.Call} / {text}",urgent,position,observedAt);
            return true;
        }

        // Mortar rounds heard coming in close: one call per bombardment.
        internal void Incoming(Section s, int now)
        {
            var g=Units[s.Id];
            bool known=g.ReportedAt>=0;
            if (Caption(g,now,"Incoming",true,200,known ? g.Position : null,known ? g.ReportedAt : now))
                Net?.Incoming(g,now);
        }

        // What a unit calls in by itself, through its own reports and so with
        // the radio's delay: coming under fire, being pinned down, reaching
        // where it was sent. Each fight is told once, and a unit says at most
        // one such line every eight seconds.
        // A missing entry means no call yet, true means the pin was announced.
        readonly Dictionary<int,bool> fireCalls=new();
        void Chatter(Group g, in RollCall report, int now,bool announce)
        {
            if (report.Safe || report.Present==0)
            {
                g.PinnedDown=g.UnderFire=false;
                fireCalls.Remove(g.Id);
                return;
            }
            float worst = 0;
            bool incoming=false;
            int pinned = 0, present = 0;
            foreach (ref readonly var p in report.People.AsSpan())
            {
                if (!p.CanReport || p.At<0 || now-p.At>=Expiry) continue;
                ++present;
                incoming |= p.UnderFire;
                worst = Mathf.Max(worst, p.Strain);
                if (p.Pinned) ++pinned;
            }
            // A member can reach shelter and lose strain between radio samples.
            // Preserve the report of incoming fire, not just the residual strain.
            if (incoming || worst>=.08f) g.LastFireReport=now;
            // Acknowledgements and radio cooldowns silence the caption only.
            bool pinnedDown=present>0 && pinned*2>=present;
            bool underFire=incoming || worst>=.3f || g.UnderFire && g.RecentFire(now);
            ReviewPending|=g.PinnedDown!=pinnedDown || g.UnderFire!=underFire;
            g.PinnedDown=pinnedDown;
            g.UnderFire=underFire;
            if (!underFire) fireCalls.Remove(g.Id);
            if (!announce) return;
            if (underFire && (!fireCalls.TryGetValue(g.Id,out bool calledPin) || pinnedDown && !calledPin) &&
                Caption(g,now,pinnedDown ? "Pinned down" : "Taking fire",true,160,report.AtPoint,report.At))
            {
                fireCalls[g.Id]=pinnedDown;
                return;
            }
            if (report.Entry.Active)
            {
                if (!g.Entry.Active) Caption(g,now,"Entrance contested",true,60,report.AtPoint,report.At);
                return;
            }
            if (!g.UnderFire && g.EnRoute && !report.Moving && !report.Working && !report.Unable && report.Number == g.Issued &&
                (report.Accepted.TrenchPosts==null || report.Present>0 && report.Trench.posted==report.Present) &&
                (report.AtPoint - report.Destination).sqrMagnitude < 64 &&
                Caption(g,now,"In position",false,60,report.AtPoint,report.At))
                Net?.Arrived(g, now);
        }

        internal void Register(Section s,int rosterNumber=0)
        {
            Units.Add(new Group(s.Id,s.Call,s.Stats,s.Party,rosterNumber,s.Side));
        }

        internal void Receive(Sighting report, int now)
        {
            if (now - report.At >= Expiry || Surrendered(report.Key)) return;
            if (Contacts.TryGetValue(report.Key, out var old) && old.At >= report.At) return;
            // Freshness itself affects which contact the commander prioritises.
            ReviewPending=true;
            Contacts[report.Key] = report;
            if (lastSighting<0 || now-lastSighting >= 300)
            {
                string type = report.Stats.Human ? "Movement" : "Vehicle";
                LogAt(now,$"{report.Source} / {type}",true,report.Position,report.At);
                lastSighting = now;
            }
        }

        internal void Expire(int now)
        {
            if (oldestWitness!=int.MaxValue && !Sighting.Recent(oldestWitness,-1,now)) RefreshContacts(now);
            for (int i=WhiteFlags.Count-1;i>=0;i--)
                if (WhiteFlags[i].until<=now) WhiteFlags.RemoveAt(i);
            if (Contacts.Count==0) return;
            expired.Clear();
            foreach (var pair in Contacts)
                if (now - pair.Value.At >= Expiry) expired.Add(pair.Key);
            foreach (int key in expired) Contacts.Remove(key);
        }

        // Contact can stay true when a squad switches from infantry to a tank.
        bool NewArmour(Sighting? report,Sighting? prior,int now) =>
            report is Sighting c && Profile.Armored(c.Shape) && IsContact(c,now) &&
            (prior is not Sighting old || old.Key!=c.Key || !IsContact(old,now) || old.Position!=c.Position) &&
            (!Contacts.TryGetValue(c.Key,out var marker) || marker.At<c.At);

        internal void Receive(in RollCall report, int now, bool fromRadio=false)
        {
            Group g = Units[report.Id];
            // A final arrival or loss can follow a routine packet from the same tick.
            if (g.Safe || report.At < g.ReportedAt || report.Number < g.Acknowledged ||
                report.At==g.ReportedAt && report.Number==g.Acknowledged && !report.Safe &&
                (report.Dead!=report.People.Length || g.LostAt>=0))
            {
                if (fromRadio) g.SpareReports.Push(report.People);
                return;
            }
            bool first = g.ReportedAt < 0;
            bool contact = !report.Safe && TrackContact(report.People,now);
            // Strength and movement follow from member conditions and duties below.
            ReviewPending = ReviewPending || first || report.Safe || report.At-g.ReportedAt>=240 ||
                report.Number!=g.Acknowledged || report.LeaderSlot!=g.LeaderSlot || report.AtPoint!=g.Position || contact!=g.Contact ||
                report.Working!=g.Busy || report.Paused!=g.WorkPaused || report.Reply!=g.Reply ||
                report.OnMission!=g.OnMission || report.OnMission &&
                    (report.MissionTarget!=g.MissionTarget || report.MissionAim!=g.MissionAim) ||
                report.Garrison!=g.Garrison || report.Held!=g.Held || report.Entry.Active!=g.Entry.Active ||
                report.Number>=g.Issued && report.Destination!=g.Destination;
            // A crew can discover a blocked approach after acknowledging the order.
            // Announce the change once, never for a superseded trip.
            bool failedLater=report.Number>0 && report.Reply!=g.Reply &&
                (report.Reply is OrderReply.Short or OrderReply.Unreachable ||
                 report.Reply==OrderReply.Refused && g.Entry.Active);
            bool answer=report.Number==g.Issued && (report.Number>g.Acknowledged || failedLater);
            if (answer)
            {
                Caption(g,now,report.Response ?? "Copy",false,0,report.AtPoint,report.At);
                Net?.Answer(g, now, report);
            }
            Chatter(g,report,now,!first && !answer);
            Net?.Observe(this, g, report, now, first, contact);
            // Once when a unit starts taking casualties; after that its card
            // and counter keep the count while medics and mates see to them.
            if (report.Wounded > 0 && g.Wounded == 0 && !first)
                Caption(g,now,$"{report.Wounded} need assistance",true,0,report.AtPoint,report.At);
            // Only friendly numbered formations have individual cards. A
            // newer section packet may repeat an older member observation.
            if (g.Number!=null && g.Stats.Human)
            {
                g.Service ??= new ServiceRecord[report.People.Length];
                for (int i=0;i<report.People.Length;i++)
                    g.Service[i].Receive(report.People[i],report.At,report.Safe);
            }
            if (g.HasReports)
            {
                // Losses are told once a report, for the unit; who is down and
                // who is being carried is on its card, not a line per soldier.
                string killed = null;
                int deaths = 0;
                for (int i=0; i<report.People.Length; ++i)
                {
                    ref readonly var member=ref report.People[i];
                    ref readonly var prior=ref g.Reports[i];
                    // Stacked windows share a map point but cover different approaches.
                    if (!ReviewPending)
                        ReviewPending = member.Post!=prior.Post || member.Building!=prior.Building ||
                            (member.Key,member.Condition,member.Duty,member.Recovered,member.Ammo,member.Reserve)
                            != (prior.Key,prior.Condition,prior.Duty,prior.Recovered,prior.Ammo,prior.Reserve) ||
                            contact && member.CanReport && (member.SawAt>prior.SawAt && NewArmour(member.Direct,prior.Direct,now) ||
                                member.HeardAt>prior.HeardAt && NewArmour(member.Shared,prior.Shared,now));
                    if (!g.Stats.Human && member.CanReport &&
                        (member.Injuries>prior.Injuries || member.Crew.Wounds!=prior.Crew.Wounds))
                    {
                        ReviewPending=true;
                        int strength=Profile.Durability(g.Role);
                        string change=member.Crew.Wounds==prior.Crew.Wounds ? null : " / "+member.Crew.Report(g.Stats);
                        LogAt(now,$"{g.Call} / hull {strength-member.Injuries}/{strength}{change}",
                            member.Injuries>prior.Injuries,report.AtPoint,report.At);
                    }
                    if (member.Condition==Condition.Dead && (g.Stats.Human
                        ? g.RecordDeath(member) : prior.Condition!=Condition.Dead))
                    {
                        if (g.Stats.Human) ++Fatalities;
                        killed = member.Name;
                        ++deaths;
                    }
                }
                if (deaths > 0)
                {
                    string loss=!g.Stats.Human ? g.Call+" destroyed" :
                        deaths==1 ? $"{g.Call} / {killed} killed" : $"{g.Call} / {deaths} killed";
                    LogAt(now,loss,true,report.AtPoint,report.At);
                    g.CaptionAt = now;
                }
            }
            if (report.Surrendered) LogAt(now,g.Call+" / Surrendered",true,report.AtPoint,report.At);
            else if (report.Safe)
            {
                LogAt(now,$"{g.Call} / All personnel home",false,report.AtPoint,report.At);
                Net?.Home(g, now);
            }
            if (first && g.Party >= 0)
            {
                LogAt(now,$"{g.Call} / Contact restored",true,report.AtPoint,report.At);
                Net?.Restored(g, now);
            }
            var riding=report.Riding<0 ? null : Units[report.Riding];
            if (g.Riding!=riding)
            {
                LogAt(now,riding!=null ? $"{g.Call} aboard {riding.Call}" : $"{g.Call} dismounted",false,report.AtPoint,report.At);
                g.Riding=riding;
            }
            if (riding!=null || report.Safe || report.Number==g.Issued && report.Reply is (OrderReply.Refused or OrderReply.Unreachable))
                g.Boarding=null;
            g.SetReports(report.People,fromRadio);
            g.LeaderSlot=report.LeaderSlot;
            g.Position = report.AtPoint;
            g.Present = report.Present;
            g.Trench = report.Trench;
            g.ReportedPosts=report.Accepted.TrenchPosts;
            // A roll call after replacement also rules out an order that never reached the squad.
            while (g.SupersededPosts!=null && g.SupersededPosts.TryPeek(out var priorOrder) &&
                (report.Number>=priorOrder.order || report.At>priorOrder.replacedAt))
                g.SupersededPosts.Dequeue();
            g.ReportedAt = report.At;
            g.ReceivedAt = now;
            g.LinkSeconds = (now-report.At)*Skirmish.Step;
            g.Wounded = report.Wounded;
            g.Dead=report.Dead;
            if (g.LostAt<0 && g.Dead==report.People.Length)
            {
                g.LostAt=now;
                if (!g.Stats.Human && report.People[0].Condition==Condition.Unable)
                    LogAt(now,$"{g.Call} / Crew abandoned vehicle",true,report.AtPoint,report.At);
            }
            g.Contact = contact;
            g.EnRoute = report.Moving;
            g.OnMission=report.OnMission;
            g.MissionTarget=report.MissionTarget;
            g.MissionAim=report.MissionAim;
            g.Acknowledged = report.Number;
            g.Safe = report.Safe;
            g.FieldStation = report.FieldStation;
            g.Surrendered=report.Surrendered;
            g.Busy = report.Working;
            g.WorkPaused=report.Paused;
            g.Feedback = report.Response;
            g.Reply=report.Reply;
            g.Garrison = report.Garrison;
            g.Held = report.Held;
            g.Entry=report.Entry;
            g.GarrisonName = report.GarrisonName;
            if (!g.Pending) g.ApplyOrder(report.Accepted,report.Destination);
        }
    }

    internal readonly struct RollCall
    {
        public readonly int Id, Number, At, Wounded, Present, Garrison, Held, Dead, LeaderSlot, Riding;
        public readonly OrderDetails Accepted;
        internal readonly EntryReport Entry;
        public readonly OrderReply Reply;
        public bool Unable => Reply is OrderReply.Refused or OrderReply.Unreachable or OrderReply.Short or OrderReply.HeldUp;
        public readonly bool Safe, Surrendered, Moving, Working, Paused, OnMission, FieldStation;
        internal readonly Vector2 MissionTarget, MissionAim;
        public readonly Vector2 AtPoint, Destination;
        public readonly string Response, GarrisonName;
        public readonly PersonReport[] People;
        public readonly (int posted,int unassigned,int watch,bool alert,bool pending) Trench;

        public RollCall(Section s, int tick, bool fieldStation=false, PersonReport[] buffer=null, bool engineering=false)
        {
            FieldStation = fieldStation;
            Riding=s.Riding?.Id ?? -1;
            At = tick;
            Id = s.Id;
            var leader=s.Leader;
            AtPoint = leader.Position;
            LeaderSlot=leader.Slot;
            Number = s.LastReceived;
            Accepted = s.Accepted;
            // A temporary obstruction clears on recovery without overwriting the last reply.
            Reply=leader.HeldUp && (s.Reply is OrderReply.Update or OrderReply.Acknowledged)
                ? OrderReply.HeldUp : s.Reply;
            Safe = s.Safe;
            Surrendered=s.Surrendered;
            Destination = s.Destination;
            Working = s.Work != null || s.Bridging || engineering;
            // Corrections can change again while this roll call is in transit.
            var mission=s.Mission;
            OnMission=mission!=null;
            MissionTarget=mission?.Target ?? default;
            MissionAim=OnMission ? MissionTarget+mission.Offset : default;
            Paused=s.Bridging ? s.BridgeWork.ResumeAt>tick || s.BridgeWork.Stalled>0 && leader.UnderFire(tick) :
                s.Work!=null && (s.Work.Stalled || s.Work.ResumeAt>tick);
            Response = Reply==OrderReply.HeldUp ? "Held up: no way through" : s.Response;
            People = buffer ?? new PersonReport[s.People.Length];
            Debug.Assert(People.Length==s.People.Length && People!=s.LocalReports);
            GarrisonName = null;
            Wounded = Present = Held = Dead = 0;
            int posted=0,unassigned=0,watch=0;
            bool alert=false,pending=false;
            Moving = false;
            Garrison = -1;
            Entry=default;
            bool direct=s.Safe || s.Wiped || s.Riding!=null;
            for (int i = 0; i < People.Length; ++i)
            {
                var member = s.People[i];
                if (GarrisonName==null && member.Inside) GarrisonName=member.Building.Name;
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
        }
    }

    // The two sides never share a queue. Only immutable observations travel upstream.
    internal sealed partial class Radio
    {
        // Only move references when compacting the queue. A member update
        // or roll call stays in its own envelope until delivery.
        sealed class Message
        {
            public int Due, Slot;
            public System.Action Callback;
            public uint CallbackHash;
            public (Person recipient,int serial) Local;
            public Section Team;
            public PersonReport Status;
            public RollCall Packet;
            // Local reports keep the observer until the relay. A drone report
            // keeps its team until receipt. A forwarded report needs neither.
            public Sighting.Snapshot Contact;
            public Person Observer;
            public bool Spotter, Supported;

            public void DeliverReport(Radio radio)
            {
                var desk=radio.desk;
                if (Contact!=null)
                {
                    if (Observer!=null) radio.Relay(Observer,Contact,Spotter,Supported);
                    else radio.DeliverContact(Contact.Value,Team);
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
        readonly Stack<Message> arrived = new(64), spare = new();
        readonly Dictionary<int,Stack<PersonReport[]>> reportBuffers=new();
        readonly CommandPost desk;
        readonly Skirmish game;
        readonly Vector2 camp;
        int now,nextDue=int.MaxValue;

        // Messages still on the air, for the checks' growth bounds.
        internal int Backlog => messages.Count;

        public Radio(CommandPost desk, Vector2 camp, Skirmish game=null)
        {
            this.game = game;
            this.desk = desk;
            this.camp = camp;
        }

        Message Enqueue(int due)
        {
            var entry = spare.Count > 0 ? spare.Pop() : new Message();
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
            while (arrived.Count > 0)
            {
                var entry = arrived.Pop();
                if (entry.Callback is { } deliver)
                {
                    long order=Timings.Now;
                    // The order can reuse this envelope for local instructions or a reply.
                    var (p,serial)=entry.Local;
                    entry.Local=default;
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

        internal const int VeteranReduction=10;
        public static int Delay(Section s, Vector2 camp, bool supported)
        {
            var operatorState = s.Leader;
            float load = operatorState.Strain + operatorState.Fatigue*.72f;
            if (operatorState.Health == Condition.Injured) load += .8f;
            float separation = Mathf.Min(1, Vector2.Distance(camp, operatorState.Position)/191);
            float equipment = s.Radio == 2 ? .34f : s.Radio == 1 ? .65f : 1;
            float service = supported ? .61f : 1;
            if (operatorState.Mobile && operatorState.Experience>=ServiceRecord.VeteranXP)
                service*=1-VeteranReduction*.01f;
            const float distance = 48;
            return Mathf.Max(2, Mathf.RoundToInt((4 + distance*separation + 24*load)*equipment*service));
        }

        public void Send(Section s,bool supported,Skirmish.LanHash payload,System.Action deliver) =>
            Enqueue(ReserveChannel(s,supported),s,payload,deliver);

#if UNITY_EDITOR
        // RadioChecks injects a callback just to observe delivery order.
        public void Send(Section s,bool supported,System.Action deliver) => Send(s,supported,default,deliver);
#endif

        int ReserveChannel(Section s, bool supported)
        {
            int first = Mathf.Max(now, s.FreeChannel);
            s.FreeChannel = first + 5 - s.Radio;
            return first + Delay(s,camp,supported);
        }

        internal int ReportsSent, FreshArrays, FreshSlots;

        internal void ReportRecovery(Section medic,Person passenger,bool supported)
        {
            int due=ReserveChannel(medic,supported);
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
            if (group.SpareReports.Count==0) return;
            var buffer=group.SpareReports.Pop();
            Debug.Assert(group.Reports!=buffer);
            if (!reportBuffers.TryGetValue(buffer.Length,out var pool)) reportBuffers.Add(buffer.Length,pool=new());
            pool.Push(buffer);
        }

        public void Report(Section s, bool supported)
        {
            var leader=s.Leader;
            int slots=s.Safe || s.Wiped || s.Riding!=null ? 0 : s.People.Length;
            for (int i = 0; i < slots; ++i)
            {
                var person = s.People[i];
                if (person == leader) continue;
                float gap = Mathf.Min(1,Vector2.Distance(person.Position,leader.Position)/50);
                int lag = Mathf.RoundToInt((4+gap*34+person.Strain*11)/(s.Radio+1));
                var entry = Enqueue(now+lag);
                entry.Team = s;
                entry.Slot = i;
                entry.Status = new PersonReport(person,now);
            }
            var group=desk.Units[s.Id];
            var buffers=group.SpareReports;
            if (buffers.Count==0 && reportBuffers.TryGetValue(s.People.Length,out var pool)) buffers=pool;
            ++ReportsSent;
            if (buffers.Count==0) { ++FreshArrays; FreshSlots+=s.People.Length; }
            var packet = new RollCall(s,now,game!=null && game.FieldStation(s),buffers.Count>0 ? buffers.Pop() : null,
                leader.Duty==Duty.Working && game!=null && game.WorkingEngineer(group));
            // The leader reports directly. Preserve that sample locally so a
            // successor's first roll call cannot rewind the previous leader.
            s.LocalReports[packet.LeaderSlot]=packet.People[packet.LeaderSlot];
            Enqueue(ReserveChannel(s,supported)).Packet = packet;
            s.NextReport = now + s.ReportInterval;
        }

        public void Share(Person observer, bool supported)
        {
            if (observer.DirectReport is not { } contact) return;
            bool spotter=observer.Spotter;
            int localDelay=spotter ? 1 : 4 + Mathf.RoundToInt(observer.Fatigue*10) + (2-observer.Team.Radio)*4;
            var entry=Enqueue(now+localDelay);
            entry.Contact=contact;
            entry.Observer=observer;
            entry.Spotter=spotter;
            entry.Supported=supported;
        }

        internal const int VoiceReach=20;

        void Relay(Person observer,Sighting.Snapshot contact,bool spotter,bool supported)
        {
            var s=observer.Team;
            var sighting=contact.Value;
            if (s.Safe || desk.Surrendered(sighting.Key)) return;
            var leader=s.Leader;
            bool reachedLeader=leader==observer && leader.Mobile;
            foreach (var p in s.People)
            {
                if (p==observer || !p.Mobile) continue;
                if (s.Radio<=0 && (p.Position-observer.Position).sqrMagnitude>=VoiceReach*VoiceReach) continue;
                p.Hear(contact);
                if (p==leader) reachedLeader=true;
            }
            if (s.Isolated) return;
            if (spotter || reachedLeader) CreditContact(observer,sighting);
            if (s.Stats.Human && s.Party<0 && observer.Mobile && !observer.Inside &&
                sighting.CloseTo(observer.Position) && desk.IsContact(sighting,now))
                game?.CallAcross(observer,contact);
            // The leader can hear two calls in one tick but remembers only one.
            if (spotter)
                Enqueue(now+Mathf.Max(2,Delay(s,camp,true)/2)).Contact=contact;
            else if (reachedLeader)
                Enqueue(ReserveChannel(s,supported)).Contact=contact;
        }

        internal void ReportDrone(Section team,Sighting sighting,bool supported)
        {
            if (!desk.PendingDroneReports.Add(sighting.Key)) return;
            CreditContact(team.Leader,sighting);
            var entry=Enqueue(ReserveChannel(team,supported));
            entry.Contact=new Sighting.Snapshot(sighting);
            entry.Team=team;
        }

        void DeliverContact(Sighting report,Section drone)
        {
            if (drone!=null)
            {
                desk.PendingDroneReports.Remove(report.Key);
                if (drone.Safe || desk.Surrendered(report.Key)) return;
            }
            desk.Receive(report,now);
            if (drone!=null && (!drone.LastDroneReport.HasValue || report.At>drone.LastDroneReport.Value.At))
                drone.LastDroneReport=report;
        }

        public void Local(Person p,int slot,int serial,System.Action order,Structure post=null,Vector2? point=null)
        {
            int response = 2 + (slot*13+p.Key*7+serial*3)%17;
            var payload=new Skirmish.LanHash(RadioEvent.Local);
            payload.Add(p.Key); payload.Add(slot); payload.Add(serial);
            payload.Add(post?.Id ?? -1); payload.Point(point);
            Enqueue(now+1+response/(p.Team.Radio+1),p.Team,payload,order).Local=(p,serial);
        }
    }
}
