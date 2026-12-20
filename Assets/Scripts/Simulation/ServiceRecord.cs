using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        internal const int FieldExperienceLimit=80;

        // Recovery and replacement keep or discard the timer with the person.
        internal int NextFieldExperience { get; private set; }

        internal void FieldExperience(int tick)
        {
            if (tick<NextFieldExperience || Experience>=FieldExperienceLimit || !Mobile ||
                Team.Isolated || Team.Wiped || Team.Party>=0 || Team.Stats==Profile.Runner) return;
            Experience=Mathf.Min(FieldExperienceLimit,Experience+4);
            NextFieldExperience=tick+30*Production.TicksPerSecond;
        }

        internal void ShareExperience(int tick)
        {
            if (!Mobile || Team.People[Slot]!=this) return;
            foreach (var p in Team.People)
                if ((p.Position-Position).sqrMagnitude<Radio.VoiceReach*Radio.VoiceReach)
                    p.FieldExperience(tick);
        }
    }

    internal sealed partial class Radio
    {
        // A fresh call about a new or moving enemy, or one still being engaged.
        // Impacts never award experience or disclose what a blind round hit.
        void CreditContact(Person observer,in Sighting report)
        {
            if (game==null || !game.HostileReport(observer.Team.Side,report,now)) return;
            if (desk.Contacts.TryGetValue(report.Key,out var old) && (old.At>=report.At ||
                observer.Target?.Key!=report.Key && (old.Position-report.Position).sqrMagnitude<4*4)) return;
            observer.ShareExperience(now);
        }
    }

    public sealed partial class Skirmish
    {
        // Check the reporting identity only. Never consult a recipient's live condition or position.
        internal bool HostileReport(int side,in Sighting report,int tick) =>
            report.At<=tick && Desk(side).IsContact(report,tick) &&
            ((uint)report.Key<people.Count || (uint)(report.Key-FirstReplacement)<replacementSides.Count) &&
            ContactSide(report.Key)!=side;

        internal void StepVeterans()
        {
            // Use the plotted round and the firing side's reports before impact.
            foreach (var (index,crew,_) in inbound)
            {
                var round=shells[index];
                if (round.Tick!=Ticks-1 || round.Smoke) continue;
                var at=round.Landing.Ground();
                foreach (var report in Desk(crew.Side).Contacts.Values)
                {
                    if (DistanceSquared(at,report.Position)>MortarAccuracy*MortarAccuracy ||
                        !HostileReport(crew.Side,report,round.Tick)) continue;
                    if (!Near(at,crew.Side,DangerClose)) crew.Leader.ShareExperience(Ticks);
                    break;
                }
            }

            // Sample the work just done on the half-second supply pass.
            if (Ticks%10!=1) return;
            foreach (var teams in rosters)
            foreach (var team in teams)
            {
                if (team.Supply is { Stage:SupplyStage.Unloading, Delivered:>0 } && Ticks<team.TransferUntil)
                    team.Leader.FieldExperience(Ticks);
                if (team.Work?.LastWorkTick!=Ticks-1) continue;
                foreach (var p in team.People)
                    if (p.Duty==Duty.Working) p.FieldExperience(Ticks);
            }
        }
    }

    internal enum Milestone : byte
    {
        None, Joined, Replaced, Working, Aided, Carried, ReceivedAid, Evacuated,
        Wounded, Down, Mobile, Returned, Promoted, Lost, Recovered, Home
    }

    internal readonly struct ServiceEntry
    {
        public readonly int At;
        public readonly Milestone What;
        public readonly string Who;

        public ServiceEntry(int at,Milestone what,string who)
        {
            At=at;
            What=what;
            Who=who;
        }
    }

    // Only the receiving desk knows this history. Three recent events, plus
    // travel between confirmed reports. No live Person, route or clock.
    internal struct ServiceRecord
    {
        internal static int VeteranXP => Profile.Grades[^1].xp;

        public int Key, Through;
        public ServiceEntry Latest, Previous, Earlier;
        public float Metres;
        Vector2 point;
        string name,partner;
        Condition health;
        Duty duty;
        int grade;

        public void Receive(in PersonReport p,int packet,bool home)
        {
            if (name!=null && p.At<Through) return;
            if (name!=null && p.At==Through && p.Key==Key && !home)
            {
                bool final=p.Recovered && Latest.What!=Milestone.Recovered ||
                    p.Condition==Condition.Dead && health!=Condition.Dead;
                if (!final) return;
            }

            int rank=p.GradeIndex;
            if (name==null || Key!=p.Key)
            {
                var former=name;
                this=default;
                Key=p.Key;
                name=p.Name;
                grade=rank;
                // A new member's first local sample can predate the section.
                Note(packet,former==null ? Milestone.Joined : Milestone.Replaced,former);
            }
            else if (health is not (Condition.Unable or Condition.Dead) &&
                duty!=Duty.Evacuated && p.Duty!=Duty.Evacuated)
                Metres+=Vector2.Distance(point,p.Position);

            Through=Mathf.Max(p.At,Latest.At);
            if (rank>grade) Note(Through,Milestone.Promoted,Profile.Grades[rank].name);
            if (health!=p.Condition)
            {
                if (p.Condition==Condition.Dead) Note(Through,Milestone.Lost);
                else if (p.Condition==Condition.Unable) Note(Through,Milestone.Down);
                else if (health==Condition.Unable && p.Condition==Condition.Injured) Note(Through,Milestone.Mobile);
                else if (p.Condition==Condition.Injured) Note(Through,Milestone.Wounded);
                else if (health is Condition.Unable or Condition.Injured) Note(Through,Milestone.Returned);
            }
            if (duty!=Duty.Working && p.Duty==Duty.Working) Note(Through,Milestone.Working);
            bool newPartner=partner!=p.CarePartner;
            if (p.CarePartner!=null && (newPartner || duty!=p.Duty))
            {
                if (p.Duty==Duty.Carrying) Note(Through,Milestone.Carried,p.CarePartner);
                else if (p.Duty==Duty.Assisting) Note(Through,Milestone.Aided,p.CarePartner);
                else if (p.Duty==Duty.Evacuated) Note(Through,Milestone.Evacuated,p.CarePartner);
                else if (newPartner) Note(Through,Milestone.ReceivedAid,p.CarePartner);
            }
            if (p.Recovered && Latest.What!=Milestone.Recovered) Note(Through,Milestone.Recovered);
            if (home && p.Condition!=Condition.Dead) Note(packet,Milestone.Home);
            point=p.Position;
            duty=p.Duty;
            partner=p.CarePartner;
            health=p.Condition;
            grade=rank;
        }

        void Note(int at,Milestone what,string who=null)
        {
            Earlier=Previous;
            Previous=Latest;
            Latest=new ServiceEntry(at,what,who);
        }
    }
}
