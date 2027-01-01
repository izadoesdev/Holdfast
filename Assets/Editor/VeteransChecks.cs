using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class VeteransChecks
    {
        static void Casualties()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var line=game.StageCheck(1,Role.Line,at);
            var foe=game.StageCheck(-1,Role.Line,at+Vector2.right*25);
            var firer=foe.People[2];
            var events=game.BattleEvents;
            var man=line.Leader;
            Shot first=default;
            for (int i=0;i<40 && man.Injuries==0;i++) first=game.StageShot(firer,man);
            Require(events.Any(e=>e.Actor.Key==firer.Key && e.Actor.Unit==foe.Id && e.Actor.Side==-1 &&
                e.Actor.Name==firer.Name && e.Victim.Key==man.Key && e.Weapon==Weapon.Rifle),"Lost the firing rifleman");

            var friend=line.People[1];
            var shot=new Shot(friend.Position.World(1),at.World(1),1,0,true,true,Weapon.Rifle,Strike.Person);
            var down=line.People[3];
            down.ResolveInjury(game.Map,false,1,0,source:new HitSource(firer,first));
            down.ResolveInjury(game.Map,true,1,1,source:new HitSource(friend,shot));
            for (int i=2;i<=down.AidDeadline+1;i++) down.Step(game.Map,i);
            var death=events.Single(e=>e.Kind==BattleOutcome.Killed && e.Victim.Key==down.Key);
            Require(death.Actor.Key==friend.Key && death.Actor.Side==death.Victim.Side &&
                death.Tick==down.AidDeadline+1 && death.Weapon==Weapon.Rifle,"Bleeding lost the last friendly hit");

            var truck=game.StageCheck(-1,Role.Hauler,at+Vector2.up*20).Leader;
            var tank=game.StageCheck(1,Role.Tank,at-Vector2.up*40).Leader;
            var cab=truck.Position.World(1);
            for (int i=0;i<8;i++) game.Impact(new Shot(at.World(1),cab,1,0,true,true,Weapon.Rifle,Strike.Armor),
                truck,null,false,shooter:friend);
            Require(truck.Crew.Disabled && events.Count(e=>e.Victim.Key==truck.Key)==1 &&
                events[^1].Seat==0 && events[^1].Actor.Key==friend.Key,"Cab hits counted a disabled truck as destroyed");
            // The debrief reads where both stood from the traces the ticks leave.
            // Without a turn that would let them shoot each other first.
            for (int i=0;i<Skirmish.TraceTicks;i++) { ++game.Ticks; game.History.Step(); }
            var shell=new Shot(tank.Position.World(2),cab,1,0,true,true,Weapon.Cannon,Strike.Armor);
            game.Impact(shell,truck,null,false,shooter:tank);
            game.Impact(shell,truck,null,false,shooter:tank);
            var wreck=events.Single(e=>e.Kind==BattleOutcome.VehicleDestroyed && e.Victim.Key==truck.Key);
            Require(wreck.Actor.Key==tank.Key && wreck.Weapon==Weapon.Cannon && wreck.CrewWounds==1,"Lost the gun crew or prior cab wound");
            // The disabled truck counts as lost once its loss is on the books.
            game.Desk(-1).Units[truck.Team.Id].LostAt=game.Ticks;
            game.DeclareWinner(1);
            var report=new BattleReport(game);
            Require(report.Hits.Any(h=>h.On==(1,line.Id)) && report.Hits.All(h=>h.On!=(1,line.Id) || h.Tick!=death.Tick),
                "The report shows a man hit again as he bleeds to death");
            Require(report.Fallen.Length==events.Count(e=>e.Kind==BattleOutcome.Killed && e.Victim.Side==1) &&
                report.Fallen.Count(f=>f.entry.Victim.Key==death.Victim.Key && f.entry.Actor.Key==friend.Key && f.cause.StartsWith("Own "))==1,
                "The report doesn't list every man of ours who fell, once");
            var ours=report.Armies[0];
            Require(report.Fight is { } fight && fight.dearest.Victim.Key==truck.Key && report.TurnId==BattleReport.ByFight,
                "The battle without points didn't turn on the dearest loss of the army that lost");
            string truckLost=report.Marks.Single(m=>m.lost && m.side==-1 && m.name==truck.Team.Call).cause;
            Require(truckLost.Contains(" from the south, 60 m") && !truckLost.Contains("your map"),
                "The loss doesn't say where the round came from: "+truckLost);
            Require(ours.Vehicle?.Actor.Key==tank.Key && ours.Vehicle.Destroyed==1 && ours.Soldier?.Actor.Key!=friend.Key,
                "Credited a friendly death or a cab hit in the report");
        }

        static void WoundLaw()
        {
            // Culhane table 1, one first wound for every possible squad seed.
            int[] n=new int[3];
            for (int i=0;i<=ushort.MaxValue;i++) ++n[(int)Laws.WoundSite(i,1)];
            void Close(float actual,float expected,string what) =>
                Require(Mathf.Abs(actual-expected)<.01f,$"{what}: {actual} vs {expected}");
            Close(n[0]/65536f,144687/303539f,"Upper limb share");
            Close(n[1]/65536f,99872/303539f,"Lower limb share");
            Close(n[2]/65536f,58980/303539f,"Junction share");
            void Site(Laws.Wound site,int flow,float field,float medical)
            {
                foreach (int kg in new[]{60,70,90})
                foreach (int percent in new[]{40,50})
                {
                    int ticks=Laws.LossTicks(site,percent,kg);
                    float perTick=flow*Laws.WoundClock*Skirmish.Step/60;
                    float ml=kg*70*percent/100f;
                    Require((ticks-1)*perTick<ml && ticks*perTick>=ml,"First tick of blood loss for "+site);
                    if (kg==70) Close(Laws.BloodLoss(site,ticks),percent*.01f,"Lost volume");
                }
                Close(Laws.AidSeconds(site,Condition.Unable,false)*Laws.WoundClock,field,"Field control");
                Close(Laws.AidSeconds(site,Condition.Unable,true)*Laws.WoundClock,medical,"Medical control");
            }
            Site(Laws.Wound.Arm,245,48.85f/.923f,39.36f/.9385f);
            Site(Laws.Wound.Leg,265,85.75f/.8462f,74.32f/.8154f);
            Site(Laws.Wound.Junction,500,347*30f/28,347*30f/28);
            foreach (bool medical in new[]{true,false})
            {
                float ticks=(medical ? 8f : 18f)/(Laws.WoundClock*Skirmish.Step);
                Require(Laws.PressureTicks(medical)>=ticks && Laws.PressureTicks(medical)-ticks<1,"Time to pressure");
            }
            float gauze=Laws.AidSeconds(default,Condition.Injured,false)*Laws.WoundClock;
            Close(gauze,51.2f*57/37,"Plain dressing");
            Close((1-Laws.DressingCredit)*gauze,51.2f*47/39,"Prepared dressing");
            Close(Laws.WoundedPace*1.28f,.74f,"Walking casualty");
        }

        static void LastChance(bool late)
        {
            var map=new Battlefield(CheckTerrain.Flat());
            // The time left is that of a wound he can't stop himself.
            Section team;
            int seed=0;
            do team=new Section(0,1,Profile.Roster[(int)Role.Line],"Watch",map.Size.Center,-1,map,0,matchSeed:seed++);
            while (Laws.WoundSite(unchecked((int)team.Luck),1)!=Laws.Wound.Junction);
            var p=team.Leader;
            var buddy=team.People[1];
            buddy.Position=p.Position+Vector2.right*1.25f;
            p.ResolveInjury(map,true,1,0);
            int tick=0, faint=Laws.LossTicks(p.WoundSite,40);
            while (tick<faint-1) p.Step(map,++tick);
            Require(!p.Mobile && !p.Unconscious,"Lost consciousness too early");
            p.Step(map,++tick);
            var first=new PersonReport(p,tick);
            Require(first.Unconscious && first.AidSeconds>0 && new Motion(p,1,tick).Unconscious,"Lost the shock report");

            // Even at arm's reach he needs the time to stop the bleed.
            int left=late ? 4 : Laws.PressureTicks(false)+1;
            while (tick<p.AidDeadline-left) p.Step(map,++tick);
            float gap=(buddy.Position-p.Position).sqrMagnitude;
            Require(float.IsFinite(buddy.AidCost(p,gap,tick))!=late,"Went to a man who had no time left, or refused one who had");
            buddy.LastOrder=team.LastOrder=1;
            team.Accepted=new OrderDetails { Kind=Intent.Hold };
            Require(float.IsFinite(buddy.AidCost(p,gap,tick))!=late,"Failed to allow time for pressure");
            buddy.Assist(map,p,tick:tick);
            int start=tick;
            void Step() { buddy.Step(map,++tick); p.Step(map,tick); }
            while (tick<start+Laws.PressureTicks(false)) Step();
            if (late)
            {
                p.ReceiveAid(1);
                Require(p.Health==Condition.Dead && p.InjuryTick==p.AidDeadline && p.Helper==null,"Late aid revived a casualty");
                return;
            }
            var controlled=new PersonReport(p,tick);
            Require(p.Unconscious && controlled.AidSeconds==0 && Laws.AidPriority(controlled)<Laws.AidPriority(first) &&
                new Motion(p,1,tick).Aid==p.Aid && p.Aid>0,"Pressure or treatment report");
            float seconds=Laws.AidSeconds(p.WoundSite,Condition.Unable,false);
            while (tick<start+seconds/Skirmish.Step+1 && !p.Mobile) Step();
            Require(p.Mobile && p.Health==Condition.Injured && !p.Unconscious && p.Aid==0 && p.Bleeding==0,
                "Stabilisation should restore walking before recovery");
            seconds+=Laws.AidSeconds(p.WoundSite,Condition.Injured,false);
            while (tick<start+seconds/Skirmish.Step+2 && p.Health!=Condition.Fit) Step();
            Require(p.Health==Condition.Fit && p.Helper==null && p.Injuries==1,"Failed to rejoin after dressing");
        }

        static void BrokenPressure()
        {
            var map=new Battlefield(CheckTerrain.Flat());
            var team=new Section(0,1,Role.Line,"Watch",map.Size.Center,-1,map,0);
            var p=team.Leader;
            var medic=new Section(1,1,Role.Medic,"Field",p.Position,-1,map,20).Leader;
            p.ResolveInjury(map,true,1,0);
            medic.Assist(map,p);
            int tick=0;
            while (tick<Laws.PressureTicks(true)+2) { p.Step(map,++tick); medic.Step(map,tick); }
            int loss=p.Bleeding;
            Require(loss==Laws.PressureTicks(true) && !p.BleedingAt(tick),"Medic failed to stop the loss");
            p.Step(map,++tick);
            p.Step(map,++tick);
            medic.Step(map,tick);
            Require(p.Bleeding>loss && p.BleedingAt(tick),"Interrupted aid kept the old pressure");
        }

        static void SelfAid()
        {
            var map=new Battlefield(CheckTerrain.Flat());
            var team=new Section(0,1,Role.Line,"Watch",map.Size.Center,-1,map,0);
            var p=team.People.First(person=>person.Kit.Carried==Special.Dressing);
            p.ResolveInjury(map,false,1,0);
            int ticks=Mathf.CeilToInt(120*47f/(39*Laws.WoundClock*Skirmish.Step));
            for (int tick=1;tick<ticks;tick++) p.Step(map,tick);
            Require(p.Health==Condition.Injured && p.Aid>0 && !p.Kit.Spent,"Self care ended early");
            p.Step(map,ticks);
            Require(p.Health==Condition.Fit && p.Kit.Spent,"A walking casualty did not use his dressing");

            // Hit in an arm or a leg with no gun to crawl from, he stops the bleeding himself and lies until somebody comes.
            var down=team.People.First(x=>x!=p && Laws.WoundSite(unchecked((int)team.Luck)+x.Slot,1)!=Laws.Wound.Junction);
            down.ResolveInjury(map,true,1,0);
            int tied=Mathf.CeilToInt((Laws.RefreshSeconds+Laws.AidSeconds(down.WoundSite,Condition.Unable,false,true))/Skirmish.Step)+1;
            for (int tick=1;tick<=down.AidDeadline+tied;tick++) down.Step(map,tick);
            Require(down.Health==Condition.Unable && !down.BleedingAt(down.AidDeadline+tied) && down.Bleeding<=tied,
                $"A man left alone with a {down.WoundSite} wound: {down.Health} after losing {down.Bleeding} of {down.AidDeadline} ticks");
        }

        static void BledOut()
        {
            foreach (bool atOnce in new[]{true,false})
            {
                var game=CheckTerrain.Flat().Duel();
                var at=game.Map.Size.Center;
                var gunner=game.StageCheck(-1,Role.Line,at+Vector2.right*150).Leader;
                gunner.Team.HoldFire=true;
                var squad=game.StageCheck(1,Role.Line,at);
                var round=new HitSource(gunner,Weapon.Machinegun,default,default);
                // A limb a man stops bleeding himself, so those who bleed to death are hit where he can't.
                foreach (var p in squad.People) p.ResolveInjury(game.Map,true,atOnce || Laws.WoundSite(unchecked((int)p.Team.Luck)+p.Slot,1)!=Laws.Wound.Junction?0:1,game.Ticks,source:round);
                Dispatch Report() => game.OwnDesk.Log.FirstOrDefault(d=>d.Kind==DeskUpdate.SquadLost && d.Unit==squad.Id);
                int end=game.Ticks+squad.People.Max(p=>p.AidDeadline)+600;
                while (game.Ticks<end && Report().Cause==null) game.Tick();
                string text=Report().Cause?.Text ?? "nothing";
                Require(text.StartsWith("Bled out, wounded by machine gun")!=atOnce && text.Contains("achine gun"),
                    $"A squad {(atOnce?"killed at once":"that bled to death")} was reported as: {text}");
            }
        }

        static void RescueCredit()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var patient=game.StageCheck(1,Role.Line,at).People[2];
            var medic=game.StageCheck(1,Role.Medic,patient.Position).Leader;
            patient.Wound(true,0);
            medic.Assist(game.Map,patient,patient.Position+Vector2.up*5);
            // The carry on top of the care his wound takes.
            int tick=0,limit=CheckLuck.CareTicks(patient,true)+200;
            for (;tick<limit && patient.Health!=Condition.Fit;tick++) medic.Step(game.Map,tick);
            var save=game.BattleEvents.Single(e=>e.Kind==BattleOutcome.Saved);
            Require(patient.Health==Condition.Fit && save.Victim.Key==patient.Key && save.Actor.Key==medic.Key &&
                save.Cause==BattleCause.Evacuation,"A completed carry and treatment must save one man once");

            // A second, unrelated wound can earn a new rescue. A light wound cannot.
            patient.Wound(true,tick);
            medic.LastOrder=medic.Team.LastOrder=1;
            medic.Position=patient.Position;
            medic.Assist(game.Map,patient,tick:tick);
            for (int i=CheckLuck.CareTicks(patient,true)+20;i>0;i--) medic.Step(game.Map,++tick);
            Require(game.BattleEvents.Count(e=>e.Kind==BattleOutcome.Saved && e.Actor.Key==medic.Key &&
                e.Victim.Key==patient.Key)==2 && game.BattleEvents[^1].Cause==BattleCause.Treatment,
                "Field aid missed a fresh injury or counted the second dose");
            game.DeclareWinner(1);
            var armies=new BattleReport(game).Armies;
            Require(armies[0].Soldier?.Actor.Key==medic.Key && armies[0].Soldier.Saved==2 && armies[0].Vehicle==null &&
                armies[1].Soldier==null,"The report split a medic, invented a crew or a deed for the other army");

            // A mate without a bag saves him too, and the desk hears that he will live.
            game=CheckTerrain.Flat().Duel();
            var mates=game.StageCheck(1,Role.Line,at);
            var hurt=mates.People[2];
            game.AdvanceTicks(Production.TicksPerSecond*5);
            hurt.Wound(true,game.Ticks);
            Require(game.AdvanceUntil(CheckLuck.CareTicks(hurt,false)+600,()=>hurt.Health==Condition.Injured) &&
                game.BattleEvents.Count(e=>e.Kind==BattleOutcome.Saved && e.Victim.Key==hurt.Key && e.Actor.Unit==mates.Id)==1,
                "A mate's dressing saved nobody");
            Require(game.AdvanceUntil(400,()=>game.OwnDesk.Log.Any(d=>d.Text.EndsWith(" will live"))),"Nobody told the desk he will live");

            game=CheckTerrain.Flat().Duel();
            var truck=game.StageCheck(1,Role.Ambulance,at+Vector2.up*200);
            var unit=game.StageCheck(1,Role.Line,truck.Position+Vector2.right*6);
            unit.People[1].Wound(true,game.Ticks);
            unit.People[2].Wound(false,game.Ticks);
            for (int i=CheckLuck.CareTicks(unit.People[1],true)+CheckLuck.CareTicks(unit.People[2],true)+100;i>0;i--) game.Tick();
            Require(game.BattleEvents.Count(e=>e.Kind==BattleOutcome.Saved)==1 &&
                game.BattleEvents.Any(e=>e.Kind==BattleOutcome.Saved && e.Actor.Unit==truck.Id &&
                    e.Victim.Key==unit.People[1].Key && e.Cause==BattleCause.Treatment),"Ambulance missed a rescue or credited a walking wound");
        }

        static void Explosives(Vale vale)
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true,supplies:500);
            var game=new Skirmish(CheckTerrain.Flat(),rules);
            var at=game.Map.Size.Center;
            var engineer=game.StageCheck(1,Role.Engineer,at-Vector2.right*13);
            var layer=engineer.Leader;
            Require(game.Mines.Order(game.Groups[engineer.Id],FieldOp.IED,at,true)==null,"Lay charge");
            while (game.Mines.Working(game.Groups[engineer.Id])) game.Tick();
            layer.ResolveInjury(game.Map,true,0,game.Ticks);
            var hauler=game.StageCheck(1,Role.Hauler,at).Leader;
            Require(game.Mines.Order(game.Groups[0],FieldOp.Trigger,at,true)==null,"Trigger charge after losing the layer");
            game.AdvanceTicks(2*Production.TicksPerSecond);
            Require(game.BattleEvents.Any(e=>e.Cause==BattleCause.IED && e.Victim.Key==hauler.Key &&
                e.Actor.Key==layer.Key && e.Actor.Name==layer.Name && e.Kind==BattleOutcome.VehicleDestroyed),
                "The trigger or replacement inherited the dead layer's charge");
            Require(hauler.ImpactWeapon==Weapon.Cannon,"The charge left an unburnt hull");

            foreach (bool beside in new[]{false,true})
            {
                game=new Skirmish(CheckTerrain.Flat(),rules);
                engineer=game.StageCheck(1,Role.Engineer,at-Vector2.right*13);
                Require(game.Mines.Order(game.Groups[engineer.Id],FieldOp.IED,at,true)==null,"Lay roadside charge");
                while (game.Mines.Working(game.Groups[engineer.Id])) game.Tick();
                var (vehicle,card)=game.Stage(1,Role.AFV,beside ? at+Vector2.up*3 : at);
                var carrier=vehicle.Leader;
                carrier.Facing=Vector2.right;
                Require(game.Mines.Order(game.Groups[0],FieldOp.Trigger,at,true)==null,"Trigger by carrier");
                game.AdvanceTicks(2*Production.TicksPerSecond);
                Require(carrier.Mobile && carrier.Injuries==3 && carrier.Crew.Disabled!=beside,
                    "The charge should damage both carriers but stop only the one directly above it");
                if (beside) continue;
                Require(VehicleCrew.WheelIndex(carrier.Crew.Drive)>=0 && carrier.Team.Response=="Wheel broken",
                    "The carrier lost its cab instead of a wheel");
                var (_,crew)=game.Stage(1,Role.Engineer,at+Vector2.up*6);
                Require(!game.Move(card,at+Vector2.up*30) &&
                    game.AdvanceUntil(400,()=>card.Disabled && game.Engineering.Repair(crew,at,false)==null),
                    "The carrier could still move or the engineers never heard about its wheel");
                Require(game.Engineering.Repair(crew,at,true)==null &&
                    game.AdvanceUntil(1000,()=>!carrier.Crew.Disabled) && carrier.Injuries==2 &&
                    game.AdvanceUntil(100,()=>!card.Disabled) && game.Move(card,at+Vector2.up*30),
                    "The first repair did not put the carrier back on the road");
            }

            game=new Skirmish(CheckTerrain.Flat(),rules);
            engineer=game.StageCheck(1,Role.Engineer,at-Vector2.right*13);
            Require(game.Mines.Order(game.Groups[engineer.Id],FieldOp.AP,at,true)==null,"Lay AP field");
            while (game.Mines.Working(game.Groups[engineer.Id])) game.Tick();
            var crossing=game.StageCheck(1,Role.Line,at+Vector2.right*12);
            Require(game.DirectedMove(game.Groups[crossing.Id],at)==null,"Cross a friendly AP field");
            int end=game.Ticks+300;
            Require(game.AdvanceUntil(300,()=>game.AllGrenades.Count!=0),"No AP burst");
            var small=game.AllGrenades.Single();
            Require(small.Cause==BattleCause.APMine && FieldEffects.GroundBurst(small)==BlastCharge.Grenade,
                "The AP mine played a heavy ground burst");
            game.AdvanceTicks(end-game.Ticks);
            Require(game.BattleEvents.Any(e=>e.Cause==BattleCause.APMine && e.Actor.Unit==engineer.Id &&
                e.Victim.Unit==crossing.Id),"AP mine lost its layer");

            foreach (var role in new[]{Role.Mortar,Role.Sokol})
            {
                game=new Skirmish(CheckTerrain.Flat(),rules);
                var gun=game.StageCheck(1,role,at-Vector2.right*100).Leader;
                var victims=game.StageCheck(-1,Role.Line,at);
                game.QueueShell(gun.Team,new FireMission { Effect=true },gun.Position.World(1),at,4,true,false);
                gun.ResolveInjury(game.Map,true,0,0);
                game.AdvanceTicks(4);
                var cause=role==Role.Mortar ? BattleCause.Mortar : BattleCause.Artillery;
                Require(game.BattleEvents.Any(e=>e.Cause==cause && e.Actor.Key==gun.Key && e.Actor.Role==role &&
                    e.Victim.Unit==victims.Id && e.Victim.Side==-1 && e.Tick==4),"No credit for the original "+role);
            }

            game=new Skirmish(CheckTerrain.Flat(),rules);
            var thrower=game.StageCheck(1,Role.Line,at-Vector2.right*14).People[2];
            var target=game.StageCheck(-1,Role.Hauler,at);
            game.LaunchGrenade(thrower,target.Leader,target.Position);
            game.AdvanceTicks(Grenade.Life-1);
            CheckLuck.Next(target.Leader,.05f); // The burst hurts them. Now and then it doesn't.
            game.AdvanceTicks(1);
            Require(game.BattleEvents.Any(e=>e.Cause==BattleCause.Grenade && e.Actor.Key==thrower.Key &&
                e.Victim.Unit==target.Id && e.Victim.Side==-1),"Grenade lost its thrower");

            game=new Skirmish(CheckTerrain.Flat(),rules);
            var post=game.Company.Yard+Vector2.right*200;
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=post,End=post });
            var site=game.Company.Sites[^1];
            Require(game.Wait(()=>site.Truck!=null,2),"No truck of its own");
            var truck=site.Truck;
            var tube=game.StageCheck(-1,Role.Mortar,post+Vector2.right*80);
            for (int round=0;round<8 && !truck.Wiped;round++)
            {
                game.QueueShell(tube,new FireMission { Effect=true },tube.Position.World(1),truck.Position,2,false,true);
                CheckLuck.Next(truck.Leader,.05f);
                game.AdvanceTicks(2);
            }
            Require(truck.Wiped && game.BattleEvents.Any(e=>e.Kind==BattleOutcome.VehicleDestroyed &&
                e.Actor.Key==tube.Leader.Key && e.Victim.Unit==truck.Id && e.Victim.Side==1),"Uncredited delivery truck");
            game.DeclareWinner(-1);
            var report=new BattleReport(game);
            Require(report.Hits.Count==1,"The report lost the base's truck");
            var hit=game.BattleEvents.Single(e=>e.Kind==BattleOutcome.VehicleDestroyed && e.Victim.Unit==truck.Id && e.Victim.Side==1);
            Require(report.Marks.Any(m=>m.lost && m.side==1 && m.tick==hit.Tick && m.at==truck.Position && m.cause=="Mortar"),
                "Replay should name the mortar and go to the truck when it was destroyed, even before the radio confirms it");

            game=new Skirmish(vale,rules);
            var span=game.Bridges[0];
            var unit=game.StageCheck(1,Role.Line,span.A-span.Axis*2);
            Require(game.DemolishOrder(game.Groups[unit.Id],span.Center,true)==null,"Wire bridge");
            var driving=game.StageCheck(1,Role.Hauler,span.Charge.Ground()).Leader;
            game.AdvanceTicks(span.Fuse);
            Require(game.BattleEvents.Any(e=>e.Cause==BattleCause.Demolition && e.Actor.Unit==unit.Id &&
                e.Victim.Key==driving.Key),"Bridge charge lost its owner");
        }

        public static void Run(Vale vale)
        {
            WoundLaw();
            LastChance(false);
            LastChance(true);
            BrokenPressure();
            SelfAid();
            Casualties();
            BledOut();
            RescueCredit();
            Explosives(vale);
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,teamCount:3,aiMask:0));
            var target=game.Teams(-1)[0].Leader;
            var crew=game.StageCheck(1,Role.Mortar,Vector2.Lerp(game.Company.Yard,target.Position,.7f));
            int before=crew.Leader.Experience;
            void Fire() => game.QueueShell(crew,new FireMission { Effect=true },crew.Position.World(1),
                target.Position,120,true,false);
            Fire();
            game.Tick();
            Require(crew.Leader.Experience==before,"Blind fire trained the crew");
            game.Headquarters.Receive(new Sighting(target,game.Ticks,"Scout"),game.Ticks);
            Fire();
            game.Tick();
            Require(crew.Leader.Experience>before,"Plotted fire on a reported enemy gave no experience");

            foreach (var force in game.Armies)
            {
                int side=force.Side;
                var unit=game.Teams(side)[0];
                var group=game.Desk(side).Units[unit.Id];
                var radio=game.RadioFor(side);
                var leader=unit.Leader;
                var near=unit.People[1];
                var far=unit.People[2];
                var down=unit.People[3];
                near.Position=leader.Position+Vector2.right;
                far.Position=leader.Position+Vector2.right*(Radio.VoiceReach+1);
                down.Health=Condition.Unable;
                leader.Experience=ServiceRecord.VeteranXP-1;
                near.Experience=Person.FieldExperienceLimit-1;
                int apart=far.Experience, hurt=down.Experience;
                var camp=leader.Position+Vector2.up*240;
                int delay=Radio.Delay(unit,camp,false);
                int tick=game.Ticks;
                void Relay(Person subject)
                {
                    leader.See(subject,tick);
                    radio.Share(leader,leader.DirectReport,false);
                    radio.Advance(tick+=24);
                }
                Relay(near);
                Require(leader.Experience<ServiceRecord.VeteranXP,"Friendly contact earned a promotion");
                var enemy=game.Teams(side==1 ? 2 : 1)[1];
                Relay(enemy.Leader);
                int earned=leader.Experience;
                Require(earned>=ServiceRecord.VeteranXP && Radio.Delay(unit,camp,false)<delay &&
                    near.Experience==Person.FieldExperienceLimit && far.Experience==apart && down.Experience==hurt,
                    $"Field credit or veteran command failed for {force.Faction}");
                Require(group.Reports[0].Experience<ServiceRecord.VeteranXP,"Promotion outran the roll call");
                Relay(enemy.People[1]);
                Require(leader.Experience==earned,"Multiple contacts stacked in one engagement");
                radio.Report(unit,false);
                radio.Advance(tick+=100);
                Require(group.Reports[0].Experience==earned && group.Service[0].Latest.What==Milestone.Promoted,
                    "Reported promotion missing from the service record");
                down.ReceiveAid(1);
                down.Position=near.Position;
                tick=leader.NextFieldExperience;
                radio.Advance(tick);
                Relay(enemy.People[2]);
                Require(leader.Experience>earned && down.Experience>hurt && near.Experience==Person.FieldExperienceLimit,
                    "Recovered squadmate missed the next contact or the field cap failed");
                leader.Health=near.Health=Condition.Unable;
                Require(Radio.Delay(unit,camp,false)>=delay,"Incapacitated veterans still ran the radio");

                var driver=game.Teams(side)[2].Leader;
                int prior=driver.Experience;
                driver.See(enemy.People[3],tick);
                radio.Share(driver,driver.DirectReport,false);
                radio.Advance(tick+24);
                Require(driver.Experience>prior,"A vehicle crew could not earn experience");
            }
        }
    }
}
