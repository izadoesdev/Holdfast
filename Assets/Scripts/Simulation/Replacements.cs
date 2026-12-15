using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        internal Site ReplacementBase;
        internal int ReplacementDue;
    }

    public sealed partial class Skirmish
    {
        // Ordinary musters use the world list index. Keep replacement identities
        // in a separate range so later musters can't reuse a fallen person's key.
        const int FirstReplacement=1_000_000;
        int replacementKey=FirstReplacement;
        internal const int ReplacementTicks=200;

        void Replacements(Force f)
        {
            var desk=Desk(f.Side);
            int radius=20+f.Bonus(Tech.Reception);
            foreach (var s in Teams(f.Side))
            {
                if (!s.Stats.Human || s.Party>=0 || s.Wiped || s.Safe || s.Isolated) continue;
                var g=desk.Units[s.Id];
                int cost=(s.Stats.Cost+s.Stats.Members-1)/s.Stats.Members;
                if (f.Learned(Tech.Cadre)) cost=Mathf.RoundToInt(cost*(100-f.Bonus(Tech.Cadre))/100f);
                var vacancy=g.Dead>0 && !g.Pending && f.Personnel>0 && f.Supplies>=cost
                    ? Vacancy(s,g) : null;
                var site=vacancy==null ? null : ReplacementSite(f,s,radius);
                if (site!=s.ReplacementBase)
                {
                    s.ReplacementBase=site;
                    s.ReplacementDue=site==null ? 0 : Ticks+(f.Learned(Tech.Replacements) ? ReplacementTicks/2 : ReplacementTicks);
                }
                if (site==null || Ticks<s.ReplacementDue || !EntryPoint(f,s,site,radius,out var at)) continue;

                // Commit only on arrival. The section, its orders, reserve and
                // everyone else's array positions remain unchanged.
                int index=people.IndexOf(vacancy);
                int key=replacementKey++;
                string name=Section.Surname(key);
                bool duplicate=false;
                foreach (var p in s.People) duplicate|=p.Name==name;
                foreach (var p in g.Fallen) duplicate|=p.Name==name;
                if (duplicate) name+=" "+(key-FirstReplacement+1);
                var recruit=new Person(name,s,at,key,vacancy.Slot)
                {
                    Experience=f.Bonus(Tech.ReliefTraining), LastOrder=s.LastOrder
                };
                people[index]=s.People[recruit.Slot]=recruit;
                s.LocalReports[recruit.Slot]=new PersonReport(recruit,Ticks);
                s.NextReport=Ticks+1;
                s.ReplacementBase=null;
                s.ReplacementDue=0;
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
                    if (vacancy==null && p.Recovered && p.Helper==null && report.Key==p.Key &&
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
                if (site.Side!=f.Side || site.Type!=Works.ForwardBase || site.Lost || site.Capture>0 ||
                    (site!=f.Sites[0] && (f.Sites[0].Lost || site.Run?.Linked!=true))) continue;
                bool safe=true;
                foreach (var p in s.People)
                    if (p.Health!=Condition.Dead && DistanceSquared(p.Position,site.Position)>radius*radius)
                    { safe=false; break; }
                if (!safe) continue;
                foreach (var p in people)
                    if (p.Team.Side!=f.Side && p.Mobile && !p.Team.Isolated &&
                        DistanceSquared(p.Position,site.Position)<32*32) { safe=false; break; }
                if (safe) return site;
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
