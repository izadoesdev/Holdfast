using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        readonly IReadOnlyList<Town> towns;
        readonly int[] townPosts, townSupport;
        readonly bool[] townGuarded;
        // Use the first secure town as the next base, with an outpost at its edge.
        static readonly Step[] townProgram =
        {
            OpeningLab,
            new Step(Works.ForwardBase,0,0,5),
            new Step(Works.Outpost,17,6,6),
            new Step(Works.Clinic,-4,13,7,90)
        };

        bool TownBase(out Vector2 point)
        {
            point=home;
            float nearest=float.PositiveInfinity;
            foreach (var town in towns)
            {
                if (!town.SecureFor(own.Side)) continue;
                float distance=(town.Center-home).sqrMagnitude;
                if (distance>=nearest) continue;
                nearest=distance;
                point=town.Center+(home-town.Center).normalized*15;
            }
            return nearest<float.PositiveInfinity;
        }

        // Map each remembered contact to one public objective. Do not use
        // current enemy positions or infer a unit type from a changing flag.
        int ReportedTown()
        {
            int index=-1, latest=-1;
            foreach (var contact in threats)
            {
                if (!contact.Armour || contact.Seen<latest) continue;
                float nearest=70*70;
                int found=-1;
                for (int i=0;i<towns.Count;i++)
                {
                    float d=(towns[i].Center-contact.At).sqrMagnitude;
                    if (d>=nearest) continue;
                    nearest=d;
                    found=i;
                }
                if (found<0 || contact.Seen==latest && found>=index) continue;
                latest=contact.Seen;
                index=found;
            }
            return index;
        }

        static bool TownSection(Role role) => role is Role.Line or Role.Guard or Role.AntiArmor or Role.Sniper;

        static bool TownTrip(Group g) => g.Order==Intent.Move || g.Order==Intent.Garrison && g.Target>=0;

        static bool OnPost(Group g,Town town) => town.Contains(g.Position) &&
            (!g.EnRoute || TownTrip(g) && town.Contains(g.Destination));

        bool CanRelieve(Group g,int tick) => g.Party<0 && g.Ready && !g.Reserved && !g.Busy &&
            g.ReportedAt>=0 && tick-g.ReportedAt<CommandPost.Expiry && !recovering.ContainsKey(g.Id) &&
            !g.LowAmmo && !OnDuty(g);

        bool Challenged(Town town) => town.Contested || town.Claimant==-own.Side;

        bool NeedsSecondSection(int index) => townGuarded[index] && townPosts[index]==1 &&
            (Challenged(towns[index]) || ReportedApproach(towns[index].Center).HasValue);

        bool OpenPost(int index) => townPosts[index]==0 || NeedsSecondSection(index);

        (int index,Vector2 goal) FailedTown(Group g)
        {
            if (FailedMove(g) is Vector2 goal)
                for (int i=0;i<towns.Count;++i)
                    if (towns[i].Contains(goal) && !towns[i].Contains(g.Position)) return (i,goal);
            return (-1,default);
        }

        Vector2? RetryStation(Group g,Town town,Vector2 failed)
        {
            // Try the near side first, then turn around the flag on each failure.
            var step=(failed==town.Center ? g.Position-town.Center :
                Vector2.Perpendicular(failed-town.Center)).normalized*12;
            for (int i=0;i<4;++i,step=Vector2.Perpendicular(step))
            {
                var point=town.Center+step;
                if (map!=null && !map.Routes.NearestReachable(g.Position,point,Travel.Foot,out point,5)) continue;
                if (town.Contains(point) && !AtOrHeadingTo(g,point) && !SameGoal(point,failed)) return point;
            }
            return null;
        }

        // A section waiting for relief still holds the flag. Leave its post
        // open in the plan until another section actually reports in there.
        bool AwaitRelief(Group guard,CommandPost reports,int tick,Vector2? destination=null)
        {
            if (towns.Count==0 || !TownSection(guard.Role)) return false;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (town.Owner!=own.Side || !OnPost(guard,town)) continue;
                if (destination is Vector2 at && town.Contains(at)) return false;
                foreach (var g in reports.Units)
                {
                    if (g==guard || !TownSection(g.Role) || g.Pending || !CanRelieve(g,tick)) continue;
                    // Break a tie only when both sections need rest.
                    if (OnPost(g,town) && (!NeedsRest(g) || g.Id<guard.Id && NeedsRest(guard))) return false;
                }
                return true;
            }
            return false;
        }

        Structure TownPit(Group guard,Vector2 center,CommandPost reports)
        {
            foreach (var b in buildings)
                if (b.BuiltBy==own.Side && !b.Collapsed && b.CrewWork && (b.Center-center).sqrMagnitude<14*14 &&
                    !Blocked(guard,b) && !Hostile(b,reports,now)) return b;
            return null;
        }

        // Count only our reports and orders against the same public flags the
        // player sees. Keep one section on site, including through a neutralization.
        void TownOrders(CommandPost reports)
        {
            System.Array.Clear(townPosts,0,townPosts.Length);
            System.Array.Clear(townSupport,0,townSupport.Length);
            int reported=ReportedTown();
            bool responding=false;
            void Post(Group g,int i)
            {
                ++townPosts[i];
                if (i==reported && g.Role==Role.AntiArmor) responding=true;
            }
            foreach (var g in reports.Units)
            {
                if (!g.Pending || !TownTrip(g) || !CanRelieve(g,now) || NeedsRest(g)) continue;
                for (int i=0;i<towns.Count;++i)
                {
                    if (TownSection(g.Role) && towns[i].Contains(g.Destination)) Post(g,i);
                    if (Profile.Armored(g.Role) && (g.Destination-towns[i].Center).sqrMagnitude<30*30) ++townSupport[i];
                }
            }
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                bool quiet=town.SecureFor(own.Side);
                var approach=ReportedApproach(town.Center);
                Group guard=null,checking=null;
                var best=(int.MaxValue,float.PositiveInfinity);
                foreach (var g in available)
                {
                    // A house door can be more than ten metres from the flag.
                    // Finish entering it instead of marching back to the centre.
                    if (!OnPost(g,town)) continue;
                    if (approach is Vector2 at && SentTo(g,at) && !FailedMove(g).HasValue) checking??=g;
                    bool keep=g.Posted || quiet && lightDuty.Contains(g.Id) ||
                        approach.HasValue && !g.EnRoute && !CanCheckApproach(g);
                    bool spare=approach.HasValue && g.EnRoute || g.Role==Role.AntiArmor && reported>=0 && reported!=i;
                    var rank=(keep ? 0 : spare ? 2 : 1,(g.Position-town.Center).sqrMagnitude);
                    if (rank.CompareTo(best)>=0) continue;
                    guard=g;
                    best=rank;
                }
                townGuarded[i]=guard!=null;
                if (guard==null) continue;
                available.Remove(guard);
                Post(guard,i);
                if (approach is Vector2 point)
                {
                    // Keep an accepted response ahead of a newly arrived spare.
                    if (checking!=null)
                    {
                        if (available.Remove(checking)) Post(checking,i);
                        continue;
                    }
                    for (int j=0;j<available.Count;j++)
                    {
                        var spare=available[j];
                        if (!OnPost(spare,town) || !CheckApproach(spare,point)) continue;
                        Post(spare,i);
                        available.RemoveAt(j);
                        break;
                    }
                    continue;
                }
                if (!quiet || guard.Posted || guard.EnRoute || Engaged(guard,now) || OnDuty(guard)) continue;
                // Man our own gun pit at the flag before any house.
                var pit=TownPit(guard,town.Center,reports);
                if (pit!=null)
                {
                    Task(guard,new Direction(guard.Id,pit.Door,"Man "+pit.Name,pit.Id),now,300);
                    continue;
                }
                var house=Strongpoint(guard,town.Center,reports,now);
                if (house!=null && (house.Center-town.Center).sqrMagnitude<12*12)
                    Task(guard,new Direction(guard.Id,house.Door,"Hold town",house.Id),now,300);
            }

            // Account for accepted trips before assigning anyone who is free.
            // Otherwise a fresh group can take an existing destination just
            // because its report is earlier in the list.
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                if (!CanRelieve(g,now) || Engaged(g,now) || g.EnRoute && !TownTrip(g))
                {
                    available.RemoveAt(j);
                    continue;
                }
                if (!g.EnRoute || g.Reply==OrderReply.HeldUp || FailedTown(g).index>=0) continue;
                for (int i=0;i<towns.Count;i++)
                {
                    var t=towns[i];
                    if (!t.Contains(g.Destination)) continue;
                    bool response=g.Role==Role.AntiArmor && i==reported && !responding;
                    if (!g.Posted && townGuarded[i] && t.SecureFor(own.Side) && !response && !NeedsSecondSection(i)) continue;
                    Post(g,i);
                    available.RemoveAt(j);
                    break;
                }
            }

            // Let a fresh section take over first, regardless of roster order.
            // Without relief, try another station inside the same flag.
            for (int pass=0;pass<2;++pass)
            foreach (var g in available)
            {
                if (g.Posted || !CanTask(g,now,200,false)) continue;
                var (failed,goal)=FailedTown(g);
                bool retry=failed>=0;
                if (retry!=(pass==1)) continue;
                bool response=g.Role==Role.AntiArmor && reported>=0 && reported!=failed && !responding;
                int index=response ? reported : TownChoice(g,reports,false,reported,failed);
                Vector2? station=null;
                // After a second blocked entry, prefer another unstaffed
                // objective. If none is open, give the route time to clear.
                if (retry && OpenPost(failed) && (goal==towns[failed].Center ||
                    index<0 && CanTask(g,now,600,false)))
                {
                    station=RetryStation(g,towns[failed],goal);
                    if (station.HasValue) index=failed;
                }
                if (index<0) continue;
                var town=towns[index];
                if (OnPost(g,town))
                {
                    Post(g,index);
                    continue;
                }
                string reason=town.Owner==own.Side ? "Reinforce town" : town.Owner!=0 ? "Retake town" : "Secure town";
                if (Task(g,new Direction(g.Id,station??town.Center,reason),now,200)) Post(g,index);
            }
            foreach (var g in armour)
            {
                if (g.Pending) continue;
                int index=TownChoice(g,reports,true,reported);
                ++townSupport[index];
                var town=towns[index];
                var point=town.Center+(home-town.Center).normalized*13;
                if (map!=null && map.Routes.NearestReachable(home,point,Travel.Wheel,out var road,12)) point=road;
                Task(g,new Direction(g.Id,point,"Support town"),now,500);
            }
        }

