using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // The cable is still on the ground when a stop interrupts the same pull.
        internal Vector2 HookAnchor, HookOrigin;
        internal int HookTicks;
        internal int Hooked(Vector2 anchor) => HookOrigin.Equals(Position) && HookAnchor.Equals(anchor) ? HookTicks : 0;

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
            internal const int TakeUp=6*Production.TicksPerSecond;

            internal Tow(Group winch,Group load,Vector2 anchor,Person driver,float pull)
            {
                (Winch,Load)=(winch,load);
                (WinchOrder,LoadOrder)=(winch.Issued,load.Issued);
                (Anchor,Origin)=(anchor,driver.Position);
                var axis=(anchor-Origin).normalized;
                End=Origin+axis*pull;
                Duration=PullTicks(axis,driver.Facing,driver.Team.Vehicle,pull);
            }

            // Dragging across the tyres is slower than rolling along them.
            internal static int PullTicks(Vector2 axis,Vector2 facing,VehicleSpec load,float pull)
            {
                float aligned=Mathf.Abs(Vector2.Dot(axis,facing));
                float seconds=Mathf.Lerp(1.2f,.7f,aligned)+(load.Tracked ? .25f : 0);
                return Mathf.CeilToInt(pull*seconds*Production.TicksPerSecond);
            }

            internal Vector2 At(int tick) => Vector2.Lerp(Origin,End,
                Mathf.SmoothStep(0,1,(tick-Start-TakeUp)/(float)Duration));
        }

        internal const float TowReach=30;
        // One order winches it all the way in, until there are two metres between the hulls.
        internal static float TowRoom(Group winch,Group load,float distance) =>
            distance-Routes.WreckSize(winch).magnitude-Routes.WreckSize(load).magnitude-2;

        internal readonly VehicleRecovery Towing;
        internal List<Tow> Tows => Towing.Lines;
        internal sealed class VehicleRecovery
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            internal VehicleRecovery(Skirmish game) => this.game=game;

            internal readonly List<Tow> Lines=new();
            string TowError(Group g,Section s,bool load=false)
            {
                if (game.UnitError(g,allowDisabled:load) is string unable) return unable;
                if (!s.Leader.Mobile || s.Wiped) return "Vehicle knocked out";
                if (s.Isolated) return "No radio contact";
                if (s.InboundOrder || s.Work!=null || s.Supply!=null || s.Mission!=null ||
                    s.LaidAt>=0 || game.Ticks<s.PackUntil || Unloading(g,s) || game.Evacuating(g) && !(load && s.Leader.Crew.Disabled))
                    return Occupied;
                if (g.Stats.Seats>0 && (game.HasRiders(s) || game.AwaitingPassengers(g))) return load ? "Unload the damaged vehicle first" : "Unload before towing";
                if (!DoorStationary(s)) return Occupied;
                return null;
            }

            internal Group Target(Group unit,Vector2 at,int assigned=-1)
            {
                Group load=null;
                float best=6*6;
                if (game.Map.Size.Inside(at))
                    foreach (var g in game.Desk(unit.Side).Units)
                    {
                        if (g==unit || !g.Damaged || assigned>=0 && g.Id!=assigned) continue;
                        float d=DistanceSquared(game.Team(g).Position,at);
                        if (d>=best) continue;
                        (best,load)=(d,g);
                    }
                return load;
            }

            internal int Seconds(Group unit,Group target)
            {
                var load=game.Team(target).Leader;
                var axis=game.Team(unit).Position-load.Position;
                float pull=TowRoom(unit,target,Mathf.Min(TowReach,axis.magnitude));
                int ticks=Tow.TakeUp-load.Hooked(game.Team(unit).Position)+
                    Tow.PullTicks(axis.normalized,load.Facing,load.Team.Vehicle,pull>=1 ? pull : TowRoom(unit,target,TowReach));
                return Mathf.CeilToInt(ticks*Skirmish.Step);
            }

            internal string Order(Group unit,Vector2 at,bool apply,int assigned=-1)
            {
                if (unit?.Stats.Tows!=true) return "Select a supply truck or digger";
                if (game.UnitError(unit) is string unable) return unable;
                var load=Target(unit,at,assigned);
                if (load==null) return "Choose a damaged friendly vehicle";
                foreach (var tow in Lines)
                    if (tow.Winch==unit || tow.Load==unit || tow.Winch==load || tow.Load==load)
                        return "Vehicle already on a tow line";
                var winch=game.Team(unit);
                var vehicle=game.Team(load);
                if (winch.AwaitingOrder(unit) || vehicle.AwaitingOrder(load)) return Occupied;
                if ((TowError(unit,winch) ?? TowError(load,vehicle,load:true)) is string error) return error;
                if (vehicle.Leader.RepairPoints==0) return "Vehicle already repaired";
                float distance=Vector2.Distance(winch.Position,vehicle.Position);
                float room=TowRoom(unit,load,distance);
                if (distance>TowReach || room<1) return Distant;
                // It comes as far as the lane lets it.
                while (room>=1 && !TowClear(winch.Leader,vehicle.Leader,Vector2.MoveTowards(vehicle.Position,winch.Position,room),ownOnly:true)) --room;
                if (room<1) return "Clear the tow lane";
                if (!apply) return null;

                game.Transmit(winch,Intent.Tow,winch.Position,"Winch "+load.Call);
                game.Transmit(vehicle,Intent.Tow,vehicle.Position,"Tow by "+unit.Call);
                Lines.Add(new Tow(unit,load,winch.Position,vehicle.Leader,room));
                return null;
            }

            internal void Step()
            {
                for (int i=Lines.Count-1;i>=0;--i)
                {
                    var tow=Lines[i];
                    string message=AdvanceTow(tow);
                    if (message==null) continue;
                    Lines.RemoveAt(i);
                    Release(game.Team(tow.Winch),tow.WinchOrder,message);
                    Release(game.Team(tow.Load),tow.LoadOrder,message);
                    var desk=game.Desk(tow.Winch.Side);
                    string report=tow.Load.Call+" / "+message;
                    desk.LogAt(game.Ticks,DeskUpdate.Info,report,position:game.Team(tow.Load).Position,unit:tow.Load.Id);
                    desk.Notice?.Invoke(report);
                }
            }

            void Release(Section team,int order,string message)
            {
                if (team.LastOrder!=order) return;
                team.Accepted=default;
                team.Respond(message);
                team.NextReport=game.Ticks+1;
            }

            string AdvanceTow(Tow tow)
            {
                var winch=game.Team(tow.Winch);
                var load=game.Team(tow.Load);
                // A new order releases them as soon as either crew hears it.
                if (winch.LastReceived>tow.WinchOrder || load.LastReceived>tow.LoadOrder ||
                    TowError(tow.Winch,winch)!=null || TowError(tow.Load,load,load:true)!=null ||
                    !winch.Position.Equals(tow.Anchor) || !load.Position.Equals(tow.Start<0 ? tow.Origin : tow.At(game.Ticks-1)))
                    return "Tow released";
                if (winch.LastReceived<tow.WinchOrder || load.LastReceived<tow.LoadOrder) return null;
                if (winch.LastOrder!=tow.WinchOrder || load.LastOrder!=tow.LoadOrder || load.Leader.RepairPoints==0)
                    return "Tow released";

                var driver=load.Leader;
                if (tow.Start<0)
                {
                    tow.Start=game.Ticks-driver.Hooked(tow.Anchor);
                    driver.HookAnchor=tow.Anchor;
                    driver.HookOrigin=tow.Origin;
                }
                driver.HookTicks=Mathf.Min(Tow.TakeUp,game.Ticks-tow.Start);
                var next=tow.At(game.Ticks);
                if (!TowClear(winch.Leader,load.Leader,next)) return "Tow stopped / clear the lane";
                if (game.Ticks<=tow.Start+Tow.TakeUp) return null;
                load.Leader.WinchTo(next);
                return game.Ticks<tow.Start+Tow.TakeUp+tow.Duration ? null : "Tow complete";
            }

            const float Margin=.15f;

            // The wheel grid already includes half a truck. Test the cable and the hull against the actual solids.
            internal static bool Lane(Battlefield map,Vector2 anchor,Vector2 from,Vector2 axis,Vector2 size,Vector2 end)
            {
                var roads=map.Routes;
                var line=new Routes.Strip(from,anchor,Margin);
                if (!roads.Fits(from,anchor,Margin) || roads.HitsLanding(line.Center,line.Axis,line.Half) ||
                    !map.AboveGround(from.World(map.Natural(from)+.5f),anchor.World(map.Natural(anchor)+.5f))) return false;
                var leg=end-from;
                int steps=Mathf.Max(1,Mathf.CeilToInt(leg.magnitude));
                var half=Routes.Sweep(size,axis,leg/steps)+Vector2.one*Margin;
                for (int i=0;i<steps;i++)
                {
                    var center=from+leg*((i+.5f)/steps);
                    if (roads.Hits(center,axis,half) || roads.HitsLanding(center,axis,half)) return false;
                }
                return true;
            }

            // Only the dispatched crews see unreported traffic. Read final poses, not last tick's road grid.
            bool TowClear(Person winch,Person load,Vector2 next,bool ownOnly=false)
            {
                var from=load.Position;
                var axis=load.Facing;
                var size=Routes.WreckSize(load.Team);
                if (!Lane(game.Map,winch.Position,from,axis,size,next)) return false;
                var line=new Routes.Strip(from,winch.Position,Margin);
                var center=(from+next)*.5f;
                var half=Routes.Sweep(size,axis,next-from)+Vector2.one*Margin;
                bool Blocks(Vector2 at,Vector2 facing,Vector2 size) =>
                    line.Touches(at,facing,size) || Routes.Gap(half,axis,size,facing,center-at)<=0;
                foreach (var other in Lines)
                {
                    if (game.Team(other.Winch)==winch.Team || (ownOnly ? other.Winch.Side!=winch.Team.Side : other.Start<0)) continue;
                    var cable=new Routes.Strip(game.Team(other.Load).Position,other.Anchor,Margin);
                    if (Blocks(cable.Center,cable.Axis,cable.Half)) return false;
                }
                float reach=line.Half.x+10, reachSquared=reach*reach;
                foreach (var p in game.people)
                {
                    if (p==winch || p==load || ownOnly && p.Team.Side!=winch.Team.Side || DistanceSquared(p.Position,line.Center)>reachSquared ||
                        p.Team.Safe || p.Team.Isolated || p.Recovered || p.Aboard || p.Inside) continue;
                    if (p.Team.Stats.Human)
                    {
                        if (p.Health==Condition.Dead || p.Duty==Duty.Evacuated) continue;
                        float length=p.Stance==Stance.Prone || !p.Mobile ? ProneRear : BodyGap*.5f;
                        if (Blocks(p.Position,p.Facing,new Vector2(length,BodyGap*.5f))) return false;
                    }
                    else if (p.HullPresent && Blocks(p.Position,p.Facing,Routes.WreckSize(p.Team))) return false;
                }
                foreach (var f in game.sides)
                    if ((!ownOnly || f.Side==winch.Team.Side) && (f.Inbound.Reserved(center,axis,half) || f.Inbound.Reserved(line.Center,line.Axis,line.Half))) return false;
                return true;
            }

            internal void State(ref LanHash h)
            {
                h.Add(Lines.Count);
                foreach (var tow in Lines)
                {
                    h.Add(tow.Winch.Side); h.Add(tow.Winch.Id); h.Add(tow.Load.Id);
                    h.Add(tow.WinchOrder); h.Add(tow.LoadOrder); h.Add(tow.Start); h.Add(tow.Duration);
                    h.Exact(tow.Anchor); h.Exact(tow.Origin); h.Exact(tow.End);
                }
            }
        }
    }
}
