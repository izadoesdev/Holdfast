using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    static class CaptureChecks
    {
        static void TruckStation(Vale vale)
        {
            var game=vale.Duel();
            var at=game.OpenField(Vector2.right,p=>!game.Map.OnRoad(p) && game.Map.Routes.Free(p,Travel.Wheel),
                district:true);
            var truck=game.StageCheck(1,Role.Hauler,at);
            var crew=game.StageCheck(1,Role.Line,at+Vector2.up*6);
            var rival=game.StageCheck(-1,Role.Hauler,at+Vector2.right*80);
            Require(!game.MobileRelay(crew),"a cargo truck had a field station before capture");
            truck.InheritVehicle(rival);
            Require(game.FieldStation(truck) && game.MobileRelay(crew),"the captured truck lost its field station");
            truck.Reserve=0;
            Require(!game.MobileRelay(crew),"a captured truck kept the radio running on empty");
        }

        static void DisabledArmor()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var hull=game.StageCheck(-1,Role.AFV,at);
            var (crew,unit)=game.Stage(1,Role.Line,at-Vector2.right*18);
            hull.HoldFire=crew.HoldFire=true;
            game.StageStop(hull);
            game.Company.Supplies+=Skirmish.CaptureCost(hull.Stats,hull.Equipment);
            game.Company.Personnel+=hull.CrewSize;
            game.AdvanceTicks(90);
            Require(game.CaptureOrder(unit,at,true)==null && game.Wait(()=>game.Company.Claims.Count==1 &&
                game.Company.Claims[0].Progress>0,30),"a quiet disabled hull kept its own capture party away");
            int secured=game.Company.Claims[0].Progress;
            hull.Leader.FireUntil=game.Ticks+Production.TicksPerSecond;
            game.AdvanceTicks(Production.TicksPerSecond);
            Require(game.Company.Claims.Count==1 && game.Company.Claims[0].Progress==secured,
                "the party ignored fire from the hull it was taking");
            Require(game.Wait(()=>hull.Wiped,30) && game.Company.Claims.Count==0,"capture never resumed after fire stopped");
        }

        static void DisabledTruck()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var truck=game.StageCheck(-1,Role.Hauler,at);
            var (crew,unit)=game.Stage(1,Role.Line,at-Vector2.right*9);
            var point=at.World(1);
            for (int i=0;i<5;i++)
                game.Impact(new Shot(point-Vector3.right*40,point,1,game.Ticks,true,true,Weapon.Rifle,Strike.Armor),
                    truck.Leader,null,false);
            int count=game.Rival.Count;
            game.Company.Personnel=truck.Stats.Personnel;
            game.Company.Supplies=Skirmish.CaptureCost(truck.Stats,game.Of(truck.EquipmentSide).Faction);
            Require(!truck.Wiped && game.CaptureOrder(unit,at,true)==null,"disabled truck unavailable for capture");
            game.AdvanceUntil(500,()=>truck.Wiped);
            var captured=game.Teams(1)[^1];
            Require(truck.Wiped && game.Rival.Count==count-1 && captured.Role==Role.Hauler &&
                captured.Leader.Crew.Disabled && captured.Leader.Crew.Wounds==0 && captured.Leader.RepairPoints==1 &&
                !game.Move(game.Groups[captured.Id],at+Vector2.right*30) && game.CaptureOrder(unit,at,false)!=null,
                "recrewing fixed the cab, kept old wounds or duplicated a truck");
            // Its crew was thrown out and replaced in one tick. Their army last knew the truck here.
            game.Viewer=-1;
            game.AdvanceTicks(2);
            var known=game.FriendlyMotion(game.OwnGroups[truck.Id],0,1);
            Require(!known.Recovered && known.Disabled && known.Position==truck.Position,"the owner's picture lost the truck");
        }

        // A truck taken with its load drives to the yard by itself, and the load shows on the counter. An empty one brings nothing.
        static void LoadHome()
        {
            foreach (bool loaded in new[]{true,false})
            {
                var game=CheckTerrain.Flat().Duel();
                var at=game.Company.Yard+new Vector2(game.Company.Ahead*120,0);
                var truck=game.StageCheck(-1,Role.Hauler,at);
                truck.Reserve=loaded ? truck.Capacity : 0;
                int stores=truck.Reserve;
                var (_,unit)=game.Stage(1,Role.Line,at-Vector2.right*9);
                game.AbandonVehicle(truck.Leader);
                game.Company.Personnel=truck.Stats.Personnel;
                game.Company.Supplies=Skirmish.CaptureCost(truck.Stats,game.Rival.Faction);
                Require(game.CaptureOrder(unit,at,true)==null && game.Wait(()=>game.Company.Claims.Count==0,60),"the truck was never taken");
                var taken=game.Teams(1)[^1];
                Require(taken.Role==Role.Hauler && taken.Loot==stores,"the load changed hands without its truck");
                var log=game.Headquarters.Log;
                // The squad that took it fills up from the truck first, so it can be a little less than a full load.
                int paid=0;
                bool home=game.Wait(()=>(paid=log.Find(e=>e.Text.Contains("captured load")).Load?.Supplies ?? 0)>0,120);
                int whole=Skirmish.Shipment*stores/Skirmish.Load;
                Require(home==loaded && paid<=whole && 2*paid>=whole && taken.Loot==0,
                    $"loaded {loaded}: paid {paid} of {whole} for {stores}, {taken.Loot} still aboard {Vector2.Distance(taken.Position,game.Company.Yard):F0} m from the yard");
            }
        }

        // The walk wears a squad out. They get their breath back beside the vehicle and finish the job.
        static void WornOut()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var truck=game.StageCheck(-1,Role.Hauler,at);
            truck.Leader.Crew.Disabled=true;
            var crew=game.StageCheck(1,Role.Line,at-Vector2.right*9);
            game.Company.Personnel=truck.Stats.Personnel;
            game.Company.Supplies=Skirmish.CaptureCost(truck.Stats,game.Rival.Faction);
            game.Tick();
            Require(game.CaptureOrder(game.Groups[crew.Id],at,true)==null,"disabled truck unavailable for a tired squad");
            for (int i=1;i<crew.People.Length;i++)
            {
                crew.People[i].Health=Condition.Exhausted;
                crew.People[i].Fatigue=.95f;
            }
            game.Tick();
            Require(!truck.Wiped && !Town.CanHold(crew.People[1]),"nobody was out of breath");
            Require(game.Wait(()=>crew.People[1].Health==Condition.Fit,180),"exhausted crew never recovered");
            Require(game.Wait(()=>truck.Wiped,60) && game.Teams(1)[^1].Role==Role.Hauler,
                "gave up the vehicle because the walk tired them");
        }

        // From behind, the squad stops at the tailgate of the longest vehicle. Its places round the door
        // change with every order, and it stands farther apart after shelling.
        static void EverySide()
        {
            for (int orders=0;orders<4;orders++)
            foreach (float spacing in new[]{0f,1f})
            foreach (var role in new[]{Role.Hauler,Role.Tank})
            foreach (var hands in new[]{Role.Line,Role.Engineer})
                for (int angle=0;angle<360;angle+=60)
                {
                    var game=CheckTerrain.Flat().Duel();
                    var at=game.Map.Size.Center;
                    var hull=game.StageCheck(-1,role,at);
                    hull.Leader.Facing=Vector2.right;
                    float turn=angle*Mathf.Deg2Rad;
                    var crew=game.StageCheck(1,hands,at+new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*15);
                    crew.Spacing=spacing;
                    game.Company.Personnel+=hull.CrewSize;
                    game.Company.Supplies+=Skirmish.CaptureCost(hull.Stats,hull.Equipment);
                    game.Tick();
                    game.AbandonVehicle(hull.Leader);
                    for (int i=0;i<orders;i++) game.Stop(game.Groups[crew.Id]);
                    game.Tick();
                    Require(game.CaptureOrder(game.Groups[crew.Id],at,true)==null,$"{role} refused to {hands} at {angle} degrees");
                    // A step beside the vehicle for a clear shot is fine.
                    bool Strolls(Person p) => p.OnLocalStep && (p.Goal-p.Position).sqrMagnitude>Skirmish.SideStep*Skirmish.SideStep;
                    Require(game.Wait(()=>
                        {
                            Require(crew.Claim==null || !Array.Exists(crew.People,Strolls),
                                $"{hands} from {angle} degrees, order {orders}, left the {role} for a look round");
                            return hull.Leader.Scrapped;
                        },32+Skirmish.CaptureTicks(hull.Vehicle)/Production.TicksPerSecond),
                        $"{hands} from {angle} degrees, spacing {spacing}, order {orders}, stood at the {role} without securing it");
                }
        }

        // A transport helicopter that changes hands keeps its own cabin, however many seats the captor's own type has. It
        // fills up to the last whole squad and flies off with everybody.
        static void Cabins()
        {
            var armies=new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns};
            foreach (var captor in armies)
            foreach (var builder in armies)
            {
                if (captor==builder) continue;
                string what=$"{captor} in a helicopter of {builder}";
                var game=CheckTerrain.Flat().Duel(captor,builder);
                var at=game.Map.Size.Center;
                var hull=game.StageCheck(-1,Role.BlackHawk,at);
                var crew=game.StageCheck(1,Role.Line,at-Vector2.right*12);
                game.Company.Personnel+=hull.CrewSize;
                game.Company.Supplies+=Skirmish.CaptureCost(hull.Stats,hull.Equipment);
                game.Tick();
                // The seats are the question here, so its crew is gone already.
                hull.CrewOut=true;
                game.AbandonVehicle(hull.Leader);
                game.Tick();
                Require(game.CaptureOrder(game.Groups[crew.Id],at,true)==null && game.Wait(()=>hull.Leader.Scrapped,40),what+": not taken");
                var taken=game.Teams(1)[^1];
                var unit=game.Desk(1).Units[taken.Id];
                var riders=new List<Section>();
                for (int free=unit.Seats;free>=crew.People.Length;free-=crew.People.Length)
                {
                    var squad=game.StageCheck(1,Role.Line,at+new Vector2(16+5*riders.Count,riders.Count%2*8-4));
                    Require(game.Board(game.Desk(1).Units[squad.Id],unit)==null,$"{what}: squad {riders.Count+1} refused, {free} seats left");
                    riders.Add(squad);
                }
                Require(riders.Count>0 && game.Wait(()=>riders.TrueForAll(s=>s.Riding==taken),120),what+": somebody stayed behind");
                Require(game.Move(unit,at+Vector2.up*120) && game.Wait(()=>taken.Leader.Airborne,60),what+": never took off");
            }
        }

        internal static void DroneOnly()
        {
            foreach (bool versus in new[]{false,true})
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:versus)) { Viewer=-1 };
                var at=game.Map.Size.Center;
                var truck=game.StageCheck(1,Role.Hauler,at);
                truck.Leader.Crew.Disabled=true;
                var pad=at+Vector2.right*350;
                var drone=game.StageCheck(-1,Role.Drone,pad);
                var squad=game.StageCheck(-1,Role.Line,pad+Vector2.up*15);
                var unit=game.OwnGroups[squad.Id];
                var camera=game.OwnGroups[drone.Id];
                game.Own.Personnel=30;
                game.Own.Supplies=300;
                var marks=new List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)>();
                game.CaptureMarks(marks);
                Require(marks.Count==0 && game.CaptureOrder(unit,at,false)!=null,"ground crew saw a distant truck");
                drone.Drone.DronePoint=at;
                camera.FlightState=DroneState.Scouting;
                uint before=game.LanFingerprint();
                game.CaptureMarks(marks);
                Require(game.DroneSees(drone,truck.Leader) && marks.Count==1 && marks[0].disabled &&
                    game.CaptureOrder(unit,at,false)==null && game.LanFingerprint()==before,
                    $"drone-only capture preview (versus {versus})");
                camera.FlightState=DroneState.Recalling;
                game.CaptureMarks(marks);
                Require(marks.Count==0 && game.CaptureOrder(unit,at,true)!=null,"recalled drone kept a capture target");
                camera.FlightState=DroneState.Scouting;
                Require(game.CaptureOrder(unit,at,true)==null,"drone-only capture order rejected");
                game.CaptureMarks(marks);
                Require(marks.Count==1 && marks[0].progress==0,"accepted capture missing from the map");
                camera.FlightState=DroneState.Recalling;
                game.CaptureMarks(marks);
                Require(marks.Count==1 && marks[0].at==at && marks[0].progress==0,
                    "recalling the drone erased the player's capture order");
            }
        }

        // One empty hull, a squad of side 1 out of sight and a rival squad beside the hull.
        sealed class LeftBehind
        {
            internal readonly Skirmish Game;
            internal readonly Section Old,Scouts,Rivals;
            readonly Vector2 at;
            readonly List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)> marks=new();
            readonly List<VisibleEnemy> contacts=new();
            internal Section Taken { get; private set; }
            bool driving;

            internal LeftBehind(bool versus,int owner,Role role)
            {
                Game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:versus));
                at=Game.Map.Size.Center;
                Old=Game.StageCheck(owner,role,at);
                Scouts=Game.StageCheck(1,Role.Line,at-Vector2.up*230);
                var hull=Old.Leader;
                hull.TurretFacing=hull.PreviousTurret=Vector2.up;
                hull.Crew.Disabled=role==Role.Hauler;
                // Its crew is long home: these scenes are about a hull nobody is near.
                Old.CrewOut=true;
                Look(owner<0);
                Game.Tick();
                if (role==Role.Hauler) Game.AbandonVehicle(hull);
                else hull.Wound(false,Game.Ticks,hull.Team.Durability-1);
                Game.AdvanceTicks(3);
                Look(false);
                Game.Tick();
                Rivals=Game.StageCheck(-1,Role.Line,at+Vector2.right*9);
                Game.Tick();
                Require(Old.Wiped && hull.HullPresent,"the crew left no hull behind");
            }

            internal void Look(bool near) => Stand(near ? 40 : 230);

            internal void Stand(float distance)
            {
                foreach (var p in Scouts.People)
                    p.Position=p.Previous=p.Goal=at-Vector2.up*distance+Vector2.right*(1.5f*p.Slot);
            }

            // The scouts go for the hull. The player's own screen checks the order first, other machines only carry it out.
            internal string Send(bool preview)
            {
                Game.Company.Personnel=30;
                Game.Company.Supplies=900;
                var unit=Game.Groups[Scouts.Id];
                return (preview ? Game.CaptureOrder(unit,at,false) : null) ?? Game.CaptureOrder(unit,at,true);
            }

            // What the player sees of the job: his stores, the crew, the slot, the mark's progress and how often the squad gave it up.
            internal (float supplies,int crew,int reserved,int jobs,int progress,int given) Job() => (Game.Company.Supplies,Game.Company.Personnel,
                Game.Company.Reserved,Game.Company.Claims.Count,marks.Count>0 ? marks[0].progress : -1,
                Game.OwnDesk.Log.FindAll(line=>line.Text.EndsWith("Capture stopped / Vehicle gone or manned again",StringComparison.Ordinal)).Count);

            internal void Take()
            {
                Game.Viewer=-1;
                Game.Own.Personnel=30;
                Game.Own.Supplies=900;
                Require(Game.CaptureOrder(Game.OwnGroups[Rivals.Id],at,true)==null,"the rival squad could not take the hull");
                Game.Viewer=1;
            }

            // The rival crew repairs the vehicle and drives off as soon as it can take an order.
            internal void Step()
            {
                Game.Tick();
                if (driving || Rivals.LastOrder==0 || !Old.Leader.Scrapped) return;
                // The computer can buy a vehicle of its own in the same moment. This one starts from where the hull stood.
                foreach (var team in Game.Teams(-1))
                    if (team!=Old && team!=Rivals && !team.Stats.Human && (team.Position-at).sqrMagnitude<4) Taken=team;
                Taken.Leader.Crew.Disabled=false;
                Game.Viewer=-1;
                driving=Game.Move(Game.OwnGroups[Taken.Id],at+Vector2.right*70);
                Game.Viewer=1;
            }

            internal bool InSight => Game.Observed(1,at);

            internal bool Sees(Person enemy)
            {
                Game.VisibleEnemies(1,contacts);
                return contacts.Exists(e => e.Key==enemy.Key);
            }

            // All that side 1 can see, hear and read about the hull. Dust a moving hull raises is in plain sight and
            // names nothing but a direction, so those calls are left out.
            internal (Motion? hull,bool marked,int seenAt,bool live,int unseen,int log) Picture()
            {
                Motion? hull=null;
                if (Old.Side==1) { var pose=Game.FriendlyMotion(Game.Groups[Old.Id],0,1); if (!pose.Recovered) hull=pose; }
                else foreach (var wreck in Game.WitnessedWrecks) if (wreck.Key==Old.Leader.Key) hull=wreck.Motion;
                Game.CaptureMarks(marks);
                int mark=marks.FindIndex(mark => mark.at==at);
                int log=0;
                foreach (var line in Game.OwnDesk.Log) if (!line.Text.Contains("Dust to the")) log++;
                return (hull,mark>=0,mark<0 ? -1 : marks[mark].seenAt,Sees(Old.Leader),Game.UnseenLosses,log);
            }
        }

        static void RememberedTruck(int owner)
        {
            var field=new LeftBehind(true,owner,Role.Hauler);
            var hull=field.Old.Leader;
            var at=hull.Position;
            var marks=new List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)>();
            hull.Position=hull.Previous=hull.Goal=at+Vector2.right*15;
            hull.Crew.Disabled=false;
            field.Step();
            field.Game.CaptureMarks(marks);
            Require(marks.Count==1 && marks[0].at==at && marks[0].disabled && marks[0].seenAt>0,
                "a remembered mark followed an unseen truck or revealed a repair");
            field.Look(true);
            field.Step();
            field.Game.CaptureMarks(marks);
            Require(marks.Count==1 && marks[0].at==hull.Position && !marks[0].disabled && marks[0].seenAt==0,
                "a fresh look did not update the remembered truck");
            field.Look(false);
            field.Step();
            hull.Position=hull.Previous=hull.Goal=at+Vector2.right*250;
            field.Look(true);
            field.Step();
            field.Game.CaptureMarks(marks);
            Require(marks.Count==0,"a look at the empty spot left a capture mark");
        }

        // An empty hull stays in the picture as this army last saw it. Taking it out of sight changes nothing
        // there. The next look at the spot puts it right in the same tick.
        internal static void LastSeen()
        {
            foreach (bool versus in new[]{false,true})
            foreach (int owner in new[]{1,-1})
            foreach (var role in new[]{Role.Hauler,Role.IFV})
            {
                string name=$" ({(owner>0 ? "own" : "enemy")} {role}, versus {versus})";
                // The match on screen, the same match with nobody looking, and one where the hull is left alone.
                var seen=new LeftBehind(versus,owner,role);
                var blind=new LeftBehind(versus,owner,role);
                var alone=new LeftBehind(versus,owner,role);
                var first=seen.Picture();
                Require(first.hull is { Dead:false, Health:Condition.Unable } left && left.Position==seen.Old.Position &&
                    left.TurretFacing==seen.Old.Leader.TurretFacing && Vector2.Angle(left.TurretFacing,left.Facing)>30 &&
                    left.Disabled==(role==Role.Hauler) && left.Loaded==(role==Role.Hauler) &&
                    first.marked && !first.live && !seen.Sees(seen.Rivals.Leader),"the hull vanished with its crew"+name);
                Require(first.seenAt>0 && first.seenAt<seen.Game.Ticks,$"wrong time of the last look, tick {first.seenAt} of {seen.Game.Ticks}"+name);
                seen.Take();
                blind.Take();
                for (int i=0;i<32*Production.TicksPerSecond+Skirmish.CaptureTicks(seen.Old.Vehicle) && !(seen.Taken?.Position.x>seen.Old.Position.x+40);i++)
                {
                    seen.Step();
                    blind.Step();
                    alone.Step();
                    Require(seen.Picture().Equals(alone.Picture()),"the picture gave away what the enemy did"+name);
                    Require(seen.Game.LanFingerprint()==blind.Game.LanFingerprint() &&
                        seen.Game.StateHash()==blind.Game.StateHash(),"looking changed the match"+name);
                }
                Require(seen.Taken!=null && alone.Taken==null && seen.Picture().hull.Equals(first.hull),$"nobody took the hull, or it changed{name} at {seen.Game.Ticks}, {seen.Rivals.PausedFor}, crew {seen.Rivals.Position}, door {seen.Rivals.Destination}, claim {seen.Rivals.Claim?.Progress}, taken {seen.Taken!=null}");
                Require(seen.Picture().seenAt==first.seenAt,"the memory got younger with nobody looking"+name);
                Require(blind.Picture().Equals(seen.Picture()),"a joined match starts without the hull"+name);
                foreach (var game in new[]{seen,blind,alone})
                {
                    game.Look(true);
                    // The crew can put smoke between itself and the scouts. The first of them to see the spot puts the picture right.
                    game.Step();
                    for (int i=0;i<30*Production.TicksPerSecond && !game.InSight;i++) game.Step();
                    Require(game.InSight,"the scouts never got to see the spot"+name);
                    var now=game.Picture();
                    Require(now.hull.HasValue==(game==alone) && now.marked==(game==alone) && now.seenAt==(game==alone ? 0 : -1),
                        $"a look at the spot did not correct the picture, hull {now.hull.HasValue}, marked {now.marked}, last look {now.seenAt}, "+
                        $"in the {(game==seen ? "watched" : game==blind ? "unwatched" : "untouched")} match"+name);
                }
            }
        }

        // A squad can be sent to an empty hull from memory. Whether it is still there shows when somebody sees the place,
        // not in the answer, the stores or the messages before that. No other machine needs that memory.
        internal static void FromMemory()
        {
            foreach (int owner in new[]{1,-1})
            {
                string name=owner>0 ? " (own hull)" : " (enemy hull)";
                var alone=new LeftBehind(true,owner,Role.Hauler);
                var taken=new LeftBehind(true,owner,Role.Hauler);
                var host=new LeftBehind(true,owner,Role.Hauler);
                var all=new[]{alone,taken,host};
                taken.Take();
                host.Take();
                for (int i=0;i<32*Production.TicksPerSecond+Skirmish.CaptureTicks(taken.Old.Vehicle) && taken.Taken==null;i++) foreach (var game in all) game.Step();
                Require(taken.Taken!=null && alone.Taken==null,"nobody took the hull"+name);
                foreach (var game in all) game.Stand(165);
                host.Game.WitnessedWrecks.Clear();
                foreach (var game in all) Require(game.Send(preview:game!=host)==null,"no squad could be sent from memory"+name);
                var sent=taken.Job();
                for (int i=0;taken.Picture().hull.HasValue;i++)
                {
                    alone.Picture();
                    Require(sent.jobs==1 && taken.Job().Equals(alone.Job()),$"the job gave away that the hull was taken, {taken.Job()} against {alone.Job()}"+name);
                    Require(i<40*Production.TicksPerSecond,"the squad never saw the place"+name);
                    foreach (var game in all) game.Step();
                    Require(taken.Game.StateHash()==host.Game.StateHash(),"the order depends on what one machine remembers"+name);
                }
                alone.Picture();
                var there=alone.Job();
                Require(there.jobs==1 && there.given==0 && taken.Job().Equals((there.supplies+900-sent.supplies,there.crew+30-sent.crew,0,0,-1,1)),
                    $"the squad saw the empty place and {taken.Job()}, beside the hull {there}"+name);
            }
            var field=new LeftBehind(true,-1,Role.Hauler);
            var unseen=field.Game.StageCheck(-1,Role.Hauler,field.Old.Position+Vector2.right*60);
            field.Game.AbandonVehicle(unseen.Leader);
            field.Step();
            field.Game.Company.Personnel=30;
            field.Game.Company.Supplies=900;
            string Answer(Vector2 point) => field.Game.CaptureOrder(field.Game.Groups[field.Scouts.Id],point,false);
            Require(Answer(field.Old.Position)==null && Answer(unseen.Position) is string nothing && nothing==Answer(unseen.Position+Vector2.right*60),
                "the preview gave away a hull nobody had seen");
            // A disabled vehicle keeps its crew. Out of sight they mend it, or have it towed.
            foreach (bool towed in new[]{false,true})
            {
                var game=new LeftBehind(true,-1,Role.Hauler);
                var truck=game.Game.StageCheck(-1,Role.Hauler,game.Old.Position+Vector2.right*20).Leader;
                truck.Crew.Disabled=true;
                game.Look(true);
                game.Step();
                game.Game.Company.Personnel=30;
                game.Game.Company.Supplies=900;
                Require(game.Game.CaptureOrder(game.Game.Groups[game.Scouts.Id],truck.Position,true)==null,"a disabled truck in sight was refused");
                game.Stand(200);
                if (towed) truck.Position=truck.Previous=truck.Goal=truck.Position+Vector2.right*15;
                else truck.Crew.Disabled=false;
                for (int i=0;i<40;i++) game.Step();
                Require(game.Game.Company.Claims.Count==1,"the job gave away what happened to the truck, towed "+towed);
                if (towed)
                {
                    var sent=game.Game.Company.Claims[0].At;
                    game.Game.Handover(1);
                    game.Game.Headquarters.ReviewPending=true;
                    game.Step();
                    var marks=game.Game.CompanyAI.Hulls;
                    Require(marks.Exists(h=>h.at==sent && h.progress>=0) && !marks.Exists(h=>h.at==truck.Position),
                        "the commander learned where the unseen truck was towed");
                    // A second observer finds the truck elsewhere without seeing the original spot.
                    truck.Position=truck.Previous=truck.Goal=sent+Vector2.right*250;
                    game.Game.StageCheck(1,Role.Line,truck.Position+Vector2.up*12);
                    game.Game.Headquarters.ReviewPending=true;
                    game.Step();
                    Require(game.Sees(truck) && game.Game.Company.Claims.Count==1 &&
                        marks.Exists(h=>h.at==sent && h.progress>=0) &&
                        !marks.Exists(h=>h.at==truck.Position && h.progress>=0),
                        "seeing the towed truck moved the squad's capture order to its new position");
                }
                game.Look(true);
                game.Step();
                Require(game.Game.Company.Claims.Count==0 && game.Game.Company.Supplies==900,"the squad went on for a truck it saw was gone, towed "+towed);
            }
        }

        static void KeepClaim(bool taken)
        {
            var field=new LeftBehind(true,1,Role.Hauler);
            var game=field.Game;
            var squad=field.Scouts;
            var at=field.Old.Position;
            field.Rivals.Safe=true;
            // An attack of two squads isn't left to one of them for a truck. With a third on its way, it can spare this one.
            game.StageCheck(1,Role.Line,game.Company.Yard);
            field.Look(true);
            game.Company.Supplies=Skirmish.CaptureCost(field.Old.Stats,game.Company.Faction);
            game.Company.Personnel=field.Old.CrewSize;
            game.Handover(1);
            Require(game.AdvanceUntil(300,()=>game.Company.Claims.Count!=0) && game.Company.Claims.Count==1 &&
                game.Company.Claims[0].Squad==game.Groups[squad.Id],
                $"the computer never sent the squad for the truck ({game.Groups[squad.Id].Task})");
            var claim=game.Company.Claims[0];
            // Lose sight before the order reaches the squad, far enough back that the rivals are gone before it sees the place again.
            // Two minutes are enough for the walk.
            const float start=230;
            field.Stand(start);
            if (taken)
            {
                field.Rivals.Safe=false;
                field.Take();
            }
            int reviews=0;
            bool rivalTookUnseen=false;
            float distance=start;
            while (game.Ticks<120*Production.TicksPerSecond && game.Company.Claims.Count!=0)
            {
                field.Step();
                if (game.Company.Claims.Count==0) break;
                Require(game.Company.Claims[0]==claim && claim.Squad.Issued==claim.Order,
                    $"the commander changed the capture order at {game.Ticks} to {claim.Squad.Task}");
                if (game.Ticks%100!=1 || field.Picture().seenAt<=0) continue;
                Require(game.CompanyAI.Hulls.Exists(h=>h.at==at && h.progress>=0),
                    "the commander forgot where it had sent the squad");
                distance=Vector2.Distance(squad.Position,at);
                rivalTookUnseen|=field.Taken!=null;
                ++reviews;
            }
            Require(reviews>=3 && distance<start,
                $"the squad failed to approach the unseen truck over {reviews} reviews");
            if (taken)
                Require(rivalTookUnseen && field.Job().given==1 && !field.Picture().marked,
                    "the claim did not end when the squad saw the empty spot");
            else Require(field.Old.Leader.Scrapped && game.Teams(1)[^1].Role==Role.Hauler && game.Company.Claims.Count==0,
                "the squad never took the truck");
        }

        // A wreck found later stays in the picture as well. Nobody heard it burn.
        internal static void FoundWreck()
        {
            var game=new LeftBehind(true,-1,Role.Hauler);
            var wreck=game.Game.StageCheck(-1,Role.Tank,game.Old.Position+Vector2.right*30).Leader;
            bool Known() => game.Game.WitnessedWrecks.Exists(w => w.Key==wreck.Key);
            wreck.Wound(false,game.Game.Ticks+1,Profile.Durability(Role.Tank));
            game.Step();
            Require(!Known() && game.Game.UnseenLosses==1,"a loss out of sight reached the picture");
            game.Look(true);
            game.Step();
            Require(Known() && !game.Game.WitnessedLoss(wreck.Key,wreck.DamageTick),"a wreck found later was missed, or burned again");
            game.Look(false);
            for (int i=0;i<40;i++) game.Step();
            Require(Known() && !game.Sees(wreck) && game.Game.UnseenLosses==1,"a wreck vanished once nobody looked at it");
        }

        // New works clear an empty hull away. Their builder knows at once, the other army when it learns of the site.
        internal static void BuiltOver()
        {
            foreach (int builder in new[]{1,-1})
            {
                var game=new LeftBehind(true,1,Role.Hauler);
                var at=game.Old.Position;
                game.Game.Complete(new Assignment { Type=Works.Clinic,Side=builder,Start=at,End=at });
                game.Step();
                Require(game.Old.Leader.Scrapped && game.Picture().hull.HasValue==(builder<0),"the hull stayed in our own tent, or the enemy's gave itself away");
                if (builder>0) continue;
                var site=game.Game.Rival.Sites[^1];
                game.Look(true);
                for (int i=0;i<200 && !site.SeenBy(1);i++) game.Step();
                game.Step();
                Require(site.SeenBy(1) && !game.Picture().hull.HasValue,"the hull stayed in the enemy's tent");
            }
            // An aid post in a house measures by its plan. A truck on the street beside it was taken, not built over.
            var street=new LeftBehind(true,1,Role.Hauler);
            street.Game.Company.Sites.Add(new Site { Type=Works.Clinic,Side=1,Position=street.Old.Position });
            street.Take();
            for (int i=0;i<40*Production.TicksPerSecond && street.Taken==null;i++) street.Step();
            street.Step();
            Require(street.Taken!=null && street.Picture().hull.HasValue,"our own aid post gave away that the truck was taken");
        }

        internal static void Run(Vale vale)
        {
            RememberedTruck(1);
            RememberedTruck(-1);
            KeepClaim(false);
            KeepClaim(true);
            LastSeen();
            FromMemory();
            FoundWreck();
            BuiltOver();
            DroneOnly();
            DisabledTruck();
            DisabledArmor();
            WornOut();
            LoadHome();
            EverySide();
            Cabins();
            TruckStation(vale);
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.FreeTowns));
            var f=game.Company;
            var at=game.OpenField(Vector2.right,p=>(p-f.Yard).sqrMagnitude>300*300 &&
                (p-game.Rival.Yard).sqrMagnitude>300*300 && game.Map.Routes.Free(p,Travel.Wheel),district:true);
            int enemyCount=game.Rival.Count;
            var old=game.StageCheck(-1,Role.IFV,at);
            // Nobody gets out of either vehicle: the count at the handover shows only the new driver.
            old.CrewOut=true;
            var hull=old.Leader;
            hull.Ammo=7;
            hull.Stations[0].Ammo=9;
            hull.Stations[0].Ready=1000;
            hull.Crew.SmokeSpent=1;
            old.Reserve=23;
            hull.Wound(false,game.Ticks,old.Durability-1);
            game.Tick();
            Require(old.Wiped && !hull.Mobile && hull.HullPresent,"critical hit left no standing hull");
            game.AbandonVehicle(hull);
            Require(game.Rival.Count==enemyCount,"crew loss retired the same vehicle twice");
            var marks=new List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)>();
            game.CaptureMarks(marks);
            Require(marks.Count==0 && game.CaptureOrder(game.Groups[0],at,true)!=null,"hidden hull exposed");

            var (squad,unit)=game.Stage(1,Role.Guard,at-Vector2.right*9);
            f.Personnel=old.Stats.Personnel;
            f.Supplies=Skirmish.CaptureCost(old.Stats,game.Rival.Faction);
            int count=f.Count,people=game.People.Count;
            for (int i=1;i<squad.People.Length;i++) squad.People[i].Health=Condition.Exhausted;
            Require(game.CaptureOrder(unit,at,true)!=null,"one fit soldier could take the vehicle");
            foreach (var p in squad.People) p.Health=Condition.Fit;
            int price=Skirmish.CaptureCost(old.Stats,game.Rival.Faction);
            // An order in training that nothing here may touch.
            f.Queue.Add(new Production(f,f.Depot) { Left=Production.TicksPerSecond*3600, Paid=true });
            uint before=game.LanFingerprint();
            Require(game.CaptureOrder(unit,at,false)==null && game.LanFingerprint()==before,"preview changed state");
            // Just enough for this vehicle.
            int others=f.Reserved;
            Require(game.CaptureOrder(unit,at,true)==null,"could not approach");
            Require(f.Reserved==others+1 && f.Personnel==0 && f.Supplies==0,"left the crew or the price for something else to take");
            Require(f.ReserveUsed==old.Stats.Personnel,"the convoy would replace a crew that may still come back");
            // The same people go to a second vehicle on what the first had set aside.
            var spare=game.StageCheck(-1,Role.Hauler,at+Vector2.right*12);
            spare.Leader.Crew.Disabled=true;
            spare.CrewOut=true;
            people=game.People.Count;
            game.Tick();
            Require(game.CaptureOrder(unit,spare.Position,true)==null && f.Reserved==others+1 &&
                f.Supplies==price-Skirmish.CaptureCost(spare.Stats,game.Rival.Faction) &&
                f.Personnel==old.Stats.Personnel-spare.Stats.Personnel,"kept paying for the vehicle it gave up");
            game.Stop(unit);
            game.AbandonVehicle(spare.Leader);
            int duration=Skirmish.CaptureTicks(old.Vehicle);
            game.AdvanceTicks(duration+60);
            // A longer claim now overlaps the first scheduled convoy.
            Require(f.Inbound.Deliveries==1,"expected one scheduled delivery");
            f.Supplies-=f.Inbound.Trip.supplies;
            f.Personnel-=f.Inbound.Trip.recruits;
            var record=game.ResidentDesk.Units[old.Id];
            Require(record.LostAt>=0 && !record.Ready && record.Wounded==0,"crewless report stayed active");
            Require(f.Count==count && f.Reserved==others && f.Personnel==old.Stats.Personnel && f.Supplies==price,
                "superseded approach charged or recruited");

            void Secure(int left)
            {
                Require(game.CaptureOrder(unit,at,true)==null,"retry refused");
                for (int i=0;i<duration+340;i++)
                {
                    game.Tick();
                    game.CaptureMarks(marks);
                    if (marks.Exists(mark => (mark.at-at).sqrMagnitude<9 && mark.progress==duration-left)) return;
                }
                throw new InvalidOperationException("Squad never secured the hatch");
            }
            Secure(100);
            // Everything else gets spent. What the job needs is already set aside.
            f.Supplies=f.Personnel=0;
            game.Stop(unit);
            for (int i=0;i<100 && squad.AwaitingOrder(unit);i++)
            {
                Require(f.Reserved>others,"gave the vehicle up before the word had arrived");
                game.Tick();
            }
            Require(f.Supplies==price && f.Personnel==old.Stats.Personnel && f.Reserved==others && f.Count==count &&
                hull.HullPresent,"lost the hull or paid for a job given up at the last moment");
            Require(f.ClaimedTicks.TryGetValue(hull.Key,out int saved) && saved>=duration-100 &&
                game.CaptureQuote(unit,at) is { } quote && quote.stats==old.Stats.Issue && quote.equipment==old.Equipment &&
                quote.seconds==game.FieldTime(unit,FieldOp.Capture,at) &&
                game.FieldTime(unit,FieldOp.Capture,at)==Mathf.CeilToInt((duration-saved)*Skirmish.Step),
                "the new crew was quoted for work already done");
            Secure(1);
            f.Supplies=f.Personnel=0;
            game.Viewer=-1;
            var kept=game.FriendlyMotion(record,0,1);
            Require(!kept.Recovered && kept.Position==hull.Position,"the hull vanished with its crew");
            game.Tick();
            Require(game.FriendlyMotion(record,0,1).Equals(kept),"the former crew saw who took the hull");
            var captured=game.Teams(1)[^1];
            var driver=captured.Leader;
            Require(f.Count==count+1 && f.Reserved==others && f.ReserveUsed==0 && f.Supplies==0,"wrong charge at handover");
            f.Queue.Clear();
            Require(game.People.Count==people+1 && game.People[hull.Key]==hull && game.People[driver.Key]==driver &&
                game.Teams(-1)[old.Id]==old && captured.Side==1 && driver.Mobile && !hull.HullPresent,
                $"identity reused or old hull still obstructing, {game.People.Count-people} new people");
            var report=game.Groups[captured.Id].Reports[0];
            Require(game.Groups[captured.Id].Seats==7 && captured.CrewSize==3 && f.UnitPersonnel(Role.IFV)==4 &&
                old.Stats.SeatsFor(f.Faction)==6,"captured IFV changed its crew or seats to the local conversion");
            Require(captured.Vehicle==old.Vehicle && game.EquipmentSide(driver.Key)==old.Side &&
                captured.Call.StartsWith(old.Stats.OrderName(game.Rival.Faction)+" ",StringComparison.Ordinal) &&
                game.EquipmentFaction(game.Groups[captured.Id])==game.Rival.Faction &&
                game.ContactSide(driver.Key)==captured.Side && game.ContactSide(hull.Key)==old.Side,
                "recrewing changed the chassis or attached the icon to its former owner");
            Require(hull.Stations==null && driver.Stations[0].Ammo==9 && driver.Stations[0].Ready==1000 &&
                driver.Crew.SmokeSpent==1,"capture replenished, duplicated or reset a weapon");
            Require(report.Ammo==7 && report.Reserve==23 && report.Injuries==hull.Injuries &&
                driver.Ammo==7 && captured.Reserve==23 && old.Reserve==0 && hull.Ammo==0 &&
                game.CaptureOrder(unit,at,true)!=null,"cargo, damage or ownership changed twice");

            var riders=game.StageCheck(1,Role.Line,driver.Position);
            riders.Riding=captured;
            foreach (var p in riders.People) p.SeatPassenger(captured,p.Slot,game.Ticks);
            game.AbandonVehicle(driver);
            int aboard=riders.People.Length;
            for (int i=0;i<4*Production.TicksPerSecond && riders.Riding!=null;i++)
            {
                game.Tick();
                int left=0;
                foreach (var p in riders.People) if (p.Aboard) ++left;
                Require(aboard-left is 0 or 1,"passengers bailed out together");
                aboard=left;
            }
            Require(riders.Riding==null && riders.Leader.Mobile && f.Count==count+1,"passengers lost on bailout");
            var empty=game.StageCheck(1,Role.Tank,at+Vector2.down*10).Leader;
            game.AbandonVehicle(empty);
            var top=game.ShellLanding(empty.Position,out _);
            var strike=new Shell(default,top,-1,game.Ticks,0,false,false,false);
            var pilot=game.StageCheck(-1,Role.Apache,game.Map.Opposite);
            game.inbound.Add((game.shells.Count,pilot,null,pilot.Leader));
            foreach (var (_,picture) in game.pictures) picture.Shells.Add(strike);
            game.Tick();
            Require(empty.Health==Condition.Dead && empty.Injuries==empty.Team.Durability &&
                game.ShellLanding(empty.Position,out _)==top,"an empty hull ignored a direct hit or stopped screening");
            var wreck=game.StageCheck(1,Role.Tank,at+Vector2.up*10).Leader;
            wreck.Wound(false,game.Ticks,Profile.Durability(Role.Tank));
            game.AbandonVehicle(wreck);
            Require(wreck.Health==Condition.Dead && game.CaptureOrder(unit,wreck.Position,true)!=null,
                "lethal damage created a recoverable hull");
        }
    }
}
