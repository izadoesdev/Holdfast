using UnityEngine;

namespace Siltline
{
    // How a helicopter moves at one moment. The pilot flies his own by it, and the forecast of an order a copy.
    [LanState]
    internal struct FlightMotion
    {
        const string copy="A copy of the pilot's flight for one step";
        [LanLocal(copy)] internal Vector2 At, Velocity, Facing, Tilt;
        [LanLocal(copy)] internal float Level, VerticalSpeed, Yaw, Departure;

        internal static FlightMotion Of(Person pilot) => new()
        {
            At=pilot.Position, Velocity=pilot.Velocity, Facing=pilot.Facing, Tilt=pilot.Flight.Tilt, Level=pilot.Flight.Level,
            VerticalSpeed=pilot.Flight.VerticalSpeed, Yaw=pilot.Flight.Yaw, Departure=pilot.Flight.Departure
        };

        internal readonly Vector2 Pull => -Facing*Laws.TiltAcceleration(Tilt.x)-Vector2.Perpendicular(Facing)*Laws.TiltAcceleration(Tilt.y);

        readonly Vector2 Local(Vector2 way) => new(Vector2.Dot(way,Facing),Vector2.Dot(way,Vector2.Perpendicular(Facing)));

        // Tilts towards the change of speed that is asked for, and returns the acceleration this tilt gives.
        internal Vector2 Steer(Vector2 error,float rate,float limit)
        {
            Tilt=Laws.FlightTilt(Tilt,Local(error),rate,limit);
            return Pull;
        }

        // The nose comes round, and stops where it is wanted.
        internal void Turn(float full,float left,float most)
        {
            const float step=Skirmish.Step;
            Yaw=Laws.Yaw(Yaw,left,most,full,step);
            float turn=Yaw*step;
            if (Mathf.Abs(Yaw)<=full*step && Mathf.Abs(left)<=full*step*step) (turn,Yaw)=(left,0);
            Facing=Person.Rotate(Facing,turn);
        }

        // The hull turns under the disc, which leans the same way in space.
        internal void Lean(Vector2 pull)
        {
            var lean=Local(pull);
            Tilt=new Vector2(-Laws.Bank(lean.x),-Laws.Bank(lean.y));
        }
    }

    // What a pilot wants in one step.
    internal struct FlightAim
    {
        // Where to, the middle of his circle, and where the nose points once he is close.
        internal Vector2 At, Middle, Heading;
        // Where it points whatever he does.
        internal Vector2 Nose;
        internal bool Land, Low, Running, Circling, Breaking, Passing, Hanging;
        // The nose stops exactly there, or stays as it is.
        internal bool Exact, Still;
        // Speed on the circle, degrees to turn through on an arc, and metres above the hover to see over his cover.
        internal float Ring, Round, Rise;
        // What the ropes have to reach down to.
        internal float? Floor;
        // Known already, by whoever asks for many steps in a row.
        internal float? Highest;
    }

    public sealed partial class Skirmish
    {
        internal sealed partial class Aviation
        {
            // The highest thing on the rest of the way, so he climbs once and not over every roof.
            float Highest(in Rotorcraft craft,Vector2 from,Vector2 to)
            {
                float highest=float.NegativeInfinity, distance=Vector2.Distance(from,to);
                var axis=(to-from).normalized;
                for (float ahead=craft.Radius;ahead<=distance;ahead+=craft.Radius)
                    highest=Mathf.Max(highest,Map.RotorClearance(from+axis*ahead,craft.Radius));
                return highest;
            }

            // Over ground this near to the middle of a landing place there is nothing its rotor could touch, and this high the wheels
            // are off the ground. In metres, by eye.
            const float Footing=2, WheelsClear=.4f;

