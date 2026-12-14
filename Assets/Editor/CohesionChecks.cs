using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class CohesionChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Cohesion: "+message);
        }

        public static void Run()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            MarchSurface(flat);
            Recovery(flat);
            ResidentOrders(flat);
            GuideEdits();
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*78;
            var squad=game.StageCheck(1,Role.Line,start);
            var group=game.Groups[squad.Id];
            var people=squad.People;
            Check(people.Length==6,"expected a six-person line squad");
            var tail=people[5];
            tail.Position=tail.Previous=tail.Goal=start-Vector2.up*19;
            var nav=game.Map.Routes;
            // A three-metre opening after a long, clear approach.
            for (int x=1;x<51;x++)
                if (Mathf.Abs(x-25)>1) nav.Block(new Vector2(x+.5f,191.5f),.6f,Travel.Foot);
            game.Tick();
            Check(game.Move(group,goal),"move refused");
            int sampled=0, together=0;
            for (int t=0;t<1600;t++)
            {
                game.Tick();
                float left=float.MaxValue,right=float.MinValue,depth=0;
                foreach (var p in people)
                {
                    Check((p.Position-p.Previous).sqrMagnitude<1,"jump by "+p.Name);
                    Check(nav.OpenSegment(p.Previous,p.Position,Travel.Foot),"crossed blocked ground");
                    left=Mathf.Min(left,p.Position.x);
                    right=Mathf.Max(right,p.Position.x);
                    depth=Mathf.Max(depth,Mathf.Abs(p.Position.y-squad.Position.y));
                }
                float progress=squad.Position.y-start.y;
                if (progress>24 && progress<42)
                {
                    sampled++;
                    if (depth<9 && right-left>4 && right-left<11) together++;
                }
                if (squad.LastOrder>0 && (squad.Position-goal).sqrMagnitude<1 &&
                    Array.TrueForAll(people,p=>!p.Walking && p.Duty==Duty.Waiting)) break;
            }
            Check(sampled>40 && together>.7f*sampled,$"regrouped on {together}/{sampled} open-ground ticks");
            foreach (var p in people)
            {
                Check(!p.Walking && !p.Stalled && (p.Position-goal).sqrMagnitude<49,"left behind: "+p.Name);
                foreach (var q in people)
                    if (q!=p) Check((p.Position-q.Position).sqrMagnitude>1,"bunched on arrival");
            }

            // Simulate displacement after completion. The old order can be
            // resumed, but a subsequent explicit hold must cancel the return.
            tail.Position-=Vector2.up*12;
            for (int t=0;t<50;t++) game.Tick();
            Check(tail.Walking && tail.Destination==tail.Goal,"no automatic return to station");
            int old=squad.LastOrder;
            game.Stop(group);
            for (int t=0;t<180;t++) game.Tick();
            Check(squad.LastOrder>old && tail.LastOrder==squad.LastOrder && !tail.Walking,"hold superseded");
            var held=tail.Position;
            for (int t=0;t<100;t++) game.Tick();
            Check((tail.Position-held).sqrMagnitude<.01f && !tail.Walking,"regroup overwrote hold");
        }

        static void MarchSurface(Vale flat)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var start=new Vector2(3.5f,98.5f);
            var goal=new Vector2(29.5f,98.5f);
            map.Fence(Works.Sandbags,new Vector2(3,102),new Vector2(28,102));
            Check(map.OnRoad(new Vector2(14,94)) && !map.OnRoad(start),"west road mask misaligned");
            var squad=game.StageCheck(1,Role.Line,start);
            Check(game.GroundFor(squad)==MarchGround.Road,"no friendly march preference");
            var report=new Sighting(991,0,"Scout",start+Vector2.right*34,Vector2.left,Role.Line);
            game.Headquarters.Contacts[report.Key]=report;
            Check(game.GroundFor(squad)==MarchGround.Cover,"nearby report did not override road");
            game.Headquarters.Contacts.Clear();
            squad.People[1].Seen=report;
            Check(game.GroundFor(squad)==MarchGround.Cover,"local contact ignored");
            squad.People[1].Seen=null;

            int Walk(MarchGround ground)
            {
                var walkers=new Section(1,1,Role.Line,"March",start,-1,map,100);
                var guide=walkers.Leader;
                walkers.LastOrder=walkers.MarchOrder=1;
                guide.MarchGoal=goal;
                guide.Position=guide.Previous=start;
                walkers.PreferredGround=ground;
                Check(guide.Accept(map,goal,1),"march refused");
                int samples=0;
                for (int tick=1;tick<=700 && guide.Walking;tick++)
                {
                    guide.Previous=guide.Position;
                    guide.CheckPassage(map.Routes);
                    guide.Step(map,tick);
                    Check(map.Routes.OpenSegment(guide.Previous,guide.Position,Travel.Foot),"invalid lane change");
                    if (ground==MarchGround.Road ? map.OnRoad(guide.Position) : map.Sheltered(guide.Position))
                        samples++;
                }
                Check((guide.Position-goal).sqrMagnitude<.25f && !guide.Stalled,"lane overrode destination");
                return samples;
            }
            int road=Walk(MarchGround.Road), cover=Walk(MarchGround.Cover);
            Check(road>30 && cover>30,$"preferred terrain ticks: road {road}, cover {cover}");

            // Beyond the local steering radius, only a sustained strip pays
            // for a detour. A short patch must not draw the walker off course.
            start=new Vector2(280.5f,45.5f);
            goal=start+Vector2.right*88;
            var mask=new byte[Battlefield.Width*Battlefield.Height/8];
            string original=flat.roads;
            int Parallel(int length)
            {
                for (int y=51;y<=54;y++)
                for (int x=292;x<292+length;x++)
                {
                    int cell=y*Battlefield.Width+x;
                    mask[cell>>3]|=(byte)(1<<(cell&7));
                }
                flat.roads=Convert.ToBase64String(mask);
                map=new Battlefield(flat);
                Check(map.Routes.OpenSegment(start,goal,Travel.Foot),"parallel-road fixture obstructed");
                return Walk(MarchGround.Road);
            }
            try
            {
                Check(Parallel(10)==0,"detoured for a short road fragment");
                Check(Parallel(68)>100,"missed a faster parallel road");
            }
            finally { flat.roads=original; }
        }

        // A wall across several block boundaries changes diagonal links
        // even in blocks that contain no edited cells.
        static void GuideEdits()
        {
            var nav=new Routes();
            var fresh=new Routes();
            var start=new Vector2(3.5f,3.5f);
            var goal=new Vector2(99.5f,99.5f);
            var path=new System.Collections.Generic.List<Vector2>();
            var expected=new System.Collections.Generic.List<Vector2>();
            var barrier=new Vector2(18.5f,18.5f);
            nav.Block(barrier,2,Travel.Foot);
            fresh.Block(barrier,2,Travel.Foot);
            Check(nav.Plan(start,goal,Travel.Foot,path),"could not prime diagonal guide");
            void Wall(Routes routes,bool remove)
            {
                for (int y=32;y<80;y++)
                    routes.Scenery(new Vector2(51.5f,y+.5f),.51f,Travel.Foot,remove);
            }
            void Compare(Routes reference)
            {
                nav.NewTick();
                reference.NewTick();
                Check(nav.Plan(start,goal,Travel.Foot,path) && reference.Plan(start,goal,Travel.Foot,expected) &&
                    nav.Largest==reference.Largest && path.Count==expected.Count,"stale guide after terrain change");
                for (int i=0;i<path.Count;i++) Check(path[i]==expected[i],"guide changed the route");
            }
            Wall(nav,false);
            Wall(fresh,false);
            Compare(fresh);
            Wall(nav,true);
            var clear=new Routes();
            clear.Block(barrier,2,Travel.Foot);
            Compare(clear);
        }

        static void ResidentOrders(Vale flat)
        {
            var map=new Battlefield(flat);
            var nav=map.Routes;
            var start=new Vector2(54.5f,155.5f);
            var goal=start+Vector2.right*16;
            // Close as the crow flies, but a long walk around the end of a wall.
            for (int y=-155;y<=180;y++) nav.Block(start+new Vector2(8,y),.51f,Travel.Foot);
            var squad=new Section(1,-1,Role.Line,"Queue",start,-1,map,100);
            squad.LastOrder=squad.MarchOrder=1;
            var leader=squad.Leader;
            leader.Facing=Vector2.up;
            foreach (var p in squad.People)
            {
                p.Position=start-Vector2.right*p.Slot;
                Check(nav.OpenSegment(p.Position,start,Travel.Foot),"fixture starts behind an obstacle");
                p.MarchGoal=goal;
                Check(p.Accept(map,goal,1) && p.Walking,"did not accept a queued order");
            }
            Check(nav.FootSpent==Routes.FootBudget,"long route did not pause on budget");
            leader.Step(map,1);
            Check(leader.Position.x>start.x && leader.Facing.x>0,"no movement on the order tick");
            var cancelled=squad.People[2];
            cancelled.Accept(map,cancelled.Position,2);
            var tired=squad.People[3];
            var stop=tired.Position;
            tired.Fatigue=.92f;
            tired.Step(map,1);
            Check(tired.Duty==Duty.Resting && !tired.Walking && tired.Position==stop,
                "a cancelled search kept an exhausted walker moving");
            // A simultaneous route preview uses its own scratch space.
            var path=new System.Collections.Generic.List<Vector2>();
            long before=nav.Expanded;
            Check(nav.Plan(start,goal,Travel.Foot,path),"preview failed during resident search");
            long full=nav.Expanded-before;
            Check(full>11731,"fixture no longer exercises a huge single search: "+full);
            int ticks=0;
            do
            {
                nav.NewTick(ticks+2);
                Check(nav.FootSpent<=Routes.FootBudget,"foot searches exceeded the tick limit");
            } while (nav.FootSpent==Routes.FootBudget && ++ticks<60);
            Check(nav.Expanded==2*full,$"resumed search repeated or skipped cells: {nav.Expanded}, full {full}, searches {nav.Searches}, ticks {ticks}");
            Check(ticks<60 && leader.StepsLeft>=path.Count && squad.People[1].StepsLeft>1,"did not finish deferred paths");
            Check(nav.Searches==2,"followers repeated their leader's search");
            Check(!cancelled.Walking && cancelled.LastOrder==2,"old route replaced a new order");
            Check(!tired.Walking && tired.Position==stop,"queue completion restarted a cancelled walk");
        }

        static void Recovery(Vale flat)
        {
            var map=new Battlefield(flat);
            var goal=new Vector2(25.5f,157.5f);
            var squad=new Section(1,1,Role.Line,"Recovery",goal-Vector2.up*22,-1,map,100);
            var tail=squad.People[5];
            var guide=squad.Leader;
            squad.LastOrder=squad.MarchOrder=1;
            tail.MarchGoal=goal;
            // Leave the goal cell free but isolate it, so a free-cell test
            // alone would repeatedly send the walker back to the same edge.
            for (int i=-6;i<=6;i++)
            for (int side=-6;side<=6;side+=12)
            {
                map.Routes.Block(goal+new Vector2(i,side),.51f,Travel.Foot);
                map.Routes.Block(goal+new Vector2(side,i),.51f,Travel.Foot);
            }
            Check(tail.Accept(map,goal,1) && tail.Short,"expected a partial route");
            int tick=0;
            void Advance(int count)
            {
                for (int i=0;i<count;i++)
                {
                    map.Routes.NewTick();
                    tail.Previous=tail.Position;
                    tail.CheckPassage(map.Routes);
                    tail.Step(map,++tick);
                    Check(map.Routes.OpenSegment(tail.Previous,tail.Position,Travel.Foot),"crossed sealed perimeter");
                }
            }
            Advance(400);
            Check(!tail.Walking && tail.Short,"did not settle short");
            var edge=tail.Position;
            int failures=map.Routes.Failures;
            Advance(300);
            Check(tail.Position==edge && map.Routes.Failures==failures,"kept probing unreachable ground");

            guide.Position=guide.Goal=guide.MarchGoal=goal+Vector2.up*9;
            guide.LastOrder=1;
            Advance(700);
            Check(!tail.Walking && (tail.Position-guide.Position).sqrMagnitude<5 &&
                tail.Goal==goal && tail.Short,"did not regroup beside settled peer");
            var spot=tail.Position;
            Advance(300);
            Check(spot==tail.Position && !tail.Walking,"oscillated between peer and station");

            // Routes only adds blocks. Swap in the identical clear terrain
            // without replacing the walker or reissuing the order.
            map=new Battlefield(flat);
            Advance(300);
            Check(!tail.Walking && !tail.Short && (goal-tail.Position).sqrMagnitude<.01f,
                "did not resume original order after obstruction cleared");

            // A blocked queue has no terrain revision. Hold headway at zero
            // through a stall, then let the delayed retry clear it.
            tail.Position=goal-Vector2.up*18;
            tail.Headway=0;
            for (int i=0;i<460 && !tail.Stalled;i++) Advance(1);
            Check(tail.Stalled && !tail.Walking,"queue did not enter backoff");
            tail.Headway=1;
            Advance(350);
            Check(!tail.Stalled && !tail.Walking && (goal-tail.Position).sqrMagnitude<.01f,
                "did not catch up after queue cleared");

            var patient=squad.People[1];
            tail.Position=goal-Vector2.up*14;
            patient.Position=tail.Position+Vector2.right;
            patient.Health=Condition.Injured;
            tail.Assist(map,patient,null,tick);
            Advance(60);
            Check(patient.Helper==tail && patient.Aid>0 && tail.Duty==Duty.Assisting,
                "regroup interrupted aid");
        }
    }
}
