using UnityEngine;

namespace Siltline
{
    // Metres from the model origin to its front axle and fixed bogie.
    // The art check verifies the baked wheel pivots against the simulation.
    public readonly struct AxleLayout
    {
        public readonly float Rear, Wheelbase, HalfTrack, Radius, MaxRack;
        internal readonly float LockSpeed, SweepRadius;
        internal static AxleLayout Truck => VehicleLibrary.Truck;

        internal AxleLayout(float front,float rear,float halfTrack)
        {
            Rear=rear;
            Wheelbase=front+rear;
            HalfTrack=halfTrack;
            // At 45 degrees of inside wheel lock, its radius to the fixed
            // axle line is one wheelbase. The rack angle is at the centre.
            Radius=Wheelbase+halfTrack;
            MaxRack=BattleMath.Atan(Wheelbase/Radius)*Mathf.Rad2Deg;
            LockSpeed=Mathf.Sqrt(VehicleLibrary.CornerAcceleration*Radius);
            SweepRadius=Mathf.Sqrt(Radius*Radius+Rear*Rear);
        }

        internal static AxleLayout For(Profile model) => model.Human ? default :
            VehicleLibrary.For(model,Faction.Union).Axles;
    }

    // Wheeled vehicles share one motor. Speed is unsigned, the gear determines
    // travel, and the steering rack can only change heading as the tyres roll.
    [LanState]
    internal struct WheelSteer
    {
        const float CornerAcceleration=VehicleLibrary.CornerAcceleration;
        // The pace at which he backs round a bend, m/s.
        internal const float BendBack=2.6f;
        static float Thrust(RoadUser driver,float speed) => driver?.PullAt(speed) ?? VehicleLibrary.For("Hauler").Pull(speed:speed);

        internal const float RackRate=VehicleLibrary.RackRate;
        internal float Rack { get; private set; }
        internal static float TruckRadius => AxleLayout.Truck.Radius;
        internal enum Result { Rolled, Held, Blocked, There }
        internal bool Reversing { get; private set; }
        internal bool BackingForTurn => Reversing && !backingToGoal && rolled<stroke;
        bool backingToGoal, parking;
        Vector2 legEnd;
        float rolled, stroke;
        int blocks;
        Vector2 checkedEnd, checkedAxis;
        float checkedLength;
        int checkedRevision;

        internal readonly void State(ref Skirmish.LanHash h)
        {
            h.Add(Rack); h.Add(Reversing); h.Add(backingToGoal); h.Add(parking); h.Exact(legEnd);
            h.Add(rolled); h.Add(stroke); h.Add(blocks);
            h.Exact(checkedEnd); h.Exact(checkedAxis); h.Add(checkedLength); h.Add(checkedRevision);
            h.Add((int)docking); h.Add(hand); h.Add(outer); h.Add(inner);
        }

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
        internal bool CanSkip(Routes nav,Vector2 at,Vector2 facing,Vector2 bend,Vector2 next,float half,RoadUser driver)
        {
            const float lead=.75f;
            bool reached=(at-bend).sqrMagnitude<lead*lead;
            // Once inside the destination cell, steering via its centre can
            // turn us back on every replan. No new trench is crossed here, nor
            // from beside one, nor beside a bend whose own next stretch crosses one.
            bool crossing=(int)at.x==(int)next.x && (int)at.y==(int)next.y || nav.InTrench(at) ||
                reached && !nav.OpenSegment(bend,next,Travel.Wheel,avoidTrench:true);
            // A hand's breadth off the bend the hull decides, not the grid. Nobody turns round for that.
            if (!nav.OpenSegment(at,next,Travel.Wheel,avoidTrench:!crossing) &&
                ((at-bend).sqrMagnitude>.09f || nav.Pinch(at,next,half+.05f)!=null)) return false;
            // Nor a shortcut that shaves something the bend keeps clear of.
            if ((at-bend).sqrMagnitude>.09f && nav.Pinch(at,next,half+.05f,.75f)!=null &&
                nav.Pinch(at,bend,half+.05f,.75f)==null && nav.Pinch(bend,next,half+.05f)==null) return false;
            if (reached) return nav.ParkedClear(at,next,Travel.Wheel,driver);
            // The centre can see the next leg before the cab clears the inside corner.
            if (!Reversing && driver!=null)
            {
                var start=Toward(driver.Axles,at,facing,next,lead,out var turned);
                if (nav.SweepsWall(at,facing,start,turned,driver.Half,driver.Tracked)) return false;
            }
            var ahead=at+facing*(Reversing ? -lead : lead);
            return nav.OpenSegment(at,ahead,Travel.Wheel,true) &&
                nav.OpenSegment(ahead,next,Travel.Wheel,true) && nav.ParkedClear(at,next,Travel.Wheel,driver,via:ahead);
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
                max=BattleMath.Atan(CornerAcceleration*axles.Wheelbase/(speed*speed))*Mathf.Rad2Deg;
            Rack=Mathf.MoveTowards(Rack,Mathf.Clamp(target,-max,max),RackRate*Skirmish.Step);
            float curvature=BattleMath.Tan(Rack*Mathf.Deg2Rad)/axles.Wheelbase;
            return Arc(axles,at,facing,Reversing ? -travel : travel,curvature,out heading,out yaw);
        }

        internal static Vector2 Arc(in AxleLayout axles,Vector2 at,Vector2 facing,float travel,float curvature,
            out Vector2 heading,out float yaw)
        {
            float offset=axles.Rear*curvature;
            float distance=travel/Mathf.Sqrt(1+offset*offset);
            float angle=distance*curvature;
            yaw=angle*Mathf.Rad2Deg;
            if (angle==0) { heading=facing; return at+facing*distance; }
            heading=(facing*BattleMath.Cos(angle)+Vector2.Perpendicular(facing)*BattleMath.Sin(angle)).normalized;
            float chord=2*BattleMath.Sin(angle*.5f)/curvature;
            return at+(facing+heading).normalized*chord+(heading-facing)*axles.Rear;
        }

