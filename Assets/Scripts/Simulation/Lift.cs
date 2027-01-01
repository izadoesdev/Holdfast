using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A squad rides when that beats walking. The doors, seats, halts and radio
    // delays are the ones a player gets, and only roll calls move a trip along.
    // Whatever has the seats fetches people, each at its own speed, and closes the ring round a quiet town. A truck
    // then comes back for the next squad. A vehicle with a gun does it while nothing keeps it where it is, and
    // supports the town it drove to. Whoever looks down a road or into a block for the others goes on foot.
    public sealed partial class Commander
    {
        enum Leg { Meet, Board, Drive, Unload, Patrol, Return }

        sealed class Lift : Trip
        {
            public readonly List<(Group squad,int block)> Riders=new(2);
            public Leg Leg;
            // The town they go to, or -1 for the last stop held.
            public int Town, Since;
            // Where the truck stops for its riders, then where it sets them down, and the bend on the way there.
            public Vector2 Meet, Drop, Via;
            public readonly List<Vector2> Missed=new();
            // Seconds by which the squad on the march was past the driver each time he had stopped for it.
            public float Late;
            // A covered drop for a raid or observation post, independent of the town blocks.
            public (Vector2 at,int house)? Raid;
        }

        // The side's own map of friendly ground, drawn from its reports.
        internal ControlHistory HeldGround;
        // Whether the ground leaves room for everyone aboard to get out.
        internal System.Func<Group,Vector2,bool> DropClear;
        // A stopped report can arrive while the driver is still braking or turning.
        [LanLocal("Bound from the match before each review")] internal System.Func<Group,bool> NeedsPickupStop;
        bool Parked(Group truck) => !truck.EnRoute && NeedsPickupStop?.Invoke(truck)!=true;
        // A truck needs room behind it, an aircraft with people aboard room for its ropes.
        Group Loaded(Group vehicle) => desk.Units.Exists(g=>g.Riding==vehicle) ? vehicle : null;

        const float AirTransferSeconds=15;
        // Set down this near a town nobody can drive into, they walk instead of waiting for the road.
        const float LastStretch=270;
        const float HailRange=45;
        // Whichever way a truck ends up facing, its men land about this far from the middle of it.
        internal const float Tailgate=9;
        // What a march averages between towns, bends and halts included. For a drive ask DriveTime.
        internal static float MarchPace(Profile who) => .76f*who.Speed;
        // The driver comes up, takes them aboard and brings them there.
        float RideTime(Vector2 from,Group truck,Vector2 to,int riders) =>
            truck.Stats.Lift ? DriveTime(truck,truck.Position,from)+DriveTime(truck,from,to)+AirTransferSeconds :
                truck.RideTime(map.Routes,own,riders,from,to,byRoad:false);
        // The driver waits half a minute for the last man. A squad further off would miss the ride.
        const int BoardingTime=30*Production.TicksPerSecond;
        const float LongestWalk=50;

        Vector2 Goal(int town,int block) => town<0 ? Gathering : towns[town].BlockCenter(block);

        Vector2 Goal(Lift lift) => lift.Raid?.at ?? (lift.Town<0 ? Gathering : towns[lift.Town].Center);

        Vector2? DropPoint(Lift lift) => lift.Raid is { } raid ? DropPoint(lift.Who,raid.at) : DropPoint(lift.Who,lift.Town,lift.Riders[0].block);
        Vector2? DropPoint(Group vehicle,Vector2 near) => Hidden(near,vehicle.Position,100,room:Tailgate,carrier:Loaded(vehicle));

        Lift LiftOf(Group vehicle) => TripOf(vehicle) as Lift;

        // The trip this squad has a seat on.
        // Asked many times in every review: plain loops, so asking makes nothing to sweep up.
        Lift SeatOf(Group squad)
        {
            foreach (var trip in trips)
                if (trip is Lift lift)
                    foreach (var rider in lift.Riders)
                        if (rider.squad==squad) return lift;
            return null;
        }
        bool Riding(Group squad) => SeatOf(squad)!=null;
        internal bool RidingTo(int squad,int town) => SeatOf(desk.Units[squad])?.Town==town;

        // The driver could not take them. Walk this one instead of asking again.
        internal void BoardResult(int squad,string error)
        {
            if (error==null) return;
            Notes(squad).AfootUntil=now+BoardingTime;
            foreach (var trip in trips) (trip as Lift)?.Riders.RemoveAll(r=>r.squad.Id==squad);
        }

        // Reinforcements on their way in from the road, still without an order.
        static bool Arriving(Group g) => g.EnRoute && g.Issued==0 && !g.Order.HasValue && g.Stats.Human;

        internal static bool FitToRide(Group g)
        {
            foreach (ref readonly var p in g.Reports)
                if (p.Condition==Condition.Unable) return false;
            return !OnDuty(g);
        }

        static int PassengerCount(Lift lift)
        {
            int seats=0;
            foreach (var (squad,_) in lift.Riders) seats+=squad.Present;
            return seats;
        }

        // A vehicle of ours with seats that runs and can be spared, whatever it is doing at the moment. An ambulance
        // keeps its seats for the wounded.
        bool Roadworthy(Group g) => g.Seats>0 && !g.Stats.Helicopter && g.Stats.Travel==Travel.Wheel && g.Role!=Role.Ambulance && !Evacuates(g) &&
            g.Ready && Heard(g) && g.Party<0 && !g.Damaged && !PlayerOrder(g) && Spared(g);

        // Nothing keeps it where it is. A gun stays with the squads it escorts, and with a town until that is ours and quiet.
        internal bool Spared(Group g) => !g.Stats.DirectArmor || g.Id!=attack.Escort && !Repairing(g) && SupportingTown(g)<0;

        // On the way to an attack on a base only trucks carry: a gun out as a taxi is missing from the attack.
        bool CanDrive(Group g) => (towns.Count>0 || !g.Stats.DirectArmor) && Roadworthy(g) && g.Supply==null && !g.Pending && !g.Busy && !g.Contact &&
            TripOf(g) is null or Lift { Leg:Leg.Return } or Run { For:{ Kind:Service.Standby } } && !Refilling(g) && !MendsFirst(g);

        bool CanFly(Group v) => v.Ready && Heard(v) && !v.Pending && !v.Busy && !v.EnRoute && !v.Damaged &&
            !PlayerOrder(v) && TripOf(v)==null;

        float PickupTime(Group g,Vector2 from,Group v,Vector2 goal)
        {
            if (!v.Stats.Lift) return CanDrive(v) ? RideTime(from,v,goal,g.Present) : float.PositiveInfinity;
            // It lands beside them, wherever they are.
            return CanFly(v) ? AirTransferSeconds+RideTime(from,v,goal,g.Present) : float.PositiveInfinity;
        }

        // The truck leaves whatever it was doing for this trip.
        Lift Book(Group truck,int town,Leg leg,Vector2 meet,Vector2? drop=null)
        {
            armour.Remove(truck);
            var lift=new Lift { Who=truck,Town=town,Leg=leg,Meet=meet,Drop=drop ?? meet,Since=now };
            Give(lift);
            return lift;
        }

        // The driver goes to meet this squad there.
        void Fetch(Lift lift,Group squad,Vector2 at)
        {
            lift.Meet=at;
            QueueTask(lift.Who,new Direction(lift.Who.Id,at,"Pick up "+squad.Call));
        }

        // The nearest place to stop that a truck gets to without crossing a fight.
        bool CanMeet(Group truck,Vector2 near,out Vector2 at) =>
            map.Routes.NearestReachable(truck.Position,near,Travel.Wheel,out at,16) && Unseen(truck.Position,at);

        // A squad that is being made up, or on its way to be, counts on this one: on an ambulance for its wounded, on a
        // truck for people, rounds and the ride back. Whoever else stands near is free to go.
        bool Refilling(Group vehicle)
        {
            foreach (var g in desk.Units)
                if (g.Ready && g.Stats.Human && Notes(g).Recovering is { } visit &&
                    (g.Wounded>0 && Treats(visit.at,out var station) && station==vehicle ||
                     (g.Wounded==0 || g.Dead>0 || g.LowAmmo) && Serves(visit.at,false,out var truck) && truck==vehicle)) return true;
            return false;
        }

        // Set down beside the post, or well short of a town that is not quiet. Both armies reach the
        // crossroads together, so stop where the junction and the road beyond it have no view of the truck.
        Vector2? DropPoint(Group vehicle,int index,int block)
        {
            var at=Goal(index,block);
            if (index<0)
                return Hidden(picture.Danger(at)>0 ? Vector2.MoveTowards(at,vehicle.Position,Person.RifleRange) : at,vehicle.Position,100,room:Tailgate,carrier:Loaded(vehicle));
            var town=towns[index];
            if (!Quiet(index) || picture.Danger(at)>0 || picture.Bled(town.Center))
                at=Vector2.MoveTowards(town.Center,vehicle.Position,Town.SearchRadius+45);
            return Hidden(at,vehicle.Position,100,FarRoad(index),room:Tailgate,carrier:Loaded(vehicle));
        }

        // Not the enemy's, and nobody fights over it or comes for it.
        bool Quiet(int index) => (towns[index].Owner==0 || towns[index].Owner==own.Alliance) && !views[index].Challenged &&
            !views[index].Seen.approach.HasValue;

        // Where the other army comes into the crossroads. A driver, or a squad crossing to a doorway,
        // keeps out of sight of it until the town is ours.
        Vector2? FarRoad(int index) => Crossroads(index) && towns[index].Owner!=own.Alliance ?
            Vector2.MoveTowards(towns[index].Center,EnemyYard(towns[index].Center),20) : null;

        // A new squad can wait several reviews for its first destination and safe drop.
        bool HasMountedSquad(Group carrier)
        {
            foreach (var squad in desk.Units)
                if (squad.Riding==carrier && squad.Ready && squad.Issued==0) return true;
            return false;
        }

        bool MountedArrival(Group g) => g.Issued==0 && g.Ready && g.Riding is Group carrier &&
            carrier.AllowsDispatch && !PlayerOrder(carrier) && LiftOf(carrier)==null;

        // Book a seat for a squad that would otherwise march. The caller has already chosen its post.
        bool Ride(Group g,int index,int block)
        {
            if (g.Riding is Group carrier)
            {
                if (DropPoint(carrier,index,block) is not Vector2 stop) return false;
                var trip=Book(carrier,index,Leg.Drive,carrier.Position,stop);
                trip.Riders.Add((g,block));
                Carry(trip);
                return true;
            }
            if (!g.Stats.CanCapture || g.EnRoute && !Arriving(g) || !MayRide(g)) return false;
            var from=Departure(g);
            var goal=Goal(index,block);
            float march=Walk(g,from,Edge(index,from,goal)), best=march;
            Lift share=null;
            foreach (var trip in trips)
            {
                if (trip is not Lift lift || lift.Leg>Leg.Board || lift.Town!=index) continue;
                int riders=PassengerCount(lift)+g.Present;
                if (riders>lift.Who.Seats) continue;
                float walk=Walk(g,from,lift.Meet);
                if (walk>LongestWalk) continue;
                float time=Mathf.Max(walk,DriveTime(lift.Who,lift.Who.Position,lift.Meet))+DriveTime(lift.Who,lift.Meet,lift.Drop)+Walk(g,lift.Drop,Edge(index,lift.Drop,goal));
                if (!lift.Who.Stats.Lift) time+=lift.Who.TransferSeconds(riders,own,lift.Meet);
                if (time>=best) continue;
                best=time;
                share=lift;
            }
            if (share==null)
            {
                var driver=Driver(g,from,at=>Edge(index,at,goal),best,v=>DropPoint(v,index,block),out var meet,out var drop,out bool beside);
                if (driver==null) return TurnRound(g,index,block,march);
                share=Book(driver,index,beside ? Leg.Board : Leg.Meet,meet,drop);
                if (!beside) Fetch(share,g,meet);
            }
            share.Riders.Add((g,block));
            if (share.Leg==Leg.Board) CallAboard(share,g);
            return true;
        }

        // A squad counts from the first block it sets foot in.
        Vector2 Edge(int index,Vector2 from,Vector2 goal)
        {
            if (index<0) return goal;
            while (from!=goal && !towns[index].Contains(from)) from=Vector2.MoveTowards(from,goal,5);
            return from;
        }

        bool MayRide(Group g) => (g.Stats.CanCapture || g.Stats.PilotsDrone) && now>=Notes(g).AfootUntil && FitToRide(g);

        // Who gets this squad there soonest, where they meet and where it gets out.
        Group Driver(Group g,Vector2 from,System.Func<Vector2,Vector2> goal,float best,System.Func<Group,Vector2?> stopOf,out Vector2 meet,out Vector2 drop,out bool beside)
        {
            Group driver=null;
            (meet,drop,beside)=(default,default,false);
            foreach (var v in desk.Units)
            {
                if (v.Seats<Mathf.Max(1,g.Present)) continue;
                // Whoever is on the march is met where he will be by then. A squad
                // that would stand waiting sets off instead, and the truck catches up with it.
                var at=g.EnRoute && !v.Stats.Lift ? Ahead(g,v) : from;
                float time=PickupTime(g,at,v,goal(at));
                if (time>=best || stopOf(v) is not Vector2 stop || !Unseen(v.Position,at)) continue;
                var pickup=v.Stats.Lift ? at : v.Position;
                bool close=v.Stats.Lift || (pickup-at).sqrMagnitude<=40*40 && Parked(v);
                if (!close && !ParkBeside(v,at,out pickup)) continue;
                // It could win at best. Now by the road the driver takes, with the walks at both ends.
                if (!v.Stats.Lift)
                {
                    float after=Walk(g,stop,goal(stop)), before=close ? Walk(g,at,pickup) : 0;
                    time=v.RideTime(map.Routes,own,g.Present,pickup,stop,byRoad:true,most:best-after-before)+after+before;
                    if (time>=best) continue;
                }
                best=time;
                driver=v;
                (meet,drop,beside)=(pickup,stop,close);
            }
            return driver;
        }

        // A raid team is worth its price only near its target. It gets out where nobody reported sees it and sneaks on from there.
        bool RideToRaid(Group g,Direction raid)
        {
            var from=Departure(g);
            if (g.Riding!=null || !MayRide(g)) return false;
            if (Driver(g,from,_=>raid.Point,Walk(g,from,raid.Point),v=>DropPoint(v,raid.Point),out var meet,out var drop,out bool beside) is not Group driver) return false;
            var lift=Book(driver,-1,beside ? Leg.Board : Leg.Meet,meet,drop);
            lift.Raid=(raid.Point,raid.Building);
            lift.Riders.Add((g,-1));
            if (beside) CallAboard(lift,g);
            else Fetch(lift,g,meet);
            return true;
        }

        // A truck on the road to the same town goes back for a second squad, if that saves the second more time than it
        // costs the first. Two squads that arrive together count for more than two that come one after the other.
        bool TurnRound(Group g,int index,int block,float march)
        {
            var goal=Goal(index,block);
            foreach (var trip in trips)
            {
                var v=trip.Who;
                if (v.Stats.Lift || trip is not Lift { Leg:Leg.Drive } lift || lift.Town!=index || !v.Ready || v.Pending || v.Contact) continue;
                int riders=PassengerCount(lift)+g.Present;
                if (riders>v.Seats) continue;
                var at=Arriving(g) ? Ahead(g,v) : Departure(g);
                // Finish at the actual drop, often well short of the flag, before taking another fare.
                float left=DriveTime(v,v.Position,lift.Drop);
                if (left<=DriveTime(v,v.Position,at)) continue;
                var edge=Edge(index,at,goal);
                float both=RideTime(at,v,edge,riders), alone=DriveTime(v,v.Position,edge);
                if (both-alone>march-both || !CanMeet(v,at,out at)) continue;
                lift.Riders.Add((g,block));
                lift.Leg=Leg.Meet;
                Fetch(lift,g,at);
                return true;
            }
            return false;
        }

        int nextFare;

        // A free truck turns round for a squad that is still marching when that saves it real time. The squad
        // keeps walking until the truck has stopped ahead of it. With nobody to fetch, the truck closes the
        // ring round a quiet town that one squad holds.
        void CatchUp()
        {
            int resume=nextFare;
            nextFare=0;
            Group priced=null;
            foreach (var v in desk.Units)
            {
                if (v.Id<resume) continue;
                bool flying=v.Stats.Lift;
                if (flying ? !CanFly(v) : !CanDrive(v)) continue;
                Group best=null;
                float saved=0;
                Vector2 meet=default,drop=default;
                foreach (var g in desk.Units)
                {
                    if (!Marching(g,out int town) || g.Present>v.Seats || g.Stats.PilotsDrone && v.Role!=Role.Hauler) continue;
                    var at=flying ? g.Position : Ahead(g,v);
                    if (flying ? !Unseen(v.Position,at) : !CanMeet(v,at,out at) || Passed(g,at)) continue;
                    if ((g.Stats.PilotsDrone ? DropPoint(v,g.Destination) : DropPoint(v,town,Notes(g).Last.Value.block)) is not Vector2 stop) continue;
                    // The march already has a destination. Compare both ways to that post.
                    float march=Walk(g,g.Position,g.Destination), after=Walk(g,stop,g.Destination);
                    float ride;
                    if (flying) ride=PickupTime(g,at,v,stop);
                    else
                    {
                        float walk=Walk(g,g.Position,at), most=march-after-saved;
                        // Compare all riders for one truck together. Defer the next only if it needs a road.
                        bool byRoad=priced==null || priced==v;
                        ride=v.RideTime(map.Routes,own,g.Present,at,stop,byRoad,walk,most);
                        if (!byRoad)
                        {
                            if (ride>=most) continue;
                            Debug.Assert(v.Id>resume && best==null);
                            nextFare=v.Id;
                            desk.ReviewPending=true;
                            return;
                        }
                        priced=v;
                    }
                    float gain=march-ride-after;
                    // The aircraft is there for the raid team first.
                    bool first=flying && best!=null && best.Stats.Raid!=g.Stats.Raid;
                    if (gain<=0 || (first ? best.Stats.Raid : gain<=saved)) continue;
                    saved=gain;
                    best=g;
                    meet=at;
                    drop=stop;
                }
                if (best==null)
                {
                    if (flying) continue;
                    int ring=RingToClose(v);
                    if (ring>=0) Book(v,ring,Leg.Patrol,v.Position);
                    continue;
                }
                var trip=Notes(best).Last.Value;
                var lift=Book(v,trip.town,flying ? Leg.Board : Leg.Meet,meet,drop);
                if (best.Stats.PilotsDrone) lift.Raid=(trip.point,-1);
                lift.Riders.Add((best,trip.block));
                if (flying) CallAboard(lift,best);
                else Fetch(lift,best,meet);
            }
        }

        // The squad walks through both calls, to the driver and then to board.
        Vector2 Ahead(Group squad,Group vehicle,float late=0)
        {
            var at=squad.Position;
            float delay=late+Radio.OrderDelay(own,vehicle.Position,vehicle)*Skirmish.Step;
            for (int i=0;i<3;i++)
                at=Vector2.MoveTowards(squad.Position,squad.Destination,
                    Reach(squad,DriveTime(vehicle,vehicle.Position,at)+delay+Radio.OrderDelay(own,at,squad)*Skirmish.Step));
            return at;
        }

        static bool Passed(Group squad,Vector2 at) =>
            Vector2.Dot(at-squad.Position,squad.Destination-squad.Position)<0;

        // The driver waits ahead. If the squad passed him, catch it further on, never call it back.
        bool DriveOn(Lift lift)
        {
            var vehicle=lift.Who;
            var squad=lift.Riders[0].squad;
            if (!squad.EnRoute || !Passed(squad,vehicle.Position)) return false;
            // Pulling out, turning and the word that he stands there cost him more than the drive. What it was this time is
            // his lead the next, or they would overtake each other all the way.
            lift.Late+=Walk(squad,vehicle.Position,squad.Position);
            if (!CanMeet(vehicle,Ahead(squad,vehicle,lift.Late),out var at) || Passed(squad,at)) { lift.Riders.RemoveAt(0); return true; }
            Fetch(lift,squad,at);
            // Whoever had the seat because the truck was to stop near him doesn't walk after it.
            lift.Riders.RemoveAll(rider=>rider.squad!=squad && rider.squad.Riding==null && Walk(rider.squad,rider.squad.Position,at)>LongestWalk);
            return true;
        }

        // On its way to a town on our own order, whole and out of contact.
        bool Marching(Group g,out int town)
        {
            town=-1;
            if (!g.Ready || g.Party>=0 || !g.EnRoute || g.Pending || g.Riding!=null || g.Boarding!=null ||
                !MayRide(g) || NeedsRest(g) || Notes(g).Recovering.HasValue ||
                Incoming(g) is not { } trip || Riding(g)) return false;
            town=trip.town;
            if (Engaged(g)) return false;
            if (g.Stats.PilotsDrone) return towns.Count>0 && Notes(g).Post?.point==trip.point && trip.point==g.Destination;
            if (town<0) return towns.Count==0 && !Committed(g.Id) && Skirmish.At(g.Destination,Gathering);
            return towns[town].BlockAt(g.Destination)==Notes(g).Last.Value.block;
        }

        void CallAboard(Lift lift,Group g)
        {
            Orders.Add(Direction.Board(g.Id,lift.Who.Id));
            lift.Since=now;
            // The driver hears where to go beforehand and leaves with the last man aboard.
            if (!lift.Who.Stats.Lift && lift.Riders[0].squad==g && Road(lift.Who,lift.Drop) is Vector2 via) Carry(lift,via);
        }

        // Close enough to finish on foot, or no longer free to wait for a truck.
        bool NearlyThere(Group g,Group truck) => g.EnRoute && (towns.Count==0 ? Skirmish.At(g.Destination,Gathering) : IncomingTown(g)>=0) &&
            Walk(g,g.Position,g.Destination)<=RideTime(g.Position,truck,g.Destination,g.Present);

        void RunLifts()
        {
            for (int i=trips.Count-1;i>=0;i--)
            {
                if (trips[i] is not Lift lift) continue;
                var vehicle=lift.Who;
                bool lost=!vehicle.Ready || !Heard(vehicle);
                // The time to get aboard counts from when the aircraft is down.
                if (lift.Leg==Leg.Board && vehicle.Stats.Lift && vehicle.EnRoute) lift.Since=now;
                int aboard=0,coming=0;
                for (int j=lift.Riders.Count-1;j>=0;j--)
                {
                    var (squad,block)=lift.Riders[j];
                    if (squad.Ready && squad.Riding!=null) { ++aboard; continue; }
                    // A new order that leads elsewhere replaces the march. Leave the squad on that order, not WalkOn.
                    if (lift.Leg==Leg.Meet && ReportedTask(squad,out var order) && order.tick>lift.Since &&
                        !order.waiting && (Attacking(squad) || (lift.Town>=0 ? order.town!=lift.Town : !Skirmish.At(squad.Destination,Goal(lift)))))
                    {
                        lift.Riders.RemoveAt(j);
                        continue;
                    }
                    if (squad.Ready && lift.Leg==Leg.Board && squad.Boarding==vehicle)
                    {
                        // The last man may already be seated. A walking order cancels an
                        // open pickup, but waits aboard if the roll call is still on air.
                        ++coming;
                        if (squad.Purpose!=MovePurpose.Board ||
                            squad.ReportedAt-lift.Since<2*BoardingTime && now-squad.ReportedAt<CommandPost.Expiry) continue;
                    }
                    else
                    {
                        if (squad.Ready && !lost && !vehicle.Disabled && (lift.Leg==Leg.Meet && !NeedsRest(squad) && (lift.Raid!=null || !NearlyThere(squad,vehicle)) ||
                            lift.Leg==Leg.Board && lift.Since==now)) { ++coming; continue; }
                        lift.Riders.RemoveAt(j);
                    }
                    if (!squad.Ready || squad.Party>=0 || squad.Pending) continue;
                    if (lift.Leg==Leg.Board) Notes(squad).AfootUntil=now+BoardingTime;
                    if (IncomingTown(squad)!=lift.Town) WalkOn(lift,squad,block);
                }
                if (lost || vehicle.Disabled)
                {
                    if (aboard+coming==0) trips.RemoveAt(i);
                    // Passengers of a stopped truck get out and walk.
                    else if (coming==0 && !lost && !vehicle.Pending && (lift.Leg!=Leg.Unload || now-lift.Since>=10*Production.TicksPerSecond)) LetOut(lift);
                    continue;
                }
                if (vehicle.Pending) continue;
                if (aboard+coming==0)
                {
                    if (vehicle.Stats.Lift)
                    {
                        trips.RemoveAt(i);
                        if (Landing.NearestPad(own,vehicle.Position) is Site pad && vehicle.Position!=pad.Position)
                            QueueTask(vehicle,new Direction(vehicle.Id,pad.Position,"Return to helipad"));
                        continue;
                    }
                    if (lift.Town>=0 && (lift.Leg is Leg.Unload or Leg.Patrol) && Patrol(lift)) continue;
                    if (vehicle.Stats.DirectArmor) { trips.RemoveAt(i); continue; }
                    // Then back for the next squad. A gun on the way costs time, not the trip: the driver waits out
                    // of sight and goes on. He hauls stores once nobody needs a ride.
                    if (lift.Leg!=Leg.Return) { lift.Leg=Leg.Return; SendBack(vehicle); }
                    else if (!Awaited(vehicle)) trips.RemoveAt(i);
                    else if (!PullBack(vehicle) && !vehicle.EnRoute && !Refilling(vehicle) && CanTask(vehicle,100,true)) SendBack(vehicle);
                    continue;
                }
                bool stopped=!vehicle.EnRoute && vehicle.ReportedAt>=vehicle.OrderedAt;
                switch (lift.Leg)
                {
                    // Fetch and RunLifts can share a review. A parked report from before
                    // the pickup order would make Board halt the squad for a moving truck.
                    case Leg.Meet when stopped && vehicle.ReportedAt>lift.Since && Parked(vehicle) && !lift.Riders.Exists(r=>Engaged(r.squad)):
                        if (DriveOn(lift)) break;
                        lift.Leg=Leg.Board;
                        for (int j=lift.Riders.Count-1;j>=0;j--) if (lift.Riders[j].squad is { Riding:null } squad) CallAboard(lift,squad);
                        break;
                    // Casualty care can keep a pickup open after the enemy has found the driver.
                    case Leg.Board when coming>0 && !vehicle.Stats.Lift &&
                        lift.Riders.Exists(r=>r.squad.Details.Pause==OrderPause.Boarding) &&
                        (vehicle.UnderFire || picture.UnderGuns(vehicle.Position)):
                        if (Shift(lift,"Pull back out of fire")) lift.Leg=Leg.Drive;
                        break;
                    case Leg.Board when aboard>0 && coming==0:
                        lift.Leg=Leg.Drive;
                        lift.Drop=DropPoint(lift) ?? lift.Drop;
                        Carry(lift);
                        break;
                    case Leg.Drive:
                        Drive(lift,stopped);
                        break;
                    case Leg.Unload when vehicle.Reply==OrderReply.Unreachable:
                        // The driver has no room behind him.
                        if (Shift(lift,"Find room to unload")) lift.Leg=Leg.Drive;
                        else LetOut(lift);
                        break;
                }
            }
        }

        // The driver keeps to his place while he can get there and stop unseen. If a gun has him in view he backs
        // out of it first. Otherwise he takes another place or another road. The men get out where he stops, or
        // right here when there is neither and the town is near enough to walk. Further out they wait for the road as
        // long as the walk would take them and then set off: at worst twice the time of whoever knew how long the gun
        // would stay (the ski-rental rule, Karlin et al. 1988).
        void Drive(Lift lift,bool stopped)
        {
            var vehicle=lift.Who;
            // The driver has stopped and they are getting out, there or because somebody shot at them.
            if (vehicle.Purpose==MovePurpose.Unload) { LetOut(lift); return; }
            bool paused=vehicle.Details.Pause==OrderPause.RoadClosed;
            // Stopped by what the driver sees himself, the riders wait no longer than the walk would take.
            bool covered=vehicle.Details.Pause==OrderPause.Watched;
            if (!paused && !covered) lift.Since=now;
            bool direct=lift.Via==lift.Drop;
            if (stopped && !paused && direct)
            {
                if (!vehicle.Stats.Lift && DropClear?.Invoke(vehicle,vehicle.Position)==false && Shift(lift,"Find room to unload")) return;
                LetOut(lift);
                return;
            }
            if (vehicle.Stats.Lift) return;
            if (covered && now-lift.Since>=Walk(lift.Riders[0].squad,vehicle.Position,Goal(lift))*Production.TicksPerSecond)
            {
                LetOut(lift);
                return;
            }

            bool safe=!Watched(vehicle.Position,lift.Via) && (!direct || picture.OutOfSight(lift.Drop,Tailgate));
            if (!safe && !picture.OutOfSight(vehicle.Position))
            {
                if (!Shift(lift,"Pull back out of fire")) LetOut(lift);
                return;
            }
            if (!CanTask(vehicle,100,true)) return;
            // Finish the safe part of a detour even if another road briefly opens beyond it.
            if (safe && (direct || SameGoal(vehicle.Destination,lift.Via)))
            {
                if (paused)
                {
                    if (!vehicle.UnderFire) ResumeDriver(vehicle);
                    return;
                }
                if ((direct || (vehicle.Position-lift.Via).sqrMagnitude>HailRange*HailRange) && Advancing(vehicle,-1)) return;
                if (!direct && picture.OutOfSight(lift.Drop,Tailgate) && Road(vehicle,lift.Drop) is Vector2 next)
                {
                    Carry(lift,next);
                    return;
                }
            }
            if (DropPoint(lift) is Vector2 drop && Road(vehicle,drop) is Vector2 via)
            {
                lift.Drop=drop;
                Carry(lift,via);
            }
            else if ((vehicle.Position-Goal(lift)).sqrMagnitude<LastStretch*LastStretch ||
                now-lift.Since>=Walk(lift.Riders[0].squad,vehicle.Position,Goal(lift))*Production.TicksPerSecond) LetOut(lift);
            else if (!paused) Shelter(vehicle);
        }

        // A place out of sight a little way back.
        bool Shift(Lift lift,string reason)
        {
            var vehicle=lift.Who;
            if (Hidden(Vector2.MoveTowards(vehicle.Position,home,18),home,75,room:Tailgate,carrier:Loaded(vehicle)) is not Vector2 at) return false;
            lift.Drop=lift.Via=at;
            QueueTask(vehicle,new Direction(vehicle.Id,at,reason));
            return true;
        }

        // They hear where to go while they are still in their seats. Nobody stands beside the truck waiting for word.
        void LetOut(Lift lift)
        {
            lift.Leg=Leg.Unload;
            lift.Since=now;
            Orders.Add(Direction.Unload(lift.Who.Id));
            foreach (var (squad,block) in lift.Riders) WalkOn(lift,squad,block);
        }

        void WalkOn(Lift lift,Group squad,int block)
        {
            // Men with missiles take a post under the sky from where they get out.
            if (squad.Stats.AirLauncher || squad.Stats.PilotsDrone) return;
            if (lift.Raid is { } raid) { QueueTask(squad,new Direction(squad.Id,raid.at,"Hunt armour",raid.house)); return; }
            if (lift.Town<0) QueueTask(squad,ToMuster(squad));
            else if (!SendToTown(squad,lift.Town,block,walk:true))
                QueueTask(squad,new Direction(squad.Id,towns[lift.Town].BlockCenter(block),"Secure town"),town:lift.Town,block:block);
        }

        void Carry(Lift lift,Vector2? via=null)
        {
            var vehicle=lift.Who;
            // No safe road is a reason to wait, never permission to drive straight through the gun.
            var way=vehicle.Stats.Lift ? lift.Drop : via ?? Road(vehicle,lift.Drop);
            if (!way.HasValue)
            {
                if (vehicle.Details.Pause!=OrderPause.RoadClosed) Shelter(vehicle);
                return;
            }
            lift.Via=way.Value;
            if (vehicle.Details.Pause!=OrderPause.RoadClosed && AtOrHeadingTo(vehicle,lift.Via)) return;
            string task=lift.Riders[0].squad.Stats.PilotsDrone ? "Carry drone crew" : lift.Raid.HasValue ? "Carry a raid team" :
                lift.Town<0 ? "Carry troops forward" : "Carry troops to "+towns[lift.Town].Name;
            QueueTask(vehicle,new Direction(vehicle.Id,lift.Via,task) { Carries=true, Passing=lift.Via!=lift.Drop });
        }

        // Whether a truck will drive round this quiet town. One is bound for it, or free to be: a truck is there long
        // before a second squad could walk over. Each closes one ring at a time, the one nearest the yard first. The
        // yard itself closes the ring round its own town.
        bool Patrolled(int index)
        {
            if (!CanClose(index)) return false;
            if (BoundFor(index)) return true;
            int free=0;
            foreach (var g in desk.Units)
                if (Roadworthy(g) && (LiftOf(g) is not { } lift || lift.Leg==Leg.Return || lift.Town>=0 && Crossroads(lift.Town))) ++free;
            for (int i=0;i<towns.Count;i++)
                if (i!=index && i!=rearTown && RingOpen(i) && (towns[i].Center-home).sqrMagnitude<(towns[index].Center-home).sqrMagnitude) --free;
            return free>0;
        }

        bool BoundFor(int town)
        {
            foreach (var trip in trips)
                if (trip is Lift lift && lift.Town==town && lift.Leg!=Leg.Return) return true;
            return false;
        }

        // Nothing of the enemy's keeps the ring open.
        bool CanClose(int index) => HeldGround!=null && !towns[index].Disputed(HeldGround);

        // A quiet town with nobody on the way to go round it.
        bool RingOpen(int index) => towns[index].Owner==0 && !Crossroads(index) && CanClose(index) && !BoundFor(index);

        // The nearest of them that one squad holds, or will by the time a truck gets there.
        int RingToClose(Group vehicle)
        {
            int choice=-1;
            float nearest=float.PositiveInfinity;
            for (int i=0;i<towns.Count;i++)
            {
                float way=Vector2.Distance(vehicle.Position,towns[i].Center);
                if (way>=nearest || views[i].Posts!=1 || !RingOpen(i) || views[i].Guard==null && !ArrivesFirst(i,DriveTime(vehicle,vehicle.Position,towns[i].Center))) continue;
                nearest=way;
                choice=i;
            }
            return choice;

            bool ArrivesFirst(int town,float driveTime) => desk.Units.Exists(g=>g.Ready && g.Stats.CanCapture && IncomingTown(g)==town &&
                Walk(g,g.Position,g.Destination)<=driveTime);
        }

        // A squad has a long march before it, or comes in about when the truck could be back at the yard.
        bool Awaited(Group truck)
        {
            float back=DriveTime(truck,truck.Position,own.Sites[Mathf.Max(0,ReinforcementBase(Profile.Roster[(int)Role.Line]))].Position)*Production.TicksPerSecond;
            return own.Queue.Exists(job=>!job.Fleet && job.Stats.CanCapture && job.Left<=back+BoardingTime) ||
                desk.Units.Exists(g=>g.Ready && g.Party<0 && g.Stats.CanCapture && (Arriving(g) || (g.EnRoute || g.Pending) && g.Riding==null &&
                    !Riding(g) && FitToRide(g) && RideTime(g.Position,truck,g.Destination,g.Present)<Walk(g,g.Position,g.Destination)));
        }

        // One circuit makes a quiet town friendly ground, which a single squad then holds.
        bool Patrol(Lift lift)
        {
            var vehicle=lift.Who;
            var town=towns[lift.Town];
            if (lift.Leg!=Leg.Patrol) { lift.Leg=Leg.Patrol; lift.Since=now; }
            if (Crossroads(lift.Town) || !CanClose(lift.Town) || !Quiet(lift.Town) || vehicle.Contact ||
                now-lift.Since>=160*Production.TicksPerSecond) return false;
            // A stretch that stays open after a visit has no way through.
            if (!vehicle.EnRoute && now>lift.Since) lift.Missed.Add(lift.Drop);
            if (town.OpenEdge(HeldGround,vehicle.Position,own.Size.Width/ControlHistory.Cell,lift.Missed) is not Vector2 edge) return false;
            if (vehicle.EnRoute && (edge-lift.Drop).sqrMagnitude<25*25) return true;
            if (!map.Routes.NearestReachable(vehicle.Position,edge,Travel.Wheel,out var at,16) || !picture.OutOfSight(at)) { lift.Missed.Add(edge); return true; }
            lift.Drop=edge;
            QueueTask(vehicle,new Direction(vehicle.Id,at,"Patrol "+town.Name));
            return true;
        }

        void SendBack(Group vehicle)
        {
            var site=own.Sites[Mathf.Max(0,ReinforcementBase(Profile.Roster[(int)Role.Hauler]))];
            var away=(vehicle.Position-site.Position).normalized;
            for (int i=0;i<9;i++)
            {
                var at=site.Position+Fan(away,i,40)*(site.Plan.Radius+8);
                // A truck parked in the delivery lane stops our own convoy.
                if (!map.Routes.NearestReachable(vehicle.Position,at,Travel.Wheel,out at,16) || own.Inbound.Reserved(at,6)) continue;
                if (!AtOrHeadingTo(vehicle,at) && Road(vehicle,at) is Vector2 way)
                    QueueTask(vehicle,new Direction(vehicle.Id,way,"Return for the next squad"));
                return;
            }
        }
    }
}
