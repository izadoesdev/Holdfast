using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class RoadChecks
    {
        public static void Run()
        {
            ParkedOrders();
            ShortArrival();
            AssignedSupply();
            WreckClearance();
            WreckPivot();
            WreckPivot(rear:true);
            WreckPivot(rear:true,overlap:true);
            WreckPass(Role.IFV);
            WreckPass(Role.Hauler);
            WreckPass(null); // Scheduled delivery
            WreckPass(Role.Hauler,90);
            WreckPass(Role.IFV,45);
            WreckPass(null,-45);
            DistrictLane();
            InterruptedPass();
            BlockedReverse();
            Crossing(new Vector2(185.5f,40.5f),true);
            Crossing(new Vector2(70.5f,40.5f),false);
        }

        // Keep the lane closed until the driver pauses between retries.
        internal static int BlockTrip(Skirmish game,Person driver)
        {
            int tick=game.Ticks;
            driver.Headway=0;
            while (!driver.Stalled && tick<game.Ticks+460)
            {
                game.Map.Routes.NewTick();
                driver.Step(game.Map,++tick);
            }
            driver.Headway=1;
            if (!driver.Stalled || driver.Walking) throw new InvalidOperationException("No retry pause");
            return tick;
        }

        static void ParkedOrders()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
            var start=new Vector2(185.5f,40.5f);
            var goal=start+Vector2.right*30;
            var team=game.StageCheck(1,Role.Hauler,start);
            var driver=team.Leader;
            var truck=game.Groups[team.Id];
            driver.Facing=Vector2.right;
            if (!game.Move(truck,goal)) throw new InvalidOperationException("Move refused");
            for (int i=0;i<120 && !driver.Walking;i++) game.Tick();
            if (!driver.Walking) throw new InvalidOperationException("Truck never departed");
            int tick=BlockTrip(game,driver);
            game.Headquarters.Receive(new RollCall(team,tick),tick);
            game.UpdateCourse(truck);
            if (!truck.ActiveOrder || truck.Course.Count==0 || game.AvailableTruck(truck))
                throw new InvalidOperationException("A truck waiting to retry lost its route or became available");
            // The nearby bend is still needed while the inside corner is closed.
            var roads=game.Map.Routes;
            var here=truck.Position;
            var bend=here+Vector2.up*2;
            var corner=here+new Vector2(2,1);
            roads.Scenery(corner,.75f,Travel.Wheel,false);
            truck.Course.Clear();
            truck.Course.Add(bend);
            truck.Course.Add(bend+Vector2.right*4);
            truck.CourseRevision=roads.Revision;
            game.UpdateCourse(truck);
            if (truck.Course.Count!=2) throw new InvalidOperationException("Map cut a blocked corner");
            roads.Scenery(corner,.75f,Travel.Wheel,true);
            game.UpdateCourse(truck);
            if (truck.Course.Count!=1) throw new InvalidOperationException("Map held an open corner");
            truck.ClearCourse();
            var obstruction=truck.Feedback;
            if (truck.Reply!=OrderReply.HeldUp || truck.Activity!="Held up" || obstruction==team.Response)
                throw new InvalidOperationException("Missing temporary obstruction report");
            team.Reserve=0;
            var depot=new Site { Type=Works.Depot, Position=driver.Position, Ammo=100 };
            game.Sites.Add(depot);
            game.Distribute(game.Company);
            if (team.Reserve!=0) throw new InvalidOperationException("A blocked truck loaded before parking");
            driver.MakeWay(Vector2.right,tick+1);
            for (int i=0;i<360;i++)
            {
                game.Map.Routes.NewTick();
                driver.Step(game.Map,++tick);
            }
            game.Headquarters.Receive(new RollCall(team,tick),tick);
            game.UpdateCourse(truck);
            if (truck.Reply!=OrderReply.Acknowledged || truck.Feedback==obstruction || truck.Course.Count!=0)
                throw new InvalidOperationException("Old obstruction or route still reported after arrival");
            if (driver.Goal!=goal || (driver.Position-goal).sqrMagnitude>1 || !game.AvailableTruck(truck))
                throw new InvalidOperationException("Traffic diverted a retry or the truck stayed reserved after arrival");
            driver.MakeWay(Vector2.right,tick+1);
            driver.Step(game.Map,++tick);
            if (!driver.Walking) throw new InvalidOperationException("An idle truck could not clear a lane");
        }

        static void ShortArrival()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
            var start=new Vector2(185.5f,40.5f);
            var team=game.StageCheck(1,Role.Hauler,start);
            var truck=game.Groups[team.Id];
            var driver=team.Leader;
            driver.Facing=Vector2.right;
            var goal=start+Vector2.right*6;
            if (!game.Move(truck,goal)) throw new InvalidOperationException("Short drive refused");
            for (int i=0;i<120 && !driver.Walking;i++) game.Tick();
            int tick=game.Ticks;
            game.Headquarters.Receive(new RollCall(team,++tick),tick);
            if (!truck.EnRoute || truck.Reply!=OrderReply.Acknowledged)
                throw new InvalidOperationException("Short drive not acknowledged");
            var parked=game.StageCheck(1,Role.Hauler,goal+Vector2.right*4).Leader;
            driver.Driver.Behind=new RoadUser(parked,null) { At=parked.Position, Facing=Vector2.right };
            driver.Headway=0;
            for (int i=0;i<100 && driver.Walking;i++)
            {
                game.Map.Routes.NewTick();
                driver.Step(game.Map,++tick);
            }
            if (driver.Walking || !driver.Short) throw new InvalidOperationException("Truck failed to stop short of occupied destination");
            game.Headquarters.Receive(new RollCall(team,++tick),tick);
            if (truck.Reply!=OrderReply.Short || truck.EnRoute)
                throw new InvalidOperationException("Truck stopped short but still reported "+truck.Feedback);
        }

        static void AssignedSupply()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            var game=new Skirmish(layout);
            var center=new Vector2(185.5f,40.5f);
            var source=new Site { Type=Works.Depot, Name="Pickup", Position=center-Vector2.right*30 };
            var site=new Site { Type=Works.Depot, Name="Delivery", Position=center+Vector2.right*30 };
            game.Sites.Add(source);
            game.Sites.Add(site);
            var carrier=game.StageCheck(1,Role.Hauler,source.Position+Vector2.right*9);
            carrier.Reserve=0;
            var truck=game.Groups[carrier.Id];
            site.Target=carrier.Capacity+72;
            string error=game.AssignSupply(truck,source,site);
            if (error!=null) throw new InvalidOperationException(error);
            var line=game.SupplyFor(truck);
            void Advance(int ticks) { for (int i=0;i<ticks;i++) game.Tick(); }
            Advance(30);
            if (truck.AllowsDispatch || carrier.Leader.Walking || carrier.Reserve!=0 || site.Ammo!=0 ||
                line.Stage!=SupplyStage.Waiting || line.Why!="No spare stores nearby")
                throw new InvalidOperationException("Empty pickup produced cargo or made the truck available for dispatch");

            game.SetPriority(site,Urgency.Paused);
            int stock=source.Ammo=site.Goal+source.Goal;
            Advance(60);
            if (carrier.Leader.Walking || source.Ammo!=stock) throw new InvalidOperationException("Paused truck loaded");
            game.SetPriority(site,Urgency.Normal);
            game.Map.Routes.Scenery(site.Position,22,Travel.Wheel,false);
            Advance(200);
            if (!line.Blocked || carrier.Reserve!=carrier.Capacity || source.Ammo!=stock-carrier.Capacity || site.Ammo!=0)
                throw new InvalidOperationException("Blocked supply line lost its cargo");
            game.SetPriority(site,Urgency.Paused);
            game.Map.Routes.Scenery(site.Position,22,Travel.Wheel,true);
            Advance(160);
            if (carrier.Leader.Walking || line!=game.SupplyFor(truck) || carrier.Reserve!=carrier.Capacity ||
                site.Ammo!=0 || line.Stage!=SupplyStage.Waiting || line.WaitSite!=site ||
                line.Why!=$"Road paused to {site.Name}" || truck.AllowsDispatch)
                throw new InvalidOperationException("Road pause failed to keep the route and its load");
            game.SetPriority(site,Urgency.Normal);
            for (int t=0;t<1800 && site.Ammo<site.Goal;t++) game.Tick();
            Advance(60);
            if (site.Ammo!=site.Goal || line.Delivered!=site.Goal || carrier.Reserve!=0 ||
                source.Ammo+site.Ammo!=stock || carrier.Leader.Walking)
                throw new InvalidOperationException($"Supply shuttle {line.Status} at {carrier.Position} delivered {line.Delivered}/{site.Goal}");

            // Keep even the trailing riflemen outside both depots' personal issue range.
            // The truck has to reload and follow without replacing that order.
            var start=center+Vector2.up*28;
            var team=game.StageCheck(1,Role.Line,start);
            var group=SupplyChecks.EmptyGroup(game,team);
            error=game.AssignSupply(truck,source,target:group);
            if (error!=null) throw new InvalidOperationException(error);
            line=game.SupplyFor(truck);
            if (game.AssignSupply(truck,source,source)==null || line!=game.SupplyFor(truck))
                throw new InvalidOperationException("Rejected order replaced a working supply line");
            var goal=start+Vector2.up*20;
            if (!game.Move(group,goal)) throw new InvalidOperationException("Infantry move refused");
            bool AtHalt() => !team.Leader.TravelPending && Vector2.Distance(team.Position,goal)<3;
            for (int t=0;t<400 && !AtHalt();t++) game.Tick();
            if (!AtHalt() || line.Delivered!=0)
                throw new InvalidOperationException("Squad did not reach the halt ahead of its delivery");
            // Measure the shared reserve at the halt before members draw from it.
            team.Isolated=true;
            for (int t=0;t<1200 && team.Reserve<team.Capacity;t++) game.Tick();
            team.Isolated=false;
            if (line.Delivered!=team.Capacity || team.Reserve!=team.Capacity ||
                source.Ammo+site.Ammo+carrier.Reserve+team.Reserve!=stock || group.Destination!=goal ||
                Vector2.Distance(team.Position,carrier.Position)>15)
                throw new InvalidOperationException($"Supply attachment {line.Status} delivered {line.Delivered}/{team.Capacity}");
            if (!game.Move(truck,center+Vector2.right*25) || game.SupplyFor(truck)!=null)
                throw new InvalidOperationException("Manual move did not detach the truck");
            game.Distribute(game.Company);
            int personal=0;
            foreach (var member in team.People) personal+=member.Ammo;
            if (personal==0 || team.Reserve+personal!=line.Delivered)
                throw new InvalidOperationException("Riflemen did not draw their personal stores from the delivery");
            // Losing a pickup changes the next trip. Losing the destination ends the job.
            site.Target+=carrier.Capacity;
            if (game.AssignSupply(truck,source,site)!=null) throw new InvalidOperationException("Reassignment failed");
            line=game.SupplyFor(truck);
            source.Lost=true;
            source.Capture=1;
            for (int t=0;t<1200 && line.Source==source;t++) game.Tick();
            if (game.SupplyFor(truck)!=line || line.Source!=game.Sites[0] || line.Delivered==0)
                throw new InvalidOperationException("Truck lost its load or failed to switch pickup after a depot loss");
            game.SetPriority(site,Urgency.Paused);
            site.Lost=true;
            site.Capture=1;
            Advance(20);
            if (game.SupplyFor(truck)!=null || truck.Reserved) throw new InvalidOperationException("Lost destination kept its supply line");
        }

        enum Encounter { Committed, Approaching, Oncoming, Freight, Parked }

        public static void MixedTraffic()
        {
            string failures="";
            foreach (Encounter kind in Enum.GetValues(typeof(Encounter))) failures+=MixedLane(kind);
            if (failures.Length!=0) throw new InvalidOperationException(failures);
            BlockedFaces();
            LocalTrafficChecks.Run();
        }

        // A pivot by a wall can leave the walker just under a rear corner
        // with neither perpendicular exit open (seen in the long soak).
        static void BlockedFaces()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
            var at=new Vector2(185.5f,40.5f);
            var nav=game.Map.Routes;
            nav.Block(at+new Vector2(-3,0),.51f,Travel.Foot);
            nav.Block(at+new Vector2(-2,1),.51f,Travel.Foot);
            var driver=game.StageCheck(1,Role.Warden,at).Leader;
            var foot=game.StageCheck(1,Role.Line,at+Vector2.up*20).Leader;
            foot.Position=foot.Previous=at+new Vector2(-2.25f,.47f);
            if (!driver.Accept(game.Map,at+Vector2.right*12,1) || !foot.Accept(game.Map,at+Vector2.up*6,1))
                throw new InvalidOperationException("Blocked corner routes refused");
            for (int i=0;i<200 && (foot.Walking || driver.Walking);i++)
            {
                game.Tick();
                if ((foot.Position-foot.Previous).sqrMagnitude>.09f || !nav.OpenSegment(foot.Previous,foot.Position,Travel.Foot))
                    throw new InvalidOperationException("Walker jumped through the blocked corner");
                if (driver.Position!=at && driver.Driver.Contains(foot.Previous))
                    throw new InvalidOperationException("Driver moved before the walker cleared");
            }
            if ((driver.Position-driver.Goal).sqrMagnitude>.25f || (foot.Position-foot.Goal).sqrMagnitude>.25f)
                throw new InvalidOperationException($"Blocked corner: {driver.Position}, {foot.Position}");
        }

        static string MixedLane(Encounter kind)
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            var game=new Skirmish(layout);
            var center=new Vector2(185.5f,40.5f);
            var road=Vector2.right;
            var nav=game.Map.Routes;
            bool parked=kind==Encounter.Parked, crossing=kind is Encounter.Committed or Encounter.Approaching;
            if (kind==Encounter.Oncoming)
                for (int x=-18;x<=18;x++) nav.Block(center+new Vector2(x,1),.51f,Travel.Foot);
            SupplyRun run=null;
            Person car=null;
            var end=center+road*30;
            if (kind==Encounter.Freight)
            {
                var site=end+road*9.5f;
                run=new SupplyRun(game.Map,site,center+new Vector2(-33,12));
                game.Sites.Add(new Site { Name="Mixed lane",Type=Works.ForwardBase,Position=site,Run=run });
            }
            else
            {
                car=game.StageCheck(1,Role.AFV,parked ? center : center-road*30).Leader;
                if (!parked && !car.Accept(game.Map,end,1)) throw new InvalidOperationException("Lane refused");
            }
            Vector2 Motor() => run?.Position ?? car.Position;
            float lead=kind==Encounter.Approaching ? 12.5f : 14;
            while (game.Ticks<300 && Motor().x<center.x-lead) game.Tick();
            if (!parked && (Motor().x<center.x-lead || (run?.Speed ?? car.Velocity.magnitude)<5))
                throw new InvalidOperationException($"{kind}: failed rolling start at {Motor()}");

            // Introduce the walkers only once the driver is up to speed.
            // Keep the spare member well away from the lane in solo checks.
            var pair=game.StageCheck(1,Role.Sniper,center+Vector2.up*20).People;
            int count=kind==Encounter.Committed || parked ? 2 : 1;
            var goals=new Vector2[count];
            var direction=crossing ? Vector2.up : kind==Encounter.Oncoming ? -road : road;
            var start=kind switch {
                Encounter.Committed => new Vector2(0,-1.8f),
                Encounter.Approaching => new Vector2(0,-4.2f),
                Encounter.Oncoming => new Vector2(5,.12f),
                Encounter.Parked => new Vector2(-6,0),
                _ => Vector2.zero
            };
            for (int i=0;i<count;i++)
            {
                var p=pair[i];
                var row=(parked ? Vector2.up : road)*(i*(parked ? 1.1f : 2.6f));
                p.Position=p.Previous=center+start+row;
                p.Facing=direction;
                goals[i]=center+direction*(crossing ? 10 : 17)+row;
                if (!p.Accept(game.Map,goals[i],1))
                    throw new InvalidOperationException("Walk refused");
            }
            int stops=0,backsteps=0,wait=0,done=0,arrived=0;
            float lift=0,clearance=100,shoulder=0,entry=0,early=0,brake=0,front=100;
            for (int t=1;t<=500;t++)
            {
                var before=Motor();
                float speed=run?.Speed ?? car.Velocity.magnitude;
                game.Tick();
                var at=Motor();
                if (!parked && before.x<center.x+5)
                {
                    if (at.x-before.x<.01f) ++stops;
                    brake=Mathf.Max(brake,(speed-(run?.Speed ?? car.Velocity.magnitude))/Skirmish.Step);
                    if (lift==0 && brake>.1f) lift=center.x-before.x;
                }
                bool complete=true;
                for (int i=0;i<count;i++)
                {
                    var p=pair[i];
                    var step=p.Position-p.Previous;
                    if (!nav.OpenSegment(p.Previous,p.Position,Travel.Foot) || step.sqrMagnitude>.36f)
                        throw new InvalidOperationException($"{kind}: invalid step {p.Previous} -> {p.Position}");
                    var gap=p.Position-at;
                    if (Vector2.Dot(step,direction)<-.001f) ++backsteps;
                    if (gap.x>7) early=gap.y;
                    if (Mathf.Abs(gap.x)<4 && Mathf.Abs(gap.y)>Mathf.Abs(shoulder)) shoulder=gap.y;
                    if (crossing && entry==0 && gap.y>=-1.55f) entry=gap.x;
                    if (crossing && Mathf.Abs(gap.y)<=1.55f) front=Mathf.Min(front,gap.x);
                    if (crossing && gap.y<-1.55f && step.sqrMagnitude<.0001f && t>2) ++wait;
                    // Straight lane: signed margin outside the rectangular hull.
                    clearance=Mathf.Min(clearance,Mathf.Max(Mathf.Abs(gap.x)-(run!=null ? 4.2f : 2.9f),Mathf.Abs(gap.y)-1.45f));
                    complete &= !p.Walking && !p.Stalled && !p.Short && p.Goal==goals[i] && (p.Position-goals[i]).sqrMagnitude<.25f;
                }
                if (!complete) done=0;
                else if (done==0) done=t;
                if (arrived==0 && (parked || (run!=null ? run.Deliveries>0 :
                    !car.Walking && (car.Position-end).sqrMagnitude<.25f))) arrived=t;
                if (complete && arrived>0) break;
            }
            string detail=crossing ? $"entry {entry:F2}, front {front:F2}, waited {wait}" :
                $"shoulder {shoulder:F2} (at 7 m: {early:F2})";
            string report=$"Mixed {kind}: lift {lift:F2}, brake {brake:F1}, stopped {stops}, backsteps {backsteps}, "+
                $"gap {clearance:F2}, {detail}, foot {done}, motor {arrived}";
            Debug.Log(report);
            bool coordinated=kind switch {
                Encounter.Committed => lift>10 && brake<5 && front>4 && front<entry && wait==0,
                Encounter.Approaching => entry<-4.8f && wait>=5 && brake<.1f,
                Encounter.Oncoming => early<-1.5f && shoulder<-2,
                Encounter.Freight => Mathf.Abs(early)>1.5f && shoulder*early>0 && run.Deliveries==1,
                _ => true
            };
            if (!coordinated || clearance<.25f || stops!=0 || backsteps!=0 || done==0 || arrived==0)
                return report+"\n";
            return "";
        }

        static void WreckPivot(bool rear=false,bool overlap=false)
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
            var at=new Vector2(185.5f,40.5f);
            var driver=game.StageCheck(1,rear?Role.Tank:Role.IFV,at).Leader;
            driver.Facing=overlap ? new Vector2(.61f,.79f).normalized : rear ? new Vector2(.93f,-.36f).normalized : Vector2.right;
            var goal=at+(overlap ? new Vector2(1,24) : rear ? new Vector2(19,20) : Vector2.left*18);
            if (!driver.Accept(game.Map,goal,1)) throw new InvalidOperationException("Pivot route refused");
            // Room to stand, but not to pivot. Rear obstruction from the long battle.
            float gap=Routes.WreckSize(Role.IFV).x+Routes.WreckSize(Role.Hauler).y+.1f;
            var offset=overlap ? new Vector2(.67f,-5.55f) : rear ? new Vector2(-2.61f,-3.64f) : Vector2.right*gap;
            var wreck=game.StageCheck(1,rear && !overlap ? Role.Ambulance : Role.Hauler,at+offset).Leader;
            wreck.Facing=overlap ? new Vector2(-.47f,-.88f).normalized : rear ? new Vector2(.76f,-.65f).normalized : Vector2.up;
            wreck.Wound(false,game.Ticks);
            float Separation() => Routes.Gap(Routes.WreckSize(driver.Team.Role),driver.Facing,
                Routes.WreckSize(wreck.Team.Role),wreck.Facing,driver.Position-wreck.Position);
            float initial=Separation();
            if (overlap && initial>=0) throw new InvalidOperationException("Missing rear overhang at wreck formation");
            bool cleared=false;
            for (int t=0;t<20*20;t++)
            {
                var start=driver.Position;
                game.Tick();
                var shift=driver.Position-start;
                cleared|=rear ? Vector2.Dot(shift,driver.Facing)>.005f : Vector2.Dot(shift,driver.Facing)<-.005f;
                float separation=Separation();
                if (separation>0) overlap=false;
                if (shift.sqrMagnitude>.25f || (overlap ? separation<initial-.001f : separation<=0))
                    throw new InvalidOperationException("Pivot jumped or clipped the wreck");
                if (cleared && !driver.Walking && (driver.Position-goal).sqrMagnitude<.25f) return;
            }
            throw new InvalidOperationException($"Blocked {driver.Team.Role} pivot at {driver.Position}, cleared {cleared}");
        }

        static void WreckPass(Role? role,int angle=0)
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            var game=new Skirmish(layout);
            var at=new Vector2(185.5f,40.5f);
            var goal=at+Vector2.right*30;
            Person driver=null;
            SupplyRun run=null;
            if (role.HasValue)
            {
                driver=game.StageCheck(1,role.Value,at-Vector2.right*30).Leader;
                if (!driver.Accept(game.Map,goal,1)) throw new InvalidOperationException($"{role} lane refused");
            }
            else
            {
                var site=goal+Vector2.right*9.5f;
                run=new SupplyRun(game.Map,site,at+new Vector2(-33,12));
                game.Sites.Add(new Site { Name="Wreck lane",Type=Works.ForwardBase,Position=site,Run=run });
            }

            // The route is already in use when the truck is lost.
            string name=role?.ToString() ?? "Delivery";
            Vector2 Position() => run?.Position ?? driver.Position;
            while (game.Ticks<300 && Position().x<at.x-21) game.Tick();
            if (Position().x<at.x-21 || Mathf.Abs(Position().y-at.y)>1 || (run?.Speed ?? driver.Velocity.magnitude)<2)
                throw new InvalidOperationException($"{name} failed wreck approach at {Position()}");
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            var axis=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
            wreck.Facing=axis;
            wreck.Wound(false,game.Ticks);

            // Mesh dimensions in metres. Check the corners through the turn,
            // including the rear of the truck as it rejoins the lane.
            float width=role==Role.IFV ? 3.48f : 2.98f;
            float length=role==Role.IFV ? 7.14f : 8.54f;
            for (int t=0;t<30*20;t++)
            {
                var before=Position();
                game.Tick();
                var pos=Position();
                var facing=run?.Facing ?? driver.Facing;
                float yaw=Mathf.Atan2(facing.x,facing.y)*Mathf.Rad2Deg;
                if (wreck.WreckExpired(game.Ticks) || wreck.Position!=at || wreck.Facing!=axis)
                    throw new InvalidOperationException($"{name} lost its stationary wreck at tick {game.Ticks}");
                if ((pos-before).sqrMagnitude>1 || Footprint.Overlap(pos,yaw,width,length,at,90-angle,2.98f,8.54f,0))
                    throw new InvalidOperationException($"{name} crossed wreck at tick {game.Ticks}: {before} -> {pos}, facing {facing}");
                if (run!=null ? run.Deliveries==1 : !driver.Walking && (pos-goal).sqrMagnitude<.25f) return;
            }
            throw new InvalidOperationException($"{name} failed to finish beyond wreck at {Position()}");
        }

        // Same unmodified district and oblique lane as the replay. An
        // empty test map alone misses interactions with roadside objects.
        static void DistrictLane()
        {
            var layout=Vale.Load();
            var game=new Skirmish(layout);
            var forward=layout.Size.Mirror(layout.home)-layout.home;
            var axis=new Vector2(forward.y,-forward.x).normalized;
            var at=game.DetourSite(axis);
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            var truck=game.StageCheck(1,Role.Hauler,at-axis*25).Leader;
            var goal=at+axis*25;
            wreck.Facing=truck.Facing=axis;
            if (!truck.Accept(game.Map,goal,1)) throw new InvalidOperationException("District drive refused");
            for (int i=0;i<18*20;i++)
            {
                if (i==20) wreck.Wound(false,game.Ticks);
                game.Tick();
                if (Routes.Overlap(Role.Hauler,truck.Position,truck.Facing,Role.Hauler,wreck.Position,wreck.Facing))
                    throw new InvalidOperationException($"District lane collision at {at}");
            }
            if (truck.Walking || (truck.Position-goal).sqrMagnitude>=.25f || wreck.Position!=at)
                throw new InvalidOperationException($"District detour {at}: {truck.Trace(game.Map.Routes)}");
        }

        static void WreckClearance()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
            var at=new Vector2(185.5f,40.5f);
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            wreck.Wound(false,game.Ticks);
            while (game.Ticks<Person.WreckTicks-2) game.AdvancePoseClock();

            // Start in shallow contact. The last visible tick still separates
            // the hulls, but the first clear tick must not push the IFV back.
            var driver=game.StageCheck(1,Role.IFV,at-Vector2.right*5).Leader;
            var start=driver.Position;
            game.Tick();
            float push=start.x-driver.Position.x;
            if (push<=0 || push>.101f || wreck.Position!=at)
                throw new InvalidOperationException($"Wreck separation: push {push:F3} m, wreck at {wreck.Position}");
            var stopped=driver.Position;
            game.Tick();
            if (driver.Position!=stopped) throw new InvalidOperationException("Expired wreck still displaced a vehicle");
            var goal=at+Vector2.right*12;
            if (!driver.Accept(game.Map,goal,1)) throw new InvalidOperationException("Open lane refused");
            bool crossed=false;
            for (int t=0;t<300 && driver.Walking;t++)
            {
                game.Tick();
                crossed|=(driver.Position-at).sqrMagnitude<1;
            }
            if (!crossed || Vector2.Distance(driver.Position,goal)>.5f)
                throw new InvalidOperationException($"Vehicle blocked by expired wreck at {driver.Position}");
        }

        static void BlockedReverse()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var roads=new Battlefield(layout).Routes;
            var start=new Vector2(185.5f,40.5f);
            var driver=new SupplyRun(start).Driver;
            var other=new SupplyRun(start-Vector2.right*6).Driver;
            var road=new System.Collections.Generic.List<Vector2> { start+Vector2.right*.3f,start-Vector2.right*15 };
            other.Begin(start-Vector2.right*6,Vector2.up,false,start-Vector2.right*6,1);
            for (int tick=1;tick<=45;tick++)
            {
                driver.Begin(start,Vector2.right,true,RoadUser.LaneTarget(start,road,0),1);
                driver.Meet(other,roads,tick);
            }
            if (!driver.BlockedStop(other.At) || driver.BlockedStop(other.At+Vector2.up*10))
                throw new InvalidOperationException("Blocked approach confused with occupied destination");
            // A building leaves less than a turning radius ahead.
            roads.Block(start+Vector2.right*WheelSteer.TruckRadius,.8f,Travel.Wheel);
            var clear=driver.DetourStart(roads,other.At,false,WheelSteer.TruckRadius);
            if (driver.Behind!=other || clear.x<=start.x || !roads.Cruise(start,clear,Travel.Wheel))
                throw new InvalidOperationException($"Blocked reverse needs a clear pull-up away from the parked truck, got {clear}");
        }

        static void InterruptedPass()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var map=new Battlefield(layout);
            var center=new Vector2(185.5f,40.5f);
            var a=new Section(0,1,Role.AFV,"Relay",center-Vector2.right*6,-1,map,0).Leader;
            var b=new Section(1,1,Role.Hauler,"Freight",center+Vector2.right*6,-1,map,1).Leader;
            var relay=new RoadUser(a,null);
            var freight=new RoadUser(b,null);
            void Approach(int tick)
            {
                relay.Begin(a.Position,Vector2.right,a.Walking,a.RoadTarget,1);
                freight.Begin(b.Position,Vector2.left,b.Walking,b.RoadTarget,1);
                relay.Meet(freight,map.Routes,tick);
            }
            a.Accept(map,center+Vector2.right*20,1);
            b.Accept(map,center-Vector2.right*20,1);
            Approach(1);
            if (freight.YieldingTo!=relay) throw new InvalidOperationException("Missing initial pull-over");
            // A blocked truck replans without reaching its turn. Reinstating
            // the same shoulder leg each time would hold the relay indefinitely.
            for (int tick=2;tick<=81;tick++) Approach(tick);
            if (!relay.Waiting) throw new InvalidOperationException("Relay moved before the shoulder was clear");
            b.Accept(map,b.Goal,1);
            Approach(82);
            if (freight.YieldingTo!=null || relay.YieldingTo!=freight || freight.Pace!=0)
                throw new InvalidOperationException("Blocked pull-over renewed instead of exchanging priority");

            // Freight turns onto another road before crossing the relay's
            // shoulder. A momentary bend must not break the agreement.
            var away=center+Vector2.right*14+Vector2.up*14;
            void TurnOff(int tick,Vector2 heading)
            {
                relay.Begin(a.Position,Vector2.right,true,a.RoadTarget,1);
                freight.Begin(away,heading,true,away+heading*20,1);
                freight.Meet(relay,map.Routes,tick);
            }
            for (int t=83;t<=100;t++) TurnOff(t,Vector2.up);
            TurnOff(101,Vector2.left);
            for (int t=102;t<=121;t++) TurnOff(t,Vector2.up);
            if (relay.YieldingTo!=freight) throw new InvalidOperationException("Transient turn broke the pass");
            TurnOff(122,Vector2.up);
            if (relay.YieldingTo!=null || relay.Waiting || freight.Waiting)
                throw new InvalidOperationException("Driver still waiting after the other route diverged");
        }

        static void Crossing(Vector2 center,bool straight)
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            for (int i=0;i<layout.relays.Length;i++) layout.relays[i]=new Vector2(140,80+i*40);
            var game=new Skirmish(layout);
            // Force an oncoming truck to back out before it can pull aside.
            for (int x=-16;x<=16;x++)
            for (int side=-1;side<=1;side+=2)
                game.Map.Routes.Block(center+new Vector2(x,side*2),.51f,Travel.Wheel);
            SupplyRun Truck(int direction)
            {
                var site=center+Vector2.right*(direction*39.5f);
                var yard=center+new Vector2(-33*direction,12);
                var run=new SupplyRun(game.Map,site,yard);
                game.Sites.Add(new Site { Name="Road check",Type=Works.ForwardBase,Position=site,Run=run });
                return run;
            }
            var east=Truck(1);
            var west=Truck(-1);
            if (straight && !game.Map.Routes.OpenSegment(east.Position,west.Position,Travel.Wheel))
                throw new InvalidOperationException("Passage fixture blocked by terrain");
            float closest=float.MaxValue;
            string moment="";
            bool pulledOver=false;
            // Both trucks must clear the passage within the original 45 s.
            // Keep checking their bodies through the turn, reverse and unload.
            bool AtBay(SupplyRun run) => run.Deliveries>0 || run.Bay is Vector2 bay &&
                (run.State==Freight.Unloading || run.RoadTarget==bay && Vector2.Distance(run.Position,bay)<18);
            for (int t=0;t<65*20 && (east.Deliveries==0 || west.Deliveries==0);t++)
            {
                game.Tick();
                if (t==45*20-1 && (!AtBay(east) || !AtBay(west)))
                    throw new InvalidOperationException($"Passage still occupied: {east.Position}, {west.Position}");
                float d=Vector2.Distance(east.Position,west.Position);
                if (d<closest)
                {
                    closest=d;
                    moment=$"t={t}, {east.Position} -> {east.RoadTarget}, {west.Position} -> {west.RoadTarget}, yielding {east.Driver.YieldingTo!=null}/{west.Driver.YieldingTo!=null}";
                }
                pulledOver|=Mathf.Abs(west.Position.y-center.y)>4 || Mathf.Abs(east.Position.y-center.y)>4;
                // Compare the oriented bodies even when a barrier separates the lanes.
                float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                if (Footprint.Overlap(east.Position,Yaw(east.Facing),2.6f,8.4f,
                    west.Position,Yaw(west.Facing),2.6f,8.4f,.05f))
                    throw new InvalidOperationException($"Truck bodies intersect at tick {t}: {east.Position} {east.Facing} {east.State} {east.Driver.Pace} to {east.RoadTarget} backing {east.Backing}, {west.Position} {west.Facing} {west.State} {west.Driver.Pace} to {west.RoadTarget} backing {west.Backing}, yielding {east.Driver.YieldingTo!=null}/{west.Driver.YieldingTo!=null}");
                if (!game.Map.Routes.OpenSegment(east.Previous,east.Position,Travel.Wheel) ||
                    !game.Map.Routes.OpenSegment(west.Previous,west.Position,Travel.Wheel))
                    throw new InvalidOperationException("Truck crossed a passage wall");
            }
            if ((straight && (!pulledOver || closest<4.5f)) || east.Deliveries==0 || west.Deliveries==0)
                throw new InvalidOperationException($"Passage: gap {closest:F2}, east {east.Position} {east.State}, west {west.Position} {west.State}; {moment}");
            Debug.Log($"Road checks passed: both delivered, minimum gap {closest:F2} m");
        }
    }
}
