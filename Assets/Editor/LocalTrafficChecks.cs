using System;
using System.Collections.Generic;
using UnityEngine;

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
            DepartedDriver();
            HullPileup();
            HullCorners();
            FootClearance();
            NarrowGate();
            NarrowLane();
            StreetPriority();
            DeliverySpur(Role.IFV);
            DeliverySpur(Role.Hauler);
            DeliverySpur(Role.Hauler,crowded:true);
            DeliverySpur(Role.Ambulance,crowded:true);
            DeliveryFlank();
            ParkedCorner();
            LandingSpace();
            InterruptedRoute();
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
                var driver=new SupplyRun(at).Driver;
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
                    if (link!=0) throw new InvalidOperationException("Duplicate, stale or out-of-order road user");
                }
                traffic.Reverse();
                traffic.RemoveRange(0,pass==0 ? 60 : traffic.Count);
            }
            if (candidates>total/10) throw new InvalidOperationException("Road lookup no longer local");
            Debug.Log($"Traffic index: {candidates} candidates for {total} possible pairs");
        }

        static void DepartedDriver()
        {
            var roads=new Routes();
            var grid=new RoadGrid(roads.Size);
            var waiting=new SupplyRun(Center).Driver;
            var gone=new SupplyRun(Center+Vector2.right*9).Driver;
            gone.Begin(Center+Vector2.right*9,Vector2.left,true,Center,1);
            roads.Traffic.Add(waiting);
            // A scheduled truck has disappeared without becoming a wreck.
            // Both direct and indexed meetings must release its former lane.
            for (int i=0;i<2;i++)
            {
                waiting.Begin(Center,Vector2.right,true,Center+Vector2.right*16,1);
                waiting.YieldingTo=gone;
                grid.Meet(roads,i+1);
                if (waiting.YieldingTo!=null || waiting.Waiting || waiting.Pace!=1)
                    throw new InvalidOperationException("Still yielding to a truck removed with its site");
                if (i==0)
                    for (int n=0;n<7;n++)
                    {
                        var at=Center+Vector2.up*(50+n*35);
                        var parked=new SupplyRun(at).Driver;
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
                var driver=new SupplyRun(at).Driver;
                driver.Begin(at,Vector2.right,true,at,1);
                traffic.Add(driver);
            }
            // Include the exact 25 m limit across a tile boundary and a
            // dense queue. Index order is also the junction tie breaker.
            for (int i=0;i<8;i++) traffic[i].At=Center+Vector2.right*(i%2*25);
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
                        else if ((traffic[i].At-traffic[j].At).sqrMagnitude<=625)
                            throw new InvalidOperationException($"Missing driver pair {i}, {j}");
                    }
                    if (link!=0) throw new InvalidOperationException("Duplicate or out-of-order driver pair");
                }
                // Distant agreements still need to end, regardless of which
                // party comes first in snapshot order.
                var a=traffic[0];
                var b=traffic[99];
                var waiting=pass==0 ? a : b;
                waiting.YieldingTo=pass==0 ? b : a;
                grid.Meet(roads,100);
                if (waiting.YieldingTo!=null) throw new InvalidOperationException("Pass left active out of range");
                foreach (var driver in traffic) driver.Begin(driver.At,Vector2.right,true,driver.At,1);
                traffic.Reverse();
            }
            if (candidates>=total/10) throw new InvalidOperationException("Too many distant driver pairs");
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
            if (Vector2.Distance(driver.Position,at+Vector2.right*.8f)>.001f)
                throw new InvalidOperationException($"Skipped or repeated hull correction: {driver.Position-at}");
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
            if (wreck.Position!=corner || (tank.Position-at+Vector2.right*.06f).sqrMagnitude>1e-6f)
                throw new InvalidOperationException($"Missed the tank corner or pushed sideways: {tank.Position-at}");

            // Narrow chassis can park abreast without being pushed into the next lane.
            var first=Center-Vector2.right*10;
            var second=first+Vector2.up*(2*Routes.WreckSize(Role.Ambulance).y+.03f);
            var a=game.StageCheck(1,Role.Ambulance,first).Leader;
            var b=game.StageCheck(1,Role.Ambulance,second).Leader;
            a.Position=first;
            b.Position=second;
            game.Tick();
            if (a.Position!=first || b.Position!=second)
                throw new InvalidOperationException("Clear ambulance flanks pushed one another");
            b.Position-=Vector2.up*.09f;
            game.Tick();
            if ((a.Position-first+Vector2.up*.03f).sqrMagnitude>1e-6f ||
                (b.Position-second+Vector2.up*.06f).sqrMagnitude>1e-6f)
                throw new InvalidOperationException("A shallow flank contact failed to clear evenly in one tick");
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
            if (walker.Position!=clear) throw new InvalidOperationException("A near miss beside a casualty displaced a walker");
            walker.Position=legs+Vector2.up*(Skirmish.BodyGap-.04f);
            game.Tick();
            if (body.Position!=Center || (walker.Position-legs-Vector2.up*Skirmish.BodyGap).sqrMagnitude>1e-6f)
                throw new InvalidOperationException($"Foot contact slid along the casualty: {walker.Position-legs}");

            walker.Team.OrderedStance=Stance.Prone;
            walker.Facing=Vector2.left;
            walker.Position=Center-new Vector2(1.5f,Skirmish.BodyGap-.04f);
            game.Tick();
            if (walker.Stance!=Stance.Prone || Mathf.Abs(walker.Position.x-walker.Previous.x)>.001f ||
                Mathf.Abs(body.Position.y-walker.Position.y-Skirmish.BodyGap)>.001f)
                throw new InvalidOperationException("Overlapping legs displaced an ordered crawl along its length");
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
            if (!nav.OpenSegment(start,goal,Travel.Foot) || nav.Cruise(start,goal,Travel.Foot) ||
                nav.OpenSegment(start+Vector2.up,goal+Vector2.up,Travel.Foot) ||
                nav.Reachable(start,goal,Travel.Wheel) || nav.Plan(start,goal,Travel.Wheel,path))
                throw new InvalidOperationException("Expected a foot-only gate with no spare shoulder");

            if (nav.Around(start,goal,gate,Vector2.up,Travel.Foot,path))
                throw new InvalidOperationException("Walked through a vehicle blocking the only gate");
            if (!nav.NearestReachable(start,goal,Travel.Foot,out var station) || station!=goal ||
                !nav.Plan(start,goal,Travel.Foot,path) || path.Count!=1 || path[0]!=goal)
                throw new InvalidOperationException("The cleared gate still cut off the requested station");

            // From the gate the nearest centre is outside. The room is
            // reachable by stepping inside before turning past the wall end.
            var room=gate+new Vector2(3,4);
            void Turn(Vector2 a,Vector2 b)
            {
                if (nav.OpenSegment(a,b,Travel.Foot) || !nav.NearestReachable(a,b,Travel.Foot,out var stop) ||
                    stop!=b || !nav.Plan(a,b,Travel.Foot,path) || path.Count<2 || path[path.Count-1]!=b)
                    throw new InvalidOperationException("A gate turn lost the exact foot station");
                foreach (var step in path)
                {
                    if (!nav.OpenSegment(a,step,Travel.Foot)) throw new InvalidOperationException("Cut a wall end at the gate");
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
            if (nav.Reachable(outside,inside,Travel.Foot) || nav.Plan(outside,inside,Travel.Foot,path) || path.Count!=0)
                throw new InvalidOperationException("A closed gate kept its previous turns");
            nav.Scenery(gate+Vector2.up*.5f,0,Travel.Foot,true);
            nav.Scenery(gate-Vector2.up*.5f,0,Travel.Foot,true);
            Turn(inside,outside);
            var blocked=room+Vector2.up*.5f;
            nav.Scenery(blocked,0,Travel.Foot,false);
            if (!nav.NearestReachable(gate,blocked,Travel.Foot,out var partial,1) ||
                (partial-blocked).sqrMagnitude!=1 || !nav.Plan(gate,partial,Travel.Foot,path))
                throw new InvalidOperationException("The gate lost the nearest partial stop inside");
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
            if (!nav.NearestReachable(slot,exit,Travel.Foot,out partial,1) ||
                !nav.Plan(slot,partial,Travel.Foot,path) || path[path.Count-1]!=partial)
                throw new InvalidOperationException("A walker with no nearby grid centre lost the exit");

            var walker=game.StageCheck(1,Role.Line,start).Leader;
            walker.Position=walker.Previous=start;
            if (!walker.Accept(map,goal,1) || walker.Short) throw new InvalidOperationException("Gate order shortened");
            for (int tick=1;tick<=300 && walker.Walking;tick++)
            {
                nav.NewTick(tick);
                walker.Previous=walker.Position;
                walker.CheckPassage(nav);
                walker.Step(map,tick);
                if (!nav.OpenSegment(walker.Previous,walker.Position,Travel.Foot))
                    throw new InvalidOperationException("Walker crossed a wall end");
            }
            if (walker.TravelPending || walker.Position!=goal)
                throw new InvalidOperationException("Walker stopped at the open gate: "+walker.Trace(nav));
        }

        static void LandingSpace()
        {
            var game=OpenRoad();
            var roads=game.Map.Routes;
            var carrier=game.StageCheck(1,Role.Hauler,Center);
            carrier.Leader.Facing=Vector2.right;
            var squad=game.StageCheck(1,Role.Line,Center+Vector2.up*18);
            squad.Riding=carrier;
            var turn=Center+Vector2.right*8;
            var owner=new object();
            roads.HoldBay(owner,Center,WheelSteer.DockSweep(Center,turn));
            if (game.TransportDoor(carrier,Center,out _) || game.Dismount(squad,carrier,false) ||
                squad.Riding!=carrier || roads.Landings.Count!=0)
                throw new InvalidOperationException("A blocked landing published part of the squad");
            roads.LeaveBay(owner);
            if (!game.TransportDoor(carrier,Center,out var door)) throw new InvalidOperationException("No clear boarding lane");
            int ground=roads.Revision;
            roads.MarkImpact(door);
            int pits=roads.ImpactHash;
            roads.MarkImpact(door);
            if (pits==0 || roads.ImpactHash!=pits || roads.Revision!=ground || !roads.Free(door,Travel.Foot) ||
                game.TransportDoor(carrier,door,out var changed) && changed==door)
                throw new InvalidOperationException("Blast pit changed navigation or retained the boarding door");
            if (!game.Dismount(squad,carrier,false) || roads.Landings.Count!=squad.People.Length)
                throw new InvalidOperationException("A clear flank failed to receive the whole squad");
            foreach (var p in squad.People)
                if (roads.BadLanding(p.Position) || !roads.HitsLanding(p.Position,Vector2.right,Vector2.one))
                    throw new InvalidOperationException("Dismount used broken or unreserved ground");
            var freight=new SupplyRun(Center).Driver;
            if (roads.WreckClear(freight,squad.Position,Vector2.right))
                throw new InvalidOperationException("Relocated freight through a dismount");
            roads.NewTick();
            if (roads.Landings.Count!=0) throw new InvalidOperationException("Stale dismount reservations");
            squad.Riding=carrier;
            roads.HoldBay(owner,Center,WheelSteer.DockSweep(Center,turn));
            if (!game.Dismount(squad,carrier,true)) throw new InvalidOperationException("Reserved lane trapped a wreck survivor");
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
            var a=new SupplyRun(map,right,left+new Vector2(-3,12)).Driver;
            var b=new SupplyRun(map,left,right+new Vector2(3,12)).Driver;
            roads.Traffic.Add(b);
            roads.Traffic.Add(a);
            void Approach(int tick,Vector2 at)
            {
                a.Begin(at,Vector2.right,true,right,1);
                b.Begin(right,Vector2.left,true,left,1);
                grid.ReserveStreets(roads,tick);
            }
            Approach(1,left);
            if (!a.OwnsStreet || b.OwnsStreet || b.Pace>=1)
                throw new InvalidOperationException("Street arbitration followed snapshot order");
            roads.Traffic.Reverse();
            Approach(2,Center);
            var crossing=Center+new Vector2(25.75f,6.3f);
            var tank=new RoadUser(game.StageCheck(1,Role.Tank,crossing).Leader,null);
            bool CanCross() => roads.WreckStep(tank,crossing,Vector2.down,crossing+Vector2.down*.1f,Vector2.down);
            if (CanCross() || tank.Behind!=a)
                throw new InvalidOperationException("A tank entered the moving truck's reserved exit");
            tank.Begin(crossing,Vector2.down,true,crossing+Vector2.down*16,1);
            a.Still=80;
            if (CanCross()) throw new InvalidOperationException("A queue opened its exit to a stranger");
            a.Behind=tank;
            if (!CanCross()) throw new InvalidOperationException("Reserved exit trapped its own crossing blocker");
            tank.Begin(crossing,Vector2.down,true,crossing-Vector2.right*16,1);
            if (CanCross()) throw new InvalidOperationException("Oncoming traffic took a queued driver's exit");
            var stop=Center+Vector2.right*14;
            a.Begin(stop,Vector2.right,false,stop,1);
            grid.ReserveStreets(roads,3);
            if (!CanCross() || !a.OwnsStreet || b.OwnsStreet || !a.StreetBlocks(a.At,a.Facing,Vector2.one))
                throw new InvalidOperationException("Parking in the pinch must block the hull and release the unused exit");
            Approach(4,stop);
            if (!a.OwnsStreet || CanCross())
                throw new InvalidOperationException("A departing truck failed to reclaim its exit");
            a.Begin(Center+Vector2.right*19,Vector2.right,false,right,1);
            grid.ReserveStreets(roads,5);
            if (!a.OwnsStreet || b.OwnsStreet)
                throw new InvalidOperationException("Released a street with the rear still inside");
            a.Begin(Center+Vector2.right*22,Vector2.right,false,right,1);
            grid.ReserveStreets(roads,6);
            if (a.OwnsStreet || b.OwnsStreet)
                throw new InvalidOperationException("Parked beyond a pinch kept ownership or left its exit clear");
            a.Begin(right+Vector2.up*12,Vector2.right,false,right,1);
            grid.ReserveStreets(roads,7);
            if (a.OwnsStreet || !b.OwnsStreet)
                throw new InvalidOperationException("Street did not reopen after physical exit");
            var obstacle=new SupplyRun(Center-Vector2.right*22).Driver;
            obstacle.Begin(Center-Vector2.right*22,Vector2.left,false,left,1);
            roads.Traffic.Add(obstacle);
            b.Begin(right,Vector2.left,false,right,1);
            grid.ReserveStreets(roads,8);
            b.Begin(right,Vector2.left,true,left,1);
            grid.ReserveStreets(roads,9);
            if (b.OwnsStreet) throw new InvalidOperationException("Reserved a street with a blocked exit");
            for (int x=-16;x<=16;x++)
                roads.Scenery(Center+new Vector2(x,2),0,Travel.Wheel,true);
            grid.ReserveStreets(roads,10);
            if (roads.SingleTrack(Center) || b.OwnsStreet)
                throw new InvalidOperationException("Reopened wheel ground retained a street request");
            var diagonal=Center+Vector2.up*15;
            for (int x=-8;x<=8;x++)
            for (int side=-1;side<=1;side+=2)
                roads.Block(diagonal+new Vector2(x,x+side*3),0,Travel.Wheel);
            if (!roads.SingleTrack(diagonal))
                throw new InvalidOperationException("Diagonal single track left unprotected");
        }

        static void NarrowLane()
        {
            var nav=new Routes();
            // A 3:1 ray touches (5,2) relative to the start cell's lower
            // corner. Both side cells must count, in both directions.
            var far=Center+new Vector2(3,1)*100.22f;
            var corner=Center+new Vector2(5,1);
            nav.Scenery(corner,0,Travel.Foot,false);
            if (nav.OpenSegment(Center,far,Travel.Foot) || nav.OpenSegment(far,Center,Travel.Foot) ||
                !nav.OpenSegment(Center,far,Travel.Wheel))
                throw new InvalidOperationException("Long diagonal missed a closed corner");
            nav.Scenery(corner,0,Travel.Foot,true);
            if (!nav.OpenSegment(Center,far,Travel.Foot)) throw new InvalidOperationException("Corner stayed closed");

            for (int x=-8;x<=8;x++)
            for (int side=-1;side<=1;side+=2)
                nav.Block(Center+new Vector2(x,side),0,Travel.Foot|Travel.Wheel);
            // The first centre is behind the start and the last is beyond the stop.
            var start=Center+new Vector2(-4.75f,-.25f);
            var goal=Center+new Vector2(4.75f,-.25f);
            var path=new List<Vector2>();
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                if (!nav.Plan(start,goal,mode,path) || path.Count!=1 || path[0]!=goal)
                    throw new InvalidOperationException($"{mode} reversed to visit a cell centre in a straight lane");
                nav.Block(Center,0,mode);
                if (!nav.Plan(start,goal,mode,path) || path.Count<2 || path[path.Count-1]!=goal)
                    throw new InvalidOperationException($"{mode} lost the route around a closed lane");
                var from=start;
                foreach (var to in path)
                {
                    if (!nav.OpenSegment(from,to,mode)) throw new InvalidOperationException($"{mode} cut a lane corner");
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
            void Pause()
            {
                nav.NewTick();
                if (nav.PlanFoot(Center,goal,path,false)!=null || path.Count!=0)
                    throw new InvalidOperationException("Expected a deferred walk around the closed gate");
                nav.NewTick();
            }
            Pause();
            if (nav.PlanFoot(isolated,goal,path,true,true)!=false || path.Count!=0)
                throw new InvalidOperationException("Resumed a different walker's route from a sealed cell");

            Pause();
            nav.Scenery(gate,0,Travel.Foot,true);
            nav.Scenery(goal,0,Travel.Foot,false);
            if (nav.PlanFoot(Center,goal,path,true,true)!=false || path.Count!=0)
                throw new InvalidOperationException("A blocked handoff silently moved to another cell");
            if (!nav.Plan(Center,goal,Travel.Foot,path) || path[path.Count-1]==goal)
                throw new InvalidOperationException("A click on solid ground lost its nearby station");
            nav.Scenery(goal,0,Travel.Foot,true);
            if (nav.PlanFoot(Center,goal,path,false)!=true || path.Count!=1 || path[0]!=goal)
                throw new InvalidOperationException("Reopened gate retained a stale detour");
        }

        // Two legal endpoints can still draw the walker through a corner
        // between ticks. Keep the stride along the face, then clear the end.
        static void CornerSteps()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var walker=game.StageCheck(1,Role.Line,Center+Vector2.up*20).Leader;
            var driver=new SupplyRun(Center).Driver;
            nav.Traffic.Add(driver);
            // Two points share a cell at the nose of a parked hauler.
            var parked=Center+Vector2.right*.4f;
            driver.Begin(parked,Vector2.right,false,parked,1);
            var clear=Center+Vector2.right*5.4f;
            var inside=Center+Vector2.right*4.55f;
            var path=new List<Vector2>();
            if (!driver.Contains(inside) || driver.Contains(clear) ||
                nav.Around(clear,inside,parked,driver.Facing,Travel.Foot,path))
                throw new InvalidOperationException("Detour ended inside the parked cab");
            nav.NewTick();
            if (!nav.Around(Center+Vector2.right*12,clear,parked,driver.Facing,Travel.Foot,path) ||
                path.Count!=1 || path[0]!=clear)
                throw new InvalidOperationException("Clear stop beside the cab was lost");
            // Both points are outside and the stop is farther from the
            // centre, but the short diagonal still passes through the cab.
            parked=Center-driver.Half;
            driver.Begin(parked,Vector2.right,false,parked,1);
            var flank=Center+new Vector2(-.15f,.07f);
            var front=Center+new Vector2(.07f,-.15f);
            nav.NewTick();
            if (!driver.BlocksStep(flank,front) || nav.Around(flank,front,parked,driver.Facing,Travel.Foot,path) ||
                path.Count!=0) throw new InvalidOperationException("Escape path cut the cab corner");
            foreach (var axis in new[]{Vector2.right,new Vector2(.8f,.6f)})
            {
                driver.Begin(Center,axis,false,Center,1);
                nav.Walkers.Build(nav.Traffic);
                for (int end=-1;end<=1;end+=2)
                for (int side=-1;side<=1;side+=2)
                {
                    var outwards=axis*end;
                    var along=Vector2.Perpendicular(axis)*side;
                    var corner=Center+outwards*driver.HalfLength+along*driver.Half.y;
                    var start=corner+outwards*.07f-along*.15f;
                    var goal=corner-outwards*.15f+along*.07f;
                    walker.Position=walker.Previous=start;
                    walker.ShareRoad(game.Map,1,false);
                    if (driver.Contains(start) || driver.Contains(goal) || !driver.Contains((start+goal)*.5f) ||
                        walker.ClearStep(start,goal,nav)) throw new InvalidOperationException("Unprotected diagonal hull corner");
                    var slide=walker.OutsideHull(goal,nav);
                    if (Vector2.Dot(slide-corner,outwards)<0 || Vector2.Dot(slide-corner,along)<.06f ||
                        (slide-start).sqrMagnitude>(goal-start).sqrMagnitude || !nav.OpenSegment(start,slide,Travel.Foot))
                        throw new InvalidOperationException($"Clipped or stopped at corner: {start} -> {slide}");
                    walker.Position=slide;
                    if (walker.OutsideHull(goal,nav)!=goal)
                        throw new InvalidOperationException("Clear stride after rounding a corner was blocked");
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
            var driver=new RoadUser(game.StageCheck(1,Role.Warden,Center).Leader,null);
            var at=Center+new Vector2(-.386f,.309f);
            nav.Traffic.Add(driver);
            for (int x=1;x<=4;x++)
                for (int y=0;y<3;y++)
                    if (x+y>1) nav.Block(Center+new Vector2(x,y),.51f,Travel.Foot);
            foreach (float heading in new[]{.45f,.5f,.55f})
            {
                driver.Begin(at,new Vector2(heading,-.866f).normalized,false,at,1);
                nav.Walkers.Build(nav.Traffic);
                walker.Position=walker.Previous=Center+new Vector2(1.25f,-.4f);
                if (!driver.Contains(walker.Position)) throw new InvalidOperationException("Missing recess contact");
                for (int tick=0;tick<50 && driver.Contains(walker.Position);tick++)
                {
                    walker.ShareRoad(game.Map,tick,false);
                    var step=walker.OutsideHull(walker.Position,nav);
                    if ((step-walker.Position).sqrMagnitude>.081f*.081f || !nav.OpenSegment(walker.Position,step,Travel.Foot))
                        throw new InvalidOperationException("Walker jumped through a blocked shoulder");
                    walker.Position=step;
                }
                if (driver.Contains(walker.Position)) throw new InvalidOperationException("Walker oscillating in a recess");
            }
        }

        static void PairedObstructions()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var crew=game.StageCheck(1,Role.Line,Center+Vector2.up*20).People;
            var driver=new SupplyRun(Center).Driver;
            var goal=Center+Vector2.right*25;
            driver.Begin(Center,Vector2.right,true,goal,1);
            // A turn away from one casualty brings the second into view.
            for (int i=0;i<2;i++)
            {
                crew[i].Position=Center+new Vector2(8,i==0 ? 3 : -3);
                crew[i].Wound(true);
                driver.LaneBlocked(crew[i],i);
            }
            var route=new List<Vector2>();
            if (!nav.Around(Center,goal,crew[1].Position,Vector2.right,Travel.Wheel,route,true,driver) ||
                route.Count==0 || route[route.Count-1]!=goal)
                throw new InvalidOperationException("No route past two casualties on an open road");
            var from=Center;
            foreach (var to in route)
            {
                for (int i=0;i<2;i++)
                    if (Battlefield.DistanceToLine(crew[i].Position,from,to)<4.4f)
                        throw new InvalidOperationException("Detour steered back over a casualty");
                from=to;
            }
            driver.Begin(goal,Vector2.right,false,goal,1);
            if (driver.OtherBody!=null || !nav.OpenSegment(Center,goal,Travel.Wheel))
                throw new InvalidOperationException("A cleared lane retained a temporary obstruction");
        }

        // A person just outside the flank can be under the cab one tick
        // later. In reverse the same corner trails the direction of travel.
        static void BodyOnBend()
        {
            var half=Routes.WreckSize(Role.Hauler);
            foreach (bool reverse in new[]{false,true})
            {
                var game=OpenRoad();
                var truck=new SupplyRun(Center) { Cargo=Skirmish.Load };
                var pad=Center+(reverse ? Vector2.down*WheelSteer.TruckRadius : new Vector2(15,12));
                truck.ReplacePad(pad);
                game.Sites.Add(new Site { Type=Works.Depot,Position=Center+Vector2.right*40,Run=truck });
                var verge=Center+Vector2.up*25;
                var person=game.StageCheck(1,Role.Sniper,verge).Leader;
                const int limit=30*Production.TicksPerSecond;
                while (truck.Speed<1.5f && game.Ticks<limit) game.Tick();
                if (truck.Backing!=reverse || truck.Speed<1.5f)
                    throw new InvalidOperationException($"No rolling turn, reverse {reverse}");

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
                if (!Inside(swept) || Inside(person.Position) || truck.Backing!=reverse)
                    throw new InvalidOperationException($"Missing cab swing beside a clear shoulder, reverse {reverse}");

                var blocked=BesideCab(hand);
                person.Position=person.Previous=blocked;
                game.Tick();
                if (Inside(blocked) || person.Position!=blocked || truck.Driver.HeldBy!=person ||
                    truck.Position!=truck.Previous || truck.Facing!=truck.PreviousFacing)
                    throw new InvalidOperationException($"Cab failed to stop clear of a person, reverse {reverse}");

                person.Position=person.Previous=verge;
                for (int t=0;t<limit && !truck.AtHome;t++) game.Tick();
                if (!truck.AtHome || truck.Home!=pad || truck.Cargo!=Skirmish.Load)
                    throw new InvalidOperationException($"Truck failed to finish after the shoulder cleared, reverse {reverse}");
            }
        }

        static void PinchedWalker()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var walker=game.StageCheck(1,Role.Line,Center+Vector2.up*20).Leader;
            walker.Position=walker.Previous=Center;
            var a=new SupplyRun(Center).Driver;
            var b=new SupplyRun(Center).Driver;
            float gap=a.Half.y-.09f;
            var first=Center-Vector2.up*gap;
            var second=Center+Vector2.right*gap;
            a.Begin(first,Vector2.right,true,first+Vector2.right,1);
            b.Begin(second,Vector2.up,true,second+Vector2.up,1);
            nav.Traffic.Add(a);
            nav.Traffic.Add(b);
            nav.Walkers.Build(nav.Traffic);
            walker.ShareRoad(game.Map,1,false);
            if (!a.Contains(Center) || !b.Contains(Center)) throw new InvalidOperationException("Missing pinch");
            for (int i=0;i<3;i++)
            {
                var exit=walker.OutsideHull(walker.Position,nav);
                if ((exit-walker.Position).sqrMagnitude>.081f*.081f || !nav.OpenSegment(walker.Position,exit,Travel.Foot))
                    throw new InvalidOperationException("Walker jumped between two turning corners");
                walker.Position=exit;
            }
            if (a.Contains(walker.Position) || b.Contains(walker.Position))
                throw new InvalidOperationException("Walker caught between two turning corners");

            // A reversing driver briefly looks away. Only leaving the
            // blocked area should reset the wait for the same obstruction.
            int wait=20*Production.TicksPerSecond;
            if (a.LaneBlocked(walker,0) || a.LaneBlocked(null,wait-1) || !a.LaneBlocked(walker.Team.People[1],wait))
                throw new InvalidOperationException("Changing direction restarted the lane wait");
            a.Begin(first+Vector2.right*2,Vector2.right,true,first,1);
            a.Begin(first,Vector2.right,true,first+Vector2.right,1);
            if (a.LaneBlocked(walker,wait+2))
                throw new InvalidOperationException("A later visit inherited the lane wait");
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
                if (!walker.Accept(game.Map,goal,order)) throw new InvalidOperationException("Approach refused");
                float early=0,peak=0;
                bool departing=false;
                for (int tick=0;tick<500 && walker.Walking;tick++)
                {
                    if (order==3 && !departing && early>.3f)
                    {
                        departing=truck.Accept(game.Map,goal+Vector2.right*19,1);
                        if (!departing) throw new InvalidOperationException("Truck departure refused");
                    }
                    game.Tick();
                    var offset=walker.Position-Center;
                    float drift=offset.y;
                    if (Vector2.Dot(offset,direction)<-10) early=Mathf.Max(early,drift);
                    peak=Mathf.Max(peak,drift);
                    if (drift<-.05f || Vector2.Dot(walker.Position-walker.Previous,direction)<-.001f ||
                        truck.Driver.BlocksStep(walker.Previous,walker.Position,.25f))
                        throw new InvalidOperationException($"Walker reversed or clipped truck on pass {order} at {offset}");
                }
                if (early<.15f || order==3 && (!departing || peak>1) || walker.Walking || walker.Goal!=goal ||
                    (walker.Position-goal).sqrMagnitude>.25f)
                    throw new InvalidOperationException($"Pass {order}: early {early:F2}, peak {peak:F2}, end {walker.Position}");
            }
        }

        static void HoldBesideTraffic()
        {
            var game=OpenRoad();
            var team=game.StageCheck(1,Role.Line,Center);
            var person=team.Leader;
            game.Stop(game.Groups[team.Id]);
            for (int i=0;i<80 && !team.Holding;i++) game.Tick();
            if (!team.Holding) throw new InvalidOperationException("Hold never arrived");
            var at=person.Position;
            var car=game.StageCheck(1,Role.Hauler,at-new Vector2(6,1)).Leader;
            car.Velocity=Vector2.right*5;
            var driver=new RoadUser(car,null);
            driver.Begin(car.Position,Vector2.right,true,at+Vector2.right*10,1);
            var nav=game.Map.Routes;
            nav.Traffic.Clear();
            nav.Traffic.Add(driver);
            nav.Walkers.Build(nav.Traffic);
            person.Steering=Vector2.zero;
            person.ShareRoad(game.Map,game.Ticks+1,false);
            person.Step(game.Map,game.Ticks+1);
            if (person.Position!=at) throw new InvalidOperationException("A passing truck moved a held pedestrian");

            // The truck centre is nearer, but only the long tank nose touches.
            var tank=new RoadUser(game.StageCheck(1,Role.Tank,at-Vector2.right*12).Leader,null);
            driver.Begin(at+Vector2.right*(driver.Half.y+.7f),Vector2.up,false,at,0);
            tank.Begin(at-Vector2.right*(tank.Half.x-.06f),Vector2.right,false,at,0);
            nav.Traffic.Add(tank);
            nav.Walkers.Build(nav.Traffic);
            person.ShareRoad(game.Map,game.Ticks+2,false);
            person.Step(game.Map,game.Ticks+2);
            if (tank.Contains(person.Position) || driver.Contains(person.Position) || (person.Position-at).magnitude>.081f)
                throw new InvalidOperationException("The nearer parked truck hid a tank contact");
        }

        // Hold the snapshot fixed while stepping the call clock. One partner
        // sees up the lane; the walker at the corner can't see through the wall.
        static void Warnings()
        {
            var game=OpenRoad();
            var map=game.Map;
            var car=game.StageCheck(1,Role.AFV,Center-Vector2.right*12).Leader;
            car.Velocity=Vector2.right*7;
            var driver=new RoadUser(car,null);
            driver.Begin(car.Position,Vector2.right,true,Center,1);
            map.Routes.Traffic.Add(driver);
            map.Routes.Walkers.Build(map.Routes.Traffic);
            map.BlockSite(Center+new Vector2(-2,-2),.2f,6);
            var team=game.StageCheck(1,Role.Sniper,Center+Vector2.up*20);
            var caller=team.People[0];
            var walker=team.People[1];
            walker.Position=Center-Vector2.up*2.4f;
            if (!walker.Accept(map,Center+Vector2.up*10,1) || !walker.CheckPassage(map.Routes))
                throw new InvalidOperationException("Corner route refused");
            void Expect(int tick,bool wait)
            {
                walker.ShareRoad(map,tick,true);
                if (walker.WaitingForTraffic!=wait)
                    throw new InvalidOperationException($"Traffic call at {tick}: expected wait={wait}");
            }
            void Call(int tick,float distance)
            {
                caller.Position=walker.Position+Vector2.up*distance;
                caller.Leg=Vector2.down;
                caller.ShareRoad(map,tick,true);
            }
            Expect(1,false);
            Call(2,5);
            Expect(6,false);
            Expect(7,true);
            Expect(17,false);
            Call(20,10);
            Expect(25,false);
            team.Radio=1;
            Call(40,10);
            Expect(42,false);
            Expect(43,true);
            team.Radio=2;
            Call(60,10);
            Expect(61,false);
            // The unseen vehicle stopped. A report doesn't magically update.
            driver.Begin(car.Position,Vector2.right,false,Center,1);
            Expect(62,true);
            driver.Begin(Center,Vector2.right,false,Center,1);
            Expect(63,false);
            driver.Begin(car.Position,Vector2.right,true,Center,1);
            Expect(64,false);
            caller.DiveUntil=100;
            Call(80,5);
            Expect(84,false);
            driver.Side=-1;
            Call(100,5);
            Expect(104,false);
            walker.Position=Center+Vector2.up*2.4f;
            walker.Leg=Vector2.down;
            Expect(105,true);
            walker.Leg=Vector2.up;
            Expect(106,false);
        }

        static void BlindCorner(bool withCaller)
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,Role.AFV,Center-Vector2.right*30).Leader;
            var end=Center+Vector2.right*30;
            if (!car.Accept(game.Map,end,1)) throw new InvalidOperationException("Blind corner lane refused");
            while (car.Position.x<Center.x-12 && game.Ticks<300) game.Tick();
            game.Map.BlockSite(Center+new Vector2(-2,-2),.2f,6);
            var team=game.StageCheck(1,Role.Sniper,Center+Vector2.up*30);
            team.Radio=2;
            var walker=team.People[1];
            if (withCaller) team.Leader.Position=Center+Vector2.up*2.6f;
            walker.Position=Center-Vector2.up*2.4f;
            walker.Facing=Vector2.up;
            var goal=Center+Vector2.up*10;
            if (!walker.Accept(game.Map,goal,1)) throw new InvalidOperationException("Blind corner walk refused");
            for (int step=1;step<=400 && (car.Walking || walker.Walking);step++)
            {
                if (step<=3 && game.Map.ClearView(walker.Position,team.Stats.Eye,car.Position,car.Team.Stats.Eye))
                    throw new InvalidOperationException("Missing blind corner");
                game.Tick();
                if (step<=3 && walker.WaitingForTraffic!=(withCaller && step==3))
                    throw new InvalidOperationException($"Blind corner: caller={withCaller}, step {step}, wait={walker.WaitingForTraffic}, "+
                        $"tick {game.Ticks}, sent={team.CallAt(game.Ticks).Sent}, car={car.Position} {car.Velocity}, caller={team.Leader.Position}, walker={walker.Position} {walker.Leg}");
                var delta=walker.Position-car.Position;
                if (Mathf.Abs(delta.x)<car.Driver.HalfLength && Mathf.Abs(delta.y)<car.Driver.Half.y)
                    throw new InvalidOperationException("Blind corner overlap");
            }
            if ((car.Position-end).sqrMagnitude>.25f || (walker.Position-goal).sqrMagnitude>.25f)
                throw new InvalidOperationException($"Blind corner stalled: caller={withCaller}, {car.Position}, {walker.Position}");
        }

        static void QueuedDriver(Role role,bool resting)
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,role,Center).Leader;
            if (!car.Accept(game.Map,Center+Vector2.right*20,1)) throw new InvalidOperationException("Queue route refused");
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
            for (int i=0;i<25;i++) game.Tick();
            if (walker.Goal!=goal || resting && walker.Duty!=Duty.Resting ||
                Mathf.Abs(walker.Position.y-Center.y)<.5f || car.Driver.Contains(walker.Position))
                throw new InvalidOperationException($"Queued {role}: {walker.Position} beside {car.Position}");
        }

        // Two assigned trucks have the same long bodies as the freight
        // service. Don't creep into the tail of a queue, then resume promptly.
        static void FreightQueue()
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,Role.Hauler,Center).Leader;
            var lead=game.StageCheck(1,Role.Hauler,Center+Vector2.right*8.7f).Leader;
            var driver=new RoadUser(car,null);
            var other=new RoadUser(lead,null);
            float Follow(int tick,float gap,float travel=30)
            {
                var step=Vector2.right*travel;
                var ahead=Center+Vector2.right*gap;
                driver.Begin(Center,Vector2.right,true,Center+step,1);
                other.Begin(ahead,Vector2.right,true,ahead+step,1);
                driver.Meet(other,game.Map.Routes,tick);
                return driver.Pace;
            }
            if (Follow(1,8.7f)>0 || Follow(2,12)<=0 || Follow(3,16)<1)
                throw new InvalidOperationException("Hauler closed on a queued truck or failed to resume");
            // Both trucks are backing up to their stops. Only the truck
            // behind our tail should stop the last eight centimetres.
            if (Follow(4,-8.7f,-.08f)>0 || Follow(5,8.7f,-.08f)<1)
                throw new InvalidOperationException("Short reverse braked for the wrong end of the queue");
        }

        // A delivery must reverse out along the same lane after unloading.
        // Both tracks and wheels need to get around it from bumper distance.
        static void DeliverySpur(Role role,bool crowded=false)
        {
            var game=OpenRoad();
            var cab=game.Inbound;
            for (int i=0;i<DeliverySchedule.First*20 && cab.State!=Freight.Unloading;i++) game.Tick();
            if (cab.State!=Freight.Unloading) throw new InvalidOperationException("Delivery missed the yard");
            var bay=cab.Position;
            var start=bay-cab.Direction*(Routes.WreckSize(Role.Hauler).x+Routes.WreckSize(role).x+.08f);
            var side=Vector2.Perpendicular(cab.Direction);
            bool medic=role==Role.Ambulance;
            if (crowded) start=bay-cab.Direction*(medic ? 6.97f : 8.83f)-side*(medic ? 2.83f : .87f);
            var unit=game.StageCheck(1,role,start);
            var driver=unit.Leader;
            driver.Facing=cab.Direction;
            var goal=bay+cab.Direction*24;
            Person parked=null;
            if (crowded)
            {
                // The destination stays occupied until the driver makes room for the delivery.
                driver.Facing=(cab.Direction+side*(medic ? .48f : .15f)).normalized;
                goal=bay+cab.Direction*14+side*(medic ? -2 : 2);
                if (!driver.Accept(game.Map,goal,1)) throw new InvalidOperationException("Yard order refused");
                parked=game.StageCheck(1,Role.Ambulance,goal).Leader;
                parked.Facing=-side;
            }
            else if (!game.Move(game.Groups[unit.Id],goal))
                throw new InvalidOperationException("Spur order refused");
            bool held=false;
            string stops="";
            for (int i=0;i<30*Production.TicksPerSecond;i++)
            {
                game.Tick();
                if (i%40==0) stops+=$" [{i} {cab.Position.x:F2}/{cab.Blocked} {driver.Position} face {driver.Facing} to {driver.RoadTarget} back {driver.Backing}]";
                if (cab.Blocked && !held)
                {
                    held=true;
                    var across=Vector2.Perpendicular(cab.Direction)*12;
                    if (game.Map.Routes.ParkedClear(cab.Position-across,cab.Position+across,Travel.Wheel,driver.Driver))
                        throw new InvalidOperationException("Shortcut cut through a stopped delivery");
                }
                if (cab.Visible && Routes.Overlap(role,driver.Position,driver.Facing,Role.Hauler,cab.Position,cab.Direction))
                    throw new InvalidOperationException($"{role} crossed the reversing delivery");
                if (parked!=null && held && Vector2.Dot(start-driver.Position,cab.Direction)>1)
                {
                    if (!parked.Accept(game.Map,goal-side*18,1)) throw new InvalidOperationException("Yard exit refused");
                    parked=null;
                }
                if (held && !cab.Visible && Vector2.Dot(driver.Position-bay,cab.Direction)>5 &&
                    (!crowded || parked==null && driver.Goal==goal && (driver.Position-goal).sqrMagnitude<1)) return;
            }
            throw new InvalidOperationException($"Delivery held {held}, now {cab.Position}, {role} {driver.Trace(game.Map.Routes)}{stops}");
        }

        static void DeliveryFlank()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var cab=game.Inbound;
            for (int i=0;i<DeliverySchedule.First*20 && cab.State!=Freight.Unloading;i++) cab.Advance();
            nav.Deliveries.Add(cab);
            var truck=new SupplyRun(Center).Driver;
            var half=Routes.WreckSize(Role.Hauler);
            var side=Vector2.Perpendicular(cab.Direction);
            var corner=cab.Position+cab.Direction*half.x+side*half.y;
            foreach (float skew in new[]{0f,.15f})
            {
                var facing=(cab.Direction-side*skew).normalized;
                var start=corner+Vector2.Perpendicular(facing)*(half.y+.048f)+facing*.15f;
                var next=start+facing*.08f;
                if (!nav.WreckStep(truck,start,facing,next,facing) ||
                    nav.WreckStep(truck,start,facing,next-side*.01f,facing) ||
                    skew==0 && nav.WreckStep(truck,start,facing,start-facing*.08f,facing))
                    throw new InvalidOperationException("Delivery flank must allow separation and reject closing moves");
            }
        }

        static void ParkedCorner()
        {
            var game=OpenRoad();
            var nav=game.Map.Routes;
            var parked=new SupplyRun(Center).Driver;
            parked.Begin(Center,Vector2.up,false,Center,0);
            nav.Traffic.Add(parked);
            var start=Center+new Vector2(-12,-15);
            var medic=new RoadUser(game.StageCheck(1,Role.Ambulance,start).Leader,null);
            var path=new List<Vector2>();
            bool Reach(Vector2 end)
            {
                nav.NewTick();
                medic.Begin(start,Vector2.up,true,end,1);
                medic.Still=40;
                return nav.Around(start,end,Center,parked.Facing,Travel.Wheel,path,driver:medic);
            }
            var clear=Center+new Vector2(-4.4f,6);
            if (Reach(clear+new Vector2(.6f,-.6f)) || !Reach(clear) || path.Count==0 || path[^1]!=clear)
                throw new InvalidOperationException("Ambulance needs room for its full swing at a parked corner");
        }

        static void BlockedParking()
        {
            var game=OpenRoad();
            var driver=game.StageCheck(1,Role.Hauler,Center).Leader;
            var ahead=Center+Vector2.right*8.7f;
            var lead=game.StageCheck(1,Role.Hauler,ahead).Leader;
            var truck=game.Groups[driver.Team.Id];
            var other=game.Groups[lead.Team.Id];
            game.Stop(other);
            if (!game.Move(truck,Center,arrival:Vector2.up)) throw new InvalidOperationException("Parking order refused");
            for (int t=0;t<120 && !(driver.Aligning && driver.Headway==0);t++) game.Tick();
            if (!driver.TravelPending || driver.Driver.Behind!=lead.Driver)
                throw new InvalidOperationException("Truck did not wait to turn behind a held neighbour");

            // A turn that cannot start must not reserve a truck already at its stop.
            for (int t=0;t<300 && !game.AvailableTruck(truck);t++)
            {
                game.Tick();
                if (driver.Position!=Center || driver.Facing!=Vector2.right || lead.Position!=ahead)
                    throw new InvalidOperationException("Blocked parking moved a truck through its neighbour");
            }
            if (driver.TravelPending || !game.AvailableTruck(truck))
                throw new InvalidOperationException("Blocked arrival bearing kept a parked truck out of service");

            // Repeat while the lead truck pulls away. A brief wait must preserve the turn.
            if (!game.Move(truck,Center,arrival:Vector2.up) || !game.Move(other,ahead+Vector2.right*30))
                throw new InvalidOperationException("Could not clear the parking lane");
            bool waited=false;
            for (int t=0;t<400;t++)
            {
                game.Tick();
                waited|=driver.Aligning && driver.Headway==0;
                if (Routes.Overlap(Role.Hauler,driver.Position,driver.Facing,Role.Hauler,lead.Position,lead.Facing))
                    throw new InvalidOperationException("Parking turn clipped a departing truck");
                if (waited && !driver.TravelPending) break;
            }
            if (!waited || driver.TravelPending || driver.Facing.y<.999f || (driver.Position-Center).sqrMagnitude>1)
                throw new InvalidOperationException($"Truck lost its arrival bearing after the lane cleared: {driver.Position}, {driver.Facing}");
        }

        // The near shoulder of the exit lane is the next delivery's bay.
        // Leave enough room for both cabs through the turn and the return.
        static void BayTraffic()
        {
            var game=OpenRoad();
            var site=new Site { Name="Forward base",Type=Works.ForwardBase,Position=Center-Vector2.up*10 };
            var incoming=new SupplyRun(Center+new Vector2(26,10)) { Destination=site,Cargo=Skirmish.Load,Decided=true };
            incoming.Bays.Add(Center);
            game.Sites.Add(new Site { Name="Supply depot",Type=Works.Depot,Position=incoming.Home,Run=incoming });
            bool Approaching() => incoming.Moving && incoming.RouteLeft<24;
            for (int t=0;t<20*Production.TicksPerSecond && !Approaching();t++) game.Tick();
            if (incoming.Bay!=Center || !Approaching())
                throw new InvalidOperationException("Delivery never approached the booked bay");

            var leaving=new SupplyRun(Center+new Vector2(-3,8));
            leaving.Retarget(leaving.Position+Vector2.right*75,site.Position);
            site.Run=leaving;
            game.Sites.Add(site);
            bool home=false;
            for (int t=0;t<60*Production.TicksPerSecond;t++)
            {
                game.Tick();
                home|=leaving.AtHome;
                float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                if (Footprint.Overlap(incoming.Position,Yaw(incoming.Facing),2.6f,8.4f,
                    leaving.Position,Yaw(leaving.Facing),2.6f,8.4f,.05f))
                    throw new InvalidOperationException($"Bay collision at tick {game.Ticks}: {incoming.Position}, {leaving.Position}");
                if (incoming.Cargo+site.Ammo!=Skirmish.Load)
                    throw new InvalidOperationException($"Bay transfer left {incoming.Cargo} aboard and {site.Ammo} at the base");
                if (incoming.TurnedBack || Mathf.Max(incoming.Driver.Still,leaving.Driver.Still)>30*Production.TicksPerSecond) break;
                if (home && incoming.Deliveries==1 && site.Ammo==Skirmish.Load) return;
            }
            throw new InvalidOperationException($"Bay traffic at tick {game.Ticks}: {incoming.State} at {incoming.Position}, "+
                $"{leaving.State} at {leaving.Position}, returned {home}, turned back {incoming.TurnedBack}, {site.Ammo} delivered");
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
            if (Move()!=WheelSteer.Result.Rolled) throw new InvalidOperationException("Open road refused");
            var wall=Center+axis*25;
            roads.Scenery(wall,.51f,Travel.Wheel,false);
            var previous=at;
            if (Move()!=WheelSteer.Result.Blocked || at!=previous)
                throw new InvalidOperationException("Driver kept a stale clear leg after the road closed");
            roads.Scenery(wall,.51f,Travel.Wheel,true);
            if (Move()!=WheelSteer.Result.Rolled) throw new InvalidOperationException("Reopened road refused");

            var path=new List<Vector2>();
            if (!roads.YardRoute(Center,end,path)) throw new InvalidOperationException("Open pickup refused");
            roads.Scenery(end,0,Travel.Wheel,false);
            if (roads.YardRoute(Center,end,path) || path.Count!=0)
                throw new InvalidOperationException("Closed pickup reused a road or silently moved");
            roads.Scenery(end,0,Travel.Wheel,true);
            if (!roads.YardRoute(Center,end,path) || path.Count!=1 || path[0]!=end)
                throw new InvalidOperationException("Reopened pickup lost its last leg");

            float Limit(float offset) => roads.RoadSpeed(path,0,wall+axis*offset,7,3,2.6f);
            float cruise=Limit(0);
            roads.Steep((int)wall.x,(int)wall.y);
            float grade=Limit(0);
            roads.Trench(wall-Vector2.up*5,wall+Vector2.up*5);
            if (grade>=cruise || Limit(-5)>=grade || Limit(0)>=Limit(-5) || Limit(8)!=cruise)
                throw new InvalidOperationException("Driver did not anticipate rough ground and recover speed");

            // A blocked point on a cell boundary has two equally close exits.
            // Displacement prefers the earlier row-major cell (west), while a
            // reachable order keeps the first ring's exit (east).
            var blocked=Center-Vector2.right*.5f;
            roads.Block(blocked,1.2f,Travel.Wheel);
            if (!roads.Nearest(blocked,Travel.Wheel,out var free) || free!=blocked+Vector2.left*1.5f ||
                !roads.NearestReachable(end,blocked,Travel.Wheel,out var goal) || goal!=blocked+Vector2.right*1.5f)
                throw new InvalidOperationException("A tied exit changed sides at a blocked destination");

            // An off-centre click is closer to the second ring on the west
            // than either of the first ring's open diagonal cells on the east.
            roads.Block(Center,1,Travel.Foot);
            roads.Block(Center+new Vector2(-1,1),0,Travel.Foot);
            roads.Block(Center+new Vector2(-1,-1),0,Travel.Foot);
            if (!roads.NearestReachable(end,Center-Vector2.right*.4f,Travel.Foot,out goal) ||
                goal!=Center-Vector2.right*2)
                throw new InvalidOperationException("Partial walk missed the nearest reachable station");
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
            if (!Bypass()) throw new InvalidOperationException("No room around a parked vehicle on open ground");
            var expected=path.ToArray();
            long before=roads.Expanded;
            timer.Restart();
            const int repeats=32;
            for (int i=0;i<repeats;i++)
            {
                if (!Bypass() || path.Count!=expected.Length)
                    throw new InvalidOperationException("Temporary reservation changed the next detour");
                for (int j=0;j<path.Count;j++)
                    if (!path[j].Equals(expected[j]))
                        throw new InvalidOperationException("Detour drifted on unchanged ground");
            }
            timer.Stop();
            Debug.Log($"Route rebuild: open field {first:F3} ms, {repeats} wheel detours {timer.Elapsed.TotalMilliseconds:F3} ms, {roads.Expanded-before} cells");
            if (roads.Revision!=0 || !roads.Plan(Center,goal,Travel.Wheel,path) || path.Count!=1)
                throw new InvalidOperationException("Temporary traffic left a permanent road closure");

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
            if (!roads.Reachable(exit,outside,Travel.Foot) || roads.Reachable(inside,outside,Travel.Foot) ||
                roads.Plan(inside,outside,Travel.Foot,path) || path.Count!=0 || !roads.Reachable(inside,outside,Travel.Wheel))
                throw new InvalidOperationException("Fragmented ground joined isolated pockets or cut the wrong lane");
            Checkerboard(true);
            if (!roads.Reachable(inside,outside,Travel.Foot) || !roads.Plan(inside,outside,Travel.Foot,path) ||
                path.Count!=1 || !path[0].Equals(outside))
                throw new InvalidOperationException("Reopening the lane left a stale detour");
        }

        // The order ends off-centre in a trench cell. Backing the last metre
        // must not send the driver back and forth via the centre on replans.
        static void TrenchArrival()
        {
            var game=OpenRoad();
            var car=game.StageCheck(1,Role.AFV,Center+Vector2.right).Leader;
            game.Map.Routes.Trench(Center-Vector2.up*5,Center+Vector2.up*5);
            var goal=Center+new Vector2(-.25f,.15f);
            if (!car.Accept(game.Map,goal,1)) throw new InvalidOperationException("Trench arrival refused");
            float travel=0;
            for (int tick=0;tick<10*Production.TicksPerSecond;tick++)
            {
                game.Tick();
                travel+=Vector2.Distance(car.Previous,car.Position);
            }
            if (car.TravelPending || car.Velocity!=Vector2.zero || (car.Position-goal).sqrMagnitude>.01f || travel>3)
                throw new InvalidOperationException($"Trench arrival after {travel:F2} m: {car.Trace(game.Map.Routes)}");
        }

        static void Yard(bool outbound)
        {
            var game=OpenRoad();
            var map=game.Map;
            var roads=map.Routes;
            var truck=outbound ? new SupplyRun(map,Center+Vector2.right*49.5f,Center+new Vector2(-3,12))
                               : new SupplyRun(Center);
            if (!outbound) truck.Retarget(Center+Vector2.right*50,Center);
            for (int x=-26;x<=10;x++)
            for (int sign=-1;sign<=1;sign+=2)
                roads.Block(Center+new Vector2(x,sign*3),.51f,Travel.Wheel);
            for (int t=0;t<70 && !truck.Moving;t++) truck.Tick(map);
            float direct=truck.RouteLeft;
            var blocker=Center+Vector2.right*8;
            void Bypass(int held)
            {
                roads.NewTick();
                truck.Driver.Still=held;
                truck.PassVehicle(roads,blocker,Vector2.right);
            }
            Bypass(10);
            if (!truck.Moving || truck.AtHome || truck.RouteLeft!=direct || truck.RoadTarget.x<=Center.x)
                throw new InvalidOperationException("Truck reversed or loaded before asking for room");
            game.Sites.Add(new Site { Type=Works.Depot, Position=Center, Run=truck });
            uint before=game.LanFingerprint();
            Bypass(240);
            if (truck.RouteLeft<direct+40 || truck.RoadTarget.x>=Center.x)
                throw new InvalidOperationException($"Truck never took the fallback: {direct} -> {truck.RouteLeft}");
            uint diverted=game.LanFingerprint();
            if (before==diverted) throw new InvalidOperationException("LAN missed a committed detour before the truck moved");
            roads.NewTick();
            truck.PassVehicle(roads,Center-Vector2.right*8,Vector2.right);
            if (truck.RoadTarget.x>=Center.x) throw new InvalidOperationException("Truck immediately reversed its bypass");
            if (game.LanFingerprint()!=diverted) throw new InvalidOperationException("A refused diversion changed LAN agreement");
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
                if (!car.Accept(game.Map,end,++count)) throw new InvalidOperationException(label+" refused drive");
                int limit=game.Ticks+300;
                while (Vector2.Dot(Center-car.Position,car.Facing)>lead && game.Ticks<limit) game.Tick();
                if (car.Velocity.magnitude<2) throw new InvalidOperationException(label+" failed rolling start");
                walker.Position=walker.Previous=Center-Vector2.up*(sign*start);
                var goal=Center+new Vector2(5*slant,10*sign);
                walker.Facing=(goal-walker.Position).normalized;
                if (!walker.Accept(game.Map,goal,count)) throw new InvalidOperationException(label+" refused walk");
                bool waited=false;
                for (int t=0;t<500 && (car.Walking || walker.Walking);t++)
                {
                    game.Tick();
                    var move=walker.Position-walker.Previous;
                    var d=walker.Position-car.Position;
                    float gap=Mathf.Max(Mathf.Abs(d.y)-car.Driver.Half.y,Mathf.Abs(d.x)-car.Driver.HalfLength);
                    margin=Mathf.Min(margin,gap);
                    if (gap<.25f || move.y*sign<-.001f || move.sqrMagnitude>.36f ||
                        !game.Map.Routes.OpenSegment(walker.Previous,walker.Position,Travel.Foot))
                        throw new InvalidOperationException($"{label} t={t} gap={gap:F3}, step={move}, offset={d}");
                    waited|=walker.WaitingForTraffic;
                }
                if (car.Walking || walker.Walking || walker.Goal!=goal || (walker.Position-goal).sqrMagnitude>.25f ||
                    (car.Position-end).sqrMagnitude>.25f || start<2 && waited)
                    throw new InvalidOperationException($"{label} ended {car.Position}, {walker.Position}, waited={waited}");
                if (waited) ++waits;
            }
            Debug.Log($"Traffic sweep: {role} {count} crossings, {waits} waited, minimum margin {margin:F3} m");
        }
    }
}
