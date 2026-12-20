using UnityEngine;

namespace Siltline
{
    // Metres from the model origin to its front axle and fixed bogie.
    // The art check verifies the baked wheel pivots against the simulation.
    public readonly struct AxleLayout
    {
        public readonly float Rear, Wheelbase, HalfTrack, Radius, MaxRack;
        internal static AxleLayout Truck => VehicleLibrary.Truck;

        internal AxleLayout(float front,float rear,float halfTrack)
        {
            Rear=rear;
            Wheelbase=front+rear;
            HalfTrack=halfTrack;
            // At 45 degrees of inside wheel lock, its radius to the fixed
            // axle line is one wheelbase. The rack angle is at the centre.
            Radius=Wheelbase+halfTrack;
            MaxRack=Mathf.Atan(Wheelbase/Radius)*Mathf.Rad2Deg;
        }

        internal static AxleLayout For(Profile model) => model.Human ? default :
            VehicleLibrary.For(model,Faction.Union).Axles;
    }

    // Wheeled vehicles share one motor. Speed is unsigned, the gear determines
    // travel, and the steering rack can only change heading as the tyres roll.
    internal struct WheelSteer
    {
        const float Acceleration=VehicleLibrary.WheelThrust, CornerAcceleration=VehicleLibrary.CornerAcceleration;
        // More freight slows the launch and extends the planned stop.
        // The emergency brake and the speed governor are independent.
        static float Thrust(RoadUser driver) => driver?.TruckLoad is float load
            ? VehicleLibrary.TruckAcceleration(load) : Acceleration;

        internal const float RackRate=VehicleLibrary.RackRate;
        internal float Rack { get; private set; }
        internal static float TruckRadius => AxleLayout.Truck.Radius;
        internal enum Result { Rolled, Held, Blocked }
        internal bool Reversing { get; private set; }
        internal bool BackingForTurn => Reversing && !backingToGoal && rolled<stroke;
        bool backingToGoal, parking;
        Vector2 legEnd;
        float rolled, stroke;
        int blocks;
        Vector2 checkedEnd, checkedAxis;
        float checkedLength;
        int checkedRevision;

        // On a straight leg the same long ray used to be walked every tick.
        // A strip narrower than one grid cell cannot hide a blocked cell
        // entirely inside it. Test all four edges once, then reuse only for
        // points inside the strip on this exact leg and terrain revision.
        bool ClearLeg(Routes nav,Vector2 from,Vector2 end)
        {
            const float half=.45f;
            var leg=end-from;
            int revision=nav.RevisionOf(Travel.Wheel);
            bool same=checkedRevision==revision && checkedEnd.Equals(end);
            if (same)
            {
                float along=Vector2.Dot(leg,checkedAxis);
                if (along>0 && along<=checkedLength &&
                    Mathf.Abs(Vector2.Dot(leg,Vector2.Perpendicular(checkedAxis)))<half) return true;
            }
            float length2=leg.sqrMagnitude;
            if (length2>144 && (!same || length2<(checkedLength-4)*(checkedLength-4)))
            {
                checkedRevision=revision;
                checkedEnd=end;
                checkedLength=leg.magnitude;
                var axis=leg/checkedLength;
                var side=Vector2.Perpendicular(axis)*half;
                var startRight=from-side;
                var startLeft=from+side;
                var endRight=end-side;
                var endLeft=end+side;
                bool clear=nav.OpenSegment(startRight,startLeft,Travel.Wheel) &&
                    nav.OpenSegment(endRight,endLeft,Travel.Wheel) &&
                    nav.OpenSegment(startRight,endRight,Travel.Wheel) &&
                    nav.OpenSegment(startLeft,endLeft,Travel.Wheel);
                checkedAxis=clear ? axis : Vector2.zero;
                if (clear) return true;
            }
            return nav.OpenSegment(from,end,Travel.Wheel);
        }

