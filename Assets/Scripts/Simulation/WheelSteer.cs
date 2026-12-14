using UnityEngine;

namespace Siltline
{
    // Wheeled vehicles share one motor. Speed is unsigned, the gear determines
    // travel, and the steering rack can only change heading as the tyres roll.
    internal struct WheelSteer
    {
        internal const float TruckRadius=6, Acceleration=2.25f;
        internal enum Result { Rolled, Held, Blocked }
        internal bool Reversing { get; private set; }
        bool backingToGoal, parking;
        float rolled, stroke;
        int blocks;

        void Shift(bool reverse,float minimum=0)
        {
            Reversing=reverse;
            rolled=0;
            stroke=minimum;
            backingToGoal=false;
        }

        static Vector2 Rotate(Vector2 v,float degrees)
        {
            float r=degrees*Mathf.Deg2Rad;
            return (v*Mathf.Cos(r)+Vector2.Perpendicular(v)*Mathf.Sin(r)).normalized;
        }

        // A short reverse straight onto a bay, or back out along a narrow
        // approach. In open ground take the wide turn on a long return leg.
        static bool BackIn(Routes nav,Vector2 at,Vector2 facing,float bend,float distance,float radius,bool yielding)
        {
            if (Mathf.Abs(bend)<(distance>radius ? 135 : 160)) return false;
            if (yielding || distance<radius*2.2f) return true;
            var across=Vector2.Perpendicular(facing)*(bend>0 ? 2*radius : -2*radius);
            return !nav.OpenSegment(at,at+across,Travel.Wheel);
        }

        internal Result Step(Routes nav,RoadUser driver,ref Vector2 at,ref Vector2 facing,ref float speed,
            Vector2 next,bool final,bool yielding,float radius,float cruise,float pace,float accel,float brake,float rate,out float yaw)
        {
            yaw=0;
            if (parking) this=default;
            if (pace<=0) { speed=0; return Result.Held; }
            var to=next-at;
            float distance=to.magnitude;
            float bend=Vector2.SignedAngle(facing,to), abs=Mathf.Abs(bend);
            // Is the target inside the minimum turning circle? Back up to
            // open the angle, then brake to a stop before changing gear.
            float lateral=Mathf.Abs(Vector2.Dot(to,Vector2.Perpendicular(facing)));
            float room=to.sqrMagnitude-2*radius*lateral;
            bool reverse=Reversing, tail=backingToGoal;
            if (rolled>=stroke)
            {
                if (!Reversing)
                {
                    tail=BackIn(nav,at,facing,bend,distance,radius,yielding);
                    reverse=tail || room<-.08f*radius*radius && abs>25;
                }
                else if (tail) reverse=abs>110 && (distance<radius*2.2f || yielding || abs>160);
                else reverse=abs>20 && (abs>75 || room<.2f*radius*radius) && rolled<radius*1.5f;
            }
            if (reverse!=Reversing && speed<.05f)
            {
                Shift(reverse,reverse ? 0 : 1.2f);
                backingToGoal=tail && reverse;
            }
            bool approach=!Reversing || backingToGoal;
            float aim=backingToGoal ? Vector2.SignedAngle(-facing,to) : bend;
            float lockSpeed=Mathf.Sqrt(2.6f*radius);
            float limit=Mathf.Lerp(cruise,Mathf.Min(cruise,lockSpeed),Mathf.InverseLerp(6,38,abs));
            if (Reversing)
            {
                // A straight pull-back down a clear lane has room to
                // build speed. Keep tight manoeuvres at parking pace.
                limit=(backingToGoal && (!final || yielding) ? Mathf.Lerp(2.4f,3.6f,Mathf.InverseLerp(radius*.5f,radius,distance)) : 2.4f)*pace;
                if (backingToGoal) limit=Mathf.Min(limit,Mathf.Sqrt(2*brake*.86f*Mathf.Max(0,distance-.025f)));
            }
            if (reverse!=Reversing) limit=0;
            float nextSpeed=Mathf.MoveTowards(speed,limit,(speed<limit ? accel : pace<.6f ? 8.5f : reverse!=Reversing ? 2*brake : brake)*Skirmish.Step);
            speed=driver!=null ? driver.CheckSpeed(speed,nextSpeed,brake) : nextSpeed;
            float travel=speed*Skirmish.Step;
            if (approach) travel=Mathf.Min(travel,distance);
            float most=Mathf.Min(rate*Skirmish.Step,travel/radius*Mathf.Rad2Deg);
            // Brake in the existing lane before selecting the opposite
            // gear. Steering towards a point behind the cab swings the
            // whole vehicle across the lane before it can reverse.
            float turn=reverse==Reversing ? Mathf.Clamp(aim,-most,most) : 0;
            var heading=Rotate(facing,turn);
            var candidate=at+(facing+heading).normalized*(Reversing ? -travel : travel);
            // Finish short fitted bends on the route. At a wall a small
            // correction along the known clear leg keeps the tyre path inside.
            bool aligned=reverse==Reversing && approach && Mathf.Abs(aim)<22;
            bool clear=nav.OpenSegment(at,candidate,Travel.Wheel) && nav.OpenSegment(candidate,next,Travel.Wheel);
            if (aligned && (distance<1.5f || !clear))
            {
                candidate=Vector2.MoveTowards(at,next,travel);
                clear=nav.OpenSegment(at,candidate,Travel.Wheel) && nav.OpenSegment(candidate,next,Travel.Wheel);
            }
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
                Shift(!Reversing,1.8f);
                return Result.Held;
            }
            if (travel>0) blocks=0;
            at=candidate;
            facing=heading;
            yaw=turn;
            rolled+=travel;
            return Result.Rolled;
        }

        // An explicit arrival bearing can require several short strokes.
        internal bool Park(Routes nav,ref Vector2 at,ref Vector2 facing,ref float speed,Vector2 face,
            float radius,float accel,float brake,out float yaw)
        {
            yaw=0;
            float aim=Vector2.SignedAngle(facing,face), abs=Mathf.Abs(aim);
            if (abs<1 || blocks>3)
            {
                speed=0;
                this=default;
                return false;
            }
            if (!parking) { this=default; parking=true; }
            float length=radius*.35f;
            float left=Mathf.Min(length-rolled,abs*Mathf.Deg2Rad*radius);
            float limit=Mathf.Min(1.6f,Mathf.Sqrt(2*brake*Mathf.Max(0,left))+.08f);
            speed=Mathf.MoveTowards(speed,limit,(speed<limit ? accel : brake)*Skirmish.Step);
            float travel=speed*Skirmish.Step;
            float most=travel/radius*Mathf.Rad2Deg;
            float turn=Mathf.Clamp(aim,-most,most);
            var heading=Rotate(facing,turn);
            var candidate=at+(facing+heading).normalized*(Reversing ? -travel : travel);
            if (!nav.OpenSegment(at,candidate,Travel.Wheel))
            {
                speed=0;
                ++blocks;
                Shift(!Reversing);
                return true;
            }
            at=candidate;
            facing=heading;
            yaw=turn;
            rolled+=travel;
            if (rolled>=length)
            {
                speed=0;
                blocks=0;
                Shift(!Reversing);
            }
            return true;
        }
    }
}
