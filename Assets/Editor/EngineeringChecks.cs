using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class EngineeringChecks
    {
        public static void Run(Vale vale)
        {
            ApproachHull(vale,Role.Engineer,FieldOp.Repair,Vector2.up*5.5f);
            ApproachHull(vale,Role.Mole,FieldOp.Repair,Vector2.up*5.5f);
            // The computer asks for a stop just inside its reach. Before the bow and behind the tail the digger needs more room than that.
            for (int i=0;i<8;i++) ApproachHull(vale,Role.Mole,FieldOp.Repair,Person.Rotate(Vector2.right,i*45)*(Skirmish.ExcavatorReach-.5f));
            ApproachHull(vale,Role.Hauler,FieldOp.Recover,Vector2.left*19);
            ApproachHull(vale,Role.Engineer,FieldOp.Salvage,Vector2.up*3);
            GoesThereFirst(vale);
            RepairAfterHold(vale);
            GunsMoveIntoRange(vale);
            QueuedExcavator(vale);
            WalledTrench(vale);
            BoardingAtTrench(vale);
            RepairRelief(vale);
            RepairReturn(vale);
            RepairWaits(vale);
            InterruptedWork(vale);
            Walls(vale);
            Bags(vale);
            TrenchSacks();
            TrenchGround();
            HandLaid(vale);
            Helicopters();
            Digging(vale);
            EmplacementMarks(vale);
            HelpBeforeMachine();
            WorkHours(vale);
            var layout=Vale.Load(vale.Id);
            Array.Clear(layout.levels,0,layout.levels.Length);
            var lot=Skirmish.Home(layout,2)+new Vector2(62.5f,-34.5f);
            layout.props=new[] { new Vale.Prop { model="Farm",x=lot.x,z=lot.y,yaw=24,radius=3.7f,size=1 } };
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,teamCount:3,supplies:300));
            game.StageEncounter(0);
            var map=game.Map;
            var nav=map.Routes;
            var house=map.StructureAt(lot);
            Group Stage(int side,Role role,Vector2 at) => game.Desk(side).Units[game.StageCheck(side,role,at).Id];
            var wire=game.Company.Yard+new Vector2(63.5f,22.5f);
            var steel=game.Rival.Yard-new Vector2(63.5f,22.5f);
            var workers=Stage(1,Role.Engineer,wire-Vector2.right*5);
            var mole=Stage(-1,Role.Mole,steel+Vector2.right*5);
            var towns=Stage(2,Role.Engineer,lot-Vector2.right*7);
            var span=Vector2.up*12;
            map.Fence(Works.Wire,wire-span,wire+span,-1);
            map.Fence(Works.TankTraps,steel-span,steel+span);
            nav.Block(wire+Vector2.up,0,Travel.Foot);
            var beam=(steel-Vector2.up).World(Battlefield.HedgehogHub);
            Require(!nav.Free(wire,Travel.Foot) && !nav.Free(steel,Travel.Wheel) &&
                ShotPath.First(map,beam-Vector3.right,beam+Vector3.right).Material==CoverMaterial.Metal,
                "missing starting obstacles");

            game.Company.Supplies=0;
            Require(game.Engineering.Clear(workers,wire,true)!=null && !game.Engineering.Working(workers),"unfunded cut started");
            game.Company.Supplies=300;
            var before=game.LanFingerprint();
            Require(game.Engineering.Clear(workers,wire,false)==null && game.Engineering.Clear(workers,steel,false)!=null &&
                game.LanFingerprint()==before,"preview changed the match or reached across the district");
            Require(game.Engineering.Clear(workers,wire,true)==null,"wire order refused");
            game.AdvanceTicks(30);
            Require(!nav.Free(wire,Travel.Foot) && game.Engineering.Working(workers),"instant clearance");
            game.Stop(workers);
            game.AdvanceTicks(35);
            Require(!nav.Free(wire,Travel.Foot) && !game.Engineering.Working(workers) && game.Company.Supplies==300,
                "interrupted cut changed the ground or spent supplies");
            Require(game.Engineering.Clear(workers,wire,true)==null && game.Engineering.Clear(mole,steel,true)==null,
                "could not resume or dispatch the excavator");

            var tank=game.StageCheck(-1,Role.Tank,steel+Vector2.down*32);
            var fitter=Stage(-1,Role.Engineer,tank.Position+Vector2.up*6);
            tank.Leader.Wound(false,game.Ticks);
            Require(game.Engineering.Repair(fitter,tank.Position,true)!=null,"fresh damage ignored");
            game.AdvanceTicks(98);
            Require(nav.OpenSegment(wire-Vector2.right*3,wire+Vector2.right*3,Travel.Foot) &&
                !nav.Free(wire+Vector2.up,Travel.Foot) && !nav.Free(wire+Vector2.up*9,Travel.Foot) &&
                game.Company.Supplies==300-Skirmish.FieldEngineering.CutWireCost && game.Engineering.Passages.Exists(p=>p.side==1 && p.at==wire),
                "wire gap, remaining obstacles, cost or lane mark");
            map.Fence(Works.Wire,wire-Vector2.up,wire+Vector2.up);
            int incoming=game.Rival.NextSupplies;
            Require(tank.Leader.Injuries==1 && game.Engineering.Repair(fitter,tank.Position,true)==null,"field repair refused");
            // The walk to the hull earns no repair progress.
            Require(game.RepairLeft(fitter,game.Desk(-1).Units[tank.Id])>Laws.RepairSetup*Skirmish.Step,
                "the time at the pointer left out setting up");
            Require(game.AdvanceUntil(Laws.RepairSetup+70,()=>tank.Leader.Aid!=0 || !game.Engineering.Working(fitter)) &&
                !game.Engineering.Passages.Exists(p=>p.at==wire),"marker survived a new obstruction");
            Require(tank.Leader.Injuries==1 && tank.Leader.Aid>0,"field repair skipped time");
            Require(game.AdvanceUntil(70,()=>!game.Engineering.Working(fitter)) && tank.Leader.Injuries==0 &&
                game.Rival.Supplies==300+game.Rival.Inbound.Deliveries*incoming-tank.RepairCost-Skirmish.FieldEngineering.ClearSteelCost,"paid repair or trap debit");
            Require(nav.OpenSegment(steel-Vector2.right*3,steel+Vector2.right*3,Travel.Wheel) &&
                !nav.Free(steel+Vector2.up*9,Travel.Wheel) && map.ClearWalls(beam-Vector3.right,beam+Vector3.right) &&
                ShotPath.First(map,beam-Vector3.right,beam+Vector3.right).Passed,"invisible steel or missing flank");

            // A crew goes on with its job until it hears of a new order.
            tank.Leader.Wound(false,game.Ticks);
            game.AdvanceTicks(98);
            Require(game.Engineering.Repair(fitter,tank.Position,true)==null,"second field repair refused");
            game.AdvanceUntil(Laws.RepairSetup+70,()=>tank.Leader.Aid!=0);
            var menders=game.Sections(-1)[fitter.Id];
            float begun=tank.Leader.Aid, mended=begun;
            game.Stop(fitter);
            for (int i=0;i<100 && menders.AwaitingOrder(fitter);i++) { mended=Mathf.Max(mended,tank.Leader.Aid); game.Tick(); }
            game.Tick();
            Require(tank.Leader.Setup(fitter.Id,game.Ticks)==Laws.RepairSetup &&
                tank.Leader.Setup(fitter.Id,game.Ticks+61*Production.TicksPerSecond)==0 &&
                tank.Leader.Setup(fitter.Id+1,game.Ticks)==0,"the kit did not stay with the right crew for one minute");
            Require(begun>0 && mended>begun && tank.Leader.Injuries==1 && !game.Engineering.Working(fitter),
                "the repair stood still while the next order was on its way, or outlived it");

            house.Integrity=.6f;
            var army=game.Of(2);
            float supplies=army.Supplies;
            Require(game.Engineering.Reinforce(towns,lot,false)==null && army.Supplies==supplies &&
                game.Engineering.Reinforce(towns,lot,true)==null && army.Supplies==supplies-Structure.Price,
                "fortification preview or booking");
            int shoring=(30+game.WorkSeconds(army.Works[0]))*Production.TicksPerSecond;
            Require(game.AdvanceUntil(shoring,()=>house.Integrity>=1) && house.Integrity==1 && house.Fortification==1,
                "engineers could not shore up a house");
            house.Integrity=0;
            game.AdvanceTicks(25);
            var a=lot-Vector2.right*7;
            var b=lot+Vector2.right*7;
            Require(house.Rubble && !map.ClearView(a,.7f,b,.7f) && !nav.OpenSegment(a,b,Travel.Wheel),
                "collapse failed to leave rubble");
            var digger=Stage(2,Role.Mole,lot+Vector2.up*8);
            Require(game.Engineering.Clear(digger,lot,true)==null,"rubble order refused");
            // A small bucket takes its time over a house.
            int shovelling=(20+Mathf.CeilToInt(Laws.WorkSeconds(house.Debris,0,digger.Vehicle.Bucket,0)))*Production.TicksPerSecond;
            game.AdvanceUntil(shovelling,()=>map.StructureAt(lot)==null);
            game.AdvanceTicks(20);
            Require(map.StructureAt(lot)==null && map.ClearView(a,.7f,b,.7f) &&
                ShotPath.First(map,a.World(.7f),b.World(.7f)).Passed && nav.OpenSegment(a,b,Travel.Wheel) &&
                nav.OpenSegment(a,b,Travel.Foot) && nav.Buildable(lot) && game.Engineering.Clear(digger,lot,true)!=null,
                "cleared rubble still blocks sight, shots, construction or movement");
        }

        static void Helicopters()
        {
            var craft=Laws.AH64E;
            var hover=Laws.Flight(craft,craft.MissionKg,0);
            float loss=Laws.FreeFieldLoss(152.4f*152.4f);
            Require(Mathf.Abs(craft.SourceDb-loss-82)<1.1f && Mathf.Abs(Laws.UH60M.SourceDb-loss-77)<1.1f &&
                Mathf.Abs(Laws.Huey.SourceDb-loss-83)<1.1f,"500 ft rotor flyover levels");
            var sweep=Laws.BladeSweep(craft.Rpm,1f/30);
            Require(Mathf.Abs(sweep*Mathf.Rad2Deg-6.816f)<.001f &&
                Mathf.Abs(Laws.BladeSweep(craft.Rpm,.5f*Laws.Shutter)*2-sweep)<.0001f &&
                Mathf.Abs(Laws.BladeCoverage(craft.MeanChord,craft.Radius,sweep)-.612f)<.001f &&
                Laws.BladeCoverage(craft.MeanChord,craft.Radius,0)==1,"blade travel over the shutter interval");
            var single=Laws.Flight(craft,craft.MissionKg,0,1);
            var moving=Laws.Flight(craft,craft.MissionKg,Laws.LowSpeed,1);
            Require(Mathf.Abs(hover.Wash-25)<.1f && Mathf.Abs(craft.BeatHz-18.93f)<.01f &&
                hover.Climb>0 && single.Climb<0 && moving.Climb>0,"Apache hover and translational lift");
            Require(Laws.Flight(craft,craft.MaxKg,0).RequiredWatts>hover.RequiredWatts &&
                Laws.Flight(craft,craft.MissionKg,0,0).FuelKgPerSecond==0 &&
                Mathf.Abs(Laws.LowSpeed*Laws.LowSpeed/Laws.NormalAcceleration-74.76f)<.1f,"flight envelope");
            for (float t=0;t<120;t+=.5f)
            {
                var (way,_,yaw)=Laws.HoverDrift(t,.37f);
                Require(Mathf.Max(Mathf.Abs(way.x),Mathf.Abs(way.z))<3*Laws.Foot && Mathf.Abs(way.y)<2*Laws.Foot && Mathf.Abs(yaw)<5,"a hover held loosely");
            }
            float peak=1.6f*craft.Radius;
            float Radial(float r,float h=1) => Laws.WashAt(craft,hover.Wash,h,r);
            Require(Radial(0)==0 && Radial(peak)>Radial(peak/2) &&
                Mathf.Abs(Radial(peak,2*craft.Radius)/Radial(peak)-.92f)<.01f &&
                Laws.Sand.DustFlux(Radial(peak,2.6f*craft.Radius))>0 &&
                Laws.Sand.DustFlux(Radial(peak,24*craft.Radius))==0 &&
                Laws.WashCentre(Vector2.right,Vector2.right*2,10,20)==Vector2.zero,"wake height and drift");
            Require(Laws.Sand.DustFlux(6.6f)==0 && Laws.Sand.DustFlux(6.8f)>0 &&
                Laws.Sand.DustFlux(10)>Laws.Ploughed.DustFlux(10) && Laws.Ploughed.DustFlux(10)>0 &&
                Laws.Pavement.DustFlux(25)==0 && Laws.Field.DustFlux(25)==0 && Laws.PackedEarth.DustFlux(10)>0,"dust onset by surface");
            FastRopes(false);
            FastRopes(true);
            ShotDownOverHouse();
            Arrival();
            RopePlaces();
            RoofFromAnySide();
            Turns();
            WayHome();
            ComesDownOnTheWay();
            BreaksOffLanding();
            HitWhileBreaking();
            AttackRuns();
            MissilesInRuns();
            StepsTaken();
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            {
                FastRopes(false,terrace:true,army:army);
                AirDefense(army);
                AirDefenseMarch(army);
                Flares(army);
                TurnsToFlare(army);
                HelicopterFire(Role.Tank,VehicleMount.MissileL,army);
                if (army==Faction.FreeTowns) continue;
                HelicopterFire(Role.Hauler,VehicleMount.Aux,army);
                HelicopterFire(Role.Hauler,VehicleMount.Main,army);
            }
            // A clearance sampled over uneven ground must survive a hover without
            // drifting down to the next representable float.
            var slope=new FlightState(craft);
            const float clearance=54.3199959f;
            slope.SetLevel(clearance,15.0002f);
            Require(slope.Level==clearance && slope.Height>0,"clearance over a slope");
            FieldLanding();
            foreach (var army in new[]{Faction.Union,Faction.FreeTowns}) LossCauses(army);
            foreach (var army in new[]{Faction.Union,Faction.FreeTowns}) FallOnWall(army);
            Recovery();
            BackToPost();
            LandingWaits();
            RopeRoom();
            Attitude();
            FlightPreview();
            PopUp();
            FirstTouch();
            Falls();
            UphillFlight();
            SharedApproach();
            foreach (var map in new[]{District.RedSalt,District.Foundry})
            foreach (int side in new[]{1,-1}) HelicopterOpening(map,side);
            HelicopterFire(Role.Tank,VehicleMount.MissileL,Faction.FreeTowns,smoke:true);
            HelicopterOpening(District.RedSalt,1,Faction.Frontier,Faction.Union,Role.BlackHawk);
            HelicopterOpening(District.Foundry,-1,Faction.China,Faction.Frontier,Role.BlackHawk);
            HelicopterOpening(District.RedSalt,-1,Faction.FreeTowns,Faction.China,Role.Apache);
        }

        static void FastRopes(bool shotDown,bool terrace=false,Faction army=Faction.Union)
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            var over=at+Vector2.right*70;
            var game=Open(layout,army,props:terrace ? new[] {
                new Vale.Prop { model="PostOffice",x=over.x,z=over.y,yaw=31,radius=4,size=1 }
            } : null);
            var (carrier,unit)=game.Stage(1,Role.BlackHawk,at);
            var pilot=carrier.Leader;
            var cabin=carrier.Vehicle.Airframe;
            Require(game.Company.Offers(Role.BlackHawk) && pilot.Bench.Length==cabin.Seats &&
                cabin.Length<=Landing.PadRadius && cabin.FuelKg>0 && cabin.MissionKg<=cabin.MaxKg &&
                Laws.Flight(cabin,cabin.MissionKg,0).Climb>0,$"{army} cannot lift a full cabin");
            for (int i=0;i<carrier.CrewSize;i++)
            {
                var seat=carrier.Vehicle.Plates.Crew[i];
                var spot=at+pilot.Facing*seat.x+Vector2.Perpendicular(pilot.Facing)*seat.y;
                Require(pilot.StruckSeat(game.Map,spot.World(1))==i,$"{army} hit the wrong crew member");
            }
            var (squad,riders)=game.Stage(1,Role.Line,at+Vector2.right*16);
            var refused=game.Board(riders,unit);
            Require(refused==null && game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)>0,90),
                $"troops did not board {carrier.Vehicle.Build}: {refused ?? squad.Response}, door {squad.Destination-at}");
            Require(Array.FindAll(pilot.Bench,p=>p!=null).Length==squad.People.Length,"missing rider at a seat");
            Require(game.Move(unit,over) && game.Wait(()=>pilot.Airborne && pilot.Position==over && pilot.Velocity==default,60),
                $"loaded {carrier.Vehicle.Build} did not arrive");
            var approach=pilot.Facing;
            var error=game.Unload(unit);
            Require(error==null && game.Wait(()=>Array.Exists(pilot.Bench,p=>p?.Descent?.Line==1) &&
                Array.Exists(pilot.Bench,p=>p?.Descent?.Line==2),20),
                $"both ropes should be in use ({error}, {pilot.Flight.Height} m, gate {carrier.Gate})");
            if (terrace)
            {
                var house=game.Map.StructureAt(over,0);
                Require(house is { RoofAccess:true } && carrier.Accepted.Building==house.Id,"missed the terrace");
                var (middle,nose)=house.RopeDrop;
                float deck=house.DeckHeight(game.Map);
                Require(pilot.Facing==(Vector2.Dot(approach,nose)<0 ? -nose : nose) &&
                    (pilot.Position+pilot.Facing*carrier.Vehicle.Plates.Rope.Forward-middle).sqrMagnitude<.0001f &&
                    Mathf.Abs(pilot.Flight.Level+carrier.Vehicle.Plates.Rope.Sill-deck-Laws.RopeHeight)<.001f,"misaligned hover over roof");
                foreach (var man in squad.People)
                {
                    Require(man.Building==house && man.Post>=0 && house.Holders[man.Post]==man,"missing roof reservation");
                    if (man.Descent is not { } slide) continue;
                    var cue=new Motion(man,1,game.Ticks,true,true,true);
                    var beam=middle+Vector2.Perpendicular(pilot.Facing)*(slide.Line==1 ? 1 : -1)*carrier.Vehicle.Plates.Rope.Offset;
                    Require((cue.RopeAt-beam).sqrMagnitude<.0001f,"rope grip missed the door beam");
                    Require(house.RopeSuits(man.Post,man.Position) && slide.Floor==deck &&
                        Mathf.Abs(cue.Lift-man.ClimbRise-game.Map.PhysicalHeight(man.Position))<.001f &&
                        Mathf.Abs(cue.Lift-cue.ClimbHeight*(1-cue.Climb)-deck)<.001f,"roof rope and hit height disagree");
                }
                // Another arrival is crossing the left landing as the first pair reaches the deck.
                var left=Array.Find(squad.People,p=>p.Descent?.Line==1);
                var right=Array.Find(squad.People,p=>p.Descent?.Line==2);
                var touch=left.Descent.Start+left.Descent.Duration;
                while (game.Ticks<touch-1) game.Tick();
                var above=Array.Find(squad.People,p=>p!=left && p.Descent?.Line==1);
                var crossing=game.StageCheck(1,Role.Line,at).Leader;
                crossing.TravelWith(left.Position,left.Facing);
                Require(above!=null && crossing.LandOnRoof(game.Map,game.Ticks,house),"roof crossing setup");
                float before=above.ClimbRise;
                game.Tick();
                Require(left.Descent is { Paused:true } && above.ClimbRise==before && right.Inside &&
                    new Motion(above,0,game.Ticks).Lift==new Motion(above,1,game.Ticks).Lift,
                    "occupied landing did not stop just its own file");
                Require(game.Wait(()=>squad.Riding==null,45) && squad.Garrison==house && squad.Destination==house.Door &&
                    squad.Accepted.Kind==Intent.Garrison && squad.Accepted.Building==house.Id &&
                    Array.TrueForAll(pilot.Bench,p=>p==null) &&
                    game.Wait(()=>Array.TrueForAll(squad.People,p=>p.Inside && p.Building==house && p.AtPost),60),
                    "troops did not leave the ropes for their assigned posts");
                return;
            }
            foreach (var man in squad.People)
                if (man.Descent!=null)
                    Require(Vector2.Dot(squad.Landings[man.Slot]-man.Position,man.Position-pilot.Position-
                        pilot.Facing*carrier.Vehicle.Plates.Rope.Forward)>0,"rider sent back under the aircraft after landing");
            var first=Array.Find(squad.People,p=>p.Descent!=null);
            float height=first.ClimbRise;
            Require(!Look.Hidden(first) && game.Wait(()=>first.ClimbRise<height*.95f,3),"rider hidden or stationary");
            var pose=new Motion(first,1,game.Ticks,true,true,true);
            Require(pose.Roping && pose.Climb>0 && pose.Climb<1 && Mathf.Abs(pose.Lift-first.ClimbRise)<.001f,
                "rider and his hit position disagree");
            if (shotDown)
            {
                Require(game.Wait(()=>Array.FindAll(squad.People,p=>p.Descent!=null).Length>=4,2) &&
                    game.Ticks-first.Descent.Start==Production.TicksPerSecond && !pilot.RopeReady(1,game.Ticks),
                    "second pair did not follow at one-second spacing");
                first.Wound(true,game.Ticks);
                pilot.Wound(true,game.Ticks,carrier.Durability);
                Require(pilot.Flight.Falling && Array.Exists(squad.People,p=>p.Aboard),"no passengers during forced descent");
                Require(game.Wait(()=>!pilot.Mobile && squad.Riding==null,30) && !pilot.Airborne && pilot.HullPresent &&
                    !pilot.HasRopers && Array.TrueForAll(pilot.Bench,p=>p==null) &&
                    Array.TrueForAll(squad.People,p=>p.Descent==null && p.Carrier==null),
                    "wreck retained a passenger or a rope");
                return;
            }
            // Called away with men on the ropes, it holds still until the whole squad is down (LastManDown), then flies on.
            Require(game.Move(unit,at),"no move with men on the ropes");
            Vector2? touchdown=null;
            bool walked=false;
            Require(game.Wait(()=>
                {
                    Require(squad.Riding==null || pilot.Position==over,"left with men still to come down");
                    if (first.Descent==null) walked|=(first.Position-(touchdown??=first.Position)).sqrMagnitude>.25f;
                    return squad.Riding==null;
                },30) &&
                !pilot.HasRopers && first.Carrier==null && Array.TrueForAll(pilot.Bench,p=>p==null) &&
                Array.TrueForAll(squad.People,p=>p.Carrier==null && p.Mobile),
                $"incomplete descent ({Array.FindAll(squad.People,p=>p.Aboard).Length} aboard, roping {pilot.HasRopers}, {carrier.Accepted.Purpose})");
            Require(walked,"soldiers on foot froze while the rest came down");
            Require(game.Wait(()=>pilot.Position==at && pilot.Velocity==default,40),"queued flight did not resume");
        }

        // Two crews are sent to one place. Each brakes across its way in, stops there once and has men on the ropes as it
        // stands. The second waits for the first and keeps its order.
        static void Arrival()
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            var over=at+Vector2.right*150;
            var game=Open(layout);
            var crews=new (Section carrier,Group unit,Section squad)[2];
            for (int i=0;i<crews.Length;i++)
            {
                var from=at+Vector2.up*(60*i);
                var (carrier,unit)=game.Stage(1,Role.BlackHawk,from);
                var squad=game.StageCheck(1,Role.Line,from+Vector2.right*16);
                Require(game.Board(game.Groups[squad.Id],unit)==null &&
                    game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)==squad.People.Length,90),"troops did not board");
                crews[i]=(carrier,unit,squad);
            }
            foreach (var (_,unit,squad) in crews)
                Require(game.DropOff(unit,new List<Group> { game.Groups[squad.Id] },over,over+Vector2.right*20,null,false)==null,"drop refused");
            for (int i=0;i<crews.Length;i++)
            {
                var (carrier,unit,squad)=crews[i];
                var pilot=carrier.Leader;
                bool Near() => (pilot.Position-over).sqrMagnitude<4;
                Require(game.Wait(()=>Near(),90),$"crew {i} did not arrive");
                float past=0;
                var way=pilot.Velocity.normalized;
                Require(game.Wait(()=> { past=Mathf.Max(past,Vector2.Dot(pilot.Position-over,way)); return pilot.HasRopers; },8) && past<.5f,
                    $"crew {i} ran {past:F1} m past the landing zone ({carrier.Accepted.Purpose}, {squad.Response})");
                Require(pilot.Position==over && Mathf.Abs(Vector2.Dot(pilot.Facing,way))<.5f,$"crew {i} does not stand across its way in");
                Require(game.Wait(()=>squad.Riding==null,20) && Array.TrueForAll(squad.People,p=>p.Mobile && p.Carrier==null),$"crew {i} kept somebody aboard");
                Require(game.Move(unit,at+Vector2.up*(60*i)),"departure refused");
            }
        }

        // Off the ropes each man goes straight to his own place on the ring and stays there, his back to the others.
        // Sent only to where they came down, nobody is called back in under the aircraft.
        static void RopePlaces()
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            var over=at+Vector2.right*150;
            foreach (var role in new[]{Role.Specialist,Role.Line})
            {
                var game=Open(layout);
                var (carrier,unit)=game.Stage(1,Role.BlackHawk,at);
                var squad=game.StageCheck(1,role,at+Vector2.right*16);
                Require(game.Board(game.Groups[squad.Id],unit)==null && game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)==squad.People.Length,90),"troops did not board");
                Require(game.DropOff(unit,new List<Group> { game.Groups[squad.Id] },over,over,null,false)==null,"drop refused");
                Vector2[] places=null;
                Require(game.Wait(()=> { places=squad.Landings ?? places; return places!=null && squad.Riding==null; },120),$"{role} never came down");
                game.AdvanceTicks(10*Production.TicksPerSecond);
                foreach (var p in squad.People)
                {
                    float off=(p.Position-places[p.Slot]).magnitude;
                    Require(off<1.5f,$"{role} {p.Slot} left his place on the ring by {off:F1} m");
                    Require(Vector2.Dot(p.Facing,(p.Position-over).normalized)>0,$"{role} {p.Slot} looks in at the others");
                }
                var rest=Array.ConvertAll(squad.People,p=>p.Position);
                game.AdvanceTicks(10*Production.TicksPerSecond);
                Require(Array.TrueForAll(squad.People,p=>p.Position==rest[p.Slot]),$"{role} fidgets on the ring");
            }
        }

        // The aircraft stands beside the middle of a roof with its ropes over it. Which roof that is doesn't depend on where
        // the nose points yet. Otherwise it lets the squad down in the street.
        static void RoofFromAnySide()
        {
            // With the houses of the town, which the other checks here leave out.
            var game=new Skirmish(Vale.Load(District.RedSalt),new MatchRules(BattleMode.Conquest,versus:true),17);
            var craft=game.StageCheck(1,Role.BlackHawk,game.Map.Size.Center).Vehicle;
            int roofs=0;
            foreach (var house in game.Structures)
            {
                if (!house.RoofAccess) continue;
                ++roofs;
                var (middle,nose)=house.RopeDrop;
                foreach (int side in new[]{-1,1})
                    for (int turn=0;turn<360;turn+=30)
                        Require(game.RoofUnder(middle-nose*(side*craft.Plates.Rope.Forward),Person.Rotate(nose,turn),craft)==house,
                            $"over {house.Name} it doesn't know the roof with its nose {turn} degrees off");
            }
            Require(roofs>50,$"only {roofs} flat roofs in the town");
        }

        // It falls on the house. Everybody who was in it still gets out, onto open ground.
        static void ShotDownOverHouse()
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            var over=at+Vector2.right*70;
            var game=Open(layout,props:new[] { new Vale.Prop { model="PostOffice",x=over.x,z=over.y,yaw=31,radius=4,size=1 } });
            var (carrier,unit)=game.Stage(1,Role.BlackHawk,at);
            var pilot=carrier.Leader;
            var squad=game.StageCheck(1,Role.Line,at+Vector2.right*16);
            Require(game.Board(game.Groups[squad.Id],unit)==null && game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)>0,90),"troops did not board");
            Require(game.Move(unit,over) && game.Wait(()=>pilot.Airborne && pilot.Position==over && pilot.Velocity==default,60),"did not reach the house");
            pilot.Wound(true,game.Ticks,carrier.Durability);
            Require(game.Wait(()=>!pilot.Airborne && !pilot.Mobile,30) && game.Map.StructureAt(pilot.Position,0)!=null,"did not come down on the house");
            Require(game.Wait(()=>squad.Riding==null,30) && Array.TrueForAll(pilot.Bench,p=>p==null) &&
                Array.TrueForAll(squad.People,p=>p.Carrier==null && (!p.Mobile || game.Map.Routes.Free(p.Position,Travel.Foot))),
                $"{Array.FindAll(squad.People,p=>p.Aboard).Length} of {squad.People.Length} stayed in the wreck on the house");
        }

        // Somebody stands on each step of a parked helicopter and has no reason to move. The squad gets off all the same.
        static void StepsTaken()
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            var game=Open(layout);
            var (carrier,unit)=game.Stage(1,Role.BlackHawk,at);
            var squad=game.StageCheck(1,Role.Line,at+Vector2.right*16);
            Require(game.Board(game.Groups[squad.Id],unit)==null && game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)>0,90),"troops did not board");
            Require(game.TransportDoor(carrier,default,out var left,exit:true),"no free step beside a parked helicopter");
            var across=Vector2.Perpendicular(carrier.Leader.Facing);
            var right=left-across*(2*Vector2.Dot(left-at,across));
            var others=game.StageCheck(1,Role.Line,at-Vector2.right*30);
            others.People[1].TravelWith(left,across);
            others.People[2].TravelWith(right,-across);
            Require(!game.TransportDoor(carrier,default,out _,exit:true,squad.People[0]),"both steps should be taken");
            Require(game.Unload(unit)==null && game.Wait(()=>squad.Riding==null,60) && Array.TrueForAll(squad.People,p=>p.Carrier==null),
                $"{Array.FindAll(squad.People,p=>p.Aboard).Length} of {squad.People.Length} stayed aboard because somebody stood on the step");
        }

        static void Attitude()
        {
            foreach (var role in new[]{Role.Apache,Role.BlackHawk})
            {
                var game=Open(Vale.Load(District.RedSalt));
                var at=game.Map.Size.Center;
                var pilot=game.StageCheck(1,role,at).Leader;
                var craft=pilot.Team.Vehicle.Airframe;
                pilot.Facing=Vector2.right;
                var flight=pilot.Flight;
                flight.SetLevel(Laws.LowHeight,0);
                uint hash=game.LanFingerprint();
                flight.Tilt.x=.0001f;
                Require(game.LanFingerprint()!=hash,"flight attitude missing from LAN fingerprint");
                flight.Tilt=default;
                var goal=at+Vector2.right*38;
                Require(pilot.Accept(game.Map,goal,pilot.LastOrder+1),"short flight refused");
                var limits=Laws.FlightLimits(craft,flight.Departure,false);
                var evasive=Laws.FlightLimits(craft,flight.Departure,true);
                Require(evasive.Acceleration==Laws.NormalAcceleration && evasive.Rate==craft.PitchRate &&
                    (role==Role.Apache ? limits==evasive :
                        limits.Acceleration<evasive.Acceleration && limits.Rate<evasive.Rate),
                    "short transport hop and evasive flight use the wrong limits");
                bool dipped=false,flared=false;
                for (int i=0;i<30*Production.TicksPerSecond;i++)
                {
                    var speed=pilot.Velocity;
                    var tilt=flight.Tilt;
                    game.Tick();
                    Require(Mathf.Abs(flight.Tilt.x-tilt.x)<=limits.Rate*Skirmish.Step+.001f &&
                        Mathf.Abs(flight.Tilt.y-tilt.y)<=Rotorcraft.RollRate*Skirmish.Step+.001f,"attitude snapped");
                    if (pilot.Position==goal && pilot.Velocity==default) break;
                    float change=(pilot.Velocity.x-speed.x)/Skirmish.Step;
                    Require(Mathf.Abs(change)<=limits.Acceleration+.001f &&
                        Mathf.Abs(change+Laws.TiltAcceleration(flight.Tilt.x))<.001f,"pitch did not drive bounded acceleration");
                    dipped|=flight.Tilt.x<0;
                    flared|=dipped && flight.Tilt.x>0;
                }
                Require(flared && pilot.Position==goal && pilot.Velocity==default && flight.Tilt==default,
                    "failed to flare and settle level at the destination");
            }
        }

        // Behind a house it waits for a report, looks over the roof, fires and goes back down. The forecast of a missile
        // team's sky is what its gunner really sees.
        static void PopUp()
        {
            var layout=Vale.Load(District.RedSalt);
            var over=layout.Size.Center;
            var prop=new Vale.Prop { model="PostOffice",x=over.x,z=over.y,yaw=0,radius=4,size=1 };
            (Skirmish game,Person pilot,Section tank) Stage(int side=1)
            {
                var game=Open(Vale.Load(District.RedSalt),props:new[]{prop},versus:side>0);
                var pilot=game.StageCheck(side,Role.Apache,over-Vector2.right*45).Leader;
                pilot.Facing=Vector2.right;
                // From normal height it sees over the house anyway.
                pilot.Team.StayLow=true;
                float ground=game.Map.PhysicalHeight(pilot.Position);
                pilot.Flight.SetLevel(game.Map.RotorClearance(pilot.Position,pilot.Team.Vehicle.Airframe.Radius),ground);
                var tank=game.StageCheck(-side,Role.Tank,over+Vector2.right*25);
                tank.HoldFire=true;
                return (game,pilot,tank);
            }
            (float top,bool fired,float after,uint hash) Watch(Skirmish game,Person pilot,int seconds)
            {
                float hover=pilot.Flight.Level, top=0, after=0;
                int Rounds()
                {
                    int left=pilot.Ammo;
                    foreach (var station in pilot.Stations) left+=station.Ammo;
                    return left;
                }
                int had=Rounds();
                bool fired=false;
                for (int i=0;i<seconds*Production.TicksPerSecond;i++)
                {
                    game.Tick();
                    after=pilot.Flight.Level-hover;
                    top=Mathf.Max(top,after);
                    fired|=Rounds()<had;
                    if (fired && after<.01f) break;
                }
                return (top,fired,after,game.LanFingerprint());
            }
            void Report(Skirmish game,Section enemy) => game.Desk(-enemy.Side).Receive(new Sighting(enemy.Leader,game.Ticks,"Check"),game.Ticks);

            var (quiet,waiting,unseen)=Stage();
            Require(!new Look(waiting,0,true).Sees(quiet.Map,unseen.Leader),"the house doesn't hide the tank");
            var still=Watch(quiet,waiting,10);
            Require(still.top<.01f && !still.fired,$"rose {still.top} m for a tank nobody reported");

            (float top,bool fired,float after,uint hash) Rise()
            {
                var (game,pilot,tank)=Stage();
                Report(game,tank);
                var survey=new Battlefield.SurveyMask(game.Map);
                survey.Refresh(game.Armies,1);
                var path=new List<(Vector3 at,bool covered)>();
                uint before=game.LanFingerprint();
                game.Helicopters.FlightPath(game.Groups[pilot.Team.Id],pilot.Position+Vector2.up*2,survey,path);
                Require(game.LanFingerprint()==before && path.Count>2 && path[^1].at.y>path[^2].at.y+1,"the way doesn't show the rise at its end");
                return Watch(game,pilot,30);
            }
            var rise=Rise();
            Require(rise.top>1 && rise.fired && rise.after<.01f,$"rose {rise.top} m, fired {rise.fired}, ended {rise.after} m above its hover");
            Require(rise.hash==Rise().hash,"rose differently the second time");

            // The computer's pilots do the same while a person plays the other side.
            var (alone,its,mine)=Stage(-1);
            Report(alone,mine);
            var answer=Watch(alone,its,30);
            Require(answer.top>1 && answer.fired && answer.after<.01f,$"the computer's rose {answer.top} m, fired {answer.fired}");

            // One look settles an old report of somebody who has left.
            var (empty,looking,gone)=Stage();
            Report(empty,gone);
            foreach (var member in gone.People) member.Position=member.Previous=over-Vector2.right*400;
            int looks=0;
            float last=0;
            for (int i=0;i<60*Production.TicksPerSecond;i++)
            {
                empty.Tick();
                if (last==0 && looking.Flight.Rise>0) ++looks;
                last=looking.Flight.Rise;
            }
            Require(looks==1,$"rose {looks} times for one report of a tank that left");

            var (held,holding,shown)=Stage();
            Report(held,shown);
            holding.Team.HoldFire=true;
            Require(Watch(held,holding,10).top<.01f,"rose with its fire held");

            var (watched,careful,bait)=Stage();
            var team=watched.StageCheck(-1,Role.AirDefense,over+Vector2.right*60);
            team.HoldFire=true;
            Report(watched,bait);
            Report(watched,team);
            Require(Watch(watched,careful,10).top<.01f,"rose into the reach of a reported missile team");

            var (sky,_,_)=Stage();
            var own=sky.StageCheck(1,Role.AirDefense,over-Vector2.right*12);
            var man=Array.Find(own.People,p=>p.MemberRole==Role.AirDefense);
            var guest=sky.StageCheck(-1,Role.Apache,over+Vector2.up*150).Leader;
            var known=new Battlefield.SurveyMask(sky.Map);
            known.Refresh(sky.Armies,1);
            var eye=new Look.Preview(sky.Map,known,sky.Groups[own.Id],new Place(man.Slot,man.Position,PlaceKind.Open,-1,0),null,man.Facing);
            int open=0,shut=0;
            for (int turn=0;turn<360;turn+=15)
            for (int reach=30;reach<=330;reach+=50)
            {
                var at=man.Position+Person.Rotate(Vector2.right,turn)*reach;
                if (!sky.Map.Size.Inside(at,20)) continue;
                guest.Position=guest.Previous=at;
                guest.Flight.SetLevel(sky.Map.RotorClearance(at,guest.Team.Vehicle.Airframe.Radius),sky.Map.PhysicalHeight(at));
                bool live=reach<=man.Range && new Look(man,0,true).Sees(sky.Map,guest);
                bool shownOpen=eye.Sight(at,out var _)==Look.Obstruction.Clear;
                Require(live==shownOpen,$"sky at {turn}°, {reach} m: shown {shownOpen}, the gunner {live}");
                if (live) ++open; else ++shut;
            }
            Require(open>0 && shut>0,$"sky open at {open} places, shut at {shut}");
        }

        // The way shown before the click: where the order really goes, only from what was reported, and nothing in the battle moves.
        static void FlightPreview()
        {
            foreach (var district in new[]{District.Foundry,District.RedSalt})
            {
                var game=Open(Vale.Load(district));
                var map=game.Map;
                var from=map.Size.Center-Vector2.right*300;
                var goal=map.Size.Center+Vector2.right*200;
                var pilot=game.StageCheck(1,Role.BlackHawk,from).Leader;
                var unit=game.Groups[pilot.Team.Id];
                pilot.Flight.SetLevel(map.RotorClearance(from,pilot.Team.Vehicle.Airframe.Radius),map.PhysicalHeight(from));
                map.Routes.Nearest(goal-Vector2.right*60,Travel.Wheel,out var post,40);
                var gun=game.StageCheck(-1,Role.IFV,post);
                var rifles=game.StageCheck(-1,Role.Line,post+Vector2.right*12);
                gun.HoldFire=rifles.HoldFire=true;
                var survey=new Battlefield.SurveyMask(map);
                var path=new List<(Vector3 at,bool covered)>();
                List<(Vector3 at,bool covered)> Show()
                {
                    var before=(game.StateHash(),game.LanFingerprint());
                    survey.Refresh(game.Armies,1);
                    game.Helicopters.FlightPath(unit,goal,survey,path);
                    Require((game.StateHash(),game.LanFingerprint())==before,$"{district}: showing the way changed the battle");
                    return new(path);
                }
                var unseen=Show();
                Require(unseen.Count>2 && !unseen.Exists(p=>p.covered),$"{district}: the way gave away a gun nobody reported");
                foreach (var (at,_) in unseen)
                    Require(at.y>=map.RotorClearance(at.Ground(),pilot.Team.Vehicle.Airframe.Radius)-.001f,$"{district}: the way at {at} is lower than the pilot flies");
                game.Desk(1).Receive(new Sighting(rifles.Leader,game.Ticks,"Check"),game.Ticks);
                Require(!Show().Exists(p=>p.covered),$"{district}: rifles were shown as a danger to an aircraft");
                game.Desk(1).Receive(new Sighting(gun.Leader,game.Ticks,"Check"),game.Ticks);
                var known=Show();
                float range=gun.Vehicle.Gun.Range;
                Require(known.Exists(p=>p.covered) && !known[0].covered &&
                    known.TrueForAll(p=>!p.covered || Vector2.Distance(p.at.Ground(),gun.Position)<=range),
                    $"{district}: {known.FindAll(p=>p.covered).Count} of {known.Count} points covered by the reported gun");
                var stood=gun.Leader.Position;
                gun.Leader.Position=from;
                Require(Show().TrueForAll(p=>known.Contains(p)),$"{district}: a gun that left unseen moved the danger");
                gun.Leader.Position=stood;
                Require(game.Move(unit,goal),$"{district}: flight refused");
                Require(game.Wait(()=>pilot.Goal!=from,10) && (pilot.Goal-known[^1].at.Ground()).sqrMagnitude<.01f,
                    $"{district}: ordered to {pilot.Goal}, shown {known[^1].at}");
            }
        }

        // However it is lost, it falls along the same path. It comes down as much sooner as its lowest point then hangs lower.
        static void Falls()
        {
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            foreach (var role in new[]{Role.Apache,Role.BlackHawk})
            {
                (float reach,float sink,int ticks,Vector2 tilt,float turned,Vector2 before,float torque,uint hash) Drop(string way)
                {
                    var game=Open(Vale.Load(District.RedSalt),army);
                    var pilot=game.StageCheck(1,role,game.Map.Size.Center).Leader;
                    var gunner=game.StageCheck(-1,Role.IFV,game.Map.Size.Center+Vector2.right*300).Leader;
                    gunner.Team.HoldFire=pilot.Team.HoldFire=true;
                    pilot.Facing=Vector2.right;
                    var flight=pilot.Flight;
                    flight.SetLevel(Laws.LowHeight,0);
                    Require(pilot.Accept(game.Map,pilot.Position+Vector2.right*150,pilot.LastOrder+1),"flight refused");
                    game.AdvanceTicks(Production.TicksPerSecond*4);
                    var facing=pilot.Facing;
                    var before=flight.Tilt;
                    var plates=pilot.Team.Vehicle.Plates;
                    var body=pilot.Position.World(flight.Level+plates.Hull.center.y);
                    var tail=body+facing.World(0)*plates.Hull.min.x;
                    pilot.Fall(game.Ticks,way switch
                    {
                        "tail"=>new HitSource(gunner,Weapon.Launcher,tail-facing.World(0)*100,tail),
                        "side"=>new HitSource(gunner,Weapon.Launcher,body+new Vector3(0,-20,100),body+Vector3.up*.6f+facing.World(0)*(plates.Rotor.x+1)),
                        _=>new HitSource(null,BattleCause.Fuel)
                    });
                    float torque=flight.Torque, turned=0;
                    int start=game.Ticks;
                    while (pilot.Mobile && game.Ticks-start<Production.TicksPerSecond*20)
                    {
                        var last=pilot.Facing;
                        game.Tick();
                        turned+=BattleMath.SignedAngle(last,pilot.Facing);
                    }
                    return (Laws.Overhang(pilot.Team.Vehicle,flight.Tilt),-flight.VerticalSpeed,game.Ticks-start,flight.Tilt,turned,before,torque,game.LanFingerprint());
                }
                var engine=Drop("engine");
                var tail=Drop("tail");
                var side=Drop("side");
                foreach (var other in new[]{tail,side})
                    {
                    float sooner=(engine.ticks-other.ticks)*Skirmish.Step*engine.sink, lower=other.reach-engine.reach, step=Skirmish.Step*engine.sink;
                    Require(Mathf.Abs(sooner-lower)<=step+.2f*Mathf.Abs(lower),$"{army} {role} came down {sooner} m sooner, its lowest point hung {lower} m lower");
                }
                Require(tail.hash==Drop("tail").hash,$"{army} {role} fell differently the second time");
                Require(engine.torque==0 && Mathf.Abs(engine.turned)<1,$"{army} {role} turned {engine.turned} when its engine stopped");
                Require(side.torque==0 && Mathf.Abs(side.tilt.y-side.before.y)>1,$"{army} {role} rolled {side.tilt.y-side.before.y} from a hit on the side, turn {side.torque}, {side.ticks} ticks, {side.tilt} from {side.before}");
                bool coaxial=army==Faction.Frontier && role==Role.Apache, left=army is Faction.Frontier or Faction.China;
                Require(coaxial ? tail.torque==0 : tail.turned*(left || army==Faction.FreeTowns && role==Role.Apache ? 1 : -1)>5,
                    $"{army} {role} turned {tail.turned} without its tail rotor");
            }
            // The nose swings down towards the path and not past it in the length of such a fall.
            {
                var tilt=Vector2.zero;
                var turn=Vector3.zero;
                for (int i=0;i<Production.TicksPerSecond*2;i++)
                    Laws.Tumble(Laws.Mi8,Laws.Mi8.MissionKg,0,new Vector3(20,-10,0),ref tilt,ref turn);
                Require(tilt.x<-1 && tilt.x>-26.6f && tilt.y==0 && turn.z==0,$"nose at {tilt.x} on a path 26.6 degrees down");
            }
            // NASA's CH-46 on soil, 33 ft/s forward and 25 ft/s down, ran on for 8 ft.
            {
                float grip=Laws.HullGrip(Laws.Field), feet=Laws.SkidDistance(Laws.Skid(33*.3048f,25*.3048f,grip),grip)/.3048f;
                Require(feet>5.5f && feet<10.5f,$"a hull like NASA's ran on for {feet} ft");
            }
            // A crushed hull reaches its bed without a jump and stays there.
            foreach (float angle in new[]{2f,35f,120f})
            foreach (float sink in new[]{0f,4f,15f})
            {
                float last=1;
                bool resting=false;
                for (float t=0;t<4;t+=1f/240)
                {
                    float now=Laws.Topple(angle,1.2f,1.7f,1,sink,t,out resting);
                    Require(now>=0 && now<=1.0001f && Mathf.Abs(now-last)*angle<8,$"hull jumped {(now-last)*angle} degrees");
                    last=now;
                }
                Require(resting && last==0,$"hull still rocking after a fall at {sink} m/s");
            }
        }

        // A diving hull ends its fall when its nose touches, and a level one when its gear does.
        static void FirstTouch()
        {
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            foreach (float pitch in new[]{0f,-60f})
            {
                var game=Open(Vale.Load(District.RedSalt),army);
                var pilot=game.StageCheck(1,Role.Apache,game.Map.Size.Center).Leader;
                var flight=pilot.Flight;
                float floor=game.Map.PhysicalHeight(pilot.Position);
                flight.SetLevel(floor+20,floor);
                pilot.Fall(game.Ticks,new HitSource(null,BattleCause.Fuel));
                float reach=0, above=0;
                for (int i=0;i<200 && pilot.Mobile;i++)
                {
                    flight.Tilt.x=pitch;
                    flight.Turn=default;
                    above=flight.Height;
                    game.Tick();
                    reach=Laws.Overhang(pilot.Team.Vehicle,flight.Tilt);
                }
                float step=-flight.VerticalSpeed*Skirmish.Step;
                Require(!pilot.Mobile && above>=reach-.1f && above<=reach+step+.2f,
                    $"{army} at {pitch} degrees came down with its middle {above} m up, its lowest point {reach} m below that");
                if (pitch<0) Require(reach>3,$"{army} nose only {reach} m below the middle");
            }
        }

        static void UphillFlight()
        {
            var layout=CheckTerrain.Open(District.RedSalt);
            for (int i=0;i<layout.levels.Length;i++) layout.levels[i]=checked((short)(2*(i%(layout.Size.Width+1)))); // cm per metre
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,teamCount:2));
            var at=game.Map.Size.Center-Vector2.right*350;
            var pilot=game.StageCheck(1,Role.Apache,at).Leader;
            pilot.Facing=Vector2.right;
            var goal=at+Vector2.right*700;
            // Up to its speed, and later down from it.
            float way=1.3f*Laws.BrakeDistance(pilot.Team.Vehicle.Speed,0,Laws.FlightRamp(pilot.Team.Vehicle.Airframe.PitchRate),Laws.NormalAcceleration);
            Require(pilot.Accept(game.Map,goal,pilot.LastOrder+1),"uphill order refused");
            bool cruising=false;
            for (int i=0;i<60*Production.TicksPerSecond && pilot.Position!=goal;i++)
            {
                float before=pilot.Flight.VerticalSpeed;
                game.Tick();
                Require(Mathf.Abs(pilot.Flight.VerticalSpeed-before)<=Laws.NormalAcceleration*Skirmish.Step+.001f,
                    "climb rate jumped");
                if (pilot.Position.x-at.x<way || goal.x-pilot.Position.x<way) continue;
                cruising=true;
                Require(pilot.Velocity.x>=pilot.Team.Vehicle.Speed-Laws.NormalAcceleration*Skirmish.Step &&
                    pilot.Flight.Height>=Laws.LowHeight,"lost cruise or clearance on a gentle slope");
            }
            Require(cruising && pilot.Position==goal && pilot.Mobile,"did not finish the uphill flight");
        }

        static void SharedApproach()
        {
            var game=Open(Vale.Load(District.RedSalt));
            var at=new Vector2(400,320);
            var second=game.StageCheck(1,Role.BlackHawk,at+Vector2.right*100).Leader;
            var first=game.StageCheck(1,Role.BlackHawk,at-Vector2.right*100).Leader;
            float gap=Skirmish.Aviation.RotorRoom(first.Team.Vehicle)+Skirmish.Aviation.RotorRoom(second.Team.Vehicle);
            void FlyFor(int seconds)
            {
                game.AdvanceTicks(seconds*Production.TicksPerSecond,()=>
                    Require(Vector2.Distance(first.Position,second.Position)>=gap,"overlapping rotor envelopes"));
            }
            Require(game.Move(game.Groups[first.Team.Id],at),"first arrival refused");
            FlyFor(1);
            Require(game.Move(game.Groups[second.Team.Id],at),"second arrival refused");
            FlyFor(30);
            Require(first.Airborne && second.Airborne && first.Position==at && second.Goal==at &&
                second.Velocity==default,"the later flight took the hover or lost its order");
            Require(game.Move(game.Groups[first.Team.Id],at+Vector2.up*100),"departure refused");
            FlyFor(30);
            Require(second.Position==at && second.Velocity==default,"waiting flight did not take the released hover");
        }

        static void Recovery()
        {
            var flat=Vale.Load(District.RedSalt);
            var at=new Vector2(400,320);
            void Pad(Skirmish game,Vector2 point) =>
                game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=point,End=point });
            void Land(Skirmish game,Person pilot,Vector2 goal)
            {
                int until=game.Ticks+60*Production.TicksPerSecond;
                while (pilot.Airborne && game.Ticks<until) game.Tick();
                Require(pilot.Mobile && !pilot.Airborne && pilot.Position==goal && pilot.Flight.Fuel>0,
                    $"{pilot.Team.Vehicle.Model} failed recovery at {goal}, got {pilot.Position} to {pilot.Goal} h {pilot.Flight.Height}");
            }
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            foreach (var role in new[]{Role.Apache,Role.BlackHawk})
            {
                var game=Open(flat,army);
                Pad(game,at);
                var pilot=game.StageCheck(1,role,at+Vector2.up*120).Leader;
                var craft=pilot.Team.Vehicle.Airframe;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                pilot.Flight.Fuel=Laws.ReturnFuel(craft,0);
                Land(game,pilot,at);
            }

            var field=Open(flat);
            var alternate=at+Vector2.up*120;
            var further=at+Vector2.up*240;
            Pad(field,at);
            Pad(field,alternate);
            Pad(field,further);
            Require(field.Helicopters.LandingError(field.Company,field.Company.Sites[^1].Position,Landing.PadWidth,pad:field.Company.Sites[^1])==null,"diversion pad blocked");
            field.StageCheck(1,Role.Hauler,at);
            var empty=field.StageCheck(1,Role.Apache,at).Leader;
            empty.Flight.SetLevel(Laws.LowHeight,0);
            empty.Ammo=0;
            foreach (ref var station in empty.Stations.AsSpan()) station.Ammo=0;
            field.Tick();
            Require(empty.Goal==alternate && empty.OutOfFlightAmmo,"empty aircraft did not divert from an occupied pad");
            Require(field.Move(field.Groups[empty.Team.Id],further),"clear diversion refused");
            Land(field,empty,further);

            var reserve=Open(flat);
            Pad(reserve,at);
            reserve.StageCheck(1,Role.Hauler,at);
            var low=reserve.StageCheck(1,Role.BlackHawk,at).Leader;
            low.Flight.SetLevel(Laws.LowHeight,0);
            low.Flight.Fuel=Laws.ReturnFuel(low.Team.Vehicle.Airframe,0);
            reserve.Tick();
            Require(low.Goal!=at && reserve.Helicopters.LandingError(low.Team.Company,low.Goal,low.Team.Vehicle.Airframe.Length,low.Team)==null,
                "no safe alternative to a blocked pad at reserve");
            Land(reserve,low,low.Goal);
        }

        // Known ground is asked before take-off. What turns up on the way moves the drop to a free spot close by.
        static void RopeRoom()
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            var over=at+Vector2.right*150;
            (Skirmish,Section,Group,Section,List<Group>) Loaded()
            {
                var game=Open(layout);
                var (carrier,unit)=game.Stage(1,Role.BlackHawk,at);
                var squad=game.StageCheck(1,Role.Line,at+Vector2.right*16);
                Require(game.Board(game.Groups[squad.Id],unit)==null &&
                    game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)==squad.People.Length,90),"troops did not board");
                return (game,carrier,unit,squad,new List<Group> { game.Groups[squad.Id] });
            }
            bool Down(Skirmish game,Section squad) => game.Wait(()=>squad.Riding==null,30) &&
                Array.TrueForAll(squad.People,p=>p.Mobile && p.Carrier==null);

            var (game,carrier,unit,squad,riders)=Loaded();
            Require(game.RopeStop(unit,over)==over,"open ground was not good enough");
            game.Map.Routes.Block(over,14,Travel.Foot);
            var stop=game.RopeStop(unit,over);
            Require(stop is Vector2 beside && beside!=over && Skirmish.NearPlace(over,beside),$"no spot beside blocked ground: {stop}");
            Require(game.DropOff(unit,riders,over,over+Vector2.right*60,null,false)==null && unit.Destination==stop,
                $"sent to {unit.Destination}, shown {stop}");
            Require(game.Wait(()=>carrier.Leader.HasRopers,90) && carrier.Position==stop && Down(game,squad),
                $"no drop at the spot chosen before take-off: {carrier.Position}, {carrier.Response}");

            (game,carrier,unit,squad,riders)=Loaded();
            Require(game.DropOff(unit,riders,over,over+Vector2.right*60,null,false)==null && unit.Destination==over &&
                game.Wait(()=>(carrier.Position-over).sqrMagnitude<30*30,90),"open drop refused");
            game.Map.Routes.Block(over,14,Travel.Foot);
            Require(game.Wait(()=>carrier.Leader.HasRopers,60) && carrier.Position!=over && Skirmish.NearPlace(over,carrier.Position) && Down(game,squad),
                $"gave up over blocked ground: {carrier.Position}, {carrier.Response}");
            Require(game.Wait(()=>squad.LastOrder==riders[0].Issued,20) && squad.Accepted.Kind==Intent.Move,"squad lost its order when the drop moved");

            // With nothing else to do they run into a ring clear of the rotor, and kneel there looking out.
            (game,carrier,unit,squad,riders)=Loaded();
            Require(game.Move(unit,over) && game.Wait(()=>carrier.Leader.Airborne && carrier.Position==over && carrier.Leader.Velocity==default,60) &&
                game.Unload(unit)==null && Down(game,squad),"no drop on open ground");
            Require(game.Wait(()=>Array.TrueForAll(squad.People,p=>!p.Walking && p.Stance==Stance.Crouch &&
                    (p.Position-over).magnitude>carrier.Vehicle.Airframe.Radius && Vector2.Dot(p.Facing,(p.Position-over).normalized)>.9f),6),
                $"no ring round the aircraft at {carrier.Position-over}, {carrier.Leader.Flight.Height} m up, wash {carrier.Leader.Flight.Wash}, {squad.People[0].QuietAt(game.Ticks)} {squad.OrderedStance}: "+string.Join(", ",Array.ConvertAll(squad.People,p=>$"{p.Position-over} {p.Stance} {p.Duty} {p.Facing}")));

            // Low fuel calls it home with the squad. It brings them there after all.
            (game,carrier,unit,squad,riders)=Loaded();
            var home=new Vector2(400,320);
            Require(game.Helicopters.LandingError(game.Company,home,Landing.PadRadius)==null,"no room for the pad");
            game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=home,End=home });
            game.Company.Sites[^1].Ammo=2000;
            Require(game.DropOff(unit,riders,over,over+Vector2.right*60,null,false)==null && game.Wait(()=>carrier.Leader.Airborne && carrier.Leader.Velocity!=default,60),"no take-off");
            carrier.Leader.Flight.Fuel=Laws.ReturnFuel(carrier.Vehicle.Airframe,0);
            Require(game.Wait(()=>!carrier.Leader.Airborne,90) && squad.Riding==carrier && carrier.PausedFor==OrderPause.Rearming,
                $"interrupted drop: {carrier.Response}, {carrier.PausedFor}");
            Require(game.Wait(()=>carrier.Leader.HasRopers,600) && carrier.Position==over &&
                Array.TrueForAll(squad.Landings,spot=>(spot-over).magnitude>carrier.Vehicle.Airframe.Radius),$"the squad stays under the rotor: {string.Join(" ",Array.ConvertAll(squad.Landings,spot=>spot-over))}, nose {carrier.Leader.Facing}");
            Require(Down(game,squad),
                $"drop-off forgotten after refuelling: {carrier.Position}, {carrier.Response}, {carrier.Leader.Flight.Fuel}");
        }

        // A new course to the side is one banked turn, and it comes to rest on the spot without circling it.
        static void Turns()
        {
            var layout=Vale.Load(District.RedSalt);
            var at=Skirmish.Home(layout,1)+new Vector2(130,70);
            foreach (var role in new[]{Role.Apache,Role.BlackHawk})
            foreach (int degrees in new[]{45,90})
            {
                var game=Open(layout);
                var (team,unit)=game.Stage(1,role,at);
                var pilot=team.Leader;
                Require(game.Move(unit,at+Vector2.right*300) && game.Wait(()=>pilot.Position.x-at.x>110,60),"no flight to turn from");
                var goal=pilot.Position+Person.Rotate(Vector2.right,degrees)*120;
                float slowest=float.MaxValue, passed=float.MaxValue, again=0;
                Require(game.Move(unit,goal) && game.Wait(()=>
                {
                    float left=(pilot.Position-pilot.Goal).magnitude;
                    if (left>40) slowest=Mathf.Min(slowest,pilot.Velocity.magnitude);
                    passed=Mathf.Min(passed,left);
                    if (passed<1) again=Mathf.Max(again,left);
                    return left==0 && pilot.Velocity==default;
                },40),$"{role} never came to rest after a turn of {degrees} degrees");
                Require(slowest>5 && again<3,$"{role} stopped or circled in a turn of {degrees} degrees: {slowest} m/s, {again} m");
            }
        }

        // On his own way home a pilot flies round what his side has reported, waits if the pad itself lies under it, and knows
        // nothing of what nobody has seen. Where the player sends him he goes straight.
        static void WayHome()
        {
            var home=new Vector2(400,320);
            (Skirmish game,Group unit,Section team,Section launcher) Open(Vector2 from,Vector2 post)
            {
                var game=EngineeringChecks.Open(Vale.Load(District.RedSalt));
                game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=home,End=home });
                game.Company.Sites[^1].Ammo=2000;
                var team=game.StageCheck(1,Role.Apache,from);
                var pilot=team.Leader;
                pilot.Flight.SetLevel(game.Map.RotorClearance(from,team.Vehicle.Airframe.Radius),game.Map.PhysicalHeight(from));
                game.Map.Routes.Nearest(post,Travel.Foot,out post,40);
                var launcher=game.StageCheck(-1,Role.AirDefense,post);
                // This is about the way. His rockets at a team 60 m from the pad would leave holes where he has to land.
                launcher.HoldFire=team.HoldFire=true;
                return (game,game.Groups[team.Id],team,launcher);
            }
            void Tell(Skirmish game,Section launcher) => game.Desk(1).Receive(new Sighting(launcher.Leader,game.Ticks,"Check"),game.Ticks);
            // How far off the straight way he flew.
            float Fly(Skirmish game,Section team,Section launcher,int seconds)
            {
                var from=team.Position;
                float aside=0;
                for (int i=0;i<seconds*Production.TicksPerSecond && (team.Leader.Airborne || i<20);i++)
                {
                    if (i%Production.TicksPerSecond==0) Tell(game,launcher);
                    game.Tick();
                    aside=Mathf.Max(aside,Battlefield.DistanceToLine(team.Position,from,home));
                }
                return aside;
            }
            var far=home+Vector2.right*620;
            var between=home+Vector2.right*330;

            var (game,unit,team,launcher)=Open(far,between);
            Tell(game,launcher);
            team.Leader.Flight.Fuel=Laws.ReturnFuel(team.Vehicle.Airframe,0);
            var round=Fly(game,team,launcher,120);
            Require(round>60 && (team.Position-home).sqrMagnitude<1 && !team.Leader.Airborne,
                $"didn't fly round the launcher: {round} m aside, {team.Position}, {team.Response}");

            (game,unit,team,launcher)=Open(far,between);
            team.Leader.Flight.Fuel=Laws.ReturnFuel(team.Vehicle.Airframe,0);
            // Straight on for as long as nobody has seen it. The crew itself does before long.
            int unseen=0;
            for (game.Tick();game.Desk(1).Contacts.Count==0 && team.Position.x>between.x;game.Tick(),unseen++)
                Require(team.Leader.Flight.Way.Count==0 && !team.Leader.Flight.Waits && Battlefield.DistanceToLine(team.Position,far,home)<1,
                    $"a launcher nobody has seen changed the way home: {team.Position}");
            Require(unseen>2*Production.TicksPerSecond && team.Leader.Flight.WayTo==home && team.Position.x<far.x-10,
                $"the launcher was seen before the pilot could choose: {unseen} ticks, {team.Position}");

            (game,unit,team,launcher)=Open(far,between);
            Tell(game,launcher);
            Require(game.Move(unit,home) && game.Wait(()=>team.Leader.Goal==home,10),"no order to the pad");
            Require(Fly(game,team,launcher,120)<3 && (team.Position-home).sqrMagnitude<1,"the player's own order was flown another way");

            (game,unit,team,launcher)=Open(far,home+Vector2.right*60);
            Tell(game,launcher);
            team.Leader.Flight.Fuel=Laws.ReturnFuel(team.Vehicle.Airframe,0);
            Fly(game,team,launcher,60);
            Require(team.Leader.Flight.Waits && !team.Leader.Airborne && (team.Position-far).magnitude<100,
                $"flew to a pad under air defence: {team.Position}, {team.Response}");
            Require(game.Move(unit,home) && game.Wait(()=>(team.Position-home).sqrMagnitude<1 && !team.Leader.Airborne,120),
                $"the player couldn't send him anyway: {team.Position}, {team.Response}");
        }

        static (Skirmish game,Group unit,Person pilot,Vector2 pad) Inbound(float distance,Vale.Prop[] props=null)
        {
            var pad=new Vector2(400,320);
            var from=pad+Vector2.right*distance;
            var game=Open(Vale.Load(District.RedSalt),props:props);
            game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=pad,End=pad });
            game.Company.Sites[^1].Ammo=2000;
            var team=game.StageCheck(1,Role.Apache,from);
            team.Leader.Flight.SetLevel(game.Map.RotorClearance(from,team.Vehicle.Airframe.Radius),game.Map.PhysicalHeight(from));
            Require(game.Move(game.Groups[team.Id],pad) && game.Wait(()=>team.Leader.Goal==pad,10),"no order to the pad");
            return (game,game.Groups[team.Id],team.Leader,pad);
        }

        // It sinks while it still flies in, never touches anything on the way, and only the last hover height is straight down.
        static void ComesDownOnTheWay()
        {
            var (game,_,pilot,pad)=Inbound(200);
            float radius=pilot.Team.Vehicle.Airframe.Radius, room=float.PositiveInfinity;
            Require(game.Wait(()=>
            {
                if (pilot.Velocity.magnitude>1) room=Mathf.Min(room,pilot.Flight.Level-game.Map.RotorClearance(pilot.Position,radius)+Laws.LowHeight);
                return (pilot.Position-pad).magnitude<1;
            },60),"did not reach the pad");
            Require(pilot.Airborne && pilot.Flight.Height<.5f*(Laws.LowHeight+Laws.HoverHeight) && room>.5f*Laws.HoverHeight,
                $"came in {pilot.Flight.Height:F1} m high, {room:F1} m above what lay below");
            Require(game.Wait(()=>!pilot.Airborne,10) && pilot.Mobile && pilot.Position==pad,"did not touch down on the pad");
        }

        // A burst lands several hits. The one that calls for it sends him home, also when he is breaking off already.
        static void HitWhileBreaking()
        {
            var (game,unit,pilot,pad)=Inbound(200);
            var away=pad+Vector2.right*350;
            Require(game.Move(unit,away) && game.Wait(()=>pilot.Goal==away && Vector2.Dot(pilot.Facing,Vector2.right)>.9f,20),"no order away from the pad");
            pilot.Injuries=1;
            game.Tick();
            Require(pilot.Flight.BreakUntil>game.Ticks && pilot.Goal==away,"a first hit did not make him break off, or sent him home");
            pilot.Injuries=pilot.Team.Durability/2;
            game.Tick();
            Require(pilot.Flight.Home && pilot.Goal==pad,"hit badly while breaking off, he went on");
        }

        // Ordered to attack a squad he comes in fast again and again, never over them and never standing, lets rifles be rifles,
        // and flies off at once when he is sent elsewhere.
        static void AttackRuns()
        {
            var game=Open(Vale.Load(District.RedSalt));
            var at=game.Map.Size.Center;
            var (team,unit)=game.Stage(1,Role.Apache,at-Vector2.right*300);
            var pilot=team.Leader;
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            pilot.Facing=Vector2.right;
            // Nobody falls, so that only the flying counts.
            var foe=game.StageCheck(-1,Role.Line,at);
            foe.HoldFire=team.HoldFire=true;
            void Tell() => game.Desk(1).Receive(new Sighting(foe.Leader,game.Ticks,"Check"),game.Ticks);
            Tell();
            Require(game.Move(unit,at) && game.Wait(()=>pilot.Goal==at,10),"no order to move");
            Require(!pilot.Flight.Running,"attacked with his fire held");
            team.HoldFire=false;
            int runs=0, still=0;
            bool near=false;
            float over=float.PositiveInfinity;
            for (int i=0;i<70*Production.TicksPerSecond;i++)
            {
                if (i%10==0) Tell();
                foreach (ref var station in pilot.Stations.AsSpan()) station.Ready=int.MaxValue;
                pilot.NextRound=int.MaxValue;
                if (i==30*Production.TicksPerSecond) pilot.TakeCover(game.Ticks,foe.Leader,Vector2.right,pilot.Deadly(Weapon.Rifle));
                game.Tick();
                Require(pilot.Flight.BreakUntil<=game.Ticks,"a rifle round past him ended the attack");
                float away=(pilot.Position-foe.Leader.Position).magnitude;
                over=Mathf.Min(over,away);
                if (away<130 && !near) runs++;
                near=away<130 || near && away<180;
                if (i>10*Production.TicksPerSecond && pilot.Velocity.magnitude<Laws.LowSpeed) still++;
            }
            Require(runs>=3 && still==0 && over>.5f*team.Vehicle.Airframe.Length,$"{runs} runs, {still} ticks slow, {over:0} m from them at the nearest");
            var home=at-Vector2.right*450;
            Require(game.Move(unit,home) && game.Wait(()=>pilot.Goal==home,10),"no order away");
            game.Tick();
            Require(!pilot.Flight.Running && game.Wait(()=>pilot.Position==home,60),"went on with the attack after he was sent away");
        }

        // Ordered to attack a tank he fires his missile in flight, from beyond its roof gun, turns off at once, and comes back
        // until it is destroyed, also when nobody has it in sight while he comes round.
        static void MissilesInRuns()
        {
            var game=Open(Vale.Load(District.RedSalt));
            var at=game.Map.Size.Center;
            var (team,unit)=game.Stage(1,Role.Apache,at-Vector2.right*400);
            var pilot=team.Leader;
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            pilot.Facing=Vector2.right;
            var tank=game.StageCheck(-1,Role.Tank,at);
            tank.HoldFire=true;
            var mark=new Sighting(tank.Leader,game.Ticks,"Check");
            game.Desk(1).Receive(mark,game.Ticks);
            Require(game.Move(unit,at-Vector2.right*250) && game.Wait(()=>pilot.Goal!=pilot.Position,10),"no order to move");
            team.DirectFire(game.Ticks,mark,advance:true);
            int Left() => pilot.Stations[0].Ammo+pilot.Stations[1].Ammo;
            int left=Left(), launched=0;
            for (int i=0;i<90*Production.TicksPerSecond && tank.Leader.Mobile;i++)
            {
                game.Tick();
                if (Left()==left) continue;
                left=Left();
                launched++;
                float away=(pilot.Position-tank.Leader.Position).magnitude;
                Require(pilot.Velocity.magnitude>Laws.LowSpeed && away>mark.SkyReach,$"launched at {pilot.Velocity.magnitude:0} m/s, {away:0} m away");
                Require(game.Wait(()=>pilot.Flight.RunOut!=default,1),"flew on towards the tank after the launch");
            }
            Require(!tank.Leader.Mobile,$"the tank stands after {launched} missiles");
        }

        // A missile on its way breaks a landing off, and it is flown again afterwards. Just above the ground he sets down.
        static void BreaksOffLanding()
        {
            var (game,_,pilot,pad)=Inbound(200);
            var flight=pilot.Flight;
            var ground=game.Map.PhysicalHeight(pad);
            void Launch() => game.Helicopters.BreakAway(pilot,new Shot((pad+Vector2.up*250).World(ground+1.5f),
                pilot.Position.World(flight.Level),-1,game.Ticks,false,true,Weapon.Launcher,Strike.Ground));
            Require(game.Wait(()=>(pilot.Position-pad).magnitude<60,60),"did not come in");
            Launch();
            int until=flight.BreakUntil;
            Require(until>game.Ticks && pilot.Goal==pad,"no break, or the landing was forgotten");
            // He flies on across the missile's way at speed instead of slowing down for the pad.
            while (game.Ticks<until) game.Tick();
            float aside=(pilot.Position-pad).magnitude;
            Require(aside>pilot.Team.Vehicle.Airframe.Length && pilot.Airborne,$"broke only {aside:F1} m away from the pad");
            Require(game.Wait(()=>!pilot.Airborne && pilot.Position==pad,40) && pilot.Mobile,"did not come round again");

            (game,_,pilot,pad)=Inbound(200);
            flight=pilot.Flight;
            Require(game.Wait(()=>pilot.Position==pad && flight.Height<1,60) && pilot.Airborne,"did not come down");
            Launch();
            Require(flight.BreakUntil<=game.Ticks && game.Wait(()=>!pilot.Airborne,3),"broke away a metre above the pad");

            // With a house in reach that hides him, he is behind it when the missile arrives, and never touches it.
            (game,_,pilot,pad)=Inbound(320,new[] { new Vale.Prop { model="PostOffice",x=484,z=336,yaw=0,radius=4,size=1 } });
            // He comes low, as he does where air defence is known. From normal height nobody is behind a house in time.
            pilot.Team.StayLow=true;
            flight=pilot.Flight;
            var muzzle=(new Vector2(484,320)+Vector2.up*150).World(ground+1.5f);
            Shot Missile() => new(muzzle,pilot.Position.World(flight.Level),-1,game.Ticks,false,true,Weapon.Launcher,Strike.Ground,missileTicksAt150:LauncherSpec.Javelin.TicksAt150);
            // So near that he can be at the house by the time it arrives, at whatever speed he comes.
            Require(game.Wait(()=>pilot.Velocity.x<-10 && pilot.Position.x-484<=-pilot.Velocity.x*(Missile().LandingTick-game.Ticks)*Skirmish.Step,60),"did not come in past the house");
            game.Helicopters.BreakAway(pilot,Missile());
            float radius=pilot.Team.Vehicle.Airframe.Radius, room=float.PositiveInfinity;
            for (until=flight.BreakUntil;game.Ticks<until;game.Tick())
                room=Mathf.Min(room,flight.Level-game.Map.RotorClearance(pilot.Position,radius)+Laws.LowHeight);
            Require(!game.Map.ClearViewAt(pilot.Position,flight.Level+pilot.Team.Stats.Eye,muzzle.Ground(),muzzle.y) && room>.5f*Laws.HoverHeight,
                $"not behind the house when the missile came: {pilot.Position}, {flight.Height:F1} m high, {room:F1} m above what lay below");
        }

        // Hold in the air means land right here. Where it can't, a landing cut short by low fuel is made good afterwards.
        static void LandingWaits()
        {
            var home=new Vector2(400,320);
            var post=home+Vector2.up*200;
            Skirmish Field()
            {
                var game=Open(Vale.Load(District.RedSalt));
                game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=home,End=home });
                game.Company.Sites[^1].Ammo=2000;
                return game;
            }
            var game=Field();
            var (team,group)=game.Stage(1,Role.Apache,post);
            var pilot=team.Leader;
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            pilot.Ammo=0;
            foreach (ref var station in pilot.Stations.AsSpan()) station.Ammo=0;
            game.AdvanceTicks(5);
            Require(pilot.Goal==home,"empty gunship was not called home");
            game.Stop(group);
            Require(game.Wait(()=>!pilot.Airborne,60) && (pilot.Position-post).magnitude<40 && team.Holding,$"Hold did not win: {pilot.Position}, {team.Response}");

            game=Field();
            var truck=game.StageCheck(1,Role.Hauler,post).Leader;
            (team,group)=game.Stage(1,Role.Apache,post);
            pilot=team.Leader;
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            game.Stop(group);
            game.AdvanceSeconds(10);
            Require(pilot.Airborne,"landed on a truck");
            var over=pilot.Goal;
            pilot.Flight.Fuel=Laws.ReturnFuel(team.Vehicle.Airframe,0);
            Require(game.Wait(()=>!pilot.Airborne && pilot.Position==home,90) && team.PausedFor==OrderPause.Rearming,$"did not go home to refuel: {team.Response}");
            truck.Position=home+Vector2.right*80;
            Require(game.Wait(()=>!pilot.Airborne && pilot.Position==over,600) && team.Holding && team.PausedFor==OrderPause.None,
                $"landing order forgotten after refuelling: {pilot.Position}, {team.Response}");
        }

        static void BackToPost()
        {
            var flat=Vale.Load(District.RedSalt);
            var home=new Vector2(400,320);
            var post=home+Vector2.up*200;
            void Pad(Skirmish game) =>
                game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=home,End=home });
            void Until(Skirmish game,Func<bool> done,string fault)
            {
                int until=game.Ticks+120*Production.TicksPerSecond;
                while (!done() && game.Ticks<until) game.Tick();
                Require(done(),fault);
            }
            Person Empty(Skirmish game)
            {
                var pilot=game.StageCheck(1,Role.Apache,post).Leader;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                pilot.Ammo=0;
                foreach (ref var station in pilot.Stations.AsSpan()) station.Ammo=0;
                return pilot;
            }
            bool AtPost(Person pilot) => pilot.Airborne && pilot.Position==post;

            var game=Open(flat);
            Pad(game);
            var gunship=Empty(game);
            Until(game,()=>!gunship.Airborne,"empty gunship did not land");
            Until(game,()=>AtPost(gunship) && !gunship.OutOfFlightAmmo,"rearmed gunship did not go back to its post");

            // An order given on the pad wins.
            game=Open(flat);
            Pad(game);
            gunship=Empty(game);
            Until(game,()=>!gunship.Airborne,"empty gunship did not land");
            var elsewhere=home+Vector2.right*120;
            Require(game.Move(game.Groups[gunship.Team.Id],elsewhere),"order on the pad refused");
            Until(game,()=>gunship.Airborne && gunship.Position==elsewhere,"gunship ignored a new order on the pad");
            game.AdvanceSeconds(20);
            Require(gunship.Goal==elsewhere,"gunship left a new order for its old post");

            // Without a pad it comes down away from the fight and says so. A new pad brings it back into action.
            game=Open(flat);
            gunship=Empty(game);
            Until(game,()=>!gunship.Airborne,"empty gunship hovered without a pad");
            game.AdvanceSeconds(2);
            Require(gunship.Position!=post && game.Groups[gunship.Team.Id].Activity==OrderPause.NoHelipad.Reason(),
                $"grounded gunship says {game.Groups[gunship.Team.Id].Activity}");
            Pad(game);
            Until(game,()=>AtPost(gunship) && !gunship.OutOfFlightAmmo,"new pad did not bring the gunship back");

            // Reported air defence over the post keeps it on the pad until the report is gone.
            game=Open(flat);
            Pad(game);
            gunship=Empty(game);
            var desk=game.Desk(1);
            var report=new Sighting(9001,game.Ticks,"Scout",post+Vector2.right*60,Vector2.left,Role.AirDefense);
            void Report() => desk.Receive(new Sighting(9001,game.Ticks,"Scout",report.Position,Vector2.left,Role.AirDefense),game.Ticks);
            Until(game,()=>!gunship.Airborne,"empty gunship did not land");
            // More than it takes on, so stores are not what it waits for.
            game.Company.Sites[^1].Ammo=2000;
            for (int i=0;i<60;i++) { Report(); game.AdvanceSeconds(1); }
            Require(!gunship.Airborne && !gunship.OutOfFlightAmmo &&
                game.Groups[gunship.Team.Id].Activity==OrderPause.AirDefence.Reason(),
                $"gunship under reported air defence says {game.Groups[gunship.Team.Id].Activity}");
            desk.Contacts.Remove(report.Key);
            Until(game,()=>AtPost(gunship),"gunship stayed after the report was gone");
        }

        static void FieldLanding()
        {
            var game=Open(Vale.Load(District.RedSalt));
            var at=game.Company.Yard+new Vector2(130,70);
            var (team,group)=game.Stage(1,Role.Apache,at);
            var pilot=team.Leader;
            var destination=at+Vector2.right*60;
            var truck=game.StageCheck(1,Role.Hauler,destination).Leader;
            var sound=new List<(Vector3 point,float hz,float db)>();
            game.Helicopters.Audible(1,sound);
            Require(sound.Count==0,"parked aircraft audible");
            Require(game.Move(group,destination),"flight order over an occupied site");
            game.AdvanceSeconds(30);
            Require(pilot.Airborne && pilot.Position==destination,"failed to settle in a hover");
            game.Viewer=-1;
            var before=game.LanFingerprint();
            game.Helicopters.Audible(1,sound);
            Require(sound.Count==1 && sound[0].hz==Laws.AH64E.BeatHz && sound[0].point.y>pilot.Flight.Level &&
                game.LanFingerprint()==before,"listening changed the battle or missed the rotor");
            var listeners=game.Teams(-1).FindAll(s=>!s.Isolated);
            foreach (var listener in listeners) listener.Isolated=true;
            game.Helicopters.Audible(1,sound);
            Require(sound.Count==0,"rotor audible without a listener");
            foreach (var listener in listeners) listener.Isolated=false;
            game.Viewer=1;
            game.Stop(group);
            game.AdvanceSeconds(15);
            Require(pilot.Airborne && pilot.Duty==Duty.Holding,"landed on a truck");
            truck.Position=at;
            game.AdvanceSeconds(15);
            Require(!pilot.Airborne && pilot.Mobile && pilot.Position==destination,"failed to land after the truck cleared");
        }

        static void AirDefense(Faction army)
        {
            var game=Open(Vale.Load(District.RedSalt),army);
            var at=game.Map.Size.Center;
            var (team,group)=game.Stage(1,Role.AirDefense,at);
            var gunner=team.People[0];
            var escort=team.People[1];
            // Every man with a loaded weapon looks up, but only the launcher makes a team that guards the sky.
            Require(new Sighting(gunner,game.Ticks,"Scout").Stats.GuardsAirspace && escort.Member.CanTrackAircraft &&
                !Profile.Roster[(int)Role.Line].GuardsAirspace,
                $"{army} air warning did not distinguish the launcher from a rifle");
            gunner.Facing=escort.Facing=Vector2.right;
            var lift=game.StageCheck(-1,Role.BlackHawk,at+Vector2.right*85);
            var pilot=lift.Leader;
            lift.HoldFire=true;
            pilot.Facing=Vector2.left;
            Require(!gunner.LauncherFor(null,airborne:false) && gunner.DirectWeapon(null) && !gunner.CanFireAt(pilot) &&
                escort.DirectWeapon(null),$"{army} launcher accepted ground target or lost rifle escort");
            game.AdvanceTicks(Production.TicksPerSecond*4);
            Require(gunner.FullLoad,$"{army} fired on parked helicopter");
            Require(game.SetPosture(group,Stance.Prone),$"{army} refused to lie down");
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            // Compare both soldiers from the same clear spot between their recognition distances.
            var post=pilot.Position-Vector2.right*((Laws.Eye.Clear+InfantryKit.Guided.Clear)*.5f*Laws.VehicleScale*Laws.SkyShare);
            Require(new Look(gunner,game.Ticks,post).Sees(game.Map,pilot,false) &&
                !new Look(escort,game.Ticks,post).Sees(game.Map,pilot,false),$"{army} issued the wrong sight");
            Require(gunner.CanFireAt(pilot) && escort.CanFireAt(pilot),
                $"{army} a missile or a rifle could not be raised at a helicopter in the air");
            game.AdvanceTicks(Production.TicksPerSecond*8);
            Require(gunner.Stance==Stance.Prone && gunner.FullLoad && !gunner.CanShoot && escort.WeaponAvailable,
                $"{army} could not keep the launcher down and the escort armed");
            Require(game.SetPosture(group,Stance.Crouch),$"{army} refused to kneel");
            Require(game.Wait(()=>!gunner.FullLoad,20) && gunner.BlastAmmo==1 && gunner.GunSlope>0 &&
                game.AllShots[^1].Weapon==Weapon.Launcher,
                $"{army} failed to launch, target {gunner.Target?.Team.Role}, height {pilot.Flight.Height}, range {gunner.Range}");
            team.HoldFire=true;
            var goal=pilot.Goal;
            game.Tick();
            Require(pilot.Flight.BreakUntil>game.Ticks && pilot.Goal==goal && pilot.Flight.BreakPoint!=goal,
                $"{army} witnessed launch did not prompt a bank or lost the pilot's order");
            gunner.BlastAmmo=0;
            team.Reserve=team.Capacity;
            var spent=new[]{new PersonReport(gunner,game.Ticks),new PersonReport(escort,game.Ticks)};
            Require(game.FriendlyMotion(group,0,1).EmptyTube && !new Motion(gunner,1,game.Ticks,forView:true).EmptyTube,
                $"{army} empty tube must only be shown to its own side");
            var truck=game.StageCheck(1,Role.Hauler,at+Vector2.up*7);
            int cost=team.Stats.RoundCost;
            truck.Reserve=cost-1;
            game.AdvanceTicks(Production.TicksPerSecond);
            Require(gunner.BlastAmmo==0 && truck.Reserve==cost-1,$"{army} short delivery or rifle stores became a missile");
            truck.Reserve=2*cost;
            Require(game.Wait(()=>gunner.BlastAmmo!=0,1) && gunner.BlastAmmo==1 && truck.Reserve==cost,
                $"{army} incorrect charge for one missile");
            game.AdvanceTicks(Production.TicksPerSecond);
            Require(gunner.FullLoad && !game.FriendlyMotion(group,0,1).EmptyTube && truck.Reserve==0 && group.AmmoIn(spent)==(0,2) &&
                group.AmmoIn(new[]{new PersonReport(gunner,game.Ticks)})==(2,2),$"{army} wrong missile report after delivery");
            gunner.Wound(true,game.Ticks);
            var lost=new[]{new PersonReport(gunner,game.Ticks),new PersonReport(escort,game.Ticks)};
            Require(group.AmmoIn(lost)==(-1,0) && team.NextPiece()==null && escort.WeaponAvailable &&
                !escort.Member.AirLauncher,$"{army} treated the rifleman as a replacement launcher");
        }

        // One burst for every missile the crew sees leave, none for one that nobody saw, none out of an empty dispenser, and a
        // full one again from the stores of a pad.
        static void Flares(Faction army)
        {
            int Thrown(bool seen,int spent)
            {
                var game=Open(Vale.Load(District.RedSalt),army);
                var at=game.Map.Size.Center;
                var (team,_)=game.Stage(1,Role.AirDefense,at);
                var gunner=team.People[0];
                gunner.Facing=Vector2.right;
                var lift=game.StageCheck(-1,Role.BlackHawk,at+Vector2.right*85);
                var pilot=lift.Leader;
                lift.HoldFire=true;
                pilot.Facing=seen ? Vector2.left : Vector2.right;
                pilot.Crew.FlaresSpent=spent;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                Require(game.Wait(()=>gunner.BlastAmmo==1,20),$"{army} missile team did not fire");
                game.AdvanceTicks(Production.TicksPerSecond);
                if (spent==0) Require(game.Helicopters.Burning.Count==pilot.Crew.FlaresSpent,$"{army} flares thrown and flares drawn differ");
                int thrown=pilot.Crew.FlaresSpent-spent, stores=100;
                if (thrown>0)
                {
                    pilot.ReloadVehicle(ref stores,stores);
                    Require(pilot.Crew.FlaresSpent==0 && stores<100,$"{army} flares were not refilled from the stores");
                }
                return thrown;
            }
            Require(Thrown(true,0)==1 && Thrown(false,0)==0 && Thrown(true,VehicleCrew.FlareLoad)==0,
                $"{army} flares: seen {Thrown(true,0)}, unseen {Thrown(false,0)}, empty {Thrown(true,VehicleCrew.FlareLoad)}");
        }

        // A missile that goes for a flare turns there from where it is. From one tick to the next it never leaves its own path,
        // nor makes a corner, and it misses the aircraft.
        static void TurnsToFlare(Faction army)
        {
            int fooled=0;
            for (int start=0;start<12;start++)
            {
                var game=Open(Vale.Load(District.RedSalt),army);
                var at=game.Map.Size.Center;
                var (team,_)=game.Stage(1,Role.AirDefense,at);
                var gunner=team.People[0];
                gunner.Facing=Vector2.right;
                var lift=game.StageCheck(-1,Role.BlackHawk,at+new Vector2(100+13*start,-90));
                var pilot=lift.Leader;
                // Somebody on the ground sees the launch and calls it.
                game.StageCheck(-1,Role.Line,at+new Vector2(45,-30)).HoldFire=lift.HoldFire=true;
                pilot.Facing=Vector2.left;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                Require(game.Move(game.Desk(-1).Units[lift.Id],at+new Vector2(100+13*start,200)),$"{army} transport did not set off");
                team.HoldFire=true;
                Require(game.Wait(()=>pilot.Velocity.magnitude>.8f*lift.Vehicle.Speed,20),$"{army} transport did not reach its speed");
                team.HoldFire=false;
                Require(game.Wait(()=>gunner.BlastAmmo==1,20),$"{army} missile team did not fire");
                Shot last=default;
                bool first=true;
                float jump=0,corner=0;
                // Where it is drawn, tick by tick.
                var path=new List<Vector3>();
                while (game.AllShots.FindLast(s=>s.Launcher?.Air==true) is { } shot && game.Ticks<shot.LandingTick)
                {
                    int age=game.Ticks-shot.Tick;
                    Vector3 Where(in Shot s,int then) => ShotPath.At(s.Muzzle,s.Impact,s.Bend,s.Fraction(then));
                    if (!first && age>1) jump=Mathf.Max(jump,(Where(shot,age-1)-Where(last,age-1)).magnitude);
                    if (shot.LandingTick>game.Ticks+1) path.Add(Where(shot,age+1));
                    if (path.Count>2) corner=Mathf.Max(corner,Vector3.Angle(path[^1]-path[^2],path[^2]-path[^3]));
                    (last,first)=(shot,false);
                    game.Tick();
                }
                game.AdvanceTicks(2);
                // The faster he crosses in front of it, the sharper it has to come round. At 40 m/s one of 48 needs 9.1 degrees.
                Require(jump<2 && corner<10,$"{army} missile {start} jumps {jump:0.0} m and turns {corner:0} degrees in a tick");
                if (last.Strike!=Strike.Armor && pilot.Crew.FlaresSpent>0) ++fooled;
            }
            Require(fooled>0,$"{army} no flare drew a missile away in twelve launches");
        }

        // On the march he stops for an aircraft that flies past, farther off than he makes out a vehicle, fires and then goes on.
        static void AirDefenseMarch(Faction army)
        {
            var game=Open(Vale.Load(District.RedSalt),army);
            var at=game.Map.Size.Center;
            var (team,group)=game.Stage(1,Role.AirDefense,at);
            var gunner=team.People[0];
            float gap=1.1f*InfantryKit.Guided.Clear*Laws.VehicleScale;
            var lift=game.StageCheck(-1,Role.BlackHawk,at+new Vector2(gap,-60));
            var pilot=lift.Leader;
            lift.HoldFire=true;
            var goal=at+Vector2.left*40;
            Require(game.Move(group,goal) && game.Wait(()=>gunner.Walking && gunner.Velocity.magnitude>.5f,10),$"{army} missile team did not set off");
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            Require(new Look(gunner,game.Ticks,true).Sees(game.Map,pilot,false) && gap<gunner.ATWeapon.Range,$"{army} no clear view for the march");
            Require(game.Move(game.Desk(-1).Units[lift.Id],at+new Vector2(gap,60)),$"{army} transport did not set off");
            Require(game.Wait(()=>gunner.BlastAmmo==1,20) && (gunner.Position-goal).magnitude>15,
                $"{army} missile man walked on past a helicopter, {(gunner.Position-goal).magnitude:0} m to go, target {gunner.Target?.Team.Role}, {pilot.Velocity.magnitude:0} m/s at {(pilot.Position-gunner.Position).magnitude:0} m");
            team.HoldFire=true;
            Require(game.Wait(()=>(team.Position-goal).magnitude<10,90),$"{army} missile team did not go on after its shot");
        }

        // Several tonnes that fall on a garden wall break what a tank would break, and leave a wall beside them alone.
        static void FallOnWall(Faction army)
        {
            var vale=Vale.Load(District.Foundry);
            var wall=Array.Find(vale.props,p=>p.variety=="CourtWall");
            var (middle,half)=Battlefield.Run(wall);
            // A second one, out of reach.
            var other=wall;
            other.x+=40;
            var game=Open(vale,army,new[]{wall,other});
            var team=game.StageCheck(1,Role.Apache,middle);
            var pilot=team.Leader;
            pilot.Position=pilot.Previous=middle;
            pilot.Facing=half.normalized;
            float ground=game.Map.Natural(middle);
            pilot.Flight.SetLevel(ground+Laws.LowHeight,ground);
            pilot.Wound(false,game.Ticks,team.Durability,source:new HitSource(null,BattleCause.Gunfire));
            game.Wait(()=>!pilot.Mobile,5);
            var broken=game.Map.Cleared.FindAll(c=>c.flat);
            Require(!pilot.Mobile && broken.Count==1 && broken[0].prop.Point==wall.Point,
                $"{army} aircraft fell on a garden wall and broke {broken.Count} of 2");
        }

        // Whoever stops an aircraft is named when it hits the ground, however it was stopped.
        static void LossCauses(Faction army)
        {
            foreach (var way in new[]{"hull","crew","engine","fuel","high","ground"})
            {
                var game=Open(Vale.Load(District.RedSalt),army);
                var at=game.Map.Size.Center;
                var team=game.StageCheck(1,Role.Apache,at);
                var pilot=team.Leader;
                var gunner=game.StageCheck(-1,Role.IFV,at+Vector2.right*300).Leader;
                gunner.Team.HoldFire=team.HoldFire=true;
                pilot.Flight.SetLevel(way=="high" ? 4*Laws.LowHeight : Laws.LowHeight,0);
                var shot=new HitSource(gunner,BattleCause.Gunfire);
                int half=(team.Durability+1)/2;
                switch (way)
                {
                    case "hull": pilot.Wound(false,game.Ticks,team.Durability,source:shot); break;
                    case "crew": for (int i=0;i<team.CrewSize;i++) pilot.WoundCrew(i,game.Ticks,shot); break;
                    case "engine": pilot.Wound(false,game.Ticks,half,source:shot); break;
                    case "fuel" or "high": pilot.Flight.Fuel=0; break;
                    case "ground": pilot.Flight.SetLevel(.01f,0); pilot.Flight.VerticalSpeed=-2; break;
                }
                bool stopped=way is "hull" or "crew", glides=way=="engine" && (pilot.Engines==0 || pilot.Limps);
                Require(pilot.Flight.Falling==stopped && pilot.Flight.Rotor>0==glides,$"{army} {way} hit, falling {pilot.Flight.Falling}");
                game.Wait(()=>!pilot.Mobile,20);
                Require(way!="engine" || glides || team.Response=="Returning, engine out",
                    $"{army} turned back without saying why: {team.Response}");
                // With an engine left it flies on or comes down in one piece over open ground, never lost for touching it.
                if (way=="engine" && pilot.Engines>0)
                    Require(pilot.Mobile && (pilot.Airborne || !pilot.Flight.Unpowered && pilot.Injuries>=half && team.Response is "Down, engine out" or "Returning, engine out"),
                        $"{army} on one engine over open ground: {pilot.Injuries} of {team.Durability}, {pilot.Flight.Height} m, {team.Response}");
                if (way=="engine" && pilot.Mobile && pilot.Engines>0) continue;
                // The turning blades let it down from a low hover, hard but in one piece. From four times as high they don't.
                if (way=="fuel")
                {
                    Require(pilot.Mobile && !pilot.Airborne && !pilot.Flight.Unpowered && pilot.Injuries>0 && team.Response=="Down, out of fuel",
                        $"{army} out of fuel over open ground: {pilot.Injuries} of {team.Durability}, {pilot.Flight.Height} m, {team.Response}");
                    continue;
                }
                // Half shot through, the touchdown can finish it, leave it standing or hurt the whole crew, who then give up a standing hull.
                if (glides && pilot.Health==Condition.Unable)
                {
                    Require(!pilot.Airborne && pilot.Injuries>half && pilot.Injuries<team.Durability && !pilot.Flight.Unpowered,
                        $"{army} hull given up after a glide: {pilot.Injuries} of {team.Durability}, {team.Response}, {pilot.Flight.Height:F2} m up, rotor {pilot.Flight.Rotor}, falling {pilot.Flight.Falling}");
                    continue;
                }
                if (glides && pilot.Mobile)
                {
                    Require(!pilot.Airborne && !pilot.Flight.Unpowered && pilot.Injuries>half && team.Response=="Down, engine out",
                        $"{army} engine out over open ground: {pilot.Injuries} of {team.Durability}, {pilot.Flight.Height} m, {team.Response}");
                    continue;
                }
                BattleEvent? end=null;
                foreach (var e in game.BattleEvents)
                    if (e.Kind==BattleOutcome.VehicleDestroyed && e.Victim.Key==pilot.Key) end=e;
                var cause=way switch { "high"=>BattleCause.Fuel, "ground"=>BattleCause.Crash, _=>BattleCause.Gunfire };
                Require(!pilot.Mobile && end is { } loss && loss.Cause==cause &&
                    loss.Actor.Key==(cause==BattleCause.Gunfire ? gunner.Key : -1),
                    $"{army} aircraft lost to {way} recorded as {end?.Cause}, by {end?.Actor.Key}");
            }
        }

        static void HelicopterFire(Role target,VehicleMount mount,Faction army,bool smoke=false)
        {
            var game=Open(Vale.Load(District.RedSalt),army);
            var at=game.Map.Size.Center;
            var team=game.StageCheck(1,Role.Apache,at);
            var pilot=team.Leader;
            pilot.Facing=Vector2.right;
            float range=target==Role.Tank ? (VehicleLibrary.AutocannonRange+VehicleLibrary.ArmorRange)/2 : VehicleLibrary.MountedRange*.8f;
            var enemy=game.StageCheck(-1,target,at+Vector2.right*range);
            enemy.HoldFire=true;
            // Crews below a gunship drive out of its sight unless they were told to stay.
            enemy.Accepted.Kind=Intent.Hold;
            int index=Array.FindIndex(team.Vehicle.Secondary,g=>g.Id==mount);
            int Rounds() => mount==VehicleMount.Main ? pilot.Ammo : pilot.Stations[index].Ammo;
            int full=Rounds();
            var spec=team.Vehicle;
            bool guidedOnly=spec.MissilesOnly;
            if (guidedOnly)
            {
                if (!smoke) enemy.Leader.Crew.SmokeSpent=enemy.Vehicle.SmokeBanks;
                var unit=game.Groups[team.Id];
                Require(!pilot.DirectWeapon(null) && unit.AmmoIn(new[]{new PersonReport(pilot,game.Ticks)})==(4,4),
                    "missile-only aircraft accepted infantry or reported the wrong load");
                // Run with just the last missile so a reserve round cannot keep the sight live.
                foreach (ref var station in pilot.Stations.AsSpan()) station.Ammo=0;
                pilot.Stations[index].Ammo=1;
                full=1;
            }
            game.AdvanceTicks(Production.TicksPerSecond*2);
            Require(game.Company.Offers(Role.Apache) && Laws.Flight(spec.Airframe,spec.Airframe.MissionKg,0).Climb>0,
                $"{spec.Model} cannot take off");
            Require(Rounds()==full && pilot.Ammo==spec.Gun.Capacity,$"{spec.Model} wrong load or fired on deck");
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            // Hold the cannon through the first ripple so a burst cannot destroy the target first.
            if (mount!=VehicleMount.Main) pilot.NextRound=game.Ticks+Production.TicksPerSecond*6;
            // And the rockets for the cannon's turn. One of them can destroy a truck.
            else foreach (ref var station in pilot.Stations.AsSpan()) station.Ready=game.Ticks+Production.TicksPerSecond*22;
            Require(game.Wait(()=>Rounds()!=full,20) && Rounds()<full,
                $"{spec.Model} {mount} did not fire at {target}, rounds {pilot.Ammo}, target {pilot.Target?.Team.Role}, " +
                $"height {pilot.Flight.Height}, heading {pilot.Facing}, hits {enemy.Leader.Injuries}, sight {pilot.Sight}, range {pilot.Range}");
            if (guidedOnly)
            {
                Require(pilot.OutOfFlightAmmo && pilot.Range==0 && game.SteeringMissile(pilot),"lost final missile at launch");
                int due=game.AllShots[^1].LandingTick;
                while (game.Ticks<due && game.SteeringMissile(pilot))
                {
                    Require(pilot.Target==enemy.Leader && !pilot.Flight.Land,"returned while guiding");
                    game.Tick();
                }
                Require(smoke ? enemy.Leader.Crew.SmokeSpent>0 && game.Ticks<due : game.Ticks==due,
                    $"last missile guidance ended at {game.Ticks}, due {due}, smoke {enemy.Leader.Crew.SmokeSpent}, target {enemy.Leader.Position-at} of {range}, pilot {pilot.Position-at} break {pilot.Flight.BreakUntil}");
                full=spec.Secondary[index].Gun.Capacity;
            }
            var spent=new[]{new PersonReport(pilot,game.Ticks)};
            int cost=pilot.Rearm().total;
            Require(cost>0 && pilot.ReloadVehicle(ref cost,cost)>0 && cost==0 && Rounds()==full &&
                pilot.Ammo==spec.Gun.Capacity && pilot.VehicleRefillCost==0,$"{spec.Model} refill changed its load");
            if (guidedOnly)
            {
                var unit=game.Groups[team.Id];
                Require(unit.AmmoCapacity==4 && unit.AmmoIn(spent)==(0,4) &&
                    unit.AmmoIn(new[]{new PersonReport(pilot,game.Ticks+1)})==(4,4),
                    "empty rails must stay on the old report until the full reload is reported");
            }
        }

        static void HelicopterOpening(District map,int side,Faction army=Faction.Union,
            Faction opponent=Faction.FreeTowns,Role role=Role.Apache)
        {
            var rules=new MatchRules(BattleMode.TownControl,versus:true,
                alderFaction:side>0 ? army : opponent,thornFaction:side<0 ? army : opponent);
            var game=new Skirmish(Vale.Load(map),rules,17);
            game.StageEncounter(0);
            var f=game.Of(side);
            var before=game.LanFingerprint();
            Require(game.OrderUnit(f,role)!=null && game.LanFingerprint()==before,"unpaid order without a pad");
            Require(game.Wait(()=>!game.CheckBuild(f,Works.Helipad).Shortage,120),"cannot afford a pad");
            // Use the same first legal plot as the opening and the sortie replay.
            var at=game.FindSite(f,Works.Helipad,f.Yard,0) ?? default;
            Require(at!=default && game.Helicopters.PadError(f,at,true,0)==null,
                $"{map} {side} preview proposed an obstructed pad at {at}");
            Require(game.Commission(f,Works.Helipad,at,null,0).Success,$"{map} {side} no pad site");
            Require(game.Wait(()=>f.Sites.Count>1,60+game.WorkSeconds(f.Works[^1])),$"{map} {side} construction failed at {at}");
            var pad=f.Sites[1];
            var bay=Landing.Bay(at,pad.Yaw);
            game.Viewer=side;
            Require(game.Helicopters.WashLifts(at,25)==0 && game.Helicopters.WashLifts(bay,25)==0,"dust through mat or service bay");
            Require(pad.SupplyPoint==bay && Skirmish.SupplyHalt(pad,null)==bay,"truck sent to the landing surface");
            Require(!game.Map.Routes.Free(bay,Travel.Foot) && game.Map.Routes.Free(at,Travel.Foot) &&
                game.Map.ReportedBay(pad,false).Center==bay,"service bay footprint");
            Require(game.Wait(()=>game.CheckRecruit(f,role,false,pad,out _) is { Success:true, Shortage:false },480) &&
                game.OrderUnit(f,role,post:pad)==null,$"{map} {side} order rejected");
            Require(game.Wait(()=>f.Queue.Count==0,90) && game.Teams(side)[^1].Role==role,
                $"{army} {map} {side} delivery failed at {at}: {game.Helicopters.LandingError(f,pad.Position,Profile.Roster[(int)role].VehicleFor(army).Airframe.Length,pad:pad)}");
            var team=game.Teams(side)[^1];
            var pilot=team.Leader;
            var unit=game.Desk(side).Units[team.Id];
            var flight=pilot.Flight;
            var goal=Vector2.MoveTowards(at,game.Map.Size.Center,120);
            Require(!pilot.Airborne && pilot.Position==at && game.Move(unit,goal) &&
                game.Wait(()=>pilot.Airborne && pilot.Position==goal && pilot.Velocity==default,60),
                $"{map} {side} flight stalled at {pilot.Position}, goal {pilot.Goal}, height {flight.Height}");
            var hash=game.LanFingerprint();
            var fuel=flight.Fuel;
            flight.Fuel-=1;
            Require(game.LanFingerprint()!=hash,"fuel missing from LAN state");
            Require(pilot.Ammo==(team.Vehicle.Gun?.Capacity ?? 0),"wrong cannon load at delivery");
            if (pilot.Ammo>0) --pilot.Ammo;
            else if (pilot.Stations!=null) --pilot.Stations[0].Ammo;
            var truck=game.StageCheck(side,Role.Hauler,at).Leader;
            Require(!game.CanSupplyGroup(unit) && game.CanSupplyTo(pad),"truck must deliver to the bay, not a hovering aircraft");
            Require(game.Helicopters.LandingError(team.Company,at,team.Vehicle.Airframe.Length,team,pad)!=null,"truck on deck failed to block landing");
            Require(game.LoadingBay(f,f.Sites[0],at,out var parking,out var facing),"no parking off the landing deck");
            truck.Position=truck.Previous=parking;
            truck.Facing=truck.PreviousFacing=facing;
            Require(game.Move(unit,at) && game.Wait(()=>!pilot.Airborne && pilot.Position==at,60),
                $"{map} {side} return stalled at {pilot.Position}, height {flight.Height}");
            Require(game.Wait(()=>flight.Fuel>fuel && !pilot.NeedsVehicleAmmo,120),
                $"{map} {side} no service, stock {pad.Ammo}, fuel {flight.Fuel}");
            // Give the ground crew daylight for the 80 m engagement, including the outbound flight.
            const int outbound=60, engagement=90;
            Require(game.Wait(()=>game.Map.SightShare(game.Ticks)==1 &&
                game.Map.SightShare(game.Ticks+(outbound+engagement)*Production.TicksPerSecond)==1,(int)Vale.Day),"no daylight sortie");
            Require(game.Move(unit,goal) && game.Wait(()=>pilot.Airborne && pilot.Position==goal,outbound),"second sortie");
            var deck=at.World(game.Map.ServiceCover(pad,f.Faction).Top);
            var strike=BlastCharge.Hellfire;
            // Each hit stays where it landed, for every machine of a match, until the crew has the pad back.
            var beside=Footprint.ToWorld(new Vector2(3,-4),at,pad.Yaw).World(deck.y);
            hash=game.LanFingerprint();
            game.Helicopters.DamagePad(beside,strike);
            Require(pad.Hits.Count==1 && (pad.Hits[0].Point-new Vector3(3,0,-4)).magnitude<.01f &&
                pad.Hits[0].Wear==pad.DeckDamage && game.LanFingerprint()!=hash,"deck hit not kept where it landed");
            for (int i=1;i<Mathf.CeilToInt(1/strike.Breach) && !pad.Lost;i++) game.Helicopters.DamagePad(deck,strike);
            Require(pad.Lost && pad.Hits.Count==2 && game.Helicopters.ReturnPad(unit,at)==null && game.OrderUnit(f,role)!=null,"lost pad still operating");
            var defender=game.StageCheck(-side,Role.IFV,goal+Vector2.right*side*80);
            // The defender engages an unescorted aircraft. The yard's IFV can cover this hover.
            foreach (var friendly in game.Teams(side)) friendly.HoldFire=true;
            int initial=defender.Leader.Ammo;
            // Out of the fight is what counts: brought down, or so badly hit that he fled and nobody sends him out again. At twice
            // the old speed some get away with their engines.
            Require(game.Wait(()=>!pilot.Airborne,engagement) && (!pilot.Mobile || Laws.NextHitCrippling(team.Durability-pilot.Injuries,team.Durability)) && pilot.HullPresent &&
                defender.Leader.Ammo<initial,$"{map} {side} {defender.Vehicle.Model} at {defender.Leader.Position}, rounds {initial-defender.Leader.Ammo}, " +
                $"{team.Vehicle.Model} at {pilot.Position}, hits {pilot.Injuries}, height {flight.Height}, falling {flight.Falling}, health {pilot.Health}, abandoned {pilot.Crew.Disabled}");
        }

        static Skirmish Open(Vale vale,Faction army=Faction.Union,Vale.Prop[] props=null,int slope=0,bool versus=true)
        {
            var layout=Vale.Load(vale.Id);
            // Level, or rising towards the east by so many centimetres a metre.
            for (int i=0;i<layout.levels.Length;i++) layout.levels[i]=checked((short)(slope*(i%(layout.Size.Width+1))));
            layout.props=props ?? Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:versus,teamCount:2,supplies:400,alderFaction:army));
            game.StageEncounter(0);
            return game;
        }

        static void InterruptedWork(Vale vale)
        {
            var game=Open(vale);
            var at=game.Company.Yard+new Vector2(130,70);
            var (crew,unit)=game.Stage(1,Role.Engineer,at);
            var wire=at+Vector2.right*6;
            game.Map.Fence(Works.Wire,wire-Vector2.up*4,wire+Vector2.up*4,-1);
            game.AdvanceSeconds(3);
            Require(game.Engineering.Clear(unit,wire,true)==null &&
                game.Wait(()=>crew.Leader.Duty==Duty.Working,15),"wire crew did not start");
            var job=game.Engineering.Jobs.Find(w=>w.Unit==unit);
            var done=job.Completed;
            for (int i=0;i<5*Production.TicksPerSecond;i++)
            {
                if (i%10==0)
                    foreach (var p in crew.People) p.Suppress(wire,.05f,game.Ticks);
                game.Tick();
            }
            Require(crew.PausedFor==OrderPause.UnderFire && job.Unit==unit && job.Completed==done,
                "a crew under fire lost the cut or kept working");
            Require(game.Wait(()=>game.Map.RemovedDefences.Count>0,60) &&
                crew.LastOrder==job.Order && crew.PausedFor==OrderPause.None,"crew did not finish its cut after cover");
        }

        static void RepairAfterHold(Vale vale)
        {
            foreach (var loss in new[]{Condition.Fit,Condition.Dead,Condition.Unable})
            {
                var game=Open(vale);
                var at=game.Company.Yard+new Vector2(130,70);
                var (tank,driver)=game.Stage(1,Role.Tank,at);
                var (crew,fitter)=game.Stage(1,Role.Mole,at+Vector2.down*40);
                tank.Leader.Facing=Vector2.right;
                tank.Leader.Wound(false,game.Ticks,3);
                Require(game.Move(driver,at+Vector2.right*150) &&
                    game.Wait(()=>driver.EnRoute && driver.Position.x>at.x+30,30),"damaged tank did not drive away");
                var click=driver.Position;
                game.Stop(driver);
                var ticket=game.FieldTicket(fitter,FieldOp.Repair,click);
                Require(game.FieldOrder(fitter,FieldOp.Repair,click,true,ticket)==null && fitter.Trip?.Vehicle==driver,
                    "repair did not keep the moving tank");
                Require(game.Wait(()=>fitter.EnRoute,30) && (driver.Position-click).magnitude>Production.VehicleRadius,
                    $"repair did not follow past the click: {fitter.Feedback}");
                if (loss==Condition.Fit)
                {
                    Require(game.Wait(()=>game.Engineering.Jobs.Exists(job=>job.Vehicle==driver && job.Unit==fitter),60) &&
                        game.Wait(()=>tank.Leader.RepairPoints==0,30),$"repair missed the stopped tank: {fitter.Feedback}");
                    continue;
                }
                if (loss==Condition.Unable) game.AbandonVehicle(tank.Leader);
                else tank.Leader.Wound(false,game.Ticks,tank.Durability);
                string reason=loss==Condition.Unable ? "abandoned" : "destroyed";
                Require(game.Wait(()=>driver.LostAt>=0,15) && game.AdvanceUntil(10,()=>fitter.Trip==null) &&
                    game.Wait(()=>!fitter.Pending && !crew.Leader.TravelPending && fitter.Feedback?.Contains(reason)==true,15),
                    $"fitters kept going after the vehicle was {reason}: {fitter.Feedback}");
            }
        }

        static void RepairReturn(Vale vale)
        {
            CheckReturn(vale,hold:false);
            CheckReturn(vale,hold:true);
        }

        static void CheckReturn(Vale vale,bool hold)
        {
            var game=Open(vale);
            var at=game.Company.Yard+new Vector2(130,70);
            var (tank,driver)=game.Stage(1,Role.Tank,at);
            tank.Leader.Facing=Vector2.right;
            var (crew,unit)=game.Stage(1,Role.Engineer,at+Vector2.up*7);
            // Keep the repair open while Hold travels over the radio.
            tank.Leader.Wound(false,game.Ticks,hold ? 3 : 1);
            game.AdvanceTicks(100);
            var posts=Array.ConvertAll(crew.People,p=>p.Position);
            bool AtHull(Person p) => p.Duty==Duty.Working && (p.Position-posts[p.Slot]).sqrMagnitude>1;
            if (hold) game.Company.Supplies=0;
            Require(game.Engineering.Repair(unit,at,true)==null,"field repair refused");
            if (hold)
            {
                Require(game.Wait(()=>crew.PausedFor==OrderPause.Supplies,5) && tank.Leader.Aid==0,
                    "unfunded repair did not wait for supplies");
                game.Company.Supplies=tank.RepairCost;
            }
            Require(game.Wait(()=>Array.Exists(crew.People,AtHull),15),
                "no fitter left his post");
            if (hold)
            {
                var hand=Array.Find(crew.People,AtHull);
                var here=hand.Position;
                game.Stop(unit);
                Require(game.Wait(()=>crew.Holding && hand.HasTeamOrder && !game.Engineering.Working(unit),10) &&
                    tank.Leader.RepairPoints>0,"Hold did not interrupt the repair");
                game.AdvanceSeconds(3);
                Require(!hand.OnLocalStep && !hand.Walking && hand.StandsAt(here),"fitter walked back despite Hold");
                return;
            }
            Require(game.Wait(()=>tank.Leader.Aid>0,5+Laws.RepairSetup/Production.TicksPerSecond),"no repair progress");
            var progress=tank.Leader.Aid;
            int order=crew.LastOrder;
            game.Company.Supplies=0;
            game.AdvanceSeconds(2);
            Require(crew.PausedFor==OrderPause.Supplies && game.Engineering.Working(unit) && tank.Leader.Aid==progress,
                "supply shortage lost the repair or let it continue for free");
            game.Company.Supplies=tank.RepairCost;
            Require(game.Wait(()=>!game.Engineering.Working(unit),15) && tank.Leader.RepairPoints==0 &&
                crew.LastOrder==order && crew.PausedFor==OrderPause.None && !crew.Holding &&
                game.Move(driver,at+Vector2.right*24),"repaired tank could not leave or its fitters remained on hold");
            Require(game.Wait(()=>(tank.Position-at).sqrMagnitude>100 &&
                Array.TrueForAll(crew.People,p=>!p.Walking && (p.Position-posts[p.Slot]).sqrMagnitude<1),15),
                "fitters stayed beside the track after the tank drove off");
        }

        static void RepairWaits(Vale vale)
        {
            var game=Open(vale);
            var at=game.Company.Yard+new Vector2(130,70);
            var (tank,driver)=game.Stage(1,Role.Tank,at);
            tank.Leader.Facing=Vector2.right;
            var (crew,unit)=game.Stage(1,Role.Engineer,at+Vector2.up*7);
            tank.Leader.Wound(false,game.Ticks);
            game.AdvanceTicks(100);
            Require(game.Engineering.Repair(unit,at,true)==null &&
                game.Wait(()=>tank.Leader.Aid>0,5+Laws.RepairSetup/Production.TicksPerSecond),"no repair progress");
            tank.Leader.Wound(false,game.Ticks);
            game.AdvanceTicks(10);
            Require(game.Engineering.Working(unit) && crew.PausedFor==OrderPause.VehicleBusy && !game.Engineering.Repairing(tank),
                $"a hit on the hull dropped the repair or held the tank under fire: {unit.Feedback}");
            Require(game.Wait(()=>!game.Engineering.Working(unit),60) && tank.Leader.RepairPoints==0,
                $"the fitters did not go back to the hull: {unit.Feedback}");
        }

        static void RepairRelief(Vale vale)
        {
            var game=Open(vale);
            var at=game.Company.Yard+new Vector2(130,70);
            var target=game.StageCheck(1,Role.Tank,at);
            var hull=target.Leader;
            hull.Facing=Vector2.right;
            var (crew,unit)=game.Stage(1,Role.Engineer,hull.Position+Vector2.up*7);
            hull.Wound(false,game.Ticks);
            game.AdvanceTicks(100);
            float balance=game.Company.Supplies;
            var (_,second)=game.Stage(1,Role.Engineer,hull.Position+Vector2.down*7);
            var error=game.Engineering.Repair(unit,hull.Position,true);
            Require(error==null,$"repair from {Vector2.Distance(crew.Position,hull.Position):F2} m refused, {error}");
            var waits=game.Engineering.Repair(second,hull.Position,true);
            Require(waits=="Another crew is at work here",$"a second crew was told: {waits}");
            Person hit=null;
            bool relieved=false;
            for (int i=0;i<400 && game.Engineering.Working(unit);i++)
            {
                // The yard can receive a load on the same tick the repair is paid for.
                int trips=game.Inbound.Deliveries, supplies=game.Company.NextSupplies;
                game.Tick();
                if (game.Inbound.Deliveries>trips) balance+=supplies;
                bool working=false;
                foreach (var p in crew.People)
                {
                    if (new Motion(p,1,game.Ticks,forView:true).RepairPoint is not Vector2 edge) continue;
                    var gap=(edge-p.Position).magnitude;
                    Require(p.Mobile && !p.Walking && gap>.35f && gap<.75f && p!=hit &&
                        Vector2.Dot(p.Facing,(edge-p.Position).normalized)>.94f,"repair hand away from hull");
                    working=true;
                    if (hit!=null) relieved=true;
                    else
                    {
                        hit=p;
                        hit.Wound(true,game.Ticks);
                        break;
                    }
                }
                if (!working && hit==null) Require(hull.Aid==0,"repair before contact");
            }
            Require(hit!=null,"no engineer reached the hull");
            Require(relieved,"nobody took over from the wounded engineer");
            Require(hull.RepairPoints==0 && !game.Engineering.Working(unit),"relief crew did not finish the repair");
            float paid=balance-game.Company.Supplies;
            Require(paid==target.RepairCost,$"repair cost {paid} supplies, expected {target.RepairCost}");
        }

        // A move beside a crowded hull must leave the crew able to do the job.
        static void ApproachHull(Vale vale,Role role,FieldOp op,Vector2 offset)
        {
            var game=Open(vale);
            var at=game.Company.Yard+new Vector2(130,70);
            var hull=game.StageCheck(1,Role.Hauler,at).Leader;
            hull.Facing=Vector2.right;
            if (op==FieldOp.Salvage)
            {
                hull.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
                game.RecordWrecks();
            }
            else
            {
                hull.Crew.CabHits=5;
                hull.Crew.Disabled=true;
            }
            var point=at+offset;
            var way=offset.normalized;
            game.StageCheck(1,Role.Mole,point+Vector2.Perpendicular(way)*5.5f).Leader.Facing=way;
            // Keep the parked obstacle and the starting crews from taking this manual repair.
            foreach (var other in game.Groups)
                if (other.Stats.FieldRepairs || other.Role==Role.Hauler && other.Id!=hull.Team.Id) game.Stop(other);
            var g=game.Groups[game.StageCheck(1,role,point+way*50).Id];
            game.AdvanceTicks(100);
            Require(game.Move(g,point),$"{role} could not approach for {op}");
            for (int i=0;i<1800;i++)
            {
                game.Tick();
                if (!g.Pending && !g.EnRoute && game.FieldOrder(g,op,at,false)==null)
                {
                    Require(game.FieldOrder(g,op,at,true,game.FieldTicket(g,op,at))==null,$"{op} refused after preview");
                    return;
                }
            }
            Require(false,$"{role} sent to {offset} stopped {Vector2.Distance(g.Position,at):F1} m from the hull, unable to {op}: {game.FieldOrder(g,op,at,false)}");
        }

        // One order from far off is enough: the unit goes there, waits for what is missing and begins by itself.
        static void GoesThereFirst(Vale vale)
        {
            foreach (var (role,op) in new[]{(Role.Engineer,FieldOp.Repair),(Role.Mole,FieldOp.Repair),(Role.Hauler,FieldOp.Recover),
                (Role.Engineer,FieldOp.Salvage),(Role.Line,FieldOp.ClearWorks),(Role.Engineer,FieldOp.Roadblock),
                (Role.Line,FieldOp.Observation),(Role.Engineer,FieldOp.Alarm),(Role.Line,FieldOp.Smoke),(Role.Line,FieldOp.SuppressArea)})
            {
                var game=Open(vale);
                var at=game.Company.Yard+new Vector2(130,70);
                foreach (var other in game.Groups) game.Stop(other);
                if (op is FieldOp.Repair or FieldOp.Recover or FieldOp.Salvage)
                {
                    var hull=game.StageCheck(1,Role.Hauler,at).Leader;
                    if (op==FieldOp.Salvage)
                    {
                        hull.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
                        game.RecordWrecks();
                    }
                    else (hull.Crew.CabHits,hull.Crew.Disabled)=(5,true);
                }
                else if (op==FieldOp.ClearWorks) game.Map.Fence(Works.Wire,at-Vector2.up*6,at+Vector2.up*6);
                Vector2 start=at+Vector2.left*(op==FieldOp.SuppressArea ? 700 : 90);
                Require(game.Map.Routes.NearestReachable(at,start,Profile.Roster[(int)role].Travel,out start),$"{op}: no start");
                var g=game.Groups[game.StageCheck(1,role,start).Id];
                game.AdvanceTicks(60);
                bool begun=false;
                bool Begun() => begun|=op switch
                {
                    FieldOp.Repair or FieldOp.ClearWorks => game.Engineering.Working(g),
                    FieldOp.Recover => game.Tows.Exists(tow=>tow.Winch==g),
                    FieldOp.Salvage => game.Salvage.Working(g),
                    FieldOp.Roadblock or FieldOp.Observation => game.Deployed.Working(g),
                    FieldOp.Alarm => game.Mines.Working(g),
                    FieldOp.Smoke => game.Map.Smoke.Count>0,
                    _ => game.Sections(1)[g.Id].SuppressArea!=null
                };
                bool pays=op is FieldOp.ClearWorks or FieldOp.Roadblock or FieldOp.Alarm;
                float stock=game.Company.Supplies;
                if (pays) game.Company.Supplies=0;
                var before=game.LanFingerprint();
                Require(game.FieldOrder(g,op,at,false)==null && game.LanFingerprint()==before,
                    $"{role} refuses {op} from afar or the preview changed something: {game.FieldOrder(g,op,at,false)}");
                Require(game.FieldOrder(g,op,at,true,game.FieldTicket(g,op,at))==null && g.Trip!=null && !Begun(),$"{op} not taken on");
                // Another order ends it.
                game.Stop(g);
                Require(g.Trip==null,$"{op} outlived the order to stop");
                game.AdvanceTicks(40);
                Require(game.FieldOrder(g,op,at,true,game.FieldTicket(g,op,at))==null,$"{op} refused the second time");
                if (pays)
                {
                    // No delivery pays for it before it is there.
                    for (int i=0,told=0;i<2400 && told<60 && g.Trip!=null;i++)
                    {
                        game.Company.Supplies=0;
                        game.Tick();
                        if (g.Trip?.Waits!=null) told++;
                    }
                    Require(g.Trip?.Waits!=null && g.Feedback?.Contains(g.Trip.Waits)==true && !Begun(),
                        $"{op} doesn't say what it waits for: {g.Trip?.Waits ?? "no errand"}, {g.Feedback}, {Vector2.Distance(g.Position,at):F0} m");
                    game.Company.Supplies=stock;
                }
                game.AdvanceUntil(op==FieldOp.SuppressArea ? 12000 : 3000,()=>Begun() || g.Trip==null);
                game.AdvanceTicks(op==FieldOp.Smoke ? 100 : 1);
                Require(Begun() && g.Trip==null,$"{role} never began {op} from {start} for {at}, order {g.Issued} {g.Order} {g.Reply} at {game.Seconds:F0} s: {game.Sections(1)[g.Id].Response}, {g.Trip?.Waits}, {g.Feedback}, {Vector2.Distance(g.Position,at):F0} m away");
                if (op!=FieldOp.Observation) continue;
                var post=game.Deployed.All[0];
                Require(!game.Unmanned(post) && game.Wait(()=>post.Ready,60) &&
                    post.Observer is { Spotter:true } eye && eye.Team.Id==g.Id &&
                    Vector2.Distance(eye.Position,post.At)<=FieldEquipment.Reach && !game.Unmanned(post),
                    "lookout needed another move after construction");
                Require(game.Move(g,start) && game.Wait(()=>game.Unmanned(post),30),"departing observer left a staffed lookout");
            }
        }

        // A gun told to hit a place out of its range, or too near, moves first and then fires. Another order ends it.
        static void GunsMoveIntoRange(Vale vale)
        {
            foreach (var (role,near) in new[]{(Role.TOS1A,false),(Role.TOS1A,true),(Role.Mortar,true),(Role.Sokol,true)})
            {
                var game=Open(vale);
                foreach (var other in game.Groups) game.Stop(other);
                Require(game.Map.Routes.NearestReachable(game.Company.Yard+new Vector2(130,70),game.Company.Yard+new Vector2(130,70),
                    Profile.Roster[(int)role].Travel,out var start),"no start");
                var crew=game.StageCheck(1,role,start);
                var g=game.Groups[crew.Id];
                game.AdvanceTicks(60);
                var (min,max)=crew.Stats.RangeFor(crew.Equipment);
                var ahead=(game.Map.Size.Center-start).normalized;
                var at=start+ahead*(near ? min*.5f : max+60);
                Require(game.Map.Size.Inside(at),$"{role}: no room on the map for a target at {Vector2.Distance(start,at):F0} m");
                var before=game.LanFingerprint();
                Require(game.MissionError(g,at)==null && game.OffRange(g,at) && game.LanFingerprint()==before,$"{role} refuses to move into range or the preview changed something");
                Require(game.FireMission(g,at)==null && g.Trip!=null && crew.Mission==null,$"{role} did not set out");
                game.Stop(g);
                Require(g.Trip==null,$"{role}: the mission outlived the order to stop");
                game.AdvanceTicks(40);
                Require(game.FireMission(g,at)==null && game.AdvanceUntil(6000,()=>crew.Mission!=null),
                    $"{role} never laid on {at} from {start}: {g.Order} {g.Reply}, {g.Feedback}, {Vector2.Distance(crew.Position,at):F0} m, {min:F0} to {max:F0}");
                Require(g.Trip==null && crew.Mission.Ordered && Vector2.Distance(crew.Mission.Target,at)<1 && !game.OffRange(g,at) &&
                    game.AdvanceUntil(3000,()=>game.Shells.Count>0),$"{role} reached its range and did not fire");
            }
        }

        static void QueuedExcavator(Vale vale)
        {
            var game=Open(vale);
            var at=game.Company.Yard+new Vector2(130,70);
            var (crew,selected)=game.Stage(1,Role.Mole,at);
            Assignment Wire(Vector2 from)
            {
                var order=new BattleOrder(Request.Commission,value:(int)Works.Wire)
                    { Point=from, Path=new(){from,from+Vector2.right*5}, Teams=new(){selected} };
                Require(order.Apply(game).Ok,"wire refused");
                return game.Company.Works[^1];
            }
            var first=Wire(at+new Vector2(7,-10));
            var next=Wire(at+new Vector2(13,0));
            Require(game.AssignedExcavator(first)==selected && game.AssignedExcavator(next)==null &&
                game.Wait(()=>crew.Work==next,90) && first.Progress>=1,"another excavator took the queued line");
            var last=Wire(at+new Vector2(7,10));
            game.StageStop(crew);
            Require(game.Wait(()=>game.AssignedExcavator(last) is Group g && g!=selected,120),
                "a disabled excavator kept its queue");
        }

        // Walls went up beside a planned trench. In their corner the grid is open, but the machine doesn't fit.
        static void WalledTrench(Vale vale)
        {
            var game=Open(vale);
            var at=new Vector2((int)game.Company.Yard.x+40,(int)game.Company.Yard.y+40);
            var mole=game.StageCheck(1,Role.Mole,at+new Vector2(-3,15));
            var error=game.Commission(Works.Trench,at,at+Vector2.right*12);
            Require(error==null,"trench refused: "+error);
            var corner=at+new Vector2(4.7f,4.4f);
            game.Map.Fence(Works.Sandbags,corner,corner+Vector2.left*8.7f);
            game.Map.Fence(Works.Sandbags,corner,corner+Vector2.up*5);
            var job=game.Company.Works[0];
            Require(game.Wait(()=>!game.Company.Works.Contains(job),120),
                $"excavator gave up after {job.Metres:F0} of {job.Length:F0} m at {mole.Position-at}, sent to {mole.Destination-at}");
        }

        // A truck beside a new trench leaves the excavator room, but not from under a squad on its way to board.
        static void BoardingAtTrench(Vale vale)
        {
            foreach (bool boards in new[]{false,true})
            {
                var game=Open(vale);
                var at=new Vector2((int)game.Company.Yard.x+40,(int)game.Company.Yard.y+40);
                game.StageCheck(1,Role.Mole,at+new Vector2(-3,15));
                var truck=game.StageCheck(1,Role.Hauler,at+new Vector2(6,-4));
                truck.Leader.Facing=Vector2.up;
                var squad=game.StageCheck(1,Role.Line,at+new Vector2(6,-42));
                if (boards) Require(game.Board(game.Groups[squad.Id],game.Groups[truck.Id])==null,"no way to a truck in the open");
                game.AdvanceTicks(20*5);
                var stand=truck.Position;
                Require(game.Commission(Works.Trench,at,at+Vector2.right*12)==null,"trench refused beside a truck");
                var job=game.Company.Works[0];
                game.AdvanceUntil(20*60,()=>squad.Riding!=null,()=>
                    Require(!boards || truck.Position==stand,$"the truck drove off for a trench with the squad {(squad.Position-truck.Position).magnitude:F0} m away"));
                Require(boards==(squad.Riding==truck),$"the squad never got into the truck beside a trench: {squad.Response}, {(squad.Position-truck.Position).magnitude:F0} m away, {job.Metres:F0} of {job.Length:F0} m dug");
                Require(game.Wait(()=>!game.Company.Works.Contains(job),120) && truck.Position!=stand,
                    $"the truck stayed in the excavator's way: {job.Metres:F0} of {job.Length:F0} m dug");
            }
        }

        // A breached line must leave exactly the ground its two ends would close on their own.
        static void Walls(Vale vale)
        {
            foreach (var type in new[]{Works.Sandbags,Works.Barrier,Works.Wire,Works.TankTraps})
            {
                var map=Open(vale).Map;
                var twin=Open(vale).Map;
                var center=map.Size.Center;
                var axis=new Vector2(.8f,.6f);
                var across=Vector2.Perpendicular(axis);
                var a=center-axis*12;
                var b=center+axis*12;
                map.Fence(type,a,b);
                map.Fence(type,b,b+across*9);
                Require(map.Defences.Count==2,"walls were not recorded");
                map.ClearDefence(0,center);
                Require(map.Defences.Count==3 && map.RemovedDefences.Count==1,$"{type} breach left {map.Defences.Count} stretches");
                foreach (var line in map.Defences) twin.Fence(line.type,line.a,line.b,line.side);
                for (float x=-16;x<=16;x+=.25f)
                for (float y=-6;y<=14;y+=.25f)
                {
                    var p=center+axis*x+across*y;
                    Require(map.Sheltered(p)==twin.Sheltered(p) && map.Routes.Free(p,Travel.Foot)==twin.Routes.Free(p,Travel.Foot) &&
                        map.Routes.Free(p,Travel.Wheel)==twin.Routes.Free(p,Travel.Wheel) &&
                        map.Routes.Buildable(p)==twin.Routes.Buildable(p),$"{type} breach left the wrong ground at {x:F2}, {y:F2}");
                }
                for (float x=-15;x<=15;x+=.4f)
                {
                    var from=center+axis*x-across*3;
                    var to=center+axis*(x+.7f)+across*3;
                    foreach (float height in new[]{.3f,.7f,1.1f,1.4f})
                        Require(ShotPath.First(map,from.World(height),to.World(height)).Passed==
                            ShotPath.First(twin,from.World(height),to.World(height)).Passed &&
                            map.ClearView(from,height,to,height)==twin.ClearView(from,height,to,height),
                            $"{type} breach left the wrong cover at {x:F1}, {height}");
                }
                var travel=type is Works.Wire ? Travel.Foot : Travel.Wheel;
                Require(map.Routes.OpenSegment(center-across*4,center+across*4,Travel.Foot) &&
                    !map.Routes.OpenSegment(center-across*4+axis*8,center+across*4+axis*8,travel),$"{type} breach is shut or too wide");
            }

            // A wall that meets the side or the end of another leaves no way round.
            var joined=Open(vale).Map;
            var post=joined.Size.Center;
            joined.Fence(Works.Sandbags,post-Vector2.right*8,post+Vector2.right*8);
            joined.Fence(Works.Sandbags,post,post+Vector2.up*8);
            joined.Fence(Works.Sandbags,post+Vector2.right*8,post+new Vector2(8,8));
            for (float y=.5f;y<8;y+=.5f)
                Require(!joined.Routes.OpenSegment(post+new Vector2(-2,y),post+new Vector2(2,y),Travel.Foot) &&
                    !ShotPath.First(joined,(post+new Vector2(-2,y)).World(.6f),(post+new Vector2(2,y)).World(.6f)).Passed,
                    $"gap beside a joined wall at {y}");
            Require(!ShotPath.First(joined,(post+new Vector2(9,-1)).World(.6f),(post+new Vector2(7,1)).World(.6f)).Passed,
                "shots cut through the outside of a corner");

            // Small bursts only spill sand. A mortar bomb opens a bag wall. An earth barrier takes a howitzer shell on the cell itself.
            foreach (var (type,charge,offset,opens) in new[] {
                (Works.Sandbags,BlastCharge.Drone,.2f,false),(Works.Sandbags,BlastCharge.Mortar,.4f,true),
                (Works.Barrier,BlastCharge.Howitzer,1f,false),(Works.Barrier,BlastCharge.Howitzer,.2f,true) })
            {
                var game=Open(vale);
                var map=game.Map;
                var middle=map.Size.Center;
                map.Fence(type,middle-Vector2.right*8,middle+Vector2.right*8,1);
                Require(map.BreachWalls(middle+Vector2.up*offset,charge,game)==opens && map.Defences.Count==(opens ? 2 : 1),
                    $"{type} {(opens ? "stood" : "fell")} under a blast {offset} m away");
                var breaks=game.Picture(1).Breaks;
                if (opens && type==Works.Barrier)
                    Require(breaks.Count==1 && breaks[0]==(Skirmish.BrokenWork.Barrier,map.Defences[0].b,map.Defences[1].a,game.Ticks),
                        "the break differed from the missing cells");
                else Require(breaks.Count==0,"an intact cell or sand spill left a second break");
                // What was in it lies in the gap until something is built there again.
                Require(map.Spills.Count==(opens ? 1 : 0) && (!opens || map.Spills[0].type==type && map.Defences.Exists(d=>d.b==map.Spills[0].a)),
                    $"{type}: the spill does not lie in the gap");
            }
        }

        // The sacks on a trench fill the course that stops a round, single or side by side. Trenches are drawn, so this needs Unity.
        static void TrenchSacks()
        {
            foreach (var (half,rise,width) in new[]{(.27f,.065f,.15f),(.34f,.081f,.205f)})
                for (int key=0;key<40;key++)
                {
                    var sacks=new List<(WallLayout.Part part,Matrix4x4 pose)>();
                    var along=TrenchBanks.Rotate(Vector2.right,key).World(0);
                    Trenchworks.Stack(sacks,7,Vector3.one*key,(along+Vector3.up*.2f).normalized*half,rise,width,key);
                    float size=0;
                    var middle=Vector3.zero;
                    foreach (var (part,pose) in sacks)
                    {
                        float box=Vector3.Dot(pose.GetColumn(0),Vector3.Cross(pose.GetColumn(1),pose.GetColumn(2)))*
                            WallLayout.Stretcher*WallLayout.BagThickness*WallLayout.BagWidth;
                        Require(box>0 && part<WallLayout.Part.Coil,"mirrored trench sack");
                        size+=box;
                        middle+=(Vector3)pose.GetColumn(3)/sacks.Count;
                    }
                    Require(Mathf.Abs(size/(8*half*rise*width)-1)<.001f && (middle-Vector3.one*key).magnitude<.001f,
                        $"{sacks.Count} trench sacks fill {size:F4} m³ around {middle}");
                }
        }

        // The ground at a trench stays behind its boards and under its bank, whichever way it runs or bends.
        static void TrenchGround()
        {
            const float side=.5f;
            for (int turn=0;turn<48;turn++)
            {
                var map=new Battlefield(CheckTerrain.Flat());
                var middle=map.Size.Center+new Vector2(.13f*(turn%7),.11f*(turn%5));
                // Every other one has a bend.
                var way=TrenchBanks.Rotate(Vector2.right,Mathf.PI*turn/48);
                var a=middle-way*4;
                var b=middle+(turn%2==1 ? TrenchBanks.Rotate(way,.35f+turn*.01f) : way)*4;
                map.Dig(a,middle);
                map.Dig(middle,b);
                Vector3 Corner(int x,int z)
                {
                    var p=new Vector2(x,z)*side;
                    return map.DrawnCorner(p,map.CutWeight(p),out float depth).World(depth);
                }
                // How far the ground stands above the boards and the bank, and falls below the bank's foot, short of the round ends.
                (float worst,float off) boards=default, bank=default, foot=default;
                int x0=Mathf.FloorToInt((middle.x-6)/side), z0=Mathf.FloorToInt((middle.y-6)/side);
                for (int x=x0;x<x0+24;x++)
                for (int z=z0;z<z0+24;z++)
                {
                    var (p,q,r,s)=(Corner(x,z),Corner(x,z+1),Corner(x+1,z),Corner(x+1,z+1));
                    foreach (var (u,v,w) in new[]{(p,q,r),(r,q,s)})
                    for (int i=0;i<=6;i++)
                    for (int j=0;j<=6-i;j++)
                    {
                        var at=(u*i+v*j+w*(6-i-j))/6;
                        if ((at.Ground()-middle).sqrMagnitude>9) continue;
                        float off=Mathf.Min(Battlefield.DistanceToLine(at.Ground(),a,middle),Battlefield.DistanceToLine(at.Ground(),middle,b));
                        void Worst(ref (float worst,float off) seen,float over) { if (over>seen.worst) seen=(over,off); }
                        if (off is >.6f and <1.11f) Worst(ref boards,at.y-Mathf.Lerp(-1.23f,-.03f,(off-.6f)/.51f));
                        if (off is >1.42f and <1.75f) Worst(ref bank,at.y-Battlefield.SpoilHeight(off));
                        if (off>1.91f) Worst(ref foot,-at.y);
                    }
                }
                // At a sharp bend the boards are mitred and stand a little farther out than measured here.
                Require(boards.worst<(turn%2==1 ? .15f : .03f) && bank.worst<.03f && foot.worst<.08f,$"trench {turn}: soil {boards.worst:F2} m before the boards {boards.off:F2} m out, "+
                    $"{bank.worst:F2} m through the bank {bank.off:F2} m out, a gap of {foot.worst:F2} m under its foot {foot.off:F2} m out");
            }
        }

        // Bags that survive a shell, or a wall that is extended, must not shuffle along.
        static void Bags(Vale vale)
        {
            var map=Open(vale).Map;
            var none=new List<(Works,Vector2,Vector2)>();
            WallLayout Lay(Vector2 from,Vector2 to)
            {
                var wall=new WallLayout();
                wall.Build(map,Works.Sandbags,from,to,none);
                return wall;
            }
            List<Vector3> Placed(WallLayout wall)
            {
                var bags=new List<Vector3>();
                foreach (var chunk in wall.Chunks)
                    for (int part=0;part<WallLayout.Bags;part++)
                        if (chunk.Groups[part] is { } group)
                            foreach (var pose in group.Poses) bags.Add(pose.GetColumn(3));
                return bags;
            }
            // A mirrored piece would draw inside out.
            foreach (var type in new[]{Works.Sandbags,Works.Barrier,Works.Wire,Works.TankTraps})
            {
                var wall=new WallLayout();
                var a=map.Size.Center;
                none.Add((type,a+Vector2.one*6,a+new Vector2(6,14)));
                wall.Build(map,type,a,a+Vector2.one*6,none);
                foreach (var chunk in wall.Chunks)
                    foreach (var group in chunk.Groups)
                        if (group!=null)
                            foreach (var pose in group.Poses)
                                Require(Vector3.Dot(pose.GetColumn(0),Vector3.Cross(pose.GetColumn(1),pose.GetColumn(2)))>.1f,"mirrored "+type);
                none.Clear();
            }
            foreach (var axis in new[]{new Vector2(.8f,.6f),new Vector2(-.28f,.96f),Vector2.left})
            {
                var a=map.Size.Center+new Vector2(.37f,.11f);
                var whole=Placed(Lay(a,a+axis*14.3f));
                Require(whole.Count>400 && whole.Count<520,$"{whole.Count} bags in a 14 m wall");
                foreach (var part in new[]{Lay(a,a+axis*6.5f),Lay(a+axis*8.5f,a+axis*14.3f),Lay(a+axis*5.5f,a)})
                {
                    int moved=0;
                    foreach (var bag in Placed(part))
                    {
                        float s=Vector2.Dot(bag.Ground()-part.A,(part.B-part.A).normalized);
                        if (s>.6f && s<part.Length-.6f && !whole.Exists(b=>(b-bag).sqrMagnitude<1e-4f)) moved++;
                    }
                    Require(moved==0,$"{moved} bags moved when a wall along {axis} was cut or extended");
                }
                // No course leaves daylight, whatever the length.
                for (float length=.7f;length<4;length+=.13f)
                {
                    var bags=Placed(Lay(a,a+axis*length));
                    for (int course=0;course<WallLayout.Courses;course++)
                    for (float s=.12f;s<length-.11f;s+=.05f)
                    {
                        float height=(course+.5f)*WallLayout.Course;
                        Require(bags.Exists(b=>Mathf.Abs(b.y-height)<.05f && Mathf.Abs(Vector2.Dot(b.Ground()-a,axis)-s)<.27f),
                            $"gap in course {course} at {s:F2} of a {length:F2} m wall");
                    }
                }
            }
        }

        // A squad can lay bags, wire and earth without an excavator. Heavy steel and the other buildings still need the right crew.
        static void HandLaid(Vale vale)
        {
            var game=Open(vale);
            foreach (var digger in game.Teams(1))
                if (digger.Role==Role.Mole) digger.Leader.Wound(true,game.Ticks,Profile.Durability(Role.Mole));
            game.AdvanceTicks(200);
            var (line,squad)=game.Stage(1,Role.Line,game.Map.Size.Center);
            var start=game.Map.Size.Center+new Vector2(8,4);
            // Without an excavator the order for a depot stands and says what it waits for.
            Require(game.BuildsByHand(Works.Sandbags,squad) && game.BuildsByHand(Works.Barrier,squad) && game.BuildsByHand(Works.Outpost,squad) &&
                game.BuildsByHand(Works.Bunker,squad) && !game.BuildsByHand(Works.Depot,squad) && !game.BuildsByHand(Works.TankTraps,squad),"wrong work for a rifle squad");
            var plot=start;
            for (int i=1;i<400 && game.CheckWork(Works.Depot,plot,plot)!=null;i++)
                plot=start+new Vector2(Mathf.Cos(i*.7f),Mathf.Sin(i*.7f))*(20+i*.2f);
            string refused=game.Commission(Works.Depot,plot,plot,squad);
            Require(refused==null && game.ExcavatorStatus(game.Company.Works[^1])=="Recruit digger",
                "a depot without an excavator was refused or doesn't say what it waits for: "+(refused ?? game.ExcavatorStatus(game.Company.Works[^1])));
            game.Cancel(game.Company.Works[^1]);
            float supplies=game.Company.Supplies;
            int estimate=game.BuildSeconds(Works.Sandbags,10,squad,start);
            Require(game.Commission(Works.Sandbags,start,start+Vector2.right*10,squad)==null,"rifle squad refused to lay bags");
            Require(game.Company.Supplies==supplies-20,$"ten metres of bags cost {supplies-game.Company.Supplies}");
            var work=game.Company.Works[^1];
            int began=-1,ticks=0;
            bool atWall=false;
            for (;ticks<20*180 && work.Progress<1;ticks++)
            {
                game.Tick();
                if (began<0 && work.Progress>0) began=ticks;
                foreach (var p in line.People)
                {
                    var pose=new Motion(p,1,game.Ticks,forView:true);
                    if (pose.Labour!=Labour.Bags)
                    {
                        Require(!pose.RepairPoint.HasValue,"bag contact while off the job");
                        continue;
                    }
                    var nearest=Battlefield.NearestOnLine(p.Position,start,start+Vector2.right*10);
                    float gap=(nearest-p.Position).magnitude;
                    Require(!p.TravelPending && gap>=.59f && gap<=.81f && pose.RepairPoint is Vector2 hand &&
                        (hand-nearest).sqrMagnitude<.0001f,"bag layer out of reach of the wall");
                    Require(!new Motion(p,1,game.Ticks).RepairPoint.HasValue,"bag contact outside the view");
                    atWall|=Mathf.Abs(gap-.7f)<.01f;
                }
            }
            Require(atWall,"no helper reached the wall face");
            float took=(ticks-began)*Skirmish.Step;
            Require(work.Progress>=1 && game.Map.Defences.Count==1,$"hand-laid wall stopped at {work.Progress:P0}");
            Require(Mathf.Abs(took-estimate)<=1,$"hand-laid wall took {took:F1} s, quoted {estimate} s");

            var far=start+Vector2.up*8;
            Require(game.Commission(Works.Wire,far,far+Vector2.right*24,squad)==null,"rifle squad refused to lay wire");
            var wire=game.Company.Works[^1];
            Require(game.AdvanceUntil(20*180,()=>wire.Progress>=.3f) && wire.Progress<1,"wire was never half laid");
            float laid=wire.Metres;
            game.Cancel(wire);
            var stands=game.Map.Defences[^1];
            Require(stands.type==Works.Wire && Mathf.Abs(Vector2.Distance(stands.a,stands.b)-laid)<.01f,
                $"cancelled wire left {Vector2.Distance(stands.a,stands.b):F1} m of the {laid:F1} m laid");
        }

        // Once begun, digging takes what the law gives, and the player saw it before. No machine digs faster than it crawls.
        static void Digging(Vale vale)
        {
            float Played(Skirmish game)
            {
                var job=game.Company.Works[0];
                var machine=game.Teams(1).Find(t=>t.Role==Role.Mole);
                int began=0;
                for (int i=0;i<30000 && job.Progress<1;i++)
                {
                    var pad=machine.Destination;
                    game.Tick();
                    if (machine.Work==job && machine.Leader.Duty==Duty.Working && machine.Destination!=pad)
                        Require((machine.Destination-pad).sqrMagnitude>Person.AtPostSquared,"The excavator re-parked on the same stand while digging");
                    if (began==0 && job.Progress>0) began=game.Ticks-1;
                }
                Require(job.Progress==1 && began>0,$"{job.Name} stopped at {job.Progress:P0}");
                return (game.Ticks-began)*Skirmish.Step;
            }
            var faults=new List<string>();
            const int setback=30;
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            foreach (var type in new[]{Works.Trench,Works.Outpost})
            {
                var game=Open(vale,army);
                // Clear of the trucks that park round the yard.
                var from=game.Company.Yard+new Vector2(setback,type==Works.Trench ? -8 : 38);
                var to=type==Works.Trench ? from+Vector2.up*24 : from;
                float metres=type==Works.Trench ? 24 : 2*Mathf.PI*Skirmish.PostRadius;
                var digger=game.Company.Excavator;
                float hours=Laws.WorkSeconds(metres*Battlefield.TrenchEarth,0,digger.Bucket,0,1,metres/Laws.RunTransition);
                int shown=game.BuildSeconds(type,24,null,from);
                Require(game.Commission(type,from,to)==null,$"{army} could not order the {type}");
                float took=Played(game);
                if (took<hours || took>=hours+1.01f*Skirmish.Step || shown!=Mathf.CeilToInt(hours))
                    faults.Add($"{army} {type} took {took:F2} s, {shown} s shown, {hours:F2} s by the law");
            }
            // Round a corner it has to come round itself, but it digs on the way and does not line up again after every bend.
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            foreach (int hand in new[]{-1,1})
            {
                var game=Open(vale,army);
                // Even the returning arm needs the straight cut's clearance from parked trucks.
                const int arm=16;
                var from=game.Company.Yard+new Vector2(setback+arm,-8);
                var line=new List<Vector2>{from,from+Vector2.up*arm,from+new Vector2(arm*hand,arm)};
                Require(game.Commission(Works.Trench,from,line,0)==null,$"{army} could not order the bent trench");
                float hours=Laws.WorkSeconds(2*arm*Battlefield.TrenchEarth,0,game.Company.Excavator.Bucket,0,1,2*arm/Laws.RunTransition), took=Played(game);
                if (took>hours*1.25f) faults.Add($"{army} trench round a corner took {took:F2} s, {hours:F2} s by the law");
            }
            Require(faults.Count==0,string.Join("; ",faults));
            foreach (var role in new[]{Role.Line,Role.Engineer})
            {
                var game=Open(vale);
                var from=game.Company.Yard+new Vector2(18,20);
                var (team,squad)=game.Stage(1,role,from);
                game.Map.Excavate(from-Vector2.up*5,from+Vector2.up*5);
                for (int i=0;i<team.People.Length;i++)
                {
                    var member=team.People[i];
                    member.Previous=member.Goal=member.Position=from+Vector2.up*(i-2);
                }
                game.AdvanceTicks(200);
                int shown=game.BuildSeconds(Works.Trench,4,squad,from);
                var order=new BattleOrder(Request.Commission,value:(int)Works.Trench)
                    { Teams=new(){squad}, Point=from, Path=new(){from,from+Vector2.right*4} };
                Require(order.Apply(game).Ok,$"{role} could not dig on from a trench");
                // Four metres have room for two men, five feet apart.
                float hours=Laws.WorkSeconds(4*Battlefield.TrenchEarth,0,0,2*Laws.Hands(role)), took=Played(game);
                // Stepping forward with the trench costs them up to three seconds.
                Require(took>=hours && took<hours+3 && shown==Mathf.CeilToInt(hours) && team.Leader.Health==Condition.Fit,
                    $"{role} dug four metres in {took:F1} s, {shown} s shown, {hours:F1} s by the law");
            }
        }

        static void EmplacementMarks(Vale vale)
        {
            var game=Open(vale);
            var map=game.Map;
            var at=map.Size.Center;
            game.Complete(new Assignment { Type=Works.MGNest, Side=1, Start=at, End=at });
            var pit=game.Structures[^1];
            void Mark()
            {
                Require(pit.HasFixedGun && pit.FractureCount==0,"fresh work inherited a mark");
                var from=pit.ToWorld(Vector2.up*8).World(pit.Foundation+.6f);
                var to=at.World(from.y);
                var ray=ShotPath.First(map,from,to);
                int revision=pit.FractureRevision;
                float load=BlastCharge.Mortar.Breach;
                pit.StrikeWall(ray.Point,load,1);
                pit.StrikeWall(ray.Point,load,2);
                var mark=pit.Fracture(0);
                Require(ray.Wall==pit && pit.FractureCount==1 && pit.FractureRevision==revision+2 &&
                    mark.Face==Structure.WallHit.Emplacement && !mark.Opened && mark.Tick==2 && mark.Wear==2*load &&
                    mark.Point==pit.ToLocal(ray.Point.Ground()).World(ray.Point.y-pit.Foundation) &&
                    ShotPath.First(map,from,to).Point==ray.Point,"a gun position opened up or lost a hit");
            }
            Mark();
            pit.Enclose(map,map.Apron(1));
            map.Silhouette(pit,enlarged:true);
            Mark();
            pit.Integrity=1;
            Require(pit.FractureCount==0,"repair left a bunker mark");
        }

        static void HelpBeforeMachine()
        {
            foreach (bool near in new[]{true,false})
            {
                var game=Open(Vale.Load(),Faction.Frontier);
                var force=game.Company;
                force.Personnel=20;
                var post=force.Yard+new Vector2(near ? 120 : 400,30);
                if (near) game.Stage(1,Role.Mole,post+Vector2.up*65);
                var (_,helpers)=game.Stage(1,Role.Line,post+Vector2.left*14);
                game.AdvanceSeconds(3);
                var at=game.FindSite(force,Works.ForwardBase,post,0).Value;
                Require(game.Commission(Works.ForwardBase,at,at,null)==null,"could not start base");
                var job=force.Works[^1];
                var driver=game.AssignedExcavator(job);
                Require(driver!=null,"no assigned driver");
                int drive=game.WaySeconds(driver,driver.Destination), walk=game.WaySeconds(helpers,job.Focus);
                var preview=game.WorkEta(job,helpers);
                Require(game.WorkEta(job)==drive+game.WorkSeconds(job),"missing drive to base");
                var effort=job.Plan.Effort(job.Length,job.Building);
                float hands=job.Staff+helpers.Hands;
                double foot=Skirmish.CrewSeconds(force,at,effort,hands);
                double both=Skirmish.CrewSeconds(force,at,effort,hands,driver.Vehicle.Bucket,job.Plan.Driver);
                Require(walk<drive && preview==System.Math.Ceiling(System.Math.Min(walk+foot,drive+(1-(drive-walk)/foot)*both)),
                    $"help forecast {preview}, walk {walk}, drive {drive}, foot {foot}, together {both}");
                Require(game.Help(job,new[]{helpers})==null && game.Wait(()=>job.Progress>0,60) &&
                    job.Helpers>0 && job.Bucket==0,"helpers waited for the excavator to start the base");
                Require(game.Wait(()=>job.Bucket>0 || job.Progress>=1,120) && (near ? job.Bucket>0 && job.Helpers>0 :
                    job.Bucket==0 && game.CurrentWork(driver)==null),"excavator missed the work or kept driving to a finished base");
            }
        }

        // In every tick a work goes forward by what the law gives for the machine and the people who are at it then, counted
        // from outside. A machine and the building's own staff also take the whole time the player saw before the order.
        static void WorkHours(Vale vale)
        {
            // On open ground, a farmhouse or a nest, by a squad or the excavator, alone or with helpers.
            void Build(Works type,float length=0,Role? crew=null,Role? helpers=null,string on=null,bool inside=false,bool captured=false)
            {
                var lot=Skirmish.Home(vale,1)+new Vector2(40,30);
                var farm=new Vale.Prop { model="Farm",x=lot.x,z=lot.y,yaw=24,radius=3.7f,size=1 };
                // Only a landing pad is levelled first, so it gets a slope.
                bool pad=type==Works.Helipad;
                var game=Open(vale,Faction.Frontier,on==farm.model ? new[] { farm } : null,pad ? 2 : 0);
                var force=game.Company;
                force.Personnel=20;
                if (on=="MGNest") game.Complete(new Assignment { Type=Works.MGNest,Side=1,Start=lot,End=lot });
                var host=game.Map.StructureAt(lot);
                var plan=Blueprint.Of(type);
                Group Stage(Role role,Vector2 spot) => game.Groups[game.StageCheck(1,role,spot).Id];

                // Somebody has to stand near a site away from the base.
                var post=type==Works.ForwardBase ? lot+Vector2.right*130 : lot;
                var near=Stage(Role.Line,post+Vector2.left*14);
                var digger=game.Teams(1).Find(t=>t.Role==Role.Mole);
                if (captured) digger.InheritVehicle(game.Teams(-1).Find(t=>t.Role==Role.Mole));
                if (crew!=null)
                {
                    digger.Leader.Wound(true,game.Ticks,Profile.Durability(Role.Mole));
                    // Let the site survey see the wreck before picking a landing area.
                    game.Tick();
                }
                var at=post!=lot || plan.Support && host==null ? game.FindSite(force,type,plan.Support ? force.Yard : post,0).Value : lot;
                var squad=crew is Role builders ? Stage(builders,inside ? host.Door : at+Vector2.left*(host!=null ? host.Radius+4 : 5)) : null;
                var more=helpers is Role hands ? Stage(hands,at+Vector2.down*12) : null;
                if (inside) Require(game.Garrison(squad,host),"nobody could man the house");
                game.AdvanceTicks(inside ? 600 : 200);

                int shown=game.BuildSeconds(type,length,inside ? null : squad,at,host), helped=game.BuildSeconds(type,length,inside ? null : squad,at,host,near);
                // Compare what the selection will actually send. A separate help order is priced above.
                var both=game.BuildTimes(type,length,near,at,host);
                bool hand=game.BuildsByHand(type,near);
                int Walk(Group g,Vector2 to) => game.WaySeconds(g,to)+Mathf.CeilToInt(Radio.OrderDelay(force,g.Position,g)*Skirmish.Step);
                int spread=type==Works.Trench ? Mathf.CeilToInt(Laws.MarchTime(near.Stats.Speed,length*.5f,near.Tired)) : 0;
                int selected=hand ? game.BuildSeconds(type,length,near,at,host)+Walk(near,at)+spread : both.alone;
                Require(both.squad==selected && both.alone==game.BuildTimes(type,length,null,at,host).squad,
                    $"{type} shows {both}, expected {selected} with {near.Call} selected");
                string error=type==Works.Fortify ? game.Refit(host,Works.Fortify,inside ? null : new[]{squad}).Error : host!=null ? game.Refit(host,type).Error :
                    game.Commission(type,at,at+Vector2.up*length,squad);
                var name=$"{type} on {on ?? "open ground"} by {(crew!=null ? crew.ToString() : captured ? "a captured excavator" : "an excavator")}{(helpers!=null ? " and "+helpers : "")}";
                Require(error==null,$"{name} refused, {error}");
                var job=force.Works[^1];
                if (!plan.Line && !inside && squad==null && game.AssignedExcavator(job) is { Role:Role.Mole } driver)
                    Require(both.alone==shown+Walk(driver,driver.Destination),
                        $"{name}: {both.alone} did not include the approach to {driver.Destination} and {shown} s on site plus {Walk(driver,driver.Destination)} s travel");
                if (type==Works.MGNest && squad!=null)
                {
                    int sent=squad.Issued;
                    var sameCrew=new[]{squad};
                    Require(squad.Task=="Build "+job.Name && game.HelpError(job,sameCrew)==Skirmish.AlreadyAssigned &&
                        game.Help(job,sameCrew)==null && squad.Issued==sent,"builders offered as their own helpers or ordered twice");
                    Require(game.HelpError(job,new[]{squad,near})==null && game.WorkSeconds(job,near)<game.WorkSeconds(job),
                        "another squad could not help the builders");
                }
                if (more!=null) Require(game.Help(job,new[]{more})==null,name+" had no use for a squad");
                var (earth,manHours,way)=plan.Effort(length,host);
                if (pad) game.Map.PadHeight(plan,at,0,out earth);
                int began=0,most=0;
                while (force.Works.Contains(job))
                {
                    double before=job.Completed;
                    game.Tick();
                    Require(game.Ticks<20*900,$"{name} stopped at {job.Progress:P0}, {game.ExcavatorStatus(job)}");
                    if (job.Completed==before) continue;
                    if (began==0) began=game.Ticks-1;
                    // The last tick sends everybody away before they can be counted.
                    if (!force.Works.Contains(job)) break;
                    float bucket=0,people=job.Staff;
                    int count=0;
                    foreach (var t in game.Teams(1))
                    foreach (var p in t.People)
                    {
                        // Whoever closes up along a line that is begun is still at work.
                        bool busy=t.Work==job && (p.Duty==Duty.Working || job.Line && before>0 && t.Stats.Human);
                        if (busy && t.Role==Role.Mole) bucket+=t.Vehicle.Bucket;
                        else if (busy || p.Building!=null && p.Building==host && p.AtPost)
                        {
                            ++count;
                            people+=Laws.Hands(t.Role);
                        }
                    }
                    most=Mathf.Max(most,count);
                    double law=Skirmish.Step/Laws.WorkSeconds(earth,manHours,bucket,people,bucket>0 ? plan.Driver : 0,way/Laws.RunTransition);
                    Require(System.Math.Abs((job.Completed-before)/law-1)<.0005,
                        $"{name} went on at {(job.Completed-before)/law:P1} of the law with a bucket of {bucket} and {people} at work");
                }
                float took=(game.Ticks-began)*Skirmish.Step;
                Require(crew!=null && length==0 || helpers!=null || inside || shown>=took-1.01f*Skirmish.Step && shown<took+1,$"{name} took {took:F2} s, {shown} s shown");
                Require((squad ?? more)==null || most==(squad ?? more).Reports.Length,$"{name} saw at most {most} people at work");
                Require(manHours==0 || way>0 || helped<shown,$"six more people save nothing on {name}");
            }
            foreach (var type in new[]{Works.ForwardBase,Works.Clinic,Works.Depot,Works.Relay,Works.Bunkhouse,Works.Outpost,Works.Helipad}) Build(type);
            foreach (var type in new[]{Works.Trench,Works.Barrier,Works.TankTraps,Works.Wire}) Build(type,12);
            Build(Works.Sandbags,3);
            Build(Works.Outpost,captured:true);
            Build(Works.Bunker,helpers:Role.Line);
            Build(Works.Bunker,helpers:Role.Engineer,on:"MGNest");
            foreach (var crew in new[]{Role.Line,Role.Engineer,Role.Medic})
            {
                Build(Works.MGNest,crew:crew);
                Build(Works.Wire,10,crew);
            }
            Build(Works.Sandbags,6,Role.Line);
            Build(Works.TankTraps,10,Role.Engineer);
            Build(Works.Helipad,crew:Role.Engineer);
            Build(Works.Fortify,crew:Role.Line,on:"Farm");
            Build(Works.Fortify,crew:Role.Line,on:"Farm",inside:true);
            Build(Works.Clinic,on:"Farm");
        }
    }
}
