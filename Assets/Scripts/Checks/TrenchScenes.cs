#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InputSystem=UnityEngine.InputSystem.InputSystem;
using Key=UnityEngine.InputSystem.Key;
using LowLevel=UnityEngine.InputSystem.LowLevel;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator TrenchWatch()
        {
            var axis=rig.Right;
            var center=game.OpenField(axis);
            for (int i=-6;i<6;i++) game.Map.Excavate(center+axis*i,center+axis*(i+1));
            var team=game.StageCheck(1,Role.Line,center+rig.North*8);
            var group=game.Groups[team.Id];
            field.Act(Action.Group,group.Id);
            yield return InspectFor(center,true,90);
            mouse.MakeCurrent();
            var at=(Vector2)lens.WorldToScreenPoint(center.World(game.Map.Elevation(center)));
            using var film=DetailFilm.Open("TrenchWatch");
            Point(at);
            for (int i=0;i<(film==null ? 4 : 72);i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            Require(field.TrenchNeeded==6 && field.TrenchFits ? null :
                $"Trench preview {field.TrenchPlaces.Count}/{field.TrenchNeeded} at {field.WorldMouse-center}, HUD {field.OverHud}");
            Save("OccupyTrench");
            if (film==null)
            {
                yield return ActFor(Action.Pause);
                var posts=field.TrenchPlaces.ToArray();
                var cursor=field.WorldMouse;
                int tick=game.Ticks;
                yield return null;
                Require(field.Paused && field.TrenchFits && field.TrenchPlaces.SequenceEqual(posts) ?
                    null : "Stationary trench preview moved on pause");
                game.Map.Routes.Scenery(cursor,3,Travel.Foot,false);
                yield return null;
                Require(field.TrenchNeeded==6 && field.TrenchPlaces.Count==0 ? null : "Blocked posts stayed available on pause");
                game.Map.Routes.Scenery(cursor,3,Travel.Foot,true);
                yield return null;
                Require(game.Ticks==tick && field.TrenchFits && field.TrenchPlaces.SequenceEqual(posts) ?
                    null : "Reopened posts missing before the next tick");
                // Only the report changes. The same pointer must offer attack, then occupation again.
                var contacts=game.OwnDesk.Contacts;
                var observer=game.Teams(-1).First(s=>s.Stats.Human && !s.Wiped && !contacts.ContainsKey(s.Leader.Key));
                int key=observer.Leader.Key;
                contacts.Add(key,new Sighting(key,tick,group.Call,cursor,axis,observer.Role));
                yield return null;
                Require(field.TrenchAttack is { House:null } plan && plan.Runners==group &&
                    plan.Target.Contains(cursor,0) && plan.Entry!=plan.Halt && field.TrenchPlaces.Count==0 ?
                    null : "Reported trench did not replace occupation with an assault");
                Save("AttackTrench");
                contacts.Remove(key);
                yield return null;
                Require(field.TrenchAttack==null && field.TrenchFits && field.TrenchPlaces.SequenceEqual(posts) ?
                    null : "Lost report did not restore trench occupation");
                field.Act(Action.Pause);
            }
            var state=new LowLevel.MouseState { position=at };
            InputSystem.QueueStateEvent(mouse,state.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            yield return PointFor(at);
            Require(group.TrenchPosts!=null ? null : "Right-click missed the trench");
            Point(new Vector2(1090,50));
            if (film==null) game.AdvanceTicks(500);
            float crest=0;
            for (int i=0;i<1500 && group.Activity!="Holding trench";i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
                if (film!=null)
                    for (int j=0;j<team.People.Length;j++)
                    {
                        var foot=field.View.Member(group,j);
                        crest=Mathf.Max(crest,foot.y-game.Map.Natural(foot.Ground()));
                    }
            }
            if (film!=null) Require(crest>.26f ? null : $"No step over the parapet, peak rise {crest:F3} m");
            for (int i=0;i<80;i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            foreach (var p in team.People) Require(p.AtTrench && p.Sheltered ? null : $"Off the floor: {p.Name} at {p.Position-center}");
            Require(group.Activity=="Holding trench" ? null : group.Activity);
            Save("HoldingTrench");

            // Test the animated head against the bank, not just the pose request.
            // The squad keeps one watch. Follow whoever has it, through to
            // their relief, which a filmed run waits for in real time.
            int watch=Array.FindIndex(team.People,p=>p.Vigil==Vigil.Watching);
            Require(watch>=0 ? null : "Nobody on watch in a held trench");
            var body=GameObject.Find($"{group.Call} {watch+1}").transform;
            var head=body.GetComponentsInChildren<Transform>().Single(t=>t.name=="Head");
            float low=float.PositiveInfinity,high=float.NegativeInfinity;
            bool raised=false,lowered=false;
            for (int frame=0;frame<1800;frame++)
            {
                if (film==null && raised && team.People[watch].Vigil==Vigil.Watching)
                    game.AdvanceTicks(4);
                yield return null;
                yield return film?.Record() ?? posed;
                // Changing the opening roster changes the first recruit's
                // stature. Compare the pose at authored scale, from the boards.
                float clearance=head.position.y-game.Map.Natural(body.position.Ground());
                float height=LandingSurface.Boards+(clearance-LandingSurface.Boards)/body.localScale.y;
                high=Mathf.Max(high,height);
                low=Mathf.Min(low,height);
                if (!raised && clearance>0 && height>.32f)
                {
                    Save("TrenchLookout");
                    raised=true;
                }
                if (raised && !lowered && height<.07f)
                {
                    Save("TrenchCover");
                    lowered=true;
                }
                if (lowered && (film==null || frame>=360)) break;
            }
            Require(raised && lowered ? null : $"Lookout head at authored scale {low:F2} to {high:F2} m above ground");
            yield return CompactStation("TrenchWatchSmall",Action.ToggleUnit,0,585,338);
            yield return Click(Action.ToggleUnit);
            float inset=hud.Inset;
            yield return Click(Action.FieldOrders);
            Require(hud.Inset==inset ? null : "Field order moved the camera by opening the company panel");
            yield return Escape();
            Require(field.Mode==Tool.Select && field.First==group ? null : "Escape lost the squad behind More");
            int order=group.Issued;
            Point(at);
            yield return SaveAfter(4,"TrenchOrder");
            InputSystem.QueueStateEvent(mouse,state.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            yield return PointFor(at);
            Require(field.Mode==Tool.Select && group.Issued==order+1 && group.TrenchPosts!=null ?
                null : "Could not reassign with a right-click");
            // Releasing over the bar cancels even a trench order already aimed.
            InputSystem.QueueStateEvent(mouse,state.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            Require(field.Aiming && field.ShowTrench ? null : "Trench drag did not start");
            yield return PointFor(hud.ControlCenter(Action.Menu));
            Require(!field.Aiming && group.Issued==order+1 ? null : "A release over the menu issued a trench order");
            yield return PointFor(at);
            InputSystem.QueueStateEvent(mouse,state.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            state.position=at+Vector2.up*130;
            InputSystem.QueueStateEvent(mouse,state.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            var facing=field.AimHeading;
            Require(field.ShowTrench && field.TrenchFits && facing.sqrMagnitude>.99f && field.View.ArrivalCount==0 ?
                null : "Facing drag lost the trench preview");
            yield return PointFor(state.position);
            Require(group.Issued==order+2 && group.TrenchPosts?.Length==team.People.Length ?
                null : "Facing drag replaced trench posts with a field move");
            game.AdvanceUntil(400,()=>team.LastOrder==group.Issued);
            Require(team.TrenchOrder==group.Issued && team.ArrivalOrder==group.Issued && Vector2.Dot(team.Heading,facing)>.99f ?
                null : "Trench assignment lost its arrival direction");
            // Clear of the trench, yet close enough to dig the stroke drawn below.
            field.Issue(center+rig.North*12);
            game.AdvanceTicks(400);
            Require(team.People.All(p=>!p.InTrench && !p.TrenchDuty) ? null : "Squad refused to leave trench");
            Debug.Log($"TRENCH right-click, six in cover, head above ground {low:F2} to {high:F2} m");

            // Both ends clear the old trench. Keep the press as an exact corner,
            // then follow the pointer through the rest of the freehand stroke.
            if (hud.UnitDetails) yield return Escape();
            // A selected squad would dig it by hand.
            yield return Escape();
            Require(field.Selection.Count==0 ? null : "Escape kept the squad selected");
            order=group.Issued;
            yield return PressKey(Key.T);
            Require(field.Mode==Tool.Build && field.Construction==Works.Trench && field.Shape==TrenchShape.Drawn &&
                !hud.Keys ? null : "T did not open direct freehand drawing");
            var north=rig.North;
            rig.Frame(center-north*5,21);
            Vector2 ScreenPoint(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Elevation(p)));
            var start=ScreenPoint(center-axis*10-north*2);
            var bend=center-north*10;
            var finish=center+axis*10-north*2;
            var corner=ScreenPoint(bend);
            var end=ScreenPoint(finish);
            Require(hud.Hit(start,out _).action==Action.Ground && hud.Hit(corner,out _).action==Action.Ground &&
                hud.Hit(end,out _).action==Action.Ground ? null : $"Trench gesture outside field: {start} / {corner} / {end}");
            using var stroke=DetailFilm.Open("TrenchStroke");
            stroke?.StartSound();
            IEnumerator HoldStroke(int frames)
            {
                if (stroke==null) yield break;
                for (int i=0;i<frames;i++)
                {
                    yield return null;
                    yield return stroke.Record();
                }
            }
            yield return Click(start);
            var anchor=field.WorldMouse;
            var along=new List<float>();
            var banks=new List<Vector2>();
            bool shortDraft=false;
            void CheckBanks(List<Vector2> path)
            {
                float half=Blueprint.Of(Works.Trench).Radius;
                FieldMarks.Banks(path,half,along,banks);
                for (int i=1;i<path.Count;i++)
                {
                    var run=path[i]-path[i-1];
                    if (run.sqrMagnitude<.000001f) continue;
                    // Neither rail may fold back or pinch into the stroke at a turn.
                    float shift=Vector2.Dot(banks[i]-banks[i-1],run);
                    Require(Mathf.Abs(shift)<run.sqrMagnitude && banks[i].magnitude>=half-.001f ?
                        null : $"Trench bank folded at {along[i]:F2} m of {along[^1]:F2} m");
                }
            }
            IEnumerator Draw(Vector2 from,Vector2 to,bool held)
            {
                const int frames=46;
                for (int i=1;i<=frames;i++)
                {
                    yield return PointFor(Vector2.Lerp(from,to,i/(float)frames),left:held);
                    if (!held && field.PreviewLength==3 && field.PreviewMetres<3 && field.Invalid!=null)
                        shortDraft=true;
                    if (held && field.PreviewRoute is { Count: >1 } route) CheckBanks(route);
                    if (stroke!=null) yield return stroke.Record();
                }
            }
            yield return Draw(start,corner,false);
            Require(shortDraft && field.Linking && group.Issued==order && field.PreviewMetres>=3 && field.Invalid==null &&
                field.From.Point==anchor && !field.From.Attached && game.Map.CutWeight(anchor)==0 ?
                null : $"Trench anchor {anchor}, short draft rejected={shortDraft}, {field.PreviewMetres:F2} m: {field.Invalid}");
            Save("TrenchAnchor");
            yield return PointFor(corner,left:true);
            var press=field.DigFrom;
            var turn=ScreenPoint(bend+axis*5);
            var rise=ScreenPoint(bend+axis*5+north*5);
            yield return Draw(corner,turn,true);
            yield return Draw(turn,rise,true);
            yield return Draw(rise,end,true);
            var preview=field.PreviewRoute?.ToArray();
            Require(field.Dragging && group.Issued==order && field.Invalid==null && preview is { Length: >3 } &&
                preview[0]==anchor && preview[^1]==field.WorldMouse && preview.Contains(press) ?
                null : $"Freehand preview missed {press}: end {field.WorldMouse}, points {preview?.Length}, {field.Invalid}");
            Save("TrenchBendPreview");

            // Another player reserves the corner while the pointer stands still.
            // Only the blocked legs should turn red, even on pause.
            field.Act(Action.Pause);
            var works=game.WorksInProgress;
            var blocker=new Assignment { Type=Works.MGNest,Side=game.Viewer,Start=press,End=press };
            game.Own.AddWork(blocker);
            yield return null;
            int blocked=Array.IndexOf(preview,press);
            Require(field.Invalid!=null && !field.View.LegValid(blocked,false) &&
                field.View.LegValid(preview.Length-1,false) ? null : "Blocked corner did not preserve the clear tail");
            CheckBanks(field.PreviewRoute);
            Save("TrenchBlockedBend");
            yield return HoldStroke(36);
            game.Cancel(blocker);
            yield return null;
            Require(field.Invalid==null && field.PreviewRoute.SequenceEqual(preview) ?
                null : $"Corner failed to reopen on pause: {field.Invalid}");
            yield return HoldStroke(24);

            int cuts=game.Map.Cuts.Count, pending=works.Count;
            yield return PointFor(end);
            Require(works.Count==pending+1 && group.Issued==order && works[pending].Type==Works.Trench &&
                works[pending].Path.SequenceEqual(preview) ? null : $"Chained trench changed on release: {field.Message}");
            var trench=works[pending];
            CheckBanks(trench.Path);
            yield return PointFor(new Vector2(8,24));
            yield return HoldStroke(36);
            Require(field.Paused && trench.Done==0 && game.Map.Cuts.Count==cuts ? null : "Unstarted order advanced on pause");
            Save("TrenchBendOrder");
            field.Act(Action.Pause);
            int speed=FieldGame.SpeedChoice(field.SpeedStep);
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            bool halfway=false;
            for (int due=Due();game.Ticks<due && trench.Progress<1;)
            {
                yield return null;
                if (stroke!=null) yield return stroke.Record();
                if (halfway || trench.Progress<.5f) continue;
                Require(trench.Dug>0 && trench.Dug<trench.Length && game.Map.Cuts.Skip(cuts).Any(c=>
                    (c.b-trench.Along(trench.Dug)).sqrMagnitude<.0001f) ? null : "Cut and order frontier diverged");
                var badge=hud.ControlCenter(Action.WorkSite,trench.Ticket);
                Require(hud.Hit(badge,out _)==(Action.WorkSite,trench.Ticket) ? null : "Trench progress badge is covered");
                Save("TrenchBendHalf");
                halfway=true;
            }
            field.Act(Action.Speed,speed);
            Require(halfway && trench.Progress==1 && !works.Contains(trench) && group.Issued==order &&
                preview.All(p=>game.Map.Cuts.Skip(cuts).Any(c=>Battlefield.DistanceToLine(p,c.a,c.b)<.01f)) ?
                null : $"Freehand cut missed a vertex at {trench.Metres:F1}/{trench.Length:F1} m");
            Save("TrenchBendComplete");
            yield return HoldStroke(30);

            // Bridge the two cuts and stop partway. The open end must remain usable.
            yield return PressKey(Key.T);
            yield return Click(ScreenPoint(press));
            var join=ScreenPoint(center);
            yield return PointFor(join);
            Require(field.From.Attached && field.To.Attached && field.Invalid==null ?
                null : $"Extension did not snap to both cuts: {field.Invalid}");
            Save("TrenchJoined");
            yield return HoldStroke(30);
            yield return Click(join);
            Require(works.Count==pending+1 && works[pending].Type==Works.Trench ? null : "Joined stroke refused");
            var spur=works[pending];
            Point(new Vector2(8,24));
            // The excavator has to travel back from the far end of the previous cut.
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            for (int due=Due();game.Ticks<due && spur.Dug<3;)
            {
                yield return null;
                if (stroke!=null) yield return stroke.Record();
            }
            field.Act(Action.Speed,speed);
            int partial=spur.Dug;
            Require(partial>=3 && partial<spur.Length ? null :
                $"No intermediate cut to cancel at {partial}/{spur.Length} m, {game.ExcavatorStatus(spur)}");
            game.Cancel(spur);
            game.AdvanceTicks(40);
            yield return null;
            Require(!works.Contains(spur) && spur.Dug==partial && game.Map.Sheltered(spur.Along(partial-1)) &&
                !game.Map.Sheltered(spur.Along(partial+3)) && group.Issued==order ? null : "Stop lost the cut or continued digging");
            Save("TrenchPartialCancel");
            yield return HoldStroke(30);
            Debug.Log($"TRENCH exact {preview.Length}-point drag, {trench.Length:F1} m complete, {partial} m of extension retained");
        }

        // Two minutes for each way there, then what this army's machine needs for everything on its list.
        static int Due() => game.Ticks+Production.TicksPerSecond*game.WorksInProgress.Sum(w=>120+game.WorkSeconds(w));

        // The excavator digs while the squad stays available to occupy the line.
        static IEnumerator DigAndOccupy(Section team,Vector2 at)
        {
            var group=game.Groups[team.Id];
            mouse.MakeCurrent();
            Vector2 ScreenPoint(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Elevation(p)));
            Point(lens.pixelRect.center);
            // A selected squad would dig it by hand.
            Require(field.Selection.Count==0 ? null : "Somebody is still selected");
            yield return PressKey(Key.T);
            var half=rig.North*5;
            int before=game.WorksInProgress.Count, issued=group.Issued;
            yield return Drag(ScreenPoint(at-half),ScreenPoint(at+half));
            Require(game.WorksInProgress.Count==before+1 && game.WorksInProgress[before].Type==Works.Trench &&
                group.Issued==issued ? null : $"Direct trench drag refused at {at}: {field.Message}");
            var trench=game.WorksInProgress[before];
            field.Act(Action.Group,group.Id);

            int speed=FieldGame.SpeedChoice(field.SpeedStep);
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            bool digging=false;
            for (int due=Due();game.Ticks<due && trench.Progress<1;)
            {
                yield return null;
                if (digging || trench.Progress<.5f) continue;
                yield return posed;
                Require(group.Issued==issued && trench.Dug>0 ? null : "Trench failed to progress independently");
                Save("FirefightDig");
                digging=true;
            }
            field.Act(Action.Speed,speed);
            Require(digging && trench.Progress==1 ? null : $"Trench stopped at {trench.Metres:F1}/{trench.Length:F1} m");
            var post=ScreenPoint(trench.Along(trench.Length*.5f));
            yield return PointFor(post);
            yield return posed;
            Require(field.TrenchFits && field.TrenchNeeded==team.People.Length ? null :
                $"Finished trench fits {field.TrenchPlaces.Count}/{team.People.Length} at {field.WorldMouse}");
            Save("FirefightOrder");
            int order=group.Issued;
            InputSystem.QueueStateEvent(mouse,new LowLevel.MouseState { position=post }.WithButton(LowLevel.MouseButton.Right));
            yield return null;
            yield return PointFor(post);
            Require(group.Issued==order+1 && group.TrenchPosts!=null ? null : "Right-click missed the finished trench");
            yield return Click(lens.pixelRect.center);
            bool moving=false;
            for (int i=0;i<60*25 && !team.People.All(p=>p.AtTrench);i++)
            {
                yield return null;
                if (moving || !team.People.Any(p=>p.TrenchDuty && p.Walking && p.Position!=p.Previous)) continue;
                yield return posed;
                Save("FirefightMoving");
                moving=true;
            }
            Require(moving ? null : "No movement into the new trench");
            Require(team.People.All(p=>p.AtTrench && p.Sheltered) ? null : "Trench squad still on the bank");
            yield return posed;
            Save("FirefightReady");
        }

        static List<Vector2> BaseTrench()
        {
            var home=game.Map.Layout.home;
            for (int i=0;i<400;i++)
            {
                float angle=i*2.39996f, reach=16+i*.2f;
                var p=home+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                var l=new List<Vector2>{ p, p+new Vector2(12,2) };
                if (game.CheckPath(Works.Trench,l)==null) return l;
            }
            throw new InvalidOperationException("No ground for a trench at the base");
        }
    }
}
#endif
