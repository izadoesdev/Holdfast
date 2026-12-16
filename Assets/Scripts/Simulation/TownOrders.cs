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

        static bool OnPost(Group g,Town town) => town.Contains(g.Position) &&
            (!g.EnRoute || town.Contains(g.Destination));

        bool NeedsSecondSection(int index) => townGuarded[index] && townPosts[index]==1 &&
            NearbyContact(towns[index].Center).HasValue;

        // A short route may still reach the circle. Give temporary holds the
        // usual retry interval before freeing an unfilled post for another trip.
        bool BlockedTrip(Group g,Town town) =>
            FailedMove(g) is Vector2 goal && town.Contains(goal) && !town.Contains(g.Position) &&
            (g.Reply!=OrderReply.Short || !g.EnRoute) && CanTask(g,now,200,false);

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
                    if (g==guard || !TownSection(g.Role) || g.Party>=0 || !g.Ready || !g.AllowsDispatch || g.Busy ||
                        g.LowAmmo || g.ReportedAt<0 || tick-g.ReportedAt>=CommandPost.Expiry ||
                        recovering.ContainsKey(g.Id)) continue;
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
                if (!g.Pending || !g.Ready || g.Party>=0 || recovering.ContainsKey(g.Id) ||
                    g.ReportedAt<0 || now-g.ReportedAt>=CommandPost.Expiry) continue;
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
                Group guard=null;
                float best=float.PositiveInfinity;
                foreach (var g in available)
                {
                    // A house door can be more than ten metres from the flag.
                    // Finish entering it instead of marching back to the centre.
                    if (!OnPost(g,town)) continue;
                    float d=(g.Position-town.Center).sqrMagnitude;
                    if (g.Garrison>=0 || quiet && lightDuty.Contains(g.Id)) d-=Town.Radius*Town.Radius;
                    if (g.Role==Role.AntiArmor && reported>=0 && reported!=i) d+=Town.Radius*Town.Radius;
                    if (d>=best) continue;
                    guard=g;
                    best=d;
                }
                townGuarded[i]=quiet && guard!=null;
                if (guard==null) continue;
                available.Remove(guard);
                Post(guard,i);
                if (guard.Garrison>=0 || Engaged(guard,now) || OnDuty(guard)) continue;
                if (quiet)
                {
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
                else Task(guard,new Direction(guard.Id,town.Center,"Secure town"),now,200);
            }

            // Account for accepted trips before assigning anyone who is free.
            // Otherwise a fresh group can take an existing destination just
            // because its report is earlier in the list.
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                if (!g.EnRoute) continue;
                for (int i=0;i<towns.Count;i++)
                {
                    var t=towns[i];
                    if (!t.Contains(g.Destination) || BlockedTrip(g,t)) continue;
                    bool response=g.Role==Role.AntiArmor && i==reported && !responding;
                    if (townGuarded[i] && !response && !NeedsSecondSection(i)) continue;
                    Post(g,i);
                    available.RemoveAt(j);
                    break;
                }
            }

            // Prefer a vacant flag to doubling up. A threatened flag can take
            // a second section sooner. Keep long marches stable across reviews.
            foreach (var g in available)
            {
                if (!CanTask(g,now,200,false)) continue;
                int index=g.Role==Role.AntiArmor && reported>=0 && !responding && !BlockedTrip(g,towns[reported])
                    ? reported : TownChoice(g,reports,false,reported);
                var town=towns[index];
                Post(g,index);
                if (OnPost(g,town))
                {
                    if (townPosts[index]==2 && NearbyContact(town.Center) is Sighting contact)
                        CheckApproach(g,town.Center,contact);
                    continue;
                }
                string reason=town.Owner==own.Side ? "Reinforce town" : town.Owner!=0 ? "Retake town" : "Secure town";
                Task(g,new Direction(g.Id,town.Center,reason),now,200);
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

        int TownChoice(Group g,CommandPost reports,bool support,int reported)
        {
            int choice=0;
            float best=float.PositiveInfinity;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (!support && towns.Count>1 && BlockedTrip(g,town)) continue;
                bool ours=town.Owner==own.Side;
                bool danger=town.Contested || town.Claimant==-own.Side || !support && NeedsSecondSection(i);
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
