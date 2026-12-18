using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        internal (Site Base,int Key,int Order) Replacement;
        internal int ReplacementDue;
        internal Person ActingLeader { get; private set; }
        internal int HandoverTicks { get; private set; }

        internal void AdmitRecruit(Person recruit,int tick)
        {
            // A lower slot normally takes command. Keep the survivor's position
            // and radio role until the two can meet during a quiet stop.
            var leader=Leader;
            if (recruit.Slot<leader.Slot)
            {
                ActingLeader=leader;
                HandoverTicks=0;
            }
            People[recruit.Slot]=recruit;
            LocalReports[recruit.Slot]=new PersonReport(recruit,tick);
            NextReport=tick+1;
            Replacement=default;
            ReplacementDue=0;
        }

        internal void ReviewHandover(int tick,bool quiet)
        {
            if (ActingLeader==null) return;
            var next=FirstMobile;
            if (ActingLeader.Mobile && ActingLeader!=next)
            {
                if (!quiet || (next.Position-ActingLeader.Position).sqrMagnitude>=4*4)
                {
                    HandoverTicks=0;
                    return;
                }
                if (++HandoverTicks<2*Production.TicksPerSecond) return;
            }
            ActingLeader=null;
            HandoverTicks=0;
            NextReport=tick;
        }
    }

    public sealed partial class Skirmish
    {
        // Ordinary musters use the world list index. Keep replacement identities
        // in a separate range so later musters can't reuse a fallen person's key.
        const int FirstReplacement=1_000_000;
        int replacementKey=FirstReplacement;
        readonly System.Collections.Generic.List<int> replacementSides=new();

        // Names and uniforms keep their original army even after a slot is refilled.
        internal int ContactSide(int key)
        {
            if ((uint)key<people.Count) return people[key].Team.Side;
            int recruit=key-FirstReplacement;
            return (uint)recruit<replacementSides.Count ? replacementSides[recruit] : Opposing(Viewer);
        }
        internal const int ReplacementTicks=200;

        // The drone overlay queries a roster slot, while visible poses carry permanent keys.
        internal int PersonIndex(int key)
        {
            if ((uint)key<people.Count && people[key].Key==key) return key;
            if (key>=FirstReplacement)
                for (int i=0;i<people.Count;i++)
                    if (people[i].Key==key) return i;
            return -1;
        }

        void Replacements(Force f)
        {
            var desk=Desk(f.Side);
            const int radius=20;
            foreach (var s in Teams(f.Side))
            {
                if (!s.Stats.Human || s.Party>=0 || s.Stats==Profile.Runner) continue;
                var g=desk.Units[s.Id];
                int cost=s.Stats.ReplacementCost;
                var vacancy=s.Riding==null && g.Boarding==null && !s.Wiped && !s.Safe && !s.Isolated && g.Dead>0 && !g.Pending && f.Personnel>0 && f.Supplies>=cost
                    ? Vacancy(s,g) : null;
                var site=vacancy==null ? null : ReplacementSite(f,s,radius);
                // A different vacancy or accepted order cannot inherit time
                // spent assembling an earlier replacement at the same FOB.
                var muster=site==null ? default : (site,vacancy.Key,s.LastOrder);
                if (muster!=s.Replacement)
                {
                    s.Replacement=muster;
                    s.ReplacementDue=site==null ? 0 : Ticks+ReplacementTicks;
                }
                if (site==null || Ticks<s.ReplacementDue || !EntryPoint(f,s,site,radius,out var at)) continue;

                // Commit only on arrival. The section, its orders, reserve and
                // everyone else's array positions remain unchanged.
                int index=people.IndexOf(vacancy);
                int key=replacementKey++;
                replacementSides.Add(f.Side);
                string name=Section.Surname(key);
                bool duplicate=false;
                foreach (var p in s.People) duplicate|=p.Name==name;
                foreach (var p in g.Fallen) duplicate|=p.Name==name;
                if (duplicate) name+=" "+(key-FirstReplacement+1);
                var recruit=new Person(name,s,at,key,vacancy.Slot) { LastOrder=s.LastOrder, Experience=0 };
                people[index]=recruit;
                s.AdmitRecruit(recruit,Ticks);
                f.Supplies-=cost;
                --f.Personnel;
                desk.LogAt(Ticks,$"{s.Call} / {name} joined at {site.Name} (-{cost} supplies, -1 personnel)");
            }
        }

        Person Vacancy(Section s,Group g)
        {
            if (s.Work!=null || s.Garrison!=null || !s.Leader.Mobile) return null;
            Person vacancy=null;
            foreach (var p in s.People)
            {
                if (p.Health==Condition.Dead)
                {
                    // Wait for recovery AND its radio confirmation, so even a
                    // delayed roll call records the loss before we fill the slot.
                    ref readonly var report=ref g.Reports[p.Slot];
                    if ((vacancy==null || p.Key==s.Replacement.Key) && p.Recovered && p.Helper==null && report.Key==p.Key &&
                        report.Condition==Condition.Dead && report.Recovered) vacancy=p;
                }
                else if (!p.HasTeamOrder || p.TravelPending || p.Inside || p.UnderFire(Ticks) || p.HasNews(Ticks) ||
                         p.Duty is Duty.Assisting or Duty.Carrying or Duty.Working) return null;
            }
            return vacancy;
        }

        Site ReplacementSite(Force f,Section s,int radius)
        {
            foreach (var site in f.Sites)
            {
                if (site.Side!=f.Side || site.Type!=Works.ForwardBase || site.Lost || Contested(site) ||
                    (site!=f.Sites[0] && (f.Sites[0].Lost || site.Run?.Linked!=true))) continue;
                bool assembled=true;
                foreach (var p in s.People)
                    if (p.Health!=Condition.Dead && DistanceSquared(p.Position,site.Position)>radius*radius)
                    { assembled=false; break; }
                if (assembled) return site;
            }
            return null;
        }

        bool EntryPoint(Force f,Section s,Site site,int radius,out Vector2 at)
        {
            for (int i=0;i<48;++i)
            {
                float angle=i*2.39996f;
                at=s.Position+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(1.6f+i*.09f);
                if (DistanceSquared(at,site.Position)>radius*radius || f.Inbound.Reserved(at,1) ||
                    !Map.Routes.OpenSegment(s.Position,at,Travel.Foot)) continue;
                bool clear=true;
                foreach (var p in people)
                    if (!p.Recovered && !p.Team.Safe && (p.Team.Stats.Human || p.Mobile) &&
                        DistanceSquared(p.Position,at)<(p.Team.Stats.Human?1:9))
                    { clear=false; break; }
                if (clear) return true;
            }
            at=default;
            return false;
        }
    }
}
