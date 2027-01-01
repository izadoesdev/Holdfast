using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    static class LocalTrafficChecks
    {
        static readonly Vector2 Center=new(185.5f,40.5f);

        static Skirmish OpenRoad() => new Skirmish(CheckTerrain.OpenRoad());

        internal static void Run()
        {
            Index();
            Pairs();
            FollowingThroughBend();
            ClearingTheLane();
            DepartedDriver();
            HullPileup();
            HullCorners();
            FootClearance();
            NarrowGate();
            NarrowLane();
            StreetPriority();
            MeetInsideStreet();
            MeetInsideStreet(city:true);
            DeliverySpur(Role.IFV);
            DeliverySpur(Role.Hauler);
            DeliverySpur(Role.Hauler,crowded:true);
            // And with its goal up to a metre farther out, so no single one of them passes by luck.
            foreach (var role in new[]{ Role.Hauler,Role.IFV,Role.Mole })
                for (int i=0;i<12;i++) DeliverySpur(role,crowded:true,new Vector2((i/3+1)*.25f,(i%3-1)*.8f));
            DeliverySpur(Role.Ambulance,crowded:true);
            DeliverySpur(Role.Mole,crowded:true);
            DeliverySpur(Role.Tank,crowded:true);
            foreach (var role in new[]{ Role.Mole,Role.IFV,Role.Tank,Role.Hauler }) DeliveryOverGoal(role);
            foreach (var role in new[]{ Role.Hauler,Role.Ambulance,Role.Warden })
                foreach (float beside in new[]{ 3.0f,3.2f,3.4f }) BehindDelivery(role,beside);
            DeliveryFlank();
            ParkedCorner();
            foreach (var role in new[]{ Role.Mole,Role.Hauler,Role.Tank }) Doorstep(role);
            foreach (var role in new[]{ Role.Mole,Role.Hauler,Role.Tank }) Hemmed(role);
            PostInTurn();
            OccupiedPost();
            CasualtyAtStop();
            foreach (var role in new[]{ Role.Mole,Role.Hauler,Role.Tank }) BuiltOver(role);
            BuiltOverFreight();
            TightCorner(true);
            TightCorner(false);
            TightYard();
            TurnBesideWalls(false);
            TurnBesideWalls(true);
            LandingSpace();
            InterruptedRoute();
            ShortWalkPastQueue();
            CornerSteps();
            PinchedWalker();
            RecessExit();
            PairedObstructions();
            BodyOnBend();
            ParkedApproach();
            Warnings();
            HoldBesideTraffic();
            BlindCorner(false);
            BlindCorner(true);
            QueuedDriver(Role.Hauler,false);
            QueuedDriver(Role.IFV,true);
            FreightQueue();
            BlockedParking();
            foreach (bool first in new[]{ true,false })
            foreach (bool ended in new[]{ false,true })
            foreach (var bearing in new[]{ Vector2.up,Vector2.left })
            foreach (var approach in new[]{ new Vector2(12,0),new Vector2(20,0),new Vector2(30,2) }) MeetWhileParking(first,ended,bearing,approach);
            BayTraffic();
            ChangingGround();
            RouteRebuild();
            TrenchArrival();
            Yard(false);
            Yard(true);
            foreach (var role in new[]{ Role.AFV,Role.Hauler,Role.Tank }) Crossings(role);
        }

        // Compare against the original full scan, including both sides of
        // every cell boundary, map edges, reordered traffic and an empty tick.
        static void Index()
        {
            var grid=new RoadGrid(FieldSize.Standard);
            var traffic=new List<RoadUser>();
            for (int i=0;i<100;i++)
            {
                var at=new Vector2((i*97+.5f)%FieldSize.Standard.Width,(i*53+.5f)%FieldSize.Standard.Height);
                var driver=CheckTerrain.Truck(at).Driver;
                driver.Begin(at,Vector2.right,i%3!=0,at,1);
                traffic.Add(driver);
            }
            int candidates=0,total=0;
            for (int pass=0;pass<3;pass++)
            {
                grid.Build(traffic);
                for (int y=0;y<=FieldSize.Standard.Height;y+=RoadGrid.Range)
                for (int x=0;x<=FieldSize.Standard.Width;x+=RoadGrid.Range)
                for (int i=0;i<4;i++)
                {
                    var p=FieldSize.Standard.Clamp(new Vector2(x+(i%2-.5f)*.1f,y+(i/2-.5f)*.1f));
                    int link=grid.First(p);
                    for (int j=0;j<traffic.Count;j++)
                    {
                        ++total;
                        if (link!=0 && grid.Index(link)==j)
                        {
                            ++candidates;
                            link=grid.Next(link);
                        }
                        else if ((traffic[j].At-p).sqrMagnitude<(traffic[j].Parked ? RoadGrid.ParkedRange*RoadGrid.ParkedRange : RoadGrid.Range*RoadGrid.Range))
                            throw new InvalidOperationException($"Missed road user {j} at {p}");
                    }
                    Require(link==0,"Duplicate, stale or out-of-order road user");
                }
                traffic.Reverse();
                traffic.RemoveRange(0,pass==0 ? 60 : traffic.Count);
            }
            Require(candidates<=total/10,"Road lookup no longer local");
            Debug.Log($"Traffic index: {candidates} candidates for {total} possible pairs");
        }

        static void FollowingThroughBend()
        {
            var back=CheckTerrain.Truck(Center).Driver;
            var at=Center+new Vector2(9,5);
            var lead=CheckTerrain.Truck(at).Driver;
            back.Begin(Center,Vector2.right,true,Center+Vector2.right*7,1);
            lead.Begin(at,new Vector2(.5f,.866f),true,at+Vector2.up*7,1);
            back.Speed=6;
            lead.Speed=3;
            back.Meet(lead,null,1);
            float rolling=back.CheckSpeed(6,6,VehicleLibrary.ServiceBrake);
            Require(rolling<6 && rolling>=5.75f && lead.CheckSpeed(3,3,VehicleLibrary.ServiceBrake)==3,
                "Following truck missed the tail around the bend or stopped the lead truck");
        }

        static void ClearingTheLane()
        {
            var game=OpenRoad();
            var lead=CheckTerrain.Truck(Center,game.Map);
            var truck=CheckTerrain.Truck(Center+Vector2.right*12,game.Map);
            var goal=Center+Vector2.right*30;
            Require(lead.Accept(game.Map,goal,1) && truck.Accept(game.Map,Center,1),"Drivers refused an open road");
            var passing=lead.Driver;
            var waiting=truck.Driver;
            waiting.Begin(truck.Position,Vector2.left,true,Center,1);
            Require(waiting.Yield(game.Map.Routes,passing,1),"No shoulder on the open road");
            void Meet(Vector2 at,bool blocked)
            {
                passing.Begin(Center,Vector2.right,true,goal,1);
                waiting.Begin(at,Vector2.up,true,waiting.Way.path[waiting.Way.next],1);
                passing.Meet(waiting,game.Map.Routes,2);
                Require(passing.Waiting==blocked && (passing.Pace==0)==blocked && !waiting.Waiting,
                    $"Drivers at {at} disagreed about the clear lane");
            }
            Meet(truck.Position,true);
            Meet(truck.Position+Vector2.up*10,false);
        }

        static void DepartedDriver()
        {
            var roads=new Routes();
            var grid=new RoadGrid(roads.Size);
            var waiting=CheckTerrain.Truck(Center).Driver;
            var gone=CheckTerrain.Truck(Center+Vector2.right*9).Driver;
            gone.Begin(Center+Vector2.right*9,Vector2.left,true,Center,1);
            roads.Traffic.Add(waiting);
            // A scheduled truck has disappeared without becoming a wreck.
            // Both direct and indexed meetings must release its former lane.
            for (int i=0;i<2;i++)
            {
                waiting.Begin(Center,Vector2.right,true,Center+Vector2.right*16,1);
                waiting.YieldingTo=gone;
                grid.Meet(roads,i+1);
                Require(waiting.YieldingTo==null && !waiting.Waiting && waiting.Pace==1,
                    "Still yielding to a truck removed with its site");
                if (i==0)
                    for (int n=0;n<7;n++)
                    {
                        var at=Center+Vector2.up*(50+n*35);
                        var parked=CheckTerrain.Truck(at).Driver;
                        parked.Begin(at,Vector2.right,false,at,1);
                        roads.Traffic.Add(parked);
                    }
            }
        }

        static void Pairs()
        {
            var roads=new Routes();
            var traffic=roads.Traffic;
            var grid=new RoadGrid(roads.Size);
            for (int i=0;i<100;i++)
            {
                var at=new Vector2(i%10*45+.5f,i/10*40+.5f);
                var driver=CheckTerrain.Truck(at).Driver;
                driver.Begin(at,Vector2.right,true,at,1);
                traffic.Add(driver);
            }
            // Include the exact meeting limit across a tile boundary and a
            // dense queue. Index order is also the junction tie breaker.
            for (int i=0;i<8;i++) traffic[i].At=Center+Vector2.right*(i%2*RoadUser.MeetingRange);
            int candidates=0,total=0;
            for (int pass=0;pass<2;pass++)
            {
                grid.BuildPairs(traffic);
                for (int i=0;i<traffic.Count;i++)
                {
                    int link=traffic[i].PairHead;
                    for (int j=i+1;j<traffic.Count;j++)
                    {
                        ++total;
                        if (link!=0 && grid.Index(link)==j)
                        {
                            ++candidates;
                            link=grid.Next(link);
                        }
                        else if ((traffic[i].At-traffic[j].At).sqrMagnitude<=RoadUser.MeetingRange*RoadUser.MeetingRange)
                            throw new InvalidOperationException($"Missing driver pair {i}, {j}");
                    }
                    Require(link==0,"Duplicate or out-of-order driver pair");
                }
                // Distant agreements still need to end, regardless of which
                // party comes first in snapshot order.
                var a=traffic[0];
                var b=traffic[99];
                var waiting=pass==0 ? a : b;
                waiting.YieldingTo=pass==0 ? b : a;
                grid.Meet(roads,100);
                Require(waiting.YieldingTo==null,"Pass left active out of range");
                foreach (var driver in traffic) driver.Begin(driver.At,Vector2.right,true,driver.At,1);
                traffic.Reverse();
            }
            Require(candidates<total/10,"Too many distant driver pairs");
            Debug.Log($"Driver index: {candidates} candidates for {total} pairs");
        }

        static void HullPileup()
        {
            var game=OpenRoad();
            // Six corrections can exhaust the grid's half-metre allowance.
            // The last two wrecks must still push once, not zero or twice.
            var at=new Vector2(191.7f,40.5f);
            var driver=game.StageCheck(1,Role.Hauler,at).Leader;
            driver.Position=at;
            for (int i=0;i<8;i++)
            {
                var wreck=game.StageCheck(1,Role.Hauler,at-Vector2.right*4).Leader;
                wreck.Position=at-Vector2.right*4;
                wreck.Wound(false,game.Ticks);
            }
            game.Tick();
            Require(Vector2.Distance(driver.Position,at+Vector2.right*.8f)<=.001f,
                $"Skipped or repeated hull correction: {driver.Position-at}");
        }

        static void HullCorners()
        {
            var game=OpenRoad();
            var at=new Vector2(191.9f,40.5f);
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            var half=Routes.WreckSize(Role.Tank);
            var axis=new Vector2(.8f,.6f);
            // The angled wreck's nearest corner protrudes across a grid boundary.
            var corner=at+Vector2.right*(half.x+half.x*axis.x+half.y*axis.y-.06f);
            var wreck=game.StageCheck(1,Role.Tank,corner).Leader;
            tank.Position=at;
            wreck.Position=corner;
            wreck.Facing=axis;
            wreck.Wound(false,game.Ticks,Profile.Durability(Role.Tank));
            game.Tick();
            Require(wreck.Position==corner && (tank.Position-at+Vector2.right*.06f).sqrMagnitude<=1e-6f,
                $"Missed the tank corner or pushed sideways: {tank.Position-at}");

            // Narrow chassis can park abreast without being pushed into the next lane.
            var first=Center-Vector2.right*10;
            var second=first+Vector2.up*(2*Routes.WreckSize(Role.Ambulance).y+.03f);
            var a=game.StageCheck(1,Role.Ambulance,first).Leader;
            var b=game.StageCheck(1,Role.Ambulance,second).Leader;
            a.Position=first;
            b.Position=second;
            game.Tick();
            Require(a.Position==first && b.Position==second,"Clear ambulance flanks pushed one another");
            b.Position-=Vector2.up*.09f;
            game.Tick();
            var (left,right)=(a.Position-first,b.Position-second);
            float gap=b.Position.y-a.Position.y-2*Routes.WreckSize(Role.Ambulance).y;
            Require(left.x==0 && right.x==0 && left.y<=-.03f && left.y>=-.07f && gap>=0 && gap<=.07f,
                $"A shallow flank contact failed to clear to both sides in one tick: {left}, {right}");
        }

        static void FootClearance()
        {
            var game=OpenRoad();
            var pair=game.StageCheck(1,Role.Sniper,Center).People;
            var walker=pair[0];
            var body=pair[1];
            body.Position=Center;
            body.Health=Condition.Dead;
            var legs=Center-Vector2.right*.74f;
            var clear=legs+Vector2.up*(Skirmish.BodyGap+.03f);
            walker.Position=clear;
            game.Tick();
            Require(walker.Position==clear,"A near miss beside a casualty displaced a walker");
            walker.Position=legs+Vector2.up*(Skirmish.BodyGap-.04f);
            game.Tick();
            Require(body.Position==Center && (walker.Position-legs-Vector2.up*Skirmish.BodyGap).sqrMagnitude<=1e-6f,
                $"Foot contact slid along the casualty: {walker.Position-legs}");

            walker.Team.OrderedStance=Stance.Prone;
            walker.Facing=Vector2.left;
            walker.Position=Center-new Vector2(1.5f,Skirmish.BodyGap-.04f);
            game.Tick();
            Require(walker.Stance==Stance.Prone && Mathf.Abs(walker.Position.x-walker.Previous.x)<=.001f &&
                Mathf.Abs(body.Position.y-walker.Position.y-Skirmish.BodyGap)<=.001f,
                "Overlapping legs displaced an ordered crawl along its length");
        }

        // The gap straddles two rows. Neither cell centre fits between the
        // wall ends, but a walker can cross on the line between them.
        static void NarrowGate()
        {
            var game=OpenRoad();
            var map=game.Map;
            var nav=map.Routes;
            var gate=Center-Vector2.up*.5f;
            var start=gate-Vector2.right*6;
            var goal=gate+Vector2.right*6;
            var back=goal+Vector2.right*6;
            var span=Vector2.up*6;
            foreach (int side in new[]{-1,1})
            {
                map.Fence(Works.Sandbags,gate+Vector2.up*(side*.75f),gate+span*side);
                map.Fence(Works.Sandbags,gate+span*side,back+span*side);
            }
            map.Fence(Works.Sandbags,back-span,back+span);
            var path=new List<Vector2>();
            Require(nav.OpenSegment(start,goal,Travel.Foot) && !nav.Cruise(start,goal,Travel.Foot) &&
                !nav.OpenSegment(start+Vector2.up,goal+Vector2.up,Travel.Foot) && !nav.Reachable(start,goal,Travel.Wheel) &&
                !nav.Plan(start,goal,Travel.Wheel,path),"Expected a foot-only gate with no spare shoulder");

            Require(!nav.Around(start,goal,gate,Vector2.up,Travel.Foot,path),"Walked through a vehicle blocking the only gate");
            Require(nav.NearestReachable(start,goal,Travel.Foot,out var station) && station==goal &&
                nav.Plan(start,goal,Travel.Foot,path) && path.Count==1 && path[0]==goal,
                "The cleared gate still cut off the requested station");

            // From the gate the nearest centre is outside. The room is
            // reachable by stepping inside before turning past the wall end.
            var room=gate+new Vector2(3,4);
            void Turn(Vector2 a,Vector2 b)
            {
                Require(!nav.OpenSegment(a,b,Travel.Foot) && nav.NearestReachable(a,b,Travel.Foot,out var stop) && stop==b &&
                    nav.Plan(a,b,Travel.Foot,path) && path.Count>=2 && path[path.Count-1]==b,
                    "A gate turn lost the exact foot station");
                foreach (var step in path)
                {
                    Require(nav.OpenSegment(a,step,Travel.Foot),"Cut a wall end at the gate");
                    a=step;
                }
            }
            Turn(gate,room);
            Turn(room,gate);
            Turn(start+Vector2.up,goal+Vector2.up);
            var outside=gate+new Vector2(-6,4.5f);
            var inside=gate+new Vector2(6.25f,-4.375f);
            Turn(outside,inside);
            var post=gate+new Vector2(-3,1.5f);
            nav.Scenery(post,0,Travel.Foot,false);
            Turn(outside,inside);
            nav.Scenery(post,0,Travel.Foot,true);
            nav.Scenery(gate+Vector2.up*.5f,0,Travel.Foot,false);
            nav.Scenery(gate-Vector2.up*.5f,0,Travel.Foot,false);
            Require(!nav.Reachable(outside,inside,Travel.Foot) && !nav.Plan(outside,inside,Travel.Foot,path) && path.Count==0,
                "A closed gate kept its previous turns");
            nav.Scenery(gate+Vector2.up*.5f,0,Travel.Foot,true);
            nav.Scenery(gate-Vector2.up*.5f,0,Travel.Foot,true);
            Turn(inside,outside);
            var blocked=room+Vector2.up*.5f;
            nav.Scenery(blocked,0,Travel.Foot,false);
            Require(nav.NearestReachable(gate,blocked,Travel.Foot,out var partial,1) && (partial-blocked).sqrMagnitude==1 &&
                nav.Plan(gate,partial,Travel.Foot,path),"The gate lost the nearest partial stop inside");
            nav.Scenery(blocked,0,Travel.Foot,true);

            // No neighbouring cell centre fits between these parallel walls.
            var slot=gate+Vector2.up*20;
            foreach (int side in new[]{-1,1})
            {
                var wall=slot+Vector2.up*(side*.95f);
                nav.Wall(wall-Vector2.right*4,wall+Vector2.right*4);
            }
            var exit=slot+new Vector2(7.25f,3.125f);
            Turn(slot,exit);
            Turn(exit,slot);
            nav.Block(slot+new Vector2(7,3.5f),0,Travel.Foot);
            Require(nav.NearestReachable(slot,exit,Travel.Foot,out partial,1) && nav.Plan(slot,partial,Travel.Foot,path) &&
                path[path.Count-1]==partial,"A walker with no nearby grid centre lost the exit");

            var walker=game.StageCheck(1,Role.Line,start).Leader;
            walker.Position=walker.Previous=start;
            Require(walker.Accept(map,goal,1) && !walker.Short,"Gate order shortened");
            for (int tick=1;tick<=300 && walker.Walking;tick++)
            {
                nav.NewTick(tick);
                walker.Previous=walker.Position;
                walker.CheckPassage(nav);
                walker.Step(map,tick);
                Require(nav.OpenSegment(walker.Previous,walker.Position,Travel.Foot),"Walker crossed a wall end");
            }
            Require(!walker.TravelPending && walker.Position==goal,"Walker stopped at the open gate: "+walker.Trace(nav));
        }

        static void LandingSpace()
        {
            var game=OpenRoad();
            var roads=game.Map.Routes;
            var carrier=game.StageCheck(1,Role.Hauler,Center);
            carrier.Leader.Facing=Vector2.right;
            var squad=game.StageCheck(1,Role.Line,Center+Vector2.up*18);
            squad.Riding=carrier;
            foreach (var p in squad.People) p.SeatPassenger(carrier,p.Slot,game.Ticks);
            var turn=Center+Vector2.right*8;
            var owner=new object();
            roads.HoldBay(owner,Center,WheelSteer.DockSweep(Center,turn));
            Require(!game.TransportDoor(carrier,Center,out _) && !game.Dismount(squad,carrier,false) && squad.Riding==carrier &&
                roads.Landings.Count==0,"A blocked landing published part of the squad");
            roads.LeaveBay(owner);
            Require(game.TransportDoor(carrier,Center,out var door),"No clear boarding lane");
            int ground=roads.Revision;
            roads.MarkImpact(door);
            int pits=roads.ImpactHash;
            roads.MarkImpact(door);
            Require(pits!=0 && roads.ImpactHash==pits && roads.Revision==ground && roads.Free(door,Travel.Foot) &&
                (!game.TransportDoor(carrier,door,out var changed) || changed!=door),
                "Blast pit changed navigation or retained the boarding door");
            Require(game.Dismount(squad,carrier,false) && roads.Landings.Count==squad.People.Length,
                "A clear flank failed to receive the whole squad");
            foreach (var p in squad.People)
                Require(p.Aboard && !roads.BadLanding(squad.Landings[p.Slot]) &&
                    roads.HitsLanding(squad.Landings[p.Slot],Vector2.right,Vector2.one),
                    "Dismount used broken or unreserved ground or skipped the gate");
            var freight=CheckTerrain.Truck(Center).Driver;
            Require(!roads.WreckClear(freight,squad.Landings[0],Vector2.right),"Relocated freight through a dismount");
            roads.NewTick();
            Require(roads.Landings.Count==0,"Stale dismount reservations");
            squad.Landings=null;
            roads.HoldBay(owner,Center,WheelSteer.DockSweep(Center,turn));
            Require(game.Dismount(squad,carrier,true),"Reserved lane trapped a wreck survivor");
        }

        static void StreetPriority()
        {
            var game=OpenRoad();
            var map=game.Map;
            var roads=map.Routes;
            var grid=new RoadGrid(roads.Size);
            for (int x=-16;x<=16;x++)
            for (int side=-1;side<=1;side+=2)
                roads.Scenery(Center+new Vector2(x,side*2),0,Travel.Wheel,false);
            var left=Center-Vector2.right*31;
            var right=Center+Vector2.right*31;
            var a=CheckTerrain.Truck(left+new Vector2(-3,12),map).Driver;
            var b=CheckTerrain.Truck(right+new Vector2(3,12),map,1).Driver;
            roads.Traffic.Add(b);
            roads.Traffic.Add(a);
            void Approach(int tick,Vector2 at)
            {
                a.Begin(at,Vector2.right,true,right,1);
                b.Begin(right,Vector2.left,true,left,1);
                grid.ReserveStreets(roads,tick);
            }
            Approach(1,left);
            Require(a.OwnsStreet && !b.OwnsStreet && b.Pace<1,"Street arbitration followed snapshot order");
            roads.Traffic.Reverse();
            var crossing=Center+new Vector2(25.75f,6.3f);
            var tank=new RoadUser(game.StageCheck(1,Role.Tank,crossing).Leader);
            bool CanCross() => roads.MayStep(tank,crossing,Vector2.down,crossing+Vector2.down*.1f,Vector2.down);
            var far=Center-Vector2.right*14;
            Approach(2,far);
            a.Still=80;
            Require(CanCross() && !b.OwnsStreet && a.StreetBlocks(Center+Vector2.right*15,Vector2.left,b.Half),
                "A distant queue must keep the lane but let traffic cross the exit");
            a.Begin(far,Vector2.left,true,left,1);
            grid.ReserveStreets(roads,2);
            Require(a.OwnsStreet && !b.OwnsStreet,"Turning on the bridge let oncoming traffic in");
            Approach(2,Center);
            Require(!CanCross() && tank.Behind==a,"A tank entered the moving truck's reserved exit");
            tank.Begin(crossing,Vector2.down,true,crossing+Vector2.down*16,1);
            a.Still=80;
            Require(!CanCross(),"A queue opened its exit to a stranger");
            a.Behind=tank;
            Require(CanCross(),"Reserved exit trapped its own crossing blocker");
            tank.Begin(crossing,Vector2.down,true,crossing-Vector2.right*16,1);
            Require(!CanCross(),"Oncoming traffic took a queued driver's exit");
            var stop=Center+Vector2.right*14;
            a.Begin(stop,Vector2.right,false,stop,1);
            grid.ReserveStreets(roads,3);
            Require(CanCross() && a.OwnsStreet && !b.OwnsStreet && a.StreetBlocks(a.At,a.Facing,Vector2.one),
                "Parking in the pinch must block the hull and release the unused exit");
            Approach(4,stop);
            Require(a.OwnsStreet && !CanCross(),"A departing truck failed to reclaim its exit");
            a.Begin(Center+Vector2.right*19,Vector2.right,false,right,1);
            grid.ReserveStreets(roads,5);
            Require(a.OwnsStreet && !b.OwnsStreet,"Released a street with the rear still inside");
            a.Begin(Center+Vector2.right*22,Vector2.right,false,right,1);
            grid.ReserveStreets(roads,6);
            Require(!a.OwnsStreet && !b.OwnsStreet,"Parked beyond a pinch kept ownership or left its exit clear");
            a.Begin(right+Vector2.up*12,Vector2.right,false,right,1);
            grid.ReserveStreets(roads,7);
            Require(!a.OwnsStreet && b.OwnsStreet,"Street did not reopen after physical exit");
            var park=right+Vector2.right*RoadUser.MeetingRange;
            a.Begin(park,Vector2.right,false,park,1);
            Require(!a.StreetBlocks(stop,Vector2.left,b.Half),"A parked truck still blocks the street it crossed");
            var obstacle=CheckTerrain.Truck(Center-Vector2.right*22).Driver;
            obstacle.Begin(Center-Vector2.right*22,Vector2.left,false,left,1);
            roads.Traffic.Add(obstacle);
            b.Begin(right,Vector2.left,false,right,1);
            grid.ReserveStreets(roads,8);
            b.Way.path.Add(Center);
            b.Way.path.Add(left);
            b.Begin(right,Vector2.left,true,left,1);
            grid.ReserveStreets(roads,9);
            Require(!b.OwnsStreet,"Reserved a street with a blocked exit");
            Require(b.StreetBlocks(far,Vector2.right,a.Half),"Street request missed its second leg");
            for (int x=-16;x<=16;x++)
                roads.Scenery(Center+new Vector2(x,2),0,Travel.Wheel,true);
            grid.ReserveStreets(roads,10);
            Require(!roads.SingleTrack(Center) && !b.OwnsStreet,"Reopened wheel ground retained a street request");
            b.Still=80;
            Require(!b.StreetBlocks(far,Vector2.right,a.Half),"Failed retrace kept the old street legs");
            var diagonal=Center+Vector2.up*15;
            for (int x=-8;x<=8;x++)
            for (int side=-1;side<=1;side+=2)
                roads.Block(diagonal+new Vector2(x,x+side*3),0,Travel.Wheel);
            Require(roads.SingleTrack(diagonal),"Diagonal single track left unprotected");
        }

        static void MeetInsideStreet(bool city=false)
        {
            var game=new Skirmish(city ? Vale.Load(District.Fallujah) : CheckTerrain.OpenRoad(),
                new MatchRules(BattleMode.Conquest,versus:true));
            var center=city ? new Vector2(901.7f,600) : Center;
            var axis=city ? new Vector2(1,-8).normalized : Vector2.right;
            if (!city)
                for (int x=-16;x<=16;x++)
                for (int side=-1;side<=1;side+=2)
                    game.Map.Routes.Scenery(center+new Vector2(x,side*2),0,Travel.Wheel,false);

            Person Start(Role role,Vector2 way)
            {
                var p=game.StageCheck(1,role,center-way*(city ? 7 : 12)).Leader;
                p.Facing=way;
                Require(p.Accept(game.Map,center+way*(city ? 39 : 40),1),"Missing oncoming trip");
                return p;
            }
            var a=Start(city ? Role.Tank : Role.Hauler,axis);
            var b=Start(city ? Role.IFV : Role.Hauler,-axis);
            var first=a.Goal;
            var second=b.Goal;
            RoadUser yielded=null;
            for (int i=0;i<60*Production.TicksPerSecond && (a.TravelPending || b.TravelPending);i++)
            {
                game.Tick();
                Require(Routes.Gap(a.Driver.Half,a.Facing,b.Driver.Half,b.Facing,a.Position-b.Position)>0,
                    "Hulls met while clearing a narrow street");
                if (Vector2.Dot(b.Position-a.Position,axis)<=0) continue;
                var waiting=a.Driver.YieldingTo==b.Driver ? a.Driver : b.Driver.YieldingTo==a.Driver ? b.Driver : null;
                yielded??=waiting;
                Require((waiting==null || waiting==yielded) && !(a.Backing && b.Backing),"Drivers exchanged priority or both backed out");
            }
            Require(yielded!=null && !a.TravelPending && !b.TravelPending &&
                (a.Position-first).sqrMagnitude<1 && (b.Position-second).sqrMagnitude<1,
                $"Drivers failed to clear the street at {center}: {a.Position}, {b.Position}");
        }

        static void NarrowLane()
        {
            var nav=new Routes();
            // A 3:1 ray touches (5,2) relative to the start cell's lower
            // corner. Both side cells must count, in both directions.
            var far=Center+new Vector2(3,1)*100.22f;
            var corner=Center+new Vector2(5,1);
            nav.Scenery(corner,0,Travel.Foot,false);
            Require(!nav.OpenSegment(Center,far,Travel.Foot) && !nav.OpenSegment(far,Center,Travel.Foot) &&
                nav.OpenSegment(Center,far,Travel.Wheel),"Long diagonal missed a closed corner");
            nav.Scenery(corner,0,Travel.Foot,true);
            Require(nav.OpenSegment(Center,far,Travel.Foot),"Corner stayed closed");

            for (int x=-8;x<=8;x++)
            for (int side=-1;side<=1;side+=2)
                nav.Block(Center+new Vector2(x,side),0,Travel.Foot|Travel.Wheel);
            // The first centre is behind the start and the last is beyond the stop.
            var start=Center+new Vector2(-4.75f,-.25f);
            var goal=Center+new Vector2(4.75f,-.25f);
            var path=new List<Vector2>();
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                Require(nav.Plan(start,goal,mode,path) && path.Count==1 && path[0]==goal,
                    $"{mode} reversed to visit a cell centre in a straight lane");
                nav.Block(Center,0,mode);
                Require(nav.Plan(start,goal,mode,path) && path.Count>=2 && path[path.Count-1]==goal,
                    $"{mode} lost the route around a closed lane");
                var from=start;
                foreach (var to in path)
                {
                    Require(nav.OpenSegment(from,to,mode),$"{mode} cut a lane corner");
                    from=to;
                }
            }
        }

        static void InterruptedRoute()
        {
            var nav=new Routes();
            var path=new List<Vector2>();
            var goal=Center+Vector2.right*16;
            var gate=Center+Vector2.right*8;
            var isolated=Center-Vector2.right*8;
            foreach (var side in new[]{Vector2.left,Vector2.right,Vector2.up,Vector2.down})
                nav.Block(isolated+side,0,Travel.Foot);
            // A short order with a long detour keeps the cell search suspended.
            for (int y=0;y<240;y++) nav.Scenery(new Vector2(gate.x,y+.5f),0,Travel.Foot,false);
            var walked=typeof(Routes).GetProperty("FootSpent",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            void Pause()
            {
                nav.NewTick();
                // Most of the tick's walking is used up, so he is left looking.
                walked.SetValue(nav,Routes.FootBudget-1000);
                Require(nav.PlanFoot(Center,goal,path,false)==null && path.Count==0,
                    "Expected a deferred walk around the closed gate");
                nav.NewTick();
            }
            // With the whole of a tick to look, the long way round a short order is steered and found at once.
            nav.NewTick();
            Require(nav.PlanFoot(Center,goal,path,false)==true && path.Count>1 && path[path.Count-1]==goal,
                "A short order with a long way round flooded the ground");

            Pause();
            Require(nav.PlanFoot(isolated,goal,path,true,true)==false && path.Count==0,
                "Resumed a different walker's route from a sealed cell");

            Pause();
            nav.Scenery(gate,0,Travel.Foot,true);
            nav.Scenery(goal,0,Travel.Foot,false);
            Require(nav.PlanFoot(Center,goal,path,true,true)==false && path.Count==0,
                "A blocked handoff silently moved to another cell");
            Require(nav.Plan(Center,goal,Travel.Foot,path) && path[path.Count-1]!=goal,
                "A click on solid ground lost its nearby station");
            nav.Scenery(goal,0,Travel.Foot,true);
            Require(nav.PlanFoot(Center,goal,path,false)==true && path.Count==1 && path[0]==goal,
                "Reopened gate retained a stale detour");
        }

        // While somebody else's long walk is being looked for, a short one round a corner is answered at once.
        static void ShortWalkPastQueue()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var walker=game.StageCheck(1,Role.Line,Center+Vector2.up*20).Leader;
            nav.Wall(Center+new Vector2(6,-6),Center+new Vector2(6,6));
            var path=new List<Vector2>();
            var near=Center+Vector2.right*12;
            void Ahead(int tick)
            {
                nav.NewTick(tick);
                nav.Enqueue(walker,-1,game.Map);
            }
            Ahead(1);
            Require(nav.PlanFoot(Center,near,path,false)==true && path.Count>1 && path[^1]==near,
                "A short walk waited behind somebody else's");
            Require(nav.PlanFoot(Center,Center+Vector2.right*60,path,false)==null && path.Count==0,
                "A long walk round a wall did not take its turn");
            int answered=0;
            while (answered<1000 && nav.PlanFoot(Center,near,path,false)==true) ++answered;
            Require(answered is >0 and <1000,"Short walks had no limit for a tick: "+answered);
            Ahead(2);
            Require(nav.PlanFoot(Center,near,path,false)==true,"The next tick kept the last one's count");
            var late=game.StageCheck(1,Role.Line,Center).Leader;
            Require(late.Accept(game.Map,Center+Vector2.right*60,late.LastOrder) && !late.FindingWay(2) &&
                late.FindingWay(2+Production.TicksPerSecond),"A wait of a second for a road went unsaid");
        }

        // Two legal endpoints can still draw the walker through a corner
        // between ticks. Keep the stride along the face, then clear the end.
        // The corner is where half a body still fits beside the bodywork.
        static void CornerSteps()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var walker=game.StageCheck(1,Role.Line,Center+Vector2.up*20).Leader;
            var driver=CheckTerrain.Truck(Center).Driver;
            nav.Traffic.Add(driver);
            // Two points share a cell at the nose of a parked hauler.
            var parked=Center+Vector2.right*.3f;
            driver.Begin(parked,Vector2.right,false,parked,1);
            var clear=Center+Vector2.right*5.45f;
            var inside=Center+Vector2.right*4.55f;
            var path=new List<Vector2>();
            Require(driver.Contains(inside) && !driver.Touches(clear) &&
                !nav.Around(clear,inside,parked,driver.Facing,Travel.Foot,path),"Detour ended inside the parked cab");
            nav.NewTick();
            Require(nav.Around(Center+Vector2.right*12,clear,parked,driver.Facing,Travel.Foot,path) && path.Count==1 &&
                path[0]==clear,"Clear stop beside the cab was lost");
            // Both points are outside and the stop is farther from the
            // centre, but the short diagonal still passes through the cab.
            var room=driver.Half+Vector2.one*RoadUser.Shoulder;
            parked=Center-room;
            driver.Begin(parked,Vector2.right,false,parked,1);
            var flank=Center+new Vector2(-.15f,.07f);
            var front=Center+new Vector2(.07f,-.15f);
            nav.NewTick();
            Require(driver.BlocksWalk(flank,front) && !nav.Around(flank,front,parked,driver.Facing,Travel.Foot,path) &&
                path.Count==0,"Escape path cut the cab corner");
            foreach (var axis in new[]{Vector2.right,new Vector2(.8f,.6f)})
            {
                driver.Begin(Center,axis,false,Center,1);
                nav.Walkers.Build(nav.Traffic);
                for (int end=-1;end<=1;end+=2)
                for (int side=-1;side<=1;side+=2)
                {
                    var outwards=axis*end;
                    var along=Vector2.Perpendicular(axis)*side;
                    var corner=Center+outwards*room.x+along*room.y;
                    var start=corner+outwards*.07f-along*.15f;
                    var goal=corner-outwards*.15f+along*.07f;
                    walker.Position=walker.Previous=start;
                    walker.ShareRoad(game.Map,1,false);
                    Require(!driver.Touches(start) && !driver.Touches(goal) && driver.Touches((start+goal)*.5f) &&
                        !walker.ClearStep(start,goal,nav),"Unprotected diagonal hull corner");
                    var slide=walker.OutsideHull(goal,nav);
                    Require(Vector2.Dot(slide-corner,outwards)>=0 && Vector2.Dot(slide-corner,along)>=.06f &&
                        (slide-start).sqrMagnitude<=(goal-start).sqrMagnitude && nav.OpenSegment(start,slide,Travel.Foot),
                        $"Clipped or stopped at corner: {start} -> {slide}");
                    walker.Position=slide;
                    Require(walker.OutsideHull(goal,nav)==goal,"Clear stride after rounding a corner was blocked");
                }
            }
        }

        static void RecessExit()
        {
            // A turn pins a walker in the notch between two blocked cells.
            // Both ends look open, but changing ends every stride traps them.
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var walker=game.StageCheck(1,Role.Line,Center+Vector2.up*20).Leader;
            var driver=new RoadUser(game.StageCheck(1,Role.Warden,Center).Leader);
            var inside=Center+new Vector2(1.25f,-.4f);
            var axis=new Vector2(.5f,-.866f);
            var at=inside-axis*1.43f-Vector2.Perpendicular(axis)*(driver.Half.y-.6f);
            nav.Traffic.Add(driver);
            for (int x=1;x<=4;x++)
                for (int y=0;y<3;y++)
                    if (x+y>1) nav.Block(Center+new Vector2(x,y),.51f,Travel.Foot);
            foreach (float heading in new[]{.45f,.5f,.55f})
            {
                driver.Begin(at,new Vector2(heading,-.866f).normalized,false,at,1);
                nav.Walkers.Build(nav.Traffic);
                walker.Position=walker.Previous=inside;
                Require(driver.Contains(walker.Position),"Missing recess contact");
                for (int tick=0;tick<50 && driver.Contains(walker.Position);tick++)
                {
                    walker.ShareRoad(game.Map,tick,false);
                    var step=walker.OutsideHull(walker.Position,nav);
                    Require((step-walker.Position).sqrMagnitude<=.081f*.081f && nav.OpenSegment(walker.Position,step,Travel.Foot),
                        "Walker jumped through a blocked shoulder");
                    walker.Position=step;
                }
                Require(!driver.Contains(walker.Position),"Walker oscillating in a recess");
            }
        }

        static void PairedObstructions()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var crew=game.StageCheck(1,Role.Line,Center+Vector2.up*20).People;
            var driver=CheckTerrain.Truck(Center).Driver;
            var goal=Center+Vector2.right*25;
            driver.Begin(Center,Vector2.right,true,goal,1);
            // A turn away from one casualty brings the second into view.
            for (int i=0;i<2;i++)
            {
                crew[i].Position=Center+new Vector2(8,i==0 ? 3 : -3);
                crew[i].Wound(true);
                driver.Bystanders.Add(crew[i]);
            }
            var route=new List<Vector2>();
            Require(nav.Around(Center,goal,crew[1].Position,Vector2.right,Travel.Wheel,route,true,driver) && route.Count!=0 &&
                route[route.Count-1]==goal,"No route past two casualties on an open road");
            var from=Center;
            foreach (var to in route)
            {
                for (int i=0;i<2;i++)
                    Require(Battlefield.DistanceToLine(crew[i].Position,from,to)>=driver.Half.y+RoadUser.Shoulder,
                        "Detour steered back over a casualty");
                from=to;
            }
            driver.Begin(goal,Vector2.right,false,goal,1);
            Require(nav.OpenSegment(Center,goal,Travel.Wheel),"A cleared lane retained a temporary obstruction");
        }

        // A person just outside the flank can be under the cab one tick
        // later. In reverse the same corner trails the direction of travel.
        static void BodyOnBend()
        {
            var half=Routes.WreckSize(Role.Hauler);
            foreach (bool reverse in new[]{false,true})
            {
                var game=OpenRoad();
                var truck=game.StageCheck(1,Role.Hauler,Center).Leader;
                truck.Team.Reserve=Skirmish.Load;
                var pad=Center+(reverse ? Vector2.down*WheelSteer.TruckRadius : new Vector2(15,12));
                Require(game.Move(game.Groups[truck.Team.Id],pad),"No order to turn");
                var verge=Center+Vector2.up*25;
                var person=game.StageCheck(1,Role.Sniper,verge).Leader;
                const int limit=30*Production.TicksPerSecond;
                while (truck.Velocity.magnitude<1.5f && game.Ticks<limit) game.Tick();
                Require(truck.Backing==reverse && truck.Velocity.magnitude>=1.5f,$"No rolling turn, reverse {reverse}");

                // Start 35 mm clear, as on the last clear approach in the
                // return trace. Measure at the front axle in both gears.
                var axles=AxleLayout.Truck;
                Vector2 BesideCab(float side) => truck.Position+truck.Facing*(axles.Wheelbase-axles.Rear)+
                    Vector2.Perpendicular(truck.Facing)*(side*(half.y+.035f));
                bool Inside(Vector2 p)
                {
                    var d=p-truck.Position;
                    return Mathf.Abs(Vector2.Dot(d,truck.Facing))<=half.x &&
                        Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(truck.Facing)))<=half.y;
                }

                // On the receding flank the truck can keep rolling. Verify
                // the opposite point really does enter its footprint.
                float hand=reverse ? -1 : 1;
                var swept=BesideCab(hand);
                person.Position=person.Previous=BesideCab(-hand);
                person.Wound(true,game.Ticks);
                game.Tick();
                Require(Inside(swept) && !Inside(person.Position) && truck.Backing==reverse,
                    $"Missing cab swing beside a clear shoulder, reverse {reverse}");

                var blocked=BesideCab(hand);
                person.Position=person.Previous=blocked;
                game.Tick();
                Require(!Inside(blocked) && person.Position==blocked && truck.Driver.HeldBy==person &&
                    truck.Position==truck.Previous && truck.Facing==truck.PreviousFacing,
                    $"Cab failed to stop clear of a person, reverse {reverse}");

                person.Position=person.Previous=verge;
                Require(game.AdvanceUntil(limit,()=>!truck.TravelPending) && (truck.Position-pad).sqrMagnitude<=1 && truck.Team.Reserve==Skirmish.Load,
                    $"Truck failed to finish after the shoulder cleared, reverse {reverse}");
            }
        }

        static void PinchedWalker()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var walker=game.StageCheck(1,Role.Line,Center+Vector2.up*20).Leader;
            walker.Position=walker.Previous=Center;
            var a=CheckTerrain.Truck(Center).Driver;
            var b=CheckTerrain.Truck(Center,id:1).Driver;
            float gap=a.Half.y-.09f;
            var first=Center-Vector2.up*gap;
            var second=Center+Vector2.right*gap;
            a.Begin(first,Vector2.right,true,first+Vector2.right,1);
            b.Begin(second,Vector2.up,true,second+Vector2.up,1);
            nav.Traffic.Add(a);
            nav.Traffic.Add(b);
            nav.Walkers.Build(nav.Traffic);
            walker.ShareRoad(game.Map,1,false);
            Require(a.Contains(Center) && b.Contains(Center),"Missing pinch");
            for (int i=0;i<3;i++)
            {
                var exit=walker.OutsideHull(walker.Position,nav);
                Require((exit-walker.Position).sqrMagnitude<=.081f*.081f && nav.OpenSegment(walker.Position,exit,Travel.Foot),
                    "Walker jumped between two turning corners");
                walker.Position=exit;
            }
            Require(!a.Contains(walker.Position) && !b.Contains(walker.Position),"Walker caught between two turning corners");

            // A reversing driver briefly looks away. Only leaving the
            // blocked area should reset the wait for the same obstruction.
            int wait=20*Production.TicksPerSecond;
            Require(!a.LaneBlocked(walker,0) && !a.LaneBlocked(null,wait-1) && a.LaneBlocked(walker.Team.People[1],wait),
                "Changing direction restarted the lane wait");
            a.Begin(first+Vector2.right*2,Vector2.right,true,first,1);
            a.Begin(first,Vector2.right,true,first+Vector2.right,1);
            Require(!a.LaneBlocked(walker,wait+2),"A later visit inherited the lane wait");
        }

        // Walk past a truck parked across the route. On the way back a
        // second truck occupies the left shoulder. On the last pass the
        // first truck pulls away as the walker starts to give it room.
        static void ParkedApproach()
        {
            var game=OpenRoad();
            var truck=game.StageCheck(1,Role.Hauler,Center).Leader;
            var walker=game.StageCheck(1,Role.Sniper,Center+Vector2.up*25).Leader;
            truck.Facing=Vector2.up;
            walker.Position=walker.Previous=Center-Vector2.right*18;
            Walk(1,Vector2.right);
            truck.Facing=Vector2.right;
            var neighbour=game.StageCheck(1,Role.Hauler,Center-Vector2.up*3.3f).Leader;
            Walk(2,Vector2.left);
            neighbour.Position=neighbour.Previous=Center+Vector2.up*32;
            Walk(3,Vector2.right);

            void Walk(int order,Vector2 direction)
            {
                var goal=Center+direction*18;
                walker.Facing=direction;
                Require(walker.Accept(game.Map,goal,order),"Approach refused");
                float early=0,peak=0;
                bool departing=false;
                for (int tick=0;tick<500 && walker.Walking;tick++)
                {
                    if (order==3 && !departing && early>.3f)
                    {
                        departing=truck.Accept(game.Map,goal+Vector2.right*19,1);
                        Require(departing,"Truck departure refused");
                    }
                    game.Tick();
                    var offset=walker.Position-Center;
                    float drift=offset.y;
                    if (Vector2.Dot(offset,direction)<-10) early=Mathf.Max(early,drift);
                    peak=Mathf.Max(peak,drift);
                    Require(drift>=-.05f && Vector2.Dot(walker.Position-walker.Previous,direction)>=-.001f &&
                        !truck.Driver.BlocksStep(walker.Previous,walker.Position,.25f),
                        $"Walker reversed or clipped truck on pass {order} at {offset}");
                }
                Require(early>=.15f && (order!=3 || departing && peak<=1) && !walker.Walking && walker.Goal==goal &&
                    (walker.Position-goal).sqrMagnitude<=.25f,
                    $"Pass {order}: early {early:F2}, peak {peak:F2}, end {walker.Position}");
            }
        }

        static void HoldBesideTraffic()
        {
            var game=OpenRoad();
            var team=game.StageCheck(1,Role.Line,Center);
            var person=team.Leader;
            game.Stop(game.Groups[team.Id]);
            Require(game.AdvanceUntil(80,()=>team.Holding),"Hold never arrived");
            var at=person.Position;
            var car=game.StageCheck(1,Role.Hauler,at-new Vector2(6,1)).Leader;
            car.Velocity=Vector2.right*5;
            var driver=new RoadUser(car);
            driver.Begin(car.Position,Vector2.right,true,at+Vector2.right*10,1);
            var nav=game.Map.Routes;
            nav.Traffic.Clear();
            nav.Traffic.Add(driver);
            nav.Walkers.Build(nav.Traffic);
            person.Steering=Vector2.zero;
            person.ShareRoad(game.Map,game.Ticks+1,false);
            person.Step(game.Map,game.Ticks+1);
            Require(person.Position==at,"A passing truck moved a held pedestrian");

            // The truck centre is nearer, but only the long tank nose touches.
            var tank=new RoadUser(game.StageCheck(1,Role.Tank,at-Vector2.right*12).Leader);
            driver.Begin(at+Vector2.right*(driver.Half.y+.8f),Vector2.up,false,at,0);
            tank.Begin(at-Vector2.right*(tank.Half.x-.06f),Vector2.right,false,at,0);
            nav.Traffic.Add(tank);
            nav.Walkers.Build(nav.Traffic);
            person.ShareRoad(game.Map,game.Ticks+2,false);
            person.Step(game.Map,game.Ticks+2);
            Require(!tank.Contains(person.Position) && !driver.Contains(person.Position) && (person.Position-at).magnitude<=.081f,
                "The nearer parked truck hid a tank contact");
        }

        // Hold the snapshot fixed while stepping the call clock. One partner
        // sees up the lane; the walker at the corner can't see through the wall.
        static void Warnings()
        {
            var game=OpenRoad();
            var map=game.Map;
            var car=game.StageCheck(1,Role.AFV,Center-Vector2.right*12).Leader;
            car.Velocity=Vector2.right*7;
            var driver=new RoadUser(car);
            driver.Begin(car.Position,Vector2.right,true,Center,1);
            map.Routes.Traffic.Add(driver);
            map.Routes.Walkers.Build(map.Routes.Traffic);
            map.BlockSite(Center+new Vector2(-2,-2),.2f,6);
            var team=game.StageCheck(1,Role.Sniper,Center+Vector2.up*20);
            var caller=team.People[0];
            var walker=team.People[1];
            walker.Position=Center-Vector2.up*2.4f;
            Require(walker.Accept(map,Center+Vector2.up*10,1) && walker.CheckPassage(map.Routes),"Corner route refused");
            void Expect(int tick,bool wait)
            {
                walker.ShareRoad(map,tick,true);
                Require(walker.WaitingForTraffic==wait,$"Traffic call at {tick}: expected wait={wait}");
            }
            void Call(int tick,float distance)
            {
                caller.Position=walker.Position+Vector2.up*distance;
                caller.Leg=Vector2.down;
                caller.ShareRoad(map,tick,true);
            }
            int word=Laws.MessageTicks(1);
            Expect(1,false);
            Call(2,5);
            Expect(1+word,false);
            Expect(2+word,true);
            Expect(2+2*word,false);
            // His own rifle drowns a shout, but not the radio in his ear.
            walker.FireUntil=1000;
            Call(40,10);
            Expect(40+word,false);
            team.Radio=1;
            Call(80,10);
            Expect(79+word,false);
            Expect(80+word,true);
            team.Radio=2;
            Call(120,10);
            Expect(119+word,false);
            // The unseen vehicle stopped. A report doesn't magically update.
            driver.Begin(car.Position,Vector2.right,false,Center,1);
            Expect(120+word,true);
            driver.Begin(Center,Vector2.right,false,Center,1);
            Expect(121+word,false);
            driver.Begin(car.Position,Vector2.right,true,Center,1);
            Expect(122+word,false);
            caller.DiveUntil=200;
            Call(160,5);
            Expect(160+word,false);
            driver.Side=driver.Alliance=-1;
            Call(200,5);
            Expect(200+word,false);
            walker.Position=Center+Vector2.up*2.4f;
            walker.Leg=Vector2.down;
            Expect(201+word,true);
            walker.Leg=Vector2.up;
            Expect(202+word,false);
        }

        static void BlindCorner(bool withCaller)
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,Role.AFV,Center-Vector2.right*30).Leader;
            var end=Center+Vector2.right*30;
            Require(car.Accept(game.Map,end,1),"Blind corner lane refused");
            while (car.Position.x<Center.x-12 && game.Ticks<300) game.Tick();
            var team=game.StageCheck(1,Role.Sniper,Center+Vector2.up*30);
            team.Radio=2;
            var walker=team.People[1];
            if (withCaller) team.Leader.Position=Center+Vector2.up*2.6f;
            // Far enough back that he is still beside the lane when the word is out.
            int heard=1+Laws.MessageTicks(1);
            float back=2.4f+team.Speed*heard*Skirmish.Step;
            walker.Position=Center-Vector2.up*back;
            for (float y=2;y<back;y++) game.Map.BlockSite(Center-new Vector2(2,y),.2f,6);
            walker.Facing=Vector2.up;
            var goal=Center+Vector2.up*10;
            Require(walker.Accept(game.Map,goal,1),"Blind corner walk refused");
            bool stopped=false;
            for (int step=1;step<=400 && (car.Walking || walker.Walking);step++)
            {
                Require(step>1 || !game.Map.ClearView(walker.Position,team.Stats.Eye,car.Position,car.Team.Stats.Eye),
                    "Missing blind corner");
                game.Tick();
                // Warned, he stops before he can see the car. Alone he only stops once he does.
                bool sees=game.Map.ClearView(walker.Position,team.Stats.Eye,car.Position,car.Team.Stats.Eye);
                if (walker.WaitingForTraffic && !stopped && sees==withCaller || !walker.WaitingForTraffic && !stopped && withCaller && sees)
                    throw new InvalidOperationException($"Blind corner: caller={withCaller}, step {step}, wait={walker.WaitingForTraffic}, "+
                        $"tick {game.Ticks}, sent={team.CallAt(game.Ticks).Sent}, car={car.Position} {car.Velocity}, caller={team.Leader.Position}, walker={walker.Position} {walker.Leg}");
                stopped|=walker.WaitingForTraffic;
                var delta=walker.Position-car.Position;
                Require(Mathf.Abs(delta.x)>=car.Driver.HalfLength || Mathf.Abs(delta.y)>=car.Driver.Half.y,
                    "Blind corner overlap");
            }
            Require((car.Position-end).sqrMagnitude<=.25f && (walker.Position-goal).sqrMagnitude<=.25f,
                $"Blind corner stalled: caller={withCaller}, {car.Position}, {walker.Position}");
        }

        static void QueuedDriver(Role role,bool resting)
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,role,Center).Leader;
            Require(car.Accept(game.Map,Center+Vector2.right*20,1),"Queue route refused");
            game.Tick();
            // Already queued when a stationary teammate is just beyond the
            // nose. Treating this case as parked leaves both waiting forever.
            car.Driver.Still=60;
            var walker=game.StageCheck(1,Role.Sniper,Center+Vector2.up*20).Leader;
            walker.Position=Center+Vector2.right*(car.Driver.HalfLength+.4f);
            if (resting)
            {
                walker.Duty=Duty.Resting;
                walker.RestUntil=game.Ticks+60;
            }
            var goal=walker.Goal;
            game.AdvanceTicks(25);
            Require(walker.Goal==goal && (!resting || walker.Duty==Duty.Resting) && Mathf.Abs(walker.Position.y-Center.y)>=.5f &&
                !car.Driver.Contains(walker.Position),$"Queued {role}: {walker.Position} beside {car.Position}");
        }

        // Two assigned trucks have the same long bodies as the freight
        // service. Don't creep into the tail of a queue, then resume promptly.
        static void FreightQueue()
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,Role.Hauler,Center).Leader;
            var lead=game.StageCheck(1,Role.Hauler,Center+Vector2.right*8.7f).Leader;
            var driver=new RoadUser(car);
            var other=new RoadUser(lead);
            float Follow(int tick,float gap,float travel=30)
            {
                var step=Vector2.right*travel;
                var ahead=Center+Vector2.right*gap;
                driver.Begin(Center,Vector2.right,true,Center+step,1);
                other.Begin(ahead,Vector2.right,true,ahead+step,1);
                driver.Meet(other,game.Map.Routes,tick);
                return driver.Pace;
            }
            Require(Follow(1,8.7f)<=0 && Follow(2,12)>0 && Follow(3,16)>=1,
                "Hauler closed on a queued truck or failed to resume");
            // Both trucks are backing up to their stops. Only the truck
            // behind our tail should stop the last eight centimetres.
            Require(Follow(4,-8.7f,-.08f)<=0 && Follow(5,8.7f,-.08f)>=1,"Short reverse braked for the wrong end of the queue");
        }

        // A delivery must reverse out along the same lane after unloading.
        // Both tracks and wheels need to get around it from bumper distance.
        static void DeliverySpur(Role role,bool crowded=false,Vector2 shift=default)
        {
            var game=OpenRoad();
            var cab=game.Inbound;
            Require(game.Wait(()=>cab.State==Freight.Unloading,DeliverySchedule.First),"Delivery missed the yard");
            var bay=cab.Position;
            var side=Vector2.Perpendicular(cab.Direction);
            bool medic=role==Role.Ambulance;
            var truck=Routes.WreckSize(Role.Hauler);
            var half=Routes.WreckSize(role);
            float offset=crowded ? (medic ? 2.83f : .87f) : 0;
            float slope=crowded ? (medic ? .48f : .15f) : 0;
            var approach=cab.Direction+side*slope;
            // Leave 8 cm from the angled bumper to the delivery's nearest corner.
            float setback=truck.x+(truck.y-offset)*slope+(half.x+.08f)*approach.magnitude;
            float Bumper() => Routes.Gap(half,approach.normalized,truck,cab.Direction,-cab.Direction*setback-side*offset);
            // A narrow hull touches with its own corner first.
            for (int i=0;i<20 && Mathf.Abs(Bumper()-.08f)>.001f;i++) setback+=.08f-Bumper();
            var start=bay-cab.Direction*setback-side*offset;
            var unit=game.StageCheck(1,role,start);
            var driver=unit.Leader;
            driver.Facing=approach.normalized;
            Require(Mathf.Abs(Routes.Gap(half,driver.Facing,truck,cab.Direction,start-bay)-.08f)<=.001f,
                $"{role} must start at bumper distance");
            var goal=bay+cab.Direction*24;
            // The yard's own digger parks across the spot he is sent to.
            var digger=game.Sections(1)[game.Groups.First(g=>g.Role==Role.Mole).Id].Leader;
            digger.Position=digger.Previous=bay+cab.Direction*40-side*20;
            Person parked=null;
            if (crowded)
            {
                // The destination stays occupied until the driver makes room for the delivery.
                goal=bay+cab.Direction*(14+shift.x)+side*((medic ? -2 : 2)+shift.y);
                Require(driver.Accept(game.Map,goal,1),"Yard order refused");
                parked=game.StageCheck(1,Role.Ambulance,goal).Leader;
                parked.Facing=-side;
            }
            else if (!game.Move(game.Groups[unit.Id],goal))
                throw new InvalidOperationException("Spur order refused");
            bool held=false, cleared=false;
            string stops="";
            // Tracks back off and pivot in place before they go on. While the delivery holds the lane the way open to them
            // can lead round the whole yard. Those metres take as long as this vehicle needs for them, and nothing else does.
            int patience=unit.Vehicle.Tracked ? 45 : 30;
            float straight=(goal-start).magnitude, longest=straight;
            for (int i=0;i<(patience+(longest-straight)/unit.Vehicle.OffRoadSpeed)*Production.TicksPerSecond;i++)
            {
                game.Tick();
                if (cab.Blocked) longest=Mathf.Max(longest,driver.RouteLeft);
                if (i%40==0) stops+=$" [{i} {cab.Position.x:F2}/{cab.Blocked} {driver.Position} face {driver.Facing} to {driver.RoadTarget} back {driver.Backing}]";
                if (cab.Blocked && !held)
                {
                    held=true;
                    var across=Vector2.Perpendicular(cab.Direction)*12;
                    Require(!game.Map.Routes.ParkedClear(cab.Position-across,cab.Position+across,Travel.Wheel,driver.Driver),
                        "Shortcut cut through a stopped delivery");
                }
                Require(!cab.Visible ||
                    !Routes.Overlap(role,driver.Position,driver.Facing,Role.Hauler,cab.Position,cab.Direction),
                    $"{role} crossed the reversing delivery");
                // Room for the delivery: backed up along the lane, or out of it.
                if (parked!=null && held && (Vector2.Dot(start-driver.Position,cab.Direction)>1 ||
                    !cab.Reserved(driver.Position,driver.Facing,Routes.WreckSize(role))))
                {
                    Require(parked.Accept(game.Map,goal-side*18,1),"Yard exit refused");
                    parked=null;
                }
                // The next load can enter the map while a tracked unit finishes parking.
                bool past=Vector2.Dot(driver.Position-bay,cab.Direction)>5;
                if (held && !cab.Visible && cab.Deliveries==1 && past) cleared=true;
                // Held up within 1.6 metres of its spot a vehicle stays there. A truck may roll up beside it, half a length away.
                if (cleared && past && !cab.Blocked && (!crowded || parked==null && driver.Goal==goal &&
                    (driver.Position-goal).magnitude<(unit.Vehicle.Tracked ? 1.6f : driver.Driver.HalfLength))) return;
            }
            throw new InvalidOperationException($"Delivery held {held}, now {cab.Position}, {role} {driver.Trace(game.Map.Routes)}{stops}");
        }

        // Just behind a convoy truck on its way out and a corner in its lane: neither can go on. The way
        // round starts beside the driver, and over the convoy's bonnet the road beyond is in plain view.
        static void BehindDelivery(Role role,float beside)
        {
            var game=OpenRoad();
            var cab=game.Inbound;
            game.Wait(()=>cab.State==Freight.Unloading,DeliverySchedule.First);
            while (cab.State!=Freight.Homebound) game.Tick();
            var side=Vector2.Perpendicular(cab.Direction);
            var start=cab.Position-cab.Direction*9.43f+side*beside;
            var unit=game.StageCheck(1,role,start);
            var driver=unit.Leader;
            driver.Facing=(cab.Direction*.99f-side*.12f).normalized;
            Require(game.Move(game.Groups[unit.Id],cab.Position+cab.Direction*60),"Order past the convoy refused");
            bool held=false;
            string stops="";
            for (int i=0;i<40*Production.TicksPerSecond;i++)
            {
                game.Tick();
                held|=cab.Blocked;
                if (i%40==0) stops+=$"\n [{i} {cab.Position}/{cab.Blocked} {driver.Position} face {driver.Facing} to {driver.RoadTarget} back {driver.Backing}]";
                Require(!cab.Visible ||
                    !Routes.Overlap(role,driver.Position,driver.Facing,Role.Hauler,cab.Position,cab.Direction),
                    $"{role} crossed the convoy");
                if (!cab.Visible && Vector2.Dot(driver.Position-start,cab.Direction)>20) return;
            }
            throw new InvalidOperationException($"{role} {beside} m beside the lane held the convoy {held}: {cab.State} at {cab.Position}, {driver.Trace(game.Map.Routes)}{stops}");
        }

        // From the walled end of the spur, out to ground the incoming truck needs.
        // The driver has to leave the lane, let the load in and park clear of it.
        static void DeliveryOverGoal(Role role)
        {
            var game=OpenRoad();
            var cab=game.Inbound;
            game.Wait(()=>cab.State==Freight.Unloading,DeliverySchedule.First);
            var bay=cab.Position;
            Require(game.Wait(()=>cab.State==Freight.Outbound && Vector2.Dot(bay-cab.Position,cab.Direction)<26,
                DeliverySchedule.Period),"Second delivery never came in");
            int trips=cab.Deliveries;
            var unit=game.StageCheck(1,role,bay+cab.Direction);
            var driver=unit.Leader;
            driver.Facing=-cab.Direction;
            var goal=bay-cab.Direction*9;
            Require(game.Move(game.Groups[unit.Id],goal),"Order into the spur refused");
            bool held=false, reached=false;
            string stops="";
            for (int i=0;i<60*Production.TicksPerSecond;i++)
            {
                game.Tick();
                held|=cab.Blocked;
                reached=!driver.TravelPending && (driver.Position-unit.Destination).sqrMagnitude<1 && (unit.Destination-goal).sqrMagnitude<100 &&
                    !cab.Reserved(driver.Position,driver.Facing,Routes.WreckSize(role));
                if (i%40==0) stops+=$" [{i} {cab.Position.x:F2}/{cab.Blocked} {driver.Position} face {driver.Facing} to {driver.RoadTarget} back {driver.Backing}]";
                Require(!cab.Visible ||
                    !Routes.Overlap(role,driver.Position,driver.Facing,Role.Hauler,cab.Position,cab.Direction),
                    $"{role} crossed the delivery");
                if (held && reached && cab.Deliveries>trips) return;
            }
            throw new InvalidOperationException($"{role} held the delivery {held}, reached its spot {reached}, {cab.Deliveries-trips} unloaded: {cab.State} at {cab.Position}, {driver.Trace(game.Map.Routes)}{stops}");
        }

        static void DeliveryFlank()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var cab=game.Inbound;
            for (int i=0;i<DeliverySchedule.First*20 && cab.State!=Freight.Unloading;i++) cab.Advance();
            nav.Deliveries.Add(cab);
            var truck=CheckTerrain.Truck(Center).Driver;
            var half=Routes.WreckSize(Role.Hauler);
            // The yard's stores stand on the other side.
            var side=-Vector2.Perpendicular(cab.Direction);
            var corner=cab.Position+cab.Direction*half.x+side*half.y;
            foreach (float skew in new[]{0f,.15f})
            {
                var facing=(cab.Direction-side*skew).normalized;
                var start=corner-Vector2.Perpendicular(facing)*(half.y+.048f)+facing*.15f;
                var next=start+facing*.08f;
                Require(nav.MayStep(truck,start,facing,next,facing) && !nav.MayStep(truck,start,facing,next-side*.01f,facing) &&
                    (skew!=0 || !nav.MayStep(truck,start,facing,start-facing*.08f,facing)),
                    "Delivery flank must allow separation and reject closing moves");
            }
        }

        static void ParkedCorner()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var parked=CheckTerrain.Truck(Center).Driver;
            parked.Begin(Center,Vector2.up,false,Center,0);
            nav.Traffic.Add(parked);
            var start=Center+new Vector2(-12,-15);
            var medic=new RoadUser(game.StageCheck(1,Role.Ambulance,start).Leader);
            var path=new List<Vector2>();
            bool Reach(Vector2 end)
            {
                nav.NewTick();
                medic.Begin(start,Vector2.up,true,end,1);
                medic.Still=40;
                return nav.Around(start,end,Center,parked.Facing,Travel.Wheel,path,driver:medic);
            }
            // It may stop as close as its own flank fits. The turn that takes it there is planned with the whole hull.
            var corner=Center+new Vector2(-parked.Half.y,parked.Half.x);
            var outward=new Vector2(-12,5).normalized;
            float flank=medic.Half.y+.25f;
            var clear=corner+outward*(flank+.03f);
            Require(!Reach(corner+outward*(flank-.03f)) && Reach(clear) && path.Count!=0 && path[^1]==clear,
                "Ambulance needs room for its flank at a parked corner, and no more");
        }

        // Nobody parks on a doorstep, even when sent right onto it, and one who was left there pulls off by itself.
        static void Doorstep(Role role)
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var house=new Structure(game.Structures.Count,"Farm","House",Center+Vector2.up*30,0,4,nav,Center);
            game.Map.Structures.Add(house);
            var driver=game.StageCheck(1,role,Center+Vector2.left*20).Leader;
            var group=game.Groups[driver.Team.Id];
            Require(nav.Free(house.Door,Travel.Wheel) && game.Move(group,house.Door),$"No way to the doorstep for {role}");
            Rest("parks on");
            Require(Vector2.Distance(driver.Position,house.Door)<=9 && Vector2.Distance(driver.Position,driver.Goal)<=1.6f &&
                group.Destination==driver.Goal,
                $"{role} sent to the door {house.Door} stopped at {driver.Position}, place {driver.Goal}, marked {group.Destination}");

            driver.Position=driver.Goal=house.Door+(house.Door-house.Doorway).normalized;
            Rest("stays on");

            void Rest(string what)
            {
                int still=0;
                game.AdvanceUntil(800,()=>still>=120,()=>still=driver.TravelPending || driver.Walking ? 0 : still+1);
                Require(still>=120 && !house.Threshold.Touches(driver.Position,driver.Facing,driver.Driver.Half),
                    $"{role} {what} a doorstep: {driver.Position}, {driver.Facing}, door {house.Door}, still {still}");
            }
        }

        // A squad stands round a parked vehicle, one man right at its nose. Sent off the other way it gets out from
        // among them and touches nobody.
        static void Hemmed(Role role)
        {
            var game=OpenRoad();
            var driver=game.StageCheck(1,role,Center).Leader;
            var squad=game.StageCheck(1,Role.Line,Center+Vector2.left*30);
            game.AdvanceTicks(20);
            var half=driver.Driver.Half+Vector2.one*.5f;
            var spots=new[]{ new Vector2(1,0),new Vector2(.6f,1),new Vector2(.6f,-1),new Vector2(-.6f,1),new Vector2(-.6f,-1),new Vector2(-1,0) };
            for (int i=0;i<squad.People.Length;i++)
            {
                var spot=spots[i%spots.Length];
                var person=squad.People[i];
                person.Position=person.Goal=driver.Position+driver.Facing*(spot.x*half.x)+Vector2.Perpendicular(driver.Facing)*(spot.y*half.y);
            }
            var from=driver.Position;
            Require(game.Move(game.Groups[driver.Team.Id],from-driver.Facing*60),$"{role} refused to leave");
            float near=float.MaxValue;
            for (int t=0;t<1200 && (driver.Position-from).sqrMagnitude<12*12;t++)
            {
                game.Tick();
                foreach (var person in squad.People)
                {
                    var off=person.Position-driver.Position;
                    near=Mathf.Min(near,Mathf.Max(Mathf.Abs(Vector2.Dot(off,driver.Facing))-driver.Driver.Half.x,
                        Mathf.Abs(Vector2.Dot(off,Vector2.Perpendicular(driver.Facing)))-driver.Driver.Half.y));
                }
            }
            Require((driver.Position-from).sqrMagnitude>=12*12 && near>=.2f,
                $"{role} among its own people: {from} -> {driver.Position} after a minute, nearest {near:F2} m");
        }

        static void OccupiedPost()
        {
            var game=OpenRoad();
            var mole=game.StageCheck(1,Role.Mole,Center).Leader;
            var man=game.StageCheck(1,Role.Sniper,Center+Vector2.left*20).Leader;
            game.Tick();
            // A slanted excavator parked over the post, as at Red Salt.
            var axis=new Vector2(-2.61f,-.55f).normalized;
            mole.Facing=axis;
            man.Position=man.Previous=Center+new Vector2(-2.61f,-.55f);
            var post=Center+new Vector2(-1.96f,-.35f);
            man.MarchGoal=post;
            man.Team.MarchOrder=man.Team.LastOrder;
            Require(man.Accept(game.Map,post,man.Team.LastOrder),"Post refused");
            game.AdvanceTicks(4*Production.TicksPerSecond);
            Require(mole.Driver.Contains(post) && man.Goal==post && !man.Walking &&
                Mathf.Abs(Vector2.Dot(man.Position-Center,Vector2.Perpendicular(axis)))>=mole.Driver.BrakingWidth,
                $"Still crowding the excavator at {man.Position}");
            var finish=Center+axis*20;
            mole.Accept(game.Map,finish,1);
            game.AdvanceTicks(20*Production.TicksPerSecond);
            Require((mole.Position-finish).sqrMagnitude<=1 && (man.Position-post).sqrMagnitude<=Person.AtPostSquared &&
                !man.TravelPending,$"After the excavator left: {mole.Position}, post {post}, man {man.Position}");
        }

        static void CasualtyAtStop()
        {
            var game=OpenRoad();
            var mole=game.StageCheck(1,Role.Mole,Center).Leader;
            var man=game.StageCheck(1,Role.Sniper,Center+Vector2.up*40).Leader;
            game.Tick();
            var stop=Center+Vector2.right*(mole.Driver.HalfLength+1.5f);
            man.Facing=Vector2.up;
            man.Position=man.Previous=stop;
            man.Health=Condition.Dead;
            mole.Accept(game.Map,stop,1);
            Require(game.AdvanceUntil(40,()=>mole.Driver.HeldBy==man),"No obstruction at the stop");
            mole.Driver.Still=20*Production.TicksPerSecond-1;
            game.Tick();
            Require(man.Position==stop,"The driver moved a casualty without help");
            var retreat=Center-Vector2.right*15;
            mole.Accept(game.Map,retreat,2);
            Require(game.Wait(()=>!mole.TravelPending,20) && (mole.Position-retreat).sqrMagnitude<=1 && man.Position==stop,
                "Driver failed to withdraw clear of the casualty");
        }

        // Somebody takes post at the nose of a truck that has begun to turn round, and stays. The driver works out another way round.
        static void PostInTurn()
        {
            var game=OpenRoad();
            var driver=game.StageCheck(1,Role.Hauler,Center).Leader;
            var post=game.StageCheck(1,Role.Line,Center+Vector2.left*30).People[0];
            game.AdvanceTicks(20);
            var from=driver.Position;
            Require(game.Move(game.Groups[driver.Team.Id],from-driver.Facing*60),"Truck refused to turn back");
            Require(game.AdvanceUntil(200,()=>driver.Turning) && !driver.Backing,"Truck did not begin its turn nose first");
            var spot=driver.Position+driver.Facing*(driver.Driver.HalfLength+.5f);
            for (int t=0;t<900 && (driver.Position-from).sqrMagnitude<12*12;t++)
            {
                post.Position=post.Goal=spot;
                game.Tick();
            }
            Require((driver.Position-from).sqrMagnitude>=12*12,
                $"Truck waits behind a post in the middle of its turn: {driver.Trace(game.Map.Routes)}");
        }

        // A building finished over a parked vehicle leaves it beside the work, clear of it and pointing as before.
        static void BuiltOver(Role role)
        {
            foreach (var off in new Vector2[]{ new(2,3),new(-5,3),new(6,-2),new(0,-4) })
            {
                var game=OpenRoad();
                var driver=game.StageCheck(1,role,Center).Leader;
                game.AdvanceTicks(20);
                var facing=driver.Facing;
                game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=Center+off,End=Center+off });
                Require(!game.Map.Routes.Hits(driver.Position,driver.Facing,driver.Driver.Half) && driver.Facing==facing &&
                    Vector2.Distance(driver.Position,Center)<=9,
                    $"{role} at {driver.Position} after an outpost was built over it {off}");
            }
        }

        // A supply truck caught by new works on its way drives on.
        static void BuiltOverFreight()
        {
            foreach (var off in new Vector2[]{ new(2,3),new(-5,3),new(6,-2),new(0,-4) })
            {
                var game=OpenRoad();
                var (run,_)=game.Carry(Center+Vector2.right*39.5f,Center+new Vector2(-33,12),"Built over");
                game.AdvanceUntil(400,()=>(run.Position-Center).sqrMagnitude<=12*12);
                var at=run.Position;
                game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=at+off,End=at+off });
                game.AdvanceTicks(200);
                Require(!game.Map.Routes.Hits(run.Position,run.Facing,run.Driver.Half) && (run.Position-at).sqrMagnitude>=9*9,
                    $"Supply truck {run.Trip()}, after an outpost was built over it at {at} {off}");
            }
        }

        // The short way turns from one lane into another, too tightly for a truck. It takes the way round the walls.
        static void TightCorner(bool freight)
        {
            var game=OpenRoad();
            var roads=game.Map.Routes;
            foreach (int side in new[]{ -1,1 })
            {
                var corner=Center+Vector2.up*(2.5f*side);
                roads.Stand(new(corner,corner+Vector2.left*20,.2f));
                roads.Stand(new(corner,Center+Vector2.up*(42*side),.2f));
            }
            roads.Stand(new(Center+new Vector2(5,-12),Center+new Vector2(5,12),.2f));
            Vector2 from=Center+Vector2.right*30, to=Center+Vector2.left*30;
            Site site=null;
            Person driver;
            if (freight) (driver,site)=game.Carry(from,to,"Behind a corner");
            else driver=game.StageCheck(1,Role.Hauler,from).Leader;
            if (!freight && !game.Move(game.Groups[driver.Team.Id],to)) throw new InvalidOperationException("No way round the walls");
            bool There() => freight ? driver.Brought(site) : !driver.TravelPending && (driver.Position-to).sqrMagnitude<9;
            int t=0;
            for (;t<3600 && !There();t++) game.Tick();
            Require(There(),
                $"{(freight ? "Freight" : "Truck")} stuck at a corner after {t/20} s: {driver.Trip()}");
        }

        // The only way into a yard is a gap in the wall of a lane, too narrow for a truck to turn into. It stops there and
        // says so, instead of trying the same turn again and again. Its men walk the rest.
        static void TightYard()
        {
            var game=OpenRoad();
            var roads=game.Map.Routes;
            Vector2 near=Center+Vector2.up*2.6f, far=Center+Vector2.down*2.6f;
            roads.Stand(new(far+Vector2.left*26,far+Vector2.right*26,.2f));
            foreach (int side in new[]{ -1,1 })
            {
                roads.Stand(new(near+Vector2.right*(2.3f*side),near+Vector2.right*(26*side),.2f));
                roads.Stand(new(near+Vector2.right*(26*side),near+new Vector2(26*side,30),.2f));
            }
            roads.Stand(new(near+new Vector2(-26,30),near+new Vector2(26,30),.2f));
            var driver=game.StageCheck(1,Role.Hauler,Center+Vector2.right*45).Leader;
            var truck=game.Groups[driver.Team.Id];
            Require(game.Move(truck,near+Vector2.up*18),"No way into the yard");
            int t=0, back=0;
            for (;t<1200 && driver.Team.Reply!=OrderReply.Short;t++)
            {
                game.Tick();
                if (driver.Backing) back++;
            }
            Require(!driver.TravelPending && driver.Team.Reply==OrderReply.Short && Vector2.Distance(driver.Position,Center)<=12,
                $"Truck before a gap it can't turn into: {t/20} s, backing for {back/20} s, {driver.Team.Reply}, {driver.Trace(roads)}");
        }

        // Beside one wall a tank edges clear and comes round to the ordered bearing. Between two it can't, and gives up,
        // because its doors and its repair wait for the turn.
        static void TurnBesideWalls(bool lane)
        {
            var game=OpenRoad();
            var tank=game.StageCheck(1,Role.Tank,Center+Vector2.left*30).Leader;
            foreach (int side in lane ? new[]{ -1,1 } : new[]{ 1 })
                game.Map.Routes.Stand(new(Center+new Vector2(-12,3*side),Center+new Vector2(12,3*side),.2f));
            Require(game.Move(game.Groups[tank.Team.Id],Center,arrival:Vector2.left),"Bearing refused");
            int still=0;
            game.AdvanceUntil(1200,()=>still>=20,()=>
                still=tank.TravelPending || tank.TurningHull || (tank.Position-Center).sqrMagnitude>16 ? 0 : still+1);
            Require(still>=20 && (Vector2.Dot(tank.Facing,Vector2.left)>.98f)!=lane,
                $"Tank between walls {lane}: {tank.Position} facing {tank.Facing}, turning {tank.TurningHull}");
        }

        static void BlockedParking()
        {
            var game=OpenRoad();
            var driver=game.StageCheck(1,Role.Hauler,Center).Leader;
            var ahead=Center+Vector2.right*(2*new RoadUser(driver).HalfLength+.16f);
            var lead=game.StageCheck(1,Role.Hauler,ahead).Leader;
            var truck=game.Groups[driver.Team.Id];
            var other=game.Groups[lead.Team.Id];
            game.Stop(other);
            Require(game.Move(truck,Center,arrival:Vector2.up),"Parking order refused");
            Require(game.AdvanceUntil(120,()=>driver.Aligning && driver.Headway==0) && driver.TravelPending &&
                driver.Driver.Behind==lead.Driver,"Truck did not wait to turn behind a held neighbour");

            // A turn that cannot start must not reserve a truck already at its stop.
            game.AdvanceUntil(300,()=>game.AvailableTruck(truck),()=>
                Require(driver.Position==Center && driver.Facing==Vector2.right && lead.Position==ahead,
                    "Blocked parking moved a truck through its neighbour"));
            Require(!driver.TravelPending && game.AvailableTruck(truck),
                "Blocked arrival bearing kept a parked truck out of service");

            // Repeat while the lead truck pulls away. A brief wait must preserve the turn.
            Require(game.Move(truck,Center,arrival:Vector2.up) && game.Move(other,ahead+Vector2.right*30),
                "Could not clear the parking lane");
            bool waited=false;
            for (int t=0;t<400;t++)
            {
                game.Tick();
                waited|=driver.Aligning && driver.Headway==0;
                Require(Routes.Gap(driver.Driver.Half,driver.Facing,lead.Driver.Half,lead.Facing,driver.Position-lead.Position)>0,
                    "Parking turn clipped a departing truck");
                if (waited && !driver.TravelPending) break;
            }
            Require(waited && !driver.TravelPending && driver.Facing.y>=.999f && (driver.Position-Center).sqrMagnitude<=1,
                $"Truck lost its arrival bearing after the lane cleared: {driver.Position}, {driver.Facing}");
        }

        // A truck turning to its bearing has used up its route, or lost it when the trip ended meanwhile. It finishes the turn at
        // its stop, and the other driver gets past without touching it, whichever of the two was there first.
        static void MeetWhileParking(bool first,bool ended,Vector2 bearing,Vector2 approach)
        {
            string scene=$"{(first ? "parking" : "oncoming")} truck listed first, trip ended {ended}, bearing {bearing}, {approach} away";
            var game=OpenRoad();
            Person Truck(Vector2 at) => game.StageCheck(1,Role.Hauler,at).Leader;
            // With a road to it he would come in on a curve and have nothing left to turn.
            var start=Center;
            var parking=first ? Truck(start) : null;
            var oncoming=Truck(Center+new Vector2(50,20));
            parking??=Truck(start);
            Require(game.Move(game.Groups[parking.Team.Id],Center,arrival:bearing),"Meeting order refused");
            game.AdvanceUntil(400,()=>parking.Aligning);
            if (ended) parking.EndApproach(game.Map);
            var stop=parking.Position;
            var goal=Center-Vector2.right*40;
            oncoming.Position=oncoming.Previous=stop+approach;
            oncoming.Facing=Vector2.left;
            Require(parking.Aligning && oncoming.Accept(game.Map,goal,1),
                $"Nobody parked in front of an oncoming truck: {scene}");
            float near=float.MaxValue;
            for (int t=0;t<60*Production.TicksPerSecond && (parking.TravelPending || oncoming.TravelPending);t++)
            {
                game.Tick();
                near=Mathf.Min(near,Routes.Gap(parking.Driver.Half,parking.Facing,oncoming.Driver.Half,oncoming.Facing,parking.Position-oncoming.Position));
                Require(!parking.Walking,$"A meeting drove the parking truck off its stop: {scene}");
            }
            // Coming round to the bearing shifts the middle by no more than the rear overhang.
            Require(!parking.TravelPending && Vector2.Dot(parking.Facing,bearing)>=.999f &&
                (parking.Position-stop).sqrMagnitude<=AxleLayout.Truck.Rear*AxleLayout.Truck.Rear,
                $"The parking truck did not finish its turn at the stop: {parking.Position-stop}, {parking.Facing}, {scene}");
            Require(!oncoming.TravelPending && (oncoming.Position-goal).sqrMagnitude<=1,
                $"The oncoming truck never got past the parking one: {oncoming.Position-stop}, {oncoming.Duty}, {scene}");
            Require(near>0,$"The two trucks touched: {near}, {scene}");
        }

        // The near shoulder of the exit lane is the next delivery's bay.
        // Leave enough room for both cabs through the turn and the return.
        static void BayTraffic()
        {
            var game=OpenRoad();
            var site=new Site { Name="Forward base",Type=Works.ForwardBase,Position=Center-Vector2.up*10 };
            var leaving=game.StageCheck(1,Role.Hauler,Center+new Vector2(-3,8),"Leaving").Leader;
            leaving.Team.Reserve=0;
            var (incoming,_)=game.Carry(site.Position,Center+new Vector2(26,10),"Incoming");
            site=game.Sites[^1];
            Require(game.Wait(()=>incoming.Walking && incoming.RouteLeft<24 && incoming.Team.Supply?.Bay!=null,20),
                "Delivery never approached the booked bay");
            var away=Center+new Vector2(72,8);
            Require(game.Move(game.Groups[leaving.Team.Id],away),"No way out of the yard");
            bool home=false;
            for (int t=0;t<60*Production.TicksPerSecond;t++)
            {
                game.Tick();
                home|=!leaving.TravelPending && (leaving.Position-away).sqrMagnitude<9;
                float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                Require(!Footprint.Overlap(incoming.Position,Yaw(incoming.Facing),2.6f,8.4f, leaving.Position,Yaw(leaving.Facing),
                    2.6f,8.4f,.05f),$"Bay collision at tick {game.Ticks}: {incoming.Position}, {leaving.Position}");
                Require(incoming.Team.Reserve+site.Ammo==Skirmish.Load,
                    $"Bay transfer left {incoming.Team.Reserve} aboard and {site.Ammo} at the base");
                if (Mathf.Max(incoming.Driver.Still,leaving.Driver.Still)>30*Production.TicksPerSecond) break;
                if (home && site.Ammo==Skirmish.Load) return;
            }
            throw new InvalidOperationException($"Bay traffic at tick {game.Ticks}: {incoming.Trip()}, "+
                $"{leaving.Trip()}, returned {home}, {site.Ammo} delivered");
        }

        static void ChangingGround()
        {
            var roads=new Routes();
            var at=Center;
            var axis=Vector2.right;
            var end=at+axis*50;
            var motor=new WheelSteer();
            float speed=4;
            WheelSteer.Result Move() => motor.Step(roads,null,ref at,ref axis,ref speed,end,true,false,
                AxleLayout.Truck,6,1,3.2f,out _);
            Require(Move()==WheelSteer.Result.Rolled,"Open road refused");
            var wall=Center+axis*25;
            var post=new Routes.Strip(wall-Vector2.up,wall+Vector2.up,.2f);
            roads.Stand(post);
            var previous=at;
            Require(Move()==WheelSteer.Result.Blocked && at==previous,"Driver kept a stale clear leg after the road closed");
            roads.Stand(post,true);
            Require(Move()==WheelSteer.Result.Rolled,"Reopened road refused");

            var path=new List<Vector2>();
            Require(roads.YardRoute(Center,end,path),"Open pickup refused");
            roads.Scenery(end,0,Travel.Wheel,false);
            Require(!roads.YardRoute(Center,end,path) && path.Count==0,"Closed pickup reused a road or silently moved");
            roads.Scenery(end,0,Travel.Wheel,true);
            Require(roads.YardRoute(Center,end,path) && path.Count==1 && path[0]==end,"Reopened pickup lost its last leg");

            for (int x=(int)Center.x;x<=(int)end.x;x++) roads.Pave(x,(int)wall.y);
            var truck=new Laws.GroundPace(VehicleLibrary.For("Hauler"));
            float Limit(float offset) => roads.RoadSpeed(path,0,wall+axis*offset,7,3,2.6f,truck);
            float cruise=Limit(0);
            roads.Survey((int)wall.x,(int)wall.y,new Laws.Ground(.11f,0,Laws.Pavement));
            float grade=Limit(0);
            roads.Trench(wall-Vector2.up*5,wall+Vector2.up*5);
            Require(grade<cruise && Limit(-5)<grade && Limit(0)<Limit(-5) && Limit(8)==cruise,
                "Driver did not anticipate rough ground and recover speed");

            // A blocked point on a cell boundary has two equally close exits.
            // Displacement prefers the earlier row-major cell (west), while a
            // reachable order keeps the first ring's exit (east).
            var blocked=Center-Vector2.right*.5f;
            roads.Block(blocked,1.2f,Travel.Wheel);
            Require(roads.Nearest(blocked,Travel.Wheel,out var free) && free==blocked+Vector2.left*1.5f &&
                roads.NearestReachable(end,blocked,Travel.Wheel,out var goal) && goal==blocked+Vector2.right*1.5f,
                "A tied exit changed sides at a blocked destination");

            // An off-centre click is closer to the second ring on the west
            // than either of the first ring's open diagonal cells on the east.
            roads.Block(Center,1,Travel.Foot);
            roads.Block(Center+new Vector2(-1,1),0,Travel.Foot);
            roads.Block(Center+new Vector2(-1,-1),0,Travel.Foot);
            Require(roads.NearestReachable(end,Center-Vector2.right*.4f,Travel.Foot,out goal) && goal==Center-Vector2.right*2,
                "Partial walk missed the nearest reachable station");
        }

        static void RouteRebuild()
        {
            var roads=new Routes();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            roads.Prepare();
            double first=timer.Elapsed.TotalMilliseconds;
            var goal=Center+Vector2.right*72;
            var parked=Center+Vector2.right*31;
            var path=new List<Vector2>();
            bool Bypass()
            {
                roads.NewTick();
                return roads.Around(Center,goal,parked,Vector2.right,Travel.Wheel,path) &&
                    path.Count>1 && path[^1].Equals(goal);
            }
            Require(Bypass(),"No room around a parked vehicle on open ground");
            var expected=path.ToArray();
            long before=roads.Expanded;
            timer.Restart();
            const int repeats=32;
            for (int i=0;i<repeats;i++)
            {
                Require(Bypass() && path.Count==expected.Length,"Temporary reservation changed the next detour");
                for (int j=0;j<path.Count;j++)
                    Require(path[j].Equals(expected[j]),"Detour drifted on unchanged ground");
            }
            timer.Stop();
            Debug.Log($"Route rebuild: open field {first:F3} ms, {repeats} wheel detours {timer.Elapsed.TotalMilliseconds:F3} ms, {roads.Expanded-before} cells");
            Require(roads.Revision==0 && roads.Plan(Center,goal,Travel.Wheel,path) && path.Count==1,
                "Temporary traffic left a permanent road closure");

            // Each square of a checkerboard is isolated from its diagonal
            // neighbours. Only edge squares join the surrounding road.
            var block=new Vector2(256.5f,256.5f);
            void Checkerboard(bool remove)
            {
                for (int y=0;y<8;y++)
                for (int x=0;x<8;x++)
                    if (((x+y)&1)!=0) roads.Block(block+new Vector2(x,y),0,Travel.Foot,remove);
            }
            Checkerboard(false);
            var exit=block+new Vector2(7,7);
            var inside=block+new Vector2(6,6);
            var outside=exit+Vector2.right;
            Require(roads.Reachable(exit,outside,Travel.Foot) && !roads.Reachable(inside,outside,Travel.Foot) &&
                !roads.Plan(inside,outside,Travel.Foot,path) && path.Count==0 && roads.Reachable(inside,outside,Travel.Wheel),
                "Fragmented ground joined isolated pockets or cut the wrong lane");
            Checkerboard(true);
            Require(roads.Reachable(inside,outside,Travel.Foot) && roads.Plan(inside,outside,Travel.Foot,path) && path.Count==1 &&
                path[0].Equals(outside),"Reopening the lane left a stale detour");
        }

        // The order ends off-centre in a trench cell. Backing the last metre
        // must not send the driver back and forth via the centre on replans.
        static void TrenchArrival()
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,Role.AFV,Center+Vector2.right).Leader;
            game.Map.Routes.Trench(Center-Vector2.up*5,Center+Vector2.up*5);
            var goal=Center+new Vector2(-.25f,.15f);
            Require(car.Accept(game.Map,goal,1),"Trench arrival refused");
            float travel=0;
            game.AdvanceTicks(10*Production.TicksPerSecond,()=>travel+=Vector2.Distance(car.Previous,car.Position));
            Require(!car.TravelPending && car.Velocity==Vector2.zero && (car.Position-goal).sqrMagnitude<=.01f && travel<=3,
                $"Trench arrival after {travel:F2} m: {car.Trace(game.Map.Routes)}");
        }

        static void Yard(bool outbound)
        {
            var game=OpenRoad();
            var map=game.Map;
            var roads=map.Routes;
            // Outbound he has a load for a base and backs into one of its bays at the end.
            var truck=outbound ? game.Carry(Center+Vector2.right*49.5f,Center,"Yard").truck : game.StageCheck(1,Role.Hauler,Center).Leader;
            truck.Position=truck.Previous=Center;
            for (int x=-26;x<=10;x++)
            for (int sign=-1;sign<=1;sign+=2)
                roads.Block(Center+new Vector2(x,sign*3),.51f,Travel.Wheel);
            if (!outbound) Require(truck.Accept(map,Center+Vector2.right*50,1),"No way out of the yard");
            Require(game.AdvanceUntil(60,()=>truck.Driver!=null && truck.Walking),"No way out of the yard");
            float direct=truck.RouteLeft;
            var blocker=Center+Vector2.right*8;
            void Bypass(int held)
            {
                roads.NewTick();
                truck.Driver.Still=held;
                truck.PassVehicle(roads,blocker,Vector2.right,game.Ticks);
            }
            uint before=game.LanFingerprint();
            Bypass(240);
            Require(truck.RouteLeft>=direct+40 && truck.RoadTarget.x<Center.x,
                $"Truck never took the fallback: {direct} -> {truck.RouteLeft}, {truck.Trace(roads)}");
            uint diverted=game.LanFingerprint();
            Require(before!=diverted,"LAN missed a committed detour before the truck moved");
            roads.NewTick();
            truck.PassVehicle(roads,Center-Vector2.right*8,Vector2.right,game.Ticks);
            Require(truck.RoadTarget.x<Center.x,"Truck immediately reversed its bypass");
            Require(game.LanFingerprint()==diverted,"A refused diversion changed LAN agreement");
        }

        static void Crossings(Role role)
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,role,Center-Vector2.right*30).Leader;
            var walker=game.StageCheck(1,Role.Sniper,Center+Vector2.up*20).Leader;
            int count=0,waits=0;
            float margin=100;
            foreach (int lead in new[]{ 8,13,18 })
            foreach (float start in new[]{ 1.8f,4.2f })
            for (int sign=-1;sign<=1;sign+=2)
            for (int slant=-1;slant<=1;slant++)
            {
                string label=$"{role} lead={lead}, start={sign*start}, slant={slant}";
                // Drive back the other way each time. Reissuing the same goal
                // preserves the jam watchdog across orders.
                car.Facing=count%2==0 ? Vector2.right : Vector2.left;
                var end=Center+car.Facing*30;
                Require(car.Accept(game.Map,end,++count),label+" refused drive");
                int limit=game.Ticks+300;
                while (Vector2.Dot(Center-car.Position,car.Facing)>lead && game.Ticks<limit) game.Tick();
                Require(car.Velocity.magnitude>=2,label+" failed rolling start");
                walker.Position=walker.Previous=Center-Vector2.up*(sign*start);
                var goal=Center+new Vector2(5*slant,10*sign);
                walker.Facing=(goal-walker.Position).normalized;
                Require(walker.Accept(game.Map,goal,count),label+" refused walk");
                bool waited=false;
                for (int t=0;t<500 && (car.Walking || walker.Walking);t++)
                {
                    game.Tick();
                    var move=walker.Position-walker.Previous;
                    var d=walker.Position-car.Position;
                    float gap=Mathf.Max(Mathf.Abs(d.y)-car.Driver.Half.y,Mathf.Abs(d.x)-car.Driver.HalfLength);
                    margin=Mathf.Min(margin,gap);
                    Require(gap>=.25f && move.y*sign>=-.001f && move.sqrMagnitude<=.36f &&
                        game.Map.Routes.OpenSegment(walker.Previous,walker.Position,Travel.Foot),
                        $"{label} t={t} gap={gap:F3}, step={move}, offset={d}");
                    waited|=walker.WaitingForTraffic;
                }
                Require(!car.Walking && !walker.Walking && walker.Goal==goal && (walker.Position-goal).sqrMagnitude<=.25f &&
                    (car.Position-end).sqrMagnitude<=.25f && (start>=2 || !waited),
                    $"{label} ended {car.Position}, {walker.Position}, waited={waited}");
                if (waited) ++waits;
            }
            Debug.Log($"Traffic sweep: {role} {count} crossings, {waits} waited, minimum margin {margin:F3} m");
        }
    }
}
