using UnityEngine;

namespace Siltline
{
    // A presentation sample for a friendly or directly visible actor. It carries no
    // observations, targets, order state, contact identities or route data: only
    // whether the person has just seen a threat (Alert), not what or where.
    public readonly struct Motion
    {
        public readonly Vector2 Position, Facing;
        public readonly float Speed, Turn, Effort, Lift;
        public readonly Duty Pose;
        public readonly Condition Health;
        public readonly bool Alert, Low;
        public readonly Stance Stance;
        public readonly bool Firing, Throwing, Diving, Dragging, Dead;

        internal Motion(Person actor, float fraction, int tick)
        {
            Alert = actor.Seen.HasValue && tick-actor.Seen.Value.At < 40;
            Low = actor.Inside && actor.Building != null && (actor.Building.Model == "Bunker" || actor.Building.Model == "MGNest");
            Position = Vector2.LerpUnclamped(actor.Previous,actor.Position,fraction);
            Facing = actor.Facing;
            Speed = Vector2.Distance(actor.Previous,actor.Position)/Skirmish.Step;
            Effort = actor.Fatigue;
            Turn = actor.Turn;
            Pose = actor.Duty;
            Health = actor.Health;
            Stance = actor.Stance;
            Dead = Health == Condition.Dead;
            Diving = actor.Mobile && tick < actor.DiveUntil;
            Throwing = actor.Mobile && !Diving && tick < actor.ThrowUntil;
            Firing = actor.Mobile && !Diving && !Throwing && tick < actor.FireUntil;
            Dragging = actor.Dragging && Pose == Duty.Carrying;
            Lift = actor.Inside && actor.Building != null ? actor.Building.Floor : 0;
        }
    }

    public sealed partial class Skirmish
    {
        const int CellWidth = Battlefield.Width/3 + 4;
        readonly Person[] cells = new Person[CellWidth*(Battlefield.Height/3+4)];
        readonly System.Collections.Generic.List<Person> vehicles = new System.Collections.Generic.List<Person>();
        public Motion FriendlyMotion(Group group, int index, float fraction)
        {
            if (group.ReportedAt < 0 || group.Id >= Groups.Count || Groups[group.Id] != group)
                throw new System.ArgumentException("An active friendly report is required.");
            return new Motion(blue[group.Id].People[index], Mathf.Clamp01(fraction), Ticks);
        }

        void PrepareMotion()
        {
            System.Array.Clear(cells,0,cells.Length);
            for (int i=0; i<people.Count; ++i)
            {
                var a = people[i];
                a.Previous = a.Position;
                a.Steering = Vector2.zero;
                a.Headway = 1;
                if (a.Team.Safe || a.Team.Isolated || !a.Team.Stats.Human || a.Inside) continue;
                int key = (1+(int)a.Position.y/3)*CellWidth+1+(int)a.Position.x/3;
                for (int row=-CellWidth;row<=CellWidth;row+=CellWidth)
                for (int x=-1;x<=1;x++)
                for (var b=cells[key+row+x];b!=null;b=b.Neighbor)
                {
                    if ((!a.Walking && !b.Walking) || a.Team.Side != b.Team.Side || a.Helper == b || b.Helper == a) continue;
                    Vector2 d = a.Position-b.Position;
                    if (d.sqrMagnitude >= 5.29f) continue;
                    float dist = d.magnitude;
                    var axis = dist > .01f ? d/dist : (i%2 == 0 ? Vector2.right : Vector2.up);
                    // The follower checks their pace in a bottleneck. Don't
                    // displace a standing unit just because someone walks by.
                    if (a.Walking && b.Walking && Vector2.Dot(a.Facing,b.Facing)>.55f)
                    {
                        float room=Mathf.Clamp((dist-.25f)*.55f,.18f,1);
                        if (Vector2.Dot(a.Facing,-axis)>.78f) a.Headway=Mathf.Min(a.Headway,room);
                        if (Vector2.Dot(b.Facing,axis)>.78f) b.Headway=Mathf.Min(b.Headway,room);
                    }
                    float gap = a.Team == b.Team ? 1.38f+.12f*(int)a.Temper : 1.24f;
                    float force = Mathf.Max(0,gap-dist);
                    if (force <= 0) continue;
                    Vector2 separation = axis*(force*2.6f);
                    a.Steering += separation;
                    b.Steering -= separation;
                }
                a.Neighbor=cells[key];
                cells[key]=a;
                if (!a.Walking) continue;
                foreach (var vehicle in vehicles)
                {
                    if (vehicle.Team.Side != a.Team.Side) continue;
                    a.GiveWay(vehicle.Position,vehicle.Facing,vehicle.Walking);
                }
                if (a.Team.Side>0)
                    foreach (var site in Sites)
                        if (site.Run!=null) a.GiveWay(site.Run.Position,site.Run.Facing,site.Run.Moving);
            }
        }
    }

