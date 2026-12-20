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
            MineClearance();
            FieldTruck();
            StockedGroup();
            StandbyPickup();
            MovingGroup();
            ShiftedHalt();
            ContestedGroup();
            ContestedSite();
            ContestedRoad();
            TruckLoss();
            SeparateRoutes();
            PersonalLoads();
            HullRepair();
            LocalInfantry();
            PartialPickup();
            Automatic();
            RelaySupply();
            BaseTruckOrder();
            ConvoyOrders();
            OccupiedTruck(danger:false);
            OccupiedTruck(danger:true);
            PartialLoad();
            EmptyTransfer();
            LostPickup();
            Paused();
            SwitchRoadAtPickup();
            Runner();
            AutomaticRunner();
            RunnerPickup();
            RunnerOrders();
            RunnerHandover();
            PostOrders();
            ForwardOrders();
            PlannedWatch(false);
            PlannedWatch(true);
            StandingWatch();
            BlockedWatch();
            RecoverWatch();
            RedirectWatch();
            ManualWatch();
            HauledDelivery();
            HoldRoute(false);
            HoldRoute(true);
            BayChoice();
            Docks();
            OccupiedPickup();
            ReturnRetry();
            PickupBesideWreck();
            DisconnectedPickup();
            OccupiedApproach();
        }

        static void MineClearance()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            void Work(Group crew,MineOrder order,Vector2 at)
            {
                var error=game.MineOrderAt(crew,order,at,true);
                Require(error==null,$"{order} at {at} / {error}");
                Advance(game,order==MineOrder.Clear ? 3 : 4);
            }

            var site=game.Company.Yard+Vector2.right*200;
            game.Company.Sites[0].Ammo=Skirmish.Load;
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=site,End=site });
            var run=game.Company.Sites[^1].Run;
            for (int i=0;i<300 && !run.Bay.HasValue;i++) game.Tick();
            Require(run.Bay.HasValue && run.Cargo>0,"No loaded truck for the mined bay");
            var bay=run.Bay.Value;
            var across=Vector2.Perpendicular((bay-site).normalized);
            var crew=game.Groups[game.StageCheck(1,Role.Engineer,bay+across*12).Id];
            Work(crew,MineOrder.AT,bay);
            for (int i=0;i<1800 && !run.WaitingForClearance;i++) game.Tick();
            Advance(game,22);
            Require(run.WaitingForClearance && run.Bay==bay && !run.TurnedBack && run.Cargo>0 &&
                !game.Minefields[0].Contains(run.Position),"Truck entered a marked bay or dropped the load");
            Work(crew,MineOrder.Clear,bay);
            for (int i=0;i<600 && run.Deliveries==0;i++) game.Tick();
            Require(run.Deliveries==1 && !run.WaitingForClearance,"Cleared truck never delivered");

            var point=new Vector2(100.5f,256.5f);
            crew=game.Groups[game.StageCheck(1,Role.Engineer,point+Vector2.up*14).Id];
            Work(crew,MineOrder.AP,point);
            var patient=game.StageCheck(1,Role.Line,point).Leader;
            patient.Health=Condition.Injured;
            patient.Duty=Duty.Resting;
            patient.RestUntil=int.MaxValue;
            var medic=game.StageCheck(1,Role.Medic,point+Vector2.left*12).Leader;
            medic.Assist(game.Map,patient,tick:game.Ticks);
            Advance(game,16);
            Require(patient.Helper==medic && patient.Aid==0 && !game.Minefields[0].Contains(medic.Position),
                "Medic abandoned the casualty or ignored the marked approach");
            Work(crew,MineOrder.Clear,point);
            Advance(game,10);
            Require(patient.Health==Condition.Fit && game.AllGrenades.Count==0,"Medic never resumed after clearance");
        }

        static void HullRepair()
        {
            var game=new Skirmish(Vale.Load());
            game.StageEncounter(0);
            var f=game.Company;
            var tank=game.StageCheck(1,Role.Tank,f.Yard+Vector2.right*70);
            var hull=tank.Leader;
            var truck=game.StageCheck(1,Role.Hauler,hull.Position+Vector2.up*8);
            truck.Reserve=0;
            hull.Wound(false,game.Ticks,3);
            f.Supplies=12;
            Advance(game,8);
            Require(hull.Injuries==3 && f.Supplies==12,"Empty truck repaired the tank");
            truck.Reserve=truck.Capacity;
            Advance(game,3);
            Require(hull.Injuries==3 && hull.Aid>0,"Repair skipped the service interval");
            hull.Wound(false,game.Ticks);
            Advance(game,3);
            Require(hull.Injuries==4 && hull.Aid==0 && f.Supplies==12,"Repair continued under fire");
            Advance(game,1); // The first edge delivery also arrives at 15 seconds.
            f.Supplies=12;
            Advance(game,8);
            Require(hull.Injuries==3 && f.Supplies==0,"Wrong repair debit or unpaid hull points");
            f.Supplies=100;
            hull.Wound(false,game.Ticks,Profile.Durability(Role.Tank));
            Advance(game,10);
            Require(!hull.Mobile && hull.Injuries==Profile.Durability(Role.Tank) && f.Supplies==100,
                "Serviced a wreck");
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
            Require(game.AssignSupply(truck,home,target:game.Groups[0])==null,"Could not reserve the truck for another team");
            AwaitStock(game,game.Groups[tank.Id],hull.Ammo*cost);
            game.Distribute(side);
            Require(driver.Reserve==driver.Capacity && hull.NeedsVehicleAmmo,"Truck gave another team's stores to a vehicle");
            Require(game.AssignSupply(truck,home,target:game.Groups[tank.Id])==null,"Could not assign a vehicle refill");
            var line=game.SupplyFor(truck);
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
            hull.Position=home.Position;
            --hull.Ammo;
            home.Ammo=cost;
            game.Distribute(side);
            Require(!hull.NeedsVehicleAmmo && home.Ammo==0 && driver.Reserve==driver.Capacity,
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

        static void LocalInfantry()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (post,guard)=RunnerPost(game,stocked:true);
            Advance(game,20);
            Require(guard.Leader.Inside && guard.Leader.PostedAt==post,"Guard never reached its outpost");
            foreach (var site in f.Sites) site.Ammo=0;
            var truck=game.Sections(1)[2];
            truck.Leader.Position=truck.Leader.Previous=post.Position+Vector2.up*12;
            Require(truck.Supply==null && !truck.Leader.TravelPending,"Post needs an idle truck competing for stores");
            truck.Reserve=0;
            post.Ammo=post.Goal/8+1;
            game.Distribute(f);
            Require(truck.Reserve==1 && post.Ammo==post.Goal/8,"A parked truck emptied the local reserve");
            truck.Reserve=0;
            var line=game.StageCheck(1,Role.Line,post.Position+Vector2.right*55);
            var near=line.People[1];
            var far=line.People[2];
            line.Leader.Position=post.Position+Vector2.right*55;
            near.Position=post.Position+Vector2.right*35;
            far.Position=post.Position+Vector2.right*36;
            line.Reserve=line.Leader.Ammo=near.Ammo=far.Ammo=0;
            guard.Reserve=guard.People[0].Ammo=guard.People[1].Ammo=0;
            post.Reported=post.Goal;
            post.Ammo=2;
            post.NextReport=game.Ticks+600;
            game.Distribute(f);
            Require(post.Ammo==0 && truck.Reserve==0 && guard.People[0].Ammo+guard.People[1].Ammo==1 && near.Ammo==1 &&
                line.Reserve==0 && line.Leader.Ammo==0 && far.Ammo==0,"Last two stores missed a squad or reached a remote member");

            var at=game.StageCheck(1,Role.AntiArmor,post.Position+Vector2.right*28);
            at.Leader.Ammo=at.Reserve=0;
            at.Leader.Position=post.Position+Vector2.right*28;
            int cost=at.Stats.RoundCost;
            post.Ammo=cost+3*Person.Refill;
            post.Capture=1;
            game.Distribute(f);
            Require(post.Ammo==cost+3*Person.Refill && at.Leader.Ammo==0,"A contested post issued stores");
            post.Capture=0;
            game.Distribute(f);
            Require(at.Leader.Ammo==1 && at.Reserve==0 && near.Ammo==1+Person.Refill &&
                guard.People[0].Ammo+guard.People[1].Ammo==1+2*Person.Refill && post.Ammo==0 && truck.Reserve==0 &&
                far.Ammo==0 && line.Leader.Ammo==0,"Reopened post mischarged a launcher or refilled beyond reach");
            Require(post.Reported==post.Goal,"Empty post bypassed its radio delay");
            Advance(game,3);
            Require(post.Reported==0,"Nearby troops emptied the post without calling for a resupply");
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
            Require(game.SupplyPickup(null,target)==home &&
                game.SupplyPickup(new Site { Type=Works.Outpost, Position=target.Position },null)==point,"Pickup confused loose stores with a usable vehicle load");
            Require(game.PickupFirst(driver.Reserve,driver.Capacity,point.Position+Vector2.up*100,home,target),
                "Partly loaded truck skipped a necessary pickup");
            Require(game.SendTruck(null,target,truck,out var line)==null && line.Loading && line.Source==home,
                "Quick dispatch ignored the minimum load");
            point.Reported++;
            Require(game.SupplyPickup(null,target)==point,"Newly available pickup was ignored");
        }

        static void FieldTruck()
        {
            var game=new Skirmish(Vale.Load());
            foreach (var side in new[]{game.Company,game.Rival})
            {
                var teams=game.Sections(side.Side);
                Require(teams.Count==4 && teams[3].Role==Role.Mole && teams[0].Role==Role.Line && teams[1].Role==Role.Line &&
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
            var (_,post)=Network(game,game.Company,PostRoster.Empty);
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

        static bool StandingBy(SupplyLine line,Group group) => line?.Stage==SupplyStage.Waiting &&
            line.WaitGroup==group && line.Why==$"{group.Call} stocked";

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
            Require(StandingBy(line,group),"The paused dispatch board claimed delivery to a stocked team");
            Advance(game,10);
            Require(StandingBy(line,group) && truck.Issued==issued && driver.Position==park &&
                !driver.Leader.TravelPending && line.Bay==null && line.Delivered==0,
                $"Full truck {line.Status} a full team, {truck.Issued-issued} orders, drove {Vector2.Distance(park,driver.Position):F1} m");
            --team.Reserve;
            AwaitStock(game,group,capacity-1);
            Require(Skirmish.NeedsStores(group),"A partly spent reserve was reported full");
            for (int i=0;i<90*Production.TicksPerSecond && line.Delivered==0;i++) game.Tick();
            Require(line.Delivered==1 && team.Reserve==team.Capacity,"Truck failed to top off the last store");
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
            for (int t=0;t<90*20 && !StandingBy(line,group);t++) game.Tick();
            Require(StandingBy(line,group) && !line.Loading && driver.Reserve==driver.Capacity &&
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

        internal static Group EmptyGroup(Skirmish game,Section team)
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

        internal static Group MarchingGroup(Skirmish game,out Vector2 start)
        {
            var group=EmptyGroup(game,game.Company.Yard+Vector2.right*50);
            start=group.Position;
            var halt=start+Vector2.right*100;
            Require(game.Move(group,halt),"Team refused the 100 m move");
            for (int t=0;t<160 && !group.EnRoute;t++) game.Tick();
            Require(group.EnRoute && group.Destination==halt,"No report of the march");
            return group;
        }

        static void MovingGroup()
        {
            var game=new Skirmish(Vale.Load());
            var group=MarchingGroup(game,out var start);
            var halt=group.Destination;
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
                    Require(line.Stage==SupplyStage.Delivering && line.WaitGroup==group &&
                        line.Why==$"Meeting {group.Call} at halt" && Vector2.Distance(truck.Destination,halt)<=game.Company.TruckReach,
                        $"First trip aimed at {truck.Destination} instead of the halt at {halt}");
            }
            Require(sent>0 && sent<=3 && Vector2.Distance(start,group.Position)>85 && line.Delivered>0,
                $"{sent} supply orders in 60 s, team walked {Vector2.Distance(start,group.Position):F1} m, delivered {line.Delivered}");
        }

        static void ShiftedHalt()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt));
            var group=EmptyGroup(game,new Vector2(280,113));
            var driver=game.StageCheck(1,Role.Hauler,group.Position-Vector2.right*21,"Relief");
            var truck=game.Groups[driver.Id];
            Require(game.SendTruck(null,group,truck,out var line)==null,"Could not assign the relief truck");
            // The truck parked 11 m short of the old halt. The squad stopped 10 m farther along the road.
            line.Anchor=group.Position-Vector2.right*10;
            line.Bay=driver.Position;
            line.BayLeg=SupplyStage.Delivering;
            line.Set(SupplyStage.Waiting,group:group,wait:SupplyWait.Rendezvous);
            game.Distribute(game.Company);
            Require(line.Stage==SupplyStage.Delivering && line.Bay is Vector2 bay &&
                Vector2.Distance(bay,group.Position)<=game.Company.TruckReach && line.Delivered==0,
                "Parked truck failed to move into range of the new halt");
            for (int t=0;t<20*20 && line.Delivered==0;t++) game.Tick();
            Require(line.Delivered>0 && driver.Reserve+line.Delivered==driver.Capacity,"Truck failed to resupply at the new halt");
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
            Require(line.Stage==SupplyStage.Waiting && line.WaitGroup==group && line.Why==$"Contact near {group.Call}" && line.Bay.HasValue,
                $"Truck {line.Status} during contact near {group.Call}");
            var point=line.Bay.Value;
            var driver=game.Sections(1)[line.Truck.Id];
            Require(Vector2.Distance(point,contact)>=Skirmish.ContestRadius &&
                Vector2.Distance(point,home)<Vector2.Distance(contact,home),$"Unsafe stop at {point} for contact at {contact}");
            for (int t=game.Ticks;t<clear+Skirmish.ResumeTicks-1;t++)
            {
                game.Tick();
                Require(game.Contested(group)==(game.Ticks<clear),"Contact freshness did not follow the sighting time");
                Require(line.Stage==SupplyStage.Waiting && line.WaitGroup==group && line.Bay==point && line.Delivered==0,
                    "Truck left its safe stop before the quiet period elapsed");
            }
            Require(!driver.Leader.TravelPending && Vector2.Distance(driver.Position,point)<2,
                $"Truck never parked at {point}, stopped at {driver.Position}");
            Advance(game,1);
            Require(line.Stage==SupplyStage.Delivering && line.WaitGroup==null && line.Bay is Vector2 bay &&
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
            Require(line.Stage==SupplyStage.Waiting && line.Why==$"Contact near {line.Target.Call}" && line.Bay==point && line.Delivered>0 &&
                driver.Reserve+line.Delivered==driver.Capacity,"Team could not collect stores at the safe stop");
        }

        static void ContestedSite()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            game.SetPriority(fob,Urgency.Paused);
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            Contact(game,post.Position+(post.Position-game.Company.Yard).normalized*(Skirmish.ContestRadius-5));
            Require(game.SendTruck(post,null,truck,out var line)==null,"Could not assign an outpost delivery");
            Advance(game,5);
            Require(line.Stage==SupplyStage.Waiting && line.WaitSite==post && line.Why==$"Fighting at {post.Name}" && line.Bay is Vector2 stop &&
                !Skirmish.Contested(game.Headquarters,stop,game.Ticks) && driver.Reserve==driver.Capacity && post.Ammo==0,
                $"Outpost delivery {line.Status} with {driver.Reserve} stores during contact");
            game.SetPriority(post,Urgency.Paused);
            for (int t=0;t<Skirmish.ContactWindow && game.Contested(post);t++) game.Tick();
            Require(line.Stage==SupplyStage.Waiting && line.Why==$"Road paused to {post.Name}" && !game.Contested(post),
                "Contact did not expire while the road was paused");
            game.SetPriority(post,Urgency.Normal);
            Advance(game,1);
            Require(line.Stage==SupplyStage.Waiting && line.WaitSite==post && line.Why==$"Fighting at {post.Name}" && line.Delivered==0,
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
                next.Stage==(next.Loading ? SupplyStage.Loading : SupplyStage.Delivering) && next.Why==$"Took over from {truck.Call}",
                $"Truck loss reassigned the wrong route: {next?.Truck.Call} / {next?.Status} / {next?.Why}");
            Require(game.Headquarters.Log.Exists(d=>d.Text==$"{truck.Call} lost / supply to {group.Call} stopped"),
                "Truck loss never named the interrupted delivery");

            var post=game.Prebuild(Works.Outpost);
            var relief=game.Groups[game.StageCheck(1,Role.Hauler,game.Company.Yard+Vector2.up*100,"Relief").Id];
            Require(post!=null && game.SendTruck(post,null,spare,out _)==null,"Could not set up a paused delivery");
            game.SetPriority(post,Urgency.Paused);
            game.Sections(1)[spare.Id].Leader.Health=Condition.Dead;
            game.Distribute(game.Company);
            var replacement=game.SupplyFor(relief);
            Require(replacement?.Destination==post && replacement.Wait==SupplyWait.Paused &&
                replacement.Why.Contains(post.Name) && held.Holding && game.SupplyFor(held)==null,
                "Replacement lost the pause reason or diverted the held truck");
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
            game.Stop(first.Truck);
            Advance(game,3);
            Require(first.Truck.Holding && game.SupplyFor(first.Truck)==null && game.Serving(null,east)==null &&
                game.Serving(null,south)==second && second.Bay.HasValue,"Hold changed another truck's route");
            Require(game.SendTruck(null,east,first.Truck,out var resumed)==null,"Held truck refused its previous destination");
            Advance(game,2);
            Require(resumed.Stage==SupplyStage.Delivering && resumed.Bay.HasValue && game.Serving(null,east)==resumed &&
                game.Serving(null,south)==second,"Resending failed to restore the original delivery");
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

        static void OccupiedPickup()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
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

        static void ReturnRetry()
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,versus:true));
            var start=new Vector2(185.5f,60.5f);
            var pad=start+Vector2.right*22;
            var run=new SupplyRun(start);
            game.Sites.Add(new Site { Type=Works.Depot,Position=pad+Vector2.right*40,Run=run });
            run.ReplacePad(pad);
            for (int t=0;t<Production.TicksPerSecond && !run.Moving;t++) game.Tick();
            Require(run.RoadTarget==pad,"No straight return to obstruct");

            // A bend already in place when traffic looks should still be refitted.
            var obstacle=start+Vector2.right*8;
            run.PassVehicle(game.Map.Routes,obstacle,Vector2.right,pedestrian:true);
            var bend=run.RoadTarget;
            Require(bend!=pad,"No existing detour to retry");
            const int retry=5*Production.TicksPerSecond;
            run.Driver.Still=retry-1;
            game.Tick();
            Require(run.Driver.Target==bend && run.Planned && run.RoadTarget==pad,"Unchanged return approach was not refitted");

            // This time traffic finds the bend during the retry tick itself.
            var person=game.StageCheck(1,Role.Sniper,start+Vector2.up*45).Leader;
            person.Position=person.Previous=obstacle;
            person.Wound(true,game.Ticks);
            run.Driver.Still=retry-1;
            game.Tick();
            Require(run.Driver.Still==retry && run.Driver.Target==pad && run.Driver.Forward.y!=0 &&
                run.Driver.HeldBy==null && run.Throttle>0 && run.MayPlan,"Expected a turn on the return retry");
            Require(!run.Planned && run.Detour.center==obstacle && run.RoadTarget!=pad,"Return retry discarded the new detour");
            // Reproduce a later retry while the cab is moving into the same
            // bend but has not cleared its one-metre anchor yet.
            bend=run.RoadTarget;
            float remaining=run.RouteLeft;
            for (int t=0;t<Production.TicksPerSecond && run.RouteLeft>=remaining;t++) game.Tick();
            Require(run.RoadTarget==bend && run.RouteLeft<remaining,"No approach to the detour");
            run.Driver.Still=2*retry-1;
            game.Tick();
            Require(run.Driver.Still==2*retry && run.Driver.Target==bend && run.Throttle>0 && run.MayPlan &&
                !run.Planned && run.RoadTarget==bend,"Return retry interrupted a moving turn");
            for (int t=0;t<30*Production.TicksPerSecond && !run.AtHome;t++) game.Tick();
            Require(run.AtHome && run.Home==pad && person.Position==obstacle,
                "Truck failed to return to its pickup without displacing the obstruction");
        }

        static void PickupBesideWreck()
        {
            var roads=new Routes();
            var pad=new Vector2(180,60);
            var center=pad+Vector2.one*.5f;
            var wreck=new SupplyRun(center+Vector2.one*6);
            var axis=Vector2.one.normalized;
            wreck.Lose(0);
            wreck.Driver.Begin(wreck.Position,axis,false,wreck.Position,0);
            roads.Wrecks.Add(wreck.Driver);
            roads.Traffic.Add(wreck.Driver);
            var start=wreck.Position+Vector2.one*10;
            var run=new SupplyRun(start);
            var path=new List<Vector2>();
            bool Detour(Vector2 stop)
            {
                roads.NewTick();
                run.Driver.Begin(start,-axis,true,stop,1);
                return roads.Around(start,stop,wreck.Position,axis,Travel.Wheel,path,driver:run.Driver);
            }

            // The two stops share a cell. Only its centre overlaps the wreck.
            Require(!roads.BayTaken(pad,run,run.Driver) && roads.WreckClear(run.Driver,pad,-axis) &&
                !roads.WreckClear(run.Driver,center,-axis),"Expected a clear pickup beside an occupied cell centre");
            Require(!Detour(center),"Truck routed to a stop inside the wreck");
            Require(Detour(pad) && path.Count>1 && path[path.Count-1]==pad && !path.Contains(center),
                "Truck failed to detour to the clear pickup without steering through the wreck");
            Require(roads.OpenSegment(start,pad,Travel.Wheel),"Wreck detour left a temporary obstacle on the map");
        }

        static void DisconnectedPickup()
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,versus:true));
            Advance(game,DeliverySchedule.First);
            var yard=game.Sites[0];
            int stock=yard.Ammo, load=Skirmish.Load;
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No forward base for the return trip");
            var run=fob.Run;
            var pad=run.Home;
            for (int t=0;t<300 && (run.Position-pad).sqrMagnitude<4*4;t++) game.Tick();
            Require(run.State==Freight.Outbound && run.Cargo==load && yard.Ammo==stock-load,
                "Truck did not leave with the yard's load");

            // Close only the neighbouring cells. The pickup itself stays open.
            var roads=game.Map.Routes;
            var cell=new Vector2((int)pad.x+.5f,(int)pad.y+.5f);
            foreach (var direction in new[]{ Vector2.left,Vector2.right,Vector2.up,Vector2.down })
                roads.Block(cell+direction,.5f,Travel.Wheel);
            Require(roads.Free(pad,Travel.Wheel) && !roads.Reachable(run.Position,pad,Travel.Wheel),
                "Original pickup was not isolated");
            int revision=roads.RevisionOf(Travel.Wheel);
            run.TurnBack(roads);
            bool blocked=false;
            for (int t=0;t<30*Production.TicksPerSecond && !run.AtHome;t++)
            {
                game.Tick();
                blocked|=run.State==Freight.Blocked;
                Require(run.Cargo==load && yard.Ammo==stock-load && fob.Ammo==0,"Load changed before reaching the yard");
            }
            Require(blocked && roads.RevisionOf(Travel.Wheel)==revision && run.AtHome && run.Home!=pad && run.Base==run.Home,
                $"Truck failed to return on unchanged ground: {run.State} at {run.Position}, pickup {pad} -> {run.Home}");
            game.Tick();
            Require(run.Cargo==0 && yard.Ammo==stock && fob.Ammo==0 && run.Deliveries==0,
                $"Expected {stock} back at the yard, got {yard.Ammo}, {run.Cargo} aboard, {fob.Ammo} delivered");
        }

        static void OccupiedApproach()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            var run=fob.Run;
            for (int t=0;t<60*20 && run.Bay==null;t++) game.Tick();
            Require(run.Bay.HasValue && run.Road.Count>=3,"No scheduled approach to block");
            var first=run.Bay.Value;
            var turn=run.Road[run.Road.Count-2];
            var parked=game.StageCheck(1,Role.Hauler,turn);
            var parkedDriver=parked.Leader;
            parkedDriver.Position=parkedDriver.Previous=turn;
            game.Stop(game.Groups[parked.Id]);
            bool blocked=false;
            for (int t=0;t<90*20 && run.State==Freight.Outbound;t++)
            {
                game.Tick();
                if (run.Driver.Behind==parkedDriver.Driver && run.Driver.Still>0) blocked=true;
                Require(run.Driver.Still<30*20,"Waited out the trip at an occupied turn");
            }
            Require(blocked && parked.Holding && (parkedDriver.Position-turn).sqrMagnitude<1 &&
                run.State==Freight.Unloading && run.Bay.HasValue && run.Bay!=first,
                $"Blocked turn at {turn}, held {blocked}, first bay {first}, now {run.State} at {run.Position} for {run.Bay}");
        }

        static void BayChoice()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var map=new Battlefield(layout);
            var roads=map.Routes;
            var start=new Vector2(155.5f,40.05f);
            var near=start+Vector2.right*40;
            var side=near+Vector2.up*7;
            var site=new Site { Type=Works.Outpost, Position=near+Vector2.right*10 };
            var far=site.Position+Vector2.right*10;
            int clock=0;
            SupplyRun Dispatch(Vector2? origin=null)
            {
                var run=new SupplyRun(origin??start) { Destination=site, Cargo=Skirmish.Load };
                run.Bays.Add(far);
                run.Bays.Add(near);
                run.Bays.Add(side);
                roads.NewTick(clock);
                for (int i=0;i<80 && run.State==Freight.Loading;i++) run.Tick(map);
                roads.LeaveBay(run);
                return run;
            }

            var automatic=new SupplyRun(start);
            var assigned=new SupplyLine(null,null,site,null,false);
            var lane=WheelSteer.DockSweep(near,near-Vector2.right*8);
            roads.HoldBay(automatic,near,lane);
            Require(roads.ApproachTaken(WheelSteer.DockSweep(side,side-Vector2.right*8),assigned) &&
                !roads.ApproachTaken(WheelSteer.DockSweep(far,far+Vector2.right*8),assigned),
                "overlapping turns shared a lane or opposite face blocked");
            Require(roads.WaitApron(assigned,null,start,site.Position,out var waitingAt) &&
                roads.WaitApron(new object(),null,start,site.Position,out var another) &&
                Vector2.Distance(waitingAt,another)>=9,"two waiting trucks shared an apron");
            roads.LeaveBay(automatic);
            roads.NewTick(clock+=400);
            Require(!roads.BayTaken(waitingAt,null),"expired apron kept a waiting spot");
            var retry=Dispatch();
            Require(retry.Bay==near,"Truck circled the post to reach its preferred face");
            // A neighbour can be bound for the far side but still cross the pull-up.
            var outer=far-Vector2.up*7;
            var passing=new SupplyRun(start-Vector2.up*7) { Destination=site, Cargo=Skirmish.Load };
            passing.Bays.Add(outer);
            for (int i=0;i<80 && passing.State==Freight.Loading;i++) passing.Tick(map);
            Require(passing.Bay==outer,"Missing far-side delivery");
            roads.Traffic.Add(passing.Driver);
            var pull=near-Vector2.right*12.9f;
            var approach=near-Vector2.right*SupplyRun.ApproachDistance;
            retry.Driver.Begin(pull,Vector2.right,true,approach,1);
            bool PullUpBeside(Vector2 next)
            {
                passing.Driver.Begin(pull-Vector2.up*10,Vector2.right,true,next,1);
                var motor=new WheelSteer();
                return motor.PullUp(roads,retry.Driver,pull,Vector2.right,3,approach,near,VehicleLibrary.TruckBrake(1));
            }
            Require(!PullUpBeside(side) && PullUpBeside(outer),"Turned across traffic or missed the clear pull-up");
            roads.Traffic.Remove(passing.Driver);
            roads.LeaveBay(passing);
            retry.TurnBack(roads);
            retry.Avoid=site;
            for (int i=0;i<140 && !retry.Moving;i++) retry.Tick(map);
            Require(retry.Bay==side && retry.Cargo==Skirmish.Load,"Truck retried the same failed approach");
            roads.LeaveBay(retry);
            var held=Dispatch(near-Vector2.right*24);
            // Hold the wheels with traffic while the two nearer approaches take turns blocking.
            var claim=new object();
            foreach (var blocked in new[] { near,side })
            {
                Require(held.Bay==blocked,$"Expected approach at {blocked}, got {held.Bay}");
                roads.HoldBay(claim,blocked);
                for (int i=0;i<120 && held.Bay==blocked;i++)
                {
                    held.Driver.Begin(held.Position,held.Facing,held.Moving,held.RoadTarget,1);
                    held.Driver.Waiting=true;
                    held.Tick(map);
                }
                roads.LeaveBay(claim);
            }
            Require(held.Bay==far && held.Cargo==Skirmish.Load,"Truck cycled back to a failed approach");
            roads.LeaveBay(held);
            var shoulder=near+Vector2.up*RoadUser.HalfWidth;
            roads.Scenery(shoulder,.1f,Travel.Wheel,false);
            Require(roads.Cruise(near,near-Vector2.right*SupplyRun.ApproachDistance) && Dispatch().Bay==side,
                "Truck chose a clear centre line with no room for the cab");
            roads.Scenery(shoulder,.1f,Travel.Wheel,true);
            var parked=new SupplyRun(near-Vector2.right*SupplyRun.ApproachDistance);
            parked.Driver.Begin(parked.Position,Vector2.right,false,parked.Position,0);
            roads.Traffic.Add(parked.Driver);
            Require(!roads.BayTaken(near,null) && Dispatch().Bay==side,"Truck tried to turn through a parked vehicle");
            roads.Traffic.Remove(parked.Driver);
            // A parked truck blocks the diagonal out of the yard but leaves the receiving lane open.
            var pickup=near+new Vector2(-14,16);
            var turn=near-Vector2.right*SupplyRun.ApproachDistance;
            var cab=pickup+new Vector2(5,-7);
            parked.Driver.Begin(cab,Vector2.up,false,cab,0);
            roads.Traffic.Add(parked.Driver);
            var wide=Dispatch(pickup);
            Require(!roads.ParkedClear(pickup,turn,Travel.Wheel) && roads.ParkedClear(near,turn,Travel.Wheel) &&
                wide.Bay==near && wide.Road.Count==3 && roads.ParkedClear(pickup,wide.Road[1],Travel.Wheel) &&
                roads.ParkedClear(near,wide.Road[1],Travel.Wheel),"Truck drove into a parked cab leaving the yard");
            roads.Traffic.Remove(parked.Driver);
            // Both stops stay open. Only the road to the closer one gets worse.
            var cross=near-Vector2.right*16;
            roads.Scenery(cross,3,Travel.Wheel,false);
            Require(Dispatch().Bay==side,"Truck took a detour past a clear neighbouring lane");
            roads.Scenery(cross,3,Travel.Wheel,true);
            Require(Dispatch().Bay==near,"Truck ignored a reopened direct lane");
            roads.Trench(cross-Vector2.up*2,cross+Vector2.up*2);
            var clear=Dispatch();
            Require(clear.Bay==side && clear.Road.Count==3 &&
                roads.Cruise(start,clear.Road[1],avoidTrench:true),"Truck drove through a new cut despite a clear lane");

            foreach (var bay in clear.Bays) roads.HoldBay(new object(),bay);
            var waiting=Dispatch();
            Require(waiting.State==Freight.Blocked && !waiting.Bay.HasValue && waiting.Cargo==Skirmish.Load,
                "Truck claimed an occupied stop or lost its load");
            for (int i=0;i<420;++i)
            {
                roads.NewTick(++clock);
                waiting.Driver.Begin(waiting.Position,waiting.Facing,waiting.Moving,waiting.RoadTarget,1);
                if (i==150 || i==300)
                    foreach (var bay in clear.Bays) roads.HoldBay(new object(),bay);
                waiting.Tick(map);
            }
            Require(waiting.State==Freight.Blocked && waiting.Cargo==Skirmish.Load,"waiting apron abandoned its load");
            roads.NewTick(clock+=400);
            for (int i=0;i<120 && !waiting.Moving;i++) waiting.Tick(map);
            Require(waiting.Bay==side && waiting.Moving && waiting.Cargo==Skirmish.Load,
                "Truck did not resume at the open bay after the claims expired");
        }

        static void Docks()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (fob,otherPost)=Network(game,f,PostRoster.Empty);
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
            foreach (var point in bays)
            {
                Require(roads.Face(point,out var normal),"lost authored docking face");
                float across=Mathf.Abs(Vector2.Dot(point-fob.Position,Vector2.Perpendicular(normal)));
                Require(across<.001f || Mathf.Abs(across-7)<.001f,"rotated bay lost its authored offset");
            }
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
            Vector2? promised=null;
            int cargo=0;
            // Measure actual wheel travel, independently of the gear flag.
            float backing=0;
            bool unloading=false;
            for (int t=0;t<360*20 && fob.Ammo==0;t++)
            {
                if (run.State==Freight.Loading) promised=null;
                else if (run.State==Freight.Outbound && run.Bay is Vector2 nextBay && nextBay!=promised)
                {
                    Require(roads.BayTaken(nextBay,null) && run.LegEnd==nextBay,"Truck rerouted without claiming its new bay");
                    promised=nextBay;
                }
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
            Require(used==promised,$"truck unloaded at {used} after claiming {promised}");
            for (int t=0;t<120*20 && run.State!=Freight.Loading;t++) game.Tick();
            Require(run.AtHome && Vector2.Distance(run.Position,run.Home)<=SupplyRun.DockReach,
                $"truck never came back to load: {run.State} at {run.Position}, pad {run.Home} / {run.Reason}");

            // The chosen bay is built over while the truck is away.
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
                $"no delivery after the chosen bay was blocked: {run.State} / {run.Reason} from {run.Position} via {run.Bay} load {run.Cargo} trips {trips} -> {run.Deliveries} stock {stock} -> {fob.Ammo}");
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
            Require(StandingBy(game.SupplyFor(truck),target) && !team.Leader.TravelPending,"truck left for a stocked team");
            EmptyGroup(game,recipient);
            for(int i=0;i<300 && !team.Leader.Walking;i++) game.Tick();
            Require(team.Leader.Walking,"supply truck never left");
            var driver=team.Leader;
            if (blocked) RoadChecks.BlockTrip(game,driver);
            game.Stop(truck);
            var stopped=driver.Position;
            Advance(game,blocked?30:6);
            if (blocked) Require(!driver.Stalled && driver.Position==stopped,"held truck restarted a blocked trip");
            Require(game.SupplyFor(truck)==null && !driver.Walking && !truck.Pending && truck.Holding && team.Holding,
                "hold left a route attached or the truck moving");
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
            var (_,post)=Network(game,f,PostRoster.Empty,beyondFob:true);
            var roads=game.Map.Routes;
            // Approach from the opposite side of the outpost to the home yard.
            var outward=Vector2.right*Mathf.Sign(post.Position.x-f.Yard.x);
            var open=post.Position+outward*10;
            var park=post.Position+outward*36;
            Require(roads.Cruise(park,open,avoidTrench:true),$"Blocked outpost approach from {park} to {open}");
            var carrier=game.StageCheck(1,Role.Hauler,park);
            carrier.Leader.Facing=-outward;
            carrier.Reserve=carrier.Capacity;
            var truck=game.Groups[carrier.Id];
            var bays=new List<Vector2>();
            game.Bays(f,post,bays);
            foreach (var bay in bays)
                Require(!roads.InTrench(bay) && (bay-post.Host.Door).sqrMagnitude>=25,"outpost bay in the trench or across the door");
            Require(game.AssignSupply(truck,f.Sites[0],post)==null,"supply order refused");
            var line=game.SupplyFor(truck);
            for (int t=0;t<400 && line.Bay==null;t++) game.Tick();
            Require(line.Bay==open && roads.BayTaken(line.Bay.Value,null),
                $"truck missed the open face of the outpost from {park}: {line.Bay} / {line.Status}");
            var chosen=line.Bay.Value;

            game.SetPriority(post,Urgency.Paused);
            Advance(game,6);
            Require(line.Stage==SupplyStage.Waiting && line.Why==$"Road paused to {post.Name}" &&
                !carrier.Leader.Walking && line.Bay==null && carrier.Reserve==carrier.Capacity && post.Ammo==0,
                "paused truck kept driving or handed over stores");
            game.SetPriority(post,Urgency.Normal);
            for (int t=0;t<400 && line.Bay==null;t++) game.Tick();
            Require(line.Bay==chosen && line.Balked==null,"a pause by order was counted against the chosen bay");
            // A driver who actually stopped short for five seconds should retry at a different bay.
            game.SetPriority(post,Urgency.Paused);
            Advance(game,2);
            game.SetPriority(post,Urgency.Normal);
            line.BayAt=game.Ticks-100;
            line.Bay=chosen;
            line.RetryAt=game.Ticks;
            for (int t=0;t<400 && (line.Bay==null || line.Bay==chosen);t++) game.Tick();
            Require(line.Balked==chosen && line.Bay is Vector2 second && second!=chosen && bays.Contains(second),
                $"truck stopped short of {chosen} was sent to {line.Bay} ({line.Status})");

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

        internal static (Site fob,Site post) Network(Skirmish game,Force f) => Network(game,f,PostRoster.Infantry);

        static (Site fob,Site post) Network(Skirmish game,Force f,PostRoster watch,bool beyondFob=false)
        {
            var fob=game.Prebuild(f,Works.ForwardBase);
            Require(fob!=null,"no room for a forward base");
            // The closest supply base depends on which side of the yard has room for the FOB.
            var near=beyondFob ? f.Yard+(fob.Position-f.Yard).normalized*50 : f.Yard+new Vector2(f.Side*50,8);
            float yaw=f.Side>0 ? 0 : 180;
            var spot=game.FindSite(f,Works.Outpost,near,yaw,4);
            Require(spot.HasValue,"no room for an outpost");
            game.Complete(new Assignment { Type=Works.Outpost, Side=f.Side, Start=spot.Value, End=spot.Value, Yaw=yaw, Watch=watch });
            var post=f.Sites[f.Sites.Count-1];
            Require(post!=null && post.Type==Works.Outpost && post.Host!=null,"no room for an outpost");
            Require(post.Parent!=null && fob.Parent==f.Sites[0],"sites not linked to the main FOB");
            if (beyondFob) Require(post.Parent==fob,$"Post at {post.Position} linked to {post.Parent.Position} instead of FOB at {fob.Position}");
            return (fob,post);
        }

        // With zero input, a new FOB and an outpost hold stores within six
        // minutes, and the resident force's FOB is supplied by the same rules.
        static void Automatic()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            var rival=game.Prebuild(game.Rival,Works.ForwardBase);
            Require(rival!=null,"no room for a resident FOB");
            // The random soak can end before a side builds its first supply site.
            // Observe both routes here, where deliveries are required to finish.
            var progress=new LoadChecks.Progress("Automatic supply");
            string trace="";
            for (int t=0;t<360*Production.TicksPerSecond && (fob.Ammo==0 || post.Ammo==0 || rival.Ammo==0);t++)
            {
                game.Tick();
                progress.Watch(game);
                if (t%200==0) trace+=$" [{t/20}s {fob.Run.State} {fob.Run.Position} next {fob.Run.RoadTarget} bay {fob.Run.Bay} cargo {fob.Run.Cargo} idle {fob.Run.Idle} {fob.Run.Reason} dest {fob.Run.Destination?.Name} hq {game.Sites[0].Ammo} del {fob.Run.Deliveries}]";
            }
            Require(fob.Ammo>0,$"FOB never stocked at {fob.Position}, pad {fob.Run.Home}:{trace}");
            Require(post.Ammo>0,$"outpost at {post.Position} (parent {post.Parent?.Name}) never stocked: FOB {fob.Ammo}, HQ heard {fob.Reported}:{trace}");
            Require(rival.Ammo>0,$"resident FOB never stocked: {rival.Run.State} / {rival.Run.Reason}");
            Require(post.Reported>0 || fob.Reported>0,"headquarters never heard of a delivery");
            Debug.Log($"Automatic supply at tick {game.Ticks}: {progress.FreightSummary}");
            Require(progress.BothSidesHauled,$"missed a working supply route: {progress.BattleFreight}");
            progress.Require();
        }

        static void OccupiedTruck(bool danger)
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            game.StageEncounter(0);
            var park=new Vector2(25.5f,157.5f);
            var driver=game.StageCheck(1,Role.Hauler,park);
            var truck=game.Groups[driver.Id];
            var passengers=game.StageCheck(1,Role.Line,park-Vector2.up*18);
            var squad=game.Groups[passengers.Id];
            Require(game.Board(squad,truck)==null && !game.CanHaul(truck),"Dispatch interrupted boarding");
            for (int i=0;i<600 && squad.Riding!=truck;i++) game.Tick();
            var team=game.StageCheck(1,Role.Line,park+Vector2.right*38);
            var target=game.Groups[team.Id];
            --team.Reserve;
            AwaitStock(game,target,target.ReportedSupply.capacity-1);
            Require(squad.Riding==truck && !game.AvailableTruck(truck) && game.AvailableTruck(truck,selected:true) &&
                game.AssignSupply(truck,game.Company.Sites[0],target:target)==null,
                "Boarded troops blocked a freight order");

            var line=driver.Supply;
            int issued=truck.Issued;
            var pickup=game.StageCheck(1,Role.Line,park+Vector2.up*18);
            var second=game.Groups[pickup.Id];
            Require(game.Board(second,truck)==null && game.SeatsReserved(truck)>0 && !game.CanHaul(truck),
                "A parked supply truck refused a pickup or accepted a new route during boarding");
            var spare=game.SupplyTruck(line.Source,null,target);
            Require(spare!=null && !game.CurrentDelivery(line.Source,null,target) &&
                game.SendTruck(null,target,null,out var repeated)==null && repeated==line && spare.Supply==null,
                "Boarding sent a second truck to the same squad");
            game.Distribute(game.Company);
            Require(truck.Issued==issued && line.Bay==null,"Routine delivery left before the squad boarded");
            if (danger)
            {
                var start=driver.Position;
                Contact(game,target.Position);
                game.Distribute(game.Company);
                Require(line.Wait==SupplyWait.Contact && truck.Issued>issued && truck.Order==Intent.Supply,
                    "Seat reservations prevented a retreat");
                for (int i=0;i<Skirmish.ContactWindow && (second.Boarding!=null || Vector2.Distance(driver.Position,start)<2);i++)
                    game.Tick();
                Require(game.SeatsReserved(truck)==0 && pickup.Riding==null && passengers.Riding==driver &&
                    driver.Supply==line && Vector2.Distance(driver.Position,start)>=2,
                    "Retreat stranded a reservation, lost the route or changed the passengers");
                return;
            }
            for (int i=0;i<90*Production.TicksPerSecond && team.Reserve<team.Capacity;i++) game.Tick();
            Require(team.Reserve==team.Capacity && driver.Supply==line && line.Delivered==1 && squad.Riding==truck &&
                second.Riding==truck && passengers.Leader.Position==driver.Position && pickup.Leader.Position==driver.Position,
                "A supply trip lost its passengers or cargo");
        }

        static void ConvoyOrders()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=5000;
            f.Personnel=100;
            int first=game.FleetPrice;
            Require(game.Enqueue(Role.Hauler,true)==null && game.FleetPrice>first &&
                game.Enqueue(Role.Hauler,true)==null,"Could not queue priced convoy upgrades");
            game.CancelProduction(0);
            Require(f.Queue[0].Cost==first && f.Supplies==5000-first && f.Personnel==100-Production.ConvoyStaff,
                "Cancelling the earlier upgrade stranded its premium");
            for (int i=2;i<DeliverySchedule.FleetLimit;i++)
                Require(game.Enqueue(Role.Hauler,true)==null,"A valid upgrade was rejected");
            Require(game.Enqueue(Role.Hauler,true)!=null,"Queued upgrades exceeded the fleet limit");
            while (f.Queue.Count<Production.QueueLimit)
                Require(game.Enqueue(Role.Hauler)==null,"Open queue slot refused a truck");
            Require(game.Enqueue(Role.Hauler)!=null,"Overbooked the FOB");
            while (f.Queue.Count>0) game.CancelProduction(0);
            Require(f.Supplies==5000 && f.Personnel==100 && f.Reserved==0,"Refund changed the reserve");
            var schedule=new DeliverySchedule(f.Yard) { Fleet=DeliverySchedule.FleetLimit };
            for (int i=0;i<(DeliverySchedule.First+2*schedule.Interval)*Production.TicksPerSecond;i++) schedule.Advance();
            Require(schedule.Deliveries==3 && schedule.Truck==3,"The shortest cycle reused a returning cab");
        }

        static void RelaySupply()
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map,new MatchRules(BattleMode.TownControl));
            game.StageEncounter(0);
            var f=game.Company;
            Site Build(Works type,int distance)
            {
                var at=f.Yard+Vector2.right*distance;
                game.Complete(new Assignment { Type=type, Side=1, Start=at, End=at, Watch=PostRoster.Empty });
                return f.Sites[^1];
            }
            var home=f.Sites[0];
            var forward=Build(Works.ForwardBase,60);
            var near=Build(Works.Depot,110);
            var far=Build(Works.Depot,160);
            var post=Build(Works.Outpost,210);
            f.Personnel=20;
            f.Supplies=600;
            Require(post.Parent==far && far.Parent==near && near.Parent==forward &&
                game.Enqueue(Role.Line,post:post)==null && f.Queue[0].Source==forward,
                "A depot chain broke the outpost's recruiting base");
            game.CancelProduction(0);
            post.Reported=post.Ammo=post.Goal;
            Require(game.CanSupplyFrom(post) && game.ReportedSurplus(post)>0,"Outpost could not share spare stock");
            post.Reported=post.Ammo=0;
            Require(!game.CanSupplyFrom(post),"Empty outpost offered a pickup");
            foreach (var team in game.Sections(1)) if (team.Stats.Human) team.Safe=true;
            home.Capture=1;
            home.Lost=true;
            forward.Ammo=forward.Reported=forward.Goal;
            near.Target=far.Target=Skirmish.Load;
            post.Target=0;
            int stock=forward.Ammo;
            for (int i=0;i<240*Production.TicksPerSecond && far.Ammo==0;i++) game.Tick();
            int accounted=near.Ammo+far.Ammo+forward.Ammo;
            foreach (var site in f.Sites) if (site.Run!=null) accounted+=site.Run.Cargo;
            Require(f.SupplyRoot==forward && forward.Parent==null && far.Ammo>0 &&
                accounted==stock && f.Inbound.Deliveries==0 && f.Supplies==600,
                "Lost yard froze relays or minted stock or income");
            home.Capture=0;
            home.Lost=false;
            Advance(game,1);
            Require(f.SupplyRoot==home && forward.Parent==home,"Recapture did not restore the yard");
        }

        static void BaseTruckOrder()
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            var f=game.Company;
            f.Personnel=8;
            f.Supplies=500;
            var point=f.Yard+Vector2.right*60;
            game.Complete(new Assignment { Type=Works.ForwardBase, Side=1, Start=point, End=point });
            var site=f.Sites[1];
            site.Target=0;
            var order=BattleOrder.AddSupplyTruck(site);
            game.SetPriority(site,Urgency.Paused);
            Require(!order.Apply(game).Ok && !BattleOrder.AddSupplyTruck(f.Sites[0]).Apply(game).Ok &&
                f.Queue.Count==0 && f.Supplies==500 && f.Personnel==8,"Invalid supply order spent resources");
            game.SetPriority(site,Urgency.Normal);
            Require(order.Apply(game).Ok,"Could not order after reopening the road");
            site.Lost=true;
            game.Tick();
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==500 && f.Personnel==8,"Lost destination kept the truck order");
            site.Lost=false;
            Advance(game,1);
            int next=game.Groups.Count;
            Require(game.SetRally(f.Yard+Vector2.up*70) && order.Apply(game).Ok,"Could not order after recapture");
            for (int i=0;i<30*Production.TicksPerSecond && game.Groups.Count==next;i++) game.Tick();
            Require(game.Groups.Count==next+1 && f.Reserved==0 && game.HasRally,"Truck failed to deploy or cleared the rally point");
            var truck=game.Groups[next];
            var team=game.Sections(1)[next];
            var line=game.SupplyFor(truck);
            Require(line?.Destination==site && line.Source==f.Sites[0] && !team.ExitRally.HasValue &&
                !game.AvailableTruck(truck) && team.MembersInTransit,"Truck left the yard without its dedicated route");
            // Stay below automatic freight's minimum and force a return to the yard for the second load.
            site.Target=team.Reserve=20;
            for (int refill=1;refill<=2;refill++)
            {
                site.Ammo=0;
                for (int i=0;i<90*Production.TicksPerSecond && site.Ammo<site.Goal;i++) game.Tick();
                Require(site.Ammo==site.Goal && line.Delivered==refill*site.Goal && game.SupplyFor(truck)==line,
                    $"FOB refill {refill} stopped at {site.Ammo}, truck {team.Position} / {line.Status}");
                Advance(game,1);
                Require(line.Wait==SupplyWait.Stocked,"Truck did not wait at the stocked FOB");
            }
            game.CancelSupply(truck);
            Require(game.SupplyFor(truck)==null,"Detached truck kept its automatic assignment");
            Require(site.Run.Linked && game.Enqueue(Role.Line,post:site)==null && f.Queue[^1].Source==site &&
                f.Queue[^1].Destination==null,"Linked FOB could not muster infantry directly");
        }

        static void PartialLoad()
        {
            var game=new Skirmish(Vale.Load());
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No room for a forward base");
            var run=fob.Run;
            Require(run!=null && run.Home==SupplyRun.YardPad(fob.Position,game.Company.Yard),
                $"Opening vehicles displaced the first pickup to {run?.Home} for the FOB at {fob.Position}");
            float opening=game.Supplies;
            void Tick()
            {
                int trips=game.Inbound.Deliveries, supplies=game.Company.NextSupplies;
                game.Tick();
                if (game.Inbound.Deliveries>trips) opening+=supplies;
            }
            float FreightIncome() => game.Supplies-opening;
            string trace="";
            void TraceTrip() => trace+=$" [{game.Seconds:F0}s {run.State} {run.Position} facing {run.Facing} next {run.RoadTarget} bay {run.Bay} "+
                $"still {run.Driver.Still} behind {run.Driver.Behind?.At} walker {run.Driver.HeldBy?.Position} cargo {run.Cargo} {run.Reason}]";
            fob.Target=0;
            for (int t=0;t<DeliverySchedule.First*Production.TicksPerSecond && fob.Run.State!=Freight.Outbound;t++) Tick();
            Require(fob.Run.State==Freight.Outbound && fob.Run.Cargo==0,"No empty opening trip");
            var driver=game.Sections(1)[2];
            driver.Reserve=0;
            fob.Target=Skirmish.Load;
            Require(game.AssignSupply(game.Groups[2],game.Sites[0],fob)==null,"Could not assign relief to the opening road");
            game.Distribute(game.Company);
            Require(driver.Supply.Wait==SupplyWait.NoStores,"Empty opening trip counted as incoming stock");
            game.CancelSupply(game.Groups[2]);
            driver.Reserve=driver.Capacity;
            fob.Target=0;
            for (int t=game.Ticks;t<90*Production.TicksPerSecond;t++)
            {
                Tick();
                if (game.Ticks%200==0) TraceTrip();
            }
            Require(run.Linked && run.Idle && FreightIncome()==0,
                $"Empty trip to {fob.Position} from {run.Home} ended linked {run.Linked}, idle {run.Idle}, income {FreightIncome()}:{trace}");
            fob.Target=29;
            for (int t=0;t<Production.TicksPerSecond;t++) Tick();
            Require(fob.Run.Idle && fob.Run.Cargo==0 && fob.Ammo==0,
                "A linked road dispatched below the minimum load");
            fob.Target=Skirmish.Load/2;
            var stop=new FieldView.FreightStop();
            int landings=0, deliveredAt=-1;
            bool received=false, heard=false;
            trace="";
            for (int i=0;i<90*Production.TicksPerSecond;i++)
            {
                Tick();
                if (i%200==0) TraceTrip();
                if (deliveredAt<0 && fob.Ammo>0) deliveredAt=game.Ticks;
                if (!heard && fob.Reported>0)
                {
                    Require(deliveredAt>0 && game.Ticks>deliveredAt && fob.ReportedAt==deliveredAt,
                        $"Half load delivered at {deliveredAt}, first heard at {game.Ticks} with stamp {fob.ReportedAt}");
                    heard=true;
                }
                var before=stop.Pose;
                bool transferring=stop.Handling;
                stop.Sample(game,fob.Run,0);
                if (!stop.Handling && !stop.Received) continue;
                Require(stop.Pose.Single && stop.Pose.BackAcross==0,"half load created an extra skid");
                if (transferring && FieldView.FreightPose.Landed(before.FrontAcross,stop.Pose.FrontAcross)) ++landings;
                received|=stop.Received && stop.Pose.Weight==0;
            }
            Require(deliveredAt>0,$"Half load never reached the FOB at {fob.Position} from {run.Home}:{trace}");
            Require(heard,$"Half load delivered at {deliveredAt}, headquarters has {fob.Reported} from {fob.ReportedAt} at {game.Ticks}");
            Require(landings==2 && received,$"single skid landed {landings} times, received {received}");
            Require(fob.Ammo==fob.Target && run.Idle && FreightIncome()==SupplyRun.Shipment/2,
                $"Half load earned {FreightIncome()} supplies, stock {fob.Ammo}, truck {run.State} at {run.Position} / {run.Reason}:{trace}");

            // Simulate a second delivery filling the store before the truck
            // gets there. The surplus must travel back to the loading pad.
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

            // Both drivers choose on the same tick. The field truck covers the first base,
            // so only one half load should leave the yard, even as the second road opens.
            var pair=new Skirmish(Vale.Load());
            var first=pair.Prebuild(Works.ForwardBase);
            Require(first!=null,"No room for the first freight road");
            var (second,post)=Network(pair,pair.Company,PostRoster.Empty);
            post.Target=0;
            var yard=pair.Sites[0];
            yard.Ammo=2*Skirmish.Load;
            first.Target=Skirmish.Load;
            second.Target=Skirmish.Load/2;
            var truck=pair.Groups[2];
            Require(pair.AssignSupply(truck,yard,first)==null && pair.SupplyFor(truck) is { Loading:false },"No loaded field truck");
            pair.Tick();
            pair.Tick();
            Require(first.Run.Destination==second && first.Run.Cargo==second.Target &&
                second.Run.Destination==second && second.Run.Cargo==0 && yard.Ammo==2*Skirmish.Load-second.Target,
                "Simultaneous dispatch ignored a field load or reserved the half load twice");
            pair.CancelSupply(truck);
            pair.SetPriority(second,Urgency.Paused);
            Require(second.Run.PendingLoad,"No empty truck awaiting reassignment");
            yard.Lost=true;
            Require(!second.Run.PendingLoad,"A captured pickup still reserved the next load");
            yard.Lost=false;
            pair.Tick();
            Require(first.Run.Destination==first && first.Run.Cargo==first.Target &&
                second.Run.Cargo==0 && yard.Ammo==2*Skirmish.Load-first.Target,
                "Released loads still counted after the field truck detached and the other road paused");

            Require(pair.CanSupplyTo(pair.Sites.IndexOf(second)) && !pair.CanSupplyTo(new Site { Type=Works.ForwardBase }),
                "A paused supply stop disappeared or an unregistered base accepted a delivery");

            // Switch a partial load during a contact wait, before the road drivers reconsider their jobs.
            var carrier=pair.Sections(1)[truck.Id];
            Require(pair.DropPoint(yard,out var bay),"No pickup for a partial load");
            carrier.Leader.Position=carrier.Leader.Previous=bay;
            carrier.Reserve=Skirmish.Load/2;
            Contact(pair,first.Position+(first.Position-yard.Position).normalized*(Skirmish.ContestRadius-1));
            Require(pair.AssignSupply(truck,yard,first)==null,"Could not assign the partial load");
            pair.Distribute(pair.Company);
            Require(carrier.Supply is { Loading:true, Wait:SupplyWait.Contact },"Missing pickup contact wait");
            pair.CancelSupply(truck);
            second.Target=Skirmish.Load;
            pair.SetPriority(second,Urgency.Normal);
            Require(pair.AssignSupply(truck,yard,second)==null && carrier.Supply.Loading,"Could not redirect the top-up");
            pair.Headquarters.Contacts.Clear();
            for (int t=0;t<10 && second.Run.Cargo==0;t++) pair.Tick();
            Require(first.Run.Destination==first && first.Run.Cargo==first.Target && second.Run.Destination==second &&
                second.Run.Cargo==second.Target-carrier.Reserve && yard.Ammo+first.Run.Cargo+second.Run.Cargo==2*Skirmish.Load,
                "Reassignment lost the partial load, credited both stops or refunded the wrong amount");
            // Both partial loads cover the remaining demand. Only one driver should wait.
            Require(pair.DropPoint(yard,out var spareBay),"No second pickup bay");
            var spare=pair.StageCheck(1,Role.Hauler,spareBay);
            spare.Reserve=carrier.Reserve;
            Require(pair.AssignSupply(pair.Groups[spare.Id],yard,second)==null,"Could not assign the second partial load");
            pair.Distribute(pair.Company);
            Require(carrier.Supply.Wait==SupplyWait.Inbound && !spare.Supply.Loading &&
                carrier.Reserve==Skirmish.Load/2 && spare.Reserve==carrier.Reserve,
                "Drivers waited on each other's cargo or took extra stores");

            // Redirect the peer on the same tick. The runner covers half the post's remaining shortfall.
            int carried=Skirmish.RunnerLoad/2;
            post.Target=spare.Reserve+2*carried;
            post.Runners.carry=carried;
            Require(pair.AssignSupply(pair.Groups[spare.Id],yard,post)==null,"Could not redirect the second driver");
            int shelf=yard.Ammo;
            pair.Distribute(pair.Company);
            Require(!carrier.Supply.Loading && !spare.Supply.Loading && shelf-yard.Ammo==carried &&
                carrier.Reserve+second.Run.Cargo==second.Target && spare.Reserve+post.RunnerCarry==post.Target,
                "The old stop kept its driver or the new stop ignored the runner's cargo");
            post.Runners=default;
            post.Target=0;
            pair.CancelSupply(pair.Groups[spare.Id]);
            pair.CancelSupply(truck);
            pair.SetPriority(second,Urgency.Paused);

            // A loaded truck keeps its trip on loss and recapture. Relief must not double-book it.
            for (int t=0;t<300 && first.Run.State!=Freight.Outbound;t++) pair.Tick();
            Require(first.Run.State==Freight.Outbound && first.Run.Cargo==first.Target,"No loaded road to interrupt");
            carrier.Reserve=0;
            yard.Lost=true;
            Require(pair.AssignSupply(truck,second,first)==null,"Could not assign relief from a surviving base");
            pair.Distribute(pair.Company);
            Require(pair.SupplyFor(truck).Wait==SupplyWait.Inbound && pair.IncomingRoad(first,out int loaded)==first.Run &&
                loaded==first.Target,"Losing the yard discarded an inbound load");
            yard.Lost=false;
            pair.Distribute(pair.Company);
            Require(pair.SupplyFor(truck).Wait==SupplyWait.Inbound && pair.IncomingRoad(first,out int resumed)==first.Run &&
                resumed==first.Target && first.Run.Cargo==resumed,
                "Reopened road lost its load or let a field truck reserve it again");
            pair.CancelSupply(truck);

            // Set up the last second of each claim and inspect the link on the ownership tick.
            int stopIndex=pair.Sites.IndexOf(post);
            var source=post.Parent;
            for (int i=pair.Ticks%Production.TicksPerSecond;i<Production.TicksPerSecond-1;i++) pair.Tick();
            var raiders=pair.StageCheck(-1,Role.Line,post.Position);
            post.Capture=1-1f/Site.CaptureSeconds;
            pair.Tick();
            Require(post.Lost && !pair.CanSupplyTo(stopIndex) && post.Parent==null,
                "Captured post kept its supply route");
            raiders.Safe=true;
            pair.StageCheck(1,Role.Line,post.Position);
            post.Capture=1f/Site.CaptureSeconds;
            Advance(pair,1);
            pair.Company.Supplies=pair.Company.UnitCost(Role.Line);
            pair.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            Require(!post.Lost && pair.Sites[stopIndex]==post && pair.CanSupplyTo(stopIndex) &&
                pair.Enqueue(Role.Line,post:post)==null && pair.Company.Queue[^1].Source==source,
                "Recaptured post could not request a crew from its supply base immediately");
        }

        // An empty truck changing pads has no pickup to lose.
        static void EmptyTransfer()
        {
            var game=new Skirmish(Vale.Load());
            var depot=game.Prebuild(Works.Depot);
            Require(depot!=null,"No depot for the empty transfer");
            var run=depot.Run;
            var pad=game.Map.Routes.LoadingPad(run.Base,game) ??
                throw new InvalidOperationException("No second loading pad");
            run.Retarget(pad,depot.Position);
            for (int t=0;t<30*Production.TicksPerSecond && !run.AtHome;t++) game.Tick();
            Require(run.AtHome && run.Home==pad && pad!=run.Base && run.Source==null && run.Cargo==0 && run.Deliveries==0,
                $"Empty truck sent to {pad} ended up at {run.Position} with pickup {run.Source?.Name}");
        }

        static void LostPickup()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var yard=f.Sites[0];
            var pickup=game.Prebuild(Works.ForwardBase);
            Require(pickup!=null,"No forward pickup");
            // Park the FOB's truck before opening a single-load road for the depot's truck.
            pickup.Ammo=pickup.Reported=pickup.Goal;
            game.SetPriority(pickup,Urgency.Paused);
            Advance(game,DeliverySchedule.First);
            int edgeLoad=yard.Ammo;
            Require(pickup.Run.Idle && f.Inbound.Deliveries==1 && edgeLoad>0,"Expected a parked FOB truck and one yard delivery");
            var beyond=pickup.Position+(pickup.Position-yard.Position).normalized*36;
            var at=game.FindSite(f,Works.Depot,beyond,0,14);
            Require(at.HasValue,"No room for a depot beyond the pickup");
            var job=new Assignment { Type=Works.Depot, Side=f.Side, Start=at.Value, End=at.Value };
            game.Map.ClearGrowth(job,game.Ticks);
            game.Complete(job);
            var depot=f.Sites[f.Sites.Count-1];
            depot.Target=Skirmish.Load;
            var run=depot.Run;
            for (int i=0;i<2400 && run.State!=Freight.Outbound;i++) game.Tick();
            int load=run.Cargo;
            Require(run.State==Freight.Outbound && run.Source==pickup && run.Destination==depot && load==depot.Target &&
                depot.Ammo==0 && pickup.Run.Idle,
                "No loaded depot trip from the forward pickup");
            game.SetPriority(depot,Urgency.Paused);
            var departure=run.Position;
            run.TurnBack(game.Map.Routes,fighting:true);
            Require(run.AtHome && run.Home!=run.Base && run.Position==departure && run.Cargo==load &&
                run.TurnedBack && run.Bay==null && run.Road.Count==0,
                "Aborted departure planned a trip back to the occupied pickup or lost its load");
            Require(!run.PendingLoad && !run.InboundCargo,
                "Returning cargo hid a replacement delivery on the arrival tick");

            // The pickup falls between parking and handing the load back.
            // Withdraw the nearby opening squads so they cannot retake it during the drive.
            foreach (var section in game.Sections(f.Side))
                if (section.Stats.Human) section.Safe=true;
            pickup.Capture=1;
            pickup.Lost=true;
            // Edge deliveries continue independently during the drive back.
            int stock=pickup.Ammo, before=yard.Ammo, landed=f.Inbound.Deliveries;
            int ExpectedYard() => before+(f.Inbound.Deliveries-landed)*edgeLoad;
            for (int i=0;i<2400 && !(run.AtHome && run.Home==run.Base);i++)
            {
                game.Tick();
                Require(run.Cargo==load && run.Deliveries==0,"Returned stores left the truck before it reached the yard");
                Require(yard.Ammo==ExpectedYard(),"Yard stock changed independently of scheduled arrivals during the return");
                Require(pickup.Ammo==stock && depot.Ammo==0,"The lost pickup or paused depot received stores during the return");
            }
            Require(run.AtHome && run.Home==run.Base,$"Lost pickup return ended {run.State} at {run.Position}, yard pad {run.Base}");
            game.Tick();
            Require(run.Idle && run.Cargo==0 && yard.Ammo==ExpectedYard()+load && pickup.Ammo==stock && depot.Ammo==0 && run.Deliveries==0,
                "Lost pickup did not return the load to the yard exactly once");
            game.SetPriority(depot,Urgency.Normal);
            for (int i=0;i<2400 && run.State!=Freight.Outbound;i++) game.Tick();
            Require(pickup.Lost && run.State==Freight.Outbound && run.Source==yard && run.Destination==depot && run.Cargo>0 &&
                yard.Ammo+run.Cargo==ExpectedYard()+load && run.Deliveries==0,
                $"Truck failed to take another trip from the yard: {run.State} at {run.Position}, {run.Source?.Name} to {run.Destination?.Name}, cargo {run.Cargo}, delivered {run.Deliveries}, balance {yard.Ammo}+{run.Cargo} vs {ExpectedYard()}+{load}");
        }

        // A paused road gets no trucks; resuming it brings stores.
        static void Paused()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            int index=game.Sites.IndexOf(post);
            game.CyclePriority(index);
            Advance(game,240);
            Require(post.Priority==Urgency.Paused && post.Ammo==0,$"paused road still delivered {post.Ammo}");
            Require(fob.Ammo>0,"the FOB starved while the outpost road was paused");
            game.CyclePriority(index);
            for (int t=0;t<300*20 && post.Ammo==0;t++) game.Tick();
            Require(post.Priority==Urgency.Normal && post.Ammo>0,$"resumed road never delivered: {fob.Run.State} / {fob.Run.Reason}");
        }

        static void SwitchRoadAtPickup()
        {
            var game=new Skirmish(Vale.Load());
            var yard=game.Company.Sites[0];
            yard.Ammo=720;
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            var run=fob.Run;
            for (int t=0;t<120*20 && !(run.Deliveries>0 && run.AtHome && run.Cargo>0);++t) game.Tick();
            Require(run.AtHome && run.Destination==fob && run.Cargo>0 && run.Deliveries==1 && run.HandlingLeft<=6,
                $"second load was not ready at the yard within six seconds of return ({run.HandlingLeft:F1}s left)");
            int stock=yard.Ammo+fob.Ammo+post.Ammo+run.Cargo;
            game.SetPriority(fob,Urgency.Paused);
            game.SetPriority(post,Urgency.Normal);
            game.Tick();
            Require(run.Destination==post && yard.Ammo+fob.Ammo+post.Ammo+run.Cargo==stock,
                "road pause ignored at pickup or lost stores");
            for (int t=0;t<120*20 && run.State!=Freight.Outbound;++t) game.Tick();
            Require(run.State==Freight.Outbound && run.Destination==post,"second load left for the wrong site");
            game.SetPriority(fob,Urgency.Normal);
            game.SetPriority(post,Urgency.Paused);
            game.Tick();
            Require(run.Destination==post && run.Cargo>0,"a road pause diverted an automatic truck already on the road");
        }

        // An outpost whose radio is cut reports only by runner.
        static void Runner()
        {
            var game=new Skirmish(Vale.Load());
            var (_,post)=Network(game,game.Company);
            post.Target=0; // Only the radio courier should leave this post.
            game.Company.Supplies=game.Company.UnitCost(Role.Line);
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
            Require(game.Posted(post,PostDuty.Runner)==0 && game.HireRunner(post)==null,"Hire a separate radio runner");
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

        // Keep trucks and automatic recruitment out of the foot-delivery checks.
        static (Site post,Section team) RunnerPost(Skirmish game,bool stocked)
        {
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            game.SetPriority(fob,Urgency.Paused);
            game.SetPriority(post,Urgency.Paused);
            game.Sites[0].Ammo=200;
            Advance(game,6);
            Require(post.Runners==default && post.Ammo<post.Goal &&
                Vector2.Distance(post.Position,game.Company.Yard)<Skirmish.RunnerReach,"Expected an empty post near a stocked FOB");
            if (stocked) post.Ammo=post.Goal+Skirmish.RunnerLoad;
            var team=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[team.Id],post.Host),"posting refused");
            return (post,team);
        }

        static void AutomaticRunner()
        {
            var game=new Skirmish(Vale.Load());
            var (post,team)=RunnerPost(game,stocked:false);
            var home=game.Sites[0];
            var f=game.Company;
            int count=f.Count, number=f.Enlisted;
            while (f.Count<f.Slots) game.StageCheck(1,Role.Sniper,f.Yard+Vector2.up*(f.Count*5));
            Require(game.HireRunner(post)!=null && post.Courier==null && f.Personnel==0,"Hired a runner without a recruit");
            while (game.Ticks<DeliverySchedule.First*Production.TicksPerSecond) game.Tick();
            float supplies=f.Supplies;
            int staff=f.Personnel;
            var error=game.HireRunner(post);
            Require(error==null && f.Count==f.Slots && f.Enlisted==number+f.Slots-count &&
                f.Supplies==supplies-Profile.Runner.Cost && f.Personnel==staff-1 && f.Queue.Count==0,
                $"Runner hire: {error}, {f.Count}/{f.Slots} units, {f.Enlisted} enlisted, {supplies-f.Supplies} stores, {staff-f.Personnel} staff");
            int groups=game.Groups.Count;
            var courier=post.Courier;
            Require(courier!=null && !game.CanOrder(game.Groups[courier.Team.Id]) && game.HireRunner(post)!=null &&
                post.Courier==courier && f.Supplies==supplies-Profile.Runner.Cost && f.Personnel==staff-1 && f.Enlisted==number+f.Slots-count,
                "Duplicate runner, combat order or second charge");
            for (int t=0;t<30*20 && post.Runners.fetching==0;t++) game.Tick();
            Require(post.Runners.fetching==1 && post.Runners.source==home && post.Ammo==0,
                "A staffed outpost did not send a runner to the stocked FOB");
            int taken=0;
            for (int t=0;t<300*20 && post.RunnerStores==0;++t)
            {
                int shelf=home.Ammo, landed=game.Inbound.Deliveries;
                game.Tick();
                int carried=courier.Carry;
                Require(post.RunnerCarry==carried && Array.TrueForAll(team.People,p=>p.Carry==0 && p.Errand==RunnerLeg.None),
                    "Reported load disagrees with the hired runner or pulled a guard off duty");
                if (carried<=taken) continue;
                Require(post.Runners.returning==1 && post.Ammo==0 && carried<=Skirmish.RunnerLoad,
                    $"Runner picked up {carried}, post already has {post.Ammo}");
                Require(game.Inbound.Deliveries!=landed || shelf-home.Ammo==carried,
                    $"{home.Name} gave up {shelf-home.Ammo} for a load of {carried}");
                taken=carried;
            }
            Require(taken==Skirmish.RunnerLoad && post.RunnerStores==taken && post.Ammo>0 && post.Ammo<=taken && post.RunnerCarry==0,
                $"carried {taken}, handed in {post.RunnerStores}, stock {post.Ammo}: {post.Runners}");
            int received=game.Ticks, balance=post.Ammo;
            Require(post.ReportedAt<received,"Runner delivery bypassed radio delay");
            Advance(game,3);
            Require(post.ReportedAt>=received && post.Reported==balance,
                $"Runner delivered {balance} at {received}, headquarters heard {post.Reported} at {post.ReportedAt}");
            Require(game.Groups.Count==groups && game.Company.Queue.Count==0 && post.Runners.fetching==1,
                "A new shortage failed to dispatch the same runner or bought a team");
        }

        static void RunnerPickup()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (near,post)=Network(game,f,PostRoster.Empty,beyondFob:true);
            game.SetPriority(near,Urgency.Paused);
            game.SetPriority(post,Urgency.Paused);
            f.Sites[0].Ammo=200;
            near.Reported=near.Ammo=near.Goal/8+1;
            post.Ammo=post.Goal-1;
            f.Personnel=1;
            Require(game.HireRunner(post)==null,"No runner for a post without a garrison");
            Advance(game,3);
            Require(post.Courier.Errand==RunnerLeg.None && post.RunnerStores==0,"Runner left for a single ration");
            post.Ammo=post.Goal-Skirmish.RunnerLoad;
            Advance(game,3);
            Require(near.Ammo>near.Goal/8 && post.Runners.source==f.Sites[0],
                $"Runner chose {post.Runners.source?.Name} over a full pack. Nearby stock {near.Ammo}, report {near.Reported}");
        }

        static void RunnerOrders()
        {
            var game=new Skirmish(Vale.Load());
            var (post,team)=RunnerPost(game,stocked:true);
            var home=game.Sites[0];
            var group=game.Groups[team.Id];
            Advance(game,20);
            Require(post.Runners==default && post.RunnerStores==0,"A stocked post sent a runner");
            post.Ammo=0;
            Advance(game,3);
            Require(post.Runners==default && post.Courier==null && Array.TrueForAll(team.People,
                p=>p.Posting!=PostDuty.Runner && p.Errand==RunnerLeg.None),"Outpost borrowed a defender");
            home.Ammo=0;
            Require(game.HireRunner(post)==null,"Runner hire refused");
            Advance(game,3);
            bool WaitingForStock() => post.Courier.Errand==RunnerLeg.None && post.Ammo==0 &&
                post.Runners is { fetching:0, returning:0, carry:0, problem:not null };
            Require(WaitingForStock(),"An empty pickup was dispatched or left unexplained");
            home.Ammo=200;
            Advance(game,3);
            Require(post.Runners.fetching==1 && post.Runners.source==home,"restocking did not start a supply trip");
            for (int t=0;t<300*20 && !WaitingForStock();++t)
            {
                home.Ammo=0;
                game.Tick();
            }
            Require(WaitingForStock() && post.RunnerStores==0,
                $"empty pickup: {post.Courier.Errand}, {post.Runners}, stores {post.RunnerStores}, shelf {post.Ammo}");
            home.Ammo=200;
            Advance(game,3);
            Require(post.Runners.fetching==1,"runner did not retry after restocking");
            Require(game.Move(group,post.Host.Door+Vector2.right*14),"posted team refused a move");
            Advance(game,5);
            Require(post.Courier.Errand!=RunnerLeg.None && Array.TrueForAll(team.People,
                p=>p.Errand==RunnerLeg.None && p.PostedAt==null),"Moving the guard cancelled the runner or left a defender behind");
            game.Jam(post,310);
            for (int t=0;t<300*20 && post.RunnerStores==0;t++) game.Tick();
            Require(post.RunnerStores==Skirmish.RunnerLoad,"Runner required a squad to unload");
            int received=game.Ticks;
            Advance(game,3);
            Require(post.ReportedAt<received,"Runner delivery bypassed a jammed outpost radio");
        }

        static void RunnerHandover()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f,PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            f.Sites[0].Ammo=400;
            var sniper=game.StageCheck(1,Role.Sniper,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[sniper.Id],post.Host),"Sniper posting refused");
            post.Ammo=post.Goal+Skirmish.RunnerLoad;
            Advance(game,20);
            Require(game.HireRunner(post)==null && sniper.Leader.Inside,"Sniper post missing");
            var courier=post.Courier;
            game.Jam(post,90);
            post.NextReport=game.Ticks;
            Advance(game,1);
            Require(courier.Errand!=RunnerLeg.None && courier.ErrandTo==null,"No courier with the radio cut");
            post.Ammo=0;
            for (int t=0;t<300*20 && post.RunnerCarry==0;++t)
            {
                game.Tick();
                Require(Array.TrueForAll(sniper.People,p=>p.Errand==RunnerLeg.None && p.Carry==0),
                    "A sniper was used as a second runner");
            }
            int load=post.RunnerCarry;
            Require(load>0 && courier.Carry==load,"Hired runner did not switch from reports to supplies");
            post.Ammo=post.Goal+Skirmish.RunnerLoad;
            post.JamUntil=0;
            for (int t=0;t<180*20 && courier.Errand!=RunnerLeg.None;++t) game.Tick();
            Require(post.RunnerStores==load && post.Runners==default && courier.Errand==RunnerLeg.None,
                "Runner abandoned cargo after a second delivery");
            int count=f.Count;
            post.Ammo=0;
            f.Sites[0].Ammo=400;
            for (int t=0;t<180*20 && post.RunnerCarry==0;++t) game.Tick();
            Require(courier.Carry>0,"No load to test an interruption");
            courier.Health=Condition.Dead;
            Advance(game,2);
            Require(f.Count==count && post.RunnerStores==load && post.Courier==null && courier.Carry==0 &&
                game.HireRunner(post)==null && post.Courier!=courier && f.Count==count,"Runner loss cost a unit or credited undelivered stock");
        }

        static void PostOrders()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=30;
            var post=game.Prebuild(Works.Outpost);
            Require(post?.Parent==f.Sites[0] && game.Enqueue(Role.Hauler,post:post)!=null,
                "Outpost parent or vehicle validation");
            int initial=f.Count;
            Require(game.Enqueue(Role.Medic,post:post)==null && f.Queue[0].Source==post.Parent &&
                game.Enqueue(Role.Guard,post:post)==null && game.Enqueue(Role.Guard,post:post)!=null &&
                f.Queue.Count==2,"Outpost overbooked");
            post.Lost=true;
            game.Tick();
            Require(f.Supplies==500 && f.Personnel==30 && f.Reserved==0 && f.Queue.Count==0,"Lost outpost refund");
            post.Lost=false;
            Require(game.Enqueue(Role.Medic,post:post)==null,"Retaken outpost order failed");
            for (int i=0;i<400 && f.Count==initial;i++) game.Tick();
            Require(f.Count==initial+1 && game.Sections(1)[initial].ExitPost==post &&
                game.PostVacancies(f,post)==post.Host.Capacity-3,"March lost reservation");
            for (int i=0;i<2400 && post.Host.Inside==0;i++) game.Tick();
            Require(post.Host.Inside>0 && game.Groups[initial].Target==post.Host.Id &&
                game.Posted(post,PostDuty.Observer)==1,"Reinforcements failed to enter and staff the outpost");
        }

        static void ForwardOrders()
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=30;
            var at=f.Yard+Vector2.right*45;
            void Finish(Works type,Vector2 p) =>
                game.Complete(new Assignment { Type=type, Side=1, Start=p, End=p });
            Finish(Works.ForwardBase,at);
            Finish(Works.Outpost,at+Vector2.right*20);
            var post=f.Sites[2];
            int first=f.Count;
            Require(post.Parent==f.Sites[1] && f.Depot==f.Sites[0] && game.Enqueue(Role.Medic,post:post)==null &&
                f.Queue[0].Source==post.Parent,"Post ignored its forward supply FOB");
            f.Queue[0].Left=1;
            game.Tick();
            Require(f.Count==first+1,"No forward reinforcements");
            var team=game.Sections(1)[first];
            Require((team.Position-at).magnitude<10 && team.ExitPost==post && team.Leader.Walking,
                "Post request bypassed the forward FOB exit");
            var destination=at+Vector2.down*24;
            Require(game.Move(game.Groups[first],destination) && team.ExitPost==null &&
                game.PostVacancies(f,post)==post.Host.Capacity,"Redirect did not free the reservation");
            for (int i=0;i<20*30;i++) game.Tick();
            Require((team.Position-destination).magnitude<6 && game.Groups[first].Target!=post.Host.Id,
                "Old outpost request overrode a player order");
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
                Require(game.SetWatch(job,watch)==null,"planned watch refused");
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
                first.Outpost==post && second.Outpost==post && first.Cost+second.Cost==watch.Cost &&
                first.Staff+second.Staff==watch.Personnel,"planned costs or dispatch destination changed");
            Require(game.PostEta(post,second.Role)==first.Seconds+second.Seconds &&
                game.PostGroup(post,second.Role)==null,"dispatch ETA did not account for the earlier order");
            game.CancelProduction(0);
            Require(game.PostEta(post,second.Role)==second.Seconds,"ETA did not move up on cancellation");
        }

        static void BlockedWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var post=game.Prebuild(Works.Outpost);
            var housing=game.Prebuild(Works.Bunkhouse);
            Require(post!=null && housing!=null,"missing outpost or housing");
            int spare=f.Slots-f.Count-1;
            for (int i=0;i<spare;++i) game.StageCheck(1,Role.Line,f.Yard+new Vector2(30,8*i));
            f.Supplies=600;
            f.Personnel=30;
            string empty=game.CrewStatus(post.Host);
            Require(empty!=null && game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1 &&
                f.Count+f.Reserved==f.Slots,"could not reserve the last slot for the watch");
            var order=f.Queue[0];
            housing.Lost=true;
            housing.Capture=1;
            order.Left=1;
            game.Tick();
            Require(order.NeedsSlot && game.PostEta(post,Role.Line)<0 && game.CrewStatus(post.Host)==order.BlockReason &&
                game.PostStatus(post,Role.Line)==order.BlockReason,"blocked watch shown as inbound");
            housing.Lost=false;
            housing.Capture=0;
            Advance(game,1);
            var team=game.PostGroup(post,Role.Line);
            Require(team!=null && f.Queue.Count==0 && f.Reserved==0 && f.Count==f.Slots &&
                game.CrewStatus(post.Host)?.Contains(team.Call)==true && game.Man(post.Host)!=null,
                "restored housing did not release exactly one crew or the order could be duplicated at the exit");
            var section=game.Sections(1)[team.Id];
            int tick=RoadChecks.BlockTrip(game,section.Leader);
            game.Headquarters.Receive(new RollCall(section,tick),tick);
            Require(team.Reply==OrderReply.HeldUp && game.CrewStatus(post.Host)==team.Feedback &&
                game.PostStatus(post,Role.Line)==team.Feedback && game.PostEta(post,Role.Line)<0,
                "the delayed crew still had an arrival estimate or lost its reported obstruction");
            Require(game.Move(team,f.Yard) && !game.PostRequested(post,Role.Line) && game.CrewStatus(post.Host)==empty,
                "redirect left an old obstruction on the field label");
        }

        static void RecoverWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            // The radio order follows the exit walk. The main FOB starts that walk at the map edge.
            var (fob,post)=Network(game,f,PostRoster.Infantry,beyondFob:true);
            game.SetPriority(fob,Urgency.Paused); // Keep delivery credits out of the refund balance.
            f.Supplies=600;
            f.Personnel=30;
            int first=game.Groups.Count;
            int remaining=90*20;
            while (game.Groups.Count==first && remaining-- > 0) game.Tick();
            Require(game.Groups.Count==first+1,"missing watch team");
            var group=game.Groups[first];
            var team=game.Sections(1)[first];
            Require(team.Role==Role.Line && team.ExitPost==post && team.MembersInTransit && group.Issued==0 && group.Staffing!=null,
                "watch skipped the FOB exit");
            while (group.Issued==0 && remaining-- > 0) game.Tick();
            Require(game.Groups.Count==first+1 && group.Pending && group.Target==post.Host.Id && team.LastReceived==0,
                "missing pending watch order");
            // Nobody can accept the radio order. Relief is due once the refusal arrives.
            float supplies=f.Supplies;
            int staff=f.Personnel;
            foreach (var member in team.People) member.Health=Condition.Unable;
            for (int i=0;i<10*20 && f.Queue.Count==0;++i) game.Tick();
            Require(group.Target<0 && group.Reply==OrderReply.Refused && group.Staffing!=null && f.Queue.Count==1 &&
                f.Queue[0].Request==group.Staffing && f.Reserved==1,"refused watch did not request relief");
            var relief=f.Queue[0];
            Require(relief.Source==fob && f.Supplies==supplies-f.UnitCost(Role.Line) && f.Personnel==staff-team.Stats.Personnel,
                "relief charged the wrong base, supplies or personnel");
            relief.Source.Capture=1;
            relief.Source.Lost=true;
            game.Tick();
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies && f.Personnel==staff &&
                game.PostEta(post,Role.Line)<0 && game.CrewStatus(post.Host)==game.RecruitError(Role.Line,post) &&
                game.PostRequested(post,Role.Line),"lost FOB kept its charge or hid the interruption");
            relief.Source.Capture=0;
            relief.Source.Lost=false;
            Advance(game,1);
            Require(f.Queue.Count==1 && f.Queue[0].Request==relief.Request && f.Queue[0].Source==fob &&
                f.Reserved==1 && f.Supplies==supplies-relief.Cost && f.Personnel==staff-relief.Staff,
                "watch did not resume at the same cost after recapture");
            f.Queue[0].Left=1;
            team.People[^1].ReceiveAid(1);
            game.Tick();
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies && f.Personnel==staff &&
                game.Groups.Count==first+1 && group.Staffing==relief.Request,"recovery at dispatch bought a second watch");
            // A crew already in the field can walk without a supply link.
            f.Sites[0].Capture=1;
            f.Sites[0].Lost=true;
            Advance(game,5);
            Require(post.Parent==fob && game.PostGroup(post,Role.Line)==group && group.Target==post.Host.Id &&
                group.Issued==2 && f.Queue.Count==0,"the recovered watch needed a new dispatch base to retry");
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
            var crew=game.Sections(1)[before];
            float supplies=f.Supplies;
            int staff=f.Personnel;
            foreach (var member in crew.People) member.Health=Condition.Unable;
            for (int t=0;t<20 && f.Queue.Count==0;++t) game.Tick();
            Require(f.Queue.Count==1 && f.Queue[0].Request==game.Groups[before].Staffing,"missing relief on the approach");
            foreach (var member in crew.People) member.ReceiveAid(1);
            game.Headquarters.Receive(new RollCall(crew,game.Ticks),game.Ticks);
            Require(game.Move(game.Groups[before],f.Yard),"Could not redirect incoming team");
            Require(!game.PostRequested(post,Role.Line) && game.PostGroup(post,Role.Line)==null,
                "redirect left a live replacement request until the next review");
            var refund=f.DispatchEstimate(f.Queue[0]);
            Require(refund.seconds<0 && refund.blocked!=null && game.PostEta(post,Role.Line)<0 &&
                game.PostStatus(post,Role.Line)==refund.blocked && game.CrewStatus(post.Host)==refund.blocked,
                "cancelled relief still promised a crew before the refund");
            Advance(game,1);
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies && f.Personnel==staff &&
                game.PostVacancies(f,post)==post.Host.Capacity,"redirect kept a relief order or its reservations");
            Advance(game,119);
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
            f.Personnel=0;
            Require(game.SetPostRequest(post,Role.Mortar,true)==null && f.Queue.Count==0 &&
                game.CheckRecruit(f,Role.Mortar,false,post,out _).Missing==MissingResource.Personnel &&
                game.PostStatus(post,Role.Mortar)==game.RecruitError(Role.Mortar,post) &&
                game.CrewStatus(post.Host)==game.PostStatus(post,Role.Mortar),"missing personnel not reported");
            f.Personnel=30;
            Advance(game,1);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar && game.PostEta(post,Role.Mortar)>0 &&
                game.CrewStatus(post.Host)==game.PostStatus(post,Role.Mortar),"watch did not recover after recruits arrived");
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
