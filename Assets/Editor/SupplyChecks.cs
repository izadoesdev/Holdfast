using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    // The supply network with nobody touching it: trucks find the roads that
    // need stores, a paused road gets none, and a cut outpost sends a runner.
    public static class SupplyChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Supply check failed: "+message);
        }

        static void Advance(Skirmish game,int seconds)
        {
            for (int i=0;i<seconds*20 && game.Winner==0;++i) game.Tick();
        }

        public static void Run()
        {
            FieldTruck();
            SupplyMap();
            StockedGroup();
            StandbyPickup();
            MovingGroup();
            ContestedGroup();
            ContestedSite();
            ContestedRoad();
            TruckLoss();
            SeparateRoutes();
            PersonalLoads();
            PartialPickup();
            Automatic();
            PartialLoad();
            Paused();
            ReprioritizePickup();
            Runner();
            SupplyRunners();
            RunnerHandover();
            PlannedWatch(false);
            PlannedWatch(true);
            StandingWatch();
            RedirectWatch();
            ManualWatch();
            HauledDelivery();
            HoldRoute(false);
            HoldRoute(true);
            Docks();
            OccupiedPickup();
        }

        static void SupplyMap()
        {
            var game=new Skirmish(Vale.Load());
            var root=new GameObject("Supply chart check",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                // Bind the real match without running FieldGame.Awake. The
                // paused menu uses the default scale without reading user prefs.
                var field=root.AddComponent<FieldGame>();
                typeof(FieldGame).GetProperty(nameof(FieldGame.Game)).SetValue(field,game);
                typeof(FieldGame).GetProperty(nameof(FieldGame.Menu)).SetValue(field,Panel.Pause);
                var hud=root.AddComponent<FieldHud>();
                hud.BindSupplyCheck(field);
                var (_,post)=Network(game,game.Company);
                var home=game.Sites[0];
                var first=game.Groups[2];
                Group Park()
                {
                    var team=game.StageCheck(1,Role.Hauler,first.Position);
                    return game.Groups[team.Id];
                }
                var second=Park();
                Park();
                var sizes=new[]{new Vector2(1440,900),new Vector2(1024,590)};
                foreach (var size in sizes) CheckTags(hud,size,home,3);
                Park();
                var last=Park();
                Require(game.AssignSupply(second,home,post)==null,"could not stage loading truck");
                game.SupplyFor(second).Set(SupplyStage.Loading);
                Require(game.AssignSupply(last,home,post)==null,"could not assign parked truck");
                game.PauseSupply(last,true);
                int waiting=0;
                foreach (var g in game.Groups) if (game.CanHaul(g) && hud.CheckTruck(g).Waiting) waiting++;
                foreach (var size in sizes)
                {
                    var stack=CheckTags(hud,size,home,5,grouped:true,waiting:waiting);
                    CheckTags(hud,size,home,5,pointer:stack.center);
                    CheckTags(hud,size,home,5,focus:last);
                    CheckTags(hud,size,home,5,grouped:true,waiting:waiting);
                }

                Require(game.DropPoint(post,out var bay),"no receiving bay for shared trip");
                foreach (var g in new[]{first,second})
                {
                    Require(game.AssignSupply(g,home,post)==null,"could not stage shared trip");
                    var line=game.SupplyFor(g);
                    line.Set(SupplyStage.Delivery);
                    line.Loading=false;
                    line.Bay=bay;
                }
                foreach (var size in sizes)
                {
                    (Vector2 a,Vector2 b) Leg(Group g)
                    {
                        var map=hud.PreviewSupply(size,g);
                        Require(map.stop==bay && map.leg.Count==1,"direct trip did not draw one leg to its bay");
                        var (a,b)=map.leg[0];
                        return (a*hud.Scale,b*hud.Scale);
                    }
                    var one=Leg(first);
                    var two=Leg(second);
                    var direction=(one.b-one.a).normalized;
                    float gap=Mathf.Abs(Vector2.Dot((two.a+two.b-one.a-one.b)*.5f,Vector2.Perpendicular(direction)));
                    Require(gap+.01f>=FieldHud.RouteGap*hud.Scale && Vector2.Dot(direction,two.b-two.a)>0,
                        $"parallel trucks merged or reversed at {size}, gap {gap:F2} pixels");
                }
                var hold=game.SupplyFor(first);
                hold.Set(SupplyStage.Holding,post);
                hold.Bay=Vector2.Lerp(first.Position,bay,.5f);
                var waitingTrip=hud.PreviewSupply(sizes[1],first);
                Require(waitingTrip.stop==hold.Bay && waitingTrip.leg.Count==1,"holding truck ignored its waiting point");
                game.PauseSupply(first,true);
                Require(hud.PreviewSupply(sizes[1],first).leg.Count==0,"paused truck still showed a driving leg");
                TruckReports(game,hud,post);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static Rect CheckTags(FieldHud hud,Vector2 size,Site home,int count,Group focus=null,
            Vector2 pointer=default,bool grouped=false,int waiting=0)
        {
            var map=hud.PreviewSupply(size,focus,pointer);
            var occupied=new List<Rect>();
            Rect stack=default;
            int vehicles=0;
            bool sawHome=false,sawDetail=false;
            Rect detail=default;
            foreach (var label in hud.SupplyCheckLabels())
            {
                void Occupy(Rect r)
                {
                    Require(map.area.Contains(r.min) && map.area.Contains(r.max),$"marker outside chart at {size}");
                    foreach (var other in occupied)
                        Require(!r.Overlaps(other),$"markers overlap at {size}: {r} and {other}");
                    occupied.Add(r);
                }
                Occupy(label.pin);
                Occupy(label.tag);
                sawHome|=label.site==home;
                if (label.group?.Role!=Role.Hauler) continue;
                vehicles++;
                if (grouped)
                {
                    stack=label.tag;
                    Require(label.trucks==count && label.waiting==waiting,"parked truck count or waits lost");
                }
                else
                {
                    Require(label.trucks==1,"parked trucks did not expand");
                    if (label.group==focus || label.tag.Contains(pointer))
                    {
                        detail=label.tag;
                        sawDetail=detail.height>60 && detail.width*hud.Scale>120;
                    }
                }
            }
            Require(sawHome && vehicles==(grouped?1:count),$"missing site or truck tags at {size}: {vehicles} vehicles");
            Require(focus==null && pointer==default || sawDetail,$"focused truck has no room for its reason at {size}, {focus?.Call}, pointer {pointer}, tag {detail}, scale {hud.Scale}");
            return stack;
        }

        static void TruckReports(Skirmish game,FieldHud hud,Site post)
        {
            var home=game.Sites[0];
            var team=game.StageCheck(1,Role.Line,home.Position);
            var target=game.Groups[team.Id];
            var driver=game.StageCheck(1,Role.Hauler,game.Groups[2].Position);
            var g=game.Groups[driver.Id];
            string Check(string context)
            {
                var report=hud.CheckTruck(g);
                Require(!string.IsNullOrWhiteSpace(report.State) && !string.IsNullOrWhiteSpace(report.Why),
                    $"empty truck report for {context}");
                Require((report.Cargo,report.Capacity)==g.ReportedSupply,$"unreported truck cargo for {context}");
                if (report.Waiting && report.Fix==FieldHud.TruckFix.None)
                {
                    var line=game.SupplyFor(g);
                    Require(line!=null && (report.Why.Contains(line.Source.Name) ||
                        report.Why.Contains(line.Destination?.Name??line.Target.Call)),$"unexplained wait for {context}");
                }
                return report.State;
            }
            Require(game.AvailableTruck(g),"report check needs a free truck");
            var free=Check("free");
            game.Stop(g);
            Advance(game,6);
            Require(g.Holding && game.SupplyFor(g)==null,"held report setup");
            var held=Check("held");
            Require(game.Move(g,game.Groups[2].Position) && g.ActiveOrder && game.SupplyFor(g)==null,"move report setup");
            var moving=Check("on orders");
            Require(free!=held && held!=moving && moving!=free,"unassigned truck states indistinguishable");
            foreach (SupplyStage stage in Enum.GetValues(typeof(SupplyStage)))
            {
                bool group=stage is SupplyStage.Following or SupplyStage.Station or SupplyStage.Waiting or SupplyStage.Standby;
                Require(game.AssignSupply(g,home,group?null:post,group?target:null)==null,"report assignment");
                var line=game.SupplyFor(g);
                line.Loading=stage is SupplyStage.Pickup or SupplyStage.Loading or SupplyStage.Empty or SupplyStage.Reserved;
                var subject=stage switch
                {
                    SupplyStage.Empty or SupplyStage.Reserved => home,
                    SupplyStage.RoadPaused or SupplyStage.Stocked or SupplyStage.Inbound or
                        SupplyStage.Blocked or SupplyStage.Holding => post,
                    _ => null
                };
                line.Set(stage,subject,group?target:null,game.Groups[2].Call);
                Check(stage.ToString());
            }
        }

        static void PersonalLoads()
        {
            var game=new Skirmish(Vale.Load());
            var side=game.Company;
            var home=side.Sites[0];
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            var tank=game.StageCheck(1,Role.Tank,driver.Position);
            var hull=tank.Leader;
            int cost=tank.Stats.RoundCost;
            home.Ammo=0;
            --hull.Ammo;
            --hull.BlastAmmo;
            Require(game.AssignSupply(truck,home,target:game.Groups[tank.Id])==null,"Could not assign a vehicle refill");
            var line=game.SupplyFor(truck);
            game.PauseSupply(truck,true);
            AwaitStock(game,line.Target,hull.Ammo*cost);
            game.Distribute(side);
            Require(driver.Reserve==driver.Capacity && hull.NeedsVehicleAmmo,"Paused truck supplied a vehicle");
            game.PauseSupply(truck,false);
            game.Distribute(side);
            Require(!hull.NeedsVehicleAmmo && hull.BlastAmmo==tank.Stats.BlastCapacity &&
                line.Delivered==cost && driver.Reserve==driver.Capacity-cost,"Assigned refill lost stores or missed the last round");
            game.CancelSupply(truck);

            var carrier=game.StageCheck(1,Role.IFV,driver.Position);
            --carrier.Leader.Ammo;
            driver.Reserve=carrier.Stats.RoundCost-1;
            game.Distribute(side);
            Require(carrier.Leader.NeedsVehicleAmmo && carrier.Reserve==carrier.Capacity &&
                driver.Reserve==carrier.Stats.RoundCost-1,"Carrier spent its own cargo or accepted a fractional refill");
            ++driver.Reserve;
            game.Distribute(side);
            Require(!carrier.Leader.NeedsVehicleAmmo && driver.Reserve==0,"Parked truck missed the final refill");

            driver.Reserve=driver.Capacity;
            var relay=game.StageCheck(1,Role.AFV,home.Position);
            --relay.Leader.Ammo;
            home.Ammo=relay.Stats.RoundCost;
            game.Distribute(side);
            Require(!relay.Leader.NeedsVehicleAmmo && home.Ammo==0 && driver.Reserve==driver.Capacity,
                "Depot failed to supply a vehicle with no cargo space");

            var team=game.StageCheck(1,Role.AntiArmor,driver.Position);
            driver.Reserve=carrier.Reserve=0;
            var launcher=team.People[0];
            int full=launcher.Ammo;
            --launcher.Ammo;
            team.Reserve=team.Stats.RoundCost-1;
            game.Distribute(side);
            Require(launcher.Ammo==full-1 && team.Reserve==team.Stats.RoundCost-1,"Partial reserve paid for a launch");
            ++team.Reserve;
            game.Distribute(side);
            Require(launcher.Ammo==full && team.Reserve==0,"Launcher missed a paid refill");
            var partner=team.People[1];
            int normal=partner.Ammo;
            --partner.Ammo;
            team.Reserve=1;
            game.Distribute(side);
            Require(partner.Ammo==normal && team.Reserve==0,"Partner could not use the last single store");
        }

        static void PartialPickup()
        {
            var game=new Skirmish(Vale.Load());
            var home=game.Company.Sites[0];
            var point=game.Prebuild(game.Company,Works.ForwardBase);
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            var unit=game.StageCheck(1,Role.Tank,point.Position);
            int cost=unit.Stats.RoundCost;
            driver.Reserve=cost-1;
            var target=EmptyGroup(game,unit);
            home.Ammo=cost;
            point.Reported=point.Goal/8+cost-1;
            Require(game.SupplyPickup(null,target.Position,target)==home &&
                game.SupplyPickup(null,target.Position,null)==point,"Pickup confused loose stores with a usable vehicle load");
            Require(game.PickupFirst(driver.Reserve,driver.Capacity,point.Position+Vector2.up*100,home,target),
                "Partly loaded truck skipped a necessary pickup");
            Require(game.SendTruck(null,target,truck,out var line)==null && line.Loading && line.Source==home,
                "Quick dispatch ignored the minimum load");
            point.Reported++;
            Require(game.SupplyPickup(null,target.Position,target)==point,"Newly available pickup was ignored");
        }

        static void FieldTruck()
        {
            var game=new Skirmish(Vale.Load());
            foreach (var side in new[]{game.Company,game.Rival})
            {
                var teams=game.Sections(side.Side);
                Require(teams.Count==3 && teams[0].Role==Role.Engineer && teams[1].Role==Role.Mole &&
                    teams[2].Role==Role.Hauler && teams[2].Reserve==teams[2].Capacity && teams[2].Reserve>0,
                    "Missing opening truck or changed opening shortcuts");
                Require(side.Count==teams.Count && side.Supplies==game.Rules.Supplies && side.Personnel==0 &&
                    side.Queue.Count==0 && side.Reserved==0 && side.Inbound.Fleet==1 && side.Slots>=side.Count,
                    "Opening truck consumed funds, staff, scheduled freight or recruitment space");
            }
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            var home=game.Company.Sites[0];
            Require(game.AvailableTruck(truck),"Starting truck already occupied");
            var team=game.StageCheck(1,Role.Line,driver.Position+Vector2.up*6);
            var group=game.Groups[team.Id];
            team.Reserve=0;
            home.Ammo=0;
            Require(game.SendTruck(null,group,null,out var line)==null && line.Truck==truck &&
                line.Source==home && line.Target==group && line.Delivered==0,"One-click dispatch failed");
            int before=driver.Reserve;
            game.Distribute(game.Company);
            Require(line.Delivered>0 && line.Delivered==team.Reserve && line.Delivered==before-driver.Reserve,
                "Group delivery did not spend the starting truck's cargo");
            Require(game.SendTruck(null,group,null,out var same)==null && same==line,
                "Repeated click reset an active route");
            var (_,post)=Network(game,game.Company);
            Require(game.SendTruck(post,null,null,out _)!=null && game.SupplyFor(truck)==line,
                "Automatic suggestion took a busy truck");
            game.SetPriority(post,Urgency.Paused);
            Require(game.SendTruck(post,null,truck,out _)!=null && game.SupplyFor(truck)==line,
                "Refused reroute replaced an accepted one");
            game.SetPriority(post,Urgency.Normal);
            Require(game.SendTruck(post,null,truck,out var next)==null && next!=line && next.Truck==truck &&
                next.Destination==post && game.Serving(null,group)==null && game.Serving(post,null)==next &&
                driver.Reserve==before-line.Delivered,"Explicit reassignment lost cargo or left a stale route");
            game.CancelSupply(truck);
            Require(game.AvailableTruck(truck) && game.Serving(post,null)==null,
                "Detached truck retained a route");
        }

        static void StockedGroup()
        {
            var game=new Skirmish(Vale.Load());
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            var park=driver.Position;
            var team=game.StageCheck(1,Role.Line,park+Vector2.right*91);
            var group=game.Groups[team.Id];
            var (stock,capacity)=group.ReportedSupply;
            float gap=Vector2.Distance(park,group.Position);
            Require(Mathf.RoundToInt(gap)==91 && driver.Reserve==driver.Capacity && stock==capacity && stock>0,
                $"Expected a loaded truck and a stocked team 91 m apart, got {gap:F1} m and {stock}/{capacity}");
            int issued=truck.Issued;
            Require(game.SendTruck(null,group,null,out var line)==null && line.Truck==truck,"Could not supply a stocked group");
            Advance(game,10);
            Require(line.Stage==SupplyStage.Standby && truck.Issued==issued && driver.Position==park &&
                !driver.Leader.TravelPending && line.Bay==null && line.Delivered==0,
                $"Full truck {line.Status} a full team, {truck.Issued-issued} orders, drove {Vector2.Distance(park,driver.Position):F1} m");
        }

        static void StandbyPickup()
        {
            var game=new Skirmish(Vale.Load());
            Advance(game,DeliverySchedule.First);
            var home=game.Company.Sites[0];
            var driver=game.Sections(1)[2];
            var team=game.StageCheck(1,Role.Line,home.Position+Vector2.right*100);
            var group=game.Groups[team.Id];
            var (stock,capacity)=group.ReportedSupply;
            Require(stock==capacity && home.Ammo>=driver.Capacity,"Expected a stocked group and a full pickup");
            driver.Reserve=0;
            Require(game.SendTruck(null,group,game.Groups[driver.Id],out var line)==null && line.Loading && line.Source==home,
                "Empty truck skipped pickup for a stocked group");
            for (int t=0;t<90*20 && line.Stage!=SupplyStage.Standby;t++) game.Tick();
            Require(line.Stage==SupplyStage.Standby && !line.Loading && driver.Reserve==driver.Capacity &&
                line.Delivered==0 && !driver.Leader.TravelPending && line.Bay==null,
                $"Truck {line.Status} with {driver.Reserve}/{driver.Capacity} after pickup for a stocked group");
        }

        // A new section's first roll call always reports full stores. Let the
        // members report the shortage through their leader and the radio.
        static void AwaitStock(Skirmish game,Group group,int expected)
        {
            for (int t=0;t<160 && group.ReportedSupply.stock!=expected;t++) game.Tick();
            Require(group.ReportedSupply.stock==expected,
                $"{group.Call} reported {group.ReportedSupply.stock} stores, expected {expected}");
        }

        static Group EmptyGroup(Skirmish game,Section team)
        {
            team.Reserve=0;
            foreach (var member in team.People) member.Ammo=member.BlastAmmo=0;
            var group=game.Groups[team.Id];
            AwaitStock(game,group,0);
            return group;
        }

        static Group EmptyGroup(Skirmish game,Vector2 at,string call="Brook") =>
            EmptyGroup(game,game.StageCheck(1,Role.Line,at,call));

        static void Contact(Skirmish game,Vector2 at) =>
            game.Headquarters.Receive(new Sighting(701,game.Ticks,"Observer",at,Vector2.left,Role.Line),game.Ticks);

        static void MovingGroup()
        {
            var game=new Skirmish(Vale.Load());
            var group=EmptyGroup(game,game.Company.Yard+Vector2.right*50);
            var start=group.Position;
            var halt=start+Vector2.right*100;
            Require(game.Move(group,halt),"Team refused the 100 m move");
            for (int t=0;t<160 && !group.EnRoute;t++) game.Tick();
            Require(group.EnRoute && group.Destination==halt,"No report of the march");
            var truck=game.Groups[2];
            int issued=truck.Issued, sent=0;
            Require(game.SendTruck(null,group,null,out var line)==null,"Could not supply a moving team");
            for (int t=0;t<60*20;t++)
            {
                game.Tick();
                if (truck.Issued==issued) continue;
                issued=truck.Issued;
                if (truck.Order!=Intent.Supply) continue;
                if (++sent==1)
                    Require(Vector2.Distance(truck.Destination,halt)<=game.Company.TruckReach,
                        $"First trip aimed at {truck.Destination} instead of the halt at {halt}");
            }
            Require(sent>0 && sent<=3 && Vector2.Distance(start,group.Position)>85 && line.Delivered>0,
                $"{sent} supply orders in 60 s, team walked {Vector2.Distance(start,group.Position):F1} m, delivered {line.Delivered}");
        }

        static void ContestedGroup()
        {
            var game=new Skirmish(Vale.Load());
            var home=game.Company.Yard;
            var group=EmptyGroup(game,home+Vector2.right*120);
            var contact=group.Position;
            Contact(game,contact);
            int clear=game.Ticks+Skirmish.ContactWindow;
            Require(game.SendTruck(null,group,null,out var line)==null,"Could not assign a truck during contact");
            game.Distribute(game.Company);
            Require(line.Stage==SupplyStage.Holding && line.WaitGroup==group && line.Bay.HasValue,
                $"Truck {line.Status} during contact near {group.Call}");
            var point=line.Bay.Value;
            var driver=game.Sections(1)[line.Truck.Id];
            Require(Vector2.Distance(point,contact)>=Skirmish.ContestRadius &&
                Vector2.Distance(point,home)<Vector2.Distance(contact,home),$"Unsafe stop at {point} for contact at {contact}");
            for (int t=game.Ticks;t<clear+Skirmish.ResumeTicks-1;t++)
            {
                game.Tick();
                Require(game.Contested(group)==(game.Ticks<clear),"Contact freshness did not follow the sighting time");
                Require(line.Stage==SupplyStage.Holding && line.Bay==point && line.Delivered==0,
                    "Truck left its safe stop before the quiet period elapsed");
            }
            Require(!driver.Leader.TravelPending && Vector2.Distance(driver.Position,point)<2,
                $"Truck never parked at {point}, stopped at {driver.Position}");
            Advance(game,1);
            Require(line.Stage==SupplyStage.Following && line.WaitGroup==null && line.Bay is Vector2 bay &&
                Vector2.Distance(bay,group.Position)<=game.Company.TruckReach,$"After the all-clear truck was {line.Status} at {line.Bay}");
            WalkUp(game,line,contact,point);
        }

        // A new report interrupts the resumed trip. The team can still
        // collect its load by walking back to the parked truck.
        static void WalkUp(Skirmish game,SupplyLine line,Vector2 contact,Vector2 point)
        {
            var driver=game.Sections(1)[line.Truck.Id];
            var stop=point+(contact-point).normalized*(game.Company.TruckReach-4);
            Require(game.Move(line.Target,stop),"Team could not approach the parked truck");
            for (int t=0;t<90*20 && line.Delivered==0;t++)
            {
                if (t%100==0) Contact(game,contact);
                game.Tick();
            }
            Require(line.Stage==SupplyStage.Holding && line.Bay==point && line.Delivered>0 &&
                driver.Reserve+line.Delivered==driver.Capacity,"Team could not collect stores at the safe stop");
        }

        static void ContestedSite()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(fob,Urgency.Paused);
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            Contact(game,post.Position+(post.Position-game.Company.Yard).normalized*(Skirmish.ContestRadius-5));
            Require(game.SendTruck(post,null,truck,out var line)==null,"Could not assign an outpost delivery");
            Advance(game,5);
            Require(line.Stage==SupplyStage.Holding && line.WaitSite==post && line.Bay is Vector2 stop &&
                !Skirmish.Contested(game.Headquarters,stop,game.Ticks) && driver.Reserve==driver.Capacity && post.Ammo==0,
                $"Outpost delivery {line.Status} with {driver.Reserve} stores during contact");
            game.PauseSupply(truck,true);
            for (int t=0;t<Skirmish.ContactWindow && game.Contested(post);t++) game.Tick();
            Require(line.Paused && !game.Contested(post),"Contact did not expire while the line was paused");
            game.PauseSupply(truck,false);
            Advance(game,1);
            Require(line.Stage==SupplyStage.Holding && line.WaitSite==post && line.Delivered==0,
                "Resume skipped the quiet period or forgot the outpost");
            for (int t=0;t<120*20 && line.Delivered==0;t++) game.Tick();
            Require(line.Delivered>0 && line.Delivered==post.Ammo && driver.Reserve+post.Ammo==driver.Capacity,
                $"Outpost received {post.Ammo} after contact, truck {line.Status} with {driver.Reserve} left");
        }

        static void ContestedRoad()
        {
            var game=new Skirmish(Vale.Load());
            // Run between scheduled yard arrivals so every store is accounted for.
            Advance(game,DeliverySchedule.First);
            var home=game.Company.Sites[0];
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null && home.Ammo>0,"No forward road or opening load");
            var run=fob.Run;
            int total=home.Ammo;
            fob.Capture=Skirmish.AdvanceClaim(fob,1,0);
            for (int t=0;t<10;t++) game.Tick();
            Require(run.Idle && run.AtHome && run.Destination==null && run.Cargo==0 && home.Ammo==total &&
                run.Reason==$"Waiting: fighting at {fob.Name}",$"Truck left for a contested base: {run.Reason}");
            for (int t=0;t<300 && (run.State!=Freight.Outbound || Vector2.Distance(run.Position,run.Home)<4);t++) game.Tick();
            int load=run.Cargo;
            Require(run.State==Freight.Outbound && run.Destination==fob && load>0 && home.Ammo+load==total,
                $"No loaded trip after capture cleared: {run.State} / {run.Reason}");
            var contact=fob.Position+(fob.Position-home.Position).normalized*(Skirmish.ContestRadius-5);
            Contact(game,contact);
            for (int t=0;t<20 && !run.TurnedBack;t++) game.Tick();
            Require(run.TurnedBack && run.Reason==$"Turned back: fighting at {fob.Name}" && run.Cargo==load &&
                fob.Ammo==0 && home.Ammo+run.Cargo==total,$"Truck did not turn back with its load: {run.State} / {run.Reason}");
            for (int t=0;t<30*20 && run.Cargo>0;t++)
            {
                if (t%100==0) Contact(game,contact);
                game.Tick();
            }
            Require(run.AtHome && run.Cargo==0 && home.Ammo==total && fob.Ammo==0 && run.Deliveries==0,
                $"Return lost stores: {home.Ammo} at home, {fob.Ammo} at base, {run.Cargo} aboard of {total}");
        }

        static Group ExtraTruck(Skirmish game,string call)
        {
            Require(game.FindBay(game.Company,Role.Hauler,out var bay),"No free truck bay");
            return game.Groups[game.StageCheck(1,Role.Hauler,bay,call).Id];
        }

        static void TruckLoss()
        {
            var game=new Skirmish(Vale.Load());
            var group=EmptyGroup(game,game.Company.Yard+Vector2.right*100);
            var truck=game.Groups[2];
            var held=ExtraTruck(game,"Held");
            var busy=ExtraTruck(game,"Busy");
            // The only eligible truck is farther away than either busy one.
            var spare=game.Groups[game.StageCheck(1,Role.Hauler,game.Company.Yard+Vector2.down*100,"Spare").Id];
            game.Stop(held);
            Require(game.SendTruck(null,group,truck,out var line)==null,"Could not start route before loss");
            Advance(game,3);
            Require(held.Holding && game.Move(busy,group.Position) && game.AvailableTruck(spare),"Replacement setup failed");
            game.Sections(1)[truck.Id].Leader.Health=Condition.Dead;
            for (int t=0;t<100 && game.SupplyFor(spare)==null;t++) game.Tick();
            var next=game.SupplyFor(spare);
            Require(game.SupplyFor(truck)==null && held.Holding && game.SupplyFor(held)==null &&
                busy.Order==Intent.Move && game.SupplyFor(busy)==null && next?.Target==group && next.Source==line.Source &&
                next.Stage==SupplyStage.Handoff && next.Why==$"Took over from {truck.Call}",
                $"Truck loss reassigned the wrong route: {next?.Truck.Call} / {next?.Status} / {next?.Why}");
            Require(game.Headquarters.Log.Exists(d=>d.Text==$"{truck.Call} lost / supply to {group.Call} stopped"),
                "Truck loss never named the interrupted delivery");
        }

        static void SeparateRoutes()
        {
            var game=new Skirmish(Vale.Load());
            ExtraTruck(game,"Second");
            var east=EmptyGroup(game,game.Company.Yard+Vector2.right*100);
            var south=EmptyGroup(game,game.Company.Yard+Vector2.down*100,"Grove");
            Require(game.SendTruck(null,east,null,out var first)==null,"No first truck");
            Require(game.SendTruck(null,south,null,out var second)==null && first.Truck!=second.Truck,"No independent second truck");
            var park=first.Truck.Position;
            Advance(game,3);
            int reach=game.Company.TruckReach;
            Require(first.Bay is Vector2 a && Vector2.Distance(a,east.Position)<=reach &&
                second.Bay is Vector2 b && Vector2.Distance(b,south.Position)<=reach,"Both trucks followed the same team");
            game.PauseSupply(first.Truck,true);
            Advance(game,3);
            Require(first.Paused && first.Bay==null && game.SupplyFor(first.Truck)==first &&
                game.Serving(null,south)==second && !second.Paused,"Pause changed another truck's route");
            game.PauseSupply(first.Truck,false);
            Advance(game,2);
            Require(first.Stage==SupplyStage.Following && first.Bay.HasValue && game.Serving(null,east)==first,
                "Resuming did not restore the original delivery");
            Require(game.Move(first.Truck,park) && game.SupplyFor(first.Truck)==null &&
                game.Serving(null,east)==null && game.Serving(null,south)==second,"Move did not detach just the interrupted truck");
        }

        static int Rank(List<Vector2> bays,Site site,Vector2 face)
        {
            for (int i=0;i<bays.Count;i++)
            {
                var offset=bays[i]-site.Position;
                if (Vector2.Dot(offset.normalized,face)>.95f) return i;
            }
            return bays.Count;
        }

        // Every site takes deliveries at the same bays, rear face first; a
        // scheduled truck unloads in one, and moves to the next when the
        // first is built over. Stores arrive only once it has unloaded.
        static void OccupiedPickup()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(post,Urgency.Paused);
            var run=fob.Run;
            for (int t=0;t<120*20 && run.State!=Freight.Unloading;t++) game.Tick();
            Require(run.State==Freight.Unloading,"truck never reached the FOB");
            var pad=run.Home;
            var parked=game.StageCheck(1,Role.Hauler,pad);
            game.Stop(game.Groups[parked.Id]);
            for (int t=0;t<120*20 && !run.AtHome;t++) game.Tick();
            Require(parked.Holding && (parked.Position-pad).sqrMagnitude<1 &&
                run.Home!=pad && run.AtHome && run.Base==run.Home,
                $"truck did not find a clear loading pad: {run.State} at {run.Position}, pickup {pad} -> {run.Home}, parked {parked.Position}");
        }

        static void Docks()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (fob,otherPost)=Network(game,f);
            // Keep the second trip on the same route after closing a bay.
            game.SetPriority(otherPost,Urgency.Paused);
            var roads=game.Map.Routes;
            var bays=new List<Vector2>();
            var again=new List<Vector2>();
            game.Bays(f,fob,bays);
            game.Bays(f,fob,again);
            Require(bays.Count>=6,$"only {bays.Count} bays at the FOB");
            for (int i=0;i<bays.Count;i++)
                Require(bays[i]==again[i] && Vector2.Distance(bays[i],fob.Position)>=Mathf.Min(fob.Plan.Width,fob.Plan.Depth)*.5f+4.49f,
                    $"bay {i} moved between two looks or stands inside the footprint");
            var home=(f.Sites[0].Position-fob.Position).normalized;
            Require(Vector2.Dot(bays[0]-fob.Position,home)>0 && Vector2.Dot(bays[bays.Count-1]-fob.Position,home)<0,
                "first bay is not on the home side, or the last not on the far side");

            // A hostile base reported on one flank puts that flank behind the other.
            var back=Footprint.ToWorld(Vector2.down,Vector2.zero,fob.Yaw);
            var flank=Mathf.Abs(Vector2.Dot(back,home))>.7071f ? Vector2.Perpendicular(back) : back;
            game.Headquarters.BaseReport(0,fob.Position+flank*60,true,game.Ticks+1);
            game.Bays(f,fob,again);
            Require(Rank(again,fob,-flank)<Rank(again,fob,flank),"bays did not turn away from a reported base");
            game.Headquarters.BaseReport(0,fob.Position-flank*60,true,game.Ticks+2);
            game.Bays(f,fob,again);
            Require(Rank(again,fob,flank)<Rank(again,fob,-flank),"bays did not follow the newer report");
            game.Headquarters.BaseReport(0,default,false,game.Ticks+3);

            // One truck's promise keeps another out, and lapses if not renewed.
            Require(game.DropPoint(fob,out var open) && bays.Contains(open),"no drop point shown for an open FOB");
            object first=new object(), second=new object();
            roads.HoldBay(first,open);
            Require(roads.BayTaken(open,second) && !roads.BayTaken(open,first) &&
                game.DropPoint(fob,out var other) && other!=open,"a promised bay was offered twice");
            roads.LeaveBay(first);
            Require(!roads.BayTaken(open,second),"a released bay stayed taken");
            roads.HoldBay(first,open);
            roads.NewTick(game.Ticks+400);
            Require(!roads.BayTaken(open,second),"an abandoned promise never lapsed");

            // The first trip may only open the road: follow trips until one carries stores.
            var run=fob.Run;
            var used=open;
            int cargo=0;
            // Measure actual wheel travel, independently of the gear flag.
            float backing=0;
            bool unloading=false;
            for (int t=0;t<360*20 && fob.Ammo==0;t++)
            {
                unloading=run.State==Freight.Unloading;
                if (unloading)
                {
                    Require(run.Bay is Vector2 bay && bays.Contains(bay) && Vector2.Distance(run.Position,bay)<.6f,
                        $"truck unloading at {run.Position}, not in its bay {run.Bay}: {run.Reason}");
                    Require(backing>2 && Vector2.Dot(run.Facing,run.Position-fob.Position)>0,
                        $"scheduled truck entered nose first, reversed {backing:F2} m");
                    used=run.Bay.Value;
                    cargo=run.Cargo;
                }
                var from=run.Position;
                game.Tick();
                backing=ReverseTravel(backing,from,run.Position,run.Facing);
            }
            Require(unloading && cargo>0 && fob.Ammo>0 && fob.Ammo<=cargo && run.Bay==null,
                $"{fob.Ammo} stores at the FOB from a load of {cargo}, truck {run.State} / {run.Reason}, bay {run.Bay}");
            Require(used==open,$"truck took {used}, not the open rear bay {open}");
            for (int t=0;t<120*20 && run.State!=Freight.Loading;t++) game.Tick();
            Require(run.AtHome && Vector2.Distance(run.Position,run.Home)<=SupplyRun.DockReach,
                $"truck never came back to load: {run.State} at {run.Position}, pad {run.Home} / {run.Reason}");

            // The rear bay is built over while the truck is away.
            roads.Block(used,3,Travel.Wheel);
            Require(!roads.Free(used,Travel.Wheel) && game.DropPoint(fob,out var next) && next!=used,
                "no fallback drop point for a blocked bay");
            int trips=run.Deliveries, stock=fob.Ammo;
            backing=0;
            for (int t=0;t<360*20 && run.Deliveries==trips;t++)
            {
                var from=run.Position;
                game.Tick();
                backing=ReverseTravel(backing,from,run.Position,run.Facing);
                if (run.State!=Freight.Unloading) continue;
                Require(backing>2,$"fallback bay entered nose first, reversed {backing:F2} m");
                Require(run.Bay is Vector2 bay && bay!=used && bays.Contains(bay) && roads.Free(bay,Travel.Wheel) &&
                    Vector2.Distance(run.Position,bay)<.6f,$"second delivery stopped at {run.Position}, bay {run.Bay}");
            }
            var pickup=run.Home;
            roads.Block(pickup,4,Travel.Wheel);
            for (int t=0;t<120*20 && !run.AtHome;t++) game.Tick();
            Require(run.AtHome && run.Home!=pickup && roads.Free(run.Home,Travel.Wheel) &&
                Vector2.Distance(run.Position,run.Home)<=SupplyRun.DockReach,
                $"truck could not return after construction covered {pickup}: {run.State} at {run.Position}, new pad {run.Home}");
            Require(run.Deliveries==trips+1 && fob.Ammo>stock,
                $"no delivery after the rear bay was blocked: {run.State} / {run.Reason} from {run.Position} via {run.Bay} load {run.Cargo} trips {trips} -> {run.Deliveries} stock {stock} -> {fob.Ammo}");
        }

        static float ReverseTravel(float prior,Vector2 from,Vector2 to,Vector2 facing)
        {
            float d=Vector2.Dot(from-to,facing);
            return d<-.0001f ? 0 : prior+d;
        }

        // A truck the player assigns stops in the site's bays too. Stopped
        // short of one, it tries another; the stores it hands over are
        // exactly the stores it loses.
        static void HoldRoute(bool blocked)
        {
            var game=new Skirmish(Vale.Load());
            var home=game.Company.Sites[0];
            var team=game.StageCheck(1,Role.Hauler,home.Position+Vector2.right*25);
            var truck=game.Groups[team.Id];
            var recipient=game.StageCheck(1,Role.Line,home.Position+Vector2.right*80);
            var target=game.Groups[recipient.Id];
            Require(game.AssignSupply(truck,home,target:target)==null,"could not start supply");
            game.Distribute(game.Company);
            Require(game.SupplyFor(truck)?.Stage==SupplyStage.Standby && !team.Leader.TravelPending,"truck left for a stocked team");
            EmptyGroup(game,recipient);
            for(int i=0;i<300 && !team.Leader.Walking;i++) game.Tick();
            Require(team.Leader.Walking,"supply truck never left");
            var driver=team.Leader;
            if (blocked) RoadChecks.BlockTrip(game,driver);
            game.PauseSupply(truck,true);
            var stopped=driver.Position;
            Advance(game,blocked?30:6);
            if (blocked) Require(!driver.Stalled && driver.Position==stopped,"paused route restarted a blocked trip");
            Require(game.SupplyFor(truck) is { Paused:true } && !team.Leader.Walking &&
                !truck.Pending && !truck.Holding && !team.Holding,"route pause became a permanent hold");
            game.Stop(truck);
            Advance(game,6);
            Require(game.SupplyFor(truck)==null && truck.Holding && team.Holding,"hold left a route attached");
            Require(!game.AvailableTruck(truck) && game.AvailableTruck(truck,selected:true),
                "held truck was offered automatically or unavailable for explicit assignment");
            Require(game.AssignSupply(truck,home,target:target)==null,"held truck refused reassignment");
            for (int i=0;i<300 && (!team.Leader.Walking || truck.Pending);i++) game.Tick();
            Require(game.SupplyFor(truck)!=null && !truck.Holding && !team.Holding && team.Leader.Walking,
                "new supply route kept hold");
            game.CancelSupply(truck);
            Advance(game,6);
            Require(game.AvailableTruck(truck) && !team.Leader.Walking && !team.Holding,
                "detaching a moving truck imposed a permanent Hold");
        }

        static void HauledDelivery()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            var roads=game.Map.Routes;
            Require(roads.Nearest(f.Yard+new Vector2(f.Side*16,10),Travel.Wheel,out var park),"nowhere to stage a truck");
            var carrier=game.StageCheck(1,Role.Hauler,park);
            carrier.Reserve=carrier.Capacity;
            var truck=game.Groups[carrier.Id];
            var bays=new List<Vector2>();
            game.Bays(f,post,bays);
            foreach (var bay in bays)
                Require(!roads.InTrench(bay) && (bay-post.Host.Door).sqrMagnitude>=25,"outpost bay in the trench or across the door");
            Require(game.DropPoint(post,out var rear),"no drop point at the outpost");
            Require(game.AssignSupply(truck,f.Sites[0],post)==null,"supply order refused");
            var line=game.SupplyFor(truck);
            for (int t=0;t<400 && line.Bay==null;t++) game.Tick();
            Require(line.Bay==rear,$"truck sent to {line.Bay}, not the rear bay {rear}: {line.Status}");

            // Halted on the way for more than five seconds: as good as blocked.
            game.PauseSupply(truck,true);
            for (int t=0;t<400 && carrier.Leader.Walking;t++) game.Tick();
            Require(!carrier.Leader.Walking && line.Bay==null && carrier.Reserve==carrier.Capacity && post.Ammo==0,
                "paused truck kept driving or handed over stores");
            game.PauseSupply(truck,false);
            for (int t=0;t<400 && line.Bay==null;t++) game.Tick();
            Require(line.Bay==rear && line.Balked==null,"a pause by order was counted against the rear bay");
            line.BayAt=game.Ticks-100;
            game.PauseSupply(truck,true);
            for (int t=0;t<400 && carrier.Leader.Walking;t++) game.Tick();
            game.PauseSupply(truck,false);
            line.Bay=rear;
            line.RetryAt=game.Ticks;
            for (int t=0;t<400 && (line.Bay==null || line.Bay==rear);t++) game.Tick();
            Require(line.Balked==rear && line.Bay is Vector2 second && second!=rear && bays.Contains(second),
                $"truck stopped short of {rear} was sent to {line.Bay} ({line.Status})");

            float backing=0;
            for (int t=0;t<240*20 && carrier.Reserve>0 && post.Ammo<post.Goal;t++)
            {
                var from=carrier.Position;
                game.Tick();
                backing=ReverseTravel(backing,from,carrier.Position,carrier.Leader.Facing);
            }
            Require(backing>2 && Vector2.Dot(carrier.Leader.Facing,carrier.Position-post.Position)>0,
                $"assigned truck reversed {backing:F2} m at {carrier.Position} while {line.Status} to {line.Bay}");
            int reach=f.ResupplyReach;
            Require(line.Delivered>0 && line.Delivered==carrier.Capacity-carrier.Reserve &&
                line.Bay is Vector2 deliveredAt && Vector2.Distance(carrier.Position,deliveredAt)<=SupplyRun.DockReach &&
                (carrier.Position-post.Position).sqrMagnitude<=reach*reach,
                $"delivered {line.Delivered} of {carrier.Capacity-carrier.Reserve} unloaded, {line.Status} at {carrier.Position}");
        }

        static (Site fob,Site post) Network(Skirmish game,Force f)
        {
            var fob=game.Prebuild(f,Works.ForwardBase);
            // A forward post, clear of the yard's loading road.
            float yaw=f.Side>0 ? 0 : 180;
            var spot=game.FindSite(f,Works.Outpost,f.Yard+new Vector2(f.Side*50,8),yaw,4);
            Require(spot.HasValue,"no room for an outpost");
            game.Complete(new Assignment { Type=Works.Outpost, Side=f.Side, Start=spot.Value, End=spot.Value, Yaw=yaw, Watch=PostRoster.Infantry });
            var post=f.Sites[f.Sites.Count-1];
            Require(fob!=null && post!=null && post.Type==Works.Outpost && post.Host!=null,"no room for a FOB and an outpost");
            Require(post.Parent!=null && fob.Parent==f.Sites[0],"sites not linked to the main FOB");
            return (fob,post);
        }

        // With zero input, a new FOB and an outpost hold stores within six
        // minutes, and the resident force's FOB is supplied by the same rules.
        static void Automatic()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            var rival=game.Prebuild(game.Rival,Works.ForwardBase);
            Require(rival!=null,"no room for a resident FOB");
            string trace="";
            for (int t=0;t<360*20 && (fob.Ammo==0 || post.Ammo==0 || rival.Ammo==0);t++)
            {
                game.Tick();
                if (t%200==0) trace+=$" [{t/20}s {fob.Run.State} {fob.Run.Position} cargo {fob.Run.Cargo} idle {fob.Run.Idle} {fob.Run.Reason} dest {fob.Run.Destination?.Name} hq {game.Sites[0].Ammo} del {fob.Run.Deliveries}]";
            }
            Require(fob.Ammo>0,$"FOB never stocked at {fob.Position}, pad {fob.Run.Home}:{trace}");
            Require(post.Ammo>0,$"outpost at {post.Position} (parent {post.Parent?.Name}) never stocked: FOB {fob.Ammo}, HQ heard {fob.Reported}:{trace}");
            Require(rival.Ammo>0,$"resident FOB never stocked: {rival.Run.State} / {rival.Run.Reason}");
            Require(post.Reported>0 || fob.Reported>0,"headquarters never heard of a delivery");
        }

        static void PartialLoad()
        {
            var game=new Skirmish(Vale.Load());
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No room for a forward base");
            float opening=game.Supplies;
            float FreightIncome() => game.Supplies-opening-game.Inbound.Deliveries*game.Company.DeliveryStores;
            fob.Target=0;
            Advance(game,90);
            Require(fob.Run.Linked && fob.Run.Idle && FreightIncome()==0,
                "Opening an empty supply road must establish the link without earning supplies");
            fob.Target=Skirmish.Load/2;
            var stop=new FieldView.FreightStop();
            int landings=0;
            bool received=false;
            for (int i=0;i<90*Production.TicksPerSecond;i++)
            {
                game.Tick();
                var before=stop.Pose;
                bool transferring=stop.Handling;
                stop.Sample(game,fob.Run,0);
                if (!stop.Handling && !stop.Received) continue;
                Require(stop.Pose.Single && stop.Pose.BackAcross==0,"half load created an extra skid");
                if (transferring && FieldView.FreightPose.Landed(before.FrontAcross,stop.Pose.FrontAcross)) ++landings;
                received|=stop.Received && stop.Pose.Weight==0;
            }
            Require(landings==2 && received,$"single skid landed {landings} times, received {received}");
            Require(fob.Ammo==fob.Target && fob.Run.Idle && FreightIncome()==SupplyRun.Shipment/2,
                $"Half load earned {FreightIncome()} supplies, stock {fob.Ammo}, truck {fob.Run.Reason}");

            // Simulate a second delivery filling the store before the truck
            // gets there. The surplus must travel back to the loading pad.
            var run=fob.Run;
            fob.Target+=Skirmish.Load;
            for (int i=0;i<1200 && run.State!=Freight.Outbound;i++) game.Tick();
            int sent=run.Cargo;
            Require(sent>12 && run.State==Freight.Outbound,"no truck for the concurrent delivery");
            fob.Ammo=fob.Goal-12;
            for (int i=0;i<2400 && run.State!=Freight.Homebound;i++) game.Tick();
            Require(run.State==Freight.Homebound && fob.Ammo==fob.Goal && run.Cargo==sent-12,
                $"overlapping delivery left {fob.Ammo}/{fob.Goal}, returning {run.Cargo} of {sent}");
            for (int i=0;i<2400 && !run.AtHome;i++) game.Tick();
            int stock=game.Sites[0].Ammo;
            Require(run.AtHome && run.Cargo==sent-12,"excess stores vanished before returning");
            game.Tick();
            Require(run.Cargo==0 && game.Sites[0].Ammo>=stock+sent-12,"excess cargo never returned to the yard");
        }

        // A paused road gets no trucks; resuming it brings stores.
        static void Paused()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(post,Urgency.Paused);
            Advance(game,240);
            Require(post.Ammo==0,$"paused road still delivered {post.Ammo}");
            Require(fob.Ammo>0,"the FOB starved while the outpost road was paused");
            game.SetPriority(post,Urgency.High);
            for (int t=0;t<300*20 && post.Ammo==0;t++) game.Tick();
            Require(post.Ammo>0,$"resumed road never delivered: {fob.Run.State} / {fob.Run.Reason}");
        }

        static void ReprioritizePickup()
        {
            var game=new Skirmish(Vale.Load());
            var yard=game.Company.Sites[0];
            yard.Ammo=720;
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(post,Urgency.Paused);
            var run=fob.Run;
            for (int t=0;t<120*20 && !(run.Deliveries>0 && run.AtHome && run.Cargo>0);++t) game.Tick();
            Require(run.AtHome && run.Destination==fob && run.Cargo>0 && run.Deliveries==1,
                "second load was not staged at the yard");
            int stock=yard.Ammo+fob.Ammo+post.Ammo+run.Cargo;
            game.SetPriority(post,Urgency.High);
            game.Tick();
            Require(run.Destination==post && yard.Ammo+fob.Ammo+post.Ammo+run.Cargo==stock,
                "new road priority ignored at pickup or lost stores");
            for (int t=0;t<120*20 && run.State!=Freight.Outbound;++t) game.Tick();
            Require(run.State==Freight.Outbound && run.Destination==post,"second load left for the wrong site");
            game.SetPriority(fob,Urgency.High);
            game.Tick();
            Require(run.Destination==post && run.Cargo>0,"a priority change diverted a truck already on the road");
        }

        // An outpost whose radio is cut reports only by runner.
        static void Runner()
        {
            var game=new Skirmish(Vale.Load());
            var (_,post)=Network(game,game.Company);
            game.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            Advance(game,6);
            Require(game.Company.Queue.Count==1,"no automatic order to supersede");
            var training=game.Company.Queue[0];
            for (int t=0;t<training.DurationTicks && training.Left>1;t++) game.Tick();
            Require(training.Left==1,"could not reach the last training tick");
            float stock=game.Company.Supplies;
            var infantry=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[infantry.Id],post.Host),"posting refused");
            Require(game.Company.Queue.Count==0 && game.Company.Reserved==0 && game.Company.Supplies==stock+training.Cost,
                "manual staffing failed to refund the last tick of automatic training");
            Advance(game,20);
            Require(game.PostGroup(post,Role.Line)==game.Groups[infantry.Id] &&
                game.SetPostRequest(post,Role.Line,false)==null && game.Groups[infantry.Id].Target==post.Host.Id &&
                game.Company.Queue.Count==0,"turning off the watch redirected a manual team or bought duplicate infantry");
            Require(game.Posted(post,PostDuty.Observer)==1 && game.Posted(post,PostDuty.Runner)==1,
                $"duties: observers {game.Posted(post,PostDuty.Observer)}, runners {game.Posted(post,PostDuty.Runner)}");
            game.Jam(post,600);
            Require(game.RadioCut(post),"radio not cut");
            int before=post.ReportedAt;
            for (int t=0;t<120*20 && post.ReportedAt==before;t++) game.Tick();
            Require(post.ReportedAt>before,"no report reached headquarters while the radio was cut");
            bool ran=false;
            foreach (var d in game.Headquarters.Log) ran|=d.Text.StartsWith("Runner from "+post.Name,StringComparison.Ordinal);
            Require(ran,"report did not come by runner");
        }

        // People already posted carry stores on foot: what leaves the source
        // is what arrives, nobody is bought, a direct order ends the job and
        // an empty network is reported instead of walked to.
        static void SupplyRunners()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (fob,post)=Network(game,f);
            game.SetPriority(fob,Urgency.Paused);
            game.SetPriority(post,Urgency.Paused);
            f.Sites[0].Ammo+=200;
            Advance(game,6);
            while (f.Queue.Count>0) game.CancelProduction(0);
            Require(game.SendRunner(post)!=null && post.Runners==default,
                "a runner was assigned with nobody posted");
            var team=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            var group=game.Groups[team.Id];
            Require(game.Garrison(group,post.Host),"posting refused");
            Advance(game,20);
            int groups=game.Groups.Count;
            // An accepted halt takes priority before the next outpost review.
            while (game.Ticks%20!=7) game.Tick();
            game.Stop(group);
            for (int i=0;i<100 && !team.Holding;i++) game.Tick();
            Require(team.Holding && team.Leader.Inside && team.Leader.PostedAt==post,
                "missed the gap between radio delivery and the outpost review");
            Require(game.SendRunner(post)!=null && post.Runners==default,
                "runner accepted a stale posting after Hold");
            Require(game.Garrison(group,post.Host),"reposting after Hold refused");
            Advance(game,5);
            Require(game.SendRunner(post)==null && post.Runners.fetching==1 && post.Ammo==0,"runner refused or stores already present");
            int taken=0;
            for (int t=0;t<300*20 && post.RunnerStores==0;++t)
            {
                var source=post.Runners.source;
                int shelf=source?.Ammo ?? 0, landed=game.Inbound.Deliveries, held=0, carried=0;
                foreach (var p in team.People) held+=p.Carry;
                game.Tick();
                foreach (var p in team.People) carried+=p.Carry;
                if (carried<=held) continue;
                taken+=carried-held;
                Require(game.RecallRunners(post)!=null && post.RunnerCarry==carried,
                    "recall interrupted a load already on its way back");
                Require(source!=null && source!=post && !source.Lost && carried-held<=Skirmish.RunnerLoad,
                    $"picked up {carried-held} from {source?.Name}");
                Require(game.Inbound.Deliveries!=landed || shelf-source.Ammo==carried-held,
                    $"{source.Name} gave up {shelf-source.Ammo} for a load of {carried-held}");
            }
            Require(taken>0 && post.RunnerStores==taken && post.Ammo>0 && post.Ammo<=taken,
                $"carried {taken}, handed in {post.RunnerStores}, stock {post.Ammo}: {post.Runners}");
            Advance(game,5);
            Require(game.Groups.Count==groups && f.Queue.Count==0 && post.Runners==default && post.RunnerStores==taken,
                "one trip bought a team or started another trip");
            Require(game.SendRunner(post)==null && game.SendRunner(post)==null && post.Runners.fetching==2,
                "two orders did not send two people");
            for (int t=0;t<30*20 && !Array.Exists(team.People,p=>p.Errand==RunnerLeg.Outbound);t++) game.Tick();
            Require(game.RecallRunners(post)==null && post.Runners.fetching==0 && post.Runners.returning>0,
                "recall did not stop both pickups");
            for (int t=0;t<60*20 && post.Runners!=default;t++) game.Tick();
            Require(post.Runners==default && post.RunnerStores==taken,"recalled runners kept working");
            Require(game.SendRunner(post)==null,"could not send another runner after recall");
            Require(game.Move(group,post.Host.Door+Vector2.right*14),"posted team refused a move");
            Advance(game,3);
            Require(post.Runners==default,"an ordered team kept running");
            foreach (var p in team.People) Require(p.ErrandTo==null && p.Errand==RunnerLeg.None && p.PostedAt==null,"a runner ignored the order");
            int stock=post.Ammo;
            Require(game.Garrison(group,post.Host),"second posting refused");
            Advance(game,25);
            foreach (var site in f.Sites) if (site!=post) site.Ammo=0;
            Require(game.SendRunner(post)!=null && post.Runners==default && post.Ammo<=stock && post.RunnerStores==taken,
                "a runner set out without a stocked source");
            f.Sites[0].Ammo=200;
            Advance(game,3);
            Require(post.Runners==default && game.SendRunner(post)==null,"restocking should require a fresh order");
            var pickup=post.Runners.source;
            for (int t=0;t<300*20 && post.Runners!=default;++t)
            {
                pickup.Ammo=0;
                game.Tick();
            }
            Require(post.Runners==default && post.RunnerStores==taken,"an empty pickup repeated or created supplies");
        }

        static void RunnerHandover()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (fob,post)=Network(game,f);
            game.SetPriority(post,Urgency.Paused);
            game.SetPriority(fob,Urgency.Paused);
            f.Sites[0].Ammo=720;
            post.Ammo=post.Goal;
            var team=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            var group=game.Groups[team.Id];
            Require(game.Garrison(group,post.Host),"first posting refused");
            Advance(game,20);
            post.Ammo=post.Goal;
            Require(game.ToggleRunner(post)==null && post.RepeatRunner,"automatic runner refused");
            Advance(game,2);
            game.Jam(post,90);
            post.NextReport=game.Ticks;
            Advance(game,1);
            var courier=Array.Find(team.People,p=>p.Errand!=RunnerLeg.None && p.ErrandTo==null);
            Require(courier!=null && post.Runners.fetching==0,"report not dispatched by the posted courier");
            post.Ammo=post.Goal-6;
            Advance(game,1);
            Require(post.Runners.fetching==1,"report mistaken for inbound stores");
            Require(game.ToggleRunner(post)==null && !post.RepeatRunner,"runner release refused");
            for (int t=0;t<180*20 && (post.Runners!=default || courier.Errand!=RunnerLeg.None);++t) game.Tick();
            Require(post.RunnerStores>0 && post.Runners==default,"released runner abandoned the delivery");
            post.Ammo=post.Goal;
            post.JamUntil=0;
            Require(game.ToggleRunner(post)==null,"runner reassignment refused");
            Advance(game,2);
            courier.Health=Condition.Injured;
            post.Ammo=0;
            Advance(game,2);
            Require(courier.Errand==RunnerLeg.None && post.Runners.fetching==1,
                "injured runner prevented a fit replacement");
            var spot=game.FindSite(f,Works.Outpost,post.Position+Vector2.up*35,0,14);
            Require(spot.HasValue,"second post blocked");
            game.Complete(new Assignment { Type=Works.Outpost, Side=f.Side, Start=spot.Value, End=spot.Value });
            var next=f.Sites[f.Sites.Count-1];
            Require(game.Garrison(group,next.Host) && game.Move(group,post.Host.Door+Vector2.right*14),
                "could not supersede a transfer");
            Advance(game,5);
            Require(Array.TrueForAll(team.People,p=>p.PostedAt==null && p.Errand==RunnerLeg.None) &&
                post.Runners.fetching==0 && post.RunnerCarry==0,"superseded transfer left someone posted");
        }

        static void PlannedWatch(bool empty)
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=600;
            f.Personnel=30;
            var spot=game.FindSite(f,Works.Outpost,f.Yard,0,16);
            Require(spot.HasValue && game.Commission(Works.Outpost,spot.Value,spot.Value,game.Groups[0])==null,
                "could not commission a planned outpost");
            var job=f.Works[0];
            Require(job.Watch.Slots==0 && game.SetWatch(job,PostRoster.Infantry)==null &&
                job.Watch.Has(Role.Line) && game.SetWatch(job,PostRoster.Empty)==null,
                "could not decline the infantry before completion");
            var watch=PostRoster.Empty;
            if (!empty)
            {
                watch=watch.With(Role.Medic,true).With(Role.Guard,true);
                Require(game.SetWatch(job,watch)!=null && job.Watch.Slots==0,"locked roster was partially accepted");
                ResearchChecks.Unlock(game,Role.Guard);
                ResearchChecks.Unlock(game,Role.Mortar);
                Require(game.SetWatch(job,watch)==null,"unlocked roster refused");
                var overflow=watch.With(Role.Line,true).With(Role.Mortar,true);
                Require(game.SetWatch(job,overflow)!=null && job.Watch.Slots==2 && !job.Watch.Has(Role.Line) &&
                    !job.Watch.Has(Role.Mortar),"overcrowded edit changed the accepted plan");
            }
            Advance(game,6);
            Require(f.Works.Contains(job) && f.Queue.Count==0 && f.Reserved==0 &&
                f.Supplies==600-job.Paid && f.Personnel==30-job.Staff,"crew charged during construction");
            for (int t=0;t<240*20 && f.Works.Contains(job);++t) game.Tick();
            var post=f.Sites[f.Sites.Count-1];
            Require(post.Type==Works.Outpost && post.Host.Capacity==PostRoster.Capacity &&
                !game.PostRequested(post,Role.Line) && game.SetWatch(job,PostRoster.Infantry)!=null,
                "completed outpost lost the plan or still accepted construction edits");
            Advance(game,6);
            Require(f.Queue.Count==watch.Slots && f.Reserved==watch.Slots &&
                game.PostVacancies(f,post)==post.Host.Capacity-watch.Seats,"reservation disagrees with the plan");
            if (empty)
            {
                Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1,
                    "empty plan prevented a later team request");
                return;
            }
            var first=f.Queue[0];
            var second=f.Queue[1];
            Require(first.Role!=second.Role && watch.Has(first.Role) && watch.Has(second.Role) &&
                first.Outpost==post && second.Outpost==post && first.Cost+second.Cost==watch.Cost(f) &&
                first.Staff+second.Staff==watch.Personnel,"planned costs or dispatch destination changed");
            Require(game.PostEta(post,second.Role)==first.Seconds+second.Seconds &&
                game.PostGroup(post,second.Role)==null,"dispatch ETA did not account for the earlier order");
            game.CancelProduction(0);
            Require(game.PostEta(post,second.Role)==second.Seconds,"ETA did not move up on cancellation");
        }

        static void RedirectWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            f.Supplies=600;
            f.Personnel=30;
            int before=game.Groups.Count;
            for (int t=0;t<90*20 && game.Groups.Count==before;t++) game.Tick();
            Require(game.Groups.Count==before+1 && game.Sections(1)[before].ExitPost==post,
                "Missing reinforcement on the approach");
            Require(game.Move(game.Groups[before],f.Yard),"Could not redirect incoming team");
            Require(!game.PostRequested(post,Role.Line) && game.PostGroup(post,Role.Line)==null,
                "redirect left a live replacement request until the next review");
            Advance(game,120);
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 && game.Groups.Count==before+1,
                "Reassigning a living team silently purchased a replacement");
            Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1,
                "Could not explicitly renew the watch");
            int next=game.Groups.Count;
            for (int t=0;t<90*20 && game.Groups.Count==next;t++) game.Tick();
            Require(game.Groups.Count>next && game.Groups[next].Staffing!=null,
                "renewed request never received its team");
            Require(game.SetPostRequest(post,Role.Medic,true)==null && f.Queue.Count==1,"second request missing");
            post.Host.Integrity=0;
            game.Tick();
            Require(game.Groups[next].Staffing==null && f.Reserved==0 && f.Queue.Count==0,
                "lost post retained its team or production reservation");
        }

        static void ManualWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            f.Supplies=600;
            f.Personnel=30;
            int before=game.Groups.Count;
            for (int t=0;t<90*20 && game.Groups.Count==before;t++) game.Tick();
            var team=game.Groups[before];
            Require(game.Sections(1)[before].ExitPost==post && game.Garrison(team,post.Host),
                "could not take over the incoming team");
            Advance(game,2);
            Require(!game.PostRequested(post,Role.Line) && game.SetPostRequest(post,Role.Line,false)==null &&
                team.Target==post.Host.Id,"manual first order was mistaken for automatic dispatch");
            for (int t=0;t<120*20 && team.Held==0;t++) game.Tick();
            Require(team.Held>0,"team did not arrive");
            var other=game.Prebuild(Works.Outpost);
            Require(other!=null && game.Garrison(team,other.Host),"could not redirect between posts");
            game.Stop(team);
            Advance(game,5);
            Require(team.Holding && team.Held>0 && game.PostStatus(post,Role.Line)=="Holding" &&
                game.PostVacancies(f,post)<post.Host.Capacity,"stationary team shown leaving or seats released");
            foreach (var person in game.Sections(1)[team.Id].People)
                Require(person.PostedAt==null && person.ErrandTo==null && person.Errand==RunnerLeg.None,
                    "superseded transfer left an old post duty running after Hold");
        }

        static void StandingWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            f.Supplies=600;
            f.Personnel=30;
            Advance(game,4);
            Require(game.PostRequested(post,Role.Line) && f.Queue.Count==0,"no time to decline the default watch");
            Advance(game,2);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Line && f.Queue[0].Source==post.Parent &&
                f.Queue[0].Outpost==post && f.Reserved==1,"default watch did not order from the supply FOB");
            game.CancelProduction(0);
            Advance(game,2);
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 && f.Reserved==0 &&
                f.Supplies==600 && f.Personnel==30,"cancelled watch was bought again or not refunded");
            Require(game.SetPostRequest(post,Role.Guard,true)!=null && !game.PostRequested(post,Role.Guard),
                "watch bypassed research");
            ResearchChecks.Unlock(game,Role.Mortar);
            ResearchChecks.Unlock(game,Role.Guard);
            f.Personnel=0;
            Require(game.SetPostRequest(post,Role.Mortar,true)==null && f.Queue.Count==0 &&
                game.CheckRecruit(f,Role.Mortar,false,post,out _).Missing==MissingResource.Personnel &&
                game.PostStatus(post,Role.Mortar)==game.RecruitError(Role.Mortar,post),"missing personnel not reported");
            f.Personnel=30;
            Advance(game,1);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar,"watch did not recover after recruits arrived");
            Require(game.SetPostRequest(post,Role.Guard,true)==null && game.SetPostRequest(post,Role.Medic,true)==null &&
                game.SetPostRequest(post,Role.Guard,true)==null && f.Reserved==3 && f.Queue.Count==3 &&
                game.PostVacancies(f,post)==1,"watch overbooked, duplicated or left out a team");
            Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==3 &&
                game.PostStatus(post,Role.Line)==game.RecruitError(Role.Line,post),"over-capacity request charged without seats");
            game.SetPostRequest(post,Role.Guard,false);
            Advance(game,1);
            Require(f.Queue.Count==3 && f.Queue[2].Role==Role.Line && game.PostVacancies(f,post)==0,
                "freeing seats did not admit a waiting team");
            game.SetPostRequest(post,Role.Line,false);
            game.SetPostRequest(post,Role.Medic,false);
            int first=game.Groups.Count;
            for (int i=0;i<60*20 && game.Groups.Count==first;++i) game.Tick();
            Require(game.Groups.Count==first+1 && game.Sections(1)[first].ExitPost==post,"no march to the ring");
            foreach (var p in game.Sections(1)[first].People)
                for (int i=0;i<5 && p.Health!=Condition.Dead;i++) p.ResolveInjury(game.Map,true,0,game.Ticks);
            Advance(game,3);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar && f.Queue[0].Outpost==post &&
                game.PostGroup(post,Role.Mortar)==null && game.PostEta(post,Role.Mortar)>0,
                "watch did not replace a team lost in transit");
            int replacement=game.Groups.Count;
            for (int i=0;i<120*20 && game.PostStatus(post,Role.Mortar)!="On duty";++i) game.Tick();
            Require(game.Groups.Count==replacement+1 && game.PostGroup(post,Role.Mortar)==game.Groups[replacement] &&
                game.PostEta(post,Role.Mortar)==0 && game.Groups[replacement].Target==post.Host.Id &&
                game.Groups[replacement].Held>0 && f.Queue.Count==0,"watch failed to arrive once");
            Require(game.SetPostRequest(post,Role.Mortar,false)==null && game.Groups[replacement].Target!=post.Host.Id,
                "standing team was not released");
            Advance(game,10);
            Require(game.PostVacancies(f,post)==post.Host.Capacity && f.Queue.Count==0,"dismissed watch kept its seats");
        }
    }
}
