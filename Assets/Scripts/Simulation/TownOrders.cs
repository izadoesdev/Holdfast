using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        readonly IReadOnlyList<Town> towns;
        readonly int[] townPosts;

        // Count only our reports and orders against the same public flags the
        // player sees. Keep one section on site, including through a neutralization.
        void TownOrders(CommandPost reports)
        {
            System.Array.Clear(townPosts,0,townPosts.Length);
            foreach (var g in reports.Units)
            {
                if (!g.Pending || !g.Ready || !g.Stats.Human || g.Party>=0) continue;
                for (int i=0;i<towns.Count;++i)
                    if ((g.Destination-towns[i].Center).sqrMagnitude<100) ++townPosts[i];
            }
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                Group guard=null;
                float best=Town.Radius*Town.Radius;
                foreach (var g in available)
                {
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
                int index=TownChoice(g,reports,false);
                var town=towns[index];
                ++townPosts[index];
                string reason=town.Owner==own.Side ? "Reinforce town" : town.Owner!=0 ? "Retake town" : "Secure town";
                Task(g,new Direction(g.Id,town.Center,reason),now,200);
            }
            foreach (var g in armour)
            {
                int index=TownChoice(g,reports,true);
                var town=towns[index];
                var point=town.Center+(home-town.Center).normalized*13;
                if (map!=null && map.Routes.NearestReachable(home,point,Travel.Wheel,out var road,12)) point=road;
                Task(g,new Direction(g.Id,point,"Support town"),now,500);
            }
        }

        int TownChoice(Group g,CommandPost reports,bool support)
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
                    if (townPosts[i]==0) cost+=400;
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
