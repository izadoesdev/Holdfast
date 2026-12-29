using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class SmokeChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Smoke: "+reason);
        }

        internal static void Run()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            var map=game.Map;
            var at=new Vector2(25.5f,157.5f);
            var left=at-Vector2.right*9;
            var right=at+Vector2.right*9;
            var a=new Section(0,1,Role.Line,"West",left,-1,map,0).Leader;
            var b=new Section(1,-1,Role.Line,"East",right,-1,map,a.Team.People.Length).Leader;
            a.Position=left;
            b.Position=right;
            a.Facing=Vector2.right;
            b.Facing=Vector2.left;
            const int start=120;
            bool Seen(int tick) => new Look(a,tick).Sees(map,b);
            var survey=new Battlefield.SurveyMask(map);
            survey.Refresh(game.Armies,1);
            bool StaticLane() => map.SurveyGeometry(left,1.6f,right,1.6f,survey);
            bool VisibleLane() => map.ClearSight(left,1.6f,right,1.6f,survey:survey);
            Check(StaticLane() && VisibleLane(),"clear lane hidden before deployment");
            var origin=at.World(map.Elevation(at));
            map.AddSmoke(origin,start,1);
            Check(Seen(start),"new cloud obscured before it expanded");
            map.AdvanceSmoke(start+70);
            var cloud=map.Smoke[0];
            var center=cloud.Center(start+70);
            float Centre(int tick)
            {
                var sphere=cloud.At(tick);
                return sphere.Depth(sphere.Center(tick)-Vector3.right*5,Vector3.right,10);
            }
            Check(Mathf.Abs(Centre(start+70)-cloud.CentreDepth(start+70))<.0001f &&
                Mathf.Abs(Centre(start+244)-cloud.CentreDepth(start+244))<.0001f &&
                Centre(start+244)>cloud.CentreDepth(start+244.5f) && cloud.CentreDepth(start+244.5f)>Centre(start+245),
                "film and ray disagree through the centre of a fading cloud");
            Check(Vector3.Dot(center-origin,Battlefield.Breeze)>0 && center.y>origin.y,
                "cloud failed to rise or drift with the field");
            Check(!Seen(start+70) && !new Look(b,start+70,true).Sees(map,a) &&
                map.ClearView(left,1.6f,right,1.6f),"asymmetric visibility or a solid obstruction");
            Check(StaticLane() && !VisibleLane(),"smoke changed solid cover or exposed a screened lane");
            var c=center.Ground();
            Check(map.ClearSight(left,8,right,8) && map.ClearSight(c,1.6f,c+Vector2.right,1.6f) &&
                map.ClearSight(left,1.6f,left+Vector2.right*3,1.6f) && !map.ClearSight(c,1.6f,right,1.6f),
                "missed a cloud boundary or blocked above, before or very close");
            map.AdvanceSmoke(start+70);
            Check(!Seen(start+70),"a repeated tick advanced the haze");
            map.AdvanceSmoke(start+250);
            Check(Seen(start+250),"thin smoke stayed opaque");
            b.Position=left+Vector2.right*(a.Sight-1);
            Check(!Seen(start+250) && !new Look(a,start+250,true).Sees(map,b) &&
                !new Look(a,start+250,true).Sees(map,b.Position,1.6f,survey:survey),
                "thin smoke left a distant silhouette clear to a soldier, the camera or the survey");
            int next=start+SmokeCloud.Lifetime;
            map.AdvanceSmoke(next);
            Check(map.Smoke.Count==0 && Seen(next) && VisibleLane(),"expired cloud lingered");

            b.Position=right;

            // Faint overlapping clouds still add up. Expire only the older one.
            map.AddSmoke(origin,next,1);
            map.AddSmoke(origin,next+2,-1);
            map.AdvanceSmoke(next+250);
            Check(!Seen(next+250),"overlapping haze did not accumulate");
            map.AdvanceSmoke(next+SmokeCloud.Lifetime);
            Check(map.Smoke.Count==1 && map.Smoke[0].Side==-1 && Seen(next+SmokeCloud.Lifetime),
                "expiring one cloud lost its neighbour or left stale opacity");

            map.AdvanceSmoke(next+2+SmokeCloud.Lifetime);
            var remote=flat.Size.Mirror(at);
            game.Map.AddSmoke(remote.World(game.Map.Elevation(remote)),game.Ticks,-1);
            for (int i=0;i<70;i++) game.AdvancePoseClock();
            game.Map.AdvanceSmoke(game.Ticks);
            var bank=game.Map.Smoke[0];
            Check(!game.VisibleSmoke(bank),"smoke revealed an unseen event across the map");
            var front=remote-Vector2.right*20;
            foreach (var observer in game.StageCheck(1,Role.Line,front).People)
                observer.Position=observer.Previous=front;
            var core=bank.Center(game.Ticks).Ground();
            Check(game.Map.ClearView(front,1.6f,core,1.6f) && !game.Map.ClearSight(front,1.6f,core,1.6f),
                "cloud core must be opaque on otherwise open ground");
            Check(game.VisibleSmoke(bank),"late observer could not see the rim of an opaque cloud");
            game.Map.BlockSite(remote-Vector2.right*9,4);
            Check(!game.VisibleSmoke(bank),"smoke behind a building was visible");
        }
    }
}