        // The way to a point in mind, one stretch at a time: as far round as the wheels go, on tracks first round and then on.
        internal static Vector2 Toward(in AxleLayout axles,Vector2 at,Vector2 facing,Vector2 point,float stretch,out Vector2 heading)
        {
            var to=point-at;
            float length=to.magnitude, along=Vector2.Dot(facing,to), across=Vector2.Dot(Vector2.Perpendicular(facing),to);
            stretch=Mathf.Min(stretch,length);
            if (axles.Wheelbase==0)
            {
                float bend=BattleMath.Atan2(across,along)*Mathf.Rad2Deg;
                heading=Mathf.Abs(bend)>10 ? Person.Rotate(facing,Mathf.Sign(bend)*10) : length>0 ? to/length : facing;
                return Mathf.Abs(bend)>10 ? at : at+heading*stretch;
            }
            float lockCurve=1/axles.Radius;
            float curve=along<=0 ? Mathf.Sign(across)*lockCurve :
                Mathf.Clamp(across/(along*(axles.Rear+.5f*stretch)),-lockCurve,lockCurve);
            return Arc(axles,at,facing,stretch,curve,out heading,out _);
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

        // Behind the driver, or inside the turning circle: getting onto it takes a change of gear.
        internal static bool OffLock(Vector2 at,Vector2 facing,Vector2 goal,in AxleLayout axles)
        {
            var to=goal-at;
            float along=Vector2.Dot(facing,to);
            return along<0 || to.sqrMagnitude+2*axles.Rear*along<2*axles.Radius*Mathf.Abs(Vector2.Dot(to,Vector2.Perpendicular(facing)));
        }

        internal Result Step(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,
            Vector2 next,bool final,bool yielding,in AxleLayout axles,float cruise,float pace,float brake,out float yaw,bool bayRoute=false,bool near=false,bool rear=false,bool digs=false)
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
            float bend=BattleMath.SignedAngle(facing,to), abs=Mathf.Abs(bend);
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
                    // An intermediate point marks a bend, not a parking spot.
                    // It may lie inside the turn while the exit is reachable.
                    bool rollThrough=!final && !bayRoute && !yielding && blocks==0 && abs<75;
                    reverse=blockedEnd || tail || !rollThrough && room<-.08f*radius*radius && abs>25;
                }
                else if (tail) reverse=BackIn(nav,at,facing,bend,distance,radius,yielding,continuing:true);
                else reverse=abs>20 && (abs>75 || room<.2f*radius*radius) && rolled<radius*1.5f;
            }
            // Going backwards he takes his road tail first. For a bend inside the turning circle he pulls ahead until the tail points past it.
            rear&=!blockedEnd && blocks==0;
            if (rear)
                reverse=tail=Reversing ? room>=-.08f*radius*radius || !final && abs>105 || abs>155 :
                    abs>160 || abs>105 && room>=(rolled>0 ? .2f*radius*radius : 0) || rolled>=radius*1.5f;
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
            // A person can step inside the stopping distance. Keep braking until
            // stopped or the next swept hull would actually touch him.
            if (pace<=0 && (driver?.HeldBy==null || speed<=VehicleLibrary.EmergencyBrake*Skirmish.Step))
            {
                speed=0;
                if (!shift) return Result.Held;
            }
            bool approach=!Reversing || backingToGoal;
            float limit;
            if (shift) limit=0;
            else if (Reversing)
            {
                // A straight pull-back down a clear lane has room to
                // build speed. Keep tight manoeuvres at parking pace.
                limit=(backingToGoal && (!final || yielding) ? Mathf.Lerp(2.4f,VehicleLibrary.WheelReverseSpeed,Mathf.InverseLerp(radius*.5f,radius,distance)) : 2.4f)*pace;
                if (backingToGoal) limit=Routes.StopSpeed(distance-.025f,brake,limit);
            }
            else limit=Mathf.Lerp(cruise,Mathf.Min(cruise,axles.LockSpeed),Mathf.InverseLerp(6,38,abs));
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
            float nextSpeed=RoadUser.ChangeSpeed(speed,limit,Thrust(driver,speed),pace<.6f ? VehicleLibrary.EmergencyBrake : shift ? 2*brake : brake);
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
            else if (!approach || rear && !Reversing) lockAngle=-Mathf.Sign(bend)*axles.MaxRack;
            // With the bay just behind the bogie, chasing tiny offsets on
            // full lock kicks the cab out. Unwind, then trim the last metre.
            else if (dock && backingToGoal && distance>axles.Rear && distance<3*axles.Rear) lockAngle=0;
            else if (backingToGoal && distance>2*axles.Rear)
                lockAngle=BattleMath.Atan2(2*axles.Wheelbase*lateral,curvatureDenominator)*Mathf.Rad2Deg;
            // Backing along a trench as he digs, his next stand is always a step away. Going backwards the axle leads, and chasing
            // that with the middle of the hull swings the tail wider each time. So the axle steers at a point on the same line, two
            // of its own distances off. It keeps to the line, but doesn't hit a place exactly.
            else if (backingToGoal && digs)
            {
                var mark=to/distance*(3*axles.Rear)+facing*axles.Rear;
                lockAngle=BattleMath.Atan2(2*axles.Wheelbase*Vector2.Dot(mark,Vector2.Perpendicular(facing)),mark.sqrMagnitude)*Mathf.Rad2Deg;
            }
            else
            {
                float aim=backingToGoal ? BattleMath.SignedAngle(-facing,to) : bend;
                lockAngle=Mathf.Abs(aim)>=90 ? Mathf.Sign(aim)*axles.MaxRack :
                    BattleMath.Atan(BattleMath.Tan(aim*Mathf.Deg2Rad)*axles.Wheelbase/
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
            if (!nav.WreckStep(driver,at,facing,ref candidate,heading,out bool delivery))
            {
                speed=0;
                // Wait for WatchRoad to route around a delivery. Repeated
                // reverse strokes would keep resetting the queue clock.
                // People step clear of a waiting hull.
                if (delivery && !Reversing && along>0 || driver is { Still:<60 } && driver.Catches(candidate,heading)) return Result.Held;
                if (approach && near && driver?.Behind is not { Wreck:true }) return Result.There;
                // The cab can be clear on the planned centre line while
                // its tail swings into a wreck. Make room on the free end
                // before trying that arc again, just as at a solid wall.
                ++blocks;
                Shift(!Reversing,Mathf.Max(1.8f,correction));
                return Result.Held;
            }
            float half=driver?.Half.y ?? 0;
            if (!ClearLeg(nav,candidate,next) && !nav.Fits(candidate,next,half))
            {
                speed=0;
                if (approach && near) return Result.There;
                if (!nav.Fits(at,next,half) || ++blocks>3)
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
            // Sawing to and fro on one metre gets him no farther.
            if (travel>0 && driver is not { Still:>0 }) blocks=0;
            at=candidate;
            facing=heading;
            yaw=turn;
            rolled+=travel;
            return Result.Rolled;
        }

        // One stroke of a planned turn, on a fixed lock and in one gear. The
        // rack starts for the following stroke early enough to share the bend.
        internal Result Stroke(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,
            TurnStroke now,TurnStroke? then,float left,in AxleLayout axles,float cruise,float pace,float brake,out float yaw)
        {
            yaw=0;
            parking=backingToGoal=false;
            docking=Dock.None;
            bool shift=now.Back!=Reversing;
            if (pace<=0) speed=0;
            if (shift && speed==0) { Shift(now.Back); return Result.Held; }
            if (pace<=0) return Result.Held;
            float lead=then is { } following && following.Back==now.Back
                ? .5f*speed*Mathf.Abs(TurnSearch.Rack(axles,following.Lock)-Rack)/RackRate : 0;
            float target=shift ? 0 : TurnSearch.Rack(axles,lead>0 && rolled+lead>=now.Length ? then.Value.Lock : now.Lock);
            if (speed<.3f && Mathf.Abs(target-Rack)>2*RackRate*Skirmish.Step)
            {
                speed=0;
                Rack=Mathf.MoveTowards(Rack,target,RackRate*Skirmish.Step);
                return Result.Held;
            }
            float limit=shift ? 0 : now.Lock!=0 ? now.Back ? BendBack : axles.LockSpeed : now.Back ? VehicleLibrary.WheelReverseSpeed : cruise;
            float next=RoadUser.ChangeSpeed(speed,Mathf.Min(Routes.StopSpeed(left,brake,limit),cruise)*pace,Thrust(driver,speed),
                pace<.6f ? VehicleLibrary.EmergencyBrake : shift ? 2*brake : brake);
            speed=driver!=null ? driver.CheckSpeed(speed,next,brake) : next;
            float travel=shift ? speed*Skirmish.Step : Mathf.Min(speed*Skirmish.Step,left);
            var candidate=Roll(axles,at,facing,travel,target,out var heading,out float turn);
            if (driver?.ClearStroke(nav,ref candidate,ref heading,ref turn)==false || !nav.WreckStep(driver,at,facing,ref candidate,heading))
            {
                speed=0;
                return Result.Blocked;
            }
            at=candidate;
            facing=heading;
            yaw=turn;
            if (!shift) rolled+=travel;
            return Result.Rolled;
        }

        // Strokes run on in the same gear without a stop between them.
        internal bool Finished(TurnStroke stroke)
        {
            if (Reversing!=stroke.Back || rolled<stroke.Length-.02f) return false;
            rolled-=stroke.Length;
            return true;
        }
        internal float Rolled => rolled;
        internal bool Boxed => blocks>0;
        // On the road, with no change of gear begun.
        internal bool Rolling => !Reversing && !parking && blocks==0 && rolled>=stroke && docking==Dock.None;
        internal void BeginTurn() { rolled=0; blocks=0; }

        // Over its own tracks, with the wheels set for the bend between two marks.
        internal void Follow(in AxleLayout axles,bool back,float bend,float length)
        {
            float rack=length>.1f ? Mathf.Clamp(BattleMath.Atan((back ? -bend : bend)*Mathf.Deg2Rad/length*axles.Wheelbase)*Mathf.Rad2Deg,-axles.MaxRack,axles.MaxRack) : Rack;
            rack=Mathf.MoveTowards(Rack,rack,RackRate*Skirmish.Step);
            this=default;
            Reversing=back;
            Rack=rack;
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
        internal bool PullUp(Routes nav,RoadUser driver,Vector2 at,Vector2 facing,float speed,Vector2 approach,Vector2 goal,in AxleLayout axles,float brake)
        {
            if (Reversing || driver.YieldingTo!=null || driver.Pace<1 || speed>5.5f) return false;
            float approach2=(approach-at).sqrMagnitude;
            if (approach2>25) return false;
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
                (goal-at).sqrMagnitude<BayApproach.Distance*BayApproach.Distance) return false;
            var room=DockSweep(goal,approach);
            var across=Vector2.Perpendicular(axis);
            float away=0;
            bool passedQueue=false;
            foreach (var other in nav.Traffic)
            {
                var delta=other.At-at;
                if (other==driver || delta.sqrMagnitude>=14*14) continue;
                if (facingOut || other.Alliance!=driver.Alliance) return false;
                if (!other.Moving)
                {
                    // The cab swings away and the reverse arc ends tangent to
                    // the bay. Measure clearance to the parked corner, not just
                    // its side, once the rear of the queue is behind us.
                    float sign=Mathf.Sign(BattleMath.SignedAngle(facing,axis));
                    if (alignment>=0 || Vector2.Dot(delta,axis)<=0 || away*sign<0 ||
                        Rack*sign < -RackRate*Skirmish.Step) return false;
                    var outside=across*sign;
                    float c=Mathf.Abs(Vector2.Dot(other.Facing,axis)), s=Mathf.Abs(Vector2.Dot(other.Facing,outside));
                    float behind=Mathf.Max(0,Vector2.Dot(delta,axis)-other.Half.x*c-other.Half.y*s);
                    float beside=Mathf.Min(Vector2.Dot(delta,outside),Vector2.Dot(other.At-goal,outside))-
                        other.Half.x*s-other.Half.y*c;
                    float berth=driver.Half.magnitude+.5f;
                    if (beside<=0 || behind*behind+beside*beside<=berth*berth) return false;
                    passedQueue=true;
                    away=sign;
                    continue;
                }
                // Whoever is not yet in the room for it waits outside. One already in it, on his way past us to the far face,
                // leaves the side away from him. Check his current leg as well as his eventual bay.
                if (!room.Touches(other.At,other.Facing,other.Half)) continue;
                if (Vector2.Dot(other.TravelAxis,axis)>-.5f ||
                    other.DeliveryBay is not Vector2 adjacent || Vector2.Dot(adjacent-goal,axis)>1) return false;
                float lateral=Vector2.Dot(adjacent-goal,across);
                if (Mathf.Abs(lateral)<6 || away*lateral<0 || lateral*Vector2.Dot(other.At-at,across)<=0 ||
                    lateral*Vector2.Dot(other.Target-goal,across)<=0) return false;
                away=lateral;
            }
            float side=Mathf.Sign(away!=0 ? away : BattleMath.SignedAngle(facing,facingOut ? at-goal : axis));

            float radius=axles.Radius;
            var normal=across*side;
            // Roll a copy through the steering transition. At this distance
            // a small error in the first bend becomes a visible cab swing
            // as the rear reaches the bay.
            var preview=this;
            var start=at;
            float lead=0, target=side*axles.MaxRack;
            while (Mathf.Abs(preview.Rack-target)>.01f)
            {
                speed=RoadUser.ChangeSpeed(speed,3,Thrust(driver,speed),brake);
                float step=speed*Skirmish.Step;
                start=preview.Roll(axles,start,facing,step,target,out facing,out _);
                lead+=step;
            }
            var first=start-facing*axles.Rear+Vector2.Perpendicular(facing)*(radius*side);
            if (facingOut)
            {
                float correction=Tangent(first-goal,Vector2.Perpendicular(facing)*side,radius);
                if (correction<.15f || correction>1.2f) return false;
                float lengthOut=correction*axles.SweepRadius;
                var stop=Arc(axles,start,facing,lengthOut,side/radius,out _,out _);
                if (!nav.Cruise(at,stop,Travel.Wheel,true) || !nav.Cruise(stop,goal,Travel.Wheel,true)) return false;
                legEnd=goal;
                hand=side;
                docking=Dock.Straighten;
                Shift(false,lengthOut+lead);
                return true;
            }
            var offset=first-goal+normal*radius;
            float cross=Vector2.Dot(offset,normal);
            float square=4*radius*radius-cross*cross;
            if (square<=0) return false;
            float run=Vector2.Dot(offset,axis)-Mathf.Sqrt(square);
            if (run<1.5f || run>9) return false;
            var second=goal+axis*run-normal*radius;
            // Only count longitudinal separation if the entire return circle
            // stays ahead of the entry point, including the rear-axle offset.
            float sweep=axles.SweepRadius;
            if (passedQueue && (Vector2.Dot(start-at,axis)>0 || Vector2.Dot(second-at,axis)+sweep>0)) return false;
            var tangent=Vector2.Perpendicular(second-first)*(side/(2*radius));
            float pull=side*BattleMath.SignedAngle(facing,tangent);
            float back=side*BattleMath.SignedAngle(tangent,axis);
            if (pull<25 || back<10 || pull>135 || back>120) return false;
            var shift=(first+second)*.5f+tangent*axles.Rear;
            var straight=goal+axis*(run+axles.Rear);
            var mid=(facing+tangent).normalized;
            var outMid=first-Vector2.Perpendicular(mid)*(side*radius)+mid*axles.Rear;
            mid=(tangent+axis).normalized;
            var inMid=second+Vector2.Perpendicular(mid)*(side*radius)+mid*axles.Rear;
            if (!nav.Cruise(at,outMid,Travel.Wheel,true) || !nav.Cruise(outMid,shift,Travel.Wheel,true) ||
                !nav.Cruise(shift,inMid,Travel.Wheel,true) || !nav.Cruise(inMid,straight,Travel.Wheel,true) ||
                !nav.Cruise(straight,goal,Travel.Wheel,true)) return false;

            legEnd=goal;
            hand=side;
            float length=sweep*Mathf.Deg2Rad;
            docking=Dock.Across;
            outer=back*length;
            Shift(false,pull*length+lead);
            return true;
        }

        static float Tangent(Vector2 offset,Vector2 normal,float radius) =>
            BattleMath.Acos(Mathf.Min(1,radius/offset.magnitude))-BattleMath.Angle(offset,normal)*Mathf.Deg2Rad;

        // Whether the way round to the line out of the bay is open, and the way back down it.
        bool RoomToPull(Routes nav,RoadUser driver,Vector2 at,Vector2 facing,Vector2 bay,float turn,in AxleLayout axles)
        {
            const int Parts=3;
            var last=at;
            for (int i=1;i<=Parts+1;i++)
            {
                var next=i>Parts ? bay : Arc(axles,at,facing,turn*axles.SweepRadius*i/Parts,hand/axles.Radius,out _,out _);
                if (!nav.Cruise(last,next,Travel.Wheel,true) || !nav.ParkedClear(last,next,Travel.Wheel,driver)) return false;
                last=next;
            }
            return true;
        }

        // A rolling approach enters on the forward stroke. In a tight yard
        // the truck instead comes to rest and lines up in the space available.
        Result LineUp(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,
            Vector2 goal,in AxleLayout axles,float pace,float brake,out float yaw)
        {
            yaw=0;
            if (docking==Dock.None)
            {
                legEnd=goal;
                bool wasReversing=Reversing;
                var rear=at-facing*axles.Rear;
                float angle=BattleMath.SignedAngle(facing,rear-goal)*Mathf.Deg2Rad;
                // For a near half-turn either hand works. Swing the cab
                // away from a neighbouring bay or a truck on the shoulder.
                bool leadForward=false;
                if (Mathf.Abs(angle)>Mathf.PI*.75f)
                {
                    float nearest=4*axles.Radius*axles.Radius;
                    var delta=goal-at;
                    var across=Vector2.Perpendicular(delta.normalized);
                    float halfway=delta.sqrMagnitude*.5f;
                    float neighbour=0;
                    foreach (var other in nav.Traffic)
                    {
                        if (other==driver) continue;
                        var offset=other.At-at;
                        float distance2=offset.sqrMagnitude;
                        if (distance2>=nearest) continue;
                        float side=Vector2.Dot(across,offset);
                        if (Mathf.Abs(side)<RoadUser.HalfWidth || Vector2.Dot(offset,delta)>halfway) continue;
                        nearest=distance2;
                        neighbour=side;
                    }
                    leadForward=neighbour!=0;
                    if (angle*neighbour>0) angle-=Mathf.Sign(angle)*2*Mathf.PI;
                }
                hand=Mathf.Sign(angle);
                float radius=axles.SweepRadius;
                if (Mathf.Abs(angle)<Mathf.Deg2Rad)
                {
                    docking=Dock.In;
                    Shift(true);
                    backingToGoal=true;
                    speed=0;
                    return Result.Held;
                }
                // Pull forward until the bay lies on the tangent behind the rear axle: one change of gear,
                // wherever there is room to come round.
                var normal=Vector2.Perpendicular(facing)*hand;
                var centre=rear+normal*axles.Radius-goal;
                float correction=Mathf.Abs(Tangent(centre,normal,axles.Radius));
                if (Mathf.Abs(angle)<Mathf.PI/3 || !leadForward && centre.sqrMagnitude>axles.Radius*axles.Radius && RoomToPull(nav,driver,at,facing,goal,correction,axles))
                {
                    docking=Dock.Straighten;
                    Shift(false,correction*radius);
                }
                else
                {
                    // Opposing chords cancel, returning the rear axle
                    // to the same spot facing down the receiving lane.
                    inner=2*BattleMath.Asin(.5f*BattleMath.Sin(Mathf.Abs(angle)*.5f))*radius;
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
            float next=RoadUser.ChangeSpeed(speed,limit,Thrust(driver,speed),brake);
            speed=driver.CheckSpeed(speed,next,brake);
            float travel=blending ? speed*Skirmish.Step : Mathf.Min(speed*Skirmish.Step,left);
            var candidate=Roll(axles,at,facing,travel,target,out var heading,out float turn);
            if (!nav.WreckStep(driver,at,facing,ref candidate,heading))
            {
                speed=0;
                docking=Dock.None;
                return Result.Held;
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

        // Pair equal forward and reverse arcs so the cab finishes
        // near the ordered point even though it leads the rear axle.
        void StartPark(float turn,float radius)
        {
            this=default;
            parking=true;
            stroke=radius*turn*Mathf.Deg2Rad/(2*Mathf.Ceil(turn/90));
        }

        // A parked vehicle stands in the way of this arc: he comes round on the other one. False once both are shut.
        internal bool ParkOtherWay(Vector2 facing,Vector2 face,in AxleLayout axles)
        {
            if (!parking) StartPark(Mathf.Abs(BattleMath.SignedAngle(facing,face)),axles.SweepRadius);
            if (++blocks>3) return false;
            Shift(!Reversing,stroke);
            return true;
        }

        // An explicit arrival bearing can require several short strokes.
        internal bool Park(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,Vector2 face,
            in AxleLayout axles,float brake,out float yaw)
        {
            yaw=0;
            float aim=BattleMath.SignedAngle(facing,face), abs=Mathf.Abs(aim);
            // Whoever stands that nearly right doesn't start his engine for it.
            if (abs<(parking ? 1 : 10) || blocks>3)
            {
                speed=0;
                this=default;
                return false;
            }
            float radius=axles.SweepRadius;
            if (!parking) StartPark(abs,radius);
            float left=Mathf.Min(stroke-rolled,abs*Mathf.Deg2Rad*radius);
            float limit=Routes.StopSpeed(left,brake,1.9f);
            float target=Mathf.Sign(aim)*(Reversing ? -axles.MaxRack : axles.MaxRack);
            if (Mathf.Abs(target-Rack)>RackRate*Skirmish.Step) limit=0;
            speed=RoadUser.ChangeSpeed(speed,limit,Thrust(driver,speed),brake);
            float travel=Mathf.Min(speed*Skirmish.Step,left);
            var candidate=Roll(axles,at,facing,travel,target,out var heading,out var turn);
            if (!nav.WreckStep(driver,at,facing,ref candidate,heading))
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

    // Length is in metres. Tracks turn on the spot instead of on a lock, and there it is in degrees.
    internal readonly struct TurnStroke
    {
        internal readonly float Length;
        internal readonly int Lock;
        internal readonly bool Back;
        internal TurnStroke(float length,int side,bool back) { Length=length; Lock=side; Back=back; }
    }

    // A turn worked out beforehand, one stroke after the other. The road goes on at the waypoint the last one lines up with.
    internal struct PlannedTurn
    {
        System.Collections.Generic.List<TurnStroke> strokes;
        int at;
        // No way out without people stepping clear.
        internal bool Hemmed { get; private set; }
        // Only solid things and the fallen stood in the way of it. Asked again from there, the answer stays the same.
        internal bool Walled { get; private set; }
        // The mark on his trail it begins at. None where it begins on the spot.
        [field: LanLocal("The driver copies it to his own mark in the tick the turn is worked out")]
        internal int From { get; private set; }
        // Worked out knowing who stays where he is.
        bool settled;
        internal readonly int Left => strokes==null ? 0 : strokes.Count-at;
        internal readonly bool Active => Left>0;
        internal readonly bool Settled => Active && settled;
        // It counted on somebody stepping clear who has not.
        internal readonly bool Held(RoadUser driver) => Active && !settled && driver.Crowded;
        internal readonly bool Last => at+1==strokes.Count;
        internal readonly TurnStroke Now => strokes[at];
        // He stands and works it out.
        internal bool Thinking { get; private set; }
        internal void Next() => ++at;
        internal void End() { strokes?.Clear(); at=0; Thinking=false; }
        // A step of it was refused. Where a wall stops the very first one he has to start from somewhere else. Somebody who
        // drives on only cost him time.
        internal void Stopped(Routes nav,RoadUser driver,float rolled)
        {
            Walled=at==0 && rolled<.1f && driver.Behind==null && nav.Hits(driver.Here,driver.Pointing,driver.Half+Vector2.one*.1f,tracked:driver.Tracked);
            if (driver.Behind is { Pending:true } && fails>0) --fails;
            End();
        }
        // How near its end the way had brought him, and the turns since then that brought him no nearer.
        float nearest;
        int fails;
        internal void Failed(bool sure=false) => fails=sure ? 3 : fails+1;
        internal void Afresh() { nearest=0; fails=0; }
        // The ways on that he couldn't get onto from anywhere since he set out. Four of those are enough.
        System.Collections.Generic.List<(Vector2 at,Vector2 axis)> shut;
        internal readonly bool Choice => shut is not { Count:>=4 };
        internal void SetOut(bool keepClosed=false) { Afresh(); if (!keepClosed) shut?.Clear(); ended=null; }
        // Where his road ended before. From the same spot he doesn't look for a nearer place twice.
        Vector2? ended;
        internal bool EndsAt(Vector2 at,float room)
        {
            if (ended is Vector2 before && (at-before).sqrMagnitude<room*room) return false;
            ended=at;
            return true;
        }
        internal readonly System.Collections.Generic.List<(Vector2 at,Vector2 axis)> Closed => shut;
        // The road he is on is one of them. It is closed to him where his hull sticks, or from a hull's length ahead when he
        // doesn't get onto it.
        internal System.Collections.Generic.List<(Vector2 at,Vector2 axis)> Shut(Routes nav,RoadUser driver)
        {
            shut ??= new(4);
            var (road,cursor)=driver.Way;
            if (!nav.Turns.Drives(nav,driver,driver.Here,road,cursor))
            {
                shut.Add(nav.Turns.Stuck);
                return shut;
            }
            var at=TurnSearch.Ahead(driver.Here,road,cursor,2*driver.HalfLength);
            var way=at-TurnSearch.Ahead(driver.Here,road,cursor,driver.HalfLength);
            shut.Add((at,way==Vector2.zero ? driver.Pointing : way.normalized));
            return shut;
        }
        // After three of those his hull doesn't fit through here.
        internal bool NoWay(float road)
        {
            if (nearest==0 || road<nearest-1) { Afresh(); nearest=road; }
            return fails>2;
        }

        internal readonly void State(ref Skirmish.LanHash h)
        {
            h.Add(Hemmed); h.Add(Walled); h.Add(Thinking); h.Add(settled); h.Add(nearest); h.Add(fails); h.Add(Left);
            for (int i=at;i<at+Left;i++) { h.Add(strokes[i].Length); h.Add(strokes[i].Lock); h.Add(strokes[i].Back); }
            if (shut!=null) foreach (var way in shut) { h.Add(way.at); h.Add(way.axis); }
            h.Point(ended);
        }

        // That waypoint, or -1 where there is no way round. No strokes: from here the road can simply be driven. The last one
        // may be left out: a bay has an approach of its own. People step clear of a turning hull. Those who have not after five
        // seconds may be unable to, so he keeps off them. Only where that leaves no way does the next try count on them again.
        internal int Plan(Routes nav,RoadUser driver,bool held,bool rolling,float road)
        {
            strokes ??= new(12);
            at=0;
            settled=driver.Still>=100;
            // However far he has backed up since, it has to take him past the place that stopped him. He goes no farther back than he
            // still has to go, and not at all on his last metres.
            float lost=Mathf.Max(0,road-nearest), behind=held && road>=2*driver.HalfLength ? road : 0;
            var search=nav.Turns;
            int lead=search.Plan(nav,driver,held,settled && !Hemmed,rolling,behind,lost,strokes);
            Thinking=lead==TurnSearch.Thinking;
            if (Thinking) return lead;
            From=search.From;
            Walled=search.Walled && lead<0;
            Hemmed=settled && !Hemmed && lead<0 && !Walled;
            return lead;
        }

        internal readonly bool Join(Routes nav,Person body,float rolled)
        {
            var (road,cursor)=body.Way;
            var point=body.Position;
            var heading=body.Facing;
            var axles=body.Axles;
            for (int i=at;i<strokes.Count;i++)
            {
                var stroke=strokes[i];
                float length=stroke.Length-(i==at ? rolled : 0);
                (point,heading)=TurnSearch.Advance(axles,body.Tracked,point,heading,stroke.Lock,stroke.Back,length);
            }
            bool Clear(Vector2 to) => !WheelSteer.OffLock(point,heading,to,axles) && nav.Cruise(point,to,avoidTrench:true,tracked:body.Tracked);
            if (Clear(road[cursor])) return true;
            // The far mark may be hidden round the wall at the end of this street. Join its approach instead.
            var join=Vector2.MoveTowards(body.Position,road[cursor],TurnSearch.LookAhead);
            if (join==road[cursor] || !Clear(join)) return false;
            road.Insert(cursor,join);
            return true;
        }

        // One tick of it on wheels. The last stroke rolls straight on along the road.
        internal WheelSteer.Result Roll(Routes nav,Person body,ref float speed,float cruise,float brake,out float yaw)
        {
            ref var wheels=ref body.wheels;
            var stroke=strokes[at];
            float left=stroke.Length-wheels.Rolled;
            int end=at+1;
            TurnStroke? then=end<strokes.Count ? strokes[end] : null;
            for (;end<strokes.Count && strokes[end].Back==stroke.Back;end++) left+=strokes[end].Length;
            if (end==strokes.Count) left=float.MaxValue;
            var result=wheels.Stroke(nav,body.Driver,ref body.Position,ref body.Facing,ref speed,stroke,then,left,body.Axles,cruise,body.Headway,brake,out yaw);
            if (result==WheelSteer.Result.Blocked) Stopped(nav,body.Driver,wheels.Rolled);
            else if (wheels.Finished(stroke)) ++at;
            return result;
        }
    }

    // A driver facing the wrong way, or boxed in by walls, works out the turn
    // before starting it: the quickest strokes on full lock or straight, in either
    // gear, to a place where the road ahead can simply be driven. Tracks go straight
    // or turn on the spot. The whole vehicle stays over open ground throughout.
    internal sealed class TurnSearch
    {
        // So much he looks at in a tick, and for hardly longer than a second. A metre driven in mind counts one, a line of sight two and
        // a new place three, about as long as each of them takes.
        const int Slice=2400, Slices=25, Metre=1, Sight=2, Place=3;
        const int Span=48, Headings=36, Quick=300, Limit=7200, Strokes=6;
        internal const int Marks=96, Thinking=-2;
        const float Margin=1.06f, ReverseCost=1.5f, ShiftCost=7, CrowdCost=4, DitchCost=5;
        // Backing up once and going forward again, in metres of open road, which cost half as much as those of a turn.
        internal const float ToAndFro=2*2*ShiftCost;
        struct Pose
        {
            public Vector2 At, Facing;
            public float Cost;
            // A finished turn has no key: it names the waypoint it leads to. A mark on the trail names its number.
            public int From, Key, Waypoint;
            public sbyte Lock;
            public bool Back, Tight;
        }
        const int Reach=10;
        internal const float LookAhead=18;
        readonly Pose[] poses=new Pose[Limit*(Strokes+1)+1+Marks];
        readonly float[] onward=new float[Reach];
        readonly int[] closed=new int[Span*Span*Headings];
        readonly System.Collections.Generic.List<(float score,int pose)> open=new(Limit*2);
        // What a stroke looks like from the driver's seat: on full lock to either side or straight, forward and back.
        readonly (Vector2 to,Vector2 heading)[] shapes=new (Vector2,Vector2)[Strokes];
        // Everybody who stands near him, and the size he keeps clear of them with.
        System.Collections.Generic.List<(Vector2 own,Routes.Strip hull,bool wreck)> parked=new(8);
        static readonly System.Collections.Generic.List<(Vector2 own,Routes.Strip hull,bool wreck)> nobody=new(0);
        System.Collections.Generic.IEnumerator<int> search;
        (RoadUser driver,Vector2 at,Vector2 facing,bool reversing,bool held,bool settled,int cursor,int count,Vector2 goal) question;
        int asked;
        int stamp;
        int Expanded;
        // Nobody who could still step clear or drive on refused him anything.
        internal bool Walled { get; private set; }
        internal int From { get; private set; }

        // The turn search and a change of road partway through it use the same arcs. A pivot is in degrees.
        internal static (Vector2,Vector2) Advance(in AxleLayout axles,bool tracked,Vector2 from,Vector2 facing,int side,bool back,float length)
        {
            if (tracked && side!=0) return (from,Person.Rotate(facing,side*length));
            var to=WheelSteer.Arc(axles,from,facing,back ? -length : length,side==0 ? 0 : side/(axles.Radius*Margin),out var heading,out _);
            return (to,heading);
        }

        internal static float Rack(in AxleLayout axles,int side) =>
            side*BattleMath.Atan(axles.Wheelbase/(axles.Radius*Margin))*Mathf.Rad2Deg;

        // The waypoint the last stroke lines up with, -1 where there is no way to turn round, or that he is still thinking: ask
        // again next tick. One driver at a time does.
        internal int Plan(Routes nav,RoadUser driver,bool held,bool settled,bool rolling,float behind,float lost,
            System.Collections.Generic.List<TurnStroke> strokes)
        {
            Expanded=0;
            var (route,cursor)=driver.Way;
            var now=(driver,driver.Here,driver.Pointing,driver.InReverse,held,settled,cursor,route.Count,route[route.Count-1]);
            if (search==null || question!=now)
            {
                if (search!=null && question.driver!=driver && asked>=nav.Tick-1) return Thinking;
                search=Search(nav,driver,held,settled,rolling,behind,lost,strokes);
                question=now;
            }
            asked=nav.Tick;
            search.MoveNext();
            nav.Charge(3*Expanded);
            int lead=search.Current;
            if (lead!=Thinking) search=null;
            return lead;
        }

        System.Collections.Generic.IEnumerator<int> Search(Routes nav,RoadUser driver,bool held,bool settled,bool rolling,float behind,
            float lost,System.Collections.Generic.List<TurnStroke> strokes)
        {
            var (at,facing,axles,reversing)=(driver.Here,driver.Pointing,driver.Axles,driver.InReverse);
            var (route,cursor)=driver.Way;
            int end=route.Count-(driver.Docks ? 1 : 0);
            Walled=true;
            strokes.Clear();
            parked.Clear();
            // Whoever has pulled over for him stays there until he is past. Planned through, he would nose up to him again and again.
            foreach (var other in nav.Traffic)
                if (other!=driver && (other.Wreck || !other.Moving || other.YieldingTo==driver && other.Speed<.05f) && (other.At-at).sqrMagnitude<32*32)
                    parked.Add((driver.Half,new Routes.Strip(other.At,other.Facing,other.Half),other.Wreck));
            foreach (var cab in nav.Deliveries)
                if ((cab.Position-at).sqrMagnitude<32*32)
                    parked.Add((driver.DeliveryClearance,new Routes.Strip(cab.Position,cab.Direction,Routes.WreckSize(Role.Hauler)),false));
            bool tracked=driver.Tracked;
            float sweep=tracked ? Person.PivotRoad : axles.SweepRadius*Margin;
            float notch=2*Mathf.PI/Headings*sweep, stride=tracked ? 1 : notch;
            // Every step has to leave its cell, slantwise too, or a straight line would end after a step or two.
            float grain=1.42f/stride;
            var origin=at-Vector2.one*(Span*.5f/grain);
            var aim=Ahead(at,route,cursor,LookAhead);
            int last=Mathf.Min(end,cursor+Reach)-1, count=0;
            onward[last-cursor]=0;
            for (int i=last-1;i>=cursor;i--) onward[i-cursor]=onward[i+1-cursor]+(route[i+1]-route[i]).magnitude;
            float here=(route[cursor]-at).magnitude+onward[0], beyond=Mathf.Max(0,here-LookAhead);
            // The whole outline has to clear the walls, not just the middle.
            var room=driver.Half+Vector2.one*.1f;
            bool dug=nav.InTrench(at);
            for (int i=0;i<shapes.Length;i++) shapes[i]=Stroke(Vector2.zero,Vector2.right,i%3-1,i>2,1);
            (Vector2,Vector2) Stroke(Vector2 from,Vector2 facing,int side,bool back,float share) =>
                Advance(axles,tracked,from,facing,side,back,tracked && side!=0 ? share*360/Headings : stride*share);
            // Every stroke on full lock turns him one heading on.
            int Key(Vector2 point,int heading)
            {
                var spot=(point-origin)*grain;
                int x=(int)spot.x, y=(int)spot.y;
                return spot.x<0 || spot.y<0 || x>=Span || y>=Span ? -1 : (y*Span+x)*Headings+heading;
            }
            float lean=0;
            // Turning takes road. Until the nose is round, count the arc still to roll.
            float Arc(float bend) => Mathf.Max(0,bend-35)*Mathf.Deg2Rad*sweep;
            void Push(in Pose pose)
            {
                poses[count]=pose;
                // Open road is covered at twice the pace of a turn.
                float score=pose.Cost;
                if (pose.Key>=0) score+=lean*Arc(BattleMath.Angle(pose.Facing,aim-pose.At))+((aim-pose.At).magnitude+beyond)*.5f;
                int i=open.Count;
                open.Add((score,count++));
                while (i>0 && Before(open[i],open[(i-1)/2])) { (open[i],open[(i-1)/2])=(open[(i-1)/2],open[i]); i=(i-1)/2; }
            }
            void SetOff()
            {
                open.Clear();
                ++stamp;
                count=0;
                Push(new Pose { At=at,Facing=facing,From=-1,Key=Key(at,0),Back=reversing,Waypoint=int.MaxValue });
                // The way he came is a way out that he knows. He can take it back to any mark and turn from there.
                var (marks,left)=driver.WayBack;
                var mark=at;
                float gone=0;
                while (--left>=0 && (gone+=(marks[left].at-mark).magnitude)<behind)
                {
                    mark=marks[left].at;
                    int key=Key(mark,(Mathf.RoundToInt(BattleMath.SignedAngle(facing,marks[left].facing)*Headings/360)+Headings)%Headings);
                    if (key>=0) Push(new Pose { At=mark,Facing=marks[left].facing,Cost=ShiftCost+gone*ReverseCost,From=-1,Key=key,Back=true,Waypoint=left });
                }
            }
            // Almost everywhere a quick look finds a turn close to the quickest. A narrow street would be searched from end to end
            // before a third stroke was tried, so there he leans harder towards coming round. On the move he takes the first turn that
            // comes to mind.
            int seen=Quick, slice=1;
            for (int look=rolling ? 1 : 0;look<2 && seen==Quick;look++)
            {
                lean=look==0 ? 1.5f : 3;
                SetOff();
                for (seen=0;open.Count!=0 && seen<(look==0 ? Quick : Limit);)
                {
                    if (Expanded>=Slice)
                    {
                        if (rolling || slice++==Slices) break;
                        yield return Thinking;
                    }
                    int index=Pop();
                    var pose=poses[index];
                    if (pose.Key<0)
                    {
                        // A turn that only leads back into the same corner is no way out.
                        if (held && !Drives(nav,driver,poses[pose.From].At,poses[pose.From].Facing,route,pose.Waypoint,last,
                            onward[pose.Waypoint-cursor],here-lost-driver.HalfLength,settled,axles)) continue;
                        From=Trace(pose.From,stride,tracked ? 360f/Headings : stride,strokes);
                        yield return pose.Waypoint;
                        yield break;
                    }
                    if (closed[pose.Key]==stamp || !Fits(ref pose)) continue;
                    poses[index]=pose;
                    closed[pose.Key]=stamp;
                    ++seen;
                    // From where something holds him he can't simply drive on.
                    if (pose.From<0 ? !held : tracked || !pose.Back)
                        for (int i=last;i>=cursor;i--)
                        {
                            if (!Leads(nav,driver,pose.At,pose.Facing,route[i],held || i+1==route.Count,settled,axles)) continue;
                            // A waypoint already passed can be the easiest to face, and
                            // then needs a second turn to leave.
                            float cost=pose.Cost+((route[i]-pose.At).magnitude+onward[i-cursor])*.5f;
                            float corner=i<last ? BattleMath.Angle(route[i]-pose.At,route[i+1]-route[i]) : 0;
                            if (corner>75) cost+=2*ShiftCost+Arc(corner);
                            Push(new Pose { Cost=cost,From=index,Key=-1,Waypoint=i });
                            break;
                        }
                    var across=Vector2.Perpendicular(pose.Facing);
                    for (int i=0;i<shapes.Length;i++)
                    {
                        int side=i%3-1;
                        bool back=i>2, pivot=tracked && side!=0;
                        if (pivot && back!=pose.Back) continue;
                        var (way,turn)=shapes[i];
                        Vector2 to=pose.At+pose.Facing*way.x+across*way.y, heading=pose.Facing*turn.x+across*turn.y;
                        int key=Key(to,(pose.Key+Headings+(back && !pivot ? -side : side))%Headings);
                        if (key<0 || closed[key]==stamp) continue;
                        float cost=pose.Cost+(pivot ? notch : stride*(back ? ReverseCost : 1))+(back!=pose.Back ? ShiftCost : 0)+(side!=pose.Lock ? .4f : 0);
                        if (!dug && nav.InTrench(to)) cost+=DitchCost;
                        // Turning through people means waiting for each to step clear.
                        foreach (var person in driver.Bystanders)
                        {
                            var offset=person.Position-to;
                            if (Mathf.Abs(Vector2.Dot(offset,heading))<driver.Half.x+.6f &&
                                Mathf.Abs(Vector2.Dot(offset,Vector2.Perpendicular(heading)))<driver.Half.y+.6f) cost+=CrowdCost;
                        }
                        Push(new Pose { At=to,Facing=heading,Cost=cost,From=index,Key=key,Lock=(sbyte)side,Back=back });
                    }
                }
            }
            yield return -1;

            // Whether the hull gets there. Most places never have their turn, so nobody asks before.
            bool Fits(ref Pose pose)
            {
                Expanded+=Place;
                pose.Tight=nav.Hits(pose.At,pose.Facing,room,tracked:driver.Tracked);
                if (pose.From<0) return true;
                ref readonly var from=ref poses[pose.From];
                if (pose.Tight && !from.Tight) return false;
                if (from.Tight)
                {
                    // A driver already parked against something may creep off it, sliding along it as his hull will. A corner he
                    // touches can lie in the middle of the stroke, so each inch of it has to be clear.
                    const int inches=8;
                    Expanded+=(inches+1)*Metre;
                    (pose.At,pose.Facing)=(from.At,from.Facing);
                    // He sets off by a centimetre at a time, and slips past a corner less easily than in a whole inch.
                    var (near,bent)=Stroke(from.At,from.Facing,pose.Lock,pose.Back,.01f/stride);
                    if (!nav.KeepOff(driver,from.At,from.Facing,ref near,bent,out _)) return false;
                    for (int n=0;n<inches;n++)
                    {
                        var (by,turned)=Stroke(pose.At,pose.Facing,pose.Lock,pose.Back,1f/inches);
                        if (!nav.KeepOff(driver,pose.At,pose.Facing,ref by,turned,out _)) return false;
                        (pose.At,pose.Facing)=(by,turned);
                    }
                    if (pose.Tight) pose.Cost+=notch;
                }
                var way=new Routes.Swing(from.At,from.Facing,pose.At,pose.Facing);
                return (from.Tight || !nav.Swings(way,room,driver.Tracked)) && !Hits(way) && !Catches(driver,way,settled);
            }
        }

        // Whether the hull comes too near to anybody parked there.
        bool Hits(in Routes.Swing way)
        {
            const float near=.15f;
            foreach (var (own,hull,wreck) in parked)
            {
                if (!hull.Within(way.To,own.magnitude+2)) continue;
                float gap=hull.Gap(way.To,way.Heading,own);
                for (int i=0;i<4 && way.Turns;i++) gap=Mathf.Min(gap,way.Past(hull.Corner(i),own));
                // Close beside one he may still drive along it.
                if (gap>near || gap>=hull.Gap(way.At,way.Facing,own)-.01f) continue;
                Walled&=wreck;
                return true;
            }
            return false;
        }

        // Whoever is on his feet counts once they have shown that they stay.
        bool Catches(RoadUser driver,in Routes.Swing way,bool settled)
        {
            if (driver.Caught(way,settled) is not { } person) return false;
            Walled&=!person.Mobile;
            return true;
        }

        // The next metre on the way to a point, if there is room for the hull.
        bool Creep(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,Vector2 point,Vector2 room,bool settled,in AxleLayout axles)
        {
            Expanded+=Metre;
            var to=WheelSteer.Toward(axles,at,facing,point,1,out var heading);
            var way=new Routes.Swing(at,facing,to,heading);
            (at,facing)=(to,heading);
            return !nav.Hits(to,heading,room,tracked:driver.Tracked) && !nav.Swings(way,room,driver.Tracked) && !Hits(way) && !Catches(driver,way,settled);
        }

        // In view, near enough straight ahead and outside the turning circle, with room for the hull on the first ten metres.
        bool Leads(Routes nav,RoadUser driver,Vector2 at,Vector2 facing,Vector2 point,bool final,bool settled,in AxleLayout axles)
        {
            var to=point-at;
            float along=Vector2.Dot(facing,to), across=Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(facing),to));
            if (along<(final ? .5f : axles.Radius) || across>along*(driver.Tracked ? .3f : .75f) ||
                to.sqrMagnitude+2*axles.Rear*along<2*axles.Radius*Margin*across) return false;
            Expanded+=Sight;
            if (!nav.OpenSegment(at,point,Travel.Wheel,avoidTrench:true,tracked:driver.Tracked)) return false;
            var room=driver.Half+Vector2.one*.02f;
            for (int n=0;n<10 && (point-at).sqrMagnitude>.01f;n++)
                if (!Creep(nav,driver,ref at,ref facing,point,room,settled,axles)) return false;
            return true;
        }

        // Where a road was too tight: the point of his nose and the way he faced.
        internal (Vector2 nose,Vector2 facing) Stuck;

        // Whether his hull gets through a road, solid things only, once he is on it.
        internal bool Drives(Routes nav,RoadUser driver,Vector2 start,System.Collections.Generic.List<Vector2> route,int next=0)
        {
            float left=0;
            for (int i=next;i+1<route.Count;i++) left+=(route[i+1]-route[i]).magnitude;
            var heading=route[next]-start;
            // The first metres are the turn onto it.
            for (;next+1<route.Count && (heading.sqrMagnitude<=.01f || (route[next]-start).sqrMagnitude<=driver.HalfLength*driver.HalfLength);next++)
            {
                heading=route[next+1]-route[next];
                left-=heading.magnitude;
            }
            return Alone(nav,driver,route[next],heading.normalized,route,next,left);
        }

        // Whether he gets along a road from where he stands now without a change of gear, solid things only.
        internal bool Rolls(Routes nav,RoadUser driver,System.Collections.Generic.List<Vector2> route,int next)
        {
            float left=0;
            for (int i=next;i+1<route.Count;i++) left+=(route[i+1]-route[i]).magnitude;
            return Alone(nav,driver,driver.Here,driver.Pointing,route,next,left);
        }

        bool Alone(Routes nav,RoadUser driver,Vector2 at,Vector2 facing,System.Collections.Generic.List<Vector2> route,int next,float left)
        {
            // Somebody else may be in the middle of a search.
            var (others,walled)=(parked,Walled);
            parked=nobody;
            bool through=Drives(nav,driver,at,facing,route,next,route.Count-1,left,0,false,driver.Axles);
            (parked,Walled)=(others,walled);
            return through;
        }

        // Drives on along the road in mind, as he will on the wheels, until no more than that is left of it, or for 200 m. False
        // where something is in his way.
        bool Drives(Routes nav,RoadUser driver,Vector2 at,Vector2 facing,System.Collections.Generic.List<Vector2> route,int next,int last,
            float left,float goal,bool settled,in AxleLayout axles)
        {
            var wheels=default(WheelSteer);
            var room=driver.Half+Vector2.one*.02f;
            for (int n=0;n<200;n++)
            {
                while (next<last && wheels.CanSkip(nav,at,facing,route[next],route[next+1],driver.Half.y,driver))
                {
                    left-=(route[next+1]-route[next]).magnitude;
                    ++next;
                }
                if ((route[next]-at).magnitude+left<=Mathf.Max(.5f,goal)) return true;
                if (Creep(nav,driver,ref at,ref facing,route[next],room,settled,axles)) continue;
                Stuck=(at+facing*driver.HalfLength,facing);
                return false;
            }
            return true;
        }

        internal static Vector2 Ahead(Vector2 at,System.Collections.Generic.List<Vector2> route,int cursor,float reach)
        {
            for (int i=cursor;i<route.Count;i++)
            {
                float length=(route[i]-at).magnitude;
                if (length>=reach) return Vector2.MoveTowards(at,route[i],reach);
                reach-=length;
                at=route[i];
            }
            return at;
        }

        int Trace(int index,float straight,float turning,System.Collections.Generic.List<TurnStroke> strokes)
        {
            for (;poses[index].From>=0;index=poses[index].From)
            {
                var pose=poses[index];
                float length=pose.Lock==0 ? straight : turning;
                int top=strokes.Count-1;
                if (top>=0 && strokes[top].Lock==pose.Lock && strokes[top].Back==pose.Back)
                    strokes[top]=new TurnStroke(strokes[top].Length+length,pose.Lock,pose.Back);
                else strokes.Add(new TurnStroke(length,pose.Lock,pose.Back));
            }
            strokes.Reverse();
            return poses[index].Waypoint;
        }

        static bool Before((float score,int pose) a,(float score,int pose) b) =>
            a.score<b.score || a.score==b.score && a.pose<b.pose;

        int Pop()
        {
            int result=open[0].pose, end=open.Count-1;
            var moved=open[end];
            open.RemoveAt(end);
            if (end==0) return result;
            int i=0;
            for (;;)
            {
                int child=2*i+1;
                if (child>=end) break;
                if (child+1<end && Before(open[child+1],open[child])) child++;
                if (!Before(open[child],moved)) break;
                open[i]=open[child];
                i=child;
            }
            open[i]=moved;
            return result;
        }
    }
}
