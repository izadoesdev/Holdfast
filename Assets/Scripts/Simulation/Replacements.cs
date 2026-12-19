using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // A retired identity can no longer be a medic's patient.
        internal void EndRecovery() => Helper?.Release();
    }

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
        internal const int ReplacementTicks=6*Production.TicksPerSecond;

        // The drone overlay queries a roster slot, while visible poses carry permanent keys.
        internal int PersonIndex(int key)
        {
            if ((uint)key<people.Count && people[key].Key==key) return key;
            if (key>=FirstReplacement)
                for (int i=0;i<people.Count;i++)
                    if (people[i].Key==key) return i;
            return -1;
        }

        void ServiceTeams(Force f)
        {
            var desk=Desk(f.Side);
            foreach (var s in Teams(f.Side))
            {
                if (!s.Stats.Human)
                {
                    if (s.Leader.Injuries>0) RepairHull(f,s);
                    continue;
                }
                if (s.Party>=0 || s.Stats==Profile.Runner) continue;
                var g=desk.Units[s.Id];
                if (g.Dead==0 && s.ReplacementDue==0) continue;
                int cost=s.Stats.ReplacementCost;
                var vacancy=s.Riding==null && g.Boarding==null && !s.Wiped && !s.Safe && !s.Isolated && f.Personnel>0 && f.Supplies>=cost
                    ? Vacancy(s,g) : null;
                var origin=s.Leader.Inside && s.Garrison!=null ? s.Garrison.Door : s.Position;
                var site=vacancy==null ? null : ServiceSite(f,origin,repair:false);
                var truck=vacancy!=null && site==null ? ServiceTruck(f,origin,repair:false) : null;
                if (site==null && truck==null)
                {
                    s.Replacement=default;
                    s.ReplacementDue=0;
                    continue;
                }
                // The force supplies the recruit, even when a truck meets the team.
                // Keep the original order stamp through stationary order changes.
                if (s.ReplacementDue==0 || s.Replacement.Key!=vacancy.Key)
                {
                    s.Replacement=(site ?? f.Sites[0],vacancy.Key,s.LastOrder);
                    s.ReplacementDue=Ticks+ReplacementTicks;
                }
                if (Ticks<s.ReplacementDue || g.Pending || s.MembersInTransit) continue;
                if (s.Garrison is Structure house && (house.Inside>=house.Capacity ||
                    house.Service is { Type:Works.Outpost } post && (!ServiceOpen(post) || post.Side!=f.Side || PostVacancies(f,post)==0))) continue;
                if (!EntryPoint(f,origin,site?.Position ?? truck.Position,site!=null ? f.ResupplyReach : f.TruckReach,out var at)) continue;

                // Commit only on arrival. The section, its orders, reserve and
                // everyone else's array positions remain unchanged.
                int index=people.IndexOf(vacancy);
                int key=replacementKey;
                string name=Section.Surname(key);
                bool duplicate=false;
                foreach (var p in s.People) duplicate|=p.Name==name;
                foreach (var p in g.Fallen) duplicate|=p.Name==name;
                if (duplicate) name+=" "+(key-FirstReplacement+1);
                var recruit=new Person(name,s,at,key,vacancy.Slot) { LastOrder=s.LastOrder, Experience=0 };
                // Reserve first. Hold alone may route to an outside waiting spot when full.
                if (s.Garrison!=null && (s.Garrison.Reserve(recruit,Map)<0 || !recruit.Hold(Map,s.Garrison,s.LastOrder))) continue;
                vacancy.EndRecovery();
                ++replacementKey;
                replacementSides.Add(f.Side);
                people[index]=recruit;
                s.AdmitRecruit(recruit,Ticks);
                f.Supplies-=cost;
                --f.Personnel;
                desk.LogAt(Ticks,$"{s.Call} / {name} joined at {site?.Name ?? truck?.Call} (-{cost} supplies, -1 personnel)");
            }
        }

        Person Vacancy(Section s,Group g)
        {
            if (s.Work!=null || !s.Leader.Mobile || s.Garrison is { Collapsed:true } or { Contested:true }) return null;
            Person vacancy=null;
            foreach (var p in s.People)
            {
                if (p.Health==Condition.Dead)
                {
                    // The matching roll call records the loss even if the body is inaccessible.
                    ref readonly var report=ref g.Reports[p.Slot];
                    if ((vacancy==null || p.Key==s.Replacement.Key) && report.Key==p.Key &&
                        report.Condition==Condition.Dead) vacancy=p;
                }
                else if (p.TravelPending || p.Inside && p.Building!=s.Garrison ||
                         p.UnderFire(Ticks) || p.Target!=null ||
                         p.Duty is Duty.Assisting or Duty.Carrying or Duty.Working) return null;
            }
            return vacancy;
        }

        // Commanders use the same providers, but must rely on reported stock and positions.
        internal static bool CanService(Works type,bool repair) => repair
            ? type is Works.ForwardBase or Works.Depot
            : type is Works.ForwardBase or Works.Bunkhouse or Works.Outpost;

        internal static bool CanService(Role role,bool repair) =>
            role==Role.Hauler || !repair && role==Role.IFV;

        Site ServiceSite(Force f,Vector2 at,bool repair)
        {
            foreach (var site in f.Sites)
            {
                if (site.Side!=f.Side || !ServiceOpen(site) || DistanceSquared(at,site.Position)>f.ResupplyReach*f.ResupplyReach) continue;
                if (CanService(site.Type,repair) && (site.Type!=Works.Outpost || site.Ammo>0) && !Contested(site)) return site;
            }
            return null;
        }

        Section ServiceTruck(Force f,Vector2 at,bool repair)
        {
            foreach (var driver in vehicles)
            {
                var truck=driver.Team;
                if (truck.Side!=f.Side || !CanService(truck.Role,repair) ||
                    truck.Reserve<=0 || truck.Supply!=null || truck.Isolated || !driver.Mobile ||
                    DistanceSquared(at,driver.Position)>f.TruckReach*f.TruckReach || !Parked(truck) ||
                    driver.Target!=null || driver.UnderFire(Ticks) || Ticks<driver.FireUntil ||
                    Contested(Desk(f.Side),driver.Position,Ticks)) continue;
                return truck;
            }
            return null;
        }

        bool EntryPoint(Force f,Vector2 origin,Vector2 hub,int radius,out Vector2 at)
        {
            for (int i=0;i<48;++i)
            {
                float angle=i*2.39996f;
                at=origin+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(1.6f+i*.09f);
                if (DistanceSquared(at,hub)>radius*radius || f.Inbound.Reserved(at,1) ||
                    !Map.Routes.OpenSegment(origin,at,Travel.Foot)) continue;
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
