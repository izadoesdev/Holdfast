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
        }

        static void ParkedQueue()
        {
            var game=Fixture();
            var nav=game.Map.Routes;
            var site=Center+Vector2.right*39.5f;
            var run=new SupplyRun(game.Map,site,Center+new Vector2(-33,12));
            game.Sites.Add(new Site { Name="Queue check",Type=Works.ForwardBase,Position=site,Run=run });
            var parked=new[] { game.StageCheck(1,Role.Hauler,Center-new Vector2(5,1)).Leader,
                               game.StageCheck(1,Role.Hauler,Center+new Vector2(5,1)).Leader };
            int revision=nav.Revision;
            string history="";
            for (int tick=0;tick<700 && run.Deliveries==0;tick++)
            {
                game.Tick();
                if (tick%50==49)
                    history+=$"\n{tick+1}: {run.Position} facing {run.Facing} speed {run.Speed:F2} reverse {run.Backing} "+
                        $"to {run.RoadTarget} left {run.RouteLeft:F2} throttle {run.Throttle:F2} still {run.Driver.Still} "+
                        $"behind {run.Driver.Behind?.Name} detour {run.Detour.center}";
                if (!nav.OpenSegment(run.Previous,run.Position,Travel.Wheel))
                    throw new InvalidOperationException($"Queue bypass crossed terrain at {run.Position}");
                foreach (var p in parked)
                {
                    float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                    if (Footprint.Overlap(run.Position,Yaw(run.Facing),2.6f,8.4f,
                        p.Position,Yaw(p.Facing),2.6f,8.4f,.05f))
                        throw new InvalidOperationException($"Queue bypass overlapped a parked vehicle at tick {tick}");
                }
            }
            if (run.Deliveries==0 || nav.Revision!=revision || !nav.OpenSegment(Center-Vector2.right*10,Center+Vector2.right*10,Travel.Wheel))
                throw new InvalidOperationException($"Queue bypass: {run.State} at {run.Position}, terrain revision {revision} -> {nav.Revision}{history}");
        }

        static void Bypass()
        {
            var game=Fixture();
            var site=Center+Vector2.right*39.5f;
            var run=new SupplyRun(game.Map,site,Center+new Vector2(-33,12));
            game.Sites.Add(new Site { Name="Crowd check",Type=Works.ForwardBase,Position=site,Run=run });
            var group=game.StageCheck(1,Role.Line,Center+Vector2.up*15);
            var body=group.People[0];
            body.Position=body.Previous=Center;
            body.Health=Condition.Dead;
            body.Duty=Duty.Recovering;
            float closest=float.MaxValue;
            for (int tick=0;tick<700 && run.Deliveries==0;tick++)
            {
                game.Tick();
                closest=Mathf.Min(closest,Vector2.Distance(run.Position,body.Position));
                if (!game.Map.Routes.OpenSegment(run.Previous,run.Position,Travel.Wheel))
                    throw new InvalidOperationException("Truck bypass crossed blocked terrain");
            }
            if (run.Deliveries==0 || closest<4.4f || body.Position!=Center || !game.Map.Routes.Free(Center,Travel.Wheel))
                throw new InvalidOperationException($"Truck bypass: {run.State} at {run.Position}, closest {closest:F2}, body {body.Position}");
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
