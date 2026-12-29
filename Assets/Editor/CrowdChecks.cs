using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class CrowdChecks
    {
        static readonly Vector2 Center=new(185.5f,40.5f);

        static Skirmish Fixture() => new Skirmish(CheckTerrain.Crossing());

        public static void Run()
        {
            Bypass();
            ParkedQueue();
            Counterflow();
            PassCoveringRifle();
            foreach (bool narrow in new[]{false,true})
            {
                PassHeldRifle(narrow,Stance.Stand);
                PassHeldRifle(narrow,Stance.Prone);
            }
            OpenInterval();
        }

        static void OpenInterval()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            game.StageEncounter(0);
            var team=game.StageCheck(1,Role.Line,Center+Vector2.up*24);
            var a=team.People[0];
            var b=team.People[1];
            a.Position=a.Previous=Center;
            b.Position=b.Previous=Center+Vector2.up;
            a.Stance=b.Stance=Stance.Crouch;
            a.Suppress(Center+Vector2.right*60,.11f,1);
            b.Suppress(Center+Vector2.right*60,.11f,1);
            game.AdvanceTicks(60);
            if (Vector2.Distance(a.Position,b.Position)<1.5f)
                throw new InvalidOperationException("Riflemen under fire kept crowding each other in the open");

            var places=new System.Collections.Generic.List<Place>();
            if (!game.PlacesAt(game.Groups[team.Id],Center+Vector2.right*30,places,new(),Vector2.right) || places.Count!=6)
                throw new InvalidOperationException("Missing open-ground formation");
            foreach (var p in places)
                foreach (var q in places)
                    if (p.Slot<q.Slot && (p.At-q.At).sqrMagnitude<25 && Mathf.Abs(p.At.y-q.At.y)<.6f)
                        throw new InvalidOperationException("Open position directly behind another rifle");
        }

        static void PassCoveringRifle()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            game.StageEncounter(0);
            var team=game.StageCheck(1,Role.Line,Center+Vector2.up*24);
            var runner=team.People[0];
            var guard=team.People[1];
            team.MarchOrder=team.LastOrder=1;
            team.Overwatch=true;
            team.Bound=1;
            team.NextBound=56;
            void Start(Person p,Vector2 at)
            {
                p.Position=p.Previous=at;
                p.Facing=Vector2.right;
                p.MarchGoal=at+Vector2.right*32;
                if (!p.Accept(game.Map,p.MarchGoal,1)) throw new InvalidOperationException("Missing approach");
                var contact=Center+Vector2.right*30;
                p.Suppress(contact,.11f,1);
                p.See(new Sighting(66,1,"Scout",contact,Vector2.left,Role.Line));
            }
            Start(runner,Center+Vector2.up*.15f);
            Start(guard,Center+Vector2.right*7);
            for (int t=1;t<=55;t++)
            {
                float prior=runner.Velocity.magnitude;
                game.Tick();
                var delta=runner.Position-guard.Position;
                float speed=(runner.Position-runner.Previous).magnitude/Skirmish.Step;
                // A clear runner must accelerate from the first step, even before he reaches 1 m/s.
                float top=runner.FreePace;
                float free=Laws.FootVelocity(Vector2.right*prior,Vector2.right*top,top).x;
                if (runner.UnderFire(t) && runner.Stance==Stance.Stand && speed<Mathf.Min(1,.95f*free))
                    throw new InvalidOperationException($"Paused upright under fire at tick {t}: {speed:F2} m/s, clear {free:F2}");
                if (delta.sqrMagnitude<1.4f*1.4f || delta.x>=0 && delta.y<1.4f ||
                    delta.sqrMagnitude<9 && speed<3.5f)
                    throw new InvalidOperationException($"Passed covering rifle at ({delta.x:F2},{delta.y:F2}) m and {speed:F2} m/s");
            }
            if (guard.Position.x!=Center.x+7 || runner.Position.x<guard.Position.x+2)
                throw new InvalidOperationException("Runner failed to pass a stationary covering rifle");
            game.AdvanceTicks(25);
            if (guard.Position.x<Center.x+9) throw new InvalidOperationException("Rifleman failed to resume after handover");
        }

        static void PassHeldRifle(bool narrow,Stance stance)
        {
            var game=new Skirmish(CheckTerrain.Flat());
            game.StageEncounter(0);
            if (narrow)
                for (int i=-4;i<=4;i++)
                {
                    game.Map.Routes.Block(Center+new Vector2(i,1),.5f,Travel.Foot);
                    game.Map.Routes.Block(Center+new Vector2(i,-1),.5f,Travel.Foot);
                }
            var guard=game.StageCheck(1,Role.Line,Center+Vector2.up*24).Leader;
            var runner=game.StageCheck(1,Role.Line,Center-Vector2.up*24).Leader;
            guard.Team.Accepted.Kind=Intent.Hold;
            guard.Facing=Vector2.right;
            guard.Stance=stance;
            if (stance==Stance.Prone) guard.Team.OrderedStance=stance;
            guard.Position=guard.Previous=guard.Goal=Center;
            runner.Position=runner.Previous=Center-Vector2.right*6;
            runner.Facing=Vector2.right;
            runner.Team.LastOrder=runner.Team.MarchOrder=1;
            runner.MarchGoal=Center+Vector2.right*6;
            if (!runner.Accept(game.Map,runner.MarchGoal,1)) throw new InvalidOperationException("Missing lane past guard");
            float most=0;
            for (int t=0;t<200;t++)
            {
                game.Tick();
                most=Mathf.Max(most,Vector2.Distance(guard.Position,Center));
                if (!game.Map.Routes.OpenSegment(runner.Previous,runner.Position,Travel.Foot)) throw new InvalidOperationException("Walker crossed wall");
                if ((runner.Position-guard.Position).sqrMagnitude<Skirmish.BodyGapSquared-.0001f)
                    throw new InvalidOperationException("Walker went through guard");
            }
            if (runner.Position.x<Center.x+5 || guard.Position!=Center || (narrow ? most==0 || most>RoadUser.Shoulder : most>0))
                throw new InvalidOperationException($"Walker at {runner.Position}, guard at {guard.Position}, moved {most:F3} m");
        }

        static void ParkedQueue()
        {
            var game=Fixture();
            var nav=game.Map.Routes;
            var site=Center+Vector2.right*39.5f;
            var (run,post)=game.Carry(site,Center+new Vector2(-33,12),"Queue check");
            var parked=new[] { game.StageCheck(1,Role.Hauler,Center-new Vector2(5,1)).Leader,
                               game.StageCheck(1,Role.Hauler,Center+new Vector2(5,1)).Leader };
            int revision=nav.Revision;
            for (int tick=0;tick<800 && !run.Brought(post);tick++)
            {
                game.Tick();
                if (!nav.OpenSegment(run.Previous,run.Position,Travel.Wheel))
                    throw new InvalidOperationException($"Queue bypass crossed terrain at {run.Position}");
                foreach (var p in parked)
                {
                    float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                    if (Footprint.Overlap(run.Position,Yaw(run.Facing),2.98f,8.54f,
                        p.Position,Yaw(p.Facing),2.98f,8.54f,.05f))
                        throw new InvalidOperationException($"Queue bypass overlapped a parked vehicle at tick {tick}");
                }
            }
            if (!run.Brought(post) || nav.Revision!=revision || !nav.OpenSegment(Center-Vector2.right*10,Center+Vector2.right*10,Travel.Wheel))
                throw new InvalidOperationException($"Queue bypass: {run.Trip()}, terrain revision {revision} -> {nav.Revision}");
        }

        static void Bypass()
        {
            var game=Fixture();
            var site=Center+Vector2.right*39.5f;
            var (run,post)=game.Carry(site,Center+new Vector2(-33,12),"Crowd check");
            var group=game.StageCheck(1,Role.Line,Center+Vector2.up*15);
            var body=group.People[0];
            body.Position=body.Previous=Center;
            body.Health=Condition.Dead;
            body.Duty=Duty.Recovering;
            float closest=float.MaxValue;
            var half=Routes.WreckSize(Role.Hauler);
            for (int tick=0;tick<800 && !run.Brought(post);tick++)
            {
                game.Tick();
                // From the hull, not from the middle of the truck.
                var offset=body.Position-run.Position;
                closest=Mathf.Min(closest,Mathf.Max(Mathf.Abs(Vector2.Dot(offset,run.Facing))-half.x,
                    Mathf.Abs(Vector2.Dot(offset,Vector2.Perpendicular(run.Facing)))-half.y));
                if (!game.Map.Routes.OpenSegment(run.Previous,run.Position,Travel.Wheel))
                    throw new InvalidOperationException("Truck bypass crossed blocked terrain");
            }
            if (!run.Brought(post) || closest<RoadUser.Squeeze-.01f || body.Position!=Center || !game.Map.Routes.Free(Center,Travel.Wheel))
                throw new InvalidOperationException($"Truck bypass: {run.Trip()}, closest {closest:F2}, body {body.Position}");
            Debug.Log($"Crowd check: delivered around stationary body, closest {closest:F2} m");
        }

        static void Counterflow()
        {
            var game=Fixture();
            var nav=game.Map.Routes;
            for (int y=-20;y<=20;y++)
                if (Math.Abs(y)>1) nav.Block(Center+Vector2.up*y,.51f,Travel.Foot);
            var offset=Vector2.right*19;
            var rear=offset+Vector2.right*6;
            var east=new[]{game.StageCheck(1,Role.Line,Center-offset),game.StageCheck(1,Role.Line,Center-rear)};
            var west=new[]{game.StageCheck(1,Role.Line,Center+offset),game.StageCheck(1,Role.Line,Center+rear)};
            game.Tick();
            foreach (var s in east) game.Move(game.Groups[s.Id],Center+offset);
            foreach (var s in west) game.Move(game.Groups[s.Id],Center-offset);
            int crossed=0;
            for (int t=0;t<1200;t++)
            {
                game.Tick();
                crossed=0;
                foreach (var s in east) Check(s,1);
                foreach (var s in west) Check(s,-1);
                if (crossed==24) break;
            }
            void Check(Section section,int direction)
            {
                foreach (var p in section.People)
                {
                    if (!nav.OpenSegment(p.Previous,p.Position,Travel.Foot))
                        throw new InvalidOperationException($"Walker crossed wall: {p.Previous} to {p.Position}");
                    if ((p.Position.x-Center.x)*direction>6) crossed++;
                }
            }
            if (crossed<22) throw new InvalidOperationException($"Only {crossed}/24 walkers cleared the gap");
            Debug.Log($"Crowd check: {crossed}/24 walkers cleared opposing traffic");
        }
    }
}
