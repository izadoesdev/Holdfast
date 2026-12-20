using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // Tracked hulls can pivot in place. The final waypoint can clear
        // one tick before the driver picks up the requested arrival bearing.
        internal bool TurningHull => face!=Vector2.zero || Duty==Duty.Moving && LastOrder==Team.ArrivalOrder;

        internal void TravelWith(Vector2 point,Vector2 forward)
        {
            Previous=Position=Goal=destination=point;
            PreviousFacing=Facing=forward;
            // A turn left over from the approach must not turn a dismount back into the hull.
            Velocity=face=Vector2.zero;
        }
    }

    public sealed partial class Skirmish
    {
        internal int SeatsUsed(Group vehicle) => SeatsTaken(vehicle,reserved:false);
        internal int SeatsReserved(Group vehicle) => SeatsTaken(vehicle,occupied:false);

        // Reservations start at dispatch and become occupied places on the
        // first roll call from the vehicle. Never count the permanent crew.
        int SeatsTaken(Group vehicle,bool occupied=true,bool reserved=true)
        {
            int count=0;
            foreach (var group in Desk(vehicle.Side).Units)
            {
                if (occupied && group.Riding==vehicle) count+=group.Present;
                if (reserved && group.Boarding==vehicle) count+=group.Present;
            }
            return count;
        }

        internal string BoardError(Group squad,Group vehicle,int? free=null)
        {
            if (!Orderable(squad) || !squad.Stats.Human) return "Select an infantry squad";
            if (!Orderable(vehicle) || squad.Side!=vehicle.Side || vehicle.Stats.Seats==0)
                return "Choose a friendly transport";
            if (squad.Boarding==vehicle) return "Already boarding";
            var carrier=Team(vehicle);
            if (PickupBlocked(vehicle,carrier) is string blocked) return blocked;
            if (carrier.Supply!=null && PickupStop(vehicle)) return "Truck on a supply run";
            foreach (ref readonly var member in squad.Reports)
                if (member.Condition==Condition.Unable || member.Duty is Duty.Assisting or Duty.Carrying)
                    return "Finish casualty care before boarding";
            if (squad.Present>(free ?? vehicle.Stats.Seats-SeatsTaken(vehicle)))
                return "Not enough seats for the whole squad";
            return null;
        }

        static bool Parked(Section vehicle)
        {
            var driver=vehicle.Leader;
            return !driver.TravelPending && driver.Velocity.sqrMagnitude<.01f;
        }

        string PickupBlocked(Group vehicle,Section carrier)
        {
            if (Evacuating(vehicle)) return "Return the evacuees to FOB Alder first";
            if (!carrier.Leader.Mobile || carrier.Wiped) return "Transport no longer available";
            if (Unloading(vehicle,carrier) || carrier.Supply?.Stage==SupplyStage.Unloading) return "Vehicle is unloading";
            return null;
        }

        // The last roll call can still say "moving" after arrival. Conversely a
        // move sent this tick can be on the air while the wheels are at rest.
        static bool DeparturePending(Group vehicle,Section carrier) =>
            carrier.AwaitingOrder(vehicle) && vehicle.Order is not (Intent.Hold or Intent.SupplyWait);

        static bool DoorStationary(Section carrier) => Parked(carrier) && !carrier.Leader.TurningHull;

        internal bool PickupStop(Group vehicle)
        {
            var carrier=Team(vehicle);
            return !DoorStationary(carrier) || carrier.InboundOrder || DeparturePending(vehicle,carrier);
        }

        bool transporting;

        internal string Board(Group squad,Group vehicle)
        {
            if (BoardError(squad,vehicle) is string error) return error;
            var team=Team(squad);
            if (PickupStop(vehicle))
            {
                // One driver halt serves every squad. Wait in cover while it
                // travels over the radio and the driver brakes on the real road.
                if (vehicle.Order is not (Intent.Hold or Intent.SupplyWait)) Stop(vehicle);
                // Keep occupied posts. In the field a late halt must not recall a rescuer.
                Transmit(team,Intent.Hold,team.Position,"Wait for "+vehicle.Call,
                    purpose:MovePurpose.Board,finishCare:team.Garrison==null);
            }
            else if (!BoardAtDoor(team,vehicle)) return BlockedDoor;
            squad.Boarding=vehicle;
            transporting=true;
            return null;
        }

        const string BlockedDoor="No clear approach. Move the vehicle into open ground";

        bool BoardAtDoor(Section squad,Group target)
        {
            if (!TransportDoor(Team(target),squad.Leader.Building?.Door ?? squad.Position,out var door)) return false;
            Transmit(squad,Intent.Move,door,"Board "+target.Call,purpose:MovePurpose.Board);
            return true;
        }

        static bool Unloading(Group vehicle,Section carrier) =>
            vehicle.Pending && vehicle.Purpose==MovePurpose.Unload || carrier.Accepted.Purpose==MovePurpose.Unload;

        bool HasRiders(Section carrier)
        {
            foreach (var squad in Teams(carrier.Side))
                if (squad.Riding==carrier && squad.Leader.Aboard) return true;
            return false;
        }

        internal string Unload(Group vehicle)
        {
            if (!Orderable(vehicle) || vehicle.Stats.Seats==0 || SeatsUsed(vehicle)==0)
                return "Select a vehicle carrying troops";
            var carrier=Team(vehicle);
            // The last squad can be on foot before its roll call reaches headquarters.
            if (!HasRiders(carrier)) return "No troops aboard";
            if (Unloading(vehicle,carrier)) return "Already unloading";
            Transmit(carrier,Intent.Hold,vehicle.Position,"Unload",purpose:MovePurpose.Unload);
            transporting=true;
            return null;
        }

        // Resolve against this tick's final hull positions, before sampling sight or fire.
        void MovePassengers()
        {
            if (!transporting) return;
            transporting=false;
            foreach (var force in sides)
            foreach (var squad in Teams(force.Side))
            {
                if (!squad.Stats.Human) continue;
                var group=Desk(squad.Side).Units[squad.Id];
                if (squad.Riding is Section carrier)
                {
                    if (!squad.Leader.Aboard)
                    {
                        squad.Riding=null;
                        group.Boarding=null;
                        continue;
                    }
                    var driver=carrier.Leader;
                    if (carrier.Wiped || !driver.Mobile)
                    {
                        if (Dismount(squad,carrier,true)) continue;
                    }
                    else
                    {
                        foreach (var p in squad.People)
                            if (p.Aboard) p.TravelWith(driver.Position,driver.Facing);
                        squad.Destination=driver.Position;
                        if (Ticks>=squad.NextReport) RadioFor(squad.Side).Report(squad,Supported(squad));
                    }
                }
                else if (group.Boarding is Group target)
                {
                    if (squad.Safe || squad.Wiped) group.Boarding=null;
                    else ApproachTransport(squad,group,target);
                }
                transporting|=squad.Riding!=null || group.Boarding!=null;
            }
            foreach (var driver in vehicles)
            {
                var carrier=driver.Team;
                if (carrier.Stats.Seats==0) continue;
                var vehicle=Desk(carrier.Side).Units[carrier.Id];
                // A radio order can outlive the last passenger, including a wreck bailout.
                if (carrier.AwaitingOrder(vehicle))
                {
                    transporting|=Unloading(vehicle,carrier);
                    continue;
                }
                if (carrier.Accepted.Purpose!=MovePurpose.Unload) continue;
                if (driver.Mobile && !DoorStationary(carrier))
                {
                    transporting=true;
                    continue;
                }
                carrier.Accepted.Purpose=MovePurpose.Other;
                if (!driver.Mobile) continue;
                bool blocked=false;
                foreach (var squad in Teams(carrier.Side))
                    if (squad.Riding==carrier && !Dismount(squad,carrier,false)) blocked=true;
                Debug.Assert(blocked || !HasRiders(carrier));
                if (blocked)
                {
                    carrier.Respond("No room to unload. Move to open ground",OrderReply.Unreachable);
                    carrier.NextReport=Ticks+1;
                }
            }
        }

        void ApproachTransport(Section squad,Group group,Group target)
        {
            var vehicle=Team(target);
            bool leaving=PickupBlocked(target,vehicle)!=null || DeparturePending(target,vehicle);
            bool pending=squad.AwaitingOrder(group);
            if (!pending && (squad.LastOrder!=group.Issued || squad.Accepted.Purpose!=MovePurpose.Board ||
                squad.Reply==OrderReply.Unreachable))
            {
                group.Boarding=null;
                return;
            }
            bool waiting=pending || squad.Accepted.Kind==Intent.Hold;
            void Cancel(string reason)
            {
                // Aid starts during the section step. Supersede either leg
                // before the next radio delivery can release a new patient.
                if (pending)
                {
                    Transmit(squad,Intent.Hold,squad.Position,reason,finishCare:squad.Garrison==null);
                    return;
                }
                group.Boarding=null;
                if (waiting)
                {
                    // The squad may still hold a building. Only cancel the pickup.
                    squad.Accepted.Purpose=MovePurpose.Other;
                    squad.Accepted.Task="Hold";
                }
                else
                {
                    EndApproach(squad);
                    squad.Accepted=default;
                }
                squad.Respond(reason,OrderReply.Unreachable);
                squad.NextReport=Ticks+1;
            }

            if (leaving || !waiting && (!DoorStationary(vehicle) || (vehicle.Position-squad.Destination).sqrMagnitude>36))
            {
                Cancel("Transport no longer available");
                return;
            }

            const float doorReach=1.6f;
            int count=0;
            bool ready=squad.Flight==0;
            var leader=squad.Leader;
            foreach (var p in squad.People)
            {
                if (p.Health==Condition.Dead) continue;
                ++count;
                if (!p.Mobile || p.InCare)
                {
                    Cancel("Boarding stopped for casualty care");
                    return;
                }
                if (waiting) continue;
                if (!p.HasTeamOrder || p.Inside || p.Building!=null) { ready=false; continue; }
                // Once someone is still approaching, only a stranded member can cancel this tick.
                bool stopped=p.Short || p.Duty==Duty.Waiting && !p.TravelPending;
                if (!ready && !stopped) continue;
                float reach=p==leader ? doorReach : 8;
                if ((p.Position-squad.Destination).sqrMagnitude>reach*reach ||
                    !Map.Routes.OpenSegment(p.Position,squad.Destination,Travel.Foot))
                {
                    if (stopped)
                    {
                        Cancel("Squad cannot reach the vehicle");
                        return;
                    }
                    ready=false;
                }
            }
            if (waiting)
            {
                if (pending || !DoorStationary(vehicle) || vehicle.AwaitingOrder(target)) return;
                if (!BoardAtDoor(squad,target)) Cancel(BlockedDoor);
                else group.Boarding=target; // Transmit releases the previous reservation.
                return;
            }
            if (!ready || count==0) return;
            // Recheck the door after radio and walking delays. The driver may
            // have stopped again at a different place before the call arrived.
            if (SeatsTaken(target)-group.Present+count>target.Stats.Seats ||
                !TransportDoor(vehicle,leader.Position,out var door) || (door-leader.Position).sqrMagnitude>doorReach*doorReach)
            {
                Cancel("Boarding space blocked. Reposition and try again");
                return;
            }

            foreach (var p in squad.People)
                if (p.Health!=Condition.Dead && !TransportClear(vehicle,door,approach:p.Position))
                {
                    Cancel("Boarding lane blocked. Reposition and try again");
                    return;
                }

            Debug.Assert(DoorStationary(vehicle) && group.Boarding==target && squad.Riding==null);
            squad.MarchOrder=squad.RunOrder=squad.TrenchOrder=squad.ArrivalOrder=-1;
            squad.Overwatch=false;
            squad.Accepted=default;
            var driver=vehicle.Leader;
            foreach (var p in squad.People)
            {
                if (p.Health==Condition.Dead) continue;
                p.StandDown(Ticks);
                p.InTrench=p.Sheltered=false;
                p.TravelWith(driver.Position,driver.Facing);
            }
            squad.Riding=vehicle;
            squad.Destination=driver.Position;
            squad.Respond("Aboard "+vehicle.Call);
            squad.NextReport=Ticks+1;
        }

        internal bool Dismount(Section squad,Section vehicle,bool emergency)
        {
            System.Span<Vector2> spots=stackalloc Vector2[squad.People.Length];
            if (!ExitSpots(vehicle,squad,spots,emergency)) return false;
            // Publish only a complete landing, before any later freight or
            // production can take one of these positions this tick.
            foreach (var p in squad.People)
                if (p.Health!=Condition.Dead) Map.Routes.Landings.Add(spots[p.Slot]);
            squad.Riding=null;
            Desk(squad.Side).Units[squad.Id].Boarding=null;
            foreach (var p in squad.People)
            {
                if (p.Health==Condition.Dead) continue;
                var at=spots[p.Slot];
                p.TravelWith(at,(at-vehicle.Position).normalized);
                p.NextCheck=Ticks+1;
                if (emergency) p.Suppress(vehicle.Position,1,Ticks);
                squad.LocalReports[p.Slot]=new PersonReport(p,Ticks);
            }
            squad.Destination=squad.Position;
            squad.Accepted=new OrderDetails { Kind=Intent.Hold, OrderedAt=Ticks, Task="Hold", Place=Location(squad.Position,squad.Side) };
            squad.Respond(emergency ? "Transport lost. Taking cover" : "Dismounted");
            squad.NextReport=Ticks+1;
            return true;
        }
    }
}