        // A shortcut just visible past a corner can disappear as the
        // vehicle rolls forward. Keep the bend until the next stretch
        // stays clear in the current gear, or we reach the bend itself.
        internal bool CanSkip(Routes nav,Vector2 at,Vector2 facing,Vector2 bend,Vector2 next)
        {
            const float lead=.75f;
            // Once inside the destination cell, steering via its centre can
            // turn us back on every replan. No new trench is crossed here.
            bool sameCell=(int)at.x==(int)next.x && (int)at.y==(int)next.y;
            if (!nav.OpenSegment(at,next,Travel.Wheel,avoidTrench:!sameCell)) return false;
            if ((at-bend).sqrMagnitude>=lead*lead)
            {
                var ahead=at+facing*(Reversing ? -lead : lead);
                return nav.OpenSegment(at,ahead,Travel.Wheel,true) &&
                    nav.OpenSegment(ahead,next,Travel.Wheel,true) && nav.ParkedClear(at,next,Travel.Wheel,via:ahead);
            }
            return nav.ParkedClear(at,next,Travel.Wheel);
        }

        void Shift(bool reverse,float minimum=0)
        {
            Reversing=reverse;
            rolled=0;
            stroke=minimum;
            backingToGoal=false;
        }

        // Integrate a no-slip bicycle on the fixed axle. The centre of
        // the body sweeps a larger arc than the rear wheels. Its speed is
        // the speed reported to traffic, so convert it to rear axle travel.
        Vector2 Roll(in AxleLayout axles,Vector2 at,Vector2 facing,float travel,float target,
            out Vector2 heading,out float yaw)
        {
            // At speed the tyre grip limit is reached before full lock.
            float speed=travel/Skirmish.Step;
            float max=axles.MaxRack;
            if (speed*speed>CornerAcceleration*axles.Radius)
                max=Mathf.Atan(CornerAcceleration*axles.Wheelbase/(speed*speed))*Mathf.Rad2Deg;
            Rack=Mathf.MoveTowards(Rack,Mathf.Clamp(target,-max,max),RackRate*Skirmish.Step);
            float curvature=Mathf.Tan(Rack*Mathf.Deg2Rad)/axles.Wheelbase;
            return Arc(axles,at,facing,Reversing ? -travel : travel,curvature,out heading,out yaw);
        }

        static Vector2 Arc(in AxleLayout axles,Vector2 at,Vector2 facing,float travel,float curvature,
            out Vector2 heading,out float yaw)
        {
            float offset=axles.Rear*curvature;
            float distance=travel/Mathf.Sqrt(1+offset*offset);
            float angle=distance*curvature;
            yaw=angle*Mathf.Rad2Deg;
            if (angle==0) { heading=facing; return at+facing*distance; }
            heading=(facing*Mathf.Cos(angle)+Vector2.Perpendicular(facing)*Mathf.Sin(angle)).normalized;
            float chord=2*Mathf.Sin(angle*.5f)/curvature;
            return at+(facing+heading).normalized*chord+(heading-facing)*axles.Rear;
        }

        // A road change can take a tick or two to plan around. Brake on
        // the current heading, checking the ground swept on each tick.
        internal Vector2 BrakeForRoute(Routes nav,Vector2 at,Vector2 facing,ref float speed,float brake,out Vector2 heading,RoadUser driver)
        {
            speed=Mathf.Max(0,speed-brake*Skirmish.Step);
            var candidate=Roll(AxleLayout.Truck,at,facing,speed*Skirmish.Step,0,out heading,out _);
            if (nav.OpenSegment(at,candidate,Travel.Wheel) && nav.WreckStep(driver,at,facing,candidate,heading)) return candidate;
            speed=0;
            heading=facing;
            return at;
        }

        // A short reverse straight onto a bay, or back out along a narrow
        // approach. In open ground take the wide turn on a long return leg.
        static bool BackIn(Routes nav,Vector2 at,Vector2 facing,float bend,float distance,float radius,bool yielding,bool continuing=false)
        {
            float angle=Mathf.Abs(bend);
            bool preferReverse=yielding || distance<radius*2.2f;
            if (continuing && preferReverse) return angle>110;
            if (angle<(distance>radius ? 135 : 160)) return false;
            if (preferReverse || continuing && angle>160) return true;
            // Keep backing out while the turn that forced reverse is still blocked.
            var across=Vector2.Perpendicular(facing)*(bend>0 ? 2*radius : -2*radius);
            return !nav.OpenSegment(at,at+across,Travel.Wheel);
        }

