using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        readonly IReadOnlyList<Town> towns;
        readonly int[] townPosts, townSupport;
        // Use the first secure town as the next base, with an outpost at its edge.
        static readonly Step[] townProgram =
        {
            new Step(Works.Research,10,-15,2.5f),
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
                if (town.Owner!=own.Side || town.Contested || town.VacantSeconds>0) continue;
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

        // Count only our reports and orders against the same public flags the
        // player sees. Keep one section on site, including through a neutralization.
        void TownOrders(CommandPost reports)
        {
            System.Array.Clear(townPosts,0,townPosts.Length);
            System.Array.Clear(townSupport,0,townSupport.Length);
            int reported=ReportedTown();
            foreach (var g in reports.Units)
            {
                if (!g.Pending || !g.Ready || g.Party>=0) continue;
                for (int i=0;i<towns.Count;++i)
                {
                    float d=(g.Destination-towns[i].Center).sqrMagnitude;
                    if (g.Stats.Human && d<Town.Radius*Town.Radius) ++townPosts[i];
                    if (Profile.Armored(g.Role) && d<30*30) ++townSupport[i];
                }
            }
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                Group guard=null;
                float best=Town.Radius*Town.Radius;
                foreach (var g in available)
                {
                    if (g.Role==Role.AntiArmor && reported>=0 && reported!=i) continue;
                    float d=(g.Position-town.Center).sqrMagnitude;
                    if (d>=best || g.EnRoute && (g.Destination-town.Center).sqrMagnitude>100) continue;
                    guard=g;
                    best=d;
                }
                if (guard==null) continue;
                available.Remove(guard);
                ++townPosts[i];
                if (town.Owner==own.Side && !town.Contested && town.Claim==0)
                {
                    if (guard.Garrison>=0) continue;
                    var house=Strongpoint(guard,town.Center,reports,now);
                    if (house!=null && (house.Center-town.Center).sqrMagnitude<12*12)
                        Task(guard,new Direction(guard.Id,house.Door,"Hold town",house.Id),now,300);
                }
                else Task(guard,new Direction(guard.Id,town.Center,"Secure town"),now,200);
            }

            // Prefer a vacant flag to doubling up. A threatened flag can take
            // a second section sooner. Keep long marches stable across reviews.
            foreach (var g in available)
            {
                int index=g.Role==Role.AntiArmor && reported>=0 ? reported : TownChoice(g,reports,false,reported);
                var town=towns[index];
                ++townPosts[index];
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

        int TownChoice(Group g,CommandPost reports,bool support,int reported)
        {
            int choice=0;
            float best=float.PositiveInfinity;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                bool danger=town.Contested || town.Claim*own.Side<0;
                bool ours=town.Owner==own.Side;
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
                    cost+=townPosts[i]*350;
                    if (townPosts[i]>0 && danger) cost-=260;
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