    internal sealed partial class Person
    {
        public Vector2 Previous, Velocity, Steering;
        public Person Neighbor;
        public float Turn, Headway=1;
        public float PersonalPace => .81f + .059f*((Key*11)%7);
        int jammed;

        public void GiveWay(Vector2 center,Vector2 forward,bool moving)
        {
            Vector2 delta = Position-center;
            if (delta.sqrMagnitude > 81) return;
            float along = Vector2.Dot(delta,forward);
            if (along < -3.2f || along > (moving ? 8 : 3.5f)) return;
            var right = Vector2.Perpendicular(forward);
            float side = Vector2.Dot(delta,right);
            float force = (moving ? 2.88f : 2.12f)-Mathf.Abs(side);
            if (force > 0) Steering += right*(force*Mathf.Sign(side)*2.3f);
        }

        void TravelStep(Battlefield map,int tick)
        {
            var nav = map.Routes;
            var mode = Team.Stats.Travel;
            bool onGround = mode != Travel.Air;
            if (Walking && plannedAt != nav.Revision)
            {
                plannedAt = nav.Revision;
                Vector2 from = Position;
                for (int i=cursor; i<steps.Count; ++i)
                {
                    if (!nav.OpenSegment(from,steps[i],mode))
                    {
                        Route(map,destination,Duty);
                        break;
                    }
                    from = steps[i];
                }
            }
            if (!Walking)
            {
                Velocity = Vector2.zero;
                Turn *= .79f;
                if (Duty == Duty.SeekingShelter)
                {
                    Duty = Duty.Resting;
                    RestUntil = Mathf.Max(RestUntil,tick+94);
                }
                else if (Duty == Duty.Moving || Duty == Duty.Returning) Duty = Duty.Waiting;
                if (!nav.Free(Position,mode) && nav.Nearest(Position,mode,out var free))
                    Position = Vector2.MoveTowards(Position,free,Skirmish.Step*Team.Stats.Speed);
                return;
            }

            if (cursor + 1 < steps.Count && (steps[cursor]-Position).sqrMagnitude < 6 &&
                nav.OpenSegment(Position,steps[cursor+1],mode)) ++cursor;
            Vector2 next = steps[cursor], delta = next-Position;
            float distance = delta.magnitude;
            bool final = cursor == steps.Count-1;
            float speed = Team.Stats.Speed*PersonalPace*(1-Fatigue*.3f);
            if (Health == Condition.Injured) speed *= .48f;
            if (Duty == Duty.Carrying) speed *= .53f;
            if (Duty == Duty.SeekingShelter && Health == Condition.Fit) speed *= 1.24f;
            if (mode == Travel.Wheel)
            {
                Drive(map,next,distance,final,speed);
                return;
            }
            var heading = distance > .0001f ? delta/distance : Facing;
            Vector2 desired = heading*speed;
            if (mode == Travel.Foot)
            {
                // Vary each person's stride and lateral drift. Correct large
                // separation only; the destination is a loose gathering area.
                var leader = Team.Leader;
                if (Duty==Duty.Moving && distance>3 && Health==Condition.Fit)
                {
                    float rhythm = tick*(.037f+.004f*(Key%5))+Key*4.18f+LastOrder;
                    float beat=Mathf.Sin(rhythm)+.57f*Mathf.Sin(rhythm*.61f+Key);
                    desired *= Mathf.Clamp(1+.23f*beat,.62f,1.29f);
                    if (leader != this && leader.LastOrder==LastOrder)
                    {
                        float lag = Vector2.Dot(leader.Previous-Position,heading);
                        if (lag>7) desired+=heading*Mathf.Min(.98f,(lag-7)*.23f);
                        if (lag < -5) desired*=.71f;
                    }
                    float drift=Mathf.Sin(rhythm*.76f)*.73f+Mathf.Cos(rhythm*1.46f)*.31f;
                    desired+=Vector2.Perpendicular(heading)*drift;
                }
                if (!final && distance<2.6f)
                {
                    var outgoing=(steps[cursor+1]-next).normalized;
                    float bend=1-Vector2.Dot(heading,outgoing);
                    desired*=1-Mathf.Min(.53f,bend*.43f)*(1-distance/2.6f);
                }
                if (Duty==Duty.Moving) desired*=Headway;
                desired += Steering*Mathf.Clamp01(distance);
                desired = Vector2.ClampMagnitude(desired,speed*1.4f);
            }
            float acceleration = mode == Travel.Wheel ? 7 : mode == Travel.Air ? 12 : 9;
            if (final) desired = Vector2.ClampMagnitude(desired,Mathf.Sqrt(2*acceleration*distance));
            Velocity = Vector2.MoveTowards(Velocity,desired,acceleration*Skirmish.Step);
            var candidate = Position+Velocity*Skirmish.Step;
            if (distance < Mathf.Max(.055f,Velocity.magnitude*Skirmish.Step))
            {
                candidate = next;
                ++cursor;
            }
            else if ((onGround && !nav.OpenSegment(Position,candidate,mode)) ||
                     (candidate-next).sqrMagnitude >= distance*distance-.0001f)
            {
                // Take the known clear segment if local steering would leave it.
                candidate = Vector2.MoveTowards(Position,next,speed*Skirmish.Step);
                if (onGround && nav.Free(Position,mode) && !nav.OpenSegment(Position,candidate,mode))
                {
                    // Clipped a corner: plan again from here at once, then give a
                    // fresh plan a few steps before planning again.
                    if (jammed++ % 4 == 0) Route(map,destination,Duty);
                    Velocity = Vector2.zero;
                    return;
                }
            }
            jammed = 0;
            Velocity = (candidate-Position)/Skirmish.Step;
            Position = candidate;
            if (Velocity.sqrMagnitude < .001f) return;
            Vector2 forward = Velocity.normalized;
            float change = Vector2.SignedAngle(Facing,forward);
            Turn = Mathf.Lerp(Turn,Mathf.Clamp(change/55,-1,1),.29f);
            float arc = mode == Travel.Foot ? 26 : 9;
            float radians = Mathf.Clamp(change,-arc,arc)*Mathf.Deg2Rad;
            Facing = (Facing*Mathf.Cos(radians) + Vector2.Perpendicular(Facing)*Mathf.Sin(radians)).normalized;
            if (Facing.sqrMagnitude < .5f) Facing = forward;
        }