        internal Result Step(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,
            Vector2 next,bool final,bool yielding,in AxleLayout axles,float cruise,float pace,float brake,out float yaw,bool bayRoute=false)
        {
            yaw=0;
            if (parking) { parking=false; blocks=0; }
            bool dock=bayRoute && final;
            bool changed=!legEnd.Equals(next);
            if (!dock || changed) docking=Dock.None;
            if (dock && docking==Dock.In && speed==0 && Rack!=0)
            {
                Rack=Mathf.MoveTowards(Rack,0,RackRate*Skirmish.Step);
                return Result.Held;
            }
            if (dock && !yielding && docking!=Dock.In)
            {
                if (pace<=0) { speed=0; return Result.Held; }
                return LineUp(nav,driver,ref at,ref facing,ref speed,next,axles,pace,brake,out yaw);
            }
            float radius=axles.Radius;
            var to=next-at;
            float distance=to.magnitude;
            float bend=Vector2.SignedAngle(facing,to), abs=Mathf.Abs(bend);
            // Is the target inside the minimum turning circle? Back up to
            // open the angle, then brake to a stop before changing gear.
            float lateral=Vector2.Dot(to,Vector2.Perpendicular(facing));
            float along=Vector2.Dot(facing,to);
            float curvatureDenominator=to.sqrMagnitude+2*axles.Rear*along;
            float room=curvatureDenominator-2*radius*Mathf.Abs(lateral);
            bool reverse=Reversing, tail=backingToGoal;
            // A bypass can start behind a stopped vehicle. Its old minimum
            // stroke is no longer possible with someone blocking that end.
            bool blockedEnd=pace<=0 && speed<.05f && !dock && (Reversing ? along>0 : along<0);
            if (blockedEnd && Reversing) reverse=false;
            else if (blockedEnd || changed || rolled>=stroke)
            {
                if (!Reversing || changed)
                {
                    // A diagonal reverse into a bay must fit the rear axle's
                    // circle. Otherwise back away first to line up the nose.
                    tail=blockedEnd && abs>=160 || (room>=0 || abs>=160 || yielding) &&
                        BackIn(nav,at,facing,bend,distance,radius,yielding);
                    reverse=blockedEnd || tail || room<-.08f*radius*radius && abs>25;
                }
                else if (tail) reverse=BackIn(nav,at,facing,bend,distance,radius,yielding,continuing:true);
                else reverse=abs>20 && (abs>75 || room<.2f*radius*radius) && rolled<radius*1.5f;
            }
            // Give a tight turn enough travel to take out half the
            // remaining angle before reconsidering the gear.
            float correction=bayRoute && !final && !yielding && abs>75
                ? radius*Mathf.Min(1,abs*Mathf.Deg2Rad*.5f) : 0;
            // A replacement stop needs its own turn, even in the same gear.
            bool shift=reverse!=Reversing;
            if (changed && !shift)
            {
                legEnd=next;
                Shift(reverse);
                backingToGoal=tail;
            }
            if (pace<=0)
            {
                speed=0;
                if (!shift) return Result.Held;
            }
            bool approach=!Reversing || backingToGoal;
            float limit;
            if (Reversing)
            {
                // A straight pull-back down a clear lane has room to
                // build speed. Keep tight manoeuvres at parking pace.
                limit=(backingToGoal && (!final || yielding) ? Mathf.Lerp(2.4f,3.6f,Mathf.InverseLerp(radius*.5f,radius,distance)) : 2.4f)*pace;
                if (backingToGoal) limit=Routes.StopSpeed(distance-.025f,brake,limit);
            }
            else
            {
                float lockSpeed=Mathf.Sqrt(CornerAcceleration*radius);
                limit=Mathf.Lerp(cruise,Mathf.Min(cruise,lockSpeed),Mathf.InverseLerp(6,38,abs));
            }
            // Look one braking distance around a tight corner. Brake
            // along the bend before the next section of road goes blind.
            // A reverse correction at the destination can run out of
            // room too. Leave passing manoeuvres to the traffic controller.
            bool backingClear=final && reverse && !approach && rolled>0 && !yielding;
            if (backingClear || correction>0 && !reverse && !Reversing && distance>radius)
            {
                float look=(backingClear ? .12f : .45f)+speed*speed/(2*brake)+speed*Skirmish.Step;
                if (backingClear) look=-look;
                var ahead=Arc(axles,at,facing,look,Mathf.Sign(bend*look)/radius,out _,out _);
                if (!nav.OpenSegment(at,ahead,Travel.Wheel) || !nav.OpenSegment(ahead,next,Travel.Wheel))
                {
                    limit=0;
                    if (speed<.05f)
                    {
                        speed=0;
                        Shift(!backingClear,backingClear ? 1.8f : correction);
                        return Result.Held;
                    }
                }
            }
            if (shift) limit=0;
            float nextSpeed=RoadUser.ChangeSpeed(speed,limit,Thrust(driver),pace<.6f ? VehicleLibrary.EmergencyBrake : shift ? 2*brake : brake);
            speed=driver!=null ? driver.CheckSpeed(speed,nextSpeed,brake) : nextSpeed;
            // Brake in the old gear. Traffic can check the other end only
            // after it sees the new gear on the next tick.
            if (shift && speed==0)
            {
                legEnd=next;
                bool direct=tail && reverse;
                Shift(reverse,direct ? 0 : Mathf.Max(reverse ? 0 : 1.2f,correction));
                backingToGoal=direct;
                return Result.Held;
            }
            float travel=speed*Skirmish.Step;
            if (approach && !shift) travel=Mathf.Min(travel,distance);
            // Follow the direction of the body centre, which leads the
            // rear axle into the bend. Brake in lane for a gear change.
            float lockAngle;
            if (shift) lockAngle=0;
            else if (!approach) lockAngle=-Mathf.Sign(bend)*axles.MaxRack;
            // With the bay just behind the bogie, chasing tiny offsets on
            // full lock kicks the cab out. Unwind, then trim the last metre.
            else if (dock && backingToGoal && distance>axles.Rear && distance<3*axles.Rear) lockAngle=0;
            else if (backingToGoal && distance>2*axles.Rear)
                lockAngle=Mathf.Atan2(2*axles.Wheelbase*lateral,curvatureDenominator)*Mathf.Rad2Deg;
            else
            {
                float aim=backingToGoal ? Vector2.SignedAngle(-facing,to) : bend;
                lockAngle=Mathf.Abs(aim)>=90 ? Mathf.Sign(aim)*axles.MaxRack :
                    Mathf.Atan(Mathf.Tan(aim*Mathf.Deg2Rad)*axles.Wheelbase/
                        (axles.Rear+(Reversing ? -.5f : .5f)*travel))*Mathf.Rad2Deg;
            }
            // A wall forced a change of direction. With the target ahead,
            // unwind opposite lock before rolling back into the same corner.
            if (blocks>0 && along>0 && Rack*lockAngle<0)
            {
                Rack=Mathf.MoveTowards(Rack,lockAngle,RackRate*Skirmish.Step);
                speed=0;
                return Result.Held;
            }
            var candidate=Roll(axles,at,facing,travel,lockAngle,out var heading,out var turn);
            if (!nav.WreckStep(driver,at,facing,candidate,heading,out bool delivery))
            {
                speed=0;
                // Wait for WatchRoad to route around a delivery. Repeated
                // reverse strokes would keep resetting the queue clock.
                if (delivery && !Reversing && along>0) return Result.Held;
                // The cab can be clear on the planned centre line while
                // its tail swings into a wreck. Make room on the free end
                // before trying that arc again, just as at a solid wall.
                ++blocks;
                Shift(!Reversing,Mathf.Max(1.8f,correction));
                return Result.Held;
            }
            bool clear=nav.OpenSegment(at,candidate,Travel.Wheel) && ClearLeg(nav,candidate,next);
            if (!clear)
            {
                speed=0;
                if (!nav.OpenSegment(at,next,Travel.Wheel) || ++blocks>3)
                {
                    this=default;
                    return Result.Blocked;
                }
                // Commit to the opposite stroke, even if the goal is far
                // ahead. Otherwise the driver changes straight back at the wall.
                Shift(!Reversing,Mathf.Max(1.8f,correction));
                // If the reverse arc fits, follow the clear leg on the first refusal.
                // Full lock can lose the same corner on every corrective stroke.
                if (Reversing && abs>=160 && !dock && (room>=0 || driver is { Still:>=40 })) backingToGoal=true;
                return Result.Held;
            }
            if (travel>0) blocks=0;
            at=candidate;
            facing=heading;
            yaw=turn;
            rolled+=travel;
            return Result.Rolled;
        }

