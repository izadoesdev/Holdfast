using System.Collections.Generic;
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
        // Whose place the next recruit takes, and when. Zero while nobody is due.
        internal int VacancyKey, ReplacementDue, RecruitKey;
        internal Vector2 Meeting, ArrivalFacing;
        [LanLocal("Friendly approach to the agreed meeting point before admission")]
        internal RecruitWalk Arrival;

        internal void CancelRecruit()
        {
            VacancyKey=ReplacementDue=0;
            Meeting=ArrivalFacing=default;
            Arrival=null;
        }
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
            RecruitKey=0;
            CancelRecruit();
        }

        // The next man who is fit takes over from a wounded leader, until the two meet again in quiet.
        internal void HandOver()
        {
            if (Leader.Health!=Condition.Injured) return;
            foreach (var p in People)
            {
                if (!p.Mobile || p.Health==Condition.Injured) continue;
                ActingLeader=p;
                HandoverTicks=0;
                return;
            }
        }

        internal void ReviewHandover(int tick,bool quiet)
        {
            if (ActingLeader==null) return;
            var next=FirstMobile;
            bool fallen=!ActingLeader.Mobile;
            if (!fallen && ActingLeader!=next)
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
            // He fell in the attack. The wounded are still behind, so the next fit man takes over.
            if (fallen && Accepted.Approach) HandOver();
        }
    }

    // The reserve is still at the post's disposal until the section signs for him.
    // Keep the approach out of People, targeting and the radio roll until then.
    internal sealed class RecruitWalk
    {
        internal readonly int Slot;
        internal readonly Motion Marcher;
        readonly List<Vector2> path;
        readonly int start;
        readonly float speed;

        internal RecruitWalk(Person man,List<Vector2> path,int start,int due,float distance)
        {
            Slot=man.Slot;
            Marcher=new Motion(man,1,start,forView:true,friendly:true);
            this.path=path;
            this.start=start;
            speed=distance/((due-start)*Skirmish.Step);
        }

        internal Motion At(int tick,float fraction)
        {
            float distance=Mathf.Max(0,tick-start-1+fraction)*Skirmish.Step*speed;
            for (int i=1;i<path.Count;i++)
            {
                Vector2 leg=path[i]-path[i-1];
                float length=leg.magnitude;
                if (distance<length)
                {
                    Vector2 facing=leg/length;
                    // Look through a corner as it comes within one body width.
                    if (i+1<path.Count && length-distance<Skirmish.BodyGap)
                        facing=Vector2.Lerp((path[i+1]-path[i]).normalized,facing,(length-distance)/Skirmish.BodyGap).normalized;
                    return new Motion(Marcher,path[i-1]+leg*(distance/length),facing,speed);
                }
                distance-=length;
            }
            return Marcher;
        }
    }

    public sealed partial class Skirmish
    {
        // Ordinary musters use the world list index. Keep replacement identities
        // in a separate range so later musters can't reuse a fallen person's key.
        const int FirstReplacement=1_000_000;
        readonly List<int> replacementSlots=new();
        int replacementKey => FirstReplacement+replacementSlots.Count;

        // A slot stays with its section through every replacement.
        internal int RosterSlot(int key)
        {
            int recruit=key-FirstReplacement;
            return (uint)recruit<replacementSlots.Count ? replacementSlots[recruit] : key;
        }

        // A report keeps its original owner after a slot is refilled. Synthetic reports have none.
        internal int ContactSide(int key) => ContactUnit(key).side;
        internal (int side,int unit) ContactUnit(int key)
        {
            int slot=RosterSlot(key);
            if ((uint)slot>=people.Count) return (0,-1);
            var team=people[slot].Team;
            return (team.Side,team.Id);
        }
        internal const int ReplacementTicks=6*Production.TicksPerSecond;

        // The drone overlay queries a roster slot, while visible poses carry permanent keys.
        internal int PersonIndex(int key)
        {
            int slot=RosterSlot(key);
            return (uint)slot<people.Count && people[slot].Key==key ? slot : -1;
        }

        void ServiceTeams(Force f)
        {
            var desk=Desk(f.Side);
            foreach (var s in Teams(f.Side))
            {
                if (!s.Stats.Human)
                {
                    if (s.Leader.RepairPoints>0) RepairHull(f,s);
                    continue;
                }
                if (s.Party>=0 || s.Stats.Unarmed) continue;
                var g=desk.Units[s.Id];
                if (g.Dead==0 && s.ReplacementDue==0) continue;
                int cost=s.Stats.ReplacementCostFor(f.Faction);
                var vacancy=Vacancy(f,s,g,cost,out _);
                var origin=MusterFrom(s);
                var site=vacancy==null ? null : ServiceSite(f,origin,repair:false);
                var truck=vacancy!=null && site==null ? ServiceTruck(f,origin,repair:false) : null;
                if (site==null && truck==null)
                {
                    s.CancelRecruit();
                    continue;
                }
                Vector2 hub=site?.Position ?? truck.Position;
                int radius=site!=null ? f.ResupplyReach : f.TruckReach;
                int replacement=g.Fallen.Count+1;
                if (s.ReplacementDue==0 || s.VacancyKey!=vacancy.Key)
                {
                    s.CancelRecruit();
                    var path=new List<Vector2>();
                    if (!MarchFromPost(f,s,origin,site,truck,path,out float outside)) continue;
                    var meeting=path[^1];
                    // Keep the ticket across interruptions. A second squad may muster in parallel.
                    if (s.RecruitKey==0)
                    {
                        s.RecruitKey=replacementKey;
                        replacementSlots.Add(RosterSlot(vacancy.Key));
                    }
                    s.Meeting=meeting;
                    s.VacancyKey=vacancy.Key;
                    s.ArrivalFacing=(meeting-path[^2]).normalized;
                    var man=new Person("",s,meeting,s.RecruitKey,vacancy.Slot,replacement) { Facing=s.ArrivalFacing };
                    // Budget a walk inside the post and a relief run outside it.
                    float length=Assignment.PathLength(path);
                    float travel=Laws.WalkTime(man.FreePace,length-outside)+outside/man.ReliefPace(Condition.Fit,0);
                    int intervals=Mathf.CeilToInt(travel/(ServiceInterval*Step));
                    s.ReplacementDue=Ticks+Mathf.Max(ReplacementTicks,intervals*ServiceInterval);
                    s.Arrival=new RecruitWalk(man,path,Ticks,s.ReplacementDue,length);
                }
                // Whoever joins while an order is on the air would miss it.
                if (Ticks<s.ReplacementDue || g.Pending) continue;
                if (s.Garrison is Structure house && (house.Inside>=house.Capacity ||
                    house.Service is { Plan: { Ring:true } } post && (!ServiceOpen(post) || post.Side!=f.Side || PostVacancies(f,post)==0))) continue;
                var at=s.Meeting;
                if (!ClearMeeting(f,origin,at,hub,radius))
                {
                    s.CancelRecruit();
                    continue;
                }

                // Commit only on arrival. The section, its orders, reserve and
                // everyone else's array positions remain unchanged.
                var veteran=f.ReturnedCrew.Count>0 ? f.ReturnedCrew[0] : null;
                string name=veteran?.Name ?? Section.Surname(f.Faction,vacancy.ScanTurn+replacement*s.People.Length);
                bool duplicate=false;
                foreach (var p in s.People) duplicate|=p.Name==name;
                foreach (var p in g.Fallen) duplicate|=p.MusterName==name;
                if (duplicate) name+=" "+replacement;
                var recruit=new Person(name,s,at,s.RecruitKey,vacancy.Slot,replacement) { LastOrder=s.LastOrder,
                    Facing=s.ArrivalFacing, Experience=veteran?.Experience ?? 0 };
                // Reserve first. Hold alone may route to an outside waiting spot when full.
                if (s.Garrison!=null && (s.Garrison.Reserve(recruit,Map)<0 || !recruit.Hold(Map,s.Garrison,s.LastOrder))) continue;
                if (veteran!=null) f.TakeCrew(recruit.Key);
                vacancy.EndRecovery();
                int index=RosterSlot(vacancy.Key);
                var fallen=new Motion(vacancy,1,Ticks,forView:true,friendly:true);
                if (!fallen.Recovered && !fallen.Aboard) desk.LeftBehind.Add((g,vacancy.Slot,vacancy.Key,fallen));
                replacementSlots[s.RecruitKey-FirstReplacement]=index;
                people[index]=recruit;
                s.AdmitRecruit(recruit,Ticks);
                f.Supplies-=cost;
                --f.Personnel;
                desk.LogAt(Ticks,DeskUpdate.Info,$"{s.Call} / {name} joined at {site?.Name ?? truck?.Call} (-{cost} supplies, -1 person)",unit:s.Id);
            }
        }

        static Vector2 MusterFrom(Section s) => s.Leader.Inside && s.Garrison!=null ? s.Garrison.Door : s.Position;

        const string ShortOfSupplies="Replacement waits for supplies";

        // For the card: what keeps a reported loss from being replaced. Read only, worked out when asked.
        internal string ReplacementWaits(Group g)
        {
            var s=Team(g);
            if (!g.Stats.Human || g.Dead==0 || s.Party>=0 || g.Stats.Unarmed) return null;
            var f=s.Company;
            int cost=s.Stats.ReplacementCostFor(f.Faction);
            // The price is put in here, so that the half-second review writes no text.
            if (Vacancy(f,s,g,cost,out var held)==null)
                return held==ShortOfSupplies ? $"Replacement waits for {cost} supplies" : held;
            if (s.ReplacementDue>0)
                return Ticks<s.ReplacementDue ? "Replacement on the way" :
                    g.Pending ? "Replacement waits for the order to get through" : "Replacement waits for room inside";
            var origin=MusterFrom(s);
            return ServiceSite(f,origin,repair:false)==null && ServiceTruck(f,origin,repair:false)==null ?
                "Replacement: stop by a base or supply truck" : "No clear way in for a replacement";
        }

        // Recruits come to where the squad has stopped, out of the fight. What one of the others is still busy with holds
        // nobody up.
        Person Vacancy(Force f,Section s,Group g,int cost,out string held)
        {
            held=null;
            if (s.Wiped || s.Safe) return null;
            held=s.Riding!=null || g.Boarding!=null ? "Replacement waits until they dismount" :
                s.Isolated ? "No replacement can reach them" :
                f.Personnel<=0 ? "Replacement waits for a free person" :
                f.Supplies<cost ? ShortOfSupplies :
                !s.Leader.Mobile ? "Replacement waits until the squad gets aid" :
                s.Leader.TravelPending || s.Leader.Inside && s.Leader.Building!=s.Garrison ? "Replacement waits until they stop" :
                s.Garrison is { Holdable:false } or { Contested:true } ? "Replacement waits until the house is secure" : null;
            if (held!=null) return null;
            Person vacancy=null;
            foreach (var p in s.People)
            {
                if (p.Health==Condition.Dead)
                {
                    // The matching roll call records the loss even if the body is inaccessible.
                    ref readonly var report=ref g.Reports[p.Slot];
                    if ((vacancy==null || p.Key==s.VacancyKey) && report.Key==p.Key &&
                        report.Condition==Condition.Dead) vacancy=p;
                }
                else if (p.UnderFire(Ticks) || p.Target!=null)
                {
                    held="Replacement waits for the fighting to stop";
                    return null;
                }
            }
            return vacancy;
        }

        internal static bool CanService(Role role,bool repair) =>
            role==Role.Hauler || !repair && role==Role.IFV;

        Site ServiceSite(Force f,Vector2 at,bool repair)
        {
            foreach (var site in f.Sites)
            {
                if (DistanceSquared(at,site.Position)<=f.ResupplyReach*f.ResupplyReach && Serves(f,site,repair)) return site;
            }
            return null;
        }

        bool Serves(Force f,Site site,bool repair) => site.Side==f.Side && ServiceOpen(site) && site.Plan.Serves(repair) &&
            (!site.Plan.Ring || site.Ammo>0) && !Contested(site);

        Section ServiceTruck(Force f,Vector2 at,bool repair)
        {
            foreach (var driver in vehicles)
            {
                var truck=driver.Team;
                if (DistanceSquared(at,driver.Position)<=f.TruckReach*f.TruckReach && Serves(f,truck,repair)) return truck;
            }
            return null;
        }

        bool Serves(Force f,Section truck,bool repair)
        {
            var driver=truck.Leader;
            return truck.Side==f.Side && CanService(truck.Role,repair) && truck.SuppliesNearby && !truck.Isolated && Parked(truck) &&
                driver.Target==null && !driver.UnderFire(Ticks) && Ticks>=driver.FireUntil && !Contested(Desk(f.Side),driver.Position,Ticks);
        }

        // Command.fbx (Art/works.py, base): from the tent flap, along the gap
        // between the tent and the office, out through the front sandbags.
        // In the foot grid the whole pad is solid, including this aisle.
        static readonly Vector2[] CommandAisle={
            new(.601f,-2.846f), new(.601f,-4.514f), new(-1.3f,-4.514f), new(-Blueprint.FrontGap,-3.701f),
            new(-Blueprint.FrontGap,4.514f), new(0,Blueprint.Of(Works.ForwardBase).Edge(0))
        };

        bool MarchFromPost(Force f,Section team,Vector2 origin,Site site,Section truck,List<Vector2> path,out float outside)
        {
            outside=0;
            Vector2 hub=site?.Position ?? truck.Position;
            // Take the gate between a post's front walls first, then its other exits.
            int gates=site==null || site.Host!=null ? 1 : 4;
            for (int gate=0;gate<gates;gate++)
            {
                Vector2 door;
                if (site==null) door=hub-truck.Leader.Facing*(Routes.WreckSize(truck).x+Production.RankGap);
                else if (site.Host!=null) door=site.Host.Door;
                else if (site.Plan.Base && gate==0) door=Footprint.ToWorld(Vector2.up*Blueprint.FrontAhead,hub,site.Yaw);
                else
                {
                    int face=site.Plan.Base ? (gate+2)%4 : gate;
                    door=Footprint.ToWorld(Vector2.down*(site.Plan.Edge(face)+Production.RankGap),hub,site.Yaw+90*face);
                }
                if (!Map.Routes.Nearest(door,Travel.Foot,out var from) ||
                    !EntryPoint(f,team,origin,hub,site!=null ? f.ResupplyReach : f.TruckReach,from,out var meeting) ||
                    !Map.Routes.Plan(from,meeting,Travel.Foot,path,exact:true) || path.Count==0) continue;
                path.Insert(0,from);
                outside=Assignment.PathLength(path);
                if (site?.Plan.Base==true && gate==0)
                    for (int i=CommandAisle.Length-1;i>=0;i--)
                        path.Insert(0,Footprint.ToWorld(CommandAisle[i],hub,site.Yaw));
                return true;
            }
            return false;
        }

        bool EntryPoint(Force f,Section team,Vector2 origin,Vector2 hub,int radius,Vector2 from,out Vector2 at)
        {
            // Fill from the near side, without marching through the men already in line.
            Vector2? fallback=null;
            float approach=BattleMath.Atan2(from.y-origin.y,from.x-origin.x);
            for (int i=0;i<48;++i)
            {
                float angle=approach+i*2.39996f;
                at=origin+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*(1.6f+i*.09f);
                if (!ClearMeeting(f,origin,at,hub,radius)) continue;
                bool blocked=false;
                fallback??=at;
                foreach (var p in team.People)
                    if (!p.Recovered && Battlefield.DistanceToLine(p.Position,from,at)<BodyGap)
                    { blocked=true; break; }
                if (!blocked) return true;
            }
            at=fallback.GetValueOrDefault();
            return fallback.HasValue;
        }

        bool ClearMeeting(Force f,Vector2 origin,Vector2 at,Vector2 hub,int radius)
        {
            if (DistanceSquared(at,hub)>radius*radius || f.Inbound.Reserved(at,1) ||
                !Map.Routes.OpenSegment(origin,at,Travel.Foot)) return false;
            foreach (var p in people)
                if (!p.Recovered && !p.Team.Safe && (p.Team.Stats.Human || p.Mobile) &&
                    DistanceSquared(p.Position,at)<(p.Team.Stats.Human?1:9)) return false;
            return true;
        }
    }
}
