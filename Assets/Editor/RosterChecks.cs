using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class RosterChecks
    {

        static void OwnKit()
        {
            var map=CheckTerrain.Flat();
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            foreach (var role in new[]{Role.Line,Role.Guard})
            {
                var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:army));
                var f=game.Company;
                var basic=Profile.Find(role);
                var alternate=basic.OtherKit;
                int normal=role==Role.Line?1:2;
                Require(alternate!=null && alternate.OtherKit==basic &&
                    (role==Role.Line ? alternate.CostFor(army)>basic.CostFor(army) : alternate.CostFor(army)<basic.CostFor(army)),
                    army+" wrong kit or price on "+role);
                int total=basic.CostFor(army)+alternate.CostFor(army);
                f.Supplies=total;
                f.Personnel=basic.Members+alternate.Members;
                var wire=new Wire();
                BattleOrder.Pass(wire,game,BattleOrder.Recruit(alternate,null));
                wire.Read(wire.Bytes.ToArray());
                var order=BattleOrder.Pass(wire,game);
                Require(order.Apply(game).Ok && f.Queue[0].Stats==alternate && f.Supplies==basic.CostFor(army) &&
                    game.Enqueue(basic)==null && f.Supplies==0 && f.Personnel==0,army+" squad quote changed in transit");
                game.CancelProduction(1);
                Require(f.Queue.Count==1 && f.Queue[0].Stats==alternate && f.Supplies==basic.CostFor(army) &&
                    f.Personnel==basic.Members && game.Enqueue(basic)==null,army+" mixed squad refund");
                int start=game.Teams(1).Count;
                Require(game.Wait(()=>f.Queue.Count==0,alternate.Seconds+basic.Seconds+10),army+" squads never arrived");
                void Check(Section team,Profile bought,int guns)
                {
                    var kit=InfantryKit.For(army);
                    var first=kit.Weapon(role,Role.Guard,role==Role.Line?5:0);
                    Require(team.Stats==bought && bought.Guns==guns && team.People.Length==basic.Members &&
                        team.People[role==Role.Line?5:0].PersonalWeapon==first &&
                        team.People[3].PersonalWeapon==(guns==1 ? kit.Rifle : role==Role.Line ? kit.SquadGun : kit.MachineGun) &&
                        team.People.Count(p=>p.Member.Family==Role.Guard)==guns &&
                        team.People.Count(p=>p.PersonalWeapon==kit.Rifle)==basic.Members-guns &&
                        team.People.All(p=>!p.Member.CarriesLauncher),army+" wrong kit delivered for "+bought.CardPose);
                }
                Check(game.Teams(1)[start],alternate,3-normal);
                Check(game.Teams(1)[start+1],basic,normal);
            }
        }

        static void DistrictOrders()
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns));
            var f=game.Company;
            f.Personnel=30;
            int budget=0;
            foreach (var model in Profile.Orders) budget=Mathf.Max(budget,model.CostFor(f.Faction));
            f.Supplies=budget;
            Site pad=null;
            foreach (var model in Profile.Orders)
            {
                if (model.Helicopter && pad==null)
                {
                    uint locked=game.LanFingerprint();
                    Require(f.Offers(model) && game.Enqueue(model)!=null && game.LanFingerprint()==locked,
                        "District helicopter bypassed the helipad");
                    pad=game.Prebuild(Works.Helipad);
                    Require(pad!=null,"No district helipad");
                }
                bool excluded=model.Attached || Profile.Retired(model.Family) ||
                    model.Family is Role.AFV or Role.Badger or Role.Sokol or Role.Katyusha or Role.Himars or Role.TOS1A or Role.AFT10;
                if (excluded)
                {
                    uint before=game.LanFingerprint();
                    Require(!f.Offers(model) && game.Enqueue(model)!=null && game.LanFingerprint()==before,
                        "Restricted district order accepted or charged for "+model.Name);
                }
                else
                {
                    var quote=f.RecruitOffer(model);
                    Require(f.Offers(model) && game.Enqueue(model)==null && f.Queue[0].Stats==model &&
                        (!model.Helicopter || f.Queue[0].Source==pad) &&
                        f.Supplies==budget-quote.cost && f.Personnel==30-quote.staff,
                        "Missing or incorrectly priced district order "+model.Name);
                    game.CancelProduction(0);
                    Require(f.Supplies==budget && f.Personnel==30 && f.Reserved==0,"Incomplete refund "+model.Name);
                }
            }

            // Three metres between parallel centre lines clears two trucks, but clips a bus mirror.
            var at=game.Map.Size.Center;
            var bus=game.StageCheck(1,Profile.FieldBus,at).Leader;
            var lane=at+Vector2.up*3;
            bool Blocked() => game.HullBlocked(Role.Hauler,lane-Vector2.right,lane+Vector2.right,Vector2.right);
            Require(Blocked(),"Truck routed through the command bus mirror");
            bus.Position=bus.Previous=at-Vector2.up*12;
            game.StageCheck(1,Role.Hauler,at);
            Require(!Blocked(),"A truck inherited the command bus width");

            var corner=at+new Vector2(9.6f,3.47f);
            Require(Routes.Overlap(Role.Sokol,at,Vector2.right,Role.Sokol,corner,Vector2.right) &&
                !Routes.Overlap(Role.Sokol,at,Vector2.right,Role.Sokol,corner+Vector2.right*.1f,Vector2.right),
                "Folded howitzer jacks missed or kept a clear lane blocked");
        }

        static void PadFootprint()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.Frontier));
            var f=game.Company;
            var plan=Blueprint.Of(Works.Helipad);
            f.Supplies=plan.Cost;
            f.Personnel=plan.Staff;
            var plot=game.FindSite(f,plan.Type,f.Yard,0);
            Require(plot.HasValue,"No room for the helipad");
            var at=plot.Value;
            var order=new BattleOrder(Request.Commission,value:(int)plan.Type){Point=at};
            string Preview() => game.CheckWork(plan.Type,at,at);
            string Finish() => game.Placement(f,plan.Type,at,0,finishing:true);
            bool Refused()
            {
                uint before=game.LanFingerprint();
                return order.Apply(game).Error==Landing.Occupied && game.LanFingerprint()==before &&
                    f.Works.Count==0 && f.Supplies==plan.Cost && f.Personnel==plan.Staff;
            }
            game.StageCheck(1,Role.Engineer,at);
            game.StageCheck(1,Role.Mole,at);
            Require(Preview()==null && Finish()==null,"Ground crews blocked their own work");
            var team=game.StageCheck(1,Role.BlackHawk,at);
            var pilot=team.Leader;
            Require(Preview()==Landing.Occupied && Finish()==Landing.Occupied && Refused(),
                "Accepted or charged for a helipad on a parked helicopter");

            // Only the longer national airframe overlaps the edge of this plot.
            pilot.Position=at+Vector2.right*(Landing.PadRadius+(team.Vehicle.Airframe.Length+Laws.UH60M.Length)*.25f);
            game.Headquarters.ReportNow(1,team);
            Require(Preview()==Landing.Occupied && Finish()==Landing.Occupied,"Preview lost the Mi-8 overhang");
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            game.Headquarters.ReportNow(2,team);
            Require(Preview()==null && Finish()==null,"Airborne helicopter blocked construction");
            pilot.Flight.SetLevel(0,0);
            Require(Preview()==null && Refused(),"Landing between radio reports spent the construction budget");

            pilot.Flight.SetLevel(Laws.LowHeight,0);
            var hidden=game.StageCheck(-1,Role.Apache,at);
            Require(Preview()==null && Finish()==Landing.Occupied && order.Apply(game).Ok &&
                f.Works.Count==1 && f.Supplies==0 && f.Personnel==0,"Order leaked an unseen hull or failed to recover");
            hidden.Safe=true;
            Require(Finish()==null,"The helipad stayed blocked after the aircraft cleared");
        }

        static void MountedOrders(Vale map)
        {
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:army));
                var f=game.Company;
                var model=Profile.Roster[(int)Role.IFV];
                int price=f.UnitCost(Role.IFV)+f.UnitCost(Role.Line), crew=f.UnitPersonnel(Role.IFV);
                int draft=crew+f.UnitPersonnel(Role.Line), count=f.Count;
                f.Personnel=draft;
                f.Supplies=price-1;
                var mounted=BattleOrder.Recruit(model,f.Depot,mounted:true);
                Require(mounted.Apply(game).Ok && f.Reserved==2 && f.Queue[0].Mounted && !f.Queue[0].Paid &&
                    f.Supplies==price-1 && f.Personnel==draft,"A mounted order that is short was refused or charged");
                game.Tick();
                Require(f.Queue[0].Left==f.Queue[0].DurationTicks,"Trained a squad nobody has paid for");
                ++f.Supplies;
                game.Tick();
                Require(f.Queue[0].Paid && f.Supplies==0 && f.Personnel==0,"The order did not start once its supplies were in");
                game.CancelProduction(0);
                Require(f.Supplies==price && f.Personnel==draft,"Mounted refund after waiting");
                f.Supplies=f.UnitCost(Role.IFV);
                var single=BattleOrder.Recruit(model,f.Depot);
                Require(!f.CanMount(Role.IFV) && single.Apply(game).Ok && f.Supplies==0 && f.Reserved==1 &&
                    f.Personnel==draft-crew,"The squad price delayed an affordable vehicle");
                game.CancelProduction(0);
                f.Supplies=price;
                f.Personnel=crew;
                Require(single.Apply(game).Ok && f.Personnel==0 &&
                    f.Supplies==f.UnitCost(Role.Line) && f.Reserved==1 && !f.Queue[0].Mounted,"Vehicle-only crew");
                game.CancelProduction(0);
                f.Personnel=draft;
                Require(single.Apply(game).Ok && f.Reserved==1 && f.Supplies==f.UnitCost(Role.Line) &&
                    !f.Queue[0].Mounted,"A full reserve forced riders aboard");
                game.CancelProduction(0);
                Require(mounted.Apply(game).Ok && f.Reserved==2 && f.Personnel==0 &&
                    f.Supplies==0 && f.Queue.Count==1 && f.Queue[0].Mounted,"Mounted debit");
                game.CancelProduction(0);
                Require(f.Personnel==draft && f.Supplies==price && f.Reserved==0 && mounted.Apply(game).Ok,"Mounted refund");
                f.Queue[0].Left=1;
                int start=game.Sections(1).Count;
                game.Tick();
                var units=game.Sections(1);
                Require(f.Queue.Count==0 && f.Count==count+2 && f.Reserved==0 && units.Count==start+2,"Only half the order arrived");
                var vehicle=units[start];
                var squad=units[start+1];
                Require(vehicle.Role==Role.IFV && squad.Role==Role.Line && squad.Riding==vehicle &&
                    game.Groups[squad.Id].Riding==game.Groups[vehicle.Id] && !game.Groups[squad.Id].EnRoute &&
                    game.SeatsUsed(game.Groups[vehicle.Id])==squad.People.Length,
                    army+" missed the first mounted report");
                foreach (var p in squad.People)
                    Require(p.Aboard && p.Carrier==vehicle && p.Seat==p.Slot && p.Seat<vehicle.Stats.SeatsFor(army),
                        army+" missing passenger "+p.Slot);
                var driver=game.Groups[vehicle.Id];
                Require(game.Wait(()=>!driver.EnRoute,60) && game.Unload(driver)==null,army+" could not unload the new squad");
                Require(game.Wait(()=>squad.Riding==null,30) && Array.TrueForAll(squad.People,p=>!p.Aboard && p.Carrier==null),
                    $"{army} kept passengers at {vehicle.Position} after unloading ({driver.Activity}, {driver.Reply})");
            }
        }

        static void CheckInfantry(Role role)
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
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
            var airCalls=new System.Collections.Generic.HashSet<string>();
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,rival:Difficulty.Easy,alderFaction:faction,guided:true));
                var f=game.Company;
                var truck=game.Groups[2];
                var watch=PostRoster.Empty;
                string previous=null;
                foreach (var (role,cost) in new[]{(Role.Engineer,160),(Role.Scout,135)})
                {
                    f.Personnel=3;
                    f.Supplies=cost-1;
                    Require(game.Enqueue(role)==null && !f.Queue[0].Paid && f.Supplies==cost-1 && f.Personnel==3,
                        $"{faction} refused or charged an unfunded {role}");
                    game.CancelProduction(0);
                    ++f.Supplies;
                    Require(game.Deploy(f,role,out var team)==null && f.Personnel==0 && f.Supplies==0 &&
                        team.People.Length==3 && team.Role==role,$"{faction} failed to muster {role}");
                    Require(team.Call!=previous &&
                        team.Stats.SkinFor(faction)==line.SkinFor(faction) && FieldHud.Picture(team.Stats)==FieldHud.Picture(line),
                        $"{faction} missing or conflicting call sign, portrait or uniform for {role}");
                    previous=team.Call;
                    foreach (var p in team.People)
                    {
                        Require(p.MemberRole==role && p.Range==Person.RifleRange && p.Ammo>0,"Wrong rifle kit for "+role);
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
                for (int n=1;n<=2;n++)
                {
                    f.Supplies=f.UnitCost(Role.Mortar);
                    f.Personnel=f.UnitPersonnel(Role.Mortar);
                    Require(game.Deploy(f,Role.Mortar,out var mortar)==null &&
                        mortar.Call==$"Mortar {n:00}",
                        $"{faction} missing or repeated mortar call {n}");
                }
                f.Supplies=f.UnitCost(Role.AirDefense);
                f.Personnel=2;
                Require(game.Deploy(f,Role.AirDefense,out var pair)==null && f.Personnel==0 && f.Supplies==0 &&
                    pair.People.Length==2 && pair.Call==Profile.AirDefenseName(faction)+" 01" && airCalls.Add(pair.Call),
                    $"{faction} failed to muster its own air defense team");
                var gunner=pair.People[0];
                var assistant=pair.People[1];
                Require(gunner.MemberRole==Role.AirDefense && gunner.BlastAmmo==2 && gunner.Ammo==assistant.Ammo && gunner.FullLoad &&
                    assistant.Member==line && assistant.Ammo>0 && assistant.FullLoad,
                    $"{faction} issued the wrong launcher or rifle load");
                Require(game.Board(game.Groups[pair.Id],truck)==null && game.SeatsReserved(truck)==8,
                    $"{faction} air defense team did not reserve two seats");
            }
        }

        // Both forces use their own edge. Confirm that the order moves the
        // new section through the field without manual orders or teleporting.
        static void CheckArrival(Vale map,Role role)
        {
            var game=Profile.TankHunter(role) ? new Skirmish(map,new MatchRules(BattleMode.Conquest,versus:true,
                alderFaction:Profile.HunterFaction(role),thornFaction:Profile.HunterFaction(role))) : new Skirmish(map);
            var stats=Profile.Roster[(int)role];
            int ours=game.Company.Count, theirs=game.Rival.Count;
            foreach (var f in new[]{game.Company,game.Rival})
            {
                f.Supplies=f.UnitCost(role);
                f.Personnel=f.UnitPersonnel(role);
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
            var flat=CheckTerrain.Flat();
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
            Require(Vector2.Dot(order.Start(0)-at,order.Front)>order.Source.Plan.Depth*.5f+Routes.WreckSize(order.Stats,order.Stats.VehicleFor(f.Faction)).x,
                "Truck tail inside the forward base at dispatch");
            // The road grid is open there, but the truck's nose would stand in the fence.
            var start=order.Start(0);
            var nose=start+order.Front*(2.5f+Routes.WreckSize(order.Role).x);
            var fence=new Routes.Strip(nose-Vector2.up*2,nose+Vector2.up*2,.1f);
            game.Map.Routes.Stand(fence);
            Require(game.Map.Routes.OpenSegment(start,start+order.Front*3,Travel.Wheel) &&
                game.TryExit(f,order,out _) && order.Front!=Vector2.left,"Truck sent out into a fence");
            game.Map.Routes.Stand(fence,true);
            Require(game.TryExit(f,order,out _) && order.Front==Vector2.left,"Side stayed shut without its fence");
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
            game.AdvanceTicks(Production.TicksPerSecond);
            Require(f.Count==count+1 && f.Queue.Count==0,"Cleared door did not release vehicle");
            var unit=game.Sections(1)[^1];
            Require(unit.Position==order.Start(0) && unit.Leader.Walking && unit.Leader.Facing==Vector2.left &&
                unit.ExitRally==game.Rally && game.Groups[^1].Issued==0,"Rally skipped exit leg");
            Require(game.AdvanceUntil(240,()=>game.Groups[unit.Id].Issued!=0) && game.Groups[unit.Id].Issued==1 &&
                game.Groups[unit.Id].Destination==game.Rally && unit.Position.x<order.Start(0).x-5,
                "Vehicle did not drive clear before rally");

            // Waiting at every door again, its own trucks pull aside before the next order is refunded.
            for (int i=0;i<blockers.Length;i++)
                blockers[i].Position=blockers[i].Previous=blockers[i].Goal=Footprint.ToWorld(Vector2.left*8,at,i*90);
            Require(game.Enqueue(Role.Hauler)==null,"Second truck order rejected");
            f.Queue[0].Left=1;
            count=f.Count;
            Require(game.Wait(()=>f.Queue.Count<=0,Production.RefundSeconds) && f.Count==count+1,
                "Parked trucks kept their own base's exits closed");
        }

        static Skirmish FreightExitFixture()
        {
            var game=FlatFixture();
            var f=game.Company;
            // The only bay on the side the truck comes from lies in the first gate, so the unloading truck occupies its exit.
            var at=f.Yard+new Vector2(60,-12);
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=f.Side,Start=at,End=at,Yaw=90 });
            game.SetBase(1);
            foreach (int side in new[]{-1,1})
            {
                game.Map.BlockSite(at+new Vector2(-9.1f,7*side),1);
                // Nor does he turn in at the near end of the sides next to it, wherever at the yard he set out from.
                game.Map.BlockSite(at+new Vector2(-7,9.9f*side),1);
            }
            return game;
        }

        static void CheckFreightExit()
        {
            // Observe the clear exit and the first unload, then time both orders
            // to finish halfway through that unload without changing either clock.
            var preview=FreightExitFixture();
            var preferred=new Production(preview.Company,preview.Company.Sites[1]) { Role=Role.Hauler };
            Require(preview.TryExit(preview.Company,preferred,out var leg),"No clear exit before freight arrived");
            var start=preferred.Start(0);
            const int hz=Production.TicksPerSecond;
            bool Unloading(Section lorry) => lorry?.Supply?.Stage==SupplyStage.Unloading;
            Require(preview.AdvanceUntil(120*hz,()=>Unloading(preferred.Source.Truck)),
                "First delivery never reached the forward base");
            var first=preferred.Source.Truck;
            Require(Vector2.Dot(first.Position-preferred.Source.Position,preferred.Front)>
                preferred.Source.Plan.Depth*.5f+Routes.WreckSize(Role.Hauler).x,$"Unloading truck inside the forward base: {first.Leader.Trip()}");
            int dispatch=preview.Ticks+Mathf.RoundToInt(first.Reserve/Skirmish.FreightPerSecond*hz/2);

            foreach (bool onlyExit in new[]{false,true})
            {
                var game=FreightExitFixture();
                var f=game.Company;
                if (onlyExit)
                {
                    var side=new Production(f,f.Sites[1]) { Role=Role.Hauler };
                    for (side.Gate=0;side.Gate<4;side.Gate++)
                        if (side.Gate!=preferred.Gate) game.Map.BlockSite(side.Start(0),1);
                }

                int enqueue=dispatch-Skirmish.Duration(Role.Hauler)*hz;
                game.AdvanceTicks(enqueue);
                int before=f.Count;
                Require(game.Enqueue(Role.Hauler)==null && f.Queue[0].Source==f.Sites[1],"Forward truck order rejected");
                var order=f.Queue[0];
                var run=order.Source.Truck;
                game.AdvanceTicks(order.DurationTicks);
                const float clearance=2*Production.VehicleRadius;
                bool Clear(Role role,Vector2 at,Vector2 facing,Vector2 goal) =>
                    Battlefield.DistanceToLine(run.Position,at,goal)>=clearance &&
                    !Routes.Overlap(role,at,facing,Role.Hauler,run.Position,run.Leader.Facing);
                Require(Unloading(run) && !Clear(preferred.Role,start,preferred.Front,start+leg),
                    $"Delivery missed gate {preferred.Gate} ({start} to {start+leg}) at tick {game.Ticks}: {run.Leader.Trip()}");
                if (onlyExit)
                {
                    Require(f.Count==before && f.Queue.Count==1 && f.Queue[0]==order && f.Reserved==1 &&
                        order.BlockedSince==game.Ticks,"Truck did not wait for its only exit");
                    Require(game.AdvanceUntil(Production.RefundSeconds*hz,()=>f.Queue.Count<=0) && order.Source.Opened &&
                        order.Gate==preferred.Gate,$"Only gate did not reopen after unloading: gate {order.Gate}, {f.Queue.Count} queued, {order.Source.Ammo} stores, {run.Leader.Trip()}");
                }
                else Require(order.Gate!=preferred.Gate,"Used the unloading bay instead of an open side");
                Require(f.Count==before+1 && f.Queue.Count==0 && f.Reserved==0,"Clear exit did not release the order");
                var truck=game.Sections(f.Side)[^1];
                Require(truck.Position==order.Start(0) && Clear(truck.Role,truck.Position,truck.Leader.Facing,truck.Leader.Goal),
                    $"Truck dispatched into freight at gate {order.Gate}: {truck.Position} vs {run.Position}");
            }
        }

        static void CheckRollout()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            f.Supplies=1000;
            f.Personnel=60;
            int initial=f.Count;
            Require(game.Enqueue(Role.Ambulance)==null && game.Enqueue(Role.Ambulance)==null &&
                game.Enqueue(Role.Hauler)==null && game.Enqueue(Role.Hauler,true)==null,"Service queue rejected");
            var order=f.Queue[0];
            int dispatch=order.DurationTicks+f.Queue[1].DurationTicks+f.Queue[2].DurationTicks;
            Require(game.AdvanceUntil(dispatch+Production.RefundSeconds*Production.TicksPerSecond,()=>f.Queue.Count<=1) &&
                f.Count==initial+3 && f.Queue.Count==1 && f.Queue[0].Fleet,
                $"Blocked queue at {order.Source.Position} start {order.Start(0)}, {f.Count-initial}/3 vehicles released");
        }

        static void CheckQueue()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward!=null,"No forward FOB");
            f.Supplies=0;
            var build=new BattleOrder(Request.Commission,value:(int)Works.Bunkhouse){Point=forward.Position};
            Require(game.CheckBuild(f,Works.Bunkhouse) is { Success:true, Missing:MissingResource.Supplies } && !build.Apply(game).Ok && f.Works.Count==0,
                "A bunkhouse on top of the base, or its quote lost the missing resource");
            int price=f.FleetPrice, cheap=f.UnitCost(Role.Medic), medics=f.UnitPersonnel(Role.Medic);
            f.Supplies=price-1;
            f.Personnel=Production.ConvoyStaff+medics;
            Require(new BattleOrder(Request.Fleet).Apply(game).Ok && game.Enqueue(Role.Medic)==null && f.Queue.Count==2 &&
                f.Queue.TrueForAll(static order=>!order.Paid) && f.Supplies==price-1 && f.Personnel==Production.ConvoyStaff+medics,
                "A short order was refused or charged, or a cheaper one behind it took its supplies");
            Require(f.PaidIn(f.Queue[0])==f.Inbound.Remaining && f.PaidIn(f.Queue[1])==f.Inbound.Remaining && cheap<DeliverySchedule.Stores &&
                f.PaidIn(2*DeliverySchedule.Stores,0)==f.Inbound.Remaining+f.Inbound.GapAfter(1)+f.Inbound.Interval,"Wrong time until the next loads pay for it");
            f.Supplies=price+cheap;
            game.Tick();
            Require(f.Queue.TrueForAll(static order=>order.Paid) && f.Supplies==0 && f.Personnel==0,"Orders did not start once they were paid for");
            while (f.Queue.Count>0) game.CancelProduction(0);
            Require(f.Supplies==price+cheap && f.Personnel==Production.ConvoyStaff+medics,"Refund after waiting");
            int budget=price+f.UnitCost(Role.Line)+f.UnitCost(Role.Ambulance)+4*f.UnitCost(Role.Hauler);
            f.Supplies=budget;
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
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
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
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var (team,group)=game.Stage(1,Role.Drone,game.Map.Layout.home+Vector2.right*25);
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
            int up=Mathf.CeilToInt(VehicleLibrary.DroneClimbSeconds*Production.TicksPerSecond);
            for (int i=1;i<up+20;i++)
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
            int visible=0;
            foreach (var p in visitor.People)
                if (game.DroneSees(team,p))
                {
                    ++visible;
                    Require(desk.PendingDroneReports.ContainsKey(p.Key),"Missing member of drone frame");
                }
            Require(visible>0 && radio.Backlog==1 && desk.PendingDroneReports.Count==visible,
                "Overlapping sweeps queued duplicate map markers or split one frame");
            radio.Advance(game.Ticks+100);
            Require(desk.PendingDroneReports.Count==0 && team.LastDroneReport is Sighting last &&
                desk.Contacts.TryGetValue(last.Key,out var seen) && seen.At==last.At,"Map reports never arrived");
            var report=team.LastDroneReport.Value;
            foreach(var member in visitor.People) member.Position=new Vector2(320,256);
            Require(!game.DroneContact(team,report.Key) && team.LastDroneReport.Value.Position==report.Position,
                "A contact left view but the marker followed it");
            Require(game.Map.Routes.Nearest(team.Position+Vector2.right*48,Travel.Foot,out var goal,12) &&
                game.Move(group,goal),"Drone team refused movement");
            for (int i=0;i<100 && team.AwaitingOrder(group);i++)
            {
                Require(group.FlightState!=DroneState.Recalling && game.DronePose(group,1,out start),"Recalled before the word had arrived");
                game.Tick();
            }
            Require(group.FlightState==DroneState.Recalling && game.DronePose(group,0,out var previousPose) &&
                (previousPose-start).sqrMagnitude<.001f,"Recall jumped between frames");
            Require(!group.Scouting && !game.DroneSees(team,visitor.Leader),"Drone kept scouting after recall");
            bool moved=false, landed=false;
            for (int i=0;i<600+2*up && !group.Scouting;i++)
            {
                if (group.FlightState==DroneState.Recalling) CheckTransfer(false);
                game.Tick();
                if (team.Flight==0 && team.PreviousFlight>0)
                    landed=Mathf.Abs(height-VehicleLibrary.DroneReleaseHeight)<.05f && !game.DronePose(group,1,out _) &&
                        team.RotorTurns-team.PreviousRotorTurns<cruiseTurns;
                moved |= team.Leader.Walking;
            }
            Require(landed && moved && group.Scouting,$"Team failed to land, move and resume scouting: landed {landed}, at {height:F2} m, moved {moved}, {group.FlightState}, flight {team.Flight}");

            CaptureChecks.DroneOnly();
            var first=CheckDroneRange();
            var second=CheckDroneRange();
            Require(first.Key==second.Key && first.Position.Equals(second.Position) && first.At==second.At,
                "Identical drone sweeps reported different contacts");
        }

        static void EnemyDrone()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,thornFaction:Faction.China));
            game.StageEncounter(0);
            var at=(game.Company.Yard+game.Rival.Yard)*.5f;
            var scout=game.StageCheck(-1,Role.Drone,at);
            game.AdvanceTicks(CheckStage.DroneUp);
            var patrol=game.Desk(-1).Units[scout.Id];
            Require(game.DronePose(patrol,1,out var point),"Enemy scout never launched");
            var watch=game.StageCheck(1,Role.Line,at);
            var banter=new FieldBanter(game,null);
            var group=game.OwnGroups[watch.Id];
            var calls=new System.Collections.Generic.List<RadioCall>();
            game.OwnDesk.Net.Sent+=calls.Add;
            var seen=new System.Collections.Generic.List<(Vector3 point,Faction equipment,float yaw,Vector2 lean)>();
            var heard=new System.Collections.Generic.List<Vector3>();
            void Sample(float range,int visual,int audio,bool air=false)
            {
                foreach (var p in watch.People) p.Position=point.Ground()-Vector2.right*range;
                var before=game.StateHash();
                game.VisibleEnemyDrones(1,air,seen);
                game.AudibleEnemyDrones(1,heard);
                if (!air) Require(banter.QuietSquad(group)==(visual+audio==0),"Small talk disagrees with the watch at "+range);
                Require(seen.Count==visual && heard.Count==audio && game.StateHash()==before,
                    "Drone observation retained a contact, leaked sound or changed the battle at "+range);
            }
            Sample(30,1,1);
            Require(seen[0].equipment==Faction.China && seen[0].point==point && heard[0]==point &&
                Mathf.Abs(Mathf.DeltaAngle(seen[0].yaw,scout.DroneYaw))<.01f,"Observed the pilot instead of the aircraft");
            Sample(30,0,1,true);
            // On flat ground a rotor now falls silent while still in view.
            float reach=Laws.HearingRange(Skirmish.DroneDb,Laws.QuietDb);
            float height=(point.y-watch.Leader.EyeHeight(game.Map))/Person.FootScale;
            float edge=Mathf.Sqrt(reach*reach-height*height);
            Sample(edge-1,0,1,true);
            Sample(edge+1,0,0,true);
            Sample(edge-1,1,1);
            Sample(edge+1,1,0);
            Sample(159,0,0);
            Sample(161,0,0);
            foreach (var p in watch.People) p.FireUntil=game.Ticks+1;
            Sample(30,1,0);
            var log=game.Desk(1).Log;
            int before=log.Count;
            game.Sweep(scout,game.RadioFor(-1));
            Require(log.Count==before && calls.Count==0,"A masked rotor was reported");
            foreach (var p in watch.People) p.FireUntil=game.Ticks;
            Sample(30,1,1);
            var listeners=Enum.GetValues(typeof(Faction)).Cast<Faction>().Select(army =>
                (army,voices:new SquadVoices(game,null,VoiceBank.Load(army)))).ToArray();
            game.Sweep(scout,game.RadioFor(-1));
            game.Sweep(scout,game.RadioFor(-1));
            Require(log.Count==before+1 && log[0].Unit==watch.Id && !log[0].Position.HasValue,
                "Drone call repeated, gave away a position or missed the listener");
            Require(calls.Count==1 && calls[0].Say==Say.Overhead && calls[0].Unit==watch.Id,"Expected one warning from the listener");
            foreach (var (army,voices) in listeners)
            {
                SquadVoices.Turn warning=null;
                voices.Aired=turn => warning=turn;
                for (int i=0;i<40 && warning==null;i++) voices.Update(false,.05f);
                voices.Dispose();
                Require(warning!=null && warning.Call.Say==Say.Overhead && warning.Takes.Count==1 &&
                    warning.Caption.Length>0,army+" has no drone warning");
            }
            scout.Drone.Flight=0;
            Sample(30,0,0);
            var lookout=watch.People[^1];
            lookout.FireUntil=game.Ticks+1;
            Require(!banter.QuietSquad(group),"Squad chatted while another man fired");
            lookout.FireUntil=game.Ticks;
            game.OwnDesk.Incoming(watch,game.Ticks);
            Require(!banter.QuietSquad(group),"Squad chatted under a mortar warning");
            group.IncomingAt-=Group.FireQuietTicks;
            foreach (var engine in new[]{Role.Hauler,Role.BlackHawk})
            {
                Require(banter.QuietSquad(group),"Squad stayed on alert after the danger passed");
                lookout.Hear(new Sighting(901,game.Ticks,"Engine",at,Vector2.zero,engine));
                Require(!banter.QuietSquad(group),"Squad chatted while a man heard "+engine);
                lookout.Heard=null;
            }
        }

        static Sighting CheckDroneRange()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Drone,(game.Company.Yard+game.Rival.Yard)*.5f);
            game.AdvanceTicks(CheckStage.DroneUp);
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
            Require(radio.Backlog==1 && desk.PendingDroneReports.Count==1 && desk.PendingDroneReports.ContainsKey(edge.Key),
                "Sweep should report only the open contact inside the edge");
            Require(desk.Contacts.Count==0 && !team.LastDroneReport.HasValue,"Long-range report skipped the radio");
            radio.Advance(game.Ticks+100);
            Require(desk.Contacts.TryGetValue(edge.Key,out var report) && desk.Contacts.Count==1 &&
                report.Position==edge.Position && report.At==game.Ticks,"Wrong long-range report delivered");
            var obscured=new Sighting(hidden,game.Ticks,team.Call);
            desk.Receive(obscured,game.Ticks);
            edge.Die(game.Map,game.Ticks);
            hidden.Die(game.Map,game.Ticks);
            Require(desk.Contacts.ContainsKey(edge.Key),"A witnessed death skipped the radio");
            game.RadioFor(1).Advance(game.Ticks+100);
            desk.Receive(report,game.Ticks+100);
            Require(!desk.Contacts.ContainsKey(edge.Key) && desk.Contacts.ContainsKey(hidden.Key),
                "A late report restored a witnessed death or removed an unseen one");
            return report;
        }

        static void CheckOwnership(FieldHud hud,FieldGame field,Vale vale)
        {
            var portraits=new System.Collections.Generic.HashSet<Rect>();
            foreach (Role role in new[]{Role.Tank,Role.IFV,Role.Line,Role.Guard,Role.Specialist,Role.AntiArmor,Role.AirDefense})
            foreach (Faction equipment in Enum.GetValues(typeof(Faction)))
            {
                var picture=hud.PortraitSource(FieldHud.Picture(Profile.Roster[(int)role]),equipment);
                Require(picture.width>0 && picture.height>0 && portraits.Add(picture),
                    equipment+" has a missing or shared "+role+" portrait");
            }
            var rules=new MatchRules(BattleMode.Conquest,teamCount:4,thornFaction:Faction.Union,
                birchFaction:Faction.Union,flintFaction:Faction.Union);
            var game=new Skirmish(vale,rules);
            field.BindCheckMatch(game);
            foreach (var viewer in game.Armies)
            {
                game.Viewer=viewer.Side;
                Require(hud.EnemySlot(3)==0 && hud.EnemySlot(1)==1 && hud.EnemySlot(2)==2,
                    "Independent armies skipped a rival base");
                var town=new Town(game.Map,0);
                var fog=new Town.Observation(town,0);
                void Claim(int block,int side)
                {
                    var post=town.Block(block);
                    var vote=new Town.Presence();
                    vote.Add(side,post);
                    for (int i=0;i<=Town.Seconds;i++) post.Advance(vote);
                }
                Claim(0,viewer.Side);
                int need=fog.Required(viewer.Side);
                var own=FieldHud.TownVisibility(fog,viewer.Side);
                Claim(1,-viewer.Side);
                Require(need==2 && fog.Required(viewer.Side)==need && town.Held(viewer.Side)==1 &&
                    own=="No enemy seen" && FieldHud.TownVisibility(fog,viewer.Side)==own &&
                    FieldHud.TownVisibility(new Town.Observation(town,2),viewer.Side)=="You can't see all of it",
                    "a hidden street changed the town report or a visible rival stayed hidden");
                var memory=town.Known(viewer.Side);
                memory.See(1,town.Block(1),null,1);
                var old=town.Watched(viewer.Side,10*Production.TicksPerSecond);
                Require(old.Block(1)==null && FieldHud.TownVisibility(old,viewer.Side)=="You can't see all of it",
                    "a remembered rival was described as never seen");
                var colours=new System.Collections.Generic.HashSet<Color32>();
                var layout=hud.BeginReports(6);
                foreach (var army in game.Armies)
                {
                    if (army==viewer) continue;
                    int key=game.Teams(army.Side)[0].Leader.Key,side=game.ContactSide(key);
                    Require(side==army.Side && colours.Add(FieldHud.OpponentTint(side,viewer.Side,FieldHud.enemyMark)),
                        "Two opponents with identical equipment shared an icon colour");
                    hud.ReportCounter(ref layout,side,Vector2.zero).Add(key,5,true);
                    ref var same=ref hud.ReportCounter(ref layout,side,Vector2.one);
                    Require(same.Count==1 && same.First==key,"Nearby reports merged across armies or lost their own counter");
                }
                Require(layout.count==3 && game.ContactSide(int.MaxValue)==0,"Lost a rival or invented an owner");
                var scouts=hud.BeginReports(8);
                var squad=game.Teams(viewer.Side==1 ? -1 : 1).First(t=>t.People.Length>1);
                var (owner,number)=game.ContactUnit(squad.Leader.Key);
                for (int i=0;i<squad.People.Length;i++)
                {
                    var member=squad.People[i];
                    var id=game.ContactUnit(member.Key);
                    hud.MemberSign(ref scouts,id.side,id.unit,Vector2.right*200*i).Add(member.Key,0,true);
                }
                ref var sign=ref hud.MemberSign(ref scouts,owner,number,Vector2.zero);
                Require(scouts.count==1 && sign.Visible==squad.People.Length && owner==squad.Side && number==squad.Id,
                    "A dispersed squad split into several signs under one scout");
                hud.MemberSign(ref scouts,owner,number+1,sign.At).Add(1,0,true);
                hud.MemberSign(ref scouts,-owner,number,sign.At).Add(2,0,true);
                Require(scouts.count==3,"The scout merged different squads at the same spot");
                Require(colours.Add(FieldHud.OpponentTint(0,viewer.Side,FieldHud.enemyMark)),
                    "an unknown contact borrowed a rival's colour");
                Require(FieldHud.KnownBuilder(viewer.Side,viewer.Side,false) &&
                    !FieldHud.KnownBuilder(-viewer.Side,viewer.Side,false) &&
                    FieldHud.KnownBuilder(-viewer.Side,viewer.Side,true) && !FieldHud.KnownBuilder(0,viewer.Side,true),
                    "a fieldwork hid its own crew or revealed an unknown builder");
                var next=hud.BeginReports(1);
                ref var only=ref hud.ReportCounter(ref next,-viewer.Side,Vector2.zero);
                Require(next.count==1 && only.Count==0,"Expired reports left a stack behind");
                float near=FieldHud.Attention(DeskUpdate.UnderFire,0);
                Require(near>FieldHud.Attention(DeskUpdate.UnderFire,1) &&
                    near>FieldHud.Attention(DeskUpdate.UnderFire,0,.6f) &&
                    near<FieldHud.Attention(DeskUpdate.Killed,0) &&
                    FieldHud.Attention(DeskUpdate.None,0)>0,
                    "Urgency ties ignored distance, contact confidence or warning severity");
            }
            var paired=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4,pairs:true));
            field.BindCheckMatch(paired);
            var race=new Town(paired.Map,0);
            var voters=new Town.Presence();
            voters.Add(1,race.Block(0));
            for (int i=0;i<Town.Seconds;i++) race.Block(0).Advance(voters);
            var theirs=new Town(paired.Map,0);
            var corner=new Town.Presence();
            corner.Add(1,theirs.Block(2));
            for (int i=0;i<Town.Seconds;i++) theirs.Advance(false,true);
            for (int i=0;i<Town.Seconds;i++) theirs.Block(2).Advance(corner);
            foreach (var viewer in paired.Armies)
            {
                paired.Viewer=viewer.Side;
                string progress=hud.TownState(race,race.Live);
                Require(progress.Contains("1/2") && progress.StartsWith(field.ViewerAlliance==1 ? "Ours" : "Enemy") &&
                    !hud.TownState(race,new Town.Observation(race,0)).Contains("1/2"),
                    "The first flag went neutral, changed sides or exposed an unseen street");
                string inTheirs=hud.TownState(theirs,theirs.Live);
                Require(theirs.Owner==-1 && inTheirs.StartsWith(field.ViewerAlliance==1 ? "Ours 1/2" : "Ours 2/2"),
                    "The enemy's town did not say how far our capture has come");
                foreach (var army in paired.Armies)
                    Require((paired.Rules.Alliance(army.Side)==field.ViewerAlliance)==(paired.Relative(army.Side)==1),
                        "Town ownership disagreed with the friendly armies");
                int first=hud.EnemySlot(0),second=hud.EnemySlot(first+1);
                Require(first!=second && hud.EnemySlot(second+1)==first &&
                    paired.Relative(hud.EnemySite(first).Side)<0 && paired.Relative(hud.EnemySite(second).Side)<0,
                    "Enemy base cycle included an ally or missed an enemy");
                Require(hud.TwoScores && hud.ScoreArmy(0)==viewer && paired.Relative(hud.ScoreArmy(1).Side)<0,
                    "Town race did not put the viewer's alliance opposite its enemy");
            }
            race.Advance(true,true);
            Require(race.Contested && field.TownFight(race,new Town.Observation(race,0))==null &&
                field.TownFight(race,new Town.Observation(race,2))==race.BlockCenter(1),
                "The town flag directed the camera to an unseen street or missed the contested one");
            var guard=paired.OwnDesk.Units[0];
            guard.Position=race.BlockCenter(0);
            guard.UnderFire=true;
            guard.LastFireReport=paired.Ticks;
            Require(field.TownFight(race,new Town.Observation(race,2))==guard.Position,"The town flag missed its guard under fire");
            guard.LastFireReport-=Group.FireQuietTicks;
            Require(field.TownFight(race,new Town.Observation(race,0))==null,"An old call kept attracting the camera");
        }

        static void CheckActivity()
        {
            var vale=Vale.Load();
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var person=game.Sections(1)[0].Leader;
            var crew=new Group(0,"Crew",Role.Line,-1,1) {
                People=new[]{new PersonReport(person,20)}, Present=1, ReportedAt=20
            };
            Require(crew.DescribeActivity(out var detail)=="Idle" && detail==Group.ActivityDetail.Idle,
                "Ready team has no idle activity");
            crew.Issued++;
            crew.ApplyOrder(new OrderDetails {
                Kind=Intent.Move, Purpose=MovePurpose.Direct, Task="Relocate", Place="A1"
            },Vector2.one);
            Require(crew.Activity=="Sent to A1","Move summary depended on its label");

            var group=game.Groups[0];
            var root=new GameObject("Roster task check",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                var field=root.AddComponent<FieldGame>();
                field.BindCheckMatch(game);
                var hud=root.AddComponent<FieldHud>();
                hud.BindSupplyCheck(field);
                CheckOwnership(hud,field,vale);
                field.BindCheckMatch(game);
                object stepping=new PersonReport(person,20);
                void Set(string name,object value) => typeof(PersonReport).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).SetValue(stepping,value);
                Set("Duty",Duty.Moving);
                foreach (var (why,word) in new[]{ (OwnStep.Fire,"To fire"),(OwnStep.Look,"To look") })
                {
                    Set("Aside",why);
                    var stepper=new Group(0,"Crew",Role.Line,-1,1) { People=new[]{(PersonReport)stepping}, Present=1, ReportedAt=20, EnRoute=true };
                    foreach (int house in new[]{ -1,0 })
                    {
                        (stepper.Garrison,stepper.Held)=(house,house+1);
                        Require(hud.StripActivity(stepper)==word,$"A step of their own reads '{hud.StripActivity(stepper)}' on the tile, not '{word}'");
                    }
                }
                Require(field.Prefs.ReadingSeconds("The crew is moving · to the next building")==Mathf.Max(4,field.Prefs.Notices.Value) &&
                    field.Prefs.ReadingSeconds("Wait")==field.Prefs.Notices.Value,"Report duration ignored words or the player setting");
                crew.Reply=OrderReply.Short;
                Require(hud.ShowFailure(crew,"Stopped short",1) && !hud.ShowFailure(crew,"Stopped short",31),
                    "An unchanged order reply kept renewing its own alert");
                ++crew.Issued;
                Require(hud.ShowFailure(crew,"Stopped short",32),"A new order did not bring its own reply");
                crew.Acknowledged=crew.Issued;
                crew.Feedback="Stopped short";
                Require(hud.RosterWait(crew)==(crew.Feedback,true),"Stopped crew lost its reported reason");
                Require(FieldHud.StopReason(crew)==crew.Feedback,"Stopped unit sign lost its reply");
                ++crew.Issued;
                Require(FieldHud.StopReason(crew)==null,"An order in transit kept the previous refusal");
                crew.Acknowledged=crew.Issued;
                crew.Reply=OrderReply.Acknowledged;
                crew.ApplyOrder(new OrderDetails { Kind=Intent.Move, Pause=OrderPause.UnderFire },Vector2.one);
                Require(FieldHud.StopReason(crew)==crew.Activity,"Paused unit sign disagrees with its report");
                crew.ApplyOrder(new OrderDetails { Kind=Intent.Hold },Vector2.zero);
                Require(FieldHud.StopReason(crew)==null,"A deliberate hold kept the pause on the sign");
                Require(hud.RosterWait(crew).reason==null,"A deliberate hold called for another order");
                var caption=new FieldHud.WrappedLine();
                var description=Profile.Roster[(int)Role.Ambulance].Description;
                // Room for the whole sentence, then for little more than half of it.
                float whole=hud.Length(description,FieldHud.Letters.Body)+1, half=whole*.6f;
                var wide=caption.Fit(hud,description,whole);
                var narrow=caption.Fit(hud,description,half);
                Require(wide.second==null && narrow.second!=null && narrow.first+" "+narrow.second==description &&
                    caption.Fit(hud,description,whole)==wide,"Resizing lost words or kept a stale line break");
                // Both lines of the truck's fit at full size only when it breaks at the right space.
                var truck=Profile.Roster[(int)Role.Hauler].Description;
                float tight=Enumerable.Range(1,truck.Length-2).Where(i => truck[i]==' ')
                    .Min(i => Mathf.Max(hud.Length(truck.Substring(0,i),FieldHud.Letters.Body),hud.Length(truck.Substring(i+1),FieldHud.Letters.Body)))+1;
                var split=caption.Fit(hud,truck,tight);
                Require(split.second!=null && split.first+" "+split.second==truck &&
                    caption.Fit(hud,split.first,tight).second==null && caption.Fit(hud,split.second,tight).second==null,
                    "Truck description dropped words or shrank a line unnecessarily");
                string ReadLine(bool waiting)
                {
                    var line=hud.TaskLine(group,1000f,out bool attention);
                    Require(attention==waiting,$"Wrong attention state for {line}");
                    return line;
                }
                void AwaitReply()
                {
                    Require(game.Wait(()=>!group.Pending,5),"Crew did not reply to "+group.Task);
                }

                int reported=group.ReportedAt;
                group.PinnedDown=true;
                hud.ReadUnit(group.Id,1,false);
                var warning=hud.tracks[group.Id].Warning;
                group.ReportedAt+=Production.TicksPerSecond;
                hud.ReadUnit(group.Id,31,false);
                Require(warning.until<31 && hud.tracks[group.Id].Warning==warning && hud.SignalBadge(group)=="pinned",
                    "A roll call renewed a warning or lost its unit mark");
                group.PinnedDown=false;
                hud.ReadUnit(group.Id,32,false);
                group.PinnedDown=true;
                hud.ReadUnit(group.Id,33,false);
                Require(hud.tracks[group.Id].Warning.until>33 && hud.tracks[group.Id].Warning.at==group.ReportedAt,
                    "A second pin was silent");
                group.PinnedDown=false;
                group.ReportedAt=reported;
                hud.ReadUnit(group.Id,34,false);
                Require(!group.ActiveOrder && ReadLine(false)==group.Activity,"Idle crew showed an order");
                Require(hud.NextWaiting(null)==group && hud.NextWaiting(group)==game.Groups[1] &&
                    hud.NextWaiting(game.Groups[^1])==group,"Waiting units did not cycle in roster order");
                var smoke=FieldGame.OrderRow.Of(Action.FieldPick);
                field.Selection.Add(group);
                Require(smoke.Blocked(field,(int)FieldOp.Smoke)==null &&
                    FieldGame.OrderRow.Of(Action.Tempo).Blocked(field,0)==null,"A rifle squad lost its ground orders");
                field.Selection.Add(game.Groups[1]);
                Require(smoke.Blocked(field,(int)FieldOp.Smoke)==null,"Nobody of two selected units went to throw smoke");
                field.Selection.Clear();
                field.Selection.Add(game.OwnGroups.First(g=>!g.Stats.Human));
                Require(!string.IsNullOrEmpty(smoke.Blocked(field,(int)FieldOp.Decoy)),"A point order nobody can do failed without a reason");
                field.Selection.Clear();
                group.Wounded=1;
                Require(group.Activity=="Injured" && hud.NextWaiting(null)==group,
                    "Injury on the card hid an available group from the waiting key");
                group.Wounded=0;
                var goal=new Vector2(91,108);
                Require(game.Move(group,goal) && group.Pending,"Move did not await a reply");
                Require(hud.NextWaiting(null)==game.Groups[1],"A pending move still asked for orders");
                string pending=ReadLine(true);
                Require(pending.Contains("Waiting for an answer") && pending.Contains(group.Activity),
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
                field.BindCheckMatch(district);
                var carrier=district.StageCheck(1,Role.IFV,district.Map.Yard);
                var vehicle=district.Groups[carrier.Id];
                int load=vehicle.Stats.StoresFor(vehicle.Equipment),freight=vehicle.Stats.Cargo;
                carrier.Reserve=freight;
                carrier.Leader.Ammo=0;
                district.Headquarters.ReportNow(1,carrier);
                Require(load>0 && freight>0 && hud.VehicleAmmo(vehicle)==(0,load) &&
                    hud.SelectedSupply(vehicle)==(freight,freight),"Full cargo hid an empty gun");
                carrier.Reserve=0;
                carrier.Leader.Ammo=load;
                Require(hud.VehicleAmmo(vehicle)==(0,load),"A refill appeared before its report");
                district.Headquarters.ReportNow(2,carrier);
                Require(hud.VehicleAmmo(vehicle)==(load,load) && hud.SelectedSupply(vehicle)==(0,freight),
                    "An empty hold hid a reloaded gun");

                var team=Profile.Roster[(int)Role.AntiArmor];
                var guards=Profile.Roster[(int)Role.Guard];
                var rifles=Profile.Roster[(int)Role.Line];
                foreach (Faction faction in Enum.GetValues(typeof(Faction)))
                {
                    var kit=InfantryKit.For(faction);
                    string offer=hud.UnitDescription(guards,faction);
                    string firstGun=FieldHud.IssuedWeapon(guards,faction,0);
                    string secondGun=FieldHud.IssuedWeapon(guards,faction,3);
                    Require(offer.Contains(firstGun) && offer.Contains(secondGun) &&
                        firstGun==kit.Weapon(Role.Guard,Role.Guard,0).Name && secondGun==kit.MachineGun.Name,
                        $"The {faction} guard offer lost an issued weapon");
                    string antiTank=hud.UnitDescription(team,faction);
                    Require(FieldHud.IssuedWeapon(team,faction,0)==kit.Launcher.Name && team.Member(0,faction).StoresFor(faction)>0 &&
                        antiTank.Contains(FieldHud.IssuedWeapon(team,faction,0)) &&
                        antiTank.Contains(FieldHud.IssuedWeapon(team,faction,1)) && FieldHud.IssuedWeapon(team,faction,2)==kit.Rifle.Name,
                        $"The {faction} launcher or escort disagrees with the roster");
                    var air=Profile.Roster[(int)Role.AirDefense];
                    Require(FieldHud.IssuedWeapon(air,faction,0)==air.NameFor(faction) &&
                        FieldHud.IssuedWeapon(air,faction,1)==kit.Rifle.Name,
                        $"The {faction} air defence team lost its launcher or escort");
                    string line=hud.UnitDescription(rifles,faction);
                    Require(line.Contains(kit.Sight) && line.Contains(kit.Rifle.Name) &&
                        FieldHud.IssuedWeapon(rifles,faction,5)==(kit.SquadGun??kit.Rifle).Name &&
                        line.Contains((kit.SquadGun??kit.Rifle).Name),"Rifle offer and squad gun disagree for "+faction);
                    Require(FieldHud.IssuedWeapon(rifles,faction,4)==kit.Rifle.Name && !line.Contains(kit.LightLauncher.Name),"Rifle offer advertised a launcher for "+faction);
                }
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

                var evacuation=new Skirmish(vale,new MatchRules(BattleMode.Holdout,versus:true));
                field.BindCheckMatch(evacuation);
                string collect=hud.MissionOrder();
                evacuation.Viewer=-1;
                string intercept=hud.MissionOrder();
                for (int i=0;i<Town.Seconds;i++) evacuation.Wells.Advance(false,true);
                string defending=hud.MissionOrder();
                evacuation.Viewer=1;
                Require(evacuation.PickupDenied && defending!=intercept && hud.MissionOrder()!=collect &&
                    hud.MissionOrder()!=defending,"A held pickup needs a different order for each side");
                evacuation.StageLastEvacuation();
                var truckReport=evacuation.Groups[evacuation.EvacuationTruck];
                var driver=evacuation.Sections(1)[truckReport.Id];
                string returning=hud.MissionOrder();
                driver.Leader.Crew.Disabled=true;
                Require(returning.Contains(truckReport.Call) && hud.MissionOrder()==returning,
                    "Evacuation order used damage before the truck reported it");
                evacuation.Headquarters.ReportNow(1,driver);
                string grid=evacuation.Map.Size.Grid(truckReport.Position);
                Require(hud.MissionOrder().Contains(grid) && hud.TaskLine(truckReport,260,out _).Contains(grid),
                    "Stranded group and truck did not report the same rescue point");
                evacuation.Viewer=-1;
                Require(field.EvacuationCarrier==null && hud.MissionOrder()==intercept && !hud.MissionOrder().Contains(grid),
                    "The defender still saw a blocked pickup or learned the stranded truck's position");
                evacuation.Viewer=1;
                driver.Leader.Crew.Disabled=false;
                evacuation.Headquarters.ReportNow(2,driver);
                Require(hud.MissionOrder()==returning,"Repair did not restore the evacuation destination");
                evacuation.StageLastEvacuation();
                Require(field.EvacuationCarrier==evacuation.Groups[evacuation.EvacuationTruck] &&
                    field.EvacuationCarrier!=truckReport && !hud.TaskLine(truckReport,260,out _).Contains("aboard"),
                    "The previous truck kept the evacuees after the carrier changed");
                CheckLauncherReport(field,hud);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckLauncherReport(FieldGame field,FieldHud hud)
        {
            var layout=CheckTerrain.Flat();
            layout.props=new[]{new Vale.Prop { model="PostOffice",x=210,z=211,size=1,radius=4 }};
            var game=new Skirmish(layout);
            field.BindCheckMatch(game);
            var team=game.StageCheck(1,Role.AirDefense,new Vector2(180,211));
            var helicopter=game.StageCheck(-1,Role.Apache,new Vector2(240,211));
            var group=game.Groups[team.Id];
            game.Headquarters.ReportNow(1,team);
            string Status(float height,Vector2 point) => hud.FireStatus(group,helicopter.Leader.Key,helicopter.Vehicle,point,height);
            var at=helicopter.Leader.Position;
            Require(Status(0,at).Contains("on the ground") && Status(.1f,at)=="Something is in the missile's way" &&
                Status(60,at)=="Can't see the target","Missile hint ignored reported altitude or the roof");
            var gun=group.Reports[0];
            Require(Status(60,gun.Aperture+Vector2.right*(gun.WeaponRange+1)).Contains("Out of range"),
                "Missile hint ignored reported launcher reach");
            // While something for the launcher is known to be near, whoever serves it leaves people to the others.
            string Foot(bool called) { team.Leader.LauncherCalled=called; return hud.FireStatus(group,-1,null,at); }
            Require(game.SetPosture(group,Stance.Prone) && Status(60,at).Contains("Lying down") &&
                Foot(true)=="Only the riflemen can fire · Can't see the target" && Foot(false)=="Can't see the target" &&
                game.SetPosture(group,null) && Status(60,at)=="Can't see the target",
                "Prone order must lower only the launcher until automatic stance resumes");
            team.Leader.BlastAmmo=0;
            Require(Status(60,at)=="Can't see the target","Unreported ammunition change leaked into aim help");
            game.Headquarters.ReportNow(2,team);
            Require(Status(60,at)=="Out of ammo","Launcher stayed ready after reporting an empty tube");
        }

        static void CheckTrenchReports(Skirmish game,FieldHud hud)
        {
            var (team,group)=game.Stage(1,Role.Sniper,game.Map.Yard);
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
                game.Headquarters.ReportNow(tick,team);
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

        static void CheckTargets()
        {
            var map=Vale.Load();
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,alderFaction:army));
                foreach (var unit in Profile.Orders)
                {
                    if (!game.Company.Offers(unit)) continue;
                    var card=FieldHud.Targets.Of(unit,army);
                    if (unit.OtherKit==null && unit!=Profile.Find(unit.Family))
                    {
                        Require(card.Count==0,"Unarmed transport claims a weapon");
                        continue;
                    }
                    var team=game.StageCheck(1,unit,game.Map.Yard);
                    var group=game.Desk(1).Units[team.Id];
                    void Report(int tick)
                    {
                        foreach (var p in team.People) team.LocalReports[p.Slot]=new PersonReport(p,tick);
                        game.Headquarters.ReportNow(tick,team);
                    }
                    FieldHud.Targets Selected() => FieldHud.Targets.Of(unit,army,group);
                    Report(1);
                    Require(card.Equals(Selected()),$"{army} {unit.Family} changes targets between Recruit and selection");
                    if (unit.Helicopter)
                    {
                        var pilot=team.Leader;
                        pilot.Crew.FlaresSpent=VehicleCrew.FlareLoad;
                        Require(FieldHud.FlaresLeft(group)==VehicleCrew.FlareLoad,"Flares changed before the crew reported");
                        Report(2);
                        Require(FieldHud.FlaresLeft(group)==0,"Empty flare dispenser still shows a burst");
                        int stores=VehicleCrew.FlareCost*VehicleCrew.FlareLoad;
                        pilot.ReloadVehicle(ref stores,stores);
                        Require(FieldHud.FlaresLeft(group)==0,"Refilled flares appeared before the crew reported");
                        Report(3);
                        Require(FieldHud.FlaresLeft(group)==VehicleCrew.FlareLoad,$"{army} {unit.Family} missed flare refill");
                    }
                    if (unit.Family==Role.Line)
                        Require(card.Foot==FieldHud.Effect.Full && card.Air==0 && card.Armor==0,
                            "A rifle squad was offered as an anti-tank or air-defence team");
                    if (unit.Family==Role.Tank)
                    {
                        team.Leader.Ammo=team.Leader.BlastAmmo=0;
                        Report(2);
                        var guns=Selected();
                        Require(guns.Foot!=0 && guns.Air==0 && guns.Building==0,
                            "An empty cannon should leave the loaded machine guns, but no shell for a building");
                    }
                    if (unit.AntiTankLauncher)
                    {
                        var tank=Profile.Find(Role.Tank).VehicleFor(Faction.Union);
                        int needed=Mathf.CeilToInt((float)tank.Durability/Shot.HullDamage(Weapon.Launcher,0,false,
                            Role.Tank,tank,true,false,launcher:LauncherSpec.For(army,unit.Family)));
                        team.Leader.BlastAmmo=needed-1;
                        Report(2);
                        Require(Selected().Armor==FieldHud.Effect.Limited,"Short of a full tank's damage");
                        team.Leader.BlastAmmo++;
                        Report(3);
                        Require(Selected().Armor==FieldHud.Effect.Full,"Enough shots to disable a tank");
                    }
                    if (unit.Family==Role.Mortar) Require(card.Armor==FieldHud.Effect.Limited,"Mortar overstated against armour");
                    if (!unit.Raid)
                    {
                        Require((card.Air!=0)==unit.GuardsAirspace,$"{army} {unit.Family} air defence sign disagrees with the commander");
                        continue;
                    }
                    var load=FieldHud.RaidKit(group);
                    Require(load.rockets==team.People.Sum(p=>unit.ShoulderFor(army,p.Slot)?.Air==false ? p.BlastAmmo : 0) &&
                        load.missiles==1 && load.charges==1 && group.Member(load.gunner).Family==Role.Guard &&
                        group.Member(load.marksman).Family==Role.Sniper,"Special team strip lost issued equipment");
                    Require(card.Armor==FieldHud.Effect.Limited && card.Count==4 && card.Air==FieldHud.Effect.Full,"Special team is missing part of its kit");
                    foreach (var p in team.People)
                    {
                        for (int key=0;key<FieldView.Individual.Faces;key++)
                            Require(FieldView.Individual.Head(key,army,p.Slot)<FieldView.Individual.Faces,
                                "A special forces portrait crossed into another army");
                        p.BlastAmmo=0;
                    }
                    team.ChargeSpent=true;
                    Require(Selected().Equals(card),"Card read past the last radio report");
                    Report(2);
                    var spent=Selected();
                    Require(FieldHud.RaidKit(group)==(0,0,0,load.gunner,load.marksman),"Strip still shows spent special equipment");
                    Require(spent.Armor==0 && spent.Building==0 && spent.Air==0 && spent.Foot!=0,
                        "Spent launchers or charge still advertised, or the rifles disappeared");
                    foreach (var p in team.People) p.BlastAmmo=unit.ShoulderLoad(army,p.Slot);
                    team.ChargeSpent=false;
                    Report(3);
                    Require(Selected().Equals(card) && FieldHud.RaidKit(group)==load,"Resupply did not restore the target signs");
                }
            }
        }

        static void CheckOrderDrawer(Skirmish game,FieldHud hud)
        {
            OrderTargets(game,hud);
            // Every national offer keeps its name and its team at 844 × 390. A long name breaks at a space.
            hud.CheckReading(new Vector2(844,390),1,96);
            var tile=hud.column.Slot(0);
            float text=hud.Tall(FieldHud.Letters.Small);
            Require(tile.height>=3.2f*text+40,"No room for the team on a compact recruit card");
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var army=new Force(1,game.Map.Yard,"HQ",0,faction);
                foreach (var unit in Profile.Orders)
                {
                    if (!army.Offers(unit)) continue;
                    string name=unit.NameFor(faction);
                    string caption=FieldHud.CardName(unit,name);
                    float wide=caption.ToUpperInvariant().Split(' ').Max(word=>hud.Length(word,FieldHud.Letters.Small));
                    Require(wide<=tile.width-8 && caption.Split(' ').Length<=3,$"{faction} cannot write {caption} on a recruit card: {wide:0} of {tile.width:0}");
                }
            }
            var f=game.Company;
            var plan=Blueprint.Of(Works.Clinic);
            var house=game.Map.Structures.Find(b=>b.CanAdapt && b.AcceptsWork(plan.Type));
            game.StageCheck(1,Role.Line,house.Door);
            f.Supplies=plan.ConversionCost;
            f.Personnel=0;
            Require(hud.BuildQuote(plan).conversion is { Missing:MissingResource.Personnel } && game.RefitError(house,plan.Type)==null,
                "Conversion quote hid the missing staff, or refused to wait for it");
            f.Personnel=1;
            Require(hud.BuildQuote(plan) is ({ Shortage:true },{ Success:true }) && game.Refit(house,plan.Type).Error==null &&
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
            f.Supplies=1000;
            f.Personnel=30;
            Require(game.Enqueue(Role.Hauler)==null,"Missing home truck");
            game.SetBase(f.Sites.IndexOf(forward));
            Require(game.Enqueue(Role.Hauler)==null && game.Enqueue(Role.Hauler,true)==null,"Missing parallel trucks");
            int truck=(int)Role.Hauler;
            hud.ReadProduction();
            var trucks=hud.ManualOrders(Profile.Roster[truck]);
            Require(trucks.count==2 && trucks.first==f.Queue[0] && trucks.last==f.Queue[1],
                "The card's count, first clock and latest refund did not follow the two field trucks");
            f.Sites[0].Lost=true;
            hud.ReadProduction();
            Require(hud.ManualOrders(Profile.Roster[truck])==trucks,"Losing the main base displaced the forward base's refund");
            f.Sites[0].Lost=false;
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
            hud.ReadProduction();
            trucks=hud.ManualOrders(paid.Stats);
            Require(f.Supplies==before+quote.price && hud.RecruitQuote(paid.Stats).depth==0 &&
                trucks.count==1 && trucks.first==f.Queue[0] && hud.RefundFor(truck,false)==trucks.first.Ticket,
                "Refund changed the paid price or counted another base's orders");

            f.Supplies=500;
            var clinic=game.Prebuild(Works.Clinic);
            Require(clinic!=null && game.Enqueue(Role.Medic)==null,"Could not order independent medics");
            var manual=f.Queue[^1];
            Require(game.Wards.Request(clinic,true)==null && game.Wards.Of(clinic).Order!=null,
                "Medbay did not order its own team");
            hud.ReadProduction();
            Require(hud.RefundFor((int)Role.Medic,false)==manual.Ticket,"Medic card would end a medbay request");
            game.CancelProduction(f.Queue.IndexOf(manual));
            hud.ReadProduction();
            Require(hud.RefundFor((int)Role.Medic,false)==0 && game.Wards.Of(clinic).Order!=null,
                "Medic card retained a refund for automatic staffing");

            // Availability changes when a pad is attacked, even without a debit,
            // a deployment-base switch or a change in the number of open slots.
            var helicopter=Profile.Roster[(int)Role.BlackHawk];
            var pad=game.Prebuild(Works.Helipad);
            Require(pad!=null,"No room for recruitment helipad");
            f.Supplies=f.UnitCost(helicopter.Family);
            f.Personnel=f.UnitPersonnel(helicopter.Family);
            var air=hud.RecruitQuote(helicopter);
            Require(air.result.Success && air.source==pad && game.Enqueue(helicopter)==null && f.Queue[^1].Source==pad,
                "Helicopter quote or payment went to the ground deployment base");
            hud.ReadProduction();
            int ticket=f.Queue[^1].Ticket;
            pad.Capture=.5f;
            Require(hud.RecruitQuote(helicopter).source==null && hud.RefundFor(helicopter.OrderId,false)==ticket,
                "An attacked pad accepted new orders or lost its existing ticket");
            pad.Capture=0;
            game.CancelProduction(f.Queue.Count-1);
            hud.ReadProduction();
            air=hud.RecruitQuote(helicopter);
            Require(air.result.Success && air.source==pad && air.depth==0 && hud.RefundFor(helicopter.OrderId,false)==0,
                "Resuming service and refunding did not reopen the helicopter offer");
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
            game.Wait(()=>patrol.Scouting,15);
            var team=game.StageCheck(f.Side,Role.Mortar,spot.Value+Vector2.right*12);
            var group=desk.Units[team.Id];

            // StageCheck suppresses Thorn's routine reports. Hold back the
            // release so headquarters still sees two teams on duty.
            game.AdvancePoseClock();
            team.Mission=new FireMission();
            desk.ReportNow(game.Ticks,team);
            desk.ReportNow(game.Ticks,drone);
            team.Mission=null;
            var free=new RollCall(team,game.Ticks+1);
            Require(patrol.Scouting && group.OnMission && !patrol.ActiveOrder && !group.ActiveOrder,
                "Expected two stationary teams on duty");
            game.Complete(new Assignment { Side=f.Side, Type=Works.Bunker, Start=spot.Value, End=spot.Value });
            var bunker=game.Structures[^1];
            game.Tick();
            // They make room for the new bunker first. Nobody on his way is free for a post.
            Require(game.Wait(()=>!team.MembersInTransit,20),"The team never settled beside the new bunker");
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
            Require(group.Activity=="No report yet","Unreported crew labelled as casualties");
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
            // He goes on bleeding while he is carried, and the card says how long he has.
            var well=new PersonReport(point,26);
            Require(down.AidSeconds>0 && down.AidPercent==50 && FieldHud.Status(down)=="Carried" &&
                well.AidPercent==0 && well.AidSeconds==0,"Care changed an old packet or failed to reset after recovery");
            point.Health=Condition.Dead;
            var fallen=new PersonReport(point,27);
            Require(!fallen.OnField && FieldHud.Status(fallen)=="KIA","Death retained a live status or field target");

            var forward=new Site { Type=Works.ForwardBase, Ammo=120 };
            Require(game.ReportedStores(forward)<0,"Missing stock report read as current");
            forward.Reported=24;
            Require(game.ReportedStores(forward)==24,"Remote stores bypassed the radio");
            // The original site is standing: a retake is invisible until reported.
            game.Headquarters.BaseReport(0,game.Rival.Yard,false,100);
            Require(game.ReportedTaken(game.Foe,0),"Unseen retake revealed on the command map");
            game.Headquarters.BaseReport(0,game.Rival.Yard,true,101);
            Require(!game.ReportedTaken(game.Foe,0),"New report did not restore the site");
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
                game.AdvanceTicks(seconds*Production.TicksPerSecond);
                game.Viewer=viewer;
            }
            // Leave the final second of each claim to the normal capture rules.
            const float step=1f/Site.CaptureSeconds;
            void Take()
            {
                site.Capture=1-step;
                Advance(1);
                Require(site.Lost && game.ReportedTaken(game.Foe,index),type+" capture missed the observing desk");
            }

            Visit(viewer);
            int due=game.OwnDesk.Units[0].OrderDue;
            Advance(1);
            Require(site.Reporting && !site.Seen,type+" discovery bypassed the radio");
            Require(game.OwnDesk.Units[0].OrderDue==due,type+" discovery changed the order countdown");
            Advance(3);
            Require(site.Seen && !game.ReportedTaken(game.Foe,index) && !game.OwnDesk.KnownBases.ContainsKey(index),
                type+" missing or classified as a FOB");
            Take();
            foreach (bool takeAgain in new[]{true,false})
            {
                Visit(-viewer);
                site.Capture=step;
                Advance(2);
                Require(!site.Lost && !site.Reporting && game.ReportedTaken(game.Foe,index),type+" revealed a hidden retake");
                Visit(viewer);
                int returned=game.Ticks;
                Advance(1);
                Require(site.Reporting && game.ReportedTaken(game.Foe,index),type+" skipped the delayed return sighting");
                if (takeAgain)
                {
                    Take();
                    Require(site.Reporting,type+" sighting arrived before the second capture");
                }
                Advance(3);
                bool announced=game.OwnDesk.Log.Exists(d=>d.Position==at && d.ObservedAt>returned && d.At>d.ObservedAt);
                Require(!site.Reporting && game.ReportedTaken(game.Foe,index)==takeAgain && announced!=takeAgain &&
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
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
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
            Require(!game.FriendlyMotion(card,1,.5f).Shouldered,"A casualty was carried before anybody lifted him");
            helper.StagePickup(game.Ticks,0);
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
            var order=new Production(null,null) { Fleet=true };
            const int hz=Production.TicksPerSecond;
            Require(order.DurationTicks==Production.ConvoySeconds*hz && order.RefundIn(0)==-1,"Unblocked convoy refund clock");
            order.BlockedSince=100;
            int refund=order.BlockedSince+Production.RefundSeconds*hz;
            Require(order.RefundIn(order.BlockedSince)==Production.RefundSeconds &&
                order.RefundIn(refund-1)==1 && order.RefundIn(refund)==0,
                "Blocked queue refund clock expired at the wrong tick");
            var schedule=new DeliverySchedule(home);
            int announced=schedule.FollowingGap;
            for (int i=0;i<(DeliverySchedule.First+10)*hz;i++) schedule.Advance();
            int opening=schedule.GapAfter(1);
            Require(announced==opening && schedule.Remaining==announced-10,"Opening convoy interval disagreed with the delivery");
            Require(schedule.FollowingGap==schedule.GapAfter(2),"Announced another opening load after the second truck");
            float progress=schedule.CycleProgress;
            schedule.Fleet=2;
            Require(Mathf.Approximately(progress,10f/opening) && schedule.CycleProgress==progress &&
                schedule.Remaining==opening-10,"Fleet change moved a delivery already scheduled");
            for (int i=0;i<(opening-10)*hz;i++) schedule.Advance();
            Require(schedule.Deliveries==2 && schedule.Truck==2 && schedule.CycleProgress==0 && schedule.Remaining==schedule.Interval,
                "Next delivery missed the fleet upgrade");

            int due=(DeliverySchedule.First+opening)*hz;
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

        // The page under the tabs, for every tab of every army, in the smallest window and in the usual ones.
        static void OrderTargets(Skirmish game,FieldHud hud)
        {
            static bool Fits(Rect area,Rect target) => target.width>0 && target.height>0 &&
                target.xMin>=area.xMin && target.xMax<=area.xMax && target.yMin>=area.yMin && target.yMax<=area.yMax;

            foreach (var (width,height) in new[]{ (844,390),(1170,676),(1280,720),(1366,768),(1440,900),(1512,982),(1920,1080) })
            foreach (float dpi in new[]{96f,227f})
            {
                hud.CheckReading(new Vector2(width,height),1,dpi);
                var column=hud.column;
                var screen=new Rect(0,0,hud.w,hud.h);
                var score=new Rect((hud.w-hud.ScoreWidth)*.5f,0,hud.ScoreWidth,FieldHud.Edge);
                Require(Fits(screen,column.Numbers) && Fits(screen,column.Tabs) && Fits(screen,column.Map) && !column.Map.Overlaps(column.Tabs) &&
                    !column.Tabs.Overlaps(column.Numbers) && score.xMax<column.Numbers.x,$"The column left the {width}×{height} window or covers the score");
                float last=0;
                for (int tab=0;tab<5;tab++)
                {
                    var cell=hud.TabCell(column.Tabs,tab);
                    Require(cell.width*hud.Scale>=32 && cell.x>=column.Tabs.x+last-.01f && cell.xMax<=column.Tabs.xMax+.01f,"A tab is too small or covers its neighbour");
                    last=cell.xMax-column.Tabs.x;
                }
                foreach (int count in new[]{5,7,11,12})
                {
                    if (column.Folds && count==12) continue; // its last place belongs to the base
                    bool kits=count==11;
                    var page=column.Page(count,kits);
                    Require(Fits(screen,page) && page.y>=column.Tabs.yMax && page.width==column.Tabs.width,$"The {count} orders leave the {width}×{height} window");
                    var foot=column.Foot(count,kits);
                    var row=column.Kits(count,0);
                    if (kits) Require(Fits(column.Folds?screen:page,row) && row.height*hud.Scale>=32 && !row.Overlaps(foot),
                        "Kit choices clipped or under the base at "+width);
                    Require(Fits(page,foot) && foot.height*hud.Scale>=32,"No room for the base and the way out");
                    for (int i=0;i<count;i++)
                    {
                        var slot=column.Slot(i);
                        Require(Fits(page,slot) && slot.height*hud.Scale>=32 && slot.width*hud.Scale>=32 && !slot.Overlaps(foot),"Order target clipped, or under the foot of the page");
                        if (kits) Require(!row.Overlaps(slot),"Kit chooser covered an order");
                        for (int j=0;j<i;j++) Require(!column.Slot(j).Overlaps(slot),"One order covers another");
                    }
                }
            }
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var army=new Force(1,game.Map.Yard,"HQ",0,faction);
                for (int tab=2;tab<5;tab++)
                    Require(FieldHud.Offers(army,tab)<=(FieldHud.Column.Across*FieldHud.Column.Rows)-1,$"{faction} has more to offer than a page has places");
            }
        }

        public static void Run()
        {
            // Equal prices. One army earns four times as much per unit despite fielding half as many.
            var prices=Profile.Measured((100,1,400),(100,2,200),(100,2,200),(100,2,200));
            Require(prices==(200,70,70,70),"Each quote must use the other three pre-trial returns per delivery");
            Require(Profile.Measured((100,1,10),(115,2,20),(115,3,30),(115,4,40)).us==100,
                "The threshold excludes an exact 15% difference");
            OwnKit();
            DistrictOrders();
            PadFootprint();
            MountedOrders(Vale.Load());
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            f.Personnel=50;
            var roles=new[]{ Role.Tank, Role.IFV, Role.AFV };
            f.Supplies=f.UnitCost(Role.Line);
            foreach (var role in roles) f.Supplies+=f.UnitCost(role);
            Require(Profile.Roster.Length==Enum.GetValues(typeof(Role)).Length,"Missing profile");
            var raid=Profile.Roster[(int)Role.Specialist];
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var kit=InfantryKit.For(army);
                for (int slot=0;slot<raid.Members;slot++)
                {
                    var member=raid.Member(slot,army).Family;
                    var weapon=kit.Weapon(raid.Family,member,slot);
                    var regular=member==Role.Sniper ? kit.Marksman : member==Role.Guard ? kit.SquadGun : kit.Rifle;
                    Require((member==Role.Line || weapon==regular || InfantryKit.RaidVariant(army,slot)) &&
                        weapon.Round==regular.Round && weapon.Feed(int.MaxValue)==regular.Feed(int.MaxValue) &&
                        weapon.Rpm==regular.Rpm,army+" raid issue disagrees with the seat or handling at "+slot);
                }
                Require(Enumerable.Range(0,raid.Members).Count(i=>raid.ShoulderFor(army,i)==kit.LightLauncher)==2 &&
                    Enumerable.Range(0,raid.Members).Count(i=>raid.ShoulderFor(army,i)==kit.AirLauncher)==1,army+" raid team without its launchers");
            }
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                var profile=Profile.Roster[(int)role];
                if (profile.Human) Require(profile.Members>0 && profile.Personnel==profile.Members,
                    "Invalid infantry headcount: "+role);

                var request=BattleOrder.Recruit(profile,null,mounted:role==Role.IFV);
                var wire=new Wire();
                BattleOrder.Pass(wire,game,request);
                wire.Read(wire.Bytes.ToArray());
                bool unavailable=Profile.Retired(role) || role is Role.Warden or Role.Sokol or Role.Branik or Role.Katyusha or Role.TOS1A or Role.SPG9 or Role.AFT10;
                Require(f.Offers(profile)!=unavailable,"Wrong recruitment status: "+role);
                try
                {
                    var order=BattleOrder.Pass(wire,game);
                    Require(!unavailable && Profile.Orders[order.Value]==profile && order.Flag==request.Flag,"Wrong recruit on the wire: "+role);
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
            var recruits=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            recruits.AdvanceTicks(DeliverySchedule.First*Production.TicksPerSecond);
            Require(recruits.Enqueue(Role.Line)==null && recruits.Personnel==0 &&
                recruits.BuildShort(Works.Bunkhouse)!=null && recruits.RecruitError(Role.Line)!=null,
                "The first squad should commit the entire opening draft");
            recruits.CancelProduction(0);
            var plot=recruits.FindSite(recruits.Company,Works.Bunkhouse,recruits.Company.Yard,0,18);
            Require(plot.HasValue && recruits.Commission(Works.Bunkhouse,plot.Value,plot.Value)==null &&
                recruits.Personnel==line.Personnel-Blueprint.Of(Works.Bunkhouse).Staff && recruits.RecruitError(Role.Line)!=null,
                "Bunkhouse staff and infantry must come from the same pool");
            recruits.Cancel(recruits.WorksInProgress[0]);
            Require(recruits.Personnel==line.Personnel,"Cancelled bunkhouse did not release its staff");
            recruits.AdvanceTicks(recruits.Inbound.UnloadLeft);
            Require(recruits.Enqueue(Role.Line)==null && Staging.Unpaid(recruits.Company,Role.Line).Missing==MissingResource.Personnel &&
                recruits.Enqueue(Role.Medic)==null && recruits.Personnel==0,
                "Two deliveries should staff one squad and medics, short of a second squad");
            CheckInfantry(Role.Guard);
            CheckInfantry(Role.AntiArmor);
            CheckInfantry(Role.AirDefense);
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
            CheckArrival(survey,Role.SPG9);
            CheckArrival(survey,Role.AFT10);
            CheckDrone();
            EnemyDrone();
            CheckQueue();
            CheckDispatch();
            CheckExit();
            CheckFreightExit();
            CheckRollout();
            CheckTargets();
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
                int index=units.Count;
                var offer=f.RecruitOffer(role);
                Require(game.Enqueue(role)==null && f.Reserved==(offer.mounted ? 2 : 1),"Could not reserve "+role);
                var job=f.Queue[0];
                Require(job.Source==f.Sites[0] && job.Seconds==Skirmish.Duration(role) &&
                    f.Supplies==before-offer.cost && f.Personnel==staff-offer.staff,"Incorrect order: "+role);
                job.Left=1;
                game.Tick();
                Require(f.Reserved==0 && f.Queue.Count==0 && units[index].Role==role,"Failed muster: "+role);
                // This fixture compresses three dispatches to consecutive ticks.
                // Clear the shared arrival lane between forced completions.
                var driver=units[index].Leader;
                Require(driver.Position==job.Start(0) && driver.Walking,"Missing roll-out: "+role);
                driver.Position=driver.Previous=f.Yard+Vector2.up*(26+8*(units.Count-start));
                driver.Accept(game.Map,driver.Position,driver.LastOrder);
            }

            var infantry=units[0];
            var home=f.Sites[0];
            infantry.Leader.Position=home.Position+Vector2.right*60;
            foreach (var carrier in new[]{units[start+1],units[start+2]})
            {
                // Little enough to change hands in one pass.
                const int load=12;
                var parking=carrier.Leader.Position;
                infantry.Reserve=0;
                carrier.Leader.Position=home.Position;
                carrier.Reserve=0;
                home.Ammo=load;
                game.Distribute(f);
                Require(home.Ammo==0 && carrier.Reserve==load && infantry.Reserve==0,carrier.Role+" reload failed");
                carrier.Leader.Position=infantry.Position+Vector2.right*(f.ArmorSupplyReach+1);
                game.Distribute(f);
                Require(infantry.Reserve==0,carrier.Role+" supplied beyond reach");
                carrier.Leader.Position=infantry.Position+Vector2.right*f.ArmorSupplyReach;
                game.Distribute(f);
                Require(infantry.Reserve>0 && infantry.Reserve+carrier.Reserve==load &&
                    carrier.Leader.Ammo==carrier.Stats.StoresFor(carrier.Equipment) && !game.MobileRelay(infantry),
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