        static Vector2 Rotate(Vector2 v,float degrees)
        {
            float r = degrees*Mathf.Deg2Rad;
            return (v*Mathf.Cos(r)+Vector2.Perpendicular(v)*Mathf.Sin(r)).normalized;
        }

        // Vehicles roll along their own nose and steer toward the route, so they
        // turn in arcs and slow for corners instead of sliding sideways round
        // each waypoint. Wheels need way on to turn; tracks can pivot.
        void Drive(Battlefield map,Vector2 next,float distance,bool final,float speed)
        {
            var nav = map.Routes;
            Vector2 aim = next;
            for (int i = cursor+1; i < steps.Count && (aim-Position).sqrMagnitude < 49; ++i)
            {
                if (!nav.OpenSegment(Position,steps[i],Travel.Wheel)) break;
                aim = steps[i];
            }
            float bend = Vector2.SignedAngle(Facing,aim-Position);
            bool tracked = Team.Role == Role.Mole;
            float current = Mathf.Max(0,Vector2.Dot(Velocity,Facing));
            float limit = speed*Mathf.Lerp(1,.26f,Mathf.InverseLerp(18,95,Mathf.Abs(bend)));
            if (final) limit = Mathf.Min(limit,Mathf.Sqrt(2*4.5f*distance)+.15f);
            current = Mathf.MoveTowards(current,limit,(current < limit ? 4.2f : 8.5f)*Skirmish.Step);
            float rate = tracked ? 46 : Mathf.Max(16,current/6.4f*Mathf.Rad2Deg);
            float turn = Mathf.Clamp(bend,-rate*Skirmish.Step,rate*Skirmish.Step);
            Facing = Rotate(Facing,turn);
            Turn = Mathf.Lerp(Turn,Mathf.Clamp(turn/(rate*Skirmish.Step),-1,1),.3f);
            var candidate = Position+Facing*(current*Skirmish.Step);
            if (!nav.OpenSegment(Position,candidate,Travel.Wheel))
            {
                // Squeeze along the planned line where the arc would clip an obstacle.
                candidate = Vector2.MoveTowards(Position,next,Mathf.Max(current,1)*Skirmish.Step);
                if (nav.Free(Position,Travel.Wheel) && !nav.OpenSegment(Position,candidate,Travel.Wheel))
                {
                    if (++jammed > 2) { Route(map,destination,Duty); jammed = 0; }
                    Velocity = Vector2.zero;
                    return;
                }
            }
            jammed = 0;
            Velocity = (candidate-Position)/Skirmish.Step;
            Position = candidate;
            float left = (next-Position).magnitude;
            // Pass a waypoint near enough; stop at the last one, or beside it
            // rather than circling when it lies off to the side.
            if (!final ? left < 2.4f : left < .4f || (left < 3 && Mathf.Abs(bend) > 75)) ++cursor;
        }
    }
}