        // Reserve the turning circle, the rear-axle offset and the corner
        // overhang on both locks, plus the final straight reverse stroke.
        internal static Routes.Strip DockSweep(Vector2 bay,Vector2 turn)
        {
            var half=Routes.WreckSize(Role.Hauler);
            float swing=TruckRadius+AxleLayout.Truck.Rear+half.magnitude;
            var axis=(turn-bay).normalized;
            return new Routes.Strip(bay-axis*half.x,turn+axis*swing,swing);
        }

        enum Dock { None, Out, Across, Straighten, In }
        Dock docking;
        internal bool LiningUp => docking is Dock.Out or Dock.Across or Dock.Straighten;
        float hand,outer,inner;

        // A rolling pull-up and a reverse bend meet at the gear change.
        // Their rear-axle circles touch there, two radii apart. The second
        // centre lies one radius off the straight line out of the bay.
        internal bool PullUp(Routes nav,RoadUser driver,Vector2 at,Vector2 facing,float speed,Vector2 approach,Vector2 goal,float brake)
        {
            float approach2=(approach-at).sqrMagnitude;
            if (approach2>25) return false;
            #if UNITY_EDITOR
            var entryFacing=facing;
            var entrySpeed=speed;
            var entryRack=Rack;
            #endif
            bool Refused([System.Runtime.CompilerServices.CallerLineNumber]int line=0)
            {
                #if UNITY_EDITOR
                string nearby="";
                foreach (var body in nav.Traffic)
                    if (body!=driver && (body.At-at).sqrMagnitude<14*14)
                        nearby+=$" {body.At} moving={body.Moving} side={body.Side} facing={body.Facing} half={body.Half}";
                Debug.Log($"DOCK veto {line} at={at} heading={entryFacing} speed={entrySpeed:F3} rack={entryRack:F3} approach={approach} goal={goal} side={driver.Side} nearby={nearby}");
                #endif
                return false;
            }
            if (Reversing || driver.YieldingTo!=null || driver.Pace<1 || speed>5.5f) return Refused();
            var axis=(approach-goal).normalized;
            // A truck stopped inside the receiving lane can line up here. Driving
            // out to the approach first would require a second three-point turn.
            if (speed<1) return speed==0 && Vector2.Dot(at-goal,axis)>=driver.HalfLength &&
                Battlefield.DistanceToLine(at,goal,approach)<RoadUser.HalfWidth &&
                nav.Cruise(at,goal,Travel.Wheel,true) && nav.ParkedClear(at,goal,Travel.Wheel,driver);
            // When already facing out, roll through the approach point
            // and straighten without an extra stop before changing gear.
            float alignment=Vector2.Dot(facing,axis);
            bool facingOut=alignment>.15f;
            if (facingOut ? alignment<.65f || approach2>2 :
                (goal-at).sqrMagnitude<SupplyRun.ApproachDistance*SupplyRun.ApproachDistance) return Refused();
            // A truck continuing past us to the far face also leaves room to
            // turn away. Check its current leg as well as its eventual bay.
            var across=Vector2.Perpendicular(axis);
            float away=0;
            foreach (var other in nav.Traffic)
            {
                var delta=other.At-at;
                if (other==driver || delta.sqrMagnitude>=14*14) continue;
                if (facingOut || other.Side!=driver.Side) return Refused();
                if (!other.Moving)
                {
                    // A queue already passed need not force a three-point turn.
                    // On this hand the cab swings away and the reverse arc ends
                    // tangent to the bay. Reserve the full turning half-diagonal
                    // beyond the nearer edge of those two parallel lanes.
                    float sign=Mathf.Sign(Vector2.SignedAngle(facing,axis));
                    if (alignment>=0 || Vector2.Dot(delta,axis)<=0 || away*sign<0 ||
                        Rack*sign < -RackRate*Skirmish.Step) return Refused();
                    var outside=across*sign;
                    float reach=other.Half.x*Mathf.Abs(Vector2.Dot(other.Facing,outside))+
                        other.Half.y*Mathf.Abs(Vector2.Dot(other.Facing,axis));
                    float clearance=Mathf.Min(Vector2.Dot(delta,outside),Vector2.Dot(other.At-goal,outside));
                    if (clearance<=reach+driver.Half.magnitude+.5f) return Refused();
                    away=sign;
                    continue;
                }
                if (Vector2.Dot(other.TravelAxis,axis)>-.5f ||
                    other.DeliveryBay is not Vector2 adjacent || Vector2.Dot(adjacent-goal,axis)>1) return Refused();
                float lateral=Vector2.Dot(adjacent-goal,across);
                if (Mathf.Abs(lateral)<6 || away*lateral<0 || lateral*Vector2.Dot(other.At-at,across)<=0 ||
                    lateral*Vector2.Dot(other.Target-goal,across)<=0) return Refused();
                away=lateral;
            }
            float side=Mathf.Sign(away!=0 ? away : Vector2.SignedAngle(facing,facingOut ? at-goal : axis));

            var axles=AxleLayout.Truck;
            float radius=axles.Radius;
            var normal=across*side;
            // Roll a copy through the steering transition. At this distance
            // a small error in the first bend becomes a visible cab swing
            // as the rear reaches the bay.
            var preview=this;
            var start=at;
            float lead=0, thrust=Thrust(driver), target=side*axles.MaxRack;
            while (Mathf.Abs(preview.Rack-target)>.01f)
            {
                speed=RoadUser.ChangeSpeed(speed,3,thrust,brake);
                float step=speed*Skirmish.Step;
                start=preview.Roll(axles,start,facing,step,target,out facing,out _);
                lead+=step;
            }
            var first=start-facing*axles.Rear+Vector2.Perpendicular(facing)*(radius*side);
            if (facingOut)
            {
                float correction=Tangent(first-goal,Vector2.Perpendicular(facing)*side,radius);
                if (correction<.15f || correction>1.2f) return Refused();
                float lengthOut=correction*Mathf.Sqrt(radius*radius+axles.Rear*axles.Rear);
                var stop=Arc(axles,start,facing,lengthOut,side/radius,out _,out _);
                if (!nav.Cruise(at,stop,Travel.Wheel,true) || !nav.Cruise(stop,goal,Travel.Wheel,true)) return Refused();
                legEnd=goal;
                hand=side;
                docking=Dock.Straighten;
                Shift(false,lengthOut+lead);
                return true;
            }
            var offset=first-goal+normal*radius;
            float cross=Vector2.Dot(offset,normal);
            float square=4*radius*radius-cross*cross;
            if (square<=0) return Refused();
            float run=Vector2.Dot(offset,axis)-Mathf.Sqrt(square);
            if (run<1.5f || run>9) return Refused();
            var second=goal+axis*run-normal*radius;
            var tangent=Vector2.Perpendicular(second-first)*(side/(2*radius));
            float pull=side*Vector2.SignedAngle(facing,tangent);
            float back=side*Vector2.SignedAngle(tangent,axis);
            if (pull<25 || back<10 || pull>135 || back>120) return Refused();
            var shift=(first+second)*.5f+tangent*axles.Rear;
            var straight=goal+axis*(run+axles.Rear);
            var mid=(facing+tangent).normalized;
            var outMid=first-Vector2.Perpendicular(mid)*(side*radius)+mid*axles.Rear;
            mid=(tangent+axis).normalized;
            var inMid=second+Vector2.Perpendicular(mid)*(side*radius)+mid*axles.Rear;
            if (!nav.Cruise(at,outMid,Travel.Wheel,true) || !nav.Cruise(outMid,shift,Travel.Wheel,true) ||
                !nav.Cruise(shift,inMid,Travel.Wheel,true) || !nav.Cruise(inMid,straight,Travel.Wheel,true) ||
                !nav.Cruise(straight,goal,Travel.Wheel,true)) return Refused();

            legEnd=goal;
            hand=side;
            float length=Mathf.Sqrt(radius*radius+axles.Rear*axles.Rear)*Mathf.Deg2Rad;
            #if UNITY_EDITOR
            Debug.Log($"DOCK rolling at={at} approach={approach} goal={goal} run={run:F3} pull={pull:F2}, back={back:F2}");
            #endif
            docking=Dock.Across;
            outer=back*length;
            Shift(false,pull*length+lead);
            return true;
        }

