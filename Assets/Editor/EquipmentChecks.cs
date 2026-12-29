using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class EquipmentChecks
    {
        static void GuardedRoad()
        {
            var flat=CheckTerrain.Flat();
            var cells=new byte[flat.Size.Width*flat.Size.Height/8];
            Array.Fill(cells,(byte)255);
            flat.roads=Convert.ToBase64String(cells);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true,aiMask:1));
            game.StageEncounter(0);
            var road=flat.Size.Center;
            var (_,crew)=game.Stage(1,Role.Engineer,road+Vector2.up*5);
            var (carrier,car)=game.Stage(1,game.Company.LightTransport,road+Vector2.right*30);
            var desk=game.Desk(1);
            var ai=game.Planner(game.Company);
            void Review()
            {
                ai.Think(desk,game.Ticks,false);
                game.WatchSky(ai,1);
                game.ScreenScout(ai,desk,game.Company);
                game.DefendApproaches(ai,desk,game.Company);
            }
            game.AdvanceTicks(20);
            var report=new Sighting(-10,game.Ticks,"Watch",road-Vector2.right*8,Vector2.right,Role.Hauler);
            desk.Receive(report,game.Ticks);
            Review();
            Require(!game.Deployed.Working(crew) && crew.Trip==null && game.Jammers.Count==0,"the only sentry left his post");
            game.StageCheck(1,Role.Guard,road+Vector2.down*25);
            game.AdvanceTicks(20);
            float before=game.Supplies;
            Require(game.SuggestField(crew)?.Op==FieldOp.Roadblock,"no offer to block a covered approach");
            Review();
            Review();
            Require(game.Deployed.Working(crew) &&
                game.Supplies==before-Skirmish.FieldJob.Of(FieldOp.Roadblock).Price(game.Company.Faction),
                "the posted guard and traffic report did not produce exactly one paid barrier");
            game.Wait(()=>game.Deployed.All.Exists(b=>b.Ready),30);
            Require(!game.Map.Routes.Free(road,Travel.Wheel) && game.Map.Routes.Free(road,Travel.Foot),
                "the commander's roadblock did not close just the vehicle lane");

            Require(game.FieldOrder(car,FieldOp.Jam,car.Position,true,car.Issued)==BattleOrder.Stale,"player ordered a rival vehicle");
            var reports=game.Desk(-1).Log;
            Require(!reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork),"unseen work leaked through the fog");
            foreach (var team in game.Teams(1)) team.HoldFire=true;
            var rifles=game.StageQuiet(1,Role.Line,road+Vector2.right*120);
            var pilot=game.StageQuiet(-1,Role.Drone,road+Vector2.right*230);
            game.AdvanceTicks(DroneUp);
            // Fly over the road without putting an armed pilot beside the working crew.
            pilot.Drone.DroneTask=Patrol.Hover;
            pilot.Drone.DronePoint=pilot.Drone.PreviousDronePoint=pilot.Drone.PatrolCenter=road+Vector2.right*65;
            var height=game.WatchSky(ai,1);
            Require(height.HasValue,"the post did not see the scout");
            Require(game.SuggestField(car)?.Op==FieldOp.Jam,"no jammer offer for a seen scout");
            Require(game.SuggestField(crew)?.Op==FieldOp.Camouflage,"no net offer for the parked vehicle");
            game.HideEquipment(ai,desk,height.Value);
            Require(crew.Trip?.Op==FieldOp.Camouflage,"the parked vehicle was left in drone view");
            var gunner=Array.Find(rifles.People,p=>p.UsesMachineGun);
            gunner.Put(rifles.Position+Vector2.up*6);
            game.HideEquipment(ai,desk,height.Value);
            Require(game.Deployed.Begun(1,gunner.Position)?.Kind==FieldOp.Camouflage && game.Deployed.Begun(1,rifles.Position)==null,
                "the crew hid the squad leader instead of the exposed gun");
            before=game.Supplies;
            Review();
            Review();
            Require(game.Jammers.Count==1 && game.Supplies==before-Skirmish.JamPrice,
                $"scout in view, got {game.Jammers.Count} jammers for {before-game.Supplies}");
            game.AdvanceTicks(Skirmish.JamDeploy);
            Require(game.DroneJammed(pilot,pilot.Position),"screen missed the scout");
            Require(game.Wait(()=>game.Deployed.Covers(carrier.Leader) && game.Deployed.Covers(gunner),60),
                "the nets never covered both the parked vehicle and the gun");
            var scout=game.StageQuiet(-1,Role.Scout,carrier.Position+Vector2.up*20);
            game.AdvanceTicks(2);
            Require(game.Deployed.All.Exists(b=>b.Kind==FieldOp.Camouflage && b.Ready && game.Deployed.Visible(b,-1)) &&
                new Look(scout.Leader,game.Ticks,true).Sees(game.Map,carrier.Leader),"a ground scout could not find the screened vehicle");
            foreach (var item in game.Deployed.All)
                if (item.Ready && game.Deployed.Visible(item,-1))
                    Require(reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork && x.Position==item.At && x.Urgent),
                        "visible equipment had no visitable report");
        }

        static void CloseGap(bool watched)
        {
            var game=new Skirmish(CheckTerrain.Open(),new MatchRules(BattleMode.Conquest,supplies:500,versus:true,aiMask:1));
            game.StageEncounter(0);
            var span=game.Bridges[1];
            var near=span.A-span.Axis*3;
            var (crew,unit)=game.Stage(1,Role.Engineer,near);
            var (truck,driver)=game.Stage(1,Role.Hauler,near-span.Axis*40);
            var desk=game.Desk(1);
            var ai=game.CompanyAI;
            void Review()
            {
                ai.Think(desk,game.Ticks,false);
                game.ShortenDetour(ai,desk,game.Company);
            }
            game.AdvanceTicks(20);
            Review();
            Require(game.SuggestField(unit)==null,"offered a bridge with nobody to cross");
            Require(game.Decks.Begun.Count==0,"spent on a bridge with nobody to cross");
            // Extend the cut on both sides so going round takes longer than building here.
            var across=Vector2.Perpendicular(span.Axis);
            foreach (int sign in new[]{-1,1})
                game.Map.Routes.Stand(new Routes.Strip(span.Center+sign*across*span.HalfWidth,span.Center+sign*across*350,1));
            game.Transmit(truck,Intent.Move,span.B+span.Axis*40,"Cross");
            game.Wait(()=>driver.EnRoute && truck.Leader.RouteLeft>0,20);
            float before=game.Supplies;
            Require(game.SuggestField(unit)?.Op==FieldOp.Bridge,"no crossing offered for the detour");
            Review();
            Require(game.Decks.At(span,1)?.Crew==crew && game.Supplies==before-Skirmish.TemporaryBridges.Cost,
                $"no crossing for the detour of {truck.Leader.RouteLeft} m, crew {unit.Position}, order {unit.Task}");
            var reports=game.Desk(-1).Log;
            if (watched)
            {
                Require(game.Wait(()=>game.Decks.At(span,1)?.Completed>0,20),"crew never started on the near bank");
                game.StageQuiet(-1,Role.Scout,span.B+span.Axis*12);
                Require(game.Wait(()=>reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork && x.Position==span.A),5) && !span.Open,
                    "the visible crew did not give away the repair before the crossing opened");
                return;
            }
            Require(game.Wait(()=>span.Open,60) && game.Map.Routes.OpenSegment(span.A,span.B,Travel.Wheel),"new deck did not carry traffic");
            Require(!reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork),"a hidden crossing was announced");
            game.StageQuiet(-1,Role.Scout,span.B+span.Axis*12);
            Require(game.Wait(()=>reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork && x.Position==span.Center),5),
                "a patrol discovering the repaired crossing received no report");
        }

        static void LocalService()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,supplies:500,versus:true,aiMask:1));
            game.StageEncounter(0);
            var force=game.Company;
            var at=Vector2.MoveTowards(force.Yard,game.Map.Size.Center,48);
            game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=at,End=at });
            var post=force.Sites[^1];
            var (_,linesmen)=game.Stage(1,Role.Line,Vector2.MoveTowards(force.Yard,at,7));
            var wreck=game.StageCheck(1,Role.Hauler,game.Map.Size.Center).Leader;
            var (fitters,engineers)=game.Stage(1,Role.Engineer,wreck.Position+Vector2.up*3);
            game.AdvanceTicks(20);
            void Review()
            {
                game.CompanyAI.Think(game.Desk(1),game.Ticks,false);
                game.LocalWork(game.CompanyAI,game.Desk(1),force);
            }
            Review();
            Require(force.Phones.Count==0 && game.Salvage.Jobs.Count==0,"ordered work without a cut or a wreck");
            wreck.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
            game.AdvanceTicks(40);
            game.Jam(post,30);
            Require(game.SuggestField(linesmen)?.Op==FieldOp.Phone,"no telephone offered for a cut post");
            Require(game.SuggestField(engineers) is { Op:FieldOp.Salvage, Price:<0 },"no return quoted on the visible wreck");
            Review();
            Require(force.Phones.Exists(line=>line.Builder!=null) && !game.Phones.Wired(1,at),"phone was connected without laying the wire");
            var reports=game.Desk(-1).Log;
            Require(!reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork),"unseen recovery was reported");
            // A driver sees the job as he passes, then leaves the crew's sight.
            var witness=game.StageQuiet(-1,Role.Hauler,wreck.Position+Vector2.right*40);
            game.AdvanceTicks(2);
            witness.Leader.Put(wreck.Position+Vector2.right*350);
            Require(game.Wait(()=>game.Salvage.Jobs.Exists(j=>j.Wreck==wreck && j.Paid),30),$"passed up a wreck within reach at {game.Ticks}, share {wreck.Salvaged}, claims {game.Salvage.Jobs.Count}, hands {game.HandsReady(fitters)}, activity {string.Join(",",Array.ConvertAll(fitters.People,p=>p.Duty))}");
            Require(game.Wait(()=>game.Phones.Wired(1,at),60) && !game.RadioCut(post),"left an adjacent outpost cut off");
            Require(reports.Exists(x=>x.Kind==DeskUpdate.EnemyWork && x.Position==wreck.Position),"the passing driver missed the salvage crew");
        }

        static void WatchMast()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            game.StageEncounter(0);
            var at=game.Map.Size.Center;
            var (car,unit)=game.Stage(-1,game.Rival.LightTransport,at);
            var desk=game.Desk(1);
            int signals=0;
            desk.Reported+=(kind,where,id)=>{ if (kind==DeskUpdate.EnemyWork) ++signals; };
            Require(game.Interference.Order(unit,at+Vector2.up*20,true)==null,"mast refused");
            game.AdvanceTicks(Skirmish.JamDeploy+1);
            Require(signals==0 && !desk.Log.Exists(x=>x.Kind==DeskUpdate.EnemyWork),"no witness, but a fix on the jammer");
            game.StageQuiet(1,Role.Scout,at+Vector2.right*20);
            game.AdvanceTicks(20);
            Require(signals==1 && desk.Log.Exists(x=>x.Kind==DeskUpdate.EnemyWork && x.Position==car.Position && x.Urgent),
                "the mast needs one report at the carrier, never at the centre of interference");
        }

        internal static void Run(Vale vale)
        {
            GuardedRoad();
            CloseGap(watched:false);
            CloseGap(watched:true);
            LocalService();
            WatchMast();
            var flat=CheckTerrain.Open(vale.Id);
            flat.roads=null;
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            var map=game.Map;
            var (road,crew)=game.Stage(1,Role.Line,map.Size.Center);
            var barrier=road.Position+Vector2.right*6;
            var far=barrier+Vector2.right*6;
            bool Lane(Travel mode) => map.Routes.OpenSegment(road.Position,far,mode);
            uint original=game.LanFingerprint();
            Require(game.Deployed.Order(crew,barrier,FieldOp.Roadblock,false)==null && game.LanFingerprint()==original &&
                game.Deployed.Order(crew,far,FieldOp.Roadblock,true)!=null && Lane(Travel.Wheel),"preview or distant order changed the lane");
            float initial=game.Supplies;
            Require(game.Deployed.Order(crew,barrier,FieldOp.Roadblock,true)==null && game.Supplies==initial-55 &&
                game.Deployed.Order(crew,barrier,FieldOp.Roadblock,true)!=null && Lane(Travel.Wheel),"deployment did not reserve once");
            road.Leader.Suppress(far,1,game.Ticks);
            game.Tick();
            Require(game.Deployed.Working(crew) && road.PausedFor==OrderPause.UnderFire && game.Supplies==initial-55 && Lane(Travel.Wheel),
                "fire ended the deployment instead of holding it up, charged twice or left a barrier");
            Require(game.Move(crew,road.Position-Vector2.right*3) && game.AdvanceUntil(100,()=>road.LastOrder==crew.Issued),"no new order for the crew");
            game.Tick();
            Require(!game.Deployed.Working(crew) && game.Supplies==initial && Lane(Travel.Wheel),"interrupted deployment left a charge or a barrier");

            var (engineers,builder)=game.Stage(1,Role.Engineer,barrier+Vector2.up*5);
            var watch=game.StageCheck(1,Role.Line,map.Size.Center+Vector2.up*40);
            var target=game.StageCheck(1,Role.Line,map.Size.Center-Vector2.up*40).Leader;
            Require(game.Deployed.Order(builder,barrier,FieldOp.Roadblock,true)==null &&
                game.Deployed.Order(game.Groups[watch.Id],watch.Position,FieldOp.Observation,true)==null &&
                game.Deployed.Order(game.Groups[target.Team.Id],target.Position,FieldOp.Camouflage,true)==null,"deployment refused on open ground");
            game.Wait(()=>!game.Deployed.All.Exists(e=>!e.Ready),30);
            var a=barrier-Vector2.up*9;
            var b=barrier+Vector2.up*9;
            Require(!map.Routes.OpenSegment(a,b,Travel.Wheel) && map.Routes.OpenSegment(a,b,Travel.Foot) &&
                map.Routes.Plan(a,b,Travel.Wheel,new(),true) &&
                !game.Deployed.ClearRoadblock(game.Desk(-1).Units[0],barrier,false),"barrier failed or leaked through fog");
            Require(game.Deployed.ClearRoadblock(builder,barrier,false) && !map.Routes.Free(barrier,Travel.Wheel) &&
                game.Deployed.ClearRoadblock(builder,barrier,true) && map.Routes.OpenSegment(a,b,Travel.Wheel),
                "clearance did not reopen the lane exactly on completion");

            var observer=Array.Find(watch.People,p=>p.Spotter);
            Require(observer!=null,"stationary squad left the post empty");
            var edge=observer.Position+Vector2.right*(observer.Sight+10);
            bool Watching() => new Look(observer,game.Ticks,true).Sees(map,edge,1.6f);
            Require(Watching(),"lookout missed an open approach");
            observer.Suppress(edge,1,game.Ticks);
            Require(!Watching(),"suppressed lookout kept the sight bonus");

            game.Viewer=-1;
            var scout=game.StageCheck(-1,Role.Drone,target.Position+Vector2.right*10);
            game.OwnGroups[scout.Id].FlightState=DroneState.Scouting;
            scout.Drone.DronePoint=target.Position+Vector2.right*20;
            game.Own.Air=new Sortie { Station=target.Position, End=game.Ticks+Sortie.Duration };
            Require(!game.DroneSees(scout,target) && !game.HasAirContact(target.Key) &&
                new Look(scout.Leader,game.Ticks,true).Sees(map,target),"net did not distinguish air from ground sight");
            var net=target.Position;
            target.Position+=Vector2.right*6;
            Require(game.DroneSees(scout,target) && game.HasAirContact(target.Key),"contact did not return outside the net");
            target.Position=net;
            var impact=net.World(map.Elevation(net));
            var round=new Grenade(impact,impact,-1,game.Ticks);
            game.Scatter(round,null);
            Require(!game.HasAirContact(target.Key),"warning alone destroyed the net");
            game.Blast(round,null);
            Require(!game.Deployed.All.Exists(e=>e.Kind==FieldOp.Camouflage),"blast left the net standing");
            Require(game.Picture(1).Breaks.Exists(e=>e.kind==Skirmish.BrokenWork.Camouflage &&
                (e.start+e.end)*.5f==net && e.tick==game.Ticks),"the destroyed net left no visible break");
            WorkHours(flat);
            MineHours(flat);
            HalfDone(flat);
        }

        // One soldier alone does all the man-hours, a squad shares them, and a squad that lost somebody takes longer.
        static void WorkHours(Vale flat)
        {
            foreach (var (kind,hours) in new[]{(FieldOp.Roadblock,Laws.RoadblockHours),(FieldOp.Camouflage,Laws.NetHours)})
                foreach (var role in new[]{Role.Engineer,Role.Line})
                    for (int lost=0;lost<2;lost++)
                    {
                        var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
                        var (team,unit)=game.Stage(1,role,game.Map.Size.Center);
                        if (lost==1) team.People[^1].Health=Condition.Dead;
                        var at=team.Position+Vector2.right*6;
                        Require(game.Deployed.Order(unit,at,kind,true)==null,$"{role} refused the {kind}");
                        int start=game.Ticks;
                        while (game.Deployed.Working(unit)) game.Tick();
                        float law=hours*Laws.WorkSeconds(0,1,0,1)/((team.People.Length-lost)*Laws.Hands(role)), took=(game.Ticks-start)*Skirmish.Step;
                        Require(game.Deployed.All.Exists(e=>e.Ready && e.Kind==kind) && took>=law-.001f && took<law+2*Skirmish.Step,
                            $"{role} with {lost} lost took {took:F2} s for the {kind}, the law says {law:F2}");
                    }
        }

        // Laid and then cleared by the same squad, whole or with one soldier lost. The hours count from when one of them is
        // there: inside the ring to lay it, beside it to clear it. It goes live once he is out, and he returns to the others.
        static void MineHours(Vale flat)
        {
            float Work(Skirmish game,Group unit,FieldOp order,Vector2 at)
            {
                Require(game.Mines.Order(unit,order,at,true)==null,$"{unit.Role} refused {order}");
                var field=game.Mines.All[0];
                var hand=field.Hand;
                var from=hand.Position;
                int worked=0;
                for (int i=0;game.Mines.Working(unit);i++)
                {
                    Require(i<90*Production.TicksPerSecond,$"{unit.Role} never finished {order}");
                    double share=field.Completed;
                    bool live=field.Armed;
                    game.Tick();
                    bool inside=field.Contains(hand.Position);
                    if (field.Completed>share || live && !game.Mines.Working(unit))
                    {
                        ++worked;
                        Require(live ? !inside && Vector2.Distance(hand.Position,at)<Skirmish.Minefields.Radius+1.5f : inside,
                            $"{unit.Role} worked at {order} from {Vector2.Distance(hand.Position,at):F1} m");
                    }
                    Require(!inside || !field.Armed,$"{unit.Role} stood in the live field");
                }
                Require(game.Wait(()=>!hand.TravelPending && Vector2.Distance(hand.Position,from)<.5f,30),$"{unit.Role} never went back after {order}");
                return worked*Skirmish.Step;
            }
            foreach (var role in new[]{Role.Engineer,Role.Line})
                for (int lost=0;lost<2;lost++)
                {
                    var clearing=new Dictionary<FieldOp,float>();
                    foreach (var kind in new[]{FieldOp.AP,FieldOp.AT,FieldOp.Decoy})
                    {
                        var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
                        var (team,unit)=game.Stage(1,role,game.Map.Size.Center);
                        if (lost==1) team.People[^1].Health=Condition.Dead;
                        var at=team.Position+Vector2.right*13;
                        float share=Laws.WorkSeconds(0,1,0,1)/((team.People.Length-lost)*Laws.Hands(role));
                        void Match(float took,float hours,string what) =>
                            Require(took>=hours*share-.001f && took<hours*share+2*Skirmish.Step,
                                $"{role} with {lost} lost took {took:F2} s {what} {kind}, the law says {hours*share:F2}");
                        float laying=Work(game,unit,kind,at);
                        Require(game.Mines.All.Count==1 && game.Mines.All[0].Armed,$"{role} never finished {kind}");
                        if (kind!=FieldOp.Decoy) Match(laying,Laws.MineLayHours,"laying");
                        clearing[kind]=Work(game,unit,FieldOp.Clear,at);
                        Require(game.Mines.All.Count==0,$"{role} never cleared {kind}");
                        Match(clearing[kind],Laws.MineClearHours(role),"clearing");
                    }
                    Require(clearing[FieldOp.Decoy]==clearing[FieldOp.AP],"clearing gave the decoy away");
                }
        }

        // Whatever is interrupted halfway stays as far as it got. Another squad goes on with it at its own speed, pays
        // nothing again, and needs only the rest of the time. What is given up returns what isn't built.
        static void HalfDone(Vale flat)
        {
            var wall=new Vector2(0,12);
            var kinds=new (string name,Func<Skirmish,Group,Vector2,string> order,Func<Skirmish,Workplace> place,Func<Skirmish,bool> done)[]
            {
                ("roadblock",(g,u,at)=>g.Deployed.Order(u,at,FieldOp.Roadblock,true),g=>g.Deployed.All[0],g=>g.Deployed.All[0].Ready),
                ("net",(g,u,at)=>g.Deployed.Order(u,at,FieldOp.Camouflage,true),g=>g.Deployed.All[0],g=>g.Deployed.All[0].Ready),
                ("observation post",(g,u,at)=>g.Deployed.Order(u,at,FieldOp.Observation,true),g=>g.Deployed.All[0],g=>g.Deployed.All[0].Ready),
                ("laying",(g,u,at)=>g.Mines.Order(u,FieldOp.AP,at,true),g=>g.Mines.All[0],g=>g.Mines.All[0].Armed),
                ("clearing",(g,u,at)=>g.Mines.Order(u,FieldOp.Clear,at,true),g=>g.Mines.All[0],g=>g.Mines.All.Count==0),
                ("wire",(g,u,at)=>g.Engineering.Clear(u,at,true),g=>g.Engineering.Jobs[0],g=>g.Map.Defences.Count==2),
                ("tank traps",(g,u,at)=>g.Engineering.Clear(u,at,true),g=>g.Engineering.Jobs[0],g=>g.Map.Defences.Count==2),
                ("roadblock clearance",(g,u,at)=>g.Engineering.Clear(u,at,true),g=>g.Engineering.Jobs[0],g=>g.Deployed.All.Count==0),
            };
            string words=null;
            foreach (var (name,order,place,done) in kinds)
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
                var at=game.Map.Size.Center;
                Group Stage(Role role,Vector2 off) => game.Groups[game.StageCheck(1,role,at+off).Id];
                bool Working(Group g) => game.Deployed.Working(g) || game.Mines.Working(g) || game.Engineering.Working(g);
                float Whole(Group g) => name switch
                {
                    "roadblock"=>Laws.WorkSeconds(0,Laws.RoadblockHours,0,Hands(g)), "net"=>Laws.WorkSeconds(0,Laws.NetHours,0,Hands(g)),
                    "observation post"=>g.Role==Role.Engineer ? 8 : 16,
                    "laying"=>Laws.WorkSeconds(0,Laws.MineLayHours,0,Hands(g)), "clearing"=>Laws.WorkSeconds(0,Laws.MineClearHours(g.Role),0,Hands(g)),
                    "wire"=>g.Role==Role.Engineer ? 3.2f : 6.4f, _=>g.Role==Role.Engineer ? 6.4f : 12.8f
                };
                float Hands(Group g) => game.Sections(1)[g.Id].People.Length*Laws.Hands(g.Role);
                // In reach of the work, and off the mines.
                float away=name is "laying" or "clearing" ? 13 : name=="observation post" ? FieldEquipment.Reach : 6;
                var first=Stage(Role.Engineer,Vector2.right*away);
                var second=Stage(Role.Line,Vector2.left*away);
                var crew=game.Sections(1)[first.Id];
                if (name=="wire") game.Map.Fence(Works.Wire,at-wall,at+wall,-1);
                if (name=="tank traps") game.Map.Fence(Works.TankTraps,at-wall,at+wall,-1);
                if (name=="clearing" || name=="roadblock clearance")
                {
                    Require((name=="clearing" ? game.Mines.Order(first,FieldOp.AP,at,true) : game.Deployed.Order(first,at,FieldOp.Roadblock,true))==null,"nothing to clear");
                    while (Working(first) || crew.Leader.TravelPending) game.Tick();
                }
                Require(order(game,first,at)==null,$"engineers refused the {name}");
                while (place(game).Progress<.5f) game.Tick();
                float supplies=game.Supplies;
                // Fire would only hold them up. A new order ends their part. They hear it at once here, for a net is up before the radio has got it through.
                Require(game.Move(first,crew.Position+Vector2.right),$"engineers refused to leave the {name}");
                crew.LastReceived=first.Issued;
                game.Tick();
                double share=place(game).Completed;
                Require(!Working(first) && share>=.5f && share<.6f && !done(game) && game.Supplies==supplies,
                    $"the {name} lost its share, {share}, or its supplies");
                var news=game.Headquarters.Log.Find(d=>d.Kind==DeskUpdate.Interrupted);
                string offer=news.Text?.Split(" / ")[^1];
                Require(offer!=null && offer==(words??=offer),$"the {name} was left with other words than the rest: {news.Text}");
                uint print=game.LanFingerprint();
                place(game).Completed+=.01;
                Require(game.LanFingerprint()!=print,$"two players could differ about the {name}");
                place(game).Completed=share;
                game.AdvanceTicks(40);
                Require(place(game).Completed==share,$"the {name} went on without anybody");
                supplies=game.Supplies;
                Require(order(game,second,at)==null && game.Supplies==supplies,$"riflemen could not go on with the {name}, or paid again");
                Require(order(game,first,at)!=null,$"two squads took the {name}");
                // Not everybody hears the order at once. Every tick counts the hands there are.
                var squad=game.Sections(1)[second.Id];
                float worked=0, tick=1/(Whole(second)*Production.TicksPerSecond);
                while (place(game).Completed==share) game.Tick();
                while (Working(second))
                {
                    // Whoever has laid the last mine still walks out of the ring.
                    if (name!="laying" || place(game).Progress<1) worked+=tick*game.HandsReady(squad)/Hands(second);
                    game.Tick();
                }
                if (name=="observation post") Require(!game.Unmanned(game.Deployed.All[0]),"relief finished outside observer reach");
                Require(done(game) && Math.Abs(worked-(1-share))<=3*tick,$"riflemen did {worked:F3} of the {name}, {1-share:F3} was left");
            }

            // Fire that doesn't pin the man at the mines only stops him for as long as it lasts. He has his weapon meanwhile.
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
                var (team,unit)=game.Stage(1,Role.Engineer,game.Map.Size.Center);
                Require(game.Mines.Order(unit,FieldOp.AP,team.Position+Vector2.right*13,true)==null,"field refused");
                var field=game.Mines.All[0];
                var hand=field.Hand;
                while (field.Progress<.3f) game.Tick();
                hand.Suppress(field.Point+Vector2.right*60,.04f,game.Ticks);
                double share=field.Completed;
                game.Tick();
                Require(!hand.Pinned && hand.UnderFire(game.Ticks) && field.Worker==unit && field.Completed==share &&
                    hand.Duty!=Duty.Working && hand.WeaponAvailable,"he went on laying mines under fire");
                Require(game.Wait(()=>!game.Mines.Working(unit),30) && field.Armed,"he never went on once it was quiet");
            }

            // Halted on his way there, it costs nothing. Halted inside, he can go on from where he stands, and still comes out.
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
                var (team,unit)=game.Stage(1,Role.Engineer,game.Map.Size.Center);
                var at=team.Position+Vector2.right*13;
                void Halt()
                {
                    game.Stop(unit);
                    while (game.Mines.Working(unit) || unit.Pending) game.Tick();
                }
                float stock=game.Supplies;
                Require(game.Mines.Order(unit,FieldOp.AP,at,true)==null && game.Supplies<stock,"field refused");
                game.AdvanceTicks(5);
                Halt();
                Require(game.Mines.All.Count==0 && game.Supplies==stock,"a field nobody reached kept its price");
                Require(game.Wait(()=>game.Mines.Order(unit,FieldOp.AP,at,false)==null,10) && game.Mines.Order(unit,FieldOp.AP,at,true)==null,"field refused after a halt");
                var field=game.Mines.All[0];
                while (field.Progress<.5f) game.Tick();
                Halt();
                Require(field.Contains(team.Position) && !field.Armed && field.Progress<1,"the halt didn't hold him where he worked");
                stock=game.Supplies;
                Require(game.Mines.Order(unit,FieldOp.AP,at,true)==null && game.Supplies==stock,"he could not go on from inside the ring");
                Require(game.Wait(()=>field.Armed,30) && !field.Contains(team.Position) && team.Leader.Mobile,"it went live around him");
            }

            // An ally sees the half-laid field on his map, but the work and what it cost stay with the army that began it.
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,teamCount:4,aiMask:0,pairs:true));
                var place=game.Map.Size.Center;
                var unit=game.Groups[game.StageCheck(1,Role.Engineer,place).Id];
                var ally=game.Desk(2).Units[game.StageCheck(2,Role.Engineer,place+Vector2.up*13).Id];
                Require(game.Mines.Order(unit,FieldOp.AP,place+new Vector2(13,6),true)==null,"field refused");
                var field=game.Mines.All[0];
                while (field.Progress<.5f) game.Tick();
                game.Stop(unit);
                while (game.Mines.Working(unit) || unit.Pending) game.Tick();
                float own=game.Of(1).Supplies,his=game.Of(2).Supplies;
                Require(game.Of(2).MarkedFields.Contains(field) && field.SeenBy(2) && !field.SeenBy(-1),"the ally doesn't see the field");
                Require(game.Mines.Order(ally,FieldOp.Clear,field.Point,true)!=null &&
                    game.Mines.Order(ally,FieldOp.AP,field.Point,true)!=null && field.Worker==null &&
                    game.Of(1).Supplies==own && game.Of(2).Supplies==his,"an ally took over the field or its price");
                Require(game.Mines.Order(unit,FieldOp.Clear,field.Point,true)==null && game.Of(1).Supplies>own &&
                    game.Mines.All.Count==0 && !game.Of(2).MarkedFields.Contains(field),"a field given up stayed on the ally's map");
            }

            // Somebody lost during the work slows it from that moment.
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
                var (team,unit)=game.Stage(1,Role.Engineer,game.Map.Size.Center);
                Require(game.Deployed.Order(unit,team.Position+Vector2.right*6,FieldOp.Roadblock,true)==null,"roadblock refused");
                float Step() { float before=game.Deployed.All[0].Done; game.Tick(); return game.Deployed.All[0].Done-before; }
                game.Tick();
                float full=Step();
                // Whoever treats a comrade has no hand free for the work.
                var patient=typeof(Person).GetField("patient",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                float all=game.HandsReady(team);
                patient.SetValue(team.People[1],team.People[^1]);
                Require(Mathf.Abs(game.HandsReady(team)/all-2/3f)<.001f,"a man giving first aid worked as well");
                patient.SetValue(team.People[1],null);
                team.People[^1].Health=Condition.Dead;
                Require(Mathf.Abs(Step()/full-2/3f)<.001f,"the work went on as fast with a man fewer");
                // Given up, it returns what isn't built.
                while (game.Deployed.All[0].Progress<.5f) game.Tick();
                game.Stop(unit);
                game.AdvanceTicks(100);
                Require(!game.Deployed.Working(unit) && game.Deployed.All.Count==1,"halt lost the half-built roadblock");
                int back=game.Deployed.All[0].Unspent(game.Deployed.All[0].Price);
                float had=game.Supplies;
                Require(back>0 && back<game.Deployed.All[0].Price && game.Engineering.Clear(unit,game.Deployed.All[0].At,true)==null &&
                    game.Deployed.All.Count==0 && game.Supplies==had+back,"giving up the roadblock returned the wrong supplies");
            }
        }
    }
}
