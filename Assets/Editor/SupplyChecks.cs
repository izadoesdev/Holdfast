using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    // The supply network with nobody touching it: trucks find the roads that
    // need stores, a paused road gets none, and a cut outpost sends a runner.
    public static class SupplyChecks
    {
        public static void Run()
        {
            MineClearance();
            FieldTruck();
            StockedGroup();
            StandbyPickup();
            PassingHelpers();
            RelayPost();
            AutomaticCalls();
            EmptyCarrier();
            BlockedDelivery(true);
            BlockedDelivery(false);
            MovingGroup();
            ShiftedHalt();
            ContestedGroup();
            ContestedSite();
            ContestedRoad();
            CoveredRoad();
            TruckLoss();
            HuntedRoad(true);
            HuntedRoad(false);
            SeparateRoutes();
            PersonalLoads();
            HullRepair();
            RepairTime(Faction.Union);
            RepairTime(Faction.Frontier);
            LocalInfantry();
            NearbySupply();
            DryFetch();
            TakenDepot();
            PostLoad();
            PartialPickup();
            Automatic();
            BaysFit();
            HomeExits();
            RelaySupply();
            BaseTruckOrder();
            ConvoyOrders();
            ConvoyLoads();
            OccupiedTruck(danger:false);
            OccupiedTruck(danger:true);
            PartialLoad();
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
            TruckLoad();
            HoldRoute(false);
            HoldRoute(true);
            BayChoice();
            Docks();
            OccupiedPickup();
            ReturnRetry();
            PickupBesideWreck();
            DisconnectedPickup();
            OccupiedApproach();
            NoBayLeft();
        }

        static void MineClearance()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            void Work(Group crew,FieldOp order,Vector2 at)
            {
                var error=game.Mines.Order(crew,order,at,true);
                Require(error==null,$"{order} at {at} / {error}");
                while (game.Mines.Working(crew)) game.Tick();
            }

            var at=game.Company.Yard+Vector2.right*200;
            game.Company.Sites[0].Ammo=Skirmish.Load;
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=at,End=at });
            var site=game.Company.Sites[^1];
            var truck=game.OwnTruck(site);
            var line=truck.Supply;
            Require(game.Wait(()=>line.Stage==SupplyStage.Delivering && line.Bay.HasValue,120) && truck.Reserve>0,"No loaded truck for the mined bay");
            var bay=line.Bay.Value;
            int load=truck.Reserve;
            var across=Vector2.Perpendicular((bay-at).normalized);
            var crew=game.Groups[game.StageCheck(1,Role.Engineer,bay+across*12).Id];
            Work(crew,FieldOp.AT,bay);
            bool Held() => game.Company.ApproachingMine(truck.Leader) && truck.Leader.Velocity==Vector2.zero;
            game.AdvanceUntil(1800,Held);
            AdvanceWhileOpen(game,22);
            Require(Held() && line.Bay==bay && truck.Reserve==load && site.Ammo==0 &&
                !game.Mines.All[0].Contains(truck.Position),$"Truck entered a marked bay or dropped the load: {truck.Leader.Trip()}");
            Require(truck.PausedFor==OrderPause.Minefield,"The stopped truck did not report the minefield");
            Work(crew,FieldOp.Clear,bay);
            Require(game.Wait(()=>truck.Reserve==0,120) && site.Ammo==load && !Held() &&
                truck.PausedFor==OrderPause.None,"Cleared truck never resumed delivery");

            var point=new Vector2(100.5f,256.5f);
            crew=game.Groups[game.StageCheck(1,Role.Engineer,point+Vector2.up*14).Id];
            Work(crew,FieldOp.AP,point);
            var patient=game.StageCheck(1,Role.Line,point).Leader;
            patient.Health=Condition.Injured;
            patient.Duty=Duty.Resting;
            patient.RestUntil=int.MaxValue;
            var medic=game.StageCheck(1,Role.Medic,point+Vector2.left*12).Leader;
            medic.Assist(game.Map,patient,tick:game.Ticks);
            AdvanceWhileOpen(game,16);
            Require(patient.Helper==medic && patient.Aid==0 && !game.Mines.All[0].Contains(medic.Position),
                "Medic abandoned the casualty or ignored the marked approach");
            Require(medic.Team.PausedFor==OrderPause.Minefield,"The stopped medic did not report the minefield");
            Work(crew,FieldOp.Clear,point);
            // Clearing the lane and walking there, then the dressing.
            AdvanceWhileOpen(game,10+Mathf.CeilToInt(Laws.AidSeconds(patient.WoundSite,Condition.Injured,true)));
            Require(medic.Team.PausedFor==OrderPause.None,"The medic still reported the cleared field");
            Require(patient.Health==Condition.Fit && game.AllGrenades.Count==0,"Medic never resumed after clearance");
        }

        static void HullRepair()
        {
            var game=Vale.Load().Encounter();
            var f=game.Company;
            var tank=game.StageCheck(1,Role.Tank,f.Yard+Vector2.right*70);
            var hull=tank.Leader;
            var truck=game.StageCheck(1,Role.Hauler,hull.Position+Vector2.up*8);
            truck.Reserve=0;
            hull.Wound(false,game.Ticks,3);
            int price=Profile.RepairPrice(f.UnitCost(Role.Tank),tank.Durability);
            f.Supplies=price;
            AdvanceWhileOpen(game,10);
            Require(hull.Injuries==3 && f.Supplies==price,"Empty truck repaired the tank");
            truck.Reserve=truck.Capacity;
            AdvanceWhileOpen(game,1);
            Require(hull.Injuries==3 && hull.Aid==0 && hull.Prepared==Production.TicksPerSecond,"Repair skipped the service interval");
            hull.Wound(false,game.Ticks);
            AdvanceWhileOpen(game,3);
            Require(hull.Injuries==4 && hull.Aid==0 && hull.Prepared==Production.TicksPerSecond && f.Inbound.Deliveries==1 &&
                f.Supplies==price+DeliverySchedule.Stores,"Repair continued under fire");
            AdvanceWhileOpen(game,1);
            f.Supplies=price;
            AdvanceWhileOpen(game,Laws.RepairSetup/Production.TicksPerSecond+1);
            Require(hull.Injuries==3 && f.Supplies==0,"Wrong repair debit or unpaid hull points");
            f.Supplies=100;
            hull.Wound(false,game.Ticks,Profile.Durability(Role.Tank));
            AdvanceWhileOpen(game,10);
            Require(!hull.Mobile && hull.Injuries==Profile.Durability(Role.Tank) && f.Supplies==100,
                "Serviced a wreck");
        }

        // The crew beside a truck, then with fitters and no truck. Once everybody is at work, each point takes what the law says.
        static void RepairTime(Faction army)
        {
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV})
                foreach (bool fitters in new[]{false,true})
                {
                    var game=Vale.Load().Duel(army);
                    var f=game.Company;
                    var team=game.StageCheck(1,role,f.Yard+Vector2.right*70);
                    var hull=team.Leader;
                    var help=game.StageCheck(1,fitters ? Role.Engineer : Role.Hauler,hull.Position+Vector2.up*7);
                    help.Reserve=help.Capacity;
                    int points=team.Durability/2;
                    hull.Wound(false,game.Ticks,points);
                    Require(hull.Mobile && hull.Injuries==points && hull.RepairPoints==points,$"{army} {role} left the wrong damage");
                    AdvanceWhileOpen(game,5);
                    if (fitters)
                    {
                        var error=game.Engineering.Repair(game.Groups[help.Id],hull.Position,true);
                        Require(error==null,$"{army} engineers refused the {role} / {error}");
                    }
                    int first=0, left=points;
                    for (int t=0;t<60*Production.TicksPerSecond && hull.Injuries>0;t++)
                    {
                        f.Supplies=team.RepairCost;
                        int before=hull.Injuries;
                        game.Tick();
                        if (first==0 && hull.Injuries<before && (!fitters || help.People.Count(p=>p.Duty==Duty.Working)==Skirmish.Fitters))
                            (first,left)=(game.Ticks,hull.Injuries);
                    }
                    float took=(game.Ticks-first)*Skirmish.Step, law=left*Laws.RepairSeconds(false,
                        Laws.RepairHands(team.CrewSize,fitters ? Skirmish.Fitters : 0,help.Role,army));
                    Require(hull.Injuries==0 && first>0 && left>=2 && Mathf.Abs(took-law)<=.5f,
                        $"{army} {role}, fitters {fitters}: {left} points took {took:F2} s, the law says {law:F2}, {hull.Injuries} left");
                }
        }

        static void PersonalLoads()
        {
            var game=CheckTerrain.Flat().Encounter();
            var side=game.Company;
            var home=side.Sites[0];
            var (driver,truck)=game.Stage(1,Role.Hauler,game.Map.Size.Center);
            var tank=game.StageCheck(1,Role.Tank,driver.Position+Vector2.right*8);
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
            for (int t=1;t<Person.HandoverTicks;t++) game.Tick();
            Require(line.Delivered==0 && driver.Reserve==driver.Capacity && hull.NeedsVehicleAmmo,
                "Assigned truck skipped heavy ammunition handover");
            Require(game.AdvanceUntil(80,()=>!hull.NeedsVehicleAmmo) && hull.BlastAmmo==tank.Stats.BlastFor(tank.Equipment) &&
                line.Delivered==cost && driver.Reserve==driver.Capacity-cost,
                "Assigned refill lost stores or missed the last round");
            game.CancelSupply(truck);

            var carrier=game.StageCheck(1,Role.IFV,driver.Position-Vector2.right*8);
            --carrier.Leader.Ammo;
            driver.Reserve=carrier.Stats.RoundCost-1;
            game.Distribute(side);
            Require(carrier.Leader.NeedsVehicleAmmo && carrier.Reserve==carrier.Capacity &&
                driver.Reserve==carrier.Stats.RoundCost-1,"Carrier spent its own cargo or accepted a fractional refill");
            ++driver.Reserve;
            game.Distribute(side);
            Require(carrier.Leader.NeedsVehicleAmmo,"Parked truck skipped heavy ammunition handover");
            Require(game.AdvanceUntil(Person.HandoverTicks+10,()=>!carrier.Leader.NeedsVehicleAmmo) && driver.Reserve==0,
                "Parked truck missed the final refill");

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
            int full=launcher.BlastAmmo;
            --launcher.BlastAmmo;
            team.Reserve=team.Stats.RoundCost-1;
            game.Distribute(side);
            Require(launcher.BlastAmmo==full-1 && team.Reserve==team.Stats.RoundCost-1,"Partial reserve paid for a launch");
            ++team.Reserve;
            game.Distribute(side);
            Require(launcher.BlastAmmo==full && team.Reserve==0,"Launcher missed a paid refill");
            var partner=team.People[1];
            int normal=partner.Ammo;
            --partner.Ammo;
            team.Reserve=1;
            game.Distribute(side);
            Require(partner.Ammo==normal && team.Reserve==0,"Partner could not use the last single store");
        }

        static void LocalInfantry()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var (post,guard)=RunnerPost(game,stocked:true);
            AdvanceWhileOpen(game,20);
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
            at.Leader.BlastAmmo=at.Reserve=0;
            at.Leader.Position=post.Position+Vector2.right*28;
            int cost=at.Stats.RoundCost;
            post.Ammo=cost+3*Person.Refill;
            post.Capture=1;
            game.Distribute(f);
            Require(post.Ammo==cost+3*Person.Refill && at.Leader.BlastAmmo==0,"A contested post issued stores");
            post.Capture=0;
            game.Distribute(f);
            Require(at.Leader.BlastAmmo==1 && at.Reserve==0 && near.Ammo==1+Person.Refill &&
                guard.People[0].Ammo+guard.People[1].Ammo==1+2*Person.Refill && post.Ammo==0 && truck.Reserve==0 &&
                far.Ammo==0 && line.Leader.Ammo==0,"Reopened post mischarged a launcher or refilled beyond reach");
            Require(post.Reported==post.Goal,"Empty post bypassed its radio delay");
            AdvanceWhileOpen(game,3);
            Require(post.Reported==0,"Nearby troops emptied the post without calling for a resupply");
        }

        // The map may show a truck as supplying exactly while it hands out rounds, as its last report told us.
        static void NearbySupply()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            foreach (var site in game.Company.Sites) site.Ammo=0;
            var park=game.OpenField(Vector2.right);
            var (driver,truck)=game.Stage(1,Role.Hauler,park);
            var team=game.StageCheck(1,Role.Line,park+Vector2.up*8);
            void Expect(bool supplies,string state)
            {
                // Long enough for a report from out here.
                AdvanceWhileOpen(game,4);
                team.Reserve=0;
                AdvanceWhileOpen(game,1);
                Require(team.Reserve>0==supplies && truck.SuppliesNearby==supplies,
                    $"A truck {state} gave the squad beside it {team.Reserve} and is shown as {(truck.SuppliesNearby ? "" : "not ")}supplying");
            }
            Expect(true,"standing by");
            driver.Leader.Crew.Disabled=true;
            Expect(false,"without a crew");
            driver.Leader.Crew.Disabled=false;
            driver.Reserve=0;
            Expect(false,"without stores");
            driver.Reserve=driver.Capacity;
            // Booked seats keep it from a new delivery, not from handing out what it carries.
            var riders=game.Groups[game.StageCheck(1,Role.Line,park-Vector2.up*45).Id];
            Require(game.Board(riders,truck)==null && !game.CanHaul(truck),"Nobody booked a seat");
            Expect(true,"waiting for passengers");
            game.Stop(riders);
            AdvanceWhileOpen(game,2);
            Require(game.Move(truck,park+Vector2.right*60),"The truck could not leave");
            Expect(false,"on the move");
        }

        // With no truck to come, a dry squad walks to the stores and back to where it was. Told to hold, it stays.
        static void DryFetch()
        {
            foreach (bool held in new[]{false,true})
            {
                var game=new Skirmish(CheckTerrain.Flat());
                foreach (var each in game.Teams(1))
                    if (each.Role==Role.Hauler) foreach (var p in each.People) p.Health=Condition.Dead;
                var home=game.Company.Sites[0];
                var (team,group)=game.Stage(1,Role.Line,home.Position+Vector2.right*60);
                if (held) game.Stop(group);
                AdvanceWhileOpen(game,5);
                var post=team.Leader.Position;
                team.Reserve=0;
                foreach (var p in team.People) p.Ammo=0;
                bool Rounds() => System.Array.Exists(team.People,p=>p.Ammo>0);
                if (held)
                {
                    AdvanceWhileOpen(game,60);
                    Require(!Rounds() && (team.Leader.Position-post).sqrMagnitude<1,"A squad told to hold left its place for rounds");
                    continue;
                }
                Require(game.Wait(()=>group.DescribeActivity(out _)=="Fetching ammunition",20),"A dry squad with no truck coming stayed where it was");
                Require(game.Wait(()=>Rounds() && team.PausedFor==OrderPause.None && (team.Leader.Position-post).sqrMagnitude<36,120),
                    $"Dry squad {(Rounds() ? "never came back" : "got no rounds")}, {(team.Leader.Position-post).magnitude:F0} m from its place");
            }
            // The only squad on a town block would lose it on the way, so it waits there for a truck.
            var battle=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.TownControl));
            foreach (var each in battle.Teams(1))
                if (each.Role==Role.Hauler) foreach (var p in each.People) p.Health=Condition.Dead;
            foreach (var each in battle.Teams(-1)) each.Isolated=true;
            var town=battle.Towns.OrderBy(t=>(t.Center-battle.Company.Yard).sqrMagnitude).First();
            var guard=battle.Stage(1,Role.Line,town.BlockCenter(0)).Item1;
            AdvanceWhileOpen(battle,5);
            var place=guard.Leader.Position;
            guard.Reserve=0;
            foreach (var p in guard.People) p.Ammo=0;
            AdvanceWhileOpen(battle,60);
            Require(town.BlockAt(place)>=0 && (guard.Leader.Position-place).sqrMagnitude<1,"A town block's only squad left it for rounds");
        }

        // An overrun depot serves whoever holds it. His squad fills up there, his truck lifts the rest as loot, and once the
        // owners are back it serves him no more.
        static void TakenDepot()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            var depot=game.Prebuild(game.Rival,Works.Depot);
            foreach (var each in game.Teams(-1))
                if (each.Role==Role.Hauler) foreach (var p in each.People) p.Health=Condition.Dead;
                else if (each.Stats.Human) each.Isolated=true;
            var way=(game.Company.Yard-depot.Position).normalized;
            var squad=game.StageCheck(1,Role.Line,depot.Position+way*(depot.CaptureReach-2));
            int Carried() { int rounds=squad.Reserve; foreach (var p in squad.People) rounds+=p.Ammo*p.Member.Sidearm.RoundCost; return rounds; }
            Require(game.AdvanceUntil(60*20,()=>depot.Lost),"A squad at an undefended depot never overran it");
            foreach (var p in squad.People) { p.Ammo=30; p.Grenades=p.GrenadeLoad; }
            squad.Reserve=0;
            depot.Ammo=90;
            int held=Carried();
            game.AdvanceTicks(5*20);
            // Magazines only: a launcher's round is not counted here.
            Require(depot.Ammo==0 && Carried()-held is >60 and <=90,$"The captors gained {Carried()-held} rounds while {90-depot.Ammo} left the shelf");
            squad.Isolated=true;
            var truck=game.StageCheck(1,Role.Hauler,depot.Position+way*(depot.CaptureReach+1));
            game.Stop(game.Groups[truck.Id]);
            truck.Reserve=0;
            depot.Ammo=200;
            Require(game.AdvanceUntil(30*20,()=>depot.Ammo==0) && truck.Loot==200 && truck.Reserve==200,
                $"A truck at their depot lifted {truck.Reserve}, {truck.Loot} of it as loot, and left {depot.Ammo}");
            var theirs=game.StageCheck(-1,Role.Line,depot.Position-way*(depot.CaptureReach-2));
            Require(game.AdvanceUntil(60*20,()=>!depot.Lost),"Its owners never took the depot back");
            depot.Ammo=200;
            theirs.Isolated=true;
            var late=game.StageCheck(1,Role.Line,depot.Position+way*(depot.CaptureReach+8));
            foreach (var p in late.People) p.Ammo=30;
            game.AdvanceTicks(20);
            Require(depot.Ammo==200,"A depot taken back still served its captors");
        }

        // Nobody gives an order: one truck brings a new outpost its load, is free again and leaves it there.
        static void PostLoad()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            var post=game.Prebuild(game.Company,Works.Outpost);
            // A second one close by: neither may be stocked out of the other.
            var other=game.Prebuild(game.Company,Works.Outpost);
            var home=game.Company.Sites[0];
            post.Ammo=post.Reported=other.Ammo=other.Reported=0;
            home.Ammo=720;
            // Squads standing by fill pouches as the loads arrive, so neither stays exactly full.
            Require(game.AdvanceUntil(60*20*8,()=>post.Ammo>post.Goal*9/10 && other.Ammo>other.Goal*9/10),
                $"no truck stocked the new outposts: {post.Ammo} and {other.Ammo} of {post.Goal}");
            Require(game.AdvanceUntil(60*20*3,()=>game.Teams(1).All(team=>team.Role!=Role.Hauler || team.Supply==null)),
                "the truck stayed tied to the outpost");
            game.AdvanceTicks(60*20);
            // Left standing there, a truck drew the shelf down to the reserve. Passers-by may fill a few pouches.
            Require(post.Ammo>post.Goal*3/4 && other.Ammo>other.Goal*3/4,
                $"an outpost was emptied again, {post.Ammo} and {other.Ammo} of {post.Goal} left");
        }

        static void PartialPickup()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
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
            game.CheckOpeningRoster();
            foreach (var side in new[]{game.Company,game.Rival})
            {
                var teams=game.Sections(side.Side);
                Require(teams[3].Role==Role.Mole && teams[0].Role==Role.Line && teams[1].Role==Role.Line &&
                    teams[2].Role==Role.Hauler && teams[2].Reserve==teams[2].Capacity && teams[2].Reserve>0,
                    "Missing opening truck or changed opening shortcuts");
                Require(side.Count==teams.Count && side.Supplies==game.Rules.Supplies && side.Personnel==side.Beds &&
                    side.Queue.Count==0 && side.Reserved==0 && side.Inbound.Fleet==1,
                    "Opening truck consumed funds, staff or scheduled freight");
            }
            game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            var home=game.Company.Sites[0];
            Require(game.AvailableTruck(truck),"Starting truck already occupied");
            var (team,group)=game.Stage(1,Role.Line,driver.Position+Vector2.up*6);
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
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            var park=driver.Position;
            // The yard decides where the truck waits, so take the first bearing with open ground 91 m from it.
            var spot=park+Vector2.right*91;
            for (int angle=5;angle<360 && !(game.Map.Routes.Nearest(spot,Travel.Foot,out var open,8) && (open-spot).sqrMagnitude<.01f);angle+=5)
                spot=park+new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad))*91;
            var (team,group)=game.Stage(1,Role.Line,spot);
            var (stock,capacity)=group.ReportedSupply;
            float gap=Vector2.Distance(park,group.Position);
            Require(Mathf.RoundToInt(gap)==91 && driver.Reserve==driver.Capacity && stock==capacity && stock>0,
                $"Expected a loaded truck and a stocked team 91 m apart, got {gap:F1} m and {stock}/{capacity}");
            int issued=truck.Issued;
            Require(game.SendTruck(null,group,null,out var line)==null && line.Truck==truck,"Could not supply a stocked group");
            Require(StandingBy(line,group),"The paused dispatch board claimed delivery to a stocked team");
            AdvanceWhileOpen(game,10);
            Require(StandingBy(line,group) && truck.Issued==issued && driver.Position==park &&
                !driver.Leader.TravelPending && line.Bay==null && line.Delivered==0,
                $"Full truck {line.Status} a full team, {truck.Issued-issued} orders, drove {Vector2.Distance(park,driver.Position):F1} m");
            --team.Reserve;
            AwaitStock(game,group,capacity-1);
            Require(Skirmish.NeedsStores(group),"A partly spent reserve was reported full");
            Require(game.Wait(()=>line.Delivered!=0,90) && line.Delivered==1 && team.Reserve==team.Capacity,
                "Truck failed to top off the last store");
            AwaitStock(game,group,capacity);
            Contact(game,group.Position);
            game.Distribute(game.Company);
            Require(line.Wait==SupplyWait.Contact && line.Bay is Vector2 stop &&
                !Skirmish.Contested(game.Headquarters,stop,game.Ticks) && truck.Order==Intent.Supply,
                "Full stores left the truck parked in contact");
            Require(game.Wait(()=>StandingBy(line,group),90) && line.Bay==null && line.Delivered==1,
                "Truck never returned to standby after the all-clear");
        }

        static void StandbyPickup()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            AdvanceWhileOpen(game,DeliverySchedule.First);
            var home=game.Company.Sites[0];
            var driver=game.Sections(1)[2];
            var (team,group)=game.Stage(1,Role.Line,home.Position+Vector2.right*100);
            var (stock,capacity)=group.ReportedSupply;
            Require(stock==capacity && home.Ammo>=driver.Capacity,"Expected a stocked group and a full pickup");
            driver.Reserve=0;
            Require(game.SendTruck(null,group,game.Groups[driver.Id],out var line)==null && line.Loading && line.Source==home,
                "Empty truck skipped pickup for a stocked group");
            Require(game.Wait(()=>StandingBy(line,group),90) && !line.Loading && driver.Reserve==driver.Capacity &&
                line.Delivered==0 && !driver.Leader.TravelPending && line.Bay==null,
                $"Truck {line.Status} with {driver.Reserve}/{driver.Capacity} after pickup for a stocked group");
        }

        // A new section's first roll call always reports full stores. Let the
        // members report the shortage through their leader and the radio.
        static void AwaitStock(Skirmish game,Group group,int expected)
        {
            Require(game.AdvanceUntil(160,()=>group.ReportedSupply.stock==expected),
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
            Require(game.AdvanceUntil(160,()=>group.EnRoute) && group.Destination==halt,"No report of the march");
            return group;
        }

        static void PassingHelpers()
        {
            foreach (bool computer in new[]{false,true})
            foreach (var role in new[]{Role.Ambulance,Role.Hauler})
            foreach (var route in new[]{"open","watched","facing"})
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
                var at=game.Map.Size.Center;
                var squad=game.StageCheck(1,Role.Line,at+Vector2.up*(role==Role.Ambulance ? 60 : 6));
                var goal=at+Vector2.right*40;
                var patient=squad.People[^1];
                game.Stop(game.Groups[squad.Id]);
                if (computer) game.EnableDuel();
                if (role==Role.Ambulance)
                {
                    // Separate the casualty from buddies who would finish the dressing before the ambulance arrived.
                    patient.Position=patient.Previous=at+Vector2.up*6;
                    patient.Wound(false,game.Ticks);
                    // Wait for the squad to report the ground quiet after the hit.
                    game.AdvanceTicks(20*Production.TicksPerSecond);
                    Require(patient.Health==Condition.Injured,"No casualty left for the ambulance");
                }
                else squad.Reserve=0;
                var truck=game.StageCheck(1,role,at-Vector2.right*40);
                var unit=game.Groups[truck.Id];
                int load=truck.Reserve;
                Require(game.Move(unit,goal,arrival:route=="facing" ? Vector2.right : default),"Helper refused the move");
                int order=unit.Issued;
                bool stopped=false,served=false;
                bool Arrived()
                {
                    if (route=="watched" && game.Ticks%Commander.ServiceReview==0) Contact(game,at+Vector2.up*40);
                    if (truck.PausedFor==OrderPause.Helping)
                    {
                        stopped=true;
                        served|=!truck.Leader.TravelPending && (role==Role.Ambulance ?
                            patient.TreatedAt==game.Ticks : truck.Reserve<load && squad.Reserve>0);
                    }
                    return !truck.Leader.TravelPending && Vector2.Distance(truck.Position,goal)<4;
                }
                string name=$"{role} / {route} / computer={computer}";
                Require(game.AdvanceUntil(1800,Arrived) && unit.Issued==order,$"{name} lost the move / {unit.Activity}");
                Require(route=="open" ? served : !stopped,$"{name} stopped={stopped} served={served}");
            }
        }

        static void RelayPost()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.FreeTowns));
            foreach (var g in game.Groups) if (g.Role==Role.Hauler) game.Stop(g);
            var at=game.Map.Size.Center;
            var bus=game.StageCheck(1,Profile.FieldBus,at);
            var unit=game.Groups[bus.Id];
            var squad=game.StageCheck(1,Role.Line,at+Vector2.up*20);
            var target=EmptyGroup(game,at+Vector2.right*100);
            game.AdvanceTicks(5*Commander.ServiceReview);
            Require(bus.Leader.BusDeployed && game.MobileRelay(squad) && unit.Issued==0 &&
                !game.AvailableTruck(unit) && game.AvailableTruck(unit,true),"Automatic supply took a working relay");
            Require(game.SendTruck(null,target,unit,out var line)==null && line.Truck==unit && !bus.Leader.BusDeployed,
                "Selected bus refused freight");
            game.CancelSupply(unit);
            Require(game.Board(game.Groups[squad.Id],unit)==null && game.AdvanceUntil(900,()=>squad.Riding==bus),
                "The relay could not carry passengers after freight");
        }

        static void AutomaticCalls()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,supplies:500));
            game.StageEncounter(0);
            foreach (var g in game.Groups) if (g.Role==Role.Hauler) game.Stop(g);
            var at=game.Map.Size.Center;
            var home=at+Vector2.right*60;
            var driver=game.StageCheck(1,Role.Hauler,home);
            var truck=game.Groups[driver.Id];
            var team=game.StageCheck(1,Role.Mortar,at);
            game.AdvanceTicks(100);
            bool Sent() => truck.Purpose==MovePurpose.Service && truck.EnRoute;
            var group=EmptyGroup(game,team);
            Require(game.AdvanceUntil(200,Sent) && group.EmptyAmmo,"No driver answered the report");
            game.Stop(truck);
            int held=truck.Issued;
            game.AdvanceTicks(300);
            Require(truck.Holding && truck.Issued==held && !truck.EnRoute,"A call displaced Hold");
            var post=home+Vector2.up*40;
            Require(game.Move(truck,post),"Couldn't release the driver");
            int direct=truck.Issued;
            Require(game.AdvanceUntil(1200,()=>!truck.ActiveOrder && Vector2.Distance(truck.Position,post)<4) &&
                truck.Issued==direct,"A call displaced a direct move");
            Require(game.AdvanceUntil(200,Sent),"No new trip after the move");
            Require(game.AdvanceUntil(3600,()=>!group.EmptyAmmo && !truck.ActiveOrder &&
                Vector2.Distance(truck.Position,post)<4),"Driver failed to deliver and return to the new post");
        }

        static void EmptyCarrier()
        {
            foreach (bool computer in new[]{false,true})
            {
                var game=new Skirmish(CheckTerrain.Flat(District.Foundry),new MatchRules(BattleMode.Conquest,
                    versus:true,alderFaction:Faction.Frontier,supplies:1000));
                if (computer) game.EnableDuel();
                foreach (var g in game.Groups) if (g.Role==Role.Hauler) game.Stop(g);
                var at=game.Map.Size.Center;
                var truck=game.StageCheck(1,Role.Hauler,at+Vector2.right*50);
                var carrier=game.StageCheck(1,Role.IFV,at);
                game.AdvanceTicks(100);
                int load=truck.Reserve;
                var group=EmptyGroup(game,carrier);
                Require(group.EmptyAmmo && game.AdvanceUntil(2*Person.HandoverTicks,()=>carrier.Leader.Ammo>0) &&
                    truck.Reserve<load && Vector2.Distance(truck.Position,carrier.Position)<=game.Company.TruckReach,
                    $"Empty IFV missed a loaded truck 50 m away, computer={computer}");
            }
        }

        static void BlockedDelivery(bool road)
        {
            var game=new Skirmish(CheckTerrain.Flat(District.Foundry),new MatchRules(BattleMode.Conquest,
                versus:true,alderFaction:Faction.Frontier,supplies:1000));
            foreach (var g in game.Groups) if (g.Role==Role.Hauler) game.Stop(g);
            var at=game.Company.Yard+Vector2.right*160;
            var driver=game.StageCheck(1,Role.Hauler,at+Vector2.up*100);
            var carrier=game.StageCheck(1,Role.IFV,at);
            game.AdvanceTicks(100);
            var group=EmptyGroup(game,carrier);
            var truck=game.Groups[driver.Id];
            if (road) Require(game.AdvanceUntil(200,()=>truck.Purpose==MovePurpose.Service && truck.EnRoute),"Missing delivery");
            else
            {
                game.Stop(truck);
                game.Stop(group);
                game.AdvanceTicks(200);
                Require(group.Holding && !group.EnRoute && group.EmptyAmmo,"Ammunition run displaced Hold");
                Require(game.Move(group,at),"Could not release empty IFV");
            }
            int order=group.Issued;
            Require(game.AdvanceUntil(600,()=>
            {
                if (road && game.Ticks%Commander.ServiceReview==0) Contact(game,at+Vector2.right*(Person.RifleRange-10));
                return carrier.PausedFor==OrderPause.Supplies;
            }),$"Empty IFV waited for a blocked truck / {truck.Activity} / {group.Activity}");
            Require(game.AdvanceUntil(3600,()=>carrier.PausedFor==OrderPause.None && carrier.Leader.Ammo>0 &&
                Vector2.Distance(at,carrier.Position)<4) && group.Issued==order,"IFV lost its post on the way to collect rounds");
        }

        static void MovingGroup()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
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
            var (driver,truck)=game.Stage(1,Role.Hauler,group.Position-Vector2.right*21,"Relief");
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
            Require(game.Wait(()=>line.Delivered>0,20) && driver.Reserve+line.Delivered==driver.Capacity,
                "Truck failed to resupply at the new halt");
        }

        static void ContestedGroup()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var home=game.Company.Yard;
            var group=EmptyGroup(game,home+Vector2.right*120);
            // Too far off for the team to look and find nobody there.
            var contact=group.Position+Vector2.right*(2*Look.Close);
            Contact(game,contact);
            Require(game.SendTruck(null,group,null,out var line)==null,"Could not assign a truck during contact");
            game.Distribute(game.Company);
            Require(line.Stage==SupplyStage.Waiting && line.WaitGroup==group && line.Why==$"Contact near {group.Call}" && line.Bay.HasValue,
                $"Truck {line.Status} during contact near {group.Call}");
            var point=line.Bay.Value;
            var driver=game.Sections(1)[line.Truck.Id];
            Require(Vector2.Distance(point,contact)>=Skirmish.ContestRadius &&
                Vector2.Distance(point,home)<Vector2.Distance(contact,home),$"Unsafe stop at {point} for contact at {contact}");
            // He holds the truck up while he is on the map and more likely still there than not.
            for (int quiet=0;quiet<Skirmish.ResumeTicks-1;)
            {
                game.Tick();
                bool near=game.Headquarters.Contacts.TryGetValue(701,out var seen) && seen.CloseTo(group.Position,game.Ticks);
                Require(game.Contested(group)==near,"The truck waited for somebody who has probably left");
                Require(!near || quiet==0,"A contact came back without a new report");
                if (!near) ++quiet;
                Require(line.Stage==SupplyStage.Waiting && line.WaitGroup==group && line.Bay==point && line.Delivered==0,
                    "Truck left its safe stop before the quiet period elapsed");
            }
            Require(!driver.Leader.TravelPending && Vector2.Distance(driver.Position,point)<2,
                $"Truck never parked at {point}, stopped at {driver.Position}");
            AdvanceWhileOpen(game,1);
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
            var (game,_,fob,post)=Route(PostRoster.Empty);
            game.SetPriority(fob,Urgency.Paused);
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            Contact(game,post.Position+(post.Position-game.Company.Yard).normalized*(Skirmish.ContestRadius-5));
            Require(game.SendTruck(post,null,truck,out var line)==null,"Could not assign an outpost delivery");
            AdvanceWhileOpen(game,5);
            Require(line.Stage==SupplyStage.Waiting && line.WaitSite==post && line.Why==$"Fighting at {post.Name}" && line.Bay is Vector2 stop &&
                !Skirmish.Contested(game.Headquarters,stop,game.Ticks) && driver.Reserve==driver.Capacity && post.Ammo==0,
                $"Outpost delivery {line.Status} with {driver.Reserve} stores during contact");
            // Renew contact so it breaks during the pause, not before it.
            Contact(game,post.Position);
            game.SetPriority(post,Urgency.Paused);
            Require(game.AdvanceUntil(CommandPost.Expiry,()=>!game.Contested(post)) && line.Stage==SupplyStage.Waiting &&
                line.Why==$"Road paused to {post.Name}","Contact did not expire while the road was paused");
            game.SetPriority(post,Urgency.Normal);
            AdvanceWhileOpen(game,1);
            Require(line.Stage==SupplyStage.Waiting && line.WaitSite==post && line.Why==$"Fighting at {post.Name}" && line.Delivered==0,
                "Resume skipped the quiet period or forgot the outpost");
            Require(game.Wait(()=>line.Delivered>0,120) && line.Delivered==post.Ammo && driver.Reserve+post.Ammo==driver.Capacity,
                $"Outpost received {post.Ammo} after contact, truck {line.Status} with {driver.Reserve} left");
        }

        static void CoveredRoad()
        {
            var game=CheckTerrain.Flat().Duel();
            game.StageEncounter(0);
            var middle=game.Map.Size.Center;
            var span=Vector2.right*(VehicleLibrary.ArmorRange+90);
            var source=new Site { Type=Works.Depot, Name="Pickup", Position=middle-span, TruckDue=int.MaxValue };
            var stop=new Site { Type=Works.Depot, Name="Delivery", Position=middle+span, TruckDue=int.MaxValue };
            game.Sites.Add(source);
            game.Sites.Add(stop);
            var (driver,truck)=game.Stage(1,Role.Hauler,source.Position+Vector2.right*9);
            driver.Reserve=0;
            stop.Target=driver.Capacity+72;
            source.Ammo=source.Goal+stop.Goal;
            var tank=game.StageQuiet(-1,Role.Tank,middle+Vector2.up*5);
            Require(game.AssignSupply(truck,source,stop)==null && game.AdvanceUntil(600,()=>driver.Leader.Walking &&
                driver.Reserve==driver.Capacity),"No loaded supply trip");
            var line=driver.Supply;
            // Both stops are outside contact. A gun covers the receiving yard, then only the short road.
            var desk=game.Headquarters;
            desk.Receive(new Sighting(701,game.Ticks,"Observer",stop.Position-Vector2.right*100,Vector2.left,Role.Tank),game.Ticks);
            game.AdvanceTicks(Skirmish.ResumeTicks);
            Require(line.RoadDanger && !string.IsNullOrEmpty(line.Why) && truck.Activity==line.Why &&
                !driver.Leader.TravelPending && !truck.Holding && driver.Reserve==driver.Capacity,"Unsafe or unexplained supply wait");
            desk.ConfirmLoss(701,game.Ticks,game.Ticks);
            float nearest=float.PositiveInfinity;
            void Watch()
            {
                if (game.Ticks%Production.TicksPerSecond==0) desk.Receive(new Sighting(tank.Leader,game.Ticks,"Observer"),game.Ticks);
                nearest=Mathf.Min(nearest,Vector2.Distance(driver.Position,tank.Position));
            }
            Watch();
            Require(game.AdvanceUntil(6000,()=>line.Delivered>0,Watch) && driver.Supply==line &&
                nearest>tank.Vehicle.ArmedRange && driver.Reserve+stop.Ammo==driver.Capacity,
                $"Supply did not resume around the reported tank, nearest {nearest} m, {truck.Activity}");
        }

        static void ContestedRoad()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            // Run between scheduled yard arrivals so every store is accounted for.
            AdvanceWhileOpen(game,DeliverySchedule.First);
            var home=game.Company.Sites[0];
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null && home.Ammo>0,"No forward road or opening load");
            var truck=game.OwnTruck(fob);
            var line=truck.Supply;
            // The road is counted from its last scheduled load on.
            int stock=home.Ammo, landed=game.Inbound.Deliveries;
            int Total() => stock+(game.Inbound.Deliveries-landed)*DeliverySchedule.Rounds;
            fob.Capture=Skirmish.AdvanceClaim(fob,1,0);
            game.AdvanceTicks(20);
            line=truck.Supply;
            Require(line.Wait==SupplyWait.Contact && line.WaitSite==fob && line.Why==$"Fighting at {fob.Name}" && truck.Reserve==0 &&
                home.Ammo==Total() && game.Docked(truck,home) | (truck.Position-home.Position).magnitude<Skirmish.ContestRadius,
                $"Truck left for a contested base: {truck.Leader.Trip()}");
            Require(game.Wait(()=>line.Stage==SupplyStage.Delivering && !game.Docked(truck,home),120),$"No trip after the capture cleared: {truck.Leader.Trip()}");
            int load=truck.Reserve;
            Require(line.Destination==fob && load>0 && home.Ammo+load==Total(),$"No loaded trip after the capture cleared: {truck.Leader.Trip()}");
            var contact=fob.Position+(fob.Position-home.Position).normalized*(Skirmish.ContestRadius-5);
            Contact(game,contact);
            Require(game.Wait(()=>line.Wait==SupplyWait.Contact,20) && line.WaitSite==fob && truck.Reserve==load && fob.Ammo==0,
                $"Truck did not hold back with its load: {truck.Leader.Trip()}");
            for (int t=0;t<30*20;t++)
            {
                if (t%100==0) Contact(game,contact);
                game.Tick();
            }
            Require(!truck.Leader.Walking && Vector2.Distance(truck.Position,contact)>=Skirmish.ContestRadius && truck.Reserve==load &&
                fob.Ammo==0 && home.Ammo+load==Total(),
                $"Waiting out the fighting lost stores: {home.Ammo} at home, {fob.Ammo} at base, {truck.Reserve} aboard of {Total()}, {truck.Leader.Trip()}");
            Require(line.Truck.Activity==line.Why,"The waiting truck did not report why the road was closed");
            Contact(game,fob.Position);
            game.AdvanceTicks(Sighting.ReportLife);
            Require(game.Headquarters.Contacts.TryGetValue(701,out var old) && old.CloseTo(fob.Position,game.Ticks) && !game.Contested(fob),
                "A remembered position kept the base closed after contact broke");
            Require(game.Wait(()=>truck.Reserve==0,CommandPost.Expiry/Production.TicksPerSecond+120) && fob.Ammo==load,
                $"The load never arrived after the fighting: {truck.Leader.Trip()}");
        }

        // Trucks destroyed under a tank: no free truck follows into the same gun until the tank has not been reported
        // for as long as the drive takes. That holds for a base's own truck and for a route handed to another truck,
        // also when only the routed truck is lost and no base waits for one of its own.
        static void HuntedRoad(bool both)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            var at=game.Company.Yard+Vector2.right*400;
            var home=game.Company.Sites[0];
            home.Ammo=Skirmish.Load*4;
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=at,End=at });
            var fob=game.Company.Sites[^1];
            var own=game.OwnTruck(fob);
            var routed=ExtraTruck(game,"Route");
            Require(game.AssignSupply(routed,home,fob)==null,"No route to lose");
            var first=game.Sections(1)[routed.Id];
            Require(game.Wait(()=>own.Supply.Stage==SupplyStage.Delivering && !game.Docked(own,home) &&
                !game.Docked(first,home) && first.Reserve>0,120),"No trucks on the road to hunt");
            var tank=(home.Position+fob.Position)/2+Vector2.up*150;
            void Report() => game.Headquarters.Receive(new Sighting(702,game.Ticks,"Observer",tank,Vector2.down,Role.Tank),game.Ticks);
            // The free truck the lost route is handed to.
            Group Next() => game.Groups.FirstOrDefault(g=>g.Id!=routed.Id && game.SupplyFor(g) is { Convoy:false, Destination:var to } && to==fob);
            Report();
            first.Leader.Health=Condition.Dead;
            if (both) own.Leader.Health=Condition.Dead;
            for (int t=0;t<Skirmish.TruckReplacement*4;t++)
            {
                if (t%100==0) Report();
                game.Tick();
                Require((fob.Truck==null || fob.Truck==own) && (Next() is not { } sent || (sent.Position-fob.Position).magnitude>200),
                    $"A truck followed the lost ones, {t/20} s on, under a reported tank");
                Require(t<20 || game.Ticks<fob.HuntedUntil,$"The road was given up as clear {t/20} s on, under a reported tank");
            }
            var next=Next();
            Require(next!=null && game.Sections(1)[next.Id].Reserve>0,"No free truck took the route over and waited with its load");
            int held=fob.Ammo;
            Require(game.Wait(()=>both ? fob.Ammo>held && fob.Truck!=null && fob.Truck!=own : game.Ticks>=fob.HuntedUntil,600),
                "The road stayed hunted after the tank was no longer reported");
        }

        static Group ExtraTruck(Skirmish game,string call)
        {
            Require(game.FindBay(game.Company,Role.Hauler,out var bay),"No free truck bay");
            return game.Groups[game.StageCheck(1,Role.Hauler,bay,call).Id];
        }

        static void TruckLoss()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var group=EmptyGroup(game,game.Company.Yard+Vector2.right*100);
            var truck=game.Groups[2];
            var held=ExtraTruck(game,"Held");
            var busy=ExtraTruck(game,"Busy");
            // The only eligible truck is farther away than either busy one.
            var spare=game.Groups[game.StageCheck(1,Role.Hauler,game.Company.Yard+Vector2.down*100,"Spare").Id];
            game.Stop(held);
            Require(game.SendTruck(null,group,truck,out var line)==null,"Could not start route before loss");
            AdvanceWhileOpen(game,3);
            Require(held.Holding && game.Move(busy,group.Position) && game.AvailableTruck(spare),"Replacement setup failed");
            game.Sections(1)[truck.Id].Leader.Health=Condition.Dead;
            game.AdvanceUntil(100,()=>game.SupplyFor(spare)!=null);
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
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            ExtraTruck(game,"Second");
            var east=EmptyGroup(game,game.Company.Yard+Vector2.right*100);
            var south=EmptyGroup(game,game.Company.Yard+Vector2.down*100,"Grove");
            Require(game.SendTruck(null,east,null,out var first)==null,"No first truck");
            Require(game.SendTruck(null,south,null,out var second)==null && first.Truck!=second.Truck,"No independent second truck");
            var park=first.Truck.Position;
            AdvanceWhileOpen(game,3);
            int reach=game.Company.TruckReach;
            Require(first.Bay is Vector2 a && Vector2.Distance(a,east.Position)<=reach &&
                second.Bay is Vector2 b && Vector2.Distance(b,south.Position)<=reach,"Both trucks followed the same team");
            game.Stop(first.Truck);
            AdvanceWhileOpen(game,3);
            Require(first.Truck.Holding && game.SupplyFor(first.Truck)==null && game.Serving(null,east)==null &&
                game.Serving(null,south)==second && second.Bay.HasValue,"Hold changed another truck's route");
            Require(game.SendTruck(null,east,first.Truck,out var resumed)==null,"Held truck refused its previous destination");
            AdvanceWhileOpen(game,2);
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
            var (game,_,fob,post)=Route(PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            var yard=game.Company.Sites[0];
            // Give the truck a pickup on its first trip. An empty yard sends it to open the road empty.
            yard.Ammo=Skirmish.Load;
            var truck=game.OwnTruck(fob);
            var line=truck.Supply;
            // The way back takes as long as the way out, on the same soft ground.
            Require(game.Wait(()=>line.Stage==SupplyStage.Loading && truck.Reserve>0,120),$"truck never loaded: {truck.Leader.Trip()}");
            var pad=truck.Position;
            Require(game.Wait(()=>line.Stage==SupplyStage.Unloading,120),"truck never reached the FOB");
            var parked=game.StageCheck(1,Role.Hauler,pad);
            game.Stop(game.Groups[parked.Id]);
            Require(game.Wait(()=>truck.Reserve==0 && game.Docked(truck,yard),180) && parked.Holding && (parked.Position-pad).sqrMagnitude<1 &&
                !Routes.Overlap(Role.Hauler,truck.Position,truck.Leader.Facing,Role.Hauler,parked.Position,parked.Leader.Facing),
                $"truck did not find a clear bay to load at: {truck.Leader.Trip()}, last at {pad}, parked {parked.Position}");
        }

        static void ReturnRetry()
        {
            // An empty truck drives home past a man who lies in its lane.
            var game=Vale.Load().Duel();
            var start=new Vector2(185.5f,60.5f);
            var pad=start+Vector2.right*22;
            var (team,truck)=game.Stage(1,Role.Hauler,start);
            team.Reserve=0;
            Require(game.Move(truck,pad) && game.Wait(()=>team.Leader.Walking,3) && team.Leader.RoadTarget==pad,"No straight return to obstruct");
            var obstacle=start+Vector2.right*11;
            var person=game.StageCheck(1,Role.Sniper,start+Vector2.up*45).Leader;
            person.Position=person.Previous=obstacle;
            person.Wound(true,game.Ticks);
            float wide=0;
            Require(game.AdvanceUntil(30*Production.TicksPerSecond,()=>!team.Leader.TravelPending && (team.Position-pad).sqrMagnitude<1,
                    ()=>wide=Mathf.Max(wide,Mathf.Abs(team.Position.y-start.y))) && person.Position==obstacle && wide>RoadUser.HalfWidth,
                $"Truck failed to return round the man in its lane: {team.Leader.Trace(game.Map.Routes)} at {team.Position}, {wide:F1} m aside");
        }

        static void PickupBesideWreck()
        {
            var roads=new Routes();
            var pad=new Vector2(180,60);
            var center=pad+Vector2.one*.5f;
            var axis=Vector2.one.normalized;
            // It reaches 35 cm into a truck standing on the cell's centre, and clears one on the pickup.
            var wreck=CheckTerrain.Truck(center,id:1);
            wreck.Position=wreck.Previous=center+axis*(2*wreck.Driver.Half.x-.35f);
            wreck.Health=Condition.Dead;
            wreck.Driver.Begin(wreck.Position,axis,false,wreck.Position,0);
            roads.Wrecks.Add(wreck.Driver);
            roads.Traffic.Add(wreck.Driver);
            var start=wreck.Position+Vector2.one*10;
            var driver=CheckTerrain.Truck(start).Driver;
            var path=new List<Vector2>();
            bool Detour(Vector2 stop)
            {
                roads.NewTick();
                driver.Begin(start,-axis,true,stop,1);
                return roads.Around(start,stop,wreck.Position,axis,Travel.Wheel,path,driver:driver);
            }

            // The two stops share a cell. On its centre there is only room for a truck that stands across the wreck's end.
            Require(!roads.BayTaken(pad,null,driver) && roads.WreckClear(driver,pad,-axis) &&
                !roads.WreckClear(driver,center,-axis),"Expected a clear pickup beside an occupied cell centre");
            Require(!Detour(center) || roads.WreckClear(driver,center,(center-path[^2]).normalized),"Truck routed to a stop inside the wreck");
            Require(Detour(pad) && path.Count>1 && path[path.Count-1]==pad && !path.Contains(center),
                "Truck failed to detour to the clear pickup without steering through the wreck");
            Require(roads.OpenSegment(start,pad,Travel.Wheel),"Wreck detour left a temporary obstacle on the map");
        }

        static void DisconnectedPickup()
        {
            var game=Vale.Load().Duel();
            AdvanceWhileOpen(game,DeliverySchedule.First);
            var yard=game.Sites[0];
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No forward base for the return trip");
            var truck=game.OwnTruck(fob);
            var line=truck.Supply;
            int stock=yard.Ammo+truck.Reserve, landed=game.Inbound.Deliveries;
            Require(game.Wait(()=>line.Stage==SupplyStage.Loading && truck.Reserve>0,60),"Truck never loaded");
            var pad=line.Bay.Value;
            Require(game.Wait(()=>line.Stage==SupplyStage.Delivering && (truck.Position-pad).sqrMagnitude>=4*4,120),"Truck did not leave with the yard's load");
            int load=truck.Reserve;
            Require(load>0 && yard.Ammo+load==stock+(game.Inbound.Deliveries-landed)*DeliverySchedule.Rounds,"Load missing from the yard");

            // Close only the neighbouring cells. The pickup itself stays open.
            var roads=game.Map.Routes;
            var cell=new Vector2((int)pad.x+.5f,(int)pad.y+.5f);
            foreach (var direction in new[]{ Vector2.left,Vector2.right,Vector2.up,Vector2.down })
                roads.Block(cell+direction,.5f,Travel.Wheel);
            Require(roads.Free(pad,Travel.Wheel) && !roads.Reachable(truck.Position,pad,Travel.Wheel),
                "Original pickup was not isolated");
            int revision=roads.RevisionOf(Travel.Wheel);
            // Turned back on the road, it takes the load home again.
            game.SetPriority(fob,Urgency.Paused);
            for (int t=0;t<60*Production.TicksPerSecond && !game.Docked(truck,yard);t++)
            {
                game.Tick();
                Require(truck.Reserve==load && fob.Ammo==0,"Load changed on the way back to the yard");
            }
            Require(roads.RevisionOf(Travel.Wheel)==revision && game.Docked(truck,yard) && (truck.Position-pad).magnitude>BayApproach.Reach,
                $"Truck failed to return on unchanged ground: {truck.Leader.Trip()}, pickup {pad}");
            game.SetPriority(fob,Urgency.Normal);
            Require(game.Wait(()=>truck.Reserve==0,120) && fob.Ammo==load,$"The load never came through after the pause: {truck.Leader.Trip()}");
        }

        static void OccupiedApproach()
        {
            var (game,_,fob,post)=Route(PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            var truck=game.OwnTruck(fob);
            var line=truck.Supply;
            Require(game.Wait(()=>line.Stage==SupplyStage.Delivering && line.Bay.HasValue && truck.Leader.Walking,120),"No scheduled approach to block");
            var first=line.Bay.Value;
            Require(game.Map.Routes.TurnFor(first,out var turn) && turn!=first,"No turn-in to occupy");
            var parked=game.StageCheck(1,Role.Hauler,turn);
            var parkedDriver=parked.Leader;
            parkedDriver.Position=parkedDriver.Previous=turn;
            game.Stop(game.Groups[parked.Id]);
            for (int t=0;t<90*20 && line.Stage==SupplyStage.Delivering;t++)
            {
                game.Tick();
                Require(truck.Leader.Driver.Still<30*20,"Waited out the trip at an occupied turn");
            }
            Require(parked.Holding && (parkedDriver.Position-turn).sqrMagnitude<1 &&
                line.Stage==SupplyStage.Unloading && line.Bay.HasValue && line.Bay!=first,
                $"Blocked turn at {turn}, first bay {first}, now {truck.Leader.Trip()}");
        }

        static void NoBayLeft()
        {
            // Burnt out beside the yard, where it spoils one bay after the other.
            var game=new Skirmish(CheckTerrain.OpenRoad());
            var wreck=game.StageCheck(1,Role.Hauler,new Vector2(206,34)).Leader;
            wreck.Facing=wreck.PreviousFacing=Vector2.up;
            wreck.Wound(false,game.Ticks,99);
            var (truck,site)=game.Carry(new Vector2(225,40.5f),new Vector2(152.5f,52.5f),"Yard");
            Require(game.Wait(()=>truck.Brought(site),90) && site.Ammo==Skirmish.Load,
                $"A full truck in reach of the yard kept its load: {truck.Trip()}, {site.Ammo} delivered");
        }

        static void BayChoice()
        {
            var layout=CheckTerrain.Open();
            var map=new Battlefield(layout);
            var roads=map.Routes;
            var start=new Vector2(155.5f,40.05f);
            var near=start+Vector2.right*40;
            var side=near+Vector2.up*7;
            var site=new Site { Type=Works.Outpost, Position=near+Vector2.right*10 };
            var far=site.Position+Vector2.right*10;
            int clock=0, crews=0;
            var every=new List<Vector2> { far,near,side };
            var none=new List<Vector2>();
            var road=new List<Vector2>();
            (Person truck,Vector2? bay,bool busy) Dispatch(Vector2? origin=null,List<Vector2> missed=null,List<Vector2> bays=null,object owner=null)
            {
                var truck=CheckTerrain.Truck(origin??start,map,++crews);
                truck.Driver.Begin(truck.Position,Vector2.right,false,truck.Position,0);
                roads.NewTick(clock);
                var mine=owner ?? new object();
                var bay=BayApproach.Best(roads,truck.Position,site,bays ?? every,mine,truck.Driver,missed ?? none,road,out bool busy);
                if (owner==null) roads.LeaveBay(mine);
                return (truck,bay,busy);
            }

            var automatic=new object();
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
            Require(retry.bay==near,"Truck circled the post to reach its preferred face");
            // A neighbour can be bound for the far side but still cross the pull-up.
            var outer=far-Vector2.up*7;
            var claim=new object();
            var passing=Dispatch(start-Vector2.up*7,bays:new List<Vector2> { outer },owner:claim);
            Require(passing.bay==outer,"Missing far-side delivery");
            var neighbour=passing.truck.Driver;
            passing.truck.Team.Supply=new SupplyLine(null,null,site,null,false) { Bay=outer };
            roads.Traffic.Add(neighbour);
            var pull=near-Vector2.right*12.9f;
            var approach=near-Vector2.right*BayApproach.Distance;
            var driver=retry.truck.Driver;
            driver.Begin(pull,Vector2.right,true,approach,1);
            bool PullUpBeside(Vector2 next)
            {
                neighbour.Begin(pull-Vector2.up*10,Vector2.right,true,next,1);
                var motor=new WheelSteer();
                return motor.PullUp(roads,driver,pull,Vector2.right,3,approach,near,AxleLayout.Truck,VehicleLibrary.ServiceBrake);
            }
            Require(!PullUpBeside(side) && PullUpBeside(outer),"Turned across traffic or missed the clear pull-up");
            roads.Traffic.Remove(neighbour);
            roads.LeaveBay(claim);
            Require(Dispatch(missed:new List<Vector2> { near }).bay==side,"Truck retried the same failed approach");
            // From close by, the two nearer approaches take turns blocking.
            var tried=new List<Vector2>();
            foreach (var blocked in new[] { near,side })
            {
                var held=Dispatch(near-Vector2.right*24,tried);
                Require(held.bay==blocked,$"Expected approach at {blocked}, got {held.bay}");
                tried.Add(blocked);
            }
            Require(Dispatch(near-Vector2.right*24,tried).bay==far,"Truck cycled back to a failed approach");
            tried.Add(far);
            Require(Dispatch(near-Vector2.right*24,tried).bay!=null,"Truck gave up with every bay open again");
            var shoulder=near+Vector2.up*RoadUser.HalfWidth;
            roads.Scenery(shoulder,.1f,Travel.Wheel,false);
            Require(roads.Cruise(near,near-Vector2.right*BayApproach.Distance) && Dispatch().bay==side,
                "Truck chose a clear centre line with no room for the cab");
            roads.Scenery(shoulder,.1f,Travel.Wheel,true);
            var parked=CheckTerrain.Truck(near-Vector2.right*BayApproach.Distance,map,++crews);
            parked.Driver.Begin(parked.Position,Vector2.right,false,parked.Position,0);
            roads.Traffic.Add(parked.Driver);
            Require(!roads.BayTaken(near,null) && Dispatch().bay==side,"Truck tried to turn through a parked vehicle");
            roads.Traffic.Remove(parked.Driver);
            // A parked truck blocks the diagonal out of the yard but leaves the receiving lane open.
            var pickup=near+new Vector2(-14,16);
            var turn=near-Vector2.right*BayApproach.Distance;
            var cab=pickup+new Vector2(5,-7);
            parked.Driver.Begin(cab,Vector2.up,false,cab,0);
            roads.Traffic.Add(parked.Driver);
            var wide=Dispatch(pickup);
            Require(!roads.ParkedClear(pickup,turn,Travel.Wheel) && roads.ParkedClear(near,turn,Travel.Wheel) &&
                wide.bay==near && road.Count==1 && roads.ParkedClear(pickup,road[0],Travel.Wheel) &&
                roads.ParkedClear(near,road[0],Travel.Wheel),"Truck drove into a parked cab leaving the yard");
            roads.Traffic.Remove(parked.Driver);
            // Both stops stay open. Only the road to the closer one gets worse.
            var cross=near-Vector2.right*16;
            roads.Scenery(cross,3,Travel.Wheel,false);
            Require(Dispatch().bay==side,"Truck took a detour past a clear neighbouring lane");
            roads.Scenery(cross,3,Travel.Wheel,true);
            Require(Dispatch().bay==near,"Truck ignored a reopened direct lane");
            roads.Trench(cross-Vector2.up*2,cross+Vector2.up*2);
            var clear=Dispatch();
            Require(clear.bay==side && road.Count==1 &&
                roads.Cruise(start,road[0],avoidTrench:true),"Truck drove through a new cut despite a clear lane");

            foreach (var bay in every) roads.HoldBay(new object(),bay);
            var waiting=Dispatch();
            Require(waiting.busy && !waiting.bay.HasValue,"Truck claimed an occupied stop");
            clock+=400;
            waiting=Dispatch();
            Require(waiting.bay==side && !waiting.busy,"Truck did not resume at the open bay after the claims expired");
        }

        static void Docks()
        {
            var (game,f,fob,otherPost)=Route(PostRoster.Empty);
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
            var yard=f.Sites[0];
            var truck=game.OwnTruck(fob);
            var line=truck.Supply;
            var used=open;
            Vector2? promised=null;
            int cargo=0;
            // Measure actual wheel travel, independently of the gear flag.
            float backing=0;
            void Step()
            {
                var from=truck.Position;
                game.Tick();
                line=truck.Supply;
                backing=ReverseTravel(backing,from,truck.Position,truck.Leader.Facing);
            }
            for (int t=0;t<360*20 && fob.Ammo==0;t++)
            {
                Step();
                if (line.Stage==SupplyStage.Delivering && line.Bay is Vector2 nextBay && nextBay!=promised)
                {
                    Require(roads.BayTaken(nextBay,null),"Truck rerouted without claiming its new bay");
                    promised=nextBay;
                }
            }
            Require(line.Stage==SupplyStage.Unloading && line.Bay is Vector2 bay && bays.Contains(bay) && Vector2.Distance(truck.Position,bay)<.6f,
                $"truck unloading outside its bay: {truck.Leader.Trip()}");
            Require(backing>2 && Vector2.Dot(truck.Leader.Facing,truck.Position-fob.Position)>0,
                $"base truck entered nose first, reversed {backing:F2} m");
            used=line.Bay.Value;
            Require(used==promised,$"truck unloaded at {used} after claiming {promised}");
            cargo=truck.Reserve+fob.Ammo;
            Require(cargo>0 && game.Wait(()=>truck.Reserve==0,120) && fob.Ammo==cargo,
                $"{fob.Ammo} stores at the FOB from a load of {cargo}, {truck.Leader.Trip()}");
            Require(game.Wait(()=>game.Docked(truck,yard),180),$"truck never came back to load: {truck.Leader.Trip()}");

            // The chosen bay is built over while the truck is away.
            roads.Block(used,3,Travel.Wheel);
            Require(!roads.Free(used,Travel.Wheel) && game.DropPoint(fob,out var next) && next!=used,
                "no fallback drop point for a blocked bay");
            fob.Ammo=0;
            backing=0;
            for (int t=0;t<360*20 && fob.Ammo==0;t++) Step();
            Require(fob.Ammo>0,$"no delivery after the chosen bay was blocked: {truck.Leader.Trip()}");
            Require(backing>2,$"fallback bay entered nose first, reversed {backing:F2} m");
            Require(line.Bay is Vector2 fallback && fallback!=used && bays.Contains(fallback) && roads.Free(fallback,Travel.Wheel) &&
                Vector2.Distance(truck.Position,fallback)<.6f,$"second delivery stopped at {truck.Leader.Trip()}");
            var home2=new List<Vector2>();
            game.Bays(f,yard,home2);
            // Construction covers the pickup nearest the road home.
            var pickup=home2.OrderBy(at=>(at-fob.Position).sqrMagnitude).First();
            roads.Block(pickup,4,Travel.Wheel);
            Require(game.Wait(()=>truck.Reserve==0,120) && game.Wait(()=>game.Docked(truck,yard),180) && !roads.Free(pickup,Travel.Wheel) && roads.Free(truck.Position,Travel.Wheel),
                $"truck could not return after construction covered {pickup}: {truck.Leader.Trip()}");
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
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var home=game.Company.Sites[0];
            var (team,truck)=game.Stage(1,Role.Hauler,home.Position+Vector2.right*25);
            var (recipient,target)=game.Stage(1,Role.Line,home.Position+Vector2.right*80);
            Require(game.AssignSupply(truck,home,target:target)==null,"could not start supply");
            game.Distribute(game.Company);
            Require(StandingBy(game.SupplyFor(truck),target) && !team.Leader.TravelPending,"truck left for a stocked team");
            EmptyGroup(game,recipient);
            Require(game.AdvanceUntil(300,()=>team.Leader.Walking),"supply truck never left");
            var driver=team.Leader;
            if (blocked) RoadChecks.BlockTrip(game,driver);
            game.Stop(truck);
            var stopped=driver.Position;
            AdvanceWhileOpen(game,blocked?30:6);
            if (blocked) Require(!driver.Stalled && driver.Position==stopped,"held truck restarted a blocked trip");
            Require(game.SupplyFor(truck)==null && !driver.Walking && !truck.Pending && truck.Holding && team.Holding,
                "hold left a route attached or the truck moving");
            Require(!game.AvailableTruck(truck) && game.AvailableTruck(truck,selected:true),
                "held truck was offered automatically or unavailable for explicit assignment");
            Require(game.AssignSupply(truck,home,target:target)==null,"held truck refused reassignment");
            Require(game.AdvanceUntil(300,()=>team.Leader.Walking && !truck.Pending) && game.SupplyFor(truck)!=null &&
                !truck.Holding && !team.Holding,"new supply route kept hold");
            game.CancelSupply(truck);
            AdvanceWhileOpen(game,6);
            Require(game.AvailableTruck(truck) && !team.Leader.Walking && !team.Holding,
                "detaching a moving truck imposed a permanent Hold");
        }

        static void HauledDelivery()
        {
            var (game,f,_,post)=Route(PostRoster.Empty,beyondFob:true);
            var roads=game.Map.Routes;
            // Approach from the opposite side of the outpost to the home yard.
            var outward=Vector2.right*Mathf.Sign(post.Position.x-f.Yard.x);
            var park=post.Position+outward*36;
            var bays=new List<Vector2>();
            game.Bays(f,post,bays);
            // The middle bay of the side the truck comes from.
            var open=bays.OrderBy(bay=>(bay-park).sqrMagnitude).First();
            Require(roads.Cruise(park,open,avoidTrench:true),$"Blocked outpost approach from {park} to {open}");
            var (carrier,truck)=game.Stage(1,Role.Hauler,park);
            carrier.Leader.Facing=-outward;
            carrier.Reserve=carrier.Capacity;
            foreach (var bay in bays)
                Require(!roads.InTrench(bay) && (bay-post.Host.Door).sqrMagnitude>=25,"outpost bay in the trench or across the door");
            Require(game.AssignSupply(truck,f.Sites[0],post)==null,"supply order refused");
            var line=game.SupplyFor(truck);
            Require(game.AdvanceUntil(400,()=>line.Bay!=null) && line.Bay==open && roads.BayTaken(line.Bay.Value,null),
                $"truck missed the open face of the outpost from {park}: {line.Bay} / {line.Status}");
            var chosen=line.Bay.Value;

            game.SetPriority(post,Urgency.Paused);
            AdvanceWhileOpen(game,6);
            Require(line.Stage==SupplyStage.Waiting && line.Why==$"Road paused to {post.Name}" &&
                !carrier.Leader.Walking && line.Bay==null && carrier.Reserve==carrier.Capacity && post.Ammo==0,
                "paused truck kept driving or handed over stores");
            game.SetPriority(post,Urgency.Normal);
            Require(game.AdvanceUntil(400,()=>line.Bay!=null) && line.Bay==chosen && line.Balked.Count==0,
                "a pause by order was counted against the chosen bay");
            // A driver who actually stopped short for five seconds should retry at a different bay.
            game.SetPriority(post,Urgency.Paused);
            AdvanceWhileOpen(game,2);
            game.SetPriority(post,Urgency.Normal);
            line.BayAt=game.Ticks-100;
            line.Bay=chosen;
            line.RetryAt=game.Ticks;
            Require(game.AdvanceUntil(400,()=>line.Bay!=null && line.Bay!=chosen) && line.Balked.Contains(chosen) &&
                line.Bay is Vector2 second && second!=chosen && bays.Contains(second),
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
                line.Bay is Vector2 deliveredAt && Vector2.Distance(carrier.Position,deliveredAt)<=BayApproach.Reach &&
                (carrier.Position-post.Position).sqrMagnitude<=reach*reach,
                $"delivered {line.Delivered} of {carrier.Capacity-carrier.Reserve} unloaded, {line.Status} at {carrier.Position}");
        }

        // A truck fills up beside the yard, then loads and unloads on a supply order. Each takes what the law says.
        static void TruckLoad()
        {
            var (game,f,fob,post)=Route(PostRoster.Empty);
            // A low outpost would take the truck away by itself (PostLoad).
            post.Ammo=post.Reported=post.Goal;
            var truck=game.Groups[2];
            var driver=game.Sections(1)[truck.Id];
            void Time(string what,int stores)
            {
                int start=driver.Reserve, step=stores>start ? 1 : -1, first=0;
                for (int t=0;t<240*Production.TicksPerSecond && driver.Reserve!=stores;t++)
                {
                    game.Tick();
                    if (first==0 && driver.Reserve!=start) first=game.Ticks;
                }
                float took=(game.Ticks-first+10)*Skirmish.Step, law=Laws.LoadSeconds*Mathf.Abs(stores-start)/driver.Capacity;
                Require(driver.Reserve==stores && Mathf.Abs(took-law)<=.5f,
                    $"{what} {(driver.Reserve-start)*step} of {(stores-start)*step} stores took {took:F2} s, the law says {law:F2}");
            }
            f.Sites[0].Ammo=DeliverySchedule.YardRounds;
            driver.Reserve=0;
            Time("filling up",driver.Capacity);
            driver.Reserve=0;
            fob.Ammo=0;
            Require(game.AssignSupply(truck,f.Sites[0],fob)==null,"supply order refused");
            int load=Mathf.Min(driver.Capacity,fob.Goal);
            Time("loading",load);
            Time("unloading",0);
        }

        // A fresh battle with a forward base and an outpost on its supply line, and if asked the means to man it.
        static (Skirmish game,Force f,Site fob,Site post) Route(PostRoster? watch=null,bool beyondFob=false,
            bool funded=false)
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var (fob,post)=Network(game,f,watch ?? PostRoster.Infantry,beyondFob);
            if (funded) (f.Supplies,f.Personnel)=(600,30);
            return (game,f,fob,post);
        }

        // New outposts call a nearby idle squad once. Redirect it when the scenario needs an empty post.
        static void LeaveUnstaffed(Skirmish game,Site post)
        {
            foreach (var group in game.Desk(post.Side).Units)
                if (group.Target==post.Host.Id) game.Stop(group);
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
            if (watch.Slots==0) LeaveUnstaffed(game,post);
            Require(post.Parent!=null && fob.Parent==f.Sites[0],"sites not linked to the main FOB");
            if (beyondFob) Require(post.Parent==fob,$"Post at {post.Position} linked to {post.Parent.Position} instead of FOB at {fob.Position}");
            return (fob,post);
        }

        // Every loading place a truck is sent to at a headquarters or a forward base takes the whole truck, tail first.
        static void HomeExits()
        {
            var road=new List<Vector2>();
            foreach (var map in new[]{ District.Foundry,District.RedSalt,District.Fallujah })
            {
                var game=new Skirmish(Vale.Load(map),new MatchRules(BattleMode.Conquest,versus:true,teamCount:4));
                var routes=game.Map.Routes;
                foreach (var force in game.Armies)
                {
                    var home=force.Sites[0];
                    var gate=force.Yard+force.Inbound.Direction*26;
                    string where=$"{map} at {home.Position}";
                    Require(routes.NearestReachable(gate,gate,Travel.Wheel,out var from,20),$"no approach to {where}");
                    var squad=new Production(force,home){ Role=Role.Line };
                    for (int i=0;i<squad.Stats.Members;i++)
                        Require(routes.Plan(squad.Start(i),from,Travel.Foot,road),$"blocked infantry exit {i} at {where}");
                    CheckBays(game,force,home,from,road,map);
                }
            }
        }

        static void CheckBays(Skirmish game,Force f,Site site,Vector2 from,List<Vector2> road,District map)
        {
            var truck=Routes.WreckSize(Role.Hauler);
            var bays=new List<Vector2>();
            game.Bays(f,site,bays);
            int open=0;
            foreach (var bay in bays)
            {
                if (!BayApproach.Route(game.Map.Routes,from,site,bay,road,VehicleLibrary.For(Profile.Roster[(int)Role.Hauler],f.Faction))) continue;
                ++open;
                Require(!game.Map.Routes.Hits(bay,(road[road.Count-2]-bay).normalized,truck),$"a truck is sent into something solid at {bay}, {site.Name}, {map}");
            }
            Require(open>=2,$"{open} loading places at {site.Name}, {map}");
        }

        static void BaysFit()
        {
            // A delivery shares the right lane until the reserved turn, then backs straight in.
            var layout=CheckTerrain.Flat();
            var mask=new byte[FieldSize.Standard.Width*FieldSize.Standard.Height/8];
            for (int y=47;y<53;y++)
            for (int x=100;x<220;x++)
            {
                int cell=y*FieldSize.Standard.Width+x;
                mask[cell>>3]|=(byte)(1<<(cell&7));
            }
            layout.roads=Convert.ToBase64String(mask);
            var field=new Battlefield(layout);
            field.Routes.Block(new Vector2(190,48),2,Travel.Wheel);
            var driver=CheckTerrain.Truck(new Vector2(110,50),field);
            var pad=new Vector2(210,50);
            var depot=new Site { Type=Works.Outpost, Position=pad+Vector2.right*10 };
            driver.Team.Supply=new SupplyLine(null,null,depot,null,false) { Bay=pad };
            var road=new List<Vector2>();
            Require(BayApproach.Route(field.Routes,driver.Position,depot,pad,road,driver.Team.Vehicle) && road.Count>2,
                "missing approach to the outpost");
            Require(driver.Accept(field,pad,1),"delivery refused a clear road");
            var path=driver.Way.path;
            Require(path.Count>2 && path[^1]==pad && path[^2]==road[^2] && path[^3]==road[^3],"lane fitting moved the bay approach");
            Require(path.Any(p=>p.x<170 && p.y<pad.y-Routes.WreckSize(driver.Team).y),"delivery left the right lane");

            foreach (var map in new[]{ District.Foundry,District.RedSalt })
            {
                var game=new Skirmish(Vale.Load(map));
                foreach (var f in new[]{ game.Company,game.Rival })
                {
                    var bases=new[]{ f.Sites[0],game.Prebuild(f,Works.ForwardBase) };
                    var gate=f.Yard+new Vector2(f.Side*50,8);
                    Require(game.Map.Routes.NearestReachable(gate,gate,Travel.Wheel,out var from,12),$"no road to {f.Sites[0].Name}, {map}");
                    foreach (var site in bases) CheckBays(game,f,site,from,road,map);
                }
            }
        }

        // With zero input, a new FOB and an outpost hold stores within six
        // minutes, and the resident force's FOB is supplied by the same rules.
        static void Automatic()
        {
            var (game,_,fob,post)=Route(PostRoster.Empty);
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
                if (t%200==0 && fob.Truck!=null) trace+=$" [{t/20}s {fob.Truck.Leader.Trip()} hq {game.Sites[0].Ammo}]";
            }
            Require(fob.Ammo>0,$"FOB never stocked at {fob.Position}:{trace}");
            Require(post.Ammo>0,$"outpost at {post.Position} (parent {post.Parent?.Name}) never stocked: FOB {fob.Ammo}, HQ heard {fob.Reported}:{trace}");
            Require(rival.Ammo>0,$"resident FOB never stocked: {rival.Truck?.Leader.Trip()}");
            Require(post.Reported>0 || fob.Reported>0,"headquarters never heard of a delivery");
            Debug.Log($"Automatic supply at tick {game.Ticks}: {progress.FreightSummary}");
            Require(progress.BothSidesHauled,$"missed a working supply route: {progress.BattleFreight}");
            progress.Require();
        }

        static void OccupiedTruck(bool danger)
        {
            var map=CheckTerrain.Flat();
            var game=map.Encounter();
            var park=new Vector2(25.5f,157.5f);
            var (driver,truck)=game.Stage(1,Role.Hauler,park);
            var (passengers,squad)=game.Stage(1,Role.Line,park-Vector2.up*18);
            Require(game.Board(squad,truck)==null && !game.CanHaul(truck),"Dispatch interrupted boarding");
            game.AdvanceUntil(600,()=>squad.Riding==truck);
            var (team,target)=game.Stage(1,Role.Line,park+Vector2.right*38);
            --team.Reserve;
            AwaitStock(game,target,target.ReportedSupply.capacity-1);
            Require(squad.Riding==truck && !game.AvailableTruck(truck) && game.AvailableTruck(truck,selected:true) &&
                game.AssignSupply(truck,game.Company.Sites[0],target:target)==null,
                "Boarded troops blocked a freight order");

            var line=driver.Supply;
            int issued=truck.Issued;
            var (pickup,second)=game.Stage(1,Role.Line,park+Vector2.up*18);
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
                Require(game.AdvanceUntil(15*Production.TicksPerSecond,()=>second.Boarding==null &&
                    Vector2.Distance(driver.Position,start)>=2) && game.SeatsReserved(truck)==0 && pickup.Riding==null &&
                    passengers.Riding==driver && driver.Supply==line && Vector2.Distance(driver.Position,start)>=2,
                    "Retreat stranded a reservation, lost the route or changed the passengers");
                return;
            }
            Require(game.Wait(()=>team.Reserve>=team.Capacity,90) && team.Reserve==team.Capacity && driver.Supply==line &&
                line.Delivered==1 && squad.Riding==truck && second.Riding==truck && passengers.Leader.Position==driver.Position &&
                pickup.Leader.Position==driver.Position,"A supply trip lost its passengers or cargo");
        }

        static void ConvoyOrders()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            f.Supplies=5000;
            f.Personnel=100;
            int first=game.Own.FleetPrice;
            Require(game.Enqueue(Role.Hauler,true)==null && game.Own.FleetPrice>first &&
                game.Enqueue(Role.Hauler,true)==null,"Could not queue priced convoy upgrades");
            game.CancelProduction(0);
            Require(f.Queue[0].Cost==first && f.Supplies==5000-first && f.Personnel==100-Production.ConvoyStaff,
                "Cancelling the earlier upgrade stranded its premium");
            for (int i=0;i<20;i++)
                Require(game.Enqueue(Role.Hauler,true)==null && game.Enqueue(Role.Hauler)==null,"An order was refused");
            Require(f.Queue.Exists(order=>!order.Paid) && f.Supplies>=0 && f.Personnel>=0,"Orders beyond the stock were charged");
            while (f.Queue.Count>0) game.CancelProduction(0);
            Require(f.Supplies==5000 && f.Personnel==100 && f.Reserved==0,"Refund changed the reserve");
            var schedule=new DeliverySchedule(f.Yard) { Fleet=12 };
            Require(schedule.Interval==schedule.IntervalFor(100) &&
                schedule.Interval*Production.TicksPerSecond>2*DeliverySchedule.TravelTicks+DeliverySchedule.UnloadTicks,"Two convoy trucks share the lane");
            for (int i=0;i<(DeliverySchedule.First+2*schedule.Interval)*Production.TicksPerSecond;i++) schedule.Advance();
            Require(schedule.Deliveries==3 && schedule.Truck==3,"The shortest cycle reused a returning cab");
        }

        // Every upgrade on offer has to earn its price back within a normal match.
        // A packed truck keeps its load through an upgrade and a lost headquarters.
        static void ConvoyLoads()
        {
            const int longest=12*60;
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.TownControl));
            game.StageEncounter(0);
            var f=game.Company;
            var road=f.Inbound;
            f.Personnel=0; // Compare fleets with the same full draft on each truck.
            float opening=0;
            for (int fleet=1;fleet<8;fleet++)
            {
                road.Fleet=fleet;
                int price=f.FleetPrice;
                float before=(float)f.NextSupplies/road.Interval;
                road.Fleet=fleet+1;
                float payback=price/((float)f.NextSupplies/road.Interval-before);
                Require(payback<=longest,$"Convoy truck {fleet+1} costs {price} and takes {payback:F0}s to repay");
                if (fleet==1) opening=payback;
                Require(payback>=opening,$"Convoy truck {fleet+1} repays in {payback:F0}s, sooner than the first upgrade at {opening:F0}s");
            }

            road.Fleet=4;
            Require(game.Wait(()=>road.Deliveries!=0 && road.Visible && road.Loaded,
                DeliverySchedule.First+DeliverySchedule.Period) && road.Deliveries==1,
                "Second convoy never left the yard");
            int trips=road.Deliveries, packed=f.NextSupplies;
            float cash=f.Supplies;
            road.Fleet=5;
            Require(f.NextSupplies==packed,"An upgrade repacked a truck on the road");
            f.Sites[0].Lost=true;
            game.AdvanceTicks(30*Production.TicksPerSecond);
            Require(road.Deliveries==trips && f.Supplies==cash && f.NextSupplies==packed,
                $"Lost headquarters received {f.Supplies-cash} supplies or changed the load to {f.NextSupplies}");
            f.Sites[0].Lost=false;
            // Loads brought back can fill the yard above its norm.
            int rounds=f.Sites[0].Ammo=DeliverySchedule.YardRounds+120, shown=f.NextAmmo;
            Require(game.Wait(()=>road.Deliveries!=trips,DeliverySchedule.Period) && road.Deliveries==trips+1 &&
                f.Supplies==cash+packed,$"Recovered headquarters received {f.Supplies-cash} of {packed} supplies");
            Require(shown>=0 && f.Sites[0].Ammo==rounds+shown,
                $"A delivery to a full yard showed {shown} rounds and brought {f.Sites[0].Ammo-rounds}");
            f.Personnel=0;
            int larger=f.NextSupplies;
            Require(larger>packed,$"The fifth truck loaded {larger} after {packed}");
            f.Supplies=5000;
            f.Personnel=Production.ConvoyStaff;
            Require(game.Enqueue(Role.Hauler,true)==null,"No sixth truck");
            game.CancelProduction(f.Queue.Count-1);
            f.Personnel=0;
            Require(f.Supplies==5000 && road.Fleet==5 && f.NextSupplies==larger,"A cancelled upgrade changed the load or kept supplies");
        }

        static void RelaySupply()
        {
            var map=CheckTerrain.Flat();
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
            game.Wait(()=>far.Ammo!=0,240);
            int accounted=near.Ammo+far.Ammo+forward.Ammo;
            foreach (var site in f.Sites) accounted+=site.Truck?.Reserve ?? 0;
            Require(f.SupplyRoot==forward && forward.Parent==null && far.Ammo>0 &&
                accounted==stock && f.Inbound.Deliveries==0 && f.Supplies==600,
                "Lost yard froze relays or minted stock or income");
            home.Capture=0;
            home.Lost=false;
            AdvanceWhileOpen(game,1);
            Require(f.SupplyRoot==home && forward.Parent==home,"Recapture did not restore the yard");
        }

        static void BaseTruckOrder()
        {
            var map=CheckTerrain.Flat();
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
            Require(!BattleOrder.AddSupplyTruck(f.Sites[0]).Apply(game).Ok &&
                f.Queue.Count==0 && f.Supplies==500 && f.Personnel==8,"Invalid supply order spent resources");
            Require(game.CheckRecruit(f,Role.Hauler,false,site,out _) is { Success:true, Warning:not null },
                "A paused road refused a truck, or didn't say the truck waits");
            game.SetPriority(site,Urgency.Normal);
            Require(order.Apply(game).Ok,"Could not order after reopening the road");
            site.Lost=true;
            game.Tick();
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==500 && f.Personnel==8,"Lost destination kept the truck order");
            site.Lost=false;
            AdvanceWhileOpen(game,1);
            int next=game.Groups.Count;
            Require(game.SetRally(f.Yard+Vector2.up*70) && order.Apply(game).Ok,"Could not order after recapture");
            Require(game.Wait(()=>game.Groups.Count!=next,30) && game.Groups.Count==next+1 && f.Reserved==0 && game.HasRally,
                "Truck failed to deploy or cleared the rally point");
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
                Require(game.Wait(()=>site.Ammo>=site.Goal,90) && site.Ammo==site.Goal && line.Delivered==refill*site.Goal &&
                    game.SupplyFor(truck)==line,
                    $"FOB refill {refill} stopped at {site.Ammo}, truck {team.Position} / {line.Status}");
                AdvanceWhileOpen(game,1);
                Require(line.Wait==SupplyWait.Stocked,"Truck did not wait at the stocked FOB");
            }
            game.CancelSupply(truck);
            Require(game.SupplyFor(truck)==null,"Detached truck kept its automatic assignment");
            Require(site.Linked && game.Enqueue(Role.Line,post:site)==null && f.Queue[^1].Source==site &&
                f.Queue[^1].Destination==null,"Linked FOB could not muster infantry directly");
        }

        static void PartialLoad()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No room for a forward base");
            var home=game.Sites[0];
            fob.Target=0;
            var own=game.OwnTruck(fob);
            float opening=game.Supplies;
            void Tick()
            {
                int trips=game.Inbound.Deliveries, supplies=game.Company.NextSupplies;
                game.Tick();
                if (game.Inbound.Deliveries>trips) opening+=supplies;
            }
            float FreightIncome() => game.Supplies-opening;
            string trace="";
            void TraceTrip() => trace+=$" [{game.Seconds:F0}s {own.Leader.Trip()}]";
            bool Parked() => own.Supply.Stage==SupplyStage.Waiting && game.Docked(own,home);
            for (int t=0;t<DeliverySchedule.First*Production.TicksPerSecond && own.Supply.Stage!=SupplyStage.Delivering;t++) Tick();
            Require(own.Supply.Stage==SupplyStage.Delivering && own.Reserve==0,"No empty opening trip");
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
            Require(fob.Opened && fob.Linked && Parked() && FreightIncome()==0,
                $"Empty trip to {fob.Position} ended linked {fob.Linked}, parked {Parked()}, income {FreightIncome()}:{trace}");
            fob.Target=29;
            for (int t=0;t<10*Production.TicksPerSecond;t++) Tick();
            Require(Parked() && own.Reserve==0 && fob.Ammo==0,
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
                bool transferring=stop.Active;
                stop.Serve(new Motion(own.Leader,0,game.Ticks,forView:true,friendly:true),own,game.Ticks);
                if (!stop.Active) continue;
                Require(stop.Pose.Single && stop.Pose.BackAcross==0,"half load created an extra skid");
                if (transferring && FieldView.FreightPose.Landed(before.FrontAcross,stop.Pose.FrontAcross)) ++landings;
                received|=stop.Received && stop.Pose.Weight==0;
            }
            Require(deliveredAt>0,$"Half load never reached the FOB at {fob.Position}:{trace}");
            Require(heard,$"Half load delivered at {deliveredAt}, headquarters has {fob.Reported} from {fob.ReportedAt} at {game.Ticks}");
            Require(landings==2 && received,$"single skid landed {landings} times, received {received}");
            Require(fob.Ammo==fob.Target && own.Reserve==0 && FreightIncome()==Skirmish.Shipment/2,
                $"Half load earned {FreightIncome()} supplies, stock {fob.Ammo}, truck {own.Leader.Trip()}:{trace}");

            // Simulate a second delivery filling the store before the truck
            // gets there. The surplus stays aboard for the next trip.
            fob.Target+=Skirmish.Load;
            game.AdvanceUntil(1200,()=>own.Supply.Stage==SupplyStage.Delivering);
            int sent=own.Reserve;
            Require(sent>12 && own.Supply.Stage==SupplyStage.Delivering,"no truck for the concurrent delivery");
            fob.Ammo=fob.Goal-12;
            Require(game.AdvanceUntil(2400,()=>fob.Ammo==fob.Goal) && own.Reserve==sent-12,
                $"overlapping delivery left {fob.Ammo}/{fob.Goal}, returning {own.Reserve} of {sent}");
            Require(game.AdvanceUntil(2400,Parked) && own.Reserve==sent-12 && fob.Ammo==fob.Goal,$"excess stores vanished on the way back: {own.Leader.Trip()}");
            fob.Ammo-=sent-12;
            Require(game.AdvanceUntil(2400,()=>fob.Ammo==fob.Goal) && own.Reserve==0,$"excess stores never went out again: {own.Leader.Trip()}");

            // The field truck covers the first base, so only one half load should
            // leave the yard, even as both roads open.
            var pair=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var first=pair.Prebuild(Works.ForwardBase);
            Require(first!=null,"No room for the first freight road");
            var (second,post)=Network(pair,pair.Company,PostRoster.Empty);
            post.Target=0;
            var yard=pair.Sites[0];
            yard.Ammo=2*Skirmish.Load;
            int landed=pair.Inbound.Deliveries;
            int Yard() => yard.Ammo-(pair.Inbound.Deliveries-landed)*DeliverySchedule.Rounds;
            int Carried(Site to=null) => new[] { first,second }.Sum(site=>site.Truck is { } t && (to==null || t.Supply?.Destination==to) ? t.Reserve : 0);
            first.Target=Skirmish.Load;
            second.Target=Skirmish.Load/2;
            var truck=pair.Groups[2];
            Require(pair.AssignSupply(truck,yard,first)==null && pair.SupplyFor(truck) is { Loading:false },"No loaded field truck");
            pair.SetPriority(first,Urgency.Normal);
            Require(pair.Wait(()=>Carried(second)==second.Target,120) && Carried()==second.Target &&
                Yard()==2*Skirmish.Load-second.Target,
                $"Dispatch ignored a field load or took the half load twice: {Carried()} aboard, {Yard()} left");
            // The field truck leaves the job. One load goes to the first base, whoever brings it.
            pair.CancelSupply(truck);
            pair.SetPriority(second,Urgency.Paused);
            int resting=second.Ammo;
            for (int t=0;t<240*Production.TicksPerSecond && first.Ammo<first.Goal;t++)
            {
                pair.Tick();
                Require(first.Ammo+Carried(first)<=first.Goal+Skirmish.Load/2 && Yard()+Carried()+first.Ammo+second.Ammo==2*Skirmish.Load,
                    $"Two loads for one base or lost stores: {first.Ammo} there, {Carried(first)} coming, {Yard()} left");
            }
            Require(first.Ammo==first.Goal && second.Ammo==resting,
                $"The released load never reached the first base or the paused road moved: {first.Truck?.Leader.Trip()} / {second.Truck?.Leader.Trip()}");

            Require(pair.CanSupplyTo(pair.Sites.IndexOf(second)) && !pair.CanSupplyTo(new Site { Type=Works.ForwardBase }),
                "A paused supply stop disappeared or an unregistered base accepted a delivery");

            // Switch a partial load during a contact wait. The bases' own trucks sit this one out.
            void Bench(Site site)
            {
                if (site.Truck!=null) site.Truck.Safe=true;
                site.Truck=null;
                site.TruckDue=int.MaxValue;
            }
            Bench(first);
            Bench(second);
            first.Ammo=second.Ammo=0;
            yard.Ammo=2*Skirmish.Load;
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
            // Both partial loads cover the demand together. Neither driver waits for the other or takes more.
            // The first driver will reserve his turn into the second base on this same tick.
            Require(pair.LoadingBay(pair.Company,yard,yard.Position+(yard.Position-second.Position),out var spareBay,out var facing),
                "No loading bay away from the first driver's turn");
            var spare=pair.StageCheck(1,Role.Hauler,spareBay);
            spare.Leader.PreviousFacing=spare.Leader.Facing=facing;
            spare.Reserve=carrier.Reserve;
            Require(pair.AssignSupply(pair.Groups[spare.Id],yard,second)==null,"Could not assign the second partial load");
            pair.Distribute(pair.Company);
            Require(carrier.Supply.Wait!=SupplyWait.Inbound && !carrier.Supply.Loading && !spare.Supply.Loading &&
                carrier.Reserve==Skirmish.Load/2 && spare.Reserve==carrier.Reserve,
                $"Drivers waited on each other's cargo or took extra stores: {carrier.Leader.Trip()} / {spare.Leader.Trip()}, {carrier.Supply.Why} / {spare.Supply.Why}");

            // Redirect the peer on the same tick. The runner covers half the post's remaining shortfall.
            int carried=Skirmish.RunnerLoad/2;
            post.Target=spare.Reserve+2*carried;
            post.Runners.carry=carried;
            Require(pair.AssignSupply(pair.Groups[spare.Id],yard,post)==null,"Could not redirect the second driver");
            int shelf=yard.Ammo;
            float needed=Laws.LoadSeconds*carried/spare.Capacity;
            for (float t=0;t==0 || t<needed && spare.Supply.Loading;t+=10*Skirmish.Step) pair.Distribute(pair.Company);
            Require(!carrier.Supply.Loading && !spare.Supply.Loading && shelf-yard.Ammo==carried &&
                spare.Reserve+post.RunnerCarry==post.Target,
                "The old stop kept its driver or the new stop ignored the runner's cargo");
            post.Runners=default;
            post.Target=0;
            pair.CancelSupply(pair.Groups[spare.Id]);
            pair.CancelSupply(truck);
            pair.SetPriority(second,Urgency.Paused);

            // A loaded truck keeps its trip on loss and recapture. Relief must not double-book it.
            first.TruckDue=0;
            yard.Ammo=DeliverySchedule.YardRounds;
            var hauler=pair.OwnTruck(first);
            Require(pair.Wait(()=>hauler.Supply.Stage==SupplyStage.Delivering && !carrier.AwaitingOrder(truck),120) && hauler.Reserve==first.Target,
                $"No loaded road to interrupt: {hauler.Leader.Trip()}, {hauler.Supply.Why}, {yard.Ammo} at the yard");
            // The relief has heard his last order and stands where he would load.
            Require(pair.DropPoint(second,out bay),"No pickup for the relief");
            carrier.Leader.Position=carrier.Leader.Previous=carrier.Leader.Goal=bay;
            carrier.Reserve=0;
            yard.Lost=true;
            Require(pair.AssignSupply(truck,second,first)==null,"Could not assign relief from a surviving base");
            // He hears that he waits here before he looks at what is due.
            carrier.Leader.Accept(pair.Map,bay,carrier.LastOrder);
            Require(pair.Wait(()=>!carrier.AwaitingOrder(truck),10),"The relief never heard his order");
            pair.Distribute(pair.Company);
            Require(pair.SupplyFor(truck).Wait==SupplyWait.Inbound && pair.SupplyNetwork.Pending(first)==first.Target,
                $"Losing the yard discarded an inbound load: relief {pair.SupplyFor(truck).Wait}, {pair.SupplyNetwork.Pending(first)} of {first.Target} pending, {hauler.Leader.Trip()}, {hauler.Supply.Why}");
            yard.Lost=false;
            pair.Distribute(pair.Company);
            Require(pair.SupplyFor(truck).Wait==SupplyWait.Inbound && pair.SupplyNetwork.Pending(first)==first.Target && hauler.Reserve==first.Target,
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
            AdvanceWhileOpen(pair,1);
            pair.Company.Supplies=pair.Company.UnitCost(Role.Line);
            pair.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            Require(!post.Lost && pair.Sites[stopIndex]==post && pair.CanSupplyTo(stopIndex) &&
                pair.Enqueue(Role.Line,post:post)==null && pair.Company.Queue[^1].Source==source,
                "Recaptured post could not request a crew from its supply base immediately");
        }

        static void LostPickup()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var yard=f.Sites[0];
            var pickup=game.Prebuild(Works.ForwardBase);
            Require(pickup!=null,"No forward pickup");
            // Park the FOB's truck before opening a single-load road for the depot's truck.
            pickup.Ammo=pickup.Reported=pickup.Goal;
            game.SetPriority(pickup,Urgency.Paused);
            AdvanceWhileOpen(game,DeliverySchedule.First);
            int edgeLoad=yard.Ammo;
            Require(pickup.Truck!=null && f.Inbound.Deliveries==1 && edgeLoad>0,"Expected a parked FOB truck and one yard delivery");
            var beyond=pickup.Position+(pickup.Position-yard.Position).normalized*36;
            var at=game.FindSite(f,Works.Depot,beyond,0,14);
            Require(at.HasValue,"No room for a depot beyond the pickup");
            var job=new Assignment { Type=Works.Depot, Side=f.Side, Start=at.Value, End=at.Value };
            game.Map.ClearGrowth(job,game.Ticks);
            game.Complete(job);
            var depot=f.Sites[f.Sites.Count-1];
            depot.Target=Skirmish.Load;
            var truck=game.OwnTruck(depot);
            Require(game.Wait(()=>truck.Reserve==depot.Target,180) && truck.Supply.Source==pickup && truck.Supply.Destination==depot &&
                depot.Ammo==0 && pickup.Truck.Reserve==0,$"No loaded depot trip from the forward pickup: {truck.Leader.Trip()}");
            int load=truck.Reserve;
            game.SetPriority(depot,Urgency.Paused);

            // The pickup falls while the truck waits there with its load.
            // Withdraw the nearby opening squads so they cannot retake it during the drive.
            foreach (var section in game.Sections(f.Side))
                if (section.Stats.Human) section.Safe=true;
            // Its own truck would fill up at the yard once it has no base left.
            pickup.Truck.Safe=true;
            pickup.Capture=1;
            pickup.Lost=true;
            // Edge deliveries continue independently during the drive back.
            int stock=pickup.Ammo, before=yard.Ammo, landed=f.Inbound.Deliveries;
            int ExpectedYard() => before+(f.Inbound.Deliveries-landed)*edgeLoad;
            for (int i=0;i<2400 && !game.Docked(truck,yard);i++)
            {
                var driver=truck.Supply.Truck;
                int sent=driver.Issued;
                bool pending=truck.AwaitingOrder(driver);
                game.Tick();
                Require(!pending || truck.LastReceived==sent || driver.Issued==sent,
                    "A return order overtook the driver on the radio");
                Require(truck.Reserve==load,"Stores left the truck before it reached the yard");
                Require(yard.Ammo==ExpectedYard(),"Yard stock changed independently of scheduled arrivals during the return");
                Require(pickup.Ammo==stock && depot.Ammo==0,"The lost pickup or paused depot received stores during the return");
            }
            Require(game.Docked(truck,yard),$"Lost pickup return ended {truck.Leader.Trip()}");
            game.SetPriority(depot,Urgency.Normal);
            Require(game.Wait(()=>depot.Ammo==load,180) && pickup.Lost && truck.Supply.Source==yard && truck.Reserve==0 && pickup.Ammo==stock,
                $"The load kept from the lost pickup never reached the depot: {truck.Leader.Trip()}, {depot.Ammo} delivered");
        }

        // A paused road gets no trucks; resuming it brings stores.
        static void Paused()
        {
            var (game,_,fob,post)=Route(PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            AdvanceWhileOpen(game,240);
            Require(post.Priority==Urgency.Paused && post.Ammo==0,$"paused road still delivered {post.Ammo}");
            Require(fob.Ammo>0,"the FOB starved while the outpost road was paused");
            game.SetPriority(post,Urgency.Normal);
            Require(game.Wait(()=>post.Ammo>0,300) && post.Priority==Urgency.Normal,
                $"resumed road never delivered: {fob.Truck?.Leader.Trip()}");
        }

        static void SwitchRoadAtPickup()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var yard=game.Company.Sites[0];
            yard.Ammo=720;
            var (fob,post)=Network(game,game.Company,PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            var truck=game.OwnTruck(fob);
            Require(game.Wait(()=>fob.Ammo>0 && truck.Supply.Loading && truck.Reserve>0,180) && truck.Supply.Destination==fob,
                $"no second load at the yard: {truck.Leader.Trip()}");
            int first=fob.Ammo, load=truck.Reserve;
            game.SetPriority(fob,Urgency.Paused);
            game.SetPriority(post,Urgency.Normal);
            Require(game.Wait(()=>post.Ammo>0,180) && fob.Ammo<=first && post.Ammo+truck.Reserve>=load,
                $"road pause ignored at pickup or lost stores: {truck.Leader.Trip()}");
            post.Ammo=post.Reported=0;
            fob.Ammo=fob.Reported=fob.Goal;
            post.ReportedAt=fob.ReportedAt=game.Ticks;
            // A pause also holds a truck already on the road, and its load goes where the road is open.
            Require(game.Wait(()=>truck.Supply.Stage==SupplyStage.Delivering && truck.Reserve>0 && !game.Docked(truck,yard),240),
                $"no truck on the road: {truck.Leader.Trip()}, {yard.Ammo}/{fob.Ammo}/{post.Ammo} of {fob.Goal}/{post.Goal}, {truck.Supply.Why} for {truck.Supply.Destination.Name}, {post.Name} from {post.Parent?.Name} heard {post.Reported}, {post.Priority}, pending {game.SupplyNetwork.Pending(post)}, won {game.Winner}");
            var bound=truck.Supply.Destination;
            var other=bound==post ? fob : post;
            int there=bound.Ammo, elsewhere=other.Ammo=0;
            load=truck.Reserve;
            game.SetPriority(bound,Urgency.Paused);
            game.SetPriority(other,Urgency.Normal);
            Require(game.Wait(()=>other.Ammo>elsewhere,240) && bound.Ammo<=there && other.Ammo+truck.Reserve>=load,
                $"a paused road got its load or the other never did: {truck.Leader.Trip()}");
        }

        // An outpost whose radio is cut reports only by runner.
        static void Runner()
        {
            var (game,_,_,post)=Route();
            post.Target=0; // Only the radio courier should leave this post.
            game.Company.Supplies=game.Company.UnitCost(Role.Line);
            game.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            AdvanceWhileOpen(game,6);
            Require(game.Company.Queue.Count==1,"no automatic order to supersede");
            var training=game.Company.Queue[0];
            Require(game.AdvanceUntil(training.DurationTicks,()=>training.Left<=1) && training.Left==1,
                "could not reach the last training tick");
            float stock=game.Company.Supplies;
            var infantry=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[infantry.Id],post.Host),"posting refused");
            Require(game.Company.Queue.Count==0 && game.Company.Reserved==0 && game.Company.Supplies==stock+training.Cost,
                "manual staffing failed to refund the last tick of automatic training");
            AdvanceWhileOpen(game,20);
            Require(game.PostGroup(post,Role.Line)==game.Groups[infantry.Id] &&
                game.SetPostRequest(post,Role.Line,false)==null && game.Groups[infantry.Id].Target==post.Host.Id &&
                game.Company.Queue.Count==0,"turning off the watch redirected a manual team or bought duplicate infantry");
            Require(game.Posted(post,PostDuty.Runner)==0 && game.HireRunner(post)==null,"Hire a separate radio runner");
            Require(game.Posted(post,PostDuty.Observer)==1 && game.Posted(post,PostDuty.Runner)==1,
                $"duties: observers {game.Posted(post,PostDuty.Observer)}, runners {game.Posted(post,PostDuty.Runner)}");
            game.Jam(post,600);
            Require(game.RadioCut(post),"radio not cut");
            int before=post.ReportedAt;
            Require(game.Wait(()=>post.ReportedAt!=before,120) && post.ReportedAt>before,
                "no report reached headquarters while the radio was cut");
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
            AdvanceWhileOpen(game,6);
            Require(post.Runners==default && post.Ammo<post.Goal &&
                Vector2.Distance(post.Position,game.Company.Yard)<Skirmish.RunnerReach,"Expected an empty post near a stocked FOB");
            if (stocked) post.Ammo=post.Goal+Skirmish.RunnerLoad;
            var team=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[team.Id],post.Host),"posting refused");
            return (post,team);
        }

        static void AutomaticRunner()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var (post,team)=RunnerPost(game,stocked:false);
            var home=game.Sites[0];
            var f=game.Company;
            int count=f.Count, number=f.Enlisted;
            Require(game.HireRunner(post)!=null && post.Courier==null && f.Personnel==0,"Hired a runner without a recruit");
            while (game.Ticks<DeliverySchedule.First*Production.TicksPerSecond) game.Tick();
            float supplies=f.Supplies;
            int staff=f.Personnel;
            var error=game.HireRunner(post);
            Require(error==null && f.Count==count && f.Enlisted==number &&
                f.Supplies==supplies-Profile.Runner.Cost && f.Personnel==staff-1 && f.Queue.Count==0,
                $"Runner hire: {error}, {f.Count} units, {f.Enlisted} enlisted, {supplies-f.Supplies} stores, {staff-f.Personnel} staff");
            int groups=game.Groups.Count;
            var courier=post.Courier;
            Require(courier!=null && !game.CanOrder(game.Groups[courier.Team.Id]) && game.HireRunner(post)!=null &&
                post.Courier==courier && f.Supplies==supplies-Profile.Runner.Cost && f.Personnel==staff-1 && f.Enlisted==number,
                "Duplicate runner, combat order or second charge");
            Require(game.Wait(()=>post.Runners.fetching!=0,30) && post.Runners.fetching==1 && post.Runners.source==home &&
                post.Ammo==0,"A staffed outpost did not send a runner to the stocked FOB");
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
            AdvanceWhileOpen(game,3);
            Require(post.ReportedAt>=received && post.Reported==balance,
                $"Runner delivered {balance} at {received}, headquarters heard {post.Reported} at {post.ReportedAt}");
            Require(game.Groups.Count==groups && game.Company.Queue.Count==0 && post.Runners.fetching==1,
                "A new shortage failed to dispatch the same runner or bought a team");
        }

        static void RunnerPickup()
        {
            var (game,f,near,post)=Route(PostRoster.Empty,beyondFob:true);
            game.SetPriority(near,Urgency.Paused);
            game.SetPriority(post,Urgency.Paused);
            f.Sites[0].Ammo=200;
            near.Reported=near.Ammo=near.Goal/8+1;
            post.Ammo=post.Goal-1;
            f.Personnel=1;
            Require(game.HireRunner(post)==null,"No runner for a post without a garrison");
            AdvanceWhileOpen(game,3);
            Require(post.Courier.Errand==RunnerLeg.None && post.RunnerStores==0,"Runner left for a single ration");
            post.Ammo=post.Goal-Skirmish.RunnerLoad;
            AdvanceWhileOpen(game,3);
            Require(near.Ammo>near.Goal/8 && post.Runners.source==f.Sites[0],
                $"Runner chose {post.Runners.source?.Name} over a full pack. Nearby stock {near.Ammo}, report {near.Reported}");
        }

        static void RunnerOrders()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var (post,team)=RunnerPost(game,stocked:true);
            var home=game.Sites[0];
            var group=game.Groups[team.Id];
            AdvanceWhileOpen(game,20);
            Require(post.Runners==default && post.RunnerStores==0,"A stocked post sent a runner");
            post.Ammo=0;
            AdvanceWhileOpen(game,3);
            Require(post.Runners==default && post.Courier==null && Array.TrueForAll(team.People,
                p=>p.Posting!=PostDuty.Runner && p.Errand==RunnerLeg.None),"Outpost borrowed a defender");
            home.Ammo=0;
            Require(game.HireRunner(post)==null,"Runner hire refused");
            AdvanceWhileOpen(game,3);
            bool WaitingForStock() => post.Courier.Errand==RunnerLeg.None && post.Ammo==0 &&
                post.Runners is { fetching:0, returning:0, carry:0, problem:not null };
            Require(WaitingForStock(),"An empty pickup was dispatched or left unexplained");
            home.Ammo=200;
            AdvanceWhileOpen(game,3);
            Require(post.Runners.fetching==1 && post.Runners.source==home,"restocking did not start a supply trip");
            for (int t=0;t<300*20 && !WaitingForStock();++t)
            {
                home.Ammo=0;
                game.Tick();
            }
            Require(WaitingForStock() && post.RunnerStores==0,
                $"empty pickup: {post.Courier.Errand}, {post.Runners}, stores {post.RunnerStores}, shelf {post.Ammo}");
            home.Ammo=200;
            AdvanceWhileOpen(game,3);
            Require(post.Runners.fetching==1,"runner did not retry after restocking");
            Require(game.Move(group,post.Host.Door+Vector2.right*14),"posted team refused a move");
            AdvanceWhileOpen(game,5);
            Require(post.Courier.Errand!=RunnerLeg.None && Array.TrueForAll(team.People,
                p=>p.Errand==RunnerLeg.None && p.PostedAt==null),"Moving the guard cancelled the runner or left a defender behind");
            game.Jam(post,310);
            Require(game.Wait(()=>post.RunnerStores!=0,300) && post.RunnerStores==Skirmish.RunnerLoad,
                "Runner required a squad to unload");
            int received=game.Ticks;
            AdvanceWhileOpen(game,3);
            Require(post.ReportedAt<received,"Runner delivery bypassed a jammed outpost radio");
        }

        static void RunnerHandover()
        {
            var (game,f,_,post)=Route(PostRoster.Empty);
            game.SetPriority(post,Urgency.Paused);
            f.Sites[0].Ammo=400;
            var sniper=game.StageCheck(1,Role.Sniper,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[sniper.Id],post.Host),"Sniper posting refused");
            post.Ammo=post.Goal+Skirmish.RunnerLoad;
            AdvanceWhileOpen(game,20);
            Require(game.HireRunner(post)==null && sniper.Leader.Inside,"Sniper post missing");
            var courier=post.Courier;
            game.Jam(post,90);
            post.NextReport=game.Ticks;
            AdvanceWhileOpen(game,1);
            Require(courier.Errand!=RunnerLeg.None && courier.ErrandTo==null,"No courier with the radio cut");
            post.Ammo=0;
            game.AdvanceUntil(300*20,()=>post.RunnerCarry!=0,()=>
                Require(Array.TrueForAll(sniper.People,p=>p.Errand==RunnerLeg.None && p.Carry==0),
                    "A sniper was used as a second runner"));
            int load=post.RunnerCarry;
            Require(load>0 && courier.Carry==load,"Hired runner did not switch from reports to supplies");
            post.Ammo=post.Goal+Skirmish.RunnerLoad;
            post.JamUntil=0;
            Require(game.Wait(()=>courier.Errand==RunnerLeg.None,180) && post.RunnerStores==load &&
                post.Runners==default,"Runner abandoned cargo after a second delivery");
            int count=f.Count;
            post.Ammo=0;
            f.Sites[0].Ammo=400;
            Require(game.Wait(()=>post.RunnerCarry!=0,180) && courier.Carry>0,"No load to test an interruption");
            courier.Health=Condition.Dead;
            AdvanceWhileOpen(game,2);
            Require(f.Count==count && post.RunnerStores==load && post.Courier==null && courier.Carry==0 &&
                game.HireRunner(post)==null && post.Courier!=courier && f.Count==count,"Runner loss cost a unit or credited undelivered stock");
        }

        static void PostOrders()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=30;
            var post=game.Prebuild(Works.Outpost);
            Require(post?.Parent==f.Sites[0],"Outpost parent");
            // A vehicle can't sit inside. It takes no seat and guards the post from its door.
            int seats=game.PostVacancies(f,post);
            Require(game.Enqueue(Role.IFV,post:post)==null && f.Queue[^1].Outpost==post && game.PostVacancies(f,post)==seats,
                "a vehicle could not be sent to guard an outpost, or took a seat inside");
            game.CancelProduction(f.Queue.Count-1);
            LeaveUnstaffed(game,post);
            int initial=f.Count;
            Require(game.Enqueue(Role.Medic,post:post)==null && f.Queue[0].Source==post.Parent &&
                game.Enqueue(Role.Guard,post:post)==null && game.Enqueue(Role.Guard,post:post)!=null &&
                f.Queue.Count==2,"Outpost overbooked");
            post.Lost=true;
            game.Tick();
            Require(f.Supplies==500 && f.Personnel==30 && f.Reserved==0 && f.Queue.Count==0,"Lost outpost refund");
            post.Lost=false;
            Require(game.Enqueue(Role.Medic,post:post)==null,"Retaken outpost order failed");
            Require(game.AdvanceUntil(400,()=>f.Count!=initial) && f.Count==initial+1 &&
                game.Sections(1)[initial].ExitPost==post && game.PostVacancies(f,post)==post.Host.Capacity-3,
                "March lost reservation");
            Require(game.AdvanceUntil(2400,()=>post.Host.Inside>0) && game.Groups[initial].Target==post.Host.Id &&
                game.Posted(post,PostDuty.Observer)==1,"Reinforcements failed to enter and staff the outpost");
        }

        static void ForwardOrders()
        {
            var map=CheckTerrain.Flat();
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
            LeaveUnstaffed(game,post);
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
            game.AdvanceTicks(20*30);
            Require((team.Position-destination).magnitude<6 && game.Groups[first].Target!=post.Host.Id,
                "Old outpost request overrode a player order");
        }

        static void PlannedWatch(bool empty)
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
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
            AdvanceWhileOpen(game,6);
            Require(f.Works.Contains(job) && f.Queue.Count==0 && f.Reserved==0 &&
                f.Supplies==600-job.Paid && f.Personnel==30-job.Staff,"crew charged during construction");
            game.Wait(()=>!f.Works.Contains(job),240);
            var post=f.Sites[f.Sites.Count-1];
            Require(post.Type==Works.Outpost && post.Host.Capacity==PostRoster.Capacity &&
                !game.PostRequested(post,Role.Line) && game.SetWatch(job,PostRoster.Infantry)!=null,
                "completed outpost lost the plan or still accepted construction edits");
            if (empty) LeaveUnstaffed(game,post);
            AdvanceWhileOpen(game,6);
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
                first.Outpost==post && second.Outpost==post && first.Cost+second.Cost==watch.CostFor(f) &&
                first.Staff+second.Staff==watch.Personnel,"planned costs or dispatch destination changed");
            Require(game.PostEta(post,second.Role)==first.Seconds+second.Seconds &&
                game.PostGroup(post,second.Role)==null,"dispatch ETA did not account for the earlier order");
            game.CancelProduction(0);
            Require(game.PostEta(post,second.Role)==second.Seconds,"ETA did not move up on cancellation");
        }

        static void BlockedWatch()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var post=game.Prebuild(Works.Outpost);
            Require(post!=null,"missing outpost");
            LeaveUnstaffed(game,post);
            f.Supplies=600;
            f.Personnel=0;
            string empty=game.CrewStatus(post.Host);
            Require(empty!=null && game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1,"could not ask for a watch before its people are in");
            var order=f.Queue[0];
            Require(!order.Paid && game.PostEta(post,Role.Line)>=f.PaidIn(order)+order.Seconds && game.CrewStatus(post.Host)==order.Short &&
                game.PostStatus(post,Role.Line)==order.Short,"the watch hides that it waits for people");
            f.Personnel=30;
            order.Left=1;
            AdvanceWhileOpen(game,1);
            var team=game.PostGroup(post,Role.Line);
            Require(team!=null && f.Queue.Count==0 && f.Reserved==0 &&
                game.CrewStatus(post.Host)?.Contains(team.Call)==true && game.Man(post.Host)!=null,
                "the people did not release exactly one crew or the order could be duplicated at the exit");
            var section=game.Sections(1)[team.Id];
            int tick=RoadChecks.BlockTrip(game,section.Leader);
            game.Headquarters.ReportNow(tick,section);
            Require(team.Reply==OrderReply.HeldUp && game.CrewStatus(post.Host)==team.Feedback &&
                game.PostStatus(post,Role.Line)==team.Feedback && game.PostEta(post,Role.Line)<0,
                "the delayed crew still had an arrival estimate or lost its reported obstruction");
            Require(game.Move(team,f.Yard) && !game.PostRequested(post,Role.Line) && game.CrewStatus(post.Host)==empty,
                "redirect left an old obstruction on the field label");
        }

        // The units a player calls up. The trucks a base gets for itself come on their own.
        static List<Group> Squads(Skirmish game) => game.Groups.Where(g=>!g.Stats.Attached).ToList();
        static Section Squad(Skirmish game,int index) => game.Sections(1)[Squads(game)[index].Id];

        static void RecoverWatch()
        {
            // The radio order follows the exit walk. The main FOB starts that walk at the map edge.
            var (game,f,fob,post)=Route(PostRoster.Infantry,beyondFob:true);
            game.SetPriority(fob,Urgency.Paused); // Keep delivery credits out of the refund balance.
            f.Supplies=600;
            f.Personnel=30;
            int first=Squads(game).Count;
            int remaining=90*20;
            while (Squads(game).Count==first && remaining-- > 0) game.Tick();
            Require(Squads(game).Count==first+1,"missing watch team");
            var group=Squads(game)[first];
            var team=game.Sections(1)[group.Id];
            Require(team.Role==Role.Line && team.ExitPost==post && team.MembersInTransit && group.Issued==0 && group.Staffing!=null,
                "watch skipped the FOB exit");
            while (group.Issued==0 && remaining-- > 0) game.Tick();
            Require(Squads(game).Count==first+1 && group.Pending && group.Target==post.Host.Id && team.LastReceived==0,
                "missing pending watch order");
            // Nobody can accept the radio order. Relief is due once the refusal arrives.
            float supplies=f.Supplies;
            int staff=f.Personnel;
            foreach (var member in team.People) member.Health=Condition.Unable;
            Require(game.Wait(()=>f.Queue.Count!=0,10) && group.Target<0 && group.Reply==OrderReply.Refused &&
                group.Staffing!=null && f.Queue.Count==1 && f.Queue[0].Request==group.Staffing && f.Reserved==1,
                "refused watch did not request relief");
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
            AdvanceWhileOpen(game,1);
            Require(f.Queue.Count==1 && f.Queue[0].Request==relief.Request && f.Queue[0].Source==fob &&
                f.Reserved==1 && f.Supplies==supplies-relief.Cost && f.Personnel==staff-relief.Staff,
                "watch did not resume at the same cost after recapture");
            f.Queue[0].Left=1;
            team.People[^1].ReceiveAid(1);
            game.Tick();
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies && f.Personnel==staff &&
                Squads(game).Count==first+1 && group.Staffing==relief.Request,"recovery at dispatch bought a second watch");
            // A crew already in the field can walk without a supply link.
            f.Sites[0].Capture=1;
            f.Sites[0].Lost=true;
            AdvanceWhileOpen(game,5);
            Require(post.Parent==fob && game.PostGroup(post,Role.Line)==group && group.Target==post.Host.Id &&
                group.Issued==2 && f.Queue.Count==0,"the recovered watch needed a new dispatch base to retry");
        }

        static void RedirectWatch()
        {
            var (game,f,_,post)=Route(funded:true);
            int before=Squads(game).Count;
            Require(game.Wait(()=>Squads(game).Count!=before,90) && Squads(game).Count==before+1 &&
                Squad(game,before).ExitPost==post,"Missing reinforcement on the approach");
            var crew=Squad(game,before);
            var called=Squads(game)[before];
            float supplies=f.Supplies;
            int staff=f.Personnel;
            foreach (var member in crew.People) member.Health=Condition.Unable;
            Require(game.AdvanceUntil(20,()=>f.Queue.Count!=0) && f.Queue.Count==1 &&
                f.Queue[0].Request==called.Staffing,"missing relief on the approach");
            foreach (var member in crew.People) member.ReceiveAid(1);
            game.Headquarters.ReportNow(game.Ticks,crew);
            Require(game.Move(called,f.Yard),"Could not redirect incoming team");
            Require(!game.PostRequested(post,Role.Line) && game.PostGroup(post,Role.Line)==null,
                "redirect left a live replacement request until the next review");
            var refund=f.DispatchEstimate(f.Queue[0]);
            Require(refund.seconds<0 && refund.blocked!=null && game.PostEta(post,Role.Line)<0 &&
                game.PostStatus(post,Role.Line)==refund.blocked && game.CrewStatus(post.Host)==refund.blocked,
                "cancelled relief still promised a crew before the refund");
            AdvanceWhileOpen(game,1);
            Require(f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies && f.Personnel==staff &&
                game.PostVacancies(f,post)==post.Host.Capacity,"redirect kept a relief order or its reservations");
            AdvanceWhileOpen(game,119);
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 && Squads(game).Count==before+1,
                "Reassigning a living team silently purchased a replacement");
            Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1,
                "Could not explicitly renew the watch");
            int next=Squads(game).Count;
            Require(game.Wait(()=>Squads(game).Count!=next,90) && Squads(game).Count>next && Squads(game)[next].Staffing!=null,
                "renewed request never received its team");
            Require(game.SetPostRequest(post,Role.Medic,true)==null && f.Queue.Count==1,"second request missing");
            post.Host.Integrity=0;
            game.Tick();
            Require(Squads(game)[next].Staffing==null && f.Reserved==0 && f.Queue.Count==0,
                "lost post retained its team or production reservation");
        }

        static void ManualWatch()
        {
            var (game,f,_,post)=Route(funded:true);
            int before=Squads(game).Count;
            game.Wait(()=>Squads(game).Count!=before,90);
            var team=Squads(game)[before];
            Require(Squad(game,before).ExitPost==post && game.Garrison(team,post.Host),
                "could not take over the incoming team");
            AdvanceWhileOpen(game,2);
            Require(!game.PostRequested(post,Role.Line) && game.SetPostRequest(post,Role.Line,false)==null &&
                team.Target==post.Host.Id,"manual first order was mistaken for automatic dispatch");
            Require(game.Wait(()=>team.Held>0,120),"team did not arrive");
            var other=game.Prebuild(Works.Outpost);
            Require(other!=null && game.Garrison(team,other.Host),"could not redirect between posts");
            game.Stop(team);
            AdvanceWhileOpen(game,5);
            Require(team.Holding && team.Held>0 && game.PostStatus(post,Role.Line)=="Holding" &&
                game.PostVacancies(f,post)<post.Host.Capacity,"stationary team shown leaving or seats released");
            foreach (var person in game.Sections(1)[team.Id].People)
                Require(person.PostedAt==null && person.ErrandTo==null && person.Errand==RunnerLeg.None,
                    "superseded transfer left an old post duty running after Hold");
        }

        static void StandingWatch()
        {
            var (game,f,_,post)=Route(funded:true);
            AdvanceWhileOpen(game,4);
            Require(game.PostRequested(post,Role.Line) && f.Queue.Count==0,"no time to decline the default watch");
            AdvanceWhileOpen(game,2);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Line && f.Queue[0].Source==post.Parent &&
                f.Queue[0].Outpost==post && f.Reserved==1,"default watch did not order from the supply FOB");
            game.CancelProduction(0);
            AdvanceWhileOpen(game,2);
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 && f.Reserved==0 &&
                f.Supplies==600 && f.Personnel==30,"cancelled watch was bought again or not refunded");
            f.Personnel=0;
            Require(game.SetPostRequest(post,Role.Mortar,true)==null && f.Queue.Count==1 && !f.Queue[0].Paid &&
                game.PostStatus(post,Role.Mortar)==f.Queue[0].Short &&
                game.CrewStatus(post.Host)==game.PostStatus(post,Role.Mortar),"missing personnel not reported");
            f.Personnel=30;
            AdvanceWhileOpen(game,1);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar && game.PostEta(post,Role.Mortar)>0 &&
                game.CrewStatus(post.Host)==game.PostStatus(post,Role.Mortar),"watch did not recover after recruits arrived");
            Require(game.SetPostRequest(post,Role.Guard,true)==null && game.SetPostRequest(post,Role.Medic,true)==null &&
                game.SetPostRequest(post,Role.Guard,true)==null && f.Reserved==3 && f.Queue.Count==3 &&
                game.PostVacancies(f,post)==1,"watch overbooked, duplicated or left out a team");
            Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==3 &&
                game.PostStatus(post,Role.Line)==game.RecruitError(Role.Line,post),"over-capacity request charged without seats");
            game.SetPostRequest(post,Role.Guard,false);
            AdvanceWhileOpen(game,1);
            Require(f.Queue.Count==3 && f.Queue[2].Role==Role.Line && game.PostVacancies(f,post)==0,
                "freeing seats did not admit a waiting team");
            game.SetPostRequest(post,Role.Line,false);
            game.SetPostRequest(post,Role.Medic,false);
            int first=game.Groups.Count;
            Require(game.Wait(()=>game.Groups.Count!=first,60) && game.Groups.Count==first+1 &&
                game.Sections(1)[first].ExitPost==post,"no march to the ring");
            foreach (var p in game.Sections(1)[first].People)
                for (int i=0;i<5 && p.Health!=Condition.Dead;i++) p.ResolveInjury(game.Map,true,0,game.Ticks);
            Contact(game,game.Sections(1)[first].Position);
            AdvanceWhileOpen(game,3);
            Require(f.Queue.Count==0 && f.Reserved==0 && game.PostRequested(post,Role.Mortar) &&
                game.PostStatus(post,Role.Mortar)=="Waits until the enemy leaves","watch sent the next team after the lost one into the same enemy");
            Require(game.AdvanceUntil(Sighting.ReportLife+5*Production.TicksPerSecond+2,()=>f.Queue.Count!=0),
                "watch gave up once the enemy had left");
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar && f.Queue[0].Outpost==post &&
                game.PostGroup(post,Role.Mortar)==null && game.PostEta(post,Role.Mortar)>0,
                "watch did not replace a team lost in transit");
            int replacement=game.Groups.Count;
            Require(game.Wait(()=>game.PostStatus(post,Role.Mortar)=="On duty",120) && game.Groups.Count==replacement+1 &&
                game.PostGroup(post,Role.Mortar)==game.Groups[replacement] && game.PostEta(post,Role.Mortar)==0 &&
                game.Groups[replacement].Target==post.Host.Id && game.Groups[replacement].Held>0 && f.Queue.Count==0,
                "watch failed to arrive once");
            Require(game.SetPostRequest(post,Role.Mortar,false)==null && game.Groups[replacement].Target!=post.Host.Id,
                "standing team was not released");
            AdvanceWhileOpen(game,10);
            Require(game.PostVacancies(f,post)==post.Host.Capacity && f.Queue.Count==0,"dismissed watch kept its seats");
        }
    }
}
