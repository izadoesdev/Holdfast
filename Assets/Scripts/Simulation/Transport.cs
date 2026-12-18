using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        internal void TravelWith(Vector2 point,Vector2 forward)
        {
            Previous=Position=Goal=destination=point;
            PreviousFacing=Facing=forward;
            Velocity=Vector2.zero;
        }
    }

    public sealed partial class Skirmish
    {
        internal int SeatsUsed(Group vehicle) => SeatsTaken(vehicle,false);
        internal int SeatsReserved(Group vehicle) => SeatsTaken(vehicle,true);

        // Reservations start at dispatch and become occupied places on the
        // first roll call from the vehicle. Never count the permanent crew.
        int SeatsTaken(Group vehicle,bool inbound)
        {
            int count=0;
            foreach (var group in Desk(vehicle.Side).Units)
                if ((inbound ? group.Boarding : group.Riding)==vehicle) count+=group.Present;
            return count;
        }

        internal string BoardError(Group squad,Group vehicle)
        {
            if (!Orderable(squad) || !squad.Stats.Human) return "Select an infantry squad";
            if (!Orderable(vehicle) || squad.Side!=vehicle.Side || vehicle.Stats.Seats==0)
                return "Choose a friendly transport";
            if (squad.Boarding==vehicle) return "Already boarding";
            if (Evacuating(vehicle)) return "Return the evacuees to FOB Alder first";
            if (vehicle.Supply!=null) return "End the supply run first";
            if (vehicle.ActiveOrder) return "Stop the vehicle to board";
            foreach (ref readonly var member in squad.Reports)
                if (member.Condition==Condition.Unable || member.Duty is Duty.Assisting or Duty.Carrying)
                    return "Finish casualty care before boarding";
            if (squad.Present+SeatsUsed(vehicle)+SeatsReserved(vehicle)>vehicle.Stats.Seats)
                return "Not enough seats for the whole squad";
            return null;
        }

        static bool Parked(Section vehicle) =>
            !vehicle.Leader.TravelPending && vehicle.Leader.Velocity.sqrMagnitude<.01f;

        bool transporting;

        internal string Board(Group squad,Group vehicle)
        {
            if (BoardError(squad,vehicle) is string error) return error;
            var team=Team(squad);
            var carrier=Team(vehicle);
            if (!carrier.Leader.Mobile || !Parked(carrier)) return "Vehicle is no longer parked";
            if (!TransportDoor(carrier,team.Leader.Building?.Door ?? team.Position,out var door))
                return "No clear approach. Move the vehicle into open ground";
            Transmit(team,Intent.Move,door,"Board "+vehicle.Call,purpose:MovePurpose.Board);
            squad.Boarding=vehicle;
            transporting=true;
            return null;
        }

        internal string Unload(Group vehicle)
        {
            if (!Orderable(vehicle) || vehicle.Stats.Seats==0 || SeatsUsed(vehicle)==0)
                return "Select a vehicle carrying troops";
            if (vehicle.Pending && vehicle.Purpose==MovePurpose.Unload) return "Already unloading";
            Transmit(Team(vehicle),Intent.Hold,vehicle.Position,"Unload",purpose:MovePurpose.Unload);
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
                    if (carrier.Wiped || !carrier.Leader.Mobile)
                    {
                        if (Dismount(squad,carrier,true)) continue;
                    }
                    else
                    {
                        foreach (var p in squad.People)
                            if (p.Aboard) p.TravelWith(carrier.Position,carrier.Leader.Facing);
                        squad.Destination=carrier.Position;
                        if (Ticks>=squad.NextReport) RadioFor(squad.Side).Report(squad,Supported(squad));
                    }
                }
                else if (group.Boarding is Group target)
                {
                    if (squad.Safe || squad.Wiped) group.Boarding=null;
                    else if (!squad.AwaitingOrder(group)) ApproachTransport(squad,group,target);
                }
                transporting|=squad.Riding!=null || group.Boarding!=null;
            }
            foreach (var driver in vehicles)
            {
                var carrier=driver.Team;
                if (carrier.Accepted.Purpose!=MovePurpose.Unload || !driver.Mobile || !Parked(carrier) ||
                    carrier.AwaitingOrder(Desk(carrier.Side).Units[carrier.Id])) continue;
                carrier.Accepted.Purpose=MovePurpose.Other;
                bool blocked=false;
                foreach (var squad in Teams(carrier.Side))
                    if (squad.Riding==carrier && !Dismount(squad,carrier,false)) blocked=true;
                if (blocked)
                {
                    carrier.Respond("No room to unload. Move to open ground",OrderReply.Unreachable);
                    carrier.NextReport=Ticks+1;
                }
            }
        }

        void ApproachTransport(Section squad,Group group,Group target)
        {
            if (squad.LastOrder!=group.Issued || squad.Accepted.Purpose!=MovePurpose.Board ||
                squad.Reply==OrderReply.Unreachable)
            {
                group.Boarding=null;
                return;
            }
            var vehicle=Team(target);
            void Cancel(string reason)
            {
                group.Boarding=null;
                EndApproach(squad);
                squad.Accepted=default;
                squad.Respond(reason,OrderReply.Unreachable);
                squad.NextReport=Ticks+1;
            }

            if (!vehicle.Leader.Mobile || !Parked(vehicle) || target.Supply!=null ||
                target.Pending && (target.Order!=Intent.Hold || target.Purpose==MovePurpose.Unload) ||
                (vehicle.Position-squad.Destination).sqrMagnitude>36)
            {
                Cancel("Transport no longer available");
                return;
            }

            const float doorReach=1.6f;
            int count=0;
            bool ready=squad.Flight==0;
            foreach (var p in squad.People)
            {
                if (p.Health==Condition.Dead) continue;
                ++count;
                if (!p.Mobile || p.InCare)
                {
                    Cancel("Boarding stopped for casualty care");
                    return;
                }
                if (!p.HasTeamOrder || p.Inside || p.Building!=null) { ready=false; continue; }
                float reach=p==squad.Leader ? doorReach : 8;
                if ((p.Position-squad.Destination).sqrMagnitude>reach*reach ||
                    !Map.Routes.OpenSegment(p.Position,squad.Destination,Travel.Foot))
                {
                    if (p.Short || !p.TravelPending && p.Duty==Duty.Waiting)
                    {
                        Cancel("Squad cannot reach the vehicle");
                        return;
                    }
                    ready=false;
                }
            }
            if (!ready || count==0) return;
            // Recheck the door after radio and walking delays. The driver may
            // have stopped again at a different place before the call arrived.
            if (SeatsUsed(target)+SeatsReserved(target)-group.Present+count>target.Stats.Seats ||
                !TransportDoor(vehicle,squad.Position,out var door) || (door-squad.Position).sqrMagnitude>doorReach*doorReach)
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

            squad.MarchOrder=squad.RunOrder=squad.TrenchOrder=squad.ArrivalOrder=-1;
            squad.Overwatch=false;
            squad.Accepted=default;
            foreach (var p in squad.People)
            {
                if (p.Health==Condition.Dead) continue;
                p.StandDown(Ticks);
                p.InTrench=p.Sheltered=false;
                p.TravelWith(vehicle.Position,vehicle.Leader.Facing);
            }
            squad.Riding=vehicle;
            squad.Destination=vehicle.Position;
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