        static float Tangent(Vector2 offset,Vector2 normal,float radius) =>
            Mathf.Acos(Mathf.Min(1,radius/offset.magnitude))-Vector2.Angle(offset,normal)*Mathf.Deg2Rad;

        // A rolling approach enters on the forward stroke. In a tight yard
        // the truck instead comes to rest and lines up in the space available.
        Result LineUp(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,
            Vector2 goal,in AxleLayout axles,float pace,float brake,out float yaw)
        {
            yaw=0;
            if (docking==Dock.None)
            {
                #if UNITY_EDITOR
                Debug.Log($"DOCK stopped at={at} heading={facing} speed={speed:F3} goal={goal}");
                #endif
                legEnd=goal;
                bool wasReversing=Reversing;
                var rear=at-facing*axles.Rear;
                float angle=Vector2.SignedAngle(facing,rear-goal)*Mathf.Deg2Rad;
                // For a near half-turn either hand works. Swing the cab
                // away from a neighbouring bay or a truck on the shoulder.
                bool leadForward=false;
                if (Mathf.Abs(angle)>Mathf.PI*.75f)
                {
                    float nearest=4*axles.Radius*axles.Radius;
                    var across=Vector2.Perpendicular((goal-at).normalized);
                    float neighbour=0;
                    foreach (var other in nav.Traffic)
                    {
                        var offset=other.At-at;
                        float side=Vector2.Dot(across,offset);
                        if (other==driver || offset.sqrMagnitude>=nearest || Mathf.Abs(side)<RoadUser.HalfWidth ||
                            Vector2.Dot(offset,goal-at)>(goal-at).sqrMagnitude*.5f) continue;
                        nearest=offset.sqrMagnitude;
                        neighbour=side;
                    }
                    leadForward=neighbour!=0;
                    if (angle*neighbour>0) angle-=Mathf.Sign(angle)*2*Mathf.PI;
                }
                hand=Mathf.Sign(angle);
                float radius=Mathf.Sqrt(axles.Radius*axles.Radius+axles.Rear*axles.Rear);
                if (Mathf.Abs(angle)<Mathf.Deg2Rad)
                {
                    docking=Dock.In;
                    Shift(true);
                    backingToGoal=true;
                    speed=0;
                    return Result.Held;
                }
                if (Mathf.Abs(angle)<Mathf.PI/3)
                {
                    // Already facing out: pull forward only until the bay
                    // lies on the tangent behind the rear axle.
                    var normal=Vector2.Perpendicular(facing)*hand;
                    var offset=rear+normal*axles.Radius-goal;
                    float correction=Tangent(offset,normal,axles.Radius);
                    docking=Dock.Straighten;
                    Shift(false,Mathf.Abs(correction)*radius);
                }
                else
                {
                    // Opposing chords cancel, returning the rear axle
                    // to the same spot facing down the receiving lane.
                    inner=2*Mathf.Asin(.5f*Mathf.Sin(Mathf.Abs(angle)*.5f))*radius;
                    outer=(Mathf.Abs(angle)*radius-inner)*.5f;
                    docking=Dock.Out;
                    Shift(!leadForward,outer);
                }
                speed=0;
                if (wasReversing!=Reversing) return Result.Held;
            }
            float left=stroke-rolled;
            float target=hand*(Reversing ? -axles.MaxRack : axles.MaxRack);
            bool blending=docking==Dock.Straighten && Reversing;
            float limit=blending ? 2.4f*pace : Routes.StopSpeed(left,brake,3*pace);
            // A body may still report its last fraction of travel on the
            // shift tick. Don't start the next stroke with opposite lock.
            if (rolled==0 && Mathf.Abs(target-Rack)>RackRate*Skirmish.Step && speed<1)
            {
                speed=0;
                Rack=Mathf.MoveTowards(Rack,target,RackRate*Skirmish.Step);
                return Result.Held;
            }
            float next=RoadUser.ChangeSpeed(speed,limit,Thrust(driver),brake);
            speed=driver.CheckSpeed(speed,next,brake);
            float travel=blending ? speed*Skirmish.Step : Mathf.Min(speed*Skirmish.Step,left);
            var candidate=Roll(axles,at,facing,travel,target,out var heading,out float turn);
            if (!nav.WreckStep(driver,at,facing,candidate,heading))
            {
                speed=0;
                docking=Dock.None;
                return Result.Held;
            }
            if (!nav.OpenSegment(at,candidate,Travel.Wheel))
            {
                speed=0;
                docking=Dock.None;
                return Result.Blocked;
            }
            at=candidate;
            facing=heading;
            yaw=turn;
            rolled+=travel;
            // Unwind the rack while rolling onto the straight.
            if (rolled+(blending ? .5f*speed*axles.MaxRack/RackRate : 0)>=stroke)
            {
                if (!blending) speed=0;
                docking++;
                if (docking==Dock.In)
                {
                    Shift(true);
                    backingToGoal=true;
                }
                else Shift(!Reversing,docking==Dock.Across ? inner : outer);
            }
            return Result.Rolled;
        }

