using System;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class CohesionChecks
    {
        public static void Run()
        {
            var flat=CheckTerrain.Flat();
            ConstructionCrossing(flat);
            BarrierDetour(flat);
            WallCrossing(flat);
            TrenchShift();
            AutomaticPosts(flat);
            SharedTrench(flat);
            CoveredRoute(flat);
            ShownWay(flat);
            OccupiedPost(false);
            OccupiedPost(true);
            LostPlace(flat);
            RunnerTrip(flat);
            Approach(flat);
            MarchSurface(flat);
            MarchBearing(flat);
            BrushedEdge(flat);
            SkirtHull(flat);
            OccupiedBend();
            SettledCrossing(flat);
            StreetEscort();
            WallSection();
            NearWall(flat);
            GroupCover(flat);
            RiflesAgainstCarrier(flat);
            DrawnFront();
            RetreatStays();
            MountAndRoll();
            RideRoundWater();
            AskedRide();
            RideOut();
            BoxedIn();
            WayClearAgain();
            RifleOnTheMarch();
            ScreenedRun(flat);
            OpenRun(flat);
            WoundedMarch(flat);
            PastCover();
            RisingStride(flat);
            LoadedRush();
            CostlyAdvance(flat);
            LocalStep();
            StaysAtVehicle();
            LookGone();
            ReportedContact();
            ReportedBehindBank();
            OneWayToShot();
            InterruptedMarch();
            RestingWounded();
            GatherMarch();
            ArmorWait();
            Recovery(flat);
            ResidentOrders(flat);
            GuideEdits();
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*78;
            var (squad,group)=game.Stage(1,Role.Line,start);
            var people=squad.People;
            Require(people.Length==6,"expected a six-person line squad");
            var tail=people[5];
            tail.Put(start-Vector2.up*19);
            var nav=game.Map.Routes;
            // A three-metre opening after a long, clear approach.
            for (int x=1;x<51;x++)
                if (Mathf.Abs(x-25)>1) nav.Block(new Vector2(x+.5f,191.5f),.6f,Travel.Foot);
            game.Tick();
            Require(game.Move(group,goal),"move refused");
            int sampled=0, together=0, spread=0;
            for (int t=0;t<1600;t++)
            {
                game.Tick();
                float left=float.MaxValue,right=float.MinValue,depth=0;
                foreach (var p in people)
                {
                    Require((p.Position-p.Previous).sqrMagnitude<1,"jump by "+p.Name);
                    Require(nav.OpenSegment(p.Previous,p.Position,Travel.Foot),"crossed blocked ground");
                    left=Mathf.Min(left,p.Position.x);
                    right=Mathf.Max(right,p.Position.x);
                    depth=Mathf.Max(depth,Mathf.Abs(p.Position.y-squad.Position.y));
                }
                float progress=squad.Position.y-start.y;
                if (progress>24 && progress<42)
                {
                    sampled++;
                    int spaced=0;
                    foreach (var p in people)
                        if (Array.TrueForAll(people,q=>p==q || (q.Position-p.Position).sqrMagnitude>=2.8f*2.8f)) spaced++;
                    if (spaced>=4) spread++;
                    if (depth<9 && right-left>4 && right-left<11) together++;
                }
                if (squad.LastOrder>0 && (squad.Position-goal).sqrMagnitude<1 &&
                    Array.TrueForAll(people,p=>!p.Walking && p.Duty==Duty.Waiting)) break;
            }
            Require(spread>.5f*sampled,$"open march spread on {spread}/{sampled} ticks");
            Require(sampled>40 && together>.7f*sampled,$"regrouped on {together}/{sampled} open-ground ticks");
            foreach (var p in people)
            {
                Require(!p.Walking && !p.Stalled && (p.Position-goal).sqrMagnitude<49,"left behind: "+p.Name);
                foreach (var q in people)
                    if (q!=p) Require((p.Position-q.Position).sqrMagnitude>1,"bunched on arrival");
            }

            // Simulate displacement after completion. The old order can be
            // resumed, but a subsequent explicit hold must cancel the return.
            tail.Position-=Vector2.up*12;
            game.AdvanceTicks(50);
            Require(tail.Walking && tail.Destination==tail.Goal,"no automatic return to station");
            int old=squad.LastOrder;
            game.Stop(group);
            game.AdvanceTicks(180);
            Require(squad.LastOrder>old && tail.LastOrder==squad.LastOrder && !tail.Walking,"hold superseded");
            var held=tail.Position;
            game.AdvanceTicks(100);
            Require((tail.Position-held).sqrMagnitude<.01f && !tail.Walking,"regroup overwrote hold");
        }

        static void NearWall(Vale flat)
        {
            var game=new Skirmish(flat);
            var mid=new Vector2(200.2f,211.5f);
            game.Map.Fence(Works.Sandbags,mid-Vector2.up*8,mid+Vector2.up*8);
            var at=mid-Vector2.right*4;
            var (squad,group)=game.Stage(1,Role.Line,at-Vector2.right*24);
            game.Tick();
            var places=new System.Collections.Generic.List<Place>();
            Require(game.PlacesAt(group,at,places,new(),Vector2.right),"no cover preview");
            Require(game.Move(group,at,arrival:Vector2.right),"wall approach refused");
            game.AdvanceTicks(480);
            Require((squad.Position-at).sqrMagnitude<.1f,"leader left the click");
            int screened=0;
            foreach (var post in places)
            {
                var man=squad.People[post.Slot];
                Require((post.At-man.Position).sqrMagnitude<.25f,"wall forecast differed from arrival");
                if (man.Position.x<mid.x && game.Map.AtBags(man.Position)) ++screened;
            }
            Require(screened>=4,"missed the narrow strip beside the click");
        }

        // The line there is less than half the road there, so only the road shows that riding is quicker.
        static void RideRoundWater()
        {
            var game=new Skirmish(Vale.Load(District.Fallujah),new MatchRules(BattleMode.TownControl),3);
            var (_,rifles)=game.Stage(1,Role.Line,new Vector2(216.2f,461.2f));
            var (_,truck)=game.Stage(1,Role.Hauler,new Vector2(191.1f,477.5f));
            var places=new System.Collections.Generic.List<MovePlace>();
            game.MovePlaces(new[]{truck,rifles},new Vector2(572.5f,570.5f),Vector2.right,places);
            game.PlanRides(places);
            Require(places[1].Ride==places[0],"rifles walked the long way round with a truck beside them");
        }

        // Ordered alone, a squad takes the truck standing idle beside it. The truck stays where it let them out, and does not
        // leave at all if they are told to run instead.
        static void AskedRide()
        {
            foreach (bool run in new[]{false,true})
            {
                var game=CheckTerrain.Flat().Duel(seed:17);
                var park=game.Map.Size.Center;
                var goal=park+Vector2.right*300;
                var (_,truck)=game.Stage(1,Role.Hauler,park);
                var (squad,rifles)=game.Stage(1,Role.Line,park-Vector2.right*16);
                game.Tick();
                var places=new System.Collections.Generic.List<MovePlace>();
                var lent=new System.Collections.Generic.List<MovePlace>();
                var front=game.MovePlaces(new[]{rifles},goal,Vector2.right,places);
                game.PlanRides(places,lent:lent);
                Require(lent.Count==1 && lent[0].Unit==truck && places[0].Ride==lent[0],"the idle truck was not asked for a ride");
                var drop=lent[0].TravelOrder(places,front,false);
                drop.Value=1;
                Require(LanStateChecks.Transfer(game,game,places[0].TravelOrder(places,front,false)).Apply(game).Ok &&
                    LanStateChecks.Transfer(game,game,drop).Apply(game).Ok,"asked ride refused");
                var parked=truck.Position;
                if (run)
                {
                    Require(new BattleOrder(Request.Move,rifles,flag:true) { Point=goal }.Apply(game).Ok,"run refused");
                    game.Wait(()=>false,20);
                    Require((truck.Position-parked).magnitude<2 && squad.Carrier==null,"the asked truck drove off with nobody aboard");
                }
                else
                {
                    Require(game.Wait(()=>squad.Carrier==null && !squad.HasPassenger && Skirmish.At(squad.Position,places[0].Point),120),
                        "the asked truck did not bring the squad");
                    var stopped=truck.Position;
                    game.Wait(()=>false,20);
                    Require((truck.Position-stopped).magnitude<2 && (stopped-goal).magnitude<60,"the asked truck did not stay where it let them out");
                    Require(game.CanHaul(truck),"the asked truck takes no supply orders afterwards");
                }
                Require(new BattleOrder(Request.Hold,truck).Apply(game).Ok && game.Wait(()=>truck.Holding,20),"hold refused");
                var (_,others)=game.Stage(1,Role.Line,truck.Position-Vector2.right*16);
                game.Tick();
                game.MovePlaces(new[]{others},goal+Vector2.right*250,Vector2.right,places);
                game.PlanRides(places,lent:lent);
                Require(lent.Count==0 && places[0].Ride==null,"a truck told to hold was asked for a ride");
            }
        }

        static void MountAndRoll()
        {
            var game=CheckTerrain.Flat().Duel(seed:17);
            var park=game.Map.Size.Center;
            var (_,truck)=game.Stage(1,Role.Hauler,park);
            var (left,a)=game.Stage(1,Role.Line,park-Vector2.right*16);
            var (right,b)=game.Stage(1,Role.Line,park+Vector2.up*18);
            var (_,extra)=game.Stage(1,Role.Line,park-Vector2.up*18);
            var units=new[]{truck,a,b,extra};
            var places=new System.Collections.Generic.List<MovePlace>();
            var (_,second)=game.Stage(1,Role.IFV,park+Vector2.right*18);
            var hash=game.StateHash();
            Vector2 Plan(float distance,params Group[] selection)
            {
                var front=game.MovePlaces(selection,park+Vector2.right*distance,Vector2.right,places,wing:30);
                game.PlanRides(places);
                return front;
            }
            Plan(400,extra,second,truck,a,b);
            Require(places.Count(p=>p.Ride==places[1])==1 && places.Count(p=>p.Ride==places[2])==2,
                "three squads failed to share two carriers");
            Plan(150,truck,a);
            Require(places[1].Ride==places[0],"rifles walked to a nearby town despite a quicker ride");
            Plan(40,units);
            Require(places.TrueForAll(p=>p.Ride==null),"short move kept a previous pickup");
            var heading=Plan(400,units);
            Require(game.StateHash()==hash && places[1].Ride==places[0] && places[2].Ride==places[0] &&
                places[3].Ride==null && places[1].Point!=places[2].Point,"ride preview changed play or overbooked the truck");
            foreach (int i in new[]{1,2,0,3})
            {
                var order=LanStateChecks.Transfer(game,game,places[i].TravelOrder(places,heading,false));
                Require(order.Apply(game).Ok,"mixed move refused "+order.Kind);
            }
            Require(extra.Boarding==null && extra.Destination==places[3].Point &&
                game.Wait(()=>left.Riding!=null && right.Riding!=null,90) &&
                game.Wait(()=>left.Carrier==null && right.Carrier==null &&
                    left.Destination==places[1].Point && right.Destination==places[2].Point,180),
                "the riders lost their separate posts or the last squad missed its walk");
        }

        // Ordered off together, they get out beside their own place and the vehicle goes on to its own.
        static void RideOut()
        {
            (Skirmish game,Section carrier,Group vehicle,Section squad,Group rifles,MovePlace own,MovePlace post) Set(Role role)
            {
                var game=CheckTerrain.Flat().Duel(seed:17);
                var park=game.Map.Size.Center-Vector2.right*150;
                var (carrier,vehicle)=game.Stage(1,role,park);
                var (squad,rifles)=game.Stage(1,Role.Line,park-Vector2.right*16);
                game.Tick();
                var places=new System.Collections.Generic.List<MovePlace>();
                var front=game.MovePlaces(new[]{vehicle,rifles},park+Vector2.right*300,Vector2.right,places);
                game.PlanRides(places);
                Require(places[1].Ride==places[0],role+" left the squad to walk 300 m");
                foreach (int i in new[]{1,0})
                    Require(LanStateChecks.Transfer(game,game,places[i].TravelOrder(places,front,false)).Apply(game).Ok,"ride refused");
                Require(game.Wait(()=>carrier.Drop!=null && carrier.Leader.Velocity.sqrMagnitude>1,60),role+" never left with them");
                return (game,carrier,vehicle,squad,rifles,places[0],places[1]);
            }
            bool Out(Section squad) => squad.Carrier==null && !squad.HasPassenger;
            foreach (var role in new[]{Role.IFV,Role.Hauler})
            {
                var (game,carrier,vehicle,squad,_,own,post)=Set(role);
                var stop=carrier.Drop.Point;
                Require(stop==game.DoorStop(vehicle,own.Point,post.Point),role+" stopped elsewhere than the ride was planned for");
                Require(game.Wait(()=>Out(squad),90) && (carrier.Position-stop).sqrMagnitude<1,role+" let them out before the stop");
                Require((squad.Position-post.Point).magnitude<=Vector2.Distance(own.Point,post.Point)+Routes.WreckSize(carrier).x*2,
                    role+" let them out farther off than its own place");
                Require(game.Wait(()=>Skirmish.At(squad.Position,post.Point) && Skirmish.At(carrier.Position,own.Point),90),
                    $"{role} at {carrier.Position}, {squad.Role} at {squad.Position}: not in their own places {own.Point}, {post.Point}");
            }
            {
                // The first round on a quiet road. They are out as fast as brakes and doors allow, and everybody goes on.
                var (game,carrier,vehicle,squad,_,own,post)=Set(Role.IFV);
                game.AdvanceTicks(100);
                Require(!Out(squad),"out before anything happened");
                carrier.Leader.TakeCover(game.Ticks);
                float limit=vehicle.TransferSeconds(squad.People.Length,game.Of(1),carrier.Position)+
                    2*carrier.Leader.Velocity.magnitude/VehicleLibrary.ServiceBrake;
                Require(game.Wait(()=>Out(squad),Mathf.CeilToInt(limit)),$"still aboard {limit:F0} s after the first round");
                Require((squad.Position-post.Point).sqrMagnitude>50*50,"the driver went on under fire");
                Require(game.Wait(()=>Skirmish.At(squad.Position,post.Point) &&
                    Skirmish.At(carrier.Position,own.Point),200),
                    $"a round on the way ended their order: {squad.Position} to {squad.Destination} for {post.Point} ({squad.Response}), {carrier.Position} to {carrier.Destination} for {own.Point} ({carrier.Response}, {carrier.PausedFor})");
            }
            {
                // Sent off while somebody shoots at them, they drive out of it.
                var (game,carrier,_,squad,_,_,_)=Set(Role.IFV);
                carrier.Drop.Quiet=false;
                for (int t=0;t<100;t++) { carrier.Leader.TakeCover(game.Ticks); game.Tick(); }
                Require(!Out(squad) && !squad.Dismounting,"they got out in the fire they were driving out of");
            }
            {
                // Another place on the way counts at once.
                var (game,carrier,vehicle,squad,rifles,_,_)=Set(Role.IFV);
                var back=carrier.Position-Vector2.right*120;
                Require(game.DropOff(vehicle,new(){rifles},back,back,null,false)==null &&
                    game.Wait(()=>Out(squad),120) && (squad.Position-back).sqrMagnitude<20*20,"a new place on the way was not taken");
            }
        }

        // A lane closed behind him leaves no room at the ramp. He drives out of it and lets them out there.
        static void BoxedIn()
        {
            var game=CheckTerrain.Flat().Duel(seed:17);
            var at=game.Map.Size.Center;
            var (carrier,vehicle)=game.Stage(1,Role.IFV,at);
            var (squad,rifles)=game.Stage(1,Role.Line,at-carrier.Leader.Facing*16);
            game.Tick();
            Require(game.Board(rifles,vehicle)==null && game.Wait(()=>squad.Riding==carrier && !squad.Dismounting,90),"did not board");
            game.AdvanceTicks(60);
            var ahead=carrier.Leader.Facing;
            var across=Vector2.Perpendicular(ahead);
            var half=Routes.WreckSize(carrier);
            foreach (int side in new[]{-1,1})
                game.Map.Fence(Works.Sandbags,at-ahead*(half.x+.6f)+across*(side*(half.y+.9f)),at+ahead*30+across*(side*(half.y+.9f)));
            game.Map.Fence(Works.Sandbags,at-ahead*(half.x+.6f)-across*(half.y+.9f),at-ahead*(half.x+.6f)+across*(half.y+.9f));
            Require(!game.ExitSpots(carrier,squad,stackalloc Vector2[squad.People.Length],false),"the lane leaves room at the ramp");
            Require(game.Unload(vehicle)==null && game.Wait(()=>squad.Carrier==null,90),
                $"still aboard at {carrier.Position-at}: {carrier.Response}");
        }

        // In a lane with one way out, somebody stood before him a moment ago and has gone since. Asked again, he walks
        // out in one go instead of starting and stopping on a step that is free.
        static void WayClearAgain()
        {
            var game=CheckTerrain.Flat().Duel(seed:17);
            var at=game.Map.Size.Center;
            var walker=game.StageCheck(1,Role.Line,at).Leader;
            foreach (int side in new[]{-1,1})
                game.Map.Fence(Works.Sandbags,at+new Vector2(-2,side*1.1f),at+new Vector2(10,side*1.1f));
            game.Map.Fence(Works.Sandbags,at+new Vector2(-2,-1.1f),at+new Vector2(-2,1.1f));
            game.Tick();
            void Set(string field,object value) => typeof(Person).GetField(field,
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(walker,value);
            walker.Position=walker.Previous=walker.Goal=at;
            Set("closedStep",at+Vector2.right*.8f);
            Set("closedUntil",game.Ticks+400);
            Set("retries",5);
            var goal=at+Vector2.right*20;
            int starts=0;
            bool walked=false;
            for (int t=0;t<20*Production.TicksPerSecond && (walker.Position-goal).magnitude>1;t++)
            {
                if (t%Production.TicksPerSecond==0 && !walker.Walking) walker.Accept(game.Map,goal,walker.LastOrder);
                game.Tick();
                if (walker.Walking && !walked) ++starts;
                walked=walker.Walking;
            }
            Require((walker.Position-goal).magnitude<=1 && starts==1,$"{(walker.Position-goal).magnitude:F1} m short after {starts} starts on a clear way");
            Require(walker.Trace(game.Map.Routes).Contains("(retries 0)"),"old hold-ups still slow the next try: "+walker.Trace(game.Map.Routes));
        }

        // They march across the front of a squad that fires at them. Whoever wants to fire back stops for it. A slow step or a crawl
        // is no reason to raise the rifle and lower it again at the next: it comes up for a shot far more often than for nothing.
        static void RifleOnTheMarch()
        {
            int shots=0,flicks=0;
            foreach (int far in new[]{70,110})
            for (int seed=0;seed<8;seed++)
            {
                var game=CheckTerrain.Flat().Duel(seed:seed);
                var at=game.Map.Size.Center;
                var (squad,unit)=game.Stage(1,Role.Line,at-Vector2.right*60);
                game.StageCheck(-1,Role.Line,at+Vector2.up*far);
                game.Tick();
                Require(game.Move(unit,at+Vector2.right*60),"the march was refused");
                // Since when each has his rifle up, or -1 once he has fired.
                var raised=new int[squad.People.Length];
                game.Wait(()=>
                {
                    foreach (var p in squad.People)
                    {
                        var pose=new Motion(p,1,game.Ticks);
                        ref int up=ref raised[p.Slot];
                        if (pose.Firing) { if (up>=0) ++shots; up=-1; }
                        else if (!pose.Aiming)
                        {
                            if (up>0 && game.Ticks-up<=Production.TicksPerSecond/2) ++flicks;
                            up=0;
                        }
                        else if (up==0) up=game.Ticks;
                    }
                    return false;
                },60);
            }
            Require(shots>=3*flicks,$"rifles came up {flicks} times for less than half a second without a shot, and {shots} times for one");
        }

        static void DrawnFront()
        {
            var game=CheckTerrain.Flat().Duel();
            game.StageEncounter(0);
            var middle=new Vector2(400,320);
            var units=new System.Collections.Generic.List<Group>();
            for (int i=-1;i<=1;i++)
                units.Add(game.Stage(1,Role.Line,middle+new Vector2(-50,14*i)).group);
            game.Tick();
            var places=new System.Collections.Generic.List<MovePlace>();
            var hash=game.StateHash();
            foreach (int wing in new[]{20,10})
            {
                game.MovePlaces(units,middle,Vector2.right,places,wing:wing);
                for (int i=0;i<places.Count;i++)
                    Require(places[i].Point==middle+Vector2.up*((i-1)*wing) && places[i].Refusal==null &&
                        places[i].Places.Count==units[i].Present,"drag missed a squad or its individual places");
                units.Reverse();
                game.MovePlaces(units,middle,Vector2.up,places,wing:wing);
                Require(places.TrueForAll(p=>p.Point.y==middle.y) && game.StateHash()==hash,
                    "turning the line changed play or failed to turn the ranks");
                units.Reverse();
            }
            game.Map.Fence(Works.Sandbags,middle-Vector2.up*24,middle+Vector2.up*24);
            hash=game.StateHash();
            var posts=new System.Collections.Generic.Dictionary<Group,Vector2> { [units[0]]=middle+Vector2.up*35 };
            game.MovePlaces(units,middle,Vector2.right,places,posts:posts);
            Require(places[0].Point==posts[units[0]] && places[0].Places.Count==units[0].Present &&
                game.StateHash()==hash,"a street assignment lost its forecast to the formation");
            var front=game.MovePlaces(units,middle,Vector2.right,places,wing:20);
            foreach (var p in places)
            {
                Require(Mathf.Abs(p.Point.y-middle.y-20*(units.IndexOf(p.Unit)-1))<=10 &&
                    System.Linq.Enumerable.Any(p.Places,m=>m.CoverFront==front),"a squad left its stretch of wall");
                Require(game.DirectedMove(p.Unit,p.Point,false,front,p.Escort)==null && p.Unit.Destination==p.Point,
                    "issued a different point than the one drawn");
            }
        }

        // Pulled out of a fight, a squad shoots from where it gets to. It is not sent back up on its own for a better shot.
        static void RetreatStays()
        {
            var land=Vale.Load(District.Foundry);
            foreach (int seed in new[]{ 1,2,4 })
            {
                var game=land.Duel(seed:seed);
                game.StageEncounter(seed);
                var near=game.Map.Size.Center+new Vector2((seed%3-1)*60,(seed/3)*50-20);
                Require(game.Map.Routes.NearestReachable(near,near,Travel.Foot,out var at,30),"no ground for the squad");
                var squad=game.StageCheck(1,Role.AntiArmor,at);
                Vector2 foe=default;
                for (int i=0;i<96 && foe==default;i++)
                {
                    var toward=at+(Vector2)(Quaternion.Euler(0,0,i%24*15)*Vector2.right)*(80-i/24*15);
                    if (game.Map.Size.Inside(toward) && game.Map.Routes.NearestReachable(toward,toward,Travel.Foot,out var open,6) &&
                        game.Map.ClearSight(open,2,at,2,smoke:false)) foe=open;
                }
                game.StageCheck(-1,Role.Line,foe);
                game.AdvanceSeconds(5);
                var unit=game.Groups[squad.Id];
                Require(new BattleOrder(Request.Withdraw,unit).Apply(game).Ok,"retreat refused");
                int order=unit.Issued;
                Require(!game.Wait(()=>unit.Issued!=order,120),$"walked off again after Retreat, start {seed}: {unit.Destination}");
            }
        }

        // Rifles alone watch a carrier they can't hurt, from cover, and shoot who gets out. Beside a launcher they stay behind.
        static void RiflesAgainstCarrier(Vale flat)
        {
            var mid=new Vector2(200,211);
            (Skirmish game,Section squad,Group unit,Section carrier) Scene(float behind)
            {
                var game=flat.Duel(thorn:Faction.Union);
                game.Map.Fence(Works.Sandbags,mid-Vector2.up*10,mid+Vector2.up*10);
                var (squad,unit)=game.Stage(1,Role.Line,mid-Vector2.right*behind);
                foreach (var p in squad.People) p.BlastAmmo=0;
                return (game,squad,unit,game.StageQuiet(-1,Role.IFV,mid+Vector2.right*94));
            }
            BattleOrder Attack(Section target,params Group[] teams) => new(Request.ForceTarget,value:target.Leader.Key,flag:true){Teams=new(teams)};
            int Behind(Section s) => s.People.Count(p=>p.CoveredFrom(s.Field,mid+Vector2.right*94,p.Position));
            bool Reported(Skirmish game,Section target) =>
                game.Headquarters.Contacts.TryGetValue(target.Leader.Key,out var seen) && Sighting.Recent(seen.At,-1,game.Ticks);

            var (game,squad,unit,carrier)=Scene(18);
            var (riders,load)=game.Stage(-1,Role.Line,carrier.Position+Vector2.right*12);
            var hull=game.Desk(-1).Units[carrier.Id];
            foreach (var s in new[]{carrier,riders}) { s.NextReport=game.Ticks; game.Desk(-1).Units[s.Id].Busy=false; }
            var home=Array.ConvertAll(squad.People,p=>p.Position);
            game.Tick();
            Require(game.Board(load,hull)==null && game.Wait(()=>riders.Riding==carrier && riders.People.All(p=>p.Aboard),60),"nobody got into the carrier");
            // The first of them may be behind the bags already, because of the men who got in. The order finds all of them in the open.
            foreach (var p in squad.People) p.Put(home[p.Slot]);
            var receipt=Attack(carrier,unit).Apply(game);
            Require(receipt.Ok && receipt.Directed==1 && receipt.Detail.Contains(Section.NoWeaponForIt) && unit.Order==Intent.Move && squad.Watching,
                $"rifles sent alone at a carrier: {receipt.Error} {receipt.Detail}, {unit.Order}");
            Require(game.Wait(()=>!squad.AwaitingOrder(unit) && !squad.MembersInTransit,90) && Behind(squad)*2>squad.People.Length &&
                squad.Response==Section.NoWeaponForIt,$"no cover taken: {Behind(squad)} behind the bags, {squad.Position}, '{squad.Response}'");
            int rounds=squad.People.Sum(p=>p.Ammo);
            game.AdvanceTicks(20*Production.TicksPerSecond,()=>Require(squad.Watching && Reported(game,carrier),$"lost the carrier at {game.Seconds:F0} s"));
            Require(squad.People.Sum(p=>p.Ammo)==rounds,"rifles fired at closed armour");
            string card=unit.DescribeActivity(out var detail);
            Require(detail is Group.ActivityDetail.Idle or Group.ActivityDetail.Contact,$"the card can't say why they stand there: {card}");
            Require(game.Unload(hull)==null && game.Wait(()=>squad.People.Any(p=>p.Target?.Team==riders && p.FireUntil>game.Ticks),40) &&
                squad.ForcedTarget?.Key==carrier.Leader.Key,"nobody fired at the men who got out, or the carrier was forgotten");

            // Out of their own sight until they get there. The one who showed it to them is gone.
            (game,squad,unit,carrier)=Scene(140);
            var scouts=game.StageQuiet(1,Role.Scout,carrier.Position+new Vector2(-20,60));
            foreach (var p in scouts.People) p.Facing=(carrier.Position-p.Position).normalized;
            game.AdvanceSeconds(1);
            Require(Attack(carrier,unit).Apply(game).Ok,"rifles refused a carrier somebody else sees");
            foreach (var p in scouts.People) p.Health=Condition.Dead;
            bool lost=false;
            Require(game.AdvanceUntil(120*Production.TicksPerSecond,()=>!squad.AwaitingOrder(unit) && !squad.MembersInTransit,()=>lost|=!Reported(game,carrier)) &&
                lost && squad.Watching && Behind(squad)*2>squad.People.Length,$"forgot the carrier on the way: {squad.Position}, lost {lost}, '{squad.Response}'");
            game.AdvanceSeconds(3);
            Require(Reported(game,carrier),"arrived without a view of it");

            // Told to stay, they watch from where they are.
            (game,squad,unit,carrier)=Scene(18);
            game.Stop(unit);
            game.AdvanceSeconds(3);
            int issued=unit.Issued;
            Require(Attack(carrier,unit).Apply(game).Ok && unit.Issued==issued && squad.Watching,"Hold was broken for a look, or the look refused");

            // With somebody who can hurt it, that one goes and the rifles stay behind.
            foreach (var role in new[]{Role.AntiArmor,Role.Tank})
            {
                (game,squad,unit,carrier)=Scene(18);
                var (hunter,mate)=game.Stage(1,role,squad.Position+Vector2.up*16);
                issued=unit.Issued;
                receipt=Attack(carrier,unit,mate).Apply(game);
                Require(receipt.Ok && receipt.Directed==1 && receipt.Left=="No suitable weapon selected" && hunter.ForcedTarget?.Key==carrier.Leader.Key &&
                    unit.Issued==issued && !squad.ForcedTarget.HasValue,$"{role} and rifles: {receipt.Error}{receipt.Detail}");
            }
        }

        static void GroupCover(Vale flat)
        {
            var game=new Skirmish(flat);
            var mid=new Vector2(200,211);
            var start=mid-Vector2.right*55;
            var selection=new System.Collections.Generic.List<Group>();
            foreach (var role in new[]{Role.Line,Role.Tank,Role.Guard,Role.Medic,Role.Tank})
            {
                var s=game.StageCheck(1,role,start+Vector2.up*((selection.Count-2)*13));
                selection.Add(game.Groups[s.Id]);
            }
            game.Map.Fence(Works.Sandbags,mid-Vector2.up*14,mid+Vector2.up*14);
            game.Tick();
            var a=new System.Collections.Generic.List<MovePlace>();
            var b=new System.Collections.Generic.List<MovePlace>();
            var hash=game.StateHash();
            var front=game.MovePlaces(selection,mid,Vector2.right,a);
            selection.Reverse();
            game.MovePlaces(selection,mid,front,b);
            Require(game.StateHash()==hash && front==Vector2.right,"preview changed play or the dragged front");
            Require((a[1].Point-a[4].Point).sqrMagnitude>=144,"tanks crowded the same lane");
            float tip=Mathf.Max(a[0].Point.x,a[2].Point.x);
            foreach (var place in a)
                if (place.Unit.Role==Role.Tank)
                {
                    Require(place.Point.x+Routes.WreckSize(place.Unit.Stats).x<=tip,"hull ahead of its infantry");
                    Require(Mathf.Min((place.Point-a[0].Point).sqrMagnitude,(place.Point-a[2].Point).sqrMagnitude)<=400,
                        "a tank lost the squad beside it");
                }
            var used=new System.Collections.Generic.List<Vector2>();
            for (int j=0;j<selection.Count;j++)
            {
                var p=a[j];
                var reverse=b[selection.Count-1-j];
                Require(p.Refusal==null && p.Point==reverse.Point && p.Escort==reverse.Escort,
                    "selection order changed a group destination");
                int sheltered=0;
                foreach (var man in p.Places)
                {
                    if (man.CoverFront==front) sheltered++;
                    foreach (var at in used) Require((man.At-at).sqrMagnitude>=.5f*.5f,"duplicate post");
                    foreach (var hull in a)
                    {
                        if (hull.Unit.Stats.Human) continue;
                        var d=man.At-hull.Point;
                        var half=Routes.WreckSize(hull.Unit.Stats);
                        Require(Mathf.Abs(d.x)>=half.x+.5f || Mathf.Abs(d.y)>=half.y+.5f,"post under hull");
                        Require(d.x<=0 || d.x>=half.x+6 || Mathf.Abs(d.y)>=d.x*Mathf.Tan(25*Mathf.Deg2Rad),
                            "post in front of gun");
                    }
                    used.Add(man.At);
                }
                if (p.Unit.Role is Role.Line or Role.Guard)
                    Require(sheltered>=2,"one squad claimed the whole wall");
            }
        }

        static void WallSection()
        {
            foreach (int end in new[]{-1,1})
            {
                var vale=CheckTerrain.Flat();
                vale.props=new[]{new Vale.Prop { model="PostOffice",x=210,z=211+end*6,size=1,radius=4 }};
                var game=new Skirmish(vale);
                var mid=new Vector2(200,211);
                game.Map.Fence(Works.Sandbags,mid-Vector2.up*6,mid+Vector2.up*6);
                var team=game.StageCheck(1,Role.Line,mid-Vector2.right*35);
                game.Tick();
                Require(game.Move(game.Groups[team.Id],mid),"wall order refused");
                game.AdvanceTicks(650);
                foreach (var p in team.People)
                {
                    Require(!p.Walking && p.Position.x<mid.x && game.Map.AtBags(p.Position),"missed the near side of the wall");
                    if (p.MemberRole==Role.Guard)
                        Require((p.Position.y-mid.y)*end < -5,"gunner took the blocked end");
                    int partners=0;
                    foreach (var q in team.People)
                    {
                        if (p==q) continue;
                        float gap=(q.Position-p.Position).magnitude;
                        Require(gap>=1 && (gap<=1.5f || gap>=3),"wall pair spacing");
                        if (gap<=1.5f) ++partners;
                    }
                    Require(partners==1,"missing wall partner");
                }
            }
            var shortWall=new Skirmish(CheckTerrain.Flat());
            var wall=new Vector2(150,221);
            shortWall.Map.Fence(Works.Sandbags,wall-Vector2.up*2,wall+Vector2.up*2);
            var ditch=wall-Vector2.right*5;
            shortWall.Map.Excavate(ditch-Vector2.up*5,ditch+Vector2.up*5);
            var squad=shortWall.StageCheck(1,Role.Line,wall-Vector2.right*35);
            shortWall.Tick();
            Require(shortWall.Move(shortWall.Groups[squad.Id],wall),"short wall order refused");
            shortWall.AdvanceTicks(650);
            int atBags=0;
            foreach (var p in squad.People)
            {
                Require(!p.Walking && p.Sheltered,"left outside both the short wall and the trench");
                if (shortWall.Map.AtBags(p.Position)) ++atBags;
            }
            Require(atBags==4,"did not fill the short wall before the trench");
            var compact=new Skirmish(CheckTerrain.Flat());
            compact.Map.Fence(Works.Sandbags,wall-Vector2.up*3,wall+Vector2.up*3);
            var line=compact.StageCheck(1,Role.Line,wall-Vector2.right*30);
            compact.Tick();
            var forecast=new System.Collections.Generic.List<Place>();
            Require(compact.PlacesAt(compact.Groups[line.Id],wall,forecast,new(),Vector2.right) &&
                forecast.Count==line.People.Length,"short frontage lost a man");
            foreach (var post in forecast)
            {
                int close=0;
                foreach (var mate in forecast)
                    if ((post.At-mate.At).sqrMagnitude<=9) close++;
                Require(close<=4,"a fifth man crowded a short wall");
            }
        }

        static void ScreenedRun(Vale flat)
        {
            var drill=new Skirmish(flat);
            var map=drill.Map;
            var start=new Vector2(25.5f,139.5f);
            map.Fence(Works.Sandbags,start+Vector2.right,start+Vector2.right+Vector2.up*8);
            var squad=new Section(1,1,Role.Line,"Screen",start,-1,map,500);
            var p=squad.Leader;
            p.Previous=p.Position=squad.StepOff=start;
            p.Sheltered=map.Sheltered(start);
            squad.LastOrder=squad.RunOrder=squad.MarchOrder=1;
            p.MarchGoal=squad.Destination=start+Vector2.up*55;
            Require(p.Sheltered && p.Accept(map,p.MarchGoal,1),"no covered departure");
            var landing=(start+Vector2.up*18).World(0);
            drill.SmokeThrows.Add((p,new Grenade(start.World(0),landing,1,0)));
            squad.CheckScreen(drill,0);
            Require(squad.Screen==Section.ScreenPhase.Growing,"ignored the throw from cover");
            drill.SmokeThrows.Clear();
            squad.CheckScreen(drill,1);
            Require(squad.Screen==Section.ScreenPhase.None,"still waiting for an interrupted throw");
            map.AddSmoke(landing,1,1);
            for (int tick=1;tick<=60;tick++)
            {
                map.Routes.NewTick(tick);
                map.AdvanceSmoke(tick);
                squad.CheckScreen(drill,tick);
                p.Step(map,tick);
                if (map.Smoke[0].Radius(tick)<SmokeCloud.MaxRadius)
                    Require(p.Position==start && p.Walking,"left before the screen filled");
            }
            Require(p.Position.y>start.y+.4f,"missed the screen");
            int clear=1+SmokeCloud.Lifetime;
            map.AdvanceSmoke(clear);
            squad.CheckScreen(drill,clear);
            Require(squad.Screen==Section.ScreenPhase.None,"missed the end of the screen");

            // The wings can round the ends while the centre goes over.
            // Both wings must still pass through the screen.
            var game=flat.Encounter();
            var home=game.Map.Size.Center;
            var goal=home+Vector2.right*54;
            foreach (var at in new[]{home,goal})
                game.Map.Fence(Works.Sandbags,at+Vector2.right*1.2f-Vector2.up*6,at+Vector2.right*1.2f+Vector2.up*6);
            var (team,unit)=game.Stage(1,Role.Line,home-Vector2.right*9);
            game.Tick();
            Require(game.Move(unit,home),"approach to the first wall refused");
            for (int t=0;t<400 && (t<60 || Array.Exists(team.People,m=>m.Walking || m.Stance==Stance.Stand));t++) game.Tick();
            Require(game.SmokeOrder(unit,home+Vector2.right*18,true)==null && game.Move(unit,goal,true),
                "screened crossing refused");
            bool left=false,right=false,waiting=false;
            int through=0,over=0;
            for (int t=0;t<450 || t<600 && Array.Exists(team.People,m=>m.Walking);t++)
            {
                game.Tick();
                if (team.Advancing && game.SmokeThrows.Count>0 && game.Map.Smoke.Count==0)
                {
                    waiting=true;
                    Require(team.Screen==Section.ScreenPhase.Growing && team.Leader.Sheltered,
                        $"left cover before smoke landed at {game.Ticks}, {team.Screen}, {team.Position}");
                }
                foreach (var m in team.People)
                {
                    var nav=game.Map.Routes;
                    if (m.Climbing)
                    {
                        Require(nav.ClearLink(m.WallLink) && m.ClimbTicks>0 && !m.CanShoot &&
                            Battlefield.DistanceToLine(m.Position,m.WallLink.From,m.WallLink.To)<.001f,
                            "left the crossing or fired on the crest");
                        over|=1<<m.Slot;
                    }
                    else if (m.LandedAt==game.Ticks)
                        Require(nav.Free(m.Position,Travel.Foot),"landed in the wall");
                    else Require(nav.OpenSegment(m.Previous,m.Position,Travel.Foot),"cut through the wall");
                    if (m.Previous.x<home.x+1.2f && m.Position.x>=home.x+1.2f)
                    {
                        left|=m.Position.y>home.y+6;
                        right|=m.Position.y<home.y-6;
                    }
                    foreach (var cloud in game.Map.Smoke)
                        if (cloud.Opacity(game.Ticks)>=.25f && (cloud.Center(game.Ticks).Ground()-m.Position).sqrMagnitude<9)
                            through|=1<<m.Slot;
                }
            }
            Require(waiting,"the run never overlapped the smoke throw");
            Require(left && right,"sent both wings around the same end of the wall");
            Require(over!=0,"sent the centre the long way round");
            Require(through==(1<<team.People.Length)-1,"missed the screen after rounding the wall");
            Require(Array.TrueForAll(team.People,m=>m.Sheltered && m.Position.x>goal.x-3),"lost the far wall");
        }

        static void OpenRun(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var squad=game.StageCheck(1,Role.Line,start);
            game.Tick();
            var forecast=new System.Collections.Generic.List<Place>();
            var end=start+Vector2.up*130;
            Require(game.PlacesAt(game.Groups[squad.Id],end,forecast,new()) && forecast.Count==squad.People.Length,
                "missing open run forecast");
            Require(game.Move(game.Groups[squad.Id],end,true),"open run refused");
            int samples=0, together=0;
            for (int t=0;t<900;t++)
            {
                game.Tick();
                float advance=squad.Leader.Position.y-start.y;
                if (advance<20 || advance>110) continue;
                float first=float.MinValue,last=float.MaxValue;
                foreach (var p in squad.People)
                {
                    first=Mathf.Max(first,p.Position.y);
                    last=Mathf.Min(last,p.Position.y);
                }
                ++samples;
                if (first-last>=9 && first-last<=12) ++together;
            }
            Require(samples>0 && together>=.9f*samples,$"running file lost its spacing ({together}/{samples})");
            Require(Array.TrueForAll(squad.People,p=>!p.Walking && (p.Position-p.MarchGoal).sqrMagnitude<4),
                "runner failed to settle at his post");
            foreach (var place in forecast)
            {
                var man=squad.People[place.Slot];
                Require((place.At-man.Position).sqrMagnitude<.25f,"open file left its preview");
                foreach (var other in squad.People)
                    if (man!=other) Require((man.Position-other.Position).magnitude>=Skirmish.OpenInterval-.5f,
                        "open file closed up at the halt");
            }

            var second=game.StageCheck(1,Role.Line,start);
            game.Tick();
            var group=game.Groups[second.Id];
            Require(game.PlacesAt(group,end,forecast,new()) && forecast.Count==second.People.Length &&
                game.Move(group,end,true),"second squad could not share the destination");
            game.AdvanceSeconds(10);
            Require(second.Destination!=end && second.MarchOrder==group.Issued && !second.OpenWedge,
                "opened a wedge around an already occupied destination");
            foreach (var place in forecast)
                Require((place.At-second.People[place.Slot].MarchGoal).sqrMagnitude<.25f,
                    "compact march disagreed with its preview");
        }

        static void WoundedMarch(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var team=game.StageCheck(1,Role.Line,start);
            game.Tick();
            var hurt=team.People[3];
            hurt.Health=Condition.Injured;
            // Too spent to dress him before they set out. This is about the march.
            foreach (var p in team.People) p.Fatigue=.9f;
            Require(game.Move(game.Groups[team.Id],start+Vector2.up*130,true),"wounded march refused");
            int close=0,advanced=0;
            for (int t=0;t<2400;t++)
            {
                bool contact=t>=440 && t<640;
                if (contact) foreach (var p in team.People) p.Strain=Laws.PassStrain(1,false);
                game.Tick();
                if (hurt.Walking && hurt.Fatigue>=.85f) foreach (var p in team.People) p.Fatigue=0;
                float nearest=float.PositiveInfinity,front=0;
                foreach (var p in team.People)
                {
                    if (p==hurt) continue;
                    front=Mathf.Max(front,p.Position.y-hurt.Position.y);
                    nearest=Mathf.Min(nearest,(p.Position-hurt.Position).magnitude);
                }
                if (t<440) Require(front<12,"file left an injured man on the march");
                if (contact && nearest<=5) ++close;
                if (contact && front>15) ++advanced;
            }
            Require(close==200 && advanced>0,$"contact escort near {close}/200, others ahead {advanced}");
            Require(Array.TrueForAll(team.People,p=>!p.Walking && (p.Position-p.MarchGoal).sqrMagnitude<4),
                "escort did not release at the end of the march");
        }

        // Nobody shoots. A squad on the march walks past sandbags and shell holes and over a trench without squatting at each of them.
        static void PastCover()
        {
            int squats=0,close=0;
            for (int seed=0;seed<4;seed++)
            {
                var game=CheckTerrain.Flat().Duel(seed:seed);
                var at=game.Map.Size.Center;
                for (int i=-2;i<3;i++) game.Map.Fence(Works.Sandbags,at+new Vector2(i*12,-3),at+new Vector2(i*12,3));
                game.Map.Excavate(at+new Vector2(40,-20),at+new Vector2(40,20),1);
                var (squad,unit)=game.Stage(1,Role.Line,at-Vector2.right*50);
                game.Tick();
                Require(game.Move(unit,at+Vector2.right*60),"the march past the cover was refused");
                var changed=new int[squad.People.Length];
                game.Wait(()=>
                {
                    foreach (var p in squad.People)
                    {
                        if (p.Walking && p.Sheltered) ++close;
                        if (p.Change.From==p.Change.To || p.Change.Since==changed[p.Slot]) continue;
                        if (changed[p.Slot]>0 && p.Change.Since-changed[p.Slot]<=2*Production.TicksPerSecond) ++squats;
                        changed[p.Slot]=p.Change.Since;
                    }
                    return squad.People.All(p=>p.Position.x>at.x+50);
                },150);
            }
            Require(close>20 && squats==0,$"on a quiet march men changed their posture {squats} times within two seconds of the last time, {close} ticks beside cover");
        }

        static void RisingStride(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var team=game.StageCheck(1,Role.Line,start);
            var man=team.Leader;
            game.Tick();
            Require(game.Move(game.Groups[team.Id],start+Vector2.up*110,true),"run before taking cover refused");
            game.AdvanceUntil(180,()=>man.Velocity.magnitude>=3);
            foreach (var stance in new[]{Stance.Prone,Stance.Stand})
            {
                team.OrderedStance=stance;
                int moving=0;
                do
                {
                    game.Tick();
                    if (man.Change.Over(game.Ticks)) break;
                    float stride=(man.Position-man.Previous).magnitude;
                    Require(stride<=team.Speed*man.PersonalPace*.27f*Skirmish.Step+.0001f,
                        $"slid {stride:F3} m changing to {stance}");
                    if (stride>.001f) ++moving;
                } while (game.Ticks<300);
                Require(moving>0 && man.Stance==stance && man.Change.Over(game.Ticks),"failed to change posture on the move");
            }
            game.AdvanceTicks(20);
            Require(man.Velocity.magnitude>3,"never ran again after standing");

            // The covering man drops while braking. A neighbour must not cut his
            // second step to crawling speed while his body is still slowing down.
            team.OrderedStance=Stance.Prone;
            for (int tick=game.Ticks+1;tick<=game.Ticks+2;tick++)
            {
                team.PrepareMarch(game.Map,tick);
                man.LineTurn=MarchTurn.Wait;
                var from=man.Position;
                var brake=Laws.FootVelocity(man.Velocity,Vector2.zero,0);
                man.Step(game.Map,tick);
                man.Settle(tick);
                Require(man.Stance==Stance.Prone && (man.Position-from-brake*Skirmish.Step).sqrMagnitude<1e-8f &&
                    man.FootStride+.0001f>=brake.magnitude*Skirmish.Step,"lost the braking stride on dropping prone");
            }
        }

        static void LoadedRush()
        {
            // One free lane, timed from the start of the movement, including the rise.
            foreach (var stance in new[]{Stance.Stand,Stance.Prone})
            {
                var game=CheckTerrain.Flat().Encounter();
                var start=game.Map.Size.Center-Vector2.right*20;
                var squad=game.StageCheck(1,Role.Line,start+Vector2.up*60);
                var man=squad.Leader;
                squad.LastOrder=squad.MarchOrder=squad.RunOrder=1;
                squad.StepOff=man.Previous=man.Position=start;
                squad.Destination=man.MarchGoal=start+Vector2.right*40;
                man.PreviousFacing=man.Facing=Vector2.right;
                man.Stance=stance;
                man.Change=new Person.Shift(stance);
                Require(man.Accept(game.Map,man.MarchGoal,1),"rush refused");
                float Split(float distance)
                {
                    while (man.Position.x<start.x+distance && game.Ticks<12*Production.TicksPerSecond) game.Tick();
                    return game.Ticks*Skirmish.Step;
                }
                float five=Split(5), thirty=Split(30);
                Require(Mathf.Abs(five-(stance==Stance.Prone ? 3.2f : 1.75f))<.25f &&
                    (stance!=Stance.Prone || Mathf.Abs(thirty-8.2f)<.5f),
                    $"{stance} rush took {five:F2} s to 5 m and {thirty:F2} s to 30 m");
            }
            var velocity=Vector2.right*5.32f;
            float predicted=Laws.FootStopDistance(velocity.x);
            float stop=0;
            for (int i=0;i<2*Production.TicksPerSecond && velocity!=Vector2.zero;i++)
            {
                velocity=Laws.FootVelocity(velocity,Vector2.zero,Laws.RunTransition);
                stop+=velocity.x*Skirmish.Step;
            }
            Require(velocity==Vector2.zero && Mathf.Abs(stop-3)<.25f,$"braking took {stop:F2} m");
            Require(Mathf.Abs(stop-predicted)<.001f,"runner misjudged where his covering man stopped");
        }

        static void ReportedContact()
        {
            foreach (var role in new[]{Role.Line,Role.Tank})
            {
                var flat=CheckTerrain.Flat();
                var home=new Vector2(180,140);
                if (role==Role.Tank)
                    for (int z=90;z<=190;z++)
                    for (int x=180;x<=220;x++)
                        flat.levels[z*(flat.Size.Width+1)+x]=checked((short)(Mathf.Max(0,320-24*Mathf.Abs(x-200))));
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var (s,g)=game.Stage(1,role,home);
                var at=home+Vector2.right*(role==Role.Line ? Person.RifleRange+10 : 100);
                var enemy=game.StageCheck(-1,Role.Line,at);
                enemy.DirectFire(game.Ticks,hold:true);
                if (role==Role.Line) game.Map.Dig(home+new Vector2(20,-10),home+new Vector2(20,10),side:-1);
                bool stepped=false, fired=false, searching=false;
                for (int tick=0;tick<30*Production.TicksPerSecond && !fired;tick++)
                {
                    game.Headquarters.Receive(new Sighting(enemy.Leader,game.Ticks,"Scout"),game.Ticks);
                    game.Tick();
                    searching|=s.WatchNext!=0;
                    foreach (var p in s.People)
                        if (p.OnLocalStep)
                        {
                            stepped=true;
                            Require(Skirmish.NearPlace(home,p.Goal),"contact took the unit too far");
                        }
                    foreach (var shot in game.AllShots)
                        if (shot.Side==1 && shot.Shooter==s.Id && shot.Tick==game.Ticks) fired=true;
                }
                if (role==Role.Tank) Require(searching,"checked the whole bank in one tick");
                Require(stepped && fired,$"{role} step {stepped}, fire {fired}, {g.Activity} at {s.Position}, goal {s.Leader.Goal}");
            }
        }

        // They go round the bank for a reported truck, then back. No leaving a trench or walking into a gun's reach.
        static void ReportedBehindBank()
        {
            foreach (int side in new[]{1,-1})
            foreach (var (hold,trench,role) in new[]{(false,false,Role.Hauler),(true,false,Role.Hauler),
                (false,true,Role.Hauler),(false,false,Role.Guard)})
            {
                var flat=CheckTerrain.Flat();
                var ahead=Vector2.right*side;
                var home=flat.Size.Center-ahead*(flat.Size.Center.x-180);
                for (int z=-14;z<=14;z++)
                for (int x=14;x<=18;x++)
                    flat.levels[((int)home.y+z)*(flat.Size.Width+1)+(int)(home.x+ahead.x*x)]=600;
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var (s,g)=game.Stage(side,Role.Line,home);
                if (trench)
                {
                    game.Map.Excavate(home-Vector2.up*6,home+Vector2.up*6,side);
                    foreach (var p in s.People) p.Put(home+Vector2.up*(p.Slot*2-5));
                }
                // Somebody staged on the east side counts as busy and never reports.
                g.Busy=false;
                s.NextReport=0;
                if (hold) game.Stop(g);
                game.AdvanceTicks(40);
                var homes=Array.ConvertAll(s.People,p => p.Position);
                s.People[5].Short=true;
                Section enemy=null;
                string name=(side>0 ? "west" : "east")+(hold ? " on Hold" : trench ? " in trench" : " facing "+role);
                bool stepped=false, found=false;
                void Alone()
                {
                    foreach (var foe in game.Sections(-side))
                        if (foe!=enemy)
                            foreach (var p in foe.People)
                                if (p.Mobile) p.Die(game.Map,game.Ticks);
                    if (enemy!=null) game.Desk(side).Receive(new Sighting(enemy.Leader,game.Ticks,"Scout"),game.Ticks);
                    foreach (var p in s.People) stepped|=p.OnLocalStep;
                    found|=enemy!=null && Array.Exists(s.People,p => p.Target==enemy.Leader);
                }
                Alone();
                enemy=game.StageQuiet(-side,role,home+ahead*75);
                bool Back() => !Array.Exists(s.People,p => p.OnLocalStep || p.Walking) &&
                    Array.TrueForAll(s.People,p => (p.Position-homes[p.Slot]).magnitude<3);
                game.AdvanceUntil(40*Production.TicksPerSecond,() => found,Alone);
                if (hold || trench || role==Role.Guard) Require(!stepped && Back(),name+" left the place");
                else
                {
                    Require(stepped && found,$"{name}: step {stepped}, found {found}, {g.Activity}");
                    enemy=null;
                    Require(game.AdvanceUntil(60*Production.TicksPerSecond,Back,Alone),name+" never went back");
                }
            }
        }

        // A tank with a carrier reported behind a long bank goes round it once, fires and stays. On Hold, or with a front the player
        // drew, it stays where it was put.
        static void OneWayToShot()
        {
            // The longer bank leaves a clear flank inside the watch area but beyond an ordinary placement search.
            foreach (var (kept,scale) in new[]{("",1),("Hold",1),("front",1),("",2)})
            {
                var flat=CheckTerrain.Flat();
                var home=flat.Size.Center-Vector2.right*(60*scale);
                for (int z=-28*scale;z<=28*scale;z++)
                for (int x=40*scale;x<=40*scale+4;x++)
                    flat.levels[((int)home.y+z)*(flat.Size.Width+1)+(int)home.x+x]=600;
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var (s,g)=game.Stage(1,Role.Tank,home);
                g.Busy=false;
                s.NextReport=0;
                if (kept=="Hold") game.Stop(g);
                if (kept=="front") Require(game.Move(g,home+Vector2.right*3,arrival:Vector2.up),"the front was refused");
                game.AdvanceTicks(15*Production.TicksPerSecond);
                int given=g.Issued;
                var post=s.Position;
                Section enemy=null;
                bool fired=false;
                void Report()
                {
                    foreach (var foe in game.Sections(-1))
                        if (foe!=enemy)
                            foreach (var p in foe.People)
                                if (p.Mobile) p.Die(game.Map,game.Ticks);
                    if (enemy!=null) game.Desk(1).Receive(new Sighting(enemy.Leader,game.Ticks,"Scout"),game.Ticks);
                    fired|=s.Leader.LastFired>0;
                }
                if (scale>1)
                {
                    enemy=game.StageQuiet(-1,Role.IFV,home+Vector2.right*(120*scale));
                    // After the first shot the carrier can screen itself or retreat behind the bank.
                    game.AdvanceUntil(90*Production.TicksPerSecond,()=>fired,Report);
                    Require(fired && g.Issued==given+1 && (s.Position-post).magnitude<=Skirmish.WatchReach(s,post,
                        new Sighting(enemy.Leader,game.Ticks,"Scout")),$"long bank, {g.Issued-given} moves, fired {fired} at {s.Position}");
                    continue;
                }
                foreach (bool again in new[]{false,true})
                {
                    enemy=null;
                    Report();
                    fired=false;
                    enemy=game.StageQuiet(-1,Role.IFV,home+Vector2.right*120);
                    enemy.HoldFire=true;
                    game.AdvanceUntil(90*Production.TicksPerSecond,()=>false,Report);
                    if (kept!="") Require(g.Issued==given && (s.Position-post).sqrMagnitude<9,$"with {kept} the tank left its place for {s.Position}");
                    else Require(g.Issued==given+1 && (again || (s.Position-post).magnitude>5),$"{g.Issued-given} moves for a shot, {(again ? "second" : "first")} carrier, fired {fired}, {g.Activity} at {s.Position} from {post}");
                    if (kept=="" && !again) Require(fired,$"the tank went to {s.Position} and never fired");
                }
            }
        }

        static void LocalStep()
        {
            foreach (var role in new[]{Role.Line,Role.Tank})
            {
                var game=new Skirmish(CheckTerrain.Flat());
                var (s,g)=game.Stage(1,role,new Vector2(180,140));
                game.AdvanceTicks(20);
                var p=s.Leader;
                var home=p.Goal;
                var step=home+Vector2.right*Skirmish.OpenInterval;
                Require(!p.TakeLocalStep(game.Map,step+Vector2.right*Skirmish.LocalReach,game.Ticks),"left local ground");
                Require(p.TakeLocalStep(game.Map,step,game.Ticks) &&
                    game.AdvanceUntil(400,()=>(p.Position-step).sqrMagnitude<4),role+" never stepped out");
                Require(game.AdvanceUntil(600,()=>!p.OnLocalStep && p.CanStepAside(game.Ticks) && (p.Position-home).sqrMagnitude<4),
                    role+" never returned");
                Require(p.TakeLocalStep(game.Map,step,game.Ticks),role+" second step refused");
                game.Stop(g);
                Require(game.AdvanceUntil(180,()=>s.Holding && !p.OnLocalStep && !p.Walking) &&
                    !p.TakeLocalStep(game.Map,step,game.Ticks),role+" ignored Hold");
            }
        }

        // Those who secure a vehicle or wait for their turn at the hatch would only hold it up with a step aside.
        static void StaysAtVehicle()
        {
            foreach (bool boards in new[]{true,false})
            {
                string what=boards ? "boarding" : "securing";
                var game=CheckTerrain.Flat().Duel();
                var at=game.Map.Size.Center;
                var hull=game.StageCheck(boards ? 1 : -1,Role.Hauler,at);
                var (s,g)=game.Stage(1,Role.Line,at-Vector2.right*18);
                if (!boards)
                {
                    game.Company.Personnel+=hull.CrewSize;
                    game.Company.Supplies+=Skirmish.CaptureCost(hull.Stats,hull.Equipment);
                    game.Tick();
                    game.AbandonVehicle(hull.Leader);
                }
                game.Tick();
                Require((boards ? game.Board(g,game.Groups[hull.Id]) : game.CaptureOrder(g,at,true))==null,what+" refused");
                int waited=0;
                Require(game.Wait(()=>
                    {
                        foreach (var p in s.People)
                        {
                            if (p.Aboard || !p.CanStepAside(game.Ticks) || !(boards ? g.Boarding!=null : s.Claim!=null)) continue;
                            waited++;
                            foreach (var way in new[]{Vector2.left,Vector2.up,Vector2.down})
                                Require(!p.TakeLocalStep(game.Map,p.Position+way*Skirmish.OpenInterval,game.Ticks),"stepped away while "+what);
                        }
                        return boards ? s.Riding==hull : hull.Leader.Scrapped;
                    },60),"never finished "+what);
                Require(waited>0,"nobody ever waited while "+what);
            }
        }

        // Halfway round the bank the truck they went to look at is gone from the map. They turn back there and then.
        static void LookGone()
        {
            var flat=CheckTerrain.Flat();
            var home=new Vector2(180,flat.Size.Center.y);
            for (int z=-14;z<=14;z++)
            for (int x=14;x<=18;x++)
                flat.levels[((int)home.y+z)*(flat.Size.Width+1)+(int)home.x+x]=600;
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var (s,g)=game.Stage(1,Role.Line,home);
            var enemy=game.StageQuiet(-1,Role.Hauler,home+Vector2.right*75);
            var desk=game.Desk(1);
            bool Out() => Array.Exists(s.People,p => p.Aside==OwnStep.Look && p.Walking);
            Require(game.AdvanceUntil(40*Production.TicksPerSecond,() => Out() && g.EnRoute,
                () => desk.Receive(new Sighting(enemy.Leader,game.Ticks,"Scout"),game.Ticks)),"nobody went to look");
            Require(g.Activity=="Moving to see the enemy",$"they went to look, the desk says {g.Activity}");
            // Seen leaving: no report of it from before that counts any more.
            foreach (var p in enemy.People) { desk.RetiredFixes[p.Key]=game.Ticks; desk.Contacts.Remove(p.Key); }
            foreach (var p in enemy.People) p.Die(game.Map,game.Ticks);
            Require(game.AdvanceUntil(2*s.ReportInterval,() => !Out()),
                "they went on to look at nothing");
        }

        static void ArmorWait()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*10;
            var (s,g)=game.Stage(1,Role.Line,start);
            game.Tick();
            Require(game.Move(g,goal,true),"short run refused");
            for (int i=0;i<10*Production.TicksPerSecond;i++)
            {
                foreach (var p in s.People) p.NoteArmor(goal,game.Ticks);
                game.Tick();
            }
            int order=s.LastOrder;
            Require(s.PausedFor==OrderPause.ArmorAhead && g.Activity==OrderPause.ArmorAhead.Reason() &&
                g.Reports[s.Leader.Slot].HeldUp,"march into armour still reported moving: "+g.Activity);
            Require(game.Wait(()=>(s.Position-goal).sqrMagnitude<4,20) && s.LastOrder==order &&
                s.PausedFor==OrderPause.None,"failed to finish the same run when armour cleared");
        }

        // While a wounded man catches his breath the others are down on a knee and the card says why. Told to run, they get on.
        static void RestingWounded()
        {
            foreach (bool run in new[]{false,true})
            {
                var game=CheckTerrain.Flat().Duel();
                var goal=new Vector2(350,300);
                var (s,g)=game.Stage(1,Role.Line,new Vector2(150,300));
                game.Tick();
                var hurt=s.People[3];
                hurt.Wound(false);
                hurt.Fatigue=.8f;
                var fit=Array.FindAll(s.People,p=>p!=hurt);
                Require(game.Move(g,goal,run) && game.AdvanceUntil(3600,()=>hurt.Duty==Duty.Resting),"the wounded man took no breather");
                game.AdvanceTicks(10*Production.TicksPerSecond);
                Require(hurt.Duty==Duty.Resting,"he got up too soon for this to show anything");
                if (run)
                {
                    Require(game.AdvanceUntil(3600,()=>Array.FindAll(fit,p=>(p.Position-goal).sqrMagnitude<144).Length>=4 &&
                        hurt.Duty==Duty.Resting),"told to run, they stood by him all the same");
                    continue;
                }
                var at=Array.ConvertAll(fit,p=>p.Position);
                game.AdvanceTicks(5*Production.TicksPerSecond);
                for (int i=0;i<fit.Length;i++)
                    Require((fit[i].Position-at[i]).sqrMagnitude<1 && fit[i].Stance==Stance.Crouch,
                        $"slot {fit[i].Slot} did not wait on a knee: {fit[i].Stance} {at[i]} -> {fit[i].Position}");
                Require(g.Activity=="Resting the wounded",$"the card does not say why they wait: {g.Activity}");
                Require(game.Wait(()=>(s.Position-goal).sqrMagnitude<144,240),"they never went on");
            }
        }

        static void GatherMarch()
        {
            var flat=CheckTerrain.Flat();
            foreach (bool hold in new[]{false,true})
            {
                var game=new Skirmish(flat);
                var start=new Vector2(25.5f,139.5f);
                var (s,g)=game.Stage(1,Role.Line,start);
                game.Tick();
                Require(game.Move(g,start+Vector2.up*90) && game.AdvanceUntil(180,()=>s.LastOrder>0 &&
                    Array.TrueForAll(s.People,p=>p.HasTeamOrder)),"squad did not set out");
                int order=s.LastOrder;
                var front=hold ? s.Leader : s.People[1];
                front.Position+=Vector2.up*(Skirmish.LocalReach+Skirmish.OpenInterval);
                front.Previous=front.Position;
                var at=front.Position;
                game.AdvanceTicks(2*Production.TicksPerSecond);
                Require(s.PausedFor==OrderPause.Regrouping && (front.Position-at).sqrMagnitude<4 &&
                    game.Wait(()=>g.Activity==OrderPause.Regrouping.Reason(),5),
                    $"a separated file kept marching: {hold} {g.Activity} {s.PausedFor} {at} -> {front.Position} {front.Goal} {front.OnMarch} {front.LineTurn} {front.InPassage}");
                if (hold)
                {
                    Require(new BattleOrder(Request.Hold,g).Apply(game).Ok,"hold refused while gathering");
                    game.AdvanceTicks(20*Production.TicksPerSecond);
                    Require(s.Holding && s.PausedFor==OrderPause.None,"regrouping overrode Hold");
                }
                else Require(game.Wait(()=>Array.TrueForAll(s.People,p=>!p.TravelPending &&
                    (p.Position-p.Goal).sqrMagnitude<25),90) && s.LastOrder==order && s.PausedFor==OrderPause.None,
                    "did not finish the same march after gathering");
                if (hold) continue;

                // The way opens behind the file while rounds are still passing overhead.
                var rear=s.Leader;
                rear.Previous=rear.Position-=Vector2.up*Skirmish.LocalReach;
                rear.Short=true;
                rear.Suppress(start,.02f,game.Ticks);
                game.Tick();
                Require(rear.UnderFire(game.Ticks) && rear.Walking && rear.LastOrder==order,
                    "an alert kept a fit straggler from rejoining the march");
            }
            StrandedMarch();
            RoundTheWall();
            ShutWay();
            Column();
        }

        // Four tanks sent with one click across a town drive there as a column. They stopped for one another, and whoever stood
        // behind one that waited went round it by another street, so that all waited for him: 430 s and 1,700 m for a run of 270 m.
        static void Column()
        {
            var game=Vale.Load(District.Fallujah).Duel();
            game.StageEncounter(0);
            foreach (var force in game.Armies)
                foreach (var team in game.Teams(force.Side).Skip(1)) team.Safe=true;
            Vector2 from=new Vector2(408.5f,965.5f), to=new Vector2(202.5f,784.34f);
            var axis=(to-from).normalized;
            var tanks=Enumerable.Range(0,4).Select(k=>
            {
                game.Map.Routes.NearestReachable(from,from+Vector2.Perpendicular(axis)*((k-1.5f)*9),Travel.Wheel,out var at,8);
                var tank=game.StageCheck(1,Role.Tank,at);
                tank.Leader.Facing=axis;
                return tank;
            }).ToArray();
            game.Tick();
            var places=new System.Collections.Generic.List<MovePlace>();
            var front=game.MovePlaces(tanks.Select(t=>game.Desk(1).Units[t.Id]).ToArray(),to,default,places);
            foreach (var place in places) Require(place.TravelOrder(places,front,false).Apply(game).Ok,"tank order refused");
            var last=tanks.Select(t=>t.Position).ToArray();
            var drove=new float[4];
            var there=new bool[4];
            Require(game.Wait(()=>{
                for (int i=0;i<4;i++)
                {
                    drove[i]+=(tanks[i].Leader.Position-last[i]).magnitude;
                    last[i]=tanks[i].Leader.Position;
                    there[i]|=(last[i]-tanks[i].Destination).magnitude<8 && (tanks[i].Destination-to).magnitude<45;
                }
                return Array.TrueForAll(there,done=>done);
            },260) && drove.Max()<550,"the four tanks didn't drive there together: "+string.Join(", ",drove.Select((d,i)=>$"{d:F0} m, there {there[i]}")));
        }

        // The way closes in front of a truck: it comes as near as the ground allows, says why and drives on once it opens.
        static void ShutWay()
        {
            var game=CheckTerrain.Flat().Duel();
            var routes=game.Map.Routes;
            var s=game.StageCheck(1,Role.AFV,new Vector2(100,160));
            game.Tick();
            var g=game.Groups[s.Id];
            var goal=new Vector2(330,160);
            void Wall(bool open)
            {
                for (float y=0;y<game.Map.Height;y+=.8f) routes.Block(new Vector2(200,y),.8f,Travel.Wheel,open);
            }
            Require(game.Move(g,goal),"truck order refused");
            game.AdvanceTicks(3*Production.TicksPerSecond);
            Wall(false);
            Require(game.Wait(()=>s.Position.x>160 && !s.Leader.Walking && g.Reply==OrderReply.Short,60),
                $"it did not come up to the closed way: {s.Position} {g.Reply} {g.Feedback}");
            Wall(true);
            Require(game.Wait(()=>(s.Position-goal).magnitude<6,90),$"it did not drive on by itself: {s.Position} {g.Feedback}");

            // Two sent together to a place some way past the wire both get a place on our side of it.
            game=CheckTerrain.Flat().Duel();
            routes=game.Map.Routes;
            var pair=new[]{140,180}.Select(y=>game.StageCheck(1,Role.AFV,new Vector2(100,y))).ToArray();
            game.Tick();
            Wall(false);
            var places=new System.Collections.Generic.List<MovePlace>();
            game.MovePlaces(pair.Select(t=>game.Groups[t.Id]).ToArray(),new Vector2(235,160),Vector2.right,places);
            Require(places.TrueForAll(p=>p.Refusal==null && p.Point.x<200),
                "no places this side of the wire: "+string.Join(", ",places.Select(p=>$"{p.Refusal} {p.Point}")));
        }

        // Sent off together round a long wall: who has the longer road is never the one told to wait.
        static void RoundTheWall()
        {
            var game=CheckTerrain.Flat().Duel();
            for (float y=40;y<=330;y+=.8f) game.Map.Routes.Block(new Vector2(200,y),.8f,Travel.Wheel,false);
            var goal=new Vector2(260,160);
            var teams=new[]{new Vector2(150,140),new Vector2(150,180)}.Select(p=>game.StageCheck(1,Role.AFV,p)).ToArray();
            game.Tick();
            foreach (var s in teams) Require(game.Move(game.Groups[s.Id],goal+Vector2.up*(s.Position.y-160)),"truck order refused");
            Require(game.Wait(()=>{
                for (int i=0;i<2;i++)
                    Require(teams[i].PausedFor!=OrderPause.Together || teams[i].Leader.RouteLeft<teams[1-i].Leader.RouteLeft+1,
                        $"the rear truck waited with {teams[i].Leader.RouteLeft:F0} m to go against {teams[1-i].Leader.RouteLeft:F0}");
                return Array.TrueForAll(teams,s=>s.Position.x>240 && !s.Leader.Walking);
            },200),"they never got round the wall");
        }

        // One man can't get to his station. The others don't stand waiting for him, and he joins them once he can.
        static void StrandedMarch()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var start=new Vector2(25.5f,139.5f);
            var (s,g)=game.Stage(1,Role.Line,start);
            game.Tick();
            Require(game.Move(g,start+Vector2.up*90) && game.AdvanceUntil(180,()=>s.LastOrder>0 &&
                Array.TrueForAll(s.People,p=>p.HasTeamOrder)),"squad did not set out");
            int order=s.LastOrder;
            var lost=s.People[5];
            var pen=lost.Previous=lost.Position=start-Vector2.up*Skirmish.LocalReach;
            void Pen(bool remove)
            {
                for (int i=0;i<24;i++)
                    game.Map.Routes.Block(pen+new Vector2(Mathf.Cos(i*Mathf.PI/12),Mathf.Sin(i*Mathf.PI/12))*3,.8f,Travel.Foot,remove);
            }
            Pen(false);
            var others=Array.FindAll(s.People,p=>p!=lost);
            Require(game.Wait(()=>Array.TrueForAll(others,p=>!p.TravelPending && (p.Position-p.Goal).sqrMagnitude<25),120) &&
                lost.Short && s.PausedFor==OrderPause.None,"the file stood waiting for a man who can't come");
            Pen(true);
            Require(game.Wait(()=>(lost.Position-lost.Goal).sqrMagnitude<25,150) && s.LastOrder==order &&
                s.PausedFor==OrderPause.None,"a freed man did not join the others");
        }

        static void InterruptedMarch()
        {
            foreach (bool hold in new[]{false,true})
            {
                var game=new Skirmish(CheckTerrain.Flat());
                var start=new Vector2(25.5f,139.5f);
                var goal=start+Vector2.up*78;
                var (s,g)=game.Stage(1,Role.Line,start);
                game.Tick();
                Require(game.Move(g,goal) && game.AdvanceUntil(180,()=>s.LastOrder>0 &&
                    Array.TrueForAll(s.People,p=>p.HasTeamOrder)),"march not received");
                int order=s.LastOrder;
                s.People[4].Wound(false);
                s.People[5].Wound(false);
                for (int i=0;i<8*Production.TicksPerSecond;i++)
                {
                    s.Leader.Suppress(goal,.12f,game.Ticks);
                    game.Tick();
                    Require(s.LastOrder==order && s.Accepted.Purpose==MovePurpose.Direct && s.Destination==goal &&
                        Array.TrueForAll(s.People,p=>!p.Mobile || p.Goal.y>start.y+25),"two casualties and a gun ahead called the march off");
                }
                if (hold)
                {
                    Require(new BattleOrder(Request.Hold,g).Apply(game).Ok && game.AdvanceUntil(180,()=>s.Holding),"hold refused under fire");
                    var stop=s.Position;
                    game.AdvanceTicks(30*Production.TicksPerSecond);
                    Require(s.Holding && s.PausedFor==OrderPause.None && (s.Position-stop).magnitude<Skirmish.LocalReach,"went on after Hold");
                }
                else Require(game.AdvanceUntil(120*Production.TicksPerSecond,()=>(s.Position-goal).sqrMagnitude<4) &&
                    s.LastOrder==order && s.PausedFor==OrderPause.None && s.RunOrder!=order &&
                    s.Accepted.Purpose==MovePurpose.Direct,"lost the original walk after contact");
            }
        }

        static void CostlyAdvance(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*78;
            var (team,group)=game.Stage(1,Role.Line,start);
            var men=team.People;
            game.Tick();
            void Advance()
            {
                int last=team.LastOrder;
                Require(game.Move(group,goal,true),"run refused");
                bool Received() => team.LastOrder>last && Array.TrueForAll(men,p=>!p.Mobile || p.HasTeamOrder);
                Require(game.AdvanceUntil(180,Received),"run never reached the squad");
            }
            Advance();
            int order=team.LastOrder;
            men[4].Wound(false);
            team.Leader.Suppress(goal,.12f,game.Ticks);
            game.Tick();
            Require(team.Reply!=OrderReply.HeldUp,"one wound stopped the advance");
            men[5].Wound(false);
            game.Tick();
            Require(team.LastOrder==order && team.RunOrder==order && team.Reply!=OrderReply.HeldUp &&
                team.Accepted.Purpose==MovePurpose.Other,"two wounds turned the run round");
            foreach (var p in men)
                Require(!p.Mobile || p.Goal.y>start.y+25,"somebody gave up the destination");
            Advance();
            Require(team.Reply!=OrderReply.HeldUp && team.Leader.Goal==goal,"a new order lost to the losses before it");
            men[2].Wound(false);
            men[3].Wound(false);
            team.Leader.Suppress(goal,.12f,game.Ticks);
            game.Tick();
            Require(team.Reply!=OrderReply.HeldUp && team.Leader.Goal==goal,"further losses stopped the repeated order");
        }

        static void LostPlace(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var (s,g)=game.Stage(1,Role.Line,start);
            var casualty=game.StageCheck(1,Role.Sniper,start+Vector2.right*40).Leader;
            game.Tick();
            Require(game.Move(g,start+Vector2.up*18) && game.AdvanceUntil(180,()=>s.LastOrder>0 &&
                Array.TrueForAll(s.People,p=>p.HasTeamOrder)),"no march to the line");
            var man=s.People[1];
            var post=man.Goal;
            casualty.Position=casualty.Previous=post;
            casualty.ResolveInjury(game.Map,true,0,game.Ticks);
            game.AdvanceTicks(30*Production.TicksPerSecond);
            Require(!man.TravelPending && !casualty.LiesOn(man.Goal) && (man.Position-post).sqrMagnitude<25,
                $"circling a fallen comrade at {post}: {man.Position} -> {man.Goal}, {man.Duty}");
        }

        static void OccupiedPost(bool full)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),17);
            game.StageEncounter(0);
            var post=new Vector2(35.5f,139.5f);
            game.Map.Excavate(post-Vector2.right*2,post+Vector2.right*(full ? .5f : 6));
            var parallel=post-Vector2.up*4;
            game.Map.Excavate(parallel-Vector2.right*6,parallel+Vector2.right*6);
            var squad=game.StageCheck(1,Role.Sniper,post-Vector2.up*8);
            var casualty=game.StageCheck(1,Role.Line,post-Vector2.up*40).People[1];
            var selected=new System.Collections.Generic.List<Group>{game.Groups[squad.Id]};
            var posts=new System.Collections.Generic.List<Vector2>();
            game.PlanOccupation(selected,post,posts);
            Require(posts.Count==2 && game.OccupyTrench(selected,posts,true),"could not order the pair into the trench");
            game.AdvanceUntil(120,()=>squad.TrenchOrder>=0);
            var man=squad.Leader;
            var mate=squad.People[1];
            Require(squad.TrenchOrder>=0 && man.MarchGoal==post,"missing post before the casualty");
            casualty.Position=casualty.Previous=post;
            casualty.Facing=casualty.PreviousFacing=Vector2.up;
            casualty.ResolveInjury(game.Map,true,0,game.Ticks);
            game.AdvanceTicks(240);
            Require(mate.AtTrench && mate.Goal==posts[1],"changing a blocked post displaced the other occupant");
            Require(!man.TravelPending && (full ? man.MarchGoal==default : man.AtTrench &&
                man.Goal.y==post.y && man.Goal.x>post.x && man.Goal.x<=post.x+1.5f),
                $"occupied post left a runner on the bank: full={full} {man.Position} -> {man.Goal} {man.Duty}");
            // One bullet can be made up again on the same tick, so watch the shot and not his ammunition.
            game.StageCheck(-1,Role.Line,post+Vector2.right*40).HoldFire=true;
            // On watch in the trench he looks to the front, half away from there. A near miss turns him: this asks whether he can fire along it.
            if (!full) man.Suppress(post+Vector2.right*40,.05f,game.Ticks);
            Require(game.AdvanceUntil(240,()=>man.FireUntil>game.Ticks),
                $"unable to fire along the trench after losing a post: full={full} {man.Duty}");
        }

        static void CoveredRoute(Vale flat)
        {
            var game=new Skirmish(flat);
            game.StageEncounter(0);
            var mid=game.Map.Size.Center;
            var bank=mid+8*Vector2.up;
            var from=mid-36*Vector2.right;
            var to=mid+38*Vector2.right;
            game.Map.Excavate(bank-30*Vector2.right,bank+30*Vector2.right,1);
            var squad=game.StageCheck(1,Role.Line,from);
            var nav=game.Map.Routes;
            game.Tick();
            var path=new System.Collections.Generic.List<Vector2>();
            bool ViaTrench()
            {
                path.Clear();
                var fire=squad.Leader.Fears(to);
                bool? ok=nav.PlanFoot(from,to,path,true,fire:fire);
                for (int i=0;!ok.HasValue && i<100;i++)
                {
                    game.Tick();
                    ok=nav.PlanFoot(from,to,path,true,true,fire:fire);
                }
                Require(ok==true,"no way across open ground");
                return path.Exists(point=>game.Map.CutWeight(point)>=Battlefield.TrenchFloor);
            }
            Require(!ViaTrench(),"detour without a report");
            game.Desk(1).Receive(new Sighting(501,game.Ticks,"Gun",mid+65*Vector2.up,-Vector2.up,Role.Guard),game.Ticks);
            Require(ViaTrench(),"ignored a sheltered way past a reported gun");
            var bend=mid-36*Vector2.up;
            float bypass=nav.Ride(from,bend,null)+nav.Ride(bend,to,null);
            Require(!KnownFire.StraightWalk(nav,from,to,squad.Leader.Fears(to),bypass),"cut back through reported fire");
            game.Desk(1).Contacts.Clear();
            Require(KnownFire.StraightWalk(nav,from,to,squad.Leader.Fears(to),bypass),"kept the bypass after the gun cleared");
        }

        // What a move shows before and after the order: the way there, red where a reported gun sees it, and the same play.
        static void ShownWay(Vale flat)
        {
            var game=new Skirmish(flat);
            game.StageEncounter(0);
            var mid=game.Map.Size.Center;
            var from=mid-36*Vector2.right;
            var to=mid+38*Vector2.right;
            var squad=game.StageCheck(1,Role.Line,from);
            var group=game.Groups[squad.Id];
            game.Tick();
            var none=new System.Collections.Generic.List<Group>();
            Skirmish.WayIn Show(Vector2 goal)
            {
                var way=game.Entering(group,null,goal);
                for (int i=0;i<500 && (way.Seconds<0 || way.To!=goal);i++,way=game.Entering(group,null,goal)) game.UpdateCourses(none);
                Require(way.Seconds>0 && way.Road.Count>1 && (way.Road[^1]-goal).magnitude<2,"no way shown to open ground");
                return way;
            }
            var before=game.StateHash();
            var quiet=Show(to);
            Require(quiet.UnderFire.Count==0 && game.StateHash()==before,"red without a report, or the preview changed play");
            float seconds=quiet.Seconds;
            Require(game.Entering(group,null,to+Vector2.up*.5f).To==to,"looked again inside one cell of the map of danger");
            game.Desk(1).Receive(new Sighting(501,game.Ticks,"Gun",mid+65*Vector2.up,-Vector2.up,Role.Guard),game.Ticks);
            game.Entering(null,null);
            before=game.StateHash();
            var watched=Show(to);
            Require(watched.UnderFire.Count>0 && watched.Seconds>0 && seconds>0 && game.StateHash()==before,
                "a reported gun left the way unmarked, or the preview changed play");
            Require(game.Move(group,to),"move refused");
            game.AdvanceTicks(40);
            game.UpdateCourse(group);
            Require(group.CourseFire.Count>0,"the issued way lost its marks");
        }

        static void AutomaticPosts(Vale flat)
        {
            var game=new Skirmish(flat);
            game.StageEncounter(0);
            var mid=game.Map.Size.Center;
            game.Map.Excavate(mid-15*Vector2.up,mid+15*Vector2.up,1);
            var squad=game.StageCheck(1,Role.Line,mid-30*Vector2.right);
            var group=game.Groups[squad.Id];
            game.Tick();
            var at=mid-9*Vector2.right;
            var places=new System.Collections.Generic.List<Place>();
            var before=game.StateHash();
            Require(game.PlacesAt(group,at,places,new()) && places.Count==squad.People.Length &&
                game.StateHash()==before,"trench preview changed play or missed men");
            Require(game.Move(group,at),"trench approach refused");
            game.AdvanceTicks(800);
            float low=mid.y,high=mid.y;
            foreach (var post in places)
            {
                var man=squad.People[post.Slot];
                Require(man.AtTrench && (post.At-man.Position).sqrMagnitude<Person.AtPostSquared,
                    $"trench preview {post.Slot} {post.At} arrived at {man.Position} for {man.MarchGoal}");
                low=Mathf.Min(low,man.Position.y);
                high=Mathf.Max(high,man.Position.y);
            }
            Require(high-low>=(places.Count-1)*Skirmish.FightingInterval,"packed an empty trench");
            var fallen=squad.People[1];
            var hole=fallen.Position;
            fallen.ResolveInjury(game.Map,true,0,game.Ticks);
            Require(game.AdvanceUntil(400,()=>Array.Exists(squad.People,p=>p.Mobile && p.AtTrench &&
                (p.Position-hole).sqrMagnitude<Skirmish.FightingInterval*Skirmish.FightingInterval)),
                "nobody covered the gap");
        }

        static void SharedTrench(Vale flat)
        {
            foreach (bool late in new[]{false,true})
            {
                var game=new Skirmish(flat);
                game.StageEncounter(0);
                var mid=game.Map.Size.Center;
                var end=Vector2.up*(late ? 15 : 6);
                game.Map.Excavate(mid-end,mid+end,1);
                var a=game.StageCheck(1,Role.Line,mid-Vector2.right*6-Vector2.up*5);
                var b=game.StageCheck(1,Role.Line,mid-Vector2.right*6+Vector2.up*5);
                game.AdvanceTicks(2);
                var selected=new System.Collections.Generic.List<Group>{game.Groups[a.Id]};
                var posts=new System.Collections.Generic.List<Vector2>();
                void ManLine()
                {
                    int issued=game.Groups[a.Id].Issued;
                    Require(game.PlanOccupation(selected,mid,posts)>0 && game.Groups[a.Id].Issued==issued,
                        "preview moved the first squad");
                    Require(game.OccupyTrench(selected,posts,false),"shared trench refused");
                    game.AdvanceTicks(900);
                }
                if (late) { ManLine(); selected.Clear(); }
                selected.Add(game.Groups[b.Id]);
                ManLine();
                foreach (var squad in new[]{a,b})
                {
                    var group=game.Groups[squad.Id];
                    float sign=squad==a ? -1 : 1;
                    float center=0;
                    foreach (var post in group.TrenchPosts) center+=post.y;
                    center/=group.TrenchPosts.Length;
                    Require(squad.Leader.AtTrench && (!late || group.Trench.posted==squad.People.Length),
                        "the reinforcement did not move the first squad along");
                    foreach (var man in squad.People)
                    {
                        Require(sign*(man.Position.y-mid.y)>=-.5f,"split squad across both wings");
                        if (man.MarchGoal==default)
                            Require(!man.TrenchDuty && man.Sheltered && Vector2.Dot(man.Position-mid,squad.Heading)<0,
                                "reserve failed to shelter behind its own stretch");
                        else Require(man.AtTrench && Mathf.Abs(squad.Leader.MarchGoal.y-center)<=
                            Mathf.Abs(man.MarchGoal.y-center)+.01f,"leader lost the centre of the file");
                    }
                }
            }

            // The closest post across the bank can be a long walk down the file.
            var folded=new Skirmish(flat);
            folded.StageEncounter(0);
            var turn=folded.Map.Size.Center;
            var arm=Vector2.right*15;
            var link=Vector2.up*4;
            folded.Map.Excavate(turn+arm,turn);
            folded.Map.Excavate(turn,turn+link);
            folded.Map.Excavate(turn+link,turn+link+arm);
            var lower=folded.Stage(1,Role.Line,turn+arm).group;
            var upper=folded.Stage(1,Role.Line,turn+arm+link).group;
            var bays=new System.Collections.Generic.List<Vector2>();
            for (int i=1;i<=6;i++)
            {
                bays.Add(turn+Vector2.right*(2*i));
                bays.Add(bays[^1]+link);
            }
            Require(folded.OccupyTrench(new(){upper,lower},bays,false) &&
                System.Array.TrueForAll(lower.TrenchPosts,p=>p.y==turn.y) &&
                System.Array.TrueForAll(upper.TrenchPosts,p=>p.y==turn.y+link.y),"squads crossed the return bend");
        }

        static void TrenchShift()
        {
            var ridge=CheckTerrain.Open();
            for (int y=130;y<=160;y++)
            for (int x=20;x<=45;x++)
                ridge.levels[y*(FieldSize.Standard.Width+1)+x]=checked((short)(Mathf.Max(0,y-139)*20));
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
            var (squad,group)=game.Stage(1,Role.Line,start);
            var selected=new System.Collections.Generic.List<Group>{group};
            var posts=new System.Collections.Generic.List<Vector2>();

            void Preview(Vector2 at)
            {
                Require(game.PlanOccupation(selected,at,posts)==squad.People.Length &&
                    posts.Count==squad.People.Length,"missing trench posts");
            }
            void Shift(Vector2 at,bool connected,Vector2? reverse=null,bool closeEnd=false)
            {
                Preview(at);
                Require(game.OccupyTrench(selected,posts,true,Vector2.left*3),"trench shift refused");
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
                        Require((p.Position-p.Previous).sqrMagnitude<.36f &&
                            map.Routes.OpenSegment(p.Previous,p.Position,Travel.Foot),"jump or blocked step in trench");
                        left|=map.CutWeight(p.Position)<Battlefield.TrenchFloor ||
                            map.CutWeight((p.Previous+p.Position)*.5f)<Battlefield.TrenchFloor;
                        Require(!connected || !left,$"left cover at {p.Position} towards {p.Goal}");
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
                        Require(game.OccupyTrench(selected,posts,true,Vector2.left),"mid-bend reversal refused");
                        reverse=null;
                        continue;
                    }
                    if (!settled) continue;
                    Require(reverse==null,"missed the mid-bend reversal");
                    Require(!closeEnd,"walker ignored a closed post");
                    Require(left!=connected && squad.Heading==Vector2.left && squad.ArrivalOrder==group.Issued,
                        "wrong crossing or lost trench facing");
                    foreach (var p in squad.People)
                        foreach (var q in squad.People)
                            Require(p==q || p.Goal!=q.Goal,"two walkers share one post");
                    return;
                }
                throw new InvalidOperationException("Trench shift stalled towards "+at);
            }

            Preview(start);
            var initialPosts=posts.ToArray();
            Preview(start+Vector2.right*.04f);
            for (int i=0;i<posts.Count;i++) Require(posts[i]==initialPosts[i],"cursor drift reordered trench posts");
            map.Routes.Scenery(initialPosts[1],.75f,Travel.Foot,false);
            Require(game.PlanOccupation(selected,start,posts)==posts.Count && posts.Count>0 &&
                posts[0]==start && !posts.Contains(initialPosts[1]),"preview reused a newly blocked secondary post");
            map.Routes.Scenery(initialPosts[1],.75f,Travel.Foot,true);
            Preview(start);
            Require(posts[1]==initialPosts[1],"reopened secondary post stayed excluded");
            Preview(start+Vector2.right*.24f);
            Require(posts[0]==start+Vector2.right*.25f,"the next trench sample retained the previous approach");
            Preview(start);
            foreach (var p in squad.People) p.Put(posts[p.Slot]);
            // Put a returning first slot under the command of the next
            // survivor. Keep the original walkers in the motion grid.
            var recruit=squad.People[0];
            squad.People[0]=new Person("Vacancy",squad,start,recruit.Key,0) { Health=Condition.Dead };
            squad.AdmitRecruit(recruit,game.Ticks);
            Require(squad.Leader!=recruit,"missing acting leader");
            var stations=posts.ToArray();
            Shift(start-Vector2.right*1.5f,true);
            foreach (var p in squad.People)
                Require(p.Goal==stations[p.Slot]-Vector2.right*1.5f,"walkers crossed during a one-post shift");
            Shift(start,true);
            foreach (var p in squad.People) Require(p.Goal==stations[p.Slot],"changed places on the return shift");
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
            Require(!game.OccupyTrench(selected,posts,false) && group.Issued==order,"accepted a blocked trench post");
            Shift(last,false);

            // Six fit only if the middle click leaves enough space at both ends.
            // Two are lost before delivery, leaving their new posts truly vacant.
            Preview(stub);
            var packedPosts=posts.ToArray();
            Preview(stub+Vector2.up*.04f);
            for (int i=0;i<posts.Count;i++) Require(posts[i]==packedPosts[i],"packing reversed the next preview");
            Require(game.OccupyTrench(selected,posts,false),"could not occupy the short stub");
            squad.People[4].ResolveInjury(map,true,0,game.Ticks);
            squad.People[5].ResolveInjury(map,true,0,game.Ticks);
            game.AdvanceTicks(600);
            var pair=game.StageCheck(1,Role.Sniper,stub-rise);
            selected[0]=game.Groups[pair.Id];
            var body=squad.People[4].Position;
            Require(game.PlanOccupation(selected,body,posts)==2 && posts.Count==2 &&
                posts.TrueForAll(p=>(body-p).sqrMagnitude>=Skirmish.BodyGap*Skirmish.BodyGap),
                "assigned a post still occupied by a casualty");
            Require(group.Present==4 && game.PlanOccupation(selected,stub,posts)==2 && posts.Count==2 &&
                (posts[0].x-stub.x)*(posts[1].x-stub.x)<0,"empty posts stayed reserved after the loss");
            Require(game.OccupyTrench(selected,posts,false),"could not reclaim the two empty posts");
            var wounded=pair.People[1];
            wounded.Wound(true,game.Ticks);
            Require(game.AdvanceUntil(120,()=>pair.TrenchOrder>=0) && posts.Contains(wounded.MarchGoal) &&
                wounded.MarchGoal!=pair.Leader.MarchGoal,"wounded walker lost their place during delivery");

            // Restoring the original headcount must not take those places back from the pair.
            for (int slot=4;slot<6;slot++)
                squad.AdmitRecruit(new Person("Relief",squad,stub-rise*2+Vector2.right*slot,10000+slot,slot)
                    { LastOrder=squad.LastOrder },game.Ticks+1);
            game.Headquarters.ReportNow(game.Ticks+2,squad);
            Require(group.Present==6 && group.Trench.unassigned==2 && !group.Trench.pending,
                "replacement inherited a fallen member's post");
            Require(game.PlanOccupation(selected,stub,posts)>0 && posts.Count==selected[0].Present,
                "replacements reclaimed the pair's posts");

            // The nearer free sample across this footprint requires a climb.
            var closed=start+rise*3;
            map.Excavate(bend+rise*3,bend+rise*3+across);
            map.Routes.Block(closed,1,Travel.Foot);
            var near=game.StageCheck(1,Role.Sniper,closed-Vector2.right*4);
            selected[0]=game.Groups[near.Id];
            Require(game.PlanOccupation(selected,closed,posts)==2 && posts.Count==2 &&
                posts.TrueForAll(p=>p.x<closed.x),"preferred the far bank at a blocked end");
            var reported=selected[0];
            Require(game.PlanOccupation(selected,reported.Position-rise,posts)==2 &&
                game.OccupyTrench(selected,posts,false),"failed to issue a crossing");
            game.UpdateCourse(reported);
            Require(!map.MayShareFloor(closed-rise,closed),"detached cuts shared a floor region");
            map.Excavate(bend+rise*2,bend+rise*3);
            Require(map.MayShareFloor(closed-rise,closed),"the new cut failed to join both floor regions");
            game.UpdateCourse(reported);
            var previous=reported.Position;
            foreach (var point in reported.Course)
            {
                Require(TrenchWalk.Open(map,previous,point),"course still showed the old crossing");
                previous=point;
            }
            Require(previous==reported.Destination,"missing the new approach on the map");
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
                    Require(fresh==(origin==stub ? TrenchWalk.Passage.Separate : expected) &&
                        shared.PassageTo(map,origin,post,null,batch)==fresh,"shared trench search changed a join");
                    if (fresh!=TrenchWalk.Passage.Clear) continue;
                    var at=origin;
                    foreach (var next in course)
                    {
                        Require(TrenchWalk.Open(map,at,next),"trench search crossed a bank or blocked cell");
                        at=next;
                    }
                    Require(at==post,"trench search missed the off-grid post");
                }
            }
            CheckJoins(TrenchWalk.Passage.Clear);
            CheckJoins(TrenchWalk.Passage.Clear);
            var fallen=new Person("fallen",near,link,0,0) { Health=Condition.Dead,Facing=across.normalized };
            Require(!shared.Plan(map,bend+rise*3,bend+rise*2,null,body:fallen),"crossed a body closing the link");
            CheckJoins(TrenchWalk.Passage.Clear);
            map.Routes.Scenery(link,1,Travel.Foot,false);
            CheckJoins(TrenchWalk.Passage.Blocked);
            game.UpdateCourse(reported);
            Require(reported.Course.Count==0,"closing the link left the previous course on the map");
            game.UpdateCourse(reported);
            Require(reported.Course.Count==0 && !game.OccupyTrench(selected,posts,false),
                "drew or accepted an exposed shortcut around the closed link");
            map.Routes.Scenery(link,1,Travel.Foot,true);
            CheckJoins(TrenchWalk.Passage.Clear);
            game.UpdateCourse(reported);
            Require(reported.Course.Count>0 && reported.Course[^1]==reported.Destination,
                "reopening the link did not restore the route");
            reported.ClearCourse();
            game.UpdateCourse(reported);
            Require(reported.Course.Count>0 && reported.Course[^1]==reported.Destination,
                "clearing the displayed course hid a valid approach on the same tick");

            // The clicked sample is free, but the only covered approach ends one cell short.
            var farPost=link-Vector2.up*.75f;
            for (int i=-1;i<=1;i++) map.Routes.Scenery(link+Vector2.right*i,0,Travel.Foot,false);
            Require(map.Routes.Free(farPost,Travel.Foot) && game.PlanOccupation(selected,farPost,posts)==2 &&
                posts.Count==2 && posts[0]==link+Vector2.up*.5f,"missed the nearest reachable post behind a closed link");
            for (int i=-1;i<=1;i++) map.Routes.Scenery(link+Vector2.right*i,0,Travel.Foot,true);
            Require(game.PlanOccupation(selected,farPost,posts)==2 && posts.Count==2 && posts[0]==farPost,
                "the rejected post stayed excluded after the link reopened");

            // A failed pickup on the assigned post and a drop elsewhere block different ground.
            wounded.Accept(map,wounded.MarchGoal,pair.TrenchOrder);
            int reportAt=game.Ticks;
            void CheckDrop(Vector2 point,Duty duty,bool free)
            {
                wounded.Position=point;
                wounded.Duty=duty;
                pair.LocalReports[wounded.Slot]=new PersonReport(wounded,++reportAt);
                game.Headquarters.ReportNow(reportAt,pair);
                Require(!game.Groups[pair.Id].Trench.pending && game.PlanOccupation(selected,point,posts)==2 &&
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
            Require(injured.Helper==helper && helper.Walking && !helper.FollowingTrench,"expected an open crossing");
            map.Excavate(bend+rise,bend+rise*2);
            int rescueTick=game.Ticks;
            while (rescueTick<game.Ticks+600 && injured.Aid==0)
            {
                map.Routes.NewTick(++rescueTick);
                helper.Previous=helper.Position;
                helper.Step(map,rescueTick);
                Require(TrenchWalk.Open(map,helper.Previous,helper.Position),"helper left the new protected walk");
            }
            Require(injured.Aid>0,"helper never reached the far side of the bend");

            // The usual tight turn is occupied, but there is room to pass
            // through the inside of the elbow in either direction.
            var blocked=bend+Vector2.one*.75f;
            var east=bend+Vector2.right*2;
            var north=bend+Vector2.up*2;
            fallen.Position=blocked;
            fallen.Facing=-Vector2.one.normalized;
            void Pass(Vector2 a,Vector2 b)
            {
                Require(squad.TrenchPaths.Plan(map,a,b,posts,body:fallen),"no route round an occupied bend");
                foreach (var point in posts)
                {
                    Require(Battlefield.DistanceToLine(blocked,a,point)>=Skirmish.BodyGap &&
                        Skirmish.LaneGap(fallen,a,point)>=Skirmish.BodyGap &&
                        TrenchWalk.Open(map,a,point),"smoothed through an occupied bend");
                    a=point;
                }
                Require(a==b,"stopped before the occupied bend");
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
            Require(walker.FollowingTrench && walker.Goal==north,"rest resumed across a bank during radio delivery");
            // Close the bend after departure while both posts remain free.
            map.Routes.Scenery(bend,1.5f,Travel.Foot,false);
            map.Routes.NewTick(++rescueTick);
            walker.Previous=walker.Position;
            walker.Step(map,rescueTick);
            Require(walker.HeldUp && walker.Position==walker.Previous && walker.Goal==north,
                "abandoned the protected route when a bend closed");
            map.Routes.Scenery(bend,1.5f,Travel.Foot,true);
            for (int i=0;i<100 && walker.HeldUp;i++)
            {
                map.Routes.NewTick(++rescueTick);
                walker.Step(map,rescueTick);
            }
            Require(walker.FollowingTrench && walker.Destination==north,"forgot the post when the bend reopened");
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
            Require(error==null,"outpost could not hire its own runner: "+error);
            var runner=post.Courier;
            runner.ErrandOrder=runner.Team.LastOrder=1;
            runner.Errand=RunnerLeg.Leaving;
            Require(nav.OpenSegment(door,pickup,Travel.Foot) && runner.Accept(map,pickup,1),"runner refused a clear trip");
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
                    Require(step<.5f && nav.OpenSegment(runner.Previous,runner.Position,Travel.Foot),
                        "runner jumped or crossed a closed passage");
                    if (TrenchWalk.OnFloor(map,runner.Previous,runner.Position)) covered+=step;
                    through|=(runner.Position-crossing).sqrMagnitude<1;
                }
                Require((runner.Position-goal).sqrMagnitude<.02f && covered>24 && through,
                    "runner missed the bend or the door: "+runner.Trace(nav));
            }
            Walk(pickup);
            runner.Errand=RunnerLeg.Returning;
            Require(runner.Accept(map,door,1),"runner refused the return trip");
            nav.Scenery(crossing,1.5f,Travel.Foot,false);
            Walk(door);
            Require(!runner.Inside && runner.Team.Garrison==null && !runner.Walking,"runner took a firing post");
        }

        static void ConstructionCrossing(Vale flat)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Line,new Vector2(25.5f,139.5f));
            var goal=team.Position+Vector2.up*40;
            Require(game.Move(game.Groups[team.Id],goal),"crossing move refused");
            var walker=team.Leader;
            Require(game.AdvanceUntil(120,()=>walker.Walking) && walker.OnMarch,"crossing march never started");
            var station=walker.Goal;
            var span=Vector2.right*4;
            var error=game.Commission(Works.Sandbags,walker.Position-span,walker.Position+span);
            Require(error==null,"crossing plan refused "+error);
            Require(walker.Goal==station && walker.Walking,"placing a plan diverted a passing team");
            game.Cancel(game.WorksInProgress[0]);
            Require(game.AdvanceUntil(900,()=>!walker.Walking) && (walker.Position-goal).sqrMagnitude<1,
                "team never reached its original destination");
        }

        static void Approach(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*16;
            var (team,group)=game.Stage(1,Role.Line,start);
            // Reverse both wings relative to the roster. There is no reason
            // for either pair to trade sides on this clear stretch.
            var offsets=new[]{Vector2.zero,new Vector2(2,-1),new Vector2(-2,-1),
                new Vector2(3.5f,-3),new Vector2(-3.5f,-3),new Vector2(0,-4.5f)};
            foreach (var p in team.People)
            {
                p.Put(start+offsets[p.Slot]);
                p.Facing=Vector2.down;
            }
            game.Tick();
            Require(game.Move(group,goal),"open approach refused");
            var leader=team.Leader;
            int braking=0, walking=0;
            float glance=0;
            for (int t=0;t<400;t++)
            {
                float prior=leader.Velocity.magnitude;
                game.Tick();
                if (team.RearWatch is { Walking:true } back)
                {
                    var motion=game.FriendlyMotion(group,back.Slot,1);
                    Require(motion.DisplayFacing==motion.Facing,"rear glance steered a moving body");
                    var torso=Vector3.zero;
                    var head=Vector3.zero;
                    FieldView.Watch(motion,new FieldView.Individual(back.Key),0,ref torso,ref head);
                    glance=Mathf.Max(glance,Mathf.Abs(torso.y+head.y));
                }
                float speed=leader.Velocity.magnitude;
                float gap=(leader.Position-goal).sqrMagnitude;
                if (gap<1 && speed>.1f && speed<prior-.04f) braking++;
                if (gap>=1 && gap<4 && speed>=1.39f && speed<=1.61f) walking++;
                if (team.LastOrder>0 && Array.TrueForAll(team.People,p=>!p.Walking && p.LastOrder==team.LastOrder)) break;
            }
            Require((leader.Position-goal).sqrMagnitude<.01f && braking>=4,"guide failed to brake into position");
            Require(walking>=10,"quiet arrival skipped the walk before braking");
            Require(glance>90,"the moving glance never cleared the shoulder");
            foreach (var p in team.People)
            {
                float side=offsets[p.Slot].x;
                Require(!p.Walking && !p.Stalled && (p.Position-p.MarchGoal).sqrMagnitude<.16f &&
                    (side==0 || (p.Position.x-goal.x)*side>0),"wing crossed or stopped short: "+p.Name);
            }
            game.AdvanceTicks(60);
            var rear=team.RearWatch;
            Require(rear!=null && rear!=leader && rear.Position.y<leader.Position.y-3,"rear watch missed the tail");
            bool left=false,right=false;
            foreach (var p in team.People)
            {
                var motion=game.FriendlyMotion(group,p.Slot,1);
                Require((Vector2.Dot(motion.DisplayFacing,Vector2.up)<-.7f)==(p==rear) &&
                    motion.DisplayFacing==p.Facing && !motion.Aiming,
                    $"watch at slot {p.Slot}, rear {rear.Slot}, facing {p.Facing}, displayed {motion.DisplayFacing}, aiming {motion.Aiming}");
                if (p==rear) continue;
                left|=p.Position.x<goal.x && motion.DisplayFacing.x<-.3f;
                right|=p.Position.x>goal.x && motion.DisplayFacing.x>.3f;
            }
            Require(left && right,"both wings still looking straight ahead");
            rear.Duty=Duty.Assisting;
            team.WatchStep(game.Ticks+1);
            Require(team.RearWatch!=null && team.RearWatch!=rear &&
                game.FriendlyMotion(group,rear.Slot,1).WatchSeconds==0,"helper kept the watch");
            rear.Duty=Duty.Waiting;
            Require(game.Move(group,goal+Vector2.up*8,arrival:Vector2.right),"directed arrival refused");
            game.AdvanceTicks(320);
            Require(team.ArrivalOrder==group.Issued && team.RearWatch==null &&
                Array.TrueForAll(team.People,p=>Vector2.Dot(game.FriendlyMotion(group,p.Slot,1).DisplayFacing,
                    Vector2.right)>.97f),"watch overrode explicit facing");
        }

        static void WallCrossing(Vale flat)
        {
            var map=new Battlefield(flat);
            var nav=map.Routes;
            var start=flat.Size.Center;
            var goal=start+20*Vector2.up;
            var span=16*Vector2.right;
            foreach (int offset in new[]{5,15})
            {
                var mid=start+offset*Vector2.up;
                map.Fence(Works.Sandbags,mid-span,mid+span);
            }
            var p=new Section(1,1,Role.Line,"Cross",start,-1,map,100).Leader;
            p.Position=p.Previous=start;
            int tick=0,crests=0;
            void Step()
            {
                nav.NewTick(++tick);
                p.Previous=p.Position;
                p.Step(map,tick);
                Require((p.Position-p.Previous).sqrMagnitude<=.35f*.35f,"jump at a wall");
                if (p.Climbing)
                {
                    Require(!p.CanSetPosture && p.Stance==Stance.Stand,"went to ground on the crest");
                    if (tick-p.ClimbStart==p.ClimbTicks/2)
                    {
                        Require(p.ClimbRise>1,"missing height at the crest");
                        ++crests;
                    }
                }
                else Require(nav.Free(p.Position,Travel.Foot),"left a man in the wall");
            }
            Require(p.Accept(map,goal,1),"two walls refused");
            while (tick<300 && p.Walking) Step();
            Require(crests==2 && p.Position==goal,"failed to cross successive walls");
            Require(p.Accept(map,start,2),"return refused");
            while (tick<450 && crests==2) Step();
            Require(p.Climbing && p.Accept(map,goal,3),"recall refused at crest");
            while (tick<650 && (p.Climbing || p.Walking)) Step();
            Require(crests==4 && p.Position==goal,"recall lost during climb");
            var edge=start+15*Vector2.up;
            p.Position=p.Previous=edge+Vector2.up*.75f;
            Require(p.Accept(map,start,4),"short takeoff refused");
            while (tick<710 && p.Walking && !p.Climbing) Step();
            var lip=new Motion(p,.5f,tick,forView:true).ClimbEdge;
            Require(p.Climbing && Mathf.Abs(lip.y-edge.y)<.001f &&
                (lip-(p.WallLink.From+p.WallLink.To)*.5f).magnitude>.05f &&
                new Motion(p,1,tick).ClimbEdge==default,"wrong or hidden climb edge");
            while (tick<780 && p.Climbing) Step();
            Require(new Motion(p,1,tick,forView:true).ClimbEdge==default,"kept edge after landing");
            p.Health=Condition.Injured;
            Require(p.Accept(map,start,5) && p.WallLink.Wall==null,"wounded walker sent over wall");

            var a=start-span;
            var b=start+span;
            var rail=nav.Wall(a,b,.99f,.21f,CoverMaterial.Timber,growth:true);
            nav.Scenery(start,1,Travel.Foot,false);
            nav.Scenery(start,1,Travel.Foot,true);
            Require(nav.Buildable(start) && !nav.Free(start,Travel.Foot),"rail blocked work or lost its span");
            var pier=nav.Wall(a,b,1.26f,.5f,CoverMaterial.Stone);
            var thick=nav.Wall(a,b,1.1f,.71f,CoverMaterial.Stone);
            Require(rail.Low && !pier.Low && !thick.Low,"height or thickness ignored");
            nav.OpenWall(pier);
            Require(!nav.Buildable(start),"rail masked permanent masonry");
            nav.OpenWall(thick);
            Require(nav.Buildable(start) && !nav.Free(start,Travel.Foot),"removing masonry also removed the fence");
            nav.OpenWall(rail);
            Require(nav.Free(start,Travel.Foot),"removed fence still blocks the path");
            nav.Wall(a,b,.99f,.21f,CoverMaterial.Timber,growth:true);
            nav.Wall(a,b);
            nav.OpenWall(a,b,growth:true);
            Require(!nav.Buildable(start) && !nav.Free(start,Travel.Foot),"clearing a fence removed the wall");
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
            Require(nav.OpenSegment(start,goal,Travel.Foot) && walker.Accept(map,goal,1),"no clear approach");

            int tick=0;
            void Step()
            {
                nav.NewTick(++tick);
                walker.Previous=walker.Position;
                walker.Step(map,tick);
                Require((walker.Position-walker.Previous).sqrMagnitude<.36f &&
                    nav.OpenSegment(walker.Previous,walker.Position,Travel.Foot) &&
                    Battlefield.DistanceToLine(walker.Position,a,b)>.6f,"walker jumped or clipped through sandbags");
            }

            // A light sideways push in a queue must not steer the braking stride.
            while (tick<6) Step();
            var incoming=walker.Velocity;
            walker.Headway=0;
            walker.Steering=Vector2.Perpendicular(incoming).normalized*.25f;
            Step();
            Require(walker.Walking && walker.Velocity.normalized==incoming.normalized &&
                walker.Velocity.sqrMagnitude<incoming.sqrMagnitude &&
                walker.Position==walker.Previous+walker.Velocity*Skirmish.Step,"lost braking stride in queue");
            walker.Headway=1;
            walker.Steering=Vector2.zero;

            // Finish a diagonal wall while a walker is following the original straight route.
            while (tick<12) Step();
            Require(walker.Position!=start && nav.OpenSegment(walker.Position,goal,Travel.Foot),"approach stalled");
            map.Fence(Works.Sandbags,a,b);
            var cap=b+span.normalized*.18f;
            Require(!nav.Free(center+span.normalized*.125f,Travel.Foot),"gap between sandbags");
            Require(!nav.OpenSegment(cap-normal*2,cap+normal*2,Travel.Foot),"walked through sandbag end");
            Require(!nav.OpenSegment(walker.Position,goal,Travel.Foot) &&
                !nav.OpenSegment(start,goal,Travel.Wheel),"completed wall still passable");
            var path=new System.Collections.Generic.List<Vector2>();
            Require(nav.Plan(goal,start,Travel.Foot,path) && path.Count>1,"no detour in route preview");
            var from=goal;
            foreach (var to in path)
            {
                Require(nav.OpenSegment(from,to,Travel.Foot),"preview cuts through wall");
                from=to;
            }
            Require((from-start).sqrMagnitude<.25f,"preview stopped short of destination");
            while (tick<700 && walker.Walking) Step();
            Require(!walker.Walking && !walker.Stalled && (walker.Position-goal).sqrMagnitude<.25f,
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
                Require(nav.Free(slot,Travel.Foot) && map.Sheltered(slot) &&
                    !nav.Free(mid+outward*.45f,Travel.Foot),"wall clearance consumed usable shelter");
                Require(nav.Nearest(mid+outward*.1f,Travel.Foot,out var edge) &&
                    nav.OpenSegment(slot,edge,Travel.Foot),"wall construction displaced walker to far side");
                var team=new Section(2,1,Role.Line,"Muster",slot,-1,map,110);
                foreach (var person in team.People)
                    Require(nav.OpenSegment(slot,person.Position,Travel.Foot),"muster split across wall");
                Require(nav.Plan(slot,opposite,Travel.Foot,path),"could not leave a wall slot");
                from=slot;
                foreach (var to in path)
                {
                    Require(nav.OpenSegment(from,to,Travel.Foot),"slot detour cut a corner");
                    from=to;
                }
                Require(from==opposite,"could not reach the opposite slot");
            }

            var helper=new Section(3,1,Role.Medic,"Helper",mid-Vector2.up*.7f,-1,map,120).Leader;
            var injured=new Section(4,1,Role.Line,"Patient",mid+Vector2.up*.7f,-1,map,130).Leader;
            injured.Wound(true);
            nav.NewTick(1);
            helper.Assist(map,injured);
            helper.Step(map,1);
            Require(injured.Helper==helper && injured.Aid==0 && helper.Walking,"treated a patient through a wall");
            for (int t=2;t<600 && injured.Aid==0;t++)
            {
                nav.NewTick(t);
                helper.Previous=helper.Position;
                helper.Step(map,t);
                Require(nav.OpenSegment(helper.Previous,helper.Position,Travel.Foot),"helper cut through the wall");
            }
            Require(injured.Aid>0 && helper.Position.y>mid.y,"helper never walked around to the patient");

            var wire=center-Vector2.right*12;
            var traps=center+Vector2.right*12;
            map.Fence(Works.Wire,wire-Vector2.up*2,wire+Vector2.up*2);
            map.Fence(Works.TankTraps,traps-Vector2.up*2,traps+Vector2.up*2);
            Require(!nav.Free(wire,Travel.Foot) && nav.Free(wire,Travel.Wheel),"wire travel modes changed");
            Require(nav.Free(traps,Travel.Foot) && !nav.Free(traps,Travel.Wheel),"tank trap travel modes changed");
        }

        static void SkirtHull(Vale flat)
        {
            var game=new Skirmish(flat);
            var nav=game.Map.Routes;
            var at=new Vector2(181.24f,173.56f);
            var axis=new Vector2(.572f,-.82f).normalized;
            // Two stationary drivers can have the same clock but a different
            // obstruction to keep clear of when they start cutting corners.
            uint Divert(float offset)
            {
                nav.NewTick();
                var tank=new Section(1,1,Role.Tank,"Detour",at-Vector2.right*22,-1,game.Map,100).Leader;
                Require(tank.Accept(game.Map,at+Vector2.right*22,1),"detour order refused");
                tank.PassVehicle(nav,at+Vector2.up*offset,Vector2.right,1,pedestrian:true);
                Require(!tank.DetourFailed(1) && tank.StepsLeft>1,"driver found no way around the body");
                return tank.ReactionFingerprint(1);
            }
            Require(Divert(1)!=Divert(-1),"opposite detours had the same fingerprint");
            var hull=new RoadUser(game.StageCheck(1,Role.Tank,at).Leader);
            hull.Begin(at,axis,false,at,1);
            nav.Traffic.Add(hull);
            var from=at+new Vector2(-3.22f,.41f);
            var goal=at+new Vector2(17.26f,17.94f);
            var path=new System.Collections.Generic.List<Vector2>();
            nav.NewTick();
            Require(nav.Around(from,goal,at,axis,Travel.Foot,path),"stranded beside a slanted hull");
            foreach (var step in path)
            {
                Require(!hull.BlocksWalk(from,step),"detour clipped the rear corner");
                from=step;
            }
            Require(from==goal,"detour lost the post");
        }

        static void OccupiedBend()
        {
            // The casualty lies on the first bend, or across the centre of
            // the walker's own square. Both routes must start at his feet.
            PassCasualty(new(647.852f,531.263f),new(648.5f,531.5f),new(-.34f,.94f),new(652.2f,526));
            PassCasualty(new(743.962f,545.031f),new(743.78f,545.93f),new(.6f,.8f),new(712.715f,467.019f));
            PassCasualty(new(402.77f,771.67f),new(402.17f,771.33f),new(-.54f,.84f),new(390.5f,802.5f),boxed:true);
            PassCasualty(new(685.909f,487.588f),new(685.22f,487.50f),new(.26f,-.97f),new(171.156f,106.147f),boxed:true);
        }

        static void PassCasualty(Vector2 start,Vector2 bend,Vector2 facing,Vector2 exit,bool boxed=false)
        {
            var game=new Skirmish(Vale.Load(District.RedSalt),
                new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),17);
            // This is about the way round. The opening patrols would shoot him on it.
            game.StagePatrolsAtHome();
            var team=game.StageCheck(1,Role.Line,bend-Vector2.right*40);
            var walker=team.Leader;
            var casualty=team.People[1];
            casualty.Health=Condition.Dead;
            casualty.Duty=Duty.Recovering;
            casualty.Position=casualty.Previous=bend;
            casualty.Facing=casualty.PreviousFacing=facing.normalized;
            walker.Position=walker.Previous=start;
            walker.Facing=walker.PreviousFacing=(bend-start).normalized;
            team.LastOrder=team.MarchOrder=1;
            walker.MarchGoal=exit;
            Require(walker.Accept(game.Map,exit,1),"occupied bend order refused");
            bool stopped=false;
            for (int i=0;i<160 && (walker.Position-start).sqrMagnitude<16;i++)
            {
                game.Tick();
                Require(Skirmish.FromBody(walker.Position-bend,casualty.Facing).sqrMagnitude>.42f,"walked over a casualty");
                Require(game.Map.Routes.OpenSegment(walker.Previous,walker.Position,Travel.Foot),"cut through the corner");
                if (boxed && !walker.Walking)
                {
                    stopped=true;
                    Require(walker.Short && i<80 && walker.Goal==exit,"sealed corner silently consumed the order");
                    Require(game.Map.Routes.Reachable(start,exit,Travel.Foot),"one obstruction closed the map for everybody");
                    Require(!walker.Accept(game.Map,exit,1) && !walker.Walking,"repeated assignment walked back into the same corner");
                    casualty.Position=casualty.Previous=bend-Vector2.right*40;
                    game.AdvanceTicks(200);
                    Require(!walker.Walking && walker.Short,"retried a blocked stride before it reopened");
                    game.AdvanceUntil(520,()=>(walker.Position-start).sqrMagnitude>=16);
                    break;
                }
            }
            Require(stopped==boxed && !walker.Stalled && !walker.Short && walker.Goal==exit && (walker.Position-start).sqrMagnitude>=16,
                "kept planning through an occupied bend: "+walker.Trace(game.Map.Routes));
        }

        static void SettledCrossing(Vale flat)
        {
            var map=new Battlefield(flat);
            var start=new Vector2(90,90);
            var team=new Section(0,1,Role.Line,"Crossing",start,-1,map,0);
            team.LastOrder=team.MarchOrder=1;
            team.Accepted=new OrderDetails { Kind=Intent.Move };
            team.Street=new StreetMarch { Centre=start, Axis=Vector2.up, Near=3, Far=9, Half=4, OpenAt=1, Next=100 };
            for (int i=0;i<3;i++)
            {
                var p=team.People[i];
                p.Position=p.Previous=start+Vector2.right*(i-1)+Vector2.up*(i==0 ? 1 : 9);
                p.MarchGoal=p.Position+Vector2.up*(i==0 ? 14 : 0);
                Require(p.Accept(map,p.MarchGoal,1),"crossing assignment failed");
            }
            team.People[2].Short=true;
            team.PrepareMarch(map,2);
            Require(team.People[0].LineTurn==MarchTurn.Cross,"two stationary men kept the junction closed");

            // One pavement, one scout already at the kerb. The covering file
            // must send the next man even if nobody is on the opposite side.
            team.Street=new StreetMarch { Centre=start, Axis=Vector2.up, Near=18, Far=24, Half=4, Looked=1, Next=100 };
            for (int i=0;i<2;i++)
            {
                var p=team.People[i];
                p.Position=p.Previous=start+Vector2.left*4+Vector2.up*(15-2*i);
                p.MarchGoal=p.Position+Vector2.up*30;
                Require(p.Accept(map,p.MarchGoal,1),"single file failed to approach");
            }
            team.PrepareMarch(map,3);
            Require(team.People[0].LineTurn==MarchTurn.Wait && team.People[1].LineTurn==MarchTurn.Scout,
                "first scout waited for an empty pavement");
        }

        static void StreetEscort()
        {
            StreetEscort(false);
            StreetEscort(true);
        }

        static void StreetEscort(bool singleFile)
        {
            var game=new Skirmish(Vale.Load(District.Foundry),new MatchRules(BattleMode.TownControl,
                versus:true,aiMask:0),17);
            game.StageEncounter(0);
            game.StagePatrolsAtHome();
            var start=new Vector2(610,512);
            var goal=start+Vector2.right*64;
            var (squad,foot)=game.Stage(1,Role.Line,start);
            var (vehicle,driver)=game.Stage(1,Role.IFV,start+Vector2.right*9);
            if (singleFile)
                foreach (var p in squad.People)
                    if (p!=squad.Leader) p.Health=Condition.Dead;
            int escort=vehicle.Id+1;
            Require(game.DirectedMove(foot,goal,escort:squad.Id+1)!=null &&
                new BattleOrder(Request.Move,foot,squad.Id+1){Point=goal}.Apply(game).Error=="The vehicle they follow is gone",
                "invalid escort accepted or mistaken for impassable terrain");
            Require(game.DirectedMove(driver,goal,escort:escort)==null &&
                game.DirectedMove(foot,goal-Vector2.right*7,escort:escort)==null,"mixed move refused");
            bool linked=false,stopped=false,checkedBoth=false,glanced=false;
            const int lastReport=339;
            bool warned=false,scanned=false;
            for (int t=0;t<850;t++)
            {
                if (singleFile && t<=lastReport)
                    vehicle.Leader.Heard=new Sighting(992,t,"Scout",new Vector2(640,532),Vector2.down,Role.AntiArmor);
                // A reported danger on the next block, with no live target to aim at.
                if (t%60==0) game.Headquarters.Contacts[991]=new Sighting(991,t,"Scout",
                    new Vector2(643,511),Vector2.left,Role.Line);
                game.Tick();
                linked|=squad.Shield!=null;
                int crossing=0;
                foreach (var p in squad.People)
                {
                    if (!p.Mobile) continue;
                    if (p.Position.x>=636 && p.Position.x<644) crossing++;
                    Require(game.Map.Routes.OpenSegment(p.Previous,p.Position,Travel.Foot),"cut a building corner");
                    glanced=glanced || new Motion(p,1,t,forView:true).StreetLook.sqrMagnitude>.99f;
                }
                checkedBoth|=squad.Street.Looked==3;
                if (singleFile)
                {
                    warned|=vehicle.Response?.Contains("launcher in side street")==true;
                    if (vehicle.Leader.Driver.SideLook!=Vector2.zero)
                    {
                        Require(!Sighting.Recent(lastReport,-1,game.Ticks),"the crew ignored a fresh launcher report");
                        scanned|=Mathf.Abs(vehicle.Leader.TurretFacing.y)>.45f;
                    }
                }
                else Require(vehicle.Position.x<=632 || checkedBoth,"driver entered before both scouts checked");
                Require(crossing<=2,"street crossing admitted a third man");
                if (vehicle.Position.x>621 && vehicle.Position.x<633 && vehicle.Leader.Velocity.sqrMagnitude<.04f)
                    stopped=true;
                if (vehicle.Position.x>644 && Array.TrueForAll(squad.People,p=>!p.Mobile || p.Position.x>645)) break;
            }
            if (singleFile)
            {
                Require(warned && scanned && vehicle.Response?.Contains("side street")!=true,
                    "crew failed to hold on a warning or look after its expiry");
                Require(vehicle.Position.x>644,"crew never cleared the junction");
                return;
            }
            Require(linked && stopped && checkedBoth,"escort failed to wait for the corner check");
            Require(glanced,"neither file watched a window");
            Require(Array.TrueForAll(squad.People,p=>!p.Mobile || p.Position.x>645),"street crossing never released");
            Require(game.DirectedMove(driver,goal+Vector2.right*20)==null,"driver redirect refused");
            game.AdvanceUntil(150,()=>vehicle.Accepted.Escort==0);
            game.Tick();
            Require(vehicle.Accepted.Escort==0 && squad.Shield==null,"a replacement order kept the escort");
        }

        static void MarchBearing(Vale flat)
        {
            var map=new Skirmish(flat).Map;
            var start=new Vector2(25.5f,139.5f);
            var team=new Section(1,1,Role.Line,"March",start,-1,map,100);
            var man=team.Leader;
            team.LastOrder=team.MarchOrder=1;
            man.Position=man.Previous=start;
            man.Facing=Vector2.up;
            var goal=man.MarchGoal=start+Vector2.up*40;
            var bend=start+Vector2.up*20;
            Require(man.Accept(map,goal,1,new() { bend,goal }) && man.Accept(map,goal,1) && man.StepsLeft==2,
                "repeating a march replaced the road");
            // Make room on the right while the road continues straight ahead.
            for (int tick=1;tick<=8;tick++)
            {
                man.Previous=man.Position;
                man.CheckPassage(map.Routes);
                man.Steering=Vector2.left*team.Speed;
                man.Step(map,tick);
            }
            Require(man.Position.x<start.x && man.Position.y>start.y && Vector2.Dot(man.Facing,Vector2.up)>.99f,
                $"turned off the road for a sidestep: {man.Facing}, {man.Position-start}");
            man.MarchGoal=man.Position+Vector2.up*.4f;
            Require(man.Accept(map,man.MarchGoal,1) && !man.Walking,"walked a last half step to correct his post");
            man.MarchGoal=start-Vector2.up*10;
            Require(man.Accept(map,man.MarchGoal,1) && man.Walking,"a new destination did not release the file");

            // A halt just past a bend leaves a half-step back to it. The narrow way still needs that step.
            man.Previous=man.Position=start+Vector2.right*.3f;
            man.Facing=Vector2.right;
            man.Velocity=man.Steering=Vector2.zero;
            var back=man.Position-Vector2.up*.2f;
            man.MarchGoal=man.Position+Vector2.up*12;
            map.Routes.Block(start+new Vector2(1,5),.1f,Travel.Foot);
            Require(man.Accept(map,man.MarchGoal,1,new() { back,man.MarchGoal }),"narrow march refused");
            man.CheckPassage(map.Routes);
            man.Step(map,9);
            Require(man.Position.y<man.Previous.y && man.Facing.y>0,"turned round for a half-step to a bend");
        }

        // Pushed against the edge of something beside his road, he steps past it and never turns round for a new road.
        static void BrushedEdge(Vale flat)
        {
            var map=new Skirmish(flat).Map;
            var start=new Vector2(25.5f,139.5f);
            for (int side=-1;side<=1;side+=2)
            {
                var team=new Section(1,1,Role.Line,"March",start,-1,map,100);
                var man=team.Leader;
                team.LastOrder=team.MarchOrder=1;
                man.Position=man.Previous=start;
                man.Facing=Vector2.up;
                var goal=man.MarchGoal=start+new Vector2(side,16);
                map.Routes.Block(start+new Vector2(side,6),.1f,Travel.Foot);
                Require(man.Accept(map,goal,1,new() { goal }),"no road beside the edge");
                bool pushed=false;
                for (int tick=1;tick<=200 && man.Walking;tick++)
                {
                    man.Previous=man.Position;
                    man.CheckPassage(map.Routes);
                    bool near=(man.Position.x-start.x)*side<.8f && man.Position.y<start.y+5;
                    man.Steering=near ? Vector2.right*(side*team.Speed) : Vector2.zero;
                    man.Step(map,tick);
                    pushed|=!map.Routes.OpenSegment(man.Position,goal,Travel.Foot);
                    Require(Vector2.Dot(man.Facing,Vector2.up)>.5f && man.Position.y>man.Previous.y-.01f,
                        $"turned round beside an edge: {man.Facing}, {man.Position-start}");
                }
                Require(pushed && !man.Walking && (man.Position-goal).magnitude<.5f,$"didn't pass the edge: {man.Position-start}");
            }
        }

        static void MarchSurface(Vale flat)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var start=new Vector2(155.5f,15.5f);
            var goal=new Vector2(155.5f,41.5f);
            map.Fence(Works.Sandbags,new Vector2(159,15),new Vector2(159,40));
            Require(map.OnRoad(new Vector2(150,26)) && !map.OnRoad(start),"southern road mask misaligned");
            var squad=game.StageCheck(1,Role.Line,start);
            Require(game.GroundFor(squad)==MarchGround.Road,"no friendly march preference");
            var report=new Sighting(991,0,"Scout",start+Vector2.right*34,Vector2.left,Role.Line);
            game.Headquarters.Contacts[report.Key]=report;
            Require(game.GroundFor(squad)==MarchGround.Cover,"nearby report did not override road");
            game.Headquarters.Contacts.Clear();
            squad.People[1].Seen=report;
            Require(game.GroundFor(squad)==MarchGround.Cover,"local contact ignored");
            squad.People[1].Seen=null;

            int Walk(MarchGround ground)
            {
                var walkers=new Section(1,1,Role.Line,"March",start,-1,map,100);
                var guide=walkers.Leader;
                walkers.LastOrder=walkers.MarchOrder=1;
                guide.MarchGoal=goal;
                guide.Position=guide.Previous=start;
                walkers.PreferredGround=ground;
                Require(guide.Accept(map,goal,1),"march refused");
                int samples=0;
                for (int tick=1;tick<=700 && guide.Walking;tick++)
                {
                    guide.Previous=guide.Position;
                    guide.CheckPassage(map.Routes);
                    guide.Step(map,tick);
                    Require(map.Routes.OpenSegment(guide.Previous,guide.Position,Travel.Foot),"invalid lane change");
                    if (ground==MarchGround.Road ? map.OnRoad(guide.Position) : map.Sheltered(guide.Position))
                        samples++;
                }
                Require((guide.Position-goal).sqrMagnitude<.25f && !guide.Stalled,"lane overrode destination");
                return samples;
            }
            int road=Walk(MarchGround.Road), cover=Walk(MarchGround.Cover);
            Require(road>30 && cover>30,$"preferred terrain ticks: road {road}, cover {cover}");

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
                Require(map.Routes.OpenSegment(start,goal,Travel.Foot),"parallel-road fixture obstructed");
                return Walk(MarchGround.Road);
            }
            try
            {
                Require(Parallel(10)==0,"detoured for a short road fragment");
                Require(Parallel(68)>100,"missed a faster parallel road");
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
                Require(routes.Plan(start,goal,mode,points) && routes.Expanded>before,"did not search the "+mode+" guide");
                return routes.Expanded-before;
            }
            void Compare(Routes edited,Routes reference,Travel mode)
            {
                long cells=Plan(edited,mode,path), other=Plan(reference,mode,expected);
                Require(cells==other,$"{mode} guide expanded {cells} vs {other} cells after terrain change");
                Require(path.Count==expected.Count,$"{mode} guide returned {path.Count} vs {expected.Count} points");
                for (int i=0;i<path.Count;i++) Require(path[i].Equals(expected[i]),"guide changed the route");
                Require(edited.Largest==reference.Largest,"stale guide after terrain change");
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
            Require(clear.OpenSegment(west,east,Travel.Foot) &&
                clear.Around(west,east,middle,Vector2.right,Travel.Foot,path,pedestrian:true) && path.Count>1 &&
                clear.OpenSegment(east,west,Travel.Foot),"temporary pedestrian lost or left in a clear strip");
            var diagonal=west+Vector2.one*32;
            var corner=west+new Vector2(16,15);
            clear.Scenery(corner,0,Travel.Foot,false);
            Require(!clear.OpenSegment(west,diagonal,Travel.Foot) && !clear.OpenSegment(diagonal,west,Travel.Foot),
                "foot route clipped the blocked side of a block corner");
            clear.Scenery(corner,0,Travel.Foot,true);
            Require(clear.OpenSegment(west,diagonal,Travel.Foot),"cleared block corner stayed closed");
            clear.Wall(middle-Vector2.up,middle+Vector2.up);
            Require(!clear.OpenSegment(west,east,Travel.Foot) && !clear.OpenSegment(east,west,Travel.Foot),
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
            Require(!nav.Reachable(start,outside,Travel.Wheel),"a split block joined parallel roads");
            nav.Scenery(gate,0,Travel.Wheel,true);
            Require(nav.Reachable(start,outside,Travel.Wheel),"a new opening missed the second road");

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
                Require(clear.Reachable(start,goal,mode),"corner exits blocked");
                clear.NewTick();
                Require(clear.Around(start,goal,low,Vector2.right,mode,path,pedestrian:true) && path.Count>1 &&
                    clear.OpenSegment(start,goal,mode),"temporary detour lost a gate or left it blocked");
                clear.Scenery(low,0,mode,false);
                Require(!clear.OpenSegment(start,goal,mode) && clear.Reachable(start,goal,mode),"lost the second exit");
                clear.Scenery(low,0,mode,true);
                Require(clear.Reachable(start,goal,mode),"lost access after opening the first exit");
                clear.Scenery(low,0,mode,false);
                clear.Scenery(high,0,mode,false);
                Require(!clear.Reachable(start,goal,mode) && !clear.NearestReachable(start,goal,mode,out _,1),
                    "two closed exits kept each other reachable");
                clear.Scenery(high,0,mode,true);
                Require(clear.Reachable(start,goal,mode) && clear.Plan(start,goal,mode,path),"reopened exit stayed cut off");
                clear.NewTick();
                int searches=clear.Searches;
                Require(!clear.Around(start,goal,high,Vector2.right,mode,path,pedestrian:true) && path.Count==0 &&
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
            for (int y=-155;y<=700;y++) nav.Block(start+new Vector2(8,y),.51f,Travel.Foot);
            var squad=new Section(1,-1,Role.Line,"Queue",start,-1,map,100);
            squad.LastOrder=squad.MarchOrder=1;
            var leader=squad.Leader;
            leader.Facing=Vector2.up;
            foreach (var p in squad.People)
            {
                p.Position=start-Vector2.right*p.Slot;
                Require(nav.OpenSegment(p.Position,start,Travel.Foot),"fixture starts behind an obstacle");
                p.MarchGoal=goal;
                Require(p.Accept(map,goal,1) && p.Walking,"did not accept a queued order");
            }
            Require(leader.StepsLeft==1,"long route did not queue");
            leader.Step(map,1);
            Require(leader.Position.x>start.x && leader.Facing.x>0,"no movement on the order tick");
            var cancelled=squad.People[2];
            cancelled.Accept(map,cancelled.Position,2);
            var tired=squad.People[3];
            var stop=tired.Position;
            tired.Fatigue=.92f;
            tired.Step(map,1);
            Require(tired.Duty==Duty.Resting && !tired.Walking && tired.Position==stop,
                "a cancelled search kept an exhausted walker moving");
            // A simultaneous route preview uses its own scratch space.
            var path=new System.Collections.Generic.List<Vector2>();
            long before=nav.Expanded;
            Require(nav.Plan(start,goal,Travel.Foot,path),"preview failed during resident search");
            long full=nav.Expanded-before;
            Require(before>0 && before<full && path.Count>1,"fixture missed a partially explored detour");
            int ticks=0,slice=nav.WalkSlice;
            while (nav.Expanded<2*full)
            {
                // Changes in crowd size must not discard or restart waiting orders.
                long expanded=nav.Expanded;
                nav.NewTick(ticks+2,(ticks&1)==0 ? 180 : 6);
                ++ticks;
                Require(nav.WalkSlice==slice && nav.FootSpent<=slice,"crowd size changed foot scheduling");
                // Laying the guide looks at no cells, but it is paid from the same walking.
                Require(nav.Expanded>expanded || nav.FootSpent>0,"queued search stalled");
            }
            Require(nav.Expanded==2*full,$"resumed search repeated or skipped cells: {nav.Expanded}, full {full}, searches {nav.Searches}, ticks {ticks}");
            Require(leader.StepsLeft>=path.Count && squad.People[1].StepsLeft>1,"did not finish deferred paths");
            Require(nav.Searches==2,"followers repeated their leader's search");
            Require(!cancelled.Walking && cancelled.LastOrder==2,"old route replaced a new order");
            Require(!tired.Walking && tired.Position==stop,"queue completion restarted a cancelled walk");

            // A post must use the exact walkable
            // endpoint from the preview, even when it closes during the search.
            var post=path[^1];
            Require(nav.Free(post,Travel.Foot) && !nav.OpenSegment(start,post,Travel.Foot),
                "expected a walkable post across the wall");
            map.Excavate(start-Vector2.up*3,start+Vector2.up*3);
            map.Excavate(post-Vector2.up*3,post+Vector2.up*3);
            var guard=new Section(2,-1,Role.Line,"Posts",start,-1,map,120).Leader;
            guard.Team.LastOrder=guard.Team.MarchOrder=guard.Team.TrenchOrder=1;
            guard.MarchGoal=post;
            var edge=guard.Previous=guard.Position=start+Vector2.right*.6f;
            nav.NewTick(100);
            Require(guard.Accept(map,post,1),"post order refused");
            Require(guard.StepsLeft==1 && !guard.FollowingTrench,"post route did not queue: "+guard.Trace(nav));
            guard.Step(map,100);
            Require(guard.Position==edge && guard.InTrench && !guard.AtTrench &&
                !guard.KeepsTrench(map,edge+Vector2.right*.15f) && guard.KeepsTrench(map,edge+Vector2.up*.15f),
                "pending route allowed a step or a shove up the bank");
            nav.Scenery(post,0,Travel.Foot,false);
            nav.NewTick(101);
            Require(guard.HeldUp && guard.Destination==post,"queued approach ignored a closed post");
            nav.Scenery(post,0,Travel.Foot,true);
            for (int tick=102;tick<=300 && guard.Position==edge;tick++)
            {
                nav.NewTick(tick);
                guard.Step(map,tick);
            }
            Require(guard.Position!=edge && guard.StepsLeft>1 && guard.Destination==post && !guard.Stalled,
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
            Require(tail.Accept(map,goal,1) && tail.Short,"expected a partial route");
            int tick=0;
            void Advance(int count)
            {
                for (int i=0;i<count;i++)
                {
                    map.Routes.NewTick();
                    tail.Previous=tail.Position;
                    tail.CheckPassage(map.Routes);
                    tail.Step(map,++tick);
                    Require(map.Routes.OpenSegment(tail.Previous,tail.Position,Travel.Foot),"crossed sealed perimeter");
                }
            }
            Advance(400);
            Require(!tail.Walking && tail.Short,"did not settle short");
            var edge=tail.Position;
            int failures=map.Routes.Failures;
            Advance(300);
            Require(tail.Position==edge && map.Routes.Failures==failures,"kept probing unreachable ground");

            guide.Position=guide.Goal=guide.MarchGoal=goal+Vector2.up*9;
            guide.LastOrder=1;
            Advance(700);
            Require(!tail.Walking && (tail.Position-guide.Position).sqrMagnitude<5 &&
                tail.Goal==goal && tail.Short,"did not regroup beside settled peer");
            var spot=tail.Position;
            Advance(300);
            Require(spot==tail.Position && !tail.Walking,"oscillated between peer and station");

            // Routes only adds blocks. Swap in the identical clear terrain
            // without replacing the walker or reissuing the order.
            map=new Battlefield(flat);
            Advance(300);
            Require(!tail.Walking && !tail.Short && (goal-tail.Position).sqrMagnitude<.01f,
                "did not resume original order after obstruction cleared");

            // A blocked queue has no terrain revision. Hold headway at zero
            // through a stall, then let the delayed retry clear it.
            tail.Position=goal-Vector2.up*18;
            tail.Headway=0;
            for (int i=0;i<60 && !tail.Walking;i++) Advance(1);
            Require(tail.Walking,"queue did not set out");
            Advance(200);
            int held=tail.Stall;
            Require(held>=200 && tail.Accept(map,goal,1),"queue lost its order");
            Advance(399-held);
            Require(tail.Stall==399 && tail.Walking,"repeat order changed time spent waiting");
            Advance(1);
            Require(tail.Stalled && !tail.Walking,"queue did not enter backoff at twenty seconds");
            tail.Headway=1;
            Advance(350);
            Require(!tail.Stalled && !tail.Walking && (goal-tail.Position).sqrMagnitude<.01f,
                "did not catch up after queue cleared");

            var failed=goal-Vector2.up;
            var far=failed-Vector2.up*7;
            var detour=new System.Collections.Generic.List<Vector2>();
            map.Routes.NewTick();
            Require(map.Routes.Around(goal,far,failed,Vector2.down,Travel.Foot,detour,blockedWalker:tail),
                "no way around one closed step");
            var from=goal;
            foreach (var at in detour)
            {
                Require(Battlefield.DistanceToLine(failed,from,at)>=.5f,"cut back through a closed step");
                from=at;
            }
            Require(from==far && map.Routes.OpenSegment(goal,far,Travel.Foot),"personal detour leaked into another route");

            var patient=squad.People[1];
            tail.Position=goal-Vector2.up*14;
            patient.Position=tail.Position+Vector2.right;
            patient.Health=Condition.Injured;
            tail.Assist(map,patient,null,tick);
            Advance(60);
            Require(patient.Helper==tail && patient.Aid>0 && tail.Duty==Duty.Assisting,
                "regroup interrupted aid");
        }
    }
}
