#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Key=UnityEngine.InputSystem.Key;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static Vector2 Overhead(Vector2 p) => lens.WorldToScreenPoint(p.World(0));

        // Fetch a squad, set it down and land with the mouse and one key. There is no helipad.
        static IEnumerator CheckLanding()
        {
            var home=game.Map.Layout.home;
            Vector2 Screen(Vector2 at) => lens.WorldToScreenPoint(at.World(game.Map.Elevation(at)));
            Vector2 Room(Group unit,Vector2 near) => game.Helicopters.FieldSpot(unit,near,game.Helicopters.WholeField) ?? throw new Exception("No room to land");
            Require(game.Company.Sites.Exists(s=>s.Type==Works.Helipad) ? "A helipad stands already" : null);
            var pilot=game.StageCheck(1,Role.BlackHawk,home+Vector2.right*25);
            var craft=game.Groups[pilot.Id];
            var from=Room(craft,home+Vector2.right*140);
            var squad=game.StageCheck(1,Role.Line,from);
            var riders=game.Groups[squad.Id];
            game.Move(craft,home+Vector2.right*60);
            game.AdvanceUntil(400,()=>pilot.Leader.Airborne);
            yield return ActFor(Action.Group,craft.Id,2);
            yield return FrameFor(from,60,12);
            yield return PointFor(Screen(riders.Position),frames:4);
            Require(field.TryFlight(out var pickup) && pickup.Act==FlightAct.Pickup && pickup.Squad==riders ? null : "No pickup offered over the squad");
            Save("FieldPickup");
            yield return RightClick(Screen(riders.Position));
            game.AdvanceUntil(4800,()=>game.SeatsUsed(craft)==squad.People.Length);
            Require(game.SeatsUsed(craft)==squad.People.Length && !pilot.Leader.Airborne ? null : "The squad is not aboard: "+pilot.Response);

            var drop=Room(craft,from+Vector2.right*120);
            yield return FrameFor(drop,60,12);
            yield return PointFor(Screen(drop),frames:4);
            Require(field.TryFlight(out var down) && down.Act==FlightAct.SetDown ? null : "No landing offered on open ground");
            Save("FieldSetDown");
            yield return RightClick(Screen(drop));
            game.AdvanceUntil(4800,()=>squad.Riding==null && !pilot.Leader.Airborne);
            Require(squad.Riding==null && (pilot.Position-down.At).magnitude<1 ? null : "Not set down where shown: "+pilot.Response);

            // Land, then a click.
            yield return Click(Action.Land);
            Require(field.Mode==Tool.Land ? null : "Land did not ask where");
            yield return FrameFor(from,60,12);
            yield return PointFor(Screen(from),frames:4);
            Require(field.TryFlight(out var land) && land.Act==FlightAct.Land ? null : "No landing offered");
            Save("FieldLanding");
            yield return Click(Screen(from));
            Require(field.Mode==Tool.Select ? null : "The landing order kept the cursor");
            game.AdvanceUntil(400,()=>pilot.Leader.Airborne);
            game.AdvanceUntil(4800,()=>!pilot.Leader.Airborne);
            Require((pilot.Position-land.At).magnitude<1 ? null : "Did not land where shown: "+pilot.Response);

            // Pressed twice on the way it comes down where it is.
            game.Move(craft,home);
            game.AdvanceUntil(600,()=>pilot.Leader.Velocity.magnitude>10);
            yield return Click(Action.Land);
            yield return Click(Action.Land);
            Require(field.Mode==Tool.Select ? null : "Land twice left the cursor waiting");
            game.AdvanceUntil(4800,()=>!pilot.Leader.Airborne);
            Require(!pilot.Leader.Airborne ? null : "Did not land right here: "+pilot.Response);
        }

        static IEnumerator CheckDrone()
        {
            // Keep the report and aircraft still while we compare the same
            // selection on the field, inset map and district map.
            IEnumerator Reach(Group selected,Vector2 center,float radius)
            {
                var role=selected.Role;
                var button=role==Role.Mortar ? Action.AimMission : role==Role.Drone ? Action.Patrol : Action.FindReport;
                string outer=$"{radius:0} m";
                string distance=role==Role.Mortar ? $"{selected.Stats.RangeFor(selected.Equipment).min:0}–{outer}" : outer;
                bool resume=!field.Paused;
                if (resume) field.Act(Action.Pause);
                // Measure the rig's own limit at this bearing and aspect.
                rig.Frame(center,float.MaxValue);
                float limit=rig.Span;
                rig.Center(center,true);
                yield return ActFor(Action.Recruit);
                Save(role+"RangeEdge");
                Require(field.First==selected && rig.Span<radius && hud.ShowsReach(distance,ReachSurface.Field) ?
                    null : $"{role} missing off-screen marker for {distance}");
                Require(hud.HasPanelControl(Action.Map,0) && hud.ShowsReach(outer,ReachSurface.Map) ?
                    null : $"{role} minimap missing {outer}");
                yield return CompactSupport(button,role+"RangeCompact",outer);
                yield return ActFor(Action.Chart);
                Canvas.ForceUpdateCanvases();
                Require(hud.Survey && hud.ShowsReach(distance,ReachSurface.Map) ? null : $"{role} survey missing {distance}");
                yield return Click(Action.ChartInfo);
                Save(role+"RangeChart");
                Require(hud.DistrictDetails && hud.ShowsReach(distance,ReachSurface.Legend) ?
                    null : $"{role} map legend missing {distance}");
                Require(hud.ShowsReach(distance,ReachSurface.Map) ? null : $"{role} district map missing {distance}");
                field.Act(Action.Chart);
                yield return CenterFor(game.Map.Size.Mirror(center),1,true);
                // Locate goes to the drone and fits its view. Use the same fit for the other field captures.
                if (role==Role.Drone) field.Act(Action.Frame);
                else rig.Frame(center,hud.SupportSpan(radius));
                yield return null;
                yield return Frames(90,()=>!rig.Gliding);
                Save(role+"Range");
                Require(!hud.ExpandedMap && hud.ShowsReach(distance,ReachSurface.Card) ? null : $"{role} card missing {distance}");
                Require(hud.ShowsReach(distance,ReachSurface.Field) ? null : $"{role} field missing {distance}");
                Require(Vector2.Distance(rig.Focus,center)<1 ? null : $"{role} focus {rig.Focus} missed {center}");
                float minimum=Mathf.Min(2*radius,limit);
                Require(!rig.Gliding && rig.Span>=minimum-.01f && rig.Span<=limit+.01f ?
                    null : $"{role} focus span {rig.Span} outside {minimum}–{limit} for {distance}");
                yield return PointFor(hud.ControlCenter(button));
                Canvas.ForceUpdateCanvases();
                Require(hud.ShowsReach(distance,ReachSurface.Tooltip) ? null : $"{role} {button} tooltip missing {distance}");
                Point(new Vector2(target.width,target.height)*.5f);
                if (resume) field.Act(Action.Pause);
            }

            var origin=game.Map.Layout.home+Vector2.right*25;
            var team=game.StageCheck(1,Role.Drone,origin);
            var group=game.Groups[team.Id];
            rig.Frame(origin);
            yield return Frames(300,()=>group.Scouting);
            Require(group.Scouting && game.DronePose(group,1,out _) ? null : "Drone did not launch");
            game.StageCheck(-1,Role.Hauler,team.DronePoint);
            game.AdvanceUntil(140,()=>team.LastDroneReport.HasValue);
            Require(team.LastDroneReport is Sighting seen && seen.Shape==Role.Hauler ? null : "Missing drone report");
            field.Act(Action.Group,team.Id);
            yield return ActFor(Action.Chart,frames:12);
            Require(hud.ExpandedMap ? null : "Drone chart stayed closed");
            Save("DroneChart");
            yield return ActFor(Action.Chart,frames:4);
            yield return CenterFor(game.Map.Size.Mirror(origin),1,true);
            yield return ActFor(Action.Frame);
            yield return Frames(12);
            Require(game.DronePose(group,1,out var air) ? null : "Lost flight while opening chart");
            Save("DroneStatus");
            yield return CompactSupport(Action.Patrol,"DroneCompact");
            Require(hud.SupportPoint(group)==team.LastDroneReport?.Position ? null : "Drone report moved");
            yield return PointFor(new Vector2(780,380),frames:45);
            Require(rig.Span>VehicleLibrary.DroneRadius && game.DronePose(group,1,out air) &&
                Vector2.Distance(air.Ground(),rig.Focus)<30 ? null : "Locate lost the patrol");
            Save("DronePatrol");
            var cameraHome=lens.transform.position;
            float span=lens.orthographicSize, oldFov=lens.fieldOfView;
            lens.transform.position=air-lens.transform.forward*40;
            PhotoSize(5,40);
            Save("DroneFlight");
            (lens.orthographicSize,lens.fieldOfView)=(span,oldFov);
            lens.transform.position=cameraHome;
            yield return Reach(group,air.Ground(),VehicleLibrary.DroneRadius);
            var pilot=team.Position;
            var command=group.Issued;
            var watch=pilot+Vector2.right*125;
            yield return Click(Action.Patrol);
            yield return PressKey(Key.M);
            yield return PointFor(hud.ChartPixel(watch));
            Require(hud.ExpandedMap && field.Mode==Tool.Patrol ? null : "Map cancelled patrol");
            Save("DroneOrbitOrder");
            yield return Click(hud.ChartPixel(watch));
            Require(field.Mode==Tool.Select && team.DroneTask==Patrol.Orbit &&
                Vector2.Distance(team.PatrolCenter,watch)<4 ? null : "Orbit missed the marked point");
            yield return PressKey(Key.G);
            Require(field.Mode==Tool.Patrol ? null : "G did not ask where to patrol");
            yield return PressKey(Key.G);
            Require(field.Mode==Tool.Select ? null : "G again did not cancel the patrol");
            var above=team.DronePoint;
            yield return PressKey(Key.X);
            Require(team.DroneTask==Patrol.Hover && Vector2.Distance(team.PatrolCenter,above)<4 && group.Issued==command && team.Position==pilot ?
                null : "Hover failed, left its place or moved the crew");
            game.AdvanceUntil(260,()=>team.DronePoint==team.PatrolCenter);
            Require(team.DronePoint==team.PatrolCenter && group.Scouting ? null : "Drone missed hover");
            yield return SaveAfter(1,"DroneWatch");
            // Beyond radio range the crew goes closer first.
            yield return Click(Action.Patrol);
            yield return Click(hud.ChartPixel(team.Position+Vector2.right*240));
            Require(field.Mode==Tool.Select && group.Issued!=command ? null : "A patrol beyond radio range did not move the crew");
            Require(game.Move(group,game.Map.Yard) ? null : "Drone team refused movement");
            yield return Frames(60,()=>!group.Scouting);
            Require(!group.Scouting ? null : "Drone kept scouting after recall");

            var crew=game.StageCheck(1,Role.Mortar,origin+Vector2.up*20);
            var battery=game.Groups[crew.Id];
            var point=crew.Position+Vector2.right*190;
            game.AdvanceUntil(50,()=>battery.ReportedAt>=0);
            field.Act(Action.Group,crew.Id);
            yield return FrameFor(crew.Position,120,5);
            yield return Click(Action.MapLayer);
            Require(hud.ExpandedMap ? null : "Show range did not open map");
            yield return ActFor(Action.Chart,frames:5);
            yield return Click(Action.AimMission);
            Require(field.Mode==Tool.AimMission ? null : "Target control failed");
            Vector2 Ground(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Natural(p)));
            yield return Click(Ground(crew.Position+Vector2.right*(battery.Stats.RangeFor(battery.Equipment).min*.5f)));
            Require(!hud.SupportPoint(battery).HasValue ? null : "Invalid point accepted");
            Require(field.Mode==Tool.AimMission ? null : "Invalid point forced a restart");
            var aiming=SteadyField();
            yield return Click(hud.ChartPixel(crew.Position));
            Require(field.Mode==Tool.AimMission && !hud.SupportPoint(battery).HasValue && !field.DraggingMap ?
                null : "A close minimap target consumed the mission or started a map drag");
            yield return PressKey(Key.M);
            Require(hud.ExpandedMap && field.Mode==Tool.AimMission ? null : "M cancelled mortar targeting");
            yield return PressKey(Key.M);
            Require(!hud.ExpandedMap && field.Mode==Tool.AimMission ? null : "Closing the map lost mortar targeting");
            aiming("Mortar minimap and district map");
            rig.Frame((crew.Position+point)*.5f,218);
            Point(Ground(point));
            yield return SaveAfter(6,"SupportRange");
            yield return PressKey(Key.M);
            // Aim off the scroll anchor and click while the zoom is still moving.
            yield return PointFor(hud.ChartPixel(point+Vector2.right*90),rig.ReverseWheel ? -2 : 2);
            Require(hud.ZoomedDistrict ? null : "Targeting blocked chart zoom");
            var atPoint=hud.ChartPixel(point);
            yield return PointFor(atPoint,left:true);
            yield return PointFor(atPoint);
            Require(!hud.ExpandedMap && field.Mode==Tool.Select ? null : "Successful map order left targeting open");
            yield return Frames(5);
            Require(hud.SupportPoint(battery) is Vector2 assigned && Vector2.Distance(assigned,point)<4 ?
                null : "Missing ordered point");
            yield return CompactSupport(Action.FindReport,"SupportCompact");
            field.Act(Action.Chart);
            yield return SaveAfter(5,"SupportChart");
            yield return ActFor(Action.Chart,frames:5);
            yield return Click(Action.FindReport);
            yield return PointFor(new Vector2(780,380),frames:80);
            Require(Vector2.Distance(rig.Focus,point)<10 ? null : "Find target missed its point");
            Save("SupportTarget");
            yield return Reach(battery,battery.Position,battery.Stats.RangeFor(battery.Equipment).max);
            foreach (var role in new[]{Role.Sniper,Role.AntiArmor})
            {
                // Use separate clearings so the previous contact cannot
                // interrupt the next team's first report.
                Vector2 Clearing()
                {
                    for (int r=36;r<180;r+=4)
                    for (int i=0;i<48;i++)
                    {
                        float a=i*Mathf.PI/24;
                        var q=origin+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;
                        var other=q+Vector2.right*22;
                        if (!game.Map.ClearPlot(q,4) || !game.Map.ClearPlot(other,4) ||
                            !game.Map.ClearView(q,1.2f,other,1.2f)) continue;
                        bool busy=false;
                        foreach (var p in game.People)
                            if ((p.Position-q).sqrMagnitude<36*36 || (p.Position-other).sqrMagnitude<36*36)
                            { busy=true; break; }
                        if (!busy) return q;
                    }
                    throw new Exception("No clear position for "+role);
                }
                var pair=game.StageCheck(1,role,Clearing());
                var contact=game.StageCheck(-1,role==Role.Sniper?Role.Guard:game.Rival.LightTransport,pair.Position+Vector2.right*22);
                foreach (var member in contact.People) member.NextRound=int.MaxValue;
                // Selection and the report link arrive on separate updates.
                // Exercise both states without assuming a particular arrival frame.
                var unit=game.Groups[pair.Id];
                game.AdvanceUntil(120,()=>unit.ReportedAt>=0);
                field.Act(Action.Group,pair.Id);
                Require(field.First==unit ? null : "Could not select "+role);
                rig.Frame(pair.Position,role==Role.Sniper?306:186);
                for (int i=0;i<300;i++)
                {
                    yield return null;
                    if (i>=4 && hud.SupportPoint(unit).HasValue) break;
                }
                Canvas.ForceUpdateCanvases();
                Require(hud.SupportPoint(unit).HasValue ? null : "No current report for "+role);
                Require(hud.HasPanelControl(Action.FindReport,0) ? null : "No report control for "+role);
                Require(hud.ReportProtected(hud.SupportPoint(unit).Value) ? null :
                    "Minimap left the "+role+" report open to field tooltips");
                Save(role+"Support");
                if (role==Role.Sniper) yield return Reach(unit,unit.Reports[0].Position,pair.People[0].Range);
                else
                {
                    // Change priority between reports, before the next personal scan.
                    var truck=game.StageCheck(-1,Role.Hauler,pair.Position+Vector2.right*11).Leader;
                    game.Tick();
                    var previous=hud.SupportPoint(unit);
                    Require(previous.HasValue && unit.Reports[0].Direct?.Key==contact.Leader.Key
                        ? null : "Last launcher report missing before retargeting");
                    // At 145 m only the gunner can engage infantry. Keep the live team untouched.
                    var gun=pair.People[1];
                    var foot=new Sighting(-1,game.Ticks,"Patrol",gun.Position+Vector2.right*145,Vector2.left,Role.Line);
                    var observer=new Person(gun.Name,pair,gun.Position,gun.Key,gun.Slot) {
                        Heard=foot, Seen=new Sighting(foot.Key,game.Ticks-5*Production.TicksPerSecond,"Earlier",foot.Position,foot.Facing,Role.Line)
                    };
                    var sample=new Group(unit.Id,unit.Call,role,unit.Party,0) { People=unit.Reports.ToArray() };
                    string InfantryStatus()
                    {
                        sample.People[1]=new PersonReport(observer,game.Ticks);
                        return hud.FireStatus(sample,foot.Key,foot.Vehicle,foot.Position);
                    }
                    Require(InfantryStatus()=="Only the riflemen can fire · Can't see the target" ?
                        null : "Shared contact refreshed the gunner's expired sighting");
                    observer.Seen=foot;
                    Require(InfantryStatus()=="Only the riflemen can fire · Taking aim" ?
                        null : "Gunner's own sighting missed or credited to the launcher");
                    Require(field.Order(new(Request.ForceTarget,value:truck.Key){Teams=new(){unit}}).Error);
                    Require(!hud.SupportPoint(unit).HasValue ? null : "Marked truck linked to the previous vehicle");
                    Require(hud.FireStatus(unit,truck.Key,truck.Team.Vehicle,truck.Position)=="Can't see the target" ?
                        null : "Previous vehicle's aim carried over to the truck");
                    game.Stop(unit);
                    Require(pair.ForcedTarget?.Key==truck.Key && !hud.SupportPoint(unit).HasValue ?
                        null : "Halting movement cleared the marked truck");
                    Require(field.Order(new(Request.FireAtWill){Teams=new(){unit}}).Error);
                    Require(hud.SupportPoint(unit)==previous &&
                        hud.FireStatus(unit,contact.Leader.Key,contact.Vehicle,previous.Value)=="Tracking" ?
                        null : "Clearing priority lost the launcher report");
                }
            }
            var armor=game.StageCheck(1,Role.Tank,origin+new Vector2(0,18));
            var tankCard=game.Groups[armor.Id];
            field.Act(Action.Group,armor.Id);
            field.Act(Action.ToggleUnit);
            yield return FrameFor(armor.Position,96,10);
            Require(field.First==tankCard && tankCard.People[0].BlastAmmo>0 &&
                tankCard.People[0].Ammo>tankCard.People[0].BlastAmmo &&
                hud.HasPanelControl(Action.SupplyGroup,tankCard.Id) ? null : "No reported rounds or tank service control");
            Save("ArmorLoad");
            yield return CompactSupport(Action.ToggleUnit,"ArmorCompact");
            // The driver reports that he can't go on. His words, the rounds and the whole crew show together at both
            // sizes, and pointing at the rounds still explains them, with the report and after it.
            IEnumerator Rounds(RenderTexture screen,string name)
            {
                CaptureTarget(screen);
                yield return SaveAfter(6,name,screen);
                bool explained=false;
                for (int skip=0;skip<40 && !explained;skip++)
                {
                    Vector2 spot;
                    try { spot=hud.ControlCenter(Action.Block,0,skip); } catch (InvalidOperationException) { break; }
                    yield return PointFor(spot,frames:3);
                    explained=hud.ChartHint() is string words && words.Contains(" · MG ");
                }
                Require(explained ? null : name+": pointing at the rounds explains nothing");
                yield return SaveAfter(45,name+"Hover",screen);
                yield return PointFor(lens.pixelRect.center,frames:3);
            }
            var strip=CaptureBuffer(844,390);
            foreach (var words in new[]{ "Line blocked",null })
            {
                armor.Respond(words);
                game.Headquarters.Receive(new RollCall(armor,game.Ticks),game.Ticks);
                yield return Frames(6);
                Require(field.First==tankCard && tankCard.Feedback==words ? null : $"The tank's report reads {tankCard.Feedback}, not {words}");
                yield return Rounds(target,words==null ? "ArmorClear" : "ArmorBlocked");
                yield return Rounds(strip,words==null ? "ArmorClearCompact" : "ArmorBlockedCompact");
            }
            EndCapture(strip);
            yield return Frames(4);
            if (!field.Paused) field.Act(Action.Pause);
            foreach (var role in new[]{Role.Hauler,Role.Line})
            {
                bool truck=role==Role.Hauler;
                var axis=rig.Right;
                // Keep both pilots outside the previous firefight. Taking cover interrupts guidance.
                var site=game.OpenField(axis,q=>q.y<160 && !game.ProtectedYard(game.Own,q) &&
                    game.Map.ClearPlot(q-axis*32,6) && game.Map.ClearView(q-axis*32,2,q,2) &&
                    game.People.All(p=>(q-p.Position).sqrMagnitude>240*240),district:true);
                var operators=game.StageCheck(1,Role.Drone,site-axis*32);
                operators.HoldFire=true;
                var pilots=game.Groups[operators.Id];
                game.AdvanceUntil(120,()=>pilots.Scouting);
                Require(game.SetPatrol(pilots,operators.Position,true));
                game.AdvanceUntil(80,()=>operators.DronePoint==operators.PatrolCenter);
                var victim=game.StageCheck(-1,role,site);
                victim.HoldFire=true;
                if (truck) game.StageCheck(1,Role.Hauler,site+axis*16);
                game.AdvanceTicks(5);
                // Both lie down once they spot an enemy this close. Prone bodies ease apart as they turn, each by as much as
                // the other, so the dive leaves them in peace when neither takes a step and the middle between them stays.
                game.AdvanceUntil(240,()=>operators.People.All(p=>p.Stance==Stance.Prone));
                game.AdvanceTicks(10);
                field.Act(Action.Group,operators.Id);
                rig.Frame(site-axis*6,55);
                game.Own.Supplies=Skirmish.DivePrice;
                yield return Frames(6);
                if (truck) yield return CompactSupport(Action.DroneStrike,"DroneDiveCompact");
                var places=operators.People.Select(p=>p.Position).ToArray();
                int order=pilots.Issued;
                yield return Click(Action.DroneStrike);
                yield return Click(hud.ChartPixel(game.Map.Size.Center));
                Require(field.Mode==Tool.DroneStrike && pilots.Scouting && game.Own.Supplies==Skirmish.DivePrice ?
                    null : "Empty map tap spent the drone or ended targeting");
                yield return PressKey(Key.Escape);
                Require(field.Mode==Tool.Select && pilots.Scouting ? null : "Could not cancel dive");
                yield return Click(Action.DroneStrike);
                if (truck) yield return PressKey(Key.M);
                var pick=truck ? hud.ChartPixel(victim.Leader.Position) : Ground(victim.Leader.Position);
                yield return PointFor(pick);
                int chosen=hud.DiveTarget(out _);
                Require(victim.People.Any(p=>p.Key==chosen) && game.DiveError(pilots,chosen,out bool near)==null &&
                    near==truck ? null : $"Dive failed to pick {role} or show proximity warning, picked {chosen}");
                Save(truck ? "DroneDiveMap" : "DroneDiveTarget");
                yield return Click(pick);
                Require(operators.DroneTarget==chosen && pilots.FlightState==DroneState.Diving &&
                    pilots.Issued==order && game.Own.Supplies==0 ? null : "Dive did not commit to selected contact");
                if (hud.ExpandedMap) field.Act(Action.Chart);
                Point(lens.pixelRect.center+Vector2.right*240);
                var selected=victim.People.First(p=>p.Key==chosen);
                var aim=selected.Position;
                bool walked=false;
                void Step() { game.Tick(); walked|=operators.People.Any(p=>p.Walking); }
                for (int i=0;i<100 && pilots.FlightState==DroneState.Diving;i++)
                {
                    aim=selected.Position;
                    Step();
                    yield return null;
                    Require(pilots.FlightState!=DroneState.Diving || operators.DroneTarget==chosen ?
                        null : $"Lost {role} in open ground, operator {operators.Position}, available {operators.CanScout(game.Ticks)}");
                    if (i==24 && truck) Save("DroneDive");
                    if (i==25) rig.Frame(site,truck ? 36 : 26);
                }
                // This target is stationary until impact. Knockdown can move a soldier even if fragments miss.
                bool landed=game.Shells.Any(s=>s.Source==Role.Drone && s.Side==operators.Side &&
                    s.Burst && s.Tick==game.Ticks && s.Landing.Ground()==aim);
                bool hit=truck ? selected.Injuries>0 : selected.Blast.Tick==game.Ticks && selected.Blast.Push>0;
                string result=$"Dive on {role} at {game.Ticks}: aim {aim}, burst {operators.DronePoint}, " +
                    $"contact {landed}, damage {selected.Injuries}, impulse {selected.Blast.Push} at {selected.Blast.Tick}";
                Debug.Log(result);
                Require(landed && hit ? null : result);
                for (int i=0;i<4;i++) { Step(); yield return null; }
                Save(truck ? "DroneDiveImpact" : "DroneDiveInfantry");
                Require(pilots.FlightState==DroneState.Refitting && !game.DronePose(pilots,1,out _) ?
                    null : $"After diving on {role}, drone was {pilots.FlightState} at {operators.DronePoint}");
                var moves=operators.People.Select((p,i)=>p.Position-places[i]).ToArray();
                var drift=moves.Aggregate((a,b)=>a+b)/moves.Length;
                // The most that one push apart moves a man who lies still (Skirmish.BodyCorrection).
                const float ease=.075f;
                Require(!walked && pilots.Issued==order && drift.magnitude<.001f && moves.All(m=>m.magnitude<=ease) ?
                    null : $"Diving on {role} moved the pilots, walked {walked}, now {string.Join(" and ",moves.Select(m=>m.ToString("F4")))} m off, order {order}/{pilots.Issued}");
            }
            yield return AirReview();
        }

        // Finish the drone scenario with a separate, paid flight. Use real
        // pointer hits at both scales and compare the borrowed lens on return.
        static IEnumerator AirReview()
        {
            if (!field.Paused) field.Act(Action.Pause);
            hud.Fold();
            yield return null;
            Require(!hud.HasPanelControl(Action.AirView,0) ? null : "Flight escaped the Support menu");
            yield return OpenSupport();
            Require(hud.OpenPanel==Action.Support && hud.Keys && hud.Tab==FieldHud.SupportTab && hud.HasPanelControl(Action.AirView,0)
                && hud.HasPanelControl(Action.Buy,(int)Role.Hauler) && hud.HasPanelControl(Action.Buy,(int)Role.Ambulance)
                && !hud.HasPanelControl(Action.Fleet,(int)Role.Hauler)
                ? null : "Support did not present flights and field vehicles together");
            yield return Click(Action.Tab,FieldHud.SupportTab);
            rig.CancelNavigation();
            IEnumerator AirKey(Vector2 at,float wheel=0,bool middle=false)
            {
                var steady=SteadyField();
                Point(at,wheel,middle:middle);
                var key=PressKey(Key.Y);
                while (key.MoveNext())
                {
                    yield return key.Current;
                    steady(middle ? "Drag across Reaper placement" : "Wheel on the Reaper shortcut");
                }
            }
            var station=game.OpenField(rig.Right,q=>(q-game.Map.Size.Center).sqrMagnitude<64*64 &&
                !game.ProtectedYard(game.Own,q) &&
                game.Map.ClearView(q,1.5f,q+rig.North*18,1.5f) &&
                game.People.All(p=>(q-p.Position).sqrMagnitude>80*80),district:true);
            rig.Frame(station,72);
            game.Own.Supplies=Sortie.Price-1;
            yield return null;
            yield return AirKey(lens.pixelRect.center,1);
            Require(field.Mode==Tool.Select && !game.Own.Air.Active && game.Own.Supplies==Sortie.Price-1 ?
                null : "Unaffordable shortcut entered placement or spent supplies");
            yield return OpenSupport();
            yield return Click(Action.AirView);
            Require(hud.OpenPanel==Action.Support && field.Mode==Tool.Select && !game.Own.Air.Active && game.Own.Supplies==Sortie.Price-1 ?
                null : "Unaffordable flight entered placement or debited supplies");
            Save("ReaperShortfall");
            var shortage=field.Message;
            game.Own.Supplies=Sortie.Price;
            yield return null;
            Require(shortage!=null && field.Message!=shortage ? null : "Reaper shortfall did not clear after resupply");
            Save("SupportReady");
            yield return CompactStation("AirOffer",Action.AirView,0,585,338);
            yield return Click(Action.AirView);
            Require(field.Mode==Tool.AirStation ? null : "Reaper Drone did not arm placement");
            yield return PressKey(Key.Escape);
            Require(field.Mode==Tool.Select && game.Own.Supplies==Sortie.Price ? null : "Cancelling placement spent supplies");
            yield return PointFor(lens.pixelRect.center,middle:true);
            Require(rig.Grabbing ? null : "No camera grab before Reaper placement");
            yield return AirKey(lens.pixelRect.center+Vector2.right*60,middle:true);
            Require(!rig.Grabbing && field.Mode==Tool.AirStation ? null : "Reaper shortcut retained the camera grab");
            yield return Click(lens.WorldToScreenPoint(station.World(game.Map.Elevation(station))));
            Require(!field.InAir && game.Own.Supplies==0 && game.Own.Air.Active &&
                game.Own.Air.UntilReady(game.Ticks)==Sortie.Travel ? null : "Flight skipped transit or charged incorrectly");
            yield return OpenSupport();
            Save("SupportEnRoute");
            yield return CompactStation("ReaperEnRoute",Action.RecallAir,game.Own.Air.Ticket,585,338);
            int priorSpeed=FieldGame.SpeedChoice(field.SpeedStep);
            int changedSpeed=priorSpeed==1 ? 2 : 1;
            yield return OpenSpeeds();
            yield return TapWithKeys(hud.ControlCenter(Action.Speed,changedSpeed),Key.Y);
            Require(!field.InAir && field.SpeedStep==changedSpeed && hud.OpenPanel==Action.Support ?
                null : "Flight shortcut bypassed transit or swallowed the speed change");
            yield return Click(Action.Tab,FieldHud.SupportTab);
            Require(hud.OpenPanel==Action.Ground && game.Own.Air.Active ? null : "Closing Support recalled the flight");
            yield return OpenSupport();
            yield return OpenSpeeds();
            yield return TapWithKeys(hud.ControlCenter(Action.Speed,priorSpeed),Key.Escape);
            Require(hud.OpenPanel==Action.Ground && FieldGame.SpeedChoice(field.SpeedStep)==priorSpeed && field.Paused ?
                null : "Closing Support with Escape swallowed the speed change");
            var ground=(Vector2)lens.WorldToScreenPoint(station.World(game.Map.Elevation(station)));
            yield return PointFor(ground,right:true);
            Require(field.Aiming ? null : "Missing ground aim during Reaper transit");
            int issued=field.First.Issued;
            yield return OpenSpeeds(aiming:true);
            var speedButton=hud.ControlCenter(Action.Speed,changedSpeed);
            Point(speedButton);
            Point(speedButton,left:true,right:true);
            yield return PressKey(Key.Y);
            Require(!field.Aiming && !field.InAir && FieldGame.SpeedChoice(field.SpeedStep)==priorSpeed ?
                null : "A new right press kept the old aim or activated the clock");
            yield return PointFor(ground);
            Require(field.First.Issued==issued ? null : "Releasing the new press issued the old order");
            yield return PointFor(ground,right:true);
            Require(field.Aiming ? null : "A fresh aim failed after pressing again over the clock");
            yield return OpenSpeeds(aiming:true);
            Point(speedButton,left:true,right:true);
            yield return PressKey(Key.Y);
            Require(!field.Aiming && !field.InAir && field.SpeedStep==changedSpeed ? null : "Held aim consumed the speed click");
            yield return PointFor(ground);
            yield return OpenSpeeds();
            yield return Click(Action.Speed,priorSpeed);
            Require(field.First.Issued==issued && FieldGame.SpeedChoice(field.SpeedStep)==priorSpeed && field.Paused ?
                null : "Releasing the cancelled aim issued a move or blocked the next speed click");
            game.AdvanceTicks(Sortie.Travel);
            var truck=game.StageCheck(-1,Role.Hauler,station).Leader;
            var wreck=game.StageCheck(-1,Role.Hauler,station-rig.Right*9).Leader;
            wreck.Wound(false,game.Ticks,damage:wreck.Team.Durability);
            game.StageCheck(-1,Role.Line,station+rig.Right*8);
            yield return null;
            var position=lens.transform.position;
            var rotation=lens.transform.rotation;
            float size=lens.orthographicSize;
            float fieldAlpha=field.View.DisplayedAlpha(truck.Key,out _);
            var fieldView=SteadyField();
            int start=game.Ticks;
            yield return OpenSupport();
            fieldView("Support");
            Save("SupportOnStation");
            var onStationBalance=game.Own.Supplies;
            yield return Click(Action.AirView);
            Require(field.InAir && hud.Inset==0 && game.Own.Supplies==onStationBalance &&
                field.View.DisplayedAlpha(truck.Key,out _)==1 ?
                null : "Opening Support flight changed funds, retained the drawer or missed a paused contact");
            Require(field.View.DisplayedAlpha(wreck.Key,out _)==1 && !field.View.InSight.Contains(wreck.Key) &&
                !hud.HasContactMark(wreck.Key) ? null : "Wreck missing or selectable");
            Require(field.Infrared && field.View.Thermal ? null : "Reaper did not open in infrared");
            Save("AirWide");
            yield return CompactStation("AirWideCompact",Action.AirZoom,80,585,338);
            // Drag in empty space while paused. Both the frame and its mix
            // move, but the borrowed field pose and simulation stay still.
            var startPoint=lens.pixelRect.center+Vector2.left*(lens.pixelHeight*.18f);
            var before=rig.SoundFocus;
            var endPoint=startPoint+Vector2.right*(lens.pixelHeight*.13f);
            var feed=SteadyField();
            yield return PointFor(startPoint,middle:true);
            yield return PointFor(hud.ControlCenter(Action.Menu),1,middle:true);
            feed("Air drag over menu");
            yield return PointFor(startPoint);
            yield return PointFor(startPoint,middle:true);
            yield return PointFor(endPoint,middle:true);
            yield return PointFor(endPoint);
            Require(Vector2.Dot(before-rig.SoundFocus,rig.SoundRight)>6 && rig.SoundSpan==field.AirSpan &&
                game.Ticks==start ? null : "Air pan left the listener behind");
            yield return Click(Action.AirCenter);
            yield return Frames(32);
            Require((before-rig.SoundFocus).sqrMagnitude<.01f ? null : "Center missed the station");
            float initialSpan=field.AirSpan;
            yield return PointFor(startPoint,rig.ReverseWheel ? -1 : 1);
            yield return PointFor(endPoint,frames:30);
            var shift=Vector2.Dot(before-rig.SoundFocus,rig.SoundRight);
            Require(field.AirSpan<initialSpan && (field.Prefs.Anchor.Enabled ? Mathf.Abs(shift)<.01f : shift>.1f) ?
                null : "Air zoom lost the wheel anchor");
            yield return PressKey(Key.Home);
            yield return Frames(32);
            Require((before-rig.SoundFocus).sqrMagnitude<.01f && field.AirSpan==initialSpan && game.Ticks==start ?
                null : "Home did not restore the paused shot");
            yield return Click(Action.AirContact,truck.Key);
            Require(field.AirSelection==truck.Key ? null : "Contact click missed");
            yield return PressKey(Key.I);
            Require(!field.View.Thermal ? null : "Reaper did not switch to optical");
            float cold=field.View.HullTintForCheck(wreck.Key);
            yield return PressKey(Key.I);
            Require(field.View.Thermal && field.View.HullTintForCheck(wreck.Key)>cold ?
                null : "Infrared missed a recently destroyed vehicle");
            var post=lens.GetUniversalAdditionalCameraData();
            var overlay=hud.canvas.worldCamera;
            Require(post.cameraStack.Contains(overlay) && !overlay.GetUniversalAdditionalCameraData().renderPostProcessing &&
                (lens.cullingMask & overlay.cullingMask)==0 ? null : "Infrared also grades the HUD");
            feed=SteadyField();
            field.Act(Action.Menu);
            field.Act(Action.Options);
            field.Act(Action.SettingsPage,Array.FindIndex(field.Prefs.Pages,p=>p.rows.Contains(field.Prefs.Post)));
            int setting=Array.IndexOf(field.Prefs.Rows,field.Prefs.Post)*10;
            field.Act(Action.SetPreference,setting);
            Require(!field.Prefs.Post.Enabled && post.renderPostProcessing ? null : "Options disabled the feed profile");
            yield return null;
            feed("Air options");
            yield return PressKey(Key.Escape);
            yield return PressKey(Key.Escape);
            feed("Return to air view");
            yield return ResizeSurvey();
            feed("Return from resized air options");
            Save("AirInfrared");
            yield return CompactStation("AirInfraredCompact",Action.AirStrike,truck.Key,585,338);
            for (int i=0;i<10;i++) yield return Click(Action.AirZoom,80);
            yield return Frames(48,()=>!(field.AirZoomFraction<1));
            Require(field.AirZoomFraction==1 && lens.orthographicSize<6 && game.Ticks==start ?
                null : "Paused zoom missed close inspection or changed the clock");
            Require(rig.SoundSpan==2*lens.orthographicSize && rig.SoundSpan<rig.Span ? null : "Mix stayed wide at close zoom");
            Save("AirInfraredClose");
            yield return CompactStation("AirInfraredCloseCompact",Action.RecallAir,0,585,338);
            yield return Click(Action.Infrared);
            Require(!field.View.Thermal && Mathf.Approximately(field.View.HullTintForCheck(wreck.Key),cold) ?
                null : "Wreck retained the infrared material in optical view");
            Save("AirClose");
            yield return CompactStation("AirCloseCompact",Action.AirView,0,585,338);
            var at=truck.Position;
            truck.Previous=truck.Position=station+rig.North*18;
            yield return null;
            yield return PressKey(Key.Enter);
            Require(field.AirSelection==truck.Key && !hud.HasPanelControl(Action.AirStrike,truck.Key) &&
                game.Own.Air.Strike==AirStrike.Ready ? null : "Enter accepted an off-screen contact");
            truck.Previous=truck.Position=station+Vector2.right*(Sortie.Radius+10);
            yield return null;
            Require(field.AirSelection<0 && field.View.DisplayedAlpha(truck.Key,out _)==0 ?
                null : "Lost contact lingered while paused");
            // A house or a wood hides what stands behind it from the drone too, so the truck comes back over open ground.
            Vector2 Edge(int bearing,float inwards) =>
                game.Own.Air.Station+(Vector2)(Quaternion.Euler(0,0,bearing)*Vector2.left)*(Sortie.Radius-1-inwards);
            bool Open(Vector2 spot)
            {
                truck.Previous=truck.Position=spot;
                return game.HasAirContact(truck.Key);
            }
            int side=Enumerable.Range(0,36).Select(i => i*10).FirstOrDefault(b => Open(Edge(b,10)) && Open(Edge(b,0)));
            truck.Previous=truck.Position=Edge(side,0);
            yield return null;
            Require(field.AirSelection<0 && game.HasAirContact(truck.Key) &&
                !(field.PriorityMessage && field.Message!=null) ? null : "Returning truck kept a stale air selection or notice");
            for (int i=0;i<22;i++) field.Act(Action.AirZoom,125);
            yield return Frames(60,()=>!(field.AirMagnification>1));
            Require(field.AirMagnification==1 && rig.SoundSpan>=3*Sortie.Radius &&
                hud.HasContactMark(truck.Key) && (rig.SoundFocus-game.Own.Air.Station).sqrMagnitude<.01f ?
                null : "Full Reaper view missed a contact at the edge of the station");
            Save("AirStation");
            yield return Click(Action.AirCycle,1);
            Require(field.AirSelection==truck.Key && field.AirFollowing ? null :
                $"Vehicle cycle selected {field.AirSelection}, wanted {truck.Key}, following {field.AirFollowing}");
            yield return Frames(60,()=>!(field.AirMagnification<=9));
            Require(field.AirMagnification>9 ? null : $"Vehicle cycle left the lens at {field.AirMagnification}×");
            Require((rig.SoundFocus-truck.Position).sqrMagnitude<=1 ? null :
                $"Tracking centered on {rig.SoundFocus}, edge truck at {truck.Position}");
            truck.Previous=truck.Position=Edge(side,10);
            yield return null;
            Require((rig.SoundFocus-truck.Position).sqrMagnitude<=.1f && game.Ticks==start ?
                null : "Tracking did not follow the truck while paused");
            Save("AirTrack");
            yield return PressKey(Key.Tab);
            Require(field.AirSelection!=truck.Key && field.AirFollowing && game.HasAirContact(field.AirSelection) ?
                null : "Next contact failed to acquire infantry outside the picture");
            yield return PressKey(Key.LeftShift,Key.Tab);
            Require(field.AirSelection==truck.Key && field.AirFollowing ? null : "Previous contact failed to return to truck");
            yield return PressKey(Key.F);
            Require(!field.AirFollowing && field.AirSelection==truck.Key ? null : "Untracking cleared the selection");
            yield return Click(Action.AirScope);
            Require((rig.SoundFocus-game.Own.Air.Station).sqrMagnitude<.1f &&
                !hud.HasPanelControl(Action.AirStrike,truck.Key) ? null : "Scope left an offscreen strike available");
            truck.Previous=truck.Position=at;
            yield return null;
            Require(field.View.DisplayedAlpha(truck.Key,out _)==1 ? null : "Paused contact did not return");
            var scale=field.Prefs.HudScale;
            int previousScale=scale.Selected;
            yield return PointFor(lens.pixelRect.center,middle:true);
            scale.Choose(previousScale==0 ? scale.Labels.Length-1 : 0);
            yield return HoldKeys(1,Key.D,Key.Escape);
            fieldView("First frame after Escape from Air during HUD resize");
            Point(lens.pixelRect.center+Vector2.right*60,middle:true);
            yield return HoldKeys(1,Key.D);
            fieldView("Held pan and drag after Air");
            Require(!rig.Grabbing && !rig.Steered && !field.OverHud ? null : "Air drag survived on exposed ground");
            Point(lens.pixelRect.center);
            SendKeys();
            scale.Choose(previousScale);
            yield return null;
            fieldView("Exit Air View");
            Require(!field.InAir && hud.OpenPanel==Action.Ground && hud.Inset==0 &&
                !field.View.AirFeed && !field.View.Thermal && game.Own.Air.Active &&
                lens.transform.position==position && lens.transform.rotation==rotation && lens.orthographicSize==size &&
                !rig.AirCenter.HasValue && rig.SoundFocus==rig.Focus && rig.SoundSpan==rig.Span ?
                null : "Reaper Drone did not return the field lens");
            Require(field.View.DisplayedAlpha(truck.Key,out _)==fieldAlpha ? null : "Air contact bled into the field");
            Require(!post.renderPostProcessing ? null : "Field post-processing preference lost");
            Save("AirReturn");
            field.Act(Action.SetPreference,setting+1);
            yield return TapWithKeys(hud.ControlCenter(Action.Pause),Key.Y);
            Require(field.InAir && field.Paused ? null : "Entering Air replayed a field clock press");
            yield return PressKey(Key.F1);
            Require(field.Menu==Panel.Guide ? null : "Reaper Drone guide unavailable");
            yield return PressKey(Key.F1);
            Require(field.Infrared && field.View.Thermal ? null : "Reopening the Reaper kept the old optical view");
            game.StageCheck(1,Role.Hauler,station-rig.North*25);
            yield return Click(Action.AirContact,truck.Key);
            Require(game.StrikeError(game.Own,truck.Key,out bool warning)==null && warning &&
                hud.HasPanelControl(Action.AirStrike,truck.Key) ? null : "Friendly proximity blocked the strike control");
            Save("AirDangerClose");
            yield return CompactStation("AirDangerCloseCompact",Action.AirStrike,truck.Key,585,338);
            yield return PressKey(Key.Enter);
            Require(game.Own.Air.Strike==AirStrike.Inbound ? null : "Strike key did not confirm");
            // Record the active mix as well as the paused control tour.
            // With -clip the same pass also records a continuous film.
            int impact=game.Own.Air.Impact;
            bool inbound=false,burst=false,settled=false;
            void Observe()
            {
                if (!inbound && game.Ticks>=impact-8) { Save("AirInbound"); inbound=true; }
                if (!burst && game.Ticks>=impact) { Save("AirImpact"); burst=true; }
                if (!settled && game.Ticks>=impact+16)
                {
                    Save("AirAftermath");
                    field.Act(Action.Infrared);
                    settled=true;
                }
            }
            field.Act(Action.Speed,1);
            field.Act(Action.Pause);
            yield return Recording("AirView",150,Flag("-clip") ? 1 : 0,Observe);
            Require(settled && !field.View.Thermal && game.Own.Air.Strike==AirStrike.Complete ?
                null : "Missing air impact or recovery");
            Require(truck.Health==Condition.Dead ? null : "Truck survived a direct Hellfire hit");
            yield return Click(Action.RecallAir);
            Require(!field.InAir && !game.Own.Air.Active && !field.View.Thermal && game.Own.Air.UntilReady(game.Ticks)>0 ?
                null : "Recall left the feed open or skipped refit");
            Save("ReaperRefit");
        }

        // Four of our tanks driving in column past the middle of a mid-zoom
        // view, as a player hears them: Convoy.wav and three stills.
        static IEnumerator CompactSupport(Action action,string name,string reach=null)
        {
            var small=CaptureBuffer(844,390);
            CaptureTarget(small);
            yield return Frames(5);
            var hit=hud.Hit(hud.ControlCenter(action),out bool label);
            Require(!label && hit.Item1==action ? null : "Covered support control: "+name);
            Save(name,small);
            if (reach!=null)
                Require(hud.ShowsReach(reach,ReachSurface.Map) && hud.ShowsReach(reach,ReachSurface.Field) ?
                    null : $"{name} missing {reach} on the minimap or field");
            EndCapture(small);
            yield return Frames(4);
        }
    }
}
#endif