        // An explicit arrival bearing can require several short strokes.
        internal bool Park(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,Vector2 face,
            in AxleLayout axles,float brake,out float yaw)
        {
            yaw=0;
            float aim=Vector2.SignedAngle(facing,face), abs=Mathf.Abs(aim);
            if (abs<1 || blocks>3)
            {
                speed=0;
                this=default;
                return false;
            }
            float radius=Mathf.Sqrt(axles.Radius*axles.Radius+axles.Rear*axles.Rear);
            if (!parking)
            {
                // Pair equal forward and reverse arcs so the cab finishes
                // near the ordered point even though it leads the rear axle.
                this=default;
                parking=true;
                stroke=radius*abs*Mathf.Deg2Rad/(2*Mathf.Ceil(abs/90));
            }
            float left=Mathf.Min(stroke-rolled,abs*Mathf.Deg2Rad*radius);
            float limit=Routes.StopSpeed(left,brake,1.9f);
            float target=Mathf.Sign(aim)*(Reversing ? -axles.MaxRack : axles.MaxRack);
            if (Mathf.Abs(target-Rack)>RackRate*Skirmish.Step) limit=0;
            speed=RoadUser.ChangeSpeed(speed,limit,Acceleration,brake);
            float travel=Mathf.Min(speed*Skirmish.Step,left);
            var candidate=Roll(axles,at,facing,travel,target,out var heading,out var turn);
            if (!nav.OpenSegment(at,candidate,Travel.Wheel) || !nav.WreckStep(driver,at,facing,candidate,heading))
            {
                speed=0;
                ++blocks;
                Shift(!Reversing,stroke);
                return true;
            }
            at=candidate;
            facing=heading;
            yaw=turn;
            rolled+=travel;
            if (rolled>=stroke)
            {
                speed=0;
                blocks=0;
                Shift(!Reversing,stroke);
            }
            return true;
        }
    }
}
