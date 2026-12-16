using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class DrivingChecks
    {
        public static void Run()
        {
            var layout = Vale.Load();
            layout.props = Array.Empty<Vale.Prop>();
            layout.home = new Vector2(35,130);
            for (int i=0; i<layout.relays.Length; ++i)
                layout.relays[i] = new Vector2(140,80+i*40);
            var map = new Battlefield(layout);
            var center = new Vector2(185.5f,40.5f);
            var start = center-Vector2.right*30;
            var goal = center+Vector2.right*30;
            if (!map.Routes.OpenSegment(start,goal,Travel.Wheel))
                throw new InvalidOperationException("Driving fixture needs an open lane");

            Drive(map,Role.Warden,start,goal,false);
            Drive(map,Role.IFV,start,goal,false);
            var empty=Drive(map,Role.Hauler,start,goal,false,0);
            var half=Drive(map,Role.Hauler,start,goal,false,.5f);
            var full=Drive(map,Role.Hauler,start,goal,false,1);
            if (!(empty.launch>half.launch && half.launch>full.launch &&
                  empty.stop<half.stop && half.stop<full.stop &&
                  Mathf.Abs(empty.peak-full.peak)<.05f && Mathf.Abs(half.peak-full.peak)<.05f))
                throw new InvalidOperationException($"Truck acceleration, braking distance and peak speed: empty {empty}, half {half}, full {full}");
            Drive(map,Role.Hauler,center,center-Vector2.right*6,false);
            foreach (var model in Profile.Orders)
                if (model.Travel==Travel.Wheel && AxleLayout.For(model).Wheelbase>0)
                    CheckAxles(map,model,center);
            // A blocked lane can force the first leg of a bypass to be
            // behind us. Select the gear while stopped, then use clearance
            // from the rear, without taking a step on the old clearance.
            var motor=new WheelSteer();
            var at=center;
            var facing=Vector2.right;
            float speed=0;
            var reverse=center-Vector2.right*6;
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,reverse,true,false,AxleLayout.Truck,0,0,3.2f,out _);
            if (!motor.Reversing || at!=center || speed!=0)
                throw new InvalidOperationException("Could not select reverse while held at an obstruction");
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,reverse,true,false,AxleLayout.Truck,3,1,3.2f,out _);
            if (at.x>=center.x || speed<=0) throw new InvalidOperationException("Did not back into the cleared lane");
            // Selecting forward starts a minimum stroke. A new obstruction
            // before it rolls must still let the next bypass start behind us.
            var stopped=at;
            speed=0;
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,goal,true,false,AxleLayout.Truck,0,0,3.2f,out _);
            if (motor.Reversing || at!=stopped) throw new InvalidOperationException("Did not select forward at rest");
            motor.Step(map.Routes,null,ref at,ref facing,ref speed,reverse,true,false,AxleLayout.Truck,0,0,3.2f,out _);
            if (!motor.Reversing || at!=stopped) throw new InvalidOperationException("Obsolete turn trapped a blocked driver");
            FreightTurn(map,start,goal);
            ReverseBay(map,center,Vector2.right);
            ReverseBay(map,center,Vector2.left);
            var courier=new DeliverySchedule(layout.home);
            float prior=0, fastest=0;
            for (int i=0;i<450;i++)
            {
                courier.Advance();
                if (Mathf.Abs(courier.Speed-prior)>.4f) throw new InvalidOperationException("Convoy speed discontinuity");
                fastest=Mathf.Max(fastest,courier.Speed);
                prior=courier.Speed;
            }
            if (fastest<4 || courier.Deliveries!=1) throw new InvalidOperationException("Convoy schedule failed");
            foreach (var home in new[]{Vale.Load().home,Vale.Load(true).home})
            {
                CheckSpur(home,1);
                CheckSpur(Battlefield.Mirror(home),-1);
            }
            var game=new Skirmish(layout);
            var unit=game.StageCheck(1,Role.AFV,start);
            var driver=unit.Leader;
            driver.Facing=Vector2.right;
            var group=game.Groups[unit.Id];
            game.Move(group,goal);
            for (int i=0;i<200 && driver.Velocity.magnitude<6;i++) game.Tick();
            if (driver.Velocity.magnitude<6) throw new InvalidOperationException("No cruising speed before hold");
            game.Stop(group);
            int braking=0;
            for (int i=0;i<140 && driver.Walking;i++)
            {
                float old=driver.Velocity.magnitude;
                game.Tick();
                if (driver.Velocity.magnitude<old-.01f && driver.Velocity.magnitude>.1f) braking++;
            }
            if (braking<10 || driver.Walking) throw new InvalidOperationException($"Hold: {braking} braking ticks");
            for (int i=0;i<5;i++) game.Tick();
            var held=driver.Position;
            driver.MakeWay(Vector2.right,game.Ticks+1);
            for (int i=0;i<60;i++) game.Tick();
            if (!unit.Holding || driver.Walking || driver.Position!=held)
                throw new InvalidOperationException("Traffic moved a vehicle on Hold");
            var error=game.Commission(Works.Sandbags,held-Vector2.right*4,held+Vector2.right*4);
            if (error!=null || driver.Walking) throw new InvalidOperationException("Site displaced Hold "+error);
            game.Cancel(game.WorksInProgress[0]);
            Redirect(map,start,goal);
            var approach=center-Vector2.right*8;
            ReturnLeg(map,approach,canTurn:true);
            for (int y=-10; y<=10; ++y)
                map.Routes.Block(center+Vector2.up*y,.51f,Travel.Wheel);
            if (map.Routes.OpenSegment(start,goal,Travel.Wheel))
                throw new InvalidOperationException("Driving fixture failed to block the direct lane");
            ReturnLeg(map,approach,canTurn:false);
            Drive(map,Role.Warden,start,goal,true);
            Drive(map,Role.IFV,start,goal,true);
            Replan(map,start-Vector2.up*24,goal-Vector2.up*24);
        }

        // The wall closes the turning circle but leaves the diagonal return leg open.
        static void ReturnLeg(Battlefield map,Vector2 start,bool canTurn)
        {
            var truck=new Section(0,1,Role.Hauler,"Driver",start,-1,map,4).Leader;
            truck.Facing=Vector2.up;
            truck.Driver=new RoadUser(truck,null);
            truck.Team.Reserve=0;
            var goal=start+new Vector2(6,-15);
            map.Routes.NewTick();
            if (!truck.Accept(map,goal,1) || truck.RoadTarget!=goal)
                throw new InvalidOperationException("Expected a direct return leg");
            for (int tick=1;tick<=400 && truck.Walking;tick++)
            {
                map.Routes.NewTick();
                var from=truck.Previous=truck.Position;
                var facing=truck.Facing;
                truck.Driver.Begin(from,facing,true,truck.RoadTarget,1);
                truck.Step(map,tick);
                float travel=Vector2.Dot(truck.Position-from,facing);
                if (!map.Routes.OpenSegment(from,truck.Position,Travel.Wheel))
                    throw new InvalidOperationException($"Truck crossed the wall at {truck.Position}");
                if (truck.Walking && (canTurn ? travel<=0 : travel>=0))
                    throw new InvalidOperationException($"Return leg stopped or changed gear at tick {tick}, turning room={canTurn}");
            }
            if (truck.Walking || (truck.Position-goal).sqrMagnitude>.01f)
                throw new InvalidOperationException($"Truck missed return stop at {truck.Position}, turning room={canTurn}");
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
            if (!driver.Accept(map,goal,1)) throw new InvalidOperationException($"{model.Model} refused tight turn");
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
                if (Mathf.Abs(Vector2.Dot(rear,normal))>.0001f || Mathf.Abs(Vector2.Dot(front,across))>.0001f ||
                    Mathf.Abs(driver.Rack-rack)>WheelSteer.RackRate*Skirmish.Step+.001f ||
                    Mathf.Abs(driver.Rack)>layout.MaxRack+.001f)
                    throw new InvalidOperationException($"{model.Model} wheel slip or instant lock at tick {tick}");
                rolled|=swing.sqrMagnitude>.0001f;
            }
            if (!rolled || driver.Walking || (driver.Position-goal).sqrMagnitude>.16f)
                throw new InvalidOperationException($"{model.Model} missed tight turn at {driver.Position}");
        }

        // An unobstructed approach should need a single change of direction.
        // Measure actual travel and cab swing rather than the requested gear.
        static void ReverseBay(Battlefield map,Vector2 bay,Vector2 inbound)
        {
            var site=new Site { Type=Works.ForwardBase,Position=bay+inbound*10 };
            var truck=new SupplyRun(map,site.Position,bay-inbound*45+Vector2.up*12) { Destination=site };
            truck.Bays.Add(bay);
            bool reversed=false;
            float swing=0;
            for (int tick=0;tick<900 && truck.State!=Freight.Unloading;tick++)
            {
                map.Routes.NewTick();
                var from=truck.Position;
                var facing=truck.Facing;
                truck.Driver.Begin(from,facing,truck.Moving,truck.RoadTarget,1);
                truck.Tick(map);
                float travel=Vector2.Dot(truck.Position-from,facing);
                if (reversed && travel>.001f) throw new InvalidOperationException($"Extra forward correction on an open bay at {from} facing {facing} tick {tick}");
                reversed|=travel<-.001f;
                if (reversed && (from-bay).sqrMagnitude<9) swing+=Mathf.Abs(Vector2.SignedAngle(facing,truck.Facing));
            }
            if (!reversed || truck.State!=Freight.Unloading || (truck.Position-bay).sqrMagnitude>.01f ||
                Vector2.Angle(truck.Facing,-inbound)>6 || swing>5)
                throw new InvalidOperationException($"Reverse arrival {truck.Position} facing {truck.Facing} with {swing:F1}° cab swing");
        }

        static void FreightTurn(Battlefield map,Vector2 start,Vector2 goal)
        {
            var truck=new SupplyRun(map,goal+Vector2.right*9.5f,start+new Vector2(-3,12));
            bool curved=false;
            for (int tick=0;tick<1200;tick++)
            {
                map.Routes.NewTick();
                var from=truck.Position;
                var face=truck.Facing;
                truck.Tick(map);
                float distance=Vector2.Distance(from,truck.Position);
                float yaw=Vector2.Angle(face,truck.Facing);
                if (yaw>distance*10+.05f || !map.Routes.OpenSegment(from,truck.Position,Travel.Wheel))
                    throw new InvalidOperationException($"Freight tick {tick}: {distance:F3} m, {yaw:F2}° at {from}");
                if (truck.State==Freight.Homebound && yaw>.5f) curved=true;
                if (truck.Deliveries==1 && truck.State==Freight.Loading && curved &&
                    (truck.Position-truck.Home).sqrMagnitude<.01f) return;
            }
            throw new InvalidOperationException($"Freight did not turn and return to its pad: {truck.State} at {truck.Position}");
        }

        static void CheckSpur(Vector2 home,int side)
        {
            var run=new DeliverySchedule(home,side) { Fleet=4 };
            int entries=0,exits=0;
            for (int tick=1;tick<=(DeliverySchedule.First+run.Interval)*Production.TicksPerSecond;tick++)
            {
                var previous=run.Position;
                var heading=run.Direction;
                bool wasOnMap=run.OnMap;
                bool delivered=run.Advance();
                if (run.Direction!=heading && run.Position==previous)
                    throw new InvalidOperationException("Truck pivoted while unloading on the spur");
                if (delivered && (!run.OnMap || tick!=(DeliverySchedule.First+(run.Deliveries-1)*run.Interval)*Production.TicksPerSecond))
                    throw new InvalidOperationException("Convoy missed the scheduled handover");
                if ((run.Position-previous).sqrMagnitude>1 || !run.Visible && Battlefield.Inside(run.Position,-Battlefield.Border))
                    throw new InvalidOperationException("Truck vanished or jumped within the visible spur");
                if (wasOnMap==run.OnMap) continue;
                if (!run.Visible || run.Speed<=0 || run.Loaded!=run.OnMap)
                    throw new InvalidOperationException("Truck stopped or changed load at the map boundary");
                if (run.OnMap) ++entries; else ++exits;
            }
            if (entries!=2 || exits!=1 || run.Deliveries!=2)
                throw new InvalidOperationException("Incomplete round trip on the delivery spur");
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
                if (!redirected && speed>4)
                {
                    driver.Accept(map,start,2);
                    redirected=true;
                }
                var from=driver.Previous=driver.Position;
                driver.Step(map,tick);
                if (speed-Vector2.Distance(from,driver.Position)/Skirmish.Step>.13f)
                    throw new InvalidOperationException($"Instant stop on redirect at {from} from {speed:F2}");
            }
            if (!redirected || driver.Walking || (driver.Position-start).sqrMagnitude>.01f)
                throw new InvalidOperationException("Vehicle failed to turn back after braking");
        }

        static void Replan(Battlefield map,Vector2 start,Vector2 bay)
        {
            var site=new Site { Type=Works.ForwardBase,Position=bay+Vector2.right*10 };
            var truck=new SupplyRun(map,site.Position,start+new Vector2(-3,12)) { Destination=site };
            truck.Bays.Add(bay);
            truck.Bays.Add(bay+Vector2.up*7);
            int closed=0;
            for (int tick=1;tick<=900 && truck.State!=Freight.Unloading;tick++)
            {
                map.Routes.NewTick();
                float speed=truck.Speed;
                if (closed==0 && speed>6)
                {
                    if (truck.Bay!=bay) throw new InvalidOperationException("Unexpected starting bay");
                    map.Routes.Block(bay,3,Travel.Wheel);
                    closed=tick;
                }
                truck.MayPlan=closed==0 || tick>closed+1;
                truck.Driver.Begin(truck.Position,truck.Facing,truck.Moving,truck.RoadTarget,1);
                truck.Tick(map);
                if (closed!=0 && tick<=closed+2 && Mathf.Abs(speed-truck.Speed)>.17f)
                    throw new InvalidOperationException($"Speed jumped during replan from {speed:F2} to {truck.Speed:F2}");
            }
            if (closed==0 || truck.Bay!=truck.Bays[1] || truck.State!=Freight.Unloading)
                throw new InvalidOperationException($"Truck missed the replacement bay at {truck.Position}");
        }

        static (float launch,float stop,float peak) Drive(Battlefield map,Role role,Vector2 start,Vector2 goal,bool detour,float load=1)
        {
            map.Routes.NewTick();
            var vehicle = new Section(0,1,role,"Driver",start,-1,map,4).Leader;
            vehicle.Facing = Vector2.right;
            vehicle.Driver=new RoadUser(vehicle,null);
            vehicle.Team.Reserve=Mathf.RoundToInt(vehicle.Team.Capacity*load);
            if (!vehicle.Accept(map,goal,1))
                throw new InvalidOperationException($"{role} refused driving route, detour={detour}");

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
                if (Mathf.Abs(previousSpeed-speed)>.17f)
                    throw new InvalidOperationException($"{role} changed from {previousSpeed:F2} to {speed:F2} m/s in a tick");
                if (turn>4.01f || role==Role.Warden && turn>speed*Skirmish.Step*13+.05f ||
                    speed>vehicle.Team.Stats.Speed*1.3f ||
                    !map.Routes.OpenSegment(from,at,Travel.Wheel))
                    throw new InvalidOperationException($"{role} tick {tick}: {from} -> {at}, {speed:F2} m/s, turn {turn:F2}°");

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
            if (vehicle.Walking || Vector2.Distance(vehicle.Position,goal)>.5f)
                throw new InvalidOperationException($"{role} stopped short or timed out at {vehicle.Position}, goal {goal}");
            if (previousSpeed>.17f)
                throw new InvalidOperationException($"{role} arrived at {previousSpeed:F2} m/s");
            if (detour ? maxAngle<12 : maxAngle>2)
                throw new InvalidOperationException($"{role} detour={detour}: maximum heading change {maxAngle:F2}°");
            if (!detour && (peak<(role==Role.Hauler ? 2 : 3) || first>biggestGain*.75f || accelerating<5 || braking<3))
                throw new InvalidOperationException($"{role}: first {first:F2}, peak {peak:F2} m/s, accelerated {accelerating} ticks, braked {braking} ticks");
            if (!detour) Debug.Log($"DRIVE {role} load {load:F1}: first {first:F2}, peak {peak:F2} m/s, after 2 s {launch:F2} m/s, brake at {stop:F2} m");
            return (launch,stop,peak);
        }
    }
}
