using UnityEngine;

namespace Siltline
{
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

            if (name==null || Key!=p.Key)
            {
                var former=name;
                this=default;
                Key=p.Key;
                name=p.Name;
                grade=p.GradeIndex;
                // Newly mustered members can still have a tick-zero local
                // sample. Never backdate service to before their section.
                Note(packet,former==null ? Milestone.Joined : Milestone.Replaced,former);
            }
            else if (health is not (Condition.Unable or Condition.Dead) &&
                duty!=Duty.Evacuated && p.Duty!=Duty.Evacuated)
                Metres+=Vector2.Distance(point,p.Position);

            Through=Mathf.Max(p.At,Latest.At);
            bool newPartner=partner!=p.CarePartner;
            int rank=p.GradeIndex;
            if (rank>grade) Note(Through,Milestone.Promoted,p.Grade);
            if (health!=p.Condition)
            {
                if (p.Condition==Condition.Dead) Note(Through,Milestone.Lost);
                else if (p.Condition==Condition.Unable) Note(Through,Milestone.Down);
                else if (health==Condition.Unable && p.Condition==Condition.Injured) Note(Through,Milestone.Mobile);
                else if (p.Condition==Condition.Injured) Note(Through,Milestone.Wounded);
                else if (health is Condition.Unable or Condition.Injured) Note(Through,Milestone.Returned);
            }
            if (duty!=Duty.Working && p.Duty==Duty.Working) Note(Through,Milestone.Working);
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