#if UNITY_EDITOR
        // The editor duel may favour one public flag. Ordinary matches leave this unset.
        internal int PreferredTown = -1;
#endif

        float Preference(int index)
        {
#if UNITY_EDITOR
            if (index==PreferredTown) return 140;
#endif
            return 0;
        }

        internal int ForecastWinner;

        int TownChoice(Group g,CommandPost reports,bool support,int reported,int failed=-1)
        {
            int choice=-1;
            float best=float.PositiveInfinity;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (failed>=0 && (i==failed || !OpenPost(i))) continue;
                bool ours=town.Owner==own.Side;
                bool danger=Challenged(town) || !support && NeedsSecondSection(i);
                float cost=Vector2.Distance(g.Position,town.Center);
                if (g.EnRoute && (g.Destination-town.Center).sqrMagnitude<24*24) cost-=100;
                if (danger) cost-=ours ? 210 : 100;
                else if (ours) cost+=town.VacantSeconds>0 ? -90 : 100;
                else if (town.Owner!=0) cost-=35;
                if (support)
                {
                    if (i==reported) cost-=350;
                    else if (townPosts[i]==0 && !danger) cost+=400;
                    if (danger) cost-=180;
                    cost+=townSupport[i]*450;
                    cost-=LocalPressure(reports,town.Center)*2;
                }
                else
                {
                    cost-=Preference(i);
                    if (townPosts[i]==0 && ours && !danger) cost-=200;
                    if (townPosts[i]==1 && ours && !danger && ForecastWinner==own.Side) cost-=100;
                    // Race for the shared flag with a shorter approach. With
                    // no head start, take the open flank first.
                    if (townPosts[i]==0 && town.Owner==0 && !danger)
                    {
                        var other=Battlefield.Mirror(home);
                        if (!town.Contains((home+other)*.5f)) cost-=55;
                        else if ((town.Center-home).sqrMagnitude<(town.Center-other).sqrMagnitude) cost-=110;
                    }
                    cost+=townPosts[i]*500;
                    if (townPosts[i]==1 && danger) cost-=ours ? 410 : 260;
                    if (townPosts[i]==1 && ours && !danger && lightDuty.Contains(g.Id)) cost-=500;
                    if (townPosts[i]>0 && ours) cost-=LocalPressure(reports,town.Center);
                }
                if (cost>=best) continue;
                best=cost;
                choice=i;
            }
            return choice;
        }
    }
}