            // One step of flight. The level isn't held up by the ground yet.
            void Advance(ref FlightMotion m,in FlightAim aim,VehicleSpec vehicle,float mass,float climbRate,float spare,float floor)
            {
                var craft=vehicle.Airframe;
                var position=m.At;
                var way=m.Velocity;
                float speed=way.magnitude;
                var delta=aim.At-position;
                float distance=delta.magnitude;
                bool land=aim.Land, running=aim.Running, circling=aim.Circling, breaking=aim.Breaking, low=aim.Low;
                bool stopped=distance==0 && speed==0 && m.Tilt==default;
                var axis=delta.normalized;
                float altitude=m.Level;
                float ceiling=Map.RotorClearance(position,craft.Radius);
                // As high as it flies above everything, and as low as it may already move over it.
                const float spareHeight=Laws.LowHeight-Laws.HoverHeight;
                var prior=m.Pull;
                var (pitchRate,maxAcceleration)=Laws.FlightLimits(craft,m.Departure,breaking);
                float ramp=Laws.FlightRamp(pitchRate);
                float look=Laws.BrakeDistance(speed,Vector2.Dot(prior,way.normalized),ramp,maxAcceleration);
                // How fast it closes in decides when it brakes. What drifts aside meanwhile is no reason to stop.
                float closing=Vector2.Dot(axis,way);
                // And it takes part of the pull, so less is left to brake with.
                var drift=way-axis*closing;
                float aside=closing>0 ? Mathf.Min(.8f*maxAcceleration,Laws.DriftPull(drift.magnitude,closing,distance)) : 0;
                float brakes=Mathf.Sqrt(maxAcceleration*maxAcceleration-aside*aside);
                bool braking=!running && !circling && closing>0 && distance<=Laws.BrakeDistance(closing,Vector2.Dot(prior,axis),ramp,Laws.BrakePlan*brakes)+closing*Step;
                bool clear=altitude>=ceiling-spareHeight || land && distance<=Footing && altitude>=floor+.5f*WheelsClear;
                float cruise=!clear || braking ? 0 : running ? vehicle.Speed : circling ? aim.Ring :
                    Mathf.Min(vehicle.Speed,Mathf.Sqrt(2*maxAcceleration*distance));
                float sees=land ? Mathf.Max(look,Laws.LowHeight/Laws.ApproachSlope) : look;
                float highest=low ? ceiling : Mathf.Max(ceiling,aim.Highest ?? Highest(craft,position,aim.At));
                // On a circle that is all of it.
                if (circling && !low)
                    for (float round=0;round<360;round+=15)
                        highest=Mathf.Max(highest,Map.RotorClearance(aim.Middle+Person.Rotate(Vector2.right,round)*CircleRadius(vehicle),craft.Radius));
                for (float ahead=craft.Radius;ahead<distance && ahead<=sees+craft.Radius;ahead+=craft.Radius)
                {
                    // In a turn it is still on its old way for a while.
                    float top=Mathf.Max(Map.RotorClearance(position+axis*ahead,craft.Radius),
                        Map.RotorClearance(Map.Size.Clamp(position+way.normalized*ahead,craft.Length*.5f),craft.Radius));
                    if (top<=ceiling) continue;
                    float rises=top-spareHeight-altitude;
                    // Breaking away he stays low behind it until he has to climb, with the time it takes to stop sinking.
                    if (breaking && ahead-craft.Radius>speed*(Laws.ClimbTime(Mathf.Max(0,rises),climbRate)+
                        Mathf.Max(0,-m.VerticalSpeed)*2/Laws.NormalAcceleration)) continue;
                    ceiling=top;
                    if (rises>0) cruise=Mathf.Min(cruise,(ahead-craft.Radius)/Laws.ClimbTime(rises,climbRate));
                }
                float cruising=low ? ceiling : Keep(altitude,Mathf.Max(highest,ceiling)+CruiseRise);
                float target=aim.Hanging ? altitude : land && stopped ? floor : breaking ? ceiling-spareHeight : cruising;
                // It comes down on the way in, clear of what still lies below, and hovers low over the place before it touches down.
                float sink=breaking ? Laws.DiveRate(craft,mass,speed) : Mathf.Max(altitude>ceiling ? Laws.SinkRate(craft,mass) : Laws.Descent,speed*Laws.SteepSlope);
                // Down to it a hull's length before the place, so the last metres are level.
                float glide=Mathf.Max(0,distance-craft.Length)*Laws.ApproachSlope;
                if (land && !stopped)
                {
                    float over=Mathf.Max(ceiling,Map.RotorClearance(aim.At,craft.Radius))-spareHeight;
                    target=Mathf.Min(cruising,Mathf.Max(over,Map.PhysicalHeight(aim.At)+Laws.HoverHeight+glide));
                    // The last of the drift goes on the way down, not in a hover first. The wheels stay clear until it has gone.
                    if (distance<=Footing) target=Mathf.Min(target,floor+Mathf.Max(WheelsClear,Laws.Descent*Laws.RestTime(delta,m.Velocity,prior.magnitude,ramp)));
                }
                else if (aim.Floor is float deck)
                {
                    float ropes=RopeLevel(vehicle,ceiling,deck);
                    target=low ? ropes : Mathf.Min(Mathf.Max(cruising,ropes),ropes+glide);
                }
                target+=aim.Rise;
                // Clear of everything he climbs on the way, not on the spot.
                float climb=altitude<ceiling || running || aim.Rise>0 ? climbRate : Mathf.Min(climbRate,Mathf.Max(Laws.Descent,speed*Laws.SteepSlope));
                m.VerticalSpeed=Laws.VerticalRate(m.VerticalSpeed,target-altitude,climb,sink);
                float rise=m.VerticalSpeed*Step;

                // Climb gets first call on spare power. Braking still works without it.
                var error=axis*cruise-way;
                float limit=maxAcceleration;
                // Coming in he takes out what drifts aside before he has to brake, not after.
                if (!running && !circling && aside>0 && drift.magnitude/error.magnitude is var share && 2*aside/maxAcceleration is var needs && needs>share)
                {
                    needs=Mathf.Min(1,needs);
                    error=(axis*(Mathf.Sign(cruise-closing)*Mathf.Sqrt(1-needs*needs))-drift.normalized*needs)*error.magnitude;
                }
                // Fast in an attack he flies an arc and keeps his speed. Slower he turns on the spot.
                bool arc=(running || circling) && speed>Laws.LowSpeed;
                if (arc)
                {
                    var along=way/speed;
                    float off=aim.Round*Mathf.Deg2Rad, gain=cruise-speed;
                    limit=speed*Laws.CombatTurn;
                    // Speeding up takes only what the engines have over, so it must not hold up the turn.
                    if (gain>0 && Mathf.Abs(off)>.02f) gain=Mathf.Min(gain,speed*Mathf.Abs(off)*Mathf.Clamp01(spare/limit));
                    error=Vector2.Perpendicular(along)*(speed*off)+along*gain;
                    if (gain<0) limit=Mathf.Min(limit,maxAcceleration*error.magnitude/-gain);
                }
                if (braking)
                {
                    var pull=Laws.StopAt(delta,way,Laws.StopWithin(distance,closing,Vector2.Dot(prior,axis),ramp,brakes));
                    limit=Mathf.Min(limit,pull.magnitude);
                    error=pull.normalized*speed;
                }
                // Only what makes it faster takes power. A bank turns it for nothing.
                float faster=speed>0 ? Vector2.Dot(error,way)/speed : error.magnitude;
                if (!braking && faster>0)
                {
                    float over=spare;
                    if (speed>0 && rise>0) over=Mathf.Min(over,Shell.Gravity*Mathf.Max(0,climbRate-m.VerticalSpeed)/speed);
                    limit=Mathf.Min(limit,over*error.magnitude/faster);
                }
                // The last metres in one soft move, as long as that asks for no more than it can give. One that comes straight in
                // (within 10 degrees) and brakes is there sooner.
                if (!running && !circling && clear && distance<=craft.Radius && !(braking && closing>=.985f*speed) &&
                    Laws.Settle(delta,way,prior.magnitude,ramp) is var ease && ease.sqrMagnitude<=maxAcceleration*maxAcceleration)
                    (error,limit)=(ease.normalized*vehicle.Speed,ease.magnitude);
                var next=way+m.Steer(error,pitchRate,limit)*Step;
                float settle=Laws.NormalAcceleration*Step;
                if (distance<=Step && speed<=settle && prior.magnitude<=ramp*Step)
                {
                    m.At=aim.At;
                    m.Tilt=next=default;
                }
                else m.At=Map.Size.Clamp(position+next*Step,craft.Length*.5f);
                m.Velocity=next;
                m.Level=altitude+rise;
                var heading=aim.Nose!=default ? aim.Nose :
                    distance<=look+craft.Radius && !aim.Passing && !running && !circling ? aim.Heading : arc ? next.normalized : axis;
                if (heading==default || aim.Still) { m.Yaw=0; return; }
                // Through an arc the nose keeps to the way he flies.
                float most=arc ? craft.YawRate : Mathf.Min(craft.YawRate,Laws.NormalAcceleration/Mathf.Max(speed,craft.Radius)*Mathf.Rad2Deg);
                // In a banked turn the lean comes round with the way it flies. Otherwise the bank would pull it forwards more with
                // every degree.
                var lean=m.Pull;
                if (arc && next!=default) lean=Person.Rotate(lean,BattleMath.SignedAngle(way,next))*lean.magnitude;
                m.Turn(craft.YawRate,BattleMath.SignedAngle(m.Facing,heading),most);
                if (aim.Exact && m.Yaw==0) m.Facing=heading;
                m.Lean(lean);
            }
        }
    }
}
