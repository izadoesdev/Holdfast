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
            for (int y=-10; y<=10; ++y)
                map.Routes.Block(center+Vector2.up*y,.51f,Travel.Wheel);
            if (map.Routes.OpenSegment(start,goal,Travel.Wheel))
                throw new InvalidOperationException("Driving fixture failed to block the direct lane");
            Drive(map,Role.Warden,start,goal,true);
            Drive(map,Role.IFV,start,goal,true);
        }

        static void CheckSpur(Vector2 home,int side)
        {
            var run=new DeliverySchedule(home,side) { Fleet=4 };
            int entries=0,exits=0;
            for (int tick=1;tick<=(DeliverySchedule.First+run.Interval)*Production.TicksPerSecond;tick++)
            {
                var previous=run.Position;
                bool wasOnMap=run.OnMap;
                bool delivered=run.Advance();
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

        static void Drive(Battlefield map,Role role,Vector2 start,Vector2 goal,bool detour)
        {
            map.Routes.NewTick();
            var vehicle = new Section(0,1,role,"Driver",start,-1,map,4).Leader;
            vehicle.Facing = Vector2.right;
            if (!vehicle.Accept(map,goal,1))
                throw new InvalidOperationException($"{role} refused driving route, detour={detour}");

            // Measure displacement, not the driver's requested velocity. An idle
            // tick or the final snap onto the goal must not count as braking.
            float first = 0, peak = 0, maxAngle = 0;
            int accelerating = 0, braking = 0;
            float previousSpeed = 0;
            for (int tick=1; tick<=900 && vehicle.Walking; ++tick)
            {
                map.Routes.NewTick();
                var from = vehicle.Previous = vehicle.Position;
                var heading = vehicle.Facing;
                vehicle.Step(map,tick);
                var at = vehicle.Position;
                float speed = Vector2.Distance(from,at)/Skirmish.Step;
                float turn = Vector2.Angle(heading,vehicle.Facing);
                if (turn>4.01f || speed>vehicle.Team.Stats.Speed*1.3f ||
                    !map.Routes.OpenSegment(from,at,Travel.Wheel))
                    throw new InvalidOperationException($"{role} tick {tick}: {from} -> {at}, {speed:F2} m/s, turn {turn:F2}°");

                maxAngle = Mathf.Max(maxAngle,Vector2.Angle(Vector2.right,vehicle.Facing));
                if (first==0 && speed>0) first = speed;
                if (speed>previousSpeed+.01f && at.x<start.x+15) ++accelerating;
                peak = Mathf.Max(peak,speed);
                float remaining = Vector2.Distance(at,goal);
                if (remaining<12 && remaining>.4f && speed>0 && speed<previousSpeed-.01f && speed<peak*.85f)
                    ++braking;
                previousSpeed = speed;
            }
            if (vehicle.Walking || Vector2.Distance(vehicle.Position,goal)>.5f)
                throw new InvalidOperationException($"{role} stopped short or timed out at {vehicle.Position}, goal {goal}");
            if (detour ? maxAngle<12 : maxAngle>2)
                throw new InvalidOperationException($"{role} detour={detour}: maximum heading change {maxAngle:F2}°");
            if (!detour && (peak<3 || first>peak*.5f || accelerating<5 || braking<3))
                throw new InvalidOperationException($"{role}: first {first:F2}, peak {peak:F2} m/s, accelerated {accelerating} ticks, braked {braking} ticks");
            if (!detour) Debug.Log($"DRIVE {role}: first {first:F2}, peak {peak:F2} m/s; acceleration {accelerating} ticks, braking {braking} ticks");
        }
    }
}
