using System;
using System.IO;
using UnityEngine;

namespace Siltline.Editor
{
    public static class RosterChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static void DistrictOrders()
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns));
            var f=game.Company;
            f.Personnel=30;
            int budget=f.UnitCost(Role.Tank);
            f.Supplies=budget;
            foreach (var model in Profile.Orders)
            {
                bool excluded=model==Profile.Runner || Profile.Retired(model.Family) ||
                    model.Family is Role.AFV or Role.Badger or Role.Sokol or Role.Katyusha;
                if (excluded)
                {
                    uint before=game.LanFingerprint();
                    Require(!f.Offers(model) && game.Enqueue(model)!=null && game.LanFingerprint()==before,
                        "Restricted district order accepted or charged for "+model.Name);
                }
                else
                {
                    Require(game.Enqueue(model)==null && f.Queue[0].Stats==model &&
                        f.Supplies==budget-model.Cost && f.Personnel==30-model.Personnel,
                        "Missing or incorrectly priced district order "+model.Name);
                    game.CancelProduction(0);
                    Require(f.Supplies==budget && f.Personnel==30 && f.Reserved==0,"Incomplete refund "+model.Name);
                }
            }
        }

        static void CheckInfantry(Role role)
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=20;
            var stats=Profile.Roster[(int)role];
            int members=stats.Members;
            Require(stats.Human && stats.Personnel==members,"Incorrect profile: "+role);
            Require(game.Enqueue(role)==null && f.Queue[0].Source==f.Sites[0],"Wrong FOB: "+role);
            Require(f.Supplies==500-f.UnitCost(role) && f.Personnel==20-members && f.Reserved==1,"Incorrect debit: "+role);
            var units=game.Sections(f.Side);
            int start=units.Count;
            var order=f.Queue[0];
            order.Left=1;
            game.Tick();
            Require(f.Reserved==0 && f.Queue.Count==0 && units.Count==start+1 &&
                units[start].Role==role && units[start].People.Length==members,"Failed muster: "+role);
            foreach (var p in units[start].People)
                Require(p.Position==order.Start(p.Slot) && p.Position.y<8 && p.Facing==order.Front && p.Walking &&
                    p.Goal.y>p.Position.y,"Wrong entry: "+role);
        }

        static void FieldTeams(Vale map)
        {
            var line=Profile.Roster[(int)Role.Line];
            var radio=new RadioCatalog(Resources.Load<TextAsset>("Field/Voices/Lines").text);
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction));
                var f=game.Company;
                var truck=game.Groups[2];
                var watch=PostRoster.Empty;
                string previous=null;
                foreach (var (role,cost,range) in new[]{(Role.Engineer,160,Person.RifleRange),(Role.Scout,135,40f)})
                {
                    f.Personnel=3;
                    f.Supplies=cost-1;
                    Require(game.Enqueue(role)!=null && f.Queue.Count==0 && f.Supplies==cost-1 && f.Personnel==3,
                        $"{faction} accepted or charged an unfunded {role}");
                    ++f.Supplies;
                    Require(game.Deploy(f,role,out var team)==null && f.Personnel==0 && f.Supplies==0 &&
                        team.People.Length==3 && team.Role==role,$"{faction} failed to muster {role}");
                    Require(team.Call!=previous && radio.Signs.ContainsKey(team.Call) &&
                        team.Stats.SkinFor(faction)==line.SkinFor(faction) && FieldHud.Picture(team.Stats)==FieldHud.Picture(line),
                        $"{faction} missing or conflicting call sign, portrait or uniform for {role}");
                    previous=team.Call;
                    foreach (var p in team.People)
                    {
                        Require(p.MemberRole==role && p.Range==range && p.Ammo>0,"Wrong rifle kit for "+role);
                        p.Ammo=0;
                    }
                    team.Reserve=0;
                    f.Sites[0].Ammo=Skirmish.Load;
                    game.Distribute(f);
                    Require(Array.TrueForAll(team.People,p=>p.Ammo>0) && game.Board(game.Groups[team.Id],truck)==null,
                        $"{faction} could not resupply and board {role}");
                    watch=watch.With(role,true);
                }
                Require(game.SeatsReserved(truck)==6 && game.WatchError(watch)==null && watch.Seats==6,
                    $"{faction} lost a team in transport or outpost reservations");
            }
        }

        // Both forces use their own edge. Confirm that the order moves the
        // new section through the field without manual orders or teleporting.
        static void CheckArrival(Vale map,Role role)
        {
            var game=new Skirmish(map);
            var stats=Profile.Roster[(int)role];
            int ours=game.Company.Count, theirs=game.Rival.Count;
            foreach (var f in new[]{game.Company,game.Rival})
            {
                f.Supplies=f.UnitCost(role);
                f.Personnel=stats.Personnel;
                if (role==Role.AFV)
                    Require(game.OrderUnit(f,Role.Warden)!=null && f.Queue.Count==0,f.Faction+" ordered both light transports");
                Require(game.OrderUnit(f,role)==null,"Rejected edge arrival: "+role);
                f.Queue[0].Left=1;
            }
            game.Tick();
            Require(game.Company.Count==ours+1 && game.Rival.Count==theirs+1,"Blocked map entry: "+role);
            var south=game.Sections(1)[ours];
            var north=game.Sections(-1)[theirs];
            Require(south.Role==role && south.Position.y<8 && north.Role==role && north.Position.y>FieldSize.Standard.Height-8,
                "Reinforcement missed its map edge: "+role);
            float fromSouth=south.Position.y, fromNorth=north.Position.y;
            for (int i=0;i<4*Production.TicksPerSecond;i++)
            {
                var a=south.Position;
                var b=north.Position;
                game.Tick();
                Require((south.Position-a).magnitude<1 && (north.Position-b).magnitude<1,"Reinforcement jumped: "+role);
            }
            Require(south.Position.y>fromSouth+4 && north.Position.y<fromNorth-4,$"Reinforcement did not move into the map: {role} south {fromSouth} to {south.Position} facing {south.Leader.Facing} -> {south.Leader.RoadTarget}, north {fromNorth} to {north.Position} facing {north.Leader.Facing} -> {north.Leader.RoadTarget}");
        }

        static Skirmish FlatFixture(bool versus=false)
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:versus));
            game.Company.Supplies=1000;
            game.Company.Personnel=50;
            return game;
        }

        static void CheckExit()
        {
            var game=FlatFixture();
            var f=game.Company;
            var at=new Vector2(41,157);
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=at,End=at,Yaw=90 });
            game.SetBase(1);
            Require(game.Enqueue(Role.Hauler)==null && game.SetRally(at+new Vector2(-20,7)),"Exit fixture");
            var order=f.Queue[0];
            Require(order.Source==f.Sites[1] && order.Progress==0,"Forward FOB ignored");
            order.Left=order.DurationTicks/2;
            Require(order.Progress==.5f && game.TryExit(f,order,out var first) &&
                game.TryExit(f,order,out var second) && first==second,"Non-deterministic exit or progress");
            Require(order.Front==Vector2.left && (order.Start(0)-at).magnitude<12 && order.Start(0).x<at.x,
                "Forward exit does not follow yaw");
            var blockers=new Person[4];
            blockers[0]=game.StageCheck(1,Role.Hauler,order.Start(0)).Leader;
            Require(game.TryExit(f,order,out _) && order.Front!=Vector2.left,"Blocked face did not use an open side");
            for (int i=1;i<blockers.Length;i++)
                blockers[i]=game.StageCheck(1,Role.Hauler,Footprint.ToWorld(Vector2.left*8,at,i*90)).Leader;
            int count=f.Count;
            order.Left=1;
            game.Tick();
            Require(order.Progress==1 && order.BlockedSince>=0 && f.Count==count && f.Reserved==1,
                "Occupied door must hold completed order");
            for (int i=0;i<blockers.Length;i++)
                blockers[i].Position=blockers[i].Previous=at+new Vector2(i*8,24);
            for (int i=0;i<Production.TicksPerSecond;i++) game.Tick();
            Require(f.Count==count+1 && f.Queue.Count==0,"Cleared door did not release vehicle");
            var unit=game.Sections(1)[count];
            Require(unit.Position==order.Start(0) && unit.Leader.Walking && unit.Leader.Facing==Vector2.left &&
                unit.ExitRally==game.Rally && game.Groups[count].Issued==0,"Rally skipped exit leg");
            for (int i=0;i<240 && game.Groups[count].Issued==0;i++) game.Tick();
            Require(game.Groups[count].Issued==1 && game.Groups[count].Destination==game.Rally &&
                unit.Position.x<order.Start(0).x-5,"Vehicle did not drive clear before rally");
        }

        static Skirmish FreightExitFixture()
        {
            var game=FlatFixture();
            var f=game.Company;
            // Align the first gate with the supply road so the unloading truck occupies its exit.
            var at=f.Yard+new Vector2(60,-12);
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=f.Side,Start=at,End=at,Yaw=90 });
            game.SetBase(1);
            return game;
        }

        static void CheckFreightExit()
        {
            // Observe the clear exit and the first unload, then time both orders
            // to finish halfway through that unload without changing either clock.
            var preview=FreightExitFixture();
            var preferred=new Production { Source=preview.Company.Sites[1],Role=Role.Hauler };
            Require(preview.TryExit(preview.Company,preferred,out var leg),"No clear exit before freight arrived");
            var start=preferred.Start(0);
            var first=preferred.Source.Run;
            const int hz=Production.TicksPerSecond;
            for (int t=0;t<60*hz && first.State!=Freight.Unloading;t++) preview.Tick();
            Require(first.State==Freight.Unloading,"First delivery never reached the forward base");
            int dispatch=preview.Ticks+Mathf.RoundToInt(first.HandlingLeft*hz/2);

            foreach (bool onlyExit in new[]{false,true})
            {
                var game=FreightExitFixture();
                var f=game.Company;
                if (onlyExit)
                {
                    var side=new Production { Source=f.Sites[1],Role=Role.Hauler };
                    for (side.Gate=0;side.Gate<4;side.Gate++)
                        if (side.Gate!=preferred.Gate) game.Map.BlockSite(side.Start(0),1);
                }

                int enqueue=dispatch-Skirmish.Duration(Role.Hauler)*hz;
                for (int t=0;t<enqueue;t++) game.Tick();
                int before=f.Count;
                Require(game.Enqueue(Role.Hauler)==null && f.Queue[0].Source==f.Sites[1],"Forward truck order rejected");
                var order=f.Queue[0];
                var run=order.Source.Run;
                for (int t=0;t<order.DurationTicks;t++) game.Tick();
                const float clearance=2*Production.VehicleRadius;
                bool Clear(Role role,Vector2 at,Vector2 facing,Vector2 goal) =>
                    Battlefield.DistanceToLine(run.Position,at,goal)>=clearance &&
                    !Routes.Overlap(role,at,facing,Role.Hauler,run.Position,run.Facing);
                Require(run.State==Freight.Unloading && !Clear(preferred.Role,start,preferred.Front,start+leg),
                    $"Delivery missed gate {preferred.Gate} ({start} to {start+leg}) at tick {game.Ticks}: {run.State} at {run.Position}");
                if (onlyExit)
                {
                    Require(f.Count==before && f.Queue.Count==1 && f.Queue[0]==order && f.Reserved==1 &&
                        order.BlockedSince==game.Ticks,"Truck did not wait for its only exit");
                    for (int t=0;t<Production.RefundSeconds*hz && f.Queue.Count>0;t++) game.Tick();
                    Require(run.Deliveries==1 && order.Gate==preferred.Gate,"Only gate did not reopen after unloading");
                }
                else Require(order.Gate!=preferred.Gate,"Used the unloading bay instead of an open side");
                Require(f.Count==before+1 && f.Queue.Count==0 && f.Reserved==0,"Clear exit did not release the order");
                var truck=game.Sections(f.Side)[before];
                Require(truck.Position==order.Start(0) && Clear(truck.Role,truck.Position,truck.Leader.Facing,truck.Leader.Goal),
                    $"Truck dispatched into freight at gate {order.Gate}: {truck.Position} vs {run.Position}");
            }
        }

        static void CheckRollout()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=1000;
            f.Personnel=60;
            int initial=f.Count;
            Require(game.Enqueue(Role.Ambulance)==null && game.Enqueue(Role.Ambulance)==null &&
                game.Enqueue(Role.Hauler)==null && game.Enqueue(Role.Hauler,true)==null,"Service queue rejected");
            var order=f.Queue[0];
            int dispatch=order.DurationTicks+f.Queue[1].DurationTicks+f.Queue[2].DurationTicks;
            for (int i=0;i<dispatch+Production.RefundSeconds*Production.TicksPerSecond && f.Queue.Count>1;i++) game.Tick();
            Require(f.Count==initial+3 && f.Queue.Count==1 && f.Queue[0].Fleet,
                $"Blocked queue at {order.Source.Position} start {order.Start(0)}, {f.Count-initial}/3 vehicles released");
        }

        static void CheckQueue()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward!=null,"No forward FOB");
            f.Supplies=game.FleetPrice-1;
            f.Personnel=Production.ConvoyStaff-1;
            var shortLoad=game.CheckRecruit(f,Role.Hauler,true,null,out _);
            Require(shortLoad.Missing==MissingResource.Supplies && game.Enqueue(Role.Hauler,true)==shortLoad.Error &&
                f.Supplies==game.FleetPrice-1 && f.Queue.Count==0,"unfunded convoy was charged or hid its shortage");
            // Leave room and funds for one more truck so only queue capacity can refuse it.
            while (f.Slots<=f.Count+Production.QueueLimit)
                Require(game.Prebuild(Works.Bunkhouse)!=null,"No housing for queue capacity check");
            int budget=game.FleetPrice+f.UnitCost(Role.Line)+f.UnitCost(Role.Ambulance)+
                Production.QueueLimit*f.UnitCost(Role.Hauler);
            f.Supplies=budget;
            var convoy=game.CheckRecruit(f,Role.Hauler,true,null,out var bill);
            Require(convoy.Missing==MissingResource.Personnel && convoy.Error==OrderCheck.Cost(f,bill.cost,bill.staff).Error,
                "Convoy did not account for available personnel");
            f.Personnel=100;
            Require(game.Enqueue(Role.Hauler)==null,"No main order");
            game.SetBase(1);
            Require(game.Enqueue(Role.Line)==null,"No forward order");
            game.SetBase(0);
            Require(game.Enqueue(Role.Ambulance)==null,"No main follower");
            game.SetBase(1);
            Require(game.Enqueue(Role.Hauler,true)==null,"Convoy rejected from forward selection");
            game.SetBase(0);
            Require(game.Enqueue(Role.Hauler)==null,"Interleaved queue fixture");
            var q=f.Queue;
            var line=q[1];
            var fleet=q[3];
            var last=q[4];
            Require(line.Source==forward && fleet.Source==f.Sites[0] && last.Source==fleet.Source,
                "Selection moved an existing order or convoy left the main FOB");
            int original=q.Count;
            for (int i=f.QueueDepth(f.Depot);i<Production.QueueLimit;i++)
                Require(game.Enqueue(Role.Hauler)==null,"FOB refused an open queue slot");
            var error=game.RecruitError(Role.Hauler);
            Require(error!=null && game.Enqueue(Role.Hauler)==error && q.Count==Production.QueueLimit+1 &&
                f.Reserved==Production.QueueLimit,"Full FOB accepted an order or charged a unit slot for the convoy");
            Require(game.FieldTruckQuote(out var full)==error && full.source==f.Depot && full.waiting &&
                full.cost==f.UnitCost(Role.Hauler) && full.staff==Profile.Roster[(int)Role.Hauler].Personnel,
                "Full queue hid the supply truck quote");
            for (int i=q.Count-1;i>=original;i--) game.CancelProduction(i);
            game.CancelProduction(2);
            Require(fleet.Waiting && last.Waiting && f.Reserved==3,"Middle cancellation promoted a follower");
            game.CancelProduction(0);
            Require(q.Count==3 && q[0]==line && q[1]==fleet && q[2]==last &&
                !line.Waiting && !fleet.Waiting && last.Waiting && f.Reserved==2,
                "Head cancellation did not immediately promote the next FOB order");
            Require(f.Supplies==budget-line.Cost-fleet.Cost-last.Cost && f.Personnel==100-line.Staff-fleet.Staff-last.Staff,
                "Cancellation did not restore the original debits");

            int parallel=line.Left;
            f.Sites[0].Lost=true;
            game.Tick();
            Require(q.Count==1 && q[0]==line && line.Left==parallel-1 && f.Reserved==1 && f.Inbound.Fleet==1 &&
                f.Supplies==budget-line.Cost && f.Personnel==100-line.Staff,
                "Main FOB loss did not refund both field and convoy orders or interrupted the other FOB");
            f.Sites[0].Lost=false;
            game.SetBase(0);
            Require(game.Enqueue(Role.Hauler)==null && game.Enqueue(Role.Ambulance)==null && q[2].Waiting,
                "Missing follower after retake");
            last=q[1];
            var next=q[2];
            int duration=next.Left;
            Require(game.TryExit(f,last,out _),"No route into the yard after retake");
            last.Left=1;
            game.Tick();
            Require(q.Count==2 && q[1]==next && !next.Waiting && next.Left==duration && f.Reserved==2,
                "Completion did not immediately promote exactly one follower");
            game.Tick();
            Require(next.Left==duration-1 && line.Left==parallel-3,"Parallel production lost a tick");
        }

        static void CheckDispatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=2*f.UnitCost(Role.Mortar);
            f.Personnel=30;
            Require(game.Enqueue(Role.Mortar)==null,"Dispatch fixture");
            game.Tick();
            var first=f.Queue[0];
            int elapsed=first.Left;
            Require(game.Enqueue(Role.Mortar)==null,"Dispatch order rejected");
            var second=f.Queue[1];
            Require(first.Left==elapsed && first.DurationTicks==elapsed+1 &&
                second.Waiting && second.Left==first.DurationTicks &&
                second.Seconds==Skirmish.Duration(Role.Mortar),"Queued dispatch changed the active or waiting clock");
            game.CancelProduction(0);
            game.Tick();
            Require(!second.Waiting && second.Left==second.DurationTicks-1 && second.Progress>0 && second.Progress<.01f,
                "Dispatch clock lost progress after cancellation");
        }

        static void CheckDrone()
        {
            var game=new Skirmish(Vale.Load());
            var team=game.StageCheck(1,Role.Drone,game.Map.Layout.home+Vector2.right*25);
            var group=game.Groups[team.Id];
            float height=VehicleLibrary.DroneReleaseHeight;
            void CheckTransfer(bool rising)
            {
                Require(game.DronePose(group,1,out var pose),"Drone vanished during transfer");
                float next=pose.y-game.Map.Elevation(pose.Ground());
                float rise=rising ? next-height : height-next;
                Require(rise>=-.001f && rise<=6*Skirmish.Step+.001f,"Drone reversed or jumped vertically");
                height=next;
            }
            game.Tick();
            Require(group.Activity=="Launching" && !group.Scouting,"Scouted before takeoff");
            float firstTurns=team.RotorTurns-team.PreviousRotorTurns;
            for (int i=1;i<80;i++)
            {
                CheckTransfer(true);
                game.Tick();
            }
            float cruiseTurns=team.RotorTurns-team.PreviousRotorTurns;
            Require(group.Activity=="Scouting" && Mathf.Abs(height-VehicleLibrary.DroneHeight)<.001f,
                "Idle team did not reach the survey height");
            Require(firstTurns>0 && firstTurns<cruiseTurns && cruiseTurns>1,"Rotors did not spin up");
            var corner=new Vector2(2,2);
            var previous=game.DroneLoop(corner,0);
            for (int i=1;i<=64;i++)
            {
                var at=game.DroneLoop(corner,i*Mathf.PI/32);
                Require(FieldSize.Standard.Inside(at) && (at-previous).sqrMagnitude>1,"Drone stuck on board edge");
                previous=at;
            }
            var visitor=game.StageCheck(-1,Role.Medic,team.DronePoint);
            game.Tick(); // Include the new group in this tick's spatial index.
            Require(game.DronePose(group,1,out var start),"Missing airborne pose");
            Require(game.DroneSees(team,visitor.Leader),"Drone missed an open contact");
            Require(game.DroneContact(team,visitor.Leader.Key) && !game.DroneContact(team,team.Leader.Key) &&
                !game.DroneContact(team,-1),"Drone contact highlights do not match the current view");
            var desk=game.Headquarters;
            var radio=new Radio(desk,team.Position);
            radio.Advance(game.Ticks);
            game.Sweep(team,radio);
            game.Sweep(team,radio);
            Require(!team.LastDroneReport.HasValue,"Drone showed an undelivered report");
            Require(radio.Backlog>0,"No contact queued for the test sweep");
            Require(radio.Backlog==desk.PendingDroneReports.Count,
                "Overlapping sweeps queued duplicate map markers");
            radio.Advance(game.Ticks+100);
            Require(desk.PendingDroneReports.Count==0 && team.LastDroneReport is Sighting last &&
                desk.Contacts.TryGetValue(last.Key,out var seen) && seen.At==last.At,"Map reports never arrived");
            var report=team.LastDroneReport.Value;
            foreach(var member in visitor.People) member.Position=new Vector2(320,256);
            Require(!game.DroneContact(team,report.Key) && team.LastDroneReport.Value.Position==report.Position,
                "A contact left view but the marker followed it");
            Require(game.Map.Routes.Nearest(team.Position+Vector2.right*24,Travel.Foot,out var goal,12) &&
                game.Move(group,goal),"Drone team refused movement");
            game.Tick();
            Require(group.FlightState==DroneState.Recalling && game.DronePose(group,0,out var previousPose) &&
                (previousPose-start).sqrMagnitude<.001f,"Recall jumped between frames");
            Require(!group.Scouting && !game.DroneSees(team,visitor.Leader),"Drone kept scouting after recall");
            bool moved=false, landed=false;
            for (int i=0;i<600 && !group.Scouting;i++)
            {
                if (group.FlightState==DroneState.Recalling) CheckTransfer(false);
                game.Tick();
                if (team.Flight==0 && team.PreviousFlight>0)
                    landed=Mathf.Abs(height-VehicleLibrary.DroneReleaseHeight)<.05f && !game.DronePose(group,1,out _) &&
                        team.RotorTurns-team.PreviousRotorTurns<cruiseTurns;
                moved |= team.Leader.Walking;
            }
            Require(landed && moved && group.Scouting,"Team failed to land, move and resume scouting");

            var first=CheckDroneRange();
            var second=CheckDroneRange();
            Require(first.Key==second.Key && first.Position.Equals(second.Position) && first.At==second.At,
                "Identical drone sweeps reported different contacts");
        }

        static Sighting CheckDroneRange()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Drone,(game.Company.Yard+game.Rival.Yard)*.5f);
            for (int i=0;i<80;i++) game.Tick();
            game.AdvancePoseClock(); // Refresh the spatial index without moving the drone.
            var point=team.DronePoint;
            Require(Vector2.Dot(team.DroneLean,team.Position-point)>0,"Drone banked away from its orbit");
            float reach=VehicleLibrary.DroneRadius-.5f;
            Require(reach>96,"Drone edge still inside the old scouting radius");
            var people=game.StageCheck(-1,Role.Medic,point).People;
            var edge=people[0];
            var outside=people[1];
            var hidden=people[2];
            // Sample away from the operator so ground sight cannot mask the edge of the orbit.
            var outward=point.y>=team.Position.y ? Vector2.up : Vector2.down;
            var flank=point.x>=team.Position.x ? Vector2.right : Vector2.left;
            edge.Position=point+outward*reach;
            outside.Position=point+outward*(VehicleLibrary.DroneRadius+.5f);
            hidden.Position=point+flank*reach;
            foreach (var p in people)
                Require(game.Map.Routes.Free(p.Position,Travel.Foot),"Drone range fixture needs open ground");

            // A new cloud has no drift or spread. Sample the same point as the contact.
            bool FogSees(Person p) => game.VisibleSmoke(new SmokeCloud(
                p.Position.World(game.Map.Elevation(p.Position)+p.Team.Stats.Eye),game.Ticks,-1,game.Ticks));
            Require(game.DroneSees(team,edge) && !game.DroneSees(team,outside),"Wrong drone sight radius");
            Require(FogSees(edge) && !FogSees(outside),"Smoke visibility missed the drone boundary");
            Require(game.DroneSees(team,hidden) && FogSees(hidden),"Blocked contact was never in view");
            game.Map.BlockSite(hidden.Position-flank*8,3);
            Require(!game.DroneSees(team,hidden) && !FogSees(hidden),$"Drone saw through cover at range {point} to {hidden.Position}, sight {game.DroneSees(team,hidden)}, fog {FogSees(hidden)}");

            var desk=game.Headquarters;
            var radio=new Radio(desk,team.Position);
            radio.Advance(game.Ticks);
            game.Sweep(team,radio);
            game.Sweep(team,radio);
            radio.Advance(game.Ticks+1);
            Require(radio.Backlog==1 && desk.PendingDroneReports.Count==1 && desk.PendingDroneReports.Contains(edge.Key),
                "Sweep should report only the open contact inside the edge");
            Require(desk.Contacts.Count==0 && !team.LastDroneReport.HasValue,"Long-range report skipped the radio");
            radio.Advance(game.Ticks+100);
            Require(desk.Contacts.TryGetValue(edge.Key,out var report) && desk.Contacts.Count==1 &&
                report.Position==edge.Position && report.At==game.Ticks,"Wrong long-range report delivered");
            return report;
        }

        static void CheckActivity()
        {
            var crew=new Group(0,"Crew",Role.Line,-1,1) {
                People=new PersonReport[1], Present=1, ReportedAt=20
            };
            Require(crew.DescribeActivity(out var detail)=="Idle" && detail==Group.ActivityDetail.Idle,
                "Ready team has no idle activity");
            crew.Issued++;
            crew.ApplyOrder(new OrderDetails {
                Kind=Intent.Move, Purpose=MovePurpose.Direct, Task="Relocate", Place="A1"
            },Vector2.one);
            Require(crew.Activity=="Sent to A1","Move summary depended on its label");

            var vale=Vale.Load();
            var game=new Skirmish(vale);
            var group=game.Groups[0];
            var root=new GameObject("Roster task check",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                var field=root.AddComponent<FieldGame>();
                var match=typeof(FieldGame).GetProperty(nameof(FieldGame.Game));
                match.SetValue(field,game);
                var hud=root.AddComponent<FieldHud>();
                hud.BindSupplyCheck(field);
                var caption=new FieldHud.WrappedLine();
                var description=Profile.Roster[(int)Role.Ambulance].Description;
                var wide=caption.Fit(hud,description,402);
                var narrow=caption.Fit(hud,description,240);
                Require(wide.second==null && narrow.second!=null && narrow.first+" "+narrow.second==description &&
                    caption.Fit(hud,description,402)==wide,"Resizing lost words or kept a stale line break");
                // The truck adds its cargo count. Both lines fit at full size only at the right space.
                var truck=Profile.Roster[(int)Role.Hauler].Description;
                var split=caption.Fit(hud,truck,240);
                Require(split.second!=null && split.first+" "+split.second==truck &&
                    caption.Fit(hud,split.first,240).second==null && caption.Fit(hud,split.second,240).second==null,
                    "Truck description dropped words or shrank a line unnecessarily");
                string ReadLine(bool waiting)
                {
                    var line=hud.TaskLine(group,1000f,out bool attention);
                    Require(attention==waiting,$"Wrong attention state for {line}");
                    return line;
                }
                void AwaitReply()
                {
                    for (int i=0;i<5*Production.TicksPerSecond && group.Pending;i++) game.Tick();
                    Require(!group.Pending,"Crew did not reply to "+group.Task);
                }

                Require(!group.ActiveOrder && ReadLine(false)==group.Activity,"Idle crew showed an order");
                var goal=new Vector2(91,108);
                Require(game.Move(group,goal) && group.Pending,"Move did not await a reply");
                string pending=ReadLine(true);
                Require(pending.Contains("Awaiting reply") && pending.Contains(group.Activity),
                    "Pending move lost its status or destination: "+pending);
                AwaitReply();
                Require(group.Reply==OrderReply.Acknowledged && group.ActiveOrder && ReadLine(false)==group.Activity,
                    "Acknowledged move did not return to the reported activity");

                int issued=group.Issued;
                game.Company.Supplies=Skirmish.Price(Works.Bunkhouse);
                game.Company.Personnel=Blueprint.Of(Works.Bunkhouse).Staff;
                var plot=game.FindSite(game.Company,Works.Bunkhouse,game.Company.Yard,0,18);
                Require(plot.HasValue && game.Commission(Works.Bunkhouse,plot.Value,plot.Value,group)==null &&
                    !group.Pending && group.ActiveOrder && group.Issued==issued,"Construction replaced a move");
                game.Cancel(game.WorksInProgress[0]);
                Require(group.ActiveOrder && group.Issued==issued && ReadLine(false)==group.Activity,
                    "Cancellation interrupted the previous order");
                CheckOrderDrawer(game,hud);
                CheckTrenchReports(game,hud);

                var district=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.FreeTowns));
                match.SetValue(field,district);
                var team=Profile.Roster[(int)Role.AntiArmor];
                var guard=hud.MemberJob(team.Member(1));
                var volunteer=hud.MemberJob(team.Member(2));
                foreach (var side in new[]{1,-1,1})
                {
                    district.Viewer=side;
                    string first=hud.MemberJob(team.Member(1)),second=hud.MemberJob(team.Member(2));
                    string offer=hud.UnitDescription(team);
                    Require(first!=second && offer.Contains(first,StringComparison.OrdinalIgnoreCase) &&
                        offer.Contains(second,StringComparison.OrdinalIgnoreCase) &&
                        (first==guard)==district.Own.FreeTowns && (second==volunteer)==district.Own.FreeTowns,
                        "Mixed squad offer and individual roles disagreed after changing seats");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckTrenchReports(Skirmish game,FieldHud hud)
        {
            var team=game.StageCheck(1,Role.Sniper,game.Map.Yard);
            var group=game.Groups[team.Id];
            var guide=team.Leader;
            var mate=team.People[1];
            team.Destination=guide.MarchGoal=guide.Position;
            int arrivals=0;
            game.Headquarters.Net.Sent+=call=>{ if (call.Unit==team.Id && call.Say==Say.InPosition) ++arrivals; };
            void Assign(int order,params Vector2[] posts)
            {
                team.LastReceived=team.LastOrder=team.MarchOrder=team.TrenchOrder=order;
                guide.LastOrder=group.Issued=order;
                mate.MarchGoal=posts.Length>1 ? posts[1] : default;
                team.Accepted=new OrderDetails { Kind=Intent.Move, TrenchPosts=posts };
            }
            void Report(int tick,bool refresh=true)
            {
                if (refresh) team.LocalReports[1]=new PersonReport(mate,tick-1);
                game.Headquarters.Receive(new RollCall(team,tick),tick);
            }
            string Line() => hud.TaskLine(group,float.PositiveInfinity,out _);

            // The guide's acknowledgement still includes the old post of a resting partner.
            int start=game.Ticks+1;
            Assign(1,guide.Position,mate.Position);
            mate.LastOrder=1;
            mate.InTrench=true;
            mate.Duty=Duty.Resting;
            team.LocalReports[1]=new PersonReport(mate,start);
            Assign(2,guide.Position,mate.Position+Vector2.right*3);
            guide.Duty=Duty.Moving;
            Report(start+1,false);
            guide.Duty=Duty.Waiting;
            guide.InTrench=true;
            Report(start+100,false);
            Require(arrivals==0 && group.Reports[1].PostOrder==1 && group.Trench.pending &&
                group.Trench.unassigned==0 && group.Trench.posted==1 && Line().Contains("1/2"),
                "Old post completed a new trench order");

            mate.LastOrder=team.LastOrder;
            mate.Goal=mate.MarchGoal;
            guide.SetVigil(Vigil.Watching,start+119);
            Report(start+120);
            Require(!group.Trench.pending && group.Trench.unassigned==0 && group.Trench.posted==1 &&
                group.Activity=="Taking trench positions","Rest counted as arrival or a missing post");
            Require(Line().Contains("1/2") && Line().Contains("1 on watch") && arrivals==0,
                "Early watch lost the arrival count or completed the order");
            guide.SetVigil(Vigil.Resting,start+121);
            mate.Duty=Duty.Moving;
            mate.InTrench=false;
            Report(start+140);
            mate.Position=mate.Goal-Vector2.right*.25f;
            mate.InTrench=true;
            mate.Duty=Duty.Waiting;
            mate.Stalled=true;
            Report(start+150);
            Require(arrivals==0 && group.EnRoute && group.Trench.posted==1 &&
                Line().Contains("1/2") && Line().Contains("Held up"),
                "A blocked last step counted as arrival");
            mate.Stalled=false;
            mate.Position=mate.Goal;
            mate.SetVigil(Vigil.Watching,start+150);
            Require(group.EnRoute && group.Trench.posted==1,"Arrival bypassed the radio");
            Report(start+160);
            Report(start+240);
            Require(arrivals==1 && group.Activity=="Holding trench" && group.Trench.watch==1 && Line().Contains("2/2"),
                "Arrival, watch and radio report disagreed");

            // A member absent from the dispatch roster comes back without a place.
            guide.Duty=Duty.Moving;
            team.Destination=guide.Goal=guide.MarchGoal=guide.Position+Vector2.right*3;
            Assign(3,guide.MarchGoal);
            mate.LastOrder=3;
            Report(start+260);
            Require(group.Trench.posted==0 && Line().Contains("1 unassigned"),
                "Walker with an assigned post counted as unassigned");
            guide.Position=guide.Goal;
            guide.Duty=Duty.Waiting;
            guide.SetVigil(Vigil.Alert,start+300);
            Report(start+301);
            Require(group.Trench.unassigned==1 && Line().Contains("Alert") && arrivals==1,
                "A missing post hid the trench alert");
            guide.SetVigil(Vigil.Resting,start+339);
            Report(start+340);
            Require(group.Trench.posted==1 && group.Trench.unassigned==1 && group.Activity=="Trench post needed" &&
                Line().Contains("1/2") && Line().Contains("1 unassigned") && arrivals==1,
                "Returning member was counted at an unassigned post");
        }

        static void CheckOrderDrawer(Skirmish game,FieldHud hud)
        {
            var f=game.Company;
            var plan=Blueprint.Of(Works.Clinic);
            var house=game.Map.Structures.Find(b=>b.CanAdapt && b.AcceptsWork(plan.Type));
            game.StageCheck(1,Role.Line,house.Door);
            f.Supplies=plan.ConversionCost;
            f.Personnel=0;
            Require(hud.BuildQuote(plan).conversion is { Missing:MissingResource.Personnel } && game.AdaptError(house,plan.Type)!=null,
                "Offered conversion without staff");
            f.Personnel=1;
            Require(hud.BuildQuote(plan) is ({ Shortage:true },{ Success:true }) && game.Adapt(house,plan.Type)==null &&
                f.Personnel==0 && f.Supplies==0 && hud.BuildQuote(plan).conversion is { Missing:MissingResource.Supplies },
                "Conversion quote did not follow the actual debit");
            game.Cancel(f.Works[0]);
            Require(hud.BuildQuote(plan) is ({ Shortage:true },{ Success:true }),"Refund did not restore the cheaper option");
            f.Supplies=plan.Cost;
            Require(hud.BuildQuote(plan) is ({ Missing:MissingResource.Personnel },{ Success:true }),
                "A delivery hid the remaining staffing difference between a new build and conversion");
            f.Personnel=plan.Staff;
            Require(hud.BuildQuote(plan) is ({ Success:true },{ Success:true }),"Full construction did not recover");

            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward!=null,"No room for a second base");
            var lanes=new Rect(12,594,312,72);
            int rows=FieldHud.ProductionRow.Count(lanes,f,out _);
            var target=new FieldHud.ProductionRow(lanes,rows,1).Cancel;
            f.Sites[0].Lost=true;
            int afterLoss=FieldHud.ProductionRow.Count(lanes,f,out bool showLost);
            Require(showLost && afterLoss>game.Bases && new FieldHud.ProductionRow(lanes,afterLoss,1).Cancel==target,
                "Losing the main base displaced the forward base's refund");
            f.Sites[0].Lost=false;
            f.Supplies=1000;
            f.Personnel=30;
            Require(game.Enqueue(Role.Hauler)==null,"Missing home truck");
            game.SetBase(f.Sites.IndexOf(forward));
            Require(game.Enqueue(Role.Hauler)==null && game.Enqueue(Role.Hauler,true)==null,"Missing parallel trucks");
            int truck=(int)Role.Hauler;
            hud.ReadProduction();
            Require(hud.RefundFor(truck,false)==f.Queue[1].Ticket && hud.RefundFor(truck,true)==f.Queue[2].Ticket,
                "Recruit card confused the latest truck with the convoy");
            hud.Station=f.Sites[0];
            hud.ReadProduction();
            Require(hud.RefundFor(truck,false)==f.Queue[0].Ticket,"Station refund crossed bases");
            hud.Station=forward;
            hud.ReadProduction();
            Require(hud.RefundFor(truck,true)==0 && hud.RefundFor(truck,false)==f.Queue[1].Ticket,
                "Forward station exposed a main-base refund");
            hud.Station=null;
            hud.ReadProduction();
            var paid=f.Queue[1];
            f.Supplies=paid.Cost-1;
            var quote=hud.RecruitQuote(paid.Stats);
            Require(quote.source==forward && quote.depth==1 && quote.result.Missing==MissingResource.Supplies,
                "An existing truck hid the shortage for the next order");
            f.Supplies=paid.Cost;
            var funded=hud.RecruitQuote(paid.Stats);
            Require(funded.result.Success && funded.price==paid.Cost && hud.RefundFor(truck,false)==paid.Ticket,
                "Funding the next order changed the previous refund ticket or price");
            float before=f.Supplies;
            game.CancelProduction(f.Queue.IndexOf(paid));
            Require(f.Supplies==before+quote.price && hud.RecruitQuote(paid.Stats).depth==0,
                "Refund changed the paid price or counted another base's orders");

            f.Supplies=500;
            var clinic=game.Prebuild(Works.Clinic);
            Require(clinic!=null && game.Enqueue(Role.Medic)==null,"Could not order independent medics");
            var manual=f.Queue[^1];
            Require(game.SetMedbayRequest(clinic,true)==null && game.Medbay(clinic).Order!=null,
                "Medbay did not order its own team");
            hud.ReadProduction();
            Require(hud.RefundFor((int)Role.Medic,false)==manual.Ticket,"Medic card would end a medbay request");
            game.CancelProduction(f.Queue.IndexOf(manual));
            hud.ReadProduction();
            Require(hud.RefundFor((int)Role.Medic,false)==0 && game.Medbay(clinic).Order!=null,
                "Medic card retained a refund for automatic staffing");
        }

        static void CheckCrewOrders()
        {
            var game=FlatFixture(versus:true);
            var f=game.Rival;
            var desk=game.Desk(f.Side);
            foreach (var g in desk.Units)
                if (g.Stats.Human) game.Stop(g);
            var spot=game.FindSite(f,Works.Bunker,f.Yard,0);
            Require(spot.HasValue,"No space for a crew assignment");
            var drone=game.StageCheck(f.Side,Role.Drone,spot.Value+Vector2.left*12);
            var patrol=desk.Units[drone.Id];
            for (int i=0;i<4*Production.TicksPerSecond && !patrol.Scouting;i++) game.Tick();
            var team=game.StageCheck(f.Side,Role.Mortar,spot.Value+Vector2.right*12);
            var group=desk.Units[team.Id];

            // StageCheck suppresses Thorn's routine reports. Hold back the
            // release so headquarters still sees two teams on duty.
            game.AdvancePoseClock();
            team.Mission=new FireMission();
            desk.Receive(new RollCall(team,game.Ticks),game.Ticks);
            desk.Receive(new RollCall(drone,game.Ticks),game.Ticks);
            team.Mission=null;
            var free=new RollCall(team,game.Ticks+1);
            Require(patrol.Scouting && group.OnMission && !patrol.ActiveOrder && !group.ActiveOrder,
                "Expected two stationary teams on duty");
            game.Complete(new Assignment { Side=f.Side, Type=Works.Bunker, Start=spot.Value, End=spot.Value });
            var bunker=game.Structures[^1];
            game.Tick();
            Require(game.NeedsCrew(bunker) && group.Issued==0 && patrol.Scouting && patrol.Issued==0,
                "Staffing interrupted a duty or anticipated the release report");

            // The reverse can happen too. A new mission starts before its report.
            desk.Receive(free,game.Ticks);
            var point=team.Position+Vector2.left*100;
            team.PendingAssignment=point;
            game.Tick();
            Require(!group.OnMission && group.Issued==0,"Staffing interrupted a pending assignment");
            team.PendingAssignment=null;
            team.Mission=new FireMission { Target=point };
            game.Tick();
            Require(team.Mission!=null && group.Issued==0,
                "Staffing interrupted an unreported mission");
            team.Mission=null;
            game.Tick();
            Require(group.Target==bunker.Id && patrol.Issued==0,"Thorn did not send the newly available team");
            Require(game.Garrison(patrol,bunker) && group.Task==patrol.Task,
                "Thorn's crew order disagreed with a direct player assignment");
        }

        static void CheckReports(Skirmish game)
        {
            var team=game.Teams(1)[0];
            var point=new Person("Point",team,game.Map.Yard,0,0) { Duty=Duty.Moving, Stance=Stance.Prone };
            var mate=new Person("Mate",team,game.Map.Yard,1,1);
            var idle=new PersonReport(mate,19);
            mate.Duty=Duty.Moving;
            var group=new Group(0,"Crew",team.Role,-1,1);
            Require(group.Activity=="Awaiting report","Unreported crew labelled as casualties");
            group.People=new[]{new PersonReport(point,20),new PersonReport(mate,20)};
            Require(FieldHud.Status(idle)=="Ready" && FieldHud.Status(idle,showReady:false)==null &&
                FieldHud.Status(group.People[1],showReady:false)==FieldHud.Status(group.People[1]) &&
                FieldHud.Status(group.People[1])!=null,"Compact member gauge hid an activity or changed an earlier report");
            group.Present=2;
            group.EnRoute=true;
            group.Place="A1";
            group.ReportedAt=20;
            Require(FieldHud.Status(group.People[0])=="Crawling" && group.Activity=="Moving to A1",
                "One member's posture misreported as the pace of the whole crew");
            mate.Duty=Duty.Carrying;
            mate.Dragging=true;
            group.People[1]=new PersonReport(mate,21);
            mate.Dragging=false;
            Require(group.Activity=="Dragging casualty" && FieldHud.Status(group.People[1])=="Dragging",
                "March obscured an evacuation or the card read a live gesture");
            Require(game.Map.Routes.Nearest(game.Map.Yard,Travel.Foot,out var aidPoint),"No aid station on the apron");
            mate.Position=mate.Previous=aidPoint;
            var patient=new Person("Patient",team,aidPoint,2,2) { Health=Condition.Injured };
            mate.Assist(game.Map,patient,tick:22);
            group.People[1]=new PersonReport(mate,22);
            Require(group.Activity=="Going to help" && FieldHud.Status(group.People[1])=="To aid",
                "A new aid assignment kept the previous dragging report");
            mate.Step(game.Map,23);
            group.People[1]=new PersonReport(mate,23);
            Require(group.Activity=="Giving aid" && FieldHud.Status(group.People[1])=="Helping",
                "First aid contact did not replace the approach report");
            point.Duty=Duty.Waiting;
            point.Stalled=true;
            var stalled=new PersonReport(point,23);
            point.Stalled=false;
            point.Health=Condition.Exhausted;
            Require(FieldHud.Status(stalled)=="Held up" && FieldHud.Status(new PersonReport(point,24))=="Winded",
                "Lost hold or exhaustion in the roll call");
            point.Health=Condition.Unable;
            point.Duty=Duty.Evacuated;
            point.Aid=.5f;
            var down=new PersonReport(point,25);
            point.ReceiveAid(.5f);
            Require(down.AidPercent==50 && FieldHud.Status(down)=="Carried" &&
                new PersonReport(point,26).AidPercent==0,"Care changed an old packet or failed to reset after recovery");
            point.Health=Condition.Dead;
            var fallen=new PersonReport(point,27);
            Require(!fallen.OnField && FieldHud.Status(fallen)=="KIA","Death retained a live status or field target");

            var forward=new Site { Type=Works.ForwardBase, Ammo=120 };
            Require(game.ReportedStores(forward)<0,"Missing stock report read as current");
            forward.Reported=24;
            Require(game.ReportedStores(forward)==24,"Remote stores bypassed the radio");
            // The original site is standing: a retake is invisible until reported.
            game.Headquarters.BaseReport(0,game.Rival.Yard,false,100);
            Require(game.ReportedTaken(0),"Unseen retake revealed on the command map");
            game.Headquarters.BaseReport(0,game.Rival.Yard,true,101);
            Require(!game.ReportedTaken(0),"New report did not restore the site");
        }

        static void CheckSiteReports(Works type,int viewer)
        {
            var game=FlatFixture(versus:true);
            game.Viewer=viewer;
            var at=new Vector2(240,224);
            int index=game.Foe.Sites.Count;
            game.Complete(new Assignment { Type=type,Side=-viewer,Start=at,End=at });
            var site=game.Foe.Sites[index];

            // Only one crew is near the site. Both yards are beyond sight, and
            // the return trip on the radio takes longer than a capture tick.
            void Visit(int side)
            {
                foreach (var f in new[]{game.Company,game.Rival})
                {
                    var crew=game.Teams(f.Side)[0];
                    crew.Destination=f.Side==side ? at+Vector2.right*8 : f.Yard+Vector2.right*(12*f.Side);
                    foreach (var p in crew.People)
                        p.Position=p.Previous=p.Goal=crew.Destination+Vector2.up*(2*p.Slot);
                }
            }
            void Advance(int seconds)
            {
                // Run on the opposite seat. Only reading the result depends on the viewer.
                game.Viewer=-viewer;
                for (int i=0;i<seconds*Production.TicksPerSecond;i++) game.Tick();
                game.Viewer=viewer;
            }
            // Leave the final second of each claim to the normal capture rules.
            const float step=1f/Site.CaptureSeconds;
            void Take()
            {
                site.Capture=1-step;
                Advance(1);
                Require(site.Lost && game.ReportedTaken(index),type+" capture missed the observing desk");
            }

            Visit(viewer);
            Advance(1);
            Require(site.Reporting && !site.Seen,type+" discovery bypassed the radio");
            Advance(3);
            Require(site.Seen && !game.ReportedTaken(index) && !game.OwnDesk.KnownBases.ContainsKey(index),
                type+" missing or classified as a FOB");
            Take();
            foreach (bool takeAgain in new[]{true,false})
            {
                Visit(-viewer);
                site.Capture=step;
                Advance(2);
                Require(!site.Lost && !site.Reporting && game.ReportedTaken(index),type+" revealed a hidden retake");
                Visit(viewer);
                int returned=game.Ticks;
                Advance(1);
                Require(site.Reporting && game.ReportedTaken(index),type+" skipped the delayed return sighting");
                if (takeAgain)
                {
                    Take();
                    Require(site.Reporting,type+" sighting arrived before the second capture");
                }
                Advance(3);
                bool announced=game.OwnDesk.Log.Exists(d=>d.Position==at && d.ObservedAt>returned && d.At>d.ObservedAt);
                Require(!site.Reporting && game.ReportedTaken(index)==takeAgain && announced!=takeAgain &&
                    !game.OwnDesk.KnownBases.ContainsKey(index),
                    type+(takeAgain ? " stale report undid a capture" : " fresh report did not restore the site"));
            }
        }

        static void CheckHandover(Battlefield map)
        {
            foreach (int side in new[]{1,-1})
            {
                var team=new Section(0,side,Role.Guard,"Gunners",map.Yard,-1,map,100);
                var desk=new CommandPost();
                desk.Register(team,1);
                var group=desk.Units[0];
                Require(group.FollowSlot()<0,"Unreported team had a follow target");
                desk.Receive(new RollCall(team,1),2);
                var original=team.Leader;
                original.Health=Condition.Unable;
                var acting=team.Leader;
                var handover=new RollCall(team,3);
                original.Health=Condition.Fit;
                Require(acting!=original && group.FollowSlot()==original.Slot,"Follow anticipated a handover");
                desk.Receive(handover,5);
                Require(group.Reports[0].Condition==Condition.Fit && group.FollowSlot()==acting.Slot,
                    "A stale member observation overrode the reported leader");
                desk.Receive(new RollCall(team,6),8);
                desk.Receive(handover,9);
                Require(group.FollowSlot()==original.Slot,"A late report undid a return to command");
                original.Health=Condition.Dead;
                team.LocalReports[0]=new PersonReport(original,10);
                desk.Receive(new RollCall(team,10),12);
                Require(group.FollowSlot(group.Reports.Length-1)==acting.Slot,"Follow cycled into a vacancy");
            }
        }

        static void CheckService()
        {
            var game=new Skirmish(Vale.Load());
            var team=game.Teams(1)[0];
            var card=game.Groups[0];
            var helper=team.People[0];
            var patient=team.People[1];
            patient.Position=helper.Position;
            patient.Health=Condition.Unable;
            Require(new PersonReport(patient,1).OnField,"A grounded casualty lost their field target");
            helper.Assist(game.Map,patient);
            Require(game.FriendlyHelper(card,1,out int id,out int member) && id==0 && member==0,
                "An actual helper was not paired with the patient");
            Require(!game.FriendlyHelper(game.ResidentDesk.Units[0],1,out _,out _) && game.VisibleHelper(0)<0,
                "A roster index exposed an unobserved pair");
            helper.Duty=Duty.Carrying;
            patient.Duty=Duty.Evacuated;
            var lifted=game.FriendlyMotion(card,1,.5f);
            helper.Dragging=true;
            Require(lifted.Shouldered && !lifted.BeingDragged && game.FriendlyMotion(card,1,.5f).BeingDragged,
                "Shoulder and drag samples were interchanged");
            team.LocalReports[1]=new PersonReport(patient,5);
            var packet=new RollCall(team,5);
            helper.Accept(game.Map,helper.Position,1);
            Require(!game.FriendlyHelper(card,1,out _,out _) && !game.FriendlyMotion(card,1,.5f).Shouldered,
                "An interrupted carry retained its helper");
            Require(card.Service[0].Latest.What==Milestone.Joined,"The card read a live rescue");
            game.Headquarters.Receive(packet,10);
            Require(card.Reports[0].OnField && !card.Reports[1].OnField,
                "The carry report left a second field target on the patient");
            Require(card.Service[0].Latest.What==Milestone.Carried && card.Service[0].Latest.Who==patient.Name &&
                card.Service[1].Latest.What==Milestone.Evacuated && card.Service[1].Latest.Who==helper.Name,
                "The delayed record lost the individuals involved");
            game.Headquarters.Receive(new RollCall(team,12),16);
            Require(card.Service[1].Latest.At==5 && card.Service[1].Previous.What==Milestone.Down,
                "A repeated local sample duplicated an evacuation");
            patient.Position+=Vector2.right*5;
            patient.ReceiveAid(1);
            team.LocalReports[1]=new PersonReport(patient,20);
            game.Headquarters.Receive(new RollCall(team,21),26);
            game.Headquarters.Receive(packet,30);
            Require(card.Reports[1].OnField && card.Service[1].Latest.What==Milestone.Mobile && card.Service[1].Metres==0,
                "The ride counted as walking or an old packet rewound recovery");
            var next=new Person("Bell",team,patient.Position,802,1);
            var log=card.Service[1];
            log.Receive(new PersonReport(next,31),31,false);
            Require(log.Latest.What==Milestone.Replaced && log.Latest.Who==patient.Name &&
                log.Previous.What==Milestone.None && log.Metres==0,"A replacement inherited the old service record");

            var patch=new FieldEffects.Patch();
            patch.Press(1,Vector2.zero,Vector2.right,false,3);
            patch.Press(1,Vector2.right*.4f,Vector2.left,false,4);
            patch.Press(1,Vector2.zero,Vector2.right,false,5);
            var centre=patch.Point;
            patch.Printed=28;
            patch.Press(1,Vector2.up*.3f,Vector2.up,false,6);
            float strength=patch.Pressure(6);
            Require(patch.Axis==Vector2.right && patch.Point==centre && strength>3 &&
                patch.Pressure(60)<strength && patch.Pressure(600)==0,
                "Repeated contact moved an existing path or the ground never weathered");
            Require(patch.Pressure(0)==0,"Rewinding revived a fully weathered path");

            foreach (bool wheel in new[]{false,true})
            {
                float contact=wheel ? 1.7f : 1;
                patch=default;
                patch.Press(1,Vector2.zero,Vector2.right,wheel,560);
                var worn=patch;
                float reset=patch.Pressure(0);
                Require(reset==contact && patch.Pressure(0)==reset,
                    "Rewinding or pausing deepened a single imprint");
                patch.Press(1,Vector2.zero,Vector2.right,wheel,0);
                Require(patch.Pressure(0)==2*contact,"A return to the same cell lost or multiplied a contact");

                float faded=worn.Pressure(570);
                Require(Mathf.Approximately(faded,wheel ? 1.53f : .74f) && worn.Pressure(565)==faded &&
                    worn.Pressure(0)==faded && worn.Pressure(1)<faded,
                    "A clock reset undid weathering or stopped further decay");
                patch.Press(2,Vector2.right,Vector2.right,wheel,0);
                Require(patch.Pressure(0)==contact && patch.Pressure(10)==faded,
                    "A fresh imprint inherited pressure or aged differently after a reset");
            }
        }

        static void CheckClocks(Vector2 home)
        {
            var order=new Production { Fleet=true };
            const int hz=Production.TicksPerSecond;
            Require(order.DurationTicks==Production.ConvoySeconds*hz && order.RefundIn(0)==-1,"Unblocked convoy refund clock");
            order.BlockedSince=100;
            int refund=order.BlockedSince+Production.RefundSeconds*hz;
            Require(order.RefundIn(order.BlockedSince)==Production.RefundSeconds &&
                order.RefundIn(refund-1)==1 && order.RefundIn(refund)==0,
                "Blocked queue refund clock expired at the wrong tick");
            var schedule=new DeliverySchedule(home);
            for (int i=0;i<(DeliverySchedule.First+10)*hz;i++) schedule.Advance();
            float progress=schedule.CycleProgress;
            schedule.Fleet=2;
            Require(Mathf.Approximately(progress,10f/DeliverySchedule.Period) && schedule.CycleProgress==progress &&
                schedule.Remaining==DeliverySchedule.Period-10,"Fleet change moved a delivery already scheduled");
            for (int i=0;i<(DeliverySchedule.Period-10)*hz;i++) schedule.Advance();
            Require(schedule.Deliveries==2 && schedule.Truck==2 && schedule.CycleProgress==0 && schedule.Remaining==schedule.Interval,
                "Next delivery missed the fleet upgrade");

            const int due=(DeliverySchedule.First+DeliverySchedule.Period)*hz;
            foreach (int upgrade in new[]{due-DeliverySchedule.TravelTicks-DeliverySchedule.UnloadTicks,due+1})
            {
                var run=new DeliverySchedule(home);
                for (int i=0;i<upgrade;i++) run.Advance();
                run.Advance(null,offline:true);
                run.Fleet=2;
                Require(run.Blocked && run.Visible && run.Truck==1,"Fleet upgrade replaced a blocked truck");
                for (int i=upgrade;i<due+DeliverySchedule.TravelTicks;i++)
                {
                    run.Advance();
                    Require(!run.Blocked && run.Visible && run.Truck==1,"Convoy changed trucks before returning");
                }
            }
        }

        static void OrderTargets()
        {
            static bool Fits(Rect area,Rect target) => target.width>0 && target.height>0 &&
                target.xMin>=area.xMin && target.xMax<=area.xMax && target.yMin>=area.yMin && target.yMax<=area.yMax;

            // Include every filtered roster and the full nine-model vehicle catalog.
            foreach (var (count,flight) in new[] { (2,false), (3,false), (4,false), (5,false), (6,false),
                (7,false), (8,false), (9,false), (2,true), (3,true) })
            foreach (float height in new[]{228f,266f,423f,662f})
            {
                var area=new Rect(12,358,312,height);
                var grid=new FieldHud.OrderGrid(area,count,flight);
                if (flight) Require(Fits(area,grid.Flight),"Flight controls clipped");
                for (int i=0;i<count;i++)
                {
                    var slot=grid.Slot(i);
                    Require(Fits(area,slot) && (!flight || !slot.Overlaps(grid.Flight)),
                        "Order target clipped or overlapped flight controls");
                    for (int j=0;j<i;j++)
                        Require(!grid.Slot(j).Overlaps(slot),"One order covers another");
                }
            }

            foreach (var areaForQueues in new[]{new Rect(12,594,312,72),new Rect(0,0,322,78)})
            for (int bases=1;bases<=6;bases++)
            for (int i=0;i<bases;i++)
            {
                var row=new FieldHud.ProductionRow(areaForQueues,bases,i);
                var first=new FieldHud.ProductionRow(areaForQueues,i+1,i);
                Require(row.Label==first.Label && row.Cancel==first.Cancel,
                    "Finishing a base moved another base's name or active refund");
                Require(Fits(areaForQueues,row.Row) && Fits(row.Row,row.Label) && Fits(row.Row,row.Cancel) &&
                    !row.Label.Overlaps(row.Cancel),"Compact production hid a base or its refund");
                for (int j=0;j<i;j++)
                    Require(!row.Row.Overlaps(new FieldHud.ProductionRow(areaForQueues,bases,j).Row),
                        "Two bases share a production target");
                var previous=row.Label;
                Require(row.WaitingSlots>0 && row.WaitingSlots<Production.QueueLimit && row.WaitingSlots==first.WaitingSlots,
                    "Compact production lost or moved waiting refunds");
                for (int slot=1;slot<=row.WaitingSlots;slot++)
                {
                    var waiting=row.Waiting(slot);
                    Require(waiting==first.Waiting(slot),"Finishing a base moved a waiting refund");
                    Require(Fits(row.Row,waiting) && waiting.xMin>=previous.xMax && waiting.xMax<=row.Cancel.xMin,
                        "A waiting refund overlaps another target");
                    previous=waiting;
                }
            }
        }

        public static void Run()
        {
            OrderTargets();
            DistrictOrders();
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Personnel=50;
            var roles=new[]{ Role.Tank, Role.IFV, Role.AFV };
            f.Supplies=0;
            foreach (var role in roles) f.Supplies+=f.UnitCost(role);
            Require(Profile.Roster.Length==Enum.GetValues(typeof(Role)).Length,"Missing profile");
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                var profile=Profile.Roster[(int)role];
                if (profile.Human) Require(profile.Members>0 && profile.Members<=6 && profile.Personnel==profile.Members,
                    "Invalid infantry headcount: "+role);

                var request=BattleOrder.Recruit(profile,null);
                using var data=new MemoryStream();
                using var writer=new BinaryWriter(data);
                request.Write(writer,game);
                data.Position=0;
                using var reader=new BinaryReader(data);
                bool unavailable=Profile.Retired(role) || role is Role.Warden or Role.Sokol or Role.Branik or Role.Katyusha;
                Require(f.Offers(profile)!=unavailable,"Wrong recruitment status: "+role);
                try
                {
                    var order=BattleOrder.Read(reader,game);
                    Require(!unavailable && Profile.Orders[order.Value]==profile,"Wrong recruit on the wire: "+role);
                }
                catch (InvalidDataException) when (unavailable) { }
                if (!unavailable) continue;
                uint before=game.LanFingerprint();
                Require(!f.Offers(role) && game.RecruitError(role)!=null && game.Enqueue(profile)!=null &&
                    !request.Apply(game).Ok && game.Deploy(f,role,out _)!=null && game.LanFingerprint()==before,
                    "An unavailable unit was accepted or its refusal changed the battle: "+role);
            }
            var line=Profile.Roster[(int)Role.Line];
            Require(line.Cost<f.UnitCost(Role.AntiArmor),"Incorrect rifle squad");
            var pair=Profile.Roster[(int)Role.Sniper];
            Require(f.UnitCost(Role.Sniper)>f.UnitCost(Role.Guard) && pair.Speed<Profile.Roster[(int)Role.Guard].Speed,
                "Sniper pair lost its cost or mobility tradeoff");
            var recruits=new Skirmish(Vale.Load());
            for (int t=0;t<DeliverySchedule.First*Production.TicksPerSecond;t++) recruits.Tick();
            Require(recruits.Enqueue(Role.Line)==null && recruits.Personnel==0 &&
                recruits.BuildError(Works.Bunkhouse)!=null && recruits.Enqueue(Role.Line)!=null,
                "The first squad should commit the entire opening draft");
            recruits.CancelProduction(0);
            var plot=recruits.FindSite(recruits.Company,Works.Bunkhouse,recruits.Company.Yard,0,18);
            Require(plot.HasValue && recruits.Commission(Works.Bunkhouse,plot.Value,plot.Value)==null &&
                recruits.Personnel==line.Personnel-Blueprint.Of(Works.Bunkhouse).Staff && recruits.Enqueue(Role.Line)!=null,
                "Bunkhouse staff and infantry must come from the same pool");
            recruits.Cancel(recruits.WorksInProgress[0]);
            Require(recruits.Personnel==line.Personnel,"Cancelled bunkhouse did not release its staff");
            for (int t=0;t<DeliverySchedule.Period*Production.TicksPerSecond;t++) recruits.Tick();
            Require(recruits.Enqueue(Role.Line)==null && recruits.CheckRecruit(recruits.Company,Role.Line,false,null,out _).Missing==MissingResource.Personnel &&
                recruits.Enqueue(Role.Line)!=null && recruits.Enqueue(Role.Medic)==null && recruits.Personnel==0,
                "Two deliveries should staff one squad and medics, short of a second squad");
            CheckInfantry(Role.Guard);
            CheckInfantry(Role.AntiArmor);
            CheckInfantry(Role.Sniper);
            CheckInfantry(Role.Line);
            CheckInfantry(Role.Mortar);
            CheckInfantry(Role.Drone);
            var survey=Vale.Load();
            FieldTeams(survey);
            CheckArrival(survey,Role.Engineer);
            CheckArrival(survey,Role.Scout);
            CheckArrival(survey,Role.Line);
            CheckArrival(survey,Role.AFV);
            CheckDrone();
            CheckQueue();
            CheckDispatch();
            CheckExit();
            CheckFreightExit();
            CheckRollout();
            CheckActivity();
            CheckCrewOrders();
            for (int i=0;i<roles.Length;i++)
            {
                var role=roles[i];
                Require((int)role==11+i && Profile.Roster[(int)role].Travel==Travel.Wheel,"Invalid roster entry: "+role);
                Require(f.Offers(role) && game.RecruitError(role)==null,"Vehicle unavailable at the opening: "+role);
            }

            var units=game.Sections(f.Side);
            int start=units.Count;
            foreach (var role in roles)
            {
                var stats=Profile.Roster[(int)role];
                float before=f.Supplies;
                int staff=f.Personnel;
                Require(game.Enqueue(role)==null && f.Reserved==1,"Could not reserve "+role);
                var job=f.Queue[0];
                Require(job.Source==f.Sites[0] && job.Seconds==Skirmish.Duration(role) &&
                    f.Supplies==before-f.UnitCost(role) && f.Personnel==staff-stats.Personnel,"Incorrect order: "+role);
                job.Left=1;
                game.Tick();
                Require(f.Reserved==0 && f.Queue.Count==0 && units[units.Count-1].Role==role,"Failed muster: "+role);
                // This fixture compresses three dispatches to consecutive ticks.
                // Clear the shared arrival lane between forced completions.
                var driver=units[units.Count-1].Leader;
                Require(driver.Position==job.Start(0) && driver.Walking,"Missing roll-out: "+role);
                driver.Position=driver.Previous=f.Yard+Vector2.up*(26+8*(units.Count-start));
                driver.Accept(game.Map,driver.Position,driver.LastOrder);
            }

            var infantry=units[0];
            var home=f.Sites[0];
            infantry.Leader.Position=home.Position+Vector2.right*60;
            foreach (var carrier in new[]{units[start+1],units[start+2]})
            {
                var parking=carrier.Leader.Position;
                infantry.Reserve=0;
                carrier.Leader.Position=home.Position;
                carrier.Reserve=0;
                home.Ammo=36;
                game.Distribute(f);
                Require(home.Ammo==0 && carrier.Reserve==36 && infantry.Reserve==0,carrier.Role+" reload failed");
                carrier.Leader.Position=infantry.Position+Vector2.right*(f.ArmorSupplyReach+1);
                game.Distribute(f);
                Require(infantry.Reserve==0,carrier.Role+" supplied beyond reach");
                carrier.Leader.Position=infantry.Position+Vector2.right*f.ArmorSupplyReach;
                game.Distribute(f);
                Require(infantry.Reserve>0 && infantry.Reserve+carrier.Reserve==36 &&
                    carrier.Leader.Ammo==carrier.Stats.PersonalStores && !game.MobileRelay(infantry),
                    carrier.Role+" transfer changed ammunition, stock or radio coverage");
                carrier.Leader.Position=parking;
            }
            CheckReports(game);
            CheckSiteReports(Works.Outpost,1);
            CheckSiteReports(Works.Depot,-1);
            CheckHandover(game.Map);
            CheckService();
            CheckClocks(game.Map.Yard);
            Debug.Log("ROSTER OK: infantry, FOB arrivals, armoured resupply, delayed reports and delivery clocks");
        }
    }
}
