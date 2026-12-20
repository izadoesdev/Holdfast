using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed class StructureFire
    {
        const int MaxVents=3;
        internal const int Lifetime=36*Production.TicksPerSecond;
        internal readonly List<(int post,int tick)> Vents=new(MaxVents);
        internal int Fuel, Closed;

        internal static Vector3 Mouth(Structure b,int i) =>
            b.Port(i).World(b.Foundation+b.Floor+b.Storey(i)+b.PortHeight(i));

        // A fresh hit can feed a broken opening. Heat travelling through
        // the rooms can only displace a neighbour that is still standing.
        internal void Kindle(Structure b,int tick,Vector3? hit=null)
        {
            if (hit.HasValue) Fuel=Lifetime;
            if (Vents.Count==MaxVents) return;
            int nearest=-1, best=int.MaxValue;
            for (int i=0;i<b.Holders.Length;i++)
            {
                if (b.IsRoof(i)) continue;
                var at=Mouth(b,i);
                if (hit.HasValue) Consider(i,(at-hit.Value).sqrMagnitude);
                else if (b.SafePost(i))
                    foreach (var vent in Vents)
                    {
                        var d=at-Mouth(b,vent.post);
                        if (d.sqrMagnitude<=4.5f*4.5f)
                            Consider(i,d.sqrMagnitude-d.y-Vector3.Dot(d,Battlefield.Breeze));
                    }
            }
            if (nearest<0) return;
            foreach (var vent in Vents) if (vent.post==nearest) return;
            Vents.Add((nearest,tick));

            void Consider(int i,float distance)
            {
                int score=Mathf.RoundToInt(distance*32);
                if (score<best) { nearest=i; best=score; }
            }
        }
    }

    public sealed partial class Skirmish
    {
        bool FightingFire(Structure b,int tick)
        {
            foreach (var force in sides)
                foreach (var job in force.Works)
                    if (job.Building==b && job.LastWorkTick==tick) return true;
            return false;
        }

        // Siege precedes construction. Only work actually done last tick
        // cools the building. Burning must never renew the incoming-fire stall.
        bool Burn(Structure b,StructureFire fire)
        {
            const int second=Production.TicksPerSecond, spread=7*second;
            bool cooling=FightingFire(b,Ticks-1);
            fire.Fuel-=cooling ? StructureFire.Lifetime/(3*second) : 1;
            if (fire.Fuel<=0) { b.Fire=null; return false; }
            int before=fire.Closed;
            foreach (var vent in fire.Vents)
                if (Ticks-vent.tick>=second) fire.Closed|=1<<vent.post;
            if (!cooling && fire.Fuel>4*second)
            {
                int age=Ticks-fire.Vents[0].tick;
                if (age%second==0 && Ticks-fire.Vents[^1].tick>=spread) fire.Kindle(b,Ticks);
                if (age>=2*second && (age-2*second)%(SmokeCloud.Lifetime/2)==0)
                {
                    int i=fire.Vents[^1].post;
                    Map.AddSmoke(StructureFire.Mouth(b,i)+b.Facing(i).World(0)*.55f,Ticks);
                }
                if (age>=4*second && age%second==0 && b.PendingDamage==0)
                    b.Integrity=Mathf.Max(0,b.Integrity-.0015f*fire.Vents.Count);
            }
            return before!=fire.Closed;
        }

        internal void HashFire(ref LanHash h)
        {
            foreach (var b in Map.Structures)
            {
                if (b.Fire is not StructureFire fire) continue;
                h.Add(b.Id); h.Add(fire.Fuel); h.Add(fire.Closed); h.Add(FightingFire(b,Ticks));
                h.Add(fire.Vents.Count);
                foreach (var vent in fire.Vents) { h.Add(vent.post); h.Add(vent.tick); }
            }
            h.Add(-1);
        }
    }
}
