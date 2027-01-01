using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        internal PassengerStop Drop;
        internal PassengerDeparture Departure;
        // One actuator for the entire vehicle, including when two squads share the bed.
        internal int Gate, GateStep;
        internal float Aperture(float fraction) => Gate==0 && GateStep==0 ? 0 :
            (Gate-GateStep*(1-fraction))/OpenTicks;

        internal Vector2 SeatFacing(int seat)
        {
            var forward=Leader.Facing;
            if (seat<0 || !Stats.OpenBed) return forward;
            return Vector2.Perpendicular(forward)*(OnLeft(seat) ? -1 : 1);
        }

        // Which bench a seat is on, and so which half of the tailgate he climbs in over. A single door counts as one half.
        internal bool OnLeft(int seat) => Stats.OpenBed && (Equipment==Faction.FreeTowns ? seat<Stats.Seats/2 : (seat&1)==0);

        internal int OpenTicks => Stats.OpenTicks(Equipment);
        // Boots clear the step while the rest of the climb continues inside.
        internal int StepTicks => Stats.StepTicks;
        internal int NextPass, GateRequest;
        // When the last man in has cleared each half of the opening.
        int sillLeft, sillRight;
        internal bool SillClear(int seat,int tick) => tick>=(OnLeft(seat) ? sillLeft : sillRight);
        internal bool SillsClear(int tick) => tick>=Mathf.Max(sillLeft,sillRight);
        internal void ClimbOver(int seat,int tick)
        {
            if (OnLeft(seat)) sillLeft=tick+Stats.SillTicks;
            else sillRight=tick+Stats.SillTicks;
        }
        internal void HashSills(ref Skirmish.LanHash h) { h.Until(sillLeft); h.Until(sillRight); }
        // When somebody was last on the way to board.
        internal int Awaited=-2;
        internal bool Expects(int tick) => tick<=Awaited+1;
        internal int PickupMove;
        internal Section Pickup;
        // A squad stays with the carrier from the first boarding step until the last passenger is out.
        internal Section Carrier => Riding ?? Pickup;
        internal bool HasPassenger => System.Array.Exists(People,static p=>p.Aboard);

        internal void CancelDropOrder(Group record,int order,string reason,int tick)
        {
            if (record.Issued!=order || !AwaitingOrder(record)) return;
            LastReceived=order;
            Respond(reason,OrderReply.Unreachable);
            NextReport=tick+1;
        }

        internal Vector2[] Landings;
        // The order they had when they last got out in the open. Until the next one they stand round the place.
        internal int GotOut=-1;
        internal int UnloadStart;
        // Keep the original destination while the pilot takes a new order.
        internal Structure DropRoof;
        internal bool Dismounting => Landings!=null || DropRoof!=null;

        internal bool OpenFor(int tick)
        {
            GateRequest=tick;
            return Gate==OpenTicks && tick>=NextPass;
        }

        internal bool AdvanceGate(int tick)
        {
            bool opening=GateRequest==tick;
            if (opening && Gate==0 && Vehicle.Build=="RivalIFV" && Vector2.Dot(Leader.Facing,Leader.TurretFacing)<-.5f)
                return true;
            GateStep=opening ? (Gate<OpenTicks ? 1 : 0) : Gate>0 ? -1 : 0;
            Gate+=GateStep;
            return Gate!=0 || GateStep!=0;
        }
    }

    internal sealed partial class Person
    {
        // The slot is reserved as the climb begins. A negative clock means stepping out.
        internal int Seat=-1, PassageStart;
        internal bool Aboard;
        internal Section Carrier;
        internal Vector2 Doorway;
        internal bool OnVehicleStep(int tick) => PassageStart>0 ||
            PassageStart<0 && tick+PassageStart<Carrier.Stats.LandingTicks;

        internal float Passage(int tick,float fraction)
        {
            if (PassageStart==0) return 0;
            float elapsed=tick-Mathf.Abs(PassageStart)+fraction;
            return Mathf.Sign(PassageStart)*Mathf.Clamp01(elapsed/Carrier.Stats.PassageTicks);
        }

        internal void SeatPassenger(Section vehicle,int seat,int tick,int started=0)
        {
            StandDown(tick);
            InTrench=Sheltered=false;
            Seat=seat;
            Carrier=vehicle;
            PassageStart=started;
            Aboard=true;
            if (seat>=0 && vehicle.Leader.Bench is { } bench) bench[seat]=this;
            TravelWith(vehicle.Position,vehicle.Leader.Facing);
            Team.LocalReports[Slot]=new PersonReport(this,tick);
        }

        internal void ClearSeat()
        {
            if (Seat>=0 && Carrier?.Leader.Bench is { } bench && bench[Seat]==this) bench[Seat]=null;
            Descent=null;
            Seat=-1;
            Aboard=false;
            Carrier=null;
            PassageStart=0;
            Doorway=default;
        }

        internal bool AtTransport => PassageStart!=0 || Team.Accepted.Purpose==MovePurpose.Board && Team.PausedFor!=OrderPause.Boarding &&
            Team.Accepted.Kind==Intent.Move && HasTeamOrder && (Position-Team.Destination).sqrMagnitude<=100;

        // The open hatch is a refuge in its own right. Crawl the last body
        // length under pressure instead of resting at the foot of the ramp.
        internal bool AtRamp => AtTransport && (Team.Destination-Position).sqrMagnitude<=3*3 && PassageStart==0;

        internal void ReachDoor(Battlefield map,Vector2 at)
        {
            if (AtRamp && Duty is Duty.Resting or Duty.SeekingShelter)
            {
                Goal=at;
                Route(map,at,Duty.Moving);
            }
            else if (Goal!=at || !TravelPending) Accept(map,at,Team.LastOrder);
        }

        internal bool TryDoor(Battlefield map,Section vehicle,Vector2 at) =>
            TryApproach(map,at,vehicle);

        int washedUntil;

        // The storm under a low rotor. He runs clear of it if he is on his way, and kneels with his back to it if he waits.
        internal void Buffet(Vector2 rotor,int tick)
        {
            washedUntil=tick+2;
            if (Mobile && QuietAt(tick)) face=(Position-rotor).normalized;
        }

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

    [LanState]
    internal sealed partial class PassengerDeparture
    {
        internal Vector2 Point, Arrival, Entry;
        // Where the vehicle itself is wanted once they are out.
        internal Vector2? Onward;
        // Whoever is aboard then, on a leg of the way or to where they get out.
        internal bool Carries, Passing;
        internal bool Reverse, Run;
        internal int Escort, RiskField;
        internal MovePurpose Purpose;
        [LanLocal("radio wording")] internal string Text;
        internal Structure House;
        internal readonly List<(Group squad,int order,Vector2 walk)> Riders=new();
        // A driver nobody picked, asked only to carry these. With none of them aboard he has no reason to go.
        internal bool Lent;
        // The drive it was on when it stopped to take a squad on. The first new order takes its place.
        internal bool Standing;
        // The place where that drive was to let out some of those aboard.
        internal PassengerStop Stop;
    }

    // The radio already holds each squad's onward order. Only that order belongs
    // to this stop. A later instruction must survive a diversion or a wreck.
    internal sealed partial class PassengerStop
    {
        internal int Order;
        internal Vector2 Point;
        internal Vector2? Onward;
        // Nobody has shot at it for a while. The next round is the start of a fight, not the one they are driving out of.
        internal bool Quiet;
        // Only a bend on the way. They stay aboard there.
        internal bool Passing;
        // An aircraft that stood there already, where it had been told to land. Any other flies home when it is empty.
        internal bool Stays;
        // None named means everybody aboard. The commander tells them where to go.
        internal readonly List<(Group squad,int order)> Riders=new();

        // A new destination changes the walk after this stop. Only the original ticket can be cancelled with the trip.
        internal static bool GetsOut(Group group,int order) => group.Issued==order ||
            group.Order is Intent.Move or Intent.Garrison && group.Purpose!=MovePurpose.Board;

        internal bool Includes(Group group)
        {
            foreach (var (squad,order) in Riders)
                if (group==squad) return GetsOut(group,order);
            return Riders.Count==0;
        }
    }

    public sealed partial class Skirmish
    {
        internal Group DropCarrier(List<Group> selection,List<Group> riders=null)
        {
            if (selection.Count==0) return null;
            var first=selection[0];
            if (selection.Count==1 && first.Seats>0 && SeatsTaken(first)>0)
            {
                if (riders!=null)
                    foreach (var squad in Desk(first.Side).Units)
                        if (squad.Riding==first || squad.Boarding==first) riders.Add(squad);
                return first;
            }
            var carrier=first.Riding ?? first.Boarding;
            // A crew still climbing out of its own wreck is nobody's load.
            if (carrier==null || carrier.Seats==0) return null;
            foreach (var squad in selection) if ((squad.Riding ?? squad.Boarding)!=carrier) return null;
            riders?.AddRange(selection);
            return carrier;
        }

        internal int SeatsUsed(Group vehicle) => SeatsTaken(vehicle,reserved:false);
        internal int SeatsReserved(Group vehicle) => SeatsTaken(vehicle,occupied:false);

        // Reservations start at dispatch and become occupied places on the
        // first roll call from the vehicle. Never count the permanent crew.
        int SeatsTaken(Group vehicle,bool occupied=true,bool reserved=true)
        {
            int count=0;
            foreach (var group in Desk(vehicle.Side).Units)
            {
                if (occupied && group.Riding==vehicle)
                    foreach (ref readonly var rider in group.Reports)
                        if (rider.Aboard) ++count;
                if (reserved && group.Boarding==vehicle) count+=group.Present;
            }
            return count;
        }

        internal string BoardError(Group squad,Group vehicle,int? free=null)
        {
            if (!Able(squad) || !squad.Stats.Human) return "Select an infantry squad";
            if (!Able(vehicle,allowDisabled:true) || squad.Side!=vehicle.Side || vehicle.Seats==0)
                return "Choose a friendly transport";
            if (squad.Boarding==vehicle) return "Already boarding";
            var carrier=Team(vehicle);
            if (PickupBlocked(vehicle,carrier) is string blocked) return blocked;
            if (carrier.Supply!=null && PickupStop(vehicle)) return "Truck on a supply run";
            if (squad.Present>(free ?? vehicle.Seats-SeatsTaken(vehicle)))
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
            if (Evacuating(vehicle)) return vehicle.Disabled ? "Evacuees aboard. Repair, tow or transfer them first" :
                $"Return the evacuees to {Company.Sites[0].Name} first";
            if (!carrier.Leader.Mobile || carrier.Wiped) return "Transport no longer available";
            if (carrier.Leader.Crew.Disabled) return "Repair the transport before boarding";
            // An aircraft finishes that first and then comes for them.
            if (!vehicle.Stats.Helicopter && Unloading(vehicle,carrier) || carrier.Supply?.Stage==SupplyStage.Unloading) return "The vehicle is still unloading";
            return null;
        }

        // The last roll call can still say "moving" after arrival. Conversely a
        // move sent this tick can be on the air while the wheels are at rest.
        static bool DeparturePending(Group vehicle,Section carrier) =>
            carrier.AwaitingOrder(vehicle) && !Halts(vehicle.Order);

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
            if (vehicle.Stats.Helicopter) return BoardAircraft(squad,vehicle);
            var team=Team(squad);
            if (PickupStop(vehicle))
            {
                // One driver halt serves every squad. Wait in cover while it
                // travels over the radio and the driver brakes on the real road.
                if (!Halts(vehicle.Order))
                {
                    var carrier=Team(vehicle);
                    var onward=carrier.Departure ?? DriveUnderWay(vehicle,carrier);
                    carrier.Departure=null;
                    Transmit(carrier,Intent.Hold,vehicle.Position,"Wait for passengers",purpose:MovePurpose.Board);
                    carrier.Departure=onward;
                }
                // Keep occupied posts. In the field a late halt must not recall a rescuer.
                Transmit(team,Intent.Hold,team.Position,"Wait for "+vehicle.Call,
                    purpose:MovePurpose.Board,finishCare:team.Garrison==null);
            }
            else if (!BoardAtDoor(team,vehicle)) return BlockedDoor;
            squad.Boarding=vehicle;
            team.PickupMove=team.DoorBlocked=0;
            transporting=true;
            return null;
        }

        // A move or attack move of the player's goes on once they are in, with the stop it was to make for those already aboard.
        PassengerDeparture DriveUnderWay(Group vehicle,Section carrier)
        {
            if (vehicle.Order!=Intent.Move || vehicle.Purpose is not (MovePurpose.Direct or MovePurpose.Attack) || AwaitingPassengers(vehicle) ||
                !carrier.Leader.TravelPending && !carrier.AwaitingOrder(vehicle)) return null;
            var (run,arrival)=vehicle.PendingMove ?? default;
            var stop=carrier.Drop is { } drop && drop.Order==vehicle.Issued ? drop : null;
            if (stop!=null) carrier.Drop=null;
            return new PassengerDeparture { Standing=true, Stop=stop, Point=stop?.Point ?? vehicle.Destination, Arrival=arrival,
                Reverse=run, Text=vehicle.Details.Task, Purpose=vehicle.Purpose, Escort=vehicle.Details.Escort,
                Entry=vehicle.Details.Entry, RiskField=carrier.RiskOrder==vehicle.Issued ? carrier.RiskField : 0 };
        }

        // A stop that waited with the drive is the driver's again, to go on to or to give up.
        static void ForgetDeparture(Section carrier)
        {
            if (carrier.Departure?.Stop is { } stop) carrier.Drop=stop;
            carrier.Departure=null;
        }

        const string BlockedDoor="No clear approach. Move the vehicle into open ground";
        const int DoorWait=10*Production.TicksPerSecond;

        bool BoardAtDoor(Section squad,Group target,bool told=false)
        {
            if (!TransportDoor(Team(target),squad.Leader.Building?.Door ?? squad.Position,out var door)) return false;
            var record=Desk(squad.Side).Units[squad.Id];
            bool atStop=record.Boarding==target;
            int before=squad.LastOrder;
            Transmit(squad,Intent.Move,door,"Board "+target.Call,run:told,purpose:MovePurpose.Board,told:told);
            // Only the original pickup halt can hand its onward order to the walk to the door.
            if (atStop) KeepPlace(squad,target,before);
            return true;
        }

        // Called closer while it waits to board, a squad keeps its place in what the vehicle does after that.
        void KeepPlace(Section squad,Group target,int order)
        {
            var record=Desk(squad.Side).Units[squad.Id];
            if (Team(target).Departure is { } departure)
                for (int i=0;i<departure.Riders.Count;i++)
                    if (departure.Riders[i].squad==record && departure.Riders[i].order==order)
                        departure.Riders[i]=(record,record.Issued,departure.Riders[i].walk);
        }

        // A squad gathers round the door it was sent to, to climb aboard or to take the vehicle over.
        bool AtDoor(Person p,Vector2 door) => !p.Inside &&
            DistanceSquared(p.Position,door)<=8*8 && Map.Routes.OpenSegment(p.Position,door,Travel.Foot);

        static bool Unloading(Group vehicle,Section carrier) =>
            vehicle.Pending && vehicle.Purpose==MovePurpose.Unload || carrier.Accepted.Purpose==MovePurpose.Unload;

        bool HasRiders(Section carrier)
        {
            foreach (var squad in Teams(carrier.Side))
                if (squad.Carrier==carrier && squad.HasPassenger) return true;
            return false;
        }

        internal string Unload(Group vehicle,bool told=false)
        {
            if (!Able(vehicle,allowDisabled:true) || vehicle.Seats==0 || SeatsUsed(vehicle)==0)
                return "Select a vehicle carrying troops";
            var carrier=Team(vehicle);
            // The last squad can be on foot before its roll call reaches headquarters.
            if (!HasRiders(carrier)) return "Nobody is aboard";
            if (Unloading(vehicle,carrier)) return "Already unloading";
            Transmit(carrier,Intent.Hold,vehicle.Position,"Unload",purpose:MovePurpose.Unload,told:told);
            transporting=true;
            return null;
        }

        internal string DropOff(Group vehicle,List<Group> riders,Vector2 stop,Vector2 walk,Structure house,bool run,List<Vector2> posts=null,bool land=false,
            bool lent=false)
        {
            if (!Orderable(vehicle) || vehicle.Seats==0 || riders==null || riders.Count==0 ||
                !Map.Size.Inside(stop)) return "Select a vehicle with soldiers aboard";
            var carrier=Team(vehicle);
            if (Unloading(vehicle,carrier)) return "Already unloading";
            const string invalid="Choose open ground or an available building for the squad";
            if (posts!=null && (posts.Count!=riders.Count || house!=null) || house is { Holdable:false }) return invalid;
            for (int i=0;i<riders.Count;i++)
            {
                var at=posts?[i] ?? walk;
                if (house==null && (!Map.Size.Inside(at) || !Map.PassableGoal(MoveGoal(at),Travel.Foot))) return invalid;
                var group=riders[i];
                if (!Orderable(group,aboard:true) || group.Side!=vehicle.Side || Team(group).Dismounting ||
                    group.Boarding!=vehicle && (group.Riding!=vehicle || Team(group).Riding!=carrier || !Team(group).HasPassenger))
                    return "Check who is still aboard";
            }

            // They get out beside their own places. Then the vehicle goes on to its own.
            Vector2? onward=null;
            if (posts!=null && !vehicle.Stats.Helicopter)
            {
                Vector2 middle=default;
                foreach (var post in posts) middle+=post/posts.Count;
                var door=DoorStop(vehicle,stop,middle);
                if (door!=stop) (stop,onward)=(door,stop);
            }
            // Straight to where the ropes hang over the roof, not to the house and from there to it.
            if (vehicle.Stats.Helicopter && !land && Map.StructureAt(stop,0) is { RoofAccess:true } roof)
            {
                if (!RoofReach(carrier,roof)) return RopesShort;
                stop=roof.RopeDrop.middle-Helicopters.Broadside(carrier,stop,(stop-carrier.Position).normalized)*vehicle.Vehicle.Plates.Rope.Forward;
            }
            else if (land) { }
            else if (RopeStop(vehicle,stop) is Vector2 clear) stop=clear;
            else return RopesBlocked;
            if ((land ? Land(vehicle,stop,"Set down") : DirectedMove(vehicle,stop)) is string error) return error;
            EndDrop(carrier,"New place to get out");
            var departure=carrier.Departure;
            if (departure!=null) (departure.House,departure.Run,departure.Onward,departure.Lent)=(house,run,onward,lent);
            for (int i=0;i<riders.Count;i++)
            {
                var group=riders[i];
                var at=posts?[i] ?? walk;
                if (departure!=null) departure.Riders.Add((group,group.Issued,at));
                else SendRider(vehicle,group,group.Issued,at,house,run,onward);
            }
            transporting=true;
            return null;
        }

        void SendRider(Group vehicle,Group group,int order,Vector2 walk,Structure house,bool run,Vector2? onward)
        {
            var carrier=Team(vehicle);
            if (Team(group).Riding!=carrier || !PassengerStop.GetsOut(group,order)) return;
            // Sent no further than the ring they run to off the ropes, they are there. An order to walk would call all of them
            // back in under the aircraft to one spot.
            bool there=house==null && vehicle.Stats.Helicopter && DistanceSquared(walk,vehicle.Destination)<=RopeRing(vehicle.Vehicle)*RopeRing(vehicle.Vehicle);
            if (group.Issued==order && !there)
            {
                if ((house!=null ? GarrisonOrder(group,house) : DirectedMove(group,walk,run))!=null) return;
                order=group.Issued;
            }
            carrier.Drop??=new PassengerStop { Order=vehicle.Issued, Point=vehicle.Destination, Onward=onward,
                Stays=vehicle.Purpose==MovePurpose.Land && !carrier.Leader.Airborne && DistanceSquared(vehicle.Destination,carrier.Position)<1 };
            carrier.Drop.Riders.Add((group,order));
        }

        void SetDrop(Group vehicle,bool passing)
        {
            var carrier=Team(vehicle);
            if (vehicle.Stats.Helicopter) return;
            if (carrier.Departure is { } departure) { (departure.Carries,departure.Passing)=(true,passing); return; }
            EndDrop(carrier,"New place to get out");
            carrier.Drop=new PassengerStop { Order=vehicle.Issued, Point=vehicle.Destination, Passing=passing };
            transporting=true;
        }

        void Depart(Section carrier,Group vehicle,PassengerDeparture departure)
        {
            // A cancelled pickup releases the reservation before the last passenger steps back out.
            foreach (var squad in Teams(carrier.Side))
                if (squad.Pickup==carrier) return;
            ForgetDeparture(carrier);
            if (carrier.Wiped || !Able(vehicle) || departure.Lent && !HasRiders(carrier)) return;
            Transmit(carrier,Intent.Move,departure.Point,departure.Text,run:departure.Reverse,arrival:departure.Arrival,
                purpose:departure.Purpose,escort:departure.Escort,approach:(default,departure.Entry,false),
                // The computer's lifts go on their own trips without a word.
                waited:departure.Purpose is MovePurpose.Direct or MovePurpose.Attack);
            vehicle.PendingMove=(departure.Reverse,departure.Arrival);
            if (departure.Stop is { } stop) stop.Order=vehicle.Issued;
            if (departure.RiskField!=0) (carrier.RiskOrder,carrier.RiskField)=(vehicle.Issued,departure.RiskField);
            if (departure.Carries) SetDrop(vehicle,departure.Passing);
            foreach (var (group,order,walk) in departure.Riders)
                SendRider(vehicle,group,order,walk,departure.House,departure.Run,departure.Onward);
        }

        void EndDrop(Section carrier,string reason)
        {
            if (carrier.Drop is not { } drop) return;
            carrier.Drop=null;
            // Never turn a cancelled squad-only unload into an unload of the entire vehicle.
            if (carrier.LastOrder==drop.Order && carrier.Accepted.Purpose==MovePurpose.Unload)
                carrier.Accepted=default;
            foreach (var (group,order) in drop.Riders)
            {
                var squad=Team(group);
                if (squad.Riding==carrier) squad.CancelDropOrder(group,order,reason,Ticks);
            }
        }

        void ApproachDrop(Section carrier,Group vehicle,PassengerStop drop)
        {
            var driver=carrier.Leader;
            if (driver.Flight!=null && LettingDown(carrier)) return;
            if (vehicle.Issued!=drop.Order || !driver.Mobile || driver.Crew.Disabled || driver.Flight is { Unpowered:true })
            {
                const string reason="They stay aboard";
                if (vehicle.Purpose==MovePurpose.Unload) carrier.CancelDropOrder(vehicle,drop.Order,reason,Ticks);
                EndDrop(carrier,reason);
                return;
            }
            bool shotAt=Ticks<driver.ShelterCrewUntil;
            drop.Quiet|=!shotAt;
            bool contact=driver.Flight==null && drop.Quiet && shotAt && !carrier.AwaitingOrder(vehicle) && carrier.LastOrder==drop.Order &&
                carrier.Accepted.Purpose!=MovePurpose.Unload;
            // Called home on the way, it goes on to the stop once it is filled up.
            if (carrier.AwaitingOrder(vehicle) || !contact && carrier.PausedFor>=OrderPause.Rearming) return;
            // In the air it has to be the place that was chosen. On the ground the hull stops where it fits, and the squad
            // walks on from there. Held up on the way, they stay aboard until it goes on.
            bool flies=driver.Flight!=null;
            if (carrier.LastOrder!=drop.Order || flies && (driver.Short || driver.Stalled ||
                carrier.Accepted.Kind==Intent.Move && driver.Goal!=drop.Point))
            {
                EndDrop(carrier,"No way to the place to get out. Choose another");
                return;
            }
            // Coming down. If the place is taken it moves over to another.
            if (carrier.Accepted.Purpose==MovePurpose.Unload || driver.Airborne && driver.Flight.Land) return;
            bool arriving=driver.Airborne && carrier.Accepted.Kind==Intent.Move && Helicopters.Arriving(driver);
            if (!arriving && !contact && (drop.Passing || !DoorStationary(carrier) || Helicopters.Queues(driver))) return;
            if (flies && !arriving && (carrier.Accepted.Kind!=Intent.Move || driver.Duty==Duty.Holding ||
                (driver.Position-drop.Point).sqrMagnitude>=1))
            {
                EndDrop(carrier,"Stopped early. Choose another place to get out");
                return;
            }
            if (drop.Riders.Count==0 ? HasRiders(carrier) : drop.Riders.Exists(r=>PassengerStop.GetsOut(r.squad,r.order) && Team(r.squad).Riding==carrier))
            {
                // Whoever flew here to land with them needs no word for it once it is down.
                if (Unload(vehicle,told:!driver.Airborne) is string error) EndDrop(carrier,error);
                else drop.Order=vehicle.Issued;
            }
            else carrier.Drop=null;
        }

        // Resolve against final hull positions, before sight and fire. A radio
        // report changes squad ownership only at the end of a transfer.
        void MovePassengers()
        {
            StepRopes();
            StepFlightOrders();
            if (!transporting) return;
            // Only a pass that got through may find that nobody rides any more. Broken off, it is tried again in the next step.
            bool riding=false;
            for (int i=0;i<rosters.Length;i++)
            foreach (var squad in rosters[i])
            {
                if (!squad.Stats.Human) continue;
                var group=desks[i].Units[squad.Id];
                var vehicle=squad.Carrier;
                if (vehicle!=null)
                {
                    var driver=vehicle.Leader;
                    bool emergency=vehicle.Wiped || !driver.Mobile;
                    bool cancelled=squad.Pickup!=null && group.Boarding!=desks[i].Units[vehicle.Id];
                    foreach (var p in squad.People)
                    {
                        if (p.Carrier==null) continue;
                        if (p.Descent!=null) ContinueSlide(p,emergency || !driver.HoldsRope(p.Descent));
                        else if (p.Aboard)
                        {
                            p.TravelWith(driver.Position,driver.Facing);
                            // StepSection skips passengers. A casualty keeps his seat even after bleeding out.
                            p.Bleed(Map,Ticks);
                            if (cancelled || emergency || Ticks-p.PassageStart>=vehicle.Stats.PassageTicks)
                                p.PassageStart=0;
                        }
                        else if (p.PassageStart>0)
                        {
                            if (!p.Mobile || cancelled || emergency) p.ClearSeat();
                            else if (Ticks-p.PassageStart>=vehicle.StepTicks)
                                p.SeatPassenger(vehicle,p.Seat,Ticks,p.PassageStart);
                        }
                    }
                    if (squad.Leader is { Aboard:true, LeftHull:{} left } climber && left==driver)
                    {
                        if (Ticks>=climber.Lands) JumpDown(climber);
                    }
                    else if (squad.Dismounting || cancelled || emergency)
                    {
                        // The carrier pass below owns the result of an active unload, including a blocked exit.
                        if (cancelled || emergency ||
                            vehicle.Accepted.Purpose!=MovePurpose.Unload || vehicle.AwaitingOrder(desks[i].Units[vehicle.Id]))
                            Dismount(squad,vehicle,emergency);
                    }
                    else if (squad.Riding!=null)
                    {
                        squad.Destination=driver.Position;
                        // A fresh order can retry a blocked stop. Orders given on the road still wait for the driver.
                        if (group.OrderDue==Ticks && squad.AwaitingOrder(group) && group.Order is Intent.Move or Intent.Garrison)
                            RetryExit(vehicle,squad,group);
                        if (Ticks>=squad.NextReport) radios[i].Report(squad,Supported(squad));
                    }
                }
                if (squad.Riding==null && !squad.Dismounting && group.Boarding is Group target)
                {
                    if (squad.Safe || squad.Wiped) group.Boarding=null;
                    else ApproachTransport(squad,group,target);
                }
                riding|=squad.Carrier!=null || group.Boarding!=null;
            }
            foreach (var driver in vehicles)
            {
                var carrier=driver.Team;
                if (carrier.Stats.Seats==0) continue;
                var vehicle=Desk(carrier.Side).Units[carrier.Id];
                if (carrier.Departure is { } departure && !AwaitingPassengers(vehicle)) Depart(carrier,vehicle,departure);
                if (carrier.Drop is { } drop) ApproachDrop(carrier,vehicle,drop);
                if (carrier.AwaitingOrder(vehicle)) riding|=Unloading(vehicle,carrier) || vehicle.Purpose==MovePurpose.Board;
                // The pickup brake, like an unload, ends with the last reservation. A player Hold stays.
                else if (carrier.Accepted.Purpose==MovePurpose.Board && !AwaitingPassengers(vehicle))
                {
                    carrier.Accepted=default;
                    carrier.NextReport=Ticks+1;
                }
                else if (carrier.Accepted.Purpose==MovePurpose.Unload)
                {
                    bool unloading=false,blocked=false;
                    if (driver.Mobile && !DoorStationary(carrier) && !(driver.Airborne && driver.Flight.Land))
                    {
                        unloading=true;
                        // The doors are open before it stands.
                        if (driver.Airborne) carrier.GateRequest=Ticks;
                    }
                    else if (driver.Mobile)
                        foreach (var squad in Teams(carrier.Side))
                        {
                            if (!Leaving(squad,carrier)) continue;
                            if (Dismount(squad,carrier,false))
                                unloading|=squad.Riding==carrier;
                            else
                            {
                                blocked=true;
                                if (driver.Airborne) { unloading=false; break; }
                            }
                        }
                    if (blocked && !unloading)
                        unloading=driver.Airborne ? MoveRopes(carrier) : PullClear(carrier);
                    if (!unloading)
                    {
                        // Done, and the stop with it. Whoever leads the side can send him on.
                        string reason=blocked ? Refusal(carrier) : null;
                        carrier.Accepted=default;
                        if (blocked)
                        {
                            carrier.Respond(reason,OrderReply.Unreachable);
                            // The drop is over for every squad aboard, also for one that had only just started.
                            if (driver.Airborne)
                                foreach (var squad in Teams(carrier.Side))
                                    if (squad.Riding==carrier && squad.Dismounting) Dismount(squad,carrier,false);
                            if (driver.Airborne && carrier.Drop!=null && !driver.Flight.Unpowered && !driver.Flight.Land)
                            {
                                carrier.Destination=driver.Goal=Helicopters.RecoveryPoint(driver,reserve:true);
                                driver.Flight.Land=true;
                            }
                            EndDrop(carrier,reason);
                        }
                        else
                        {
                            // Let out early or beside their place, he goes on to his own. The desk sends its trucks on itself.
                            var done=driver.Flight==null && carrier.Drop is { Riders: { Count:>0 } } ? carrier.Drop : null;
                            bool home=driver.Flight!=null && carrier.Drop is { Stays:false };
                            carrier.Drop=null;
                            if (home) FlyHome(vehicle,carrier);
                            if ((done?.Onward ?? done?.Point) is Vector2 post && !At(carrier.Position,post)) Transmit(carrier,Intent.Move,post,"Move",purpose:MovePurpose.Direct);
                        }
                        carrier.NextReport=Ticks+1;
                    }
                    riding|=unloading;
                }
                if (AtTheDoors(carrier)) carrier.GateRequest=Ticks;
                riding|=carrier.AdvanceGate(Ticks);
            }
            transporting=riding;
        }

        // The crew has the doors open as it touches down, for those aboard and for those who wait beside it.
        bool AtTheDoors(Section carrier)
        {
            var driver=carrier.Leader;
            if (driver.Flight is not { } flight || !driver.Mobile || flight.Unpowered) return false;
            if (!driver.Airborne) return Down(carrier) && carrier.Expects(Ticks);
            return flight.Land && driver.Position==driver.Goal && flight.Height<=Laws.Descent*carrier.OpenTicks*Step &&
                (carrier.Expects(Ticks) || carrier.Drop!=null && HasRiders(carrier));
        }

        bool Leaving(Section squad,Section carrier) => squad.Riding==carrier &&
            (carrier.Drop==null || squad.Dismounting || carrier.Drop.Includes(Desk(squad.Side).Units[squad.Id]));

        void RetryExit(Section carrier,Section squad,Group group)
        {
            var vehicle=Desk(carrier.Side).Units[carrier.Id];
            if (carrier.Stats.Helicopter || carrier.Drop!=null || !DoorStationary(carrier) ||
                carrier.AwaitingOrder(vehicle) || AwaitingPassengers(vehicle) || Unloading(vehicle,carrier)) return;
            if (ExitSpots(carrier,squad,stackalloc Vector2[squad.People.Length],false) &&
                carrier.Reply!=OrderReply.Unreachable) return;
            if (Unload(vehicle) is string error) squad.CancelDropOrder(group,group.Issued,error,Ticks);
            else
            {
                carrier.Drop=new PassengerStop { Order=vehicle.Issued, Point=carrier.Position };
                carrier.Drop.Riders.Add((group,group.Issued));
            }
        }

        // Where a driver lets people out who are bound for there: the nearest place with room round all his doors, on his
        // side of it. His own place serves if it is as near. With no such place he stops where he is wanted.
        internal Vector2 DoorStop(Group vehicle,Vector2 own,Vector2 goal)
        {
            var carrier=Team(vehicle);
            float reach=DoorReach(carrier);
            var near=Vector2.MoveTowards(goal,vehicle.Position,reach);
            if ((own-goal).sqrMagnitude<=4*reach*reach && RoomAt(carrier,own,own-vehicle.Position)) return own;
            return DoorRoom(carrier,vehicle.Position,near,out var stop) ? stop : own;
        }

        bool DoorRoom(Section carrier,Vector2 from,Vector2 near,out Vector2 stop,System.Predicate<Vector2> exits=null) =>
            Map.Routes.NearestReachable(from,near,Travel.Wheel,out stop,accept:p=>
                (p-from).sqrMagnitude>StepReach*StepReach && RoomAt(carrier,p,p-from) && exits?.Invoke(p)!=false);

        bool RoomAt(Section carrier,Vector2 at,Vector2 way)
        {
            var nose=way==Vector2.zero ? carrier.Leader.Facing : way.normalized;
            // Before the first step nobody has taken the wheel yet.
            return Roomy(carrier,at,nose) && (carrier.Leader.Driver is not { } driver || Map.Routes.WreckClear(driver,at,nose)) &&
                !Taken(carrier,new Routes.Strip(at,nose,Routes.WreckSize(carrier)));
        }

        // A driver can back into the stop. Allow for the first step at either end.
        bool Roomy(Section carrier,Vector2 at,Vector2 nose) => !Map.Routes.Hits(at,nose,Vector2.one*(DoorReach(carrier)+StepReach));

        bool PullClear(Section carrier)
        {
            var driver=carrier.Leader;
            // One local manoeuvre under the same unload order. Never drive with someone on the step.
            if (!carrier.Holding || driver.Flight!=null || driver.Crew.Disabled) return false;
            if (!carrier.SillsClear(Ticks)) return true;
            var nav=Map.Routes;
            var start=driver.Position;
            var reach=2*DoorReach(carrier);
            bool near=nav.NearestReachable(start,start,Travel.Wheel,out var stop,Mathf.CeilToInt(reach),Clear);
            // Boxed in here, he drives on to the nearest place with room on every side.
            if (!near && !DoorRoom(carrier,start,start,out stop,p=>Exits(p,(p-start).normalized,true))) return false;
            carrier.Accepted.Kind=Intent.Move;
            carrier.Destination=stop;
            carrier.Heading=near ? Nose(stop-start) : Vector2.zero;
            if (near && driver.Tracked) carrier.ArrivalOrder=carrier.LastOrder;
            if (near && Reverse(stop-start)) carrier.RunOrder=carrier.LastOrder;
            if (!driver.Accept(Map,stop,carrier.LastOrder)) return false;
            carrier.Respond("Moving to clear the exit");
            carrier.NextReport=Ticks+1;
            return true;

            // Back into nearby gaps behind the hull to keep the ramp on the same side.
            bool Reverse(Vector2 leg) => Vector2.Dot(leg,driver.Facing)<0;
            Vector2 Nose(Vector2 leg) => Reverse(leg) ? -leg.normalized : leg.normalized;

            bool Clear(Vector2 at)
            {
                var leg=at-start;
                if (leg.sqrMagnitude<StepReach*StepReach || leg.sqrMagnitude>reach*reach) return false;
                if (!driver.Tracked && WheelSteer.OffLock(start,Reverse(leg) ? -driver.Facing : driver.Facing,at,driver.Axles)) return false;
                var nose=Nose(leg);
                if (!nav.WreckClear(driver.Driver,at,nose) || !nav.Fits(start,at,driver.Driver.Half.y,driver.Tracked) ||
                    !nav.ParkedClear(start,at,Travel.Wheel,driver.Driver) ||
                    Taken(carrier,new Routes.Strip(at,nose,driver.Driver.Half))) return false;
                return Exits(at,nose,false);
            }

            bool Exits(Vector2 at,Vector2 nose,bool ground)
            {
                System.Span<Vector2> taken=stackalloc Vector2[carrier.Stats.SeatsFor(carrier.Equipment)];
                int used=0;
                foreach (var squad in Teams(carrier.Side))
                {
                    if (!Leaving(squad,carrier) || !squad.HasPassenger) continue;
                    System.Span<Vector2> spots=stackalloc Vector2[squad.People.Length];
                    if (!ExitSpots(carrier,squad,spots,false,false,at,nose,ground,taken[..used])) return false;
                    foreach (var p in squad.People) if (p.Aboard && p.Seat>=0) taken[used++]=spots[p.Slot];
                }
                return used>0;
            }
        }

        int FreeSeat(Section vehicle)
        {
            int occupied=0;
            foreach (var team in Teams(vehicle.Side))
                if (team.Carrier==vehicle)
                    foreach (var p in team.People)
                        if (p.Seat>=0) occupied|=1<<p.Seat;
            // On the side where nobody is climbing in, if there is a seat.
            int free=-1;
            for (int seat=0;seat<vehicle.Stats.SeatsFor(vehicle.Equipment);seat++)
                if ((occupied&(1<<seat))==0)
                {
                    if (vehicle.SillClear(seat,Ticks)) return seat;
                    if (free<0) free=seat;
                }
            return free;
        }

        void ApproachTransport(Section squad,Group group,Group target)
        {
            var vehicle=Team(target);
            bool pending=squad.AwaitingOrder(group);
            if (!pending && (squad.LastOrder!=group.Issued || squad.Accepted.Purpose!=MovePurpose.Board ||
                squad.Reply==OrderReply.Unreachable))
            {
                group.Boarding=null;
                return;
            }
            // Told to come to where an aircraft lands, they are not at its door yet.
            bool coming=vehicle.Stats.Helicopter && squad.PickupMove!=0;
            bool waiting=pending || coming || squad.Accepted.Kind==Intent.Hold;
            void Cancel(string reason)
            {
                squad.PickupMove=squad.DoorBlocked=0;
                group.Boarding=null;
                // A call to board that is still on the air is turned down, and the squad keeps to the order before.
                if (pending) squad.LastReceived=group.Issued;
                else
                {
                    // The squad may still hold a building. Only cancel the pickup.
                    if (!waiting) EndApproach(squad);
                    squad.Accepted=default;
                }
                squad.Respond(reason,OrderReply.Unreachable);
                squad.NextReport=Ticks+1;
            }

            // Only our own pickup move keeps the reservation. A driver's new
            // order still cancels it, even before the radio delivers the order.
            bool meeting=squad.PickupMove!=0 && squad.PickupMove==target.Issued;
            if (PickupBlocked(target,vehicle)!=null || !meeting && vehicle.Leader.Airborne || !meeting && (squad.PickupMove!=0 ||
                DeparturePending(target,vehicle) || !waiting && (!DoorStationary(vehicle) ||
                (vehicle.Position-squad.Destination).magnitude>DoorReach(vehicle))))
            {
                Cancel("Transport no longer available");
                return;
            }
            vehicle.Awaited=Ticks;
            if (meeting && (vehicle.AwaitingOrder(target) || (coming ? !Down(vehicle) : !DoorStationary(vehicle))))
            {
                if (coming && !pending) StepUp(squad,vehicle);
                return;
            }

            if (System.Array.Exists(squad.People,static p=>p.Health!=Condition.Dead && !p.Aboard && (!p.Mobile || p.InCare)))
            {
                // Those on foot see to the wounded man and then go on. Somebody has to be left who can, and nobody waits
                // for a man another unit took away. A call still on the air keeps the seats meanwhile.
                bool tended=System.Array.Exists(squad.People,static p=>p.Mobile && !p.Aboard && p.Duty!=Duty.Evacuated) &&
                    !System.Array.Exists(squad.People,static p=>p.Health!=Condition.Dead && (p.Recovered || p.Duty==Duty.Evacuated && p.Helper?.Team!=p.Team));
                if (!tended || !pending && !squad.PauseOrder(OrderPause.Boarding,Ticks)) Cancel("Boarding stopped for casualty care");
                return;
            }
            if (squad.ResumeOrder(OrderPause.Boarding,Ticks)) squad.DoorBlocked=0;

            Vector2 door=squad.Destination;
            Person first=null,following=null,last=null,stranded=null;
            int outside=0,seated=0,failed=0;
            float nearest=float.MaxValue,second=float.MaxValue;
            foreach (var p in squad.People)
            {
                if (p.Health==Condition.Dead) continue;
                if (p.Aboard)
                {
                    if (p.PassageStart==0) ++seated;
                    else ++outside;
                    continue;
                }
                ++outside;
                if (waiting || !p.HasTeamOrder || p.Building!=null || p.PassageStart>0) continue;
                if (!p.NextAtDoor(door,second,Ticks)) continue;
                bool retry=meeting && squad.DoorBlocked==0 || p.Short && !p.Walking;
                // Round the rear corner before turning in. A direct leg from the
                // side can leave a man's shoulder pinned against the bodywork.
                var forward=vehicle.Leader.Facing;
                if (!retry && squad.DoorBlocked==0 && !vehicle.Stats.Helicopter && vehicle.Stats!=Profile.FieldBus && p.AtTransport &&
                    (p.Position-door).sqrMagnitude>StepReach*StepReach && Vector2.Dot(p.Position-door,forward)>.65f)
                {
                    var across=Vector2.Perpendicular(forward);
                    var corner=door+across*(Mathf.Sign(Vector2.Dot(p.Position-door,across))*(Routes.WreckSize(vehicle).y+1));
                    if (Map.Routes.OpenSegment(corner,door,Travel.Foot) && Map.Routes.ParkedClear(corner,door,Travel.Foot))
                    {
                        p.ReachDoor(Map,corner);
                        continue;
                    }
                }
                // A man can finish his walk to a waiting place and still have no way to the door.
                if (retry || !Map.Routes.OpenSegment(p.Position,door,Travel.Foot) || !Map.Routes.ParkedClear(p.Position,door,Travel.Foot))
                {
                    if (p.Walking && !retry) last=p;
                    else
                    {
                        if (stranded==null || (p.Position-door).sqrMagnitude<(stranded.Position-door).sqrMagnitude)
                            stranded=p;
                        ++failed;
                    }
                    continue;
                }
                last=p;
                float distance=(p.Position-door).magnitude;
                if (distance<nearest-.1f)
                {
                    following=first;
                    second=nearest;
                    first=p;
                    nearest=distance;
                }
                else { following=p; second=distance; }
            }
            if (waiting)
            {
                if (pending || !DoorStationary(vehicle) || vehicle.AwaitingOrder(target)) return;
                // They see it stand there with its doors open.
                if (!BoardAtDoor(squad,target,told:coming)) Cancel(BlockedDoor);
                else
                {
                    group.Boarding=target;
                    squad.PickupMove=0;
                }
                return;
            }

            if (outside==0 && seated>0)
            {
                FinishBoarding(squad,vehicle);
                // The crew counts them in. Nobody waits for a roll call to know that the last man is aboard.
                Desk(squad.Side).Receive(new RollCall(squad,Ticks,FieldStation(squad)),Ticks);
                return;
            }
            // Several people can be cut off together. Finish the file that can
            // still reach the gate, then recover the nearest blocked man first.
            if (failed==outside) last=stranded;
            if (last!=null && nearest>StepReach && (failed==outside || failed==outside-1 && squad.DoorBlocked!=0))
            {
                bool known=squad.DoorBlocked!=0;
                if (known && (last.Walking || Ticks%10!=0) || !Map.Routes.DetourSpare) return;
                // The others stood in his way or at the nearer door. Once they are aboard he goes again, to either.
                bool other=TransportDoor(vehicle,last.Position,out var nearer,walker:last) && nearer!=squad.Destination;
                if (other) squad.Destination=nearer;
                if (!known) squad.DoorBlocked=Ticks;
                if (other || !known && last.Short) last.ReachDoor(Map,squad.Destination);
                if (last.Walking || Ticks-squad.DoorBlocked<5*Production.TicksPerSecond) return;
                // A parked aircraft cannot drive round an obstacle to collect a straggler.
                if (vehicle.Stats.Helicopter || meeting || !MeetWalker(target,vehicle,last)) Cancel("One man can't reach us");
                return;
            }
            if (first==null || nearest>10)
            {
                if (squad.Pickup!=null) vehicle.GateRequest=Ticks;
                return;
            }
            bool free=vehicle.OpenFor(Ticks);
            if (following!=null && second>1.3f) following.ReachDoor(Map,door);
            if (nearest>StepReach)
            {
                first.ReachDoor(Map,door);
                if (first.Walking) return;
            }
            else if (free && TransportClear(vehicle,door,approach:first.Position))
            {
                int seat=FreeSeat(vehicle);
                if (seat<0) { Cancel("No seats left"); return; }
                if (!vehicle.SillClear(seat,Ticks)) return;
                first.StandDown(Ticks);
                first.Carrier=vehicle;
                first.Seat=seat;
                first.Doorway=door;
                first.PassageStart=Ticks;
                first.Stance=Stance.Stand;
                first.TurnOnFoot(vehicle.Position-first.Position);
                squad.Pickup=vehicle;
                squad.DoorBlocked=0;
                vehicle.ClimbOver(seat,Ticks);
                return;
            }
            if (!free) return;
            if (squad.DoorBlocked==0) squad.DoorBlocked=Ticks;
            if (Ticks-squad.DoorBlocked>=DoorWait) Cancel(BlockedDoor);
        }

        bool MeetWalker(Group target,Section vehicle,Person man)
        {
            // Never move a shared step out from under another file.
            foreach (var other in Desk(target.Side).Units)
                if (other.Id!=man.Team.Id && other.Boarding==target) return false;
            var nav=Map.Routes;
            var driver=vehicle.Leader;
            var half=Routes.WreckSize(vehicle);
            System.Span<Vector2> stops=stackalloc Vector2[16];
            int count=0;
            for (int i=0;i<stops.Length;i++)
            {
                var aim=man.Position+Person.Rotate(driver.Facing,45*Production.Spread(i%8))*(half.x+DoorGap+i/8*4);
                if (!nav.NearestReachable(driver.Position,aim,Travel.Wheel,out var at,25)) continue;
                float distance=(at-man.Position).sqrMagnitude;
                if (distance>25*25 || (at-driver.Position).sqrMagnitude is <4 or >25*25 ||
                    !nav.Free(at,Travel.Wheel) || !Map.ClearPlot(at,half.magnitude) ||
                    !nav.ParkedClear(at,at,Travel.Wheel,driver.Driver) ||
                    Taken(vehicle,new Routes.Strip(at,(at-driver.Position).normalized,half))) continue;
                int j=count;
                while (j>0 && (stops[j-1]-man.Position).sqrMagnitude>distance) --j;
                if (j>0 && stops[j-1]==at) continue;
                for (int k=count++;k>j;k--) stops[k]=stops[k-1];
                stops[j]=at;
            }
            for (int i=0;i<count;i++)
            {
                var at=stops[i];
                if (!nav.Plan(driver.Position,at,Travel.Wheel,guidePath,true)) continue;
                var from=driver.Position;
                for (int j=guidePath.Count-1;j>=0;j--)
                    if ((guidePath[j]-at).sqrMagnitude>=16) { from=guidePath[j]; break; }
                var bearing=(at-from).normalized;
                var door=Threshold(vehicle,false,at,bearing);
                if (!nav.WreckClear(driver.Driver,at,bearing) ||
                    !nav.Plan(man.Position,door,Travel.Foot,guidePath,true)) continue;
                from=man.Position;
                foreach (var step in guidePath)
                {
                    if (!nav.ParkedClear(from,step,Travel.Foot,driver.Driver) ||
                        new Routes.Strip(from,step,BodyGap*.5f).Touches(at,bearing,half)) break;
                    from=step;
                }
                if (from!=door) continue;
                if (MoveOrder(target,at,false,default,null,pickup:true)!=null) return false;
                man.EndApproach(Map);
                man.Team.DoorBlocked=0;
                man.Team.PickupMove=target.Issued;
                return true;
            }
            return false;
        }

        // Why the rest of them are still aboard.
        string Refusal(Section carrier)
        {
            var roof=carrier.Leader.Airborne && carrier.Accepted.Building is int id ? Map.Structures[id] : null;
            int side=carrier.Side;
            return carrier.Leader.Flight is { Land:true } ? "Had to turn back. The rest stay aboard" :
                roof==null ? (carrier.Leader.Airborne ? RopesBlocked : "Exit blocked. Stop farther back on open ground") :
                roof.RoofFight(side)==RoofState.Lost ? "Roof lost. The rest stay aboard" :
                !roof.RoofOpen(side) ? (roof.Contested ? "Fight at the door of " : "No way in from the roof of ")+roof.Name :
                (roof.Hostile(side) ? "Enemy on the roof of " : "No room in ")+roof.Name;
        }

        // Work down each bench from the gate. Two seats in the same row keep squad order.
        internal static bool LeavesBefore(VehicleSpec vehicle,int seat,int slot,int otherSeat,int otherSlot)
        {
            var walk=vehicle.Plates.TailgateWalk;
            if (walk!=null && walk[seat]!=walk[otherSeat]) return walk[seat]<walk[otherSeat];
            return slot<otherSlot;
        }

        internal bool Dismount(Section squad,Section vehicle,bool emergency)
        {
            // Wait for the sliding hull to stop before choosing ground beside it.
            if (emergency && vehicle.Leader.Driver is { Coasting:true } && vehicle.Leader.HullPresent) return true;
            bool abort=squad.Pickup!=null;
            if (squad.DropRoof!=null && !vehicle.Leader.Airborne)
            {
                foreach (var p in squad.People) if (p.Aboard) p.Abandon();
                if (System.Array.Exists(squad.People,static p=>p.Descent!=null)) return true;
                squad.DropRoof=null;
            }
            if (!squad.Dismounting && squad.HasPassenger)
            {
                if (!emergency && vehicle.Leader.Airborne && vehicle.Accepted.Purpose==MovePurpose.Unload &&
                    vehicle.Accepted.Building is int id)
                {
                    squad.DropRoof=Map.Structures[id];
                    // The crew says what it has seen while the doors open and the drop can still be called off.
                    if (ForecastLanding(Desk(vehicle.Side).Units[vehicle.Id]) is { Stop:StormForecast.Bar.None, Known:true } odds)
                        vehicle.Respond("Over "+squad.DropRoof.Name+". "+odds.Text);
                }
                else
                {
                    var spots=new Vector2[squad.People.Length];
                    if (!ExitSpots(vehicle,squad,spots,emergency)) return false;
                    squad.Landings=spots;
                    // The way they once walked says nothing here. Each looks out from where he got off.
                    squad.Heading=default;
                    squad.GotOut=squad.LastOrder;
                    squad.UnloadStart=Ticks;
                }
            }
            Person next=null;
            Structure landed=null;
            bool stepping=false;
            foreach (var p in squad.People)
            {
                if (p.Aboard)
                {
                    if (squad.Landings!=null) Map.Routes.Landings.Add(squad.Landings[p.Slot]);
                    if (next==null || !emergency && LeavesBefore(vehicle.Vehicle,p.Seat,p.Slot,next.Seat,next.Slot)) next=p;
                }
                else if (p.Descent!=null) stepping=true;
                else if (p.Inside && p.Building==squad.DropRoof) landed=p.Building;
                else if (p.PassageStart<0)
                {
                    if (Ticks+p.PassageStart>=vehicle.Stats.PassageTicks || !p.Mobile) p.ClearSeat();
                    else stepping=true;
                }
            }
            if (next==null && !stepping)
            {
                squad.Riding=squad.Pickup=null;
                squad.Landings=null;
                squad.DropRoof=null;
                squad.PickupMove=squad.DoorBlocked=0;
                if (!abort)
                {
                    Desk(squad.Side).Units[squad.Id].Boarding=null;
                    squad.Garrison=landed;
                    squad.Destination=landed?.Door ?? squad.Position;
                    // On open ground they are without an order again. Only the player gives Hold.
                    squad.Accepted=landed==null ? default : new OrderDetails { Kind=Intent.Garrison, Building=landed.Id,
                        OrderedAt=Ticks, Task="Hold "+landed.Name, Place=Location(squad.Destination,squad.Side) };
                    squad.Respond(emergency ? "Transport lost. Taking cover" : "Dismounted");
                }
                squad.NextReport=Ticks+1;
                return true;
            }
            bool BlockedExit()
            {
                if (stepping) return true;
                squad.DropRoof=null;
                squad.Landings=null;
                squad.DoorBlocked=0;
                return false;
            }
            if (vehicle.Leader.Airborne)
            {
                if (!emergency && Lower(squad,vehicle)) return true;
                if (squad.DropRoof!=null)
                    foreach (var rider in squad.People) if (rider.Aboard) rider.Abandon();
                return BlockedExit();
            }
            if (!emergency && !(vehicle.OpenFor(Ticks) && vehicle.SillsClear(Ticks)) || next==null || Ticks<vehicle.NextPass) return true;
            // Stand up and walk to the hinge while the gate opens. A wreck has no orderly queue.
            if (!emergency && vehicle.Vehicle.Plates.TailgateWalk!=null &&
                Ticks-squad.UnloadStart<vehicle.Vehicle.ToGateTicks(next.Seat)) return true;

            var goal=squad.Landings[next.Slot];
            if (TransportDoor(vehicle,default,out var at,exit:true,next)) squad.DoorBlocked=0;
            else
            {
                if (squad.DoorBlocked==0) squad.DoorBlocked=Ticks;
                if (!emergency && !abort && vehicle.Accepted.Purpose==MovePurpose.Unload &&
                    !TransportDoor(vehicle,default,out _,true,null,vehicle.Position,vehicle.Leader.Facing,true)) return BlockedExit();
                if (!emergency && Ticks-squad.DoorBlocked<DoorWait) return true;
                // A wreck may have blocked the ramp, or somebody stands on the step and stays: a man whose squad broke off boarding
                // has no reason to move. Use the closest free side of the hull.
                float best=float.MaxValue;
                var origin=at;
                for (int side=0;side<3;side++)
                for (int file=0;file<5;file++)
                {
                    var escape=TransportPoint(vehicle,side,file);
                    float distance=(escape-origin).sqrMagnitude;
                    if (distance>=best || !TransportClear(vehicle,escape,emergency) || !Map.StepClear(next,escape)) continue;
                    best=distance;
                    at=escape;
                }
                if (best==float.MaxValue)
                {
                    if (!emergency) return abort || BlockedExit();
                    var man=next;
                    if (!BesideWreck(vehicle.Position,p=>Map.StepClear(man,p),out at)) return true;
                }
            }
            // Keep the rig slot until the boot has left its step. The berth
            // remains unavailable to a second squad during this descent.
            next.Aboard=false;
            next.Doorway=at;
            next.PassageStart=-Ticks;
            next.TravelWith(at,(goal-at).normalized);
            next.NextCheck=Ticks+1;
            if (next.Mobile) next.Accept(Map,goal,squad.LastOrder);
            if (emergency) next.Suppress(vehicle.Position,1,Ticks);
            squad.LocalReports[next.Slot]=new PersonReport(next,Ticks);
            vehicle.NextPass=Ticks+(emergency ? 5 : vehicle.StepTicks);
            return true;
        }

        // Out of a lost vehicle, and away from it before he looks where to go.
        void JumpDown(Person man)
        {
            var squad=man.Team;
            var foot=man.Doorway;
            var away=man.LeftHull.ExitFacing(foot);
            man.ClearSeat();
            man.TravelWith(foot,away);
            man.NextCheck=Ticks+1;
            squad.Riding=null;
            squad.Destination=foot;
            CrewCall(man);
            if (man.Rescues && !CanFetch(man)) man.LeftHull.Rescuer=null;
            if (!man.Rescues) RunFromHull(man);
            squad.NextReport=Ticks+1;
        }

        // It got in before anybody was looking: made up with the vehicle, or before the battle.
        void SeatAboard(Section squad,Section vehicle)
        {
            if (squad.Stats==Profile.Crewman)
            {
                squad.Leader.Experience=vehicle.Leader.Experience;
                squad.Leader.SeatPassenger(vehicle,-1,Ticks);
            }
            else foreach (var p in squad.People) p.SeatPassenger(vehicle,p.Slot,Ticks);
            FinishBoarding(squad,vehicle);
        }

        void FinishBoarding(Section squad,Section vehicle)
        {
            transporting=true;
            squad.MarchOrder=squad.RunOrder=squad.TrenchOrder=squad.ArrivalOrder=-1;
            squad.Overwatch=false;
            squad.Accepted=default;
            squad.Riding=vehicle;
            squad.Pickup=null;
            squad.PickupMove=squad.DoorBlocked=0;
            squad.Destination=vehicle.Position;
            squad.Respond("Aboard "+vehicle.Call);
            squad.NextReport=Ticks+1;
        }

        // Boarding and repairs use the same four hull faces. Length includes the overhang.
        static Vector2 HullEdge(Section vehicle,int face,float gap,out Vector2 normal,out float span)
        {
            var hull=vehicle.Leader;
            var half=Routes.WreckSize(vehicle);
            bool end=face is 0 or 3;
            normal=end ? hull.Facing*(face==0 ? -1 : 1) : Vector2.Perpendicular(hull.Facing)*(face==1 ? 1 : -1);
            span=end ? half.y : half.x;
            return hull.Position+normal*((end ? half.x : half.y)+gap);
        }

        static Vector2 TransportPoint(Section vehicle,int face,int file)
        {
            var edge=HullEdge(vehicle,face,DoorGap,out var normal,out _);
            return edge+Vector2.Perpendicular(normal)*(Production.Spread(file)*1.5f);
        }

        const float DoorGap=1.1f, StepReach=1.05f;

        // The outer place at the rear door, and a little more for a hull that settles after stopping.
        static float DoorReach(Section vehicle) =>
            new Vector2(Routes.WreckSize(vehicle).x+DoorGap,1.5f).magnitude+.7f;

        bool TransportClear(Section vehicle,Vector2 point,bool escape=false,Vector2? approach=null,bool ground=false)
        {
            var start=approach??vehicle.Position;
            var roads=Map.Routes;
            if (!Map.PassableGoal(point,Travel.Foot) || !roads.OpenSegment(start,point,Travel.Foot)) return false;
            float radius=BodyGap*.5f;
            var walk=new Routes.Strip(start,point,radius,radius);
            if (!escape)
            {
                if (roads.BadLanding(point) || Map.CutWeight(point)>.45f) return false;
                // Whoever stands or drives there now may be gone by the time it matters.
                if (ground) return true;
                if (roads.ApproachTaken(walk,null)) return false;
                foreach (var street in roads.Streets)
                    if (street!=vehicle.Leader.Driver && street.StreetBlocks(walk.Center,walk.Axis,walk.Half)) return false;
            }

            // Vehicles move after passengers. Include the braking run and a
            // launch from rest, using the live gear even on reversing strokes.
            bool Blocks(float top,Vector2 half,Vector2 at,Vector2 facing,bool moving,bool reverse,float speed,RoadUser driver=null)
            {
                if (escape || !moving) return walk.Touches(at,facing,half);
                float travel=Routes.StoppingDistance(speed,VehicleLibrary.ServiceBrake)+Mathf.Max(speed,top)*Step;
                var leg=facing*(reverse ? -travel : travel);
                if (walk.Touches(at+leg*.5f,facing,Routes.Sweep(half,facing,leg))) return true;
                if (driver==null || !driver.TruckSweep) return false;
                var delta=Battlefield.NearestOnLine(at,start,point)-at;
                var axis=reverse ? -facing : facing;
                return driver.CanSweepBody(Vector2.Dot(delta,axis),Vector2.Dot(delta,Vector2.Perpendicular(axis)),
                    half+Vector2.one*radius,driver.TruckTravelBound);
            }
            foreach (var other in vehicles)
            {
                if (other.Team==vehicle || other.Airborne || !other.HullPresent) continue;
                bool moving=!escape && other.Mobile && other.TravelPending;
                if (Blocks(other.Team.Speed,Routes.WreckSize(other.Team),other.Position,other.Facing,moving,moving && other.Backing,
                    moving ? other.Velocity.magnitude : 0,other.Driver)) return false;
            }
            foreach (var side in sides)
            {
                var truck=side.Inbound;
                if (!escape && truck.Reserved(walk.Center,walk.Axis,walk.Half)) return false;
                if (truck.Visible && Blocks(Profile.Roster[(int)Role.Hauler].Speed,Routes.WreckSize(Role.Hauler),truck.Position,truck.Direction,true,
                    truck.State==Freight.Homebound,truck.Speed)) return false;
            }
            return true;
        }

        // Front and middle kerb doors on the bus. The low paired hatches
        // either side of an engine cover have no usable opening at the centre.
        static Vector2 Threshold(Section vehicle,bool exit,Vector2 at,Vector2 forward)
        {
            var left=Vector2.Perpendicular(forward);
            if (vehicle.Stats.Helicopter)
                return at+forward*vehicle.Vehicle.Plates.Rope.Forward+left*(Routes.WreckSize(vehicle).y+DoorGap);
            if (vehicle.Stats==Profile.FieldBus)
                return at+forward*(exit ? -1.1585f : 3.6575f)-left*(Routes.WreckSize(vehicle).y+DoorGap);
            float lane=vehicle.Vehicle.Build switch { "RivalIFV"=>.347f, "FreeIFV"=>.464f, _=>0 };
            return at-forward*(Routes.WreckSize(vehicle).x+DoorGap)+left*lane;
        }

        // Approach the clear edge of a wide tailgate when its centre faces broken ground.
        internal bool TransportDoor(Section vehicle,Vector2 from,out Vector2 door,bool exit=false,Person walker=null) =>
            TransportDoor(vehicle,from,out door,exit,walker,vehicle.Position,vehicle.Leader.Facing,false);

        bool TransportDoor(Section vehicle,Vector2 from,out Vector2 door,bool exit,Person walker,Vector2 at,Vector2 facing,bool ground)
        {
            var centre=Threshold(vehicle,exit,at,facing);
            var across=Vector2.Perpendicular(facing);
            bool air=vehicle.Stats.Helicopter, bus=vehicle.Stats==Profile.FieldBus;
            float width=Routes.WreckSize(vehicle).y;
            float near=!exit && walker!=null && Vector2.Dot(from-centre,across)<0 ? -1 : 1;
            int count=air ? 2 : bus ? (exit || walker!=null ? 2 : 1) : vehicle.Stats.PassageTicks==30 ? 8 : 6;
            door=centre;
            for (int i=0;i<count;i++)
            {
                if (air)
                {
                    bool left=exit || Vector2.Dot(from-at,across)>=0;
                    door=(i==0)==left ? centre : centre-across*(2*(width+DoorGap));
                }
                else if (bus) door=i==0 ? centre : Threshold(vehicle,!exit,at,facing);
                else
                {
                    // An open bed can also be reached over a rear corner beside a crater.
                    float side=i>=6 ? (i==6 ? 1 : -1)*(width+DoorGap) : Production.Spread(i%3)*(width-.5f);
                    door=centre+across*(side*near)+(i>=6 ? facing*DoorGap : i>=3 ? facing*.5f : default);
                }
                if (walker!=null && !Map.StepClear(walker,door) || !TransportClear(vehicle,door,approach:air ? door : at,ground:ground)) continue;
                if (exit || (walker!=null ? walker.TryDoor(Map,vehicle,door) : Map.Routes.Reachable(from,door,Travel.Foot))) return true;
            }
            return false;
        }

        // Forecast from the reported approach. At the stop the driver knows which way the hull actually faces.
        internal bool DropClear(Group group,Vector2 at)
        {
            var vehicle=Team(group);
            if (group.Stats.Lift) return RopesClear(vehicle,at);
            var nose=at==group.Position ? group.Reports[0].Facing : (at-group.Position).normalized;
            if (at!=group.Position && !Roomy(vehicle,at,nose)) return false;
            // Count the people themselves. A squad picked up in a hurry can be more than there are seats.
            int used=0;
            foreach (var squad in Teams(vehicle.Side))
                if (squad.Riding==vehicle) used+=squad.People.Length;
            System.Span<Vector2> taken=stackalloc Vector2[used];
            used=0;
            foreach (var squad in Teams(vehicle.Side))
            {
                // A crewman climbing out of the cab has his own exit, even before the loss reaches the desk.
                if (squad.Riding!=vehicle || squad.Leader.LeftHull==vehicle.Leader || !squad.HasPassenger) continue;
                System.Span<Vector2> spots=stackalloc Vector2[squad.People.Length];
                if (!ExitSpots(vehicle,squad,spots,false,false,at,nose,true,taken[..used])) return false;
                foreach (var p in squad.People) if (p.Aboard) taken[used++]=spots[p.Slot];
            }
            return true;
        }

        internal bool ExitSpots(Section vehicle,Section squad,System.Span<Vector2> spots,bool emergency) =>
            ExitSpots(vehicle,squad,spots,emergency,vehicle.Leader.Airborne && !emergency,vehicle.Position,vehicle.Leader.Facing);

        // Clear of the rotor on every side.
        static float RopeRing(VehicleSpec vehicle) => vehicle.Airframe.Radius+2;

        // For ropes also at a place it hasn't reached, there by the ground alone or by everybody who is on it now.
        bool ExitSpots(Section vehicle,Section squad,System.Span<Vector2> spots,bool emergency,bool ropes,Vector2 hover,Vector2 nose,bool ground=false,
            System.ReadOnlySpan<Vector2> earlier=default)
        {
            Vector2 door=default;
            if (!ropes && !TransportDoor(vehicle,default,out door,true,null,hover,nose,ground) && !emergency) return false;
            var outwards=vehicle.Stats==Profile.FieldBus ? -Vector2.Perpendicular(nose) : -nose;
            var across=Vector2.Perpendicular(outwards);
            int rank=0;
            foreach (var p in squad.People)
            {
                if (!p.Aboard) continue;
                bool placed=false;
                // Send each file away from its own rope, without crossing under the other one.
                if (ropes)
                {
                    int line=rank%2+1;
                    door=RopePoint(vehicle,hover,nose,line,out outwards);
                    across=nose;
                    if (!RopeReaches(vehicle,hover,door+outwards*Laws.RopeGrip,ground)) return false;
                }
                // Fan out left, right. Keep the walk clear as well as its end.
                for (int attempt=0;attempt<(emergency ? 72 : ropes ? 42 : 36);attempt++)
                {
                    int pair=attempt/2;
                    int sign=((rank+attempt)&1)==0 ? -1 : 1;
                    // The first file fans wide. Those following can clear the
                    // step without running through a man at his firing place.
                    // Off the ropes they first run clear of the rotor, into an even ring around the aircraft.
                    int ring=pair/3-(ropes ? 1 : 0);
                    float extent=ring<0 ? RopeRing(vehicle.Vehicle) : ring==0 ? 6 : ring==1 ? 3 : 6+1.6f*(ring-1);
                    float angle=ring<0 ? (pair==0 ? 1.05f : pair==1 ? .21f : .63f) : (3-pair%3)*.46f;
                    var point=(ring<0 ? hover : door)+(outwards*BattleMath.Cos(angle)+across*(sign*BattleMath.Sin(angle)))*extent;
                    if (!TransportClear(vehicle,point,emergency,door,ground) || !ground && !Map.RoomFor(p,point) || Taken(p,point,outwards,spots,earlier) ||
                        ropes && !Map.Routes.OpenSegment(door+outwards*Laws.RopeGrip,point,Travel.Foot)) continue;
                    spots[p.Slot]=point;
                    placed=true;
                    ++rank;
                    break;
                }
                if (placed) continue;
                if (!emergency) return false;
                var (man,axis,taken)=(p,outwards,spots.ToArray());
                if (!BesideWreck(vehicle.Position,at=>Map.RoomFor(man,at) && !Taken(man,at,axis,taken),out spots[p.Slot])) return false;
                ++rank;
            }
            return rank>0;

            bool Taken(Person p,Vector2 point,Vector2 axis,System.ReadOnlySpan<Vector2> spots,System.ReadOnlySpan<Vector2> reserved=default)
            {
                foreach (var other in reserved)
                    if ((other-point).sqrMagnitude<Battlefield.SlotGapSquared) return true;
                for (int i=0;i<p.Slot;i++)
                    if ((spots[i]-point).sqrMagnitude<Battlefield.SlotGapSquared) return true;
                return !ground && Map.Routes.HitsLanding(point,axis,Vector2.one*BodyGap);
            }
        }

        // An aircraft can come down on a house or between walls, with no way out on any side of the hull. Whoever lives
        // climbs out to the nearest open ground. He would sit in the wreck for the rest of the match.
        bool BesideWreck(Vector2 wreck,System.Predicate<Vector2> clear,out Vector2 spot)
        {
            spot=default;
            return Map.Routes.Nearest(wreck,Travel.Foot,out var open,48) &&
                Map.Routes.NearestReachable(open,wreck,Travel.Foot,out spot,48,clear);
        }
    }
}
