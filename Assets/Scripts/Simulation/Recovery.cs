using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // Keep Previous for suspension, running gear, tracks and interpolated sight.
        internal void WinchTo(Vector2 point)
        {
            Velocity=(point-Position)/Skirmish.Step;
            Position=Goal=destination=Team.Destination=point;
            Duty=Duty.Moving;
        }
    }

    public sealed partial class Skirmish
    {
        internal sealed class Tow
        {
            internal readonly Group Winch, Load;
            internal readonly int WinchOrder, LoadOrder, Duration;
            internal readonly Vector2 Anchor, Origin, End;
            internal int Start=-1;
            internal const int TakeUp=Production.TicksPerSecond;

            internal Tow(Group winch,Group load,Vector2 anchor,Person driver,float pull)
            {
                Winch=winch;
                Load=load;
                WinchOrder=winch.Issued;
                LoadOrder=load.Issued;
                Anchor=anchor;
                Origin=driver.Position;
                var axis=(anchor-Origin).normalized;
                End=Origin+axis*pull;
                // Dragging across the tyres is slower than rolling along them.
                float aligned=Mathf.Abs(Vector2.Dot(axis,driver.Facing));
                float seconds=Mathf.Lerp(1.2f,.7f,aligned)+(driver.Team.Vehicle.Tracked ? .25f : 0);
                Duration=Mathf.CeilToInt(pull*seconds*Production.TicksPerSecond);
            }

            internal Vector2 At(int tick) => Vector2.Lerp(Origin,End,
                Mathf.SmoothStep(0,1,(tick-Start-TakeUp)/(float)Duration));
        }

        internal readonly List<Tow> Tows=new();

        string TowError(Group g,Section s)
        {
            if (!Orderable(g) || !s.Leader.Mobile || s.Wiped || s.Isolated) return "Vehicle unavailable";
            if (s.InboundOrder || s.Work!=null || s.Supply!=null || s.Mission!=null ||
                s.LaidAt>=0 || Ticks<s.PackUntil || Unloading(g,s) || Evacuating(g))
                return "Finish the vehicle's assignment first";
            if (g.Stats.Seats>0 && (HasRiders(s) || AwaitingPassengers(g))) return "Clear passengers before towing";
            if (!DoorStationary(s)) return "Park both vehicles before towing";
            return null;
        }

        internal string RecoverOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Orderable(unit) || unit.Role is not (Role.Hauler or Role.Mole))
                return "Select a supply truck or excavator";
            Group load=null;
            float best=6*6;
            if (Map.Size.Inside(at))
                foreach (var g in Desk(unit.Side).Units)
                {
                    if (g==unit || !g.Damaged) continue;
                    float d=DistanceSquared(Team(g).Position,at);
                    if (d>=best) continue;
                    best=d;
                    load=g;
                }
            if (load==null) return "Choose a damaged friendly vehicle";
            foreach (var tow in Tows)
                if (tow.Winch==unit || tow.Load==unit || tow.Winch==load || tow.Load==load)
                    return "Vehicle already on a tow line";
            var winch=Team(unit);
            var vehicle=Team(load);
            if (winch.AwaitingOrder(unit) || vehicle.AwaitingOrder(load)) return "Wait for both orders to arrive";
            if ((TowError(unit,winch) ?? TowError(load,vehicle)) is string error) return error;
            if (vehicle.Leader.Injuries==0) return "Vehicle already repaired";
            float distance=Vector2.Distance(winch.Position,vehicle.Position);
            if (distance>30) return "Park within 30 m of the damaged vehicle";
            float room=distance-Routes.WreckSize(unit.Role).magnitude-Routes.WreckSize(load.Role).magnitude-2;
            if (room<1) return "Move the recovery vehicle farther away";
            if (!apply) return null;

            Transmit(winch,Intent.Hold,winch.Position,"Winch "+load.Call);
            Transmit(vehicle,Intent.Hold,vehicle.Position,"Hold for "+unit.Call);
            Tows.Add(new Tow(unit,load,winch.Position,vehicle.Leader,Mathf.Min(room,10)));
            return null;
        }

        internal void StepTow()
        {
            for (int i=Tows.Count-1;i>=0;--i)
            {
                var tow=Tows[i];
                string message=AdvanceTow(tow);
                if (message==null) continue;
                Tows.RemoveAt(i);
                var desk=Desk(tow.Winch.Side);
                string report=tow.Load.Call+" / "+message;
                desk.LogAt(Ticks,report,position:Team(tow.Load).Position);
                desk.Notice?.Invoke(report);
            }
        }

        string AdvanceTow(Tow tow)
        {
            var winch=Team(tow.Winch);
            var load=Team(tow.Load);
            // A new order releases immediately, even while it is on the radio.
            if (tow.Winch.Issued!=tow.WinchOrder || tow.Load.Issued!=tow.LoadOrder ||
                TowError(tow.Winch,winch)!=null || TowError(tow.Load,load)!=null ||
                !winch.Position.Equals(tow.Anchor) || !load.Position.Equals(tow.Start<0 ? tow.Origin : tow.At(Ticks-1)))
                return "Tow released";
            if (winch.AwaitingOrder(tow.Winch) || load.AwaitingOrder(tow.Load)) return null;
            if (winch.LastOrder!=tow.WinchOrder || load.LastOrder!=tow.LoadOrder || load.Leader.Injuries==0)
                return "Tow released";

            if (tow.Start<0) tow.Start=Ticks;
            var next=tow.At(Ticks);
            if (!TowClear(winch.Leader,load.Leader,next)) return "Tow stopped / clear the lane";
            if (Ticks<=tow.Start+Tow.TakeUp) return null;
            load.Leader.WinchTo(next);
            return Ticks<tow.Start+Tow.TakeUp+tow.Duration ? null : "Tow complete";
        }

        // Only a dispatched crew tests the lane. A preview must never probe fog.
        // RoadUser holds the start of the tick, so read the final poses directly.
        bool TowClear(Person winch,Person load,Vector2 next)
        {
            const float margin=.15f;
            var roads=Map.Routes;
            var from=load.Position;
            if (!roads.OpenSegment(from,winch.Position,Travel.Wheel) ||
                !Map.AboveGround(from.World(Map.Natural(from)+.5f),winch.Position.World(Map.Natural(winch.Position)+.5f))) return false;
            var line=new Routes.Strip(from,winch.Position,margin);
            var center=(from+next)*.5f;
            var axis=load.Facing;
            var half=Routes.Sweep(load.Team.Role,axis,next-from)+Vector2.one*margin;
            if (roads.HitsLanding(center,axis,half) || roads.HitsLanding(line.Center,line.Axis,line.Half)) return false;
            // Broadside pulls have a different leading edge from a normal drive.
            float radius=half.magnitude;
            var first=Vector2Int.FloorToInt(center-Vector2.one*radius);
            var last=Vector2Int.FloorToInt(center+Vector2.one*radius);
            for (int y=first.y;y<=last.y;y++)
            for (int x=first.x;x<=last.x;x++)
            {
                var cell=new Vector2(x+.5f,y+.5f);
                if (!roads.Free(cell,Travel.Wheel) && Routes.Gap(half,axis,Vector2.one*.5f,Vector2.right,center-cell)<=0)
                    return false;
            }

            bool Blocks(Vector2 at,Vector2 facing,Vector2 size) =>
                line.Touches(at,facing,size) || Routes.Gap(half,axis,size,facing,center-at)<=0;
            foreach (var other in Tows)
            {
                if (other.Start<0 || Team(other.Winch)==winch.Team) continue;
                var cable=new Routes.Strip(Team(other.Load).Position,other.Anchor,margin);
                if (Blocks(cable.Center,cable.Axis,cable.Half)) return false;
            }
            float reach=line.Half.x+10, reachSquared=reach*reach;
            foreach (var p in people)
            {
                if (p==winch || p==load || DistanceSquared(p.Position,line.Center)>reachSquared ||
                    p.Team.Safe || p.Team.Isolated || p.Recovered || p.Aboard || p.Inside) continue;
                if (p.Team.Stats.Human)
                {
                    if (p.Health==Condition.Dead || p.Duty==Duty.Evacuated) continue;
                    float length=p.Stance==Stance.Prone || !p.Mobile ? ProneRear : BodyGap*.5f;
                    if (Blocks(p.Position,p.Facing,new Vector2(length,BodyGap*.5f))) return false;
                }
                else if (p.HullPresent(Ticks) && Blocks(p.Position,p.Facing,Routes.WreckSize(p.Team.Role))) return false;
            }
            foreach (var f in sides)
            {
                if (f.Inbound.Reserved(center,axis,half) || f.Inbound.Reserved(line.Center,line.Axis,line.Half)) return false;
                foreach (var site in f.Sites)
                    if (!site.Lost && site.Run is { } run && (!run.Wrecked || roads.Free(run.Position,Travel.Wheel)) &&
                        Blocks(run.Position,run.Facing,Routes.WreckSize(Role.Hauler))) return false;
            }
            return true;
        }

        internal void HashTow(ref LanHash h)
        {
            h.Add(Tows.Count);
            foreach (var tow in Tows)
            {
                h.Add(tow.Winch.Side); h.Add(tow.Winch.Id); h.Add(tow.Load.Id);
                h.Add(tow.WinchOrder); h.Add(tow.LoadOrder); h.Add(tow.Start); h.Add(tow.Duration);
                h.Exact(tow.Anchor); h.Exact(tow.Origin); h.Exact(tow.End);
            }
        }
    }
}
