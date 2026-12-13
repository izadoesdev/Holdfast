using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public readonly struct Dispatch
    {
        public readonly int At;
        public readonly string Text;
        public readonly bool Urgent;

        public Dispatch(int tick, string text, bool urgent)
        {
            At = tick;
            Text = text;
            Urgent = urgent;
        }
    }

    public sealed class CommandPost
    {
        public const int Expiry = 740;
        public readonly List<Group> Units = new List<Group>();
        internal readonly Dictionary<int,Vector2> KnownBases=new();
        readonly Dictionary<int,int> siteUpdates=new();
        internal bool ReviewPending;

        internal void BaseReport(int index,Vector2 location,bool occupied,int observed)
        {
            if (siteUpdates.TryGetValue(index,out int previous) && previous>=observed) return;
            siteUpdates[index]=observed;
            bool known=KnownBases.TryGetValue(index,out var old);
            if (known!=occupied || occupied && old!=location) ReviewPending=true;
            if (occupied) KnownBases[index]=location;
            else KnownBases.Remove(index);
        }
        public int Fatalities { get; private set; }
        public readonly List<Dispatch> Log = new List<Dispatch>();
        public readonly Dictionary<int, Sighting> Contacts = new Dictionary<int, Sighting>();
        readonly List<int> expired = new List<int>();
        readonly Dictionary<string, int> lastCall = new Dictionary<string, int>();

        internal void LogAt(int tick, string text, bool urgent = false)
        {
            Log.Insert(0, new Dispatch(tick, text, urgent));
            if (Log.Count > 24) Log.RemoveAt(24);
        }

        internal void Register(Section s,int rosterNumber=0)
        {
            Units.Add(new Group(s.Id,s.Call,s.Role,s.Party,rosterNumber));
        }

        internal void Receive(Sighting report, int now)
        {
            if (now - report.At >= Expiry) return;
            if (Contacts.TryGetValue(report.Key, out var old) && old.At >= report.At) return;
            // Freshness itself affects which contact the commander prioritises.
            ReviewPending=true;
            Contacts[report.Key] = report;
            if (!lastCall.TryGetValue(report.Source, out int time) || now-time >= 300)
            {
                string type = Profile.Roster[(int)report.Shape].Travel switch
                {
                    Travel.Foot => "Movement", Travel.Wheel => "Vehicle", _ => "Aircraft"
                };
                LogAt(now, $"{report.Source} / {type}, {Age(now-report.At)} ago", true);
                lastCall[report.Source] = now;
            }
        }

        internal void Expire(int now)
        {
            expired.Clear();
            foreach (var pair in Contacts)
                if (now - pair.Value.At >= Expiry) expired.Add(pair.Key);
            foreach (int key in expired) Contacts.Remove(key);
        }

        public static string Age(int ticks) => Mathf.Max(1, Mathf.RoundToInt(ticks * Skirmish.Step))+"s";

        internal void Receive(RollCall report, int now)
        {
            Group g = Units[report.Id];
            // An ordinary roll call and the final arrival can share a tick.
            // A slower routine packet must never undo a confirmed homecoming.
            if (g.Safe || report.At < g.ReportedAt || report.Number < g.Acknowledged) return;
            if (report.At==g.ReportedAt && report.Number==g.Acknowledged && !report.Safe) return;
            bool first = g.ReportedAt < 0;
            // A heartbeat still refreshes the map, but doesn't require a decision.
            ReviewPending |= first || report.At-g.ReportedAt>=240 || report.Number!=g.Acknowledged ||
                report.AtPoint!=g.Position || report.Present!=g.Present || report.Wounded!=g.Wounded ||
                report.Dead!=g.Dead || report.Contact!=g.Contact || report.Moving!=g.EnRoute ||
                report.Safe || report.Working!=g.Busy || report.Paused!=g.WorkPaused ||
                report.Response!=g.Feedback || report.Garrison!=g.Garrison || report.Held!=g.Held ||
                report.Number>=g.Issued && report.Destination!=g.Destination;
            if (report.Number > g.Acknowledged && report.Number == g.Issued)
                LogAt(now, $"{g.Call} / {report.Response ?? "Copy"}");
            if (report.Wounded > g.Wounded && !first)
                LogAt(now, $"{g.Call} / {report.Wounded} need assistance", true);
            if (g.People != null)
                for (int i=0; i<report.People.Length; ++i)
                {
                    var member=report.People[i];
                    var prior=g.People[i];
                    if (member.Key!=prior.Key || member.Condition!=prior.Condition || member.Duty!=prior.Duty ||
                        member.Recovered!=prior.Recovered || member.Ammo!=prior.Ammo || member.Reserve!=prior.Reserve)
                        ReviewPending=true;
                    if (member.Condition==Condition.Dead && (g.Stats.Human
                        ? g.RecordDeath(member) : g.People[i].Condition!=Condition.Dead))
                    {
                        if (g.Stats.Human) ++Fatalities;
                        LogAt(now,g.Stats.Human?$"{g.Call} / {report.People[i].Name} killed":g.Call+" destroyed",true);
                    }
                    if (report.People[i].Condition == Condition.Unable && g.People[i].Condition != Condition.Unable)
                        LogAt(now, $"{g.Call} / {report.People[i].Name} cannot walk",true);
                }
            if (report.Safe && !g.Safe) LogAt(now, $"{g.Call} / All personnel home");
            if (first && g.Party >= 0) LogAt(now, $"{g.Call} / Contact restored", true);
            g.People = report.People;
            g.Position = report.AtPoint;
            g.Present = report.Present;
            g.ReportedAt = report.At;
            g.ReceivedAt = now;
            g.LinkSeconds = (now-report.At)*Skirmish.Step;
            g.Wounded = report.Wounded;
            g.Dead=report.Dead;
            if (g.LostAt<0 && g.Dead==g.People.Length) g.LostAt=now;
            g.Contact = report.Contact;
            g.EnRoute = report.Moving;
            g.Acknowledged = report.Number;
            g.Safe = report.Safe;
            g.Busy = report.Working;
            g.WorkPaused=report.Paused;
            g.Feedback = report.Response;
            g.Garrison = report.Garrison;
            g.Held = report.Held;
            g.GarrisonName = report.GarrisonName;
            if (!g.Pending) g.Destination = report.Destination;
        }
    }

    internal readonly struct RollCall
    {
        public readonly int Id, Number, At, Wounded, Present, Garrison, Held, Dead;
        public readonly bool Safe, Contact, Moving, Working, Paused;
        public readonly Vector2 AtPoint, Destination;
        public readonly string Response, GarrisonName;
        public readonly PersonReport[] People;

        public RollCall(Section s, int tick)
        {
            At = tick;
            Id = s.Id;
            AtPoint = s.Position;
            Number = s.LastOrder;
            Safe = s.Safe;
            Destination = s.Destination;
            Working = s.Work != null;
            Paused=Working && s.Work.ResumeAt>tick;
            Response = s.Response;
            People = new PersonReport[s.People.Length];
            GarrisonName = null;
            foreach (var p in s.People)
                if (p.Inside) { GarrisonName = p.Building.Name; break; }
            Wounded = Present = Held = Dead = 0;
            Contact = Moving = false;
            Garrison = -1;
            for (int i = 0; i < People.Length; ++i)
            {
                var p = s.People[i] == s.Leader || s.Safe || s.Wiped ? new PersonReport(s.People[i],tick) : s.LocalReports[i];
                People[i] = p;
                if (p.Condition==Condition.Dead) ++Dead;
                else if (p.Condition != Condition.Unable) ++Present;
                if (p.Condition == Condition.Injured || p.Condition == Condition.Unable) ++Wounded;
                if (s.Party >= 0 && (p.Position-Destination).sqrMagnitude > (AtPoint-Destination).sqrMagnitude)
                    AtPoint = p.Position;
                if ((p.SawAt >= 0 && tick-p.SawAt < 85) || (p.HeardAt >= 0 && tick-p.HeardAt < 85)) Contact = true;
                if (p.Duty == Duty.Moving || p.Duty == Duty.Returning || p.Duty == Duty.SeekingShelter) Moving = true;
                if (p.Building >= 0 && (Garrison < 0 || Garrison == p.Building))
                {
                    Garrison = p.Building;
                    ++Held;
                }
            }
        }
    }

    // The two sides never share a queue. Only immutable observations travel upstream.
    internal sealed class Radio
    {
        // A message on the air: an action to run on arrival, or (with no action) a
        // member's status for the section's own picture of itself.
        readonly struct Message
        {
            public readonly int Due, Slot;
            public readonly System.Action Deliver;
            public readonly Section Team;
            public readonly PersonReport Status;

            public Message(int due, System.Action deliver)
            {
                Due = due; Deliver = deliver; Team = null; Slot = 0; Status = default;
            }

            public Message(int due, Section team, int slot, PersonReport status)
            {
                Due = due; Deliver = null; Team = team; Slot = slot; Status = status;
            }
        }

        readonly List<Message> messages = new List<Message>(256), arrived = new List<Message>(64);
        readonly CommandPost desk;
        readonly Vector2 camp;
        int now;

        // Messages still on the air, for the checks' growth bounds.
        internal int Backlog => messages.Count;

        public Radio(CommandPost desk, Vector2 camp)
        {
            this.desk = desk;
            this.camp = camp;
        }

        // Everything due arrives, latest sent first as before; the rest keep
        // their order. One pass, no shifting the queue for each arrival.
        public void Advance(int tick)
        {
            now = tick;
            arrived.Clear();
            int kept = 0;
            for (int i = 0; i < messages.Count; ++i)
            {
                var entry = messages[i];
                if (entry.Due > now) messages[kept++] = entry;
                else arrived.Add(entry);
            }
            messages.RemoveRange(kept,messages.Count-kept);
            for (int i = arrived.Count-1; i >= 0; --i)
            {
                var entry = arrived[i];
                if (entry.Deliver != null) entry.Deliver();
                else if (entry.Status.Key==entry.Team.People[entry.Slot].Key &&
                         entry.Status.At >= entry.Team.LocalReports[entry.Slot].At)
                    entry.Team.LocalReports[entry.Slot] = entry.Status;
            }
            if (tick % 10 == 0) desk.Expire(now);
        }

        public static int Delay(Section s, Vector2 camp, bool supported)
        {
            var operatorState = s.Leader;
            float load = operatorState.Strain + operatorState.Fatigue*.72f;
            if (operatorState.Health == Condition.Injured) load += .8f;
            float separation = Mathf.Min(1, Vector2.Distance(camp, s.Position)/191);
            float equipment = s.Radio == 2 ? .34f : s.Radio == 1 ? .65f : 1;
            float service = supported ? .61f : 1;
            const float distance = 48;
            return Mathf.Max(2, Mathf.RoundToInt((4 + distance*separation + 24*load)*equipment*service));
        }

        public void Send(Section s, bool supported, System.Action deliver)
        {
            int first = Mathf.Max(now, s.FreeChannel);
            s.FreeChannel = first + 5 - s.Radio;
            messages.Add(new Message(first + Delay(s,camp,supported), deliver));
        }

        public void Report(Section s, bool supported)
        {
            for (int i = 0; i < s.People.Length; ++i)
            {
                var person = s.People[i];
                if (person == s.Leader || s.Safe || s.Wiped) continue;
                float gap = Mathf.Min(1,Vector2.Distance(person.Position,s.Position)/50);
                int lag = Mathf.RoundToInt((4+gap*34+person.Strain*11)/(s.Radio+1));
                messages.Add(new Message(now+lag,s,i,new PersonReport(person,now)));
            }
            var packet = new RollCall(s,now);
            Send(s,supported,() => desk.Receive(packet,now));
            s.NextReport = now + (s.Stats.Travel == Travel.Air ? 9 : 16) - s.Radio*2;
        }

        public void Share(Person observer, Sighting sighting, bool supported)
        {
            var s = observer.Team;
            int localDelay = 4 + Mathf.RoundToInt(observer.Fatigue*10) + (2-s.Radio)*4;
            messages.Add(new Message(now + localDelay, () =>
            {
                foreach (var p in s.People)
                {
                    if (p == observer || !p.Mobile) continue;
                    if (s.Radio > 0 || (p.Position-observer.Position).sqrMagnitude < 20*20)
                        p.Hear(sighting);
                }
                if (!s.Isolated && (s.Leader == observer ||
                    (s.Leader.Heard?.Key == sighting.Key && s.Leader.Heard?.At == sighting.At)))
                    Send(s,supported,() => desk.Receive(sighting,now));
            }));
        }

        public void Local(Person p, int slot, int serial, System.Action order)
        {
            int response = 2 + (slot*13+p.Key*7+serial*3)%17;
            messages.Add(new Message(now+1+response/(p.Team.Radio+1), () =>
            {
                if (p.Team.LastOrder == serial) order();
            }));
        }
    }
}
