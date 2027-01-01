using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class DrivingChecks
    {
        static void FreightMass(Battlefield map,Vector2 start,Profile cargo)
        {
            // The same freight weighs the same in every bed. Occupied seats count even without a crate.
            var riders=new Section(1,1,Role.Line,"Riders",start,-1,map,4);
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            {
                var team=new Section(0,1,cargo,"Freight",start,-1,map,4,faction:army);
                var driver=team.Leader;
                float full=driver.GroundLoad;
                team.Reserve=Skirmish.Load;
                Require(Mathf.Approximately(full,driver.GroundLoad*team.Capacity/Skirmish.Load) &&
                    team.Vehicle.Pull(driver.GroundLoad)<team.Vehicle.Pull() &&
                    new RoadUser(driver).Pull==team.Vehicle.Pull(driver.GroundLoad),
                    $"{army} freight is not in the pull");
                team.Reserve=0;
                foreach (var p in riders.People) p.SeatPassenger(team,p.Slot,1);
                float aboard=driver.GroundLoad;
                Require(Mathf.Approximately(aboard,riders.People.Length*Laws.UH60M.PassengerKg/1000) &&
                    full+aboard*cargo.Seats/riders.People.Length<=team.Vehicle.Ride.Payload+.00001f &&
                    new Motion(driver,1,1).LoadTonnes==aboard,$"{army} passengers do not fit the load");
                foreach (var p in riders.People) p.ClearSeat();
                Require(driver.GroundLoad==0,$"{army} still carrying dismounted troops");
                var carrier=VehicleLibrary.For(Profile.Roster[(int)Role.IFV],army);
                Require(carrier.Mass(aboard)==carrier.Mass(0) && team.Vehicle.Mass(aboard)>team.Vehicle.Mass(0),
                    $"{army} mixed up combat and kerb mass");
            }
        }

        static void TrackedDetour(Routes roads)
        {
            var profile=Profile.Roster[(int)Role.Tank];
            var tank=VehicleLibrary.For(profile,Faction.Union);
            var half=Routes.WreckSize(profile,tank);
            var travel=new Laws.GroundPace(tank);
            var fit=new Routes.TrackFit { Start=new Vector2(100,200) };
            var road=Enumerable.Range(1,230).Select(i=>new Vector2(100+4*i,200+i%7)).ToList();
            fit.Line.AddRange(road);
            roads.Sweep(fit.Start,road,half,travel,null);
            var progress=(fit.Spacing,-fit.Pass);
            while (!roads.Sweep(fit.Start,fit.Line,half,travel,null,fit))
            {
                var next=(fit.Spacing,-fit.Pass);
                Require(next.CompareTo(progress)<0,"Tracked detour made no progress");
                progress=next;
                roads.NewTick();
                // Another driver uses the same lane scratch between passes.
                roads.Iron(fit.Start,new List<Vector2>{new(105,205),new(110,210)},half.y);
            }
            Require(fit.Spacing==0 && fit.Line.SequenceEqual(road),"A deferred merge lost or changed the tank's road");
        }

        // Tracks go through goods, and so the road is still open to them after something changed anywhere.
        static void TrackedThroughGoods()
        {
            var game=new Skirmish(CheckTerrain.OpenRoad());
            var nav=game.Map.Routes;
            var start=new Vector2(155.5f,40.5f);
            var goal=start+Vector2.right*20;
            nav.Stand(new Routes.Strip(start+Vector2.right*12,Vector2.right,new Vector2(.5f,20),goods:true));
            Require(nav.OpenSegment(start,goal,Travel.Wheel,tracked:true) && !nav.OpenSegment(start,goal,Travel.Wheel),
                "The goods fixture stops the wrong vehicles");
            var tank=game.StageCheck(1,Role.Tank,start).Leader;
            game.Tick();
            Require(tank.Accept(game.Map,goal,tank.LastOrder) && tank.Walking,"A tank refused a road through goods");
            game.Tick();
            var asked=typeof(Person).GetField("footRequest",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var before=asked.GetValue(tank);
            int revision=nav.RevisionOf(Travel.Wheel);
            nav.Stand(new Routes.Strip(start+Vector2.up*40,Vector2.right,Vector2.one));
            Require(nav.RevisionOf(Travel.Wheel)!=revision,"Nothing changed on the drivers' ground");
            for (int i=0;i<10;i++) game.Tick();
            Require(tank.Walking && before.Equals(asked.GetValue(tank)),"A tank planned its road again for goods it drives through");
        }

        static void GunWhileComingRound()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var start=game.Map.Size.Center;
            var goal=start+Vector2.right*150;
            var gun=game.StageCheck(-1,Role.Line,start+new Vector2(90,22));
            foreach (var p in gun.People) Silence(p);
            var truck=game.StageCheck(1,Role.Hauler,start).Leader;
            truck.Facing=Vector2.left;
            void Report()=>game.Desk(1).Contacts[gun.Leader.Key]=new Sighting(gun.Leader,game.Ticks,"Scout");
            var wary=typeof(Person).GetField("wary",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            game.Tick();
            Report();
            Require(truck.Accept(game.Map,goal,truck.LastOrder) && truck.Walking && !(bool)wary.GetValue(truck),
                "The truck did not set off on the short road");
            bool round=false,turning=false;
            for (int i=0;i<20 && !round;i++)
            {
                game.Tick();
                turning|=truck.Turning;
                round=(bool)wary.GetValue(truck);
            }
            Require(turning && round,$"A truck coming round to set off kept the road past a known gun: turning {turning}, road round {round}");
        }

        static void RoundAKnownWreck()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var nav=game.Map.Routes;
            var mid=game.Map.Size.Center;
            // A wall with two ways through it, one straight ahead and one off to the side.
            foreach (var (from,to) in new[]{ (-60f,-5f),(5f,35f),(45f,90f) })
                nav.Stand(new Routes.Strip(mid+Vector2.up*(from+to)*.5f,Vector2.up,new Vector2((to-from)*.5f,1)));
            var wreck=game.StageCheck(-1,Role.Hauler,mid).Leader;
            wreck.Facing=Vector2.up;
            foreach (var man in wreck.Team.People) man.Die(game.Map,game.Ticks);
            var drivers=new[]{ (Role.Hauler,45f),(Role.Hauler,60f),(Role.Tank,75f) }
                .Select(d=>game.StageCheck(1,d.Item1,mid+Vector2.left*d.Item2).Leader).ToArray();
            // Their drivers take their seats.
            game.Tick();
            var steps=typeof(Person).GetField("steps",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            float Aside(Person driver,bool known)
            {
                var picture=game.Picture(1);
                picture.Wrecks.Clear();
                if (known) picture.Remember(wreck,game.Ticks);
                Require(driver.Accept(game.Map,mid+Vector2.right*50,driver.LastOrder),$"No road for the {driver.Team.Role}");
                return ((List<Vector2>)steps.GetValue(driver)).Max(p=>p.y-mid.y);
            }
            float unheard=Aside(drivers[0],false), told=Aside(drivers[1],true), tank=Aside(drivers[2],true);
            Require(unheard<10 && told>30 && tank<10,
                $"Roads past a wreck in the near gap went {unheard:F0} m aside unheard of, {told:F0} m known of, {tank:F0} m on tracks");
        }

        public static void Run()
        {
            TrackedThroughGoods();
            GunWhileComingRound();
            RoundAKnownWreck();
            // Cargo trucks share the dirt estimate but keep their own governed speed on the road.
            var cargo=Profile.Roster[(int)Role.Hauler];
            float dirt=VehicleLibrary.For(cargo,Faction.Union).GroundSpeed(false,0);
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            {
                var truck=VehicleLibrary.For(cargo,army);
                Require(truck.GroundSpeed(false,0)==dirt && truck.GroundSpeed(true,0)>dirt &&
                    truck.GroundSpeed(false,truck.Speed)>dirt,$"Wrong dirt limit or instant braking off the road for {army}");
            }

            var layout = CheckTerrain.Crossing();
            var map = new Battlefield(layout);
            var center = new Vector2(185.5f,40.5f);
            var start = center-Vector2.right*30;
            var goal = center+Vector2.right*30;
            Require(map.Routes.OpenSegment(start,goal,Travel.Wheel),"Driving fixture needs an open lane");
            TrackedDetour(map.Routes);

            // Two equally near lanes past a blocked view. A batch may cull either or both,
            // but must keep the same first answer (including no answer) as the serial search.
            foreach (var clear in new[]{ new[]{start,goal}, new[]{goal}, Array.Empty<Vector2>() })
            {
                bool Accept(Vector2 at) => clear.Contains(at);
                bool serial=map.Routes.NearestReachable(center,center,Travel.Wheel,out var a,accept:Accept);
                int batches=0;
                void Prepare(List<Vector2> places) { ++batches; places.RemoveAll(at=>!Accept(at)); }
                bool shared=map.Routes.NearestReachable(center,center,Travel.Wheel,out var b,accept:Accept,prepare:Prepare);
                Require(batches>0 && serial==(clear.Length>0) && shared==serial && a.Equals(b),
                    "Sharing a firing search changed the nearest place or its tie order");

                foreach (bool parallel in new[]{false,true})
                {
                    int first=0;
                    while (true)
                    {
                        var scan=new Routes.RingSearch { First=first, Within=_=>true };
                        bool found=map.Routes.NearestReachable(center,center,Travel.Wheel,out var spot,accept:Accept,
                            prepare:parallel ? Prepare : null,scan:scan);
                        if (scan.Next==0)
                        {
                            Require(first>0 && found==serial && a.Equals(spot),"Resuming a firing search lost the nearest lane");
                            break;
                        }
                        Require(!found && scan.Next>first,"A firing search repeated a ring");
                        first=scan.Next;
                    }
                }
            }

            // The armour omits the bus mirrors. Neither it nor a stowed
            // launcher can pass through a gap only wide enough for a truck.
            foreach (var (model,faction) in new[] { (Profile.FieldBus,Faction.FreeTowns),
                (Profile.Roster[(int)Role.Sokol],Faction.China) })
            {
                var body=new Section(0,1,model,"Clearance",start,-1,map,4,faction:faction).Leader;
                var roadUser=new RoadUser(body);
                roadUser.Begin(start,Vector2.right,false,start,0);
                var size=Routes.WreckSize(model);
                var edge=start+Vector2.right*(size.x-.01f)+Vector2.up*size.y;
                Require(roadUser.Half==size && roadUser.Contains(edge-Vector2.up*.01f) &&
                    !roadUser.Contains(edge+Vector2.up*.01f),$"{model.Name} lost its travelling width");
            }
            FreightMass(map,start,cargo);
            BrakeForCasualty();
            BrakeForCorner();
            RollingBend();
            TimedStart();
            Drive(map,Role.Warden,start,goal,false);
            Drive(map,Role.IFV,start,goal,false);
            var empty=Drive(map,Role.Hauler,start,goal,false,0);
            var half=Drive(map,Role.Hauler,start,goal,false,.5f);
            var full=Drive(map,Role.Hauler,start,goal,false,1);
            if (!(empty.launch>half.launch && half.launch>full.launch &&
                  Mathf.Abs(empty.stop-full.stop)<full.peak*Skirmish.Step && // A driver brakes at one rate, whatever he carries.
                  Mathf.Abs(empty.peak-full.peak)<.05f && Mathf.Abs(half.peak-full.peak)<.05f))
                throw new InvalidOperationException($"Truck acceleration, braking distance and peak speed: empty {empty}, half {half}, full {full}");
            Drive(map,Role.Hauler,center,center-Vector2.right*6,false);
            foreach (var model in Profile.Orders)
            {
                // A helicopter never drives.
                if (model.Travel!=Travel.Wheel || model.Helicopter) continue;
                // Beyond this a corner would not find the wall it hits.
                Require(Routes.WreckSize(model).magnitude<=Routes.HullReach,
                    $"{model.Name} is longer than the blocks look out for");
                if (!Profile.Retired(model.Family) && AxleLayout.For(model).Wheelbase>0) CheckAxles(map,model,center);
            }
            // A blocked lane can force the first leg of a bypass to be
            // behind us. Select the gear while stopped, then use clearance
            // from the rear, without taking a step on the old clearance.
            var motor=new WheelSteer();
            var at=center;
            var facing=Vector2.right;
            float speed=0;
            var reverse=center-Vector2.right*6;
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,reverse,true,false,AxleLayout.Truck,0,0,3.2f,out _);
            Require(motor.Reversing && at==center && speed==0,"Could not select reverse while held at an obstruction");
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,reverse,true,false,AxleLayout.Truck,3,1,3.2f,out _);
            Require(at.x<center.x && speed>0,"Did not back into the cleared lane");
            // Selecting forward starts a minimum stroke. A new obstruction
            // before it rolls must still let the next bypass start behind us.
            var stopped=at;
            speed=0;
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,goal,true,false,AxleLayout.Truck,0,0,3.2f,out _);
            Require(!motor.Reversing && at==stopped,"Did not select forward at rest");
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,reverse,true,false,AxleLayout.Truck,0,0,3.2f,out _);
            Require(motor.Reversing && at==stopped,"Obsolete turn trapped a blocked driver");
            BackingShortcut(center);
            ChangePickup(layout,center);
            FreightTurn(start,goal);
            ReverseBay(center,Vector2.right);
            ReverseBay(center,Vector2.left);
            var courier=new DeliverySchedule(layout.home);
            float prior=0, fastest=0;
            for (int i=0;i<450;i++)
            {
                courier.Advance();
                Require(Mathf.Abs(courier.Speed-prior)<=.4f,"Convoy speed discontinuity");
                fastest=Mathf.Max(fastest,courier.Speed);
                prior=courier.Speed;
            }
            Require(fastest>=4 && courier.Deliveries==1,"Convoy schedule failed");
            var survey=Vale.Load();
            for (int i=0;i<4;i++)
            {
                int side=MatchRules.SideAt(i);
                CheckSpur(Skirmish.Home(survey,side),side);
            }
            var game=new Skirmish(layout);
            var unit=game.StageCheck(1,Role.AFV,start);
            var driver=unit.Leader;
            driver.Facing=Vector2.right;
            var group=game.Groups[unit.Id];
            game.Move(group,goal);
            float cruise=.9f*unit.Vehicle.OffRoadSpeed;
            Require(game.AdvanceUntil(200,()=>driver.Velocity.magnitude>=cruise),"No cruising speed before hold");
            game.Stop(group);
            int braking=0;
            for (int i=0;i<140 && driver.Walking;i++)
            {
                float old=driver.Velocity.magnitude;
                game.Tick();
                if (driver.Velocity.magnitude<old-.01f && driver.Velocity.magnitude>.1f) braking++;
            }
            Require(braking>=10 && !driver.Walking,$"Hold: {braking} braking ticks");
            game.AdvanceTicks(5);
            var held=driver.Position;
            bool leaves=driver.Driver.LetPast(new RoadChecks.Lane(held,Vector2.right),1,game.Ticks+1);
            game.AdvanceTicks(60);
            Require(!leaves && unit.Holding && !driver.Walking && driver.Position==held,"Traffic moved a vehicle on Hold");
            var error=game.Commission(Works.Sandbags,held-Vector2.right*4,held+Vector2.right*4);
            Require(error==null && !driver.Walking,"Site displaced Hold "+error);
            game.Cancel(game.WorksInProgress[0]);
            Redirect(map,start,goal);
            var approach=center-Vector2.right*8;
            ReturnLeg(map,approach,canTurn:true);
            for (int y=-10; y<=10; ++y)
                map.Routes.Block(center+Vector2.up*y,.51f,Travel.Wheel);
            Require(!map.Routes.OpenSegment(start,goal,Travel.Wheel),"Driving fixture failed to block the direct lane");
            ReturnLeg(map,approach,canTurn:false);
            Drive(map,Role.Warden,start,goal,true);
            Drive(map,Role.IFV,start,goal,true);
            Replan(start,goal);
            CrossCut(map,start);
            EdgeOfLane();
            BesideBend();
            GrazedCorner();
            MannedTrench(1);
            MannedTrench(-1);
            TurnInRoad(0);
            TurnInRoad(32);
            RedirectBend();
            ParkedInTheRoad();
            NarrowStreet();
            PastTheCorner(District.Foundry);
            PastTheCorner(District.RedSalt);
            RejectedEscape();
            OutOfItsSight();
            GoesBack();
            OutOfItsSight(walled:true);
            OutOfItsSight(underWay:true);
            ConvoyLane(District.Foundry);
            ConvoyLane(District.RedSalt);
        }

        static void TimedStart()
        {
            // GAZ-33081 test weight and engine, before compressing the speed limit for the map.
            float speed=0;
            int ticks=0;
            while (speed<60/3.6f && ticks<30*Production.TicksPerSecond)
            {
                float pull=Laws.Pull(90,6.735f,false,speed);
                speed=RoadUser.ChangeSpeed(speed,93.6f/3.6f,pull,VehicleLibrary.ServiceBrake);
                ticks++;
            }
            Require(Mathf.Abs(ticks*Skirmish.Step-25.8f)<=Skirmish.Step,"Loaded Sadko missed its timed start");
        }

        // The route towards the bend is clear but the truck still faces a wall.
        static void BrakeForCorner()
        {
            var map=new Battlefield(CheckTerrain.Open());
            var start=new Vector2(185.5f,40.5f);
            var truck=CheckTerrain.Truck(start,map);
            const float speed=7;
            var wall=new Routes.Strip(start+Vector2.right*(truck.Driver.Half.x+6),Vector2.up,new Vector2(1,.2f));
            var goal=start+new Vector2(35,15);
            var clear=CheckTerrain.Truck(start,map);
            Require(clear.Accept(map,goal,1),"Open bend refused");
            clear.Velocity=Vector2.right*speed;
            Roll(map,clear,1);
            map.Routes.Stand(wall);
            Require(map.Routes.OpenSegment(start,goal,Travel.Wheel) && truck.Accept(map,goal,1),"Corner route blocked");
            truck.Velocity=Vector2.right*speed;
            Roll(map,truck,1);
            float slowed=truck.Velocity.magnitude;
            Require(slowed<clear.Velocity.magnitude && slowed>=speed-VehicleLibrary.EmergencyBrake*Skirmish.Step-.001f,
                $"Truck did not brake for the nose at a corner: {speed} to {slowed}");
            map.Routes.Stand(wall,true);
            for (int tick=2;tick<600 && truck.Walking;tick++) Roll(map,truck,tick);
            Require(!truck.Walking && (truck.Position-goal).magnitude<1,"Truck did not clear the bend");

            // Already at the wall, another forward step would just repeat the stop.
            var cab=CheckTerrain.Truck(start,map);
            Require(cab.Accept(map,goal,1),"Tight bend refused");
            cab.Velocity=Vector2.right*(VehicleLibrary.EmergencyBrake*Skirmish.Step);
            map.Routes.Stand(new Routes.Strip(start+Vector2.right*(cab.Driver.Half.x+.205f),Vector2.up,new Vector2(1,.2f)));
            Roll(map,cab,1);
            Require(cab.AboutToTurn(2),"Truck kept nosing into the same wall");
        }

        static void RollingBend()
        {
            var map=new Battlefield(CheckTerrain.Open());
            var at=new Vector2(185.5f,40.5f);
            var truck=CheckTerrain.Truck(at,map);
            Require(truck.Accept(map,at+Vector2.right*35,1),"No road on the open straight");
            truck.Way.path.Insert(truck.Way.next,at+new Vector2(8,2));
            truck.Velocity=Vector2.right*7;
            Roll(map,truck,1);
            Require(truck.Facing==Vector2.right && truck.Velocity.x>0,"Truck swung out for a bend it could already see past");

            var tank=Lone(map,Role.Tank,at,Vector2.right);
            Require(tank.Accept(map,at+new Vector2(10,30),1),"No road through an open bend");
            tank.Velocity=Vector2.right*4;
            Roll(map,tank,1);
            Require(tank.Facing.y>0 && tank.Velocity.magnitude>0,"Tracks waited for a stop before steering");
        }

        static void BrakeForCasualty()
        {
            // A narrow lane leaves no way round. Include an approach too short for a service stop.
            foreach (int distance in new[]{18,30,60})
            {
                var game=new Skirmish(CheckTerrain.OpenRoad());
                var start=new Vector2(145.5f,40.5f);
                for (int x=-8;x<112;x++)
                {
                    game.Map.Routes.Block(start+new Vector2(x,2),.58f,Travel.Wheel);
                    game.Map.Routes.Block(start+new Vector2(x,-2),.58f,Travel.Wheel);
                }
                var driver=game.StageCheck(1,Role.Hauler,start).Leader;
                var man=game.StageCheck(1,Role.Sniper,start+Vector2.up*25).Leader;
                driver.Position=driver.Previous=start;
                driver.Facing=driver.PreviousFacing=Vector2.right;
                Require(driver.Accept(game.Map,start+Vector2.right*100,1),"No road for the braking check");
                man.Position=man.Previous=start+Vector2.right*distance;
                man.Wound(true,game.Ticks);
                float speed=driver.Team.Vehicle.Speed;
                driver.Velocity=Vector2.right*speed;
                for (int tick=0;tick<200 && speed>0;tick++)
                {
                    game.Tick();
                    float next=driver.Velocity.magnitude;
                    Require(Mathf.Abs(speed-next)<=VehicleLibrary.EmergencyBrake*Skirmish.Step+.001f,
                        $"Casualty at {distance} m, tick {tick}: {speed} to {next} m/s");
                    speed=next;
                }
                float gap=man.Position.x-driver.Position.x;
                Require(speed==0 && gap>=driver.Driver.Half.magnitude+Skirmish.ProneRear && gap<distance,
                    $"Truck did not stop clear of the casualty at {distance} m, gap {gap}");
            }
        }

        // An army's convoy comes in by a paved lane of its own. Drivers from anywhere to the yard and back cross it, but nobody
        // drives along it: he would meet the convoy, and that waits for him.
        static void ConvoyLane(District district)
        {
            var game=new Skirmish(Vale.Load(district),new MatchRules(BattleMode.TownControl,versus:true));
            var roads=game.Map.Routes;
            var path=new List<Vector2>();
            foreach (var force in new[]{ game.Company, game.Rival })
            {
                var truck=VehicleLibrary.For(Profile.Roster[(int)Role.Hauler],force.Faction);
                game.Bays(force,force.Sites[0],path);
                Require(roads.NearestReachable(force.Yard,path[0],Travel.Wheel,out var pad,12),"No way out of the yard");
                for (int x=1;x<12;x++)
                for (int y=1;y<12;y++)
                {
                    var there=new Vector2(game.Map.Width*x/12f,game.Map.Height*y/12f);
                    if (!roads.NearestReachable(pad,there,Travel.Wheel,out there,8) || force.Inbound.Reserved(there,8)) continue;
                    foreach (var (from,to) in new[]{ (pad,there), (there,pad) })
                    {
                        Require(roads.Plan(from,to,Travel.Wheel,path,false,null,hull:truck),$"No way from {from} to {to}");
                        float along=0;
                        var at=from;
                        foreach (var next in path)
                        {
                            int parts=Mathf.CeilToInt(Vector2.Distance(at,next));
                            for (int i=0;i<parts;i++)
                                if (force.Inbound.Reserved(Vector2.Lerp(at,next,(i+.5f)/parts),0)) along+=Vector2.Distance(at,next)/parts;
                            at=next;
                        }
                        // Straight across is four and a half metres, on a slant with a bend in it up to three times as much.
                        Require(along<=13.5f,$"{district}: {along:F0} m down the convoy's lane from {from} to {to}");
                    }
                }
            }
        }

        static void Post(Battlefield map,Vector2 at)
        {
            map.Routes.Block(at,.55f,Travel.Foot);
            map.Routes.Block(at,1.68f,Travel.Wheel);
        }

        static void RejectedEscape()
        {
            var map=new Battlefield(CheckTerrain.Flat());
            var at=new Vector2(230,150);
            var goal=at+Vector2.right*80;
            var driver=Lone(map,Role.Tank,at,Vector2.right);
            var roads=map.Routes;
            Post(map,(at+goal)/2);
            Require(driver.Accept(map,goal,1),"No original road");
            var road=driver.Way.path.ToArray();
            int next=driver.Way.next;
            void Refused()
            {
                Require(!driver.Leave(map,at+Vector2.up*10,1,_=>true,0),"It took a way out in full view");
                Require(driver.Goal==goal && driver.Walking && driver.Way.next==next && driver.Way.path.SequenceEqual(road),
                    "A way out it didn't take changed its road");
            }
            long before=roads.Expanded;
            Refused();
            long once=roads.Expanded-before;
            Refused();
            Require(roads.Expanded-before<=2*once,"The second look cost more than the first");

            // Beside a truck lies ground it only gets onto by going to and fro. Nobody does that in front of whoever fires at him.
            var truck=Lone(map,Role.AFV,at+Vector2.up*60,Vector2.right);
            var beside=truck.Position+Vector2.up*6;
            Require(!truck.Leave(map,beside,1,_=>false,shotAt:true),"A truck under fire set about a turn to and fro");
            Require(truck.Leave(map,truck.Position+new Vector2(40,15),1,_=>false,shotAt:true),"A truck under fire refused a plain bend");
            Require(truck.Leave(map,beside,1,_=>false),"A truck nobody fires at refused the turn");
        }

        // Hit from the front at 120 m and sent straight back, a driver goes behind the house beside him rather than down the open
        // road, also round a wall across the short way there, or once the gun turns up on his way. The smoke goes up at the hit.
        static void OutOfItsSight(bool walled=false,bool underWay=false)
        {
            var layout=CheckTerrain.Flat();
            var at=new Vector2(230,150);
            layout.props=new[]{ new Vale.Prop { model="Slab",x=at.x-4,z=at.y+13,yaw=90,size=1,radius=9 } };
            var game=layout.Duel();
            for (int y=-10;walled && y<=5;y++) Post(game.Map,at+new Vector2(-10,y));
            var team=game.StageCheck(1,Role.Tank,at);
            var driver=team.Leader;
            Person Gun()
            {
                var other=game.StageCheck(-1,Role.Tank,at+Vector2.right*120);
                team.HoldFire=other.HoldFire=true;
                return other.Leader;
            }
            var gun=underWay ? null : Gun();
            if (gun!=null)
            {
                Shot shot;
                do shot=game.StageShot(gun,driver); while (!shot.Hit);
                while (game.Ticks<shot.LandingTick) game.Tick();
            }
            var goal=at-Vector2.right*110;
            Require(game.Move(game.Groups[team.Id],goal),"No way back");
            // The move can now start before the crew finishes its reaction to the hit.
            int release=gun==null ? -1 : game.SmokeThrows.Single(x=>x.carrier==driver && x.round.AutomaticScreen).round.Release;
            Require(game.AdvanceUntil(60,()=>driver.Walking && team.PausedFor==OrderPause.None) &&
                (gun==null || driver.Injuries!=0 && (game.Ticks<release || driver.Crew.SmokeSpent==1)),
                $"Hit for {driver.Injuries}, and set off with {driver.Crew.SmokeSpent} smoke salvos fired");
            while (gun==null && driver.TravelPending)
            {
                game.Tick();
                if (Vector2.Distance(driver.Position,at)<=4) continue;
                gun=Gun();
                // His own gun still covers the side he leaves. A silent one outside its sector takes longer to find (Laws.SweepChance).
                driver.TurretFacing=driver.PreviousTurret=(gun.Position-driver.Position).normalized;
            }
            int ticks=0, seen=0;
            // As long as a drive over his way takes across country, bends included, and ten seconds to start and come round.
            // The hit may have wounded the man at the wheel, who then drives slower (Movement.cs, DriverHurt).
            float way=0, delay=0, pace=Laws.Underway*team.Vehicle.OffRoadSpeed*(driver.Crew.DriverHurt ? .55f : 1);
            for (;ticks<20*((way+driver.RouteLeft)/pace+delay/Laws.Underway)+200 && driver.TravelPending;ticks++)
            {
                var from=driver.Position;
                game.Tick();
                if (game.Ticks==release) Require(driver.Crew.SmokeSpent==1,"driving off cancelled the crew's smoke");
                way+=Vector2.Distance(from,driver.Position);
                delay+=CheckTerrain.TerrainDelay(game.Map.Routes,driver,from,driver.Position);
                if (game.Map.ClearView(gun.Position,1.8f,driver.Position,1.8f,.5f)) seen++;
            }
            Require(game.Ticks>=release,"drive ended before the crew answered the hit");
            Require(Vector2.Distance(driver.Position,goal)<=1 && seen*2<=ticks,
                $"In the gun's sight for {seen*Skirmish.Step:F0} of {ticks*Skirmish.Step:F0} s over {way:F0} m, wall {walled}, "+
                $"under way {underWay}, {driver.Trace(game.Map.Routes)}");
        }

        // Sent back from an enemy he knows, he keeps his front to him all the way, within 60 degrees: a gun, a squad that may have a launcher, a tank
        // that has yet to drive up. Told to reverse, he never comes round, on tracks
        // or wheels. Left to himself with a long way and nobody about, he does, and is there sooner for it.
        static void GoesBack()
        {
            var at=new Vector2(230,150);
            foreach (var (role,metres,foe,far) in new[]{(Role.Tank,25,Role.Tank,120),
                (Role.Tank,60,Role.Line,120),(Role.Tank,25,Role.Tank,(int)VehicleLibrary.ArmorRange+10)})
            {
                var known=Back(role,metres,false,foe,far);
                Require(known.nose>.5f && known.seconds>0,
                    $"{role} showed {foe} at {far} m his side or rear {metres} m back, {known.nose:F2}, {known.seconds:F0} s, {known.trace}");
            }
            foreach (var role in new[]{Role.Tank,Role.Hauler,Role.AFV})
            {
                var ordered=Back(role,90,true);
                Require(ordered.nose>0 && ordered.seconds>0,$"{role} came round on an order to reverse, {ordered.seconds:F0} s, {ordered.trace}");
                if (role!=Role.Tank) continue;
                var free=Back(role,90,false);
                Require(free.nose<0 && free.seconds<ordered.seconds,$"Took {free.seconds:F0} s his own way and {ordered.seconds:F0} s backwards");
            }

            // A slow reverse still wins a short withdrawal. On the long one the same threat is worth turning past.
            foreach (var army in new[]{Faction.Frontier,Faction.China})
            {
                var near=Back(Role.Tank,6,false,Role.Tank,120,army);
                var far=Back(Role.Tank,90,false,Role.Tank,120,army);
                Require(near.nose>0 && near.seconds>0 && far.nose<0 && far.seconds>0,
                    $"{army} retreat: near {near.nose:F2} in {near.seconds:F1} s, far {far.nose:F2} in {far.seconds:F1} s");
            }

            // How far he turned his nose away from the start, as a cosine, and the seconds until he stood there.
            (float nose,float seconds,string trace) Back(Role role,float metres,bool reverse,Role? foe=null,float far=0,Faction army=Faction.Union)
            {
                var game=CheckTerrain.Flat().Duel(army);
                var team=game.StageCheck(1,role,at);
                var driver=team.Leader;
                driver.Facing=Vector2.right;
                team.HoldFire=true;
                if (foe is Role enemy)
                {
                    game.StageCheck(-1,enemy,at+Vector2.right*far).HoldFire=true;
                    for (int i=0;i<60;i++) game.Tick();
                }
                var goal=at-Vector2.right*metres;
                Require(game.Move(game.Groups[team.Id],goal,reverse),"No way back");
                float nose=1;
                int start=game.Ticks;
                bool there=game.AdvanceUntil(1200,()=>
                {
                    Require(nose>=0 || driver.Facing.x<=0,$"{army} changed its mind halfway through the turn");
                    nose=Mathf.Min(nose,driver.Facing.x);
                    return !driver.TravelPending && Vector2.Distance(driver.Position,goal)<=1;
                });
                return (nose,there ? (game.Ticks-start)*Skirmish.Step : 0,driver.Trace(game.Map.Routes));
            }
        }

        // On a narrow road the way round a parked truck starts beside its tail, while the tracks still roll straight at it.
        static void ParkedInTheRoad()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt),new MatchRules(BattleMode.TownControl,versus:true),17);
            var axis=new Vector2(45,36).normalized;
            var at=new Vector2(881,658.5f)-Vector2.Perpendicular(axis)*1.65f;
            var truck=game.StageCheck(1,Role.Hauler,at).Leader;
            // A lorry that is shot at drives off by itself. This one is to stand there.
            truck.Team.Accepted.Kind=Intent.Hold;
            var driver=game.StageCheck(1,Role.IFV,at-axis*28).Leader;
            truck.Facing=truck.PreviousFacing=driver.Facing=driver.PreviousFacing=axis;
            Require(driver.Tracked && driver.Accept(game.Map,at+axis*28,1),"No tracked vehicle on the narrow road");
            float yaw=0, turning=0;
            bool rolling=false;
            for (int i=0;i<900 && driver.TravelPending;i++)
            {
                var heading=driver.Facing;
                game.Tick();
                float angle=Vector2.SignedAngle(heading,driver.Facing);
                float rate=angle/Skirmish.Step;
                turning+=Mathf.Abs(angle);
                Require(Mathf.Abs(rate-yaw)<=2.1f*driver.Team.Vehicle.MovingTurnRate*Skirmish.Step && turning<=60,
                    $"Abrupt steering past a lorry: {yaw:F1} to {rate:F1} deg/s, {turning:F1} total");
                yaw=rate;
                if (driver.Velocity.sqrMagnitude>.25f) rolling=true;
                else if (rolling && Vector2.Dot(driver.Position-at,axis)<18)
                    throw new InvalidOperationException("Stopped before the rear cleared a parked lorry");
            }
            Require(truck.Position==at && !driver.TravelPending && Vector2.Distance(driver.Position,at+axis*28)<=1,
                $"Pushed a parked truck {Vector2.Distance(truck.Position,at):F2} m, or never got past it: {driver.Trace(game.Map.Routes)}");
        }

        // In a street too narrow to stand across, a tank told to face the houses stays on its place and drives on afterwards. A dead
        // man in its way holds it up, but not for good, and a wounded one stops it.
        static void NarrowStreet()
        {
            foreach (var fallen in new Condition?[]{ null,Condition.Dead,Condition.Unable })
            {
                var game=new Skirmish(CheckTerrain.Flat());
                var at=new Vector2(185.5f,40.5f);
                for (int side=-1;side<=1;side+=2)
                {
                    Vector2 a=at+new Vector2(-60,side*3.2f-1), b=at+new Vector2(60,side*3.2f-1);
                    for (float along=0;along<=120;along++) game.Map.Routes.Block(Vector2.MoveTowards(a,b,along),.55f,Travel.Foot);
                    game.Map.Routes.Stand(new(a,b,0));
                }
                var tank=game.StageCheck(1,Role.Tank,at).Leader;
                tank.Facing=tank.PreviousFacing=Vector2.right;
                tank.FaceFront(Vector2.up);
                for (int i=0;i<200;i++) game.Tick();
                Require((tank.Position-at).magnitude<=.6f,$"Turning in the street the walls pushed it {(tank.Position-at).magnitude:F1} m aside");
                if (fallen is Condition state)
                {
                    var man=game.StageCheck(1,Role.Sniper,at+Vector2.right*20).Leader;
                    man.Health=state;
                }
                Require(tank.Accept(game.Map,at+Vector2.right*40,1),"No road down the street");
                for (int i=0;i<1200 && tank.TravelPending;i++) game.Tick();
                bool there=(tank.Position-at-Vector2.right*40).magnitude<=1.5f;
                Require(there==(fallen!=Condition.Unable),$"In a narrow street with {fallen} in it the tank ended {(tank.Position-at).x:F1} m on");
            }
        }

        // A changing rendezvous beyond a tight street, and a fallen man beside a wall.
        static void PastTheCorner(District district)
        {
            bool street=district==District.Foundry;
            var game=new Skirmish(Vale.Load(district),new MatchRules(BattleMode.TownControl,versus:true));
            var start=street ? new Vector2(286.86f,450.289f) : new Vector2(640.338f,438.955f);
            var tank=game.StageCheck(-1,Role.Tank,start).Leader;
            tank.Position=tank.Previous=start;
            tank.Facing=tank.PreviousFacing=Person.Rotate(Vector2.right,street ? 24.07f : 86.24f);
            if (!street)
            {
                var at=new Vector2(642.60f,443.48f);
                var man=game.StageCheck(-1,Role.Sniper,at).Leader;
                man.Position=man.Previous=at;
                man.Health=Condition.Dead;
            }
            var goal=street ? new Vector2(584,503) : new Vector2(659,487);
            int order=1;
            Require(tank.Accept(game.Map,goal,order),"Refused the road past the corner");
            for (int i=0;i<1200 && tank.TravelPending;i++)
            {
                game.Tick();
                if (!street || i%100!=50) continue;
                goal.x-=10;
                Require(tank.Accept(game.Map,goal,++order),"Refused a changed rendezvous");
            }
            Require((start-tank.Position).magnitude>Routes.DetourRange,
                $"{district}: never cleared the corner. {tank.Trace(game.Map.Routes)}");
        }

        // With a long road behind them a driver turns round where the street is
        // wide enough, and backs only as far as the first place that is.
        static void TurnInRoad(float narrow)
        {
            // The backing and turn budget assumes a firm level lane.
            var layout=CheckTerrain.Flat();
            layout.soft=null;
            var map=new Battlefield(layout);
            var start=new Vector2(185.5f,40.5f);
            void Wall(Vector2 a,Vector2 b)
            {
                float length=Vector2.Distance(a,b);
                for (float at=0;at<=length;at++) map.Routes.Block(start+Vector2.Lerp(a,b,at/length),.55f,Travel.Foot);
                map.Routes.Stand(new(start+a,start+b,0));
            }
            for (int side=-1;side<=1;side+=2)
            {
                Wall(new(14,side*4),new(1-narrow,side*4));
                Wall(new(-narrow,side*6.5f),new(-150,side*6.5f));
            }
            Wall(new(14,-6),new(14,6));
            var goal=start-Vector2.right*130;
            var truck=Lone(map,Role.Hauler,start,Vector2.right);
            map.Routes.NewTick();
            Require(truck.Accept(map,goal,1),"No road back");
            float backed=0;
            int tick=0;
            while (++tick<=1200 && truck.Walking)
            {
                map.Routes.NewTick();
                var from=truck.Previous=truck.Position;
                var facing=truck.Facing;
                truck.Driver.Begin(from,facing,true,truck.RoadTarget,1);
                truck.Step(map,tick);
                Require(!map.Routes.Hits(truck.Position,truck.Facing,truck.Driver.Half),
                    $"Turned through a wall at {truck.Position}, facing {truck.Facing}");
                backed-=Mathf.Min(0,Vector2.Dot(truck.Position-from,facing));
            }
            Require(!truck.Walking && (truck.Position-goal).sqrMagnitude<=.01f && truck.Facing.x<=-.9f &&
                backed>=narrow-truck.Driver.HalfLength && backed<=narrow+16 && tick<=(narrow/3.6f+130/6f+22)*20,
                $"Lane {narrow} m: backed {backed:F0} m, facing {truck.Facing}, "+
                $"at {truck.Position} after {tick*Skirmish.Step:F0} s");
        }

        // A change beyond the street corner leaves the same forward sweep into the street.
        static void RedirectBend()
        {
            var layout=CheckTerrain.Flat();
            layout.soft=null;
            var map=new Battlefield(layout);
            var at=new Vector2(185.5f,180.5f);
            for (int side=-1;side<=1;side+=2)
            {
                for (int x=-35;x<=25;x++) map.Routes.Block(at+new Vector2(x,14*side),.55f,Travel.Foot);
                map.Routes.Stand(new(at+new Vector2(-35,14*side),at+new Vector2(25,14*side),0));
            }
            var digger=Lone(map,Role.Mole,at,Vector2.right);
            var goal=at+Person.Rotate(Vector2.right,165)*95;
            map.Routes.NewTick();
            Require(digger.Accept(map,at+Person.Rotate(Vector2.right,170)*95,1),"No way into the street");
            for (int tick=1;tick<=1200 && digger.Walking;tick++)
            {
                var from=digger.Position;
                Roll(map,digger,tick);
                Require(Vector2.Dot(digger.Position-from,digger.Facing)>=0,"Reversed on a clear forward bend");
                if (digger.LastOrder==1 && digger.Turning && (digger.Position-at).sqrMagnitude>4)
                    Require(digger.Accept(map,goal,2) && digger.LastOrder==2 && digger.Goal==goal,"Delayed the new road");
            }
            Require(digger.LastOrder==2 && !digger.Walking && (digger.Position-goal).sqrMagnitude<=.01f,
                $"Missed the new road at {digger.Position}");
        }

        static void CrossCut(Battlefield map,Vector2 start)
        {
            map.Routes.Trench(start-Vector2.up*8,start+Vector2.up*8);
            var tank=Lone(map,Role.Tank,start,Vector2.right);
            var goal=start+Vector2.right*10;
            Require(tank.Accept(map,goal,1),"Tank refused a trench crossing");
            for (int tick=1;tick<=300 && tank.Walking;tick++)
            {
                map.Routes.NewTick();
                // Creep out of the starting cell through the first retry.
                tank.Headway=tick<=100 ? .01f : 1;
                tank.Driver.Begin(tank.Position,tank.Facing,true,tank.RoadTarget,tank.Headway);
                tank.Step(map,tick);
                Require(tank.Facing.x>=0,"Tank turned back for a cleared bend");
            }
            Require(!tank.Walking && (tank.Position-goal).sqrMagnitude<=.01f,
                $"Tank stalled crossing the cut at {tank.Position}");
        }

        // An excavator that has drifted to the edge of a lane one cell wide, pointing a little out of it,
        // can't take a step. It turns where it stands and drives on.
        static void EdgeOfLane()
        {
            var map=new Battlefield(CheckTerrain.Open());
            var start=new Vector2(185,40.5f);
            for (int y=-2;y<=24;y++)
            for (int side=-1;side<=1;side+=2)
                map.Routes.Block(new Vector2(185.5f+side,start.y+y),.1f,Travel.Wheel);
            var digger=Digger(map,start,new Vector2(-.2f,1),new Vector2(185.5f,start.y+20),out var goal);
            for (int tick=1;tick<=400 && digger.Walking;tick++) Roll(map,digger,tick);
            Require(!digger.Walking && (digger.Position-goal).sqrMagnitude<=.01f,
                $"Stuck at the edge of a narrow lane: {digger.Trace(map.Routes)}");
        }

        // Somebody at the wheel on a bare map, with no battle around him.
        static Person Lone(Battlefield map,Role role,Vector2 at,Vector2 facing)
        {
            var driver=new Section(0,1,role,"Driver",at,-1,map,4).Leader;
            driver.Facing=facing;
            driver.Driver=new RoadUser(driver);
            return driver;
        }

        static Person Digger(Battlefield map,Vector2 at,Vector2 facing,Vector2 to,out Vector2 goal)
        {
            var digger=Lone(map,Role.Mole,at,facing.normalized);
            goal=to;
            Require(digger.Accept(map,goal,1),$"No way from {at} to {goal}");
            return digger;
        }

        static void Roll(Battlefield map,Person hull,int tick)
        {
            map.Routes.NewTick();
            hull.Driver.Begin(hull.Position,hull.Facing,true,hull.RoadTarget,1);
            hull.Step(map,tick);
        }

        // An excavator a hand's breadth beside its bend goes on from there across the trench its road crosses,
        // instead of turning broadside to it for the last centimetres.
        static void BesideBend()
        {
            var map=new Battlefield(CheckTerrain.Open());
            var start=new Vector2(185.3f,40.5f);
            map.Routes.Trench(start+new Vector2(-8,2),start+new Vector2(8,2));
            var digger=Digger(map,start,Vector2.up,start+Vector2.up*8,out var goal);
            for (int tick=1;tick<=300 && digger.Walking;tick++)
            {
                Roll(map,digger,tick);
                Require(digger.Facing.y>=.7f,$"Turned away from the road at {digger.Position}");
            }
            Require(!digger.Walking && (digger.Position-goal).sqrMagnitude<=.01f,
                $"Stuck beside a bend: {digger.Trace(map.Routes)}");
        }

        // A hull curving round a corner can end up on a leg that just grazes it. From there every step along
        // the leg is a hair's breadth away from closed ground, and the hull still has to get past.
        static void GrazedCorner()
        {
            var map=new Battlefield(CheckTerrain.Open());
            for (int x=0;x<8;x++) map.Routes.Block(new Vector2(1128.5f+x,926.5f),.1f,Travel.Wheel);
            for (int i=0;i<20;i++)
            {
                var digger=Digger(map,new Vector2(1128+i*.05f,918.25f),new Vector2(.34f,.94f),new Vector2(1127.5f,929.5f),out var goal);
                for (int tick=1;tick<=600 && digger.Walking;tick++) Roll(map,digger,tick);
                Require(!digger.Walking && Vector2.Distance(digger.Position,goal)<=.6f,
                    $"Stuck at a grazed corner, start {i}: {digger.Trace(map.Routes)}");
            }
        }

        // A lane with no way round crosses a trench at an angle. The team in it lets its own excavator through,
        // up the wall where the floor ends inside the lane, and goes back to its posts.
        static void MannedTrench(int slope)
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var at=new Vector2(185.5f,60.5f);
            for (int x=-20;x<=20;x++)
            for (int y=-2;y<=2;y++)
                if (Mathf.Abs(x)==20 || Mathf.Abs(y)==2) game.Map.Routes.Block(at+new Vector2(x,y),.1f,Travel.Wheel);
            game.Map.Excavate(at-new Vector2(6,6*slope),at+new Vector2(6,6*slope));
            var team=game.StageCheck(1,Role.AntiArmor,at);
            var selected=new List<Group> { game.Groups[team.Id] };
            var posts=new List<Vector2>();
            Require(game.PlanOccupation(selected,at,posts)==team.People.Length && game.OccupyTrench(selected,posts,false),
                "No posts in the trench");
            bool Posted(int seconds)
            {
                game.Wait(()=>Array.TrueForAll(team.People,p=>p.AtTrench),seconds);
                return Array.TrueForAll(team.People,p=>p.AtTrench);
            }
            Require(Posted(30),"The team never took its posts");
            var digger=game.StageCheck(1,Role.Mole,at-Vector2.right*15).Leader;
            var goal=at+Vector2.right*15;
            Require(game.Move(game.Groups[digger.Team.Id],goal),"No way across the trench");
            Require(game.Wait(()=>(digger.Position-goal).sqrMagnitude<=1,60),
                $"Held up by its own team in the trench: {digger.Trace(game.Map.Routes)}");
            Require(Posted(30),"The team stayed off its posts after the excavator had passed");
        }

        static void BackingShortcut(Vector2 start)
        {
            var roads=new Routes();
            var motor=new WheelSteer();
            var bay=start+Vector2.down*6;
            var turn=bay+Vector2.up*BayApproach.Distance;
            var driver=CheckTerrain.Truck(start).Driver;
            driver.Begin(start,Vector2.right,true,turn,1);
            bool LineUp() => motor.PullUp(roads,driver,start,Vector2.right,0,turn,bay,AxleLayout.Truck,VehicleLibrary.ServiceBrake);
            var gate=(start+bay)*.5f;
            roads.Scenery(gate,0,Travel.Wheel,false);
            Require(!LineUp(),"Started backing through a closed bay");
            roads.Scenery(gate,0,Travel.Wheel,true);
            Require(LineUp(),"Left a clear receiving lane to turn around twice");

            var axis=new Vector2(11,10).normalized;
            var at=start;
            float speed=0;
            motor.Step(roads,null,ref at,ref axis,ref speed,start-axis*6,true,false,AxleLayout.Truck,3,1,3.2f,out _);
            var bend=start+new Vector2(1,-3);
            var next=start+Vector2.down*10;
            bool Skip() => motor.CanSkip(roads,at,axis,bend,next,RoadUser.HalfWidth,null);
            Require(motor.Reversing && at==start && Skip(),"Missing clear reverse shortcut");

            // Only the movement to the projected point clips the gatepost.
            var post=start+Vector2.left;
            roads.Scenery(post,0,Travel.Wheel,false);
            Require(!Skip(),"Skipped across a closed corner in reverse");
            roads.Scenery(post,0,Travel.Wheel,true);
            Require(Skip(),"Kept the bend after the gate reopened");

            // The straight shortcut clears this truck, the projected one doesn't.
            var parked=start+new Vector2(-3.25f,-9);
            var truck=CheckTerrain.Truck(parked);
            roads.Traffic.Add(truck.Driver);
            truck.Driver.Begin(parked,Vector2.down,false,parked,1);
            Require(!truck.Driver.BlocksStep(at,next,RoadUser.HalfWidth) && !Skip(),"Cut the bend into a parked truck");
            // A long bypass can clear the local meeting range before it
            // clears the parked vehicle at the far end of the shortcut.
            var distant=start+Vector2.down*(RoadUser.MeetingRange+2);
            truck.Driver.Begin(distant,Vector2.down,false,distant,1);
            var beyond=distant+Vector2.down*8;
            Require(!motor.CanSkip(roads,at,axis,bend,beyond,RoadUser.HalfWidth,null) &&
                !roads.ParkedClear(at,beyond,Travel.Foot),"Dropped a bypass across the parked queue");
            truck.Health=Condition.Dead;
            truck.Driver.Begin(parked,Vector2.down,false,parked,0);
            roads.Wrecks.Add(truck.Driver);
            Require(!Skip(),"Cut the bend into a wreck");
            roads.Wrecks.Clear();
            roads.Traffic.Clear();
            Require(Skip() && roads.ParkedClear(at,beyond,Travel.Foot),"Kept the bend after the wreck cleared");
        }

        static void ChangePickup(Vale layout,Vector2 start)
        {
            var game=new Skirmish(layout);
            var truck=game.StageCheck(1,Role.Hauler,start).Leader;
            var order=game.Groups[truck.Team.Id];
            Require(game.Move(order,start-Vector2.right*6),"No order to the pickup");
            var verge=start+Vector2.up*20;
            var person=game.StageCheck(1,Role.Sniper,verge).Leader;
            Require(game.AdvanceUntil(60,()=>truck.Walking),"No route to the pickup");
            person.Position=person.Previous=start-Vector2.right*5;
            person.Wound(true,game.Ticks);
            game.Tick();
            Require(truck.Backing && truck.Position==start,"Backed on forward clearance");
            game.Tick();
            Require(truck.Driver.HeldBy==person && truck.Position==start,"Missed the person behind the truck");
            person.Position=person.Previous=verge;
            Require(game.AdvanceUntil(60,()=>truck.Velocity.magnitude>=1.5f) && truck.Backing,"Failed to resume in reverse");

            // A distant replacement pad has room to turn. Brake in reverse
            // before pulling forward, even though both stops are behind us.
            var pad=start-Vector2.right*30;
            Require(game.Move(order,pad),"No order to the new pickup");
            bool forward=false;
            for (int i=0;i<600 && ((truck.Position-pad).sqrMagnitude>1 || truck.TravelPending);i++)
            {
                float before=truck.Velocity.magnitude;
                game.Tick();
                float travel=Vector2.Dot(truck.Position-truck.Previous,truck.PreviousFacing);
                Require(forward || before-truck.Velocity.magnitude<=2*VehicleLibrary.ServiceBrake*Skirmish.Step+.001f && (travel<=0 || before<=0),
                    $"Changed direction without braking to a stop: {before:F2} to {truck.Velocity.magnitude:F2} m/s, {travel:F3} m, {truck.Trace(game.Map.Routes)}");
                forward|=travel>0;
            }
            Require(forward && !truck.TravelPending && (truck.Position-pad).sqrMagnitude<=.01f,
                $"Did not turn for the new pickup at {pad}, stopped at {truck.Position}");
        }

        // The wall closes the turning circle but leaves the diagonal return leg open.
        static void ReturnLeg(Battlefield map,Vector2 start,bool canTurn)
        {
            var truck=Lone(map,Role.Hauler,start,Vector2.up);
            truck.Team.Reserve=0;
            var goal=start+new Vector2(6,-15);
            map.Routes.NewTick();
            Require(truck.Accept(map,goal,1) && truck.RoadTarget==goal,"Expected a direct return leg");
            for (int tick=1;tick<=400 && truck.Walking;tick++)
            {
                map.Routes.NewTick();
                var from=truck.Previous=truck.Position;
                var facing=truck.Facing;
                truck.Driver.Begin(from,facing,true,truck.RoadTarget,1);
                truck.Step(map,tick);
                float travel=Vector2.Dot(truck.Position-from,facing);
                Require(map.Routes.OpenSegment(from,truck.Position,Travel.Wheel),$"Truck crossed the wall at {truck.Position}");
                if (!canTurn && tick==1)
                {
                    Require(truck.Backing && truck.Position==from,"Missing stationary shift into reverse");
                }
                else if (truck.Walking && (canTurn ? travel<=0 : travel>=0))
                    throw new InvalidOperationException($"Return leg stopped or changed gear at tick {tick}, turning room={canTurn}");
            }
            Require(!truck.Walking && (truck.Position-goal).sqrMagnitude<=.01f,
                $"Truck missed return stop at {truck.Position}, turning room={canTurn}");
        }

        // Measure the wheel contact paths from the poses, independently of
        // the motor. A centre-point turn drags the rear axle sideways even
        // when heading change per metre looks plausible.
        static void CheckAxles(Battlefield map,Profile model,Vector2 start)
        {
            var layout=AxleLayout.For(model);
            var driver=new Section(0,1,model,"Driver",start,-1,map,4).Leader;
            driver.Facing=Vector2.right;
            var goal=start+new Vector2(-4.24f,4.24f);
            map.Routes.NewTick();
            Require(driver.Accept(map,goal,1),$"{model.Model} refused tight turn");
            bool rolled=false;
            for (int tick=1;tick<=400 && driver.Walking;tick++)
            {
                map.Routes.NewTick();
                var from=driver.Previous=driver.Position;
                var axis=driver.Facing;
                float rack=driver.Rack;
                driver.Step(map,tick);
                var delta=driver.Position-from;
                var swing=driver.Facing-axis;
                var mid=(axis+driver.Facing).normalized;
                var normal=Vector2.Perpendicular(mid);
                var rear=delta-swing*layout.Rear;
                var front=rear+swing*layout.Wheelbase;
                var angle=driver.Rack*Mathf.Deg2Rad;
                var across=normal*Mathf.Cos(angle)-mid*Mathf.Sin(angle);
                Require(Mathf.Abs(Vector2.Dot(rear,normal))<=.0001f && Mathf.Abs(Vector2.Dot(front,across))<=.0001f &&
                    Mathf.Abs(driver.Rack-rack)<=WheelSteer.RackRate*Skirmish.Step+.001f &&
                    Mathf.Abs(driver.Rack)<=layout.MaxRack+.001f,$"{model.Model} wheel slip or instant lock at tick {tick}");
                rolled|=swing.sqrMagnitude>.0001f;
            }
            Require(rolled && !driver.Walking && (driver.Position-goal).sqrMagnitude<=.16f,
                $"{model.Model} missed tight turn at {driver.Position}");
        }

        // An unobstructed approach should need a single change of direction.
        // Measure actual travel and cab swing rather than the requested gear.
        static void ReverseBay(Vector2 bay,Vector2 inbound)
        {
            var game=new Skirmish(CheckTerrain.Crossing());
            var (truck,site)=game.Carry(bay+inbound*10,bay-inbound*45+Vector2.up*12,"Open bay");
            truck.Facing=truck.PreviousFacing=inbound;
            bool reversed=false;
            float swing=0;
            for (int tick=0;tick<900 && site.Ammo==0;tick++)
            {
                var from=truck.Position;
                var facing=truck.Facing;
                game.Tick();
                float travel=Vector2.Dot(truck.Position-from,facing);
                Require(!reversed || travel<=.001f,
                    $"Extra forward correction on an open bay at {from} facing {facing} tick {tick}");
                reversed|=travel<-.001f;
                if (reversed && truck.Team.Supply.Bay is Vector2 near && (from-near).sqrMagnitude<9)
                    swing+=Mathf.Abs(Vector2.SignedAngle(facing,truck.Facing));
            }
            Require(reversed && site.Ammo>0 && truck.Team.Supply.Bay is Vector2 at && (truck.Position-at).sqrMagnitude<=.01f &&
                game.Map.Routes.Face(at,out var outward) && Vector2.Angle(truck.Facing,outward)<=6 && swing<=5,
                $"Reverse arrival {truck.Trip()} with {swing:F1}° cab swing");
        }

        static void FreightTurn(Vector2 start,Vector2 goal)
        {
            var game=new Skirmish(CheckTerrain.Crossing());
            var (truck,site)=game.Carry(goal+Vector2.right*9.5f,start+new Vector2(-3,12),"Round trip");
            bool curved=false;
            for (int tick=0;tick<3600;tick++)
            {
                var from=truck.Position;
                var face=truck.Facing;
                game.Tick();
                float distance=Vector2.Distance(from,truck.Position);
                float yaw=Vector2.Angle(face,truck.Facing);
                Require(yaw<=distance*10+.05f && game.Map.Routes.OpenSegment(from,truck.Position,Travel.Wheel),
                    $"Freight tick {tick}: {distance:F3} m, {yaw:F2}° at {from}");
                if (truck.Brought(site) && yaw>.5f) curved=true;
                if (curved && !truck.TravelPending && truck.Team.Supply.Bay is Vector2 home &&
                    Vector2.Distance(home,game.Sites[0].Position)<30 && (truck.Position-home).sqrMagnitude<.01f) return;
            }
            throw new InvalidOperationException($"Freight did not turn and return to its yard: {truck.Trip()}");
        }

        static void CheckSpur(Vector2 home,int side)
        {
            var run=new DeliverySchedule(home) { Fleet=4 };
            int entries=0,exits=0;
            for (int tick=1;tick<=(DeliverySchedule.First+run.GapAfter(1))*Production.TicksPerSecond;tick++)
            {
                var previous=run.Position;
                var heading=run.Direction;
                bool wasOnMap=run.OnMap;
                bool delivered=run.Advance();
                Require(run.Direction==heading || run.Position!=previous,"Truck pivoted while unloading on the spur");
                Require(!delivered || run.OnMap &&
                    tick==(DeliverySchedule.First+(run.Deliveries-1)*run.GapAfter(1))*Production.TicksPerSecond,
                    "Convoy missed the scheduled handover");
                Require((run.Position-previous).sqrMagnitude<=1 &&
                    (run.Visible || !FieldSize.Standard.Inside(run.Position,-Battlefield.Border)),
                    "Truck vanished or jumped within the visible spur");
                if (wasOnMap==run.OnMap) continue;
                Require(run.Visible && run.Speed>0 && run.Loaded==run.OnMap,
                    "Truck stopped or changed load at the map boundary");
                if (run.OnMap) ++entries; else ++exits;
            }
            Require(entries==2 && exits==1 && run.Deliveries==2,"Incomplete round trip on the delivery spur");
        }

        static void Redirect(Battlefield map,Vector2 start,Vector2 goal)
        {
            var driver=new Section(0,1,Role.IFV,"Driver",start,-1,map,4).Leader;
            driver.Facing=Vector2.right;
            driver.Accept(map,goal,1);
            bool redirected=false;
            for (int tick=1;tick<=600 && driver.Walking;tick++)
            {
                map.Routes.NewTick();
                float speed=driver.Velocity.magnitude;
                if (!redirected && speed>.6f*driver.Team.Vehicle.OffRoadSpeed)
                {
                    driver.Accept(map,start,2);
                    redirected=true;
                }
                var from=driver.Previous=driver.Position;
                driver.Step(map,tick);
                Require(speed-Vector2.Distance(from,
                    driver.Position)/Skirmish.Step<=1.1f*VehicleLibrary.ServiceBrake*Skirmish.Step,
                    $"Instant stop on redirect at {from} from {speed:F2}");
            }
            Require(redirected && !driver.Walking && (driver.Position-start).sqrMagnitude<=.01f,
                "Vehicle failed to turn back after braking");
        }

        static void Replan(Vector2 start,Vector2 bay)
        {
            var game=new Skirmish(CheckTerrain.Crossing());
            var (truck,site)=game.Carry(bay+Vector2.right*10,start+new Vector2(-3,12),"Closed bay");
            Vector2? first=null;
            for (int tick=1;tick<=1200 && site.Ammo==0;tick++)
            {
                float speed=truck.Velocity.magnitude;
                if (first==null && speed>.9f*truck.Hull.OffRoadSpeed)
                {
                    first=truck.Team.Supply.Bay;
                    game.Map.Routes.Block(first.Value,3,Travel.Wheel);
                }
                game.Tick();
                // The tick in which the road under it ends is the driver's, not the replacement's.
                Require(!truck.Walking || Mathf.Abs(speed-truck.Velocity.magnitude)<=1.1f*VehicleLibrary.ServiceBrake*Skirmish.Step,
                    $"Speed jumped during replan from {speed:F2} to {truck.Velocity.magnitude:F2} at tick {tick}, bay closed {first}: {truck.Trip()}");
            }
            Require(first!=null && truck.Team.Supply.Bay!=first && site.Ammo>0,$"Truck missed the replacement bay: {truck.Trip()}");
        }

        static (float launch,float stop,float peak) Drive(Battlefield map,Role role,Vector2 start,Vector2 goal,bool detour,float load=1)
        {
            map.Routes.NewTick();
            var vehicle=Lone(map,role,start,Vector2.right);
            vehicle.Team.Reserve=Mathf.RoundToInt(vehicle.Team.Capacity*load);
            // At full lock the middle of a wheeled vehicle runs on this circle.
            var axles=AxleLayout.For(vehicle.Team.Stats);
            float tightest=axles.Wheelbase>0 ? Mathf.Rad2Deg/axles.SweepRadius : float.MaxValue;
            Require(vehicle.Accept(map,goal,1),$"{role} refused driving route, detour={detour}");

            // Measure displacement, not the driver's requested velocity. An idle
            // tick or the final snap onto the goal must not count as braking.
            float first = 0, peak = 0, maxAngle = 0, biggestGain = 0;
            int accelerating = 0, braking = 0;
            float previousSpeed = 0, launch=0, stop=0;
            for (int tick=1; tick<=900 && vehicle.Walking; ++tick)
            {
                map.Routes.NewTick();
                var from = vehicle.Previous = vehicle.Position;
                var heading = vehicle.Facing;
                vehicle.Driver.Begin(from,heading,true,vehicle.RoadTarget,1);
                vehicle.Step(map,tick);
                var at = vehicle.Position;
                float speed = Vector2.Distance(from,at)/Skirmish.Step;
                float turn = Vector2.Angle(heading,vehicle.Facing);
                // Include the last tick. A sudden stop inside the arrival
                // tolerance used to pass the count of braking ticks below.
                Require(Mathf.Abs(previousSpeed-speed)<=1.1f*VehicleLibrary.ServiceBrake*Skirmish.Step,
                    $"{role} changed from {previousSpeed:F2} to {speed:F2} m/s in a tick");
                Require(turn<=4.01f && turn<=speed*Skirmish.Step*tightest+.05f && speed<=vehicle.Team.Stats.Speed*1.3f &&
                    map.Routes.OpenSegment(from,at,Travel.Wheel),
                    $"{role} tick {tick}: {from} -> {at}, {speed:F2} m/s, turn {turn:F2}°");

                maxAngle = Mathf.Max(maxAngle,Vector2.Angle(Vector2.right,vehicle.Facing));
                if (first==0 && speed>0) first = speed;
                biggestGain=Mathf.Max(biggestGain,speed-previousSpeed);
                if (speed>previousSpeed+.01f && at.x<start.x+15) ++accelerating;
                peak = Mathf.Max(peak,speed);
                float remaining = Vector2.Distance(at,goal);
                if (tick==2*Production.TicksPerSecond) launch=speed;
                if (stop==0 && speed<previousSpeed-.01f) stop=remaining;
                if (remaining<12 && remaining>.4f && speed>0 && speed<previousSpeed-.01f && speed<peak*.85f)
                    ++braking;
                previousSpeed = speed;
            }
            Require(!vehicle.Walking && Vector2.Distance(vehicle.Position,goal)<=.5f,
                $"{role} stopped short or timed out at {vehicle.Position}, goal {goal}");
            Require(previousSpeed<=.17f,$"{role} arrived at {previousSpeed:F2} m/s");
            Require(!(detour ? maxAngle<12 : maxAngle>2),$"{role} detour={detour}: maximum heading change {maxAngle:F2}°");
            Require(detour || peak>=(role==Role.Hauler ? 2 : 3) && first<=biggestGain*.75f && accelerating>=5 && braking>=3,
                $"{role}: first {first:F2}, peak {peak:F2} m/s, accelerated {accelerating} ticks, braked {braking} ticks");
            if (!detour) Debug.Log($"DRIVE {role} load {load:F1}: first {first:F2}, peak {peak:F2} m/s, after 2 s {launch:F2} m/s, brake at {stop:F2} m");
            return (launch,stop,peak);
        }
    }
}
