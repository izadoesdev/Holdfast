using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        internal bool CanHandleSmoke => Mobile && !Pinned && !Recovered && !Helping && Helper==null &&
            !Inside && Building==null && !Serving && !(Team.Flight>0 && Team.Leader==this) &&
            !Team.Isolated && !Team.Wiped && Team.Work==null && Team.Garrison==null;

        internal bool SmokeReady(int tick) => Kit.Carried==Special.Smoke && CanHandleSmoke &&
            tick>=DiveUntil && tick>=ThrowUntil && tick>=FireUntil;

        // ThrowUntil keeps the automatic rescue from spending the same grenade during windup.
        internal bool WindUpSmoke(int tick,int release)
        {
            if (!CanHandleSmoke || !ThrowingAt(tick) || Kit.Carried!=Special.Smoke)
            {
                ThrowUntil=tick;
                ThrowInterrupted=true;
                return false;
            }
            if (tick==release) Spend(tick);
            return true;
        }
    }

    public sealed partial class Skirmish
    {
        internal const int SmokeRange=24;
        internal readonly List<(Person carrier,Grenade round)> SmokeThrows=new();

        internal string SmokeOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Orderable(unit) || !unit.Stats.Human || (!apply && unit.Side!=Viewer)) return "Select a foot unit";
            if (!Map.Size.Inside(at)) return "Choose ground on the field";
            var team=Team(unit);
            const int overlap=6*6;
            foreach (var (carrier,round) in SmokeThrows)
            {
                if (carrier.Team==team) return "Already throwing smoke";
                if (round.Side==unit.Side && DistanceSquared(round.Landing.Ground(),at)<overlap) return "Smoke incoming here";
            }
            foreach (var cloud in Map.Smoke)
                if (cloud.Side==unit.Side && DistanceSquared(cloud.Center(Ticks).Ground(),at)<overlap)
                    return "Already screened";

            Person thrower=null;
            float nearest=float.PositiveInfinity;
            bool issued=false;
            foreach (var p in team.People)
            {
                if (p.Kit.Carried!=Special.Smoke) continue;
                issued=true;
                if (!p.SmokeReady(Ticks)) continue;
                float distance=DistanceSquared(p.Position,at);
                if (distance>=nearest) continue;
                nearest=distance;
                thrower=p;
            }
            if (thrower==null) return issued ? "Smoke carrier unavailable" : "No smoke grenades left";
            if (nearest>SmokeRange*SmokeRange) return "Choose ground within 24 m of the smoke carrier";
            if (!apply) return null;

            thrower.BreakBurst(Ticks);
            thrower.ShotFacing=nearest>0 ? (at-thrower.Position).normalized : thrower.Facing;
            thrower.ThrowInterrupted=false;
            thrower.ThrowUntil=Ticks+Grenade.Flight;
            SmokeThrows.Add((thrower,new Grenade(DirectPoint(thrower),at.World(0),team.Side,Ticks,throwerKey:thrower.Key)));
            Desk(team.Side).LogAt(Ticks,$"{team.Call} / Throwing smoke",position:at);
            return null;
        }

        internal void StepSmoke()
        {
            for (int i=SmokeThrows.Count-1;i>=0;--i)
            {
                var (p,round)=SmokeThrows[i];
                if (Ticks<=round.Release)
                {
                    if (!p.WindUpSmoke(Ticks,round.Release))
                    {
                        Desk(round.Side).LogAt(Ticks,$"{p.Team.Call} / Smoke throw interrupted");
                        SmokeThrows.RemoveAt(i);
                        continue;
                    }
                    if (Ticks<round.Release) continue;
                    // Trace from the moving hand at release. A preview must never probe unseen hulls.
                    var delta=Vector2.ClampMagnitude(round.Landing.Ground()-p.Position,SmokeRange);
                    var at=p.Position+delta;
                    var aim=at.World(Map.CollisionFloor(at)+Grenade.Radius);
                    var arc=Grenade.Arc*Mathf.Max(.18f,delta.magnitude/SmokeRange);
                    round=TraceGrenade(DirectPoint(p),aim,arc,null,false,round.Side,round.Tick,p.Key,out _);
                    SmokeThrows[i]=(p,round);
                }
                // The canister vents on landing. Its jet overlaps the first half-second of expansion.
                if (Ticks==round.Tick+Grenade.Flight) Map.AddSmoke(round.Landing,Ticks,round.Side);
                if (Ticks>=round.Explosion) SmokeThrows.RemoveAt(i);
            }
        }

        internal void HashSmoke(ref LanHash h)
        {
            h.Add(SmokeThrows.Count);
            foreach (var (_,round) in SmokeThrows)
            {
                h.Add(round.Side); h.Add(round.ThrowerKey); h.Add(round.Tick); h.Add(round.Landing);
            }
        }
    }
}
