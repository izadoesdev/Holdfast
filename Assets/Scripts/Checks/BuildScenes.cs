#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Key=UnityEngine.InputSystem.Key;
using LowLevel=UnityEngine.InputSystem.LowLevel;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // Excavator construction, from a blocked plot through the finished shell.
        sealed class Placing
        {
            Vector2 home, site;
            int pending;
            bool paused;
            TrenchHub yard;
            float heading;
            List<Assignment> works;
            Section squad;
            Transform match;
            Mesh marks;

            public IEnumerator Run() => Phases(
                FindPlot(), TurnAndBuild(), PlanOutpost(), PreviewNest(),
                PreviewWallAndBunker(), BuildAndUpgrade()).GetEnumerator();

            Vector2 Screen(Vector2 at) => lens.WorldToScreenPoint(at.World(game.Map.Natural(at)));
            // A new entrance faces the field bearing.
            Vector2 Viewer() => -lens.transform.forward.Ground().normalized;
            float CheckEntrance(Works type)
            {
                Require(field.Mode==Tool.Build && field.Construction==type && field.Invalid==null && field.Conversion==null &&
                    !field.UsingPlot && !field.FreePlacement && field.BuildPoint==field.WorldMouse &&
                    (!field.From.Attached || field.AccessLength>0) ? null :
                    $"Expected an open {type} plot at {field.WorldMouse}, got {field.BuildPoint} / {field.Invalid}");
                // A finished base has the same model name. Only the ghost is at this open plot.
                var ghost=field.transform.Find("Match").Cast<Transform>().SingleOrDefault(t=>
                    t.gameObject.activeInHierarchy && t.name==field.Plan.Model && t.position.Ground()==field.BuildPoint);
                Require(ghost && ghost.GetComponentsInChildren<Renderer>().Any(r=>r.enabled) ? null : $"Missing {type} ghost");
                // Art/works.py puts the tent openings and the bunkhouse door on local -Z.
                var door=ghost.TransformVector(Vector3.back).Ground().normalized;
                Require(Vector2.Dot(door,Viewer())>.99999f ? null : $"{type} entrance faces {door}, viewer is {Viewer()}");
                return ghost.eulerAngles.y;
            }

            IEnumerable FindPlot()
            {
                FirstDeliveries();
                game.Company.Supplies+=600;
                mouse.MakeCurrent();
                home=game.Map.Layout.home;
                site=game.FindSite(game.Company,Works.Bunkhouse,home,rig.Bearing,18) ?? throw new Exception("No bunkhouse plot");
                yield return InspectFor(site,false,60);
                field.Act(Action.Build);
                field.Act(Action.Blueprint,(int)Works.Bunkhouse);
                // The middle of the map is as good as the yard. A road there is still a road.
                var far=Vector2.Lerp(home,game.Map.Size.Mirror(home),.36f);
                var open=game.FindSite(game.Company,Works.Bunkhouse,far,rig.Bearing,0) ?? throw new Exception("No plot in the field");
                rig.Center(open);
                for (int i=0;i<6;i++) { yield return PointFor(Screen(open)); }
                Require(field.Invalid==null ? null : "Refused open ground away from the base: "+field.Invalid);
                Save("FarSite");
                yield return PointFor(hud.ControlCenter(Action.FindGround));
                Require(field.OverHud && field.AccessLength==0 &&
                    !field.transform.Find("Match").Cast<Transform>().Any(t=>t.name==field.Plan.Model && t.gameObject.activeInHierarchy) ?
                    null : "Building preview stayed on the field under the panel");
                yield return Click(hud.ControlCenter(Action.FindGround));
                yield return Frames(55);
                rig.Center(game.Sites[0].Position);
                for (int i=0;i<44;i++) { yield return PointFor(Screen(game.Sites[0].Position)); }
                var suggested=field.NearbyPlot;
                Require(suggested.HasValue && field.Invalid!=null &&
                    game.CheckWork(Works.Bunkhouse,suggested.Value,suggested.Value,field.BuildYaw)==null?
                    null:"No legal alternative for occupied ground / "+field.Invalid);
                Save("NearbySite");
                yield return HoldKeys(1,Key.C);
                Require(field.UsingPlot && field.Invalid==null && field.BuildPoint==suggested.Value?null:"C did not snap to the green site");
                Save("SnappedSite");
                yield return HoldKeys(1);
                Require(!field.UsingPlot && field.Invalid!=null?null:"C release moved the original site");
                // Near the free place the plan goes there by itself.
                var beside=Vector2.MoveTowards(suggested.Value,game.Sites[0].Position,field.Plan.Radius*.5f);
                for (int i=0;i<24;i++) { yield return PointFor(Screen(beside)); }
                Require(field.Invalid==null && (field.BuildPoint-field.WorldMouse).magnitude<=field.Plan.Radius ? null :
                    $"No room taken beside the pointer / {field.Invalid}");
                for (int i=0;i<44;i++) { yield return PointFor(Screen(game.Sites[0].Position)); }
                suggested=field.NearbyPlot;
                yield return HoldKeys(1,Key.C);
                var accepted=field.BuildPoint;
                pending=game.WorksInProgress.Count;
                yield return PointFor(field.Pointer,0,true);
                yield return PointFor(field.Pointer);
                SendKeys();
                Require(game.WorksInProgress.Count==pending+1 && game.WorksInProgress[pending].Start==accepted &&
                    accepted==suggested.Value?null:"Green plot changed on click");
                game.Cancel(game.WorksInProgress[pending]);
                field.Act(Action.Blueprint,(int)Works.Bunkhouse);
                rig.Center(site);
                Point(Screen(site));
                for (int i=0;i<40;i++) { yield return PointFor(Screen(site)); }
                Require(field.Invalid==null ? null : "Bunkhouse preview refused: "+field.Invalid);
            }

            IEnumerable TurnAndBuild()
            {
                CheckEntrance(Works.Bunkhouse);
                Save("PlaceBunkhouse");
                keyboard.MakeCurrent();
                float initial=field.BuildYaw;
                float heldSeconds=0;
                SendKeys(Key.E,Key.V);
                for (int i=0;i<6;i++)
                {
                    yield return PointFor(Screen(site+rig.Right*(i*.13f)));
                    // Capture sets the simulation dt, not the real-time input clock.
                    heldSeconds+=Mathf.Min(Time.unscaledDeltaTime,.05f);
                    float rotation=Mathf.DeltaAngle(initial,field.BuildYaw);
                    Require(rotation>0 && Mathf.Abs(rotation-75*heldSeconds)<.05f ? null :
                        $"Continuous turn: {rotation} degrees in {heldSeconds}s");
                    Require((field.BuildPoint-field.WorldMouse).sqrMagnitude<.00001f ? null : "Free placement moved cursor");
                }
                yield return HoldKeys(1);
                field.Act(Action.Back);

                // Leave build mode for a frame so the rig owns rotation again.
                paused=field.Paused;
                if (!paused) field.Act(Action.Pause);
                yield return null;
                void TurnView(float spin)
                {
                    for (int i=0;i<6;i++) rig.Steer(.05f,new CameraInput { Spin=spin });
                }
                var original=Viewer();
                TurnView(-1);
                var turned=Viewer();
                Require(Vector2.Angle(original,turned)>10 && Mathf.Abs(turned.x)>.1f && Mathf.Abs(turned.y)>.1f ?
                    null : $"Expected an oblique view after turning from {original} to {turned}");
                foreach (var (type,shot) in new[]{ (Works.Clinic,"PlaceClinic"), (Works.ForwardBase,"PlaceForwardBase"),
                    (Works.Bunkhouse,"PlaceBunkhouseTurned") })
                {
                    yield return ActFor(Action.Blueprint,(int)type);
                    var plot=game.FindSite(game.Company,type,home,field.BuildYaw,18);
                    Require(plot.HasValue ? null : $"No open ground for {type}");
                    rig.Center(plot.Value);
                    for (int i=0;i<4;i++) { yield return PointFor(Screen(plot.Value)); }
                    float preview=CheckEntrance(type);
                    Save(shot);
                    var point=field.BuildPoint;
                    if (type==Works.Clinic)
                    {
                        var enemy=game.Sections(-1).First(s=>s.Role==Role.Line).Leader;
                        var reports=game.OwnDesk.Contacts;
                        reports.Add(enemy.Key,new Sighting(enemy.Key,game.Ticks,"Patrol",point+Vector2.right*12,Vector2.left,Role.Line));
                        yield return Frames(2);
                        var danger=game.Danger(game.Own,point);
                        Require(field.Invalid==null && danger!=null && hud.ShowsReach(danger,ReachSurface.Field) ?
                            null : "Enemy report missing from the draft or blocked the clinic");
                        Save("PlaceRisk");
                        reports.Remove(enemy.Key);
                        yield return Frames(2);
                        Require(!hud.ShowsReach(danger,ReachSurface.Field) ? null : "Cleared threat stayed on the draft");
                    }
                    var orders=game.OwnGroups.Where(g=>g.Role!=Role.Mole).Select(g=>g.Issued).ToArray();
                    yield return Click(field.Pointer);
                    Require(game.OwnGroups.Where(g=>g.Role!=Role.Mole).Select(g=>g.Issued).SequenceEqual(orders) ? null : $"{type} reassigned a squad");
                    var job=game.WorkAt(point);
                    Require(job!=null && job.Type==type && job.Start==point && Mathf.Abs(Mathf.DeltaAngle(preview,job.Yaw))<.01f ?
                        null : $"{type} click at {point}: ghost yaw {preview}, work yaw {job?.Yaw}");
                    if (type!=Works.Bunkhouse)
                    {
                        game.Cancel(job);
                        Require(game.WorksInProgress.Count==pending ? null : $"{type} left work after cancellation");
                        continue;
                    }
                    yield return PointFor(new Vector2(8,24));
                    var body=field.transform.Find("Match").Cast<Transform>().Single(t=>
                        t.gameObject.activeInHierarchy && t.name==job.Plan.Model && t.position.Ground()==point);
                    var parts=body.GetComponentsInChildren<Renderer>();
                    bool Visible(string suffix) => parts.Any(r=>r.enabled && r.name.EndsWith(suffix,StringComparison.Ordinal));
                    Require(field.Paused && job.Progress==0 && Visible("_Site") && !Visible("_Frame") ? null : "Site skipped mark-out");
                    Save("PlaceStakes");
                    // Keep the pressure test about presence. Shots would leave a
                    // separate suppression timer after the vehicle withdraws.
                    foreach (var section in game.Sections(game.Viewer)) section.HoldFire=true;
                    game.AdvanceUntil(90*Production.TicksPerSecond,()=>job.Excavating);
                    Require(job.Excavating ? null : $"Bunkhouse waiting / {game.ExcavatorStatus(job)}");
                    var intruder=game.StageCheck(-1,Role.Tank,point+Vector2.up*10);
                    intruder.HoldFire=true;
                    foreach (var p in intruder.People) p.NextRound=int.MaxValue;
                    // The crew can stop before the tank report reaches headquarters.
                    Sighting tank=default;
                    bool Reported() => game.Headquarters.Contacts.TryGetValue(intruder.Leader.Key,out tank) &&
                        tank.CloseTo(job.Start,game.Ticks,Skirmish.BuildingStandoff);
                    bool reported=game.AdvanceUntil(20*Production.TicksPerSecond,()=>job.Contested && Reported());
                    Require(reported ? null : "No tank report at the contested site");
                    float started=job.Done;
                    game.Tick();
                    yield return null;
                    Require(started>0 && job.Stalled && job.Contested && job.Done==started ? null : "Reported enemy did not stop work");
                    Save("PlaceContested");
                    intruder.Safe=true;
                    // Keep the restart deadline, but start it when the site is clear.
                    if (reported)
                    {
                        int fade=Mathf.CeilToInt(Laws.ReportSpread(tank,Skirmish.BuildingStandoff).median/Skirmish.Step);
                        game.AdvanceUntil(fade,()=>!Reported() || job.Done!=started);
                    }
                    game.AdvanceUntil(30*Production.TicksPerSecond,()=>job.Done!=started);
                    yield return null;
                    Require(!job.Stalled && !job.Contested && job.Done>started ? null : "Work did not resume after withdrawal");
                    Save("PlaceResumed");
                    foreach (var section in game.Sections(game.Viewer)) section.HoldFire=false;
                    int speed=FieldGame.SpeedChoice(field.SpeedStep);
                    field.Act(Action.Speed,FieldGame.MaxSpeed);
                    field.Act(Action.Pause);
                    foreach (var (progress,name) in new[]{ (.60f,"PlaceFrame"),(.88f,"PlaceCladding"),(1f,"PlaceComplete") })
                    {
                        yield return Frames(60*30,()=>!(job.Progress<progress));
                        Require(job.Progress>=progress && (progress<1
                            ? !Visible("_Site") && Visible("_Frame") && Visible("Work in place")
                            : !game.WorksInProgress.Contains(job) && game.Sites.Any(s=>s.Type==type && s.Position==point &&
                                Mathf.Abs(Mathf.DeltaAngle(preview,s.Yaw))<.01f)) ? null : $"Missing {name} at {job.Progress:P0}");
                        Save(name);
                    }
                    field.Act(Action.Pause);
                    field.Act(Action.Speed,speed);
                }
                TurnView(1);
                rig.Center(site);
                Require(Vector2.Dot(original,Viewer())>.99999f ? null : "Placement camera did not return");
                if (!paused) field.Act(Action.Pause);
            }

            IEnumerable PlanOutpost()
            {
                var beforeOutpost=hud.ControlCenter(Action.Map);
                field.Act(Action.Build);
                yield return ActFor(Action.Blueprint,(int)Works.Outpost);
                Require(hud.ControlCenter(Action.Map)==beforeOutpost && hud.Hit(beforeOutpost,out _).action==Action.Map ?
                    null : "Planning an outpost moved or covered the minimap");
                yield return Click(hud.ControlCenter(Action.WatchPreset,0));
                yield return Click(hud.ControlCenter(Action.PostTeam,(int)Role.Medic));
                Require(field.Watch.Has(Role.Medic) && !field.Watch.Has(Role.Line)?null:"Custom watch did not stick");
                yard=game.Map.TrenchHubs.OrderBy(h=>(h.Center-home).sqrMagnitude).First();
                var hub=yard.Center;
                // Choose an available footprint before moving the camera; at
                // inspection scale most of the perimeter is outside the frame.
                var forecast=new List<Vector2>();
                int fits=0,served=0;
                string blocked=null;
                heading=rig.Bearing+180;
                for (int i=0;i<72;i++)
                {
                    var candidate=hub+Footprint.ToWorld(Vector2.up*22,Vector2.zero,i*5);
                    var at=game.Settle(Works.Outpost,candidate,heading,null,false,out float angle,out _);
                    if (game.CheckWork(Works.Outpost,at,at,angle) is string refused) { blocked=refused; continue; }
                    fits++;
                    if (game.PreviewAccess(Works.Outpost,at,angle,forecast,out _,out _)==0) continue;
                    served++;
                    rig.Inspect(candidate,false);
                    for (int frame=0;frame<40;frame++) { yield return PointFor(Screen(candidate)); }
                    if (field.AccessLength>0) break;
                }
                Require(field.AccessLength>0 ? null : $"No outpost access preview: {field.Mode} at {field.BuildPoint}, {field.Invalid}, HUD {field.OverHud}; "+
                    $"of 72 places {fits} can be built on (last refusal: {blocked}), {served} get a trench; pointer {field.Pointer} on {hud.Hit(field.Pointer,out _)}, {game.Supplies} supplies");
                int total=Skirmish.Price(Works.Outpost)+Skirmish.Price(Works.Trench,field.AccessLength);
                Save("PlaceAccess");
                Require(hud.PlacementPrice(field.PreviewLength).Contains(total.ToString())
                    ? null : "Connected outpost price missing");
                keyboard.MakeCurrent();
                yield return HoldKeys(1,Key.V);
                Require(field.Mode==Tool.Build && field.AccessLength==0 ? null : "V kept the access trench");
                yield return HoldKeys(1);
                Require(field.AccessLength>0 ? null : "Access preview did not return after V");
                var pointer=field.Pointer;
                yield return PointFor(pointer,0,true);
                var footprint=field.BuildPoint;
                float yaw=field.BuildYaw, supplies=game.Supplies;
                int count=game.WorksInProgress.Count;
                int quoted=Skirmish.Price(Works.Outpost)+Skirmish.Price(Works.Trench,field.AccessLength);
                yield return PointFor(pointer);
                works=game.WorksInProgress;
                Require(works.Count==count+2 && works[count].Start==footprint && works[count].Yaw==yaw &&
                    works[count+1].Type==Works.Trench && Mathf.Abs(supplies-game.Supplies-quoted)<.01f ?
                    null : $"Outpost release differs from preview: {works.Count-count} jobs, {supplies-game.Supplies} vs {quoted}");

                Require(works[count].Watch.Has(Role.Medic) && !works[count].Watch.Has(Role.Line)?null:"Order dropped the planned watch");
                yield return Frames(6);
                yield return Click(hud.ControlCenter(Action.PlanWatch,works[count].Ticket));
                Require(hud.WatchJob==works[count]?null:"Could not edit an unfinished outpost");
                yield return Click(hud.ControlCenter(Action.PostTeam,(int)Role.Line));
                Require(works[count].Watch.Has(Role.Line) && works[count].Watch.Has(Role.Medic)?null:"In-progress watch edit failed");
                // A teammate removes infantry while our button still says Remove.
                Require(game.SetWatch(works[count],works[count].Watch.With(Role.Line,false)));
                field.Act(Action.PostTeam,(int)Role.Line);
                Require(!works[count].Watch.Has(Role.Line) && works[count].Watch.Has(Role.Medic)?null:"Remove re-added a teammate's cancelled team");
                yield return Click(hud.ControlCenter(Action.PostTeam,(int)Role.Line));
                Require(works[count].Watch.Has(Role.Line)?null:"Could not add the team again after the plan refreshed");
                yield return PointFor(new Vector2(8,24));
                Save("WatchPlan");
                field.Act(Action.Back);
                game.Cancel(works[count]);
                Require(works.Count==count ? null : "Cancelled plan left its access trench in the queue");
            }

            IEnumerable PreviewNest()
            {
                Structure house=null;
                foreach (var b in game.Structures)
                    if (b.Model=="Farm" && (house==null || (b.Center-home).sqrMagnitude<(house.Center-home).sqrMagnitude)) house=b;
                squad=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*4);
                game.AdvanceSeconds(3);
                yield return InspectFor(house.Center,false,60);
                field.Act(Action.Build);
                field.Act(Action.Tab,1);
                field.Act(Action.Blueprint,(int)Works.MGNest);
                for (int i=0;i<40;i++) { yield return PointFor(Screen(house.Center)); }
                Require(field.Invalid!=null ? null : "Nest on a farmhouse: "+field.Invalid);
                Save("PlaceRefused");
                match=field.transform.Find("Match");
                marks=match.Find("Orders").GetComponent<MeshFilter>().sharedMesh;
                Require(!marks.colors.Contains(FieldMarks.GunWash) ? null : "Refused nest showed a firing fan");

                void CheckNest(bool slope)
                {
                    var at=field.BuildPoint;
                    var nest=match.Cast<Transform>().Single(t=>t.gameObject.activeInHierarchy &&
                        t.name==field.Plan.Model && t.position.Ground()==at);
                    var muzzle=nest.TransformPoint(new Vector3(0,1.295f,1.85f));
                    var mount=new TrenchHub(field.Plan,at,field.BuildYaw,game.Viewer);
                    Require(field.Invalid==null && FieldMarks.TryGunOrigin(game.Map,mount,out var origin) &&
                        Vector3.Distance(muzzle,origin)<.001f ? null : $"Nest moved off its firing port at {at} / {field.Invalid}");
                    if (slope)
                    {
                        var fill=nest.Find("Loose earth").GetComponent<Renderer>();
                        float low=game.Map.RootHeight(at-rig.North*1.2f), floor=nest.position.y, rim=float.PositiveInfinity, over=float.NegativeInfinity;
                        var mesh=fill.GetComponent<MeshFilter>().sharedMesh;
                        var earth=Array.ConvertAll(mesh.vertices,fill.transform.TransformPoint);
                        var grain=mesh.uv;
                        var shade=mesh.colors32;
                        Require(mesh.triangles.Any(i=>grain[i].y==(float)Grain.Loose && shade[i].a==255 && earth[i].y<=low &&
                            Mathf.Abs(earth[i].y-game.Map.DugHeight(earth[i].Ground(),true))<.001f) ?
                            null : "Downhill bank ends underground before it fades into the grass");
                        // It heaps up no higher than the drifts on the floor's edge, or than a clod where the ground itself is higher.
                        foreach (var p in earth) over=Mathf.Max(over,p.y-Mathf.Max(floor+.12f,game.Map.DugHeight(p.Ground(),true)+.1f));
                        // All along the low side, wherever the ground falls away, it reaches the floor.
                        for (int turn=-75;turn<=75;turn+=30)
                        {
                            var edge=at-(Quaternion.Euler(0,turn,0)*rig.North.World(0)).Ground()*Embankment.Half(field.Plan).x;
                            if (game.Map.DugHeight(edge,true)<floor-.06f)
                                rim=Mathf.Min(rim,earth.Where(p=>(p.Ground()-edge).sqrMagnitude<.4f*.4f).Select(p=>p.y).DefaultIfEmpty(float.NegativeInfinity).Max());
                        }
                        Require(fill.enabled && fill.bounds.min.y<=low && low<floor-.06f && rim>=floor+.009f && over<=.001f ?
                            null : $"Nest at {nest.position} lost its downhill footing: {fill.enabled} {fill.bounds}, ground {low:F2}, rim {rim-floor:F3} m from the floor, {over:F3} m too high");
                    }
                    var colors=marks.colors;
                    var vertices=marks.vertices;
                    var bounds=match.Find("Orders").GetComponent<MeshRenderer>().bounds;
                    bounds.Expand(.002f);
                    bool fan=false;
                    for (int i=0;i<colors.Length;i++)
                    {
                        if (colors[i]!=FieldMarks.GunWash) continue;
                        var p=vertices[i];
                        Require(bounds.Contains(p) ? null : $"Firing sector culled at {p}, bounds {bounds}");
                        fan|=Vector2.Distance(p.Ground(),muzzle.Ground())<.002f;
                        Require(Vector2.Dot(p.Ground()-muzzle.Ground(),nest.forward.Ground())>=-.001f &&
                            p.y>=game.Map.DugHeight(p.Ground()) ? null : $"Fan left the barrel or ground at {p}");
                    }
                    Require(fan ? null : "No firing sector at the visible barrel");
                }

                for (int face=0;face<yard.Faces;face++)
                {
                    var raw=yard.Port(face)+yard.Normal(face)*(field.Plan.Depth*.5f+TrenchHub.Apron+.4f);
                    rig.Center(raw);
                    yield return PointFor(Screen(raw));
                    if (field.From.Attached && field.Invalid==null) break;
                }
                Require(field.From.Attached && field.Fitted ? null : "No rear socket snap on the base");
                CheckNest(false);
                Save("PlaceNestSnap");

                // The yard is graded flat. Find a real rise near the farmhouse,
                // with the downhill face towards the lens and both bearings legal.
                Vector2? hill=null;
                for (int r=14;r<=28 && !hill.HasValue;r+=2)
                for (int i=0;i<96;i++)
                {
                    var p=Footprint.ToWorld(Vector2.up*r,house.Center,i*3.75f);
                    var across=rig.North*1.2f;
                    float bed=game.Map.Natural(p);
                    if (game.Map.RootHeight(p-across)>bed-.09f || game.Map.RootHeight(p+across)<bed+.09f ||
                        game.CheckWork(Works.MGNest,p,p,yaw:heading)!=null ||
                        game.CheckWork(Works.MGNest,p,p,yaw:heading+90)!=null) continue;
                    hill=p;
                    break;
                }
                Require(hill.HasValue ? null : "No sloping gun plot");
                rig.Center(hill.Value);
                Point(Screen(hill.Value));
                yield return HoldKeys(1,Key.V);
                CheckNest(true);
                Save("PlaceNestSlope");
                float beforeTurn=field.BuildYaw;
                yield return HoldKeys(1,Key.V,Key.R);
                Require(Mathf.Abs(Mathf.DeltaAngle(beforeTurn,field.BuildYaw)-90)<.01f ? null : "Missed the gun turn");
                CheckNest(true);
                Save("PlaceNestTurn");
                SendKeys();
                field.Act(Action.Back);
            }

            IEnumerable PreviewWallAndBunker()
            {
                var a=game.FindSite(game.Company,Works.Bunker,squad.Position,0,6) ?? squad.Position;
                yield return InspectFor(a,false,60);
                // A 9 m wall that fits and stays well inside the field of view.
                var run=Vector2.right*9;
                for (int k=0;k<16;k++)
                {
                    var d=new Vector2(Mathf.Cos(k*Mathf.PI/8),Mathf.Sin(k*Mathf.PI/8))*9;
                    Vector2 from=Screen(a), to=Screen(a+d);
                    if (to.x>120 && to.x<1000 && to.y>140 && to.y<760 && game.CheckWork(Works.Sandbags,a,a+d)==null) { run=d; break; }
                }
                field.Act(Action.Build);
                field.Act(Action.Tab,1);
                field.Act(Action.Blueprint,(int)Works.Sandbags);
                for (int i=0;i<10;i++) { yield return PointFor(Screen(a)); }
                string State() => $"mode {field.Mode} over {field.OverHud} modal {field.Modal} dragging {field.Dragging} pointer {field.Pointer} aim {Screen(a)} invalid '{field.Invalid}'";
                Debug.Log("Line drag before: "+State());
                for (int i=0;i<=24;i++)
                {
                    yield return PointFor(Screen(a+run*(i/24f)),0,true);
                }
                for (int i=0;i<10;i++) { yield return PointFor(Screen(a+run),0,true); }
                Debug.Log("Line drag during: "+State());
                Require(field.Dragging && field.Mode==Tool.Build && !field.OverHud && field.Invalid==null &&
                    field.PreviewLength>=8 ? null : "Sandbag drag did not register: "+State());
                Save("PlaceLine");
                field.Act(Action.Back);
                yield return PointFor(new Vector2(80,80),frames:5);
                Require(!field.Dragging && !works.Any(w=>w.Type==Works.Sandbags) ? null : "Cancelled wall placed on release");
                if (field.Mode==Tool.Build) field.Act(Action.Back);

                field.Act(Action.Build);
                field.Act(Action.Tab,1);
                field.Act(Action.Blueprint,(int)Works.Bunker);
                for (int i=0;i<10;i++) { yield return PointFor(Screen(a)); }
                Require(field.Mode==Tool.Build && field.Plan.UpgradeOf!=null && field.Invalid==null ? null : "No bunker preview: "+State());
                Save("PlaceBunker");
                field.Act(Action.Back);
                yield return PointFor(new Vector2(80,80));
                if (field.Mode==Tool.Build) field.Act(Action.Back);
            }

            IEnumerable BuildAndUpgrade()
            {
                var anchor=squad.Position;
                var nearby=game.Groups[squad.Id];
                int issued=nearby.Issued;
                var defences=new List<Assignment>();
                foreach (var type in new[]{ Works.MGNest, Works.Bunker, Works.Outpost })
                {
                    var spot=game.FindSite(game.Company,type==Works.MGNest ? Works.Bunker : type,anchor,heading,5);
                    Require(spot.HasValue ? null : "No room for "+type);
                    Require(game.Commission(type,spot.Value,spot.Value,null,heading));
                    var job=game.WorkAt(spot.Value);
                    Require(job!=null && job.Type==type && job.Start==spot.Value ? null : "Wrong site booked for "+type);
                    defences.Add(job);
                }
                game.Tick();
                Require(nearby.Issued==issued && defences.All(w=>w.Done==0) ? null : "Booking a defence moved troops or built without the excavator");
                // Join the bunker through its field marker while the machine can still be at the nest.
                var shell=defences[1];
                field.Act(Action.Group,nearby.Id);
                yield return InspectFor(shell.Start,false,60);
                var marker=hud.ControlCenter(Action.WorkSite,shell.Ticket);
                yield return PointFor(marker);
                yield return PointFor(marker,right:true);
                yield return PointFor(new Vector2(8,24));
                Require(nearby.Issued==issued+1 && nearby.Order==Intent.Work ? null : $"Site did not accept helpers / {field.Message}");
                bool helped=false;
                int limit=(240+defences.Sum(w=>game.WorkSeconds(w)))*Production.TicksPerSecond;
                for (int i=0;i<limit && defences.Any(w=>w.Progress<1);i++)
                {
                    game.Tick();
                    Require(defences.Count(w=>w.Bucket>0 && w.Progress<1)<=1 ? null : "One machine worked at multiple sites");
                    Require(defences.All(w=>!w.Excavating || w.Bucket>0 || w.Helpers>0) ? null : "Site worked without a crew");
                    if (helped || shell.Helpers==0) continue;
                    Require(shell.Excavating && shell.Progress>0 ? null : "Helpers stood idle at the bunker");
                    helped=true;
                    yield return SaveAfter(8,"WorkCrew");
                }
                Require(helped ? null : $"No infantry helped at the bunker / {nearby.Activity} / {game.ExcavatorStatus(shell)}");
                foreach (var w in defences)
                    Require(w.Progress==1 && !works.Contains(w) && game.Structures.Any(b=>b.BuiltBy==game.Viewer &&
                        b.Center==w.Start && b.Model==w.Plan.Model && !b.Collapsed) ? null :
                        $"{w.Type} at {w.Start} unfinished at {w.Progress:P0}, stalled {w.Stalled}, contested {w.Contested}");
                rig.Inspect(anchor,false);
                yield return SaveAfter(90,"WorkSizes");

                // Upgrade the pit we actually built. Leave only the price difference
                // in the yard so buying a second, independent gun cannot pass.
                var pit=game.Structures.Single(b=>b.Center==defences[0].Start && b.Model=="MGNest");
                var bunker=Blueprint.Of(Works.Bunker);
                if (!field.Paused) field.Act(Action.Pause);
                game.Company.Supplies=bunker.ConversionCost;
                Require(game.RefitError(pit,Works.Bunker));
                yield return InspectFor(pit.Center,false,60);
                yield return PointFor(Screen(pit.Center));
                yield return OpenHouse(pit);
                Require(marks.colors.Contains(FieldMarks.GunWash) ? null : "No firing arc for the existing nest");
                Save("NestArc");
                var upgrade=hud.ControlCenter(Action.Adapt,(int)Works.Bunker);
                yield return PointFor(upgrade,frames:4);
                Require(field.PreviewUpgrade && marks.colors.Contains(FieldMarks.GunWash) && game.Supplies==bunker.ConversionCost ?
                    null : "Roof preview missing or charged on hover");
                Save("NestUpgrade");
                yield return Click(upgrade);
                var roof=game.WorkAt(pit.Center);
                Require(roof is { Hardening:true } && roof.Building==pit && game.Supplies==0 ?
                    null : "Bunker upgrade did not book against the pit / "+field.Message);
                yield return Click(hud.ControlCenter(Action.WorkSite,roof.Ticket));
                Require(hud.InspectedJob==roof && hud.HasPanelControl(Action.CancelWork,roof.Ticket) &&
                    roof.CancellationRefund==bunker.ConversionCost ? null : "Site did not expose the unworked refund");
                Save("BunkerJob");
                yield return CompactStation("BunkerJobShort",Action.CancelWork,roof.Ticket,585,338);
                yield return Click(hud.ControlCenter(Action.CancelWork,roof.Ticket));
                Require(game.WorkAt(pit.Center)==null && game.Supplies==bunker.ConversionCost && pit.Model=="MGNest" &&
                    hud.InspectedJob==null ? null : "Cancelling the job lost the nest or its refund");

                field.Act(Action.Build);
                field.Act(Action.Tab,1);
                field.Act(Action.Blueprint,(int)Works.Bunker);
                for (int i=0;i<5;i++) { yield return PointFor(Screen(pit.Center)); }
                Require(field.Conversion==pit && field.Invalid==null ? null : "Blueprint missed the existing nest / "+field.Invalid);
                Save("NestPlan");
                yield return Click(Screen(pit.Center));
                roof=game.WorkAt(pit.Center);
                Require(roof is { Hardening:true } && roof.Building==pit && game.Supplies==0 ?
                    null : "Bunker blueprint did not use the refunded supplies / "+field.Message);
                Point(new Vector2(8,24));
                limit=(120+game.WorkSeconds(roof))*Production.TicksPerSecond;
                game.AdvanceUntil(limit,()=>!(roof.Progress<.76f));
                Require(roof.Excavating && pit.Model=="MGNest" && game.WorkSeconds(roof)>0 ?
                    null : "Roof stalled / "+game.ExcavatorStatus(roof));
                yield return Frames(6);
                yield return Click(hud.ControlCenter(Action.WorkSite,roof.Ticket));
                Require(hud.InspectedJob==roof && game.AssignedExcavator(roof) is Group crew &&
                    hud.HasPanelControl(Action.LocateTeam,crew.Id) && roof.CancellationRefund<bunker.ConversionCost ?
                    null : "Active upgrade missing worker or partial refund");
                Save("BunkerWorks");
                limit=(30+game.WorkSeconds(roof))*Production.TicksPerSecond;
                game.AdvanceUntil(limit,()=>!works.Contains(roof));
                yield return Drawn();
                Require(!works.Contains(roof) && hud.InspectedJob==null && pit.Model=="Bunker" && pit.Capacity==5 && pit.Yaw==defences[0].Yaw &&
                    game.Structures[pit.Id]==pit && match.Cast<Transform>().Any(t=>t.name==bunker.Model &&
                        t.position.Ground()==pit.Center && t.gameObject.activeInHierarchy) ? null : "Bunker did not replace the pit in place");
                var guards=pit.Holders.Where(p=>p is { Inside:true }).ToArray();
                Require(guards.Length==3 ? null : $"Roof displaced the original crew ({guards.Length}/3)");
                foreach (var guard in guards)
                {
                    float floor=game.Map.Natural(pit.Center)+pit.Floor+guard.Lift;
                    float drawn=field.View.Member(game.Groups[guard.Team.Id],guard.Slot).y;
                    Require(Mathf.Abs(drawn-floor)<.01f ? null : $"Guard {guard.Slot} stood at {drawn:F2}, bunker floor {floor:F2}");
                }
                Save("BunkerHandover");
                // Let both the local roll call and its radio message reach HQ.
                bool Reported() => nearby.Garrison==pit.Id && nearby.GarrisonName==pit.Name && nearby.Held==pit.Capacity && !nearby.EnRoute;
                game.AdvanceUntil(20*Production.TicksPerSecond,()=>Reported());
                yield return Frames(6);
                Require(pit.Inside==5 && Reported() && guards.All(p=>p.Building==pit && p.AtPost) ?
                    null : $"Crew failed to fill bunker / {nearby.Activity}, {pit.Inside} inside, {nearby.Held} reported");
                Save("BunkerReady");
                if (!paused) field.Act(Action.Pause);
            }
        }

        static IEnumerator Base()
        {
            FirstDeliveries();
            mouse.MakeCurrent();
            var home=game.Map.Layout.home;
            var site=game.FindSite(game.Company,Works.Bunkhouse,home,rig.Bearing,16) ?? throw new Exception("No bunkhouse plot");
            rig.Center(site+new Vector2(4,-2));
            yield return ActFor(Action.Build,frames:20);
            field.Act(Action.Blueprint,(int)Works.Bunkhouse);
            var spot=lens.WorldToScreenPoint(site.World(game.Map.Natural(site)));
            LowLevel.InputState.Change(mouse.position,(Vector2)spot);
            yield return SaveAfter(30,"Placing");
            float yaw=field.BuildYaw;
            field.Act(Action.Back);
            LowLevel.InputState.Change(mouse.position,new Vector2(80,80));
            Require(game.Commission(Works.Bunkhouse,site,site,null,yaw));
            Assignment job=game.WorksInProgress[game.WorksInProgress.Count-1];
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>!(job.Progress<.2f));
            yield return SaveAfter(20,"Site");
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>!(job.Progress<.65f));
            yield return SaveAfter(20,"Frame");
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>game.Producer(Works.Bunkhouse)!=null);
            Require(game.Producer(Works.Bunkhouse)==null ? "Bunkhouse never finished" : null);
            game.AdvanceUntil(30*Production.TicksPerSecond,()=>game.BuildShort(Works.Sandbags)==null);
            var a=site+new Vector2(-7,-9);
            var b=a+new Vector2(12,0);
            for (int i=0;i<40 && game.CheckWork(Works.Sandbags,a,b)!=null;i++) { a+=new Vector2(1,-1); b=a+new Vector2(12,0); }
            Require(game.Commission(Works.Sandbags,a,b));
            game.AdvanceUntil(90*Production.TicksPerSecond,()=>game.Map.Defences.Count!=0);
            field.Act(Action.Buy,(int)Role.Line);
            game.AdvanceSeconds(Skirmish.Duration(Role.Line)+1);
            yield return SaveAfter(30,"BunkhouseFinished");
            field.Act(Action.Build);
            field.Act(Action.Tab,1);
            yield return SaveAfter(10,"Defences");
            field.Act(Action.Back);

            // One excavator follows two orders sharing a trench junction.
            List<Vector2> line=null, branch=null;
            for (int i=0;i<400 && branch==null;i++)
            {
                float angle=i*2.39996f, reach=20+i*.25f;
                var p=site+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                var l=new List<Vector2>{ p, p+new Vector2(10,3), p+new Vector2(22,0) };
                var br=new List<Vector2>{ p+new Vector2(11,5.5f), p+new Vector2(14,15) };
                if (game.CheckPath(Works.Trench,l)==null && game.CheckPath(Works.Trench,br)==null)
                    { line=l; branch=br; }
            }
            Require(line==null ? "No ground for the trench line" : null);
            Require(game.Commission(Works.Trench,line[0],line,0,null,false));
            var trench=game.WorksInProgress[^1];
            Require(game.Commission(Works.Trench,branch[0],branch,0,null,false));
            var spur=game.WorksInProgress[^1];
            Require(trench.Away(spur.Start)<.01f ? null : "Branch missed planned trench");
            float bend=Vector2.Distance(trench.Path[0],trench.Path[1]);
            game.AdvanceUntil(150*Production.TicksPerSecond,()=>!(trench.Dug<bend));
            Require(trench.Dug>=bend ? null : "Direct cut never reached the bend");
            rig.Inspect(trench.Path[1],true);
            yield return SaveAfter(40,"TrenchBend");
            game.AdvanceUntil(150*Production.TicksPerSecond,()=>!game.WorksInProgress.Exists(w => w.Type==Works.Trench));
            game.AdvanceSeconds(3);
            rig.Inspect(line[0]+new Vector2(11,5),false);
            yield return SaveAfter(40,"Trenches");
            rig.Inspect(branch[0]+new Vector2(0,1.5f),true);
            yield return SaveAfter(60,"TrenchJunction");

            // The last excavator is lost. Another is ordered.
            if (!field.Paused) field.Act(Action.Pause);
            var f=game.Company;
            game.Sections(1).First(s=>s.Role==Role.Mole).Leader.Health=Condition.Dead;
            game.AdvanceSeconds(4);
            field.Act(Action.Recruit);
            yield return ActFor(Action.Tab,3,frames:4);
            var excavator=hud.ControlCenter(Action.Buy,(int)Role.Mole);
            yield return PointFor(excavator,frames:2);
            Save("ExcavatorReplacement");
            var funds=f.Supplies;
            yield return Click(excavator);
            Require(f.Reserved==1 && f.Queue.Count==1 && f.Queue[0].Role==Role.Mole &&
                f.Supplies==funds-f.UnitCost(Role.Mole) ? null : $"Replacement excavator / {field.Message}");
            Save("ExcavatorReserved");
        }
    }
}
#endif
