#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using InputSystem=UnityEngine.InputSystem.InputSystem;
using Key=UnityEngine.InputSystem.Key;
using LowLevel=UnityEngine.InputSystem.LowLevel;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static void FirstDeliveries(int count=2)
        {
            while (game.Inbound.Deliveries<count) game.Tick();
        }

        static void AwaitRecruit(Role role)
        {
            game.AdvanceUntil(600*Production.TicksPerSecond,()=>game.RecruitError(role)?.StartsWith("Need")!=true);
        }

        static bool Dispatched(Group unit) => unit.Issued>0 && !unit.Pending && unit.EnRoute &&
            game.Sections(unit.Side)[unit.Id].Leader.Walking;

        static IEnumerator FirstLeg(Group unit,string shot)
        {
            yield return PointFor(new Vector2(8,24));
            game.UpdateCourse(unit);
            Require(Dispatched(unit) && unit.Course.Count>0 && unit.CourseRevision==game.Map.Routes.Revision
                ? null : $"No moving course for {unit.Call} / {unit.Activity}, ack {unit.Acknowledged}/{unit.Issued}, "+
                    $"points {unit.Course.Count}, revision {unit.CourseRevision}/{game.Map.Routes.Revision}");
            var from=field.View.Anchor(unit).Ground();
            var ahead=Vector2.MoveTowards(from,unit.Course[0],10);
            yield return FrameFor((from+ahead)*.5f,24,4);
            bool Visible(Vector2 p) => hud.FieldViewport.Contains(lens.WorldToViewportPoint(p.World(game.Map.Elevation(p))));
            Require(!field.Selection.Contains(unit) && field.Hovered!=unit && from!=ahead &&
                Visible(unit.Position) && Visible(from) && Visible(ahead)
                ? null : $"Cannot see the unfocused first leg for {unit.Call}");
            Save(shot);
        }

        static IEnumerable CheckRecruitment(Force f)
        {
            bool resume=!field.Paused;
            if (resume) field.Act(Action.Pause);
            Require(game.Prebuild(Works.Bunkhouse)!=null ? null : "Missing room for dispatch");
            var small=CaptureBuffer(1024,590);
            CaptureTarget(small);
            yield return Frames(5);
            IEnumerator CheckBuildOrders(RenderTexture buffer,string suffix)
            {
                int previousTab=hud.Tab;
                var pointer=mouse.position.ReadValue();
                var recruitment=Enumerable.Range(2,FieldHud.SupportTab-1).Select(i=>hud.ControlCenter(Action.Tab,i)).ToArray();
                yield return Click(Action.Tab,0);
                var centers=new[]{hud.ControlCenter(Action.Tab,0),hud.ControlCenter(Action.Tab,1)};
                var bounds=new Rect(0,0,buffer.width,buffer.height);
                foreach (var (tab,name,plans) in new[] {
                    (0,"Base",new[]{Works.ForwardBase,Works.Outpost,Works.Bunkhouse,Works.Clinic,Works.Depot,Works.Relay,Works.Helipad}),
                    (1,"Defence",new[]{Works.Trench,Works.Sandbags,Works.Wire,Works.TankTraps,Works.MGNest,Works.Bunker,Works.Barrier}) })
                {
                    if (tab!=0) yield return Click(centers[tab]);
                    yield return PointFor(new Vector2(8,24));
                    Require(hud.OpenPanel==Action.Build && hud.Tab==tab &&
                        !hud.HasPanelControl(Action.Buy,(int)Role.Line)
                        ? null : "Wrong orders in "+name+suffix);
                    for (int i=0;i<centers.Length;i++)
                        Require(hud.ControlCenter(Action.Tab,i)==centers[i] && hud.Hit(centers[i],out _)==(Action.Tab,i)
                            ? null : "Order tab moved or covered on "+name+suffix);
                    foreach (var plan in plans)
                    {
                        var cell=hud.ControlCenter(Action.Blueprint,(int)plan);
                        var hit=hud.Hit(cell,out bool label);
                        Require(bounds.Contains(cell) && !label && hit==(Action.Blueprint,(int)plan)
                            ? null : "Unreachable blueprint "+plan+" on "+name+suffix);
                    }
                    Save(name+suffix,buffer);
                }
                yield return Click(hud.RecruitButton());
                if (previousTab!=2) yield return Click(Action.Tab,previousTab);
                Require(hud.Keys && hud.Tab==previousTab ? null : "Return from Defence failed");
                for (int i=0;i<recruitment.Length;i++)
                    Require(hud.ControlCenter(Action.Tab,i+2)==recruitment[i] && hud.Hit(recruitment[i],out _)==(Action.Tab,i+2)
                        ? null : "Recruitment tab moved or covered on "+suffix);
                yield return PointFor(pointer);
            }
            yield return Click(Action.Tab,0);
            bool MapFolded() => !hud.HasPanelControl(Action.Map,0) && hud.HasPanelControl(Action.Back,0);
            Require(MapFolded() ? null : "The tiles of a low window left the map open, or no way back to it");
            yield return Click(hud.RecruitButton());
            Require(hud.Keys && hud.Tab==2 && !hud.HasPanelControl(Action.Blueprint,(int)Works.ForwardBase)
                ? null : "Infantry kept a build card or lost its shortcuts");
            Require(MapFolded() ? null : "The map came back on changing tabs");
            var gutter=(hud.ControlCenter(Action.Buy,(int)Role.Line)+hud.ControlCenter(Action.Buy,(int)Role.Medic))*.5f;
            var budget=(f.Supplies,f.Personnel,f.Reserved,f.Queue.Count);
            Require(hud.Hit(gutter,out _).action==Action.Block ? null : "Recruitment gap is clickable");
            yield return Click(gutter);
            Require(hud.OrdersOpen && budget==(f.Supplies,f.Personnel,f.Reserved,f.Queue.Count)
                ? null : "Click between infantry cards placed an order or closed the drawer");
            foreach (var role in new[]{Role.Line,Role.Medic,Role.Guard,Role.AntiArmor,
                Role.Mortar,Role.Sniper,Role.Drone,Role.Engineer,Role.Scout,Role.Specialist,Role.AirDefense})
            {
                var hit=hud.Hit(hud.ControlCenter(Action.Buy,(int)role),out bool label);
                Require(!label && hit==(Action.Buy,(int)role) ? null : "Covered infantry order "+role);
            }
            Save("InfantryCompact",small);
            yield return CheckBuildOrders(small,"Compact");
            yield return PointFor(hud.ControlCenter(Action.Buy,(int)Role.Drone),frames:2);
            int price=f.UnitCost(Role.Drone);
            f.Supplies=price-1;
            yield return SaveAfter(1,"RecruitShortfall",small);
            yield return Click(Action.Buy,(int)Role.Drone);
            Require(f.Queue.Count==0 && f.Supplies==price-1 && f.Personnel==60 ?
                null : "An unaffordable drone reserved resources");
            Require(!string.IsNullOrEmpty(field.Message) ? null : "Shop hid the failed purchase");
            f.Supplies=price;
            yield return null;
            yield return Click(Action.Buy,(int)Role.Drone);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Drone && f.Supplies==0 ?
                null : "The first drone did not cost its listed price");
            Require(field.Message==null ? null : "Successful purchase put a notice over the queue");
            field.Act(Action.CancelProduction,f.Queue[0].Ticket);
            Require(f.Queue.Count==0 && f.Supplies==price && f.Personnel==60 ?
                null : "Cancelling the drone failed to return the crew and supplies");
            f.Supplies=1000;
            foreach (var (role,key) in new[]{(Role.Engineer,Key.Digit8),(Role.Scout,Key.Digit9)})
            {
                var before=(f.Supplies,f.Personnel,f.Reserved);
                yield return PressKey(key);
                Require(f.Queue.Count==1 && f.Queue[0].Role==role && f.Supplies==before.Supplies-f.UnitCost(role) &&
                    f.Personnel==before.Personnel-Profile.Roster[(int)role].Personnel && f.Reserved==before.Reserved+1
                    ? null : $"{key} failed to reserve {role} on the infantry tab");
                field.Act(Action.CancelProduction,f.Queue[0].Ticket);
                Require(f.Queue.Count==0 && (f.Supplies,f.Personnel,f.Reserved)==before ?
                    null : $"Refund did not restore {role} supplies, personnel and slot");
            }
            var narrow=CaptureBuffer(844,390);
            CaptureTarget(narrow);
            yield return Frames(5);
            var narrowRecruit=hud.ControlCenter(Action.Tab,2);
            foreach (var (tab,vehicles) in new[] {
                (FieldHud.SupportTab,new[]{Role.Hauler,Role.Ambulance}
                    .Concat(Profile.Roster.Where(p=>p.Helicopter && f.Offers(p)).Select(p=>p.Family)).ToArray()),
                (3,new[]{Role.Tank,Role.IFV,f.LightTransport,Role.Mole}
                    .Concat(Profile.Roster.Where(p=>(Profile.Battery(p.Family) || Profile.TankHunter(p.Family)) &&
                        f.Offers(p)).Select(p=>p.Family)).ToArray()) })
            {
                yield return Click(Action.Tab,tab);
                Require(MapFolded() && hud.ControlCenter(Action.Tab,2)==narrowRecruit &&
                    hud.Keys && hud.Tab==tab && hud.HasPanelControl(Action.AirView,0)==(tab==FieldHud.SupportTab)
                    ? null : "Wrong category, map or shortcut after switching order pages");
                foreach (var vehicle in vehicles)
                {
                    var hit=hud.Hit(hud.ControlCenter(Action.Buy,(int)vehicle),out bool label);
                    Require(!label && hit==(Action.Buy,(int)vehicle) && f.Queue.Count==0 ? null : "Covered vehicle order "+vehicle);
                }
                Save(tab==FieldHud.SupportTab?"SupportModels":"GroundModels",narrow);
                if (tab==FieldHud.SupportTab)
                {
                    const int truck=(int)Role.Hauler;
                    Require(!hud.HasPanelControl(Action.Fleet,truck) &&
                        hud.HasPanelControl(Action.Buy,Profile.FieldBus.OrderId)==f.FreeTowns ?
                        null : "Support mixed convoy and field orders");
                    if (!f.FreeTowns) yield return PressKey(Key.Digit3);
                    Require(f.Queue.Count==0 ? null : "Support 3 still ordered a convoy");
                    yield return Click(Action.Delivery);
                    var upgrade=hud.ControlCenter(Action.Fleet,truck);
                    Require(hud.Station==f.Sites[0] && hud.Hit(upgrade,out bool label)==(Action.Fleet,truck) && !label ?
                        null : "Delivery did not open the HQ upgrade");
                    var funds=f.Supplies;
                    int least=game.Own.FleetPrice-1;
                    f.Supplies=least;
                    yield return PointFor(upgrade,frames:2);
                    Save("ConvoyShortfall",narrow);
                    yield return Click(upgrade);
                    Require(f.Queue.Count==1 && !f.Queue[0].Paid && f.Supplies==least && f.Personnel==60 ? null : "HQ refused or charged a convoy truck that is short");
                    field.Act(Action.CancelProduction,f.Queue[0].Ticket);
                    f.Supplies=funds;
                    for (int i=0;i<2;i++) yield return Click(Action.Fleet,truck);
                    Require(f.Queue.Count==2 && f.PlannedFleet==3 && f.Inbound.Fleet==1 ?
                        null : "Queued convoy upgrades changed the current load");
                    Point(hud.ControlCenter(Action.Fleet,truck));
                    yield return SaveAfter(30,"ConvoyFourthTruck",narrow);
                    for (int i=0;i<2;i++) field.Act(Action.CancelProduction,f.Queue[^1].Ticket);
                    Require(f.Queue.Count==0 && f.Supplies==funds && f.Personnel==60 ?
                        null : "Queued convoy refunds did not restore supplies and crew");
                    yield return Click(hud.RecruitButton());
                }
            }
            yield return CheckBuildOrders(narrow,"Narrow");
            yield return CheckMountedOrder(f,narrow);
            if (resume) field.Act(Action.Pause);
            EndCapture(narrow);
            small.Release();
            Destroy(small);
            yield return Frames(4);
            Require(hud.OpenPanel==Action.Recruit && hud.Tab==3 && hud.Keys && f.Queue.Count==0
                ? null : "Build did not restore vehicle orders");
            yield return PointFor(new Vector2(8,24));
            Save("GroundOrders");
            yield return Click(Action.Tab,2);
            yield return PointFor(new Vector2(8,24));
            Save("InfantryOrders");
            yield return CheckBuildOrders(target,"Orders");
        }

        // The two halves have independent quotes and hit targets.
        static IEnumerator CheckMountedOrder(Force f,RenderTexture buffer)
        {
            var model=Profile.Roster[(int)Role.IFV];
            var before=(f.Supplies,f.Personnel);
            Require(hud.Keys && hud.Tab==3 ? null : "IFV quote lost the vehicle page");
            IEnumerator Quote(bool mounted,string state)
            {
                yield return PointFor(hud.ControlCenter(Action.BuyMounted,(int)Role.IFV),frames:2);
                var offer=f.RecruitOffer(Role.IFV,mounted:true);
                var quote=hud.RecruitQuote(model,mounted:true);
                var alone=hud.RecruitQuote(model);
                Require(quote.result.Success && Staging.Unpaid(f,Role.IFV).Success && OrderCheck.Cost(f,offer.cost,offer.staff).Success==mounted && (quote.price,quote.staff)==(offer.cost,offer.staff) &&
                    alone.result.Success && alone.price==f.UnitCost(Role.IFV) && alone.staff==f.UnitPersonnel(Role.IFV) ?
                    null : $"{state}: the card quotes {quote.price} and {quote.staff} people, the offer is {offer}");
                Save("Mounted"+state,buffer);
            }
            f.Supplies=2000;
            f.Personnel=f.UnitPersonnel(Role.IFV)+f.UnitPersonnel(Role.Line);
            yield return Quote(true,"Both");
            yield return Click(Action.Buy,(int)Role.IFV);
            Require(f.Queue.Count==1 && !f.Queue[0].Mounted ? null : "Vehicle click forced infantry aboard");
            field.Act(Action.CancelProduction,f.Queue[0].Ticket);
            yield return Click(Action.BuyMounted,(int)Role.IFV);
            Require(f.Queue.Count==1 && f.Queue[0].Units==2 && f.Personnel==0 && f.Supplies==2000-f.Queue[0].Cost ?
                null : "The click did not buy the vehicle with its squad");
            field.Act(Action.CancelProduction,f.Queue[0].Ticket);
            --f.Personnel;
            yield return Quote(false,"NoPeople");
            (f.Supplies,f.Personnel)=before;
            yield return PointFor(new Vector2(8,24));
        }

        static IEnumerable CheckTruckOrders(Force f,Group starter)
        {
            Require(game.AvailableTruck(starter) ? null : "No free starting truck");
            yield return ActFor(Action.Group,0,frames:3);
            yield return Click(Action.ToggleUnit);
            Save("SupplyShortcut");
            yield return Click(Action.SupplyGroup,0);
            var follow=game.SupplyFor(starter);
            Require(follow?.Target==game.Groups[0] && !hud.ExpandedMap ? null : "Unit shortcut did not start a shuttle");
            yield return ActFor(Action.Group,starter.Id,frames:3);
            yield return Click(Action.ToggleRoster);
            var row=hud.ControlCenter(Action.Group,0);
            var command=new LowLevel.MouseState { position=row };
            InputSystem.QueueStateEvent(mouse,command.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            yield return PointFor(row);
            Require(game.SupplyFor(starter)==follow && field.First==starter ? null :
                "Right-clicking a served team restarted the route or ordered a move");
            game.CancelSupply(starter);
            field.Act(Action.Group,0);
            game.AdvanceUntil(60,()=>game.AvailableTruck(starter));
            // The truck card and the map tab both open Supply. Wait for
            // the previous selection's card to leave the HUD hit list.
            yield return Frames(3);
            yield return Click(Action.Chart);
            yield return ChooseLayer(Action.MapLayer,(int)MapLayer.Supply);
            Require(hud.SupplyOpen ? null : "Supply tab did not open the overhead map");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyStart");
            game.Stop(starter);
            game.AdvanceUntil(120,()=>starter.Holding);
            // The panel rebuilds its hit targets on the next HUD pass.
            yield return Frames(5,()=>hud.HasPanelControl(Action.SupplyOrder,0));
            Save("SupplyHeld");
            Require(starter.Holding && !game.AvailableTruck(starter) ? null : "Held starter still available");
            float beforeTruck=f.Supplies;
            int beforeStaff=f.Personnel;
            f.Personnel=0;
            yield return Click(Action.SupplyOrder);
            Require(f.Queue.Count==0 && f.Supplies==beforeTruck?null:"Failed truck order spent supplies");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyNoStaff");
            f.Personnel=beforeStaff;
            yield return Click(Action.SupplyOrder);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Hauler && !f.Queue[0].Fleet && f.Supplies<beforeTruck?
                null:"Supply did not order a field truck");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyQueued");
            int truckTicket=f.Queue[0].Ticket;
            hud.RouteAction(Action.SupplyOrder,0);
            Require(f.Queue.Count==1 && f.Queue[0].Ticket==truckTicket?null:"Old Order truck click cancelled a purchase");
            yield return null;
            yield return Click(Action.SupplyOrder,truckTicket);
            Require(f.Queue.Count==0 && f.Supplies==beforeTruck && f.Personnel==beforeStaff?null:"Supply truck refund failed");
            Require(hud.HasPanelControl(Action.SupplyOrder,0)?null:"Supply did not reopen the truck offer");
            hud.RouteAction(Action.SupplyOrder,truckTicket);
            Require(f.Queue.Count==0 && f.Supplies==beforeTruck && f.Personnel==beforeStaff?null:"Old Cancel click ordered a truck");
            yield return Click(Action.SupplySite,0);
            yield return PointFor(new Vector2(8,24));
            Save("SupplyYard");
            yield return ActFor(Action.Chart);
            yield return Click(hud.RecruitButton());
            yield return Click(Action.Buy,(int)Role.Sniper);
            yield return Click(Action.Tab,FieldHud.SupportTab);
            yield return Click(Action.Buy,(int)Role.Hauler);
            Require(f.Queue.Count==2 && f.Queue[1].Waiting ? null : "FOB orders missing");
            yield return PointFor(new Vector2(8,24));
            Save("SupportQueue");
            var waiting=f.Queue[1];
            float reservedSupplies=f.Supplies;
            int reservedPeople=f.Personnel;
            yield return Click(Action.CancelProduction,waiting.Ticket);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Sniper && f.Supplies==reservedSupplies+waiting.Cost &&
                f.Personnel==reservedPeople+waiting.Staff ? null : "Could not refund the waiting truck separately");
            yield return Click(Action.Buy,(int)Role.Hauler);
            Require(f.Queue.Count==2 && f.Queue[1].Waiting ? null : "Could not requeue the truck");
            var replacement=f.Queue[1];
            field.Act(Action.CancelProduction,waiting.Ticket);
            Require(f.Queue.Count==2 && f.Queue[1]==replacement && f.Supplies==reservedSupplies &&
                f.Personnel==reservedPeople ? null : "A stale cancel button refunded the replacement order");
            // Leave the truck's hover panel before inspecting arrivals and the outpost.
            Point(new Vector2(8,24));
        }

        static IEnumerable CheckOutpost(Force f,Site post)
        {
            int infantry=game.Groups.Count;
            yield return InspectFor(post.Position,false,45);
            yield return Click(Action.Outpost,f.Sites.IndexOf(post));
            Require(hud.Outpost==post && hud.Inset==0 ? null : "Outpost label did not open orders in the field");
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 ? null : "Unrequested infantry order");
            foreach (var role in new[]{Role.Engineer,Role.Scout})
            {
                var before=(f.Supplies,f.Personnel,f.Reserved);
                yield return Click(Action.PostTeam,(int)role);
                Require(game.PostRequested(post,role) ? null : $"Could not request {role} at the outpost");
                yield return Click(Action.PostTeam,(int)role);
                Require(!game.PostRequested(post,role) && f.Queue.Count==0 && (f.Supplies,f.Personnel,f.Reserved)==before ?
                    null : $"Cancelling the {role} watch left a request or reservation");
            }
            var infantryOrder=hud.ControlCenter(Action.PostTeam,(int)Role.Line);
            yield return PointFor(infantryOrder);
            Save("SiteOutpost");
            yield return Click(Action.PostTeam,(int)Role.Line);
            Require(game.PostRequested(post,Role.Line) && hud.HasPanelControl(Action.PostTeam,(int)Role.Mortar) &&
                hud.HasPanelControl(Action.PostTeam,(int)Role.Guard) ? null : "Missing standing crew controls");
            game.AdvanceUntil(200,()=>f.Queue.Count!=0);
            Require(f.Queue.Count==1 && f.Queue[0].Outpost==post ? null : "No automatic infantry / "+game.PostStatus(post,Role.Line));
            yield return PointFor(new Vector2(8,24));
            Save("OutpostOrders");
            bool Arrived() => game.Groups.Count>infantry && game.Sections(1)[infantry].Role==Role.Line &&
                System.Array.Exists(post.Host.Holders,p=>p!=null && p.Inside && p.Team==game.Sections(1)[infantry]);
            game.AdvanceUntil(2200,()=>Arrived());
            Require(Arrived() && f.Queue.Count==0 ? null : "The requested infantry never entered the outpost");
            Point(new Vector2(10,50));
            game.AdvanceUntil(300,()=>game.PostStatus(post,Role.Line)=="On duty");
            Require(game.PostStatus(post,Role.Line)=="On duty"?null:"Infantry arrival never reported");
            yield return Frames(8);
            Require(hud.ControlCenter(Action.PostTeam,(int)Role.Line)==infantryOrder ?
                null : "Adding the team locator shifted its order button");
            Save("OutpostStaffed");
            Require(post.Courier==null && game.Posted(post,PostDuty.Runner)==0 ? null : "A defender was sent for supplies");
            int active=f.Count;
            yield return Click(Action.HireRunner,0);
            Require(post.Courier!=null && f.Count==active && game.Posted(post,PostDuty.Runner)==1 ? null :
                "Runner hire used a squad slot or failed to recruit a courier");
            game.AdvanceUntil(60*Production.TicksPerSecond,()=>post.Runners.fetching!=0);
            Require(post.Runners.fetching>0 && f.Queue.Count==0 ? null :
                $"Staffed outpost never sent a runner: stock {post.Ammo}/{post.Goal}, problem {post.Runners.problem}");
            yield return Frames(4);
            Require(hud.HasPanelControl(Action.LocateTeam,post.Courier.Team.Id) ? null : "No way to locate the runner");
            Save("OutpostRunners");
            game.AdvanceUntil(90*Production.TicksPerSecond,()=>post.RunnerCarry!=0);
            int pack=post.RunnerCarry;
            Require(pack==Skirmish.RunnerLoad && post.RunnerStores==0 ? null :
                $"Runner pickup {pack}, delivered {post.RunnerStores}, stock {post.Ammo}, state {post.Runners}");
            yield return SaveAfter(4,"RunnerLoaded");
            game.AdvanceUntil(90*Production.TicksPerSecond,()=>post.RunnerStores!=0);
            Require(post.RunnerStores==pack && post.RunnerCarry==0 && f.Count==active ? null :
                $"Runner delivered {post.RunnerStores}/{pack}, carrying {post.RunnerCarry}, units {f.Count}/{active}");
            int received=game.Ticks, balance=post.Ammo;
            game.AdvanceUntil(3*Production.TicksPerSecond,()=>post.ReportedAt>=received);
            Require(post.ReportedAt>=received && post.Reported==balance ? null :
                $"Runner delivery {balance} at {received}, stock report {post.Reported} at {post.ReportedAt}");
            yield return SaveAfter(4,"RunnerDelivered");
            foreach (var role in new[]{Role.Medic,Role.Mortar})
            {
                yield return Click(Action.PostTeam,(int)role);
                Require(game.PostRequested(post,role) && f.Queue.Exists(order=>order.Outpost==post && order.Role==role)
                    ? null : "Standing order failed / "+game.PostStatus(post,role));
            }
            Point(new Vector2(8,24));
            yield return SaveAfter(4,"OutpostTeams");
            yield return CompactStation("WatchNarrow",Action.PostTeam,(int)Role.Guard);
            foreach (var role in new[]{Role.Mortar,Role.Medic})
                yield return Click(Action.PostTeam,(int)role);
            Require(f.Queue.Count==0 ? null : "Turning off the watch left a purchase in the queue");
        }

        static IEnumerator CheckDispatch()
        {
            mouse.MakeCurrent();
            var f=game.Company;
            f.Supplies=1000;
            f.Personnel=60;
            foreach (var step in CheckRecruitment(f)) yield return step;
            var starter=game.Groups[2];
            foreach (var step in CheckTruckOrders(f,starter)) yield return step;
            int firstArrival=game.Groups.Count;
            foreach (var role in new[]{Role.Sniper,Role.Hauler})
            {
                int before=game.Groups.Count;
                var arrival=f.Queue[0];
                game.AdvanceUntil(1200,()=>game.Groups.Count!=before);
                Require(game.Groups.Count==before+1 ? null : "No arrival for "+role);
                var team=game.Sections(1)[before];
                var start=team.Position;
                Require(team.Role==role && arrival.Main && start==arrival.Start(0) && team.Leader.Walking ? null :
                    $"{team.Role} at {start}, expected {role} entering at {arrival.Start(0)}, walking {team.Leader.Walking}");
                game.AdvanceTicks(70);
                Require(Vector2.Dot(team.Position-start,arrival.Front)>2 ? null : "No entry movement for "+role);
                yield return InspectFor(team.Position,false,45);
                Save(role==Role.Sniper?"MarchIn":"DriveIn");
            }
            // No recruitment click. The watch must order its own infantry and
            // keep the sniper pair available for a manual posting.
            if (!field.Paused) field.Act(Action.Pause);
            var post=game.Prebuild(Works.Outpost);
            foreach (var step in CheckOutpost(f,post)) yield return step;
            var sniper=game.Groups[firstArrival];
            var hauler=game.Groups[firstArrival+1];
            yield return ChooseLayer(Action.MapLayer,(int)MapLayer.Control);
            Require(hud.ExpandedMap ? null : "Control map did not open");
            Save("ControlMap");
            var returnFromSupply=SteadyField();
            yield return Click(Action.MapLayer,(int)MapLayer.Supply);
            yield return PointFor(new Vector2(8,24));
            Save("SupplyOverview");
            var survey=SteadyField();
            yield return Click(Action.Menu);
            survey("Pause over Supply");
            yield return Click(Action.Options);
            survey("Settings over Supply");
            yield return Escape();
            yield return Escape();
            survey("Return to Supply");
            Require(hud.SupplyOpen && !field.Modal ? null : "Menu closed the supply chart");
            var center=hud.ControlCenter(Action.Map);
            var sample=center+new Vector2(131,0);
            float extent=Vector2.Distance(hud.ToMap(center),hud.ToMap(sample));
            yield return PointFor(center,.1f);
            survey("Scroll carried out of the Supply menu");
            yield return PointFor(center,rig.ReverseWheel ? 1 : -1);
            Require(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))>extent ? null : "Fresh wheel missed Supply");
            yield return Click(Action.SupplyZoom,0);
            Require(Vector2.Distance(hud.ToMap(Overhead(post.Position)),post.Position)<.05f?
                null:"Supply map and field positions disagree");
            var fieldFocus=rig.Focus;
            var mapCenter=hud.ToMap(center);
            yield return HoldKeys(6,Key.D);
            yield return HoldKeys(1);
            Require(hud.ToMap(center).x>mapCenter.x && rig.Focus==fieldFocus?null:"Map pan moved the field camera");
            yield return Click(Action.SupplyZoom,0);
            yield return Click(Action.SupplyView,0);
            yield return Click(Action.SupplyView,1);
            Save("SupplyLabels");
            yield return Click(Action.SupplyView,0);
            yield return Click(Action.SupplyView,1);
            yield return Click(Action.SupplyZoom,-1);
            Require(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))>extent?null:"Supply zoom did not move the map");
            yield return Click(Action.SupplyZoom,3);
            Require(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))>extent*2?null:"District locator did not zoom out");
            Save("SupplyDistrict");
            yield return Click(Action.SupplyZoom,0);
            yield return Click(Action.SupplyZoom,-1);
            var ground=hud.ToMap(center);
            var pan=center+new Vector2(245,-232);
            yield return Drag(pan,pan+new Vector2(-60,0));
            Require((ground-hud.ToMap(center)).sqrMagnitude>1?null:"Supply drag did not pan");
            yield return Click(Action.SupplyZoom,0);
            Require(Mathf.Abs(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))-extent)<.01f?null:"Fit all failed to restore supply map scale");
            yield return Click(Action.SupplyUnit,hauler.Id);
            yield return Click(Action.SupplySite,f.Sites.IndexOf(post));
            Require(game.SupplyFor(hauler)==null?null:"Inspecting an outpost dispatched a truck");
            int postId=f.Sites.IndexOf(post);
            yield return Click(Action.Route,postId);
            Require(post.Priority==Urgency.Paused && !hud.HasPanelControl(Action.QuickSupply,0)?null:"Paused road still offered dispatch");
            yield return Click(Action.Route,postId);
            Require(post.Priority==Urgency.Normal?null:"Cannot resume road deliveries");
            yield return Click(Action.QuickSupply);
            Require(game.SupplyFor(hauler)?.Destination==post ? null : "Failed to assign truck to ring");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyMap");
            var assigned=game.SupplyFor(hauler);
            int assignedTicket=hauler.SupplyTicket;
            yield return Click(Action.EditSupply);
            Require(!hud.HasPanelControl(Action.QuickSupply,0)?null:"Replacing an unchanged route would lose delivery history");
            yield return Click(Action.SupplyUnit,sniper.Id);
            Require(game.SupplyFor(hauler)==assigned?null:"Inspecting a route replaced its current assignment");
            yield return Click(Action.CancelSupply);
            Require(game.SupplyFor(hauler)==assigned?null:"Cancelling a draft detached the truck");
            yield return Click(Action.EditSupply);
            yield return Click(Action.SupplyUnit,sniper.Id);
            yield return Click(Action.MapLayer,(int)MapLayer.Supply);
            Require(hud.HasPanelControl(Action.QuickSupply,0)?null:"Active Supply tab reset the draft");
            var empty=pan;
            while (empty.x>center.x && hud.Hit(empty,out _).action!=Action.Map) empty.x-=16;
            yield return PointFor(empty,left:true);
            yield return PointFor(empty-Vector2.right*32,left:true);
            Require(field.DraggingMap ? null : "Supply pan did not capture the draft map");
            yield return Escape();
            yield return PointFor(empty);
            Require(!field.DraggingMap && hud.SupplyOpen && hud.HasPanelControl(Action.QuickSupply,0) &&
                game.SupplyFor(hauler)==assigned && rig.Focus==fieldFocus ?
                null : "Escaping a Supply pan discarded the reroute draft or moved the field");
            yield return Escape();
            Require(hud.SupplyOpen && game.SupplyFor(hauler)==assigned && hud.HasPanelControl(Action.EditSupply,0)
                ?null:"Escape should discard only the route preview");
            yield return Click(Action.SupplyView,2);
            Require(Vector2.Distance(hud.ToMap(center),hauler.Position)<.2f?null:"Follow missed the selected truck");
            yield return Click(Action.SupplyZoom,0);
            yield return Click(Action.SupplyZoom,-1);
            yield return Drag(Overhead(hauler.Position),pan);
            Require(game.SupplyFor(hauler)==assigned && !hud.HasPanelControl(Action.QuickSupply,0)?
                null:"A missed drop changed the truck route");
            yield return PointFor(hud.ControlCenter(Action.SupplyUnit,hauler.Id),0,true);
            // Overlapping pins are displaced and linked back to their ground position.
            var recipient=hud.ControlCenter(Action.SupplyUnit,sniper.Id);
            yield return PointFor(recipient,0,true,frames:2);
            Save("SupplyDrag");
            yield return PointFor(recipient,frames:2);
            Require(game.SupplyFor(hauler)==assigned && hud.HasPanelControl(Action.QuickSupply,0)?
                null:"A truck drop should preview its new assignment");
            Save("SupplyReroute");
            yield return Click(Action.QuickSupply);
            Require(game.SupplyFor(hauler)?.Target==sniper ? null : "Failed to resupply moving group");
            yield return ResizeSurvey();
            var compactMap=CaptureBuffer(844,390);
            CaptureTarget(compactMap);
            yield return SaveAfter(5,"SupplyNarrow",compactMap);
            foreach (var (control,slot) in new[] {
                (Action.MapLayer,(int)MapLayer.Control),(Action.MapLayer,(int)MapLayer.Supply),
                (Action.SupplyZoom,0),(Action.SupplyView,0),(Action.SupplyView,1) })
                Require(hud.ButtonHit(control,slot,out _) ?
                    null : $"Covered supply control {control} {slot} at 844 × 390");
            Require(Vector2.Distance(hud.ToMap(Overhead(post.Position)),post.Position)<.05f?
                null:"Supply map shifted on resize");
            hud.RouteAction(Action.CancelSupply,assignedTicket);
            Require(game.SupplyFor(hauler)?.Target==sniper ? null : "Old Detach cancelled the replacement trip");
            yield return null;
            yield return Click(Action.CancelSupply,hauler.SupplyTicket);
            Require(game.SupplyFor(hauler)==null ? null : "Failed to detach truck");
            yield return HoldKeys(1,Key.D);
            EndCapture(compactMap);
            yield return ActFor(Action.Chart,frames:5);
            returnFromSupply("Exit Supply while resizing with a held pan key");
            yield return HoldKeys(1);

            foreach (var step in CheckPostDelivery(f,post,sniper,hauler,starter)) yield return step;
            foreach (var step in CheckSupplyFleet(f,post,sniper,hauler,center)) yield return step;
            Require(game.ResidentLog==null ? null : "Enemy dispatches exposed during play");
            game.DeclareWinner(1);
            yield return Frames(4);
            while (field.Holding) yield return null;
            Require(field.Menu==Panel.Report && game.ResidentLog!=null ? null : "Missing after-action report");
            Save("DispatchReport");

            // A home order for a line squad must bring all six on foot, without the outpost's standing orders.
            field.Restart(game.Rules);
            FirstDeliveries(1);
            yield return ActFor(Action.Recruit);
            Save("Recruit");
            field.Act(Action.Buy,(int)Role.Line);
            if (game.Company.Queue.Count!=1) throw new Exception("Missing production order");
            game.AdvanceSeconds(Skirmish.Duration(Role.Line));
            field.Act(Action.Group,game.Groups.Count-1);
            var group=field.First;
            if (group==null || group.Role!=Role.Line || !game.Sections(1)[group.Id].Leader.Walking || group.People.Length!=6)
                throw new Exception("Recruitment should bring a six-person squad onto the field");
        }

        static IEnumerable CheckPostDelivery(Force f,Site post,Group sniper,Group hauler,Group starter)
        {
            yield return Click(Action.Outpost,f.Sites.IndexOf(post));
            yield return Click(Action.SupplyPost,f.Sites.IndexOf(post));
            var trip=game.SupplyFor(hauler);
            Require(!hud.ExpandedMap && trip?.Destination==post && game.SupplyFor(starter)==null ?
                null : "One-click dispatch missed the post or took the held truck");
            Save("SupplySent");
            yield return Click(Action.SupplyPost,f.Sites.IndexOf(post));
            Require(hud.ExpandedMap && game.SupplyFor(hauler)==trip ?
                null : "Inspecting the active route changed it");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyPreview");
            // A vehicle now has to drive around the ring to the unloading bay.
            game.AdvanceUntil(60*Production.TicksPerSecond,()=>trip.Delivered!=0);
            Require(trip.Delivered>0 && post.Ammo>0?null:$"Assigned field truck did not supply the selected outpost: {trip.Status} at {game.Sections(1)[hauler.Id].Position} to {trip.Bay}, destination {post.Position}, pickup {trip.Source.Position}, stock {post.Ammo}/{post.Goal}, aboard {game.Sections(1)[hauler.Id].Reserve}");
            game.AdvanceUntil(100,()=>!(game.ReportedStores(post)<post.Goal));
            Require(game.ReportedStores(post)>=post.Goal && trip.Delivered>0?null:"Stock report never reached Supply");
            yield return SaveAfter(4,"SupplyDelivery");
            yield return Click(Action.PinLayer,(int)MapLayer.Supply);
            Require(!hud.ExpandedMap && hud.FieldLayer==MapLayer.Supply?null:"Failed to overlay supply on the field");
            Require(Mathf.Abs(lens.orthographicSize*2-rig.Span)<.01f && lens.transform.forward.y>-.99f?
                null:"Closing Supply left the camera overhead");
            yield return PointFor(new Vector2(8,24),frames:8);
            var pinnedMap=hud.ControlCenter(Action.Map);
            Save("SupplyField");
            yield return ChooseLayer(Action.PinLayer);
            Require(hud.FieldLayer==MapLayer.Field && hud.ControlCenter(Action.Map)==pinnedMap ?
                null : "Unpinning supply failed or shifted the minimap");
            game.CancelSupply(hauler);
            yield return null;
            int issued=sniper.Issued;
            field.Act(Action.Group,sniper.Id);
            var point=hud.ControlCenter(Action.Outpost,f.Sites.IndexOf(post));
            yield return PointFor(point,frames:2);
            var right=new LowLevel.MouseState { position=point };
            InputSystem.QueueStateEvent(mouse,right.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            yield return PointFor(point);
            Require(sniper.Issued>issued && sniper.Target==post.Host.Id ? null : "Right-click did not send the selected team to the post");
        }

        static IEnumerable CheckSupplyFleet(Force f,Site post,Group sniper,Group hauler,Vector2 center)
        {
            // A forward base contributes an automatic truck independently of the player fleet.
            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward!=null && game.AdvanceUntil(40,()=>forward.Truck!=null)?null:"No automatic supply truck at forward base");
            Require(game.AdvanceUntil(500,()=>forward.Truck.Supply is { Stage:SupplyStage.Delivering }) &&
                forward.Truck.Supply.Destination==forward && forward.Truck.Reserve>0?null:"No automatic load left the yard");
            yield return ActFor(Action.MapLayer,(int)MapLayer.Supply);
            yield return Click(Action.SupplySite,f.Sites.IndexOf(forward));
            Require(game.SupplyFor(hauler)==null && game.ReportedStores(forward)==0?null:"Inspecting inbound freight credited it early");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyInbound");

            // Two trucks can have the same destination. The roster and
            // controls must still refer to the particular vehicle clicked.
            int secondId=game.Groups.Count;
            Require(game.Enqueue(Role.Hauler));
            game.AdvanceUntil(1300,()=>game.Groups.Count!=secondId && game.CanHaul(game.Groups[secondId]));
            Require(game.Groups.Count>secondId && game.CanHaul(game.Groups[secondId])?null:"Second truck did not arrive");
            var secondTruck=game.Groups[secondId];
            Require(game.AssignSupply(hauler,f.Sites[0],post));
            Require(game.AssignSupply(secondTruck,f.Sites[0],post));
            yield return null;
            yield return Click(Action.SupplyStep,0);
            yield return Click(Action.SupplyUnit,hauler.Id);
            Require(hud.HasPanelControl(Action.CancelSupply,hauler.SupplyTicket)?null:"First truck did not open");
            yield return Click(hud.ControlCenter(Action.SupplyUnit,secondTruck.Id),sameFrame:true);
            Require(hud.HasPanelControl(Action.CancelSupply,secondTruck.SupplyTicket) &&
                game.SupplyFor(hauler)?.Destination==post && game.SupplyFor(secondTruck)?.Destination==post
                ? null : "Fast tap missed the second truck or changed a delivery");
            yield return PointFor(new Vector2(8,24));
            Save("SupplyFleet");
            yield return Click(Action.CancelSupply,secondTruck.SupplyTicket);
            Require(game.SupplyFor(secondTruck)==null && game.SupplyFor(hauler)?.Destination==post?
                null:"Detaching one truck changed another line");
            // A truck only drives to a team that has reported a need. Any
            // team within reach of a stocked site refills itself every
            // half second, so walk the team clear of every site first,
            // then empty it: the truck gets a real drive to track.
            var shooters=game.Sections(1)[sniper.Id];
            var driver=game.Sections(1)[secondTruck.Id];
            int clear=game.Company.ResupplyReach+game.Company.TruckReach;
            bool Clear(Vector2 at)
            {
                if (at.x<8 || at.y<8 || at.x>game.Map.Size.Width-8 || at.y>game.Map.Size.Height-8) return false;
                foreach (var site in f.Sites) if (!site.Lost && (site.Position-at).magnitude<clear) return false;
                return true;
            }
            var away=(post.Position-f.Sites[0].Position).normalized;
            Vector2? camp=null;
            for (int turn=0;turn<8 && camp==null;turn++)
            {
                var dir=(Vector2)(Quaternion.Euler(0,0,turn*45)*away);
                var at=post.Position+dir*(clear+30);
                if (Clear(at) && game.Move(sniper,at)) camp=at;
            }
            Require(camp!=null?null:$"No open ground {clear+30} m from {post.Name} clear of every site");
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>!(sniper.EnRoute || (shooters.Position-camp.Value).magnitude>12));
            string Trip()
            {
                var l=game.SupplyFor(secondTruck);
                var (stock,capacity)=sniper.ReportedSupply;
                return $"truck {l?.Stage}/{l?.Why} at {driver.Position} cargo {driver.Reserve}/{driver.Capacity}, pickup {l?.Source?.Name} {l?.Source?.Ammo}, "+
                    $"team at {shooters.Position} (camp {camp}) reported {stock}/{capacity} reserve {shooters.Reserve} en route {sniper.EnRoute}, "+
                    $"gap {(driver.Position-shooters.Position).magnitude:F1} m, tick {game.Ticks}";
            }
            Require(Clear(shooters.Position)?null:"Team never reached open ground: "+Trip());
            shooters.Reserve=0;
            foreach (var p in shooters.People) if (p!=null) p.Ammo=0;
            game.AdvanceUntil(30*Production.TicksPerSecond,()=>Group.LowSupply(sniper.ReportedSupply.stock,sniper.ReportedSupply.capacity));
            Require(Group.LowSupply(sniper.ReportedSupply.stock,sniper.ReportedSupply.capacity)?null:"Emptied team never reported low stores: "+Trip());
            Require(game.AssignSupply(secondTruck,f.Sites[0],null,sniper));
            var setOff=driver.Position;
            game.AdvanceUntil(60*Production.TicksPerSecond,()=>!((driver.Position-setOff).magnitude<8));
            Require((driver.Position-setOff).magnitude>=8?null:"Truck never set off for the emptied team: "+Trip());
            // Tracking needs at least the next 24 ticks of driving left.
            Require((driver.Position-shooters.Position).magnitude>game.Company.TruckReach+8?null:"Truck already beside the team before tracking: "+Trip());
            // The ticks above ran between the view update and the canvas pass.
            // Project the new truck pose before reading its pin, then click that exact spot.
            yield return Laid();
            var pin=hud.ControlCenter(Action.SupplyUnit,secondTruck.Id);
            yield return Click(pin);
            Require(hud.HasPanelControl(Action.CancelSupply,secondTruck.SupplyTicket)?null:
                $"Second truck at {pin} did not open its trip, now {hud.ControlCenter(Action.SupplyUnit,secondTruck.Id)}; "+Trip());
            yield return Click(Action.SupplyView,2);
            var tracked=hud.ToMap(center);
            var started=driver.Position;
            game.AdvanceTicks(24);
            yield return Frames(3);
            float panned=Vector2.Distance(hud.ToMap(center),tracked),off=Vector2.Distance(hud.ToMap(center),field.View.Member(secondTruck,0).Ground());
            Require(panned>1 && off<.35f?
                null:$"Tracking did not follow a moving field truck: view moved {panned:F2} m, {off:F2} m off the truck, truck drove {(driver.Position-started).magnitude:F1} m; "+Trip());
            yield return PointFor(new Vector2(8,24));
            Save("SupplyTracking");
            yield return Click(Action.SupplyZoom,2);
            Require(hud.OverChart(Overhead(sniper.Position)) && hud.OverChart(Overhead(secondTruck.Position))?
                null:"Trip framing left the truck or recipient outside the map");
            yield return ActFor(Action.Chart);
            Require(!hud.ExpandedMap ? null : "Supply map still open at match end");
            yield return ActFor(Action.MapLayer,(int)MapLayer.Supply);
            yield return Click(Action.PinLayer,(int)MapLayer.Supply);
            var delivery=game.SupplyFor(secondTruck);
            Require(hud.FieldLayer==MapLayer.Supply && delivery?.Target==sniper &&
                delivery.Stage==SupplyStage.Delivering && delivery.Delivered==0
                ? null : "No active delivery on the field: "+Trip());
            yield return FirstLeg(secondTruck,"SupplyFirstLeg");
            yield return ActFor(Action.Group,secondTruck.Id,frames:3);
            Require(field.First==secondTruck && hud.FieldLayer==MapLayer.Supply ? null : "Truck selection lost the overlay");
            Save("SupplyFirstLegSelected");
            field.Act(Action.PinLayer);
            // X belongs to the visible truck card, even with its recipient selected underneath.
            field.Act(Action.Group,sniper.Id);
            yield return ActFor(Action.MapLayer,(int)MapLayer.Supply);
            yield return Click(Action.SupplyStep,0);
            yield return Click(Action.SupplyUnit,secondTruck.Id);
            int teamIssued=sniper.Issued,truckIssued=secondTruck.Issued,heldCargo=driver.Reserve;
            var otherRoute=game.SupplyFor(hauler);
            yield return Click(Action.SupplyStep,2);
            yield return PressKey(Key.X);
            Require(hud.SupplyOpen && field.First==sniper && sniper.Issued==teamIssued && game.SupplyFor(secondTruck)==delivery
                ? null : "Hold on a destination changed the field selection or its delivery");
            yield return Click(Action.SupplyStep,0);
            yield return PressKey(Key.X);
            Require(hud.SupplyOpen && hud.HasPanelControl(Action.SupplyView,2) && field.First==sniper && sniper.Issued==teamIssued &&
                secondTruck.Issued==truckIssued+1 && secondTruck.Order==Intent.Hold && game.SupplyFor(secondTruck)==null &&
                driver.Reserve==heldCargo && game.SupplyFor(hauler)==otherRoute ? null : "Hold did not isolate the inspected truck");
            yield return Escape();
            yield return PressKey(Key.X);
            Require(!hud.ExpandedMap && sniper.Issued==teamIssued+1 && sniper.Order==Intent.Hold && secondTruck.Issued==truckIssued+1
                ? null : "Field Hold did not recover after closing Supply");
        }

        static IEnumerator CheckService()
        {
            game.Company.Supplies=1000;
            game.Company.Personnel=60;
            int initialCount=game.Own.Count;
            yield return OpenSupport();
            yield return PressKey(Key.Digit2);
            yield return PressKey(Key.Digit1);
            var orders=game.Company.Queue;
            field.Act(Action.Fleet,(int)Role.Hauler);
            Require(orders.Count==2 && orders[0].Role==Role.Ambulance && orders[1].Role==Role.Hauler &&
                !orders[1].Fleet && !hud.HasPanelControl(Action.Fleet,(int)Role.Hauler) ?
                null : "Support shortcuts or a stale convoy click changed the two field orders");
            yield return Click(Action.Delivery);
            yield return Click(Action.Fleet,(int)Role.Hauler);
            Require(orders.Count==3 && orders[2].Fleet && orders[2].Waiting && orders[2].Source==game.Sites[0] &&
                game.Company.Reserved==2 ? null : "HQ upgrade displaced a field order or used a unit slot");
            yield return OpenSupport();
            game.AdvanceUntil(56*Production.TicksPerSecond,()=>game.Own.Count>=initialCount+2);
            if (game.Own.Count!=initialCount+2 || game.Company.Queue.Count!=1)
                throw new Exception($"FOB did not dispatch orders: {game.Own.Count} groups, {string.Join(", ",game.Company.Queue.Select(item=>$"{item.Role}: left {item.Left} blocked {item.BlockedSince}"))}");
            rig.Frame(game.Own.Depot.Position);
            yield return SaveAfter(30,"SupportOrders");
            PressRight(hud.ControlCenter(Action.Buy,(int)Role.Hauler));
            yield return null;
            yield return PointFor(new Vector2(690,430));
            Require(orders.Count==1 && orders[0].Fleet ? null : "Truck card refunded the HQ upgrade");
            field.Act(Action.Build);
            field.Act(Action.Tab,1);
            yield return ActFor(Action.Blueprint,(int)Works.MGNest);
            float yaw=field.BuildYaw;
            yield return HoldKeys(1,Key.R);
            SendKeys();
            yield return Frames(5);
            Require(field.Mode==Tool.Build && Mathf.Abs(Mathf.DeltaAngle(yaw,field.BuildYaw)-90)<.1f ? null : "Nest preview did not rotate");
            Save("Facing");
            field.Act(Action.Back);
            yield return ActFor(Action.Recruit);
            Save("Specialists");
            yield return SiteOrders();
        }

        // -check-docks [-capture-detail] [-dock-cases Base,Post,...].
        // Each run starts a fresh match. The frame number in the trace is
        // the corresponding 20 fps video frame, at twice game speed.
        static IEnumerator DockReview()
        {
            const string cases="Base,Struck,Rotated,Depot,Partial,Parked,Late,Closed,Post,Relay,Assigned,Pickup,Pause,Busy,Pair,Nearby,Flat,Short,Long";
            var selected=(Value("-dock-cases") ?? cases).Split(',');
            Require(selected.All(cases.Split(',').Contains) ? null : "Unknown dock case");
            int pace=Time.captureFramerate;
            Time.captureFramerate=20;
            foreach (var name in selected)
            {
                Fresh(new MatchRules(BattleMode.Conquest,
                    alderFaction:Enum.Parse<Faction>(Value("-army") ?? nameof(Faction.Union))));
                yield return null;
                yield return CleanView();
                yield return DockTrip(name);
            }
            Time.captureFramerate=pace;
        }

        static IEnumerator DockTrip(string name)
        {
            var f=game.Company;
            var roads=game.Map.Routes;
            var yard=f.Sites[0];
            yard.Ammo=name=="Partial" ? 45 : 720;
            bool drive=name is "Flat" or "Short" or "Long";
            bool ordered=name is "Assigned" or "Pickup" or "Pause" or "Busy" or "Pair" or "Nearby";
            Site Build(Works type,Vector2 offset,float yaw=0)
            {
                var at=game.FindSite(f,type,f.Yard+offset,yaw,4);
                Require(at.HasValue ? null : name+" has no plot for "+type);
                var job=new Assignment { Type=type,Side=f.Side,Start=at.Value,End=at.Value,Yaw=yaw };
                game.Map.ClearGrowth(job,game.Ticks);
                game.Complete(job);
                return f.Sites.Last();
            }

            Site site=null,baseSite=null;
            Section run=null,truck=null,other=null,parked=null;
            Vector2 goal,preferred;
            if (drive)
            {
                var leg=Vector2.right*16;
                var center=game.OpenField(Vector2.right,q=>roads.Cruise(q-leg,q+leg));
                goal=center+leg;
                preferred=center;
                var cut=Vector2.up*(name=="Short" ? 4 : 40);
                if (name!="Flat") game.Map.Excavate(center-cut,center+cut);
                truck=game.StageCheck(1,Role.Hauler,center-leg);
                Require(game.Move(game.Groups[truck.Id],goal) ? null : name+" refused move");
            }
            else
            {
                if (name is "Post" or "Relay")
                {
                    baseSite=game.Prebuild(Works.ForwardBase);
                    site=Build(Works.Outpost,new Vector2(50,8));
                    game.SetPriority(site,name=="Post" ? Urgency.Normal : Urgency.Paused);
                }
                else
                {
                    // An outpost is full after one truck. Two need a place that takes both loads.
                    var type=name is "Depot" or "Pair" ? Works.Depot : ordered ? Works.Outpost : Works.ForwardBase;
                    site=Build(type,new Vector2(50,8),name=="Rotated" ? 45 : 0);
                }
                goal=site.Position;
                var served=baseSite ?? site;
                if (!ordered) Require(game.AdvanceUntil(40,()=>served.Truck!=null) ? null : name+" has no truck of its own");
                run=ordered ? null : served.Truck;
                Require(game.DropPoint(site,out preferred) ? null : name+" has no free bay");
                if (name is "Parked" or "Busy")
                {
                    parked=game.StageCheck(1,Role.Hauler,preferred,"Parked");
                    parked.Reserve=parked.Capacity;
                }
                if (ordered)
                {
                    Section Assign(Vector2 origin,string call)
                    {
                        Require(roads.Nearest(origin,Travel.Wheel,out var start) ? null : "No starting space");
                        var team=game.StageCheck(1,Role.Hauler,start,call);
                        team.Reserve=name=="Pickup" ? 0 : team.Capacity;
                        Require(game.AssignSupply(game.Groups[team.Id],yard,site));
                        return team;
                    }
                    var start=name=="Nearby" ? goal+Vector2.up*16 :
                        f.Yard+(name=="Pickup" ? new Vector2(28,-15) : new Vector2(16,10));
                    truck=Assign(start,"First");
                    if (name=="Pair") other=Assign(f.Yard+new Vector2(16,-6),"Second");
                }
            }

            var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Footage"));
            Directory.CreateDirectory(folder);
            using var log=new StreamWriter(Path.Combine(folder,"Dock"+name+".tsv"));
            using var film=DetailFilm.Open("Dock"+name);
            log.WriteLine("frame\ttick\ttruck\tx\ty\tstate\tcargo\tstock\tbayX\tbayY\tgoalX\tgoalY\tpreferredX\tpreferredY\ttrench\tdistance\tparkX\tparkY\tsource\tdelivered\tbaseStock\tdestination\thomeX\thomeY\tchanged\tfaceX\tfaceY\tbacking");
            bool changed=false;
            Vector2 Position() => (truck ?? run).Position;
            // Back at the yard with nothing more to bring.
            bool Rests() => run.Supply is { Stage:SupplyStage.Waiting };
            // Count actual changes of travel direction, including brief corrections.
            var motion=new (Vector2 at,int direction,int changes)[2];
            void Sample(int frame,Section team)
            {
                var line=team.Supply;
                var pos=team.Position;
                var bay=line?.Bay;
                var state=line?.Status ?? (ordered ? "Detached" : "Move");
                var cargo=team.Reserve;
                var face=team.Leader.Facing;
                bool backing=team.Leader.Backing;
                if (name is "Pair" or "Nearby")
                {
                    int i=team==truck ? 0 : 1;
                    var last=motion[i];
                    float travel=Vector2.Dot(pos-last.at,face);
                    int direction=frame==0 || Mathf.Abs(travel)<.002f ? last.direction : Math.Sign(travel);
                    int changes=last.changes+(last.direction*direction<0 ? 1 : 0);
                    if (changes>(name=="Pair" ? 1 : 3))
                        throw new InvalidOperationException($"{name} {team.Call} needed {changes} direction changes at tick {game.Ticks}");
                    motion[i]=(pos,direction,changes);
                }
                var stock=site?.Ammo ?? 0;
                var distance=Vector2.Distance(pos,goal);
                log.WriteLine(FormattableString.Invariant($"{frame}\t{game.Ticks}\t{team.Call}\t{pos.x:F3}\t{pos.y:F3}\t{state}\t{cargo}\t{stock}\t{bay?.x:F3}\t{bay?.y:F3}\t{goal.x:F3}\t{goal.y:F3}\t{preferred.x:F3}\t{preferred.y:F3}\t{roads.InTrench(pos)}\t{distance:F3}\t{parked?.Position.x:F3}\t{parked?.Position.y:F3}\t{line?.Source.Name ?? yard.Name}\t{line?.Delivered ?? 0}\t{baseSite?.Ammo}\t{line?.Destination?.Name}\t{line?.Source.Position.x:F3}\t{line?.Source.Position.y:F3}\t{changed}\t{face.x:F4}\t{face.y:F4}\t{backing}"));
            }
            field.Act(Action.Speed,2);
            field.Act(Action.Pause);
            // Four minutes for a round trip, two ticks a frame. Each load that arrives gives time for the next, up to a full base.
            const int trip=2400;
            int finish=trip,frame=0,brought=0;
            bool arrived=false;
            Vector2? preferredBase=null;
            for (;frame<=finish;frame++)
            {
                if (!ordered && !drive) run=(baseSite ?? site).Truck ?? run;
                var at=Position();
                if (!changed && name is ("Late" or "Closed") && run.Supply is { Stage:SupplyStage.Delivering, Bay: Vector2 chosen } && (at-chosen).magnitude<27)
                {
                    if (name=="Late") parked=game.StageCheck(1,Role.Hauler,chosen,"Parked");
                    else roads.Block(chosen,3,Travel.Wheel);
                    if (parked!=null) parked.Reserve=parked.Capacity;
                    changed=true;
                }
                // Lost with one skid halfway across. Film the wreck until its replacement is at the yard.
                if (name=="Struck" && !changed && site.Ammo>=Skirmish.Load/2)
                {
                    run.Leader.Wound(false,game.Ticks,1000);
                    changed=true;
                }
                if (name=="Relay" && baseSite.Ammo==0 && run.Supply is { Stage:SupplyStage.Delivering, Bay: { } first }) preferredBase=first;
                if (name=="Relay" && !changed && preferredBase.HasValue && baseSite.Ammo>0 && Rests())
                {
                    roads.Block(preferredBase.Value,3,Travel.Wheel);
                    game.SetPriority(site,Urgency.Normal);
                    changed=true;
                }
                // Stopping a route is a detach; sending it again resumes the trip.
                if (name=="Pause")
                {
                    if (frame==40) game.CancelSupply(game.Groups[truck.Id]);
                    if (frame>=40 && frame<110)
                        Require(truck.Supply==null && truck.Reserve==truck.Capacity && site.Ammo==0
                            ? null : $"Detached truck kept a route or transferred cargo at frame {frame}");
                    if (frame==110) Require(game.AssignSupply(game.Groups[truck.Id],yard,site));
                }
                Sample(frame,truck ?? run);
                if (other!=null)
                {
                    Sample(frame,other);
                    // A successful stock transfer can hide a collision halfway through the turn.
                    float Yaw(Section s) => Mathf.Atan2(s.Leader.Facing.x,s.Leader.Facing.y)*Mathf.Rad2Deg;
                    if (Footprint.Overlap(at,Yaw(truck),2.6f,8.4f,other.Position,Yaw(other),2.6f,8.4f,.05f))
                        throw new InvalidOperationException($"Trucks overlapped while docking at tick {game.Ticks}");
                }
                var shown=field.View.FilmPosition((truck ?? run).Leader);
                if (other!=null) rig.Frame(Vector2.MoveTowards((shown+field.View.FilmPosition(other.Leader))*.5f,goal,2.5f),22);
                else rig.Frame(Vector2.MoveTowards(shown,goal,Mathf.Min(6,Vector2.Distance(shown,goal)*.5f)),14);
                film?.Write();
                if (frame%100==0) log.Flush();
                if (!arrived)
                {
                    int loads=((site?.Ammo ?? 0)+(baseSite?.Ammo ?? 0))/Skirmish.Load;
                    if (loads>brought)
                    {
                        brought=loads;
                        finish=frame+trip;
                    }
                    arrived=drive ? (at-goal).magnitude<1 :
                        ordered ? truck.Supply?.Delivered>0 && (other==null || other.Supply?.Delivered>0) :
                        name=="Struck" ? changed && run.Leader.Mobile :
                        site.Ammo>0 && Rests();
                    if (arrived) finish=Mathf.Min(finish,frame+(ordered ? 60 : 20));
                }
                yield return null;
            }
            Require(arrived ? null : $"Dock {name} did not complete at {Position()}, stock {site?.Ammo}, state {(truck ?? run).Supply?.Status}");
            if (name is "Pair" or "Nearby")
                for (int i=0;i<(other==null ? 1 : 2);i++)
                    if (motion[i].direction!=-1 || (i==0 ? truck : other).Supply.Delivered==0)
                        throw new InvalidOperationException($"{name} truck {i+1} did not reverse in and unload");
            if (name=="Relay" && (!changed || baseSite.Ammo<=0 || site.Ammo<=0 || !Rests()))
                throw new InvalidOperationException($"Relay missed a delivery or return after the bay closed at tick {game.Ticks}");
            Debug.Log($"DOCK {name} frames={frame} ticks={game.Ticks} stock={site?.Ammo} state={(truck ?? run).Supply?.Status} changed={changed}");
        }

        // Three vehicles passing a new trench in the opening view.
        static IEnumerator Depot()
        {
            var home=game.Map.Layout.home;
            var line=BaseTrench();
            Require(game.Commission(Works.Trench,line[0],line,0,null,false));
            var trench=game.WorksInProgress[^1];
            var trucks=new[]{ game.StageCheck(1,Role.Hauler,home+new Vector2(14,-10)), game.StageCheck(1,Role.Ambulance,home+new Vector2(-12,8)),
                game.StageCheck(1,Role.Hauler,home+new Vector2(10,12)) };
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>trench.Dug!=0);
            Require(trench.Dug>0 ? null : "Direct trench order did not start");
            var stops=new[]{ home+new Vector2(24,-12), home+new Vector2(-18,14), home+new Vector2(14,20), home+new Vector2(-12,-18) };
            int leg=0, nextLeg=game.Ticks;
            void Shuttle()
            {
                if (game.Ticks<nextLeg) return;
                for (int i=0;i<trucks.Length;i++) game.Move(game.Groups[trucks[i].Id],stops[(leg+i)%stops.Length]);
                ++leg;
                nextLeg=game.Ticks+160;
            }
            rig.Frame(Vector2.Lerp(home,line[0],.5f));
            yield return Recording("Depot",30*24,240,Shuttle);
        }

        static IEnumerator SiteOrders()
        {
            var game=field.Game;
            var f=game.Own;
            if (!field.Paused) field.Act(Action.Pause);
            hud.Fold();
            var home=f.Sites[0];
            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward!=null && game.AdvanceUntil(40,()=>forward.Truck!=null) ? null : "Missing second supply base");
            const int truck=(int)Role.Hauler;
            IEnumerator Open(Site site,bool left=false)
            {
                rig.Frame(site.Position-rig.Right*(left?28*lens.aspect*.31f:0),28);
                yield return PointFor(new Vector2(8,24),frames:8);
                var steady=SteadyField();
                int id=f.Sites.IndexOf(site);
                var depot=f.Depot;
                var rally=game.OpenField(Vector2.right,district:true);
                Require(game.SetRally(rally) ? null : "Could not set an arrival point");
                yield return Click(Action.Base,id);
                Require(hud.OpenPanel==Action.Base && hud.Station==site && f.Depot==depot &&
                    game.HasRally && game.Rally==rally && hud.Inset==0 ? null : "Base inspection changed deployment");
                if (site!=depot)
                {
                    if (site==forward)
                    {
                        var previous=f.Queue[^1];
                        int count=f.Queue.Count, people=f.Personnel;
                        float balance=f.Supplies;
                        yield return Click(Action.AddSupplyTruck,id);
                        Require(f.Queue.Count==count+1 && f.Queue[^1].Source==home && f.Queue[^1].Destination==forward &&
                            f.Depot==depot && game.HasRally && game.Rally==rally ? null : "Supplying a base changed deployment or missed its route");
                        yield return CancelRow(Action.AddSupplyTruck,id);
                        Require(f.Queue.Count==count && f.Queue[^1]==previous && f.Supplies==balance && f.Personnel==people ?
                            null : "Supply refund cancelled a manual truck or kept its cost");
                    }
                    yield return Click(Action.Muster,id);
                    Require(f.Depot==site && !game.HasRally ? null : "Explicit muster did not switch the base and clear rally");
                }
                else game.ClearRally();
                steady(site.Name);
                var row=hud.ControlCenter(Action.Buy,truck);
                Require((row.x<lens.pixelWidth*.5f)==left && !hud.Exposed(new Vector3(row.x,row.y,1)) ?
                    null : "Station orders did not block the expected edge");
                Require(hud.HasPanelControl(Action.Fleet,truck)==(site==home) ? null : "Convoy offered at the wrong base");
            }
            IEnumerator CancelRow(Action row,int id=truck)
            {
                var at=hud.ControlCenter(row,id);
                yield return RightClick(at);
            }
            yield return Open(home);
            var truckButton=hud.ControlCenter(Action.Buy,truck);
            yield return FrameFor(home.Position+Vector2.right*9,19,1);
            Require(hud.ControlCenter(Action.Buy,truck)==truckButton ? null : "Panning moved base purchases");
            yield return FrameFor(home.Position,28,1);
            var supplies=f.Supplies;
            int staff=f.Personnel, fleet=game.Inbound.Fleet, interval=game.Inbound.Interval;
            var convoy=f.Queue.Single();
            Require(convoy.Fleet ? null : "Expected the main convoy on order");
            yield return CancelRow(Action.Fleet);
            Require(f.Queue.Count==0 && f.Supplies==supplies+convoy.Cost && f.Personnel==staff+convoy.Staff ?
                null : "Convoy refund did not restore its cost");
            Save("SiteMuster");
            yield return Click(Action.Fleet,truck);
            Require(f.Queue.Count==1 && f.Queue[0].Fleet && f.Queue[0].Source==home &&
                f.Supplies==supplies && f.Personnel==staff ? null : "Convoy and field truck orders were mixed");
            yield return PointFor(hud.ControlCenter(Action.Buy,truck));
            Save("SiteMain");
            yield return CompactStation("SiteMainNarrow",Action.Buy,truck);
            // Refunding at home must leave the newer truck at another base intact.
            yield return Click(Action.Buy,truck);
            Require(f.Queue.Count==2 && f.Queue[^1].Source==home && !f.Queue[^1].Fleet &&
                f.Queue[^1].Role==Role.Hauler ? null : "Field truck was not queued at home");
            yield return Escape();
            Require(hud.OpenPanel!=Action.Base && field.Menu==Panel.Field ? null : "Escape did not dismiss the base");
            yield return Open(forward);
            int siteId=f.Sites.IndexOf(forward);
            yield return Click(Action.Route,siteId);
            Require(forward.Priority==Urgency.Paused ? null : "Road still active at the forward base");
            yield return PointFor(new Vector2(8,24));
            Save("SitePaused");
            Require(!hud.HasPanelControl(Action.SupplyPost,siteId) && !hud.HasPanelControl(Action.AddSupplyTruck,siteId) &&
                hud.HasPanelControl(Action.MapLayer,(int)MapLayer.Supply) ?
                null : "Paused road still offers dispatch or hides the supply map");
            yield return Click(Action.Route,siteId);
            Require(forward.Priority==Urgency.Normal && hud.HasPanelControl(Action.SupplyPost,siteId) &&
                hud.HasPanelControl(Action.AddSupplyTruck,siteId) ?
                null : "Resuming the road did not restore dispatch");
            yield return Click(Action.Buy,truck);
            var other=f.Queue[^1];
            Require(f.Queue.Count==3 && other.Source==forward && other.Role==Role.Hauler && !other.Fleet ?
                null : "Field truck went to the wrong base");
            yield return PointFor(new Vector2(8,24));
            Save("SiteForward");
            yield return CompactStation("SiteForwardNarrow",Action.SupplyPost,siteId,585,338);
            yield return Escape();
            yield return Open(home,left:true);
            yield return CancelRow(Action.Buy);
            Require(f.Queue.Count==2 && f.Queue.Contains(other) && f.Supplies==supplies-other.Cost &&
                f.Personnel==staff-other.Staff ? null : "Refund crossed bases or changed the wrong balance");
            // A co-op partner can switch muster without closing this player's panel.
            yield return Click(Action.Buy,truck);
            var local=f.Queue[^1];
            game.SetBase(siteId);
            yield return Drawn();
            yield return Click(Action.RefundOnly,local.Ticket);
            Require(f.Depot==forward && f.Queue.Count==3 && f.Queue.Contains(local) ?
                null : "Left-click changed an order after muster moved");
            yield return CancelRow(Action.RefundOnly,local.Ticket);
            Require(f.Depot==forward && f.Queue.Count==2 && f.Queue.Contains(other) && f.Supplies==supplies-other.Cost &&
                f.Personnel==staff-other.Staff ? null : "Moved muster prevented a local refund or cancelled the other truck");
            game.SetBase(0);
            int ticks=f.Queue[0].Left;
            game.AdvanceTicks(ticks);
            Require(game.Inbound.Fleet==fleet+1 && game.Inbound.Interval<interval ?
                null : "Convoy never entered service");
            Point(new Vector2(8,24));
            yield return SaveAfter(5,"SiteConvoy");
            yield return Click(Action.MapLayer,(int)MapLayer.Supply);
            Require(hud.SupplyOpen ? null : "FOB did not open the supply map");
            Save("SiteSupply");

            // Only the shared recruit drawer shows all FOBs. Four busy bases
            // force paired rows on the shortest HUD.
            field.Act(Action.Recruit);
            field.Act(Action.Tab,3);
            f.Supplies=3000;
            f.Personnel=60;
            for (int i=f.Bases;i<4;i++)
                Require(game.Prebuild(Works.ForwardBase)!=null ? null : "No room for paired production rows");
            const int each=12;
            int total=f.Bases*each;
            var orders=new[]{Role.Ambulance,Role.Hauler,f.LightTransport,Role.Hauler};
            // Reserve the last three purchases for clicks in the compact drawer.
            f.Supplies=f.UnitCost(f.LightTransport)+f.UnitCost(Role.Hauler)+game.Own.FleetPrice;
            f.Personnel=Profile.Roster[(int)f.LightTransport].Personnel+Profile.Roster[(int)Role.Hauler].Personnel+Production.ConvoyStaff;
            // Fill the home queue last so the compact drawer buys its last three orders there.
            for (int i=f.Sites.Count-1;i>=0;i--)
            {
                if (!f.Sites[i].Plan.Base || f.Sites[i].Lost) continue;
                Require(field.Order(new(Request.Base,value:i)).Error);
                Require(f.Depot==f.Sites[i] ? null : "The selected muster point did not change");
                int depth=f.Depot==home ? each-3 : each;
                for (int j=f.QueueDepth(f.Depot);j<depth;j++)
                {
                    var role=orders[j%orders.Length];
                    f.Supplies+=f.UnitCost(role);
                    f.Personnel+=Profile.Roster[(int)role].Personnel;
                    Require(game.Enqueue(role));
                }
            }

            var compact=CaptureBuffer(585,338);
            try
            {
                CaptureTarget(compact);
                var bounds=new Rect(0,0,compact.width,compact.height);
                Vector2 Button(Action action,int id)
                {
                    var at=hud.ControlCenter(action,id);
                    Require(bounds.Contains(at) && hud.Hit(at,out bool label)==(action,id) && !label ?
                        null : $"Unreachable compact {action} {id} at {at}");
                    return at;
                }
                IEnumerator CaptureQueue(string name)
                {
                    yield return PointFor(new Vector2(8,24));
                    yield return posed;
                    foreach (var kind in f.Queue.GroupBy(job=>(job.Stats,job.Mounted,job.Fleet)))
                    {
                        if (!hud.HasPanelControl(Action.Buy,kind.Key.Stats.OrderId)) continue;
                        var jobs=kind.ToArray();
                        for (int i=0;i<jobs.Length;i++)
                        {
                            // The tile refunds the newest ticket of its kind.
                            if (i==jobs.Length-1) Button(Action.CancelProduction,jobs[i].Ticket);
                            else Require(!hud.HasPanelControl(Action.CancelProduction,jobs[i].Ticket) ?
                                null : "Hidden production ticket still intercepted clicks");
                        }
                    }
                    Save(name,compact);
                }
                yield return Drawn();
                yield return Click(Button(Action.Buy,(int)f.LightTransport));
                int ticket=f.Queue[0].Ticket;
                var cancel=Button(Action.CancelProduction,ticket);
                yield return Click(Button(Action.Tab,FieldHud.SupportTab));
                yield return Click(Button(Action.Buy,truck));
                var stays=Button(Action.CancelProduction,ticket);
                if (stays!=cancel) Save("SiteQueueMoved",compact);
                Require(!hud.HasPanelControl(Action.Fleet,truck) && stays==cancel ? null :
                    $"Support duplicated the HQ order ({hud.HasPanelControl(Action.Fleet,truck)}) or moved the queue from {cancel} to {stays}");
                yield return Click(Button(Action.Delivery,0));
                yield return Click(Button(Action.Fleet,truck));
                yield return Click(hud.RecruitButton());
                yield return Click(Button(Action.Tab,FieldHud.SupportTab));
                Require(f.Supplies==0 && f.Queue.Count==total && f.Queue[^3].Role==f.LightTransport &&
                    f.Queue[^2].Role==Role.Hauler && !f.Queue[^2].Fleet && f.Queue[^1].Fleet &&
                    f.Queue[^1].Source==home ? null : $"Compact vehicle or convoy order failed: {field.Message}");
                Button(Action.Buy,truck);
                Require(!hud.HasPanelControl(Action.Fleet,truck) && Button(Action.CancelProduction,ticket)==cancel ?
                    null : "Ordering at HQ moved the queue or restored the convoy card");
                yield return CaptureQueue("SupportQueueShort");
                yield return Click(Button(Action.Tab,3));
                Button(Action.Buy,(int)f.LightTransport);
                yield return CaptureQueue("GroundQueueShort");

                // The overflow target must pop the last ticket, even with identical trucks ahead of it.
                var last=f.Sites.Last(s=>s.Plan.Base);
                var remove=f.Queue.Last(j=>j.Source==last);
                var earlier=f.Queue.First(j=>j.Source==last && j.Waiting && j.Role==remove.Role);
                var overflow=Button(Action.CancelProduction,remove.Ticket);
                Require(Button(Action.CancelProduction,earlier.Ticket)!=overflow ? null : "Duplicate orders share a refund target");
                var work=f.Queue.Select(j=>(j.Ticket,j.Source,j.Role,j.Fleet,j.Waiting,j.Left));
                var keep=work.Where(item=>item.Ticket!=remove.Ticket).ToArray();
                var before=(f.Supplies,f.Personnel,f.Reserved);
                yield return Click(overflow);
                Require(work.SequenceEqual(keep) && !hud.HasPanelControl(Action.CancelProduction,remove.Ticket) &&
                    f.Supplies==before.Supplies+remove.Cost && f.Personnel==before.Personnel+remove.Staff &&
                    f.Reserved==before.Reserved-remove.Units ?
                    null : $"Compact refund changed another order at {last.Name}");
                Require(Button(Action.CancelProduction,ticket)==cancel ? null : "Refund moved another base's queue");
                yield return CaptureQueue("GroundQueueRefund");
                var newest=f.Queue.Last(j=>j.Source==last);
                Require(Button(Action.CancelProduction,newest.Ticket)==overflow ?
                    null : "Compact overflow did not switch to the next ticket");
                Debug.Log($"PRODUCTION 585x338 / {f.Bases} FOBs x {each} orders / refunded ticket {remove.Ticket} at {last.Name}");
            }
            finally
            {
                EndCapture(compact);
            }

            // Both ends of the box are exposed, but the truck in between is
            // behind the station. Releasing folds it before selection resolves.
            hud.Fold();
            var axis=rig.Right;
            var patch=game.OpenField(axis,p=>p.x>95 && p.y>95,district:true);
            var hidden=game.Groups[game.StageCheck(1,Role.Hauler,patch).Id];
            Vector2 revealed=default;
            IEnumerator Dock(int side,Vector2 point,float span,bool reveal=false)
            {
                // Put the base on the opposite side of each dock, including narrow captures.
                rig.Frame(home.Position+axis*(side*28*lens.aspect*.31f),28);
                yield return PointFor(new Vector2(8,24));
                yield return posed;
                yield return ActFor(Action.Base,0);
                yield return posed;
                Require(hud.Station==home && (hud.StationCenter().x-lens.pixelWidth*.5f)*side>0 ? null : "Station opened on the wrong side");
                var center=reveal ? revealed : hud.StationCenter();
                rig.Frame(point,span);
                yield return FrameFor(point+(point-rig.Intersect(center)),span,1);
                yield return posed;
            }
            foreach (int side in new[]{-1,1})
            {
                yield return Dock(side,patch,80);
                var at=lens.WorldToScreenPoint(field.View.Anchor(hidden));
                Require(hud.Station==home && !hud.Exposed(at) ? null :
                    $"Truck at {at} missed station edge {side}, station {hud.Station?.Name}, lens {lens.pixelRect}");
                var edge=new Vector2(side<0 ? 4 : lens.pixelWidth-4,at.y-48);
                var inside=new Vector2(lens.pixelWidth*.5f,at.y+48);
                yield return Drag(edge,inside);
                Require(hud.Station==null && !field.Selection.Contains(hidden) ? null : "Box selected through station "+side);
                yield return Drag(edge,inside);
                Require(field.Selection.Contains(hidden) ? null : "Box missed uncovered truck "+side);
            }

            var visible=game.StageCheck(1,Role.Hauler,rig.Focus);
            foreach (bool open in new[]{true,false})
            {
                if (open) field.Act(Action.Tab,hud.Tab); else hud.Fold();
                yield return Drawn();
                Require(hud.CounterScreen(visible.Id,out var plate) ? null : "Missing exposed truck");
                yield return Click(plate);
                yield return Click(plate);
                Require(field.Selection.Contains(game.Groups[visible.Id]) && field.Selection.Contains(hidden)!=open ?
                    null : "Double-click ignored drawer occlusion or recovery");
            }

            var atTeam=game.StageCheck(1,Role.AntiArmor,patch-axis*7);
            var team=game.Groups[atTeam.Id];
            var vehicle=game.StageCheck(-1,Role.IFV,patch+axis*7).Leader;
            game.AdvancePoseClock();
            field.Act(Action.Group,team.Id);
            var beforeRelease=(team.Issued,field.Marker);
            Vector3 VehiclePixel()
            {
                Require(field.View.DisplayedAlpha(vehicle.Key,out var body)>0 && field.View.InSight.Contains(vehicle.Key) ?
                    null : "No visible vehicle behind the panel");
                return lens.WorldToScreenPoint(body+Vector3.up);
            }
            IEnumerator ReleaseOverVehicle()
            {
                var pixel=VehiclePixel();
                if (!hud.Exposed(pixel)) Save("ReleaseCovered",lens.targetTexture,true);
                Require(hud.LayoutCurrent && hud.Exposed(pixel) && hud.Hit(pixel,out _).action==Action.Ground ?
                    null : $"Vehicle at {pixel} still covered on release by {hud.Hit(pixel,out _)}, current {hud.LayoutCurrent}, lens {lens.pixelRect}");
                yield return PointFor(pixel);
                Require(field.First==team && !field.Aiming && atTeam.ForcedTarget==null &&
                    (team.Issued,field.Marker)==beforeRelease ?
                    null : "Releasing over a vehicle after a layout change issued an order");
            }
            // The minimap returns over part of the right dock, and the team's card over part of the left.
            // Find ground the station covers that stays clear of both once it closes.
            IEnumerator FindRevealed(int side)
            {
                yield return Dock(side,vehicle.Position,18);
                bool Open(Vector2 q) => hud.Exposed(new Vector3(q.x,q.y,1));
                var covered=new List<Vector2>();
                for (float y=.06f;y<.95f;y+=.04f)
                for (float x=.03f;x<.98f;x+=.03f)
                {
                    var q=new Vector2(x*lens.pixelWidth,y*lens.pixelHeight);
                    if (!Open(q)) covered.Add(q);
                }
                yield return Escape();
                yield return posed;
                Require(hud.Station==null ? null : "Station stayed open");
                const float room=20;
                covered.RemoveAll(q=>!Open(q) || !Open(q+new Vector2(room,room)) || !Open(q+new Vector2(-room,room)) ||
                    !Open(q+new Vector2(room,-room)) || !Open(q-new Vector2(room,room)));
                Require(covered.Count>0 ? null : $"Closing the station on side {side} uncovers no ground at {lens.pixelRect}");
                var middle=covered.Aggregate(Vector2.zero,(sum,q)=>sum+q)/covered.Count;
                revealed=covered.OrderBy(q=>(q-middle).sqrMagnitude).First();
            }
            // The foreshortened ground behind the truck still picks its cab.
            // Aim beside the truck and in front of the IFV, including after resize.
            var grass=patch+axis*6-rig.North*5;
            IEnumerator Aim()
            {
                var pixel=lens.WorldToScreenPoint(grass.World(game.Map.Elevation(grass)));
                Require(hud.LayoutCurrent && hud.Exposed(pixel) && hud.Hit(pixel,out _).action==Action.Ground ?
                    null : $"Ground press covered at {pixel} by {hud.Hit(pixel,out _)}");
                yield return PointFor(pixel,right:true);
                Require(field.Aiming && field.TrenchNeeded==0 && field.Hovered==null && hud.EnemyUnderPointer(out _) is null ?
                    null : $"Fresh ground press did not start a gesture at {pixel}, hover {field.Hovered?.Call}, {field.HoveredStructure?.Name}");
            }
            var scale=field.Prefs.HudScale;
            int previous=scale.Selected;
            var resized=CaptureBuffer(844,390);
            var oldFocus=FieldGame.FocusOverride;
            int oldPage=field.Prefs.Page;
            try
            {
                foreach (var size in new[]{target,resized})
                {
                    CaptureTarget(size);
                    foreach (int side in new[]{-1,1})
                    {
                        yield return FindRevealed(side);
                        yield return Dock(side,vehicle.Position,18,reveal:true);
                        Require(hud.Station==home && !hud.Exposed(VehiclePixel()) ? null : "Vehicle missed station edge "+side);
                        yield return PointFor(hud.ControlCenter(Action.Back),right:true);
                        yield return Escape();
                        yield return ReleaseOverVehicle();
                    }
                }
                CaptureTarget(target);
                yield return FrameFor(patch+axis*4,20,1);
                yield return posed;
                // Carry a real scale-button press back through Pause and onto a visible target.
                yield return OrderShortcut(Action.ForceTarget);
                Require(field.Mode==Tool.ForceTarget ? null : "Vehicle picker did not open");
                var targeting=SteadyField();
                field.Act(Action.Menu);
                field.Act(Action.Options);
                yield return ActFor(Action.SettingsPage,Array.FindIndex(field.Prefs.Pages,p=>p.rows.Contains(scale)));
                yield return posed;
                int choice=previous==0 ? scale.Labels.Length-1 : 0;
                yield return PointFor(hud.ControlCenter(Action.SetPreference,Array.IndexOf(field.Prefs.Rows,scale)*10+choice),left:true);
                Require(scale.Selected==choice ? null : "Held press did not switch HUD size");
                yield return Escape();
                Require(field.Menu==Panel.Pause ? null : "Held press escaped past Pause");
                var restart=hud.ControlCenter(Action.Restart);
                FieldGame.FocusOverride=false;
                yield return null;
                FieldGame.FocusOverride=oldFocus;
                yield return PointFor(restart,left:true);
                Canvas.ForceUpdateCanvases();
                Require(field.Menu==Panel.Pause && hud.FocusedMenuAction==Action.Back && hud.ShowsPauseHighlights(Action.Restart) ?
                    null : "Refocus missed or activated the hovered pause link");
                yield return Escape();
                yield return PointFor(VehiclePixel(),left:true);
                yield return ReleaseOverVehicle();
                Require(field.Mode==Tool.ForceTarget ? null : "A held Settings click picked a vehicle");
                targeting("Refocus while targeting");
                yield return Click(Action.ForceTarget);
                Require(field.Mode==Tool.Select ? null : "Fresh click after refocus did not close targeting");
                scale.Choose(previous);
                yield return Drawn();
                foreach (var panel in new[]{Action.Build,Action.Recruit,Action.Traffic,Action.MapLayer,Action.Menu})
                {
                    var steady=SteadyField();
                    Vector2 at=VehiclePixel();
                    yield return Aim();
                    if (panel==Action.MapLayer) field.Act(panel,(int)MapLayer.Supply);
                    else field.Act(panel);
                    yield return Drawn();
                    yield return RefocusRight(panel==Action.Menu ? hud.ControlCenter(Action.Options) : at+Vector2.right);
                    bool open=panel switch
                    {
                        Action.Menu => field.Menu==Panel.Pause && hud.ShowsPauseHighlights(Action.Options),
                        Action.MapLayer => hud.SupplyOpen,
                        _ => hud.OpenPanel==panel
                    };
                    Require(open ? null : $"Refocus closed or activated {panel}");
                    yield return Escape();
                    yield return PointFor(at,right:true);
                    Require(!field.Aiming && hud.EnemyUnderPointer(out _)?.Key==vehicle.Key ?
                        null : $"Lost vehicle hover or started an order after {panel}");
                    yield return ReleaseOverVehicle();
                    steady($"Secondary button across {panel}");
                }
                foreach (bool resize in new[]{false,true})
                {
                    yield return Aim();
                    if (resize) CaptureTarget(resized);
                    else scale.Choose(previous==0 ? scale.Labels.Length-1 : 0);
                    // Finish the redraw before Update can see the size mismatch.
                    hud.SetVerticesDirty();
                    Canvas.ForceUpdateCanvases();
                    yield return ReleaseOverVehicle();
                }
                yield return Aim();
                field.Act(Action.Menu);
                yield return Escape();
                yield return ReleaseOverVehicle();
                yield return Aim();
                yield return PointFor(field.Pointer);
                Require(!field.Aiming && team.Issued==beforeRelease.Issued+1 ? null : "Fresh move failed after the menu");
                yield return PointFor(VehiclePixel(),right:true);
                yield return PointFor(field.Pointer);
                Require(!field.Aiming && team.Issued==beforeRelease.Issued+1 &&
                    game.Sections(game.Viewer)[team.Id].ForcedTarget?.Key==vehicle.Key ?
                    null : "Fresh secondary click after refocus missed the IFV or changed the route");

                // Put a live hull behind a friendly truck's sign, then use both mouse buttons there.
                yield return FrameFor(hidden.Position,60,1);
                yield return posed;
                Require(hud.CounterScreen(hidden.Id,out var sign) ? null : "Missing truck sign for attack");
                var behindSign=game.StageCheck(-1,Role.IFV,rig.Intersect(sign)).Leader;
                game.AdvancePoseClock();
                yield return Drawn();
                Require(hud.CounterScreen(hidden.Id,out sign) && hud.Hit(sign,out var label)==(Action.Unit,hidden.Id) && label &&
                    field.View.Pick(field,sign).enemy is int pick && field.View.EnemyPoses[pick].Key==behindSign.Key
                    ? null : "Truck sign did not cover the second IFV");
                yield return RightClick(sign);
                Require(field.First==team && atTeam.ForcedTarget?.Key==behindSign.Key && team.Issued==beforeRelease.Issued+1
                    ? null : "Friendly sign intercepted an attack on the visible IFV");
                yield return Click(sign);
                Require(field.First==hidden ? null : "Left click through the sign missed the truck");
            }
            finally
            {
                FieldGame.FocusOverride=oldFocus;
                field.Prefs.Page=oldPage;
                scale.Choose(previous);
                EndCapture(resized);
            }
        }

        static IEnumerator CompactRoster()
        {
            var small=CaptureBuffer(1024,590);
            try
            {
                CaptureTarget(small);
                for (int i=0;i<24;i++)
                    game.StageCheck(1,Role.Medic,game.Company.Yard+new Vector2(30+i%6*10,15+i/6*10),"Medic "+(i+1));
                game.AdvanceTicks(60);
                yield return Frames(4);
                Vector2 CheckButton(Action action,int id)
                {
                    Canvas.ForceUpdateCanvases();
                    Require(hud.ButtonHit(action,id,out var center) ? null : $"Covered {action} {id}");
                    return center;
                }
                // Primary orders and supporting actions each fill one row.
                void CheckStrip(int lines,Action first,params Action[] rest)
                {
                    var last=CheckButton(first,0);
                    float start=last.x;
                    foreach (var action in rest)
                    {
                        var next=CheckButton(action,0);
                        bool wraps=Mathf.Abs(next.y-last.y)>=1;
                        Require((wraps ? --lines>0 && next.y<last.y && next.x<last.x :
                            next.x>last.x) ? null : $"Compact {action} left the command strip at {next} after {last}, first at {start}");
                        last=next;
                    }
                }
                void CheckTabs()
                {
                    for (int i=0;i<=FieldHud.SupportTab;i++)
                    {
                        var current=CheckButton(Action.Tab,i);
                        if (i==0) continue;
                        var prior=hud.ControlCenter(Action.Tab,i-1);
                        Require(current.x>prior.x && Mathf.Abs(current.y-prior.y)<1 ? null : $"Order tab {i} is out of line");
                    }
                }
                CheckButton(Action.Chart,0);
                CheckButton(Action.Traffic,0);
                CheckTabs();
                yield return Click(hud.RecruitButton());
                CheckTabs();
                yield return Click(Action.Tab,2);
                CheckTabs();
                CheckStrip(1,Action.Halt,Action.ForceTarget,Action.Withdraw,Action.HoldFire);
                CheckButton(Action.FieldOrders,0);
                CheckButton(Action.ToggleRoster,0);
                CheckButton(Action.ToggleUnit,0);
                Require(hud.Hit(hud.ScoreButton(),out _)==(Action.ToggleScore,0) ? null : "Score toggle covered by a town");
                Require(!hud.HasPanelControl(Action.Posture,-1) && !hud.HasPanelControl(Action.Tempo,(int)Tempo.Quiet) &&
                    hud.UnitShortcuts()>0 ? null : "Closed commands still clickable or army strip missing");
                Save("CompactField",small);
                yield return Click(Action.FieldOrders);
                CheckButton(Action.Posture,-1);
                CheckButton(Action.Tempo,(int)Tempo.Quiet);
                var suppress=CheckButton(Action.Suppress,0);
                bool? rapid=game.SuppressionOrdered(field.Selection);
                Require(rapid.HasValue ? null : "Rifle squad lost its fire rate control");
                yield return Click(suppress);
                Require(game.SuppressionOrdered(field.Selection)==!rapid && field.Mode==Tool.Select ?
                    null : "Suppress did not change the firing rate");
                yield return Click(suppress);
                Require(game.SuppressionOrdered(field.Selection)==rapid ? null : "Could not restore the firing rate");
                CheckButton(Action.Inspect,field.First.FollowSlot());
                Require(hud.ControlCenter(Action.Posture,-1).y>hud.ControlCenter(Action.Tempo).y ? null : "More orders overlap");
                yield return Click(Action.FieldOrders);
                yield return HoverUnits();
                CheckButton(Action.Group,0);
                Require(hud.FullShortcutRows() ? null :
                    $"Compact roster has {hud.UnitShortcuts()} shortcuts. Expected separate, working targets for the visible units and any overflow.");
                Require(hud.Inset==0 && !hud.HasPanelControl(Action.RosterPage,1) && hud.HasPanelControl(Action.Map,0)
                    ? null : "Quick roster covered the field or opened the full roster");
                Save("CompactShortcuts",small);
                field.Prefs.Roster.Choose(0);
                yield return Laid();
                Require(!hud.HasPanelControl(Action.Group,0) && !hud.HasPanelControl(Action.ToggleRoster,0)
                    ? null : "Hidden roster still intercepted clicks");
                field.Prefs.Roster.Choose(1);
                yield return Laid();
                yield return HoverUnits();
                CheckButton(Action.Group,0);
                var radioSquad=field.First;
                int radioOrder=radioSquad.Issued;
                bool originalRange=hud.RadioRange;
                CheckButton(Action.MapOptions,0);
                yield return ChooseLayer(Action.RadioRange);
                yield return Click(Action.Chart);
                Require(hud.ExpandedMap && hud.RadioRange!=originalRange ? null : "Map lost the squad radio overlay");
                yield return ChooseLayer(Action.RadioRange);
                yield return ActFor(Action.Chart);
                Require(!hud.ExpandedMap && hud.RadioRange==originalRange && field.First==radioSquad && radioSquad.Issued==radioOrder
                    ? null : "Radio toggle changed orders or did not return to the field");
                var mapAt=hud.ControlCenter(Action.Map);
                var portraitView=SteadyField();
                yield return ActFor(Action.ToggleUnit);
                CheckButton(Action.FieldOrders,0);
                portraitView("Open unit portrait");
                Require(!hud.HasPanelControl(Action.Group,0) && hud.Inset==0 ? null : "Unit details opened unrelated panels");
                yield return ActFor(Action.ToggleRoster);
                CheckButton(Action.RosterPage,1);
                Require(hud.ControlCenter(Action.Map)==mapAt && hud.OverChart(mapAt) ? null : "Units moved the compact minimap");
                CheckButton(Action.FieldOrders,0);
                CheckButton(Action.Pause,0);
                CheckButton(Action.Traffic,0);
                CheckButton(Action.Menu,0);
                yield return OpenSpeeds();
                yield return Click(CheckButton(Action.Speed,FieldGame.HalfSpeed));
                Require(field.MatchSpeed==.5f?null:"Compact half speed not applied");
                Save("CompactHalfSpeed",small);
                foreach (int rate in new[]{1,3,4,2})
                {
                    yield return Click(CheckButton(Action.Speed,rate));
                    Require(field.MatchSpeed==rate?null:$"Compact speed {rate}x not applied");
                }
                Save("CompactHUD",small);
                var selected=field.First;
                yield return Click(CheckButton(Action.Tab,0));
                CheckTabs();
                CheckButton(Action.Pause,0);
                Require(!hud.HasPanelControl(Action.Speed,1) ? null : "Speed choices stayed open away from the clock");
                yield return OpenSpeeds();
                CheckButton(Action.Speed,1);
                hud.CheckOrderView();
                Require(!hud.HasPanelControl(Action.RosterPage,1) && hud.HasPanelControl(Action.Blueprint,(int)Works.ForwardBase)
                    ? null : "Build and roster open together");
                CheckButton(Action.FieldOrders,0);
                Save("CompactRail",small);
                yield return Click(CheckButton(Action.Back,0));
                CheckButton(Action.Chart,0);
                yield return Click(Action.MapOptions);
                Require(hud.Hit(hud.LayerPoint(Action.Enemy,field.NextRival),out _)==(Action.Enemy,field.NextRival)
                    ? null : "Enemy base missing from Layers");
                yield return Escape();
                Require(!hud.LayersOpen && field.First==selected ? null : "Dismissing Layers dropped the selection");
                yield return Click(Action.Tab,0);
                yield return OpenSpeeds();
                yield return ActFor(Action.Back);
                CheckButton(Action.Speed,1);
                Require(hud.Inset==0 && field.First==selected && field.MatchSpeed==2?null:"Close changed selection or speed");
                yield return ActFor(Action.ToggleRoster);
                field.Act(Action.Speed,1);
                int last=game.Groups.Count-1;
                for (int page=0;page<game.Groups.Count && !hud.HasPanelControl(Action.Group,last);page++)
                {
                    CheckButton(Action.RosterPage,1);
                    yield return ActFor(Action.RosterPage,1);
                    Canvas.ForceUpdateCanvases();
                }
                CheckButton(Action.Group,last);
                Require(!hud.HasPanelControl(Action.Group,0)?null:"Hidden roster entry remained clickable");
                yield return ActFor(Action.Group,last);
                Canvas.ForceUpdateCanvases();
                Require(field.First==game.Groups[last]?null:"Last roster item did not select its group");
                Require(!hud.UnitDetails ? null : "Previous selection kept its details");
                CheckButton(Action.FieldOrders,0);
                field.Act(Action.ToggleUnit);
                yield return ActFor(Action.Traffic);
                CheckButton(Action.FieldOrders,0);
                Require(hud.ControlCenter(Action.Map)==mapAt && hud.OverChart(mapAt) ? null : "Radio moved the compact minimap");
                Save("CompactDispatches",small);
                CheckButton(Action.ReportFilter,0);
                var tab=hud.ControlCenter(Action.ReportFilter,0);
                yield return ActFor(Action.ToggleUnit);
                Canvas.ForceUpdateCanvases();
                Require(hud.ControlCenter(Action.ReportFilter,0)==tab ? null : "Folding the unit card moved report history");
                field.Act(Action.ToggleUnit);
                var desk=game.OwnDesk;
                for (int i=0;i<21;i++)
                    desk.LogAt(game.Ticks-142+i,DeskUpdate.Delivery,"Stores received",false,game.Company.Yard);
                desk.LogAt(game.Ticks-120,DeskUpdate.TruckLost,"Convoy truck and cargo gone",true,game.Company.Yard);
                int loss=desk.Log[0].Serial;
                desk.LogAt(game.Ticks-120,DeskUpdate.Received,"Scout / Copy: moving",false,game.Company.Yard);
                int copy=desk.Log[0].Serial;
                desk.LogAt(game.Ticks-120,DeskUpdate.LineLost,"Supply line lost",true,game.Company.Yard+Vector2.right);
                int alert=desk.Log[0].Serial;
                yield return Click(Action.ReportFilter,2);
                Require(hud.InLog(loss) && !hud.InLog(copy) && !hud.InLog(alert) ? null : "Losses showed unrelated events");
                yield return Click(Action.ReportFilter,1);
                Require(hud.InLog(alert) ? null : "Alerts left out the lost supply line");
                yield return Click(tab);
                Require(hud.InLog(alert) && !hud.InLog(copy) ? null : "Routine echo in history");
                var oldest=desk.Log[desk.Log.Count-1];
                float span=rig.Span;
                for (int i=0;i<desk.Log.Count;++i)
                {
                    yield return PointFor(tab,wheel:rig.ReverseWheel?1:-1);
                }
                yield return PointFor(tab);
                Canvas.ForceUpdateCanvases();
                Require(rig.Span==span && (oldest.Position==null || hud.InLog(oldest.Serial)) && !hud.InLog(alert)
                    ? null : "History did not scroll independently to its oldest report");
                Save("CompactRadioHistory",small);
                if (hud.UnitDetails) field.Act(Action.ToggleUnit);
                yield return ActFor(Action.Chart);
                Save("CompactChart",small);
                CheckButton(Action.Group,last);
                yield return HoverUnits();
                Require(!hud.OverChart(hud.ShortcutPoint(0)) && hud.FullShortcutRows() ?
                    null : "District map covered its roster shortcuts");
                // The map keeps the selected squad's orders, and nothing of the panels it covers.
                CheckButton(Action.FieldOrders,0);
                Require(hud.ExpandedMap && !hud.Dispatches && !hud.HasPanelControl(Action.RosterPage,-1)?null:"Chart retained underlying controls");
                var mapCenter=hud.ControlCenter(Action.Map);
                yield return ZoomStreet(mapCenter,2);
                Require(hud.ZoomedDistrict ? null : "Wheel did not zoom the compact map");
                Save("CompactStreet",small);
                Require(hud.AlertsClear() ? null : "The alerts cover the buttons of the open map");
                yield return HoverUnits();
                yield return Click(hud.RosterOverflow());
                Require(hud.OpenPanel==Action.ToggleRoster && !hud.ZoomedDistrict ? null : "Map overflow did not open Units");
                CheckButton(Action.Group,last);
                Require(!hud.OverChart(hud.ControlCenter(Action.Group,last)) ? null : "Stacked unit has no separate roster target");
                yield return ActFor(Action.ToggleRoster);
                Require(!hud.ZoomedDistrict && hud.Inset==0 ? null : "Map returned to a stale panel");
                yield return ActFor(Action.ToggleRoster);
                CheckButton(Action.Group,last);
                CheckButton(Action.RosterPage,-1);

                // Losing the last unit must leave a direct route back to recruitment.
                yield return PressKey(Key.LeftCtrl,Key.Digit8);
                var binding=field.Message;
                Require(binding!=null && binding.Contains(game.Groups[last].Call) ? null : "No group confirmation for the selected unit");
                field.Selection.Clear();
                foreach (var unit in game.Sections(game.Viewer))
                    foreach (var p in unit.People)
                        if (unit.Stats.Human) p.ResolveInjury(game.Map,true,0);
                        else p.Wound(false,game.Ticks,damage:unit.Durability);
                game.AdvanceUntil(60*Production.TicksPerSecond,()=>!game.OwnGroups.Any(g=>!g.Archived(game.Ticks)));
                yield return Laid();
                Require(hud.OpenPanel==Action.ToggleRoster && game.OwnGroups.All(g=>g.Archived(game.Ticks)) &&
                    !hud.HasPanelControl(Action.RosterPage,-1) ? null : "Empty roster kept a page of lost units");
                Require(field.Message!=binding ? null : "Empty roster still advertised the lost control group");
                Save("CompactRosterEmpty",small);
                yield return Click(Action.Tab,2);
                CheckButton(Action.Buy,(int)Role.Line);
                var replacement=game.StageCheck(1,Role.Line,game.Company.Yard);
                field.Act(Action.Group,replacement.Id);
                Require(field.First?.Id==replacement.Id ? null : "Could not select a new squad");
                yield return PressKey(Key.Digit8);
                Require(field.First==null ? null : "Recalling the lost group left another squad targeted");
            }
            finally
            {
                EndCapture(small);
            }
        }
    }
}
#endif
