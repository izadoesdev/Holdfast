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
            ConstructionCrossing(flat);
            BarrierDetour(flat);
            TrenchShift();
            RunnerTrip(flat);
            Approach(flat);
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

        static void TrenchShift()
        {
            var ridge=Vale.Load();
            ridge.props=Array.Empty<Vale.Prop>();
            for (int y=130;y<=160;y++)
            for (int x=20;x<=45;x++)
                ridge.levels[y*(FieldSize.Standard.Width+1)+x]=Mathf.Max(0,y-139)*20;
            var game=new Skirmish(ridge);
            game.StageEncounter(0);
            var map=game.Map;
            var bend=new Vector2(25.5f,139.5f);
            var across=Vector2.right*15;
            var rise=Vector2.up*4;
            map.Excavate(bend+across,bend);
            map.Excavate(bend,bend+rise);
            map.Excavate(bend+rise,bend+rise+across);
            map.Excavate(bend+rise*2,bend+rise*2+across);
            var start=bend+Vector2.right*9;
            var stub=start-rise;
            map.Excavate(stub-Vector2.right*3.25f,stub+Vector2.right*3.25f);
            var squad=game.StageCheck(1,Role.Line,start);
            var group=game.Groups[squad.Id];
            var selected=new System.Collections.Generic.List<Group>{group};
            var posts=new System.Collections.Generic.List<Vector2>();

            void Preview(Vector2 at)
            {
                Check(game.PlanOccupation(selected,at,posts)==squad.People.Length &&
                    posts.Count==squad.People.Length,"missing trench posts");
            }
            void Shift(Vector2 at,bool connected,Vector2? reverse=null,bool closeEnd=false)
            {
                Preview(at);
                Check(game.OccupyTrench(selected,posts,true,Vector2.left*3),"trench shift refused");
                var end=posts[0];
                if (closeEnd)
                {
                    foreach (var post in posts) if (post.x>end.x) end=post;
                    map.Routes.Scenery(end,.5f,Travel.Foot,false);
                }
                bool left=false;
                for (int tick=0;tick<800;tick++)
                {
                    game.Tick();
                    bool settled=true;
                    foreach (var p in squad.People)
                    {
                        Check((p.Position-p.Previous).sqrMagnitude<.36f &&
                            map.Routes.OpenSegment(p.Previous,p.Position,Travel.Foot),"jump or blocked step in trench");
                        left|=map.CutWeight(p.Position)<Battlefield.TrenchFloor ||
                            map.CutWeight((p.Previous+p.Position)*.5f)<Battlefield.TrenchFloor;
                        Check(!connected || !left,$"left cover at {p.Position} towards {p.Goal}");
                        if (closeEnd && p.LastOrder==group.Issued && p.Goal==end && p.HeldUp)
                        {
                            map.Routes.Scenery(end,.5f,Travel.Foot,true);
                            closeEnd=false;
                        }
                        settled&=p.LastOrder==group.Issued && !p.Stalled && p.AtTrench && posts.Contains(p.Goal);
                    }
                    if (reverse is Vector2 back && squad.Leader.Walking && squad.Leader.LastOrder==group.Issued &&
                        squad.Leader.Position.x<bend.x+1)
                    {
                        Preview(back);
                        Check(game.OccupyTrench(selected,posts,true,Vector2.left),"mid-bend reversal refused");
                        reverse=null;
                        continue;
                    }
                    if (!settled) continue;
                    Check(reverse==null,"missed the mid-bend reversal");
                    Check(!closeEnd,"walker ignored a closed post");
                    Check(left!=connected && squad.Heading==Vector2.left && squad.ArrivalOrder==group.Issued,
                        "wrong crossing or lost trench facing");
                    foreach (var p in squad.People)
                        foreach (var q in squad.People)
                            Check(p==q || p.Goal!=q.Goal,"two walkers share one post");
                    return;
                }
                throw new InvalidOperationException("Trench shift stalled towards "+at);
            }

            Preview(start);
            var initialPosts=posts.ToArray();
            Preview(start+Vector2.right*.04f);
            for (int i=0;i<posts.Count;i++) Check(posts[i]==initialPosts[i],"cursor drift reordered trench posts");
            map.Routes.Scenery(initialPosts[1],.75f,Travel.Foot,false);
            Check(game.PlanOccupation(selected,start,posts)==posts.Count && posts.Count>0 &&
                posts[0]==start && !posts.Contains(initialPosts[1]),"preview reused a newly blocked secondary post");
            map.Routes.Scenery(initialPosts[1],.75f,Travel.Foot,true);
            Preview(start);
            Check(posts[1]==initialPosts[1],"reopened secondary post stayed excluded");
            Preview(start+Vector2.right*.24f);
            Check(posts[0]==start+Vector2.right*.25f,"the next trench sample retained the previous approach");
            Preview(start);
            foreach (var p in squad.People) p.Position=p.Previous=p.Goal=posts[p.Slot];
            // Put a returning first slot under the command of the next
            // survivor. Keep the original walkers in the motion grid.
            var recruit=squad.People[0];
            squad.People[0]=new Person("Vacancy",squad,start,recruit.Key,0) { Health=Condition.Dead };
            squad.AdmitRecruit(recruit,game.Ticks);
            Check(squad.Leader!=recruit,"missing acting leader");
            var stations=posts.ToArray();
            Shift(start-Vector2.right*1.5f,true);
            foreach (var p in squad.People)
                Check(p.Goal==stations[p.Slot]-Vector2.right*1.5f,"walkers crossed during a one-post shift");
            Shift(start,true);
            foreach (var p in squad.People) Check(p.Goal==stations[p.Slot],"changed places on the return shift");
            // A clear shortcut between these parallel arms crosses the bank.
            Shift(start+rise,true,start);
            Shift(start+rise,true,closeEnd:true);
            Shift(start+rise-Vector2.right*1.5f,true);
            Shift(start+rise,true);
            Shift(start,true);
            // The next line has no protected link. Reject a stale preview
            // after a footprint closes the target, then use the nearby floor.
            var last=start+rise*2;
            Preview(last);
            map.Routes.Block(last,.5f,Travel.Foot);
            int order=group.Issued;
            Check(!game.OccupyTrench(selected,posts,false) && group.Issued==order,"accepted a blocked trench post");
            Shift(last,false);

            // Six fit only if the middle click leaves enough space at both ends.
            // Two are lost before delivery, leaving their new posts truly vacant.
            Preview(stub);
            var packedPosts=posts.ToArray();
            Preview(stub+Vector2.up*.04f);
            for (int i=0;i<posts.Count;i++) Check(posts[i]==packedPosts[i],"packing reversed the next preview");
            Check(game.OccupyTrench(selected,posts,false),"could not occupy the short stub");
            squad.People[4].ResolveInjury(map,true,0,game.Ticks);
            squad.People[5].ResolveInjury(map,true,0,game.Ticks);
            for (int i=0;i<600;i++) game.Tick();
            var pair=game.StageCheck(1,Role.Sniper,stub-rise);
            selected[0]=game.Groups[pair.Id];
            var body=squad.People[4].Position;
            Check(game.PlanOccupation(selected,body,posts)==2 && posts.Count==2 &&
                posts.TrueForAll(p=>(body-p).sqrMagnitude>=Skirmish.BodyGap*Skirmish.BodyGap),
                "assigned a post still occupied by a casualty");
            Check(group.Present==4 && game.PlanOccupation(selected,stub,posts)==2 && posts.Count==2 &&
                (posts[0].x-stub.x)*(posts[1].x-stub.x)<0,"empty posts stayed reserved after the loss");
            Check(game.OccupyTrench(selected,posts,false),"could not reclaim the two empty posts");
            var wounded=pair.People[1];
            wounded.Wound(true,game.Ticks);
            for (int t=0;t<120 && pair.TrenchOrder<0;t++) game.Tick();
            Check(pair.TrenchOrder>=0 && posts.Contains(wounded.MarchGoal) &&
                wounded.MarchGoal!=pair.Leader.MarchGoal,"wounded walker lost their place during delivery");

            // Restoring the original headcount must not take those places back from the pair.
            for (int slot=4;slot<6;slot++)
                squad.AdmitRecruit(new Person("Relief",squad,stub-rise*2+Vector2.right*slot,10000+slot,slot)
                    { LastOrder=squad.LastOrder },game.Ticks+1);
            game.Headquarters.Receive(new RollCall(squad,game.Ticks+2),game.Ticks+2);
            Check(group.Present==6 && group.Trench.unassigned==2 && !group.Trench.pending,
                "replacement inherited a fallen member's post");
            Check(game.PlanOccupation(selected,stub,posts)>0 && posts.Count==selected[0].Present,
                "replacements reclaimed the pair's posts");

            // The nearer free sample across this footprint requires a climb.
            var closed=start+rise*3;
            map.Excavate(bend+rise*3,bend+rise*3+across);
            map.Routes.Block(closed,1,Travel.Foot);
            var near=game.StageCheck(1,Role.Sniper,closed-Vector2.right*4);
            selected[0]=game.Groups[near.Id];
            Check(game.PlanOccupation(selected,closed,posts)==2 && posts.Count==2 &&
                posts.TrueForAll(p=>p.x<closed.x),"preferred the far bank at a blocked end");
            var reported=selected[0];
            Check(game.PlanOccupation(selected,reported.Position-rise,posts)==2 &&
                game.OccupyTrench(selected,posts,false),"failed to issue a crossing");
            game.UpdateCourse(reported);
            Check(!map.MayShareFloor(closed-rise,closed),"detached cuts shared a floor region");
            map.Excavate(bend+rise*2,bend+rise*3);
            Check(map.MayShareFloor(closed-rise,closed),"the new cut failed to join both floor regions");
            game.UpdateCourse(reported);
            var previous=reported.Position;
            foreach (var point in reported.Course)
            {
                Check(TrenchWalk.Open(map,previous,point),"course still showed the old crossing");
                previous=point;
            }
            Check(previous==reported.Destination,"missing the new approach on the map");
            var link=bend+rise*2.5f;
            var shared=new TrenchWalk();
            var single=new TrenchWalk();
            var batch=new TrenchWalk.PostSearch();
            var course=new System.Collections.Generic.List<Vector2>();
            void CheckJoins(TrenchWalk.Passage expected)
            {
                // Visit the isolated stub between two joins to an off-grid destination.
                var post=bend+rise*2+Vector2.right*2.11f;
                var first=bend+rise*3+Vector2.right*2;
                batch.Prepare(map,post);
                foreach (var origin in new[]{first,stub,closed-Vector2.right*4,first})
                {
                    var fresh=single.PassageTo(map,origin,post,course);
                    Check(fresh==(origin==stub ? TrenchWalk.Passage.Separate : expected) &&
                        shared.PassageTo(map,origin,post,null,batch)==fresh,"shared trench search changed a join");
                    if (fresh!=TrenchWalk.Passage.Clear) continue;
                    var at=origin;
                    foreach (var next in course)
                    {
                        Check(TrenchWalk.Open(map,at,next),"trench search crossed a bank or blocked cell");
                        at=next;
                    }
                    Check(at==post,"trench search missed the off-grid post");
                }
            }
            CheckJoins(TrenchWalk.Passage.Clear);
            CheckJoins(TrenchWalk.Passage.Clear);
            Check(!shared.Plan(map,bend+rise*3,bend+rise*2,null,body:link),"crossed a body closing the link");
            CheckJoins(TrenchWalk.Passage.Clear);
            map.Routes.Scenery(link,1,Travel.Foot,false);
            CheckJoins(TrenchWalk.Passage.Blocked);
            game.UpdateCourse(reported);
            Check(reported.Course.Count==0,"closing the link left the previous course on the map");
            game.UpdateCourse(reported);
            Check(reported.Course.Count==0 && !game.OccupyTrench(selected,posts,false),
                "drew or accepted an exposed shortcut around the closed link");
            map.Routes.Scenery(link,1,Travel.Foot,true);
            CheckJoins(TrenchWalk.Passage.Clear);
            game.UpdateCourse(reported);
            Check(reported.Course.Count>0 && reported.Course[^1]==reported.Destination,
                "reopening the link did not restore the route");
            reported.ClearCourse();
            game.UpdateCourse(reported);
            Check(reported.Course.Count>0 && reported.Course[^1]==reported.Destination,
                "clearing the displayed course hid a valid approach on the same tick");

            // The clicked sample is free, but the only covered approach ends one cell short.
            var farPost=link-Vector2.up*.75f;
            for (int i=-1;i<=1;i++) map.Routes.Scenery(link+Vector2.right*i,0,Travel.Foot,false);
            Check(map.Routes.Free(farPost,Travel.Foot) && game.PlanOccupation(selected,farPost,posts)==2 &&
                posts.Count==2 && posts[0]==link+Vector2.up*.5f,"missed the nearest reachable post behind a closed link");
            for (int i=-1;i<=1;i++) map.Routes.Scenery(link+Vector2.right*i,0,Travel.Foot,true);
            Check(game.PlanOccupation(selected,farPost,posts)==2 && posts.Count==2 && posts[0]==farPost,
                "the rejected post stayed excluded after the link reopened");

            // A failed pickup on the assigned post and a drop elsewhere block different ground.
            wounded.Accept(map,wounded.MarchGoal,pair.TrenchOrder);
            int reportAt=game.Ticks;
            void CheckDrop(Vector2 point,Duty duty,bool free)
            {
                wounded.Position=point;
                wounded.Duty=duty;
                pair.LocalReports[wounded.Slot]=new PersonReport(wounded,++reportAt);
                game.Headquarters.Receive(new RollCall(pair,reportAt),reportAt);
                Check(!game.Groups[pair.Id].Trench.pending && game.PlanOccupation(selected,point,posts)==2 &&
                    posts.Contains(point)==free,"trench preview missed a casualty report at "+point+" / "+duty);
            }
            CheckDrop(wounded.MarchGoal,Duty.Recovering,false);
            CheckDrop(wounded.MarchGoal,Duty.Evacuated,false);
            CheckDrop(farPost,Duty.Evacuated,true);
            CheckDrop(farPost,Duty.Recovering,false);
            CheckDrop(farPost,Duty.Evacuated,true);

            // The helper starts with a direct walk over the bank. A newly
            // completed link must take over before that stale first stride.
            var from=bend+rise+Vector2.right*3;
            var helper=new Section(100,1,Role.Medic,"Helper",from,-1,map,1000).Leader;
            var injured=new Section(101,1,Role.Line,"Patient",from+rise,-1,map,1010).Leader;
            injured.Wound(true);
            helper.Assist(map,injured,tick:game.Ticks);
            Check(injured.Helper==helper && helper.Walking && !helper.FollowingTrench,"expected an open crossing");
            map.Excavate(bend+rise,bend+rise*2);
            int rescueTick=game.Ticks;
            while (rescueTick<game.Ticks+600 && injured.Aid==0)
            {
                map.Routes.NewTick(++rescueTick);
                helper.Previous=helper.Position;
                helper.Step(map,rescueTick);
                Check(TrenchWalk.Open(map,helper.Previous,helper.Position),"helper left the new protected walk");
            }
            Check(injured.Aid>0,"helper never reached the far side of the bend");

            // The usual tight turn is occupied, but there is room to pass
            // through the inside of the elbow in either direction.
            var blocked=bend+Vector2.one*.75f;
            var east=bend+Vector2.right*2;
            var north=bend+Vector2.up*2;
            void Pass(Vector2 a,Vector2 b)
            {
                Check(squad.TrenchPaths.Plan(map,a,b,posts,body:blocked),"no route round an occupied bend");
                foreach (var point in posts)
                {
                    Check(Battlefield.DistanceToLine(blocked,a,point)>=Skirmish.BodyGap &&
                        TrenchWalk.Open(map,a,point),"smoothed through an occupied bend");
                    a=point;
                }
                Check(a==b,"stopped before the occupied bend");
            }
            Pass(east,north);
            Pass(north,east);

            // Resume a stationary post between the guide's order and local delivery.
            var walker=injured.Team.People[1];
            walker.Team.LastOrder=walker.Team.MarchOrder=walker.Team.TrenchOrder=1;
            walker.MarchGoal=walker.Position=north;
            walker.Accept(map,north,1);
            walker.Position=walker.Previous=east;
            walker.Duty=Duty.Resting;
            walker.CheckPassage(map.Routes);
            walker.Team.LastOrder=walker.Team.MarchOrder=walker.Team.TrenchOrder=2;
            walker.MarchGoal=east;
            map.Routes.NewTick(++rescueTick);
            walker.Step(map,rescueTick);
            Check(walker.FollowingTrench && walker.Goal==north,"rest resumed across a bank during radio delivery");
            // Close the bend after departure while both posts remain free.
            map.Routes.Scenery(bend,1.5f,Travel.Foot,false);
            map.Routes.NewTick(++rescueTick);
            walker.Previous=walker.Position;
            walker.Step(map,rescueTick);
            Check(walker.HeldUp && walker.Position==walker.Previous && walker.Goal==north,
                "abandoned the protected route when a bend closed");
            map.Routes.Scenery(bend,1.5f,Travel.Foot,true);
            for (int i=0;i<100 && walker.HeldUp;i++)
            {
                map.Routes.NewTick(++rescueTick);
                walker.Step(map,rescueTick);
            }
            Check(walker.FollowingTrench && walker.Destination==north,"forgot the post when the bend reopened");
        }

        static void RunnerTrip(Vale flat)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var nav=map.Routes;
            var center=new Vector2(25.5f,155.5f);
            game.Complete(new Assignment { Type=Works.Outpost, Side=1, Start=center, End=center });
            var post=game.Sites[^1];
            var door=post.Host.Door;
            var pickup=center+Vector2.right*42;
            game.Company.Personnel=1;
            string error=game.HireRunner(post);
            Check(error==null,"outpost could not hire its own runner: "+error);
            var runner=post.Courier;
            runner.ErrandOrder=runner.Team.LastOrder=1;
            runner.Errand=RunnerLeg.Leaving;
            Check(nav.OpenSegment(door,pickup,Travel.Foot) && runner.Accept(map,pickup,1),"runner refused a clear trip");
            runner.Errand=RunnerLeg.Outbound;

            // Dig after dispatch. The bend leaves both doors off the floor.
            var corner=center+Vector2.right*12;
            var bend=corner+Vector2.up*4;
            map.Excavate(map.TrenchHubs.Find(h=>h.Center==center).Port(1),corner);
            map.Excavate(corner,bend);
            map.Excavate(bend,bend+Vector2.right*22);
            var crossing=bend+Vector2.right*12;
            int tick=0;
            void Walk(Vector2 goal)
            {
                float covered=0;
                bool through=false;
                for (int i=0;i<900 && runner.Walking;i++)
                {
                    if (goal==door && i==Production.TicksPerSecond) nav.Scenery(crossing,1.5f,Travel.Foot,true);
                    nav.NewTick(++tick);
                    runner.Previous=runner.Position;
                    runner.CheckPassage(nav);
                    runner.Step(map,tick);
                    float step=Vector2.Distance(runner.Previous,runner.Position);
                    Check(step<.5f && nav.OpenSegment(runner.Previous,runner.Position,Travel.Foot),
                        "runner jumped or crossed a closed passage");
                    if (TrenchWalk.OnFloor(map,runner.Previous,runner.Position)) covered+=step;
                    through|=(runner.Position-crossing).sqrMagnitude<1;
                }
                Check((runner.Position-goal).sqrMagnitude<.02f && covered>24 && through,
                    "runner missed the bend or the door: "+runner.Trace(nav));
            }
            Walk(pickup);
            Check(!game.Present(game.Company,pickup) && game.NearestArea(Blueprint.Of(Works.Trench),pickup).gap>0,
                "runner falsely extended the build area");
            runner.Errand=RunnerLeg.Returning;
            Check(runner.Accept(map,door,1),"runner refused the return trip");
            nav.Scenery(crossing,1.5f,Travel.Foot,false);
            Walk(door);
            Check(!runner.Inside && runner.Team.Garrison==null && !runner.Walking,"runner took a firing post");
        }

        static void ConstructionCrossing(Vale flat)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Line,new Vector2(25.5f,139.5f));
            var goal=team.Position+Vector2.up*40;
            Check(game.Move(game.Groups[team.Id],goal),"crossing move refused");
            var walker=team.Leader;
            for (int i=0;i<120 && !walker.Walking;i++) game.Tick();
            Check(walker.Walking && walker.OnMarch,"crossing march never started");
            var station=walker.Goal;
            var span=Vector2.right*4;
            var error=game.Commission(Works.Sandbags,walker.Position-span,walker.Position+span);
            Check(error==null,"crossing plan refused "+error);
            Check(walker.Goal==station && walker.Walking,"placing a plan diverted a passing team");
            game.Cancel(game.WorksInProgress[0]);
            for (int i=0;i<900 && walker.Walking;i++) game.Tick();
            Check((walker.Position-goal).sqrMagnitude<1,"team never reached its original destination");
        }

        static void Approach(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*16;
            var team=game.StageCheck(1,Role.Line,start);
            // Reverse both wings relative to the roster. There is no reason
            // for either pair to trade sides on this clear stretch.
            var offsets=new[]{Vector2.zero,new Vector2(2,-1),new Vector2(-2,-1),
                new Vector2(3.5f,-3),new Vector2(-3.5f,-3),new Vector2(0,-4.5f)};
            foreach (var p in team.People)
            {
                p.Position=p.Previous=p.Goal=start+offsets[p.Slot];
                p.Facing=Vector2.down;
            }
            game.Tick();
            var group=game.Groups[team.Id];
            Check(game.Move(group,goal),"open approach refused");
            var leader=team.Leader;
            int braking=0;
            float glance=0;
            for (int t=0;t<400;t++)
            {
                float prior=leader.Velocity.magnitude;
                game.Tick();
                if (team.RearWatch is { Walking:true } back)
                {
                    var motion=game.FriendlyMotion(group,back.Slot,1);
                    Check(motion.DisplayFacing==motion.Facing,"rear glance steered a moving body");
                    var torso=Vector3.zero;
                    var head=Vector3.zero;
                    FieldView.Watch(motion,new FieldView.Individual(back.Key),0,ref torso,ref head);
                    glance=Mathf.Max(glance,Mathf.Abs(torso.y+head.y));
                }
                float speed=leader.Velocity.magnitude;
                if ((leader.Position-goal).sqrMagnitude<1 && speed>.1f && speed<prior-.04f) braking++;
                if (team.LastOrder>0 && Array.TrueForAll(team.People,p=>!p.Walking && p.LastOrder==team.LastOrder)) break;
            }
            Check((leader.Position-goal).sqrMagnitude<.01f && braking>=4,"guide failed to brake into position");
            Check(glance>90,"the moving glance never cleared the shoulder");
            foreach (var p in team.People)
            {
                float side=offsets[p.Slot].x;
                Check(!p.Walking && !p.Stalled && (p.Position-p.MarchGoal).sqrMagnitude<.16f &&
                    (side==0 || (p.Position.x-goal.x)*side>0),"wing crossed or stopped short: "+p.Name);
            }
            for (int t=0;t<60;t++) game.Tick();
            var rear=team.RearWatch;
            Check(rear!=null && rear!=leader && rear.Position.y<leader.Position.y-3,"rear watch missed the tail");
            bool left=false,right=false;
            foreach (var p in team.People)
            {
                var motion=game.FriendlyMotion(group,p.Slot,1);
                Check((Vector2.Dot(motion.DisplayFacing,Vector2.up)<-.7f)==(p==rear) &&
                    motion.DisplayFacing==p.Facing && !motion.Aiming,
                    $"watch at slot {p.Slot}, rear {rear.Slot}, facing {p.Facing}, displayed {motion.DisplayFacing}, aiming {motion.Aiming}");
                if (p==rear) continue;
                left|=p.Position.x<goal.x && motion.DisplayFacing.x<-.3f;
                right|=p.Position.x>goal.x && motion.DisplayFacing.x>.3f;
            }
            Check(left && right,"both wings still looking straight ahead");
            rear.Duty=Duty.Assisting;
            team.WatchStep(game.Ticks+1);
            Check(team.RearWatch!=null && team.RearWatch!=rear &&
                game.FriendlyMotion(group,rear.Slot,1).WatchSeconds==0,"helper kept the watch");
            rear.Duty=Duty.Waiting;
            Check(game.Move(group,goal+Vector2.up*8,arrival:Vector2.right),"directed arrival refused");
            for (int t=0;t<320;t++) game.Tick();
            Check(team.ArrivalOrder==group.Issued && team.RearWatch==null &&
                Array.TrueForAll(team.People,p=>Vector2.Dot(game.FriendlyMotion(group,p.Slot,1).DisplayFacing,
                    Vector2.right)>.97f),"watch overrode explicit facing");
        }

        static void BarrierDetour(Vale flat)
        {
            var map=new Battlefield(flat);
            var nav=map.Routes;
            var center=new Vector2(28,153);
            var span=new Vector2(3,4);
            var normal=new Vector2(.8f,-.6f);
            var a=center-span;
            var b=center+span;
            var start=center-normal*8;
            var goal=center+normal*8;
            var walker=new Section(1,1,Role.Line,"Detour",start,-1,map,100).Leader;
            walker.Position=walker.Previous=start;
            Check(nav.OpenSegment(start,goal,Travel.Foot) && walker.Accept(map,goal,1),"no clear approach");

            int tick=0;
            void Step()
            {
                nav.NewTick(++tick);
                walker.Previous=walker.Position;
                walker.Step(map,tick);
                Check((walker.Position-walker.Previous).sqrMagnitude<.36f &&
                    nav.OpenSegment(walker.Previous,walker.Position,Travel.Foot) &&
                    Battlefield.DistanceToLine(walker.Position,a,b)>.6f,"walker jumped or clipped through sandbags");
            }

            // A light sideways push in a queue must not steer the braking stride.
            while (tick<6) Step();
            var incoming=walker.Velocity;
            walker.Headway=0;
            walker.Steering=Vector2.Perpendicular(incoming).normalized*.25f;
            Step();
            Check(walker.Walking && walker.Velocity.normalized==incoming.normalized &&
                walker.Velocity.sqrMagnitude<incoming.sqrMagnitude &&
                walker.Position==walker.Previous+walker.Velocity*Skirmish.Step,"lost braking stride in queue");
            walker.Headway=1;
            walker.Steering=Vector2.zero;

            // Finish a diagonal wall while a walker is following the original straight route.
            while (tick<12) Step();
            Check(walker.Position!=start && nav.OpenSegment(walker.Position,goal,Travel.Foot),"approach stalled");
            map.Fence(Works.Sandbags,a,b);
            var cap=b+span.normalized*.18f;
            Check(!nav.Free(center+span.normalized*.125f,Travel.Foot),"gap between sandbags");
            Check(!nav.OpenSegment(cap-normal*2,cap+normal*2,Travel.Foot),"walked through sandbag end");
            Check(!nav.OpenSegment(walker.Position,goal,Travel.Foot) &&
                !nav.OpenSegment(start,goal,Travel.Wheel),"completed wall still passable");
            var path=new System.Collections.Generic.List<Vector2>();
            Check(nav.Plan(goal,start,Travel.Foot,path) && path.Count>1,"no detour in route preview");
            var from=goal;
            foreach (var to in path)
            {
                Check(nav.OpenSegment(from,to,Travel.Foot),"preview cuts through wall");
                from=to;
            }
            Check((from-start).sqrMagnitude<.25f,"preview stopped short of destination");
            while (tick<700 && walker.Walking) Step();
            Check(!walker.Walking && !walker.Stalled && (walker.Position-goal).sqrMagnitude<.25f,
                "walker failed to reroute around completed wall");

            // A usable slot can share its metre cell with a blocked centre.
            // Starting, stopping and spawning there must all use the same side.
            var mid=center+Vector2.up*17;
            map.Fence(Works.Sandbags,mid-Vector2.right*6,mid+Vector2.right*6);
            foreach (int side in new[]{-1,1})
            {
                var outward=Vector2.up*side;
                var slot=mid+outward*.9f;
                var opposite=mid-outward*.9f;
                Check(nav.Free(slot,Travel.Foot) && map.Sheltered(slot) &&
                    !nav.Free(mid+outward*.45f,Travel.Foot),"wall clearance consumed usable shelter");
                Check(nav.Nearest(mid+outward*.1f,Travel.Foot,out var edge) &&
                    nav.OpenSegment(slot,edge,Travel.Foot),"wall construction displaced walker to far side");
                var team=new Section(2,1,Role.Line,"Muster",slot,-1,map,110);
                foreach (var person in team.People)
                    Check(nav.OpenSegment(slot,person.Position,Travel.Foot),"muster split across wall");
                Check(nav.Plan(slot,opposite,Travel.Foot,path),"could not leave a wall slot");
                from=slot;
                foreach (var to in path)
                {
                    Check(nav.OpenSegment(from,to,Travel.Foot),"slot detour cut a corner");
                    from=to;
                }
                Check(from==opposite,"could not reach the opposite slot");
            }

            var helper=new Section(3,1,Role.Medic,"Helper",mid-Vector2.up*.7f,-1,map,120).Leader;
            var injured=new Section(4,1,Role.Line,"Patient",mid+Vector2.up*.7f,-1,map,130).Leader;
            injured.Wound(true);
            nav.NewTick(1);
            helper.Assist(map,injured);
            helper.Step(map,1);
            Check(injured.Helper==helper && injured.Aid==0 && helper.Walking,"treated a patient through a wall");
            for (int t=2;t<600 && injured.Aid==0;t++)
            {
                nav.NewTick(t);
                helper.Previous=helper.Position;
                helper.Step(map,t);
                Check(nav.OpenSegment(helper.Previous,helper.Position,Travel.Foot),"helper cut through the wall");
            }
            Check(injured.Aid>0 && helper.Position.y>mid.y,"helper never walked around to the patient");

            var wire=center-Vector2.right*12;
            var traps=center+Vector2.right*12;
            map.Fence(Works.Wire,wire-Vector2.up*2,wire+Vector2.up*2);
            map.Fence(Works.TankTraps,traps-Vector2.up*2,traps+Vector2.up*2);
            Check(!nav.Free(wire,Travel.Foot) && nav.Free(wire,Travel.Wheel),"wire travel modes changed");
            Check(nav.Free(traps,Travel.Foot) && !nav.Free(traps,Travel.Wheel),"tank trap travel modes changed");
        }

        static void MarchSurface(Vale flat)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var start=new Vector2(155.5f,15.5f);
            var goal=new Vector2(155.5f,41.5f);
            map.Fence(Works.Sandbags,new Vector2(159,15),new Vector2(159,40));
            Check(map.OnRoad(new Vector2(150,26)) && !map.OnRoad(start),"southern road mask misaligned");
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
            var mask=new byte[FieldSize.Standard.Width*FieldSize.Standard.Height/8];
            string original=flat.roads;
            int Parallel(int length)
            {
                for (int y=51;y<=54;y++)
                for (int x=292;x<292+length;x++)
                {
                    int cell=y*FieldSize.Standard.Width+x;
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
            long Plan(Routes routes,Travel mode,System.Collections.Generic.List<Vector2> points)
            {
                routes.NewTick();
                long before=routes.Expanded;
                Check(routes.Plan(start,goal,mode,points) && routes.Expanded>before,"did not search the "+mode+" guide");
                return routes.Expanded-before;
            }
            void Compare(Routes edited,Routes reference,Travel mode)
            {
                long cells=Plan(edited,mode,path), other=Plan(reference,mode,expected);
                Check(cells==other,$"{mode} guide expanded {cells} vs {other} cells after terrain change");
                Check(path.Count==expected.Count,$"{mode} guide returned {path.Count} vs {expected.Count} points");
                for (int i=0;i<path.Count;i++) Check(path[i].Equals(expected[i]),"guide changed the route");
                Check(edited.Largest==reference.Largest,"stale guide after terrain change");
            }
            void Wall(Routes routes,bool remove)
            {
                for (int y=32;y<80;y++)
                    routes.Scenery(new Vector2(51.5f,y+.5f),.51f,Travel.Foot,remove);
            }
            Plan(nav,Travel.Foot,path);
            Wall(nav,false);
            Wall(fresh,false);
            Compare(nav,fresh,Travel.Foot);
            Wall(nav,true);
            Wall(fresh,true);
            var clear=new Routes();
            clear.Block(barrier,2,Travel.Foot);
            Compare(nav,clear,Travel.Foot);

            // The detour exists only during Around. The whole strip starts unmarked.
            var west=new Vector2(80.5f,128.5f);
            var east=west+Vector2.right*32;
            var middle=(west+east)*.5f;
            clear.NewTick();
            Check(clear.OpenSegment(west,east,Travel.Foot) &&
                clear.Around(west,east,middle,Vector2.right,Travel.Foot,path,pedestrian:true) && path.Count>1 &&
                clear.OpenSegment(east,west,Travel.Foot),"temporary pedestrian lost or left in a clear strip");
            var diagonal=west+Vector2.one*32;
            var corner=west+new Vector2(16,15);
            clear.Scenery(corner,0,Travel.Foot,false);
            Check(!clear.OpenSegment(west,diagonal,Travel.Foot) && !clear.OpenSegment(diagonal,west,Travel.Foot),
                "foot route clipped the blocked side of a block corner");
            clear.Scenery(corner,0,Travel.Foot,true);
            Check(clear.OpenSegment(west,diagonal,Travel.Foot),"cleared block corner stayed closed");
            clear.Wall(middle-Vector2.up,middle+Vector2.up);
            Check(!clear.OpenSegment(west,east,Travel.Foot) && !clear.OpenSegment(east,west,Travel.Foot),
                "wall across an unmarked strip did not stop walkers");

            // An obstacle just west of x=24 changes wheel clearance in the
            // next block. Only nav previews before the obstacle goes in.
            start=new Vector2(9.5f,23.5f);
            goal=new Vector2(52.5f,22.5f);
            var edge=new Vector2(23.5f,20.5f);
            foreach (var routes in new[]{nav,fresh,clear})
            {
                routes.Block(new Vector2(26.5f,23.5f),.51f,Travel.Wheel);
                if (routes==nav) Plan(routes,Travel.Wheel,path);
                routes.Scenery(edge,.51f,Travel.Wheel,false);
            }
            Compare(nav,fresh,Travel.Wheel);

            // Unlike clear, fresh planned with the obstacle in place. A stale
            // guide can change the return route even with equal search work.
            fresh.Scenery(edge,.51f,Travel.Wheel,true);
            clear.Scenery(edge,.51f,Travel.Wheel,true);
            start=new Vector2(52.5f,20.5f);
            goal=new Vector2(6.5f,27.5f);
            Compare(fresh,clear,Travel.Wheel);

            // Along the north edge the entire drive goes through the second
            // piece of each split block. Its first piece has no way inside.
            int top=nav.Size.Height;
            var gate=new Vector2(67.5f,top-4.5f);
            for (int x=0;x<96;x++)
                nav.Scenery(new Vector2(x+.5f,gate.y),0,Travel.Wheel,false);
            for (int y=1;y<=4;y++) nav.Block(new Vector2(95.5f,top-y+.5f),0,Travel.Wheel);
            start=new Vector2(4.5f,top-2.5f);
            goal=new Vector2(90.5f,start.y);
            nav.Block(new Vector2(39.5f,start.y),0,Travel.Wheel);
            Plan(nav,Travel.Wheel,path);
            var outside=gate-Vector2.up*2;
            Check(!nav.Reachable(start,outside,Travel.Wheel),"a split block joined parallel roads");
            nav.Scenery(gate,0,Travel.Wheel,true);
            Check(nav.Reachable(start,outside,Travel.Wheel),"a new opening missed the second road");

            // Two exits from the corner, one per block. Each can bypass the
            // other, but shutting both in one edit must isolate the corner.
            start=new Vector2(1.5f,3.5f);
            goal=new Vector2(13.5f,3.5f);
            var low=new Vector2(7.5f,3.5f);
            var high=low+Vector2.up*8;
            for (int x=0;x<8;x++) clear.Block(new Vector2(x+.5f,15.5f),0,Travel.Foot|Travel.Wheel);
            for (int y=0;y<15;y++)
                if (y!=3 && y!=11) clear.Block(new Vector2(7.5f,y+.5f),0,Travel.Foot|Travel.Wheel);
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                Check(clear.Reachable(start,goal,mode),"corner exits blocked");
                clear.NewTick();
                Check(clear.Around(start,goal,low,Vector2.right,mode,path,pedestrian:true) && path.Count>1 &&
                    clear.OpenSegment(start,goal,mode),"temporary detour lost a gate or left it blocked");
                clear.Scenery(low,0,mode,false);
                Check(!clear.OpenSegment(start,goal,mode) && clear.Reachable(start,goal,mode),"lost the second exit");
                clear.Scenery(low,0,mode,true);
                Check(clear.Reachable(start,goal,mode),"lost access after opening the first exit");
                clear.Scenery(low,0,mode,false);
                clear.Scenery(high,0,mode,false);
                Check(!clear.Reachable(start,goal,mode) && !clear.NearestReachable(start,goal,mode,out _,1),
                    "two closed exits kept each other reachable");
                clear.Scenery(high,0,mode,true);
                Check(clear.Reachable(start,goal,mode) && clear.Plan(start,goal,mode,path),"reopened exit stayed cut off");
                clear.NewTick();
                int searches=clear.Searches;
                Check(!clear.Around(start,goal,high,Vector2.right,mode,path,pedestrian:true) && path.Count==0 &&
                    clear.Searches==searches && clear.Reachable(start,goal,mode),"last exit misclassified or left blocked");
            }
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
            Check(leader.StepsLeft==1,"long route did not queue");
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
            Check(before>0 && before<full && path.Count>1,"fixture missed a partially explored detour");
            int ticks=0,slice=nav.WalkSlice;
            while (nav.Expanded<2*full)
            {
                // Changes in crowd size must not discard or restart waiting orders.
                long expanded=nav.Expanded;
                nav.NewTick(ticks+2,(ticks&1)==0 ? 180 : 6);
                ++ticks;
                Check(nav.WalkSlice==slice && nav.FootSpent<=slice,"crowd size changed foot scheduling");
                Check(nav.Expanded>expanded,"queued search stalled");
            }
            Check(nav.Expanded==2*full,$"resumed search repeated or skipped cells: {nav.Expanded}, full {full}, searches {nav.Searches}, ticks {ticks}");
            Check(leader.StepsLeft>=path.Count && squad.People[1].StepsLeft>1,"did not finish deferred paths");
            Check(nav.Searches==2,"followers repeated their leader's search");
            Check(!cancelled.Walking && cancelled.LastOrder==2,"old route replaced a new order");
            Check(!tired.Walking && tired.Position==stop,"queue completion restarted a cancelled walk");

            // A post must use the exact walkable
            // endpoint from the preview, even when it closes during the search.
            var post=path[^1];
            Check(nav.Free(post,Travel.Foot) && !nav.OpenSegment(start,post,Travel.Foot),
                "expected a walkable post across the wall");
            map.Excavate(start-Vector2.up*3,start+Vector2.up*3);
            map.Excavate(post-Vector2.up*3,post+Vector2.up*3);
            var guard=new Section(2,-1,Role.Line,"Posts",start,-1,map,120).Leader;
            guard.Team.LastOrder=guard.Team.MarchOrder=guard.Team.TrenchOrder=1;
            guard.MarchGoal=post;
            var edge=guard.Previous=guard.Position=start+Vector2.right*.6f;
            nav.NewTick(100);
            Check(guard.Accept(map,post,1),"post order refused");
            Check(guard.StepsLeft==1 && !guard.FollowingTrench,"post route did not queue: "+guard.Trace(nav));
            guard.Step(map,100);
            Check(guard.Position==edge && guard.InTrench && !guard.AtTrench &&
                !guard.KeepsTrench(map,edge+Vector2.right*.15f) && guard.KeepsTrench(map,edge+Vector2.up*.15f),
                "pending route allowed a step or a shove up the bank");
            nav.Scenery(post,0,Travel.Foot,false);
            nav.NewTick(101);
            Check(guard.HeldUp && guard.Destination==post,"queued approach ignored a closed post");
            nav.Scenery(post,0,Travel.Foot,true);
            for (int tick=102;tick<=300 && guard.Position==edge;tick++)
            {
                nav.NewTick(tick);
                guard.Step(map,tick);
            }
            Check(guard.Position!=edge && guard.StepsLeft>1 && guard.Destination==post && !guard.Stalled,
                "reopened post never released the walker onto the detour");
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
