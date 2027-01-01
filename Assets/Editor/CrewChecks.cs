using System.Linq;
using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class CrewChecks
    {
        static void SquadContact()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var squad=game.StageCheck(1,Role.Line,at);
            var gun=squad.People[5];
            var crew=game.StageCheck(1,Role.Guard,gun.Position+Vector2.up*8).Leader;
            var target=game.StageCheck(-1,Role.Hauler,gun.Position+Vector2.right*140).Leader;
            game.Tick();
            gun.Facing=crew.Facing=Vector2.right;
            game.Observe(gun);
            Require(gun.Sight==squad.Leader.Sight && gun.Target==null && new Look(crew,game.Ticks).Sees(game.Map,target),
                "a squad gun extended spotting or a weapons team lost its view");
            gun.Hear(new Sighting(target,game.Ticks,"Scout"));
            Require(!new Look(gun,game.Ticks,true).Sees(game.Map,target) &&
                !new Look(gun,game.Ticks+Person.ContactMemory).Sees(game.Map,target),"radio contact revealed a target or never expired");
            game.Observe(gun);
            Require(gun.Target==target,"squad gun ignored a fresh contact in range");
            game.Map.AddSmoke((gun.Position+Vector2.right*20).World(0),game.Ticks-50,1);
            game.Map.AdvanceSmoke(game.Ticks);
            game.Observe(gun);
            Require(gun.Target==null,"squad gun tracked a report through smoke");
        }

        static void IncomingFire(bool witnessed)
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var tank=game.StageCheck(1,Role.Tank,at);
            var hull=tank.Leader;
            var gun=game.StageCheck(-1,Role.Line,at+Vector2.right*60).Leader;
            var desk=game.Headquarters;
            var unit=desk.Units[tank.Id];
            desk.ReportNow(1,tank);
            int calls=0, marks=0;
            RadioCall call=default;
            desk.Net.Sent+=c=>{ if (c.Say==Say.TakingFire) { call=c; ++calls; } };
            desk.Reported+=(kind,_,id)=>{ if (kind==DeskUpdate.UnderFire && id==tank.Id) ++marks; };
            gun.FireUntil=Person.FireGestureTicks;
            if (witnessed) hull.See(new Sighting(gun,game.Ticks,"Gunner"));
            else hull.Hear(new Sighting(gun,game.Ticks,"Scout"));
            var target=at.World(Skirmish.AimHeight(game.Map,hull,game.Ticks,out _));
            var from=target+Vector3.right*60;
            void Round(Vector3 end,Strike strike) => game.Impact(new Shot(from,end,-1,game.Ticks,false,true,
                Weapon.Rifle,strike),strike==Strike.Armor ? hull : null,null,false,shooter:gun);
            Round(target+Vector3.right*(Laws.PassRadius+1),Strike.Ground);
            Require(!hull.UnderFire(game.Ticks),"a round stopped short warned the crew");
            if (witnessed) Round(target,Strike.Armor);
            else Round(target+Vector3.forward*2-Vector3.right*10,Strike.Pass);
            Require(hull.UnderFire(game.Ticks) && hull.Strain==0 && !unit.UnderFire,
                "a hit or near pass must alert only the local crew at first");
            var report=new RollCall(tank,2);
            hull.Seen=null;
            desk.ReviewPending=false;
            desk.Receive(report,5);
            desk.Receive(new RollCall(tank,6),7);
            Require(unit.UnderFire && unit.RecentFire(7) && !unit.PinnedDown && calls==1 && marks==1 && desk.ReviewPending,
                "the crew warning was lost, repeated, or pinned the crew");
            Require(witnessed ? unit.FireFrom==1 && call.Toward.x>0 : unit.FireFrom==0 && call.Toward==default,
                "the crew lost a witnessed bearing or guessed one from a shared contact");
            int quiet=Person.PressureMemory+Group.FireQuietTicks;
            desk.ReportNow(quiet,tank);
            Require(!unit.UnderFire && unit.FireFrom==0 && !hull.UnderFire(quiet),"crew warning never expired");
        }

        // A player against the computer, seen from either seat.
        static (Skirmish game,Section team,Person hull) UnderAttack(int side,Role role)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,alderFaction:Faction.Union,thornFaction:Faction.Union));
            Require(!game.Rules.IsAI(1) && game.Rules.IsAI(-1),"the check needs one player and one computer");
            game.StageEncounter(0);
            var team=game.StageCheck(side,role,game.Map.Size.Center);
            game.Tick();
            return (game,team,team.Leader);
        }

        // Rifle rounds from somebody nobody aboard has seen. The plate that rings gives the side, and no more than that.
        static void StruckFace(int side)
        {
            var (game,team,hull)=UnderAttack(side,Role.Tank);
            var gun=game.StageQuiet(-side,Role.Line,hull.Position+Person.Rotate(hull.Facing,-70)*150).Leader;
            var toward=(gun.Position-hull.Position).normalized;
            var target=hull.Position.World(Skirmish.AimHeight(game.Map,hull,game.Ticks,out _));
            void Round(Vector3 end,Strike strike) => game.Impact(new Shot(gun.Position.World(1.4f),end,-side,game.Ticks,false,true,
                Weapon.Rifle,strike),strike==Strike.Armor ? hull : null,null,false,shooter:gun);
            Round(target+Vector3.up,Strike.Pass);
            Require(hull.Reaction.Active(game.Ticks) && hull.Suspected(game.Ticks)==default,"a passing round told the crew where it came from");
            Round(target,Strike.Armor);
            var from=hull.Suspected(game.Ticks);
            Require(Mathf.Abs(Vector2.Dot(from,hull.Facing))<.01f && Vector2.Dot(from,toward)>0,"the crew felt more or less than the side it was hit on");
            Require(hull.Reaction.Shooter==null && hull.Reaction.Launcher==null && hull.Seen==null && hull.Target==null,
                "a hit told the crew who had fired");
            float turn=90/team.Vehicle.Gun.Traverse;
            Require(game.AdvanceUntil(Mathf.CeilToInt((turn+1)*Production.TicksPerSecond),() => Vector2.Dot(hull.TurretFacing,from)>.9f),
                "the turret did not turn to the side the crew was hit on");
        }

        // Potshots from one side, from somebody nobody sees, with low walls over there to be behind. The gun is laid on one of
        // them and stays there. It doesn't wander along them and back between two hits.
        static void StaysLaid(int side,Role role)
        {
            var (game,team,hull)=UnderAttack(side,role);
            var toward=Person.Rotate(hull.Facing,-90);
            var over=hull.Position+toward*45;
            for (int i=-2;i<=2;i++) game.Map.Fence(Works.Sandbags,over+hull.Facing*(8*i-2),over+hull.Facing*(8*i+2),-side);
            var gun=game.StageQuiet(-side,Role.Line,hull.Position+toward*230).Leader;
            gun.Team.Isolated=true; // Nobody finds him.
            void Hit() => game.Impact(new Shot(gun.Position.World(1.4f),hull.Position.World(Skirmish.AimHeight(game.Map,hull,game.Ticks,out _)),
                -side,game.Ticks,false,true,Weapon.Rifle,Strike.Armor),hull,null,false,shooter:gun);
            Hit();
            int load=Belts();
            Require(game.AdvanceUntil(10*Production.TicksPerSecond,()=>Belts()<load),$"the {role} never answered potshots from the side");
            // Once it is laid. While it fires it walks along the four metres of that wall, and no farther.
            game.AdvanceTicks(2*Production.TicksPerSecond);
            float least=0,most=0,wall=2*Mathf.Atan2(4,45)*Mathf.Rad2Deg;
            var laid=hull.TurretFacing;
            for (int i=1;i<=20*Production.TicksPerSecond;i++)
            {
                if (i%(4*Production.TicksPerSecond)==0) Hit();
                game.Tick();
                float off=BattleMath.SignedAngle(laid,hull.TurretFacing);
                least=Mathf.Min(least,off);
                most=Mathf.Max(most,off);
            }
            Require(hull.Target==null && most-least<wall,$"the {role}'s gun wandered over {most-least:F0} degrees with nobody in sight");

            int Belts()
            {
                int sum=hull.Ammo;
                for (int i=0;i<hull.Stations?.Length;i++) sum+=hull.Stations[i].Ammo;
                return sum;
            }
        }

        // Hit on the move by somebody nobody sees. The gun swings to that side and opens up, on whatever stands there, for as long as it
        // takes to turn and get up to it. The truck drives on, and with hold fire nothing leaves the barrel.
        static void AnswerOnTheMove(int side,bool hold)
        {
            var (game,team,hull)=UnderAttack(side,Role.AFV);
            var ahead=hull.Facing;
            var goal=hull.Position+ahead*80;
            var unit=game.Desk(side).Units[team.Id];
            unit.Busy=false;
            team.NextReport=game.Ticks+1;
            game.Transmit(team,Intent.Move,goal,"Move",run:false,purpose:MovePurpose.Direct);
            Require(game.Wait(() => hull.Walking && hull.Velocity.sqrMagnitude>1,30),"it never set off");
            if (hold) team.DirectFire(game.Ticks,hold:true);
            var toward=Person.Rotate(ahead,-90);
            var gun=game.StageQuiet(-side,Role.Line,hull.Position+toward*230).Leader;
            var plate=hull.Position.World(Skirmish.AimHeight(game.Map,hull,game.Ticks,out _));
            int hit=game.Ticks, load=hull.Ammo;
            float turn=BattleMath.Angle(hull.TurretFacing,toward)/team.Vehicle.Gun.Traverse;
            game.Impact(new Shot(gun.Position.World(1.4f),plate,-side,hit,false,true,Weapon.Rifle,Strike.Armor),hull,null,false,shooter:gun);
            bool answered=game.AdvanceUntil(Mathf.CeilToInt((turn+1)*Production.TicksPerSecond)+team.Vehicle.OpenSeats[0].Travel,() => hull.Ammo<load);
            if (hold)
            {
                Require(!answered,"a gun told to hold fire answered");
                return;
            }
            Require(answered && hull.Target==null,$"it was hit from the side and its gun stayed silent, {hull.Reaction.Doing}");
            Require(Vector2.Dot(hull.ShotFacing,toward)>.7f && hull.Velocity.sqrMagnitude>1,"it fired the wrong way or stopped for it");
        }

        // A launcher on its feet ahead, seen as it fires, and guns that may not answer.
        static void LauncherAhead(int side,bool hold)
        {
            var (game,team,hull)=UnderAttack(side,Role.Tank);
            team.DirectFire(game.Ticks,hold:true);
            var start=hull.Position;
            var ahead=hull.Facing;
            var goal=start+ahead*60;
            var unit=game.Desk(side).Units[team.Id];
            unit.Busy=false;
            team.NextReport=game.Ticks+1;
            if (hold) team.Accepted.Kind=Intent.Hold;
            else
            {
                game.Transmit(team,Intent.Move,goal,"Move",run:false,purpose:game.Rules.IsAI(side) ? MovePurpose.Attack : MovePurpose.Direct);
                Require(game.Wait(() => hull.Walking && Vector2.Dot(hull.Position-start,ahead)>3,30),"it never set off");
            }
            int order=team.LastOrder;
            var was=hull.Position;
            var launcher=game.StageQuiet(-side,Role.AntiArmor,hull.Position+ahead*140).Leader;
            launcher.ThreatenedKey=hull.Key;
            launcher.ThreatUntil=game.Ticks+Person.ThreatMemory;
            hull.Meet(launcher,game.Ticks,0);
            bool paused=false;
            float back=0;
            for (int i=0;i<4*Production.TicksPerSecond;i++)
            {
                game.Tick();
                paused|=team.PausedFor==OrderPause.Evading;
                back=Mathf.Max(back,Vector2.Dot(was-hull.Position,ahead));
            }
            Require(hull.Reaction.Doing==Reaction.AvoidingLauncher && hull.Crew.SmokeSpent>0,"the crew saw a launcher and did nothing about it");
            Require(Vector2.Dot(hull.Facing,ahead)>.9f,"it showed the launcher its side");
            if (hold)
            {
                Require(!paused && (hull.Position-was).sqrMagnitude<.01f,"a launcher drove a vehicle off the place it was told to hold");
                return;
            }
            Require(paused && back>1,"it drove on towards a launcher it could not answer");
            launcher.Put(goal+ahead*400);
            Require(game.Wait(() => (hull.Position-goal).magnitude<8 && !hull.TravelPending,90) && team.LastOrder==order &&
                team.PausedFor==OrderPause.None,"it forgot where it was sent");
        }

        // The same order again while it backs away from a launcher, with a round going by meanwhile. It drives as if nobody had
        // said anything. A really different order counts at once, and every machine sees the same.
        static void SameOrderAgain(int side)
        {
            var (game,team,hull,goal,log)=Drive(true,false);
            var plain=Drive(false,false);
            for (int i=0;i<log.Count;i++)
                Require(log[i]==plain.log[i],$"told the same again it drove differently after {i/(float)Production.TicksPerSecond:F1} s: {log[i]} instead of {plain.log[i]}");
            Require(team.LastOrder==plain.team.LastOrder+1 && team.PausedFor==OrderPause.None,"the second order was lost or left it waiting");
            var (first,ordered,driver,to,_)=Drive(true,true);
            var second=Drive(true,true).game;
            Require(first.LanFingerprint()==second.LanFingerprint() && first.StateHash()==second.StateHash(),"two machines saw it differently");
            Require((driver.Position-to).magnitude<8 && ordered.PausedFor==OrderPause.None,"it forgot the different order");

            (Skirmish game,Section team,Person hull,Vector2 goal,List<(Vector2 at,Vector2 facing,Reaction doing)> log) Drive(bool again,bool other)
            {
                var (game,team,hull)=UnderAttack(side,Role.Tank);
                team.DirectFire(game.Ticks,hold:true);
                var start=hull.Position;
                var ahead=hull.Facing;
                var goal=start+ahead*60;
                game.Desk(side).Units[team.Id].Busy=false;
                team.NextReport=game.Ticks+1;
                void Order(Vector2 at) => game.Transmit(team,Intent.Move,at,"Move",run:false,
                    purpose:game.Rules.IsAI(side) ? MovePurpose.Attack : MovePurpose.Direct);
                Order(goal);
                Require(game.Wait(() => hull.Walking && Vector2.Dot(hull.Position-start,ahead)>8,30),"it never set off");
                var launcher=game.StageQuiet(-side,Role.AntiArmor,hull.Position+ahead*140).Leader;
                launcher.ThreatenedKey=hull.Key;
                launcher.ThreatUntil=game.Ticks+Person.ThreatMemory;
                hull.Meet(launcher,game.Ticks,0);
                Require(game.AdvanceUntil(2*Production.TicksPerSecond,() => hull.Driver.ReverseStop!=null),"it never backed off");
                var log=new List<(Vector2,Vector2,Reaction)>();
                int order=team.LastOrder;
                if (again) Order(goal);
                int heard=0;
                for (int i=0;i<60*Production.TicksPerSecond;i++)
                {
                    game.Tick();
                    if (heard==0 && team.LastOrder!=order)
                    {
                        heard=game.Ticks;
                        Require(hull.Driver.ReverseStop!=null && team.PausedFor==OrderPause.Evading,"the order came too late to say anything");
                    }
                    if (i==Production.TicksPerSecond)
                    {
                        var by=hull.Position.World(Skirmish.AimHeight(game.Map,hull,game.Ticks,out _))+Vector3.up;
                        game.Impact(new Shot(launcher.Position.World(1.4f),by,-side,game.Ticks,false,true,Weapon.Cannon,Strike.Pass),null,null,false,shooter:launcher);
                    }
                    if (i==5*Production.TicksPerSecond) launcher.Put(goal+ahead*400);
                    if (other && game.Ticks==heard+Production.TicksPerSecond) Order(goal=start+Vector2.Perpendicular(ahead)*50);
                    log.Add((hull.Position,hull.Facing,hull.Reaction.Doing));
                }
                Require(heard!=0==again,"the order never got through");
                return (game,team,hull,goal,log);
            }
        }

        // Without Hold the same tank leaves its truck for cover. The gunner is treated all the same, and once.
        static void CareAfterCover(Vale vale)
        {
            var game=vale.Duel();
            var force=game.Company;
            var tank=game.StageCheck(1,Role.Tank,force.Yard+Vector2.right*70);
            var hull=tank.Leader;
            var at=hull.Position;
            game.StageCheck(1,Role.Hauler,at+Vector2.up*8);
            force.Supplies=100*tank.RepairCost;
            float balance=force.Supplies;
            var turret=at.World(game.Map.Natural(at)+tank.Vehicle.Plates.Turret.center.y);
            game.Impact(new Shot(turret+Vector3.right*40,turret,-1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor),hull,null,false);
            Require(hull.Crew.GunnerHurt,"the round missed the gunner");
            // The gunner and every point of the hull, each once.
            int owed=hull.RepairPoints*tank.RepairCost;
            float away=0;
            for (int i=0;i<90*Production.TicksPerSecond;i++)
            {
                int loads=game.Inbound.Deliveries, amount=force.NextSupplies;
                game.Tick();
                if (game.Inbound.Deliveries>loads) balance+=amount;
                away=Mathf.Max(away,(hull.Position-at).magnitude);
            }
            Require(away>2,"a tank that was hit stayed in the open");
            Require(!hull.Crew.GunnerHurt,$"it left for cover and its gunner was never treated, {(hull.Position-at).magnitude:F0} m from its truck");
            Require(hull.RepairPoints==0 && balance-force.Supplies==owed,$"the care cost {balance-force.Supplies} instead of {owed}, {hull.RepairPoints} points open");
        }

        static void CarriedMissiles()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var team=game.StageCheck(1,Role.IFV,game.Map.Size.Center);
            var p=team.Leader;
            var fit=team.Vehicle.Secondary;
            int left=Array.FindIndex(fit,x=>x.Id==VehicleMount.MissileL);
            int right=Array.FindIndex(fit,x=>x.Id==VehicleMount.MissileR);
            Require(p.SpareMissiles==5,"wrong Bradley reserve");
            const int far=230*230;
            Require(p.WithinWeaponRange(VehicleLibrary.For("Tank"),far,p.RangeSquared) && !p.WithinWeaponRange(null,far,p.RangeSquared)
                && p.WithinWeaponRange(null,180*180,p.RangeSquared),"missile range leaked into the gun envelope");
            int ticks=team.Vehicle.MissileLoadTicks;
            for (int load=0;load<4;load++)
            {
                p.Stations[left].Ammo=p.Stations[right].Ammo=0;
                for (int i=1;i<ticks;i++) p.LoadMissiles(i);
                p.Velocity=Vector2.right;
                p.LoadMissiles(ticks);
                Require(p.Stations[left].Ammo+p.Stations[right].Ammo==0,"missile loaded early or while moving");
                p.Velocity=default;
                p.LoadMissiles(ticks+1);
                int ready=p.Stations[left].Ammo+p.Stations[right].Ammo;
                Require(ready==Mathf.Clamp(5-2*load,0,2) && p.SpareMissiles==Mathf.Max(3-2*load,0) &&
                    team.Reserve==team.Capacity,"rail lost a spare or drew cargo");
            }
            Require(!p.WithinWeaponRange(VehicleLibrary.For("Tank"),far,p.RangeSquared),"empty launcher kept its range");
        }

        static void PassengerSeats()
        {
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var game=CheckTerrain.Flat().Duel(faction);
                var at=game.Map.Size.Center;
                Group Stage(Role role,float offset) => game.Groups[game.StageCheck(1,role,at+Vector2.right*offset).Id];
                var (carrier,hull)=game.Stage(1,Role.IFV,at);
                Require(carrier.Vehicle.Model==carrier.Vehicle.Build,$"{faction} is using another carrier");
                ArmorRig(game,carrier.Leader);
                var fire=Stage(Role.Guard,-12);
                var pair=Stage(Role.Sniper,12);
                bool bench=faction!=Faction.FreeTowns;
                Require(game.Board(fire,hull)==null && game.SeatsReserved(hull)==5 &&
                    (game.Board(pair,hull)==null)==bench && game.SeatsReserved(hull)==(bench ? 7 : 5),
                    $"wrong IFV reservation for {faction}");
                Require(game.AdvanceUntil(600,()=>game.SeatsReserved(hull)==0) && game.SeatsUsed(hull)==(bench ? 7 : 5),
                    $"IFV passenger count changed at the door for {faction}");
            }
        }

        static void PassengerBenches(Role role,Faction faction)
        {
            var game=CheckTerrain.Flat().Duel(faction);
            var at=game.Map.Size.Center;
            var (carrier,truck)=game.Stage(1,role,at);
            var squad=game.StageCheck(1,Role.Line,at-Vector2.right*12);
            bool Occupied() => game.FriendlyMotion(truck,0,1).PassengersAboard;
            Require(game.Board(game.Groups[squad.Id],truck)==null && !Occupied(),"a reservation opened the benches");
            Require(game.AdvanceUntil(600,()=>game.SeatsUsed(truck)!=0) && game.SeatsUsed(truck)==6 && Occupied(),
                role+" missing six passengers");
            if (role==Role.Hauler) Require(game.FriendlyMotion(truck,0,1).Loaded,"boarding hid freight");
            Require(!new VisibleEnemy(carrier.Leader,1,game.Ticks).Motion.PassengersAboard,"enemy report leaked riders");
            Require(game.Unload(truck)==null,role+" refused to unload");
            int landed=0;
            float previous=0;
            for (int i=0;i<600 && squad.Riding!=null;i++)
            {
                game.Tick();
                foreach (var p in squad.People)
                {
                    if (p.PassageStart>=0) continue;
                    int age=game.Ticks+p.PassageStart;
                    if (age<carrier.Stats.LandingTicks)
                        Require(p.Position.Equals(p.Doorway) && p.Velocity==Vector2.zero,role+" walked before landing");
                    if (age!=0) continue;
                    ++landed;
                    if (role==Role.Hauler)
                    {
                        float walk=carrier.Vehicle.Plates.TailgateWalk[p.Seat];
                        Require(walk>=previous && (game.Ticks-squad.UnloadStart-Profile.RiseTicks)*Skirmish.Step*Profile.AisleSpeed>=walk,
                            $"{faction} seat {p.Seat} passed through a passenger or skipped the aisle");
                        previous=walk;
                    }
                    foreach (var other in squad.People)
                        if (other!=p && !other.Aboard)
                            Require(Vector2.Distance(p.Position,other.Position)>=Skirmish.BodyGap,role+" landed on another passenger");
                }
            }
            Require(landed==squad.People.Length,role+" did not put everyone down");
            Require(squad.Riding==null && !Occupied(),"empty benches waited for the next report");
        }

        // Everybody gets a place at the door that they can walk to, never one inside the
        // truck or behind it. One place out of reach used to keep a whole squad standing there.
        // Somebody is parked on the chosen spot. The carrier stops beside him, and the squad gets out there and walks on.
        static void DropWhereItEnds()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var (_,carrier)=game.Stage(1,Role.IFV,at);
            var (rifles,squad)=game.Stage(1,Role.Line,at-Vector2.right*9);
            var stop=at+Vector2.right*70;
            var walk=stop+Vector2.up*25;
            game.StageCheck(1,Role.Hauler,stop);
            Require(game.Board(squad,carrier)==null && game.AdvanceUntil(800,()=>squad.Riding==carrier),"the squad never got in");
            Require(new BattleOrder(Request.DropOff,carrier){Point=stop,Teams=new(){squad},Heading=walk}.Apply(game).Ok,"the drop-off was refused");
            Require(game.AdvanceUntil(1600,()=>rifles.Riding==null && (rifles.Position-walk).sqrMagnitude<6*6),
                $"the squad was not let out beside a parked truck ({squad.Activity}, {rifles.Response})");
        }

        // One man is hit on the way to the carrier. The others see to him, and then all of them get in.
        static void CasualtyOnTheWay()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var (_,carrier)=game.Stage(1,Role.IFV,at);
            var (rifles,squad)=game.Stage(1,Role.Line,at-Vector2.right*35);
            Require(game.Board(squad,carrier)==null,"boarding refused");
            game.AdvanceTicks(140);
            rifles.People[3].Wound(true,game.Ticks);
            Require(game.AdvanceUntil(100,()=>rifles.PausedFor==OrderPause.Boarding) && squad.Boarding==carrier,"a man went down and boarding didn't wait for him");
            Require(game.AdvanceUntil(2400,()=>squad.Riding==carrier) && rifles.PausedFor==OrderPause.None && rifles.People.Count(p=>p.Aboard)==rifles.People.Length,
                $"the squad never went on to the carrier ({squad.Activity}, {rifles.Response})");
        }

        // A squad that got out is free again: medics go to the wounded nearby as if they had walked there.
        static void FreeAfterRide()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var (_,carrier)=game.Stage(1,Role.IFV,at);
            var (medics,aid)=game.Stage(1,Role.Medic,at-Vector2.right*9);
            var hurt=game.StageCheck(1,Role.Line,at-Vector2.right*24);
            Require(game.Board(aid,carrier)==null && game.AdvanceUntil(800,()=>aid.Riding==carrier),"the medics never got in");
            Require(new BattleOrder(Request.Unload,carrier).Apply(game).Ok && game.AdvanceUntil(800,()=>medics.Riding==null),"the medics never got out");
            foreach (var p in hurt.People) if (p.Slot>0) p.Wound(true,game.Ticks);
            Require(game.AdvanceUntil(600,()=>medics.People.Any(p=>p.Duty is Duty.Assisting or Duty.Carrying)),
                $"medics who got out of a carrier left the wounded lying ({aid.Activity})");
        }

        static void BoardingPlaces()
        {
            // Free Towns numbers its seats bench by bench, everybody else across.
            foreach (var army in new[]{ Faction.Union,Faction.FreeTowns })
            for (int bearing=0;bearing<360;bearing+=30)
            {
                var game=CheckTerrain.Flat().Duel(army);
                var at=game.Map.Size.Center;
                var truck=game.StageCheck(1,Role.Hauler,at);
                // Its nose fills the only gap in a wall.
                foreach (int flank in new[]{-1,1})
                    game.Map.Fence(Works.Sandbags,at+new Vector2(3,2*flank),at+new Vector2(3,16*flank));
                var squad=game.StageCheck(1,Role.Line,at+new Vector2(Mathf.Cos(bearing*Mathf.Deg2Rad),Mathf.Sin(bearing*Mathf.Deg2Rad))*22);
                Require(game.Board(game.Groups[squad.Id],game.Groups[truck.Id])==null,$"no door for a squad at {bearing} degrees");
                int placed=0;
                for (int i=0;i<45*Production.TicksPerSecond && squad.Riding==null;i++)
                {
                    game.Tick();
                    foreach (var p in squad.People)
                        foreach (var q in squad.People)
                            Require(p.PassageStart!=game.Ticks || q==p || q.PassageStart<=0 || truck.OnLeft(p.Seat)!=truck.OnLeft(q.Seat) ||
                                game.Ticks-q.PassageStart>=truck.Stats.SillTicks,
                                $"{army}: two men climb over the same half of the tailgate, from {bearing} degrees");
                    if (squad.Accepted.Purpose!=MovePurpose.Board || squad.Accepted.Kind!=Intent.Move || squad.LastOrder==placed) continue;
                    placed=squad.LastOrder;
                    foreach (var p in squad.People)
                        Require(game.Map.Routes.ParkedClear(squad.Destination,p.MarchGoal,Travel.Foot),
                            $"a place at the door lies in or behind the truck, from {bearing} degrees");
                }
                Require(squad.Riding==truck,$"a squad at {bearing} degrees stood at the truck without getting in");
            }
        }

        static void InfantryLaunchers()
        {
            var flat=CheckTerrain.Flat();
            var duel=flat.Duel(Faction.China,Faction.Union);
            duel.StageEncounter(0);
            var center=duel.Map.Size.Center;
            var vehicle=duel.StageCheck(1,Role.IFV,center).Leader;
            Silence(vehicle);
            var gunner=duel.StageCheck(-1,Role.AntiArmor,center+Vector2.right*58).Leader;
            gunner.Team.People.HoldShots(gunner);
            var poses=new System.Collections.Generic.List<VisibleEnemy>();
            bool Warning()
            {
                duel.VisibleEnemies(1,poses);
                return poses.Exists(e=>e.Key==gunner.Key && e.LauncherWarning);
            }
            int settle=gunner.ATWeapon.SettleTicks;
            Require(duel.AdvanceUntil(settle,()=>gunner.AimTicks>=2) && Warning() &&
                gunner.Threatens(vehicle,duel.Ticks) && duel.Groups[vehicle.Team.Id].IncomingAt>=0,
                "A spotted launcher gave no warning to the vehicle or its commander");
            gunner.Strain=Laws.Pressure;
            Require(!gunner.Pinned && gunner.MinimumAim==2*settle,"Pressure did not slow the lock");
            int ammo=gunner.BlastAmmo;
            gunner.Strain=1;
            Require(gunner.AimTicks==0 && !Warning() && gunner.BlastAmmo==ammo,"Pinning left the launcher aiming");
            gunner.Strain=0;
            Require(duel.AdvanceUntil(settle,()=>gunner.AimTicks>=2) && Warning(),"Launcher failed to reacquire");
            duel.Map.AddSmoke((center+Vector2.right*12).World(0),duel.Ticks-50,1);
            duel.Tick();
            Require(!Warning() && gunner.AimTicks==0 && gunner.BlastAmmo==ammo,"Smoke left a stale launcher warning");

            var ambush=flat.Duel(Faction.FreeTowns,Faction.Union);
            ambush.StageEncounter(0);
            var truck=ambush.StageCheck(1,Role.Hauler,center);
            var hidden=ambush.StageCheck(-1,Role.AntiArmor,center+Vector2.right*(Laws.Eye.Clear+25));
            Require(ambush.AdvanceUntil(settle,()=>hidden.Leader.AimTicks>=2 && hidden.Leader.Target==truck.Leader),"No concealed lock");
            ambush.VisibleEnemies(1,poses);
            Require(!poses.Exists(e=>e.Key==hidden.Leader.Key || e.LauncherWarning) &&
                ambush.Groups[truck.Id].IncomingAt<0 && !hidden.Leader.Threatens(truck.Leader,ambush.Ticks),
                "Unseen launcher alerted the crew or gave away its position");

            void Crossing(Faction faction,bool move=false,bool smoke=false,Faction foe=Faction.China,Role role=Role.Tank)
            {
                var game=flat.Duel(faction,foe,1273);
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var (squad,report)=game.Stage(1,Role.AntiArmor,at);
                var p=squad.Leader;
                squad.Reserve=0;
                // Only the launcher is on trial. Its escorts can now see a watching gunner.
                squad.People.HoldShots(p);
                p.BlastAmmo=1;
                var target=game.StageCheck(-1,role,at+Vector2.right*58);
                var hull=target.Leader;
                target.DirectFire(0,hold:true);
                hull.Crew.InterceptorsSpent=VehicleCrew.TrophyLoad;
                hull.Crew.SmokeSpent=target.Vehicle.SmokeBanks;
                Require(report.ATWeapon==p.ATWeapon && report.Reports[0].WeaponRange==p.Range,
                    $"{faction} reported another launcher's range");
                if (smoke && faction==Faction.Union)
                {
                    while (game.Ticks<80 && p.AimTicks<p.ATWeapon.SettleTicks-2) game.Tick();
                    Require(p.AimTicks>0 && game.Shots.Count==0,"Missing unfinished lock");
                    game.Map.AddSmoke((p.Position+Vector2.right*12).World(0),game.Ticks-50,-1);
                    game.Tick();
                    Require(p.AimTicks==0 && p.BlastAmmo==1,"Smoke did not interrupt the lock");
                    game.Map.Smoke.Clear();
                    int clear=game.Ticks;
                    while (game.Ticks<clear+100 && game.Shots.Count==0) game.Tick();
                    Require(game.Shots.Count>0 && game.Ticks-clear>=p.ATWeapon.SettleTicks,"Failed to reacquire from scratch");
                    return;
                }
                while (game.Ticks<100 && game.Shots.Count==0)
                {
                    CheckLuck.Next(p,.05f,.05f); // Well aimed. Now and then a rocket goes wide.
                    game.Tick();
                    // It stays in his hands: no change of weapon hidden in the search.
                    Require(p.LauncherInHand,$"{faction} unslung its primary launcher");
                }
                Require(game.Shots.Count>0 && game.Shots[0].ArmorDamage>0 && p.BlastAmmo==0 &&
                    game.Ticks>=p.ATWeapon.SettleTicks && p.NextRound==game.Ticks+p.ATWeapon.ReloadTicks,
                    $"{faction} failed to prepare a last-round hit");
                Require(p.ATWeapon.Guided || game.Ticks-p.AcquiredAt<LauncherSpec.UnslingTicks,
                    $"{faction} took a full weapon change to fire its primary rocket");
                var first=game.Shots[0];
                if (move) Require(p.Accept(game.Map,p.Position+Vector2.up*6,p.LastOrder+1),"Move refused during guidance");
                if (smoke) game.Map.AddSmoke((p.Position+Vector2.right*12).World(0),game.Ticks-50,-1);
                hull.Put(hull.Position+Vector2.up*8);
                while (game.Ticks<first.Tick+Shot.MaxFlight && game.Ticks<game.AllShots[0].LandingTick) game.Tick();
                bool follows=faction==Faction.Union || faction==Faction.Frontier && !move && !smoke;
                Require((hull.Injuries>0)==follows && hull.PendingArmorDamage==0,
                    $"{faction} tracking after move {move}, smoke {smoke} left {hull.Injuries} damage and {hull.PendingArmorDamage} pending");
                if (faction==Faction.Union)
                    Require(first.ImpactNormal.y>.8f && first.ArmorDamage>7,$"The lofted round hit the front of the {hull.Team.Vehicle.Model} instead of its roof");
            }
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                Crossing(faction);
                Crossing(Faction.Union,foe:faction);
                Crossing(Faction.Union,foe:faction,role:Role.IFV);
            }
            Crossing(Faction.Union,move:true);
            Crossing(Faction.Union,smoke:true);
            Crossing(Faction.Frontier,move:true);
            Crossing(Faction.Frontier,smoke:true);
        }

        static void WreckFaces()
        {
            var game=CheckTerrain.Flat().Duel(Faction.Frontier);
            game.StageEncounter(0);
            var at=game.Map.Size.Center;
            foreach (var role in new[]{Role.Tank,Role.IFV})
            foreach (var (weapon,from,loaded,side) in new[]{
                (Weapon.Cannon,Vector2.up,true,true), (Weapon.Launcher,Vector2.up,true,true),
                (Weapon.Cannon,Vector2.up,false,false), (Weapon.Launcher,Vector2.left,true,false)})
            {
                var hull=game.StageCheck(1,role,at).Leader;
                hull.Injuries=hull.Team.Durability-1;
                if (!loaded) hull.Ammo=hull.BlastAmmo=0;
                var shot=game.StageHullHit(hull,weapon,from);
                while (game.Ticks<shot.LandingTick) game.Tick();
                Require(hull.Health==Condition.Dead && hull.LoadedSideLoss==side,$"Wrong {role} wreck after {weapon}");
                at+=Vector2.up*40;
            }
        }

        static void TankHunters()
        {
            foreach (var role in new[]{Role.SPG9,Role.AFT10})
            {
                bool missile=role==Role.AFT10;
                var game=CheckTerrain.Flat().Duel(Profile.HunterFaction(role),Faction.Frontier);
                game.StageEncounter(1);
                var at=game.Map.Size.Center;
                var gun=game.StageCheck(1,role,at-Vector2.right*(missile ? 125 : 30)).Leader;
                var tank=game.StageQuiet(-1,Role.Tank,at+Vector2.right*(missile ? 125 : 30));
                tank.Leader.Crew.SmokeSpent=tank.Vehicle.SmokeBanks;
                var spec=gun.Team.Vehicle;
                int load=spec.Gun.Capacity;
                Require(gun.Ammo==load && gun.Team.CrewSize==3 && gun.Team.Stats.Seats==0,"Wrong crew or initial load");
                if (!missile)
                {
                    var pickup=new System.Collections.Generic.List<Group>{game.Groups[gun.Team.Id]};
                    Require(game.DirectFire(pickup,null,true,out int n,out _)==null && n==1 && gun.Team.HoldFire,
                        "Pickup ignored cease fire");
                    Require(game.DirectFire(pickup,tank.Leader.Key,false,out n,out _)==null && n==1 && !gun.Team.HoldFire,
                        "Pickup could not focus on a visible tank");
                }
                if (missile)
                {
                    Require(!gun.WithinWeaponRange(VehicleLibrary.For("Tank"),150*150,gun.RangeSquared) &&
                        !gun.DirectWeapon(null),"Missile carrier acquired a close or foot target");
                    game.Headquarters.Receive(new Sighting(tank.Leader,0,"Scout"),0);
                    game.AdvanceTicks(80);
                    Require(gun.Target==null && gun.Ammo==load,"A stale report alone guided the launcher");
                    var watcher=game.StageQuiet(1,Role.Line,tank.Position+Vector2.up*35);
                }
                Require(game.AdvanceUntil(240,()=>gun.Ammo!=load) && gun.Ammo==load-1 && game.Shots.Count>0,
                    role+" did not fire at a witnessed vehicle");
                var launch=game.Shots[^1];
                Require(launch.Mount==VehicleMount.Main && launch.Weapon==(missile ? Weapon.Launcher : Weapon.Cannon) &&
                    launch.TubeIndex==(missile ? 0 : -1),role+" spent the wrong round or used the wrong exit");
                if (missile)
                {
                    Require(launch.ArmorDamage>0 && tank.Leader.PendingArmorDamage==launch.ArmorDamage,
                        "Observer test needs a missile on course to hit");
                    tank.Leader.Injuries=tank.Durability-1;
                    game.Observe(gun);
                    Require(gun.Target==tank.Leader,"A lethal reservation broke its own guidance");
                    tank.Leader.Injuries=0;
                    game.Map.AddSmoke(tank.Position.World(0),game.Ticks-50,-1);
                    game.Tick();
                    var driver=tank.Leader;
                    driver.Put(driver.Position+Vector2.up*8);
                    while (game.Ticks<=launch.LandingTick) game.Tick();
                    Require(driver.PendingArmorDamage==0 && driver.Injuries==0,
                        "The seeker followed the tank out of early smoke");
                }
                else Require(!launch.BlastRound && launch.Caliber==73 && gun.CrewPresent(1) && gun.CrewPresent(2) &&
                    new Motion(gun,1,game.Ticks).CrewRise(2)>0 &&
                    gun.NextRound-game.Ticks==spec.Gun.ReloadTicks,"Pickup did not expose the loader after firing HEAT");
                int stock=gun.Team.Stats.RoundCost;
                gun.ReloadVehicle(ref stock,stock);
                Require(stock==0 && gun.Ammo==load && gun.BlastAmmo==gun.Team.Stats.BlastFor(gun.Team.Equipment),
                    role+" did not replace the missing round");
            }
        }

        static void MissileFuse()
        {
            foreach (var (clock,expected) in new[]{
                (LauncherSpec.Javelin.TicksAt150,56),(LauncherSpec.Kornet.TicksAt150,28),
                (VehicleLibrary.For("IFV").MissileTicksAt150,34),(VehicleLibrary.For("ChinaIFV").MissileTicksAt150,44),
                (VehicleLibrary.For("RivalIFV").MissileTicksAt150,24),(VehicleLibrary.For("RivalTank").MissileTicksAt150,24),
                (VehicleLibrary.For("ChinaAFT10").MissileTicksAt150,80)})
            {
                Shot Launch(float range) => new Shot(default,Vector3.right*range,1,1,true,true,Weapon.Launcher,
                    Strike.Armor,tubeIndex:expected==80 ? 0 : -1,missileTicksAt150:clock);
                var shot=Launch(expected==80 ? VehicleLibrary.MissileCarrierRange : VehicleLibrary.ArmorRange);
                var departure=new Shot(shot,shot.Impact);
                Require(Launch(150).FlightTicks==expected && Launch(300).FlightTicks==2*expected-4 &&
                    shot.FlightTicks<=Shot.MaxFlight && shot.HistoryTicks>=shot.FlightTicks+10 &&
                    departure.HistoryTicks==shot.HistoryTicks && new Shot(departure).HistoryTicks==shot.HistoryTicks,
                    "Missile clock or redacted history dropped a flight");
            }
            var flat=CheckTerrain.Flat();
            {
                var game=flat.Duel(Faction.Frontier);
                game.StageEncounter(0);
                var map=game.Map;
                var at=map.Size.Center;
                var gun=game.StageCheck(1,Role.AntiArmor,at-Vector2.right*150).Leader;
                var hull=game.StageCheck(-1,Role.Tank,at).Leader;
                var muzzle=gun.Position.World(1.2f);
                var point=hull.Position.World(1.2f);
                var house=new Structure(map.Structures.Count,"Farm","House",at-Vector2.right*15+Vector2.up*11,0,4,map.Routes);
                map.Structures.Add(house);
                bool Clear() => game.MissileLane(gun,muzzle,point,hull,false);
                Require(Clear(),"A house off the line stopped a clear missile");
                hull.Velocity=Vector2.up*9;
                Require(!Clear(),"A missile was allowed as the vehicle crossed behind a house");
                hull.Velocity=-hull.Velocity;
                Require(Clear(),"A missile stayed blocked after the vehicle turned away");
                map.Structures.Add(new Structure(map.Structures.Count,"Farm","House",at-Vector2.right*35,0,4,map.Routes));
                Require(!Clear(),"A projected opening let a missile through a wall at launch");
            }
            {
                var game=flat.Encounter();
                var tank=game.StageCheck(-1,Role.Tank,game.Map.Size.Center);
                var driver=tank.Leader;
                tank.Accepted.Kind=Intent.Hold;
                game.Tick(); // Register the hull in traffic.
                driver.EvadeStrike(game.Map,game.Ticks);
                Require(!driver.Driver.ReverseStop.HasValue && !driver.TravelPending,"a warning overrode Hold");
                tank.Accepted.Kind=Intent.Move;
                driver.EvadeStrike(game.Map,game.Ticks);
                Require(driver.Driver.ReverseStop.HasValue,"a released crew could not back away on clear ground");
            }
            bool live=false, dud=false;
            for (int seed=0;seed<96 && !(live && dud);seed++)
            {
                var game=flat.Duel(seed:seed);
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var team=game.StageCheck(1,Role.AntiArmor,at);
                var target=game.StageCheck(-1,Role.Hauler,at+Vector2.right*65).Leader;
                team.DirectFire(0,hold:true);
                target.Team.DirectFire(0,hold:true);
                var shot=game.StageShot(team.Leader,target);
                Require(shot.Hit && !shot.Dud && target.LethalHitPending,"a fuse reported before impact or failed to reserve");
                while (game.Ticks+1<shot.LandingTick) game.Tick();
                uint state=team.Leader.DrawState;
                bool expectedDud=Dice.Roll(ref state)>=LauncherSpec.Reliability;
                game.Tick();
                var result=game.Shots[0];
                Require(result.Dud==expectedDud && team.Leader.DrawState==state,"a guided impact did not draw exactly one fuse");
                Require(result.Strike==Strike.Armor && target.PendingArmorDamage==0 && result.Dud!=result.Hit &&
                    result.Dud==game.AllShots[0].Dud,"missile settlement disagreed with its report");
                if (result.Dud)
                {
                    Require(target.Mobile && target.Injuries==0 && target.DamageTick<0 && result.ArmorDamage==0,
                        "a dud damaged its target");
                    dud=true;
                }
                else
                {
                    Require(target.Health==Condition.Dead,"a working missile spared the truck");
                    live=true;
                }
            }
            Require(live && dud,"missing live or failed missile fuse");
        }

        static void TubeMissiles()
        {
            foreach (var role in new[]{Role.Tank,Role.IFV})
            {
                var game=CheckTerrain.Flat().Duel(Faction.Frontier,Faction.China);
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var hull=game.StageCheck(1,role,at).Leader;
                var target=game.StageQuiet(-1,Role.Tank,at+Vector2.right*230);
                target.Leader.Crew.SmokeSpent=target.Vehicle.SmokeBanks;
                var spec=hull.Team.Vehicle;
                int tube=spec.TubeIndex;
                int exit=Array.FindIndex(spec.Secondary,m=>m.Id==VehicleMount.Aux);
                int initial=hull.Stations[tube].Ammo+hull.SpareMissiles;
                int fired=0, shells=0;
                for (int i=0;i<spec.MissileLoadTicks+320 && fired<2;i++)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=1) continue;
                        if (shot.Weapon!=Weapon.Launcher) { ++shells; continue; }
                        ++fired;
                        Require(shot.Mount==(role==Role.Tank ? VehicleMount.Main : VehicleMount.Aux) &&
                            (role==Role.Tank ? hull.FireUntil>game.Ticks && hull.NextRound==hull.Stations[tube].Ready :
                            hull.Stations[exit].FiredAt==game.Ticks && hull.Stations[exit].Ready==hull.Stations[tube].Ready),
                            "missile lost its firing barrel or shared reload");
                    }
                }
                Require(fired==2 && hull.Stations[tube].Ammo+hull.SpareMissiles==initial-fired && shells==(role==Role.Tank ? 1 : 0),
                    $"{role} fired {shells} shells and {fired} missiles beyond autocannon range");
            }
        }

        static void ArmorRig(Skirmish game,Person hull)
        {
            var spec=hull.Team.Vehicle;
            var rig=Resources.Load<GameObject>("Field/Models/"+spec.Model).transform;
            Transform Part(string name) => rig.Find(spec.Model+"_"+name);
            Require(Part("SeatDriver") && Part("SeatGunner") && Part("SeatCommander") &&
                (Part("SeatLoader")!=null)==(hull.Team.CrewSize==4),spec.Model+" has the wrong crew seats");
            int seats=hull.Team.Stats.SeatsFor(hull.Team.Equipment);
            for (int i=0;i<=seats;i++)
                Require((Part("SeatPassenger"+i)!=null)==(i<seats),spec.Model+" passenger seats differ from boarding");
            Require((Part("SmokeL")!=null)==(spec.SmokeBanks>0) && (Part("SmokeR")!=null)==(spec.SmokeBanks>0),
                spec.Model+" has the wrong smoke banks");
            float inner=Mathf.Abs(Part("HitTrackLMax").localPosition.x),outer=Mathf.Abs(Part("HitTrackLMin").localPosition.x);
            Require(Mathf.Abs((inner+outer)*.5f-spec.HalfTrack)<.001f && Mathf.Abs((outer-inner)*.5f-spec.Ride.Tread)<.001f,
                spec.Model+" rides outside its track plates");

            hull.Facing=hull.TurretFacing=Vector2.right;
            var origin=hull.Position.World(hull.PhysicalBed(game.Map).Height);
            for (int i=0;i<hull.Stations.Length;i++)
            {
                var gun=spec.Secondary[i];
                string name=gun.Exit==VehicleMount.Main ? "" : gun.Exit.ToString();
                var tip=Part(name+"Emitter") ?? Part(name);
                Require(tip,spec.Model+" missing emitter for "+gun.Id);
                var local=tip.localPosition;
                var expected=origin+new Vector3(-local.z,local.y,local.x);
                hull.Stations[i].Facing=Vector2.right;
                Require((game.StationMuzzle(hull,i)-expected).sqrMagnitude<.000001f,spec.Model+" missed "+gun.Id+" muzzle");
                if (gun.Shared) continue;
                // With a 90 degree turn the hinge swings around the ring before the barrel pitches.
                var ring=Part(name+"Turret").localPosition;
                var cradle=Part(name+"Cradle").localPosition;
                hull.Stations[i].Facing=Vector2.up;
                hull.Stations[i].Slope=.5f;
                var hinge=origin+new Vector3(-ring.z,cradle.y,ring.x)+(ring-cradle).Ground().World(0);
                var tilted=hinge+(cradle.z-local.z)*new Vector3(0,.5f,1).normalized;
                Require((game.StationMuzzle(hull,i)-tilted).sqrMagnitude<.000001f,spec.Model+" lost "+name+" axes");
            }
        }

        static void OpenPosts()
        {
            var game=CheckTerrain.Flat().Duel(thorn:Faction.FreeTowns);
            var at=game.Map.Size.Center;
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            var from=at+Vector2.right*30;
            var rifle=game.StageCheck(-1,Role.Line,from+Vector2.right*15).Leader;
            float Chance() => game.VehicleEngagementChance(rifle,tank,45);
            float raised=Chance();
            tank.ShelterCrewUntil=100;
            for (int t=1;t<=10;t++) tank.AdvanceCrew(t);
            Require(tank.HasOpenTarget(from) && Mathf.Abs(new Motion(tank,.5f,10).CrewRise(3)-.525f)<.001f,
                "the moving loader and the open lid lost the same clock");
            Require(raised>Chance() && Chance()>0,"a lowering loader kept the same target area");
            for (int t=11;t<=20;t++) tank.AdvanceCrew(t);
            Require(Chance()==0,"a closed tank still offered a rifle target");
            Require(!tank.HasOpenTarget(from) && new Motion(tank,1,20).CrewRise(3)==0,"a shut lid showed its loader");
            for (int t=21;t<=40;t++)
            {
                Require(!tank.AtGun(),"a partly raised gunner fired");
                tank.AdvanceCrew(t);
            }
            Require(tank.AtGun(),"the gun never became available");
            tank.FireUntil=50;
            tank.NextRound=110;
            tank.AdvanceCrew(41);
            Require(!tank.AtGun(),"the loader manned two guns at once");

            var pickup=game.StageCheck(-1,Role.Warden,from);
            var hull=pickup.Leader;
            hull.Facing=hull.TurretFacing=Vector2.right;
            var gunner=pickup.Vehicle.OpenSeats[0];
            var pivot=pickup.Vehicle.Plates.Pivot;
            gunner.Visible(hull,at,1,out var forward,out _);
            hull.TurretFacing=Vector2.up;
            gunner.Visible(hull,at,1,out var turned,out _);
            Require((forward-hull.Position-gunner.Anchor).magnitude<.001f &&
                (turned-hull.Position-pivot-Vector2.Perpendicular(gunner.GunOffset)).magnitude<.001f &&
                (turned-forward).sqrMagnitude>.01f,"the pickup gunner did not follow the gun around its ring");
            hull.TurretFacing=Vector2.right;
            var riders=game.StageCheck(-1,Role.Line,from+Vector2.up*6);
            // The last one is still on his way over the tailgate. He can be seen, so he can be hit.
            for (int i=0;i<6;i++) riders.People[i].SeatPassenger(pickup,i,1,i<5 ? 0 : 1);
            Vector2 flank=from+Vector2.up*30, ahead=from+Vector2.right*30;
            float Seen(int seat,Vector2 eye) => hull.Team.Vehicle.OpenSeats[seat-1].Visible(hull,eye,
                Person.ReadRise(hull.CrewPositions,seat),out _,out _);
            Vector3 impact=default;
            for (int t=1;t<=14;t++) hull.AdvanceCrew(t);
            Require(hull.PickSeat(game.Map,flank,.999f*hull.OpenArea(flank),ref impact)==7,"the last seated passenger was unreachable");
            hull.ShelterCrewUntil=40;
            for (int t=15;t<=28;t++) hull.AdvanceCrew(t);
            // The cab covers the man at the gun and whoever sits on its far side. The rail is wider than the cab, so from
            // straight ahead all six riders show.
            Require(new Motion(hull,1,28).CrewRise(1)==0 && Seen(1,ahead)==0 && Seen(1,flank)>0,"cab or bed concealed the wrong gunner");
            for (int i=0;i<6;i++)
            {
                bool left=i<3;
                Require(Seen(i+2,ahead)>.3f && Seen(i+2,ahead+20*(left ? Vector2.up : Vector2.down))>.3f &&
                    Seen(i+2,ahead-20*(left ? Vector2.up : Vector2.down))==0,"the cab covered the wrong rider "+i);
                // Over the side wall his boots hang on the outside of it.
                Require(Mathf.Abs(Seen(i+2,flank)-Seen(i+2,2*from-flank))>.4f && Seen(i+2,flank)>Seen(i+2,2*from-flank)==left,
                    "the wall covered the wrong side of rider "+i);
            }
            hull.Crew.Disabled=true;
            Require(hull.CrewPresent(1) && hull.CrewPresent(2) && hull.CrewPresent(7),"a stopped pickup hid the gunner or riders");
            var onlooker=game.StageCheck(1,Role.Line,flank).Leader;
            onlooker.Facing=Vector2.down;
            game.Observe(onlooker);
            Require(onlooker.Target==hull,"rifle ignored visible riders when the cab was disabled");
            hull.Crew.Disabled=false;
            for (int seat=1;seat<=7;seat++)
            {
                int chosen=hull.PickSeat(game.Map,flank,0,ref impact);
                Require(chosen==seat && hull.StillExposed(game.Map,seat,flank,impact),"missing bed position "+seat);
                int before=seat==1 ? 0 : riders.People[seat-2].Injuries;
                hull.HitOpenSeat(seat,29,default);
                if (seat==1) Require(hull.Crew.GunnerHurt && !hull.AtGun(),"a wounded gunner fired");
                else
                {
                    var rider=riders.People[seat-2];
                    Require(rider.Injuries==before+1 && rider.Aboard,"the passenger hit went to another seat");
                    rider.ClearSeat();
                }
                Require(!hull.StillExposed(game.Map,seat,flank,impact),"vacant bench still took hits");
            }
            hull.Crew.Disabled=true;
            game.IndexPeople();
            game.Observe(onlooker);
            Require(onlooker.Target!=hull,"empty disabled pickup still drew fire after the last rider left");
        }

        static void RiderInFlight(bool duck)
        {
            var game=CheckTerrain.Flat().Duel(thorn:Faction.FreeTowns);
            var at=game.Map.Size.Center;
            var pickup=game.StageCheck(-1,Role.Warden,at);
            var hull=pickup.Leader;
            hull.Put(at);
            hull.Facing=hull.PreviousFacing=Vector2.right;
            var rider=game.StageCheck(-1,Role.Line,at+Vector2.up*6).Leader;
            rider.SeatPassenger(pickup,2,1,0);
            const int seat=4;
            for (int i=1;i<=14;i++) hull.AdvanceCrew(i);
            var place=pickup.Vehicle.OpenSeats[seat-1];
            place.Visible(hull,at-Vector2.right*40,1,out var centre,out float top);
            var bed=hull.PhysicalBed(game.Map).Height;
            var aim=centre.World(bed+top-.1f);
            var box=pickup.Vehicle.Plates.Hull.center;
            var cab=(at+Vector2.right*box.x).World(bed+box.y);
            var muzzle=aim+(aim-cab).normalized*60;
            Require(hull.StillExposed(game.Map,seat,muzzle.Ground(),aim),"the rider never showed above the rail");
            var shot=new Shot(muzzle,aim,1,game.Ticks,true,true,Weapon.MountedGun,Strike.Armor,struckVehicle:hull.Key);
            game.StageFlight(shot,hull,seat:seat);
            if (duck)
            {
                hull.ShelterCrewUntil=Person.QuietTicks;
                for (int i=1;i<=14;i++) hull.AdvanceCrew(i);
                Require(!hull.StillExposed(game.Map,seat,muzzle.Ground(),aim),"the rider did not duck");
            }
            while (game.Ticks<game.AllShots[0].LandingTick) game.Tick();
            Require(game.AllShots[0].Strike==Strike.Armor && rider.Injuries==(duck ? 0 : 1) && hull.Crew.CabHits==(duck ? 1 : 0),
                $"ducked {duck}, round struck {game.AllShots[0].Strike}, rider wounds {rider.Injuries}, cab hits {hull.Crew.CabHits}");
        }

        static void MainStores()
        {
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var game=CheckTerrain.Flat().Duel(faction);
                foreach (var role in new[]{Role.Tank,Role.IFV,Role.Badger})
                {
                    if (role==Role.Badger && faction is not (Faction.Union or Faction.China)) continue;
                    var (unit,group)=game.Stage(1,role,game.Map.Size.Center);
                    var p=unit.Leader;
                    var gun=unit.Vehicle.Gun;
                    int expected=unit.Vehicle.Build switch
                    {
                        "Tank"=>42, "RivalTank"=>37, "ChinaTank"=>41, "FreeTank"=>40,
                        "IFV"=>900, "FreeIFV"=>500, "Badger"=>69, "ChinaBadger"=>24, _=>180
                    };
                    if (role==Role.IFV)
                        Require(gun.Burst==(faction==Faction.FreeTowns ? 13 : 3),unit.Vehicle.Build+" wrong burst");
                    Require(p.Ammo==expected && group.ReportedAmmo==(expected,expected),unit.Vehicle.Build+" wrong issued load");
                    for (int n=1;n<=expected;n++)
                    {
                        Require(p.SpendRound(),"ran dry before the last round");
                        if (role==Role.Tank && n<expected)
                        {
                            bool manual=unit.Vehicle.Autoloader && n>=gun.ReadyRounds;
                            int cycle=p.LoadCannon(1,gun.ReloadTicks);
                            Require(manual ? cycle==VehicleLibrary.ManualCycle && cycle>gun.ReloadTicks :
                                cycle==gun.ReloadTicks,unit.Vehicle.Build+" wrong loading cycle at round "+n);
                        }
                        if (role==Role.IFV)
                            Require(gun.ChangeFeed(ref p.PersonalFeed,p.Ammo)==(unit.Vehicle.Build switch
                            {
                                "IFV"=>n is 300 or 600, "FreeIFV"=>n is 100 or 200 or 300 or 400, _=>false
                            }),"wrong feed change");
                    }
                    int stores=expected*unit.Stats.RoundCost;
                    Require(!p.SpendRound() && p.Rearm().total==stores && p.ReloadVehicle(ref stores,stores)>0 &&
                        stores==0 && p.Ammo==expected && !p.NeedsVehicleAmmo,unit.Vehicle.Build+" main refill mismatch");
                    if (role!=Role.IFV || gun.ReadyRounds==gun.Capacity) continue;
                    p.PersonalFeed.Loaded=2;
                    p.Ammo-=10;
                    stores=5;
                    Require(p.ReloadVehicle(ref stores,stores)==5 && p.SpendRound() && !gun.ChangeFeed(ref p.PersonalFeed,p.Ammo) &&
                        p.SpendRound() && gun.ChangeFeed(ref p.PersonalFeed,p.Ammo),"partial supply reset the belt");

                    // The last round interrupts its burst. The next belt comes from on board.
                    var mark=game.StageCheck(-1,Role.Line,p.Position+Vector2.right*50).Leader;
                    p.PersonalFeed.Loaded=1;
                    Require(p.SpendRound(),"no round for feed check");
                    game.StageShot(p,mark);
                    int next=game.Ticks+gun.Feed.swap;
                    Require(p.Burst==0 && p.NextRound==next && !p.Ready(next-1) && p.Ready(next),
                        unit.Vehicle.Build+" did not wait for its own feed");
                }
            }
        }

        static void Loaders()
        {
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var game=CheckTerrain.Flat().Duel(faction);
                var at=game.Map.Size.Center;
                var hull=game.StageCheck(1,Role.Tank,at).Leader;
                var spec=hull.Team.Vehicle;
                Require(spec.Model==spec.Build && spec.Model==hull.Team.Stats.BuildFor(faction),
                    faction+" received another tank's rig");
                ArmorRig(game,hull);
                int duration=spec.Gun.ReloadTicks;
                int loader=Array.FindIndex(spec.Secondary,m=>m.Id==VehicleMount.Loader);
                int crew=loader>=0 ? 4 : 3;
                Require(hull.Team.CrewSize==crew && game.Groups[hull.Team.Id].CrewSize==crew &&
                    game.Company.UnitPersonnel(Role.Tank)==crew,spec.Build+" charged or reported the wrong crew");
                for (int i=0;i<spec.Secondary.Length;i++)
                {
                    var gun=spec.Secondary[i];
                    int seat=gun.Id switch { VehicleMount.Roof=>2, VehicleMount.Loader=>3, _=>1 };
                    Require(gun.Seat==seat && seat<crew,spec.Build+" assigned the wrong operator to "+gun.Id);
                    hull.Stations[i].FiredAt=1;
                    Require((new Motion(hull,1,2).CrewRise(seat)>0)==gun.Exposed,spec.Build+" exposed the wrong crew member");
                    hull.Stations[i].FiredAt=-1;
                }
                Require(hull.LoadCannon(1,duration)==duration,"fresh loader took a penalty");
                if (loader>=0)
                {
                    hull.Stations[loader].FiredAt=1;
                    Require(hull.LoadCannon(2,duration)>duration,"hatch gunner loaded without coming down");
                    hull.Crew.Wound(3);
                    Require(hull.LoadCannon(2,duration)==duration*3/2,"loader casualty did not slow the next round");
                }
                else
                {
                    hull.Crew.Wound(2);
                    Require(spec.Autoloader && hull.LoadCannon(2,duration)==duration,"commander wound slowed the carousel");
                }
            }
        }

        static void FacingArmor()
        {
            var game=CheckTerrain.Flat().Duel(thorn:Faction.FreeTowns);
            var at=game.Map.Size.Center;
            var modern=game.StageCheck(1,Role.Tank,at).Leader;
            var old=game.StageCheck(-1,Role.Tank,at+Vector2.right*110).Leader;
            var path=new ShotPath { Contact=modern,Point=at.World(1) };
            Shot From(byte caliber) => new(old.Position.World(1),path.Point,-1,0,true,true,
                caliber<100 ? Weapon.Autocannon : Weapon.Cannon,Strike.Armor,path:path,caliber:caliber);
            var shot=From(old.Team.Vehicle.MainCaliber);
            var seen=new Sighting(modern,0,"Patrol");
            Require(seen.Vehicle==modern.Team.Vehicle &&
                Shot.HullDamage(Weapon.Cannon,old.Team.Vehicle.MainCaliber,false,seen.Shape,
                    seen.Vehicle,seen.Facing,shot.Muzzle,shot.Impact,default)==shot.ArmorDamage,
                "reported bow protection disagrees with the shot");
            var bore=modern.Team.Vehicle.MainCaliber;
            int Bow(float range,float cosine) => Shot.HullDamage(Weapon.Cannon,bore,false,seen.Shape,seen.Vehicle,
                true,false,range,cosine);
            Require(Bow(40,1)>Bow(300,1) && Bow(40,1)>Bow(40,.8f) && Bow(40,.5f)==0,
                "range or obliquity did not take work out of the same round");
            Require(Laws.Plate(old.Team.Vehicle,Role.Tank,true,false,true)>Laws.Plate(old.Team.Vehicle,Role.Tank,true,false,false),
                "the steel turret and hull shared a plate");
            Require(From(30).ArmorDamage==0 && shot.ArmorDamage<From(modern.Team.Vehicle.MainCaliber).ArmorDamage,
                "light cannon or old sabot matched a modern gun against the bow");
            modern.TurretFacing=Vector2.up;
            Require(shot.SameArmorDamage(path),"turret rotation exposed the hull side");
            modern.Facing=Vector2.up;
            var side=new Shot(shot,path,Strike.Armor,0,1,0,false);
            Require(!shot.SameArmorDamage(path) && side.ArmorDamage>shot.ArmorDamage,"turning in flight did not expose the flank");
            modern.Facing=Vector2.left;
            Require(From(30).ArmorDamage>0 && From(115).ArmorDamage>side.ArmorDamage,"rear plate ignored");
            path.Contact=old;
            old.Facing=Vector2.right;
            Require(From(120).ArmorDamage>shot.ArmorDamage,"steel bow stopped the wrong shell");

            var rigs=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,
                alderFaction:Faction.China,thornFaction:Faction.Frontier));
            var tracked=rigs.StageCheck(-1,Role.Sokol,at);
            var truck=rigs.StageCheck(1,Role.Sokol,at+Vector2.up*50);
            var rifle=rigs.StageCheck(1,Role.Line,at+Vector2.right*30).Leader;
            void CabHit(Person hull)
            {
                var cab=hull.Position.World(1);
                rigs.Impact(new Shot(cab-Vector3.right*30,cab,-hull.Team.Side,0,true,true,
                    Weapon.Rifle,Strike.Armor),hull,null,false);
            }
            foreach (var gun in new[]{tracked,truck})
            {
                var report=new Sighting(gun.Leader,0,"Patrol");
                var card=rigs.Desk(gun.Side).Units[gun.Id];
                bool plated=gun==tracked;
                Require(card.Vehicle==gun.Vehicle && report.Vehicle==gun.Vehicle &&
                    report.Armored==plated && card.Durability==(plated ? 8 : 1) &&
                    rifle.DirectWeapon(report.Vehicle)!=plated && rifle.CanFireAt(gun.Leader)!=plated,
                    "reported howitzer lost its chassis or allowed rifle fire through armour");
                for (int i=0;i<5;i++) CabHit(gun.Leader);
                Require(gun.Leader.Crew.Disabled!=plated && gun.Leader.Crew.CabHits==(plated ? 0 : 5),
                    "rifle hits ignored howitzer cab protection");
            }
            var lane=at;
            foreach (var role in new[]{Role.Warden,Role.Branik,Role.SPG9})
            {
                lane-=Vector2.right*25;
                var pickup=rigs.StageCheck(-1,role,lane);
                path.Contact=pickup.Leader;
                Require(!pickup.Armored && pickup.Durability==1 && pickup.Vehicle.CabHitsToDisable==3 &&
                    rifle.CanFireAt(pickup.Leader) && From(23).ArmorDamage>=pickup.Durability &&
                    From(120).ArmorDamage>=pickup.Durability,"pickup resisted a direct hit");
                for (int i=1;i<=3;i++)
                {
                    CabHit(pickup.Leader);
                    Require(pickup.Leader.Crew.Disabled==(i==3),"wrong pickup cab threshold");
                    Require(pickup.Leader.ArmedAtRest && pickup.Leader.CrewPresent(1),"a cab hit took the gunner off the gun");
                }
            }
        }

        static void Stations()
        {
            var tube=new Shot(default,Vector3.right,1,0,false,true,Weapon.Launcher,Strike.Pass,tubeIndex:4);
            Require(new Shot(tube,Vector3.right).TubeIndex==4 && new Shot(tube).TubeIndex==-1 &&
                default(Shot).TubeIndex==-1,"a rocket lost its launch tube or revealed an unseen rack");
            Shot Shell(byte caliber) => new(default,Vector3.right*VehicleLibrary.AutocannonRange,1,0,false,true,
                Weapon.Cannon,Strike.Ground,blastRound:true,caliber:caliber);
            var light=Shell(100);
            var tankShell=Shell(125);
            var bmp=VehicleLibrary.For(Profile.Roster[(int)Role.IFV],Faction.Frontier);
            var aux=Array.Find(bmp.Secondary,m=>m.Id==VehicleMount.Aux);
            Require(light.Charge.DirectShell && light.Charge.Shock<tankShell.Charge.Shock &&
                light.Charge.Fragments<tankShell.Charge.Fragments && light.FlightTicks>tankShell.FlightTicks &&
                light.FlightTicks<Shot.RetentionTicks && new Shot(light).Charge==light.Charge &&
                aux.Gun.ReloadTicks==6*Production.TicksPerSecond,
                "BMP-3 shell lost its smaller blast, slower flight or autoloader timing");
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var tank=game.StageCheck(1,Role.Tank,at);
            var hull=tank.Leader;
            hull.Facing=hull.PreviousFacing=hull.TurretFacing=hull.PreviousTurret=Vector2.right;
            var rear=VehicleLibrary.For(tank.Stats,Faction.FreeTowns);
            var china=VehicleLibrary.For(tank.Stats,Faction.China);
            Require(rear.SmokeBanks==0 && rear.Secondary.Length==2 && rear.Secondary[1].Id==VehicleMount.Loader &&
                china.SmokeBanks==2 && china.Secondary.Length==2 && china.Secondary[1].Exposed &&
                !VehicleLibrary.For(tank.Stats,Faction.Frontier).Secondary[1].Exposed,
                "a shared mesh overrode the crew or launchers of another tank");
            Require(rear.MinimumElevation(160)==0 && rear.MinimumElevation(-150)==0 && rear.MinimumElevation(-180)==0 &&
                rear.MinimumElevation(159)<0 && rear.MinimumElevation(-149)<0 && tank.Vehicle.MinimumElevation(180)<0,
                "rear drums blocked the wrong tank or left a gap across the yaw wrap");
            var pickup=VehicleLibrary.For(Profile.Roster[(int)Role.Warden],Faction.FreeTowns);
            foreach (int sign in new[]{-1,1})
            {
                Require(pickup.MinimumElevation(sign*35)==-8 && pickup.MinimumElevation(sign*360)==-8 &&
                    pickup.MinimumElevation(sign*36)<-8 && pickup.MinimumElevation(sign*180)<-8,
                    "the pickup gun clipped its cab or lost depression over the open bed");
                Require(tank.Vehicle.MinimumElevation(sign*139)==-10 && china.MinimumElevation(sign*139)==-7,
                    "rear deck restricted a gun outside the rear arc");
                for (int yaw=140;yaw<=220;yaw++)
                    Require(tank.Vehicle.MinimumElevation(sign*yaw)==-3 && china.MinimumElevation(sign*yaw)==-4,
                        "a gun could strike its rear deck during traverse");
            }
            var armour=game.StageCheck(-1,Role.Tank,at+Vector2.right*68);
            // A first-round hit would screen both targets before the coax check.
            armour.Leader.Crew.SmokeSpent=armour.Vehicle.SmokeBanks;
            var foot=game.StageCheck(-1,Role.Line,at+new Vector2(30,36));
            tank.DirectFire(0,new Sighting(armour.Leader,0,"Contact"));
            armour.DirectFire(0,hold:true);
            foot.DirectFire(0,hold:true);
            // The commander already watches that side with his own gun. A sweep of the rest of the circle takes longer.
            hull.Stations[Array.FindIndex(tank.Vehicle.Secondary,m=>m.Id==VehicleMount.Roof)].Facing=(foot.Position-at).normalized;
            int cannon=0;
            var spent=new int[hull.Stations.Length];
            void Step()
            {
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Shooter!=tank.Id || shot.Side!=1) continue;
                    if (shot.Mount==VehicleMount.Main) { ++cannon; continue; }
                    int i=Array.FindIndex(tank.Vehicle.Secondary,m=>m.Id==shot.Mount);
                    Require(i>=0 && shot.Weapon==Weapon.MountedGun && hull.Stations[i].FiredAt==game.Ticks &&
                        (shot.Muzzle-game.StationMuzzle(hull,i)).sqrMagnitude<.000001f,"shot left the wrong gun");
                    Require(new Shot(shot,shot.Impact).Mount==shot.Mount && new Shot(shot).Mount==VehicleMount.Main,
                        "a shot report lost a visible mount or disclosed a hidden one");
                    ++spent[i];
                }
            }
            for (int i=0;i<42;i++) Step();
            var pose=game.FriendlyMotion(game.Groups[tank.Id],0,1);
            Require(pose.TryMount(VehicleMount.Coax,out var coax,out _,out _) &&
                Vector2.Dot(coax,pose.TurretFacing)>.999f && Vector2.Dot(coax,Vector2.right)>.96f,
                "coax departed from the main gun while engaging armour");
            Require(pose.TryMount(VehicleMount.Roof,out var roof,out _,out _) &&
                Vector2.Dot(roof,(foot.Position-at).normalized)>.97f && Vector2.Dot(roof,coax)<.85f &&
                !pose.TryMount(VehicleMount.BowL,out _,out _,out _),
                "roof station missed visible infantry or the rig invented a bow gun");
            uint hash=game.LanFingerprint();
            game.FriendlyMotion(game.Groups[tank.Id],0,.25f);
            Require(game.LanFingerprint()==hash,"drawing the stations advanced simulation state");
            int fixedGun=Array.FindIndex(tank.Vehicle.Secondary,m=>m.Id==VehicleMount.Coax);
            Require(hull.Stations[fixedGun].Target==null,"coax followed infantry outside the bore line");
            var crossing=game.StageQuiet(-1,Role.Line,at+Vector2.right*54);
            for (int i=0;i<Person.ContactInterval;i++) Step();
            Require(hull.Stations[fixedGun].Target?.Team==crossing && hull.Target==armour.Leader,
                "covering infantry in the bore line diverted the cannon or left the coax idle");
            for (int i=0;i<20;i++) Step();
            int remote=Array.FindIndex(tank.Vehicle.Secondary,m=>m.Id==VehicleMount.Roof);
            Require(cannon==1 && spent[fixedGun]>0 && spent[remote]>0 && hull.NextRound>game.Ticks,
                $"independent guns during reload, cannon {cannon}, coax {spent[fixedGun]}, roof {spent[remote]}");
            tank.DirectFire(game.Ticks,hold:true);
            for (int i=0;i<hull.Stations.Length;i++)
                Require(hull.Stations[i].Ammo+spent[i]==tank.Vehicle.Secondary[i].Gun.Capacity,
                    "recorded shots and secondary ammunition disagree");
            game.Tick();
            foreach (var station in hull.Stations)
                Require(station.Target==null && station.AimTicks==0,"a secondary weapon ignored hold fire");
        }

        static void SecondaryStores()
        {
            var game=CheckTerrain.Flat().Duel();
            var (carrier,group)=game.Stage(1,Role.IFV,game.Map.Size.Center);
            var hull=carrier.Leader;
            var truck=game.StageCheck(1,Role.Hauler,hull.Position+Vector2.right*8);
            var fit=carrier.Vehicle.Secondary;
            int coax=Array.FindIndex(fit,m=>m.Id==VehicleMount.Coax);
            int rail=Array.FindIndex(fit,m=>m.Id==VehicleMount.MissileL);
            int round=fit[rail].RoundCost;
            int cargo=carrier.Reserve;
            --hull.Stations[coax].Ammo;
            --hull.Stations[rail].Ammo;
            hull.Stations[rail].Ready=100;
            truck.Reserve=round;
            game.Distribute(game.Company);
            Require(!Skirmish.NeedsStores(group) && group.ReportedShortage==0,"supply route read unreported ammunition");
            Require(new PersonReport(hull,game.Ticks).VehicleShortage==round+fit[coax].RoundCost,
                "secondary belt and missile not both on the bill");
            game.AdvanceTicks(Person.HandoverTicks-10);
            truck.Leader.DamageTick=game.Ticks+1;
            game.AdvanceTicks(Person.QuietTicks+Person.HandoverTicks);
            Require(truck.Reserve==round && hull.Stations[rail].Ammo==0,"under-fire supplier skipped handover");
            game.AdvanceTicks(10);
            Require(hull.Stations[coax].Ammo==fit[coax].Gun.Capacity && hull.Stations[rail].Ammo==0 &&
                truck.Reserve==round-1 && hull.VehicleRefillCost==round,"truck issued a partial missile or missed the coax");
            game.Desk(1).ReportNow(game.Ticks+1,carrier);
            Require(Skirmish.NeedsStores(group) && group.ReportedRefillCost==round && group.ReportedShortage==round &&
                group.Reports[0].Missiles==1,"full cargo hid a missile shortage");
            ++truck.Reserve;
            game.Distribute(game.Company);
            Require(!hull.NeedsVehicleAmmo && hull.Stations[rail].Ready==100 && truck.Reserve==0 &&
                carrier.Reserve==cargo,"rail reload took cargo, skipped its delay or missed the final round");
            game.Desk(1).ReportNow(game.Ticks+2,carrier);
            Require(!Skirmish.NeedsStores(group) && group.ReportedShortage==0 && group.Reports[0].Missiles==2,"full rails still requested a delivery");
        }

        // The same stop for the player's crew and the computer's. On a run or a withdrawal nobody stops for a shot.
        static void MissileStop(bool player,bool run=false,bool leave=false)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,aiMask:player ? 0 : 1));
            game.StageEncounter(0);
            var team=game.StageCheck(1,Role.IFV,game.Map.Size.Center);
            var hull=team.Leader;
            hull.Facing=hull.PreviousFacing=hull.TurretFacing=hull.PreviousTurret=Vector2.right;
            var at=hull.Position;
            var end=at+Vector2.right*100;
            Require(hull.Accept(game.Map,end,1),"missile approach blocked");
            if (run) team.RunOrder=team.LastOrder;
            if (leave) team.Accepted.Purpose=MovePurpose.Withdraw;
            hull.HoldShots();
            game.AdvanceTicks(42);
            var target=game.StageQuiet(-1,Role.Tank,at+Vector2.right*155);
            target.Leader.Crew.SmokeSpent=target.Vehicle.SmokeBanks;
            int fired=-1, impact=-1;
            float stopped=0;
            bool shown=false;
            // Both drivers get the same approach, including the scan and search before the stop.
            int watch=Person.ScanInterval+Laws.SearchTicks(hull,target.Leader,target.Leader.Aperture-hull.Aperture,game.Ticks)+150;
            float speed=team.Vehicle.OffRoadSpeed, far=speed*((42+watch)*Skirmish.Step-speed/team.Vehicle.Pull());
            for (int tick=0;tick<watch;tick++)
            {
                game.Tick();
                shown|=team.PausedFor==OrderPause.Guiding && hull.Velocity==Vector2.zero;
                foreach (var station in hull.Stations)
                    if (station.FiredAt==game.Ticks && fired<0)
                    {
                        fired=game.Ticks;
                        stopped=hull.Position.x;
                        Require(hull.Velocity.sqrMagnitude<=.04f,"Bradley fired on the move");
                        Require(game.SteeringMissile(hull),"Bradley test needs a guided shot");
                        impact=game.Shots[^1].LandingTick;
                    }
                if (game.Ticks<=impact)
                    Require(Mathf.Abs(hull.Position.x-stopped)<.01f && (game.Ticks==impact || game.SteeringMissile(hull)),
                        "Bradley drove off before its missile arrived");
            }
            if (run || leave) Require(fired<0 && !shown && hull.Position.x>at.x+far && hull.MissileStopUntil==0,
                $"missile crew stopped on a {(run ? "run" : "withdrawal")}, fired {fired}, at {hull.Position.x-at.x:F0} of {far:F0} m");
            else Require(fired>=0 && shown && team.PausedFor==OrderPause.None && hull.LastOrder==1 && hull.Position.x>stopped+2 && hull.Walking,
                $"automatic missile halt or resume failed, fired {fired}, at {hull.Position.x}, stopped {stopped}");
        }

        static void MissileOnHold()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            game.StageEncounter(0);
            var team=game.StageCheck(1,Role.IFV,game.Map.Size.Center);
            var hull=team.Leader;
            hull.Facing=hull.PreviousFacing=hull.TurretFacing=hull.PreviousTurret=Vector2.right;
            game.Stop(game.Desk(1).Units[team.Id]);
            Require(game.AdvanceUntil(200,()=>team.Holding),"Hold didn't arrive");
            var at=hull.Position;
            var target=game.StageQuiet(-1,Role.Tank,at+Vector2.right*110);
            target.Leader.Crew.SmokeSpent=target.Vehicle.SmokeBanks;
            int rail=Array.FindIndex(team.Vehicle.Secondary,m=>m.Weapon==Weapon.Launcher), first=game.Ticks;
            Require(game.AdvanceUntil(600,()=>hull.Stations[rail].FiredAt>=first),"a crew on Hold kept its missile");
            game.AdvanceTicks(200);
            Require(hull.Position==at && team.Holding,"a crew on Hold moved after its shot");
        }

        static void Protection()
        {
            var game=CheckTerrain.Flat().Duel(thorn:Faction.China);
            game.StageEncounter(0);
            var team=game.StageCheck(1,Role.Tank,game.Map.Size.Center);
            var hull=team.Leader;
            var at=game.StageCheck(-1,Role.AntiArmor,hull.Position+Vector2.right*40);
            team.DirectFire(0,hold:true);
            at.DirectFire(0,hold:true);
            hull.Facing=Vector2.right;
            hull.Crew.SmokeSpent=team.Vehicle.SmokeBanks;
            Motion Pose() => game.FriendlyMotion(game.Groups[team.Id],0,1);
            Shot Incoming()
            {
                CheckLuck.Next(at.Leader,.05f,.05f,.05f); // A miss would only cost time.
                var shot=game.StageShot(at.Leader,hull);
                int landing=shot.LandingTick;
                while (game.Ticks<landing) game.Tick();
                Require(shot.ArmorDamage>0,"no incoming hit");
                return shot;
            }
            Require(Pose().InterceptTick<0,"new tank already showed an interception");
            var incoming=Incoming();
            Require(hull.Crew.InterceptorsSpent==1 && hull.Injuries==0 && hull.PendingArmorDamage==0,
                "Trophy missed a hit or left reserved damage");
            var burst=game.AllShots.FindLast(s=>s.Tick==incoming.Tick && s.Weapon==Weapon.Launcher);
            var from=(incoming.Muzzle-incoming.Impact).Ground();
            var pose=Pose();
            Require(pose.InterceptTick==game.Ticks && pose.DamageTick<0 && Vector2.Dot(pose.InterceptFrom,from.normalized)>.999f &&
                burst.Strike==Strike.Ground && !burst.Hit && burst.StruckVehicle<0 && burst.LandingTick==pose.InterceptTick &&
                ((burst.Impact-incoming.Impact).Ground()-pose.InterceptFrom*VehicleCrew.TrophyRange).sqrMagnitude<.0001f &&
                burst.Impact.y>Vector3.Lerp(incoming.Impact,incoming.Muzzle,VehicleCrew.TrophyRange/from.magnitude).y,
                "Trophy lost the incoming arc, the protected tank or the direction of the burst");
            int cooldown=hull.Crew.NextIntercept;
            Incoming();
            Require(game.Ticks<cooldown && hull.Injuries>0 && hull.Crew.InterceptorsSpent==1 && Pose().InterceptTick==pose.InterceptTick,
                "simultaneous threats bypassed the protection cycle");
            while (game.Ticks<cooldown) game.Tick();
            int injury=hull.Injuries;
            Incoming();
            Require(hull.Injuries==injury && hull.Crew.InterceptorsSpent==VehicleCrew.TrophyLoad && Pose().InterceptTick==game.Ticks,
                "protection failed to recover");
            hull.Crew.SmokeSpent=0;
            int stock=VehicleCrew.InterceptorCost-1;
            Require(hull.ReloadVehicle(ref stock,stock)==0,"accepted a partial interceptor");
            ++stock;
            int ready=hull.Crew.NextIntercept;
            Require(hull.ReloadVehicle(ref stock,stock)==VehicleCrew.InterceptorCost && stock==0 &&
                hull.Crew.InterceptorsSpent==1 && hull.Crew.NextIntercept==ready,"refill bypassed the protection cycle");
        }

        static void DeckClearance()
        {
            DeckClearance(Faction.China,Role.IFV,8);
            DeckClearance(Faction.Union,Role.IFV,6);
            DeckClearance(Faction.Frontier,Role.IFV,6);
            DeckClearance(Faction.FreeTowns,Role.IFV,4);
            DeckClearance(Faction.Frontier,Role.AFV,4);

            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,
                thornFaction:Faction.Union,aiMask:2));
            var at=game.Map.Size.Center;
            var carrier=game.StageCheck(-1,Role.IFV,at);
            var gun=carrier.Leader;
            gun.TurretFacing=gun.PreviousTurret=gun.Facing;
            var foot=game.StageQuiet(1,Role.Line,at+gun.Facing*5);
            carrier.Accepted.Kind=Intent.Hold;
            game.AdvanceTicks(30);
            Require(gun.Target!=null && !gun.TravelPending && !gun.Driver.ReverseStop.HasValue,
                "a close target pulled the vehicle off Hold");
            carrier.Accepted.Kind=Intent.Move;
            Require(game.AdvanceUntil(30,()=>gun.Driver.ReverseStop.HasValue),"a free crew did not make room to lower its gun");

            game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,thornFaction:Faction.Frontier));
            game.StageEncounter(0);
            gun=game.StageCheck(-1,Role.IFV,at).Leader;
            gun.Facing=gun.PreviousFacing=Vector2.left;
            gun.TurretFacing=gun.PreviousTurret=Vector2.right;
            game.StageQuiet(1,Role.Line,at+Vector2.right*7);
            int stock=gun.Ammo;
            Require(game.AdvanceUntil(15*Production.TicksPerSecond,()=>gun.Ammo<stock) && gun.Position.x<at.x-1,
                "carrier stayed over a target below its rear deck");

            // On Hold it doesn't leave. It comes round to the man behind it until its engine is no longer in the gun's way.
            game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,thornFaction:Faction.Union,aiMask:2));
            var tank=game.StageCheck(-1,Role.Tank,at);
            gun=tank.Leader;
            gun.Facing=gun.PreviousFacing=Vector2.left;
            gun.TurretFacing=gun.PreviousTurret=Vector2.right;
            tank.Accepted.Kind=Intent.Hold;
            game.StageQuiet(1,Role.Line,at+Vector2.right*12);
            bool below=false;
            Require(game.AdvanceUntil(15*Production.TicksPerSecond,()=>
                {
                    below|=gun.Target!=null && !tank.Vehicle.ClearsDeck(gun.Facing,gun.TurretFacing,gun.GunSlope,Vector2.zero);
                    return gun.LastFired>0;
                }) && below && (gun.Position-at).magnitude<1,
                $"a tank on Hold let a man right behind it be: below its gun {below}, fired {gun.LastFired}, facing {gun.Facing}, {(gun.Position-at).magnitude:F1} m away");
        }

        static void DeckClearance(Faction army,Role role,float range)
        {
            var game=CheckTerrain.Flat().Duel(army);
            var at=game.Map.Size.Center;
            var hull=game.StageCheck(1,role,at);
            var foot=game.StageQuiet(-1,Role.Line,at+Vector2.right*range);
            hull.DirectFire(0,new Sighting(foot.Leader,0,"Contact"));
            var gun=hull.Leader;
            // The MT-LB's independent forward gun still covers the beam.
            gun.Facing=gun.PreviousFacing=army==Faction.FreeTowns ? Vector2.left : Vector2.up;
            gun.TurretFacing=gun.PreviousTurret=Vector2.right;
            int full=gun.Ammo;
            var vehicle=hull.Vehicle;
            var report=new Sighting(gun,0,"Gun");
            if (army==Faction.FreeTowns)
                Require(!Commander.Picture.BelowGun(game.Map,report,at+Vector2.up*range),"MT-LB forgot the independent gun");
            Require(Commander.Picture.BelowGun(game.Map,report,foot.Leader.Position) &&
                !Commander.Picture.BelowGun(game.Map,report,at+Vector2.right*40),vehicle.Model+" misread the reported close arc");
            game.AdvanceTicks(50);
            Require(gun.Target!=null && gun.Ammo==full && gun.GunSlope<Mathf.Tan(vehicle.MinimumElevation(90)*Mathf.Deg2Rad),
                vehicle.Model+" fired through the deck or lost the close target");
            foreach (var person in foot.People) person.Goal=person.Previous=person.Position=person.Position+Vector2.right*40;
            Require(game.AdvanceUntil(50,()=>gun.Ammo!=full) && gun.Ammo<full,
                vehicle.Model+" never fired once the barrel cleared the deck");
        }

        static void EmptyCannon()
        {
            EmptySight(Faction.Union);
            EmptySight(Faction.Frontier);
        }

        static void EmptySight(Faction army)
        {
            var game=CheckTerrain.Flat().Duel(army);
            var at=game.Map.Size.Center;
            var hull=game.StageCheck(1,Role.IFV,at).Leader;
            hull.Facing=hull.TurretFacing=Person.Rotate(Vector2.right,20); // Both stand in the sector it watches.
            hull.Ammo=hull.SpareMissiles=0;
            if (army==Faction.Frontier) hull.Crew.Wound(1);
            var fit=hull.Team.Vehicle.Secondary;
            int coax=Array.FindIndex(fit,m=>m.Id==VehicleMount.Coax);
            for (int i=0;i<fit.Length;i++) if (i!=coax) hull.Stations[i].Ammo=0;
            // The nearer tank would win the cannon's attention, but the belt cannot hurt it.
            game.StageQuiet(-1,Role.Tank,at+Vector2.right*24);
            var foot=game.StageQuiet(-1,Role.Line,at+new Vector2(32,24));
            Require(game.AdvanceUntil(5*Production.TicksPerSecond,()=>hull.Stations[coax].FiredAt>=0) &&
                hull.Target?.Team==foot && hull.TurretFacing.y>.4f && hull.Stations[coax].Ammo<fit[coax].Gun.Capacity &&
                hull.Ammo==0 && hull.NeedsVehicleAmmo,army+" empty cannon kept the coax off visible infantry");
            if (army==Faction.Frontier)
                Require(hull.Crew.GunnerHurt && hull.Crew.Occupant(1)==2 && hull.Crew.Occupant(2)<0,
                    "the wounded gunner fired or his replacement occupied two seats");
        }

        // Red Salt. The sight sees past a roadside landmark. The barrel clears it a short roll ahead.
        static void ShortFiringStep()
        {
            foreach (bool hold in new[]{false,true})
            {
                var game=new Skirmish(Vale.Load(District.RedSalt),new MatchRules(BattleMode.Conquest,versus:true,
                    alderFaction:Faction.Union,thornFaction:Faction.China));
                var at=new Vector2(265.63f,244.75f);
                var (team,unit)=game.Stage(1,Role.Tank,at);
                var tank=team.Leader;
                tank.Facing=tank.TurretFacing=new Vector2(.76f,.65f).normalized;
                if (hold) game.Stop(unit);
                var mark=new Vector2(405.01f,383.87f);
                var line=game.StageQuiet(-1,Role.Line,mark);
                foreach (var man in line.People)
                    if (man.Slot!=1) man.Die(game.Map,game.Ticks);
                    else { man.Put(mark); man.Stance=Stance.Crouch; }
                int starts=0;
                bool moving=false,tracked=false;
                bool fired=game.AdvanceUntil(20*Production.TicksPerSecond,()=>tank.LastFired>=0,() =>
                {
                    tracked|=tank.Target==line.People[1];
                    if (!moving && tank.Walking) starts++;
                    moving=tank.Walking;
                });
                Require(tracked,"tank never saw the man behind the landmark");
                if (hold) Require(!fired && starts==0 && tank.StandsAt(at),"tank left Hold or fired into the landmark");
                else Require(fired && starts==1 && !tank.Walking && (tank.Position-at).magnitude<tank.Driver.HalfLength,
                    $"tank failed to stop and fire after one short move, {starts} starts, at {tank.Position}");
            }
        }

        static void WaitForRifleman()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,
                alderFaction:Faction.Union,thornFaction:Faction.China));
            var at=game.Map.Size.Center;
            var gun=game.StageCheck(1,Role.IFV,at).Leader;
            gun.Facing=gun.TurretFacing=Vector2.right;
            var foe=game.StageQuiet(-1,Role.Line,at+Vector2.right*50).Leader;
            var own=game.StageQuiet(1,Role.Line,at+Vector2.right*40).Leader;
            foreach (var man in foe.Team.People.Concat(own.Team.People))
                if (man!=own && man!=foe) man.Die(game.Map,game.Ticks);
            own.Put(Vector2.Lerp(at,foe.Position,.85f));
            game.Stop(game.OwnGroups[own.Team.Id]);
            game.AdvanceTicks(5*Production.TicksPerSecond);
            Require(gun.StandsAt(at) && !gun.OnLocalStep && gun.LastFired<0,"carrier moved or fired across a rifleman");
            own.Put(at+Vector2.up*25);
            Require(game.AdvanceUntil(10*Production.TicksPerSecond,()=>gun.LastFired>=0) && gun.Aside!=OwnStep.Fire,
                "carrier failed to fire down the cleared lane");
        }

        static void MaskedCarrier()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,thornFaction:Faction.FreeTowns));
            game.StageEncounter(0);
            var at=game.Map.Size.Center;
            var hull=game.StageCheck(-1,Role.IFV,at).Leader;
            hull.Facing=hull.TurretFacing=Vector2.left;
            var truck=game.StageQuiet(1,Role.Hauler,at+Vector2.left*7).Leader;
            truck.Facing=Vector2.up;
            // Only the empty truck stands before the muzzle. Its crew would be a target there.
            truck.Team.CrewOut=true;
            game.AbandonVehicle(truck);
            game.StageQuiet(1,Role.Line,at+Vector2.left*40);
            int stock=hull.Ammo;
            Require(game.AdvanceUntil(15*Production.TicksPerSecond,()=>hull.Ammo<stock) &&
                Mathf.Abs(hull.Position.y-at.y)>1 && truck.EmptyHull,
                "carrier failed to find a firing lane beside an abandoned truck");
            foreach (var shot in game.AllShots)
                Require(shot.Side!=-1 || (shot.Impact-shot.Muzzle).sqrMagnitude>Look.CloseSquared,
                    "carrier poured fire into the truck beside its muzzle");
        }

        // The gunner sees the tank through the windows, but the rocket rises into the wall.
        static void RocketThroughWindow()
        {
            var flat=CheckTerrain.Flat();
            foreach (bool hold in new[]{false,true})
            {
                var game=flat.Duel(Faction.China,Faction.Frontier,16105);
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                game.Map.Raise(at+new Vector2(40,-1.8f),at);
                var (team,unit)=game.Stage(1,Role.AntiArmor,at);
                var gun=team.Leader;
                team.Reserve=0;
                team.People.HoldShots(gun);
                foreach (var mate in team.People) if (mate!=gun) mate.Put(at-Vector2.right*(2*mate.Slot));
                if (hold)
                {
                    game.Stop(unit);
                    Require(game.AdvanceUntil(100,()=>team.Holding),"Hold never reached the launcher");
                }
                var tank=game.StageQuiet(-1,Role.Tank,at+Vector2.right*65).Leader;
                tank.Team.Accepted.Kind=Intent.Hold;
                tank.Crew.SmokeSpent=tank.Team.Vehicle.SmokeBanks;
                int ammo=gun.BlastAmmo, resume=team.NextStep=game.Ticks+4*Production.TicksPerSecond;
                bool stepped=false;
                bool fired=game.AdvanceUntil(15*Production.TicksPerSecond,()=>gun.BlastAmmo<ammo,() =>
                {
                    stepped|=gun.OnLocalStep;
                    Require(!stepped || game.Ticks>=resume,"launcher skipped the squad step pause");
                });
                if (hold) Require(!stepped && gun.StandsAt(at) && !fired,"held gunner moved or fired into the wall");
                else Require(stepped && fired && !gun.StandsAt(at) && game.AllShots[^1].Strike!=Strike.Wall,
                    "launcher failed to step clear of the wall before firing");
            }
        }

        // The cannon looks over the wall seven metres off, the machine guns don't.
        static void WallBesideTank()
        {
            var game=Vale.Load(District.RedSalt).Duel(Faction.Frontier,Faction.Union);
            game.StageEncounter(0);
            var hull=game.StageCheck(1,Role.Tank,new Vector2(632.84f,535.82f)).Leader;
            var foe=game.StageQuiet(-1,Role.AntiArmor,new Vector2(565.57f,474.11f)).Leader;
            hull.Put(new Vector2(632.84f,535.82f));
            foe.Put(new Vector2(565.57f,474.11f));
            hull.Facing=hull.TurretFacing=hull.PreviousTurret=(foe.Position-hull.Position).normalized;
            int cannon=0,wasted=0;
            game.AdvanceTicks(300,() =>
            {
                foreach (var shot in game.AllShots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=1) continue;
                    if (shot.Weapon==Weapon.Cannon) ++cannon;
                    if (shot.Weapon==Weapon.MountedGun && shot.Strike==Strike.Wall && (shot.Impact-shot.Muzzle).sqrMagnitude<=Look.CloseSquared) ++wasted;
                }
            });
            Require(cannon>0 && wasted==0,$"cannon {cannon} shots, {wasted} machine gun rounds into the wall beside the tank");
        }

        // A gunship's own way is no reason to miss, a long burst stays together, and the next man of a squad it has in its
        // sight is found with the first.
        static void GunshipAim()
        {
            (Skirmish game,Person pilot,Section squad) Scene(float gap)
            {
                var game=CheckTerrain.Flat().Duel();
                var pilot=game.StageCheck(1,Role.Apache,game.Map.Size.Center).Leader;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                pilot.Facing=pilot.TurretFacing=pilot.PreviousTurret=Vector2.right;
                return (game,pilot,game.StageQuiet(-1,Role.Line,pilot.Position+Vector2.right*gap));
            }
            var (fight,gunner,near)=Scene(90);
            float Hits(Vector2 flies,int round)
            {
                gunner.Velocity=flies*gunner.Team.Stats.Speed;
                return fight.ShotPattern(gunner,near.Leader,90,Weapon.Autocannon,round,default).Chance;
            }
            float past=Hits(Vector2.up,0),at=Hits(Vector2.right,0);
            Require(Mathf.Abs(past-at)<.0001f,$"flying past them it hits with {past}, flying at them with {at}");
            float second=Hits(default,1),last=Hits(default,gunner.Team.Vehicle.Gun.Burst-1);
            Require(last>second/2,$"the second round of a burst hits with {second}, the last with {last}");

            // So far off that a new search takes the sight some seconds.
            var (game,pilot,squad)=Scene(170);
            foreach (ref var station in pilot.Stations.AsSpan()) station.Ammo=0;
            int found=0,slowest=0;
            for (int n=0;n<5;n++)
            {
                Require(game.AdvanceUntil(400,()=>
                {
                    pilot.NextRound=int.MaxValue;
                    return pilot.Target is { Mobile:true } && game.Ticks>=pilot.AcquiredAt;
                }),"a gunship found nobody in front of it");
                if (n>0) slowest=Mathf.Max(slowest,game.Ticks-found);
                found=game.Ticks;
                pilot.Target.Wound(true,found);
            }
            Require(slowest<=Laws.ReactionTicks+Person.ScanInterval,
                $"took {slowest/20f} s to go on to the next man of a squad in its sight");
        }

        // The rack holds nothing but darts. One goes at a man only once no machine gun can.
        static void KeptDart()
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=game.StageCheck(1,Role.Tank,game.Map.Size.Center).Leader;
            game.StageQuiet(-1,Role.Line,hull.Position+Vector2.right*60);
            hull.Facing=hull.TurretFacing=hull.PreviousTurret=Vector2.right;
            hull.Ammo-=hull.BlastAmmo;
            hull.BlastAmmo=0;
            int darts=hull.Ammo,coax=hull.Stations[0].Ammo;
            game.AdvanceTicks(200);
            Require(hull.Ammo==darts && hull.Stations[0].Ammo<coax,$"{darts-hull.Ammo} darts and {coax-hull.Stations[0].Ammo} coax rounds at a squad");
            for (int i=0;i<hull.Stations.Length;i++) hull.Stations[i].Ammo=0;
            foreach (var p in game.People) if (p.Team.Side<0) (p.Health,p.Injuries)=(Condition.Fit,0);
            Require(game.AdvanceUntil(400,() => hull.Ammo<darts),"a tank without a machine gun round kept its darts");
        }

        static void ForwardGun()
        {
            var game=CheckTerrain.Flat().Duel(Faction.FreeTowns);
            var carrier=game.StageCheck(1,Role.IFV,game.Map.Size.Center);
            var hull=carrier.Leader;
            hull.Facing=hull.PreviousFacing=Vector2.right;
            hull.TurretFacing=hull.PreviousTurret=Vector2.left;
            var foot=game.StageQuiet(-1,Role.Line,carrier.Position+Vector2.right*40);
            var tank=game.StageQuiet(-1,Role.Tank,carrier.Position+Vector2.left*70);
            carrier.DirectFire(0,new Sighting(tank.Leader,0,"Contact"));
            // One round left on each belt. An odd reserve must not switch the leading barrel.
            hull.PersonalFeed.Loaded=2;
            hull.Ammo--;
            int rounds=0,initial=hull.Ammo;
            for (int i=0;i<60 && (hull.Stations[0].FiredAt<0 || rounds<2);i++)
            {
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=1 || shot.Shooter!=carrier.Id || shot.Weapon!=Weapon.Autocannon) continue;
                    bool first=(rounds++&1)==0;
                    Require(shot.Mount==(first ? VehicleMount.Main : VehicleMount.Twin) && shot.Caliber==23 &&
                        (shot.Muzzle.z-hull.Position.y)*(first ? -1 : 1)>.1f,
                        "MT-LB fired from the wrong barrel");
                    if (!first) Require(shot.OffsetMs==60000/carrier.Vehicle.Gun.Rpm && hull.Burst==0 &&
                        hull.NextRound==shot.Tick+carrier.Vehicle.Gun.Feed.swap,"MT-LB lost the last shot or skipped the belt change");
                }
                // Both barrels can fire during one tick. The feed has already paid for both.
                Require(hull.Ammo==initial-rounds,"MT-LB ammunition does not match its fired rounds");
            }
            Require(rounds>=2,"MT-LB never cycled both barrels");
            Require(hull.Stations[0].FiredAt>=0 && hull.Stations[0].Facing.x>.95f && hull.TurretFacing.x<-.95f,
                "MT-LB forward PKT followed the rear-facing gun or required a passenger");
        }

        static void CabDamage()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,teamCount:4));
            var at=new Vector2(185.5f,40.5f);
            void Hit(Person p,Weapon weapon)
            {
                var to=p.Position.World(1);
                game.Impact(new Shot(to+Vector3.right*40,to,-p.Team.Side,game.Ticks,true,true,weapon,Strike.Armor),p,null,false);
            }
            void Disable(Person p,int hits)
            {
                Hit(p,Weapon.Rifle);
                Require(p.Mobile && p.Crew.DriverHurt && !p.Crew.Disabled && p.Injuries==0,"one bullet wrecked a fresh cab");
                var hash=game.StateHash();
                var lan=game.LanFingerprint();
                Hit(p,Weapon.Machinegun);
                Require(hash!=game.StateHash() && lan!=game.LanFingerprint(),"cab damage missing from replay or LAN");
                for (int i=2;i<hits-1;i++) Hit(p,Weapon.Rifle);
                Require(!p.Crew.Disabled,"vehicle stopped early");
                Hit(p,Weapon.MountedGun);
                Hit(p,Weapon.Rifle);
                Require(p.Mobile && p.Crew.Disabled && p.RepairPoints==1 && p.HullPresent,
                    "disabled vehicle missing or unrepairable");
            }
            var (ambulance,card)=game.Stage(1,Role.Ambulance,at+Vector2.right*29);
            var truck=game.StageCheck(1,Role.Hauler,at);
            Disable(ambulance.Leader,4);
            Require(!card.Disabled && !game.Move(card,at),"drive order accepted or reported before radio");
            Require(game.AdvanceUntil(100,()=>card.Disabled) && card.Damaged && card.Ready && !ambulance.Wiped &&
                game.CanOrder(card),"disabled vehicle lost its roster entry");
            string error=game.Towing.Order(game.Groups[truck.Id],ambulance.Position,true);
            Require(error==null,error);
            Require(game.AdvanceUntil(800,()=>game.Tows.Count==0) && ambulance.Position.x<at.x+20 &&
                ambulance.Leader.Crew.Disabled,"winch did not move the disabled vehicle or gave a free repair");
            // Let the first load land before setting aside exactly one repair.
            game.AdvanceTicks(DeliverySchedule.First*Production.TicksPerSecond-game.Ticks);
            var service=game.StageCheck(1,Role.Hauler,ambulance.Position+Vector2.up*9);
            service.Reserve=service.Capacity;
            game.Company.Supplies=ambulance.RepairCost;
            Require(game.AdvanceUntil(Laws.RepairSetup+100,()=>!ambulance.Leader.Crew.Disabled) && ambulance.Leader.RepairPoints==0 &&
                game.Company.Supplies==0 && card.Disabled,"cab repair did not charge one point or bypassed the radio");
            Require(game.AdvanceUntil(100,()=>!card.Disabled) && game.Move(card,ambulance.Position+Vector2.right*30),
                "paid repair did not restore driving");
            Disable(truck.Leader,5);
            Hit(truck.Leader,Weapon.Cannon);
            Require(truck.Leader.Health==Condition.Dead,"disabled truck survived a cannon hit");
            foreach (var (side,hits) in new[]{(-1,3),(2,3),(-2,7)})
            {
                var van=game.StageCheck(side,Role.Ambulance,game.Map.Size.Center+Vector2.up*side*20);
                Disable(van.Leader,hits);
                Hit(van.Leader,Weapon.Launcher);
                Require(van.Leader.Health==Condition.Dead,"disabled ambulance survived an anti-tank rocket");
            }

            var pickup=game.StageCheck(2,Role.Warden,game.Map.Size.Center).Leader;
            pickup.Crew.Wound(1);
            Hit(pickup,Weapon.Rifle);
            Require(pickup.RepairPoints==2,"a cab hit hid the wounded gunner");
            pickup.Crew.Treat();
            Require(pickup.RepairPoints==1 && pickup.Crew.GunnerHurt,"one repair point treated two crew");
            pickup.Crew.Treat();
            Require(pickup.RepairPoints==0,"a repaired cab still needs work");

            Disable(pickup,pickup.Team.Vehicle.CabHitsToDisable);
            game.Tick();
            Require(!pickup.Team.Wiped && pickup.CrewPresent(1),"a disabled pickup lost its fit gunner");
            pickup.HitOpenSeat(1,game.Ticks,default);
            game.Tick();
            Require(pickup.Team.Wiped && pickup.Health==Condition.Unable && pickup.HullPresent,
                "a cab hit kept a crewless pickup in service");
        }

        static void DriveFailure()
        {
            foreach (bool destroyed in new[]{false,true})
            foreach (var part in new[]{HullPart.LeftTrack,HullPart.RightTrack,HullPart.FirstWheel,HullPart.Cab})
            {
                var game=CheckTerrain.Flat().Duel();
                var hull=game.StageCheck(1,VehicleCrew.Track(part) ? Role.IFV : Role.AFV,game.Map.Size.Center).Leader;
                var start=hull.Position;
                var soil=Laws.SoilAt(game.Map,start);
                float grip=Laws.Grip(soil,hull.Hull.Contact(soil,hull.GroundLoad).Pressure);
                float speed=hull.Team.Speed,step=Skirmish.Step;
                float drop=step*Mathf.Min(VehicleLibrary.EmergencyBrake,grip*Shell.Gravity);
                // Sum of the speeds after each brake step, up to the last positive one.
                int n=Mathf.FloorToInt(speed/drop);
                float expected=step*n*(speed-drop*(n+1)/2);
                hull.Velocity=Vector2.right*speed;
                if (destroyed) hull.Wound(true,game.Ticks,hull.Team.Durability);
                else game.StopDrive(hull,part);
                float travelled=0;
                for (int i=0;i<=n;i++)
                {
                    var from=hull.Position;
                    game.Tick();
                    travelled+=Vector2.Distance(hull.Position,from);
                }
                Require(hull.Velocity==default && Mathf.Abs(travelled-expected)<.01f,
                    $"{part}: rolled {travelled:F3} of {expected:F3} m, still at {hull.Velocity}");
                if (destroyed)
                    Require(hull.Team.Wiped && hull.Facing==Vector2.right && hull.Driver.At==hull.Position,
                        "Wreck still active or missing from its final position");
                else if (hull.Tracked)
                {
                    var plates=hull.Hull.Plates;
                    float side=plates.Fixed[plates.FirstTrack+(part==HullPart.LeftTrack ? 0 : 1)].center.z;
                    Require((hull.Position.y-start.y)*side>0,part+" did not pull towards the broken side");
                }
                else Require(hull.Facing==Vector2.right,part+" steered without a driver");
            }

            foreach (bool destroyed in new[]{false,true})
            foreach (var obstacle in new[]{"wall","trench","person","truck"})
            {
                var game=CheckTerrain.Flat().Duel();
                var map=game.Map;
                var truck=game.StageCheck(1,Role.Hauler,map.Size.Center).Leader;
                var at=truck.Position;
                var ahead=at+Vector2.right*(truck.Team.Stats.WreckHalf.x+2);
                var wall=new Routes.Strip(ahead,Vector2.up,new Vector2(10,1));
                Person other=null;
                switch (obstacle)
                {
                    case "wall": map.Routes.Stand(wall); break;
                    case "trench": map.Routes.Trench(ahead-Vector2.up*10,ahead+Vector2.up*10); break;
                    case "person": other=game.StageCheck(1,Role.Sniper,ahead).Leader; break;
                    case "truck": other=game.StageCheck(1,Role.Hauler,ahead+Vector2.right*truck.Team.Stats.WreckHalf.x).Leader; break;
                }
                truck.Velocity=truck.Facing*truck.Team.Speed;
                if (destroyed) truck.Wound(true,game.Ticks,truck.Team.Durability);
                else game.StopDrive(truck,HullPart.Cab);
                bool stopped=game.AdvanceUntil(100,()=>truck.Velocity==default);
                var half=truck.Driver.Half;
                bool clear=obstacle switch
                {
                    "wall"=>Routes.Gap(half,truck.Facing,wall.Half,wall.Axis,truck.Position-ahead)>=0,
                    "trench"=>!map.Routes.InTrench(truck.Position+truck.Facing*half.x) && truck.Position.x+half.x<ahead.x,
                    "person"=>RoadUser.Beside(other,new Routes.Swing(truck.Position,truck.Facing),half)>0,
                    _=>Routes.Gap(half,truck.Facing,other.Driver.Half,other.Facing,truck.Position-other.Position)>=0
                };
                Require(stopped && clear && truck.Position.x<ahead.x,$"disabled truck crossed {obstacle} at {truck.Position-at}");
            }
        }

        static void TrackRepair()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var (tank,card)=game.Stage(1,Role.Tank,at);
            var hull=tank.Leader;
            hull.Facing=hull.TurretFacing=Vector2.right;
            var plates=tank.Vehicle.Plates;
            var track=plates.Fixed[plates.FirstTrack].center;
            var aim=at.World(hull.PhysicalBed(game.Map).Height)+track;
            var from=aim+Vector3.forward*(Mathf.Sign(track.z)*40);
            var path=ShotPath.Remaining(game.Map,from,aim,false,0,0,target:hull,checkTarget:true);
            var shot=new Shot(from,path.Point,-1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor,
                path:path,caliber:tank.Vehicle.MainCaliber);
            Require(path.Contact==hull && shot.HitPart==HullPart.LeftTrack && shot.ArmorDamage>0,"the low side contact lost its track");
            game.Impact(shot,hull,null,false);
            Require(hull.Mobile && hull.Crew.Drive==HullPart.LeftTrack && !hull.Crew.GunnerHurt && !card.Disabled &&
                !game.Move(card,at+Vector2.right*30),"a track hit killed the gun, drove on or bypassed the radio");
            uint fingerprint=game.LanFingerprint();
            hull.Crew.Drive=HullPart.RightTrack;
            Require(fingerprint!=game.LanFingerprint(),"LAN lost the side of the broken track");
            hull.Crew.Drive=HullPart.LeftTrack;
            var enemy=game.StageCheck(-1,Role.Hauler,at+Vector2.right*65);
            // Nobody gets out of it: the tank would go on firing at them, and this scene is about the repair.
            enemy.CrewOut=true;
            bool fired=false;
            for (int i=0;i<400 && (!fired || !card.Disabled);i++)
            {
                game.Tick();
                foreach (var round in game.AllShots)
                    if (round.Side==tank.Side && round.Shooter==tank.Id && round.Weapon==Weapon.Cannon) fired=true;
            }
            Require(card.Disabled && hull.Position==at && fired && game.CanControlFire(card),
                "the track report, position or return fire was lost");
            enemy.Leader.Wound(true,game.Ticks,enemy.Durability);
            var fitters=game.StageCheck(1,Role.Engineer,at+Vector2.up*6);
            game.Company.Supplies=tank.RepairCost;
            game.AdvanceUntil(400,()=>game.Engineering.Repair(game.Groups[fitters.Id],at,false)==null);
            var error=game.Engineering.Repair(game.Groups[fitters.Id],at,true);
            Require(error==null,"engineers refused the track / "+error);
            int start=game.Ticks;
            float balance=game.Company.Supplies;
            for (int i=0;i<1000 && hull.Crew.Disabled;i++)
            {
                int loads=game.Inbound.Deliveries,amount=game.Company.NextSupplies;
                game.Tick();
                if (game.Inbound.Deliveries>loads) balance+=amount;
            }
            Require(game.Ticks-start+Production.TicksPerSecond/2>=
                Laws.RepairSeconds(true,Laws.RepairHands(tank.CrewSize,Skirmish.Fitters,Role.Engineer,game.Company.Faction))*Production.TicksPerSecond,"the track used the hull point clock");
            Require(!hull.Crew.Disabled && balance-game.Company.Supplies==tank.RepairCost &&
                hull.Injuries==shot.ArmorDamage-1 && card.Disabled,
                $"track repair cost {balance-game.Company.Supplies} of {tank.RepairCost}, damage {hull.Injuries} of {shot.ArmorDamage-1} or radio delay {card.Disabled}, still broken {hull.Crew.Disabled}");
            Require(game.AdvanceUntil(100,()=>!card.Disabled) && game.Move(card,at+Vector2.right*30),
                "the repaired vehicle refused a move");
            Require(game.AdvanceUntil(400,()=>Vector2.Distance(hull.Position,at)>=10),"the repaired tank never drove off");
        }

        static void ExposedGunner()
        {
            var game=CheckTerrain.Flat().Duel();
            var tank=game.StageCheck(1,Role.Tank,game.Map.Size.Center);
            var hull=tank.Leader;
            var truck=game.StageCheck(1,Role.Hauler,hull.Position+Vector2.right*8);
            truck.Reserve=truck.Capacity;
            game.Company.Supplies=tank.RepairCost;
            int roof=Array.FindIndex(tank.Vehicle.Secondary,m=>m.Id==VehicleMount.Roof);
            int loader=Array.FindIndex(tank.Vehicle.Secondary,m=>m.Id==VehicleMount.Loader);
            var turret=hull.Position.World(hull.PhysicalBed(game.Map).Height+tank.Vehicle.Plates.Turret.center.y);
            var from=turret+Vector3.right*35;
            void Hit(int seat) => game.Impact(new Shot(from,turret,-1,game.Ticks,
                true,true,Weapon.Marksman,Strike.Armor),hull,null,false,seat:seat);
            hull.Stations[roof].FiredAt=game.Ticks;
            Hit(2);
            Require(hull.Crew.Wounds==0,"a remote gun exposed its operator");
            Require(hull.PickSeat(game.Map,from.Ground(),0,ref turret)==3,"the loader was hidden before loading");
            hull.FireUntil=1;
            hull.NextRound=20;
            for (int tick=1;tick<=20;tick++) hull.AdvanceCrew(tick);
            Hit(3);
            Require(hull.Crew.Wounds==0,"a loader under cover was wounded");
            hull.Stations[loader].Target=truck.Leader;
            for (int tick=21;tick<Person.QuietTicks;tick++) hull.AdvanceCrew(tick);
            Require(!hull.StillExposed(game.Map,3,from.Ground(),turret),"loader rose while under fire");
            for (int tick=Person.QuietTicks;tick<Person.QuietTicks+20;tick++) hull.AdvanceCrew(tick);
            hull.Stations[loader].Target=null;
            Hit(3);
            Require(hull.Crew.Hurt(3) && hull.Injuries==0 && hull.RepairPoints==1,"hatch hit damaged the hull or missed the loader");
            Require(game.BattleEvents.Count==1 && game.BattleEvents[0].Kind==BattleOutcome.Wounded &&
                game.BattleEvents[0].Seat==3 && game.BattleEvents[0].Victim.Key==hull.Key &&
                game.BattleEvents[0].Weapon==Weapon.Marksman,"hatch hit credited a protected seat or lost the loader");
            int before=game.Inbound.Deliveries, incoming=game.Company.NextSupplies;
            Require(game.AdvanceUntil(Laws.RepairSetup+200,()=>!hull.Crew.Hurt(3)) && hull.RepairPoints==0 && hull.Injuries==0 &&
                game.Company.Supplies==(game.Inbound.Deliveries-before)*incoming,"crew-only wound received no treatment or free armour");
        }

        static void GunRelief(int seed)
        {
            var game=CheckTerrain.Flat().Duel(Faction.FreeTowns,seed:seed);
            var at=game.Map.Size.Center;
            var hull=game.StageCheck(1,Role.IFV,at).Leader;
            game.StageCheck(-1,Role.Hauler,at+Vector2.right*50);
            hull.Facing=hull.TurretFacing=Vector2.right;
            int load=hull.Ammo;
            hull.HitOpenSeat(1,game.Ticks,default);
            hull.TakeCover(game.Ticks);
            for (int i=1;i<Person.QuietTicks;i++) game.Tick();
            Require(hull.Crew.Occupant(2)==2 && !hull.CrewPresent(1),"a relief started under fire");
            game.Tick();
            Require(!hull.AtGun() && !hull.CrewPresent(2) && hull.Crew.Occupant(1)<0,
                "the relief fired in transit or still manned his old station");
            hull.TakeCover(game.Ticks);
            for (int i=1;i<Person.QuietTicks;i++) game.Tick();
            Require(hull.Crew.Occupant(1)<0 && hull.Ammo==load,"a passing round failed to stop a change in progress");
            Require(game.AdvanceUntil(240,()=>hull.Ammo!=load) && hull.Ammo<load && hull.Crew.Occupant(1)==2 &&
                hull.Crew.GunnerHurt && hull.Crew.Reload(10)>10 && hull.Crew.Occupant(0)==0,
                "gun failed to resume with a short crew");
            var impact=Vector3.zero;
            var from=hull.Position+Vector2.up*30;
            Require(hull.PickSeat(game.Map,from,0,ref impact)==1 && hull.StillExposed(game.Map,1,from,impact),
                "replacement was immune at an open gun");
            hull.HitOpenSeat(1,game.Ticks,default);
            Require(hull.Crew.Hurt(2) && !hull.CrewPresent(1),"second hit missed the replacement");
            Require(game.AdvanceUntil(100,()=>hull.CrewPresent(1)) && hull.Crew.Occupant(1)==3 && hull.Crew.Occupant(3)<0,
                "third man stayed away from the gun");
            hull.Crew.Treat();
            Require(hull.Crew.Occupant(1)==1 && hull.Crew.Occupant(3)==3 && hull.Crew.Hurt(2),
                "treatment lost a casualty or kept the relief");

            var pickup=game.StageCheck(1,Role.Warden,at+Vector2.up*20).Leader;
            pickup.HitOpenSeat(1,game.Ticks,default);
            pickup.TakeCover(game.Ticks);
            for (int i=1;i<Person.QuietTicks;i++) game.Tick();
            Require(pickup.Crew.Occupant(0)==0 && !pickup.CrewPresent(1),"the last driver left his wheel under fire");
            Require(game.AdvanceUntil(100,()=>pickup.AtGun()) && pickup.Crew.Occupant(0)<0 && pickup.Crew.Occupant(1)==0,
                "the stopped pickup lost its last man");
            var here=pickup.Position;
            Require(game.Move(game.Groups[pickup.Team.Id],here+Vector2.right*60),"pickup refused to leave");
            Require(game.AdvanceUntil(100,()=>pickup.TravelPending),"the pickup never accepted the route");
            for (int i=1;i<pickup.Team.Stats.PassageTicks;i++)
            {
                Require(pickup.Position==here && pickup.Crew.Occupant(0)<0 && !pickup.AtGun(),
                    "the driver moved or fired on his way back to the wheel");
                game.Tick();
            }
            Require(pickup.Position==here && pickup.Crew.Occupant(0)==0,"wrong time back at the wheel");
            for (int i=0;i<250 && (pickup.Position-here).sqrMagnitude<100;i++)
            {
                game.Tick();
                if (pickup.TravelPending)
                    Require(pickup.Crew.Occupant(0)==0 && !pickup.AtGun(),"the driver fired while driving");
            }
            Require((pickup.Position-here).sqrMagnitude>=100,"driver never got back behind the wheel");

            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.up*220).Leader;
            tank.HitOpenSeat(3,game.Ticks,default);
            Require(game.AdvanceUntil(100,()=>tank.AtGun()) && tank.Crew.Occupant(3)==2 && tank.Crew.Occupant(2)<0 &&
                tank.Crew.Occupant(1)==1 && tank.LoadCannon(game.Ticks,10)>10,
                "relief at a hatch took the main gunner or restored the missing loader");
        }

        // Whoever is unhurt gets out of a lost vehicle, runs home and counts as staff again. The rules are the same for both sides.
        static void Survivors(int side,Role role,Faction army)
        {
            string name=$"{army} {role} of side {side}";
            var game=CheckTerrain.Flat().Duel(army,army);
            var f=game.Of(side);
            var home=f.Sites[0].Position;
            var hull=game.StageCheck(side,role,Vector2.MoveTowards(home,game.Map.Size.Center,70)).Leader;
            game.Tick();
            int staff=f.Personnel, teams=game.Teams(side).Count, fit=hull.Team.CrewSize-1;
            hull.WoundCrew(0,game.Ticks,default);
            if (fit==0) return;
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            int loss=game.Ticks;
            game.Tick();
            game.Tick();
            var crew=game.Teams(side).GetRange(teams,game.Teams(side).Count-teams).ConvertAll(team=>team.Leader);
            Require(crew.Count==fit && f.Personnel==staff && crew.TrueForAll(man=>man.LeftHull==hull && man.CrewSeat>0 && man.Aboard && !man.Mobile),
                $"{name}: {crew.Count} of {fit} unhurt men get out");
            for (int i=0;i<crew.Count;i++)
            {
                var man=crew[i];
                Require(man.Name==hull.Team.CrewName(man.CrewSeat),$"{name}: {man.Name} left the seat of {hull.Team.CrewName(man.CrewSeat)}");
                var foot=man.Doorway;
                if (role==Role.Hauler)
                {
                    var way=foot-hull.Position;
                    var step=new Vector2(Vector2.Dot(way,hull.Facing),Vector2.Dot(way,Vector2.Perpendicular(hull.Facing)));
                    Require(Mathf.Abs(step.x-hull.Team.Vehicle.Plates.CabDoor)<.5f && step.x>1 && step.y<0,$"{name}: the driver's mate lands at {step}, not at his door");
                }
                while (game.Ticks<man.Lands) { Require(man.Aboard,name+": out before he had climbed out"); game.Tick(); }
                game.Tick();
                Require(man.Mobile && (man.Position-foot).sqrMagnitude<1 && game.Map.Routes.Free(foot,Travel.Foot) &&
                    game.Ticks-loss>=2*Production.TicksPerSecond,$"{name}: man {i} is at {man.Position}, not beside the hull at {foot}");
            }
            Require(game.AdvanceUntil(90*Production.TicksPerSecond,()=>crew.TrueForAll(man=>man.Team.Safe)) && f.Personnel>=staff+fit,
                $"{name}: {crew.FindAll(man=>man.Team.Safe).Count} of {fit} came home, {f.Personnel-staff} counted, "+
                string.Join(", ",crew.ConvertAll(man=>$"{man.Duty} at {man.Position} for {man.Goal}")));
            // The driver is dragged out of the cab by one of them, and it goes on his record.
            if (role==Role.Hauler)
                Require(game.BattleEvents.Count(e=>e.Kind==BattleOutcome.Saved && crew.Exists(man=>man.Key==e.Actor.Key) && e.Victim.Key!=e.Actor.Key)==1,
                    name+": pulling the driver from his cab saved nobody");
        }

        static void GetOut()
        {
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
                foreach (var role in new[]{Role.Tank,Role.IFV,Role.Warden,Role.Hauler})
                    for (int side=-1;side<2;side+=2) Survivors(side,role,army);
            LostWithAll();
        }

        static void LostWithAll()
        {
            var game=CheckTerrain.Flat().Duel(Faction.Frontier);
            var at=game.Map.Size.Center;
            // The ammunition went up.
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            tank.Wound(false,game.Ticks,tank.Team.Durability);
            tank.LoadedSideLoss=true;
            // The crew leaves a vehicle that still stands, and a transport picks them up.
            var left=game.StageCheck(1,Role.IFV,at+Vector2.up*40).Leader;
            game.AbandonVehicle(left);
            int teams=game.Teams(1).Count;
            game.Tick();
            game.Tick();
            Require(!game.Teams(1).Exists(team=>team.Leader.LeftHull==tank),"somebody got out of a tank whose ammunition went up");
            var crew=game.Teams(1).FindAll(team=>team.Leader.LeftHull==left);
            Require(crew.Count==left.Team.CrewSize && game.AdvanceUntil(400,()=>crew.TrueForAll(team=>team.Leader.Mobile)),"the crew stayed in the vehicle it gave up");
            var truck=game.StageCheck(1,Role.Hauler,at+new Vector2(12,40));
            var man=crew[0].Leader;
            game.Tick();
            Require(game.Board(game.Groups[man.Team.Id],game.Groups[truck.Id]) is null,"a truck may not pick up a crewman");
            Require(game.AdvanceUntil(1200,()=>man.Aboard && man.Carrier==truck),$"he never climbed aboard: {man.Duty} at {man.Position}, truck at {truck.Position}");
            var hurt=crew[1].Leader;
            hurt.Die(game.Map,game.Ticks);
            game.Tick();
            Require(!hurt.Mobile && !hurt.Team.Safe,"a crewman could not be shot");
        }

        static void ShotAt()
        {
            IncomingFire(false);
            IncomingFire(true);
            foreach (int side in new[]{1,-1})
            {
                StruckFace(side);
                AnswerOnTheMove(side,hold:false);
                AnswerOnTheMove(side,hold:true);
                foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV}) StaysLaid(side,role);
                LauncherAhead(side,hold:true);
                LauncherAhead(side,hold:false);
                SameOrderAgain(side);
            }
        }

        // Sent back from a rifle squad that stays where it is, a truck or an ambulance goes to cover and stays there. It used to
        // drive out and back for minutes: what it had left the riflemen's sight for was forgotten before it got there again.
        static void DriversStayAway()
        {
            var land=Vale.Load(District.RedSalt);
            foreach (var role in new[]{Role.Hauler,Role.Ambulance})
            {
                var game=land.Duel(seed:2);
                game.StageEncounter(2);
                var at=game.Map.Size.Center+new Vector2(60,-20);
                Require(game.Map.Routes.NearestReachable(at,at,Profile.Roster[(int)role].Travel,out at,30),"no ground for the truck");
                var team=game.StageCheck(1,role,at);
                var rifles=Vector2.zero;
                bool found=false;
                for (int i=0;i<96 && !found;i++)
                {
                    var spot=at+(Vector2)(Quaternion.Euler(0,0,i%24*15)*Vector2.right)*(80-i/24*15);
                    found=game.Map.Size.Inside(spot) && game.Map.Routes.NearestReachable(spot,spot,Travel.Foot,out rifles,6) &&
                        game.Map.ClearSight(rifles,2,at,2,smoke:false);
                }
                Require(found,"no place from which riflemen see the truck");
                game.StageCheck(-1,Role.Line,rifles);
                game.Wait(() => false,5);
                var order=new BattleOrder(Request.Move,game.Groups[team.Id]) { Point=at+(at-rifles).normalized*45 };
                Require(order.Apply(game).Ok,"it could not be sent back");
                var goal=game.Groups[team.Id].Destination;
                bool there=false;
                int left=0;
                for (int i=0;i<180*Production.TicksPerSecond && team.Leader.Mobile;i++)
                {
                    game.Tick();
                    float off=(team.Position-goal).magnitude;
                    if (off<2) there=true;
                    else if (there && off>5) { there=false; ++left; }
                }
                Require(team.Leader.Mobile && left<2,$"the {role} drove back into the rifles: it left the place it was sent to {left} times");
            }
        }

        static void MissileStops()
        {
            MissileStop(true);
            MissileStop(false);
            foreach (bool player in new[]{true,false})
            {
                MissileStop(player,run:true);
                MissileStop(player,leave:true);
            }
            MissileOnHold();
        }

        internal static string Run(Vale vale)
        {
            Stations();
            OpenPosts();
            RiderInFlight(false);
            RiderInFlight(true);
            MainStores();
            Loaders();
            FacingArmor();
            PassengerSeats();
            PassengerBenches(Role.Warden,Faction.FreeTowns);
            foreach (Faction faction in Enum.GetValues(typeof(Faction))) PassengerBenches(Role.Hauler,faction);
            FreeAfterRide();
            CasualtyOnTheWay();
            DropWhereItEnds();
            BoardingPlaces();
            SquadContact();
            ShotAt();
            DriversStayAway();
            CarriedMissiles();
            InfantryLaunchers();
            TubeMissiles();
            TankHunters();
            MissileFuse();
            WreckFaces();
            DeckClearance();
            EmptyCannon();
            MaskedCarrier();
            ShortFiringStep();
            WaitForRifleman();
            RocketThroughWindow();
            WallBesideTank();
            KeptDart();
            GunshipAim();
            ForwardGun();
            CabDamage();
            DriveFailure();
            TrackRepair();
            SecondaryStores();
            ExposedGunner();
            for (int seed=1;seed<=24;seed++) GunRelief(seed);
            GetOut();
            Protection();
            MissileStops();
            CareAfterCover(vale);
            var game=vale.Duel();
            var force=game.Company;
            var (tank,card)=game.Stage(1,Role.Tank,force.Yard+Vector2.right*70);
            var hull=tank.Leader;
            var truck=game.StageCheck(1,Role.Hauler,hull.Position+Vector2.up*8);
            // Only Hold keeps a tank that was hit beside its truck.
            tank.Accepted.Kind=Intent.Hold;
            truck.Reserve=0;
            force.Supplies=tank.RepairCost;
            var plate=tank.Vehicle.Plates;
            var turret=hull.Position.World(game.Map.Natural(hull.Position)+plate.Turret.center.y);
            void Hit(Weapon weapon) => game.Impact(new Shot(turret+Vector3.right*40,turret,-1,game.Ticks,
                true,true,weapon,Strike.Armor),hull,null,false);
            Hit(Weapon.MountedGun);
            Require(hull.DamageTick<0 && hull.Crew.Wounds==0,"a stopped round injured the crew");
            float accuracy=game.VehicleEngagementChance(hull,truck.Leader,40);
            Hit(Weapon.Cannon);
            Require(hull.Crew.GunnerHurt && !hull.Crew.DriverHurt && card.Reports[0].Crew.Wounds==0,
                "turret hit missed the gunner or bypassed the radio");
            var injured=hull.Crew;
            uint state=game.LanFingerprint();
            hull.Crew.Treat();
            Require(game.LanFingerprint()!=state,"crew missing from LAN state");
            hull.Crew=injured;

            // Let the short hit reaction wear off. An empty truck cannot treat the gunner.
            game.AdvanceTicks(160);
            Require(card.Reports[0].Crew.GunnerHurt && card.Wounded==0 && hull.Crew.GunnerHurt &&
                game.VehicleEngagementChance(hull,truck.Leader,40)<accuracy,"missing report or lasting aim penalty");
            truck.Reserve=truck.Capacity;
            int trips=force.Inbound.Deliveries, load=force.NextSupplies;
            Require(game.AdvanceUntil(Laws.RepairSetup+100,()=>!hull.Crew.GunnerHurt) &&
                force.Supplies==(force.Inbound.Deliveries-trips)*load && card.Reports[0].Crew.GunnerHurt &&
                game.VehicleEngagementChance(hull,truck.Leader,40)==accuracy,"paid care, aim or radio delay failed");
            Require(game.AdvanceUntil(80,()=>!card.Reports[0].Crew.GunnerHurt),"recovery never reached the card");

            var carrier=game.StageCheck(1,Role.Warden,hull.Position+Vector2.right*32);
            var driver=carrier.Leader;
            driver.WoundCrew(0,game.Ticks,default);
            driver.WoundCrew(1,game.Ticks,default);
            Require(driver.Mobile && driver.CrewLost,"lost crew destroyed the hull");
            game.Tick();
            Require(carrier.Wiped && !driver.Mobile,"crewless vehicle kept its orders");

            var lane=new Battlefield(CheckTerrain.Crossing());
            float Progress(Faction faction,bool wounded)
            {
                lane.Routes.NewTick();
                var p=new Section(0,1,Profile.Roster[(int)Role.Warden],"Driver",new Vector2(155.5f,40.5f),
                    -1,lane,4,faction:faction).Leader;
                p.Facing=Vector2.right;
                p.Driver=new RoadUser(p);
                if (wounded) p.WoundCrew(0,0,default);
                var start=p.Position;
                Require(p.Accept(lane,start+Vector2.right*60,1),"driver refused the test lane");
                for (int t=1;t<=120;t++)
                {
                    lane.Routes.NewTick();
                    p.Previous=p.Position;
                    p.Driver.Begin(p.Position,p.Facing,true,p.RoadTarget,1);
                    p.Step(lane,t);
                }
                return p.Position.x-start.x;
            }
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                float healthy=Progress(faction,false), hurt=Progress(faction,true);
                Require(hurt>0 && hurt<healthy*.8f,faction+" driver wound did not reduce travel");
            }
            return "Vehicle crew injury, radio delay, driving, aim, care and abandonment";
        }
    }
}
